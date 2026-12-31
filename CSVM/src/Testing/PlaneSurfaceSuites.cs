using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Extraction;
using CSVM.Mech3;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using CSVM.Mech3.Scene;
using CSVM.Tooling;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>A plane's surfaces that wear a paint of their own (<see cref="SurfaceCopies"/>).
/// The paint is made up, and has a copy for the surfaces a check names.</summary>
internal static class PlaneSurfaceSuites
{
    private const string Plane = "player_pfighter";
    private const string Skin = "dev_wing";
    private const string WingTop = "left-wing-top";
    private const string WingTopOuter = "left-wing-top-2";
    private const string WingBottom = "left-wing-bottom";
    private const string FinOuter = "left-fin-outer";
    private const string Aileron = "left-aileron";

    [Suite("plane-surface-copies",
        "a Devastator whose paint has a copy for one surface draws that copy on that surface's triangles and nowhere else: " +
        "the top of the left wing on the body, its torn panels, its wreck, the cockpit's copy of the body and a model pack's " +
        "mesh, an aileron a pack adds to the cockpit, and one face of a two-sided fin. A paint without copies builds the same meshes and surfaces as before. A repaint " +
        "adds a copy, changes one in place and takes one away, the cockpit twins follow, and every copy follows the graphics switch")]
    internal static void Copies(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");
        var planes = ctx.Planes;
        using var textures = new TextureArchive(texturesPath);
        var wing = PlaneSurfaces.For(planes, planes.FindByName(Plane)!).Of(Skin)!;
        float AreaOf(string surface) => wing.Faces.Where(f => f.Surface == surface).Sum(f => f.Face.Normal.Length() / 2f);

        Build(planes, textures, null, out var plainModel);
        Build(planes, textures, new HashSet<string>(), out var noneModel);
        var copied = Build(planes, textures, new HashSet<string> { WingTop, WingTopOuter, WingBottom, FinOuter }, out var model);
        var wreck = copied.BuildDestroyed(Plane);
        var panel = new Node3D();
        bool wasEnhanced = GraphicsMode.Enhanced;
        string root = Path.Combine(ctx.ScratchDir, "plane-surface-copies");
        Node3D? packed = null, hinged = null;
        try
        {
            var before = Shape(plainModel);
            ctx.Check(before.Count > 0 && before.SequenceEqual(Shape(noneModel)), $"a paint that has no copy builds the {before.Count} meshes a pattern does, surface for surface");
            ctx.Check(!Meshes(noneModel).Any(m => m.HasMeta(BuiltNode.GamezMeshMeta)), $"and keeps each mesh it was built with");

            var top = Worn(model, copied, WingTop);
            float outside = Outside(top).Sum(Area);
            Near(ctx, AreaOf(WingTop), outside, $"square metres of the body in the copy of {WingTop}");
            ctx.Check(top.All(t => t.Centre.X < 0f), $"every triangle in it is on the left side");
            ctx.Check(Outside(top).All(t => t.Normal.Y >= -0.01f * t.Normal.Length()) || Outside(top).Where(t => t.Normal.Y < 0f).Sum(Area) < 0.2f * outside,
                $"and faces up, but for {Outside(top).Where(t => t.Normal.Y < 0f).Sum(Area):0.00} m2 of rim");
            ctx.Check(Worn(model, copied, WingBottom).Any(t => t.Path.Contains("pdp", StringComparison.Ordinal) && !t.Path.Contains("_h", StringComparison.Ordinal)), $"a torn panel of that wing wears it");
            ctx.Check(Worn(model, copied, WingTopOuter).Any(t => t.Path.Contains("cockpit1", StringComparison.Ordinal) && t.Centre.X < 0f), $"the cockpit's copy of the wing wears it");
            ctx.Check(wreck != null && Worn(wreck, copied, WingTop).Count > 0, $"a wreck piece wears it");

            var fin = Worn(model, copied, FinOuter);
            Near(ctx, AreaOf(FinOuter), Outside(fin).Sum(Area), $"square metres of the body in the copy of {FinOuter}");
            var faces = Meshes(model).SelectMany(Materials).Where(m => ShaderTwins.IsTracked(m) && m.Shader.Code.Contains("cull_back", StringComparison.Ordinal)).ToList();
            ctx.Check(faces.Count > 0
                && Meshes(model).SelectMany(Materials).Any(m => Wears(m, copied, FinOuter) && !ShaderTwins.IsTwoSided(m)),
                $"a two-sided fin shows it on one face, with {faces.Count} material(s) for other faces");

            // The twins a body cockpit draws share the body's meshes.
            var twins = copied.FlatBody(model, panel, Array.Empty<string>());
            ctx.Check(twins.Count > 0 && twins.All(t => t.Twin.Mesh == t.Original.Mesh), $"{twins.Count} cockpit twins draw the divided meshes");
            GraphicsMode.Set(!wasEnhanced);
            ShaderTwins.Regenerate();
            var stale = Meshes(model).Concat(twins.Select(t => t.Twin)).SelectMany(Materials).Count(ShaderTwins.IsStale);
            ctx.Same(0, stale, $"materials that kept the other graphics mode's shader");
            GraphicsMode.Set(wasEnhanced);
            ShaderTwins.Regenerate();

            var divided = Meshes(model).Select(m => m.Mesh).ToList();
            copied.Repaint(Scheme(new HashSet<string> { WingTop, WingTopOuter, WingBottom, FinOuter }));
            ctx.Check(divided.SequenceEqual(Meshes(model).Select(m => m.Mesh)), $"a repaint with the same copies keeps every mesh");
            Near(ctx, AreaOf(WingTop), Outside(Worn(model, copied, WingTop)).Sum(Area), $"square metres in the new paint's copy");
            copied.Repaint(Scheme(null));
            ctx.Check(before.SequenceEqual(Shape(model)) && twins.All(t => t.Twin.Mesh == t.Original.Mesh), $"a repaint without copies puts the undivided meshes back");
            ctx.Check(!Meshes(model).Any(m => m.HasMeta(BuiltNode.GamezMeshMeta)), $"and leaves no mark of them");
            copied.Repaint(Scheme(new HashSet<string> { WingTop }));
            Near(ctx, AreaOf(WingTop), Outside(Worn(model, copied, WingTop)).Sum(Area), $"square metres in a copy a repaint adds");

            // A model pack's file keeps the original's texture layout, as an export does.
            string folder = Path.Combine(root, "whole", "pack", "planes", Plane);
            Directory.CreateDirectory(folder);
            ctx.Same((long)Error.Ok, (long)GltfExporter.Export(plainModel, Path.Combine(folder, Plane + ".glb")), $"the pack's write result");
            var saved = HdModels.Current;
            using var pack = HdModels.Open(root, "whole");
            HdModels.Current = pack;
            try
            {
                var replaced = Build(planes, textures, new HashSet<string> { WingTop }, out packed);
                ctx.Check(replaced.ReplacedMeshCount > 0, $"the pack's file draws {replaced.ReplacedMeshCount} of the meshes");
                Near(ctx, AreaOf(WingTop), Outside(Worn(packed, replaced, WingTop)).Sum(Area), $"square metres of the pack's mesh in the copy");

                WriteAilerons(ctx, plainModel, Path.Combine(root, "hinged", "pack", "planes", Plane, "cockpit1.glb"));
                using var ailerons = HdModels.Open(root, "hinged");
                HdModels.Current = ailerons;
                var withThem = Build(planes, textures, new HashSet<string> { Aileron }, out hinged);
                var worn = Worn(hinged, withThem, Aileron).Where(t => t.Path.Contains("_aileron1", StringComparison.Ordinal)).ToLookup(t => t.Path.Contains("cockpit1", StringComparison.Ordinal));
                ctx.Check(withThem.InteriorHoldsAirframe && worn[false].Any(), $"the pack's ailerons are in the cockpit, and the outside one wears its copy");
                Near(ctx, worn[false].Sum(Area), worn[true].Sum(Area), $"square metres of the cockpit's ailerons in the copy of {Aileron}");
                ctx.Check(worn[true].All(t => t.Path.Contains("l_aileron1", StringComparison.Ordinal)), $"and none of them on the right one");
            }
            finally
            {
                HdModels.Current = saved;
            }
        }
        finally
        {
            GraphicsMode.Set(wasEnhanced);
            ShaderTwins.Regenerate();
            plainModel.Free();
            noneModel.Free();
            model.Free();
            wreck?.Free();
            packed?.Free();
            hinged?.Free();
            panel.Free();
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Suite("plane-paint-view",
        "the triangles the painter takes off a built Devastator are those it draws, whatever paint it wears: each surface " +
        "they name has the area its own copy is drawn on. A brush on the left wing's top from above paints that surface, the " +
        "copy comes out in the brush's colour under it, and the Fury's canopy frame lets the brush through its holes")]
    internal static void PaintedView(TestContext ctx)
    {
        ctx.RequireData(ctx.Data.Planes, $"planes gamez");
        TextureSet texturesPath = ctx.ChapterTextures("C1");
        ctx.RequireData(texturesPath, $"C1 textures");
        using var textures = new TextureArchive(texturesPath);
        var surfaces = PlaneSurfaces.For(ctx.Planes, ctx.Planes.FindByName(Plane)!);
        var names = surfaces.Of(Skin)!.Names.ToHashSet();
        var plain = new PlaneBuilder(ctx.Planes, textures, scheme: Scheme(null));
        var plainModel = plain.Build(Plane);
        var copied = new PlaneBuilder(ctx.Planes, textures, scheme: Scheme(names));
        var model = copied.Build(Plane);
        var fury = new PlaneBuilder(ctx.Planes, textures);
        var furyModel = fury.Build("player_fury");
        try
        {
            var drawn = plain.DrawnTriangles();
            ctx.Check(drawn.Count > 0 && drawn.Select(d => (d.At, d.Rest, d.Texture, d.Passes)).SequenceEqual(copied.DrawnTriangles().Select(d => (d.At, d.Rest, d.Texture, d.Passes))), $"{drawn.Count} triangles, the same with every surface in its own copy");
            ctx.Check(!drawn.Any(d => d.Texture.Equals(Skin, StringComparison.OrdinalIgnoreCase) && d.Holes != null), $"the wing's skin has no holes");
            ctx.Check(fury.DrawnTriangles().Any(d => d.Holes != null && !d.Passes), $"the Fury has a texture with holes");

            var plane = new PaintedPlane(drawn, surfaces.Of, new Dictionary<string, (int, int)> { [Skin] = (256, 128) });
            foreach (string name in names.Order(StringComparer.Ordinal))
            {
                float faces = plane.Faces.Where(f => f.Own?.Target.Surface == name).Sum(f => System.Numerics.Vector3.Cross(f.AB, f.AC).Length() / 2f);
                Near(ctx, Worn(model, copied, name).Sum(Area), faces, $"square metres of {name} in the painter's plane");
            }

            var wing = surfaces.Of(Skin)!.Faces.Where(f => f.Surface == WingTop).MaxBy(f => Area(f.Face)).Face;
            var eye = wing.Centre + (wing.Normal.Normalized() * 6f);
            var view = PaintView.Of(new Transform3D(Basis.Identity, eye).LookingAt(wing.Centre, Vector3.Forward), Projection.CreatePerspective(40f, 1f, 0.1f, 50f, false), new Vector2(500f, 500f));
            var hit = plane.Pick(view, view.Size / 2f);
            ctx.Check(hit is { Target: { } on } && on.Skin == Skin && on.Surface!.StartsWith(WingTop, StringComparison.Ordinal), $"the view from above the wing meets {hit?.Target}, {hit?.At.DistanceTo(wing.Centre):0.000} m from the face aimed at");
            var found = PaintProjection.Dab(plane, view, view.Size / 2f, 0.2f, 1);
            ctx.Check(found.ContainsKey(hit!.Value.Target!.Value) && found.Keys.All(t => t.Skin == Skin && t.Surface != null), $"the brush paints {string.Join(", ", found.Keys.Select(t => t.Surface))}");

            var job = new PaintJob { Scale = 1 };
            job.Planes[Plane] = new PaintJobPlane { Base = "TEST" };
            var doc = new PaintDocument(job, Plane, (_, _) => Flat());
            doc.AddSkin(Skin, 256, 128);
            doc.Begin(new PaintBrush(PaintLayer.Paint, 200, 30, 10));
            foreach (var (target, mask) in found)
                doc.Cover(target, mask);
            doc.End();
            var scheme = Scheme(null);
            scheme.SurfacePaint = (skin, surface) => new PaintTarget(skin, surface) is var at && doc.Targets.Contains(at) ? doc.Finished(at) : null;
            copied.Repaint(scheme);
            using var image = TextureUpload.ReadBack(copied.Painter!.CopyFor(Skin, hit.Value.Target.Value.Surface!)!);
            string shown = image.GetPixel(hit.Value.X, hit.Value.Y).ToHtml(false);
            ctx.Check(shown == "c81e0a", $"{shown} is the colour under the brush in the copy the plane wears");
        }
        finally
        {
            plainModel.Free();
            model.Free();
            furyModel.Free();
        }
    }

    // Both outside ailerons as a pack's cockpit file, at their own place in the interior's units.
    private static void WriteAilerons(TestContext ctx, Node3D model, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var file = new Node3D { Name = "file" };
        foreach (string name in new[] { "l_aileron1", "r_aileron1" })
        {
            var outside = Meshes(model).First(m => BuiltNode.NameOf((Node3D)m.GetParent()) == name);
            var units = new Transform3D(Basis.FromScale(Vector3.One / PlaneBuilder.InteriorScale), Vector3.Zero);
            var aileron = new Node3D { Name = name, Transform = units * WorldAndToolSuites.AirframeTransform((Node3D)outside.GetParent(), model) };
            aileron.SetMeta(BuiltNode.NameMeta, name);
            aileron.AddChild(new MeshInstance3D { Name = "mesh", Mesh = outside.Mesh });
            file.AddChild(aileron);
        }

        ctx.Same((long)Error.Ok, (long)GltfExporter.Export(file, path), $"the ailerons' write result");
        file.Free();
    }

    private static PlaneBuilder Build(GameZ planes, TextureArchive textures, HashSet<string>? surfaces, out Node3D model)
    {
        var builder = new PlaneBuilder(planes, textures, spinningProps: true, scheme: Scheme(surfaces), cockpitInterior: true);
        model = builder.Build(Plane);
        return builder;
    }

    private static PaintScheme Scheme(HashSet<string>? surfaces) => new()
    {
        Pattern = "player_fortune",
        SurfacePaint = surfaces == null ? null : (skin, surface) => skin == Skin && surface != null && surfaces.Contains(surface) ? Flat() : null,
    };

    private static PaintBitmap Flat()
    {
        const int N = 64 * 64;
        var bitmap = new PaintBitmap { Width = 64, Height = 64, Shading = new byte[3 * N], Slot1 = new byte[N], Slot2 = new byte[N], Slot3 = new byte[N] };
        for (int i = 0; i < N; i++)
            bitmap.Shading[(i * 3) + 1] = 255;
        return bitmap;
    }

    private static List<MeshInstance3D> Meshes(Node root) =>
        root.FindChildren("mesh", nameof(MeshInstance3D), true, false).Cast<MeshInstance3D>().ToList();

    private static IEnumerable<ShaderMaterial> Materials(MeshInstance3D mesh) =>
        Enumerable.Range(0, mesh.Mesh.GetSurfaceCount()).Select(mesh.GetActiveMaterial).OfType<ShaderMaterial>();

    // Each mesh's node, surface count and vertices per surface.
    private static List<string> Shape(Node3D model) => Meshes(model).Select(m => m.GetParent().Name + ":"
        + string.Join(',', Enumerable.Range(0, m.Mesh.GetSurfaceCount()).Select(s => ((ArrayMesh)m.Mesh).SurfaceGetArrayLen(s)))).ToList();

    private static bool Wears(ShaderMaterial material, PlaneBuilder builder, string surface) =>
        builder.Painter?.CopyFor(Skin, surface) is { } copy && material.GetShaderParameter("albedo_tex").AsGodotObject() == copy;

    // The triangles that draw a surface's copy, posed as the tree stands and with their node path.
    private static List<PaintTriangle> Worn(Node3D root, PlaneBuilder builder, string surface)
    {
        var worn = new List<PaintTriangle>();
        foreach (var mesh in Meshes(root))
        {
            var pose = Transform3D.Identity;
            string path = string.Empty;
            for (Node? at = mesh; at is Node3D n && at != root; at = at.GetParent())
                (pose, path) = (n.Transform * pose, $"{BuiltNode.NameOf(n)}/{path}");
            for (int s = 0; s < mesh.Mesh.GetSurfaceCount(); s++)
            {
                if (mesh.GetActiveMaterial(s) is not ShaderMaterial material || !Wears(material, builder, surface))
                    continue;
                var arrays = mesh.Mesh.SurfaceGetArrays(s);
                var v = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                var index = arrays[(int)Mesh.ArrayType.Index].VariantType == Variant.Type.Nil ? Enumerable.Range(0, v.Length).ToArray() : arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
                bool back = material.Shader.Code.Contains("cull_back", StringComparison.Ordinal);
                for (int i = 0; i + 2 < index.Length; i += 3)
                {
                    var t = new PaintTriangle(v[index[i]], v[index[i + 1]], v[index[i + 2]], default, default, default, path, false).Placed(pose);
                    worn.Add(back ? t.Reversed : t);
                }
            }
        }

        return worn;
    }

    // Those of the undamaged body, which PlaneSurfaces divides.
    private static List<PaintTriangle> Outside(List<PaintTriangle> triangles) =>
        triangles.Where(t => !t.Path.Split('/').Any(AirframeParts.LeavesOutside)).ToList();

    private static void Near(TestContext ctx, float want, float got, string what) =>
        ctx.Check(MathF.Abs(want - got) < 0.05f, $"{got:0.00} of {want:0.00} {what}");

    private static float Area(PaintTriangle triangle) => triangle.Normal.Length() / 2f;
}
