using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Extraction;
using CSVM.Flight.Ai;
using CSVM.Flight.Airframe;
using CSVM.Mech3.Files;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// The maneuver executor, engine-free: program timing on hand-built maneuvers over a default
/// <see cref="PlaneStats"/> model, plus the worked demonstration, a real
/// <see cref="FlightModel"/> on the shipped Bloodhawk stats flying shipped programs (dive,
/// split_s), attitude and altitude asserted before vs after. Playback is pure, so there is no
/// in-engine suite for this: nothing here needs a Node, a clock or the render path.
/// </summary>
public class ManeuverExecutorTests
{
    private const float Dt = 1f / 60f;

    private static ZrdrSet InstallZrdr => TestZrdr.Root;

    [Fact]
    public void TimedStepsAdvanceOnTheirDurationsAndFinish()
    {
        var maneuver = Hand("timed", steps: new[]
        {
            new ManeuverStep(1f, 0f, 0f, 0f, Array.Empty<float>()),
            new ManeuverStep(2f, 0f, 0f, 0f, Array.Empty<float>()),
        });
        var (model, exec) = Launch(maneuver);

        // 60 frames of step 0, 120 of step 1, then Done, the HoldSegments-style clock.
        for (int frame = 0; frame < 60; frame++)
        {
            model.Step(exec.Next(model, Dt), Dt);
            Assert.Equal(0, exec.StepIndex);
        }
        for (int frame = 0; frame < 120; frame++)
        {
            model.Step(exec.Next(model, Dt), Dt);
            Assert.Equal(1, exec.StepIndex);
        }
        Assert.False(exec.Done);
        model.Step(exec.Next(model, Dt), Dt);
        Assert.True(exec.Done);
    }

    [Fact]
    public void AZeroDurationStepAdvancesWhenTheAttitudeIsCaptured()
    {
        // Roll to 60° left bank (zero duration = advance when reached), then hold level 1 s.
        var maneuver = Hand("capture", steps: new[]
        {
            new ManeuverStep(0f, 0f, 0f, 60f, Array.Empty<float>()),
            new ManeuverStep(1f, 0f, 0f, 0f, Array.Empty<float>()),
        });
        var (model, exec) = Launch(maneuver);

        FlyUntil(model, exec, () => exec.StepIndex >= 1, maxSeconds: 5f);
        float bankDeg = Mathf.RadToDeg(Mathf.Asin(Mathf.Clamp(model.Attitude.X.Y, -1f, 1f)));
        Assert.Equal(1, exec.StepIndex);
        Assert.InRange(bankDeg, 60f - 18f - 10f, 90f);
    }

    /// <summary>A step waits for its attitude, whether or not it authors a duration, and drops the
    /// program only at the give-up limit.</summary>
    [Fact]
    public void AStepWaitsForItsAttitudeUntilTheGiveUpLimit()
    {
        foreach (float duration in new[] { 0f, 1f })
        {
            var (model, exec) = Launch(Hand("wait", steps: new[]
            {
                new ManeuverStep(duration, 0f, 0f, 60f, Array.Empty<float>()),
                new ManeuverStep(5f, 0f, 0f, 0f, Array.Empty<float>()),
            }));
            float limit = duration + ManeuverExecutor.GiveUpS;
            float t = 0f;
            for (; t < limit - 0.1f; t += Dt)
                exec.Next(model, Dt); // the model never moves, so the bank is never reached
            Assert.Equal(0, exec.StepIndex);
            for (; t < limit + 0.1f; t += Dt)
                exec.Next(model, Dt);
            Assert.True(exec.Done);
        }
    }

    /// <summary>The steering is the original's: roll the target direction overhead, pull once it is
    /// there, and leave a pure heading error to the rudder. The lever walks toward 180 mph inside
    /// the cruise table's band.</summary>
    [Fact]
    public void TheStickBanksThenPullsAndTheLeverHoldsManeuverSpeed()
    {
        FlightInput First(float pitch, float yaw, float roll, float speed = 70f)
        {
            var (model, exec) = Launch(Hand("s", steps: new[]
            {
                new ManeuverStep(0f, pitch, yaw, roll, Array.Empty<float>()),
            }), speed: speed);
            return exec.Next(model, Dt, throttle: 0.9f);
        }

        var up = First(60f, 0f, 0f);
        Assert.Equal((1f, 0f, 0f), (up.Pitch, up.Yaw, up.Roll));
        var left = First(0f, 90f, 0f);
        Assert.Equal((0f, 1f), (left.Pitch, left.Yaw)); // a pure heading error, however large
        var banked = First(30f, 60f, 0f);
        Assert.Equal((0f, 0f, 1f), (banked.Pitch, banked.Yaw, banked.Roll)); // left and above: bank first
        var bankOnly = First(0f, 0f, -60f);
        Assert.Equal((0f, 0f, -1f), (bankOnly.Pitch, bankOnly.Yaw, bankOnly.Roll));

        Assert.True(up.Throttle > 0.9f);
        Assert.True(First(60f, 0f, 0f, speed: 90f).Throttle < 0.9f);
    }

    /// <summary>A step with stick values of its own flies them for its duration and reads no
    /// attitude. The two corkscrew programs turn past their target that way.</summary>
    [Fact]
    public void AStepWithStickValuesFliesThemForItsDuration()
    {
        var (model, exec) = Launch(Hand("corkscrew", steps: new[]
        {
            new ManeuverStep(1f, 0f, 0f, 90f, new[] { 0.1f, 0f, 0.2f }),
        }));
        var stick = exec.Next(model, Dt, skillFactor: 0.5f);
        Assert.Equal(0.1f * 3.5f * 0.5f, stick.Pitch, 4);
        Assert.Equal(0f, stick.Yaw);
        Assert.Equal(0.2f * 3.5f * 0.5f, stick.Roll, 4);
        for (int frame = 0; frame < 60; frame++)
            exec.Next(model, Dt);
        Assert.True(exec.Done);
    }

    /// <summary>A mirrored program is the same flight seen in a mirror, on a step that mixes all three
    /// axes. The fixed stick values of a corkscrew keep their side, as in the original.</summary>
    [Fact]
    public void AMirroredProgramFliesToTheOtherSideAndKeepsItsStickValues()
    {
        var turn = Hand("turn", new[] { new ManeuverStep(3f, 20f, 70f, 40f, Array.Empty<float>()) });
        var ends = new List<Vector3>();
        foreach (bool mirrored in new[] { false, true })
        {
            var (model, exec) = Launch(turn, aiForcePath: true, mirrored: mirrored);
            FlyUntil(model, exec, () => exec.Done, maxSeconds: 3f);
            ends.Add(model.Position);
        }
        Assert.True(ends[0].X < -20f, $"the authored side is left, flew to {ends[0]}");
        Assert.Equal(-ends[0].X, ends[1].X, 1);
        Assert.Equal(ends[0].Y, ends[1].Y, 1);
        Assert.Equal(ends[0].Z, ends[1].Z, 1);

        var path = ManeuverExecutor.PredictedPath(turn, Vector3.Zero, Basis.Identity)[0];
        var other = ManeuverExecutor.PredictedPath(turn, Vector3.Zero, Basis.Identity, mirrored: true)[0];
        Assert.True((other - new Vector3(-path.X, path.Y, path.Z)).Length() < 0.01f, $"{path} against {other}");

        var corkscrew = Hand("corkscrew", new[] { new ManeuverStep(1f, 0f, 0f, 90f, new[] { 0.1f, 0f, 0.2f }) });
        var (still, stick) = Launch(corkscrew, mirrored: true);
        Assert.True(stick.Next(still, Dt).Roll > 0f);
    }

    /// <summary>How long the shipped programs take a computer pilot's Bloodhawk, against the times a
    /// memory recording of the original gives for that airframe. The band is wide because a program's
    /// length moves with the attitude and speed it starts from.
    /// ⚠ Fly it low. The thin air above the band line halves what any of these can turn.</summary>
    [ExtractedDataTheory]
    [InlineData("roll", 3.0f)]
    [InlineData("barrel_roll", 4.4f)]
    [InlineData("bank_turn", 9.5f)]
    [InlineData("jinking", 11.0f)]
    [InlineData("scissors", 17.3f)]
    [InlineData("rolling_scissors", 26f)]
    public void AShippedProgramTakesABloodhawkAboutAsLongAsInTheOriginal(string name, float originalS)
    {
        var maneuver = Maneuvers.Load(InstallZrdr).Single(m => m.Name == name);
        var (model, exec) = Launch(maneuver, stats: PlaneStats.LoadForAi(InstallZrdr, "player_bhawk"),
            altitude: 400f, speed: 90f, aiForcePath: true);
        int frames = FlyUntil(model, exec, () => exec.Done, maxSeconds: 60f);
        Assert.InRange(frames * Dt, originalS * 0.7f, originalS * 1.15f);
    }

    [Fact]
    public void AStubRefusesToBeFlown()
    {
        var stub = new Maneuver
        {
            Name = "stub",
            Difficulty = 99,
            Steps = Array.Empty<ManeuverStep>(),
        };
        Assert.Throws<ArgumentException>(() => new ManeuverExecutor(stub));
    }

    [Fact]
    public void PlaybackIsDeterministicOnAFixedDt()
    {
        float[] Run()
        {
            var maneuver = Hand("det", steps: new[]
            {
                new ManeuverStep(0f, 0f, 45f, 0f, Array.Empty<float>()),
                new ManeuverStep(2f, 20f, 45f, 0f, Array.Empty<float>()),
            });
            var (model, exec) = Launch(maneuver);
            for (int frame = 0; frame < 600; frame++)
                model.Step(exec.Next(model, Dt), Dt);
            return new[] { model.Position.X, model.Position.Y, model.Position.Z, model.Speed };
        }

        Assert.Equal(Run(), Run());
    }

    // ---- The worked demonstration on shipped data -----------------------------------------------

    [ExtractedDataFact]
    public void TheShippedDiveFliesABloodhawkSixtyDegreesDownhill()
    {
        var dive = Maneuvers.Load(InstallZrdr).Single(m => m.Name == "dive");
        var (model, exec) = Launch(dive, stats: PlaneStats.LoadForAi(InstallZrdr, "player_bhawk"),
            altitude: 1500f, speed: 80f, aiForcePath: true);

        FlyUntil(model, exec, () => exec.Done, maxSeconds: 10f);

        // One step: [4 s, −60° pitch]. The nose must actually get near −60 and the altitude must
        // fall by a real dive's worth. A straight 60° line at 80 m/s gives 277 m. The capture takes
        // over a second of the 4 and the flight path trails the nose, so the loss is well under it.
        float noseDeg = Mathf.RadToDeg(Mathf.Asin(Mathf.Clamp((-model.Attitude.Z).Y, -1f, 1f)));
        Assert.True(noseDeg < -40f, $"dive ended nose at {noseDeg:0.0}°, wanted well below -40°");
        Assert.True(model.Position.Y < 1500f - 120f,
            $"dive lost only {1500f - model.Position.Y:0.0} m of altitude");
        Assert.True(model.Speed > 80f, $"a 60° dive should gain speed, ended at {model.Speed:0.0} m/s");
    }

    [ExtractedDataFact]
    public void TheShippedSplitSReversesTheHeadingAndEndsLower()
    {
        var splitS = Maneuvers.Load(InstallZrdr).Single(m => m.Name == "split_s");
        var (model, exec) = Launch(splitS, stats: PlaneStats.Load(InstallZrdr, "player_bhawk"),
            altitude: 1500f, speed: 100f);

        FlyUntil(model, exec, () => exec.Done, maxSeconds: 40f);

        // Tolerance is wide: the waypoints pass through the vertical, where the tracking law
        // leans on the zero-duration timeout. The claim is "recognisably a split-S".
        float headingDeg = AiPilot.HeadingDegOf(-model.Attitude.Z);
        float turned = Mathf.Abs(Mathf.Wrap(headingDeg - 0f, -180f, 180f));
        Assert.True(turned > 120f, $"split_s ended only {turned:0.0}° off the entry heading");
        Assert.True(model.Position.Y < 1500f, $"split_s ended higher than it began ({model.Position.Y:0.0} m)");
    }

    [ExtractedDataFact]
    public void ThePredictedPathChainsOneStepReachPerProgramStep()
    {
        var splitS = Maneuvers.Load(InstallZrdr).Single(m => m.Name == "split_s");
        var path = ManeuverExecutor.PredictedPath(splitS, new Vector3(0f, 1500f, 0f), Basis.Identity);

        // Level, straight down, then two reversals: one step lower and one step back down the
        // entry heading, which is what the selection-time altitude veto reads.
        Assert.Equal(splitS.Steps.Count, path.Length);
        float reach = ManeuverExecutor.PredictedStepM;
        Assert.Equal(1500f - reach, path[^1].Y, 2);
        Assert.Equal(reach, path[^1].Z, 2);
        Assert.Equal(0f, path[^1].X, 2);
    }

    private static Maneuver Hand(string name, IReadOnlyList<ManeuverStep> steps) => new()
    {
        Name = name,
        Difficulty = 1,
        Steps = steps,
    };

    private static (FlightModel Model, ManeuverExecutor Exec) Launch(
        Maneuver maneuver, PlaneStats? stats = null, float altitude = 800f, float speed = 80f,
        bool aiForcePath = false, bool mirrored = false)
    {
        var model = new FlightModel(stats ?? new PlaneStats(), aiForcePath);
        model.Reset(new Vector3(0f, altitude, 0f), Basis.Identity, speed, 0.85f);
        return (model, new ManeuverExecutor(maneuver, mirrored));
    }

    private static int FlyUntil(FlightModel model, ManeuverExecutor exec, Func<bool> stop, float maxSeconds)
    {
        int frames = 0;
        while (!stop() && frames * Dt < maxSeconds)
        {
            model.Step(exec.Next(model, Dt), Dt);
            frames++;
        }
        return frames;
    }
}
