using System;
using System.Collections.Generic;
using System.Linq;

namespace CSVM.Session.Career;

/// <summary>
/// The gang's standing with each faction, <see cref="Min"/> to <see cref="Max"/>, 0 for a faction never
/// moved. A met contract raises the employer's and lowers the target's by less, and the employer's other
/// enemies by less again. A failed one lowers the employer's. The <see cref="Tier"/> picks a faction's
/// value in the tunes' per-tier rows: an offer's fee, threat and support, negotiation points, port prices
/// and stock. The neutral tier changes nothing, so a career at 0 draws and prices as before.
/// </summary>
public sealed class Standing
{
    public const int Min = -100;
    public const int Max = 100;

    /// <summary>The lowest tier, at which a security company or nation becomes a rival (<see cref="Rivals.Review"/>).</summary>
    public const int Hated = 0;

    /// <summary>The tier of standing 0, whose rows leave every roll as it fell.</summary>
    public const int Neutral = 2;

    /// <summary>The trusted tier: richer offers and the support flight's chance.</summary>
    public const int Trusted = 4;

    /// <summary>The highest tier: the most dangerous work for the best fee, and a nation's own chain (<see cref="Broker.PostJobs"/>).</summary>
    public const int Honoured = 5;

    /// <summary>The dice stream a support flight's roll takes, keyed by the contract's seed. ⚠ Never the
    /// board's <c>"board"</c> stream: a draw there re-rolls every pinned seed's offer.</summary>
    public const string SupportStream = "support";

    private readonly Dictionary<string, int> _of = new(StringComparer.Ordinal);

    /// <summary>Every faction whose standing is off 0, by id.</summary>
    public IReadOnlyDictionary<string, int> All => _of;

    /// <summary>Called with the faction after every <see cref="Change"/>: <see cref="CareerState"/> points it at
    /// <see cref="Rivals.Review"/>, so every standing change, a save's replay included, reviews the rivals.</summary>
    internal Action<string>? Moved { get; set; }

    /// <summary>The tier of <paramref name="standing"/>, 0 (hated) to 5 (honoured): the count of
    /// <see cref="HeatTunes.StandingTierFloors"/> at or below it.</summary>
    public static int Tier(int standing, CareerTunes tunes) => tunes.Heat.StandingTierFloors.Count(f => standing >= f);

    /// <summary>The standing with <paramref name="faction"/>, 0 for none or one never moved.</summary>
    public int Of(string? faction) => faction != null && _of.TryGetValue(faction, out int v) ? v : 0;

    /// <summary>The tier of the standing with <paramref name="faction"/>.</summary>
    public int TierOf(string? faction, CareerTunes tunes) => Tier(Of(faction), tunes);

    /// <summary>Moves the standing with <paramref name="faction"/> by <paramref name="delta"/>, clamped; a null faction moves nothing.
    /// Then calls <see cref="Moved"/>, which can make the faction a rival or drop it.</summary>
    public void Change(string? faction, int delta)
    {
        if (faction == null)
        {
            return;
        }

        int v = Math.Clamp(Of(faction) + delta, Min, Max);
        if (v == 0)
        {
            _of.Remove(faction);
        }
        else
        {
            _of[faction] = v;
        }

        Moved?.Invoke(faction);
    }

    /// <summary>Applies a flown <paramref name="contract"/>: met, the employer gains <see cref="HeatTunes.StandingGain"/>,
    /// the target loses <see cref="HeatTunes.StandingTargetLoss"/>, each wave's militia on a unique contract. Failed, the employer loses
    /// <see cref="HeatTunes.StandingFailedLoss"/>, but for a tip, which is owed to nobody. A met tip adds 0 to <see cref="HeatTunes.StandingHeardMax"/> in its place, the lower of two draws.
    /// The contract's broker gains <see cref="CareerTunes.BrokerTrust"/> or loses as the employer does, and a broker who is the employer moves once. No other faction moves.</summary>
    public void Weigh(Contract contract, bool met, Factions factions, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(contract);
        ArgumentNullException.ThrowIfNull(factions);
        ArgumentNullException.ThrowIfNull(tunes);
        Change(contract.Broker, met ? tunes.BrokerTrust : contract.Tip ? 0 : -tunes.Heat.StandingFailedLoss);
        string? employer = contract.EmployerFaction == contract.Broker ? null : contract.EmployerFaction;
        if (!met)
        {
            Change(employer, contract.Tip ? 0 : -tunes.Heat.StandingFailedLoss);
            return;
        }

        var heard = CareerDice.For(contract.Seed, "heard");
        Change(employer, contract.Tip ? Math.Min(heard.Range(0, 0, tunes.Heat.StandingHeardMax), heard.Range(1, 0, tunes.Heat.StandingHeardMax)) : tunes.Heat.StandingGain);
        foreach (string? target in UniqueContracts.PresetOf(contract) is { } preset ? (IEnumerable<string?>)UniqueContracts.TargetsOf(preset) : new[] { contract.TargetFaction })
        {
            Change(target, -tunes.Heat.StandingTargetLoss);
        }
    }

    /// <summary>Applies an abandoned <paramref name="contract"/> (#504): the employer and the broker lose half of what a met one gains
    /// them in <see cref="Weigh"/>, rounded away from zero. A double-cross is not counted, as the board may hide it. No
    /// other faction moves, and a tip or a contract naming no employer moves nothing.</summary>
    public void Abandon(Contract contract, CareerTunes tunes)
    {
        ArgumentNullException.ThrowIfNull(contract);
        ArgumentNullException.ThrowIfNull(tunes);
        Lose(contract.EmployerFaction == contract.Broker ? null : contract.EmployerFaction, tunes.Heat.StandingGain);
        Lose(contract.Broker, tunes.BrokerTrust);

        void Lose(string? faction, int gain) => Change(faction, contract.Tip ? 0 : -(int)Math.Round(gain / 2.0, MidpointRounding.AwayFromZero));
    }
}
