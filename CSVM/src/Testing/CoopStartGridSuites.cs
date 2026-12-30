using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using CSVM.Flight.Airframe;
using CSVM.Flight.Modes;
using CSVM.Mech3.Files;
using CSVM.Session.Campaign;
using CSVM.Session.Roster;
using CSVM.Spec;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>The co-op start grid over campaign missions in their built worlds, as a session builds
/// it. The AI starts are where the roster seats them, and the field is lifted over the built
/// colliders. The off-engine walk in <c>StartGridTests</c> sees authored coordinates only.</summary>
internal static class CoopStartGridSuites
{
    // The built world seats these on their taxi paths' first waypoints here, and the line moves.
    private const string GateChapter = "C2";
    private const string GateMission = "M02";

    private static readonly string[] GatePathBlocks =
    {
        "secgyro_1", "secgyro_2", "secgyro_3", "secgyro_4", "devastator_1",
    };

    // That mission's shift at 2, 3 and 4 seats, metres across the heading, as the walk measures it.
    private static readonly float[] GateShiftsM = { 50f, 80f, 110f };

    [Suite("campaign-coop-start-grid",
        "the co-op start grid over C2/M02 in its built world: secgyro_1 to _4 and devastator_1 are "
        + "listed where their taxi paths seat them, and a 2-, 3- and 4-seat line, lifted over the "
        + "built colliders, moves 50, 80 and 110 m across the heading to open 80 m clear of every "
        + "AI start")]
    internal static void CampaignCoopStartGrid(TestContext ctx)
    {
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        var mission = CampaignSequence.Load(ctx.Zrdr).Where(m =>
            m.ChapterFolder.Equals(GateChapter, StringComparison.OrdinalIgnoreCase)
            && m.MissionFolder.Equals(GateMission, StringComparison.OrdinalIgnoreCase)).ToList();
        if (mission.Count == 0)
        {
            throw new SuiteSkippedException($"{GateChapter}/{GateMission} is not in cm_sequence");
        }
        var report = new StringBuilder();
        var walked = Walk(ctx, mission[0], report);
        ctx.Check(walked.Moved.OrderBy(n => n).SequenceEqual(GatePathBlocks.OrderBy(n => n), StringComparer.OrdinalIgnoreCase),
            $"the built world moves exactly {string.Join(", ", GatePathBlocks)} off their authored coordinates: {string.Join(", ", walked.Moved)}");
        for (int i = 0; i < GateShiftsM.Length; i++)
        {
            ctx.Check(Mathf.Abs(Mathf.Abs(walked.Shifts[i]) - GateShiftsM[i]) < 0.5f,
                $"{i + 2} seats: the line moves {GateShiftsM[i]:0} m ({walked.Shifts[i]:+0;-0} m)");
        }
        ctx.WriteArtifact($"test-campaign-coop-start-grid-{GateChapter}-{GateMission}.txt", report.ToString());
    }

    [Suite("campaign-coop-start-grid-all",
        "the co-op start grid over every campaign mission in its built world, with the AI starts "
        + "the roster really seats and the field lifted over the built colliders: each mission's "
        + "shift, lift and margin at 2, 3 and 4 seats, every slot 80 m clear of every AI start "
        + "inside the four-spacing cap so no mission reaches the fallback, and no ground probe "
        + "missing over a built collider")]
    internal static void CampaignCoopStartGridAll(TestContext ctx)
    {
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        var report = new StringBuilder();
        int missions = 0;
        foreach (var m in CampaignSequence.Load(ctx.Zrdr))
        {
            Walk(ctx, m, report);
            missions++;
        }
        ctx.Same(CampaignSequence.MissionCount, missions, $"every campaign mission is walked");
        ctx.WriteArtifact("test-campaign-coop-start-grid-all.txt", report.ToString());
    }

    // One mission's line at each field size, checked clear of every AI start. Its margin over
    // the clearance is reported beside the centred line's, which the fallback reads.
    private static (float[] Shifts, List<string> Moved) Walk(TestContext ctx, CampaignMission mission,
        StringBuilder report)
    {
        string chapter = mission.ChapterFolder.ToUpperInvariant();
        string missionName = mission.MissionFolder.ToUpperInvariant();
        var missionZrdr = ctx.MissionZrdr(chapter, missionName);
        var chapterZrdr = ctx.ChapterZrdr(chapter);
        string? wingmanNode = WingmanNode(mission);
        var shifts = new float[3];
        var moved = new List<string>();
        ctx.WithWorld(chapter, collision: true, missionName, world =>
        {
            Func<string, IReadOnlyList<Node3D>> findNodes = name => world.Runtime.FindNodes(name);
            var ai = CampaignRosterPlan.AircraftStarts(ctx.Zrdr, chapterZrdr, missionZrdr, findNodes, wingmanNode);
            moved.AddRange(MovedBlocks(ctx, chapterZrdr, missionZrdr, findNodes, wingmanNode));
            var query = new GodotWorldQuery(ctx.Host);
            Func<Vector3, float?> ground = at => StartGrid.GroundUnder(query, at);
            float anchorY = SpawnPoints.LoadPlayerInit(missionZrdr)?.Spawn.Position.Y ?? float.NaN;
            var picker = new SpawnPicker(SessionSpec.Parse(Array.Empty<string>()));
            var line = new StringBuilder($"{chapter}/{missionName}: {ai.Count} AI start(s), {moved.Count} moved by the world;");
            for (int seats = 2; seats <= 4; seats++)
            {
                var centred = new StartGrid(picker, ground).ChooseStarts(null, missionZrdr, 0, seats);
                var flown = new StartGrid(picker, ground, ai).ChooseStarts(null, missionZrdr, 0, seats);
                var across = (centred[^1].Pos - centred[0].Pos) with { Y = 0f };
                float shift = (Centre(flown) - Centre(centred)).Dot(across.Normalized());
                shifts[seats - 2] = shift;
                float lift = flown[0].Pos.Y - anchorY;
                var missed = flown.Where(s => ground(s.Pos) == null).ToList();
                line.Append($" {seats} seats shift {shift:+0;-0} m lift {lift:0} m unprobed {missed.Count}");
                if (ai.Count > 0)
                {
                    float centredNear = Nearest(centred, ai);
                    float flownNear = Nearest(flown, ai);
                    line.Append($" margin {flownNear - StartGrid.AiClearanceM:+0;-0} m (centred {centredNear - StartGrid.AiClearanceM:+0;-0} m)");
                    ctx.Check(flownNear >= StartGrid.AiClearanceM
                              && Mathf.Abs(shift) <= (StartGrid.MaxShiftSpacings * StartGrid.SlotSpacingDefault) + 0.5f,
                        $"{chapter}/{missionName} {seats} seats: every slot {StartGrid.AiClearanceM:0} m clear inside the cap, so the fallback is not reached (nearest {flownNear:0} m, shift {shift:+0;-0} m)");
                }
                line.Append(';');
                foreach (var slot in missed)
                {
                    ctx.Check(!ColliderSpans(world.Stage, slot.Pos),
                        $"{chapter}/{missionName} {seats} seats: the probe that missed at ({slot.Pos.X:0},{slot.Pos.Z:0}) has no built collider under it");
                }
                // The control: the bounds test does find the collider under a slot the probe hit.
                if (seats == 2 && flown.FirstOrDefault(s => ground(s.Pos) != null) is { Pos: var hit } && missed.Count < seats)
                {
                    ctx.Check(ColliderSpans(world.Stage, hit),
                        $"{chapter}/{missionName}: the bounds test finds the collider under a probed slot");
                }
            }
            report.AppendLine(line.ToString());
            ctx.Note($"{line}");
        });
        return (shifts, moved);
    }

    // The airframe a new profile binds to the mission's wingman block before the grid is built.
    // The session's director binds it the same way (CampaignDirector.BindWingman).
    private static string? WingmanNode(CampaignMission mission)
    {
        var profile = CampaignProfileDef.NewProfile("Zachary");
        return mission.Wingman && profile.WingmanPlane >= 0 && profile.WingmanPlane < profile.Planes.Count
            ? Flight.Hangar.StockAirframes.Node(profile.Planes[profile.WingmanPlane].Airframe)
            : null;
    }

    // The blocks whose start in the built world differs from their authored coordinates.
    private static IEnumerable<string> MovedBlocks(TestContext ctx, ZrdrSet chapterZrdr, ZrdrSet missionZrdr,
        Func<string, IReadOnlyList<Node3D>> findNodes, string? wingmanNode)
    {
        var plan = CampaignRosterPlan.Build(AiSkills.LoadRoster(missionZrdr), VehicleDefs.Load(ctx.Zrdr),
            AiNets.Load(chapterZrdr), wingmanNode);
        var built = CampaignRosterPlan.AircraftStarts(ctx.Zrdr, chapterZrdr, missionZrdr, findNodes, wingmanNode);
        var authored = CampaignRosterPlan.AircraftStarts(ctx.Zrdr, chapterZrdr, missionZrdr, null, wingmanNode);
        var listed = plan.Spawns.Where(s => !s.Surface && !s.Inert).ToList();
        return listed.Where((s, i) => built[i].DistanceTo(authored[i]) > 0.5f).Select(s => s.Name);
    }

    // Whether any world-layer collider's bounds stand under the point: where they do, a missed
    // probe is the space's fault, not open air over water.
    private static bool ColliderSpans(Node stage, Vector3 at) =>
        stage.FindChildren("*", "CollisionShape3D", recursive: true, owned: false).OfType<CollisionShape3D>()
            .Any(s => s.Shape != null && !s.Disabled
                && s.GetParent() is CollisionObject3D body && (body.CollisionLayer & CollisionLayers.World) != 0
                && (s.GlobalTransform * s.Shape.GetDebugMesh().GetAabb()) is var box
                && at.X >= box.Position.X && at.X <= box.End.X && at.Z >= box.Position.Z && at.Z <= box.End.Z);

    private static Vector3 Centre(IReadOnlyList<FlightStart> starts) =>
        starts.Aggregate(Vector3.Zero, (sum, s) => sum + s.Pos) / starts.Count;

    private static float Nearest(IReadOnlyList<FlightStart> starts, List<Vector3> ai) =>
        starts.Min(s => ai.Min(a => s.Pos.DistanceTo(a)));
}
