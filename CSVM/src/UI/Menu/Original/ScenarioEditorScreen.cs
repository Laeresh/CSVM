using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using CSVM.Display;
using CSVM.Extraction;
using CSVM.Flight.Hangar;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using CSVM.Session.Career;
using CSVM.UI.Boards;
using CSVM.UI.Campaign;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Menu.Original;

/// <summary>The scenario editor's views: the scenario list, one scenario's order sheet, and a scenario's flight check.</summary>
public enum ScenarioEditorView
{
    List,
    Orders,
    FlightCheck,
}

/// <summary>
/// The scenario editor (layout C) on the logbook's table, with no career save behind it. The
/// sortie sheet shows the world: a chapter's chart from the player's game files, or a biome's map at its seed, drawn a frame
/// later. The clipboard holds the scenario list (shipped ones read-only, Duplicate to edit) or the order sheet. A marker is
/// placed by click, moved by drag and struck off by right click. Every edit is read back through <see cref="Scenario.Read"/>
/// and its refusals listed; Save writes through <see cref="ScenarioLibrary.Save"/>. The fields are Godot controls laid over
/// the board art through its fit, launched by <c>--scenario-editor</c>.
/// </summary>
public sealed partial class ScenarioEditorScreen : Control
{
    // The writing's type and the field paper, in authored pixels and the logbook's inks.
    private const float TypeSize = 11f;
    private const float PinSize = 30f;
    private const float HitRadius = 13f;
    private const float RingRadius = 17f;
    private const int RingSegments = 16;

    // The table art's compass square in authored pixels, the file being at twice. Its side, where it moves along its plank,
    // and the file x of plain wood on that plank that covers it.
    private const float CompassSize = 90f;
    private const float CompassTo = 530f;
    private const float CompassPlain = 1580f;

    // The theme variation of a scenario's row on the list: the logbook's list row, not a plaque.
    private const string ListRowType = "ListRow";

    // The right edge of the marker tools, short of the compass.
    private const float ToolsRight = CompassTo - 4f;

    // A plaque button's height in authored pixels, the plaque art's shadow included.
    private const float PlaqueHeight = 24f;

    private static readonly (float X, float Y) CompassAt = (945f, 504f);

    // The flat rating a tier's pilots switch to when their flight is given stats: the prototype's Rookie 3 to Ace 9.
    private static readonly int[] TierRating = { 3, 5, 7, 9 };

    private static readonly Color InkColour = Colour(CareerLogbookChrome.Ink);
    private static readonly Color FadedColour = Colour(CareerLogbookChrome.Faded);
    private static readonly Color AlarmColour = Colour(CareerLogbookChrome.Alarm);
    private static readonly Color Rule = new(0.55f, 0.48f, 0.35f);

    // A net's rim on the chart, and the net under the pointer in an open patrol pick.
    private static readonly BoardTint Rim = new(24, 18, 12), Hover = new(255, 214, 0);

    // The marker kinds one scenario holds once, an entry once a wave; placing another moves it.
    private static readonly ScenarioMarkerKind[] Single = { ScenarioMarkerKind.Start, ScenarioMarkerKind.Entry, ScenarioMarkerKind.Drop };

    // The plaque art as decoded, once a process.
    private static Image? _plaqueArt;

    private readonly string _dataRoot;
    private readonly Spec.GameData _data;
    private readonly Dictionary<string, IReadOnlyList<EscapeMap>> _charts = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string Biome, int Seed), Chart?> _generated = new();
    private readonly Dictionary<(string Map, int Seed), IReadOnlyList<RouteSite>> _nets = new();

    // Each patrol pick's list and the net its items name (null for ring and no patrol).
    private readonly List<(PopupMenu Popup, IReadOnlyList<string?> Nets)> _patrolPicks = new();

    private ComposedBoardView _view = null!;
    private ScrollContainer _scroll = null!;
    private VBoxContainer _doc = null!;
    private HBoxContainer _plaques = null!;
    private HFlowContainer _tools = null!;
    private Control _mapInput = null!;
    private Label _refusals = null!;
    private Button? _save;
    private Button? _fly;
    private BoardFit _fit;

    private ScenarioEditorView _shown;
    private LoadedScenario? _picked;
    private string? _id;
    private Scenario _s;
    private bool _dirty;
    private bool _asking;
    private string? _notice;
    private Tool _tool = Tool.Start;
    private (Tool Tool, int Index)? _selected;
    private bool _dragging;
    private int? _chartPick;
    private (string Biome, int Seed)? _pending;
    private bool _rebuildQueued;
    private bool _showNets;

    // The flight whose page the order sheet shows, null for the sheet itself.
    private (bool Enemy, int Index)? _flightPage;

    // The net under the pointer in an open patrol pick.
    private string? _hoverNet;

    // The hostile flight and circle whose field has the pointer, and the one whose field has the keyboard: the chart draws it lit.
    private (int Flight, Reach Reach)? _hoveredReach, _focusedReach;
    private int _restoreScroll = -1;

    // The flight check: its scenario (null for a file that does not load) and the file's refusals. Then each seat's plane,
    // and the view BACK returns to.
    private Scenario? _flight;
    private IReadOnlyList<string> _flightReasons = Array.Empty<string>();
    private List<string> _seatPlanes = new();
    private ScenarioEditorView _from;

    /// <summary>The editor over <paramref name="dataRoot"/>'s game files in <paramref name="data"/>. With an
    /// <paramref name="open"/> id it starts on that scenario's order sheet where it is the player's, else on the list with it picked.
    /// With a <paramref name="flight"/> file it starts on that file's flight check, BACK going to the list.</summary>
    public ScenarioEditorScreen(string dataRoot, Spec.GameData data, string? open = null, string? flight = null)
    {
        _dataRoot = dataRoot ?? throw new ArgumentNullException(nameof(dataRoot));
        _data = data ?? throw new ArgumentNullException(nameof(data));
        _s = Blank();
        _picked = Library.Find(open ?? string.Empty) ?? Library.Scenarios.FirstOrDefault();
        if (open is { Length: > 0 } && _picked is { } held && Editable(held))
        {
            Open(held);
        }

        if (flight != null)
        {
            var read = ReadFile(flight);
            CheckFlight(read.Scenario);
            _flightReasons = read.Reasons;
        }
    }

    // The tools a marker is placed with: the seven marker kinds, in ScenarioMarkerKind's order, then each side's zeppelin.
    // A patrolling flight's circles on the chart: its ring, its engage range and its leash.
    private enum Reach
    {
        Patrol,
        Engage,
        Leash,
    }

    private enum Tool
    {
        Start,
        Entry,
        Target,
        Asset,
        Waypoint,
        Checkpoint,
        Drop,
        EnemyZeppelin,
        AllyZeppelin,
        GangZeppelin,
    }

    /// <summary>The flight check's LAUNCH: the test flight of a scenario, each seat in the plane named (<see cref="ScenarioTestFlight.SpecOf"/>).
    /// The launcher sets it and it answers why no flight began, null when one did; null leaves FLY and LAUNCH disabled.</summary>
    public static Func<Scenario, IReadOnlyList<string>, string?>? TestFlight { get; set; }

    private static ScenarioLibrary Library => ScenarioLibrary.Current;


    private Scenario? Shown => _shown switch
    {
        ScenarioEditorView.Orders => _s,
        ScenarioEditorView.FlightCheck => _flight,
        _ => _picked?.Scenario,
    };

    /// <inheritdoc/>
    public override void _Ready()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        _view = ComposedBoardView.Build(_dataRoot, _data.Rimage);
        AddChild(_view);
        _mapInput = new Control { MouseFilter = MouseFilterEnum.Stop };
        _mapInput.GuiInput += MapInput;
        AddChild(_mapInput);
        _scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _doc = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _scroll.AddChild(_doc);
        AddChild(_scroll);
        _tools = new HFlowContainer();
        AddChild(_tools);
        _plaques = new HBoxContainer();
        AddChild(_plaques);
        _refusals = Text(string.Empty, AlarmColour);
        Layout();
        Rebuild();
    }

    /// <inheritdoc/>
    public override void _Process(double delta)
    {
        if (Layout())
        {
            Rebuild();
        }

        if (_restoreScroll >= 0 && _scroll.GetVScrollBar().MaxValue >= _restoreScroll)
        {
            _scroll.ScrollVertical = _restoreScroll;
            _restoreScroll = -1;
        }

        // One generated map a frame, the last one asked for: a reroll shows its seed at once and its map when drawn.
        if (_pending is { } want)
        {
            _pending = null;
            var file = GeneratedMap.MapOf(want.Biome, want.Seed);
            _generated[want] = file is { } f ? Framed(CareerSortieDraft.GeneratedChart(null, f.File, f.Extent)) : null;
            Compose();
        }

        string? hover = _patrolPicks.Where(p => IsInstanceValid(p.Popup) && p.Popup.Visible)
            .Select(p => p.Popup.GetFocusedItem() is int i && i >= 0 && i < p.Nets.Count ? p.Nets[i] : null).FirstOrDefault(n => n != null);
        if (hover != _hoverNet)
        {
            _hoverNet = hover;
            Compose();
        }
    }

    /// <inheritdoc/>
    public override void _UnhandledInput(InputEvent @event)
    {
        // Esc on the order sheet or the flight check goes back; on the list the launcher's own Esc quits.
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } && _shown != ScenarioEditorView.List)
        {
            if (_shown == ScenarioEditorView.FlightCheck)
            {
                LeaveCheck();
            }
            else if (_asking)
            {
                // Esc on "Leave unsaved?" stays, as STAY does.
                _asking = false;
                Rebuild();
            }
            else
            {
                Back();
            }

            GetViewport().SetInputAsHandled();
        }
    }

    /// <summary>Shows why the test flight did not begin or build over the flight check; null shows nothing.</summary>
    public void Refuse(string? why)
    {
        if (why != null)
        {
            _notice = why;
            Refresh();
        }
    }

    // Where a released later wave with no entry flies in and rings (Opposition.SpawnEnemy): the enemy hull at its placed point, else a placed scenario's centre.
    // That centre is the middle of the markers its job reads past starts and entries (ScenarioMission.Placed). Null where the generator decides it.
    internal static (double X, double Z)? Hub(Scenario s)
    {
        if (s.EnemyZeppelin != null)
        {
            return s.EnemyZeppelin.At;
        }

        var area = s.Markers.Where(m => m.Kind is not (ScenarioMarkerKind.Start or ScenarioMarkerKind.Entry) && Scenario.Reads(s.Job, m.Kind)).ToList();
        return s.Placement == ScenarioPlacement.Here && area.Count > 0 ? (area.Average(m => m.X), area.Average(m => m.Z)) : null;
    }

    private static Color Colour(BoardTint tint) => Color.Color8(tint.R, tint.G, tint.B);

    private static bool Editable(LoadedScenario s) => !s.Shipped && Directory.Exists(s.Source);

    private static Scenario Blank() => new(
        "New scenario", ZbdManifest.Chapters[0].Chapter, null, JobType.Patrol, string.Empty, ScenarioPlacement.Here, null, Array.Empty<string?>(),
        Array.Empty<ScenarioMarker>(), new[] { new ScenarioFlight("Bloodhawk", 3, "Blake Aviation", 1, SkillTier.Regular, null) },
        ReserveTrigger.HalfFirstWaveDown, null, null, Array.Empty<ScenarioFlight>(), null, null);

    // A world net's label on the chart and in a flight's patrol pick.
    private static string NetLabel(int k) => "N" + (k + 1).ToString(CultureInfo.InvariantCulture);

    // A weather kind in the picker, capitalised as the Time row is: the board's word where it names one, else the editor's own.
    private static string WeatherName(BiomeProfile.WeatherKind kind)
    {
        string name = kind switch
        {
            BiomeProfile.WeatherKind.Authored => "as authored",
            BiomeProfile.WeatherKind.Light => "light cloud",
            BiomeProfile.WeatherKind.Clear => Lines.Text("career_contracts.weather_clear"),
            BiomeProfile.WeatherKind.Medium => Lines.Text("career_contracts.weather_medium"),
            BiomeProfile.WeatherKind.Heavy => Lines.Text("career_contracts.weather_heavy"),
            BiomeProfile.WeatherKind.Rain => Lines.Text("career_contracts.weather_rain"),
            BiomeProfile.WeatherKind.Storm => Lines.Text("career_contracts.weather_storm"),
            _ => Lines.Text("career_contracts.weather_sandstorm"),
        };
        return char.ToUpper(name[0], CultureInfo.CurrentCulture) + name[1..];
    }

    private static bool IsBiome(string map) => BiomeProfile.Known.Contains(map, StringComparer.Ordinal);

    // The place a world is: its biome's port's, or the port flying the chapter, else the map's own name.
    private static string WorldName(string map) =>
        CareerPorts.All.FirstOrDefault(p => p.Biome == map)?.Place
        ?? CareerPorts.All.FirstOrDefault(p => p.Biome == null && string.Equals(p.World, map, StringComparison.OrdinalIgnoreCase))?.Name
        ?? map;

    // The planes a flight of `militia` may fly, or a seat any: the stock planes, then the loaded plane mods by their parents.
    private static List<string> Planes(string? militia)
    {
        var row = Mech3.InstantAction.Militias.FirstOrDefault(m => m.Name == militia);
        string Parent(ModPlane mod) => Mech3.InstantAction.Airframes.FirstOrDefault(a => string.Equals(a.Node, mod.KindOf, StringComparison.OrdinalIgnoreCase)).Name;
        return Mech3.InstantAction.Airframes.Select(a => a.Name).Where(n => militia == null || row.Aircraft.Contains(n))
            .Concat(ModPlanes.Current.Planes.Where(m => militia == null || row.Aircraft.Contains(Parent(m))).Select(m => m.Id)).ToList();
    }

    private static int?[] Ratings(AiSkillVector v) =>
        new[] { v.DareDevil, v.NaturalTouch, v.SixthSense, v.DeadEye, v.QuickDraw, v.SteadyHand, v.StunRecovery, v.Talker, v.Constitution };

    private static AiSkillVector Vector(int?[] r) => new()
    {
        DareDevil = r[0],
        NaturalTouch = r[1],
        SixthSense = r[2],
        DeadEye = r[3],
        QuickDraw = r[4],
        SteadyHand = r[5],
        StunRecovery = r[6],
        Talker = r[7],
        Constitution = r[8],
    };

    private static List<T> With<T>(IReadOnlyList<T> list, int index, T value)
    {
        var copy = list.ToList();
        copy[index] = value;
        return copy;
    }

    private static List<T> Without<T>(IReadOnlyList<T> list, int index)
    {
        var copy = list.ToList();
        copy.RemoveAt(index);
        return copy;
    }

    private static string Cut(string text, int max) => text.Length <= max ? text : text[..max];

    private static Label Text(string text, Color? colour = null)
    {
        var label = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        if (colour is { } c)
        {
            label.AddThemeColorOverride("font_color", c);
        }

        return label;
    }

    // A label in the tools' flow: one line at its own width, so the flow wraps it whole.
    private static Label Word(string text)
    {
        var label = Text(text);
        label.AutowrapMode = TextServer.AutowrapMode.Off;
        label.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        return label;
    }

    private static HBoxContainer Row(params Control[] items)
    {
        // A wrapping label that leads a row has no width of its own, so wider fields beside it squeeze it to a column of letters.
        if (items.Length > 1 && items[0] is Label lead)
        {
            lead.AutowrapMode = TextServer.AutowrapMode.Off;
            lead.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        }

        var row = new HBoxContainer();
        foreach (var item in items)
        {
            row.AddChild(item);
        }

        return row;
    }

    private static Button Press(string label, Action pressed, bool enabled = true)
    {
        var button = new Button { Text = label, Disabled = !enabled };
        button.Pressed += pressed;
        return button;
    }

    private static Button Toggle(string label, bool on, Action pressed)
    {
        var button = Press(label, pressed);
        button.ToggleMode = true;
        button.ButtonPressed = on;
        return button;
    }

    private static OptionButton Pick(IReadOnlyList<string> items, int selected, Action<int> picked, bool enabled = true)
    {
        var pick = new OptionButton { Disabled = !enabled, FitToLongestItem = false };
        foreach (string item in items)
        {
            pick.AddItem(item);
        }

        pick.Selected = selected;
        pick.ItemSelected += i => picked((int)i);
        return pick;
    }

    private static SpinBox Spin(double min, double max, double value, Action<int> changed)
    {
        var spin = new SpinBox { MinValue = min, MaxValue = max, Value = value, Rounded = true, SelectAllOnFocus = true };
        spin.ValueChanged += v => changed((int)v);
        return spin;
    }

    // A hull's name, empty for one drawn from its contract.
    private static LineEdit ShipName(ScenarioZeppelin hull, Action<string?> named)
    {
        var name = new LineEdit { Text = hull.Name ?? string.Empty, PlaceholderText = "any name", MaxLength = ShipNames.MaxLength, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        name.TextChanged += t => named(ShipNames.Clean(t));
        return name;
    }

    // A side's planes in its flights, which the side's heading counts.
    private static int Count(IReadOnlyList<ScenarioFlight> flights) => flights.Sum(f => f.Count);

    private static string Many(int count, string noun) => $"{count.ToString(CultureInfo.InvariantCulture)} {noun}{(count == 1 ? string.Empty : "s")}";

    private static string TriggerName(ReserveTrigger trigger) => trigger switch
    {
        ReserveTrigger.TimeElapsed => "a delay has passed",
        ReserveTrigger.FirstTargetDestroyed => "a target is destroyed",
        ReserveTrigger.HalfFirstWaveDown => "half the wave before is down",
        _ => "an alert is raised",
    };

    private static string JoinName(WaveJoinWhen when) => when switch
    {
        WaveJoinWhen.MissionStart => "the mission starts",
        WaveJoinWhen.TimeElapsed => "a delay after the start",
        WaveJoinWhen.WaveHalfDown => "half a wave is down",
        WaveJoinWhen.WaveAllDown => "a wave is all down",
        WaveJoinWhen.FirstTargetDestroyed => "a target is destroyed",
        _ => "an alert is raised",
    };

    // A loader's reason in the sheet's words: its field path as the sheet names that field, its trigger names spelt out.
    private static string Plain(string reason)
    {
        int colon = reason.IndexOf(": ", StringComparison.Ordinal);
        // The two trigger sets share names, so a wave trigger's reason takes the wave's wording.
        string what = colon < 0 ? reason : reason[(colon + 2)..];
        what = reason.StartsWith("enemies.waves", StringComparison.Ordinal)
            ? Enum.GetValues<WaveJoinWhen>().Aggregate(what, (text, t) => text.Replace(t.ToString(), $"\"{JoinName(t)}\"", StringComparison.Ordinal))
            : Enum.GetValues<ReserveTrigger>().Aggregate(what, (text, t) => text.Replace(t.ToString(), $"\"{TriggerName(t)}\"", StringComparison.Ordinal));
        what = Scenario.Jobs.Aggregate(what, (text, j) => text.Replace($"a {j} reads", $"a {CareerBriefing.Title(j).ToLowerInvariant()} reads", StringComparison.Ordinal));
        return colon < 0 ? what : $"{Field(reason[..colon])}: {what}";
    }

    private static string Field(string path)
    {
        string N(Match m) => (int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture) + 1).ToString(CultureInfo.InvariantCulture);
        if (Regex.Match(path, @"^(?<side>enemies|allies)\.flights\[(?<n>\d+)\](\.(?<key>\w+))?") is { Success: true } flight)
        {
            string key = flight.Groups["key"].Value;
            return $"{(flight.Groups["side"].Value == "enemies" ? "Hostile" : "Friendly")} flight {N(flight)}{(key.Length == 0 ? string.Empty : ", " + (key == "stats" ? "ratings" : key))}";
        }

        if (Regex.Match(path, @"^gang\.wingmanSeats\[(?<n>\d+)\]") is { Success: true } seat)
        {
            return $"Wingman {N(seat)}'s plane";
        }

        if (Regex.Match(path, @"^markers\[(?<n>\d+)\](\.(?<key>\w+))?") is { Success: true } marker)
        {
            string key = marker.Groups["key"].Value;
            return $"Marker {N(marker)}{(key.Length == 0 ? string.Empty : ", " + key)}";
        }

        return path switch
        {
            "name" => "Name",
            "world" or "world.map" => "World",
            "world.seed" => "Seed",
            "world.time" => "Time",
            "world.weather" => "Weather",
            "job" => "Job",
            "briefing" => "Briefing",
            "placement" => "Placement",
            "gang" => "Gang",
            "gang.captainPlane" => "Captain's plane",
            "gang.wingmanSeats" => "Wingman seats",
            "markers" => "Markers",
            "enemies" or "enemies.flights" => "Hostile",
            "enemies.laterWavesJoinWhen" => "Later waves",
            "enemies.delaySeconds" => "Delay",
            _ when path.StartsWith("enemies.waves", StringComparison.Ordinal) => "Wave triggers",
            "allies" or "allies.flights" => "Friendly",
            "gangZeppelin" => "Gang zeppelin",
            _ when path.StartsWith("enemies.zeppelin", StringComparison.Ordinal) => "Hostile zeppelin",
            _ when path.StartsWith("allies.zeppelin", StringComparison.Ordinal) => "Allied zeppelin",
            _ when path.StartsWith("gangZeppelin", StringComparison.Ordinal) => "Gang zeppelin",
            _ => path,
        };
    }

    // A scenario file read for its flight check: the scenario, or why it does not load.
    private static ScenarioRead ReadFile(string file)
    {
        try
        {
            return new FileInfo(file).Length > ScenarioLibrary.MaxFileBytes
                ? new ScenarioRead(null, new[] { $"{Path.GetFileName(file)} is over {ScenarioLibrary.MaxFileBytes / 1024} KB" })
                : Scenario.Read(File.ReadAllText(file), ModPlanes.Current);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return new ScenarioRead(null, new[] { $"Cannot read {file}: {e.Message}" });
        }
    }

    private static string ToolName(Tool tool) => tool switch
    {
        Tool.Start => "Player start",
        Tool.Entry => "Enemy entry",
        Tool.Asset => "Building to defend",
        Tool.EnemyZeppelin => "Enemy zeppelin",
        Tool.AllyZeppelin => "Allied zeppelin",
        Tool.GangZeppelin => "Gang zeppelin",
        _ => tool.ToString(),
    };

    // A target id in words: supply_dump reads Supply dump.
    private static string TargetName(string id) => char.ToUpperInvariant(id[0]) + id[1..].Replace('_', ' ');

    // The waves a scenario's enemy flights fly, as the loader counts them: waves 1 and 2 with no flight.
    private static List<int> Waves(Scenario s) => s.Enemies.Count > 0 ? s.Enemies.Select(f => f.Wave).Distinct().Order().ToList() : new List<int> { 1, 2 };

    // A chart framed whole in the sheet's map window at its own aspect: a chapter sheet's chart frame, or a generated map over
    // that frame. Its world rectangle comes through the map's own window.
    private static Chart Framed((EscapeMap Map, BoardPicture? Generated) chart)
    {
        var (map, generated) = chart;
        var frame = CareerSortieDraft.ChartFrame;
        var window = CareerSortiePage.MapWindow;
        float scale = Math.Min(window.Width / frame.Width, window.Height / frame.Height);
        float width = frame.Width * scale, height = frame.Height * scale;
        float left = window.X + ((window.Width - width) / 2f), top = window.Y + ((window.Height - height) / 2f);
        float X(float px) => map.World.X0 + ((px - map.Clip.X0) / map.Clip.Width * map.World.Width);
        float Y(float py) => map.World.Y0 + ((py - map.Clip.Y0) / map.Clip.Height * map.World.Height);
        var picture = generated is { } g
            ? g with { X = left, Y = top, Width = width, Height = height }
            : new BoardPicture(new BoardArt(BoardArtLibrary.Rimage, map.Bitmap), left, top, Width: width, Height: height,
                Crop: new BoardCrop(frame.X0, frame.Y0, frame.Width, frame.Height));
        return new Chart(picture, X(frame.X0), Y(frame.Y0), X(frame.X1), Y(frame.Y1));
    }

    // Every button in the career's plaque, its art scaled to the plaque's height at the fit so its rounded ends keep their shape.
    // A pressed toggle darkens it; an off button greys it as the logbook's does. Without the art the buttons keep the default look.
    private static void PlaqueButtons(Theme theme, BoardFit fit)
    {
        var look = CareerLogbookChrome.PlaqueLook;
        _plaqueArt ??= Godot.FileAccess.FileExists(look.Art) ? ComposedBoardView.DecodeArt(Godot.FileAccess.GetFileAsBytes(look.Art), "plaque.png") : null;
        if (_plaqueArt is not { } art)
        {
            return;
        }

        int high = Math.Max(8, Mathf.RoundToInt(fit.Length(PlaqueHeight)));
        var sized = (Image)art.Duplicate();
        sized.Resize(Math.Max(high, Mathf.RoundToInt(high * (float)art.GetWidth() / art.GetHeight())), high, Image.Interpolation.Lanczos);
        var texture = Utils.TextureUpload.Create(sized);
        float cap = high * look.Cap / look.Height;
        StyleBoxTexture Box(Color tint)
        {
            var box = new StyleBoxTexture { Texture = texture, ModulateColor = tint, TextureMarginLeft = cap, TextureMarginRight = cap };
            box.SetContentMarginAll(Math.Max(1f, fit.Length(4f)));
            box.ContentMarginLeft = box.ContentMarginRight = cap * 0.75f;
            return box;
        }

        var off = Colour(look.OffTint);
        var down = new Color(0.6f, 0.55f, 0.45f);
        theme.SetStylebox("normal", "Button", Box(Colors.White));
        theme.SetStylebox("hover", "Button", Box(new Color(1.08f, 1.08f, 1.08f)));
        theme.SetStylebox("pressed", "Button", Box(down));
        theme.SetStylebox("hover_pressed", "Button", Box(down));
        theme.SetStylebox("disabled", "Button", Box(off));
        theme.SetStylebox("focus", "Button", new StyleBoxEmpty());
        foreach (string state in new[] { "font_color", "font_hover_color", "font_focus_color", "font_pressed_color", "font_hover_pressed_color" })
        {
            theme.SetColor(state, "Button", Colour(look.Ink));
        }

        theme.SetColor("font_disabled_color", "Button", Colour(look.Off));
    }

    // The tools lie on the table's wood, not on paper: their labels in the paper's colour and their fields on paper.
    private static Theme WoodTheme(BoardFit fit)
    {
        var paper = new Color(0.96f, 0.93f, 0.84f);
        int pad = Math.Max(1, Mathf.RoundToInt(fit.Length(2f)));
        var theme = new Theme();
        theme.SetColor("font_color", "Label", paper);
        foreach (string state in new[] { "normal", "focus" })
        {
            var box = new StyleBoxFlat { BgColor = paper, BorderColor = state == "focus" ? InkColour : Rule };
            box.SetBorderWidthAll(1);
            box.SetContentMarginAll(pad);
            box.ContentMarginLeft = box.ContentMarginRight = pad * 3;
            theme.SetStylebox(state, "LineEdit", box);
        }

        theme.SetColor("font_placeholder_color", "LineEdit", new Color(InkColour, 0.5f));
        return theme;
    }

    // The order sheet's refusals are the loader's, the duel rule among them.
    private List<string> Refusals() => Scenario.Read(_s.Write(), ModPlanes.Current).Reasons.Select(Plain).ToList();

    private void Place(Control control, float x, float y, float width, float height)
    {
        control.Position = new Vector2(_fit.X(x), _fit.Y(y));
        control.Size = new Vector2(_fit.Length(width), _fit.Length(height));
    }

    // A whole-number field that may stay empty: its figure, or null when empty or not a number, which the loader then judges.
    private LineEdit Whole(int? value, string empty, Action<int?> changed)
    {
        var field = new LineEdit { Text = value?.ToString(CultureInfo.InvariantCulture) ?? string.Empty, PlaceholderText = empty, MaxLength = 5 };
        field.CustomMinimumSize = new Vector2(_fit.Length(48f), 0f);
        field.TextChanged += t => changed(int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : null);
        return field;
    }

    // The logbook's paper and ink for the Godot fields, sized to the board's scale. The lists' popups keep the default look.
    private Theme ThemeFor(BoardFit fit)
    {
        var theme = new Theme { DefaultFontSize = Math.Max(8, Mathf.RoundToInt(fit.Length(TypeSize))) };
        int pad = Math.Max(1, Mathf.RoundToInt(fit.Length(2f)));
        StyleBoxFlat Box(Color fill, Color edge)
        {
            var box = new StyleBoxFlat { BgColor = fill, BorderColor = edge };
            box.SetBorderWidthAll(1);
            box.SetContentMarginAll(pad);
            box.ContentMarginLeft = box.ContentMarginRight = pad * 3;
            return box;
        }

        var paper = new Color(0.96f, 0.93f, 0.84f);
        theme.SetTypeVariation(ListRowType, "Button");
        foreach (string type in new[] { ListRowType, "OptionButton", "CheckBox" })
        {
            theme.SetStylebox("normal", type, Box(paper, Rule));
            theme.SetStylebox("hover", type, Box(new Color(1f, 0.97f, 0.88f), InkColour));
            theme.SetStylebox("pressed", type, Box(InkColour, InkColour));
            theme.SetStylebox("hover_pressed", type, Box(InkColour, InkColour));
            theme.SetStylebox("disabled", type, Box(new Color(paper, 0.4f), new Color(Rule, 0.4f)));
            theme.SetStylebox("focus", type, new StyleBoxEmpty());
            theme.SetColor("font_color", type, InkColour);
            theme.SetColor("font_hover_color", type, InkColour);
            theme.SetColor("font_focus_color", type, InkColour);
            theme.SetColor("font_pressed_color", type, paper);
            theme.SetColor("font_hover_pressed_color", type, paper);
            theme.SetColor("font_disabled_color", type, new Color(InkColour, 0.4f));
        }

        PlaqueButtons(theme, fit);
        theme.SetStylebox("normal", "CheckBox", new StyleBoxEmpty());
        theme.SetStylebox("hover", "CheckBox", new StyleBoxEmpty());
        theme.SetStylebox("pressed", "CheckBox", new StyleBoxEmpty());
        theme.SetStylebox("hover_pressed", "CheckBox", new StyleBoxEmpty());
        theme.SetColor("font_pressed_color", "CheckBox", InkColour);
        theme.SetColor("font_hover_pressed_color", "CheckBox", InkColour);
        foreach (string type in new[] { "LineEdit", "TextEdit" })
        {
            theme.SetStylebox("normal", type, Box(new Color(0f, 0f, 0f, 0.05f), Rule));
            theme.SetStylebox("focus", type, Box(new Color(0f, 0f, 0f, 0.05f), InkColour));
            theme.SetStylebox("read_only", type, Box(new Color(0f, 0f, 0f, 0f), new Color(Rule, 0.4f)));
            theme.SetColor("font_color", type, InkColour);
            theme.SetColor("caret_color", type, InkColour);
            theme.SetColor("selection_color", type, new Color(Rule, 0.5f));
        }

        theme.SetColor("font_color", "Label", InkColour);
        theme.SetStylebox("panel", "TooltipPanel", Box(paper, Rule));
        theme.SetColor("font_color", "TooltipLabel", InkColour);
        theme.SetConstant("separation", "VBoxContainer", Math.Max(1, Mathf.RoundToInt(fit.Length(3f))));
        theme.SetConstant("separation", "HBoxContainer", Math.Max(1, Mathf.RoundToInt(fit.Length(4f))));
        theme.SetConstant("h_separation", "HFlowContainer", Math.Max(1, Mathf.RoundToInt(fit.Length(4f))));
        theme.SetConstant("v_separation", "HFlowContainer", Math.Max(1, Mathf.RoundToInt(fit.Length(3f))));
        return theme;
    }

    // The fields laid over the board at the window's fit, the type at its scale; true when the fit changed.
    private bool Layout()
    {
        var fit = BoardFit.For(GetViewportRect().Size.X, GetViewportRect().Size.Y, BoardFit.WideWidth);
        if (fit == _fit)
        {
            return false;
        }

        _fit = fit;
        Theme = ThemeFor(fit);
        _tools.Theme = WoodTheme(fit);
        var sheet = CareerClipboard<ScenarioEditorView>.Sheet;
        float inset = CareerClipboard<ScenarioEditorView>.Inset;
        Place(_scroll, sheet.X + inset, sheet.Y + 8f, sheet.Width - (2f * inset) + 6f, sheet.Height - 16f);
        var doc = CareerSortiePage.Document;
        Place(_plaques, doc.X, doc.Y + 489f, doc.Width, 28f);
        var map = CareerSortiePage.MapWindow;
        Place(_mapInput, map.X, map.Y, map.Width, map.Height);
        Place(_tools, map.X - 12f, map.Y + map.Height + 32f, ToolsRight - (map.X - 12f), BoardFit.AuthoredHeight - (map.Y + map.Height + 34f));
        return true;
    }

    // The fields again after an edit that adds or removes any, a frame later, so no field is freed inside its own signal.
    private void Changed(bool rebuild)
    {
        if (_shown == ScenarioEditorView.Orders)
        {
            _dirty = true;
        }

        if (rebuild && !_rebuildQueued)
        {
            _rebuildQueued = true;
            Callable.From(Rebuild).CallDeferred();
        }

        Refresh();
    }

    // The refusals, SAVE and FLY, and the board, without touching the fields; typing keeps its caret.
    private void Refresh()
    {
        if (_shown == ScenarioEditorView.FlightCheck)
        {
            var reasons = _flightReasons.Select(Plain);
            _refusals.Text = string.Join("\n", _notice != null ? reasons.Prepend(_notice) : reasons);
            _refusals.Visible = _refusals.Text.Length > 0;
            if (_fly != null)
            {
                _fly.Disabled = _flight == null || _flightReasons.Count > 0 || TestFlight == null;
            }
        }
        else if (_shown == ScenarioEditorView.Orders)
        {
            var reasons = Refusals();
            _refusals.Text = string.Join("\n", (_notice != null ? reasons.Prepend(_notice) : reasons));
            _refusals.Visible = _refusals.Text.Length > 0;
            if (_save != null)
            {
                _save.Disabled = reasons.Count > 0 || Library.PlayerFolder == null;
            }

            if (_fly != null)
            {
                _fly.Disabled = reasons.Count > 0 || TestFlight == null;
            }
        }

        Compose();
    }

    private void Rebuild()
    {
        _rebuildQueued = false;
        _restoreScroll = (int)_scroll.ScrollVertical;
        _patrolPicks.Clear();
        (_hoveredReach, _focusedReach) = (null, null);

        // Before the sweep: the refusals label is one of _doc's children and outlives every page.
        if (_refusals.GetParent() is { } held)
        {
            held.RemoveChild(_refusals);
        }

        foreach (var parent in new Control[] { _doc, _plaques, _tools })
        {
            foreach (var child in parent.GetChildren())
            {
                parent.RemoveChild(child);
                child.QueueFree();
            }
        }

        _save = _fly = null;
        if (_shown == ScenarioEditorView.FlightCheck)
        {
            BuildFlightCheck();
        }
        else if (_shown == ScenarioEditorView.Orders)
        {
            BuildOrders();
        }
        else
        {
            BuildList();
        }

        Refresh();
    }

    private Label Heading(string text, string? count = null)
    {
        var label = Text(count == null ? text : $"{text}   {count}", FadedColour);
        label.Uppercase = true;
        return label;
    }

    private void Plaque(string label, Action pressed, bool enabled = true)
    {
        var plaque = Press(label, pressed, enabled);
        plaque.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        plaque.ClipText = true;
        _plaques.AddChild(plaque);
    }

    // ---------- the list ----------
    private void BuildList()
    {
        _doc.AddChild(Row(Heading("Scenarios"), Press("NEW", New, Library.PlayerFolder != null), Press("IMPORT", ImportFile, Library.PlayerFolder != null)));
        if (_notice != null)
        {
            _doc.AddChild(Text(_notice, AlarmColour));
        }

        var yours = Library.Scenarios.Where(s => !s.Shipped).ToList();
        _doc.AddChild(Heading("Yours", Library.PlayerFolder == null ? "no player folder" : yours.Count.ToString(CultureInfo.InvariantCulture)));
        foreach (var s in yours)
        {
            _doc.AddChild(ListRow(s));
        }

        var shipped = Library.Scenarios.Where(s => s.Shipped).ToList();
        _doc.AddChild(Heading("Shipped", shipped.Count.ToString(CultureInfo.InvariantCulture)));
        foreach (var s in shipped)
        {
            _doc.AddChild(ListRow(s));
        }

        if (Library.Skipped.Count > 0)
        {
            _doc.AddChild(Heading("Skipped", Library.Skipped.Count.ToString(CultureInfo.InvariantCulture)));
            foreach (var skipped in Library.Skipped)
            {
                _doc.AddChild(Text($"{skipped.Id}: {string.Join("; ", skipped.Reason.Split("; ").Select(Plain))}", AlarmColour));
            }
        }

        if (_picked is { } picked)
        {
            var s = picked.Scenario;
            _doc.AddChild(new HSeparator());
            _doc.AddChild(Text(s.Name));
            _doc.AddChild(Text($"{CareerBriefing.Title(s.Job)}, {WorldName(s.Map)}{(s.Seed is { } seed ? $", seed {seed}" : string.Empty)}", FadedColour));
            _doc.AddChild(Text($"Hostile: {Many(Count(s.Enemies), "plane")}{(s.EnemyZeppelin != null ? ", a zeppelin" : string.Empty)}", FadedColour));
            _doc.AddChild(Text($"Friendly: {Many(Count(s.Allies), "plane")}{(s.AllyZeppelin != null ? ", a zeppelin" : string.Empty)}", FadedColour));
            _doc.AddChild(Text($"Gang: {Many(1 + s.WingmanSeats.Count, "seat")}", FadedColour));
        }

        if (_asking && _picked is { } doomed)
        {
            _plaques.AddChild(Text($"Remove {doomed.Id}?", AlarmColour));
            Plaque("REMOVE", Remove);
            Plaque("KEEP", () => { _asking = false; Rebuild(); });
            return;
        }

        bool own = _picked is { } p && Editable(p);
        Plaque("OPEN", () => Open(_picked!), own);
        Plaque("FLY", () => CheckFlight(_picked!.Scenario), _picked != null && TestFlight != null);
        Plaque("DUPLICATE", Duplicate, _picked != null && Library.PlayerFolder != null);
        Plaque("EXPORT", ExportFile, own);
        Plaque("REMOVE", () => { _asking = true; Rebuild(); }, _picked is { Shipped: false });
    }

    private Control ListRow(LoadedScenario s)
    {
        var name = Toggle(s.Scenario.Name, ReferenceEquals(s, _picked), () =>
        {
            _picked = s;
            _asking = false;
            _notice = null;
            _chartPick = null;
            Rebuild();
        });
        name.Alignment = HorizontalAlignment.Left;
        name.ClipText = true;
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        name.ThemeTypeVariation = ListRowType;
        var job = Text(CareerBriefing.Title(s.Scenario.Job), FadedColour);
        job.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        job.AutowrapMode = TextServer.AutowrapMode.Off;
        return Row(name, job);
    }

    private void Open(LoadedScenario s)
    {
        // The first marker opens picked, its fields under the chart.
        (Tool, int)? first = s.Scenario.Markers.Count > 0 ? ((Tool)s.Scenario.Markers[0].Kind, 0) : null;
        (_shown, _id, _s, _picked, _dirty, _asking, _notice, _selected, _chartPick) = (ScenarioEditorView.Orders, s.Id, s.Scenario, s, false, false, null, first, null);
        if (_view != null)
        {
            Rebuild();
        }
    }

    private void New() => Edit(Blank());

    private void Duplicate() => Edit(_picked!.Scenario with { Name = Cut(_picked.Scenario.Name + " (copy)", Scenario.MaxName) });

    private void Edit(Scenario s)
    {
        (_shown, _id, _s, _dirty, _asking, _notice, _selected, _chartPick) = (ScenarioEditorView.Orders, null, s, true, false, null, null, null);
        Rebuild();
    }

    private void Remove()
    {
        _asking = false;
        try
        {
            Library.Remove(_picked!);
            _notice = null;
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            _notice = e.Message;
        }

        Reopen(null);
    }

    // The library read again after a write, the scenario `id` picked.
    private void Reopen(string? id)
    {
        ScenarioLibrary.Current = ScenarioLibrary.Open(ScenarioLibrary.ShippedRoot, Library.PlayerFolder, ModPlanes.Current);
        _picked = Library.Find(id ?? string.Empty) ?? Library.Scenarios.FirstOrDefault();
        Rebuild();
    }

    private void ImportFile() => Browse(FileDialog.FileModeEnum.OpenFile, "*.json, *.zip", null, file =>
    {
        try
        {
            string id = Library.Import(file, ModPlanes.Current);
            _notice = null;
            Reopen(id);
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            _notice = e.Message;
            Rebuild();
        }
    });

    private void ExportFile() => Browse(FileDialog.FileModeEnum.SaveFile, "*.json", _picked!.Id + ".json", file =>
    {
        try
        {
            File.WriteAllText(file, _picked!.Scenario.Write());
            _notice = null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _notice = e.Message;
        }

        Rebuild();
    });

    private void Browse(FileDialog.FileModeEnum mode, string filter, string? name, Action<string> chosen)
    {
        var dialog = new FileDialog { FileMode = mode, Access = FileDialog.AccessEnum.Filesystem, Filters = new[] { filter }, UseNativeDialog = true };
        if (name != null)
        {
            dialog.CurrentFile = name;
        }

        dialog.FileSelected += file => chosen(file);
        dialog.VisibilityChanged += () =>
        {
            if (!dialog.Visible)
            {
                dialog.QueueFree();
            }
        };
        AddChild(dialog);
        dialog.PopupCentered(new Vector2I(Mathf.RoundToInt(_fit.Length(700f)), Mathf.RoundToInt(_fit.Length(450f))));
    }

    // ---------- the flight check ----------
    private void CheckFlight(Scenario? s)
    {
        (_from, _shown, _flight, _flightReasons, _notice) = (_shown, ScenarioEditorView.FlightCheck, s, Array.Empty<string>(), null);
        _seatPlanes = s != null ? ScenarioTestFlight.Picks(s, ModPlanes.Current).ToList() : new List<string>();
        if (_view != null)
        {
            Rebuild();
        }
    }

    private void LeaveCheck()
    {
        _shown = _from == ScenarioEditorView.FlightCheck ? ScenarioEditorView.List : _from;
        Rebuild();
    }

    // A row a seat: who flies it and its plane. A fixed plane is a loan; an open seat picks any stock plane or plane mod.
    private void BuildFlightCheck()
    {
        _doc.AddChild(Heading("Flight check"));
        _doc.AddChild(_refusals);
        if (_flight is { } s)
        {
            _doc.AddChild(Text(s.Name));
            _doc.AddChild(Text($"{CareerBriefing.Title(s.Job)}, {WorldName(s.Map)}{(s.Seed is { } seed ? $", seed {seed}" : string.Empty)}", FadedColour));
            _doc.AddChild(Heading("Gang", Many(_seatPlanes.Count, "seat")));
            var planes = ScenarioTestFlight.Planes(ModPlanes.Current);
            var fixedPlanes = ScenarioTestFlight.Fixed(s);
            for (int n = 0; n < fixedPlanes.Count; n++)
            {
                int seat = n;
                var who = Text(seat == 0 ? "Captain, you" : $"Wingman {seat}, AI pilot");
                Control plane = fixedPlanes[seat] is { } loan
                    ? Text($"{loan}, loaned", FadedColour)
                    : Pick(planes, Math.Max(0, planes.ToList().IndexOf(_seatPlanes[seat])), i => _seatPlanes[seat] = planes[i]);
                plane.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                _doc.AddChild(Row(who, plane));
            }
        }

        Plaque(_from == ScenarioEditorView.Orders ? "< ORDERS" : "< SCENARIOS", LeaveCheck);
        _fly = Press("LAUNCH", () => Refuse(TestFlight!(_flight!, _seatPlanes.ToList())));
        _fly.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _plaques.AddChild(_fly);
    }

    // ---------- the order sheet ----------
    private void BuildOrders()
    {
        if (_flightPage is { } page && page.Index < (page.Enemy ? _s.Enemies : _s.Allies).Count)
        {
            BuildFlightPage(page.Enemy, page.Index);
            return;
        }

        _flightPage = null;
        _doc.AddChild(Heading(_id == null ? "New" : $"Yours, {_id}"));
        _doc.AddChild(_refusals);
        var name = new LineEdit { Text = _s.Name, MaxLength = Scenario.MaxName };
        name.TextChanged += t => Set(_s with { Name = t }, false);
        _doc.AddChild(name);

        var maps = Scenario.Maps;
        var world = Pick(maps.Select(m => $"{WorldName(m)} ({m})").ToList(), maps.ToList().IndexOf(_s.Map), i =>
        {
            _chartPick = null;
            Set(_s with
            {
                Map = maps[i],
                Seed = IsBiome(maps[i]) ? _s.Seed ?? 1 : null,
                Time = IsBiome(maps[i]) ? _s.Time : BiomeProfile.SkyTime.Day,
                Weather = Scenario.WeatherOn(maps[i], _s.Weather),
                Job = Scenario.CanHost(maps[i], _s.Job) ? _s.Job : JobType.Patrol,
            }, true);
        });
        world.SizeFlagsHorizontal = SizeFlags.ExpandFill;

        // A biome's long name beside the seed and REROLL would otherwise widen the whole sheet past the paper.
        world.ClipText = true;
        var line = Row(Heading("World"), world);
        if (IsBiome(_s.Map))
        {
            line.AddChild(Spin(0, int.MaxValue - 1, _s.Seed ?? 1, v => Set(_s with { Seed = v }, false)));
            line.AddChild(Press("REROLL", () => Set(_s with { Seed = Random.Shared.Next(int.MaxValue - 1) }, true)));
            ((Button)line.GetChild(-1)).ThemeTypeVariation = ListRowType;
        }
        else if (ChartsOf(_s.Map).Count > 1)
        {
            int at = ChartIndex(_s);
            line.AddChild(Press($"CHART {at + 1}/{ChartsOf(_s.Map).Count}", () =>
            {
                _chartPick = (at + 1) % ChartsOf(_s.Map).Count;
                Rebuild();
            }));
            ((Button)line.GetChild(-1)).ThemeTypeVariation = ListRowType;
        }

        _doc.AddChild(line);
        if (IsBiome(_s.Map))
        {
            var times = Enum.GetValues<BiomeProfile.SkyTime>();
            var time = Pick(times.Select(t => t.ToString()).ToList(), Array.IndexOf(times, _s.Time), i => Set(_s with { Time = times[i] }, true));
            time.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _doc.AddChild(Row(Heading("Time"), time));
        }

        var kinds = Scenario.WeatherKinds(_s.Map);
        if (kinds.Count > 0)
        {
            var weather = Pick(kinds.Select(WeatherName).ToList(), kinds.ToList().IndexOf(Scenario.WeatherOn(_s.Map, _s.Weather) ?? Scenario.DefaultWeather(_s.Map)),
                i => Set(_s with { Weather = Scenario.WeatherOn(_s.Map, kinds[i]) }, true));
            weather.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _doc.AddChild(Row(Heading("Weather"), weather));
        }

        var jobs = Scenario.Jobs.Where(j => Scenario.CanHost(_s.Map, j)).ToList();
        var job = Pick(jobs.Select(CareerBriefing.Title).ToList(), jobs.IndexOf(_s.Job), i => Set(_s with { Job = jobs[i] }, true));
        job.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _doc.AddChild(Row(Heading("Job"), job));

        _doc.AddChild(Heading("Briefing"));
        var briefing = new TextEdit { Text = _s.Briefing, WrapMode = TextEdit.LineWrappingMode.Boundary, CustomMinimumSize = new Vector2(0f, _fit.Length(70f)) };
        briefing.TextChanged += () => Set(_s with { Briefing = briefing.Text }, false);
        _doc.AddChild(briefing);

        _doc.AddChild(Heading("Hostile", Many(Count(_s.Enemies), "plane")));
        Flights(_s.Enemies, true);
        var zeppelin = new CheckBox { Text = "Zeppelin aloft", ButtonPressed = _s.EnemyZeppelin != null };
        zeppelin.Toggled += on => Set(_s with { EnemyZeppelin = on ? new ScenarioZeppelin(null, null) : null }, true);
        var zeppelinRow = Row(zeppelin);
        if (_s.EnemyZeppelin is { } hull)
        {
            var types = Scenario.ZeppelinTypes.Prepend("any type").ToList();
            zeppelinRow.AddChild(Pick(types, Math.Max(0, types.IndexOf(hull.Type ?? "any type")), i => Set(_s with { EnemyZeppelin = _s.EnemyZeppelin! with { Type = i == 0 ? null : types[i] } }, true)));
            zeppelinRow.AddChild(ShipName(hull, t => Set(_s with { EnemyZeppelin = _s.EnemyZeppelin! with { Name = t } }, false)));
        }

        _doc.AddChild(zeppelinRow);
        var triggers = Enum.GetValues<ReserveTrigger>();
        var trigger = Row(Text("Later waves join when"), Pick(triggers.Select(TriggerName).ToList(), Array.IndexOf(triggers, _s.LaterWavesJoinWhen), i =>
            Set(_s with { LaterWavesJoinWhen = triggers[i], DelaySeconds = triggers[i] == ReserveTrigger.TimeElapsed ? _s.DelaySeconds ?? 90 : null }, true)));
        if (_s.DelaySeconds is { } delay)
        {
            trigger.AddChild(Spin(0, Scenario.MaxDelaySeconds, delay, v => Set(_s with { DelaySeconds = v }, false)));
            trigger.AddChild(Text("s"));
        }

        _doc.AddChild(trigger);
        WaveTriggers();

        _doc.AddChild(Heading("Gang", Many(1 + _s.WingmanSeats.Count, "seat")));
        var any = Planes(null).Prepend("player's pick").ToList();
        int Seat(string? plane) => plane == null ? 0 : Math.Max(0, any.IndexOf(plane));
        _doc.AddChild(Row(Text("Captain"), Pick(any, Seat(_s.CaptainPlane), i => Set(_s with { CaptainPlane = i == 0 ? null : any[i] }, true))));
        for (int n = 0; n < _s.WingmanSeats.Count; n++)
        {
            int seat = n;
            _doc.AddChild(Row(Text($"Wingman {seat + 1}"), Pick(any, Seat(_s.WingmanSeats[seat]), i => Set(_s with { WingmanSeats = With(_s.WingmanSeats, seat, i == 0 ? null : any[i]) }, true)),
                Press("X", () => Set(_s with { WingmanSeats = Without(_s.WingmanSeats, seat) }, true))));
        }

        if (_s.WingmanSeats.Count < MissionGenerator.MaxWingmen && _s.Job != JobType.Duel)
        {
            _doc.AddChild(Press("+ WINGMAN SEAT", () => Set(_s with { WingmanSeats = _s.WingmanSeats.Append(null).ToList() }, true)));
        }

        var gang = new CheckBox { Text = "Gang zeppelin present", ButtonPressed = _s.GangZeppelin != null };
        gang.Toggled += on => Set(_s with { GangZeppelin = on ? new ScenarioZeppelin(null, null) : null }, true);
        _doc.AddChild(gang);

        _doc.AddChild(Heading("Friendly", Many(Count(_s.Allies), "plane")));
        Flights(_s.Allies, false);
        var allied = new CheckBox { Text = "Allied zeppelin aloft", ButtonPressed = _s.AllyZeppelin != null };
        allied.Toggled += on => Set(_s with { AllyZeppelin = on ? new ScenarioZeppelin(null, null) : null }, true);
        var alliedRow = Row(allied);
        if (_s.AllyZeppelin is { } friend)
        {
            alliedRow.AddChild(ShipName(friend, t => Set(_s with { AllyZeppelin = _s.AllyZeppelin! with { Name = t } }, false)));
        }

        _doc.AddChild(alliedRow);

        BuildTools();
        Plaque("< SCENARIOS", Back);
        _save = Press("SAVE", Save);
        _save.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _plaques.AddChild(_save);
        _fly = Press("FLY", () => CheckFlight(_s));
        _fly.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _plaques.AddChild(_fly);
        if (_asking)
        {
            foreach (var child in _plaques.GetChildren())
            {
                _plaques.RemoveChild(child);
                child.QueueFree();
            }

            _save = _fly = null;
            _plaques.AddChild(Text("Leave unsaved?", AlarmColour));
            Plaque("LEAVE", () => { _dirty = false; Back(); });
            Plaque("STAY", () => { _asking = false; Rebuild(); });
        }
    }

    // One side's flights, each a summary line that opens its page, then + FLIGHT; a duel's allies take none.
    private void Flights(IReadOnlyList<ScenarioFlight> flights, bool enemy)
    {
        for (int n = 0; n < flights.Count; n++)
        {
            int index = n;
            var open = Press(Summary(flights[index], enemy), () =>
            {
                _flightPage = (enemy, index);
                Rebuild();
            });
            open.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            open.Alignment = HorizontalAlignment.Left;
            open.ClipText = true;
            var remove = Press("X", () =>
            {
                var list = Without(enemy ? _s.Enemies : _s.Allies, index);
                Set(enemy ? _s with { Enemies = list } : _s with { Allies = list }, true);
            });
            _doc.AddChild(Row(open, remove));
        }

        if (flights.Count < Scenario.MaxFlights && (enemy || _s.Job != JobType.Duel))
        {
            var added = flights.Append(new ScenarioFlight(Planes(null)[0], 1, null, 1, SkillTier.Regular, null)).ToList();
            _doc.AddChild(Press("+ FLIGHT", () => Set(enemy ? _s with { Enemies = added } : _s with { Allies = added }, true)));
        }
    }

    // A flight's line on the order sheet: its wave, count and plane, its pilots and its patrol.
    private string Summary(ScenarioFlight f, bool enemy)
    {
        string text = $"{f.Count.ToString(CultureInfo.InvariantCulture)} x {f.Plane}, {(f.Skill is { } t ? t.ToString() : "stats")}{(f.Ace ? ", ace" : string.Empty)}";
        if (!enemy)
        {
            return text;
        }

        int net = f.Net == null ? -1 : NetsOf(_s).Select(n => n.Net).ToList().IndexOf(f.Net);
        string patrol = f.Net != null ? (net >= 0 ? NetLabel(net) : f.Net)
            : f.Ring == 0 ? "no patrol"
            : $"ring {(f.Ring ?? Scenario.DefaultRing).ToString(CultureInfo.InvariantCulture)}";
        return $"W{f.Wave.ToString(CultureInfo.InvariantCulture)}  {text}, {patrol}";
    }

    // One flight's page: a label column and its fields, grouped as identity, pilots and patrol. < ORDERS or Esc goes back.
    private void BuildFlightPage(bool enemy, int index)
    {
        // The fields' callbacks read the flight as it stands now: the ace's name is written without a rebuild.
        IReadOnlyList<ScenarioFlight> Now() => enemy ? _s.Enemies : _s.Allies;
        void Put(ScenarioFlight flight) => Set(enemy ? _s with { Enemies = With(Now(), index, flight) } : _s with { Allies = With(Now(), index, flight) }, true);

        _doc.AddChild(Heading($"{(enemy ? "Hostile" : "Friendly")} flight {(index + 1).ToString(CultureInfo.InvariantCulture)}"));
        _doc.AddChild(_refusals);
        var militias = Mech3.InstantAction.Militias.Select(m => m.Name).Prepend("no militia").ToList();
        var tiers = Enum.GetNames<SkillTier>().Append("Stats").ToList();
        var f = Now()[index];
        var planes = Planes(f.Militia);
        var fields = new List<(string Group, string Label, Control Field)>
        {
            ("Identity", "Militia", Pick(militias, Math.Max(0, militias.IndexOf(f.Militia ?? "no militia")), i =>
            {
                string? militia = i == 0 ? null : militias[i];
                var allowed = Planes(militia);
                var now = Now()[index];
                Put(now with { Militia = militia, Plane = allowed.Contains(now.Plane) || allowed.Count == 0 ? now.Plane : allowed[0] });
            })),
            ("Identity", "Plane", Pick(planes, Math.Max(0, planes.IndexOf(f.Plane)), i => Put(Now()[index] with { Plane = planes[i] }))),
            ("Identity", "Count", Spin(1, Scenario.MaxCount, f.Count, v => Put(Now()[index] with { Count = v }))),
        };
        if (enemy)
        {
            fields.Add(("Identity", "Wave", Pick(Enumerable.Range(1, Scenario.MaxWave).Select(w => $"wave {w}").ToList(), f.Wave - 1, i => Put(Now()[index] with { Wave = i + 1 }))));
        }

        int tier = f.Skill is { } s ? (int)s : tiers.Count - 1;
        fields.Add(("Pilots", "Skill", Pick(tiers, tier, i => Put(i == tiers.Count - 1
            ? Now()[index] with { Skill = null, Stats = Vector(Enumerable.Repeat<int?>(TierRating[Now()[index].Skill is { } t ? (int)t : 1], CareerWords.PilotStats.Length).ToArray()) }
            : Now()[index] with { Skill = (SkillTier)i, Stats = null }))));
        if (enemy)
        {
            var ace = new CheckBox { ButtonPressed = f.Ace };
            ace.Toggled += on => Put(Now()[index] with { Ace = on, AceName = on ? Now()[index].AceName : null });
            fields.Add(("Pilots", "Ace", ace));
            if (f.Ace)
            {
                var name = new LineEdit { Text = f.AceName ?? string.Empty, MaxLength = Scenario.MaxAceName };
                name.TextChanged += t => Set(_s with { Enemies = With(_s.Enemies, index, _s.Enemies[index] with { AceName = t.Length == 0 ? null : t }) }, false);
                fields.Add(("Pilots", "Ace's name", name));
            }

            Patrol(fields, f, index);
        }

        // A grid a group, the ratings under the pilots; each grid's heading fills its label column, so the columns line up.
        foreach (var group in fields.GroupBy(x => x.Group))
        {
            var grid = new GridContainer { Columns = 2 };
            grid.AddChild(Heading(group.Key));
            grid.AddChild(new Control());
            foreach (var (_, label, field) in group)
            {
                grid.AddChild(Word(label));
                field.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                grid.AddChild(field);
            }

            _doc.AddChild(grid);
            if (group.Key == "Pilots" && f.Stats is { } stats)
            {
                var ratingGrid = new GridContainer { Columns = 4 };
                var ratings = Ratings(stats);
                var choices = Enumerable.Range(0, 10).Select(r => r.ToString(CultureInfo.InvariantCulture)).Prepend("own").ToList();
                for (int r = 0; r < CareerWords.PilotStats.Length; r++)
                {
                    int rating = r;
                    var (_, word, tip) = CareerWords.PilotStats[rating];
                    var name = Text(word);
                    name.MouseFilter = MouseFilterEnum.Pass;
                    var pick = Pick(choices, ratings[rating] is { } v ? v + 1 : 0, i =>
                    {
                        ratings[rating] = i == 0 ? null : i - 1;
                        Put(Now()[index] with { Stats = Vector(ratings) });
                    });
                    name.TooltipText = pick.TooltipText = tip;
                    ratingGrid.AddChild(name);
                    ratingGrid.AddChild(pick);
                }

                _doc.AddChild(ratingGrid);
            }
        }

        BuildTools();
        Plaque("< ORDERS", CloseFlightPage);
    }

    private void CloseFlightPage()
    {
        _flightPage = null;
        Rebuild();
    }

    // A hostile flight's patrol: its ring and radius, none, or a world net by its chart label. A net the world lacks stays listed by its name.
    // The pick rebuilds the page's fields; a radius only redraws, so its field keeps the keyboard and its circle stays lit.
    private void Patrol(List<(string Group, string Label, Control Field)> fields, ScenarioFlight f, int index)
    {
        void Put(Func<ScenarioFlight, ScenarioFlight> edit, bool rebuild) => Set(_s with { Enemies = With(_s.Enemies, index, edit(_s.Enemies[index])) }, rebuild);

        var names = NetsOf(_s).Select(n => n.Net).ToList();
        int known = names.Count;
        if (f.Net != null && !names.Contains(f.Net))
        {
            names.Add(f.Net);
        }

        var items = names.Select((n, k) => k < known ? NetLabel(k) : n).Prepend("no patrol").Prepend("ring").ToList();
        int picked = f.Net != null ? 2 + names.IndexOf(f.Net) : f.Ring == 0 ? 1 : 0;
        var pick = Pick(items, picked, i => Put(now => i == 1 ? now with { Ring = 0, Net = null, Engage = null, Leash = null } : now with { Ring = null, Net = i >= 2 ? names[i - 2] : null }, true));
        fields.Add(("Patrol", "Patrol", pick));
        _patrolPicks.Add((pick.GetPopup(), names.Select(n => (string?)n).Prepend(null).Prepend(null).ToList()));
        if (picked == 0)
        {
            fields.Add(("Patrol", "Ring", Lit(Spin(Scenario.MinRing, Scenario.MaxRing, f.Ring ?? Scenario.DefaultRing, v => Put(now => now with { Ring = v }, false)), Reach.Patrol)));
        }

        if (picked != 1)
        {
            fields.Add(("Patrol", "Engage", Lit(Spin(Scenario.MinReach, Scenario.MaxReach, f.Engage ?? Scenario.DefaultEngage, v => Put(now => now with { Engage = v }, false)), Reach.Engage)));
            fields.Add(("Patrol", "Leash", Lit(Spin(Scenario.MinReach, Scenario.MaxReach, f.Leash ?? Scenario.DefaultLeash, v => Put(now => now with { Leash = v }, false)), Reach.Leash)));
        }

        SpinBox Lit(SpinBox spin, Reach reach)
        {
            var key = (index, reach);
            spin.MouseEntered += () => Light(ref _hoveredReach, key);
            spin.MouseExited += () => Light(ref _hoveredReach, null);
            spin.GetLineEdit().FocusEntered += () => Light(ref _focusedReach, key);
            spin.GetLineEdit().FocusExited += () => Light(ref _focusedReach, null);
            return spin;
        }
    }

    private void Light(ref (int Flight, Reach Reach)? which, (int Flight, Reach Reach)? to)
    {
        if (which != to)
        {
            which = to;
            Compose();
        }
    }

    // Each later wave's own trigger, or the later waves' above. A half- or all-down names the wave it counts.
    private void WaveTriggers()
    {
        var flown = _s.Enemies.Select(f => f.Wave).Distinct().Order().ToList();
        var joins = Enum.GetValues<WaveJoinWhen>();
        var choices = joins.Select(JoinName).Prepend("as later waves").ToList();
        foreach (int wave in flown.Where(w => w > 1))
        {
            var own = _s.Waves?.FirstOrDefault(v => v.Wave == wave);
            var others = flown.Where(w => w != wave).ToList();
            var row = Row(Text($"Wave {wave} joins when"), Pick(choices, own == null ? 0 : 1 + Array.IndexOf(joins, own.JoinWhen), i => SetWave(wave, i == 0 ? null : joins[i - 1] switch
            {
                WaveJoinWhen.TimeElapsed => new ScenarioWave(wave, joins[i - 1], own?.DelaySeconds ?? 90),
                WaveJoinWhen.WaveHalfDown or WaveJoinWhen.WaveAllDown => new ScenarioWave(wave, joins[i - 1], AfterWave: own?.AfterWave ?? flown[flown.IndexOf(wave) - 1]),
                var start => new ScenarioWave(wave, start),
            }, true)));
            if (own?.DelaySeconds is { } delay)
            {
                row.AddChild(Spin(0, Scenario.MaxDelaySeconds, delay, v => SetWave(wave, own with { DelaySeconds = v }, false)));
                row.AddChild(Text("s"));
            }

            if (own?.AfterWave is { } after)
            {
                row.AddChild(Pick(others.Select(w => $"of wave {w}").ToList(), others.IndexOf(after), i => SetWave(wave, own with { AfterWave = others[i] }, true)));
            }

            _doc.AddChild(row);
        }
    }

    private void SetWave(int wave, ScenarioWave? join, bool rebuild)
    {
        var rest = (_s.Waves ?? Array.Empty<ScenarioWave>()).Where(w => w.Wave != wave);
        Set(_s with { Waves = (join == null ? rest : rest.Append(join)).OrderBy(w => w.Wave).ToList() }, rebuild);
    }

    private void Set(Scenario s, bool rebuild)
    {
        // A wave's own trigger leaves with the last flight of its wave or of the wave it counts, as its row does.
        var flown = s.Enemies.Select(f => f.Wave).ToHashSet();
        var waves = s.Waves?.Where(w => flown.Contains(w.Wave) && (w.AfterWave is not { } a || flown.Contains(a))).ToList();
        _s = s with { Waves = waves is { Count: > 0 } ? waves : null };
        Changed(rebuild);
    }

    private void Back()
    {
        if (_flightPage != null && !_asking)
        {
            CloseFlightPage();
            return;
        }

        if (_dirty && !_asking)
        {
            _asking = true;
            Rebuild();
            return;
        }

        (_shown, _asking, _notice, _selected) = (ScenarioEditorView.List, false, null, null);
        Reopen(_id);
    }

    private void Save()
    {
        try
        {
            _id = Library.Save(_id, _s, ModPlanes.Current);
            _dirty = false;
            _notice = null;
            ScenarioLibrary.Current = ScenarioLibrary.Open(ScenarioLibrary.ShippedRoot, Library.PlayerFolder, ModPlanes.Current);
            _picked = Library.Find(_id);
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            _notice = e.Message;
        }

        Rebuild();
    }

    // Under the chart: where the sortie is placed, the marker tools, and the picked marker's position.
    private void BuildTools()
    {
        bool here = _s.Placement == ScenarioPlacement.Here;
        _tools.AddChild(Toggle("SHOW NETS", _showNets, () =>
        {
            _showNets = !_showNets;
            Rebuild();
        }));
        _tools.AddChild(Toggle("PLACED ON THE CHART", here, () => Set(_s with { Placement = ScenarioPlacement.Here }, true)));
        _tools.AddChild(Toggle("GENERATOR PLACES", !here, () => Set(_s with { Placement = ScenarioPlacement.Generated }, true)));
        if (!here)
        {
            return;
        }

        if (!Offered(_tool))
        {
            _tool = Tool.Start;
        }

        foreach (var tool in Enum.GetValues<Tool>().Where(Offered))
        {
            _tools.AddChild(Toggle(ToolName(tool).ToUpperInvariant(), tool == _tool, () =>
            {
                _tool = tool;
                Rebuild();
            }));
        }

        if (_selected is not { } picked)
        {
            return;
        }

        var (x, z) = At(picked)!.Value;
        _tools.AddChild(Word(ToolName(picked.Tool)));
        _tools.AddChild(Word("X"));
        _tools.AddChild(Spin(-Scenario.MaxCoordinate, Scenario.MaxCoordinate, Math.Round(x), v => Move(picked, v, z, true)));
        _tools.AddChild(Word("Z"));
        _tools.AddChild(Spin(-Scenario.MaxCoordinate, Scenario.MaxCoordinate, Math.Round(z), v => Move(picked, x, v, true)));
        if (picked.Tool < Tool.EnemyZeppelin)
        {
            MarkerFields(picked.Index);
        }

        _tools.AddChild(Press("STRIKE OFF", () => Strike(picked)));
    }

    // A marker's own fields: a building's target, a start's or entry's heading and height, an entry's wave.
    private void MarkerFields(int index)
    {
        var m = _s.Markers[index];
        void Put(ScenarioMarker marker, bool rebuild) => Set(_s with { Markers = With(_s.Markers, index, marker) }, rebuild);
        if (m.Kind is ScenarioMarkerKind.Target or ScenarioMarkerKind.Asset)
        {
            var ids = SiteCatalogue.TargetIds;
            _tools.AddChild(Pick(ids.Select(TargetName).ToList(), Math.Max(0, ids.ToList().IndexOf(m.Id ?? ids[0])), i => Put(_s.Markers[index] with { Id = i == 0 ? null : ids[i] }, true)));
        }

        if (m.Kind is ScenarioMarkerKind.Start or ScenarioMarkerKind.Entry)
        {
            _tools.AddChild(Word("Heading"));
            _tools.AddChild(Whole(m.Heading, "centre", v => Put(_s.Markers[index] with { Heading = v }, false)));
            _tools.AddChild(Word("Height"));
            _tools.AddChild(Whole(m.Height, "auto", v => Put(_s.Markers[index] with { Height = v }, false)));
        }

        if (m.Kind == ScenarioMarkerKind.Entry)
        {
            // The waves the flights fly, and the marker's own where no flight flies it, which the loader refuses.
            var waves = Waves(_s).Append(m.Wave ?? 1).Distinct().Order().ToList();
            _tools.AddChild(Pick(waves.Select(w => $"wave {w}").ToList(), waves.IndexOf(m.Wave ?? 1), i => Put(_s.Markers[index] with { Wave = waves[i] == 1 ? null : waves[i] }, true)));
        }
    }

    private bool Offered(Tool tool) => tool switch
    {
        Tool.EnemyZeppelin => _s.EnemyZeppelin != null,
        Tool.AllyZeppelin => _s.AllyZeppelin != null,
        Tool.GangZeppelin => _s.GangZeppelin != null,
        _ => Scenario.Reads(_s.Job, (ScenarioMarkerKind)tool),
    };

    private ScenarioZeppelin? ZeppelinOf(Tool tool) => tool switch
    {
        Tool.EnemyZeppelin => _s.EnemyZeppelin,
        Tool.AllyZeppelin => _s.AllyZeppelin,
        Tool.GangZeppelin => _s.GangZeppelin,
        _ => null,
    };

    private Scenario WithZeppelin(Tool tool, ScenarioZeppelin? zeppelin) => tool switch
    {
        Tool.EnemyZeppelin => _s with { EnemyZeppelin = zeppelin },
        Tool.AllyZeppelin => _s with { AllyZeppelin = zeppelin },
        _ => _s with { GangZeppelin = zeppelin },
    };

    // Where a placed item stands in world X and Z, or null for an unplaced zeppelin.
    private (double X, double Z)? At((Tool Tool, int Index) item) =>
        item.Tool >= Tool.EnemyZeppelin ? ZeppelinOf(item.Tool)?.At : (_s.Markers[item.Index].X, _s.Markers[item.Index].Z);

    // Every placed item: the markers, then each placed zeppelin.
    private IEnumerable<((Tool Tool, int Index) Item, double X, double Z)> Placed(Scenario s)
    {
        for (int i = 0; i < s.Markers.Count; i++)
        {
            yield return (((Tool)s.Markers[i].Kind, i), s.Markers[i].X, s.Markers[i].Z);
        }

        foreach (var (tool, zeppelin) in new[] { (Tool.EnemyZeppelin, s.EnemyZeppelin), (Tool.AllyZeppelin, s.AllyZeppelin), (Tool.GangZeppelin, s.GangZeppelin) })
        {
            if (zeppelin?.At is { } at)
            {
                yield return ((tool, -1), at.X, at.Z);
            }
        }
    }

    private void Move((Tool Tool, int Index) item, double x, double z, bool rebuild)
    {
        x = Math.Round(x);
        z = Math.Round(z);
        Set(item.Tool >= Tool.EnemyZeppelin
            ? WithZeppelin(item.Tool, ZeppelinOf(item.Tool)! with { At = (x, z) })
            : _s with { Markers = With(_s.Markers, item.Index, _s.Markers[item.Index] with { X = x, Z = z }) }, rebuild);
    }

    private void Strike((Tool Tool, int Index) item)
    {
        _selected = null;
        Set(item.Tool >= Tool.EnemyZeppelin ? WithZeppelin(item.Tool, ZeppelinOf(item.Tool)! with { At = null }) : _s with { Markers = Without(_s.Markers, item.Index) }, true);
    }

    // A placement: the tool's marker where clicked, moving the one a kind holds once and a zeppelin's own; it is then the picked item.
    private void Put(double x, double z)
    {
        if (_tool >= Tool.EnemyZeppelin)
        {
            _selected = (_tool, -1);
            Move(_selected.Value, x, z, true);
            return;
        }

        var kind = (ScenarioMarkerKind)_tool;
        // A new entry brings in the first wave with none; with every wave entered it moves the first wave's.
        var entered = _s.Markers.Where(m => m.Kind == ScenarioMarkerKind.Entry).Select(m => m.Wave ?? 1).ToHashSet();
        int wave = kind == ScenarioMarkerKind.Entry ? Waves(_s).Where(w => !entered.Contains(w)).DefaultIfEmpty(Waves(_s)[0]).First() : 1;
        int held = Single.Contains(kind) ? _s.Markers.ToList().FindIndex(m => m.Kind == kind && (m.Wave ?? 1) == wave) : -1;
        if (held < 0 && _s.Markers.Count >= Scenario.MaxMarkers)
        {
            return;
        }

        var marker = held >= 0 ? _s.Markers[held] with { X = Math.Round(x), Z = Math.Round(z) }
            : new ScenarioMarker(kind, Math.Round(x), Math.Round(z), Wave: wave == 1 ? null : wave);
        _selected = ((Tool)kind, held >= 0 ? held : _s.Markers.Count);
        Set(_s with { Markers = held >= 0 ? With(_s.Markers, held, marker) : _s.Markers.Append(marker).ToList() }, true);
    }

    private void MapInput(InputEvent @event)
    {
        if (_shown != ScenarioEditorView.Orders || _s.Placement != ScenarioPlacement.Here || ChartOf(_s) is not { } chart)
        {
            return;
        }

        var map = CareerSortiePage.MapWindow;
        (float X, float Y) Board(Vector2 local) => (map.X + (local.X / _fit.Scale), map.Y + (local.Y / _fit.Scale));
        (Tool Tool, int Index)? Hit((float X, float Y) at) => Placed(_s)
            .Select(p => (p.Item, Board: chart.ToBoard(p.X, p.Z)))
            .Where(p => p.Board is { } b && ((b.X - at.X) * (b.X - at.X)) + ((b.Y - at.Y) * (b.Y - at.Y)) <= HitRadius * HitRadius)
            .Select(p => ((Tool, int)?)p.Item).LastOrDefault();
        switch (@event)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } press:
                var at = Board(press.Position);
                if (Hit(at) is { } hit)
                {
                    _selected = hit;
                    _dragging = true;
                    Rebuild();
                }
                else if (chart.ToWorld(at.X, at.Y) is { } world)
                {
                    Put(world.X, world.Z);
                }

                break;
            case InputEventMouseMotion motion when _dragging && _selected is { } dragged:
                var to = Board(motion.Position);
                if (chart.ToWorld(to.X, to.Y) is { } there)
                {
                    Move(dragged, there.X, there.Z, false);
                }

                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } when _dragging:
                _dragging = false;
                Rebuild();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } strike:
                if (Hit(Board(strike.Position)) is { } doomed)
                {
                    Strike(doomed);
                }

                break;
        }
    }

    // ---------- the chart ----------
    private IReadOnlyList<EscapeMap> ChartsOf(string chapter)
    {
        if (_charts.TryGetValue(chapter, out var charts))
        {
            return charts;
        }

        try
        {
            var escape = EscapeDialog.Load(_data.Zrdr, EscapeDialog.CampaignFile);
            charts = CampaignSequence.Load(_data.Zrdr)
                .Where(m => string.Equals(m.ChapterFolder, chapter, StringComparison.OrdinalIgnoreCase))
                .Select(m => escape.Find(EscapeDialog.CampaignKey(m.Campaign, m.Mission))?.Map)
                .OfType<EscapeMap>().DistinctBy(m => (m.Bitmap, m.World)).ToList();
        }
        catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException)
        {
            Log.Warn("ui", $"scenario editor: no charts for {chapter} ({e.Message})");
            charts = Array.Empty<EscapeMap>();
        }

        _charts[chapter] = charts;
        return charts;
    }

    // The chapter chart shown: the one picked, else the one that shows the most of the scenario's placed items, the first on a tie.
    private int ChartIndex(Scenario s)
    {
        var charts = ChartsOf(s.Map);
        if (_chartPick is { } pick && pick < charts.Count)
        {
            return pick;
        }

        var placed = Placed(s).ToList();
        return charts.Select((m, i) => (i, Count: placed.Count(p => Framed((m, null)).ToBoard(p.X, p.Z) != null)))
            .OrderByDescending(c => c.Count).Select(c => c.i).FirstOrDefault();
    }

    // The chart of `s`'s world, or null with none yet: a generated map is asked for here and drawn a frame later.
    private Chart? ChartOf(Scenario s)
    {
        if (!IsBiome(s.Map))
        {
            var charts = ChartsOf(s.Map);
            return charts.Count > 0 ? Framed((charts[ChartIndex(s)], null)) : null;
        }

        var key = (s.Map, s.Seed ?? 0);
        if (_generated.TryGetValue(key, out var drawn))
        {
            return drawn;
        }

        _pending = key;
        return null;
    }

    // The nets a flight of `s` may patrol, as its flown catalogue holds them: a chapter's routes, a generated world's lanes and bases.
    private IReadOnlyList<RouteSite> NetsOf(Scenario s)
    {
        var key = (s.Map, s.Seed ?? 0);
        if (_nets.TryGetValue(key, out var nets))
        {
            return nets;
        }

        try
        {
            // shortcut: solved without a contract's pins, which can move a base net; solve with them if a listed net goes missing in flight.
            nets = IsBiome(s.Map) ? GeneratedSites.From(GeneratedSites.Solve(s.Map, key.Item2)).Routes
                : CareerSorties.HarvestSites(s.Map, _data).Routes;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException)
        {
            Log.Warn("ui", $"scenario editor: no nets for {s.Map} ({e.Message})");
            nets = Array.Empty<RouteSite>();
        }

        _nets[key] = nets;
        return nets;
    }

    // The world's nets, faded and labelled as the flight rows pick them. A net a flight patrols is in the enemy's red.
    // Each ringed flight's ring is drawn about its wave's entry, a later wave with none about its hub where the editor knows it (Hub).
    // Fainter circles mark each patrolling flight's engage range and leash.
    private void ComposeNets(BoardLayers layers, Chart chart, Scenario s)
    {
        var nets = NetsOf(s);
        var patrolled = s.Enemies.Select(f => f.Net).OfType<string>().ToHashSet(StringComparer.Ordinal);
        for (int k = 0; k < nets.Count; k++)
        {
            var net = nets[k];
            bool flown = patrolled.Contains(net.Net), hovered = net.Net == _hoverNet;
            if (!_showNets && !hovered)
            {
                continue;
            }

            var ink = hovered ? Hover : flown ? CareerLogbookChrome.Alarm : CareerLogbookChrome.Faded;
            foreach (var (a, b) in net.Edges)
            {
                // A dark rim one pixel each side keeps a faded net readable on pale ground.
                Stroke(net.Points[a].X, net.Points[a].Z, net.Points[b].X, net.Points[b].Z, Rim, 0.8f, 4f);
                Stroke(net.Points[a].X, net.Points[a].Z, net.Points[b].X, net.Points[b].Z, ink, flown || hovered ? 1f : 0.6f, 2f);
            }

            if (chart.ToBoard(net.Centre.X, net.Centre.Z) is { } at)
            {
                float type = ChromeType.Size(ChromeSize.Note);
                layers.Lines.Add(new BoardLine(NetLabel(k), at.X - 20f, at.Y - (type / 2f), 40f, type, BoardInk.Row, Justify: BoardJustify.Center, Bold: true,
                    Colour: ink));
            }
        }

        // Each patrolling flight's ring solid, its engage range dashed and its leash dotted, each labelled at its top. The circle whose
        // field has the pointer or the keyboard is lit, with SHOW NETS off too.
        var hub = Hub(s);
        var lit = _hoveredReach ?? _focusedReach;
        for (int i = 0; i < s.Enemies.Count; i++)
        {
            var f = s.Enemies[i];
            if (f.Ring == 0 || (!_showNets && lit?.Flight != i))
            {
                continue;
            }

            double x, z, extent;
            if (f.Net != null)
            {
                if (nets.FirstOrDefault(n => n.Net == f.Net) is not { } net)
                {
                    continue;
                }

                // shortcut: a circle bounding the net, though the leash is measured from its nearest edge; draw the offset outline if a long lane misleads.
                (x, z) = (net.Centre.X, net.Centre.Z);
                extent = net.Points.Max(p => Math.Sqrt(((p.X - x) * (p.X - x)) + ((p.Z - z) * (p.Z - z))));
            }
            else if (s.Placement == ScenarioPlacement.Here
                && s.Markers.FirstOrDefault(m => m.Kind == ScenarioMarkerKind.Entry && (m.Wave ?? 1) == f.Wave) is { } entry)
            {
                // The generator places the waves of a generated placement, not its entries.
                (x, z, extent) = (entry.X, entry.Z, f.Ring ?? Scenario.DefaultRing);
                Circle(x, z, extent, Reach.Patrol);
            }
            else if (f.Wave > 1 && hub is { } at)
            {
                (x, z, extent) = (at.X, at.Z, f.Ring ?? Scenario.DefaultRing);
                Circle(x, z, extent, Reach.Patrol);
            }
            else
            {
                continue;
            }

            Circle(x, z, extent + (f.Engage ?? Scenario.DefaultEngage), Reach.Engage);
            Circle(x, z, extent + (f.Leash ?? Scenario.DefaultLeash), Reach.Leash);

            void Circle(double cx, double cz, double radius, Reach reach)
            {
                bool on = lit == (i, reach);
                var ink = on ? Hover : CareerLogbookChrome.Alarm;
                float alpha = on ? 1f : reach switch { Reach.Patrol => 1f, Reach.Engage => 0.8f, _ => 0.65f };

                // 96 arcs: every one drawn solid, two of every three dashed, one of every three dotted, each over the rim.
                const int segments = 96;
                for (int k = 0; k < segments; k++)
                {
                    if ((reach == Reach.Engage && k % 3 == 2) || (reach == Reach.Leash && k % 3 != 0))
                    {
                        continue;
                    }

                    double a0 = k * Math.Tau / segments, a1 = (k + 1) * Math.Tau / segments;
                    var (x0, z0, x1, z1) = (cx + (radius * Math.Sin(a0)), cz + (radius * Math.Cos(a0)), cx + (radius * Math.Sin(a1)), cz + (radius * Math.Cos(a1)));
                    Stroke(x0, z0, x1, z1, Rim, 0.8f * alpha, on ? 5f : 4f);
                    Stroke(x0, z0, x1, z1, ink, alpha, on ? 3f : 2f);
                }

                if (chart.ToBoard(cx, cz - radius) is { } top)
                {
                    float type = ChromeType.Size(ChromeSize.Note);
                    layers.Lines.Add(new BoardLine(reach switch { Reach.Patrol => "patrol", Reach.Engage => "engage", _ => "leash" }, top.X - 40f, top.Y - type - 2f, 80f, type,
                        BoardInk.Row, Justify: BoardJustify.Center, Bold: on, Colour: ink));
                }
            }
        }

        void Stroke(double x0, double z0, double x1, double z1, BoardTint ink, float alpha, float width = 2f)
        {
            if (chart.ToBoard(x0, z0) is { } p && chart.ToBoard(x1, z1) is { } q)
            {
                layers.Strokes.Add(new BoardStroke(p.X, p.Y, q.X, q.Y, ink.R, ink.G, ink.B, alpha) { Width = width });
            }
        }
    }

    // The table, the sortie sheet with the shown scenario's chart and its pins, and the clipboard.
    private void Compose()
    {
        if (_view == null)
        {
            return;
        }

        var s = Shown;
        var layers = new BoardLayers { AuthoredWidth = BoardFit.WideWidth };
        CareerLogbookChrome.ComposeTable(null, layers);
        // The table's compass would stand under the plaques, so it moves along its plank beside the tools. Plain wood from the
        // same plank covers it, and its own square of the art is laid again.
        var table = new BoardArt(BoardArtLibrary.Loose, CareerLogbookChrome.ArtPath("table"));
        layers.Backdrop.Add(new BoardPicture(table, CompassAt.X, CompassAt.Y, Width: CompassSize, Height: CompassSize,
            Crop: new BoardCrop(CompassPlain, CompassAt.Y * 2f, CompassSize * 2f, CompassSize * 2f)));
        layers.Backdrop.Add(new BoardPicture(table, CompassTo, CompassAt.Y, Width: CompassSize, Height: CompassSize,
            Crop: new BoardCrop(CompassAt.X * 2f, CompassAt.Y * 2f, CompassSize * 2f, CompassSize * 2f)));
        var sheet = CareerSortiePage.ComposeSheet(null, s != null ? WorldName(s.Map) : null, 1f, (_, _) => { });
        if (s != null && ChartOf(s) is { } chart)
        {
            // Under the sheet's paper art, as the sortie pages lay their map.
            sheet.Pictures.Insert(0, chart.Picture);
            if (_showNets || _hoverNet != null || (_hoveredReach ?? _focusedReach) != null)
            {
                ComposeNets(sheet, chart, s);
            }

            if (s.Placement == ScenarioPlacement.Here)
            {
                ComposePins(sheet, chart, s);
            }
        }

        layers.AddPage(sheet, 0f);
        CareerClipboard<ScenarioEditorView>.LayBoard(layers);
        _view.Show(new ComposedBoard(layers.Pictures, layers.Strokes, layers.Lines, layers.Plaques, layers.Notes,
            backdrop: layers.Backdrop, fills: layers.Fills, overlays: layers.Overlays)
        {
            AuthoredWidth = layers.AuthoredWidth,
        }, BoardPalette.Paper, string.Empty, string.Empty);
    }

    // Every placed item as a pin, the enemy's red, and a ring round the picked one. The route is pencilled through the
    // waypoints, checkpoints and drop in order.
    private void ComposePins(BoardLayers layers, Chart chart, Scenario s)
    {
        var route = s.Markers.Where(m => m.Kind is ScenarioMarkerKind.Waypoint or ScenarioMarkerKind.Checkpoint or ScenarioMarkerKind.Drop)
            .Select(m => chart.ToBoard(m.X, m.Z)).OfType<(float X, float Y)>().ToList();
        for (int i = 1; i < route.Count; i++)
        {
            CareerSortieBriefing.Dashes(layers, route[i - 1], route[i], PinSize / 2f, PinSize / 2f);
        }

        int waypoints = 0, checkpoints = 0;
        foreach (var (item, x, z) in Placed(s))
        {
            string label = item.Tool switch
            {
                Tool.Waypoint => (++waypoints).ToString(CultureInfo.InvariantCulture),
                Tool.Checkpoint => "C" + (++checkpoints).ToString(CultureInfo.InvariantCulture),
                >= Tool.EnemyZeppelin => "Z",
                Tool.Entry => "E" + (s.Markers[item.Index].Wave ?? 1).ToString(CultureInfo.InvariantCulture),
                _ => item.Tool.ToString()[..1],
            };
            if (chart.ToBoard(x, z) is not { } at)
            {
                continue;
            }

            bool enemy = item.Tool is Tool.Entry or Tool.Target or Tool.EnemyZeppelin;
            CareerSortieBriefing.Pin(layers, enemy ? "pin_threat" : "pin_objective", at.X, at.Y, PinSize, label);
            if (_shown == ScenarioEditorView.Orders && _selected == item)
            {
                for (int k = 0; k < RingSegments; k++)
                {
                    double a0 = k * Math.Tau / RingSegments, a1 = (k + 0.6) * Math.Tau / RingSegments;
                    layers.Strokes.Add(new BoardStroke(at.X + (RingRadius * (float)Math.Cos(a0)), at.Y + (RingRadius * (float)Math.Sin(a0)),
                        at.X + (RingRadius * (float)Math.Cos(a1)), at.Y + (RingRadius * (float)Math.Sin(a1)), CareerLogbookChrome.Alarm.R, CareerLogbookChrome.Alarm.G, CareerLogbookChrome.Alarm.B));
                }
            }
        }
    }

    // A chart in the sheet's window: its picture, and the world rectangle under it in an escape window's terms (Y is -Z).
    private sealed record Chart(BoardPicture Picture, float X0, float Y0, float X1, float Y1)
    {
        public (float X, float Y)? ToBoard(double x, double z)
        {
            double u = (x - X0) / (X1 - X0), v = (-z - Y0) / (Y1 - Y0);
            return u is >= 0 and <= 1 && v is >= 0 and <= 1 ? (Picture.X + (float)(u * Picture.Width), Picture.Y + (float)(v * Picture.Height)) : null;
        }

        public (double X, double Z)? ToWorld(float px, float py)
        {
            double u = (px - Picture.X) / Picture.Width, v = (py - Picture.Y) / Picture.Height;
            return u is >= 0 and <= 1 && v is >= 0 and <= 1 ? (X0 + (u * (X1 - X0)), -(Y0 + (v * (Y1 - Y0)))) : null;
        }
    }
}
