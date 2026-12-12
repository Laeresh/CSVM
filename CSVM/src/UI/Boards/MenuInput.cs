using System;
using System.Collections.Generic;
using CSVM.Bindings;
using CSVM.Display;
using CSVM.Flight.Airframe;
using CSVM.Sticks;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Boards;

/// <summary>
/// One launchscreen player's input source: the keyboard (player 1 only) and that player's own
/// gamepads. Each resolves through the named-action seam per player, with edge detection and auto-repeat.
/// ⚠ Do not move <see cref="SignOnPressed"/>, <see cref="SignOffPressed"/> or
/// <see cref="JoinPressed"/> off raw device state, to Godot's input map or its focus system.
/// Each answers "which pad did that", which no OR across a seat's bindings can.
/// The <see cref="Prime"/> call seeds the edge flags from the current state, so a held button is no fresh press.
/// </summary>
public sealed class MenuInput
{
    /// <summary>The identity this seat's pad bindings sit on. A placeholder like
    /// <see cref="DefaultBindings.AnyPad"/>, because a menu seat reads a SET of pads (player 1 holds
    /// every unclaimed one) rather than one device, and no binding may store a connection index.
    /// <see cref="SeatDeviceState"/> is what answers for it.</summary>
    public static readonly DeviceId SeatPads = DeviceId.Joypad("menu-seat");

    /// <summary>Whether this player also flies the keyboard (player 1 only).</summary>
    public bool Keyboard;

    /// <summary>Whether the screen showing is taking typed text from this player's keyboard. The
    /// letter aliases below (W/A/S/D, Space, L, P) then read as dead, because otherwise typing a
    /// name would also walk the cursor and confirm the screen. The arrows, Enter and Escape stay
    /// live, and the pad is untouched: it types nothing and so collides with nothing.</summary>
    public bool TextEntry;

    /// <summary>Whether <see cref="Hint"/> names the pad side whatever the seat last pressed, the
    /// <c>--debug-pad-hints</c> capture's switch: a scripted run presses nothing, so it reads the keys.</summary>
    public bool PadHints;

    /// <summary>The gamepad devices this player reads, or null for every connected pad, the same
    /// binding <see cref="CSVM.Flight.Airframe.FlightController"/> takes. A joined player has exactly
    /// one, the pad they signed on with. Player 1 holds every pad nobody has claimed, since phantom
    /// joypads can occupy the early slots and <c>pads[0]</c> would leave a real controller dead.
    /// Idle devices read as zero, so reading several is safe.</summary>
    public int[]? Pads = Array.Empty<int>();

    // Results of the last Poll, valid until the next one.
    public int Move;        // −1 up, +1 down, 0 none (auto-repeat already applied)
    /// <summary>−1 left, +1 right, 0 none (auto-repeat already applied), a second, independent
    /// axis from <see cref="Move"/> so a screen can carry a list cursor (vertical) and a numeric
    /// stepper (horizontal) at once, the way the Instant Action wizard's mission-type screen reads
    /// mission choice and lives together.</summary>
    public int MoveX;
    /// <summary>The pad's own halves of the two cursor axes, without the keyboard. A screen whose
    /// keyboard is typing text reads these instead: W, A, S and D are letters there, so the
    /// combined axes above would move the cursor on every second character typed.</summary>
    public int PadMove;

    /// <summary>The horizontal twin of <see cref="PadMove"/>, same reason.</summary>
    public int PadMoveX;

    /// <summary>The characters typed since the last poll, "" for none, keyboard only, one per press.
    /// Read off <see cref="TypedText.Live"/>, so each is the character the pilot's own keyboard
    /// layout produced, where a polled key would name only a US key position.</summary>
    public string Typed = string.Empty;

    /// <summary>Backspace pressed this frame (edge), the deletion half of <see cref="Typed"/>.</summary>
    public bool Erase;

    /// <summary>A paste chord pressed since the last poll (edge), keyboard only. The box that takes
    /// it reads <see cref="Clipboard"/>.</summary>
    public bool Paste;

    /// <summary>Whether this poll moved the seat from one device to the other, a board hint's cue to
    /// recompose. The rule and the counting are <see cref="ActiveDevice"/>'s, the same handover the
    /// flight prompts follow.</summary>
    public bool DeviceMoved;

    public bool Accept;     // pressed this frame (edge)

    /// <summary><see cref="Accept"/> with no keyboard key behind it, so a pad's or a stick's. A text
    /// field raises the on-screen keyboard for it rather than taking it as Enter.</summary>
    public bool KeylessAccept;

    public bool Back;       // pressed this frame (edge)
    /// <summary>Back on the pad alone, without Escape, for a reader whose Escape is already spoken
    /// for elsewhere. A board menu's is: Escape toggles the pause that owns the board, so reading
    /// it here as well would toggle twice on one press.</summary>
    public bool PadBack;
    public bool Start;      // pressed this frame (edge)

    /// <summary>Open the loadout for whatever this screen is about (edge). Y is free in menu
    /// context, nothing else here reads it, and its only other use is in flight, so it can mean
    /// one thing everywhere the menu offers a fit to edit.</summary>
    public bool Loadout;

    /// <summary>Clear the highlighted control on a rebinding page (edge): Delete or Backspace, or the
    /// loadout gesture from a pad or a stick. The loadout's own key is left out, since a letter is no
    /// key a player reaches for to clear something.</summary>
    public bool Unbind;

    /// <summary>Open the Instant Action Table of Contents (edge). INVENTED: the original picks a
    /// preset with a mouse on a list that shares its page with the dropdowns, so there is no
    /// decoded button here. X is the last free face button in menu context.</summary>
    public bool Presets;

    /// <summary>Step to the previous or the next tab (edges): Page Up and Page Down, the pad's left
    /// and right shoulder. Neither fires while <see cref="TextEntry"/> holds, so a field that has the
    /// keyboard cannot lose its page under the player.</summary>
    public bool PreviousTab;

    /// <summary>The forward half of <see cref="PreviousTab"/>.</summary>
    public bool NextTab;

    /// <summary>Step a page's filter back or on (edges): the pad's left and right trigger. Under <see cref="PreviousTab"/>'s
    /// text entry rule.</summary>
    public bool PreviousFilter;

    /// <summary>The forward half of <see cref="PreviousFilter"/>.</summary>
    public bool NextFilter;

    /// <summary>−1 toward a list's head, +1 toward its foot, 0 none (auto-repeat already applied). It is the
    /// right stick's vertical, which scrolls a menu's list without moving the cursor.</summary>
    public int Scroll;

    // Auto-repeat while a direction is held. Confirmed
    // at the controls: join/lock feel reads right at 2P and 4P, no retune owed.
    private const float RepeatInitial = 0.42f;   // s before the first repeat
    private const float RepeatInterval = 0.12f;  // s between repeats after that

    // A held scroll runs quicker than the cursor, being a read through a page rather than a pick.
    private const float ScrollInitial = 0.25f;
    private const float ScrollInterval = 0.06f;

    // The keys that type a character on a US layout, which text entry takes off the cursor
    // bindings. The characters themselves come from TypedText, not from these keys.
    private static readonly Key[] TextKeys = BuildTextKeys();

    // One timing rule for both cursor axes, shared with TapHoldButton's hold instead of a pair of
    // hand-rolled timer fields.
    private readonly HoldToRepeat _repeat = new(RepeatInitial, RepeatInterval);
    private readonly HoldToRepeat _repeatX = new(RepeatInitial, RepeatInterval);
    private readonly HoldToRepeat _repeatPad = new(RepeatInitial, RepeatInterval);
    private readonly HoldToRepeat _repeatPadX = new(RepeatInitial, RepeatInterval);
    private readonly HoldToRepeat _repeatScroll = new(ScrollInitial, ScrollInterval);

    // This seat's hardware, as the binding model addresses it. Deliberately not exposed: it answers
    // for SeatPads and nothing else, so a rebinding screen capturing a Flight or Camera control
    // through it would read every pad as false. A screen builds its own reader per context
    // (SeatCaptureDevices) from the identity that context's rows sit on.
    private readonly SeatDeviceState _devices;

    // The same seat with its pads muted, which is the only way to read the keyboard half on its own:
    // a reader over the live state sees both halves at once and could never say which one moved.
    private readonly SeatDeviceState _padMuted;

    // The seat read three ways on one tick: keyboard live, keyboard minus the typeable keys, and
    // the pad alone. Three seats over two maps rather than one, because the pad-only twins and the
    // text-entry aliasing are both narrower readings of the same bindings.
    private readonly PlayerActions _keys;
    private readonly PlayerActions _padOnly;

    // The keyboard half alone, over the pad-muted state, and which side the hints name. The flight
    // sticks alone tell the hints a stick's press from a gamepad's.
    private readonly PlayerActions _keysOnly;
    private readonly PlayerActions _sticksOnly;
    private readonly StickSplit _sticksAlone;
    private readonly ActiveDevice _device = new();

    // The stick profiles this seat's menu rows follow, asked per tick so a set started after this
    // seat is still followed.
    private readonly Func<StickProfileSet?> _stickProfiles;

    private PlayerActions _typingKeys;

    // Whichever of the two keyboard seats TextEntry selected this tick.
    private PlayerActions _live;

    // A rebind landed on Map, so the text-entry reading (a clone with the typeable keys dropped) is
    // stale and is rebuilt on the next read rather than on every one.
    private bool _typingStale;

    // How far into TypedText.Live this seat has read, its pastes too, and the frame it last read on.
    private long _typedMark = TypedText.Live.Count;
    private long _pasteMark = TypedText.Live.Pastes;
    private ulong _typedFrame = TypedText.Live.Frame;

    private bool _acceptPrev, _backPrev, _padBackPrev, _startPrev, _loadoutPrev, _presetsPrev;
    private bool _erasePrev, _unbindPrev, _previousTabPrev, _nextTabPrev, _previousFilterPrev, _nextFilterPrev;
    private int _dirPrev, _dirXPrev, _dirPadPrev, _dirPadXPrev, _scrollPrev;

    // The stick profile revision this seat's menu rows were last merged from.
    private int _stickRevision = -1;

    // The player this seat loaded the keymap of, 0 until LoadSavedKeymap. Sticks read only for
    // player 1, so a seat that never learns its player, or a joined one, reads none.
    private int _player;

    /// <summary>A seat over the live stick roster and profiles. Only player 1 reads the sticks, once
    /// <see cref="LoadSavedKeymap"/> has named the player.</summary>
    public MenuInput()
        : this(() => StickPump.Roster, () => StickProfiles.Live)
    {
    }

    /// <summary>A seat over the stick roster and profile set given, for a suite with a fake stick.
    /// The <paramref name="player"/> argument seats it without <see cref="LoadSavedKeymap"/>, which
    /// would read the user's keymap folder.</summary>
    public MenuInput(Func<StickRoster?> sticks, Func<StickProfileSet?> stickProfiles, int player = 0)
    {
        ArgumentNullException.ThrowIfNull(sticks);
        _stickProfiles = stickProfiles ?? throw new ArgumentNullException(nameof(stickProfiles));
        _player = player;
        var stickState = new StickDeviceState(() => _player - 1, sticks);
        _devices = new SeatDeviceState(SeatPads, () => Pads, sticks: stickState);
        _padMuted = new SeatDeviceState(SeatPads, () => Pads, readsPads: false);
        var map = DefaultBindings.MapFor(InputContext.Menu, SeatPads);

        // The keyboard gate follows the Keyboard field per tick (ReadDevices), not the value it
        // holds here: every caller sets it in an object initializer, after this runs.
        _keys = new PlayerActions(map, true);
        _typingKeys = new PlayerActions(TypingMap(map), true);
        _padOnly = new PlayerActions(map, false);
        _keysOnly = new PlayerActions(map, true);
        _sticksOnly = new PlayerActions(map, false);
        _sticksAlone = StickSplit.SticksOnly(_devices);
        _live = _keys;
    }

    /// <summary>The keys that type a character on a US layout: letters, digits, space and the
    /// punctuation row. <see cref="TypingMap"/> drops every binding on one of them.</summary>
    public static IReadOnlyList<Key> TypeableKeys => TextKeys;

    /// <summary>The text a paste inserts, read when a box takes a <see cref="Paste"/>. A seam so a
    /// suite can hand a box its clipboard without writing the pilot's own.</summary>
    public static Func<string> Clipboard { get; set; } = DisplayServer.ClipboardGet;

    /// <summary>This seat's live menu keymap, the object a rebinding screen edits. Editing it moves
    /// the bindings this poller reads on its next frame, since the readers hold the map itself; call
    /// <see cref="RebindsApplied"/> afterwards so the text-entry reading is rebuilt too.</summary>
    public ActionMap Map => _keys.Map;

    /// <summary>The single pad this player is bound to, or −1 when it has none or several
    /// (player 1's unclaimed set), for logging and the join bookkeeping.</summary>
    public int Pad => Pads is { Length: 1 } ? Pads[0] : -1;

    /// <summary>Which side of this seat's hardware a control hint names, moved by the seat's own
    /// last real input. A seat with no keyboard reads the pad for the whole session.</summary>
    public DeviceSide Device => _device.Side;

    /// <summary>A short description of what drives this player, for the menu's join strip.</summary>
    public string DeviceLabel
    {
        get
        {
            string pads = Pads == null ? Lines.Text("lobby.any_pad")
                : Pads.Length == 0 ? ""
                : Pads.Length == 1 ? Lines.Format("lobby.pad", Pads[0]) : Lines.Format("lobby.pads", Pads.Length);
            if (Keyboard)
                return pads.Length == 0 ? Lines.Text("lobby.keyboard") : Lines.Format("lobby.keyboard_and", pads);
            return pads.Length == 0 ? Lines.Text("lobby.no_device") : pads;
        }
    }

    /// <summary>Whether a key event is a paste chord: Ctrl+V (Cmd+V on macOS) or Shift+Insert, the
    /// two a Windows edit box pastes on. AltGr arrives as Ctrl and Alt together, so a chord carrying
    /// Alt is a layout's third level rather than a paste.</summary>
    public static bool IsPasteChord(InputEventKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!key.Pressed || key.Echo || key.AltPressed)
        {
            return false;
        }

        return (key.Keycode == Key.V && key.IsCommandOrControlPressed() && !key.ShiftPressed)
            || (key.Keycode == Key.Insert && key.ShiftPressed && !key.CtrlPressed);
    }

    /// <summary>Whether a key event is a copy chord: Ctrl+C (Cmd+C on macOS) or Ctrl+Insert, under
    /// <see cref="IsPasteChord"/>'s rule for Alt. A hosting door copies its address on it.</summary>
    public static bool IsCopyChord(InputEventKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!key.Pressed || key.Echo || key.AltPressed || key.ShiftPressed)
        {
            return false;
        }

        return (key.Keycode == Key.C && key.IsCommandOrControlPressed())
            || (key.Keycode == Key.Insert && key.CtrlPressed);
    }

    /// <summary>The board reader a flight session gives the player at zero-based
    /// <paramref name="playerIndex"/>. It reads the keyboard for the first player only, the pads
    /// <paramref name="pads"/> names, and that player's saved menu keymap. Loading the keymap is what
    /// seats it, so the first player's pause menus read the sticks and follow the stick profiles.
    /// </summary>
    public static MenuInput ForSessionSeat(int playerIndex, int[]? pads) =>
        ForSessionSeat(playerIndex, pads, () => StickPump.Roster, () => StickProfiles.Live);

    /// <summary>The same seat over the stick roster and profile set given, for a suite.</summary>
    public static MenuInput ForSessionSeat(
        int playerIndex, int[]? pads, Func<StickRoster?> sticks, Func<StickProfileSet?> stickProfiles)
    {
        var input = new MenuInput(sticks, stickProfiles) { Keyboard = playerIndex == 0, Pads = pads };
        input.LoadSavedKeymap(playerIndex + 1);
        return input;
    }

    /// <summary>Whether a pad is pressing Start, the join board's cast-off gesture on the captain's
    /// pad. Static because a pad has no player (and therefore no <see cref="MenuInput"/>) until it
    /// signs on; the caller edge-detects per device. Gated like every other pad read, so nothing
    /// fires while the window is in the background.</summary>
    public static bool JoinPressed(int pad) =>
        !CSVM.Bindings.Pads.InputBlocked && Input.IsJoyButtonPressed(pad, JoyButton.Start);

    /// <summary>Whether a pad is pressing A, the join board's sign-on gesture. Raw and static for
    /// the reason <see cref="JoinPressed"/> is: the pad has no player until it signs on, so no
    /// seat's bindings can answer for it.</summary>
    public static bool SignOnPressed(int pad) =>
        !CSVM.Bindings.Pads.InputBlocked && Input.IsJoyButtonPressed(pad, JoyButton.A);

    /// <summary>Whether a pad is pressing B, the board's sign-off gesture. Raw for the same reason:
    /// the answer must name the pad that moved, not the seat that holds it.</summary>
    public static bool SignOffPressed(int pad) =>
        !CSVM.Bindings.Pads.InputBlocked && Input.IsJoyButtonPressed(pad, JoyButton.B);

    /// <summary>One frame of one cursor axis: a fresh press or a direction flip fires immediately
    /// and arms the initial delay, a held direction repeats on the timer, and letting go releases
    /// it. Public so the d-pad shape unit-tests (the repo takes public members over
    /// InternalsVisibleTo); it reads no device itself.</summary>
    public static int StepAxis(int dir, ref int prev, HoldToRepeat repeat, float dt)
    {
        int move = 0;
        if (dir != prev)
        {
            if (dir != 0)
            {
                move = dir;
                repeat.Press();
            }
            else
            {
                repeat.Release();
            }
        }
        else if (dir != 0 && repeat.Tick(dt))
        {
            move = dir;
        }

        prev = dir;
        return move;
    }

    /// <summary>One cursor axis out of a resolved seat: negative wins a frame where both ends are
    /// held, which is the order the raw reads had. Public for the mapping unit tests, like
    /// <see cref="StepAxis"/>; it reads no device itself.</summary>
    public static int Dir(PlayerActions actions, InputAction negative, InputAction positive)
    {
        ArgumentNullException.ThrowIfNull(actions);
        return actions.Held(negative) ? -1 : actions.Held(positive) ? 1 : 0;
    }

    /// <summary>The menu keymap with every binding on a typeable key dropped, which is what
    /// <see cref="TextEntry"/> reads. A letter bound to a cursor action would otherwise walk the
    /// cursor on every second character typed into a name field. The rule is the key's typeability
    /// rather than a fixed list, so it still holds after a rebind.</summary>
    public static ActionMap TypingMap(ActionMap full)
    {
        ArgumentNullException.ThrowIfNull(full);
        var map = full.Clone();
        foreach (var action in DefaultBindings.ActionsIn(InputContext.Menu))
        {
            foreach (var binding in full.Bindings(action))
            {
                if (binding.Device.Kind == DeviceKind.Keyboard && Array.IndexOf(TextKeys, (Key)binding.Control.Index) >= 0)
                    map.Unassign(action, binding);
            }
        }

        return map;
    }

    /// <summary>Told after a rebinding screen edits <see cref="Map"/>, so the text-entry reading is
    /// rebuilt from the new bindings. Without it a control rebound onto a letter would stay live
    /// while a name is being typed, which is the collision <see cref="TypingMap"/> exists to stop.
    /// </summary>
    public void RebindsApplied() => _typingStale = true;

    /// <summary>One control hint for this seat, <paramref name="template"/>'s <c>%1</c> slot filled
    /// with the binding of <paramref name="action"/> the seat's own device reaches, in words or a glyph.
    /// Empty where this seat reaches none, which leaves the hint off rather than naming a control the
    /// player does not have. Without <paramref name="otherSide"/> only the side last pressed is named,
    /// so a keyboard player is never shown a pad's control.</summary>
    public ControlLine Hint(string template, InputAction action, bool otherSide = true) =>
        ControlLine.For(template, Map, action, PadHints ? DeviceSide.Pad : _device.Side, Keyboard, _device.OnStick, otherSide);

    /// <summary>Puts this seat on the menu keymap <paramref name="player"/> saved, in place, so the
    /// map this poller's readers hold is the one that changed. Anything the file does not carry
    /// stays at its shipped default, and under the launch gate no file is read at all
    /// (<see cref="LaunchBindings"/>). Called once the seat knows which player it is. Player 1 also
    /// reads the sticks, and its stick rows follow the active stick profiles from then on.</summary>
    public void LoadSavedKeymap(int player)
    {
        _player = player;
        Map.Fill(LaunchBindings.Map(player, InputContext.Menu, SeatPads, readsKeyboard: true));
        RebindsApplied();
    }

    /// <summary>Reads this player's devices and fills the result fields.</summary>
    public void Poll(float dt)
    {
        ReadDevices();
        DeviceMoved = _device.Observe(_keysOnly.Current, _padOnly.Current, Keyboard, _sticksOnly.Current);
        Move = StepAxis(RawDir(), ref _dirPrev, _repeat, dt);
        MoveX = StepAxis(RawDirX(), ref _dirXPrev, _repeatX, dt);
        PadMove = StepAxis(RawPadDir(), ref _dirPadPrev, _repeatPad, dt);
        PadMoveX = StepAxis(RawPadDirX(), ref _dirPadXPrev, _repeatPadX, dt);
        Scroll = StepAxis(RawScroll(), ref _scrollPrev, _repeatScroll, dt);
        PollText();

        bool accept = RawAccept();
        Accept = accept && !_acceptPrev;
        _acceptPrev = accept;
        KeylessAccept = Accept && !_keysOnly.Held(InputAction.MenuAccept);

        bool back = RawBack();
        Back = back && !_backPrev;
        _backPrev = back;

        bool padBack = RawPadBack();
        PadBack = padBack && !_padBackPrev;
        _padBackPrev = padBack;

        bool start = RawStart();
        Start = start && !_startPrev;
        _startPrev = start;

        bool loadout = RawLoadout();
        Loadout = loadout && !_loadoutPrev;
        _loadoutPrev = loadout;

        bool presets = RawPresets();
        Presets = presets && !_presetsPrev;
        _presetsPrev = presets;

        // The edge is tracked under text entry too, so a shoulder held as the field lets go is not a
        // fresh press then.
        bool previousTab = RawPreviousTab();
        PreviousTab = previousTab && !_previousTabPrev && !TextEntry;
        _previousTabPrev = previousTab;

        bool nextTab = RawNextTab();
        NextTab = nextTab && !_nextTabPrev && !TextEntry;
        _nextTabPrev = nextTab;

        bool previousFilter = _live.Held(InputAction.MenuPreviousFilter);
        PreviousFilter = previousFilter && !_previousFilterPrev && !TextEntry;
        _previousFilterPrev = previousFilter;

        bool nextFilter = _live.Held(InputAction.MenuNextFilter);
        NextFilter = nextFilter && !_nextFilterPrev && !TextEntry;
        _nextFilterPrev = nextFilter;

        bool unbind = RawUnbind();
        Unbind = unbind && !_unbindPrev;
        _unbindPrev = unbind || Utils.LoadGate.Closed;
    }

    /// <summary>Seeds the edge flags from the current state (no press is reported for anything
    /// already held) and clears the last results.</summary>
    public void Prime()
    {
        ReadDevices();
        _acceptPrev = RawAccept();
        _backPrev = RawBack();
        _padBackPrev = RawPadBack();
        _startPrev = RawStart();
        _loadoutPrev = RawLoadout();
        _presetsPrev = RawPresets();
        _previousTabPrev = RawPreviousTab();
        _nextTabPrev = RawNextTab();
        _previousFilterPrev = _live.Held(InputAction.MenuPreviousFilter);
        _nextFilterPrev = _live.Held(InputAction.MenuNextFilter);
        _unbindPrev = RawUnbind() || Utils.LoadGate.Closed;
        _dirPrev = RawDir();
        if (_dirPrev != 0)
            _repeat.Press();
        else
            _repeat.Release();
        Move = 0;
        _dirXPrev = RawDirX();
        if (_dirXPrev != 0)
            _repeatX.Press();
        else
            _repeatX.Release();
        MoveX = 0;
        _scrollPrev = RawScroll();
        if (_scrollPrev != 0)
            _repeatScroll.Press();
        else
            _repeatScroll.Release();
        Scroll = 0;
        PrimePadAxes();
        PrimeText();
        // Seeds the handover's own counts too, so a button still held from whatever raised this
        // screen is not read as the press that hands the hints to the other device.
        _device.Observe(_keysOnly.Current, _padOnly.Current, Keyboard, _sticksOnly.Current);
        Accept = KeylessAccept = Back = PadBack = Start = Loadout = Presets = Unbind = DeviceMoved = false;
        PreviousTab = NextTab = PreviousFilter = NextFilter = false;
    }

    // The letters, the digit row, the space bar and then the punctuation, in that order. The
    // punctuation is every printable non-alphanumeric key a US layout reports unshifted.
    private static Key[] BuildTextKeys()
    {
        var keys = new List<Key>();
        for (Key k = Key.A; k <= Key.Z; k++)
            keys.Add(k);
        for (Key k = Key.Key0; k <= Key.Key9; k++)
            keys.Add(k);
        keys.Add(Key.Space);
        keys.AddRange(new[]
        {
            Key.Apostrophe, Key.Comma, Key.Minus, Key.Period, Key.Slash, Key.Semicolon,
            Key.Equal, Key.Bracketleft, Key.Backslash, Key.Bracketright, Key.Quoteleft,
        });
        return keys.ToArray();
    }

    // The pad-only axes' half of Prime, kept together so neither can be seeded and the other not.
    private void PrimePadAxes()
    {
        _dirPadPrev = RawPadDir();
        if (_dirPadPrev != 0)
            _repeatPad.Press();
        else
            _repeatPad.Release();
        _dirPadXPrev = RawPadDirX();
        if (_dirPadXPrev != 0)
            _repeatPadX.Press();
        else
            _repeatPadX.Release();
        PadMove = PadMoveX = 0;
    }

    // A character typed before the screen opened must not land in its field.
    private void PrimeText()
    {
        _typedMark = TypedText.Live.Count;
        _pasteMark = TypedText.Live.Pastes;
        _typedFrame = TypedText.Live.Frame;
        _erasePrev = KeyDown(Key.Backspace) || Utils.LoadGate.Closed;
        Typed = string.Empty;
        Erase = Paste = false;
    }

    // What the keyboard typed since the last poll, plus Backspace. A seat that missed a frame
    // (a pause board opened over a flight) drops what arrived meanwhile, as a prime would.
    private void PollText()
    {
        ulong frame = TypedText.Live.Frame;
        bool reading = frame - _typedFrame <= 1;
        _typedFrame = frame;
        string typed = TypedText.Live.Since(ref _typedMark);
        Typed = Keyboard && reading ? typed : string.Empty;
        bool pasted = TypedText.Live.PastedSince(ref _pasteMark);
        Paste = Keyboard && reading && pasted;
        bool erase = KeyDown(Key.Backspace);
        Erase = erase && !_erasePrev;
        _erasePrev = erase || Utils.LoadGate.Closed;
    }

    // The keys read off the device rather than through an action map. Their edges store them as down
    // while the load gate is closed. One held through its opening then reads no press until let go.
    private bool KeyDown(Key key) => Keyboard && !Utils.LoadGate.Closed && Input.IsKeyPressed(key);

    // One resolution of this tick for every read below. The snapshot guarantee is per Poll, so two
    // reads in one frame cannot disagree the way two hardware reads could; the keyboard gate is
    // taken from the live field because a caller sets it after construction.
    private void ReadDevices()
    {
        FollowStickProfiles();
        if (_typingStale)
        {
            _typingKeys = new PlayerActions(TypingMap(_keys.Map), Keyboard);
            _typingStale = false;
        }

        _keys.ReadsKeyboard = Keyboard;
        _typingKeys.ReadsKeyboard = Keyboard;
        _keysOnly.ReadsKeyboard = Keyboard;
        _devices.Refresh();
        _padMuted.Refresh();
        _live = TextEntry ? _typingKeys : _keys;
        _live.Poll(_devices);
        _padOnly.Poll(_devices);
        _keysOnly.Poll(_padMuted);
        _sticksOnly.Poll(_sticksAlone);
    }

    // A plug, or a stick settling into the generic default, changes the active profiles. The menu
    // rows are replaced in place, so every reader of Map sees them. Seat 1 only.
    private void FollowStickProfiles()
    {
        if (_player == StickDeviceState.OwningSeat + 1 && _stickProfiles() is { } set
            && set.MergeIfChanged(Map, InputContext.Menu, ref _stickRevision))
        {
            RebindsApplied();
        }
    }

    private int RawPadDir() => Dir(_padOnly, InputAction.MenuUp, InputAction.MenuDown);

    private int RawPadDirX() => Dir(_padOnly, InputAction.MenuLeft, InputAction.MenuRight);

    private int RawDir() => Dir(_live, InputAction.MenuUp, InputAction.MenuDown);

    private int RawDirX() => Dir(_live, InputAction.MenuLeft, InputAction.MenuRight);

    private int RawScroll() => Dir(_live, InputAction.MenuScrollUp, InputAction.MenuScrollDown);

    private bool RawAccept() => _live.Held(InputAction.MenuAccept);

    private bool RawBack() => _live.Held(InputAction.MenuBack);

    private bool RawPadBack() => _padOnly.Held(InputAction.MenuBack);

    // Start stays pad-only through its bindings: the keyboard is always player 1, who is joined
    // from the start and has nothing to join.
    private bool RawStart() => _live.Held(InputAction.MenuStart);

    private bool RawLoadout() => _live.Held(InputAction.MenuLoadout);

    private bool RawPresets() => _live.Held(InputAction.MenuPresets);

    private bool RawPreviousTab() => _live.Held(InputAction.MenuPreviousTab);

    private bool RawNextTab() => _live.Held(InputAction.MenuNextTab);

    private bool RawUnbind() =>
        KeyDown(Key.Delete) || KeyDown(Key.Backspace) || _padOnly.Held(InputAction.MenuLoadout);

}
