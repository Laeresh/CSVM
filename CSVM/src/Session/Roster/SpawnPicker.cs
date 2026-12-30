using System.Collections.Generic;
using System.Linq;
using CSVM.Flight.Modes;
using CSVM.Mech3.Files;
using CSVM.Mech3.Scene;
using CSVM.Spec;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.Roster;

/// <summary>Picks each player's flight spawn against a <see cref="SessionSpec"/>: the shared
/// spawn-list index (<c>--spawn=</c> or a random pick), the per-player point from that list or
/// objectives.json's PLAYER_INIT, and the <c>--spawn-at=</c>/<c>--pos=</c> debug override.
/// Constructed once per session. As an <see cref="IFlightStarts"/> it is the plain whole-field
/// answer: every pilot simply takes the next entry in the list.</summary>
public sealed class SpawnPicker : IFlightStarts
{
    /// <summary>An active Instant Action mission's own scenario.
    /// <c>BuildFlightRigs</c> already draws <see cref="ChooseSpawn"/>'s spawn LIST from it.
    /// This only keeps <see cref="LogSpawn"/>'s printed tag truthful about which list that was,
    /// rather than the stale <c>_spec.World.Scenario</c>. Null outside one.</summary>
    public string? ScenarioOverride;

    /// <summary>Set by <c>GameSession</c> before the first <see cref="ChooseSpawn"/> call when an
    /// intro cutscene already owns the session: the intro's own progression can test the
    /// player's pose against the authored spawn it expects them to still be at, so applying
    /// <c>--pos=</c> there and then can leave that test permanently unsatisfied and the intro never
    /// hands off. Withheld here, not dropped: <see cref="TakeDeferredOverride"/> hands it back once
    /// the cutscene lets go (docs/cli.md's <c>--pos=</c> entry).</summary>
    public bool WithholdOverrideForCutscene;


    // Splitscreen: fan the players out abreast so they don't spawn inside each other.
    private const float SpawnAbreast = 60f;

    private readonly SessionSpec _spec;

    // Set when ChooseSpawn withholds _spec.Placement.SpawnAt under WithholdOverrideForCutscene, so
    // TakeDeferredOverride knows there is a placement still owed once the cutscene hands off.
    private bool _overrideWithheld;

    public SpawnPicker(SessionSpec spec)
    {
        _spec = spec;
    }

    /// <summary>Whether <see cref="LoadSpawnList"/> answered with a multiplayer mission's
    /// <c>net.zrd</c> table, or the empty stage's own table in its place, rather than with an
    /// <c>ia.json</c> scenario list. It changes the logged tag and <see cref="StartState"/>, which
    /// then opens on the original's own multiplayer throttle and speed
    /// (docs/formats/net-spawns.md).</summary>
    public bool NetSpawns { get; private set; }

    /// <summary>Each seat's lobby team, 0 for none, set before <see cref="LoadSpawnList"/> by a
    /// team Dogfight. With any team on it the list is the whole <c>net.zrd</c> table and every
    /// seat walks its team's block (<see cref="PlanTeams"/>). Null flies the free-for-all block.
    /// </summary>
    public IReadOnlyList<int>? SeatTeams { get; set; }

    /// <summary>Each seat's opening entry in a team match's whole table, null otherwise.</summary>
    public int[]? SeatEntries { get; private set; }

    /// <summary>The table block each seat comes back within in a team match, null otherwise.
    /// </summary>
    public (int Start, int Count)[]? SeatBlocks { get; private set; }

    private bool Teamed => SeatTeams != null && SeatTeams.Any(t => t > 0);

    // What a log line names the launch and its multiplayer table by. The empty stage has neither a
    // chapter nor a net.zrd, so naming them there would point a reader at data the run never read.
    private string Where => _spec.World.EmptyStage ? "stage=empty" : $"{_spec.World.Chapter}/{_spec.World.Mission}";

    private string NetTable => _spec.World.EmptyStage ? "spawn ring" : "net.zrd";

    /// <summary>The one spawn list the session walks: the mission's <c>ia.json</c> entries for
    /// <paramref name="scenario"/>, else a Dogfight launch's <c>net.zrd</c> free-for-all block. With
    /// neither it is null, which leaves <see cref="ChooseSpawn"/> on PLAYER_INIT. A team match takes the
    /// whole table. The empty stage walks <see cref="EmptyStage.SpawnRing"/>, or for a team match
    /// <see cref="EmptyStage.SpawnTable"/>. Sets <see cref="NetSpawns"/>, so call it once per launch.</summary>
    public List<SpawnPoint>? LoadSpawnList(ZrdrSet missionZrdr, string scenario)
    {
        SeatEntries = null;
        SeatBlocks = null;
        NetSpawns = false;
        // The empty stage has no mission, so there is nothing to read. A flight takes the --pos
        // override placed over the grid origin; a Dogfight walks the stage's own table.
        if (_spec.World.EmptyStage)
        {
            if (!_spec.Kind.Versus)
                return null;
            NetSpawns = true;
            var stage = Teamed ? EmptyStage.SpawnTable : EmptyStage.SpawnRing;
            return stage.Select(s => new SpawnPoint(s.Position, s.HeadingDeg)).ToList();
        }
        var ia = SpawnPoints.LoadIa(missionZrdr, scenario);
        if (ia is { Count: > 0 })
            return ia;
        // Dogfight on a multiplayer map: an MP mission ships no ia.json, and its own table is
        // what the original opens a deathmatch on. ⚠ Only this mode may read it; every campaign
        // mission ships a placeholder table the original never looks at.
        var table = !_spec.Kind.Versus ? null
            : Teamed ? SpawnPoints.LoadNetTable(missionZrdr)
            : SpawnPoints.LoadNetFreeForAll(missionZrdr);
        if (table is not { Count: > 0 } net)
            return ia;
        NetSpawns = true;
        return net;
    }

    /// <summary>A team match's opening entries and respawn blocks over the whole table
    /// <see cref="LoadSpawnList"/> answered, from <paramref name="spawnBase"/>. A no-op outside
    /// one, which leaves every seat on the plain walk.</summary>
    public void PlanTeams(IReadOnlyList<SpawnPoint>? spawns, int spawnBase)
    {
        if (!NetSpawns || !Teamed || spawns is not { Count: > 0 })
            return;
        (SeatEntries, SeatBlocks) = SpawnPoints.TeamBlocks(spawns.Count, SeatTeams!, spawnBase);
        Log.Info("flight", $"{NetTable}: team match over {spawns.Count} entries, openings {string.Join(",", SeatEntries)}");
    }

    /// <summary>The spawn index player 1 starts from: --spawn=N if given, else a random pick per
    /// launch like the original. Each further player takes the next index in list order (wrapping),
    /// so splitscreen players never share a spawn point.
    /// ⚠ The random draw is <c>Rng.Stream(Rng.Spawn)</c>, keep its position relative to the
    /// session's other RNG draws; reordering moves pinned --det goldens.</summary>
    public int ChooseSpawnBase(IReadOnlyList<SpawnPoint>? spawns)
    {
        if (spawns == null || spawns.Count == 0)
            return 0;
        return _spec.Placement.SpawnIndex >= 0
            ? Mathf.Clamp(_spec.Placement.SpawnIndex, 0, spawns.Count - 1)
            : (int)(Rng.Stream(Rng.Spawn).Randi() % (uint)spawns.Count);
    }

    /// <summary>The whole field, the plain way: each player picked independently, in ascending
    /// order, so P1 takes <paramref name="spawnBase"/> and everyone else the next list entry
    /// (wrapping). No player's start depends on another's, so the loop is the whole
    /// implementation.</summary>
    public IReadOnlyList<FlightStart> ChooseStarts(IReadOnlyList<SpawnPoint>? spawns,
        ZrdrSet missionZrdr, int spawnBase, int playerCount)
    {
        var (throttle, speed) = StartState(spawns, missionZrdr);
        var starts = new FlightStart[playerCount];
        for (int pi = 0; pi < playerCount; pi++)
        {
            // The log tag names the pane in splitscreen and is empty when flying alone.
            string tag = playerCount > 1 ? $"P{pi + 1} " : "";
            var (pos, lookAt) = ChooseSpawn(spawns, missionZrdr, spawnBase, pi, tag);
            starts[pi] = new FlightStart(pos, lookAt, throttle, speed);
        }
        return starts;
    }

    /// <summary>The throttle and speed every pilot in this mission starts on, out of the mission's
    /// own PLAYER_INIT (docs/formats/spawns.md). ⚠ Whole-field like <see cref="ChooseStarts"/>:
    /// the record is one per mission, so never make this per-player, that invites a per-player
    /// answer the original does not have. <see cref="StartGrid"/> calls it rather than
    /// restating it.</summary>
    public (float ThrottleFrac, float SpeedMps) StartState(IReadOnlyList<SpawnPoint>? spawns,
        ZrdrSet missionZrdr)
    {
        // A multiplayer opening spawn reads neither field of the record: the original hands its
        // own constants to the same placement call every other mode reaches through PLAYER_INIT.
        if (NetSpawns)
        {
            Log.Info("flight", $"start [{Where} {NetTable}] throttle={SpawnPoints.MultiplayerThrottleFrac:0.00} speed={SpawnPoints.MultiplayerSpeedMps:0.#}m/s ({SpawnPoints.MultiplayerSpeedMps * 2.2369363f:0}mph)");
            return (SpawnPoints.MultiplayerThrottleFrac, SpawnPoints.MultiplayerSpeedMps);
        }

        // A present ia.json spawn list is what makes this an instant-action launch, the same test
        // ChooseSpawn already selects the position source on.
        bool instantAction = spawns is { Count: > 0 };
        if (SpawnPoints.LoadPlayerInit(missionZrdr) is not { } init)
        {
            // Silent with no mission to read (a lab, a headless test): that is not a data problem.
            // A mission that HAS a zrdr and still has no record is, so that one says so.
            if (missionZrdr.Exists)
                Log.Warn("flight", $"no PLAYER_INIT for {_spec.World.Chapter}/{_spec.World.Mission}, starting on the shipped-majority throttle/speed");
            return (instantAction ? SpawnPoints.InstantActionThrottleFrac : SpawnPoints.DefaultThrottleFrac,
                SpawnPoints.DefaultSpeedMps);
        }
        float throttle = instantAction ? SpawnPoints.InstantActionThrottleFrac : init.ThrottleFrac;
        Log.Info("flight", $"start [{_spec.World.Chapter}/{_spec.World.Mission}] throttle={throttle:0.00} speed={init.SpeedMps:0.#}m/s ({init.SpeedMps * 2.2369363f:0}mph)");
        return (throttle, init.SpeedMps);
    }

    /// <summary>Picks one player's flight spawn: a world position + a look-at point one unit
    /// ahead along the spawn heading. Instant-action missions (IA1) draw from ia.json's scenario
    /// spawn list at <paramref name="spawnBase"/> + the player index (wrapping). Story missions
    /// (M0x, no ia.json) fall back to objectives.json PLAYER_INIT. A fixed C1 spawn is the last
    /// resort if neither is present.</summary>
    public (Vector3 pos, Vector3 lookAt) ChooseSpawn(IReadOnlyList<SpawnPoint>? spawns,
        ZrdrSet missionZrdr, int spawnBase, int playerIndex, string tag)
    {
        // ⚠ Tested BEFORE the spawn list, that order is why --pos beats it, and StartGrid
        // inherits the override for free by delegating here rather than reimplementing it.
        // Bypasses the list entirely: a scripted run starts short of a target, no maneuvering.
        if (_spec.Placement.SpawnAt is { } at)
        {
            if (WithholdOverrideForCutscene)
            {
                // Spawning here would move the player off the authored point the intro owning
                // the session is staged against; fall through to that authored spawn and hand
                // the override to GameSession for TakeDeferredOverride once it lets go.
                _overrideWithheld = true;
                Log.Info("flight", $"spawn [{tag}override] withheld: an intro cutscene owns the session, applying at the handoff instead");
            }
            else
            {
                return ResolveOverride(at, playerIndex, tag);
            }
        }

        if (spawns is { Count: > 0 })
        {
            int i = SeatEntries is { } entries && playerIndex < entries.Length
                ? entries[playerIndex]
                : (spawnBase + playerIndex) % spawns.Count;
            string list = NetSpawns ? NetTable : ScenarioOverride ?? _spec.World.Scenario;
            return LogSpawn($"{tag}{list} #{i} of {spawns.Count}", spawns[i]);
        }
        // No instant-action spawns (only IA1 folders have ia.json), use the story-mission
        // spawn from objectives.json PLAYER_INIT (position + heading; StartState takes the rest).
        if (SpawnPoints.LoadPlayerInit(missionZrdr) is { } init)
            return LogSpawn("PLAYER_INIT", init.Spawn);

        Log.Warn("flight", $"no ia.json / PLAYER_INIT spawn for {_spec.World.Chapter}/{_spec.World.Mission}, using fallback spawn");
        return (new Vector3(-6200, 500, -3300), new Vector3(-5700, 350, -6300));
    }

    /// <summary>The <c>--pos=</c> placement <see cref="ChooseSpawn"/> withheld under
    /// <see cref="WithholdOverrideForCutscene"/>, fanned out for <paramref name="playerIndex"/>
    /// the same way an unwithheld override always is, or null when nothing was withheld (no
    /// <c>--pos=</c> was given, or the cutscene never owned the session at spawn time). Read once
    /// per player at the handoff; <see cref="ClearDeferredOverride"/> retires the record once every
    /// rig has taken it.</summary>
    public (Vector3 pos, Vector3 lookAt)? TakeDeferredOverride(int playerIndex, string tag) =>
        _overrideWithheld && _spec.Placement.SpawnAt is { } at ? ResolveOverride(at, playerIndex, tag) : null;

    /// <summary>Clears the record <see cref="TakeDeferredOverride"/> reads, once the cutscene's
    /// handoff has placed every rig it applies to. A no-op when nothing was withheld.</summary>
    public void ClearDeferredOverride() => _overrideWithheld = false;

    // The --pos= placement, fanned SpawnAbreast apart per player index and logged: the one
    // computation both the immediate path and the deferred (post-handoff) path in ChooseSpawn use.
    private (Vector3 pos, Vector3 lookAt) ResolveOverride(Vector3 at, int playerIndex, string tag)
    {
        var dir = _spec.Placement.SpawnDir ?? Vector3.Forward;
        if (dir.LengthSquared() < 1e-6f)
            dir = Vector3.Forward;
        dir = dir.Normalized();
        // Splitscreen: fan the players out abreast so they don't spawn inside each other.
        at += dir.Cross(Vector3.Up).Normalized() * (playerIndex * SpawnAbreast);
        Log.Info("flight", $"spawn [{tag}override] pos=({at.X:0},{at.Y:0},{at.Z:0}) dir=({dir.X:0.000},{dir.Y:0.000},{dir.Z:0.000})");
        return (at, at + dir);
    }

    // Turns a spawn (position + heading) into a (position, look-at) pair, the nose
    // (-Z) rotated by the heading (yaw about up), and logs it for cross-checking the data.
    private (Vector3 pos, Vector3 lookAt) LogSpawn(string label, SpawnPoint s)
    {
        Log.Info("flight", $"spawn [{Where} {label}] pos=({s.Position.X:0},{s.Position.Y:0},{s.Position.Z:0}) heading={s.HeadingDeg:0}°");
        return (s.Position, s.Position + s.Forward);
    }
}
