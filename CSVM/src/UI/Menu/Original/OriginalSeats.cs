using System;
using System.Collections.Generic;
using CSVM.Display;
using CSVM.Net;
using CSVM.Spec;
using CSVM.UI.Boards;
using CSVM.UI.Campaign;
using CSVM.UI.Screens;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The seat rules every Original screen shares: joining (<see cref="JoiningOpen"/>), a later
/// seat's frame, and the seat strip over the campaign and Instant Action. The two local
/// match screens behind the Free Flight and Dogfight doors are <see cref="OriginalLocalLobby"/>.
/// </summary>
public sealed partial class OriginalShell
{
    /// <summary>The Dogfight door's key on the top level.</summary>
    public const string DogfightKey = "DOGFIGHT";

    // The Dogfight door under the Free Flight door, one plaque plus air below it.
    private const float DogfightDoorY = DoorY + 36f;

    // The lobby's Leave Game plaque (langui), the words a guest's leave box asks in.
    private const int LeaveGameId = 10062;

    // The guest whose leave box stands, and that box: while it stands the guest's pad answers it.
    private (PlayerSeat Seat, OriginalDialog Box)? _leaveAsk;

    /// <summary>Whether the screen showing is where a pad signs onto a seat, which is the join
    /// board and nowhere else (<see cref="OriginalJoinBoard"/>). Every other screen reads the
    /// roster the board wrote. Who is flying is settled by players saying so, not by whichever
    /// flight screen happened to open.</summary>
    public bool JoiningOpen => _screen == OriginalScreen.JoinBoard;

    // The strip's focused line: the seat picking on the per-seat screen, else the seat whose flight
    // check shows, else none. The ammo and plane screens the check opens name no seat of their own,
    // their strip standing for the campaign rather than for a check.
    private int StripFocus =>
        _screen == OriginalScreen.SeatPlane ? PickingSeat
        : _screen == OriginalScreen.CampaignFlightCheck ? Campaign.CheckSeat
        : -1;

    private PlayerSeat? Seat0 => _setup.Seats.Count > 0 ? _setup.Seats[0] : null;

    /// <summary>Applies one frame of one seat's commands. A seat drives its walk's screens while it
    /// is the one picking: the per-seat aircraft screen and the Weapon Loadout opened from it. It
    /// also drives its own check on the campaign, with the ammo and plane screens that check opens.
    /// Seat 0 drives every other screen, its frame reduced to its pointer on a screen standing for
    /// another seat (see <see cref="SeatZeroFrame"/>). A later seat anywhere else can only ask to
    /// leave with Back, and its pad then answers its own leave box.</summary>
    public OriginalStep StepSeat(int index, MenuCommands commands)
    {
        ArgumentNullException.ThrowIfNull(commands);
        var seats = _setup.Seats;
        var seat = index >= 0 && index < seats.Count ? seats[index] : null;
        if (LeaveAskStanding() is { } asking)
        {
            // Only the asked guest answers its leave box: another seat's Accept would unjoin it.
            return ReferenceEquals(seat, asking)
                ? ApplyFrame(commands)
                : new OriginalStep(Array.Empty<string>(), null, false);
        }

        if (index == 0)
        {
            return ApplyFrame(SeatZeroFrame(commands));
        }

        if (seat == null)
        {
            return new OriginalStep(Array.Empty<string>(), null, false);
        }

        bool own = OnSeatWalk ? ReferenceEquals(seat, _pickingSeat) : Campaign.CheckSeat == index;
        if (own)
        {
            return ApplyFrame(commands);
        }

        bool busy = _box.Standing != null || _film.Up || NetInfo.IsOpen || _controls is { Capturing: true };
        if (!commands.Back || busy)
        {
            return new OriginalStep(Array.Empty<string>(), null, false);
        }

        // A guest's Back asks before it unjoins, since a habitual B would otherwise drop the seat.
        // With three or four seats the box names whose it is, as the campaign strip's chip does.
        RaiseDialog(CampaignSeatStrip.SeatName(index, CampaignSeatStrip.Callsign(_net, index)) + ": " + MenuStrings.Text(LeaveGameId, "Leave Game") + "?", DialogIcon.Query,
            new OriginalDialogAnswer(DialogYesKey, CampaignBoards.DialogLeftKey, MenuStrings.Text(102, "Yes"),
                () => _setup.Unjoin(seat)),
            new OriginalDialogAnswer(DialogNoKey, CampaignBoards.DialogRightKey, MenuStrings.Text(103, "No"), null));

        // The box opens on No, so a habitual Accept after the Back keeps the seat.
        _focus[(int)_screen] = 1;
        _leaveAsk = (seat, _box.Standing!);
        return new OriginalStep(Array.Empty<string>(), null, true);
    }

    /// <summary>Takes down a leave box whose guest has gone, on frames that step no seat (a folder
    /// picker up, the hangar's cover, a network exit). True when a box came down.</summary>
    public bool DropStaleLeaveAsk()
    {
        bool up = _box.Standing != null;
        LeaveAskStanding();
        return up && _box.Standing == null;
    }

    // The campaign strip as this shell stands, for the focused seat's check.
    private BoardPanel? CampaignSeatPanel(bool onPaper = false) =>
        CampaignSeatStrip.Panel(_net, Campaign.IsGuest, _setup.Seats.Count, StripFocus, onPaper);

    // The guest whose leave box still stands, or null. A box that closed forgets its guest, and a
    // guest unjoined some other way (a lost pad) takes its box down unanswered.
    private PlayerSeat? LeaveAskStanding()
    {
        if (_leaveAsk is not { } ask)
        {
            return null;
        }

        bool standing = ReferenceEquals(ask.Box, _box.Standing);
        if (standing && ask.Seat.Joined)
        {
            return ask.Seat;
        }

        if (standing)
        {
            AnswerDialog(DialogNoKey);
        }

        _leaveAsk = null;
        return null;
    }
}
