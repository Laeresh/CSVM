using System;
using System.Collections.Generic;
using System.Globalization;
using CSVM.Utils;
using Godot;

namespace CSVM.Spec;

/// <summary>
/// The part of a <see cref="SessionSpec"/> that says where the subject and the camera start and how
/// they are seated, as written on the command line. It holds the seed and spawn pick, the placement
/// pair and its routing, the camera's view and angle, the look stick and the headset's options.
/// Filled by <see cref="SessionSpec.Parse"/> through <see cref="Take"/> and the resolve steps, then
/// read-only. ⚠ Do not add a setter outside this type; a derived spec shares this record by
/// reference. A changed copy goes through a <c>With</c> method.
/// </summary>
public sealed record PlacementSpec
{
    internal PlacementSpec()
    {
    }

    // ---- What the --det bundle pins ------------------------------------------------------------

    /// <summary><c>--no-det</c>: beats both the implication and an explicit <c>--det</c>
    /// (<see cref="SessionSpec.Det"/>).</summary>
    public bool NoDet { get; private set; }

    /// <summary><c>--seed=N</c>, null when unset.</summary>
    public ulong? Seed { get; private set; }

    /// <summary>Resolved. <c>--spawn=N</c>; &lt; 0 means "random pick". <c>--det</c> pins it
    /// to 0: a pinned CHOICE beats a pinned dice roll. A seeded pick still moves when the
    /// mission's spawn list grows. An explicit <c>--spawn=N</c> still wins.</summary>
    public int SpawnIndex { get; private set; } = -1;

    /// <summary><c>--no-pads</c> was passed. Nothing here touches <c>Pads.Disabled</c>.</summary>
    public bool NoPads { get; private set; }

    /// <summary>Resolved. Burst camera dither in degrees. Bursts default it on so
    /// z-fighting flickers across frames. Under <c>--det</c> it defaults off instead, since
    /// bit-identical frames are what a deterministic run is for.</summary>
    public float JitterDeg { get; private set; } = -1f;

    // ---- Placement, as written on the command line --------------------------------------------

    public Vector3? Pos { get; private set; }
    /// <summary>Resolved. Normalised, and derived from <see cref="LookAt"/> in flight, a
    /// point converted against the eye. Null once a degenerate vector is dropped.</summary>
    public Vector3? Direction { get; private set; }
    /// <summary>A POINT, not a vector: the orbit view's pivot, and the freecam's aim when no
    /// <c>--pos</c> was given. The conversion to a direction is one-way and flight-only.</summary>
    public Vector3? LookAt { get; private set; }
    /// <summary>Resolved. Where the plane spawns: <c>--pos</c> routed here in flight, or the
    /// deprecated <c>--spawn-at=</c>, or the empty stage's default.</summary>
    public Vector3? SpawnAt { get; private set; }
    /// <summary>Resolved. The nose direction there, <c>--direction</c> routed in flight, or
    /// the deprecated <c>--spawn-dir=</c>.</summary>
    public Vector3? SpawnDir { get; private set; }
    /// <summary>Resolved. The camera eye: <c>--pos</c> routed here outside flight, or the
    /// deprecated <c>--campos=</c> (which never places the plane, in any mode).</summary>
    public Vector3? CamPos { get; private set; }
    /// <summary>Resolved. The camera's aim, held apart from <see cref="LookAt"/> because a
    /// direction names no pivot and the orbit view needs one.</summary>
    public Vector3? CamDir { get; private set; }
    public float? Yaw { get; private set; }
    public float? Pitch { get; private set; }
    /// <summary>Resolved. The <c>--fov=</c> vertical angle in degrees for the free camera
    /// of <c>--freecam</c>/<c>--anim-lab</c>, null for the decoded external base. It lets an F11
    /// line taken from a cockpit view reproduce that view's angle.</summary>
    public float? Fov { get; private set; }
    /// <summary>Resolved. The <c>--view=</c> numpad digit (0 = chase;
    /// <see cref="Flight.Camera.CameraController.PinnedBackView"/> = the look-behind, <c>--view=back</c>).
    /// The numpad views orbit a FLYING plane, so one asked for outside flight is dropped.</summary>
    public int View { get; private set; }
    /// <summary>Resolved. The <c>--view=</c> SELECTED view mode, <c>chase</c> (the default),
    /// <c>cockpit</c> or <c>nose</c>. Held apart from <see cref="View"/>: a numpad digit is a
    /// momentary pose held for the run. This is the view the pilot flies in and the one the
    /// cycle key changes. Dropped outside flight, like
    /// <see cref="View"/>.</summary>
    public Flight.Airframe.PilotViewMode ViewMode { get; private set; }
    /// <summary>Whether <see cref="ViewMode"/> came from a <c>--view=</c> naming a mode rather than
    /// from the default. Held because Chase is both the default and a nameable mode, so the value
    /// alone cannot say whether the command line asked for it. That matters because
    /// <see cref="SessionSpec.WithSavedDefaultView"/> must not overrule a <c>--view=chase</c>.</summary>
    public bool ViewModeExplicit { get; private set; }
    /// <summary>Whether the pilot's head turns with the aircraft in the cockpit, as the options
    /// file has it. It is null where never set, which leaves the <c>headLook.autohead</c> config
    /// key deciding (<see cref="Flight.Camera.SeatLook.AutoHeadTurn"/>). Dropped under
    /// <c>--det</c> like every other saved option.</summary>
    public bool? AutoHeadTurn { get; private set; }
    /// <summary>The <c>--look=x,y</c> right-stick deflection held for the whole
    /// run, both in [−1, 1], +x right and +y up. It is the scripted twin of pushing the look stick,
    /// and the only way a headless run aims it. Drives the chase camera's swing and the first-person
    /// head alike, so one run can compare the two. Zero (the default) is a centred stick,
    /// and a live stick beats it while deflected.</summary>
    public Vector2 PinnedLook { get; private set; }
    /// <summary>The stand-in headset <c>--xr-sim[=spec]</c> asks for, null on every other launch.
    /// <c>Launch/XrSession.cs</c> boots it when no OpenXR runtime is live; docs/cli.md has the
    /// tokens and the launch it needs.</summary>
    public XrSimSpec? XrSim { get; private set; }
    /// <summary>The frame a headset's chase view rides, <c>--xr-chase=rigid|level</c>: locked to the
    /// aircraft's attitude (the default) or to its heading alone. A flat launch never reads it.</summary>
    public Flight.Camera.XrChase XrChase { get; private set; }
    /// <summary><c>--xr-tune</c>: the VR cockpit tuning lab, live nudges of the flown plane's interior
    /// scale and eye offset with a save into <c>data/vr_cockpits.json</c>. Read only by a stereo
    /// session; a flat launch ignores it.</summary>
    public bool XrTune { get; private set; }
    /// <summary><c>--xr-render-scale=50..125</c>, the headset's eye size as a percentage of the
    /// runtime's recommendation, one of <see cref="VrRenderScaleSetting.Words"/>. Null
    /// when not given, and for an unknown word with a note. Beats the saved option.</summary>
    public string? XrRenderScale { get; private set; }
    /// <summary><c>--xr-vignette=off|mild|strong</c>, the headset's tunnel vignette. Null when not
    /// given, and for an unknown word with a note. Beats the saved option.</summary>
    public string? XrVignette { get; private set; }
    /// <summary><c>--xr-quality=vr|flat</c>, whether a headset session flies the VR quality profile
    /// (the default) or the flat options. Null when not given, and for an unknown word with a note.</summary>
    public string? XrQuality { get; private set; }
    /// <summary><c>--xr-foveation=on|off</c>, whether a headset shades the edges of each eye coarser.
    /// Null when not given, and for an unknown word with a note. Beats the VR profile's choice.</summary>
    public string? XrFoveation { get; private set; }

    /// <summary>The replacement for <paramref name="arg"/> when it is one of this record's
    /// deprecated spellings, for <see cref="SessionSpec.Deprecated"/>; null otherwise.</summary>
    internal static (string Old, string New)? Deprecation(string arg) =>
        arg.StartsWith("--spawn-at=") ? ("--spawn-at", "--pos")
        : arg.StartsWith("--spawn-dir=") ? ("--spawn-dir", "--direction")
        : arg.StartsWith("--campos=") ? ("--campos", "--pos")
        : null;

    /// <summary>A copy flying <paramref name="mode"/> as its selected view.</summary>
    internal PlacementSpec WithViewMode(Flight.Airframe.PilotViewMode mode) => this with { ViewMode = mode };

    /// <summary>A copy with <see cref="AutoHeadTurn"/> set to <paramref name="on"/>.</summary>
    internal PlacementSpec WithAutoHeadTurn(bool on) => this with { AutoHeadTurn = on };

    /// <summary>Claims <paramref name="arg"/> when it is one of this record's flags, and says so.
    /// Last occurrence wins, as in <see cref="SessionSpec.Parse"/>.</summary>
    internal bool Take(string arg, List<SessionSpec.Note> notes)
    {
        if (arg.StartsWith("--seed=")) { Seed = ulong.Parse(arg["--seed=".Length..]); }
        else if (arg == "--no-pads") { NoPads = true; }
        else if (arg == "--no-det") { NoDet = true; }
        else if (arg.StartsWith("--spawn=")) { SpawnIndex = int.Parse(arg["--spawn=".Length..]); }
        else if (arg.StartsWith("--spawn-at=")) { SpawnAt = SessionSpec.ParseVec3(arg["--spawn-at=".Length..]); }
        else if (arg.StartsWith("--spawn-dir=")) { SpawnDir = SessionSpec.ParseVec3(arg["--spawn-dir=".Length..]); }
        else if (arg.StartsWith("--jitter=")) { JitterDeg = Flt(arg["--jitter=".Length..]); }
        else if (arg.StartsWith("--yaw=")) { Yaw = Flt(arg["--yaw=".Length..]); }
        else if (arg.StartsWith("--pitch=")) { Pitch = Flt(arg["--pitch=".Length..]); }
        else if (arg.StartsWith("--fov=")) { Fov = Flt(arg["--fov=".Length..]); }
        else if (arg.StartsWith("--pos=")) { Pos = SessionSpec.ParseVec3(arg["--pos=".Length..]); }
        else if (arg.StartsWith("--direction=")) { Direction = SessionSpec.ParseVec3(arg["--direction=".Length..]); }
        else if (arg.StartsWith("--campos=")) { CamPos = SessionSpec.ParseVec3(arg["--campos=".Length..]); }
        else if (arg.StartsWith("--lookat=")) { LookAt = SessionSpec.ParseVec3(arg["--lookat=".Length..]); }
        else if (arg.StartsWith("--view="))
        {
            string want = arg["--view=".Length..];
            // The selected modes are checked first: they are names, so they cannot collide
            // with a digit or with 'back'. A numpad digit means the other concept.
            if (Flight.Airframe.PilotView.Parse(want) is { } mode)
            {
                ViewMode = mode;
                ViewModeExplicit = true;
            }
            else
            {
                View = SessionSpec.ParseView(want);
                if (View == 0)
                {
                    notes.Add(new SessionSpec.Note("core", $"--view={want} is not a numpad view (1-4, 6-9), 'back', 'flyby', or a view mode (chase/cockpit/nose), using the chase camera"));
                }
            }
        }
        else if (arg.StartsWith("--look="))
        {
            string want = arg["--look=".Length..];
            if (SessionSpec.ParseLook(want) is { } look)
            {
                PinnedLook = look;
            }
            else
            {
                notes.Add(new SessionSpec.Note("core", $"--look={want} is not an x,y pair, leaving the look stick centred"));
            }
        }
        else if (arg == "--xr-tune")
        {
            XrTune = true;
        }
        else if (arg.StartsWith("--xr-chase="))
        {
            string want = arg["--xr-chase=".Length..];
            if (Enum.TryParse(want, ignoreCase: true, out Flight.Camera.XrChase chase)
                && Enum.IsDefined(chase) && !int.TryParse(want, out _))
            {
                XrChase = chase;
            }
            else
            {
                notes.Add(new SessionSpec.Note("core", $"--xr-chase={want} is not rigid or level, ignoring it"));
            }
        }
        else if (SessionSpec.TryWordFlag(arg, VrRenderScaleSetting.Lookup, notes, out string? renderScaleWord))
        {
            XrRenderScale = renderScaleWord ?? XrRenderScale;
        }
        else if (SessionSpec.TryWordFlag(arg, VrVignetteSetting.Lookup, notes, out string? vignetteWord))
        {
            XrVignette = vignetteWord ?? XrVignette;
        }
        else if (SessionSpec.TryWordFlag(arg, VrQuality.Lookup, notes, out string? xrQualityWord))
        {
            XrQuality = xrQualityWord ?? XrQuality;
        }
        else if (SessionSpec.TryWordFlag(arg, VrQuality.FoveationLookup, notes, out string? foveationWord))
        {
            XrFoveation = foveationWord ?? XrFoveation;
        }
        else if (arg == "--xr-sim") { XrSim = XrSimSpec.Default; }
        else if (arg.StartsWith("--xr-sim="))
        {
            var problems = new List<string>();
            XrSim = XrSimSpec.Parse(arg["--xr-sim=".Length..], problems);
            foreach (string problem in problems)
            {
                notes.Add(new SessionSpec.Note("core", problem));
            }
        }
        else
        {
            return false;
        }

        return true;
    }

    /// <summary>The two values the --det bundle PINS, run where <see cref="SessionSpec.Parse"/>'s
    /// resolution reached them. <paramref name="det"/> is <see cref="SessionSpec.Det"/>, and
    /// <paramref name="burst"/> says the capture takes more than one shot.</summary>
    internal void ResolveDet(bool det, bool burst)
    {
        if (det && SpawnIndex < 0)
        {
            SpawnIndex = 0;
        }
        if (JitterDeg < 0f)
        {
            JitterDeg = burst && !det ? 0.15f : 0f;
        }
    }

    /// <summary>Drops each camera request the arbitrated <paramref name="mode"/> has no camera for,
    /// with a note, at the point <see cref="SessionSpec.Parse"/>'s resolution reached them.</summary>
    internal void ResolveViews(List<SessionSpec.Note> notes, SessionMode mode)
    {
        bool fly = mode == SessionMode.Fly;
        // The numpad views orbit a FLYING plane; the other modes have their own cameras (the
        // viewer's orbit, the spectator freecam) placed with --pos/--direction instead.
        if (View != 0 && !fly)
        {
            notes.Add(new SessionSpec.Note("core", $"--view={View} is a flight camera; ignoring it outside --fly/--stunt"));
            View = 0;
        }
        // Same rule for the two first-person modes: they sit on a flown aircraft's camera.
        if (ViewMode != Flight.Airframe.PilotViewMode.Chase && !fly)
        {
            notes.Add(new SessionSpec.Note("core", $"--view={Flight.Airframe.PilotView.Name(ViewMode)} is a flight camera; "
                         + "ignoring it outside --fly/--stunt"));
            ViewMode = Flight.Airframe.PilotViewMode.Chase;
        }
        // Flight and the viewer own their angles, so only the two free-camera modes take one.
        // Godot clamps a camera to 1..179 on its own, so a value outside it is a typo, not a request.
        if (Fov is { } fov && !(mode == SessionMode.Freecam || mode == SessionMode.AnimLab))
        {
            notes.Add(new SessionSpec.Note("core", $"--fov={fov.ToString(CultureInfo.InvariantCulture)} sets the free camera's angle; ignoring it outside --freecam/--anim-lab"));
            Fov = null;
        }
        else if (Fov is { } bad && (bad < 1f || bad > 179f))
        {
            notes.Add(new SessionSpec.Note("core", $"--fov={bad.ToString(CultureInfo.InvariantCulture)} is outside 1..179 degrees; keeping the decoded base"));
            Fov = null;
        }
    }

    /// <summary>Routes <c>--pos</c>/<c>--direction</c> onto the per-mode plumbing (docs/cli.md "the
    /// placement pair"): the plane's spawn override in flight, the camera's placement everywhere
    /// else. Routed here, in one place, so no downstream consumer asks what mode it is in.
    /// The flags <paramref name="fly"/>, <paramref name="versus"/> and <paramref name="emptyStage"/> are the
    /// arbitrated mode's. A generated stage passes its biome's <paramref name="generated"/>, a career sortie <paramref name="career"/>.</summary>
    internal void ResolveRouting(List<SessionSpec.Note> notes, bool fly, bool versus, bool emptyStage, Mech3.Generated.BiomeProfile? generated = null, bool career = false)
    {
        if (fly && Direction == null && LookAt is { } aimPoint && (Pos ?? SpawnAt) is { } eye)
        {
            Direction = aimPoint - eye;
        }
        if (Direction is { } aim)
        {
            Direction = aim.LengthSquared() > 1e-6f ? aim.Normalized() : null;
        }
        if (Pos is { } place)
        {
            if (fly)
            {
                SpawnAt = place;
            }
            else
            {
                CamPos = place;
            }
        }
        if (Direction is { } dir)
        {
            if (fly)
            {
                SpawnDir = dir;
            }
            else
            {
                CamDir = dir;
            }
        }
        // A nose direction with nothing to place it on is a silently ignored argument: the spawn
        // override only engages when a position was given.
        if (fly && SpawnDir != null && SpawnAt == null)
        {
            notes.Add(new SessionSpec.Note("core", "--direction ignored: flight steers the nose from the spawn override, which needs --pos"));
        }
        // The empty stage has no mission spawn list, so the subject starts over the grid origin. It
        // goes through the fields --pos resolves into, so an explicit placement wins. A Dogfight
        // walks the stage's own spawn ring instead, which a default here would beat.
        if (emptyStage)
        {
            if (fly)
            {
                if (!versus)
                {
                    SpawnAt ??= new Vector3(0f, Mech3.Scene.EmptyStage.SpawnAltitude, 0f);
                }
            }
            else
            {
                CamPos ??= Mech3.Scene.EmptyStage.CameraPos;
            }
        }
        // The mission's spawns stand on the chapter's old ground, which the biome may bury. A career sortie
        // flies from its own start over the new ground, which an override would beat.
        if (generated != null)
        {
            var over = new Vector3(Mech3.Generated.GeneratedWorld.CentreOf(generated).X, generated.SpawnAltitude, Mech3.Generated.GeneratedWorld.CentreOf(generated).Y);
            if (!fly)
            {
                CamPos ??= over;
            }
            else if (!career)
            {
                SpawnAt ??= over;
            }
        }
    }

    private static float Flt(string s) => float.Parse(s, CultureInfo.InvariantCulture);
}
