using System.Globalization;
using System.Threading;
using CSVM;
using CSVM.Mech3.Paint;
using CSVM.Mech3.Scene;
using CSVM.Net;
using CSVM.Spec;
using CSVM.UI.Menu;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// The argument value grammars. All seven were <c>private</c> inside <c>GameSession</c> and so had
/// no coverage at all; they are the parts of the launch surface most likely to be wrong in a way
/// nothing downstream notices, because a mis-parsed vector or hold sequence still produces a
/// perfectly valid session.
/// </summary>
[Trait("Tier", "Quick")]
public class SessionSpecParserTests
{
    /// <summary>The View Distance flag takes one of its four words and drops anything else, and the
    /// graphics-switch aid takes whole sim frames in ascending order.</summary>
    [Fact]
    public void TheViewDistanceAndGraphicsSwitchFlagsParse()
    {
        Assert.Equal("veryfar", SessionSpec.Parse(new[] { "--view-distance=veryfar" }).WordFlags[CSVM.Utils.ViewDistance.Lookup]);
        Assert.Null(SessionSpec.Parse(new[] { "--view-distance=farthest" }).WordFlags[CSVM.Utils.ViewDistance.Lookup]);
        Assert.Equal(new long[] { 5, 15 }, SessionSpec.ParseFrameList("15, 5,x,-3"));
    }

    [Fact]
    public void AVectorIsThreeInvariantCultureFloats()
    {
        Assert.Equal(new Vector3(1.5f, -2f, 30.25f), SessionSpec.ParseVec3("1.5,-2,30.25"));
    }

    /// <summary>A German machine writes `0,15` for nought point one five; the parse is pinned to the
    /// invariant culture so a command line means the same thing on every machine, and so a captured
    /// baseline does not differ from itself across locales.</summary>
    [Fact]
    public void AVectorParsesTheSameUnderAnyCulture()
    {
        var before = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
            Assert.Equal(new Vector3(1.5f, 2.5f, 3.5f), SessionSpec.ParseVec3("1.5,2.5,3.5"));
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = before;
        }
    }

    [Fact]
    public void APlaneListIsCommaSeparatedAndTrimmed()
    {
        Assert.Equal(new[] { "player_bhawk" }, AircraftSpec.ParsePlanes("player_bhawk"));
        Assert.Equal(new[] { "player_bhawk", "player_fury" },
            AircraftSpec.ParsePlanes(" player_bhawk , player_fury "));
        // Empty entries are dropped rather than becoming a nameless player.
        Assert.Equal(new[] { "player_bhawk" }, AircraftSpec.ParsePlanes("player_bhawk,,"));
        Assert.Empty(AircraftSpec.ParsePlanes(""));
    }

    /// <summary>5 has no perspective of its own (the middle of the pad is the chase camera), and
    /// anything outside 1–9 is a typo, both give 0, which the caller reports.</summary>
    [Theory]
    [InlineData("1", 1)]
    [InlineData("4", 4)]
    [InlineData("9", 9)]
    [InlineData("5", 0)]
    [InlineData("0", 0)]
    [InlineData("10", 0)]
    [InlineData("", 0)]
    [InlineData("two", 0)]
    public void TheNumpadViewDigitRejectsWhatHasNoPerspective(string arg, int expected)
        => Assert.Equal(expected, SessionSpec.ParseView(arg));

    [Fact]
    public void AHoldIsOneScriptedSequencePerPlayer()
    {
        var sets = AircraftSpec.ParseHold("0,0,0,1@2;0.5,0,0,1|0,1,0,0.5");
        Assert.Equal(2, sets.Length);

        // Player one: two segments, the first held for two seconds, the last held forever.
        Assert.Equal(2, sets[0].Length);
        Assert.Equal(2f, sets[0][0].Item2);
        Assert.Equal(1f, sets[0][0].Item1.Throttle);
        Assert.Equal(0f, sets[0][1].Item2);
        Assert.Equal(0.5f, sets[0][1].Item1.Pitch);

        // Player two: the plain constant-input form, which is one segment with no duration.
        Assert.Single(sets[1]);
        Assert.Equal(1f, sets[1][0].Item1.Roll);
        Assert.Equal(0.5f, sets[1][0].Item1.Throttle);
    }

    [Fact]
    public void AHoldReadsPitchRollYawThrottleInThatOrder()
    {
        var input = AircraftSpec.ParseHold("0.1,0.2,0.3,0.4")[0][0].Item1;
        Assert.Equal(0.1f, input.Pitch);
        Assert.Equal(0.2f, input.Roll);
        Assert.Equal(0.3f, input.Yaw);
        Assert.Equal(0.4f, input.Throttle);
    }

    /// <summary>The lever schedule reads eighths, not fractions, and sorts its steps by time so a
    /// spec written out of order still presses in order.</summary>
    [Fact]
    public void ALeverScheduleReadsEighthsInTimeOrder()
    {
        var steps = AircraftSpec.ParseLever("8@10;0@0;4@12.5");
        Assert.Equal(3, steps.Length);
        Assert.Equal((0f, 0f), steps[0]);
        Assert.Equal((10f, 1f), steps[1]);
        Assert.Equal((12.5f, 0.5f), steps[2]);

        // An eighth outside the digit row's own range clamps rather than opening the lever past full.
        Assert.Equal(1f, AircraftSpec.ParseLever("12@1")[0].Lever);
        Assert.Equal(0f, AircraftSpec.ParseLever("-3@1")[0].Lever);

        // No '@' is a press at the spawn, the "start at this eighth" form.
        Assert.Equal((0f, 0.25f), Assert.Single(AircraftSpec.ParseLever("2")));
    }

    /// <summary>Three colour slots, body, dark trim, light trim, and a missing one repeats the
    /// last given, so a single triple paints the whole aircraft.</summary>
    [Fact]
    public void APaintColourRepeatsTheLastSlotGiven()
    {
        var one = AircraftSpec.ParsePaintColors("255,0,0");
        Assert.Equal(3, one.Length);
        Assert.Equal(one[0], one[1]);
        Assert.Equal(one[0], one[2]);
        Assert.Equal(PaintScheme.FromBytes(255, 0, 0), one[0]);

        var two = AircraftSpec.ParsePaintColors("255,0,0/0,255,0");
        Assert.Equal(PaintScheme.FromBytes(255, 0, 0), two[0]);
        Assert.Equal(PaintScheme.FromBytes(0, 255, 0), two[1]);
        Assert.Equal(two[1], two[2]);
    }

    [Fact]
    public void APaintDecalRepeatsTheLastSlotGiven()
    {
        Assert.Equal(new[] { 4, 4, 4 }, AircraftSpec.ParsePaintDecals("4"));
        Assert.Equal(new[] { 1, 2, 2 }, AircraftSpec.ParsePaintDecals("1,2"));
        Assert.Equal(new[] { 1, 2, 3 }, AircraftSpec.ParsePaintDecals("1,2,3"));
        Assert.Equal(new[] { 21, -1, -1 }, AircraftSpec.ParsePaintDecals("21,none,hollywood roundel"));
        Assert.Equal(new[] { null, "none", "hollywood roundel" }, AircraftSpec.ParsePaintDecalPictures("21,none,hollywood roundel"));
        Assert.Null(AircraftSpec.ParsePaintDecalPictures("1,2,3"));
    }

    /// <summary>A damage preset is part:fraction; a value above 1 reads as a percent, and everything
    /// is clamped into 0–1 so a typo cannot ask for negative or 300% damage.</summary>
    [Fact]
    public void ADamagePresetTakesFractionsOrPercents()
    {
        var preset = AircraftSpec.ParseDamagePreset("nose:0.25, leftwing:40, tail:300, rudder:-2");
        Assert.Equal(4, preset.Count);
        Assert.Equal(("nose", 0.25f), preset[0]);
        Assert.Equal(("leftwing", 0.4f), preset[1]);
        Assert.Equal(("tail", 1f), preset[2]);
        Assert.Equal(("rudder", 0f), preset[3]);
    }

    /// <summary>A malformed pair is skipped and handed back as data when the caller asks, which is
    /// how the spec reports it without a Godot runtime to print into.</summary>
    [Fact]
    public void AMalformedDamagePairIsSkippedAndReported()
    {
        var rejected = new System.Collections.Generic.List<string>();
        var preset = AircraftSpec.ParseDamagePreset("nose:0.25,garbage,tail:notanumber", rejected);

        Assert.Single(preset);
        Assert.Equal(new[] { "garbage", "tail:notanumber" }, rejected);
    }

    /// <summary>The same value reaching the spec through its flag, so the wiring is covered and not
    /// just the grammar.</summary>
    [Fact]
    public void TheFlagsReachTheseParsers()
    {
        var s = SessionSpec.Parse(new[]
        {
            "--damage=nose:50", "--paint-decal=1,2", "--hold=0,0,0,1", "--pos=1,2,3",
            "--lever=0@0;8@10",
        });
        Assert.Equal(("nose", 0.5f), Assert.Single(s.Aircraft.DamagePreset!));
        Assert.Equal(new[] { 1, 2, 2 }, s.Aircraft.PaintDecalOverride);
        Assert.Single(s.Aircraft.HoldSets!);
        Assert.Equal(2, s.Aircraft.LeverSteps!.Count);
        Assert.Equal(new Vector3(1, 2, 3), s.Placement.Pos);
    }

    /// <summary>The B5/E16 grammar: `--ai=plane[:net][:accent=id][:def=name],…` splits into
    /// entries, a bare name has a null net, accent and def, an empty net after the colon reads as
    /// none, and the keyed segments bind wherever they appear.</summary>
    [Fact]
    public void AiEntriesCarryTheirOptionalNetReference()
    {
        var s = SessionSpec.Parse(new[] { "--ai=player_fury:M4ReinfAce,player_bhawk,ebrigand:10,edevast:" });
        Assert.Equal(4, s.Aircraft.AiPlanes!.Count);
        Assert.Equal(new AiPlaneEntry("player_fury", "M4ReinfAce"), s.Aircraft.AiPlanes[0]);
        Assert.Equal(new AiPlaneEntry("player_bhawk"), s.Aircraft.AiPlanes[1]);
        Assert.Equal(new AiPlaneEntry("ebrigand", "10"), s.Aircraft.AiPlanes[2]);
        Assert.Equal(new AiPlaneEntry("edevast"), s.Aircraft.AiPlanes[3]);

        var a = SessionSpec.Parse(new[] { "--ai=player_fury:M4ReinfAce:accent=12,ebrigand:accent=14,edevast:accent=12:7" });
        Assert.Equal(new AiPlaneEntry("player_fury", "M4ReinfAce", 12), a.Aircraft.AiPlanes![0]);
        Assert.Equal(new AiPlaneEntry("ebrigand", null, 14), a.Aircraft.AiPlanes[1]);
        Assert.Equal(new AiPlaneEntry("edevast", "7", 12), a.Aircraft.AiPlanes[2]);

        // The militia variant an AI flies: its own weapons, paint and skills come off that def.
        var d = SessionSpec.Parse(new[] { "--ai=player_warhawk:def=bhatwarhawk:accent=12,player_fury:def=secfury" });
        Assert.Equal(new AiPlaneEntry("player_warhawk", null, 12, "bhatwarhawk"), d.Aircraft.AiPlanes![0]);
        Assert.Equal(new AiPlaneEntry("player_fury", null, null, "secfury"), d.Aircraft.AiPlanes[1]);
    }

    /// <summary>BL-742's squadron tokens: `n=` counts an entry's planes, `team=` puts two entries
    /// on one side (without it every CLI plane takes its own banded id and fights the rest), and
    /// `pos=` is slash-separated because the entry list has already spent the comma. An absent
    /// token leaves the count at one and the team and position unset.</summary>
    [Fact]
    public void AiEntriesCarryTheirSquadronCountTeamAndPosition()
    {
        var s = SessionSpec.Parse(new[]
        {
            "--ai=player_warhawk:n=4:team=2:def=bhatwarhawk,player_fury:n=4:team=3",
        });
        Assert.Equal(new AiPlaneEntry("player_warhawk", null, null, "bhatwarhawk", 2, 4), s.Aircraft.AiPlanes![0]);
        Assert.Equal(new AiPlaneEntry("player_fury", Team: 3, Count: 4), s.Aircraft.AiPlanes[1]);

        var p = SessionSpec.Parse(new[] { "--ai=player_fury:pos=10/300/-20,player_bhawk" });
        Assert.Equal(new Vector3(10f, 300f, -20f), p.Aircraft.AiPlanes![0].Pos);
        Assert.Null(p.Aircraft.AiPlanes[1].Pos);
        Assert.Equal(1, p.Aircraft.AiPlanes[1].Count);
        Assert.Null(p.Aircraft.AiPlanes[1].Team);

        // A count below one would spawn nothing from an entry that names a plane.
        Assert.Equal(1, SessionSpec.Parse(new[] { "--ai=player_fury:n=0" }).Aircraft.AiPlanes![0].Count);
    }

    /// <summary>BL-742's zeppelin graft: `--zep=chapter/mission:record` takes the chapter and
    /// mission with it, since the record's gamez, textures, nets and zeppelins.zrd are all read
    /// off those. It is the empty stage's flag alone, and a value that is not
    /// chapter/mission:record is refused with a note rather than half-applied.</summary>
    [Fact]
    public void ZepGraftTakesItsChapterAndMissionWithIt()
    {
        var s = SessionSpec.Parse(new[] { "--stage=empty", "--fly", "--zep=C4/M03:piratezep:team=1" });
        Assert.NotNull(s.World.Zep);
        Assert.Equal(new ZepStageSpec("C4", "M03", "piratezep", 1), s.World.Zep!.Value);
        Assert.Equal("C4", s.World.Chapter);
        Assert.Equal("M03", s.World.Mission);

        var p = SessionSpec.Parse(new[]
        {
            "--stage=empty", "--fly", "--zep=C2/M01:hk_zep:pos=100/700/-50",
        });
        Assert.Equal(new Vector3(100f, 700f, -50f), p.World.Zep!.Value.Pos);
        Assert.Null(p.World.Zep!.Value.Team);
        Assert.Null(p.World.Zep!.Value.Net);

        // net= names the stage's built-in ring, the one patrol net a chapter-less session has, so
        // a grafted airship can fly a route instead of station-keeping on its seat.
        var n = SessionSpec.Parse(new[]
        {
            "--stage=empty", "--fly", $"--zep=C2/M01:hk_zep:net={EmptyStage.PatrolNetName}",
        });
        Assert.Equal(EmptyStage.PatrolNetName, n.World.Zep!.Value.Net);
        Assert.NotNull(EmptyStage.ResolveNet(n.World.Zep!.Value.Net!));

        // A chapter world places its own airships; grafting one on again would be two hulls under
        // one node name, so the flag is dropped rather than obeyed.
        var w = SessionSpec.Parse(new[] { "--fly", "--chapter=C4", "--zep=C4/M03:piratezep" });
        Assert.Null(w.World.Zep);

        foreach (string bad in new[] { "--zep=C4:piratezep", "--zep=C4/M03", "--zep=C4/M03:" })
        {
            Assert.Null(SessionSpec.Parse(new[] { "--stage=empty", "--fly", bad }).World.Zep);
        }
    }

    /// <summary>The D14 gunnery arm: bare `--ai-attack` reads skill 5, a value clamps to the
    /// 1–9 rating scale, and an absent flag stays null (no gunner armed).</summary>
    [Fact]
    public void AiAttackCarriesAClampedSkillRating()
    {
        Assert.Null(SessionSpec.Parse(new[] { "--fly" }).Aircraft.AiAttackSkill);
        Assert.Equal(5, SessionSpec.Parse(new[] { "--ai-attack" }).Aircraft.AiAttackSkill);
        Assert.Equal(9, SessionSpec.Parse(new[] { "--ai-attack=9" }).Aircraft.AiAttackSkill);
        Assert.Equal(1, SessionSpec.Parse(new[] { "--ai-attack=0" }).Aircraft.AiAttackSkill);
        Assert.Equal(9, SessionSpec.Parse(new[] { "--ai-attack=42" }).Aircraft.AiAttackSkill);
    }

    [Fact]
    public void AMalformedDamagePresetIsReportedThroughTheSpecsWarnings()
    {
        var s = SessionSpec.Parse(new[] { "--damage=garbage" });
        Assert.Contains(s.Warnings, w => w.Message.Contains("cannot parse 'garbage'"));
        // An empty category means a bare console line rather than a log category.
        Assert.Contains(s.Warnings, w => w.Category.Length == 0);
    }

    /// <summary><c>--hitch-inject=</c>: `[alloc:]&lt;ms&gt;[@frame]`, a bare `&lt;ms&gt;` is the
    /// busy-wait form at the default frame, `@frame` overrides it, and `alloc:` switches to the
    /// allocation-burst form without disturbing either the magnitude or the frame.</summary>
    [Fact]
    public void HitchInjectParsesMagnitudeFormAndFrame()
    {
        Assert.Equal((50f, false, SessionSpec.Parse(new[] { "--hitch-inject=50" }).Host.HitchInjectFrame),
            HostSpec.ParseHitchInject("50"));
        Assert.Equal((50f, false, 120), HostSpec.ParseHitchInject("50@120"));
        Assert.Equal((50f, true, 120), HostSpec.ParseHitchInject("alloc:50@120"));
        Assert.Equal((5f, true, SessionSpec.Parse(new[] { "--hitch-inject=alloc:5" }).Host.HitchInjectFrame),
            HostSpec.ParseHitchInject("alloc:5"));
    }

    /// <summary>The same grammar reaching the spec through its flag: absent by default (so B4's
    /// detector runs unperturbed), and each field lands where the injector call site reads it.</summary>
    [Fact]
    public void TheHitchInjectFlagReachesTheSpec()
    {
        Assert.Null(SessionSpec.Parse(new[] { "--fly" }).Host.HitchInjectMs);

        var s = SessionSpec.Parse(new[] { "--hitch-inject=50@120" });
        Assert.Equal(50f, s.Host.HitchInjectMs);
        Assert.False(s.Host.HitchInjectAlloc);
        Assert.Equal(120, s.Host.HitchInjectFrame);

        var a = SessionSpec.Parse(new[] { "--hitch-inject=alloc:5@30" });
        Assert.Equal(5f, a.Host.HitchInjectMs);
        Assert.True(a.Host.HitchInjectAlloc);
        Assert.Equal(30, a.Host.HitchInjectFrame);
    }

    /// <summary>The menu-presentation flag: absent by default, and the override carries whatever
    /// name follows the `=`.</summary>
    [Fact]
    public void PresentationOverrideReachesTheSpec()
    {
        Assert.Null(SessionSpec.Parse(new[] { "--fly" }).Kind.PresentationOverride);
        Assert.Equal("original", SessionSpec.Parse(new[] { "--presentation=original" }).Kind.PresentationOverride);
    }

    /// <summary>A join value is an address with an optional port. An IPv6 address is bracketed,
    /// which tells its own colons from the port's. A value naming no port falls back to the
    /// door's default.</summary>
    [Theory]
    [InlineData("127.0.0.1", "127.0.0.1", 47500)]
    [InlineData("127.0.0.1:47600", "127.0.0.1", 47600)]
    [InlineData("host.example:80", "host.example", 80)]
    [InlineData("[::1]", "::1", 47500)]
    [InlineData("[fe80::1%eth0]:47600", "fe80::1%eth0", 47600)]
    [InlineData("::1", "::1", 47500)]
    [InlineData("127.0.0.1:0", "127.0.0.1", 47500)]
    [InlineData("127.0.0.1:notaport", "127.0.0.1", 47500)]
    public void AJoinValueSplitsIntoAnAddressAndAPort(string value, string address, int port)
    {
        var parsed = MatchSpec.ParseJoin(value);
        Assert.Equal(address, parsed.Host);
        Assert.Equal(port, parsed.Port);
    }

    /// <summary>A host value is a bare port on every interface, or an address and a port binding
    /// that one. The wildcard is what a player on a network needs; a scripted run names the
    /// loopback address instead, so nothing asks about the firewall.</summary>
    [Theory]
    [InlineData("47600", "*", 47600)]
    [InlineData("127.0.0.1:47600", "127.0.0.1", 47600)]
    [InlineData("127.0.0.1", "127.0.0.1", 47500)]
    [InlineData("99999", "*", 47500)]
    [InlineData("", "*", 47500)]
    public void AHostValueSplitsIntoABindAddressAndAPort(string value, string bind, int port)
    {
        var parsed = MatchSpec.ParseHost(value);
        Assert.Equal(bind, parsed.Bind);
        Assert.Equal(port, parsed.Port);
    }

    /// <summary>The two network flags reaching the spec, and their absence leaving it local.
    /// </summary>
    [Fact]
    public void TheNetworkFlagsReachTheSpec()
    {
        var local = SessionSpec.Parse(new[] { "--vs" });
        Assert.Null(local.Match.NetHostPort);
        Assert.Null(local.Match.NetJoin);
        Assert.Equal("*", local.Match.NetHostBind);

        var bare = SessionSpec.Parse(new[] { "--vs", "--net-host" });
        Assert.Equal(47500, bare.Match.NetHostPort);
        Assert.Equal("*", bare.Match.NetHostBind);

        var host = SessionSpec.Parse(new[] { "--vs", "--net-host=127.0.0.1:47600" });
        Assert.Equal(47600, host.Match.NetHostPort);
        Assert.Equal("127.0.0.1", host.Match.NetHostBind);

        var guest = SessionSpec.Parse(new[] { "--vs", "--net-join=127.0.0.1:47600" });
        Assert.Null(guest.Match.NetHostPort);
        Assert.Equal("127.0.0.1:47600", guest.Match.NetJoin);
    }

    /// <summary>The port base reaches the spec, and a bare host port takes it whichever flag comes
    /// first. Its absence leaves the shipped pair, so a player's launch is unchanged.</summary>
    [Fact]
    public void ThePortBaseMovesTheBareHostPort()
    {
        var shipped = SessionSpec.Parse(new[] { "--vs", "--net-host" });
        Assert.Null(shipped.Match.NetPortBase);
        Assert.Equal(NetPlayFeature.DefaultPort, shipped.Match.NetHostPort);

        var before = SessionSpec.Parse(new[] { "--net-port-base=40100", "--vs", "--net-host" });
        var after = SessionSpec.Parse(new[] { "--vs", "--net-host=127.0.0.1", "--net-port-base=40100" });
        Assert.Equal(40100, before.Match.NetPortBase);
        Assert.Equal(40100, before.Match.NetHostPort);
        Assert.Equal(40100, after.Match.NetHostPort);
        Assert.Equal("127.0.0.1", after.Match.NetHostBind);

        var named = SessionSpec.Parse(new[] { "--net-port-base=40100", "--net-host=127.0.0.1:47600" });
        Assert.Equal(47600, named.Match.NetHostPort);
        Assert.Equal(new NetEndpoint("127.0.0.1", 40100), MatchSpec.ParseJoin("127.0.0.1", 40100));
    }

    /// <summary>A base whose block would leave the port range, or that is no number, is refused
    /// with a warning and the shipped pair stands.</summary>
    [Theory]
    [InlineData("1023")]
    [InlineData("65500")]
    [InlineData("forty")]
    [InlineData("")]
    public void AnUnusablePortBaseIsRefused(string value)
    {
        var s = SessionSpec.Parse(new[] { $"--net-port-base={value}" });
        Assert.Null(s.Match.NetPortBase);
        Assert.Contains(s.Warnings, w => w.Category == "core" && w.Message.StartsWith("--net-port-base:", System.StringComparison.Ordinal));
    }

    /// <summary>An unreadable mip source keeps the earlier one and says so.</summary>
    [Fact]
    public void AnUnreadableMipSourceIsRefused()
    {
        var s = SessionSpec.Parse(new[] { "--mips=generated", "--mips=sharp" });
        Assert.Equal(Mech3.Files.TextureArchive.MipSource.Generated, s.Look.Mips);
        Assert.Contains(s.Warnings, w => w.Category == "world" && w.Message.StartsWith("--mips='sharp'", System.StringComparison.Ordinal));
    }

    /// <summary>A malformed stage record is ignored and says so.</summary>
    [Fact]
    public void AMalformedZepRecordIsRefused()
    {
        var s = SessionSpec.Parse(new[] { "--stage=empty", "--zep=C1" });
        Assert.Null(s.World.Zep);
        Assert.Contains(s.Warnings, w => w.Message.StartsWith("--zep='C1'", System.StringComparison.Ordinal));
    }

    /// <summary>A join shaped by numbers or by a soak cell's name carries the conditions, with no
    /// warning. Without the flag nothing is shaped.</summary>
    [Fact]
    public void AShapedJoinCarriesItsConditions()
    {
        var numbers = SessionSpec.Parse(new[] { "--vs", "--net-join=192.168.1.5", "--net-shape=100,20,10" });
        var cell = SessionSpec.Parse(new[] { "--net-shape=soak200", "--vs", "--net-host=127.0.0.1" });
        var plain = SessionSpec.Parse(new[] { "--vs", "--net-join=192.168.1.5" });

        Assert.Equal(0.10, numbers.Match.NetShape!.Value.Latency, 9);
        Assert.Equal(0.02, numbers.Match.NetShape!.Value.Jitter, 9);
        Assert.Equal(0.10, numbers.Match.NetShape!.Value.Loss, 9);
        Assert.Equal(0.20, cell.Match.NetShape!.Value.Latency, 9);
        Assert.Null(plain.Match.NetShape);
        Assert.DoesNotContain(System.Linq.Enumerable.Concat(numbers.Warnings, cell.Warnings), w => w.Message.Contains("--net-shape", System.StringComparison.Ordinal));
    }

    /// <summary>An unreadable shape is refused with a warning and the link is not shaped.</summary>
    [Theory]
    [InlineData("50,10")]
    [InlineData("50,10,500")]
    [InlineData("fast")]
    public void AnUnreadableShapeIsRefused(string value)
    {
        var s = SessionSpec.Parse(new[] { "--net-join=192.168.1.5", $"--net-shape={value}" });
        Assert.Null(s.Match.NetShape);
        Assert.Contains(s.Warnings, w => w.Category == "core" && w.Message.StartsWith("--net-shape:", System.StringComparison.Ordinal));
    }

    /// <summary>A shape with no command-line socket to shape is named as doing nothing.</summary>
    [Fact]
    public void AShapeWithNoSocketIsNamed()
    {
        var alone = SessionSpec.Parse(new[] { "--net-shape=soak50" });
        Assert.Contains(alone.Warnings, w => w.Category == "core" && w.Message.StartsWith("--net-shape does nothing", System.StringComparison.Ordinal));
    }

    /// <summary>The shipped pair the base replaces: the game port the door and a bare address
    /// fill in, and the discovery port one above it. A base's whole block fits the port range.
    /// </summary>
    [Fact]
    public void TheShippedPairAndTheBaseBounds()
    {
        Assert.Equal(47500, NetPorts.ShippedGame);
        Assert.Equal(NetPorts.ShippedGame, NetPlayFeature.DefaultPort);
        Assert.Equal(NetPorts.ShippedGame + NetPorts.LanOffset, LanDiscovery.Port);
        Assert.True(NetPorts.IsBase(NetPorts.MinBase) && NetPorts.IsBase(NetPorts.MaxBase));
        Assert.False(NetPorts.IsBase(NetPorts.MinBase - 1) || NetPorts.IsBase(NetPorts.MaxBase + 1));
        Assert.Equal(65535, NetPorts.MaxBase + NetPorts.Block - 1);
    }

    /// <summary>The enhanced-pass bisect doors: none closed by default, each flag closes its own
    /// bit, and several on one line accumulate rather than replacing each other.</summary>
    [Fact]
    public void EnhancedPassDoorsAccumulate()
    {
        Assert.Equal(EnhancedPasses.None, SessionSpec.Parse(new[] { "--fly" }).Look.SkippedPasses);
        Assert.Equal(EnhancedPasses.Ssao, SessionSpec.Parse(new[] { "--no-ssao" }).Look.SkippedPasses);
        Assert.Equal(EnhancedPasses.Ssr, SessionSpec.Parse(new[] { "--no-ssr" }).Look.SkippedPasses);
        Assert.Equal(EnhancedPasses.Glow, SessionSpec.Parse(new[] { "--no-glow" }).Look.SkippedPasses);
        Assert.Equal(
            EnhancedPasses.SoftShadows, SessionSpec.Parse(new[] { "--no-soft-shadows" }).Look.SkippedPasses);
        Assert.Equal(EnhancedPasses.Ocean, SessionSpec.Parse(new[] { "--no-ocean" }).Look.SkippedPasses);

        var all = SessionSpec.Parse(new[] { "--no-ssao", "--no-ssr", "--no-glow", "--no-soft-shadows", "--no-ocean" });
        Assert.Equal(
            EnhancedPasses.Ssao | EnhancedPasses.Ssr | EnhancedPasses.Glow | EnhancedPasses.SoftShadows
                | EnhancedPasses.Ocean,
            all.Look.SkippedPasses);
    }

    /// <summary><c>--dump-ocean-mask=</c> carries its path and leaves the run's mode alone, since it
    /// writes the mask beside an ordinary session rather than ending it.</summary>
    [Fact]
    public void OceanMaskDumpCarriesItsPath()
    {
        Assert.Equal("", SessionSpec.Parse(new[] { "--fly" }).Look.OceanMaskPath);
        var spec = SessionSpec.Parse(new[] { "--fly", "--chapter=C1B", "--dump-ocean-mask=mask.png" });
        Assert.Equal("mask.png", spec.Look.OceanMaskPath);
        Assert.True(spec.Kind.Fly);
    }

    /// <summary><c>--terrain-shadows=</c> is on unless it says off, and <c>--dump-terrain-shadow=</c>
    /// carries its path beside an ordinary session.</summary>
    [Fact]
    public void TerrainShadowFlagsCarryTheirValues()
    {
        var spec = SessionSpec.Parse(new[] { "--fly", "--chapter=C3" });
        Assert.True(spec.Look.TerrainShadows);
        Assert.Equal("", spec.Look.TerrainShadowPath);
        spec = SessionSpec.Parse(new[] { "--fly", "--chapter=C3", "--terrain-shadows=off", "--dump-terrain-shadow=shadow.png" });
        Assert.False(spec.Look.TerrainShadows);
        Assert.Equal("shadow.png", spec.Look.TerrainShadowPath);
        Assert.True(SessionSpec.Parse(new[] { "--fly", "--terrain-shadows=on" }).Look.TerrainShadows);
        Assert.False(spec.Look.VegetationShadows);
        Assert.True(SessionSpec.Parse(new[] { "--fly", "--vegetation-shadows=on" }).Look.VegetationShadows);
        Assert.True(spec.Kind.Fly);
        Assert.Equal(4f, spec.Look.TerrainShadowCell);
        Assert.Equal(8f, SessionSpec.Parse(new[] { "--fly", "--terrain-shadow-cell=8" }).Look.TerrainShadowCell);
        Assert.Equal(2f, SessionSpec.Parse(new[] { "--fly", "--terrain-shadow-cell=0.5" }).Look.TerrainShadowCell);
        Assert.Equal(4f, SessionSpec.Parse(new[] { "--fly", "--terrain-shadow-cell=huge" }).Look.TerrainShadowCell);
    }

    /// <summary><c>--volumetric-clouds=</c> names off or a march resolution, reads the retired on as half,
    /// and absent or unknown leaves the saved option's word.</summary>
    [Fact]
    public void VolumetricCloudsFlagCarriesItsWord()
    {
        var clouds = Utils.VolumetricCloudsSetting.Lookup;
        Assert.Null(SessionSpec.Parse(new[] { "--fly" }).WordFlags[clouds]);
        foreach (string word in new[] { "off", "quarter", "half", "full" })
            Assert.Equal(word, SessionSpec.Parse(new[] { "--fly", $"--volumetric-clouds={word}" }).WordFlags[clouds]);
        Assert.Equal("half", SessionSpec.Parse(new[] { "--fly", "--volumetric-clouds=on" }).WordFlags[clouds]);
        Assert.Null(SessionSpec.Parse(new[] { "--fly", "--volumetric-clouds=eighth" }).WordFlags[clouds]);
    }

    /// <summary><c>--hd-models=</c> names the model folder, empty naming none, and absent leaves
    /// config.json's; <c>--no-hd-models</c> is its own switch, so it holds in either order.</summary>
    [Fact]
    public void TheModelFolderFlagsParse()
    {
        var bare = SessionSpec.Parse(new[] { "--fly" });
        Assert.Null(bare.Host.HdModels);
        Assert.False(bare.Host.NoHdModels);
        Assert.Equal("MyModels", SessionSpec.Parse(new[] { "--hd-models=MyModels" }).Host.HdModels);
        Assert.Equal("", SessionSpec.Parse(new[] { "--hd-models=" }).Host.HdModels);
        Assert.True(SessionSpec.Parse(new[] { "--no-hd-models", "--hd-models=MyModels" }).Host.NoHdModels);
        Assert.Null(SessionSpec.Parse(new[] { "--hd=Packs" }).Host.HdModels);
    }

    /// <summary><c>--mods=</c> names the mods folder, empty naming none, and absent leaves the default.</summary>
    [Fact]
    public void TheModsFolderFlagParses()
    {
        Assert.Null(SessionSpec.Parse(new[] { "--fly" }).Host.Mods);
        Assert.Equal(@"C:\test\Mods", SessionSpec.Parse(new[] { @"--mods=C:\test\Mods" }).Host.Mods);
        Assert.Equal("", SessionSpec.Parse(new[] { "--mods=" }).Host.Mods);
        Assert.Null(SessionSpec.Parse(new[] { "--mod-folder=X" }).Host.Mods);
    }

    /// <summary><c>--hd-sounds=</c> names the sound pack folder, empty naming none, and absent leaves
    /// config.json's.</summary>
    [Fact]
    public void TheSoundPackFlagParses()
    {
        Assert.Null(SessionSpec.Parse(new[] { "--fly" }).Host.HdSounds);
        Assert.Equal("MySounds", SessionSpec.Parse(new[] { "--hd-sounds=MySounds" }).Host.HdSounds);
        Assert.Equal("", SessionSpec.Parse(new[] { "--hd-sounds=" }).Host.HdSounds);
        Assert.Null(SessionSpec.Parse(new[] { "--hd-models=Packs" }).Host.HdSounds);
    }
}
