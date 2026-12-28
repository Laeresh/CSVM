using System;
using System.Collections.Generic;
using CSVM.Display;
using CSVM.Flight.Airframe;
using CSVM.Flight.Modes;
using CSVM.UI.Boards;
using CSVM.Utils;
using Godot;

namespace CSVM.Flight.Hud;

/// <summary>
/// The HUD layout editor: the halted rendered view with the HUD over it. You drag each outlined
/// element anywhere on the pane, out to its real edges. Opened over one seat's pane by
/// <see cref="Bindings.InputAction.EditHudLayout"/>; every pane previews the draft through
/// <see cref="Preview"/>. Enter saves the draft as the Custom layout, Escape drops it, and the seat's
/// pads read the menu bindings (<see cref="ApplyPad"/>). Its keys are fixed, as photo mode's are,
/// since it is modal and every seat's keys are silenced while it stands. It holds the clock with
/// <see cref="HaltReason.Editing"/>. docs/architecture/Flight.md.
/// </summary>
public sealed partial class HudLayoutEditor : Control
{
    /// <summary>How far one arrow press moves the selected element, in reference pixels.</summary>
    public const float NudgeStep = 8f;

    /// <summary>How far one arrow press under Shift moves it, in reference pixels.</summary>
    public const float FineNudgeStep = 1f;

    // The help line's size in the 1440p reference, and the outline's width.
    private const float RefHelpFont = 26f;
    private const float OutlineWidth = 2f;

    // The help line's smallest font size and its plate's side padding in pixels. Its baseline stands
    // this many line heights above the pane's bottom, on a plate of this opacity.
    private const int MinHelpFont = 12;
    private const float HelpPadding = 8f;
    private const float HelpLift = 1.5f;
    private const float HelpPlateAlpha = 0.6f;

    private static readonly Color Outline = new(1f, 1f, 1f, 0.7f);
    private static readonly Color Chosen = new(1f, 0.86f, 0.38f);
    private static readonly Color ChosenFill = new(1f, 0.86f, 0.38f, 0.15f);

    private static readonly Key[] PolledKeys =
    {
        Key.Escape, Key.Enter, Key.KpEnter, Key.Tab, Key.Left, Key.Right, Key.Up, Key.Down, Key.S, Key.O,
    };

    private readonly FlightHud _hud;
    private readonly IReadOnlyList<FlightController> _seats;
    private readonly PauseState? _pause;
    private readonly OptionsStore? _store;
    private readonly MenuInput? _pad;
    private readonly Dictionary<Key, bool> _keyPrev = new();

    // Set by Open's Load, which measures the pane and so waits until the editor stands in it.
    private HudLayout _draft = null!;
    private HudElement _selected = HudElement.LeftDials;
    private bool _dragging;
    private bool _mousePrev;
    private Vector2 _grab;

    private HudLayoutEditor(FlightHud hud, IReadOnlyList<FlightController> seats, PauseState? pause,
        OptionsStore? store, MenuInput? pad)
    {
        _hud = hud;
        _seats = seats;
        _pause = pause;
        _store = store;
        _pad = pad;
        MouseFilter = MouseFilterEnum.Ignore;
        FocusMode = FocusModeEnum.None;
        Name = "hud_layout_editor";
        SetAnchorsPreset(LayoutPreset.FullRect);
    }

    /// <summary>Fires once when the editor closes: true on a save, false on a cancel.</summary>
    public event Action<bool>? Closed;

    /// <summary>The draft the open editor shows on every pane, or null while no editor is open.</summary>
    public static HudLayout? Preview { get; private set; }

    /// <summary>The placement the editor would save.</summary>
    public HudLayout Draft => _draft;

    /// <summary>The element the arrows move, the last one grabbed or tabbed to.</summary>
    public HudElement Selected => _selected;

    /// <summary>Whether the editor still stands over its pane.</summary>
    public bool IsOpen { get; private set; } = true;

    private static string HelpText => Lines.Text("hud.layout_help");

    /// <summary>Opens the editor over <paramref name="pilot"/>'s pane, starting from the layout the
    /// panes draw now. Null, with a log line, when the session cannot take it. That is no shared
    /// pause, a halt already up, a network session, a headset, or a pane whose HUD is off. A null <paramref name="store"/> (a <c>--det</c> run) saves to no file.</summary>
    public static HudLayoutEditor? Open(FlightController pilot, IReadOnlyList<FlightController> seats,
        PauseState? pause, OptionsStore? store)
    {
        string? refused = pause == null ? "no shared pause"
            : pause.Halted ? "the session is halted"
            : pause.Overlay ? "a network session's clock cannot stop"
            : pilot.Headset != null ? "a headset flies this seat"
            : !pilot.PilotHud.CanHostLayoutEditor ? "the pane's HUD is off"
            : null;
        if (refused != null)
        {
            Log.Info("flight", $"hud layout editor: not opened, {refused}");
            return null;
        }

        var start = Active();
        var editor = new HudLayoutEditor(pilot.PilotHud, seats, pause!, store, PadsFor(pilot.LocalPlayer, pilot.Seat.PadDevices));
        pause!.Raise(HaltReason.Editing);
        foreach (var seat in seats)
        {
            seat.BeginHudEditor();
        }

        pilot.PilotHud.OpenLayoutEditor(editor);
        editor.Load(start);
        editor.PrimeKeys();
        Log.Info("flight", $"hud layout editor: open, from {editor.Draft.Format()}");
        return editor;
    }

    /// <summary>Opens the editor from the pause's options over <paramref name="pilot"/>'s pane, the
    /// pad's way in. The pause gives way to the Editing halt, so the clock never runs. It comes back to
    /// its owner when the editor closes, or at once when it cannot open.</summary>
    public static HudLayoutEditor? OpenFromPause(FlightController pilot, IReadOnlyList<FlightController> seats,
        PauseState pause, OptionsStore? store)
    {
        ArgumentNullException.ThrowIfNull(pause);
        int owner = pause.OwnerPlayerIndex;
        pause.ForceResume();
        var editor = Open(pilot, seats, pause, store);
        if (editor == null)
        {
            pause.TryToggle(owner);
            return null;
        }

        editor.Closed += _ => pause.TryToggle(owner);
        return editor;
    }

    /// <summary>Opens the editor with no flight, over a preview HUD on <paramref name="canvas"/>, the
    /// Options page's way in, driven by the menu seat's <paramref name="pad"/>. The instruments build
    /// from <paramref name="plane"/> (<see cref="FlightHud.AttachPreview"/>). Nothing halts and no seat is
    /// silenced; the caller takes the canvas down on <see cref="Closed"/>.</summary>
    public static HudLayoutEditor OpenPreview(CanvasLayer canvas, OptionsStore? store, MenuInput? pad,
        FlightHud.PreviewPlane? plane = null)
    {
        var hud = new FlightHud().AttachPreview(canvas, plane);
        var editor = new HudLayoutEditor(hud, Array.Empty<FlightController>(), null, store, pad);
        hud.OpenLayoutEditor(editor);
        editor.Load(Active());
        editor.PrimeKeys();
        Log.Info("flight", $"hud layout editor: open over the options preview, from {editor.Draft.Format()}");
        return editor;
    }

    /// <summary>The layout the running process draws by: the open editor's draft, else the setting's.</summary>
    public static HudLayout? Active() =>
        Preview ?? HudLayoutPlacement.Resolve(HudLayoutSetting.Current, HudLayoutSetting.Custom);

    /// <summary>The reader the editor takes a seat's pads through: <paramref name="localPlayer"/>'s
    /// menu bindings over <paramref name="pads"/>. The keyboard is off, since the editor polls Enter
    /// and Escape itself and each must act once.</summary>
    public static MenuInput PadsFor(int localPlayer, int[]? pads)
    {
        var pad = MenuInput.ForSessionSeat(localPlayer, pads);
        pad.Keyboard = false;
        return pad;
    }

    /// <summary>Picks up the element under <paramref name="at"/>, a pane point, the topmost first.
    /// False where none is.</summary>
    public bool Grab(Vector2 at)
    {
        var (box, pane, scale) = Frame();
        for (int i = HudLayout.Elements.Count - 1; i >= 0; i--)
        {
            var element = HudLayout.Elements[i];
            var rect = HudLayoutPlacement.Place(element, _draft, box, pane, scale);
            if (rect.HasPoint(at))
            {
                _selected = element;
                _grab = at - rect.Position;
                _dragging = true;
                return true;
            }
        }

        return false;
    }

    /// <summary>Moves the grabbed element so the point it was held by stands at <paramref name="at"/>,
    /// kept inside the pane. Nothing is grabbed, nothing moves.</summary>
    public void DragTo(Vector2 at)
    {
        if (!_dragging)
        {
            return;
        }

        var (box, pane, scale) = Frame();
        var size = HudLayoutPlacement.Place(_selected, _draft, box, pane, scale).Size;
        SetDraft(HudLayoutPlacement.MoveTo(_draft, _selected, new Rect2(at - _grab, size), box, pane, scale));
    }

    /// <summary>Lets the grabbed element go where it stands.</summary>
    public void Drop() => _dragging = false;

    /// <summary>Moves the selected element by <paramref name="referencePixels"/>, kept inside the pane.</summary>
    public void Nudge(Vector2 referencePixels)
    {
        var (box, pane, scale) = Frame();
        SetDraft(HudLayoutPlacement.Nudge(_draft, _selected, referencePixels, box, pane, scale));
    }

    /// <summary>One frame of the pads, as <paramref name="input"/> read them. A stick or d-pad step
    /// nudges the selected element by <see cref="NudgeStep"/>. A shoulder selects, Accept saves and
    /// Back cancels.</summary>
    public void ApplyPad(MenuInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.Back)
        {
            Close(save: false);
            return;
        }

        if (input.Accept)
        {
            Close(save: true);
            return;
        }

        if (input.NextTab || input.PreviousTab)
        {
            SelectNext(backward: input.PreviousTab);
        }

        if (input.MoveX != 0 || input.Move != 0)
        {
            Nudge(new Vector2(input.MoveX, input.Move) * NudgeStep);
        }
    }

    /// <summary>Selects the next element, or the previous one when <paramref name="backward"/>.</summary>
    public void SelectNext(bool backward = false)
    {
        int count = HudLayout.Elements.Count;
        int at = ((int)_selected + (backward ? count - 1 : 1)) % count;
        _selected = HudLayout.Elements[at];
    }

    /// <summary>Replaces the draft with <paramref name="layout"/> whole, the S and O keys. Null is the
    /// original, spelt from where it draws on this pane, so a save without a move keeps it there.</summary>
    public void Load(HudLayout? layout)
    {
        var (box, pane, scale) = Frame();
        SetDraft(HudLayoutPlacement.ToPane(layout, box, pane, scale));
    }

    /// <summary>Closes the editor. A save makes the draft the Custom layout, writes it to the store and
    /// posts the line in every pane. A cancel leaves the layout as it was. Either way the halt goes,
    /// every seat's keys come back with the pause edge seeded, and the panes take the layout at once.</summary>
    public void Close(bool save)
    {
        if (!IsOpen)
        {
            return;
        }

        IsOpen = false;
        _dragging = false;
        Preview = null;
        if (save)
        {
            HudLayoutSetting.SaveCustom(_draft, _store);
        }

        _hud.CloseLayoutEditor(this);
        foreach (var seat in _seats)
        {
            if (!IsInstanceValid(seat))
            {
                continue;
            }

            seat.EndHudEditor();
            seat.PilotHud.SetHudLayout(Active());
            if (save)
            {
                seat.PilotHud.PostHudLayout(HudLayoutKind.Custom);
            }
        }

        _pause?.Clear(HaltReason.Editing);
        Log.Info("flight", $"hud layout editor: {(save ? "saved" : "cancelled")}");
        Closed?.Invoke(save);
        QueueFree();
    }

    public override void _Process(double delta)
    {
        if (!IsOpen)
        {
            return;
        }

        PollMouse();
        PollKeys();
        if (IsOpen && _pad != null)
        {
            _pad.Poll((float)delta);
            ApplyPad(_pad);
        }

        QueueRedraw();
    }

    // ⚠ Do not leave the preview behind. A session torn down under an open editor would hand its
    // draft to every pane of the next one.
    public override void _ExitTree()
    {
        if (IsOpen)
        {
            Preview = null;
        }
    }

    public override void _Draw()
    {
        var (box, pane, scale) = Frame();
        var font = ThemeDB.FallbackFont;
        int size = Mathf.Max(MinHelpFont, Mathf.RoundToInt(RefHelpFont * scale));
        foreach (var element in HudLayout.Elements)
        {
            var rect = HudLayoutPlacement.Place(element, _draft, box, pane, scale);
            bool chosen = element == _selected;
            if (chosen)
            {
                DrawRect(rect, ChosenFill);
            }

            DrawRect(rect, chosen ? Chosen : Outline, filled: false, width: OutlineWidth);
        }

        var help = font.GetStringSize(HelpText, HorizontalAlignment.Left, -1, size);
        var at = new Vector2((pane.X - help.X) / 2f, pane.Y - (help.Y * HelpLift));
        var plate = new Rect2(at - new Vector2(HelpPadding, help.Y), help + new Vector2(2f * HelpPadding, help.Y * (HelpLift - 1f)));
        DrawRect(plate, new Color(0f, 0f, 0f, HelpPlateAlpha));
        DrawString(font, at, HelpText, HorizontalAlignment.Left, -1, size, Chosen);
    }

    // The pane's reading box, size and HUD scale, the frame every placement is measured in.
    private (Rect2 Box, Vector2 Pane, float Scale) Frame() =>
        (HudMetrics.ReadingBox(this), GetViewportRect().Size, HudMetrics.Scale(this));

    // ⚠ Never leave the pane's own SetHudLayout to a controller. A flight's controller follows Preview
    // every frame, but the options preview has none, and its parts would stay where they opened.
    private void SetDraft(HudLayout layout)
    {
        _draft = layout;
        Preview = layout;
        _hud.SetHudLayout(layout);
    }

    // The window's pointer in this pane's own pixels. A splitscreen pane is a SubViewport drawn by a
    // container, so the pointer is moved by the container's corner and scaled by its stretch.
    private Vector2 PaneMouse()
    {
        if (GetViewport() is SubViewport view && view.GetParent() is SubViewportContainer container)
        {
            var rect = container.GetGlobalRect();
            var stretch = rect.Size.X > 0f && rect.Size.Y > 0f ? (Vector2)view.Size / rect.Size : Vector2.One;
            return (GetTree().Root.GetMousePosition() - rect.Position) * stretch;
        }

        return GetViewport().GetMousePosition();
    }

    // The left button's press grabs, its hold drags and its release drops. Polled rather than taken as
    // GUI input, so the pointer reaches the pane whichever viewport draws it.
    private void PollMouse()
    {
        bool down = Input.IsMouseButtonPressed(MouseButton.Left);
        if (down && !_mousePrev)
        {
            Grab(PaneMouse());
        }
        else if (down && _dragging)
        {
            DragTo(PaneMouse());
        }
        else if (!down && _dragging)
        {
            Drop();
        }

        _mousePrev = down;
    }

    // ⚠ Prime before the first poll. The Shift+F2 or the A that opened the editor is still down. Every
    // key or button already held reads as no press until it is let go.
    private void PrimeKeys()
    {
        foreach (var key in PolledKeys)
        {
            _keyPrev[key] = Input.IsKeyPressed(key);
        }

        _mousePrev = Input.IsMouseButtonPressed(MouseButton.Left);
        _pad?.Prime();
    }

    private bool Pressed(Key key)
    {
        bool down = Input.IsKeyPressed(key);
        bool was = _keyPrev.TryGetValue(key, out bool prev) && prev;
        _keyPrev[key] = down;
        return down && !was;
    }

    private void PollKeys()
    {
        bool shift = Input.IsKeyPressed(Key.Shift);
        float step = shift ? FineNudgeStep : NudgeStep;
        // ⚠ Read every key of PolledKeys before any return, so each key's edge state moves every frame.
        bool escape = Pressed(Key.Escape), enter = Pressed(Key.Enter), kpEnter = Pressed(Key.KpEnter), tab = Pressed(Key.Tab);
        bool left = Pressed(Key.Left), right = Pressed(Key.Right), up = Pressed(Key.Up), down = Pressed(Key.Down);
        bool sides = Pressed(Key.S), original = Pressed(Key.O);
        if (escape)
        {
            Close(save: false);
            return;
        }

        if (enter || kpEnter)
        {
            Close(save: true);
            return;
        }

        if (tab)
            SelectNext(backward: shift);
        if (sides)
            Load(HudLayoutPlacement.Sides);
        if (original)
            Load(null);
        var move = new Vector2((right ? step : 0f) - (left ? step : 0f), (down ? step : 0f) - (up ? step : 0f));
        if (move != Vector2.Zero)
            Nudge(move);
    }
}
