using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Mech3;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using CSVM.UI.Hangar;
using CSVM.Utils;
using static CSVM.UI.Menu.Original.CareerLogbookChrome;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The logbook's Zeppelin tab, the port's zeppelin page as a spread. The ship's name box stands beside the left page's
/// heading, over the modules as a table and the wrecked cells' two repairs. The hull's class, the zeppelin's lines and the
/// captured zeppelins' SELL and RANSOM follow. The right page shows the picked module on the cutaway with its tag, its refusals and its
/// controls. With the hull picked it lists the shipyard's classes, with the livery picked the liveries. Every row's words, refusal and action are <see cref="CareerZeppelinContent"/>'s and
/// <see cref="CareerPrizesContent.ZeppelinLines"/>'s.
/// </summary>
internal sealed class CareerZeppelinSpread : CareerLogbookPage
{
    /// <summary>The ship's name box beside the left page's heading; a press opens it to typed characters, which rename the ship.</summary>
    public const string NameKey = "LZ_NAME";

    /// <summary>A module's row on the left page ahead of its <see cref="ZeppelinModule"/> index; a press picks it.</summary>
    public const string ModuleRowPrefix = "LZ_MODULE_";

    /// <summary>A wrecked cells' repair row, 0 the yard's and 1 the shop's; a press picks the gas cells.</summary>
    public const string CellsRowPrefix = "LZ_CELLS_";

    /// <summary>The hull's row, under the modules; a press picks it and shows the shipyard's classes.</summary>
    public const string HullKey = "LZ_HULL";

    /// <summary>A shipyard class's row on the right page ahead of its index in <see cref="Zeppelin.ClassesOnOffer"/>; a press buys it.
    /// The strafe wires' row follows the last class.</summary>
    public const string ClassRowPrefix = "LZ_CLASS_";

    /// <summary>The livery's row, on the table's last line; a press picks it and shows the liveries.</summary>
    public const string LiveryKey = "LZ_LIVERY";

    /// <summary>A livery's row on the right page ahead of its index in <see cref="Zeppelin.Liveries"/>; a press picks it.</summary>
    public const string LiveryRowPrefix = "LZ_PAINT_";

    /// <summary>The logo's row at the hull row's end, whose press lists the logos on the right page.</summary>
    public const string LogoKey = "LZ_LOGO";

    /// <summary>The right page's row that gives the hull its livery's own logo again.</summary>
    public const string OwnLogoKey = "LZ_LOGO_LIVERY";

    /// <summary>A decal's tile on the right page ahead of its item in <see cref="UI.Hangar.DecalFolder"/>'s list; a press picks it.</summary>
    public const string DecalPrefix = "LZ_DECAL_";

    /// <summary>A captured zeppelin's SELL or RANSOM row ahead of its index, two a prize.</summary>
    public const string PrizeRowPrefix = "LZ_PRIZE_";

    // The table's rows and the lines under it, the table starting under its column heads.
    private const float RowPitch = 18.5f;
    private const float LinePitch = 14f;

    // The liveries stand closer than the table's rows, so the whole list fits the right page above its foot.
    private const float LiveryPitch = 18f;
    private const float ListTop = BodyTop + 18f;

    // The name box on the heading's line, clear of the heading's words.
    private const float NameX = 160f;
    private const float NameHeight = 24f;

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

    // The logo's row from the writing's left, on the hull's line, and the tile at its right.
    private const float LogoX = 286f;
    private const float LogoTile = 15f;

    // The cutaway's ship in its frame (slots.json), where a class's drawing lies.
    private static readonly (float X, float Y, float Width, float Height) Ship = (15.5f, 15.5f, 326f, 104f);

    private static readonly Dictionary<string, Godot.Image> Painted = new();

    private ZeppelinModule _pick;
    private bool _hull;
    private bool _livery;
    private string? _pickRow;

    // The logos on the right page, null while their row is not the pick.
    private CareerDecalGrid? _logos;

    // The ship's name when a press opened its box, which Back restores. Null while the box takes no typing: W and S walk the page.
    private string? _before;

    // The open box as typed. An emptied one stays empty, its ship already back at the first name.
    private string? _draft;
    private List<(ZeppelinModule? Module, bool InShop, string Text, string? Why, Func<bool> Act, string[] Tip)> _yard = new();

    /// <summary>The Zeppelin spread of <paramref name="router"/>'s.</summary>
    public CareerZeppelinSpread(OriginalLogbookScreen router, CareerFeature career, CareerLogbookChrome chrome)
        : base(router, career, chrome, OriginalScreen.CareerZeppelin)
    {
    }

    /// <summary>Whether typed characters feed the ship's name box: a press opened it and it holds the cursor.</summary>
    internal bool CapturingText => _before != null && !Chrome.Host.DialogOpen && Chrome.Host.FocusedKey == NameKey;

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
        rows.Add(new OriginalRow(NameKey, state.Zeppelin.Name, OriginalRowKind.TextField, x + 4f + NameX, HeadingTop, TextWidth - NameX, NameHeight, !state.Finished, 0, null));
        for (int i = 0; i < yard.Count; i++)
        {
            rows.Add(new OriginalRow(RowKey(yard[i].Module, yard[i].InShop), yard[i].Text, OriginalRowKind.ListRow, x, ListTop + (i * RowPitch) - 2f,
                TextWidth + 8f, RowPitch - 2f, true, 0, null));
        }

        // The hull and its logo share a line, and the livery's name has the next one to itself.
        void Worn(string key, string text, int line, float from, float to) => rows.Add(new OriginalRow(key, text, OriginalRowKind.ListRow, x + from,
            ListTop + ((yard.Count + line) * RowPitch) - 2f, to - from, RowPitch - 2f, true, 0, null));
        Worn(HullKey, CareerZeppelinContent.HullRow(state), 0, 0f, LogoX - 4f);
        Worn(LogoKey, CareerZeppelinContent.LogoRow(), 0, LogoX, TextWidth + 8f);
        Worn(LiveryKey, CareerZeppelinContent.LiveryRow(state), 1, 0f, TextWidth + 8f);
        if (_logos != null)
        {
            rows.Add(new OriginalRow(OwnLogoKey, CareerZeppelinContent.OwnLogoRow(state), OriginalRowKind.ListRow, TextX(right: true) - 4f, BodyTop - 2f,
                TextWidth + 8f, RowPitch - 2f, true, 0, null));
            _logos.BuildRows(rows);
        }

        if (_livery)
        {
            var liveries = CareerZeppelinContent.LiveryRows(Career, state);
            float right = TextX(right: true) - 4f;
            for (int i = 0; i < liveries.Count; i++)
            {
                rows.Add(new OriginalRow(LiveryRowPrefix + i.ToString(CultureInfo.InvariantCulture), liveries[i].Text, OriginalRowKind.ListRow, right,
                    BodyTop + (i * LiveryPitch) - 2f, TextWidth + 8f, LiveryPitch - 2f, true, 0, null));
            }
        }

        if (_hull)
        {
            var classes = CareerZeppelinContent.ClassRows(Career, state);
            float right = TextX(right: true) - 4f;
            for (int i = 0; i < classes.Count; i++)
            {
                rows.Add(new OriginalRow(ClassRowPrefix + i.ToString(CultureInfo.InvariantCulture), classes[i].Text, OriginalRowKind.ListRow, right,
                    AboutTop + (i * RowPitch) - 2f, TextWidth + 8f, RowPitch - 2f, classes[i].Why == null, 0, null));
            }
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

    /// <summary>The logos for the shell's wheel and walk, while they show.</summary>
    public override void Lists(List<OriginalList> lists)
    {
        ArgumentNullException.ThrowIfNull(lists);
        if (_logos != null)
        {
            lists.Add(_logos.List());
        }
    }

    /// <summary>Typed characters and Backspace into the name box, each keystroke renaming the ship.</summary>
    public bool Type(MenuCommands commands, List<string> cues)
    {
        ArgumentNullException.ThrowIfNull(commands);
        if (Career.Current is not { } state)
        {
            return false;
        }

        string draft = _draft ?? state.Zeppelin.Name;
        bool keyed = OriginalHangarScreen.TypeInto(ref draft, commands, cues, ShipNames.Takes, ShipNames.MaxLength);
        if (keyed)
        {
            _draft = draft;
            _ = Career.RenameZeppelin(draft);
        }

        return keyed;
    }

    /// <summary>A module, a repair or the hull row picks, and a class or a prize row buys or settles. A control goes to the
    /// port page, whose zeppelin rows keep their keys.</summary>
    public override void Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.Key == NameKey)
        {
            (_before, _draft) = (CapturingText ? null : Career.Current?.Zeppelin.Name, null);
            return;
        }

        if (row.Key is HullKey or LiveryKey or LogoKey)
        {
            (_hull, _livery, _logos) = (row.Key == HullKey, row.Key == LiveryKey, null);
            if (row.Key == LogoKey && Career.Current is { } bearer)
            {
                float top = BodyTop + RowPitch + 4f;
                _logos = new CareerDecalGrid(Chrome, DecalPrefix, TextX(right: true), TextWidth, top, top, PageFoot, own: !Career.Following);
                _logos.Reveal(CareerZeppelinContent.LogoItem(bearer));
            }

            return;
        }

        if (row.Key == OwnLogoKey)
        {
            _ = Career.PickZeppelinLogo(null);
            return;
        }

        if (OriginalWidgets.Indexed(row.Key, DecalPrefix) is { } logo)
        {
            byte[]? own = UI.Hangar.DecalFolder.Current.At(logo)?.Pixels;
            _ = Career.PickZeppelinLogo(own == null ? logo : null, own);
            return;
        }

        if (OriginalWidgets.Indexed(row.Key, ModuleRowPrefix) is { } module)
        {
            (_pick, _pickRow, _hull, _livery, _logos) = ((ZeppelinModule)module, row.Key, false, false, null);
            return;
        }

        if (OriginalWidgets.Indexed(row.Key, CellsRowPrefix) is not null)
        {
            (_pick, _pickRow, _hull, _livery, _logos) = (ZeppelinModule.GasCells, row.Key, false, false, null);
            return;
        }

        if (OriginalWidgets.Indexed(row.Key, LiveryRowPrefix) is { } paint && Career.Current is { } wearer)
        {
            var liveries = CareerZeppelinContent.LiveryRows(Career, wearer);
            if (paint < liveries.Count)
            {
                _ = liveries[paint].Act();
            }

            return;
        }

        if (OriginalWidgets.Indexed(row.Key, ClassRowPrefix) is { } cls && Career.Current is { } owner)
        {
            var classes = CareerZeppelinContent.ClassRows(Career, owner);
            if (cls < classes.Count)
            {
                _ = classes[cls].Act();
            }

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

    /// <summary>Back out of the open name box gives the ship the name it had.</summary>
    public override bool Back()
    {
        if (!CapturingText)
        {
            return false;
        }

        _ = Career.RenameZeppelin(_before!);
        (_before, _draft) = (null, null);
        return true;
    }

    /// <summary>The hull's, livery's or logo's row while picked, else the row last pressed to pick, else the picked module's. A repair's counts only while the cells stay wrecked.</summary>
    public override string? PickKey() =>
        _hull ? HullKey : _livery ? LiveryKey : _logos != null ? LogoKey : _pickRow != null && (OriginalWidgets.Indexed(_pickRow, CellsRowPrefix) == null || Career.Current?.Zeppelin.GasCellsWrecked == true)
            ? _pickRow : RowKey(_pick, inShop: false);

    /// <summary>UPGRADE, then the wrecked cells' repairs at the yard and in the shop. With the hull, the livery or the logo picked, that one's choices instead.</summary>
    public override IEnumerable<string> PickActions() => _hull
        ? Enumerable.Range(0, (Career.Current?.Zeppelin.ClassesOnOffer.Count ?? 0) + 1).Select(i => ClassRowPrefix + i.ToString(CultureInfo.InvariantCulture))
        : _livery ? Enumerable.Range(0, Zeppelin.Liveries.Count).Select(i => LiveryRowPrefix + i.ToString(CultureInfo.InvariantCulture))
        : _logos != null ? new[] { OwnLogoKey }
        : new[] { CareerPortPage.ModuleRowPrefix + ((int)_pick).ToString(CultureInfo.InvariantCulture), CareerPortPage.CellsYardKey, CareerPortPage.CellsQueueKey };

    /// <summary>The table's heads and the lines under it on the left. On the right, the pick on the cutaway with its tag and its refusals,
    /// or the classes' heading and refusals.</summary>
    public override void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(layers);
        if (Career.Current is not { } state)
        {
            return;
        }

        // Every move of the cursor draws the page, so a box it has left is closed here.
        if (focus < 0 || focus >= rows.Count || rows[focus].Key != NameKey)
        {
            (_before, _draft) = (null, null);
        }

        _yard = CareerZeppelinContent.Rows(Career, state);
        float left = TextX(right: false), right = TextX(right: true);
        ComposeHeading(layers, Lines.Text("career_zeppelin.the_zeppelin"), right: false);
        Cells(layers, string.Join('\t', Lines.Text("career_zeppelin.level"), Lines.Text("career_zeppelin.system"), Lines.Text("career_zeppelin.days"), Lines.Text("career.price")), left, BodyTop, Faded, bold: true);
        var lines = CareerZeppelinContent.Lines(state);
        float top = ListTop + ((_yard.Count + 2) * RowPitch) + 8f;
        for (int i = 0; i < lines.Count; i++)
        {
            Write(layers, lines[i], left, top + (i * LinePitch), TextWidth, DetailSize, bold: false, i == 0 && state.Zeppelin.GasCellsWrecked ? Alarm : null);
        }

        if (state.Spoils.ZeppelinPrizes.Count > 0)
        {
            Write(layers, Lines.Text("career_zeppelin.captured_zeppelins"), left, PrizeTop(state, _yard.Count), TextWidth, DetailSize, bold: true);
        }

        var picked = _yard.First(r => r.Module == _pick);
        ComposeHeading(layers, _hull ? Lines.Text("career_zeppelin.zeppelin_classes") : _livery ? Lines.Text("career_zeppelin.zeppelin_liveries")
            : _logos != null ? Lines.Text("career_zeppelin.zeppelin_logos") : picked.Tip[0], right: true);
        _logos?.Compose(layers, CareerZeppelinContent.LogoItem(state));
        if (_livery || _logos != null)
        {
            return;
        }

        float x = RightPageX + ((PageWidth - CutawayWidth) / 2f);
        layers.Pictures.Add(Picture("zeppelin_cutaway", x, CutawayY, CutawayWidth, CutawayHeight));
        string shown = _hull && OriginalWidgets.Indexed(focus >= 0 && focus < rows.Count ? rows[focus].Key : string.Empty, ClassRowPrefix) is { } offered
            && offered < state.Zeppelin.ClassesOnOffer.Count ? state.Zeppelin.ClassesOnOffer[offered] : state.Zeppelin.Class;
        if (ZeppelinBlueprint.For(shown) is { } drawing)
        {
            ComposeSchematic(layers, drawing, shown, x);
        }
        else if (!_hull)
        {
            layers.Pictures.Add(Picture("zeppelin_highlight", x, CutawayY, CutawayWidth, CutawayHeight, (int)_pick));
        }

        if (!_hull)
        {
            Block(layers, picked.Tip.Skip(1), right, AboutTop, TextWidth, LinePitch);
        }

        // Each control's refusal as the content words it, named by its control, above the plaques. A class's is the
        // shipyard's own, written once.
        var refused = _hull
            ? CareerZeppelinContent.ClassRows(Career, state).Select(c => c.Why).Prepend(state.Zeppelin.YardRefusal(0)).OfType<string>().Where(w => w != Lines.Text("career_zeppelin.owned")).Distinct().ToList()
            : Controls(_yard).Where(c => c.Why != null).Select(c => c.Label + ": " + c.Why).ToList();
        float foot = PageFoot - FootPlaqueHeight - 8f - (refused.Count * LinePitch);
        for (int i = 0; i < refused.Count; i++)
        {
            Write(layers, refused[i], right, foot + (i * LinePitch), TextWidth, DetailSize, bold: false, Alarm);
        }
    }

    /// <summary>A table row draws its cells over a list row's wash and focus, faded while refused. A control is a plaque and the name a box.</summary>
    public override void ComposeRow(OriginalRow row, bool focused, int index, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(layers);
        if (row.Key == NameKey)
        {
            ComposeNameBox(layers, _draft ?? row.Label, row.X, row.Y, row.Width, row.Height, CapturingText);
            if (focused)
            {
                Chrome.ComposeFocus(row, layers);
            }

            return;
        }

        if (row.Kind != OriginalRowKind.ListRow)
        {
            Chrome.ComposePlaque(row, focused, layers);
            return;
        }

        // A logo is its tile, which the grid draws, so its row draws the cursor alone.
        if (OriginalWidgets.Indexed(row.Key, DecalPrefix) is not null)
        {
            if (focused)
            {
                Chrome.ComposeFocus(row, layers);
            }

            return;
        }

        bool picked = _hull ? row.Key == HullKey : _livery ? row.Key == LiveryKey : _logos != null ? row.Key == LogoKey : OriginalWidgets.Indexed(row.Key, ModuleRowPrefix) == (int)_pick;
        Chrome.ComposeListRow(row with { Label = string.Empty }, focused, picked, layers);
        if (row.Key is HullKey or LiveryKey or LogoKey)
        {
            Write(layers, row.Label.Split('\t')[1], row.X + 4f, row.Y + 2f, row.Width - 8f, RowSize, bold: false, Ink);
            if (row.Key == LogoKey && Career.Current is { } state && CareerZeppelinContent.LogoWorn(state) is { } logo)
            {
                layers.Pictures.Add(CareerDecalGrid.Tile(logo.Decal, logo.Own, row.X + row.Width - LogoTile - 2f, row.Y + 1f, LogoTile));
            }

            return;
        }

        int at = _yard.FindIndex(r => RowKey(r.Module, r.InShop) == row.Key);
        bool live = row.Enabled && (at < 0 || _yard[at].Why == null);
        Cells(layers, row.Label, row.X + 4f, row.Y + 2f, live ? Ink : Faded, bold: false);
    }

    // shortcut: a painted overlay is kept per class and module for the process, under a megabyte each; drop it if memory matters.
    private static Godot.Image Held(string key, Func<Godot.Image> paint)
    {
        lock (Painted)
        {
            return Painted.TryGetValue(key, out var image) ? image : Painted[key] = paint();
        }
    }

    private static string RowKey(ZeppelinModule? module, bool inShop) =>
        module is { } m ? ModuleRowPrefix + ((int)m).ToString(CultureInfo.InvariantCulture) : CellsRowPrefix + (inShop ? "1" : "0");

    // The captured zeppelins' heading, under the zeppelin's lines, the hull's and the livery's rows counted in the table.
    private static float PrizeTop(CareerState state, int rows) =>
        ListTop + ((rows + 2) * RowPitch) + 8f + (CareerZeppelinContent.Lines(state).Count * LinePitch) + 6f;

    // A table row's tab-separated cells: the level (or a count), the system, the days when it has four, and the price.
    private static void Cells(BoardLayers layers, string text, float x, float y, BoardTint colour, bool bold)
    {
        var cells = text.Split('\t');
        float size = bold ? DetailSize : RowSize;
        layers.Lines.Add(new BoardLine(cells[0], x, y, LevelColumn, size, BoardInk.Row, Justify: BoardJustify.Right, Bold: bold, Colour: colour));
        Write(layers, cells[1], x + SystemX, y, TextWidth - SystemX - (cells.Length > 3 ? DaysColumn : 0f) - PriceColumn - 8f, size, bold, colour);
        if (cells.Length > 3)
        {
            layers.Lines.Add(new BoardLine(cells[2], x + TextWidth - PriceColumn - DaysColumn - 4f, y, DaysColumn, size, BoardInk.Row,
                Justify: BoardJustify.Right, Bold: bold, Colour: colour));
        }

        layers.Lines.Add(new BoardLine(cells[^1], x + TextWidth - PriceColumn, y, PriceColumn, size, BoardInk.Row, Justify: BoardJustify.Right, Bold: bold, Colour: colour));
    }

    // The class's drawing over the generic cutaway's ship, which plain paper cut from the refit blueprint covers. Its
    // compartments lie under the pick's, lit unless the hull is picked, with its lines on top.
    private void ComposeSchematic(BoardLayers layers, ZeppelinSchematic drawing, string cls, float x)
    {
        float left = x + Ship.X, top = CutawayY + Ship.Y;
        layers.Pictures.Add(new BoardPicture(new BoardArt(BoardArtLibrary.Loose, ArtPath("blueprint")), left, top, Width: Ship.Width, Height: Ship.Height,
            Crop: new BoardCrop(80f, 80f, Ship.Width * 2f, Ship.Height * 2f)));
        var drawn = new BoardLayers { AuthoredWidth = layers.AuthoredWidth, Linear = true };
        void Add(string key, Godot.Image image) =>
            drawn.Pictures.Add(new BoardPicture(new BoardArt(BoardArtLibrary.Held, key, 1, image), left, top, Width: Ship.Width, Height: Ship.Height));
        Add("zeppelin_cells:" + cls, Held("cells:" + cls, drawing.Cells));
        if (!_hull)
        {
            Add($"zeppelin_lit:{cls}:{(int)_pick}", Held($"lit:{cls}:{(int)_pick}", () => drawing.Highlight((int)_pick)));
        }

        Add("zeppelin_lines:" + cls, drawing.Lines);
        layers.AddPage(drawn, 0f);
    }

    // The pick's controls with the port page's keys: its upgrade, and for the wrecked cells the yard's and the shop's repairs.
    private List<(string Key, string Label, string? Why)> Controls(List<(ZeppelinModule? Module, bool InShop, string Text, string? Why, Func<bool> Act, string[] Tip)> yard)
    {
        if (_hull || _livery || _logos != null)
        {
            return new();
        }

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
