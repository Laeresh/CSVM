using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Net;
using CSVM.Spec;
using Xunit;

namespace CSVM.Tests;

/// <summary>The command line's bot seats. Both bot flags reach the spec with their refusals and
/// scope. <see cref="NetSeats.AddBots"/> seats the bots after a host's guests or a local match's
/// panes.</summary>
[Trait("Tier", "Quick")]
public sealed class VsBotFlagTests
{
    private const string Host = "--net-host=127.0.0.1:47600";

    [Fact]
    public void NamedEntriesComeFirstThenTheCountsDefaults()
    {
        var s = SessionSpec.Parse(new[]
        {
            "--vs", Host, "--vs-bots=2", "--vs-bot=player_fury:skill=ace:team=2:name=Red,:skill=novice",
        });

        // A null plane is Random and an empty callsign a draw, both the host's to make at launch.
        Assert.Equal(
            new[]
            {
                new VsBotEntry("player_fury", NetBotSkill.Ace, 2, "Red"),
                new VsBotEntry(null, NetBotSkill.Novice, 0, ""),
                new VsBotEntry(null, NetBotSkill.Veteran, 0, ""),
                new VsBotEntry(null, NetBotSkill.Veteran, 0, ""),
            },
            s.Match.VsBots);
        Assert.DoesNotContain(s.Warnings, w => w.Message.Contains("--vs-bot", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("random")]
    [InlineData("RANDOM")]
    [InlineData("")]
    public void RandomOrNoPlaneAsksForRandom(string plane)
    {
        var s = SessionSpec.Parse(new[] { "--vs", Host, $"--vs-bot={plane}:skill=ace" });
        Assert.Equal(new VsBotEntry(null, NetBotSkill.Ace, 0, ""), Assert.Single(s.Match.VsBots));
        Assert.DoesNotContain(s.Warnings, w => w.Message.Contains("--vs-bot", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("veteran", NetBotSkill.Veteran)]
    [InlineData("hardest", NetBotSkill.Ace)]
    [InlineData("0", NetBotSkill.Novice)]
    public void SkillTakesTheDifficultyVocabulary(string word, NetBotSkill want)
    {
        var s = SessionSpec.Parse(new[] { "--vs", Host, $"--vs-bot=:skill={word}" });
        Assert.Equal(want, Assert.Single(s.Match.VsBots).Skill);
    }

    [Theory]
    [InlineData(":skill=godlike")]
    [InlineData(":team=99")]
    [InlineData(":team=red")]
    [InlineData(":colour=blue")]
    public void AnUnreadablePartKeepsItsDefaultAndIsNamed(string entry)
    {
        var s = SessionSpec.Parse(new[] { "--vs", Host, $"--vs-bot={entry}" });
        Assert.Equal(new VsBotEntry(null, NetBotSkill.Veteran, 0, ""), Assert.Single(s.Match.VsBots));
        Assert.Contains(s.Warnings, w => w.Category == "core" && w.Message.StartsWith("--vs-bot:", StringComparison.Ordinal));
    }

    // Plane mods register after the parse, so the plane is kept as written and checked at seating
    // (BotSeatsTests.ANamedPlaneIsCheckedAtSeating).
    [Theory]
    [InlineData("avenger_e1c")]
    [InlineData("player_zeppelin")]
    public void APlaneIsKeptAsWrittenForTheSeating(string plane)
    {
        var s = SessionSpec.Parse(new[] { "--vs", Host, $"--vs-bot={plane}" });
        Assert.Equal(new VsBotEntry(plane, NetBotSkill.Veteran, 0, ""), Assert.Single(s.Match.VsBots));
        Assert.DoesNotContain(s.Warnings, w => w.Message.Contains("--vs-bot", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("three")]
    [InlineData("-1")]
    public void AnUnreadableCountAddsNone(string value)
    {
        var s = SessionSpec.Parse(new[] { "--vs", Host, $"--vs-bots={value}" });
        Assert.Empty(s.Match.VsBots);
        Assert.Contains(s.Warnings, w => w.Message.StartsWith("--vs-bots:", StringComparison.Ordinal));
    }

    [Fact]
    public void TheLastBotListWins()
    {
        var s = SessionSpec.Parse(new[] { "--vs", Host, "--vs-bot=player_fury,player_kestrel", "--vs-bot=player_warhawk" });
        Assert.Equal("player_warhawk", Assert.Single(s.Match.VsBots).Plane);
    }

    [Fact]
    public void AGuestSeatsNoBots()
    {
        var s = SessionSpec.Parse(new[] { "--vs", "--vs-bots=3", "--net-join=127.0.0.1:47600" });
        Assert.Empty(s.Match.VsBots);
        Assert.Contains(s.Warnings, w => w.Category == "core"
            && w.Message.Contains("a guest flies the host's roster", StringComparison.Ordinal));

        // ABLE-TO-FAIL CONTROL: the same flag on a host seats them.
        Assert.Equal(3, SessionSpec.Parse(new[] { "--vs", "--vs-bots=3", Host }).Match.VsBots.Count);
    }

    [Theory]
    [InlineData("--ctf")]
    [InlineData("--zvz")]
    public void ObjectiveTypesSeatBotsOnAHostAlone(string type)
    {
        var hosted = SessionSpec.Parse(new[] { "--vs", type, "--vs-bots=2", Host });
        Assert.Equal(2, hosted.Match.VsBots.Count);
        Assert.DoesNotContain(hosted.Warnings, w => w.Message.Contains("--vs-bot", StringComparison.Ordinal));

        // ABLE-TO-FAIL CONTROL: a local match never runs the flags or the hulls, so it seats none.
        var local = SessionSpec.Parse(new[] { "--vs", type, "--vs-bots=2" });
        Assert.Empty(local.Match.VsBots);
        Assert.Contains(local.Warnings, w => w.Category == "core"
            && w.Message.Contains("seats bots only beside --net-host", StringComparison.Ordinal));
    }

    [Fact]
    public void ALocalMatchSeatsItsBots()
    {
        var s = SessionSpec.Parse(new[] { "--vs", "--vs-bots=2", "--vs-bot=player_fury:skill=ace" });
        Assert.Equal(
            new[]
            {
                new VsBotEntry("player_fury", NetBotSkill.Ace, 0, ""),
                new VsBotEntry(null, NetBotSkill.Veteran, 0, ""),
                new VsBotEntry(null, NetBotSkill.Veteran, 0, ""),
            },
            s.Match.VsBots);
        Assert.DoesNotContain(s.Warnings, w => w.Message.Contains("--vs-bot", StringComparison.Ordinal));

        // A local field is cut by its panes alone, as a host's is before its guests arrive.
        var full = SessionSpec.Parse(new[] { "--vs", "--players=3", "--vs-bots=20" });
        Assert.Equal(NetSeats.MaxPlayers - 3, full.Match.VsBots.Count);
    }

    [Fact]
    public void ALocalRosterSeatsThePanesThenTheBotsOnOnePeer()
    {
        var roster = NetSeats.LocalPanes(2);
        int left = NetSeats.AddBots(roster, NetSeats.OfflinePeer, new[]
        {
            new SeatedBot("player_fury", NetBotSkill.Ace, 0, "Red"),
        });

        Assert.Equal(0, left);
        Assert.Equal(new[] { "P1", "P2", "Red" }, roster.Select(s => s.Callsign));
        Assert.Equal(new[] { true, true, false }, roster.Select(s => s.HasPane));
        Assert.All(roster, s => Assert.True(s.FlownHere && s.PeerId == NetSeats.OfflinePeer));
        // A pane names no plane, so it flies its own pick exactly as it does with no roster.
        Assert.Equal(new[] { "", "", "player_fury" }, roster.Select(s => s.PlaneNode));
        Assert.Equal(new[] { 0, 1 }, Enumerable.Range(0, 2).Select(seat => NetSeats.LocalOrdinal(roster, seat)));
        Assert.Equal(-1, NetSeats.LocalOrdinal(roster, 2));
        NetSeats.Validate(roster, NetSeats.OfflinePeer);

        // ABLE-TO-FAIL CONTROL: a bot on any other peer than the panes' is refused.
        roster.Add(NetSeats.Bot(NetSeats.OfflinePeer + 7, roster.Count, "Stray", "player_fury"));
        Assert.Throws<ArgumentException>(() => NetSeats.Validate(roster, NetSeats.OfflinePeer));
    }

    [Fact]
    public void BotsNeedTheDogfight()
    {
        var s = SessionSpec.Parse(new[] { "--fly", Host, "--vs-bots=2" });
        Assert.Empty(s.Match.VsBots);
        Assert.Contains(s.Warnings, w => w.Message.Contains("without --vs", StringComparison.Ordinal));
    }

    [Fact]
    public void AStuntRaceSeatsBotsLocallyAndBesideTheHost()
    {
        foreach (var args in new[] { new[] { "--stunt", "--vs-bots=2" }, new[] { "--stunt", Host, "--vs-bots=2" }, new[] { "--stunt", "--ia=C1/IA1", "--vs-bots=2" } })
        {
            var s = SessionSpec.Parse(args);
            Assert.Equal(2, s.Match.VsBots.Count);
            Assert.DoesNotContain(s.Warnings, w => w.Message.Contains("--vs-bot", StringComparison.Ordinal));
        }

        // ABLE-TO-FAIL CONTROL: the same bots on a free flight are refused.
        var free = SessionSpec.Parse(new[] { "--fly", "--vs-bots=2" });
        Assert.Empty(free.Match.VsBots);
        Assert.Contains(free.Warnings, w => w.Message.Contains("without --vs or --stunt", StringComparison.Ordinal));
    }

    [Fact]
    public void TheFieldIsCutToTheSeatsThisMachineLeaves()
    {
        var s = SessionSpec.Parse(new[] { "--vs", Host, "--players=4", "--vs-bots=20" });
        Assert.Equal(NetSeats.MaxPlayers - 4, s.Match.VsBots.Count);
        Assert.Contains(s.Warnings, w => w.Message.Contains("seating the first 12", StringComparison.Ordinal));
    }

    [Fact]
    public void BotsSitAfterTheGuestsOnTheHostsPeer()
    {
        var roster = new List<NetSeat>
        {
            new() { PeerId = 0, SeatIndex = 0, FlownHere = true, Callsign = "host" },
            new() { PeerId = 1, SeatIndex = 1, Callsign = "guest 1" },
        };
        int left = NetSeats.AddBots(roster, 0, new[]
        {
            new SeatedBot("player_fury", NetBotSkill.Ace, 2, "Red"),
            new SeatedBot("player_bhawk", NetBotSkill.Veteran, 0, "Bot 2"),
        });

        Assert.Equal(0, left);
        Assert.Equal(new[] { false, false, true, true }, roster.Select(s => s.IsBot));
        var red = roster[2];
        Assert.True(red.SeatIndex == 2 && red.PeerId == 0 && red.FlownHere && !red.HasPane);
        Assert.Equal(("player_fury", NetBotSkill.Ace, 2, "Red"), (red.PlaneNode, red.Skill, red.TeamId, red.Callsign));
        NetSeats.Validate(roster, hostPeer: 0);
    }

    [Fact]
    public void AFullFieldLeavesTheBotsOut()
    {
        var roster = new List<NetSeat> { new() { PeerId = 0, SeatIndex = 0, FlownHere = true, Callsign = "host" } };
        for (int peer = 1; roster.Count < NetSeats.MaxPlayers - 1; peer++)
        {
            roster.Add(new NetSeat { PeerId = peer, SeatIndex = roster.Count, Callsign = $"guest {peer}" });
        }

        var bots = Enumerable.Range(1, 3).Select(i => new SeatedBot("player_bhawk", NetBotSkill.Veteran, 0, MatchSpec.BotCallsign(i)));
        Assert.Equal(2, NetSeats.AddBots(roster, 0, bots));
        Assert.Equal(NetSeats.MaxPlayers, roster.Count);
        Assert.Equal("Bot 1", roster[^1].Callsign);
        NetSeats.Validate(roster, hostPeer: 0);
    }
}
