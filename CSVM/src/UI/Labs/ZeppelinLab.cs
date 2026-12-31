using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Display;
using CSVM.Flight.Ai;
using CSVM.Flight.Airframe;
using CSVM.Flight.Camera;
using CSVM.Flight.Rigs;
using CSVM.Flight.Weapons;
using CSVM.Mech3;
using CSVM.Mech3.Anim;
using CSVM.Mech3.Generated;
using CSVM.Session.Career;
using CSVM.Session.InstantAction;
using CSVM.Session.World;
using CSVM.UI.Boards;
using CSVM.UI.Overlays;
using CSVM.Utils;
using Godot;
using static System.FormattableString;

namespace CSVM.UI.Labs;

/// <summary>
/// The zeppelin lab (Shift+F7), built over the one still hull <c>--zeppelin-lab</c> stands on the empty stage and open at
/// launch. A panel down the right edge picks the hull, plays its animations, destroys its parts, works its hooks and sets
/// it fighting. The hooks take the flown plane as a boarding's do. Respawn rebuilds the session and reads the class files and baked models again,
/// so it shows a bake made while the game runs.
/// Module entry: docs/architecture/UI.md on src/UI/Labs/ZeppelinLab.cs.
/// </summary>
public sealed partial class ZeppelinLab : Node
{
    private const float ReadoutPeriod = 0.1f;

    // The speed a plane is put on an approach at and leaves a hook at, inside the hook-on volume's band. TUNE.
    private const float ApproachSpeedMps = 80f;

    // The lever it has there, which about keeps that speed. TUNE.
    private const float ApproachThrottle = 0.4f;

    // How far under the hook the plane is sent, since the hook-on volume is a cone's lower half. TUNE.
    private const float ApproachUnderM = 8f;

    // How far off the hull the free camera starts, when the plane's view was farther. TUNE.
    private const float LookFromM = 350f;

    // How far along a hook's approach the plane is put, as a share of its length. TUNE.
    private const float ApproachShare = 0.98f;

    // How far astern of the deck, and over it, the plane is put on the deck's approach. TUNE.
    private const float DeckFromM = 150f;
    private const float DeckOverM = 18f;

    private static readonly (string Text, string? Value)[] WearStates = { ("Owner's", null), ("Factory new", "0"), ("In service", "1"), ("Worn", "2"), ("Run down", "3") };
    private static readonly (string Text, string? Value)[] GunRates = { ("Original", null), ("Half a plane's", "0.5"), ("A plane's", "1") };
    private static readonly (string Text, string? Value)[] Fittings = CargoHull.FittingNames
        .Select(f => (char.ToUpperInvariant(f[0]) + f[1..] + (f == Boarding.DeckPart ? string.Empty : " crane"), (string?)f)).ToArray();

    private static readonly Color Amber = new(1f, 0.93f, 0.35f);

    // The free view a respawn hands the next session, so two hulls compare from one eye. Taken once.
    private static (Vector3 Eye, float Yaw, float Pitch)? _carriedView;

    private readonly AnimRuntime _world;
    private readonly Node3D? _hull;
    private readonly FlightController _plane;
    private readonly Camera3D _camera;
    private readonly Action _restart;
    private readonly ZeppelinRuntime? _zeppelins;
    private readonly ZeppelinHooks? _hooks;
    private readonly ModelAnimations? _animations;
    private readonly Node3D? _deck;
    private readonly List<string> _cranes = new();
    private readonly HashSet<string> _atEnd = new(StringComparer.Ordinal);
    private readonly HashSet<HullHook> _swungOut = new();
    private readonly Dictionary<DestructibleRegistry.Instance, string> _names = new();
    private readonly List<(DestructibleRegistry.Instance Part, Button Button)> _buttons = new();

    private HullHook? _called;
    private Choice _pick;
    private bool _paced;
    private CanvasLayer? _layer;
    private OptionButton? _paint;
    private Label? _readout;
    private CheckBox? _freeCamera;
    private CheckBox? _fight;
    private OptionButton? _gunRate;
    private CheckBox? _colliders;
    private ColliderOverlay? _overlay;
    private SpectatorCamera? _spectator;
    private HullHook? _left;
    private Vector3 _heldVelocity;
    private float _heldThrottle;
    private PlaneDamage? _heldDamage;

    // A hook-on reeling the plane in from where the hook took it, and a release's fall clear, each with its sim seconds.
    private (Transform3D From, float T)? _reel;
    private (Vector3 From, Vector3 Leave, float T)? _drop;
    private float _readoutTimer;

    // The plane let go off the deck, which takes it again only once it has left the deck's approach.
    private bool _offDeck;
    private string _note = "";

    /// <summary>A lab over <paramref name="hull"/> as <paramref name="built"/> names it, null where that hull could not be
    /// built, with <paramref name="plane"/> and its <paramref name="camera"/>. <paramref name="restart"/> rebuilds the session.
    /// <paramref name="zeppelins"/> runs the hull's guns.</summary>
    public ZeppelinLab(AnimRuntime world, Node3D? hull, Choice built, FlightController plane, Camera3D camera, Action restart, ZeppelinRuntime? zeppelins = null)
    {
        (_world, _hull, _plane, _camera, _restart, _zeppelins) = (world, hull, plane, camera, restart, zeppelins);

        // A flag may name a class or an owner there is none of. The pickers then stand on their first.
        _pick = built with
        {
            Class = ZeppelinCatalogue.Shipped.Classes.ContainsKey(built.Class) || Spec.WorldSpec.OriginalZeppelin(built.Class) != null ? built.Class : ZeppelinCatalogue.Shipped.Classes.Keys.Order(StringComparer.Ordinal).First(),
            Owner = (Owners.FirstOrDefault(f => f.Id == built.Owner) ?? Owners[0]).Id,
        };
        if (hull != null)
        {
            // A hull built to land is boarded on its deck in place of its crane, as a raid asked for the deck boards it.
            _deck = CargoHull.DeckPointOf(hull, world);
            _hooks = _deck == null ? ZeppelinHooks.Of(hull, world) : null;
            _animations = ModelAnimations.Of(hull);
            _cranes.AddRange(ZeppelinRigger.Hooks(hull).Select(h => h.Animation).OfType<string>());

            // Every turret is built of nodes of the same names, so parts of one name are numbered.
            foreach (var same in world.Destructibles.All.Where(p => hull.IsAncestorOf(p.DamageNode)).GroupBy(OwnPart).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                int n = 0;
                foreach (var part in same)
                    _names[part] = same.Skip(1).Any() ? $"{same.Key} {++n}" : same.Key;
            }
        }

        Name = "zeppelin_lab";
    }

    /// <summary>The owners a hull can be built for: the factions of the table and the gang's own Fortune Hunters.</summary>
    public static IReadOnlyList<Faction> Owners => Factions.Shipped.All.Append(CargoHull.Gang).ToList();

    /// <summary>The hull a respawn asked for, which outranks the flag's own. Null until one has.</summary>
    public static Choice? Asked { get; internal set; }

    /// <summary>The <c>--debug-zeppelin-lab</c> tokens, run in order on the first sim step of a launch, never after a respawn.</summary>
    public string? Script { get; set; }

    /// <summary>Whether a hook takes the plane as it flies on. Off, the cranes only swing by hand.</summary>
    public bool HooksLive { get; set; } = true;

    /// <summary>The hook the plane hangs on, null while it flies.</summary>
    public HullHook? HookedOn { get; private set; }

    /// <summary>Whether the plane stands touched down on the hull's landing deck.</summary>
    public bool OnDeck { get; private set; }

    /// <summary>Whether the hull lands a plane on its deck (<see cref="CargoHull.DeckPointOf"/>).</summary>
    public bool Decked => _deck != null;

    /// <summary>Whether the free camera has the view, the plane held where it was.</summary>
    public bool Looking => _spectator != null;

    /// <summary>Whether the hull fights the plane, by <see cref="Fight"/> or turned by the plane's own fire.</summary>
    public bool Fighting => Parts.Any(p => p.Team == InstantActionRuntime.EnemyTeam);

    /// <summary>The hull's hooks, empty where it shows none.</summary>
    public IReadOnlyList<HullHook> Hooks => _hooks?.All ?? Array.Empty<HullHook>();

    /// <summary>The hull's animations besides its cranes', which its hooks swing or which stand hidden.</summary>
    public IReadOnlyList<string> Animations =>
        _animations?.Names.Except(_cranes).ToList() ?? new List<string>();

    /// <summary>Every damage pool standing on the hull, by name.</summary>
    public IReadOnlyCollection<DestructibleRegistry.Instance> Parts => _names.Keys;

    // Built after the lab, so looked up on use.
    private ColliderOverlay? Overlay => _overlay ??= GetParent()?.GetChildren().OfType<ColliderOverlay>().FirstOrDefault();

    public override void _Ready()
    {
        Toggle();
        if (_carriedView is { } view)
        {
            _carriedView = null;
            Look(true);
            _spectator!.Pose = view;
        }
    }

    public override void _ExitTree() => MouseCapture.Panel(this, false);

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F7, ShiftPressed: true })
        {
            Toggle();
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!_paced)
            PaceGuns(_pick.GunRate);
        if (Script is { } script)
        {
            Script = null;
            if (Asked == null)
                Run(script);
        }

        Step();
    }

    public override void _Process(double delta)
    {
        _readoutTimer += (float)delta;
        if (_readoutTimer >= ReadoutPeriod && _layer?.Visible == true)
        {
            _readoutTimer = 0f;
            Refresh();
        }
    }

    /// <summary>Shows or hides the panel, building it on the first open.</summary>
    public void Toggle()
    {
        if (_layer == null)
            BuildUi();
        _layer!.Visible = !_layer.Visible;
        MouseCapture.Panel(this, _layer.Visible);
        Refresh();
    }

    /// <summary>Plays <paramref name="animation"/> toward the end it does not stand at.</summary>
    public void Play(string animation)
    {
        bool backward = !_atEnd.Add(animation);
        if (backward)
            _atEnd.Remove(animation);
        _animations?.Play(animation, backward);
        Log.Info("ui", $"zeppelin lab: {animation} plays {(backward ? "backward" : "forward")}");
    }

    /// <summary>Spends <paramref name="part"/>'s whole pool through the path a weapon's hit takes.</summary>
    public void Destroy(DestructibleRegistry.Instance part)
    {
        _world.DamageAt(part.DamageNode, (part.MaxHealth * 2f) + 1f, _plane.PlayerIndex);
        Log.Info("ui", $"zeppelin lab: {_names[part]} {part.Status}");
    }

    /// <summary>Sets the hull on the enemy team with its broadside engaged, or neutral with it stowed, where the plane's fire
    /// turns it again.</summary>
    public void Fight(bool on)
    {
        if (_hull == null || _zeppelins?.NodeAt(0) is not { } node)
            return;
        _zeppelins.SetTeam(node, on ? InstantActionRuntime.EnemyTeam : AimAssist.NeutralTeam);
        _zeppelins.SetCannonsEngaged(node, on, "the zeppelin lab");
        if (!on)
            _zeppelins.TurnOnFire(node, InstantActionRuntime.EnemyTeam);
        Log.Info("ui", $"zeppelin lab: {node} {(on ? "fights" : "holds its fire")}");
    }

    /// <summary>Fires every gun turret at <paramref name="share"/> of the rate the plane's own gun of its calibre fires at, 0 for
    /// the turret's own rate. A flak turret has no calibre and keeps its own.</summary>
    public void PaceGuns(float share)
    {
        (_paced, _pick) = (true, _pick with { GunRate = share });
        var parts = new List<HullPart>();
        if (_zeppelins?.LiveCount > 0)
            _zeppelins.CollectHullParts(0, parts);
        if (_plane.Stats is { } stats)
        {
            int paced = TurretController.PaceAsPlaneGuns(parts.Select(p => p.Source).OfType<TurretController>(), share, stats.GunRefireSeconds);
            Log.Info("ui", $"zeppelin lab: {paced} gun turret(s) at {(share > 0f ? $"{share:0.##} of a plane's rate" : "their own rate")}");
        }
    }

    /// <summary>Swings <paramref name="hook"/>'s crane out and keeps it out, or lets it stow.</summary>
    public void Swing(HullHook hook)
    {
        if (!_swungOut.Add(hook))
            _swungOut.Remove(hook);
    }

    /// <summary>Puts the plane in flight on <paramref name="hook"/>'s approach, its nose on the hook, and swings its crane out
    /// until the plane is released.</summary>
    public void PutOnApproach(HullHook hook)
    {
        if (_hooks == null)
            return;
        Look(false);
        Release();
        (_drop, _called) = (null, hook);
        var dock = _hooks.Frame(hook);
        dock.Origin += Vector3.Down * ApproachUnderM;
        var from = dock * (hook.Approach.From.Normalized() * (hook.Approach.StartM * ApproachShare));
        _left = null;
        _plane.Activate(from, dock.Origin, (dock.Origin - from).Normalized() * ApproachSpeedMps, launchThrottle: ApproachThrottle);
        Log.Info("ui", $"zeppelin lab: the plane is put on the {hook.Kind}'s approach, {from.DistanceTo(dock.Origin):0} m out");
    }

    /// <summary>Puts the plane in flight astern of the landing deck and over it, its nose on the touchdown.</summary>
    public void PutOnDeck()
    {
        if (_deck == null)
            return;
        Look(false);
        Release();
        (_drop, _offDeck) = (null, false);
        var touch = Boarding.Touchdown(_deck.GlobalTransform);
        var from = touch * new Vector3(0f, DeckOverM, DeckFromM);
        _plane.Activate(from, touch.Origin, (touch.Origin - from).Normalized() * ApproachSpeedMps, launchThrottle: ApproachThrottle);
        Log.Info("ui", $"zeppelin lab: the plane is put on the deck's approach, {from.DistanceTo(touch.Origin):0} m out");
    }

    /// <summary>Lets the plane go off its hook, where the raid's crane lets it go (<see cref="CargoHull.LetGoDepth"/>). It falls
    /// clear of the hull, then flies ahead with it (<see cref="ZeppelinHooks.Drop"/>). Off the deck it flies on from over it.</summary>
    public void Release()
    {
        _called = null;
        if (OnDeck)
        {
            Look(false);
            (OnDeck, _reel, _offDeck) = (false, null, true);
            var lift = Boarding.Touchdown(_deck!.GlobalTransform).TranslatedLocal(Vector3.Up * Boarding.DeckLiftM);
            _plane.PlaceHeld(lift.Origin, lift.Origin - lift.Basis.Z);
            _plane.ReleaseHeld(-lift.Basis.Z.Normalized() * ApproachSpeedMps, ApproachThrottle);
            Log.Info("ui", $"zeppelin lab: the plane leaves the deck");
            return;
        }

        if (HookedOn is not { } hook)
            return;
        Look(false);
        (_left, HookedOn, _reel) = (hook, null, null);
        _hooks!.Hang(false);
        Mooring.SwingHook(_world, false);
        var from = hook.Point.GlobalPosition + (Vector3.Down * CargoHull.LetGoDepth(_hull!, hook, _plane));
        _drop = (from, -_hooks.Frame(hook).Basis.Z.Normalized() * ApproachSpeedMps, 0f);
        Log.Info("ui", $"zeppelin lab: the plane drops off the {hook.Kind}");
    }

    /// <summary>Gives the view to a free camera at most <paramref name="from"/> metres off the hull and holds the plane where it is,
    /// or gives both back. The held plane is unhurt by fire, so a fighting hull can be watched.</summary>
    public void Look(bool on, float from = LookFromM)
    {
        if (on == Looking)
            return;
        if (on)
        {
            if (HookedOn == null && !OnDeck)
            {
                (_heldVelocity, _heldThrottle) = (_drop is { } d ? ZeppelinHooks.Drop(d.From, d.Leave, d.T).Velocity : _plane.WorldVelocity, _drop != null ? ApproachThrottle : _plane.Throttle);
                _drop = null;
                _plane.Held = true;
                _plane.PlaceHeld(_plane.WorldPosition, _plane.WorldPosition - _plane.Attitude.Z);
            }

            (_heldDamage, _plane.Damage) = (_plane.Damage, null);
            _plane.CameraOwned = true;
            _plane.SetViewedFromOutside(true);
            var at = _hull?.GlobalPosition ?? _plane.WorldPosition;
            _spectator = new SpectatorCamera(_camera, at + (_camera.GlobalPosition - at).LimitLength(from), at) { Name = "zeppelin_lab_freecam", ShowReadout = false };
            AddChild(_spectator);
            return;
        }

        _spectator!.QueueFree();
        _spectator = null;
        _plane.Damage = _heldDamage;
        _plane.CameraOwned = false;
        _plane.SetViewedFromOutside(false);
        if (HookedOn == null && !OnDeck)
            _plane.ReleaseHeld(_heldVelocity, _heldThrottle);
    }

    /// <summary>Rebuilds the session on <paramref name="pick"/>, its class file and baked model read again. A class file that
    /// does not parse is refused in the readout and nothing is rebuilt.</summary>
    public bool Respawn(Choice pick)
    {
        try
        {
            ZeppelinCatalogue.Shipped = ZeppelinCatalogue.Load(ZeppelinCatalogue.Folder);
        }
        catch (Exception e) when (e is InvalidDataException or IOException)
        {
            _note = e.Message;
            Log.Warn("ui", $"zeppelin lab: {e.Message}; nothing is rebuilt");
            return false;
        }

        GeneratedModels.Forget();
        CargoHull.Forget();
        Asked = pick;
        _carriedView = _spectator?.Pose;
        Log.Info("ui", $"zeppelin lab: respawns {pick}");
        _restart();
        return true;
    }

    /// <summary>One sim step of the hooks and the deck. A crane stands out from its "Plane to approach" until the plane is released, or while a hand swung it. A
    /// ready one takes a plane in its hook-on volume and reels it in. The deck takes one on its approach and sets it down.
    /// The hook or deck just left takes none until the plane is out of that volume. A released plane falls clear, then flies.</summary>
    internal void Step(float dt = GameClock.FixedDt)
    {
        if (_hooks == null && _deck == null)
            return;
        if (HookedOn != null || OnDeck)
        {
            if (_reel is { } reel)
            {
                var (pose, hung) = OnDeck ? ZeppelinHooks.Reel(reel.From, Boarding.Touchdown(_deck!.GlobalTransform), reel.T + dt, Boarding.TouchdownSeconds)
                    : ZeppelinHooks.Reel(reel.From, _hooks!.Hung(HookedOn!), reel.T + dt);
                _reel = hung ? null : (reel.From, reel.T + dt);
                _plane.PlaceHeld(pose.Origin, pose.Origin - pose.Basis.Z);
            }

            return;
        }

        if (_drop is { } drop)
        {
            var (at, velocity) = ZeppelinHooks.Drop(drop.From, drop.Leave, drop.T + dt);
            _plane.PlaceHeld(at, at + drop.Leave);
            _drop = drop.T + dt < ZeppelinHooks.DropSeconds ? (drop.From, drop.Leave, drop.T + dt) : null;
            if (_drop == null)
                _plane.ReleaseHeld(velocity, ApproachThrottle);
            return;
        }
        bool flying = _plane.InPlay && !Looking;
        foreach (var hook in Hooks)
        {
            _hooks!.Swing(hook, deploy: _swungOut.Contains(hook) || _called == hook);
            if (!HooksLive || !flying)
                continue;
            var dock = _hooks.Frame(hook);
            bool inside = Boarding.InApproach(dock, _plane.WorldPosition, _plane.Attitude, _plane.WorldVelocity.Length());
            if (!inside && _left == hook)
                _left = null;
            if (!inside || _left == hook || !_hooks.Ready(hook))
                continue;
            HookedOn = hook;
            _hooks.Hang(true);
            _plane.Held = true;
            _reel = (new Transform3D(_plane.Attitude, _plane.WorldPosition), 0f);
            _plane.PlaceHeld(_plane.WorldPosition, _plane.WorldPosition - _plane.Attitude.Z);
            Mooring.SwingHook(_world, true);
            Log.Info("ui", $"zeppelin lab: the plane hooks on the {hook.Kind}");
            return;
        }

        if (_deck == null || !HooksLive || !flying)
            return;
        bool onApproach = Boarding.InApproach(_deck.GlobalTransform, _plane.WorldPosition, _plane.Attitude, _plane.WorldVelocity.Length(), Boarding.DeckApproach);
        _offDeck &= onApproach;
        if (!onApproach || _offDeck)
            return;
        OnDeck = true;
        _plane.Held = true;
        _reel = (new Transform3D(_plane.Attitude, _plane.WorldPosition), 0f);
        _plane.PlaceHeld(_plane.WorldPosition, _plane.WorldPosition - _plane.Attitude.Z);
        Log.Info("ui", $"zeppelin lab: the plane touches down on the deck");
    }

    private static Label Small(string text, Color? colour = null)
    {
        var label = new Label { Text = text, Modulate = colour ?? new Color(1, 1, 1, 0.75f), AutowrapMode = TextServer.AutowrapMode.WordSmart };
        label.AddThemeFontSizeOverride("font_size", 11);
        return label;
    }

    private static OptionButton Picker(Control into, string label, IReadOnlyList<(string Text, string? Value)> items, string? chosen, Action<string?> picked)
    {
        into.AddChild(Small(label));
        var pick = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        Fill(pick, items, chosen);
        pick.ItemSelected += i => picked(pick.GetItemMetadata((int)i).AsString() is { Length: > 0 } value ? value : null);
        into.AddChild(pick);
        return pick;
    }

    private static void Fill(OptionButton pick, IReadOnlyList<(string Text, string? Value)> items, string? chosen)
    {
        pick.Clear();
        foreach (var (text, value) in items)
        {
            pick.AddItem(text);
            pick.SetItemMetadata(pick.ItemCount - 1, value ?? string.Empty);
        }

        pick.Select(Math.Max(0, items.ToList().FindIndex(i => i.Value == chosen)));
    }

    // The hull's own part a pool stands on: every turret's damage node carries one shared name.
    private string OwnPart(DestructibleRegistry.Instance pool)
    {
        Node3D node = pool.DamageNode;
        while (node.GetParent() is Node3D parent && parent != _hull)
            node = parent;
        return BuiltNode.NameOf(node);
    }

    // The paint jobs the picked owner's kind has on the picked class, the owner's own pick first.
    private List<(string Text, string? Value)> PaintJobs()
    {
        var items = new List<(string Text, string? Value)> { ("Owner's", null) };
        if (Owners.FirstOrDefault(f => f.Id == _pick.Owner) is { } owner && ZeppelinCatalogue.Shipped.Classes.GetValueOrDefault(_pick.Class) is { } cls
            && cls.PaintJobs.GetValueOrDefault(CargoHull.KindOf(owner)) is { } jobs)
            items.AddRange(jobs.Where(j => j.Name != null).Select(j => (j.Label ?? j.Name!, j.Name)));
        return items;
    }

    // look[:<metres>] | orbit:<degrees round>:<degrees up> | close | fight | rate:<share> | hook:<kind> | play:<animation> | destroy:<part> |
    // damage:<part>. A part takes every part whose name starts so, and a damage spends 0.45 of its pool.
    private void Run(string script)
    {
        foreach (string token in script.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var (verb, what) = token.Split(':', 2) is { Length: 2 } two ? (two[0], two[1]) : (token, string.Empty);
            var parts = verb is "destroy" or "damage" ? Parts.Where(p => _names[p].StartsWith(what, StringComparison.Ordinal)).ToList() : new();
            if (verb == "look")
                Look(true, what.Length > 0 ? what.ToFloat() : LookFromM);
            else if (verb == "orbit" && _spectator != null && _hull != null && what.Split(':') is [var round, var up])
                Orbit(round.ToFloat(), up.ToFloat());
            else if (verb == "close")
                Toggle();
            else if (verb == "fight")
                Fight(true);
            else if (verb == "rate")
                PaceGuns(what.ToFloat());
            else if (verb == "hook" && Hooks.FirstOrDefault(h => h.Kind == what) is { } hook)
                PutOnApproach(hook);
            else if (verb == "play" && Animations.Contains(what))
                Play(what);
            else if (verb == "damage" && parts.Count > 0)
                parts.ForEach(p => _world.DamageAt(p.DamageNode, p.MaxHealth * 0.45f, _plane.PlayerIndex));
            else if (parts.Count > 0)
                parts.ForEach(Destroy);
            else
                Log.Warn("ui", $"--debug-zeppelin-lab: '{token}' does nothing here; hooks [{string.Join(", ", Hooks.Select(h => h.Kind))}], animations [{string.Join(", ", Animations)}], parts [{string.Join(", ", _names.Values)}]");
        }
    }

    // The free camera swung round the hull at its distance, from where it stands, and raised by the degrees given; it faces the hull.
    private void Orbit(float round, float up)
    {
        var at = _hull!.GlobalPosition;
        var off = _spectator!.Pose.Eye - at;
        float yaw = Mathf.Atan2(off.X, off.Z) + Mathf.DegToRad(round), pitch = Mathf.DegToRad(up);
        var eye = at + (new Vector3(Mathf.Cos(pitch) * Mathf.Sin(yaw), Mathf.Sin(pitch), Mathf.Cos(pitch) * Mathf.Cos(yaw)) * off.Length());
        var ahead = (at - eye).Normalized();
        _spectator.Pose = (eye, Mathf.Atan2(-ahead.X, -ahead.Z), Mathf.Asin(ahead.Y));
    }

    private void BuildUi()
    {
        _layer = new CanvasLayer { Layer = HudLayers.Lab, Visible = false };
        var root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        var panel = new PanelContainer { SelfModulate = new Color(1, 1, 1, 0.88f) };
        panel.SetAnchorsPreset(Control.LayoutPreset.RightWide);
        (panel.OffsetLeft, panel.OffsetRight, panel.OffsetTop, panel.OffsetBottom) = (-312, -8, 40, -16);
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var rows = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        rows.AddChild(new Label { Text = "ZEPPELIN LAB", Modulate = Amber });
        _readout = Small("", Amber);
        rows.AddChild(_readout);

        Picker(rows, "Class", ZeppelinCatalogue.Shipped.Classes.Keys.Order(StringComparer.Ordinal).Concat(Spec.WorldSpec.OriginalZeppelins).Select(c => (c, (string?)c)).ToList(), _pick.Class, v => Repick(_pick with { Class = v! }));
        Picker(rows, "Owner", Owners.Select(f => (f.Name, (string?)f.Id)).ToList(), _pick.Owner, v => Repick(_pick with { Owner = v! }));
        _paint = Picker(rows, "Paint job", PaintJobs(), _pick.Paint, v => _pick = _pick with { Paint = v });
        Picker(rows, "Wear", WearStates, _pick.Wear?.ToString(), v => _pick = _pick with { Wear = int.TryParse(v, out int wear) ? wear : null });
        Check(rows, "Strafe wires", _pick.Wires, on => _pick = _pick with { Wires = on });
        Picker(rows, "Cargo hull fitting", Fittings, _pick.Fitting, v => _pick = _pick with { Fitting = v });
        Btn(rows, "Respawn", () => Respawn(_pick));
        _freeCamera = Check(rows, "Free camera", Looking, on => Look(on));
        _fight = Check(rows, "Fight", Fighting, Fight);
        _gunRate = Picker(rows, "Turret fire rate", GunRates, null, v => PaceGuns(v?.ToFloat() ?? 0f));
        _colliders = Check(rows, "Colliders", Overlay?.Shown == true, _ => Overlay?.Toggle());

        if (Hooks.Count > 0 || _deck != null)
        {
            rows.AddChild(Small("Hooks", Amber));
            Check(rows, "Take the plane", HooksLive, on => HooksLive = on);
            foreach (var hook in Hooks)
            {
                var row = new HBoxContainer();
                var kind = Small(hook.Kind);
                (kind.AutowrapMode, kind.SizeFlagsHorizontal) = (TextServer.AutowrapMode.Off, Control.SizeFlags.ExpandFill);
                row.AddChild(kind);
                if (hook.Animation != null)
                    Btn(row, "Swing", () => Swing(hook));
                Btn(row, "Plane to approach", () => PutOnApproach(hook));
                rows.AddChild(row);
            }

            if (_deck != null)
            {
                var row = new HBoxContainer();
                var kind = Small("deck");
                (kind.AutowrapMode, kind.SizeFlagsHorizontal) = (TextServer.AutowrapMode.Off, Control.SizeFlags.ExpandFill);
                row.AddChild(kind);
                Btn(row, "Plane to approach", PutOnDeck);
                rows.AddChild(row);
            }

            Btn(rows, "Release plane", Release);
        }

        if (Animations.Count > 0)
            rows.AddChild(Small("Animations", Amber));
        foreach (string name in Animations)
            Btn(rows, name, () => Play(name));

        if (Parts.Count > 0)
            rows.AddChild(Small("Destroy", Amber));
        foreach (var part in Parts)
            _buttons.Add((part, Btn(rows, _names[part], () => Destroy(part))));

        var margin = new MarginContainer();
        foreach (string side in new[] { "margin_left", "margin_right", "margin_top", "margin_bottom" })
            margin.AddThemeConstantOverride(side, 8);
        scroll.AddChild(rows);
        margin.AddChild(scroll);
        panel.AddChild(margin);
        root.AddChild(panel);
        _layer.AddChild(root);
        AddChild(_layer);

        // Space is the trigger in flight, and a focused button would swallow it.
        PanelFocus.Strip(_layer, "zeppelin lab: panel built");
    }

    private void Repick(Choice pick)
    {
        _pick = pick with { Paint = null };
        Fill(_paint!, PaintJobs(), null);
    }

    private void Refresh()
    {
        if (_readout == null)
            return;
        foreach (var (part, button) in _buttons)
        {
            button.Text = Invariant($"{_names[part]}  {Math.Max(0f, part.Health):0} / {part.MaxHealth:0}");
            button.Disabled = part.Status == DestructibleRegistry.State.Destroyed;
        }

        _freeCamera!.SetPressedNoSignal(Looking);
        _colliders!.SetPressedNoSignal(Overlay?.Shown == true);
        _fight!.SetPressedNoSignal(Fighting);
        _gunRate!.Select(Array.FindIndex(GunRates, r => (r.Value?.ToFloat() ?? 0f) == _pick.GunRate));
        _readout.Text = _note.Length > 0 ? _note
            : _hull == null ? $"{_pick.Class}: no hull"
            : HookedOn is { } hook ? $"On the {hook.Kind}"
            : OnDeck ? "On the deck"
            : Invariant($"{_plane.WorldPosition.DistanceTo(_hull.GlobalPosition):0} m   {_plane.WorldVelocity.Length():0} m/s");
    }

    private CheckBox Check(Control into, string text, bool on, Action<bool> toggled)
    {
        var check = new CheckBox { Text = text, ButtonPressed = on };
        check.Toggled += v => toggled(v);
        into.AddChild(check);
        return check;
    }

    private Button Btn(Control into, string text, Action pressed)
    {
        var button = new Button { Text = text };
        button.Pressed += pressed;
        into.AddChild(button);
        return button;
    }

    /// <summary>A hull to stand on the stage: its class, its owner's faction id, its paint job and whether strafe wires are
    /// asked for. The paint job is one of the owner's kind by name, null for the owner's own pick. Its wear is 0 factory new to
    /// 3 run down, null for the owner's own. The gun rate is <see cref="PaceGuns"/>'s. A cargo hull's fitting is one of
    /// <see cref="CargoHull.FittingNames"/>, null for seed 0's.</summary>
    public sealed record Choice(string Class, string Owner, string? Paint = null, bool Wires = false, float GunRate = 0f, int? Wear = null, string? Fitting = null);
}
