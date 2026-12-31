using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Session.Career;
using CSVM.Utils;

namespace CSVM.UI.Campaign;

/// <summary>
/// The career's debrief (career-loop decision 35) as text, which the logbook's debrief draws. It holds the objectives with what else
/// the sortie met (C23), and each plane's damage, repair quote and crash injury. It also holds the fee, bonus, stock fired,
/// the standing, heat and fame moved, and the original results block (<c>docs/org/debrief.md</c>). The result is already
/// applied to <see cref="CareerState"/> when the debrief opens.
/// </summary>
public sealed class CareerDebriefPage
{
    private readonly CareerState _state;
    private readonly Contract? _contract;
    private readonly SortieEnding _ending;
    private readonly SortieOutcome _outcome;
    private readonly Func<AmmoLine, string> _roundsName;
    private readonly Func<string, string> _rocketName;
    private readonly CampaignLayout _layout;

    /// <summary>The debrief of <paramref name="ending"/>, flown for <paramref name="contract"/> and
    /// applied to <paramref name="state"/> as <paramref name="outcome"/>. The two namers word a
    /// stock line as the port does; <paramref name="layout"/> words the results block. A Legends mission's has no contract
    /// and sets <see cref="Legends"/>.</summary>
    public CareerDebriefPage(CareerState state, Contract? contract, SortieEnding ending, SortieOutcome outcome, CampaignLayout layout,
        Func<AmmoLine, string> roundsName, Func<string, string> rocketName)
    {
        _layout = layout ?? throw new ArgumentNullException(nameof(layout));
        _state = state ?? throw new ArgumentNullException(nameof(state));
        _contract = contract;
        _ending = ending ?? throw new ArgumentNullException(nameof(ending));
        _outcome = outcome ?? throw new ArgumentNullException(nameof(outcome));
        _roundsName = roundsName ?? throw new ArgumentNullException(nameof(roundsName));
        _rocketName = rocketName ?? throw new ArgumentNullException(nameof(rocketName));
    }

    /// <summary>The names a captive's seed picks from; with none each is a prisoner.</summary>
    public AceNames Names { get; init; } = AceNames.None;

    /// <summary>What a flown Legends mission brought (phase 6 C22), null for a contract's debrief.</summary>
    public LegendsResult? Legends { get; init; }

    /// <summary>The mission's long name for a Legends debrief's first line, null for none.</summary>
    public string? MissionName { get; init; }

    /// <summary>The contract flown and how the sortie ended, which the logbook's chart stamps (C36). Null for a Legends mission.</summary>
    public Contract? Contract => _contract;

    public SortieEnding Ending => _ending;

    /// <summary>The left page's objectives: the contract, the primary, each secondary met and every bonus, the hidden ones
    /// marked. Then how the sortie ended and what else it met, the career's end last.</summary>
    public IReadOnlyList<string> ObjectiveLines => Objectives().ToList();

    /// <summary>The left page's flight: each plane's kills, damage, repair and its flier's fate, then the capture.</summary>
    public IReadOnlyList<string> FlightLines => FlightBlocks.Select(b => b.Line).ToList();

    /// <summary><see cref="FlightLines"/>, each with the co-op guest whose plane it reports (<see cref="PlaneReport.Guest"/>),
    /// null for a gang flier's plane and the capture (G69).</summary>
    public IReadOnlyList<(string Line, int? Guest)> FlightBlocks =>
        _ending.Result.Planes.SelectMany(p => PlaneLines(p).Select(l => (l, p.Guest))).Concat(CaptureLines().Select(l => (l, (int?)null))).ToList();

    /// <summary>This debrief as the host sends it to its co-op guests (<see cref="CareerCoop.WriteDebrief"/>, G69).</summary>
    public CareerDebriefWord Word => new(Results.Outcome, ObjectiveLines, FlightBlocks, BillRows, Results.Rows);

    /// <summary>The right page's bill: fee and bonus, a defence's plunder and cells, the stock fired one line per kind. Then
    /// the standing, heat and fame moved.</summary>
    public IReadOnlyList<(string Title, string Value)> BillRows
    {
        get
        {
            // Fired stock one line per kind, the gang's planes summed, so the hold's own lines read back.
            var result = _ending.Result;
            var rounds = result.Planes.SelectMany(p => p.RoundsFired).Where(r => r.Value > 0)
                .GroupBy(r => r.Key).OrderBy(g => g.Key.Calibre).ThenBy(g => g.Key.Kind)
                .Select(g => (Lines.Format("career_sortie.fired", _roundsName(g.Key)), Count(g.Sum(r => r.Value))));
            var rockets = result.Planes.SelectMany(p => p.RocketsFired).Where(r => r.Value > 0)
                .GroupBy(r => r.Key, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => (Lines.Format("career_sortie.fired", _rocketName(g.Key)), Count(g.Sum(r => r.Value))));
            // A base defence pays no fee; what the raiders took and the cells' state stand under it.
            var defence = _contract?.Job != JobType.Defence ? Array.Empty<(string, string)>() : new[]
            {
                (Lines.Text("career_sortie.plundered"), Money(_outcome.Plunder)),
                (Lines.Text("career_sortie.gas_cells"), _outcome.CellsWrecked ? Lines.Text("career_sortie.wrecked") : Lines.Text("career_sortie.sound")),
            };

            // A Legends mission pays its fee and, on the act's last, the bonus; its story plane follows the pay.
            var pay = Legends is { } legends
                ? new[] { (Lines.Text("career_sortie.legends_fee"), Money(legends.Fee)), (Lines.Text("career_sortie.act_bonus"), Money(legends.Bonus)) }
                    .Concat(legends.Plane is { } plane ? new[] { (Lines.Text("career_sortie.plane_kept"), plane.Build.Name) } : Array.Empty<(string, string)>())
                : _contract?.Job == JobType.AirRace ? new[] { (Lines.Text("career_sortie.stake"), Money(_outcome.Stake)), (Lines.Text("career_sortie.purse"), Money(_outcome.Fee)) }
                : _contract is { Tip: true } ? new[] { _outcome.Treasure is { } treasure ? (treasure.Name, Money(treasure.Value)) : (Lines.Text("career_sortie.haul"), Money(_outcome.Fee + _outcome.Court)),
                    (Lines.Text("career_sortie.secondary_bonus"), Money(_outcome.Bonus)) }
                : new[] { (Lines.Text("career_sortie.contract_fee"), Money(_outcome.Fee)), (Lines.Text("career_sortie.secondary_bonus"), Money(_outcome.Bonus)) };
            var letter = new[] { (Lines.Text("career_sortie.prize_court"), -_outcome.Court), (Lines.Text("career_sortie.bounties"), _outcome.Bounties) }
                .Where(r => r.Item2 != 0).Select(r => (r.Item1, (r.Item2 < 0 ? "-" : string.Empty) + Money(Math.Abs(r.Item2))));
            return pay.Concat(letter).Concat(defence).Concat(rounds).Concat(rockets).Concat(StandingRows()).ToList();
        }
    }

    /// <summary>The original results block in its own words: its outcome line, then each row's title and value. Those are
    /// run time, gun hit ratio, cash earned and planes downed.</summary>
    public (string Outcome, IReadOnlyList<(string Title, string Value)> Rows) Results
    {
        get
        {
            var result = _ending.Result;
            int paid = Legends is { } legends ? legends.Fee + legends.Bonus : _outcome.Paid;
            var lines = CampaignScrapbookResults.Rows(_ending.PrimaryMet, (int)(_ending.Elapsed * 1000f), result.GunShots, result.GunHits,
                paid, result.Planes.Sum(p => p.Kills), _layout);
            return (lines[0].Text, lines.Skip(2).Chunk(2).Select(p => (p[0].Text, p[1].Text)).ToList());
        }
    }

    private static string Money(int amount) => string.Create(CultureInfo.InvariantCulture, $"${amount:N0}");

    private static string Count(int n) => n.ToString(CultureInfo.InvariantCulture);

    private static string Signed(int n) => n.ToString("+0;-0;0", CultureInfo.InvariantCulture);

    private static string FactionName(string? id) => id == null ? Lines.Text("career_sortie.someone") : Factions.NameOf(id);

    // A goods kind in words: MachineParts reads "Machine parts".
    private static string GoodsWords(GoodsKind kind) =>
        string.Concat(kind.ToString().Select((c, i) => i > 0 && char.IsUpper(c) ? " " + char.ToLowerInvariant(c) : c.ToString()));

    // The flier and what the crash did to them; the captain's skip is told on the left page.
    private static string InjuryLine(CrewInjury injury)
    {
        string who = injury.Member.Role == CrewRole.Captain ? Lines.Text("career_sortie.captain") : injury.Member.Name;
        return injury.Outcome switch
        {
            InjuryOutcome.Unhurt => Lines.Format("career_sortie.unhurt", who),
            InjuryOutcome.Killed => Lines.Format("career_sortie.killed", who),
            InjuryOutcome.Wounded when injury.Days == 1 => Lines.Format("career_sortie.wounded_1_day", who),
            InjuryOutcome.Wounded => Lines.Format("career_sortie.wounded_days", who, injury.Days),
            _ => Lines.Format("career_sortie.badly_hurt_days", who, injury.Days),
        };
    }

    // The contract, its primary, each secondary met and how the sortie ended. Only the met
    // objectives ride the ending, so an unmet secondary is counted by the result alone.
    private IEnumerable<string> Objectives()
    {
        if (_contract == null)
        {
            // A Legends mission: its act, its name on a line of its own (a long one fills the line), then met or not. The
            // story's own objectives are the campaign's.
            string region = Legends?.Act.Act.Region.ToString() ?? Lines.Text("career_sortie.the_story");
            yield return MissionName != null ? Lines.Format("career_sortie.legends_act_mission", region) : Lines.Format("career_sortie.legends_act", region);
            if (MissionName is { } name)
            {
                yield return name + ".";
            }

            yield return _ending.PrimaryMet ? Lines.Text("career_sortie.mission_met") : Lines.Text("career_sortie.mission_not_met");
        }
        else
        {
            yield return Lines.Format("career_sortie.contract_threat_of_5", CareerBriefing.Title(_contract.Job), _contract.Threat);
            string primary = CareerBriefing.Objective(CareerBriefing.Primary(_contract.Job));
            yield return _ending.PrimaryMet ? Lines.Format("career_sortie.primary_met", primary) : Lines.Format("career_sortie.primary_not_met", primary);
            if (_contract.Job == JobType.Smuggling)
            {
                yield return Lines.Format("career_sortie.alerts_raised_the_fee", _ending.Result.Alerts, _state.Tunes.Contracts.SmugglePay(_ending.Result.Alerts) * 100);
            }

            if (_contract.Job == JobType.AirRace)
            {
                yield return _ending.Result.RacePlace > 0 ? Lines.Format("career_sortie.finished", CareerBriefing.Ordinal(_ending.Result.RacePlace)) : Lines.Text("career_sortie.no_finish");
            }

            if (_contract.Job == JobType.Exhibition)
            {
                yield return Lines.Format("career_sortie.danger_zones_flown_of", _ending.Result.ZonesFlown, _ending.Result.Zones, CareerTunes.ExhibitionPay(_ending.Result) * 100);
            }
        }

        foreach (var met in _ending.Met.Where(o => !o.Primary))
        {
            yield return Lines.Format("career_sortie.secondary_met", CareerBriefing.Objective(met));
        }

        // Every bonus, met or not; a hidden one is named here for the first time.
        foreach (var b in _outcome.Bonuses)
        {
            string bonus = CareerBriefing.Bonus(b.Objective);
            yield return (b.Met, b.Revealed) switch
            {
                (true, true) => Lines.Format("career_sortie.bonus_met", bonus, Money(b.Objective.Pay)),
                (true, false) => Lines.Format("career_sortie.bonus_met_hidden", bonus, Money(b.Objective.Pay)),
                (false, true) => Lines.Format("career_sortie.bonus_missed", bonus),
                _ => Lines.Format("career_sortie.bonus_missed_hidden", bonus),
            };
        }

        if (_ending.CaptainDown)
        {
            yield return Lines.Text("career_sortie.the_captain_was_shot");
        }

        if (_ending.Quit)
        {
            yield return _ending.PrimaryMet ? Lines.Text("career_sortie.the_sortie_was_cut") : Lines.Text("career_sortie.the_sortie_was_abandoned");
        }

        if (_state.Hands.CaptainDaysToFit > 0)
        {
            yield return Lines.Text("career_sortie.captain_laid_up");
        }

        foreach (string line in Events())
        {
            yield return line;
        }
    }

    // C23: what else the sortie met: the double-cross, each rival's ace and its fate, the third parties.
    // Last, the career's end: the collectors took the zeppelin (A8), or the captain was killed under Ironman.
    private IEnumerable<string> Events()
    {
        if (_ending.PrimaryMet && _contract != null && ContractModifiers.Roll(_contract, CareerWeather.None, _state.Tunes).DoubleCross)
        {
            yield return Lines.Format("career_sortie.double_cross_s_own", FactionName(_contract.EmployerFaction));
        }

        foreach (var (id, fate) in _outcome.Aces)
        {
            var ace = _state.Rivals.Ace(id);
            string who = ace == null ? Lines.Text("career_sortie.a_rivals_ace") : Lines.Format("career_sortie.s_ace", FactionName(ace.Gang), ace.Name);
            yield return fate switch
            {
                AceFate.Killed => Lines.Format("career_sortie.was_killed", who),
                AceFate.Captured => Lines.Format("career_sortie.bailed_out_into_the", who),
                _ => Lines.Format("career_sortie.escaped_and_will_be", who),
            };
        }

        foreach (var (kind, faction) in _ending.Result.ThirdParties)
        {
            yield return kind switch
            {
                ThirdParty.Hunters => Lines.Format("career_sortie.bounty_hunters_of_came", FactionName(faction)),
                ThirdParty.PirateHunters => Lines.Format("career_sortie.s_pirate_hunters_flew", FactionName(faction)),
                ThirdParty.Rival => Lines.Format("career_sortie.joined_the_fight_hostile", FactionName(faction)),
                ThirdParty.Ally => Lines.Format("career_sortie.flew_in_for_its", FactionName(faction)),
                _ => Lines.Format("career_sortie.sent_a_support_flight", FactionName(faction)),
            };
        }

        // The bounty hunters downed cool the gang's heat, and every one flown has lost the trail for now.
        if (Heat.HunterRelief(_ending.Result, _state.Tunes) is > 0 and var relief)
        {
            yield return Lines.Format("career_sortie.bounty_hunter_s_shot", _ending.Result.EnemyDowns.Count(d => d.Hunter && d.ByGang), relief, _state.Notoriety.HuntersQuietDays);
        }

        if (_state.Finished)
        {
            yield return _state.CaptainKilled ? Lines.Text("career_sortie.the_captain_was_killed") : Lines.Text("career_sortie.the_collectors_took_the");
        }
    }

    // C23: the standing each faction moved, the employer and the target first, then the heat and the fame,
    // signed as the Reputation page shows standing. A sortie moves no third faction's standing.
    private IEnumerable<(string Title, string Value)> StandingRows()
    {
        // A Legends mission moves its story sides' standing and its fame on the act's result, not the flown outcome.
        var moved = Legends?.Standing ?? _outcome.Standing;
        var sides = new[] { _contract?.EmployerFaction, _contract?.TargetFaction }.OfType<string>().Where(moved.ContainsKey).ToList();
        if (moved.Count > 0)
        {
            yield return (Lines.Text("career_sortie.standing"), string.Empty);
        }

        foreach (string id in sides)
        {
            yield return ("  " + FactionName(id), Signed(moved[id]));
        }

        foreach (var (id, delta) in moved.Where(m => !sides.Contains(m.Key)))
        {
            yield return ("  " + FactionName(id), Signed(delta));
        }

        if (_outcome.LetterEnded is { } patron)
        {
            yield return (_outcome.Served ? Lines.Format("career_sortie.service_ended", FactionName(patron)) : Lines.Format("career_sortie.letter_ended", FactionName(patron)), Lines.Text("career_sortie.letter_is_over"));
        }

        if (_outcome.ServiceFlown is { } service)
        {
            yield return (Lines.Text("career.militia_service"), Lines.Format("career_sortie.service_flown", service.Flown, service.Owed));
        }

        if (_outcome.WarnedUntil is { } until)
        {
            yield return (Lines.Format("career_sortie.target_warned", FactionName(_contract!.TargetFaction!)), Lines.Format("career_sortie.warned_until", until));
        }

        if (_outcome.Next is { } next)
        {
            yield return (Lines.Format(next.Marked ? "career_sortie.next_target" : "career_sortie.next_job", CareerBriefing.Title(next.Job)), Lines.Format("career_sortie.warned_until", next.ExpiresOn));
        }

        if (_outcome.Heat != 0)
        {
            yield return (Lines.Text("career.heat"), Signed(_outcome.Heat));
        }

        if ((Legends?.Fame ?? 0) + _outcome.Fame is not 0 and var fame)
        {
            yield return (Lines.Text("career.fame"), Signed(fame));
        }
    }

    // The capture under the plane lines: crates stowed and sold at once, each plane found, each
    // zeppelin waiting, then the captives. A prize left waiting names the page that settles it.
    private IEnumerable<string> CaptureLines()
    {
        if (_outcome.Prizes is { } prizes)
        {
            foreach (var (kind, n) in prizes.Stowed)
            {
                yield return Lines.Format("career_sortie.stowed_in_the_hold", n, GoodsWords(kind));
            }

            foreach (var (kind, n) in prizes.SoldAtOnce)
            {
                yield return Lines.Format("career_sortie.hold_full_sold_x", n, GoodsWords(kind));
            }

            if (prizes.SoldAtOnceCash > 0)
            {
                yield return Lines.Format("career_sortie.at_once_for", Money(prizes.SoldAtOnceCash));
            }

            foreach (var plane in prizes.Found)
            {
                bool waits = _state.Spoils.FoundPlanes.Contains(plane);
                yield return waits ? Lines.Format("career_sortie.found_the_deck_full", plane.Build.Name) : Lines.Format("career_sortie.found_now_on_the", plane.Build.Name);
                if (waits)
                {
                    yield return Lines.Text("career_sortie.sell_or_keep_it");
                }
            }
        }

        foreach (var zeppelin in _ending.Result.Prizes.Where(p => p.Kind == PrizeKind.Zeppelin))
        {
            yield return Lines.Format("career.captured_zeppelin", zeppelin.Name ?? zeppelin.Node);
            yield return Lines.Text("career_sortie.sell_or_ransom_it");
        }

        if (_outcome.Captives is { } captives)
        {
            foreach (var captive in captives.Held)
            {
                yield return captive.Rank == CaptiveRank.Pilot ? Lines.Format("career_sortie.brig_pilot", captive.Name(Names)) : Lines.Format("career_sortie.brig_crew", captive.Name(Names));
            }

            if (captives.Released.Count > 0)
            {
                yield return Lines.Format("career_sortie.released_the_brig_full", captives.Released.Count);
            }
        }
    }

    // A plane's kills and armour, the parts hit on a line of their own, then its repair quote. Each
    // line stays short of the page's width: a wrapped line would draw over the next.
    private IEnumerable<string> PlaneLines(PlaneReport report)
    {
        // B14: a traitor flown off took the plane out of the hangar, so the reports after it index one lower.
        var traitor = report.Pilot != null && report.Pilot == _ending.Result.Turned ? _outcome.Traitor : null;
        int? gone = _ending.Result.Planes.FirstOrDefault(r => _outcome.Traitor != null && r.Pilot == _ending.Result.Turned && !r.Crashed)?.Plane;
        if (traitor != null && !report.Crashed)
        {
            yield return Lines.Format("career_sortie.gone_with_the_traitor", _state.LastPairing.FirstOrDefault(p => p.Value == report.Pilot).Key ?? Lines.Text("career_sortie.a_plane"));
            yield return traitor.Rival is { } rival ? Lines.Format("career_sortie.crew_joined", traitor.Member.Name, FactionName(rival)) : Lines.Format("career_sortie.flew_off_with_it", traitor.Member.Name);
            yield break;
        }

        int index = report.Plane > gone ? report.Plane - 1 : report.Plane;
        if (index < 0)
        {
            // B14: a loan is no hangar plane, so it has no repair line.
            yield return Lines.Format("career_sortie.loaned_plane_kill_s", report.Kills, report.ZoneDamage.Sum());
        }
        else
        {
            var plane = _state.Planes[index];
            yield return Lines.Format("career_sortie.kill_s_armour_lost", plane.Build.Name, report.Kills, report.ZoneDamage.Sum());
            if (!report.Crashed && report.PartsHit != PlaneParts.None)
            {
                yield return Lines.Format("career_sortie.parts_hit", report.PartsHit.ToString().Replace("Gun", "gun ", StringComparison.Ordinal).Replace("Engine", "engine", StringComparison.Ordinal));
            }

            // A wreck has every part damaged, so its fate stands in for the list.
            var (cost, hours) = _state.Workshop.ShopQuote(index);
            yield return (plane.NeedsRepair, report.Crashed, _state.Workshop.QueuedForRepair(index)) switch
            {
                (false, _, _) => Lines.Text("career_sortie.nothing_to_repair"),
                (_, true, true) => Lines.Format("career_sortie.wreck_repair_queued", Money(cost), hours),
                (_, true, false) => Lines.Format("career_sortie.wreck_repair", Money(cost), hours),
                (_, false, true) => Lines.Format("career_sortie.plane_repair_queued", Money(cost), hours),
                _ => Lines.Format("career_sortie.plane_repair", Money(cost), hours),
            };
        }
        foreach (var injury in _outcome.Injuries.Where(i => i.Member.Id == report.Pilot))
        {
            yield return "    " + InjuryLine(injury);
            if (injury.SkillLost is { } skill)
            {
                yield return Lines.Format("career_sortie.down_a_point", skill);
            }
        }

        if (report.Pilot is { } pilot && _outcome.Downed.Contains(pilot))
        {
            yield return Lines.Text("career_sortie.down_behind_the_lines");
        }
        else if (report.Pilot is { } lost && _outcome.Lost.Contains(lost))
        {
            yield return Lines.Text("career_sortie.down_behind_the_lines_lost");
        }

        // A traitor shot down rolls no injury: its fate stands in its place.
        if (traitor != null)
        {
            yield return traitor.Fate switch
            {
                AceFate.Killed => Lines.Format("career_sortie.traitor_killed", traitor.Member.Name),
                AceFate.Captured => Lines.Format("career_sortie.traitor_in_the_brig", traitor.Member.Name),
                _ => Lines.Format("career_sortie.traitor_got_away", traitor.Member.Name),
            };
        }
    }
}
