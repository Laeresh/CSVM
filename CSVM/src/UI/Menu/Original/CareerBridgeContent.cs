using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Session.Career;
using static CSVM.UI.Menu.Original.CareerWords;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// What the career's bridge shows, pure over the career's state. That is the gang's lines and planes,
/// the skip row, the pending event sortie's row, whether a day can pass and the pending event's box.
/// The bridge page, <see cref="CareerBridgePage"/>, lays them out and acts on them.
/// </summary>
internal static class CareerBridgeContent
{
    /// <summary>The skip row: the next event and its days, or the career's end.</summary>
    public static string SkipLabel(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Finished ? CareerFeature.Over.ToUpperInvariant() : SkipLabel(state.NextEvent());
    }

    /// <summary>The pending event sortie's row, live while nothing else waits. Null with none, and for the
    /// camera plane, which rides a contract.</summary>
    public static (string Label, bool Live)? EventSortie(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.Jobs.PendingEventSortie is not { } sortie || sortie == EventSortieKind.CameraPlane)
        {
            return null;
        }

        bool free = state is { Jobs.PendingDefence: null, Jobs.PendingEvent: null, Finished: false } && (state.Jobs.ActiveContract == null || state.Jobs.ActiveContract.Event == sortie);
        return ("FLY THE EVENT: " + Words(sortie).ToUpperInvariant(), free);
    }

    /// <summary>Whether WAIT A DAY is live: no base defence or event pending, the career not over.</summary>
    public static bool CanWait(CareerState state) => state is { Jobs.PendingDefence: null, Jobs.PendingEvent: null, Finished: false };

    /// <summary>The left page's lines: the debt, the payday, the contract, a hurt captain, the camera plane,
    /// then a blank line and each plane's state.</summary>
    public static List<string> Lines(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var lines = new List<string>
        {
            "Debt " + Money(state.Ledger.Debt),
            state.Finished ? "No payday comes any more" : string.Format(CultureInfo.InvariantCulture, "Next payday: day {0}", state.NextPayday),
            state.Jobs.ActiveContract is { } active ? "Contract: " + OfferHead(active) : "No contract taken",
        };
        if (state.Jobs.ActiveContract is { } terms)
        {
            lines.Add(OfferTerms(terms));
        }

        if (state.Hands.CaptainDaysToFit > 0)
        {
            lines.Add(string.Format(CultureInfo.InvariantCulture, "Captain hurt: fit to fly in {0} day(s)", state.Hands.CaptainDaysToFit));
        }

        // The camera plane has no row of its own, so it is named until a contract takes it.
        if (state.Jobs.PendingEventSortie == EventSortieKind.CameraPlane)
        {
            lines.Add("The studio's camera plane flies with the next contract");
        }

        lines.Add(string.Empty);
        lines.AddRange(state.Planes.Select(PlaneStatus));
        return lines;
    }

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

    /// <summary>An offer's head line: the job, its threat as stars and the fee.</summary>
    public static string OfferHead(Contract c, int threat, int fee) => string.Format(
        CultureInfo.InvariantCulture, "{0} {1}  {2}", CareerBriefing.Title(c.Job).ToUpperInvariant(), new string('*', threat), Money(fee));

    // An offer in two lines, the job and fee then its terms, so neither crosses the book's gutter.
    private static string OfferHead(Contract c) => OfferHead(c, c.Threat, c.Fee);

    private static string OfferTerms(Contract c) =>
        string.Format(CultureInfo.InvariantCulture, "{0}, until day {1}", c.Employer, c.ExpiresOn);

    // The bridge's skip row, naming the event it skips to and the days: "SKIP TO PAYDAY (3 DAYS)".
    // Raiders closing in turn it into the base defence's flight check, a waiting event into its box.
    private static string SkipLabel(CareerEvent next)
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
            _ => "PAYDAY",
        };
        return string.Format(CultureInfo.InvariantCulture, "SKIP TO {0} ({1} DAY{2})", what, next.Days, next.Days == 1 ? string.Empty : "S");
    }

    // A plane's bridge line: ready or damaged when it can fly, else why it cannot.
    private static string PlaneStatus(PlaneInstance p) => p.Build.Name + (
        p.CanFly ? (p.NeedsRepair ? ", damaged" : ", ready")
        : p.InShop ? ", in the shop"
        : ", grounded");
}
