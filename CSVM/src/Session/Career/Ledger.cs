using System;
using System.Collections.Generic;

namespace CSVM.Session.Career;

/// <summary>What a ledger entry is for, so the ledger page can total spending by kind.</summary>
public enum LedgerCategory
{
    ContractFee,
    Ammunition,
    Repair,
    Wages,
    Upkeep,
    DebtPayment,
    Interest,
    Arrears,

    /// <summary>Airframes, guns and engines bought at the port's market.</summary>
    Market,

    /// <summary>Anything the gang sold at the port.</summary>
    Sale,

    /// <summary>Armour and hardpoints bought as the hangar fits them.</summary>
    Fitting,

    /// <summary>A trip's fuel, paid at departure.</summary>
    Fuel,

    /// <summary>A near sortie's planes ferried home when they did not hook up on the zeppelin.</summary>
    Ferry,

    /// <summary>The employer's negotiated share of a sortie's stock fired and repairs, credited at the debrief.</summary>
    Expenses,

    /// <summary>A ransom paid to the gang for a captured zeppelin or a captive in the brig.</summary>
    Ransom,
    /// <summary>The cash raiders take when a base defence is lost.</summary>
    Plunder,

    /// <summary>The crew's shares of a contract's pay or a salvage sale under the Articles.</summary>
    Shares,

    /// <summary>A lawful port's weekly fee to look away from a wanted gang (<see cref="Notoriety.LawFee"/>).</summary>
    LawFee,

    /// <summary>What an event's answer earned, cost or added to the debt (<see cref="Jobs.AnswerEvent"/>).</summary>
    Event,

    /// <summary>An air race's stake and its purse (<see cref="ContractTunes.AirRacePurse"/>).</summary>
    Wager,

    /// <summary>The rations a payday in port buys for the crew the hold cannot feed (<see cref="Hands.Feed"/>).</summary>
    Provisions,

    /// <summary>What a letter of marque's patron pays for its enemies brought down (<see cref="Marque.Earned"/>).</summary>
    Bounty,

    /// <summary>The share of the weekly bills militia service pays (<see cref="Service.Pay"/>).</summary>
    Service,
}

/// <summary>One line of the ledger: the day, its kind, and how it moved cash and debt. A
/// positive <see cref="Cash"/> is money in; a positive <see cref="Debt"/> is more owed.</summary>
public readonly record struct LedgerEntry(int Day, LedgerCategory Category, int Cash, int Debt, string Note);

/// <summary>
/// The career's money in one place: cash, debt and every entry that moved them. Cash never goes
/// below zero. A payday the gang cannot cover adds the shortfall to the debt as arrears, so a
/// broke gang falls deeper into the moneylender's hands. A short instalment is reported to the
/// career, whose collectors (<see cref="Jobs.MissedInstalment"/>) come for the zeppelin.
/// </summary>
public sealed class Ledger
{
    private readonly List<LedgerEntry> _entries = new();

    public Ledger(int cash, int debt)
    {
        Cash = Math.Max(0, cash);
        Debt = Math.Max(0, debt);
    }

    public int Cash { get; private set; }

    public int Debt { get; private set; }

    public IReadOnlyList<LedgerEntry> Entries => _entries;

    /// <summary>Whether <paramref name="amount"/> can be spent from cash now.</summary>
    public bool CanAfford(int amount) => amount <= Cash;

    /// <summary>Money in, such as a contract fee.</summary>
    public void Earn(int day, LedgerCategory category, int amount, string note = "")
    {
        if (amount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "earn a non-negative amount");
        }

        Cash += amount;
        _entries.Add(new LedgerEntry(day, category, amount, 0, note));
    }

    /// <summary>A purchase the player chose. Refused, with nothing written, when cash cannot
    /// cover it.</summary>
    public bool TrySpend(int day, LedgerCategory category, int amount, string note = "")
    {
        if (amount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "spend a non-negative amount");
        }

        if (amount > Cash)
        {
            return false;
        }

        Cash -= amount;
        _entries.Add(new LedgerEntry(day, category, -amount, 0, note));
        return true;
    }

    /// <summary>A bill the gang must pay, such as wages. Whatever cash cannot cover becomes debt.</summary>
    public void Charge(int day, LedgerCategory category, int amount, string note = "")
    {
        if (amount <= 0)
        {
            return;
        }

        int paid = Math.Min(amount, Cash);
        Cash -= paid;
        _entries.Add(new LedgerEntry(day, category, -paid, 0, note));
        if (amount > paid)
        {
            Debt += amount - paid;
            _entries.Add(new LedgerEntry(day, LedgerCategory.Arrears, 0, amount - paid, note));
        }
    }

    /// <summary>Adds <paramref name="amount"/> to the debt with no cash moving, or takes it off when negative, never below none.</summary>
    public void Owe(int day, LedgerCategory category, int amount, string note = "")
    {
        int moved = Math.Max(amount, -Debt);
        if (moved != 0)
        {
            Debt += moved;
            _entries.Add(new LedgerEntry(day, category, 0, moved, note));
        }
    }

    /// <summary>Pays <paramref name="amount"/> off the debt from cash, never more than is owed, under
    /// <see cref="LedgerCategory.DebtPayment"/>. Refused, with nothing written, when cash cannot cover it.</summary>
    public bool PayDebt(int day, int amount, string note = "")
    {
        int paid = Math.Clamp(amount, 0, Debt);
        if (paid > Cash)
        {
            return false;
        }

        if (paid > 0)
        {
            Cash -= paid;
            Debt -= paid;
            _entries.Add(new LedgerEntry(day, LedgerCategory.DebtPayment, -paid, -paid, note));
        }

        return true;
    }

    /// <summary>The weekly debt service: interest on what is owed, then the instalment. Returns what
    /// of the instalment cash could not cover, 0 when it was paid in full or nothing is owed.</summary>
    public int ServiceDebt(int day, CareerTunes tunes)
    {
        if (Debt <= 0)
        {
            return 0;
        }

        int interest = (int)Math.Round(Debt * tunes.WeeklyInterestPercent / 100.0, MidpointRounding.AwayFromZero);
        if (interest > 0)
        {
            Debt += interest;
            _entries.Add(new LedgerEntry(day, LedgerCategory.Interest, 0, interest, string.Empty));
        }

        int instalment = Math.Min(tunes.DebtInstalment, Debt);
        int paid = Math.Min(instalment, Cash);
        PayDebt(day, paid);
        return instalment - paid;
    }

    /// <summary>Restores a saved ledger exactly, entries included.</summary>
    internal static Ledger Restore(int cash, int debt, IEnumerable<LedgerEntry> entries)
    {
        var ledger = new Ledger(cash, debt);
        ledger._entries.AddRange(entries);
        return ledger;
    }
}
