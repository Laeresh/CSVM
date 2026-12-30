using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Display;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using CSVM.Utils;

namespace CSVM.UI.Menu.Original;

/// <summary>A latitude/longitude window drawn linearly into an authored rectangle.</summary>
internal readonly record struct MapWindow(double West, double East, double South, double North, float X, float Y, float Width, float Height)
{
    public bool Holds(double lat, double lon) => lon >= West && lon <= East && lat >= South && lat <= North;

    public float ToX(double lon) => X + (float)((lon - West) / (East - West) * Width);

    public float ToY(double lat) => Y + (float)((North - lat) / (North - South) * Height);
}

/// <summary>
/// A map on paper: its windows, each with the sheet cut to it and that sheet's paper margin. A port
/// stands in the first window holding it, else the last. The sheet's art carries the nations and their names
/// (<c>scripts/PaintCareerChart.py</c>). The ports' names, their cities and the zeppelin draw through these windows.
/// The logbook's chart (<see cref="CareerChartPage.Sheets"/>) is one sheet.
/// </summary>
internal sealed class MapSheets
{
    // A port's hit box round its pin, split at the middle where two pins stand closer.
    private const float PinReach = 7f;

    private const float PickRing = 16f;

    // A port city's foot below its pin (CityBlocks).
    private const float CityFoot = 3f;

    // A glyph's mean width as a share of its type's size, which estimates a name's width. A name under a pin stands
    // LabelDrop under its city; one west of a pin ends LabelGap short of it. One east starts LabelGapEast past it.
    private const float NameGlyph = 0.6f;
    private const float LabelDrop = 2f;
    private const float LabelGap = 28f;
    private const float LabelGapEast = 11f;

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

    // Clustered ports' pins nudged apart on the chart, in authored pixels; travel keeps their lat/lon. The painted sheet
    // keeps its nation names clear of them, so scripts/PaintCareerChart.py's SPREAD holds the same values (#611 moves both
    // into data).
    private static readonly Dictionary<string, (float X, float Y)> Spread = new()
    {
        ["la-push"] = (2f, 8f),
        ["astoria"] = (0f, 12f),
        ["catalina"] = (8f, 24f),
        ["barstow"] = (14f, -6f),
    };

    private readonly (MapWindow Window, string Art, float Margin)[] _sheets;

    /// <summary>The sheets, each a window, its art and its paper margin in authored pixels.</summary>
    public MapSheets(params (MapWindow Window, string Art, float Margin)[] sheets)
    {
        ArgumentNullException.ThrowIfNull(sheets);
        _sheets = sheets.Length > 0 ? sheets : throw new ArgumentException("A map needs a sheet", nameof(sheets));
    }

    // Where a port's name stands: under its pin's city, west or east of its pin, or centred between its pins.
    private enum LabelPlace
    {
        Below,
        West,
        East,
        Between,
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
        var (dx, dy) = Spread.TryGetValue(port.Id, out var nudge) ? nudge : (0f, 0f);
        return (window.ToX(port.Lon) + dx, window.ToY(port.Lat) + dy);
    }

    /// <summary>A port's hit box: a square round its pin, cut at the midpoint toward any pin inside
    /// it. Two close pins each keep a half.</summary>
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

    /// <summary>The sheets and the ports' names, with a city per port over them. <paramref name="moored"/>'s is blue and
    /// <paramref name="picked"/> ringed, the zeppelin's icon level above the moored city. On a <paramref name="motion"/> it bobs
    /// there, a dashed pencil route marches from it to the picked city, and a fading ring spreads from that city. These lie on
    /// panels that follow the clock, so the map under them is composed once. A <paramref name="sailing"/> zeppelin stands there
    /// instead, on a voyage, its route running on to the picked city, which spreads no ring. The icon turns
    /// <paramref name="course"/> revolutions clockwise from north, facing east while moored.</summary>
    public void Compose(BoardLayers layers, Port moored, Port? picked, LogbookMotion? motion = null,
        (float X, float Y)? sailing = null, float course = 0.25f)
    {
        ArgumentNullException.ThrowIfNull(layers);
        foreach (var (window, art, margin) in _sheets)
        {
            layers.Backdrop.Add(new BoardPicture(new BoardArt(BoardArtLibrary.Loose, art), window.X - margin, window.Y - margin,
                Width: window.Width + (2f * margin), Height: window.Height + (2f * margin)));
        }

        // Up from the map: the zeppelin and its route, the names, the cities, the pulse.
        var (zx, zy) = sailing ?? Lifted(moored);
        void Zeppelin(BoardLayers on)
        {
            if (motion != null && picked != null && (sailing != null || picked != moored))
            {
                CareerSortieBriefing.Dashes(on, (zx, zy), PinAt(picked), RouteFrom, RouteTo, motion.March);
            }

            float bob = sailing == null && motion != null ? motion.Bob : 0f;
            on.Pictures.Add(new BoardPicture(new BoardArt(BoardArtLibrary.Rimage, ZeppelinIcon), zx, zy + bob, Centered: true, Revs: course, Scale: ZeppelinScale));
        }

        if (motion == null)
        {
            Zeppelin(layers);
        }
        else
        {
            layers.AddMoving(Zeppelin);
        }

        var names = new BoardLayers { AuthoredWidth = layers.AuthoredWidth };
        names.Lines.AddRange(PortNames());
        layers.AddPage(names, 0f);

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
            }
        }

        layers.AddPage(cities, 0f);
        if (motion != null && picked != null && sailing == null)
        {
            var (px, py) = PinAt(picked);
            layers.AddMoving(now =>
            {
                if (motion.Pulse is { } phase)
                {
                    Pulse(now, px, py, phase);
                }
            });
        }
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

    // A name centred on x with its top at y, in a box half again its estimated width so the renderer never wraps it. It is
    // set in the chart's serif, the face the painted sheet's names are in.
    private static BoardLine Name(string text, float x, float y, float size, MapWindow window)
    {
        float inked = text.Length * NameGlyph * size, wide = 1.5f * inked;
        x = Math.Clamp(x, window.X + (inked / 2f), Math.Max(window.X + (inked / 2f), window.X + window.Width - (inked / 2f)));
        return new BoardLine(text, x - (wide / 2f), y, wide, size, BoardInk.Row, Justify: BoardJustify.Center, Bold: true,
            Face: LanguiFace.Chart(bold: true), Colour: CareerLogbookChrome.Ink);
    }

    // The ports named on the chart, each placed on its pins; PaintCareerChart.py's LABELS holds the same table.
    private static (string Text, string[] Ids, LabelPlace Place)[] PortLabels() => new[]
    {
        ("KAPUAI", new[] { "kapuai" }, LabelPlace.Below),
        ("NEAH BAY", new[] { "neah-bay" }, LabelPlace.West),
        ("LOS ANGELES", new[] { "hollywood", "catalina" }, LabelPlace.Between),
        ("SKY HAVEN", new[] { "sky-haven" }, LabelPlace.East),
        ("MANHATTAN", new[] { "manhattan" }, LabelPlace.Below),
    };

    // The ports' names in bold capitals, each placed on its pins as PortLabels says.
    private IEnumerable<BoardLine> PortNames()
    {
        float size = ChromeType.Size(ChromeSize.Caption);
        foreach (var (text, ids, place) in PortLabels())
        {
            var ports = ids.Select(id => CareerPorts.All.First(p => p.Id == id)).ToList();
            var pins = ports.Select(PinAt).ToList();
            float x = pins.Average(p => p.X), y = pins.Average(p => p.Y), inked = text.Length * NameGlyph * size;
            var window = WindowOf(ports[0]);
            yield return place switch
            {
                LabelPlace.West => Name(text, x - LabelGap - (inked / 2f), BoardLine.InkCentredTop(y, 0f, size), size, window),
                LabelPlace.East => Name(text, x, BoardLine.InkCentredTop(y, 0f, size), size, window) with { X = x + LabelGapEast, Justify = BoardJustify.Left },
                LabelPlace.Between => Name(text, x, BoardLine.InkCentredTop(y, 0f, size), size, window),
                _ => Name(text, x, pins.Max(p => p.Y) + CityFoot + LabelDrop, size, window),
            };
        }
    }
}
