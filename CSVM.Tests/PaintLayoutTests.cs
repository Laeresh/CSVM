using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using CSVM.Mech3.Paint;
using CSVM.Session.Career;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>For which model a skin was painted, over made-up wings. Covers what counts as the same layout, what a job file takes
/// and what a skin wears on a model it does not fit.</summary>
[Collection("PaintJobs.Current")]
public sealed class PaintLayoutTests : IDisposable
{
    private const string Plane = "player_fury";
    private const string Wing = "tst_wing";
    private const string Body = "tst_body";
    private const string Own = "pack_panel";

    private readonly PaintJobs _before = PaintJobs.Current;
    private readonly string _root = TestData.TempDir();

    public void Dispose()
    {
        PaintJobs.Current = _before;
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void ALayoutFitsTheSameTexelsAtTheSamePlaces_HoweverTheModelIsCut()
    {
        var layout = PaintLayout.Of(Sheet(1))!;
        Assert.Equal(1f, layout.Fitting(Sheet(1), 0.01f));
        Assert.True(layout.Fits(Sheet(7)));
        Assert.True(PaintLayout.Of(Sheet(7))!.Fits(Sheet(1)));

        // A pack's own refinement moves a surface by centimetres.
        Assert.True(layout.Fits(Sheet(5, lift: 0.1f)));
        Assert.False(layout.Fits(Sheet(1, uv: u => new Vector2(1f - u.X, u.Y))));
        Assert.False(layout.Fits(Sheet(1, uv: u => new Vector2(u.Y, u.X))));
        Assert.False(layout.Fits(Sheet(1, uv: u => u + new Vector2(0.1f, 0f))));
        Assert.False(layout.Fits(Sheet(1).Select(t => t.Reversed).ToList()));
        Assert.False(layout.Fits(Array.Empty<PaintTriangle>()));
        Assert.Null(PaintLayout.Of(Sheet(1, uv: _ => Vector2.Zero)));
    }

    [Fact]
    public void AJobFileKeepsALayout_AndOneWithoutIsForTheOriginal()
    {
        var job = Job((Wing, null), (Own, PaintLayout.Of(Sheet(3))));
        var read = PaintJobFile.FromZip(PaintJobFile.ToZip(job)).Planes[Plane].Skins;
        Assert.Null(read[Wing].Layout);
        Assert.Equal(job.Planes[Plane].Skins[Own].Layout!.Numbers, read[Own].Layout!.Numbers);

        // The network names a job by its hash, so two layouts are two jobs.
        Assert.NotEqual(PaintJobFile.HashOf(job, Plane), PaintJobFile.HashOf(Job((Wing, null), (Own, null)), Plane));
        Assert.Same(job.Planes[Plane].Skins[Own], PaintJobFile.Flown(job, Plane).Planes[Plane].Skins[Own]);
        string folder = Path.Combine(_root, "shipped");
        PaintJobFile.SaveShipped(job, folder);
        Assert.Contains($"{Own} is painted for a model the game does not ship", Assert.Single(ShippedPaintCheck.Faults(folder)));
    }

    [Theory]
    [InlineData(0, "-1")]
    [InlineData(1, "4096")]
    [InlineData(2, "10001")]
    [InlineData(4, "0.5")]
    [InlineData(3, "\"1\"")]
    [InlineData(0, "0, 0")]
    public void ALayoutWithAnyWrongNumberIsRefused(int at, string put)
    {
        string path = Path.Combine(_root, "bad");
        PaintJobFile.Save(Job((Own, PaintLayout.Of(Sheet(1)))), path);
        string file = Path.Combine(path, PaintJobFile.DefinitionFile), text = File.ReadAllText(file);
        int start = text.IndexOf('[', text.IndexOf("\"layout\"", StringComparison.Ordinal)) + 1, end = text.IndexOf(']', start);
        var numbers = text[start..end].Split(',');
        numbers[at] = put;
        File.WriteAllText(file, text[..start] + string.Join(',', numbers) + text[end..], new UTF8Encoding(false));
        Assert.Contains("layout", Assert.Throws<InvalidDataException>(() => PaintJobFile.Load(path)).Message);
    }

    [Fact]
    public void AModelTellsTheOriginalsLayoutFromItsOwn_AndWhatLiesUnderThePaint()
    {
        var model = Model();
        Assert.Null(model.LayoutOf(Body));
        Assert.NotNull(model.LayoutOf(Wing));
        Assert.True(model.Fits(Body, null) && model.Fits(Wing, model.LayoutOf(Wing)) && model.Fits("not_drawn", null));
        Assert.False(model.Fits(Wing, null) || model.Fits(Body, model.LayoutOf(Wing)) || model.Fits("not_drawn", model.LayoutOf(Wing)));

        // The pattern where its layout holds, else the model's own picture, at the size the job asks for.
        Assert.Equal((200, 70, 70), (Base(Body), Base(Wing), Base(Own)));
        Assert.Equal((100, 50), (model.Base("FORTUNE", Own, Patterns, 100, 50)!.Width, model.Base("FORTUNE", Own, Patterns, 100, 50)!.Height));
        Assert.Equal((256, 128), PaintModel.SizeOf(1024, 512));
        Assert.Equal((256, 256), PaintModel.SizeOf(64, 64));
        Assert.Equal((1024, 1024), PaintModel.SizeOf(8192, 8192));
        int Base(string skin) => model.Base("FORTUNE", skin, Patterns)!.Shading[0];
    }

    [Fact]
    public void AJobWearsOnlyTheSkinsThatFitTheModel_AndTheRestWearsWhatAMissingJobWould()
    {
        var model = Model();
        var jobs = PaintJobs.Over(new Dictionary<string, PaintJob> { ["both"] = Job((Wing, null), (Body, null), (Own, model.LayoutOf(Own))), ["pack"] = Job((Wing, model.LayoutOf(Wing))) }, Patterns);
        var scheme = jobs.Wear(new PaintScheme { Pattern = "HUGHES" }, "both", Plane);
        Assert.Equal((true, true, false), (Fits(null, Wing), Fits(null, Body), Fits(null, Own)));
        Assert.Equal((false, true, true), (Fits(model, Wing), Fits(model, Body), Fits(model, Own)));
        Assert.Equal(("HUGHES", null), (scheme.Instead!.Pattern, scheme.Instead.PaintJob));
        Assert.Equal(70, scheme.OnModel!(model)(Own, null)!.Shading[0]);
        bool Fits(PaintModel? on, string skin) => scheme.Fits!(on, skin);

        var pack = jobs.WearItsOwn(new PaintScheme { Pattern = "FORTUNE", Color1 = Colors.Red }, "pack", Plane);
        Assert.Equal((false, true), (pack.Fits!(null, Wing), pack.Fits(model, Wing)));
        Assert.Equal((Colors.Red, "FORTUNE"), (pack.Instead!.Color1, pack.Instead.Pattern));
    }

    [Fact]
    public void ARepaintedFactionWearsItsOwnPaintWhereTheJobDoesNotFit()
    {
        var table = new FactionPaint { Pattern = "BLACKHAT", Colors = { new[] { 1, 2, 3 } } };
        PaintJobs.Current = PaintJobs.Over(new Dictionary<string, PaintJob> { ["mine"] = Job((Wing, PaintLayout.Of(Sheet(1)))) }, Patterns);
        var worn = new FactionPaint { Repaint = "mine", Table = table, Colors = { new[] { 9, 9, 9 } } }.Scheme(Plane, _ => null);
        Assert.False(worn.Fits!(null, Wing));
        Assert.Equal(("BLACKHAT", 1, 9), (worn.Instead!.Pattern, worn.Instead.Color1.R8, worn.Color1.R8));
    }

    [Fact]
    public void TheEditorPutsASkinForAnotherLayoutAside_AndASaveBringsItBack()
    {
        var model = Model();
        var job = Job((Wing, null), (Body, null));
        var part = job.Planes[Plane];
        var square = PaintImage.Picture(4, 4, Enumerable.Repeat((byte)255, 64).ToArray());
        PaintItem Item(params string[] skins) => new PaintItem { Kind = "shape" }.With(skins.Select(s => new PaintPiece(s, null, square)));
        part.Items.AddRange(new[] { Item(Wing), Item(Wing, Body), Item(Body) });
        var store = new PaintJobStore(_root);
        var session = new PaintSession(store, new PaintRecovery(Path.Combine(_root, "kept")), "job", job, Patterns, _ => model.Skins());
        session.Open(Plane);
        Assert.Equal(new[] { Wing }, session.Aside);
        Assert.DoesNotContain(session.Document!.Targets, t => t.Skin == Wing);
        Assert.Equal(new[] { 1, 1 }, session.Document.Items.Select(i => i.Drawn.Count));

        session.Document.Begin(new PaintBrush(PaintLayer.Paint, 255));
        session.Document.Dab(new PaintTarget(Own), 20, 20);
        session.Document.End();
        session.Changed();
        session.Save();
        var saved = store.Load(session.Id).Planes[Plane];
        Assert.Equal(new[] { Own, Body, Wing }, saved.Skins.Keys);
        Assert.Equal((false, true, true), (saved.Skins[Own].Layout == null, saved.Skins[Body].Layout == null, saved.Skins[Wing].Layout == null));
        Assert.Equal(part.Skins[Wing].Layers[PaintLayer.Paint].File, saved.Skins[Wing].Layers[PaintLayer.Paint].File);
        Assert.Equal(new[] { Wing, Wing + Body, Body }, saved.Items.Select(i => string.Concat(i.Drawn.Select(d => d.Skin))));
    }

    // A pack's plane: the body as the original has it but cut finer, the wing laid out anew, and a texture of its own.
    private static PaintModel Model()
    {
        var stock = new PlaneSurfaces(new(StringComparer.OrdinalIgnoreCase) { [Wing] = Sheet(1), [Body] = Sheet(1) });
        return new PaintModel(
            new[]
            {
                new PaintModelSkin(Wing, false, 32, 32, Sheet(2, uv: u => new Vector2(1f - u.X, u.Y)), Flat(70, 64)),
                new PaintModelSkin(Body, false, 32, 32, Sheet(4), Flat(70, 64)),
                new PaintModelSkin(Own, true, 32, 32, Sheet(1), Flat(70, 64)),
            },
            stock);
    }

    private static PaintBitmap? Patterns(string pattern, string skin) => skin == Own ? null : Flat(200, 32);

    private static PaintBitmap Flat(byte shade, int side) => new()
    {
        Width = side, Height = side, Shading = Enumerable.Repeat(shade, side * side * 3).ToArray(),
        Slot1 = new byte[side * side], Slot2 = new byte[side * side], Slot3 = new byte[side * side],
    };

    private static PaintJob Job(params (string Skin, PaintLayout? Layout)[] skins)
    {
        var job = new PaintJob { Name = "Job", Scale = 1 };
        var part = job.Planes[Plane] = new PaintJobPlane();
        foreach (var (skin, layout) in skins)
        {
            part.Skins[skin] = new PaintJobSkin(32, 32) { Layout = layout };
            part.Skins[skin].Layers[PaintLayer.Paint] = PaintImage.Picture(32, 32, Enumerable.Repeat((byte)(layout == null ? 250 : 240), 32 * 32 * 4).ToArray());
        }

        return job;
    }

    // Four metres of wing a side, cut into so many squares each way.
    private static List<PaintTriangle> Sheet(int cuts, Func<Vector2, Vector2>? uv = null, float lift = 0f)
    {
        var faces = new List<PaintTriangle>();
        for (int i = 0; i < cuts * cuts; i++)
        {
            Vector2 At(int x, int z) => new Vector2((i % cuts) + x, (i / cuts) + z) / cuts;
            Vector3 On(Vector2 at) => new(at.X * 4f, lift, at.Y * 4f);
            Vector2 Uv(Vector2 at) => uv?.Invoke(at) ?? at;
            var (a, b, c, d) = (At(0, 0), At(0, 1), At(1, 1), At(1, 0));
            faces.Add(new PaintTriangle(On(a), On(b), On(c), Uv(a), Uv(b), Uv(c), "/leftwing", false));
            faces.Add(new PaintTriangle(On(a), On(c), On(d), Uv(a), Uv(c), Uv(d), "/leftwing", false));
        }

        return faces;
    }
}
