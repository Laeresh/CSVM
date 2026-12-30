using System.Collections.Generic;
using System.Linq;
using System.Text;
using CSVM.Mech3.Files;

namespace CSVM.Testing;

/// <summary>A destructible's death is one start of one instance. CM18's cargo-zeppelin main gun
/// `cg1zmaingun5` authors an all-instant DAMAGE_SEQUENCE beside a 30 s death sequence,
/// `destroy_maingun`, the array's one sequence. The death runs that sequence on one instance, and
/// the damage record is stepped by the hit alone, never by the start.</summary>
internal static class DeathSequenceInstanceSuites
{
    private const float Tick = 1f / 30f;
    private const string Gun = "cg1zmaingun5";
    private const string Death = "destroy_maingun";

    [Suite("anim-death-one-instance",
        "a destructible's death starts its definition once: CM18's cg1zmaingun5 starts one instance at its kill, its lethal hit steps the DAMAGE_SEQUENCE record once and the start not at all, the instance stays live through destroy_maingun, the array's 30 s Initial sequence, every one of its events is dispatched once, and the definition ends once, after its last event")]
    internal static void DeathSequenceInstance(TestContext ctx)
    {
        var report = new StringBuilder();
        ctx.WithWorld("C4", collision: false, mission: "M03", world =>
        {
            var runtime = world.Runtime;
            var gun = runtime.Destructibles.All.FirstOrDefault(i => i.Def.AnimName == Gun);
            var death = gun?.Def.ArraySequences.LastOrDefault();
            ctx.Check(death is { Name: Death, OnCallOnly: false, Events.Count: > 0 },
                $"C4/M03 registers '{Gun}' with '{Death}' as its array's last, Initial sequence");
            if (gun == null || death == null)
            {
                return;
            }
            float deathRun = death.Events.Sum(e => e.StartTime);
            ctx.Check(deathRun > 30f, $"'{Death}' runs past 30 s ({deathRun:0.00} s authored)");

            int starts = 0, finishes = 0, damageCalls = 0;
            float t = 0f, endedAt = -1f;
            var deathEvents = new List<int>();
            var savedStart = runtime.OnInstanceStarted;
            var savedFinish = runtime.OnInstanceFinished;
            try
            {
                runtime.OnInstanceStarted = (d, _) => starts += d == gun.Def ? 1 : 0;
                runtime.OnInstanceFinished = (d, _) =>
                {
                    if (d == gun.Def)
                    {
                        finishes++;
                        endedAt = t;
                    }
                };
                runtime.OnEventDispatched = d =>
                {
                    if (d.Def != gun.Def)
                    {
                        return;
                    }
                    if (d.Sequence == death.Name)
                    {
                        deathEvents.Add(d.EventIndex);
                    }
                    else if (d.Sequence == AnimDefinition.DamageSequenceName && d.EventKind == "CallAnimation")
                    {
                        damageCalls++;
                    }
                };
                ctx.Check(runtime.DamageAt(gun.DamageNode, gun.MaxHealth + 1f), $"a lethal hit kills '{Gun}'");
                ctx.Same(1, starts, $"the kill starts '{Gun}' once");
                ctx.Same(1, damageCalls, $"the lethal hit dispatches one DAMAGE_SEQUENCE stage call, and the start none");
                ctx.Same(0, finishes, $"…and nothing ends it during its t=0 burst");
                ctx.Same(2, runtime.AnimStateOf(Gun), $"'{Gun}' is running after the burst");
                for (int i = 0; i < (int)((deathRun + 2f) / Tick); i++)
                {
                    runtime.Advance(Tick);
                    t += Tick;
                }
            }
            finally
            {
                runtime.OnInstanceStarted = savedStart;
                runtime.OnInstanceFinished = savedFinish;
                runtime.OnEventDispatched = null;
            }
            report.AppendLine($"{Gun}: starts {starts}, damage calls {damageCalls}, finishes {finishes} (last at {endedAt:0.00} s), {Death} events {deathEvents.Count} of {death.Events.Count}");
            ctx.Same(1, starts, $"'{Gun}' started once across its whole death");
            ctx.Same(death.Events.Count, deathEvents.Distinct().Count(), $"every '{Death}' event is dispatched");
            ctx.Same(deathEvents.Count, deathEvents.Distinct().Count(), $"…each once");
            ctx.Same(1, finishes, $"'{Gun}' ends once");
            ctx.Check(endedAt >= deathRun - Tick, $"…after '{Death}''s last event ({endedAt:0.00} s, authored {deathRun:0.00} s)");
        });
        ctx.WriteArtifact("test-death-sequence-instance.txt", report.ToString());
    }
}
