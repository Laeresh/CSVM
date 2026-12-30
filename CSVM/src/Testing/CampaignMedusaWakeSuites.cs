using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using CSVM.Extraction;
using CSVM.Flight.Rigs;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Files;
using CSVM.Session.Campaign;
using CSVM.Session.Objectives;
using CSVM.Session.Roster;
using CSVM.Spec;
using Godot;

namespace CSVM.Testing;

/// <summary>CM05's second Medusa wave over C3/M04's own built world. OBJECTIVE11 wakes the ace
/// <c>medkestrel_5</c> and <c>medkestrel_6</c>, authored 11 m apart on one net and heading. The
/// suite wakes the wave through the real graph and flies each aircraft on its own pilot. It
/// measures every pair's separation against the two airframes' bounding spheres.</summary>
internal static class CampaignMedusaWakeSuites
{
    private const string Chapter = "C3";
    private const string Mission = "M04";
    private const int WakeObjective = 11;
    private const float StepDt = 1f / 60f;
    private const int FlownSeconds = 10;

    [Suite("campaign-medusa-wake",
        "CM05's ace pair over C3/M04's own built world: OBJECTIVE11's WAKEUP_ENEMIES puts "
        + "medkestrel_5/6 (authored 11 m apart), medbrigand_3/4/5 in play through the real graph, "
        + "each is flown on its own pilot for 10 s, and since each collides as the one centre probe "
        + "its def chain authors, no centre comes inside another airframe's bounding radius and no "
        + "contact resolves, though the pair's hulls close to touching in their first turn")]
    internal static void CampaignMedusaWake(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ZrdrSet missionZrdr = ctx.MissionZrdr(Chapter, Mission);
        ZrdrSet chapterZrdr = ctx.ChapterZrdr(Chapter);
        TextureSet texturesPath = ctx.ChapterTextures(Chapter);
        ctx.RequireData(missionZrdr, $"{Chapter}/{Mission} zrdr");
        ctx.RequireData(chapterZrdr, $"{Chapter} zrdr");
        ctx.RequireData(texturesPath, $"{Chapter} textures");

        var missions = CampaignSequence.Load(ctx.Zrdr).Where(m =>
            m.ChapterFolder.Equals(Chapter, StringComparison.OrdinalIgnoreCase)
            && m.MissionFolder.Equals(Mission, StringComparison.OrdinalIgnoreCase)).ToList();
        if (missions.Count == 0)
        {
            throw new SuiteSkippedException($"{Chapter}/{Mission} is not in cm_sequence");
        }

        var mission = missions[^1];

        var script = ObjectiveScript.Load(missionZrdr);
        var wake = script.Objectives.FirstOrDefault(o => o.Number == WakeObjective);
        ctx.Check(wake is { BeginDormant: true, WakeupEnemies.Count: > 1 },
            $"OBJECTIVE{WakeObjective} is dormant and wakes a wave: {string.Join(", ", wake?.WakeupEnemies ?? new List<string>())}");
        if (wake == null)
        {
            return;
        }

        var blocks = AiSkills.LoadRoster(missionZrdr);
        var report = new StringBuilder();
        var director = CampaignDirector.Create(script, mission, CampaignProfileDef.NewProfile("Zachary"), null);
        ctx.WithWorld(Chapter, collision: true, Mission, world =>
            Drive(ctx, world, director, blocks, wake.WakeupEnemies, missionZrdr, chapterZrdr, texturesPath, report));
        ctx.WriteArtifact($"test-campaign-medusa-wake-{Chapter}-{Mission}.txt", report.ToString());
    }

    private static void Drive(TestContext ctx, TestWorld world, CampaignDirector director,
        IReadOnlyList<(string Name, List<object?> Fields)> blocks, IReadOnlyList<string> woken,
        ZrdrSet missionZrdr, ZrdrSet chapterZrdr, TextureSet texturesPath, StringBuilder report)
    {
        var textures = new TextureArchive(texturesPath);
        ProjectilePool? pool = null;
        FlightRoster? roster = null;
        FlightController? player = null;
        try
        {
            var live = new ProjectilePool(textures, null, null);
            pool = live;
            ctx.Host.AddChild(live);
            roster = CampaignSquadWakeSuites.Spawner(ctx, ctx.Planes, textures, live);
            var pose = CampaignSquadWakeSuites.PlayerPose(blocks);
            player = CampaignSquadWakeSuites.HumanRig(ctx, ctx.Planes, textures, live, pose.Position, pose.Position + pose.Forward);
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
                Spawn = (plan, pos, look, pilot) => roster!.SpawnAi(CampaignRosterPlan.SpawnFor(plan, pos, look, pilot)),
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

            var rigs = woken.Where(n => director.Roster.ContainsKey(n)).Select(n => (Name: n, Rig: director.Roster[n])).ToList();
            ctx.Same(woken.Count, rigs.Count, $"every name OBJECTIVE{WakeObjective} wakes is a spawned roster aircraft");
            ctx.Check(rigs.All(r => !r.Rig.InPlay), $"the wave is out of play before its wake");

            director.Graph!.Wake(WakeObjective);
            ctx.Check(rigs.All(r => r.Rig.InPlay), $"OBJECTIVE{WakeObjective}'s WAKEUP_ENEMIES puts the whole wave in play");

            // Each airframe's bounding radius about its origin. An AI striker sweeps its def's probes,
            // so a centre outside the other's radius cannot reach its hulls, whatever the attitudes.
            var radius = rigs.ToDictionary(r => r.Name, r => r.Rig.Collider!.Parts
                .SelectMany(p => p.Hull.Points.Select(pt => (p.Local * pt).Length())).Max());
            int[] grazes = new int[rigs.Count];
            for (int i = 0; i < rigs.Count; i++)
            {
                int k = i;
                rigs[i].Rig.GrazeEffectSink = (_, _) => grazes[k]++;
                var r = rigs[i].Rig;
                var at = r.WorldPosition;
                report.AppendLine($"wake: {rigs[i].Name} at ({at.X:0.0},{at.Y:0.0},{at.Z:0.0}) nose {r.NoseDirection} speed {r.WorldVelocity.Length():0.0} m/s radius {radius[rigs[i].Name]:0.00} m span {r.Collider!.Parts.Max(p => Mathf.Abs(p.Local.Origin.X) + p.Hull.Bounds.End.X):0.00} m");
            }

            var minGap = new Dictionary<(int, int), (float Dist, float T)>();
            float minHullGap = float.PositiveInfinity, minHullGapT = 0f;
            for (int step = 0; step <= FlownSeconds * 60; step++)
            {
                if (step > 0)
                {
                    director.Step(StepDt);
                    foreach (var (_, rig) in rigs)
                    {
                        if (rig.InPlay)
                        {
                            rig.SimStep(StepDt);
                        }
                    }
                }

                for (int a = 0; a < rigs.Count; a++)
                {
                    for (int b = a + 1; b < rigs.Count; b++)
                    {
                        float d = rigs[a].Rig.WorldPosition.DistanceTo(rigs[b].Rig.WorldPosition);
                        if (!minGap.TryGetValue((a, b), out var m) || d < m.Dist)
                        {
                            minGap[(a, b)] = (d, step * StepDt);
                        }
                    }
                }

                // Only inside the bounding spheres: the vertex walk is too slow to run every step.
                float hullGap = rigs[0].Rig.WorldPosition.DistanceTo(rigs[1].Rig.WorldPosition)
                    <= radius[rigs[0].Name] + radius[rigs[1].Name]
                    ? HullGap(rigs[0].Rig, rigs[1].Rig) : float.PositiveInfinity;
                if (hullGap < minHullGap)
                {
                    (minHullGap, minHullGapT) = (hullGap, step * StepDt);
                }
                if (step % 15 == 0 && step <= 600)
                {
                    var a0 = rigs[0].Rig;
                    var b0 = rigs[1].Rig;
                    var rel = b0.WorldPosition - a0.WorldPosition;
                    var right = a0.Attitude.X;
                    var fwd = -a0.Attitude.Z;
                    report.AppendLine($"t={step * StepDt:0.00}s {rigs[0].Name}-{rigs[1].Name} {rel.Length():0.00} m "
                        + $"(right {rel.Dot(right):0.00} fwd {rel.Dot(fwd):0.00} up {rel.Dot(a0.Attitude.Y):0.00}) hull gap {hullGap:0.00} m "
                        + $"noses {Mathf.RadToDeg(a0.NoseDirection.AngleTo(b0.NoseDirection)):0.0} deg apart, speeds {a0.WorldVelocity.Length():0.0}/{b0.WorldVelocity.Length():0.0}");
                }
            }

            report.AppendLine($"{rigs[0].Name}-{rigs[1].Name}: closest hull gap {minHullGap:0.00} m at t={minHullGapT:0.00}s");
            int touching = 0;
            foreach (var ((a, b), (dist, t)) in minGap)
            {
                float clear = Mathf.Max(radius[rigs[a].Name], radius[rigs[b].Name]);
                touching += dist <= clear ? 1 : 0;
                report.AppendLine($"pair {rigs[a].Name}-{rigs[b].Name}: closest {dist:0.00} m at t={t:0.00}s, a centre probe reaches a hull only <= {clear:0.00} m");
            }

            for (int i = 0; i < rigs.Count; i++)
            {
                report.AppendLine($"end: {rigs[i].Name} grazes={grazes[i]} crashed={rigs[i].Rig.Crashed}");
            }

            ctx.Check(rigs.All(r => r.Rig.Stats?.CollisionProbes is { } probes && probes.All(p => p == Vector3.Zero)),
                $"every woken airframe collides as its def chain's one centre probe, as the original's AI does");
            ctx.Same(0, touching, $"no woken centre comes inside another airframe's bounding radius over {FlownSeconds} s");
            ctx.Same(0, grazes.Sum(), $"no woken aircraft resolves a contact over {FlownSeconds} s");
            ctx.Check(rigs.All(r => !r.Rig.Crashed), $"no woken aircraft crashes over {FlownSeconds} s");
        }
        finally
        {
            player?.Free();
            var members = new List<FlightController>(roster?.AiAircraft ?? Array.Empty<FlightController>());
            roster?.ClearMembership();
            foreach (var r in members)
            {
                r.Free();
            }

            pool?.Free();
            textures.Dispose();
        }
    }

    // The nearest any hull vertex of one airframe comes to a hull of the other, 0 inside one.
    // It is the collider gap at the sim poses, blind only to an edge-to-edge crossing.
    private static float HullGap(FlightController a, FlightController b)
    {
        float Side(FlightController from, FlightController into)
        {
            var fromPose = new Transform3D(from.Attitude, from.WorldPosition);
            var intoInverse = new Transform3D(into.Attitude, into.WorldPosition).AffineInverse();
            float best = float.PositiveInfinity;
            foreach (var p in from.Collider!.Parts)
            {
                foreach (var pt in p.Hull.Points)
                {
                    var local = intoInverse * (fromPose * (p.Local * pt));
                    foreach (var q in into.Collider!.Parts)
                    {
                        best = Mathf.Min(best, q.Hull.Distance(q.Local.AffineInverse() * local, out _));
                    }
                }
            }

            return best;
        }

        return Mathf.Min(Side(a, b), Side(b, a));
    }
}
