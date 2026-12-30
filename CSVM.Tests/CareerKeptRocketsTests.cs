using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using CSVM.UI.Campaign;
using CSVM.UI.Menu;
using Xunit;

namespace CSVM.Tests;

/// <summary>A plane keeps its rocket choice per pylon: through seat changes on the flight check,
/// across a sortie and a save. The next sortie refills a rack the hold covers in full. Otherwise
/// the pylon keeps its choice and flies empty, never set to None. Gun loads are kept the same way,
/// an uncovered one flying slug.</summary>
public class CareerKeptRocketsTests
{
    private const string Rocket = "wep_06";

    [Fact]
    public void ARocketChoiceStaysOnThePlaneAcrossASwitchASortieAndASave()
    {
        var career = Career();
        var state = career.Current!;
        state.Hold.AddRockets(Rocket, 4);
        var draft = Draft(career);

        draft.Commit(0, draft.Picks[0] with { Pylons = Cells(Rocket) });
        Assert.Equal(Rocket, state.Planes[0].Rockets[0]);
        Assert.True(draft.Loaded(0, 0));

        // A swap carries each plane's rockets to the seat flying it, and back.
        Assert.True(draft.SeatPlane(0, 1));
        Assert.Null(draft.Picks[0].Pylons[0]);
        Assert.Equal(Rocket, draft.Picks[1].Pylons[0]);
        Assert.True(draft.SeatPlane(0, 0));
        Assert.Equal(Rocket, draft.Picks[0].Pylons[0]);

        // The sortie fires the rack; the choice is saved with the plane.
        var order = draft.Order(out _)!;
        Assert.Equal(new RocketLoad(Rocket, 4), order.Seats[0].Pylons[0]);
        var report = new PlaneReport { Plane = 0, RocketsFired = new Dictionary<string, int> { [Rocket] = 4 } };
        career.CompleteSortie(order.Contract!, new SortieResult { PrimaryMet = true, Planes = { report } });
        Assert.Equal(0, state.Hold.RocketsOf(Rocket));
        Assert.True(career.Open(state.Name));
        Assert.Equal(Rocket, career.Current!.Planes[0].Rockets[0]);
    }

    [Fact]
    public void TheNextSortieRefillsAFullRack_ElseThePylonKeepsItsChoiceAndFliesEmpty()
    {
        var career = Career();
        var state = career.Current!;
        state.Planes[0].Rockets[0] = Rocket;
        state.Hold.AddRockets(Rocket, 3);
        var draft = Draft(career);

        // Short of a rack: still the kept rocket, never None, and the order flies it empty.
        Assert.Equal(Rocket, draft.Picks[0].Pylons[0]);
        Assert.False(draft.Loaded(0, 0));
        Assert.Null(draft.Order(out _)!.Seats[0].Pylons[0]);
        Assert.False(draft.Allows(0, draft.Picks[0], 0));
        Assert.True(draft.Allows(0, draft.Picks[0] with { Pylons = Cells((string?)null) }, 0));

        // A full rack in the hold refills it.
        state.Hold.AddRockets(Rocket, 1);
        Assert.True(draft.Loaded(0, 0));
        Assert.Equal(new RocketLoad(Rocket, 4), draft.Order(out _)!.Seats[0].Pylons[0]);
    }

    [Fact]
    public void TwoPlanesWantingMoreOfARocketThanTheHoldHas_TheFirstSeatLoadsIt_AndTheSecondsChitGreysIt()
    {
        var career = Career();
        var state = career.Current!;
        state.Hands.Enlist(CrewMember.Roll(CrewRole.Pilot, CareerDice.For(state.Seed, "test-crew", 0), state.Tunes.Crew.StartingSkill, state.Tunes));
        state.Planes[0].Rockets[0] = Rocket;
        state.Planes[1].Rockets[0] = Rocket;
        state.Hold.AddRockets(Rocket, 6);
        var draft = Draft(career);
        Assert.NotNull(draft.Picks[1].Pilot);

        // Seats draw on the hold in seat order: the captain's rack loads, the wingman's flies empty and costs nothing.
        Assert.True(draft.Loaded(0, 0));
        Assert.False(draft.Loaded(1, 0));
        Assert.Equal((4, 4 * state.Tunes.Market.RocketPrice(Rocket)), draft.Mount(0, draft.Picks[0], CustomPlaneDef.GunSlots));
        Assert.Equal((0, 0), draft.Mount(1, draft.Picks[1], CustomPlaneDef.GunSlots));
        Assert.Equal(2, draft.Left(1, draft.Picks[1], Rocket));

        // On the wingman's chit the rocket stays listed, greyed; on the captain's it is live.
        foreach (var (seat, live) in new[] { (0, true), (1, false) })
        {
            draft.AmmoSeat = seat;
            var ammo = new CareerAmmoPage(draft, CampaignLayout.Fallback);
            var field = ammo.Combo(CustomPlaneDef.GunSlots)!;
            int entry = Enumerable.Range(0, field.Entries.Count).Single(e => ammo.EntryLoad(CustomPlaneDef.GunSlots, e).Rocket == Rocket);
            Assert.Equal(live, field.IsAllowed(entry));
        }
    }

    [Fact]
    public void APlaneSavedWithoutRocketsLoadsWithNone_AndOneWithThemRoundTrips()
    {
        var state = Career().Current!;
        // A plane with no choice writes no rockets field, as an older save's planes.
        string bare = CareerStore.Serialize(state);
        using (var json = System.Text.Json.JsonDocument.Parse(bare))
        {
            Assert.All(json.RootElement.GetProperty("planes").EnumerateArray(), p => Assert.False(p.TryGetProperty("rockets", out _)));
        }

        Assert.All(CareerStore.Deserialize(bare)!.Planes, p => Assert.All(p.Rockets, r => Assert.Null(r)));

        state.Planes[1].Rockets[4] = Rocket;
        var loaded = CareerStore.Deserialize(CareerStore.Serialize(state))!;
        Assert.Equal(Cells(null, null, null, null, Rocket), loaded.Planes[1].Rockets);
        Assert.All(loaded.Planes[0].Rockets, r => Assert.Null(r));
    }

    // F53: a gun load stays on the plane as its rockets do, and falls back to slug when the hold runs short.
    [Fact]
    public void AGunLoadStaysOnThePlaneAcrossASortieAndASave_ElseItFliesSlugAndKeepsTheChoice()
    {
        var career = Career();
        var state = career.Current!;
        const int group = 1;
        state.Planes[0].Build.Guns[group] = new GunChoice(2, true);
        var line = new AmmoLine(2, AmmoKind.ArmourPiercing);
        int full = SortieOrder.FullLoad(state.Planes[0].Build.Guns[group], AmmoKind.ArmourPiercing, _ => 200);
        state.Hold.AddRounds(line, full);
        var draft = Draft(career);
        var guns = draft.Picks[0].Guns.ToArray();
        guns[group] = AmmoKind.ArmourPiercing;
        draft.Commit(0, draft.Picks[0] with { Guns = guns });
        Assert.Equal(AmmoKind.ArmourPiercing, state.Planes[0].GunAmmo[group]);

        // The next sortie's draft loads it, and so does the reopened save's.
        Assert.Equal(AmmoKind.ArmourPiercing, Draft(career).Picks[0].Guns[group]);
        Assert.Equal(new GunLoad(line, full), Draft(career).Order(out _)!.Seats[0].Guns[group]);
        Assert.True(career.Open(state.Name));
        Assert.Equal(AmmoKind.ArmourPiercing, career.Current!.Planes[0].GunAmmo[group]);
        Assert.Equal(AmmoKind.ArmourPiercing, Draft(career).Picks[0].Guns[group]);

        // The hold spent: the draft flies slug and the plane keeps its choice.
        career.Current!.Hold.TakeRounds(line, career.Current!.Hold.RoundsOf(line));
        var shortDraft = Draft(career);
        Assert.Equal(AmmoKind.Slug, shortDraft.Picks[0].Guns[group]);
        Assert.NotNull(shortDraft.Order(out _));
        Assert.Equal(AmmoKind.ArmourPiercing, career.Current!.Planes[0].GunAmmo[group]);
    }

    [Fact]
    public void APlaneSavedWithoutGunLoadsFliesSlug_AndOneWithThemRoundTrips()
    {
        var state = Career().Current!;
        string bare = CareerStore.Serialize(state);
        using (var json = System.Text.Json.JsonDocument.Parse(bare))
        {
            Assert.All(json.RootElement.GetProperty("planes").EnumerateArray(), p => Assert.False(p.TryGetProperty("gunAmmo", out _)));
        }

        Assert.All(CareerStore.Deserialize(bare)!.Planes, p => Assert.All(p.GunAmmo, a => Assert.Equal(AmmoKind.Slug, a)));

        state.Planes[1].GunAmmo[1] = AmmoKind.Magnesium;
        var loaded = CareerStore.Deserialize(CareerStore.Serialize(state))!;
        Assert.Equal(new[] { AmmoKind.Slug, AmmoKind.Magnesium, AmmoKind.Slug, AmmoKind.Slug }, loaded.Planes[1].GunAmmo);
        Assert.All(loaded.Planes[0].GunAmmo, a => Assert.Equal(AmmoKind.Slug, a));
    }

    // Eight pylon cells, the first ones as given.
    private static string?[] Cells(params string?[] first) =>
        first.Concat(Enumerable.Repeat<string?>(null, 8 - first.Length)).ToArray();

    // A saved gang on a scratch store with a contract taken and a pylon a wing on every plane.
    private static CareerFeature Career()
    {
        var store = new CareerStore(Path.Combine(TestData.TempDir(), "Careers"));
        var career = new CareerFeature(() => store, newSeed: () => 7);
        Assert.True(career.Start("Kept Gang"));
        var state = career.Current!;
        foreach (var plane in state.Planes)
        {
            (plane.Build.LeftHardpoints, plane.Build.RightHardpoints) = (1, 1);
        }

        // A duel seats the captain alone; these swap planes between two seats.
        career.Accept(state.Voyage.Board.Offers.First(o => o.Job != JobType.Duel).Id);
        return career;
    }

    // Every rocket a rack of 4, every gun 200.
    private static CareerSortieDraft Draft(CareerFeature career) =>
        new(career, null, null, id => id == Rocket ? 4 : 200);
}
