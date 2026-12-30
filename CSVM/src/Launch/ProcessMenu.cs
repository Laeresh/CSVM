using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Files;
using CSVM.Session.Campaign;
using CSVM.Session.Career;
using CSVM.Spec;
using CSVM.UI.Boards;
using CSVM.UI.Menu;
using CSVM.UI.Menu.Original;
using CSVM.Utils;
using Godot;

namespace CSVM.Launch;

/// <summary>
/// The process's one menu. Its host is built on the first show, with the presentation, the shared
/// features, seat 0 and the menu's audio service. It also holds the Original layout
/// the availability check loads, the cold start's <c>--menu=</c> aid, the wheel steps <c>_Input</c>
/// counts, and the in-flight Preferences leaf. The presentations' screens go up under the
/// launcher's node, and the paths are read live, as an extraction's hand-back re-resolves them.
/// Module notes: docs/architecture/Launch.md.
/// </summary>
internal sealed class ProcessMenu(Node parent, LaunchAudio audio, NetFlight net, System.Func<BasePaths> paths,
    System.Action<MenuExit> exit)
{
    // Wheel steps turned since the menu seat last read them, positive toward a list's foot.
    private int _wheel;
    private MenuAudioService? _audio;
    // The decoded menu layout the Original presentation composes from, loaded once by the
    // availability check and handed to every Original instance the registry creates.
    private MenuLayout? _originalLayout;
    // The --menu= aid, held for the cold start alone. The first presentation created reads it and the
    // first Show consumes it, so no return from flight and no switch re-enters its screen.
    private string? _aid;
    // The process's one chapter cinema, so a chapter's film plays once per program run. Entering
    // the campaign plays it; leaving to the main menu and coming back does not. A restart plays the
    // current chapter's film again until that chapter's first mission has been flown. This is a
    // chosen behaviour, not a decoded one: the original's rule sits behind GUI callback 2151, which
    // nothing here decodes. Do not replace it with a latch persisted in the profile.
    private ChapterCinema? _chapterCinema;
    // The process's one closing cinema, so the campaign's last film plays once per program run
    // however often the player reopens the book afterwards. Its gate is the seated profile's own
    // completion, not a stored flag. A second profile that finishes in the same run does not get it
    // again. Do not replace it with a latch persisted in the profile.
    private ClosingCinema? _closingCinema;

    /// <summary>The menu host, null until the menu's first show.</summary>
    public MenuHost? Host { get; private set; }

    /// <summary>How many local seats the player setup admits, read on the first show. A headset or
    /// its stand-in holds it to one.</summary>
    public System.Func<int> SeatLimit { get; init; } = static () => PlayerSetupFeature.MaxSeats;

    /// <summary>The notice the menu's first show posts (<see cref="MenuNoticeFeature"/>), or null.</summary>
    public System.Func<string?> Notice { get; init; } = static () => null;

    /// <summary>What opens the paint editor over the menu, or null for no editor. Read on the menu's first show.</summary>
    public System.Func<System.Action<PaintVisit>?> PaintEditor { get; init; } = static () => null;

    /// <summary>Whether the paint editor stands over the menu, which then holds still.</summary>
    public System.Func<bool> Painting { get; init; } = static () => false;

    /// <summary>Counts <paramref name="steps"/> wheel steps for the menu seat's next read.</summary>
    public void TurnWheel(int steps) => _wheel += steps;

    /// <summary>Shows the menu at <paramref name="destination"/>, building the host on the first
    /// show. It answers the cold start's aid, empty on every later show. The presentation
    /// created inside the first show reads the aid; it is consumed here.
    /// </summary>
    public string Show(SessionSpec cli, SessionSpec spec, UI.Screens.BuildStamp stamp, MenuReturnDestination destination)
    {
        Host ??= Build(cli, spec, stamp);
        string aid = _aid ?? string.Empty;
        Host.Show(destination);
        _aid = null;
        return aid;
    }

    /// <summary>The in-flight Preferences leaf both pause boards open, over the decoded layout the
    /// Original presentation composes from and the menu's audio service for its cues. The host's
    /// rebinding feature means a rebind over the pause edits the keymap the menu edits. Its apply
    /// is <paramref name="persist"/>. Null where no layout reads.</summary>
    public UI.Menu.Original.PausePreferences? PauseOptions(System.Action<OptionsApplyExit> persist)
    {
        OriginalAvailable(PresentationId.Original);
        var controls = Host != null && Host.Features.TryGet<ControlsFeature>(out var feature)
            ? feature
            : null;
        return UI.Menu.Original.PausePreferences.Build(paths().DataRoot, paths().Data.Rimage, _originalLayout, controls, persist, _audio);
    }

    // The career aids' store, emptied first so a reused process id poses the same gangs.
    internal static System.Func<CareerStore> ScratchCareers()
    {
        string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "csvm-aid-careers",
            System.Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (System.IO.Directory.Exists(dir))
        {
            System.IO.Directory.Delete(dir, recursive: true);
        }

        var store = new CareerStore(dir);
        return () => store;
    }

    // The menu host: the presentation, the shared features, the audio service and the launcher's
    // exit sink. Its first seat is the keyboard plus every unclaimed pad, with the mouse as its
    // pointer. The active presentation is settled through PresentationResolution.
    private MenuHost Build(SessionSpec cli, SessionSpec spec, UI.Screens.BuildStamp stamp)
    {
        var at = paths();
        // ⚠ No live mix preview in a run that drives itself. A scripted walk across the AUDIO page
        // would make that run's mix a function of the walk. A --no-det run with a scripted flag is
        // still such a run, which is why both halves are read rather than Det alone.
        _audio = new MenuAudioService(audio.Music, audio.FindSound,
            at.Data.Rof, previews: !spec.Det && spec.ScriptedBy.Length == 0);
        parent.AddChild(_audio);
        var seatInput = new MenuInput { Keyboard = true, PadHints = spec.Labs.DebugPadHints };
        // Seat 0 is player 1, so it navigates on the menu keymap that player saved.
        seatInput.LoadSavedKeymap(1);
        var seat = new PointerSeat(
            new UI.Screens.MenuInputSeat(seatInput), MousePosition, () => PrimaryPressed(stamp), TakeWheel,
            ScreenPointer.SecondaryPressed, () => Godot.Input.IsKeyPressed(Godot.Key.Shift));
        var registry = new PresentationRegistry();
        // The factories read the aid when they run, which is inside a Show. The cold start's instance
        // gets it, and the fresh instance a switch creates gets none.
        _aid = cli.Kind.MenuStartScreen;
        // --profiles= names the cabin's store as well as the flight's. A cabin launch carries the
        // flag into the flight, and the profile the cabin seated must load there.
        var profiles = cli.World.ProfilesDir is { } profilesDir ? CampaignProfileStore.ForSession(profilesDir) : null;
        registry.Register(PresentationId.Original,
            () => new OriginalPresentation(parent, at.DataRoot, _originalLayout!, _aid ?? string.Empty, seatInput, spec.Labs.DebugJoin, at.Data)
            {
                DebugPointer = spec.Labs.DebugPointer,
                DebugWideBoard = spec.Labs.DebugWideBoard,
                DebugPageOverlay = spec.Labs.DebugPageOverlay,
                CampaignProfiles = profiles,
            });
        var host = new MenuHost(registry, _audio, exit);
        host.Availability = OriginalAvailable;
        host.Held = () => stamp.DesktopModeNotice?.Visible == true || Painting();
        var painter = PaintEditor();
        host.Features.Add(new FreeFlightFeature());
        // The courses a launch would read, so the menu offers no course the flight cannot find and
        // greys the planes the flight would refuse.
        // Built per call, never once: the paths are read live.
        Flight.Modes.CourseLibrary Courses() => Flight.Modes.CourseLibrary.ForLaunch(paths().DataRoot, spec.Det);
        // The career races over the generated worlds these courses were laid on, listed as each menu opens.
        Session.Career.GeneratedRaceCourses.Set(Courses());
        host.Features.Add(InstantActionFeature.ForGameData(at.Data, chapter =>
        {
            var library = Courses();
            return library.List(chapter).Select(f => (f.Name, library.DisplayName(chapter, f.Name))).ToList();
        }, (chapter, name) => Courses().Load(chapter, name, out _)));
        // Before the seat: the host lends the setup feature's seat list once the feature is in,
        // so seat 0 has to be joined through it.
        host.Features.Add(new PlayerSetupFeature { SeatLimit = SeatLimit() });
        var notice = new MenuNoticeFeature();
        if (Notice() is { } message)
        {
            notice.Post(message);
        }

        host.Features.Add(notice);
        var strings = UiStrings.TryLoad(at.DataRoot) ?? UiStrings.Empty;
        // The import reads the install the player picked, the game files' folder, the one the
        // original's setup recorded, then every install the locator finds. A deterministic run
        // reads no saved options and no player's saves.
        host.Features.Add(new HangarFeature(strings, StockAirframes.Node, () => StockLoadouts.Load(), at.Data.Zrdr)
        {
            PaintEditor = painter,
            CampaignOwner = plane => (profiles ?? CampaignProfileStore.UserProfiles()).OwnerOf(plane),
            OriginalSaves = () => spec.Det ? System.Array.Empty<System.Collections.Generic.IReadOnlyList<string>>()
                : CustomPlaneRecord.FindSaves(new[] { Extraction.RememberedInstall.Get(), paths().Game?.Location, Extraction.InstallLocator.Registered() }),
        });
        // The campaign feature carries both cinemas because the presentation reads it and cannot
        // reach this module to play a film through.
        _chapterCinema = new ChapterCinema(audio.PlayCinema, audio.StopCinema);
        _closingCinema = new ClosingCinema(audio.PlayCinema, audio.StopCinema);
        host.Features.Add(new CampaignFeature(
            strings, StockAirframes.Node, _chapterCinema, _closingCinema)
        { Data = at.Data });
        // A career aid poses over a fresh scratch store with a fixed seed; no aid touches user://Careers.
        host.Features.Add(UI.Menu.Original.OriginalLogbookScreen.IsAid(cli.Kind.MenuStartScreen)
            ? new CareerFeature(ScratchCareers(), () => StockLoadouts.Load(), () => 1, () => CareerNations.Load(), () => CareerWeather.Load(), names: () => AceNames.Load()) { PaintEditor = painter }
            : new CareerFeature(CareerStore.UserCareers, () => StockLoadouts.Load(), nations: () => CareerNations.Load(), weather: () => CareerWeather.Load(), names: () => AceNames.Load()) { PaintEditor = painter });
        // The keymap editor writes through the per-player binding store, with player 1's stick rows split
        // off to the profile files. A reset takes them from the stick defaults. Injected so the
        // feature stays engine-free for a suite.
        host.Features.Add(new ControlsFeature(
            (player, profile) => CSVM.Sticks.StickScreens.Save(player, profile, CSVM.Sticks.StickProfiles.Live,
                (who, keymap) => CSVM.Bindings.BindingStore.UserBindings().Save(who, keymap)),
            CSVM.Sticks.StickScreens.OpenUserFolder,
            () => CSVM.Sticks.StickProfiles.Live));
        // The multiplayer door, built over the carrier and the master server the spec settles. Its
        // lobby offers the courses a launch would read, as Instant Action does.
        var door = net.OpenDoor(spec);
        door.Courses = chapter => Flight.Modes.CourseLibrary.ForLaunch(paths().DataRoot, spec.Det).Choices(chapter);
        host.Features.Add(door);
        host.AddSeat(seat);
        string? reason = host.Select(spec.Kind.PresentationOverride);
        string why = reason == null ? "" : $" reason={reason}";
        Log.Info("ui", $"menu presentation active={host.Selected} requested={host.Requested}{why}");
        return host;
    }

    // The host's availability answer. Original needs the decoded layout and every file its asset
    // manifest classes required. The layout it loads is kept for the presentation itself. Asked
    // again on every switch, so a tree repaired between the two answers is seen. Every other id is
    // available once registered.
    private string? OriginalAvailable(PresentationId id)
    {
        if (id != PresentationId.Original)
        {
            return null;
        }

        var layout = OriginalAvailability.Load(paths().DataRoot, out var reason, out var degraded);
        if (layout != null)
        {
            _originalLayout = layout;
        }

        if (degraded != null)
        {
            Log.Info("ui", $"original presentation: {degraded}");
        }

        return reason;
    }

    // The mouse in window pixels, the pointer half of seat 0: the viewport's last known position,
    // which the Original presentation maps into its authored space. The theater screen's pointer
    // stands in for it under a headset (ScreenPointer).
    private (float X, float Y)? MousePosition() =>
        ScreenPointer.Read(parent.GetViewport()) is { } pointer ? (pointer.At.X, pointer.At.Y) : null;

    // The primary button, the press half of seat 0's pointer. ⚠ Keep the stamp's check. Original
    // polls the button instead of taking GUI events, so a folder icon's click would also press the
    // plaque under it.
    private bool PrimaryPressed(UI.Screens.BuildStamp stamp) =>
        ScreenPointer.Read(parent.GetViewport()) is { } pointer && pointer.Pressed && !stamp.HoldsPointer(pointer.At);

    // The wheel steps counted since the last read, the wheel half of seat 0's pointer.
    private int TakeWheel()
    {
        int steps = _wheel;
        _wheel = 0;
        return steps;
    }
}
