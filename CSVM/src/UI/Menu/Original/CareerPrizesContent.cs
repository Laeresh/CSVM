using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Session.Career;
using static CSVM.UI.Menu.Original.CareerWords;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The prizes the port's sale page settles, pure over the career's state. They are the found planes, the
/// captured zeppelins, the hold's crates and the brig, each row with its refusal, action and tag. The
/// counts stand over them. The port page, <see cref="CareerPortPage"/>, keeps which found plane a KEEP IT asks about.
/// </summary>
internal static class CareerPrizesContent
{
    /// <summary>The found plane <paramref name="keeping"/> names while it still waits, else null.</summary>
    public static int? Keeping(CareerState state, int? keeping) => keeping is { } found && found < state.Spoils.FoundPlanes.Count ? found : null;

    /// <summary>The sale page's rows above the sales, each with what a press does and its tag. They are the found
    /// planes, the captured zeppelins, the hold's crates by kind and the brig. While <paramref name="keeping"/>
    /// asks, the rows are the gang planes to sell for room, then CANCEL. The asking starts and ends
    /// through <paramref name="ask"/>, with a found plane or null.</summary>
    public static List<(string Text, string? Why, Func<bool> Act, string[] Tag)> Lines(CareerFeature career, CareerState state, int? keeping, Action<int?> ask)
    {
        ArgumentNullException.ThrowIfNull(career);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(ask);
        var lines = new List<(string Text, string? Why, Func<bool> Act, string[] Tag)>();
        if (keeping is { } keep)
        {
            var kept = state.Spoils.FoundPlanes[keep];
            for (int i = 0; i < state.Planes.Count; i++)
            {
                int index = i;
                string name = state.Planes[i].Build.Name;
                lines.Add((Cells(null, "SELL " + name, state.Market.PlaneSalePrice(i)), state.Market.CanSellPlane(i) || kept.CanFly ? null : NoFlier, () => KeepFound(keep, index),
                    new[] { "Sell " + name + " to keep " + kept.Build.Name, "It is sold whole." }));
            }

            lines.Add((Blank("CANCEL"), null, () =>
            {
                ask(null);
                return true;
            }, new[] { "Keep no plane yet", "The found plane waits." }));
            return lines;
        }

        for (int i = 0; i < state.Spoils.FoundPlanes.Count; i++)
        {
            int index = i;
            var plane = state.Spoils.FoundPlanes[i];
            var tag = new[]
            {
                plane.Build.Name + ", found aboard a prize",
                career.AirframeLabel(plane.Build.Airframe) + " in its stock fit",
                state.HangarFull ? "The deck is full: KEEP IT sells a plane." : "There is room for it on the deck.",
            };
            lines.Add((Cells(null, plane.Build.Name + ": SELL IT", state.Spoils.FoundPlaneSalePrice(i)), null, () => career.SellFoundPlane(index), tag));
            lines.Add((Blank(plane.Build.Name + ": KEEP IT"), null, () => AskKeep(index), tag));
        }

        lines.AddRange(ZeppelinLines(career, state));
        foreach (var (kind, n) in state.Spoils.Crates.Where(c => c.Value > 0).OrderBy(c => c.Key))
        {
            int price = state.Market.CargoPrice(kind);
            var tag = new[]
            {
                string.Format(CultureInfo.InvariantCulture, "{0}, {1} crate(s) in the hold", Words(kind), n),
                string.Format(CultureInfo.InvariantCulture, "{0} a crate here, base {1}", Money(price), Money(Cargo.BasePrice(kind, state.Tunes))),
            };
            lines.Add((Cells(n, Words(kind) + " crate", price), null, () => career.SellCargo(kind, 1), tag));
            lines.Add((Cells(n, Words(kind) + ", ALL", n * price), null, () => career.SellCargo(kind, n), tag));
        }

        lines.AddRange(CaptiveLines(career, state));
        return lines;

        // KEEP IT: kept at once with room on the deck, else the page asks which gang plane to sell.
        bool AskKeep(int found)
        {
            if (!state.HangarFull)
            {
                return career.KeepFoundPlane(found);
            }

            ask(found);
            return true;
        }

        // Keeps found plane found for gang plane sell's room; the page's sales come back once it is kept.
        bool KeepFound(int found, int sell)
        {
            bool kept = career.KeepFoundPlane(found, sell);
            if (kept)
            {
                ask(null);
            }

            return kept;
        }
    }

    /// <summary>Each captured zeppelin's two rows, SELL then RANSOM, with what a press does and its tag; the sale page's
    /// and the logbook's Zeppelin tab's.</summary>
    public static List<(string Text, string? Why, Func<bool> Act, string[] Tag)> ZeppelinLines(CareerFeature career, CareerState state)
    {
        ArgumentNullException.ThrowIfNull(career);
        ArgumentNullException.ThrowIfNull(state);
        var lines = new List<(string Text, string? Why, Func<bool> Act, string[] Tag)>();
        for (int i = 0; i < state.Spoils.ZeppelinPrizes.Count; i++)
        {
            int index = i;
            var prize = state.Spoils.ZeppelinPrizes[i];
            int ransom = prize.Ransom(state.Tunes);
            var tag = new[] { "Captured zeppelin " + prize.Node, "Sold for " + Money(prize.Price) + " or ransomed for " + Money(ransom) };
            lines.Add((Cells(null, "Zeppelin: SELL", prize.Price), null, () => career.SettleZeppelinPrize(index, ransom: false), tag));
            lines.Add((Cells(null, "Zeppelin: RANSOM", ransom), null, () => career.SettleZeppelinPrize(index, ransom: true), tag));
        }

        return lines;
    }

    /// <summary>The first captive row's index in <see cref="Lines"/> with no found plane asking: past two rows a found
    /// plane, a zeppelin and a crate kind.</summary>
    public static int CaptiveTop(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var spoils = state.Spoils;
        return 2 * (spoils.FoundPlanes.Count + spoils.ZeppelinPrizes.Count + spoils.Crates.Count(c => c.Value > 0));
    }

    /// <summary>Each captive's three rows, RANSOM, RECRUIT then RELEASE, with what a press does and its tag; the sale
    /// page's and the logbook's Crew tab's.</summary>
    public static List<(string Text, string? Why, Func<bool> Act, string[] Tag)> CaptiveLines(CareerFeature career, CareerState state)
    {
        ArgumentNullException.ThrowIfNull(career);
        ArgumentNullException.ThrowIfNull(state);
        var lines = new List<(string Text, string? Why, Func<bool> Act, string[] Tag)>();

        // Each captive's RANSOM with its name, RECRUIT naming what joins (a rival's named ace) and RELEASE
        // naming whom it flew for. The action leads, so a long name scrolls in its cell. Refusals: the career over, full quarters.
        string? over = state.Finished ? CareerFeature.Over : null;
        for (int i = 0; i < state.Spoils.Captives.Count; i++)
        {
            int index = i;
            var captive = state.Spoils.Captives[i];
            string name = captive.Name(career.Names);
            string? flew = Factions.Shipped.Of(captive.Faction)?.Name ?? captive.Faction;
            string joins = captive.Ace != null ? "the rival ace" : captive.Rank == CaptiveRank.Pilot ? "the pilot" : "the hand";
            var tag = CaptiveTip(state, captive, name, flew);
            lines.Add((Cells(null, "RANSOM " + name, captive.Ransom), over, () => career.RansomCaptive(index), tag));
            lines.Add((Blank("RECRUIT " + joins), over ?? (state.Hands.QuartersFull ? QuartersFull : null), () => career.RecruitCaptive(index), tag));
            lines.Add((Blank(flew == null ? "RELEASE" : "RELEASE to " + flew), over, () => career.ReleaseCaptive(index), tag));
        }

        return lines;
    }

    /// <summary>The sale page's right page lines: the crates and the brig against their caps. Under them stands
    /// what <paramref name="keeping"/> asks, or that a prize waits.</summary>
    public static List<string> Counts(CareerState state, int? keeping)
    {
        ArgumentNullException.ThrowIfNull(state);
        var lines = new List<string>
        {
            string.Format(CultureInfo.InvariantCulture, "Cargo hold: {0} of {1} crates", state.Spoils.CrateCount, state.Zeppelin.CargoHoldCap),
            string.Format(CultureInfo.InvariantCulture, "Brig: {0} of {1} captives", state.Spoils.Captives.Count, state.Zeppelin.BrigCap),
        };
        if (keeping is { } keep)
        {
            lines.Add("Sell a plane to keep " + state.Spoils.FoundPlanes[keep].Build.Name + ".");
        }
        else if (state.Spoils.PrizePending)
        {
            lines.Add("Settle each prize to take a contract.");
        }

        return lines;
    }

    // A row with no count and no price, only its name.
    private static string Blank(string name) => string.Join('\t', string.Empty, name, string.Empty);

    // A captive's tag: what it was, and what recruiting and releasing it do, which its rows do not say.
    private static string[] CaptiveTip(CareerState state, Captive captive, string name, string? flew)
    {
        var t = state.Tunes;
        bool ace = captive.Ace != null;
        var lines = new List<string>
        {
            name,
            ace ? "A rival's named ace" : captive.Rank == CaptiveRank.Pilot ? "A prize's captain" : "One of a prize's crew",
            string.Format(CultureInfo.InvariantCulture, "Recruit: a {0} at morale {1}", captive.Rank == CaptiveRank.Pilot ? "pilot" : "ground hand", t.CaptiveRecruitMorale),
            flew == null
                ? string.Format(CultureInfo.InvariantCulture, "Release: +{0} fame", t.CaptiveReleaseFame)
                : string.Format(CultureInfo.InvariantCulture, "Release: +{0} standing, +{1} fame", t.CaptiveReleaseStanding, t.CaptiveReleaseFame),
        };
        if (ace)
        {
            lines.Add(string.Format(CultureInfo.InvariantCulture, "Grudge +{0} on a recruit, -{1} on a release", t.CaptiveRecruitGrudge, t.CaptiveReleaseGrudgeCut));
        }

        return lines.ToArray();
    }
}
