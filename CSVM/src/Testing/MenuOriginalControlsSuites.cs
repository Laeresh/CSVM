using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Bindings;
using CSVM.Display;
using CSVM.UI.Boards;
using CSVM.UI.Menu;
using CSVM.UI.Menu.Original;
using CSVM.UI.Screens;

namespace CSVM.Testing;

/// <summary>
/// Original's rebinding pages through the presentation boundary over the install's decoded layout:
/// the Preferences page's CONTROLS door, the CONTROLS page's seat row and KEYS AND BUTTONS door,
/// the KEYS page's tabs and control cells, a capture armed on a cell and abandoned with Escape,
/// a second capture that binds, ACCEPT CHANGES writing the seat's own keymap file, and the list's
/// scrollbar over a category longer than its window.
/// </summary>
internal static class MenuOriginalControlsSuites
{
    private const float Dt = 1f / 60f;

    [Suite("menu-original-controls",
        "Original's rebinding pages through the presentation boundary over the install's decoded "
        + "layout: PREFERENCES opens the Options screen with its CONTROLS door live over the shared "
        + "feature, the door opens the decoded CONTROLS page whose seat row names player 1, whose "
        + "mouse row hands the mouse between the stick and head-look a press at a time over the "
        + "authored Mouse Sensitivity slider, and whose "
        + "KEYS AND BUTTONS button opens the decoded KEYS page on its Movement tab with the seven "
        + "category strips, the three authored column heads beside the port's Stick head and CANCEL CHANGES authored left of ACCEPT "
        + "CHANGES, a click on a control cell arms a capture on that row's own action and slot, "
        + "Escape abandons it with the live keymap untouched, a tap of the pad's B is captured "
        + "without backing out of the page, a further capture binds the key it is "
        + "given, ACCEPT CHANGES returns to the CONTROLS page and writes player 1's keymap file "
        + "carrying it, the scrollbar of a category longer than its window keeps its top and its "
        + "arrows on the window's first line while only the thumb walks the track, a tab press "
        + "stands another category, and CANCEL CHANGES on the CONTROLS page returns to the Options "
        + "screen")]
    internal static void MenuOriginalControls(TestContext ctx)
    {
        MenuSuiteHost.RequireLayout(ctx);
        var layout = OriginalAvailability.Load(ctx.DataRoot, out var why);
        ctx.Check(layout != null, $"the install's layout passes the availability check ({why ?? "ok"})");
        if (layout == null)
        {
            return;
        }

        string dir = System.IO.Path.Combine(ctx.ScratchDir, "menu-original-controls");
        System.IO.Directory.CreateDirectory(dir);
        // ⚠ Before the host: the save below writes through the store, and without the override it
        // would land on the keymap saved at this machine's controls.
        string? previous = BindingStore.DirectoryOverride;
        BindingStore.DirectoryOverride = dir;
        var written = new List<int>();
        var exits = new List<MenuExit>();
        var seat = new ScriptedSeat();
        var player1 = new MenuInput { Keyboard = true };
        var registry = new PresentationRegistry();
        var planes = MenuSuiteHost.ScratchPlanes(ctx, "menu-original-controls");
        registry.Register(PresentationId.Original, () => new OriginalPresentation(
            ctx.Host, ctx.DataRoot, layout, string.Empty, player1, data: ctx.Data)
        {
            Planes = planes,
        });
        var host = new MenuHost(registry, new MenuSuiteHost.SilentMenuAudio(), exits.Add);
        MenuSuiteHost.AddFeatures(host, ctx.DataRoot, ctx.Data, (player, profile) =>
        {
            written.Add(player);
            BindingStore.UserBindings().Save(player, profile);
        });
        host.AddSeat(seat);
        try
        {
            host.Select("original");
            host.Show(MenuReturnDestination.TopLevel);
            var shell = (host.Active as OriginalPresentation)?.Shell;
            ctx.Check(shell != null, $"Show activates Original ({host.Active?.Id})");
            if (shell == null)
            {
                return;
            }

            var size = ctx.Host.GetViewport().GetVisibleRect().Size;
            var fit = BoardFit.For(size.X, size.Y);
            var controls = host.Features.Get<ControlsFeature>();
            Doors(ctx, host, seat, shell, fit, controls, layout);
            Capture(ctx, host, seat, shell, fit, controls, written);
            Scrollbar(ctx, host, seat, shell, fit);
            Leave(ctx, host, seat, shell, fit, exits);
        }
        finally
        {
            host.Deactivate();
            BindingStore.DirectoryOverride = previous;
            Godot.Input.MouseMode = Godot.Input.MouseModeEnum.Visible;
            MenuSuiteHost.DropScratchPlanes(ctx, "menu-original-controls");
        }
    }

    [Suite("menu-original-controls-seats",
        "Original's CONTROLS page over the seats signed on at the board, a second player's keymap "
        + "coming from a pad: the page opens on player 1 alone, a pad seat joined becomes player 2, "
        + "an accepted rebind on that seat writes player 2's keymap file and nobody else's, a "
        + "device-less seat gets no player row because it would have nothing to capture with, and a "
        + "seat that leaves takes its row with it")]
    internal static void MenuOriginalControlsSeats(TestContext ctx)
    {
        const string Suite = "menu-original-controls-seats";
        MenuSuiteHost.RequireLayout(ctx);
        var layout = OriginalAvailability.Load(ctx.DataRoot, out var why);
        ctx.Check(layout != null, $"the install's layout passes the availability check ({why ?? "ok"})");
        if (layout == null)
        {
            return;
        }

        string dir = System.IO.Path.Combine(ctx.ScratchDir, Suite);
        if (System.IO.Directory.Exists(dir))
        {
            System.IO.Directory.Delete(dir, recursive: true);
        }

        System.IO.Directory.CreateDirectory(dir);
        // ⚠ Set the override before the host. The save below writes through the store, which would
        // otherwise land on the keymap saved at this machine's controls.
        string? previous = BindingStore.DirectoryOverride;
        BindingStore.DirectoryOverride = dir;
        var written = new List<int>();
        var seat = new ScriptedSeat();
        var registry = new PresentationRegistry();
        registry.Register(PresentationId.Original, () => new OriginalPresentation(
            ctx.Host, ctx.DataRoot, layout, string.Empty, new MenuInput { Keyboard = true }, data: ctx.Data)
        {
            Planes = MenuSuiteHost.ScratchPlanes(ctx, Suite),
        });
        var host = new MenuHost(registry, new MenuSuiteHost.SilentMenuAudio(), _ => { });
        MenuSuiteHost.AddFeatures(host, ctx.DataRoot, ctx.Data, (player, profile) =>
        {
            written.Add(player);
            BindingStore.UserBindings().Save(player, profile);
        });
        host.AddSeat(seat);
        bool padsDisabled = Pads.Disabled;
        try
        {
            host.Select("original");
            host.Show(MenuReturnDestination.TopLevel);
            if ((host.Active as OriginalPresentation)?.Shell is not { } shell)
            {
                ctx.Check(false, $"Show activates Original ({host.Active?.Id})");
                return;
            }

            var size = ctx.Host.GetViewport().GetVisibleRect().Size;
            var fit = BoardFit.For(size.X, size.Y);
            var controls = host.Features.Get<ControlsFeature>();
            var setup = host.Features.Get<PlayerSetupFeature>();
            Click(host, seat, shell, fit, "MM_B_PREFERENCES");
            Click(host, seat, shell, fit, OriginalOptionsScreen.ControlsDoorKey);
            ctx.Check(shell.Screen == OriginalScreen.ControlsPrefs && controls.Players.Count == 1,
                $"the CONTROLS page opens on player 1 alone ({shell.Screen}, {controls.Players.Count} seats)");

            // The roster is live, so a seat on a pad index no device holds rides out the device
            // grace as a blipping pad's does. A disabled roster drops it on the first frame.
            Pads.Disabled = false;
            var padInput = new MenuInput { Pads = new[] { 96 } };
            padInput.Prime();
            var pad = setup.Join(new MenuInputSeat(padInput));
            host.Tick(Dt);
            ctx.Check(controls.Players.Count == 2 && controls.Players[1] == 2,
                $"a joined pad raises player 2 on the page ({controls.Players.Count} seats)");
            if (controls.Players.Count == 2)
            {
                controls.Player = 2;
                controls.Context = InputContext.Flight;
                controls.Focus(RowOf(controls, InputAction.Nitro));
                controls.MoveSlot(9); // past the end: the empty slot that adds a control rather than stealing
                controls.Offer(new Binding(DeviceId.Keyboard, BindingControl.Key((int)Godot.Key.M)));
                ctx.Check(controls.Pending == null, $"a free control binds without an ask ({controls.Status})");
                controls.Accept();
            }

            ctx.Check(written.Count == 1 && written[0] == 2,
                $"an accepted rebind there saves player 2 and nobody else ([{string.Join(", ", written)}])");
            ctx.Check(System.IO.File.Exists(System.IO.Path.Combine(dir, BindingStore.FileNameFor(2)))
                && !System.IO.File.Exists(System.IO.Path.Combine(dir, BindingStore.FileNameFor(1))),
                $"player 2's keymap file is the one written and player 1's is not touched");

            setup.Join(new MenuIdleSource());
            host.Tick(Dt);
            ctx.Check(setup.Seats.Count == 3 && controls.Players.Count == 2,
                $"a device-less seat joins the game and still gets no player row ({setup.Seats.Count} seats, {controls.Players.Count} rows)");

            if (pad != null)
            {
                setup.Unjoin(pad);
            }

            host.Tick(Dt);
            ctx.Check(controls.Players.Count == 1 && controls.Player == 1,
                $"the pad leaving takes its row with it and the page falls back to player 1 ({controls.Players.Count} rows, player {controls.Player})");
        }
        finally
        {
            host.Deactivate();
            Pads.Disabled = padsDisabled;
            BindingStore.DirectoryOverride = previous;
            Godot.Input.MouseMode = Godot.Input.MouseModeEnum.Visible;
            MenuSuiteHost.DropScratchPlanes(ctx, Suite);
        }
    }

    private static int RowOf(ControlsFeature controls, InputAction action)
    {
        var actions = controls.Actions;
        for (int i = 0; i < actions.Count; i++)
        {
            if (actions[i] == action)
            {
                return i;
            }
        }

        return 0;
    }
    // The three doors: the top level's PREFERENCES, the Options screen's CONTROLS and the CONTROLS
    // page's KEYS AND BUTTONS, each over the shared feature rather than a page-local copy.
    private static void Doors(
        TestContext ctx, MenuHost host, ScriptedSeat seat, OriginalShell shell, BoardFit fit, ControlsFeature controls,
        MenuLayout layout)
    {
        Click(host, seat, shell, fit, "MM_B_PREFERENCES");
        ctx.Check(shell.Screen == OriginalScreen.Options, $"PREFERENCES opens the Options screen ({shell.Screen})");
        var door = Row(shell, OriginalOptionsScreen.ControlsDoorKey);
        ctx.Check(door is { Enabled: true }, $"its CONTROLS door is live over the shared feature ({door?.Enabled})");

        Click(host, seat, shell, fit, OriginalOptionsScreen.ControlsDoorKey);
        ctx.Check(shell.Screen == OriginalScreen.ControlsPrefs, $"the door opens the CONTROLS page ({shell.Screen})");
        ctx.Check(controls.Players.Count == 1 && controls.Player == 1,
            $"with one seat registered on it ({controls.Players.Count} seats, player {controls.Player})");
        ctx.Check(Row(shell, OriginalControlsPage.PlayerKey)?.Label == "Player 1",
            $"and the seat row naming player 1 ({Row(shell, OriginalControlsPage.PlayerKey)?.Label})");
        var mouse = Row(shell, OriginalControlsPage.MouseKey);
        ctx.Check(mouse is { Enabled: true, Label: "Look" },
            $"the Mouse panel's title line carries the flying scheme, on head-look ({mouse?.Label}, live {mouse?.Enabled})");
        var slider = Row(shell, OriginalControlsPage.SensitivityKey);
        ctx.Check(slider is { Enabled: true, Kind: OriginalRowKind.Slider, Slider.Value: 50 } && mouse != null && mouse.Y + mouse.Height <= slider.Y,
            $"and the authored Mouse Sensitivity slider stands under it, live at the default's middle level ({slider?.Kind}, {slider?.Slider?.Value})");
        Click(host, seat, shell, fit, OriginalControlsPage.MouseKey);
        ctx.Check(controls.MouseFlying && Row(shell, OriginalControlsPage.MouseKey)?.Label == "Fly",
            $"a press hands the mouse to the stick ({controls.MouseFlying}, {Row(shell, OriginalControlsPage.MouseKey)?.Label})");
        Click(host, seat, shell, fit, OriginalControlsPage.MouseKey);
        ctx.Check(!controls.MouseFlying, $"and the next press hands it back ({controls.MouseFlying})");

        Click(host, seat, shell, fit, OriginalControlsPage.KeysDoorKey);
        ctx.Check(shell.Screen == OriginalScreen.Keys, $"KEYS AND BUTTONS opens the KEYS page ({shell.Screen})");
        ctx.Check(shell.Options.Keys.Tab == 0, $"on its first category ({OriginalKeysPage.ControlTabs[shell.Options.Keys.Tab].Name})");
        int tabs = 0;
        for (int i = 0; i < OriginalKeysPage.TabCount; i++)
        {
            if (Row(shell, OriginalKeysPage.TabKey(i)) is { Enabled: true })
            {
                tabs++;
            }
        }

        ctx.Check(tabs == OriginalKeysPage.TabCount, $"the seven category strips all stand ({tabs})");
        var cancel = Row(shell, OriginalKeysPage.CancelKey);
        var accept = Row(shell, OriginalKeysPage.AcceptKey);
        ctx.Check(cancel != null && accept != null && cancel.X < accept.X && cancel.Y == accept.Y,
            $"CANCEL CHANGES is authored left of ACCEPT CHANGES on one line ({cancel?.X} vs {accept?.X})");
        // The authored heads are the section's own words, so the count reads the same over any layout.
        var keys = layout.Screen("Keys");
        var wanted = new HashSet<string>(StringComparer.Ordinal) { "Stick" };
        foreach (string key in new[] { "KB_T_COMMANDTITLE", "KB_T_CONTTITLEA", "KB_T_CONTTITLEB" })
        {
            if (keys?.Widget(key)?.Text is { Length: > 0 } text)
            {
                wanted.Add(text);
            }
        }

        var board = shell.Compose();
        int heads = 0;
        foreach (var line in board.Lines)
        {
            if (wanted.Contains(line.Text))
            {
                heads++;
            }
        }

        ctx.Check(wanted.Count == 4 && heads == 4,
            $"the page draws its three authored column heads and the port's Stick head ({heads} of {string.Join(", ", wanted)})");

        // On the install the shipped words are pinned too, so a decode that garbles them goes red.
        if (!ctx.SyntheticData)
        {
            int shipped = 0;
            foreach (var line in board.Lines)
            {
                if (line.Text is "Action" or "Control A" or "Control B" or "Stick")
                {
                    shipped++;
                }
            }

            ctx.Check(shipped == 4, $"the page draws its three authored column heads and the port's Stick head ({shipped})");
        }
    }

    // A capture armed on one cell: Escape abandons it, a second one binds, and ACCEPT CHANGES is
    // what reaches the keymap file.
    private static void Capture(
        TestContext ctx, MenuHost host, ScriptedSeat seat, OriginalShell shell, BoardFit fit,
        ControlsFeature controls, List<int> written)
    {
        // The seat again, with scripted hardware behind it: the presentation's own registration
        // reads the real keyboard, which a scripted run never presses. The bookkeeping's list is
        // untouched, so its per-frame sync leaves this registration standing.
        var devices = new ScriptedCaptureDevices();
        controls.AddSeat(1, ShippedProfile(), devices, readsKeyboard: true);
        var action = OriginalKeysPage.ControlTabs[0].Rows[0].Action;
        string cell = OriginalKeysPage.CellKey(0, second: false);

        Click(host, seat, shell, fit, cell);
        ctx.Check(controls.Capturing && controls.Focused == action && controls.Slot == 0,
            $"a click on the first Control A cell arms a capture on that row's own action and slot ({controls.Capturing}, {controls.Focused}, slot {controls.Slot})");

        devices.Flight.Keys.Add((int)Godot.Key.Escape);
        Press(host, seat, MenuCommands.None);
        ctx.Check(!controls.Capturing && controls.Status == "Cancelled.",
            $"Escape abandons the capture ({controls.Capturing}, \"{controls.Status}\")");
        ctx.Check(!HoldsKey(controls.Bindings(InputContext.Flight, action), Godot.Key.M),
            $"and nothing was bound to {BindingLabels.Name(action)}");

        devices.Flight.Keys.Clear();
        PadB(ctx, host, seat, shell, fit, controls, devices, cell, action);

        Click(host, seat, shell, fit, cell);
        devices.Flight.Keys.Add((int)Godot.Key.M);
        Press(host, seat, MenuCommands.None);
        ctx.Check(!controls.Capturing && HoldsKey(controls.Bindings(InputContext.Flight, action), Godot.Key.M),
            $"a second capture binds the key it is given ({controls.Status})");
        ctx.Check(written.Count == 0, $"with nothing written yet ({written.Count} saves)");

        Click(host, seat, shell, fit, OriginalKeysPage.AcceptKey);
        ctx.Check(shell.Screen == OriginalScreen.ControlsPrefs,
            $"ACCEPT CHANGES returns to the CONTROLS page ({shell.Screen})");
        ctx.Check(written.Count == 1 && written[0] == 1,
            $"and writes player 1's keymap and nobody else's ([{string.Join(", ", written)}])");
        var saved = BindingStore.UserBindings().Load(1, MenuControlsSeats.PadOf(InputContext.Flight), readsKeyboard: true);
        ctx.Check(HoldsKey(saved.Map(InputContext.Flight).Bindings(action), Godot.Key.M),
            $"the saved keymap read back carries the rebind on {BindingLabels.Name(action)}");
    }

    // A tap of the pad's B is captured (#336). Its press is also the seat's MenuBack, which the armed
    // capture swallows, so the KEYS page stays. B ships on Fire Guns, so the bind raises a steal,
    // discarded here to leave the keymap as it was.
    private static void PadB(
        TestContext ctx, MenuHost host, ScriptedSeat seat, OriginalShell shell, BoardFit fit,
        ControlsFeature controls, ScriptedCaptureDevices devices, string cell, InputAction action)
    {
        Click(host, seat, shell, fit, cell);
        devices.Flight.Buttons.Add((int)Godot.JoyButton.B);
        Press(host, seat, new MenuCommands { Back = true });
        ctx.Check(controls.Capturing, $"a pad's B going down neither binds nor cancels yet (\"{controls.Status}\")");

        devices.Flight.Buttons.Clear();
        Press(host, seat, MenuCommands.None);
        var steal = controls.Pending;
        ctx.Check(!controls.Capturing && steal is { } s && s.Action == action
            && s.Binding.Control.Kind == ControlKind.Button && s.Binding.Control.Index == (int)Godot.JoyButton.B
            && s.Losers.Contains(InputAction.FireGuns),
            $"its release captures B for {BindingLabels.Name(action)}, offered as a steal from Fire Guns ({controls.Status})");
        ctx.Check(shell.Screen == OriginalScreen.Keys, $"and the press did not back out of the KEYS page ({shell.Screen})");
        controls.DiscardSteal();
    }

    // The list's scrollbar over the one category longer than its window: the bar spans the window,
    // so its top and its arrows hold still while the list scrolls under them and the thumb alone
    // walks the track. Ends back on the CONTROLS page, which is where it was entered from.
    private static void Scrollbar(
        TestContext ctx, MenuHost host, ScriptedSeat seat, OriginalShell shell, BoardFit fit)
    {
        Click(host, seat, shell, fit, OriginalControlsPage.KeysDoorKey);
        Click(host, seat, shell, fit, OriginalKeysPage.TabKey(OriginalKeysPage.TabCount - 1));
        if (KeysWindow(shell) is not { } head)
        {
            ctx.Check(false, $"the last category's list is longer than its window and carries a bar");
            return;
        }

        ctx.Check(head.Count > head.Rows,
            $"the last category is longer than its window ({head.Count} rows over {head.Rows})");
        float arrowHeight = head.TrackTop - head.Y;
        ctx.Check(Same(head.Y, Row(shell, OriginalKeysPage.CellKey(0, second: false))?.Y ?? -1f),
            $"its bar stands on the window's first line ({head.Y})");

        Wheel(host, seat, fit, head, head.Count);
        ctx.Check(shell.Options.Keys.Top == head.LastTop,
            $"a wheel step scrolls the list to its last window (top {shell.Options.Keys.Top} of {head.LastTop})");
        if (KeysWindow(shell) is not { } end)
        {
            ctx.Check(false, $"the scrolled list still carries its bar");
            return;
        }

        ctx.Check(Same(end.Y, head.Y) && Same(end.TrackTop, head.TrackTop),
            $"the bar's top and its track stay put over the scrolled list ({end.Y} was {head.Y})");
        ctx.Check(Same(end.Y, Row(shell, OriginalKeysPage.CellKey(shell.Options.Keys.Top, second: false))?.Y ?? -1f),
            $"which is still the window's first line, now the tab's row {shell.Options.Keys.Top}");
        ctx.Check(end.ThumbY > head.ThumbY
            && Same(end.ThumbY, end.TrackTop + end.TrackHeight - end.ThumbHeight),
            $"and the thumb alone walks the track, flush at its foot ({head.ThumbY} to {end.ThumbY})");
        var tops = BarTops(shell.Compose(), end.ThumbX);
        ctx.Check(tops.Count >= 2 && Same(Lowest(tops), end.Y) && Holds(tops, end.ThumbY)
            && Highest(tops) <= end.Y + end.Height - arrowHeight + 0.5f,
            $"the drawn bar's marks all stand inside the window, its head on that line ({tops.Count} marks)");
        Click(host, seat, shell, fit, OriginalKeysPage.CancelKey);
    }

    // The way out: a tab press stands another category, and the CONTROLS page's CANCEL CHANGES
    // returns to the Options screen without an exit.
    private static void Leave(
        TestContext ctx, MenuHost host, ScriptedSeat seat, OriginalShell shell, BoardFit fit, List<MenuExit> exits)
    {
        Click(host, seat, shell, fit, OriginalControlsPage.KeysDoorKey);
        Click(host, seat, shell, fit, OriginalKeysPage.TabKey(2));
        ctx.Check(shell.Options.Keys.Tab == 2, $"a tab press stands its category ({OriginalKeysPage.ControlTabs[shell.Options.Keys.Tab].Name})");
        Click(host, seat, shell, fit, OriginalKeysPage.CancelKey);
        ctx.Check(shell.Screen == OriginalScreen.ControlsPrefs, $"CANCEL CHANGES leaves the KEYS page ({shell.Screen})");
        Click(host, seat, shell, fit, OriginalControlsPage.CancelKey);
        ctx.Check(shell.Screen == OriginalScreen.Options, $"and the CONTROLS page's own returns to Options ({shell.Screen})");
        ctx.Check(exits.Count == 0, $"neither page leaves through an exit ({exits.Count})");
    }

    private static bool HoldsKey(IReadOnlyList<Binding> bindings, Godot.Key key)
    {
        foreach (var binding in bindings)
        {
            if (binding.Control.Kind == ControlKind.Key && binding.Control.Index == (int)key)
            {
                return true;
            }
        }

        return false;
    }

    // One seat's three shipped keymaps, each on the identity its own polling site reads.
    private static BindingProfile ShippedProfile()
    {
        var maps = new Dictionary<InputContext, ActionMap>();
        foreach (var context in Enum.GetValues<InputContext>())
        {
            maps[context] = DefaultBindings.MapFor(context, MenuControlsSeats.PadOf(context));
        }

        return new BindingProfile(maps, readsKeyboard: true);
    }

    private static OriginalRow? Row(OriginalShell shell, string key)
    {
        foreach (var row in shell.Rows)
        {
            if (row.Key == key)
            {
                return row;
            }
        }

        return null;
    }

    // The KEYS page's action list as the pointer sees it, or null while the standing tab fits its
    // window and the page draws no bar.
    private static ListWindow? KeysWindow(OriginalShell shell)
    {
        foreach (var list in shell.Lists)
        {
            if (list.Key == OriginalKeysPage.ListKey)
            {
                return list.Window;
            }
        }

        return null;
    }

    // Every picture or fill standing in the scrollbar's own column, by its top, so the arrows and
    // the thumb are read wherever the page's art puts them.
    private static List<float> BarTops(ComposedBoard board, float barX)
    {
        var tops = new List<float>();
        foreach (var picture in board.Pictures)
        {
            if (Same(picture.X, barX))
            {
                tops.Add(picture.Y);
            }
        }

        foreach (var fill in board.Fills)
        {
            if (Same(fill.X, barX))
            {
                tops.Add(fill.Y);
            }
        }

        return tops;
    }

    private static bool Same(float a, float b) => Math.Abs(a - b) < 0.5f;

    private static bool Holds(List<float> tops, float y)
    {
        foreach (float top in tops)
        {
            if (Same(top, y))
            {
                return true;
            }
        }

        return false;
    }

    private static float Lowest(List<float> tops)
    {
        float y = float.MaxValue;
        foreach (float top in tops)
        {
            y = Math.Min(y, top);
        }

        return y;
    }

    private static float Highest(List<float> tops)
    {
        float y = float.MinValue;
        foreach (float top in tops)
        {
            y = Math.Max(y, top);
        }

        return y;
    }

    // A wheel of that many rows at the middle of a list's window, in window pixels.
    private static void Wheel(MenuHost host, ScriptedSeat seat, BoardFit fit, ListWindow window, int steps)
    {
        float x = fit.X(window.X + (window.Width / 2f));
        float y = fit.Y(window.Y + (window.Height / 2f));
        Press(host, seat, new MenuCommands { Pointer = new MenuPointer(x, y, false, false, steps) });
    }

    // One click on a row by key: the press arms it and the release still on it fires, so a click is
    // two frames rather than one.
    private static void Click(MenuHost host, ScriptedSeat seat, OriginalShell shell, BoardFit fit, string key)
    {
        if (Row(shell, key) is not { } row)
        {
            return;
        }

        float x = fit.X(row.X + (row.Width / 2f));
        float y = fit.Y(row.Y + (row.Height / 2f));
        Press(host, seat, new MenuCommands { Pointer = new MenuPointer(x, y, true, true) });
        Press(host, seat, new MenuCommands { Pointer = new MenuPointer(x, y, false, false) });
    }

    private static void Press(MenuHost host, ScriptedSeat seat, MenuCommands frame)
    {
        seat.Enqueue(frame);
        host.Tick(Dt);
    }

    // A seat whose frames a suite writes, and which reads nothing of its own.
    private sealed class ScriptedSeat : IMenuInputSource
    {
        private readonly Queue<MenuCommands> _frames = new();

        public string DeviceLabel => "scripted";

        public bool CapturingText { get; set; }

        public void Enqueue(MenuCommands frame) => _frames.Enqueue(frame);

        public MenuCommands Poll(float dt) => _frames.Count > 0 ? _frames.Dequeue() : MenuCommands.None;

        public void Prime()
        {
        }
    }

    // The seat's capture readers with nothing behind them but what this suite puts there, one per
    // context on the identity that context's rows sit on.
    private sealed class ScriptedCaptureDevices : ICaptureDevices
    {
        private readonly Dictionary<InputContext, ScriptedDevices> _states = new();

        public ScriptedCaptureDevices()
        {
            foreach (var context in Enum.GetValues<InputContext>())
            {
                _states[context] = new ScriptedDevices(MenuControlsSeats.PadOf(context));
            }
        }

        public ScriptedDevices Flight => _states[InputContext.Flight];

        public DeviceId PadOf(InputContext context) => MenuControlsSeats.PadOf(context);

        public IDeviceState For(InputContext context) => _states[context];
    }

    // One frame of scripted hardware: the keys and buttons the suite says are held.
    private sealed class ScriptedDevices : IDeviceState
    {
        private readonly DeviceId _pad;

        public ScriptedDevices(DeviceId pad) => _pad = pad;

        public HashSet<int> Keys { get; } = new();

        public HashSet<int> Buttons { get; } = new();

        public bool IsKeyDown(DeviceId device, int keyCode) =>
            device == DeviceId.Keyboard && Keys.Contains(keyCode);

        public bool IsButtonDown(DeviceId device, int button) => device == _pad && Buttons.Contains(button);

        public bool IsMouseButtonDown(DeviceId device, int button) => false;

        public float AxisValue(DeviceId device, int axis) => 0f;

        public HatDirection HatState(DeviceId device, int hat) => HatDirection.None;
    }
}
