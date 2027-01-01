using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3.Files;
using CSVM.Mech3.Paint;
using CSVM.Session.Career;
using CSVM.Session.World;
using CSVM.UI.Hangar;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>A zeppelin in the open job's colours and logo, as the picked faction flies it once it wears the job. The faction's
/// kind decides which part of the hull takes which colour. A drag or the arrow keys turn it. It changes nothing.</summary>
internal sealed partial class PaintHullForm : VBoxContainer
{
    private const float FieldOfView = 30f;

    // What a pixel of a drag and an arrow key turn the hull by, in radians. TUNE.
    private const float PixelTurn = 0.01f;
    private const float KeyTurn = 0.12f;

    private readonly PaintJob _job;
    private readonly TextureArchive? _decals;
    private readonly Action<string, string> _picked;
    private readonly List<Faction> _factions = Factions.Shipped.All.Where(f => f.Kind != FactionKind.Broker).ToList();
    private readonly List<ZeppelinClass> _classes = ZeppelinCatalogue.Shipped.Classes.Values.OrderBy(c => c.Name, StringComparer.Ordinal).ToList();
    private readonly SubViewportContainer _frame = new() { Stretch = true, FocusMode = FocusModeEnum.All, SizeFlagsVertical = SizeFlags.ExpandFill };
    private readonly SubViewport _view = new() { OwnWorld3D = true, TransparentBg = true, Msaa3D = Viewport.Msaa.Msaa4X };
    private readonly Camera3D _camera = new() { Fov = FieldOfView };
    private readonly HangarPreviewCamera _orbit = new() { Still = true };
    private readonly DirectionalLight3D _key;
    private Vector3[] _corners = Array.Empty<Vector3>();

    /// <param name="decals">Where the logo's picture comes from, or null for a hull without one.</param>
    /// <param name="faction">The faction it opens on, or null for the first the job repaints.</param>
    /// <param name="hull">The class it opens on.</param>
    /// <param name="picked">Told the faction and the class of each pick.</param>
    /// <param name="scale">The window's, <see cref="PaintLook.ScaleFor"/>.</param>
    public PaintHullForm(PaintJob job, TextureArchive? decals, string? faction, string hull, Action<string, string> picked, float scale)
    {
        (_job, _decals, _picked) = (job, decals, picked);
        var row = new HBoxContainer();
        AddChild(row);
        foreach (var each in _factions)
        {
            Faction.AddItem(each.Name);
        }

        foreach (var each in _classes)
        {
            Class.AddItem(ZeppelinCatalogue.Title(each.Name));
        }

        faction ??= job.Factions.Keys.FirstOrDefault(id => _factions.Exists(f => f.Id == id));
        Faction.Selected = Math.Max(0, _factions.FindIndex(f => f.Id == faction));
        Class.Selected = Math.Max(0, _classes.FindIndex(c => c.Name == hull));
        foreach (var (label, list) in new[] { ("paint.faction", Faction), ("paint.class", Class) })
        {
            list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            list.ItemSelected += _ => Build();
            row.AddChild(new Label { Text = Lines.Text(label) });
            row.AddChild(list);
        }

        _frame.CustomMinimumSize = new Vector2(800f, 360f) * scale;
        _frame.GuiInput += Turn;
        _frame.AddChild(_view);
        _view.AddChild(_camera);
        _key = HangarPreviewStage.Light(_view, _camera);

        // More of the flank than a plane's first view, since the colours and the logo lie there. TUNE.
        _orbit.Orbit(0.4f, -0.1f);
        AddChild(_frame);
        FocusMode = FocusModeEnum.All;
        FocusEntered += () => Faction.GrabFocus();
    }

    internal OptionButton Faction { get; } = new();

    internal OptionButton Class { get; } = new();

    /// <summary>Gets the hull that stands there, or null where its model is missing.</summary>
    internal Node3D? Hull { get; private set; }

    internal SubViewport View => _view;

    public override void _Ready() => Build();

    public override void _Process(double delta) => Frame();

    // The painted hull holds a 4K atlas, which nothing needs once this has gone.
    public override void _ExitTree() => CargoHull.Forget();

    private void Build()
    {
        var (faction, cls) = (_factions[Faction.Selected], _classes[Class.Selected]);
        _picked(faction.Id, cls.Name);

        // As Factions.PaintOf has it once the job is the faction's.
        var look = _job.Factions.GetValueOrDefault(faction.Id);
        var owner = faction with
        {
            Paint = new FactionPaint
            {
                Colors = (look?.Colors ?? _job.Colors).Select(c => Array.ConvertAll(c, v => (int)v)).ToList(),
                Decals = (look?.Decals ?? _job.Decals)?.ToList() ?? faction.Paint?.Decals ?? new(),
            },
        };
        Hull?.Free();
        Hull = CargoHull.Stand(cls, owner, CargoHull.LogoOf(owner, _decals));
        if (Hull == null)
        {
            return;
        }

        _view.AddChild(Hull);
        var middle = HangarBlueprint.Bounds(Hull).GetCenter();
        _corners = HangarBlueprint.Meshes(Hull, visibleOnly: true)
            .SelectMany(m => Enumerable.Range(0, 8).Select(i => (m.GlobalTransform * m.GetAabb().GetEndpoint(i)) - middle)).ToArray();
        Hull.Position -= middle;
        Frame();
    }

    // The whole hull fills the view from every side.
    private void Frame()
    {
        float up = MathF.Tan(Mathf.DegToRad(FieldOfView / 2f)), reach = _corners.Select(c => c.Length()).DefaultIfEmpty(1f).Max();
        float far = _orbit.Fit(_corners, up * _view.Size.X / Math.Max(1, _view.Size.Y), up);
        _camera.Transform = new Transform3D(_orbit.Axes, _orbit.Back * far);
        (_camera.Near, _camera.Far) = (MathF.Max(0.5f, far - reach), far + reach);
        _key.DirectionalShadowMaxDistance = far + reach;
    }

    private void Turn(InputEvent @event)
    {
        var by = @event switch
        {
            InputEventMouseMotion { ButtonMask: not 0 } motion => motion.Relative * PixelTurn,
            InputEventKey { Pressed: true } key => PaintPlaneView.Arrow(key.Keycode) * KeyTurn,
            _ => null,
        };
        if (by is { } turn)
        {
            _orbit.Orbit(turn.X, turn.Y);
            _frame.AcceptEvent();
        }
    }
}
