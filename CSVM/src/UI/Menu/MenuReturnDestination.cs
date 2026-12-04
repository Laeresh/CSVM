using System.Collections.Generic;
using CSVM.Session.InstantAction;
using CSVM.Spec;

namespace CSVM.UI.Menu;

/// <summary>
/// Where the menu should stand when it comes back, said semantically so the host never names a
/// screen. Each presentation maps a destination into its own graph on
/// <see cref="IMenuPresentation.Activate"/>, so two presentations may land the same destination on
/// entirely different screens. A destination a graph lacks maps to the nearest one it has.
/// The hierarchy is closed: only these ten destinations exist.
/// </summary>
public abstract record MenuReturnDestination
{
    /// <summary>The presentation's own top level: a cold start, a quit to menu, and always the
    /// landing point after a presentation switch.</summary>
    public static readonly MenuReturnDestination TopLevel = new TopLevelReturn();

    /// <summary>The Instant Action screen the sortie was set up on, its settings still standing.</summary>
    public static readonly MenuReturnDestination InstantAction = new InstantActionReturn();

    /// <summary>The Free Flight screen the flight was set up on, its chapter and planes still standing.</summary>
    public static readonly MenuReturnDestination FreeFlight = new FreeFlightReturn();

    /// <summary>The local Dogfight screen the match was set up on, its seats, rules and map still standing.</summary>
    public static readonly MenuReturnDestination LocalDogfight = new LocalDogfightReturn();

    private protected MenuReturnDestination()
    {
    }

    /// <summary>Where a flight launched by <paramref name="exit"/> comes back to when it is left
    /// early: the screen it was launched from. A campaign mission abandoned this way was not flown,
    /// so the cabin is the landing and never the debrief, which a finished mission raises instead.
    /// Read off the exit rather than off the session's spec, because a spec inherits the command
    /// line's own <c>--campaign=</c> and would call a Free Flight launched afterwards a campaign
    /// mission.</summary>
    public static MenuReturnDestination ForLaunch(MenuExit exit) => exit switch
    {
        CampaignMissionExit { Profile.Length: 0, Net: not null } or CareerGuestExit => new CoopGuestReturn(null),
        CampaignMissionExit mission => new CabinReturn(mission.Profile),
        LaunchExit { InstantAction: not null } or LaunchExit { Course: not null, Net: null } => InstantAction,
        LaunchExit { Mode: MenuMode.Free, Net: null } => FreeFlight,
        LaunchExit { Mode: MenuMode.Versus, Net: null } => LocalDogfight,
        _ => TopLevel,
    };

    /// <summary>Where a flown campaign mission's end lands <paramref name="profile"/>: a co-op guest,
    /// which has no profile, on its host's debrief, and anyone else on the book. A result that
    /// raised the skip offer travels with it, since only it holds the lost world's capture.</summary>
    public static MenuReturnDestination ForDebrief(string profile, CSVM.Session.Campaign.CampaignMissionResult result) =>
        profile.Length == 0
            ? new CoopGuestReturn(result.Attempt)
            : new DebriefReturn(profile, result.Attempt.Seq, result.Outcome == CSVM.Session.Objectives.MissionOutcome.Won,
                result.Recorded.SkipOffered ? result : null);
}

/// <summary>The presentation's own top level. Use <see cref="MenuReturnDestination.TopLevel"/>.</summary>
public sealed record TopLevelReturn : MenuReturnDestination;

/// <summary>Back to the Instant Action screen, standing on the setup the sortie flew: the preset,
/// the environment, the mission, the waves, the wingmen and the pilot's plane. The settings live in
/// the feature rather than in the destination, so nothing about the screen crosses the seam. Use
/// <see cref="MenuReturnDestination.InstantAction"/>.</summary>
public sealed record InstantActionReturn : MenuReturnDestination;

/// <summary>Back to the Free Flight screen, standing on the chapter that flew and each seat's plane,
/// which are the features' as with <see cref="InstantActionReturn"/>. Use
/// <see cref="MenuReturnDestination.FreeFlight"/>.</summary>
public sealed record FreeFlightReturn : MenuReturnDestination;

/// <summary>Back to the local Dogfight screen, player setup's own match with no network behind it.
/// It stands on the setup feature's seats, rules and map. A Multiplayer Lobby match
/// lands through <see cref="LobbyReturn"/> instead. Use <see cref="MenuReturnDestination.LocalDogfight"/>.</summary>
public sealed record LocalDogfightReturn : MenuReturnDestination;

/// <summary>Back to the Instant Action wrap-up, carrying one ended mission's final numbers. They
/// are the outcome, the four counters and the stunt splits as they stood at the ending. They travel
/// with the destination because the session that counted them is freed before the page draws. A
/// presentation with no wrap-up page of its own lands on the Instant Action screen instead, which
/// is where this page's CONTINUE goes.</summary>
public sealed record InstantActionWrapupReturn(IaWrapupSnapshot Snapshot) : MenuReturnDestination;

/// <summary>Back to the campaign hub for the named profile, after leaving a campaign screen or
/// abandoning a mission.</summary>
public sealed record CabinReturn(string Profile) : MenuReturnDestination;

/// <summary>Back to the campaign's results for one flown mission: the named profile, opened on
/// the story position just flown, and whether that mission was won. The result travels with the
/// destination because nothing on the far side can recover it. A lost replay of a completed
/// mission leaves the profile as it found it. The closing film is gated on the result
/// (<c>Session/Campaign/ClosingCinema.cs</c>). <c>SkipOffer</c> carries a lost result that raised
/// the offer, with its world capture, for the debrief to ask first; null otherwise.</summary>
public sealed record DebriefReturn(
    string Profile, int MissionSeq, bool MissionWon,
    CSVM.Session.Campaign.CampaignMissionResult? SkipOffer = null) : MenuReturnDestination;

/// <summary>Back to a career's debrief after a flown sortie: the contract it flew, how it ended and
/// what the career made of the result. The result is already applied and saved when this is built;
/// the debrief only shows it, and its continue lands on the career's bridge. The flag <paramref name="FlyAgain"/>
/// offers the restart of a failed sortie (<see cref="CareerFlyAgainExit"/>), only while a launch snapshot stands. A Legends
/// mission flies no contract; its pay, fame, standing and story plane ride <paramref name="Legends"/> (C22).</summary>
public sealed record CareerDebriefReturn(
    CSVM.Session.Career.Contract? Contract, CSVM.Session.Career.SortieEnding Ending,
    CSVM.Session.Career.SortieOutcome Outcome, bool FlyAgain = false, CSVM.Session.Career.LegendsResult? Legends = null) : MenuReturnDestination;

/// <summary>A co-op guest back from its host's mission, onto the host's boards again. It carries
/// the guest's own attempt for the host's debrief, or null when it flew nothing. A guest
/// whose link to the host has ended lands on the games list instead, which says why.</summary>
public sealed record CoopGuestReturn(CSVM.Session.Campaign.MissionAttempt? Attempt) : MenuReturnDestination;

/// <summary>Back into the Multiplayer Lobby a Dogfight was launched from, on its Game Scores page. It
/// carries the match's final lines, best first, because the session that counted them is freed
/// before the page draws. A stunt race carries its table in <paramref name="Race"/>. A start or a
/// game the host <paramref name="Cancelled"/> lands on the lobby itself, its last scores kept. A
/// lobby whose link has ended lands on the games list instead.</summary>
public sealed record LobbyReturn(
    IReadOnlyList<DogfightScore> Scores, IReadOnlyList<RaceTableRow>? Race = null, bool Cancelled = false) : MenuReturnDestination;
