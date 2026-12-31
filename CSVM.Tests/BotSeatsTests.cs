using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Flight.Hangar;
using CSVM.Mech3;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using CSVM.Net;
using CSVM.Session.Roster;
using CSVM.Spec;
using Xunit;

namespace CSVM.Tests;

/// <summary>What a host makes of its bots. The tier offsets a rolled personality, and a Random
/// plane resolves to a stock airframe the roster carries to a guest. Callsigns are drawn once each
/// from the shipped pilot names, within the Callsign box's 12 characters.</summary>
[Trait("Tier", "Quick")]
public sealed class BotSeatsTests
{
    private static readonly Messages Names = Messages.ParseExtracted("""
        { "entries": [
          { "key": "MSG_PLAYER_NAME", "id": 13000, "value": "Zachary" },
          { "key": "MSG_JACK_NAME", "id": 13001, "value": "Jack" },
          { "key": "MSG_BJOHN_NAME", "id": 13004, "value": "Big John" },
          { "key": "MSG_TEX_NAME", "id": 13005, "value": "Tex" },
          { "key": "MSG_GETAWAY_NAME", "id": 13011, "value": "Getaway Plane" },
          { "key": "MSG_SSCRAWFORD_NAME", "id": 13012, "value": "Show Stopper Crawford" },
          { "key": "MSG_SIRWINTHROP_NAME", "id": 13018, "value": "Sir Charles Emmett Winthrop" },
          { "key": "MSG_BJ_HOWARD_NAME", "id": 13022, "value": "Big John Howard" }
        ] }
        """);

    [Fact]
    public void AnAceFliesItsPersonalityTwoUpAndANoviceTwoDownClampedToZeroAndNine()
    {
        for (uint draw = 0; draw < 5; draw++)
        {
            var personality = BotSeats.Personality(draw);
            int[] authored = Slots(personality);
            Assert.Equal(authored.Select(r => Math.Min(9, r + 2)), Slots(BotSeats.Ratings(personality, NetBotSkill.Ace)));
            Assert.Equal(authored.Select(r => Math.Max(0, r - 2)), Slots(BotSeats.Ratings(personality, NetBotSkill.Novice)));
            Assert.Equal(authored, Slots(BotSeats.Ratings(personality, NetBotSkill.Veteran)));
        }

        // The first authored row, worked through: its steady hand of 1 floors at 0 for a novice.
        Assert.Equal(new[] { 7, 9, 7, 5, 4, 3, 6, 6, 6 }, Slots(BotSeats.Ratings(BotSeats.Personality(0), NetBotSkill.Ace)));
        Assert.Equal(new[] { 3, 5, 3, 1, 0, 0, 2, 2, 2 }, Slots(BotSeats.Ratings(BotSeats.Personality(0), NetBotSkill.Novice)));
        var high = new AiSkillVector { DareDevil = 8, NaturalTouch = 9 };
        Assert.Equal(9, BotSeats.Ratings(high, NetBotSkill.Ace).DareDevil);
        Assert.Equal(9, BotSeats.Ratings(high, NetBotSkill.Ace).NaturalTouch);
        Assert.Null(BotSeats.Ratings(high, NetBotSkill.Ace).DeadEye);
    }

    [Fact]
    public void ABotsRatingsFollowFromItsSeatAndItsTierAlone()
    {
        // Every machine asks for itself and must read what the host's pilot flies, so a second read is the first again.
        var seats = Enumerable.Range(1, NetSeats.MaxPlayers - 1).ToList();
        var personalities = seats.Select(s => BotSeats.RatingsOf(s, NetBotSkill.Veteran)).ToList();
        Assert.Equal(personalities, seats.Select(s => BotSeats.RatingsOf(s, NetBotSkill.Veteran)));
        Assert.Equal(personalities.Select(p => BotSeats.Ratings(p, NetBotSkill.Ace)), seats.Select(s => BotSeats.RatingsOf(s, NetBotSkill.Ace)));

        // Fifteen bots on one seed fly all five personalities, not one.
        Assert.Equal(
            Enumerable.Range(0, 5).Select(r => string.Join(",", Slots(BotSeats.Personality((uint)r)))).Order(StringComparer.Ordinal),
            personalities.Select(p => string.Join(",", Slots(p))).Distinct().Order(StringComparer.Ordinal));
    }

    [Fact]
    public void ATierIsDifficultysOwnNumberAndTakesNoTeamGate()
    {
        Assert.Equal(Difficulty.Normal, (int)NetBotSkill.Novice);
        Assert.Equal(Difficulty.Hard, (int)NetBotSkill.Veteran);
        Assert.Equal(Difficulty.Hardest, (int)NetBotSkill.Ace);

        // ABLE-TO-FAIL CONTROL: the gated reading spares the player's side, which a bot's offset does not.
        Assert.Equal(5, Difficulty.SkillRatingForSpawn(5, Flight.Weapons.AimAssist.PlayerTeam, false, null, Difficulty.Hardest));
        Assert.Equal(7, Difficulty.ShiftRating(5, Difficulty.Hardest));
    }

    [Fact]
    public void EachPersonalityIsOneDrawInFive()
    {
        var counts = new int[5];
        var rows = Enumerable.Range(0, 5).Select(r => string.Join(",", Slots(BotSeats.Personality((uint)r)))).ToList();
        Assert.Equal(5, rows.Distinct().Count());
        for (uint draw = 0; draw < 10_000; draw++)
        {
            counts[rows.IndexOf(string.Join(",", Slots(BotSeats.Personality(draw))))]++;
        }

        Assert.All(counts, count => Assert.Equal(2_000, count));
        Assert.Equal(Enumerable.Repeat(4, 9), Slots(BotSeats.Personality(4)));
    }

    [Fact]
    public void RandomResolvesToAStockAirframeAndANamedPlaneIsKept()
    {
        var bots = Enumerable.Repeat(new VsBotEntry(null, NetBotSkill.Veteran, 0, ""), 40)
            .Append(new VsBotEntry("player_fury", NetBotSkill.Ace, 3, "Red")).ToArray();

        var seated = BotSeats.Resolve(bots, Array.Empty<string>(), Array.Empty<string>(), new Random(5));

        Assert.All(seated.Take(40), bot => Assert.Contains(bot.Plane, StockAirframes.Nodes));
        Assert.True(seated.Take(40).Select(bot => bot.Plane).Distinct().Count() > 5, "Random draws over the field, not one plane");
        Assert.Equal(("player_fury", NetBotSkill.Ace, 3, "Red"), (seated[^1].Plane, seated[^1].Skill, seated[^1].Team, seated[^1].Callsign));
        Assert.All(seated, bot => Assert.Contains((bot.Militia, bot.Plane), BotSeats.Pairs));
    }

    // The table's own pairs: Fortune Hunter flies all eleven airframes, the other twelve twenty-one
    // between them, and a Random plane draws each at equal odds.
    [Fact]
    public void RandomDrawsEveryMilitiaAirframePairAtEqualOdds()
    {
        Assert.Equal(32, BotSeats.Pairs.Count);
        Assert.Equal(BotSeats.Pairs.Count, BotSeats.Pairs.Distinct().Count());
        var rng = new Random(11);
        var counts = BotSeats.Pairs.ToDictionary(pair => pair, _ => 0);
        for (int i = 0; i < 32_000; i++)
        {
            counts[BotSeats.DrawPair(null, false, rng)!.Value]++;
        }

        Assert.All(counts.Values, count => Assert.InRange(count, 850, 1150));
    }

    // A picked plane rolls a militia among those that fly it, and only those.
    [Fact]
    public void APickedPlaneRollsOnlyTheMilitiasThatFlyIt()
    {
        foreach (string node in StockAirframes.Nodes)
        {
            var flying = InstantAction.Militias
                .Where(m => m.Aircraft.Any(a => InstantAction.PlaneNodeFor(a) == node))
                .Select(m => m.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
            var bots = Enumerable.Repeat(new VsBotEntry(node, NetBotSkill.Veteran, 0, "x"), 200).ToArray();

            var seated = BotSeats.Resolve(bots, Array.Empty<string>(), Array.Empty<string>(), new Random(node.Length));

            Assert.All(seated, bot => Assert.Equal(node, bot.Plane));
            Assert.Equal(flying, seated.Select(bot => InstantAction.Militias[bot.Militia].Name).Distinct()
                .OrderBy(n => n, StringComparer.Ordinal).ToArray());
        }

        var fury = BotSeats.Resolve(new[] { new VsBotEntry("player_fury", NetBotSkill.Veteran, 0, "x") },
            Array.Empty<string>(), Array.Empty<string>(), new Random(2));
        Assert.Contains(InstantAction.Militias[fury[0].Militia].Name, new[] { "Black Swan", "Fortune Hunter", "Hughes Aviation", "Studio Security" });
    }

    // A bot speaks in its militia's accent; Fortune Hunter's 12 is re-rolled over the wingman range.
    [Fact]
    public void ABotTakesItsMilitiasAccentAndFortuneHuntersIsReRolled()
    {
        var bots = Enumerable.Repeat(new VsBotEntry(null, NetBotSkill.Veteran, 0, "x"), 400).ToArray();
        var seated = BotSeats.Resolve(bots, Array.Empty<string>(), Array.Empty<string>(), new Random(23));

        foreach (var bot in seated)
        {
            var militia = InstantAction.Militias[bot.Militia];
            if (militia.Name == InstantAction.PlayerMilitia)
            {
                Assert.InRange(bot.Accent, 12, 16);
            }
            else
            {
                Assert.Equal(militia.AccentId, bot.Accent);
            }
        }

        Assert.Equal(5, seated.Where(b => InstantAction.Militias[b.Militia].Name == InstantAction.PlayerMilitia)
            .Select(b => b.Accent).Distinct().Count());
    }

    // A race seat takes the race's arms whatever its militia or a named fit. Out of a race the militia
    // def arms a bot unless --loadout= names a fit.
    [Fact]
    public void ARaceSeatTakesTheRacesArmsWhateverItsMilitia()
    {
        foreach (bool named in new[] { false, true })
        {
            foreach (bool militia in new[] { false, true })
            {
                Assert.Equal(SeatArms.Race, BotSeats.ArmsFor(racing: true, named, militia));
            }
        }

        // ABLE-TO-FAIL CONTROL: the same militia bot out of a race flies its def's weapons.
        Assert.Equal(SeatArms.MilitiaDef, BotSeats.ArmsFor(racing: false, loadoutNamed: false, militiaWeapons: true));
        Assert.Equal(SeatArms.Stock, BotSeats.ArmsFor(racing: false, loadoutNamed: true, militiaWeapons: true));
        Assert.Equal(SeatArms.Stock, BotSeats.ArmsFor(racing: false, loadoutNamed: false, militiaWeapons: false));
    }

    // The roster reader's bounds are the table's: every row a bot draws, and every accent it speaks.
    [Fact]
    public void TheRosterBoundsHoldEveryMilitiaAndAccentABotDraws()
    {
        Assert.Equal(InstantAction.Militias.Count, NetSeat.MilitiaRows);
        Assert.Null(InstantAction.MilitiaAt(NetSeat.Unset));
        Assert.Null(InstantAction.MilitiaAt((byte)NetSeat.MilitiaRows));
        var accents = Enumerable.Range(0, 5)
            .SelectMany(draw => InstantAction.Militias.Select(m => WavePilots.AccentId(m.AccentId, (uint)draw)));
        Assert.Equal(NetSeat.MaxAccent, accents.Max());
        Assert.Equal(InstantAction.Airframes.Select(a => a.Name), InstantAction.Militias.Single(m => m.Name == InstantAction.PlayerMilitia).Aircraft);
    }

    // Zeppelin vs Zeppelin holds one torpedo bot a team. A team's later roll of the Black Hat
    // Warhawk is re-rolled, so a field of Warhawks seats one per team.
    [Fact]
    public void ZvzSeatsAtMostOneTorpedoBotPerTeam()
    {
        var bots = Enumerable.Range(0, 12)
            .Select(i => new VsBotEntry(i % 3 == 0 ? null : "player_warhawk", NetBotSkill.Veteran, 1 + (i % 2), "x")).ToArray();
        int capOffDoubles = 0;
        for (int seed = 0; seed < 200; seed++)
        {
            var capped = BotSeats.Resolve(bots, Array.Empty<string>(), Array.Empty<string>(), new Random(seed), oneTorpedoPerTeam: true);
            Assert.All(capped.GroupBy(bot => bot.Team), team => Assert.InRange(team.Count(bot => BotSeats.IsTorpedoPair(bot.Militia, bot.Plane)), 0, 1));

            var free = BotSeats.Resolve(bots, Array.Empty<string>(), Array.Empty<string>(), new Random(seed));
            capOffDoubles += free.GroupBy(bot => bot.Team).Any(team => team.Count(bot => BotSeats.IsTorpedoPair(bot.Militia, bot.Plane)) > 1) ? 1 : 0;
        }

        // ABLE-TO-FAIL CONTROL: with the cap off, the same field seats two Black Hat Warhawks on one team.
        Assert.True(capOffDoubles > 0, "the uncapped roll seats a second torpedo bot on a team");
        Assert.True(BotSeats.IsTorpedoPair(0, "player_warhawk"));
        Assert.Single(BotSeats.Pairs, pair => BotSeats.IsTorpedoPair(pair.Militia, pair.Plane));
    }

    // The data behind the rule. Of every pair's militia def, only Black Hat's Warhawk carries a
    // torpedo. A def is the plain flight rather than an _N one, and a pair with no def gets none.
    [ExtractedDataFact]
    public void OnlyTheBlackHatWarhawksDefCarriesTorpedoes()
    {
        var zrdr = TestZrdr.Root;
        var defs = VehicleDefs.Load(zrdr);
        var patterns = MilitiaPaint.PatternByMilitia(zrdr, Messages.FromExtracted(Path.Combine(TestData.ExtractedRoot!, "messages.json")));
        var torpedoes = new List<string>();
        int withDef = 0;
        foreach (var (militia, plane) in BotSeats.Pairs)
        {
            string? pattern = MilitiaPaint.PatternFor(patterns, InstantAction.Militias[militia].Name);
            if (pattern == null || defs.MilitiaDefFor(pattern, plane) is not { } def)
            {
                continue;
            }

            withDef++;
            if (defs.WeaponsOf(def).Any(slot => slot.WeaponId == "wep_14"))
            {
                torpedoes.Add(def);
            }
        }

        Assert.Equal(new[] { "bhatwarhawk" }, torpedoes);
        Assert.Equal(19, withDef);
        Assert.Equal("blakepeace", defs.MilitiaDefFor("blake", "player_peacemaker"));
        Assert.Equal("bhatbrigand", defs.MilitiaDefFor("blackhat", "player_brigand"));
        Assert.Null(defs.MilitiaDefFor("sactrust", "player_warhawk"));
    }

    [Fact]
    public void TheSameSeedSeatsTheSameField()
    {
        var bots = Enumerable.Repeat(new VsBotEntry(null, NetBotSkill.Veteran, 0, ""), 6).ToArray();
        var pool = BotSeats.CallsignPool(Names);

        Assert.Equal(BotSeats.Resolve(bots, Array.Empty<string>(), pool, new Random(9)),
            BotSeats.Resolve(bots, Array.Empty<string>(), pool, new Random(9)));
    }

    [Fact]
    public void ThePoolHoldsThePeoplesNamesCutToTheirLastWordsWithinTwelve()
    {
        var pool = BotSeats.CallsignPool(Names);

        // A long name drops words from the front, so it keeps its surname. Zachary is the
        // player's own character, and Getaway Plane names an aeroplane.
        Assert.Equal(new[] { "Jack", "Big John", "Tex", "Crawford", "Winthrop", "John Howard" }, pool);
        Assert.Equal("Abcdefghijkl", BotSeats.CutName("Q Abcdefghijklmnop"));
        Assert.Equal("Tex", BotSeats.CutName("  Tex "));
        Assert.Equal("Crawford", BotSeats.CutName("Show Stopper Crawford"));
        Assert.Equal("Black Swan", BotSeats.CutName("The Black Swan"));
    }

    [Fact]
    public void CallsignsAreDrawnOnceSkipThePeoplesNamesAndFallBackWhenSpent()
    {
        var pool = BotSeats.CallsignPool(Names);
        var bots = Enumerable.Repeat(new VsBotEntry(null, NetBotSkill.Veteran, 0, ""), 6)
            .Prepend(new VsBotEntry("player_fury", NetBotSkill.Ace, 0, "Crawford"))
            .ToArray();

        var seated = BotSeats.Resolve(bots, new[] { "P1", "TEX" }, pool, new Random(3));
        var names = seated.Select(bot => bot.Callsign).ToArray();

        Assert.Equal("Crawford", names[0]);
        Assert.Equal(names.Length, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.DoesNotContain("Tex", names, StringComparer.OrdinalIgnoreCase);
        Assert.All(names, name => Assert.InRange(name.Length, 1, BotSeats.CallsignLimit));
        // Four pool names are free once Tex and Crawford are taken, so the last two bots take
        // the "Bot <n>" fallback by place.
        Assert.Equal(new[] { "Big John", "Jack", "John Howard", "Winthrop" }, names.Skip(1).Take(4).OrderBy(n => n, StringComparer.Ordinal));
        Assert.Equal(new[] { "Bot 6", "Bot 7" }, names.Skip(5));
    }

    [Fact]
    public void AHostsNamedCallsignIsCutAsTheBoxCutsIt()
    {
        var seated = BotSeats.Resolve(new[] { new VsBotEntry(null, NetBotSkill.Veteran, 0, "The Red Baroness") },
            Array.Empty<string>(), Array.Empty<string>(), new Random(1));

        Assert.Equal("The Red Baro", Assert.Single(seated).Callsign);
    }

    [ExtractedDataFact]
    public void TheShippedPoolSeatsAFullFieldOfDistinctNames()
    {
        var pool = BotSeats.CallsignPool(Messages.FromExtracted(Path.Combine(TestData.ExtractedRoot!, "messages.json")));

        Assert.Equal(28, pool.Count);
        Assert.Equal(pool.Count, pool.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(pool, name => Assert.InRange(name.Length, 1, BotSeats.CallsignLimit));
        Assert.Contains("Winthrop", pool);
        Assert.DoesNotContain("Zachary", pool);
        Assert.DoesNotContain(pool, name => name.Contains("Plane", StringComparison.Ordinal));
        Assert.True(pool.Count >= NetSeats.MaxPlayers - 1, "the pool names every bot of a field with one person");
    }

    // The guest's half of Random: it parses nothing and reads the host's resolved airframe and
    // drawn callsign off the roster, with the bot's tier.
    [Fact]
    public void AGuestReadsTheHostsResolvedPlaneOffTheRoster()
    {
        var host = new List<NetSeat>
        {
            new() { PeerId = 0, SeatIndex = 0, FlownHere = true, Callsign = "host", PlaneNode = "player_fury" },
            new() { PeerId = 1, SeatIndex = 1, Callsign = "guest", PlaneNode = "player_fury" },
        };
        var spec = SessionSpec.Parse(new[] { "--vs", "--net-host=127.0.0.1:47600", "--vs-bot=random:skill=ace" });
        var bots = BotSeats.Resolve(spec.Match.VsBots, host.Select(s => s.Callsign), BotSeats.CallsignPool(Names), new Random(17));
        NetSeats.AddBots(host, 0, bots);

        var mesh = LoopbackTransport.Mesh(2, LoopbackConditions.Perfect, new Random(41));
        var hostSession = NetSession.Host(mesh[0], host.ToArray(), 7UL);
        var guest = NetSession.Guest(mesh[1]);
        guest.Step(0.016);

        Assert.True(guest.Joined);
        var copy = guest.Seats[2];
        Assert.True(copy is { IsBot: true, FlownHere: false, Skill: NetBotSkill.Ace });
        Assert.Contains(copy.PlaneNode, StockAirframes.Nodes);
        Assert.Equal(bots[0].Plane, copy.PlaneNode);
        Assert.Equal(bots[0].Callsign, copy.Callsign);
        Assert.Equal(hostSession.Seats[2].PlaneNode, copy.PlaneNode);
        Assert.Equal((bots[0].Militia, bots[0].Accent), (copy.Militia, copy.Accent));
        Assert.Contains((copy.Militia, copy.PlaneNode), BotSeats.Pairs);
        Assert.Equal(NetSeat.Unset, guest.Seats[1].Militia);

        // ABLE-TO-FAIL CONTROL: the guest's own spec seats no bot, so nothing on its side drew one.
        Assert.Empty(SessionSpec.Parse(new[] { "--vs", "--net-join=127.0.0.1:47600", "--vs-bot=random" }).Match.VsBots);
    }

    // A field, local or on the wire, seats a plane mod on its parent's militias, and Random draws it
    // as often as the parent. Every guest holds the host's mods, so the wire needs no exception.
    [Fact]
    public void AFieldSeatsAPlaneModOnItsParentsMilitias()
    {
        const string mod = "bot_seats_mod";
        var airframes = new AirframeRegistry();
        airframes.Register(mod, "Bot Seats Mod", "player_brigand");
        var flying = BotSeats.Pairs.Where(p => p.Plane == "player_brigand").Select(p => p.Militia).ToHashSet();

        var named = BotSeats.Resolve(Enumerable.Repeat(new VsBotEntry(mod, NetBotSkill.Veteran, 0, "x"), 100).ToArray(),
            Array.Empty<string>(), Array.Empty<string>(), new Random(3), airframes: airframes);
        Assert.All(named, bot => Assert.Equal(mod, bot.Plane));
        Assert.Equal(flying, named.Select(bot => bot.Militia).ToHashSet());

        var randoms = Enumerable.Repeat(new VsBotEntry(null, NetBotSkill.Veteran, 0, "x"), 7000).ToArray();
        var drawn = BotSeats.Resolve(randoms, Array.Empty<string>(), Array.Empty<string>(), new Random(5), airframes: airframes);
        int mods = drawn.Count(bot => bot.Plane == mod);
        int parents = drawn.Count(bot => bot.Plane == "player_brigand");
        Assert.InRange(mods, parents * 0.8, parents * 1.25);

        // ABLE-TO-FAIL CONTROL: a registry without the mod draws none, and flies the named one as Random.
        var stockOnly = new AirframeRegistry();
        var stock = BotSeats.Resolve(randoms, Array.Empty<string>(), Array.Empty<string>(), new Random(5), airframes: stockOnly);
        Assert.DoesNotContain(stock, bot => bot.Plane == mod);
        var unknown = BotSeats.Resolve(new[] { new VsBotEntry(mod, NetBotSkill.Veteran, 0, "x") },
            Array.Empty<string>(), Array.Empty<string>(), new Random(3), airframes: stockOnly);
        Assert.Contains(unknown[0].Plane, StockAirframes.Nodes);
    }

    // The spec keeps a plane as written, since mods register after the parse; the seating checks it.
    [Fact]
    public void ANamedPlaneIsCheckedAtSeating()
    {
        var bots = new[] { new VsBotEntry("player_zeppelin", NetBotSkill.Veteran, 0, "a"), new VsBotEntry("player_fury", NetBotSkill.Veteran, 0, "b") };
        var seated = BotSeats.Resolve(bots, Array.Empty<string>(), Array.Empty<string>(), new Random(9));
        Assert.Contains(seated[0].Plane, StockAirframes.Nodes);
        Assert.Equal("player_fury", seated[1].Plane);
    }

    private static int[] Slots(AiSkillVector v) => new[]
    {
        v.DareDevil!.Value, v.NaturalTouch!.Value, v.SixthSense!.Value, v.DeadEye!.Value, v.QuickDraw!.Value,
        v.SteadyHand!.Value, v.StunRecovery!.Value, v.Talker!.Value, v.Constitution!.Value,
    };
}
