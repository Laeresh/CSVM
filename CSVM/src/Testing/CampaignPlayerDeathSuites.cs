using System;
using System.Text;
using CSVM.Extraction;
using CSVM.Flight.Airframe;
using CSVM.Flight.Camera;
using CSVM.Flight.Rigs;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Files;
using CSVM.Mech3.Scene;
using CSVM.Session.Campaign;
using CSVM.Session.Objectives;
using CSVM.Session.Roster;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>Losing the aircraft loses the campaign mission. The player's own death is routed into
/// the objective graph's lost ending, over the first story mission's BUILT world and shipped script.
/// The crash ends the mission by default, <c>--no-crash-loss</c> leaves it running, and a mission
/// nobody crashes in runs on. ⚠ The crash state read here is the aircraft's own
/// <c>Downed</c> report, never an altitude (<c>docs/verification.md</c> INSTR-22). The fourth leg
/// pins that a campaign aircraft under the world crashes, which reports one. The sea suite flies a
/// rammed aircraft's dive into C3's water.</summary>
internal static class CampaignPlayerDeathSuites
{
    private const string Chapter = "C3";
    private const string Mission = "M01";

    private const float StepDt = 1f / 60f;

    // The shortest wrap-up either of the graph's own authored endings runs, and the window every
    // leg is measured over. A player death takes neither, so a mission that ends on one of them
    // instead is separable from a mission that ends on this one.
    private const float WrapUpDelay = 3f;
    private const float WrapUpWindow = 6f;

    // Well below FlightController's under-map backstop, and below any C3 terrain.
    private const float UnderMapAltitude = -400f;

    // BL-491: a campaign mission had three endings and none of them was the player dying, so
    // the aircraft could be lost and the mission flew on.
    [Suite("campaign-player-death",
        "losing the player's aircraft over C3/M01's own BUILT world and shipped script, the "
        + "mission being one of the four that author no loss at all, so a Lost outcome there "
        + "can only be the death: a crash driven through the production death path ends the "
        + "mission lost where the wreck lands rather than on either wrap-up delay, hands the "
        + "player back to the cabin, commits nothing to the persist log, and neither offers nor "
        + "takes a respawn; --no-crash-loss leaves the same crash flying and respawnable, a mission nobody crashes in runs on, and an aircraft "
        + "under the world crashes there and ends the mission lost rather than teleport to its spawn")]
    internal static void CampaignPlayerDeath(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ZrdrSet missionZrdr = ctx.MissionZrdr(Chapter, Mission);
        ZrdrSet chapterZrdr = ctx.ChapterZrdr(Chapter);
        TextureSet texturesPath = ctx.ChapterTextures(Chapter);
        ctx.RequireData(missionZrdr, $"{Chapter}/{Mission} zrdr");
        ctx.RequireData(chapterZrdr, $"{Chapter} zrdr");
        ctx.RequireData(texturesPath, $"{Chapter} textures");

        var mission = FindMission(ctx);
        var script = ObjectiveScript.Load(missionZrdr);
        var report = new StringBuilder();
        CheckAuthored(ctx, script, report);

        ctx.WithWorld(Chapter, collision: false, Mission,
            world => Drive(ctx, world, script, mission, texturesPath, report));

        ctx.WriteArtifact($"test-campaign-player-death-{Chapter}-{Mission}.txt", report.ToString());
        ctx.Note($"{Chapter}/{Mission}: the player's death ends the mission lost, and --no-crash-loss keeps it flying");
    }

    [Suite("campaign-sea-crash-after-ram",
        "C3/M01 with its collision built: a player rammed 20 m over the open sea dives through the water "
        + "inside the 1.0 s grace the ram arms (obj+0xAC). The first sweep after the grace "
        + "spans the graced fall and strikes the sea, so under the free-flight rule the aircraft crashes "
        + "instead of the under-map backstop teleporting it, and on the campaign's rule the mission ends lost")]
    internal static void CampaignSeaCrashAfterRam(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ZrdrSet missionZrdr = ctx.MissionZrdr(Chapter, Mission);
        TextureSet texturesPath = ctx.ChapterTextures(Chapter);
        ctx.RequireData(missionZrdr, $"{Chapter}/{Mission} zrdr");
        ctx.RequireData(texturesPath, $"{Chapter} textures");
        var mission = FindMission(ctx);
        var script = ObjectiveScript.Load(missionZrdr);
        var report = new StringBuilder();
        ctx.WithWorld(Chapter, collision: true, Mission, world =>
        {
            var space = world.Session.Root.GetWorld3D()?.DirectSpaceState;
            Vector3? sea = space == null ? null : OpenSea(space);
            if (sea is not { } surface)
            {
                ctx.Check(false, $"{Chapter} built a collision space with open sea in it");
                return;
            }

            report.AppendLine($"open sea at ({surface.X:0},{surface.Y:0.00},{surface.Z:0})");
            var textures = new TextureArchive(texturesPath);
            ProjectilePool? pool = null;
            try
            {
                var live = new ProjectilePool(textures, null, null);
                pool = live;
                ctx.Host.AddChild(live);

                var free = RammedDive(ctx, world, script, mission, textures, live, surface, campaign: false, report);
                ctx.Check(free.ReachedUnder,
                    $"the case is reached: the graced dive passes under the sea before any sweep runs: {free.Line}");
                ctx.Check(free.Crashed && !free.Teleported,
                    $"the first sweep after the grace strikes the sea, so the aircraft crashes rather than teleport: {free.Line}");

                var lost = RammedDive(ctx, world, script, mission, textures, live, surface, campaign: true, report);
                ctx.Check(lost.Crashed && !lost.Teleported && lost.Outcome == MissionOutcome.Lost,
                    $"on the campaign's rule the same sea crash ends the mission lost: {lost.Line}");
            }
            finally
            {
                pool?.Free();
                textures.Dispose();
            }
        });

        ctx.WriteArtifact($"test-campaign-sea-crash-after-ram-{Chapter}-{Mission}.txt", report.ToString());
    }

    // The human rig, built the way the sibling campaign suites build theirs. It is a real aircraft
    // node with real damage state, so DebugForceCrash goes through the production death path.
    internal static FlightController HumanRig(TestContext ctx, GameZ planesGamez,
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
        rig.Setup(new FlightModel(stats), null, new CamParams(), pos, pos + lookAt);
        rig.Name = "player1";
        ctx.Host.AddChild(rig);
        return rig;
    }

    // C3/M01's cm_sequence entry, or the suite skips.
    private static CampaignMission FindMission(TestContext ctx)
    {
        foreach (var m in CampaignSequence.Load(ctx.Zrdr))
        {
            if (m.ChapterFolder.Equals(Chapter, StringComparison.OrdinalIgnoreCase)
                && m.MissionFolder.Equals(Mission, StringComparison.OrdinalIgnoreCase))
            {
                return m;
            }
        }

        throw new SuiteSkippedException($"{Chapter}/{Mission} is not in cm_sequence");
    }

    // A fresh director over the shared world, flying the player's own rig. Its first step wires the
    // death report and the campaign's rule, because the rig is built after Attach has run.
    private static CampaignDirector AttachDirector(TestWorld world, ObjectiveScript script,
        CampaignMission mission, CampaignProfileDef profile, ProjectilePool live, FlightController human,
        bool endsOnPlayerDeath)
    {
        var director = CampaignDirector.Create(script, mission, profile, null);
        director.EndsOnPlayerDeath = endsOnPlayerDeath;
        director.Attach(new CampaignDirector.WorldInputs
        {
            Runtime = world.Runtime,
            Sounds = world.Runtime.Sounds,
            Projectiles = live,
            ListenerPosition = () => human.WorldPosition,
            PlayerAircraft = () => human,
            Rng = new Random(1),
        });
        director.Step(StepDt);
        return director;
    }

    // A column whose world ray and two neighbours' all stop on the sea-level sheet.
    private static Vector3? OpenSea(PhysicsDirectSpaceState3D space)
    {
        for (float z = -16000f; z <= 16000f; z += 1600f)
        {
            for (float x = -16000f; x <= 16000f; x += 1600f)
            {
                var p = new Vector3(x, 0f, z);
                bool open = true;
                foreach (var d in new[] { Vector3.Zero, Vector3.Right * 150f, Vector3.Back * 150f })
                {
                    var q = p + d;
                    var hit = space.IntersectRay(PhysicsRayQueryParameters3D.Create(
                        new Vector3(q.X, 3000f, q.Z), new Vector3(q.X, -200f, q.Z), CollisionLayers.World));
                    open &= hit.Count > 0 && Mathf.Abs(hit["position"].AsVector3().Y) < 0.5f;
                }
                if (open)
                {
                    return p;
                }
            }
        }

        return null;
    }

    // A steep dive from 150 m over the sea, past the spawn grace, then rammed 20 m up. The ram's
    // grace is armed through the production call a striker makes on the aircraft it struck.
    private static SeaLeg RammedDive(TestContext ctx, TestWorld world, ObjectiveScript script,
        CampaignMission mission, TextureArchive textures, ProjectilePool live, Vector3 sea,
        bool campaign, StringBuilder report)
    {
        string label = campaign ? "campaign" : "free-flight";
        var spawn = sea + new Vector3(0f, 150f, 0f);
        var human = HumanRig(ctx, ctx.Planes, textures, live, spawn, new Vector3(0f, -1f, -0.3f));
        CampaignDirector? director = null;
        try
        {
            if (campaign)
            {
                director = AttachDirector(world, script, mission, CampaignProfileDef.NewProfile("Zachary"),
                    live, human, endsOnPlayerDeath: true);
            }

            float t = 0f, rammedAt = -1f, minY = float.MaxValue, crashedAt = -1f;
            bool teleported = false;
            while (t < 6f && crashedAt < 0f)
            {
                if (rammedAt < 0f && t > CollisionDamage.SpawnGrace + 0.1f && human.WorldPosition.Y - sea.Y < 20f)
                {
                    human.ArmCollisionGrace();
                    rammedAt = t;
                }
                float before = human.WorldPosition.Y;
                human.SimStep(StepDt);
                director?.Step(StepDt);
                t += StepDt;
                teleported |= human.WorldPosition.Y - before > 50f;
                if (rammedAt >= 0f && !human.Crashed)
                {
                    minY = Mathf.Min(minY, human.WorldPosition.Y);
                }
                if (human.Crashed)
                {
                    crashedAt = t;
                }
            }
            for (float wrap = 0f; director != null && director.Result == null && wrap < WrapUpWindow; wrap += StepDt)
            {
                director.Step(StepDt);
            }

            var leg = new SeaLeg
            {
                ReachedUnder = rammedAt >= 0f && minY < sea.Y,
                Crashed = human.Crashed,
                Teleported = teleported,
                Outcome = director?.Result?.Outcome ?? MissionOutcome.None,
                Line = $"{label}: rammed at {rammedAt:0.00}s, lowest {minY - sea.Y:0.0} m under the sea before the sweep, "
                    + $"crashed={human.Crashed} at {crashedAt:0.00}s ({crashedAt - rammedAt:0.00}s after the ram) "
                    + $"teleported={teleported} outcome={director?.Result?.Outcome.ToString() ?? "-"}",
            };
            report.AppendLine(leg.Line);
            return leg;
        }
        finally
        {
            human.Free();
        }
    }

    // Why this mission is the case that distinguishes the rule: C3/M01 authors NO loss at all, so
    // a Lost outcome here can only be the player's own death. Four of the 21 shipped campaign
    // missions are like it (docs/formats/objectives.md, "Win and loss").
    private static void CheckAuthored(TestContext ctx, ObjectiveScript script, StringBuilder report)
    {
        int instantLoss = 0, flaggedLost = 0;
        foreach (var def in script.Objectives)
        {
            instantLoss += def.InstantLoss ? 1 : 0;
            flaggedLost += def.Lost ? 1 : 0;
        }
        report.AppendLine($"authored: {script.Objectives.Count} objective(s), {instantLoss} INSTANTLOSS, {flaggedLost} LOST");
        ctx.Same(0, instantLoss,
            $"{Chapter}/{Mission} authors no INSTANTLOSS, so its script cannot lose the mission");
        ctx.Same(0, flaggedLost,
            $"…and no LOST-flagged objective either, so a Lost outcome here is the player's own death");
    }

    private static void Drive(TestContext ctx, TestWorld world, ObjectiveScript script,
        CampaignMission mission, TextureSet texturesPath, StringBuilder report)
    {
        var textures = new TextureArchive(texturesPath);
        var planesGamez = ctx.Planes;
        ProjectilePool? pool = null;
        try
        {
            var live = new ProjectilePool(textures, null, null);
            pool = live;
            ctx.Host.AddChild(live);

            var control = Fly(ctx, world, script, mission, planesGamez, textures, live,
                endsOnPlayerDeath: true, crash: false, underMap: false, report, "control");
            ctx.Check(!control.Ended,
                $"a mission nobody crashes in is still running after {WrapUpWindow:0} s: {control.Line}");

            var died = Fly(ctx, world, script, mission, planesGamez, textures, live,
                endsOnPlayerDeath: true, crash: true, underMap: false, report, "crashed");
            ctx.Check(died.Ended && died.Outcome == MissionOutcome.Lost,
                $"losing the aircraft ends the mission lost: {died.Line}");
            ctx.Check(died.ReturnToCabin,
                $"…and hands the player back to the cabin, the way the graph's own endings do: {died.Line}");
            // A crash flown into the ground is already down, so the debrief is due at once: the
            // original's delay on this ending is the wreck's fall, and this one had none.
            ctx.Check(died.EndedAt > 0f && died.EndedAt < WrapUpDelay,
                $"…where the wreck lands rather than on one of the graph's own wrap-up delays: {died.EndedAt:0.000} s");
            ctx.Check(died.PersistCount == 0,
                $"…committing nothing to the persist log, so the retry starts from the chapter state the profile already held: {died.PersistCount} object(s)");
            ctx.Check(!died.RespawnOffered && !died.FlewAgain,
                $"…and the lost aircraft is not offered a respawn, nor flies again on an armed timer: {died.Line}");

            // The able-to-fail control for the respawn pin: under --no-crash-loss the same crash
            // keeps the prompt and flies again. A pin set on every crash goes red here.
            var flewOn = Fly(ctx, world, script, mission, planesGamez, textures, live,
                endsOnPlayerDeath: false, crash: true, underMap: false, report, "no-crash-loss");
            ctx.Check(!flewOn.Ended,
                $"--no-crash-loss leaves the same crash flying: {flewOn.Line}");
            ctx.Check(flewOn.RespawnOffered && flewOn.FlewAgain,
                $"…where the respawn prompt still shows and the timer flies the pilot again: {flewOn.Line}");
            ctx.Check(died.Rule == RespawnRule.Campaign && flewOn.Rule == RespawnRule.Campaign,
                $"both legs fly on the campaign's respawn rule, its final crash a gate and not a rule (lost {died.Rule}, flown on {flewOn.Rule})");

            // The original has no under-map teleport. A campaign pilot below the world crashes
            // there, and the mission ends on that crash's Downed report.
            var underMap = Fly(ctx, world, script, mission, planesGamez, textures, live,
                endsOnPlayerDeath: true, crash: false, underMap: true, report, "under-map");
            ctx.Check(underMap.Crashed && underMap.Ended && underMap.Outcome == MissionOutcome.Lost,
                $"a campaign aircraft under the world crashes rather than teleport, and the mission ends lost: {underMap.Line}");
        }
        finally
        {
            pool?.Free();
            textures.Dispose();
        }
    }

    // One flown leg: a fresh director and graph over the same world, the player's death (or its
    // absence) driven through the production path, then stepped past the wrap-up.
    private static Leg Fly(TestContext ctx, TestWorld world, ObjectiveScript script,
        CampaignMission mission, GameZ planesGamez, TextureArchive textures, ProjectilePool live,
        bool endsOnPlayerDeath, bool crash, bool underMap, StringBuilder report, string label)
    {
        var profile = CampaignProfileDef.NewProfile("Zachary");
        var human = HumanRig(ctx, planesGamez, textures, live,
            new Vector3(0f, underMap ? UnderMapAltitude : 800f, 0f), Vector3.Forward);
        try
        {
            var director = AttachDirector(world, script, mission, profile, live, human, endsOnPlayerDeath);
            if (crash)
            {
                human.DebugForceCrash();
            }

            float elapsed = 0f, endedAt = -1f;
            while (elapsed < WrapUpWindow)
            {
                if (underMap)
                {
                    human.SimStep(StepDt);
                }
                director.Step(StepDt);
                elapsed += StepDt;
                if (endedAt < 0f && director.Result != null)
                {
                    endedAt = elapsed;
                }
            }

            var result = director.Result;
            bool crashed = human.Crashed;
            bool offered = human.RespawnOffered;
            var rule = human.Rule; // the director's, ahead of the timer FliesAgainOnTimer arms
            bool flewAgain = crash && FliesAgainOnTimer(human);
            var leg = new Leg
            {
                Ended = result != null,
                Outcome = result?.Outcome ?? MissionOutcome.None,
                ReturnToCabin = director.ReturnToCabin,
                EndedAt = endedAt,
                Crashed = crashed,
                RespawnOffered = offered,
                FlewAgain = flewAgain,
                Rule = rule,
                PersistCount = profile.PersistLog.Count,
                Line = $"{label}: ended={result != null} outcome={result?.Outcome.ToString() ?? "-"} "
                    + $"at={endedAt:0.00}s crashed={crashed} cabin={director.ReturnToCabin} "
                    + $"persist={profile.PersistLog.Count} offered={offered} flewAgain={flewAgain}",
            };
            report.AppendLine(leg.Line);
            return leg;
        }
        finally
        {
            human.Free();
        }
    }

    // Arms the crash's respawn timer and steps the wreck past it. The crashed step reads the same
    // answer as the HUD prompt, so this measures the refusal the prompt reports.
    private static bool FliesAgainOnTimer(FlightController human)
    {
        human.Rule = human.Rule with { AutoRespawnAfter = StepDt };
        for (float t = 0f; t < AircraftLifecycle.AutoRespawnDelay + 1f && human.Crashed; t += StepDt)
        {
            human.SimStep(StepDt);
        }

        return !human.Crashed;
    }

    private readonly record struct SeaLeg
    {
        public bool ReachedUnder { get; init; }

        public bool Crashed { get; init; }

        public bool Teleported { get; init; }

        public MissionOutcome Outcome { get; init; }

        public string Line { get; init; }
    }

    private readonly record struct Leg
    {
        public bool Ended { get; init; }

        public MissionOutcome Outcome { get; init; }

        public bool ReturnToCabin { get; init; }

        public float EndedAt { get; init; }

        public bool Crashed { get; init; }

        public bool RespawnOffered { get; init; }

        public bool FlewAgain { get; init; }

        public RespawnRule? Rule { get; init; }

        public int PersistCount { get; init; }

        public string Line { get; init; }
    }
}
