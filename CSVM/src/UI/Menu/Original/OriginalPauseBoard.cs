using System;
using CSVM.Flight.Airframe;
using CSVM.Flight.Modes;
using CSVM.UI.Boards;
using CSVM.UI.Screens;
using Godot;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The Original presentation's pause screen, composed from <c>escape.zrd</c> the way the load and
/// briefing screens are. The mission's chart fills the window with its flags and icons, under the
/// objectives parchment, the profile's memento and the button strips. An Instant Action sortie hands
/// it an <c>ia_escape.zrd</c> sheet instead, the load screen's blackboard under the same strips. It
/// follows <see cref="PauseState.Changed"/> and the pausing player's reader, <see cref="PauseBoard"/>'s
/// contract, and that seat's pointer hovers a strip to move the cursor and clicks to fire. A mode
/// with no authored dialog keeps <see cref="PauseBoard"/>. Decode: docs/org/pause-screen.md.
/// </summary>
public sealed partial class OriginalPauseBoard : Control
{
    // Seconds between redraws of the chart's planes over a world that runs on under the sheet. TUNE.
    private const double LiveSeconds = 0.1;

    // The pointer over the strips, in authored pixels, on the rule every board menu shares.
    private readonly BoardMenuPointer _pointer = new();

    private PauseState _state = null!;
    private Func<int, MenuInput> _inputFor = null!;
    private Func<PauseReadout> _readout = null!;
    private PauseSheet _sheet = null!;
    private string _dataRoot = "";
    private Mech3.Files.TextureSet _rimage = Mech3.Files.TextureSet.Empty;
    private ComposedBoardView? _view;
    private BoardMenu? _menu;
    private MenuInput? _input;

    // What the mouse mode was when the sheet went up, so the resume puts back what the flight was
    // using rather than assuming it was visible.
    private Input.MouseModeEnum _mouseMode = Input.MouseModeEnum.Visible;
    private bool _tookCursor;

    private double _sinceCompose;

    /// <summary>Rerun the running mission in place, chosen from RESTART. Null where a network guest
    /// flies its host's mission. The strip is authored and drawn either way, and the press then
    /// does nothing, as a null <see cref="Preferences"/> does.</summary>
    public Action? Restart { get; set; }

    /// <summary>Leave the session, chosen from QUIT.</summary>
    public Action? Exit { get; set; }

    /// <summary>Hand the pausing player's pane to a free camera over the halted world, chosen from
    /// PHOTO MODE, the one strip the original does not author. The session suspends this sheet for
    /// the duration and brings it back on Escape; the halt is never dropped, so the world stays the
    /// still frame it already is.</summary>
    public Action? PhotoMode { get; set; }

    /// <summary>Open the options over the pause, chosen from PREFERENCES: the session hides this
    /// sheet, stands <see cref="PausePreferences"/> over the held world and calls
    /// <see cref="Reprime"/> when it closes. ⚠ Null where the install carries no decoded layout for
    /// the leaf to compose from; the strip is authored and drawn either way, and a null action makes
    /// the press a no-op rather than a crash.</summary>
    public Action? Preferences { get; set; }

    /// <summary>The pointer in the board's authored 800x600 space and whether its button is down,
    /// or null for no pointer this frame. Defaults to the pausing seat's mouse through the same fit
    /// the view draws at; a suite replaces it to move the pointer by hand.</summary>
    public Func<(float X, float Y, bool Pressed)?> PointerSource { get; set; } = () => null;

    /// <summary>A wide board the strips stand over in place of the dialog's own, a career sortie's chart and orders (G91,
    /// <see cref="CareerSortieBriefing.Orders"/>). The sheet's strips must stand where that board leaves room for them.</summary>
    public ComposedBoard? Under { get; set; }

    /// <summary>The screen as last composed, for a suite that reads what is drawn rather than a
    /// screenshot of it.</summary>
    public ComposedBoard? Shown => _view?.Board;

    /// <summary>The strip the cursor stands on, or -1 before the first pause.</summary>
    public int FocusedRow => _menu?.Index ?? -1;

    /// <summary>Builds the (hidden) board over a loaded sheet and subscribes to the shared pause
    /// state. <paramref name="readout"/> is read afresh on each pause, since the objectives, the
    /// memento and the icons all follow the running mission.</summary>
    public static OriginalPauseBoard Build(
        PauseState state,
        Func<int, MenuInput> inputFor,
        string dataRoot,
        Mech3.Files.TextureSet rimage,
        PauseSheet sheet,
        Func<PauseReadout> readout)
    {
        var board = new OriginalPauseBoard
        {
            _state = state,
            _inputFor = inputFor,
            _dataRoot = dataRoot,
            _rimage = rimage,
            _sheet = sheet,
            _readout = readout,
            MouseFilter = MouseFilterEnum.Ignore,
            FocusMode = FocusModeEnum.None,
            Visible = false,
        };
        board.PointerSource = board.SeatPointer;
        board.SetAnchorsPreset(LayoutPreset.FullRect);
        state.Changed += board.OnChanged;
        return board;
    }

    /// <inheritdoc/>
    public override void _Ready()
    {
        // The view sizes itself off the viewport, so it cannot be populated before it is in the
        // tree; the first pause is what composes anything.
        _view = ComposedBoardView.Build(_dataRoot, _rimage);
        AddChild(_view);
    }

    /// <inheritdoc/>
    public override void _ExitTree()
    {
        _state.Changed -= OnChanged;
        GiveCursorBack();
    }

    /// <summary>Re-reads the pointer's button and drops any strip a press had taken hold of, the
    /// session's call when a screen that stood over this sheet closes. ⚠ Without it the button
    /// still down from the leaf's own last click reads as a fresh press on the strip the pointer
    /// happens to be over, which fires that strip the instant the sheet comes back.</summary>
    public void Reprime()
    {
        _pointer.Prime(PointerSource()?.Pressed ?? false);
        if (Visible)
        {
            Compose();
        }
    }

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        Position = Vector2.Zero;
        Size = GetViewportRect().Size;
        if (!Visible || _menu == null || _input == null)
        {
            return;
        }

        _input.Poll((float)delta);

        // The strips stand as a grid, so both axes step by position. PadBack only: Escape and Start
        // already reach the pause toggle through FlightController, so the combined back acts twice.
        bool changed = _menu.MoveTo(PauseScreens.Step(_sheet.Strips, _menu.Index, _input.MoveX, _input.Move));
        changed |= _menu.Handle(0, _input.Accept, _input.PadBack);
        if (Visible)
        {
            changed |= _pointer.Step(_menu, PointerSource(), (x, y) => PauseScreens.RowAt(_sheet, x, y));
        }

        // A network pause holds no clock (PauseState.Overlay), so the planes fly on under the sheet.
        _sinceCompose += delta;
        bool live = !_state.ClockHeld && _sinceCompose >= LiveSeconds && (Under?.ChartAt != null || _sheet.State.Map != null);
        if ((changed || live) && Visible)
        {
            Compose();
        }
    }

    // The planes on `under`'s chart, then the sheet's strips and cursor, without the dialog's frame or words.
    private static ComposedBoard Over(ComposedBoard under, ComposedBoard sheet, System.Collections.Generic.IReadOnlyList<PauseWorldIcon> icons)
    {
        var planes = new System.Collections.Generic.List<BoardPicture>();
        foreach (var icon in icons)
        {
            if (under.ChartAt?.Invoke(icon.WorldX, icon.WorldZ) is { } at)
            {
                planes.Add(new BoardPicture(new BoardArt(BoardArtLibrary.Rimage, icon.Bitmap), at.X, at.Y, Centered: true, Revs: icon.Revs));
            }
        }

        var overlays = new System.Collections.Generic.List<BoardPanel>(under.Overlays)
        {
            new(Array.Empty<BoardFill>(), planes, Array.Empty<BoardLine>()),
            new(Array.Empty<BoardFill>(), Array.Empty<BoardPicture>(), Array.Empty<BoardLine>()) { Plaques = sheet.Plaques },
        };
        overlays.AddRange(sheet.Overlays);
        return new ComposedBoard(under.Pictures, under.Strokes, under.Lines, under.Plaques, under.Notes, under.Backdrop, under.Fills, overlays)
        {
            AuthoredWidth = under.AuthoredWidth,
        };
    }

    private void OnChanged()
    {
        if (_state.Paused)
        {
            Populate();
            TakeCursor();
        }
        else
        {
            GiveCursorBack();
        }

        Visible = _state.Paused;
    }

    private void OnActivated(BoardMenuItem item)
    {
        switch (item)
        {
            case BoardMenuItem.Resume:
                _state.ForceResume();
                break;
            case BoardMenuItem.Photo:
                PhotoMode?.Invoke();    // the halt stays: photo mode is a still frame, not a resume
                break;
            case BoardMenuItem.Restart when Restart is { } restart:
                _state.ForceResume();   // the rerun runs against a live clock, not a held one
                restart();
                break;
            case BoardMenuItem.Preferences:
                Preferences?.Invoke();
                break;
            case BoardMenuItem.Exit:
                Exit?.Invoke();
                break;
        }
    }

    // A fresh menu each pause, so the cursor starts on RESUME and a stray confirm on a board that
    // just appeared cannot restart or leave the session. The owner's own reader drives it, and the
    // pointer's button is read once here so one already down is not a fresh click on the next frame.
    private void Populate()
    {
        var menu = new BoardMenu(
            dismissable: true,
            (BoardMenuItem.Resume, _sheet.ButtonLabels[PauseScreens.ResumeRow]),
            (BoardMenuItem.Photo, _sheet.ButtonLabels[PauseScreens.PhotoRow]),
            (BoardMenuItem.Restart, _sheet.ButtonLabels[PauseScreens.RestartRow]),
            (BoardMenuItem.Preferences, _sheet.ButtonLabels[PauseScreens.PreferencesRow]),
            (BoardMenuItem.Exit, _sheet.ButtonLabels[PauseScreens.QuitRow]));
        menu.Activated += OnActivated;
        menu.Dismissed += () => _state.ForceResume();
        _menu = menu;
        _input = _inputFor(_state.OwnerPlayerIndex);
        _input.Prime();
        _pointer.Prime(PointerSource()?.Pressed ?? false);
        Compose();
    }

    // The pausing seat's mouse in authored pixels.
    private (float X, float Y, bool Pressed)? SeatPointer() => AuthoredPointer.Of(this, _input, Under?.AuthoredWidth ?? Display.BoardFit.AuthoredWidth);

    // The dialog authors its own pointer, so the OS one goes away while the sheet stands. Taken
    // only where the seat has a mouse to point with and the dialog a cursor to draw in its place.
    private void TakeCursor()
    {
        if (_tookCursor || _sheet.State.Cursor == null || _input is not { Keyboard: true })
        {
            return;
        }

        _mouseMode = Input.MouseMode;
        Input.MouseMode = MouseCapture.DrawnPointerMode;
        _tookCursor = true;
    }

    private void GiveCursorBack()
    {
        if (!_tookCursor)
        {
            return;
        }

        Input.MouseMode = MouseCapture.Restorable(_mouseMode);
        _tookCursor = false;
    }

    // A pad confirm is an edge and the action it runs takes the board away in the same frame, so
    // the cursor's row wears the rollover strip; the held frame is the pointer's alone, drawn while
    // its button is down on the strip it took hold of.
    private void Compose()
    {
        _sinceCompose = 0d;
        var readout = _readout();
        var board = PauseScreens.For(_sheet, readout, _menu?.Index ?? 0, _pointer.Held, _pointer.At);
        _view?.Show(
            Under is { } under ? Over(under, board, readout.Icons) : board,
            _sheet.InstantAction ? BoardPalette.EscapeBlackboard : BoardPalette.Escape,
            string.Empty,
            string.Empty);
    }
}
