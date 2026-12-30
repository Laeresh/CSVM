using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3;
using CSVM.Mech3.Files;
using CSVM.Spec;
using CSVM.UI.Menu;
using CSVM.UI.Screens;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// Instant Action's Course option over a stand-in course list. It covers the chapters it makes
/// eligible for stunt flying, its rows, and its exit solo and as a race. The spec that exit derives
/// is set against the one <c>--stunt --course=</c> builds.
/// </summary>
public class InstantActionCourseTests
{
    private const string Sample = "sample_out_and_back";

    private static readonly MenuSeatChoice Seat = new("player_fury", Array.Empty<int>());

    [Fact]
    public void ACourseMakesAChapterWithoutDangerZonesEligibleAndLeavesTheLobbyRuleAlone()
    {
        var bare = Feature(new Dictionary<string, string[]>());
        var withCourse = Feature(new Dictionary<string, string[]> { ["C2B"] = new[] { "cloud_loop" } });

        Assert.False(bare.StuntOffered("C2B"));
        Assert.False(bare.AllowsEnvironment(1, InstantActionFeature.StuntKey));
        Assert.True(withCourse.StuntOffered("C2B"));
        Assert.True(withCourse.AllowsEnvironment(1, InstantActionFeature.StuntKey));
        // The local lobby's Stunt Race and the static rule read the Danger Zones alone.
        Assert.False(MenuChapters.DangerZonesFor("C2B"));
        Assert.False(InstantActionFeature.EnvironmentAllowed(1, InstantActionFeature.StuntKey));
        Assert.DoesNotContain(InstantActionFeature.MissionTypesFor("C2B"), m => m.Key == InstantActionFeature.StuntKey);

        withCourse.SelectEnvironment(1);
        withCourse.ConfirmEnvironment();
        Assert.Contains(withCourse.MissionTypes, m => m.Key == InstantActionFeature.StuntKey);
        // No Danger Zones to fall back on, so the chapter opens on its first course with no such row.
        Assert.Equal(new[] { "cloud_loop" }, withCourse.CourseOptions);
        Assert.Equal("cloud_loop", withCourse.Course);
    }

    [Fact]
    public void TheCourseRowsAreTheDangerZonesThenTheChaptersCoursesByName()
    {
        var ia = StuntOnC1();

        Assert.Equal(new[] { InstantActionFeature.DangerZonesLabel, "a_loop", Sample }, ia.CourseOptions);
        Assert.Null(ia.Course);
        Assert.Equal(0, ia.CourseIndex);
        ia.SelectCourse(2);
        Assert.Equal(Sample, ia.Course);
        Assert.Equal(2, ia.CourseIndex);
        ia.SelectCourse(0);
        Assert.Null(ia.Course);
        Assert.Throws<ArgumentOutOfRangeException>(() => ia.SelectCourse(3));

        // A chapter without the picked course drops the pick; a discard drops it too.
        ia.SelectCourse(2);
        ia.SelectEnvironment(2);
        ia.ConfirmEnvironment();
        Assert.Null(ia.Course);
        ia.SelectEnvironment(0);
        ia.ConfirmEnvironment();
        ia.SelectCourse(1);
        ia.Discard();
        Assert.Null(ia.Course);
    }

    [Fact]
    public void TheCourseRowsShowTitlesAndPickFileNames()
    {
        var ia = new InstantActionFeature(_ => InstantAction.Defaults(), code => code == "C1" ? new[] { ("a_loop", "a_loop"), (Sample, "Airfield Out and Back") } : Array.Empty<(string, string)>());
        ia.ConfirmEnvironment();
        ia.SelectMissionType(2);

        Assert.Equal(new[] { InstantActionFeature.DangerZonesLabel, "a_loop", "Airfield Out and Back" }, ia.CourseOptions);
        ia.SelectCourse(2);
        Assert.Equal(Sample, ia.Course);
        Assert.Equal(2, ia.CourseIndex);
        Assert.Equal(Sample, ia.BuildExit(new[] { Seat }).Course);
    }

    [Fact]
    public void ACourseIsOfferedOnAStuntRunWhateverTheBoardHolds()
    {
        var ia = StuntOnC1();
        ia.SelectCourse(2);

        Assert.True(ia.OffersCourse);
        Assert.Equal(Sample, ia.LaunchCourse);

        ia.SelectMissionType(0);
        Assert.False(ia.OffersCourse);
        Assert.Null(ia.LaunchCourse);
    }

    [Fact]
    public void AChapterWithCoursesAloneOffersStuntFlyingAndTheCourseToASecondSeatAndABotRow()
    {
        var ia = Feature(new Dictionary<string, string[]> { ["C2B"] = new[] { "cloud_loop" } });
        ia.SelectEnvironment(1);
        ia.ConfirmEnvironment();
        Assert.True(ia.StuntOffered("C2B"));
        Assert.True(ia.AllowsEnvironment(1, InstantActionFeature.StuntKey));
        ia.SelectMissionType(ia.MissionTypes.ToList().FindIndex(m => m.Key == InstantActionFeature.StuntKey));
        Assert.True(ia.OffersCourse);

        var two = ia.BuildExit(new[] { Seat, Seat });
        Assert.Equal(("C2B", "cloud_loop", 2), (two.Chapter, two.Course, two.Seats.Count));
        Assert.Null(two.InstantAction);

        ia.RaceBots = true;
        var bot = new VsBotEntry("player_kestrel", Net.NetBotSkill.Veteran, 0, "Bot 1");
        var withBot = ia.BuildExit(new[] { Seat }, bots: new[] { bot });
        Assert.Equal(("cloud_loop", 1), (withBot.Course, withBot.Bots?.Count));
        Assert.Null(withBot.InstantAction);
    }

    [Fact]
    public void ACourseLeavesWithNoDefAndASecondPilotAndRacingBotsFlyItInTheRaceWindow()
    {
        var ia = StuntOnC1();
        ia.SelectCourse(2);

        var solo = ia.BuildExit(new[] { Seat });
        Assert.Equal("C1", solo.Chapter);
        Assert.Equal(MenuMode.Stunt, solo.Mode);
        Assert.Equal(Sample, solo.Course);
        Assert.Null(solo.InstantAction);
        Assert.Null(solo.Bots);
        Assert.Null(solo.Match);
        Assert.Same(MenuReturnDestination.InstantAction, MenuReturnDestination.ForLaunch(solo));

        // A bot row the toggle leaves off stays on the board, and the run stays solo.
        var bot = new VsBotEntry("player_kestrel", Net.NetBotSkill.Veteran, 0, "Bot 1");
        var idle = ia.BuildExit(new[] { Seat }, bots: new[] { bot });
        Assert.Equal((Sample, (IReadOnlyList<VsBotEntry>?)null, (VersusRules?)null), (idle.Course, idle.Bots, idle.Match));

        ia.RaceBots = true;
        ia.SelectRaceWindow(2);
        var race = ia.BuildExit(new[] { Seat, Seat }, bots: new[] { bot });
        Assert.Equal(Sample, race.Course);
        Assert.Null(race.InstantAction);
        Assert.Equal(new[] { bot }, race.Bots);
        Assert.Equal(new VersusRules(0, 10, MissionType: DogfightMissionType.StuntRace), race.Match);
        Assert.Same(MenuReturnDestination.InstantAction, MenuReturnDestination.ForLaunch(race));
    }

    [Fact]
    public void TheCourseExitDerivesTheSpecTheCommandLineBuilds()
    {
        var ia = StuntOnC1();
        ia.SelectCourse(2);
        var exit = ia.BuildExit(new[] { Seat });

        var menu = SessionSpec.FromMenu(SessionSpec.Parse(Array.Empty<string>()), exit.Chapter,
            exit.Seats.Select(s => s.PlaneNode).ToList(), exit.Mode, exit.InstantAction, bots: exit.Bots, course: exit.Course);
        var cli = SessionSpec.Parse(new[] { "--stunt", $"--course=C1/{Sample}", $"--plane={Seat.PlaneNode}" });

        Assert.Equal(cli.Kind.Course, menu.Kind.Course);
        Assert.Null(menu.Kind.CourseRefusal);
        Assert.Equal(cli.Kind.CourseRefusal, menu.Kind.CourseRefusal);
        Assert.Equal(cli.World.Chapter, menu.World.Chapter);
        Assert.Equal(cli.World.Mission, menu.World.Mission);
        Assert.Equal(cli.Kind.Stunt, menu.Kind.Stunt);
        Assert.Equal(cli.Kind.Versus, menu.Kind.Versus);
        Assert.Equal(cli.Aircraft.Players, menu.Aircraft.Players);
        Assert.Equal(cli.Aircraft.PlaneName, menu.Aircraft.PlaneName);
        Assert.Equal(cli.World.IaDef, menu.World.IaDef);
        Assert.Equal(cli.Match.VsBots.Count, menu.Match.VsBots.Count);
        Assert.Equal(DogfightMissionType.Deathmatch, menu.Match.MissionType);
        Assert.Equal(cli.Match.MissionType, menu.Match.MissionType);
    }

    [Fact]
    public void AMenuCourseWithTwoSeatsAndABotRowIsTheSpecTheCommandLineBuilds()
    {
        var bot = new VsBotEntry("player_kestrel", Net.NetBotSkill.Ace, 0, "Bot 1");
        var menu = SessionSpec.FromMenu(SessionSpec.Parse(Array.Empty<string>()), "C1", new[] { "player_fury", "player_bhawk" },
            MenuMode.Stunt, bots: new[] { bot }, course: Sample);
        var cli = SessionSpec.Parse(new[] { "--stunt", $"--course=C1/{Sample}", "--plane=player_fury,player_bhawk", "--vs-bot=player_kestrel:skill=ace" });

        Assert.Null(menu.Kind.CourseRefusal);
        Assert.Null(cli.Kind.CourseRefusal);
        Assert.Equal(cli.Kind.Course, menu.Kind.Course);
        Assert.Equal(cli.World.Chapter, menu.World.Chapter);
        Assert.Equal(cli.World.Mission, menu.World.Mission);
        Assert.Equal(cli.Kind.Stunt, menu.Kind.Stunt);
        Assert.Equal(cli.Aircraft.Players, menu.Aircraft.Players);
        Assert.Equal(2, menu.Aircraft.Players);
        Assert.Equal(cli.Match.VsBots.Select(b => (b.Plane, b.Skill)), menu.Match.VsBots.Select(b => (b.Plane, b.Skill)));
        Assert.Equal(DogfightMissionType.StuntRace, menu.Match.MissionType);
        Assert.Equal(cli.Match.MissionType, menu.Match.MissionType);
        Assert.Equal(cli.Match.VsKills, menu.Match.VsKills);
        Assert.Equal(cli.Match.VsTimeMinutes, menu.Match.VsTimeMinutes);
    }

    [Fact]
    public void TheTwoSeatBotRaceCourseExitDerivesTheSpecTheCommandLineBuildsInThePickedWindow()
    {
        var ia = StuntOnC1();
        ia.SelectCourse(2);
        ia.RaceBots = true;
        ia.SelectRaceWindow(2);
        var bot = new VsBotEntry("player_kestrel", Net.NetBotSkill.Ace, 0, "Bot 1");
        var exit = ia.BuildExit(new[] { Seat, new MenuSeatChoice("player_bhawk", Array.Empty<int>()) }, bots: new[] { bot });

        // The launcher's own call over the exit.
        var menu = SessionSpec.FromMenu(SessionSpec.Parse(Array.Empty<string>()), exit.Chapter, exit.Seats.Select(s => s.PlaneNode).ToList(),
            exit.Mode, exit.InstantAction, vsKills: exit.Match?.KillTarget, vsTimeMinutes: exit.Match?.TimeLimitMinutes,
            vsLives: exit.Match?.Lives, missionType: exit.Match?.MissionType ?? DogfightMissionType.Deathmatch, bots: exit.Bots, course: exit.Course);
        var cli = SessionSpec.Parse(new[] { "--stunt", $"--course=C1/{Sample}", "--players=2", "--plane=player_fury,player_bhawk", "--vs-bot=player_kestrel:skill=ace" });

        Assert.Null(menu.Kind.CourseRefusal);
        Assert.Null(cli.Kind.CourseRefusal);
        Assert.Equal(cli.Kind.Course, menu.Kind.Course);
        Assert.Equal(cli.World.Chapter, menu.World.Chapter);
        Assert.Equal(cli.World.Mission, menu.World.Mission);
        Assert.Equal(cli.Kind.Stunt, menu.Kind.Stunt);
        Assert.Equal(cli.Kind.Versus, menu.Kind.Versus);
        Assert.Equal(cli.Aircraft.Players, menu.Aircraft.Players);
        Assert.Equal(cli.World.IaDef, menu.World.IaDef);
        Assert.Equal(cli.Match.VsBots.Select(b => (b.Plane, b.Skill)), menu.Match.VsBots.Select(b => (b.Plane, b.Skill)));
        Assert.Equal(DogfightMissionType.StuntRace, menu.Match.MissionType);
        Assert.Equal(cli.Match.MissionType, menu.Match.MissionType);
        Assert.Equal(0, menu.Match.VsKills);
        Assert.Equal(cli.Match.VsKills, menu.Match.VsKills);

        // The one field the command line cannot set: the race window the Race Time box picked. Each
        // match clock is its own window.
        Assert.Equal(10, menu.Match.StuntRaceMinutes);
        Assert.Equal(menu.Match.StuntRaceMinutes, menu.Match.VsTimeMinutes);
        Assert.Equal(cli.Match.StuntRaceMinutes, cli.Match.VsTimeMinutes);
    }

    [Fact]
    public void AMenuCourseKeepsTheCommandLinesRefusalsAndTheCommandLinesCourseRidesNoMenuLaunch()
    {
        var bare = SessionSpec.Parse(Array.Empty<string>());
        var bareStage = SessionSpec.FromMenu(SessionSpec.Parse(new[] { "--stage=empty" }), "C1", new[] { "player_fury" }, MenuMode.Stunt, course: Sample);
        Assert.Equal(("C1", Sample), bareStage.Kind.Course);
        Assert.NotNull(bareStage.Kind.CourseRefusal);

        var flown = SessionSpec.Parse(new[] { $"--course=C1/{Sample}" });
        Assert.NotNull(flown.Kind.Course);
        var free = SessionSpec.FromMenu(flown, "C3", new[] { "player_fury" }, MenuMode.Free);
        Assert.Null(free.Kind.Course);
        Assert.Null(free.Kind.CourseRefusal);
        Assert.Equal("C3", free.World.Chapter);
    }

    [Fact]
    public void EveryPresetKeepsItsMissionTypeWhereCoursesWidenTheList()
    {
        var plain = new InstantActionFeature(_ => InstantAction.Defaults());
        var everywhere = new InstantActionFeature(_ => InstantAction.Defaults(), _ => new[] { ("any", "any") });
        for (int i = 0; i < InstantActionFeature.Presets.Count; i++)
        {
            plain.ApplyPreset(i);
            everywhere.ApplyPreset(i);
            Assert.Equal(plain.MissionType.Key, everywhere.MissionType.Key);
        }
    }

    [Fact]
    public void ACourseLoadScreenWritesItsNameAndOneLineInTheBlurbsPlace()
    {
        var lines = LoadScreens.Texts(null, "SAMPLE_OUT_AND_BACK", ZrdrSet.None, new Messages(), "Fly through every gate in order.");

        Assert.Equal(2, lines.Count);
        Assert.Equal(("SAMPLE_OUT_AND_BACK", 70f, 35f), (lines[0].Text, lines[0].X, lines[0].Y));
        Assert.Equal(("Fly through every gate in order.", 360f, 135f, 400f), (lines[1].Text, lines[1].X, lines[1].Y, lines[1].Width));
        Assert.Single(LoadScreens.Texts(null, "FREE FLIGHT", ZrdrSet.None, new Messages()));
    }

    [Fact]
    public void APickedCourseRefusesTheSeatsAndRacingBotsItLeavesOutAndNothingElse()
    {
        int balmoral = Flight.Hangar.StockAirframes.IdOf("player_balmoral") ?? -1;
        int fury = Flight.Hangar.StockAirframes.IdOf("player_fury") ?? -1;
        var loads = new List<(string Chapter, string Name)>();
        var ia = new InstantActionFeature(_ => InstantAction.Defaults(), code => code == "C1" ? new[] { ("a_loop", "a_loop"), (Sample, Sample) } : Array.Empty<(string, string)>(),
            (chapter, name) =>
            {
                loads.Add((chapter, name));
                return name == Sample ? Limited(chapter, name, fury) : null;
            });
        ia.ConfirmEnvironment();
        ia.SelectMissionType(2);
        Assert.True(ia.Admits("player_balmoral"));

        ia.SelectCourse(2);
        Assert.Equal(("C1", Sample), loads[^1]);
        Assert.True(ia.Admits("player_fury"));
        Assert.False(ia.Admits("player_balmoral"));
        Assert.True(ia.Admits("not_a_plane"));
        Assert.Equal($"The course C1/{Sample} cannot be flown: it admits only player_fury, not player_balmoral.", ia.PlaneRefusal(new[] { "player_fury", "player_balmoral" }));

        // A bot answers to the list only while the bots race; Random always stands.
        Assert.True(ia.AdmitsBot(balmoral));
        ia.RaceBots = true;
        Assert.False(ia.AdmitsBot(balmoral));
        Assert.True(ia.AdmitsBot(fury));
        Assert.True(ia.AdmitsBot(Net.DogfightLobbySeat.RandomAirframe));

        // Off the course (another mission, the Danger Zones, a discard) every plane flies.
        ia.SelectMissionType(0);
        Assert.True(ia.Admits("player_balmoral") && ia.AdmitsBot(balmoral));
        ia.SelectMissionType(2);
        ia.SelectCourse(0);
        Assert.True(ia.Admits("player_balmoral") && ia.AdmitsBot(balmoral));
        ia.SelectCourse(2);
        ia.Discard();
        Assert.True(ia.Admits("player_balmoral"));
    }

    [Fact]
    public void ABotRowOnARefusedPlaneGoesBackToRandomAndTheRestKeepTheirs()
    {
        int balmoral = Flight.Hangar.StockAirframes.IdOf("player_balmoral") ?? -1;
        int fury = Flight.Hangar.StockAirframes.IdOf("player_fury") ?? -1;
        var bots = new DogfightBots();
        int on = bots.Add(Array.Empty<string>(), 0).Id;
        int kept = bots.Add(Array.Empty<string>(), 0).Id;
        int random = bots.Add(Array.Empty<string>(), 0).Id;
        bots.SetAirframe(on, balmoral);
        bots.SetAirframe(kept, fury);

        bots.ResetRefused(a => a != balmoral);

        Assert.True(bots.ById(on)!.Value.RandomPlane);
        Assert.Equal(fury, bots.ById(kept)!.Value.Airframe);
        Assert.True(bots.ById(random)!.Value.RandomPlane);
    }

    // A course admitting only the airframes given, its gates beside the point.
    private static Flight.Modes.Course Limited(string chapter, string name, params int[] planes) =>
        new(chapter, name, new Flight.Modes.SpawnPoint(Godot.Vector3.Zero, 0f), Array.Empty<Flight.Modes.CourseGate>(), Array.Empty<Flight.Modes.SequenceEntry>())
        {
            Planes = planes,
        };

    // Each course shows its file name, as a file without a title does.
    private static InstantActionFeature Feature(Dictionary<string, string[]> courses) =>
        new(_ => InstantAction.Defaults(), code => courses.TryGetValue(code, out var names) ? names.Select(n => (n, n)).ToList() : new List<(string, string)>());

    // Stunt flying on the first environment, C1, which ships Danger Zones and two stand-in courses.
    private static InstantActionFeature StuntOnC1()
    {
        var ia = Feature(new Dictionary<string, string[]> { ["C1"] = new[] { "a_loop", Sample } });
        ia.ConfirmEnvironment();
        ia.SelectMissionType(2);
        Assert.Equal(InstantActionFeature.StuntKey, ia.MissionType.Key);
        return ia;
    }
}
