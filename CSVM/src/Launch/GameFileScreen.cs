using System;
using CSVM.Display;
using CSVM.Extraction;
using CSVM.Spec;
using CSVM.UI.Menu.Original;
using CSVM.UI.Screens;
using CSVM.Utils;
using Godot;

namespace CSVM.Launch;

/// <summary>The screen a menu launch stops at before any sound archive opens, for the <see cref="Launcher"/>. It is the
/// picker, or the photosensitivity warning and the question about the files found. A pick goes to the host, and the
/// screen asks again while the menus cannot read it.</summary>
internal sealed class GameFileScreen
{
    private readonly Node _host;
    private readonly Func<IGameFileSource, BasePaths> _take;
    private readonly Action _quit;
    private readonly Action _done;
    private SessionSpec _spec = null!;
    private string _aid = string.Empty;
    private SourceScreen? _screen;

    /// <summary>Nothing shows until <see cref="Show"/>. <paramref name="take"/> binds the files a player picked, and
    /// <paramref name="done"/> runs once the screen has nothing left to ask.</summary>
    public GameFileScreen(Node host, Func<IGameFileSource, BasePaths> take, Action quit, Action done)
    {
        _host = host;
        _take = take;
        _quit = quit;
        _done = done;
    }

    /// <summary>Whether the screen is up.</summary>
    public bool Standing => _screen != null;

    /// <summary>Shows the screen over <paramref name="paths"/>' game files, or returns false when there is nothing to show.
    /// It is the picker when no game files were found or the menus cannot read them. Otherwise it is the photosensitivity
    /// warning and the question, each owed once. <paramref name="aid"/> is the <c>--menu=</c> word.
    /// Esc leaves through the host's own input, which quits.
    /// ⚠ Only a player at the controls is asked a question; a scripted run never saves an answer.</summary>
    public bool Show(BasePaths paths, SessionSpec spec, string aid, bool ask)
    {
        _spec = spec;
        _aid = aid;
        // --menu=flash-warning shows the photosensitivity warning alone, every time, and saves nothing.
        bool warningAid = aid == "flash-warning";
        bool readable = OriginalAvailability.Load(paths.DataRoot, out string? fault) != null;
        if (spec.Host.SyntheticData && readable)
        {
            return false;
        }

        string? refused = readable ? null : paths.Game is { } game ? $"'{game.Location}' ({fault})" : spec.Host.SyntheticData ? fault : null;
        var store = spec.IsScripted || warningAid ? null : OptionsStore.UserOptions();
        string? remembered = spec.Det ? null : RememberedInstall.Get();
        var roots = InstallSearchRoots.ForThisMachine() with { Beside = paths.RepoRoot };
        var candidates = InstallLocator.Candidates(roots, remembered);
        string preFill = candidates.Count > 0 ? candidates[0] : remembered ?? string.Empty;
        var flow = new SourceFlow(paths.DataRoot, readable ? paths.Game : null, preFill, store, ask && !warningAid,
            warn: warningAid || spec.WarnsOfFlashing)
        { Refused = refused };
        if (flow.View == SourceView.Done)
        {
            return false;
        }

        if (flow.View == SourceView.Asking)
        {
            // The picker leaves only through a pick, which loads new game data. Its copy may replace
            // the folder this data's sound archive holds open, which Windows refuses to rename.
            paths.Data.Sounds?.Dispose();
            Log.Error("core", $"no game files: {(refused == null ? "none found" : "the menus cannot read " + refused)}, showing the picker remembered={remembered ?? "none"} candidates={candidates.Count} prefill={(preFill.Length == 0 ? "none" : preFill)}");
        }
        else
        {
            Log.Info("core", $"game files: {paths.Game?.Location}, asking {flow.View} once");
        }

        _screen = SourceScreen.Build(flow, Leave, _quit);
        _host.AddChild(_screen);
        Callable.From(ApplyAid).CallDeferred();
        return true;
    }

    // The screen's hand-back. A pick or a copy has the host rebind the game files, as the launch bound
    // them after BasePaths.Resolve.
    private void Leave()
    {
        var flow = _screen!.Flow;
        _host.RemoveChild(_screen);
        _screen.QueueFree();
        _screen = null;
        if (flow.Warned)
        {
            // The warning's Reduce Flashing choice, from the screen itself: the options file may not have taken it.
            ReduceFlashingSetting.Lookup.ResolveFrom(_spec.WordFlags[ReduceFlashingSetting.Lookup],
                flow.FlashingPicked ? flow.ReduceFlashing : WordSettings.ReadSaved(_spec.Det)[ReduceFlashingSetting.Lookup],
                new SettingContext(_spec.Det, GraphicsMode.Enhanced, WordSettings.Panes));
        }

        if (flow.Picked && flow.Source is { } source)
        {
            foreach (string missing in flow.Missing)
            {
                Log.Warn("core", $"game files: the copy found no {missing} in the source");
            }

            Log.Info("core", $"game files: {source.Location}, picked");

            // The pick's own menus may not read either, which asks again with the fault named.
            if (Show(_take(source), _spec, _aid, ask: false))
            {
                return;
            }
        }

        _done();
    }

    // The screen's screenshot doors, through --menu= like the menu's own: source-picker[:<folder>]
    // opens the picker, and source-pick:<path> fills the field and presses Use these files.
    private void ApplyAid()
    {
        if (_screen is not { } screen)
        {
            return;
        }

        int colon = _aid.IndexOf(':');
        string name = colon < 0 ? _aid : _aid[..colon];
        string? argument = colon < 0 ? null : _aid[(colon + 1)..];
        switch (name)
        {
            case "source-picker":
                screen.OpenPicker(argument);
                break;
            case "source-pick" when argument != null && screen.Flow.View == SourceView.Asking:
                screen.Flow.InstallPath = argument;
                screen.Press(screen.DefaultButton.Text);
                break;
        }
    }
}
