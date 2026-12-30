using System.Collections.Generic;
using CSVM.Extraction;
using CSVM.Mech3.Files;
using CSVM.Session.Campaign;
using CSVM.Session.World;
using CSVM.Spec;
using CSVM.UI.Menu;
using CSVM.UI.Menu.Original;
using CSVM.Utils;
using Godot;

namespace CSVM.Launch;

/// <summary>
/// The whole-window boards the launcher stands with no flight in front of them, composed from the
/// launch's spec and the base paths. They are the load screen for the launch being built, the
/// blackboard over a live graphics switch, and the <c>--menu=pauseboard</c> doors. Those stand a
/// pause sheet alone for a capture. Stateless; the launcher parents what it is handed and owns when each goes
/// up and comes down. Module notes: docs/architecture/Launch.md.
/// </summary>
internal sealed class LaunchBoards(SessionSpec spec, BasePaths paths)
{
    /// <summary>The load screen's line under an authored course's name, the rule the HUD leaves to it.</summary>
    public static string CourseNote => Lines.Text("shell.course_note");

    /// <summary>What the load and pause screens call this flight. An Instant Action mission takes the
    /// wizard's own name for it ("Attacking a Zeppelin"), an authored course its title, anything else
    /// its mode. ⚠ Not ModeName, that is the log file's internal tag ("fly", "stunt").</summary>
    public static string Subject(SessionSpec launch, string dataRoot)
    {
        if (FlownCourse(launch, dataRoot) is { } course)
        {
            return course;
        }

        if (launch.World.IaDef is { } def)
        {
            return Mech3.InstantAction.MissionTypeLabel(def.MissionType);
        }
        return launch.Match.MissionType == DogfightMissionType.StuntRace ? DogfightLobby.StuntRaceName
            : launch.Kind.Versus ? Lines.Text("net.dogfight") : Lines.Text("shell.free_flight");
    }

    /// <summary>The display name of the authored course the launch flies, read from the library the
    /// flight reads (<see cref="Flight.Modes.CourseLibrary.DisplayName"/>), or null.</summary>
    public static string? FlownCourse(SessionSpec launch, string dataRoot) =>
        launch.Kind.Course is { } course && launch.Kind.CourseRefusal == null
            ? Flight.Modes.CourseLibrary.ForLaunch(dataRoot, launch.Det).DisplayName(course.Chapter, course.Name)
            : null;

    /// <summary>The chapter and mode letter a Dogfight door's <c>:chapter:letter</c> suffix names.
    /// A suffix leaving either out names C1, or a Deathmatch with nobody on a team.</summary>
    public static (string Chapter, char Letter) MultiplayerDoor(string aid)
    {
        System.ArgumentNullException.ThrowIfNull(aid);
        var parts = aid.Split(':');
        return (
            parts.Length > 1 && parts[1].Length > 0 ? parts[1] : "C1",
            parts.Length > 2 && parts[2].Length > 0 ? parts[2][0] : 'd');
    }

    /// <summary>The count a Dogfight door's fourth part names as <c>loaded/total</c>, for a board
    /// held for the other machines with that waiting line written out. Null for a door without one.</summary>
    public static (int Loaded, int Total)? WaitingDoor(string aid)
    {
        System.ArgumentNullException.ThrowIfNull(aid);
        var parts = aid.Split(':');
        var count = parts.Length > 3 ? parts[3].Split('/') : System.Array.Empty<string>();
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        return count.Length == 2
            && int.TryParse(count[0], System.Globalization.NumberStyles.None, invariant, out int loaded)
            && int.TryParse(count[1], System.Globalization.NumberStyles.None, invariant, out int total)
            ? (loaded, total)
            : null;
    }

    /// <summary>The leave question a Dogfight door's fifth part stands over the board: <c>host</c>
    /// for the host's, <c>guest</c> for a guest's. Null for a door without one.</summary>
    public static string? LeaveDoor(string aid)
    {
        System.ArgumentNullException.ThrowIfNull(aid);
        var parts = aid.Split(':');
        return parts.Length > 4 ? parts[4] switch
        {
            "host" => UI.Screens.LoadScreens.HostLeaveQuestion,
            "guest" => UI.Screens.LoadScreens.GuestLeaveQuestion,
            _ => null,
        } : null;
    }

    /// <summary>The load screen for the launch the spec describes. A campaign launch takes the
    /// original's chart sheet for the mission at <paramref name="missionSeq"/>, the spec's own
    /// position by default. Everything else takes its blackboard (docs/org/loading-screen.md).
    /// <paramref name="teamedLobby"/> picks a Dogfight's team dialog, and a door's
    /// <paramref name="briefingKey"/> names that dialog outright. A career sortie's <paramref name="orders"/> stand in for
    /// the blackboard (G91).</summary>
    public UI.Screens.LoadBoard LoadScreen(
        bool campaign, string? missionType, int? missionSeq, bool teamedLobby, string? briefingKey = null, UI.Boards.ComposedBoard? orders = null)
    {
        if (!campaign && orders != null)
        {
            var sortie = UI.Screens.LoadBoard.Build(paths.DataRoot, paths.Data.Rimage, paths.Data.Zrdr, paths.Data.Messages, false, string.Empty, null,
                orders: (orders, CareerSortieBriefing.LoadPropellerAt));
            sortie.CaptureDir = spec.Labs.DebugLoad ?? string.Empty;
            return sortie;
        }

        // The blackboard writes its dialog's own texts, and takes this heading only when no dialog
        // describes the flight. The chart sheet writes no words of ours at all.
        string subject = campaign ? string.Empty : LaunchSubject().ToUpperInvariant();
        var sheet = campaign
            ? CampaignLoadSheet(missionSeq ?? spec.World.CampaignMissionSeq ?? 0)
            : null;
        string? briefing = briefingKey
            ?? (campaign || missionType != null ? null : LaunchBriefing(teamedLobby));
        // A course is ours too: its name heads the board, the one rule under it.
        string? note = !campaign && spec.Kind.Course != null && spec.Kind.CourseRefusal == null ? CourseNote : null;
        var board = UI.Screens.LoadBoard.Build(
            paths.DataRoot, paths.Data.Rimage, paths.Data.Zrdr, paths.Data.Messages, campaign, subject, missionType, sheet, briefing, note);
        if (briefing != null)
        {
            Log.Info("ui", $"load screen: {spec.World.Chapter} Dogfight reads {briefing}");
        }
        board.CaptureDir = spec.Labs.DebugLoad ?? string.Empty;
        return board;
    }

    /// <summary>The blackboard a live graphics switch stands over a flying world, headed
    /// <paramref name="subject"/>.</summary>
    public UI.Screens.LoadBoard SwitchScreen(string subject)
    {
        var board = UI.Screens.LoadBoard.Build(paths.DataRoot, paths.Data.Rimage, paths.Data.Zrdr, paths.Data.Messages, false, subject, null);
        board.CaptureDir = spec.Labs.DebugLoad ?? string.Empty;
        return board;
    }

    /// <summary>The <c>--menu=</c> pause doors, each standing its sheet under <paramref name="parent"/>:
    /// <c>pauseboard-ia</c>, <c>pauseboard-mp</c> and <c>pauseboard</c>. The pause sheet stands only
    /// while a mission is halted, so a shot of it needs a door of its own. Any other aid draws
    /// nothing.</summary>
    public void ShowPauseAid(string aid, Node parent)
    {
        // The campaign door's arguments name the mission and how many of its objectives are marked.
        // That is the whole of what the reference stills differ by.
        if (aid.StartsWith("pauseboard-ia", System.StringComparison.Ordinal))
        {
            var parts = aid.Split(':');
            ShowInstantActionPauseSheet(
                parent,
                parts.Length > 1 && parts[1].Length > 0 ? parts[1] : "C1",
                parts.Length > 2 && parts[2].Length > 0 ? parts[2] : "stunt_flying");
        }
        else if (aid.StartsWith("pauseboard-mp", System.StringComparison.Ordinal))
        {
            var (chapter, letter) = MultiplayerDoor(aid);
            ShowMultiplayerPauseSheet(parent, chapter, letter);
        }
        else if (aid.StartsWith("pauseboard", System.StringComparison.Ordinal))
        {
            var parts = aid.Split(':');
            ShowPauseSheet(
                parent,
                parts.Length > 1 && int.TryParse(parts[1], out int cm) ? cm : 1,
                parts.Length > 2 && int.TryParse(parts[2], out int done) ? done : 0);
        }
    }

    // A Dogfight's multiplayer dialog, from its chapter, its type and whether a lobby pilot joined a
    // team. The session's pause board resolves the same key off its seats. Null for anything else.
    private string? LaunchBriefing(bool teamedLobby) =>
        spec.Kind.Versus
            ? UI.Screens.LoadScreens.MultiplayerKey(spec.World.Chapter, spec.Match.MissionType, teamedLobby)
            : null;

    // The chart sheet a story position resolves. It is the loading dialog the mission's storage
    // address names, that mission's objectives for the parchment, and the profile's memento.
    private UI.Screens.LoadSheet? CampaignLoadSheet(int seq)
    {
        if (CampaignMissionAt(seq) is not { } named)
        {
            Log.Warn("ui", $"load screen: cm_sequence names no mission at seq {seq}");
            return null;
        }

        string key = UI.Menu.EscapeDialog.CampaignKey(named.Campaign, named.Mission);
        var sheet = UI.Screens.LoadSheet.Load(
            paths.Data.Zrdr, paths.Data.Messages,
            paths.Data.LoadChapter(named.ChapterFolder, named.MissionFolder).MissionZrdr,
            key, SeatedMemento());
        if (sheet == null)
        {
            Log.Warn("ui",
                $"load screen: Loading.zrd has no sheet for {named.ChapterFolder}/{named.MissionFolder}");
            return null;
        }

        // The screen is torn down before the world appears, so this line is the only record of
        // which mission's chart a launch actually drew.
        string map = sheet.State.Map?.Bitmap ?? "-";
        Log.Info("ui",
            $"load screen: {named.ChapterFolder}/{named.MissionFolder} {key} map={map} objectives={sheet.Objectives.Count}");
        return sheet;
    }

    // The mission a sequence position names, or null where cm_sequence carries none.
    private CampaignMission? CampaignMissionAt(int seq)
    {
        CampaignMission? found = null;
        foreach (var mission in Mech3.Files.CampaignSequence.Load(paths.Data.Zrdr))
        {
            if (mission.Seq == seq)
            {
                found = mission;
            }
        }

        return found;
    }

    // The Original presentation's pause sheet over the whole window, standing on its own with no
    // mission behind it. The objectives are the named mission's own, and the ownship icon sits on
    // its authored PLAYER_INIT spawn, so nothing on the screen is invented. There is no world, so
    // the zeppelin icon is absent (docs/org/pause-screen.md).
    private void ShowPauseSheet(Node parent, int ordinal, int completed)
    {
        int last = System.Math.Max(0, Mech3.Files.CampaignSequence.Load(paths.Data.Zrdr).Count - 1);
        int seq = System.Math.Clamp(ordinal - 1, 0, last);
        if (CampaignMissionAt(seq) is not { } named)
        {
            Log.Warn("ui", $"pause aid: cm_sequence names no mission at seq {seq}");
            return;
        }

        ZrdrSet missionZrdr = paths.Data.LoadChapter(named.ChapterFolder, named.MissionFolder).MissionZrdr;
        var sheet = UI.Screens.PauseSheet.Load(
            paths.Data.Zrdr, paths.Data.Messages,
            UI.Menu.EscapeDialog.CampaignKey(named.Campaign, named.Mission), instantAction: false);
        if (sheet == null)
        {
            Log.Warn("ui", $"pause aid: no escape.zrd sheet for {named.ChapterFolder}/{named.MissionFolder}");
            return;
        }

        var readout = PauseAidReadout(sheet, missionZrdr, completed);
        StandPauseSheet(parent, sheet, () => readout);
        Log.Info("ui",
            $"pause aid: {named.ChapterFolder}/{named.MissionFolder} sheet with {completed} objective(s) marked");
    }

    // The Instant Action sortie's own pause sheet with no sortie behind it: the blackboard its
    // chapter and mission type resolve. It carries no map, memento or parchment, so it needs no
    // readout at all (docs/org/pause-screen.md).
    private void ShowInstantActionPauseSheet(Node parent, string chapter, string missionType)
    {
        if (UI.Screens.LoadScreens.LetterFor(missionType) is not { } letter)
        {
            Log.Warn("ui", $"pause aid: '{missionType}' is no Instant Action mission type");
            return;
        }

        string key = UI.Menu.EscapeDialog.InstantActionKey(
            Mech3.Files.CampaignSequence.ChapterNumber(chapter), letter);
        var sheet = UI.Screens.PauseSheet.Load(paths.Data.Zrdr, paths.Data.Messages, key, instantAction: true);
        if (sheet == null)
        {
            Log.Warn("ui", $"pause aid: no ia_escape.zrd sheet for {chapter} {missionType} ({key})");
            return;
        }

        StandPauseSheet(parent, sheet, () => UI.Screens.PauseReadout.Empty);
        Log.Info("ui", $"pause aid: {chapter} {missionType} draws {sheet.State.Key}");
    }

    // A Dogfight's pause sheet with no match behind it, for the mode the letter names on that
    // chapter's environment. docs/org/pause-screen.md.
    private void ShowMultiplayerPauseSheet(Node parent, string chapter, char letter)
    {
        if (UI.Screens.LoadScreens.MultiplayerKey(chapter, letter) is not { } key)
        {
            Log.Warn("ui", $"pause aid: no lobby environment flies {chapter}");
            return;
        }

        var sheet = UI.Screens.PauseSheet.LoadMultiplayer(paths.Data.Zrdr, paths.Data.Messages, key);
        if (sheet == null)
        {
            Log.Warn("ui", $"pause aid: no escape.zrd or Loading.zrd sheet for {chapter} ({key})");
            return;
        }

        StandPauseSheet(parent, sheet, () => UI.Screens.PauseReadout.Empty);
        Log.Info("ui", $"pause aid: {chapter} Dogfight draws {sheet.State.Key}");
    }

    // The sheet on the board layer under the parent, then paused, so it stands as a halted
    // mission's does.
    private void StandPauseSheet(Node parent, UI.Screens.PauseSheet sheet, System.Func<UI.Screens.PauseReadout> readout)
    {
        var pause = new Flight.Modes.PauseState();
        var board = OriginalPauseBoard.Build(
            pause, _ => new UI.Boards.MenuInput { Keyboard = true }, paths.DataRoot, paths.Data.Rimage, sheet, readout);
        var layer = new CanvasLayer { Name = "pause_board_aid", Layer = Display.HudLayers.Board };
        layer.AddChild(board);
        parent.AddChild(layer);
        pause.TryToggle(0);
    }

    private UI.Screens.PauseReadout PauseAidReadout(UI.Screens.PauseSheet sheet, ZrdrSet missionZrdr, int completed)
    {
        var objectives = UI.Menu.BriefingObjectives.Load(
            missionZrdr.LoadFile("objectives.json"), paths.Data.Messages);
        var rows = new List<UI.Screens.PauseObjective>(objectives.Count);
        for (int i = 0; i < objectives.Count; i++)
        {
            rows.Add(new UI.Screens.PauseObjective(objectives[i].Text, i < completed));
        }

        var icons = new List<UI.Screens.PauseWorldIcon>();
        if (sheet.Shared.OwnShip.Length > 0
            && Flight.Modes.SpawnPoints.LoadPlayerInit(missionZrdr) is { } init)
        {
            // Through the readout's own conversion off a nose vector, never off the spawn's heading
            // degrees. Those are the mission data's yaw, which runs opposite the compass.
            var nose = new Basis(Vector3.Up, Mathf.DegToRad(init.Spawn.HeadingDeg)) * Vector3.Forward;
            if (UI.Screens.PauseReadout.Icon(
                sheet.Shared.OwnShip, init.Spawn.Position.X, init.Spawn.Position.Z,
                nose.X, nose.Z) is { } ship)
            {
                icons.Add(ship);
            }

            if (sheet.State.Map is { } map
                && !map.TryProject(init.Spawn.Position.X, init.Spawn.Position.Z, out _))
            {
                Log.Info("ui",
                    $"pause aid: the mission's spawn sits off the chart's window, so no ownship icon draws");
            }
        }

        return new UI.Screens.PauseReadout(rows, SeatedMemento(), icons);
    }

    // The picture the seated profile hangs, read back off the store the cabin's chooser writes.
    // This screen, a real pause and the cabin wall all draw the one name. A launch or a door with
    // no profile behind it draws the seeded keepsake (docs/org/pause-screen.md).
    private string SeatedMemento() =>
        CampaignMementos.BitmapFor(
            spec.World.CampaignProfile is { } name
                ? CampaignProfileStore.ForSession(spec.World.ProfilesDir).Load(name)
                : null);

    private string LaunchSubject() => Subject(spec, paths.DataRoot);
}
