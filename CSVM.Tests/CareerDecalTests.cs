using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json.Nodes;
using CSVM.Flight.Hangar;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using CSVM.Net;
using CSVM.Session.Career;
using CSVM.UI.Hangar;
using CSVM.UI.Menu;
using CSVM.UI.Menu.Original;
using CSVM.Utils;
using Xunit;

namespace CSVM.Tests;

/// <summary>Holds the tests that set <see cref="DecalFolder.Current"/> or <see cref="OthersDecalsSetting"/>, both process-wide, apart from the rest.</summary>
[CollectionDefinition(nameof(CareerDecalTests), DisableParallelization = true)]
public sealed class CareerDecalCollection
{
}

/// <summary>
/// The player's own decals in a career. The save holds each picture once and takes no hostile one. The refit's paint sheet
/// and the Zeppelin page list them after the stock decals. A co-op host's guests get them only where it allows them.
/// </summary>
[Collection(nameof(CareerDecalTests))]
public sealed class CareerDecalTests : IDisposable
{
    // Enough that the refit's sheet and the Zeppelin page scroll.
    private const int Files = 75;

    private static readonly SettingContext Context = new(Det: true, Enhanced: false, Panes: 1);

    private readonly DecalFolder _before = DecalFolder.Current;

    public CareerDecalTests() =>
        DecalFolder.Current = new DecalFolder(Enumerable.Range(0, Files).Select(i => new DecalPicture($"picture {i:00}", Picture(i), null!)).ToList());

    public void Dispose()
    {
        DecalFolder.Current = _before;
        OthersDecalsSetting.Lookup.ResolveFrom(null, null, Context);
    }

    [Fact]
    public void ASave_HoldsEachPictureOnce_AndGivesItBackOnceItsFileIsGone()
    {
        var state = Gang();
        byte[] nose = Picture(1), hull = Picture(2);
        state.Planes[0].Build.CustomDecals[0] = nose;
        state.Planes[1].Build.CustomDecals[2] = Picture(1);
        Assert.True(state.Zeppelin.PickLogo(null, hull));
        string text = CareerStore.Serialize(state);
        Assert.Equal(2, JsonNode.Parse(text)!["pictures"]!.AsObject().Count);

        DecalFolder.Current = new DecalFolder();
        var read = CareerStore.Deserialize(text)!;
        Assert.Equal(nose, read.Planes[0].Build.CustomDecals[0]);
        Assert.Same(read.Planes[0].Build.CustomDecals[0], read.Planes[1].Build.CustomDecals[2]);
        Assert.Equal(hull, read.Zeppelin.LogoPicture);
        Assert.Equal(text, CareerStore.Serialize(read));

        // Read again beside the first, the pictures are the very same arrays: nothing is inflated twice.
        Assert.Same(read.Zeppelin.LogoPicture, CareerStore.Deserialize(text)!.Zeppelin.LogoPicture);
    }

    [Fact]
    public void ASaveFromBeforeThePictures_ReadsAndWritesAsItDid()
    {
        var state = Gang();
        string text = CareerStore.Serialize(state);
        Assert.DoesNotContain("\"pictures\"", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\"logo", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\"customDecals\"", text, StringComparison.Ordinal);
        var read = CareerStore.Deserialize(text)!;
        Assert.Equal((null, null), (read.Zeppelin.LogoDecal, read.Zeppelin.LogoPicture));
        Assert.Equal(text, CareerStore.Serialize(read));
    }

    [Fact]
    public void AHostilePicture_LeavesTheStockDecal_AndTheCareerReads()
    {
        var state = Gang();
        state.Planes[0].Build.CustomDecals[0] = Picture(1);
        Assert.True(state.Zeppelin.PickLogo(9));
        string text = CareerStore.Serialize(state);
        string key = DecalPixels.KeyOf(Picture(1));
        var hostile = new JsonNode?[]
        {
            "not base64 at all",
            Convert.ToBase64String(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF }),
            Convert.ToBase64String(Deflated(new byte[DecalPixels.Bytes - 4])),
            Convert.ToBase64String(Deflated(new byte[DecalPixels.Bytes * 64])),
            new string('A', DecalPixels.MaxDeflated * 4),
            711,
            null,
        };
        foreach (var entry in hostile)
        {
            var node = JsonNode.Parse(text)!;
            node["pictures"]![key] = entry;
            var read = CareerStore.Deserialize(node.ToJsonString());
            Assert.NotNull(read);
            Assert.Null(read!.Planes[0].Build.CustomDecals[0]);
            Assert.Equal((9, state.Ledger.Cash), (read.Zeppelin.LogoDecal, read.Ledger.Cash));
        }

        // Neither a table that is none, nor a key it lacks, nor a logo off the stock sheet loses the career.
        var bare = JsonNode.Parse(text)!;
        bare["pictures"] = "none";
        bare["zeppelin"]!["logo"] = 4000;
        bare["zeppelin"]!["logoPicture"] = key;
        var kept = CareerStore.Deserialize(bare.ToJsonString())!;
        Assert.Equal((null, null), (kept.Zeppelin.LogoDecal, kept.Zeppelin.LogoPicture));
    }

    [Fact]
    public void TheCap_HoldsAPictureForEverySlotOfTheWidestHangarDeckAndTheHull()
    {
        var ship = Gang().Zeppelin;
        int planes = 0;
        foreach (string cls in Session.World.ZeppelinCatalogue.Shipped.Classes.Keys)
        {
            ship.Class = cls;
            planes = Math.Max(planes, ship.HangarDeckCapAt(Zeppelin.MaxLevel));
        }

        Assert.InRange((planes * HangarPaintTables.Slots) + 1, 1, DecalPixels.MaxOfCareer);
    }

    [Fact]
    public void ASaveBringsNoMorePicturesThanItsCap()
    {
        var state = Gang();
        while (state.Planes.Count * HangarPaintTables.Slots <= DecalPixels.MaxOfCareer)
        {
            state.AddPlane(new PlaneInstance(CareerState.Bare(0, $"Plane {state.Planes.Count}")));
        }

        int next = 0;
        foreach (var plane in state.Planes)
        {
            for (int slot = 0; slot < HangarPaintTables.Slots; slot++)
            {
                plane.Build.CustomDecals[slot] = Picture(next++);
            }
        }

        Assert.True(next > DecalPixels.MaxOfCareer);
        var read = CareerStore.Deserialize(CareerStore.Serialize(state))!;
        Assert.Equal(state.Planes.Count, read.Planes.Count);
        Assert.Equal(DecalPixels.MaxOfCareer, read.Planes.Sum(p => p.Build.CustomDecals.Count(d => d != null)));
    }

    [Fact]
    public void TheHullsLogo_StaysThroughAChangeOfLiveryAndClass_AndGoesBackToTheLiverysOwn()
    {
        var ship = Gang().Zeppelin;
        Assert.False(ship.PickLogo(null));
        Assert.False(ship.PickLogo(HangarPaintTables.DecalCount));
        Assert.False(ship.PickLogo(null, new byte[16]));
        Assert.True(ship.PickLogo(null, Picture(4)));
        Assert.True(ship.PickLivery("black-hat"));
        ship.Class = Session.World.ZeppelinCatalogue.Shipped.Classes.Keys.First(c => c != ship.Class);
        Assert.Equal(Picture(4), ship.LogoPicture);
        Assert.True(ship.PickLogo(12));
        Assert.Equal((12, null), (ship.LogoDecal, ship.LogoPicture));
        Assert.True(ship.PickLogo(null));
        Assert.Equal((null, null), (ship.LogoDecal, ship.LogoPicture));
    }

    // Down past the sheet's foot scrolls the tiles a row at a time, on the arrow keys as on a pad's stick.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ThePaintSheet_ListsThePicturesAfterTheStockDecals_AndAPickIsWornAndSaved(bool pad)
    {
        var shell = Shell(out var career, out var store);
        shell.Logbook!.ShowBlueprint(0);
        Press(shell, CareerRefitPage.SlotKey(CareerRefitBlueprint.PaintSlot));
        for (int slot = 0; slot < HangarPaintTables.Slots; slot++)
        {
            Press(shell, CareerRefitPage.PaintKey(7 + slot));
            int item = HangarPaintTables.DecalCount + Files - 1 - slot;
            Walk(shell, CareerRefitPage.ItemKey(item), pad);
            shell.Step(new MenuCommands { Accept = true, OnPad = pad });
            Assert.Equal(Picture(Files - 1 - slot), career.Current!.Planes[0].Build.CustomDecals[slot]);
            Assert.Equal(CareerRefitPage.PaintKey(7 + slot), shell.FocusedKey);
        }

        Assert.Equal(HangarPaintTables.Slots, shell.Compose().Overlays.SelectMany(o => o.Pictures).Count(p => p.Art.Library == CSVM.UI.Boards.BoardArtLibrary.Held));

        // Right on the box steps to the next picture.
        shell.Step(new MenuCommands { MoveX = 1, OnPad = pad });
        Assert.Equal(Picture(Files - 2), career.Current!.Planes[0].Build.CustomDecals[2]);
        var saved = store.Load(career.Current.Name)!;
        Assert.Equal(Picture(Files - 1), saved.Planes[0].Build.CustomDecals[0]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheZeppelinPage_PicksAStockDecal_APicture_AndTheLiverysOwn(bool pad)
    {
        var shell = Shell(out var career, out var store);
        Press(shell, OriginalLogbookScreen.TabKey(6));
        Walk(shell, CareerZeppelinSpread.LogoKey, pad);
        shell.Step(new MenuCommands { Accept = true, OnPad = pad });
        var ship = career.Current!.Zeppelin;

        Press(shell, CareerZeppelinSpread.DecalPrefix + "12");
        Assert.Equal((12, null), (ship.LogoDecal, ship.LogoPicture));
        string last = CareerZeppelinSpread.DecalPrefix + (HangarPaintTables.DecalCount + Files - 1).ToString(CultureInfo.InvariantCulture);
        Assert.DoesNotContain(shell.Rows, r => r.Key == last);
        Walk(shell, last, pad);
        shell.Step(new MenuCommands { Accept = true, OnPad = pad });
        Assert.Equal(Picture(Files - 1), ship.LogoPicture);
        Assert.Equal(Picture(Files - 1), store.Load(career.Current.Name)!.Zeppelin.LogoPicture);
        Assert.Equal("\tThe livery's own\t", shell.Rows.Single(r => r.Key == CareerZeppelinSpread.OwnLogoKey).Label);
        Assert.All(shell.Rows.Where(r => r.Key.StartsWith(CareerZeppelinSpread.DecalPrefix, StringComparison.Ordinal)), r =>
            Assert.True(r.Y + r.Height <= CareerLogbookChrome.PageFoot && r.X >= CareerLogbookChrome.RightPageX, r.Key));

        Press(shell, CareerZeppelinSpread.OwnLogoKey);
        Assert.Equal((null, null), (ship.LogoDecal, ship.LogoPicture));

        // Another row of the table takes the logos off the page.
        Press(shell, CareerZeppelinSpread.HullKey);
        Assert.DoesNotContain(shell.Rows, r => r.Key.StartsWith(CareerZeppelinSpread.DecalPrefix, StringComparison.Ordinal));
    }

    [Fact]
    public void AHostsGuests_GetThePicturesOnceWhereTheHostAllowsThem_AndTheStockDecalElse()
    {
        var (host, guest, hostDoor, guestDoor) = Joined();
        host.Current!.Planes[0].Build.CustomDecals[0] = Picture(1);
        Assert.True(host.Current.Zeppelin.PickLogo(null, Picture(2)));

        // Not allowed: the word names no picture and none crosses.
        Assert.False(hostDoor.HostFlow.AllowDecals);
        Tell(host, hostDoor);
        Settle(hostDoor, guestDoor);
        Assert.True(guest.Follow(CareerCoop.Unpack(guestDoor.CoopCareerSaved!)!, guestDoor.CareerPicture));
        Assert.Equal((null, null), (guest.Current!.Planes[0].Build.CustomDecals[0], guest.Current.Zeppelin.LogoPicture));

        hostDoor.HostFlow.AllowDecals = true;
        Tell(host, hostDoor);
        Settle(hostDoor, guestDoor);
        string word = guestDoor.CoopCareerSaved!;
        Assert.True(guest.Follow(CareerCoop.Unpack(word)!, guestDoor.CareerPicture));
        Assert.Equal(Picture(1), guest.Current!.Planes[0].Build.CustomDecals[0]);
        Assert.Equal(Picture(2), guest.Current.Zeppelin.LogoPicture);
        Assert.DoesNotContain("\"pictures\"", CareerCoop.Unpack(word)!, StringComparison.Ordinal);

        // The next save's word goes without its pictures, which the guest has.
        host.Current.Ledger.Earn(host.Current.Day, LedgerCategory.Sale, 5);
        Tell(host, hostDoor);
        Settle(hostDoor, guestDoor);
        Assert.NotEqual(word, guestDoor.CoopCareerSaved);
        Assert.True(guest.Follow(CareerCoop.Unpack(guestDoor.CoopCareerSaved!)!, guestDoor.CareerPicture));
        Assert.Same(guestDoor.CareerPicture(DecalPixels.KeyOf(Picture(1))), guest.Current!.Planes[0].Build.CustomDecals[0]);

        // A guest that hides others' decals sees the stock ones.
        OthersDecalsSetting.Lookup.ResolveFrom(OthersDecalsSetting.Hide, null, Context);
        Assert.True(guest.Follow(CareerCoop.Unpack(guestDoor.CoopCareerSaved!)!, guestDoor.CareerPicture));
        Assert.Equal((null, null), (guest.Current!.Planes[0].Build.CustomDecals[0], guest.Current.Zeppelin.LogoPicture));

        // The rule goes with the door.
        hostDoor.Close();
        Assert.False(hostDoor.HostFlow.AllowDecals);
    }

    [Fact]
    public void AGuest_SeesTheHostsCaptain_InTheirOwnPictureWhereBothAllowIt_AndInAShippedPhotoElse()
    {
        var (host, guest, hostDoor, guestDoor) = Joined();

        // Noise deflates to nothing smaller, the largest a picture gets.
        var greys = new byte[OwnCaptain.PictureWidth * OwnCaptain.PictureHeight];
        new Random(5).NextBytes(greys);
        var captain = new OwnCaptain("Ida", "Comet", "Marlowe", CaptainPronoun.She)
        {
            Answers = Enum.GetValues<CaptainQuestion>().ToDictionary(q => q, q => CaptainStory.Shipped.Answers(q)[0].Key),
            Words = "We fly on Monday.",
            Picture = OwnCaptain.Pack(greys),
        };
        Assert.True(host.EditCaptain(captain));

        // Without leave no picture crosses, and a photo that nobody aboard wears stands in. The article is the host's.
        Tell(host, hostDoor);
        Settle(hostDoor, guestDoor);
        var seen = Followed(guest, guestDoor);
        Assert.Null(seen.Picture);
        Assert.Contains(seen.Photo, CrewFiles.Shipped.PilotPhotos(woman: true));
        Assert.DoesNotContain(seen.Photo!, guest.Current!.WornPhotos());
        Assert.Equal("Ida 'Comet' Marlowe", guest.Current.Hands.Captain.Name);
        Assert.Equal(CaptainStory.Shipped.Print(captain, host.Current!.Name, host.Current.Options).Text, CaptainStory.Shipped.Print(seen, guest.Current.Name, guest.Current.Options).Text);

        hostDoor.HostFlow.AllowDecals = true;
        Tell(host, hostDoor);
        Settle(hostDoor, guestDoor);
        seen = Followed(guest, guestDoor);
        Assert.Equal(greys, OwnCaptain.Unpack(seen.Picture));
        Assert.Null(seen.Photo);

        // The next word brings the same array, so the guest prints the picture once.
        host.Current.Ledger.Earn(host.Current.Day, LedgerCategory.Sale, 5);
        Tell(host, hostDoor);
        Settle(hostDoor, guestDoor);
        Assert.Same(seen.Picture, Followed(guest, guestDoor).Picture);

        // A guest that hides others' decals sees the shipped photo.
        OthersDecalsSetting.Lookup.ResolveFrom(OthersDecalsSetting.Hide, null, Context);
        seen = Followed(guest, guestDoor);
        Assert.Equal((null, true), (seen.Picture, seen.Photo != null));
    }

    [Fact]
    public void ALaunchWord_CarriesTheSeatsAndTheHullsPicturesAhead_AndAGuestSeatedLaterHearsThemToo()
    {
        var mesh = LoopbackTransport.Mesh(3, LoopbackConditions.Perfect, new Random(5));
        var hostDoor = Door(mesh[0], "Host");
        var first = Door(mesh[1], "Gull");
        var late = Door(mesh[2], "Tern");
        hostDoor.OpenCoopHost(NetPlayFeature.CoopHumans - 1);
        hostDoor.Offer(SessionAdvertMessage.NoMission, "Host Gang", 1);
        hostDoor.HostFlow.AllowDecals = true;
        first.OpenJoin();
        Settle(hostDoor, first);
        var seats = CareerSorties.FreshGangSeats(null).ToList();
        seats[1].Build.CustomDecals[1] = Picture(5);
        var sortie = CareerSorties.SortieOf(ContractBoard.FirstOffer(7), 1) with { Seats = seats, ZeppelinPicture = Picture(6), ZeppelinDecal = 3 };
        var pictures = new Dictionary<string, byte[]>();
        string launch = CareerCoop.Write(new CareerCoopWord("C3", 7, sortie), hostDoor.HostFlow.DecalText(pictures));
        hostDoor.TellCoopCareer(launch, pictures);
        Settle(hostDoor, first);
        var read = CareerCoop.Read(first.CoopCareer!, first.CareerPicture)!;
        Assert.Equal(Picture(5), read.Sortie.Seats![1].Build.CustomDecals[1]);
        Assert.Equal((3, true), (read.Sortie.ZeppelinDecal, read.Sortie.ZeppelinPicture!.SequenceEqual(Picture(6))));
        Assert.True(launch.Length < 60_000, $"{launch.Length} characters");

        // Without the pictures' own message the word names what its reader has not.
        Assert.Null(CareerCoop.Read(launch)!.Sortie.ZeppelinPicture);
        Assert.Null(CareerCoop.Read(launch)!.Sortie.Seats![1].Build.CustomDecals[1]);

        // One seated only now hears the same saved word with every picture it names.
        hostDoor.TellCareer("saved", CoopCareerKind.Saved, pictures);
        late.OpenJoin();
        Settle(hostDoor, first, late);
        hostDoor.TellCareer("saved", CoopCareerKind.Saved, pictures);
        Settle(hostDoor, first, late);
        Assert.Equal("saved", late.CoopCareerSaved);
        Assert.All(pictures.Keys, key => Assert.Equal(pictures[key], late.CareerPicture(key)));
    }

    // Shown the pictures or refused them, the guest takes off those in the slots it picks a decal in and no other.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AGuestsRefit_TakesOffThePicturesOfTheSlotsItPicksAlone(bool shown)
    {
        var (host, guest, hostDoor, guestDoor) = Joined();
        hostDoor.HostFlow.AllowDecals = shown;
        hostDoor.HostFlow.SetGuestActs(hostDoor.CoopGuests[0].Peer, true);
        guest.Relay = guestDoor.TellCareerRequest;
        var build = host.Current!.Planes[0].Build;
        for (int slot = 0; slot < HangarPaintTables.Slots; slot++)
        {
            build.CustomDecals[slot] = Picture(slot + 1);
        }

        void Visit(params Func<CustomPlaneDef, bool>[] picks)
        {
            Tell(host, hostDoor);
            Settle(hostDoor, guestDoor);
            Assert.True(guest.Follow(CareerCoop.Unpack(guestDoor.CoopCareerSaved!)!, guestDoor.CareerPicture));
            Assert.Equal(shown, guest.Current!.Planes[0].Build.CustomDecals[2] != null);
            string entry = guest.OpenRefit()!;
            Assert.All(picks, pick => Assert.True(guest.Repaint(0, pick)));
            Assert.True(guest.CommitRefit(0, entry));
            Settle(hostDoor, guestDoor);
            Assert.Equal(1, host.ApplyGuests(hostDoor.TakeCareerRequests(), hostDoor.HostFlow.DecalText()));
        }

        // Another pattern brings its own three stock decals under the pictures, and a colour none.
        int nose = build.NoseDecal;
        int pattern = HangarPaint.WearablePatterns(build.Airframe).First(p => HangarPaintTables.Default.PatternEntry(p) is { Decals.Count: 3 } e && e.Decals[0] != nose);
        Visit(b => HangarPaint.SetPattern(b, pattern), b => HangarPaint.SetShade(b, 0, b.PaintShades[0] == 0 ? 1 : 0));
        Assert.Equal(pattern, build.PaintPattern);
        Assert.NotEqual(nose, build.NoseDecal);
        Assert.Equal(new[] { Picture(1), Picture(2), Picture(3) }, build.CustomDecals);

        // A decal picked on the nose stays a pick when a pattern follows it.
        Visit(b => HangarPaint.SetDecal(b, 0, build.NoseDecal == 7 ? 8 : 7), b => HangarPaint.SetPattern(b, CustomPlaneDef.StockPattern));
        Assert.Equal(new[] { null, Picture(2), Picture(3) }, build.CustomDecals);

        // The stock decal under a picture is a pick for a guest that sees the picture.
        if (shown)
        {
            Visit(b => HangarPaint.SetDecal(b, 1, b.TailDecal));
            Assert.Equal(new[] { null, null, Picture(3) }, build.CustomDecals);
        }

        // The hull is the host's alone.
        Assert.False(guest.PickZeppelinLogo(5));
    }

    [Fact]
    public void ACareersPictures_AreFiledFromTheHostAlone()
    {
        var mesh = LoopbackTransport.Mesh(2, LoopbackConditions.Perfect, new Random(5));
        var host = new NetLobby(mesh[0], mods: NetModSet.None);
        var guest = new NetLobby(mesh[1]);
        foreach (var part in PlaneDecalMessage.For(PlaneDecalMessage.CareerSeat, 0, Picture(1)))
        {
            guest.Tell(mesh[0].LocalPeer, part);
            host.Tell(mesh[1].LocalPeer, part);
        }

        for (int i = 0; i < 10; i++)
        {
            host.Step(0.016);
            guest.Step(0.016);
        }

        Assert.Equal(DecalPixels.KeyOf(Picture(1)), Assert.Single(guest.CareerPictures).Key);
        Assert.Empty(host.CareerPictures);
    }

    private static CareerState Gang() => CareerState.New("Gulls", 7, new[] { CareerState.Bare(1, "Gull"), CareerState.Bare(2, "Tern") });

    // The word a host's logbook sends on each save.
    private static void Tell(CareerFeature host, NetPlayFeature door)
    {
        var pictures = new Dictionary<string, byte[]>();
        door.TellCareer(CareerCoop.Pack(host.KeyedSnapshot(door.HostFlow.DecalText(pictures))!), CoopCareerKind.Saved, pictures);
    }

    private static (CareerFeature Host, CareerFeature Guest, NetPlayFeature HostDoor, NetPlayFeature GuestDoor) Joined()
    {
        var host = new CareerFeature(() => new CareerStore(Path.Combine(TestData.TempDir(), "Careers")), newSeed: () => 7);
        Assert.True(host.Start("Host Gang"));
        var guest = new CareerFeature(() => new CareerStore(Path.Combine(TestData.TempDir(), "Careers")));
        var mesh = LoopbackTransport.Mesh(2, LoopbackConditions.Perfect, new Random(5));
        var hostDoor = Door(mesh[0], "Host");
        var guestDoor = Door(mesh[1], "Gull");
        hostDoor.OpenCoopHost(NetPlayFeature.CoopHumans - 1);
        hostDoor.Offer(SessionAdvertMessage.NoMission, "Host Gang", 1);
        guestDoor.OpenJoin();
        Settle(hostDoor, guestDoor);
        hostDoor.ShowCoop(NetCoopScreen.Cabin, SessionAdvertMessage.NoMission, 0, 0);
        Settle(hostDoor, guestDoor);
        Assert.True(guestDoor.IsCoopGuest && guestDoor.FollowsCareer);
        return (host, guest, hostDoor, guestDoor);
    }

    private static NetPlayFeature Door(INetTransport end, string name)
    {
        var router = new RouterAccess(port => new UpnpPortMapResult(UpnpPortMapOutcome.NoGateway, port, "", "none"), _ => { });
        var door = new NetPlayFeature((_, _, _) => end, (_, _) => end, router);
        door.Identity.PlayerName = name;
        return door;
    }

    private static void Settle(params NetPlayFeature[] doors)
    {
        for (int i = 0; i < 10; i++)
        {
            foreach (var door in doors)
            {
                door.Step(0.016);
            }
        }
    }

    // A new gang's logbook over a store of its own.
    private static OriginalShell Shell(out CareerFeature career, out CareerStore store)
    {
        var saves = store = new CareerStore(Path.Combine(TestData.TempDir(), "Careers"));
        career = new CareerFeature(() => saves, newSeed: () => 7);
        var setup = new PlayerSetupFeature();
        setup.SetRoster(OriginalPresentation.Roster(Array.Empty<CustomPlaneDef>()));
        setup.Join(new ScriptedMenuSeat());
        var shell = new OriginalShell(MenuLayoutReaderTests.OriginalLayout(), new FreeFlightFeature(), setup, _ => null,
            hangar: new HangarFeature(UiStrings.Empty, StockAirframes.Node), career: career);
        Press(shell, OriginalShell.CareerKey);
        Press(shell, CareerRosterShelf.BlankKey);
        Press(shell, CareerRosterPage.NameKey);
        shell.Step(new MenuCommands { Typed = "Rusty Gulls" });
        shell.Step(new MenuCommands { Accept = true });
        Press(shell, CareerCaptainPage.RandomKey);
        Press(shell, CareerCaptainPage.StartKey);
        return shell;
    }

    private static void Press(OriginalShell shell, string key)
    {
        var row = shell.Rows.Single(r => r.Key == key);
        shell.Step(new MenuCommands { Pointer = new MenuPointer(row.X + 2f, row.Y + (row.Height / 2f), true, true) });
        shell.Step(new MenuCommands { Pointer = new MenuPointer(row.X + 2f, row.Y + (row.Height / 2f), false, false) });
    }

    // Walks the cursor onto `key` with the arrows or the stick alone: along the row while `key` stands on it, else down.
    private static void Walk(OriginalShell shell, string key, bool pad)
    {
        for (int step = 0; step < 200 && shell.FocusedKey != key; step++)
        {
            var at = shell.Rows.Single(r => r.Key == shell.FocusedKey);
            var goal = shell.Rows.FirstOrDefault(r => r.Key == key);
            bool level = goal != null && Math.Abs(goal.Y - at.Y) < 1f;
            shell.Step(new MenuCommands { MoveX = level ? Math.Sign(goal!.X - at.X) : 0, MoveY = level ? 0 : 1, OnPad = pad });
        }

        Assert.Equal(key, shell.FocusedKey);
    }

    // The captain a guest sees from its host's last word.
    private static OwnCaptain Followed(CareerFeature guest, NetPlayFeature door)
    {
        Assert.True(guest.Follow(CareerCoop.Unpack(door.CoopCareerSaved!)!, door.CareerPicture));
        return guest.Current!.OwnCaptain!;
    }

    private static byte[] Picture(int seed)
    {
        var pixels = new byte[DecalPixels.Bytes];
        Array.Fill(pixels, (byte)seed);
        pixels[0] = 200;
        pixels[1] = (byte)(seed / 256);
        return pixels;
    }

    private static byte[] Deflated(byte[] raw)
    {
        using var into = new MemoryStream();
        using (var deflate = new DeflateStream(into, CompressionLevel.Fastest, leaveOpen: true))
        {
            deflate.Write(raw);
        }

        return into.ToArray();
    }
}
