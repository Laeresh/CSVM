using System;
using System.Collections.Generic;
using Godot;

namespace CSVM.Flight.Modes;

/// <summary>One seat's links to the session's modes. They are the stunt run and its camera, the race
/// and the Dogfight it sits in, their boards, and the session's rerun and restart. The session sets
/// them at the build and the aircraft reads them. None of them is the aircraft's own state, so an
/// aircraft with no mode leaves every one null.</summary>
public sealed class SeatModes
{
    /// <summary>The stunt run, when flying --stunt: danger-zone gate detection, tested against the
    /// plane each physics frame. Set, the respawn control splits: a tap keeps completed zones and
    /// the running clock, a hold reruns it. Null in free flight.</summary>
    public StuntMission? Stunt { get; set; }

    /// <summary>The count a rerun opens a fresh run with, or null for none.
    /// ⚠ Never set under <c>--det</c>: a scripted run must stay byte-identical.</summary>
    public IReadOnlyList<StartCountPhase>? RerunCount { get; set; }

    /// <summary>This pane's Danger Zone camera: one latched photograph per marker per run, stepped
    /// from the sim step beside the run itself. Null in free flight and on every rig with no pane
    /// of its own to photograph.</summary>
    public StuntCapture? StuntShots { get; set; }

    /// <summary>The eye both Danger Zone writers photograph this pilot through, posed ahead of the
    /// aircraft rather than at the pilot's view. Null on every rig with no pane of its own.</summary>
    public DangerZonePhotograph? Photograph { get; set; }

    /// <summary>The end-of-run results overlay, added to the HUD canvas last. Null in free flight
    /// and in Instant Action, whose pilot flies on past the finish. A bare <see cref="Control"/>
    /// because the board is UI's own type, which the flight layer holds but never names.</summary>
    public Control? Scoreboard { get; set; }

    /// <summary>The per-pane match status line, <c>--vs</c> only: the match timer/K-D/leader line.
    /// Fed nothing per frame, it pulls <see cref="VersusMatch"/>'s own live state.</summary>
    public VersusStatusLine? VersusStatusLine { get; set; }

    /// <summary>The time-attack race this plane is one seat of, or null flying solo. Set, a rerun
    /// is taken only while <see cref="StuntRace.MayStartRun"/>, and any respawn only while
    /// <see cref="StuntRace.MayRespawn"/>. Once the race has ended, R goes to
    /// <see cref="RerunRace"/>.</summary>
    public StuntRace? Race { get; set; }

    /// <summary>Reruns the race as a new window in place. The session does the work, since it owns
    /// every player's plane; an Instant Action race is restarted instead.</summary>
    public Action? RerunRace { get; set; }

    /// <summary>The session's race flag, stamped on every aircraft a race session builds. Its body
    /// then never sits on the aircraft layer, so no sweep, ray or round finds it. A human pilot
    /// carrying it is also off every target cycle. Set before the node enters the tree.</summary>
    public bool Racing { get; set; }

    /// <summary>The dogfight this plane is one seat of, or null outside <c>--vs</c>. Once
    /// <see cref="VersusMatch.Completed"/>, any player's R goes to <see cref="RestartMatch"/>
    /// instead of "respawn me". The board waits out the end's hold, in which R does nothing.</summary>
    public VersusMatch? Match { get; set; }

    /// <summary>Restarts the whole match: scores and clock reset, every plane respawns. The session
    /// does the work, since it owns every player's plane.</summary>
    public Action? RestartMatch { get; set; }

    /// <summary><c>--debug-scores</c>: this seat reads Display Scores as held for the whole run, the
    /// scripted twin of holding Tab.</summary>
    public bool DebugHoldScores { get; set; }

    /// <summary><c>--debug-scoreboard</c>: force-complete the stunt run on the first physics frame,
    /// so the results scoreboard renders deterministically. No effect without a stunt run.</summary>
    public bool DebugCompleteStunt { get; set; }

    /// <summary>Whether this seat is in a mode that keeps scores and the scores table may stand:
    /// a race or a Dogfight that has not ended.</summary>
    public bool KeepsLiveScores => (Race != null || Match != null)
        && Race is not { Ended: true } && Match is not { Completed: true };

    /// <summary>The solo scoreboard's end: it shows over the finish pose and takes R as a rerun.
    /// ⚠ Instant Action builds no scoreboard, so its pilot flies on through the ending's hold.</summary>
    public bool SoloBoardHolds => Stunt is { AllComplete: true } && Race == null && Scoreboard != null;

    /// <summary>A race's final run, which offers no respawn of any kind.</summary>
    public bool RaceRefusesRespawn => Race is { MayRespawn: false };
}
