using System.Collections.Generic;
using CSVM.Flight.Airframe;
using CSVM.Flight.Hud;
using CSVM.Flight.Modes;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Utils;
using Godot;

namespace CSVM.Flight.Audio;

/// <summary>
/// Own-plane sound from the player's own game data, non-positional because it is what the pilot
/// hears. The engine loop is vehicle.json 'engine_sound', with throttle-driven pitch and volume.
/// Two swaps replace it (<see cref="EngineSlotPhase"/>): the damaged loop after the re-arm timer,
/// and the cockpit loop while the SELECTED view is Cockpit or Nose.
/// Both swaps share one precedence rule, <see cref="EngineAudioCurves.EngineDefFor"/>.
/// Beside it run the overspeed whine ('prop_sound', named by no shipped def), the rattle
/// (player.json 'rattle') and the snd_propstop and crash one-shots.
/// The positional twin every other aircraft carries is <see cref="Ai.AiEngineAudio"/>, which has
/// no cockpit loop, since an AI rig has no selected view.
/// </summary>
public partial class FlightAudio : Node
{
    /// <summary>The state of <see cref="CockpitLoopPitched"/> where nothing is saved: pitched, the
    /// remake-only rule rather than the original's flat loop.</summary>
    public const bool CockpitLoopPitchedDefault = true;

    /// <summary>A start count's beat, one per figure: the menu's typing-error cue. It is the one
    /// shipped UI sound that is a plain tone (about 1.56 kHz, 25 ms). Under the rof tree's
    /// <c>ASSETS/SOUNDS</c>. TUNE at the controls.</summary>
    public const string CountBeatFile = "ENTERTEXT_ERROR.WAV";

    /// <summary>A start count's GO: the menu's click, louder, longer and higher (its energy peaks
    /// near 4.1 kHz) than the beat. TUNE at the controls.</summary>
    public const string CountGoFile = "MOUSECLICK.WAV";

    /// <summary>Overall gain for this plane's own-ship mix. 1 for single player;
    /// splitscreen sets 1/√N so N simultaneous engine stacks don't sum to a wall of noise
    /// (equal-power, so 2P ≈ −3 dB each, 4P ≈ −6 dB). TUNE, pending a real 4P listen.</summary>
    public float MixGain = 1f;

    /// <summary>The session's engine duck, shared with every AI engine; null plays the slots
    /// unducked, as a lab or a suite without a radio does.</summary>
    public EngineVoiceDuck? VoiceDuck;

    private const float SilenceThreshold = 0.002f;

    private readonly List<(string name, AudioStream stream, float volume)> _crashSounds = new();
    private readonly HitConfirmCue _hitConfirmCue = new();

    private PlaneStats _stats = null!;
    private AudioStreamPlayer? _engine, _whine, _rattle;
    private float _engineVol = 1f, _whineVol = 1f, _rattleVol = 1f; // sounds.json VOLUME base gain

    // The engine slot's three candidate streams, all resolved at Setup so a mid-flight swap is an
    // assignment rather than an archive read: the session's SoundArchive outlives the build, but a
    // decode at the moment the airframe is hit or the view changes is a hitch nobody needs.
    private AudioStream? _engineStream, _damagedStream, _cockpitStream;
    private float _damagedVol = 1f, _cockpitVol = 1f;
    private EngineSlotPhase _enginePhase;     // Healthy holds the plain or cockpit stream
    private bool _engineCockpitView;
    private float _enginePitchMul = 1f;       // the damaged swap's one-off pitch draw
    private bool _enginePitchable;            // whether the def on the slot takes a frequency write
    private AudioStreamPlayer? _crash;
    private AudioStreamPlayer? _groundExp, _waterExp;
    private float _groundExpVol = 1f, _waterExpVol = 1f;
    private AudioStreamPlayer? _grazeGround, _grazeWater;
    private float _grazeGroundVol = 1f, _grazeWaterVol = 1f;
    private AudioStreamPlayer? _propStop;
    private float _propStopVol = 1f;
    private AudioStreamPlayer? _dzCamera;
    private float _dzCameraVol = 1f;
    private AudioStreamPlayer? _countBeat, _countGo;
    private float _engineGain;      // the linear gain Update last wrote to the engine slot

    // The engine slot while a film holds the pilot out of flight. It is positional, at the posed
    // aircraft, with the decoded falloff to the listener.
    private AudioStreamPlayer3D? _filmEngine;
    private string? _damagedName;   // the damaged entry the last swap drew, for its RANGE

    // Gun firing: kept references so the looped firing sound + empty-clip cue can be built
    // on demand from any caliber's LOOPED_SOUND_NAME. Own-ship, non-positional (like the engine).
    private SoundArchive? _archive;
    private IReadOnlyDictionary<string, SoundDef>? _defs;
    private AudioStreamPlayer? _gunLoop;
    private string? _gunLoopName;
    private float _gunLoopVol = 1f;
    private AudioStreamPlayer? _nitroLoop;
    private float _nitroLoopVol = 1f;
    private AudioStreamPlayer? _emptyClip;
    private float _emptyClipVol = 1f;

    // The three incoming-fire cues, each a SOUND_GROUPS name rather than a plain definition, so the
    // variant is drawn per play through the group's own weighted recency rather than fixed at
    // Setup. One player each, restreamed. All flat: the original hands none of the three a position
    // (docs/org/weaponFire.md), whatever the members' own 3D flags say.
    private SoundGroup? _warningShotGroup, _bulletHitGroup, _windowHitGroup;
    private AudioStreamPlayer? _warningShot, _bulletHit, _windowHit;
    private System.Random? _cueRng;

    // The hit confirm's player, built on its first play, and the groups it draws from, by name.
    private AudioStreamPlayer? _hitConfirm;
    private IReadOnlyDictionary<string, SoundGroup>? _groups;

    /// <summary>Whether the cockpit loop takes the exterior views' throttle pitch
    /// (<see cref="EngineAudioCurves.HealthySlotIsPitched"/>). Armed at boot from the saved
    /// <c>cockpitEnginePitch</c> option, and <see cref="CockpitLoopPitchedDefault"/> where none is
    /// saved or under <c>--det</c>. Read at every swap onto the healthy loop.</summary>
    public static bool CockpitLoopPitched { get; set; } = CockpitLoopPitchedDefault;

    /// <summary>Which damage phase the engine slot is in (<see cref="EngineSlotPhase"/>), for the
    /// suite that walks the slot through the damage edge, the silence and the damaged loop.</summary>
    internal EngineSlotPhase EnginePhase => _enginePhase;

    /// <summary>Whether the engine slot is sounding, read off the live player.</summary>
    internal bool EngineSounding => _engine is { Playing: true };

    /// <summary>Whether the <c>snd_nitro</c> sustain is playing.</summary>
    internal bool NitroLoopPlaying => _nitroLoop is { Playing: true };

    /// <summary>The linear gain the last <see cref="Update"/> wrote to the engine slot, voice duck
    /// included, before the silence floor. A suite holds a start against the curve's full level
    /// with it.</summary>
    internal float EngineGain => _engineGain;

    /// <summary>The wind gain the last <see cref="Update"/> opened the rattle loop to, 0 under
    /// Original Sound.</summary>
    internal float WindGain { get; private set; }

    /// <summary>The pitch scale the last <see cref="Update"/> wrote to the engine slot.</summary>
    internal float EnginePitch => _engine?.PitchScale ?? 1f;

    /// <summary>The stream the engine slot plays, for the suite that swaps in a sound pack's file.</summary>
    internal AudioStream? EngineStream => _engine?.Stream;

    /// <summary>Whether the slot currently holds the <c>cockpit_engine_sound</c> stream.</summary>
    internal bool EngineHoldsCockpitStream => _engine != null && _cockpitStream != null
        && ReferenceEquals(_engine.Stream, _cockpitStream);

    /// <summary>Whether the out-of-flight positional engine voice is sounding.</summary>
    internal bool FilmEngineSounding => _filmEngine is { Playing: true };

    /// <summary>The level, in decibels, the last <see cref="StepFilmEngine"/> wrote to that voice.</summary>
    internal float FilmEngineGainDb { get; private set; } = SoundFalloff.FloorDb;

    /// <summary>The listener distance that level was computed at, m.</summary>
    internal float FilmEngineListenerM { get; private set; }

    /// <summary>How many times that voice has been started from its first sample.</summary>
    internal int FilmEngineStarts { get; private set; }

    /// <summary>Whether that voice is held where it is by the pause.</summary>
    internal bool FilmEnginePaused { get; private set; }

    /// <summary>The linear gain the last group cue (incoming fire or hit confirm) played at.</summary>
    internal float LastCueGain { get; private set; }

    /// <summary>How many hit confirms have sounded on this mix.</summary>
    internal int HitConfirms { get; private set; }

    /// <summary>How many times <c>snd_propstop</c> has played on this mix.</summary>
    internal int EngineStops { get; private set; }

    /// <summary>How many times a plane explosion has played on this mix.</summary>
    internal int CrashSounds { get; private set; }

    /// <summary>The pitch scale the hit confirm's player stands at, 1 before its first play.</summary>
    internal float HitConfirmPitchScale => _hitConfirm?.PitchScale ?? 1f;

    /// <summary>Whether the slot currently holds the <c>damaged_engine_sound</c> stream.</summary>
    internal bool EngineHoldsDamagedStream => _engine != null && _damagedStream != null
        && ReferenceEquals(_engine.Stream, _damagedStream);

    // The amounts the hits play at: Enhanced Sound's tuning, or Neutral's unity gains under Original
    // Sound.
    private static EnhancedSoundTuning ActiveTuning =>
        SoundModeSetting.EnhancedOn ? EnhancedSoundTuning.Current : EnhancedSoundTuning.Neutral;

    public void Setup(SoundArchive archive, Dictionary<string, SoundDef> defs, PlaneStats stats,
        WeaponDefs? weapons, IReadOnlyDictionary<string, SoundGroup>? groups = null)
    {
        _stats = stats;
        _archive = archive;
        _defs = defs;
        // The shared empty-clip cue (weapons.json NO_AMMO_WARNING), resolved through the selection
        // both weapon paths read so this and AiWeaponAudio cannot come to play different
        // definitions. Flat, because this is what the pilot hears.
        if (WeaponAudioCues.EmptyClip(archive, defs, weapons) is { } dry)
        {
            _emptyClipVol = dry.Volume;
            _emptyClip = new AudioStreamPlayer { Stream = dry.Stream, Bus = AudioBuses.Effects };
            AddChild(_emptyClip);
        }
        else
        {
            Log.Warn("sound", $"empty-clip cue unresolved: {WeaponAudioCues.EmptyClipName(weapons) ?? "none"}");
        }
        _engine = MakeLoop(archive, defs, stats.EngineSound, out _engineVol);
        _engineStream = _engine?.Stream;
        // The slot starts on the plain definition, and only a swap goes through the two paths that
        // re-read this, so the opening state has to be set here rather than left at its default.
        _enginePitchable = EngineAudioCurves.SlotIsPitched(defs, stats.EngineSound);
        // Not built as a player of its own: this stream replaces the engine's on the one slot, so a
        // second player would be the blend the decode refuted.
        if (stats.DamagedEngineSound is { } damagedName)
            _damagedStream = LoadStream(archive, defs, damagedName, out _damagedVol);
        // Same non-player pattern: a swap candidate, not a player of its own (D31).
        if (stats.CockpitEngineSound is { } cockpitName)
            _cockpitStream = LoadStream(archive, defs, cockpitName, out _cockpitVol);
        if (_engineStream != null)
        {
            // ⚠ No attenuation model and no MaxDistance: StepFilmEngine drives the level from SoundFalloff.
            _filmEngine = new AudioStreamPlayer3D
            {
                Stream = _engineStream,
                AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.Disabled,
                Bus = AudioBuses.Effects,
            };
            AddChild(_filmEngine);
        }
        if (stats.WhineSound is { } whineName)
            _whine = MakeLoop(archive, defs, whineName, out _whineVol);
        _rattle = MakeLoop(archive, defs, stats.RattleSound, out _rattleVol);
        // The engine-stop one-shot (non-looped, no VOLUME field, so base gain 1.0; see
        // OnEngineStop). ⚠ No snd_propstart player: the original plays that cue nowhere, and a
        // spawn's engine is already running (docs/org/ordnanceTypes.md).
        _propStop = MakeOneShot(archive, defs, "snd_propstop", out _propStopVol);

        // The stunt run's camera sting, a flat SFX definition no SOUND_GROUPS entry and no world
        // data names: what the Danger Zone photograph sounds like.
        _dzCamera = MakeOneShot(archive, defs, "snd_dangerzone_camera", out _dzCameraVol);

        // Crash explosions: the game defines snd_exp_plane1..4 as a set; pick one at
        // random per crash, like the original.
        for (int i = 1; i <= 4; i++)
        {
            if (defs.TryGetValue($"snd_exp_plane{i}", out var def)
                && archive.Find(def.WavName, looped: false) is { } stream)
            {
                _crashSounds.Add((def.Name, stream, def.Volume));
            }
        }
        if (_crashSounds.Count > 0)
        {
            _crash = new AudioStreamPlayer { Bus = AudioBuses.Effects };
            AddChild(_crash);
        }

        // The ground/water crash booms, layered over plane_destroy_sg (docs/architecture.md).
        _groundExp = MakeOneShot(archive, defs, "snd_exp_ground_a", out _groundExpVol);
        _waterExp = MakeOneShot(archive, defs, "snd_exp_water_a", out _waterExpVol);

        // The graze reaction's authored sounds (touchdown.zrd), the lighter `_b` pair.
        _grazeGround = MakeOneShot(archive, defs, "snd_exp_ground_b", out _grazeGroundVol);
        _grazeWater = MakeOneShot(archive, defs, "snd_exp_water_b", out _grazeWaterVol);

        // The incoming-fire set, own-ship and non-positional so in splitscreen only the pilot being
        // shot at hears it: the absorbed round (player.json warning_shot_sound), the airframe
        // ricochet (player.json bullet_hit_sound) and the canopy glass (named by the hole defs).
        _cueRng = Rng.NewSystemRandom(Rng.Weapons);
        _groups = groups;
        _warningShot = MakeGroupCue(groups, stats.WarningShotSound, out _warningShotGroup);
        _bulletHit = MakeGroupCue(groups, stats.BulletHitSound, out _bulletHitGroup);
        _windowHit = MakeGroupCue(groups, CanopyHoleCue.WindowHitSound, out _windowHitGroup);
    }

    /// <summary>Start (or keep playing) the gun firing loop for the given <c>LOOPED_SOUND_NAME</c>.
    /// Rebuilds the player only when the sound changes (a different caliber group starts firing).
    /// The cue itself comes from <see cref="WeaponAudioCues"/>, which <see cref="Ai.AiWeaponAudio"/>
    /// reads too; this path stays flat, since it is what the pilot hears.</summary>
    public void StartGunLoop(string? sndName)
    {
        if (string.IsNullOrEmpty(sndName))
        {
            return;
        }
        if (_gunLoopName != sndName)
        {
            _gunLoop?.Stop();
            _gunLoop = null;
            if (WeaponAudioCues.GunLoop(_archive, _defs, sndName) is { } cue)
            {
                _gunLoop = new AudioStreamPlayer { Stream = cue.Stream, Bus = AudioBuses.Effects };
                AddChild(_gunLoop);
                _gunLoopName = sndName;
                _gunLoopVol = cue.Volume;
            }
        }
        if (_gunLoop is { Playing: false })
        {
            _gunLoop.VolumeDb = Mathf.LinearToDb(Mathf.Max(SilenceThreshold, _gunLoopVol * MixGain));
            _gunLoop.Play();
        }
    }

    public void StopGunLoop() => _gunLoop?.Stop();

    /// <summary>Start (or keep playing) the <c>snd_nitro</c> sustain loop, own-ship like the gun
    /// loop; the start and stop stings are the boost/decay defs' own sound events.</summary>
    public void StartNitroLoop()
    {
        if (_nitroLoop == null && _archive != null && _defs != null
            && _defs.TryGetValue("snd_nitro", out var def)
            && _archive.Find(def.WavName, looped: true) is { } stream)
        {
            _nitroLoop = new AudioStreamPlayer { Stream = stream, Bus = AudioBuses.Effects };
            AddChild(_nitroLoop);
            _nitroLoopVol = def.Volume;
        }
        if (_nitroLoop is { Playing: false })
        {
            _nitroLoop.VolumeDb = Mathf.LinearToDb(Mathf.Max(SilenceThreshold, _nitroLoopVol * MixGain));
            _nitroLoop.Play();
        }
    }

    public void StopNitroLoop() => _nitroLoop?.Stop();

    /// <summary>The empty-clip cue, one shot when a dry gun's trigger is pulled.</summary>
    public void PlayEmptyClip() => PlayOneShot(_emptyClip, _emptyClipVol * MixGain);

    public override void _Ready() => StartEngine(); // whine/rattle start on demand

    /// <summary>Per-frame drive: <paramref name="speedFrac"/> is speed / fd_speed, and
    /// <paramref name="healthFrac"/> and <paramref name="engineDead"/> feed
    /// <see cref="EngineAudioCurves.EngineDamaged"/>. <paramref name="firstPersonView"/> comes
    /// from the SELECTED view, so a held look key never retriggers the swap.
    /// Not called while crashed, so the loops stay dead until respawn.</summary>
    public void Update(float dt, in EngineDrive drive, float speedFrac, float healthFrac,
        bool engineDead = false, bool firstPersonView = false)
    {
        UpdateEngineSlot(dt, EngineAudioCurves.EngineDamaged(healthFrac, engineDead), firstPersonView);
        float duck = VoiceDuck?.Gain ?? 1f;
        float engineCurve = 0f, whineCurve = 0f;
        // Out is the damaged engine's silence, not a stopped loop to restart.
        bool live = _engine != null && _enginePhase != EngineSlotPhase.Out;
        if (live)
        {
            if (_enginePhase == EngineSlotPhase.Healthy && !_engine!.Playing)
                StartEngine(); // the respawn after a crash
            // The remix is the healthy loop's alone; the damaged loop keeps the decoded curve. The
            // cockpit loop takes the remix's pitch over cockpitEnginePitch, its span being the point.
            var enhanced = SoundModeSetting.EnhancedOn && _enginePhase == EngineSlotPhase.Healthy
                ? EnhancedSoundTuning.Current : null;
            bool pitchable = _enginePitchable || (enhanced != null && _engineCockpitView);
            var (pitch, volume) = EngineAudioCurves.Engine(
                _stats, drive, _enginePitchMul, pitchable, enhanced);
            _engine!.PitchScale = pitch;
            float baseVol = _enginePhase == EngineSlotPhase.Damaged ? _damagedVol
                : _engineCockpitView ? _cockpitVol : _engineVol;
            // The duck compares the decoded curve's level in either mode, so a voice line pulls the
            // engines down exactly as the original does.
            engineCurve = enhanced == null ? volume
                : EngineAudioCurves.Engine(_stats, drive, _enginePitchMul, pitchable).Volume;
            _engineGain = volume * baseVol * MixGain * duck;
            _engine.VolumeDb = Mathf.LinearToDb(Mathf.Max(SilenceThreshold, _engineGain));
        }
        if (_whine != null)
        {
            var (pitch, volume) = EngineAudioCurves.Whine(_stats, speedFrac);
            whineCurve = volume;
            UpdateLoop(_whine, volume * _whineVol * MixGain * duck, pitch);
        }
        // After both slots are written, as the original steps it. An Out slot does not step.
        if (live)
            VoiceDuck?.Step(dt, _stats.VoiceoverVolumeLimiter, engineCurve, whineCurve);
        // Enhanced Sound opens the rattle loop early as the wind, ducked under a voice line. One
        // player: the shipped wind recording (nujetwind.wav) is the rattle's own WAV, byte for byte.
        var wind = SoundModeSetting.EnhancedOn
            ? EnhancedSoundTuning.Current.Wind(speedFrac, drive.TurnRate) : (Pitch: 1f, Volume: 0f);
        WindGain = wind.Volume * duck;
        float rattle = Mathf.Max(EngineAudioCurves.Rattle(_stats, speedFrac), WindGain);
        UpdateLoop(_rattle, rattle * _rattleVol * MixGain, wind.Pitch);
    }

    /// <summary>Holds (or releases) the own-plane loops where they are, for the sim-clock halt:
    /// the engine/whine/rattle keep their sample position and volume instead of droning through a
    /// frozen frame. One-shots already in flight are deliberately left to play out, they are
    /// short and stopping them mid-sample is the louder artefact.</summary>
    public void SetPaused(bool paused)
    {
        // Kept here: a stream with no live playback does not remember StreamPaused.
        FilmEnginePaused = paused;
        if (_engine != null)
        {
            _engine.StreamPaused = paused;
        }
        if (_whine != null)
        {
            _whine.StreamPaused = paused;
        }
        if (_rattle != null)
        {
            _rattle.StreamPaused = paused;
        }
        if (_filmEngine != null)
        {
            _filmEngine.StreamPaused = paused;
        }
    }

    /// <summary>Code 11 taking the pilot out of flight, or the handoff bringing them back. The
    /// original releases every own-ship handle on the code (<c>FUN_004b1510</c>). Its next engine
    /// frame restarts the slot as a positional voice, <see cref="StepFilmEngine"/>.
    /// Back in flight, <see cref="Update"/> restarts the flat loops.</summary>
    public void SetOutOfFlight(bool on)
    {
        _engine?.Stop();
        _whine?.Stop();
        _rattle?.Stop();
        if (!on)
            _filmEngine?.Stop();
    }

    /// <summary>One film frame of the out-of-flight engine: the slot's loop at
    /// <paramref name="at"/>, the posed aircraft. Its level is the throttle curve's, less the
    /// decoded falloff to the listener. Null is an unposed or deactivated aircraft, which the original
    /// keeps released. Always the exterior loop, since the original reads view mode 0 here.
    /// <paramref name="listener"/> is the pane's film camera; null falls back to the viewport's.
    /// Decode: docs/formats/anim-definitions/cutscenes.md, code 11.</summary>
    public void StepFilmEngine(Vector3? at, in EngineDrive drive, float dt, Vector3? listener)
    {
        // ⚠ A paused stream reads as not playing, so stepping it here would restart it under the pause sheet.
        if (_filmEngine == null || FilmEnginePaused)
            return;
        bool damaged = _enginePhase == EngineSlotPhase.Damaged;
        var stream = damaged ? _damagedStream : _enginePhase == EngineSlotPhase.Healthy ? _engineStream : null;
        string? defName = damaged ? _damagedName : _stats.EngineSound;
        if (at is not { } pos || stream == null || defName == null || _defs == null
            || !_defs.TryGetValue(defName, out var def))
        {
            _filmEngine.Stop();
            FilmEngineGainDb = SoundFalloff.FloorDb;
            return;
        }
        if (!ReferenceEquals(_filmEngine.Stream, stream))
        {
            _filmEngine.Stop();
            _filmEngine.Stream = stream;
        }
        _filmEngine.GlobalPosition = pos;
        bool pitchable = damaged ? _enginePitchable : EngineAudioCurves.SlotIsPitched(_defs, defName);
        var (pitch, volume) = EngineAudioCurves.Engine(_stats, drive, damaged ? _enginePitchMul : 1f, pitchable);
        FilmEngineListenerM = listener is { } ear ? pos.DistanceTo(ear)
            : Mathf.Sqrt(AudioListeners.NearestDistanceSq(_filmEngine, null));
        FilmEngineGainDb = SoundFalloff.SessionGainDb(FilmEngineListenerM, def.RangeMin, def.RangeMax,
            volume * (damaged ? _damagedVol : _engineVol) * MixGain * (VoiceDuck?.Gain ?? 1f));
        _filmEngine.PitchScale = pitch;
        _filmEngine.VolumeDb = FilmEngineGainDb;
        if (!_filmEngine.Playing)
        {
            _filmEngine.Play();
            FilmEngineStarts++;
        }
        // The original steps the duck in this same routine, the whine slot reading zero.
        VoiceDuck?.Step(dt, _stats.VoiceoverVolumeLimiter, volume, 0f);
    }

    /// <summary>Kills the flight loops (dead engine) and fires one of the game's
    /// plane-explosion one-shots.</summary>
    public void OnCrash()
    {
        ResetEngineSlot();
        _whine?.Stop();
        _rattle?.Stop();
        if (_crash == null)
            return;
        var (name, stream, volume) = _crashSounds[
            (int)(Rng.Stream(Rng.FlightAudio).Randi() % (uint)_crashSounds.Count)];
        _crash.Stream = stream;
        // Takes MixGain (D32, docs/architecture.md): a splitscreen pile-up fires this
        // once per downed rig in the same instant, so N booms must not sum into a clipped wall.
        float gain = volume * MixGain;
        _crash.VolumeDb = Mathf.LinearToDb(Mathf.Max(SilenceThreshold, gain));
        _crash.Play();
        CrashSounds++;
        // Which of the four explosions played, plus D32's computed gain, the only
        // trace this pick leaves outside the speakers.
        Log.Info("sound", $"crash sound: {name} MixGain={MixGain:0.00} vol={gain:0.000}");
    }

    /// <summary>The `dirt`(13) crash's earth-impact boom (snd_exp_ground_a), layered over the
    /// plane explosion <see cref="OnCrash"/> already fired. Called only when `player_crash_dirt`
    /// is the resolved def (FlightController.PlayCrashBoom), so it does not sound on a sea dive,
    /// the `player_crash_default` fallback, or a future mid-air destruct (which plays no
    /// `player_crash_*` def at all).</summary>
    // D32: layers over OnCrash's boom in the same instant, so it takes MixGain for the
    // same reason, a pile-up stacks this once per downed rig too.
    public void OnGroundExplosion()
    {
        float gain = _groundExpVol * MixGain;
        PlayOneShot(_groundExp, gain);
        Log.Info("sound", $"crash sound: snd_exp_ground_a MixGain={MixGain:0.00} vol={gain:0.000}");
    }

    /// <summary>The sea dive's counterpart (snd_exp_water_a, the `_a` pair, not the graze's
    /// lighter `_b`), layered over the plane explosion the same way. Authored one level down, in
    /// the plane_big_splash player_crash_water calls; the crash runtime renders effects only, so
    /// the sound comes from here.</summary>
    // D32: same crash-instant stacking as OnGroundExplosion; MixGain for the same reason.
    public void OnWaterExplosion()
    {
        float gain = _waterExpVol * MixGain;
        PlayOneShot(_waterExp, gain);
        Log.Info("sound", $"crash sound: snd_exp_water_a MixGain={MixGain:0.00} vol={gain:0.000}");
    }

    /// <summary>The survivable scrape's authored bark, alongside the <c>touchdown_*</c> effect the
    /// world-effects runtime renders: snd_exp_water_b off water, snd_exp_ground_b off everything
    /// else. Rate-limited by the caller (FlightController), not here, a long scrape would
    /// otherwise re-fire it every physics frame.</summary>
    public void OnGraze(bool water) => PlayOneShot(water ? _grazeWater : _grazeGround,
        (water ? _grazeWaterVol : _grazeGroundVol) * MixGain);

    /// <summary>A gun round the shield absorbed: one draw from the warning-shot group, which the
    /// original plays INSTEAD of the ricochet on a round whose damage it discards
    /// (<see cref="WarningShotCue"/> holds the rule). Returns the variant that played, or null when
    /// the cue is unbuilt.</summary>
    public string? OnWarningShot() => PlayGroupCue(_warningShot, _warningShotGroup, 1f);

    /// <summary>A gun round struck this airframe and the shield did not take it: one draw from
    /// <c>bullet_hit_sound</c>. Every such round rings it, as the original's does, the rate limit
    /// belongs to the canopy cue. Dispatched from the projectile-hit path, never from a
    /// contact.</summary>
    public string? OnBulletHit() => PlayGroupCue(_bulletHit, _bulletHitGroup,
        ActiveTuning.BulletHitGain);

    /// <summary>A canopy hole opened: one draw from <c>window_hit_sg</c>. The cadence is
    /// <see cref="CanopyHoleCue"/>'s, and the caller has already decided.</summary>
    public string? OnWindowHit() => PlayGroupCue(_windowHit, _windowHitGroup,
        ActiveTuning.CanopyHitGain);

    /// <summary>One of this pilot's gun rounds struck an enemy aircraft (<see cref="HitConfirmCue.Earns"/>).
    /// It plays one draw from the tuning's hit confirm group, at its gain and pitch. That needs the
    /// Hit Confirm switch on and the rate limit open at sim time <paramref name="now"/>. Returns the
    /// variant that played, or null.</summary>
    public string? OnHitConfirm(double now)
    {
        // Original Sound plays no part of a sound pack, its override included.
        var tuning = SoundModeSetting.EnhancedOn ? EnhancedSoundTuning.Current : EnhancedSoundTuning.WithoutPack;
        if (!SoundModeSetting.HitConfirmOn || !_hitConfirmCue.TryFire(now, tuning.HitConfirmInterval))
            return null;
        if (_hitConfirm == null)
        {
            _hitConfirm = new AudioStreamPlayer { Bus = AudioBuses.Effects };
            AddChild(_hitConfirm);
        }
        // Looked up per play rather than at Setup, so a reloaded tuning naming another group takes.
        SoundGroup? group = null;
        _groups?.TryGetValue(tuning.HitConfirmSound, out group);
        _hitConfirm.PitchScale = tuning.HitConfirmPitch;
        string? variant = PlayGroupCue(_hitConfirm, group, tuning.HitConfirmGain);
        if (variant != null)
            HitConfirms++;
        return variant;
    }

    /// <summary>The Danger Zone camera sting, one shot as the run latches that marker's
    /// photograph (<see cref="Modes.StuntCapture"/>, or a campaign zone's through
    /// <c>CampaignDirector.WorldInputs.DangerZoneCamera</c>). Takes MixGain like the other own-ship cues, so four
    /// racing pilots crossing markers at once do not sum into one wall of shutter.</summary>
    public void OnDangerZoneCamera()
    {
        float gain = _dzCameraVol * MixGain;
        PlayOneShot(_dzCamera, gain);
        Log.Info("sound", $"danger zone camera: snd_dangerzone_camera MixGain={MixGain:0.00} vol={gain:0.000}");
    }

    /// <summary>Builds the start count's two cue players over <paramref name="menuSounds"/>, the rof
    /// tree's menu sound folder. Null, or a file the folder lacks, leaves that cue silent.</summary>
    public void BindStartCount(SoundArchive? menuSounds)
    {
        _countBeat = MenuCuePlayer(menuSounds, CountBeatFile);
        _countGo = MenuCuePlayer(menuSounds, CountGoFile);
    }

    /// <summary>A start count's cue, at full level under MixGain, so split screen seats counting
    /// together do not sum into a wall of beeps.</summary>
    public void OnStartCount(StartCountCue cue)
    {
        var player = cue == StartCountCue.Go ? _countGo : cue == StartCountCue.Beat ? _countBeat : null;
        if (player == null)
            return;
        PlayOneShot(player, MixGain);
        Log.Info("sound", $"start count: {cue} {(cue == StartCountCue.Go ? CountGoFile : CountBeatFile)} vol={MixGain:0.00}");
    }

    /// <summary>The propeller wind-down's snd_propstop, for a death, a choke and the hookup film.
    /// ⚠ Do not stop a loop here: the original's stopprops touches none, and the engine plays on
    /// through the film (docs/org/ordnanceTypes.md). A death's loops end in <see cref="OnCrash"/>,
    /// a choke's in <see cref="Update"/>.</summary>
    public void OnEngineStop()
    {
        if (_propStop != null)
            EngineStops++;
        // MixGain, since a death plays it over the crash explosion.
        float gain = _propStopVol * MixGain;
        PlayOneShot(_propStop, gain);
        Log.Info("sound", $"engine stop: snd_propstop MixGain={MixGain:0.00} vol={gain:0.000}");
    }

    // The weather's loops and claps (WeatherAudio) play through these two as well.
    internal static void PlayOneShot(AudioStreamPlayer? player, float volume, float from = 0f)
    {
        if (player == null)
            return;
        player.VolumeDb = Mathf.LinearToDb(Mathf.Max(SilenceThreshold, volume));
        player.Play(from);
    }

    internal static void UpdateLoop(AudioStreamPlayer? player, float volume, float pitch)
    {
        // A held loop reads as not playing, so starting it here would play it through the pause menu.
        if (player == null || player.StreamPaused)
            return;
        if (volume <= SilenceThreshold)
        {
            if (player.Playing)
                player.Stop();
            return;
        }
        if (!player.Playing)
            player.Play();
        player.PitchScale = Mathf.Max(0.01f, pitch);
        player.VolumeDb = Mathf.LinearToDb(volume);
    }

    // A looped definition's stream and its unscaled VOLUME, same convention as WorldSounds' 3D
    // emitters. Split out from MakeLoop so the engine slot's swap candidate can be resolved without
    // building a player nothing would ever start.
    private static AudioStream? LoadStream(SoundArchive archive,
        IReadOnlyDictionary<string, SoundDef> defs, string sndName, out float baseVolume)
    {
        baseVolume = 1f;
        if (!defs.TryGetValue(sndName, out var def))
        {
            Log.Warn("sound", $"sound def not found in sounds.json: {sndName}");
            return null;
        }
        baseVolume = def.Volume;
        return archive.Find(def.WavName, def.Looped);
    }

    // One SOUND_GROUPS cue on a player of its own. The group is kept rather than a stream, since
    // the member is drawn per play; an unresolved name warns here and leaves the cue silent.
    private AudioStreamPlayer? MakeGroupCue(IReadOnlyDictionary<string, SoundGroup>? groups,
        string name, out SoundGroup? group)
    {
        group = null;
        if (groups == null || !groups.TryGetValue(name, out var found))
        {
            Log.Warn("sound", $"sound group not found in sounds.json: {name}");
            return null;
        }
        group = found;
        var player = new AudioStreamPlayer { Bus = AudioBuses.Effects };
        AddChild(player);
        return player;
    }

    // One draw from a group cue, restreamed onto that cue's own player at Enhanced Sound's
    // `gain` over its own level. Null when the cue is unbuilt or the draw has no WAV.
    private string? PlayGroupCue(AudioStreamPlayer? player, SoundGroup? group, float gain)
    {
        if (player == null || group == null || _archive == null || _defs == null)
            return null;
        string? name = group.Pick(_cueRng!);
        if (name == null || !_defs.TryGetValue(name, out var def))
            return null;
        var stream = _archive.Find(def.WavName, looped: false);
        if (stream == null)
            return null;
        player.Stream = stream;
        // Original Sound's gain is exactly 1, so its level is the authored product unchanged.
        LastCueGain = def.Volume * MixGain * gain;
        PlayOneShot(player, LastCueGain);
        return name;
    }

    // Steps the slot's damage phase with EngineAudioCurves.StepEnginePhase, the rule AiEngineAudio
    // runs too, and acts on a change. The edge silences the slot, the fired re-arm timer starts
    // damaged_engine_sound at a drawn multiplier, and a cleared mask restores the healthy loop at
    // once. While healthy, the view picks the stream.
    private void UpdateEngineSlot(float dt, bool damaged, bool firstPersonView)
    {
        if (_engine == null)
        {
            return;
        }
        damaged &= _damagedStream != null;
        var rng = Rng.Stream(Rng.FlightAudio);
        // Drawn only while damaged, so a healthy flight leaves the stream the crash pick reads alone.
        float u = damaged ? rng.Randf() : 0f;
        var from = _enginePhase;
        bool sounding = _engine.Playing;
        _enginePhase = EngineAudioCurves.StepEnginePhase(from, damaged, sounding,
            _stats.DamagedTimer, dt, u);
        if (EngineAudioCurves.StartsDamagedLoop(from, _enginePhase, sounding))
        {
            var (name, pitchMul) = EngineAudioCurves.EngineDefFor(_stats, true, rng);
            _damagedName = name;
            _enginePitchMul = pitchMul;
            _enginePitchable = EngineAudioCurves.SlotIsPitched(_defs, name);
            _engine.Stop();
            _engine.Stream = _damagedStream;
            _engine.Play();
            Log.Info("sound", $"engine sound: slot 0 -> {name} pitchMul={_enginePitchMul:0.000} pitched={_enginePitchable}");
        }
        else if (_enginePhase == from)
        {
            if (from == EngineSlotPhase.Healthy)
                UpdateCockpitSwap(firstPersonView);
        }
        else if (_enginePhase == EngineSlotPhase.Out)
        {
            _engine.Stop();
            Log.Info("sound", $"engine sound: slot 0 out, waiting on the damaged re-arm timer");
        }
        else
        {
            // Out has nothing to wait for; a stopped damaged loop is the crash the hook restarts.
            RestoreHealthyStream(firstPersonView, play: from == EngineSlotPhase.Out || sounding);
        }
    }

    // The healthy arm's view swap: cockpit_engine_sound while the pilot's SELECTED view is Cockpit
    // or Nose, engine_sound otherwise. A hard cut, no crossfade is decoded.
    private void UpdateCockpitSwap(bool firstPersonView)
    {
        if ((firstPersonView && _cockpitStream != null) != _engineCockpitView)
        {
            RestoreHealthyStream(firstPersonView, play: _engine!.Playing);
        }
    }

    private void RestoreHealthyStream(bool firstPersonView, bool play)
    {
        _engineCockpitView = firstPersonView && _cockpitStream != null;
        var (name, pitchMul) = EngineAudioCurves.EngineDefFor(
            _stats, false, Rng.Stream(Rng.FlightAudio), _engineCockpitView);
        _enginePitchMul = pitchMul;
        _enginePitchable = EngineAudioCurves.HealthySlotIsPitched(
            _defs, name, _engineCockpitView, CockpitLoopPitched);
        _engine!.Stop();
        _engine.Stream = _engineCockpitView ? _cockpitStream : _engineStream;
        if (play)
            _engine.Play();
        // The headless observable for a swap nobody can screenshot: which def the slot took, and
        // whether that def accepts the throttle curve's pitch at all.
        Log.Info("sound", $"engine sound: slot 0 -> {name} pitchMul={_enginePitchMul:0.000} pitched={_enginePitchable}");
    }

    // A dead aircraft's slot goes back to healthy and silent. The respawn's own start then brings
    // it back, not a leftover damaged phase.
    private void ResetEngineSlot()
    {
        if (_engine == null)
        {
            return;
        }
        _engine.Stop();
        _enginePhase = EngineSlotPhase.Healthy;
        _enginePitchMul = 1f;
        _enginePitchable = EngineAudioCurves.HealthySlotIsPitched(_defs,
            _engineCockpitView ? _stats.CockpitEngineSound : _stats.EngineSound,
            _engineCockpitView, CockpitLoopPitched);
        _engine.Stream = _engineCockpitView ? _cockpitStream : _engineStream;
    }

    private AudioStreamPlayer? MakeLoop(SoundArchive archive,
        IReadOnlyDictionary<string, SoundDef> defs, string sndName, out float baseVolume)
    {
        var stream = LoadStream(archive, defs, sndName, out baseVolume);
        if (stream == null)
            return null;
        var player = new AudioStreamPlayer { Stream = stream, VolumeDb = -60f, Bus = AudioBuses.Effects };
        AddChild(player);
        return player;
    }

    // Loads a non-looped one-shot (crash/prop start/stop) from a sounds.json def.
    private AudioStreamPlayer? MakeOneShot(SoundArchive archive,
        IReadOnlyDictionary<string, SoundDef> defs, string sndName, out float baseVolume)
    {
        baseVolume = 1f;
        if (!defs.TryGetValue(sndName, out var def))
        {
            Log.Warn("sound", $"sound def not found in sounds.json: {sndName}");
            return null;
        }
        var stream = archive.Find(def.WavName, looped: false);
        if (stream == null)
            return null;
        baseVolume = def.Volume; // unscaled, same convention as MakeLoop above
        var player = new AudioStreamPlayer { Stream = stream, Bus = AudioBuses.Effects };
        AddChild(player);
        return player;
    }

    // A one-shot over a menu sound file, outside sounds.json, so it has no authored volume.
    private AudioStreamPlayer? MenuCuePlayer(SoundArchive? menuSounds, string file)
    {
        if (menuSounds?.Find(file, looped: false, warn: false) is not { } stream)
        {
            Log.Info("sound", $"start count: {file} not in the menu sounds, that cue is silent");
            return null;
        }
        var player = new AudioStreamPlayer { Stream = stream, Bus = AudioBuses.Effects };
        AddChild(player);
        return player;
    }

    // Starts the loop for the spawn (here) and every respawn (the restart hook in Update). ⚠ No
    // fade and no start cue: the original's healthy start is FUN_004b1470(0, 1.0), at full level.
    // That frame's curve volume is written on the same pass (docs/formats/vehicle.md).
    private void StartEngine() => _engine?.Play();
}
