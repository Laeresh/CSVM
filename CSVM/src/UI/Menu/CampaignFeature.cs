using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Extraction;
using CSVM.Flight.Hangar;
using CSVM.Flight.Weapons;
using CSVM.Mech3.Files;
using CSVM.Session.Campaign;
using CSVM.Utils;

namespace CSVM.UI.Menu;

/// <summary>
/// The campaign as a shared feature: the profile store, the seated profile and the roster
/// operations in the original's own words. It holds the mission after the cabin (the
/// <c>cm_sequence</c> entry, the briefing and its reveal) and the flight check's picks. It holds the
/// sortie's humans, the wallet the hangar prices against and the launch as one
/// <see cref="CampaignMissionExit"/>. Engine-free and presentation-neutral: Original reads every
/// board's content from here. Every write into the profile store goes through an operation below,
/// so what each write leaves is this class's contract. The screen stack, the cursor, the refusal
/// line and the dialog over a screen are a presentation's own.
/// </summary>
public sealed class CampaignFeature : IMenuFeature
{
    /// <summary>The roster's capacity: the original's profile block is 24 slots
    /// (docs/formats/campaign-screens.md), which is the number langui 202 states when it refuses a
    /// new player.</summary>
    public const int MaxProfiles = 24;

    /// <summary>The longest player name: the original's roster is 24 slots of 33 bytes, a
    /// 32-character name plus its terminator (docs/formats/campaign-screens.md).</summary>
    public const int MaxNameLength = 32;

    // The two missions on which FLIGHTCHECK.SCRIPT bars the PILOT's CHANGE PLANE outright, as
    // 1-based ordinals (docs/formats/campaign-screens.md, "Plane change"): the two missions whose
    // reward-table entry is ungated, which the screen grants on entry through uiData 2021.
    private const int FirstGrantOrdinal = 13;
    private const int SecondGrantOrdinal = 17;

    // A remake-only rule (docs/formats/campaign-screens.md, "Plane change"): the second grant
    // mission's pilot may fly any owned autogyro. Airframe 0, pautogyro, is the only one there is.
    // A mod plane carries its stock parent.
    private const int AutogyroOrdinal = SecondGrantOrdinal;
    private const int AutogyroAirframe = 0;

    // The owned-plane count both CHANGE PLANE buttons need, uiData 2018 against the script's own
    // floor (docs/formats/campaign-screens.md, "Plane change").
    private const int ChangePlaneFloor = 3;

    // A guest's list is the host's hangar and the stock Devastator, with no wingman's plane, so a
    // second entry is already a choice. The script's floor of three counts the wingman's plane in.
    private const int GuestChangePlaneFloor = 2;

    // The campaign's first aeroplane, which every host's hangar holds from its first mission.
    private const int GuestStarterAirframe = CoopPlanePool.StockAirframe;

    private readonly Func<int, string> _nodeOfAirframe;

    // Each hangar plane's build as the wire carries it, by name, and the profile they were read for.
    // ⚠ Do not drop the cache. A co-op host's board asks for every plane's build each frame, and
    // the build store re-reads its file on every load. A hangar visit replaces the profile instance.
    private readonly Dictionary<string, Net.NetPlaneBuild?> _hangarBuilds = new();

    // Each guest plane's build as a def, by place. Read from the hangar words _guestBuildsFor names.
    private readonly Dictionary<int, CustomPlaneDef?> _guestBuilds = new();

    private CampaignProfileDef? _hangarBuildsFor;
    private IReadOnlyList<Net.CoopHangarMessage>? _guestBuildsFor;

    // A co-op host's network guests' own picks, in seat order after this machine's seats, and every
    // seat's plane as the host last settled them.
    private int[] _remotePicks = Array.Empty<int>();
    private int[] _seatPlanes = Array.Empty<int>();

    // A co-op guest's seat on the wire, the host's hangar as its words last named it, and the stock
    // Devastator its list ends on.
    private int _guestSlot;
    private IReadOnlyList<Net.CoopHangarMessage> _guestHangar = Array.Empty<Net.CoopHangarMessage>();
    private OwnedPlane? _guestStock;

    // The stock Devastator the wingman flies when every hangar plane is held. Session-scoped.
    private OwnedPlane? _stockWingman;

    // The debrief a co-op host's guests are shown: the mission it is on and the host's result.
    private int _debriefSeq;
    private bool _debriefWon;
    private int _debriefObjectives;
    private int _debriefCash;

    // The sequence entry read for MissionSeq, and which sequence that was; -2 is "not read for
    // any", which no MissionSeq ever is, since the cabin's own default is -1.
    private CampaignMission? _mission;
    private int _missionSeq = -2;
    private CampaignBriefing? _briefing;
    private int _briefingSeq = -2;

    /// <summary>A feature labelling from <paramref name="strings"/> and resolving an airframe id
    /// to its planes.zbd node through <paramref name="nodeOfAirframe"/>, which is what a launch
    /// seat carries. <paramref name="chapterCinema"/> is the film a cabin door plays before it
    /// opens and <paramref name="closingCinema"/> the film a finished mission's scrapbook door
    /// plays; null (every off-engine caller) means that door plays none.</summary>
    public CampaignFeature(
        UiStrings strings, Func<int, string> nodeOfAirframe,
        ChapterCinema? chapterCinema = null, ClosingCinema? closingCinema = null)
    {
        Strings = strings ?? throw new ArgumentNullException(nameof(strings));
        _nodeOfAirframe = nodeOfAirframe ?? throw new ArgumentNullException(nameof(nodeOfAirframe));
        ChapterCinema = chapterCinema;
        ClosingCinema = closingCinema;
        Field = new CampaignFlightField(this);
        Roster = Array.Empty<string>();
    }

    /// <summary>The langui table every label here is read from.</summary>
    public UiStrings Strings { get; }

    /// <summary>The plane mods an owned plane's mod id resolves against; null reads
    /// <see cref="ModPlanes.Current"/> at each use, which is what the game wants.</summary>
    public ModPlanes? Mods { get; init; }

    /// <summary><see cref="Mods"/>, else <see cref="ModPlanes.Current"/>.</summary>
    public ModPlanes ModSet => Mods ?? ModPlanes.Current;

    /// <summary>What the original's four menu cheats have switched on. One store for both
    /// presentations, and the only place any of them is read from.</summary>
    public CampaignCheats Cheats { get; } = new();

    /// <summary>The chapter cinema every cabin door runs its handoff through, or null when the
    /// caller has none and a cabin door simply opens the cabin. One instance serves both
    /// presentations, and its latch is what stops a film replaying (<c>Launch/ProcessMenu.cs</c>).
    /// </summary>
    public ChapterCinema? ChapterCinema { get; }

    /// <summary>The closing cinema a flown mission's scrapbook door runs its handoff through. It is
    /// null when the caller has none, and that door then simply opens the book. One instance
    /// serves the process (<c>Launch/ProcessMenu.cs</c>), and the flown mission's own result
    /// is what decides whether it plays.</summary>
    public ClosingCinema? ClosingCinema { get; }

    /// <summary>Whether a campaign is open: a store was handed in by <see cref="Open"/>, or a co-op
    /// guest's was opened by <see cref="OpenGuest"/>, and <see cref="Discard"/> has not ended it.
    /// </summary>
    public bool IsOpen => Store != null || IsGuest;

    /// <summary>Whether this is a co-op guest's campaign, a profile that lives only in memory over
    /// no store. Every write below it is a no-op, and no save of this machine is touched.
    /// </summary>
    public bool IsGuest { get; private set; }

    /// <summary>Whether this co-op guest is Ready, as the network door last had it. A presentation
    /// copies it here so the flight check can name its own last button from the feature alone.
    /// </summary>
    public bool GuestReady { get; set; }

    /// <summary>Whether a flown mission's book is showing as the debrief, which a co-op host names
    /// to its guests with its result (<see cref="OpenDebrief"/>, <see cref="CloseDebrief"/>).</summary>
    public bool Debriefing { get; private set; }

    /// <summary>The profile store the open campaign creates, reads and deletes through, or null
    /// when none is open.</summary>
    public CampaignProfileStore? Store { get; private set; }

    /// <summary>The hangar's build store (<c>user://Planes/</c>), or null when the caller has none:
    /// every owned plane then reads as its airframe's stock fit and nothing can be exported.</summary>
    public CustomPlaneStore? Planes { get; private set; }

    /// <summary>The stock-loadout table, or null when the caller has none.</summary>
    public StockLoadouts? Stock { get; private set; }

    /// <summary>The folder <c>extracted/</c> sits in, or null when the caller has none; the
    /// mission entry and the briefing then read as absent.</summary>
    public string? DataRoot { get; private set; }

    /// <summary>The launch's game data the briefing and the flight check read their models from,
    /// empty unless the menu sets it.</summary>
    public Spec.GameData Data { get; init; } = Spec.GameData.Empty;

    /// <summary>Every stored profile's name, sorted, re-read by <see cref="RefreshRoster"/> and by
    /// every operation that creates or deletes one.</summary>
    public IReadOnlyList<string> Roster { get; private set; }

    /// <summary>The name of the profile last seated, or "" when the store has never recorded one
    /// or none is open. A name whose profile is gone still reads back; resolve it against
    /// <see cref="Roster"/>.</summary>
    public string LastPlayed => Store?.LastPlayed ?? string.Empty;

    /// <summary>The profile the player seated, or null while nobody is.</summary>
    public CampaignProfileDef? Profile { get; private set; }

    /// <summary>The <c>cm_sequence.zrd</c> index (0..23) of the mission the briefing, flight check
    /// and ammo screens are about; -1 until the cabin names one.</summary>
    public int MissionSeq { get; private set; } = -1;

    /// <summary>Whose aircraft the ammo screen edits: 0 the pilot's, 1 the wingman's.</summary>
    public int AmmoSlot { get; private set; }

    /// <summary>Which crew slot the plane selection opens focused on, 0 the pilot's and 1 the
    /// wingman's, the original's <c>@globals@ZQ</c> of -1 and -2.</summary>
    public int PlaneSlot { get; private set; }

    /// <summary>How many times the book has been opened through <see cref="EnterScrapbook"/>. A
    /// presentation watches this rather than <see cref="MissionSeq"/> alone, so reopening the book
    /// on the mission it is already browsing still lands on that mission's spread 1, which is what
    /// the original's <c>uiData</c> 2405 mode 1 does however the book is reached.</summary>
    public int ScrapbookEntry { get; private set; }

    /// <summary>The scrap a zoom view is open on: the <c>SCRAPBOOK.CSV</c> mission slot, spread and
    /// item. Null until <see cref="SetScrapbookZoom"/> is called.</summary>
    public (int Mission, int Spread, int Item)? ZoomTarget { get; private set; }

    /// <summary>The humans flying this sortie: how many joined, whose flight check is showing, and
    /// what each guest picked. Solo until a presentation says otherwise.</summary>
    public CampaignFlightField Field { get; }

    /// <summary>The <c>cm_sequence.zrd</c> entry <see cref="MissionSeq"/> names, or null when the
    /// data root, the file or the entry is unavailable. Read once per mission, and here because more
    /// than one screen asks: the flight check and the plane selection both draw a wingman only when
    /// this mission carries one.</summary>
    public CampaignMission? Mission
    {
        get
        {
            if (_missionSeq != MissionSeq)
            {
                _missionSeq = MissionSeq;
                _mission = ReadMission();
            }

            return _mission;
        }
    }

    /// <summary>Whether this mission flies a wingman, its <c>cm_sequence</c> flag.</summary>
    public bool MissionHasWingman => !IsGuest && (Mission?.Wingman ?? false);

    /// <summary>The briefing for <see cref="MissionSeq"/>, loaded on first sight of each mission
    /// and kept with its reveal's progress, or null when the data root or the entry is
    /// unavailable. A presentation advances it on its own clock.</summary>
    public CampaignBriefing? Briefing
    {
        get
        {
            if (_briefingSeq != MissionSeq)
            {
                _briefingSeq = MissionSeq;
                _briefing = MissionSeq >= 0 ? CampaignBriefing.Load(Data, Data.Messages, Data.Sounds, MissionSeq) : null;
            }

            return _briefing;
        }
    }

    /// <summary>The story position Next Mission resolves to for the seated profile, or 0 with
    /// nobody seated.</summary>
    public int NextMissionSeq => Profile is { } profile ? CampaignProgression.NextMissionSeq(profile) : 0;

    /// <summary>Whether the seated profile has finished the campaign, which disables Next Mission.</summary>
    public bool CampaignComplete => Profile is { } profile && CampaignProgression.Complete(profile);

    /// <summary>The airframe a co-op guest flies: the one its selected aeroplane is built on, or -1
    /// with no guest campaign open.</summary>
    public int GuestAirframe =>
        IsGuest && Profile is { Planes.Count: > 0 } profile
            ? profile.Planes[Math.Clamp(profile.SelectedPlane, 0, profile.Planes.Count - 1)].Airframe
            : -1;

    /// <summary>The ammunition and ordnance a co-op guest set on its selected aeroplane, the fit its
    /// pick carries to the host. Stock with no guest campaign open.</summary>
    public Net.CoopFit GuestCoopFit =>
        IsGuest && Profile is { Planes.Count: > 0 } profile
            && profile.Planes[Math.Clamp(profile.SelectedPlane, 0, profile.Planes.Count - 1)] is { } plane
            ? Net.CoopFit.Of(plane.Ammo, plane.Ordnance)
            : default;

    /// <summary>The plane of the host's hangar a co-op guest flies, an index into its words.
    /// <see cref="CoopPlanePool.Stock"/> for the stock Devastator and with no guest campaign open.
    /// </summary>
    public int GuestPlane =>
        IsGuest && Profile is { } profile && profile.SelectedPlane >= 0 && profile.SelectedPlane < _guestHangar.Count
            ? profile.SelectedPlane
            : CoopPlanePool.Stock;

    /// <summary>The plane each seat flies as a co-op host last settled every pick
    /// (<see cref="SetRemotePicks"/>): an index into the seated profile's planes, or
    /// <see cref="CoopPlanePool.Stock"/>. Seat 0 is the seated player, then this machine's guests,
    /// then every network guest.</summary>
    public IReadOnlyList<int> SeatPlanes => _seatPlanes;

    /// <summary>The plane the wingman flies on this mission, by <see cref="CoopPlanePool.Wingman"/>.
    /// That is the saved wingman plane while no human holds it, else the first plane nobody holds,
    /// else <see cref="CoopPlanePool.Stock"/>. The saved plane on a mission with no wingman.</summary>
    public int FlownWingman
    {
        get
        {
            if (Profile is not { } profile)
            {
                return CoopPlanePool.Stock;
            }

            return MissionHasWingman
                ? CoopPlanePool.Wingman(HangarNames(profile), HumanPlanes(profile), profile.WingmanPlane)
                : profile.WingmanPlane;
        }
    }

    /// <summary>The record <see cref="FlownWingman"/> names: the profile's own plane, or a
    /// session-scoped stock Devastator at rest. Null with nobody seated.</summary>
    public OwnedPlane? FlownWingmanPlane
    {
        get
        {
            if (Profile is not { } profile)
            {
                return null;
            }

            int at = FlownWingman;
            if (at >= 0)
            {
                return at < profile.Planes.Count ? profile.Planes[at] : null;
            }

            return MissionHasWingman ? _stockWingman ??= StockDevastator() : null;
        }
    }

    /// <summary>What the wingman flies when a human holds its saved plane: the airframe and fit the
    /// launch binds in its place. Null when the saved plane flies.</summary>
    public Net.CoopWingmanMessage? WingmanOverride
    {
        get
        {
            if (!MissionHasWingman || Profile is not { } profile || FlownWingman == profile.WingmanPlane
                || FlownWingmanPlane is not { } plane)
            {
                return null;
            }

            return new Net.CoopWingmanMessage((byte)Math.Clamp(plane.Airframe, 0, byte.MaxValue),
                Net.CoopFit.Of(plane.Ammo, plane.Ordnance));
        }
    }

    // Whether MissionSeq is one of the two missions the flight check calls uiData 2021 on, which
    // is also what makes uiData 2018 report one plane fewer than the profile owns.
    private bool GrantMission =>
        MissionSeq + 1 == FirstGrantOrdinal || MissionSeq + 1 == SecondGrantOrdinal;

    // uiData 2018's answer: the owned count, less one on the two grant missions.
    private int ChangePlaneCount => (Profile?.Planes.Count ?? 0) - (GrantMission ? 1 : 0);

    // Whether MissionSeq is the mission whose pilot takes any autogyro rather than the granted one.
    private bool AutogyroMission => MissionSeq + 1 == AutogyroOrdinal;

    /// <summary>Whether one character may be typed into a player name: the original's
    /// alphanumeric-and-space rule (langui 707). Restricting the alphabet this far is also what
    /// keeps <see cref="CampaignProfileStore.DirFor"/>'s sanitisation from ever having anything to
    /// change, since a profile name becomes a directory name.</summary>
    public static bool AcceptsNameChar(char c) => char.IsAsciiLetterOrDigit(c) || c == ' ';

    /// <summary>Whether a whole name is one a player may carry, empty names excluded.</summary>
    public static bool ValidName(string text)
    {
        if (text.Length == 0 || text.Length > MaxNameLength)
        {
            return false;
        }

        foreach (char c in text)
        {
            if (!AcceptsNameChar(c))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The airframes a co-op host offers its guests, a bit per airframe id: every airframe
    /// its hangar holds an aeroplane on, and always the starter. Null profile offers the starter.
    /// </summary>
    public static ushort HangarAirframes(CampaignProfileDef? profile)
    {
        int mask = 1 << GuestStarterAirframe;
        if (profile != null)
        {
            foreach (var plane in profile.Planes)
            {
                if (plane.Airframe is >= 0 and < CampaignProgression.AirframeCount and < 16)
                {
                    mask |= 1 << plane.Airframe;
                }
            }
        }

        return (ushort)mask;
    }

    /// <summary>Opens a campaign over <paramref name="store"/>, reading its roster once, with
    /// nobody seated and no mission named. Opening again drops whatever campaign was open, as
    /// leaving a presentation for another door does; nothing saved is touched.</summary>
    public void Open(CampaignProfileStore store, CustomPlaneStore? planes = null, StockLoadouts? stock = null, string? dataRoot = null)
    {
        Discard();
        Store = store ?? throw new ArgumentNullException(nameof(store));
        Planes = planes;
        Stock = stock;
        DataRoot = dataRoot;
        Roster = store.List();
    }

    /// <summary>Opens a co-op guest's campaign in memory at <paramref name="progress"/>, owning a copy
    /// of each plane of the host's <paramref name="hangar"/> and then the stock Devastator. The guest
    /// sits in wire seat <paramref name="slot"/> on <paramref name="plane"/> with its
    /// <paramref name="fit"/>, unless an earlier seat holds that plane. Then it takes the plane the
    /// host gave its seat, else the first free one, else the stock Devastator. Nothing is saved.
    /// </summary>
    public void OpenGuest(
        string hostName, int progress, IReadOnlyList<Net.CoopHangarMessage> hangar, int slot,
        StockLoadouts? stock = null, string? dataRoot = null, int plane = CoopPlanePool.Unpicked,
        Net.CoopFit fit = default)
    {
        ArgumentNullException.ThrowIfNull(hangar);
        Discard();
        IsGuest = true;
        Stock = stock;
        DataRoot = dataRoot;
        _guestSlot = slot;
        _guestHangar = hangar;
        bool kept = plane == CoopPlanePool.Stock || (plane >= 0 && plane < hangar.Count && !LostToEarlier(hangar[plane]));
        Profile = GuestProfile(hostName ?? "", progress, kept ? plane : GivenPlane(), kept ? fit : default);
    }

    /// <summary>Follows the co-op host's story position and hangar on a guest's campaign. A hangar
    /// whose planes changed rebuilds the guest's list, keeping the picked plane by name with its
    /// fit. Any player's pick an earlier seat now holds moves to the plane the host gave its seat,
    /// which ends a same-moment clash. Returns the earlier seat, or -1 when every pick stands. An empty <paramref name="hangar"/> is a hangar not heard in full, and changes
    /// nothing.</summary>
    public int FollowHost(int progress, IReadOnlyList<Net.CoopHangarMessage> hangar)
    {
        int lost = FollowHostSeat(progress, hangar);
        int further = FollowHostField();
        return lost >= 0 ? lost : further;
    }

    /// <summary>The refusal a pick of a plane seat <paramref name="holder"/> flies earns, in the
    /// style of <c>PLANESELECTION.SCRIPT</c>'s own 10015: which player holds it, and the rule.
    /// </summary>
    public string SeatRefusal(int holder) =>
        Lines.Format("campaign.plane_taken", holder + 1);

    /// <summary>What a co-op guest's player <paramref name="player"/> asks its host to fly: the
    /// airframe, the fit, and the plane of the host's hangar or <see cref="CoopPlanePool.Stock"/>.
    /// Player 0 is the guest's own pick; a further player's is its field's. Stock with no guest
    /// campaign open.</summary>
    public (int Airframe, Net.CoopFit Fit, int Plane) GuestPickOf(int player)
    {
        if (player <= 0)
        {
            return (GuestAirframe, GuestCoopFit, GuestPlane);
        }

        if (!IsGuest || player >= Field.Players || Field.Plane(player) is not { } plane)
        {
            return (GuestStarterAirframe, default, CoopPlanePool.Stock);
        }

        return (plane.Airframe, Net.CoopFit.Of(plane.Ammo, plane.Ordnance), Field.Guests[player - 1].HangarPick);
    }

    /// <summary>A co-op host's word on its network guests' own picks, in seat order after this
    /// machine's seats. Each is an index into the seated profile's planes,
    /// <see cref="CoopPlanePool.Stock"/> or <see cref="CoopPlanePool.Unpicked"/>. Settles every
    /// seat's plane into <see cref="SeatPlanes"/>.</summary>
    public void SetRemotePicks(IReadOnlyList<int> picks)
    {
        ArgumentNullException.ThrowIfNull(picks);
        _remotePicks = new int[picks.Count];
        for (int i = 0; i < picks.Count; i++)
        {
            _remotePicks[i] = picks[i];
        }

        _seatPlanes = Profile is { } profile && !IsGuest ? HumanPlanes(profile) : Array.Empty<int>();
    }

    /// <summary>A co-op host's hangar as its guests hear it, one word per plane of the seated
    /// profile in order. Each word carries the airframe, stored fit, name and the seat holding it
    /// under <see cref="SeatPlanes"/>. A plane sharing a held plane's name reads as held too.
    /// </summary>
    public IReadOnlyList<Net.CoopHangarMessage> CoopHangar()
    {
        if (IsGuest || Profile is not { } profile)
        {
            return Array.Empty<Net.CoopHangarMessage>();
        }

        int count = Math.Min(profile.Planes.Count, byte.MaxValue);
        var words = new Net.CoopHangarMessage[count];
        for (int at = 0; at < count; at++)
        {
            var plane = profile.Planes[at];
            byte holder = Net.CoopHangarMessage.NoHolder;
            for (int seat = 0; seat < _seatPlanes.Length && seat < Net.CoopHangarMessage.NoHolder; seat++)
            {
                int flown = _seatPlanes[seat];
                if (flown >= 0 && flown < profile.Planes.Count && profile.Planes[flown].Name == plane.Name)
                {
                    holder = (byte)seat;
                    break;
                }
            }

            words[at] = new Net.CoopHangarMessage((byte)at, (byte)count, holder,
                (byte)Math.Clamp(plane.Airframe, 0, byte.MaxValue), Net.CoopFit.Of(plane.Ammo, plane.Ordnance),
                HangarBuildOf(profile, plane), plane.Name);
        }

        return words;
    }

    /// <summary>The build one of a co-op guest's planes flies, the host's as its hangar word carried
    /// it. Null for the stock Devastator, a plane with none on file, and any campaign not a guest's.
    /// ⚠ A guest's screens ask here, never this machine's build store: the planes are the host's.
    /// </summary>
    public CustomPlaneDef? GuestBuildOf(OwnedPlane plane)
    {
        if (!IsGuest || Profile is not { } profile)
        {
            return null;
        }

        // A further local player's planes are the field's copies, found in the hangar by name.
        int at = profile.Planes.IndexOf(plane);
        if (at < 0 && !Field.IsStock(plane))
        {
            at = IndexOf(_guestHangar, plane.Name);
        }

        if (at < 0 || at >= _guestHangar.Count)
        {
            return null;
        }

        if (!ReferenceEquals(_guestBuildsFor, _guestHangar))
        {
            _guestBuilds.Clear();
            _guestBuildsFor = _guestHangar;
        }

        if (!_guestBuilds.TryGetValue(at, out var def))
        {
            def = CSVM.Flight.Hangar.CustomPlaneWire.Def(_guestHangar[at].Build);
            _guestBuilds[at] = def;
        }

        return def;
    }

    /// <summary>A co-op guest's debrief record for mission <paramref name="seq"/>. Its own
    /// <paramref name="attempt"/> gives the time, shots, hits and kills (none when it flew nothing).
    /// The objectives and cash are the host's, since the outcome is the host's. Kept in the guest's profile
    /// in memory for the scrapbook to read, and never saved.</summary>
    public void RecordGuestResult(int seq, MissionAttempt? attempt, int objectives, int cash)
    {
        if (!IsGuest || Profile is not { } profile)
        {
            return;
        }

        var run = new MissionRun
        {
            CompletedMask = objectives,
            BestAttemptMask = objectives,
            Money = cash,
            Airframe = attempt?.Airframe ?? GuestAirframe,
            PlaneName = attempt?.PlaneName ?? string.Empty,
            TimeMs = attempt?.TimeMs ?? 0,
            Shots = attempt?.Shots ?? 0,
            Hits = attempt?.Hits ?? 0,
        };
        if (attempt is { } flown)
        {
            run.Kills = (int[])flown.Kills.Clone();
            run.AceKills = (int[])flown.AceKills.Clone();
        }

        profile.MissionResults.RemoveAll(r => r.Seq == seq);
        profile.MissionResults.Add(new MissionResult { Seq = seq, Latest = run, Best = run });
    }

    /// <summary>Re-reads the store's roster.</summary>
    public void RefreshRoster() => Roster = Store?.List() ?? Array.Empty<string>();

    /// <summary>Whether the store holds a profile of that name.</summary>
    public bool HasPlayer(string name) => Store?.Load(name) != null;

    /// <summary>CONTINUE: seats the named player, creating the profile when it is new. This is the
    /// original's own commit path from the button, from Enter in the name box and from a
    /// double-click on a roster row alike. Returns the refusal in the original's words. Those are
    /// langui 200 for an empty name, 707 for a bad character, 212 for an over-long name and 202 for
    /// a full roster. A profile file this build cannot read is refused with the store's load
    /// problem. Null once the player is seated, and nothing is written for a refusal.</summary>
    public string? ContinuePlayer(string name)
    {
        if (Store is not { } store)
        {
            return Lines.Text("campaign.none_open");
        }

        name = name.Trim();
        if (name.Length == 0)
        {
            return Strings.Text(200, "You must enter a player name.");
        }

        if (!ValidName(name))
        {
            return NameRefusal(name);
        }

        var profile = store.Load(name);
        if (profile == null)
        {
            // ⚠ Do not create over a file that fails to load. A cut file or a newer build's save is
            // still recoverable, and a fresh profile would replace it.
            if (store.HasFile(name))
            {
                return store.LoadProblem(name);
            }

            if (Roster.Count >= MaxProfiles)
            {
                string full = Strings.Format(202, MaxProfiles);
                return full.Length > 0
                    ? full
                    : $"Crimson Skies supports only {MaxProfiles} active players. " +
                      "To add a new player, delete a player from the list.";
            }

            profile = CampaignProfileDef.NewProfile(name);

            // The starting pair's names come from the install's language, as the original's do.
            profile.Planes[0].Name = Strings.Text(511, profile.Planes[0].Name).TrimStart(']');
            profile.Planes[1].Name = Strings.Text(512, profile.Planes[1].Name).TrimStart(']');
            store.Save(profile);
            RefreshRoster();
        }

        SelectProfile(profile);
        return null;
    }

    /// <summary>DELETE PLAYER's confirmed answer: removes the named profile's own directory and
    /// re-reads the roster. The planes it referenced by name stay in the hangar, and those no other profile
    /// owns are exported. Nobody could press EXPORT on them any more, and each would hold its name unseen. False when the store holds no such profile. A seated profile of that
    /// name stays seated: the roster screen is where this is pressed, and the next seat replaces
    /// it.</summary>
    public bool DeletePlayer(string name)
    {
        if (Store is not { } store)
        {
            return false;
        }

        var left = store.Load(name.Trim())?.Planes;
        bool gone = store.Delete(name.Trim());
        RefreshRoster();
        foreach (var plane in gone && left != null ? left : new List<OwnedPlane>())
        {
            if (Planes?.Load(plane.Name) is { AwaitingExport: true } build && store.OwnerOf(plane.Name) == null)
            {
                build.AwaitingExport = false;
                try
                {
                    Planes.Save(build);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    Log.Warn("core", $"campaign: '{plane.Name}' of the deleted {name.Trim()} not exported: {e.Message}");
                }
            }
        }

        return gone;
    }

    /// <summary>Seats a loaded profile, recording it as the store's last-played player, the way
    /// every door onto the cabin does.</summary>
    public void SelectProfile(CampaignProfileDef profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        Profile = profile;
        Store?.RecordLastPlayed(profile.Name);
    }

    /// <summary>Seats the named profile re-read from the store, the two flight returns' door: what
    /// the mission just recorded is what the cabin then shows. False, with nobody seated, when the
    /// profile cannot be read.</summary>
    public bool SeatProfile(string name)
    {
        if (Store?.Load(name) is not { } profile)
        {
            return false;
        }

        SelectProfile(profile);
        return true;
    }

    /// <summary>Back from a job a presentation ran on the campaign's behalf, the hangar: the
    /// seated profile is re-read so a purchase or a sale shows on the cabin.</summary>
    public void Resume()
    {
        if (Profile != null && Store?.Load(Profile.Name) is { } fresh)
        {
            Profile = fresh;
        }
    }

    /// <summary>Names the mission the screens after the cabin are about.</summary>
    public void SetMission(int seq) => MissionSeq = seq;

    /// <summary>Points the ammo screen at the pilot's (0) or the wingman's (1) aircraft.</summary>
    public void SetAmmoSlot(int slot) => AmmoSlot = slot;

    /// <summary>Which crew slot's CHANGE PLANE press opened the plane selection.</summary>
    public void SetPlaneSlot(int slot) => PlaneSlot = slot;

    /// <summary>Whether the flight check may offer CHANGE PLANE for crew slot
    /// <paramref name="slot"/>, 0 the pilot's and 1 the wingman's, by <c>FLIGHTCHECK.SCRIPT</c>'s
    /// two rules. The pilot's alone is barred outright on the first grant mission. On the second
    /// it needs an autogyro to change to (<see cref="PilotMayFly"/>). Both are barred while
    /// <see cref="ChangePlaneCount"/> is under the floor.</summary>
    public bool ChangePlaneAllowed(int slot) => IsGuest
        ? slot == 0 && (Profile?.Planes.Count ?? 0) >= GuestChangePlaneFloor
        : slot == 0 && AutogyroMission ? Profile is { } profile && PilotChoices(profile).Count() >= (SeatedMayFly(profile) ? 2 : 1)
        : (slot != 0 || !GrantMission) && ChangePlaneCount >= ChangePlaneFloor;

    /// <summary>Whether the seated pilot may fly <paramref name="plane"/> on the current mission:
    /// any plane, except on the autogyro mission, where only an autogyro. A co-op guest is never
    /// restricted, since the rule binds the host's pilot alone.</summary>
    public bool PilotMayFly(OwnedPlane plane) => IsGuest || !AutogyroMission || plane.Airframe == AutogyroAirframe;

    /// <summary>The flight check's own <c>uiData</c> 2021 on entry. On the two missions whose
    /// reward-table entry is ungated, the story aircraft joins the profile the first time. It
    /// becomes the pilot's plane on every entry (<c>docs/formats/campaign-screens.md</c>, "Plane
    /// change"). On the autogyro mission an autogyro the pilot already picked is kept. Returns
    /// whether the profile was written; every other mission grants nothing.</summary>
    public bool GrantMissionAircraft()
    {
        if (IsGuest || !GrantMission || Profile is not { } profile || AwardDue(profile) is not { } reward)
        {
            return false;
        }

        int at = AwardIndex(profile, reward);
        if (at < 0)
        {
            if (profile.GrantedAircraft.Contains(reward.Airframe))
            {
                // The award gone, the autogyro mission still seats the pilot in an autogyro.
                at = AutogyroMission && !SeatedMayFly(profile) ? FirstPilotChoice(profile) : -1;
                if (at < 0)
                {
                    return false;
                }
            }
            else
            {
                profile.GrantedAircraft.Add(reward.Airframe);
                var granted = new OwnedPlane
                {
                    Name = reward.Name,
                    Airframe = reward.Airframe,
                    Special = true,
                };
                profile.Planes.Add(granted);
                at = profile.Planes.Count - 1;
                if (Planes is { } planes && CampaignProgression.BuildForOwned(granted) is { } build)
                {
                    CampaignProgression.SaveAward(profile, build, planes);
                }
            }
        }
        else if (profile.SelectedPlane == at || (AutogyroMission && SeatedMayFly(profile)))
        {
            return false;
        }

        profile.SelectedPlane = at;
        Store?.Save(profile);
        return true;
    }

    /// <summary>Names the scrap a zoom view opens on.</summary>
    public void SetScrapbookZoom(int mission, int spread, int item) => ZoomTarget = (mission, spread, item);

    /// <summary>Opens the book on a mission's first spread, the original's <c>uiData</c> 2405 mode
    /// 1: the mission-end entry, the table of contents' VIEW SELECTED and both CURRENT MISSION
    /// bookmarks all take this door.</summary>
    public void EnterScrapbook(int seq)
    {
        SetMission(seq);
        ScrapbookEntry++;
    }

    /// <summary>Where a scrapbook capture's file is for the seated profile, or null when there is
    /// none on disk. A <c>Snap_</c> row resolves against the profile's own directory rather than
    /// the asset library (<c>docs/formats/campaign-screens.md</c>, "The scrapbook").</summary>
    public string? CapturePath(string fileName)
    {
        if (Profile is not { } profile || Store is not { } store)
        {
            return null;
        }

        string path = Path.Combine(store.DirOf(profile), fileName);
        return File.Exists(path) ? path : null;
    }

    /// <summary>The record the ammo screen is editing. That is a guest's own session-scoped aircraft
    /// while their flight check is showing, else the seated profile's plane for
    /// <see cref="AmmoSlot"/>. The wingman's is the plane it flies (<see cref="FlownWingmanPlane"/>).
    /// Null when there is nothing to fit.</summary>
    public OwnedPlane? AmmoTarget()
    {
        if (Field.Current > 0)
        {
            return Field.Plane(Field.Current);
        }

        if (Profile is not { } profile)
        {
            return null;
        }

        if (AmmoSlot != 0)
        {
            return FlownWingmanPlane;
        }

        int at = profile.SelectedPlane;
        return at >= 0 && at < profile.Planes.Count ? profile.Planes[at] : null;
    }

    /// <summary>ACCEPT LOADOUT: writes the picks into the record and, for the seated player's own
    /// aircraft, saves the profile, the original's <c>uiData</c> 2034 commit path. A guest's record
    /// is session-scoped and belongs to no profile, so their ACCEPT writes the record and saves
    /// nothing. The field (<see cref="CampaignFlightField"/>) keeps that record across the
    /// sortie's missions.</summary>
    public void CommitLoadout(OwnedPlane plane, int[] ammo, int[] ordnance)
    {
        ArgumentNullException.ThrowIfNull(plane);
        plane.Ammo = ammo;
        plane.Ordnance = ordnance;
        if (Field.Current == 0 && Profile is { } profile)
        {
            Store?.Save(profile);
        }
    }

    /// <summary>The script's permit test on the seated pair (<c>PLANESELECTION.SCRIPT</c>'s 10015):
    /// whether putting the profile's plane <paramref name="pick"/> in one crew slot clashes with
    /// plane <paramref name="other"/> in the other, compared by name, since two owned planes may
    /// share an airframe and flying that pair is legal.</summary>
    public bool SeatedPairClashes(int pick, int other)
    {
        var planes = Profile?.Planes;
        return planes != null && pick >= 0 && pick < planes.Count && other >= 0 && other < planes.Count
            && planes[pick].Name == planes[other].Name;
    }

    /// <summary>ACCEPT SELECTIONS on the seated player's check: the pilot's pick and, when the
    /// mission carries one, the wingman's into the profile, and the profile to disk. Nothing is
    /// written with nobody seated or nothing owned.</summary>
    public void CommitPlanes(int pilot, int? wingman)
    {
        if (Profile is not { } profile || profile.Planes.Count == 0)
        {
            return;
        }

        profile.SelectedPlane = pilot;
        if (wingman is { } chosen)
        {
            profile.WingmanPlane = chosen;
        }

        Store?.Save(profile);
    }

    /// <summary>ACCEPT on the memento chooser: the picked picture into the profile and the profile
    /// to disk, the original's <c>uiData</c> 2150 write. A name the award table does not carry is
    /// refused, so the cabin can never end up drawing a picture the profile has not earned.</summary>
    public void CommitMemento(string name)
    {
        if (Profile is not { } profile || CampaignMementos.Current(profile) == name)
        {
            return;
        }

        foreach (var award in CampaignMementos.Table)
        {
            if (award.Name == name && CampaignMementos.Holds(profile, award))
            {
                profile.Memento = name;
                Store?.Save(profile);
                return;
            }
        }
    }

    /// <summary>EXPORT: the plane and the loadout the campaign fitted it with, into the build store
    /// the Instant Action and multiplayer pickers list. An existing record is the build and keeps
    /// its paint, armour and engine. A starter has none, so one is created over the flight check's own
    /// build-or-stock resolution. False, with nothing written, for a stock or nameless record, or no
    /// build store. A file that does not read or write stays as it is, and <paramref name="refusal"/> says so.</summary>
    public bool ExportPlane(OwnedPlane plane, out string? refusal)
    {
        ArgumentNullException.ThrowIfNull(plane);
        refusal = null;

        // A stock record is named for its airframe, so a write would land on any hangar plane of that name.
        if (Planes is not { } store || Field.IsStock(plane) || string.IsNullOrWhiteSpace(plane.Name))
        {
            return false;
        }

        // ⚠ Never take a null from Load for a missing file. A damaged one and a newer version's read so too, and both are builds.
        var stored = store.Load(plane.Name);
        if (stored == null && File.Exists(store.PathFor(plane.Name)))
        {
            refusal = Lines.Format("hangar.import_unreadable", plane.Name);
            return false;
        }

        var def = stored ?? CampaignProgression.BuildForOwned(plane) ?? StockBuild(plane);
        def.SetLoadout(plane.Ammo, plane.Ordnance);

        // The crossing itself: clearing the marker is what puts the aeroplane in the Instant Action
        // and Free Flight lists, and one press is all it takes.
        def.AwaitingExport = false;
        try
        {
            store.Save(def);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn("core", $"campaign: '{plane.Name}' not exported: {e.Message}");
            refusal = Lines.Text("hangar.not_saved");
            return false;
        }

        return true;
    }

    /// <summary>The seated profile as the hangar's wallet, for <see cref="HangarFeature.Open"/>:
    /// null with nobody seated or no build store to own planes in.</summary>
    public CampaignWallet? Wallet() =>
        Profile is { } profile && Store is { } store && Planes is { } planes
            ? new CampaignWallet(store, profile, planes, Strings, Cheats)
            : null;

    /// <summary>FLY MISSION: saves the profile and builds the launch at <see cref="MissionSeq"/>,
    /// one seat per joined human with the devices <paramref name="padsPerPlayer"/> names for each.
    /// A seat carries its aircraft's node, stored ammunition and ordnance, and hangar build. A
    /// reward aircraft with no file takes its award template, and the stock Devastator no build. A
    /// wingman kept off its saved plane rides as <see cref="WingmanOverride"/>. Null with nobody seated.
    /// A mod plane flies as its mod's node, a co-op host's too: every guest holds the host's mods.</summary>
    public CampaignMissionExit? BuildExit(IReadOnlyList<IReadOnlyList<int>> padsPerPlayer)
    {
        ArgumentNullException.ThrowIfNull(padsPerPlayer);
        if (Profile is not { } profile)
        {
            return null;
        }

        Store?.Save(profile);

        // A guest flies one aeroplane per seat its host gave it. It has no profile of its own, which
        // the exit's empty profile name says to the session. Each build is the host's hangar word's.
        int players = IsGuest ? Math.Min(Field.Players, padsPerPlayer.Count) : padsPerPlayer.Count;
        var seats = new List<MenuSeatChoice>(players);
        for (int player = 0; player < players; player++)
        {
            var plane = Field.Plane(player) ?? new OwnedPlane();
            var custom = IsGuest ? GuestBuildOf(plane)
                : Field.IsStock(plane) ? null
                : Planes?.Load(plane.Name) ?? CampaignProgression.BuildForOwned(plane);
            seats.Add(new MenuSeatChoice(
                plane.ModIn(ModSet)?.Id ?? _nodeOfAirframe(plane.Airframe),
                padsPerPlayer[player],
                CampaignLoadout.For(plane, Stock),
                custom));
        }

        return new CampaignMissionExit(IsGuest ? "" : profile.Name, MissionSeq, seats, Wingman: IsGuest ? null : WingmanOverride);
    }

    /// <summary>A co-op guest's launch, once <paramref name="net"/>'s host has launched the mission
    /// this guest is seated for. It holds one pane per seat the host gave this machine. Each flies
    /// on the devices <paramref name="padsOf"/> names for its local seat, and the exit carries the
    /// door's wire. Null until then, on a campaign that is not a guest's, and for a host's career sortie, which
    /// <see cref="CareerGuestExit"/> flies instead.</summary>
    public CampaignMissionExit? CoopGuestExit(NetPlayFeature net, Func<int, IReadOnlyList<int>> padsOf)
    {
        ArgumentNullException.ThrowIfNull(net);
        ArgumentNullException.ThrowIfNull(padsOf);
        if (!IsGuest || !net.CoopLaunchDue || net.CoopCareer != null || net.CoopFlow is not { } flow)
        {
            return null;
        }

        SetMission(flow.MissionSeq);
        Field.SetPlayers(net.CoopSeats);
        var pads = new List<IReadOnlyList<int>>(net.CoopSeats);
        for (int local = 0; local < net.CoopSeats; local++)
        {
            pads.Add(padsOf(local));
        }

        return BuildExit(pads) is { } exit ? exit with { Net = net.BuildLaunch() } : null;
    }

    /// <summary>Opens a co-op guest's campaign on <paramref name="net"/>'s word: the host's story
    /// position and hangar, standing on the pick the door kept for the joined session. False while
    /// the door is not a co-op guest's or has heard nothing from its host.</summary>
    public bool OpenCoopGuest(NetPlayFeature net, StockLoadouts? stock, string? dataRoot)
    {
        ArgumentNullException.ThrowIfNull(net);
        if (!net.IsCoopGuest || net.CoopFlow is not { } flow)
        {
            return false;
        }

        OpenGuest(net.Advert?.Host ?? string.Empty, flow.Progress, net.CoopHangar, flow.Slot, stock, dataRoot,
            net.Pick.Plane, net.Pick.Fit);
        return true;
    }

    /// <summary>One frame of a co-op guest's campaign following its host. Each of the
    /// <paramref name="localPlayers"/> asks for a seat, and the guest's planes follow the host's
    /// hangar. Each seat's pick goes to the door with its Ready kept. Returns the earlier seat
    /// that took a pick (<see cref="FollowHost"/>), or -1.</summary>
    public int FollowCoopHost(NetPlayFeature net, Net.CoopFlowMessage flow, int localPlayers)
    {
        ArgumentNullException.ThrowIfNull(net);
        net.LocalSeats = Math.Max(1, localPlayers);
        Field.SetPlayers(net.CoopSeats);
        int lostTo = FollowHost(flow.Progress, net.CoopHangar);
        for (int local = 0; local < net.LocalSeats; local++)
        {
            var (airframe, fit, plane) = GuestPickOf(local);
            var pick = net.PickOf(local);
            pick.Set(airframe, pick.Ready, fit);
            pick.Choose(plane);
        }

        return lostTo;
    }

    /// <summary>Whether a co-op host's launch waits: its last local check is showing and a seated
    /// guest is not Ready under the current round. False off a co-op host's door.</summary>
    public bool CoopLaunchWaits(NetPlayFeature? net) =>
        net is { IsCoopHost: true } && !net.CoopAllReady && Field.Current + 1 >= Field.Players;

    /// <summary>A flown mission's book is showing as the debrief of mission <paramref name="seq"/>,
    /// which a co-op host's guests are shown over its own recorded result.</summary>
    public void OpenDebrief(int seq, bool won)
    {
        var run = Profile is { } seated ? CampaignProgression.ResultOf(seated, seq)?.Latest : null;
        Debriefing = true;
        _debriefSeq = seq;
        _debriefWon = won;
        _debriefObjectives = run?.CompletedMask ?? 0;
        _debriefCash = run?.Money ?? 0;
    }

    /// <summary>The skip offer's Yes on the seated profile. The lost <paramref name="result"/> is
    /// re-recorded as the synthetic win with its carried capture, and the profile and any award are
    /// saved. False with nobody seated.</summary>
    public bool AcceptSkip(CampaignMissionResult result)
    {
        if (Profile is not { } profile)
        {
            return false;
        }

        var recorded = CampaignProgression.AcceptSkip(profile, result.Attempt, result.Chapter, result.SkipCapture);
        if (Planes is { } planes)
        {
            CampaignProgression.SaveAwards(profile, recorded, planes);
        }

        Store?.Save(profile);
        return true;
    }

    /// <summary>The debrief is over, a board other than the book being entered.</summary>
    public void CloseDebrief() => Debriefing = false;

    /// <summary>One frame of a co-op host's word to its guests. The advert names the mission the
    /// boards are about, and each guest's pick is settled against the hangar. The hangar, the
    /// result and the board <paramref name="screen"/> then go out. The lobby sends only a change,
    /// and a launched host's flight names the board instead.</summary>
    public void OfferCoop(NetPlayFeature net, Net.NetCoopScreen screen, int localPlayers)
    {
        ArgumentNullException.ThrowIfNull(net);
        if (!net.IsCoopHost || net.Released || IsGuest || Profile is not { } profile)
        {
            return;
        }

        int seq = MissionSeq >= 0 ? MissionSeq : NextMissionSeq;
        net.Offer(seq, profile.Name, Math.Max(1, localPlayers));
        int shown = screen switch
        {
            Net.NetCoopScreen.Debrief => _debriefSeq,
            Net.NetCoopScreen.Briefing or Net.NetCoopScreen.FlightCheck => MissionSeq,
            _ => NextMissionSeq,
        };

        // Every pick is settled and the hangar named with its holders before the flow. A guest
        // opening on the flow then already knows which planes are free.
        SetRemotePicks(net.CoopGuestPlanes);
        net.OfferCoopHangar(CoopHangar(), SeatPlanes);

        // The result goes first, so the flow that names the debrief already carries it.
        net.HostFlow.ShowResult(_debriefWon, _debriefObjectives, _debriefCash);
        net.ShowCoop(screen, shown, profile.MissionsCompleted, HangarAirframes(profile));
    }

    /// <summary>Drops the open campaign: the store, the seated profile, the mission and its
    /// briefing, the sortie's field and every intent. Called on a presentation switch and by every
    /// door out of the campaign; nothing saved is touched.</summary>
    public void Discard()
    {
        Store = null;
        IsGuest = false;
        GuestReady = false;
        Debriefing = false;
        Planes = null;
        Stock = null;
        DataRoot = null;
        Roster = Array.Empty<string>();
        Profile = null;
        MissionSeq = -1;
        AmmoSlot = 0;
        PlaneSlot = 0;
        ScrapbookEntry = 0;
        ZoomTarget = null;
        Cheats.CloseCampaign();
        _mission = null;
        _missionSeq = -2;
        _briefing = null;
        _briefingSeq = -2;
        _remotePicks = Array.Empty<int>();
        _seatPlanes = Array.Empty<int>();
        _guestSlot = 0;
        _guestHangar = Array.Empty<Net.CoopHangarMessage>();
        _guestStock = null;
        _guestBuilds.Clear();
        _guestBuildsFor = null;
        _stockWingman = null;
        Field.SetPlayers(1);
        Field.Rewind();
    }

    // The wire seat player `player` of this machine sits in: a guest's own slot, else the player.
    internal int SeatOf(int player) => IsGuest ? _guestSlot + player : player;

    // The network seat other than `seat` flying a plane named `name`, or -1. A host asks its settled
    // seats past its own, a guest its host's hangar words.
    internal int RemoteHolder(string name, int seat)
    {
        if (IsGuest)
        {
            foreach (var word in _guestHangar)
            {
                if (word.Held && word.Holder != seat && word.Name == name)
                {
                    return word.Holder;
                }
            }

            return -1;
        }

        if (Profile is not { } profile)
        {
            return -1;
        }

        for (int remote = Field.Players; remote < _seatPlanes.Length; remote++)
        {
            int flown = _seatPlanes[remote];
            if (remote != seat && flown >= 0 && flown < profile.Planes.Count && profile.Planes[flown].Name == name)
            {
                return remote;
            }
        }

        return -1;
    }

    // Whether this is one of the stock Devastators the feature itself hands out. That is a guest's
    // last entry, or the wingman's when every hangar plane is held.
    internal bool IsSharedStock(OwnedPlane plane) =>
        ReferenceEquals(plane, _guestStock) || ReferenceEquals(plane, _stockWingman);

    // A stock Devastator at rest, named for its airframe.
    internal OwnedPlane StockDevastator()
    {
        int airframe = CoopPlanePool.StockAirframe;
        return new OwnedPlane { Name = Strings.Text(3000 + airframe, $"Airframe {airframe}"), Airframe = airframe };
    }

    // Where the profile already keeps this award, or -1. ⚠ Never look it up by the reward table's name: a
    // bought plane may have that name, and the award then goes by another. Each airframe is granted once, and a
    // plane so marked before its grant is an older version's purchase over another award.
    private static int AwardIndex(CampaignProfileDef profile, MissionReward reward) =>
        profile.GrantedAircraft.Contains(reward.Airframe)
            ? profile.Planes.FindLastIndex(plane => plane.Special && plane.Airframe == reward.Airframe)
            : -1;

    private static string[] HangarNames(CampaignProfileDef profile)
    {
        var names = new string[profile.Planes.Count];
        for (int at = 0; at < names.Length; at++)
        {
            names[at] = profile.Planes[at].Name;
        }

        return names;
    }

    // Whether two hangars list the same planes in the same order. Holders and fits do not count: a
    // change of either keeps the guest's list and its edits.
    private static bool SameHangar(IReadOnlyList<Net.CoopHangarMessage> a, IReadOnlyList<Net.CoopHangarMessage> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        for (int at = 0; at < a.Count; at++)
        {
            if (a[at].Name != b[at].Name || a[at].Airframe != b[at].Airframe)
            {
                return false;
            }
        }

        return true;
    }

    private static int IndexOf(IReadOnlyList<Net.CoopHangarMessage> hangar, string name)
    {
        for (int at = 0; at < hangar.Count; at++)
        {
            if (hangar[at].Name == name)
            {
                return at;
            }
        }

        return CoopPlanePool.Unpicked;
    }

    // Writes a fit's stored values onto a record. A stock fit leaves the record at rest, and so does
    // an unset gun slot, since the ammo screen has no "unset" value to show.
    private static void Refit(OwnedPlane plane, Net.CoopFit fit)
    {
        if (fit.IsStock)
        {
            return;
        }

        for (int slot = 0; slot < plane.Ammo.Length && slot < Net.CoopFit.GunSlots; slot++)
        {
            int stored = fit.AmmoAt(slot);
            if (stored >= 0)
            {
                plane.Ammo[slot] = stored;
            }
        }

        for (int cell = 0; cell < plane.Ordnance.Length && cell < Net.CoopFit.Cells; cell++)
        {
            plane.Ordnance[cell] = fit.OrdnanceAt(cell);
        }
    }

    // Every human's plane on a host, settled in seat order: the seated player's, this machine's
    // guests', then the network guests' last picks. ⚠ Must not be reached from the field's holder
    // rule: building a guest asks RemoteHolder, which reads the stored settle, never this.
    private int[] HumanPlanes(CampaignProfileDef profile)
    {
        var picks = new List<int> { profile.SelectedPlane };
        foreach (var guest in Field.Guests)
        {
            picks.Add(guest.HangarPick);
        }

        picks.AddRange(_remotePicks);
        return CoopPlanePool.Resolve(HangarNames(profile), picks);
    }

    // The build a hangar plane flies, as the wire carries it: its store file, else an award's own
    // template, else none. A build on a plane mod names the mod's row of this host's set.
    private Net.NetPlaneBuild? HangarBuildOf(CampaignProfileDef profile, OwnedPlane plane)
    {
        if (!ReferenceEquals(_hangarBuildsFor, profile))
        {
            _hangarBuilds.Clear();
            _hangarBuildsFor = profile;
        }

        if (!_hangarBuilds.TryGetValue(plane.Name, out var build))
        {
            build = CSVM.Flight.Hangar.CustomPlaneWire.Build(Planes?.Load(plane.Name) ?? CampaignProgression.BuildForOwned(plane), ModSet.Wire);
            _hangarBuilds[plane.Name] = build;
        }

        return build;
    }

    // Whether a hangar word shows an earlier seat holding its plane. A later seat's hold is only the
    // host not having heard this guest's pick yet, and seat order settles it for this guest.
    private bool LostToEarlier(Net.CoopHangarMessage word) => word.Held && word.Holder < _guestSlot;

    // The guest's own seat's half of FollowHost.
    private int FollowHostSeat(int progress, IReadOnlyList<Net.CoopHangarMessage> hangar)
    {
        ArgumentNullException.ThrowIfNull(hangar);
        if (!IsGuest || Profile is not { } profile)
        {
            return -1;
        }

        profile.MissionsCompleted = Math.Max(0, progress);
        if (hangar.Count == 0)
        {
            return -1;
        }

        var previous = _guestHangar;
        int picked = GuestPlane;
        var fit = GuestCoopFit;
        if (!System.Linq.Enumerable.SequenceEqual(previous, hangar))
        {
            _guestHangar = hangar;
        }

        if (!SameHangar(previous, hangar))
        {
            // A guest opened before any word arrived chose nothing yet, stock as it reads.
            picked = picked >= 0 ? IndexOf(hangar, previous[picked].Name)
                : previous.Count == 0 ? CoopPlanePool.Unpicked : picked;
            Rebuild(profile, picked >= 0 || picked == CoopPlanePool.Stock ? picked : GivenPlane(), fit);
            profile = Profile!;
        }

        if (picked < 0 || picked >= hangar.Count || !LostToEarlier(hangar[picked]))
        {
            return -1;
        }

        int holder = hangar[picked].Holder;
        int given = GivenPlane();
        profile.SelectedPlane = given >= 0 ? given : profile.Planes.Count - 1;
        profile.WingmanPlane = profile.SelectedPlane;
        return holder;
    }

    // A further local player's pick an earlier seat holds moves to the plane the host gave that
    // player's seat, as the guest's own seat's does. Returns the first earlier holder, or -1.
    private int FollowHostField()
    {
        if (!IsGuest || _guestHangar.Count == 0)
        {
            return -1;
        }

        int lost = -1;
        foreach (var guest in Field.Guests)
        {
            int pick = guest.HangarPick;
            int seat = SeatOf(guest.Player);
            if (pick < 0 || pick >= _guestHangar.Count || !_guestHangar[pick].Held || _guestHangar[pick].Holder >= seat)
            {
                continue;
            }

            lost = lost >= 0 ? lost : _guestHangar[pick].Holder;
            Field.Reseat(guest.Player, GivenPlane(seat));
        }

        return lost;
    }

    // The plane the host gave seat `seat`, this guest's own by default, else the first plane nobody
    // holds, else the stock Devastator.
    private int GivenPlane(int seat = -1)
    {
        seat = seat < 0 ? _guestSlot : seat;
        for (int at = 0; at < _guestHangar.Count; at++)
        {
            if (_guestHangar[at].Held && _guestHangar[at].Holder == seat)
            {
                return at;
            }
        }

        for (int at = 0; at < _guestHangar.Count; at++)
        {
            if (!_guestHangar[at].Held)
            {
                return at;
            }
        }

        return CoopPlanePool.Stock;
    }

    // Rebuilds a guest's list over the current hangar words, keeping the story position and the
    // results it has recorded.
    private void Rebuild(CampaignProfileDef profile, int picked, Net.CoopFit fit)
    {
        var results = new List<MissionResult>(profile.MissionResults);
        Profile = GuestProfile(profile.Name, profile.MissionsCompleted, picked, fit);
        Profile.MissionResults.AddRange(results);
    }

    // Which refusal a rejected name earns: too long has its own string (langui 212), anything else
    // is the character rule (707). Both are the original's, and both fall back to their own words.
    private string NameRefusal(string name)
    {
        if (name.Length <= MaxNameLength)
        {
            return Strings.Text(707,
                "Your player name is limited to alphabetic and numeric characters and spaces.");
        }

        string limit = Strings.Format(212, MaxNameLength);
        return limit.Length > 0
            ? limit
            : $"Your player name is limited to {MaxNameLength} characters.";
    }

    // A plane PilotMayFly allows that the plane screen's refusal would not turn down, being
    // neither the wingman's nor another human's.
    private bool PilotCanTake(CampaignProfileDef profile, int i) =>
        PilotMayFly(profile.Planes[i]) && Field.HolderOf(0, profile.Planes[i]) < 0
        && !(MissionHasWingman && SeatedPairClashes(i, profile.WingmanPlane));

    // The planes the pilot could really pick on this mission (PilotCanTake), in list order.
    private IEnumerable<int> PilotChoices(CampaignProfileDef profile)
    {
        for (int i = 0; i < profile.Planes.Count; i++)
        {
            if (PilotCanTake(profile, i))
            {
                yield return i;
            }
        }
    }

    // The first plane the pilot could really pick, or -1.
    private int FirstPilotChoice(CampaignProfileDef profile) => PilotChoices(profile).DefaultIfEmpty(-1).First();

    // Whether the pilot's seated plane is one PilotMayFly allows.
    private bool SeatedMayFly(CampaignProfileDef profile) =>
        profile.SelectedPlane >= 0 && profile.SelectedPlane < profile.Planes.Count
        && PilotMayFly(profile.Planes[profile.SelectedPlane]);

    // The reward-table entry uiData 2021 would grant on MissionSeq, or null when the mission has
    // none, its record awards no aircraft, or its objective gate is unmet. An objective field of 0
    // is the table's "no gate", which is what makes the two grant missions unconditional.
    private MissionReward? AwardDue(CampaignProfileDef profile)
    {
        foreach (var reward in CampaignProgression.MissionRewards)
        {
            if (reward.Ordinal != MissionSeq + 1 || !reward.AwardsAircraft)
            {
                continue;
            }

            int met = CampaignProgression.ResultOf(profile, MissionSeq)?.Best.CompletedMask ?? 0;
            return reward.ObjectiveBit == 0 || (met & (1 << reward.ObjectiveBit)) != 0 ? reward : null;
        }

        return null;
    }

    // A copy of each plane of the host's hangar in order with its stored fit, then the stock
    // Devastator at rest. The picked entry carries the guest's own fit. Never Special, since the
    // build a guest flies is the host's, taken off the wire at launch.
    private CampaignProfileDef GuestProfile(string hostName, int progress, int picked, Net.CoopFit fit)
    {
        var profile = new CampaignProfileDef { Name = hostName, MissionsCompleted = Math.Max(0, progress) };
        foreach (var word in _guestHangar)
        {
            var plane = new OwnedPlane { Name = word.Name, Airframe = word.Airframe };
            Refit(plane, word.Fit);
            profile.Planes.Add(plane);
        }

        _guestStock = StockDevastator();
        profile.Planes.Add(_guestStock);
        profile.SelectedPlane = picked >= 0 && picked < _guestHangar.Count ? picked : profile.Planes.Count - 1;
        Refit(profile.Planes[profile.SelectedPlane], fit);
        profile.WingmanPlane = profile.SelectedPlane;
        return profile;
    }

    private CustomPlaneDef StockBuild(OwnedPlane plane)
    {
        var def = new CustomPlaneDef { Name = plane.Name, Airframe = plane.Airframe };
        CustomPlaneBuild.LoadStockWeapons(def, Stock?.ForModel(_nodeOfAirframe(plane.Airframe)));
        return def;
    }

    // The sequence entry for MissionSeq. Absent data, an unreadable file or a sequence with no such
    // entry all read as null: a screen then draws no wingman rather than refusing to open.
    private CampaignMission? ReadMission()
    {
        try
        {
            foreach (var mission in CampaignSequence.Load(Data.Zrdr))
            {
                if (mission.Seq == MissionSeq)
                {
                    return mission;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException)
        {
            return null;
        }

        return null;
    }
}
