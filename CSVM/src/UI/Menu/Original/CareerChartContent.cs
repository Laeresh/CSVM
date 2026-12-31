using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Session.Career;
using CSVM.Utils;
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
            return new List<string> { state.CaptainKilled ? Lines.Text("career_chart.the_captain_was_killed") : Lines.Text("career_chart.the_collectors_took_the"), Lines.Text("career_chart.the_career_is_over") };
        }

        var act = CareerBridgeContent.Act(state) is { NextMission: { } seq } running
            ? new List<string> { CareerBridgeContent.ActLine(running), mission?.Invoke(seq) ?? Lines.Format("career.mission", seq + 1) }
            : null;
        var lines = state.Jobs.ActiveContract is { } active
            ? new List<string> { Lines.Format("career_chart.contract", CareerBridgeContent.OfferHead(active)), CareerBridgeContent.OfferTerms(active) }
            : act ?? new List<string> { Lines.Text("career.no_contract_taken") };
        if (act != null && lines != act)
        {
            lines.InsertRange(0, act);
        }

        if (state.Jobs.PendingEventSortie == EventSortieKind.CameraPlane)
        {
            lines.Add(Lines.Text("career_chart.the_studios_camera_plane"));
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
            return new List<string> { Lines.Text("career.no_payday_comes_any") };
        }

        var lines = new List<string>();
        if (state.Jobs.PendingDefence != null)
        {
            lines.Add(Lines.Text("career.raiders_are_closing_in"));
        }

        if (state.Jobs.PendingEvent != null)
        {
            lines.Add(Lines.Text("career.an_event_waits_on"));
        }

        // The stopwatch shows heat but not where the law hunts; the Reputation page's words for it.
        if (state.Notoriety.HuntedRegion is { } region)
        {
            lines.Add(Lines.Format("career_chart.hunted_region", CareerWords.Words(region)));
        }

        if (CareerBridgeContent.Warned(state) is { } next)
        {
            lines.Add(CareerBridgeContent.WarnedLine(next));
        }

        lines.Add(Lines.Format("career_chart.next_payday_day", state.NextPayday));
        if (state.Service.TermEnds is { } term)
        {
            lines.Add(state.Service.Unpaid ? Lines.Format("career_chart.unpaid_service_day", state.Service.Flown, state.Tunes.Heat.ServiceSorties, term)
                : Lines.Format("career_chart.service_day", state.Service.Flown, state.Tunes.Heat.ServiceSorties, term));
        }

        if (state.Workshop.NextDone() is { } done)
        {
            lines.Add(Lines.Format("career_chart.out_of_shop_day", done.Plane, state.Day + done.Days));
        }

        if (state.Hands.CaptainDaysToFit > 0)
        {
            lines.Add(Lines.Format("career_chart.captain_hurt_fit_to", CareerWords.Days(state.Hands.CaptainDaysToFit)));
        }

        if (state.Zeppelin.Work is { } work)
        {
            lines.Add(Lines.Format("career_chart.shipyard_done_day", state.Day + Math.Max(1, work.DaysLeft)));
        }

        return lines;
    }

    /// <summary>The figures note: the debt, then each plane's state as the bridge names it.</summary>
    public static List<string> Figures(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Planes.Select(CareerBridgeContent.PlaneStatus).Prepend(Lines.Format("career.debt", Money(state.Ledger.Debt))).ToList();
    }
}
