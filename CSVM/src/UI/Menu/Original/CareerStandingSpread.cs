using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Display;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using static CSVM.UI.Menu.Original.CareerLogbookChrome;
using static CSVM.UI.Menu.Original.CareerReputationContent;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The logbook's Standing tab, the reputation page as a spread. Each faction of <see cref="CareerReputationContent.Gauged"/>
/// is a row: its name, tier word and standing, a gauge ticked at the tier floors, then
/// <see cref="CareerReputationContent.Facts"/>'s lines (F71). The other factions stand down the left page, the rival
/// gangs with their strength, grudge and aces down the right. Each list scrolls past its page's foot. The rows keep
/// its standing keys (<see cref="StandingRowPrefix"/>), indexed in that order. Heat and fame are the chart's stopwatches.
/// </summary>
internal sealed class CareerStandingSpread : CareerLogbookPage
{
    /// <summary>A faction's row, indexed in <see cref="CareerReputationContent.Gauged"/>'s order.</summary>
    public const string StandingRowPrefix = "CN_STANDING_";

    /// <summary>The rival gangs' list key; the factions scroll under <see cref="CareerLogbookChrome.ListKey"/>.</summary>
    public const string RivalListKey = "CN_RIVALS";

    // A faction's block on the left page: its name row, its gauge under it, then its facts a line each. Every block on a
    // page takes the height of its longest, so a scroll by one block lands the next where the focus stood.
    private const float GaugeDrop = 19f;
    private const float GaugeHeight = 4f;
    private const float TickReach = 2f;
    private const float FactsDrop = 30f;

    // A rival's block on the right page: the row and gauge, its strength line, then its facts and its aces a line each.
    private const float GangRowHeight = 26f;
    private const float GangLineDrop = 28f;
    private const float AcesDrop = 44f;
    private const float LinePitch = 12f;
    private const float BlockGap = 6f;

    // The paper under a gauge's fill, the faded ink thinned.
    private const float GaugeBed = 0.2f;

    private readonly Scroll _factions;
    private readonly Scroll _gangs;

    /// <summary>The Standing spread of <paramref name="router"/>'s.</summary>
    public CareerStandingSpread(OriginalLogbookScreen router, CareerFeature career, CareerLogbookChrome chrome)
        : base(router, career, chrome, OriginalScreen.CareerReputation)
    {
        _factions = new(chrome, CareerLogbookChrome.ListKey, right: false, BodyTop, PageFoot);
        _gangs = new(chrome, RivalListKey, right: true, BodyTop, PageFoot);
    }

    /// <inheritdoc/>
    public override void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (Career.Current is not { } state)
        {
            return;
        }

        var gauged = Gauged(state);
        var (factions, gangs) = Split(state, gauged);
        float pitch = FactionPitch(state, gauged, factions);
        foreach (int n in _factions.Shown(factions.Count, pitch))
        {
            int i = factions[n];
            rows.Add(Row(i, Cells(state, gauged[i]).Split('\t')[1], right: false, _factions.Y(n, pitch) - 2f, pitch - 3f));
        }

        pitch = GangPitch(state, gauged, gangs);
        foreach (int n in _gangs.Shown(gangs.Count, pitch))
        {
            int i = gangs[n];
            rows.Add(Row(i, Gang(state, RivalOf(state, gauged[i])!, Career.AirframeLabel)[0], right: true, _gangs.Y(n, pitch) - 2f, GangRowHeight));
        }
    }

    /// <inheritdoc/>
    public override void Lists(List<OriginalList> lists)
    {
        ArgumentNullException.ThrowIfNull(lists);
        if (Career.Current is not { } state)
        {
            return;
        }

        var gauged = Gauged(state);
        var (factions, gangs) = Split(state, gauged);
        lists.Add(_factions.List(factions.Count, FactionPitch(state, gauged, factions)));
        lists.Add(_gangs.List(gangs.Count, GangPitch(state, gauged, gangs)));
    }

    /// <summary>Each faction's gauge, tier and facts; each rival's strength, facts and aces.</summary>
    public override void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(layers);
        if (Career.Current is not { } state)
        {
            return;
        }

        var gauged = Gauged(state);
        var (factions, gangs) = Split(state, gauged);
        ComposeHeading(layers, "STANDING", right: false);
        ComposeHeading(layers, "RIVALS", right: true);
        float factionPitch = FactionPitch(state, gauged, factions), gangPitch = GangPitch(state, gauged, gangs);
        _factions.ComposeCount(layers, factions.Count, factionPitch);
        _gangs.ComposeCount(layers, gangs.Count, gangPitch);
        _factions.ComposeBar(layers, factions.Count, factionPitch);
        _gangs.ComposeBar(layers, gangs.Count, gangPitch);
        float note = ChromeType.Size(ChromeSize.Note), acesDrop = AcesDrop + (MostFacts(state, gauged, gangs) * LinePitch);
        foreach (var row in rows)
        {
            if (OriginalWidgets.Indexed(row.Key, CareerStandingSpread.StandingRowPrefix) is not { } at || at >= gauged.Count)
            {
                continue;
            }

            float x = row.X + 4f, top = row.Y + 2f;
            var cells = Cells(state, gauged[at]).Split('\t');
            int standing = state.Standing.Of(gauged[at]);
            layers.Lines.Add(new BoardLine(cells[2] + " " + cells[0], x, top + 2f, TextWidth, DetailSize, BoardInk.Row,
                Justify: BoardJustify.Right, Colour: standing < 0 ? Alarm : Ink));
            Gauge(layers, standing, state.Tunes.StandingTierFloors, x, top + GaugeDrop);
            var rival = RivalOf(state, gauged[at]);
            var facts = Facts(state, gauged[at]);
            for (int f = 0; f < facts.Length; f++)
            {
                Write(layers, facts[f], x, top + (rival == null ? FactsDrop : AcesDrop) + (f * LinePitch), TextWidth, note, bold: false);
            }

            if (rival != null)
            {
                var lines = Gang(state, rival, Career.AirframeLabel);
                Write(layers, lines[1], x, top + GangLineDrop, TextWidth, DetailSize, bold: false, Faded);
                for (int a = 2; a < lines.Count; a++)
                {
                    Write(layers, Ace(lines[a]), x, top + acesDrop + ((a - 2) * LinePitch), TextWidth, note, bold: false);
                }
            }
        }
    }

    /// <summary>A faction draws as a page's list row, never washed: the spread picks nothing.</summary>
    public override void ComposeRow(OriginalRow row, bool focused, int index, BoardLayers layers) =>
        Chrome.ComposeListRow(row, focused, picked: false, layers);

    // A gauge across the writing's width from Standing.Min to Max. A faint bed, the fill from 0 to the standing (red
    // below 0). A tick at each tier floor, a darker one at 0. The contract board draws its job's sides with it too.
    internal static void Gauge(BoardLayers layers, int standing, IReadOnlyList<int> floors, float x, float y)
    {
        float Across(int v) => x + (TextWidth * (v - Standing.Min) / (Standing.Max - Standing.Min));
        layers.Fills.Add(new BoardFill(x, y, TextWidth, GaugeHeight, Faded.R, Faded.G, Faded.B, GaugeBed));
        float zero = Across(0), at = Across(standing);
        var fill = standing < 0 ? Alarm : Ink;
        layers.Fills.Add(new BoardFill(Math.Min(zero, at), y, Math.Abs(at - zero), GaugeHeight, fill.R, fill.G, fill.B));
        foreach (int floor in floors)
        {
            layers.Strokes.Add(new BoardStroke(Across(floor), y - TickReach, Across(floor), y + GaugeHeight + TickReach, Faded.R, Faded.G, Faded.B));
        }

        layers.Strokes.Add(new BoardStroke(zero, y - TickReach, zero, y + GaugeHeight + TickReach, Ink.R, Ink.G, Ink.B));
    }

    // The rival gang a faction is, if it is one.
    internal static Rival? RivalOf(CareerState state, string faction) => state.Rivals.All.FirstOrDefault(r => r.Faction == faction);

    /// <summary>Scrolls <paramref name="faction"/>'s row into view on its page, so the cursor can be put on it.</summary>
    internal void Reveal(string faction)
    {
        if (Career.Current is not { } state)
        {
            return;
        }

        var gauged = Gauged(state);
        var (factions, gangs) = Split(state, gauged);
        int at = gauged.IndexOf(faction);
        if (factions.IndexOf(at) is var n and >= 0)
        {
            _factions.Reveal(n, factions.Count, FactionPitch(state, gauged, factions));
        }
        else if (gangs.IndexOf(at) is var g and >= 0)
        {
            _gangs.Reveal(g, gangs.Count, GangPitch(state, gauged, gangs));
        }
    }

    // The gauged factions' indices: the others for the left page, the rival gangs for the right.
    private static (List<int> Factions, List<int> Gangs) Split(CareerState state, List<string> gauged)
    {
        var all = Enumerable.Range(0, gauged.Count).ToLookup(i => RivalOf(state, gauged[i]) != null);
        return (all[false].ToList(), all[true].ToList());
    }

    // One faction block's height on the left page, from the most facts there.
    private static float FactionPitch(CareerState state, List<string> gauged, List<int> factions) =>
        FactsDrop + (MostFacts(state, gauged, factions) * LinePitch) + BlockGap;

    // One rival block's height, from the most facts and the longest roster.
    private static float GangPitch(CareerState state, List<string> gauged, List<int> gangs) =>
        AcesDrop + ((MostFacts(state, gauged, gangs) + state.Rivals.All.Select(r => state.Rivals.Aces.Count(a => a.Gang == r.Faction)).DefaultIfEmpty(0).Max()) * LinePitch) + BlockGap;

    // The most fact lines of the factions at `list` in `gauged`.
    private static int MostFacts(CareerState state, List<string> gauged, List<int> list) =>
        list.Select(i => Facts(state, gauged[i]).Length).DefaultIfEmpty(0).Max();

    private static OriginalRow Row(int index, string label, bool right, float y, float height) =>
        CareerLogbookChrome.ListRow(CareerStandingSpread.StandingRowPrefix, index, label, TextX(right) - 4f, y) with { Width = TextWidth + 8f, Height = height };

    // An ace's cells as one phrase: rank and name, then airframe and state.
    private static string Ace(string cells) => cells.Split('\t') is var c ? c[0] + " " + c[1] + ", " + c[2] + ", " + c[3] : cells;
}
