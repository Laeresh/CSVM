using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Flight.Airframe;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Utils;
using Godot;

namespace CSVM.Spec;

/// <summary>
/// The part of a <see cref="SessionSpec"/> that says which aircraft are flown and fought, as
/// written on the command line. It holds the planes and panes, their weapons and fire, the AI
/// opposition, the assists, the scripted stick and lever, and the liveries. Filled by
/// <see cref="SessionSpec.Parse"/> through <see cref="Take"/> and the resolve steps, then
/// read-only. ⚠ Do not add a setter outside this type; a derived spec shares this record by
/// reference. A changed copy goes through a <c>With</c> method.
/// </summary>
public sealed record AircraftSpec
{
    /// <summary>The synthetic stand-in's model root and the <c>nodename</c> its player def names
    /// (<c>Tooling/SyntheticPlane.cs</c>).</summary>
    public const string SyntheticPlaneName = "probe_plane";

    internal AircraftSpec()
    {
    }

    /// <summary>The aircraft a spec flies when <c>--plane=</c> names none, set once at startup.
    /// <c>--synthetic-data</c> points it at the stand-in, the one aircraft its tree carries. A spec
    /// a suite builds without naming a plane then flies what the data holds.</summary>
    public static string DefaultPlane { get; set; } = "player_bhawk";

    public string PlaneName { get; private set; } = DefaultPlane;
    /// <summary>The <c>--plane=</c> list; empty when a single plane (or none) was named.</summary>
    public IReadOnlyList<string> PlaneNames { get; private set; } = Array.Empty<string>();
    /// <summary>Resolved. Splitscreen panes. A <c>--plane=</c> list of several states the
    /// count on its own; an explicit <c>--players=</c> still wins. Clamped to the rig's capacity,
    /// and back to 1 for any static view, splitscreen is a flight mode, it needs planes to fly.</summary>
    public int Players { get; private set; } = 1;
    public bool PlayersExplicit { get; private set; }
    public string? LoadoutOverride { get; private set; }
    public string? RocketOverride { get; private set; }

    /// <summary>The fits chosen on the menu's loadout screen, one per player pane and null where a
    /// pane took the stock fit. Empty outside a menu launch. An explicit <see cref="LoadoutOverride"/>
    /// or <see cref="RocketOverride"/> beats these: both are testing flags reaching nothing a player
    /// has. A playtest row's evidence depends on getting the fit it names.</summary>
    public IReadOnlyList<LoadoutChoice?> MenuLoadouts { get; private set; } = Array.Empty<LoadoutChoice?>();

    /// <summary>The custom plane each player picked, one per pane and null where a pane took a
    /// stock airframe; empty outside a menu launch. The def rides here rather than its store name
    /// because the launch reads it four times (guns, pylons, paint, armour). A plane deleted
    /// mid-session must not change what is flying.</summary>
    public IReadOnlyList<CustomPlaneDef?> MenuCustomPlanes { get; private set; } =
        Array.Empty<CustomPlaneDef?>();

    public int GunSelect { get; private set; }

    /// <summary><c>--target=</c>: the scripted twin of the targeting keys. It takes
    /// <c>nearest</c> / <c>crosshair</c> / <c>next</c> / <c>none</c>. It also takes the name of a
    /// target to pin (<c>ai1_player_fury</c>). Applied ONCE per human pane, on the first frame its pool has
    /// anything in it; the selection cycles normally afterwards. Null when the flag was absent, which
    /// is not the same as <c>none</c> (absent leaves the ordinary auto-acquire alone).</summary>
    public string? TargetSelect { get; private set; }
    public bool InfiniteAmmo { get; private set; }
    /// <summary><c>--no-damage</c>: a human seat's aircraft spends nothing from its damage pools, so fire never brings it down.</summary>
    public bool NoDamage { get; private set; }
    /// <summary>The <c>--ammo=</c> low-ammo start knob: caps both gun groups and pylons to this many
    /// rounds at rig build, bypassing config.json. That file is what <c>--det</c> drops, so the cap
    /// survives it.
    /// Null when the flag was absent. Mutually exclusive with <see cref="InfiniteAmmo"/>, whichever
    /// flag comes last in the arg list wins; the loser is logged in
    /// <see cref="SessionSpec.Warnings"/>.</summary>
    public int? AmmoCap { get; private set; }
    public bool AutoFire { get; private set; }
    public bool AutoFireRockets { get; private set; }

    /// <summary><c>--headlight</c>: every human seat's headlight switch starts on, the scripted
    /// twin of pressing H. It still draws under Enhanced graphics alone.</summary>
    public bool HeadlightOn { get; private set; }

    /// <summary><c>--incoming[=metres[,wep_id]]</c>: the incoming-fire test rig, a phantom shooter
    /// on each player's six walking a burst into the airframe. Both cues and the shield behind
    /// them are then reachable without an AI gunner. The metres offset the burst sideways (default none,
    /// on the airframe); a wide one is the rig's own able-to-fail control. Null when the flag was
    /// absent.</summary>
    public float? IncomingPass { get; private set; }
    /// <summary>Which weapon <c>--incoming</c> fires; null takes the target's own first gun.</summary>
    public string? IncomingWeapon { get; private set; }
    /// <summary><c>--ai=&lt;plane&gt;[:&lt;net&gt;][:accent=&lt;id&gt;][:def=&lt;vehicle def&gt;][:team=&lt;id&gt;][:n=&lt;count&gt;][:pos=x,y,z][,…]</c>:
    /// AI-piloted aircraft spawned into the flight session (docs/cli.md). <c>def=</c> names the
    /// militia variant flown; without it the airframe's base def. One entry can stand for a
    /// squadron (<see cref="AiPlaneEntry.Count"/>). Null when the flag was absent.</summary>
    public IReadOnlyList<AiPlaneEntry>? AiPlanes { get; private set; }
    /// <summary><c>--ai-damage=&lt;fraction&gt;</c>: the hull health fraction every <c>--ai=</c> plane
    /// is spent down to as it spawns. Its authored injure_anims stages are then already up in a
    /// scripted shot. Null when the flag was absent. <c>--damage=</c> is the player's counterpart
    /// and writes per-part HP, which an AI airframe resolves none of.</summary>
    public float? AiHullDamage { get; private set; }
    /// <summary><c>--canopy-holes[=&lt;1-5&gt;]</c>: open this many of the five canopy glass holes on
    /// the flown aircraft as it spawns. It opens them through the same cue and
    /// <c>cockpit_bulletholes</c> defs an incoming burst uses. A scripted shot then catches the
    /// glass already struck. Null when the flag was absent.</summary>
    public int? CanopyHoles { get; private set; }
    /// <summary><c>--ai-attack[=&lt;1-9&gt;]</c>: arm every AI plane this session spawns with the
    /// D14 forward-gun gunnery at the given skill rating. Bare, each plane flies its def's own
    /// ratings (<see cref="AiAttackSkillExplicit"/> false). Dead-eye and quick-draw are interpolated
    /// from <c>ai_skill_parameters</c>. Each auto-targets the nearest hostile aircraft.
    /// Null when the flag was absent.</summary>
    public int? AiAttackSkill { get; private set; }

    /// <summary><c>--ai-targeting=&lt;aircraft-first|decoded&gt;</c>: whether both AI pickers rank
    /// live enemy aircraft ahead of every turret and structure candidate, which is the default.
    /// The other word runs the decoded picker's own order, which has no class priority
    /// (<see cref="Flight.Ai.AiTargetRanking.AircraftFirst"/>). The class biases are spent either
    /// way.</summary>
    public bool AircraftFirstTargeting { get; private set; } = true;

    /// <summary>True only for <c>--ai-attack=&lt;N&gt;</c>, the typed rating. Bare <c>--ai-attack</c>
    /// arms the gunnery without an opinion on skill, so each plane flies its own vehicle def's
    /// authored slots. A typed rating stands in for those, unshifted by the difficulty; a rating
    /// the spawn brings itself stays ahead of it.</summary>
    public bool AiAttackSkillExplicit { get; private set; }

    /// <summary><c>--difficulty=&lt;normal|hard|hardest&gt;</c> (or <c>game.difficulty</c>): the
    /// setting a hostile spawn's armour and health scale by (0.75 / 1.0 / 1.25). Its pilot's
    /// nine skill ratings shift by (-2 / 0 / +2), both from one k
    /// (<see cref="CSVM.Flight.Hangar.Difficulty"/>). Defaults to Normal, which is what the executable's
    /// own settings registration writes.</summary>
    public int Difficulty { get; private set; } = CSVM.Flight.Hangar.Difficulty.Normal;

    /// <summary>True when <c>--difficulty=</c> named a tier this parser took. The flag outranks
    /// the saved option (<see cref="SessionSpec.WithSavedDifficulty"/>). A flag whose word was
    /// refused counts as absent, so the saved tier still applies under a typo.</summary>
    public bool DifficultyExplicit { get; private set; }

    /// <summary>The saved targeting setting (<see cref="SessionSpec.WithSavedNearestAfterKill"/>),
    /// off by default. A target that dies is replaced by the nearest live member of the current
    /// cycle rather than by the cycle's head. No flag names it, an Options screen is its only
    /// source.</summary>
    public bool NearestAfterKill { get; private set; }

    /// <summary><c>--aim-assist=</c>, or the saved word (<see cref="SessionSpec.WithSavedAimAssist"/>):
    /// the gun aim assist every human seat fires with
    /// (<see cref="Flight.Weapons.SeatTargeting.AimAssistLevel"/>). Original by default.</summary>
    public AimAssistLevel AimAssistLevel { get; private set; }

    /// <summary><c>--lead-marker</c>, or the saved switch (<see cref="SessionSpec.WithSavedLeadMarker"/>):
    /// every human pane marks the tracked hostile's intercept point (<see cref="Flight.Hud.TargetHud"/>).
    /// Off by default.</summary>
    public bool LeadMarker { get; private set; }

    /// <summary>True when <c>--aim-assist=</c> named a level, which outranks the saved value.</summary>
    public bool AimAssistExplicit { get; private set; }

    /// <summary>True when <c>--lead-marker</c> was given, which outranks the saved value.</summary>
    public bool LeadMarkerExplicit { get; private set; }

    /// <summary><c>--throttle-plate</c>, or the saved switch
    /// (<see cref="SessionSpec.WithSavedThrottlePlate"/>): every human pane draws the commanded
    /// lever beside the speedometer (<see cref="Flight.Hud.ThrottlePlate"/>). Off by default.</summary>
    public bool ThrottlePlate { get; private set; }

    /// <summary>True when <c>--throttle-plate</c> was given, which outranks the saved value.</summary>
    public bool ThrottlePlateExplicit { get; private set; }

    /// <summary><c>--no-assist</c>: disable the D15 rubber-band assist, every spawned AI mode
    /// machine gets <c>AssistEnabled</c> false, so the lay-off mode is never entered (pursue
    /// only). Default off: the assist is the original's shipped behaviour.</summary>
    public bool NoAssist { get; private set; }

    /// <summary><c>--hud-text</c>: draw the flight text block, the remake-only speed, altitude,
    /// throttle and damage readout in each pilot pane's upper left. Off by default and saved
    /// nowhere. No screen offers the block, so this flag and the options file's own
    /// <c>flightTextBlock</c> key are its two doors. This one survives <c>--det</c>, which reads
    /// no saved option, so a probe can read the block without any pinned golden carrying it.</summary>
    public bool HudText { get; private set; }

    public (FlightInput, float)[][]? HoldSets { get; private set; }

    /// <summary>The <c>--lever=</c> schedule: commanded-lever steps in eighths, each at its own
    /// sim-second, played on every human-flown seat as the digit row's keys play them. Null when
    /// the flag is absent, which is every ordinary run.</summary>
    public IReadOnlyList<(float At, float Lever)>? LeverSteps { get; private set; }
    /// <summary>The <c>--damage=</c> preset pairs (part, fraction 0–1); null when <c>--damage</c>
    /// carried no value.</summary>
    public IReadOnlyList<(string Part, float Fraction)>? DamagePreset { get; private set; }

    // ---- Liveries -----------------------------------------------------------------------------

    public IReadOnlyList<string>? PaintNames { get; private set; }
    public IReadOnlyList<Color>? PaintColorOverride { get; private set; }
    public IReadOnlyList<int>? PaintDecalOverride { get; private set; }

    /// <summary>The <c>--paint-decal=</c> slots naming a decal-folder picture, or <c>none</c> for no decal; null for an index.</summary>
    public IReadOnlyList<string?>? PaintDecalPictures { get; private set; }
    public ulong PaintSeed { get; private set; }
    public bool PaintSeedExplicit { get; private set; }

    /// <summary>Parse <c>--plane=</c>: one node name, or a comma-separated list, one plane per
    /// player for splitscreen (the launchscreen's simultaneous pick produces the same list).</summary>
    public static IReadOnlyList<string> ParsePlanes(string value)
    {
        var names = new List<string>();
        foreach (var name in value.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            names.Add(name.Trim());
        }
        return names;
    }

    /// <summary>Parse the scripted hold argument: '|' separates one sequence per player (the last
    /// one covers any remaining players, so a single-sequence argument still drives everyone).
    /// ';' separates that sequence's segments, each "pitch,roll,yaw,throttle" with an optional
    /// "@seconds" duration. The last segment (or one without a duration) holds forever.</summary>
    public static (FlightInput, float)[][] ParseHold(string s)
    {
        var players = new List<(FlightInput, float)[]>();
        foreach (var perPlayer in s.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            var segments = new List<(FlightInput, float)>();
            foreach (var seg in perPlayer.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var at = seg.Split('@');
                var p = at[0].Split(',');
                segments.Add((new FlightInput { Pitch = Flt(p[0]), Roll = Flt(p[1]), Yaw = Flt(p[2]), Throttle = Flt(p[3]) },
                              at.Length > 1 ? Flt(at[1]) : 0f));
            }
            players.Add(segments.ToArray());
        }
        return players.ToArray();
    }

    /// <summary>Parse the lever schedule: ';'-separated "eighths@seconds" steps, ascending in time,
    /// where eighths is 0 to 8 as the digit row reads it. A step is one press of that digit at that
    /// sim-second, so the commanded lever jumps and stays. The live lever then slews to it at its
    /// own rate, and that gap is what the exhaust smoke charges from.</summary>
    public static (float At, float Lever)[] ParseLever(string s)
    {
        var steps = new List<(float, float)>();
        foreach (var step in s.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var at = step.Split('@');
            steps.Add((at.Length > 1 ? Flt(at[1]) : 0f, Math.Clamp(Flt(at[0]), 0f, 8f) / 8f));
        }
        steps.Sort((a, b) => a.Item1.CompareTo(b.Item1));
        return steps.ToArray();
    }

    /// <summary>Parse <c>--paint-color=</c>: up to three '/'-separated byte triples (body / dark
    /// trim / light trim); a missing slot repeats the last one given.</summary>
    public static Color[] ParsePaintColors(string spec)
    {
        var parts = spec.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var outc = new Color[3];
        for (int i = 0; i < 3; i++)
        {
            var v = SessionSpec.ParseVec3(parts[Math.Min(i, parts.Length - 1)]);
            outc[i] = PaintScheme.FromBytes((int)v.X, (int)v.Y, (int)v.Z);
        }
        return outc;
    }

    /// <summary>Parse <c>--paint-decal=</c>: up to three comma-separated indices (nose / tail /
    /// wing); a missing slot repeats the last one given. A slot naming a picture reads -1.</summary>
    public static int[] ParsePaintDecals(string spec) =>
        DecalSlots(spec).Select(p => int.TryParse(p, out int index) ? index : -1).ToArray();

    /// <summary>The <c>--paint-decal=</c> slots that name a picture rather than an index, null for none.</summary>
    public static string?[]? ParsePaintDecalPictures(string spec) =>
        DecalSlots(spec).Select(p => int.TryParse(p, out _) ? null : p).ToArray() is var names && names.Any(n => n != null) ? names : null;

    /// <summary>Parse <c>--damage=</c> presets: "nose:0.25,leftwing:40", part:fraction pairs,
    /// values &gt; 1 read as percent. Malformed pairs are skipped, and appended to
    /// <paramref name="rejected"/> when one is supplied, so the caller can report them.</summary>
    public static List<(string Part, float Fraction)> ParseDamagePreset(string s, List<string>? rejected = null)
    {
        var list = new List<(string, float)>();
        foreach (var item in s.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = item.Split(':');
            if (kv.Length == 2 && float.TryParse(kv[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float v))
            {
                list.Add((kv[0].Trim(), Mathf.Clamp(v > 1f ? v / 100f : v, 0f, 1f)));
            }
            else
            {
                rejected?.Add(item);
            }
        }
        return list;
    }

    /// <summary>A copy flying <paramref name="names"/> on <paramref name="players"/> panes, with each
    /// pane's custom plane and fit. An empty list keeps this copy's <see cref="PlaneName"/>.</summary>
    internal AircraftSpec WithPlanes(IReadOnlyList<string> names, IReadOnlyList<CustomPlaneDef?> customs,
        IReadOnlyList<LoadoutChoice?> fits, int players) =>
        this with
        {
            PlaneNames = names,
            PlaneName = names.Count > 0 ? names[0] : PlaneName,
            MenuCustomPlanes = customs,
            MenuLoadouts = fits,
            Players = players,
        };

    /// <summary>A copy flying one pane.</summary>
    internal AircraftSpec WithOneSeat() => this with { Players = 1 };

    /// <summary>A copy at difficulty tier <paramref name="tier"/>.</summary>
    internal AircraftSpec WithDifficulty(int tier) => this with { Difficulty = tier };

    /// <summary>A copy with <see cref="NearestAfterKill"/> set to <paramref name="on"/>.</summary>
    internal AircraftSpec WithNearestAfterKill(bool on) => this with { NearestAfterKill = on };

    /// <summary>A copy with <see cref="AimAssistLevel"/> set to <paramref name="level"/>.</summary>
    internal AircraftSpec WithAimAssistLevel(AimAssistLevel level) => this with { AimAssistLevel = level };

    /// <summary>A copy with <see cref="LeadMarker"/> set to <paramref name="on"/>.</summary>
    internal AircraftSpec WithLeadMarker(bool on) => this with { LeadMarker = on };

    /// <summary>A copy with <see cref="ThrottlePlate"/> set to <paramref name="on"/>.</summary>
    internal AircraftSpec WithThrottlePlate(bool on) => this with { ThrottlePlate = on };

    /// <summary>Claims <paramref name="arg"/> when it is one of this record's flags, and says so.
    /// Last occurrence wins, as in <see cref="SessionSpec.Parse"/>.</summary>
    internal bool Take(string arg, List<SessionSpec.Note> notes)
    {
        if (arg.StartsWith("--plane="))
        {
            PlaneNames = ParsePlanes(arg["--plane=".Length..]);
            if (PlaneNames.Count > 0)
            {
                PlaneName = PlaneNames[0];
            }
        }
        else if (arg.StartsWith("--paint=")) { PaintNames = arg["--paint=".Length..].Split(',', StringSplitOptions.TrimEntries); }
        else if (arg.StartsWith("--paint-color=")) { PaintColorOverride = ParsePaintColors(arg["--paint-color=".Length..]); }
        else if (arg.StartsWith("--paint-decal=")) { PaintDecalOverride = ParsePaintDecals(arg["--paint-decal=".Length..]); PaintDecalPictures = ParsePaintDecalPictures(arg["--paint-decal=".Length..]); }
        else if (arg.StartsWith("--paint-seed=")) { PaintSeed = ulong.Parse(arg["--paint-seed=".Length..]); PaintSeedExplicit = true; }
        else if (arg.StartsWith("--loadout=")) { LoadoutOverride = arg["--loadout=".Length..]; }
        else if (arg == "--infinite-ammo")
        {
            InfiniteAmmo = true;
            if (AmmoCap != null)
            {
                notes.Add(new SessionSpec.Note("weapons", "--infinite-ammo overrides the earlier --ammo=; using infinite ammo"));
                AmmoCap = null;
            }
        }
        else if (arg == "--no-damage") { NoDamage = true; }
        else if (arg.StartsWith("--ammo="))
        {
            AmmoCap = int.Parse(arg["--ammo=".Length..]);
            if (InfiniteAmmo)
            {
                notes.Add(new SessionSpec.Note("weapons", "--ammo= overrides the earlier --infinite-ammo; using the capped load"));
                InfiniteAmmo = false;
            }
        }
        else if (arg == "--incoming") { IncomingPass = IncomingFire.DefaultPass; }
        else if (arg.StartsWith("--incoming="))
        {
            var parts = arg["--incoming=".Length..].Split(',');
            IncomingPass = parts[0].Length > 0 ? Flt(parts[0]) : IncomingFire.DefaultPass;
            if (parts.Length > 1 && parts[1].Length > 0)
                IncomingWeapon = parts[1];
        }
        else if (arg.StartsWith("--ai="))
        {
            var entries = new List<AiPlaneEntry>();
            foreach (var token in arg["--ai=".Length..].Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var segments = token.Split(':');
                string plane = segments[0];
                string? net = null;
                int? accent = null;
                string? def = null;
                int? team = null;
                int count = 1;
                Vector3? pos = null;
                for (int si = 1; si < segments.Length; si++)
                {
                    if (segments[si].StartsWith("accent="))
                        accent = int.Parse(segments[si]["accent=".Length..]);
                    else if (segments[si].StartsWith("def="))
                        def = segments[si]["def=".Length..];
                    else if (segments[si].StartsWith("team="))
                        team = int.Parse(segments[si]["team=".Length..]);
                    else if (segments[si].StartsWith("n="))
                        count = Math.Max(1, int.Parse(segments[si]["n=".Length..]));
                    else if (segments[si].StartsWith("pos="))
                        pos = SessionSpec.ParseVec3Slashed(segments[si]["pos=".Length..]);
                    else if (segments[si].Length > 0 && net == null)
                        net = segments[si];
                }
                if (plane.Length > 0)
                    entries.Add(new AiPlaneEntry(plane, net, accent, def, team, count, pos));
            }
            if (entries.Count > 0)
                AiPlanes = entries;
        }
        else if (arg.StartsWith("--ai-damage=")) { AiHullDamage = Math.Clamp(Flt(arg["--ai-damage=".Length..]), 0f, 1f); }
        else if (arg == "--canopy-holes") { CanopyHoles = 1; }
        else if (arg.StartsWith("--canopy-holes="))
        {
            CanopyHoles = Math.Clamp(int.Parse(arg["--canopy-holes=".Length..]),
                1, Flight.Hud.CanopyHoleCue.HoleCount);
        }
        // An unknown word keeps the default rather than picking a policy, the same rule
        // --difficulty= follows. A misspelling must not quietly change what the AI fights.
        else if (arg.StartsWith("--ai-targeting="))
        {
            string mode = arg["--ai-targeting=".Length..];
            if (mode is "decoded" or "aircraft-first")
                AircraftFirstTargeting = mode == "aircraft-first";
        }
        else if (arg == "--ai-attack") { AiAttackSkill = 5; }
        else if (arg.StartsWith("--ai-attack="))
        {
            AiAttackSkill = Math.Clamp(int.Parse(arg["--ai-attack=".Length..]), 1, 9);
            AiAttackSkillExplicit = true;
        }
        // An unparseable tier keeps the default rather than picking one: silently flying
        // Hardest because a name was misspelled is a balance change nobody asked for.
        else if (arg.StartsWith("--difficulty="))
        {
            if (CSVM.Flight.Hangar.Difficulty.Parse(arg["--difficulty=".Length..]) is { } tier)
            {
                Difficulty = tier;
                DifficultyExplicit = true;
            }
        }
        else if (arg == "--no-assist") { NoAssist = true; }
        else if (arg == "--hud-text") { HudText = true; }
        else if (arg == "--fire") { AutoFire = true; }
        else if (arg == "--headlight") { HeadlightOn = true; }
        // An unknown word keeps the default, the rule --difficulty= follows.
        else if (arg.StartsWith("--aim-assist="))
        {
            string word = arg["--aim-assist=".Length..].Trim().ToLowerInvariant();
            if (AimAssistSetting.IsWord(word))
            {
                AimAssistLevel = AimAssistSetting.LevelOf(word);
                AimAssistExplicit = true;
            }
        }
        else if (arg == "--lead-marker") { LeadMarker = LeadMarkerExplicit = true; }
        else if (arg == "--throttle-plate") { ThrottlePlate = ThrottlePlateExplicit = true; }
        else if (arg == "--fire-rockets") { AutoFireRockets = true; }
        else if (arg.StartsWith("--gun-select=")) { GunSelect = int.Parse(arg["--gun-select=".Length..]); }
        else if (arg.StartsWith("--target=")) { TargetSelect = arg["--target=".Length..].Trim(); }
        else if (arg.StartsWith("--rocket=")) { RocketOverride = arg["--rocket=".Length..]; }
        else if (arg.StartsWith("--players=")) { Players = int.Parse(arg["--players=".Length..]); PlayersExplicit = true; }
        else if (arg.StartsWith("--hold=")) { HoldSets = ParseHold(arg["--hold=".Length..]); }
        else if (arg.StartsWith("--lever=")) { LeverSteps = ParseLever(arg["--lever=".Length..]); }
        else
        {
            return false;
        }

        return true;
    }

    /// <summary>Whether <paramref name="arg"/> is one of this record's flags that bypass the
    /// launchscreen.</summary>
    internal static bool IsContentArg(string arg) => arg.StartsWith("--plane=");

    /// <summary>The <c>--damage=</c> preset, parsed for <see cref="SessionSpec.Parse"/>, whose chain
    /// keeps the flag because it also votes for the damage lab. Each malformed pair is noted.</summary>
    internal void TakeDamagePreset(string value, List<SessionSpec.Note> notes)
    {
        var rejected = new List<string>();
        DamagePreset = ParseDamagePreset(value, rejected);
        foreach (var bad in rejected)
        {
            notes.Add(new SessionSpec.Note("", $"--damage: cannot parse '{bad}' (want part:fraction)"));
        }
    }

    /// <summary>Flies the synthetic stand-in when <paramref name="syntheticData"/> is set and no
    /// <c>--plane=</c> list named another.</summary>
    internal void ResolveSyntheticPlane(bool syntheticData)
    {
        if (syntheticData && PlaneNames.Count == 0)
        {
            PlaneName = SyntheticPlaneName;
        }
    }

    /// <summary>Drops each staging request with nothing to apply to, with a note.
    /// <paramref name="flown"/> says the arbitrated mode flies an aircraft.</summary>
    internal void ResolveStaging(List<SessionSpec.Note> notes, bool flown)
    {
        // A preset with nothing to apply to would otherwise be a silent no-op. A run that shows
        // no damage would then read as the staging being broken rather than as the flag being unused.
        if (AiHullDamage != null && AiPlanes == null)
        {
            notes.Add(new SessionSpec.Note("ui", "--ai-damage needs --ai=<plane> to spend on; no AI aircraft were asked for"));
            AiHullDamage = null;
        }
        // Same rule for the canopy: the cue and its defs belong to a flown aeroplane's own rig. A
        // parked viewer plane has no crash rig to run them through.
        if (CanopyHoles != null && !flown)
        {
            notes.Add(new SessionSpec.Note("ui", "--canopy-holes needs a flown aircraft (--fly/--stunt); ignoring it"));
            CanopyHoles = null;
        }
    }

    /// <summary>Settles the pane count. <paramref name="fly"/> says the arbitrated mode is
    /// flight.</summary>
    internal void ResolvePlayers(List<SessionSpec.Note> notes, bool fly)
    {
        // A --plane= list of several aircraft states the player count on its own; an explicit
        // --players= still wins.
        if (!PlayersExplicit && PlaneNames.Count > 1)
        {
            Players = PlaneNames.Count;
        }
        Players = Mathf.Clamp(Players, 1, Display.SplitScreen.MaxPlayers);
        if (Players > 1 && !fly)
        {
            notes.Add(new SessionSpec.Note("", $"--players={Players} needs flight (nothing to fly in --viewer); using 1"));
            Players = 1;
        }
    }

    private static float Flt(string s) => float.Parse(s, CultureInfo.InvariantCulture);

    private static string[] DecalSlots(string spec)
    {
        var parts = spec.Split(',', StringSplitOptions.TrimEntries);
        return Enumerable.Range(0, 3).Select(i => parts[Math.Min(i, parts.Length - 1)]).ToArray();
    }
}
