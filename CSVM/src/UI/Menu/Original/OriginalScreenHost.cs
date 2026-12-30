using System;
using System.Collections.Generic;
using CSVM.Bindings;
using CSVM.Display;
using CSVM.Flight.Hangar;
using CSVM.Mech3.Files;
using CSVM.UI.Boards;
using CSVM.UI.Campaign;

namespace CSVM.UI.Menu.Original;

/// <summary>What a standalone screen module reads off the shell and calls back into it for: the
/// focus, pointer and dialog state tied to whatever screen is showing, the shared dialog-raising
/// and focus-setting seams, the shell-wide chrome a module draws over (the seat strip, the plate
/// pages' row rule), and the points where one family's flow crosses into another (the door a build
/// opens on, a return that resumes one of them, the hangar the Build button opens and the per-seat
/// walk FLY MISSION begins). Every module stands on it, and so does each module's test fake.</summary>
public interface IOriginalScreenHost
{
    /// <summary>The screen showing.</summary>
    OriginalScreen Screen { get; }

    /// <summary>Whether a dialog stands over the screen.</summary>
    bool DialogOpen { get; }

    /// <summary>The focused row's key, or "".</summary>
    string FocusedKey { get; }

    /// <summary>The showing screen's focus index, shared with every other family.</summary>
    int FocusedRow { get; set; }

    /// <summary>The row index a pointer press is holding, or -1.</summary>
    int PressedRow { get; }

    /// <summary>The row index the pointer stands on, or -1.</summary>
    int HoveredRow { get; }

    /// <summary>The focus the raise of the standing dialog took, which the screen under the box
    /// still draws itself from, or -1. Meaningless while no dialog stands.</summary>
    int FocusBeforeDialog { get; }

    /// <summary>The pointer's last authored position, or null when the seat has none.</summary>
    (float X, float Y)? Pointer { get; }

    /// <summary>How the row being activated was pressed: by the pointer, a double-click, Shift held. A plain key press
    /// outside a pointer's activation.</summary>
    OriginalPress Press => default;

    /// <summary>The device a host's copy hint names, the one the seat last moved.</summary>
    CopyWay CopyWay { get; }

    /// <summary>The campaign's own build store, where a purchase over the cabin's wallet writes.</summary>
    CustomPlaneStore? CampaignPlanes { get; }

    /// <summary>The string table the menu reads its words from, empty where none is loaded.</summary>
    UiStrings MenuStrings { get; }

    /// <summary>The launch's game data, the bot rows' pilot names among it; empty where none is
    /// loaded.</summary>
    Spec.GameData Data { get; }

    /// <summary>Whether a build can be made at all: a hangar feature and a build store together.</summary>
    bool CanBuildPlane { get; }

    /// <summary>The first seat's control for <paramref name="action"/> as its hints name it (<see cref="MenuInput.Hint"/>).
    /// It is a pad's glyph or a key's words, empty where the seat reaches none.</summary>
    ControlLine Hint(InputAction action) => ControlLine.Empty;

    /// <summary>Opens a screen directly, the shell's own graph switch.</summary>
    void Open(OriginalScreen screen);

    /// <summary>Puts the focus on the row carrying a key, when the current rows have it.</summary>
    void FocusKey(string key);

    /// <summary>Raises a messagebox over whatever screen is showing.</summary>
    void RaiseDialog(string message, DialogIcon icon, params OriginalDialogAnswer[] answers);

    /// <summary>Drops a standing messagebox without answering it, which every door onto a new
    /// screen does: the box belonged to the screen being left.</summary>
    void CloseDialog();

    /// <summary>Applies one frame of the driving seat's commands through the shell's own input
    /// loop, so a press made for the player lands with their focus, cues and doors. What a
    /// screenshot aid's script replays.</summary>
    void Frame(MenuCommands commands);

    /// <summary>Puts a cinema in front of the screen: <paramref name="play"/> starts it with the
    /// callback that ends it, and <paramref name="then"/> runs on the frame it stops. Without a
    /// player behind the shell the film never starts, so the arrival is immediate.</summary>
    void PlayFilm(Action<Action> play, Action then);

    /// <summary>An art name's strip pixel size, or null when the file is not there.</summary>
    (int Width, int Height)? Measure(string art);

    /// <summary>Re-reads the cabin's profile after a purchase or a sale through its wallet.</summary>
    void ResumeCampaign();

    /// <summary>Re-reads Instant Action's Pilot Plane list off the build store.</summary>
    void RefreshInstantActionRoster();

    /// <summary>Re-reads the shared roster off the build store after it changes.</summary>
    void RefreshRosterFromStore();

    /// <summary>Re-reads both rosters after an edit saved plane <paramref name="from"/> as
    /// <paramref name="to"/>, every seat and the Pilot Plane pick that stood on it moved onto it. A
    /// <paramref name="refitted"/> plane may have moved its guns, so those seats drop back to its own fit.</summary>
    void FollowEditedPlane(string from, string to, bool refitted);

    /// <summary>Opens the hangar, wallet-free from Instant Action's Build Custom Plane and over
    /// <paramref name="wallet"/> from the cabin's PLANE CONSTRUCTION.</summary>
    void OpenHangar(IHangarWallet? wallet);

    /// <summary>Opens the hangar's plane list over the wallet-free store with no build behind it, Instant
    /// Action's Manage Planes.</summary>
    void OpenPlaneList();

    /// <summary>Imports the original game's saved planes into the wallet-free store, Instant
    /// Action's own Import beside Build Custom Plane.</summary>
    void ImportOriginalPlanes();

    /// <summary>Starts the per-seat aircraft walk from Instant Action, the launch itself where
    /// nobody is left to pick.</summary>
    MenuExit? BeginSeatWalk();

    /// <summary>The mission NEXT MISSION launches, as a <c>cm_sequence</c> index: the cabin cheat's
    /// own pull-down pick while one stands in its buffer, else <paramref name="ordinary"/>. The
    /// buffer is the shell's, the three typed cheats crossing every screen family.</summary>
    int CheatedMission(int ordinary);

    /// <summary>The seat strip drawn over a board once a second seat has joined, or null;
    /// <paramref name="onPaper"/> puts it on a light ground for a paper page.</summary>
    BoardPanel? SeatPanel(bool onPaper);

    /// <summary>Composes a row kind a module has no special drawing for, on the shell's own
    /// plate-page rule.</summary>
    void ComposeGenericRow(OriginalRow row, bool focused, bool pressed, int index, BoardLayers layers);

    /// <summary>A paper plaque carrying a label, at the shell's own sectionless column and the
    /// <paramref name="row"/>-th line of it. What a module's page falls back to where the layout
    /// does not carry its section, so the page is still walkable.</summary>
    OriginalRow PlaqueRow(string key, string label, int row, bool enabled, int column);

    /// <summary>Draws a page that has no section of its own: the heading over the plaque column and
    /// then every row on the shell's plain-page rule, the same pair the Options hub takes.</summary>
    void ComposePlainPage(string heading, IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers);

    /// <summary>The outline that marks a focused row on a page composed over a painted plate, the
    /// same mark the shell's own slider and dropdown rows take.</summary>
    BoardFill FocusMark(OriginalRow row);
}

/// <summary>The other side of the same seam: what the shell calls on a module once
/// <see cref="OriginalShell.Screen"/> is one the module owns. The shell holds its modules as these
/// alone and asks each which screens it answers for, so every dispatch site names one module through
/// one lookup and a further family is one more entry rather than another range check.</summary>
public interface IOriginalScreenModule
{
    /// <summary>Whether a screen is one of this module's.</summary>
    bool Owns(OriginalScreen screen);

    /// <summary>The showing screen's rows.</summary>
    void BuildRows(List<OriginalRow> rows);

    /// <summary>The showing screen's scrolling lists as the pointer sees them, the topmost first.</summary>
    void Lists(List<OriginalList> lists);

    /// <summary>A sideways step on the focused row where it changes a value there; false where it
    /// does not, so the step moves the focus instead.</summary>
    bool StepSideways(IReadOnlyList<OriginalRow> rows, int focus, int direction);

    /// <summary>Closes an open list of this module's and puts the focus back on its box; false when
    /// none is open.</summary>
    bool CloseDropdown();

    /// <summary>The showing screen's answer to an activated row.</summary>
    MenuExit? Activate(OriginalRow row);

    /// <summary>Back on the showing screen, true when the module answered it. False leaves the
    /// screen's own way back to the shell.</summary>
    bool Back();

    /// <summary>The showing screen as drawn, into <paramref name="layers"/>. <paramref name="rows"/>
    /// and <paramref name="focus"/> are the screen's own even while a box stands over it, the box
    /// being the shell's to draw last and nothing under it focused.</summary>
    void Compose(IReadOnlyList<OriginalRow> rows, int focus, BoardLayers layers);
}

/// <summary>How a press went down. <paramref name="Pointer"/> is the pointer's rather than a key's or a pad's,
/// <paramref name="Double"/> a double-click's second and <paramref name="Shift"/> one with the Shift key held.</summary>
public readonly record struct OriginalPress(bool Pointer, bool Double, bool Shift);
