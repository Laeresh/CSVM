using System;
using System.IO;
using System.Linq;
using CSVM.Extraction;
using CSVM.Flight.Ai;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Files;
using CSVM.Session.Roster;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>What an AI aeroplane takes from its model's stored boxes. One is the height it stands over its
/// path's points, on the three airframes the campaign parks for take-off. The other is the sphere its
/// attackers' rounds are judged on. The take-off rolls C2/M02 authors are flown too.</summary>
public class RideHeightTests
{
    private static readonly Lazy<GameZ> Planes = new(() =>
        GameZ.Load(SessionPaths.PreferUnzipped(Path.Combine(TestData.ExtractedRoot!, "planes.zip"))));

    private static readonly Lazy<GameZ> Hollywood = new(() =>
        GameZ.Load(SessionPaths.ChapterGamez(TestData.ExtractedRoot!, "C2")));

    [ExtractedDataTheory]
    [InlineData("player_peacemaker", 1.919f)]
    [InlineData("player_autogyro", 1.508f)]
    [InlineData("player_pfighter", 1.996f)]
    public void AParkedAircraftStandsAtHalfItsAiModelsStoredBox(string plane, float expected) =>
        Assert.Equal(expected, AiFlightAssembler.AiModelBoxesOf(Planes.Value, plane).RideHeight, 0.001f);

    // The radii in level flight, read the original's way (docs/org/aiPilot/aiWeapons.md).
    [ExtractedDataTheory]
    [InlineData("player_autogyro", 4.89f)]
    [InlineData("player_fury", 6.83f)]
    [InlineData("player_brigand", 6.86f)]
    [InlineData("player_pfighter", 7.43f)]
    [InlineData("player_bhawk", 7.90f)]
    [InlineData("player_avenger", 9.27f)]
    [InlineData("player_kestrel", 10.04f)]
    [InlineData("player_peacemaker", 10.11f)]
    [InlineData("player_fbrand", 11.68f)]
    [InlineData("player_warhawk", 12.57f)]
    [InlineData("player_balmoral", 16.27f)]
    public void AComputerPilotsRoundsAreJudgedOnItsAiModelsHealthyBox(string plane, float expected) =>
        Assert.Equal(expected, Mathf.Sqrt(AiGunner.SphereRadiusSquared(AiFlightAssembler.AiModelBoxesOf(Planes.Value, plane).SphereHalfBox, Basis.Identity)), 0.02f);

    [ExtractedDataFact]
    public void ANodeWithNoAiAirframeStandsOnThePoints() =>
        Assert.Equal(0f, AiFlightAssembler.AiModelBoxesOf(Planes.Value, "patrolboat").RideHeight);

    // C2/M02's roster: devastator_1 on pp1, secgyro_1 to _4 on pp3 to pp6. The Devastator's path is
    // one short leg, so it has no level taxi to judge.
    [ExtractedDataTheory]
    [InlineData("pp1", "player_pfighter")]
    [InlineData("pp3", "player_autogyro")]
    [InlineData("pp4", "player_autogyro")]
    [InlineData("pp5", "player_autogyro")]
    [InlineData("pp6", "player_autogyro")]
    public void AParkedAircraftRollsAtItsRideHeightAndLiftsOff(string path, string plane)
    {
        var world = Hollywood.Value;
        var points = world.ChildrenOf(world.FindByName(path + ScriptedPath.RootSuffix)!)
            .OrderBy(n => n.Name, StringComparer.Ordinal).Select(n => world.WorldTransformOf(n).Origin).ToList();
        float ride = AiFlightAssembler.AiModelBoxesOf(Planes.Value, plane).RideHeight;
        float parked = points[0].Y + ride;
        var leg = points[1] - points[0];
        var run = new PathFollower(points, points[0] + (Vector3.Up * ride), Mathf.Atan2(-leg.X, -leg.Z))
        {
            RideHeight = ride,
            Frozen = false,
        };

        for (int i = 0; i < 60 * 120 && run.Following; i++)
        {
            bool taxiing = !run.OnFinalLeg;
            run.Step(1f / 60f);
            Assert.InRange(run.Position.Y, parked - 0.05f, taxiing ? parked + 0.05f : float.MaxValue);
        }

        Assert.False(run.Following);
        Assert.True(run.Position.Y > parked + 40f, $"handed off {run.Position.Y - parked:0.0} m up");
        Assert.True(run.HandoffVelocity.Y > PathFollower.HandoffUpwardSpeed + 1f, $"handed off at {run.HandoffVelocity} m/s");
    }
}
