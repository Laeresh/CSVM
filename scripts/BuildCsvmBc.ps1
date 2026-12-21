<#
.SYNOPSIS
    Builds the native block-compression library from native\csvm_bc: csvm_bc.dll with MSVC and,
    with -Linux, libcsvm_bc.so in WSL Debian. Skips a library newer than every source.

.DESCRIPTION
    The game loads it from beside its executable and falls back to BCnEncoder.Net without it,
    which encodes about 75 times slower. macOS has none and keeps BCnEncoder.Net.
    The .so links libstdc++ statically and needs glibc 2.38 or newer.
    Prints the output folder.

.EXAMPLE
    .\scripts\BuildCsvmBc.ps1 -Linux
#>
[CmdletBinding()]
param(
    [string]$Root = (Split-Path $PSScriptRoot -Parent),
    [switch]$Linux
)
$ErrorActionPreference = "Stop"

$Source = Join-Path $Root "native\csvm_bc"
$Out = Join-Path $Root ".scratch\csvm_bc"
New-Item -ItemType Directory -Force $Out | Out-Null
$newest = (Get-ChildItem $Source -File | Measure-Object LastWriteTimeUtc -Maximum).Maximum
$units = "csvm_bc.cpp", "bc7enc.cpp", "rgbcx.cpp"

function Test-Current([string]$Path) {
    (Test-Path $Path) -and (Get-Item $Path).LastWriteTimeUtc -gt $newest
}

$dll = Join-Path $Out "csvm_bc.dll"
if (-not (Test-Current $dll)) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} "Microsoft Visual Studio\Installer\vswhere.exe"
    $vs = if (Test-Path $vswhere) { & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath }
    if (-not $vs) {
        throw "No Visual Studio with the C++ x64 tools found (vswhere) -- install the 'Desktop development with C++' workload."
    }
    $vcvars = Join-Path $vs "VC\Auxiliary\Build\vcvars64.bat"
    # The objects land in the working folder; vcvars64 looks for vswhere on PATH.
    $objDir = Join-Path $Out "obj"
    New-Item -ItemType Directory -Force $objDir | Out-Null
    $files = ($units | ForEach-Object { "`"$(Join-Path $Source $_)`"" }) -join " "
    & cmd.exe /c "set `"PATH=$(Split-Path $vswhere);%PATH%`" && `"$vcvars`" >nul && cd /d `"$objDir`" && cl /nologo /O2 /EHsc /std:c++17 /MT /LD /W0 /I`"$Source`" $files /Fe`"$dll`"" | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "cl failed building $dll" }
}

if ($Linux) {
    $so = Join-Path $Out "libcsvm_bc.so"
    if (-not (Test-Current $so)) {
        $wslSource = (& wsl.exe -d Debian --exec wslpath -u $Source).Trim()
        $wslSo = (& wsl.exe -d Debian --exec wslpath -u $so).Trim()
        $gccArgs = @("-O3", "-std=c++17", "-fPIC", "-shared", "-fvisibility=hidden", "-static-libstdc++", "-static-libgcc", "-w", "-I$wslSource") +
            ($units | ForEach-Object { "$wslSource/$_" }) + @("-o", $wslSo)
        & wsl.exe -d Debian --exec g++ @gccArgs | Out-Host
        if ($LASTEXITCODE -ne 0) { throw "g++ in WSL Debian failed building $so -- one-time setup: 'sudo apt install g++' there." }
    }
}

$Out
