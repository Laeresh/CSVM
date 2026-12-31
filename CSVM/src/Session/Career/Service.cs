using System;
using System.Linq;

namespace CSVM.Session.Career;

/// <summary>
/// The gang's militia service, owned by <see cref="CareerState"/> as <c>Service</c>: the other agreement beside the letter of marque, with
/// <see cref="Marque.Patron"/>. The gang owes <see cref="HeatTunes.ServiceSorties"/> met commissions a term, and the patron pays a share of
/// its weekly bills. Each week it posts an order to the moored port's board. A term short of its sorties stops the pay for the next, and a second one in a row ends the service.
/// </summary>
public sealed class Service
{
    private readonly CareerState _career;

    internal Service(CareerState career) => _career = career;

    /// <summary>The payday the running term ends on, null when the gang serves nobody. The setters here are the store's seam.</summary>
    public int? TermEnds { get; internal set; }

    /// <summary>The commissions met for the patron this term.</summary>
    public int Flown { get; internal set; }

    /// <summary>Whether the last term ended short, so this one pays nothing.</summary>
    public bool Unpaid { get; internal set; }

    /// <summary>The week the patron last posted an order, null before any this service.</summary>
    public int? Ordered { get; internal set; }

    /// <summary>The faction the gang serves, null for none.</summary>
    public string? Patron => TermEnds == null ? null : _career.Marque.Patron;

    /// <summary>What a patron pays each payday: its share of the wages and the zeppelin's upkeep.</summary>
    public int Aid => (int)Math.Round((_career.Hands.WageBill + _career.Zeppelin.WeeklyUpkeep) * Tunes.Heat.ServiceShare, MidpointRounding.AwayFromZero);

    private CareerTunes Tunes => _career.Tunes;

    /// <summary>Whether <paramref name="faction"/> would hire the gang: it likes the gang, which has signed nothing. A nation hires only in its own port.</summary>
    public bool Hires(string? faction) => _career.Marque.Patron == null && _career.Standing.TierOf(faction, Tunes) > Standing.Neutral
        && Factions.Shipped.Of(faction)?.Kind is { } kind
        && (kind is FactionKind.Corporation or FactionKind.SecurityCompany or FactionKind.Militia || faction == _career.Voyage.Moored.Nation);

    /// <summary>Starts the service with the patron just signed: a first term of three to four weeks, ending on a payday.</summary>
    internal void Begin() => (TermEnds, Flown, Unpaid, Ordered) = (_career.NextPayday + Tunes.Heat.ServiceDays - CareerTunes.DaysPerWeek, 0, false, null);

    /// <summary>Forgets the service, its patron gone.</summary>
    internal void Drop() => (TermEnds, Flown, Unpaid, Ordered) = (null, 0, false, null);

    /// <summary>The patron's share of this payday's bills, paid before they fall due.</summary>
    internal void Pay()
    {
        if (Patron is { } patron && !Unpaid)
        {
            _career.Ledger.Earn(_career.Day, LedgerCategory.Service, Aid, Factions.NameOf(patron));
        }
    }

    /// <summary>Closes the term on its last payday. Enough sorties start a paid one. Too few cost <see cref="HeatTunes.ServiceMissLoss"/> of the
    /// patron's standing and start an unpaid one, or end the service after an unpaid one.</summary>
    internal void CloseTerm()
    {
        if (Patron is not { } patron || _career.Day < TermEnds)
        {
            return;
        }

        bool missed = Flown < Tunes.Heat.ServiceSorties;
        bool over = missed && Unpaid;
        (TermEnds, Flown, Unpaid) = (_career.Day + Tunes.Heat.ServiceDays, 0, missed);
        if (over)
        {
            _career.Marque.Patron = null;
        }

        _career.Standing.Change(patron, missed ? -Tunes.Heat.ServiceMissLoss : 0);
    }

    /// <summary>Counts a <paramref name="contract"/> met for the patron, an order or any other commission of its. Returns whether it counted.</summary>
    internal bool Count(Contract contract, bool met)
    {
        bool counts = met && Patron != null && !contract.Tip && contract.EmployerFaction == Patron;
        Flown += counts ? 1 : 0;
        return counts;
    }

    /// <summary>Posts the patron's order for the week to the moored board until the term's sorties are flown. It posts at most one a week, none while one is open there or taken.</summary>
    internal void PostOrder()
    {
        if (Patron is not { } patron || Flown >= Tunes.Heat.ServiceSorties || Ordered == _career.Week || _career.Voyage.Held != null
            || _career.Jobs.ActiveContract?.Order == true || _career.Voyage.Board.Offers.Any(c => c.Order))
        {
            return;
        }

        var port = _career.Voyage.Moored;
        Ordered = _career.Week;
        _career.Voyage.Board.Post(ContractBoard.ServiceOrder(port, _career.Voyage.PortAt(port.Id)!.Seed, ContractBoard.ServiceIdBase - _career.Week, _career.Day,
            Factions.Shipped.Of(patron)!, _career.Standing.TierOf(patron, Tunes), Tunes));
    }
}
