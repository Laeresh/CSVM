<#
.SYNOPSIS
    The pre-release Linux check: the players' tarball unpacked in WSL, the author's install copied into
    a fresh data root with that build's own --copy-game-files, and a chapter's world loaded from it.
    Then the in-engine suites run headless from the same commit's tarball with tests, reading that
    copy in place. Any failure fails the check.

.DESCRIPTION
    The Linux sibling of sandbox\PublicRelease.ps1. That driver runs a zip inside Windows Sandbox;
    this one runs on the host and drives WSL (Debian), because a Linux tarball needs a Linux
    machine and WSL's Vulkan is too weak to render, so everything here is --headless.

    Stages, each reported PASS/FAIL in RunTests.ps1's style:
      payload      the archive's listing against packaging/MANIFEST.md's Linux table: every row
                   present, nothing at the root the table does not name, CSVM.x86_64
                   marked -rwxr-xr-x, and LICENSE-thirdparty.txt stamped for the linux-x64
                   runtime pack, naming nothing of Windows', no top-level text file (one
                   without a NUL byte) carrying a CR, and no engine suite in CSVM.dll
      copy         ./CSVM.x86_64 --headless -- --copy-game-files=<install> into a fresh data root,
                   the Copy then play step a player's source screen offers: exit 0 and the copy's
                   ZBD folder at <data root>/CrimsonSkiesGame
      start        the same build flying the free camera over C1's world out of that data root: exit
                   0, the session's startup line, and no error of the game's own. The suites never
                   run in the archive a player gets, so this is what shows that it starts. The build
                   must also refuse --run-tests, saying that it holds none
      engine       (unless -NoSuites) the tarball with tests: --run-tests over that same data root,
                   whose game files every session reads in place, in -Shards processes,
                   split by the harness's own shard:<i>/<n> term over
                   analysis/engine-suite-weights.json, so the suite list is the registry's and
                   never a copy of it; on the safe render thread (see the shard launch). When the
                   tree holds an extraction's extracted\C1\gamez.zip, that one file is copied into
                   the data root first, the input the modding-folder suite edits

    A stage that fails does not stop the ones after it that can still run: a tarball whose CSVM.x86_64
    lost its bit fails the payload stage AND shows what the copy does with it.

    Everything in the distro lives under ~/csvm-linux-check (wiped at the start of each run, left
    behind for inspection), with XDG_DATA_HOME, XDG_CONFIG_HOME and XDG_CACHE_HOME pointed into it,
    one set per process, so the distro user's ~/.local/share/godot is never touched and parallel
    shards share no user:// state. The run's listing, logs and reports are copied to
    .scratch\linux-check\<timestamp>\.

.PARAMETER Tarball
    The tarball to check. Default: .scratch\CSVM-v<version>-linux-x64.tar.gz, the name
    ExportRelease.ps1 -Linux gives it, the version read from CSVM/project.godot.

.PARAMETER TestTarball
    The same commit's tarball with the engine suites in it. Default: the name ExportRelease.ps1
    -Linux gives it, -Tarball's with -tests before the extension. Not read under -NoSuites.

.PARAMETER Install
    The original game's installed folder (Windows path). Default: CrimsonSkiesGame\ under this
    tree, or under the tree CSVM_DATA_ROOT names when this one has none (a worktree).

.PARAMETER Shards
    Concurrent engine processes. Default 6, RunTests.ps1's measured default for a full run.

.PARAMETER NoSuites
    Stop after the payload, copy and start stages: the release check proper, without the engine
    suites.

.PARAMETER ShardTimeoutSec
    Per-process watchdog, in seconds. Default 900.

.EXAMPLE
    .\sandbox\LinuxRelease.ps1
    The tarball ExportRelease.ps1 -Linux just built, unpacked and tested in WSL.

.EXAMPLE
    .\sandbox\LinuxRelease.ps1 -Tarball Z:\somewhere\CSVM-v0.2.0-linux-x64.tar.gz -NoSuites
#>
param(
    [string]$Tarball = "",
    [string]$TestTarball = "",
    [string]$Install = "",
    [int]$Shards = 6,
    [switch]$NoSuites,
    [int]$ShardTimeoutSec = 900,
    [string]$Distro = "Debian"
)

$ErrorActionPreference = "Stop"
$Inv = [Globalization.CultureInfo]::InvariantCulture
$RepoRoot = Split-Path $PSScriptRoot -Parent
$Utf8 = New-Object System.Text.UTF8Encoding($false)

# The suites that cannot pass in a headless process by construction ($HeadlessOnly) and the
# engine error lines only a headless process or the release template prints ($HeadlessEngineErrors),
# each with its reason. They live in analysis/headless-limits.json. RunCiSuites.ps1 reads it too, but
# not the release template's lines, which no editor binary prints. The readme says what admits an entry.
$headlessLimits = [IO.File]::ReadAllText((Join-Path $RepoRoot "analysis\headless-limits.json"), $Utf8) | ConvertFrom-Json
$HeadlessOnly = [ordered]@{}
foreach ($p in $headlessLimits.headlessOnly.PSObject.Properties) { $HeadlessOnly[$p.Name] = [string]$p.Value }
$HeadlessEngineErrors = [ordered]@{}
foreach ($map in "headlessEngineErrors", "releaseEngineErrors") {
    foreach ($p in $headlessLimits.$map.PSObject.Properties) { $HeadlessEngineErrors[$p.Name] = [string]$p.Value }
}

function Write-Banner([string]$Text) {
    Write-Host ""
    Write-Host "== $Text ==" -ForegroundColor Cyan
}

function Get-StatusColor([string]$Status) {
    if ($Status -eq "PASS") { return "Green" }
    if ($Status -eq "FAIL") { return "Red" }
    return "Yellow"
}

$Stages = New-Object System.Collections.ArrayList
$Unchecked = New-Object System.Collections.ArrayList
function Add-Stage([string]$Name, [string]$Status, [double]$Seconds, [string]$Detail) {
    $null = $Stages.Add([pscustomobject]@{ Name = $Name; Status = $Status; Seconds = $Seconds; Detail = $Detail })
}

# --- inputs -------------------------------------------------------------------------------------

if (-not $Tarball) {
    $godot = [IO.File]::ReadAllText((Join-Path $RepoRoot "CSVM\project.godot"))
    if ($godot -notmatch '(?m)^config/version="([^"]+)"') {
        throw "No application/config/version in CSVM\project.godot; pass -Tarball."
    }
    $Tarball = Join-Path $RepoRoot ".scratch\CSVM-v$($Matches[1])-linux-x64.tar.gz"
}
if (-not (Test-Path $Tarball)) {
    throw "Tarball not found at $Tarball -- build it with .\scripts\ExportRelease.ps1 -Linux, or pass -Tarball."
}
$Tarball = (Resolve-Path $Tarball).Path
if (-not $NoSuites) {
    if (-not $TestTarball) { $TestTarball = $Tarball -replace '\.tar\.gz$', '-tests.tar.gz' }
    if ($TestTarball -eq $Tarball -or -not (Test-Path $TestTarball)) {
        throw "The tarball with the engine suites is not at $TestTarball -- ExportRelease.ps1 -Linux builds it beside " +
            "the players'; pass -TestTarball, or -NoSuites to leave the suites out."
    }
    $TestTarball = (Resolve-Path $TestTarball).Path
}

if (-not $Install) {
    $candidates = @(Join-Path $RepoRoot "CrimsonSkiesGame")
    if ($env:CSVM_DATA_ROOT) { $candidates += Join-Path $env:CSVM_DATA_ROOT "CrimsonSkiesGame" }
    $Install = $candidates | Where-Object { Test-Path (Join-Path $_ "ZBD") } | Select-Object -First 1
    if (-not $Install) {
        throw "No original install found at $($candidates -join ' or ') -- pass -Install."
    }
}
$Install = (Resolve-Path $Install).Path

$Weights = Join-Path $RepoRoot "analysis\engine-suite-weights.json"
if (-not $NoSuites -and -not (Test-Path $Weights)) {
    throw "No $Weights; the shards are planned from it."
}

# The modding-folder suite skips without an extraction's C1 gamez output in the data root; the
# rest of an extraction is not read, so only that file goes in. "-" stands for none, since
# PowerShell 5.1 drops an empty native argument.
$modRoots = @($RepoRoot)
if ($env:CSVM_DATA_ROOT) { $modRoots += $env:CSVM_DATA_ROOT }
$ModZip = $modRoots | ForEach-Object { Join-Path $_ "extracted\C1\gamez.zip" } | Where-Object { Test-Path $_ } | Select-Object -First 1

# packaging/MANIFEST.md's Linux table is the statement of what the tarball holds, so the
# expected listing is read from it rather than restated here. Each backticked name in a row's
# first cell is one entry; a name ending in / is a folder that must hold at least one file, and a
# name with a * is a pattern that must match at least one file.
$manifestText = [IO.File]::ReadAllText((Join-Path $RepoRoot "packaging\MANIFEST.md"), $Utf8)
$linuxPart = $manifestText.Substring($manifestText.IndexOf("## Linux tarball"))
# The Linux table ends at the next section (the macOS zip's), whose names the tarball never holds.
$nextSection = $linuxPart.IndexOf("`n## ")
if ($nextSection -gt 0) { $linuxPart = $linuxPart.Substring(0, $nextSection) }
$Expected = @()
foreach ($row in ($linuxPart -split "`n" | Where-Object { $_ -match '^\|' })) {
    $first = ($row -split '\|')[1]
    if ($first -match '^\s*-+\s*$' -or $first -match 'Tarball path') { continue }
    foreach ($m in [regex]::Matches($first, '`([^`]+)`')) { $Expected += $m.Groups[1].Value }
}
if ($Expected.Count -lt 5) {
    throw "Read only $($Expected.Count) payload names from packaging\MANIFEST.md's Linux table; its layout changed."
}

try {
    & wsl.exe -d $Distro --exec true
    $wslExit = $LASTEXITCODE
} catch { $wslExit = -1 }
if ($wslExit -ne 0) {
    throw "WSL distro '$Distro' is not reachable (wsl.exe -d $Distro) -- one-time setup: 'wsl --install -d Debian'."
}

# Godot's Linux build loads fontconfig for system fonts and logs an engine error on every lookup
# without it. Every desktop distribution and SteamOS ship it; a minimal WSL Debian does not.
$ldconfig = @(& wsl.exe -d $Distro --exec /sbin/ldconfig -p)
if (-not ($ldconfig | Where-Object { $_ -match 'libfontconfig\.so\.1' })) {
    throw "WSL distro '$Distro' has no libfontconfig.so.1 -- one-time setup: 'sudo apt install libfontconfig1' " +
        "inside it (a player's system has it; without it every text lookup logs an engine error)."
}

function ConvertTo-WslPath([string]$Path) {
    $wslPath = (& wsl.exe -d $Distro --exec wslpath -u $Path)
    if ($LASTEXITCODE -ne 0 -or -not $wslPath) { throw "wslpath could not translate $Path for WSL." }
    return $wslPath.Trim()
}

$Stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$OutDir = Join-Path $RepoRoot ".scratch\linux-check\$Stamp"
New-Item -ItemType Directory -Force $OutDir | Out-Null

# PowerShell 5.1 mangles embedded double quotes in a native command's arguments, so the WSL side
# is one script file with LF endings and its inputs passed as plain arguments, as ExportRelease.ps1
# does for its pack step. Each stage writes its own files into the host folder and its exit code
# into <stage>.exit; the verdicts are all drawn here, from those files.
$checkScript = Join-Path $OutDir "linux-check.sh"
$sh = @'
set -u
tarball="$1"; install="$2"; out="$3"; shards="$4"; suites="$5"; weights="$6"; timeout_s="$7"; modzip="$8"; testtarball="$9"
# bash's own notices (a child's "Segmentation fault") go to a file: native stderr reaching a
# PowerShell caller that redirects it is a terminating error there.
exec 2>"$out/bash.stderr"
root="$HOME/csvm-linux-check"
game="$root/game"; suitegame="$root/game-tests"; data="$root/data"
# The previous run is kept for inspection until this one starts.
rm -rf -- "$root"
mkdir -p "$game" "$suitegame" "$data"

xdg() {
  export XDG_DATA_HOME="$root/xdg/$1/data" XDG_CONFIG_HOME="$root/xdg/$1/config" XDG_CACHE_HOME="$root/xdg/$1/cache"
  mkdir -p "$XDG_DATA_HOME" "$XDG_CONFIG_HOME" "$XDG_CACHE_HOME"
}

tar --list --verbose --gzip --file="$tarball" > "$out/listing.txt" 2>&1
echo $? > "$out/listing.exit"
tar --extract --gzip --file="$tarball" --directory="$game" > "$out/unpack.log" 2>&1
echo $? > "$out/unpack.exit"
[ -f "$game/LICENSE-thirdparty.txt" ] && cp -- "$game/LICENSE-thirdparty.txt" "$out/LICENSE-thirdparty.txt"
# Each top-level file with no NUL byte is text; its carriage-return count goes to textfiles.txt.
: > "$out/textfiles.txt"
for f in "$game"/*; do
  [ -f "$f" ] || continue
  [ "$(tr -dc '\000' < "$f" | head -c 1 | wc -c)" = "0" ] || continue
  printf '%s %s\n' "$(basename -- "$f")" "$(tr -dc '\r' < "$f" | wc -c)" >> "$out/textfiles.txt"
done
# The namespace of the engine suites stands in an assembly's metadata as plain text.
grep -a -c -F 'CSVM.Testing' "$game/data_CSVM_linuxbsd_x86_64/CSVM.dll" > "$out/suites.count" 2>/dev/null
cd "$game" || exit 0

xdg copy
start=$(date +%s)
timeout -k 10 "$timeout_s" ./CSVM.x86_64 --headless -- --copy-game-files="$install" --data-root="$data" > "$out/copy.log" 2>&1
echo $? > "$out/copy.exit"
echo $(( $(date +%s) - start )) > "$out/copy.seconds"
copied="$data/CrimsonSkiesGame"
if [ -d "$copied/ZBD" ]; then echo 1 > "$out/copy.zbd"; else echo 0 > "$out/copy.zbd"; fi
find "$copied" -type f 2>/dev/null | wc -l > "$out/copy.files"
du -sm "$copied" 2>/dev/null | cut -f1 > "$out/copy.mb"

[ "$(cat "$out/copy.exit")" = "0" ] || exit 0

# --render-thread safe for the reason given at the shard launch. --quit-after counts main loop
# iterations, and the session is built within the first ones.
xdg start
start=$(date +%s)
timeout -k 10 "$timeout_s" ./CSVM.x86_64 --headless --render-thread safe --quit-after 600 -- --freecam --chapter=C1 --det --mute \
  --data-root="$data" > "$out/start.log" 2>&1
echo $? > "$out/start.exit"
echo $(( $(date +%s) - start )) > "$out/start.seconds"
timeout -k 10 "$timeout_s" ./CSVM.x86_64 --headless -- --run-tests --data-root="$data" > "$out/refuse.log" 2>&1
echo $? > "$out/refuse.exit"

[ "$suites" = "1" ] || exit 0
tar --extract --gzip --file="$testtarball" --directory="$suitegame" > "$out/unpack-tests.log" 2>&1
echo $? > "$out/unpack-tests.exit"
cd "$suitegame" || exit 0

if [ "$modzip" != "-" ]; then
  mkdir -p "$data/extracted/C1" && cp -- "$modzip" "$data/extracted/C1/gamez.zip"
fi
mkdir -p analysis
cp "$weights" analysis/engine-suite-weights.json
start=$(date +%s)
k=1
while [ "$k" -le "$shards" ]; do
  (
    xdg "shard$k"
    # No --log-file: an exported build cannot see Godot's own flags from managed code, so the
    # harness screens the engine log at user://logs/godot.log, which this process owns alone.
    # Each shard's own port block, below Linux's ephemeral range, as RunTests.ps1 hands them.
    # --render-thread safe: Godot 4.7's headless dummy renderer keeps its mesh, material and
    # texture RIDs in tables that are not thread-safe, and the separate render thread allocates
    # them on the calling thread. The tables corrupt (null mesh/material errors, wrong or
    # uninitialized RIDs, a crash at exit). Fixed upstream in godotengine/godot#121958 (4.8);
    # drop the flag on that upgrade. The render thread's hand-offs are the windowed battery's.
    timeout -k 10 "$timeout_s" ./CSVM.x86_64 --headless --render-thread safe -- --run-tests="shard:$k/$shards" --data-root="$data" \
      --net-port-base=$((30000 + (k - 1) * 100)) > "$out/shard$k.out" 2>&1
    echo $? > "$out/shard$k.exit"
  ) &
  k=$((k + 1))
done
wait
echo $(( $(date +%s) - start )) > "$out/engine.seconds"
k=1
while [ "$k" -le "$shards" ]; do
  report=$(find "$root/xdg/shard$k" "$suitegame/.scratch" -name test-report.json -path "*shard${k}of${shards}*" 2>/dev/null | head -n 1)
  if [ -z "$report" ] && [ "$shards" = "1" ] && [ -f "$suitegame/.scratch/test-report.json" ]; then
    report="$suitegame/.scratch/test-report.json"
  fi
  if [ -n "$report" ]; then cp "$report" "$out/shard$k.report.json"; fi
  log="$root/xdg/shard$k/data/godot/app_userdata/CSVM/logs/godot.log"
  if [ -f "$log" ]; then cp "$log" "$out/shard$k.godot.log"; fi
  k=$((k + 1))
done
exit 0
'@
[IO.File]::WriteAllText($checkScript, ($sh -replace "`r`n", "`n"), $Utf8)

Write-Banner "Linux release check in WSL ($Distro)"
Write-Host "  tarball  $Tarball"
Write-Host "  tests    $(if ($NoSuites) { 'none (-NoSuites)' } else { $TestTarball })"
Write-Host "  install  $Install"
Write-Host "  modding  $(if ($ModZip) { $ModZip } else { 'no extracted\C1\gamez.zip, modding-folder skips' })"
Write-Host "  output   $OutDir"
$watch = [Diagnostics.Stopwatch]::StartNew()
$ErrorActionPreference = "Continue"
& wsl.exe -d $Distro --exec bash (ConvertTo-WslPath $checkScript) (ConvertTo-WslPath $Tarball) `
    (ConvertTo-WslPath $Install) (ConvertTo-WslPath $OutDir) $Shards $(if ($NoSuites) { "0" } else { "1" }) `
    (ConvertTo-WslPath $Weights) $ShardTimeoutSec $(if ($ModZip) { ConvertTo-WslPath $ModZip } else { "-" }) `
    $(if ($NoSuites) { "-" } else { ConvertTo-WslPath $TestTarball })
$wslRun = $LASTEXITCODE
$ErrorActionPreference = "Stop"
$totalSeconds = $watch.Elapsed.TotalSeconds
if ($wslRun -ne 0) {
    throw "The WSL side of the check exited $wslRun before writing its results; see $OutDir."
}

function Read-Exit([string]$Name) {
    $path = Join-Path $OutDir "$Name.exit"
    if (-not (Test-Path $path)) { return $null }
    return [int]([IO.File]::ReadAllText($path).Trim())
}
function Read-Number([string]$Name) {
    $path = Join-Path $OutDir $Name
    if (-not (Test-Path $path)) { return 0 }
    $text = [IO.File]::ReadAllText($path).Trim()
    if ($text -match '^\d+$') { return [int]$text }
    return 0
}

# --- payload ------------------------------------------------------------------------------------

Write-Banner "payload"
$problems = @()
$listing = @()
if ((Read-Exit "listing") -ne 0) {
    $problems += "tar could not list the archive: $([IO.File]::ReadAllText((Join-Path $OutDir 'listing.txt')).Trim())"
} else {
    # GNU tar's verbose line: mode, owner/group, size, date, time, name. Names carry no spaces.
    foreach ($line in [IO.File]::ReadAllLines((Join-Path $OutDir "listing.txt"))) {
        $parts = $line -split '\s+'
        if ($parts.Count -lt 6) { continue }
        $listing += [pscustomobject]@{ Mode = $parts[0]; Name = $parts[-1].TrimEnd('/') ; IsDir = $parts[0].StartsWith('d') }
    }
    $files = @($listing | Where-Object { -not $_.IsDir })
    foreach ($name in $Expected) {
        if ($name.EndsWith('/')) {
            $prefix = $name
            if (-not ($files | Where-Object { $_.Name.StartsWith($prefix) })) {
                $problems += "MANIFEST.md names the folder $name, and the archive holds no file under it"
            }
        } elseif ($name.Contains('*')) {
            if (-not ($files | Where-Object { $_.Name -like $name })) {
                $problems += "MANIFEST.md names $name, and no file in the archive matches it"
            }
        } elseif (-not ($files | Where-Object { $_.Name -eq $name })) {
            $problems += "MANIFEST.md names $name, and the archive does not carry it"
        }
    }
    foreach ($entry in $files) {
        $covered = $Expected | Where-Object {
            ($_ -eq $entry.Name) -or ($_.EndsWith('/') -and $entry.Name.StartsWith($_)) -or
                ($_.Contains('*') -and $entry.Name -like $_)
        }
        if (-not $covered) {
            $problems += "the archive carries $($entry.Name), which MANIFEST.md's Linux table does not name"
        }
    }
    foreach ($exe in @("CSVM.x86_64")) {
        $entry = $files | Where-Object { $_.Name -eq $exe } | Select-Object -First 1
        if ($entry -and $entry.Mode -ne '-rwxr-xr-x') {
            $problems += "$exe is $($entry.Mode) in the archive, not -rwxr-xr-x: a player's unpack cannot run it"
        }
    }
}
if ((Read-Exit "unpack") -ne 0) {
    $problems += "the archive did not unpack: $([IO.File]::ReadAllText((Join-Path $OutDir 'unpack.log')).Trim())"
}
# The notice must speak for what this archive ships: the linux-x64 runtime pack, stated as the
# header stamp packaging\BuildThirdPartyNotices.ps1 -Linux writes, and none of the Windows
# payload's names. The zip's notice, shipped here by mistake, fails on both counts.
$noticePath = Join-Path $OutDir "LICENSE-thirdparty.txt"
if (Test-Path $noticePath) {
    $notice = [IO.File]::ReadAllText($noticePath, $Utf8)
    foreach ($stamp in @(".NET runtime pack: Microsoft.NETCore.App.Runtime.linux-x64")) {
        if ($notice.IndexOf($stamp, [StringComparison]::Ordinal) -lt 0) {
            $problems += "LICENSE-thirdparty.txt does not state '$stamp': it was not assembled for the Linux payload"
        }
    }
    foreach ($marker in @("win-x64", "data_CSVM_windows_x86_64", "CSVM.exe", "osx-arm64", "CSVM.app")) {
        if ($notice.IndexOf($marker, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
            $problems += "LICENSE-thirdparty.txt names '$marker', which is another platform's payload's"
        }
    }
}
# Linux text is LF. A CRLF file reads with a stray ^M on every line in a terminal pager or editor,
# and is what the autocrlf checkout hands the export unless it stages the committed bytes.
$textFiles = Join-Path $OutDir "textfiles.txt"
$textCount = 0
if (Test-Path $textFiles) {
    foreach ($line in [IO.File]::ReadAllLines($textFiles)) {
        if ($line -notmatch '^(\S+) (\d+)$') { continue }
        $textCount++
        if ([int]$Matches[2] -gt 0) {
            $problems += "$($Matches[1]) carries $($Matches[2]) carriage return(s): a Linux text file must be LF only"
        }
    }
}
if ($textCount -eq 0 -and (Read-Exit "unpack") -eq 0) {
    $problems += "found no top-level text file to check for carriage returns (textfiles.txt is empty)"
}
# grep -c prints 0 for none, and nothing at all when the assembly is not there.
$suiteCount = Join-Path $OutDir "suites.count"
$suiteLines = if (Test-Path $suiteCount) { [IO.File]::ReadAllText($suiteCount).Trim() } else { "" }
if ($suiteLines -ne "0") {
    $problems += if ($suiteLines) { "CSVM.dll holds the engine suites (CSVM.Testing): this is not the players' build" }
        else { "data_CSVM_linuxbsd_x86_64/CSVM.dll could not be read" }
}
$fileCount = @($listing | Where-Object { -not $_.IsDir }).Count
foreach ($p in $problems) { Write-Host "  !! $p" -ForegroundColor Red }
Add-Stage "payload" $(if ($problems.Count -eq 0) { "PASS" } else { "FAIL" }) 0 `
    ("{0} file(s), {1} manifest name(s), {2} top-level text file(s){3}" -f $fileCount, $Expected.Count, $textCount, $(if ($problems.Count) { "; $($problems.Count) problem(s)" } else { "" }))

# --- copy ---------------------------------------------------------------------------------------

Write-Banner "copy"
$copyExit = Read-Exit "copy"
$copyLog = Join-Path $OutDir "copy.log"
$copied = (Read-Number "copy.zbd") -eq 1
if ($null -eq $copyExit) {
    Add-Stage "copy" "FAIL" 0 "did not run: the archive did not unpack"
} else {
    if (Test-Path $copyLog) {
        [IO.File]::ReadAllLines($copyLog) | Where-Object { $_ -match 'game files: copied|is not in' } |
            ForEach-Object { Write-Host "  $($_.Trim())" -ForegroundColor DarkGray }
    }
    $ok = ($copyExit -eq 0) -and $copied
    if (-not $ok) {
        Write-Host "  !! --copy-game-files exited $copyExit, ZBD copied: $copied; the log's last lines:" -ForegroundColor Red
        if (Test-Path $copyLog) {
            [IO.File]::ReadAllLines($copyLog) | Select-Object -Last 12 | ForEach-Object { Write-Host "     $_" -ForegroundColor Red }
        }
    }
    Add-Stage "copy" $(if ($ok) { "PASS" } else { "FAIL" }) (Read-Number "copy.seconds") `
        ("exit {0}, ZBD copied={1}, {2} files, {3} MB" -f $copyExit, $copied, (Read-Number "copy.files"), (Read-Number "copy.mb"))
}

# --- start --------------------------------------------------------------------------------------

Write-Banner "start"
if ($copyExit -ne 0 -or -not $copied) {
    Add-Stage "start" "FAIL" 0 "did not run: the copy failed"
} else {
    $problems = @()
    $startExit = Read-Exit "start"
    $startLines = @([IO.File]::ReadAllLines((Join-Path $OutDir "start.log")))
    # A load that fails still exits 0 and prints the line, with no first frame in it.
    $session = $startLines | Where-Object { $_ -match '\[perf\] startup mode=\S+ chapter=C1 .*first_frame=\d' } | Select-Object -First 1
    if ($startExit -ne 0) { $problems += "the players' build exited $startExit; see start.log" }
    if (-not $session) { $problems += "no '[perf] startup ... chapter=C1' line with a first frame: the world was not built; see start.log" }
    # The game's own errors and a managed exception. The engine's error lines are the engine stage's to
    # judge, which knows the ones a headless process prints.
    $errors = @($startLines | Where-Object { $_ -match '^ERROR \[|^(SCRIPT )?ERROR: System\.|Unhandled exception' })
    foreach ($e in ($errors | Select-Object -First 5)) { $problems += "start.log: $e" }
    $refuseExit = Read-Exit "refuse"
    $refused = @([IO.File]::ReadAllLines((Join-Path $OutDir "refuse.log")) | Where-Object { $_ -match 'holds no test suites' }).Count -gt 0
    if ($refuseExit -ne 2 -or -not $refused) {
        $problems += "--run-tests exited $refuseExit $(if ($refused) { 'after' } else { 'without' }) saying that this build holds no test suites; see refuse.log"
    }
    if ($session) { Write-Host "  $($session.Trim())" -ForegroundColor DarkGray }
    foreach ($p in $problems) { Write-Host "  !! $p" -ForegroundColor Red }
    Add-Stage "start" $(if ($problems.Count -eq 0) { "PASS" } else { "FAIL" }) (Read-Number "start.seconds") `
        ("exit {0}, world built={1}, --run-tests refused={2}, {3} error line(s)" -f $startExit, [bool]$session, $refused, $errors.Count)
}

# --- engine -------------------------------------------------------------------------------------

$suiteRows = @()
if ($NoSuites) {
    $null = $Unchecked.Add("the in-engine suites did not run (-NoSuites)")
} elseif ($copyExit -ne 0 -or -not $copied) {
    Add-Stage "engine" "FAIL" 0 "did not run: the copy failed"
} elseif ((Read-Exit "unpack-tests") -ne 0) {
    Add-Stage "engine" "FAIL" 0 "did not run: the tarball with tests did not unpack; see unpack-tests.log"
} else {
    Write-Banner "engine ($Shards shard(s), headless)"
    $problems = @()
    $seen = @{}
    $totals = @{}
    $allowSeen = @{}
    $allowMax = @{}
    $allowWhy = @{}
    $unexpected = [ordered]@{}
    $headlessErrors = [ordered]@{}
    foreach ($k in 1..$Shards) {
        $label = "shard $k/$Shards"
        $exit = Read-Exit "shard$k"
        $reportPath = Join-Path $OutDir "shard$k.report.json"
        if ($exit -eq 124) {
            $problems += "${label}: timed out after ${ShardTimeoutSec}s"
        }
        if (-not (Test-Path $reportPath)) {
            $problems += "${label}: exited $exit with no report; see shard$k.out"
            continue
        }
        $json = [IO.File]::ReadAllText($reportPath, $Utf8) | ConvertFrom-Json
        if ($exit -ne 0 -and $exit -ne 1 -and $exit -ne 124) {
            # A signal after the report is written is a crash in the export's teardown, the one a
            # render instance still alive at exit causes. A player's quit takes the same teardown,
            # so it fails the stage rather than trusting the report.
            $problems += "${label}: crashed at exit (exit $exit) after writing its report; see shard$k.out"
        }
        $totals[[string][int]$json.shard.selectedTotal] = 1
        foreach ($suite in @($json.suites)) {
            if ($seen.ContainsKey($suite.name)) { $problems += "suite '$($suite.name)' ran in more than one shard" }
            $seen[$suite.name] = 1
            $suiteRows += $suite
        }
        if (-not $json.engineErrors.screened) {
            $problems += "${label}: the engine log was not screened ($($json.engineErrors.logFile))"
        }
        foreach ($u in @($json.engineErrors.unexpected)) {
            $line = $u -replace '\s+', ' '
            $headless = $HeadlessEngineErrors.Keys | Where-Object { $line -match $_ } | Select-Object -First 1
            if ($headless) { $headlessErrors[$headless] = [int]$headlessErrors[$headless] + 1 }
            else { $unexpected[$line] = [int]$unexpected[$line] + 1 }
        }
        foreach ($a in @($json.engineErrors.allowlist)) {
            $allowSeen[$a.pattern] = [int]$allowSeen[$a.pattern] + [int]$a.seen
            $allowMax[$a.pattern] = [int]$a.max
            $allowWhy[$a.pattern] = $a.why
        }
    }
    # Run-wide caps, as RunTests.ps1 sums them: each shard sees only its share of an allowance.
    foreach ($pattern in $allowSeen.Keys) {
        if ($allowSeen[$pattern] -gt $allowMax[$pattern]) {
            $problems += "allowlisted engine error over its cap: $pattern seen $($allowSeen[$pattern])x, allowed $($allowMax[$pattern])x, $($allowWhy[$pattern])"
        }
    }
    foreach ($line in $unexpected.Keys) {
        $problems += "unexpected engine error ($($unexpected[$line])x): $line"
    }
    if ($totals.Count -gt 1) {
        $problems += "the shards disagree on the selection size ($($totals.Keys -join ', '))"
    } elseif ($totals.Count -eq 1) {
        $expectedTotal = [int]@($totals.Keys)[0]
        if ($seen.Count -ne $expectedTotal) {
            $problems += "the shards covered $($seen.Count) suite(s) of the registry's $expectedTotal"
        }
    }
    foreach ($name in $HeadlessOnly.Keys) {
        if ($seen.Count -gt 0 -and -not $seen.ContainsKey($name)) {
            $problems += "the headless-only list names '$name', which no shard ran: the suite was renamed or removed, so the list is stale"
        }
    }

    $pass = 0; $fail = 0; $harnessSkip = 0; $headlessSkip = 0; $stale = @()
    foreach ($suite in ($suiteRows | Sort-Object { [int]$_.index })) {
        $name = $suite.name
        if ($HeadlessOnly.Contains($name)) {
            $headlessSkip++
            if ($suite.status -eq "pass") { $stale += $name }
            continue
        }
        if ($suite.status -eq "pass") { $pass++; continue }
        if ($suite.status -eq "skip") {
            $harnessSkip++
            Write-Host ("  SKIP  {0}  {1}" -f $name, $suite.detail) -ForegroundColor Yellow
            continue
        }
        $fail++
        Write-Host ("  FAIL  {0}" -f $name) -ForegroundColor Red
        foreach ($f in @($suite.failures)) { Write-Host "          !! $f" -ForegroundColor Red }
    }
    foreach ($p in $problems) { Write-Host "  !! $p" -ForegroundColor Red }
    Write-Host ("  {0} passed, {1} failed, {2} skipped headless by construction, {3} skipped by the harness" -f $pass, $fail, $headlessSkip, $harnessSkip)
    foreach ($name in $HeadlessOnly.Keys) {
        $row = $suiteRows | Where-Object { $_.name -eq $name } | Select-Object -First 1
        $status = if ($row) { $row.status.ToUpperInvariant() } else { "NOT RUN" }
        Write-Host ("  skip  {0}  ({1} here) {2}" -f $name, $status, $HeadlessOnly[$name]) -ForegroundColor DarkGray
    }
    foreach ($pattern in $HeadlessEngineErrors.Keys) {
        Write-Host ("  skip  engine error /{0}/ seen {1}x: {2}" -f $pattern, [int]$headlessErrors[$pattern], $HeadlessEngineErrors[$pattern]) -ForegroundColor DarkGray
    }
    foreach ($name in $stale) {
        Write-Host "  note: '$name' is on the headless-only list and passed; if it passes on a second run, take it off the list" -ForegroundColor Yellow
    }
    $status = if ($fail -eq 0 -and $problems.Count -eq 0 -and $suiteRows.Count -gt 0) { "PASS" } else { "FAIL" }
    Add-Stage "engine" $status (Read-Number "engine.seconds") `
        ("{0} passed, {1} failed, {2} headless-only, {3} harness skips of {4}; {5} shard(s)" -f $pass, $fail, $headlessSkip, $harnessSkip, $suiteRows.Count, $Shards)
    if ($harnessSkip -gt 0) {
        $null = $Unchecked.Add("$harnessSkip in-engine suite(s) SKIPPED by the harness, normally for missing game data")
    }
    $null = $Unchecked.Add("$headlessSkip suite(s) that need a renderer or a display did not count (the headless-only list in this script)")
    $null = $Unchecked.Add("the goldens: WSL cannot render, so they stay Windows-only")
}

# --- summary ------------------------------------------------------------------------------------

Write-Banner "summary"
foreach ($s in $Stages) {
    Write-Host ("  {0,-8} {1,-5} {2,6}s  {3}" -f $s.Name, $s.Status, $s.Seconds.ToString("0", $Inv), $s.Detail) -ForegroundColor (Get-StatusColor $s.Status)
}
foreach ($u in $Unchecked) { Write-Host "  not checked: $u" -ForegroundColor Yellow }
Write-Host ("  total {0}s; results in {1}" -f $totalSeconds.ToString("0", $Inv), $OutDir)
$failed = @($Stages | Where-Object { $_.Status -ne "PASS" }).Count
if ($failed -gt 0) {
    Write-Host "LINUX CHECK FAILED" -ForegroundColor Red
    exit 1
}
Write-Host "LINUX CHECK PASSED" -ForegroundColor Green
exit 0
