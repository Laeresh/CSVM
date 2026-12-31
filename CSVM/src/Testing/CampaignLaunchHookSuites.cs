using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using CSVM.Extraction;
using CSVM.Flight.Airframe;
using CSVM.Flight.Camera;
using CSVM.Flight.Rigs;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using CSVM.Mech3.Scene;
using CSVM.Session.Campaign;
using CSVM.Session.Objectives;
using CSVM.Session.Roster;
using CSVM.Spec;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>CM19's launch hook, the one mechanism in the shipped data that puts an aircraft into
/// the air off a definition rather than off a generator or a <c>WAKEUP_ENEMIES</c> list. C4/M04's
/// twelve Black Hat blocks ship deactivated and no objective names one: the objectives wake
/// <c>launch_warhawk</c>, the definition flies the hook and raises one <c>CALLBACK</c>, and that
/// code is what reactivates the next member of the family. Drives the mission's own objectives
/// over its BUILT world, and separately the staged display aeroplanes the hooks carry.
/// ⚠ <c>campaign-squad-wakeup</c> covers the <c>WAKEUP_ENEMIES</c> arm of roster dormancy; a launch
/// hook names no aircraft at all and neither suite stands in for the other.</summary>
internal static class CampaignLaunchHookSuites
{
    private const string Chapter = "C4";
    private const string Mission = "M04";

    // The first two objectives that wake the Warhawk hook, and the one that wakes the Brigand's.
    private const int FirstWarhawkObjective = 67;
    private const int SecondWarhawkObjective = 69;
    private const int BrigandObjective = 93;

    private const string WarhawkAnim = "launch_warhawk";
    private const string BrigandAnim = "launch_brigand";
    private const string WarhawkFamily = "bhatwarhawk";
    private const string BrigandFamily = "bhatbrigand";
    private const int WarhawkCallback = 801;
    private const int BrigandCallback = 802;
    private const int WarhawkCount = 6;

    // The display aeroplanes the place definitions park on the hooks, and the hook each belongs to.
    // Three nodes in C4's gamez are called `bmhookpoint`, so a prop on the wrong hook would read as
    // a pass on a bare name match.
    private const string LaunchHook = "warlaunchhook";
    private const string PlayerHook = "warhawk_bmhook";
    private const string HookPoint = "bmhookpoint";
    private const string LaunchProp = "anim2_warhawk";
    private const string PlayerProp = "anim_warhawk";

    // The Black Hats' own decal and the national insignia, by catalogue index (docs/org/paint.md).
    private const int BlackHatDecal = 2;
    private const int InsigniaDecal = 21;

    // The hook's own sequence runs a motion script before its callback, so the launch is not
    // instantaneous; this is the ceiling the step loop below gives it, not a measured latency.
    private const float LaunchLimitS = 10f;
    private const float StepDt = 1f / 60f;

    // How far into the hook's 0.75 s fade-in the display aeroplane is looked at, and when it is long over.
    private const float FadeLookS = 0.3f;
    private const float FadeOverS = 1f;

    // Per gap: two hops of at most a few frames each (one completion per tick, round-robin).
    private const float CadenceToleranceS = 0.15f;
    private const float CadenceLimitS = 115f;

    // launch_warhawk's ride from its start to CALLBACK 801, measured by this suite's own run.
    private const float HookRideS = 4.97f;

    // The script wakes OBJECTIVE38 at 120.1 s and OBJECTIVE26 at 240.0 s. The stop limit covers
    // one whole crane cycle and the next one's exit check.
    private const float LoadingS = 55f;
    private const float StopLimitS = 60f;

    // The launch objectives in script order, each with its delay from the one before. The delays
    // are objectives.zrd's nap sums, 4.5/4.8 + 7.5 per hop. The Warhawk chain's first gap is the
    // gyro chain's 4.8 + 8.0 into OBJECTIVE106, the gate OBJECTIVE65 ticks behind.
    private static readonly (int Objective, string Family, float? Gap)[] Cadence =
    {
        (85, "bhatgyro", null), (87, "bhatgyro", 12.0f), (89, "bhatgyro", 12.3f),
        (107, WarhawkFamily, 12.8f), (67, WarhawkFamily, 12.3f), (69, WarhawkFamily, 12.3f),
        (71, WarhawkFamily, 12.3f), (73, WarhawkFamily, 12.3f), (74, WarhawkFamily, 4.8f),
        (75, WarhawkFamily, 7.5f),
    };

    // Every aeroplane staged on a hook: three on the launch hook and the Black Swan's one.
    private static readonly string[] StagedAeroplanes = { LaunchProp, PlayerProp, "anim2_brigand", "anim2_autogyro" };

    // What the original paints on the hook's two display aeroplanes (docs/org/paint.md). The count is
    // how many of an aeroplane's textures change: the skins the pattern ships and three decals.
    private static readonly Color[] BlackHatColors =
        { Color.Color8(177, 130, 66), Color.Color8(119, 74, 43), Color.Color8(66, 39, 15) };
    private static readonly (string Prop, string Anim, string Def, int Painted)[] PaintedProps =
        { ("anim2_brigand", BrigandAnim, BrigandFamily, 12), ("anim2_autogyro", "launch_autogyro", "bhatgyro", 7) };

    // BL-730: the WAKE_ANIM fired and one definition started, and nothing tied that definition to
    // the dormant roster, so CM19's Black Hats never left the hook.
    [Suite("campaign-launch-hook",
        "CM19's Black Hat launch hook over C4/M04's own BUILT world: the six bhatwarhawk blocks "
        + "ship deactivated and no objective names one in WAKEUP_ENEMIES, OBJECTIVE67 wakes "
        + "launch_warhawk, that definition raises CALLBACK 801, waking the objective through the "
        + "real graph puts bhatwarhawk_1 into the air and leaves the other five on the hook, the "
        + "next wake launches bhatwarhawk_2, and the Brigand hook's own code launches off its own "
        + "family rather than the Warhawks'")]
    internal static void CampaignLaunchHook(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ZrdrSet missionZrdr = ctx.MissionZrdr(Chapter, Mission);
        ZrdrSet chapterZrdr = ctx.ChapterZrdr(Chapter);
        TextureSet texturesPath = ctx.ChapterTextures(Chapter);
        ctx.RequireData(missionZrdr, $"{Chapter}/{Mission} zrdr");
        ctx.RequireData(chapterZrdr, $"{Chapter} zrdr");
        ctx.RequireData(texturesPath, $"{Chapter} textures");

        var mission = MissionOf(CampaignSequence.Load(ctx.Zrdr))
            ?? throw new SuiteSkippedException($"{Chapter}/{Mission} is not in cm_sequence");
        var script = ObjectiveScript.Load(missionZrdr);
        var blocks = AiSkills.LoadRoster(missionZrdr);
        var report = new StringBuilder();
        CheckAuthored(ctx, script, blocks, report);

        var director = CampaignDirector.Create(script, mission,
            CampaignProfileDef.NewProfile("Zachary"), null);
        ctx.WithWorld(Chapter, collision: false, Mission, world =>
            Drive(ctx, world, director, blocks, missionZrdr, chapterZrdr, texturesPath,
                (graph, rigs) => HookLaunches(ctx, world, director, graph, rigs, report)));

        ctx.WriteArtifact($"test-campaign-launch-hook-{Chapter}-{Mission}.txt", report.ToString());
        ctx.Note($"{Chapter}/{Mission}: a Black Hat leaves the hook on its launch definition's own CALLBACK");
    }

    [Suite("campaign-launch-cadence",
        "CM19's Black Hat launch cadence over C4/M04's own BUILT world, waking OBJECTIVE85 (the "
        + "autogyro chain, as OBJECTIVE3 does) and OBJECTIVE65 (the Warhawk chain, as OBJECTIVE6 "
        + "does) together: the three autogyros launch 12.0 and 12.3 s apart, the Warhawk chain "
        + "holds behind OBJECTIVE106 until the gyro chain's last nap runs out, then the Warhawks "
        + "follow at 12.3 s and finally 4.8 and 7.5 s, and the seven wakes put all six in the air, "
        + "the fifth one hook ride after OBJECTIVE73 since OBJECTIVE74's wake onto the running hook is refused; "
        + "then the Pandora's crane, woken by OBJECTIVE38, cycles every 45 s, is still loading 55 s on, and stops on "
        + "OBJECTIVE26's pzep_stop_loading")]
    internal static void CampaignLaunchCadence(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ZrdrSet missionZrdr = ctx.MissionZrdr(Chapter, Mission);
        ZrdrSet chapterZrdr = ctx.ChapterZrdr(Chapter);
        TextureSet texturesPath = ctx.ChapterTextures(Chapter);
        ctx.RequireData(missionZrdr, $"{Chapter}/{Mission} zrdr");
        ctx.RequireData(chapterZrdr, $"{Chapter} zrdr");
        ctx.RequireData(texturesPath, $"{Chapter} textures");

        var mission = MissionOf(CampaignSequence.Load(ctx.Zrdr))
            ?? throw new SuiteSkippedException($"{Chapter}/{Mission} is not in cm_sequence");
        var script = ObjectiveScript.Load(missionZrdr);
        var blocks = AiSkills.LoadRoster(missionZrdr);
        var report = new StringBuilder();
        var director = CampaignDirector.Create(script, mission,
            CampaignProfileDef.NewProfile("Zachary"), null);
        ctx.WithWorld(Chapter, collision: false, Mission, world =>
            Drive(ctx, world, director, blocks, missionZrdr, chapterZrdr, texturesPath,
                (graph, rigs) => Cadenced(ctx, world, director, graph, rigs, report)));

        ctx.WriteArtifact($"test-campaign-launch-cadence-{Chapter}-{Mission}.txt", report.ToString());
    }

    [Suite("campaign-launch-hook-prop",
        "CM19's staged launch-hook aeroplanes over C4/M04's own BUILT world: anim2_warhawk and "
        + "anim_warhawk ship unplaced and switched off, the mission's NEW_GAME_START place "
        + "definitions park each on its OWN hook's bmhookpoint (three nodes carry that name), the "
        + "launch hook and its Black Hat ride hidden until launch_warhawk switches both on, and the "
        + "Black Swan's own hook keeps its aeroplane visible from the first frame. All four staged "
        + "aeroplanes take the light a flown one takes, which the hook itself does not, and the hook's "
        + "fade-in reaches every skin")]
    internal static void CampaignLaunchHookProp(TestContext ctx)
    {
        ZrdrSet missionZrdr = ctx.MissionZrdr(Chapter, Mission);
        ctx.RequireData(missionZrdr, $"{Chapter}/{Mission} zrdr");
        ctx.WithWorld(Chapter, collision: false, Mission, world => DriveProps(ctx, world));
    }

    [Suite("campaign-launch-hook-paint",
        "CM19's staged Brigand and autogyro over C4/M04's own BUILT world, once each launch definition "
        + "shows its aeroplane: every skin the Black Hat pattern ships and all three decals are the ones a "
        + "painter makes from the colours and decals the original's mission setup writes, the militia defs "
        + "of the launched aircraft author the same scheme, and both Warhawks keep the chapter's textures")]
    internal static void CampaignLaunchHookPaint(TestContext ctx)
    {
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ZrdrSet missionZrdr = ctx.MissionZrdr(Chapter, Mission);
        ctx.RequireData(missionZrdr, $"{Chapter}/{Mission} zrdr");
        var patterns = PatternLibrary.Load(RofFiles.For(ctx.DataRoot));
        if (patterns.IsEmpty)
        {
            throw new SuiteSkippedException("no paint patterns under this data root");
        }
        ctx.WithWorld(Chapter, collision: false, Mission, world => DrivePaint(ctx, world, patterns));
    }

    private static void Cadenced(TestContext ctx, TestWorld world, CampaignDirector director,
        ObjectiveGraph graph, IReadOnlyDictionary<string, FlightController> rigs, StringBuilder report)
    {
        var woke = new Dictionary<int, float>();
        float now = 0f;
        graph.Transitioned += t =>
        {
            if (t.Kind == ObjectiveTransitionKind.Woke && !woke.ContainsKey(t.Number))
            {
                woke[t.Number] = now;
            }
        };
        var inPlay = new Dictionary<string, float>();
        var hookRuns = new List<(float From, float To)>();
        float hookFrom = -1f;
        void Step()
        {
            director.Step(StepDt);
            world.Runtime.Advance(StepDt);
            now += StepDt;
            foreach (var (name, rig) in rigs)
            {
                if (rig.InPlay && !inPlay.ContainsKey(name))
                {
                    inPlay[name] = now;
                }
            }
            bool running = world.Runtime.AnimStateOf(WarhawkAnim) == 2;
            if (running && hookFrom < 0f)
            {
                hookFrom = now;
            }
            else if (!running && hookFrom >= 0f)
            {
                hookRuns.Add((hookFrom, now));
                hookFrom = -1f;
            }
        }

        graph.Wake(85);
        graph.Wake(65);
        while (now < CadenceLimitS && !woke.ContainsKey(75))
        {
            Step();
        }

        // The last wake's own launch runs a few seconds of hook motion before its callback.
        for (float end = now + LaunchLimitS; now < end;)
        {
            Step();
        }

        foreach (var (from, to) in hookRuns)
        {
            report.AppendLine($"{WarhawkAnim} running {from:0.000} s to {to:0.000} s ({to - from:0.000} s)");
        }

        float? previous = null;
        foreach (var (objective, family, gap) in Cadence)
        {
            bool seen = woke.TryGetValue(objective, out float at);
            report.AppendLine(seen
                ? $"OBJECTIVE{objective} ({family}) woke at {at:0.000} s{(previous is { } p ? $", {at - p:0.000} s after the last launch" : "")}"
                : $"OBJECTIVE{objective} ({family}) never woke");
            ctx.Check(seen, $"OBJECTIVE{objective} wakes inside {CadenceLimitS:0} s");
            if (seen && previous is { } prev && gap is { } want)
            {
                ctx.Check(Math.Abs(at - prev - want) <= CadenceToleranceS,
                    $"OBJECTIVE{objective} wakes {at - prev:0.000} s after the launch before it; the script's naps sum to {want:0.0} s");
            }
            previous = seen ? at : previous;
        }

        foreach (var (name, at) in inPlay)
        {
            report.AppendLine($"{name} in play at {at:0.000} s");
        }

        int gyros = 0, warhawks = 0;
        foreach (var name in inPlay.Keys)
        {
            gyros += name.StartsWith("bhatgyro_", StringComparison.Ordinal) ? 1 : 0;
            warhawks += name.StartsWith(WarhawkFamily + "_", StringComparison.Ordinal) ? 1 : 0;
        }
        ctx.Same(3, gyros, $"each of the three autogyro wakes puts one bhatgyro in the air");
        ctx.Same(WarhawkCount, warhawks,
            $"the seven Warhawk wakes put all {WarhawkCount} bhatwarhawk blocks in the air");
        // OBJECTIVE74 wakes the hook 4.8 s into OBJECTIVE73's ride and the start gate refuses it.
        // The fifth Warhawk leaves on the first ride's callback, not on a restarted ride's.
        string fifth = WarhawkFamily + "_5";
        bool launched = inPlay.TryGetValue(fifth, out float fifthAt);
        float afterWake = launched && woke.TryGetValue(73, out float wake73) ? fifthAt - wake73 : -1f;
        ctx.Check(Math.Abs(afterWake - HookRideS) <= CadenceToleranceS,
            $"'{fifth}' is in play {afterWake:0.000} s after OBJECTIVE73, one hook ride ({HookRideS:0.00} s), the second wake refused");
        ctx.Note($"{Chapter}/{Mission}: launches follow the script's nap sums, gyros then Warhawks in series");
        Loading(ctx, world, director, graph, report);
    }

    // The Pandora's torpedo loading: OBJECTIVE38 wakes zepgetcargo, whose crane loops one cycle
    // after another until OBJECTIVE26's pzep_stop_loading clears pzep_cargo_stop. The next
    // cycle's done_getting_cargo then passes its prerequisite and stops the loop.
    private static void Loading(TestContext ctx, TestWorld world, CampaignDirector director,
        ObjectiveGraph graph, StringBuilder report)
    {
        var runtime = world.Runtime;
        var cycles = new List<float>();
        bool wasRunning = false;
        float now = 0f;
        void Step()
        {
            director.Step(StepDt);
            runtime.Advance(StepDt);
            now += StepDt;
            bool running = runtime.AnimStateOf("pzep_crane") == 2;
            if (running && !wasRunning)
            {
                cycles.Add(now);
            }
            wasRunning = running;
        }

        graph.Wake(38);
        while (now < LoadingS)
        {
            Step();
        }
        ctx.Check(cycles.Count == 2 && runtime.AnimStateOf("activate_pzep_crane") == 2,
            $"the crane is on its second cycle and still loading {LoadingS:0} s after zepgetcargo, with every engine intact ({cycles.Count} cycle starts)");
        int before = cycles.Count;
        graph.Wake(26);
        float stopAt = now;
        while (now < stopAt + StopLimitS && runtime.AnimStateOf("activate_pzep_crane") == 2)
        {
            Step();
        }

        report.AppendLine($"loading: {cycles.Count} crane cycle(s), starts at [{string.Join(", ", cycles.ConvertAll(c => $"{c:0.0}"))}] s after zepgetcargo");
        report.AppendLine($"loading: pzep_stop_loading at {stopAt:0.0} s, activate_pzep_crane ends at {now:0.0} s, after {cycles.Count - before} more cycle start(s)");
        ctx.Check(runtime.AnimStateOf("activate_pzep_crane") != 2,
            $"pzep_stop_loading ends the loading inside {StopLimitS:0} s: {now - stopAt:0.0} s, the cycle in hand and the next one's done_getting_cargo");
    }

    // The authored shape this suite consumes, read off the shipped files rather than restated: the
    // family ships deactivated, the objectives carry the WAKE_ANIM, and nothing names an aircraft.
    private static void CheckAuthored(TestContext ctx, ObjectiveScript script,
        IReadOnlyList<(string Name, List<object?> Fields)> blocks, StringBuilder report)
    {
        int deactivated = 0;
        for (int n = 1; n <= WarhawkCount; n++)
        {
            deactivated += Fields(blocks, $"{WarhawkFamily}_{n}") is { } f
                && AiSkills.RosterDeactivated(f) ? 1 : 0;
        }
        ctx.Same(WarhawkCount, deactivated,
            $"all {WarhawkCount} '{WarhawkFamily}_n' blocks ship deactivated");

        int named = 0, wakes = 0;
        foreach (var def in script.Objectives)
        {
            foreach (var name in def.WakeupEnemies)
            {
                named += name.StartsWith(WarhawkFamily, StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            }
            wakes += def.WakeAnim is { Anim: WarhawkAnim } ? 1 : 0;
        }
        ctx.Same(0, named,
            $"no objective names a '{WarhawkFamily}' block in WAKEUP_ENEMIES, so the hook is the only way one flies");
        ctx.Check(wakes > 1, $"{wakes} objectives wake '{WarhawkAnim}', one per Black Hat the mission sends up");

        ctx.Check(ObjectiveNumbered(script, FirstWarhawkObjective) is
        { BeginDormant: true, WakeAnim: { Anim: WarhawkAnim } },
            $"OBJECTIVE{FirstWarhawkObjective} is dormant and its WAKE_ANIM is '{WarhawkAnim}'");
        ctx.Check(ObjectiveNumbered(script, SecondWarhawkObjective)?.WakeAnim is { Anim: WarhawkAnim },
            $"OBJECTIVE{SecondWarhawkObjective} wakes the same hook again");
        ctx.Check(ObjectiveNumbered(script, BrigandObjective)?.WakeAnim is { Anim: BrigandAnim },
            $"OBJECTIVE{BrigandObjective} wakes '{BrigandAnim}', the second family's own hook");
        report.AppendLine($"authored: {wakes} '{WarhawkAnim}' wakes, {deactivated} deactivated Warhawk blocks, {named} named in WAKEUP_ENEMIES");
    }

    private static void DriveProps(TestContext ctx, TestWorld world)
    {
        var runtime = world.Runtime;
        var launchHook = Only(runtime, LaunchHook);
        var playerHook = Only(runtime, PlayerHook);
        ctx.Check(launchHook != null && playerHook != null,
            $"C4/M04 builds both hooks, '{LaunchHook}' and '{PlayerHook}'");
        if (launchHook == null || playerHook == null)
        {
            return;
        }

        ctx.Same(3, runtime.FindNodes(HookPoint).Count,
            $"three nodes are called '{HookPoint}', so a prop's parent has to be the right one");

        var launchPoint = Only(runtime, HookPoint, launchHook);
        var playerPoint = Only(runtime, HookPoint, playerHook);
        var launchProp = Only(runtime, LaunchProp);
        var playerProp = Only(runtime, PlayerProp);
        ctx.Check(launchProp != null, $"the launch hook's display aeroplane '{LaunchProp}' is built");
        ctx.Check(playerProp != null, $"the Black Swan hook's display aeroplane '{PlayerProp}' is built");
        if (launchProp == null || playerProp == null || launchPoint == null || playerPoint == null)
        {
            return;
        }

        ctx.Check(launchPoint.IsAncestorOf(launchProp),
            $"'{LaunchProp}' hangs under the LAUNCH hook's own '{HookPoint}'");
        ctx.Check(playerPoint.IsAncestorOf(playerProp),
            $"'{PlayerProp}' hangs under the Black Swan hook's own '{HookPoint}'");

        ctx.Check(!Shown(launchProp), $"'{LaunchProp}' rides switched off before a launch");
        ctx.Check(!Shown(launchHook), $"…and so does the launch hook itself");
        ctx.Check(Shown(playerProp),
            $"'{PlayerProp}' is visible on the Black Swan's hook from the first frame");

        // The definition's own timeline is what reveals the pair, so drive it rather than assert on
        // the events: a revealed prop is the whole of what the empty hook was missing.
        runtime.Play(WarhawkAnim);
        bool propShown = false, hookShown = false;
        float shownAt = -1f;
        for (float t = 0f; t < LaunchLimitS && !propShown; t += StepDt)
        {
            runtime.Advance(StepDt);
            propShown = Shown(launchProp);
            hookShown |= Shown(launchHook);
            shownAt = propShown ? t : shownAt;
        }

        ctx.Check(propShown, $"'{WarhawkAnim}' puts '{LaunchProp}' on the hook, {shownAt:0.00} s in");
        ctx.Check(hookShown, $"…and switches the hook itself on for the ride");
        CheckFade(ctx, runtime, launchProp);
        CheckLighting(ctx, world, launchHook);
        CheckModeSwitch(ctx, world, launchProp);
        var seat = launchProp.GlobalTransform.Origin;
        ctx.Note($"{Chapter}/{Mission}: the launch hook carries a staged aeroplane rather than flying empty, seated at ({seat.X:0}, {seat.Y:0}, {seat.Z:0})");
    }

    // The fade writes through translucent copies of the skins, so it has to find a way into the aircraft's shader.
    private static void CheckFade(TestContext ctx, AnimRuntime runtime, Node3D prop)
    {
        for (float t = 0f; t < FadeLookS; t += StepDt)
        {
            runtime.Advance(StepDt);
        }
        var skins = Skins(prop);
        int faded = skins.Count(s => s.Instance.GetActiveMaterial(s.Surface) is ShaderMaterial { Shader: { } shader }
            && ShaderTwins.ReadsOpacity(shader)
            && s.Instance.GetInstanceShaderParameter(SceneBuilder.OpacityParam).AsSingle() is > 0f and < 1f);
        ctx.Check(skins.Count > 0 && faded == skins.Count, $"{faded} of {skins.Count} skins of '{LaunchProp}' are translucent in the hook's fade-in");
        for (float t = 0f; t < FadeOverS; t += StepDt)
        {
            runtime.Advance(StepDt);
        }
        int copies = skins.Count(s => s.Instance.GetSurfaceOverrideMaterial(s.Surface) != null);
        ctx.Same(0, copies, $"skins still drawn through a translucent copy once the hook has faded in");
    }

    // The aircraft arm is part of a surface's shader key, and one key makes the shader of both graphics modes
    // (SceneBuilder). So the per-vertex sun in the Original text stands for the Enhanced arm too.
    private static void CheckLighting(TestContext ctx, TestWorld world, Node3D hook)
    {
        static bool AircraftLit((MeshInstance3D Instance, int Surface, ShaderMaterial Skin) s) =>
            s.Skin.Shader.Code.Contains("v_sun_lit", StringComparison.Ordinal)
            && Mathf.IsEqualApprox(s.Skin.GetShaderParameter("shadow_lookup_offset").AsSingle(), PlaneBuilder.AirframeShadowLookupOffset);

        var flown = new PlaneBuilder(ctx.Planes, world.Textures).Build("player_brigand");
        var flownSkins = Skins(flown);
        ctx.Check(flownSkins.Count > 0 && flownSkins.All(AircraftLit), $"all {flownSkins.Count} skins of the flown Brigand take the aircraft's light");
        flown.Free();

        var scenery = Skins(hook);
        foreach (string name in StagedAeroplanes)
        {
            var skins = Only(world.Runtime, name) is { } prop ? Skins(prop) : new();
            int lit = skins.Count(AircraftLit);
            ctx.Check(skins.Count > 0 && lit == skins.Count, $"{lit} of the {skins.Count} skins of '{name}' take it too");
            // A node's own depth bias past one priority level would draw a torn panel over the insignia.
            float bias = skins.Count == 0 ? 0f : skins.Max(s => s.Instance.GetInstanceShaderParameter("node_bias").AsSingle());
            ctx.Check(bias < SceneBuilder.DepthBiasPerLevel, $"no node of '{name}' is drawn a whole authored priority level nearer: {bias:0.0000000}");
            scenery.RemoveAll(skins.Contains);
        }
        ctx.Check(scenery.Count > 0 && !scenery.Any(AircraftLit),
            $"ABLE-TO-FAIL CONTROL: none of the {scenery.Count} surfaces of the hook itself does, being scenery");
    }

    // A live switch gives a soft-edged skin, the propeller blur, its edge-filled copy under Enhanced.
    private static void CheckModeSwitch(TestContext ctx, TestWorld world, Node3D prop)
    {
        bool was = GraphicsMode.Enhanced;
        Dictionary<string, Texture2D> Follow(bool enhanced)
        {
            GraphicsMode.Set(enhanced);
            world.Session.Builder.Scene.FollowGraphicsMode();
            return Worn(prop);
        }

        try
        {
            var original = Follow(false);
            var enhanced = Follow(true);
            var moved = original.Keys.Where(k => !ReferenceEquals(original[k], enhanced[k])).ToList();
            ctx.Check(moved.Count > 0, $"a live switch to Enhanced reaches the staged aeroplane's soft-edged skins: [{string.Join(", ", moved)}]");
        }
        finally
        {
            Follow(was);
        }
    }

    // Every textured, depth-biased surface under this node. The scene builder names each material by its texture.
    private static List<(MeshInstance3D Instance, int Surface, ShaderMaterial Skin)> Skins(Node3D root)
    {
        var skins = new List<(MeshInstance3D Instance, int Surface, ShaderMaterial Skin)>();
        foreach (var child in root.FindChildren("*", nameof(MeshInstance3D), recursive: true, owned: false))
        {
            var instance = (MeshInstance3D)child;
            for (int i = 0; i < (instance.Mesh?.GetSurfaceCount() ?? 0); i++)
            {
                if (instance.Mesh!.SurfaceGetMaterial(i) is ShaderMaterial { ResourceName.Length: > 0 } skin)
                {
                    skins.Add((instance, i, skin));
                }
            }
        }
        return skins;
    }

    private static void DrivePaint(TestContext ctx, TestWorld world, PatternLibrary patterns)
    {
        var runtime = world.Runtime;
        foreach (var (name, anim, def, painted) in PaintedProps)
        {
            var decoded = new PaintScheme
            {
                Pattern = "blackhat",
                Color1 = BlackHatColors[0],
                Color2 = BlackHatColors[1],
                Color3 = BlackHatColors[2],
                NoseDecal = InsigniaDecal,
                TailDecal = BlackHatDecal,
                WingDecal = BlackHatDecal,
            };
            string? authored = PaintScheme.ForDef(ctx.Zrdr, def)?.ToString();
            ctx.Check(authored == decoded.ToString(),
                $"'{def}', the aircraft '{anim}' launches, authors the scheme the setup paints, {decoded}: {authored}");

            var prop = Only(runtime, name);
            string? prefix = world.Gamez.FindByName(name) is { } node ? PlanePainter.PrefixFor(world.Gamez, node) : null;
            ctx.Check(prop != null && prefix != null, $"'{name}' is built and its skins share the prefix '{prefix}'");
            if (prop == null || prefix == null)
            {
                continue;
            }

            // The launch fades the hook in, which redraws the aeroplane through copies of its materials.
            runtime.Play(anim);
            for (float t = 0f; t < LaunchLimitS && !Shown(prop); t += StepDt)
            {
                runtime.Advance(StepDt);
            }
            ctx.Check(Shown(prop), $"'{anim}' shows '{name}'");

            var painter = new PlanePainter(world.Textures, patterns, decoded, prefix);
            var right = new List<string>();
            var wrong = new List<string>();
            foreach (var (texture, worn) in Worn(prop))
            {
                var original = world.Textures.Find(texture);
                var expected = painter.Substitute(texture, original);
                if (!ReferenceEquals(expected, original))
                {
                    bool paint = SamePixels(worn, expected) && !SamePixels(worn, original);
                    (paint ? right : wrong).Add(texture);
                }
                else if (!ReferenceEquals(worn, original))
                {
                    wrong.Add(texture);
                }
            }
            ctx.Check(wrong.Count == 0, $"no texture of '{name}' differs from the Black Hat paint: [{string.Join(", ", wrong)}]");
            ctx.Same(painted, right.Count, $"textures '{name}' wears in Black Hat paint: {string.Join(", ", right)}");
        }

        foreach (string name in new[] { LaunchProp, PlayerProp })
        {
            var worn = Only(runtime, name) is { } prop ? Worn(prop) : new Dictionary<string, Texture2D>();
            var changed = worn.Where(w => !ReferenceEquals(w.Value, world.Textures.Find(w.Key))).Select(w => w.Key).ToList();
            ctx.Check(worn.Count > 0 && changed.Count == 0,
                $"'{name}' keeps the chapter's own texture on all {worn.Count} of its skins: [{string.Join(", ", changed)}]");
        }
    }

    // The texture every textured surface under this node draws with, by the name of the skin it is.
    private static Dictionary<string, Texture2D> Worn(Node3D prop)
    {
        var worn = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        foreach (var (instance, surface, skin) in Skins(prop))
        {
            if (instance.GetActiveMaterial(surface) is ShaderMaterial drawn
                && drawn.GetShaderParameter("albedo_tex").As<Texture2D>() is { } texture)
            {
                worn[skin.ResourceName] = texture;
            }
        }
        return worn;
    }

    private static bool SamePixels(Texture2D? a, Texture2D? b) =>
        a?.GetImage() is { } left && b?.GetImage() is { } right && left.GetSize() == right.GetSize()
        && left.GetData().AsSpan().SequenceEqual(right.GetData());

    // Visible in the world, not merely switched on: a prop under a hidden hook draws nothing, and
    // the parent's state is half of what the reparent decides.
    private static bool Shown(Node3D node)
    {
        for (Node3D? n = node; n != null; n = n.GetParent() as Node3D)
        {
            if (!n.Visible)
            {
                return false;
            }
        }
        return true;
    }

    private static Node3D? Only(AnimRuntime runtime, string name, Node3D? scope = null) =>
        runtime.FindNodes(name, scope) is { Count: > 0 } hits ? hits[0] : null;

    private static void Drive(TestContext ctx, TestWorld world, CampaignDirector director,
        IReadOnlyList<(string Name, List<object?> Fields)> blocks,
        ZrdrSet missionZrdr, ZrdrSet chapterZrdr, TextureSet texturesPath,
        Action<ObjectiveGraph, IReadOnlyDictionary<string, FlightController>> body)
    {
        var textures = new TextureArchive(texturesPath);
        var planesGamez = ctx.Planes;
        ProjectilePool? pool = null;
        FlightRoster? roster = null;
        FlightController? player = null;
        try
        {
            var live = new ProjectilePool(textures, null, null);
            pool = live;
            ctx.Host.AddChild(live);
            roster = Spawner(ctx, planesGamez, textures, live);

            var pose = PlayerPose(blocks);
            player = HumanRig(ctx, planesGamez, textures, live, pose.Position, pose.Position + pose.Forward);
            var human = player;

            director.BuildRoster(new CampaignDirector.RosterInputs
            {
                ChapterZrdr = chapterZrdr,
                MissionZrdr = missionZrdr,
                Zrdr = ctx.Zrdr,
                MinAiActiveDist = AiSkills.Load(ctx.Zrdr).MinAiActiveDist,
                Player = () => human,
                NetTrailers = new NetTrailerTargets(
                    () => human.WorldPosition,
                    name => world.Runtime.FindNodes(name) is { Count: > 0 } hits ? hits[0] : null),
                FindNodes = name => world.Runtime.FindNodes(name),
                Spawn = (plan, pos, look, pilot) => roster!.SpawnAi(
                    CampaignRosterPlan.SpawnFor(plan, pos, look, pilot)),
                Rng = new Random(1),
            });

            var rigs = director.Roster;
            ctx.Same(0, InPlayCount(rigs, WarhawkFamily, WarhawkCount),
                $"every '{WarhawkFamily}' block spawns inert, on the hook");

            // The definition's own CALLBACK, read off the built mission rather than restated: it is
            // the whole of what ties this hook to the roster.
            ctx.Check(RaisesCallback(world.Runtime, WarhawkAnim, WarhawkCallback),
                $"'{WarhawkAnim}' raises CALLBACK {WarhawkCallback}");
            ctx.Check(RaisesCallback(world.Runtime, BrigandAnim, BrigandCallback),
                $"'{BrigandAnim}' raises CALLBACK {BrigandCallback}");

            director.Attach(new CampaignDirector.WorldInputs
            {
                Runtime = world.Runtime,
                Sounds = world.Runtime.Sounds,
                Projectiles = live,
                ListenerPosition = () => human.WorldPosition,
                PlayerAircraft = () => human,
                Rng = new Random(1),
            });
            director.BindCallbackHost(world.Runtime);

            var graph = director.Graph;
            ctx.Check(graph != null, $"the world phase armed the objective graph");
            if (graph == null)
            {
                return;
            }

            body(graph, rigs);
        }
        finally
        {
            player?.Free();
            var members = new List<FlightController>(
                roster?.AiAircraft ?? Array.Empty<FlightController>());
            roster?.ClearMembership();
            foreach (var r in members)
            {
                r.Free();
            }
            pool?.Free();
            textures.Dispose();
        }
    }

    // One wake at a time through the real graph: each launch takes the next member of its family.
    private static void HookLaunches(TestContext ctx, TestWorld world, CampaignDirector director,
        ObjectiveGraph graph, IReadOnlyDictionary<string, FlightController> rigs, StringBuilder report)
    {
        graph.Wake(FirstWarhawkObjective);
        float first = StepUntilLaunched(director, world, rigs, WarhawkFamily, 1);
        report.AppendLine($"OBJECTIVE{FirstWarhawkObjective}: '{WarhawkFamily}_1' in play {first:0.00} s after the wake");
        ctx.Check(first >= 0f,
            $"OBJECTIVE{FirstWarhawkObjective}'s WAKE_ANIM launches '{WarhawkFamily}_1' through the real graph, {first:0.00} s in");
        ctx.Same(1, InPlayCount(rigs, WarhawkFamily, WarhawkCount),
            $"…and exactly one Black Hat leaves the hook, not the whole family");

        // The script's 12.3 s gap outlasts the ride, and a wake onto the running hook is refused.
        for (float t = 0f; t < LaunchLimitS && world.Runtime.AnimStateOf(WarhawkAnim) == 2; t += StepDt)
        {
            director.Step(StepDt);
            world.Runtime.Advance(StepDt);
        }

        graph.Wake(SecondWarhawkObjective);
        float second = StepUntilLaunched(director, world, rigs, WarhawkFamily, 2);
        report.AppendLine($"OBJECTIVE{SecondWarhawkObjective}: '{WarhawkFamily}_2' in play {second:0.00} s after the wake");
        ctx.Check(second >= 0f,
            $"the next wake takes the next member of the family, '{WarhawkFamily}_2'");
        ctx.Same(2, InPlayCount(rigs, WarhawkFamily, WarhawkCount),
            $"…leaving four Warhawks on the hook");

        graph.Wake(BrigandObjective);
        float brigand = StepUntilLaunched(director, world, rigs, BrigandFamily, 1);
        report.AppendLine($"OBJECTIVE{BrigandObjective}: '{BrigandFamily}_1' in play {brigand:0.00} s after the wake");
        ctx.Check(brigand >= 0f,
            $"the Brigand hook's own code launches '{BrigandFamily}_1'");
        ctx.Same(2, InPlayCount(rigs, WarhawkFamily, WarhawkCount),
            $"…off its own family, with the Warhawk count unmoved");
    }

    // Seconds until that family member is in play, or -1 if it never is. Steps the director and the
    // anim runtime together, since the launch is a definition's own timeline reaching its callback.
    private static float StepUntilLaunched(CampaignDirector director, TestWorld world,
        IReadOnlyDictionary<string, FlightController> rigs, string family, int ordinal)
    {
        if (!rigs.TryGetValue($"{family}_{ordinal}", out var rig))
        {
            return -1f;
        }

        float elapsed = 0f;
        while (elapsed < LaunchLimitS)
        {
            if (rig.InPlay)
            {
                return elapsed;
            }
            director.Step(StepDt);
            world.Runtime.Advance(StepDt);
            elapsed += StepDt;
        }

        return rig.InPlay ? elapsed : -1f;
    }

    private static bool RaisesCallback(AnimRuntime runtime, string animName, int code)
    {
        foreach (var def in runtime.DefsFor(animName))
        {
            foreach (var seq in def.Sequences)
            {
                foreach (var ev in seq.Events)
                {
                    if (ev.Kind == "Callback" && (int)(ev.Data.Num("value") ?? -1f) == code)
                    {
                        return true;
                    }
                }
            }
        }
        return false;
    }

    private static int InPlayCount(IReadOnlyDictionary<string, FlightController> rigs,
        string family, int count)
    {
        int n = 0;
        for (int i = 1; i <= count; i++)
        {
            n += rigs.TryGetValue($"{family}_{i}", out var rig) && rig.InPlay ? 1 : 0;
        }
        return n;
    }

    private static CampaignMission? MissionOf(IReadOnlyList<CampaignMission> sequence)
    {
        foreach (var m in sequence)
        {
            if (m.ChapterFolder.Equals(Chapter, StringComparison.OrdinalIgnoreCase)
                && m.MissionFolder.Equals(Mission, StringComparison.OrdinalIgnoreCase))
            {
                return m;
            }
        }
        return null;
    }

    private static ObjectiveDef? ObjectiveNumbered(ObjectiveScript script, int number) =>
        number >= 1 && number <= script.Objectives.Count ? script.Objectives[number - 1] : null;

    private static List<object?>? Fields(
        IReadOnlyList<(string Name, List<object?> Fields)> blocks, string name)
    {
        foreach (var (block, fields) in blocks)
        {
            if (block.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return fields;
            }
        }
        return null;
    }

    private static (Vector3 Position, Vector3 Forward) PlayerPose(
        IReadOnlyList<(string Name, List<object?> Fields)> blocks)
    {
        if (Fields(blocks, CampaignRosterPlan.PlayerBlock) is { } fields
            && AiSkills.RosterSpawnPose(fields) is { } pose)
        {
            return (pose.Position, new Basis(Vector3.Up, Mathf.DegToRad(pose.YawDeg)) * Vector3.Forward);
        }
        return (new Vector3(0f, 800f, 0f), Vector3.Forward);
    }

    // The human rig this suite flies nothing with: it exists so the leader pass has a player and
    // the roster's authored 'player' role resolves to something.
    private static FlightController HumanRig(TestContext ctx, GameZ planesGamez,
        TextureArchive textures, ProjectilePool live, Vector3 pos, Vector3 lookAt)
    {
        var stats = PlaneStats.Load(ctx.Zrdr, ctx.PlaneName);
        var model = new PlaneBuilder(planesGamez, textures).Build(ctx.PlaneName);
        var rig = new FlightController
        {
            PlaneModel = model,
            Collider = PlaneCollider.Build(model),
            Damage = stats.DestroyableParts.Count > 0 || stats.VehicleHealth is > 0f
                ? PlaneDamage.For(stats) : null,
            PlayerIndex = FlightRoster.ShooterIdBase - 1,
            IsHumanPiloted = true,
            Weapons = { Projectiles = live },
            Seat = { UseKeyboard = false, PadDevices = Array.Empty<int>(), AllowPause = false },
            Team = AimAssist.PlayerTeam,
        };
        rig.AddChild(model);
        rig.Setup(new FlightModel(stats), null, new CamParams(), pos, lookAt);
        rig.Name = "player1";
        ctx.Host.AddChild(rig);
        return rig;
    }

    // The session's own AI spawner with no world effects, the shape the other campaign suites use.
    private static FlightRoster Spawner(TestContext ctx, GameZ planesGamez, TextureArchive textures,
        ProjectilePool live)
    {
        var spec = SessionSpec.Parse(Array.Empty<string>());
        var resources = new AircraftAssemblyResources
        {
            PlanesGamez = planesGamez,
            StatsFor = plane => PlaneStats.Load(ctx.Zrdr, plane),
            AiStatsFor = (plane, aiDef) => PlaneStats.LoadForAi(ctx.Zrdr, plane, aiDef),
            PaintRng = new RandomNumberGenerator(),
            Zrdr = ctx.Zrdr,
            StockLoadouts = StockLoadouts.Load(),
            WeaponDefs = WeaponDefs.Load(ctx.Zrdr, null),
            WeaponMessages = ctx.Data.Messages,
            Textures = textures,
            Shakes = ShakeDefs.Load(ctx.Zrdr),
        };
        return new FlightRoster(FlightRosterPolicy.From(spec),
            new LiveryResolver(spec.Aircraft, ctx.DataRoot),
            null!, ctx.Host, resources,
            new FlightWorldBindings { Projectiles = live, Gamez = planesGamez },
            new HumanRosterBindings());
    }
}
