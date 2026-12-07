<#
.SYNOPSIS
    Reads the 16-bit PCM audio out of a Godot --write-movie AVI (its 01wb chunks) and reports the
    peak, the samples at full scale, the samples within 0.1 dB of it, and the RMS, with a
    per-second peak timeline.

.EXAMPLE
    .\analysis\effects-mix-clipping\AviAudioPeaks.ps1 -Avi Z:\path\run.avi
#>
param(
    [Parameter(Mandatory = $true)][string]$Avi,
    [string]$Reference = "",
    [int]$Rate = 48000,
    [int]$Channels = 2
)

$ErrorActionPreference = "Stop"

Add-Type -TypeDefinition @"
using System;
using System.IO;
using System.Collections.Generic;
public static class AviPcm
{
    // Walks RIFF chunks, descending into LIST chunks, and returns every 01wb payload's samples.
    public static short[] Read(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var outp = new List<short>(bytes.Length / 4);
        Walk(bytes, 12, bytes.Length, outp);
        return outp.ToArray();
    }

    private static void Walk(byte[] b, int pos, int end, List<short> outp)
    {
        while (pos + 8 <= end)
        {
            string id = System.Text.Encoding.ASCII.GetString(b, pos, 4);
            int size = BitConverter.ToInt32(b, pos + 4);
            if (size < 0 || pos + 8 + size > b.Length) break;
            if (id == "LIST" || id == "RIFF")
                Walk(b, pos + 12, pos + 8 + size, outp);
            else if (id == "01wb")
                for (int i = 0; i + 1 < size; i += 2)
                    outp.Add(BitConverter.ToInt16(b, pos + 8 + i));
            pos += 8 + size + (size & 1);
        }
    }
}
"@

$s = [AviPcm]::Read($Avi)
if ($s.Length -eq 0) { throw "no 01wb audio chunks in $Avi" }

$frames = [int]($s.Length / $Channels)
$near = [int][Math]::Floor(32767 * [Math]::Pow(10, -0.1 / 20))
$peak = 0; $full = 0; $nearCount = 0; $sumSq = 0.0; $nonZero = 0
$secPeaks = New-Object 'System.Collections.Generic.List[int]'
$secPeak = 0
for ($i = 0; $i -lt $s.Length; $i++) {
    $a = [Math]::Abs([int]$s[$i])
    if ($a -ne 0) { $nonZero++ }
    if ($a -gt $peak) { $peak = $a }
    if ($a -ge 32767) { $full++ }
    if ($a -ge $near) { $nearCount++ }
    $sumSq += [double]$a * $a
    if ($a -gt $secPeak) { $secPeak = $a }
    if ((($i + 1) % ($Rate * $Channels)) -eq 0) { $secPeaks.Add($secPeak); $secPeak = 0 }
}
# The last, partial second.
if ($s.Length % ($Rate * $Channels) -ne 0) { $secPeaks.Add($secPeak) }
if ($nonZero -eq 0) { throw "the capture is all zeros: pass --volume=1.0" }

function Get-Dbfs([double]$v) { if ($v -le 0) { return -999 } [Math]::Round(20 * [Math]::Log10($v / 32767), 2) }
$rms = [Math]::Sqrt($sumSq / $s.Length)
"file: $Avi"
"duration: {0:0.0} s, {1} samples ({2} ch), nonzero {3}" -f ($frames / $Rate), $s.Length, $Channels, $nonZero
"peak: $peak ($(Get-Dbfs $peak) dBFS)"
"full-scale samples (|s| >= 32767): $full"
"samples within 0.1 dB of full scale (|s| >= $near): $nearCount"
"rms: $(Get-Dbfs $rms) dBFS"
"per-second peak dBFS: " + (($secPeaks | ForEach-Object { Get-Dbfs $_ }) -join ' ')

# Per-second energy of this capture against a reference capture of the same deterministic run, in
# dB. Sample-aligned comparison is meaningless here: the limiter's look-ahead delays the signal.
if ($Reference) {
    $r = [AviPcm]::Read($Reference)
    $win = $Rate * $Channels
    $diffs = for ($sec = 0; ($sec + 1) * $win -le [Math]::Min($s.Length, $r.Length); $sec++) {
        $ea = 0.0; $eb = 0.0
        for ($i = $sec * $win; $i -lt ($sec + 1) * $win; $i++) { $ea += [double]$r[$i] * $r[$i]; $eb += [double]$s[$i] * $s[$i] }
        if ($ea -eq 0 -or $eb -eq 0) { "silent" } else { "{0:0.00}" -f (10 * [Math]::Log10($eb / $ea)) }
    }
    "per-second level against $Reference (dB): " + ($diffs -join ' ')
}
