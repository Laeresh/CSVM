using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using CSVM.Utils;
using Godot;

namespace CSVM.Bindings;

/// <summary>What a rebinding screen prints: an action's name, a control's name, and one row of an
/// action's whole binding list. Separate from <see cref="BindingStore"/>'s tokens on purpose, since
/// a file is parsed back and a label is only read; <c>KpEnter</c> is the right token and the wrong
/// caption.
/// ⚠ A row states how many bindings it is not showing. The original ships four slots per action and
/// draws the first two non-empty (`FUN_00449fc0`, `docs/org/input.md`), so its screen hides
/// bindings silently and a player cannot tell a two-binding action from a four-binding one. Ours
/// holds a list, so a row that will not fit says how much of it is missing.</summary>
public static class BindingLabels
{
    /// <summary>What a row prints when the action is bound to nothing.</summary>
    public static string Unbound => Lines.Text("controls.unbound");

    /// <summary>The caption prefix of a stick identity ("R", or the model when no profile names it),
    /// null for any other device. Registered by the stick side, which keeps this namespace free of
    /// it, as <see cref="LaunchBindings.StickRows"/> does; unset, a stick reads as a pad.</summary>
    public static Func<DeviceId, string?>? StickName { get; set; }

    /// <summary>An action's caption: the original's own keybind-page string where it binds that
    /// action, else this port's. The original's captions read under their category heading, which is
    /// why the targeting ones carry no "Target" prefix.</summary>
    public static string Name(InputAction action) => Original(action) ?? Added(action);

    /// <summary>One control's caption, device included. Two pads' identical buttons are two
    /// different bindings, and a row that hid the device would read as a duplicate. A hand
    /// controller's reads "VR " and its Touch caption.</summary>
    public static string Describe(Binding binding) => Describe(binding, StickName);

    /// <summary><see cref="Describe(Binding)"/> with the stick names taken from
    /// <paramref name="stickName"/> instead of the registered <see cref="StickName"/>.</summary>
    public static string Describe(Binding binding, Func<DeviceId, string?>? stickName)
    {
        var c = binding.Control;
        if (binding.Device.Kind == DeviceKind.Xr)
            return "VR " + XrControls.Caption(c);
        if (stickName?.Invoke(binding.Device) is { } stick)
            return stick + " " + StickControl(c);
        return c.Kind switch
        {
            ControlKind.Key => ModifierPrefix(c.Modifiers) + KeyName((Key)c.Index),
            ControlKind.Button => Lines.Format("controls.pad", PadButton((JoyButton)c.Index)),
            ControlKind.Axis => Lines.Format("controls.pad", PadAxis((JoyAxis)c.Index)) + (c.Sign < 0 ? " -" : " +"),
            ControlKind.Mouse => MouseName((MouseButton)c.Index),
            ControlKind.FullAxis => Lines.Format(c.Inverted ? "controls.axis_inverted" : "controls.axis", c.Index),
            _ => Lines.Format("controls.hat_numbered", c.Index, HatName(c.Direction)),
        };
    }

    /// <summary>An action's whole binding list as one row, showing at most
    /// <paramref name="maxShown"/> of them and naming the count it left out. The count is the point:
    /// a screen that simply truncated would reproduce the original's hidden slots.</summary>
    public static string Row(IReadOnlyList<Binding> bindings, int maxShown)
    {
        if (bindings is null || bindings.Count == 0)
            return Unbound;

        int shown = maxShown < 1 ? 1 : maxShown < bindings.Count ? maxShown : bindings.Count;
        var text = new StringBuilder();
        for (int i = 0; i < shown; i++)
        {
            if (i > 0)
                text.Append(", ");
            text.Append(Describe(bindings[i]));
        }

        int hidden = bindings.Count - shown;
        return hidden > 0 ? Lines.Format("controls.more", text, hidden) : text.ToString();
    }

    /// <summary>A list of actions in one clause, for the sentence that names what a steal takes the
    /// control from: "Fire Guns", "Fire Guns and Nitro", "Fire Guns, Nitro and Respawn".</summary>
    public static string Clause(IReadOnlyList<InputAction> actions)
    {
        if (actions is null || actions.Count == 0)
            return string.Empty;

        string last = Name(actions[^1]);
        return actions.Count == 1
            ? last
            : Lines.Format("controls.and", string.Join(", ", actions.SkipLast(1).Select(Name)), last);
    }

    /// <summary>A stick control by number, counted from 1 as VKB's configuration tool and Windows
    /// count, so the label matches the stick's own software. The profile file and
    /// <c>--dump-sticks</c> keep the raw 0-based index. Hat 0 is the only hat most sticks have, so
    /// it drops its number.</summary>
    public static string StickControl(BindingControl c)
    {
        string index = (c.Index + 1).ToString(CultureInfo.InvariantCulture);
        return c.Kind switch
        {
            ControlKind.Button => Lines.Format("controls.button", index),
            ControlKind.Axis => Lines.Format("controls.axis", index) + (c.Sign < 0 ? " -" : " +"),
            ControlKind.FullAxis => Lines.Format(c.Inverted ? "controls.axis_inverted" : "controls.axis", index),
            ControlKind.Hat => c.Index == 0 ? Lines.Format("controls.hat", HatName(c.Direction)) : Lines.Format("controls.hat_numbered", index, HatName(c.Direction)),
            _ => c.Kind + " " + index,
        };
    }

    // The original's own caption for an action it binds, quoted from its keybind pages
    // (`OriginalScreenshots/Keybinds *.png`, decoded in docs/org/input.md), or null for an action
    // this port added. Its targeting and weapon rows are deliberately unprefixed and lowercase where
    // the page is: the page is the record, not this file's taste.
    private static string? Original(InputAction action) => action switch
    {
        InputAction.PitchDown => Lines.Text("controls.pitch_down"),
        InputAction.PitchUp => Lines.Text("controls.pitch_up"),
        InputAction.RollLeft => Lines.Text("controls.roll_left"),
        InputAction.RollRight => Lines.Text("controls.roll_right"),
        InputAction.YawLeft => Lines.Text("controls.yaw_left"),
        InputAction.YawRight => Lines.Text("controls.yaw_right"),
        InputAction.ThrottleUp => Lines.Text("controls.throttle_up"),
        InputAction.ThrottleDown => Lines.Text("controls.throttle_down"),
        InputAction.FireGuns => Lines.Text("controls.fire_guns"),
        InputAction.FireRockets => Lines.Text("controls.fire_rockets"),
        InputAction.SelectGunGroup => Lines.Text("controls.select_gun_group"),
        InputAction.SelectGunGroupPrev => Lines.Text("controls.select_gun_group_prev"),
        InputAction.SelectOrdnance => Lines.Text("controls.select_ordnance"),
        InputAction.SelectOrdnancePrev => Lines.Text("controls.select_ordnance_prev"),
        InputAction.TargetNextEnemy => Lines.Text("controls.target_next_enemy"),
        InputAction.TargetPreviousEnemy => Lines.Text("controls.target_previous_enemy"),
        InputAction.TargetNearestEnemy => Lines.Text("controls.target_nearest_enemy"),
        InputAction.TargetNextAlly => Lines.Text("controls.target_next_ally"),
        InputAction.TargetPreviousAlly => Lines.Text("controls.target_previous_ally"),
        InputAction.TargetNearestAlly => Lines.Text("controls.target_nearest_ally"),
        InputAction.TargetNextNonAircraft => Lines.Text("controls.target_next_non_aircraft"),
        InputAction.TargetPreviousNonAircraft => Lines.Text("controls.target_previous_non_aircraft"),
        InputAction.TargetNearestNonAircraft => Lines.Text("controls.target_nearest_non_aircraft"),
        InputAction.TargetNearest => Lines.Text("controls.target_nearest"),
        InputAction.TargetClear => Lines.Text("controls.target_clear"),
        InputAction.ToggleSpyglass => Lines.Text("controls.toggle_spyglass"),
        InputAction.CycleCockpitViews => Lines.Text("controls.cycle_cockpit_views"),
        InputAction.FlybyView => Lines.Text("controls.flyby_view"),
        InputAction.LookUpLeftRear => Lines.Text("controls.look_up_left_rear"),
        InputAction.LookRear => Lines.Text("controls.look_rear"),
        InputAction.LookUpRightRear => Lines.Text("controls.look_up_right_rear"),
        InputAction.LookLeft => Lines.Text("controls.look_left"),
        InputAction.LookCenter => Lines.Text("controls.look_center"),
        InputAction.LookRight => Lines.Text("controls.look_right"),
        InputAction.LookUpLeft => Lines.Text("controls.look_up_left"),
        InputAction.LookUp => Lines.Text("controls.look_up"),
        InputAction.LookUpRight => Lines.Text("controls.look_up_right"),
        InputAction.SnapLookMode => Lines.Text("controls.snap_look_mode"),
        InputAction.SmoothLookMode => Lines.Text("controls.smooth_look_mode"),
        InputAction.TrackTarget => Lines.Text("controls.track_target"),
        InputAction.Nitro => Lines.Text("controls.nitro"),
        InputAction.AutoLand => Lines.Text("controls.auto_land"),
        InputAction.Pause => Lines.Text("controls.pause"),
        InputAction.ChatEveryone => Lines.Text("controls.chat_everyone"),
        InputAction.ChatTeam => Lines.Text("controls.chat_team"),
        InputAction.DisplayScores => Lines.Text("controls.display_scores"),
        _ => ThrottleFraction(action),
    };

    // ThrottleLever is parenthesised so it reads beside the original's "Throttle Up" and
    // "Throttle 0/8" rows as one more way to set the same lever. LookBack is this port's held
    // look-behind (numpad 0), which the original's Kp2 "Look Back" row is not. OrderCoverMe keeps its
    // older name because a saved binding file names the action by it.
    private static string Added(InputAction action) => action switch
    {
        InputAction.ThrottleLever => Lines.Text("controls.throttle_lever"),
        InputAction.LookBack => Lines.Text("controls.look_back"),
        InputAction.CycleHudMode => Lines.Text("controls.cycle_hud_mode"),
        InputAction.EditHudLayout => Lines.Text("controls.edit_hud_layout"),
        InputAction.Respawn => Lines.Text("controls.respawn"),
        InputAction.SelectChaseView => Lines.Text("controls.select_chase_view"),
        InputAction.LookAimUp => Lines.Text("controls.look_aim_up"),
        InputAction.LookAimDown => Lines.Text("controls.look_aim_down"),
        InputAction.LookAimLeft => Lines.Text("controls.look_aim_left"),
        InputAction.LookAimRight => Lines.Text("controls.look_aim_right"),
        InputAction.FreeLook => Lines.Text("controls.free_look"),
        InputAction.SkipCutscene => Lines.Text("controls.skip_cutscene"),
        InputAction.ZoomIn => Lines.Text("controls.zoom_in"),
        InputAction.ZoomOut => Lines.Text("controls.zoom_out"),
        InputAction.ToggleGraphicsMode => Lines.Text("controls.toggle_graphics_mode"),
        InputAction.RecenterHeadset => Lines.Text("controls.recenter_headset"),
        InputAction.Headlight => Lines.Text("controls.headlight"),
        InputAction.OrderAttackMyTarget => Lines.Text("controls.order_attack_my_target"),
        InputAction.OrderCoverMe => Lines.Text("controls.order_cover_me"),
        InputAction.OrderEngageAtWill => Lines.Text("controls.order_engage_at_will"),
        InputAction.OrderUseRockets => Lines.Text("controls.order_use_rockets"),
        InputAction.MenuUp => Lines.Text("controls.menu_up"),
        InputAction.MenuDown => Lines.Text("controls.menu_down"),
        InputAction.MenuLeft => Lines.Text("controls.menu_left"),
        InputAction.MenuRight => Lines.Text("controls.menu_right"),
        InputAction.MenuAccept => Lines.Text("controls.menu_accept"),
        InputAction.MenuBack => Lines.Text("controls.menu_back"),
        InputAction.MenuStart => Lines.Text("controls.menu_start"),
        InputAction.MenuLoadout => Lines.Text("controls.menu_loadout"),
        InputAction.MenuPresets => Lines.Text("controls.menu_presets"),
        InputAction.MenuJoin => Lines.Text("controls.menu_join"),
        InputAction.MenuPreviousTab => Lines.Text("controls.menu_previous_tab"),
        InputAction.MenuNextTab => Lines.Text("controls.menu_next_tab"),
        InputAction.MenuScrollUp => Lines.Text("controls.menu_scroll_up"),
        InputAction.MenuScrollDown => Lines.Text("controls.menu_scroll_down"),
        InputAction.MenuPreviousFilter => Lines.Text("controls.menu_previous_filter"),
        InputAction.MenuNextFilter => Lines.Text("controls.menu_next_filter"),
        InputAction.CameraForward => Lines.Text("controls.camera_forward"),
        InputAction.CameraBack => Lines.Text("controls.camera_back"),
        InputAction.CameraLeft => Lines.Text("controls.camera_left"),
        InputAction.CameraRight => Lines.Text("controls.camera_right"),
        InputAction.CameraUp => Lines.Text("controls.camera_up"),
        InputAction.CameraDown => Lines.Text("controls.camera_down"),
        InputAction.CameraBoost => Lines.Text("controls.camera_boost"),
        InputAction.CameraSlow => Lines.Text("controls.camera_slow"),
        InputAction.CameraLockTarget => Lines.Text("controls.camera_lock_target"),
        InputAction.CameraLookUp => Lines.Text("controls.camera_look_up"),
        InputAction.CameraLookDown => Lines.Text("controls.camera_look_down"),
        InputAction.CameraLookLeft => Lines.Text("controls.camera_look_left"),
        InputAction.CameraLookRight => Lines.Text("controls.camera_look_right"),
        InputAction.CameraDollyOut => Lines.Text("controls.camera_dolly_out"),
        InputAction.CameraDollyIn => Lines.Text("controls.camera_dolly_in"),
        _ => Spaced(action.ToString()),
    };

    // The nine absolute-throttle actions, captioned as the original's Throttle page spells them:
    // "Throttle 0/8" for idle through "Throttle 8/8" for full.
    private static string? ThrottleFraction(InputAction action)
    {
        if (action < InputAction.ThrottleSet0 || action > InputAction.ThrottleSet8)
            return null;
        int eighths = action - InputAction.ThrottleSet0;
        return Lines.Format("controls.throttle_set", eighths);
    }

    // A key's own caption. The numpad, the digit row and the punctuation keys are named the way a
    // keycap is rather than the way the enum is, because "Kp Enter", "Key5" and "Quoteleft" are not
    // what the player is looking at.
    private static string KeyName(Key key) => key switch
    {
        Key.Quoteleft => "`",
        Key.Bracketleft => "[",
        Key.Bracketright => "]",
        Key.Semicolon => ";",
        Key.Apostrophe => "'",
        Key.Comma => ",",
        Key.Period => ".",
        Key.Slash => "/",
        Key.Backslash => "\\",
        Key.Minus => "-",
        Key.Equal => "=",
        Key.KpAdd => Lines.Format("controls.numpad", "+"),
        Key.KpSubtract => Lines.Format("controls.numpad", "-"),
        Key.KpMultiply => Lines.Format("controls.numpad", "*"),
        Key.KpDivide => Lines.Format("controls.numpad", "/"),
        Key.KpPeriod => Lines.Format("controls.numpad", "."),
        Key.KpEnter => Lines.Text("controls.numpad_enter"),
        >= Key.Kp0 and <= Key.Kp9 => Lines.Format("controls.numpad", (int)(key - Key.Kp0)),
        >= Key.Key0 and <= Key.Key9 => ((int)(key - Key.Key0)).ToString(CultureInfo.InvariantCulture),
        Key.Space => Lines.Text("controls.key_space"),
        Key.Escape => Lines.Text("controls.key_escape"),
        Key.Enter => Lines.Text("controls.key_enter"),
        Key.Backspace => Lines.Text("controls.key_backspace"),
        Key.Insert => Lines.Text("controls.key_insert"),
        Key.Delete => Lines.Text("controls.key_delete"),
        Key.Home => Lines.Text("controls.key_home"),
        Key.End => Lines.Text("controls.key_end"),
        Key.Pageup => Lines.Text("controls.key_pageup"),
        Key.Pagedown => Lines.Text("controls.key_pagedown"),
        Key.Left => Lines.Text("controls.key_left"),
        Key.Right => Lines.Text("controls.key_right"),
        Key.Up => Lines.Text("controls.key_up"),
        Key.Down => Lines.Text("controls.key_down"),
        Key.Shift => Lines.Text("controls.key_shift"),
        Key.Ctrl => Lines.Text("controls.key_ctrl"),
        Key.Capslock => Lines.Text("controls.key_capslock"),
        Key.Numlock => Lines.Text("controls.key_numlock"),
        Key.Scrolllock => Lines.Text("controls.key_scrolllock"),
        Key.Print => Lines.Text("controls.key_print"),
        _ => Spaced(EnumName<Key>((int)key)),
    };

    // ⚠ Never BindingControl.Prefix: that one is the saved token, this one is only read.
    private static string ModifierPrefix(KeyModifiers modifiers)
    {
        string text = string.Empty;
        if ((modifiers & KeyModifiers.Ctrl) != 0)
            text += Lines.Text("controls.key_ctrl") + "+";
        if ((modifiers & KeyModifiers.Alt) != 0)
            text += "Alt+";
        if ((modifiers & KeyModifiers.Shift) != 0)
            text += Lines.Text("controls.key_shift") + "+";
        return text;
    }

    private static string PadButton(JoyButton button) => button switch
    {
        JoyButton.Back => Lines.Text("controls.pad_back"),
        JoyButton.LeftStick => Lines.Text("controls.pad_left_stick"),
        JoyButton.RightStick => Lines.Text("controls.pad_right_stick"),
        JoyButton.LeftShoulder => Lines.Text("controls.pad_left_shoulder"),
        JoyButton.RightShoulder => Lines.Text("controls.pad_right_shoulder"),
        JoyButton.DpadUp => Lines.Text("controls.pad_dpad_up"),
        JoyButton.DpadDown => Lines.Text("controls.pad_dpad_down"),
        JoyButton.DpadLeft => Lines.Text("controls.pad_dpad_left"),
        JoyButton.DpadRight => Lines.Text("controls.pad_dpad_right"),
        _ => Spaced(EnumName<JoyButton>((int)button)),
    };

    private static string PadAxis(JoyAxis axis) => axis switch
    {
        JoyAxis.LeftX => Lines.Text("controls.pad_left_x"),
        JoyAxis.LeftY => Lines.Text("controls.pad_left_y"),
        JoyAxis.RightX => Lines.Text("controls.pad_right_x"),
        JoyAxis.RightY => Lines.Text("controls.pad_right_y"),
        JoyAxis.TriggerLeft => Lines.Text("controls.pad_trigger_left"),
        JoyAxis.TriggerRight => Lines.Text("controls.pad_trigger_right"),
        _ => Spaced(EnumName<JoyAxis>((int)axis)),
    };

    private static string MouseName(MouseButton button) => button switch
    {
        MouseButton.Left => Lines.Text("controls.mouse_left"),
        MouseButton.Right => Lines.Text("controls.mouse_right"),
        MouseButton.Middle => Lines.Text("controls.mouse_middle"),
        MouseButton.WheelUp => Lines.Text("controls.mouse_wheel_up"),
        MouseButton.WheelDown => Lines.Text("controls.mouse_wheel_down"),
        MouseButton.WheelLeft => Lines.Text("controls.mouse_wheel_left"),
        MouseButton.WheelRight => Lines.Text("controls.mouse_wheel_right"),
        _ => Lines.Format("controls.mouse", Spaced(EnumName<MouseButton>((int)button))),
    };

    private static string HatName(HatDirection direction) => direction switch
    {
        HatDirection.Up => Lines.Text("controls.up"),
        HatDirection.Down => Lines.Text("controls.down"),
        HatDirection.Left => Lines.Text("controls.left"),
        _ => Lines.Text("controls.right"),
    };

    private static string EnumName<T>(int index)
        where T : struct, System.Enum
    {
        object value = System.Enum.ToObject(typeof(T), index);
        return System.Enum.IsDefined(typeof(T), value)
            ? System.Enum.GetName(typeof(T), value)!
            : "#" + index.ToString(CultureInfo.InvariantCulture);
    }

    // An engine enum name split into words the way an action name is, so "LeftShoulder" and
    // "TriggerRight" read as captions rather than as identifiers.
    private static string Spaced(string name)
    {
        var text = new StringBuilder(name.Length + 4);
        for (int i = 0; i < name.Length; i++)
        {
            if (i > 0 && char.IsUpper(name[i]) && !char.IsUpper(name[i - 1]))
                text.Append(' ');
            text.Append(name[i]);
        }

        return text.ToString();
    }
}
