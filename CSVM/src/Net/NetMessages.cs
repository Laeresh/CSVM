using System;
using System.Collections.Generic;
using Godot;

namespace CSVM.Net;

/// <summary>Every type word that can cross the wire. The ids at or below
/// <see cref="NetMessage.OriginalIdCeiling"/> are the original's own, the ones above this
/// remake's. What the original puts in each is <c>docs/org/multiplayer-messages.md</c>.</summary>
public enum NetMessageType : ushort
{
    /// <summary>One aircraft's pose, motion and control state.</summary>
    AircraftState = 0x000F,

    /// <summary>One weapon discharge, with where it left the aircraft and where it was aimed.</summary>
    Fire = 0x0010,

    /// <summary>A pilot's report of its own death, with the killer and the cause.</summary>
    Death = 0x0012,

    /// <summary>One seat's score line, as the host has it.</summary>
    Score = 0x0013,

    /// <summary>The match clock, its limits and its ending.</summary>
    MatchState = 0x0017,

    /// <summary>A shooter's claim that a round of its landed on a victim.</summary>
    Hit = 0x0022,

    /// <summary>The whole seat roster and the match seed.</summary>
    SeatRoster = 0x0027,

    /// <summary>A victim's hull state after it applied damage, or after a rearm restored it.</summary>
    Damage = 0x0040,

    /// <summary>Where the host has placed a seat, by spawn entry.</summary>
    Spawn = 0x0041,

    /// <summary>One mission-director transition, as a code and an id.</summary>
    DirectorTransition = 0x0042,

    /// <summary>What the host answers a joining peer with: the match seed, its clock and the seat
    /// it handed out.</summary>
    Handshake = 0x0043,

    /// <summary>A pilot asking the host to place it again.</summary>
    SpawnRequest = 0x0044,

    /// <summary>One host-flown AI aircraft's pose, motion and control state.</summary>
    AiState = 0x0045,

    /// <summary>One weapon discharge by a host-flown AI aircraft.</summary>
    AiFire = 0x0046,

    /// <summary>A guest's claim that a round of its landed on a host-flown AI aircraft.</summary>
    AiHit = 0x0047,

    /// <summary>One host decision about the world: an AI death, an AI hull, a destructible's
    /// health.</summary>
    WorldEvent = 0x0048,

    /// <summary>A guest's clock question and the host's answer, the round trip the shared clock
    /// reads the link latency from.</summary>
    ClockPing = 0x0049,

    /// <summary>What a host tells a peer about the session it is holding open before any flight:
    /// its kind, its mission and its player count.</summary>
    SessionAdvert = 0x004A,

    /// <summary>One zeppelin's path position as the host has it: where it is, its facing and its
    /// speed.</summary>
    ZeppelinState = 0x004B,

    /// <summary>An AI aircraft a host generator launched: its admission ordinal, the generator and
    /// the pose it left from.</summary>
    AiSpawn = 0x004C,

    /// <summary>One surface vehicle's patrol position as the host has it: where it is, its heading
    /// and its speed.</summary>
    SurfaceVehicleState = 0x004D,

    /// <summary>A start the host decides off where the seats are flying. It carries a landing row
    /// and its seat, the ladder switch's holder, or a guest's auto-land button.</summary>
    PositionalStart = 0x004E,

    /// <summary>A host's word that it is sending a guest away: the session closed, or it is full.
    /// </summary>
    SessionClosed = 0x004F,

    /// <summary>A co-op host's screen as a guest follows it: which board, which mission, who is
    /// Ready, and the shared result once a mission ends.</summary>
    CoopFlow = 0x0050,

    /// <summary>A co-op guest's answer on the flight check. It carries the airframe, fit and name,
    /// whether the guest is Ready, and whether it left the flight.</summary>
    CoopPick = 0x0051,

    /// <summary>One seat's ammunition and ordnance, sent by a co-op host to every guest at a launch.
    /// </summary>
    CoopSeatFit = 0x0052,

    /// <summary>A Dogfight host's Mission Options: the environment, the type, the victory
    /// condition and the lives rule.</summary>
    DogfightOptions = 0x0053,

    /// <summary>A Dogfight host's player list: each pilot's name, airframe and Ready mark.</summary>
    DogfightRoster = 0x0054,

    /// <summary>One line of lobby chat and the name of the pilot who typed it.</summary>
    LobbyChat = 0x0055,

    /// <summary>A lobby's first word to a peer on connect: this build's MAJOR.MINOR version.
    /// </summary>
    BuildVersion = 0x0056,

    /// <summary>A guest's claim of health damage on a host-owned destructible pool.</summary>
    DestructibleHit = 0x0057,

    /// <summary>A skip of one shared cutscene episode: a guest's ask, or the host's word that it
    /// skipped.</summary>
    CutsceneSkip = 0x0058,

    /// <summary>The campaign wingman's airframe and fit, sent by a co-op host to every guest at a
    /// launch.</summary>
    CoopWingman = 0x0059,

    /// <summary>A campaign film a co-op host started or ended, sent to every guest so each plays
    /// the same film and ends it with the host's.</summary>
    CoopFilm = 0x005A,

    /// <summary>The start of a network flight: a guest's word that its world is built, or the
    /// host's word that every machine starts.</summary>
    StartGate = 0x005B,

    /// <summary>The host's word on a match death, sent to every guest so each posts the same kill
    /// lines.</summary>
    DeathNotice = 0x005C,

    /// <summary>One seat's custom plane build: a guest's own with its pick, or each seat's from
    /// the host at a launch.</summary>
    PlaneBuild = 0x005D,

    /// <summary>A Dogfight host's plane rules: Allow Custom Planes, Outlaw Components and the
    /// outlaw list.</summary>
    LobbyPlaneRules = 0x005E,

    /// <summary>One plane of a co-op host's hangar and the seat that holds it, sent to every guest
    /// whenever it changes.</summary>
    CoopHangar = 0x005F,

    /// <summary>A guest's answer to a host that asks a password, or the host's word that the answer
    /// admitted it. Only a session with a password sends it, and only before admission.</summary>
    JoinPassword = 0x0060,

    /// <summary>A lobby guest's team action to its host: create, join or leave a team.</summary>
    LobbyTeamAction = 0x0061,

    /// <summary>A Dogfight host's teams, each team's index and name, sent to every guest whenever
    /// they change.</summary>
    LobbyTeams = 0x0062,

    /// <summary>A Capture the Flag pilot's ask of its host: take a flag, or bring the carried one
    /// home. The original's <c>0x1c</c>.</summary>
    FlagRequest = 0x0063,

    /// <summary>A Capture the Flag host's flag table: each flag's state and holder, sent to every
    /// guest whenever one moves. The original's <c>0x1d</c>.</summary>
    FlagTable = 0x0064,

    /// <summary>Where the host has placed a seat by a computed point rather than a table entry, a
    /// Zeppelin vs Zeppelin return.</summary>
    SpawnAt = 0x0065,

    /// <summary>One line a pilot typed in flight, to everybody or to its lobby team. The original's
    /// <c>0x15</c>.</summary>
    FlightChat = 0x0066,

    /// <summary>A stunt race seat's own run, reported by the machine flying it to the host: a start,
    /// a zone split, a finish or a rerun.</summary>
    RaceRun = 0x0067,

    /// <summary>A stunt race host's clock: the phase, how far into it, and the window's length.</summary>
    RaceState = 0x0068,

    /// <summary>One racer's line of a stunt race host's leaderboard, with its ranking run's splits.</summary>
    RaceStanding = 0x0069,

    /// <summary>A stunt race's window decided for the field: the host's new window or its return to the
    /// lobby, or a guest leaving.</summary>
    RaceCall = 0x006A,

    /// <summary>One object of a co-op host's persist log, sent to every guest at a launch so its
    /// world opens on the host's wreckage.</summary>
    CoopPersist = 0x006B,

    /// <summary>A stunt race seat's touch of a course pylon, which every machine draws cut. Visual
    /// only: nothing timed or scored reads it.</summary>
    RaceTouch = 0x006C,

    /// <summary>A Stunt Race host's course, its JSON whole, sent to every guest when the host picks
    /// it and to each guest that joins.</summary>
    LobbyCourse = 0x006D,

    /// <summary>A host's plane mods by id, content hash and parent, sent to every guest on connect
    /// and at a join. A guest without them refuses the session.</summary>
    ModSet = 0x006E,

    /// <summary>A co-op host's career sortie, its launch spec whole, sent to every guest before the
    /// session's opener so each generates the same sortie.</summary>
    CoopCareer = 0x006F,

    /// <summary>One part of a seat's custom decal pixels, sent just before that seat's plane build.
    /// </summary>
    PlaneDecal = 0x0070,

    /// <summary>Remake-only: the paint job of one seat's plane, by content hash, ahead of its build
    /// (<see cref="PlanePaintMessage"/>). Kept in the lobby.</summary>
    PlanePaint = 0x0071,

    /// <summary>Remake-only: whether a guest wants other players' paint jobs (<see cref="PaintWantedMessage"/>).
    /// A host sends no paint to a peer before it. Kept in the lobby.</summary>
    PaintWanted = 0x0072,

    /// <summary>Remake-only: a paint job the sender holds, with its size (<see cref="PaintOfferMessage"/>).
    /// Kept in the lobby.</summary>
    PaintOffer = 0x0073,

    /// <summary>Remake-only: a request for one part of an offered paint job (<see cref="PaintAskMessage"/>).
    /// Kept in the lobby.</summary>
    PaintAsk = 0x0074,

    /// <summary>Remake-only: one requested part of a paint job (<see cref="PaintPartMessage"/>). Kept in
    /// the lobby.</summary>
    PaintPart = 0x0075,

    /// <summary>Remake-only: one round of ordnance an aeroplane launched, a seat's or a host-flown
    /// AI's (<see cref="OrdnanceFireMessage"/>).</summary>
    OrdnanceFire = 0x0076,

    /// <summary>Remake-only: a torpedo the host counts as shot down (<see cref="RoundDownMessage"/>).</summary>
    RoundDown = 0x0077,

    /// <summary>Remake-only: a guest's claim of a hit on a torpedo (<see cref="RoundHitMessage"/>).</summary>
    RoundHit = 0x0078,
}

/// <summary>Which campaign film a <see cref="CoopFilmMessage"/> names.</summary>
public enum NetCoopFilm : byte
{
    /// <summary>A film this build does not know.</summary>
    Unknown = 0,

    /// <summary>A chapter's film, played in front of the cabin; the message names the chapter.
    /// </summary>
    Chapter = 1,

    /// <summary>The closing film, played in front of the book after the last mission is won.
    /// </summary>
    Closing = 2,
}

/// <summary>Which board a co-op host stands on, the screen a <see cref="CoopFlowMessage"/> names.
/// </summary>
public enum NetCoopScreen : byte
{
    /// <summary>A screen this build does not know.</summary>
    Unknown = 0,

    /// <summary>The cabin, or any board of the host's own past it.</summary>
    Cabin = 1,

    /// <summary>The mission briefing.</summary>
    Briefing = 2,

    /// <summary>The flight check and its plane and ammo screens.</summary>
    FlightCheck = 3,

    /// <summary>The host is flying the mission.</summary>
    InMission = 4,

    /// <summary>The mission ended and the host stands on its debrief.</summary>
    Debrief = 5,
}

/// <summary>What a <see cref="CoopCareerMessage"/>'s text is.</summary>
public enum CoopCareerKind : byte
{
    /// <summary>The host's launch spec, sent before the session's opener.</summary>
    Launch = 0,

    /// <summary>The host's sortie draft while its flight check is open, sent on each change (phase 6 C23).</summary>
    Draft = 1,

    /// <summary>A guest's pick for its seat, sent to the host on each change.</summary>
    Pick = 2,

    /// <summary>The host's career packed as it last saved it, which each guest's logbook browses (G68).</summary>
    Saved = 3,

    /// <summary>The host's debrief of the sortie just flown, which each guest opens over its round's debrief flow (G69).</summary>
    Debrief = 4,

    /// <summary>A guest's request to change its host's career, sent to the host, which applies it while it allows guest actions.</summary>
    Request = 5,
}

/// <summary>Where a session a host advertises stands, the games list's Status column.</summary>
public enum NetSessionStatus : byte
{
    /// <summary>The advert named no status, or one this build does not know.</summary>
    Unknown = 0,

    /// <summary>The host is on its boards and a guest who joins waits there with it.</summary>
    Waiting = 1,

    /// <summary>The host is flying. A guest may still join and waits for the next launch.</summary>
    InMission = 2,

    /// <summary>Every seat the session offers is taken.</summary>
    Full = 3,
}

/// <summary>Why a host sent a guest a <see cref="SessionClosedMessage"/>.</summary>
public enum NetCloseReason : byte
{
    /// <summary>A reason this build does not know.</summary>
    Unknown = 0,

    /// <summary>The host closed its session on purpose.</summary>
    Closed = 1,

    /// <summary>The session had no seat left for this guest.</summary>
    Full = 2,

    /// <summary>The guest's build does not play with the host's: their MAJOR.MINOR versions
    /// differ.</summary>
    VersionMismatch = 3,

    /// <summary>The host removed this guest, or refused its return to a session that removed it.
    /// </summary>
    Booted = 4,

    /// <summary>The session asks a password and the guest's answer was wrong or never came.
    /// </summary>
    WrongPassword = 5,
}

/// <summary>What a <see cref="PositionalStartMessage"/> says. Each member names what the seat,
/// the row and the held flag carry.</summary>
public enum NetPositionalStart : byte
{
    /// <summary>The host started a landing approach row. The row is its index in the chapter's
    /// resolved table, the seat the human whose flying started it.</summary>
    LandingRow = 1,

    /// <summary>The ladder switch changed hands. The seat is the new holder, or
    /// <see cref="NetMessage.NoSeat"/> when nobody qualifies.</summary>
    LadderHolder = 2,

    /// <summary>A guest's auto-land button, sent to the host whenever it changes while an auto row
    /// is offered to that seat. The seat is the guest's own.</summary>
    AutoLandHeld = 3,

    /// <summary>The host's verdict on a range gate whose definition raises a mission code, sent
    /// whenever it changes. The row is the gate name's hash, the held flag the verdict, and the
    /// seat is <see cref="NetMessage.NoSeat"/>.</summary>
    RangeGate = 4,
}

/// <summary>What kind of session a host holds open, the word a join board names it by.</summary>
public enum NetSessionKind : byte
{
    /// <summary>No advert has arrived, or it named a kind this build does not know.</summary>
    Unknown = 0,

    /// <summary>A Dogfight match, the original's own network mode.</summary>
    Dogfight = 1,

    /// <summary>A campaign mission flown together, hosted from the campaign's own boards.</summary>
    CampaignCoop = 2,
}

/// <summary>What a <see cref="WorldEventMessage"/>'s code means. Each member says what the subject
/// and the argument carry.</summary>
public enum NetWorldEvent : ushort
{
    /// <summary>An AI aircraft died. The subject is its admission ordinal, the argument the killer's
    /// seat or -1 when no seat is credited.</summary>
    AiDowned = 1,

    /// <summary>An AI aircraft's hull, sent in the step after either of its pools moved. The
    /// subject is its admission ordinal, the argument its whole armour as a
    /// <see cref="DamagePools.Word"/>, and the value its summary health fraction. An AI airframe
    /// has no zones, so the pair is its whole ledger.</summary>
    AiHull = 2,

    /// <summary>A destructible pool's health after a stage change or a kill. The subject is its
    /// registration index, the argument a hash of its definition and anchor names, and the value
    /// its health.</summary>
    DestructibleHealth = 3,

    /// <summary>The host drew a <c>WARP_VEHICLE</c> waypoint. The subject is the drawn index into
    /// the directive's list, the argument a hash of the vehicle's name.</summary>
    VehicleWarped = 4,

    /// <summary>An AI aircraft went out of the mission or came back into it. The subject is its
    /// admission ordinal and the argument 1 for in play, 0 for deactivated. A cutscene park is not
    /// sent, since each end's own cutscene parks its own copy.</summary>
    AiPresence = 5,

    /// <summary>A guest's link dropped mid-mission and its aeroplane left the field. The subject is
    /// that guest's seat.</summary>
    SeatLeft = 6,

    /// <summary>A host AI raised a combat-voice trigger. The subject is the admission ordinal of the
    /// AI the line is about. The argument packs the trigger in bits 0 to 7, a broadcast flag in bit
    /// 15 and the broadcast's team in bits 16 to 31.</summary>
    AiVoice = 7,

    /// <summary>A co-op career sortie ended on the host. The subject's bits are the primary met (0),
    /// the captain down (1), the defended hull or site lost (2) and a quit (3). The value is the
    /// sortie's seconds.</summary>
    CareerEnded = 8,

    /// <summary>A career relaunch. The subject is the human's seat and the argument the spare's place
    /// among the launch's spares. A guest's own is an ask to the host. The host's is the grant every
    /// machine applies, or argument -1 for a guest's refused ask.</summary>
    CareerRelaunch = 9,

    /// <summary>One field of a co-op guest's career plane report, guest to host. The subject is the
    /// guest's seat, the argument the field's key and the value its number.</summary>
    CareerReport = 10,

    /// <summary>A co-op career sortie's objective markers on the host, sent when they change. The subject's
    /// bits are the prize struck (0), the prize boarded (1), the hookup open (2) and the way out open (3).
    /// Bits 4 and 5 are the way out's <c>MapEdge</c>, the argument its height as float bits, the value its
    /// place along that edge. The bits from 6 count a waypoint patrol's waypoints reached.</summary>
    CareerMarks = 11,

    /// <summary>A co-op career film began on the machine that moves its plane: the host's to every guest, a guest's to
    /// its host, which relays it. The subject is the seat whose plane it carries, the argument the film (1 the trapeze
    /// launch, 2 the crane's docking).</summary>
    CareerFilm = 12,

    /// <summary>A race pilot's aeroplane left the world at its spectate handoff, or came back for a new window. Its owner
    /// sends it, and a host relays a guest's. The subject is the seat and the argument 1 for in play, 0 for gone.</summary>
    SeatPresence = 13,

    /// <summary>A host zeppelin's broadside cannon started its deploy or retract. The subject is the zeppelin's
    /// placement index and the argument the cannon's index in its broadside. The value is 1 for a deploy, 0 for a retract.</summary>
    ZeppelinCannon = 14,

    /// <summary>A co-op exhibition's danger zones flown on the host, sent when one more is. The argument is a bit each, by the
    /// zone's place in the mission's <c>dzones</c> list.</summary>
    CareerZones = 15,

    /// <summary>A host generated hull's own animation started for a reason a guest cannot derive, a crane's swing or its
    /// cargo bay doors. The subject is the zeppelin's placement index. The argument's bit 0 is a backward play, and the
    /// bits above it the animation's index in <c>ModelAnimations.Names</c>.</summary>
    ZeppelinAnimation = 16,
}

/// <summary>Why a pilot died, the original's own cause word
/// (<c>docs/org/multiplayer-scoring.md</c>).</summary>
public enum NetDeathCause : ushort
{
    /// <summary>Another pilot is credited.</summary>
    Killer = 1,

    /// <summary>No killer at all, which the scoring charges to the pilot who died.</summary>
    Suicide = 2,

    /// <summary>A zeppelin part, whose owner is credited.</summary>
    ZeppelinPart = 3,

    /// <summary>A turret, whose owner is credited.</summary>
    TurretOwner = 4,
}

/// <summary>Which of the two placements a spawn event is.</summary>
public enum NetSpawnKind : byte
{
    /// <summary>The opening placement, off the mission's spawn table.</summary>
    Opening = 0,

    /// <summary>A return to the fight, off the rotation.</summary>
    Respawn = 1,
}

/// <summary>Why a match stopped, the original's own end reason
/// (<c>docs/org/multiplayer-scoring.md</c>).</summary>
public enum NetMatchEnd : byte
{
    /// <summary>Still running.</summary>
    Running = 0,

    /// <summary>The clock ran out. There is no overtime and no tiebreak.</summary>
    TimeLimit = 1,

    /// <summary>A pilot reached the score target.</summary>
    ScoreTarget = 2,

    /// <summary>A mode-specific objective ended it.</summary>
    Objective = 3,

    /// <summary>No two live pilots on different sides are left.</summary>
    NobodyLeft = 4,
}

/// <summary>What a <see cref="DirectorTransitionMessage"/>'s code means: one event of the host's
/// objectives graph. The seven transitions carry the objective number in the id's low 16 bits
/// and the completing objective that caused it in the high 16. The rest are laid out on their own
/// members. The id layout is <c>docs/org/multiplayer-messages.md</c>'s.</summary>
public enum NetDirectorEvent : ushort
{
    /// <summary>An objective woke.</summary>
    Woke = 1,

    /// <summary>An objective went to sleep on a timer.</summary>
    Napped = 2,

    /// <summary>An objective's conditions read true and its completion actions ran.</summary>
    Completed = 3,

    /// <summary>An objective was killed by another's completion.</summary>
    Killed = 4,

    /// <summary>An objective was slept permanently by another's completion.</summary>
    Slept = 5,

    /// <summary>An objective's own deadline retired it.</summary>
    Expired = 6,

    /// <summary>An objective was marked complete by another's <c>HIDE_OBJ</c>.</summary>
    Hidden = 7,

    /// <summary>A completion's chain has run and its display row is marked. The id is the
    /// objective number alone.</summary>
    Settled = 8,

    /// <summary>The mission countdown ran out. The id is zero.</summary>
    TimerExpired = 9,

    /// <summary>A win or loss was decided. The id's low byte is the outcome, and bit 8 says the
    /// objectives sound played ahead of the mission sound.</summary>
    Ending = 10,

    /// <summary>The wrap-up ran out and the mission is over. The id is the outcome.</summary>
    Ended = 11,
}

/// <summary>
/// What every message implements: a serialiser onto a caller's buffer and a deserialiser off
/// one. Its type word and reliability class are static abstracts, so a sender reads the class
/// off the type without constructing one. Nothing here reflects.</summary>
/// <typeparam name="TSelf">The implementing message.</typeparam>
public interface INetMessage<TSelf>
    where TSelf : struct, INetMessage<TSelf>
{
    /// <summary>The type word this message is sent under.</summary>
    static abstract NetMessageType Type { get; }

    /// <summary>What the transport must promise it.</summary>
    static abstract NetReliability Reliability { get; }

    /// <summary>Reads one message out of <paramref name="from"/>, false when the buffer does not
    /// hold exactly this message.</summary>
    static abstract bool TryRead(ReadOnlySpan<byte> from, out TSelf message);

    /// <summary>Writes this message into <paramref name="into"/> and reports the bytes used.</summary>
    int Write(Span<byte> into);
}

/// <summary>One seat as the roster carries it. The callsign and the plane, a stock node or a plane
/// mod's id, are fixed-width UTF-8 fields. A
/// roster's size therefore depends only on how many seats there are. <see cref="Voice"/> is the
/// seat's pilot voice in the pick's form, 0 for none. The nameless flag carries
/// <see cref="NetSeat.Unnamed"/> to every machine, and <see cref="Pilot"/> and <see cref="Skill"/>
/// say which seats the host's bots fly. A human entry carries the default skill, and no militia
/// or accent (<see cref="NetSeat.Unset"/>).</summary>
public readonly record struct NetSeatEntry(
    byte Seat, byte Team, string Plane, bool IsHost, string Callsign, byte Voice = 0, bool Unnamed = false,
    NetPilot Pilot = NetPilot.Human, NetBotSkill Skill = NetBotSkill.Veteran,
    byte Militia = NetSeat.Unset, byte Accent = NetSeat.Unset);

/// <summary>
/// One aircraft's state as its owner has it: pose, motion, the lever and the surfaces. It is the
/// only unreliable payload carrying a pose, so it is the one whose width is budgeted. Every field
/// is quantised to the smallest form that still reads right at the controls, and
/// <see cref="NetMessage.AircraftStateBudget"/> is the ceiling a layout change may not pass.
/// The sequence number wraps; a sample older than the newest seen is dropped, not applied.
/// Flags bits 0 to 2 are nitro, headlight and <c>FlightController.NitroLoop</c>; a reader
/// masks out the rest.
/// </summary>
public readonly record struct AircraftStateMessage(
    byte Seat,
    ushort Sequence,
    Vector3 Position,
    Quaternion Attitude,
    Vector3 Velocity,
    float Throttle,
    float Aileron,
    float Elevator,
    float Rudder,
    bool Nitro,
    bool Headlight = false,
    bool NitroLoop = false) : INetMessage<AircraftStateMessage>
{
    /// <summary>The fixed width of the message, header included.</summary>
    public const int Size = 44;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.AircraftState;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.UnreliableSequenced;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out AircraftStateMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
            return false;

        byte seat = reader.ReadByte();
        byte flags = reader.ReadByte();
        ushort sequence = reader.ReadUInt16();
        var position = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        var attitude = new Quaternion(
            reader.ReadUnit(), reader.ReadUnit(), reader.ReadUnit(), reader.ReadUnit());
        var velocity = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        float throttle = reader.ReadByte() / 255f;
        float aileron = reader.ReadSByte() / 127f;
        float elevator = reader.ReadSByte() / 127f;
        float rudder = reader.ReadSByte() / 127f;
        message = new AircraftStateMessage(
            seat, sequence, position, attitude, velocity,
            throttle, aileron, elevator, rudder, (flags & 1) != 0, (flags & 2) != 0, (flags & 4) != 0);
        return reader.Valid;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        writer.WriteByte(Seat);
        writer.WriteByte((byte)((Nitro ? 1 : 0) | (Headlight ? 2 : 0) | (NitroLoop ? 4 : 0)));
        writer.WriteUInt16(Sequence);
        writer.WriteSingle(Position.X);
        writer.WriteSingle(Position.Y);
        writer.WriteSingle(Position.Z);
        writer.WriteUnit(Attitude.X);
        writer.WriteUnit(Attitude.Y);
        writer.WriteUnit(Attitude.Z);
        writer.WriteUnit(Attitude.W);
        writer.WriteSingle(Velocity.X);
        writer.WriteSingle(Velocity.Y);
        writer.WriteSingle(Velocity.Z);
        writer.WriteByte((byte)Math.Round(Math.Clamp(Throttle, 0f, 1f) * 255f));
        writer.WriteSByte((sbyte)Math.Round(Math.Clamp(Aileron, -1f, 1f) * 127f));
        writer.WriteSByte((sbyte)Math.Round(Math.Clamp(Elevator, -1f, 1f) * 127f));
        writer.WriteSByte((sbyte)Math.Round(Math.Clamp(Rudder, -1f, 1f) * 127f));
        return writer.Close();
    }
}

/// <summary>The point a round was fired at and the velocity that point moves at. Every machine's copy of the round then
/// bursts beside it as the shooter's does. The original's fire event (<c>FUN_004988e0</c>) sends the target's kind, its
/// net id and the point, and no velocity.</summary>
public readonly record struct FireTarget(Vector3 At, Vector3 Velocity)
{
    /// <summary>What it adds to an <see cref="OrdnanceFireMessage"/>, which is sent without it for a round that holds none.</summary>
    public const int Size = 24;

    internal static FireTarget Read(ref NetMessageReader reader) => new(
        new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()),
        new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()));

    internal void Write(ref NetMessageWriter writer)
    {
        writer.WriteSingle(At.X);
        writer.WriteSingle(At.Y);
        writer.WriteSingle(At.Z);
        writer.WriteSingle(Velocity.X);
        writer.WriteSingle(Velocity.Y);
        writer.WriteSingle(Velocity.Z);
    }
}

/// <summary>
/// One gun round, with where it left the aircraft and where it was aimed. Unreliable, because every
/// peer spawns the projectile locally from this event and a loss costs one round of a burst.
/// Ordnance has <see cref="OrdnanceFireMessage"/>. Not sequenced: rounds fired on one step race each
/// other under jitter, so none is dropped for arriving behind another. A target
/// seat of <see cref="NetMessage.NoSeat"/> means no lock. A bot seat's judged round carries where
/// it lands, as <see cref="NetMessage.PackLanding"/> packs it.</summary>
public readonly record struct FireMessage(
    byte Seat,
    byte Weapon,
    ushort Sequence,
    Vector3 Origin,
    Vector3 Direction,
    byte TargetSeat,
    float? LandsAtM = null) : INetMessage<FireMessage>
{
    /// <summary>The fixed width of the message, header included.</summary>
    public const int Size = 28;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.Fire;

    /// <inheritdoc/>
    /// <remarks>⚠ Do not make this reliable. A burst would then stall behind a retransmission,
    /// which is worse than losing it.</remarks>
    public static NetReliability Reliability => NetReliability.Unreliable;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out FireMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
            return false;

        byte seat = reader.ReadByte();
        byte weapon = reader.ReadByte();
        ushort sequence = reader.ReadUInt16();
        var origin = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        var direction = new Vector3(reader.ReadUnit(), reader.ReadUnit(), reader.ReadUnit());
        byte target = reader.ReadByte();
        float? landsAt = NetMessage.UnpackLanding(reader.ReadByte());
        message = new FireMessage(seat, weapon, sequence, origin, direction, target, landsAt);
        return reader.Valid;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        writer.WriteByte(Seat);
        writer.WriteByte(Weapon);
        writer.WriteUInt16(Sequence);
        writer.WriteSingle(Origin.X);
        writer.WriteSingle(Origin.Y);
        writer.WriteSingle(Origin.Z);
        writer.WriteUnit(Direction.X);
        writer.WriteUnit(Direction.Y);
        writer.WriteUnit(Direction.Z);
        writer.WriteByte(TargetSeat);
        writer.WriteByte(NetMessage.PackLanding(LandsAtM));
        return writer.Close();
    }
}

/// <summary>
/// The shooter's claim that one of its rounds landed, reliable since the victim's client alone
/// applies damage. The <see cref="Damage"/> field is the share the round carries of its catalogue
/// weapon's authored pair, 1 for a direct strike and the blast falloff otherwise. The struck collision shape is
/// <see cref="Part"/>, or -1 for a shapeless one. The <see cref="LocalImpact"/> point is in the
/// victim's own body space, so the victim resolves the same zone however far it has flown since.
/// The <see cref="Hull"/> byte names the zeppelin whose broadside or turret fired an unowned round,
/// as <c>ZeppelinVersus.HullOfShooter</c> gives it, and is <see cref="NetMessage.NoSeat"/> otherwise.
/// The <see cref="Shot"/> byte is a torpedo's <see cref="RoundName.Shot"/>, by which the host refuses one
/// it has shot down, and 0 for any other round.</summary>
public readonly record struct HitMessage(
    byte VictimSeat, byte ShooterSeat, ushort Weapon, float Damage, short Part, Vector3 LocalImpact,
    byte Hull = NetMessage.NoSeat, byte Shot = 0)
    : INetMessage<HitMessage>
{
    /// <summary>The fixed width of the message, header included.</summary>
    public const int Size = 28;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.Hit;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out HitMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
            return false;

        byte victim = reader.ReadByte();
        byte shooter = reader.ReadByte();
        ushort weapon = reader.ReadUInt16();
        short part = reader.ReadInt16();
        byte hull = reader.ReadByte();
        byte shot = reader.ReadByte();
        float damage = reader.ReadSingle();
        var impact = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        message = new HitMessage(victim, shooter, weapon, damage, part, impact, hull, shot);
        return reader.Valid;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        writer.WriteByte(VictimSeat);
        writer.WriteByte(ShooterSeat);
        writer.WriteUInt16(Weapon);
        writer.WriteInt16(Part);
        writer.WriteByte(Hull);
        writer.WriteByte(Shot);
        writer.WriteSingle(Damage);
        writer.WriteSingle(LocalImpact.X);
        writer.WriteSingle(LocalImpact.Y);
        writer.WriteSingle(LocalImpact.Z);
        return writer.Close();
    }
}

/// <summary>
/// An aircraft's whole damage ledger as fractions of its maxima, one 16-bit word per pool. The
/// whole armour and health pair travels on its own, since a zone-less spend dents it alone. <see cref="Zones"/> is the owner's zone count in
/// def order. Only the first <see cref="MaxZones"/> ride, packed four words to a field, so a reader
/// whose ledger counts differently takes the whole pair alone.</summary>
public readonly record struct DamagePools(
    byte Zones, ushort WholeArmor, ushort WholeHealth, ulong ZoneArmor, ulong ZoneHealth)
{
    /// <summary>The zones that ride, a player airframe's nose, tail and two wings.</summary>
    public const int MaxZones = 4;

    /// <summary>The bytes the pools take on the wire.</summary>
    public const int Bytes = 1 + 2 + 2 + 8 + 8;

    /// <summary>The word of a full pool. A 16-bit step keeps a value just above a damage stage's
    /// threshold from rounding below it on the reader.</summary>
    public const ushort Full = ushort.MaxValue;

    /// <summary>A fraction of a pool's maximum as its word, clamped to [0, 1].</summary>
    public static ushort Word(float fraction) => (ushort)Math.Round(Math.Clamp(fraction, 0f, 1f) * Full);

    /// <summary>A word back to its fraction.</summary>
    public static float Fraction(ushort word) => word / (float)Full;

    /// <summary>Zone <paramref name="zone"/>'s armour word, a full pool past <see cref="MaxZones"/>.</summary>
    public ushort ArmorAt(int zone) => WordAt(ZoneArmor, zone);

    /// <summary>Zone <paramref name="zone"/>'s health word, a full pool past <see cref="MaxZones"/>.</summary>
    public ushort HealthAt(int zone) => WordAt(ZoneHealth, zone);

    /// <summary>These pools with zone <paramref name="zone"/> set to the two fractions. A zone past
    /// <see cref="MaxZones"/> is not carried and leaves them as they are.</summary>
    public DamagePools WithZone(int zone, float armorFraction, float healthFraction) =>
        zone is < 0 or >= MaxZones
            ? this
            : this with
            {
                ZoneArmor = SetWord(ZoneArmor, zone, Word(armorFraction)),
                ZoneHealth = SetWord(ZoneHealth, zone, Word(healthFraction)),
            };

    internal static DamagePools Read(ref NetMessageReader reader) =>
        new(reader.ReadByte(), reader.ReadUInt16(), reader.ReadUInt16(), reader.ReadUInt64(), reader.ReadUInt64());

    internal void Write(ref NetMessageWriter writer)
    {
        writer.WriteByte(Zones);
        writer.WriteUInt16(WholeArmor);
        writer.WriteUInt16(WholeHealth);
        writer.WriteUInt64(ZoneArmor);
        writer.WriteUInt64(ZoneHealth);
    }

    private static ushort WordAt(ulong packed, int zone) =>
        zone is < 0 or >= MaxZones ? Full : (ushort)(packed >> (16 * zone));

    private static ulong SetWord(ulong packed, int zone, ushort word) =>
        (packed & ~(0xFFFFUL << (16 * zone))) | ((ulong)word << (16 * zone));
}

/// <summary>
/// The owner's damage ledger, sent in the step after any pool moved: a shot, a ram, a graze, a rearm
/// or an airframe swap. Reliable, and the reason a lost or reordered hit cannot leave two peers
/// disagreeing about how hurt an aircraft is. The owner's numbers are the numbers, and this is the
/// owner saying them. A reader mirrors them into its copy and plays the damage stages off that.
/// A copy that was hurt and reads full again was restored, a rearm base's restore among them
/// (docs/org/multiplayer-rearm.md).</summary>
public readonly record struct DamageMessage(byte Seat, DamagePools Pools) : INetMessage<DamageMessage>
{
    /// <summary>The fixed width of the message, header included.</summary>
    public const int Size = NetMessage.HeaderBytes + 1 + DamagePools.Bytes;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.Damage;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out DamageMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
            return false;

        byte seat = reader.ReadByte();
        message = new DamageMessage(seat, DamagePools.Read(ref reader));
        return true;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        writer.WriteByte(Seat);
        Pools.Write(ref writer);
        return writer.Close();
    }
}

/// <summary>
/// A pilot's report of its own death, in the original's shape: the killer beside the victim and
/// a cause word. Reliable, and sent by the dying pilot's own client, which is the authority
/// order <c>docs/org/multiplayer-scoring.md</c> decodes. The killer seat is
/// <see cref="NetMessage.NoSeat"/> when nobody is credited, and the source id names the turret
/// or zeppelin part behind causes 3 and 4.</summary>
public readonly record struct DeathMessage(
    byte VictimSeat, byte KillerSeat, NetDeathCause Cause, uint SourceId)
    : INetMessage<DeathMessage>
{
    /// <summary>The fixed width of the message, header included.</summary>
    public const int Size = 12;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.Death;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out DeathMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
            return false;

        message = new DeathMessage(
            reader.ReadByte(), reader.ReadByte(),
            (NetDeathCause)reader.ReadUInt16(), reader.ReadUInt32());
        return true;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        writer.WriteByte(VictimSeat);
        writer.WriteByte(KillerSeat);
        writer.WriteUInt16((ushort)Cause);
        writer.WriteUInt32(SourceId);
        return writer.Close();
    }
}

/// <summary>
/// A match death as the host decided it, sent to every guest so each posts the kill lines once.
/// The owner's <see cref="DeathMessage"/> is relayed to everyone but its reporter, so it cannot
/// be the post. Reliable. The cause is the one the host scored, so a death with no seat to charge
/// reads <see cref="NetDeathCause.Suicide"/>. A hull's kill, broadside or turret, names the lobby
/// team of the hull that fired in <see cref="Team"/>, 0 for every other kill.</summary>
public readonly record struct DeathNoticeMessage(byte VictimSeat, byte KillerSeat, NetDeathCause Cause, byte Team = 0)
    : INetMessage<DeathNoticeMessage>
{
    /// <summary>The fixed width of the message, header included.</summary>
    public const int Size = 10;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.DeathNotice;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out DeathNoticeMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
            return false;

        message = new DeathNoticeMessage(
            reader.ReadByte(), reader.ReadByte(), (NetDeathCause)reader.ReadUInt16(), reader.ReadByte());
        return true;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        writer.WriteByte(VictimSeat);
        writer.WriteByte(KillerSeat);
        writer.WriteUInt16((ushort)Cause);
        writer.WriteByte(Team);
        writer.WriteByte(0);
        return writer.Close();
    }
}

/// <summary>
/// One line a pilot typed in flight and the seat that typed it, to everybody or to that seat's
/// lobby team. The original's <c>0x15</c> carries only the text, since a peer-to-peer receiver
/// knows its sender. Here the host relays, so the seat rides along and names the line. Reliable,
/// though the original sends an all-chat unguaranteed (<c>docs/org/multiplayer-messages.md</c>).
/// </summary>
public readonly record struct FlightChatMessage(byte Seat, bool Team, string Text)
    : INetMessage<FlightChatMessage>
{
    /// <summary>How many text bytes the message carries. The original's handler keeps 80 characters
    /// of a line (<c>0x00499b5f</c>), and one more byte holds the terminator.</summary>
    public const int TextBytes = 81;

    /// <summary>The fixed width of the message, header included.</summary>
    public const int Size = NetMessage.HeaderBytes + 4 + TextBytes;

    private const byte TeamFlag = 0x01;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.FlightChat;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out FlightChatMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
            return false;

        byte seat = reader.ReadByte();
        byte flags = reader.ReadByte();
        reader.ReadUInt16();
        message = new FlightChatMessage(seat, (flags & TeamFlag) != 0, reader.ReadText(TextBytes));
        return true;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        writer.WriteByte(Seat);
        writer.WriteByte(Team ? TeamFlag : (byte)0);
        writer.WriteUInt16(0);
        writer.WriteText(Text ?? "", TextBytes);
        return writer.Close();
    }
}

/// <summary>
/// Where the host has placed a seat, by entry into the mission's spawn table. Reliable, and the
/// only thing that places an aircraft in a match. A guest never runs the rotation itself,
/// because two rotations diverge on the first death.</summary>
public readonly record struct SpawnMessage(byte Seat, NetSpawnKind Kind, ushort EntryIndex)
    : INetMessage<SpawnMessage>
{
    /// <summary>The fixed width of the message, header included.</summary>
    public const int Size = 8;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.Spawn;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out SpawnMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
            return false;

        message = new SpawnMessage(
            reader.ReadByte(), (NetSpawnKind)reader.ReadByte(), reader.ReadUInt16());
        return true;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        writer.WriteByte(Seat);
        writer.WriteByte((byte)Kind);
        writer.WriteUInt16(EntryIndex);
        return writer.Close();
    }
}

/// <summary>
/// Where a seat came back, as a point and a heading in degrees rather than a table entry. Reliable.
/// In a match it is the host's answer to a <see cref="SpawnRequestMessage"/> where the return is
/// computed. That is Zeppelin vs Zeppelin's, off the field and the seat's own hull
/// (<c>docs/org/multiplayer-zvz.md</c>). Outside a match it is the owner's own return from a death,
/// a Stunt Race's tap or rerun, relayed by the host.</summary>
public readonly record struct SpawnAtMessage(byte Seat, Vector3 Position, float HeadingDeg)
    : INetMessage<SpawnAtMessage>
{
    /// <summary>The fixed width of the message, header included.</summary>
    public const int Size = NetMessage.HeaderBytes + 20;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.SpawnAt;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out SpawnAtMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
            return false;

        byte seat = reader.ReadByte();
        _ = reader.ReadByte();
        _ = reader.ReadUInt16();
        float x = reader.ReadSingle();
        float y = reader.ReadSingle();
        float z = reader.ReadSingle();
        message = new SpawnAtMessage(seat, new Vector3(x, y, z), reader.ReadSingle());
        return reader.Valid;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        writer.WriteByte(Seat);
        writer.WriteByte(0);
        writer.WriteUInt16(0);
        writer.WriteSingle(Position.X);
        writer.WriteSingle(Position.Y);
        writer.WriteSingle(Position.Z);
        writer.WriteSingle(HeadingDeg);
        return writer.Close();
    }
}

/// <summary>
/// A pilot asking the host to place it again: the whole of what a guest says about its own
/// respawn. Reliable, and answered with a <see cref="SpawnMessage"/> for the same seat. It
/// carries the seat and nothing else, because where and when the aeroplane comes back are the
/// host's to decide.</summary>
public readonly record struct SpawnRequestMessage(byte Seat) : INetMessage<SpawnRequestMessage>
{
    /// <summary>The fixed width of the message, header included.</summary>
    public const int Size = 5;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.SpawnRequest;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out SpawnRequestMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
            return false;

        message = new SpawnRequestMessage(reader.ReadByte());
        return true;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        writer.WriteByte(Seat);
        return writer.Close();
    }
}

/// <summary>
/// One seat's score line as the host has it. The signed score is what the kill target is
/// compared against, so a penalty moves a seat away from winning. Kills and deaths ride along
/// as display counters only.</summary>
public readonly record struct ScoreMessage(byte Seat, short Score, ushort Kills, ushort Deaths)
    : INetMessage<ScoreMessage>
{
    /// <summary>The fixed width of the message, header included.</summary>
    public const int Size = 12;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.Score;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out ScoreMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
            return false;

        byte seat = reader.ReadByte();
        _ = reader.ReadByte();
        message = new ScoreMessage(
            seat, reader.ReadInt16(), reader.ReadUInt16(), reader.ReadUInt16());
        return true;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        writer.WriteByte(Seat);
        writer.WriteByte(0);
        writer.WriteInt16(Score);
        writer.WriteUInt16(Kills);
        writer.WriteUInt16(Deaths);
        return writer.Close();
    }
}

/// <summary>
/// The match clock, its limits and its ending, written only by the host. A guest applies this
/// rather than advancing a clock of its own, which keeps two peers showing the same remaining time
/// and the same end. <c>HostClock</c> is the host's session time at send. <c>Winner</c> is the
/// winner an ending names (<see cref="WinnerByte"/>, read back by <see cref="NamedWinner"/>).
/// The periodic tick is the only message a running match repeats, so it is what
/// <see cref="NetClockSlew"/> reads its offset from. A float, not a double, costs 2.4e-4 s of step at the hour mark, far under what the slew
/// calls settled.</summary>
public readonly record struct MatchStateMessage(
    float RemainingSeconds, float TimeLimitSeconds, short ScoreTarget, NetMatchEnd End,
    float HostClock = 0f, byte Winner = 0)
    : INetMessage<MatchStateMessage>
{
    /// <summary>The fixed width of the message, header included.</summary>
    public const int Size = 20;

    /// <summary>The <c>Winner</c> byte of an ending with no sole leader. ⚠ Never 0 for a draw: 0
    /// means no winner named. An older host of the same MAJOR.MINOR sends 0 on every time or
    /// score end.</summary>
    public const byte DrawWinner = byte.MaxValue;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.MatchState;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <summary>The winner as <c>VersusMatch.Winner</c> numbers it, 0 for a draw, or null where
    /// the host named none.</summary>
    public int? NamedWinner => Winner switch
    {
        0 => null,
        DrawWinner => 0,
        _ => Winner,
    };

    /// <summary>The <c>Winner</c> byte for <c>VersusMatch.Winner</c>'s number, 0 for null. The
    /// number is a seat plus one or a lobby team, both at most <see cref="NetSeats.SeatCapacity"/>,
    /// so the cast never reaches <see cref="DrawWinner"/>.</summary>
    public static byte WinnerByte(int? winner) => winner switch
    {
        null => 0,
        <= 0 => DrawWinner,
        _ => (byte)winner.Value,
    };

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out MatchStateMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
            return false;

        float remaining = reader.ReadSingle();
        float limit = reader.ReadSingle();
        short target = reader.ReadInt16();
        var end = (NetMatchEnd)reader.ReadByte();
        byte winner = reader.ReadByte();
        message = new MatchStateMessage(remaining, limit, target, end, reader.ReadSingle(), winner);
        return reader.Valid;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        writer.WriteSingle(RemainingSeconds);
        writer.WriteSingle(TimeLimitSeconds);
        writer.WriteInt16(ScoreTarget);
        writer.WriteByte((byte)End);
        writer.WriteByte(Winner);
        writer.WriteSingle(HostClock);
        return writer.Close();
    }
}

/// <summary>
/// One mission-director event, as a code and an id. Reliable, and opaque to the envelope: the code
/// is a <see cref="NetDirectorEvent"/>, whose members say how the id is laid out. The host is the
/// only sender. <c>HostClock</c> is the host's session time when its graph raised the event. A
/// guest subtracts it from its shared clock to learn how late the event arrived.</summary>
public readonly record struct DirectorTransitionMessage(ushort Code, int Id, float HostClock = 0f)
    : INetMessage<DirectorTransitionMessage>
{
    /// <summary>The fixed width of the message, header included.</summary>
    public const int Size = 16;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.DirectorTransition;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out DirectorTransitionMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
            return false;

        ushort code = reader.ReadUInt16();
        _ = reader.ReadUInt16();
        int id = reader.ReadInt32();
        message = new DirectorTransitionMessage(code, id, reader.ReadSingle());
        return reader.Valid;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        writer.WriteUInt16(Code);
        writer.WriteUInt16(0);
        writer.WriteInt32(Id);
        writer.WriteSingle(HostClock);
        return writer.Close();
    }
}

/// <summary>
/// The host's answer to a join, sent to that one peer before the roster. It carries the master
/// seed every peer's streams derive from, the host's session clock, and the joiner's seat.
/// The seat is here rather than in the roster because the roster is the same bytes for everybody.
/// Which of its entries is yours is the one fact that differs per guest. The joiner also flies the
/// <see cref="Extra"/> seats after <see cref="Seat"/>, 0 for one pilot. The seed and
/// the clock are the two halves of <see cref="NetHandshake"/>, each as two 32-bit fields.</summary>
public readonly record struct HandshakeMessage(ulong Seed, double HostClock, byte Seat, byte Extra = 0)
    : INetMessage<HandshakeMessage>
{
    /// <summary>The fixed width of the message, header included.</summary>
    public const int Size = 24;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.Handshake;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out HandshakeMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
            return false;

        ulong seed = reader.ReadUInt32() | ((ulong)reader.ReadUInt32() << 32);
        ulong clock = reader.ReadUInt32() | ((ulong)reader.ReadUInt32() << 32);
        byte seat = reader.ReadByte();
        byte extra = reader.ReadByte();
        double hostClock = BitConverter.UInt64BitsToDouble(clock);
        message = new HandshakeMessage(seed, hostClock, seat, extra);
        return double.IsFinite(hostClock);
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        writer.WriteUInt32((uint)Seed);
        writer.WriteUInt32((uint)(Seed >> 32));
        ulong clock = BitConverter.DoubleToUInt64Bits(HostClock);
        writer.WriteUInt32((uint)clock);
        writer.WriteUInt32((uint)(clock >> 32));
        writer.WriteByte(Seat);
        writer.WriteByte(Extra);
        writer.WriteUInt16(0);
        return writer.Close();
    }
}

/// <summary>
/// A host's word about its open session, sent to every peer on connect and again on any change,
/// and inside a LAN discovery reply. A join board reads it before a flight exists. So it
/// names only the session: its kind, mission, player count, status, seat cap, host and password
/// mark. Nothing about the world rides here. A guest reads
/// it off the lobby, never off a session.</summary>
public readonly record struct SessionAdvertMessage(
    NetSessionKind Kind, byte MissionSeq, byte Players, string Host,
    NetSessionStatus Status = NetSessionStatus.Waiting, byte Cap = 0, bool Password = false)
    : INetMessage<SessionAdvertMessage>
{
    /// <summary>The fixed width of the message, header included.</summary>
    public const int Size = 28;

    /// <summary>How many bytes the host's name takes, UTF-8 and zero padded.</summary>
    public const int HostBytes = 16;

    /// <summary>The mission value meaning "no campaign mission": a Dogfight advert.</summary>
    public const byte NoMission = 0xFF;

    /// <summary>How many missions one campaign chapter holds, the divisor the chapter reads by.
    /// </summary>
    public const int MissionsPerChapter = 5;

    // The flags byte stands where a reserved byte stood, so a build a patch older reads the rest
    // unchanged and ignores the mark.
    private const byte PasswordFlag = 0x01;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.SessionAdvert;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <summary>Whether the advert names a campaign mission.</summary>
    public bool HasMission => Kind == NetSessionKind.CampaignCoop && MissionSeq != NoMission;

    /// <summary>The story chapter the mission sits in, from 1, or 0 with no mission.</summary>
    public int Chapter => HasMission ? (MissionSeq / MissionsPerChapter) + 1 : 0;

    /// <summary>The mission's place inside its chapter, from 1, or 0 with no mission.</summary>
    public int MissionInChapter => HasMission ? (MissionSeq % MissionsPerChapter) + 1 : 0;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out SessionAdvertMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
            return false;

        byte kind = reader.ReadByte();
        byte seq = reader.ReadByte();
        byte players = reader.ReadByte();
        byte status = reader.ReadByte();
        byte cap = reader.ReadByte();
        byte flags = reader.ReadByte();
        _ = reader.ReadUInt16();
        var known = kind is (byte)NetSessionKind.Dogfight or (byte)NetSessionKind.CampaignCoop
            ? (NetSessionKind)kind
            : NetSessionKind.Unknown;
        var stands = status is >= (byte)NetSessionStatus.Waiting and <= (byte)NetSessionStatus.Full
            ? (NetSessionStatus)status
            : NetSessionStatus.Unknown;
        message = new SessionAdvertMessage(
            known, seq, players, reader.ReadText(HostBytes), stands, cap, (flags & PasswordFlag) != 0);
        return true;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        writer.WriteByte((byte)Kind);
        writer.WriteByte(MissionSeq);
        writer.WriteByte(Players);
        writer.WriteByte((byte)Status);
        writer.WriteByte(Cap);
        writer.WriteByte(Password ? PasswordFlag : (byte)0);
        writer.WriteUInt16(0);
        writer.WriteText(Host ?? "", HostBytes);
        return writer.Close();
    }
}

/// <summary>
/// A host's word to a guest that it is being sent away, and why, with both build versions. A host
/// sends it to every guest before closing, and to a guest it has no seat for or whose version
/// does not play. A guest's board can then tell a host that closed from a link that
/// dropped. Like the advert it stays in the lobby and never reaches a session.
/// ⚠ Do not change this layout. A refused guest of another build reads it to say why.
/// </summary>
public readonly record struct SessionClosedMessage(
    NetCloseReason Reason, NetBuildVersion Host = default, NetBuildVersion Guest = default)
    : INetMessage<SessionClosedMessage>
{
    /// <summary>The fixed width of the message, header included.</summary>
    public const int Size = 8 + (2 * NetBuildVersion.WireBytes);

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.SessionClosed;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out SessionClosedMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
            return false;

        byte reason = reader.ReadByte();
        _ = reader.ReadByte();
        _ = reader.ReadUInt16();
        if (!NetBuildVersion.TryFromWords(reader.ReadUInt16(), reader.ReadUInt16(), out var host)
            || !NetBuildVersion.TryFromWords(reader.ReadUInt16(), reader.ReadUInt16(), out var guest))
            return false;

        var known = reason is >= (byte)NetCloseReason.Closed and <= (byte)NetCloseReason.WrongPassword
            ? (NetCloseReason)reason
            : NetCloseReason.Unknown;
        message = new SessionClosedMessage(known, host, guest);
        return true;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        writer.WriteByte((byte)Reason);
        writer.WriteByte(0);
        writer.WriteUInt16(0);
        Host.Write(ref writer);
        Guest.Write(ref writer);
        return writer.Close();
    }
}

/// <summary>
/// The password step of a join to a session whose advert asks one. The guest answers the advert
/// with its player's password. The host answers a right one with <see cref="Admitted"/> set, before
/// anything of the session reaches the guest. A wrong answer is
/// sent away with <see cref="NetCloseReason.WrongPassword"/> instead. Like the advert it stays in
/// the lobby, and a session without a password never sends it.
/// </summary>
public readonly record struct JoinPasswordMessage(bool Admitted, string Password)
    : INetMessage<JoinPasswordMessage>
{
    /// <summary>The fixed width of the message, header included.</summary>
    public const int Size = 8 + PasswordBytes;

    /// <summary>How many bytes the password takes, UTF-8 and zero padded: room for the box's 14
    /// characters at three bytes each.</summary>
    public const int PasswordBytes = 48;

    private const byte AdmittedFlag = 0x01;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.JoinPassword;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out JoinPasswordMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
            return false;

        byte flags = reader.ReadByte();
        _ = reader.ReadByte();
        _ = reader.ReadUInt16();
        message = new JoinPasswordMessage((flags & AdmittedFlag) != 0, reader.ReadText(PasswordBytes));
        return true;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        writer.WriteByte(Admitted ? AdmittedFlag : (byte)0);
        writer.WriteByte(0);
        writer.WriteUInt16(0);
        writer.WriteText(Password ?? "", PasswordBytes);
        return writer.Close();
    }
}

/// <summary>
/// The whole seat roster and the match seed, the one variable-length message in the vocabulary.
/// The seed is here because every peer draws from seeded streams, and one seed handed out at
/// join makes every draw agree. A seat arriving or leaving resends the whole roster rather than
/// a delta, which is how the original's own roster message works.</summary>
public readonly struct SeatRosterMessage : INetMessage<SeatRosterMessage>
{
    /// <summary>The bytes before the first seat entry: the seed and the count.</summary>
    public const int PrefixSize = 12;

    /// <summary>The bytes one seat entry takes. ⚠ Do not change it in a patch release, only in a
    /// minor one: a reader refuses a roster of another width (docs/org/multiplayer-messages.md).</summary>
    public const int EntrySize = 6 + CallsignBytes + PlaneBytes;

    /// <summary>How many callsign bytes an entry carries, UTF-8 and zero padded. It holds the
    /// Callsign box's 12 characters at 3 bytes each, a further seat's " P4" and the terminator.
    /// Every name the box can produce reaches the roster whole; a longer one is cut.</summary>
    public const int CallsignBytes = 40;

    /// <summary>How many plane bytes an entry carries, UTF-8 and zero padded: a stock node or a
    /// plane mod's id. <c>ModPlanes</c> holds a mod id to 31 bytes, so it reaches the roster whole.</summary>
    public const int PlaneBytes = 32;

    /// <summary>The most seats this message can carry. The original's spawn slot packs its index
    /// into four bits, so 16 is the widest roster its own protocol can name.</summary>
    public const int MaxSeats = 16;

    // An entry's flags byte: bit 0 the host, bits 1 to 3 the voice, bit 4 a nameless player. Bit 5
    // marks a bot and bits 6 and 7 its skill tier. An older reader reads the host bit alone.
    private const int VoiceShift = 1;
    private const int UnnamedBit = 1 << 4;
    private const int BotBit = 1 << 5;
    private const int SkillShift = 6;

    private readonly NetSeatEntry[] _seats;

    /// <summary>The roster for <paramref name="seats"/> under <paramref name="seed"/>.</summary>
    public SeatRosterMessage(uint seed, IReadOnlyList<NetSeatEntry> seats)
    {
        Seed = seed;
        int count = Math.Min(seats.Count, MaxSeats);
        _seats = new NetSeatEntry[count];
        for (int i = 0; i < count; i++)
            _seats[i] = seats[i];
    }

    // The reader's own array, taken as it stands rather than copied a second time.
    private SeatRosterMessage(NetSeatEntry[] seats, uint seed)
    {
        Seed = seed;
        _seats = seats;
    }

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.SeatRoster;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Reliable;

    /// <summary>The master seed every peer's streams derive from.</summary>
    public uint Seed { get; }

    /// <summary>The seats, in ascending seat order.</summary>
    public IReadOnlyList<NetSeatEntry> Seats => _seats ?? Array.Empty<NetSeatEntry>();

    /// <summary>How wide a roster of <paramref name="seats"/> seats is.</summary>
    public static int SizeFor(int seats) => PrefixSize + (EntrySize * seats);

    /// <summary>What of <paramref name="callsign"/> an entry carries: the longest whole-character
    /// prefix whose UTF-8 fits the field beside its terminator. A host names its own seats by it,
    /// so its roster reads what every guest's copy reads.</summary>
    public static string Carried(string? callsign)
    {
        if (string.IsNullOrEmpty(callsign))
            return "";

        Span<byte> field = stackalloc byte[CallsignBytes - 1];
        System.Text.Encoding.UTF8.GetEncoder().Convert(callsign.AsSpan(), field, true, out _, out int used, out _);
        return System.Text.Encoding.UTF8.GetString(field[..used]);
    }

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out SeatRosterMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Valid || reader.Type != Type || reader.Length < PrefixSize)
            return false;

        uint seed = reader.ReadUInt32();
        int count = reader.ReadByte();
        _ = reader.ReadByte();
        _ = reader.ReadUInt16();
        if (count > MaxSeats || reader.Length != SizeFor(count))
            return false;

        var seats = new NetSeatEntry[count];
        for (int i = 0; i < count; i++)
        {
            byte seat = reader.ReadByte();
            byte team = reader.ReadByte();
            byte flags = reader.ReadByte();
            _ = reader.ReadByte();
            byte militia = reader.ReadByte();
            byte accent = reader.ReadByte();
            bool bot = (flags & BotBit) != 0;
            int skill = flags >> SkillShift;
            // A tier past Ace, or skill bits on a human, is no roster this vocabulary writes.
            if (bot ? skill > (int)NetBotSkill.Ace : skill != 0)
                return false;

            // Nor is a militia or an accent on a human, or one past the table a bot draws from.
            if (bot ? (militia != NetSeat.Unset && militia >= NetSeat.MilitiaRows)
                    || (accent != NetSeat.Unset && accent > NetSeat.MaxAccent)
                : militia != NetSeat.Unset || accent != NetSeat.Unset)
                return false;

            string callsign = reader.ReadText(CallsignBytes);
            seats[i] = new NetSeatEntry(
                seat, team, reader.ReadText(PlaneBytes), (flags & 1) != 0, callsign,
                (byte)((flags >> VoiceShift) & CoopPickMessage.MaxVoice), (flags & UnnamedBit) != 0,
                bot ? NetPilot.Bot : NetPilot.Human, bot ? (NetBotSkill)skill : NetBotSkill.Veteran,
                militia, accent);
        }

        message = new SeatRosterMessage(seats, seed);
        return true;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var seats = Seats;
        var writer = new NetMessageWriter(into, Type);
        writer.WriteUInt32(Seed);
        writer.WriteByte((byte)seats.Count);
        writer.WriteByte(0);
        writer.WriteUInt16(0);
        foreach (var seat in seats)
        {
            writer.WriteByte(seat.Seat);
            writer.WriteByte(seat.Team);
            int voice = seat.Voice <= CoopPickMessage.MaxVoice ? seat.Voice : CoopPickMessage.NoVoice;
            bool bot = seat.Pilot == NetPilot.Bot;
            int skill = bot && seat.Skill <= NetBotSkill.Ace ? (int)seat.Skill : bot ? (int)NetBotSkill.Veteran : 0;
            writer.WriteByte((byte)((seat.IsHost ? 1 : 0) | (voice << VoiceShift) | (seat.Unnamed ? UnnamedBit : 0)
                | (bot ? BotBit : 0) | (skill << SkillShift)));
            writer.WriteByte(0);
            writer.WriteByte(seat.Militia);
            writer.WriteByte(seat.Accent);
            writer.WriteText(seat.Callsign, CallsignBytes);
            writer.WriteText(seat.Plane, PlaneBytes);
        }

        return writer.Close();
    }
}

/// <summary>
/// A guest's question about the host's clock, and the host's answer. It has the shape of the
/// original's <c>0x23</c> ping: two stamps in 12 bytes. The guest sends its own session clock as
/// <c>AskedClock</c>; the host sends the same message back with its session clock as
/// <c>HostClock</c>. Which one a message is follows from who receives it, since only a guest asks.
/// Unreliable, unlike the original's: a retransmitted question would read as a longer link.
/// </summary>
public readonly record struct ClockPingMessage(float AskedClock, float HostClock = 0f)
    : INetMessage<ClockPingMessage>
{
    /// <summary>The fixed width of the message, header included, the original's own.</summary>
    public const int Size = 12;

    /// <inheritdoc/>
    public static NetMessageType Type => NetMessageType.ClockPing;

    /// <inheritdoc/>
    public static NetReliability Reliability => NetReliability.Unreliable;

    /// <inheritdoc/>
    public static bool TryRead(ReadOnlySpan<byte> from, out ClockPingMessage message)
    {
        message = default;
        var reader = new NetMessageReader(from);
        if (!reader.Is(Size) || reader.Type != Type)
            return false;

        float asked = reader.ReadSingle();
        message = new ClockPingMessage(asked, reader.ReadSingle());
        return reader.Valid;
    }

    /// <inheritdoc/>
    public int Write(Span<byte> into)
    {
        var writer = new NetMessageWriter(into, Type);
        writer.WriteSingle(AskedClock);
        writer.WriteSingle(HostClock);
        return writer.Close();
    }
}

/// <summary>
/// What the vocabulary shares: the header shape, the no-seat marker and the width budget. It
/// also holds the two lookups a receiver needs before it knows which message it has. Nothing
/// here holds state, and no other namespace names a message's wire layout.</summary>
public static class NetMessage
{
    /// <summary>The header every message opens with: a type word and a total-length word, the
    /// original's own shape (<c>docs/org/multiplayer-messages.md</c>).</summary>
    public const int HeaderBytes = 4;

    /// <summary>The seat value meaning "nobody": no killer, no lock, no shooter.</summary>
    public const byte NoSeat = 0xFF;

    /// <summary>The <see cref="SpawnMessage"/> entry meaning "no table entry": the match runs over
    /// no spawn list, so the seat comes back on the one pose it was given.</summary>
    public const ushort NoSpawnEntry = 0xFFFF;

    /// <summary>The highest type word the original itself uses. Anything above it is a
    /// remake-only message type and has no counterpart in <c>crimson.exe</c>.</summary>
    public const ushort OriginalIdCeiling = 0x27;

    /// <summary>The ceiling <see cref="AircraftStateMessage.Size"/> may not pass. It is the
    /// current layout plus one spare field, not a measured limit. A change that needs more has
    /// to argue for the bytes at the send rate rather than widen this quietly.</summary>
    public const int AircraftStateBudget = 48;

    private const byte LandingMiss = 0xFF;
    private const float LandingStepM = 4f;

    /// <summary>A judged round's landing distance (<c>JudgedRound.LandsAtM</c>) in one byte. 0 is a
    /// round nobody judged and 255 a judged miss. The rest are 4 m steps, which cover the guns' 1000 m
    /// range. ⚠ Keep 0 for "not judged": a build without this field writes 0 there.</summary>
    public static byte PackLanding(float? landsAtM) => landsAtM switch
    {
        null => 0,
        float.PositiveInfinity => LandingMiss,
        { } at => (byte)Math.Clamp(Math.Round(at / LandingStepM), 1d, LandingMiss - 1),
    };

    /// <summary><see cref="PackLanding"/> undone. Every byte reads as something.</summary>
    public static float? UnpackLanding(byte packed) => packed switch
    {
        0 => null,
        LandingMiss => float.PositiveInfinity,
        _ => packed * LandingStepM,
    };

    /// <summary>What the transport must promise a message of <paramref name="type"/>.</summary>
    public static NetReliability ReliabilityOf(NetMessageType type) => type switch
    {
        NetMessageType.AircraftState => AircraftStateMessage.Reliability,
        NetMessageType.Fire => FireMessage.Reliability,
        NetMessageType.Death => DeathMessage.Reliability,
        NetMessageType.Score => ScoreMessage.Reliability,
        NetMessageType.MatchState => MatchStateMessage.Reliability,
        NetMessageType.Hit => HitMessage.Reliability,
        NetMessageType.SeatRoster => SeatRosterMessage.Reliability,
        NetMessageType.Damage => DamageMessage.Reliability,
        NetMessageType.Spawn => SpawnMessage.Reliability,
        NetMessageType.SpawnRequest => SpawnRequestMessage.Reliability,
        NetMessageType.DirectorTransition => DirectorTransitionMessage.Reliability,
        NetMessageType.Handshake => HandshakeMessage.Reliability,
        NetMessageType.AiState => AiStateMessage.Reliability,
        NetMessageType.AiFire => AiFireMessage.Reliability,
        NetMessageType.AiHit => AiHitMessage.Reliability,
        NetMessageType.WorldEvent => WorldEventMessage.Reliability,
        NetMessageType.ClockPing => ClockPingMessage.Reliability,
        NetMessageType.SessionAdvert => SessionAdvertMessage.Reliability,
        NetMessageType.ZeppelinState => ZeppelinStateMessage.Reliability,
        NetMessageType.AiSpawn => AiSpawnMessage.Reliability,
        NetMessageType.SurfaceVehicleState => SurfaceVehicleStateMessage.Reliability,
        NetMessageType.PositionalStart => PositionalStartMessage.Reliability,
        NetMessageType.SessionClosed => SessionClosedMessage.Reliability,
        NetMessageType.CoopFlow => CoopFlowMessage.Reliability,
        NetMessageType.CoopPick => CoopPickMessage.Reliability,
        NetMessageType.CoopSeatFit => CoopSeatFitMessage.Reliability,
        NetMessageType.DogfightOptions => DogfightOptionsMessage.Reliability,
        NetMessageType.DogfightRoster => DogfightRosterMessage.Reliability,
        NetMessageType.LobbyChat => LobbyChatMessage.Reliability,
        NetMessageType.BuildVersion => BuildVersionMessage.Reliability,
        NetMessageType.DestructibleHit => DestructibleHitMessage.Reliability,
        NetMessageType.CutsceneSkip => CutsceneSkipMessage.Reliability,
        NetMessageType.CoopWingman => CoopWingmanMessage.Reliability,
        NetMessageType.CoopFilm => CoopFilmMessage.Reliability,
        NetMessageType.StartGate => StartGateMessage.Reliability,
        NetMessageType.DeathNotice => DeathNoticeMessage.Reliability,
        NetMessageType.PlaneBuild => PlaneBuildMessage.Reliability,
        NetMessageType.LobbyPlaneRules => LobbyPlaneRulesMessage.Reliability,
        NetMessageType.CoopHangar => CoopHangarMessage.Reliability,
        NetMessageType.JoinPassword => JoinPasswordMessage.Reliability,
        NetMessageType.LobbyTeamAction => LobbyTeamActionMessage.Reliability,
        NetMessageType.LobbyTeams => LobbyTeamsMessage.Reliability,
        NetMessageType.FlagRequest => FlagRequestMessage.Reliability,
        NetMessageType.FlagTable => FlagTableMessage.Reliability,
        NetMessageType.SpawnAt => SpawnAtMessage.Reliability,
        NetMessageType.FlightChat => FlightChatMessage.Reliability,
        NetMessageType.RaceRun => RaceRunMessage.Reliability,
        NetMessageType.RaceState => RaceStateMessage.Reliability,
        NetMessageType.RaceStanding => RaceStandingMessage.Reliability,
        NetMessageType.RaceCall => RaceCallMessage.Reliability,
        NetMessageType.CoopPersist => CoopPersistMessage.Reliability,
        NetMessageType.RaceTouch => RaceTouchMessage.Reliability,
        NetMessageType.LobbyCourse => LobbyCourseMessage.Reliability,
        NetMessageType.ModSet => ModSetMessage.Reliability,
        NetMessageType.CoopCareer => CoopCareerMessage.Reliability,
        NetMessageType.PlaneDecal => PlaneDecalMessage.Reliability,
        NetMessageType.PlanePaint => PlanePaintMessage.Reliability,
        NetMessageType.PaintWanted => PaintWantedMessage.Reliability,
        NetMessageType.PaintOffer => PaintOfferMessage.Reliability,
        NetMessageType.PaintAsk => PaintAskMessage.Reliability,
        NetMessageType.PaintPart => PaintPartMessage.Reliability,
        NetMessageType.OrdnanceFire => OrdnanceFireMessage.Reliability,
        NetMessageType.RoundDown => RoundDownMessage.Reliability,
        NetMessageType.RoundHit => RoundHitMessage.Reliability,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "no such message type"),
    };

    /// <summary>Whether <paramref name="type"/> keeps the id the original used for the same
    /// event, rather than being one this remake minted.</summary>
    public static bool IsOriginalId(NetMessageType type) => (ushort)type <= OriginalIdCeiling;

    /// <summary>Reads the header only, which is all a receiver needs to route a buffer to the
    /// right deserialiser. False when the buffer does not hold a whole message.</summary>
    public static bool TryReadHeader(ReadOnlySpan<byte> from, out NetMessageType type, out int length)
    {
        var reader = new NetMessageReader(from);
        type = reader.Type;
        length = reader.Length;
        return reader.Valid;
    }
}
