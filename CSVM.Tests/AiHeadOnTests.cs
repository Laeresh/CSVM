using CSVM.Flight.Ai;
using CSVM.Flight.Airframe;
using CSVM.Mech3;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>How a pursuing pilot passes its quarry. Covered are the decoded break-off in front of
/// a human, the standoff behind a crossing one, and the remake-only late break on <c>dare_devil</c>.
/// The flown cases run <see cref="AiPilot.OrderFor"/> through the real law and flight model.</summary>
public class AiHeadOnTests
{
    private const float Dt = 1f / 60f;
    private const float Cone = 71.7f;

    private static readonly Vector3 Nose = new(0f, 0f, -1f);

    [Fact]
    public void TheBreakOffAimsAheadOfThePlayersNoseAndPastThePilotInsideAMerge()
    {
        var far = AiPilot.OrderFor(new Vector3(0f, 0f, -900f), new Vector3(0f, 0f, 80f), Quarry(80f), Cone, true, 0f);
        Assert.True(far.BreaksOff);
        Assert.False(far.GunLead);
        Assert.Equal(-AiControlLaw.LeadOffsetFor(80f), far.Aim.Z, 2);

        // Inside the merge the aim lies behind the pilot, which is what turns it away.
        var near = AiPilot.OrderFor(new Vector3(0f, 0f, -300f), new Vector3(0f, 0f, 80f), Quarry(80f), Cone, true, 0f);
        Assert.Equal(-500f, near.Aim.Z, 2);
        Assert.Equal(-31.292799f, near.AimVelocity.Z, 3);
    }

    [Fact]
    public void ACrossingQuarryIsChasedAtAPointBehindItsTail()
    {
        var order = AiPilot.OrderFor(new Vector3(900f, 0f, 0f), new Vector3(-80f, 0f, 0f), Quarry(80f), 50f, false, 3f);
        Assert.Equal(AiControlLaw.LeadOffsetFor(80f), order.Aim.Z, 2);
        Assert.False(order.GunLead);
    }

    [Fact]
    public void OnlyTheTailAspectIsRefusedTheBreakOff()
    {
        Assert.True(AiPilot.IsOnTail(new Vector3(0f, 0f, -300f), Nose, Cone));
        Assert.False(AiPilot.IsOnTail(new Vector3(0f, 0f, 300f), Nose, Cone));
        Assert.False(AiPilot.IsOnTail(new Vector3(300f, 0f, 0f), Nose, Cone));
    }

    [Fact]
    public void OneAttackerPerStepHoldsThePlayersBreakOff()
    {
        var turn = new BreakOffTurn();
        object first = new(), second = new();
        Assert.True(turn.TryTake(first));
        Assert.True(turn.TryTake(first));
        Assert.False(turn.TryTake(second));
        turn.Clear();
        Assert.True(turn.TryTake(second));
    }

    [Fact]
    public void ABolderPilotHoldsTheLineLonger()
    {
        Assert.Equal(AiPilot.HeadOnBreakTimidS, AiPilot.HeadOnBreakTimeFor(0f));
        Assert.Equal(AiPilot.HeadOnBreakBoldS, AiPilot.HeadOnBreakTimeFor(9f));
        Assert.True(AiPilot.HeadOnBreakTimeFor(3f) > AiPilot.HeadOnBreakTimeFor(6f));
    }

    [Fact]
    public void ATailChaseNeverTakesTheLateBreak()
    {
        var pos = new Vector3(0f, 0f, 150f);
        var chase = new Vector3(0f, 0f, -120f);
        Assert.Equal(AiPilot.OrderFor(pos, chase, Quarry(60f), Cone, false, 0f),
            AiPilot.OrderFor(pos, chase, Quarry(60f), Cone, false, 3f));
    }

    // Dead-on and offset starts against a quarry that holds its course. 15 m between centres is a
    // collision of two fighters.
    [ExtractedDataFact]
    public void AHeadOnPassMissesAQuarryThatHoldsItsCourseAndStillBringsTheGunsToBear()
    {
        var stats = PlaneStats.Load(TestZrdr.Root, "player_bhawk");
        float breakTime = AiPilot.HeadOnBreakTimeFor(5f);
        foreach (bool baits in new[] { false, true })
        {
            int hitsWithout = 0;
            float guns = 0f;
            foreach (float x in new[] { -60f, -20f, 0f, 20f, 60f })
            {
                foreach (float y in new[] { -60f, 0f, 60f })
                {
                    foreach (float speed in new[] { 60f, 80f, 100f })
                    {
                        var start = new Vector3(x, 800f + y, -1400f);
                        hitsWithout += Pass(stats, start, speed, baits, 0f).ClosestM < 15f ? 1 : 0;
                        var (closest, gunS) = Pass(stats, start, speed, baits, breakTime);
                        Assert.True(closest > 15f, $"baits={baits} from {start} at {speed} m/s passed {closest} m off");
                        guns += gunS;
                    }
                }
            }
            Assert.True(baits || hitsWithout > 0, "the sweep holds no collision for the late break to prevent");
            Assert.True(guns > 0f, $"baits={baits}: no pass brought the guns to bear");
        }
    }

    private static PursuitQuarry Quarry(float speed, Vector3 at = default) => new()
    {
        Position = at,
        Velocity = Nose * speed,
        Nose = Nose,
        IsAircraft = true,
        IsHumanPiloted = true,
    };

    private static (float ClosestM, float GunS) Pass(PlaneStats stats, Vector3 start, float speed, bool baits, float breakTime)
    {
        var model = new FlightModel(stats);
        var at = new Vector3(0f, 800f, 0f);
        model.Reset(start, Basis.LookingAt(at - start, Vector3.Up), speed, 0.85f);
        float lever = 0.85f, closest = float.MaxValue, guns = 0f;
        for (int i = 0; i < 1800; i++)
        {
            var quarry = Quarry(80f, at);
            var to = at - model.Position;
            closest = Mathf.Min(closest, to.Length());
            if (to.Dot(Nose) > 0f)
                break;
            if (to.Length() < 600f && (-model.Attitude.Z).Dot(to.Normalized()) > 0.996f)
                guns += Dt;
            var order = AiPilot.OrderFor(model.Position, model.VelocityDir * model.Speed, quarry, Cone,
                baits && !AiPilot.IsOnTail(to, Nose, Cone), breakTime);
            var input = AiControlLaw.Steer(model, order.Aim, order.AimVelocity,
                order.BreaksOff ? AiLawParams.Cruise : AiLawParams.Engaged, lever, Dt,
                engaged: !order.BreaksOff, gunLead: order.GunLead);
            lever = input.Throttle;
            model.Step(input, Dt);
            at += quarry.Velocity * Dt;
        }
        return (closest, guns);
    }
}
