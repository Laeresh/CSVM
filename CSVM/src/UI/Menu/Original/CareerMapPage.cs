using System;
using System.Collections.Generic;
using CSVM.Session.Career;
using CSVM.UI.Boards;

namespace CSVM.UI.Menu.Original;

/// <summary>A latitude/longitude window drawn linearly into an authored rectangle.</summary>
internal readonly record struct MapWindow(double West, double East, double South, double North, float X, float Y, float Width, float Height)
{
    public bool Holds(double lat, double lon) => lon >= West && lon <= East && lat >= South && lat <= North;

    public float ToX(double lon) => X + (float)((lon - West) / (East - West) * Width);

    public float ToY(double lat) => Y + (float)((North - lat) / (North - South) * Height);

    /// <summary>The part of the edge from (lon1, lat1) to (lon2, lat2) inside the window, in authored
    /// pixels, or null when none is (Liang-Barsky).</summary>
    public (float X1, float Y1, float X2, float Y2)? Clip(double lon1, double lat1, double lon2, double lat2)
    {
        double t0 = 0, t1 = 1, dx = lon2 - lon1, dy = lat2 - lat1;
        foreach (var (p, q) in new[] { (-dx, lon1 - West), (dx, East - lon1), (-dy, lat1 - South), (dy, North - lat1) })
        {
            if (p == 0)
            {
                if (q < 0)
                {
                    return null;
                }

                continue;
            }

            double t = q / p;
            if (p < 0)
            {
                t0 = Math.Max(t0, t);
            }
            else
            {
                t1 = Math.Min(t1, t);
            }

            if (t0 > t1)
            {
                return null;
            }
        }

        return (ToX(lon1 + (t0 * dx)), ToY(lat1 + (t0 * dy)), ToX(lon1 + (t1 * dx)), ToY(lat1 + (t1 * dy)));
    }
}

/// <summary>
/// The career's strategic map on the open scrapbook. The nations lie semi-transparent and outlined
/// over the Natural Earth ground, Hawaii in a corner inset, with a pin per port. Each window
/// is a plain latitude/longitude rectangle (no projection), the same windows
/// <c>scripts/CropCareerMapGround.ps1</c> cropped the ground to. The menu has no polygon fill, so a
/// nation is filled with one-pixel rows.
/// </summary>
internal static class CareerMapPage
{
    /// <summary>The mainland's ground, committed under a name the editor does not import.</summary>
    public const string MainlandArt = "res://data/career_map_mainland.jpg.bin";

    /// <summary>The Hawaii inset's ground.</summary>
    public const string HawaiiArt = "res://data/career_map_hawaii.jpg.bin";

    private const float FillOpacity = 0.35f;
    private const float PinSize = 6f;
    private const float MooredPinSize = 9f;
    private const float PickRing = 14f;

    // A muted fill per nation, cycled in the file's (name) order.
    private static readonly BoardTint[] Tints =
    {
        new(196, 72, 56), new(70, 120, 190), new(214, 170, 60), new(110, 160, 80),
        new(150, 90, 170), new(60, 160, 160), new(200, 120, 150),
    };

    // The rows and outlines of the last nations drawn, which do not change while the game runs.
    private static (CareerNations Nations, List<BoardFill> Fills, List<BoardStroke> Strokes)? _drawn;

    /// <summary>The mainland window, across the spread above the port rows. The windows match
    /// <c>CSVM/data/career_map_ground.json</c>.</summary>
    public static MapWindow Mainland { get; } = new(-135, -60, 22, 55, 80f, 56f, 640f, 640f * 33f / 75f);

    /// <summary>The Hawaii inset in the mainland's lower left corner, which is open Pacific there, so
    /// no mainland nation needs cutting out of it.</summary>
    public static MapWindow Hawaii { get; } = new(-179, -151, 11, 32, 80f, 56f + (640f * 33f / 75f) - 96f, 128f, 96f);

    /// <summary>The window a port's pin stands in.</summary>
    public static MapWindow WindowOf(Port port)
    {
        ArgumentNullException.ThrowIfNull(port);
        return Mainland.Holds(port.Lat, port.Lon) ? Mainland : Hawaii;
    }

    /// <summary>The ground, the nations and the pins, <paramref name="moored"/> marked and
    /// <paramref name="picked"/> ringed and named.</summary>
    public static void Compose(BoardLayers layers, CareerNations nations, Port moored, Port? picked, float captionSize)
    {
        ArgumentNullException.ThrowIfNull(layers);
        ArgumentNullException.ThrowIfNull(nations);
        var (fills, strokes) = Nations(nations);
        foreach (var (window, art) in new[] { (Mainland, MainlandArt), (Hawaii, HawaiiArt) })
        {
            layers.Backdrop.Add(new BoardPicture(new BoardArt(BoardArtLibrary.Loose, art), window.X, window.Y,
                Width: window.Width, Height: window.Height));
        }

        layers.Fills.AddRange(fills);
        layers.Strokes.AddRange(strokes);
        foreach (var window in new[] { Mainland, Hawaii })
        {
            layers.Fills.Add(new BoardFill(window.X, window.Y, window.Width, window.Height, 40, 30, 20, Border: true));
        }

        foreach (var port in CareerPorts.All)
        {
            var window = WindowOf(port);
            float x = window.ToX(port.Lon), y = window.ToY(port.Lat);
            bool here = port == moored;
            float size = here ? MooredPinSize : PinSize;
            layers.Fills.Add(here
                ? new BoardFill(x - (size / 2f), y - (size / 2f), size, size, 30, 70, 170)
                : new BoardFill(x - (size / 2f), y - (size / 2f), size, size, 160, 20, 20));
            if (port == picked)
            {
                layers.Fills.Add(new BoardFill(x - (PickRing / 2f), y - (PickRing / 2f), PickRing, PickRing, 0, 0, 0, Border: true));
                layers.Lines.Add(new BoardLine(port.Name, x + PickRing, y - captionSize, 0f, captionSize, BoardInk.Heading, Bold: true));
            }
        }
    }

    // The nations' fill rows and outlines in both windows, built once per polygon set.
    private static (List<BoardFill> Fills, List<BoardStroke> Strokes) Nations(CareerNations nations)
    {
        if (_drawn is { } drawn && drawn.Nations == nations)
        {
            return (drawn.Fills, drawn.Strokes);
        }

        var fills = new List<BoardFill>();
        var strokes = new List<BoardStroke>();
        for (int n = 0; n < nations.Nations.Count; n++)
        {
            var rings = nations.Nations[n].Rings;
            var tint = Tints[n % Tints.Length];
            foreach (var window in new[] { Mainland, Hawaii })
            {
                Fill(fills, window, rings, tint);
                foreach (var ring in rings)
                {
                    for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
                    {
                        if (window.Clip(ring[j][0], ring[j][1], ring[i][0], ring[i][1]) is { } s)
                        {
                            strokes.Add(new BoardStroke(s.X1, s.Y1, s.X2, s.Y2, 60, 40, 30, 0.8f));
                        }
                    }
                }
            }
        }

        _drawn = (nations, fills, strokes);
        return (fills, strokes);
    }

    // One nation's rings as one-pixel rows across the window, even-odd over every ring's edges.
    private static void Fill(List<BoardFill> fills, MapWindow w, double[][][] rings, BoardTint tint)
    {
        var xs = new List<double>();
        for (int row = 0; row < (int)w.Height; row++)
        {
            double lat = w.North - ((row + 0.5) / w.Height * (w.North - w.South));
            xs.Clear();
            foreach (var ring in rings)
            {
                for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
                {
                    double yi = ring[i][1], yj = ring[j][1];
                    if ((yi > lat) != (yj > lat))
                    {
                        xs.Add(ring[i][0] + ((lat - yi) / (yj - yi) * (ring[j][0] - ring[i][0])));
                    }
                }
            }

            xs.Sort();
            for (int k = 0; k + 1 < xs.Count; k += 2)
            {
                float x0 = w.ToX(Math.Max(xs[k], w.West)), x1 = w.ToX(Math.Min(xs[k + 1], w.East));
                if (x1 > x0)
                {
                    fills.Add(new BoardFill(x0, w.Y + row, x1 - x0, 1f, tint.R, tint.G, tint.B, FillOpacity));
                }
            }
        }
    }
}
