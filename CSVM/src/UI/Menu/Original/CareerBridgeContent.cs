using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Session.Career;
using static CSVM.UI.Menu.Original.CareerWords;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// What the career's bridge shows, pure over the career's state. That is the skip row, the pending event sortie's
/// row, whether a day can pass and the pending event's box. It also words the contract's and each plane's line.
/// The bridge page, <see cref="CareerBridgePage"/>, lays them out and acts on them.
/// </summary>
internal static class CareerBridgeContent
{
    /// <summary>The skip row: the next event and its days, the career's end, or CONTINUE TRAVEL once a held trip's raiders are fought.</summary>
    public static string SkipLabel(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Finished ? CareerFeature.Over.ToUpperInvariant()
            : state is { Voyage.Held: not null, Jobs.PendingDefence: null } ? "CONTINUE TRAVEL"
            : SkipLabel(state.NextEvent(), state.Legends.Next?.Act.Region);
    }

    /// <summary>The running Legends act (phase 6 C22), null with none or the calendar off.</summary>
    public static ActState? Act(CareerState state) => state.Tunes.LegendsOn ? state.Legends.Running : null;

    /// <summary>The next Legends act once its warning is due and none runs, null otherwise or with the calendar off.</summary>
    public static ActState? Warned(CareerState state) => state.Tunes.LegendsOn && state.Legends.Running == null ? state.Legends.Warned : null;

    /// <summary>The running act's line: its region and how far along it is, "Legends: Hawaii act, mission 2 of 5".</summary>
    public static string ActLine(ActState act)
    {
        ArgumentNullException.ThrowIfNull(act);
        return string.Format(CultureInfo.InvariantCulture, "Legends: {0} act, mission {1} of {2}", Words(act.Act.Region), act.Next + 1, act.Act.Missions.Count);
    }

    /// <summary>The warned act's line: its region and day, "Legends: Hawaii act, day 21".</summary>
    public static string WarnedLine(ActState act)
    {
        ArgumentNullException.ThrowIfNull(act);
        return string.Format(CultureInfo.InvariantCulture, "Legends: {0} act, day {1}", Words(act.Act.Region), act.Day);
    }

    /// <summary>FLY THE ACT's row, live while nothing else waits and the career runs; null with no act running.</summary>
    public static (string Label, bool Live)? FlyAct(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return Act(state) == null ? null : ("FLY THE ACT", CanWait(state));
    }

    /// <summary>The pending event sortie's row, live while nothing else waits. Null with none, for the
    /// camera plane, which rides a contract, and while a Legends act runs, which refuses it.</summary>
    public static (string Label, bool Live)? EventSortie(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.Jobs.PendingEventSortie is not { } sortie || sortie == EventSortieKind.CameraPlane || Act(state) != null)
        {
            return null;
        }

        bool free = CanWait(state) && (state.Jobs.ActiveContract == null || state.Jobs.ActiveContract.Event == sortie);
        return ("FLY THE EVENT: " + Words(sortie).ToUpperInvariant(), free);
    }

    /// <summary>Whether WAIT A DAY is live: no base defence or event pending, no trip held, the career not over.</summary>
    public static bool CanWait(CareerState state) => state is { Jobs.PendingDefence: null, Jobs.PendingEvent: null, Voyage.Held: null, Finished: false };

    /// <summary>The pending event's box: its text and its choices numbered, and how many choices it offers.
    /// Null with no event pending or on a finished career.</summary>
    public static (string Message, int Choices)? EventBox(CareerState state, int slots)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state is not { Finished: false, Jobs.PendingEvent: { } pending, Jobs.PendingEventDef: { } ev })
        {
            return null;
        }

        var choices = ev.Choices.Take(slots).ToList();

        // The debt warning's payment names its sum, which the table's text cannot know.
        var lines = choices.Select((c, i) => string.Format(CultureInfo.InvariantCulture, "{0}. {1}{2}", i + 1, CareerEvents.Fill(c.Text, state, pending),
            c.PayArrears && state.Jobs.ArrearsDue > 0 ? " (" + Money(state.Jobs.ArrearsDue) + ")" : string.Empty));
        return (CareerEvents.Fill(ev.Text, state, pending) + "\n\n" + string.Join("\n", lines), choices.Count);
    }

    /// <summary>An offer's first line, the job and fee. With <see cref="OfferTerms"/> it makes two lines,
    /// so neither crosses the book's gutter.</summary>
    internal static string OfferHead(Contract c) => CareerContractsContent.OfferHead(c, c.Threat, c.Fee).Words;

    /// <summary>An offer's second line, its employer and expiry.</summary>
    internal static string OfferTerms(Contract c) =>
        string.Format(CultureInfo.InvariantCulture, "{0}, until day {1}", c.Employer, c.ExpiresOn);

    /// <summary>A plane's bridge line: ready or damaged when it can fly, else why it cannot.</summary>
    internal static string PlaneStatus(PlaneInstance p) => p.Build.Name + (
        p.CanFly ? (p.NeedsRepair ? ", damaged" : ", ready")
        : p.InShop ? ", in the shop"
        : ", grounded");

    // The bridge's skip row, naming the event it skips to and the days: "SKIP TO PAYDAY (3 DAYS)". The next Legends act's
    // warning and day name its region. Raiders closing in turn it into the base defence's flight check, an event into its box.
    private static string SkipLabel(CareerEvent next, CareerRegion? act)
    {
        if (next.Kind == CareerEventKind.BaseDefence)
        {
            return "FIGHT THE RAIDERS";
        }

        if (next.Kind == CareerEventKind.Event)
        {
            return "ANSWER THE EVENT";
        }

        string what = next.Kind switch
        {
            CareerEventKind.ShopDone => next.Plane.ToUpperInvariant() + " OUT OF SHOP",
            CareerEventKind.CaptainFit => "CAPTAIN FIT",
            CareerEventKind.UpgradeDone => "SHIPYARD DONE",
            CareerEventKind.BaseDefence => "RAIDERS",
            CareerEventKind.LegendsWarning => "LEGENDS WARNING",
            CareerEventKind.LegendsAct when act is { } region => Words(region).ToUpperInvariant() + " ACT",
            _ => "PAYDAY",
        };
        return string.Format(CultureInfo.InvariantCulture, "SKIP TO {0} ({1} DAY{2})", what, next.Days, next.Days == 1 ? string.Empty : "S");
    }
}
