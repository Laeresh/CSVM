using System;
using System.Collections.Generic;
using CSVM.Display;
using CSVM.Flight.Modes;
using CSVM.UI.Boards;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Screens;

/// <summary>
/// The shared pause board and its menu, on <see cref="ResultsBoard"/>'s WHOLE-window chrome, since
/// pausing stops the game for everybody at once. It does not take that board's shell: pausing is a
/// held clock, not an ended run, so it follows <see cref="PauseState.Changed"/> instead. It names
/// the pausing player in their own <see cref="SplitScreen.PlayerColor"/> and hands them the cursor,
/// since <see cref="PauseState"/> lets only that player resume. Everyone else's input is ignored
/// rather than fighting over a cursor whose Restart and Exit decide the whole session. The pauser's
/// mouse shares that cursor on <see cref="BoardMenuPointer"/>'s rule when they hold the keyboard seat.
/// </summary>
public sealed partial class PauseBoard : Control
{
    // The board's sizes, chrome type scale rungs at the results boards' 720p reference, scaled by
    // window height. The heading is VersusBoard's, so a shared board reads as one screen.
    private static readonly float TitleFont = ChromeType.InReference(ChromeSize.Heading, ResultsBoard.ReferenceHeight);
    private static readonly float ContextFont = ChromeType.InReference(ChromeSize.Text, ResultsBoard.ReferenceHeight);

    // The owner's pointer over the rows. A flight's released capture leaves the pointer at the
    // window's middle, where the rows stand, so its first sight marks a row and moves nothing.
    private readonly BoardMenuPointer _pointer = new() { SettlesFirstSight = true };

    private PauseState _state = null!;
    private string _exitLabel = "";
    private Func<int, MenuInput> _inputFor = null!;
    private CenterContainer _center = null!;
    private PanelContainer? _panel;
    private BoardMenuHost? _host;
    private MenuInput? _input;

    /// <summary>Rerun the running mode in place, chosen from the menu. Null leaves the row off, as
    /// <see cref="Preferences"/> does: a network guest cannot restart its host's flight.</summary>
    public Action? Restart { get; set; }

    /// <summary>Leave the session, chosen from the menu.</summary>
    public Action? Exit { get; set; }

    /// <summary>Hand the pausing player's pane to a free camera over the frozen world, chosen from
    /// the menu. The session suspends this board for the duration and brings it back on Escape;
    /// the halt is never dropped, so the world stays the still frame it already is.</summary>
    public Action? PhotoMode { get; set; }

    /// <summary>Open the options over the pause, the same <c>Menu.Original.PausePreferences</c> leaf the
    /// Original sheet's PREFERENCES strip opens. ⚠ Null leaves the row off the menu rather than
    /// offering a row that does nothing. It is therefore read at every fresh pause and set before the
    /// board sees one.</summary>
    public Action? Preferences { get; set; }

    /// <summary>The pointer in canvas pixels and whether its button is down, or null for no pointer
    /// this frame. Defaults to the pausing seat's mouse, which only the keyboard seat holds. A pad
    /// player's pause is then driven by the pad alone. A suite replaces it to point by hand.</summary>
    public Func<(float X, float Y, bool Pressed)?> PointerSource { get; set; } = () => null;

    /// <summary>The row the cursor stands on, or -1 before the first pause.</summary>
    public int FocusedRow => _host?.Menu.Index ?? -1;

    /// <summary>The menu's rows as drawn, for a suite that reads or points at them.</summary>
    public BoardMenuView? Rows => _host?.View;

    /// <summary>Builds the (hidden) board and subscribes to the shared pause state. Add it to a
    /// CanvasLayer above the splitscreen panes; it wakes on <see cref="PauseState.Changed"/> and
    /// hides itself the same way. <paramref name="inputFor"/> answers with a player's own menu
    /// reader, which is what binds the cursor to the pauser.</summary>
    public static PauseBoard Build(PauseState state, bool exitsToMenu, Func<int, MenuInput> inputFor)
    {
        var board = new PauseBoard
        {
            _state = state,
            _exitLabel = exitsToMenu ? Lines.Text("board.menu") : ResultsBoard.QuitLabel,
            _inputFor = inputFor,
        };
        board._center = ResultsBoard.BuildShell(board);
        board.PointerSource = board.SeatPointer;
        state.Changed += board.OnChanged;
        return board;
    }

    public override void _ExitTree() => _state.Changed -= OnChanged;

    /// <summary>Re-reads the pointer's button and drops any row a press had taken hold of. The
    /// session calls it when a screen that stood over this board closes. ⚠ Do not skip it: the
    /// button still down from that screen's last click would fire the row under the pointer.</summary>
    public void Reprime() => _pointer.Prime(PointerSource()?.Pressed ?? false);

    public override void _Process(double delta)
    {
        // Track the window (resizable) so the backdrop always covers it, VersusBoard's same rule.
        Position = Vector2.Zero;
        Size = GetViewportRect().Size;

        if (!Visible || _host is not { } host)
            return;
        host.Poll((float)delta);
        // The poll may have run an action that took the board away, and then the pointer reads nothing.
        if (Visible && _pointer.Step(host.Menu, PointerSource(), host.View.RowAt))
            host.View.Refresh();
    }

    private void OnChanged()
    {
        if (_state.Paused)
            Populate();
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
            case BoardMenuItem.Preferences:
                Preferences?.Invoke();  // and so is the options leaf, which stands over this board
                break;
            case BoardMenuItem.Restart when Restart is { } restart:
                _state.ForceResume();   // the rerun runs against a live clock, not a held one
                restart();
                break;
            case BoardMenuItem.Exit:
                Exit?.Invoke();
                break;
        }
    }

    private void Populate()
    {
        // Whole window, not a pane, scales on window height alone, same reason VersusBoard does.
        float s = Mathf.Max(0.5f, Size.Y > 0f ? Size.Y / ResultsBoard.ReferenceHeight : 1f);
        var body = ResultsBoard.RebuildPanel(_center, ref _panel, s);

        // OwnerPlayerIndex is captured once here (Populate runs only from a fresh pause), so the
        // board keeps naming the player who paused even if ownership were ever cleared underneath it.
        int owner = _state.OwnerPlayerIndex;
        string ownerTag = Net.NetSeats.PlayerTag(owner);
        var ownerColor = SplitScreen.PlayerColor(owner);

        body.AddChild(ResultsBoard.Centered(ResultsBoard.Label(Lines.Text("board.paused"), (int)(TitleFont * s), ResultsBoard.TitleColor)));
        body.AddChild(ResultsBoard.Centered(ResultsBoard.Label(Lines.Format("board.paused_by", ownerTag), (int)(ContextFont * s), ownerColor)));

        // A fresh menu each pause: the cursor starts on Resume, so a stray confirm on a board that
        // just appeared cannot restart or leave the session. The owner's own reader drives it, and
        // the options row stands only where a leaf was built for it to open.
        var rows = new List<(BoardMenuItem Item, string Label)>
        {
            (BoardMenuItem.Resume, Lines.Text("board.resume")),
            (BoardMenuItem.Photo, Lines.Text("board.photo")),
        };
        if (Preferences != null)
        {
            rows.Add((BoardMenuItem.Preferences, Lines.Text("board.preferences")));
        }

        if (Restart != null)
        {
            rows.Add((BoardMenuItem.Restart, Lines.Text("board.restart")));
        }

        rows.Add((BoardMenuItem.Exit, _exitLabel));
        var menu = new BoardMenu(dismissable: true, rows.ToArray());
        menu.Activated += OnActivated;
        menu.Dismissed += () => _state.ForceResume();
        // No control hints under it, since the original's pause sheet carries none.
        _input = _inputFor(owner);
        _host = BoardMenuHost.Build(menu, _input, s, legend: false);
        body.AddChild(_host.View);
        _pointer.Prime(PointerSource()?.Pressed ?? false);
    }

    // The pausing seat's mouse in canvas pixels. Only a seat that reads the keyboard holds one
    // (MenuInput's rule for seat 0), and a captured pointer reports no position worth pointing with.
    // The theater screen's pointer stands in for it under a headset, captured mouse or not.
    private (float X, float Y, bool Pressed)? SeatPointer()
    {
        if (_input is not { Keyboard: true } || !IsInsideTree())
            return null;
        if (ScreenPointer.Overrides(out var stand))
        {
            if (stand is not { } laser)
                return null;
            var on = GetCanvasTransform().AffineInverse() * laser.At;
            return (on.X, on.Y, laser.Pressed);
        }

        if (Input.MouseMode == Input.MouseModeEnum.Captured)
            return null;
        var at = GetGlobalMousePosition();
        return (at.X, at.Y, Input.IsMouseButtonPressed(MouseButton.Left));
    }
}
