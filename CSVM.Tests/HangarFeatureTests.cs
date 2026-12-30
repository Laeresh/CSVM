using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using CSVM.UI.Menu;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// The shared hangar feature off engine: the scratch plane's three starts, the airframe pick, its
/// defaults ask and the purchase gate. Then the commit into a store,
/// the sale through a wallet and the deletion without one. Then the name-collision rule, the paint
/// rules and the discard that keeps only what was saved. A case here binds every presentation.
/// </summary>
public class HangarFeatureTests : IDisposable
{
    private readonly string _dir;
    private readonly CustomPlaneStore _store;

    public HangarFeatureTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "csvm-hangar-feature-" + Guid.NewGuid().ToString("N"));
        _store = new CustomPlaneStore(_dir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, true);
        }

        GC.SuppressFinalize(this);
    }

    [Fact]
    public void OpenReadsTheRosterAndStartsBare()
    {
        _store.Save(new CustomPlaneDef { Name = "Kept", Airframe = 3, Engine = 1 });
        var feature = Feature();

        Assert.False(feature.IsOpen);
        feature.Open(_store);

        Assert.True(feature.IsOpen);
        Assert.Equal(new[] { "Kept" }, feature.Saved.Select(p => p.Name));
        Assert.False(feature.AirframeChosen);
        Assert.Equal(CustomPlaneDef.EngineNone, feature.Scratch.Engine);
        Assert.Null(feature.EditingName);
        Assert.True(feature.IsNameTaken("kept"));
        Assert.False(feature.IsNameTaken("Other"));
    }

    [Fact]
    public void TheDefaultConfigurationIsTheDevastatorWithItsStockEngineAlreadyChosen()
    {
        var feature = Feature();
        feature.Open(_store);

        feature.StartDefaultPlane();

        Assert.True(feature.AirframeChosen);
        Assert.Equal(HangarFeature.DefaultAirframe, feature.Scratch.Airframe);
        Assert.Equal(1, feature.Scratch.Engine);
        Assert.Null(feature.DefaultsAsk);
        Assert.True(HangarPaintTables.Default.Available(feature.Scratch.PaintPattern, HangarFeature.DefaultAirframe));
    }

    [Fact]
    public void AFreshBuildWearsFortuneHuntersAndAPatternPickLoadsItsDecals()
    {
        var feature = Feature();
        feature.Open(_store);

        feature.StartNewPlane();
        Assert.Equal(CustomPlaneDef.StockPattern, feature.Scratch.PaintPattern);
        Assert.Equal((40, 8, 7), (feature.Scratch.NoseDecal, feature.Scratch.TailDecal, feature.Scratch.WingDecal));

        feature.SetPattern(6); // hughes
        Assert.Equal((21, 11, 11), (feature.Scratch.NoseDecal, feature.Scratch.TailDecal, feature.Scratch.WingDecal));
    }

    [Fact]
    public void StartingFromASavedPlaneEditsACopyAndNeverTheFile()
    {
        var saved = new CustomPlaneDef { Name = "Kept", Airframe = 3, Engine = 2 };
        _store.Save(saved);
        var feature = Feature();
        feature.Open(_store);

        feature.StartFromSaved(feature.Saved[0]);
        feature.Scratch.Engine = 4;

        Assert.Equal("Kept", feature.EditingName);
        Assert.True(feature.AirframeChosen);
        Assert.Equal(2, _store.Load("Kept")!.Engine);
        Assert.False(feature.Overwrites());
    }

    [Fact]
    public void AnEditExportedUnderItsNameReplacesThePlaneAndKeepsWhatNoScreenShows()
    {
        var saved = new CustomPlaneDef { Name = "Kept", Airframe = 3, Engine = 2, ModAirframe = "not-installed", PaintJob = "no-such-job" };
        saved.CustomDecals[1] = (byte[])DecalPixels.Blank.Clone();
        _store.Save(saved);
        string before = File.ReadAllText(_store.PathFor("Kept"));
        var feature = Feature();
        feature.Open(_store);

        feature.StartFromSaved(feature.Saved[0]);
        Assert.False(feature.Renames);
        Assert.True(feature.Commit(), feature.Message);
        Assert.Equal(before, File.ReadAllText(_store.PathFor("Kept")));

        feature.Open(_store);
        feature.StartFromSaved(feature.Saved[0]);
        Assert.True(feature.SetEngine(4));
        Assert.True(feature.Commit(), feature.Message);
        Assert.Equal(new[] { "Kept" }, _store.List().Select(p => p.Name));
        Assert.Equal(4, _store.Load("Kept")!.Engine);
        Assert.Equal("not-installed", _store.Load("Kept")!.ModAirframe);
    }

    [Fact]
    public void AnEditLeftWithoutExportKeepsThePlaneAsItWas()
    {
        _store.Save(new CustomPlaneDef { Name = "Kept", Airframe = 3, Engine = 2 });
        string before = File.ReadAllText(_store.PathFor("Kept"));
        var feature = Feature();
        feature.Open(_store);

        feature.StartFromSaved(feature.Saved[0]);
        feature.SetEngine(4);
        feature.Scratch.Name = "Moved";
        feature.Discard();

        Assert.Equal(before, File.ReadAllText(_store.PathFor("Kept")));
        Assert.Null(_store.Load("Moved"));
    }

    [Fact]
    public void AnEditExportedUnderANewNameRenamesThePlane()
    {
        _store.Save(new CustomPlaneDef { Name = "Kept", Airframe = 3, Engine = 2 });
        var feature = Feature();
        feature.Open(_store);
        feature.StartFromSaved(feature.Saved[0]);

        feature.Scratch.Name = "kept";
        Assert.False(feature.Renames);
        feature.Scratch.Name = "Moved";
        Assert.True(feature.Renames);
        Assert.True(feature.Commit(), feature.Message);

        Assert.Equal(new[] { "Moved" }, _store.List().Select(p => p.Name));
        Assert.Equal(2, _store.Load("Moved")!.Engine);
        Assert.Equal("Moved", feature.BuiltPlaneName);
    }

    [Fact]
    public void AnEditRenamedOntoAnotherSavedPlaneIsRefusedAndBothStay()
    {
        _store.Save(new CustomPlaneDef { Name = "Kept", Airframe = 3, Engine = 2 });
        _store.Save(new CustomPlaneDef { Name = "Other", Airframe = 5, Engine = 1 });
        string kept = File.ReadAllText(_store.PathFor("Kept"));
        string other = File.ReadAllText(_store.PathFor("Other"));
        var feature = Feature();
        feature.Open(_store);
        feature.StartFromSaved(feature.Saved.Single(p => p.Name == "Kept"));

        feature.Scratch.Name = "other";
        Assert.True(feature.Renames && feature.Overwrites());
        Assert.False(feature.CanCommit);
        Assert.False(feature.Commit());
        Assert.Equal("CAN'T PURCHASE: NAME TAKEN", feature.Message);
        Assert.Equal(kept, File.ReadAllText(_store.PathFor("Kept")));
        Assert.Equal(other, File.ReadAllText(_store.PathFor("Other")));
    }

    /// <summary>A rename moves the file and changes the name in it alone. The plane needs no engine
    /// for it, the gate being the purchase's.</summary>
    [Fact]
    public void ARenameKeepsEverythingButTheName()
    {
        var saved = new CustomPlaneDef
        {
            Name = "Kept", Airframe = 3, Engine = CustomPlaneDef.EngineNone, LeftHardpoints = 2, PaintPattern = 6,
            NoseDecal = 21, ModAirframe = "not-installed", PaintJob = "no-such-job",
        };
        saved.Guns[1] = new GunChoice(3, true);
        saved.PaintColours[0] = 4;
        saved.CustomDecals[1] = (byte[])DecalPixels.Blank.Clone();
        _store.Save(saved);
        string before = File.ReadAllText(_store.PathFor("Kept"));
        var feature = Feature();
        feature.Open(_store);

        Assert.True(feature.RenameSaved(feature.Saved[0], " Moved "), feature.Message);
        Assert.Equal(new[] { "Moved" }, feature.Saved.Select(p => p.Name));
        Assert.False(File.Exists(_store.PathFor("Kept")));
        Assert.Equal(before.Replace("\"Kept\"", "\"Moved\"", StringComparison.Ordinal), File.ReadAllText(_store.PathFor("Moved")));
        Assert.NotEqual(before, File.ReadAllText(_store.PathFor("Moved")));

        // A new spelling in case alone is the same plane, on a disk that folds case and on one that does not.
        Assert.True(feature.RenameSaved(feature.Saved[0], "moved"), feature.Message);
        Assert.Equal(new[] { "moved" }, _store.List().Select(p => p.Name));
        Assert.True(feature.RenameSaved(feature.Saved[0], "moved"), feature.Message);
        Assert.Equal(new[] { "moved" }, _store.List().Select(p => p.Name));
    }

    [Fact]
    public void ARenameRefusesAnEmptyNameATakenOneAndACampaignsAircraft()
    {
        _store.Save(new CustomPlaneDef { Name = "Kept", Airframe = 3, Engine = 2 });
        _store.Save(new CustomPlaneDef { Name = "Other", Airframe = 5, Engine = 1 });
        _store.Save(new CustomPlaneDef { Name = "Waiting", Airframe = 5, Engine = 1, AwaitingExport = true });
        var feature = Feature();
        feature.Open(_store);

        Assert.False(feature.RenameSaved(feature.Saved[0], "  "));
        Assert.Equal("You must enter a name for your new plane.", feature.Message);
        Assert.False(feature.RenameSaved(feature.Saved[0], "OTHER"));
        Assert.Equal("NAME TAKEN", feature.Message);
        Assert.False(feature.RenameSaved(feature.Saved[2], "Free"));
        Assert.Equal(new[] { "Kept", "Other", "Waiting" }, _store.List().Select(p => p.Name));
        Assert.Equal(3, _store.Load("Kept")!.Airframe);
        Assert.Equal(5, _store.Load("Other")!.Airframe);
    }

    /// <summary>The list leaves out a file it cannot read and does not see one saved since it was read. The
    /// disk still holds both.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ANameHeldByAFileTheListDoesNotShowIsTaken(bool edit)
    {
        _store.Save(new CustomPlaneDef { Name = "Kept", Airframe = 3, Engine = 2 });
        File.WriteAllText(_store.PathFor("Broken"), "{ not a plane");
        var feature = Feature();
        feature.Open(_store);
        var kept = feature.Saved.Single(p => p.Name == "Kept");
        _store.Save(new CustomPlaneDef { Name = "Later", Airframe = 5, Engine = 1 });
        var before = Files();

        foreach (string name in new[] { "Broken", "Later" })
        {
            Assert.False(Move(feature, kept, name, edit), name);
            Assert.EndsWith("NAME TAKEN", feature.Message, StringComparison.Ordinal);
        }

        Assert.Equal(before, Files());
    }

    /// <summary>A new build never saves over another plane, from either door. The name may be a listed plane's or
    /// a file's the list does not show. It may also be an owned plane's that has no file.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ANewBuildUnderANameInUseIsRefusedAndTheOldPlaneStays(bool funded)
    {
        _store.Save(new CustomPlaneDef { Name = "Kept", Airframe = 3, Engine = 2, PaintJob = "no-such-job" });
        File.WriteAllText(_store.PathFor("Broken"), "{ not a plane");
        var wallet = funded ? new FakeWallet() : null;
        wallet?.Owned.Add(new CustomPlaneDef { Name = "Owned", Airframe = 5, Engine = 1 });
        var feature = Feature();
        feature.Open(_store, wallet);
        _store.Save(new CustomPlaneDef { Name = "Later", Airframe = 7, Engine = 1 });
        var before = Files();

        feature.StartDefaultPlane();
        foreach (string name in funded ? new[] { "kept", "Broken", "Later", "OWNED" } : new[] { "kept", "Broken", "Later" })
        {
            feature.Scratch.Name = name;
            Assert.False(feature.CanCommit, name);
            Assert.False(feature.Commit(), name);
            Assert.Equal("CAN'T PURCHASE: NAME TAKEN", feature.Message);
        }

        Assert.Equal(before, Files());
        Assert.Null(wallet?.Purchased);

        feature.Scratch.Name = "Free";
        Assert.True(feature.Commit(), feature.Message);
        Assert.Equal(HangarFeature.DefaultAirframe, _store.Load("Free")!.Airframe);
    }

    /// <summary>Delete asks about the plane the list shows. A file replaced since then is another plane's and
    /// stays. The list then shows what is there, which a second Delete removes.</summary>
    [Fact]
    public void ADeleteLeavesAFileReplacedSinceTheListWasRead()
    {
        _store.Save(new CustomPlaneDef { Name = "Bee", Airframe = 5, Engine = 1 });
        _store.Save(new CustomPlaneDef { Name = "Cee", Airframe = 5, Engine = 1 });
        var feature = Feature();
        feature.Open(_store);
        _store.Save(new CustomPlaneDef { Name = "Bee", Airframe = 7, Engine = 1 });
        File.WriteAllText(_store.PathFor("Cee"), "{ not a plane");
        var before = Files();

        foreach (string name in new[] { "Bee", "Cee" })
        {
            Assert.False(feature.DeleteSaved(name), name);
            Assert.Equal("The plane could not be deleted.", feature.Message);
        }

        Assert.Equal(before, Files());
        Assert.Equal(new[] { ("Bee", 7) }, feature.Saved.Select(p => (p.Name, p.Airframe)));
        Assert.True(feature.DeleteSaved("Bee"), feature.Message);
        Assert.False(File.Exists(_store.PathFor("Bee")));
    }

    /// <summary>A file may change after the list was read. The old name's file goes only while it holds the
    /// plane that was picked.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnotherBuildUnderTheOldNameIsKept(bool edit)
    {
        _store.Save(new CustomPlaneDef { Name = "Bee", Airframe = 5, Engine = 1 });
        var feature = Feature();
        feature.Open(_store);
        var listed = feature.Saved[0];
        _store.Save(new CustomPlaneDef { Name = "Bee", Airframe = 7, Engine = 1 });
        Assert.True(Move(feature, listed, "Cee", edit), feature.Message);
        Assert.Equal((7, 5), (_store.Load("Bee")!.Airframe, _store.Load("Cee")!.Airframe));
    }

    /// <summary>The screens ask every frame, and the answer for an unchanged file is kept. A file written
    /// over between two asks is another build's all the same.</summary>
    [Fact]
    public void AFileChangedBetweenTwoAsksIsAskedAgain()
    {
        _store.Save(new CustomPlaneDef { Name = "Bee", Airframe = 5, Engine = 1 });
        var feature = Feature();
        feature.Open(_store);
        feature.StartFromSaved(feature.Saved[0]);
        Assert.False(feature.Overwrites());

        string path = _store.PathFor("Bee");
        var written = File.GetLastWriteTimeUtc(path);
        _store.Save(new CustomPlaneDef { Name = "Bee", Airframe = 7, Engine = 1 });
        File.SetLastWriteTimeUtc(path, written.AddSeconds(1));

        Assert.True(feature.Overwrites());
        Assert.False(feature.Commit());
        Assert.Equal(7, _store.Load("Bee")!.Airframe);
    }

    /// <summary>A copy made by hand keeps the first plane's name inside it. It is a plane of its own all the
    /// same: moved, edited in place or deleted, it leaves the first one alone.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACopyMadeByHandIsAPlaneOfItsOwn(bool edit)
    {
        _store.Save(new CustomPlaneDef { Name = "Ace", Airframe = 3, Engine = 2 });
        string copy = CustomPlaneStore.Serialize(new CustomPlaneDef { Name = "Ace", Airframe = 5, Engine = 1 });
        File.WriteAllText(_store.PathFor("Ace - Copy"), copy);
        File.WriteAllText(_store.PathFor("Lone - Copy"), copy);
        string ace = File.ReadAllText(_store.PathFor("Ace"));
        var feature = Feature();
        feature.Open(_store);

        Assert.True(Move(feature, feature.Saved[1], "Bee", edit), feature.Message);
        Assert.Equal(new[] { ("Ace", 3), ("Bee", 5), ("Lone - Copy", 5) }, _store.List().Select(p => (p.Name, p.Airframe)));

        feature.Open(_store);
        Assert.True(Move(feature, feature.Saved[2], "Lone - Copy", edit), feature.Message);
        feature.Open(_store);
        Assert.True(feature.DeleteSaved(feature.Saved[2].Name), feature.Message);
        Assert.Equal(new[] { "Ace", "Bee" }, feature.Saved.Select(p => p.Name));
        Assert.Equal(ace, File.ReadAllText(_store.PathFor("Ace")));
    }

    /// <summary>A file the disk will not let go is said to stay. A rename then leaves both names, and no build
    /// is lost.</summary>
    [Fact]
    public void AFileTheDiskKeepsIsRefusedInWordsAndNeverLost()
    {
        if (!OperatingSystem.IsWindows())
        {
            return; // Linux deletes a file another program holds open.
        }

        _store.Save(new CustomPlaneDef { Name = "Kept", Airframe = 3, Engine = 2 });
        var feature = Feature();
        feature.Open(_store);
        using (File.Open(_store.PathFor("Kept"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.False(feature.DeleteSaved("Kept"));
            Assert.Equal("The plane could not be deleted.", feature.Message);
            Assert.True(feature.RenameSaved(feature.Saved[0], "Moved"), feature.Message);
        }

        Assert.Equal(new[] { "Kept", "Moved" }, feature.Saved.Select(p => p.Name));

        // One that went by itself is gone, which is all a delete asks.
        File.Delete(_store.PathFor("Kept"));
        Assert.True(feature.DeleteSaved("Kept"));
        Assert.Equal(string.Empty, feature.Message);
    }

    /// <summary>A name that differs in case alone is the plane's own file only while that file holds the plane.
    /// A disk that folds case shows the rule through a file changed since the list was read.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ANewSpellingNeverSavesOverAnotherBuild(bool edit)
    {
        _store.Save(new CustomPlaneDef { Name = "kept", Airframe = 3, Engine = 2 });
        var feature = Feature();
        feature.Open(_store);
        var listed = feature.Saved[0];
        _store.Save(new CustomPlaneDef { Name = "Kept", Airframe = 5, Engine = 1 });
        var before = Files();

        Assert.False(Move(feature, listed, "Kept", edit));
        Assert.EndsWith("NAME TAKEN", feature.Message, StringComparison.Ordinal);
        Assert.Equal(before, Files());
    }

    [CaseSensitiveFact]
    public void OnADiskThatTellsCaseApartTwoSpellingsAreTwoPlanes()
    {
        foreach (bool edit in new[] { false, true })
        {
            var store = new CustomPlaneStore(CaseSensitiveFactAttribute.NewDirectory());
            store.Save(new CustomPlaneDef { Name = "Kept", Airframe = 3, Engine = 2 });
            store.Save(new CustomPlaneDef { Name = "kept", Airframe = 5, Engine = 1 });
            var feature = Feature();
            feature.Open(store);
            var upper = feature.Saved.Single(p => p.Name == "Kept");

            Assert.False(Move(feature, upper, "kept", edit));
            Assert.Equal((3, 5), (store.Load("Kept")!.Airframe, store.Load("kept")!.Airframe));

            // A spelling nobody holds moves the plane and leaves no copy under the old one.
            Assert.True(Move(feature, upper, "KEPT", edit), feature.Message);
            Assert.Equal(new[] { "KEPT", "kept" }, store.List().Select(p => p.Name).Order(StringComparer.Ordinal));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AWriteThatFailsRefusesInWordsAndKeepsThePlane(bool edit)
    {
        _store.Save(new CustomPlaneDef { Name = "Kept", Airframe = 3, Engine = 2 });
        var feature = Feature();
        feature.Open(_store);

        // A folder where the new file is written first, which no disk lets a file replace.
        Directory.CreateDirectory(_store.PathFor("Moved") + ".tmp");
        Assert.False(Move(feature, feature.Saved[0], "Moved", edit));
        Assert.Equal("The plane could not be saved.", feature.Message);
        Assert.Equal(new[] { "Kept" }, _store.List().Select(p => p.Name));
    }

    [Fact]
    public void AnEditedPlaneMeetsTheSameGateAsANewOne()
    {
        _store.Save(new CustomPlaneDef { Name = "Kept", Airframe = 3, Engine = 2 });
        var feature = Feature();
        feature.Open(_store);
        feature.StartFromSaved(feature.Saved[0]);

        feature.SetEngine(CustomPlaneDef.EngineNone);
        feature.Scratch.Name = "Moved";
        Assert.False(feature.Commit());
        Assert.Equal("CAN'T PURCHASE: No Engine Selected", feature.Message);
        Assert.NotNull(_store.Load("Kept"));
        Assert.Null(_store.Load("Moved"));
    }

    [Fact]
    public void OnlyAWalletFreeDoorEditsAndNeverACampaignsAircraft()
    {
        var built = new CustomPlaneDef { Name = "Built", Airframe = 3, Engine = 1 };
        var waiting = new CustomPlaneDef { Name = "Waiting", Airframe = 3, Engine = 1, AwaitingExport = true };
        var exported = new CustomPlaneDef { Name = "Exported", Airframe = 3, Engine = 1 };
        exported.SetLoadout(new[] { 0, 0, 0, 0 }, new int[8]);
        var feature = Feature();
        feature.Open(_store);

        Assert.True(feature.CanEdit(built));
        Assert.False(feature.CanEdit(waiting));
        Assert.False(feature.CanEdit(exported));

        feature.Open(_store, new FakeWallet());
        Assert.False(feature.CanEdit(built));
    }

    /// <summary>A plane a campaign flies stays, exported or not, since the campaign finds it by this file. The export of
    /// a starter holds only the stock aircraft, so it goes, and so does everybody else's plane.</summary>
    [Fact]
    public void AWalletFreeDoorDeletesNoPlaneACampaignOwns()
    {
        _store.Save(new CustomPlaneDef { Name = "Bought", Airframe = 3, Engine = 1, AwaitingExport = true });
        _store.Save(new CustomPlaneDef { Name = "Starter", Airframe = 5 });
        _store.Save(new CustomPlaneDef { Name = "Mine", Airframe = 3, Engine = 1 });
        var feature = new HangarFeature(UiStrings.Empty, StockAirframes.Node) { CampaignOwner = name => name == "Mine" ? null : "Nathan" };
        feature.Open(_store);

        Assert.False(feature.DeleteSaved("Bought"));
        Assert.Equal("This plane belongs to Nathan's campaign and cannot be deleted here.", feature.Message);
        Assert.True(feature.DeleteSaved("Starter"), feature.Message);
        Assert.True(feature.DeleteSaved("Mine"), feature.Message);
        Assert.Equal(new[] { "Bought" }, feature.Saved.Select(p => p.Name));
    }

    [Fact]
    public void AnUneditedSwapTakesTheBoxsOwnAnswerAndAnEditedOneAsks()
    {
        var feature = Feature();
        feature.Open(_store);

        // Nothing has been edited away from the opened build, so no question is raised and the
        // name screen's cleared box leaves a bare airframe.
        Assert.True(feature.PickAirframe(4));
        Assert.Null(feature.DefaultsAsk);
        Assert.Equal(CustomPlaneDef.EngineNone, feature.Scratch.Engine);
        Assert.False(feature.PickAirframe(4));

        Assert.True(feature.SetEngine(3));
        Assert.True(feature.EditedSinceOpened);
        Assert.True(feature.PickAirframe(7));
        Assert.Equal(7, feature.DefaultsAsk);
        Assert.Contains("Airframe 7", feature.DefaultsAskText);
        Assert.Contains("Airframe 4", feature.DefaultsAskText);

        // No takes the bare airframe, which is why 206 offers Cancel to anyone keeping an edit.
        feature.AnswerDefaultsAsk(false);
        Assert.Null(feature.DefaultsAsk);
        Assert.Equal(CustomPlaneDef.EngineNone, feature.Scratch.Engine);
        Assert.Equal(7, feature.Scratch.Airframe);
        Assert.True(HangarPaintTables.Default.Available(feature.Scratch.PaintPattern, 7));
    }

    [Fact]
    public void TheAsksYesTakesTheStockBuildAndItsCancelPutsTheAirframeBack()
    {
        var feature = Feature();
        feature.Open(_store);
        feature.StartDefaultPlane(4);
        Assert.True(feature.SetArmour(0, 7));

        Assert.True(feature.PickAirframe(7));
        Assert.Equal(7, feature.DefaultsAsk);
        feature.CancelDefaultsAsk();
        Assert.Null(feature.DefaultsAsk);
        Assert.Equal(4, feature.Scratch.Airframe);
        Assert.Equal(7, feature.ArmourUnits(0));

        Assert.True(feature.PickAirframe(7));
        feature.AnswerDefaultsAsk(true);
        Assert.Equal(7, feature.Scratch.Airframe);
        Assert.Equal(1, feature.Scratch.Engine);
        Assert.NotEqual(7, feature.ArmourUnits(0));
    }

    [Fact]
    public void TheGateRefusesInTheOriginalsWordsThenCommitsIntoTheStore()
    {
        var feature = Feature();
        feature.Open(_store);
        feature.PickAirframe(4);

        Assert.Equal("You must enter a name for your new plane.", feature.Refusal());
        feature.Scratch.Name = "Ace";
        Assert.Equal("CAN'T PURCHASE: No Engine Selected", feature.Refusal());
        Assert.False(feature.Commit());
        Assert.Equal("CAN'T PURCHASE: No Engine Selected", feature.Message);
        Assert.Null(_store.Load("Ace"));

        Assert.True(feature.SetEngine(1));
        Assert.True(feature.CanCommit);
        Assert.True(feature.Commit());
        Assert.Equal("Ace", feature.BuiltPlaneName);
        Assert.Equal(string.Empty, feature.Message);
        Assert.Equal(4, _store.Load("Ace")!.Airframe);
    }

    [Fact]
    public void AnOverweightBuildIsRefusedWithTheOriginalsWord()
    {
        var feature = Feature();
        feature.Open(_store);
        feature.StartDefaultPlane();
        feature.Scratch.Name = "Brick";
        for (int zone = 0; zone < 4; zone++)
        {
            feature.SetArmour(zone, CustomPlaneDef.MaxArmourUnits);
        }

        for (int slot = 0; slot < CustomPlaneDef.GunSlots; slot++)
        {
            feature.SetGun(slot, 9);
        }

        feature.SetHardpoints(0, 4);
        feature.SetHardpoints(1, 4);

        Assert.Equal(PurchaseVerdict.Overweight, feature.Bill.Verdict);
        Assert.Equal("CAN'T PURCHASE: OVERWEIGHT", feature.Refusal());
        Assert.Contains("OVERWEIGHT", feature.TotalsLine(feature.Scratch));
    }

    /// <summary>The armour setter behind Original's four combo boxes couples the wings: a pick on
    /// either wing writes both, its cost preview prices the pair, and a pick that only levels a
    /// loaded plane's disagreeing wings still reports a change so the other box redraws.</summary>
    [Fact]
    public void AWingPickSetsBothWingsAndIsPricedAsAPair()
    {
        var feature = Feature();
        feature.Open(_store);
        feature.StartDefaultPlane();
        feature.SetArmour(0, 0);
        feature.SetArmour(1, 0);

        Assert.True(feature.SetArmour(2, 3));
        Assert.Equal(3, feature.ArmourUnits(2));
        Assert.Equal(3, feature.ArmourUnits(3));
        Assert.Equal(feature.Bill.Total.Cost + (2 * HangarEconomy.ArmourStepCost), feature.CostWithArmour(3, 4));
        Assert.Equal(feature.Bill.Total.Cost + HangarEconomy.ArmourStepCost, feature.CostWithArmour(0, 1));

        feature.Scratch.ArmourLeftWing = 2;
        feature.Scratch.ArmourRightWing = 9;
        Assert.True(feature.SetArmour(2, 2));
        Assert.Equal(2, feature.ArmourUnits(3));
        Assert.False(feature.SetArmour(2, 2));
    }

    [Fact]
    public void AWalletGatesAvailabilityAndFundsAndIsPaidOnCommit()
    {
        var wallet = new FakeWallet { FundsValue = 100, AvailableFrom = 5 };
        var feature = Feature();
        feature.Open(_store, wallet);
        feature.StartDefaultPlane();
        feature.Scratch.Name = "Bought";

        Assert.Equal("CAN'T PURCHASE: INSUFFICIENT FUNDS", feature.Refusal());
        wallet.FundsValue = 100_000;
        Assert.Null(feature.Refusal());
        wallet.AvailableFrom = 6;
        Assert.Equal("CAN'T PURCHASE: That airframe is not available yet.", feature.Refusal());
        wallet.AvailableFrom = 0;

        Assert.True(feature.Commit());
        Assert.Equal(("Bought", HangarFeature.DefaultAirframe, feature.Bill.Total.Cost), wallet.Purchased);
        Assert.NotNull(_store.Load("Bought"));
    }

    [Fact]
    public void TheWalletsRosterIsOwnershipWhileTakenNamesSpanTheWholeStore()
    {
        _store.Save(new CustomPlaneDef { Name = "Instant", Airframe = 1, Engine = 1 });
        var wallet = new FakeWallet();
        wallet.Owned.Add(new CustomPlaneDef { Name = "Owned", Airframe = 5, Engine = 1 });
        var feature = Feature();
        feature.Open(_store, wallet);

        Assert.Equal(new[] { "Owned" }, feature.Saved.Select(p => p.Name));
        Assert.True(feature.IsNameTaken("Instant"));
        Assert.True(feature.IsNameTaken("Owned"));
    }

    [Fact]
    public void DeletingWithoutAWalletRemovesTheFileAndWithOneSellsOrRefuses()
    {
        _store.Save(new CustomPlaneDef { Name = "Gone", Airframe = 1, Engine = 1 });
        var feature = Feature();
        feature.Open(_store);
        Assert.True(feature.DeleteSaved("Gone"));
        Assert.Empty(feature.Saved);
        Assert.Null(_store.Load("Gone"));

        var wallet = new FakeWallet();
        wallet.Owned.Add(new CustomPlaneDef { Name = "Prize", Airframe = 2, Engine = 1 });
        wallet.Owned.Add(new CustomPlaneDef { Name = "Spare", Airframe = 3, Engine = 1 });
        wallet.Special.Add("Prize");
        feature.Open(_store, wallet);

        Assert.False(feature.DeleteSaved("Prize"));
        Assert.Equal("This Airframe 2, Prize, cannot be sold.", feature.Message);
        Assert.False(feature.DeleteSaved("Spare"));
        Assert.Equal("You must keep at least two planes in your hangar.", feature.Message);
        wallet.Sellable = true;
        Assert.True(feature.DeleteSaved("Spare"));
        Assert.Equal(new[] { "Spare" }, wallet.Sold);
        Assert.Equal(string.Empty, feature.Message);
    }

    [Fact]
    public void ThePaintRulesFollowTheOriginals()
    {
        var feature = Feature();
        feature.Open(_store);
        feature.StartDefaultPlane();

        var wearable = feature.WearablePatterns();
        Assert.Contains(feature.Scratch.PaintPattern, wearable);
        Assert.All(wearable, p => Assert.True(HangarPaintTables.Default.Available(p, HangarFeature.DefaultAirframe)));

        Assert.True(feature.SetColour(0, 3));
        Assert.Equal(3, feature.Scratch.PaintColours[0]);
        Assert.Equal(HangarPaintTables.Default.DefaultShadeFor(3), feature.Scratch.PaintShades[0]);
        Assert.True(feature.SetShade(0, 1));
        Assert.Equal(1, feature.Scratch.PaintShades[0]);
        Assert.True(feature.SetDecal(2, 40));
        Assert.Equal(40, feature.Scratch.WingDecal);
        Assert.False(feature.SetDecal(2, 40));
    }

    [Fact]
    public void TheDropdownRulesReadAsTheOriginalNamesThem()
    {
        var feature = Feature();

        Assert.Equal("None", feature.ArmourLabel(0));
        Assert.Equal("15 units", feature.ArmourLabel(3));
        Assert.Equal("None", feature.HardpointsLabel(0));
        Assert.Equal("1 Hardpoint", feature.HardpointsLabel(1));
        Assert.Equal("3 Hardpoints", feature.HardpointsLabel(3));
        Assert.Equal("No Gun", feature.GunCycleName(HangarFeature.GunCycleRows - 1));
        Assert.Equal("(2) .50-cal.", feature.GunCycleName(7));
        Assert.Equal(new GunChoice(2, true), HangarFeature.GunOfCycle(7));
        Assert.Equal(7, HangarFeature.GunCycleIndex(new GunChoice(2, true)));
        Assert.True(HangarFeature.AcceptsNameChar('a'));
        Assert.True(HangarFeature.AcceptsNameChar('\''));
        Assert.False(HangarFeature.AcceptsNameChar('/'));
    }

    [Fact]
    public void DiscardDropsTheScratchPlaneAndKeepsWhatWasSaved()
    {
        var feature = Feature();
        feature.Open(_store);
        feature.StartDefaultPlane();
        feature.Scratch.Name = "Saved";
        Assert.True(feature.Commit());
        feature.Scratch.Name = "Unsaved";

        feature.Discard();

        Assert.False(feature.IsOpen);
        Assert.Equal(string.Empty, feature.Scratch.Name);
        Assert.Empty(feature.Saved);
        Assert.Null(feature.BuiltPlaneName);
        Assert.NotNull(_store.Load("Saved"));
        Assert.Null(_store.Load("Unsaved"));
        Assert.False(feature.Commit());
    }

    private static HangarFeature Feature() =>
        new(UiStrings.Empty, StockAirframes.Node);

    // Both ways a saved plane changes its name: the plane list's Rename, or an edit exported under a new one.
    private static bool Move(HangarFeature feature, CustomPlaneDef plane, string name, bool edit)
    {
        if (!edit)
        {
            return feature.RenameSaved(plane, name);
        }

        feature.StartFromSaved(plane);
        feature.Scratch.Name = name;
        return feature.Commit();
    }

    // Every file of the store with what it holds.
    private string[] Files() =>
        Directory.GetFiles(_dir).Order(StringComparer.Ordinal).Select(f => f + ": " + File.ReadAllText(f)).ToArray();

    private sealed class FakeWallet : IHangarWallet
    {
        public int FundsValue { get; set; } = 1_000_000;

        public int AvailableFrom { get; set; }

        public bool Sellable { get; set; }

        public bool RoomForOneMore { get; set; } = true;

        public List<CustomPlaneDef> Owned { get; } = new();

        public HashSet<string> Special { get; } = new(StringComparer.OrdinalIgnoreCase);

        public List<string> Sold { get; } = new();

        public (string Name, int Airframe, int Cost)? Purchased { get; private set; }

        public int Funds => FundsValue;

        public bool HasFreeSlot => RoomForOneMore;

        public bool CanAfford(int cost) => FundsValue >= cost;

        public bool IsAirframeAvailable(int airframe, ModPlane? mod = null) => airframe >= AvailableFrom;

        public bool IsSpecial(string planeName) => Special.Contains(planeName);

        public bool CanSell(string planeName) => Sellable && !IsSpecial(planeName);

        public int? OwnedAirframe(string planeName) =>
            Owned.FirstOrDefault(p => string.Equals(p.Name, planeName, StringComparison.OrdinalIgnoreCase))?.Airframe;

        public IReadOnlyList<CustomPlaneDef> OwnedBuilds() => Owned.ToList();

        public void Purchase(string planeName, int airframe, int cost, string? modAirframe = null) => Purchased = (planeName, airframe, cost);

        public bool Sell(string planeName)
        {
            Sold.Add(planeName);
            Owned.RemoveAll(p => p.Name == planeName);
            return true;
        }
    }
}
