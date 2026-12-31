using System.Collections.Generic;
using System.Linq;
using CSVM;
using CSVM.Effects;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Spec;
using CSVM.Utils;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>
/// The launch-argument resolution truth table: what each command line settles, rule by rule.
///
/// <para>Each fact here names the rule that settles its row, not merely that a row moved. This
/// file is the only thing standing behind the launch surface (no whole-command-line baseline
/// backs it up), so when a rule is added or changed, add the fact with the rule.</para>
///
/// <para>Two known defects are asserted AS THEY ARE, marked below. Both are reproduced on purpose;
/// fixing either is a behaviour change and needs its own item.</para>
/// </summary>
public class SessionSpecTests
{
    // ---- Mode arbitration ----------------------------------------------------------------------

    [Fact]
    public void ABareLaunchIsTheMenu()
    {
        var s = S();
        Assert.Equal(SessionMode.Menu, s.Kind.Mode);
        Assert.False(s.HasContentArg);
        Assert.True(s.ShowsMenu);
    }

    [Theory]
    [InlineData("--plane=player_fury")]
    [InlineData("--chapter=C4")]
    [InlineData("--chapter")]
    [InlineData("--stage=empty")]
    [InlineData("--screenshot=shot.png")]
    [InlineData("--fly")]
    [InlineData("--stunt")]
    [InlineData("--vs")]
    public void AnyContentArgFliesByDefault(string arg)
    {
        var s = S(arg);
        Assert.True(s.HasContentArg);
        Assert.Equal(SessionMode.Fly, s.Kind.Mode);
        Assert.False(s.ShowsMenu);
    }

    [Fact]
    public void ViewerOptsOutOfTheFlightDefault()
    {
        Assert.Equal(SessionMode.Viewer, S("--viewer", "--plane=player_fury").Kind.Mode);
    }

    /// <summary>Anim lab &gt; freecam &gt; viewer &gt; fly, and the winner clears the modifiers of
    /// everything it beat.</summary>
    [Fact]
    public void TheAnimLabBeatsEveryOtherMode()
    {
        var s = S("--anim-lab", "--fly", "--stunt", "--viewer", "--damage", "--freecam");
        Assert.Equal(SessionMode.AnimLab, s.Kind.Mode);
        Assert.False(s.Kind.Stunt);
        Assert.False(s.Kind.DamageLab);
    }

    /// <summary>⚠ The modifiers are the assertion that bites here. <c>Mode</c> alone cannot tell
    /// this rule from the viewer-beats-fly one below, with `--viewer` also on the line, that rule
    /// clears the same modifiers and the mode ternary reaches Freecam either way. So the case that
    /// isolates the freecam rule carries NO other mode flag: the stunt and damage-lab modifiers have
    /// nobody else to clear them.</summary>
    [Fact]
    public void FreecamBeatsFlightAndTheViewer()
    {
        var s = S("--freecam", "--fly", "--stunt", "--viewer", "--damage");
        Assert.Equal(SessionMode.Freecam, s.Kind.Mode);
        Assert.False(s.Kind.Stunt);
        Assert.False(s.Kind.DamageLab);

        var stunting = S("--freecam", "--stunt");
        Assert.Equal(SessionMode.Freecam, stunting.Kind.Mode);
        Assert.False(stunting.Kind.Stunt);

        var damaged = S("--freecam", "--damage");
        Assert.Equal(SessionMode.Freecam, damaged.Kind.Mode);
        Assert.False(damaged.Kind.DamageLab);
    }

    [Fact]
    public void TheViewerBeatsFlight()
    {
        var s = S("--viewer", "--fly", "--stunt");
        Assert.Equal(SessionMode.Viewer, s.Kind.Mode);
        Assert.False(s.Kind.Stunt);
    }

    [Fact]
    public void ANodeStageForcesTheViewerAndItsChapter()
    {
        var s = S("--node=hk_zep", "--fly", "--freecam");
        Assert.Equal(SessionMode.Viewer, s.Kind.Mode);
        // The subtree comes out of the chapter's gamez, so asking for one asks for that world.
        Assert.True(s.World.ChapterGiven);
    }

    [Fact]
    public void ANodeStageDoesNotBeatTheAnimLab()
    {
        Assert.Equal(SessionMode.AnimLab, S("--anim-lab", "--node=hk_zep").Kind.Mode);
    }

    [Theory]
    [InlineData("--damage")]
    [InlineData("--markers")]
    [InlineData("--weapon-test")]
    public void TheseFlagsVoteForTheViewer(string arg) => Assert.Equal(SessionMode.Viewer, S(arg).Kind.Mode);

    [Theory]
    [InlineData("--damage-test")]
    [InlineData("--effects-test")]
    public void TheseProbesVoteForTheFreecam(string arg) => Assert.Equal(SessionMode.Freecam, S(arg).Kind.Mode);

    [Theory]
    [InlineData("--play-anim=waterfall")]
    [InlineData("--debug-anim-ui")]
    public void TheseFlagsVoteForTheAnimLab(string arg) => Assert.Equal(SessionMode.AnimLab, S(arg).Kind.Mode);

    /// <summary>The four mode bools are computed from <c>Mode</c>, so exactly one is ever true,
    /// the property hand-written per-mode predicates get wrong one term at a time.</summary>
    [Theory]
    [InlineData("--fly")]
    [InlineData("--viewer")]
    [InlineData("--freecam")]
    [InlineData("--anim-lab")]
    public void AtMostOneModeBoolIsEverTrue(string arg)
    {
        var s = S(arg);
        int on = (s.Kind.Fly ? 1 : 0) + (s.Kind.Viewer ? 1 : 0) + (s.Kind.Freecam ? 1 : 0) + (s.Kind.AnimLab ? 1 : 0);
        Assert.True(on <= 1, $"{arg} lit {on} mode bools");
    }

    [Fact]
    public void TheProbeThatCoercedTheModeIsNamed()
    {
        Assert.Equal(SessionProbe.DamageTest, S("--damage-test").Probe);
        Assert.Equal(SessionProbe.EffectsTest, S("--effects-test").Probe);
        Assert.Equal(SessionProbe.WeaponTest, S("--weapon-test").Probe);
        Assert.Equal(SessionProbe.None, S("--freecam").Probe);
    }

    // ---- Step order IS the behaviour -----------------------------------------------------------

    /// <summary>`--stunt` moves the spawn list BEFORE arbitration can clear the stunt flag, so a
    /// mode that beats flight still inherits the stunt spawn list. Reordering those two steps is a
    /// behaviour change that looks like tidying.</summary>
    [Fact]
    public void StuntPicksItsSpawnListBeforeArbitrationCanClearIt()
    {
        var s = S("--anim-lab", "--stunt");
        Assert.Equal(SessionMode.AnimLab, s.Kind.Mode);
        Assert.False(s.Kind.Stunt);
        Assert.Equal("stunt_flying", s.World.Scenario);
    }

    [Fact]
    public void APinnedScenarioSurvivesStunt()
    {
        var s = S("--stunt", "--scenario=hangar_run");
        Assert.True(s.Kind.Stunt);
        Assert.Equal("hangar_run", s.World.Scenario);
        Assert.True(s.World.ScenarioExplicit);
    }

    // ---- --vs (Versus / "Dogfight") ---------------------------------------------------------

    [Fact]
    public void VsParsesToFlightWithTheVersusModifier()
    {
        var s = S("--vs");
        Assert.Equal(SessionMode.Fly, s.Kind.Mode);
        Assert.True(s.Kind.Versus);
        Assert.False(s.Kind.Stunt);
    }

    /// <summary>Not last-flag-wins like the rest of the parser: `--vs` beats `--stunt` by FIXED
    /// precedence whichever order they appear in, and says so.</summary>
    [Fact]
    public void VsBeatsStuntByFixedPrecedenceWithAWarning()
    {
        var vsThenStunt = S("--vs", "--stunt");
        Assert.True(vsThenStunt.Kind.Versus);
        Assert.False(vsThenStunt.Kind.Stunt);
        Assert.Contains(vsThenStunt.Warnings, w => w.Message.Contains("--vs beats --stunt"));

        var stuntThenVs = S("--stunt", "--vs");
        Assert.True(stuntThenVs.Kind.Versus);
        Assert.False(stuntThenVs.Kind.Stunt);
        Assert.Contains(stuntThenVs.Warnings, w => w.Message.Contains("--vs beats --stunt"));
    }

    /// <summary>`--course=` is a stunt run in its chapter's IA1 world, whatever chapter or mission
    /// was asked for, with the chapter read case-blind.</summary>
    /// <summary>A course whose chapter folder names a generated world, <c>&lt;biome&gt;[-coast]-&lt;seed&gt;</c>, flies over
    /// that world on its biome's borrowed chapter. The course lab edits it there too.</summary>
    [Fact]
    public void ACourseInAGeneratedWorldsFolderFliesOverThatWorld()
    {
        var s = S("--course=appalachia-7/Ridge_Run");
        Assert.Null(s.Kind.CourseRefusal);
        Assert.Equal(("APPALACHIA-7", "Ridge_Run"), s.Kind.Course);
        Assert.Equal("appalachia", s.World.GeneratedBiome);
        Assert.Equal(7, s.World.GeneratedSeed);
        Assert.Equal(BiomeProfile.Named("appalachia")!.Chapter, s.World.Chapter);
        Assert.Equal("IA1", s.World.Mission);

        var edit = S("--freecam", "--course-edit=desert-coast-3");
        Assert.Equal(("desert", 3, true), (edit.World.GeneratedBiome, edit.World.GeneratedSeed!.Value, edit.World.GeneratedCoast));
        Assert.Null(GeneratedWorld.ParseCourseFolder("C2"));
        Assert.Null(GeneratedWorld.ParseCourseFolder("tundra-3"));
    }

    [Fact]
    public void CourseIsAStuntRunInItsChaptersInstantActionWorld()
    {
        var s = S("--chapter=C4", "--mission=M01", "--course=c2/loop");
        Assert.Equal(SessionMode.Fly, s.Kind.Mode);
        Assert.True(s.Kind.Stunt);
        Assert.Equal(("C2", "loop"), s.Kind.Course);
        Assert.Null(s.Kind.CourseRefusal);
        Assert.Equal("C2", s.World.Chapter);
        Assert.Equal("IA1", s.World.Mission);
        Assert.Equal("stunt_flying", s.World.Scenario);
    }

    /// <summary>A Dogfight, the command line's network session and the bare stage refuse a course.
    /// The world is left alone on a refusal.</summary>
    [Theory]
    [InlineData("--vs")]
    [InlineData("--net-host=127.0.0.1:47600")]
    [InlineData("--net-join=127.0.0.1:47600")]
    [InlineData("--stage=empty")]
    public void CourseRefusesADogfightANetworkSessionAndTheBareStage(string other)
    {
        var s = S("--course=C2/loop", other);
        Assert.NotNull(s.Kind.Course);
        Assert.NotNull(s.Kind.CourseRefusal);
        Assert.Equal("C1", s.World.Chapter);
    }

    /// <summary>`--net-host`/`--net-join` have no lobby to carry the course, and the refusal says
    /// where to pick one. A lobby's Stunt Race on the host's course flies on every machine.</summary>
    [Theory]
    [InlineData("--net-host=127.0.0.1:47600")]
    [InlineData("--net-join=127.0.0.1:47600")]
    public void ANetworkCourseFliesFromTheLobbyAloneAndTheCommandLineIsToldSo(string net)
    {
        Assert.Contains("lobby's Mission Options", S("--course=C2/loop", net).Kind.CourseRefusal);

        // A lobby's launch flies it, even in a process whose command line named the network.
        var lobby = SessionSpec.FromMenu(S("--mute", net), "C2", new[] { "player_fury" }, MenuMode.Stunt,
            vsTimeMinutes: 5, missionType: DogfightMissionType.StuntRace, course: "loop", fromLobby: true);
        Assert.Equal(("C2", "loop"), lobby.Kind.Course);
        Assert.Null(lobby.Kind.CourseRefusal);
        Assert.Equal(SessionSpec.StuntRaceMission, lobby.World.Mission);
        Assert.Equal(DogfightMissionType.StuntRace, lobby.Match.MissionType);

        // ABLE-TO-FAIL CONTROL: any other menu launch in that process still meets the refusal. A
        // lobby's launch keeps the refusals that are not about the network.
        var instantAction = SessionSpec.FromMenu(S("--mute", net), "C2", new[] { "player_fury" }, MenuMode.Stunt, course: "loop");
        Assert.Contains("lobby's Mission Options", instantAction.Kind.CourseRefusal);
        var dogfight = SessionSpec.FromMenu(S("--mute"), "C2", new[] { "player_fury" }, MenuMode.Versus, course: "loop", fromLobby: true);
        Assert.NotNull(dogfight.Kind.CourseRefusal);
    }

    /// <summary>A second local pilot and race bots each fly a run of the course in one race.</summary>
    [Theory]
    [InlineData("--players=2")]
    [InlineData("--plane=player_fury,player_bhawk")]
    [InlineData("--vs-bots=1")]
    [InlineData("--vs-bot=player_fury:skill=ace")]
    public void CourseFliesWithLocalPilotsAndRaceBots(string other)
    {
        var s = S("--course=C2/loop", other);
        Assert.Equal(("C2", "loop"), s.Kind.Course);
        Assert.Null(s.Kind.CourseRefusal);
        Assert.Equal("C2", s.World.Chapter);
        Assert.Equal("IA1", s.World.Mission);
        Assert.Equal(2, s.Aircraft.Players + s.Match.VsBots.Count);
    }

    [Theory]
    [InlineData("--course=loop")]
    [InlineData("--course=/loop")]
    [InlineData("--course=C2/")]
    public void CourseRefusesAValueThatIsNotChapterSlashName(string arg) =>
        Assert.Contains("<chapter>/<name>", S(arg).Kind.CourseRefusal);

    /// <summary>A mode that beats flight drops the course with the stunt run, rather than refuse.</summary>
    [Fact]
    public void CourseIsDroppedByAModeThatBeatsFlight()
    {
        var s = S("--freecam", "--course=C2/loop");
        Assert.Null(s.Kind.Course);
        Assert.Null(s.Kind.CourseRefusal);
        Assert.Contains(s.Warnings, w => w.Message.Contains("--course"));
        Assert.Null(S("--stunt").Kind.Course);
    }

    /// <summary>`--course-edit=` is the freecam over its chapter's IA1 world, with or without a course name.</summary>
    [Theory]
    [InlineData("--course-edit=c2/loop", "loop")]
    [InlineData("--course-edit=C2", null)]
    [InlineData("--course-edit=C2/", null)]
    public void CourseEditIsTheFreecamInItsChaptersInstantActionWorld(string arg, string? name)
    {
        var s = S("--chapter=C4", "--mission=M01", "--fly", arg);
        Assert.Equal(SessionMode.Freecam, s.Kind.Mode);
        Assert.Equal(("C2", name), s.Kind.CourseEdit);
        Assert.Equal("C2", s.World.Chapter);
        Assert.Equal("IA1", s.World.Mission);
    }

    [Fact]
    public void CourseEditIsDroppedByTheAnimLabAndRefusesAnEmptyChapter()
    {
        var lab = S("--anim-lab", "--course-edit=C2/loop");
        Assert.Equal(SessionMode.AnimLab, lab.Kind.Mode);
        Assert.Null(lab.Kind.CourseEdit);
        Assert.Contains(lab.Warnings, w => w.Message.Contains("--course-edit"));
        var empty = S("--course-edit=/loop");
        Assert.Null(empty.Kind.CourseEdit);
        Assert.Contains(empty.Warnings, w => w.Message.Contains("<chapter>[/<name>]"));
        Assert.Null(S("--freecam").Kind.CourseEdit);
    }

    [Fact]
    public void VsKillsAndVsTimeDefaultToFiveAndFive()
    {
        var s = S("--vs");
        Assert.Equal(5, s.Match.VsKills);
        Assert.Equal(5, s.Match.VsTimeMinutes);
    }

    [Fact]
    public void VsKillsAndVsTimeTakeExplicitValues()
    {
        var s = S("--vs", "--vs-kills=10", "--vs-time=15");
        Assert.Equal(10, s.Match.VsKills);
        Assert.Equal(15, s.Match.VsTimeMinutes);
    }

    /// <summary>0 disables the limit, a match with both at 0 has no end condition, which is
    /// accepted here (the win/lose flow that would need to guard against it is a later item).</summary>
    [Fact]
    public void ZeroDisablesEitherVsLimit()
    {
        var s = S("--vs", "--vs-kills=0", "--vs-time=0");
        Assert.Equal(0, s.Match.VsKills);
        Assert.Equal(0, s.Match.VsTimeMinutes);
    }

    /// <summary>The menu enforces at least 2 joined pilots before it will start a match; the CLI
    /// has no join flow to gate on, so it only warns and runs with what --players= asked for.</summary>
    [Fact]
    public void VsWithOnePlayerWarnsButStillRuns()
    {
        var s = S("--vs", "--players=1");
        Assert.True(s.Kind.Versus);
        Assert.Equal(1, s.Aircraft.Players);
        Assert.Contains(s.Warnings, w => w.Message.Contains("needs at least 2 pilots"));

        Assert.Empty(S("--vs", "--players=2").Warnings);
    }

    [Fact]
    public void VsNamesItsModeVs() => Assert.Equal("vs", S("--vs").ModeName);

    [Fact]
    public void VsDefaultsToTheDogfightAceScenario() => Assert.Equal("dogfight_ace", S("--vs").World.Scenario);

    [Fact]
    public void AnExplicitScenarioBeatsVssDefault()
    {
        var s = S("--vs", "--scenario=hangar_run");
        Assert.True(s.Kind.Versus);
        Assert.Equal("hangar_run", s.World.Scenario);
        Assert.True(s.World.ScenarioExplicit);
    }

    // ---- --coop -----------------------------------------------

    [Fact]
    public void CoopParsesTrueAndLeavesFlyUnaffected()
    {
        var s = S("--fly", "--coop");
        Assert.Equal(SessionMode.Fly, s.Kind.Mode);
        Assert.True(s.Match.Coop);
        Assert.False(s.Kind.Versus);
    }

    [Fact]
    public void CoopDefaultsToFalse() => Assert.False(S("--fly").Match.Coop);

    /// <summary>`--vs`'s FFA is explicit and outranks `--coop`, whichever order they're given in,
    /// dropped with a warning rather than racing `--vs` at the assembler.</summary>
    [Fact]
    public void VsDropsCoopWithAWarning()
    {
        var vsThenCoop = S("--vs", "--coop");
        Assert.True(vsThenCoop.Kind.Versus);
        Assert.False(vsThenCoop.Match.Coop);
        Assert.Contains(vsThenCoop.Warnings, w => w.Message.Contains("--coop has no effect with --vs"));

        var coopThenVs = S("--coop", "--vs");
        Assert.True(coopThenVs.Kind.Versus);
        Assert.False(coopThenVs.Match.Coop);
        Assert.Contains(coopThenVs.Warnings, w => w.Message.Contains("--coop has no effect with --vs"));
    }

    // ---- The launchscreen decision -------------------------------------------------------------

    [Fact]
    public void MenuForcesTheLaunchscreenAlongsideAContentArg()
    {
        var s = S("--menu", "--chapter=C4");
        Assert.Equal(SessionMode.Fly, s.Kind.Mode);
        Assert.True(s.ShowsMenu);
    }

    /// <summary>⚠ KNOWN DEFECT, asserted as it is: `--run-tests` resolves to a session that would
    /// show the launchscreen. The harness is saved only by returning before the menu branch, so the
    /// correctness of the test runner rests on statement order in the caller.</summary>
    [Fact]
    public void RunTestsStillResolvesToShowingTheMenu()
    {
        var s = S("--run-tests");
        Assert.False(s.HasContentArg);
        Assert.True(s.ShowsMenu);
    }

    // ---- The boot sequence decision ------------------------------------------------------------

    /// <summary>The rule the boot sequence rests on: a bare launch plays it and every other launch
    /// does not, so no test, golden or perf run grows by the three movies.</summary>
    [Fact]
    public void OnlyABareLaunchPlaysTheBootSequence()
    {
        Assert.True(S().PlaysBootSequence);
        Assert.False(S().Kind.SkipIntro);
    }

    /// <summary>Any argument suppresses it, which is why <c>--skip-intro</c> is documented for the
    /// desktop shortcut rather than as a general suppressor. The rows are the argument every
    /// scripted surface carries: the engine harness, a golden, a perf run, and a launch that still
    /// shows the launchscreen.</summary>
    [Theory]
    [InlineData("--run-tests")]
    [InlineData("--screenshot=shot.png")]
    [InlineData("--det")]
    [InlineData("--mute")]
    [InlineData("--volume=1.0")]
    [InlineData("--menu")]
    [InlineData("--chapter=C4")]
    [InlineData("--movie=zipper")]
    [InlineData("--not-a-flag")]
    public void AnyArgumentAtAllSuppressesTheBootSequence(string arg)
        => Assert.False(S(arg).PlaysBootSequence);

    /// <summary>The photosensitivity warning stands before the boot sequence a player sees, never before a
    /// launch without one, a <c>--det</c> run or a scripted one.</summary>
    [Fact]
    public void OnlyAPlayersBootSequenceIsWarnedOf()
    {
        Assert.True(S().WarnsOfFlashing);
        Assert.True(S("--volume=1.0", "--intro").WarnsOfFlashing);
        Assert.False(S("--skip-intro").WarnsOfFlashing);
        Assert.False(S("--volume=1.0").WarnsOfFlashing);
        Assert.False(S("--intro", "--det").WarnsOfFlashing);
        Assert.False(S("--intro", "--run-tests").WarnsOfFlashing);
        Assert.False(S("--intro", "--screenshot=shot.png").WarnsOfFlashing);
    }

    /// <summary><c>--skip-intro</c> denies the sequence by meaning, not by being one more argument,
    /// and it neither selects content nor hides the launchscreen.</summary>
    [Fact]
    public void SkipIntroDeniesTheSequenceAndNothingElse()
    {
        var s = S("--skip-intro");
        Assert.True(s.Kind.SkipIntro);
        Assert.False(s.PlaysBootSequence);
        Assert.False(s.HasContentArg);
        Assert.True(s.ShowsMenu);
        Assert.Equal(SessionMode.Menu, s.Kind.Mode);
    }

    /// <summary><c>--intro</c> is the other direction: it plays the sequence despite the arguments
    /// that would otherwise suppress it. The rows are what the two launch scripts prepend and what
    /// a judging run would pair it with.</summary>
    [Theory]
    [InlineData("--volume=1.0")]
    [InlineData("--mute")]
    [InlineData("--menu")]
    [InlineData("--not-a-flag")]
    public void IntroPlaysTheSequenceDespiteAnotherArgument(string arg)
        => Assert.True(S("--intro", arg).PlaysBootSequence);

    /// <summary>It selects no content and forces no mode, so a launch carrying it still reaches
    /// the launchscreen the sequence hands off to.</summary>
    [Fact]
    public void IntroSelectsNoContentAndForcesNoMode()
    {
        var s = S("--intro");
        Assert.True(s.Kind.ForceIntro);
        Assert.True(s.PlaysBootSequence);
        Assert.False(s.HasContentArg);
        Assert.True(s.ShowsMenu);
        Assert.Equal(SessionMode.Menu, s.Kind.Mode);
    }

    /// <summary><c>--skip-intro</c> wins whichever order the two are given in: a suppressor another
    /// flag can overrule is not a suppressor.</summary>
    [Fact]
    public void SkipIntroBeatsIntroBothWaysRound()
    {
        Assert.False(S("--intro", "--skip-intro").PlaysBootSequence);
        Assert.False(S("--skip-intro", "--intro").PlaysBootSequence);
    }

    /// <summary>Nothing automatic reaches it: the flag has to be typed, so a launch that carries
    /// only what a scripted surface passes still plays nothing.</summary>
    [Theory]
    [InlineData("--run-tests")]
    [InlineData("--screenshot=x.png")]
    [InlineData("--volume=1.0")]
    public void WithoutTheFlagAScriptedLaunchStillPlaysNothing(string arg)
    {
        Assert.False(S(arg).Kind.ForceIntro);
        Assert.False(S(arg).PlaysBootSequence);
    }

    /// <summary>A launch that builds content shows no launchscreen, which is the branch the
    /// sequence lives in, so the flag does nothing there however the rule reads.</summary>
    [Fact]
    public void IntroShowsNoLaunchscreenAlongsideAContentArgument()
        => Assert.False(S("--intro", "--chapter=C4").ShowsMenu);

    // ---- ModeName: the log file's name and the startup line's ----------------------------------

    [Theory]
    [InlineData("anim-lab", "--anim-lab")]
    [InlineData("test", "--damage-test")]
    [InlineData("test", "--run-tests")]
    [InlineData("dump", "--dump-markers")]
    [InlineData("dump", "--dump-config")]
    [InlineData("freecam", "--freecam")]
    [InlineData("viewer", "--viewer")]
    [InlineData("stunt", "--stunt")]
    [InlineData("fly", "--fly")]
    public void TheSessionShapeNamesItself(string expected, string arg)
        => Assert.Equal(expected, S(arg).ModeName);

    /// <summary>⚠ KNOWN DEFECT, asserted as it is: `--dump-flight` is missing from the "dump" arm,
    /// so it logs as a menu session.</summary>
    [Fact]
    public void DumpFlightIsMissingFromTheDumpArm()
        => Assert.Equal("menu", S("--dump-flight").ModeName);

    // ---- Scripted sessions ---------------------------------------------------------------------

    [Fact]
    public void TheFlagDrivingTheSessionIsNamedInPrecedenceOrder()
    {
        Assert.Equal("--screenshot", S("--screenshot=a.png", "--run-tests", "--damage-test").ScriptedBy);
        Assert.Equal("--damage-test", S("--damage-test", "--run-tests").ScriptedBy);
        Assert.Equal("--run-tests", S("--run-tests").ScriptedBy);
        Assert.Equal("", S("--fly").ScriptedBy);
    }

    [Fact]
    public void ControlPortHidesTheWindowAndPinsTheRun()
    {
        var s = S("--control=7777", "--chapter=C1");
        Assert.Equal(7777, s.Host.ControlPort);
        Assert.True(s.IsScripted);
        Assert.True(s.Det);
        Assert.Equal("--control", s.DetVia);
        Assert.Null(S("--fly").Host.ControlPort);
    }

    [Theory]
    [InlineData("--no-focus")]
    [InlineData("--screenshot=a.png")]
    [InlineData("--run-tests")]
    [InlineData("--dump-markers")]
    [InlineData("--dump-weapons")]
    [InlineData("--dump-loadout")]
    [InlineData("--dump-config")]
    [InlineData("--damage-test")]
    [InlineData("--effects-test")]
    [InlineData("--weapon-test")]
    public void AScriptedSessionHidesItsWindow(string arg) => Assert.True(S(arg).IsScripted);

    [Theory]
    [InlineData("--fly")]
    [InlineData("--viewer")]
    [InlineData("--freecam")]
    [InlineData("--anim-lab")]
    public void AnInteractiveSessionAsksForFocus(string arg) => Assert.False(S(arg).IsScripted);

    /// <summary>⚠ KNOWN DRIFT, asserted as it is: `--dump-flight` drives and ends the session (so it
    /// turns the <c>--det</c> bundle on) yet is not a term of <see cref="SessionSpec.IsScripted"/>,
    /// so its window still asks for focus. Same omission as the ModeName arm above.</summary>
    [Fact]
    public void DumpFlightTurnsDetOnButIsNotCountedAsScripted()
    {
        var s = S("--dump-flight");
        Assert.Equal("--dump-flight", s.ScriptedBy);
        Assert.True(s.Det);
        Assert.False(s.IsScripted);
    }

    /// <summary>The stick report hides its window and logs as a dump, but leaves the bundle off.
    /// The bundle's <c>--no-pads</c> would empty the Godot roster the gap-filler subtracts.</summary>
    [Fact]
    public void DumpSticksIsScriptedButKeepsThePads()
    {
        var s = S("--dump-sticks");
        Assert.True(s.Probes.DumpSticks);
        Assert.True(s.IsScripted);
        Assert.Equal("dump", s.ModeName);
        Assert.Equal("", s.ScriptedBy);
        Assert.False(s.Det);
        Assert.False(s.PadsDisabled);
        Assert.Equal(0, s.Probes.DumpSticksWatch);
    }

    [Theory]
    [InlineData("--dump-sticks=15", 15)]
    [InlineData("--dump-sticks=500", 120)]
    [InlineData("--dump-sticks=0", 0)]
    [InlineData("--dump-sticks=twist", 0)]
    public void DumpSticksTakesAWatchOfOneToAHundredAndTwentySeconds(string arg, int seconds)
    {
        var s = S(arg);
        Assert.True(s.Probes.DumpSticks);
        Assert.False(s.Det);
        Assert.Equal(seconds, s.Probes.DumpSticksWatch);
    }

    // ---- The --det bundle ----------------------------------------------------------------------

    [Theory]
    [InlineData("--screenshot=a.png")]
    [InlineData("--dump-markers")]
    [InlineData("--damage-test")]
    [InlineData("--run-tests")]
    [InlineData("--det")]
    public void TheseTurnTheDeterministicBundleOn(string arg) => Assert.True(S(arg).Det);

    /// <summary>The boundary the bundle must never cross: a bare interactive launch keeps its
    /// randomness.</summary>
    [Fact]
    public void ABareFlightIsNotDeterministic()
    {
        var s = S("--fly");
        Assert.False(s.Det);
        Assert.False(s.SeedPinned);
        Assert.False(s.PadsDisabled);
        Assert.True(s.Placement.SpawnIndex < 0);
    }

    [Fact]
    public void NoDetBeatsBothTheImplicationAndAnExplicitDet()
    {
        Assert.False(S("--screenshot=a.png", "--no-det").Det);
        Assert.False(S("--det", "--no-det").Det);
        Assert.False(S("--no-det", "--det").Det);
    }

    [Fact]
    public void WhatTurnedTheBundleOnIsAnnounced()
    {
        Assert.Equal("--det", S("--det").DetVia);
        Assert.Equal("--screenshot", S("--screenshot=a.png").DetVia);
        // An explicit --det wins the attribution even when a scripted flag would also imply it.
        Assert.Equal("--det", S("--det", "--run-tests").DetVia);
    }

    /// <summary>A pinned CHOICE beats a pinned dice roll, a seeded pick still moves when the
    /// mission's spawn list grows. An explicit `--spawn=N` still wins.</summary>
    [Fact]
    public void DetPinsTheSpawnToIndexZeroUnlessOneWasNamed()
    {
        Assert.Equal(0, S("--det").Placement.SpawnIndex);
        Assert.Equal(3, S("--det", "--spawn=3").Placement.SpawnIndex);
        Assert.Equal(-1, S("--fly").Placement.SpawnIndex);
    }

    /// <summary>A burst dithers the camera so z-fighting flickers across frames; `--det` defaults it
    /// off instead, because bit-identical frames are the one property a deterministic run is for.</summary>
    [Fact]
    public void TheJitterDefaultFollowsTheBurstAndTheBundle()
    {
        Assert.Equal(0f, S("--fly").Placement.JitterDeg);
        Assert.Equal(0.15f, S("--shots=4", "--no-det").Placement.JitterDeg);
        Assert.Equal(0f, S("--shots=4", "--det").Placement.JitterDeg);
        Assert.Equal(0.5f, S("--shots=4", "--jitter=0.5").Placement.JitterDeg);
    }

    [Fact]
    public void EveryPadIsIgnoredWhenAskedOrWhenDeterministic()
    {
        Assert.True(S("--no-pads").PadsDisabled);
        Assert.True(S("--det").PadsDisabled);
        Assert.False(S("--fly").PadsDisabled);
    }

    [Fact]
    public void TheMasterSeedIsPinnedByASeedByDetAndByTheAnimLab()
    {
        Assert.True(S("--seed=9").SeedPinned);
        Assert.True(S("--det").SeedPinned);
        // The animation debugger is deterministic by nature: its whole point is an identical replay.
        Assert.True(S("--anim-lab").SeedPinned);
        Assert.False(S("--freecam").SeedPinned);
    }

    /// <summary>An unpinned seed is drawn from the clock by the CALLER, not here, a spec that read
    /// the clock would not be a function of its args, and a baseline would differ from
    /// itself.</summary>
    [Fact]
    public void AnUnpinnedSeedIsNullRatherThanDrawnHere()
    {
        Assert.Null(S("--fly").PinnedSeed);
        Assert.Equal(Rng.DefaultSeed, S("--det").PinnedSeed);
        Assert.Equal(9ul, S("--seed=9").PinnedSeed);
        // Same args, same answer, twice, because that is the property at stake.
        Assert.Equal(S("--fly").PinnedSeed, S("--fly").PinnedSeed);
    }

    // ---- BuildsCollision: the one shared predicate, consumers must not spell it themselves -----

    [Theory]
    [InlineData("--fly")]
    [InlineData("--damage-test")]
    [InlineData("--collision", "--freecam")]
    [InlineData("--debug-damage", "--freecam")]
    public void TheseSessionsBuildTheWorldsColliders(params string[] args)
        => Assert.True(S(args).BuildsCollision);

    [Theory]
    [InlineData("--freecam")]
    [InlineData("--viewer")]
    [InlineData("--anim-lab")]
    public void TheseDoNotBuildColliders(string arg) => Assert.False(S(arg).BuildsCollision);

    /// <summary>`--debug-damage` is dropped outside the two observation modes, so it stops being a
    /// term there, flight still builds colliders on its own account.</summary>
    [Fact]
    public void DebugDamageIsNotATermWhereItIsDropped()
    {
        var s = S("--viewer", "--debug-damage");
        Assert.Null(s.Labs.DebugDamage);
        Assert.False(s.BuildsCollision);
    }

    // ---- WorldMode and the empty stage ---------------------------------------------------------

    [Theory]
    [InlineData("--fly")]
    [InlineData("--freecam")]
    [InlineData("--anim-lab")]
    public void FlightAndTheObservationModesAlwaysBuildTheWorld(string arg)
        => Assert.True(S(arg).Kind.WorldMode);

    [Fact]
    public void TheViewerBuildsAWorldOnlyWhenAChapterWasAskedFor()
    {
        Assert.False(S("--viewer", "--plane=player_fury").Kind.WorldMode);
        Assert.True(S("--viewer", "--chapter=C4").Kind.WorldMode);
        // --node= asks for a chapter implicitly.
        Assert.True(S("--node=hk_zep").Kind.WorldMode);
    }

    [Fact]
    public void TheEmptyStageReplacesTheWorldEntirely()
    {
        var s = S("--stage=empty");
        Assert.True(s.World.EmptyStage);
        Assert.False(s.Kind.WorldMode);
    }

    [Fact]
    public void AnUnknownStageIsIgnoredLoudly()
    {
        var s = S("--stage=nowhere");
        Assert.False(s.World.EmptyStage);
        Assert.Contains(s.Warnings, w => w.Message.Contains("not a known stage"));
    }

    /// <summary>The empty stage has no gamez to inspect, which is what the viewer, the anim lab and
    /// the node stage exist for.</summary>
    [Theory]
    [InlineData("--viewer")]
    [InlineData("--anim-lab")]
    [InlineData("--node=hk_zep")]
    public void TheEmptyStageIsRefusedWhereThereIsNothingToInspect(string arg)
    {
        var s = S("--stage=empty", arg);
        Assert.False(s.World.EmptyStage);
        Assert.Contains(s.Warnings, w => w.Message.Contains("no gamez to inspect"));
    }

    // ---- Players and the plane list ------------------------------------------------------------

    [Fact]
    public void APlaneListStatesThePlayerCountAndAnExplicitCountStillWins()
    {
        Assert.Equal(2, S("--fly", "--plane=player_bhawk,player_fury").Aircraft.Players);
        Assert.Equal(1, S("--fly", "--plane=player_bhawk,player_fury", "--players=1").Aircraft.Players);
        Assert.Equal("player_bhawk", S("--fly", "--plane=player_bhawk,player_fury").Aircraft.PlaneName);
    }

    [Fact]
    public void ThePlayerCountIsClampedToTheRigsCapacity()
        => Assert.Equal(Display.SplitScreen.MaxPlayers, S("--fly", "--players=9").Aircraft.Players);

    /// <summary>Splitscreen is a flight mode: it needs planes to fly.</summary>
    [Fact]
    public void AStaticViewFallsBackToOnePlayer()
    {
        var s = S("--viewer", "--players=3");
        Assert.Equal(1, s.Aircraft.Players);
        Assert.Contains(s.Warnings, w => w.Message.Contains("needs flight"));
    }

    [Fact]
    public void TheDamageLabIsThePlaneLabAndIsDroppedOverAWorld()
    {
        Assert.True(S("--damage").Kind.DamageLab);
        var s = S("--damage", "--chapter=C4");
        Assert.False(s.Kind.DamageLab);
        Assert.Contains(s.Warnings, w => w.Message.Contains("--damage is the plane lab"));
    }

    /// <summary>The weapon lab fires through a real FlightController, so it needs the flight mode,
    /// not the static viewer, unlike --weapon-test, which stays a cheap plane-only probe.</summary>
    [Theory]
    [InlineData("--weapon-lab")]
    [InlineData("--weapon-mount=wep_06")]
    [InlineData("--weapon-fire")]
    public void TheWeaponLabRoutesToFlightNotTheViewer(string flag)
    {
        Assert.Equal(SessionMode.Fly, S(flag).Kind.Mode);
    }

    [Fact]
    public void WeaponTestStillRoutesToTheViewer()
    {
        Assert.Equal(SessionMode.Viewer, S("--weapon-test").Kind.Mode);
    }

    [Fact]
    public void WeaponLabAgainstAnExplicitViewerReportsTheContradiction()
    {
        var s = S("--weapon-lab", "--viewer");
        Assert.Equal(SessionMode.Viewer, s.Kind.Mode);
        Assert.Contains(s.Warnings, w => w.Category == "core" && w.Message.Contains("need flight"));
    }

    // ---- Tools that only exist in some modes ---------------------------------------------------

    /// <summary>The numpad views orbit a FLYING plane; every other mode places its camera with
    /// `--pos`/`--direction` instead.</summary>
    [Fact]
    public void TheNumpadViewsAreDroppedOutsideFlight()
    {
        Assert.Equal(2, S("--fly", "--view=2").Placement.View);
        var s = S("--viewer", "--view=2");
        Assert.Equal(0, s.Placement.View);
        Assert.Contains(s.Warnings, w => w.Category == "core" && w.Message.Contains("flight camera"));
    }

    [Fact]
    public void AViewDigitWithNoPerspectiveFallsBackToTheChaseCamera()
    {
        var s = S("--fly", "--view=5");
        Assert.Equal(0, s.Placement.View);
        Assert.Contains(s.Warnings, w => w.Message.Contains("not a numpad view"));
    }

    /// <summary>`--view=` also spells the three SELECTED views (A1), which are a different concept
    /// from the held numpad digits and must not be read as one: naming a mode leaves
    /// <c>View</c> at the chase camera and vice versa.</summary>
    [Fact]
    public void TheViewFlagAlsoSelectsCockpitAndNose()
    {
        var cockpit = S("--fly", "--view=cockpit");
        Assert.Equal(CSVM.Flight.Airframe.PilotViewMode.Cockpit, cockpit.Placement.ViewMode);
        Assert.Equal(0, cockpit.Placement.View);
        Assert.Empty(cockpit.Warnings);
        Assert.Equal(CSVM.Flight.Airframe.PilotViewMode.Nose, S("--fly", "--view=nose").Placement.ViewMode);
        Assert.Equal(CSVM.Flight.Airframe.PilotViewMode.Chase, S("--fly", "--view=2").Placement.ViewMode);
    }

    /// <summary>Same rule as the numpad digits: the first-person modes sit on a flown aircraft's
    /// camera, so another mode is told rather than silently given a view it has no plane for.</summary>
    [Fact]
    public void TheSelectedViewModesAreDroppedOutsideFlight()
    {
        var s = S("--viewer", "--view=cockpit");
        Assert.Equal(CSVM.Flight.Airframe.PilotViewMode.Chase, s.Placement.ViewMode);
        Assert.Contains(s.Warnings, w => w.Category == "core" && w.Message.Contains("flight camera"));
    }

    /// <summary>`--fov` sets only the free camera's angle, since flight's views and the viewer's
    /// orbit own theirs. An angle Godot would clamp is reported rather than silently changed.</summary>
    [Fact]
    public void TheFovIsAFreeCameraAngleOnly()
    {
        Assert.Equal(55.5f, S("--freecam", "--fov=55.5").Placement.Fov);
        Assert.Equal(55.5f, S("--anim-lab", "--fov=55.5").Placement.Fov);
        Assert.Null(S("--freecam").Placement.Fov);
        var flight = S("--fly", "--fov=55.5");
        Assert.Null(flight.Placement.Fov);
        Assert.Contains(flight.Warnings, w => w.Category == "core" && w.Message.Contains("outside --freecam/--anim-lab"));
        var wide = S("--freecam", "--fov=180");
        Assert.Null(wide.Placement.Fov);
        Assert.Contains(wide.Warnings, w => w.Message.Contains("outside 1..179"));
    }

    /// <summary>The shared selection lives in the two world-observation modes: the viewer's LMB is
    /// already the orbit drag, and flight has no cursor.</summary>
    [Theory]
    [InlineData("--debug-select")]
    [InlineData("--debug-nodelab")]
    [InlineData("--debug-damage")]
    public void TheSelectionToolsExistOnlyInFreecamAndTheAnimLab(string tool)
    {
        Assert.NotNull(Value(S("--freecam", tool), tool));
        Assert.NotNull(Value(S("--anim-lab", tool), tool));
        Assert.Null(Value(S("--viewer", tool), tool));
        Assert.Null(Value(S("--fly", tool), tool));

        static string? Value(SessionSpec s, string tool) => tool switch
        {
            "--debug-select" => s.Labs.DebugSelect,
            "--debug-nodelab" => s.Labs.DebugNodeLab,
            _ => s.Labs.DebugDamage,
        };
    }

    /// <summary>A lab's spec value is filtered through that lab's own token grammar, so an unknown
    /// token is dropped as data rather than reaching the lab.</summary>
    [Fact]
    public void ALabSpecKeepsOnlyTheTokensItsLabUnderstands()
    {
        var s = S("--freecam", "--debug-nodelab=deps,bogus,dest");
        Assert.Equal("deps,dest", s.Labs.DebugNodeLab);
        Assert.Contains(s.Warnings, w => w.Category == "ui" && w.Message.Contains("bogus"));
    }

    /// <summary>The damage script keeps its steps in order, because the lab runs them in order.
    /// A malformed step is reported at launch as a <c>ui</c> warning naming the step.</summary>
    [Fact]
    public void ADamageScriptKeepsItsStepsInOrderAndReportsTheRest()
    {
        var s = S("--freecam", "--debug-damage=node=bld_a,hp=50,explode,tick=2,kill");
        Assert.Equal("node=bld_a,hp=50,tick=2,kill", s.Labs.DebugDamage);
        Assert.Contains(s.Warnings, w => w.Category == "ui"
            && w.Message == "--debug-damage step 'explode' is not node=/pool=/hp=/kill/reset/tick=/open, ignoring it");
    }

    /// <summary>The two lab grammars read alone. The node lab accepts <c>all</c> and keeps nothing
    /// for it, while the damage script has no <c>all</c>. Case is kept, and surrounding whitespace
    /// is not part of a token.</summary>
    [Theory]
    [InlineData("all", "", "")]
    [InlineData(" DEPS , node=Foo ,x", "DEPS,node=Foo", "x")]
    [InlineData("open,dest,deps", "open,dest,deps", "")]
    public void TheNodeLabGrammarKeepsOnlyItsTokens(string spec, string kept, string rejected)
    {
        var rejects = new List<string>();
        Assert.Equal(kept, LabSpec.ParseNodeLabSpec(spec, rejects));
        Assert.Equal(rejected, string.Join(",", rejects));
    }

    [Theory]
    [InlineData("pool=1,reset,open", "pool=1,reset,open", "")]
    [InlineData("all,kill", "kill", "all")]
    public void TheDamageScriptGrammarKeepsOnlyItsSteps(string spec, string kept, string rejected)
    {
        var rejects = new List<string>();
        Assert.Equal(kept, LabSpec.ParseDamageScript(spec, rejects));
        Assert.Equal(rejected, string.Join(",", rejects));
    }

    /// <summary>The ocean lab lives in <c>--freecam</c> alone, so its twin is dropped everywhere else,
    /// and its value keeps only what the lab can apply.</summary>
    [Fact]
    public void TheOceanLabTwinIsAFreecamFlag()
    {
        var s = S("--freecam", "--debug-ocean=height:1.4,bogus,open");
        Assert.Equal("height:1.4,open", s.Labs.DebugOcean);
        Assert.Contains(s.Warnings, w => w.Category == "ui" && w.Message.Contains("'bogus'"));
        Assert.Equal("", S("--freecam", "--debug-ocean").Labs.DebugOcean);
        Assert.Null(S("--fly", "--debug-ocean=height:1.4").Labs.DebugOcean);
        Assert.Null(S("--anim-lab", "--debug-ocean=height:1.4").Labs.DebugOcean);
        Assert.Null(S("--viewer", "--debug-ocean=height:1.4").Labs.DebugOcean);
    }

    /// <summary>The biome lab's twin is a <c>--freecam</c> flag that keeps only the tokens the lab runs. Those are open,
    /// apply, save and a known key with a number, whole where the key is.</summary>
    [Fact]
    public void TheBiomeLabTwinIsAFreecamFlag()
    {
        var s = S("--freecam", "--debug-biome=hills.depth:200,bogus,hills.height:3,sea.coast_cells:6.5,sea.coast_cells:7,apply,save,open");
        Assert.Equal("hills.depth:200,sea.coast_cells:7,apply,save,open", s.Labs.DebugBiome);
        Assert.Contains(s.Warnings, w => w.Category == "ui" && w.Message.Contains("'sea.coast_cells:6.5'"));
        Assert.Null(S("--fly", "--debug-biome=hills.depth:200").Labs.DebugBiome);
        Assert.Null(S("--viewer", "--debug-biome=apply").Labs.DebugBiome);
    }

    /// <summary>The lighting lab's twin is a <c>--freecam</c> flag too, keeping only the tokens the lab reads.</summary>
    [Fact]
    public void TheLightingLabTwinIsAFreecamFlag()
    {
        var s = S("--freecam", "--debug-lighting=zone:zone2,exposure:1.3,bogus,off,open");
        Assert.Equal("zone:zone2,exposure:1.3,off,open", s.Labs.DebugLighting);
        Assert.Contains(s.Warnings, w => w.Category == "ui" && w.Message.Contains("'bogus'"));
        Assert.Equal("", S("--freecam", "--debug-lighting").Labs.DebugLighting);
        Assert.Null(S("--fly", "--debug-lighting=exposure:1.3").Labs.DebugLighting);
        Assert.Null(S("--viewer", "--debug-lighting=exposure:1.3").Labs.DebugLighting);
    }

    // ---- Placement -----------------------------------------------------------------------------

    [Fact]
    public void ThePlacementPairMovesThePlaneInFlight()
    {
        var s = S("--fly", "--pos=10,20,30", "--direction=0,0,-1");
        Assert.Equal(new Vector3(10, 20, 30), s.Placement.SpawnAt);
        Assert.Equal(new Vector3(0, 0, -1), s.Placement.SpawnDir);
        Assert.Null(s.Placement.CamPos);
        Assert.Null(s.Placement.CamDir);
    }

    [Fact]
    public void ThePlacementPairMovesTheCameraEverywhereElse()
    {
        var s = S("--freecam", "--pos=10,20,30", "--direction=0,0,-1");
        Assert.Equal(new Vector3(10, 20, 30), s.Placement.CamPos);
        Assert.Equal(new Vector3(0, 0, -1), s.Placement.CamDir);
        Assert.Null(s.Placement.SpawnAt);
        Assert.Null(s.Placement.SpawnDir);
    }

    /// <summary>`--lookat` names a POINT and `--direction` a VECTOR; the conversion is one-way and
    /// flight-only, because the orbit view PIVOTS on the point and no direction can express that.</summary>
    [Fact]
    public void ALookAtPointBecomesADirectionInFlightOnly()
    {
        var flying = S("--fly", "--pos=0,0,0", "--lookat=0,0,-5");
        Assert.Equal(new Vector3(0, 0, -1), flying.Placement.SpawnDir);

        var looking = S("--viewer", "--pos=0,0,0", "--lookat=0,0,-5");
        Assert.Null(looking.Placement.CamDir);
        Assert.Equal(new Vector3(0, 0, -5), looking.Placement.LookAt);
    }

    [Fact]
    public void ADirectionIsNormalisedAndADegenerateOneIsDropped()
    {
        Assert.Equal(new Vector3(1, 0, 0), S("--fly", "--pos=0,0,0", "--direction=7,0,0").Placement.SpawnDir);
        Assert.Null(S("--fly", "--pos=0,0,0", "--direction=0,0,0").Placement.Direction);
    }

    /// <summary>The superseded spellings keep their old per-mode reach: `--campos` places a camera
    /// and never the plane, in any mode.</summary>
    [Fact]
    public void CamposNeverPlacesThePlane()
    {
        var s = S("--fly", "--campos=1,2,3");
        Assert.Equal(new Vector3(1, 2, 3), s.Placement.CamPos);
        Assert.Null(s.Placement.SpawnAt);
        Assert.Contains(s.Deprecated, d => d.Old == "--campos" && d.New == "--pos");
    }

    [Fact]
    public void ADeprecatedSpellingIsReportedOnceWithItsReplacement()
    {
        var s = S("--spawn-at=1,2,3", "--spawn-at=4,5,6", "--spawn-dir=0,0,-1");
        Assert.Equal(new[] { "--spawn-at", "--spawn-dir" }, s.Deprecated.Select(d => d.Old));
    }

    [Fact]
    public void AmmoSetsTheCap()
    {
        var s = S("--ammo=3");
        Assert.Equal(3, s.Aircraft.AmmoCap);
        Assert.False(s.Aircraft.InfiniteAmmo);
    }

    /// <summary>Mutually exclusive with `--infinite-ammo`: whichever comes last on the command line
    /// wins, and the loser is logged.</summary>
    [Fact]
    public void AmmoAndInfiniteAmmoAreMutuallyExclusiveByOrder()
    {
        var ammoWins = S("--infinite-ammo", "--ammo=3");
        Assert.Equal(3, ammoWins.Aircraft.AmmoCap);
        Assert.False(ammoWins.Aircraft.InfiniteAmmo);
        Assert.Contains(ammoWins.Warnings, w => w.Message.Contains("--ammo="));

        var infiniteWins = S("--ammo=3", "--infinite-ammo");
        Assert.Null(infiniteWins.Aircraft.AmmoCap);
        Assert.True(infiniteWins.Aircraft.InfiniteAmmo);
        Assert.Contains(infiniteWins.Warnings, w => w.Message.Contains("--infinite-ammo"));
    }

    /// <summary>A nose direction with nothing to place it on is a silently ignored argument, so it
    /// says so.</summary>
    [Fact]
    public void ADirectionWithoutAPositionIsCalledOutInFlight()
    {
        var s = S("--fly", "--spawn-dir=0,0,-1");
        Assert.Contains(s.Warnings, w => w.Message.Contains("--direction ignored"));
    }

    /// <summary>The empty stage has no mission spawn list, so the subject starts over the grid
    /// origin, through the same fields `--pos` resolves into, so an explicit placement still wins.</summary>
    [Fact]
    public void TheEmptyStageDefaultsThePlacementItHasNoSpawnListFor()
    {
        Assert.Equal(new Vector3(0f, Mech3.Scene.EmptyStage.SpawnAltitude, 0f), S("--stage=empty").Placement.SpawnAt);
        Assert.Equal(Mech3.Scene.EmptyStage.CameraPos, S("--stage=empty", "--freecam").Placement.CamPos);
        Assert.Equal(new Vector3(1, 2, 3), S("--stage=empty", "--pos=1,2,3").Placement.SpawnAt);
    }

    // ---- Audio ---------------------------------------------------------------------------------

    /// <summary>Null when unset is the whole point: it is what leaves room for the `audio.volume`
    /// config key underneath, so an absent flag is not the same as `--volume=1`.</summary>
    [Fact]
    public void TheVolumeIsAnOverrideValueNullWhenUnset()
    {
        Assert.Null(S("--fly").Host.Volume);
        Assert.Equal(0f, S("--volume=0").Host.Volume);
        Assert.Equal(0.5f, S("--volume=0.5").Host.Volume);
        Assert.Equal(1f, S("--volume=1").Host.Volume);
    }

    /// <summary>Written with a decimal comma on a German machine, `0,5` parses as neither 0.5 nor a
    /// number, the invariant culture is what keeps one command line meaning one thing everywhere.</summary>
    [Fact]
    public void TheVolumeIsReadInTheInvariantCulture()
    {
        Assert.Equal(0.5f, S("--volume=0.5").Host.Volume);
        Assert.Null(S("--volume=0,5").Host.Volume);
    }

    [Fact]
    public void AVolumeOutsideZeroToOneIsClampedLoudly()
    {
        var loud = S("--volume=4");
        Assert.Equal(1f, loud.Host.Volume);
        Assert.Contains(loud.Warnings, w => w.Category == "core" && w.Message.Contains("outside 0-1"));

        var negative = S("--volume=-2");
        Assert.Equal(0f, negative.Host.Volume);
        Assert.Contains(negative.Warnings, w => w.Message.Contains("outside 0-1"));
    }

    /// <summary>A typo'd volume must not take the launch down: the run is still perfectly usable at
    /// the default gain, so it says so and carries on.</summary>
    [Fact]
    public void AnUnreadableVolumeIsIgnoredLoudlyRatherThanThrowing()
    {
        var s = S("--fly", "--volume=loud");
        Assert.Null(s.Host.Volume);
        Assert.Equal(SessionMode.Fly, s.Kind.Mode);
        Assert.Contains(s.Warnings, w => w.Category == "core" && w.Message.Contains("not a number"));
    }

    /// <summary>The two audio flags are not variants of each other: `--mute` never builds the audio
    /// subsystem, so a gain has nothing to attenuate. Neither is cleared, both spell silence, but
    /// the combination loses the sounds the volume flag exists to keep audible in the log.</summary>
    [Fact]
    public void MuteAndVolumeTogetherAreCalledOut()
    {
        var s = S("--mute", "--volume=0");
        Assert.True(s.Host.Mute);
        Assert.Equal(0f, s.Host.Volume);
        Assert.Contains(s.Warnings, w => w.Category == "core" && w.Message.Contains("--mute skips loading audio"));

        Assert.Empty(S("--volume=0").Warnings);
        Assert.Empty(S("--mute").Warnings);
    }

    [Fact]
    public void TheSoundRangeScaleDefaultsToTheAuthoredRadii()
    {
        // The default reads the radii as authored, as the original does; no flag leaves the
        // config key to decide.
        Assert.Equal(1f, SoundFalloff.DefaultRangeScale);
        Assert.Null(S("--fly").Host.SoundRangeScale);
        Assert.Equal(1f, S("--sound-range-scale=1").Host.SoundRangeScale);
        Assert.Equal(2f, S("--sound-range-scale=2").Host.SoundRangeScale);
        Assert.Equal(0.5f, S("--sound-range-scale=0.5").Host.SoundRangeScale);
        Assert.Empty(S("--sound-range-scale=4").Warnings);
    }

    [Fact]
    public void AnUnusableSoundRangeScaleIsIgnoredLoudly()
    {
        foreach (string bad in new[] { "0", "-1", "far", "2,5" })
        {
            var s = S($"--sound-range-scale={bad}");
            Assert.Null(s.Host.SoundRangeScale);
            Assert.Contains(s.Warnings, w => w.Category == "core" && w.Message.Contains("not a positive number"));
        }
    }

    [Fact]
    public void TheCloudJitterDefaultsToTheShippedOffset()
    {
        Assert.Equal(FogVolumeClutter.ShippedJitter, S("--fly").Look.CloudJitter);
        Assert.Equal(40f, S("--cloud-jitter=40").Look.CloudJitter);
        Assert.Equal(0f, S("--cloud-jitter=0").Look.CloudJitter);
        Assert.Empty(S("--cloud-jitter=12.5").Warnings);
    }

    [Fact]
    public void AnUnusableCloudJitterIsIgnoredLoudly()
    {
        foreach (string bad in new[] { "-1", "wide", "2,5", "NaN" })
        {
            var s = S($"--cloud-jitter={bad}");
            Assert.Equal(FogVolumeClutter.ShippedJitter, s.Look.CloudJitter);
            Assert.Contains(s.Warnings, w => w.Category == "core" && w.Message.Contains("--cloud-jitter"));
        }
    }

    // ---- Parse conventions ---------------------------------------------------------------------

    [Fact]
    public void TheLastOccurrenceOfAFlagWins()
    {
        Assert.Equal("C5", S("--chapter=C1", "--chapter=C5").World.Chapter);
        Assert.Equal(7ul, S("--seed=1", "--seed=7").Placement.Seed);
        Assert.Equal(0f, S("--volume=1", "--volume=0").Host.Volume);
    }

    [Fact]
    public void AnUnrecognisedArgIsIgnoredSilently()
    {
        var s = S("--fly", "--no-such-flag", "nonsense");
        Assert.Equal(SessionMode.Fly, s.Kind.Mode);
        Assert.Empty(s.Warnings);
    }

    /// <summary>The data root flag is an override VALUE, null when unset. The default arithmetic
    /// belongs to the caller, which is why nothing here builds a path.</summary>
    [Fact]
    public void TheDataRootFlagIsAnOverrideValueOnly()
    {
        Assert.Null(S("--fly").Host.DataRoot);
        Assert.Equal("/somewhere", S("--data-root=/somewhere").Host.DataRoot);
    }

    /// <summary>The synthetic tree is opt-in only.</summary>
    [Fact]
    public void SyntheticDataIsOptIn()
    {
        Assert.False(S("--run-tests").Host.SyntheticData);
        Assert.True(S("--run-tests", "--synthetic-data").Host.SyntheticData);
    }

    /// <summary>`--ia=` is a path VALUE only, loading the file into an `InstantActionDef` is the
    /// runtime's job, which is what keeps this type free of file
    /// I/O.</summary>
    [Fact]
    public void IaIsAPathValueOnly()
    {
        Assert.Null(S("--fly").World.IaPath);
        Assert.Equal("my-mission.json", S("--ia=my-mission.json").World.IaPath);
    }

    /// <summary>`--campaign=` is a plain value pair, parsed but not resolved into a store or a
    /// mission, and, with no other mode vote, still resolves the session to Fly.</summary>
    [Fact]
    public void CampaignIsAProfileAndSeqValueOnly()
    {
        Assert.Null(S("--fly").World.CampaignProfile);
        Assert.Null(S("--fly").World.CampaignMissionSeq);

        var s = S("--campaign=Zachary:3");
        Assert.Equal("Zachary", s.World.CampaignProfile);
        Assert.Equal(3, s.World.CampaignMissionSeq);
        Assert.Equal(SessionMode.Fly, s.Kind.Mode);
        Assert.Empty(s.Warnings);
    }

    /// <summary>A missing or unparseable ":seq" suffix keeps the profile name and warns, rather
    /// than dropping the whole flag.</summary>
    [Fact]
    public void CampaignWithNoSeq_KeepsTheProfileNameAndWarns()
    {
        var s = S("--campaign=Zachary");
        Assert.Equal("Zachary", s.World.CampaignProfile);
        Assert.Null(s.World.CampaignMissionSeq);
        Assert.Single(s.Warnings);
    }

    /// <summary>`--no-crash-loss` is off by default, so the game rule is what an unflagged
    /// campaign launch gets.</summary>
    [Fact]
    public void NoCrashLossIsOffUnlessAskedFor()
    {
        Assert.False(S("--campaign=Zachary:3").World.NoCrashLoss);
        var s = S("--campaign=Zachary:3", "--no-crash-loss");
        Assert.True(s.World.NoCrashLoss);
        Assert.Empty(s.Warnings);
    }

    /// <summary>`--profiles=` is the raw directory of the campaign profile store, absent unless
    /// given. It selects no content, and a cabin launch derived from the command line keeps it.</summary>
    [Fact]
    public void ProfilesIsARawDirectoryThatACabinLaunchKeeps()
    {
        Assert.Null(S("--campaign=Zachary:3").World.ProfilesDir);
        var s = S("--campaign=Zachary:3", @"--profiles=.scratch\probe\Profiles");
        Assert.Equal(@".scratch\probe\Profiles", s.World.ProfilesDir);
        Assert.Empty(s.Warnings);
        Assert.False(S("--profiles=x").HasContentArg);
        var cabin = SessionSpec.FromCampaign(S("--menu", "--profiles=x"), "Zachary", 3, new[] { "player_bhawk" }, 1);
        Assert.Equal("x", cabin.World.ProfilesDir);
    }

    /// <summary>A pinned, scripted or synthetic run keeps its stunt bests out of the player's
    /// record, and a played run keeps them. The `--scores=` flag names the file either way.</summary>
    [Fact]
    public void ScriptedRunsKeepStuntBestsOffThePlayersRecord()
    {
        Assert.False(S("--stunt").ScoresThrowaway);
        Assert.False(S("--stunt", "--chapter=C4").ScoresThrowaway);
        Assert.True(S("--stunt", "--det").ScoresThrowaway);
        Assert.True(S("--stunt", "--screenshot=x.png").ScoresThrowaway);
        Assert.True(S("--stunt", "--screenshot=x.png", "--no-det").ScoresThrowaway);
        Assert.True(S("--stunt", "--debug-scoreboard").ScoresThrowaway);
        Assert.True(S("--stunt", "--debug-scoreboard", "--no-det").ScoresThrowaway);
        Assert.Null(S("--stunt").World.ScoresPath);

        var named = S("--stunt", "--debug-scoreboard", "--det", @"--scores=.scratch\probe\scores.json");
        Assert.Equal(@".scratch\probe\scores.json", named.World.ScoresPath);
        Assert.False(named.ScoresThrowaway);
        Assert.Empty(named.Warnings);
        Assert.False(S("--scores=x").HasContentArg);
    }

    /// <summary>Globals are recorded, never applied, that is what keeps the type reachable from
    /// here, with no engine under it.</summary>
    [Fact]
    public void TheSpecRecordsGlobalsRatherThanApplyingThem()
    {
        var s = S("--tex-override=sky=ff00ff", "--log=anim:debug", "--no-pads");
        Assert.Equal(new[] { "sky=ff00ff" }, s.Look.TexOverrides);
        Assert.Equal(new[] { "anim:debug" }, s.Host.LogSpecs);
        Assert.True(s.Placement.NoPads);
    }

    /// <summary>`--debug-anim`'s implied "anim:debug,sound:debug" is the caller's, not a parsed
    /// spec, the flag records itself and nothing more.</summary>
    [Fact]
    public void DebugAnimDoesNotSynthesiseALogSpec()
    {
        var s = S("--debug-anim");
        Assert.True(s.Labs.DebugAnim);
        Assert.Empty(s.Host.LogSpecs);
    }

    /// <summary>`--debug-net` records itself and leaves the log spec and every other debug flag
    /// alone; off unless given.</summary>
    [Fact]
    public void DebugNetIsItsOwnFlag()
    {
        Assert.False(S().Labs.DebugNet);
        var s = S("--debug-net");
        Assert.True(s.Labs.DebugNet);
        Assert.False(s.Labs.DebugAnim);
        Assert.False(s.Labs.DebugNetTrace);
        Assert.Empty(s.Host.LogSpecs);
    }

    /// <summary>`--debug-net-trace` brings the readout with it, and the readout alone does not
    /// bring the trace.</summary>
    [Fact]
    public void DebugNetTraceImpliesTheReadout()
    {
        Assert.False(S().Labs.DebugNetTrace);
        var s = S("--debug-net-trace");
        Assert.True(s.Labs.DebugNetTrace);
        Assert.True(s.Labs.DebugNet);
        Assert.Empty(s.Host.LogSpecs);
    }

    /// <summary>`--debug-race-ghost` is a capture aid of its own: it makes no race and flies the
    /// default mode.</summary>
    [Fact]
    public void DebugRaceGhostIsItsOwnFlag()
    {
        Assert.False(S().Labs.DebugRaceGhost);
        var s = S("--stage=empty", "--debug-race-ghost");
        Assert.True(s.Labs.DebugRaceGhost);
        Assert.False(s.Kind.Stunt);
        Assert.Equal(SessionMode.Fly, s.Kind.Mode);
    }

    private static SessionSpec S(params string[] args) => SessionSpec.Parse(args);
}
