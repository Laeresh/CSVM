using System;
using System.Collections.Generic;
using CSVM.Bindings;

namespace CSVM.Session.Career;

/// <summary>One order a wingman obeyed: which wingman, the order, and the captain's target. The target
/// is null for every order but Attack my target, and for that one when the captain had none.</summary>
public readonly record struct ObeyedOrder(int Wingman, FlightOrder Order, object? Target);

/// <summary>The captain's orders to a sortie's AI wingmen and each wingman's standing order, engine-free.
/// Every wingman obeys every order after its Talker delay (wingmen-market decision 22), in the order given, except
/// that a Hothead ignores Cover. Use rockets stands beside the targeting order rather than
/// replacing it, and a second one withdraws it. <see cref="CareerDirector"/> applies what comes due to the aircraft.</summary>
public sealed class FlightOrders
{
    private readonly CareerTunes _tunes;
    private readonly List<Wingman> _wingmen = new();

    public FlightOrders(CareerTunes tunes) => _tunes = tunes;

    /// <summary>How many wingmen take orders.</summary>
    public int Count => _wingmen.Count;

    /// <summary>The order a wingman starts on: Cover, the decoded wingman's formation escort. A
    /// Hothead, who never covers, starts on Engage at will.</summary>
    public static FlightOrder StartingOrder(bool hothead) => hothead ? FlightOrder.EngageAtWill : FlightOrder.CoverMe;

    /// <summary>Adds a wingman of <paramref name="talker"/> on its starting order. Returns its index.</summary>
    public int Add(int talker, bool hothead)
    {
        _wingmen.Add(new Wingman(talker, hothead) { Order = StartingOrder(hothead) });
        return _wingmen.Count - 1;
    }

    /// <summary>Takes wingman <paramref name="wingman"/> out of the flight with its pending orders; later wingmen move down one index.</summary>
    public void Remove(int wingman) => _wingmen.RemoveAt(wingman);

    /// <summary>The targeting order a wingman stands on: never <see cref="FlightOrder.UseRockets"/>.</summary>
    public FlightOrder Order(int wingman) => _wingmen[wingman].Order;

    /// <summary>Whether Use rockets stands for a wingman: each one it obeys turns it on or off.</summary>
    public bool Rockets(int wingman) => _wingmen[wingman].Rockets;

    /// <summary>The wingman's Talker, which also sets its Cover break-off.</summary>
    public int Talker(int wingman) => _wingmen[wingman].Talker;

    /// <summary>Gives <paramref name="order"/> at sim second <paramref name="now"/>; each wingman obeys
    /// after its delay, a Hothead dropping Cover. Returns how many will obey.</summary>
    public int Give(FlightOrder order, float now, object? target = null)
    {
        int obeying = 0;
        foreach (var wingman in _wingmen)
        {
            if (order == FlightOrder.CoverMe && wingman.Hothead)
                continue;
            wingman.Pending.Enqueue((now + _tunes.Sortie.OrderDelay(wingman.Talker), order, target));
            obeying++;
        }

        return obeying;
    }

    /// <summary>The orders come due by <paramref name="now"/>, each already on its wingman's standing
    /// order, in the order given per wingman.</summary>
    public IReadOnlyList<ObeyedOrder> Due(float now)
    {
        List<ObeyedOrder>? due = null;
        for (int i = 0; i < _wingmen.Count; i++)
        {
            var wingman = _wingmen[i];
            while (wingman.Pending.TryPeek(out var next) && next.At <= now)
            {
                wingman.Pending.Dequeue();
                if (next.Order == FlightOrder.UseRockets)
                    wingman.Rockets = !wingman.Rockets;
                else
                    wingman.Order = next.Order;
                (due ??= new List<ObeyedOrder>()).Add(new ObeyedOrder(i, next.Order, next.Target));
            }
        }

        return due ?? (IReadOnlyList<ObeyedOrder>)Array.Empty<ObeyedOrder>();
    }

    private sealed class Wingman
    {
        public Wingman(int talker, bool hothead)
        {
            Talker = talker;
            Hothead = hothead;
        }

        public int Talker { get; }

        public bool Hothead { get; }

        public FlightOrder Order { get; set; }

        public bool Rockets { get; set; }

        public Queue<(float At, FlightOrder Order, object? Target)> Pending { get; } = new();
    }
}
