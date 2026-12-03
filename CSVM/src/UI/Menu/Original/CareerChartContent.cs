using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Session.Career;
using static CSVM.UI.Menu.Original.CareerWords;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// What the logbook's chart hub writes on its paper, pure over the career's state: the telegram, the
/// coming events and the figures. Every line is the career's own state in
/// the words the bridge and the contract board already use. The chart page,
/// <see cref="CareerChartPage"/>, lays them out; the map's tags and status lines are
/// <see cref="CareerMapContent"/>'s.
/// </summary>
internal static class CareerChartContent
{
    /// <summary>The telegram: the contract taken in the bridge's two lines, else that none is, then
    /// the camera plane while it waits for a contract. A running Legends act stands first, its next mission named by
    /// <paramref name="mission"/>. A finished career says so instead.</summary>
    public static List<string> Orders(CareerState state, Func<int, string>? mission = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.Finished)
        {
            return new List<string> { state.CaptainKilled ? "The captain was killed." : "The collectors took the zeppelin.", "The career is over; its pages stay to be read." };
        }

        var act = CareerBridgeContent.Act(state) is { NextMission: { } seq } running
            ? new List<string> { CareerBridgeContent.ActLine(running), mission?.Invoke(seq) ?? string.Format(CultureInfo.InvariantCulture, "Mission {0}", seq + 1) }
            : null;
        var lines = state.Jobs.ActiveContract is { } active
            ? new List<string> { "Contract: " + CareerBridgeContent.OfferHead(active), CareerBridgeContent.OfferTerms(active) }
            : act ?? new List<string> { "No contract taken" };
        if (act != null && lines != act)
        {
            lines.InsertRange(0, act);
        }

        if (state.Jobs.PendingEventSortie == EventSortieKind.CameraPlane)
        {
            lines.Add("The studio's camera plane flies with the next contract");
        }

        return lines;
    }

    /// <summary>The coming events, each on its day. First what waits before any day passes, and the hunted region while
    /// the law hunts one. Then the payday, the shop's front job, the hurt captain and the shipyard's work: the events
    /// <see cref="CareerState.NextEvent"/> chooses from.</summary>
    public static List<string> Coming(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.Finished)
        {
            return new List<string> { "No payday comes any more" };
        }

        var lines = new List<string>();
        if (state.Jobs.PendingDefence != null)
        {
            lines.Add("Raiders are closing in!");
        }

        if (state.Jobs.PendingEvent != null)
        {
            lines.Add("An event waits on the bridge.");
        }

        // The stopwatch shows heat but not where the law hunts; the Reputation page's words for it.
        if (state.Notoriety.HuntedRegion is { } region)
        {
            lines.Add("Hunted region: " + CareerWords.Words(region));
        }

        if (CareerBridgeContent.Warned(state) is { } next)
        {
            lines.Add(CareerBridgeContent.WarnedLine(next));
        }

        lines.Add(string.Format(CultureInfo.InvariantCulture, "Next payday: day {0}", state.NextPayday));
        if (state.Workshop.NextDone() is { } done)
        {
            lines.Add(string.Format(CultureInfo.InvariantCulture, "{0} out of shop: day {1}", done.Plane, state.Day + done.Days));
        }

        if (state.Hands.CaptainDaysToFit > 0)
        {
            lines.Add(string.Format(CultureInfo.InvariantCulture, "Captain hurt: fit to fly in {0} day(s)", state.Hands.CaptainDaysToFit));
        }

        if (state.Zeppelin.Work is { } work)
        {
            lines.Add(string.Format(CultureInfo.InvariantCulture, "Shipyard done: day {0}", state.Day + Math.Max(1, work.DaysLeft)));
        }

        return lines;
    }

    /// <summary>The figures note: the debt, then each plane's state as the bridge names it.</summary>
    public static List<string> Figures(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Planes.Select(CareerBridgeContent.PlaneStatus).Prepend("Debt " + Money(state.Ledger.Debt)).ToList();
    }
}
