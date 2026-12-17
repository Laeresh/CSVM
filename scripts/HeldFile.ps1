# A file that exists exactly as long as the handle that holds it: the claim behind the memory
# ledger's reservations and waiters and gaming mode's lock and waiters. Opened delete-on-close and
# shared for reading only, so a dead holder frees it with its process (a named semaphore would leak
# its count on a crash) and nobody else can remove it while it is held. Dot-sourced by
# MemoryLedgerCore.ps1 and GamingModeCore.ps1; it takes no parameters, so dot-sourcing binds nothing.
#
# Off Windows a file lock is advisory and an open file can still be unlinked, so the claim is the
# holder's pid instead: every held file records it as "holder", a reader treats a file whose holder
# is dead as gone (and deletes it), and an OpenOrCreate throws while a live holder other than this
# process has the file.
#
# Pure ASCII on purpose (PROJECT_CONTEXT.md).

<#
.SYNOPSIS
Opens a held file and writes its fields as JSON. Returns { Path; Stream; Fields }; disposing the
stream deletes the file. Throws when another handle holds it (OpenOrCreate) or it exists (CreateNew).
#>
function Open-HeldFile {
    param([string]$Path, [System.IO.FileMode]$Mode, $Fields)
    $share = [System.IO.FileShare]::Read
    if ([Environment]::OSVersion.Platform -ne 'Win32NT') {
        if ($Mode -eq [System.IO.FileMode]::OpenOrCreate -and (Read-HeldFile $Path)) {
            throw "held by a live process: $Path"
        }
        $share = [System.IO.FileShare]::ReadWrite
        $Fields.holder = $PID
    }
    $stream = New-Object System.IO.FileStream($Path, $Mode, [System.IO.FileAccess]::ReadWrite,
        $share, 4096, [System.IO.FileOptions]::DeleteOnClose)
    $held = [pscustomobject]@{ Path = $Path; Stream = $stream; Fields = $Fields }
    Write-HeldFields $held
    return $held
}

# Rewrites a held file's fields from its .Fields.
function Write-HeldFields {
    param($Held)
    $bytes = [System.Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -InputObject $Held.Fields -Compress))
    $Held.Stream.SetLength(0)
    $Held.Stream.Write($bytes, 0, $bytes.Length)
    $Held.Stream.Flush()
}

# A held file's fields, read without disturbing its holder, or $null when it is gone or unreadable.
function Read-HeldFile {
    param([string]$Path)
    try {
        $s = New-Object System.IO.FileStream($Path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read,
            ([System.IO.FileShare]::ReadWrite -bor [System.IO.FileShare]::Delete))
        try { $fields = (New-Object System.IO.StreamReader($s)).ReadToEnd() | ConvertFrom-Json } finally { $s.Dispose() }
    } catch { return $null }
    if (([Environment]::OSVersion.Platform -ne 'Win32NT') -and -not (Test-HeldFileHolder $Path $fields)) { return $null }
    return $fields
}

# Off Windows: whether a held file's holder still runs. A dead holder's file is deleted here.
function Test-HeldFileHolder {
    param([string]$Path, $Fields)
    if (-not $Fields -or -not $Fields.holder) { return $false }
    if ([int]$Fields.holder -eq $PID -or (Get-Process -Id ([int]$Fields.holder) -ErrorAction SilentlyContinue)) { return $true }
    try { [System.IO.File]::Delete($Path) } catch { }
    return $false
}
