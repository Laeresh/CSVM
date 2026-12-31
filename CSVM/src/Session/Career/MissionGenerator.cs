using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Ai;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Generated;
using CSVM.Session.InstantAction;
using Godot;

namespace CSVM.Session.Career;

/// <summary>
/// Turns a contract and a chapter's site catalogue into a <see cref="MissionSpec"/>. Every draw
/// comes from the contract's seed, so one contract always yields one mission. The threat rating
/// becomes an opposition budget in hangar dollars, and enemies are bought against it at their
/// hangar price times a skill factor. A third of the air budget is held back as one reserve wave.
/// Answers null when the catalogue lacks the sites the job needs.
/// </summary>
public static class MissionGenerator
{
    public const string FlakPrefab = "flak_battery";

    /// <summary>The dice stream the ambush is bought on. ⚠ Never <c>"mission"</c>: a draw there moves every later one.</summary>
    public const string AmbushStream = "ambush";

    /// <summary>The dice stream third parties are drawn on, keyed by <see cref="ThirdParty"/>. ⚠ Never
    /// <c>"mission"</c>: a draw there moves every later one.</summary>
    public const string ThirdStream = "third";

    /// <summary>The dice stream an assault's or a raid's escort floor is bought on
    /// (<see cref="ContractTunes.MinHullEscortOverThreat"/>). ⚠ Never <c>"mission"</c>: a draw there moves every later one.</summary>
    public const string HullEscortStream = "hull-escort";

    /// <summary>The dice stream a sortie's pad sizes are drawn on (<see cref="PadsFor"/>). ⚠ Never <c>"mission"</c>: a draw
    /// there moves every later one.</summary>
    public const string PadStream = "pads";

    /// <summary>The dice stream a sortie's settlement is drawn on (<see cref="SettlementFor"/>). ⚠ Never <c>"mission"</c>: a draw
    /// there moves every later one.</summary>
    public const string SettlementStream = "settlements";

    /// <summary>The dice stream a raid's first wave draws its side of the approach on (<see cref="ContractTunes.RaidArcDeg"/>). ⚠ Never
    /// <c>"mission"</c>: a draw there moves every later one.</summary>
    public const string RaidStream = "raid-side";

    /// <summary>The dice stream a strike's further sites are drawn on (<see cref="WithSites"/>). ⚠ Never <c>"mission"</c>: a draw
    /// there moves every later one.</summary>
    public const string SitesStream = "strike-sites";

    /// <summary>The dice stream a patrol's waypoints are drawn on (<see cref="WithWaypoints"/>). ⚠ Never <c>"mission"</c>: a draw
    /// there moves every later one.</summary>
    public const string WaypointsStream = "patrol-checkpoints";

    /// <summary>The dice stream a strike's loose crate is drawn on (<see cref="WithCrate"/>). ⚠ Never <c>"mission"</c>: a draw
    /// there moves every later one.</summary>
    public const string CrateStream = "hook-crate";

    /// <summary>The name of a sortie's own loop (<see cref="WithLoop"/>).</summary>
    public const string LoopNet = "gen_loop";

    /// <summary>The dice stream a co-op duel's guest aces are seeded on, keyed by the guest (<see cref="MissionSpec.GuestAces"/>).
    /// ⚠ Never <c>"mission"</c>: a draw there moves every later one.</summary>
    public const string GuestAceStream = "duel-guest-ace";

    /// <summary>The engine team a rival with a grudge flies on, hostile to the gang and the enemy alike.</summary>
    public const int ThirdTeam = InstantActionRuntime.EnemyTeam + 1;

    /// <summary>How many first checkpoints a recon draws before it gives up on a world (<see cref="ContractTunes.ReconCheckpoints"/>).</summary>
    public const int ReconAttempts = 8;

    /// <summary>The most wingman seats a sortie offers. A co-op guest left without one flies a seat added past it.</summary>
    public const int MaxWingmen = 3;

    /// <summary>The prefab ids a strike places. Phase 1 places supply dumps only: Hawaii ships no
    /// destructible fuel tank, so a fuel depot waits for a chapter that does.</summary>
    public static readonly string[] TargetPrefabs = { "supply_dump" };

    // A strip's line-up: metres between slots on the centre line and from the start end to the rear slot. Planes past the
    // line-up follow from the rear slot this many seconds apart.
    private const float StripSlot = 40f, StripMargin = 20f, StripFollow = 5f;

    /// <summary>
    /// One enemy plane's value before skill: its airframe, the middle engine and the stock armour,
    /// at the decoded hangar prices. Guns are left out, because the stock fit is data the session
    /// reads (<c>CSVM/data/stock_loadouts.json</c>); every airframe's guns cost a few hundred dollars.
    /// </summary>
    public static int PlaneValue(int airframe) =>
        HangarEconomy.Airframes[airframe].Cost
        + HangarEconomy.EngineLine(airframe, 1).Cost
        + (HangarEconomy.StockArmourUnits[airframe] * HangarEconomy.ArmourUnitCost);

    /// <summary>The flat base pad sizes <paramref name="contract"/>'s sortie asks a generated world for (PLAN-generated-biomes
    /// C15). A strike asks one or two of different sizes, a ground defence one small or medium. Every other job asks none: no
    /// ground target stands in it. A catalogue with no pads (a chapter's world) flies the request as it flew before.</summary>
    public static IReadOnlyList<GeneratedWorld.PadSize> PadsFor(Contract contract)
    {
        ArgumentNullException.ThrowIfNull(contract);
        var dice = CareerDice.For(contract.Seed, PadStream);
        int first = dice.Range(0, 0, 2);
        return contract.Job switch
        {
            JobType.Strike => dice.Range(1, 0, 1) == 0
                ? new[] { (GeneratedWorld.PadSize)first }
                : new[] { (GeneratedWorld.PadSize)first, (GeneratedWorld.PadSize)((first + 1 + dice.Range(2, 0, 1)) % 3) },
            JobType.GroundDefence => new[] { (GeneratedWorld.PadSize)dice.Range(3, 0, 1) },
            _ => Array.Empty<GeneratedWorld.PadSize>(),
        };
    }

    /// <summary>The settlement <paramref name="contract"/>'s sortie names on <paramref name="catalogue"/>, null for the pads or the
    /// ground as before. A strike draws a pirate base, a town, a rail's or a trestle's works or neither, each offered kind as likely. A
    /// ground defence draws a town or neither. Either job about a set piece names that piece's works instead, which no other draws.
    /// Every other job, and a catalogue with no settlement (every chapter), names none.</summary>
    public static SettlementSite? SettlementFor(Contract contract, SiteCatalogue catalogue)
    {
        ArgumentNullException.ThrowIfNull(contract);
        ArgumentNullException.ThrowIfNull(catalogue);
        string[] wanted = contract.Job switch
        {
            JobType.Strike => new[] { GeneratedSettlements.Base, GeneratedSettlements.Town, GeneratedSettlements.Works },
            JobType.GroundDefence => new[] { GeneratedSettlements.Town },
            _ => Array.Empty<string>(),
        };
        // A job about a set piece names its works and draws nothing.
        if (wanted.Length > 0 && contract.Generated?.Piece is { } piece
            && catalogue.Settlements.Where(s => s.Kind == GeneratedSites.KindOf(piece)).Select(s => (SettlementSite?)s).FirstOrDefault() is { } works)
        {
            return works;
        }

        var kinds = wanted.Where(k => catalogue.Settlements.Any(s => s.Kind == k)).ToList();
        if (kinds.Count == 0)
        {
            return null;
        }

        var dice = CareerDice.For(contract.Seed, SettlementStream);
        int kind = dice.Range(0, 0, kinds.Count);
        if (kind == kinds.Count)
        {
            return null;
        }

        var offered = catalogue.Settlements.Where(s => s.Kind == kinds[kind]).ToList();
        return offered[dice.Range(1, 0, offered.Count - 1)];
    }

    /// <summary>Whether a job at <paramref name="site"/> takes its own models as the targets: at a pirate base, a rail's or
    /// a trestle's works, or a set piece.</summary>
    public static bool OwnTargets(SettlementSite? site) =>
        site?.Kind is GeneratedSettlements.Base or GeneratedSettlements.Works || GeneratedSites.PieceOf(site?.Kind) != null;

    /// <summary>The yaw in degrees that noses an aircraft at <paramref name="from"/> toward
    /// <paramref name="to"/>, in the spawn convention: yaw 0 faces -Z.</summary>
    public static float HeadingTo(Vector3 from, Vector3 to) =>
        Mathf.RadToDeg(MathF.Atan2(from.X - to.X, from.Z - to.Z));

    /// <summary>B12: where a smuggling run on <paramref name="catalogue"/> may end, each at its flying height: its pirate bases.</summary>
    public static IReadOnlyList<Vector3> Hideouts(SiteCatalogue catalogue)
    {
        ArgumentNullException.ThrowIfNull(catalogue);
        // ponytail: a pirate base's middle stands in for a landing strip; a hideout's strip (GeneratedCamps.Strip) is not offered here yet.
        return catalogue.Settlements.Where(s => s.Kind == GeneratedSettlements.Base).Select(s => s.Position with { Y = s.Altitude }).ToList();
    }

    /// <summary>B12: a smuggling run's seconds: its route on the ground plane from the launch through every waypoint at
    /// <see cref="ContractTunes.SmuggleCruise"/>, plus <see cref="ContractTunes.SmuggleSlack"/>. A near sortie launches from the moored hull.</summary>
    public static float SmuggleClock(MissionSpec spec, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(tunes);
        float length = 0f;
        var from = spec.Zeppelin?.Position ?? spec.PlayerStart;
        for (int i = 0; i < spec.Waypoints.Count; i++)
        {
            length += Flat(spec.Waypoints[i] - from).Length();
            from = spec.Waypoints[i];
        }

        return (length / tunes.Contracts.SmuggleCruise) + tunes.Contracts.SmuggleSlack;
    }

    /// <summary>The spec for <paramref name="contract"/>, or null when the catalogue cannot host it. A bounty's or a
    /// duel's ace is <paramref name="ace"/>, a rival's roster ace (B12), else rolled and named from <paramref name="aces"/>.
    /// A duel flies no wingmen, but each of its co-op <paramref name="guests"/> meets an ace of its own. Any other contract
    /// that is neither unique nor a scenario buys its opposition from a budget half as large again per guest.
    /// A base defence's attackers are <paramref name="defence"/>'s; a hunt's law ace is <paramref name="ace"/> (B15). A <paramref name="scenario"/>
    /// of the contract's job flies over the spec (<see cref="ScenarioMission.Fly"/>), else the contract's preset does.</summary>
    public static MissionSpec? Generate(Contract contract, SiteCatalogue catalogue, int wingmen, CareerTunes? tunes = null, AceNames? aces = null, RolledAce? ace = null,
        DefenceKind defence = DefenceKind.Ambush, Scenario? scenario = null, int guests = 0)
    {
        tunes ??= CareerTunes.Default;
        if (scenario != null && scenario.Job != contract.Job)
        {
            throw new ArgumentException($"scenario {scenario.Name} flies a {scenario.Job}, its contract a {contract.Job}", nameof(scenario));
        }

        // Guest and host derive it from the same launch spec, so both generate the same opposition.
        if (guests > 0 && !contract.Unique && scenario == null && contract.Job != JobType.Duel)
        {
            tunes = tunes with { Contracts = tunes.Contracts with { BudgetPerSkull = tunes.Contracts.BudgetPerSkull * (2 + guests) / 2 } };
        }

        var draw = new Draws(CareerDice.For(contract.Seed, "mission"));
        if (contract.Event is EventSortieKind.PilotDuel or EventSortieKind.Mutiny)
        {
            return Rebels(contract, catalogue, wingmen, tunes, draw);
        }

        return (contract.Job switch
        {
            JobType.Patrol or JobType.Exhibition => Patrol(contract, catalogue, wingmen, tunes, draw),
            JobType.Defence => Defence(contract, catalogue, wingmen, tunes, draw, defence, ace),
            JobType.Bounty => Bounty(contract, catalogue, wingmen, tunes, draw, ace ?? RolledAce.Roll(contract, aces ?? AceNames.None, tunes)),
            JobType.Duel => Duel(contract, catalogue, guests, tunes, draw, ace ?? RolledAce.Roll(contract, aces ?? AceNames.None, tunes), aces ?? AceNames.None),
            JobType.ClientDefence => ClientDefence(contract, catalogue, wingmen, tunes, draw),
            JobType.ZeppelinAssault => catalogue.Assault is { } target
                ? Escorted(contract, target, wingmen, tunes, draw, new(ObjectiveKind.DestroyZeppelin, true), new(ObjectiveKind.DestroyCannons, false))
                : null,
            JobType.CargoRaid => catalogue.Cargo is { } transport
                ? Escorted(contract, transport, wingmen, tunes, draw, new MissionObjective(ObjectiveKind.CaptureCargo, true))
                : null,
            // B14: the client defence's raid on the client's hull, which flies its route; keeping it alive is the one primary.
            JobType.Escort => catalogue.Client is { } client
                ? Raid(contract, client.Position, wingmen, tunes, draw) with { Client = client, Objectives = new[] { new MissionObjective(ObjectiveKind.EscortHull, true) } }
                : null,
            JobType.GroundDefence => GroundDefence(contract, catalogue, wingmen, tunes, draw),
            JobType.Recon => Recon(contract, catalogue, wingmen, tunes, draw),
            JobType.Smuggling => Smuggling(contract, catalogue, wingmen, tunes, draw),
            JobType.AirRace => null,
            JobType.Rescue => Rescue(contract, catalogue, wingmen, tunes, draw),
            JobType.TrainDefence => TrainDefence(contract, catalogue, wingmen, tunes, draw),
            JobType.TrainAttack => TrainAttack(contract, catalogue, wingmen, tunes, draw),
            _ => Strike(contract, catalogue, wingmen, tunes, draw),
        }) is { } spec ? Cleared(Named((scenario != null ? ScenarioMission.Fly(spec, scenario, tunes, catalogue) : UniqueContracts.Fly(spec, contract, tunes, catalogue)) with { Event = contract.Event, Preset = contract.Preset, Scenario = scenario ?? UniqueContracts.ScenarioOf(contract) })) : null;

        MissionSpec Named(MissionSpec flown) => flown with
        {
            ClientName = flown.Client == null ? null : ShipNames.Shipped.Of(contract, enemy: false, flown.Scenario?.AllyZeppelin?.Name),
            EnemyZeppelinName = flown.EnemyZeppelin == null ? null : ShipNames.Shipped.Of(contract, enemy: true, flown.Scenario?.EnemyZeppelin?.Name),
        };

        // A placed scenario moves the start, so the flown spec's launch is the one cleared.
        MissionSpec Cleared(MissionSpec flown) => ClearSpawns(flown, flown.PlayerStart, flown.PlayerHeadingDeg, tunes);
    }

    /// <summary><paramref name="spec"/> with every first-wave enemy, the planes live at the start, moved clear of a launch at
    /// <paramref name="launch"/> nosed at <paramref name="headingDeg"/>. A raid's (<see cref="IsRaid"/>) is first moved out along
    /// its bearing from the centre until it reaches the centre <see cref="ContractTunes.RaidHeadStartSeconds"/> after the gang could.
    /// Then any enemy inside <see cref="ContractTunes.SpawnClearance"/> of the launch steps away from it until clear, nosed at the centre,
    /// except a guard on the target's <see cref="CareerTunes.DefenderRing"/>.
    /// So does one in the tail cone (<see cref="ContractTunes.TailConeDeg"/> within <see cref="ContractTunes.TailConeDistance"/>). A duel's and a rebel's head-on layouts stand as placed. Draws nothing.</summary>
    public static MissionSpec ClearSpawns(MissionSpec spec, Vector3 launch, float headingDeg, CareerTunes? tunes = null)
    {
        ArgumentNullException.ThrowIfNull(spec);
        tunes ??= CareerTunes.Default;
        if (spec.Job == JobType.Duel)
        {
            return spec;
        }

        float h = Mathf.DegToRad(headingDeg);
        var forward = new Vector3(-MathF.Sin(h), 0f, -MathF.Cos(h));
        float cone = MathF.Cos(Mathf.DegToRad(tunes.Contracts.TailConeDeg));
        float head = spec.Job == JobType.GroundDefence ? tunes.Contracts.GroundDefenceHeadStartSeconds : tunes.Contracts.RaidHeadStartSeconds;
        float lead = Flat(launch - spec.Centre).Length() + (head * tunes.Contracts.CruiseSpeed);
        bool raid = IsRaid(spec.Job);
        // A waypoint patrol's group on a later leg is not live at the start, and a recon's net sleeps.
        return spec with { Enemies = spec.Enemies.Select(e => e.Wave != EnemyWave.Initial || e.Rebel >= 0 || e.Leg > 0 || e.Net >= 0 ? e : Clear(e)).ToList() };

        EnemyFlight Clear(EnemyFlight e)
        {
            var at = e.Position;
            var outward = Flat(at - spec.Centre);
            if (raid && outward.Length() < lead && outward.LengthSquared() > 1f)
            {
                at = new Vector3(spec.Centre.X, at.Y, spec.Centre.Z) + (outward.Normalized() * lead);
            }

            // A guard on the target's ring may stand near the launch, never behind it.
            bool guard = !raid && Flat(e.Position - spec.Centre).Length() <= tunes.DefenderRing + 1f;
            if (guard && Blocked(at, guard) && SlideOnRing(e) is { } slid)
            {
                return slid;
            }

            // 100 m steps directly away from the launch: out of the bubble, and out of the tail cone past its reach.
            for (int step = 0; step < 200 && Blocked(at, guard); step++)
            {
                var away = Flat(at - launch);
                at += (away.LengthSquared() > 1f ? away.Normalized() : forward) * 100f;
            }

            return at == e.Position ? e : e with { Position = at, HeadingDeg = HeadingTo(at, spec.Centre) };
        }

        // A guard in the tail cone moves round its ring, 10 degrees a step either way, to the nearest clear slot.
        EnemyFlight? SlideOnRing(EnemyFlight e)
        {
            var off = Flat(e.Position - spec.Centre);
            for (int step = 1; step <= 18; step++)
            {
                foreach (int sign in new[] { 1, -1 })
                {
                    var turned = off.Rotated(Vector3.Up, Mathf.DegToRad(10f * step * sign));
                    var at = new Vector3(spec.Centre.X + turned.X, e.Position.Y, spec.Centre.Z + turned.Z);
                    if (!Blocked(at, guard: true))
                    {
                        return e with { Position = at, HeadingDeg = Mathf.RadToDeg(MathF.Atan2(turned.X, turned.Z)) + 90f };
                    }
                }
            }

            return null;
        }

        bool Blocked(Vector3 at, bool guard)
        {
            var off = Flat(at - launch);
            float d = off.Length();
            return (!guard && d < tunes.Contracts.SpawnClearance) || (d < tunes.Contracts.TailConeDistance && -off.Dot(forward) > d * cone);
        }
    }

    /// <summary>Whether <paramref name="job"/> flies <see cref="Raid"/>: raiders flying in on a centre the gang defends.</summary>
    public static bool IsRaid(JobType job) => job is JobType.Defence or JobType.ClientDefence or JobType.Escort or JobType.GroundDefence or JobType.Rescue or JobType.TrainDefence;

    /// <summary><paramref name="spec"/> with the studio's camera plane (B16) in <see cref="MissionSpec.ThirdParties"/>: a
    /// <see cref="ContractTunes.CameraPlaneAirframe"/> on the gang's team from the start. It waits 300 m behind the flight's start, <paramref name="aside"/> metres aside.</summary>
    public static MissionSpec WithCameraPlane(MissionSpec spec, CareerTunes? tunes = null, float aside = 200f)
    {
        ArgumentNullException.ThrowIfNull(spec);
        tunes ??= CareerTunes.Default;
        var back = new Vector3(spec.PlayerStart.X - spec.Centre.X, 0f, spec.PlayerStart.Z - spec.Centre.Z).Normalized();
        var at = spec.PlayerStart + (back * 300f) + (new Vector3(-back.Z, 0f, back.X) * aside);
        var camera = new EnemyFlight(tunes.Contracts.CameraPlaneAirframe, SkillTier.Rookie, at, HeadingTo(at, spec.Centre), null, EnemyWave.Third, 0,
            Team: AimAssist.PlayerTeam, Camera: true);
        return spec with { ThirdParties = spec.ThirdParties.Append(camera).ToList() };
    }

    /// <summary><paramref name="spec"/> with the contract's rolled ambush (B17) appended as an
    /// <see cref="EnemyWave.Ambush"/> wave of at least one plane. It is bought on top of the budget:
    /// the <see cref="ContractTunes.AmbushThreatShift"/> skulls a revealed ambush adds to the threat. It
    /// waits at the flight's start, <see cref="ContractTunes.AmbushHeight"/> above it. Its draws are its
    /// own stream's, so every other enemy stays as generated. Its planes are <paramref name="target"/>'s.</summary>
    public static MissionSpec WithAmbush(MissionSpec spec, CareerTunes? tunes = null, string? target = null)
    {
        ArgumentNullException.ThrowIfNull(spec);
        tunes ??= CareerTunes.Default;
        int money = tunes.Contracts.AmbushThreatShift * tunes.Contracts.BudgetPerSkull;
        var bought = new List<(int Airframe, SkillTier Skill, int Value, EnemyWave Wave)>();
        Buy(bought, money, EnemyWave.Ambush, alwaysOne: true, spec.Threat, EnemyAirframes(target, spec.Threat, tunes), tunes,
            new Draws(CareerDice.For(spec.Seed, AmbushStream)));
        var back = new Vector3(spec.PlayerStart.X - spec.Centre.X, 0f, spec.PlayerStart.Z - spec.Centre.Z).Normalized();
        var ambush = bought.Select((b, i) =>
        {
            // Abreast across the line to the centre, 200 m apart, as a raid's first wave.
            var at = spec.PlayerStart + new Vector3(-back.Z, 0f, back.X) * (200f * i);
            at.Y = Mathf.Max(spec.PlayerStart.Y, spec.Centre.Y) + tunes.Contracts.AmbushHeight;
            return new EnemyFlight(b.Airframe, b.Skill, at, HeadingTo(at, spec.Centre), null, EnemyWave.Ambush, b.Value);
        }).ToList();
        return spec with
        {
            Enemies = spec.Enemies.Concat(ambush).ToList(),
            Budget = spec.Budget + money,
            Spent = spec.Spent + ambush.Sum(e => e.Value),
        };
    }

    /// <summary><paramref name="spec"/>, a strike with a supply dump, leaving a loose crate to hook at <see cref="ContractTunes.CrateChance"/>: an
    /// <see cref="ObjectiveKind.HookCrate"/> secondary (D31). The launch places the crate by its first dump. It draws on
    /// <see cref="CrateStream"/> alone, so a strike it does not roll, and every other job, is returned as the same spec.</summary>
    public static MissionSpec WithCrate(MissionSpec spec, CareerTunes? tunes = null)
    {
        ArgumentNullException.ThrowIfNull(spec);
        tunes ??= CareerTunes.Default;
        return spec.Job != JobType.Strike || spec.Event != null || spec.Settlement != null || !spec.Targets.Any(t => t.Prefab != FlakPrefab)
            || new Draws(CareerDice.For(spec.Seed, CrateStream)).Unit() >= tunes.Contracts.CrateChance
            ? spec
            : spec with { Objectives = spec.Objectives.Append(new MissionObjective(ObjectiveKind.HookCrate, false)).ToList() };
    }

    /// <summary><paramref name="spec"/>, a strike, naming <see cref="ContractTunes.StrikeSites"/> sites at <see cref="ContractTunes.MultiSiteChance"/>, each
    /// its own primary. A further site is a cluster of <paramref name="catalogue"/>'s ground, spaced and reached as the tunes say, clear of the launch.
    /// The flak and first wave already bought are shared over the sites, so the budget stands. It draws on <see cref="SitesStream"/> alone.
    /// A strike on a generated base or town, or whose ground offers no further site, keeps its one.</summary>
    public static MissionSpec WithSites(MissionSpec spec, SiteCatalogue catalogue, CareerTunes? tunes = null)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(catalogue);
        tunes ??= CareerTunes.Default;
        var draw = new Draws(CareerDice.For(spec.Seed, SitesStream));
        if (spec.Job != JobType.Strike || spec.Event != null || spec.Settlement != null || draw.Unit() >= tunes.Contracts.MultiSiteChance)
        {
            return spec;
        }

        int wanted = draw.Range(tunes.Contracts.StrikeSites.Min, tunes.Contracts.StrikeSites.Max);
        var first = new Vector2(spec.Centre.X, spec.Centre.Z);
        var launch = new Vector2(spec.PlayerStart.X, spec.PlayerStart.Z);
        float h = Mathf.DegToRad(spec.PlayerHeadingDeg);
        var forward = new Vector2(-MathF.Sin(h), -MathF.Cos(h));
        float cone = MathF.Cos(Mathf.DegToRad(tunes.Contracts.TailConeDeg));
        var taken = spec.Targets.Where(t => t.Prefab != FlakPrefab).Select(t => new Vector2(t.X, t.Z)).Append(first).ToList();
        var sites = new List<(List<GroundCandidate> Cluster, Vector3 Centre)>();
        while (sites.Count + 1 < wanted && catalogue.GroundCandidates.Where(Free).ToList() is { Count: > 0 } open)
        {
            var anchor = open[draw.Range(0, open.Count - 1)];
            var cluster = open.Where(c => At(c).DistanceTo(At(anchor)) <= tunes.Contracts.StrikeRadius).OrderBy(c => At(c).DistanceSquaredTo(At(anchor)))
                .Take(draw.Range(tunes.Contracts.MinStrikeTargets, tunes.Contracts.MaxStrikeTargets)).ToList();
            sites.Add((cluster, new Vector3(cluster.Average(c => c.X), cluster.Average(c => c.Altitude), cluster.Average(c => c.Z))));
            taken.AddRange(cluster.Select(At));
        }

        if (sites.Count == 0)
        {
            return spec;
        }

        // Flak and first wave in their bought order: the first site keeps the leading share, each further site the next.
        int n = sites.Count + 1;
        int Share(int total, int site) => (total / n) + (site < total % n ? 1 : 0);
        var flak = spec.Targets.Where(t => t.Prefab == FlakPrefab).ToList();
        var targets = spec.Targets.Where(t => t.Prefab != FlakPrefab).Concat(flak.Take(Share(flak.Count, 0))).ToList();
        var enemies = spec.Enemies.ToList();
        var guarding = Enumerable.Range(0, enemies.Count).Where(i => enemies[i].Wave == EnemyWave.Initial).ToList();
        int initial = guarding.Count;
        int nextFlak = Share(flak.Count, 0), nextPlane = Share(initial, 0);
        for (int k = 1; k < n; k++)
        {
            var (cluster, centre) = sites[k - 1];
            targets.AddRange(cluster.Select(c => new TargetPlacement(TargetPrefabs[draw.Range(0, TargetPrefabs.Length - 1)], c.X, c.Z, 0, k)));
            for (int i = 0; i < Share(flak.Count, k); i++)
            {
                var t = cluster[i % cluster.Count];
                float side = (float)(draw.Unit() * Math.Tau);
                targets.Add(new TargetPlacement(FlakPrefab, t.X + (200f * MathF.Sin(side)), t.Z + (200f * MathF.Cos(side)), flak[nextFlak++].Value, k));
            }

            // The guards a site takes ring it as the first site's ring its centre.
            int guards = Share(initial, k);
            for (int j = 0; j < guards; j++)
            {
                int index = guarding[nextPlane++];
                float angle = (float)(Math.Tau * j / guards);
                var at = centre + new Vector3(tunes.DefenderRing * MathF.Sin(angle), 0f, tunes.DefenderRing * MathF.Cos(angle));
                at.Y = Mathf.Max(centre.Y, tunes.MinStartAltitude);
                enemies[index] = enemies[index] with { Position = at, HeadingDeg = Mathf.RadToDeg(angle) + 90f };
            }
        }

        var objectives = spec.Objectives.SelectMany(o => o.Kind == ObjectiveKind.DestroyTargets ? Enumerable.Range(0, n).Select(k => o with { Site = k }) : new[] { o }).ToList();
        return ClearSpawns(spec with { Targets = targets, Enemies = enemies, Objectives = objectives }, spec.PlayerStart, spec.PlayerHeadingDeg, tunes);

        static Vector2 At(GroundCandidate c) => new(c.X, c.Z);

        // Within reach of the first site, spaced from every site so far, and out of the launch's bubble and tail cone.
        bool Free(GroundCandidate c)
        {
            var p = At(c);
            var off = p - launch;
            float d = off.Length();
            return p.DistanceTo(first) <= tunes.Contracts.SiteReach && d >= tunes.Contracts.SpawnClearance && !(d < tunes.Contracts.TailConeDistance && -off.Dot(forward) > d * cone)
                && taken.All(t => p.DistanceTo(t) >= tunes.Contracts.SiteSpacing);
        }
    }

    /// <summary><paramref name="spec"/>, a strike, ground defence, patrol or escort, with a loop of its own round its centre from
    /// <paramref name="catalogue"/>'s <see cref="SiteCatalogue.Loop"/>, joined to the nearest route. Its first wave flies the
    /// loop: an escort's raiders keep their head start, the others start on its ring. A waypoint patrol, an event sortie, a
    /// patrol on a landmark's circuit and a chapter's world keep their spec. Draws nothing.</summary>
    public static MissionSpec WithLoop(MissionSpec spec, SiteCatalogue catalogue, CareerTunes? tunes = null)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(catalogue);
        tunes ??= CareerTunes.Default;
        if (catalogue.Loop is not { } build || spec.Event != null || spec.Waypoints.Count > 0
            || spec.Job is not (JobType.Strike or JobType.GroundDefence or JobType.Patrol or JobType.Escort)
            || (spec.Route != null && catalogue.Landmarks.Any(l => l.Route == spec.Route)) || build(spec.Centre, LoopNet) is not { } loop)
        {
            return spec;
        }

        int k = 0;
        var enemies = spec.Enemies.Select(e =>
        {
            if (e.Wave != EnemyWave.Initial || e.Leg >= 0 || e.Net >= 0 || e.Rebel >= 0 || e.TakeOff != null)
            {
                return e;
            }

            if (spec.Job == JobType.Escort)
            {
                return e with { Route = loop.Net };
            }

            // The ring's points lead the loop, so the wave spreads round it.
            var (p, next) = (loop.Points[k % loop.Points.Count], loop.Points[(k + 1) % loop.Points.Count]);
            k++;
            var at = p with { Y = Mathf.Max(p.Y, tunes.MinStartAltitude) };
            return e with { Position = at, HeadingDeg = HeadingTo(at, next), Route = loop.Net };
        }).ToList();
        var looped = spec with { Loop = loop, Route = spec.Job == JobType.Patrol ? loop.Net : spec.Route, Enemies = enemies };
        return spec.Job == JobType.Escort ? looped : ClearSpawns(looped, spec.PlayerStart, spec.PlayerHeadingDeg, tunes);
    }

    /// <summary><paramref name="spec"/>, a patrol, flown along <see cref="ContractTunes.PatrolWaypoints"/> waypoints at <see cref="ContractTunes.WaypointPatrolChance"/>,
    /// each its own primary before the first wave's. A waypoint is a point of <paramref name="catalogue"/>'s routes a <see cref="ContractTunes.PatrolLeg"/>
    /// on from the last along the lanes (<see cref="SiteCatalogue.Follows"/>), the first ahead of the launch. None lies near its tail. The first wave already bought is shared over the legs, so
    /// the budget stands. It draws on <see cref="WaypointsStream"/> alone. A patrol past a set piece, or one whose routes offer too few such points, keeps its spec.</summary>
    public static MissionSpec WithWaypoints(MissionSpec spec, SiteCatalogue catalogue, CareerTunes? tunes = null)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(catalogue);
        tunes ??= CareerTunes.Default;
        var draw = new Draws(CareerDice.For(spec.Seed, WaypointsStream));
        if (spec.Job != JobType.Patrol || spec.Event != null || spec.Place != null || draw.Unit() >= tunes.Contracts.WaypointPatrolChance)
        {
            return spec;
        }

        int wanted = draw.Range(tunes.Contracts.PatrolWaypoints.Min, tunes.Contracts.PatrolWaypoints.Max);
        var launch = At(spec.PlayerStart);
        float h = Mathf.DegToRad(spec.PlayerHeadingDeg);
        var forward = new Vector2(-MathF.Sin(h), -MathF.Cos(h));
        float cone = MathF.Cos(Mathf.DegToRad(tunes.Contracts.TailConeDeg));
        var points = catalogue.Routes.SelectMany(r => r.Points).Distinct().ToList();
        var route = new List<Vector3>();
        // Legs held to the lanes can run into a valley's end, so such a route is drawn again from its first, a few times.
        for (int attempt = 0; attempt < (catalogue.LegReach == null ? 1 : ReconAttempts) && route.Count < tunes.Contracts.PatrolWaypoints.Min; attempt++)
        {
            route.Clear();
            while (route.Count < wanted && points.Where(Next).ToList() is { Count: > 0 } open)
            {
                var p = open[draw.Range(0, open.Count - 1)];
                route.Add(p with { Y = Mathf.Max(p.Y, tunes.MinStartAltitude) });
            }
        }

        if (route.Count < tunes.Contracts.PatrolWaypoints.Min)
        {
            return spec;
        }

        var enemies = OnLegs(spec.Enemies, spec.PlayerStart, route, tunes);
        var objectives = Enumerable.Range(0, route.Count).Select(k => new MissionObjective(ObjectiveKind.ReachWaypoint, true, Site: k)).Concat(spec.Objectives).ToList();
        return ClearSpawns(spec with { Waypoints = route, Enemies = enemies, Objectives = objectives }, spec.PlayerStart, spec.PlayerHeadingDeg, tunes);

        static Vector2 At(Vector3 p) => new(p.X, p.Z);

        // A leg's length on from the last waypoint, spaced from every earlier one, out of the launch's bubble and tail cone. The first lies ahead.
        bool Next(Vector3 p)
        {
            var off = At(p) - launch;
            float d = off.Length(), leg = At(p).DistanceTo(route.Count > 0 ? At(route[^1]) : launch);
            return leg >= tunes.Contracts.PatrolLeg.Min && leg <= tunes.Contracts.PatrolLeg.Max && d >= tunes.Contracts.SpawnClearance && (route.Count > 0 || off.Dot(forward) > 0f)
                && !(d < tunes.Contracts.TailConeDistance && -off.Dot(forward) > d * cone) && route.All(w => At(w).DistanceTo(At(p)) >= tunes.Contracts.PatrolLeg.Min)
                && (route.Count == 0 || catalogue.Follows(route[^1], p));
        }
    }

    /// <summary><paramref name="spec"/> with <paramref name="contract"/>'s third parties (living-sky B11 and decision 6) in
    /// <see cref="MissionSpec.ThirdParties"/>. Bounty hunters come from heat <see cref="Heat.HuntersLine"/> unless <paramref name="huntersQuiet"/>, and hunters after
    /// a pirate gang target at a chance from a <paramref name="fame"/>. A <paramref name="rival"/> of the region comes at its
    /// <paramref name="grudge"/>, led by its <paramref name="rivalAce"/> (B12), and the employer's support where the contract
    /// carries it. The target gang's <paramref name="ally"/> comes at <see cref="ContractTunes.AllyJoinChance"/>, and as the
    /// region's rival it flies as the ally. A duel, a base defence, a mutiny and a unique contract take none.</summary>
    public static MissionSpec WithThirdParties(MissionSpec spec, Contract contract, int heat = 0, string? rival = null, int grudge = 0, int fame = 0,
        CareerTunes? tunes = null, RolledAce? rivalAce = null, bool huntersQuiet = false, string? ally = null)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(contract);
        tunes ??= CareerTunes.Default;
        if (spec.Job is JobType.Duel or JobType.Defence || contract.Event == EventSortieKind.Mutiny || contract.Unique)
        {
            return spec;
        }

        var back = new Vector3(spec.PlayerStart.X - spec.Centre.X, 0f, spec.PlayerStart.Z - spec.Centre.Z).Normalized();
        var side = new Vector3(-back.Z, 0f, back.X);
        var flights = new List<EnemyFlight>();
        double hunters = heat < Heat.HuntersLine || huntersQuiet ? 0.0
            : tunes.Contracts.HunterChanceAtLine + ((tunes.Contracts.HunterChanceAtMax - tunes.Contracts.HunterChanceAtLine) * (heat - Heat.HuntersLine) / (Heat.Max - Heat.HuntersLine));
        // The hunters follow the flight in; the pirate hunters come from the far side, the rival across the line.
        Party(ThirdParty.Hunters, hunters, null, InstantActionRuntime.EnemyTeam, spec.PlayerStart + (back * tunes.Contracts.HunterDistance));
        bool gangTarget = Factions.Shipped.IsGang(contract.TargetFaction);
        Party(ThirdParty.PirateHunters, gangTarget && fame >= tunes.Contracts.PirateHunterFame ? tunes.Contracts.PirateHunterChance : 0.0,
            null, AimAssist.PlayerTeam, spec.Centre - (back * tunes.Contracts.StartDistance));
        Party(ThirdParty.Rival, rival != null && rival != contract.TargetFaction && rival != ally && grudge >= tunes.RivalGrudgeLine ? (double)grudge / Rival.MaxGrudge : 0.0,
            rival, ThirdTeam, spec.Centre + (side * tunes.Contracts.StartDistance));
        // Support joins 300 m behind the flight's start, so it forms up on the captain.
        Party(ThirdParty.Support, contract.Support && contract.EmployerFaction != null ? 1.0 : 0.0, contract.EmployerFaction, AimAssist.PlayerTeam,
            spec.PlayerStart + (back * 300f));
        // The ally comes in behind its friend's ground, past where the pirate hunters start.
        Party(ThirdParty.Ally, ally != null && ally != contract.TargetFaction ? tunes.Contracts.AllyJoinChance : 0.0, ally, InstantActionRuntime.EnemyTeam,
            spec.Centre - (back * tunes.Contracts.AllyDistance));
        return flights.Count == 0 ? spec : spec with { ThirdParties = spec.ThirdParties.Concat(flights).ToList(), RivalAce = flights.Any(f => f.Ace) ? rivalAce : null };

        // One party on its own key: the chance first, then a hunter's security company, then its planes.
        void Party(ThirdParty kind, double chance, string? faction, int team, Vector3 from)
        {
            var draw = new Draws(CareerDice.For(spec.Seed, ThirdStream, (int)kind));
            if (chance <= 0.0 || draw.Unit() >= chance)
            {
                return;
            }

            if (kind is ThirdParty.Hunters or ThirdParty.PirateHunters)
            {
                var companies = Factions.Shipped.All.Where(f => f.Kind == FactionKind.SecurityCompany && f.Id != contract.EmployerFaction && f.Id != contract.TargetFaction).ToList();
                faction = companies.Count == 0 ? null : companies[draw.Range(0, companies.Count - 1)].Id;
            }

            var bought = new List<(int Airframe, SkillTier Skill, int Value, EnemyWave Wave)>();
            int money = (int)(spec.Threat * tunes.Contracts.BudgetPerSkull * tunes.Contracts.ThirdBudgetShares[(int)kind]);
            Buy(bought, money, EnemyWave.Third, alwaysOne: true, spec.Threat, EnemyAirframes(faction, spec.Threat, tunes), tunes, draw);
            var line = new Vector3(spec.Centre.X - from.X, 0f, spec.Centre.Z - from.Z).Normalized();
            var across = new Vector3(-line.Z, 0f, line.X);
            for (int i = 0; i < bought.Count; i++)
            {
                // Abreast across the line to the centre, 200 m apart, as a raid's first wave. A rival's ace flies in the first plane's place.
                // Hunters fan out evenly on HunterArcDeg either side of the flight's tail, HunterDistance from its start.
                var at = from + (across * (200f * i));
                if (kind == ThirdParty.Hunters)
                {
                    float fan = bought.Count == 1 ? 0f : Mathf.DegToRad(tunes.Contracts.HunterArcDeg) * ((2f * i / (bought.Count - 1)) - 1f);
                    float tail = MathF.Atan2(back.X, back.Z) + fan;
                    at = spec.PlayerStart + (new Vector3(MathF.Sin(tail), 0f, MathF.Cos(tail)) * tunes.Contracts.HunterDistance);
                }

                at.Y = spec.PlayerStart.Y;
                bool lead = i == 0 && kind == ThirdParty.Rival && rivalAce != null;
                var (airframe, skill, value) = lead ? (rivalAce!.Airframe, SkillTier.Ace, rivalAce.Value) : (bought[i].Airframe, bought[i].Skill, bought[i].Value);
                flights.Add(new EnemyFlight(airframe, skill, at, HeadingTo(at, spec.Centre), null, EnemyWave.Third, value,
                    Ace: lead, Team: team, Faction: faction, Arrives: tunes.Contracts.ThirdArrivalSeconds[(int)kind], Party: kind));
            }
        }
    }

    /// <summary><paramref name="spec"/> with the employer's double-cross flight (living-sky B13 and decision 9) in
    /// <see cref="MissionSpec.ThirdParties"/>: <paramref name="employer"/>'s planes on the enemy team, in
    /// <see cref="EnemyWave.DoubleCross"/>. They are bought from <see cref="ContractTunes.DoubleCrossBudgetShare"/> of the
    /// budget on <see cref="ContractModifiers.CrossStream"/>. They wait across the centre from where a rival comes.</summary>
    public static MissionSpec WithDoubleCross(MissionSpec spec, string? employer, CareerTunes? tunes = null)
    {
        ArgumentNullException.ThrowIfNull(spec);
        tunes ??= CareerTunes.Default;
        var bought = new List<(int Airframe, SkillTier Skill, int Value, EnemyWave Wave)>();
        int money = (int)(spec.Threat * tunes.Contracts.BudgetPerSkull * tunes.Contracts.DoubleCrossBudgetShare);
        Buy(bought, money, EnemyWave.DoubleCross, alwaysOne: true, spec.Threat, EnemyAirframes(employer, spec.Threat, tunes), tunes,
            new Draws(CareerDice.For(spec.Seed, ContractModifiers.CrossStream, 1)));
        var back = new Vector3(spec.PlayerStart.X - spec.Centre.X, 0f, spec.PlayerStart.Z - spec.Centre.Z).Normalized();
        var from = spec.Centre - (new Vector3(-back.Z, 0f, back.X) * tunes.Contracts.StartDistance);
        var cross = bought.Select((b, i) =>
        {
            var at = from + (back * (200f * i));
            at.Y = spec.PlayerStart.Y;
            return new EnemyFlight(b.Airframe, b.Skill, at, HeadingTo(at, spec.Centre), null, EnemyWave.DoubleCross, b.Value, Faction: employer);
        }).ToList();
        return spec with { ThirdParties = spec.ThirdParties.Concat(cross).ToList() };
    }

    /// <summary>The stock airframes an enemy of a <paramref name="threat"/> contract against faction
    /// <paramref name="target"/> is drawn from, each as likely. They are the faction's own
    /// (<see cref="Factions.AirframesOf"/>), else those <see cref="ContractTunes.UnlockedByThreat"/> unlocks.</summary>
    public static IReadOnlyList<int> EnemyAirframes(string? target, int threat, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(tunes);
        var own = Factions.Shipped.AirframesOf(target);
        int reach = CareerTunes.AtLevel(tunes.Contracts.UnlockedByThreat, threat);
        return own.Count > 0 ? own : Enumerable.Range(0, HangarEconomy.Airframes.Length).Where(id => HangarEconomy.Airframes[id].Availability <= reach).ToList();
    }

    // The first wave in its bought order over the legs from start through route, the first leg's group the leading share. A
    // group waits LegPlace along its leg, on that leg's index, and the rest of the enemies stay as placed.
    internal static List<EnemyFlight> OnLegs(IReadOnlyList<EnemyFlight> placed, Vector3 start, IReadOnlyList<Vector3> route, CareerTunes tunes)
    {
        int n = route.Count;
        int Share(int total, int leg) => (total / n) + (leg < total % n ? 1 : 0);
        var enemies = placed.ToList();
        var first = Enumerable.Range(0, enemies.Count).Where(i => enemies[i].Wave == EnemyWave.Initial).ToList();
        int next = 0;
        for (int k = 0; k < n; k++)
        {
            var from = k == 0 ? start : route[k - 1];
            var leg = Flat(route[k] - from);
            float length = leg.Length();
            // A start or waypoint on top of the last has no leg: its group waits at the waypoint, nosed north.
            var dir = length >= 1f ? leg / length : Vector3.Forward;
            // The first leg's group is live from the start, so it stands no nearer the launch than the clearance.
            float place = k == 0 ? Math.Clamp(tunes.Contracts.LegPlace * length, Math.Min(tunes.Contracts.SpawnClearance, length), length) : tunes.Contracts.LegPlace * length;
            int group = Share(first.Count, k);
            for (int j = 0; j < group; j++)
            {
                // Abreast across the leg, 200 m apart, nosed back along it at the oncoming flight.
                int index = first[next++];
                var at = Flat(from) + (dir * place) + (new Vector3(-dir.Z, 0f, dir.X) * (200f * (j - ((group - 1) / 2f))));
                at.Y = Mathf.Max(length >= 1f ? Mathf.Lerp(from.Y, route[k].Y, place / length) : route[k].Y, tunes.MinStartAltitude);
                enemies[index] = enemies[index] with { Position = at, HeadingDeg = HeadingTo(at, from), Route = null, Leg = k };
            }
        }

        return enemies;
    }

    /// <summary>A reserve plane, coming in from the side opposite the flight's start at <paramref name="bearing"/> from <paramref name="centre"/>.</summary>
    internal static EnemyFlight Reserve(int airframe, SkillTier skill, int value, Vector3 centre, float bearing, CareerTunes tunes)
    {
        float far = tunes.Contracts.StartDistance * 1.2f;
        var at = centre - new Vector3(far * MathF.Sin(bearing), 0, far * MathF.Cos(bearing));
        at.Y = Mathf.Max(centre.Y, tunes.MinStartAltitude);
        return new EnemyFlight(airframe, skill, at, HeadingTo(at, centre), null, EnemyWave.Reserve, value);
    }

    // B12, B11: the hull flies its record's route from its record's position and costs ZeppelinHullValue.
    private static MissionSpec Escorted(Contract contract, ZeppelinSite hull, int wingmen, CareerTunes tunes, Draws draw, params MissionObjective[] objectives) =>
        Escorted(contract, hull.Position, tunes.Contracts.ZeppelinHullValue, wingmen, tunes, draw, objectives) with { EnemyZeppelin = hull };

    // The target at centre is bought for cost out of the budget. The rest buys its escort, a ring about it, and the reserve.
    private static MissionSpec Escorted(Contract contract, Vector3 centre, int cost, int wingmen, CareerTunes tunes, Draws draw, params MissionObjective[] objectives)
    {
        var (start, heading, bearing) = Approach(centre, tunes, draw);
        int budget = contract.Threat * tunes.Contracts.BudgetPerSkull;
        var bought = BuyAir(Math.Max(0, budget - cost), contract, tunes, draw);
        int escorts = bought.Count(b => b.Wave == EnemyWave.Initial);

        // #433: the hull's cost leaves a low threat's escort a single plane. The floor tops the escort up past the
        // budget, after the bought ones, on a stream of its own.
        var floor = new Draws(CareerDice.For(contract.Seed, HullEscortStream));
        var airframes = EnemyAirframes(contract.TargetFaction, contract.Threat, tunes);
        for (; escorts < contract.Threat + tunes.Contracts.MinHullEscortOverThreat; escorts++)
        {
            bought.Insert(escorts, BuyOne(contract.Threat, airframes, EnemyWave.Initial, tunes, floor));
        }

        var placed = new List<EnemyFlight>();
        foreach (var (airframe, skill, value, wave) in bought)
        {
            if (wave == EnemyWave.Initial)
            {
                float angle = (float)(Math.Tau * placed.Count / escorts);
                var at = centre + new Vector3(tunes.DefenderRing * MathF.Sin(angle), 0f, tunes.DefenderRing * MathF.Cos(angle));
                at.Y = Mathf.Max(centre.Y, tunes.MinStartAltitude);
                placed.Add(new EnemyFlight(airframe, skill, at, Mathf.RadToDeg(angle) + 90f, null, wave, value));
            }
            else
            {
                placed.Add(Reserve(airframe, skill, value, centre, bearing, tunes));
            }
        }

        var spec = Spec(contract, centre, start, heading, wingmen, null, placed, new List<TargetPlacement>(), objectives.ToList(), ReserveTrigger.TimeElapsed, budget, tunes);
        return spec with { Spent = spec.Spent + cost };
    }

    // Patrol-shaped: the ace leads the first wave on a route. Its escort is bought from the budget
    // the ace leaves, so a costly ace may fly alone.
    private static MissionSpec? Bounty(Contract contract, SiteCatalogue catalogue, int wingmen, CareerTunes tunes, Draws draw, RolledAce ace)
    {
        if (catalogue.Routes.Count == 0)
        {
            return null;
        }

        var route = catalogue.Routes[draw.Range(0, catalogue.Routes.Count - 1)];
        var centre = route.Centre;
        var (start, heading, bearing) = Approach(centre, tunes, draw);
        int budget = contract.Threat * tunes.Contracts.BudgetPerSkull;
        var lead = route.Points[0];
        var at = new Vector3(lead.X, Mathf.Max(lead.Y, tunes.MinStartAltitude), lead.Z);
        var placed = new List<EnemyFlight> { new(ace.Airframe, SkillTier.Ace, at, HeadingTo(at, centre), route.Net, EnemyWave.Initial, ace.Value, Ace: true) };
        int onRoute = 1;
        foreach (var (airframe, skill, value, wave) in BuyAir(Math.Max(0, budget - ace.Value), contract, tunes, draw, initialAlwaysOne: false))
        {
            if (wave == EnemyWave.Initial)
            {
                var p = route.Points[onRoute++ % route.Points.Count];
                var escortAt = new Vector3(p.X, Mathf.Max(p.Y, tunes.MinStartAltitude), p.Z);
                placed.Add(new EnemyFlight(airframe, skill, escortAt, HeadingTo(escortAt, centre), route.Net, wave, value));
            }
            else
            {
                placed.Add(Reserve(airframe, skill, value, centre, bearing, tunes));
            }
        }

        var objectives = new List<MissionObjective> { new(ObjectiveKind.DestroyAce, true) };
        if (placed.Count(e => e.Wave == EnemyWave.Initial) > 1)
        {
            objectives.Add(new MissionObjective(ObjectiveKind.DestroyWave, false, EnemyWave.Initial));
        }

        if (placed.Any(e => e.Wave == EnemyWave.Reserve))
        {
            objectives.Add(new MissionObjective(ObjectiveKind.DestroyWave, false, EnemyWave.Reserve));
        }

        return Spec(contract, centre, start, heading, wingmen, route.Net, placed, new List<TargetPlacement>(), objectives, ReserveTrigger.TimeElapsed, budget, tunes) with { Ace = ace };
    }

    // One plane each and no AI wingmen: the captain and the ace start DuelDistance apart over a route's
    // centre, head-on at one altitude. Each co-op guest flies its wingman slot off the captain (CareerDirector.SeatStarts)
    // and meets an ace of its own DuelDistance ahead. The guns-only rule is the director's.
    private static MissionSpec? Duel(Contract contract, SiteCatalogue catalogue, int guests, CareerTunes tunes, Draws draw, RolledAce ace, AceNames names)
    {
        if (catalogue.Routes.Count == 0)
        {
            return null;
        }

        var centre = catalogue.Routes[draw.Range(0, catalogue.Routes.Count - 1)].Centre;
        centre.Y = Mathf.Max(centre.Y, tunes.MinStartAltitude);
        float bearing = (float)(draw.Unit() * Math.Tau);
        var half = new Vector3(tunes.Contracts.DuelDistance * 0.5f * MathF.Sin(bearing), 0f, tunes.Contracts.DuelDistance * 0.5f * MathF.Cos(bearing));
        var start = centre + half;
        var at = centre - half;
        var placed = new List<EnemyFlight> { new(ace.Airframe, SkillTier.Ace, at, HeadingTo(at, centre), null, EnemyWave.Initial, ace.Value, Ace: true) };
        guests = Math.Clamp(guests, 0, MaxWingmen);
        var forward = new Flight.Modes.SpawnPoint(start, HeadingTo(start, centre)).Forward;
        var guestAces = new List<RolledAce>();
        for (int g = 0; g < guests; g++)
        {
            var slot = InstantActionRuntime.WingmanSlotFor(g);
            var from = slot.Off(start, forward);
            var theirs = from + (forward * tunes.Contracts.DuelDistance);
            var taken = guestAces.Select(a => a.Name).Prepend(ace.Name).ToList();
            var rolled = RolledAce.Mint(CareerDice.For(contract.Seed, GuestAceStream, g).Next(0), Array.Empty<int>(), null, names, tunes, taken);
            guestAces.Add(rolled);
            placed.Add(new EnemyFlight(rolled.Airframe, SkillTier.Ace, theirs, HeadingTo(theirs, from), null, EnemyWave.Initial, rolled.Value, Ace: true, GuestAce: g));
        }

        var objectives = new List<MissionObjective> { new(ObjectiveKind.DestroyAce, true) };
        return Spec(contract, centre, start, HeadingTo(start, centre), guests, null, placed, new List<TargetPlacement>(), objectives, ReserveTrigger.TimeElapsed,
            contract.Threat * tunes.Contracts.BudgetPerSkull, tunes) with
        { Ace = ace, GuestAces = guestAces };
    }

    // B16: the gang's own planes against it, laid out as a duel. The rebels wait abreast, 200 m apart,
    // their airframe the director's from each seat's build. A pilot duel flies one and no wingmen.
    private static MissionSpec? Rebels(Contract contract, SiteCatalogue catalogue, int wingmen, CareerTunes tunes, Draws draw)
    {
        if (catalogue.Routes.Count == 0)
        {
            return null;
        }

        var centre = catalogue.Routes[draw.Range(0, catalogue.Routes.Count - 1)].Centre;
        centre.Y = Mathf.Max(centre.Y, tunes.MinStartAltitude);
        float bearing = (float)(draw.Unit() * Math.Tau);
        var half = new Vector3(tunes.Contracts.DuelDistance * 0.5f * MathF.Sin(bearing), 0f, tunes.Contracts.DuelDistance * 0.5f * MathF.Cos(bearing));
        var across = new Vector3(MathF.Cos(bearing), 0f, -MathF.Sin(bearing));
        var start = centre + half;
        bool duel = contract.Event == EventSortieKind.PilotDuel;
        var placed = Enumerable.Range(0, duel ? 1 : tunes.Contracts.MutinyDeserters).Select(i =>
        {
            var at = centre - half + (across * (200f * i));
            return new EnemyFlight(0, SkillTier.Regular, at, HeadingTo(at, centre), null, EnemyWave.Initial, 0, Rebel: i);
        }).ToList();
        var objectives = new List<MissionObjective> { new(ObjectiveKind.DestroyWave, true, EnemyWave.Initial) };
        return Spec(contract, centre, start, HeadingTo(start, centre), duel ? 0 : wingmen, null, placed, new List<TargetPlacement>(), objectives,
            ReserveTrigger.TimeElapsed, 0, tunes) with
        { Event = contract.Event };
    }

    // zeppelin-travel decision 22: two raider waves on the mooring, the collectors' in their firm's planes (the contract's target).
    // B15: a hunt adds the navy's hull, held HuntStandoff out toward the first wave, and the law's ace 200 m ahead of
    // that wave. Both come on top of the budget. No navy hull where the mooring is that record's own.
    // C21: a crossing's same two waves meet the gang at sea, on the open-sea world's middle at the start floor, with no mooring.
    // C22: an overland ambush's meet it over the generated world's middle lane point, with no mooring.
    private static MissionSpec? Defence(Contract contract, SiteCatalogue catalogue, int wingmen, CareerTunes tunes, Draws draw, DefenceKind kind, RolledAce? ace)
    {
        if (kind == DefenceKind.Crossing)
        {
            return CareerSorties.OpenSeaCentre(contract.Chapter) is { } sea ? Raid(contract, sea with { Y = tunes.MinStartAltitude }, wingmen, tunes, draw) with { OnTheWay = kind } : null;
        }

        if (kind == DefenceKind.Overland)
        {
            return CareerSorties.OverlandCentre(catalogue, tunes) is { } ground ? Raid(contract, ground, wingmen, tunes, draw) with { OnTheWay = kind } : null;
        }

        if (catalogue.Mooring is not { } mooring)
        {
            return null;
        }

        var spec = Raid(contract, mooring.Position with { Y = Math.Max(mooring.Position.Y, tunes.MooringMinAltitude) }, wingmen, tunes, draw);
        if (kind != DefenceKind.Hunt)
        {
            return spec;
        }

        var wave = spec.Enemies.Where(e => e.Wave == EnemyWave.Initial).ToList();
        var toward = new Vector3(wave.Average(e => e.Position.X) - spec.Centre.X, 0f, wave.Average(e => e.Position.Z) - spec.Centre.Z).Normalized();
        var navy = catalogue.Assault is { } hull && !hull.Node.Equals(mooring.Node, StringComparison.OrdinalIgnoreCase)
            ? hull with { Position = spec.Centre + (toward * tunes.Contracts.HuntStandoff) }
            : (ZeppelinSite?)null;
        var enemies = spec.Enemies;
        if (ace != null)
        {
            var first = enemies.First(e => e.Wave == EnemyWave.Initial);
            var at = first.Position + (new Vector3(spec.Centre.X - first.Position.X, 0f, spec.Centre.Z - first.Position.Z).Normalized() * 200f);
            enemies = enemies.Prepend(new EnemyFlight(ace.Airframe, SkillTier.Ace, at, HeadingTo(at, spec.Centre), null, EnemyWave.Initial, ace.Value, Ace: true)).ToList();
        }

        return spec with
        {
            Enemies = enemies,
            Ace = ace,
            EnemyZeppelin = navy,
            Spent = spec.Spent + (ace?.Value ?? 0) + (navy != null ? tunes.Contracts.ZeppelinHullValue : 0),
        };
    }

    // B16: the base defence's raid on the client's hull, which holds at its record's position.
    private static MissionSpec? ClientDefence(Contract contract, SiteCatalogue catalogue, int wingmen, CareerTunes tunes, Draws draw) =>
        catalogue.Client is { } client
            ? Raid(contract, client.Position, wingmen, tunes, draw) with { Client = client }
            : null;

    // Two raider waves bought as any contract's opposition, both on the centre. The first comes in on a flank, RaidArcDeg off
    // the flight's approach on a side drawn on RaidStream. The second comes from the far side once half the first is down.
    // ClearSpawns then holds the first wave out for the gang's head start.
    private static MissionSpec Raid(Contract contract, Vector3 centre, int wingmen, CareerTunes tunes, Draws draw)
    {
        var (start, heading, bearing) = Approach(centre, tunes, draw);
        int budget = contract.Threat * tunes.Contracts.BudgetPerSkull;
        var side = new Draws(CareerDice.For(contract.Seed, RaidStream));
        float sign = side.Range(0, 1) == 0 ? -1f : 1f;
        float off = Mathf.DegToRad(tunes.Contracts.RaidArcDeg.Min + ((tunes.Contracts.RaidArcDeg.Max - tunes.Contracts.RaidArcDeg.Min) * (float)side.Unit()));
        // Reserve flies in on the far side of the bearing it is handed, so the first wave's is turned to land off its arc.
        float flank = bearing + MathF.PI + (sign * off);
        var placed = new List<EnemyFlight>();
        int first = 0;
        foreach (var (airframe, skill, value, wave) in BuyAir(budget, contract, tunes, draw, reserveAlwaysOne: true))
        {
            var raider = Reserve(airframe, skill, value, centre, wave == EnemyWave.Initial ? flank : bearing, tunes);
            if (wave == EnemyWave.Initial)
            {
                // Abreast across its line to the centre, 200 m apart, so the first wave does not start in one point.
                float across = 200f * first++;
                var at = raider.Position + new Vector3(across * MathF.Cos(flank), 0f, -across * MathF.Sin(flank));
                raider = raider with { Position = at, HeadingDeg = HeadingTo(at, centre), Wave = wave };
            }

            placed.Add(raider);
        }

        var objectives = new List<MissionObjective>
        {
            new(ObjectiveKind.DestroyWave, true, EnemyWave.Initial),
            new(ObjectiveKind.DestroyWave, true, EnemyWave.Reserve),
        };
        return Spec(contract, centre, start, heading, wingmen, null, placed, new List<TargetPlacement>(), objectives, ReserveTrigger.HalfFirstWaveDown, budget, tunes);
    }

    private static MissionSpec? Patrol(Contract contract, SiteCatalogue catalogue, int wingmen, CareerTunes tunes, Draws draw)
    {
        if (catalogue.Routes.Count == 0)
        {
            return null;
        }

        int pick = draw.Range(0, catalogue.Routes.Count - 1);
        var route = catalogue.Routes[pick];
        // A route circling a landmark (a generated world's volcano or a town's elevator) is the patrol's, so the flight passes it.
        // The drawn index picks among several; the draw stays, so every later draw is a chapter world's. In a valley world
        // the circuits are routes among its lanes and passes, and the draw picks any of them.
        var circuits = catalogue.Landmarks.Where(l => GeneratedSites.PieceOf(l.Kind) == null).Select(l => catalogue.Routes.FirstOrDefault(r => r.Net == l.Route)).OfType<RouteSite>().ToList();
        route = circuits.Count > 0 && catalogue.LegReach == null ? circuits[pick % circuits.Count] : route;
        var (centre, posts) = (route.Centre, route.Points);
        // A patrol about a set piece flies that piece's circuit in any world, its area the piece and its first wave on the ring. The
        // circuit's lane runs on for kilometres, so its middle may lie far from the piece.
        if (LandmarkOf(contract, catalogue) is { Route: { } round } about)
        {
            route = catalogue.Routes.First(r => r.Net == round);
            centre = about.Position with { Y = route.Centre.Y };
            posts = route.Points.Where(p => new Vector2(p.X - centre.X, p.Z - centre.Z).Length() < 2f * GeneratedSites.ElevatorRing).ToList();
        }

        var (start, heading, bearing) = Approach(centre, tunes, draw);
        int budget = contract.Threat * tunes.Contracts.BudgetPerSkull;
        var enemies = BuyAir(budget, contract, tunes, draw);
        var placed = new List<EnemyFlight>();
        int onRoute = 0;
        foreach (var (airframe, skill, value, wave) in enemies)
        {
            if (wave == EnemyWave.Initial)
            {
                var p = posts[onRoute++ % posts.Count];
                var at = new Vector3(p.X, Mathf.Max(p.Y, tunes.MinStartAltitude), p.Z);
                placed.Add(new EnemyFlight(airframe, skill, at, HeadingTo(at, centre), route.Net, wave, value));
            }
            else
            {
                placed.Add(Reserve(airframe, skill, value, centre, bearing, tunes));
            }
        }

        var objectives = new List<MissionObjective> { new(ObjectiveKind.DestroyWave, true, EnemyWave.Initial) };
        if (placed.Any(e => e.Wave == EnemyWave.Reserve))
        {
            objectives.Add(new MissionObjective(ObjectiveKind.DestroyWave, false, EnemyWave.Reserve));
        }

        return Spec(contract, centre, start, heading, wingmen, route.Net, placed, new List<TargetPlacement>(), objectives, ReserveTrigger.TimeElapsed, budget, tunes);
    }

    // ReconCheckpoints checkpoints (Checkpoints). Flak is shared over the checkpoints and the air over their nets. Every
    // checkpoint is a primary, and leaving the last the final one. Null with fewer checkpoints than the least.
    private static MissionSpec? Recon(Contract contract, SiteCatalogue catalogue, int wingmen, CareerTunes tunes, Draws draw)
    {
        // Every checkpoint out of the mooring's leave ring, so the flight home to the gang's hull also leaves the last one.
        float ring = tunes.ReconLeave + tunes.CheckpointRadius;
        if (Checkpoints(catalogue, draw.Range(tunes.Contracts.ReconCheckpoints.Min, tunes.Contracts.ReconCheckpoints.Max), tunes.Contracts.ReconCheckpoints.Min, Array.Empty<Vector3>(), tunes, draw,
            catalogue.Mooring is { } mooring ? p => new Vector2(p.X - mooring.Position.X, p.Z - mooring.Position.Z).Length() >= ring : null, LandmarkOf(contract, catalogue)?.Position)
            is not var (route, start, heading, _))
        {
            return null;
        }

        int n = route.Count;
        int Share(int total, int k) => (total / n) + (k < total % n ? 1 : 0);
        int budget = contract.Threat * tunes.Contracts.BudgetPerSkull;
        int flak = Math.Min(tunes.Contracts.MaxFlakBatteries, (int)(budget * tunes.Contracts.FlakShare) / tunes.Contracts.FlakBatteryValue);
        var targets = new List<TargetPlacement>();
        for (int k = 0; k < n; k++)
        {
            for (int i = 0; i < Share(flak, k); i++)
            {
                float side = (float)(draw.Unit() * Math.Tau);
                targets.Add(new TargetPlacement(FlakPrefab, route[k].X + (200f * MathF.Sin(side)), route[k].Z + (200f * MathF.Cos(side)), tunes.Contracts.FlakBatteryValue, k));
            }
        }

        var centre = route.Aggregate(Vector3.Zero, (sum, p) => sum + p) / n;
        var objectives = Enumerable.Range(0, n).Select(k => new MissionObjective(ObjectiveKind.ReachWaypoint, true, Site: k))
            .Append(new MissionObjective(ObjectiveKind.LeaveArea, true)).ToList();
        return Spec(contract, centre, start, heading, wingmen, null, Nets(BuyAir(budget - (flak * tunes.Contracts.FlakBatteryValue), contract, tunes, draw), start, route, tunes, draw),
            targets, objectives, ReserveTrigger.TimeElapsed, budget, tunes)
            with
        { Waypoints = route };
    }

    // A recon's whole air in nets, a reserve bought among them, so no plane hunts an unseen flight. Net k holds its share in
    // bought order, abreast 200 m apart, ReconNetOffset off checkpoint k on the bearing farthest from the flown route.
    private static List<EnemyFlight> Nets(IReadOnlyList<(int Airframe, SkillTier Skill, int Value, EnemyWave Wave)> bought, Vector3 start,
        IReadOnlyList<Vector3> route, CareerTunes tunes, Draws draw)
    {
        const int bearings = 12;
        int n = route.Count, next = 0;
        var path = route.Prepend(start).Select(p => new Vector2(p.X, p.Z)).ToList();
        var flights = new List<EnemyFlight>();
        for (int k = 0; k < n; k++)
        {
            float off = Mathf.Lerp(tunes.Contracts.ReconNetOffset.Min, tunes.Contracts.ReconNetOffset.Max, (float)draw.Unit());
            float phase = (float)(draw.Unit() * Math.Tau);
            var checkpoint = new Vector2(route[k].X, route[k].Z);
            var dir = Enumerable.Range(0, bearings).Select(i => phase + (MathF.Tau * i / bearings)).Select(a => new Vector2(MathF.Sin(a), MathF.Cos(a)))
                .MaxBy(d => ClearOfPath(path, checkpoint + (d * off)));
            int group = (bought.Count / n) + (k < bought.Count % n ? 1 : 0);
            for (int j = 0; j < group; j++)
            {
                var b = bought[next++];
                var flat = checkpoint + (dir * off) + (new Vector2(-dir.Y, dir.X) * (200f * (j - ((group - 1) / 2f))));
                var at = new Vector3(flat.X, Mathf.Max(route[k].Y, tunes.MinStartAltitude), flat.Y);
                flights.Add(new EnemyFlight(b.Airframe, b.Skill, at, HeadingTo(at, route[k]), null, EnemyWave.Initial, b.Value, Net: k));
            }
        }

        return flights;
    }

    // The least distance on the ground plane from p to the polyline path.
    private static float ClearOfPath(IReadOnlyList<Vector2> path, Vector2 p)
    {
        float least = path.Count > 0 ? p.DistanceTo(path[0]) : float.MaxValue;
        for (int i = 1; i < path.Count; i++)
        {
            var leg = path[i] - path[i - 1];
            float t = leg.LengthSquared() < 1e-6f ? 0f : Math.Clamp((p - path[i - 1]).Dot(leg) / leg.LengthSquared(), 0f, 1f);
            least = MathF.Min(least, p.DistanceTo(path[i - 1] + (leg * t)));
        }

        return least;
    }

    // B12: SmuggleCheckpoints checkpoints (Checkpoints), the last the drop: a hideout where one is free. No flak and no first wave: the
    // whole budget is the patrol, held on the reserve's far side until the first alert. Each checkpoint is a primary.
    private static MissionSpec? Smuggling(Contract contract, SiteCatalogue catalogue, int wingmen, CareerTunes tunes, Draws draw)
    {
        if (Checkpoints(catalogue, draw.Range(tunes.Contracts.SmuggleCheckpoints.Min, tunes.Contracts.SmuggleCheckpoints.Max), tunes.Contracts.SmuggleCheckpoints.Min, Hideouts(catalogue), tunes, draw)
            is not var (route, start, heading, bearing))
        {
            return null;
        }

        int budget = contract.Threat * tunes.Contracts.BudgetPerSkull;
        var centre = route.Aggregate(Vector3.Zero, (sum, p) => sum + p) / route.Count;
        var patrol = BuyAir(budget, contract, tunes, draw).Select(b => Reserve(b.Airframe, b.Skill, b.Value, centre, bearing, tunes)).ToList();
        var objectives = Enumerable.Range(0, route.Count).Select(k => new MissionObjective(ObjectiveKind.ReachWaypoint, true, Site: k)).ToList();
        return Spec(contract, centre, start, heading, wingmen, null, patrol, new List<TargetPlacement>(), objectives, ReserveTrigger.Alert, budget, tunes)
            with
        { Waypoints = route };
    }

    // A raid's two waves on a drawn pickup site (SiteCatalogue.Pickups, each screened for its run), the site the one waypoint.
    // Reaching it is the first primary, the pickup leaving the second; the waves are no objective. Null with no site.
    private static MissionSpec? Rescue(Contract contract, SiteCatalogue catalogue, int wingmen, CareerTunes tunes, Draws draw)
    {
        if (catalogue.Pickups.Count == 0)
        {
            return null;
        }

        var site = catalogue.Pickups[draw.Range(0, catalogue.Pickups.Count - 1)];
        var spot = site.Position with { Y = Mathf.Max(site.Position.Y, tunes.MinStartAltitude) };
        var objectives = new[] { new MissionObjective(ObjectiveKind.ReachWaypoint, true, Site: 0), new MissionObjective(ObjectiveKind.PickUp, true) };
        return Raid(contract, spot, wingmen, tunes, draw) with { Waypoints = new[] { spot }, Objectives = objectives, Pickup = site };
    }

    // A raid's two waves on the client's train, at the start of its run on the contract's seed (SiteCatalogue.Train). Its arrival is the
    // one primary; the waves are no objective. Null where the world's rail gives no run.
    private static MissionSpec? TrainDefence(Contract contract, SiteCatalogue catalogue, int wingmen, CareerTunes tunes, Draws draw)
    {
        if (catalogue.Train?.Invoke(contract.Seed) is not { } run)
        {
            return null;
        }

        var spot = run.Start with { Y = Mathf.Max(run.Start.Y, tunes.MinStartAltitude) };
        return Raid(contract, spot, wingmen, tunes, draw) with { Train = run, Objectives = new[] { new MissionObjective(ObjectiveKind.TrainSafe, true) } };
    }

    // An assault's escort ring and reserve on the enemy train's start, each of its gun cars bought as a strike's battery. Its stop is
    // the one primary. Null where the world's rail gives no run.
    private static MissionSpec? TrainAttack(Contract contract, SiteCatalogue catalogue, int wingmen, CareerTunes tunes, Draws draw)
    {
        if (catalogue.Train?.Invoke(contract.Seed) is not { } run)
        {
            return null;
        }

        var centre = run.Start with { Y = Mathf.Max(run.Start.Y, tunes.MinStartAltitude) };
        return Escorted(contract, centre, tunes.Contracts.FlakBatteryValue * Train.ArmedGuns, wingmen, tunes, draw, new MissionObjective(ObjectiveKind.StopTrain, true)) with { Train = run };
    }

    // Wanted checkpoints on the world's landmarks and settlements, else on its ground candidates. The flight starts StartDistance off
    // the first drawn. Each later one lies within SiteReach of it, SiteSpacing from every other and clear of the launch; all are flown
    // nearest first. With ends, one of them free is drawn after the first and flown last. Null with fewer than least.
    private static (List<Vector3> Route, Vector3 Start, float Heading, float Bearing)? Checkpoints(SiteCatalogue catalogue, int wanted, int least,
        IReadOnlyList<Vector3> ends, CareerTunes tunes, Draws draw, Func<Vector3, bool>? allowed = null, Vector3? first = null)
    {
        allowed ??= _ => true;
        var named = catalogue.Landmarks.Select(l => l.Position).Concat(catalogue.Settlements.Select(s => s.Position with { Y = s.Altitude })).Where(allowed).ToList();
        var ground = catalogue.GroundCandidates.Select(c => new Vector3(c.X, c.Altitude, c.Z)).Where(allowed).ToList();
        float cone = MathF.Cos(Mathf.DegToRad(tunes.Contracts.TailConeDeg));
        var sites = new List<Vector3>();
        bool end = false;
        var (start, heading, bearing) = (Vector3.Zero, 0f, 0f);
        var forward = Vector2.Zero;
        // A first checkpoint with no partner in reach is drawn again, a few times, on the same dice.
        for (int attempt = 0; attempt < ReconAttempts && sites.Count < least; attempt++)
        {
            sites.Clear();
            end = false;
            while (sites.Count < wanted && (named.Where(Free).ToList() is { Count: > 0 } known ? known : ground.Where(Free).ToList()) is { Count: > 0 } open)
            {
                var p = sites.Count == 0 && first is { } about ? about : open[draw.Range(0, open.Count - 1)];
                sites.Add(Raised(p));
                if (sites.Count == 1)
                {
                    (start, heading, bearing) = Approach(sites[0], tunes, draw);
                    float h = Mathf.DegToRad(heading);
                    forward = new Vector2(-MathF.Sin(h), -MathF.Cos(h));
                    if (ends.Where(Free).ToList() is { Count: > 0 } free)
                    {
                        sites.Add(Raised(free[draw.Range(0, free.Count - 1)]));
                        end = true;
                    }
                }
            }
        }

        if (sites.Count < least)
        {
            return null;
        }

        var route = new List<Vector3> { sites[0] };
        var rest = sites.Skip(end ? 2 : 1).ToList();
        while (rest.Count > 0)
        {
            var near = rest.MinBy(p => Flat(p - route[^1]).LengthSquared());
            route.Add(near);
            rest.Remove(near);
        }

        if (end)
        {
            route.Add(sites[1]);
        }

        return (route, start, heading, bearing);

        static Vector2 At(Vector3 p) => new(p.X, p.Z);

        Vector3 Raised(Vector3 p) => p with { Y = Mathf.Max(p.Y, tunes.MinStartAltitude) };

        // Within reach of the first checkpoint, spaced from every one so far, and out of the launch's bubble and tail cone.
        bool Free(Vector3 p)
        {
            if (sites.Count == 0)
            {
                return true;
            }

            var off = At(p) - At(start);
            float d = off.Length();
            return At(p).DistanceTo(At(sites[0])) <= tunes.Contracts.SiteReach && d >= tunes.Contracts.SpawnClearance && !(d < tunes.Contracts.TailConeDistance && -off.Dot(forward) > d * cone)
                && sites.All(s => At(p).DistanceTo(At(s)) >= tunes.Contracts.SiteSpacing);
        }
    }

    // B19: the strike's cluster inside GroundDefenceRadius, with the flak the budget's FlakShare buys, on
    // the player's team (the director's). The flak is the client's, so it costs the raid nothing.
    private static MissionSpec? GroundDefence(Contract contract, SiteCatalogue catalogue, int wingmen, CareerTunes tunes, Draws draw)
    {
        var settlement = SettlementFor(contract, catalogue);
        // E49: the buildings stand at the rim of their pad or square, so one raider pass reaches one.
        float rim = tunes.Contracts.GroundDefenceRim;
        var (cluster, centre, pads) = settlement is { } town ? OnSettlement(town, tunes, draw, rim) : OnPads(contract, catalogue, tunes, draw, rim);
        bool own = OwnTargets(settlement);
        if (!own && cluster.Count == 0 && catalogue.GroundCandidates.Count == 0)
        {
            return null;
        }

        (cluster, centre) = own || cluster.Count > 0 ? (cluster, centre) : Cluster(catalogue, tunes.Contracts.GroundDefenceRadius, tunes, draw);
        int budget = contract.Threat * tunes.Contracts.BudgetPerSkull;
        int flak = Math.Min(tunes.Contracts.MaxFlakBatteries, (int)(budget * tunes.Contracts.FlakShare) / tunes.Contracts.FlakBatteryValue);
        var targets = own ? Guard(settlement!.Value, flak, 0, draw) : Site(cluster, flak, 0, draw);
        return Raid(contract, centre, wingmen, tunes, draw) with { Targets = targets, Pads = pads, Settlement = settlement };
    }

    private static MissionSpec? Strike(Contract contract, SiteCatalogue catalogue, int wingmen, CareerTunes tunes, Draws draw)
    {
        var settlement = SettlementFor(contract, catalogue);
        var (cluster, centre, pads) = settlement is { } named ? OnSettlement(named, tunes, draw) : OnPads(contract, catalogue, tunes, draw);
        bool camp = OwnTargets(settlement);
        if (!camp && cluster.Count == 0 && catalogue.GroundCandidates.Count == 0)
        {
            return null;
        }

        (cluster, centre) = camp || cluster.Count > 0 ? (cluster, centre) : Cluster(catalogue, tunes.Contracts.StrikeRadius, tunes, draw);
        var (start, heading, bearing) = Approach(centre, tunes, draw);
        int budget = contract.Threat * tunes.Contracts.BudgetPerSkull;
        int flak = Math.Min(tunes.Contracts.MaxFlakBatteries, (int)(budget * tunes.Contracts.FlakShare) / tunes.Contracts.FlakBatteryValue);
        var targets = camp ? Guard(settlement!.Value, flak, tunes.Contracts.FlakBatteryValue, draw) : Site(cluster, flak, tunes.Contracts.FlakBatteryValue, draw);
        int air = budget - (flak * tunes.Contracts.FlakBatteryValue);
        var placed = new List<EnemyFlight>();
        var bought = BuyAir(air, contract, tunes, draw);
        int initialCount = bought.Count(b => b.Wave == EnemyWave.Initial);
        int ring = 0;
        foreach (var (airframe, skill, value, wave) in bought)
        {
            if (wave == EnemyWave.Initial)
            {
                float angle = (float)(Math.Tau * ring++ / Math.Max(1, initialCount));
                var at = centre + new Vector3(tunes.DefenderRing * MathF.Sin(angle), 0, tunes.DefenderRing * MathF.Cos(angle));
                at.Y = Mathf.Max(centre.Y, tunes.MinStartAltitude);
                placed.Add(new EnemyFlight(airframe, skill, at, Mathf.RadToDeg(angle) + 90f, null, wave, value));
            }
            else
            {
                placed.Add(Reserve(airframe, skill, value, centre, bearing, tunes));
            }
        }

        // A site with a strip launches its reserve from it, so the player striking it sees the planes scramble.
        if (settlement?.Strip is { } strip)
        {
            placed = OnStrip(placed, strip);
        }

        var objectives = new List<MissionObjective>
        {
            new(ObjectiveKind.DestroyTargets, true),
            new(ObjectiveKind.DestroyWave, false, EnemyWave.Initial),
        };
        return Spec(contract, centre, start, heading, wingmen, null, placed, targets, objectives, ReserveTrigger.FirstTargetDestroyed, budget, tunes) with { Pads = pads, Settlement = settlement };
    }

    // The reserve lined up on the strip's centre line behind its lift-off point, the first plane at the front. The final leg
    // hands over FinalLegOvershoot past that point, so it lies that far short of the end B. Planes past the line-up follow
    // from the rear slot, one every StripFollow seconds.
    private static List<EnemyFlight> OnStrip(List<EnemyFlight> placed, GeneratedCamps.Strip strip)
    {
        Vector3 At(float s)
        {
            var p = new Vector2(strip.A.X, strip.A.Z) + (strip.Along * s);
            return new Vector3(p.X, strip.PlaneAt(p), p.Y);
        }

        float lift = Math.Max(StripMargin + StripSlot, strip.Length - PathFollower.FinalLegOvershoot);
        int slots = Math.Max(1, (int)(((lift - StripMargin) / StripSlot) + 0.01f));
        var run = new[] { At(lift), strip.B };
        int k = 0;
        return placed.Select(e =>
        {
            if (e.Wave != EnemyWave.Reserve)
            {
                return e;
            }

            int i = k++;
            var at = At(lift - ((Math.Min(i, slots - 1) + 1) * StripSlot));
            return e with { Position = at, HeadingDeg = HeadingTo(at, run[0]), TakeOff = run, TakeOffDelay = Math.Max(0, i - slots + 1) * StripFollow };
        }).ToList();
    }

    // Buys aircraft until the budget cannot pay for another, the first of them always, so a sortie
    // never has an empty first wave. The reserve takes the tunes' share of the budget.
    private static List<(int Airframe, SkillTier Skill, int Value, EnemyWave Wave)> BuyAir(int budget, Contract contract, CareerTunes tunes, Draws draw,
        bool reserveAlwaysOne = false, bool initialAlwaysOne = true)
    {
        var bought = new List<(int, SkillTier, int, EnemyWave)>();
        int reserve = (int)(budget * tunes.Contracts.ReserveShare);
        var airframes = EnemyAirframes(contract.TargetFaction, contract.Threat, tunes);
        Buy(bought, budget - reserve, EnemyWave.Initial, initialAlwaysOne, contract.Threat, airframes, tunes, draw);
        Buy(bought, reserve, EnemyWave.Reserve, reserveAlwaysOne, contract.Threat, airframes, tunes, draw);
        return bought;
    }

    private static void Buy(List<(int Airframe, SkillTier Skill, int Value, EnemyWave Wave)> bought, int money, EnemyWave wave, bool alwaysOne,
        int threat, IReadOnlyList<int> airframes, CareerTunes tunes, Draws draw)
    {
        while (true)
        {
            var plane = BuyOne(threat, airframes, wave, tunes, draw);
            bool first = alwaysOne && bought.Count(b => b.Wave == wave) == 0;
            if (plane.Value > money && !first)
            {
                return;
            }

            bought.Add(plane);
            money -= plane.Value;
        }
    }

    // One plane: its airframe, then its skill, two draws.
    private static (int Airframe, SkillTier Skill, int Value, EnemyWave Wave) BuyOne(int threat, IReadOnlyList<int> airframes, EnemyWave wave, CareerTunes tunes, Draws draw)
    {
        // One draw, on the index the availability-weighted draw took, so every later draw keeps its value.
        int airframe = airframes[draw.Range(0, airframes.Count - 1)];
        var skill = (SkillTier)Math.Clamp(((threat - 1) * 3 / 4) + draw.Range(-1, 1), 0, 3);
        return (airframe, skill, (int)Math.Round(PlaneValue(airframe) * tunes.Contracts.SkillFactors[(int)skill]), wave);
    }

    // A drawn anchor and its nearest land candidates within radius, MinStrikeTargets to MaxStrikeTargets of them.
    private static (List<GroundCandidate> Cluster, Vector3 Centre) Cluster(SiteCatalogue catalogue, float radius, CareerTunes tunes, Draws draw)
    {
        var anchor = catalogue.GroundCandidates[draw.Range(0, catalogue.GroundCandidates.Count - 1)];
        var cluster = catalogue.CandidatesNear(new Vector3(anchor.X, 0, anchor.Z), radius)
            .OrderBy(c => ((c.X - anchor.X) * (c.X - anchor.X)) + ((c.Z - anchor.Z) * (c.Z - anchor.Z)))
            .Take(draw.Range(tunes.Contracts.MinStrikeTargets, tunes.Contracts.MaxStrikeTargets))
            .ToList();
        return (cluster, new Vector3(cluster.Average(c => c.X), cluster.Average(c => c.Altitude), cluster.Average(c => c.Z)));
    }

    // The target points on the pads PadsFor asks of the catalogue. Each pad is of its size, else the next larger; the first
    // is drawn, the rest are the nearest to it within PadReach. A pad takes its size's PadTargets spread round a ring at 0.6 to 1 of its room,
    // so each stands clear of the others. None where the catalogue offers no pad, which draws nothing.
    private static (List<GroundCandidate> Cluster, Vector3 Centre, List<PadSite> Pads) OnPads(Contract contract, SiteCatalogue catalogue, CareerTunes tunes, Draws draw, float inner = 0.6f)
    {
        var cluster = new List<GroundCandidate>();
        var taken = new List<PadSite>();
        if (catalogue.Pads.Count == 0)
        {
            return (cluster, Vector3.Zero, taken);
        }

        foreach (var size in PadsFor(contract))
        {
            var fit = catalogue.Pads.Where(p => p.Size >= size && !taken.Contains(p)).GroupBy(p => p.Size).OrderBy(g => g.Key).FirstOrDefault()?.ToList();
            if (fit != null)
            {
                var pad = taken.Count == 0 ? fit[draw.Range(0, fit.Count - 1)] : fit.MinBy(p => p.Position.DistanceSquaredTo(taken[0].Position));
                if (taken.Count == 0 || new Vector2(pad.Position.X - taken[0].Position.X, pad.Position.Z - taken[0].Position.Z).Length() <= tunes.Contracts.PadReach)
                {
                    taken.Add(pad);
                }
            }
        }

        float footprint = TargetPrefabs.Max(p => GroundPlacer.Footprint(p, tunes));
        foreach (var pad in taken)
        {
            Ring(cluster, pad.Position, pad.Altitude, Math.Max(0f, pad.Radius - footprint), tunes.Contracts.PadTargets[(int)pad.Size], "pad", draw, inner);
        }

        return cluster.Count == 0 ? (cluster, Vector3.Zero, new List<PadSite>())
            : (cluster, new Vector3(taken.Average(p => p.Position.X), taken.Average(p => p.Altitude), taken.Average(p => p.Position.Z)), taken);
    }

    // A pirate base's or works' target points are its own models, which the site teams at the launch, so it draws none. A town takes a
    // medium pad's PadTargets in a ring inside its square, the sortie's buildings standing among its back lots.
    private static (List<GroundCandidate> Cluster, Vector3 Centre, List<PadSite> Pads) OnSettlement(SettlementSite site, CareerTunes tunes, Draws draw, float inner = 0.6f)
    {
        var cluster = new List<GroundCandidate>();
        if (site.Kind == GeneratedSettlements.Town)
        {
            float footprint = TargetPrefabs.Max(p => GroundPlacer.Footprint(p, tunes));
            Ring(cluster, site.Position, site.Altitude, Math.Max(0f, (site.Radius * MathF.Sqrt(0.5f)) - footprint), tunes.Contracts.PadTargets[(int)GeneratedWorld.PadSize.Medium], "town", draw, inner);
        }

        return (cluster, site.Position with { Y = site.Altitude }, new List<PadSite>());
    }

    // Count points round middle, spread round a ring at inner to 1 of room from a drawn turn, so each stands clear of the others.
    private static void Ring(List<GroundCandidate> cluster, Vector3 middle, float altitude, float room, (int Min, int Max) count, string net, Draws draw, float inner = 0.6f)
    {
        int n = draw.Range(count.Min, count.Max);
        float turn = (float)(draw.Unit() * Math.Tau);
        for (int k = 0; k < n; k++)
        {
            float angle = turn + (float)(Math.Tau * k / n), r = room * (inner + ((1f - inner) * (float)draw.Unit()));
            cluster.Add(new GroundCandidate(middle.X + (r * MathF.Sin(angle)), middle.Z + (r * MathF.Cos(angle)), altitude, net));
        }
    }

    // A target prefab on each cluster point (unless dumps is off), then the flak. Each battery stands 200 m off a point on a drawn side.
    private static List<TargetPlacement> Site(List<GroundCandidate> cluster, int flak, int flakValue, Draws draw, bool dumps = true)
    {
        var targets = cluster.Where(_ => dumps)
            .Select(c => new TargetPlacement(TargetPrefabs[draw.Range(0, TargetPrefabs.Length - 1)], c.X, c.Z, 0))
            .ToList();
        for (int i = 0; i < flak; i++)
        {
            var t = cluster[i % cluster.Count];
            float side = (float)(draw.Unit() * Math.Tau);
            targets.Add(new TargetPlacement(FlakPrefab, t.X + (200f * MathF.Sin(side)), t.Z + (200f * MathF.Cos(side)), flakValue));
        }

        return targets;
    }

    // The flak of a site whose own models are the targets, round its middle. A fort's own guns stand in for it, at its price.
    private static List<TargetPlacement> Guard(SettlementSite site, int flak, int flakValue, Draws draw) =>
        Site(new List<GroundCandidate> { new(site.Position.X, site.Position.Z, site.Altitude, "base") },
            GeneratedSites.PieceOf(site.Kind) == SetPieceKind.Fort ? 0 : flak, flakValue, draw, dumps: false);

    // The set piece's landmark a contract is about, or null for a contract about none.
    private static LandmarkSite? LandmarkOf(Contract contract, SiteCatalogue catalogue) =>
        contract.Generated?.Piece is { } piece ? catalogue.Landmarks.Where(l => l.Kind == GeneratedSites.KindOf(piece)).Select(l => (LandmarkSite?)l).FirstOrDefault() : null;

    // The flight starts StartDistance out on a drawn bearing, nosed at the centre.
    private static (Vector3 Start, float Heading, float Bearing) Approach(Vector3 centre, CareerTunes tunes, Draws draw)
    {
        float bearing = (float)(draw.Unit() * Math.Tau);
        var start = centre + new Vector3(tunes.Contracts.StartDistance * MathF.Sin(bearing), 0, tunes.Contracts.StartDistance * MathF.Cos(bearing));
        start.Y = Mathf.Max(centre.Y, tunes.MinStartAltitude);
        return (start, HeadingTo(start, centre), bearing);
    }

    private static MissionSpec Spec(
        Contract contract,
        Vector3 centre,
        Vector3 start,
        float heading,
        int wingmen,
        string? route,
        List<EnemyFlight> enemies,
        List<TargetPlacement> targets,
        List<MissionObjective> objectives,
        ReserveTrigger trigger,
        int budget,
        CareerTunes tunes) => new()
        {
            Job = contract.Job,
            Threat = contract.Threat,
            Seed = contract.Seed,
            ChapterWorld = contract.Generated == null ? contract.Chapter : null,
            Place = SetPieceWorlds.PlaceOf(contract.Generated),
            Centre = centre,
            PlayerStart = start,
            PlayerHeadingDeg = heading,
            WingmanSeats = Math.Max(0, wingmen),
            Route = route,
            Enemies = enemies,
            Targets = targets,
            Objectives = objectives,
            ReserveTrigger = trigger,
            ReserveDelaySeconds = tunes.Contracts.ReserveDelaySeconds,
            Budget = budget,
            Spent = enemies.Sum(e => e.Value) + targets.Sum(t => t.Value),
        };

    private static Vector3 Flat(Vector3 v) => new(v.X, 0f, v.Z);

    // A running draw index over one set of dice, so each call takes the next draw.
    private sealed class Draws
    {
        private readonly CareerDice _dice;
        private int _index;

        public Draws(CareerDice dice)
        {
            _dice = dice;
        }

        public int Range(int min, int max) => _dice.Range(_index++, min, max);

        public double Unit() => _dice.Unit(_index++);
    }
}
