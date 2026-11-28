using System;
using System.Collections.Generic;

namespace CSVM.Spec;

/// <summary>
/// The part of a <see cref="SessionSpec"/> that says what kind of session this is and how it
/// starts. It holds the arbitrated mode and its modifiers (stunt, versus, the course and the
/// course lab, the damage lab, the world build). It also holds the menu, movie, presentation and
/// boot-sequence flags. Filled by <see cref="SessionSpec.Parse"/> through <see cref="Take"/> and
/// the resolve steps, then read-only. ⚠ Do not add a setter outside this type; a derived spec
/// shares this record by reference. A changed copy goes through a <c>With</c> method.
/// </summary>
public sealed record ModeSpec
{
    // What the command line asked for. Private, because a vote is not an outcome: several flags
    // vote for the same mode. The viewer has --markers/--damage/--weapon-*, the freecam
    // --damage-test/--effects-test, the anim lab --play-anim=/--debug-anim-ui. The
    // arbitration below is the only thing entitled to turn them into one.
    private bool _flyArg, _viewerArg, _freecamArg, _animLabArg, _stuntArg, _vsArg, _damageLabArg;

    // The raw --course= value, split and checked by ResolveCourse once the mode is settled.
    private string? _courseArg;

    // The raw --course-edit= value, split by ResolveCourseEdit once the mode is settled.
    private string? _courseEditArg;

    // The two lobby types the command line can ask for, as votes MissionType is resolved from.
    private bool _ctfArg, _zvzArg;

    internal ModeSpec()
    {
    }

    /// <summary>Resolved. The one session shape, arbitrated from every flag that votes for
    /// one: anim lab &gt; freecam &gt; viewer &gt; fly. The <c>--node=</c> flag forces the viewer
    /// unless the anim lab was asked for. Any content arg defaults to flight.</summary>
    public SessionMode Mode { get; private set; } = SessionMode.Menu;
    public bool Fly => Mode == SessionMode.Fly;
    public bool Viewer => Mode == SessionMode.Viewer;
    public bool Freecam => Mode == SessionMode.Freecam;
    public bool AnimLab => Mode == SessionMode.AnimLab;
    /// <summary>Resolved. Flight plus the mission's danger zones, a modifier on
    /// <see cref="SessionMode.Fly"/>, cleared by any mode that beats flight.</summary>
    public bool Stunt { get; private set; }
    /// <summary>Resolved. <c>--course=&lt;chapter&gt;/&lt;name&gt;</c>, which implies <see cref="Stunt"/>:
    /// the authored course a stunt run flies in place of the Danger Zones, in that chapter's IA1
    /// world. Null when absent or dropped by a mode that beats flight. Loading it is
    /// <c>GameSession</c>'s, through <see cref="Flight.Modes.CourseLibrary"/>.</summary>
    public (string Chapter, string Name)? Course { get; private set; }
    /// <summary>Resolved. Why this launch may not fly <see cref="Course"/>, null when it may.
    /// It flies split screen, with race bots and from a network lobby. It never flies as a Dogfight
    /// or over the command line's <c>--net-host</c>/<c>--net-join</c>. <c>GameSession</c> refuses the launch on it.</summary>
    public string? CourseRefusal { get; private set; }
    /// <summary>Resolved. <c>--course-edit=&lt;chapter&gt;[/&lt;name&gt;]</c>, which implies
    /// <see cref="SessionMode.Freecam"/> over that chapter's IA1 world. The course lab opens on the
    /// named course, or a new one for a null <c>Name</c>. Null when absent or beaten by the anim lab.</summary>
    public (string Chapter, string? Name)? CourseEdit { get; private set; }
    /// <summary>Resolved. Splitscreen free-for-all deathmatch ("Dogfight"), a modifier on
    /// <see cref="SessionMode.Fly"/>, cleared by any mode that beats flight, same as
    /// <see cref="Stunt"/>. The two are not composable: <c>--vs</c> beats <c>--stunt</c> by
    /// fixed precedence when both are given, with a warning. The menu enforces
    /// <see cref="AircraftSpec.Players"/> &gt;= 2 before it will start a match; the CLI only warns.</summary>
    public bool Versus { get; private set; }
    /// <summary>Resolved. Open the aircraft's per-part HP sliders at launch, a modifier on
    /// <see cref="SessionMode.Viewer"/> (the parked plane) or <see cref="SessionMode.Fly"/> (the
    /// flown one). The modes that build no aircraft drop it. The lab itself is always
    /// built; this only decides whether it starts open or waits behind F19.</summary>
    public bool DamageLab { get; private set; }

    /// <summary>Resolved. The chapter world is built instead of a single parked plane.</summary>
    public bool WorldMode { get; private set; }

    public bool ForceMenu { get; private set; }
    public string MenuStartScreen { get; private set; } = "";

    /// <summary><c>--movie=</c>: play that one cinema and quit, with no world and no menu behind
    /// it. Null when the flag is absent. The name is resolved without regard to case
    /// (<see cref="Extraction.RofFiles.Cinema"/>) and needs no <c>.mpg</c>. ⚠ It does not imply the
    /// determinism bundle, unlike the other flags that end a run by themselves. A cinema runs on
    /// the audio device's clock, so a fixed-step sim clock would say nothing about it.</summary>
    public string? MovieName { get; private set; }

    /// <summary><c>--presentation=</c>: the menu presentation for this run, never persisted.
    /// <see cref="Utils.PresentationResolution"/> ranks it above the Original default. Null when
    /// the flag is absent.</summary>
    public string? PresentationOverride { get; private set; }

    /// <summary><c>--career-logbook</c>: the Original menu's career opens its hub and tabs as the 16:9
    /// logbook. It grows behind this flag until it replaces the scrapbook pages.</summary>
    public bool CareerLogbook { get; private set; }

    /// <summary><c>--skip-intro</c>: no boot sequence on this launch. It exists for the desktop
    /// shortcut, which is the one launch that would otherwise be bare.</summary>
    public bool SkipIntro { get; private set; }

    /// <summary><c>--intro</c>: play the boot sequence even though other arguments were passed.
    /// A dev flag, and the only way to reach the sequence through this repo's launch scripts.
    /// Those prepend a volume of their own and would otherwise suppress it. ⚠ Read inside the
    /// launchscreen branch only, so it plays nothing on a launch that builds content.</summary>
    public bool ForceIntro { get; private set; }

    /// <summary>Whether a flag here asks for content, the mode's share of
    /// <see cref="SessionSpec.HasContentArg"/>. Every term only ever turns on during a parse;
    /// <c>--course=</c> votes stunt and <c>--course-edit=</c> votes freecam, so both are counted.</summary>
    internal bool HasContentArg =>
        _viewerArg || _damageLabArg || _flyArg || _stuntArg || _vsArg || _freecamArg || _animLabArg || MovieName != null;

    /// <summary>A copy flying, for <see cref="SessionSpec.FromCampaign"/> and
    /// <see cref="SessionSpec.FromMenu"/>, which settle the modifiers without re-arbitrating.</summary>
    internal ModeSpec WithFlight(bool stunt, bool versus, bool worldMode) =>
        this with { Stunt = stunt, Versus = versus, Mode = SessionMode.Fly, WorldMode = worldMode };

    /// <summary>A copy flying a launchscreen pick. The command line's own <c>--course</c> never
    /// rides a menu launch, so <paramref name="courseArg"/> replaces it and the course is unsettled.</summary>
    internal ModeSpec WithMenu(string? courseArg, bool stunt, bool versus, bool worldMode) =>
        WithFlight(stunt, versus, worldMode) with { _courseArg = courseArg, Course = null, CourseRefusal = null };

    /// <summary>Claims <paramref name="arg"/> when it is one of this record's flags, and says so.
    /// Last occurrence wins, as in <see cref="SessionSpec.Parse"/>. <c>--damage=</c> and
    /// <c>--ctf=home</c> carry another record's value, which the caller takes.</summary>
    internal bool Take(string arg, List<SessionSpec.Note> notes)
    {
        if (arg == "--viewer") { _viewerArg = true; }
        else if (arg == "--damage") { _damageLabArg = true; }
        else if (arg.StartsWith("--damage=")) { _damageLabArg = true; }
        else if (arg == "--fly") { _flyArg = true; }
        else if (arg == "--stunt") { _stuntArg = true; }
        else if (arg.StartsWith("--course=")) { _courseArg = arg["--course=".Length..]; _stuntArg = true; }
        else if (arg.StartsWith("--course-edit=")) { _courseEditArg = arg["--course-edit=".Length..]; _freecamArg = true; }
        else if (arg == "--vs") { _vsArg = true; }
        else if (arg == "--ctf") { _ctfArg = true; }
        else if (arg == "--ctf=home") { _ctfArg = true; }
        else if (arg == "--zvz") { _zvzArg = true; }
        else if (arg == "--freecam") { _freecamArg = true; }
        else if (arg == "--anim-lab") { _animLabArg = true; }
        else if (arg.StartsWith("--movie=")) { MovieName = arg["--movie=".Length..]; }
        else if (arg == "--skip-intro") { SkipIntro = true; }
        else if (arg == "--intro") { ForceIntro = true; }
        else if (arg == "--menu") { ForceMenu = true; }
        else if (arg.StartsWith("--menu=")) { ForceMenu = true; MenuStartScreen = arg["--menu=".Length..]; }
        else if (arg.StartsWith("--presentation=")) { PresentationOverride = arg["--presentation=".Length..]; }
        else if (arg == "--career-logbook") { CareerLogbook = true; }
        else
        {
            return false;
        }

        return true;
    }

    /// <summary>Turns the votes into <see cref="Mode"/>, <see cref="Stunt"/>, <see cref="Versus"/>
    /// and <see cref="DamageLab"/>. The three vote arguments are the other records' flags that ask
    /// for a mode. <paramref name="world"/> takes the scenario the votes ask for and
    /// <c>--node=</c>'s chapter.</summary>
    internal void Arbitrate(List<SessionSpec.Note> notes, bool hasContentArg, bool viewerVote,
        bool freecamVote, bool animLabVote, WorldSpec world)
    {
        bool fly = _flyArg || _stuntArg || _vsArg;
        bool stunt = _stuntArg;
        bool vs = _vsArg;
        bool damageLab = _damageLabArg;
        bool viewer = _viewerArg || viewerVote;
        bool freecam = _freecamArg || freecamVote;
        bool animLab = _animLabArg || animLabVote;

        // --vs and --stunt are both flight modifiers, but not composable, one match mode has to
        // be chosen ahead of time rather than by argument order. So --vs beats --stunt by FIXED
        // precedence (unlike the rest of this file's last-flag-wins parsing).
        if (vs && stunt)
        {
            notes.Add(new SessionSpec.Note("core", "--vs beats --stunt (fixed precedence, not last-wins); dropping stunt mode"));
            stunt = false;
        }
        world.ResolveScenario(stunt, vs);
        // --anim-lab is the animation debugger's stage: the chapter world under the lab's own
        // clock, with no flight controller. The most specific mode of all, so it wins outright,
        // combining it with a flight/viewer/spectator mode is a contradiction.
        if (animLab && (fly || viewer || freecam))
        {
            notes.Add(new SessionSpec.Note("", "--anim-lab is the animation lab; ignoring --fly/--stunt/--vs/--viewer/--damage/--freecam"));
            fly = stunt = vs = viewer = damageLab = freecam = false;
        }
        // --freecam is the spectator world view: not flight (no aircraft) and not the parked-plane
        // viewer. Asking for a plane-less world AND a plane is a contradiction either way.
        if (freecam && (fly || viewer))
        {
            notes.Add(new SessionSpec.Note("", "--freecam is a world view with no aircraft; ignoring --fly/--stunt/--vs/--viewer/--damage"));
            fly = stunt = vs = viewer = damageLab = false;
        }
        // The damage lab has two hosts, the parked plane and the flown one, so --damage
        // asks for a lab, not for a mode. It only picks the parked viewer when nothing else
        // claimed the session, so a bare --damage= opens the parked plane's lab.
        if (damageLab && !fly && !freecam && !animLab)
        {
            viewer = true;
        }
        // Flight is the default for any content arg; --viewer opts out into the static inspection
        // view. The explicit --viewer wins, since a bare --fly is the default spelled out.
        if (viewer && fly)
        {
            notes.Add(new SessionSpec.Note("", "--viewer and --fly/--stunt/--vs are opposites (flight is the default); using --viewer"));
            fly = stunt = vs = false;
        }
        // --node= is a single-subtree INSPECTION stage: the static viewer unless the anim lab was
        // asked for. Neither flight nor the spectator view has anything to do with one object.
        if (world.NodeName != null && !animLab)
        {
            if (fly || stunt || freecam)
            {
                notes.Add(new SessionSpec.Note("", "--node= is a single-subtree inspection stage; ignoring --fly/--stunt/--vs/--freecam"));
                fly = stunt = vs = freecam = false;
            }
            viewer = true;
            world.TakeNodeChapter(); // the subtree comes out of the chapter's gamez
        }
        if (hasContentArg && !viewer && !freecam && !animLab)
        {
            fly = true;
        }
        Mode = animLab ? SessionMode.AnimLab
            : freecam ? SessionMode.Freecam
            : viewer ? SessionMode.Viewer
            : fly ? SessionMode.Fly
            : SessionMode.Menu;
        Stunt = stunt;
        Versus = vs;
        DamageLab = damageLab;
    }

    /// <summary>The lobby type settled from the <c>--ctf</c>/<c>--zvz</c> votes and
    /// <see cref="Versus"/>, through <paramref name="match"/>'s own rule.</summary>
    internal void ResolveMatchRules(List<SessionSpec.Note> notes, MatchSpec match, bool campaign) =>
        match.ResolveRules(notes, Versus, _ctfArg, _zvzArg, campaign);

    /// <summary>Settles <see cref="WorldMode"/> once the stage is known.</summary>
    internal void ResolveWorldMode(bool emptyStage, bool chapterGiven)
    {
        // The static viewer shows a chapter world when asked for one, else the parked plane.
        // Flight, the spectator view and the anim lab always need the world built.
        WorldMode = !emptyStage && (Fly || Freecam || AnimLab || (Viewer && chapterGiven));
    }

    /// <summary>Settles <see cref="Course"/> and <see cref="CourseRefusal"/>. A course that flies
    /// (<see cref="Course"/> set, no refusal) names its world, its chapter's IA1. The caller points
    /// the world at it. <paramref name="netCommandLine"/> is a <c>--net-host</c>/<c>--net-join</c>
    /// launch, which <paramref name="fromLobby"/> excuses.</summary>
    internal void ResolveCourse(List<SessionSpec.Note> notes, bool netCommandLine, bool emptyStage, bool fromLobby)
    {
        // An authored course flies on every seat, each local pilot and bot on a run of its own. A
        // network session flies one only from the lobby, whose course word every machine builds
        // from. The command line's --net-host/--net-join has no lobby to carry it.
        if (_courseArg is not { } arg)
        {
            return;
        }

        if (!Stunt && !Versus)
        {
            notes.Add(new SessionSpec.Note("core", "--course flies a stunt run, and another mode won this session; ignoring it"));
            return;
        }

        int slash = arg.IndexOf('/');
        Course = (arg[..Math.Max(slash, 0)].ToUpperInvariant(), arg[(slash + 1)..]);
        CourseRefusal = slash <= 0 || slash == arg.Length - 1 ? $"'{arg}' is not <chapter>/<name>"
            : Versus ? "--vs is a Dogfight, and an authored course is a stunt run"
            : !fromLobby && netCommandLine ? "--net-host/--net-join has no lobby to send the course to every machine; pick it in the lobby's Mission Options"
            : emptyStage ? "--stage=empty has no chapter world to fly it over"
            : null;
    }

    /// <summary>Settles <see cref="CourseEdit"/>. The course lab edits in the world a course is
    /// flown in, its chapter's IA1, as <c>--course</c> flies it. The caller points the world at it.</summary>
    internal void ResolveCourseEdit(List<SessionSpec.Note> notes)
    {
        if (_courseEditArg is not { } arg)
        {
            return;
        }

        if (!Freecam)
        {
            notes.Add(new SessionSpec.Note("core", "--course-edit opens the --freecam course lab, and another mode won this session; ignoring it"));
            return;
        }

        int slash = arg.IndexOf('/');
        string chapter = (slash < 0 ? arg : arg[..slash]).ToUpperInvariant();
        if (chapter.Length == 0)
        {
            notes.Add(new SessionSpec.Note("core", $"--course-edit='{arg}' is not <chapter>[/<name>]; ignoring it"));
            return;
        }

        CourseEdit = (chapter, slash < 0 || slash == arg.Length - 1 ? null : arg[(slash + 1)..]);
    }

    /// <summary>The damage lab dropped from a world build, once <see cref="WorldMode"/> is settled.</summary>
    internal void Resolve(List<SessionSpec.Note> notes)
    {
        if (DamageLab && WorldMode)
        {
            notes.Add(new SessionSpec.Note("", "--damage is the plane lab (use --viewer --plane without --chapter); ignoring"));
            DamageLab = false;
        }
    }
}
