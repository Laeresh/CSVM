using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using CSVM.Extraction;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using CSVM.Spec;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// The surfaces a plane's skins divide into (<see cref="PlaneSurfaces"/>). Saved paint jobs store these
/// names and players share them. A job that uses a name dropped from the list below loses that paint.
/// </summary>
public class PlaneSurfacesTests
{
    // Every paintable skin of every stock plane, and its surfaces.
    private static readonly Dictionary<string, string> Stock = new()
    {
        ["agyro_fusalage1"] = "left-body left-fin left-wing right-body right-fin right-wing",
        ["agyro_fusalage2"] = "left-body left-wing right-body right-wing",
        ["agyro_fusalage3"] = "left-nose left-wing right-nose-bottom right-nose-outer right-tail right-wing",
        ["agyro_noglare"] = "left-nose right-nose",
        ["hel_engine"] = "left-pod-inner left-pod-outer left-trim right-pod-inner right-pod-outer right-trim",
        ["hel_fusalage1"] = "left-body right-body",
        ["hel_spinner"] = "left-trim right-trim",
        ["hel_wing"] = "left-fin-inner left-fin-outer left-tail-bottom left-tail-top left-wing-bottom left-wing-bottom-2 left-wing-top right-fin-inner right-fin-outer right-tail-bottom right-tail-top right-wing-bottom right-wing-bottom-2 right-wing-top",
        ["bal_bunghole"] = "left-trim right-trim trim",
        ["bal_flap"] = "left-aileron-bottom left-aileron-top left-elevator-bottom left-elevator-top left-pod-inner left-pod-outer left-rudder_1 left-rudder_2 left-trim nose-bottom_1 nose-bottom_2 nose-top right-aileron-bottom right-aileron-inner right-aileron-top right-elevator-bottom right-elevator-top right-elevator-top-2 right-nose right-pod-inner right-pod-outer right-rudder_1 right-rudder_2 wing",
        ["bal_fuslage"] = "left-body left-nose left-pod-inner left-pod-outer left-tail nose right-body right-nose right-pod-inner right-pod-outer right-tail right-wing",
        ["bal_spinner"] = "left-spinner-inner left-spinner-outer right-spinner-inner right-spinner-outer",
        ["bal_wing"] = "left-fin-outer left-fin-outer-2 left-tail-bottom left-tail-top left-wing-bottom left-wing-bottom-2 left-wing-top right-fin-outer right-fin-outer-2 right-tail-bottom right-tail-top right-wing-bottom right-wing-top",
        ["blo_fin"] = "left-fin right-fin",
        ["blo_fusalagebottom"] = "body nose",
        ["blo_fusalagetop"] = "body-outer body-top",
        ["blo_wing"] = "left-elevator-bottom left-elevator-top left-wing-bottom left-wing-top right-elevator-bottom right-elevator-top right-wing-bottom right-wing-top",
        ["bri_engine"] = "left-nose-bottom left-nose-top right-nose-bottom right-nose-top",
        ["bri_flap"] = "left-aileron-bottom left-aileron-top left-elevator-bottom left-elevator-top left-trim right-aileron-bottom right-aileron-top right-elevator-bottom right-trim",
        ["bri_fuselage"] = "left-body right-body",
        ["bri_reartop"] = "tail-bottom tail-top",
        ["bri_spinner"] = "left-spinner right-spinner",
        ["bri_wingbottom"] = "left-wing right-wing",
        ["bri_wingcenter"] = "left-fin_1 left-fin_2 left-fin_3 left-fin_4 left-tail left-wing nose-front nose-top right-fin_1 right-fin_2 right-tail right-trim tail-rear tail-rear-2",
        ["bri_wingctrbtm"] = "left-tail nose right-tail tail-bottom tail-bottom-2",
        ["bri_wingtop"] = "left-fin-inner left-fin-outer left-trim left-wing-top right-fin-inner right-fin-outer right-trim right-wing-front right-wing-top right-wing-top-2",
        ["dev_engine"] = "left-tail right-tail",
        ["dev_fusalage"] = "left-body left-nose right-body right-nose",
        ["dev_spinner"] = "tail-rear tail-rear-2",
        ["dev_wing"] = "left-aileron left-elevator-bottom left-elevator-top left-fin-inner left-fin-outer left-wing-bottom left-wing-bottom-2 left-wing-top left-wing-top-2 right-aileron right-elevator-bottom right-elevator-top right-fin-inner right-fin-outer right-wing-bottom right-wing-bottom-2 right-wing-top right-wing-top-2",
        ["dev_wingedge"] = "left-wing-front_1 left-wing-front_2 left-wing-front_3 left-wing-top_1 left-wing-top_2 nose right-wing-front_1 right-wing-front_2 right-wing-front_3 right-wing-top_1 right-wing-top_2 right-wing-top_3 right-wing-top_4",
        ["dev_wingflap"] = "left-nose nose-bottom nose-bottom-2 nose-top right-nose",
        ["fir_engine"] = "left-wing-rear left-wing-rear-2 right-wing",
        ["fir_fusalage"] = "body right-nose",
        ["fir_fusalagebot"] = "body",
        ["fir_spinner"] = "left-wing-bottom left-wing-top left-wing-top-2 right-wing-bottom right-wing-top right-wing-top-2",
        ["fir_tail"] = "left-rudder-inner left-rudder-outer right-rudder-inner right-rudder-outer",
        ["fir_wing"] = "left-wing-bottom left-wing-top right-wing-bottom right-wing-top",
        ["fur_cannon"] = "left-nose-outer left-nose-outer-2 left-nose-outer-3 nose-left nose-right right-nose-outer right-nose-outer-2 right-nose-outer-3 right-nose-rear",
        ["fur_engine"] = "left-nose-inner left-nose-outer left-nose-top right-nose-bottom right-nose-inner right-nose-outer trim",
        ["fur_fusalage1"] = "left-body right-body",
        ["fur_spinner"] = "left-spinner right-spinner",
        ["fur_wing"] = "left-aileron left-fin-inner left-fin-outer left-tail-bottom left-tail-bottom-2 left-tail-rear left-tail-top left-wing-bottom left-wing-rear left-wing-top right-aileron-bottom right-aileron-front right-aileron-top right-fin-inner right-fin-outer right-rudder-inner right-rudder-outer right-tail-bottom right-tail-top right-wing-bottom right-wing-front right-wing-top",
        ["kes_flap"] = "aileron left-aileron-bottom left-aileron-inner left-aileron-top_1 left-aileron-top_2 left-elevator-bottom_1 left-elevator-bottom_2 left-elevator-top_1 left-elevator-top_2 right-aileron-bottom right-aileron-top right-elevator-bottom_1 right-elevator-bottom_2 right-elevator-front_1 right-elevator-front_2 right-elevator-top_1 right-elevator-top_2",
        ["kes_fuselage"] = "left-body-inner left-body-outer right-body-inner right-body-outer right-nose",
        ["kes_gunhousing"] = "left-nose nose right-nose",
        ["kes_wingbottom"] = "left-nose left-wing-bottom left-wing-bottom-2 right-nose right-wing-bottom right-wing-bottom-2",
        ["kes_wingtop"] = "left-nose left-tail-bottom left-tail-top left-wing right-nose right-tail-bottom right-tail-top right-wing",
        ["pea_cowling"] = "nose-bottom nose-bottom-2 nose-top nose-top-2",
        ["pea_cowlingback"] = "nose",
        ["pea_flap"] = "left-aileron-bottom left-aileron-top right-aileron-bottom right-aileron-top",
        ["pea_fuslage"] = "left-body-inner left-body-outer right-body-inner right-body-outer",
        ["pea_spinner"] = "left-spinner spinner-bottom spinner-top",
        ["pea_wing"] = "left-elevator-bottom left-elevator-top left-fin-inner left-fin-inner-2 left-fin-inner-3 left-fin-outer left-nose left-wing-bottom left-wing-bottom-2 left-wing-top right-fin-inner right-fin-inner-2 right-fin-outer right-tail-bottom right-tail-top right-wing-bottom right-wing-top",
        ["war_engine"] = "left-nose left-wing-front left-wing-front-2 right-nose right-wing-front right-wing-front-2",
        ["war_fin"] = "left-fin-inner left-fin-outer right-rudder-inner right-rudder-outer",
        ["war_fusalage1"] = "left-body left-pod-inner left-pod-outer right-body right-pod-inner right-pod-outer",
        ["war_spinner"] = "left-nose left-wing-front left-wing-front-2 right-nose right-wing-front right-wing-front-2",
        ["war_wing"] = "left-fin left-tail-bottom left-tail-top left-wing-bottom left-wing-bottom-2 left-wing-rear left-wing-top left-wing-top-2 right-fin right-tail-bottom right-tail-top right-wing-bottom right-wing-bottom-2 right-wing-rear right-wing-top right-wing-top-2",
    };

    // The surfaces whose own triangles repeat the texture, which no division can part.
    private static readonly HashSet<string> Tiled = new()
    {
        "bal_flap/left-elevator-bottom", "bal_flap/left-elevator-top", "bal_flap/nose-bottom_1", "bal_flap/right-aileron-bottom",
        "bal_flap/right-aileron-top", "bal_flap/right-elevator-bottom", "bal_flap/right-elevator-top",
        "bri_wingcenter/left-fin_2", "bri_wingcenter/left-fin_3", "bri_wingcenter/right-fin_1", "bri_wingcenter/right-fin_2",
        "dev_wingedge/left-wing-front_1", "dev_wingedge/left-wing-front_2", "dev_wingedge/left-wing-front_3",
        "dev_wingedge/left-wing-top_1", "dev_wingedge/left-wing-top_2", "dev_wingedge/nose", "dev_wingedge/right-wing-front_1",
        "dev_wingedge/right-wing-front_2", "dev_wingedge/right-wing-front_3", "dev_wingedge/right-wing-top_1",
        "dev_wingedge/right-wing-top_2", "dev_wingedge/right-wing-top_4", "fir_engine/right-wing", "fur_engine/left-nose-inner",
        "fur_engine/right-nose-inner", "kes_flap/left-aileron-bottom", "kes_flap/left-aileron-top_1",
        "kes_flap/left-aileron-top_2", "kes_flap/left-elevator-bottom_1", "kes_flap/left-elevator-bottom_2",
        "kes_flap/left-elevator-top_1", "kes_flap/left-elevator-top_2", "kes_flap/right-aileron-bottom",
        "kes_flap/right-aileron-top", "kes_flap/right-elevator-bottom_1", "kes_flap/right-elevator-bottom_2",
        "kes_flap/right-elevator-front_2", "kes_flap/right-elevator-top_1", "kes_flap/right-elevator-top_2",
    };

    [Fact]
    public void TwoFacesOfOneWingThatShareTheirTexelsAreTwoSurfaces()
    {
        var d = SkinSurfaces.Divide(Quad("/leftwing", up: true).Concat(Quad("/leftwing", up: false)).ToList());

        Assert.Equal(new[] { "left-wing-bottom", "left-wing-top" }, d.Names);
        // Both triangles of a face are one surface, though they touch along an edge.
        Assert.Equal(2, d.Faces.Count(f => f.Surface == "left-wing-top"));
    }

    [Fact]
    public void ATwoSidedPlateHasASurfaceOnEachFace()
    {
        var plate = Quad("/leftwing", up: true).Select(t => t with { TwoSided = true }).ToList();
        var d = SkinSurfaces.Divide(plate);

        Assert.Equal(("left-wing-top", "left-wing-bottom"), d.Match(plate[0], placed: true));
    }

    [Fact]
    public void APartThatTilesItsTextureIsOneSurface()
    {
        var d = SkinSurfaces.Divide(Quad("/rightwing", up: true, at: 3f, tiles: 4f).ToList());

        Assert.Equal(new[] { "right-wing" }, d.Names);
    }

    [Fact]
    public void APartThatTilesItsTextureInTwoPlacesIsAPieceInEach()
    {
        var d = SkinSurfaces.Divide(Quad("/rightwing", up: true, at: 3f, tiles: 4f).Concat(Quad("/rightwing", up: true, at: 8f, tiles: 4f)).ToList());

        Assert.Equal(new[] { "right-wing_1", "right-wing_2" }, d.Names);
        Assert.All(d.Names, n => Assert.Equal("right-wing", SkinSurfaces.WholeOf(n)));
        Assert.All(new[] { "right-wing", "right-wing-2", "made_up" }, n => Assert.Null(SkinSurfaces.WholeOf(n)));
    }

    [GameFilesFact]
    public void TheStockSurfacesKeepTheirNames()
    {
        var found = Skins().ToDictionary(s => s.Texture, s => string.Join(' ', s.Surfaces.Names));

        Assert.Equal(Stock.OrderBy(s => s.Key, StringComparer.Ordinal), found.OrderBy(s => s.Key, StringComparer.Ordinal));
        Assert.All(found.Values.SelectMany(n => n.Split(' ')), n => Assert.Matches(new Regex("^[a-z0-9_-]{1,64}$"), n));
    }

    [GameFilesFact]
    public void FloatNoiseRenamesNoSurface()
    {
        var random = new Random(1);
        float Off() => (random.NextSingle() - 0.5f) * 2e-5f;
        Vector3 Move(Vector3 v) => v + new Vector3(Off(), Off(), Off());
        foreach (var (texture, surfaces) in Skins())
        {
            var moved = Drawn(surfaces).Select(t => t with { A = Move(t.A), B = Move(t.B), C = Move(t.C) }).ToList();
            Assert.Equal((texture, string.Join(' ', surfaces.Faces.Select(f => f.Surface))),
                (texture, string.Join(' ', SkinSurfaces.Divide(moved).Faces.Select(f => f.Surface))));
        }
    }

    [GameFilesFact]
    public void ADrawnTriangleFindsItsOwnSurface()
    {
        foreach (var (texture, surfaces) in Skins())
        {
            int lost = surfaces.Faces.Count(f => surfaces.Match(f.Face, placed: true).Front != f.Surface);
            // Two propeller hubs lay triangles over each other that show one line of their texture.
            Assert.True(lost <= (texture is "war_spinner" ? 10 : texture is "dev_fusalage" ? 1 : 0), $"{texture}: {lost}");
        }
    }

    [GameFilesFact]
    public void NoSurfaceShowsATexelTwice()
    {
        var repeats = new HashSet<string>();
        foreach (var (texture, surfaces) in Skins())
        {
            foreach (var surface in surfaces.Faces.GroupBy(f => f.Surface))
            {
                var (shown, twice) = Cover(surface.Select(f => f.Face));
                // A few texels of an edge two faces share fall in both.
                if (twice > shown / 500f)
                    repeats.Add($"{texture}/{surface.Key}");
            }
        }

        Assert.Equal(Tiled.Order(StringComparer.Ordinal), repeats.Where(r => !r.EndsWith("trim", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
    }

    // How many texels of a 256x256 skin the faces show, and how many at two places.
    private static (int Shown, int Twice) Cover(IEnumerable<PaintTriangle> faces)
    {
        const int Size = 256;
        var at = new Dictionary<int, List<(Vector3 Place, Vector3 Normal)>>();
        int twice = 0;
        foreach (var f in faces)
        {
            Vector2 a = f.Ua * Size, ab = (f.Ub * Size) - a, ac = (f.Uc * Size) - a;
            float turn = ab.Cross(ac);
            if (MathF.Abs(turn) < 1f)
                continue;
            float rim = 0.25f * MathF.Max(ab.Length(), MathF.Max(ac.Length(), (ab - ac).Length())) / MathF.Abs(turn);
            var low = a + ab.Min(ac).Min(Vector2.Zero);
            var high = a + ab.Max(ac).Max(Vector2.Zero);
            for (int y = (int)MathF.Floor(low.Y); y <= high.Y; y++)
            {
                for (int x = (int)MathF.Floor(low.X); x <= high.X; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f) - a;
                    float b = p.Cross(ac) / turn, c = ab.Cross(p) / turn;
                    if (b <= rim || c <= rim || b + c >= 1f - rim)
                        continue;
                    int texel = (Mathf.PosMod(y, Size) * Size) + Mathf.PosMod(x, Size);
                    var place = f.A + ((f.B - f.A) * b) + ((f.C - f.A) * c);
                    if (!at.TryGetValue(texel, out var places))
                        at[texel] = places = new();
                    if (places.Exists(o => o.Place.DistanceTo(place) > 0.05f || o.Normal.Dot(f.Normal) < 0f))
                        twice++;
                    places.Add((place, f.Normal));
                }
            }
        }

        return (at.Count, twice);
    }

    // The stock planes' skins that some pattern paints.
    private static IEnumerable<(string Texture, SkinSurfaces Surfaces)> Skins()
    {
        var planes = GameZZbd.Load(GameFilesData.Source, GameData.PlanesPath)!;
        planes.ApplyPolygonPatches("planes", File.ReadAllText(Path.Combine(TestData.RepoRoot, "CSVM", "data", "polygon_patches.json")), new List<string>());
        var library = PatternLibrary.Load(RofFiles.Open(GameFilesData.Source));
        foreach (var plane in AirframeRegistry.Stock)
        {
            var root = planes.FindByName(plane.Node)!;
            var patterns = library.PatternsFor(PlanePainter.PrefixFor(planes, root)!);
            var surfaces = PlaneSurfaces.For(planes, root);
            foreach (string texture in surfaces.Textures)
            {
                if (patterns.Any(p => library.Skin(p, PlanePainter.SkinNameFor(texture)) != null))
                    yield return (texture, surfaces.Of(texture)!);
            }
        }
    }

    // The triangles a skin was divided from: a two-sided one is two faces, one after the other.
    private static IEnumerable<PaintTriangle> Drawn(SkinSurfaces surfaces)
    {
        bool back = false;
        foreach (var (face, _) in surfaces.Faces)
        {
            if (!back)
                yield return face;
            back = !back && face.TwoSided;
        }
    }

    // A level wing face, its texture's whole square over it `tiles` times.
    private static IEnumerable<PaintTriangle> Quad(string path, bool up, float at = -3f, float tiles = 1f)
    {
        Vector3 P(float x, float z) => new(at + x, up ? 0.1f : 0f, z);
        Vector2 U(float x, float z) => new Vector2(x, z) * tiles;
        foreach (var (b, c) in new[] { (new Vector2(0f, 2f), new Vector2(2f, 2f)), (new Vector2(2f, 2f), new Vector2(2f, 0f)) })
        {
            var t = new PaintTriangle(P(0f, 0f), P(b.X, b.Y), P(c.X, c.Y), U(0f, 0f), U(b.X, b.Y) / 2f, U(c.X, c.Y) / 2f, path, false);
            yield return up ? t : t.Reversed;
        }
    }
}
