namespace CSVM.Bindings;

/// <summary>Every named action the game binds a control to. One member per binding that exists at
/// a polling site today, so a migration is a lookup swap and never a rename or a regrouping.
/// ⚠ The members are contiguous from zero and <see cref="ActionMap"/> indexes arrays by them, so
/// never give one an explicit value and never renumber. Adding a member at the end is safe.
/// The debug and lab keys (the F13-F18 overlays, the viewer and weapon-lab panels) are deliberately
/// absent: they are development instruments, not player controls, and a rebinding screen that
/// offered them would invite a player to break their own diagnostics.</summary>
public enum InputAction
{
    // Flight, the six attitude half-axes plus the throttle pair. Each half is its own action
    // because a player binds the two ends of a stick separately (`BindingControl.Axis`).
    PitchUp,
    PitchDown,
    RollLeft,
    RollRight,
    YawLeft,
    YawRight,
    ThrottleUp,
    ThrottleDown,

    // Weapons and the engine command.
    FireGuns,
    FireRockets,
    SelectGunGroup,
    SelectOrdnance,
    Nitro,

    // Session commands.
    Respawn,
    AutoLand,
    Pause,

    // Target selection.
    TargetNextEnemy,
    TargetNextAlly,
    TargetNextNonAircraft,
    TargetNearest,
    TargetClear,

    // Views and the head. The snap-look rows are the original's Views 2 page, one numpad key each;
    // SnapLookRows composes them into one direction. LookRear is the original's "Look Back" (Kp2),
    // stored as "LookDown" before the four diagonals below joined it.
    CycleCockpitViews,
    SelectChaseView,
    LookUp,
    LookRear,
    LookLeft,
    LookRight,
    LookCenter,
    LookBack,
    LookAimUp,
    LookAimDown,
    LookAimLeft,
    LookAimRight,
    FreeLook,

    // Menu and board navigation.
    MenuUp,
    MenuDown,
    MenuLeft,
    MenuRight,
    MenuAccept,
    MenuBack,
    MenuStart,
    MenuLoadout,
    MenuPresets,
    MenuJoin,

    // The free-flying spectator and anim-lab camera.
    CameraForward,
    CameraBack,
    CameraLeft,
    CameraRight,
    CameraUp,
    CameraDown,
    CameraBoost,
    CameraSlow,
    CameraLockTarget,
    CameraLookUp,
    CameraLookDown,
    CameraLookLeft,
    CameraLookRight,

    // The locked orbit's dolly. Its own pair rather than a second reading of the boost and slow
    // triggers, whose digital threshold would leave the first half of trigger travel inert here.
    CameraDollyOut,
    CameraDollyIn,

    // The backward half of each weapon selector, which the original carries as its own bound action
    // per weapon class. Appended here rather than filed beside their forward twins above, because
    // the members are positional and inserting one would renumber every action after it.
    SelectGunGroupPrev,
    SelectOrdnancePrev,

    // The flyby camera, the original's "Access Chase View". Appended rather than filed with the
    // view actions above because the members are contiguous and indexed by value; the rebinding
    // screen reads its caption off the name, so it needs no table entry either.
    FlybyView,

    // The spyglass, the original's "Toggle Spyglass". Appended for the same reason the two above
    // are: the members are positional and inserting one beside the view actions would renumber
    // every action after it.
    ToggleSpyglass,

    // The other two directions of each target class, which complete the original's eleven targeting
    // actions: a Previous that steps the cycle back and a Nearest that restarts it at its head.
    // Appended for the same reason the members above are, the enum being positional.
    TargetPreviousEnemy,
    TargetNearestEnemy,
    TargetPreviousAlly,
    TargetNearestAlly,
    TargetPreviousNonAircraft,
    TargetNearestNonAircraft,

    // The nine absolute throttle settings, the original's Throttle page: 0/8 is idle, 8/8 is full.
    // Nine actions rather than one with a number, because a binding carries no argument.
    // ⚠ Keep the nine contiguous and in order; the caption and the lever both index off the first.
    ThrottleSet0,
    ThrottleSet1,
    ThrottleSet2,
    ThrottleSet3,
    ThrottleSet4,
    ThrottleSet5,
    ThrottleSet6,
    ThrottleSet7,
    ThrottleSet8,

    // The three look-mode selectors of the original's Views 1 page, which state which head-look
    // behaviour is live; they write the look mode and no device does. Appended for the reason
    // every member above the throttle run is: the enum is positional and indexed by value.
    SnapLookMode,
    SmoothLookMode,
    TrackTarget,

    // The absolute throttle, a lever or wheel whose whole travel is the commanded setting. A
    // remake-only action: the original reads no axis at all. Appended because the enum is
    // positional.
    ThrottleLever,

    // Skipping a cutscene or cinema, or fast-forwarding one the player may not skip. Read from the
    // sticks alone, since every key and pad button already skips (StickSkip). Appended because the
    // enum is positional.
    SkipCutscene,

    // The external camera's zoom axis, numpad + and - by default. A remake-only pair; appended
    // because the enum is positional.
    ZoomIn,
    ZoomOut,

    // The original's Chat to Everyone and Chat to Team, which open the in-flight chat's entry in a
    // network match. Appended because the enum is positional.
    ChatEveryone,
    ChatTeam,

    // The live switch between the original and the enhanced graphics mode, G by default. A
    // remake-only action, a flight one so the steal rule keeps G off every other flight action.
    // Appended because the enum is positional.
    ToggleGraphicsMode,

    // The four diagonal rows of the original's Views 2 page, Look Up/Left (Kp7), Look Up/Right
    // (Kp9), Look Up/Left/Rear (Kp1) and Look Up/Right/Rear (Kp3). Appended because the enum is
    // positional.
    LookUpLeft,
    LookUpRight,
    LookUpLeftRear,
    LookUpRightRear,

    // The original's Display Scores (Multiplayer Only), Tab by default: held, it shows the race's
    // or the Dogfight's standings in that seat's pane. Appended because the enum is positional.
    DisplayScores,

    // Bringing a VR headset's seated eye back onto the cockpit eye, Home by default. This port's own
    // flight action, inert without a headset. Appended because the enum is positional.
    RecenterHeadset,

    // Stepping the outside views' HUD mode, Full, Minimal, None, F2 by default. A remake-only flight
    // action on a key the original binds nothing to. Appended because the enum is positional.
    CycleHudMode,

    // Opening the HUD layout editor over the seat's pane, Shift+F2 by default. A remake-only flight
    // action beside the HUD mode step. Appended because the enum is positional.
    EditHudLayout,

    // Switching the Enhanced-only headlight, H by default, the pad's held d-pad down beside the view
    // cycle's tap. A remake-only flight action. Appended because the enum is positional.
    Headlight,

    // The captain's four flight orders to the AI wingmen, a career sortie's own actions
    // (FlightOrderKeys). ⚠ Keep the four contiguous and in FlightOrder's order; the reader indexes
    // off the first. Appended because the enum is positional.
    OrderAttackMyTarget,
    OrderCoverMe,
    OrderEngageAtWill,
    OrderUseRockets,

    // A career screen's previous-tab and next-tab commands, menu actions on Page Up and Page Down
    // and the pad's shoulders. Appended because the enum is positional.
    MenuPreviousTab,
    MenuNextTab,

    // Scrolling the list on a menu screen without moving the cursor, the pad's right stick. A menu
    // action with no keyboard default, where the walk off a list's end already scrolls. Appended
    // because the enum is positional.
    MenuScrollUp,
    MenuScrollDown,

    // Stepping a career page's filter, the Market tab's (PLAN-career-logbook C39), on the pad's triggers. A menu
    // action with no keyboard default, where the filter tabs are rows. Appended because the enum is positional.
    MenuPreviousFilter,
    MenuNextFilter,
}
