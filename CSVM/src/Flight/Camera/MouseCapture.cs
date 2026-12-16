using CSVM.Bindings;
using CSVM.Flight.Airframe;
using Godot;

namespace CSVM.Flight.Camera;

/// <summary>The mouse a flight seat takes from the desktop, and the virtual cursor that stands in
/// for the OS one while it holds it. A captured pointer stops reporting a position. The stick and
/// head-look are fed from relative motion instead, accumulated here into a cursor confined to the
/// pane. The stick reads it through the same offset and the same gate as the real one. Two things
/// differ: travel is scaled from mouse counts, and the centre band is wider. It is pure arithmetic
/// that a unit drives whole; <see cref="SeatMouse"/> owns the mode write and the release.
/// </summary>
public sealed class MouseCapture
{
    /// <summary>Mouse counts from the pane's middle to its edge on either axis. Full deflection is
    /// then the same hand movement whatever the pane's pixel size: 32 mm at 1600 dpi. This is the default
    /// sensitivity's travel; a seat's own divides it (<see cref="DeflectionCounts"/>). A remake-only rule, since
    /// the original read the desktop pointer; the arithmetic is in <c>docs/controls.md</c>, "Flying
    /// with the mouse".</summary>
    public const float FullDeflectionCounts = 2000f;

    /// <summary>The captured stick's centre band, as a fraction of the travel to the edge. ⚠ Wider
    /// than the decoded 0.1 on purpose, and only here: <see cref="MouseFlight.Gate"/> keeps the
    /// original's value for the desktop pointer (<see cref="Centred"/>).</summary>
    public const float CentreBand = 0.2f;

    private static readonly System.Collections.Generic.HashSet<object> Panels = new();
    private static bool? _realDisplay;
    private static bool _pointerInside;
    private static bool _theaterHolds;
    private Vector2 _pendingCursor;
    private Vector2 _pendingLook;

    /// <summary>Whether a lab panel stands open. No seat holds the mouse then, so the pointer can work the panel, and a
    /// mouse-flown stick holds where it stood (<see cref="SeatMouse"/>).</summary>
    public static bool PanelOpen => Panels.Count > 0;

    /// <summary>Whether this process's own command line is <c>--det</c> or scripted, set once by the
    /// launcher and read as <see cref="Allowed"/>'s scripted arm beside the session's spec. ⚠ A
    /// suite assembles sessions from command lines it writes itself (<c>--fly</c> among them), and
    /// those specs say nobody is scripted. A seat built from one captured the mouse on the hidden
    /// test desktop, whose <c>ClipCursor</c> still reaches the user's pointer.</summary>
    public static bool ScriptedLaunch { get; set; }

    /// <summary><see cref="DrawnPointer(bool)"/> for this process, confined on a real display in a
    /// launch nobody scripted, while the OS pointer stands over the window's client area. The
    /// display is read once, on the first call. Captured while the theater screen holds the mouse
    /// (<see cref="HoldForTheater"/>), so a board re-asserting its mode does not fight it.</summary>
    public static Input.MouseModeEnum DrawnPointerMode => _theaterHolds
        ? Input.MouseModeEnum.Captured
        : DrawnPointer(_pointerInside && Allowed(_realDisplay ??= DisplayServer.GetName() != "headless", det: false, ScriptedLaunch));

    /// <summary>Whether the mouse is held right now.</summary>
    public bool Holding { get; private set; }

    /// <summary>Where the virtual cursor stands in the pane, in pane pixels, meaningless while
    /// nothing is held.</summary>
    public Vector2 Cursor { get; private set; }

    /// <summary>The desktop mouse mode <see cref="HoldForTheater"/> reads and writes while set, as
    /// <see cref="SeatMouse.ModeForTest"/> is a seat's. Set, it also stands in for a real display.</summary>
    internal static Input.MouseModeEnum? TheaterModeForTest { get; set; }

    /// <summary>Records whether the OS pointer is over the window's client area, and moves a drawn-pointer
    /// screen's mode to match. ⚠ A title-bar click focuses the window and Godot clips a confined pointer
    /// into the client area below. The drag follows the pointer, so the window walks down the screen.
    /// The confine therefore waits until the pointer has entered the client area.</summary>
    public static void PointerInside(bool inside)
    {
        _pointerInside = inside;
        if (Input.MouseMode is Input.MouseModeEnum.Hidden or Input.MouseModeEnum.ConfinedHidden)
        {
            Input.MouseMode = DrawnPointerMode;
        }
    }

    /// <summary>One frame of the theater screen's hold on the mouse, and whether it holds it. It takes
    /// a <paramref name="wanted"/> frame with the window focused, no lab panel open and no seat flying
    /// by the mouse. ⚠ The release leaves the mode alone once a seat holds the mouse. A resume takes it for
    /// the seat first, and showing the pointer here would end that capture.</summary>
    public static bool HoldForTheater(bool wanted)
    {
        bool seat = SeatMouse.Holder != null;
        var mode = TheaterModeForTest ?? Input.MouseMode;
        if (wanted && Pads.Focused && !PanelOpen && !seat
            && (TheaterModeForTest.HasValue || Allowed(_realDisplay ??= DisplayServer.GetName() != "headless", det: false, ScriptedLaunch)))
        {
            _theaterHolds = true;
            // Every frame: a board coming up, or the load screen's question, writes a mode of its own.
            if (mode != Input.MouseModeEnum.Captured)
                SetTheaterMode(Input.MouseModeEnum.Captured);
        }
        else if (_theaterHolds)
        {
            _theaterHolds = false;
            if (!seat && mode == Input.MouseModeEnum.Captured)
                SetTheaterMode(Input.MouseModeEnum.Visible);
        }

        return _theaterHolds;
    }

    /// <summary>Whether a session may take the mouse at all. ⚠ Guarded on a real display and on
    /// nobody being at the controls: the hidden test desktop and every <c>--det</c> run must leave
    /// the mouse mode exactly as the harness set it, or a suite reads a pointer its own launch moved.
    /// <paramref name="scripted"/> is <c>SessionSpec.IsScripted</c>, which covers <c>--run-tests</c>,
    /// the screenshot goldens and every <c>--dump-*</c> report.</summary>
    public static bool Allowed(bool realDisplay, bool det, bool scripted) =>
        realDisplay && !det && !scripted;

    /// <summary>The mode a board that swapped in its own drawn pointer puts back on its close.
    /// ⚠ Never <c>Captured</c>: the pause sheet opens inside the seat's own poll, a frame before the
    /// seat lets go, so it saves the seat's capture, and its close runs at the session's deferred free,
    /// after the menu is already up. Restoring that capture leaves a menu nobody can point at. A resume
    /// needs no capture restored, since the seat takes it again on its next unhalted frame.</summary>
    public static Input.MouseModeEnum Restorable(Input.MouseModeEnum saved) =>
        saved == Input.MouseModeEnum.Captured ? Input.MouseModeEnum.Visible : saved;

    /// <summary>The mode a board that draws its own pointer hides the OS one under. Confined, the
    /// real pointer cannot leave a window whose drawn stand-in stops at its edge. ⚠ Confine only
    /// where <see cref="Allowed"/> says yes: the test desktop's <c>ClipCursor</c> reaches the
    /// user's pointer.</summary>
    public static Input.MouseModeEnum DrawnPointer(bool confine) =>
        confine ? Input.MouseModeEnum.ConfinedHidden : Input.MouseModeEnum.Hidden;

    /// <summary>The captured cursor's offset with <see cref="CentreBand"/> taken out of the middle,
    /// placed so <see cref="MouseFlight.Read"/>'s own 0.1 gate lands the band's edge on zero and the
    /// pane's edge on full deflection. The desktop pointer's offset never passes through here.
    /// </summary>
    public static Vector2 Centred(Vector2 offset) => new(Widen(offset.X), Widen(offset.Y));

    /// <summary>Mouse counts from the pane's middle to its edge at a seat's sensitivity, which
    /// divides <see cref="FullDeflectionCounts"/>: a higher setting is less hand travel, so more
    /// sensitive. Clamped to the <see cref="SensitivityScale"/> range.</summary>
    public static float DeflectionCounts(float sensitivity) =>
        FullDeflectionCounts / SensitivityScale.Clamp(sensitivity);

    /// <summary>Marks <paramref name="panel"/> shown or hidden over the flight. A lab calls it on every toggle and false on
    /// leaving the tree, so a freed panel never keeps the mouse from the seat.</summary>
    public static void Panel(object panel, bool shown)
    {
        if (shown)
            Panels.Add(panel);
        else
            Panels.Remove(panel);
    }

    /// <summary>Takes the mouse with the virtual cursor at the middle of <paramref name="pane"/>, so
    /// the stick starts centred. A lab panel's close resumes at <paramref name="at"/> instead. ⚠ Never seed
    /// it from the OS pointer. A take follows the launch or a halt, when the pointer stands on the menu
    /// button last clicked. A seed there flies that button's offset with nothing touched.</summary>
    public void Take(Vector2 pane, Vector2? at = null)
    {
        Cursor = at ?? new Vector2(Mathf.Max(pane.X, 0f), Mathf.Max(pane.Y, 0f)) * 0.5f;
        _pendingCursor = Vector2.Zero;
        _pendingLook = Vector2.Zero;
        Holding = true;
    }

    /// <summary>Gives the mouse back. The pending travel goes with it, so a later capture starts
    /// centred rather than replaying a release's last motion.</summary>
    public void Release()
    {
        Holding = false;
        _pendingCursor = Vector2.Zero;
        _pendingLook = Vector2.Zero;
    }

    /// <summary>One motion event's relative travel, banked for both consumers. Ignored while nothing
    /// is held, which is what keeps an uncaptured session reading byte for byte as before.</summary>
    public void Moved(Vector2 relative)
    {
        if (!Holding)
            return;
        _pendingCursor += relative;
        _pendingLook += relative;
    }

    /// <summary>Folds this frame's travel into the virtual cursor and returns where it now stands.
    /// The travel is in mouse counts, scaled per axis so <see cref="DeflectionCounts"/> spans the
    /// half pane. Confined to <paramref name="pane"/> the way the OS pointer was confined to the
    /// window, so pushing past an edge saturates there instead of running up a debt to travel back.
    /// </summary>
    public Vector2 StepCursor(Vector2 pane, float sensitivity = SensitivityScale.Default)
    {
        var extent = new Vector2(Mathf.Max(pane.X, 0f), Mathf.Max(pane.Y, 0f));
        var travel = _pendingCursor * (extent * 0.5f / DeflectionCounts(sensitivity));
        Cursor = new Vector2(
            Mathf.Clamp(Cursor.X + travel.X, 0f, extent.X),
            Mathf.Clamp(Cursor.Y + travel.Y, 0f, extent.Y));
        _pendingCursor = Vector2.Zero;
        return Cursor;
    }

    /// <summary>The travel since the last read, for head-look's relative law. Consumed on every
    /// call, so a frame nobody looks on banks nothing towards the next one.</summary>
    public Vector2 TakeLook()
    {
        var look = _pendingLook;
        _pendingLook = Vector2.Zero;
        return look;
    }

    private static void SetTheaterMode(Input.MouseModeEnum mode)
    {
        if (TheaterModeForTest.HasValue)
            TheaterModeForTest = mode;
        else
            Input.MouseMode = mode;
    }

    private static float Widen(float offset)
    {
        float past = Mathf.Abs(offset) - CentreBand;
        if (past <= 0f)
            return 0f;
        float gate = MouseFlight.AttitudeDeadzone;
        return Mathf.Sign(offset) * (gate + ((1f - gate) * past / (1f - CentreBand)));
    }
}
