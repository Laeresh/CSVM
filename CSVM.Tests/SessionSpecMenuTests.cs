using System;
using System.Collections.Generic;
using System.Linq;
using CSVM;
using CSVM.Bindings;
using CSVM.Mech3;
using CSVM.Spec;
using CSVM.UI.Menu;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// What a menu launch resolves to. The pixel goldens never open the menu and the resolution
/// baseline drives the CLI only, so these facts stand behind the launch leg alone.
/// </summary>
public class SessionSpecMenuTests
{
    [Fact]
    public void AMenuLaunchIsAlwaysFlightOverAChapterWorld()
    {
        var spec = Menu(Cli(), "C4", MenuMode.Free, "player_fury");

        Assert.Equal(SessionMode.Fly, spec.Kind.Mode);
        Assert.True(spec.Kind.Fly);
        Assert.True(spec.Kind.WorldMode);
        Assert.False(spec.Kind.Viewer);
        Assert.Equal("C4", spec.World.Chapter);
        Assert.Equal("player_fury", spec.Aircraft.PlaneName);
        Assert.Equal(1, spec.Aircraft.Players);
    }

    /// <summary>A bare launch resolves to the menu, and the menu's pick turns it into flight,
    /// the CLI spec itself is never flight, so this is the whole reason the factory exists.</summary>
    [Fact]
    public void ABareLaunchShowsTheMenuAndTheMenuPickFliesIt()
    {
        var cli = Cli();
        Assert.Equal(SessionMode.Menu, cli.Kind.Mode);
        Assert.True(cli.ShowsMenu);

        Assert.Equal(SessionMode.Fly, Menu(cli, "C1", MenuMode.Free, "player_bhawk").Kind.Mode);
    }

    /// <summary>The menu launches flight even when the command line asked for a static view: the
    /// pick is an answer, not another vote. `--viewer --menu` is the launch that proves it.</summary>
    [Fact]
    public void TheMenuBeatsAViewerCommandLine()
    {
        var cli = Cli("--viewer", "--menu", "--plane=player_kestrel");
        Assert.Equal(SessionMode.Viewer, cli.Kind.Mode);

        var spec = Menu(cli, "C2", MenuMode.Free, "player_fury");
        Assert.Equal(SessionMode.Fly, spec.Kind.Mode);
        Assert.False(spec.Kind.Viewer);
        Assert.Equal("player_fury", spec.Aircraft.PlaneName);
    }

    [Fact]
    public void OnePlanePerPlayerStatesThePlayerCount()
    {
        var spec = Menu(Cli(), "C1", MenuMode.Free, "player_bhawk", "player_fury", "player_kestrel");

        Assert.Equal(3, spec.Aircraft.Players);
        Assert.Equal(new[] { "player_bhawk", "player_fury", "player_kestrel" }, spec.Aircraft.PlaneNames);
        // Every single-plane path reads PlaneName, which is the first pick.
        Assert.Equal("player_bhawk", spec.Aircraft.PlaneName);
    }

    [Fact]
    public void AStuntPickTakesTheStuntSpawnListAndAFreeFlightPickTakesTheDefault()
    {
        Assert.Equal("stunt_flying", Menu(Cli(), "C1", MenuMode.Stunt, "player_bhawk").World.Scenario);
        Assert.True(Menu(Cli(), "C1", MenuMode.Stunt, "player_bhawk").Kind.Stunt);

        Assert.Equal("zeppelin_run", Menu(Cli(), "C1", MenuMode.Free, "player_bhawk").World.Scenario);
        Assert.False(Menu(Cli(), "C1", MenuMode.Free, "player_bhawk").Kind.Stunt);
    }

    /// <summary>The third mode: a Dogfight pick takes the dogfight_ace spawn list and sets
    /// Versus, not Stunt, the two modifiers are mutually exclusive from the menu, same as from
    /// the CLI's fixed `--vs`/`--stunt` precedence.</summary>
    [Fact]
    public void AVersusPickTakesTheDogfightAceSpawnList()
    {
        var spec = Menu(Cli(), "C1", MenuMode.Versus, "player_bhawk", "player_fury");

        Assert.Equal("dogfight_ace", spec.World.Scenario);
        Assert.True(spec.Kind.Versus);
        Assert.False(spec.Kind.Stunt);
        Assert.Equal(SessionMode.Fly, spec.Kind.Mode);
        Assert.Equal(2, spec.Aircraft.Players);
    }

    /// <summary>Dogfight's two match rules: the shipped defaults stand when no screen offers them,
    /// a screen's choice reaches the spec, and a spelled-out flag beats that choice, which is what
    /// keeps a scripted `--vs --vs-kills=` run saying what it asks for whatever a menu was left
    /// at.</summary>
    [Fact]
    public void TheMenusMatchRulesReachTheSpecAndTheFlagsStillBeatThem()
    {
        var bare = Cli();
        Assert.False(bare.Match.VsKillsExplicit);
        Assert.False(bare.Match.VsTimeExplicit);

        var untouched = Menu(bare, "C1", MenuMode.Versus, "player_bhawk", "player_fury");
        Assert.Equal(5, untouched.Match.VsKills);
        Assert.Equal(5, untouched.Match.VsTimeMinutes);

        var chosen = SessionSpec.FromMenu(bare, "C1", new[] { "player_bhawk", "player_fury" },
            MenuMode.Versus, vsKills: 12, vsTimeMinutes: 0);
        Assert.Equal(12, chosen.Match.VsKills);
        Assert.Equal(0, chosen.Match.VsTimeMinutes);

        var pinned = Cli("--vs-kills=3", "--vs-time=9");
        Assert.True(pinned.Match.VsKillsExplicit);
        Assert.True(pinned.Match.VsTimeExplicit);
        var beaten = SessionSpec.FromMenu(pinned, "C1", new[] { "player_bhawk", "player_fury" },
            MenuMode.Versus, vsKills: 12, vsTimeMinutes: 0);
        Assert.Equal(3, beaten.Match.VsKills);
        Assert.Equal(9, beaten.Match.VsTimeMinutes);

        // One flag alone: the other rule is still the screen's.
        var half = SessionSpec.FromMenu(Cli("--vs-time=9"), "C1", new[] { "player_bhawk", "player_fury" },
            MenuMode.Versus, vsKills: 12, vsTimeMinutes: 0);
        Assert.Equal(12, half.Match.VsKills);
        Assert.Equal(9, half.Match.VsTimeMinutes);
    }

    /// <summary>The lobby's lives rule reaches the spec the same way, and the two flags beat it.</summary>
    [Fact]
    public void TheLobbysLivesRuleReachesTheSpecAndTheFlagsStillBeatIt()
    {
        var bare = Cli();
        Assert.Equal(0, bare.Match.VsLives);
        Assert.True(bare.Match.VsAutoRespawn);

        var chosen = SessionSpec.FromMenu(bare, "C1", new[] { "player_bhawk" }, MenuMode.Versus, vsLives: 2, vsAutoRespawn: false);
        Assert.Equal(2, chosen.Match.VsLives);
        Assert.False(chosen.Match.VsAutoRespawn);

        // ABLE-TO-FAIL CONTROL: spelled-out flags win over the lobby's choice.
        var pinned = Cli("--vs-lives=4", "--vs-no-respawn");
        Assert.True(pinned.Match.VsLivesExplicit);
        Assert.True(pinned.Match.VsAutoRespawnExplicit);
        var beaten = SessionSpec.FromMenu(pinned, "C1", new[] { "player_bhawk" }, MenuMode.Versus, vsLives: 2, vsAutoRespawn: true);
        Assert.Equal(4, beaten.Match.VsLives);
        Assert.False(beaten.Match.VsAutoRespawn);
    }

    /// <summary>Every menu Dogfight flies the chapter's MP1 map, split screen or on the wire. A
    /// <c>--mission</c> cannot move it, since a guest hears the host's mission type and not its command line.</summary>
    [Fact]
    public void AMenuDeathmatchFliesMp1WhateverTheCommandLineNames()
    {
        Assert.Equal("MP1", SessionSpec.DeathmatchMission);
        Assert.Equal(SessionSpec.DeathmatchMission, Menu(Cli(), "C3", MenuMode.Versus, "player_bhawk").World.Mission);
        Assert.Equal(SessionSpec.DeathmatchMission, Menu(Cli("--mission=IA1"), "C1", MenuMode.Versus, "player_bhawk", "player_fury").World.Mission);

        // ABLE-TO-FAIL CONTROL: free flight and Danger Zones still fly the command line's mission.
        Assert.Equal("IA1", Menu(Cli(), "C3", MenuMode.Free, "player_bhawk").World.Mission);
        Assert.Equal("M02", Menu(Cli("--mission=M02"), "C3", MenuMode.Stunt, "player_bhawk").World.Mission);
    }

    /// <summary>A tester who pinned a scenario alongside a bare launch keeps it, in all three
    /// modes, the re-derivation is a default, not an override.</summary>
    [Fact]
    public void AnExplicitScenarioSurvivesEveryMenuMode()
    {
        var cli = Cli("--scenario=hangar_run");

        Assert.Equal("hangar_run", Menu(cli, "C1", MenuMode.Free, "player_bhawk").World.Scenario);
        Assert.Equal("hangar_run", Menu(cli, "C1", MenuMode.Stunt, "player_bhawk").World.Scenario);
        Assert.Equal("hangar_run", Menu(cli, "C1", MenuMode.Versus, "player_bhawk").World.Scenario);
    }

    /// <summary>Nothing a previous launch settled reaches the next one. Every field the factory
    /// writes is asserted against the SECOND pick, not the first, this is the property that used
    /// to rest on three hand-written patches in the caller. Each expected value differs from BOTH
    /// the first pick and the parse default, so a dropped write cannot pass by landing on one.</summary>
    [Fact]
    public void ASecondLaunchKeepsNothingFromTheFirst()
    {
        var cli = Cli();
        var first = Menu(cli, "C4", MenuMode.Stunt, "player_fury", "player_bhawk");
        Assert.Equal("stunt_flying", first.World.Scenario);
        Assert.Equal(2, first.Aircraft.Players);

        var second = SessionSpec.FromMenu(cli, "C2", new[] { "player_kestrel" }, MenuMode.Free);
        Assert.Equal("C2", second.World.Chapter);
        Assert.Equal("player_kestrel", second.Aircraft.PlaneName);
        Assert.Equal(new[] { "player_kestrel" }, second.Aircraft.PlaneNames);
        Assert.Equal(1, second.Aircraft.Players);
        Assert.False(second.Kind.Stunt);
        Assert.Equal("zeppelin_run", second.World.Scenario);
    }

    /// <summary>Deriving from the pristine spec and patching the live one agree on every field the
    /// factory writes, which is what makes the change from one to the other behaviour-neutral. The
    /// second launch is the case that could have differed: it is the first one whose base carries a
    /// previous pick.</summary>
    [Fact]
    public void DerivingFreshAgreesWithPatchingTheLiveSpec()
    {
        var cli = Cli("--menu");
        var first = Menu(cli, "C4", MenuMode.Stunt, "player_fury", "player_bhawk");

        var fresh = SessionSpec.FromMenu(cli, "C2", new[] { "player_kestrel" }, MenuMode.Free);
        var patched = SessionSpec.FromMenu(first, "C2", new[] { "player_kestrel" }, MenuMode.Free);

        Assert.Equal(fresh.World.Chapter, patched.World.Chapter);
        Assert.Equal(fresh.Aircraft.PlaneName, patched.Aircraft.PlaneName);
        Assert.Equal(fresh.Aircraft.PlaneNames, patched.Aircraft.PlaneNames);
        Assert.Equal(fresh.Aircraft.Players, patched.Aircraft.Players);
        Assert.Equal(fresh.Kind.Stunt, patched.Kind.Stunt);
        Assert.Equal(fresh.Kind.Versus, patched.Kind.Versus);
        Assert.Equal(fresh.Kind.Mode, patched.Kind.Mode);
        Assert.Equal(fresh.Kind.WorldMode, patched.Kind.WorldMode);
        Assert.Equal(fresh.World.Scenario, patched.World.Scenario);
    }

    /// <summary>The command line still settles everything the pick does not name, the pick is a
    /// chapter, some planes and a mode, not a whole session.</summary>
    [Fact]
    public void EverythingThePickDoesNotNameStillComesFromTheCommandLine()
    {
        var cli = Cli("--menu", "--mission=M02", "--seed=7", "--mute", "--volume=0", "--no-fog", "--anim-lod=1");
        var spec = Menu(cli, "C3", MenuMode.Free, "player_bhawk");

        Assert.Equal("M02", spec.World.Mission);
        Assert.Equal(7ul, spec.Placement.Seed);
        Assert.True(spec.Host.Mute);
        Assert.Equal(0f, spec.Host.Volume);
        Assert.True(spec.Look.NoFog);
        Assert.Equal(1, spec.Look.AnimLod);
    }

    /// <summary>Splitscreen is capped by the rig, not by the pick.</summary>
    [Fact]
    public void ThePlayerCountIsClampedToTheRigsCapacity()
    {
        var many = new List<string>();
        for (int i = 0; i < 9; i++)
        {
            many.Add("player_bhawk");
        }
        Assert.Equal(Display.SplitScreen.MaxPlayers, SessionSpec.FromMenu(Cli(), "C1", many, MenuMode.Free).Aircraft.Players);
    }

    // ---- The third mode and its chapter roster ---------------------------------------------------

    /// <summary>The three flight modes, in the order <see cref="MenuMode"/>'s ordinals carry them.</summary>
    [Fact]
    public void TheThreeMenuModesExistInRowOrder()
    {
        var modes = (MenuMode[])Enum.GetValues(typeof(MenuMode));
        Assert.Equal(new[] { MenuMode.Free, MenuMode.Stunt, MenuMode.Versus }, modes);
    }

    /// <summary>The chapter roster rule (<see cref="MenuChapters.For"/>). Stunt Flying hides C1C and
    /// C2B, which ship no <c>dzones</c>, so a stunt run there would be an empty free flight. The
    /// original hides "the clouds" from stunt for the same reason. Every other mode offers all eight.</summary>
    [Fact]
    public void StuntFlyingHidesTheChaptersWithoutDangerZones()
    {
        Assert.Equal(
            new[] { "C1", "C1B", "C2", "C3", "C4", "C5" },
            MenuChapters.For(MenuMode.Stunt).Select(c => c.Code));
        Assert.Equal(8, MenuChapters.For(MenuMode.Free).Count);
        Assert.Equal(8, MenuChapters.For(MenuMode.Versus).Count);
    }
    // ---- Instant Action wizard steps 1-2 --------------------------

    /// <summary>The Environment screen's roster, in the decoded dropdown order, seven rows,
    /// C1C never among them (the chapter Instant Action omits). Matches
    /// docs/formats/instant-action.md's "Environment → chapter" table exactly.</summary>
    [Fact]
    public void TheEnvironmentScreenOffersTheDecodedSevenInOrder()
    {
        Assert.Equal(
            new[] { "C1", "C2B", "C3", "C5", "C1B", "C4", "C2" },
            UI.Menu.InstantActionFeature.Environments.Select(e => e.Code));
    }

    /// <summary>The MissionType screen's roster for one environment: all four mission types except
    /// on "the clouds" (C2B), whose own `disallow_missions` bars Stunt Flying, the same rule
    /// `ChapterCodesFor`/`StuntFlyingHidesTheChaptersWithoutDangerZones` already exercises from the
    /// plain Chapter screen's side, read here from the Environment screen's.</summary>
    [Fact]
    public void MissionTypeHidesStuntFlyingOnlyWhereTheChapterBarsIt()
    {
        Assert.Equal(
            new[] { "dogfight_ace", "dogfight_squadron", "stunt_flying", "zeppelin_run" },
            UI.Menu.InstantActionFeature.MissionTypesFor("C1").Select(m => m.Key));
        Assert.Equal(
            new[] { "dogfight_ace", "dogfight_squadron", "zeppelin_run" },
            UI.Menu.InstantActionFeature.MissionTypesFor("C2B").Select(m => m.Key));
    }

    /// <summary>Every one of the seven Instant Action environments offers at least the three
    /// mission types no chapter's `disallow_missions` ever bars, ace, squadron and zeppelin are
    /// never filtered, only stunt is.</summary>
    [Fact]
    public void EveryEnvironmentOffersAceSquadronAndZeppelin()
    {
        foreach (string code in UI.Menu.InstantActionFeature.Environments.Select(e => e.Code))
        {
            var keys = UI.Menu.InstantActionFeature.MissionTypesFor(code).Select(m => m.Key);
            Assert.Contains("dogfight_ace", keys);
            Assert.Contains("dogfight_squadron", keys);
            Assert.Contains("zeppelin_run", keys);
        }
    }

    // ---- Instant Action wizard steps 3-5, one build path -----------

    /// <summary>When the wizard hands over a built <c>InstantActionDef</c>, IT, not the picked
    /// <see cref="MenuMode"/>, decides <see cref="WorldSpec.Scenario"/>/<see cref="ModeSpec.Stunt"/>.
    /// The wizard already knows exactly which of the four mission types was picked. So this
    /// replaces H15's own approximation (mission type mapped onto whichever of Free/Stunt it most
    /// resembled) now that a real build path exists.</summary>
    [Theory]
    [InlineData("dogfight_ace", false)]
    [InlineData("dogfight_squadron", false)]
    [InlineData("stunt_flying", true)]
    [InlineData("zeppelin_run", false)]
    public void AnIaDefsOwnMissionTypeDecidesScenarioAndStunt(string missionType, bool expectStunt)
    {
        var def = WizardDef(missionType);
        var spec = SessionSpec.FromMenu(Cli(), "C1", new[] { "player_bhawk" }, MenuMode.Stunt, def);

        Assert.Equal(missionType, spec.World.Scenario);
        Assert.Equal(expectStunt, spec.Kind.Stunt);
        Assert.False(spec.Kind.Versus);
        Assert.Same(def, spec.World.IaDef);
    }

    /// <summary>Every CLI launch and every Free Flight/Dogfight menu pick carries no
    /// <c>InstantActionDef</c> at all, so <see cref="WorldSpec.IaDef"/> stays null. It is the same
    /// backward-compatible default every existing <c>FromMenu</c> call site (this file's own
    /// 4-argument calls included) already relies on.</summary>
    [Fact]
    public void IaDefIsNullOutsideInstantAction()
    {
        Assert.Null(Cli().World.IaDef);
        Assert.Null(Menu(Cli(), "C1", MenuMode.Free, "player_bhawk").World.IaDef);
        Assert.Null(Menu(Cli(), "C1", MenuMode.Versus, "player_bhawk", "player_fury").World.IaDef);
    }

    /// <summary>Decision 8a's own promise, checked at the seam <c>FireLaunch</c> actually calls.
    /// The flown-wingmen clamp is a Plane-screen DISPLAY concern
    /// (<c>InstantActionRuntime.FlownWingmen</c>), never a rewrite of the def. A 4-player wizard
    /// launch and its 1-player equivalent carry the exact same <c>NumWingmen</c>, because
    /// <c>FromMenu</c> never reads <paramref name="planeNodes"/>'s length into
    /// <see cref="WorldSpec.IaDef"/> at all.</summary>
    [Fact]
    public void AFourPlayerAndAOnePlayerLaunchCarryTheSameWizardDefUntouched()
    {
        var def = WizardDef("dogfight_squadron");

        var onePlayer = SessionSpec.FromMenu(Cli(), "C1", new[] { "player_bhawk" }, MenuMode.Stunt, def);
        var fourPlayers = SessionSpec.FromMenu(Cli(), "C1",
            new[] { "player_bhawk", "player_fury", "player_kestrel", "player_warhawk" }, MenuMode.Stunt, def);

        Assert.Equal(1, onePlayer.Aircraft.Players);
        Assert.Equal(4, fourPlayers.Aircraft.Players);
        Assert.Equal(def.NumWingmen, onePlayer.World.IaDef!.NumWingmen);
        Assert.Equal(def.NumWingmen, fourPlayers.World.IaDef!.NumWingmen);
        Assert.Equal(onePlayer.World.IaDef!.NumWingmen, fourPlayers.World.IaDef!.NumWingmen);
    }

    /// <summary>A menu-chosen fit rides the spec per pane, and an absent one is empty rather than
    /// null so the bind site can index without a guard of its own.</summary>
    [Fact]
    public void AMenuLaunchCarriesOneFitPerPane()
    {
        var mine = new Flight.Weapons.LoadoutChoice();
        mine.SetPylon(1, "wep_14");
        var spec = SessionSpec.FromMenu(Cli(), "C4", new[] { "player_fury", "player_bhawk" },
            MenuMode.Free, iaDef: null, loadouts: new Flight.Weapons.LoadoutChoice?[] { mine, null });

        Assert.Equal(2, spec.Aircraft.MenuLoadouts.Count);
        Assert.Equal("wep_14", spec.Aircraft.MenuLoadouts[0]!.PylonFor(1));
        Assert.Null(spec.Aircraft.MenuLoadouts[1]);
        Assert.Empty(Menu(Cli(), "C4", MenuMode.Free, "player_fury").Aircraft.MenuLoadouts);
    }

    /// <summary>A cabin launch is co-op flight over the story position, at the number of seats that
    /// joined. The count is the one <c>LaunchCampaign</c> takes off its pad list, so a spec that
    /// says two seats is a spec whose caller had two pad bindings to hand over.</summary>
    [Fact]
    public void ACampaignLaunchFliesOneSeatPerJoinedPlayer()
    {
        var solo = SessionSpec.FromCampaign(Cli(), "Rosie", 3, new[] { "player_bhawk" }, 1);
        var pair = SessionSpec.FromCampaign(Cli(), "Rosie", 3,
            new[] { "player_bhawk", "player_fury" }, 2);

        Assert.Equal(1, solo.Aircraft.Players);
        Assert.Equal(2, pair.Aircraft.Players);
        Assert.True(pair.Match.Coop);
        Assert.Equal(SessionMode.Fly, pair.Kind.Mode);
        Assert.Equal("player_bhawk", pair.Aircraft.PlaneName);
    }

    /// <summary>⚠ Why a cabin launch has to hand its join-flow pad binding over rather than let the
    /// host re-derive one. The roster split is the fallback, and for the ordinary two-seat setup,
    /// one pad and the keyboard, it gives that pad to seat 1, which already has the keyboard, and
    /// seat 2 nothing. Both pilots then fly the same plane. Steam Remote Play Together makes this
    /// the NORMAL shape, since the remote pilot's controller is the host's only pad.</summary>
    [Fact]
    public void TheRosterSplitCannotStandInForTheJoinFlowsBinding()
    {
        var derived = Pads.AssignPads(2, new List<int> { 0 });

        Assert.Equal(new[] { 0 }, derived![0]); // seat 1: the pad AND the keyboard
        Assert.Empty(derived[1]);               // seat 2: nothing to fly with

        // What the join flow knows and the roster cannot: seat 2 is the one that claimed pad 0.
        var joined = new[] { Array.Empty<int>(), new[] { 0 } };
        Assert.NotEqual(joined[1], derived[1]);
    }

    // ---- Which aircraft each pane actually flies -------------------------------------------------

    /// <summary>The wizard writes PLAYER 1's pick into the def's player_plane, so that field is a
    /// label rather than an override: each pane flies the aircraft its own pilot selected. Taking
    /// it as an override is what put player 2 in player 1's aircraft.</summary>
    [Fact]
    public void AnInstantActionWizardLaunchLeavesEveryPaneItsOwnPick()
    {
        var spec = SessionSpec.FromMenu(Cli(), "C1", new[] { "player_bhawk", "player_fury" },
            MenuMode.Stunt, WizardDef("stunt_flying"));

        Assert.Null(Session.Roster.HumanFieldPlanes.InstantActionOverride(spec.World, "player_bhawk"));
        Assert.Equal("player_bhawk", Session.Roster.HumanFieldPlanes.PlaneFor(spec.Aircraft, 0));
        Assert.Equal("player_fury", Session.Roster.HumanFieldPlanes.PlaneFor(spec.Aircraft, 1));
    }

    /// <summary>A def read off a file has no per-player pick behind it, so its one player_plane
    /// still stands for every human, the reading <c>--ia=</c> has always had.</summary>
    [Fact]
    public void AnIaFileLaunchStillPutsEveryHumanInTheDefsPlane()
    {
        var spec = Cli("--ia=mission.json", "--plane=player_bhawk,player_fury");

        Assert.Equal("player_kestrel", Session.Roster.HumanFieldPlanes.InstantActionOverride(spec.World, "player_kestrel"));
    }

    /// <summary>The screenshot aid's pointer, which stands in for seat 0's on the Original
    /// presentation: two authored numbers, then a word per button held, and no pointer at all from
    /// a spec that spells fewer than two, since a half-read point would shoot the wrong
    /// widget.</summary>
    [Fact]
    public void TheDebugPointerTakesTwoAuthoredNumbersAndAWordPerHeldButton()
    {
        Assert.Null(Cli().Labs.DebugPointer);
        Assert.Equal((400f, 454f, false, false), Cli("--debug-pointer=400,454").Labs.DebugPointer);
        Assert.Equal((400f, 454.5f, true, false), Cli("--debug-pointer=400,454.5,down").Labs.DebugPointer);
        Assert.Equal((400f, 454f, false, false), Cli("--debug-pointer=400,454,up").Labs.DebugPointer);
        // The secondary button on its own, and both at once: the credits screen's hidden line is
        // held open by the right button alone, so neither word implies the other.
        Assert.Equal((320f, 320f, false, true), Cli("--debug-pointer=320,320,right").Labs.DebugPointer);
        Assert.Equal((320f, 320f, true, true), Cli("--debug-pointer=320,320,down,right").Labs.DebugPointer);
        Assert.Null(Cli("--debug-pointer=400").Labs.DebugPointer);
        Assert.Null(Cli("--debug-pointer=left,454").Labs.DebugPointer);
        Assert.Null(Cli("--debug-pointer=").Labs.DebugPointer);
    }

    [Fact]
    public void TheDebugMarqueeTakesSecondsInTheInvariantCulture()
    {
        Assert.Null(Cli().Labs.DebugMarquee);
        Assert.Equal(2.5, Cli("--debug-marquee=2.5").Labs.DebugMarquee);
        Assert.Equal(0d, Cli("--debug-marquee=-1").Labs.DebugMarquee);
        Assert.Null(Cli("--debug-marquee=soon").Labs.DebugMarquee);
    }

    [Fact]
    public void TheMenuTimeTakesSecondsInTheInvariantCulture()
    {
        Assert.Null(Cli().Labs.MenuTime);
        Assert.Equal(0.35, Cli("--menu-time=0.35").Labs.MenuTime);
        Assert.Equal(0d, Cli("--menu-time=-1").Labs.MenuTime);
        Assert.Null(Cli("--menu-time=soon").Labs.MenuTime);
    }

    private static InstantActionDef WizardDef(string missionType) => new()
    {
        MissionType = missionType,
        DisallowMissions = Array.Empty<string>(),
        PlayerPlane = "Bloodhawk",
        NumWingmen = 5,
        WingmanPlane = "Fury",
        Waves = new[] { InstantAction.EmptyWave, InstantAction.EmptyWave, InstantAction.EmptyWave, InstantAction.EmptyWave },
        CargoZeppelinNode = "vostokzep",
        PassengerZeppelinNode = "vostokzep",
        MilitaryZeppelinNode = "vostokzep",
        AceName = "Marshall Bill Redmann",
        AcePlane = "Devastator",
        AceSkill = "veteran",
        AceStats = default,
        AceAccentId = -1,
        Lives = 1,
    };

    private static SessionSpec Cli(params string[] args) => SessionSpec.Parse(args);

    private static SessionSpec Menu(SessionSpec cli, string chapter, MenuMode mode, params string[] planes)
        => SessionSpec.FromMenu(cli, chapter, planes, mode);
}
