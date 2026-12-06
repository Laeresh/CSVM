using System.Collections.Generic;
using System.Linq;
using System.Text;
using CSVM.Mech3;

namespace CSVM.Testing;

/// <summary>A destructible's death is one start of one instance. CM18's cargo-zeppelin main gun
/// `cg1zmaingun5` authors an all-instant DAMAGE_SEQUENCE beside a destruction slot that runs 30 s.
/// The slot rides the death's own instance, so the t=0 burst does not end the definition and no
/// second start follows it.</summary>
internal static class DeathSlotInstanceSuites
{
    private const float Tick = 1f / 30f;
    private const string Gun = "cg1zmaingun5";

    [Suite("anim-death-slot-instance",
        "a destructible's death starts its definition once: CM18's cg1zmaingun5, whose DAMAGE_SEQUENCE is all instant and whose destruction slot runs 30 s, starts one instance at its kill, that instance stays live through the slot, every slot event is dispatched once, and the definition ends once, after the slot's last event")]
    internal static void DeathSlotInstance(TestContext ctx)
    {
        var report = new StringBuilder();
        ctx.WithWorld("C4", collision: false, mission: "M03", world =>
        {
            var runtime = world.Runtime;
            var gun = runtime.Destructibles.All.FirstOrDefault(i => i.Def.AnimName == Gun);
            ctx.Check(gun != null && gun.Def.DeathSlot is { Events.Count: > 0 },
                $"C4/M03 registers '{Gun}' with a destruction slot");
            if (gun?.Def.DeathSlot is not { } slot)
            {
                return;
            }
            float slotRun = slot.Events.Sum(e => e.StartTime);
            ctx.Check(slotRun > 30f, $"the slot runs past 30 s ({slotRun:0.00} s authored)");

            int starts = 0, finishes = 0;
            float t = 0f, endedAt = -1f;
            var slotEvents = new List<int>();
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
                    if (d.Def == gun.Def && d.Sequence == slot.Name)
                    {
                        slotEvents.Add(d.EventIndex);
                    }
                };
                ctx.Check(runtime.DamageAt(gun.DamageNode, gun.MaxHealth + 1f), $"a lethal hit kills '{Gun}'");
                ctx.Same(1, starts, $"the kill starts '{Gun}' once");
                ctx.Same(0, finishes, $"…and nothing ends it during its t=0 burst");
                ctx.Same(2, runtime.AnimStateOf(Gun), $"'{Gun}' is running after the burst");
                for (int i = 0; i < (int)((slotRun + 2f) / Tick); i++)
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
            report.AppendLine($"{Gun}: starts {starts}, finishes {finishes} (last at {endedAt:0.00} s), slot events {slotEvents.Count} of {slot.Events.Count}");
            ctx.Same(1, starts, $"'{Gun}' started once across its whole death");
            ctx.Same(slot.Events.Count, slotEvents.Distinct().Count(), $"every slot event is dispatched");
            ctx.Same(slotEvents.Count, slotEvents.Distinct().Count(), $"…each once");
            ctx.Same(1, finishes, $"'{Gun}' ends once");
            ctx.Check(endedAt >= slotRun - Tick, $"…after the slot's last event ({endedAt:0.00} s, slot {slotRun:0.00} s)");
        });
        ctx.WriteArtifact("test-death-slot-instance.txt", report.ToString());
    }
}
