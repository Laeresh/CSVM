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
/// is a row: its name, its tier word and standing, and a gauge from -100 to 100 ticked at the tier floors. The other
/// factions stand down the left page, the rival gangs with their strength, grudge and aces down the right. Each page's
/// list scrolls past its foot, and a focused row's tag says what its tier gives. The rows keep
/// its standing keys (<see cref="StandingRowPrefix"/>), indexed in that order. Heat and fame are the chart's stopwatches.
/// </summary>
internal sealed class CareerStandingSpread : CareerLogbookPage
{
    /// <summary>A faction's row, indexed in <see cref="CareerReputationContent.Gauged"/>'s order.</summary>
    public const string StandingRowPrefix = "CN_STANDING_";

    /// <summary>The rival gangs' list key; the factions scroll under <see cref="CareerLogbookChrome.ListKey"/>.</summary>
    public const string RivalListKey = "CN_RIVALS";

    // A faction's block on the left page: its name row, its gauge under it.
    private const float FactionPitch = 38f;
    private const float GaugeDrop = 19f;
    private const float GaugeHeight = 4f;
    private const float TickReach = 2f;

    // A rival's block on the right page: the row and gauge, its strength line, then an ace a line. Every block takes the
    // longest roster's height, so a scroll by one block lands the next where the focus stood.
    private const float GangRowHeight = 26f;
    private const float GangLineDrop = 28f;
    private const float AcesDrop = 44f;
    private const float AcesPitch = 12f;
    private const float GangGap = 6f;

    // The paper under a gauge's fill, the faded ink thinned.
    private const float GaugeBed = 0.2f;

    private readonly Scroll _factions = new(CareerLogbookChrome.ListKey, right: false, BodyTop, PageFoot);
    private readonly Scroll _gangs = new(CareerStandingSpread.RivalListKey, right: true, BodyTop, PageFoot);

    /// <summary>The Standing spread of <paramref name="router"/>'s.</summary>
    public CareerStandingSpread(OriginalLogbookScreen router, CareerFeature career, CareerLogbookChrome chrome)
        : base(router, career, chrome, OriginalScreen.CareerReputation)
    {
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
        foreach (int n in _factions.Shown(factions.Count, FactionPitch))
        {
            int i = factions[n];
            rows.Add(Row(i, Cells(state, gauged[i]).Split('\t')[1], right: false, _factions.Y(n, FactionPitch) - 2f, FactionPitch - 3f));
        }

        float pitch = GangPitch(state);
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

        var (factions, gangs) = Split(state, Gauged(state));
        lists.Add(_factions.List(factions.Count, FactionPitch));
        lists.Add(_gangs.List(gangs.Count, GangPitch(state)));
    }

    /// <summary>Each faction's gauge and tier; each rival's strength and aces. The focused row's tag hangs on the other page.</summary>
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
        float left = TextX(right: false), right = TextX(right: true);
        ComposeHeading(layers, "STANDING", right: false);
        ComposeHeading(layers, "RIVALS", right: true);
        _factions.ComposeCount(layers, factions.Count, FactionPitch);
        _gangs.ComposeCount(layers, gangs.Count, GangPitch(state));
        _factions.ComposeBar(layers, factions.Count, FactionPitch);
        _gangs.ComposeBar(layers, gangs.Count, GangPitch(state));
        if (gauged.Count == 0)
        {
            Write(layers, "No faction has dealt with the gang yet.", left, BodyTop, TextWidth, DetailSize, bold: false, Faded);
        }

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
            if (RivalOf(state, gauged[at]) is { } rival)
            {
                var lines = Gang(state, rival, Career.AirframeLabel);
                Write(layers, lines[1], x, top + GangLineDrop, TextWidth, DetailSize, bold: false, Faded);
                for (int a = 2; a < lines.Count; a++)
                {
                    Write(layers, Ace(lines[a]), x, top + AcesDrop + ((a - 2) * AcesPitch), TextWidth, ChromeType.Size(ChromeSize.Note), bold: false);
                }
            }
        }

        // The tag says what the tier gives, which the row does not. It hangs on the other page beside the row, laid as
        // a page of its own so that page's words stay under it.
        if (focus >= 0 && focus < rows.Count && !Chrome.Host.DialogOpen
            && OriginalWidgets.Indexed(rows[focus].Key, CareerStandingSpread.StandingRowPrefix) is { } tagged && tagged < gauged.Count)
        {
            bool onLeft = rows[focus].X < RightPageX;
            var tip = Tip(state, gauged[tagged]);
            float height = TagHeightFor(tip), y = Math.Clamp(rows[focus].Y, BodyTop, PageFoot - height);
            var tag = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
            var row = rows[focus];
            ComposeTag(tag, onLeft ? right : left + TextWidth - TagWidth, y, tip, (onLeft ? row.X + row.Width : row.X, row.Y + row.Height - TagPinInset), height);
            layers.AddPage(tag, 0f);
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
            _factions.Reveal(n, factions.Count, FactionPitch);
        }
        else if (gangs.IndexOf(at) is var g and >= 0)
        {
            _gangs.Reveal(g, gangs.Count, GangPitch(state));
        }
    }

    // The gauged factions' indices: the others for the left page, the rival gangs for the right.
    private static (List<int> Factions, List<int> Gangs) Split(CareerState state, List<string> gauged)
    {
        var all = Enumerable.Range(0, gauged.Count).ToLookup(i => RivalOf(state, gauged[i]) != null);
        return (all[false].ToList(), all[true].ToList());
    }

    // One rival block's height, from the longest roster.
    private static float GangPitch(CareerState state) =>
        AcesDrop + (state.Rivals.All.Select(r => state.Rivals.Aces.Count(a => a.Gang == r.Faction)).DefaultIfEmpty(0).Max() * AcesPitch) + GangGap;

    private static OriginalRow Row(int index, string label, bool right, float y, float height) =>
        CareerLogbookChrome.ListRow(CareerStandingSpread.StandingRowPrefix, index, label, TextX(right) - 4f, y) with { Width = TextWidth + 8f, Height = height };

    // An ace's cells as one phrase: rank and name, then airframe and state.
    private static string Ace(string cells) => cells.Split('\t') is var c ? c[0] + " " + c[1] + ", " + c[2] + ", " + c[3] : cells;
}
