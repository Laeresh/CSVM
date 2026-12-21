using System.Collections.Generic;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Net;
using CSVM.Spec;

namespace CSVM.UI.Menu;

/// <summary>One seat's confirmed selection inside a launch: the plane node to build, the pad
/// devices that seat claimed in the join flow, its loadout edits (null for the stock fit) and its
/// hangar build (null for a stock pick). A store-picked custom plane is resolved to its def before
/// the exit is built, so the consumer never reads a store.</summary>
public sealed record MenuSeatChoice(
    string PlaneNode,
    IReadOnlyList<int> Pads,
    LoadoutChoice? Fit = null,
    CustomPlaneDef? Custom = null);

/// <summary>
/// The one typed way any presentation leaves the menu, handed to <see cref="IMenuHost.Exit"/> and
/// consumed by <c>Launcher</c>. A presentation names what it wants (<see cref="LaunchExit"/>,
/// <see cref="CampaignMissionExit"/>, <see cref="CareerSortieExit"/>, <see cref="QuitExit"/>,
/// <see cref="OptionsApplyExit"/>) and never constructs a session, hides itself or reads the launch
/// machinery. The hierarchy is closed: only these five exist.
/// </summary>
public abstract record MenuExit
{
    private protected MenuExit()
    {
    }
}

/// <summary>The player backed out of the top level: the host quits the process.</summary>
public sealed record QuitExit : MenuExit;

/// <summary>The VIDEO page's Prepare Textures row: the host fills the texture cache, then shows the top level.</summary>
public sealed record PrepareTexturesExit : MenuExit;

/// <summary>The player applied an Options screen: the consumer persists every choice it carries,
/// then shows the active presentation again at its top level. Which presentation that is stays the
/// command line's, never an option. It carries a <see cref="Utils.GraphicsMode"/> word, a
/// <see cref="Flight.Hangar.Difficulty.Word"/>, <see cref="Utils.OptionsDef"/>'s other fields and
/// one word per registered setting, then the three VR settings, null where never set. A screen showing none of them hands back what it
/// read, since the consumer writes every field it is given. ⚠ Every setting rides the exit, not the
/// screen's own save, and none is defaulted. ⚠ A field no
/// screen offers is dropped rather than left riding as a null, since a null the consumer saves wipes
/// the file's value.</summary>
public sealed record OptionsApplyExit(
    string Graphics,
    string Difficulty,
    string? MonitorIndex,
    string? Resolution,
    string? DisplayMode,
    string? VSync,
    int? AudioMaster,
    int? AudioMusic,
    int? AudioEffects,
    int? AudioVoice,
    bool? NearestAfterKill,
    bool? Rumble,
    string? DefaultView,
    bool? AutoHeadTurn,
    Utils.WordValues Words,
    bool? VrMode,
    string? VrRenderScale,
    string? VrVignette,
    string? AimAssist = null,
    bool? LeadMarker = null,
    string? ModFolder = null,
    bool? ThrottlePlate = null,
    bool? KeepCameraZoom = null,
    string? HudMode = null,
    string? SoundMode = null,
    bool? HitConfirm = null,
    string? HudLayout = null,
    string? Subtitles = null,
    string? ZeppelinGuns = null) : MenuExit;

/// <summary>Dogfight's match rules as a screen set them. The kill target ends a match early and the
/// match clock runs in MINUTES, a 0 on either disabling that limit. The lives are the deaths a pilot
/// has before it stays down, 0 for no limit. Without auto-respawn a downed pilot waits for its own
/// press. <paramref name="MissionType"/> is the lobby type, and <paramref name="FlagHomeToCapture"/>
/// Capture the Flag's own-flag-home rule. A Stunt Race reads its window off the match clock. The
/// consumer applies them under the command line, so an explicit flag still wins.
/// </summary>
public sealed record VersusRules(int KillTarget, int TimeLimitMinutes, int Lives = 0, bool AutoRespawn = true,
    DogfightMissionType MissionType = DogfightMissionType.Deathmatch, bool FlagHomeToCapture = false);

/// <summary>The open wire a network launch carries: the transport the door opened and whether
/// this machine owns the match. The consumer takes it over whole, stepping and closing it from
/// then on, and builds the seat roster around it; the door keeps neither.</summary>
public sealed record MenuNetLaunch(INetTransport Transport, bool IsHost);

/// <summary>A non-campaign launch: the chapter, one <see cref="MenuSeatChoice"/> per joined seat
/// in seat order, and the picked <see cref="MenuMode"/>. Instant Action alone adds the wizard's
/// built <see cref="InstantActionDef"/> and the wingmen's edited fit (null for the stock fit).
/// Dogfight alone adds the match rules; a null <paramref name="Match"/> leaves the command
/// line's own kill target and time limit. A network match carries the open wire, null on every
/// local launch. A local Dogfight carries the join board's bot rows in <paramref name="Bots"/>,
/// seated after the panes; a network host's come from its lobby instead. A Stunt Flying launch of
/// an authored course, or a lobby's Stunt Race on its host's, names it in <paramref name="Course"/>,
/// flown as <c>--course=</c> flies it.</summary>
public sealed record LaunchExit(
    string Chapter,
    IReadOnlyList<MenuSeatChoice> Seats,
    MenuMode Mode,
    InstantActionDef? InstantAction = null,
    VersusRules? Match = null,
    LoadoutChoice? WingmanLoadout = null,
    MenuNetLaunch? Net = null,
    IReadOnlyList<VsBotEntry>? Bots = null,
    string? Course = null) : MenuExit;

/// <summary>A campaign mission launch: the seated profile's name, the <c>cm_sequence</c> story
/// position, and one <see cref="MenuSeatChoice"/> per joined human in seat order. Seat 0 is the
/// seated profile's pilot; later seats are guests whose records never touch the profile store.
/// A co-op mission carries its wire on <paramref name="Net"/>. A co-op guest's exit names no
/// profile, since the campaign it flies is the host's. When a human holds the saved wingman plane,
/// <paramref name="Wingman"/> is the aeroplane the wingman flies instead, else null.</summary>
public sealed record CampaignMissionExit(
    string Profile,
    int MissionSeq,
    IReadOnlyList<MenuSeatChoice> Seats,
    MenuNetLaunch? Net = null,
    CSVM.Net.CoopWingmanMessage? Wingman = null) : MenuExit;

/// <summary>A career sortie launch: the accepted contract, the wingmen the flight check fills, and
/// one <see cref="MenuSeatChoice"/> per joined human in seat order, seat 0 the captain's. The
/// session generates the sortie from the contract. The flight check's whole order rides
/// <paramref name="Order"/>: per seat the gang plane and its loads, null for a launch without one.
/// A co-op host's launch carries the door's wire in <paramref name="Net"/>, and the planes of the guests left without a wingman seat in <paramref name="Spares"/>.
/// The wingman seat each joined guest takes rides <paramref name="GuestSeats"/> in join order (<c>CareerSorties.SeatGuests</c>), null for the seats in order.
/// The loading and pause screens show <paramref name="Orders"/>, the briefing's composed board, an object since shared
/// menu types reference no presentation.</summary>
public sealed record CareerSortieExit(
    CSVM.Session.Career.Contract Contract,
    int Wingmen,
    IReadOnlyList<MenuSeatChoice> Seats,
    CSVM.Session.Career.SortieOrder? Order = null,
    MenuNetLaunch? Net = null,
    IReadOnlyList<int>? GuestSeats = null,
    object? Orders = null,
    IReadOnlyList<CareerSeatSpec>? Spares = null) : MenuExit;

/// <summary>A Legends act's story mission launch: its <c>cm_sequence</c> position and the career seats
/// (<c>CareerSorties.LegendsOf</c>). Then one <see cref="MenuSeatChoice"/> per joined human, seat 0 the captain's. A co-op
/// host's launch carries the door's wire in <paramref name="Net"/> and each joined guest's spare or loaner in join order in
/// <paramref name="Spares"/> (<c>CareerSorties.GuestSeatsOf</c>). The act's mission page's order, with its loads,
/// rides <paramref name="Order"/>, null for a launch without one.</summary>
public sealed record LegendsMissionExit(int MissionSeq, CareerSortieSpec Sortie, IReadOnlyList<MenuSeatChoice> Seats,
    MenuNetLaunch? Net = null, IReadOnlyList<CareerSeatSpec>? Spares = null, CSVM.Session.Career.SortieOrder? Order = null) : MenuExit;

/// <summary>A co-op guest's launch of its host's career sortie: the host's <paramref name="Word"/>, the network
/// <paramref name="Seat"/> the host gave this machine, and the door's wire. Nothing on this machine keeps a career. The
/// loading and pause screens show <paramref name="Orders"/>, the host's briefing as this machine followed it, as
/// <see cref="CareerSortieExit"/>'s do. It is an object since shared menu types reference no presentation.</summary>
public sealed record CareerGuestExit(CSVM.Session.Career.CareerCoopWord Word, int Seat, MenuNetLaunch Net, object? Orders = null) : MenuExit;

/// <summary>A failed sortie's FLY AGAIN on its debrief (phase 6 B12). The career goes back to its launch's snapshot
/// and the same sortie flies again. Raised only where <see cref="CareerDebriefReturn.FlyAgain"/> offered it.</summary>
public sealed record CareerFlyAgainExit : MenuExit;
