using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Display;
using CSVM.Flight.Hangar;
using CSVM.Mech3;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using CSVM.Utils;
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

    /// <summary>A box on the paint sheet ahead of its control, as the original paint tab's dropdowns. The controls are the
    /// pattern, three colours, three shades, then the nose, tail and wing decals.</summary>
    public const string PaintKeyPrefix = "LB_REFIT_PAINT_";

    /// <summary>An item of the paint box's open list ahead of its place in it.</summary>
    public const string ItemKeyPrefix = "LB_REFIT_ITEM_";

    /// <summary>The plaques: the work order's two, a lifted sheet's way back and the paint's APPLY TO GANG.</summary>
    public const string BookKey = "LB_REFIT_BOOK";

    public const string ScrapKey = "LB_REFIT_SCRAP";

    public const string BackKey = "LB_REFIT_BACK";

    public const string GangKey = "LB_REFIT_GANG";

    public const string EditKey = "LB_REFIT_EDIT";

    /// <summary>The paint sheet's controls and the armour sheet's rows.</summary>
    internal const int PaintControls = 10;
    internal const int ArmourRows = 5;

    // The decal sheet the original hangar's paint tab tiles its picker from, a frame a decal. It is the shipped
    // LAYOUT.CSV's PT_P_DECALS art; the test fixture's layout spells it PH_Decals.tga.
    internal const string DecalArt = "PX_P_Decals.tga";

    // The armour sheet's stepper buttons and the value between them.
    private const float Button = 22f;
    private const float ValueWidth = 64f;

    // The paint sheet as the original paint tab lays it out, from the sheet's top. The pattern box stands under its
    // heading, then three rows of colour and shade boxes, the three decal tiles and the paint's description. A box keeps
    // its drop arrow's room at its right.
    private const float PatternHead = 42f;
    private const float PatternBoxY = 62f;
    private const float BoxHeight = 20f;
    private const float BoxIndent = 24f;
    private const float ColourHead = 92f;
    private const float ColourTop = 114f;
    private const float ColourPitch = 28f;
    private const float ColourWidth = 150f;
    private const float ShadeX = 220f;
    private const float ShadeWidth = 104f;
    private const float DecalHead = 200f;
    private const float DecalLabel = 220f;
    private const float DecalTop = 236f;
    private const float DecalHeight = 80f;
    private const float DecalPicture = 64f;
    private const float AboutTop = 330f;
    private const float ArrowRoom = 16f;

    // An open list's item pitch, and the decal grid's columns: all fifty tiles at once.
    private const float PatternPitch = 16f;
    private const float SwatchPitch = 13f;
    private const int DecalColumns = 10;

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

    // The armour sheet's columns: each row's name, what the visit found and its stepper.
    private const float NameWidth = 124f;
    private const float WasX = 126f;
    private const float WasWidth = 30f;
    private const float ArmourStepper = 170f;
    private static readonly ArmourZone[] ArmourZones = { ArmourZone.Nose, ArmourZone.LeftWing, ArmourZone.Tail };

    // A pad's walk over the paint boxes in reading order: the pattern, each colour then its shade, the decals.
    private static readonly int[] PaintWalk = { 0, 1, 4, 2, 5, 3, 6, 7, 8, 9 };

    private readonly CareerFeature _career;
    private readonly CareerLogbookChrome _chrome;
    private readonly CareerClipboard<RefitSheet> _clip;

    // The career as the visit found it, which SCRAP IT puts back, and the plane in it, which the hours count from.
    private readonly string _entry;
    private readonly PlaneInstance _before;

    // The open pattern list under its box, which scrolls once the paint jobs pass the sheet's foot.
    private readonly CareerLogbookChrome.Scroll _paints;

    // What each slot's picks have paid, the last refusal, the name box's draft and whether the gang took the paint.
    private readonly int[] _spent = new int[Slots];
    private string? _refusal;
    private string? _name;
    private bool _ganged;

    // The paint box whose list is open, or none.
    private int? _open;

    // The parts sheet's list, which stops above the description strip.
    private CareerLogbookChrome.Scroll _parts;

    /// <summary>A visit to gang plane <paramref name="plane"/> of <paramref name="career"/>'s open career, as it stands now.</summary>
    public CareerRefitPage(CareerFeature career, CareerLogbookChrome chrome, int plane)
    {
        _career = career ?? throw new ArgumentNullException(nameof(career));
        _chrome = chrome ?? throw new ArgumentNullException(nameof(chrome));
        _clip = new("LB_REFIT_LIST", chrome);
        _parts = PartsList();
        var box = PaintBox(0);
        _paints = new(_chrome, "LB_REFIT_PAINTS", box.X, box.Width, box.Y + box.Height, CareerClipboard<RefitSheet>.ListFoot);
        _entry = career.OpenRefit() ?? throw new InvalidOperationException("A refit needs an open career.");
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

    /// <summary>Whether the career differs from the one the visit found: work SCRAP IT would undo.</summary>
    public bool Changed => _career.Snapshot() != _entry;

    /// <summary>The sheet showing.</summary>
    internal RefitSheet Showing => _clip.Showing;

    private static string[] DecalNames => new[] { Lines.Text("career_refit.nose_zone"), Lines.Text("career_refit.tail_zone"), Lines.Text("career_refit.wing") };

    private static string[] ArmourNames => new[] { Lines.Text("career_refit.nose_zone"), Lines.Text("career_refit.wings_both"), Lines.Text("career_refit.tail_zone"), Lines.Text("career_refit.left_hardpoints_row"), Lines.Text("career_refit.right_hardpoints_row") };

    private static string[] SlotNames => new[] { Lines.Text("career_refit.engine_slot"), Lines.Text("career_refit.gun_slot_1"), Lines.Text("career_refit.gun_slot_2"), Lines.Text("career_refit.gun_slot_3"), Lines.Text("career_refit.gun_slot_4"), Lines.Text("career_refit.armour_slot"), Lines.Text("career_refit.hardpoints_l"), Lines.Text("career_refit.hardpoints_r"), Lines.Text("career_refit.paint") };

    private static string NameTaken => Lines.Text("career_refit.another_plane_carries_that");

    private static string NameBlank => Lines.Text("career_refit.name_the_plane");


    // The sheets' writing on the clipboard.
    private static (float X, float Y, float Width, float Height) Sheet => CareerClipboard<RefitSheet>.Sheet;

    private static float WritingX => CareerClipboard<RefitSheet>.WritingX;

    private static float WritingWidth => CareerClipboard<RefitSheet>.WritingWidth;

    // The paint sheet's decal columns, and a cell of the decal grid.
    private static float DecalColumn => WritingWidth / 3f;

    private static float DecalCell => WritingWidth / DecalColumns;

    /// <summary>Work order slot <paramref name="slot"/>'s row key.</summary>
    public static string SlotKey(int slot) => SlotKeyPrefix + slot.ToString(CultureInfo.InvariantCulture);

    /// <summary>The armour sheet's press on row <paramref name="row"/>, more or less.</summary>
    public static string StepKey(int row, bool more) => StepKeyPrefix + ((2 * row) + (more ? 1 : 0)).ToString(CultureInfo.InvariantCulture);

    /// <summary>The paint sheet's box for control <paramref name="control"/>.</summary>
    public static string PaintKey(int control) => PaintKeyPrefix + control.ToString(CultureInfo.InvariantCulture);

    /// <summary>Item <paramref name="item"/> of the open paint list.</summary>
    public static string ItemKey(int item) => ItemKeyPrefix + item.ToString(CultureInfo.InvariantCulture);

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

                rows.Add(CareerClipboard<RefitSheet>.Plaque(BookKey, Lines.Text("career_refit.book_the_work"), 0, 2, true));
                rows.Add(CareerClipboard<RefitSheet>.Plaque(ScrapKey, Lines.Text("career_refit.scrap_it_caps"), 1, 2, true));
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
                if (_open is { } open)
                {
                    // An open list stands alone, as the paint tab's does, until a pick or Back closes it.
                    int count = PaintList(state.Planes[Plane].Build, open).Count;
                    foreach (int i in ItemsShown(open, count))
                    {
                        var cell = ItemCell(open, count, i);
                        rows.Add(new OriginalRow(ItemKey(i), string.Empty, OriginalRowKind.ListRow, cell.X, cell.Y, cell.Width, cell.Height, true, 0, null));
                    }

                    return;
                }

                for (int at = 0; at < PaintWalk.Length; at++)
                {
                    var box = PaintBox(PaintWalk[at]);
                    rows.Add(new OriginalRow(PaintKey(PaintWalk[at]), string.Empty, OriginalRowKind.Dropdown, box.X, box.Y, box.Width, box.Height, true, 0, null)
                    {
                        UpTo = at > 0 ? PaintKey(PaintWalk[at - 1]) : null,
                        DownTo = at + 1 < PaintWalk.Length ? PaintKey(PaintWalk[at + 1]) : Edits(state.Planes[Plane].Build) ? EditKey : BackKey,
                    });
                }

                break;
        }

        bool paint = _clip.Showing == RefitSheet.Paint;
        if (paint && Edits(state.Planes[Plane].Build))
        {
            // On the sheet's empty foot: a third plaque under the board leaves the others' words no room.
            var plaque = CareerClipboard<RefitSheet>.Plaque(EditKey, Lines.Text("paint.edit_caps"), 2, 3, true);
            rows.Add(plaque with
            {
                X = WritingX + WritingWidth - plaque.Width,
                Y = Sheet.Y + Sheet.Height - plaque.Height - 4f,
                UpTo = PaintKey(PaintWalk[^1]),
                DownTo = BackKey,
            });
        }

        rows.Add(CareerClipboard<RefitSheet>.Plaque(BackKey, Lines.Text("career_refit.back_to_the_work"), 0, paint ? 2 : 1, true));
        if (paint)
        {
            // Greyed once applied, live again after the next paint change.
            rows.Add(CareerClipboard<RefitSheet>.Plaque(GangKey, Lines.Text("career_refit.apply_to_gang"), 1, 2, state.Planes.Count > 1 && !_ganged));
        }
    }

    /// <summary>The parts sheet's list and the open pattern list for the shell's wheel and walk.</summary>
    public void Lists(List<OriginalList> lists)
    {
        ArgumentNullException.ThrowIfNull(lists);
        if (_clip.Showing == RefitSheet.Parts && _career.Current is { } state)
        {
            lists.Add(_parts.List(Choices(state).Count, PickPitch));
        }
        else if (_clip.Showing == RefitSheet.Paint && _open == 0 && _career.Current is { } painted)
        {
            lists.Add(_paints.List(PaintList(painted.Planes[Plane].Build, 0).Count, PatternPitch));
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
                Book();
                return true;
            case ScrapKey:
                Scrap();
                return true;
            case BackKey:
                Drop();
                return false;
            case GangKey:
                _ganged = _career.PaintGang(Plane);
                return false;
            case EditKey:
                EditPaint(state.Planes[Plane].Build);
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
        else if (OriginalWidgets.Indexed(row.Key, PaintKeyPrefix) is { } paint && paint < PaintControls)
        {
            // A box opens its list, the cursor on the pick standing.
            _open = paint;
            var (count, current, _) = PaintList(state.Planes[Plane].Build, paint);
            current = Math.Max(0, current);
            if (paint == 0)
            {
                _paints.Reveal(current, count, PatternPitch);
            }

            _chrome.Host.FocusKey(ItemKey(current));
        }
        else if (OriginalWidgets.Indexed(row.Key, ItemKeyPrefix) is { } item && _open is { } open)
        {
            Pick(open, item);
            CloseList();
        }

        return false;
    }

    /// <summary>Left and right on a paint box step its pick to the next or the one before, wrapping, as on the paint tab.</summary>
    public bool StepSideways(IReadOnlyList<OriginalRow> rows, int focus, int direction)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (_clip.Showing != RefitSheet.Paint || _open != null || focus < 0 || focus >= rows.Count || direction == 0
            || OriginalWidgets.Indexed(rows[focus].Key, PaintKeyPrefix) is not { } control || _career.Current is not { } state)
        {
            return false;
        }

        var (count, current, _) = PaintList(state.Planes[Plane].Build, control);
        Pick(control, current < 0 ? (direction > 0 ? 0 : count - 1) : Wrap(current + Math.Sign(direction), count));
        return true;
    }

    /// <summary>A click on no row closes an open paint list. True when it did.</summary>
    public bool ClickOff()
    {
        if (_open == null)
        {
            return false;
        }

        CloseList();
        return true;
    }

    /// <summary>Keeps the visit's work, BOOK THE WORK's press. The parts are fitted and saved already; the work to fit them
    /// grounds the plane until done.</summary>
    public void Book() => _career.CommitRefit(Plane, _entry);

    /// <summary>Back closes an open paint list or drops a lifted sheet onto the work order, else puts the career back as
    /// SCRAP IT does. True once the visit is over.</summary>
    public bool Back()
    {
        if (ClickOff())
        {
            return false;
        }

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

        // An open paint list is a page of its own over the writing, since a board draws its fills under its words.
        BoardLayers? list = null;
        if (_clip.Showing == RefitSheet.Paint && _open is { } open)
        {
            list = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
            ComposeList(list, state.Planes[Plane].Build, open);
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
                // A paint box's own frame would hide the mark, so it stands clear of it.
                var row = rows[i];
                _chrome.ComposeFocus(row.Kind == OriginalRowKind.Dropdown ? row with { X = row.X - 3f, Y = row.Y - 3f, Width = row.Width + 6f, Height = row.Height + 6f } : row,
                    list ?? writing);
            }
        }

        if (list != null)
        {
            writing.AddPage(list, 0f);
        }

        _clip.Lay(document, writing);
        var column = CareerSortiePage.Document;
        _chrome.Motion.DropDocument(document, (column.X + (column.Width / 2f), column.Y + (column.Height / 2f)));
        layers.AddPage(document, 0f);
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

    // The armour sheet's row's slot: the zones the armour's, each wing's hardpoints its own.
    private static int ArmourRowSlot(int row) => row < 3 ? ArmourSlot : LeftSlot + row - 3;

    // Paint control c's box on the sheet: the pattern's wide, each colour's and shade's in its row, each decal's tile.
    private static (float X, float Y, float Width, float Height) PaintBox(int control) => control switch
    {
        0 => (WritingX + BoxIndent, Sheet.Y + PatternBoxY, WritingWidth - (2f * BoxIndent), BoxHeight),
        <= 3 => (WritingX + BoxIndent, Sheet.Y + ColourTop + ((control - 1) * ColourPitch), ColourWidth, BoxHeight),
        <= 6 => (WritingX + ShadeX, Sheet.Y + ColourTop + ((control - 4) * ColourPitch), ShadeWidth, BoxHeight),
        _ => (WritingX + ((control - 7) * DecalColumn) + 6f, Sheet.Y + DecalTop, DecalColumn - 12f, DecalHeight),
    };

    // A dropdown box in the logbook's ink: the paper, its frame and the drop arrow at its right.
    private static void ComposeBox(BoardLayers layers, (float X, float Y, float Width, float Height) box)
    {
        layers.Fills.Add(new BoardFill(box.X, box.Y, box.Width, box.Height, 255, 252, 240, 0.8f));
        layers.Fills.Add(new BoardFill(box.X, box.Y, box.Width, box.Height, Ink.R, Ink.G, Ink.B, Border: true));
        float x = box.X + box.Width - ArrowRoom + 3f, y = box.Y + (box.Height / 2f) - 2f;
        for (int k = 0; k < 5; k++)
        {
            layers.Strokes.Add(new BoardStroke(x + k, y + k, x + 10f - k, y + k, Ink.R, Ink.G, Ink.B, 1f) { Width = 1f });
        }
    }

    // A faint rule across the writing, between the sheet's groups.
    private static void Rule(BoardLayers layers, float y) =>
        layers.Strokes.Add(new BoardStroke(WritingX, y, WritingX + WritingWidth, y, Faded.R, Faded.G, Faded.B, 0.4f) { Width = 1f });

    // A swatch filling a box or a list's cell short of its arrow's room.
    private static void Swatch(BoardLayers layers, (float X, float Y, float Width, float Height) cell, float room, PaintColour colour) =>
        layers.Fills.Add(new BoardFill(cell.X + 2f, cell.Y + 2f, cell.Width - room - 4f, cell.Height - 4f, colour.R, colour.G, colour.B));

    private static bool Repainted(CustomPlaneDef before, CustomPlaneDef after) =>
        !before.PaintColours.SequenceEqual(after.PaintColours) || !before.PaintShades.SequenceEqual(after.PaintShades)
        || (before.NoseDecal, before.TailDecal, before.WingDecal) != (after.NoseDecal, after.TailDecal, after.WingDecal);

    // A cell's words in the small type, kept to its column and scrolling when longer.
    private static void Cell(BoardLayers layers, string text, float x, float y, float width, BoardTint ink, BoardJustify justify = BoardJustify.Left) =>
        layers.Lines.Add(new BoardLine(text, WritingX + x, y, width, ChromeType.Size(ChromeSize.Note), BoardInk.Row, Justify: justify, Colour: ink) { Marquee = true });

    // A part's description box as the original hangar fills it, two figures a line, then its prose. Both info strings open
    // on the catalogue's price, which a part from the hold does not cost, so that figure is left out. Paint's is free.
    private static void ComposeDescription(BoardLayers layers, HangarInfo info, float top)
    {
        float half = WritingWidth / 2f;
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

    // Paint control c's list as the hangar's paint tab offers it, over HangarFeature's rules. It gives the length, the pick
    // standing and a pick applied to a build. The standing pick is -1 for a pattern the airframe may not wear or a stock decal.
    private (int Count, int Current, Func<CustomPlaneDef, int, bool> Pick) PaintList(CustomPlaneDef build, int control)
    {
        var tables = HangarPaintTables.Default;
        switch (control)
        {
            case 0:
                var paints = Paints(build);
                return (paints.Count, paints.IndexOf(HangarFeature.PaintOf(build)), (b, i) => HangarFeature.SetPaint(b, paints[i]));
            case <= 3:
                return (Math.Max(1, tables.Swatches.Count), build.PaintColours[control - 1], (b, i) => HangarFeature.SetColour(b, control - 1, i));
            case <= 6:
                return (Math.Max(1, tables.ShadeCount(build.PaintColours[control - 4])), build.PaintShades[control - 4],
                    (b, i) => HangarFeature.SetShade(b, control - 4, i));
            default:
                return (HangarPaintTables.DecalCount, HangarFeature.Decal(build, control - 7), (b, i) => HangarFeature.SetDecal(b, control - 7, i));
        }
    }

    // Item i of control c's open list of `count`. The pattern, a colour and a shade drop a column under their box; the
    // decals lay all fifty in a grid across the sheet. A list that would pass the sheet's foot rises to end on it, but
    // the pattern's scrolls.
    private (float X, float Y, float Width, float Height) ItemCell(int control, int count, int i)
    {
        var box = PaintBox(control);
        if (control == 0)
        {
            return (box.X, _paints.Y(i, PatternPitch), box.Width, PatternPitch);
        }

        bool grid = control >= 7;
        float pitch = grid ? DecalCell : SwatchPitch;
        float height = grid ? (count + DecalColumns - 1) / DecalColumns * pitch : count * pitch;
        float top = Math.Min(box.Y + box.Height, CareerClipboard<RefitSheet>.ListFoot - height);
        return grid ? (WritingX + (i % DecalColumns * pitch), top + (i / DecalColumns * pitch), pitch, pitch) : (box.X, top + (i * pitch), box.Width, pitch);
    }

    private IEnumerable<int> ItemsShown(int control, int count) =>
        control == 0 ? _paints.Shown(count, PatternPitch) : Enumerable.Range(0, count);

    // A co-op guest is offered no paint job: the host takes its paint as a pattern index alone.
    private List<PaintChoice> Paints(CustomPlaneDef build) => HangarFeature.PaintPicks(build, PaintJobs.Current)
        .Where(p => p.Job == null || !_career.Following).ToList();

    private CareerLogbookChrome.Scroll PartsList() =>
        new(_chrome, "LB_REFIT_LIST", WritingX, WritingWidth, CareerClipboard<RefitSheet>.ListTop, Sheet.Y + DescTop - 4f);

    // A slot's words as the work order writes them: the part, the armour of each zone, the hardpoints or the paint.
    private string SlotWords(PlaneInstance plane, int slot) => slot switch
    {
        EngineSlot => plane.Build.Engine == CustomPlaneDef.EngineNone ? Lines.Text("career.none")
            : CareerWords.EngineName(EngineStock.Of(plane.Build.Airframe, plane.Build.Engine, plane.DamagedParts.HasFlag(PlaneParts.Engine))),
        <= 4 => plane.Build.Guns[slot - 1].IsEmpty ? Lines.Text("career.none") : CareerHangarContent.ShortGunWords(plane, slot - 1),
        ArmourSlot => Lines.Format("career_refit.armour_short", plane.ZoneCapacity(ArmourZone.Nose), plane.ZoneCapacity(ArmourZone.LeftWing), plane.ZoneCapacity(ArmourZone.Tail)),
        LeftSlot => plane.Build.LeftHardpoints.ToString(CultureInfo.InvariantCulture),
        RightSlot => plane.Build.RightHardpoints.ToString(CultureInfo.InvariantCulture),
        _ => HangarFeature.PaintLabel(_chrome.Host.MenuStrings, HangarFeature.PaintOf(plane.Build)),
    };

    // A slot's name: a gun slot by the airframe's own title for it, as the original hangar's GUNS tab heads it.
    private string SlotName(PlaneInstance plane, int slot) => slot is >= 1 and <= 4
        ? _chrome.Host.MenuStrings.Text(HangarEconomy.StatsFor(plane.Build).SlotTitle(slot - 1), SlotNames[slot])
        : SlotNames[slot];

    // The change a slot's row names, or none: the new words, or the paint recoloured on its own pattern.
    private string ChangeWords(PlaneInstance plane, int slot)
    {
        string was = SlotWords(_before, slot), now = SlotWords(plane, slot);
        return was != now ? now : slot == PaintSlot && Repainted(_before.Build, plane.Build) ? Lines.Text("career_refit.recoloured") : string.Empty;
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
            return Lines.Format("career_refit.plane_of_lb", bill.Total.Weight, bill.Capacity);
        }

        var list = new List<(string, string, HangarInfo, Func<CareerFeature, bool>)>();
        if (_clip.Subject == EngineSlot)
        {
            foreach (var (engine, i) in state.Workshop.EngineChoices(Plane).Select((e, i) => (e, i)))
            {
                int id = engine?.Id ?? CustomPlaneDef.EngineNone;
                string facts = Weight(b => b.Engine = id);
                list.Add((engine is { } e ? CareerWords.EngineName(e) : Lines.Text("career_refit.no_engine"),
                    i == 0 ? Lines.Format("career_refit.fitted_now", facts) : engine is { } held ? Lines.Format("career_refit.in_the_hold", state.Hold.EnginesOf(held), facts) : Lines.Format("career_refit.off_to_the_hold", facts),
                    HangarDescriptions.Engine(strings, plane.Build.Airframe, id), c => c.FitEngine(Plane, engine)));
            }

            return list;
        }

        int slot = _clip.Subject - 1;
        var stats = HangarEconomy.StatsFor(plane.Build);
        foreach (var ((gun, damaged), i) in state.Workshop.GunChoices(Plane, slot).Select((g, i) => (g, i)))
        {
            string facts = Weight(b => b.Guns[slot] = gun);
            string name = gun.Calibre is not { } calibre ? Lines.Text("career_refit.no_gun")
                : gun.Twin ? Lines.Format("career_refit.twin_gun", CareerWords.GunName(new GunStock(calibre, damaged))) : Lines.Format("career_refit.single_gun", CareerWords.GunName(new GunStock(calibre, damaged)));
            string held = gun.Calibre is { } c ? Lines.Format("career_refit.barrels_in_the_hold", state.Hold.GunsOf(new GunStock(c, damaged)), facts) : Lines.Format("career_refit.off_to_the_hold", facts);
            list.Add((name, i == 0 ? Lines.Format("career_refit.fitted_now", facts) : held, HangarDescriptions.Gun(strings, stats, gun, slot), f => f.FitGun(Plane, slot, gun, damaged)));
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
            _ => PaintKey(0),
        });
    }

    // Drops a lifted sheet onto the work order, the cursor back on its slot.
    private void Drop()
    {
        int slot = _clip.Subject;
        _clip.Drop();
        (_refusal, _open) = (null, null);
        _chrome.Host.FocusKey(SlotKey(slot));
    }

    // A co-op guest is offered no paint jobs, so none to edit.
    private bool Edits(CustomPlaneDef build) => _career is { PaintEditor: not null, Following: false } && PaintVisit.Takes(build);

    private void EditPaint(CustomPlaneDef build) => _career.PaintEditor?.Invoke(PaintVisit.Of(build, job =>
    {
        if (job != null && _career.Repaint(Plane, b => HangarFeature.SetPaint(b, new PaintChoice(CustomPlaneDef.StockPattern, job))))
        {
            _ganged = false;
        }
    }));

    // Item `item` of paint control c's list through the career. A change makes APPLY TO GANG live again.
    private void Pick(int control, int item)
    {
        _refusal = null;
        if (_career.Repaint(Plane, b => item >= 0 && item < PaintList(b, control).Count && PaintList(b, control).Pick(b, item)))
        {
            _ganged = false;
        }
    }

    // Closes the open paint list, the cursor back on its box.
    private void CloseList()
    {
        if (_open is { } open)
        {
            _open = null;
            _chrome.Host.FocusKey(PaintKey(open));
        }
    }

    // The work order: its heading and the cash, the name box, each slot's row and the totals of the plane after the work.
    private void ComposeWorkOrder(CareerState state, BoardLayers layers)
    {
        var plane = state.Planes[Plane];
        CareerClipboard<RefitSheet>.Heading(layers, Lines.Text("career_refit.work_order"), Lines.Format("career.cash", CareerWords.Money(state.Ledger.Cash)));
        float nameY = Sheet.Y + NameTop;
        Write(layers, Lines.Text("career_refit.name"), WritingX, BoardLine.InkCentredTop(nameY, NameHeight, DetailSize), NameLabel, DetailSize, bold: true, Faded);
        float boxX = WritingX + NameLabel, boxWidth = WritingWidth - NameLabel;
        layers.Fills.Add(new BoardFill(boxX, nameY, boxWidth, NameHeight, 255, 252, 240, 0.8f));
        layers.Fills.Add(new BoardFill(boxX, nameY, boxWidth, NameHeight, Faded.R, Faded.G, Faded.B, Border: true));
        layers.Lines.Add(new BoardLine(NameText(state), boxX + 4f, BoardLine.InkCentredTop(nameY, NameHeight, RowSize), boxWidth - 8f, RowSize, BoardInk.Row,
            Caret: CapturingText ? new BoardCaret(Ink.R, Ink.G, Ink.B, 1.5f, RowSize) : null, Bold: true, Colour: Ink)
        { KeepEnd = true });

        float head = Sheet.Y + HeadTop;
        Cell(layers, Lines.Text("career_refit.slot"), 0f, head, NowX, Faded);
        Cell(layers, Lines.Text("career_refit.fitted_now_caps"), NowX, head, CellWidth, Faded);
        Cell(layers, Lines.Text("career_refit.change_to"), ChangeX, head, CellWidth, Faded);
        Cell(layers, Lines.Text("career_refit.hrs"), HoursX, head, HoursWidth, Faded, BoardJustify.Right);
        Cell(layers, Lines.Text("career_refit.cost"), CostX, head, WritingWidth - CostX, Faded, BoardJustify.Right);
        var hours = Hours(state);
        for (int slot = 0; slot < Slots; slot++)
        {
            float y = RowY(slot) + 1f;
            string change = ChangeWords(plane, slot);
            layers.Strokes.Add(new BoardStroke(WritingX, RowY(slot) - 2f, WritingX + WritingWidth, RowY(slot) - 2f, Faded.R, Faded.G, Faded.B, 0.4f) { Width = 1f });
            layers.Lines.Add(new BoardLine(SlotName(plane, slot), WritingX, y, NowX - 4f, DetailSize, BoardInk.Row, Bold: true, Leading: TitlePitch, Colour: Ink)
            { Height = TitleBox });
            Cell(layers, SlotWords(_before, slot), NowX, y + 2f, CellWidth, Ink);
            Cell(layers, change.Length > 0 ? change : Lines.Text("career_refit.no_change"), ChangeX, y + 2f, CellWidth, change.Length > 0 ? Ink : Faded);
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
        Write(layers, Lines.Text("career_refit.weight"), WritingX, y, NowX, DetailSize, bold: true, Faded);
        Cell(layers, Lines.Format("career_refit.weight_of", bill.Total.Weight, bill.Capacity), NowX, y + 2f, CellWidth * 2f, over ? Alarm : Ink);
        float load = bill.Capacity > 0 ? Math.Clamp(bill.Total.Weight / (float)bill.Capacity, 0f, 1f) : 0f;
        layers.Fills.Add(new BoardFill(WritingX + NowX, y + TotalPitch + 1f, (WritingWidth - NowX) * load, 4f, over ? Alarm.R : Ink.R, over ? Alarm.G : Ink.G, over ? Alarm.B : Ink.B));
        layers.Fills.Add(new BoardFill(WritingX + NowX, y + TotalPitch + 1f, WritingWidth - NowX, 4f, Faded.R, Faded.G, Faded.B, Border: true));
        Write(layers, Lines.Text("career_refit.work"), WritingX, y + (1.6f * TotalPitch), NowX, DetailSize, bold: true, Faded);
        Cell(layers, hours > 0 ? Lines.Format("career_refit.hours_in_the_shop", hours) : Lines.Text("career.none"), NowX, y + (1.6f * TotalPitch) + 1f, WritingWidth - NowX, Ink);
        Write(layers, Lines.Text("career_refit.cost"), WritingX, y + (2.6f * TotalPitch), NowX, DetailSize, bold: true, Faded);
        Cell(layers, CareerWords.Money(_spent.Sum()), NowX, y + (2.6f * TotalPitch) + 1f, WritingWidth - NowX, Ink);
    }

    // The parts sheet: the slot's choices, the fitted one washed, each with its stock and the plane's weight after it. The
    // focused part's description stands at the foot.
    private void ComposeParts(CareerState state, BoardLayers layers, int focused)
    {
        var choices = Choices(state);
        CareerClipboard<RefitSheet>.Heading(layers, SlotName(state.Planes[Plane], _clip.Subject).ToUpperInvariant(), Lines.Text("career_refit.from_the_hold"));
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
            ComposeDescription(layers, choices[focused].Info, Sheet.Y + DescTop);
        }
    }

    // The armour sheet: each zone's and wing's presses as the visit found them and now, then each kind's hours and cost.
    private void ComposeArmour(CareerState state, BoardLayers layers)
    {
        var plane = state.Planes[Plane];
        CareerClipboard<RefitSheet>.Heading(layers, Lines.Text("career_refit.armour_and_hardpoints"), string.Empty);
        float head = CareerClipboard<RefitSheet>.ListTop;
        Cell(layers, Lines.Text("career_refit.was"), WasX, head, WasWidth, Faded, BoardJustify.Right);
        Cell(layers, Lines.Text("career_refit.now"), ArmourStepper + Button + 2f, head, ValueWidth, Faded, BoardJustify.Center);
        for (int row = 0; row < ArmourRows; row++)
        {
            float y = StepY(row);
            int was, now;
            string? note = null;
            if (row < ArmourZones.Length)
            {
                var zone = ArmourZones[row];
                (was, now) = (_before.ZoneCapacity(zone), plane.ZoneCapacity(zone));
                note = plane.ZoneDamage(zone) > 0 ? Lines.Format("career_refit.units_damaged_stay_on", plane.ZoneDamage(zone)) : null;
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
        foreach (var (words, price, slots) in new[] { (Lines.Text("career_refit.armour_slot"), prices.Armour, new[] { ArmourSlot }), (Lines.Text("career_refit.hardpoints"), prices.Hardpoint, new[] { LeftSlot, RightSlot }) })
        {
            Write(layers, Lines.Format("career_refit.at_each_hours_paid", words, CareerWords.Money(price), slots.Sum(s => hours[s]), CareerWords.Money(slots.Sum(s => _spent[s]))), WritingX, foot, WritingWidth, DetailSize, bold: false);
            foot += TotalPitch;
        }

        ComposeTotals(state, layers, foot + 8f, hours.Sum());
    }

    // The paint sheet as the original paint tab: the pattern's box, the colours' and shades' swatch boxes, the decal tiles
    // and the paint's description. An open list lies over them.
    private void ComposePaint(CareerState state, BoardLayers layers)
    {
        var build = state.Planes[Plane].Build;
        var tables = HangarPaintTables.Default;
        CareerClipboard<RefitSheet>.Heading(layers, Lines.Text("career_refit.paint_caps"), Lines.Text("career_refit.no_work_hours"));
        Write(layers, Lines.Text("career_refit.pattern"), WritingX, Sheet.Y + PatternHead, WritingWidth, RowSize, bold: true);
        var pattern = PaintBox(0);
        ComposeBox(layers, pattern);
        Cell(layers, HangarFeature.PaintLabel(_chrome.Host.MenuStrings, HangarFeature.PaintOf(build)), pattern.X - WritingX + 4f, pattern.Y + 3f, pattern.Width - ArrowRoom - 6f, Ink);
        Rule(layers, Sheet.Y + ColourHead - 4f);
        Write(layers, Lines.Text("career_refit.colour"), WritingX, Sheet.Y + ColourHead, ShadeX, RowSize, bold: true);
        Write(layers, Lines.Text("career_refit.shade"), WritingX + ShadeX, Sheet.Y + ColourHead, ShadeWidth, RowSize, bold: true);
        for (int slot = 0; slot < HangarPaintTables.Slots; slot++)
        {
            // The colour's swatch in its default shade and the shade's in itself, as the original's two pickers draw them.
            int colour = build.PaintColours[slot];
            var (colourBox, shadeBox) = (PaintBox(slot + 1), PaintBox(slot + 4));
            ComposeBox(layers, colourBox);
            Swatch(layers, colourBox, ArrowRoom, tables.Resolve(colour, tables.DefaultShadeFor(colour)));
            ComposeBox(layers, shadeBox);
            Swatch(layers, shadeBox, ArrowRoom, tables.Resolve(colour, build.PaintShades[slot]));
        }

        Rule(layers, Sheet.Y + DecalHead - 4f);
        Write(layers, Lines.Text("career_refit.decal"), WritingX, Sheet.Y + DecalHead, WritingWidth, RowSize, bold: true);
        var sheet = new BoardArt(BoardArtLibrary.Ui, DecalArt, HangarPaintTables.DecalCount);
        for (int k = 0; k < HangarPaintTables.Slots; k++)
        {
            var box = PaintBox(k + 7);
            Write(layers, DecalNames[k], box.X, Sheet.Y + DecalLabel, box.Width, DetailSize, bold: false);
            ComposeBox(layers, box);
            int decal = HangarFeature.Decal(build, k);
            if (decal < 0)
            {
                Cell(layers, Lines.Text("career_refit.stock"), box.X - WritingX, box.Y + ((box.Height - BoxHeight) / 2f) + 3f, box.Width - ArrowRoom, Ink, BoardJustify.Center);
                continue;
            }

            layers.Pictures.Add(new BoardPicture(sheet, box.X + 4f, box.Y + ((box.Height - DecalPicture) / 2f), decal, Width: DecalPicture, Height: DecalPicture));
        }

        Rule(layers, Sheet.Y + AboutTop - 4f);
        ComposeDescription(layers, HangarDescriptions.Paint(_chrome.Host.MenuStrings), Sheet.Y + AboutTop);
    }

    // Paint control c's open list on its paper: each item's swatch, name or tile, the pick standing framed.
    private void ComposeList(BoardLayers layers, CustomPlaneDef build, int control)
    {
        var tables = HangarPaintTables.Default;
        var decals = new BoardArt(BoardArtLibrary.Ui, DecalArt, HangarPaintTables.DecalCount);
        var (count, current, _) = PaintList(build, control);
        var shown = ItemsShown(control, count).ToList();
        var first = ItemCell(control, count, shown[0]);
        var last = ItemCell(control, count, shown[^1]);
        float width = control >= 7 ? WritingWidth : first.Width;
        layers.Fills.Add(new BoardFill(first.X, first.Y, width, last.Y + last.Height - first.Y, 255, 252, 240));
        layers.Fills.Add(new BoardFill(first.X, first.Y, width, last.Y + last.Height - first.Y, Ink.R, Ink.G, Ink.B, Border: true));
        var paints = Paints(build);
        if (control == 0)
        {
            _paints.ComposeBar(layers, count, PatternPitch);
        }

        foreach (int i in shown)
        {
            var cell = ItemCell(control, count, i);
            switch (control)
            {
                case 0:
                    Cell(layers, HangarFeature.PaintLabel(_chrome.Host.MenuStrings, paints[i]), cell.X - WritingX + 4f, cell.Y + 1f, cell.Width - 8f, Ink);
                    break;
                case <= 3:
                    Swatch(layers, cell, 0f, tables.Resolve(i, tables.DefaultShadeFor(i)));
                    break;
                case <= 6:
                    Swatch(layers, cell, 0f, tables.Resolve(build.PaintColours[control - 4], i));
                    break;
                default:
                    layers.Pictures.Add(new BoardPicture(decals, cell.X + 1f, cell.Y + 1f, i, Width: cell.Width - 2f, Height: cell.Height - 2f));
                    break;
            }

            if (i == current)
            {
                layers.Fills.Add(new BoardFill(cell.X, cell.Y, cell.Width, cell.Height, Ink.R, Ink.G, Ink.B, Border: true));
            }
        }
    }
}
