using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Session.Career;
using CSVM.UI.Boards;

namespace CSVM.UI.Campaign;

/// <summary>
/// The career's debrief (decision 35), on the original scrapbook spread a mission ends on
/// (<c>docs/org/debrief.md</c>). The left page carries the title, the objectives with what else the sortie
/// met (C23), then each plane's damage, repair quote and crash injury. The right page carries the original's
/// results card and block, with fee, bonus, stock fired and the standing, heat and fame moved above it. The
/// result is already applied to <see cref="CareerState"/> when the page opens. QUEUE ALL queues the damaged
/// planes for the mechanic as the hangar's does. CONTINUE goes on to the salvage page while a pool waits,
/// else back to the bridge.
/// </summary>
public sealed class CareerDebriefPage : CareerPage
{
    /// <summary>CONTINUE, the page's first row.</summary>
    public const int ContinueRow = 0;

    /// <summary>QUEUE ALL, which queues every damaged plane the mechanic's queue takes, as the hangar's does.</summary>
    public const int QueueAllRow = 1;

    // The block's own two columns and face (CampaignScrapbookResults), from the top of the right
    // page down to the card at y 283.
    private const float TitleX = 417f;
    private const float ValueX = 642f;
    private const float LinesTop = 50f;
    private const float LinePitch = 22f;
    private const float RowFont = 14f;
    private const float CardTop = 283f;

    // The left page under the title, short of the gutter at x 392; its paper ends near y 533.
    private const float LeftX = 58f;
    private const float LeftTop = 110f;
    private const float LeftWidth = 320f;
    private const float LeftBottom = 520f;

    // The face sets at most about 7.6 px a character at 14 pt, so a left row holds this many unwrapped.
    private const int RowChars = 42;

    // The left page's hand when the block's own would run the plane lines past the page's foot.
    private const float TightPitch = 15f;
    private const float TightFont = 12f;

    private readonly CareerState _state;
    private readonly Contract _contract;
    private readonly SortieEnding _ending;
    private readonly SortieOutcome _outcome;
    private readonly Func<AmmoLine, string> _roundsName;
    private readonly Func<string, string> _rocketName;

    /// <summary>The debrief of <paramref name="ending"/>, flown for <paramref name="contract"/> and
    /// applied to <paramref name="state"/> as <paramref name="outcome"/>. The two namers word a
    /// stock line as the port does.</summary>
    public CareerDebriefPage(CareerState state, Contract contract, SortieEnding ending, SortieOutcome outcome, CampaignLayout layout,
        Func<AmmoLine, string> roundsName, Func<string, string> rocketName)
        : base(layout)
    {
        _state = state ?? throw new ArgumentNullException(nameof(state));
        _contract = contract ?? throw new ArgumentNullException(nameof(contract));
        _ending = ending ?? throw new ArgumentNullException(nameof(ending));
        _outcome = outcome ?? throw new ArgumentNullException(nameof(outcome));
        _roundsName = roundsName ?? throw new ArgumentNullException(nameof(roundsName));
        _rocketName = rocketName ?? throw new ArgumentNullException(nameof(rocketName));
    }

    /// <summary>The names a captive's seed picks from; with none each is a prisoner.</summary>
    public AceNames Names { get; init; } = AceNames.None;

    /// <summary>The contract flown and how the sortie ended, which the logbook's chart stamps (C36).</summary>
    public Contract Contract => _contract;

    public SortieEnding Ending => _ending;

    /// <summary>The left page's objectives: the contract, the primary, each secondary met and every bonus, the hidden ones
    /// marked. Then how the sortie ended and what else it met, the career's end last.</summary>
    public IReadOnlyList<string> ObjectiveLines => Objectives().ToList();

    /// <summary>The left page's flight: each plane's kills, damage, repair and its flier's fate, then the capture.</summary>
    public IReadOnlyList<string> FlightLines => _ending.Result.Planes.SelectMany(PlaneLines).Concat(CaptureLines()).ToList();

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
            var defence = _contract.Job != JobType.Defence ? Array.Empty<(string, string)>() : new[]
            {
                ("Plundered", Money(_outcome.Plunder)),
                ("Gas cells", _outcome.CellsWrecked ? "wrecked" : "sound"),
            };
            return new (string Title, string Value)[]
            {
                ("Contract fee", Money(_outcome.Fee)),
                ("Secondary bonus", Money(_outcome.Bonus)),
            }.Concat(defence).Concat(rounds).Concat(rockets).Concat(StandingRows()).ToList();
        }
    }

    /// <summary>The original results block in its own words: its outcome line, then each row's title and value. Those are
    /// run time, gun hit ratio, cash earned and planes downed.</summary>
    public (string Outcome, IReadOnlyList<(string Title, string Value)> Rows) Results
    {
        get
        {
            var result = _ending.Result;
            var lines = CampaignScrapbookResults.Rows(_ending.PrimaryMet, (int)(_ending.Elapsed * 1000f), result.GunShots, result.GunHits,
                _outcome.Paid, result.Planes.Sum(p => p.Kills), Layout);
            return (lines[0].Text, lines.Skip(2).Chunk(2).Select(p => (p[0].Text, p[1].Text)).ToList());
        }
    }

    public override CampaignScreen Screen => CampaignScreen.Scrapbook;

    public override int RowCount => 2;

    /// <summary>The results card, as the book draws it under Most Recent. A career keeps no best
    /// run, so neither tab stands.</summary>
    public override IReadOnlyList<BoardPicture> Pictures => new[] { CampaignScrapbookPage.CardPicture(false, Layout) };

    /// <summary>The title, objectives and plane lines on the left page; the money and stock lines and
    /// the original block on the right.</summary>
    public override IReadOnlyList<BoardLine> Captions
    {
        get
        {
            var result = _ending.Result;
            var objectives = ObjectiveLines;
            var planeLines = FlightLines;

            // The left page in the block's hand, or in the tighter one when that runs the plane lines
            // past the page's foot.
            var (font, pitch) = (RowFont, LinePitch);
            if (PlanesTop(objectives, font, pitch) + (planeLines.Count * pitch) > LeftBottom)
            {
                (font, pitch) = (TightFont, TightPitch);
            }

            float top = PlanesTop(objectives, font, pitch);
            var lines = new List<BoardLine>
            {
                CampaignScrapbookPage.TitleLine(string.Create(CultureInfo.InvariantCulture, $"{_state.Name} - {CareerBriefing.Title(_contract.Job)}"), Layout),
                new(string.Join("\n", objectives), LeftX, LeftTop, LeftWidth, font, BoardInk.Row, Italic: true, Leading: pitch),
            };
            for (int i = 0; i < planeLines.Count; i++)
            {
                lines.Add(new BoardLine(planeLines[i], LeftX, top + (i * pitch), LeftWidth, font, BoardInk.Row, Italic: true));
            }

            var money = BillRows;
            // The block's hand, else the tighter one short of the card.
            // ponytail: past fifteen rows even that reaches the card; page them then.
            var (rowFont, rowPitch) = LinesTop + (money.Count * LinePitch) > CardTop ? (TightFont, TightPitch) : (RowFont, LinePitch);
            float y = LinesTop;
            foreach (var (title, value) in money)
            {
                lines.Add(new BoardLine(title, TitleX, y, 0f, rowFont, BoardInk.Row, Italic: true));
                if (value.Length > 0)
                {
                    lines.Add(new BoardLine(value, ValueX, y, 0f, rowFont, BoardInk.Row, Italic: true));
                }

                y += rowPitch;
            }

            lines.AddRange(CampaignScrapbookResults.Rows(_ending.PrimaryMet, (int)(_ending.Elapsed * 1000f), result.GunShots, result.GunHits,
                _outcome.Paid, result.Planes.Sum(p => p.Kills), Layout));
            return lines;
        }
    }

    public override BoardButtonRef Button(int row) => new(row == QueueAllRow ? BoardButton.QueueAllRepairs : BoardButton.Continue);

    public override string RowText(int row) => row == QueueAllRow ? "QUEUE ALL" : "CONTINUE";

    public override string Detail(int row) =>
        row == QueueAllRow ? "Queue every damaged plane for the mechanic"
        : _state.Spoils.Salvage.Count > 0 ? "On to the salvage" : "Back to the chart";

    private static string Money(int amount) => string.Create(CultureInfo.InvariantCulture, $"${amount:N0}");

    private static string Count(int n) => n.ToString(CultureInfo.InvariantCulture);

    private static string Signed(int n) => n.ToString("+0;-0;0", CultureInfo.InvariantCulture);

    private static string FactionName(string? id) => id == null ? "Someone" : Factions.Shipped.Of(id)?.Name ?? id;

    // A goods kind in words: MachineParts reads "Machine parts".
    private static string GoodsWords(GoodsKind kind) =>
        string.Concat(kind.ToString().Select((c, i) => i > 0 && char.IsUpper(c) ? " " + char.ToLowerInvariant(c) : c.ToString()));

    // The y under the objectives in a font and pitch, each objective counted at the rows it wraps to.
    private static float PlanesTop(IReadOnlyList<string> objectives, float font, float pitch)
    {
        int chars = (int)(RowChars * RowFont / font);
        return LeftTop + (objectives.Sum(o => (o.Length + chars - 1) / chars) * pitch) + (pitch / 2f);
    }

    // The flier and what the crash did to them; the captain's skip is told on the left page.
    private static string InjuryLine(CrewInjury injury)
    {
        string who = injury.Member.Role == CrewRole.Captain ? "Captain" : injury.Member.Name;
        return injury.Outcome switch
        {
            InjuryOutcome.Unhurt => who + ": unhurt",
            InjuryOutcome.Killed => who + ": killed",
            InjuryOutcome.Wounded => string.Create(CultureInfo.InvariantCulture, $"{who}: wounded, {injury.Days} day(s)"),
            _ => string.Create(CultureInfo.InvariantCulture, $"{who}: badly hurt, {injury.Days} days"),
        };
    }

    // The contract, its primary, each secondary met and how the sortie ended. Only the met
    // objectives ride the ending, so an unmet secondary is counted by the result alone.
    private IEnumerable<string> Objectives()
    {
        yield return string.Create(CultureInfo.InvariantCulture, $"{CareerBriefing.Title(_contract.Job)} contract, threat {_contract.Threat} of 5.");
        yield return (_ending.PrimaryMet ? "Primary met: " : "Primary not met: ") + CareerBriefing.Objective(CareerBriefing.Primary(_contract.Job)) + ".";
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
            yield return _ending.PrimaryMet ? "The sortie was cut short; what was met is paid." : "The sortie was abandoned, a failure.";
        }

        if (_state.Hands.CaptainDaysToFit > 0)
        {
            yield return "The captain is laid up; no contract until fit.";
        }

        foreach (string line in Events())
        {
            yield return line;
        }
    }

    // C23: what else the sortie met: the double-cross, each rival's ace and its fate, the third parties.
    // Last, the career's end when the collectors took the zeppelin (A8).
    private IEnumerable<string> Events()
    {
        if (_ending.PrimaryMet && ContractModifiers.Roll(_contract, CareerWeather.None, _state.Tunes).DoubleCross)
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
                _ => FactionName(faction) + " sent a support flight.",
            };
        }

        if (_state.Finished)
        {
            yield return "The collectors took the zeppelin. The career is over.";
        }
    }

    // C23: the standing each faction moved, the employer and the target first, then the heat and the fame,
    // signed as the Reputation page shows standing. A sortie moves no third faction's standing.
    private IEnumerable<(string Title, string Value)> StandingRows()
    {
        var moved = _outcome.Standing;
        var sides = new[] { _contract.EmployerFaction, _contract.TargetFaction }.OfType<string>().Where(moved.ContainsKey).ToList();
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

        if (_outcome.Fame != 0)
        {
            yield return ("Fame", Signed(_outcome.Fame));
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
        foreach (var injury in _outcome.Injuries.Where(i => i.Member.Id == report.Pilot))
        {
            yield return "    " + InjuryLine(injury);
            if (injury.SkillLost is { } skill)
            {
                yield return string.Create(CultureInfo.InvariantCulture, $"    {skill} down a point");
            }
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
