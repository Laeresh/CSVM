# The Godot feature tags a launch script sets for one engine start: csvm_xr_sim for the --xr-sim
# stand-in headset, csvm_player_window for a start someone plays on Linux. project.godot keys the
# settings each one changes. Dot-sourced by the launch scripts; see docs/tooling.md.

<#
.SYNOPSIS
Runs $Launch with $Tag added to Godot's custom feature tags, and puts the variable back afterwards.

.DESCRIPTION
The editor binary reads custom tags from GODOT_EDITOR_CUSTOM_FEATURES. A process inherits the
variable at creation, so it is set around the start alone: concurrent launches and every later launch
from the same shell never see it.

A ProcessStartInfo copies the environment when its EnvironmentVariables are first read, which
Use-HeadlessCompositor does before the start. Pass it as -StartInfo, and the tag goes into that copy.
#>
function Invoke-WithFeatureTag {
    param(
        [Parameter(Mandatory=$true)][string]$Tag,
        [Parameter(Mandatory=$true)][scriptblock]$Launch,
        [System.Diagnostics.ProcessStartInfo]$StartInfo
    )
    $featureVar = "GODOT_EDITOR_CUSTOM_FEATURES"
    $featuresBefore = [Environment]::GetEnvironmentVariable($featureVar, "Process")
    $featureTags = if ($featuresBefore) { "$featuresBefore,$Tag" } else { $Tag }
    if ($StartInfo) { $StartInfo.EnvironmentVariables[$featureVar] = $featureTags }
    [Environment]::SetEnvironmentVariable($featureVar, $featureTags, "Process")
    try {
        return & $Launch
    } finally {
        [Environment]::SetEnvironmentVariable($featureVar, $featuresBefore, "Process")
    }
}

<#
.SYNOPSIS
Runs $Launch under the feature tag csvm_xr_sim when the CSVM arguments (those after "--") carry
--xr-sim, and plainly otherwise.

.DESCRIPTION
The --xr-sim stand-in headset renders in stereo, which needs Godot's multiview shader variants, and
Godot compiles those only at engine start.
#>
function Invoke-WithXrSimFeature {
    param(
        [Parameter(Mandatory=$true)][string[]]$Arguments,
        [Parameter(Mandatory=$true)][scriptblock]$Launch,
        [System.Diagnostics.ProcessStartInfo]$StartInfo
    )
    $xrSimSep = [Array]::IndexOf($Arguments, "--")
    $xrSimUserArgs = if ($xrSimSep -ge 0) { @($Arguments | Select-Object -Skip ($xrSimSep + 1)) } else { @() }
    $xrSimWanted = @($xrSimUserArgs | Where-Object { $_ -eq "--xr-sim" -or $_ -like "--xr-sim=*" }).Count -gt 0
    if (-not $xrSimWanted) {
        return & $Launch
    }
    return Invoke-WithFeatureTag -Tag "csvm_xr_sim" -StartInfo $StartInfo -Launch $Launch
}

<#
.SYNOPSIS
Whether a start by RunGame.ps1 or RunDev.ps1 needs the player's window: off Windows, with nothing in
the CSVM arguments that makes the run drive and end itself.
#>
function Test-PlayerWindow {
    param([string[]]$UserArgs, [bool]$OnWindows)
    return -not $OnWindows -and -not (Test-MemNonInteractive $UserArgs) -and ($UserArgs -notcontains "--no-focus")
}

<#
.SYNOPSIS
Runs $Launch under the feature tag csvm_player_window when Test-PlayerWindow says so.

.DESCRIPTION
project.godot opens the editor binary's window with no_focus, so a scripted run never takes the
desktop. On X11 Godot makes such a window override-redirect, which the window manager ignores: it has
no frame and cannot go fullscreen, and nothing changes that once it exists. Windows needs no tag,
since the launch scripts hand the foreground to the window there.
#>
function Invoke-WithPlayerWindow {
    param([string[]]$UserArgs, [Parameter(Mandatory=$true)][scriptblock]$Launch)
    if (-not (Test-PlayerWindow -UserArgs $UserArgs -OnWindows ([Environment]::OSVersion.Platform -eq 'Win32NT'))) {
        return & $Launch
    }
    return Invoke-WithFeatureTag -Tag "csvm_player_window" -Launch $Launch
}
