using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Display;
using CSVM.Flight.Hangar;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using static CSVM.UI.Menu.Original.CareerLogbookChrome;
using static CSVM.UI.Menu.Original.CareerRefitBlueprint;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// REFIT on the Hangar spread: one plane's visit to the hangar. Its blueprint (<see cref="CareerRefitBlueprint"/>) lies on
/// the sortie frame's sheet and the mechanic's work order on a clipboard (<see cref="CareerClipboard{TSheet}"/>) beside it.
/// The work order lists each slot with what was fitted, the change, its hours and its cost, the name box and the totals.
/// A slot's row lifts the sheet to the hold's parts, the armour and hardpoint presses, or the paint. Every pick goes through
/// the career at once and saves, with <see cref="Workshop"/>'s rules; a refusal is named in red. BOOK THE WORK queues the
/// visit's hours (<see cref="CareerFeature.CommitRefit"/>); SCRAP IT and Back put the career back as the visit found it.
/// </summary>
internal sealed class CareerRefitPage
{
    /// <summary>The name box on the work order.</summary>
    public const string NameKey = "LB_REFIT_NAME";

    /// <summary>A work order row ahead of its slot (<see cref="CareerRefitBlueprint.EngineSlot"/> and on).</summary>
    public const string SlotKeyPrefix = "LB_REFIT_SLOT_";

    /// <summary>A part on the parts sheet ahead of its place in the slot's choices.</summary>
    public const string PickKeyPrefix = "LB_REFIT_PICK_";

    /// <summary>A press on the armour sheet ahead of its row times two, plus one for more: nose, wings, tail, then each wing's hardpoints.</summary>
    public const string StepKeyPrefix = "LB_REFIT_STEP_";

    /// <summary>A step on the paint sheet ahead of its control times two, plus one for the next. The controls are the
    /// pattern, three colours, three shades, then the nose, tail and wing decals.</summary>
    public const string PaintKeyPrefix = "LB_REFIT_PAINT_";

    /// <summary>The plaques: the work order's two, a lifted sheet's way back and the paint's APPLY TO GANG.</summary>
    public const string BookKey = "LB_REFIT_BOOK";

    public const string ScrapKey = "LB_REFIT_SCRAP";

    public const string BackKey = "LB_REFIT_BACK";

    public const string GangKey = "LB_REFIT_GANG";

    /// <summary>The paint sheet's controls and the armour sheet's rows.</summary>
    internal const int PaintControls = 10;
    internal const int ArmourRows = 5;

    // The decal sheet the original hangar's paint tab tiles its picker from, a frame a decal. It is the shipped
    // LAYOUT.CSV's PT_P_DECALS art; the test fixture's layout spells it PH_Decals.tga.
    internal const string DecalArt = "PX_P_Decals.tga";

    // A lifted sheet's stepper buttons and the value between them, at the first or second stepper.
    internal const float Button = 22f;
    internal const float ValueWidth = 64f;
    internal const float FirstStepper = 110f;
    internal const float SecondStepper = 236f;

    // The work order on its sheet: the name box, the column heads and the slots' rows, then the refusal and the totals.
    // A slot's title that wraps to two lines steps down until both fit its box inside the row.
    private const float NameTop = 34f;
    private const float NameLabel = 48f;
    private const float NameHeight = 22f;
    private const float HeadTop = 66f;
    private const float RowTop = 82f;
    private const float RowPitch = 30f;
    private const float TitlePitch = 15f;
    private const float TitleBox = 24f;
    private const float RefusalTop = 356f;
    private const float TotalsTop = 378f;
    private const float TotalPitch = 16f;

    // The work order's columns on the writing: what was fitted, the change, hours and cost.
    private const float NowX = 88f;
    private const float ChangeX = 192f;
    private const float CellWidth = 100f;
    private const float HoursX = 294f;
    private const float HoursWidth = 20f;
    private const float CostX = 316f;

    // A lifted sheet: a part's pitch, a stepper's rows and its button's height.
    private const float PickPitch = 40f;
    private const float StepTop = 24f;
    private const float StepPitch = 34f;
    private const float ButtonHeight = 18f;

    // The parts sheet's description strip over its foot: its top and its figures' pitch.
    private const float DescTop = 300f;
    private const float FigurePitch = 13f;

    // A decal's picture on the paint sheet, square.
    private const float DecalTile = 24f;

    // The armour sheet's columns: each row's name, what the visit found and its stepper.
    private const float NameWidth = 124f;
    private const float WasX = 126f;
    private const float WasWidth = 30f;
    private const float ArmourStepper = 170f;

    private const string NameBlank = "Name the plane";
    private const string NameTaken = "Another plane carries that name";

    private static readonly string[] SlotNames = { "Engine", "Gun 1", "Gun 2", "Gun 3", "Gun 4", "Armour", "Hardpoints L", "Hardpoints R", "Paint" };
    private static readonly string[] ArmourNames = { "Nose", "Wings, both", "Tail", "Left hardpoints", "Right hardpoints" };
    private static readonly ArmourZone[] ArmourZones = { ArmourZone.Nose, ArmourZone.LeftWing, ArmourZone.Tail };
    private static readonly string[] DecalNames = { "Nose decal", "Tail decal", "Wing decal" };

    private readonly CareerFeature _career;
    private readonly CareerLogbookChrome _chrome;
    private readonly CareerClipboard<RefitSheet> _clip;

    // The career as the visit found it, which SCRAP IT puts back, and the plane in it, which the hours count from.
    private readonly string _entry;
    private readonly PlaneInstance _before;

    // What each slot's picks have paid, the last refusal, the name box's draft and whether the gang took the paint.
    private readonly int[] _spent = new int[Slots];
    private string? _refusal;
    private string? _name;
    private bool _ganged;

    // The parts sheet's list, which stops above the description strip.
    private CareerLogbookChrome.Scroll _parts;

    /// <summary>A visit to gang plane <paramref name="plane"/> of <paramref name="career"/>'s open career, as it stands now.</summary>
    public CareerRefitPage(CareerFeature career, CareerLogbookChrome chrome, int plane)
    {
        _career = career ?? throw new ArgumentNullException(nameof(career));
        _chrome = chrome ?? throw new ArgumentNullException(nameof(chrome));
        _clip = new("LB_REFIT_LIST", chrome);
        _parts = PartsList();
        _entry = career.Snapshot() ?? throw new InvalidOperationException("A refit needs an open career.");
        _before = CareerStore.Deserialize(_entry)!.Planes[plane];
        Plane = plane;
    }

    /// <summary>The work order on top, then the sheets a slot lifts it to.</summary>
    internal enum RefitSheet
    {
        WorkOrder,
        Parts,
        Armour,
        Paint,
    }

    /// <summary>The plane being refitted, its index on the deck.</summary>
    public int Plane { get; }

    /// <summary>Whether typed characters feed the name box: it holds the cursor on the work order.</summary>
    public bool CapturingText => _clip.Showing == RefitSheet.WorkOrder && !_chrome.Host.DialogOpen && _chrome.Host.FocusedKey == NameKey;

    /// <summary>The sheet showing.</summary>
    internal RefitSheet Showing => _clip.Showing;

    // The sheets' writing on the clipboard.
    private static (float X, float Y, float Width, float Height) Sheet => CareerClipboard<RefitSheet>.Sheet;

    private static float WritingX => CareerClipboard<RefitSheet>.WritingX;

    private static float WritingWidth => CareerClipboard<RefitSheet>.WritingWidth;

    /// <summary>Work order slot <paramref name="slot"/>'s row key.</summary>
    public static string SlotKey(int slot) => SlotKeyPrefix + slot.ToString(CultureInfo.InvariantCulture);

    /// <summary>The armour sheet's press on row <paramref name="row"/>, more or less.</summary>
    public static string StepKey(int row, bool more) => StepKeyPrefix + ((2 * row) + (more ? 1 : 0)).ToString(CultureInfo.InvariantCulture);

    /// <summary>The paint sheet's step on control <paramref name="control"/>, to the next or the one before.</summary>
    public static string PaintKey(int control, bool next) => PaintKeyPrefix + ((2 * control) + (next ? 1 : 0)).ToString(CultureInfo.InvariantCulture);

    /// <summary>The showing sheet's rows: the name box and a row a slot, a part a row, the presses or the paint's steps.
    /// Then come the plaques under the board.</summary>
    public void BuildRows(List<OriginalRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (_career.Current is not { } state)
        {
            return;
        }

        switch (_clip.Showing)
        {
            case RefitSheet.WorkOrder:
                rows.Add(new OriginalRow(NameKey, NameText(state), OriginalRowKind.TextField, WritingX + NameLabel, Sheet.Y + NameTop, WritingWidth - NameLabel, NameHeight, true, 0, null));
                for (int slot = 0; slot < Slots; slot++)
                {
                    rows.Add(new OriginalRow(SlotKey(slot), SlotName(state.Planes[Plane], slot), OriginalRowKind.ListRow, WritingX - 4f, RowY(slot), WritingWidth + 8f, RowPitch - 2f, true, 0, null));
                }

                rows.Add(CareerClipboard<RefitSheet>.Plaque(BookKey, "BOOK THE WORK", 0, 2, true));
                rows.Add(CareerClipboard<RefitSheet>.Plaque(ScrapKey, "SCRAP IT", 1, 2, true));
                return;
            case RefitSheet.Parts:
                foreach (int i in _parts.Shown(Choices(state).Count, PickPitch))
                {
                    rows.Add(new OriginalRow(PickKeyPrefix + i.ToString(CultureInfo.InvariantCulture), Choices(state)[i].Name, OriginalRowKind.ListRow,
                        WritingX - 4f, _parts.Y(i, PickPitch) - 2f, WritingWidth + 8f, PickPitch - 2f, true, 0, null));
                }

                break;
            case RefitSheet.Armour:
                for (int row = 0; row < ArmourRows; row++)
                {
                    Stepper(rows, StepKey(row, more: false), StepKey(row, more: true), ArmourStepper, StepY(row), "-", "+");
                }

                break;
            default:
                for (int control = 0; control < PaintControls; control++)
                {
                    // The pattern's name takes both steppers' room.
                    var (row, second) = PaintPlace(control);
                    Stepper(rows, PaintKey(control, next: false), PaintKey(control, next: true), second ? SecondStepper : FirstStepper, StepY(row), "<", ">",
                        control == 0 ? SecondStepper - FirstStepper + ValueWidth : ValueWidth);
                }

                break;
        }

        bool paint = _clip.Showing == RefitSheet.Paint;
        rows.Add(CareerClipboard<RefitSheet>.Plaque(BackKey, "BACK TO THE WORK ORDER", 0, paint ? 2 : 1, true));
        if (paint)
        {
            // Greyed once applied, live again after the next paint change.
            rows.Add(CareerClipboard<RefitSheet>.Plaque(GangKey, "APPLY TO GANG", 1, 2, state.Planes.Count > 1 && !_ganged));
        }
    }

    /// <summary>The parts sheet's list for the shell's wheel and walk.</summary>
    public void Lists(List<OriginalList> lists)
    {
        ArgumentNullException.ThrowIfNull(lists);
        if (_clip.Showing == RefitSheet.Parts && _career.Current is { } state)
        {
            lists.Add(_parts.List(Choices(state).Count, PickPitch));
        }
    }

    /// <summary>A press. A slot lifts its sheet, a pick or a press fits through the career, a plaque books, scraps or drops
    /// back. True once the visit is over: booked or scrapped.</summary>
    public bool Activate(OriginalRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (_career.Current is not { } state)
        {
            return true;
        }

        switch (row.Key)
        {
            case BookKey:
                // The parts are fitted and saved already; the work to fit them grounds the plane until done.
                _career.CommitRefit(Plane, _entry);
                return true;
            case ScrapKey:
                _career.Restore(_entry);
                return true;
            case BackKey:
                Drop();
                return false;
            case GangKey:
                _ganged = _career.PaintGang(Plane);
                return false;
        }

        if (OriginalWidgets.Indexed(row.Key, SlotKeyPrefix) is { } slot && slot < Slots)
        {
            Lift(slot);
        }
        else if (OriginalWidgets.Indexed(row.Key, PickKeyPrefix) is { } pick && _clip.Showing == RefitSheet.Parts && pick < Choices(state).Count)
        {
            // The fitted part changes nothing and drops back; a refused one stays with its reason.
            if (Fit(state, _clip.Subject, Choices(state)[pick].Fit) || _refusal == null)
            {
                Drop();
            }
        }
        else if (OriginalWidgets.Indexed(row.Key, StepKeyPrefix) is { } step && step < 2 * ArmourRows)
        {
            Press(state, step / 2, step % 2 == 1 ? 1 : -1);
        }
        else if (OriginalWidgets.Indexed(row.Key, PaintKeyPrefix) is { } paint && paint < 2 * PaintControls)
        {
            (_refusal, _ganged) = (null, false);
            int dir = paint % 2 == 1 ? 1 : -1;
            _career.Repaint(Plane, b => (paint / 2) switch
            {
                0 => StepPattern(b, dir),
                <= 3 => StepColour(b, (paint / 2) - 1, dir),
                <= 6 => StepShade(b, (paint / 2) - 4, dir),
                _ => StepDecal(b, (paint / 2) - 7, dir),
            });
        }

        return false;
    }

    /// <summary>Back drops a lifted sheet onto the work order, else puts the career back as SCRAP IT does. True once the
    /// visit is over.</summary>
    public bool Back()
    {
        if (_clip.Lifted)
        {
            Drop();
            return false;
        }

        Scrap();
        return true;
    }

    /// <summary>Puts the career back as the visit found it, SCRAP IT's press.</summary>
    public void Scrap() => _career.Restore(_entry);

    /// <summary>Typed characters and Backspace into the name box. Each keystroke renames the plane through the career; a
    /// refused draft (blank, or another plane's) stays in the box with its reason in red.</summary>
    public bool Type(MenuCommands commands, List<string> cues)
    {
        ArgumentNullException.ThrowIfNull(commands);
        if (!CapturingText || _career.Current is not { } state)
        {
            return false;
        }

        string draft = NameText(state);
        bool keyed = OriginalHangarScreen.TypeInto(ref draft, commands, cues);
        _name = draft;
        _refusal = draft.Trim() == state.Planes[Plane].Build.Name || _career.RenamePlane(Plane, draft) ? null
            : draft.Trim().Length == 0 ? NameBlank : NameTaken;
        return keyed;
    }

    /// <summary>The blueprint with the focused or lifted slot lit, and the clipboard's showing sheet with the focus mark
    /// round the focused row or plaque.</summary>
    public void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(layers);
        if (_career.Current is not { } state)
        {
            return;
        }

        string focused = focus >= 0 && focus < rows.Count ? rows[focus].Key : string.Empty;
        CareerRefitBlueprint.Compose(state, Plane, layers, Selected(focused), _chrome.Motion.Unroll);

        // The clipboard and its writing drop as one, landing as the blueprint unrolls.
        var document = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
        var writing = _clip.Compose(document);
        switch (_clip.Showing)
        {
            case RefitSheet.WorkOrder:
                ComposeWorkOrder(state, writing);
                break;
            case RefitSheet.Parts:
                ComposeParts(state, writing, OriginalWidgets.Indexed(focused, PickKeyPrefix) ?? 0);
                break;
            case RefitSheet.Armour:
                ComposeArmour(state, writing);
                break;
            default:
                ComposePaint(state, writing);
                break;
        }

        if (_refusal != null)
        {
            float y = _clip.Showing == RefitSheet.WorkOrder ? Sheet.Y + RefusalTop : Sheet.Y + Sheet.Height - 22f;
            Write(writing, _refusal, WritingX, y, WritingWidth, DetailSize, bold: true, Alarm);
        }

        for (int i = 0; i < rows.Count; i++)
        {
            bool on = i == focus && !_chrome.Host.DialogOpen;
            if (!rows[i].Key.StartsWith("LB_REFIT_", StringComparison.Ordinal))
            {
                continue;
            }

            if (rows[i].Kind == OriginalRowKind.TextButton)
            {
                _chrome.ComposePlaque(rows[i], on, writing);
            }
            else if (on)
            {
                _chrome.ComposeFocus(rows[i], writing);
            }
        }

        _clip.Lay(document, writing);
        var column = CareerSortiePage.Document;
        _chrome.Motion.DropDocument(document, (column.X + (column.Width / 2f), column.Y + (column.Height / 2f)));
        layers.AddPage(document, 0f);
    }

    // A pattern's word: the menu's own label, else the pattern table's name in capitals.
    internal static string PatternWords(Mech3.UiStrings strings, int pattern)
    {
        string name = HangarPaintTables.Default.PatternName(pattern);
        return strings.Text(3425 + pattern, name.Length == 0 ? "Pattern " + pattern.ToString(CultureInfo.InvariantCulture) : name.ToUpperInvariant());
    }

    private static float RowY(int slot) => Sheet.Y + RowTop + (slot * RowPitch);

    private static float StepY(int row) => CareerClipboard<RefitSheet>.ListTop + StepTop + (row * StepPitch);

    private static int Wrap(int i, int n) => ((i % n) + n) % n;

    // A stepper's two buttons either side of its value.
    private static void Stepper(List<OriginalRow> rows, string less, string more, float x, float y, string lessLabel, string moreLabel, float value = ValueWidth)
    {
        rows.Add(new OriginalRow(less, lessLabel, OriginalRowKind.TextButton, WritingX + x, y, Button, ButtonHeight, true, 0, null));
        rows.Add(new OriginalRow(more, moreLabel, OriginalRowKind.TextButton, WritingX + x + Button + value + 4f, y, Button, ButtonHeight, true, 0, null));
    }

    // Where paint control c stands: the pattern's row, each colour's row (colour first, shade second), then the decals'.
    private static (int Row, bool Second) PaintPlace(int control) => control switch
    {
        0 => (0, false),
        <= 3 => (control, false),
        <= 6 => (control - 3, true),
        _ => (control - 3, false),
    };

    // The armour sheet's row's slot: the zones the armour's, each wing's hardpoints its own.
    private static int ArmourRowSlot(int row) => row < 3 ? ArmourSlot : LeftSlot + row - 3;

    private static bool StepPattern(CustomPlaneDef build, int dir)
    {
        var patterns = Enumerable.Range(0, HangarPaintTables.PatternCount).Where(p => HangarPaintTables.Default.Available(p, build.Airframe)).ToList();
        int at = patterns.IndexOf(build.PaintPattern);
        if (patterns.Count == 0 || (patterns.Count == 1 && at == 0))
        {
            return false;
        }

        build.LoadPatternDefaults(patterns[at < 0 ? (dir > 0 ? 0 : patterns.Count - 1) : Wrap(at + dir, patterns.Count)]);
        return true;
    }

    private static bool StepColour(CustomPlaneDef build, int slot, int dir)
    {
        int count = HangarPaintTables.Default.Swatches.Count is > 0 and var n ? n : CustomPlaneDef.MaxSwatch + 1;
        build.SetPaintColour(slot, Wrap(build.PaintColours[slot] + dir, count));
        return true;
    }

    private static bool StepShade(CustomPlaneDef build, int slot, int dir)
    {
        int count = HangarPaintTables.Default.ShadeCount(build.PaintColours[slot]);
        if (count < 2)
        {
            return false;
        }

        build.PaintShades[slot] = Wrap(build.PaintShades[slot] + dir, count);
        return true;
    }

    // A decal that keeps the shipped placeholder steps onto the set's first or last.
    private static bool StepDecal(CustomPlaneDef build, int which, int dir)
    {
        int decal = which switch { 0 => build.NoseDecal, 1 => build.TailDecal, _ => build.WingDecal };
        int next = decal < 0 ? (dir > 0 ? 0 : CustomPlaneDef.MaxDecal) : Wrap(decal + dir, CustomPlaneDef.MaxDecal + 1);
        switch (which)
        {
            case 0: build.NoseDecal = next; break;
            case 1: build.TailDecal = next; break;
            default: build.WingDecal = next; break;
        }

        return true;
    }

    private static bool Repainted(CustomPlaneDef before, CustomPlaneDef after) =>
        !before.PaintColours.SequenceEqual(after.PaintColours) || !before.PaintShades.SequenceEqual(after.PaintShades)
        || (before.NoseDecal, before.TailDecal, before.WingDecal) != (after.NoseDecal, after.TailDecal, after.WingDecal);

    // A cell's words in the small type, kept to its column and scrolling when longer.
    private static void Cell(BoardLayers layers, string text, float x, float y, float width, BoardTint ink, BoardJustify justify = BoardJustify.Left) =>
        layers.Lines.Add(new BoardLine(text, WritingX + x, y, width, ChromeType.Size(ChromeSize.Note), BoardInk.Row, Justify: justify, Colour: ink) { Marquee = true });

    // A part's description box as the original hangar fills it, two figures a line, then its prose. Both info strings open
    // on the catalogue's price, which a part from the hold does not cost, so that figure is left out.
    private static void ComposeDescription(BoardLayers layers, HangarInfo info)
    {
        float top = Sheet.Y + DescTop, half = WritingWidth / 2f;
        layers.Strokes.Add(new BoardStroke(WritingX, top, WritingX + WritingWidth, top, Faded.R, Faded.G, Faded.B, 0.4f) { Width = 1f });
        var figures = info.Figures.Skip(1).ToList();
        for (int i = 0; i < figures.Count; i++)
        {
            Cell(layers, figures[i], (i % 2) * half, top + 4f + (i / 2 * FigurePitch), half - 4f, Ink);
        }

        float prose = top + 9f + ((figures.Count + 1) / 2 * FigurePitch);
        layers.Lines.Add(new BoardLine(info.Prose, WritingX, prose, WritingWidth, ChromeType.Size(ChromeSize.Note), BoardInk.Row, Italic: true, Leading: 12f, Colour: Ink)
        { Height = CareerClipboard<RefitSheet>.ListFoot - prose });
    }

    // A paint swatch in a stepper's value box.
    private static void Swatch(BoardLayers layers, float stepper, float y, PaintColour colour)
    {
        float x = WritingX + stepper + Button + 2f;
        layers.Fills.Add(new BoardFill(x, y, ValueWidth, ButtonHeight, colour.R, colour.G, colour.B));
        layers.Fills.Add(new BoardFill(x, y, ValueWidth, ButtonHeight, Ink.R, Ink.G, Ink.B, Border: true));
    }

    private CareerLogbookChrome.Scroll PartsList() =>
        new(_chrome, "LB_REFIT_LIST", WritingX, WritingWidth, CareerClipboard<RefitSheet>.ListTop, Sheet.Y + DescTop - 4f);

    // A slot's words as the work order writes them: the part, the armour of each zone, the hardpoints or the paint.
    private string SlotWords(PlaneInstance plane, int slot) => slot switch
    {
        EngineSlot => plane.Build.Engine == CustomPlaneDef.EngineNone ? "None"
            : CareerWords.EngineName(EngineStock.Of(plane.Build.Airframe, plane.Build.Engine, plane.DamagedParts.HasFlag(PlaneParts.Engine))),
        <= 4 => plane.Build.Guns[slot - 1].IsEmpty ? "None" : CareerHangarContent.ShortGunWords(plane, slot - 1),
        ArmourSlot => string.Format(CultureInfo.InvariantCulture, "N {0}, W {1}, T {2}", plane.ZoneCapacity(ArmourZone.Nose), plane.ZoneCapacity(ArmourZone.LeftWing),
            plane.ZoneCapacity(ArmourZone.Tail)),
        LeftSlot => plane.Build.LeftHardpoints.ToString(CultureInfo.InvariantCulture),
        RightSlot => plane.Build.RightHardpoints.ToString(CultureInfo.InvariantCulture),
        _ => PatternWords(_chrome.Host.MenuStrings, plane.Build.PaintPattern),
    };

    // A slot's name: a gun slot by the airframe's own title for it, as the original hangar's GUNS tab heads it.
    private string SlotName(PlaneInstance plane, int slot) => slot is >= 1 and <= 4
        ? _chrome.Host.MenuStrings.Text(HangarEconomy.StatsFor(plane.Build).SlotTitle(slot - 1), SlotNames[slot])
        : SlotNames[slot];

    // The change a slot's row names, or none: the new words, or the paint recoloured on its own pattern.
    private string ChangeWords(PlaneInstance plane, int slot)
    {
        string was = SlotWords(_before, slot), now = SlotWords(plane, slot);
        return was != now ? now : slot == PaintSlot && Repainted(_before.Build, plane.Build) ? "Recoloured" : string.Empty;
    }

    private string NameText(CareerState state) => _name ?? state.Planes[Plane].Build.Name;

    // Each slot's hours, the workshop's own sums part by part.
    private int[] Hours(CareerState state)
    {
        var (engine, guns, armour, left, right) = state.Workshop.RefitParts(_before, state.Planes[Plane]);
        return new[] { engine }.Concat(guns).Concat(new[] { armour, left, right, 0 }).ToArray();
    }

    // The slot whose pins the blueprint lights: the focused row's on the work order, else the lifted sheet's.
    private int? Selected(string key) => _clip.Showing switch
    {
        RefitSheet.WorkOrder => OriginalWidgets.Indexed(key, SlotKeyPrefix),
        RefitSheet.Armour => OriginalWidgets.Indexed(key, StepKeyPrefix) is { } step ? ArmourRowSlot(step / 2) : _clip.Subject,
        _ => _clip.Subject,
    };

    // The parts a gun slot or the engine bay can take, as Workshop offers them, with the plane's weight after each.
    // Each carries the original hangar's description box for it.
    private List<(string Name, string Facts, HangarInfo Info, Func<CareerFeature, bool> Fit)> Choices(CareerState state)
    {
        var plane = state.Planes[Plane];
        var strings = _chrome.Host.MenuStrings;
        var build = CustomPlaneStore.Deserialize(CustomPlaneStore.Serialize(plane.Build))!;
        string Weight(Action<CustomPlaneDef> change)
        {
            change(build);
            var bill = HangarEconomy.Price(build);
            return string.Format(CultureInfo.InvariantCulture, "Plane {0:N0} of {1:N0} lb", bill.Total.Weight, bill.Capacity);
        }

        var list = new List<(string, string, HangarInfo, Func<CareerFeature, bool>)>();
        if (_clip.Subject == EngineSlot)
        {
            foreach (var (engine, i) in state.Workshop.EngineChoices(Plane).Select((e, i) => (e, i)))
            {
                int id = engine?.Id ?? CustomPlaneDef.EngineNone;
                string facts = Weight(b => b.Engine = id);
                list.Add((engine is { } e ? CareerWords.EngineName(e) : "No engine",
                    (i == 0 ? "Fitted now. " : engine is { } held ? state.Hold.EnginesOf(held).ToString(CultureInfo.InvariantCulture) + " in the hold. " : "Off to the hold. ") + facts,
                    HangarDescriptions.Engine(strings, plane.Build.Airframe, id), c => c.FitEngine(Plane, engine)));
            }

            return list;
        }

        int slot = _clip.Subject - 1;
        var stats = HangarEconomy.StatsFor(plane.Build);
        foreach (var ((gun, damaged), i) in state.Workshop.GunChoices(Plane, slot).Select((g, i) => (g, i)))
        {
            string facts = Weight(b => b.Guns[slot] = gun);
            string name = gun.Calibre is { } calibre ? (gun.Twin ? "Twin " : "Single ") + CareerWords.GunName(new GunStock(calibre, damaged)) : "No gun";
            string held = gun.Calibre is { } c ? state.Hold.GunsOf(new GunStock(c, damaged)).ToString(CultureInfo.InvariantCulture) + " barrels in the hold. " : "Off to the hold. ";
            list.Add((name, (i == 0 ? "Fitted now. " : held) + facts, HangarDescriptions.Gun(strings, stats, gun, slot), f => f.FitGun(Plane, slot, gun, damaged)));
        }

        return list;
    }

    // A pick through the career: what it paid goes to the slot, a refusal's reason is kept.
    private bool Fit(CareerState state, int slot, Func<CareerFeature, bool> fit)
    {
        (_refusal, _ganged) = (null, false);
        int cash = state.Ledger.Cash;
        if (!fit(_career))
        {
            _refusal = _career.Current?.Workshop.FitRefusal;
            return false;
        }

        _spent[slot] += cash - state.Ledger.Cash;
        return true;
    }

    // An armour sheet press: a zone one press more or less, the wings together as Workshop sets them, or a wing's hardpoint.
    private void Press(CareerState state, int row, int dir)
    {
        var plane = state.Planes[Plane];
        if (row < ArmourZones.Length)
        {
            var zone = ArmourZones[row];
            int presses = plane.ZoneCapacity(zone) / HangarEconomy.ArmourUnitsPerStep;
            Fit(state, ArmourSlot, c => c.FitArmour(Plane, zone, presses + dir));
            return;
        }

        int wing = row - ArmourZones.Length, had = wing == 0 ? plane.Build.LeftHardpoints : plane.Build.RightHardpoints;
        Fit(state, LeftSlot + wing, c => c.FitHardpoints(Plane, wing, had + dir));
    }

    // Lifts the work order to slot's sheet, the cursor on its first part or press.
    private void Lift(int slot)
    {
        (_refusal, _ganged) = (null, false);
        var sheet = slot <= 4 ? RefitSheet.Parts : slot == PaintSlot ? RefitSheet.Paint : RefitSheet.Armour;
        _clip.Lift(sheet, slot);
        _parts = PartsList();
        _chrome.Host.FocusKey(sheet switch
        {
            RefitSheet.Parts => PickKeyPrefix + "0",
            RefitSheet.Armour => StepKey(slot == ArmourSlot ? 0 : slot - LeftSlot + 3, more: true),
            _ => PaintKey(0, next: true),
        });
    }

    // Drops a lifted sheet onto the work order, the cursor back on its slot.
    private void Drop()
    {
        int slot = _clip.Subject;
        _clip.Drop();
        _refusal = null;
        _chrome.Host.FocusKey(SlotKey(slot));
    }

    // The work order: its heading and the cash, the name box, each slot's row and the totals of the plane after the work.
    private void ComposeWorkOrder(CareerState state, BoardLayers layers)
    {
        var plane = state.Planes[Plane];
        CareerClipboard<RefitSheet>.Heading(layers, "WORK ORDER", "Cash " + CareerWords.Money(state.Ledger.Cash));
        float nameY = Sheet.Y + NameTop;
        Write(layers, "NAME", WritingX, BoardLine.InkCentredTop(nameY, NameHeight, DetailSize), NameLabel, DetailSize, bold: true, Faded);
        float boxX = WritingX + NameLabel, boxWidth = WritingWidth - NameLabel;
        layers.Fills.Add(new BoardFill(boxX, nameY, boxWidth, NameHeight, 255, 252, 240, 0.8f));
        layers.Fills.Add(new BoardFill(boxX, nameY, boxWidth, NameHeight, Faded.R, Faded.G, Faded.B, Border: true));
        layers.Lines.Add(new BoardLine(NameText(state), boxX + 4f, BoardLine.InkCentredTop(nameY, NameHeight, RowSize), boxWidth - 8f, RowSize, BoardInk.Row,
            Caret: CapturingText ? new BoardCaret(Ink.R, Ink.G, Ink.B, 1.5f, RowSize) : null, Bold: true, Colour: Ink)
        { KeepEnd = true });

        float head = Sheet.Y + HeadTop;
        Cell(layers, "SLOT", 0f, head, NowX, Faded);
        Cell(layers, "FITTED NOW", NowX, head, CellWidth, Faded);
        Cell(layers, "CHANGE TO", ChangeX, head, CellWidth, Faded);
        Cell(layers, "HRS", HoursX, head, HoursWidth, Faded, BoardJustify.Right);
        Cell(layers, "COST", CostX, head, WritingWidth - CostX, Faded, BoardJustify.Right);
        var hours = Hours(state);
        for (int slot = 0; slot < Slots; slot++)
        {
            float y = RowY(slot) + 1f;
            string change = ChangeWords(plane, slot);
            layers.Strokes.Add(new BoardStroke(WritingX, RowY(slot) - 2f, WritingX + WritingWidth, RowY(slot) - 2f, Faded.R, Faded.G, Faded.B, 0.4f) { Width = 1f });
            layers.Lines.Add(new BoardLine(SlotName(plane, slot), WritingX, y, NowX - 4f, DetailSize, BoardInk.Row, Bold: true, Leading: TitlePitch, Colour: Ink)
            { Height = TitleBox });
            Cell(layers, SlotWords(_before, slot), NowX, y + 2f, CellWidth, Ink);
            Cell(layers, change.Length > 0 ? change : "no change", ChangeX, y + 2f, CellWidth, change.Length > 0 ? Ink : Faded);
            Cell(layers, hours[slot] > 0 ? hours[slot].ToString(CultureInfo.InvariantCulture) : string.Empty, HoursX, y + 2f, HoursWidth, Ink, BoardJustify.Right);
            Cell(layers, _spent[slot] > 0 ? CareerWords.Money(_spent[slot]) : string.Empty, CostX, y + 2f, WritingWidth - CostX, Ink, BoardJustify.Right);
        }

        ComposeTotals(state, layers, Sheet.Y + TotalsTop, hours.Sum());
    }

    // The plane after the work: its weight against its capacity with the bar, the work's hours and what the visit paid.
    private void ComposeTotals(CareerState state, BoardLayers layers, float y, int hours)
    {
        var bill = HangarEconomy.Price(state.Planes[Plane].Build);
        bool over = bill.Total.Weight > bill.Capacity;
        Write(layers, "WEIGHT", WritingX, y, NowX, DetailSize, bold: true, Faded);
        Cell(layers, string.Format(CultureInfo.InvariantCulture, "{0:N0} of {1:N0} lb", bill.Total.Weight, bill.Capacity), NowX, y + 2f, CellWidth * 2f, over ? Alarm : Ink);
        float load = bill.Capacity > 0 ? Math.Clamp(bill.Total.Weight / (float)bill.Capacity, 0f, 1f) : 0f;
        layers.Fills.Add(new BoardFill(WritingX + NowX, y + TotalPitch + 1f, (WritingWidth - NowX) * load, 4f, over ? Alarm.R : Ink.R, over ? Alarm.G : Ink.G, over ? Alarm.B : Ink.B));
        layers.Fills.Add(new BoardFill(WritingX + NowX, y + TotalPitch + 1f, WritingWidth - NowX, 4f, Faded.R, Faded.G, Faded.B, Border: true));
        Write(layers, "WORK", WritingX, y + (1.6f * TotalPitch), NowX, DetailSize, bold: true, Faded);
        Cell(layers, hours > 0 ? string.Format(CultureInfo.InvariantCulture, "{0} hours in the shop", hours) : "None", NowX, y + (1.6f * TotalPitch) + 1f, WritingWidth - NowX, Ink);
        Write(layers, "COST", WritingX, y + (2.6f * TotalPitch), NowX, DetailSize, bold: true, Faded);
        Cell(layers, CareerWords.Money(_spent.Sum()), NowX, y + (2.6f * TotalPitch) + 1f, WritingWidth - NowX, Ink);
    }

    // The parts sheet: the slot's choices, the fitted one washed, each with its stock and the plane's weight after it. The
    // focused part's description stands at the foot.
    private void ComposeParts(CareerState state, BoardLayers layers, int focused)
    {
        var choices = Choices(state);
        CareerClipboard<RefitSheet>.Heading(layers, SlotName(state.Planes[Plane], _clip.Subject).ToUpperInvariant(), "From the hold");
        foreach (int i in _parts.Shown(choices.Count, PickPitch))
        {
            float y = _parts.Y(i, PickPitch);
            if (i == 0)
            {
                layers.Fills.Add(new BoardFill(WritingX - 4f, y - 2f, WritingWidth + 8f, PickPitch - 2f, 255, 255, 255, 0.35f));
            }

            Write(layers, choices[i].Name, WritingX + 2f, y + 2f, WritingWidth - 4f, RowSize, bold: true);
            Write(layers, choices[i].Facts, WritingX + 2f, y + 20f, WritingWidth - 4f, DetailSize, bold: false, Faded);
        }

        _parts.ComposeBar(layers, choices.Count, PickPitch);
        if (focused < choices.Count)
        {
            ComposeDescription(layers, choices[focused].Info);
        }
    }

    // The armour sheet: each zone's and wing's presses as the visit found them and now, then each kind's hours and cost.
    private void ComposeArmour(CareerState state, BoardLayers layers)
    {
        var plane = state.Planes[Plane];
        CareerClipboard<RefitSheet>.Heading(layers, "ARMOUR AND HARDPOINTS", string.Empty);
        float head = CareerClipboard<RefitSheet>.ListTop;
        Cell(layers, "WAS", WasX, head, WasWidth, Faded, BoardJustify.Right);
        Cell(layers, "NOW", ArmourStepper + Button + 2f, head, ValueWidth, Faded, BoardJustify.Center);
        for (int row = 0; row < ArmourRows; row++)
        {
            float y = StepY(row);
            int was, now;
            string? note = null;
            if (row < ArmourZones.Length)
            {
                var zone = ArmourZones[row];
                (was, now) = (_before.ZoneCapacity(zone), plane.ZoneCapacity(zone));
                note = plane.ZoneDamage(zone) > 0 ? string.Format(CultureInfo.InvariantCulture, "{0} units damaged stay on", plane.ZoneDamage(zone)) : null;
            }
            else
            {
                bool left = row == ArmourZones.Length;
                (was, now) = left ? (_before.Build.LeftHardpoints, plane.Build.LeftHardpoints) : (_before.Build.RightHardpoints, plane.Build.RightHardpoints);
            }

            Write(layers, ArmourNames[row], WritingX, y + 1f, NameWidth, DetailSize, bold: true);
            if (note != null)
            {
                Cell(layers, note, 0f, y + 17f, ArmourStepper - 4f, Faded);
            }

            Cell(layers, was.ToString(CultureInfo.InvariantCulture), WasX, y + 3f, WasWidth, Faded, BoardJustify.Right);
            Cell(layers, now.ToString(CultureInfo.InvariantCulture), ArmourStepper + Button + 2f, y + 3f, ValueWidth, now != was ? Ink : Faded, BoardJustify.Center);
        }

        var hours = Hours(state);
        float foot = StepY(ArmourRows) + 4f;
        var prices = (Armour: state.Market.BuyPrice(HangarEconomy.ArmourStepCost), Hardpoint: state.Market.BuyPrice(HangarEconomy.HardpointCost));
        foreach (var (words, price, slots) in new[] { ("Armour", prices.Armour, new[] { ArmourSlot }), ("Hardpoints", prices.Hardpoint, new[] { LeftSlot, RightSlot }) })
        {
            Write(layers, string.Format(CultureInfo.InvariantCulture, "{0} at {1} each: {2} hours, {3} paid", words, CareerWords.Money(price), slots.Sum(s => hours[s]),
                CareerWords.Money(slots.Sum(s => _spent[s]))), WritingX, foot, WritingWidth, DetailSize, bold: false);
            foot += TotalPitch;
        }

        ComposeTotals(state, layers, foot + 8f, hours.Sum());
    }

    // The paint sheet: the pattern, each colour's swatch and shade, and the three decals, each between its steps.
    private void ComposePaint(CareerState state, BoardLayers layers)
    {
        var build = state.Planes[Plane].Build;
        var tables = HangarPaintTables.Default;
        CareerClipboard<RefitSheet>.Heading(layers, "PAINT", "No work hours");
        Write(layers, "PATTERN", WritingX, StepY(0) + 2f, FirstStepper - 4f, DetailSize, bold: true);
        Cell(layers, PatternWords(_chrome.Host.MenuStrings, build.PaintPattern), FirstStepper + Button + 2f, StepY(0) + 3f, SecondStepper - FirstStepper + ValueWidth, Ink,
            BoardJustify.Center);
        for (int slot = 0; slot < HangarPaintTables.Slots; slot++)
        {
            float y = StepY(slot + 1);
            Write(layers, "COLOUR " + (slot + 1).ToString(CultureInfo.InvariantCulture), WritingX, y + 2f, FirstStepper - 4f, DetailSize, bold: true);
            // The colour's swatch in its default shade and the shade's in itself, as the original's two pickers draw them.
            int colour = build.PaintColours[slot];
            Swatch(layers, FirstStepper, y, tables.Resolve(colour, tables.DefaultShadeFor(colour)));
            Swatch(layers, SecondStepper, y, tables.Resolve(colour, build.PaintShades[slot]));
        }

        var sheet = new BoardArt(BoardArtLibrary.Ui, DecalArt, HangarPaintTables.DecalCount);
        int[] decals = { build.NoseDecal, build.TailDecal, build.WingDecal };
        for (int k = 0; k < decals.Length; k++)
        {
            float y = StepY(k + 4), x = WritingX + FirstStepper + Button + 2f;
            Write(layers, DecalNames[k].ToUpperInvariant(), WritingX, y + 2f, FirstStepper - 4f, DetailSize, bold: true);
            if (decals[k] < 0)
            {
                Cell(layers, "Stock", FirstStepper + Button + 2f, y + 2f, ValueWidth, Ink, BoardJustify.Center);
                continue;
            }

            layers.Pictures.Add(new BoardPicture(sheet, x + 4f, y + ((ButtonHeight - DecalTile) / 2f), decals[k], Width: DecalTile, Height: DecalTile));
            Cell(layers, decals[k].ToString(CultureInfo.InvariantCulture), FirstStepper + Button + DecalTile + 8f, y + 2f, ValueWidth - DecalTile - 8f, Ink, BoardJustify.Center);
        }
    }
}
