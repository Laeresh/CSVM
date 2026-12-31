using System;
using System.Collections.Generic;
using System.Text;
using CSVM.Extraction;
using CSVM.Flight.Ai;
using CSVM.Flight.Rigs;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Files;
using CSVM.Session.Campaign;
using CSVM.Session.Objectives;
using CSVM.Session.Roster;
using Godot;

namespace CSVM.Testing;

/// <summary>CM24's STI Hellhound reinforcements, run through the session's own roster and objective
/// graph over C5/M04's built world. The script sends two waves of four. The player's approach to the
/// Dante (OBJECTIVE3) wakes OBJECTIVE17 and the first four. Its <c>DEDG [2, 1]</c> wakes
/// OBJECTIVE36 and the second four once group 2 is down to one. Nothing
/// calls either wave off, and no other path adds a Hellhound to the fight.</summary>
internal static class CampaignReinforcementSuites
{
    private const string Chapter = "C5";
    private const string Mission = "M04";

    private const int ApproachObjective = 3;
    private const int FirstWaveObjective = 17;
    private const int SecondWaveObjective = 36;
    private const int HellhoundGroup = 2;
    private const int GateMax = 1;

    private const float StepDt = 1f / 60f;
    private const float SettleS = 1f;

    // How long the downed eight are stepped to prove nothing brings one back: several times
    // AircraftLifecycle.AutoRespawnDelay, the shortest respawn timer the session arms.
    private const float RespawnWatchS = 10f;

    // The targeting log: the human and a player-side wingman, both inside the shipped 2,000 m
    // attack cylinder. The wingman is the nearer, so distance argues against the human.
    private const string NearBlock = "wingman_1";
    private const float NearRingM = 400f;
    private const float PlayerRingM = 1200f;
    private const float SpreadM = 60f;

    private static readonly string[] FirstWave =
        { "stihellhound_5_1", "stihellhound_5_2", "stihellhound_5_3", "stihellhound_5_4" };

    private static readonly string[] SecondWave =
        { "stihellhound_5_5", "stihellhound_5_6", "stihellhound_5_7", "stihellhound_5_8" };

    [Suite("campaign-cm24-hellhound-waves",
        "CM24's STI Hellhounds over C5/M04's own BUILT world: group 2 is exactly the eight "
        + "deactivated stihellhound_5_N blocks, the player's approach to the Dante wakes "
        + "OBJECTIVE17 and its four, the first two kills leave the second wave parked, the third "
        + "kill (the health-exhausted death, before any ground impact) completes DEDG [2, 1] and "
        + "puts the second four in play within two objective ticks through OBJECTIVE36, the woken stihellhound_5_7 is the group-2 block and not "
        + "Miles' template, eight downed Hellhounds stay down, and each woken Hellhound's pick is "
        + "logged against its authored rating_biases")]
    internal static void CampaignCm24HellhoundWaves(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ZrdrSet missionZrdr = ctx.MissionZrdr(Chapter, Mission);
        ZrdrSet chapterZrdr = ctx.ChapterZrdr(Chapter);
        TextureSet texturesPath = ctx.ChapterTextures(Chapter);
        ctx.RequireData(missionZrdr, $"{Chapter}/{Mission} zrdr");
        ctx.RequireData(chapterZrdr, $"{Chapter} zrdr");
        ctx.RequireData(texturesPath, $"{Chapter} textures");

        CampaignMission? found = null;
        foreach (var m in CampaignSequence.Load(ctx.Zrdr))
        {
            if (m.ChapterFolder.Equals(Chapter, StringComparison.OrdinalIgnoreCase)
                && m.MissionFolder.Equals(Mission, StringComparison.OrdinalIgnoreCase))
            {
                found = m;
            }
        }
        if (found is not { } mission)
        {
            throw new SuiteSkippedException($"{Chapter}/{Mission} is not in cm_sequence");
        }

        var script = ObjectiveScript.Load(missionZrdr);
        var blocks = AiSkills.LoadRoster(missionZrdr);
        var report = new StringBuilder();
        CheckAuthored(ctx, script, blocks, report);

        var skills = AiSkills.Load(ctx.Zrdr);
        var director = CampaignDirector.Create(script, mission,
            CampaignProfileDef.NewProfile("Zachary"), null);
        ctx.WithWorld(Chapter, collision: false, Mission, world =>
            Drive(ctx, world, director, blocks, skills, missionZrdr, chapterZrdr, texturesPath, report));

        ctx.WriteArtifact($"test-campaign-cm24-hellhound-waves-{Chapter}-{Mission}.txt", report.ToString());
        ctx.Note($"{Chapter}/{Mission}: two waves of four, the second on DEDG [{HellhoundGroup}, {GateMax}]");
    }

    // The authored shape, read off the shipped files. Group 2's enabled members are the eight, all
    // parked, and the two objectives name four each, chained on the DEDG.
    private static void CheckAuthored(TestContext ctx, ObjectiveScript script,
        IReadOnlyList<(string Name, List<object?> Fields)> blocks, StringBuilder report)
    {
        var group = new List<string>();
        int parked = 0;
        foreach (var (name, fields) in blocks)
        {
            if (AiSkills.RosterEnabled(fields) && AiSkills.RosterGroup(fields) == HellhoundGroup)
            {
                group.Add(name);
                parked += AiSkills.RosterDeactivated(fields) ? 1 : 0;
                var parts = new List<string>();
                foreach (var b in AiSkills.RosterRatingBiases(fields))
                {
                    parts.Add($"{b.Pattern}:{b.Bias:0.0#}");
                }
                report.AppendLine($"group {HellhoundGroup}: {name} deactivated={AiSkills.RosterDeactivated(fields)} biases [{string.Join(", ", parts)}]");
            }
        }
        var eight = new List<string>(FirstWave);
        eight.AddRange(SecondWave);
        ctx.Check(SameSet(group, eight),
            $"group {HellhoundGroup}'s enabled blocks are exactly the eight Hellhounds ({string.Join(", ", group)})");
        ctx.Same(eight.Count, parked, $"…and all eight ship deactivated");

        var approach = Numbered(script, ApproachObjective);
        var first = Numbered(script, FirstWaveObjective);
        var second = Numbered(script, SecondWaveObjective);
        ctx.Check(approach?.WakeWhenComplete.Contains(FirstWaveObjective) == true,
            $"OBJECTIVE{ApproachObjective} (the approach to the Dante) wakes OBJECTIVE{FirstWaveObjective}");
        ctx.Check(first is { BeginDormant: true } && SameSet(first.WakeupEnemies, FirstWave),
            $"OBJECTIVE{FirstWaveObjective} is dormant and wakes the first four");
        ctx.Check(first?.Dedg is { Group: HellhoundGroup, Max: GateMax, Generator: null },
            $"…completes on DEDG [{HellhoundGroup}, {GateMax}]");
        ctx.Check(first?.WakeWhenComplete is [SecondWaveObjective] && first.NapWhenComplete == null,
            $"…and wakes OBJECTIVE{SecondWaveObjective} at once, with no nap");
        ctx.Check(second is { BeginDormant: true, Dedg: null } && SameSet(second.WakeupEnemies, SecondWave),
            $"OBJECTIVE{SecondWaveObjective} is dormant, wakes the second four and watches nothing");

        // Nothing else in the script wakes a Hellhound or a second OBJECTIVE17/36.
        int wakers = 0;
        for (int i = 0; i < script.Objectives.Count; i++)
        {
            var def = script.Objectives[i];
            foreach (var name in def.WakeupEnemies)
            {
                wakers += name.StartsWith("stihellhound", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            }
        }
        ctx.Same(eight.Count, wakers, $"the script's WAKEUP_ENEMIES name a Hellhound eight times in all");
    }

    private static void Drive(TestContext ctx, TestWorld world, CampaignDirector director,
        IReadOnlyList<(string Name, List<object?> Fields)> blocks, AiSkills skills,
        ZrdrSet missionZrdr, ZrdrSet chapterZrdr, TextureSet texturesPath, StringBuilder report)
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
            roster = CampaignSquadWakeSuites.Spawner(ctx, planesGamez, textures, live);

            var pose = CampaignSquadWakeSuites.PlayerPose(blocks);
            player = CampaignSquadWakeSuites.HumanRig(ctx, planesGamez, textures, live,
                pose.Position, pose.Position + pose.Forward);
            var human = player;
            var spawner = roster;

            director.BuildRoster(new CampaignDirector.RosterInputs
            {
                ChapterZrdr = chapterZrdr,
                MissionZrdr = missionZrdr,
                Zrdr = ctx.Zrdr,
                MinAiActiveDist = skills.MinAiActiveDist,
                Player = () => human,
                NetTrailers = new NetTrailerTargets(
                    () => human.WorldPosition,
                    name => world.Runtime.FindNodes(name) is { Count: > 0 } hits ? hits[0] : null),
                FindNodes = name => world.Runtime.FindNodes(name),
                Spawn = (plan, pos, look, pilot) => spawner.SpawnAi(
                    CampaignRosterPlan.SpawnFor(plan, pos, look, pilot)),
                Rng = new Random(1),
            });
            director.Attach(new CampaignDirector.WorldInputs
            {
                Runtime = world.Runtime,
                Sounds = world.Runtime.Sounds,
                Projectiles = live,
                ListenerPosition = () => human.WorldPosition,
                PlayerAircraft = () => human,
                Rng = new Random(1),
            });
            var graph = director.Graph;
            var rigs = director.Roster;
            ctx.Check(graph != null, $"the world phase armed the objective graph");
            if (graph == null || !AllBuilt(ctx, rigs))
            {
                return;
            }

            ctx.Same(0, director.GroupLiveCount(HellhoundGroup) ?? -1,
                $"DEDG counts no Hellhound while all eight are parked");
            Approach(ctx, world, director, graph, rigs, human, report);
            ThreeKills(ctx, director, graph, rigs, report);
            Targets(ctx, rigs, human, live, report);
            StayDown(ctx, director, rigs, spawner, report);
        }
        finally
        {
            player?.Free();
            var members = new List<FlightController>(
                roster?.AiAircraft ?? Array.Empty<FlightController>());
            roster?.ClearMembership();
            foreach (var rig in members)
            {
                rig.Free();
            }
            pool?.Free();
            textures.Dispose();
        }
    }

    private static bool AllBuilt(TestContext ctx, IReadOnlyDictionary<string, FlightController> rigs)
    {
        int built = 0;
        foreach (var name in FirstWave)
        {
            built += rigs.TryGetValue(name, out var rig) && rig.Inert ? 1 : 0;
        }
        foreach (var name in SecondWave)
        {
            built += rigs.TryGetValue(name, out var rig) && rig.Inert ? 1 : 0;
        }
        ctx.Same(8, built, $"all eight Hellhounds are built and parked at mission start");
        return built == 8;
    }

    // The player flies to the Dante: OBJECTIVE3's TRAVELERS completes and OBJECTIVE17 wakes the
    // first four, leaving the second four parked.
    private static void Approach(TestContext ctx, TestWorld world, CampaignDirector director,
        ObjectiveGraph graph, IReadOnlyDictionary<string, FlightController> rigs,
        FlightController human, StringBuilder report)
    {
        var dante = world.Runtime.FindNodes("dantezep") is { Count: > 0 } hits ? hits[0] : null;
        ctx.Check(dante != null, $"'dantezep' is a world node");
        if (dante == null)
        {
            return;
        }
        human.Held = true;
        var at = dante.GlobalPosition + new Vector3(0f, 200f, 0f);
        human.PlaceHeld(at, at + Vector3.Forward);

        float woke = -1f, elapsed = 0f;
        while (elapsed < 5f && woke < 0f)
        {
            director.Step(StepDt);
            elapsed += StepDt;
            if (InPlay(rigs, FirstWave) == FirstWave.Length)
            {
                woke = elapsed;
            }
        }
        report.AppendLine($"approach: OBJECTIVE{ApproachObjective} completed={graph.CompletedOf(ApproachObjective)}, "
            + $"first wave in play {woke:0.00} s after the player reached the Dante");
        ctx.Check(woke > 0f, $"the approach to the Dante puts the first four in play ({woke:0.00} s)");
        ctx.Check(graph.StateOf(FirstWaveObjective) == ObjectiveState.Awake,
            $"…OBJECTIVE{FirstWaveObjective} is awake and watching group {HellhoundGroup}");
        ctx.Same(0, InPlay(rigs, SecondWave), $"…and the second four are still parked");
        ctx.Same(4, director.GroupLiveCount(HellhoundGroup) ?? -1, $"DEDG counts the four woken Hellhounds");
    }

    // Two kills leave the gate shut; the third, counted while its wreck is still falling, opens it
    // and the second four arrive on that tick.
    private static void ThreeKills(TestContext ctx, CampaignDirector director, ObjectiveGraph graph,
        IReadOnlyDictionary<string, FlightController> rigs, StringBuilder report)
    {
        for (int k = 0; k < 2; k++)
        {
            rigs[FirstWave[k]].TakeRemoteDeath(null);
            Settle(director);
        }
        int afterTwo = director.GroupLiveCount(HellhoundGroup) ?? -1;
        report.AppendLine($"two kills: group {HellhoundGroup} counts {afterTwo}, OBJECTIVE{FirstWaveObjective} {graph.StateOf(FirstWaveObjective)}, second wave in play {InPlay(rigs, SecondWave)}");
        ctx.Same(2, afterTwo, $"two kills leave group {HellhoundGroup} at two");
        ctx.Check(!graph.CompletedOf(FirstWaveObjective) && InPlay(rigs, SecondWave) == 0,
            $"…OBJECTIVE{FirstWaveObjective} still waits and the second four stay parked");

        // The death transition alone, with no ground impact behind it. The original sets the dead
        // byte when health is exhausted, so the gate opens before the wreck lands.
        var third = rigs[FirstWave[2]];
        third.TakeRemoteDeath(null);
        ctx.Check(third.Destroyed, $"the third kill is the health-exhausted death, not a ground impact");
        int ticks = 0;
        while (ticks < 10 && InPlay(rigs, SecondWave) < SecondWave.Length)
        {
            director.Step(StepDt);
            ticks++;
        }
        report.AppendLine($"third kill: destroyed={third.Destroyed}, "
            + $"second wave in play after {ticks} tick(s), OBJECTIVE{FirstWaveObjective} completed={graph.CompletedOf(FirstWaveObjective)}, "
            + $"OBJECTIVE{SecondWaveObjective} {graph.StateOf(SecondWaveObjective)}");
        ctx.Check(ticks is >= 1 and <= 2,
            $"the third kill puts the second four in play within two objective ticks ({ticks})");
        ctx.Check(graph.CompletedOf(FirstWaveObjective),
            $"…by completing OBJECTIVE{FirstWaveObjective}'s DEDG [{HellhoundGroup}, {GateMax}]");
        int live = director.GroupLiveCount(HellhoundGroup) ?? -1;
        report.AppendLine($"after the wake: group {HellhoundGroup} counts {live}");
        ctx.Same(1 + SecondWave.Length, live, $"…leaving five Hellhounds live at most: the survivor and the second four");

        // The roster books one block under each name. The other stihellhound_5_7 block is Miles'
        // disabled generator template, so the woken 5_7 must be a group-2 Hellhound.
        ctx.Same(HellhoundGroup, rigs["stihellhound_5_7"].Group ?? -1,
            $"the woken stihellhound_5_7 is the group-{HellhoundGroup} block, not Miles' template");
    }

    // Each live Hellhound's pick with the human and a nearer player-side wingman in its attack
    // cylinder, logged beside its authored list. The ranking itself is pinned elsewhere; this
    // records what the reinforcements go for while the player follows Miles.
    private static void Targets(TestContext ctx, IReadOnlyDictionary<string, FlightController> rigs,
        FlightController human, ProjectilePool live, StringBuilder report)
    {
        if (!rigs.TryGetValue(NearBlock, out var near))
        {
            return;
        }
        var origin = new Vector3(0f, 800f, 0f);
        var fwd = Vector3.Forward;
        near.Held = true;
        human.Held = true;
        near.PlaceHeld(origin + (fwd * NearRingM), origin + (fwd * (NearRingM + 1f)));
        human.PlaceHeld(origin + (fwd * PlayerRingM), origin + (fwd * (PlayerRingM + 1f)));

        var hunters = new List<string> { FirstWave[3] };
        hunters.AddRange(SecondWave);
        int onPlayerSide = 0, onHuman = 0;
        for (int i = 0; i < hunters.Count; i++)
        {
            var shooter = rigs[hunters[i]];
            if (shooter.Pilot?.Gunner is not { } gunner)
            {
                continue;
            }
            // Side by side, so no Hellhound stands between another and the ring.
            var at = origin + new Vector3((i - 2) * SpreadM, 0f, 0f);
            shooter.Held = true;
            shooter.PlaceHeld(at, at + fwd);
            gunner.AutoTarget = true;
            gunner.Target = null;
            shooter.SimStep(StepDt);
            live.SimStep(StepDt);
            var pick = gunner.Target as FlightController;
            onPlayerSide += pick != null && pick.Team == human.Team ? 1 : 0;
            onHuman += ReferenceEquals(pick, human) ? 1 : 0;
            var parts = new List<string>();
            foreach (var b in gunner.RatingBiases ?? Array.Empty<AiRatingBias>())
            {
                parts.Add($"{b.Pattern}:{b.Bias:0.0#}");
            }
            string attack = shooter.Pilot.Machine is { } m ? $"{m.AttackRange:0}" : "-";
            report.AppendLine($"pick: {hunters[i]} biases [{string.Join(", ", parts)}] attack {attack} m -> "
                + $"{(pick != null ? pick.Name.ToString() : gunner.Target?.ToString() ?? "none")}");
        }
        report.AppendLine($"picks: {onHuman} of {hunters.Count} on the human at {PlayerRingM:0} m over '{NearBlock}' at {NearRingM:0} m");
        ctx.Same(hunters.Count, onPlayerSide, $"every live Hellhound picks an aircraft of the player's side");
    }

    // All eight down, then 10 s of their own steps: none returns, and the roster holds no
    // Hellhound past the eight blocks.
    private static void StayDown(TestContext ctx, CampaignDirector director,
        IReadOnlyDictionary<string, FlightController> rigs, FlightRoster spawner, StringBuilder report)
    {
        var all = new List<string>(FirstWave);
        all.AddRange(SecondWave);
        foreach (var name in all)
        {
            if (rigs[name].InPlay)
            {
                rigs[name].TakeRemoteDeath(null);
            }
        }
        for (int i = 0; i < (int)(RespawnWatchS / StepDt); i++)
        {
            director.Step(StepDt);
            foreach (var name in all)
            {
                rigs[name].SimStep(StepDt);
            }
        }
        int back = InPlay(rigs, all.ToArray());
        int hellhounds = 0;
        foreach (var rig in spawner.AiAircraft)
        {
            hellhounds += rig.Name.ToString().StartsWith("stihellhound", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        }
        report.AppendLine($"after {RespawnWatchS:0} s: {back} Hellhound(s) back in play, {hellhounds} Hellhound aircraft in the roster, group {HellhoundGroup} counts {director.GroupLiveCount(HellhoundGroup)}");
        ctx.Same(0, back, $"no downed Hellhound returns in {RespawnWatchS:0} s");
        ctx.Same(all.Count, hellhounds, $"…and the session holds no Hellhound beyond the eight blocks");
        ctx.Same(0, director.GroupLiveCount(HellhoundGroup) ?? -1, $"…so group {HellhoundGroup} ends at zero");
    }

    private static void Settle(CampaignDirector director)
    {
        for (int i = 0; i < (int)(SettleS / StepDt); i++)
        {
            director.Step(StepDt);
        }
    }

    private static int InPlay(IReadOnlyDictionary<string, FlightController> rigs, string[] names)
    {
        int n = 0;
        foreach (var name in names)
        {
            n += rigs.TryGetValue(name, out var rig) && rig.InPlay ? 1 : 0;
        }
        return n;
    }

    private static ObjectiveDef? Numbered(ObjectiveScript script, int number) =>
        number >= 1 && number <= script.Objectives.Count ? script.Objectives[number - 1] : null;

    private static bool SameSet(IReadOnlyList<string> got, IReadOnlyList<string> wanted)
    {
        if (got.Count != wanted.Count)
        {
            return false;
        }
        foreach (var w in wanted)
        {
            bool hit = false;
            foreach (var g in got)
            {
                hit |= g.Equals(w, StringComparison.OrdinalIgnoreCase);
            }
            if (!hit)
            {
                return false;
            }
        }
        return true;
    }
}
