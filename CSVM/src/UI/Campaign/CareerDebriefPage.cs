using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Session.Career;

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
                .Select(g => (_roundsName(g.Key) + " fired", Count(g.Sum(r => r.Value))));
            var rockets = result.Planes.SelectMany(p => p.RocketsFired).Where(r => r.Value > 0)
                .GroupBy(r => r.Key, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => (_rocketName(g.Key) + " fired", Count(g.Sum(r => r.Value))));
            // A base defence pays no fee; what the raiders took and the cells' state stand under it.
            var defence = _contract?.Job != JobType.Defence ? Array.Empty<(string, string)>() : new[]
            {
                ("Plundered", Money(_outcome.Plunder)),
                ("Gas cells", _outcome.CellsWrecked ? "wrecked" : "sound"),
            };

            // A Legends mission pays its fee and, on the act's last, the bonus; its story plane follows the pay.
            var pay = Legends is { } legends
                ? new[] { ("Legends fee", Money(legends.Fee)), ("Act bonus", Money(legends.Bonus)) }
                    .Concat(legends.Plane is { } plane ? new[] { ("Plane kept", plane.Build.Name) } : Array.Empty<(string, string)>())
                : _contract?.Job == JobType.AirRace ? new[] { ("Stake", Money(_outcome.Stake)), ("Purse", Money(_outcome.Fee)) }
                : new[] { ("Contract fee", Money(_outcome.Fee)), ("Secondary bonus", Money(_outcome.Bonus)) };
            return pay.Concat(defence).Concat(rounds).Concat(rockets).Concat(StandingRows()).ToList();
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

    private static string FactionName(string? id) => id == null ? "Someone" : Factions.NameOf(id);

    // A goods kind in words: MachineParts reads "Machine parts".
    private static string GoodsWords(GoodsKind kind) =>
        string.Concat(kind.ToString().Select((c, i) => i > 0 && char.IsUpper(c) ? " " + char.ToLowerInvariant(c) : c.ToString()));

    // The flier and what the crash did to them; the captain's skip is told on the left page.
    private static string InjuryLine(CrewInjury injury)
    {
        string who = injury.Member.Role == CrewRole.Captain ? "Captain" : injury.Member.Name;
        return injury.Outcome switch
        {
            InjuryOutcome.Unhurt => who + ": unhurt",
            InjuryOutcome.Killed => who + ": killed",
            InjuryOutcome.Wounded => string.Create(CultureInfo.InvariantCulture, $"{who}: wounded, {injury.Days} day{(injury.Days == 1 ? "" : "s")}"),
            _ => string.Create(CultureInfo.InvariantCulture, $"{who}: badly hurt, {injury.Days} days"),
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
            yield return "Legends, " + (Legends?.Act.Act.Region.ToString() ?? "the story") + " act" + (MissionName != null ? ":" : ".");
            if (MissionName is { } name)
            {
                yield return name + ".";
            }

            yield return _ending.PrimaryMet ? "Mission met." : "Mission not met.";
        }
        else
        {
            yield return string.Create(CultureInfo.InvariantCulture, $"{CareerBriefing.Title(_contract.Job)} contract, threat {_contract.Threat} of 5.");
            yield return (_ending.PrimaryMet ? "Primary met: " : "Primary not met: ") + CareerBriefing.Objective(CareerBriefing.Primary(_contract.Job)) + ".";
            if (_contract.Job == JobType.Smuggling)
            {
                yield return string.Create(CultureInfo.InvariantCulture, $"Alerts raised: {_ending.Result.Alerts}, the fee paid at {_state.Tunes.SmugglePay(_ending.Result.Alerts) * 100:0} %.");
            }

            if (_contract.Job == JobType.AirRace)
            {
                yield return _ending.Result.RacePlace > 0 ? "Finished " + Flight.Modes.StuntRace.Ordinal(_ending.Result.RacePlace) + "." : "No finish.";
            }

            if (_contract.Job == JobType.Exhibition)
            {
                yield return string.Create(CultureInfo.InvariantCulture,
                    $"Danger zones flown: {_ending.Result.ZonesFlown} of {_ending.Result.Zones}, the fee paid at {CareerTunes.ExhibitionPay(_ending.Result) * 100:0} %.");
            }
        }

        foreach (var met in _ending.Met.Where(o => !o.Primary))
        {
            yield return "Secondary met: " + CareerBriefing.Objective(met) + ".";
        }

        // Every bonus, met or not; a hidden one is named here for the first time.
        foreach (var b in _outcome.Bonuses)
        {
            yield return (b.Met ? "Bonus met: " : "Bonus missed: ") + CareerBriefing.Bonus(b.Objective)
                + (b.Met ? ", " + Money(b.Objective.Pay) : "") + (b.Revealed ? "." : " (hidden).");
        }

        if (_ending.CaptainDown)
        {
            yield return "The captain was shot down.";
        }

        if (_ending.Quit)
        {
            yield return _ending.PrimaryMet ? "The sortie was cut short" : "The sortie was abandoned, a failure.";
        }

        if (_state.Hands.CaptainDaysToFit > 0)
        {
            yield return "Captain laid up";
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
            yield return "Double-cross: " + FactionName(_contract.EmployerFaction) + "'s own flight turned on the gang.";
        }

        foreach (var (id, fate) in _outcome.Aces)
        {
            var ace = _state.Rivals.Ace(id);
            string who = ace == null ? "A rival's ace" : FactionName(ace.Gang) + "'s ace " + ace.Name;
            yield return who + fate switch
            {
                AceFate.Killed => " was killed.",
                AceFate.Captured => " bailed out into the brig.",
                _ => " escaped, and will be back.",
            };
        }

        foreach (var (kind, faction) in _ending.Result.ThirdParties)
        {
            yield return kind switch
            {
                ThirdParty.Hunters => "Bounty hunters of " + FactionName(faction) + " came after the gang.",
                ThirdParty.PirateHunters => FactionName(faction) + "'s pirate hunters flew on the gang's side.",
                ThirdParty.Rival => FactionName(faction) + " joined the fight, hostile to all.",
                ThirdParty.Ally => FactionName(faction) + " flew in for its ally.",
                _ => FactionName(faction) + " sent a support flight.",
            };
        }

        // The bounty hunters downed cool the gang's heat, and every one flown has lost the trail for now.
        if (Heat.HunterRelief(_ending.Result, _state.Tunes) is > 0 and var relief)
        {
            yield return $"{_ending.Result.EnemyDowns.Count(d => d.Hunter && d.ByGang)} bounty hunter(s) shot down cooled the heat by {relief}. The hunters have lost the trail for {_state.Notoriety.HuntersQuietDays} days.";
        }

        if (_state.Finished)
        {
            yield return (_state.CaptainKilled ? "The captain was killed." : "The collectors took the zeppelin.") + " The career is over.";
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
            yield return ("Standing", string.Empty);
        }

        foreach (string id in sides)
        {
            yield return ("  " + FactionName(id), Signed(moved[id]));
        }

        foreach (var (id, delta) in moved.Where(m => !sides.Contains(m.Key)))
        {
            yield return ("  " + FactionName(id), Signed(delta));
        }

        if (_outcome.Heat != 0)
        {
            yield return ("Heat", Signed(_outcome.Heat));
        }

        if ((Legends?.Fame ?? 0) + _outcome.Fame is not 0 and var fame)
        {
            yield return ("Fame", Signed(fame));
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
                yield return string.Create(CultureInfo.InvariantCulture, $"Stowed in the hold: {n} x {GoodsWords(kind)}");
            }

            foreach (var (kind, n) in prizes.SoldAtOnce)
            {
                yield return string.Create(CultureInfo.InvariantCulture, $"Hold full, sold: {n} x {GoodsWords(kind)}");
            }

            if (prizes.SoldAtOnceCash > 0)
            {
                yield return "    at once for " + Money(prizes.SoldAtOnceCash);
            }

            foreach (var plane in prizes.Found)
            {
                bool waits = _state.Spoils.FoundPlanes.Contains(plane);
                yield return "Found " + plane.Build.Name + (waits ? ", the deck full" : ", now on the deck");
                if (waits)
                {
                    yield return "    sell or keep it on the AIRCRAFT tab";
                }
            }
        }

        foreach (var zeppelin in _ending.Result.Prizes.Where(p => p.Kind == PrizeKind.Zeppelin))
        {
            yield return "Captured zeppelin " + zeppelin.Node;
            yield return "    sell or ransom it on the ZEPPELIN tab";
        }

        if (_outcome.Captives is { } captives)
        {
            foreach (var captive in captives.Held)
            {
                yield return "Brig: " + captive.Name(Names) + (captive.Rank == CaptiveRank.Pilot ? ", pilot" : ", crew");
            }

            if (captives.Released.Count > 0)
            {
                yield return string.Create(CultureInfo.InvariantCulture, $"{captives.Released.Count} released, the brig full");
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
            yield return (_state.LastPairing.FirstOrDefault(p => p.Value == report.Pilot).Key ?? "A plane") + ": gone with the traitor";
            yield return "    " + traitor.Member.Name + (traitor.Rival is { } rival ? " joined " + FactionName(rival) : " flew off with it");
            yield break;
        }

        int index = report.Plane > gone ? report.Plane - 1 : report.Plane;
        if (index < 0)
        {
            // B14: a loan is no hangar plane, so it has no repair line.
            yield return string.Create(CultureInfo.InvariantCulture, $"Loaned plane: {report.Kills} kill(s), armour lost {report.ZoneDamage.Sum()}");
        }
        else
        {
            var plane = _state.Planes[index];
            yield return string.Create(CultureInfo.InvariantCulture, $"{plane.Build.Name}: {report.Kills} kill(s), armour lost {report.ZoneDamage.Sum()}");
            if (!report.Crashed && report.PartsHit != PlaneParts.None)
            {
                yield return "    " + report.PartsHit.ToString().Replace("Gun", "gun ", StringComparison.Ordinal).Replace("Engine", "engine", StringComparison.Ordinal) + " hit";
            }

            // A wreck has every part damaged, so its fate stands in for the list.
            string fate = report.Crashed ? "a wreck, " : string.Empty;
            var (cost, hours) = _state.Workshop.ShopQuote(index);
            string queued = _state.Workshop.QueuedForRepair(index) ? ", queued" : string.Empty;
            yield return !plane.NeedsRepair ? "    nothing to repair"
                : string.Create(CultureInfo.InvariantCulture, $"    {fate}repair {Money(cost)}, {hours} h{queued}");
        }
        foreach (var injury in _outcome.Injuries.Where(i => i.Member.Id == report.Pilot))
        {
            yield return "    " + InjuryLine(injury);
            if (injury.SkillLost is { } skill)
            {
                yield return string.Create(CultureInfo.InvariantCulture, $"    {skill} down a point");
            }
        }

        if (report.Pilot is { } pilot && _outcome.Downed.Contains(pilot))
        {
            yield return "    Down behind the lines, rescue on the board";
        }
        else if (report.Pilot is { } lost && _outcome.Lost.Contains(lost))
        {
            yield return "    Down behind the lines, lost";
        }

        // A traitor shot down rolls no injury: its fate stands in its place.
        if (traitor != null)
        {
            yield return "    Traitor " + traitor.Member.Name + traitor.Fate switch
            {
                AceFate.Killed => ": killed",
                AceFate.Captured => ": in the brig",
                _ => ": got away",
            };
        }
    }
}
