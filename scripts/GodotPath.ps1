# Where the Godot 4.7 .NET editor binary lives, for this OS. Dot-sourced by every script that
# launches Godot, with the argument repair they share; it takes no parameters, so dot-sourcing binds
# nothing in the caller.
#
# tools/ is git-ignored, so a git worktree checkout has no Godot; CSVM_DATA_ROOT names the primary
# tree to borrow it from. On Linux it is the mono_linux_x86_64 build scripts/SetupLinux.sh unpacks.
#
# Pure ASCII on purpose (PROJECT_CONTEXT.md).

# The binary's path relative to a checkout. -Console picks the Windows console build, which writes
# to its caller's pipes; Linux has one binary, which always does.
function Get-GodotRel {
    param([switch]$Console)
    if ([Environment]::OSVersion.Platform -ne 'Win32NT') {
        return "tools/godot/Godot_v4.7-stable_mono_linux_x86_64/Godot_v4.7-stable_mono_linux.x86_64"
    }
    $suffix = if ($Console) { "_console" } else { "" }
    return "tools\godot\Godot_v4.7-stable_mono_win64\Godot_v4.7-stable_mono_win64$suffix.exe"
}

# `pwsh -File x.ps1 --screenshot=Z:\a.png` reaches the script as two arguments, "--screenshot=Z" and
# "\a.png", the colon gone, and Godot then saves to CSVM/Z. Game flags are all --flag or
# --flag=value, so a bare argument after a colonless --flag=value is that value's lost tail.
function Join-SplitArgs {
    param([string[]]$Arguments)
    $joined = New-Object System.Collections.Generic.List[string]
    foreach ($a in $Arguments) {
        if ($joined.Count -gt 0 -and $joined[-1] -match '^--[^=:]+=[^:]+$' -and -not $a.StartsWith('--')) { $joined[-1] += ":$a" }
        else { $joined.Add($a) }
    }
    return ,$joined.ToArray()
}

# The binary under $RepoRoot, or under CSVM_DATA_ROOT when this tree has none. Returns the first
# candidate even when it is missing, so the caller's error names the expected path.
function Get-GodotExe {
    param([Parameter(Mandatory = $true)][string]$RepoRoot, [switch]$Console)
    $rel = Get-GodotRel -Console:$Console
    $exe = Join-Path $RepoRoot $rel
    if ((-not (Test-Path $exe)) -and $env:CSVM_DATA_ROOT) {
        $borrowed = Join-Path $env:CSVM_DATA_ROOT $rel
        if (Test-Path $borrowed) { return $borrowed }
    }
    return $exe
}
