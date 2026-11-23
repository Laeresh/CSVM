using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using Xunit;

namespace CSVM.Tests;

/// <summary>The career's flight check order: fit planes only and slug free. Specialist rounds and
/// rockets load only as full loads the hold covers (decisions 19, 28 and 36).</summary>
public class SortieOrderTests
{
    // Every gun weapon a cluster of 200, every rocket a rack of 4: a single mount carries 100.
    private static int Cluster(string weapon) => weapon == "wep_06" || weapon == "wep_09" ? 4 : weapon.StartsWith("wep_") ? 200 : 0;

    [Fact]
    public void SlugIsFreeAndLoadsFullFromAnEmptyHold()
    {
        var career = Career();

        var order = SortieOrder.Create(career, new[] { SeatPick.Slug(0), SeatPick.Slug(1) }, Cluster, out string? refusal);

        Assert.Null(refusal);
        Assert.Equal(1, order!.Wingmen);
        var gun = order.Seats[0].Guns[0]!.Value;
        Assert.Equal(new GunLoad(new AmmoLine(2, AmmoKind.Slug), 100), gun);
        Assert.Null(order.Seats[0].Guns[2]);
        Assert.Empty(career.Hold.Rounds);
    }

    [Fact]
    public void ASpecialistRoundLoadsOnlyAsAFullLoadTheHoldCovers()
    {
        var career = Career();
        var ap = new AmmoLine(2, AmmoKind.ArmourPiercing);
        career.Hold.AddRounds(ap, 99);

        Assert.Null(SortieOrder.Create(career, new[] { Pick(0, AmmoKind.ArmourPiercing) }, Cluster, out string? partial));
        Assert.NotNull(partial);

        career.Hold.AddRounds(ap, 1);
        var order = SortieOrder.Create(career, new[] { Pick(0, AmmoKind.ArmourPiercing) }, Cluster, out _);
        Assert.Equal(new GunLoad(ap, 100), order!.Seats[0].Guns[0]);
        Assert.Equal(100, career.Hold.RoundsOf(ap));
    }

    [Fact]
    public void TwoSeatsNeverClaimMoreThanTheHoldHolds()
    {
        var career = Career(Warhawk("A"), Warhawk("B"));
        var ap = new AmmoLine(2, AmmoKind.ArmourPiercing);
        career.Hold.AddRounds(ap, 150);

        Assert.Null(SortieOrder.Create(career, new[] { Pick(0, AmmoKind.ArmourPiercing), Pick(1, AmmoKind.ArmourPiercing) }, Cluster, out _));
        var order = SortieOrder.Create(career, new[] { Pick(0, AmmoKind.ArmourPiercing), SeatPick.Slug(1) }, Cluster, out _);
        Assert.NotNull(order);
        int claimed = order!.Seats.SelectMany(s => s.Guns).OfType<GunLoad>().Where(g => g.Line == ap).Sum(g => g.Rounds);
        Assert.True(claimed <= career.Hold.RoundsOf(ap));
    }

    [Fact]
    public void ARocketLoadsOnlyAsAFullRackOnAPylonThePlaneHas()
    {
        var career = Career();
        career.Hold.AddRockets("wep_06", 3);
        var rocket = SeatPick.Slug(0) with { Pylons = new string?[] { "wep_06", null, null, null, null, null, null, null } };

        Assert.Null(SortieOrder.Create(career, new[] { rocket }, Cluster, out _));
        career.Hold.AddRockets("wep_06", 1);
        Assert.Equal(new RocketLoad("wep_06", 4), SortieOrder.Create(career, new[] { rocket }, Cluster, out _)!.Seats[0].Pylons[0]);

        // The Warhawk carries two pylons a wing, so cell 2 is not there.
        career.Hold.AddRockets("wep_06", 4);
        var missing = SeatPick.Slug(0) with { Pylons = new string?[] { null, null, "wep_06", null, null, null, null, null } };
        Assert.Null(SortieOrder.Create(career, new[] { missing }, Cluster, out _));
    }

    [Fact]
    public void GroundedDuplicatedOrTooManySeatsAndNoContractAreRefused()
    {
        var career = Career(Warhawk("A"), Warhawk("B"), Warhawk("C"), Warhawk("D"), Warhawk("E"));
        career.Planes[1].DamagedParts = PlaneParts.Engine;

        Assert.Null(SortieOrder.Create(career, new[] { SeatPick.Slug(0), SeatPick.Slug(1) }, Cluster, out string? grounded));
        Assert.Contains("grounded", grounded);
        Assert.Null(SortieOrder.Create(career, new[] { SeatPick.Slug(0), SeatPick.Slug(0) }, Cluster, out _));
        Assert.Null(SortieOrder.Create(career, Enumerable.Range(0, 5).Select(SeatPick.Slug).ToList(), Cluster, out _));
        Assert.NotNull(SortieOrder.Create(career, new[] { 0, 2, 3, 4 }.Select(SeatPick.Slug).ToList(), Cluster, out _));

        career.AbandonContract();
        Assert.Null(SortieOrder.Create(career, new[] { SeatPick.Slug(0) }, Cluster, out _));
    }

    [Fact]
    public void ASeatsLoadsReadAsTheFitALaunchSeatCarries()
    {
        var career = Career();
        career.Hold.AddRounds(new AmmoLine(2, AmmoKind.ArmourPiercing), 100);
        career.Hold.AddRockets("wep_06", 4);
        var pick = Pick(0, AmmoKind.ArmourPiercing) with { Pylons = new string?[] { null, "wep_06", null, null, null, null, null, null } };

        var fit = SortieOrder.Create(career, new[] { pick }, Cluster, out _)!.Seats[0].Fit();

        Assert.Equal("ap", fit.GunAmmoFor(1));
        Assert.Equal("slug", fit.GunAmmoFor(2));
        Assert.Null(fit.GunAmmoFor(3));
        Assert.Equal("wep_06", fit.WingCellFor(1));
        Assert.Equal(CSVM.Flight.Weapons.LoadoutChoice.None, fit.WingCellFor(0));
    }

    [Fact]
    public void AnUnknownWeaponCannotBeShownCovered()
    {
        var career = Career();
        career.Hold.AddRounds(new AmmoLine(2, AmmoKind.Magnesium), 1000);

        Assert.Null(SortieOrder.Create(career, new[] { Pick(0, AmmoKind.Magnesium) }, _ => 0, out _));
        Assert.NotNull(SortieOrder.Create(career, new[] { SeatPick.Slug(0) }, _ => 0, out _));
    }

    private static SeatPick Pick(int plane, AmmoKind first) =>
        SeatPick.Slug(plane) with { Guns = new[] { first, AmmoKind.Slug, AmmoKind.Slug, AmmoKind.Slug } };

    private static CareerState Career(params CustomPlaneDef[] planes)
    {
        var career = CareerState.New("Order Gang", 7, planes.Length > 0 ? planes : new[] { Warhawk("A"), Warhawk("B") });
        career.Accept(career.Board.Offers[0].Id);
        return career;
    }

    // Two single .50s in groups 1 and 2, two pylons a wing.
    private static CustomPlaneDef Warhawk(string name)
    {
        var def = new CustomPlaneDef { Name = name, Airframe = 10, Engine = 1, ArmourNose = 4, ArmourTail = 4, ArmourLeftWing = 4, ArmourRightWing = 4, LeftHardpoints = 2, RightHardpoints = 2 };
        def.Guns[0] = new GunChoice(2, false);
        def.Guns[1] = new GunChoice(2, false);
        return def;
    }
}
