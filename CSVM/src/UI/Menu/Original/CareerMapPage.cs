using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using static CSVM.UI.Menu.Original.CareerChrome;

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
/// One board shape's map: its windows, each with the sheet cut to it and that sheet's paper margin.
/// The first window holds the tags, and a port stands in the first window holding it, else the last.
/// The nations, a city per port and the gang's zeppelin draw through these windows. Each set keeps
/// its own nation rows, built once, so the 4:3 map and the logbook's chart never share them.
/// </summary>
internal sealed class MapSheets
{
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

    private readonly (MapWindow Window, string Art, float Margin)[] _sheets;

    // The rows and outlines of the last nations drawn, which do not change while the game runs.
    private (CareerNations Nations, List<BoardFill> Fills, List<BoardStroke> Strokes)? _drawn;

    /// <summary>The sheets, each a window, its art and its paper margin in authored pixels.</summary>
    public MapSheets(params (MapWindow Window, string Art, float Margin)[] sheets)
    {
        ArgumentNullException.ThrowIfNull(sheets);
        _sheets = sheets.Length > 0 ? sheets : throw new ArgumentException("A map needs a sheet", nameof(sheets));
    }

    /// <summary>The first window, which the tags are kept on.</summary>
    public MapWindow Main => _sheets[0].Window;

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

    /// <summary>The sheets, the nations and a city per port, <paramref name="moored"/>'s blue and
    /// <paramref name="picked"/> ringed. The zeppelin's icon stands at <paramref name="voyage"/>, a point
    /// and a heading in revolutions, else level above the moored city.</summary>
    public void Compose(BoardLayers layers, CareerNations nations, Port moored, Port? picked, (float X, float Y, float Revs)? voyage = null)
    {
        ArgumentNullException.ThrowIfNull(layers);
        ArgumentNullException.ThrowIfNull(nations);
        var (fills, strokes) = Nations(nations);
        foreach (var (window, art, margin) in _sheets)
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
    public (float X, float Y, float Revs) Voyage(Port from, Port to, double t)
    {
        var (x0, y0) = PinAt(from);
        var (x1, y1) = PinAt(to);
        float s = (float)(t * t * (3.0 - (2.0 * t)));
        float revs = (float)(Math.Atan2(x1 - x0, y0 - y1) / (2.0 * Math.PI));
        return (x0 + ((x1 - x0) * s), y0 + ((y1 - y0) * s), revs);
    }

    /// <summary>A tag tied to <paramref name="port"/>'s pin, kept on the first sheet.</summary>
    public void Tooltip(BoardLayers layers, Port port, IReadOnlyList<string> lines, float size)
    {
        var (x, y) = PinAt(port);
        OriginalTooltip.Compose(layers, x, y, lines, size, (Main.X, Main.Y, Main.Width, Main.Height));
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

    // The nations' fill rows and outlines in every window, built once per polygon set.
    private (List<BoardFill> Fills, List<BoardStroke> Strokes) Nations(CareerNations nations)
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
            foreach (var (window, _, _) in _sheets)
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
}

/// <summary>
/// The career's strategic map page, two paper sheets lying on the table. The mainland sheet fills the
/// screen; Hawaii is a small sheet over its open Pacific. The nations lie semi-transparent and
/// outlined over each sheet's Natural Earth ground, with a city per port and the gang's zeppelin. Each window is a plain
/// latitude/longitude rectangle mapped linearly (no projection), the same windows
/// <c>scripts/CropCareerMapGround.ps1</c> cut the sheets to. The menu has no polygon fill, so a
/// nation is filled with one-pixel rows. Each pin is its port's row, and TRAVEL plays the zeppelin's
/// run; the words are those of <see cref="CareerMapContent"/>.
/// </summary>
internal sealed class CareerMapPage : CareerScrapbookPage
{
    /// <summary>A port's pin on the map page, indexed in <see cref="CareerPorts.All"/>'s order.</summary>
    public const string PortRowPrefix = "CM_PORT_";
    public const string TravelKey = "CM_TRAVEL";

    /// <summary>The mainland's sheet, committed under a name the editor does not import. Its deckled
    /// shape is the sibling <c>.mask.png.bin</c>.</summary>
    public const string MainlandArt = "res://data/career_map_mainland.jpg.bin";

    /// <summary>The Hawaii inset's sheet.</summary>
    public const string HawaiiArt = "res://data/career_map_hawaii.jpg.bin";

    /// <summary>The mainland sheet's paper round its map, in authored pixels.</summary>
    public const float MainlandMargin = 10f;

    /// <summary>The Hawaii sheet's paper round its map.</summary>
    public const float HawaiiMargin = 6f;

    /// <summary>The logbook chart's sheet.</summary>
    public const string ChartArt = "res://data/career_map_chart.jpg.bin";

    /// <summary>The chart sheet's paper round its map.</summary>
    public const float ChartMargin = 10f;

    // TRAVEL right-aligned in the Atlantic, its status lines above it, and the focus ring round a pin.
    private const float AtlanticRight = 776f;
    private const float TravelY = 432f;
    private const float AtlanticWidth = 216f;
    private const float PinFocus = 9f;

    // The zeppelin's run on the map after TRAVEL: seconds per day of the trip, within a floor and a
    // ceiling. Provisional, the user to confirm.
    private const double VoyageSecondsPerDay = 0.4;
    private const double VoyageMinSeconds = 1.0;
    private const double VoyageMaxSeconds = 3.0;

    // The trip TRAVEL last made, told by the status lines once its run ends.
    private Trip? _trip;

    // The trip being shown, already made: the zeppelin's run across the map while its days pass.
    // Null once it ends or a press skips it; a held one stands still for a screenshot aid.
    private VoyageFilm? _film;

    /// <summary>The map page of <paramref name="router"/>'s.</summary>
    public CareerMapPage(OriginalCareerScreen router, CareerFeature career, CareerChrome chrome)
        : base(router, career, chrome)
    {
    }

    /// <summary>The mainland's map inside its sheet, which fills the screen below the status tag and
    /// covers the scrapbook under it. A degree of longitude is drawn three quarters as long as one
    /// of latitude, true near 41 N. The windows match <c>CSVM/data/career_map_ground.json</c>.</summary>
    public static MapWindow Mainland { get; } = new(-135, -55, 15, 58, 16f, 34f, 768f, 550f);

    /// <summary>The Hawaii inset over the mainland's lower left corner, which is open Pacific there,
    /// so no mainland nation needs cutting out under it.</summary>
    public static MapWindow Hawaii { get; } = new(-179, -151, 11, 32, 28f, 446f, 144f, 116f);

    /// <summary>The 4:3 page's two sheets.</summary>
    public static MapSheets Sheets { get; } = new((Mainland, MainlandArt, MainlandMargin), (Hawaii, HawaiiArt, HawaiiMargin));

    /// <summary>The logbook chart's one sheet on the 1067-wide table below the rail, with Hawaii in its
    /// true place. The hub's notes lie on the open Pacific west of the coast. A degree of longitude is
    /// drawn three quarters as long as one of latitude, as on the mainland.</summary>
    public static MapWindow Chart { get; } = new(-179, -57, 9, 55, 18f, 65f, 1030f, 518f);

    /// <summary>The logbook chart's sheets, with their own nation rows.</summary>
    public static MapSheets ChartSheets { get; } = new((Chart, ChartArt, ChartMargin));

    /// <inheritdoc/>
    public override OriginalScreen Screen => OriginalScreen.CareerMap;

    /// <summary>The picked port, an index into <see cref="CareerPorts.All"/>, or null.</summary>
    public int? Pick { get; set; }

    /// <summary>The window a port's pin stands in on the 4:3 page.</summary>
    public static MapWindow WindowOf(Port port) => Sheets.WindowOf(port);

    /// <summary>Where a port's pin stands on the 4:3 page, in authored pixels.</summary>
    public static (float X, float Y) PinAt(Port port) => Sheets.PinAt(port);

    /// <inheritdoc/>
    public override void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (Career.Current is not { } state)
        {
            return;
        }

        // Each port's pin is its row, so the pointer hits it and keys walk the pins by place.
        for (int i = 0; i < CareerPorts.All.Count; i++)
        {
            var (x, y, width, height) = Sheets.PinBox(CareerPorts.All[i]);
            rows.Add(new OriginalRow(PortRowPrefix + i.ToString(CultureInfo.InvariantCulture), CareerPorts.All[i].Name,
                OriginalRowKind.ListRow, x, y, width, height, true, 0, null));
        }

        var travel = Chrome.Plaque(TravelKey, "TRAVEL", 0, CareerMapContent.CanTravel(state, Pick));
        rows.Add(travel with { X = AtlanticRight - travel.Width, Y = TravelY });
        rows.Add(Chrome.Corner(PageBackKey, "BACK", right: true));
    }

    /// <inheritdoc/>
    public override void Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (OriginalWidgets.Indexed(row.Key, PortRowPrefix) is { } port && port < CareerPorts.All.Count)
        {
            (Pick, _trip) = (port, null);
            return;
        }

        switch (row.Key)
        {
            case TravelKey when Pick is { } destination && Career.Current is { } travelling:
                // A trip made drops the pick, so the lines show the trip in its place once the
                // zeppelin's run ends. A refusal changes nothing, and the pick's lines already name it.
                var (from, day) = (travelling.Voyage.Moored, travelling.Day);
                if (Career.Travel(CareerPorts.All[destination].Id) is { Refusal: null } trip)
                {
                    (_trip, Pick) = (trip, null);
                    double seconds = Math.Clamp(trip.Days * VoyageSecondsPerDay, VoyageMinSeconds, VoyageMaxSeconds);
                    _film = new VoyageFilm(from, travelling.Voyage.Moored, day, trip.Days, seconds);
                }

                break;
            case PageBackKey:
                Router.OpenBridge();
                break;
        }
    }

    /// <summary>The map's sheets and pins, and the tag on the focused pin, else the picked one. The status
    /// lines stand in the Atlantic above TRAVEL.</summary>
    public override void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(layers);
        if (Career.Current is not { } state)
        {
            return;
        }

        var picked = Pick is { } pick ? CareerPorts.All[pick] : null;
        Sheets.Compose(layers, Career.Nations, _film?.From ?? state.Voyage.Moored, picked,
            _film is { } run ? Sheets.Voyage(run.From, run.To, run.Share) : null);
        int? focused = focus >= 0 && focus < rows.Count && !Host.DialogOpen ? OriginalWidgets.Indexed(rows[focus].Key, PortRowPrefix) : null;
        if (_film == null && (focused is { } at ? CareerPorts.All[at] : picked) is { } port)
        {
            Sheets.Tooltip(layers, port, CareerMapContent.PortTag(state, port), SmallFont);
        }

        var lines = CareerMapContent.StatusLines(state, picked, _trip, _film is { } under ? (under.To, under.Days, under.Share) : null);
        float top = TravelY - 8f - (lines.Count * CaptionPitch);
        for (int i = 0; i < lines.Count; i++)
        {
            layers.Lines.Add(new BoardLine(lines[i], AtlanticRight - AtlanticWidth, top + (i * CaptionPitch), AtlanticWidth, SmallFont,
                BoardInk.Row, Justify: BoardJustify.Right, Bold: i == 0));
        }
    }

    /// <summary>A pin's row draws nothing of its own, the map drawing the pin; the focus rings the pin
    /// rather than marking the hit box.</summary>
    public override void ComposeRow(OriginalRow row, bool focused, int index, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(layers);
        if (row.Kind != OriginalRowKind.ListRow || OriginalWidgets.Indexed(row.Key, PortRowPrefix) is not { } port)
        {
            base.ComposeRow(row, focused, index, layers);
            return;
        }

        if (focused)
        {
            var (x, y) = PinAt(CareerPorts.All[port]);
            layers.Fills.Add(Host.FocusMark(row) with { X = x - PinFocus, Y = y - PinFocus, Width = 2f * PinFocus, Height = 2f * PinFocus });
        }
    }

    /// <summary>Opens the map with no port picked and no trip to tell of.</summary>
    public void Open()
    {
        (Pick, _trip) = (null, null);
        Host.Open(OriginalScreen.CareerMap);
    }

    /// <summary>Ends the zeppelin's run, raising the event the trip or the arrival raised once the zeppelin is
    /// in. False when no run plays.</summary>
    public bool EndVoyage()
    {
        if (_film == null)
        {
            return false;
        }

        _film = null;
        Router.AskEvent();
        return true;
    }

    /// <summary>Moves the run on by a frame's <paramref name="seconds"/>. Whether the map repaints: while the
    /// run plays, and on the frame it ends.</summary>
    public bool Advance(double seconds)
    {
        if (_film is not { Held: false } film || Host.Screen != OriginalScreen.CareerMap)
        {
            return false;
        }

        film.Elapsed += seconds;
        if (film.Elapsed >= film.Seconds)
        {
            EndVoyage();
        }

        return true;
    }

    /// <summary>The day the status tag shows: the one the run has reached, else the career's.</summary>
    public int StatusDay(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return _film is { } run ? run.Day + (int)(run.Days * run.Share) : state.Day;
    }

    /// <summary>Holds the run halfway across the map, for the voyage aid's screenshot.</summary>
    public void HoldHalfway() => _film = _film is { } run ? run with { Held = true, Elapsed = run.Seconds / 2 } : null;

    // A made trip as the map plays it: the ports, its first day and length, and the run's seconds.
    private sealed record VoyageFilm(Port From, Port To, int Day, int Days, double Seconds)
    {
        public double Elapsed { get; set; }

        public bool Held { get; init; }

        public double Share => Math.Clamp(Elapsed / Seconds, 0.0, 1.0);
    }
}
