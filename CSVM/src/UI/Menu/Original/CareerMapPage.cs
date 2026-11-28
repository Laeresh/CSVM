using System;
using System.Collections.Generic;
using System.Linq;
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
/// The career's strategic map, two paper sheets lying on the table. The mainland sheet fills the
/// screen; Hawaii is a small sheet over its open Pacific. The nations lie semi-transparent and
/// outlined over each sheet's Natural Earth ground, with a city per port and the gang's zeppelin. Each window is a plain
/// latitude/longitude rectangle mapped linearly (no projection), the same windows
/// <c>scripts/CropCareerMapGround.ps1</c> cut the sheets to. The menu has no polygon fill, so a
/// nation is filled with one-pixel rows.
/// </summary>
internal static class CareerMapPage
{
    /// <summary>The mainland's sheet, committed under a name the editor does not import. Its deckled
    /// shape is the sibling <c>.mask.png.bin</c>.</summary>
    public const string MainlandArt = "res://data/career_map_mainland.jpg.bin";

    /// <summary>The Hawaii inset's sheet.</summary>
    public const string HawaiiArt = "res://data/career_map_hawaii.jpg.bin";

    /// <summary>The mainland sheet's paper round its map, in authored pixels.</summary>
    public const float MainlandMargin = 10f;

    /// <summary>The Hawaii sheet's paper round its map.</summary>
    public const float HawaiiMargin = 6f;

    // A port's hit box round its pin, split at the middle where two pins stand closer.
    private const float PinReach = 7f;

    private const float FillOpacity = 0.35f;
    private const float PickRing = 16f;

    // A port city's foot below its pin (CityBlocks).
    private const float CityFoot = 3f;

    // The pause sheet's own zeppelin icon (escape.zrd's MYZEP), 49 by 165 px nose up, shrunk to the
    // map's scale. Moored it lies level just above its port's city.
    private const string ZeppelinIcon = "NW-m1wv_icon";
    private const float ZeppelinScale = 0.3f;
    private const float MooredLift = 14f;

    // A port's city: three blocks on a base line, each (left, top, width) off the pin, their foot at
    // the pin's y plus CityFoot.
    private static readonly (float X, float Y, float W)[] CityBlocks = { (-6f, -1f, 3.5f), (-2f, -6f, 4f), (2.5f, -3f, 3.5f) };

    // A muted fill per nation, cycled in the file's (name) order.
    private static readonly BoardTint[] Tints =
    {
        new(196, 72, 56), new(70, 120, 190), new(214, 170, 60), new(110, 160, 80),
        new(150, 90, 170), new(60, 160, 160), new(200, 120, 150),
    };

    // The rows and outlines of the last nations drawn, which do not change while the game runs.
    private static (CareerNations Nations, List<BoardFill> Fills, List<BoardStroke> Strokes)? _drawn;

    /// <summary>The mainland's map inside its sheet, which fills the screen below the status tag and
    /// covers the scrapbook under it. A degree of longitude is drawn three quarters as long as one
    /// of latitude, true near 41 N. The windows match <c>CSVM/data/career_map_ground.json</c>.</summary>
    public static MapWindow Mainland { get; } = new(-135, -55, 15, 58, 16f, 34f, 768f, 550f);

    /// <summary>The Hawaii inset over the mainland's lower left corner, which is open Pacific there,
    /// so no mainland nation needs cutting out under it.</summary>
    public static MapWindow Hawaii { get; } = new(-179, -151, 11, 32, 28f, 446f, 144f, 116f);

    /// <summary>The window a port's pin stands in.</summary>
    public static MapWindow WindowOf(Port port)
    {
        ArgumentNullException.ThrowIfNull(port);
        return Mainland.Holds(port.Lat, port.Lon) ? Mainland : Hawaii;
    }

    /// <summary>Where a port's pin stands, in authored pixels.</summary>
    public static (float X, float Y) PinAt(Port port)
    {
        var window = WindowOf(port);
        return (window.ToX(port.Lon), window.ToY(port.Lat));
    }

    /// <summary>A port's hit box: a square round its pin, cut at the midpoint toward any pin inside
    /// it. Neah Bay and La Push each keep a half.</summary>
    public static (float X, float Y, float Width, float Height) PinBox(Port port)
    {
        var (x, y) = PinAt(port);
        float left = x - PinReach, right = x + PinReach, top = y - PinReach, bottom = y + PinReach;
        foreach (var other in CareerPorts.All.Where(o => o != port))
        {
            var (ox, oy) = PinAt(other);
            if (Math.Abs(ox - x) >= 2f * PinReach || Math.Abs(oy - y) >= 2f * PinReach)
            {
                continue;
            }

            // Split along the axis the two pins lie further apart on.
            if (Math.Abs(oy - y) >= Math.Abs(ox - x))
            {
                (top, bottom) = oy < y ? (Math.Max(top, (y + oy) / 2f), bottom) : (top, Math.Min(bottom, (y + oy) / 2f));
            }
            else
            {
                (left, right) = ox < x ? (Math.Max(left, (x + ox) / 2f), right) : (left, Math.Min(right, (x + ox) / 2f));
            }
        }

        return (left, top, right - left, bottom - top);
    }

    /// <summary>The two sheets, the nations and a city per port, <paramref name="moored"/>'s blue and
    /// <paramref name="picked"/> ringed. The zeppelin's icon stands at <paramref name="voyage"/>, a point
    /// and a heading in revolutions, else level above the moored city.</summary>
    public static void Compose(BoardLayers layers, CareerNations nations, Port moored, Port? picked, (float X, float Y, float Revs)? voyage = null)
    {
        ArgumentNullException.ThrowIfNull(layers);
        ArgumentNullException.ThrowIfNull(nations);
        var (fills, strokes) = Nations(nations);
        foreach (var (window, art, margin) in new[] { (Mainland, MainlandArt, MainlandMargin), (Hawaii, HawaiiArt, HawaiiMargin) })
        {
            layers.Backdrop.Add(new BoardPicture(new BoardArt(BoardArtLibrary.Loose, art), window.X - margin, window.Y - margin,
                Width: window.Width + (2f * margin), Height: window.Height + (2f * margin)));
        }

        layers.Fills.AddRange(fills);
        layers.Strokes.AddRange(strokes);
        foreach (var port in CareerPorts.All)
        {
            var (x, y) = PinAt(port);
            bool here = port == moored;
            foreach (var (bx, by, bw) in CityBlocks)
            {
                float height = CityFoot - by;
                layers.Fills.Add(here
                    ? new BoardFill(x + bx, y + by, bw, height, 30, 70, 170)
                    : new BoardFill(x + bx, y + by, bw, height, 160, 20, 20));
                layers.Fills.Add(new BoardFill(x + bx, y + by, bw, height, 40, 24, 16, Border: true));
            }

            layers.Fills.Add(new BoardFill(x - 7f, y + CityFoot, 14f, 1f, 40, 24, 16));
            if (port == picked)
            {
                layers.Fills.Add(new BoardFill(x - (PickRing / 2f), y - (PickRing / 2f), PickRing, PickRing, 0, 0, 0, Border: true));
            }
        }

        var (zx, zy) = PinAt(moored);
        var (px, py, revs) = voyage ?? (zx, zy - MooredLift, 0.25f);
        layers.Pictures.Add(new BoardPicture(new BoardArt(BoardArtLibrary.Rimage, ZeppelinIcon), px, py, Centered: true, Revs: revs, Scale: ZeppelinScale));
    }

    /// <summary>The zeppelin's point and heading a share <paramref name="t"/> (0 to 1) of the way from
    /// <paramref name="from"/>'s city to <paramref name="to"/>'s. The run eases in and out, nose on the course.</summary>
    public static (float X, float Y, float Revs) Voyage(Port from, Port to, double t)
    {
        var (x0, y0) = PinAt(from);
        var (x1, y1) = PinAt(to);
        float s = (float)(t * t * (3.0 - (2.0 * t)));
        float revs = (float)(Math.Atan2(x1 - x0, y0 - y1) / (2.0 * Math.PI));
        return (x0 + ((x1 - x0) * s), y0 + ((y1 - y0) * s), revs);
    }

    /// <summary>A tag tied to <paramref name="port"/>'s pin, kept on the mainland sheet.</summary>
    public static void Tooltip(BoardLayers layers, Port port, IReadOnlyList<string> lines, float size)
    {
        var (x, y) = PinAt(port);
        OriginalTooltip.Compose(layers, x, y, lines, size, (Mainland.X, Mainland.Y, Mainland.Width, Mainland.Height));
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
