using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using CSVM.Extraction;
using CSVM.Flight.Airframe;
using CSVM.Flight.Hud;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using CSVM.Mech3.Scene;
using CSVM.Tooling;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>
/// That a model pack replacement swaps only the mesh a built node draws. The world half builds a
/// small chapter world of its own, so it runs the same over an extraction and the synthetic tree.
/// The plane half builds the run's airframe, and the flyout half builds a weapon's flyout body on the
/// world's scene builder. Each replaced node is compared with the same node built without a pack.
/// <see cref="HdModels.Current"/> is restored after every build.
/// </summary>
internal static class HdModelSwapSuites
{
    private const string Chapter = "C1";

    // The edge in pixels of the pane CheckMarkPixels draws a gunsight's mark into.
    private const int SightPane = 512;

    private const string ReplacedWorld = "probe_shed_body";
    private const string Unrelated = "probe_tank";
    private const string Terrain = "probe_ground";
    private const string Facade = "probe_facade";
    private const string Glow = "probe_glow";
    private const string FlyoutBody = "probe_flyout_body";
    private const string FlyoutFin = "probe_flyout_fin";
    private const string Crate = "probe_crate";
    private const string Sign = "probe_sign";
    private const string Hidden = "probe_hidden";
    private const string Unmatched = "probe_unmatched";

    // Original textures of the synthetic C1 archive, as a gamez material names them.
    private const string SkinTexture = "probe_skin.tif";
    private const string DecalTexture = "probe_panel.tif";

    // The replaced shed's glTF materials, one surface each, in file order.
    private const string SkinClamped = "PROBE_SKIN";
    private const string SkinTiled = "Probe_Skin.TGA";
    private const string PackPaint = "pack_paint";
    private const string PackGlass = "pack_glass";
    private const string PackLamp = "pack_lamp";

    // The side of pack_paint's own base-colour texture.
    private const int PaintSide = 8;

    // pack_paint's MASK cutoff.
    private const float PaintCutoff = 0.25f;

    // The partition grid of the suite's world: four cells of 100 m a side.
    private const float Cell = 100f;
    private const int Cells = 4;

    // The baseColorFactor pack_paint's texture is multiplied by.
    private static readonly Color PaintFactor = new(0.5f, 0.75f, 1f, 0.8f);

    // A box's six faces as indices into its eight corners, each wound as the data winds a face seen
    // from outside (the synthetic airframes' rule).
    private static readonly int[][] BoxFaces =
    {
        new[] { 0, 3, 2, 1 },
        new[] { 4, 5, 6, 7 },
        new[] { 0, 4, 7, 3 },
        new[] { 1, 2, 6, 5 },
        new[] { 3, 7, 6, 2 },
        new[] { 0, 1, 5, 4 },
    };

    [Suite("hd-model-livery",
        "a model pack's paint for an airframe under planes/<model>/, over a crimson.rof of four patterns, per material and "
        + "pattern: paint/PATA/sui_wing.BM beats every tint under PATA, paint/PATD/sui_wing.mask.png beats the all-pattern "
        + "paint/sui_wing.mask.png under PATD alone, which beats rig.json's tint block on sui_wing alone, the block paints its "
        + "other material sui_fin in place of crimson.rof's .BM, an uncovered skin keeps crimson.rof's .BM, and the "
        + "airframe's own paint keeps a pattern that ships none of its skins from missing it")]
    internal static void PackLivery(TestContext ctx)
    {
        TextureSet texturesPath = ctx.ChapterTextures(Chapter);
        ctx.RequireData(texturesPath, $"{Chapter} textures");
        using var textures = new TextureArchive(texturesPath);
        string root = Path.Combine(ctx.ScratchDir, "hd-model-livery");
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }

        const string Node = "suite_livery_plane";
        string folder = Path.Combine(root, "HDModels", "pack", "planes", Node);
        string paint = Path.Combine(folder, "paint");
        Directory.CreateDirectory(Path.Combine(paint, "PATA"));
        Directory.CreateDirectory(Path.Combine(paint, "PATD"));
        File.WriteAllBytes(Path.Combine(paint, "PATA", "sui_wing.BM"), FlatBm(4, 0));
        SavePng(Path.Combine(paint, "PATD"), "sui_wing.mask.png", Image.Format.Rgb8, new Color(0f, 1f, 1f));
        SavePng(paint, "sui_wing.mask.png", Image.Format.Rgb8, new Color(1f, 1f, 0f));
        SavePng(folder, "mask.png", Image.Format.Rgb8, new Color(0f, 1f, 0f));
        SavePng(folder, "detail.png", Image.Format.L8, Color.Color8(128, 128, 128));
        File.WriteAllText(Path.Combine(folder, "rig.json"),
            """{ "tint": { "mask": "mask.png", "detail": "detail.png", "materials": ["sui_wing", "sui_fin"] } }""");
        var rof = new Dictionary<string, byte[]>();
        foreach (string file in new[] { "PATA/sui_wing", "PATA/sui_tail", "PATB/sui_wing", "PATB/sui_fin", "PATB/sui_tail", "PATD/sui_wing", "PATC/oth_wing" })
        {
            rof[$"ASSETS/GRAPHICS/{file}.BM"] = FlatBm(4, 2);
        }
        var library = PatternLibrary.Load(RofFiles.Of(rof));
        using var pack = HdModels.Open(root, "HDModels");
        var livery = AirframeLivery.FromPack(pack, Node);
        ctx.Check(livery?.Tint != null, $"the pack's livery for {Node} loads with its tint");
        var baseImage = Image.CreateEmpty(4, 4, false, Image.Format.Rgba8);
        baseImage.Fill(new Color(0.2f, 0.2f, 0.2f));
        var original = TextureUpload.Create(baseImage);
        PlanePainter Painter(string pattern, AirframeLivery? with) => new(textures, library,
            new PaintScheme { Pattern = pattern, Color1 = new Color(1f, 0f, 0f), Color2 = new Color(0f, 1f, 0f), Color3 = new Color(0f, 0f, 1f) },
            "sui", with);
        string Painted(string pattern, string skin, AirframeLivery? with) =>
            Painter(pattern, with).Substitute(skin, original)?.GetImage()?.GetPixel(1, 1).ToHtml(false) ?? "none";
        foreach (var (pattern, skin, with, want, what) in new[]
        {
            ("pata", "sui_wing", livery, "ff0000", "paint/PATA's .BM (colour 1) over every tint and crimson.rof"),
            ("patd", "sui_wing", livery, "008080", "paint/PATD's part mask (half colour 2, half colour 3) over the all-pattern one"),
            ("patb", "sui_wing", livery, "808000", "the all-pattern part mask (half colour 1, half colour 2) over the tint block"),
            ("patb", "sui_fin", livery, "00ff00", "the tint block (colour 2) over crimson.rof, no part mask reaching it"),
            ("patb", "sui_tail", livery, "0000ff", "crimson.rof's .BM (colour 3) on a skin the pack does not paint"),
            ("pata", "sui_wing", null, "0000ff", "crimson.rof's .BM (colour 3) without the pack"),
        })
        {
            string got = Painted(pattern, skin, with);
            ctx.Check(got == want, $"{skin} under {pattern} paints {want}, {what}: got {got}");
        }

        ctx.Check(!Painter("patc", livery).PatternMissesAircraft && Painter("patc", null).PatternMissesAircraft,
            $"PATC ships no sui skin, yet the airframe's own paint keeps it from missing the aircraft");
    }

    /// <summary>A uniform <c>.BM</c> (<see cref="PaintBitmap"/>) of side <paramref name="size"/>: full shading,
    /// every texel in colour slot <paramref name="slot"/> (0-2), no overlay.</summary>
    internal static byte[] FlatBm(int size, int slot) => FlatBm(size, size, slot);

    /// <summary><see cref="FlatBm(int, int)"/> of <paramref name="width"/> by <paramref name="height"/>, each below 256.</summary>
    internal static byte[] FlatBm(int width, int height, int slot)
    {
        int n = width * height;
        var bytes = new byte[4 + (6 * n)];
        bytes[0] = (byte)height;
        bytes[2] = (byte)width;
        Array.Fill(bytes, (byte)255, 4, 3 * n);
        Array.Fill(bytes, (byte)255, 4 + ((3 + slot) * n), n);
        return bytes;
    }

    [Suite("paint-skin-alpha",
        "a painted skin keeps the original skin's alpha at 1x, 2x and 4x: over a hand-made 8x4 cut-out, an 8-bit "
        + "ramp and a 4-bit ramp, every painted texel carries the alpha of the original texel it lies in, the cut-out "
        + "holds 0 and 255 alone, the mip level at the original's size equals the 1x skin's alpha, and the 4-bit ramp is cut to its "
        + "top nibble under faithful graphics alone. An opaque original, and a size that is no "
        + "whole multiple of the original's (half, 1.5x, twice as wide alone), paint opaque")]
    internal static void PaintedAlpha(TestContext ctx)
    {
        const int Width = 8, Height = 4;

        // No two rows or columns alike, so a flipped or shifted copy fails.
        static byte Cut(int i) => (byte)(i % Width > i / Width ? 255 : 0);
        static byte Ramp(int i) => (byte)(i * 8);
        TextureImage Skin(string name, TextureArchive.AlphaClass alpha, int flags, Func<int, byte> at)
        {
            var pixels = new byte[Width * Height * 4];
            for (int i = 0; i < Width * Height; i++)
            {
                pixels[(i * 4) + 3] = at(i);
            }

            return new TextureImage(name, null, Width, Height, alpha, flags, true, pixels);
        }

        // Render-flags bit 3 is the 8-bit alpha upload (docs/org/textures.md).
        using var textures = new TextureArchive(new TextureSet("probe", new[]
        {
            Skin("sui_cut", TextureArchive.AlphaClass.Full, 0, Cut),
            Skin("sui_soft", TextureArchive.AlphaClass.Full, 8, Ramp),
            Skin("sui_four", TextureArchive.AlphaClass.Full, 0, Ramp),
            new TextureImage("sui_flat", null, Width, Height, TextureArchive.AlphaClass.None, 0, false, new byte[Width * Height * 3]),
        }));
        PlanePainter Painter(int w, int h) => new(textures, PatternLibrary.Empty, new PaintScheme { Pattern = "pata" }, "sui",
            new AirframeLivery(null, new[] { "sui_cut", "sui_soft", "sui_four", "sui_flat" }.Select(s => $"paint/PATA/{s}.BM"), _ => FlatBm(w, h, 0)));
        static byte[] Alpha(Image image, int level)
        {
            var data = image.GetData();
            int start = (int)image.GetMipmapOffset(level);
            return Enumerable.Range(0, Math.Max(1, image.GetWidth() >> level) * Math.Max(1, image.GetHeight() >> level))
                .Select(i => data[start + (i * 4) + 3]).ToArray();
        }

        void Check(ImageTexture? painted, string skin, int scale, Func<int, byte> want, string when)
        {
            using var image = painted?.GetImage();
            if (image == null || image.GetWidth() != Width * scale || image.GetHeight() != Height * scale)
            {
                ctx.Check(false, $"{skin} {when} paints at {scale}x, got {image?.GetWidth()}x{image?.GetHeight()}");
                return;
            }

            var alpha = Alpha(image, 0);
            int wrong = Enumerable.Range(0, alpha.Length)
                .Count(i => alpha[i] != want((i / image.GetWidth() / scale * Width) + (i % image.GetWidth() / scale)));
            ctx.Check(wrong == 0, $"{skin} {when} at {scale}x carries the original's alpha, {wrong} of {alpha.Length} texels differ");
            int level = scale == 4 ? 2 : scale - 1;
            var small = Alpha(image, level);
            ctx.Check(small.SequenceEqual(Enumerable.Range(0, Width * Height).Select(want)),
                $"{skin} {when} at {scale}x has the 1x skin's alpha on mip level {level}: {string.Join(' ', small)}");
        }

        static byte Nibble(int i) => (byte)((Ramp(i) >> 4) * 17);
        bool standing = GraphicsMode.Enhanced;
        try
        {
            foreach (int scale in new[] { 1, 2, 4 })
            {
                GraphicsMode.Set(false);
                var painter = Painter(Width * scale, Height * scale);
                Check(painter.Substitute("sui_cut", textures.Find("sui_cut")), "sui_cut", scale, Cut, "faithful");
                Check(painter.Substitute("sui_soft", textures.Find("sui_soft")), "sui_soft", scale, Ramp, "faithful");
                Check(painter.Substitute("sui_four", textures.Find("sui_four")), "sui_four", scale, Nibble, "faithful");
                Check(painter.Substitute("sui_flat", textures.Find("sui_flat")), "sui_flat", scale, _ => 255, "faithful");
                GraphicsMode.Set(true);
                Check(Painter(Width * scale, Height * scale).Substitute("sui_four", textures.Find("sui_four")), "sui_four", scale, Ramp, "enhanced");
            }

            foreach (var (w, h) in new[] { (Width / 2, Height / 2), (Width * 3 / 2, Height * 3 / 2), (Width * 2, Height) })
            {
                using var image = Painter(w, h).Substitute("sui_cut", textures.Find("sui_cut"))?.GetImage();
                ctx.Check(image?.GetWidth() == w && image.GetHeight() == h && Alpha(image, 0).All(a => a == 255),
                    $"a {w}x{h} skin over the {Width}x{Height} cut-out paints opaque at its own size");
            }
        }
        finally
        {
            GraphicsMode.Set(standing);
        }
    }

    [Suite("hd-model-swap",
        "a model pack replacement swaps the mesh SceneBuilder draws for a world node by its chapter key, "
        + "a plane node by its airframe key and a flyout body node by its bare name; each keeps its "
        + "name and index metas, transform, colliders and node_bias as built without the pack, and the plane's hulls, ground shadow and damage-panel centre stay the gamez model's, unless the airframe's own shadow file (never a bare or chapter one, nor one over the triangle cap) gives the shadow's still shape; a "
        + "terrain tile, a facade and a glow sprite named in the pack keep their gamez models, an "
        + "unrelated node is untouched, and a builder with no chapter or airframe replaces nothing. "
        + "A replaced surface wears the remake's shader: a glTF material named after an original "
        + "texture takes the very material an original surface of it takes, clamped by its own UVs, "
        + "and repaints with it, unlit where the file says so; any other takes the file's base colour times its texture, "
        + "two-sided, cut at its alphaCutoff, blended or unlit as glTF says, follows a graphics-mode switch, and the "
        + "shared import keeps its own materials. Replacement surfaces count in the surface census and drop under --hide-alpha, "
        + "and a fullbright builder keeps their arrays for the world's merge. "
        + "A glTF export of an original node, put unedited into the pack, wears that node's original material. "
        + "A decal surface draws at the highest priority its original polygons have, a matched node holding no "
        + "mesh draws nothing and keeps its bindings, and a file with no usable mesh draws the gamez model. "
        + "A meshless root's file replaces the generic-named leaves below that root alone, a repeated name by the "
        + "names between, before a leaf's own bare file, and never a leaf it does not name; the replaced "
        + "subtree's target centre, objective site and effect box read the gamez models")]
    internal static void SwapSuite(TestContext ctx)
    {
        ctx.RequireData(ctx.Zrdr, $"zrdr archive");
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        TextureSet texturesPath = ctx.ChapterTextures(Chapter);
        ctx.RequireData(texturesPath, $"{Chapter} textures");

        var weapons = WeaponDefs.Load(ctx.Zrdr, null);
        var weapon = weapons.All.FirstOrDefault(w => w.Flyout?.Model != null);
        ctx.Check(weapon != null, $"the weapon catalogue holds a weapon with a flyout model");
        if (weapon == null)
        {
            return;
        }

        var planesGamez = ctx.Planes;
        using var textures = new TextureArchive(WithProbeTextures(ctx, texturesPath));
        string planeNode = PlaneMeshNode(planesGamez, textures, ctx.PlaneName);
        ctx.Check(planeNode.Length > 0, $"{ctx.PlaneName} carries a mesh node to replace");
        if (planeNode.Length == 0)
        {
            return;
        }

        string root = Path.Combine(ctx.ScratchDir, "hd-model-swap");
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }

        string pack = Path.Combine(root, "HDModels", "pack");
        foreach (string key in new[]
        {
            $"{Chapter}/{ReplacedWorld}", $"{Chapter}/{Terrain}", $"{Chapter}/{Facade}", $"{Chapter}/{Glow}",
            $"planes/{ctx.PlaneName}/{planeNode}", FlyoutBody,
        })
        {
            var materials = key.EndsWith(ReplacedWorld, StringComparison.Ordinal) ? ShedMaterials() : null;
            string file = Path.Combine(pack, key + ".glb");
            ctx.Same((long)Error.Ok, (long)WriteModel(file, key[(key.LastIndexOf('/') + 1)..], materials),
                $"{key}.glb write result");
        }

        ctx.Same((long)Error.Ok, (long)WriteModel(Path.Combine(pack, Chapter, Sign + ".glb"), Sign, SignMaterials()), $"{Sign}.glb write result");
        // Godot's writer gives a meshless file an empty buffer its reader refuses, so these two are
        // written by hand: one node each, no mesh.
        foreach (var (file, node) in new[] { (Hidden, Hidden), (Unmatched, "probe_other") })
        {
            File.WriteAllText(Path.Combine(pack, Chapter, file + ".gltf"),
                $"{{\"asset\":{{\"version\":\"2.0\"}},\"scene\":0,\"scenes\":[{{\"nodes\":[0]}}],\"nodes\":[{{\"name\":\"{node}\"}}]}}");
        }

        using var none = HdModels.Open(root, "no-such-pack");
        using var models = HdModels.Open(root, "HDModels");
        CheckWorld(ctx, textures, weapon, none, models);
        CheckPlane(ctx, planesGamez, textures, planeNode, none, models);
        CheckPackShadow(ctx, planesGamez, textures, root, none);
        CheckExportRoundTrip(ctx, WorldGamez(weapon.Flyout!.Model!), textures, none, root);
        CheckPriorityAndEmpty(ctx, WorldGamez(weapon.Flyout!.Model!), textures, none, models);
        CheckScope(ctx, textures, root);
    }

    [Suite("hd-model-cockpit1",
        "the cockpit1 interior takes the airframe's pack scope: planes/<model>/cockpit1.glb, the airframe's root file and a "
        + "per-node file each replace the one interior node they name, built on the interior's own builder, a texture-named "
        + "surface wears a material in PlaneBuilder.InteriorMaterials, the gauge bind finds the same needles, lamps, readouts, "
        + "belts and zones as without the pack, and a pack holding only an exterior node replaces no interior node. "
        + "A bare file named like the interior node replaces nothing in the interior while a bare exterior file still reaches the airframe. "
        + "The aircraft export writes cockpit1.glb beside the airframe file, root cockpit1 at identity, and leaves the interior "
        + "out of the airframe file; put unedited into a pack it replaces every meshed interior node with the original's triangle "
        + "count, bounds in the node's frame, texture names, unlit surfaces and each textured surface's draw priority. A "
        + "cockpit1.glb holding one of the airframe's own control surfaces adds it to the interior, driven about its origin, and "
        + "the wing lights then keep their own places; one holding cockpit controls adds those, moved by the pilot's input")]
    internal static void CockpitInteriorSwap(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        TextureSet texturesPath = ctx.ChapterTextures(Chapter);
        ctx.RequireData(texturesPath, $"{Chapter} textures");
        var planesGamez = ctx.Planes;
        using var textures = new TextureArchive(texturesPath);
        string plane = ctx.PlaneName;
        string root = Path.Combine(ctx.ScratchDir, "hd-model-cockpit1");
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }

        using var none = HdModels.Open(root, "no-such-pack");
        var (plainBuilder, plainModel) = BuildInterior(planesGamez, textures, plane, none);
        var plainInterior = plainBuilder.CockpitInterior;
        ctx.Check(plainInterior != null, $"{plane} builds a cockpit1 interior");
        if (plainInterior == null)
        {
            plainModel.Free();
            return;
        }

        // A gauge face where the airframe has one, so the bind is read over a replaced gauge part.
        // Its driven zones are gamez children the replacement must leave drawn.
        var target = FindNamedMesh(plainInterior, "damageindicator")
            ?? Nodes(plainInterior).FirstOrDefault(n => n != plainInterior && n.Visible && DrawnMesh(n) != null);
        string exterior = PlaneMeshNode(planesGamez, textures, plane);
        ctx.Check(target != null && exterior.Length > 0, $"{plane} carries an interior and an exterior mesh node");
        if (target == null || exterior.Length == 0)
        {
            plainModel.Free();
            return;
        }

        string node = BuiltNode.NameOf(target);
        int index = target.GetMeta(BuiltNode.IndexMeta).AsInt32();
        string texture = DrawnMesh(target)!.SurfaceGetMaterial(0)?.ResourceName ?? string.Empty;
        var materials = new[] { (new StandardMaterial3D { ResourceName = texture.Length > 0 ? texture : PackPaint }, 1f) };
        var plainPanel = CockpitGauges.Bind(plainBuilder);
        ctx.Check(ctx.SyntheticData || plainPanel is { NeedleCount: > 0, BeltCount: > 0 },
            $"the pack-free interior binds its gauges needles={plainPanel?.NeedleCount} belts={plainPanel?.BeltCount}");
        try
        {
            foreach (var (pack, file, holder) in new[]
            {
                ("Cockpit", "cockpit1", node), ("Root", plane, node), ("NodeFile", node, node), ("Exterior", exterior, exterior),
            })
            {
                ctx.Same((long)Error.Ok, (long)WriteModel(Path.Combine(root, pack, "pack", "planes", plane, file + ".glb"), holder, materials),
                    $"{pack}: planes/{plane}/{file}.glb write result");
                using var models = HdModels.Open(root, pack);
                var (builder, model) = BuildInterior(planesGamez, textures, plane, models);
                try
                {
                    CheckInterior(ctx, pack, builder, model, plainPanel, pack == "Exterior" ? null : (index, texture));
                }
                finally
                {
                    model.Free();
                }
            }

            // Bare files named like the interior node and an exterior node: the airframe takes its own, the interior none.
            foreach (string file in new[] { node, exterior })
            {
                ctx.Same((long)Error.Ok, (long)WriteModel(Path.Combine(root, "Bare", "pack", file + ".glb"), file, materials),
                    $"Bare: {file}.glb write result");
            }

            using (var bare = HdModels.Open(root, "Bare"))
            {
                var (builder, model) = BuildInterior(planesGamez, textures, plane, bare);
                CheckInterior(ctx, "Bare", builder, model, plainPanel, null);
                model.Free();
            }

            CheckInteriorRoundTrip(ctx, planesGamez, textures, plane, plainModel, plainInterior, root);
            ctx.Check(!plainBuilder.InteriorHoldsAirframe, $"without a pack the interior carries none of the airframe's surfaces");
            CheckAddedSurface(ctx, planesGamez, textures, plane, plainModel, plainInterior, root, materials);
            CheckAddedControls(ctx, planesGamez, textures, plane, root);
        }
        finally
        {
            plainModel.Free();
        }
    }

    // A replaced or rig-arranged cockpit1 under the stereo build draws as the stock one. Able to fail: a
    // round trip keeping its head plate, or a reticle left at the original glass's place.
    [Suite("hd-model-cockpit1-stereo",
        "under the stereo build the unedited cockpit1.glb round trip draws as the stock interior: the replaced node's head "
        + "plate is cut by shape, leaving as many triangles as stock, and its one collimated reticle reads the glass as stock's "
        + "does; a rig table moving the glass, and a pack's texture-named glass surface at a new place, each put the reticle in "
        + "the moved glass's plane with the same texel at its centre; a per-plane interior scale sets the mount, leaves the "
        + "interior-unit poses and the reticle as they are, and the seated eye offset adds as on stock. On every player airframe "
        + "the stock gunsight shows one mark on the guns' line, whole over the eye box round the seated eye; drawn for each eye "
        + "of a moved and turned head it is the seated mark times one strength, never cut")]
    internal static void CockpitInteriorStereo(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        TextureSet texturesPath = ctx.ChapterTextures(Chapter);
        ctx.RequireData(texturesPath, $"{Chapter} textures");
        var gamez = ctx.Planes;
        using var textures = new TextureArchive(texturesPath);
        string plane = ctx.PlaneName;
        // The stereo shader reads the eye feed's globals; declared without making the run stereo.
        XrCockpit.DeclareEyeGlobals();
        var cockpit1 = gamez.FindByName(plane)?.Children.Select(c => gamez.Nodes[c])
            .FirstOrDefault(n => n.Name.Equals("cockpit1", StringComparison.OrdinalIgnoreCase));
        var plate = cockpit1 == null ? new HashSet<GameZPolygon>() : CockpitPlate.Find(gamez, cockpit1);
        var glasses = cockpit1 == null ? new List<GunsightReticle.Glass>() : GunsightReticle.Find(gamez, cockpit1);
        ctx.Check(plate.Count > 0 && glasses.Count == 1, $"{plane}'s cockpit1 carries a head plate of {plate.Count} polygons and {glasses.Count} sight glass");
        if (plate.Count == 0 || glasses.Count != 1)
        {
            return;
        }

        string root = Path.Combine(ctx.ScratchDir, "hd-model-cockpit1-stereo");
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }

        // The export an author's F10 makes, from the flat build.
        using var none = HdModels.Open(root, "no-such-pack");
        var (_, flatModel) = BuildInterior(gamez, textures, plane, none);
        string tripFolder = Path.Combine(root, "RoundTrip", "pack", "planes", plane);
        string airframe = Path.Combine(tripFolder, plane + ".glb");
        Directory.CreateDirectory(tripFolder);
        ctx.Same((long)Error.Ok, (long)GltfExporter.Export(flatModel, airframe, cockpitPath: GltfExporter.CockpitPathBeside(airframe)),
            $"the aircraft export write result");
        flatModel.Free();

        var (stock, stockModel) = BuildInterior(gamez, textures, plane, none, xr: true);
        try
        {
            ctx.Check(stock.InteriorOmittedPolygons == plate.Count && stock.ReplacedPlateTriangles == 0,
                $"stock: the head plate's {stock.InteriorOmittedPolygons} polygons are omitted, no triangle cut");
            // A headless renderer keeps no glass pixels to split, so no reticle is built and its checks drop out.
            bool headless = stock.GunsightReticles == 0 && DisplayServer.GetName() == SuiteRender.Headless;
            var look = headless ? null : Reticle(ctx, "stock", stock);
            if (headless)
            {
                ctx.Note($"headless: no reticle overlay is built, so the reticle checks drop out");
            }
            else if (look == null)
            {
                return;
            }

            CheckEyeBoxes(ctx, gamez, textures, none);
            var centre = CockpitTransplant.GlassFrame(glasses)!.Value.Origin;
            // A moved glass keeps its authored size, so it is held against the gamez polygon.
            GunsightReticle.Look? authored = headless ? null : GunsightReticle.Look.For(glasses[0].Corners, glasses[0].Uvs);
            CheckStereoRoundTrip(ctx, gamez, textures, plane, root, stock, look, plate.Sum(p => p.VertexIndices.Count - 2));
            var moved = new Vector3(1.5f, -0.75f, 0.5f);
            string rig = $$"""{ "cockpit": { "gauges": { "glass": { "position": [{{Num(centre.X + moved.X)}}, {{Num(centre.Y + moved.Y)}}, {{Num(centre.Z + moved.Z)}}] } } } }""";
            Directory.CreateDirectory(Path.Combine(root, "Moved", "pack", "planes", plane));
            File.WriteAllText(Path.Combine(root, "Moved", "pack", "planes", plane, "rig.json"), rig);
            using (var pack = HdModels.Open(root, "Moved"))
            {
                var (built, model) = BuildInterior(gamez, textures, plane, pack, xr: true);
                CheckMovedReticle(ctx, "table", built, authored, centre, moved);
                model.Free();
            }

            // The pack's file is cut from the stereo stock glass, so that is the one it is held against.
            CheckPackGlass(ctx, gamez, textures, plane, root, stock, look,
                headless ? centre : GunsightReticle.Bounds(GunsightReticle.Drawn(stock.CockpitInterior!, stock.InteriorMaterials)[0].Corners).GetCenter());
            // The round trip and the table together, at a per-plane scale.
            File.WriteAllText(Path.Combine(tripFolder, "rig.json"), rig);
            using (var both = HdModels.Open(root, "RoundTrip"))
            {
                CheckScaledMount(ctx, gamez, textures, plane, both, stock, authored, centre, moved);
            }
        }
        finally
        {
            stockModel.Free();
        }
    }

    // The export's cockpit1.glb, put unedited into a pack, redraws every meshed interior node as the
    // original. The airframe file holds no interior node.
    // The world half's gamez names the synthetic C1 archive's textures. Over an extraction they join
    // the chapter's own, which win a shared name, so the plane and the flyout keep their real skins.
    private static TextureSet WithProbeTextures(TestContext ctx, TextureSet chapter) =>
        ctx.SyntheticData ? chapter
            : new TextureSet(chapter.Archive, chapter.Images.Concat(SyntheticTextures.For(Chapter).Images).ToList());

    // A cockpit1.glb holding one of the airframe's own surfaces hangs it on the interior, driven about its origin.
    // Able to fail: a surface pivoting on its leading edge, or a light left on the original interior's seat.
    private static void CheckAddedSurface(TestContext ctx, GameZ gamez, TextureArchive textures, string plane, Node3D plainModel,
        Node3D plainInterior, string root, (StandardMaterial3D, float)[] materials)
    {
        static bool Named(Node3D n, string name) => n.Name.ToString().Equals(name, StringComparison.OrdinalIgnoreCase);
        var outside = Nodes(plainModel).FirstOrDefault(n => !WorldAndToolSuites.IsUnder(n, plainInterior) && DrawnMesh(n) != null
            && ControlSurfaces.Classify(n.Name) != ControlSurfaces.Kind.None && !Nodes(plainInterior).Any(i => Named(i, n.Name)));
        if (outside == null)
        {
            ctx.Note($"{plane} has no outside control surface its interior lacks, so the added surface is not judged");
            return;
        }

        string name = outside.Name;
        ctx.Same((long)Error.Ok, (long)WriteModel(Path.Combine(root, "Surface", "pack", "planes", plane, "cockpit1.glb"), name, materials),
            $"Surface: cockpit1.glb write result");
        using var pack = HdModels.Open(root, "Surface");
        var (builder, model) = BuildInterior(gamez, textures, plane, pack);
        try
        {
            var added = builder.CockpitInterior is { } interior ? interior.GetChildren().OfType<Node3D>().Where(n => Named(n, name)).ToList() : new List<Node3D>();
            ctx.Check(builder.InteriorHoldsAirframe && added.Count == 1 && DrawnMesh(added[0]) != null && !added[0].HasMeta(BuiltNode.IndexMeta),
                $"Surface: the interior gains {name} once, drawn and outside the gamez index count={added.Count}");
            if (added.Count != 1)
            {
                return;
            }

            var rest = added[0].Transform;
            var animator = CSVM.Flight.Airframe.ControlSurfaceAnimator.Build(model);
            animator?.Advance(5.0, new FlightInput { Roll = 1f, Pitch = 1f, Yaw = 1f }, animate: true);
            ctx.Check(!added[0].Basis.IsEqualApprox(rest.Basis) && added[0].Position.IsEqualApprox(rest.Origin),
                $"Surface: {name} deflects about its own origin at={added[0].Position} rest={rest.Origin}");
            var reseat = CSVM.Flight.Hud.CockpitReseat.Bind(model, builder.CockpitInterior, plane, holdsAirframe: true);
            var seats = reseat?.Copies.Select(c => (Copy: c, Source: builder.WingFlares.FirstOrDefault(f => c.Name.ToString() == $"cockpit_{f.Name}"))).ToList();
            ctx.Check(seats == null ? builder.WingFlares.Count == 0 : seats.Count == builder.WingFlares.Count && seats.All(s => s.Source != null
                    && WorldAndToolSuites.AirframeTransform(s.Copy, model).Origin.DistanceTo(WorldAndToolSuites.AirframeTransform(s.Source, model).Origin) < 0.01f),
                $"Surface: every wing light's copy stands at its light's own place lights={builder.WingFlares.Count} copies={seats?.Count}");
        }
        finally
        {
            model.Free();
        }
    }

    // A cockpit1.glb's own controls hang on the interior, one riding on another where the file nests them, and move
    // with the pilot's input. Able to fail: a trigger drawn twice, left behind by its stick, or a lever turning the wrong way.
    private static void CheckAddedControls(TestContext ctx, GameZ gamez, TextureArchive textures, string plane, string root)
    {
        string path = Path.Combine(root, "Controls", "pack", "planes", plane, "cockpit1.glb");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var file = new Node3D { Name = "file" };
        Node3D Part(string name, Vector3 at, Node3D parent)
        {
            var part = new Node3D { Name = name, Position = at };
            part.SetMeta(BuiltNode.NameMeta, name);
            part.AddChild(new MeshInstance3D { Name = "mesh", Mesh = new BoxMesh { Size = Vector3.One, Material = new StandardMaterial3D { ResourceName = PackPaint } } });
            parent.AddChild(part);
            return part;
        }

        var stickAt = new Vector3(0, -20, -9);
        Part("control_trigger", new Vector3(0, 10, 0), Part("control_stick", stickAt, file));
        foreach (string name in new[] { "control_pedal_left", "control_pedal_right", "control_throttle", "control_nitro" })
            Part(name, new Vector3(4, -20, -15), file);
        ctx.Same((long)Error.Ok, (long)GltfExporter.Export(file, path), $"Controls: cockpit1.glb write result");
        file.Free();

        using var pack = HdModels.Open(root, "Controls");
        var (builder, model) = BuildInterior(gamez, textures, plane, pack);
        try
        {
            var parts = builder.CockpitInterior!.FindChildren(SceneBuilder.CockpitControlPrefix + "*", "Node3D", recursive: true, owned: false)
                .Cast<Node3D>().ToDictionary(n => n.Name.ToString());
            var animator = CSVM.Flight.Airframe.CockpitControlAnimator.Build(builder.CockpitInterior);
            ctx.Check(animator != null && parts.Count == 6 && parts.Values.All(p => (DrawnMesh(p)?.GetFaces().Length ?? 0) == 36),
                $"Controls: the interior gains the file's six controls, each drawing its own box only count={parts.Count}");
            if (animator == null || parts.Count != 6)
                return;

            var (stick, trigger) = (parts["control_stick"], parts["control_trigger"]);
            ctx.Check(trigger.GetParent() == stick && stick.Position.IsEqualApprox(stickAt), $"Controls: the trigger rides on the stick, which stands at the file's place at={stick.Position}");
            Vector3 Top(string name) => parts[name].Transform * Vector3.Up - parts[name].Position;
            animator.Advance(10.0, new FlightInput { Pitch = 1f, Roll = 1f, Yaw = 1f, Boost = true }, throttle: 0f, trigger: true);
            // x is right, y up and z aft, so a pull brings the top aft and a left roll to the left.
            ctx.Check(Top("control_stick") is { Z: > 0.05f, X: < -0.05f }, $"Controls: pull and left roll tilt the stick aft and left top={Top("control_stick")}");
            ctx.Check(Top("control_pedal_left").Z < -0.05f && Top("control_pedal_right").Z > 0.05f, $"Controls: left rudder pushes the left pedal forward and brings the right one back");
            ctx.Check(Top("control_throttle").Z > 0.05f && Top("control_nitro").Z > 0.05f && Top("control_trigger").Z > 0.05f, $"Controls: a closed throttle stands aft, nitro and trigger are pulled");
            animator.Advance(10.0, default, throttle: 1f, trigger: false);
            ctx.Check(Top("control_throttle").Z < -0.05f && Top("control_stick").IsEqualApprox(Vector3.Up) && Top("control_trigger").IsEqualApprox(Vector3.Up),
                $"Controls: full throttle stands forward, stick and trigger return to rest top={Top("control_stick")}");
        }
        finally
        {
            model.Free();
        }
    }

    private static void CheckInteriorRoundTrip(TestContext ctx, GameZ gamez, TextureArchive textures, string plane,
        Node3D plainModel, Node3D plainInterior, string root)
    {
        string airframe = Path.Combine(root, "RoundTrip", "pack", "planes", plane, plane + ".glb");
        string cockpit = GltfExporter.CockpitPathBeside(airframe);
        Directory.CreateDirectory(Path.GetDirectoryName(airframe)!);
        ctx.Same((long)Error.Ok, (long)GltfExporter.Export(plainModel, airframe, cockpitPath: cockpit), $"the aircraft export write result");
        ctx.Check(Path.GetFileName(cockpit) == "cockpit1.glb" && File.Exists(cockpit), $"the export writes {cockpit}");
        var airframeNodes = GltfNodes(airframe);
        ctx.Check(airframeNodes.Count > 0 && !airframeNodes.Any(n => n.ResourceName == "cockpit1"),
            $"the airframe file holds no cockpit1 node nodes={airframeNodes.Count}");
        var cockpitRoot = GltfNodes(cockpit).FirstOrDefault();
        ctx.Check(cockpitRoot is { ResourceName: "cockpit1" } && cockpitRoot.Xform.IsEqualApprox(Transform3D.Identity),
            $"cockpit1.glb's root is cockpit1 at identity root={cockpitRoot?.ResourceName} xform={cockpitRoot?.Xform}");

        using var trip = HdModels.Open(root, "RoundTrip");
        var (builder, model) = BuildInterior(gamez, textures, plane, trip);
        try
        {
            var meshed = Nodes(plainInterior).Where(n => DrawnMesh(n) != null).ToList();
            int replaced = 0;
            var wrong = new List<string>();
            foreach (var original in meshed)
            {
                int index = original.GetMeta(BuiltNode.IndexMeta).AsInt32();
                var packed = builder.CockpitInterior is { } interior ? ByIndex(interior, index) : null;
                var a = DrawnMesh(original)!;
                var b = DrawnMesh(packed);
                if (MeshChild(packed)?.HasMeta(BuiltNode.GamezMeshMeta) != true || b == null)
                {
                    continue;
                }

                replaced++;
                if (TriangleCount(a) != TriangleCount(b) || !a.GetAabb().IsEqualApprox(b.GetAabb())
                    || !TextureNames(a).SetEquals(TextureNames(b)) || Biases(a) != Biases(b))
                {
                    wrong.Add($"{BuiltNode.NameOf(original)}#{index} triangles={TriangleCount(a)}/{TriangleCount(b)} aabb={a.GetAabb()}/{b.GetAabb()} textures={string.Join(",", TextureNames(a))}/{string.Join(",", TextureNames(b))} bias={Biases(a)}/{Biases(b)}");
                }
            }

            ctx.Check(meshed.Count > 0 && replaced == meshed.Count,
                $"the round trip replaces every meshed interior node replaced={replaced}/{meshed.Count}");
            ctx.Check(wrong.Count == 0,
                $"each replaced interior node keeps its triangle count, bounds in its frame, texture names, unlit surfaces and surface draw priorities; differing:{string.Join("; ", wrong.Take(8))}");
        }
        finally
        {
            model.Free();
        }
    }

    private static void CheckStereoRoundTrip(TestContext ctx, GameZ gamez, TextureArchive textures, string plane, string root,
        PlaneBuilder stock, GunsightReticle.Look? look, int plateTriangles)
    {
        using var trip = HdModels.Open(root, "RoundTrip");
        var (built, model) = BuildInterior(gamez, textures, plane, trip, xr: true);
        try
        {
            ctx.Check(built.ReplacedPlateTriangles == plateTriangles,
                $"round trip: the replaced node's head plate is cut by shape, {built.ReplacedPlateTriangles} of its {plateTriangles} triangles");
            int want = Triangles(stock.CockpitInterior!), got = Triangles(built.CockpitInterior!);
            ctx.Check(want == got, $"round trip: the stereo interior draws as many triangles as stock {got}/{want}");
            ctx.Note($"round trip: {built.ReplacedPlateTriangles} head plate triangles cut, {got} interior triangles drawn against stock's {want}");
            if (look is { } reference && Reticle(ctx, "round trip", built) is { } seen)
            {
                ctx.Check(SameLook(seen, reference) && ReticleParam(built, "aim").IsEqualApprox(ReticleParam(stock, "aim")),
                    $"round trip: the reticle reads the glass as stock's does, plane {seen.N} at {seen.H:0.####} against {reference.N} at {reference.H:0.####}");
            }
        }
        finally
        {
            model.Free();
        }
    }

    // Every player airframe's stock gunsight as its seated head sees it. One mark, on the guns' line, in a
    // glass standing in the gamez polygon's plane and enlarged about its foot. The eye box is read off
    // GunsightReticle.Sight, and three airframes of different sights are drawn and read back in pixels.
    private static void CheckEyeBoxes(TestContext ctx, GameZ gamez, TextureArchive textures, HdModels none)
    {
        if (DisplayServer.GetName() == SuiteRender.Headless)
        {
            ctx.Note($"headless: no reticle overlay is built, so the per-airframe gunsight check drops out");
            return;
        }

        var seats = VrCockpits.Load();
        foreach (var (plane, _) in MarkerRig.PlayerAirframes)
        {
            var seat = seats.For(plane);
            var (built, root) = BuildInterior(gamez, textures, plane, none, xr: true, factor: seat.InteriorScaleFactor, seat: seat.EyeOffsetInAircraft);
            try
            {
                var interior = built.CockpitInterior!;
                var authored = GunsightReticle.Find(gamez, gamez.FindByName(plane)!.Children.Select(c => gamez.Nodes[c])
                    .First(n => n.Name.Equals("cockpit1", StringComparison.OrdinalIgnoreCase)))[0];
                var glass = GunsightReticle.Drawn(interior, built.InteriorMaterials).Single();
                var was = GunsightReticle.Bounds(authored.Corners);
                var now = GunsightReticle.Bounds(glass.Corners);
                float scale = now.Size.X / was.Size.X;
                float foot = (now.Position.Y - was.Position.Y) * seat.InteriorScale * 1000f;
                ctx.Check(built.GunsightReticles == 1 && scale is >= 1f and <= GunsightReticle.MaxGlassScale + 1e-4f
                        && Mathf.IsEqualApprox(now.Size.Y, was.Size.Y * scale, 1e-3f)
                        && Mathf.Abs(now.GetCenter().X - was.GetCenter().X) < 1e-3f && Mathf.Abs(now.Position.Z - was.Position.Z) < 1e-3f,
                    $"{plane}: one mark, its glass {scale:0.##} times the authored one about its foot, {foot:0.#} mm from the authored foot");

                var eye = built.InteriorEye + (seat.EyeOffsetInAircraft / seat.InteriorScale);
                var sight = GunsightReticle.Sight.For(glass, built.InteriorEye)!.Value;
                float Reach(Vector3 to)
                {
                    int mm = 0;
                    while (mm < 300 && sight.Margin(eye + (to * (mm + 1) * 0.001f / seat.InteriorScale), seat.InteriorScale) >= GunsightReticle.FadeM - 1e-5f)
                    {
                        mm++;
                    }

                    return mm;
                }

                var (left, right, up, down) = (Reach(Vector3.Left), Reach(Vector3.Right), Reach(Vector3.Up), Reach(Vector3.Down));
                ctx.Note($"eye box {plane}: glass x{scale:0.##} foot {foot:0.#} mm, whole mark for left {left:0} right {right:0} up {up:0} down {down:0} mm");
                ctx.Check(sight.Aim.IsEqualApprox(Vector3.Forward) && Mathf.Min(left, Mathf.Min(right, up)) >= (GunsightReticle.EyeBoxM * 1000f) - 1f,
                    $"{plane}: the mark stands on the guns' line, whole and at full strength {GunsightReticle.EyeBoxM * 1000f:0} mm to either side and up ({left:0}, {right:0}, {up:0}; down {down:0})");
                ctx.Check(down >= (GunsightReticle.FadeM * 1000f) - 1f, $"{plane}: a head settling by the fade's length still sees the whole mark ({down:0} mm down)");
                if (plane is "player_kestrel" or "player_warhawk" or "player_peacemaker")
                {
                    CheckMarkPixels(ctx, plane, interior, root, seat, sight, eye);
                }
            }
            finally
            {
                root.Free();
            }
        }
    }

    // The mark drawn for each eye as the head moves and turns, against the seated head's picture. Every
    // picture must be that one times a single factor: no part missing, no shift, and both eyes alike.
    private static void CheckMarkPixels(TestContext ctx, string plane, Node3D interior, Node3D model, VrCockpit seat,
        GunsightReticle.Sight sight, Vector3 eye)
    {
        const float fov = 10f, halfIpd = 0.032f;
        var pane = new SubViewport
        {
            Size = new Vector2I(SightPane, SightPane),
            OwnWorld3D = true,
            World3D = new World3D(),
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            RenderTargetClearMode = SubViewport.ClearMode.Always,
        };
        using var black = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.Black };
        var camera = new Camera3D { Fov = fov, Near = 0.01f, Current = true, Environment = black };
        var aircraft = new Node3D { Name = "sight-aircraft" };
        pane.AddChild(camera);
        pane.AddChild(aircraft);
        ctx.Host.AddChild(pane);
        aircraft.AddChild(model);
        try
        {
            foreach (var mesh in model.FindChildren("*", "GeometryInstance3D", recursive: true, owned: false).OfType<GeometryInstance3D>())
            {
                mesh.Transparency = 0f;
                mesh.Layers = mesh.Name.ToString() == "gunsight_reticle" ? 1u : 0u;
            }

            interior.Visible = true;
            var lifted = new XrCockpit(interior, seat.EyeOffsetInAircraft, eye - (seat.EyeOffsetInAircraft / seat.InteriorScale));
            lifted.Follow(Transform3D.Identity, aircraft);

            // The drawing eye goes in the left global, which a flat pane reads, and its twin in the right.
            float[] Draw(Vector3 head, float side)
            {
                RenderingServer.GlobalShaderParameterSet(ShaderText.XrEyeLeftGlobal, head + (camera.Basis.X * side));
                RenderingServer.GlobalShaderParameterSet(ShaderText.XrEyeRightGlobal, head - (camera.Basis.X * side));
                var shot = ClutterCardDepthSuites.Shot(pane);
                var light = new float[SightPane * SightPane];
                for (int i = 0; i < light.Length && shot.Length > 0; i++)
                {
                    light[i] = new Color(shot[i * (shot.Length / light.Length)] / 255f, 0f, 0f).SrgbToLinear().R;
                }

                return light;
            }

            var seated = Draw(Vector3.Zero, 0f);
            var (centre, ring) = RingOf(seated);
            const float perDeg = SightPane / fov;
            ctx.Check(centre.Length() < 0.05f * perDeg && Mathf.Abs(ring - (GunsightReticle.RingDeg * perDeg)) < 0.06f * perDeg,
                $"{plane}: the seated mark is centred on the guns' line, {centre / perDeg} deg off, its ring {ring / perDeg:0.###} deg");

            int whole = 0, faded = 0, gone = 0;
            float cut = 0f, apart = 0f, wrong = 0f, total = seated.Sum();
            foreach (var axis in new[] { Vector3.Left, Vector3.Right, Vector3.Up, Vector3.Down, Vector3.Forward, Vector3.Back })
            {
                foreach (float m in new[] { 0.03f, 0.05f, 0.06f, 0.1f })
                {
                    var head = axis * m;
                    var shots = new[] { Draw(head, -halfIpd), Draw(head, halfIpd) };
                    var kept = shots.Select(l => l.Sum() / total).ToArray();
                    float want = Mathf.SmoothStep(0f, GunsightReticle.FadeM, sight.Margin(eye + (head / seat.InteriorScale), seat.InteriorScale));
                    for (int e = 0; e < shots.Length; e++)
                    {
                        cut = Mathf.Max(cut, shots[e].Select((v, i) => Mathf.Abs(v - (kept[e] * seated[i]))).Max());
                        wrong = Mathf.Max(wrong, Mathf.Abs(kept[e] - want));
                    }

                    apart = Mathf.Max(apart, shots[0].Zip(shots[1], (a, b) => Mathf.Abs(a - b)).Max());
                    (whole, faded, gone) = kept[0] > 0.99f ? (whole + 1, faded, gone) : kept[0] < 0.01f ? (whole, faded, gone + 1) : (whole, faded + 1, gone);
                }
            }

            ctx.Check(cut < 0.02f, $"{plane}: at every head place each eye sees the seated mark times one strength, no part cut (worst {cut:0.####})");
            ctx.Check(apart < 0.01f, $"{plane}: both eyes see one picture (worst {apart:0.####})");
            ctx.Check(wrong < 0.02f && whole > 0 && gone > 0,
                $"{plane}: its strength is the eye box's, whole {whole}, fading {faded}, gone {gone} of 24 places (worst {wrong:0.####})");

            camera.RotationDegrees = new Vector3(1f, 2f, 0f);
            var (turned, turnedRing) = RingOf(Draw(new Vector3(0.03f, 0f, 0f), halfIpd));
            var line = camera.Basis.Inverse() * Vector3.Forward;
            var at = new Vector2(line.X, -line.Y) / -line.Z * (SightPane / 2f / Mathf.Tan(Mathf.DegToRad(fov / 2f)));
            ctx.Check(turned.DistanceTo(at) < 0.06f * perDeg && Mathf.Abs(turnedRing - ring) < 0.06f * perDeg,
                $"{plane}: a turned head sees the mark on the guns' line still, {(turned - at) / perDeg} deg off");
        }
        finally
        {
            aircraft.RemoveChild(model);
            pane.Free();
            RenderingServer.GlobalShaderParameterSet(ShaderText.XrEyeLeftGlobal, Vector3.Zero);
            RenderingServer.GlobalShaderParameterSet(ShaderText.XrEyeRightGlobal, Vector3.Zero);
        }
    }

    // The ring's centre off the pane's, in pixels, and its radius, from its left, right and lowest pixels.
    // The index mark overhangs its top.
    private static (Vector2 Centre, float Radius) RingOf(float[] light)
    {
        var lit = Enumerable.Range(0, light.Length).Where(i => light[i] > 0.05f).ToList();
        if (lit.Count == 0)
        {
            return (new Vector2(SightPane, SightPane), 0f);
        }

        float left = lit.Min(i => i % SightPane), right = lit.Max(i => i % SightPane) + 1f;
        float radius = (right - left) / 2f;
        return (new Vector2((left + right) / 2f, lit.Max(i => i / SightPane) + 1f - radius) - (Vector2.One * SightPane / 2f), radius);
    }

    // A pack's texture-named glass surface, the stock glass moved, replacing the node that holds it.
    private static void CheckPackGlass(TestContext ctx, GameZ gamez, TextureArchive textures, string plane, string root,
        PlaneBuilder stock, GunsightReticle.Look? look, Vector3 centre)
    {
        var interior = stock.CockpitInterior!;
        var names = GunsightReticle.GlassMaterials(stock.InteriorMaterials);
        var holder = interior.FindChildren("*", "MeshInstance3D", recursive: true, owned: false).OfType<MeshInstance3D>()
            .Select(mi => (Instance: mi, Surface: Enumerable.Range(0, mi.Mesh?.GetSurfaceCount() ?? 0)
                .FirstOrDefault(s => mi.GetActiveMaterial(s) is { } m && names.ContainsKey(m.GetInstanceId()), -1)))
            .FirstOrDefault(h => h.Surface >= 0);
        ctx.Check(holder.Instance != null, $"the stock interior draws its glass");
        if (holder.Instance == null)
        {
            return;
        }

        string node = BuiltNode.NameOf(holder.Instance.GetParent<Node3D>());
        string texture = names[holder.Instance.GetActiveMaterial(holder.Surface).GetInstanceId()];
        var moved = new Vector3(-1f, 0.5f, -0.25f);
        var local = NodeFrame.Under(holder.Instance, interior).Basis.Inverse() * moved;
        var arrays = ((ArrayMesh)holder.Instance.Mesh).SurfaceGetArrays(holder.Surface);
        var glass = new Godot.Collections.Array();
        glass.Resize((int)Mesh.ArrayType.Max);
        glass[(int)Mesh.ArrayType.Vertex] = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array().Select(v => v + local).ToArray();
        glass[(int)Mesh.ArrayType.TexUV] = arrays[(int)Mesh.ArrayType.TexUV];
        glass[(int)Mesh.ArrayType.Normal] = arrays[(int)Mesh.ArrayType.Normal];
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, glass);
        mesh.SurfaceSetMaterial(0, new StandardMaterial3D { ResourceName = texture });
        var scene = new Node3D { Name = "pack_scene" };
        var file = new Node3D { Name = node };
        file.SetMeta(BuiltNode.NameMeta, node);
        file.AddChild(new MeshInstance3D { Name = "mesh", Mesh = mesh });
        scene.AddChild(file);
        string path = Path.Combine(root, "PackGlass", "pack", "planes", plane, node + ".glb");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        ctx.Same((long)Error.Ok, (long)GltfExporter.Export(scene, path), $"planes/{plane}/{node}.glb write result");
        scene.Free();
        using var pack = HdModels.Open(root, "PackGlass");
        var (built, model) = BuildInterior(gamez, textures, plane, pack, xr: true);
        CheckMovedReticle(ctx, $"pack {node}.glb", built, look, centre, moved);
        model.Free();
    }

    private static void CheckScaledMount(TestContext ctx, GameZ gamez, TextureArchive textures, string plane, HdModels pack,
        PlaneBuilder stock, GunsightReticle.Look? look, Vector3 centre, Vector3 moved)
    {
        const float factor = 1.25f;
        var (plain, plainModel) = BuildInterior(gamez, textures, plane, pack, xr: true);
        var (scaled, scaledModel) = BuildInterior(gamez, textures, plane, pack, xr: true, factor: factor);
        try
        {
            var a = plain.CockpitInterior!;
            var b = scaled.CockpitInterior!;
            ctx.Check(b.Transform.IsEqualApprox(PlaneBuilder.InteriorMount(scaled.CockpitCameraOffset, PlaneBuilder.InteriorScale * factor))
                    && scaled.ReplacedPlateTriangles == plain.ReplacedPlateTriangles && plain.ReplacedPlateTriangles > 0,
                $"scaled: the round trip with the table mounts at {factor} times InteriorScale and cuts its plate the same");
            var glassA = a.GetNodeOrNull<Node3D>(CockpitTransplant.GlassName);
            var glassB = b.GetNodeOrNull<Node3D>(CockpitTransplant.GlassName);
            ctx.Check(glassA != null && glassB != null && glassA.Transform.IsEqualApprox(glassB.Transform),
                $"scaled: the moved glass keeps its interior-unit pose");
            CheckMovedReticle(ctx, "scaled", scaled, look, centre, moved);
            var seat = new Vector3(0f, 0.02f, 0.06f);
            var stockEye = new XrCockpit(stock.CockpitInterior!, seat, stock.InteriorEye).EyeInAircraft;
            var tripEye = new XrCockpit(a, seat, plain.InteriorEye).EyeInAircraft;
            ctx.Check(tripEye.IsEqualApprox(stockEye), $"the seated eye offset adds to the replaced interior's eye as to stock's {tripEye}/{stockEye}");
        }
        finally
        {
            plainModel.Free();
            scaledModel.Free();
        }
    }

    // The reticle of a moved glass: in the glass's plane carried by the move, the same texel at its centre.
    private static void CheckMovedReticle(TestContext ctx, string label, PlaneBuilder built, GunsightReticle.Look? stock, Vector3 centre, Vector3 moved)
    {
        if (stock is not { } look || Reticle(ctx, label, built) is not { } seen)
        {
            return;
        }

        float off = seen.N.Dot(centre + moved) - seen.H;
        var uv = seen.At(centre + moved);
        ctx.Check(seen.N.IsEqualApprox(look.N) && Mathf.Abs(off) < 1e-3f && uv.DistanceTo(look.At(centre)) < 1e-4f
                && Mathf.Abs(look.N.Dot(centre) - look.H) < 1e-3f,
            $"{label}: the reticle lies in the moved glass's plane, {off:0.#####} units off, centre texel {uv} against stock {look.At(centre)}");
    }

    // The one collimated reticle a stereo interior carries, as the overlay's shader reads the glass.
    private static GunsightReticle.Look? Reticle(TestContext ctx, string label, PlaneBuilder built)
    {
        var overlays = built.CockpitInterior!.FindChildren("gunsight_reticle", "MeshInstance3D", recursive: true, owned: false)
            .OfType<MeshInstance3D>().ToList();
        ctx.Check(overlays.Count == 1 && built.GunsightReticles == 1, $"{label}: one reticle overlay ({overlays.Count}, {built.GunsightReticles} built)");
        if (overlays.Count != 1 || overlays[0].MaterialOverride is not ShaderMaterial m)
        {
            return null;
        }

        return new GunsightReticle.Look(m.GetShaderParameter("grad_u").AsVector3(), m.GetShaderParameter("grad_v").AsVector3(),
            m.GetShaderParameter("uv_origin").AsVector2(), m.GetShaderParameter("plane_n").AsVector3(), m.GetShaderParameter("plane_h").AsSingle());
    }

    private static Vector3 ReticleParam(PlaneBuilder built, string name) =>
        built.CockpitInterior!.FindChildren("gunsight_reticle", "MeshInstance3D", recursive: true, owned: false).OfType<MeshInstance3D>()
            .Select(mi => ((ShaderMaterial)mi.MaterialOverride).GetShaderParameter(name).AsVector3()).First();

    private static bool SameLook(GunsightReticle.Look a, GunsightReticle.Look b) =>
        a.N.IsEqualApprox(b.N) && Mathf.Abs(a.H - b.H) < 1e-3f && a.GradU.DistanceTo(b.GradU) < 1e-4f
        && a.GradV.DistanceTo(b.GradV) < 1e-4f && a.Origin.DistanceTo(b.Origin) < 1e-3f;

    // Every triangle the interior's meshes draw, the reticle overlay's left out.
    private static int Triangles(Node3D interior) =>
        interior.FindChildren("*", "MeshInstance3D", recursive: true, owned: false).OfType<MeshInstance3D>()
            .Where(mi => mi.Name.ToString() != "gunsight_reticle"
                && mi.GetParent().Name.ToString() is not (CockpitInstruments.CompassName or CockpitInstruments.HorizonName)).Select(mi => mi.Mesh).OfType<ArrayMesh>()
            .Sum(mesh => Enumerable.Range(0, mesh.GetSurfaceCount()).Sum(s =>
                (mesh.SurfaceGetArrayIndexLen(s) is > 0 and var index ? index : mesh.SurfaceGetArrayLen(s)) / 3));

    private static string Num(float f) => f.ToString("R", CultureInfo.InvariantCulture);

    private static Godot.Collections.Array<GltfNode> GltfNodes(string file)
    {
        var state = new GltfState();
        return new GltfDocument().AppendFromFile(file, state) == Error.Ok ? state.GetNodes() : new Godot.Collections.Array<GltfNode>();
    }

    // Each textured surface's draw-order bias in surface order. A texture worn at two priorities keeps
    // both. An untextured one is exported under no texture's name and draws at priority 0.
    private static string Biases(ArrayMesh mesh) =>
        string.Join(",", Enumerable.Range(0, mesh.GetSurfaceCount())
            .Select(mesh.SurfaceGetMaterial).OfType<ShaderMaterial>().Where(m => !string.IsNullOrEmpty(m.ResourceName))
            .Select(m => m.GetShaderParameter("depth_bias").AsSingle().ToString("0.#####", CultureInfo.InvariantCulture)));

    // Triangles, not vertices: the export welds shared corners.
    private static int TriangleCount(ArrayMesh mesh) => mesh.GetFaces().Length / 3;

    // Each surface's texture, as an export names its material and a pack maps it back, and whether it
    // draws unlit.
    private static HashSet<string> TextureNames(ArrayMesh mesh) =>
        Enumerable.Range(0, mesh.GetSurfaceCount())
            .Select(i => mesh.SurfaceGetMaterial(i))
            .Select(m => Path.GetFileNameWithoutExtension(m?.ResourceName ?? string.Empty).ToLowerInvariant()
                + (m is ShaderMaterial shader && GltfExporter.DrawsUnlit(shader) ? " unlit" : string.Empty))
            .ToHashSet();

    // One packed interior build against the pack-free one. Given a replaced node, the interior draws
    // exactly that node from the pack; without one it draws none and the exterior node is replaced.
    private static void CheckInterior(TestContext ctx, string pack, PlaneBuilder builder, Node3D model,
        CockpitGauges? plainPanel, (int Index, string Texture)? replaced)
    {
        var interior = builder.CockpitInterior;
        ctx.Check(interior != null, $"{pack}: the packed build carries its interior");
        if (interior == null)
        {
            return;
        }

        static bool Swapped(Node3D n) => MeshChild(n)?.HasMeta(BuiltNode.GamezMeshMeta) == true;
        var inside = Nodes(interior).Where(Swapped).ToList();
        int outside = Nodes(model).Count(Swapped) - inside.Count;
        if (replaced is not { } swap)
        {
            ctx.Check(inside.Count == 0 && outside > 0,
                $"{pack}: a pack with no interior file replaces no interior node interior={inside.Count} exterior={outside}");
            return;
        }

        ctx.Check(inside.Count == 1 && outside == 0
                && inside[0].GetMeta(BuiltNode.IndexMeta).AsInt32() == swap.Index,
            $"{pack}: exactly the named interior node is replaced interior={inside.Count} exterior={outside}");
        var drawn = DrawnMesh(inside.FirstOrDefault());
        ctx.Check(drawn != null && drawn.GetAabb().IsEqualApprox(new Aabb(Vector3.Zero, new Vector3(2, 3, 1))),
            $"{pack}: it draws the pack's mesh in the node's own frame aabb={drawn?.GetAabb()}");
        var material = drawn is { } d && d.GetSurfaceCount() > 0 ? d.SurfaceGetMaterial(0) as ShaderMaterial : null;
        if (swap.Texture.Length > 0)
        {
            // CockpitGauges reads the belts and damage zones through this list.
            ctx.Check(material != null && builder.InteriorMaterials.Any(m => m.Material.GetInstanceId() == material.GetInstanceId()),
                $"{pack}: the texture-named surface ({swap.Texture}) wears a material in InteriorMaterials");
        }

        var panel = CockpitGauges.Bind(builder);
        ctx.Check(plainPanel == null
                ? panel == null
                : panel != null && panel.NeedleCount == plainPanel.NeedleCount && panel.LampCount == plainPanel.LampCount
                    && panel.ReadoutCount == plainPanel.ReadoutCount && panel.BeltCount == plainPanel.BeltCount
                    && panel.DamageZoneCount == plainPanel.DamageZoneCount,
            $"{pack}: the gauges bind as without the pack needles={panel?.NeedleCount}/{plainPanel?.NeedleCount} lamps={panel?.LampCount}/{plainPanel?.LampCount} readouts={panel?.ReadoutCount}/{plainPanel?.ReadoutCount} belts={panel?.BeltCount}/{plainPanel?.BeltCount} zones={panel?.DamageZoneCount}/{plainPanel?.DamageZoneCount}");
    }

    private static (PlaneBuilder Builder, Node3D Model) BuildInterior(GameZ gamez, TextureArchive textures, string plane, HdModels pack,
        bool xr = false, float factor = 1f, Vector3 seat = default)
    {
        var saved = HdModels.Current;
        HdModels.Current = pack;
        try
        {
            var builder = new PlaneBuilder(gamez, textures, spinningProps: true, cockpitInterior: true, xrInterior: xr, interiorScaleFactor: factor)
            {
                SeatOffset = seat,
            };
            return (builder, builder.Build(plane));
        }
        finally
        {
            HdModels.Current = saved;
        }
    }

    private static Node3D? FindNamedMesh(Node3D root, string name) =>
        Nodes(root).FirstOrDefault(n => BuiltNode.NameOf(n).Equals(name, StringComparison.OrdinalIgnoreCase) && DrawnMesh(n) != null);

    // A meshless root's file replaces the generic-named leaves below that root alone. Each leaf matches
    // its own name, and a repeated name the names between. Elsewhere the same name keeps its gamez
    // model or its own bare file. A leaf the root's file does not name keeps its gamez model.
    private static void CheckScope(TestContext ctx, TextureArchive textures, string root)
    {
        var gamez = ScopeGamez();
        string pack = Path.Combine(root, "Scoped", "pack");
        var rocket = new Node3D { Name = "pack_scene" };
        var l4 = Holder(rocket, "probe_l4", null);
        Holder(l4, "g12", new Vector3(1, 1, 1));
        Holder(rocket, "g13", new Vector3(2, 1, 1));
        Holder(Holder(rocket, "left", null), "part1", new Vector3(3, 1, 1));
        Holder(Holder(rocket, "right", null), "part1", new Vector3(4, 1, 1));
        var shell = new Node3D { Name = "pack_scene" };
        Holder(shell, "g1", new Vector3(5, 1, 1));
        var bare = new Node3D { Name = "pack_scene" };
        Holder(bare, "g13", new Vector3(6, 1, 1));
        foreach (var (name, tree) in new[] { ("probe_rocket", rocket), ("probe_casing", shell), ("g13", bare) })
        {
            Directory.CreateDirectory(pack);
            ctx.Same((long)Error.Ok, (long)GltfExporter.Export(tree, Path.Combine(pack, name + ".glb")), $"{name}.glb write result");
            tree.Free();
        }

        var saved = HdModels.Current;
        using var none = HdModels.Open(root, "no-such-pack");
        using var models = HdModels.Open(root, "Scoped");
        var built = new List<Node3D>();
        try
        {
            Node3D Build(HdModels with, string name, out int replaced)
            {
                HdModels.Current = with;
                var builder = new SceneBuilder(gamez, textures, fullbright: true, cullBackfaces: true) { HdChapter = Chapter };
                var node = builder.BuildSubtree(gamez.FindByName(name)!)!;
                replaced = builder.ReplacedMeshCount;
                built.Add(node);
                return node;
            }

            Vector3? Size(Node3D tree, string path) => DrawnMesh(tree.GetNodeOrNull<Node3D>(path))?.GetAabb().Size;
            var packed = Build(models, "probe_rocket", out int rocketReplaced);
            var plain = Build(none, "probe_rocket", out _);
            ctx.Same(4, rocketReplaced, $"the root's file replaces its four leaves");
            ctx.Check(MeshChild(packed) == null, $"the meshless root draws nothing with its file in the pack");
            ctx.Check(Size(packed, "probe_l4/g12") == new Vector3(1, 1, 1) && Size(packed, "g13") == new Vector3(2, 1, 1),
                $"g12 two levels down and g13 draw the root file's nodes of their names, before g13's own bare file");
            ctx.Check(Size(packed, "left/part1") == new Vector3(3, 1, 1) && Size(packed, "right/part1") == new Vector3(4, 1, 1),
                $"the two part1 leaves draw the file's part1 under their own parent's name");
            var instance = MeshChild(packed.GetNodeOrNull<Node3D>("probe_l4/g12"));
            ctx.Check(instance != null && BuiltNode.GameplayMesh(instance)?.GetAabb() == DrawnMesh(plain.GetNodeOrNull<Node3D>("probe_l4/g12"))?.GetAabb(),
                $"a scoped leaf's hit box reads the gamez model");
            ctx.Host.AddChild(packed);
            ctx.Host.AddChild(plain);
            var registry = new DestructibleRegistry();
            Vector3 Centre(Node3D tree) => registry.Register(new AnimDefinition { Name = tree.GetInstanceId().ToString() }, tree, 10f).Centre;
            ctx.Check(SubtreeBounds.WorldAabb(packed) == SubtreeBounds.WorldAabb(plain), $"a replaced subtree's effect and range box reads the gamez models {SubtreeBounds.WorldAabb(packed)} vs {SubtreeBounds.WorldAabb(plain)}");
            ctx.Check(Centre(packed) == Centre(plain) && Session.Objectives.ObjectiveSites.SiteAnchor(packed) == Session.Objectives.ObjectiveSites.SiteAnchor(plain),
                $"a replaced destructible's target centre and objective site read the gamez models {Centre(packed)} vs {Centre(plain)}");

            var other = Build(models, "probe_other", out int otherReplaced);
            var otherPlain = Build(none, "probe_other", out _);
            ctx.Same(1, otherReplaced, $"another root's leaves take only g13's own bare file");
            ctx.Check(Size(other, "g12") == Size(otherPlain, "g12") && Size(other, "g13") == new Vector3(6, 1, 1),
                $"another root's g12 keeps its gamez model and its g13 draws the bare g13 file");

            var casing = Build(models, "probe_casing", out int casingReplaced);
            var casingPlain = Build(none, "probe_casing", out _);
            ctx.Same(1, casingReplaced, $"the casing root's one-mesh file replaces only the leaf it names");
            ctx.Check(Size(casing, "g1") == new Vector3(5, 1, 1) && Size(casing, "probe_unnamed") == Size(casingPlain, "probe_unnamed"),
                $"a leaf the root's file does not name keeps its gamez model, with no whole-file fallback");
        }
        finally
        {
            HdModels.Current = saved;
            built.ForEach(n => n.Free());
        }
    }

    // A glTF node named for a gamez node under `parent`, drawing a box of `size` from the origin, or none.
    private static Node3D Holder(Node3D parent, string name, Vector3? size)
    {
        var holder = new Node3D { Name = name };
        holder.SetMeta(BuiltNode.NameMeta, name);
        if (size is { } s)
        {
            var mesh = new ArrayMesh();
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = new[] { Vector3.Zero, new Vector3(s.X, 0, 0), new Vector3(0, s.Y, 0), new Vector3(0, 0, s.Z) };
            arrays[(int)Mesh.ArrayType.Index] = new[] { 0, 1, 2, 0, 3, 1, 0, 2, 3, 1, 3, 2 };
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            mesh.SurfaceSetMaterial(0, new StandardMaterial3D { AlbedoColor = new Color(0.8f, 0.2f, 0.8f) });
            holder.AddChild(new MeshInstance3D { Name = "mesh", Mesh = mesh });
        }

        parent.AddChild(holder);
        return holder;
    }

    // Three meshless roots. The rocket holds g12 under a group, g13 and a part1 under each of two
    // groups. Another root holds g12 and g13 too; the casing holds g1 and a leaf its file leaves out.
    private static GameZ ScopeGamez()
    {
        var gamez = new GameZ();
        gamez.Materials.Add(new GameZMaterial { Color = new Color(0.5f, 0.5f, 0.5f) });
        int box = AddMesh(gamez, Box(new Vector3(-0.25f, -0.25f, -0.25f), new Vector3(0.25f, 0.25f, 0.25f)));
        var rocket = AddNode(gamez, "probe_rocket", -1, Vector3.Zero);
        var l4 = AddNode(gamez, "probe_l4", -1, Vector3.Zero);
        Child(rocket, l4);
        Child(l4, AddNode(gamez, "g12", box, Vector3.Zero));
        Child(rocket, AddNode(gamez, "g13", box, new Vector3(0, 0, -2)));
        foreach (string side in new[] { "left", "right" })
        {
            var group = AddNode(gamez, side, -1, new Vector3(side == "left" ? -2 : 2, 0, 0));
            Child(rocket, group);
            Child(group, AddNode(gamez, "part1", box, Vector3.Zero));
        }

        var other = AddNode(gamez, "probe_other", -1, new Vector3(10, 0, 0));
        Child(other, AddNode(gamez, "g12", box, Vector3.Zero));
        Child(other, AddNode(gamez, "g13", box, new Vector3(0, 0, 2)));
        var casing = AddNode(gamez, "probe_casing", -1, new Vector3(-10, 0, 0));
        Child(casing, AddNode(gamez, "g1", box, Vector3.Zero));
        Child(casing, AddNode(gamez, "probe_unnamed", box, new Vector3(0, 2, 0)));
        return gamez;
    }

    // A decal surface draws at its original polygons' priority, the highest where they differ, so it
    // stays over the skin. A file whose matched node holds no mesh hides the node and keeps its
    // bindings. A file with neither that node nor a mesh fails, and the gamez model draws.
    private static void CheckPriorityAndEmpty(TestContext ctx, GameZ gamez, TextureArchive textures, HdModels none, HdModels models)
    {
        var plainBuilder = new SceneBuilder(gamez, textures, fullbright: true, cullBackfaces: true) { HdChapter = Chapter };
        var packedBuilder = new SceneBuilder(gamez, textures, fullbright: true, cullBackfaces: true) { HdChapter = Chapter };
        var saved = HdModels.Current;
        var built = new List<Node3D>();
        Node3D Build(SceneBuilder builder, HdModels pack, string name)
        {
            HdModels.Current = pack;
            var node = builder.BuildSubtree(gamez.Nodes[Index(gamez, name)])!;
            ctx.Host.AddChild(node);
            built.Add(node);
            return node;
        }

        try
        {
            var sign = DrawnMesh(Build(packedBuilder, models, Sign));
            float Bias(int surface) => (sign!.SurfaceGetMaterial(surface) as ShaderMaterial)?.GetShaderParameter("depth_bias").AsSingle() ?? float.NaN;
            ctx.Check(sign != null && sign.GetSurfaceCount() == 2
                    && Bias(0) < packedBuilder.PriorityBias(1)
                    && Bias(1) >= packedBuilder.PriorityBias(2) && Bias(1) < packedBuilder.PriorityBias(3),
                $"the skin surface draws at its polygons' priority 0 and the decal at the higher of its 1 and 2");
            ctx.Check(sign != null && ReferenceEquals(packedBuilder.SurfaceArrays(sign, 0), packedBuilder.SurfaceArrays(sign, 0)),
                $"a fullbright builder keeps a replacement's arrays for the world's merge, so it reads none back off the GPU");

            var plain = Build(plainBuilder, none, Hidden);
            var hidden = Build(packedBuilder, models, Hidden);
            var instance = MeshChild(hidden);
            ctx.Check(DrawnMesh(hidden)?.GetSurfaceCount() == 0 && instance != null
                    && BuiltNode.GameplayMesh(instance)?.GetAabb() == DrawnMesh(plain)?.GetAabb(),
                $"a matched node holding no mesh draws nothing, and its hulls and hit boxes read the gamez model");
            SameRest(ctx, plain, hidden, $"hidden {Hidden}");

            KeptNode(ctx, Build(plainBuilder, none, Unmatched), Build(packedBuilder, models, Unmatched), Index(gamez, Unmatched), null,
                $"{Unmatched} with an unusable file");
        }
        finally
        {
            HdModels.Current = saved;
            built.ForEach(n => n.Free());
        }
    }

    // The sign's glTF materials: its skin, then its decal.
    private static (StandardMaterial3D, float)[] SignMaterials() => new[]
    {
        (new StandardMaterial3D { ResourceName = Path.GetFileNameWithoutExtension(SkinTexture) }, 1f),
        (new StandardMaterial3D { ResourceName = Path.GetFileNameWithoutExtension(DecalTexture) }, 1f),
    };

    // The crate as a builder draws it, exported and put unedited into a pack under its own key. Its
    // texture-named glTF material maps back to the very material the original surface wears.
    private static void CheckExportRoundTrip(TestContext ctx, GameZ gamez, TextureArchive textures, HdModels none, string root)
    {
        var builder = new SceneBuilder(gamez, textures, fullbright: true, cullBackfaces: true) { HdChapter = Chapter };
        var node = gamez.Nodes[Index(gamez, Crate)];
        var saved = HdModels.Current;
        Node3D? original = null;
        Node3D? replaced = null;
        try
        {
            HdModels.Current = none;
            original = builder.BuildSubtree(node);
            ctx.Host.AddChild(original);
            string file = Path.Combine(root, "RoundTrip", "pack", Chapter, Crate + ".glb");
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            ctx.Same((long)Error.Ok, (long)GltfExporter.Export(original, file), $"the crate's export write result");
            using var trip = HdModels.Open(root, "RoundTrip");
            HdModels.Current = trip;
            replaced = builder.BuildSubtree(node);
            var skin = DrawnMesh(original)?.SurfaceGetMaterial(0);
            var drawn = DrawnMesh(replaced);
            ctx.Check(builder.ReplacedMeshCount == 1 && drawn != null && !ReferenceEquals(drawn, DrawnMesh(original))
                    && drawn.GetSurfaceCount() == 1 && skin != null && ReferenceEquals(drawn.SurfaceGetMaterial(0), skin),
                $"the exported crate's surface wears the very material its original {SkinTexture} surface wears");
        }
        finally
        {
            HdModels.Current = saved;
            original?.Free();
            replaced?.Free();
        }
    }

    private static void CheckWorld(TestContext ctx, TextureArchive textures, WeaponDef weapon, HdModels none, HdModels models)
    {
        var gamez = WorldGamez(weapon.Flyout!.Model!);
        var plain = BuildWorld(gamez, textures, weapon, none);
        var packed = BuildWorld(gamez, textures, weapon, models);
        var saved = HdModels.Current;
        HdModels.Current = models;
        try
        {
            ctx.Same(0, plain.WorldReplaced + plain.FlyoutReplaced, $"a build without a pack replaces nothing");
            ctx.Same(1, packed.WorldReplaced, $"the world build replaces one mesh instance");
            ctx.Same(1, packed.FlyoutReplaced, $"the flyout body build replaces one mesh instance");
            var replaced = Index(gamez, ReplacedWorld);
            SameNode(ctx, plain.World, packed.World, replaced, HdModelMeshes.Current.For(ReplacedWorld, Chapter), ReplacedWorld);
            foreach (string kept in new[] { Terrain, Facade, Glow })
            {
                ctx.Check(HdModelMeshes.Current.For(kept, Chapter) != null, $"the pack holds a replacement for {kept}");
                KeptNode(ctx, plain.World, packed.World, Index(gamez, kept), HdModelMeshes.Current.For(kept, Chapter), kept);
            }

            KeptNode(ctx, plain.World, packed.World, Index(gamez, Unrelated), null, Unrelated);
            SameNode(ctx, plain.Flyout, packed.Flyout, Index(gamez, FlyoutBody), HdModelMeshes.Current.For(FlyoutBody, Chapter), $"flyout {FlyoutBody}");
            KeptNode(ctx, plain.Flyout, packed.Flyout, Index(gamez, FlyoutFin), null, $"flyout {FlyoutFin}");
            CheckMaterials(ctx, gamez, textures, models, packed);

            // A builder given neither a chapter nor an airframe opts out, as the cockpit interior does.
            var bare = new SceneBuilder(gamez, textures, fullbright: true, cullBackfaces: true);
            var shed = bare.BuildSubtree(gamez.Nodes[Index(gamez, ReplacedWorld)]);
            ctx.Check(shed != null && bare.ReplacedMeshCount == 0
                    && !ReferenceEquals(DrawnMesh(shed), HdModelMeshes.Current.For(ReplacedWorld, Chapter)),
                $"a builder with no chapter or airframe draws the gamez model");
            shed?.Free();
        }
        finally
        {
            HdModels.Current = saved;
            plain.Free();
            packed.Free();
        }
    }

    private static void CheckPlane(TestContext ctx, GameZ planesGamez, TextureArchive textures, string planeNode, HdModels none, HdModels models)
    {
        var plain = BuildPlane(planesGamez, textures, ctx.PlaneName, none);
        var packed = BuildPlane(planesGamez, textures, ctx.PlaneName, models);
        var saved = HdModels.Current;
        HdModels.Current = models;
        try
        {
            var mesh = HdModelMeshes.Current.For(planeNode, airframe: ctx.PlaneName);
            var indices = Nodes(packed).Where(n => BuiltNode.NameOf(n) == planeNode && DrawnMesh(n) != null)
                .Select(n => n.GetMeta(BuiltNode.IndexMeta).AsInt32()).ToList();
            ctx.Check(indices.Count > 0, $"{ctx.PlaneName} builds {planeNode} with a mesh");
            foreach (int index in indices)
            {
                SameNode(ctx, plain, packed, index, mesh, $"{ctx.PlaneName} {planeNode}");
            }

            var others = Nodes(packed).Where(n => DrawnMesh(n) != null && BuiltNode.NameOf(n) != planeNode).ToList();
            ctx.Check(others.Count > 0 && others.All(n => !ReferenceEquals(DrawnMesh(n), mesh)),
                $"the {others.Count} other mesh nodes of {ctx.PlaneName} keep their gamez models");
            string hulls = Hulls(plain);
            ctx.Check(hulls.Length > 0 && hulls == Hulls(packed),
                $"{ctx.PlaneName}'s collision hulls are the gamez model's, built as without the pack");
            var plainShadow = GroundShadowSilhouette.For(plain, false);
            var packedShadow = GroundShadowSilhouette.For(packed, false);
            ctx.Check(plainShadow.TriangleCount > 0 && packedShadow.TriangleCount == plainShadow.TriangleCount && packedShadow.Box == plainShadow.Box,
                $"{ctx.PlaneName}'s ground shadow rasterises the gamez model, {plainShadow.TriangleCount} triangles without the pack and {packedShadow.TriangleCount} with it");
            var replaced = Nodes(packed).First(n => BuiltNode.NameOf(n) == planeNode && DrawnMesh(n) != null);
            var original = ByIndex(plain, replaced.GetMeta(BuiltNode.IndexMeta).AsInt32());
            var plainCentre = Vector3.Inf;
            bool centred = DamageVisuals.TryMeshCenter(replaced, packed, out var packedCentre)
                && original != null && DamageVisuals.TryMeshCenter(original, plain, out plainCentre);
            ctx.Check(centred && packedCentre.IsEqualApprox(plainCentre),
                $"a damage panel pairs by the gamez model's centre: {planeNode} at {packedCentre} with the pack, {plainCentre} without");
        }
        finally
        {
            HdModels.Current = saved;
            plain.Free();
            packed.Free();
        }
    }

    // A pack's planes/<airframe>/shadow file stands in for the airframe's triangles, blur discs kept.
    // An empty one leaves the discs alone. One over the triangle cap, and a bare or chapter
    // shadow file, which is a world prop's, leave the gamez mask.
    private static void CheckPackShadow(TestContext ctx, GameZ planesGamez, TextureArchive textures, string root, HdModels none)
    {
        string node = GroundShadowSilhouette.PackShadowNode;
        string own = $"planes/{ctx.PlaneName}/{node}";
        string Pack(string name, string key) => Path.Combine(root, name, "pack", key);
        ctx.Same((long)Error.Ok, (long)WriteModel(Pack("ShadowOwn", own + ".glb"), node), $"{own}.glb write result");
        int heavyCopies = (GroundShadowSilhouette.PackShadowTriangleCap / 4) + 1;
        ctx.Same((long)Error.Ok, (long)WriteModel(Pack("ShadowHeavy", own + ".glb"), node, copies: heavyCopies), $"a heavy {own}.glb write result");
        ctx.Same((long)Error.Ok, (long)WriteModel(Pack("ShadowWorld", node + ".glb"), node), $"bare {node}.glb write result");
        ctx.Same((long)Error.Ok, (long)WriteModel(Pack("ShadowWorld", $"{Chapter}/{node}.glb"), node), $"{Chapter}/{node}.glb write result");
        Directory.CreateDirectory(Path.GetDirectoryName(Pack("ShadowEmpty", own))!);
        File.WriteAllText(Pack("ShadowEmpty", own + ".gltf"),
            $"{{\"asset\":{{\"version\":\"2.0\"}},\"scene\":0,\"scenes\":[{{\"nodes\":[0]}}],\"nodes\":[{{\"name\":\"{node}\"}}]}}");

        var model = BuildPlane(planesGamez, textures, ctx.PlaneName, none);
        var saved = HdModels.Current;
        GroundShadowSilhouette Shape(string? folder)
        {
            using var pack = HdModels.Open(root, folder ?? "no-such-pack");
            HdModels.Current = pack;
            var shape = GroundShadowSilhouette.For(model, false);
            shape.Raster(new Transform3D(Basis.Identity, new Vector3(0f, 20f, 0f)), 0f, Vector3.Down, shape.Box);
            return shape;
        }

        bool SameMask(GroundShadowSilhouette a, GroundShadowSilhouette b) =>
            Enumerable.Range(0, 64 * 64).All(i => a.CoveredAt((i % 64 + 0.5f) / 64f, (i / 64 + 0.5f) / 64f)
                == b.CoveredAt((i % 64 + 0.5f) / 64f, (i / 64 + 0.5f) / 64f));

        try
        {
            var gamez = Shape(null);
            var world = Shape("ShadowWorld");
            var empty = Shape("ShadowEmpty");
            var file = Shape("ShadowOwn");
            var heavy = Shape("ShadowHeavy");
            ctx.Check(heavy.TriangleCount == gamez.TriangleCount && heavy.Box == gamez.Box && SameMask(heavy, gamez),
                $"a {own} file of {heavyCopies * 4} triangles, over the cap of {GroundShadowSilhouette.PackShadowTriangleCap}, leaves the gamez shadow, {heavy.TriangleCount} triangles of {gamez.TriangleCount}");
            ctx.Check(world.TriangleCount == gamez.TriangleCount && world.Box == gamez.Box && SameMask(world, gamez),
                $"a bare and a chapter {node} file leave {ctx.PlaneName}'s shadow the gamez model's, {world.TriangleCount} triangles of {gamez.TriangleCount}");
            ctx.Check(gamez.TurningCount > 0 && empty.TurningCount == gamez.TurningCount && empty.TriangleCount < gamez.TriangleCount,
                $"an empty {own} file leaves the {empty.TurningCount} blur discs' {empty.TriangleCount} triangles of {gamez.TriangleCount}");
            // The written mesh is a tetrahedron over (0,0,0), (2,0,0), (0,3,0) and (0,0,1).
            var tetra = new Aabb(Vector3.Zero, new Vector3(2f, 3f, 1f));
            var centroid = new Vector2(2f / 3f, 1f / 3f);
            ctx.Check(file.TriangleCount == empty.TriangleCount + 4 && file.Box.Encloses(tetra)
                    && file.CoveredAt((centroid.X - file.Box.Position.X) / file.Box.Size.X, (centroid.Y - file.Box.Position.Z) / file.Box.Size.Z)
                    && !SameMask(file, gamez),
                $"{own} stands in for the airframe: {file.TriangleCount} triangles, the file's own covered and the mask unlike the gamez one");
        }
        finally
        {
            HdModels.Current = saved;
            model.Free();
        }
    }

    // The shed's replacement surfaces against the materials the same builder gives the original crate.
    private static void CheckMaterials(TestContext ctx, GameZ gamez, TextureArchive textures, HdModels models, Built packed)
    {
        var shared = HdModelMeshes.Current.For(ReplacedWorld, Chapter);
        var drawn = DrawnMesh(ByIndex(packed.World, Index(gamez, ReplacedWorld)));
        var crate = DrawnMesh(ByIndex(packed.World, Index(gamez, Crate)));
        ctx.Check(shared != null && drawn != null && crate != null && drawn.GetSurfaceCount() == 5 && shared.GetSurfaceCount() == 5,
            $"the shed draws its five replacement surfaces and the crate its gamez model");
        if (shared == null || drawn == null || crate == null || drawn.GetSurfaceCount() != 5)
        {
            return;
        }

        var mats = Enumerable.Range(0, 5).Select(i => drawn.SurfaceGetMaterial(i)).OfType<ShaderMaterial>().ToArray();
        var skin = crate.SurfaceGetMaterial(0) as ShaderMaterial;
        ctx.Check(mats.Length == 5 && mats.All(ShaderTwins.IsTracked), $"every replacement surface wears a tracked remake shader");
        if (mats.Length != 5 || skin == null)
        {
            return;
        }

        ctx.Check(ReferenceEquals(mats[0], skin),
            $"{SkinClamped} wears the very material the crate's {SkinTexture} surface wears");
        ctx.Check(Code(mats[0]).Contains("cull_front", StringComparison.Ordinal),
            $"a one-sided replacement surface culls as a one-sided original surface does");
        ctx.Check(!ReferenceEquals(mats[1], skin) && ReferenceEquals(Albedo(mats[1]), Albedo(skin)) && Albedo(skin) != null,
            $"{SkinTiled} matches {SkinTexture} without case or extension and samples the archive's texture");
        ctx.Check(Code(mats[0]).Contains("repeat_disable", StringComparison.Ordinal) && Code(mats[1]).Contains("repeat_enable", StringComparison.Ordinal),
            $"each replacement surface clamps by its own UVs: inside the unit square clamps, tiling repeats");

        var paint = Albedo(mats[2]);
        ctx.Check(paint != null && paint.GetWidth() == PaintSide && paint.GetHeight() == PaintSide && paint.GetImage().HasMipmaps(),
            $"{PackPaint} samples the pack's own {PaintSide}x{PaintSide} base-colour texture, mip-mapped");
        ctx.Check(Code(mats[2]).Contains("cull_disabled", StringComparison.Ordinal) && (Code(mats[2]).Contains("ALPHA_SCISSOR_THRESHOLD", StringComparison.Ordinal) || Code(mats[2]).Contains(CutoutCoverage.Discard, StringComparison.Ordinal))
                && packed.Scene.AlphaOf(mats[2]) == SceneBuilder.TransparencyClass.ScissorSurface,
            $"a doubleSided MASK material is two-sided and scissored");
        ctx.Check(packed.Scene.AlphaOf(mats[3]) == SceneBuilder.TransparencyClass.BlendSurface
                && mats[3].GetShaderParameter("albedo_color").AsColor().A < 1f,
            $"a BLEND material blends, at its own base colour");
        ctx.Check(Unlit(mats[4]) && !Unlit(mats[3]), $"a KHR_materials_unlit material is unlit, any other lit");
        ctx.Check(Unlit(mats[1]) && !Unlit(mats[0]),
            $"a texture-named surface with KHR_materials_unlit is unlit on a lit model, one without it keeps the model's lighting");
        float cutoff = mats[2].GetShaderParameter("alpha_cutoff").AsSingle();
        ctx.Check(Code(mats[2]).Contains(CutoutCoverage.Cut(GraphicsMode.Enhanced, "alpha_cutoff"), StringComparison.Ordinal) && Mathf.Abs(cutoff - PaintCutoff) < 1e-4f,
            $"a MASK material cuts at its file's alphaCutoff {PaintCutoff}, read {cutoff}");
        var factor = mats[2].GetShaderParameter("albedo_color").AsColor();
        bool near = Mathf.Abs(factor.R - PaintFactor.R) + Mathf.Abs(factor.G - PaintFactor.G) + Mathf.Abs(factor.B - PaintFactor.B)
            + Mathf.Abs(factor.A - PaintFactor.A) < 4e-3f;
        ctx.Check(Code(mats[2]).Contains("base_col *= albedo_color;", StringComparison.Ordinal) && near,
            $"a textured material draws its texture times its baseColorFactor {PaintFactor}, read {factor}");

        CheckSharedUntouched(ctx, shared, drawn, new HdModelMeshes(models).For(ReplacedWorld, Chapter));
        CheckModeSwitch(ctx, mats);
        CheckRepaint(ctx, gamez, textures, models);
        CheckCensus(ctx, gamez, textures, models);
    }

    // The shed's replacement surfaces count in the census as original surfaces do. Two clamp (the
    // clamped skin and pack_paint), one cuts out (pack_paint) and one blends (pack_glass). A hidden
    // transparency class drops its replacement surfaces.
    private static void CheckCensus(TestContext ctx, GameZ gamez, TextureArchive textures, HdModels models)
    {
        var builder = new SceneBuilder(gamez, textures, fullbright: true, cullBackfaces: true)
        {
            HdChapter = Chapter,
            HiddenAlpha = SceneBuilder.TransparencyClass.BlendSurface | SceneBuilder.TransparencyClass.ScissorSurface,
        };
        var saved = HdModels.Current;
        HdModels.Current = models;
        Node3D? shed = null;
        try
        {
            int clamped = SceneBuilder.ClampedSurfaceTotal + SceneBuilder.EdgeClampedSurfaceTotal;
            shed = builder.BuildSubtree(gamez.Nodes[Index(gamez, ReplacedWorld)]);
            clamped = SceneBuilder.ClampedSurfaceTotal + SceneBuilder.EdgeClampedSurfaceTotal - clamped;
            ctx.Check(builder.ReplacedMeshCount == 1 && clamped == 2 && builder.ScissorSurfaceCount == 1 && builder.BlendSurfaceCount == 1,
                $"the replacement's surfaces count in the census: {clamped} clamped, {builder.ScissorSurfaceCount} cut out, {builder.BlendSurfaceCount} blended");
            ctx.Check(DrawnMesh(shed)?.GetSurfaceCount() == 3,
                $"hiding the blended and cutout classes drops those two replacement surfaces, {DrawnMesh(shed)?.GetSurfaceCount()} of 5 left");
        }
        finally
        {
            HdModels.Current = saved;
            shed?.Free();
        }
    }

    // The shared import against a fresh import of the same file: no builder edited it.
    private static void CheckSharedUntouched(TestContext ctx, ArrayMesh shared, ArrayMesh drawn, ArrayMesh? fresh)
    {
        ctx.Check(fresh != null && fresh.GetSurfaceCount() == shared.GetSurfaceCount(), $"the pack file imports again");
        if (fresh == null)
        {
            return;
        }

        var names = new[] { SkinClamped, SkinTiled, PackPaint, PackGlass, PackLamp };
        bool same = true;
        for (int i = 0; i < shared.GetSurfaceCount(); i++)
        {
            var a = shared.SurfaceGetMaterial(i) as StandardMaterial3D;
            var b = fresh.SurfaceGetMaterial(i) as StandardMaterial3D;
            same &= a != null && b != null && a.ResourceName == names[i] && a.ResourceName == b.ResourceName
                && a.CullMode == b.CullMode && a.Transparency == b.Transparency && a.ShadingMode == b.ShadingMode
                && a.AlbedoColor == b.AlbedoColor && (a.AlbedoTexture == null) == (b.AlbedoTexture == null)
                && a.AlbedoTexture?.GetImage().HasMipmaps() != true
                && !ReferenceEquals(a, drawn.SurfaceGetMaterial(i));
        }

        ctx.Check(same, $"the shared mesh keeps the importer's materials, unmipped, as a fresh import has them");
        var paint = shared.SurfaceGetMaterial(2) as StandardMaterial3D;
        var glass = shared.SurfaceGetMaterial(3) as StandardMaterial3D;
        var lamp = shared.SurfaceGetMaterial(4) as StandardMaterial3D;
        ctx.Check(paint?.CullMode == BaseMaterial3D.CullModeEnum.Disabled && paint.Transparency == BaseMaterial3D.TransparencyEnum.AlphaScissor
                && glass?.Transparency is BaseMaterial3D.TransparencyEnum.Alpha or BaseMaterial3D.TransparencyEnum.AlphaDepthPrePass
                && lamp?.ShadingMode == BaseMaterial3D.ShadingModeEnum.Unshaded,
            $"the importer maps doubleSided, MASK, BLEND and KHR_materials_unlit as the builder reads them");
    }

    // A graphics-mode switch moves every replacement material onto its key's shader for the new mode.
    private static void CheckModeSwitch(TestContext ctx, ShaderMaterial[] mats)
    {
        bool wasEnhanced = GraphicsMode.Enhanced;
        bool wasDrawn = ShaderTwins.EnhancedDrawn;
        var before = mats.Select(m => m.Shader).ToArray();
        try
        {
            // As the shader-twins suite does: a twin per mode, never a text rewritten in place.
            ShaderTwins.EnhancedDrawn = true;
            GraphicsMode.Set(!wasEnhanced);
            ShaderTwins.Regenerate();
            ctx.Check(mats.All(m => !ShaderTwins.IsStale(m)), $"after a switch no replacement material is left on the other mode's shader");
            ctx.Check(new[] { 0, 2, 3 }.All(i => !ReferenceEquals(mats[i].Shader, before[i])),
                $"the switch moves the lit replacement materials onto the other mode's twin");
        }
        finally
        {
            GraphicsMode.Set(wasEnhanced);
            ShaderTwins.Regenerate();
            ShaderTwins.EnhancedDrawn = wasDrawn;
        }
    }

    // A live repaint re-resolves an original-texture surface of a replacement through the builder's
    // substitute, the path PlaneBuilder.Repaint takes for a livery.
    private static void CheckRepaint(TestContext ctx, GameZ gamez, TextureArchive textures, HdModels models)
    {
        var livery = TextureUpload.Create(Image.CreateEmpty(4, 4, false, Image.Format.Rgba8));
        bool painted = false;
        var builder = new SceneBuilder(gamez, textures, fullbright: true, cullBackfaces: true,
            textureSubstitute: (name, tex) => painted && name == SkinTexture ? livery : tex)
        { HdChapter = Chapter };
        var saved = HdModels.Current;
        HdModels.Current = models;
        Node3D? shed = null;
        try
        {
            shed = builder.BuildSubtree(gamez.Nodes[Index(gamez, ReplacedWorld)]);
            var mat = DrawnMesh(shed)?.SurfaceGetMaterial(0) as ShaderMaterial;
            var shipped = mat != null ? Albedo(mat) : null;
            painted = true;
            builder.Repaint();
            ctx.Check(mat != null && shipped != null && !ReferenceEquals(shipped, livery) && ReferenceEquals(Albedo(mat), livery),
                $"a repaint swaps the skin of a replacement surface named after an original texture");
        }
        finally
        {
            HdModels.Current = saved;
            shed?.Free();
        }
    }

    // The shed's glTF materials, in surface order: two named after an original texture, three not.
    private static (StandardMaterial3D, float)[] ShedMaterials()
    {
        var image = Image.CreateEmpty(PaintSide, PaintSide, false, Image.Format.Rgba8);
        image.Fill(new Color(0.9f, 0.6f, 0.1f));
        return new[]
        {
            (new StandardMaterial3D { ResourceName = SkinClamped }, 1f),
            (new StandardMaterial3D { ResourceName = SkinTiled, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded }, 2f),
            (new StandardMaterial3D
            {
                ResourceName = PackPaint, AlbedoTexture = TextureUpload.Create(image), AlbedoColor = PaintFactor,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled, Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor,
                AlphaScissorThreshold = PaintCutoff,
            }, 1f),
            (new StandardMaterial3D
            {
                ResourceName = PackGlass, AlbedoColor = new Color(0.2f, 0.4f, 0.9f, 0.5f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            }, 1f),
            (new StandardMaterial3D { ResourceName = PackLamp, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded }, 1f),
        };
    }

    private static string Code(ShaderMaterial material) => material.Shader?.Code ?? string.Empty;

    private static Texture2D? Albedo(ShaderMaterial material) => material.GetShaderParameter("albedo_tex").As<Texture2D>();

    // The world's unlit variant: Original drops the SUNLIGHT dimming, Enhanced keeps the unshaded arm.
    private static bool Unlit(ShaderMaterial material) => GraphicsMode.Enhanced
        ? Code(material).Contains("unshaded", StringComparison.Ordinal)
        : !Code(material).Contains("ALBEDO *= csky_world_light_at", StringComparison.Ordinal);

    // A replaced node: drawn from the pack, everything else as built without it.
    private static void SameNode(TestContext ctx, Node3D plain, Node3D packed, int index, ArrayMesh? expected, string label)
    {
        var a = ByIndex(plain, index);
        var b = ByIndex(packed, index);
        ctx.Check(a != null && b != null, $"{label}: built in both builds");
        if (a == null || b == null)
        {
            return;
        }

        var drawn = DrawnMesh(b);
        ctx.Check(expected != null && drawn != null && !ReferenceEquals(drawn, expected)
                && drawn.GetSurfaceCount() == expected.GetSurfaceCount() && drawn.GetAabb() == expected.GetAabb(),
            $"{label}: draws the builder's copy of the pack's mesh");
        ctx.Check(drawn != null && Enumerable.Range(0, drawn.GetSurfaceCount())
                .All(i => drawn.SurfaceGetMaterial(i) is ShaderMaterial m && ShaderTwins.IsTracked(m)),
            $"{label}: every replaced surface wears a tracked remake shader, no StandardMaterial3D");
        ctx.Check(DrawnMesh(a)?.GetAabb() != expected?.GetAabb(), $"{label}: draws the gamez model without the pack");
        var gameplay = MeshChild(b) is { } instance ? BuiltNode.GameplayMesh(instance) : null;
        ctx.Check(gameplay != null && gameplay.GetAabb() == DrawnMesh(a)?.GetAabb(),
            $"{label}: the hulls and hit boxes read the gamez model");
        ctx.Check(MeshChild(b)?.Position == Vector3.Zero, $"{label}: the replacement's instance sits at the node origin");
        SameRest(ctx, a, b, label);
    }

    // A node the pack names but must not replace, or one it does not name at all.
    private static void KeptNode(TestContext ctx, Node3D plain, Node3D packed, int index, ArrayMesh? offered, string label)
    {
        var a = ByIndex(plain, index);
        var b = ByIndex(packed, index);
        ctx.Check(a != null && b != null && DrawnMesh(b) != null, $"{label}: built with a mesh in both builds");
        if (a == null || b == null)
        {
            return;
        }

        var mesh = DrawnMesh(b);
        ctx.Check(mesh != null && (offered == null || !ReferenceEquals(mesh, offered))
                && mesh.GetSurfaceCount() == DrawnMesh(a)?.GetSurfaceCount() && mesh.GetAabb() == DrawnMesh(a)?.GetAabb(),
            $"{label}: keeps its gamez model");
        ctx.Check(MeshChild(a)?.Position == MeshChild(b)?.Position, $"{label}: keeps its mesh instance's position");
        SameRest(ctx, a, b, label);
    }

    private static void SameRest(TestContext ctx, Node3D a, Node3D b, string label)
    {
        ctx.Check(BuiltNode.NameOf(a) == BuiltNode.NameOf(b), $"{label}: the name meta is unchanged");
        ctx.Same(a.GetMeta(BuiltNode.IndexMeta).AsInt32(), b.GetMeta(BuiltNode.IndexMeta).AsInt32(), $"{label}: the index meta");
        ctx.Check(a.Transform.IsEqualApprox(b.Transform) && a.Transform == b.Transform, $"{label}: the transform is unchanged");
        ctx.Check(a.Visible == b.Visible, $"{label}: the visibility is unchanged");
        var ma = MeshChild(a);
        var mb = MeshChild(b);
        ctx.Check(ma != null && mb != null
                && ma.GetInstanceShaderParameter("node_bias").AsSingle() == mb.GetInstanceShaderParameter("node_bias").AsSingle()
                && ma.Layers == mb.Layers && ma.CastShadow == mb.CastShadow,
            $"{label}: node_bias, layer and shadow setting unchanged");
        var ca = Colliders(a);
        var cb = Colliders(b);
        ctx.Check(ca.SequenceEqual(cb), $"{label}: the {cb.Count} collider shapes are unchanged");
    }

    // Each collider body's name with one shape's face list, flattened in child order.
    private static List<string> Colliders(Node3D node)
    {
        var shapes = new List<string>();
        foreach (var body in node.GetChildren().OfType<StaticBody3D>())
        {
            foreach (var shape in body.GetChildren().OfType<CollisionShape3D>())
            {
                var faces = (shape.Shape as ConcavePolygonShape3D)?.GetFaces() ?? Array.Empty<Vector3>();
                shapes.Add($"{body.Name}:{string.Join(";", faces)}");
            }
        }

        return shapes;
    }

    private static Built BuildWorld(GameZ gamez, TextureArchive textures, WeaponDef weapon, HdModels pack)
    {
        var saved = HdModels.Current;
        HdModels.Current = pack;
        try
        {
            var builder = new WorldBuilder(gamez, textures, collision: true) { HdChapter = Chapter };
            var world = builder.Build("world1");
            world.AddChild(builder.Cycler);
            int replaced = builder.Scene.ReplacedMeshCount;
            var pool = new ProjectilePool(textures, null, null, flyoutGamez: gamez, flyoutScene: builder.Scene);
            var flyout = pool.BuildFlyoutBody(weapon) ?? new Node3D();
            pool.Free();
            return new Built(world, flyout, replaced, builder.Scene.ReplacedMeshCount - replaced, builder.Scene);
        }
        finally
        {
            HdModels.Current = saved;
        }
    }

    private static Node3D BuildPlane(GameZ gamez, TextureArchive textures, string plane, HdModels pack)
    {
        var saved = HdModels.Current;
        HdModels.Current = pack;
        try
        {
            return new PlaneBuilder(gamez, textures, spinningProps: true).Build(plane);
        }
        finally
        {
            HdModels.Current = saved;
        }
    }

    // The first visible node of the airframe drawing a mesh, by its gamez name.
    private static string PlaneMeshNode(GameZ gamez, TextureArchive textures, string plane)
    {
        var saved = HdModels.Current;
        HdModels.Current = HdModels.Open(Path.GetTempPath(), "csvm-no-such-pack");
        try
        {
            var model = new PlaneBuilder(gamez, textures, spinningProps: true).Build(plane);
            string name = Nodes(model).Where(n => n.Visible && DrawnMesh(n) != null).Select(BuiltNode.NameOf).FirstOrDefault() ?? string.Empty;
            model.Free();
            return name;
        }
        finally
        {
            HdModels.Current.Dispose();
            HdModels.Current = saved;
        }
    }

    // One tetrahedron under a node named for the key, the shape SceneBuilder builds and the exporter
    // writes. Given materials, one tetrahedron surface each, with UVs inside the unit square or tiling.
    // Given copies, each surface holds that many, a millimetre apart along x, so none merges.
    private static Error WriteModel(string path, string node, IReadOnlyList<(StandardMaterial3D Material, float UvScale)>? materials = null, int copies = 1)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var mesh = new ArrayMesh();
        materials ??= new[] { (new StandardMaterial3D { AlbedoColor = new Color(0.8f, 0.3f, 0.2f) }, 1f) };
        var corners = new[] { new Vector3(0, 0, 0), new Vector3(2, 0, 0), new Vector3(0, 3, 0), new Vector3(0, 0, 1) };
        var faces = new[] { 0, 1, 2, 0, 3, 1, 0, 2, 3, 1, 3, 2 };
        foreach (var (material, uvScale) in materials)
        {
            var uvs = new[] { new Vector2(0, 0), new Vector2(uvScale, 0), new Vector2(0, uvScale), new Vector2(uvScale, uvScale) };
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = Enumerable.Range(0, copies).SelectMany(c => corners.Select(v => v + new Vector3(c * 1e-3f, 0, 0))).ToArray();
            arrays[(int)Mesh.ArrayType.TexUV] = Enumerable.Range(0, copies).SelectMany(_ => uvs).ToArray();
            arrays[(int)Mesh.ArrayType.Index] = Enumerable.Range(0, copies).SelectMany(c => faces.Select(i => i + (4 * c))).ToArray();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, material);
        }

        var scene = new Node3D { Name = "pack_scene" };
        var holder = new Node3D { Name = node };
        holder.SetMeta(BuiltNode.NameMeta, node);
        holder.AddChild(new MeshInstance3D { Name = "mesh", Mesh = mesh });
        scene.AddChild(holder);
        try
        {
            return GltfExporter.Export(scene, path);
        }
        finally
        {
            scene.Free();
        }
    }

    // The suite's chapter world under world1's grid: a shed, a tank, a cell-sized ground tile, a facade
    // and a glow sprite. The weapon's flyout root sits beside it. Every node carries a transform, so
    // none reads as parked at the origin.
    private static GameZ WorldGamez(string flyoutModel)
    {
        var gamez = new GameZ();
        gamez.Materials.Add(new GameZMaterial { Color = new Color(0.5f, 0.5f, 0.5f) });
        gamez.Materials.Add(new GameZMaterial { TextureName = SkinTexture });
        int shed = AddMesh(gamez, Box(new Vector3(-4, 0, -3), new Vector3(4, 5, 3)));
        int crate = AddMesh(gamez, Box(new Vector3(-1, 0, -1), new Vector3(1, 2, 1), material: 1));
        int tank = AddMesh(gamez, Box(new Vector3(-2.5f, 0, -2.5f), new Vector3(2.5f, 7, 2.5f)));
        int ground = AddMesh(gamez, Quad(new Vector3(-50, 0, -50), new Vector3(50, 0, -50), new Vector3(50, 0, 50), new Vector3(-50, 0, 50)));
        int facade = AddMesh(gamez, Quad(new Vector3(-1, 0, 0), new Vector3(1, 0, 0), new Vector3(1, 4, 0), new Vector3(-1, 4, 0)));
        gamez.Meshes[facade].ModelType = "Facade";
        gamez.Meshes[facade].FacadeMode = "CylindricalY";
        int glow = AddMesh(gamez, Quad(new Vector3(-0.5f, 3, 0), new Vector3(0.5f, 3, 0), new Vector3(0.5f, 4, 0), new Vector3(-0.5f, 4, 0)));
        gamez.Meshes[glow].ModelType = "Facade";
        gamez.Meshes[glow].FacadeMode = "SphericalY";
        int body = AddMesh(gamez, Box(new Vector3(-0.3f, -0.3f, -1.6f), new Vector3(0.3f, 0.3f, 1.6f)));
        int fin = AddMesh(gamez, Box(new Vector3(-0.3f, -0.03f, -0.2f), new Vector3(0.3f, 0.03f, 0.2f)));

        var world = AddNode(gamez, "world1", -1, Vector3.Zero, kind: "World");
        world.Local = null;
        world.HasArea = true;
        world.AreaLeft = -Cell * Cells;
        world.AreaTop = -Cell * Cells;
        world.AreaRight = 0f;
        world.AreaBottom = 0f;
        world.PartitionCols = world.PartitionRows = Cells;
        var shedRoot = AddNode(gamez, "probe_shed", -1, new Vector3(-220, 0, -120));
        Child(world, shedRoot);
        Child(shedRoot, AddNode(gamez, ReplacedWorld, shed, new Vector3(1, 0, 2)));
        Child(world, AddNode(gamez, Unrelated, tank, new Vector3(-260, 0, -140)));
        Child(world, AddNode(gamez, Crate, crate, new Vector3(-210, 0, -130)));
        Child(world, AddNode(gamez, Terrain, ground, new Vector3(-150, 0, -150)));
        Child(world, AddNode(gamez, Facade, facade, new Vector3(-230, 0, -110)));
        Child(world, AddNode(gamez, Glow, glow, new Vector3(-240, 0, -110)));
        var flyout = AddNode(gamez, flyoutModel, -1, Vector3.Zero);
        Child(flyout, AddNode(gamez, FlyoutBody, body, Vector3.Zero));
        Child(flyout, AddNode(gamez, FlyoutFin, fin, new Vector3(0.6f, 0, 0.4f)));

        // Outside the world: a skinned box with a decal at two priorities on its front face. Two
        // plain boxes take an empty and an unusable pack file.
        gamez.Materials.Add(new GameZMaterial { TextureName = DecalTexture });
        var signMesh = Box(new Vector3(-1, 0, -0.2f), new Vector3(1, 1, 0.2f), material: 1);
        foreach (int priority in new[] { 1, 2 })
        {
            var decal = new GameZPolygon { MaterialIndex = 2, Priority = priority };
            decal.VertexIndices.AddRange(signMesh.Polygons[0].VertexIndices);
            decal.UvCoords = new List<Vector2> { new(0, 1), new(1, 1), new(1, 0), new(0, 0) };
            signMesh.Polygons.Add(decal);
        }

        AddNode(gamez, Sign, AddMesh(gamez, signMesh), Vector3.Zero);
        AddNode(gamez, Hidden, AddMesh(gamez, Box(new Vector3(-1, 0, -1), new Vector3(1, 1, 1))), Vector3.Zero);
        AddNode(gamez, Unmatched, AddMesh(gamez, Box(new Vector3(-1, 0, -1), new Vector3(1, 1, 1))), Vector3.Zero);
        return gamez;
    }

    private static GameZNode AddNode(GameZ gamez, string name, int mesh, Vector3 at, string kind = "Object3d")
    {
        var node = new GameZNode
        {
            Kind = kind,
            Name = name,
            MeshIndex = mesh,
            Index = gamez.Nodes.Count,
            Local = new Transform3D(Basis.Identity, at),
        };
        gamez.Nodes.Add(node);
        return node;
    }

    private static void Child(GameZNode parent, GameZNode child) => parent.Children.Add(child.Index);

    private static int AddMesh(GameZ gamez, GameZMesh mesh)
    {
        gamez.Meshes.Add(mesh);
        return gamez.Meshes.Count - 1;
    }

    // A textured box maps the whole texture once onto every face, as the synthetic airframes do.
    private static GameZMesh Box(Vector3 lo, Vector3 hi, int material = 0)
    {
        var mesh = new GameZMesh();
        for (int c = 0; c < 8; c++)
        {
            mesh.Vertices.Add(new Vector3((c & 1) == 0 ? lo.X : hi.X, (c & 2) == 0 ? lo.Y : hi.Y, (c & 4) == 0 ? lo.Z : hi.Z));
        }

        // The faces index corners counter-clockwise around each z end, so the y-high pair swaps.
        int[] order = { 0, 1, 3, 2, 4, 5, 7, 6 };
        foreach (var face in BoxFaces)
        {
            var poly = new GameZPolygon { MaterialIndex = material };
            poly.VertexIndices.AddRange(face.Select(i => order[i]));
            if (material > 0)
            {
                poly.UvCoords = new List<Vector2> { new(0, 1), new(1, 1), new(1, 0), new(0, 0) };
            }

            mesh.Polygons.Add(poly);
        }

        return mesh;
    }

    private static GameZMesh Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        var mesh = new GameZMesh();
        mesh.Vertices.AddRange(new[] { a, b, c, d });
        var poly = new GameZPolygon { MaterialIndex = 0, ShowBackface = true };
        poly.VertexIndices.AddRange(new[] { 0, 1, 2, 3 });
        mesh.Polygons.Add(poly);
        return mesh;
    }

    private static int Index(GameZ gamez, string name) => gamez.FindByName(name)!.Index;

    private static IEnumerable<Node3D> Nodes(Node3D root) =>
        new[] { root }.Concat(root.FindChildren("*", "Node3D", recursive: true, owned: false).OfType<Node3D>())
            .Where(n => n.HasMeta(BuiltNode.IndexMeta));

    private static Node3D? ByIndex(Node3D root, int index) =>
        Nodes(root).FirstOrDefault(n => n.GetMeta(BuiltNode.IndexMeta).AsInt32() == index);

    // Every hull of the plane's collider, its placement and points, as one comparable string.
    private static string Hulls(Node3D plane) =>
        string.Join("|", PlaneCollider.Build(plane)?.Parts.Select(p => $"{p.Name}@{p.Local.Origin}:{string.Join(";", p.Hull.Points)}")
            ?? Array.Empty<string>());

    private static void SavePng(string folder, string name, Image.Format format, Color colour)
    {
        var image = Image.CreateEmpty(2, 2, false, format);
        image.Fill(colour);
        image.SavePng(Path.Combine(folder, name));
    }

    private static MeshInstance3D? MeshChild(Node3D? node) => node?.GetNodeOrNull<MeshInstance3D>("mesh");

    private static ArrayMesh? DrawnMesh(Node3D? node) => MeshChild(node)?.Mesh as ArrayMesh;

    // One build's world and flyout body, freed together.
    private sealed record Built(Node3D World, Node3D Flyout, int WorldReplaced, int FlyoutReplaced, SceneBuilder Scene)
    {
        internal void Free()
        {
            World.Free();
            Flyout.Free();
        }
    }
}
