using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Display;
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
/// A map on paper: its windows, each with the sheet cut to it and that sheet's paper margin. A port
/// stands in the first window holding it, else the last. The nations with their names, the regions' names, a city per
/// port and the gang's zeppelin draw through these windows. The nation rows are built once per polygon set. The logbook's
/// chart (<see cref="CareerChartPage.Sheets"/>) is one sheet.
/// </summary>
internal sealed class MapSheets
{
    // A port's hit box round its pin, split at the middle where two pins stand closer.
    private const float PinReach = 7f;

    private const float FillOpacity = 0.35f;
    private const float PickRing = 16f;

    // A port city's foot below its pin (CityBlocks).
    private const float CityFoot = 3f;

    // A glyph's mean width as a share of its type's size, which sizes a nation's name to its run. A region's name stands
    // RegionGap under its lowest city.
    private const float NameGlyph = 0.6f;
    private const float NameLeast = 8f;
    private const float NameMost = 12f;
    private const float RegionGap = 2f;

    // The pause sheet's own zeppelin icon (escape.zrd's MYZEP), 49 by 165 px nose up, shrunk to the
    // map's scale. Moored it lies level just above its port's city.
    private const string ZeppelinIcon = "NW-m1wv_icon";
    private const float ZeppelinScale = 0.3f;
    private const float MooredLift = 14f;

    // The picked port's pulse: the prototype's ring of radius 10 grown from half to 2.4 times, at 1/1.2, fading from 0.9.
    private const float PulseFrom = 4.2f;
    private const float PulseTo = 20f;
    private const float PulseOpacity = 0.9f;
    private const int PulseSegments = 24;

    // The route's ends kept clear: of the zeppelin's middle, and of the picked city inside its ring.
    private const float RouteFrom = 14f;
    private const float RouteTo = 10f;

    // A port's city: three blocks on a base line, each (left, top, width) off the pin, their foot at
    // the pin's y plus CityFoot.
    private static readonly (float X, float Y, float W)[] CityBlocks = { (-6f, -1f, 3.5f), (-2f, -6f, 4f), (2.5f, -3f, 3.5f) };

    // A muted fill per nation, cycled in the file's (name) order.
    private static readonly BoardTint[] Tints =
    {
        new(196, 72, 56), new(70, 120, 190), new(214, 170, 60), new(110, 160, 80),
        new(150, 90, 170), new(60, 160, 160), new(200, 120, 150),
    };

    private readonly (MapWindow Window, string Art, float Margin)[] _sheets;

    // The rows, outlines and names of the last nations drawn, which do not change while the game runs.
    private (CareerNations Nations, List<BoardFill> Fills, List<BoardStroke> Strokes, List<BoardLine> Names)? _drawn;

    /// <summary>The sheets, each a window, its art and its paper margin in authored pixels.</summary>
    public MapSheets(params (MapWindow Window, string Art, float Margin)[] sheets)
    {
        ArgumentNullException.ThrowIfNull(sheets);
        _sheets = sheets.Length > 0 ? sheets : throw new ArgumentException("A map needs a sheet", nameof(sheets));
    }

    /// <summary>The turn, in revolutions clockwise from north, of the zeppelin's icon flying from <paramref name="from"/> to
    /// <paramref name="to"/> on the chart, whose y runs down.</summary>
    public static float Course((float X, float Y) from, (float X, float Y) to) => MathF.Atan2(to.X - from.X, from.Y - to.Y) / MathF.Tau;

    /// <summary>The window a port's pin stands in.</summary>
    public MapWindow WindowOf(Port port)
    {
        ArgumentNullException.ThrowIfNull(port);
        return _sheets.Select(s => s.Window).FirstOrDefault(w => w.Holds(port.Lat, port.Lon), _sheets[^1].Window);
    }

    /// <summary>Where a port's pin stands, in authored pixels.</summary>
    public (float X, float Y) PinAt(Port port)
    {
        var window = WindowOf(port);
        return (window.ToX(port.Lon), window.ToY(port.Lat));
    }

    /// <summary>A port's hit box: a square round its pin, cut at the midpoint toward any pin inside
    /// it. Neah Bay and La Push each keep a half.</summary>
    public (float X, float Y, float Width, float Height) PinBox(Port port)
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

    /// <summary>The sheets, the nations and the names, with a city per port over them. <paramref name="moored"/>'s is blue and
    /// <paramref name="picked"/> ringed, the zeppelin's icon level above the moored city, <paramref name="bob"/> lower.
    /// A <paramref name="pulse"/> phase, 0 to 1, spreads a fading ring from the picked city. Given a <paramref name="march"/>,
    /// a dashed pencil route runs from the zeppelin to the picked city, its dashes that far along it. A <paramref name="sailing"/>
    /// zeppelin stands there instead, on a voyage, its route running on to the picked city. The icon turns
    /// <paramref name="course"/> revolutions clockwise from north, facing east while moored.</summary>
    public void Compose(BoardLayers layers, CareerNations nations, Port moored, Port? picked, float bob = 0f, float? pulse = null, float? march = null,
        (float X, float Y)? sailing = null, float course = 0.25f)
    {
        ArgumentNullException.ThrowIfNull(layers);
        ArgumentNullException.ThrowIfNull(nations);
        var (fills, strokes, names) = Nations(nations);
        foreach (var (window, art, margin) in _sheets)
        {
            layers.Backdrop.Add(new BoardPicture(new BoardArt(BoardArtLibrary.Loose, art), window.X - margin, window.Y - margin,
                Width: window.Width + (2f * margin), Height: window.Height + (2f * margin)));
        }

        layers.Fills.AddRange(fills);
        layers.Strokes.AddRange(strokes);
        layers.Lines.AddRange(names);

        // The cities are a page laid over the map, so no nation's outline crosses one.
        var cities = new BoardLayers { AuthoredWidth = layers.AuthoredWidth };
        foreach (var port in CareerPorts.All)
        {
            var (x, y) = PinAt(port);
            bool here = port == moored;
            foreach (var (bx, by, bw) in CityBlocks)
            {
                float height = CityFoot - by;
                cities.Fills.Add(here
                    ? new BoardFill(x + bx, y + by, bw, height, 30, 70, 170)
                    : new BoardFill(x + bx, y + by, bw, height, 160, 20, 20));
                cities.Fills.Add(new BoardFill(x + bx, y + by, bw, height, 40, 24, 16, Border: true));
            }

            cities.Fills.Add(new BoardFill(x - 7f, y + CityFoot, 14f, 1f, 40, 24, 16));
            if (port == picked)
            {
                cities.Fills.Add(new BoardFill(x - (PickRing / 2f), y - (PickRing / 2f), PickRing, PickRing, 0, 0, 0, Border: true));
                if (pulse is { } phase)
                {
                    Pulse(cities, x, y, phase);
                }
            }
        }

        layers.AddPage(cities, 0f);

        var (zx, zy) = sailing ?? Lifted(moored);
        if (march is { } run && picked != null && (sailing != null || picked != moored))
        {
            CareerSortieBriefing.Dashes(layers, (zx, zy), PinAt(picked), RouteFrom, RouteTo, run);
        }

        layers.Pictures.Add(new BoardPicture(new BoardArt(BoardArtLibrary.Rimage, ZeppelinIcon), zx, zy + bob, Centered: true, Revs: course, Scale: ZeppelinScale));
    }

    /// <summary>Where the zeppelin's icon stands moored at <paramref name="port"/>: level just above its city.</summary>
    public (float X, float Y) Lifted(Port port)
    {
        var (x, y) = PinAt(port);
        return (x, y - MooredLift);
    }

    // The pulse's ring round (x, y) at a phase of its spread: it grows from PulseFrom to PulseTo and fades as it goes.
    private static void Pulse(BoardLayers layers, float x, float y, float phase)
    {
        float p = LogbookMotion.Ease(phase, 0f, 0f, 0.58f, 1f), radius = PulseFrom + ((PulseTo - PulseFrom) * p), opacity = PulseOpacity * (1f - p);
        for (int s = 0; s < PulseSegments; s++)
        {
            double a0 = Math.Tau * s / PulseSegments, a1 = Math.Tau * (s + 1) / PulseSegments;
            layers.Strokes.Add(new BoardStroke(x + (radius * (float)Math.Cos(a0)), y + (radius * (float)Math.Sin(a0)),
                x + (radius * (float)Math.Cos(a1)), y + (radius * (float)Math.Sin(a1)), 165, 44, 32, opacity)
            { Smooth = true });
        }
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

    // A nation's name at the middle of its rows in one window: the widest run on the row through their centre of area.
    // It is sized to that run and kept inside the window.
    private static BoardLine NameOf(string name, List<BoardFill> rows, MapWindow window)
    {
        float middle = rows.Sum(r => r.Width * (r.Y + 0.5f)) / rows.Sum(r => r.Width);
        var run = rows.OrderBy(r => Math.Round(Math.Abs(r.Y + 0.5f - middle))).ThenByDescending(r => r.Width).First();
        float size = Math.Clamp(run.Width / (name.Length * NameGlyph), NameLeast, NameMost);
        return Name(name, run.X + (run.Width / 2f), BoardLine.InkCentredTop(middle, 0f, size), size, bold: false, window);
    }

    // A name centred on x with its top at y, in a box half again its estimated width so the renderer never wraps it.
    private static BoardLine Name(string text, float x, float y, float size, bool bold, MapWindow window)
    {
        float inked = text.Length * NameGlyph * size, wide = 1.5f * inked;
        x = Math.Clamp(x, window.X + (inked / 2f), Math.Max(window.X + (inked / 2f), window.X + window.Width - (inked / 2f)));
        return new BoardLine(text, x - (wide / 2f), y, wide, size, BoardInk.Row, Justify: BoardJustify.Center, Bold: bold, Colour: CareerLogbookChrome.Ink);
    }

    // A name moved a line down or up, then two, off the names already placed. Where every spot is taken it stays put.
    private static BoardLine Placed(BoardLine name, List<(float X, float Y, float Width, float Height)> taken)
    {
        float inked = name.Text.Length * NameGlyph * name.Size, left = name.X + ((name.Width - inked) / 2f);
        foreach (float step in new[] { 0f, 1f, -1f, 2f, -2f })
        {
            (float X, float Y, float Width, float Height) box = (left, name.Y + (step * name.Size), inked, name.Size);
            if (!taken.Any(t => t.X < box.X + box.Width && box.X < t.X + t.Width && t.Y < box.Y + box.Height && box.Y < t.Y + t.Height))
            {
                taken.Add(box);
                return name with { Y = box.Y };
            }
        }

        return name;
    }

    // Each region's name in bold capitals, centred under its ports' cities.
    private IEnumerable<BoardLine> Regions()
    {
        float size = ChromeType.Size(ChromeSize.Caption);
        foreach (var region in CareerPorts.All.GroupBy(p => p.Region))
        {
            var pins = region.Select(PinAt).ToList();
            yield return Name(CareerWords.Words(region.Key).ToUpperInvariant(), pins.Average(p => p.X), pins.Max(p => p.Y) + CityFoot + RegionGap, size, bold: true,
                WindowOf(region.First()));
        }
    }

    // The nations' fill rows, outlines and names in every window, built once per polygon set.
    private (List<BoardFill> Fills, List<BoardStroke> Strokes, List<BoardLine> Names) Nations(CareerNations nations)
    {
        if (_drawn is { } drawn && drawn.Nations == nations)
        {
            return (drawn.Fills, drawn.Strokes, drawn.Names);
        }

        var fills = new List<BoardFill>();
        var strokes = new List<BoardStroke>();
        var shown = new List<(string Name, List<BoardFill> Rows, MapWindow Window)>();
        for (int n = 0; n < nations.Nations.Count; n++)
        {
            var rings = nations.Nations[n].Rings;
            var tint = Tints[n % Tints.Length];
            foreach (var (window, _, _) in _sheets)
            {
                int first = fills.Count;
                Fill(fills, window, rings, tint);
                if (fills.Count > first)
                {
                    shown.Add((nations.Nations[n].Name, fills.GetRange(first, fills.Count - first), window));
                }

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

        // The regions' names are placed first, then the nations' from the largest, each clear of those before it.
        var taken = new List<(float X, float Y, float Width, float Height)>();
        var names = Regions().Concat(shown.OrderByDescending(s => s.Rows.Sum(r => r.Width)).Select(s => NameOf(s.Name, s.Rows, s.Window)))
            .Select(name => Placed(name, taken)).ToList();
        _drawn = (nations, fills, strokes, names);
        return (fills, strokes, names);
    }
}
