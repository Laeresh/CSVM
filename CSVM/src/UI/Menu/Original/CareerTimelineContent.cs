using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Session.Career;
using CSVM.Utils;
using static CSVM.UI.Menu.Original.CareerWords;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// What the logbook's Timeline writes, pure over the career's state: every dated fact the state knows and the two weeks
/// shown. The facts are the events <see cref="CareerState.NextEvent"/> chooses from and each shop job's done day
/// (<see cref="Workshop.WorkOrders"/>). Each hurt pilot's return and the last day of each offer and the taken contract
/// join them, with each alliance formed or broken. The words are the hub's, the bridge's and the zeppelin page's.
/// <see cref="CareerTimelineSpread"/> lays them out.
/// </summary>
internal static class CareerTimelineContent
{
    /// <summary>This week from today to its last day, then the next week whole, numbered as the rail numbers them.</summary>
    public static (Week This, Week Next) Weeks(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        int start = state.Week * CareerTunes.DaysPerWeek, days = CareerTunes.DaysPerWeek;
        return (new Week(Heading(state.Week), state.Day, start + days - 1), new Week(Heading(state.Week + 1), start + days, start + (2 * days) - 1));
    }

    /// <summary>Every known fact by day. A day's facts run: raiders and a waiting event today, each shop job done, the
    /// captain and each pilot fit, the payday. The shipyard's work and each offer's and the contract's last day follow.
    /// Jobs nobody works have no day and are left out. A finished career has nothing coming.</summary>
    public static List<(int Day, string Text)> Entries(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.Finished)
        {
            return new List<(int, string)> { (state.Day, Lines.Text("career.no_payday_comes_any")) };
        }

        var entries = new List<(int Day, string Text)>();
        if (state.Jobs.PendingDefence != null)
        {
            entries.Add((state.Day, Lines.Text("career.raiders_are_closing_in")));
        }

        if (state.Jobs.PendingEvent != null)
        {
            entries.Add((state.Day, Lines.Text("career.an_event_waits_on")));
        }

        foreach (var order in state.Workshop.WorkOrders())
        {
            if (order.DoneDay is { } done)
            {
                entries.Add((done, Lines.Format("career.out_of_shop", order.Job.Plane)));
            }
        }

        if (state.Hands.CaptainDaysToFit > 0)
        {
            entries.Add((state.Day + state.Hands.CaptainDaysToFit, Lines.Text("career.captain_fit_to_fly")));
        }

        // A member is fit the day its last injury day passes (Hands.Heal).
        foreach (var pilot in state.Hands.Crew.Where(c => c.IsPilot && c.InjuryDaysLeft > 0))
        {
            entries.Add((state.Day + pilot.InjuryDaysLeft, Lines.Format("career.fit_to_fly", pilot.Name)));
        }

        // Each alliance formed or broken on its own day. The page starts at today, so only a payday's own news shows.
        entries.AddRange(state.Rivals.News.Where(n => n.Day >= state.Day).Select(n => (n.Day, n.Formed ? Lines.Format("career.allies_with", Factions.NameOf(n.Gang), Factions.NameOf(n.Ally)) : Lines.Format("career.breaks_with", Factions.NameOf(n.Gang), Factions.NameOf(n.Ally)))));
        entries.Add((state.NextPayday, Lines.Text("career.payday")));
        if (state.Zeppelin.Work is { } work)
        {
            entries.Add((state.Day + Math.Max(1, work.DaysLeft), work.Repair
                ? Lines.Text("career.shipyard_done_gas_cells")
                : Lines.Format("career.shipyard_done_to_level", Words(work.Module), state.Zeppelin.Level(work.Module) + 1)));
        }

        // An offer's ExpiresOn is the last day it can be taken. A base defence or an event's sortie (id 0) has none.
        entries.AddRange(state.Voyage.Board.Offers.Where(o => o.ExpiresOn >= state.Day).Select(o => (o.ExpiresOn, Lines.Format("career.offer_ends", Job(o)))));
        if (state.Jobs.ActiveContract is { Id: not 0 } taken && taken.ExpiresOn >= state.Day)
        {
            entries.Add((taken.ExpiresOn, Lines.Format("career.contract_ends", Job(taken))));
        }

        return entries.OrderBy(e => e.Day).ToList();
    }

    private static string Heading(int week) => Lines.Format("career.week", (week + 1).ToString(CultureInfo.InvariantCulture));

    // The job and who hires for it, as the hub's notes name a contract without its hidden threat.
    private static string Job(Contract c) =>
        c is { Tip: false, EmployerFaction: { } id } ? Lines.Format("career.job_for", CareerBriefing.Title(c.Job), Factions.NameOf(id)) : CareerBriefing.Title(c.Job);

    /// <summary>One page's week: its heading and its first and last day.</summary>
    public readonly record struct Week(string Heading, int First, int Last);
}
