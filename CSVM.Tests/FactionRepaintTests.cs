using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Mech3.Paint;
using CSVM.Session.Career;
using CSVM.Spec;
using CSVM.UI.Menu;
using CSVM.Utils;
using Xunit;

namespace CSVM.Tests;

/// <summary>The factions a player's own paint jobs repaint, over made-up jobs in a made-up mods folder. Covers which planes show
/// it, whose repaint wins, and what must not change by it.</summary>
[Collection("PaintJobs.Current")]
public sealed class FactionRepaintTests : IDisposable
{
    // One with a paint of its own in the table, one without.
    private const string Painted = "Pacifica";
    private const string Plain = "british";
    private const string Fury = "player_fury";
    private const string Uncovered = "player_pfighter";
    private const string Skin = "tst_wing";

    private readonly PaintJobs _before = PaintJobs.Current;
    private readonly string _folder = PaintJobs.FolderIn(TestData.TempDir());
    private readonly PaintJobStore _store;

    public FactionRepaintTests()
    {
        _store = new PaintJobStore(_folder);
        PaintJobs.Current = PaintJobs.Open(_folder);
    }

    private static Factions Table => Factions.Shipped;

    public void Dispose()
    {
        foreach (string job in PaintJobs.Current.Jobs.Keys)
        {
            PaintJobs.Current.Prepare(job, Fury).ContinueWith(_ => { }).Wait();
        }

        PaintJobs.Current = _before;
        Directory.Delete(Path.GetDirectoryName(Path.GetDirectoryName(_folder)!)!, recursive: true);
    }

    [Fact]
    public void TheRepaintShowsWhereItsJobCoversThePlane_AndTheShippedPaintElsewhere()
    {
        var shipped = Table.Of(Painted)!.Paint!;
        Assert.Same(shipped, Table.PaintOf(Painted, Fury));
        Assert.Null(Table.PaintOf(Plain, Fury));
        Save("Red", Job(Painted, Plain, "a faction nobody knows"));

        foreach (string faction in new[] { Painted, Plain })
        {
            var worn = Table.PaintOf(faction, Fury)!.Scheme(Fury, _ => null);
            Assert.Equal("Red", worn.PaintJob);
            Assert.NotNull(worn.SurfacePaint);
            Assert.Equal((200, 30, 40, 5), (worn.Color1.R8, worn.Color1.G8, worn.Color1.B8, worn.NoseDecal));
        }

        Assert.Same(shipped, Table.PaintOf(Painted, Uncovered));
        Assert.Null(Table.PaintOf(Plain, Uncovered));
        Assert.Null(Table.PaintOf("a faction nobody knows", Fury));
        Assert.Null(Table.PaintOf(null, Fury));
        Assert.Same(shipped, Table.Of(Painted)!.Paint);

        // A hull has no skin of a plane's, so it goes by the faction's colours.
        var hull = CargoHull.Livery(Table.Of(Plain)! with { Paint = Table.PaintOf(Plain) }, HangarPaintTables.Default)!.Value;
        Assert.Equal((new PaintColour(200, 30, 40), 6), (hull.Colours[0], hull.Logo));
    }

    [Fact]
    public void AFactionsOwnEntryBeatsTheJobsColours_AndWithoutDecalsItKeepsItsOwn()
    {
        var job = Job();
        job.Decals = null;
        job.Factions[Painted] = new PaintJobFaction(new[] { new byte[] { 1, 2, 3 }, new byte[3], new byte[3] });
        job.Factions[Plain] = new PaintJobFaction(null, new[] { 9, 8, 7 });
        Save("Own", job);

        var painted = Table.PaintOf(Painted, Fury)!;
        Assert.Equal(new[] { 1, 2, 3 }, painted.Colors[0]);
        Assert.Equal(Table.Of(Painted)!.Paint!.Decals, painted.Decals);
        var plain = Table.PaintOf(Plain, Fury)!;
        Assert.Equal(new[] { 200, 30, 40 }, plain.Colors[0]);
        Assert.Equal(new[] { 9, 8, 7 }, plain.Decals);
    }

    [Fact]
    public void ADamagedOrRemovedJobGivesTheFactionItsShippedPaintBack()
    {
        Save("Red", Job(Painted));
        Assert.Equal("Red", Table.PaintOf(Painted, Fury)!.Repaint);
        string definition = Path.Combine(_folder, "Red", PaintJobFile.DefinitionFile);
        string text = File.ReadAllText(definition);
        File.WriteAllText(definition, text.Replace("\"factions\"", "\"fractions\""));
        Reopen();
        Assert.Single(PaintJobs.Current.Skipped);
        Assert.Same(Table.Of(Painted)!.Paint, Table.PaintOf(Painted, Fury));

        File.WriteAllText(definition, text);
        Reopen();
        Assert.Equal("Red", Table.PaintOf(Painted, Fury)!.Repaint);
        _store.Remove("Red");
        Reopen();
        Assert.Same(Table.Of(Painted)!.Paint, Table.PaintOf(Painted, Fury));
    }

    [Fact]
    public void OfTwoJobsForOneFactionTheLaterInNameOrderWins_AndTheLogSaysSo()
    {
        PaintJobFile.Save(Job(Plain), Path.Combine(_folder, "b.zip"));
        PaintJobFile.Save(Job(Plain, Painted), Path.Combine(_folder, "A"));
        var said = new List<string>();
        using (Log.PushConsoleSink(said.Add))
        {
            Reopen();
        }

        Assert.Equal("b", Table.PaintOf(Plain, Fury)!.Repaint);
        Assert.Equal("A", Table.PaintOf(Painted, Fury)!.Repaint);
        Assert.Contains(said, l => l.Contains("A and b both repaint british, which wears b", StringComparison.Ordinal));
    }

    [Fact]
    public void AnIdMeansThePlayersJobHere_EvenAPatternsOrAShippedJobs()
    {
        Save("hughes", Job(Plain));
        Assert.Equal("hughes", Table.PaintOf(Plain, Fury)!.Scheme(Fury, _ => null).PaintJob);

        // The shipped table's own reader takes no such name from a file.
        var table = Factions.Parse("""{ "factions": [ { "id": "x", "kind": "Militia", "paint": { "pattern": "hughes", "repaint": "hughes" } } ] }""");
        Assert.Null(table.Of("x")!.Paint!.Repaint);
    }

    [Fact]
    public void AssigningTakesTheFactionFromEveryOtherJob_AndClearingGivesItBack()
    {
        Save("a", Job(Plain, Painted));
        PaintJobFile.Save(Job(Plain), Path.Combine(_folder, "z.zip"));
        Save("m", Job());

        _store.Repaint("m", Plain);
        Reopen();
        Assert.Equal("m", Table.PaintOf(Plain, Fury)!.Repaint);
        Assert.Equal(new[] { Painted }, PaintJobs.Current.Jobs["a"].Factions.Keys);
        Assert.Empty(PaintJobs.Current.Jobs["z"].Factions);

        // The repaint follows the job's colours, which the painter can change later.
        var job = _store.Load("m");
        job.Colors[0] = new byte[] { 9, 9, 9 };
        _store.Save("m", job);
        _store.Rename("m", "Another");
        string copy = _store.Duplicate("m", "Copy");
        Reopen();
        Assert.Equal(new[] { 9, 9, 9 }, Table.PaintOf(Plain, Fury)!.Colors[0]);
        Assert.Empty(PaintJobs.Current.Jobs[copy].Factions);

        _store.Unpaint("m", Plain);
        Reopen();
        Assert.Null(Table.PaintOf(Plain, Fury));
        Assert.DoesNotContain("factions", File.ReadAllText(Path.Combine(_folder, "m", PaintJobFile.DefinitionFile)));
        Assert.Equal("a", Table.PaintOf(Painted, Fury)!.Repaint);
    }

    [Theory]
    [InlineData("job")]
    [InlineData("job.zip")]
    public void TheFactionsComeBackUnchanged_AndAreLimited(string name)
    {
        var job = Job("Kingdom of Hawaii");
        job.Factions[Plain] = new PaintJobFaction(new[] { new byte[] { 1, 2, 3 }, new byte[] { 4, 5, 6 }, new byte[] { 7, 8, 255 } }, new[] { -1, 0, 49 });
        string path = Path.Combine(_folder, name);
        PaintJobFile.Save(job, path);
        var read = PaintJobFile.Load(path);
        Assert.Equal(new[] { "Kingdom of Hawaii", Plain }, read.Factions.Keys);
        Assert.Equal(new PaintJobFaction(), read.Factions["Kingdom of Hawaii"]);
        Assert.Equal(job.Factions[Plain].Colors, read.Factions[Plain].Colors);
        Assert.Equal(job.Factions[Plain].Decals, read.Factions[Plain].Decals);

        for (int i = job.Factions.Count; i < PaintJobFile.MaxFactions; i++)
        {
            job.Factions[$"f{i}"] = new PaintJobFaction();
        }

        PaintJobFile.Save(job, path);
        job.Factions["one more"] = new PaintJobFaction();
        Assert.Throws<InvalidDataException>(() => PaintJobFile.Save(job, path));
        job = Job(new string('x', 65));
        Assert.Throws<InvalidDataException>(() => PaintJobFile.Save(job, path));
        Assert.Equal(PaintJobFile.MaxFactions, PaintJobFile.Load(path).Factions.Count);
    }

    [Fact]
    public void TheFactionsLeaveTheMachineInNoForm()
    {
        var job = Job(Plain);
        Assert.Empty(PaintJobFile.Flown(job, Fury).Factions);
        Assert.Empty(PaintJobFile.ToShip(job).Factions);
        Assert.Equal(PaintJobFile.HashOf(Job(), Fury), PaintJobFile.HashOf(job, Fury));

        // Nor does one come in, whatever a stranger packs, or stand in the game's own data.
        string hash = PaintJobFile.HashOf(job, Fury);
        Assert.True(new ReceivedPaint(Path.Combine(_folder, "in")).Take(hash, PaintJobFile.ToZip(Job())).Result);
        Assert.False(new ReceivedPaint(Path.Combine(_folder, "out")).Take(hash, PaintJobFile.ToZip(job)).Result);
        PaintJobFile.SaveShipped(job, Path.Combine(_folder, "shipped"));
        Assert.Contains("factions", Assert.Single(ShippedPaintCheck.Faults(Path.Combine(_folder, "shipped"))));
    }

    [Fact]
    public void TheSaveAndTheHostsWordAreTheSameBytesWithAndWithoutARepaint()
    {
        (string Save, string Word, int Painted) Written()
        {
            var career = new CareerFeature(() => new CareerStore(Path.Combine(TestData.TempDir(), "Careers")), newSeed: () => 7);
            Assert.True(career.Start("Repaint Gang"));
            var state = career.Current!;
            var offer = state.Voyage.Board.Offers.First(o => o.TargetFaction != null && o.Job != JobType.AirRace);
            var word = CareerCoop.Write(new CareerCoopWord("C3", 7, CareerSorties.SortieOf(offer, 1)));
            string save = CareerStore.Serialize(state);
            Assert.Equal(save, CareerStore.Serialize(CareerStore.Deserialize(save)!));
            return (save, word, Table.All.Count(f => Table.PaintOf(f.Id, Fury)?.Repaint != null));
        }

        var without = Written();
        Save("Everyone", Job(Table.All.Select(f => f.Id).ToArray()));
        var with = Written();
        Assert.Equal((0, Table.All.Count), (without.Painted, with.Painted));
        Assert.Equal(without.Save, with.Save);
        Assert.Equal(without.Word, with.Word);
        Assert.DoesNotContain("Everyone", with.Save + with.Word);
    }

    private static PaintJob Job(params string[] factions)
    {
        var job = new PaintJob { Name = "Red", Scale = 1, Colors = new[] { new byte[] { 200, 30, 40 }, new byte[] { 20, 40, 150 }, new byte[] { 230, 230, 210 } }, Decals = new[] { 5, 6, 7 } };
        var skin = new PaintJobSkin(8, 8);
        skin.Layers[PaintLayer.Paint] = PaintImage.Picture(8, 8, Enumerable.Repeat((byte)255, 256).ToArray());
        job.Planes[Fury] = new PaintJobPlane();
        job.Planes[Fury].Skins[Skin] = skin;
        foreach (string faction in factions)
        {
            job.Factions[faction] = new PaintJobFaction();
        }

        return job;
    }

    private void Save(string id, PaintJob job)
    {
        PaintJobFile.Save(job, Path.Combine(_folder, id));
        Reopen();
    }

    private void Reopen() => PaintJobs.Current = PaintJobs.Open(_folder);
}
