# The goldens' baseline: what this machine draws for the commit a tree is judged against. No pixel or
# hash of it is committed, since both belong to one GPU, one driver and one install (a German game
# draws other menus). RunTests.ps1's goldens stage renders what is missing and compares.
#
# The cache is csvm-goldens/ in the common git directory, so every worktree shares it and no commit
# can reach it: <machine key>/<code key>/<shot>-<definition>.png and .json. The code key is the content
# of CSVM/, so a landed branch's own renders are the next baseline.
#
# Takes no parameters, so dot-sourcing it binds nothing in the caller. Needs TreeStampCore.ps1.
# Pure ASCII on purpose (PROJECT_CONTEXT.md).

$GoldenCodePaths = @('CSVM')
$GoldenBaseKeepDays = 14

function Get-GoldenTextKey {
    param([string]$Text)
    $sha = [System.Security.Cryptography.SHA1]::Create()
    try { $bytes = $sha.ComputeHash([System.Text.Encoding]::UTF8.GetBytes($Text)) } finally { $sha.Dispose() }
    return (-join ($bytes | ForEach-Object { $_.ToString('x2') })).Substring(0, 16)
}

# git's first output line, or '' when it fails; its stderr never ends a caller running under Stop.
function Get-GoldenGitLine {
    param([string]$Root, [string[]]$Arguments)
    $ErrorActionPreference = 'Continue'
    # Collected first: a pipeline cut short leaves no exit code to read.
    $lines = @(git -C $Root @Arguments 2>$null)
    if ($LASTEXITCODE -ne 0 -or $lines.Count -eq 0) { return '' }
    return ([string]$lines[0]).Trim()
}

<#
.SYNOPSIS
The commit $Root's tree is judged against, or '' when there is no main to find one on.
It is the published main the tree grew from, or the newest landing since that carries a green stamp.
Local main alone is not a baseline: Land.ps1 lands a queued branch on -Quick, which renders nothing.
#>
function Get-GoldenBaseCommit {
    param([string]$Root)
    $published = ''
    foreach ($ref in 'upstream/main', 'origin/main', 'main') {
        $published = Get-GoldenGitLine $Root @('merge-base', 'HEAD', $ref)
        if ($published) { break }
    }
    if (-not $published) { return '' }
    $local = Get-GoldenGitLine $Root @('merge-base', 'HEAD', 'main')
    if (-not $local) { return $published }
    $ErrorActionPreference = 'Continue'
    $own = Get-TreeKey -Root $Root -Paths $GreenKeyPaths
    foreach ($sha in @(git -C $Root rev-list --first-parent "$published..$local" 2>$null)) {
        $key = Get-TreeKey -Root $Root -Paths $GreenKeyPaths -Commit $sha
        # The tree's own content is no baseline for itself.
        if ($key -ne $own -and (Get-TreeStamp -Root $Root -Kind 'green' -Key $key)) { return $sha }
    }
    return $published
}

# The shots the commits since $Base say they move on purpose, one "Goldens: a, b" line per commit;
# a reason in parentheses after the names is not read.
function Get-GoldenDeclared {
    param([string]$Root, [string]$Base)
    $ErrorActionPreference = 'Continue'
    return @(git -C $Root log --format=%B "$Base..HEAD" 2>$null | ForEach-Object {
        if ($_ -cmatch '^Goldens:([^(]*)') { $Matches[1] -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ } }
    } | Sort-Object -Unique)
}

# What draws the pictures besides the code: the adapters and their drivers, the Godot build and the
# game files. An install the engine finds by itself is not listed here; the source a shot's log names
# (Get-GoldenSource) catches a change of that one.
# shortcut: off Windows the driver is known by the kernel release only; read the Mesa version when a
# driver update there moves shots.
function Get-GoldenMachineKey {
    param([string]$GodotExe, [string]$DataRoot)
    $parts = @()
    if ([Environment]::OSVersion.Platform -eq 'Win32NT') {
        $parts += @(Get-CimInstance Win32_VideoController | ForEach-Object { "$($_.Name) $($_.DriverVersion)" } | Sort-Object)
    } else {
        $parts += [Environment]::OSVersion.VersionString
    }
    $exe = Get-Item -LiteralPath $GodotExe
    $parts += "$($exe.Name) $($exe.Length)"
    foreach ($place in $env:CSVM_INSTALL_ROOT, (Join-Path $DataRoot 'CrimsonSkiesGame')) {
        if (-not $place -or -not (Test-Path -LiteralPath $place)) { continue }
        $parts += $place
        $parts += @(Get-ChildItem -LiteralPath $place -Recurse -File | Sort-Object FullName |
            ForEach-Object { "$($_.FullName) $($_.Length) $($_.LastWriteTimeUtc.Ticks)" })
    }
    return Get-GoldenTextKey ($parts -join "`n")
}

# The install a shot's log says it read, or ''.
function Get-GoldenSource {
    param([string]$Log)
    $line = Select-String -LiteralPath $Log -Pattern '\] rof: (\d+ files from .+) in \d+ ms' | Select-Object -First 1
    if ($line) { return $line.Matches[0].Groups[1].Value }
    return ''
}

# One shot's command line as a name: a shot whose frame, size or args changed is a new shot.
function Get-GoldenShotId {
    param($Shot, [string]$Size)
    return "$($Shot.name)-$(Get-GoldenTextKey ((@([string][int]$Shot.frame, $Size) + @($Shot.args)) -join "`n"))"
}

# The shots of $Commit's own manifest by name, each as its id.
function Get-GoldenShotIds {
    param([string]$Root, [string]$Commit)
    $ErrorActionPreference = 'Continue'
    $ids = @{}
    $text = @(git -C $Root show "${Commit}:analysis/goldens/manifest.json" 2>$null) -join "`n"
    if (-not $text) { return $ids }
    $doc = $text | ConvertFrom-Json
    foreach ($shot in @($doc.shots)) { $ids[[string]$shot.name] = Get-GoldenShotId $shot $doc.size }
    return $ids
}

function Get-GoldenCacheRoot {
    param([string]$Root)
    $common = Get-GoldenGitLine $Root @('rev-parse', '--git-common-dir')
    if (-not $common) { return '' }
    if (-not [System.IO.Path]::IsPathRooted($common)) { $common = Join-Path $Root $common }
    return Join-Path $common 'csvm-goldens'
}

# A cached shot: its json's fields and the PNG's path, or $null.
function Get-GoldenCached {
    param([string]$Dir, [string]$Id)
    $png = Join-Path $Dir "$Id.png"
    $json = Join-Path $Dir "$Id.json"
    if (-not (Test-Path -LiteralPath $json) -or -not (Test-Path -LiteralPath $png)) { return $null }
    try { $entry = [System.IO.File]::ReadAllText($json) | ConvertFrom-Json } catch { return $null }
    if (-not $entry.hash) { return $null }
    return ($entry | Add-Member -NotePropertyName png -NotePropertyValue $png -PassThru)
}

# The PNG first: an entry exists once its json does. One already there is kept, so every tree of one
# code key is judged against the same frame.
function Save-GoldenCached {
    param([string]$Dir, [string]$Id, [string]$Png, $Fields)
    if (Get-GoldenCached $Dir $Id) { return }
    $null = New-Item -ItemType Directory -Path $Dir -Force
    Copy-Item -LiteralPath $Png -Destination (Join-Path $Dir "$Id.png") -Force
    [System.IO.File]::WriteAllText((Join-Path $Dir "$Id.json"), (ConvertTo-Json -InputObject $Fields -Compress), (New-Object System.Text.UTF8Encoding($false)))
}

# Marks $Dir used and drops the code keys nobody has used for $GoldenBaseKeepDays.
function Update-GoldenCache {
    param([string]$CacheRoot, [string]$Dir)
    if (Test-Path -LiteralPath $Dir) { (Get-Item -LiteralPath $Dir).LastWriteTime = Get-Date }
    $cutoff = (Get-Date).AddDays(-$GoldenBaseKeepDays)
    Get-ChildItem -LiteralPath $CacheRoot -Directory -ErrorAction SilentlyContinue | Get-ChildItem -Directory |
        Where-Object { $_.LastWriteTime -lt $cutoff } | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
}

# One renderer of baselines at a time, across worktrees: the tree it builds in is shared. The lock
# goes with the process. $null when it was not free within $TimeoutSec.
function Enter-GoldenBaseLock {
    param([string]$CacheRoot, [int]$TimeoutSec = 3600)
    $null = New-Item -ItemType Directory -Path $CacheRoot -Force
    $watch = [System.Diagnostics.Stopwatch]::StartNew()
    $said = $false
    while ($true) {
        try {
            return [System.IO.File]::Open((Join-Path $CacheRoot 'lock'), [System.IO.FileMode]::OpenOrCreate, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None)
        } catch [System.IO.IOException] {
            if ($watch.Elapsed.TotalSeconds -ge $TimeoutSec) { return $null }
            if (-not $said) { Write-Host '  baseline: another run is rendering one; waiting for it' -ForegroundColor DarkGray; $said = $true }
            Start-Sleep -Seconds 1
        }
    }
}

# $Commit checked out in the shared baseline tree, .claude/worktrees/goldens-base of the main
# checkout, which CleanScratch.ps1 may sweep at any time. Returns its path; throws when git refuses.
function Set-GoldenBaseTree {
    param([string]$Root, [string]$CacheRoot, [string]$Commit)
    $ErrorActionPreference = 'Continue'
    $tree = Join-Path (Split-Path (Split-Path $CacheRoot -Parent) -Parent) '.claude/worktrees/goldens-base'
    if (Test-Path -LiteralPath (Join-Path $tree '.git')) {
        $out = git -C $tree checkout --quiet --force --detach $Commit 2>&1
    } else {
        $out = git -C $Root worktree add --quiet --force --detach $tree $Commit 2>&1
    }
    if ($LASTEXITCODE -ne 0) { throw "the baseline tree $tree could not be set to ${Commit}: $($out -join ' ')" }
    return (Get-Item -LiteralPath $tree).FullName
}
