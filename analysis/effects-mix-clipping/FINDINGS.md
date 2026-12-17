# Does the summed mix clip in a heavy exchange?

Yes, at the output. A combat voice line sits at about 0 dB on the `Voice` bus by itself, so weapon
fire and engines on `Effects` under it carry the sum past full scale, and in four-seat splitscreen
`Effects` passes full scale on its own. Godot clamps the float mix sample by sample where it hands it to the driver. A hard limiter on
`Master` (`CSVM/default_bus_layout.tres`) now holds the output at -0.3 dBFS.

## Scenarios and method

- Eight-plane Dogfight, one local seat and seven bots, no limits:
  `RunProbe.ps1 -Resolution 320x180 -EngineArgs '--write-movie','<out>.avi','--fixed-fps','60'
  --vs --players=1 --vs-bots=7 --vs-kills=0 --vs-time=0 --volume=1.0 --screenshot=<out>.png
  --frames=3600`, 60 s. `--screenshot` implies `--det`, so the mix is the shipped defaults
  (Effects 50, Music 77, Voice 98) and the run repeats: the bus peaks of the three runs below
  match frame for frame. The bots open fire seven times, two aircraft are shot down, and a flak
  burst plays at 0 dB 182 m from the listener.
- Four-seat splitscreen Dogfight: `--players=4 --vs-bots=4` at 640x360, otherwise the same,
  recorded with the limiter in place. Four openings of fire, two kills.
- Output: the AVI's `01wb` chunks, 48 kHz stereo 16-bit, read by `AviAudioPeaks.ps1` here.
- Per-bus peaks: the throwaway per-frame log in `bus-peak-logger.diff` (not landed), reading
  `AudioServer.GetBusPeakVolume{Left,Right}Db` on the four buses. It reads one mix block per
  frame, so it undercounts overs; the AVI counts are exact. In windows where only `Effects`
  sounds, `Master` and `Effects` read the same, so the reading is after the bus fader.

## Where the clip happens

`AudioServer::_driver_process` clamps each float sample of the master bus to -1..1 and scales it
into the int32 buffer every driver receives. The WASAPI driver converts that buffer to the device
format (`sample >> 16` for 16-bit, `(sample >> 16) / 32768` for float), so the live Windows path
clips exactly where the movie writer's 16-bit AVI does. That comes from reading the engine source
(the master branch's `audio_server.cpp` and `audio_driver_wasapi.cpp`), not from a live capture;
every count below was measured through `--write-movie`.

## Eight-plane Dogfight, 60 s

| | no limiter | limiter, release 0.1 s | limiter, release 0.5 s (landed) |
|---|---|---|---|
| output peak | 32768 (0 dBFS, clamped) | 31656 (-0.3 dBFS) | 31656 (-0.3 dBFS) |
| output samples at full scale | 11145 | 0 | 0 |
| within 0.1 dB of full scale | 12226 | 0 | 0 |
| output RMS | -12.95 dBFS | -13.74 dBFS | -13.70 dBFS |
| `Master` peak before the output clamp | +4.1 dB | -0.3 dB | -0.3 dB |
| `Effects` peak | +0.7 dB, one frame | same | same |
| `Voice` peak | +0.2 dB | same | same |
| `Music` | silent | silent | silent |

The clipped seconds are 2-3, 13, 17-18 and 24-26. All but second 13 have a voice line (`Voice` at
0 to +0.2 dB) over `Effects` at -1 to -8 dB; in second 13 `Effects` passes full scale alone. With
the Effects level at its maximum of 100 every `Effects` reading stands 6 dB higher.

## Four-seat splitscreen, 60 s, limiter in place

Output peak -0.3 dBFS, 0 samples at full scale, RMS -12.04 dBFS. `Effects` alone peaks at +2.8 dB
and is over full scale in 128 of the 3600 sampled frames; the output sits at the ceiling for most
of the first 14 s. The limiter is working much of the time here, so splitscreen's summed
`Effects` level is a balance question for the splitscreen weapon tuning: while the limiter acts it ducks the whole sum, voice lines included, so the balance between categories holds only below the ceiling.

## Limiter settings

`AudioEffectHardLimiter`, ceiling -0.3 dB (the engine default), pre-gain 0 dB: below the ceiling
the mix passes unchanged, so the balance between categories is not touched. Release 0.5 s, not
the default 0.1 s: the engine's `process` stops recomputing the gain once the release runs out,
after the look-ahead bucket minimum has already folded an earlier, lower gain into it, so a
residual reduction stays until the next over. Measured per second against the unlimited capture,
in seconds with no over:

| release | residual after an over |
|---|---|
| 0.1 s | about -0.3 dB (seconds 19-23 and 27-59) |
| 0.5 s | about -0.07 dB |

The longer release holds the duck after a peak longer (a limited second carries 1.9 to 2.6 dB
less energy than unlimited), the cost of a residual too small to hear.

## Limits

- The original's DirectSound mix is not measured; whether it saturated audibly in a furball is open.
- `--det` forces Original Sound, so the Enhanced wind and sound packs are not in the mix.
- The bots set the density; this is a moderate furball, not the densest the game makes. The
  finding does not need density: one voice line over an engine loop passes full scale.
- How the limited mix sounds at the controls is not judged here.

## Reproduce

`.\analysis\effects-mix-clipping\AviAudioPeaks.ps1 -Avi <capture.avi> [-Reference <other.avi>]`
