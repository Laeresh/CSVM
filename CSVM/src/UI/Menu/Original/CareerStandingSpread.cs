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
/// factions stand down the left page over heat and fame. The rival gangs stand down the right page under RIVALS, each with
/// its strength, grudge and aces. A focused row's tag says what its tier gives. The rows keep
/// <see cref="CareerReputationPage"/>'s standing keys, indexed in that order.
/// </summary>
internal sealed class CareerStandingSpread : CareerLogbookPage
{
    // A faction's block on the left page: its name row, its gauge under it. Closer when many are met, so all stay above heat.
    private const float FactionPitch = 38f;
    private const float GaugeDrop = 19f;
    private const float GaugeHeight = 4f;
    private const float TickReach = 2f;

    // Heat and fame at the left page's foot, room for three lines.
    private const float HeatPitch = 15f;
    private const float HeatTop = PageFoot - (3f * HeatPitch);

    // A rival's block on the right page: the row and gauge, its strength line, then its aces wrapped.
    private const float GangPitch = 110f;
    private const float GangRowHeight = 26f;
    private const float GangLineDrop = 28f;
    private const float AcesDrop = 44f;
    private const float AcesPitch = 12f;

    // The paper under a gauge's fill, the faded ink thinned.
    private const float GaugeBed = 0.2f;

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
        float pitch = Pitch(factions.Count);
        for (int n = 0; n < factions.Count; n++)
        {
            int i = factions[n];
            rows.Add(Row(i, Cells(state, gauged[i]).Split('\t')[1], right: false, BodyTop + (n * pitch) - 2f, pitch - 3f));
        }

        float gangPitch = GangPitchOf(gangs.Count);
        for (int n = 0; n < gangs.Count; n++)
        {
            int i = gangs[n];
            rows.Add(Row(i, Gang(state, RivalOf(state, gauged[i])!, Career.AirframeLabel)[0], right: true, BodyTop + (n * gangPitch) - 2f, GangRowHeight));
        }
    }

    /// <summary>Each faction's gauge and tier, with heat and fame under the left page's. Each rival's strength and aces.
    /// The focused row's tag hangs on the other page.</summary>
    public override void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(layers);
        if (Career.Current is not { } state)
        {
            return;
        }

        var gauged = Gauged(state);
        float left = TextX(right: false), right = TextX(right: true);
        ComposeHeading(layers, "STANDING", right: false);
        ComposeHeading(layers, "RIVALS", right: true);
        if (gauged.Count == 0)
        {
            Write(layers, "No faction has dealt with the gang yet.", left, BodyTop, TextWidth, DetailSize, bold: false, Faded);
        }

        foreach (var row in rows)
        {
            if (OriginalWidgets.Indexed(row.Key, CareerReputationPage.StandingRowPrefix) is not { } at || at >= gauged.Count)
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

                // ponytail: a roster grown past four wrapped lines of aces runs into the next gang; scroll it if careers get there.
                Block(layers, new[] { string.Join("; ", lines.Skip(2).Select(Ace)) }, x, top + AcesDrop, TextWidth, AcesPitch);
            }
        }

        var heat = HeatLines(state);
        for (int i = 0; i < heat.Count; i++)
        {
            Write(layers, heat[i], left, HeatTop + (i * HeatPitch), TextWidth, DetailSize, bold: i == 0, i == 0 ? Ink : Faded);
        }

        // The tag says what the tier gives, which the row does not. It hangs on the other page beside the row, laid as
        // a page of its own so that page's words stay under it.
        if (focus >= 0 && focus < rows.Count && !Chrome.Host.DialogOpen
            && OriginalWidgets.Indexed(rows[focus].Key, CareerReputationPage.StandingRowPrefix) is { } tagged && tagged < gauged.Count)
        {
            bool onLeft = rows[focus].X < RightPageX;
            float y = Math.Clamp(rows[focus].Y, BodyTop, PageFoot - TagHeight);
            var tag = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
            ComposeTag(tag, onLeft ? right : left + TextWidth - TagWidth, y, Tip(state, gauged[tagged]));
            layers.AddPage(tag, 0f);
        }
    }

    /// <summary>A faction draws as a page's list row, never washed: the spread picks nothing.</summary>
    public override void ComposeRow(OriginalRow row, bool focused, int index, BoardLayers layers) =>
        Chrome.ComposeListRow(row, focused, picked: false, layers);

    // The gauged factions' indices: the others for the left page, the rival gangs for the right.
    private static (List<int> Factions, List<int> Gangs) Split(CareerState state, List<string> gauged)
    {
        var all = Enumerable.Range(0, gauged.Count).ToLookup(i => RivalOf(state, gauged[i]) != null);
        return (all[false].ToList(), all[true].ToList());
    }

    private static Rival? RivalOf(CareerState state, string faction) => state.Rivals.All.FirstOrDefault(r => r.Faction == faction);

    private static float Pitch(int count) => Math.Min(FactionPitch, (HeatTop - 8f - BodyTop) / Math.Max(1, count));

    private static float GangPitchOf(int count) => Math.Min(GangPitch, (PageFoot - BodyTop) / Math.Max(1, count));

    private static OriginalRow Row(int index, string label, bool right, float y, float height) =>
        CareerChrome.ListRow(CareerReputationPage.StandingRowPrefix, index, label, TextX(right) - 4f, y) with { Width = TextWidth + 8f, Height = height };

    // An ace's cells as one phrase: rank and name, then airframe and state.
    private static string Ace(string cells) => cells.Split('\t') is var c ? c[0] + " " + c[1] + ", " + c[2] + ", " + c[3] : cells;

    // A gauge across the writing's width from Standing.Min to Max. A faint bed, the fill from 0 to the standing (red
    // below 0). A tick at each tier floor, a darker one at 0.
    private static void Gauge(BoardLayers layers, int standing, IReadOnlyList<int> floors, float x, float y)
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
}
