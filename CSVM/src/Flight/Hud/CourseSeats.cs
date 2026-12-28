using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Camera;
using CSVM.Flight.Modes;

namespace CSVM.Flight.Hud;

/// <summary>Hands a course's visuals the runs of the session's seats and panes, which
/// <see cref="CourseVisuals"/> itself knows only as runs and layers.</summary>
public static class CourseSeats
{
    /// <summary><see cref="CourseVisuals.FollowRuns"/> over the runs
    /// <paramref name="seats"/> fly.</summary>
    public static CourseVisuals FollowSeats(this CourseVisuals visuals, IReadOnlyList<PlayerRig> seats, int racers) =>
        visuals.FollowRuns(seats.Select(seat => seat.Controller?.Modes.Stunt), racers);

    /// <summary>One <see cref="CourseVisuals.ShowCues"/> set per pane of <paramref name="panes"/>, on that
    /// pane's own <see cref="PlayerRig.VisualLayer"/>, following the run of the pilot the pane flies. ⚠ Do not
    /// key a cue set on a seat: a bot or a remote seat can sit before the pane. A spectating pane's cues
    /// hide, since it flies no run and the racer it watches may be timed on another machine.</summary>
    public static void ShowPaneCues(this CourseVisuals visuals, IReadOnlyList<PlayerRig> panes)
    {
        foreach (var pane in panes)
        {
            visuals.ShowCues(() => pane.Controller?.Modes.Stunt, pane.VisualLayer, () => pane.Controller is { Spectating: true });
        }
    }
}
