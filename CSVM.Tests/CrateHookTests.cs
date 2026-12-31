using System.Linq;
using CSVM.Session.Career;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>D31's crate hook, engine-free: the rope-ladder pickup's rule scaled to a crate and the crate's cargo. A hooked
/// crate goes into the hold with no pay of its own.</summary>
public class CrateHookTests
{
    private static readonly CareerTunes Tunes = CareerTunes.Default;
    private static readonly Vector3 Sensor = new(100f, 15f, -40f);

    [Fact]
    public void TheHook_ComesOut_ForALevelPlane_NearTheSensor()
    {
        Assert.True(CrateHook.HookWanted(Sensor + new Vector3(Tunes.Sortie.CrateHookOutRadius - 1f, 0f, 0f), Basis.Identity, Sensor, Tunes));
        Assert.False(CrateHook.HookWanted(Sensor + new Vector3(Tunes.Sortie.CrateHookOutRadius + 1f, 0f, 0f), Basis.Identity, Sensor, Tunes));
        Assert.False(CrateHook.HookWanted(Sensor, Banked(50f), Sensor, Tunes));
    }

    [Fact]
    public void APlane_HooksTheCrate_OnlyLevel_InsideTheSensor_WithTheHookOut()
    {
        var inside = Sensor + new Vector3(0f, Tunes.Sortie.CrateSensorRadius - 1f, 0f);
        var outside = Sensor + new Vector3(0f, Tunes.Sortie.CrateSensorRadius + 1f, 0f);
        Assert.True(CrateHook.Hooks(true, inside, Basis.Identity, Sensor, Tunes));
        Assert.True(CrateHook.Hooks(true, inside, Banked(40f), Sensor, Tunes));
        Assert.False(CrateHook.Hooks(false, inside, Basis.Identity, Sensor, Tunes));
        Assert.False(CrateHook.Hooks(true, outside, Basis.Identity, Sensor, Tunes));
        Assert.False(CrateHook.Hooks(true, inside, Banked(50f), Sensor, Tunes));
        Assert.False(CrateHook.Hooks(true, inside, Banked(180f), Sensor, Tunes));
    }

    [Fact]
    public void TheCrate_IsOneCrateOfOneGoods_PureInTheContractSeed_OnItsOwnStream()
    {
        var cargo = CrateHook.Cargo(35);
        Assert.Equal(1, Assert.Single(cargo).Value);
        Assert.Equal(cargo, CrateHook.Cargo(35));
        Assert.True(Enumerable.Range(0, 200).Select(s => CrateHook.Cargo((ulong)s).Keys.Single()).Distinct().Count() > 1);
    }

    [Fact]
    public void AHookedCrate_GoesIntoTheHold_AndPaysNothingOfItsOwn()
    {
        int Paid(SortieResult result, out CareerState state)
        {
            state = CareerState.New("Crate Gang", 7, new[] { new Flight.Hangar.CustomPlaneDef { Name = "Crate Plane", Airframe = 5, Engine = 1 } }, Tunes);
            int before = state.Ledger.Cash;
            state.Jobs.Accept(state.Voyage.Board.Offers[0].Id);
            state.CompleteSortie(result);
            return state.Ledger.Cash - before;
        }

        int bare = Paid(new SortieResult { PrimaryMet = true }, out var without);
        int hooked = Paid(new SortieResult { PrimaryMet = true, Crates = CrateHook.Cargo(35) }, out var with);
        Assert.Equal(0, without.Spoils.CrateCount);
        Assert.Equal(1, with.Spoils.CrateCount);
        Assert.Equal(bare, hooked);
    }

    // The plane's attitude rolled degrees about its nose.
    private static Basis Banked(float degrees) => new(Vector3.Forward, Mathf.DegToRad(degrees));
}
