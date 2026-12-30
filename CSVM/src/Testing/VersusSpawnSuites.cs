using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Extraction;
using CSVM.Flight.Airframe;
using CSVM.Flight.Camera;
using CSVM.Flight.Modes;
using CSVM.Flight.Rigs;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Files;
using CSVM.Mech3.Scene;
using CSVM.Session.Roster;
using CSVM.Spec;
using CSVM.Tooling;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>Where a Dogfight seat comes back, on real flight rigs. One answer is the fixed spawn
/// a camper can stand on, the other the rotation that takes the seat somewhere else. The wiring is
/// the one <c>GameSession</c> builds in <c>--vs</c>: a <see cref="VersusSpawnRotation"/> over the
/// chapter's own <c>dogfight_ace</c> list feeds each rig's rule placement. The suite exercises the
/// production seam rather than the chooser alone, whose own coverage is
/// <c>CSVM.Tests/VersusSpawnRotationTests.cs</c>.</summary>
internal static class VersusSpawnSuites
{
    private const float StepDt = 1f / 60f;
    private const float RespawnDelay = 3f;
    private const string Scenario = "dogfight_ace";
    private const string MpMission = "MP1";

    [Suite("versus-spawn-rotation",
        "a downed dogfight seat does not come back to the point it was camped at: with no "
        + "placement wired it respawns on its fixed spawn (the control), and with the session's "
        + "rotation wired it takes a list point that is neither that one nor the one the living "
        + "opponent holds, far enough from the killer parked on its old spawn to clear the "
        + "roomiest candidate's share, and a second downing moves it again")]
    internal static void VersusSpawnRotationSeam(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        TextureSet texturesPath = ctx.ChapterTextures(ctx.Chapter);
        ctx.RequireData(texturesPath, $"{ctx.Chapter} textures");
        ZrdrSet missionZrdr = ctx.MissionZrdr(ctx.Chapter, "IA1");

        // A root with no IA1 walks the list a --vs launch on the empty stage hands the same
        // rotation, the stage's code-built spawn ring.
        bool onStage = !missionZrdr.Exists;
        string listName = onStage ? "the empty stage's spawn ring" : $"{ctx.Chapter}/IA1";
        if (onStage)
            ctx.Note($"spawn list: {listName}, the data root carries no {ctx.Chapter}/IA1");
        var spawns = onStage
            ? new SpawnPicker(SessionSpec.Parse(new[] { "--vs", "--stage=empty" })).LoadSpawnList(missionZrdr, Scenario)
            : SpawnPoints.LoadIa(missionZrdr, Scenario);
        if (spawns is not { Count: >= 4 })
        {
            throw new SuiteSkippedException($"{listName} authors no usable {Scenario} spawn list");
        }
        ctx.Check(spawns.Count >= 4,
            $"{listName} ships {spawns.Count} {Scenario} spawns for the rotation to walk");

        var textures = new TextureArchive(texturesPath);
        var pool = new ProjectilePool(textures, null, null);
        ctx.Host.AddChild(pool);
        var planesGamez = ctx.Planes;
        var stats = PlaneStats.Load(ctx.Zrdr, ctx.PlaneName);
        var rigs = new List<FlightController>();
        try
        {
            for (int seat = 0; seat < 2; seat++)
                rigs.Add(Rig(ctx, planesGamez, textures, pool, stats, spawns[seat], seat));

            var victim = rigs[0];
            var camper = rigs[1];
            ctx.Check(victim.GlobalPosition.IsEqualApprox(spawns[0].Position)
                    && camper.GlobalPosition.IsEqualApprox(spawns[1].Position),
                $"both seats open on their own list entry, the walk SpawnPicker makes");

            // ABLE-TO-FAIL CONTROL: the same crash with nothing wired is the fixed-spawn return
            // this item exists to end, so the rotation's own assertions below cannot pass vacuously.
            victim.DebugForceCrash(killer: 1);
            FlyToRespawn(ctx, victim, "the unwired seat");
            ctx.Check(victim.GlobalPosition.IsEqualApprox(spawns[0].Position),
                $"ABLE-TO-FAIL CONTROL: with no placement wired the seat returns to its fixed spawn");

            // The session's own wiring, built exactly as the --vs block builds it.
            var match = new VersusMatch(2, killTarget: 0, timeLimit: 0f);
            var rotation = VersusSpawnRotation.For(spawns, 0, rigs.Count,
                new Random(Rng.IntSeedFor(Rng.VersusSpawn)))!;
            var lastKiller = new int?[rigs.Count];
            for (int seat = 0; seat < rigs.Count; seat++)
            {
                int own = seat;
                var pilot = rigs[seat];
                pilot.Modes.Match = match;
                pilot.Rule = pilot.Rule with { Placement = new ReturnPlacement.Rotation(() => Placement(rotation, rigs, own, lastKiller[own])) };
                pilot.Downed += (downed, killer) =>
                {
                    if (downed >= 0 && downed < lastKiller.Length)
                        lastKiller[downed] = killer;
                    if (killer is int k && k >= 0 && k < match.PlayerCount)
                        match.RegisterKill(k, downed);
                    else
                        match.RegisterDeath(downed);
                };
            }

            // The camp: the opponent parks on the victim's own spawn, which is what makes a fixed
            // return point unusable.
            camper.WarpTo(spawns[0].Position, spawns[0].HeadingDeg, 0f);
            victim.DebugForceCrash(killer: 1);
            ctx.Check(match.KillsOf(1) == 1 && match.DeathsOf(0) == 1,
                $"the camped kill is attributed kills(P2)={match.KillsOf(1)} deaths(P1)={match.DeathsOf(0)}");
            FlyToRespawn(ctx, victim, "the rotated seat");

            int landed = EntryAt(spawns, victim.GlobalPosition);
            ctx.Check(landed >= 0, $"the respawn landed on a {Scenario} list entry, not off the list");
            ctx.Check(landed != 0,
                $"the seat did not come back to the point it was downed at (entry {landed} of {spawns.Count})");
            ctx.Check(landed != rotation.IndexOf(1),
                $"nor to the entry the living opponent holds (entry {landed}, opponent on {rotation.IndexOf(1)})");

            // The pull away from the killer, measured against the list itself: the roomiest entry
            // the spacing rule leaves open, scaled by the share the rotation draws within.
            float roomiest = 0f;
            for (int i = 0; i < spawns.Count; i++)
                if (i != 0 && i != rotation.IndexOf(1))
                    roomiest = Mathf.Max(roomiest, spawns[i].Position.DistanceTo(camper.GlobalPosition));
            float away = victim.GlobalPosition.DistanceTo(camper.GlobalPosition);
            ctx.Check(away >= roomiest * VersusSpawnRotation.RoomyShare,
                $"and it is {away:0} m from the killer, within the {VersusSpawnRotation.RoomyShare:0.##} share of the roomiest open entry's {roomiest:0} m");

            // A second downing on the rotated point moves the seat again, which is the rotation
            // rather than one jump away from a single fixed spawn.
            victim.DebugForceCrash(killer: 1);
            FlyToRespawn(ctx, victim, "the twice-downed seat");
            int again = EntryAt(spawns, victim.GlobalPosition);
            ctx.Check(again >= 0 && again != landed,
                $"the next downing moves it once more (entry {landed} then {again})");
            ctx.Check(again != rotation.IndexOf(1),
                $"and still keeps the spacing rule against the living opponent (entry {again})");

            ctx.Note($"{spawns.Count} {Scenario} spawns, seat 1 camped on entry 0, respawns took entries {landed} then {again}");
        }
        finally
        {
            foreach (var rig in rigs)
                rig.Free();
            pool.Free();
            textures.Dispose();
        }
    }

    [Suite("versus-spawn-net-table",
        "Dogfight on a multiplayer map opens on that map's own net.zrd spawn table: the picker "
        + "answers with the free-for-all block instead of falling back to the mission's single "
        + "PLAYER_INIT pose, all four seats land on distinct table entries at the original's own "
        + "multiplayer throttle and speed, the rotation's opening ledger is that same walk, and "
        + "the identical launch without --vs still reads no table")]
    internal static void VersusNetSpawnTable(TestContext ctx)
    {
        // The synthetic tree carries no MP map, so it reads the invented PROBE1 scope's table.
        string chapter = ctx.SyntheticData ? SyntheticMission.Chapter : ctx.Chapter;
        string mission = ctx.SyntheticData ? SyntheticMission.Mission : MpMission;
        ZrdrSet missionZrdr = ctx.MissionZrdr(chapter, mission);
        ctx.RequireData(missionZrdr, $"{chapter}/{mission} zrdr");

        var spec = SessionSpec.Parse(new[]
        {
            "--vs", $"--chapter={chapter}", $"--mission={mission}", "--players=4", "--spawn=0",
        });
        var picker = new SpawnPicker(spec);
        var table = picker.LoadSpawnList(missionZrdr, spec.World.Scenario);
        if (table is not { Count: > 0 })
        {
            throw new SuiteSkippedException($"{chapter}/{mission} authors no net.zrd table");
        }
        ctx.Check(picker.NetSpawns && table.Count == SpawnPoints.NetBlock,
            $"the picker answers {mission} with the net table's free-for-all block: {table.Count} entries, net={picker.NetSpawns}");

        var starts = picker.ChooseStarts(table, missionZrdr, picker.ChooseSpawnBase(table), 4);
        var seen = new List<int>();
        foreach (var start in starts)
            seen.Add(EntryAt(table, start.Pos));
        ctx.Check(seen.TrueForAll(i => i >= 0),
            $"every seat opens on a table point (entries {string.Join(", ", seen)})");
        ctx.Check(new HashSet<int>(seen).Count == seen.Count,
            $"and no two seats share one (entries {string.Join(", ", seen)})");

        var (throttle, speed) = picker.StartState(table, missionZrdr);
        ctx.Check(Mathf.IsEqualApprox(throttle, SpawnPoints.MultiplayerThrottleFrac)
                && Mathf.IsEqualApprox(speed, SpawnPoints.MultiplayerSpeedMps),
            $"on the original's multiplayer opening state, not PLAYER_INIT's: throttle={throttle:0.00} speed={speed:0.#}m/s");

        // The rotation is handed this list unchanged, so its opening ledger has to be the same
        // walk the seats were just placed by; nothing about its respawn rule moves for this mode.
        var rotation = VersusSpawnRotation.For(table, 0, 4, new Random(1))!;
        bool ledger = true;
        for (int seat = 0; seat < 4; seat++)
            ledger &= rotation.IndexOf(seat) == seen[seat];
        ctx.Check(ledger && rotation.PointCount == table.Count,
            $"the rotation opens on that same walk over all {rotation.PointCount} points");

        // ABLE-TO-FAIL CONTROL: the table is the Dogfight mode's alone, which is what keeps every
        // campaign mission's unread placeholder table out of every other launch.
        var flyPicker = new SpawnPicker(SessionSpec.Parse(new[]
        {
            "--fly", $"--chapter={chapter}", $"--mission={mission}",
        }));
        ctx.Check(flyPicker.LoadSpawnList(missionZrdr, Scenario) == null && !flyPicker.NetSpawns,
            $"ABLE-TO-FAIL CONTROL: the same mission without --vs reads no table and falls back");

        ctx.Note($"{chapter}/{mission}: {table.Count}-entry free-for-all block, seats on entries {string.Join(", ", seen)}");
    }

    [Suite("versus-spawn-empty-stage",
        "Dogfight on --stage=empty opens on the stage's own code-built spawn ring: the picker "
        + "answers with it in place of a net.zrd table, every entry sits on the ring at the stage's "
        + "spawn altitude with its nose aimed in, two seats open on opposite entries and four on a "
        + "compass cross at the multiplayer opening state, a team match opens each team on its own "
        + "block at its own base, an explicit --pos still wins, and the stage without --vs still "
        + "reads no table")]
    internal static void VersusEmptyStageRing(TestContext ctx)
    {
        var spec = SessionSpec.Parse(new[] { "--vs", "--stage=empty", "--players=4", "--spawn=0" });
        var picker = new SpawnPicker(spec);
        var table = picker.LoadSpawnList(ZrdrSet.None, spec.World.Scenario);
        ctx.Check(spec.World.EmptyStage && spec.Placement.SpawnAt == null && picker.NetSpawns
                  && table is { Count: EmptyStage.SpawnRingEntries },
            $"the picker answers an empty-stage Dogfight with the stage's ring: {table?.Count ?? 0} entries, net={picker.NetSpawns}, override={spec.Placement.SpawnAt?.ToString() ?? "none"}");
        if (table == null)
        {
            return;
        }

        // Aimed in: the nose's bearing is the skew away from the bearing to the origin, no more.
        float cosSkew = Mathf.Cos(Mathf.DegToRad(EmptyStage.SpawnRingSkewDeg + 0.5f));
        var bad = new List<int>();
        for (int i = 0; i < table.Count; i++)
        {
            var p = table[i].Position;
            var inward = new Vector3(-p.X, 0f, -p.Z).Normalized();
            var nose = table[i].Forward with { Y = 0f };
            bool onRing = Mathf.Abs(new Vector2(p.X, p.Z).Length() - EmptyStage.SpawnRingRadius) < 0.5f
                          && Mathf.IsEqualApprox(p.Y, EmptyStage.SpawnAltitude);
            if (!onRing || nose.Normalized().Dot(inward) < cosSkew)
            {
                bad.Add(i);
            }
        }

        ctx.Check(bad.Count == 0,
            $"every entry sits {EmptyStage.SpawnRingRadius:0} m out at {EmptyStage.SpawnAltitude:0} m with its nose within {EmptyStage.SpawnRingSkewDeg:0} degrees of the origin (off: {string.Join(", ", bad)})");

        var two = picker.ChooseStarts(table, ZrdrSet.None, picker.ChooseSpawnBase(table), 2);
        float apart = two[0].Pos.DistanceTo(two[1].Pos);
        ctx.Check(apart > EmptyStage.SpawnRingRadius * 1.99f,
            $"two seats open on opposite entries, {apart:0} m apart");
        var four = picker.ChooseStarts(table, ZrdrSet.None, picker.ChooseSpawnBase(table), 4);
        float closest = float.MaxValue;
        for (int a = 0; a < four.Count; a++)
        {
            for (int b = a + 1; b < four.Count; b++)
            {
                closest = Mathf.Min(closest, four[a].Pos.DistanceTo(four[b].Pos));
            }
        }

        ctx.Check(closest > EmptyStage.SpawnRingRadius * 1.41f,
            $"four seats open on a compass cross, the closest pair {closest:0} m apart");
        ctx.Check(Mathf.IsEqualApprox(four[0].ThrottleFrac, SpawnPoints.MultiplayerThrottleFrac)
                  && Mathf.IsEqualApprox(four[0].SpeedMps, SpawnPoints.MultiplayerSpeedMps),
            $"on the original's multiplayer opening state: throttle={four[0].ThrottleFrac:0.00} speed={four[0].SpeedMps:0.#}m/s");

        // A team match takes the whole table and opens each team on its own block, at its own base.
        var teams = new[] { 1, 2, 1, 2 };
        var teamPicker = new SpawnPicker(spec) { SeatTeams = teams };
        var teamTable = teamPicker.LoadSpawnList(ZrdrSet.None, spec.World.Scenario);
        teamPicker.PlanTeams(teamTable, 0);
        ctx.Check(teamTable is { Count: (EmptyStage.TeamBlockCount + 1) * SpawnPoints.NetBlock }
                  && teamPicker.SeatEntries is [16, 32, 17, 33],
            $"a team match walks team n's block n of the whole {teamTable?.Count ?? 0}-entry table ({string.Join(", ", teamPicker.SeatEntries ?? Array.Empty<int>())})");
        var teamStarts = teamPicker.ChooseStarts(teamTable, ZrdrSet.None, 0, teams.Length);
        var offBase = Enumerable.Range(0, teams.Length).Where(seat =>
            (teamStarts[seat].Pos with { Y = 0f }).DistanceTo(EmptyStage.TeamBase(teams[seat])) > EmptyStage.TeamBlockSpacing).ToList();
        ctx.Check(offBase.Count == 0 && teamStarts[0].Pos.DistanceTo(teamStarts[1].Pos) > EmptyStage.TeamBaseRadius,
            $"and four seats stand at their own team's base, the two teams across the origin (off base: {string.Join(", ", offBase)})");

        var placed = SessionSpec.Parse(new[] { "--vs", "--stage=empty", "--players=2", "--pos=100,400,0" });
        var placedPicker = new SpawnPicker(placed);
        var placedTable = placedPicker.LoadSpawnList(ZrdrSet.None, placed.World.Scenario);
        var (pos, _) = placedPicker.ChooseSpawn(placedTable, ZrdrSet.None, 0, 0, "");
        ctx.Check(pos.IsEqualApprox(new Vector3(100f, 400f, 0f)),
            $"an explicit --pos still beats the ring ({pos.X:0},{pos.Y:0},{pos.Z:0})");

        // ABLE-TO-FAIL CONTROL: a flight on the stage keeps the single pose over the origin.
        var fly = SessionSpec.Parse(new[] { "--fly", "--stage=empty" });
        var flyPicker = new SpawnPicker(fly);
        ctx.Check(flyPicker.LoadSpawnList(ZrdrSet.None, fly.World.Scenario) == null && !flyPicker.NetSpawns
                  && fly.Placement.SpawnAt == new Vector3(0f, EmptyStage.SpawnAltitude, 0f),
            $"ABLE-TO-FAIL CONTROL: the stage without --vs reads no table and starts over the origin");
    }

    // The placement closure GameSession installs: the living field read fresh at the respawn, so a
    // seat still on its crash camera neither holds a list entry nor pulls one away.
    private static (Vector3 Pos, Vector3 LookAt)? Placement(VersusSpawnRotation rotation,
        IReadOnlyList<FlightController> rigs, int seat, int? killer)
    {
        var field = new Vector3?[rigs.Count];
        for (int i = 0; i < rigs.Count; i++)
            field[i] = rigs[i] is { Crashed: false, Inert: false } flying ? flying.GlobalPosition : null;
        var point = rotation.Choose(seat, field, killer);
        return (point.Position, point.Position + point.Forward);
    }

    // Sim frames on the crash camera until the armed timer brings the seat back, with a margin
    // past the mark so a boundary frame does not read as a broken respawn.
    private static void FlyToRespawn(TestContext ctx, FlightController pilot, string what)
    {
        int steps = 0;
        int budget = (int)(RespawnDelay / StepDt) + 30;
        while (pilot.Crashed && steps < budget)
        {
            steps++;
            pilot.SimStep(StepDt);
        }
        ctx.Check(!pilot.Crashed, $"{what} flies again after {steps} of {budget} sim frames");
    }

    // Which list entry a pose sits on, or -1 for none. The respawn writes the entry's own position,
    // so the match is exact rather than a nearest-entry search.
    private static int EntryAt(IReadOnlyList<SpawnPoint> spawns, Vector3 at)
    {
        for (int i = 0; i < spawns.Count; i++)
            if (spawns[i].Position.IsEqualApprox(at))
                return i;
        return -1;
    }

    // One human seat on its own list entry, built the way the other flight suites build theirs: a
    // real aircraft node with real damage state, so a forced crash takes the production death path.
    private static FlightController Rig(TestContext ctx, GameZ planesGamez, TextureArchive textures,
        ProjectilePool pool, PlaneStats stats, SpawnPoint at, int seat)
    {
        var model = new PlaneBuilder(planesGamez, textures).Build(ctx.PlaneName);
        var rig = new FlightController
        {
            PlaneModel = model,
            Collider = PlaneCollider.Build(model),
            Damage = stats.DestroyableParts.Count > 0 || stats.VehicleHealth is > 0f
                ? PlaneDamage.For(stats) : null,
            PlayerIndex = seat,
            IsHumanPiloted = true,
            Weapons = { Projectiles = pool },
            Seat = { UseKeyboard = false, PadDevices = Array.Empty<int>(), AllowPause = false },
            Rule = RespawnRule.FreeFlight with { AutoRespawnAfter = RespawnDelay },
            Name = $"VersusSpawnSeat{seat}",
        };
        rig.AddChild(model);
        rig.Setup(new FlightModel(stats), null, new CamParams(), at.Position, at.Position + at.Forward);
        ctx.Host.AddChild(rig);
        return rig;
    }
}
