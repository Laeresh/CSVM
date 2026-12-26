using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.UI.Boards;
using CSVM.UI.Hangar;
using CSVM.Utils;

namespace CSVM.UI.Campaign;

/// <summary>
/// The ammo selection screen: four gun-group ammunition picks, eight pylon ordnance picks, a
/// description panel, and ACCEPT/CANCEL LOADOUT. The campaign's flight check and Instant Action
/// open the one screen. What it fits, what each list offers and where a pick goes are its
/// <see cref="IAmmoSource"/>'s. The page owns the rows, the lists and what is drawn. The original's
/// is <c>ORDINANCELAYOUT.SCRIPT</c> (<c>docs/formats/campaign-screens.md</c>, "Ammo selection").
/// </summary>
public sealed class CampaignAmmoPage : ICampaignPage
{
    /// <summary>The gun groups, rows 0 to 3.</summary>
    internal const int GroupRows = 4;

    /// <summary>The pylon fields, rows 4 to 11: four in the left box, then four in the right.</summary>
    internal const int PylonRows = 8;

    // The two commit buttons, after the fields.
    private const int AcceptRow = GroupRows + PylonRows;
    private const int CancelRow = AcceptRow + 1;

    // [@OrdinanceLayout@]'s own geometry as the fallback under each row read, with V3=136, V4=410,
    // DROPWIDTH=148 and [GLOBALVARS]' STDITEMH=15 resolved: the gun captions (OL_T_GunName0..3),
    // the ammunition fields (OL_D_AMMO0..3) fifteen pixels under them, and the rockets in two
    // columns (OL_D_ROCKETS0..3 at V3, OL_D_ROCKETS4..7 at V4).
    private const string Section = CampaignLayout.AmmoSection;
    private const float CaptionX = 142f;
    private const float CaptionY = 105f;
    private const float GroupPitch = 42f;
    private const float LeftColumnX = 136f;
    private const float RightColumnX = 410f;
    private const float AmmoFieldY = 120f;
    private const float RocketFieldY = 320f;
    private const float RocketPitch = 28f;
    private const float DropWidth = 148f;
    private const float ItemHeight = 15f;

    // The two D rows' own trailing counts, GUNS and ROCKETS. Neither list ever outruns its window,
    // which is why the reference screenshot's open rocket list carries no scrollbar.
    private const int AmmoListRows = 5;
    private const int RocketListRows = 12;

    // The caption takes the same face its field's words do, which is what the reference draws.
    private const float CaptionFont = 11f;
    private const float HeadingFont = 15f;

    // OL_T_TITLE. ⚠ Its x is pinned at the measured 138 and drawn left-justified where the row
    // says 132, centred in its 190; the row supplies y and width.
    private const float TitleX = 138f;
    private const float TitleY = 36f;
    private const float TitleWidth = 190f;
    private const float TitleFont = 20f;

    // OL_P_PLANETOPICON and OL_P_PLANEFRTICON, the two aircraft diagrams.
    private const float TopDiagramX = 305f;
    private const float TopDiagramY = 96f;
    private const float FrontDiagramX = 225f;
    private const float FrontDiagramY = 437f;

    // One frame of each diagram sheet, 204x1870 and 245x1100 over their 11 frames: the box a mod
    // plane's own silhouette is fitted into.
    private const float TopDiagramWidth = 204f;
    private const float TopDiagramHeight = 170f;
    private const float FrontDiagramWidth = 245f;
    private const float FrontDiagramHeight = 100f;

    // IDS_OL_AMMO_CAPTION and IDS_OL_ROCKET_CAPTION, the parenthesised notes beside the two panel
    // headings. Both strings own a leading space, and the authored x is where that space starts.
    private const int AmmoCaptionLabel = 1026;
    private const int RocketCaptionLabel = 1027;

    // IDS_OL_AMMODESC_TITLE and IDS_OL_ROCKETDESC_TITLE, the heading over each description pane, at
    // OL_T_AMMODESCTITLE and OL_T_ROCKETDESCTITLE in the column the panes themselves stand in.
    private const int AmmoDescTitleLabel = 1024;
    private const int RocketDescTitleLabel = 1025;
    private const float DescColumnX = 566f;
    private const float AmmoDescTitleY = 76f;
    private const float RocketDescTitleY = 312f;
    private const float DescTitleWidth = 200f;

    // IDS_GUNSHORTNAME, the calibre words the captions carry.
    private const int CalibreLabel = 3320;

    // The greyed marker an empty gun group shows where its calibre would be.
    private const int NoGunLabel = 3315;

    // Both diagram sheets stack one frame per airframe, in the airframe id's own order.
    private const int DiagramFrames = 11;

    // IDS_AMMOSHORTNAME (3360+) fallback text, index 4 the no-gun marker's own row.
    private static readonly string[] AmmoFallback = { "Slug", "Dum-dum", "Armor-piercing", "Explosive", "None" };

    private readonly IAmmoSource _source;
    private readonly CampaignLayout _layout;
    private readonly CampaignCombo[] _fields = new CampaignCombo[AcceptRow];

    // The fit the fields were filled from.
    private AmmoFit? _fit;

    /// <summary>The screen over <paramref name="source"/>'s aeroplane, its fields at
    /// <paramref name="layout"/>'s own rows.</summary>
    public CampaignAmmoPage(IAmmoSource source, CampaignLayout layout)
    {
        _source = source;
        _layout = layout;
        for (int group = 0; group < GroupRows; group++)
        {
            _fields[group] = Field(layout, $"OL_D_AMMO{group}",
                LeftColumnX, AmmoFieldY + (group * GroupPitch), AmmoListRows);
        }

        for (int cell = 0; cell < PylonRows; cell++)
        {
            _fields[GroupRows + cell] = Field(layout, $"OL_D_ROCKETS{cell}",
                cell < 4 ? LeftColumnX : RightColumnX,
                RocketFieldY + (cell % 4 * RocketPitch), RocketListRows);
        }
    }

    /// <inheritdoc/>
    public CampaignScreen Screen => CampaignScreen.Ammo;

    /// <summary>The original screen carries no title of its own; this names it for the board
    /// chrome, which heads every screen (<see cref="CampaignRosterPage"/>'s own reasoning).</summary>
    public string Title => "AMMO SELECTION";

    /// <inheritdoc/>
    public int RowCount => CancelRow + 1;

    /// <inheritdoc/>
    public int OpeningRow => 0;

    /// <inheritdoc/>
    public string Footer => Array.Exists(_fields, combo => combo.Open)
        ? "↑↓  Choose       Enter / A  Take       Esc / B  Close"
        : "↑↓  Choose       ←→  Change       Enter / A  Select       Esc / B  Back";

    /// <inheritdoc/>
    public HangarArt? Art => null;

    /// <inheritdoc/>
    public CampaignTextEntry? TextEntry => null;

    /// <inheritdoc/>
    public IReadOnlyList<BoardStroke> Strokes => Array.Empty<BoardStroke>();

    /// <inheritdoc/>
    public IReadOnlyList<BoardFill> Fills => Array.Empty<BoardFill>();

    /// <inheritdoc/>
    public IReadOnlyList<BoardNote> Notes => Array.Empty<BoardNote>();

    /// <summary>The two aircraft diagrams, each the airframe's own frame of its sheet or a mod
    /// plane's own silhouette, at <c>OL_P_PLANETOPICON</c> and <c>OL_P_PLANEFRTICON</c>.</summary>
    public IReadOnlyList<BoardPicture> Pictures => Fit is not { } fit
        ? Array.Empty<BoardPicture>()
        : new[]
        {
            Diagram(fit, "OL_P_PLANETOPICON", "OL_PlaneDiagramsTop.png", ModArtView.Plan,
                TopDiagramX, TopDiagramY, TopDiagramWidth, TopDiagramHeight),
            Diagram(fit, "OL_P_PLANEFRTICON", "OL_PlaneDiagramsFront.png", ModArtView.HeadOn,
                FrontDiagramX, FrontDiagramY, FrontDiagramWidth, FrontDiagramHeight),
        };

    /// <summary>The screen's own title, the two list headings with their parenthesised notes, a
    /// heading over each description pane, and the plane line. Each gun group has a caption: the
    /// calibre it mounts, or the greyed marker an empty group carries in its place. All at their own
    /// <c>OL_T_*</c> rows, the captions at <c>OL_T_GunName0..3</c>.</summary>
    public IReadOnlyList<BoardLine> Captions
    {
        get
        {
            var layout = _layout;
            var strings = _source.Strings;
            var (_, titleY, titleWidth) = layout.Box(Section, "OL_T_TITLE", TitleX, TitleY, TitleWidth);
            var (ammoX, ammoY, ammoWidth) = layout.Box(Section, "OL_T_AMMOTITLE", LeftColumnX, 74f, 150f);
            var (ammoNoteX, ammoNoteY, ammoNoteWidth) = layout.Box(Section, "OL_T_AMMOCAPTION", 246f, 75f, 200f);
            var (rocketX, rocketY, rocketWidth) = layout.Box(Section, "OL_T_ROCKETTITLE", LeftColumnX, 290f, 200f);
            var (rocketNoteX, rocketNoteY, rocketNoteWidth) = layout.Box(Section, "OL_T_ROCKETCAPTION", 214f, 291f, 200f);
            var (ammoDescX, ammoDescY, ammoDescWidth) =
                layout.Box(Section, "OL_T_AMMODESCTITLE", DescColumnX, AmmoDescTitleY, DescTitleWidth);
            var (rocketDescX, rocketDescY, rocketDescWidth) =
                layout.Box(Section, "OL_T_ROCKETDESCTITLE", DescColumnX, RocketDescTitleY, DescTitleWidth);
            var lines = new List<BoardLine>
            {
                new(strings.Word(1021, "AMMO SELECTION"), TitleX, titleY, titleWidth, TitleFont, BoardInk.Heading),
                new(strings.Word(1022, "AMMUNITION"), ammoX, ammoY, ammoWidth, HeadingFont, BoardInk.Heading),
                new(strings.Text(AmmoCaptionLabel, " (by gun group):"),
                    ammoNoteX, ammoNoteY, ammoNoteWidth, CaptionFont, BoardInk.Detail),
                new(strings.Word(1023, "ROCKETS"), rocketX, rocketY, rocketWidth, HeadingFont, BoardInk.Heading),
                new(strings.Text(RocketCaptionLabel, " (underwing hardpoints):"),
                    rocketNoteX, rocketNoteY, rocketNoteWidth, CaptionFont, BoardInk.Detail),
                new(strings.Text(AmmoDescTitleLabel, "AMMO DESCRIPTION"),
                    ammoDescX, ammoDescY, ammoDescWidth, HeadingFont, BoardInk.Heading),
                new(strings.Text(RocketDescTitleLabel, "ROCKET DESCRIPTION"),
                    rocketDescX, rocketDescY, rocketDescWidth, HeadingFont, BoardInk.Heading),
            };
            if (Fit is not { } fit)
            {
                return lines;
            }

            var (infoX, infoY, infoWidth) = layout.Box(Section, "OL_T_PLANEINFO", 400f, 50f, 400f);
            lines.Add(new BoardLine(fit.Name, infoX, infoY, infoWidth, HeadingFont, BoardInk.Heading));
            for (int group = 0; group < GroupRows; group++)
            {
                var gun = fit.Guns[group];
                var (x, y, width) = layout.Box(Section, $"OL_T_GunName{group}", CaptionX, CaptionY + (group * GroupPitch), 200f);
                lines.Add(new BoardLine(
                    gun != null ? CalibreName(gun.Calibre) : strings.Text(NoGunLabel, "No Gun"),
                    x, y, width, CaptionFont, gun != null ? BoardInk.Row : BoardInk.Detail));
            }

            return lines;
        }
    }

    // The source's fit, the fields refilled whenever it hands over another.
    private AmmoFit? Fit
    {
        get
        {
            var fit = _source.Fit;
            if (!ReferenceEquals(fit, _fit))
            {
                _fit = fit;
                Refill();
            }

            return fit;
        }
    }

    /// <inheritdoc/>
    public BoardButtonRef Button(int row) => row switch
    {
        AcceptRow => new BoardButtonRef(BoardButton.AcceptLoadout),
        CancelRow => new BoardButtonRef(BoardButton.CancelLoadout),
        _ => BoardButtonRef.None,
    };

    /// <summary>The drop-down a row owns, at its authored rectangle. An empty gun group and a
    /// hardpoint the wing does not carry own none: the original draws no field for either, and the
    /// group's own caption says so instead.</summary>
    public CampaignCombo? Combo(int row) => FieldAt(row) != null ? _fields[row] : null;

    /// <inheritdoc/>
    public HangarArt? RowArt(int row) => null;

    /// <summary>A pick row takes the cursor only while it has a field, since the rows without one
    /// draw nothing. ⚠ Read live, never cached: the aircraft and its fit decide which rows have one.</summary>
    public bool Focusable(int row) => row >= AcceptRow || Combo(row) != null;

    /// <summary>A pick row's words are its field's, and the board draws them inside the field. A
    /// row with no field contributes no line at all, which is why these are empty rather than the
    /// caption's words repeated.</summary>
    public string RowText(int row) => row switch
    {
        AcceptRow => Lines.Text("campaign.accept_loadout"),
        CancelRow => Lines.Text("campaign.cancel_loadout"),
        _ => Combo(row)?.Text ?? string.Empty,
    };

    /// <inheritdoc/>
    public string Detail(int row)
    {
        if (row >= AcceptRow)
        {
            return Lines.Text(row == AcceptRow ? "campaign.accept_loadout_detail" : "campaign.cancel_loadout_detail");
        }

        bool gun = row < GroupRows;
        if (FieldAt(row) is not { } field)
        {
            return Lines.Text(gun ? "campaign.no_gun_here" : "campaign.no_hardpoint_here");
        }

        int pick = field.Rows[_fields[row].Selected];
        string title = _source.Strings.Text((gun ? 3350 : 3380) + pick, gun ? AmmoFallback[pick] : OrdnanceFallback(pick));
        string body = _source.Strings.Text((gun ? 3370 : 3410) + pick, string.Empty);
        return body.Length > 0 ? $"{title} - {body}" : title;
    }

    /// <summary>Both panes are filled at once: the upper one describes the gun group the cursor is
    /// on and the lower the pylon, and the half the cursor is not in keeps the first armed group's
    /// or first fitted pylon's words, which is what <c>gui_init</c> writes into them on entry.
    /// ⚠ That fallback is the rule by decision, an empty pane means nothing is armed or fitted;
    /// do not make the idle pane follow the cursor. ACCEPT and CANCEL are in neither half, so
    /// their own hint reaches the shell's band.</summary>
    public int DetailRow(BoardDetailPane pane, int row) => pane == BoardDetailPane.Upper
        ? (row >= 0 && row < GroupRows ? row : FirstField(0, GroupRows))
        : (row >= GroupRows && row < AcceptRow ? row : FirstField(GroupRows, AcceptRow));

    /// <summary>The closed field's own stepper, which takes the same door a picked list row does:
    /// the entry beside the current one, wrapping. A list holds only what its source offers, so
    /// the step skips a locked row without knowing it exists. ⚠ An open list takes no step: Back has
    /// to leave the pick as it stood, and Instant Action's picks are live.</summary>
    public bool Step(int row, int dir) => dir != 0 && Combo(row) is { Open: false } combo && Take(row, combo.Next(dir));

    /// <inheritdoc/>
    public bool Accept(int row)
    {
        if (Combo(row) is { } combo)
        {
            // An open list's confirm takes the row under the cursor; a closed one opens.
            return combo.Confirm() is { } picked ? Take(row, picked) : combo.Expand();
        }

        switch (row)
        {
            case AcceptRow:
                _source.Accept();
                break;
            case CancelRow:
                _source.Cancel();
                break;
            default:
                return false;
        }

        _source.Leave();
        return true;
    }

    /// <inheritdoc/>
    public bool Secondary(int row) => false;

    /// <summary>Back closes an open list first, changing nothing; otherwise it takes the picks back
    /// the way CANCEL does, and the host leaves the screen.</summary>
    public bool Back()
    {
        if (Array.Exists(_fields, field => field.Collapse()))
        {
            return true;
        }

        _source.Cancel();
        return false;
    }

    // One drop-down field at its D row's own box, item height and window, the fallbacks being the
    // shipped row's values.
    private static CampaignCombo Field(CampaignLayout layout, string key, float x, float y, int rows)
    {
        var (fieldX, fieldY, width) = layout.Box(Section, key, x, y, DropWidth);
        return new CampaignCombo(
            fieldX, fieldY, width,
            layout.Int(Section, key, "ItemHeight", (int)ItemHeight),
            layout.Int(Section, key, "TotalDisplayed", rows));
    }

    // Every field's list and pick off the fit now standing.
    private void Refill()
    {
        for (int row = 0; row < AcceptRow; row++)
        {
            if (FieldAt(row) is { } field)
            {
                Func<int, string> label = row < GroupRows ? AmmoLabel : OrdnanceLabel;
                _fields[row].Load(field.Rows.Select(label).ToList(), field.Rows.ToList().IndexOf(field.Pick));
            }
        }
    }

    // One diagram: a mod plane's own silhouette in the frame's box, else the airframe's frame.
    private BoardPicture Diagram(
        AmmoFit fit, string key, string sheet, ModArtView view, float atX, float atY, float width, float height)
    {
        var (x, y) = _layout.At(Section, key, atX, atY);
        return ModPlaneArt.Picture(fit.Node, view, x, y, width, height)
            ?? new BoardPicture(
                _layout.Art(Section, key, new BoardArt(BoardArtLibrary.Ui, sheet, DiagramFrames)), x, y,
                Math.Clamp(fit.Airframe, 0, DiagramFrames - 1));
    }

    private AmmoField? FieldAt(int row) =>
        row < 0 || row >= AcceptRow || Fit is not { } fit ? null
        : row < GroupRows ? fit.Guns[row]
        : fit.Pylons[row - GroupRows];

    // Applies a pick to the source and to the field that made it. Unlike the plane screen's own
    // Take, nothing here can be refused. Ordnance the campaign has not unlocked is not in the list,
    // and every ammunition is legal for a mounted gun.
    private bool Take(int row, int entry)
    {
        if (FieldAt(row) is not { } field || entry == _fields[row].Selected)
        {
            return false;
        }

        _fields[row].Select(entry);
        if (row < GroupRows)
        {
            _source.PickAmmo(row, field.Rows[entry]);
        }
        else
        {
            _source.PickOrdnance(row - GroupRows, field.Rows[entry]);
        }

        return true;
    }

    // Which group or pylon a pane falls back on, gui_init's own WKA and XKA: the first that carries
    // anything. With none it is the half's first row, whose description then says the slot is empty
    // where the original would describe its "None" pick.
    private int FirstField(int from, int to)
    {
        for (int row = from; row < to; row++)
        {
            if (FieldAt(row) != null)
            {
                return row;
            }
        }

        return from;
    }

    // IDS_GUNSHORTNAME, whose string owns a leading space; the reference prints the caption without
    // one at the authored x, so it is trimmed. ⚠ The caption is the calibre, not the slot title:
    // matching the original costs us the "Inner Wing Guns" wording the row text used to carry.
    private string CalibreName(int calibre)
    {
        int idx = Math.Clamp(calibre, 0, 4);
        return _source.Strings.Text(CalibreLabel + idx, $" .{30 + (idx * 10)}-cal.").Trim();
    }

    private string AmmoLabel(int ammo) => _source.Strings.Text(3360 + ammo, AmmoFallback[ammo]);

    private string OrdnanceLabel(int row) => _source.Strings.Text(3395 + row, OrdnanceFallback(row));

    private string OrdnanceFallback(int row) =>
        _fit?.Options.PylonOrdnance is { } options && row < options.Count ? options[row].Label : "None";
}
