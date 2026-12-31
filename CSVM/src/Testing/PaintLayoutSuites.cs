using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Extraction;
using CSVM.Flight.Hangar;
using CSVM.Mech3;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using CSVM.Mech3.Scene;
using CSVM.UI.Paint;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>Paint on planes a model pack or a plane mod draws. The suite makes up its files: patterns of one flat zone, packs
/// whose wings are a slab, and a mod of one slab.</summary>
internal static class PaintLayoutSuites
{
    private const string Suite = "paint-own-layout";
    private const string Devastator = "player_pfighter";
    private const string Mod = "suite_layout_mod";
    private const string Wing = "dev_wing";
    private const string Body = "dev_fusalage1";
    private const string Panel = "suite_panel";
    private const int PanelSide = 64;

    // The flat colours: a pack's own pictures, Fortune's zone in each scheme, and what the jobs paint.
    private static readonly Color Picture = Color.Color8(90, 100, 110);
    private static readonly Color Red = Color.Color8(200, 0, 0);
    private static readonly byte[] Blue = { 10, 20, 250 };
    private static readonly byte[] Green = { 20, 230, 40 };

    [Suite(Suite,
        "paint on a model with a texture layout of its own. Under a pack that lays the Devastator's wing out anew, a job painted on "
        + "the original keeps its fuselage and wears Fortune on the wing. The editor opens the pack's model, puts that wing aside and "
        + "keeps it through a save. A new job painted on the pack's wing and on a texture of its own flies there, holds no pixel of "
        + "the pack, and wears Fortune on the wing without the pack and under one with the wing mirrored. A pack that redraws the wing "
        + "in the original's layout keeps the first job. A plane mod's own texture takes paint the same way")]
    internal static void OwnLayout(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        ctx.RequireData(ctx.ChapterTextures("C1"), $"C1 textures");
        using var textures = new TextureArchive(ctx.ChapterTextures("C1")!);
        string root = Path.Combine(ctx.ScratchDir, Suite);
        GameFileCopy.TryDelete(root);
        string folder = PaintJobs.FolderIn(root);
        var library = Flat(textures);
        var (jobs, models, mods) = (PaintJobs.Current, HdModels.Current, ModPlanes.Current);
        var opened = new List<HdModels>();
        HdModels Pack(string name)
        {
            opened.Add(HdModels.Open(root, name));
            return opened[^1];
        }

        try
        {
            HdModels.Current = Pack("none");
            WritePacks(ctx, textures, root);
            PaintJobFile.Save(Stock(textures), Path.Combine(folder, "old"));
            PaintJobs.Current = PaintJobs.Open(folder, library.Skin);
            var (none, own, mirrored, same) = (HdModels.Current, Pack("own"), Pack("mirrored"), Pack("same"));
            var worn = new Looks(ctx, textures, library);
            worn.Check("the old job on the original", none, "old", (Wing, Blue), (Body, Blue));
            worn.Check("the old job on the pack's own layout", own, "old", (Wing, null), (Body, Blue));
            worn.Check("the old job on a pack in the original's layout", same, "old", (Wing, Blue), (Body, Blue));

            HdModels.Current = own;
            CheckEditor(ctx, folder, root);
            PaintJobs.Current = PaintJobs.Open(folder, library.Skin);
            worn.Check("the new job on the pack it was painted on", own, "new", (Wing, Green), (Panel, Green), (Body, Green));
            worn.Check("the new job without the pack", none, "new", (Wing, null), (Body, Green));
            worn.Check("the new job on a pack with the wing mirrored", mirrored, "new", (Wing, null), (Body, Green));
            HdModels.Current = none;
            CheckMod(ctx, textures, library, root);
        }
        finally
        {
            (PaintJobs.Current, HdModels.Current, ModPlanes.Current) = (jobs, models, mods);
            opened.ForEach(p => p.Dispose());
        }
    }

    // The editor over the pack: first the old job, then a new one painted on three skins and saved.
    private static void CheckEditor(TestContext ctx, string folder, string root)
    {
        PaintEditor Open(string id)
        {
            var opened = new PaintEditor(ctx.Data, ctx.DataRoot, folder, Path.Combine(root, "recovery"), null, id, () => { });
            ctx.Host.AddChild(opened);
            return opened;
        }

        byte[] before = File.ReadAllBytes(Path.Combine(folder, "old", PaintJobFile.DefinitionFile));
        var editor = Open("old");
        var session = editor.Session!;
        ctx.Check(session.Aside.SetEquals(new[] { Wing }), $"the old job's wing is put aside ({string.Join(", ", session.Aside)})");
        ctx.Check(editor.Messages.Visible && editor.Messages.Text.Contains(Wing), $"and the line at the foot names it ({editor.Messages.Text})");
        ctx.Check(session.Document!.Targets.Any(t => t.Skin == Panel) && !session.Document.Targets.Any(t => t.Skin == Wing), $"the pack's own texture is open for paint and the wing is not");
        Dab(session, Body, Green);
        session.Save();
        var kept = PaintJobFile.Load(Path.Combine(folder, "old")).Planes[Devastator].Skins;
        ctx.Check(kept[Wing].Layers.Count == 1 && kept[Wing].Layout == null && kept[Body].Layout == null, $"and a save writes it back as it was");
        File.WriteAllBytes(Path.Combine(folder, "old", PaintJobFile.DefinitionFile), before);
        Close(editor);

        var blank = new PaintJob { Name = "New", Scale = 1, Colors = Stock(null).Colors };
        blank.Planes[Devastator] = new PaintJobPlane();
        PaintJobFile.Save(blank, Path.Combine(folder, "new"));
        editor = Open("new");
        session = editor.Session!;
        var faces = editor.Bench.Plane.Faces;
        foreach (string skin in new[] { Wing, Panel })
        {
            var seen = faces?.Faces.FirstOrDefault(f => f.Shared?.Target.Skin == skin);
            ctx.Check(seen?.Own != null && seen.Part >= 0, $"the plane in the view takes paint on {skin}, on a surface and a part of its own");
        }

        CheckHide(ctx, editor.Bench.Plane);
        var under = session.Document!.Finished(new PaintTarget(Wing));
        ctx.Check(under.Shading[0] == Picture.R8 && under.Slot1[0] == 0, $"the wing starts from the pack's own picture");
        foreach (string skin in new[] { Wing, Panel, Body })
        {
            Dab(session, skin, Green);
        }

        session.Save();
        Close(editor);
        var saved = PaintJobFile.Load(Path.Combine(folder, "new")).Planes[Devastator];
        ctx.Check(saved.Skins[Wing].Layout != null && saved.Skins[Panel].Layout != null && saved.Skins[Body].Layout == null, $"the job knows the layout of the two skins the pack lays out");
        ctx.Check(saved.Skins.Values.SelectMany(s => s.Layers.Values).All(i => i.Rgba()!.Chunk(4).All(t => t[3] == 0 || (t[0], t[1], t[2]) == (Green[0], Green[1], Green[2]))), $"and holds the painter's colour alone, nothing of the pack's picture");
    }

    // The pack's slab of a wing, whose triangles the original lacks.
    private static void CheckHide(TestContext ctx, PaintPlaneView plane)
    {
        plane.Frame.Size = new Vector2(900f, 600f);
        var (view, whole) = (plane.View!, plane.Faces!);
        var at = whole.Faces.Where(f => f.Shared?.Target.Skin == Wing).Select(f => view.Project(f.At(0.3f, 0.3f).Godot())).OfType<Vector2>()
            .First(p => whole.Pick(view, p) is { Target.Skin: Wing });
        int drawn = PaintHideSuites.Triangles(plane.Stage!.Model!);
        plane.HidePart(at);
        int gone = plane.Faces!.HiddenTriangles()?.Count(h => h) ?? 0, left = PaintHideSuites.Triangles(plane.Stage.Model!);
        ctx.Check(gone > 0 && left < drawn && drawn - left <= gone && whole.HidePartUnder(view, at) != plane.Faces.HidePartUnder(view, at), $"the pack's wing hides with its part ({drawn} to {left} triangles, {gone} of its own)");
        plane.ShowParts();
        ctx.Check(PaintHideSuites.Triangles(plane.Stage.Model!) == drawn, $"and comes back");
    }

    private static void CheckMod(TestContext ctx, TextureArchive textures, PatternLibrary library, string root)
    {
        var planes = ctx.PlanesCopy();
        string folder = Path.Combine(ModPlanes.FolderIn(root), Mod);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, ModPlanes.DefinitionFile), $$"""{ "kind_of": "{{Devastator}}" }""");
        var tree = new Node3D { Name = Mod };
        Holder(tree, "nose", Transform3D.Identity, (Slab(1f, false), Material(Panel, PanelSide)));
        // Its propeller wears the same texture, as a whole-plane atlas has it.
        Holder(tree, "static_prop", Transform3D.Identity, (Slab(0.5f, false), Material(Panel, PanelSide)));
        ctx.Same((long)Error.Ok, (long)Tooling.GltfExporter.Export(tree, Path.Combine(folder, ModPlanes.ModelFile)), $"the mod's write result");
        tree.Free();
        ModPlanes.Current = ModPlanes.Open(root);
        var mod = ModPlanes.Current.Find(Mod);
        ctx.Check(mod != null && ModPlanes.Current.Nodes.Contains(Mod) && ModPlanes.Current.AirframeOf(Mod) == StockAirframes.IdOf(Devastator), $"the mod is a plane to paint, with its parent's patterns");
        if (mod == null)
        {
            return;
        }

        ModAirframes.Add(planes, mod.Id, mod.KindOf, mod.Read(ModPlanes.ModelFile)!);
        AirframeLivery.Bring(mod.Id, mod.Livery());
        var model = PaintModels.For(planes, textures, Mod);
        var skin = model?.Skins().FirstOrDefault(s => s.Skin == Panel) ?? default;
        ctx.Check(skin.Surfaces?.Count > 0, $"its own texture is a skin with surfaces ({skin})");
        var job = new PaintJob { Name = "Mod", Scale = 1, Colors = Stock(null).Colors };
        job.Planes[Mod] = new PaintJobPlane();
        var session = new PaintSession(new PaintJobStore(PaintJobs.FolderIn(root)), new PaintRecovery(root), "mod", job, library.Skin, _ => model!.Skins());
        session.Open(Mod);
        Dab(session, Panel, Green);
        var scheme = PaintJobs.Over(new Dictionary<string, PaintJob> { ["mod"] = session.Snapshot() }, library.Skin).WearItsOwn(new PaintScheme { Pattern = "FORTUNE" }, "mod", Mod);
        var built = new PlaneBuilder(planes, textures, scheme: scheme, patterns: library).Build(Mod);
        bool painted = Looks.Textures(built).Any(i => Looks.Is(i.GetPixel(i.GetWidth() / 2, i.GetHeight() / 2), Green) && Looks.Is(i.GetPixel(0, 0), new[] { (byte)Picture.R8, (byte)Picture.G8, (byte)Picture.B8 }));
        built.Free();
        ctx.Check(painted, $"and the saved paint flies on it, over its own picture");
    }

    // A spot of free paint in the middle of a skin.
    private static void Dab(PaintSession session, string skin, byte[] colour)
    {
        var target = new PaintTarget(skin);
        var bm = session.Document!.Finished(target);
        session.Document.Begin(new PaintBrush(PaintLayer.Paint, colour[0], colour[1], colour[2]));
        session.Document.Dab(target, bm.Width / 2.0, bm.Height / 2.0);
        session.Document.End();
        session.Changed();
    }

    private static void Close(PaintEditor editor)
    {
        editor.GetParent().RemoveChild(editor);
        editor.QueueFree();
    }

    // Fortune with one flat zone on each texture of the plane the suite paints.
    private static PatternLibrary Flat(TextureArchive textures) => PatternLibrary.Load(RofFiles.Of(Sizes(textures).ToDictionary(
        s => $"ASSETS/GRAPHICS/FORTUNE/{s.Skin}.BM",
        s =>
        {
            var bm = new PaintBitmap { Width = s.Width, Height = s.Height, Shading = new byte[s.Width * s.Height * 3], Slot1 = new byte[s.Width * s.Height], Slot2 = new byte[s.Width * s.Height], Slot3 = new byte[s.Width * s.Height] };
            Array.Fill(bm.Shading, (byte)255);
            Array.Fill(bm.Slot1, (byte)255);
            return bm.ToBytes();
        })));

    private static IEnumerable<(string Skin, int Width, int Height)> Sizes(TextureArchive textures) =>
        new[] { (Wing, Wing), (Body, "dev_fusalage") }.Select(s => (s.Item1, textures.Lookup(s.Item2)!.Width, textures.Lookup(s.Item2)!.Height));

    // A job painted on the original: a spot in the middle of both skins. Without an archive only its colours count.
    private static PaintJob Stock(TextureArchive? textures)
    {
        var job = new PaintJob { Name = "Old", Scale = 1, Colors = new[] { new[] { (byte)Red.R8, (byte)Red.G8, (byte)Red.B8 }, new byte[] { 0, 0, 0 }, new byte[] { 0, 0, 0 } } };
        var part = job.Planes[Devastator] = new PaintJobPlane();
        foreach (var (skin, width, height) in textures == null ? Array.Empty<(string, int, int)>() : Sizes(textures))
        {
            byte[] rgba = new byte[width * height * 4];
            for (int i = 0; i < 64; i++)
            {
                int at = ((((height / 2) - 4 + (i / 8)) * width) + (width / 2) - 4 + (i % 8)) * 4;
                (rgba[at], rgba[at + 1], rgba[at + 2], rgba[at + 3]) = (Blue[0], Blue[1], Blue[2], 255);
            }

            part.Skins[skin] = new PaintJobSkin(width, height);
            part.Skins[skin].Layers[PaintLayer.Paint] = PaintImage.Edited(width, height, rgba)!;
        }

        return job;
    }

    // Three packs that draw the nodes wearing the wing's texture: as a slab, as that slab mirrored, and as the original does.
    private static void WritePacks(TestContext ctx, TextureArchive textures, string root)
    {
        var builder = new PlaneBuilder(ctx.Planes, textures);
        var stock = builder.Build(Devastator);
        var nodes = builder.DrawnTriangles().GroupBy(d => d.Rest.Path).Where(n => n.Any(d => d.Texture == Wing)).ToList();
        stock.Free();
        foreach (string pack in new[] { "own", "mirrored", "same" })
        {
            var tree = new Node3D { Name = "pack_scene" };
            foreach (var node in nodes)
            {
                var frame = Transform3D.Identity;
                var at = ctx.Planes.FindByName(Devastator)!;
                foreach (string name in node.Key.Split('/', StringSplitOptions.RemoveEmptyEntries))
                {
                    at = ctx.Planes.ChildrenOf(at).First(c => c.Name == name);
                    frame *= at.Local ?? Transform3D.Identity;
                }

                // ⚠ A file winds its faces the other way round, as HdModelMeshes reads them.
                var surfaces = pack != "same" ? new[] { (Slab(2f, pack == "mirrored"), Material(Wing, 32)), (Slab(1f, false), Material(Panel, PanelSide)) }
                    : node.GroupBy(d => d.Texture).Select(t => (t.Select(d => d.Rest.Placed(frame.AffineInverse()).Reversed).ToList(), Material(t.Key, 32))).ToArray();
                Holder(tree, node.Key[(node.Key.LastIndexOf('/') + 1)..], frame, surfaces);
            }

            string file = Path.Combine(root, pack, "pack", "planes", Devastator, Devastator + ".glb");
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            ctx.Same((long)Error.Ok, (long)Tooling.GltfExporter.Export(tree, file), $"the {pack} pack's write result, {nodes.Count} node(s)");
            tree.Free();
        }
    }

    // A square of that side, seen from above and from below on a half of the texture each.
    private static List<PaintTriangle> Slab(float side, bool mirrored)
    {
        var faces = new List<PaintTriangle>();
        foreach (float y in new[] { 0f, 0.2f })
        {
            Vector3 At(int x, int z) => new(x * side, y, z * side);
            Vector2 Uv(int x, int z) => new((mirrored ? 1f - x : x) * 0.5f + (y > 0f ? 0.5f : 0f), z);
            var upper = new PaintTriangle(At(0, 0), At(1, 0), At(1, 1), Uv(0, 0), Uv(1, 0), Uv(1, 1), string.Empty, false);
            var lower = new PaintTriangle(At(0, 0), At(1, 1), At(0, 1), Uv(0, 0), Uv(1, 1), Uv(0, 1), string.Empty, false);
            faces.AddRange(y > 0f ? new[] { upper, lower } : new[] { upper.Reversed, lower.Reversed });
        }

        return faces;
    }

    private static StandardMaterial3D Material(string name, int side)
    {
        var image = Image.CreateEmpty(side, side, false, Image.Format.Rgb8);
        image.Fill(Picture);
        return new StandardMaterial3D { ResourceName = name, AlbedoTexture = TextureUpload.Create(image) };
    }

    private static void Holder(Node3D parent, string name, Transform3D frame, params (List<PaintTriangle> Faces, StandardMaterial3D Material)[] surfaces)
    {
        var mesh = new ArrayMesh();
        foreach (var (faces, material) in surfaces)
        {
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = faces.SelectMany(f => new[] { f.A, f.B, f.C }).ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = faces.SelectMany(f => Enumerable.Repeat(-f.Normal.Normalized(), 3)).ToArray();
            arrays[(int)Mesh.ArrayType.TexUV] = faces.SelectMany(f => new[] { f.Ua, f.Ub, f.Uc }).ToArray();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, material);
        }

        var holder = new Node3D { Name = name };
        holder.SetMeta(BuiltNode.NameMeta, name);
        holder.AddChild(new MeshInstance3D { Name = "mesh", Mesh = mesh });
        parent.AddChild(holder);
    }

    // What planes wear under a pack, read off the painter's textures.
    private sealed class Looks(TestContext ctx, TextureArchive textures, PatternLibrary library)
    {
        public static bool Is(Color at, byte[] rgb) => Math.Abs(at.R8 - rgb[0]) + Math.Abs(at.G8 - rgb[1]) + Math.Abs(at.B8 - rgb[2]) <= 3;

        public static IEnumerable<Image> Textures(Node model) => model.FindChildren("*", nameof(MeshInstance3D), recursive: true, owned: false).OfType<MeshInstance3D>()
            .Where(m => m.Mesh != null).SelectMany(m => Enumerable.Range(0, m.Mesh.GetSurfaceCount()).Select(m.Mesh.SurfaceGetMaterial)).OfType<ShaderMaterial>()
            .Select(s => s.GetShaderParameter("albedo_tex").As<Texture2D>()?.GetImage()).OfType<Image>();

        // Each skin's middle texel is the job's colour, or Fortune's red where there is none.
        public void Check(string what, HdModels pack, string job, params (string Skin, byte[]? Painted)[] skins)
        {
            HdModels.Current = pack;
            var scheme = PaintJobs.Current.WearItsOwn(new PaintScheme { Pattern = "FORTUNE", Color1 = Red }, job, Devastator);
            var builder = new PlaneBuilder(ctx.Planes, textures, scheme: scheme, patterns: library);
            var model = builder.Build(Devastator);
            foreach (var (skin, painted) in skins)
            {
                string texture = skin == Body ? "dev_fusalage" : skin;
                var image = builder.Painter!.Substitute(texture, null)?.GetImage();
                var at = image?.GetPixel(image.GetWidth() / 2, image.GetHeight() / 2) ?? default;
                ctx.Check(Is(at, painted ?? new[] { (byte)Red.R8, (byte)Red.G8, (byte)Red.B8 }), $"{what}: {skin} wears {(painted == null ? "Fortune" : "the job")} ({at.ToHtml(false)})");
            }

            model.Free();
        }
    }
}
