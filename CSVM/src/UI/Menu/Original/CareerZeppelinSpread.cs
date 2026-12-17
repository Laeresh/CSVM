using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using CSVM.Utils;
using static CSVM.UI.Menu.Original.CareerLogbookChrome;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The logbook's Zeppelin tab, the port's zeppelin page as a spread. The modules stand down the left page as a table
/// with the wrecked cells' two repairs under them. The zeppelin's lines and the captured zeppelins' SELL and RANSOM
/// follow. The right page shows the picked module on the cutaway with its tag, its refusals and its
/// controls. Every row's words, refusal and action are <see cref="CareerZeppelinContent"/>'s and
/// <see cref="CareerPrizesContent.ZeppelinLines"/>'s.
/// </summary>
internal sealed class CareerZeppelinSpread : CareerLogbookPage
{
    /// <summary>A module's row on the left page ahead of its <see cref="ZeppelinModule"/> index; a press picks it.</summary>
    public const string ModuleRowPrefix = "LZ_MODULE_";

    /// <summary>A wrecked cells' repair row, 0 the yard's and 1 the shop's; a press picks the gas cells.</summary>
    public const string CellsRowPrefix = "LZ_CELLS_";

    /// <summary>A captured zeppelin's SELL or RANSOM row ahead of its index, two a prize.</summary>
    public const string PrizeRowPrefix = "LZ_PRIZE_";

    // The table's rows and the lines under it, the table starting under its column heads.
    private const float RowPitch = 20f;
    private const float LinePitch = 14f;
    private const float ListTop = BodyTop + 18f;

    // The table's columns from the writing's left: the level, the system, the days, and the price at its right edge.
    private const float LevelColumn = 36f;
    private const float SystemX = 46f;
    private const float DaysColumn = 40f;
    private const float PriceColumn = 80f;

    // The cutaway's frame, centred on the right page, its margin above the body's top.
    private const float CutawayWidth = 357f;
    private const float CutawayHeight = 135f;
    private const float CutawayY = BodyTop - 8f;
    private const float AboutTop = CutawayY + CutawayHeight + 6f;

    private ZeppelinModule _pick;
    private string? _pickRow;
    private List<(ZeppelinModule? Module, bool InShop, string Text, string? Why, Func<bool> Act, string[] Tip)> _yard = new();

    /// <summary>The Zeppelin spread of <paramref name="router"/>'s.</summary>
    public CareerZeppelinSpread(OriginalLogbookScreen router, CareerFeature career, CareerLogbookChrome chrome)
        : base(router, career, chrome, OriginalScreen.CareerZeppelin)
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

        var yard = CareerZeppelinContent.Rows(Career, state);
        float x = TextX(right: false) - 4f;
        for (int i = 0; i < yard.Count; i++)
        {
            rows.Add(new OriginalRow(RowKey(yard[i].Module, yard[i].InShop), yard[i].Text, OriginalRowKind.ListRow, x, ListTop + (i * RowPitch) - 2f,
                TextWidth + 8f, RowPitch - 2f, true, 0, null));
        }

        // ponytail: the prizes past the page's foot are left off; a second captured zeppelin at once needs a scroll.
        var prizes = CareerPrizesContent.ZeppelinLines(Career, state);
        float top = PrizeTop(state, yard.Count) + RowPitch;
        for (int i = 0; i < prizes.Count && top + ((i + 1) * RowPitch) <= PageFoot; i++)
        {
            rows.Add(new OriginalRow(PrizeRowPrefix + i.ToString(CultureInfo.InvariantCulture), prizes[i].Text, OriginalRowKind.ListRow, x,
                top + (i * RowPitch) - 2f, TextWidth + 8f, RowPitch - 2f, prizes[i].Why == null, 0, null));
        }

        var controls = Controls(yard);
        for (int i = 0; i < controls.Count; i++)
        {
            rows.Add(FootPlaque(controls[i].Key, controls[i].Label, i, controls.Count, controls[i].Why == null));
        }
    }

    /// <summary>A module or a repair row picks; a prize row settles; a control goes to the port page, whose zeppelin rows
    /// keep their keys.</summary>
    public override void Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (OriginalWidgets.Indexed(row.Key, ModuleRowPrefix) is { } module)
        {
            (_pick, _pickRow) = ((ZeppelinModule)module, row.Key);
            return;
        }

        if (OriginalWidgets.Indexed(row.Key, CellsRowPrefix) is not null)
        {
            (_pick, _pickRow) = (ZeppelinModule.GasCells, row.Key);
            return;
        }

        if (OriginalWidgets.Indexed(row.Key, PrizeRowPrefix) is { } prize && Career.Current is { } state)
        {
            var prizes = CareerPrizesContent.ZeppelinLines(Career, state);
            if (prize < prizes.Count)
            {
                _ = prizes[prize].Act();
            }

            return;
        }

        Router.Port.Activate(row);
    }

    /// <summary>The row last pressed to pick, a repair's while the cells stay wrecked, else the picked module's.</summary>
    public override string? PickKey() =>
        _pickRow != null && (OriginalWidgets.Indexed(_pickRow, CellsRowPrefix) == null || Career.Current?.Zeppelin.GasCellsWrecked == true)
            ? _pickRow : RowKey(_pick, inShop: false);

    /// <summary>UPGRADE, then the wrecked cells' repairs at the yard and in the shop.</summary>
    public override IEnumerable<string> PickActions() =>
        new[] { CareerPortPage.ModuleRowPrefix + ((int)_pick).ToString(CultureInfo.InvariantCulture), CareerPortPage.CellsYardKey, CareerPortPage.CellsQueueKey };

    /// <summary>The table's heads and the lines under it on the left; the pick on the cutaway, its tag and its refusals on the right.</summary>
    public override void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(layers);
        if (Career.Current is not { } state)
        {
            return;
        }

        _yard = CareerZeppelinContent.Rows(Career, state);
        float left = TextX(right: false), right = TextX(right: true);
        ComposeHeading(layers, Lines.Text("career_zeppelin.the_zeppelin"), right: false);
        Cells(layers, string.Join('\t', Lines.Text("career_zeppelin.level"), Lines.Text("career_zeppelin.system"), Lines.Text("career_zeppelin.days"), Lines.Text("career.price")), left, BodyTop, Faded, bold: true);
        var lines = CareerZeppelinContent.Lines(state);
        float top = ListTop + (_yard.Count * RowPitch) + 8f;
        for (int i = 0; i < lines.Count; i++)
        {
            Write(layers, lines[i], left, top + (i * LinePitch), TextWidth, DetailSize, bold: false, i == 0 && state.Zeppelin.GasCellsWrecked ? Alarm : null);
        }

        if (state.Spoils.ZeppelinPrizes.Count > 0)
        {
            Write(layers, Lines.Text("career_zeppelin.captured_zeppelins"), left, PrizeTop(state, _yard.Count), TextWidth, DetailSize, bold: true);
        }

        var picked = _yard.First(r => r.Module == _pick);
        ComposeHeading(layers, picked.Tip[0], right: true);
        float x = RightPageX + ((PageWidth - CutawayWidth) / 2f);
        layers.Pictures.Add(Picture("zeppelin_cutaway", x, CutawayY, CutawayWidth, CutawayHeight));
        layers.Pictures.Add(Picture("zeppelin_highlight", x, CutawayY, CutawayWidth, CutawayHeight, (int)_pick));
        Block(layers, picked.Tip.Skip(1), right, AboutTop, TextWidth, LinePitch);

        // Each control's refusal as the content words it, named by its control, above the plaques.
        var refused = Controls(_yard).Where(c => c.Why != null).ToList();
        float foot = PageFoot - FootPlaqueHeight - 8f - (refused.Count * LinePitch);
        for (int i = 0; i < refused.Count; i++)
        {
            Write(layers, refused[i].Label + ": " + refused[i].Why, right, foot + (i * LinePitch), TextWidth, DetailSize, bold: false, Alarm);
        }
    }

    /// <summary>A table row draws its cells over a list row's wash and focus, faded while refused; a control is a plaque.</summary>
    public override void ComposeRow(OriginalRow row, bool focused, int index, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(layers);
        if (row.Kind != OriginalRowKind.ListRow)
        {
            Chrome.ComposePlaque(row, focused, layers);
            return;
        }

        bool picked = OriginalWidgets.Indexed(row.Key, ModuleRowPrefix) == (int)_pick;
        Chrome.ComposeListRow(row with { Label = string.Empty }, focused, picked, layers);
        int at = _yard.FindIndex(r => RowKey(r.Module, r.InShop) == row.Key);
        bool live = row.Enabled && (at < 0 || _yard[at].Why == null);
        Cells(layers, row.Label, row.X + 4f, row.Y + 2f, live ? Ink : Faded, bold: false);
    }

    private static string RowKey(ZeppelinModule? module, bool inShop) =>
        module is { } m ? ModuleRowPrefix + ((int)m).ToString(CultureInfo.InvariantCulture) : CellsRowPrefix + (inShop ? "1" : "0");

    // The captured zeppelins' heading, under the zeppelin's lines.
    private static float PrizeTop(CareerState state, int rows) =>
        ListTop + (rows * RowPitch) + 8f + (CareerZeppelinContent.Lines(state).Count * LinePitch) + 6f;

    // A table row's tab-separated cells: the level (or a count), the system, the days when it has four, and the price.
    private static void Cells(BoardLayers layers, string text, float x, float y, BoardTint colour, bool bold)
    {
        var cells = text.Split('\t');
        float size = bold ? DetailSize : RowSize;
        layers.Lines.Add(new BoardLine(cells[0], x, y, LevelColumn, size, BoardInk.Row, Justify: BoardJustify.Right, Bold: bold, Colour: colour));
        Write(layers, cells[1], x + SystemX, y, TextWidth - SystemX - DaysColumn - PriceColumn - 8f, size, bold, colour);
        if (cells.Length > 3)
        {
            layers.Lines.Add(new BoardLine(cells[2], x + TextWidth - PriceColumn - DaysColumn - 4f, y, DaysColumn, size, BoardInk.Row,
                Justify: BoardJustify.Right, Bold: bold, Colour: colour));
        }

        layers.Lines.Add(new BoardLine(cells[^1], x + TextWidth - PriceColumn, y, PriceColumn, size, BoardInk.Row, Justify: BoardJustify.Right, Bold: bold, Colour: colour));
    }

    // The pick's controls with the port page's keys: its upgrade, and for the wrecked cells the yard's and the shop's repairs.
    private List<(string Key, string Label, string? Why)> Controls(List<(ZeppelinModule? Module, bool InShop, string Text, string? Why, Func<bool> Act, string[] Tip)> yard)
    {
        var controls = new List<(string Key, string Label, string? Why)>
        {
            (CareerPortPage.ModuleRowPrefix + ((int)_pick).ToString(CultureInfo.InvariantCulture), Lines.Text("career_zeppelin.upgrade"), yard.First(r => r.Module == _pick).Why),
        };
        if (_pick == ZeppelinModule.GasCells)
        {
            controls.AddRange(yard.Where(r => r.Module == null).Select(r => r.InShop
                ? (CareerPortPage.CellsQueueKey, Lines.Text("career_zeppelin.repair_in_shop_caps"), r.Why)
                : (CareerPortPage.CellsYardKey, Lines.Text("career_zeppelin.repair_at_yard_caps"), r.Why)));
        }

        return controls;
    }
}
