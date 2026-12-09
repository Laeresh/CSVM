using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CSVM.Mech3;
using CSVM.Utils;

namespace CSVM.Spec;

/// <summary>
/// The part of a <see cref="SessionSpec"/> that holds the rules of a multiplayer or versus match
/// and where its network endpoints are. It holds co-op, the kill, time and lives limits, respawn,
/// the bot field, the lobby type and the race window. It also holds the host, join, shaping, port
/// and master server flags. Filled by <see cref="SessionSpec.Parse"/> through <see cref="Take"/>
/// and the resolve steps, then read-only. ⚠ Do not add a setter outside this type; a derived spec
/// shares this record by reference. A changed copy goes through a <c>With</c> method.
/// </summary>
public sealed record MatchSpec
{
    /// <summary>The <c>--vs-bot=</c> plane word that asks for Random, as an empty plane does.</summary>
    public const string RandomBotPlane = "random";

    // The raw --net-host value, split by ResolveJoins once the loop is done, so a bare port falls
    // back to --net-port-base in either order.
    private string? _netHostArg;

    // The two bot flags, joined by ResolveJoins so their order on the line does not matter.
    private List<VsBotEntry> _botEntries = new();
    private int _botCount;

    internal MatchSpec()
    {
    }

    /// <summary><c>--coop</c>: plain splitscreen free flight (no <see cref="ModeSpec.Versus"/>, no
    /// Instant Action) puts every human on <see cref="Flight.Weapons.AimAssist.PlayerTeam"/> instead
    /// of the per-pilot default. Plain flight's default stays FFA; this is the opt-in to co-op.
    /// Dropped with a warning when combined with <c>--vs</c>, whose FFA is explicit and outranks it.
    /// A campaign session resolves it true on its own and ignores the flag in silence. The flag asks
    /// for what a co-op campaign already is.</summary>
    public bool Coop { get; private set; }

    /// <summary>The co-op guests an authored mission's enemy aircraft are scaled for
    /// (<see cref="Flight.Hangar.Difficulty.CoopGuestFactor"/>). Set once the session's roster is
    /// known (<see cref="SessionSpec.WithCoopGuests"/>); 0 on every other flight, offline split-screen
    /// included, whose pilots already fly on half the screen.</summary>
    public int CoopGuests { get; private set; }

    /// <summary><c>--vs-kills=N</c>: the kill target that ends a match early. Default 5; 0
    /// disables the kill limit (the match then runs to the time limit alone).</summary>
    public int VsKills { get; private set; } = 5;

    /// <summary>Resolved. <c>--vs-kills=</c> was spelled out, so the flag beats a kill
    /// target a menu screen chose (<see cref="SessionSpec.FromMenu"/>).</summary>
    public bool VsKillsExplicit { get; private set; }

    /// <summary><c>--vs-time=minutes</c>: the match time limit, in MINUTES. Default 5; 0 disables
    /// the time limit (the match then runs to the kill target alone).</summary>
    public int VsTimeMinutes { get; private set; } = 5;

    /// <summary>Resolved. <c>--vs-time=</c> was spelled out, so the flag beats a time limit
    /// a menu screen chose (<see cref="SessionSpec.FromMenu"/>).</summary>
    public bool VsTimeExplicit { get; private set; }

    /// <summary><c>--vs-lives=N</c>: how many deaths a pilot has before it stays down for the rest
    /// of the match. Default 0, no limit.</summary>
    public int VsLives { get; private set; }

    /// <summary>Resolved. <c>--vs-lives=</c> was spelled out, so the flag beats a lobby's lives.</summary>
    public bool VsLivesExplicit { get; private set; }

    /// <summary>False under <c>--vs-no-respawn</c>: a downed pilot comes back only on its own press,
    /// the lobby's Auto Respawn unchecked. Default true.</summary>
    public bool VsAutoRespawn { get; private set; } = true;

    /// <summary>Resolved. <c>--vs-no-respawn</c> was spelled out, so the flag beats a lobby's box.</summary>
    public bool VsAutoRespawnExplicit { get; private set; }

    /// <summary>Resolved. The <c>--vs-bot=</c> entries, then <c>--vs-bots=N</c>'s defaults:
    /// bot seats a <c>--net-host</c> Dogfight or stunt race adds after its guests, a local one after
    /// its panes. Empty without <see cref="ModeSpec.Versus"/> or <see cref="ModeSpec.Stunt"/>,
    /// on a guest, and in a Capture the Flag or a Zeppelin vs Zeppelin with no <c>--net-host</c>.
    /// Cut to the seats the player count leaves.</summary>
    public IReadOnlyList<VsBotEntry> VsBots { get; private set; } = Array.Empty<VsBotEntry>();

    /// <summary>Resolved: the lobby type this session flies. Capture the Flag (<c>--ctf</c>) flies the
    /// flags for the lobby teams. Zeppelin vs Zeppelin (<c>--zvz</c>) flies the two hulls. Each needs
    /// <see cref="ModeSpec.Versus"/>, and Capture the Flag beats Zeppelin vs Zeppelin. Stunt Race
    /// comes only from the lobby (<see cref="SessionSpec.FromMenu"/>). Every other launch reads
    /// Deathmatch.</summary>
    public DogfightMissionType MissionType { get; private set; } = DogfightMissionType.Deathmatch;

    /// <summary><c>--ctf=home</c>: Capture the Flag with the host's option that an enemy flag scores
    /// only while the carrier's own flag stands at home.</summary>
    public bool FlagHomeToCapture { get; private set; }

    /// <summary>The stunt race's window in minutes. <see cref="SessionSpec.FromMenu"/> takes it off the
    /// Instant Action def's time row, or off the lobby's Time box for a Stunt Race. Every other launch
    /// keeps the <see cref="InstantActionDef.DefaultRaceWindowMinutes"/> default.</summary>
    public int StuntRaceMinutes { get; private set; } = InstantActionDef.DefaultRaceWindowMinutes;

    /// <summary><c>--net-host</c>, <c>--net-host=port</c> or <c>--net-host=address:port</c>: open
    /// a listen server on that port and fly this session as its host. Null when the flag is
    /// absent. A scripted smoke is what it is for; a player opens the same socket from the menu's
    /// multiplayer door. Split with <see cref="ParseHost"/>.</summary>
    public int? NetHostPort { get; private set; }

    /// <summary>Which interface <c>--net-host=</c> binds, every one of them unless its value
    /// named an address. ⚠ A scripted run names 127.0.0.1: a wildcard bind is what makes Windows
    /// put a firewall dialog on somebody's screen.</summary>
    public string NetHostBind { get; private set; } = "*";

    /// <summary><c>--net-join=address</c>, or <c>address:port</c>: join the match at that address
    /// and fly this session as a guest. Null when the flag is absent. Split with
    /// <see cref="ParseJoin"/>.</summary>
    public string? NetJoin { get; private set; }

    /// <summary><c>--net-shape=latency ms,jitter ms,loss %</c> or a soak cell's name: the command
    /// line's socket is shaped both ways at this end under these conditions
    /// (<see cref="Net.ShapedTransport"/>). Null when absent or unreadable.</summary>
    public Net.LoopbackConditions? NetShape { get; private set; }

    /// <summary><c>--net-port-base=N</c>: this process's game port, with the LAN discovery port one
    /// above it, in place of the shipped pair (<see cref="Net.NetPorts"/>). A bare
    /// <c>--net-host</c> or <c>--net-join</c> takes it too. Null when absent or out of range. The
    /// test runner hands every engine shard its own.</summary>
    public int? NetPortBase { get; private set; }

    /// <summary><c>--master-server=url</c>: the master server the menu's multiplayer door lists
    /// games on and joins by code through, beating the saved <c>netMasterServer</c> option. An
    /// empty or unreadable value is "" and turns the master server off. Null when absent.</summary>
    public string? MasterServer { get; private set; }

    /// <summary>The callsign the <paramref name="ordinal"/>th bot of a command line takes, counted
    /// from 1, when it names none and the pilot-name pool is empty or spent.</summary>
    public static string BotCallsign(int ordinal) =>
        "Bot " + ordinal.ToString(CultureInfo.InvariantCulture);

    /// <summary>Splits a <see cref="NetJoin"/> value into the address and the port to join. A
    /// value naming no port takes <paramref name="defaultPort"/>, the launcher's
    /// <see cref="Net.NetPorts.Game"/>. An IPv6 address is written in brackets, which is what
    /// tells its colons from the port's.</summary>
    public static Net.NetEndpoint ParseJoin(string value, int defaultPort = UI.Menu.NetPlayFeature.DefaultPort) =>
        Net.NetEndpoint.Parse(value, defaultPort);

    /// <summary>Splits a <see cref="NetHostPort"/> value: a bare port binds every interface, and
    /// an <c>address:port</c> binds that one address, by the same rules as
    /// <see cref="ParseJoin"/>. A value naming no usable port takes <paramref name="defaultPort"/>.
    /// </summary>
    public static (string Bind, int Port) ParseHost(string value, int defaultPort = UI.Menu.NetPlayFeature.DefaultPort)
    {
        string text = value ?? "";
        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int bare))
        {
            return ("*", bare is > 0 and < 65536 ? bare : defaultPort);
        }

        var (address, port) = ParseJoin(text, defaultPort);
        return (address.Length == 0 ? "*" : address, port);
    }

    /// <summary>A copy carrying a menu screen's rules, for <see cref="SessionSpec.FromMenu"/>. Each
    /// limit a spelled-out flag set keeps the flag's value; a null limit keeps this record's.
    /// A null <paramref name="raceMinutes"/> keeps this record's race window.</summary>
    internal MatchSpec WithMenu(DogfightMissionType type, bool flagHomeToCapture, IReadOnlyList<VsBotEntry> bots,
        int? vsKills, int? vsTimeMinutes, int? vsLives, bool? vsAutoRespawn, int? raceMinutes) =>
        this with
        {
            VsBots = bots,
            MissionType = type,
            FlagHomeToCapture = flagHomeToCapture,
            VsKills = VsKillsExplicit ? VsKills : vsKills ?? VsKills,
            VsTimeMinutes = VsTimeExplicit ? VsTimeMinutes : vsTimeMinutes ?? VsTimeMinutes,
            VsLives = VsLivesExplicit ? VsLives : vsLives ?? VsLives,
            VsAutoRespawn = VsAutoRespawnExplicit ? VsAutoRespawn : vsAutoRespawn ?? VsAutoRespawn,
            StuntRaceMinutes = raceMinutes ?? StuntRaceMinutes,
        };

    /// <summary>A copy flying co-op, for <see cref="SessionSpec.FromCampaign"/>; false for
    /// <see cref="SessionSpec.FromCareer"/>, whose sortie seats its own teams.</summary>
    internal MatchSpec WithCoop(bool coop = true) => this with { Coop = coop };

    /// <summary>A copy whose enemy aircraft take <paramref name="guests"/>' scale (<see cref="CoopGuests"/>).</summary>
    internal MatchSpec WithCoopGuests(int guests) => this with { CoopGuests = guests };

    /// <summary>A copy flying a Stunt Race over an authored course: no kill target and the race
    /// window as its clock. A spelled-out flag keeps either.</summary>
    internal MatchSpec WithStuntRace() =>
        this with
        {
            MissionType = DogfightMissionType.StuntRace,
            VsKills = VsKillsExplicit ? VsKills : 0,
            VsTimeMinutes = VsTimeExplicit ? VsTimeMinutes : StuntRaceMinutes,
        };

    /// <summary><c>--ctf=home</c>'s half of the flag. Its <c>--ctf</c> vote is a
    /// <see cref="ModeSpec"/> field, so <see cref="ModeSpec"/> claims the flag and Parse calls this.</summary>
    internal void TakeFlagHome() => FlagHomeToCapture = true;

    /// <summary>Claims <paramref name="arg"/> when it is one of this record's flags, and says so.
    /// Last occurrence wins, as in <see cref="SessionSpec.Parse"/>.</summary>
    internal bool Take(string arg, List<SessionSpec.Note> notes)
    {
        if (arg == "--coop") { Coop = true; }
        else if (arg.StartsWith("--vs-kills=")) { VsKills = int.Parse(arg["--vs-kills=".Length..]); VsKillsExplicit = true; }
        else if (arg.StartsWith("--vs-time=")) { VsTimeMinutes = int.Parse(arg["--vs-time=".Length..]); VsTimeExplicit = true; }
        else if (arg.StartsWith("--vs-lives=")) { VsLives = Math.Max(0, int.Parse(arg["--vs-lives=".Length..])); VsLivesExplicit = true; }
        else if (arg == "--vs-no-respawn") { VsAutoRespawn = false; VsAutoRespawnExplicit = true; }
        else if (arg.StartsWith("--vs-bots=")) { _botCount = ParseBotCount(arg["--vs-bots=".Length..], notes); }
        else if (arg.StartsWith("--vs-bot=")) { _botEntries = ParseBots(arg["--vs-bot=".Length..], notes); }
        else if (arg == "--net-host") { _netHostArg = ""; }
        else if (arg.StartsWith("--net-host=")) { _netHostArg = arg["--net-host=".Length..]; }
        else if (arg.StartsWith("--net-join=")) { NetJoin = arg["--net-join=".Length..]; }
        else if (arg.StartsWith("--net-shape="))
        {
            string value = arg["--net-shape=".Length..];
            if (Net.ShapedTransport.TryParse(value, out var shape))
            {
                NetShape = shape;
            }
            else
            {
                NetShape = null;
                notes.Add(new SessionSpec.Note("core", $"--net-shape: '{value}' is not latency ms,jitter ms,loss % or a soak cell ({string.Join(", ", Net.ShapedTransport.CellNames)}), the link is not shaped"));
            }
        }
        else if (arg.StartsWith("--master-server="))
        {
            string value = arg["--master-server=".Length..];
            MasterServer = MasterAddress.Parse(value) != null ? value : "";
            if (value.Length > 0 && MasterServer.Length == 0)
            {
                notes.Add(new SessionSpec.Note("core", $"--master-server: '{value}' is not an http or https address, the master server is off"));
            }
        }
        else if (arg.StartsWith("--net-port-base="))
        {
            string value = arg["--net-port-base=".Length..];
            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int netBase) && Net.NetPorts.IsBase(netBase))
            {
                NetPortBase = netBase;
            }
            else
            {
                notes.Add(new SessionSpec.Note("core", $"--net-port-base: '{value}' is not a port base in [{Net.NetPorts.MinBase}, {Net.NetPorts.MaxBase}], the shipped ports stand"));
            }
        }
        else
        {
            return false;
        }

        return true;
    }

    /// <summary>The joins <see cref="SessionSpec.Parse"/> makes once its loop is done. The
    /// <c>--net-host</c> value is split against <c>--net-port-base</c>, the shaping note is made,
    /// and the bot field is built from both bot flags.</summary>
    internal void ResolveJoins(List<SessionSpec.Note> notes)
    {
        if (_netHostArg != null)
        {
            var h = ParseHost(_netHostArg, NetPortBase ?? UI.Menu.NetPlayFeature.DefaultPort);
            NetHostBind = h.Bind;
            NetHostPort = h.Port;
        }

        if (NetShape != null && _netHostArg == null && NetJoin == null)
        {
            notes.Add(new SessionSpec.Note("core", "--net-shape does nothing without --net-join or --net-host, ignoring it"));
        }

        VsBots = BotField(_botEntries, _botCount);
    }

    /// <summary>The lobby type and co-op settled against the arbitrated mode, where
    /// <see cref="SessionSpec.Parse"/>'s resolution reached them. The mode is
    /// <paramref name="versus"/>, <see cref="ModeSpec.Versus"/>. The votes are
    /// <paramref name="ctfVote"/> and <paramref name="zvzVote"/>, <c>--ctf</c>'s and <c>--zvz</c>'s.
    /// The last, <paramref name="campaign"/>, says a campaign profile was named.</summary>
    internal void ResolveRules(List<SessionSpec.Note> notes, bool versus, bool ctfVote, bool zvzVote, bool campaign)
    {
        // --vs's FFA is explicit and outranks --coop; the deathmatch is the point of the mode.
        if (Coop && versus)
        {
            notes.Add(new SessionSpec.Note("core", "--coop has no effect with --vs (its FFA is explicit); ignoring --coop"));
            Coop = false;
        }

        bool ctf = ctfVote;
        if (ctf && !versus)
        {
            notes.Add(new SessionSpec.Note("core", "--ctf is a Dogfight mode; ignoring it without --vs"));
            ctf = false;
            FlagHomeToCapture = false;
        }

        bool zvz = zvzVote;
        if (zvz && (!versus || ctf))
        {
            notes.Add(new SessionSpec.Note("core", "--zvz is a Dogfight mode of its own; ignoring it without --vs or beside --ctf"));
            zvz = false;
        }

        MissionType = ctf ? DogfightMissionType.CaptureTheFlag
            : zvz ? DogfightMissionType.ZeppelinVsZeppelin
            : DogfightMissionType.Deathmatch;

        // A campaign sortie is co-op by construction: the authored AI teams assume one player side.
        // Silent, not warned, --coop asks for exactly this. !versus so the rule above still holds.
        if (campaign && !versus)
        {
            Coop = true;
        }
    }

    /// <summary>The bot flags' scope, each refusal named and the flags dropped, as <c>--ctf</c>'s is.
    /// A bot is a seat the host's roster carries, so a guest never seats one; a local match seats them
    /// in its own. The field is cut to the seats <paramref name="players"/>, this machine's own pilots,
    /// leave; guests can cut it again. <paramref name="versus"/> and <paramref name="stunt"/> are the
    /// arbitrated mode's.</summary>
    internal void ResolveBots(List<SessionSpec.Note> notes, bool versus, bool stunt, int players)
    {
        if (VsBots.Count == 0)
        {
            return;
        }

        string? refusal = !versus && !stunt ? "a Dogfight or a stunt race seats bots; ignoring them without --vs or --stunt"
            : NetJoin != null ? "a guest flies the host's roster, whose bots the host seats; ignoring them"
            : MissionType == DogfightMissionType.CaptureTheFlag && NetHostPort == null ? "Capture the Flag runs its flags over the wire alone, so it seats bots only beside --net-host; ignoring them"
            : MissionType == DogfightMissionType.ZeppelinVsZeppelin && NetHostPort == null ? "Zeppelin vs Zeppelin runs over the wire alone, so it seats bots only beside --net-host; ignoring them"
            : null;
        if (refusal != null)
        {
            notes.Add(new SessionSpec.Note("core", $"--vs-bot/--vs-bots: {refusal}"));
            VsBots = Array.Empty<VsBotEntry>();
            return;
        }

        int room = Net.NetSeats.MaxPlayers - players;
        if (VsBots.Count > room)
        {
            notes.Add(new SessionSpec.Note("core", $"--vs-bot/--vs-bots: {VsBots.Count} bots and {players} pilot(s) here pass the {Net.NetSeats.MaxPlayers}-seat field; seating the first {room}"));
            VsBots = VsBots.Take(room).ToArray();
        }
    }

    // --vs-bots=N's count. A word that is no count, or a negative one, adds none and says so.
    private static int ParseBotCount(string value, List<SessionSpec.Note> notes)
    {
        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int count) && count >= 0)
        {
            return count;
        }

        notes.Add(new SessionSpec.Note("core", $"--vs-bots: '{value}' is not a count of bots, adding none"));
        return 0;
    }

    // --vs-bot='s comma list, each entry <plane>[:skill=<tier>][:team=<n>][:name=<callsign>]. A part
    // this cannot read keeps its default and is named, the rule --difficulty= follows: a typo must
    // not quietly change who the bot is. An empty plane or `random` is Random, the host's to draw.
    // The plane is checked at seating (BotSeats.Resolve), since plane mods register after the parse.
    private static List<VsBotEntry> ParseBots(string value, List<SessionSpec.Note> notes)
    {
        var bots = new List<VsBotEntry>();
        foreach (var token in value.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var segments = token.Split(':');
            string? plane = segments[0].Trim() is { Length: > 0 } named
                && !named.Equals(RandomBotPlane, StringComparison.OrdinalIgnoreCase) ? named : null;
            var skill = Net.NetBotSkill.Veteran;
            int team = 0;
            string callsign = "";
            for (int si = 1; si < segments.Length; si++)
            {
                string part = segments[si];
                if (part.StartsWith("skill=", StringComparison.Ordinal))
                {
                    if (Flight.Hangar.Difficulty.Parse(part["skill=".Length..]) is { } tier)
                        skill = (Net.NetBotSkill)tier;
                    else
                        notes.Add(new SessionSpec.Note("core", $"--vs-bot: '{part}' is not novice, veteran or ace, the bot flies veteran"));
                }
                else if (part.StartsWith("team=", StringComparison.Ordinal))
                {
                    if (int.TryParse(part["team=".Length..], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)
                        && n >= 0 && n <= Net.NetTeamBook.MaxTeams)
                        team = n;
                    else
                        notes.Add(new SessionSpec.Note("core", $"--vs-bot: '{part}' is no lobby team from 0 to {Net.NetTeamBook.MaxTeams}, the bot flies on none"));
                }
                else if (part.StartsWith("name=", StringComparison.Ordinal))
                {
                    callsign = part["name=".Length..].Trim();
                }
                else if (part.Length > 0)
                {
                    notes.Add(new SessionSpec.Note("core", $"--vs-bot: '{part}' is not skill=, team= or name=, ignoring it"));
                }
            }

            bots.Add(new VsBotEntry(plane, skill, team, callsign));
        }

        return bots;
    }

    // The named entries, then the count's defaults: a Random plane, veteran, no team, and a callsign
    // the host draws once it knows the people's names.
    private static VsBotEntry[] BotField(List<VsBotEntry> entries, int count)
    {
        var field = new VsBotEntry[entries.Count + count];
        for (int i = 0; i < field.Length; i++)
        {
            field[i] = i < entries.Count ? entries[i] : new VsBotEntry(null, Net.NetBotSkill.Veteran, 0, "");
        }

        return field;
    }
}
