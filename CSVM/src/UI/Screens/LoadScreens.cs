using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using CSVM.Display;
using CSVM.Mech3;
using CSVM.UI.Boards;
using CSVM.UI.Menu;
using CSVM.UI.Overlays;
using CSVM.Utils;

namespace CSVM.UI.Screens;

/// <summary>
/// Where one launch's screen draws the two things that move while its build runs: the lit strip
/// the bar's fill is clipped out of, and the propeller's frames. Both are per family, the
/// blackboard taking the executable's own placement and the chart sheet its script's cycle beat.
/// An empty <paramref name="Propeller"/> is a screen with no propeller on it at all.
/// </summary>
public sealed record LoadMotion(
    string FillArt,
    float FillX,
    float FillY,
    IReadOnlyList<string> Propeller,
    float PropellerX,
    float PropellerY,
    bool PropellerCentered);

/// <summary>
/// The campaign load screen's authored half, with the two things the original's own constructor
/// binds into it at runtime: the mission's objectives, which the parchment lists, and the
/// profile's memento image. Read once per launch, since a load screen is a still.
/// Decode: docs/org/loading-screen.md.
/// </summary>
public sealed record LoadSheet(
    EscapeState State,
    EscapeShared Shared,
    BriefingReveal Reveal,
    string ObjectivesTitle,
    IReadOnlyList<string> Objectives,
    string Memento)
{
    /// <summary>Reads one campaign loading dialog, the block every dialog in the file shares and
    /// the mission's own objectives, runs the beat sheet out through
    /// <see cref="EscapeDialog.Settled"/>, and resolves the parchment's title. Null for an
    /// unreadable extraction or a key the file does not carry, which leaves the screen its frame
    /// and its bar.</summary>
    public static LoadSheet? Load(
        ZrdrSet zrdr,
        Messages messages,
        ZrdrSet missionZrdr,
        string dialogKey,
        string memento)
    {
        EscapeDialog dialog;
        IReadOnlyList<BriefingObjective> objectives;
        try
        {
            dialog = EscapeDialog.Load(zrdr, EscapeDialog.LoadingFile);
            objectives = BriefingObjectives.Load(
                missionZrdr.LoadFile("objectives.json"), messages);
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            return null;
        }

        if (dialog.Find(dialogKey) is not { } state || dialog.Shared is not { } shared)
        {
            return null;
        }

        var rows = new List<string>(objectives.Count);
        foreach (var objective in objectives)
        {
            rows.Add(objective.Text);
        }

        return new LoadSheet(
            state,
            shared,
            EscapeDialog.Settled(state.Steps),
            EscapeDialog.Label(messages, shared.Objectives?.TitleKey ?? string.Empty),
            rows,
            memento);
    }
}

/// <summary>
/// What the mission load screen is made of, in the original's 800x600 dialog space. That is the
/// campaign chart sheet, the Instant Action blackboard with its <c>loading_i</c> dialog's four
/// texts, or a Dogfight's <c>loading_m</c> briefing. Engine-free, so what the screen says and where
/// settles without a window; <see cref="LoadBoard"/> is only the node that hangs it over the build.
/// The dialogs, the mission-type letter and the face mapping: <c>docs/org/loading-screen.md</c>.
/// </summary>
public static class LoadScreens
{
    /// <summary>What Esc on a guest's held load screen asks: leaving the match for the games list.
    /// The remake's own words, since the original's start barrier offers no way out.</summary>
    public const string GuestLeaveQuestion = "Leave this game and go back to the games list?";

    /// <summary>What Esc on a host's held load screen asks: calling the start off for everybody.
    /// </summary>
    public const string HostLeaveQuestion = "Call this game off and take every player back to the lobby?";

    // The menus' focus mark round a messagebox answer (OriginalShell.FocusBox), in the layout's
    // DISABLED grey at three quarters. It stands three pixels clear, so the strip's art cannot cover it.
    private const byte FocusGrey = 188;
    private const float FocusOpacity = 0.75f;
    private const float FocusOutset = 3f;

    // The reader file all three load-screen families live in. This install ships no
    // ia_loading.zrd, so it is the file the original opens too.
    private const string DialogFile = "Loading.json";

    // The dialog name the mission-type letter completes. The environment digit selects nothing in
    // the Instant Action family bar loading_i6a's HEAD2, so the lowest is the one read.
    private const string DialogPrefix = "loading_i1";

    // loadListTitle, as the size its words measure in the reference screenshots. The face itself is
    // not shipped, so a board writes the original's placement in its own.
    private const float TitleFace = 17f;

    // loadListbody, the blurb and the win condition, measured the same way.
    private const float BodyFace = 13f;

    // The frame behind the campaign sheet, which every campaign dialog names as its one background
    // image. A sheet that did not read stands on it alone.
    private const string Frame = "loadframe";

    // The unlit bar, the PROGRESS entry every campaign dialog authors at one position. What fills
    // it is the repaint's own pixel clip over prog_redload (docs/org/loading-screen.md).
    private const string BarArt = "prog_blkload";

    // The lit strip the fill clips out of, drawn over the unlit one at the same point.
    private const string FillArt = "prog_redload";

    // The bar's authored top left.
    private const float BarX = 90f;
    private const float BarY = 548f;

    // The blackboard's own bar and propeller, which the executable places rather than a script:
    // prog_red over prog_blk at one point, the cycle at another (docs/org/loading-screen.md).
    private const string ChalkBarArt = "prog_blk";
    private const string ChalkFillArt = "prog_red";
    private const float ChalkBarX = 564f;
    private const float ChalkBarY = 546f;
    private const float ChalkPropellerX = 506f;
    private const float ChalkPropellerY = 549f;

    // The pitch the blurb's wrapped lines take, measured between the same two lines. Our own face
    // leads wider than this, which runs a three-line blurb through the chalk rule below it.
    private const float BodyLeading = 13f;

    // The original's waiting row, "Waiting for %1", which names one loading player there
    // (docs/org/multiplayer-messages.md's start barrier).
    private const string WaitingKey = "MSG_MP_WAITING";

    // Where a held start's line is written, all remake-only (docs/org/loading-screen.md). A
    // blackboard with nothing written in its fourth band down takes that band at the instruction
    // column's x. One whose rows fill it, Capture the Flag's and Zeppelin vs Zeppelin's, takes the
    // column heads' row right of INSTRUCTIONS. The chart sheet takes the margin over the bar.
    private const float BandX = 360f;
    private const float BandTop = 344f;
    private const float BandY = 362f;
    private const float HeadsX = 485f;
    private const float HeadsY = 78f;
    private const float PaperWaitingX = BarX;
    private const float PaperWaitingY = 521f;

    // Viner Hand ITC, the hand-lettered face the original's font table declares (VIN12 to VIN18)
    // and its scrapbook's notes write in. The larger size goes where a band has room for it.
    private static readonly LanguiFace HandLarge = LanguiFace.Parse("VIN18")!.Value;
    private static readonly LanguiFace HandSmall = LanguiFace.Parse("VIN14")!.Value;

    /// <summary>The board a node holds before it has one of its own, drawing nothing.</summary>
    public static ComposedBoard Empty { get; } = new(
        Array.Empty<BoardPicture>(),
        Array.Empty<BoardStroke>(),
        Array.Empty<BoardLine>(),
        Array.Empty<BoardPlaque>());

    /// <summary>The propeller's six frames, the range endpoints the extraction carries, in the
    /// order the cycle steps them (docs/org/loading-screen.md).</summary>
    public static IReadOnlyList<string> Propeller { get; } = new[]
    {
        "prp0", "prp7", "prp15", "prp22", "prp30", "prp37",
    };

    /// <summary>The board for one launch. The campaign flag picks the paper sheet, whole content
    /// <paramref name="sheet"/>. A Dogfight's <paramref name="briefing"/> key picks its multiplayer
    /// dialog. Otherwise the mission type names the blackboard's dialog, or is null for a mode of
    /// ours, which writes <paramref name="subject"/> and its <paramref name="note"/> instead. A pumped
    /// board leaves the still propeller out, for a moving layer that draws the cycle.
    /// ⚠ Shown without that layer, a pumped board draws no propeller at all.</summary>
    public static ComposedBoard For(
        bool campaign,
        string subject,
        string? missionType,
        ZrdrSet zrdr,
        Messages messages,
        LoadSheet? sheet = null,
        bool pumped = false,
        string? briefing = null,
        string? note = null) =>
        campaign
            ? CampaignSheet(sheet, pumped)
            : briefing != null && Briefing(briefing, zrdr, messages, pumped) is { } board
                ? board
                : Blackboard(Texts(missionType, subject, zrdr, messages, note), pumped);

    /// <summary>A career sortie's board (G91): <paramref name="orders"/>, its chart and orders slip. The blackboard's propeller
    /// stands at <paramref name="at"/>, its unlit lamp bar beside it as the blackboard spaces them. A pumped board
    /// leaves the still propeller to <see cref="OrdersMotion"/>.</summary>
    public static ComposedBoard Orders(ComposedBoard orders, (float X, float Y) at, bool pumped)
    {
        ArgumentNullException.ThrowIfNull(orders);
        var pictures = new List<BoardPicture>();
        if (!pumped)
        {
            pictures.Add(new BoardPicture(new BoardArt(BoardArtLibrary.Rimage, Propeller[0]), at.X, at.Y));
        }

        pictures.Add(new BoardPicture(new BoardArt(BoardArtLibrary.Rimage, ChalkBarArt), at.X + ChalkBarX - ChalkPropellerX, at.Y + ChalkBarY - ChalkPropellerY));
        // Before the first turned page: from it on the view draws parts over the moving layer, which would hide the lit fill.
        var overlays = new List<BoardPanel>(orders.Overlays);
        int turned = overlays.FindIndex(p => p.Smooth);
        overlays.Insert(turned < 0 ? overlays.Count : turned, new BoardPanel(Array.Empty<BoardFill>(), pictures, Array.Empty<BoardLine>()));
        return new ComposedBoard(orders.Pictures, orders.Strokes, orders.Lines, orders.Plaques, orders.Notes, orders.Backdrop, orders.Fills, overlays)
        {
            AuthoredWidth = orders.AuthoredWidth,
        };
    }

    /// <summary>The moving pieces of <see cref="Orders"/>'s board with its propeller at <paramref name="at"/>.</summary>
    public static LoadMotion OrdersMotion((float X, float Y) at) =>
        new(ChalkFillArt, at.X + ChalkBarX - ChalkPropellerX, at.Y + ChalkBarY - ChalkPropellerY, Propeller, at.X, at.Y, false);

    /// <summary>The two moving pieces of one launch's screen, found once because a build reports
    /// its steps ten times a second and a composition is not worth redoing per step.</summary>
    public static LoadMotion MotionFor(bool campaign, LoadSheet? sheet)
    {
        if (!campaign)
        {
            return new LoadMotion(
                ChalkFillArt, ChalkBarX, ChalkBarY,
                Propeller, ChalkPropellerX, ChalkPropellerY, false);
        }

        // The sheet's own cycle beat, so the chart's propeller turns where its script put it and
        // through the frames its script named. A sheet that did not read carries no propeller,
        // which is what its still composition draws too.
        var cycle = Cycle(sheet);
        return new LoadMotion(
            FillArt, BarX, BarY,
            cycle?.Frames ?? Array.Empty<string>(),
            cycle?.At.X ?? 0f, cycle?.At.Y ?? 0f, cycle?.Center ?? false);
    }

    /// <summary>The two pictures that move while a build holds the frame loop. One is the lit
    /// strip, clipped to <see cref="LoadProgress.FillPixels"/> of its width. The other is the
    /// cycle's current frame, standing in for the still one a pumped board leaves out.
    /// Either may be absent: an unstarted bar lights nothing, an unread sheet has no cycle.</summary>
    public static IReadOnlyList<BoardPicture> Moving(
        LoadMotion motion, float fillArtWidth, float fillArtHeight, float fraction, int frame)
    {
        ArgumentNullException.ThrowIfNull(motion);
        var over = new List<BoardPicture>(2);
        int lit = LoadProgress.FillPixels((int)fillArtWidth, fraction);
        if (lit > 0 && fillArtHeight > 0f)
        {
            over.Add(new BoardPicture(
                new BoardArt(BoardArtLibrary.Rimage, motion.FillArt), motion.FillX, motion.FillY,
                Crop: new BoardCrop(0f, 0f, lit, fillArtHeight)));
        }

        if (motion.Propeller.Count > 0)
        {
            over.Add(new BoardPicture(
                new BoardArt(BoardArtLibrary.Rimage, motion.Propeller[frame % motion.Propeller.Count]),
                motion.PropellerX, motion.PropellerY, 0, motion.PropellerCentered));
        }

        return over;
    }

    /// <summary>The still board with the build's own progress over it: the lit strip clipped to
    /// <see cref="LoadProgress.FillPixels"/> of <paramref name="fillArtWidth"/>, and the cycle's
    /// current frame. An overlay, so the composition under it is untouched; hand it a pumped
    /// composition, or the still frame shows through the turning one.</summary>
    public static ComposedBoard Painted(
        ComposedBoard still, LoadMotion motion,
        float fillArtWidth, float fillArtHeight, float fraction, int frame)
    {
        ArgumentNullException.ThrowIfNull(still);
        var overlays = new List<BoardPanel>(still.Overlays)
        {
            new(
                Array.Empty<BoardFill>(),
                Moving(motion, fillArtWidth, fillArtHeight, fraction, frame),
                Array.Empty<BoardLine>()),
        };
        return new ComposedBoard(
            still.Pictures, still.Strokes, still.Lines, still.Plaques,
            still.Notes, still.Backdrop, still.Fills, overlays)
        {
            AuthoredWidth = still.AuthoredWidth,
        };
    }

    /// <summary>The line a load screen held for the other machines writes. It is the original's
    /// waiting row, its name slot filled with the other players and the count in. Without a
    /// <paramref name="tally"/>, a guest the host has not yet counted for, the count is left off.</summary>
    public static string WaitingText(Messages messages, (int Loaded, int Total)? tally)
    {
        ArgumentNullException.ThrowIfNull(messages);
        string players = tally is { } count
            ? string.Create(CultureInfo.InvariantCulture, $"other players ({count.Loaded}/{count.Total})")
            : "other players";
        return messages.Format(WaitingKey, players);
    }

    /// <summary>The still board with <paramref name="written"/>, the part of the waiting line
    /// chalked so far, over it. It takes the original's hand-lettered face in the board's brightest ink.
    /// An overlay, as <see cref="Painted"/> is, so the composition under it is untouched.</summary>
    public static ComposedBoard Written(ComposedBoard still, bool campaign, string written)
    {
        ArgumentNullException.ThrowIfNull(still);
        bool band = !campaign && !still.Lines.Any(l => l.Y >= BandTop && l.Y < ChalkBarY);
        var face = band ? HandLarge : HandSmall;
        var (x, y) = campaign ? (PaperWaitingX, PaperWaitingY) : band ? (BandX, BandY) : (HeadsX, HeadsY);
        var line = new BoardLine(written, x, y, 0f, face.Pixels, BoardInk.Heading, Face: face);
        var overlays = new List<BoardPanel>(still.Overlays)
        {
            new(Array.Empty<BoardFill>(), Array.Empty<BoardPicture>(), new[] { line }),
        };
        return new ComposedBoard(
            still.Pictures, still.Strokes, still.Lines, still.Plaques,
            still.Notes, still.Backdrop, still.Fills, overlays)
        {
            AuthoredWidth = still.AuthoredWidth,
        };
    }

    /// <summary>The board with <paramref name="question"/> standing over it in the original's query
    /// box, Yes on the left and No on the right. The focused answer (0 for Yes) carries the menus'
    /// focus mark, ringing one <paramref name="strip"/> frame. The answer under the pointer,
    /// <paramref name="lit"/>, stands on its rollover frame. An overlay over the board.</summary>
    public static ComposedBoard Asked(
        ComposedBoard board, string question, int focus, int lit, (float Width, float Height) strip)
    {
        ArgumentNullException.ThrowIfNull(board);
        var buttons = new[]
        {
            new Campaign.CampaignBoards.DialogButton(
                Campaign.CampaignBoards.DialogLeftKey, "Yes", ComposedBoard.PlaqueFrame(4, lit == 0, false), ComposedBoard.DialogInk(false)),
            new Campaign.CampaignBoards.DialogButton(
                Campaign.CampaignBoards.DialogRightKey, "No", ComposedBoard.PlaqueFrame(4, lit == 1, false), ComposedBoard.DialogInk(false)),
        };
        var (x, y, width, height) = AnswerAt(focus, strip);
        var mark = new BoardFill(
            x - FocusOutset, y - FocusOutset, width + (2f * FocusOutset), height + (2f * FocusOutset),
            FocusGrey, FocusGrey, FocusGrey, FocusOpacity, Border: true);
        var overlays = new List<BoardPanel>(board.Overlays)
        {
            Campaign.CampaignBoards.Dialog(question, buttons, Campaign.DialogIcon.Query),
        };
        if (focus != lit)
        {
            // Its own panel, since the messagebox's background would paint over a fill inside it.
            // The answer under the pointer shows by its frame instead, as in the menus' boxes.
            overlays.Add(new(new[] { mark }, Array.Empty<BoardPicture>(), Array.Empty<BoardLine>()));
        }
        return new ComposedBoard(
            board.Pictures, board.Strokes, board.Lines, board.Plaques,
            board.Notes, board.Backdrop, board.Fills, overlays)
        {
            AuthoredWidth = board.AuthoredWidth,
        };
    }

    /// <summary>Where the leave question's answer stands on the authored board, 0 for Yes and 1 for
    /// No: its messagebox row, one <paramref name="strip"/> frame in size.</summary>
    public static (float X, float Y, float Width, float Height) AnswerAt(int answer, (float Width, float Height) strip)
    {
        var (_, x, y) = Campaign.CampaignBoards.DialogSlot(
            answer == 0 ? Campaign.CampaignBoards.DialogLeftKey : Campaign.CampaignBoards.DialogRightKey);
        return (x, y, strip.Width, strip.Height);
    }

    /// <summary>The mission-type letter that completes the dialog name, from the jump table at
    /// <c>0x004a14f0</c>: the ace duel, the squadron, the stunt run and the zeppelin. Null for a
    /// mode of ours, which no shipped dialog describes.</summary>
    public static char? LetterFor(string? missionType) => missionType?.ToLowerInvariant() switch
    {
        "dogfight_ace" => 'a',
        "dogfight_squadron" => 'd',
        "stunt_flying" => 's',
        "zeppelin_run" => 'z',
        _ => null,
    };

    /// <summary>The mode letter that completes a multiplayer dialog name, from the jump table at
    /// <c>0x004a201c</c> over the 1-based mode. The four are Deathmatch, team Deathmatch, Capture
    /// the Flag and Zeppelin vs Zeppelin. A mode outside the table falls to <c>d</c>, as the
    /// original's does.</summary>
    public static char MultiplayerLetter(int mode) => mode switch
    {
        2 => 't',
        3 => 'c',
        4 => 'z',
        _ => 'd',
    };

    /// <summary>The multiplayer dialog a Dogfight on <paramref name="chapter"/> names, keyed by the
    /// original's own number for the environment row and the mode letter. Null for a chapter none
    /// of the lobby's seven rows flies, which keeps the blackboard's heading.</summary>
    public static string? MultiplayerKey(string chapter, Spec.DogfightMissionType type, bool teamed) =>
        MultiplayerKey(chapter, MultiplayerLetter(DogfightLobby.ModeOf(type, teamed)));

    /// <summary>The multiplayer dialog for <paramref name="chapter"/>'s lobby row and a mode letter
    /// already chosen, for a door naming the mode directly. Null for a chapter no row flies.</summary>
    public static string? MultiplayerKey(string chapter, char letter)
    {
        ArgumentNullException.ThrowIfNull(chapter);
        int environment = DogfightLobby.EnvironmentOf(chapter.ToUpperInvariant());
        return environment < 0
            ? null
            : EscapeDialog.MultiplayerKey(DogfightLobby.EnvironmentNumber(environment), letter);
    }

    /// <summary>The words one load screen writes. An Instant Action mission takes its dialog's four
    /// texts. Free flight is ours, so it takes the heading alone at the mode heading's authored
    /// place, no dialog's blurb being true of it. So does a Dogfight whose multiplayer dialog did
    /// not read. A <paramref name="note"/> takes the blurb's place, face and wrap.</summary>
    public static IReadOnlyList<BoardLine> Texts(
        string? missionType, string heading, ZrdrSet zrdr, Messages messages, string? note = null)
    {
        if (LetterFor(missionType) is not { } letter)
        {
            var heads = new List<BoardLine> { new(heading, 70f, 35f, 0f, TitleFace, BoardInk.Heading) };
            if (note != null)
            {
                // The blurb widget OBJ5's authored place and wrap (docs/org/loading-screen.md).
                heads.Add(new BoardLine(note, 360f, 135f, 400f, BodyFace, BoardInk.Row, Leading: BodyLeading));
            }

            return heads;
        }

        return DialogTexts(zrdr, DialogFile, DialogPrefix + letter, messages);
    }

    /// <summary>The words one blackboard dialog writes, Instant Action or multiplayer, at its own
    /// authored positions, wrap widths and faces. Taken by file and key, so the pause screen's
    /// dialog draws through the same composition as the load screen's. The two author the same
    /// texts (docs/org/pause-screen.md).</summary>
    public static IReadOnlyList<BoardLine> DialogTexts(
        ZrdrSet zrdr, string file, string dialog, Messages messages)
    {
        ArgumentNullException.ThrowIfNull(messages);
        var lines = new List<BoardLine>(4);
        foreach (var text in Widgets(zrdr, file, dialog))
        {
            var at = text.List("at");
            if (at is not { Count: >= 2 } || at[0] is not float x || at[1] is not float y)
            {
                continue;
            }

            // The empty font is the dialog's own default face, which the stunt screen writes its
            // mission type in and no other widget on the board uses.
            string face = text.Str("font") ?? string.Empty;
            bool body = face.Equals("loadListbody", StringComparison.OrdinalIgnoreCase);
            lines.Add(new BoardLine(
                messages.Get(text.Str("string")), x, y, text.Float("wrap"),
                body ? BodyFace : TitleFace,
                body ? BoardInk.Row : BoardInk.Heading,
                Bold: face.Length == 0,
                Leading: body ? BodyLeading : 0f));
        }

        return lines;
    }

    /// <summary>A multiplayer dialog's texts held on its board above <paramref name="clear"/>, the
    /// top of the furniture under the last band. An unwrapped body text takes the widest wrap the
    /// dialog's body texts author, and each column's lowest row is fitted to the room above
    /// <paramref name="clear"/>. Both rules are remake-only (docs/org/loading-screen.md).</summary>
    public static IReadOnlyList<BoardLine> OnBoard(IReadOnlyList<BoardLine> texts, float clear)
    {
        ArgumentNullException.ThrowIfNull(texts);
        float measure = 0f;
        foreach (var line in texts)
        {
            measure = line.Leading > 0f ? Math.Max(measure, line.Width) : measure;
        }

        var set = new List<BoardLine>(texts.Count);
        foreach (var line in texts)
        {
            if (line.Leading <= 0f)
            {
                set.Add(line);
                continue;
            }

            var row = line.Width > 0f ? line : line with { Width = measure };
            set.Add(Lowest(texts, line) ? Settled(texts, row, clear) : Lifted(texts, row, clear));
        }

        return set;
    }

    // The campaign screen, through the same drawer PauseScreens uses. It draws the chart at its
    // authored crop, what the script places, the parchment, the memento and the unlit bar.
    // ⚠ Place no ownship or zeppelin icon here: the load dialog's constructor binds neither, and
    // the pause screen's is the only one that does (docs/org/pause-screen.md).
    // An unreadable sheet leaves the frame and the bar standing, which is all this screen promises.
    private static ComposedBoard CampaignSheet(LoadSheet? sheet, bool pumped)
    {
        var backdrop = new List<BoardPicture>
        {
            new(
                new BoardArt(BoardArtLibrary.Rimage, Background(sheet)), 0, 0, 0, false, 1f, 0f,
                BoardFit.AuthoredWidth, BoardFit.AuthoredHeight),
        };
        var pictures = new List<BoardPicture>();
        var lines = new List<BoardLine>();
        if (sheet != null)
        {
            if (sheet.State.Map is { Bitmap.Length: > 0 } map)
            {
                pictures.Add(MissionMap.Sheet(map));
            }

            if (sheet.Shared.Objectives is { Background.Length: > 0 } list)
            {
                pictures.Add(new BoardPicture(
                    new BoardArt(BoardArtLibrary.Rimage, list.Background),
                    list.BackgroundAt.X, list.BackgroundAt.Y));
            }

            // Pumped, the cycle element stays out by identity: the moving layer draws its frames.
            var cycle = pumped ? Cycle(sheet) : null;
            MissionMap.Elements(pictures, sheet.Reveal, back: true, except: cycle);
            MissionMap.Elements(pictures, sheet.Reveal, back: false, except: cycle);
            AddMemento(pictures, sheet);
            if (sheet.Shared.Objectives != null && sheet.ObjectivesTitle.Length > 0)
            {
                lines.Add(new BoardLine(
                    sheet.ObjectivesTitle, sheet.Shared.Objectives.TitleAt.X,
                    sheet.Shared.Objectives.TitleAt.Y, 0f, EscapeObjectivesList.TitleFont,
                    BoardInk.Heading));
            }
        }

        pictures.Add(new BoardPicture(new BoardArt(BoardArtLibrary.Rimage, BarArt), BarX, BarY));
        return new ComposedBoard(
            pictures,
            MissionMap.Strokes(sheet?.Reveal),
            lines,
            Array.Empty<BoardPlaque>(),
            Notes(sheet),
            backdrop);
    }

    // The sheet's cycling element, or null where no sheet read.
    private static BriefingElement? Cycle(LoadSheet? sheet) => MissionMap.Cycle(sheet?.Reveal);

    // The frame the dialog names, which every campaign dialog authors as its one background image.
    private static string Background(LoadSheet? sheet) =>
        sheet?.State.Background is { Length: > 0 } named ? named : Frame;

    // The parchment's rows: the mission's own objectives in the order the script indexed them.
    // None is marked, because the screen stands before the mission it lists has run.
    private static IReadOnlyList<BoardNote> Notes(LoadSheet? sheet)
    {
        if (sheet?.Shared.Objectives is not { } list)
        {
            return Array.Empty<BoardNote>();
        }

        var entries = new List<string>();
        foreach (int index in sheet.Reveal.RevealedObjectives)
        {
            if (index >= 0 && index < sheet.Objectives.Count)
            {
                entries.Add(sheet.Objectives[index]);
            }
        }

        if (entries.Count == 0)
        {
            return Array.Empty<BoardNote>();
        }

        return new[]
        {
            new BoardNote(
                entries, list.ListAt.X, list.ListAt.Y, list.RowWrap, list.RowBox,
                list.Spacing, EscapeObjectivesList.RowFont, BoardInk.Row,
                Italic: true, Shrink: true),
        };
    }

    // The memento's position is authored and its picture is not: the runtime replaces the
    // placeholder with the profile's own memento image. Drawn after the script's elements so it
    // sits over the shadow the script centres under it.
    private static void AddMemento(List<BoardPicture> into, LoadSheet sheet)
    {
        string bitmap = sheet.Memento.Length > 0 ? sheet.Memento : sheet.State.MementoBitmap;
        if (bitmap.Length > 0)
        {
            into.Add(new BoardPicture(
                new BoardArt(BoardArtLibrary.Rimage, bitmap),
                sheet.State.MementoAt.X, sheet.State.MementoAt.Y));
        }
    }

    // The Instant Action screen: the blackboard, its three centred photographs, the unlit lamp
    // bar and one still propeller frame beside it. A pumped screen leaves
    // that frame to its moving layer.
    private static ComposedBoard Blackboard(IReadOnlyList<BoardLine> lines, bool pumped)
    {
        var pictures = new List<BoardPicture>
        {
            new(new BoardArt(BoardArtLibrary.Rimage, "loadframempt2"), 0, 0),
            new(new BoardArt(BoardArtLibrary.Rimage, "MP-shotdown"), 197, 157, 0, true),
            new(new BoardArt(BoardArtLibrary.Rimage, "MP-crash"), 197, 307, 0, true),
            new(new BoardArt(BoardArtLibrary.Rimage, "mp-dangerzone2"), 197, 457, 0, true),
        };
        if (!pumped)
        {
            pictures.Add(new BoardPicture(
                new BoardArt(BoardArtLibrary.Rimage, Propeller[0]), ChalkPropellerX, ChalkPropellerY));
        }

        pictures.Add(new BoardPicture(
            new BoardArt(BoardArtLibrary.Rimage, ChalkBarArt), ChalkBarX, ChalkBarY));
        return new ComposedBoard(
            pictures, Array.Empty<BoardStroke>(), lines, Array.Empty<BoardPlaque>());
    }

    // A Dogfight's multiplayer screen: the dialog's frame, the photographs and propeller its script
    // places, its texts, and the chalk bar its PROGRESS authors. Null for a dialog the file lacks.
    // Never the file's default, whose bare frame says less than the heading the caller keeps.
    private static ComposedBoard? Briefing(string key, ZrdrSet zrdr, Messages messages, bool pumped)
    {
        EscapeDialog dialog;
        try
        {
            dialog = EscapeDialog.Load(zrdr, EscapeDialog.LoadingFile);
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            return null;
        }

        if (!dialog.States.TryGetValue(key, out var state))
        {
            return null;
        }

        var reveal = EscapeDialog.Settled(state.Steps);
        var pictures = new List<BoardPicture>
        {
            new(new BoardArt(BoardArtLibrary.Rimage, state.Background), 0, 0),
        };

        // Pumped, the cycle element stays out by identity: the moving layer draws its frames.
        var cycle = pumped ? MissionMap.Cycle(reveal) : null;
        MissionMap.Elements(pictures, reveal, back: true, except: cycle);
        MissionMap.Elements(pictures, reveal, back: false, except: cycle);
        pictures.Add(new BoardPicture(
            new BoardArt(BoardArtLibrary.Rimage, ChalkBarArt), ChalkBarX, ChalkBarY));
        return new ComposedBoard(
            pictures,
            Array.Empty<BoardStroke>(),
            OnBoard(DialogTexts(zrdr, DialogFile, key, messages), ChalkBarY),
            Array.Empty<BoardPlaque>());
    }

    // Whether no body text stands lower in the row's own column. Only that row has the
    // furniture under it rather than another row.
    private static bool Lowest(IReadOnlyList<BoardLine> texts, BoardLine row)
    {
        foreach (var other in texts)
        {
            if (other.Leading > 0f && other.X == row.X && other.Y > row.Y)
            {
                return false;
            }
        }

        return true;
    }

    // A row whose first line clears the furniture keeps its point. Its box is the room above the
    // furniture, and the renderer shrinks the face to fit it. A row whose first line is under the
    // furniture has no room there, so it stacks a pitch under the next row up.
    private static BoardLine Settled(IReadOnlyList<BoardLine> texts, BoardLine row, float clear)
    {
        float y = row.Y;
        if (y + row.Leading > clear)
        {
            // The pitch under that row assumes it takes one line; multiplayer-board measures it.
            float above = Above(texts, row, clear);
            if (float.IsNegativeInfinity(above))
            {
                return row;
            }

            y = above + row.Leading;
        }

        return row with { Y = y, Height = clear - y };
    }

    // The row a buried lowest row stacks under rises half a pitch, so the two read as two rows.
    private static BoardLine Lifted(IReadOnlyList<BoardLine> texts, BoardLine row, float clear)
    {
        foreach (var other in texts)
        {
            bool buried = other.Leading > 0f && other.X == row.X && other.Y + other.Leading > clear
                && Lowest(texts, other);
            if (buried && Above(texts, other, clear) == row.Y)
            {
                return row with { Y = row.Y - MathF.Ceiling(row.Leading / 2f) };
            }
        }

        return row;
    }

    // The lowest row in the row's column whose first line clears the furniture.
    private static float Above(IReadOnlyList<BoardLine> texts, BoardLine row, float clear)
    {
        float above = float.NegativeInfinity;
        foreach (var other in texts)
        {
            bool clears = other.Leading > 0f && other.X == row.X && other.Y + other.Leading <= clear;
            above = clears ? Math.Max(above, other.Y) : above;
        }

        return above;
    }

    // Every Text the named dialog's script places, in script order, as its own property dict. An
    // unreadable or absent extraction yields none, since a board must still come up without one.
    private static IEnumerable<ZrdrDict> Widgets(ZrdrSet zrdr, string file, string dialog)
    {
        List<object?>? script;
        try
        {
            script = Script(zrdr.LoadFile(file), dialog);
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            yield break;
        }

        if (script == null)
        {
            yield break;
        }

        for (int i = 0; i + 1 < script.Count; i++)
        {
            if (script[i] is "Text" && script[i + 1] is List<object?> { Count: > 1 } args)
            {
                yield return ZrdrDict.FromAlternating(args.GetRange(1, args.Count - 1));
            }
        }
    }

    // A dialog's beat sheet, under whichever of the three names its own file gives the block. The
    // file is one alternating list: the shared image path, the shared primitives, then every dialog
    // by name, so the name is looked up in it directly.
    private static List<object?>? Script(List<object?> root, string dialog)
    {
        if (root.Count == 0 || root[0] is not List<object?> file)
        {
            return null;
        }

        for (int i = 0; i + 1 < file.Count; i++)
        {
            if (file[i] is string name
                && name.Equals(dialog, StringComparison.OrdinalIgnoreCase)
                && file[i + 1] is List<object?> body)
            {
                var d = ZrdrDict.FromAlternating(body);
                return d.List("SCRIPT") ?? d.List("ESC_SCRIPT") ?? d.List("LOADING_SCRIPT");
            }
        }

        return null;
    }
}
