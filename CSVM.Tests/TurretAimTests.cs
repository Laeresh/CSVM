using CSVM.Flight.Weapons;
using CSVM.Mech3;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// Where a turret points (FUN_004ab550, docs/formats/turrets.md "Aiming"). A CANNON weapon is led. Any other aims at
/// the target's own position, and is never held for want of an intercept.
/// </summary>
[Trait("Tier", "Quick")]
public class TurretAimTests
{
    private static readonly Vector3 Muzzle = new(10f, 20f, 30f);
    private static readonly Vector3 Target = Muzzle + new Vector3(0f, 0f, -400f);
    private static readonly Vector3 Crossing = new(100f, 0f, 0f);

    [Fact]
    public void CannonAimsWhereACrossingTargetWillBe()
    {
        var aim = TurretController.AimAt(Round(cannon: true), Muzzle, Target, Crossing, out bool solved, out float flight);
        Assert.True(solved);
        var meets = Target + (Crossing * flight);
        Assert.True(flight > 0.9f);
        Assert.True((Muzzle + (aim * 400f * flight)).DistanceTo(meets) < 0.1f);
        Assert.True(aim.X > 0.2f);
    }

    [Fact]
    public void RocketAimsAtACrossingTargetsOwnPosition()
    {
        var aim = TurretController.AimAt(Round(cannon: false), Muzzle, Target, Crossing, out bool solved, out _);
        Assert.True(solved);
        Assert.True(aim.DistanceTo(Vector3.Forward) < 1e-5f);
    }

    [Fact]
    public void ATargetTooFastToInterceptHoldsTheCannonAndNotTheRocket()
    {
        var outrun = new Vector3(0f, 0f, -900f);
        var held = TurretController.AimAt(Round(cannon: true), Muzzle, Target, outrun, out bool cannonSolved, out _);
        var fired = TurretController.AimAt(Round(cannon: false), Muzzle, Target, outrun, out bool rocketSolved, out _);
        Assert.False(cannonSolved);
        Assert.True(rocketSolved);
        Assert.True(held.DistanceTo(Vector3.Forward) < 1e-5f);
        Assert.True(fired.DistanceTo(Vector3.Forward) < 1e-5f);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ATargetOnTheMuzzleGivesNoAim(bool cannon) =>
        Assert.Equal(Vector3.Zero, TurretController.AimAt(Round(cannon), Muzzle, Muzzle, Crossing, out _, out _));

    private static WeaponDef Round(bool cannon) => new() { Velocity = 400f, IsCannon = cannon };
}
