using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Session.Career;
using static CSVM.UI.Menu.Original.CareerWords;

namespace CSVM.UI.Menu.Original;

/// <summary>
/// The prizes the port's sale page settles, pure over the career's state. They are the found planes, the
/// captured zeppelins, the hold's crates and the brig, each row with its refusal, action and tag. The port page, <see cref="CareerPortPage"/>, keeps which found plane a KEEP IT asks about.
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
                lines.Add((Cells(null, Utils.Lines.Format("career.sell", name), state.Market.PlaneSalePrice(i)), state.Market.CanSellPlane(i) || kept.CanFly ? null : NoFlier, () => KeepFound(keep, index),
                    new[] { Utils.Lines.Format("career_market.sell_to_keep", name, kept.Build.Name), Utils.Lines.Text("career_market.it_is_sold_whole") }));
            }

            lines.Add((Blank(Utils.Lines.Text("career_market.cancel")), null, () =>
            {
                ask(null);
                return true;
            }, new[] { Utils.Lines.Text("career_market.keep_no_plane_yet"), Utils.Lines.Text("career_market.the_found_plane_waits") }));
            return lines;
        }

        for (int i = 0; i < state.Spoils.FoundPlanes.Count; i++)
        {
            int index = i;
            var plane = state.Spoils.FoundPlanes[i];
            var tag = new[]
            {
                Utils.Lines.Format("career_market.found_aboard_a_prize", plane.Build.Name),
                Utils.Lines.Format("career_market.in_its_stock_fit", career.AirframeLabel(plane.Build.Airframe)),
            };
            tag = state.HangarFull ? tag.Append(Utils.Lines.Text("career_market.the_deck_is_full_page")).ToArray() : tag;
            lines.Add((Cells(null, Utils.Lines.Format("career_market.sell_it", plane.Build.Name), state.Spoils.FoundPlaneSalePrice(i)), null, () => career.SellFoundPlane(index), tag));
            lines.Add((Blank(Utils.Lines.Format("career_market.keep_it", plane.Build.Name)), null, () => AskKeep(index), tag));
        }

        lines.AddRange(ZeppelinLines(career, state));
        foreach (var (kind, n) in state.Spoils.Crates.Where(c => c.Value > 0).OrderBy(c => c.Key))
        {
            int price = state.Market.CargoPrice(kind);
            var tag = new[]
            {
                Utils.Lines.Format("career_market.crate_s_in_the", Words(kind), n),
                Utils.Lines.Format("career_market.a_crate_here_base", Money(price), Money(Cargo.BasePrice(kind, state.Tunes))),
            };
            lines.Add((Cells(n, Utils.Lines.Format("career_market.crate_one", Words(kind)), price), null, () => career.SellCargo(kind, 1), tag));
            lines.Add((Cells(n, Utils.Lines.Format("career_market.crate_all", Words(kind)), n * price), null, () => career.SellCargo(kind, n), tag));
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

    /// <summary>Each captured zeppelin's three rows, SELL, RANSOM then KEEP, with what a press does and its tag; the sale page's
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
            string name = prize.Name ?? Utils.Lines.Text("career.zeppelin");
            var tag = new[] { Utils.Lines.Format("career.captured_zeppelin", prize.Title), Utils.Lines.Format("career_market.sold_for_or_ransomed", Money(prize.Price), Money(ransom)) };
            lines.Add((Cells(null, Utils.Lines.Format("career_market.zeppelin_sell", name), prize.Price), null, () => career.SettleZeppelinPrize(index, ransom: false), tag));
            lines.Add((Cells(null, Utils.Lines.Format("career_market.zeppelin_ransom", name), ransom), null, () => career.SettleZeppelinPrize(index, ransom: true), tag));
            if (state.Tunes.KeptZeppelinClasses.TryGetValue(prize.Node, out var kept))
            {
                int sale = (int)Math.Round(state.Zeppelin.ClassPrice(state.Zeppelin.Class) * state.Tunes.OldHullSaleShare, MidpointRounding.AwayFromZero);
                var keepTag = tag.Append(Utils.Lines.Format("career_market.keep_old_hull", Money(sale))).ToArray();
                lines.Add((Cells(null, Utils.Lines.Format("career_market.zeppelin_keep", name, CareerZeppelinContent.Title(kept)), sale), state.Spoils.KeepRefusal(index),
                    () => career.KeepZeppelinPrize(index), keepTag));
            }
        }

        return lines;
    }

    /// <summary>The first captive row's index in <see cref="Lines"/> with no found plane asking: past two rows a found
    /// plane and a crate kind, and a zeppelin's rows.</summary>
    public static int CaptiveTop(CareerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var spoils = state.Spoils;
        return (2 * (spoils.FoundPlanes.Count + spoils.Crates.Count(c => c.Value > 0)))
            + spoils.ZeppelinPrizes.Sum(p => state.Tunes.KeptZeppelinClasses.ContainsKey(p.Node) ? 3 : 2);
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
            string recruit = captive.Ace != null ? Utils.Lines.Text("career_market.recruit_the_rival_ace") : captive.Rank == CaptiveRank.Pilot ? Utils.Lines.Text("career_market.recruit_the_pilot") : Utils.Lines.Text("career_market.recruit_the_hand");
            var tag = CaptiveTip(state, captive, name, flew);
            lines.Add((Cells(null, Utils.Lines.Format("career_market.ransom", name), captive.Ransom), over, () => career.RansomCaptive(index), tag));
            lines.Add((Blank(recruit), over ?? (state.Hands.QuartersFull ? QuartersFull : null), () => career.RecruitCaptive(index), tag));
            lines.Add((Blank(flew == null ? Utils.Lines.Text("career.release") : Utils.Lines.Format("career_market.release_to", flew)), over, () => career.ReleaseCaptive(index), tag));
        }

        return lines;
    }

    // A row with no count and no price, only its name.
    private static string Blank(string name) => string.Join('\t', string.Empty, name, string.Empty);

    // A captive's tag: what it was and whom it flew for, and what recruiting and releasing it do, which its rows do not say.
    private static string[] CaptiveTip(CareerState state, Captive captive, string name, string? flew)
    {
        var t = state.Tunes;
        bool ace = captive.Ace != null;
        var lines = new List<string>
        {
            name,
            (ace ? Utils.Lines.Text("career_market.a_rivals_named_ace") : captive.Rank == CaptiveRank.Pilot ? Utils.Lines.Text("career_market.a_prizes_captain") : Utils.Lines.Text("career_market.one_of_a_prizes")) + (flew == null ? string.Empty : ", " + flew),
            captive.Rank == CaptiveRank.Pilot ? Utils.Lines.Format("career_market.recruit_a_pilot_at", t.CaptiveRecruitMorale)
                : Utils.Lines.Format("career_market.recruit_a_ground_hand", t.CaptiveRecruitMorale),
            flew == null
                ? Utils.Lines.Format("career_market.release_fame", t.CaptiveReleaseFame)
                : Utils.Lines.Format("career_market.release_standing_fame", t.CaptiveReleaseStanding, t.CaptiveReleaseFame),
        };
        if (ace)
        {
            lines.Add(Utils.Lines.Format("career_market.grudge_on_a_recruit", t.CaptiveRecruitGrudge, t.CaptiveReleaseGrudgeCut));
        }

        return lines.ToArray();
    }
}
