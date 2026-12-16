using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CSVM.Flight.Hangar;
using CSVM.Mech3;
using CSVM.Spec;
using CSVM.UI.Hangar;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>The 3D view: the plane in the open document's paint, turned by a drag or the arrow keys. The plane, its lights and
/// its camera are the hangar's <see cref="HangarPreviewStage"/>, held still.</summary>
internal sealed partial class PaintPlaneView : PanelContainer
{
    // What an arrow key turns the plane by, in the stage's drag pixels. TUNE.
    private const float KeyStep = 12f;

    private readonly SubViewportContainer _frame = new() { Stretch = true, FocusMode = FocusModeEnum.All };
    private readonly HangarPreviewStage? _stage;
    private PaintSession? _session;
    private Vector2 _drag;
    private Task<PaintedPlane>? _faces;

    public PaintPlaneView(GameData data, string dataRoot)
    {
        AddChild(_frame);
        _stage = HangarPreviewStage.Open(data, dataRoot, Livery);
        if (_stage != null)
        {
            _stage.Orbit.Still = true;
            _frame.AddChild(_stage);
        }

        _frame.GuiInput += Turn;
    }

    /// <summary>Gets the stage the plane stands on, or null without plane data.</summary>
    public HangarPreviewStage? Stage => _stage;

    /// <summary>Gets a value indicating whether <see cref="Faces"/> answers at once.</summary>
    public bool FacesReady => _faces?.IsCompleted != false;

    /// <summary>Gets the plane made ready for painting, or null without one. ⚠ It waits up to some tenths of a second where
    /// the plane has only just opened.</summary>
    public PaintedPlane? Faces
    {
        get
        {
            try
            {
                return _faces?.GetAwaiter().GetResult();
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or AggregateException)
            {
                Log.Warn("ui", $"paint editor: the plane has no outline and no islands: {e.Message}");
                _faces = null;
                return null;
            }
        }
    }

    /// <summary>The textures of a plane that can take paint.</summary>
    public IReadOnlyList<PaintSkinSize> Skins(string plane) => _stage?.Skins(plane) ?? Array.Empty<PaintSkinSize>();

    /// <summary>Shows the session's open plane, or paints it again after the document changed.</summary>
    public void Show(PaintSession session)
    {
        bool same = _session == session && _stage?.Shown?.Node == session.Plane;
        _session = session;
        if (same)
        {
            _stage?.Repaint();
        }
        else if (session.Plane is { } plane)
        {
            _stage?.Show(new HangarPreviewPose(StockAirframes.IdOf(plane) ?? 0, 0, 0, 0, default, default, default, -1, -1, -1));
            _stage?.Repaint();
            _faces = session.Document is { } document
                ? _stage?.Painted(document.Targets.Where(t => t.Surface == null).ToDictionary(t => t.Skin, t => (document.Finished(t).Width, document.Finished(t).Height))) : null;
        }
    }

    public void Step(float dt)
    {
        _stage?.Step(dt, _drag.X, _drag.Y);
        _drag = Vector2.Zero;
    }

    private static Vector2? Arrow(Key key) => key switch
    {
        Key.Left => Vector2.Left,
        Key.Right => Vector2.Right,
        Key.Up => Vector2.Up,
        Key.Down => Vector2.Down,
        _ => null,
    };

    // The document's finished skins and copies through the hook a saved job's go through.
    private PaintScheme Livery()
    {
        if (_session is not { Document: { } document, Plane: { } plane } session)
        {
            return new PaintScheme { Pattern = "FORTUNE" };
        }

        var targets = document.Targets.ToDictionary(t => (t.Skin.ToLowerInvariant(), t.Surface));
        int[] decals = session.Job.Decals ?? new[] { -1, -1, -1 };
        Color Colour(int slot) => PaintScheme.FromBytes(session.Job.Colors[slot][0], session.Job.Colors[slot][1], session.Job.Colors[slot][2]);
        return new PaintScheme
        {
            Pattern = session.Job.Planes[plane].Base,
            Color1 = Colour(0),
            Color2 = Colour(1),
            Color3 = Colour(2),
            NoseDecal = decals[0],
            TailDecal = decals[1],
            WingDecal = decals[2],
            SurfacePaint = (skin, surface) => targets.TryGetValue((skin.ToLowerInvariant(), surface), out var target) ? document.Finished(target) : null,
            PaintJob = session.Id,
            CopiesSurfaces = targets.Keys.Any(t => t.Surface != null),
        };
    }

    private void Turn(InputEvent @event)
    {
        switch (@event)
        {
            case InputEventMouseMotion { ButtonMask: var held } motion when (held & (MouseButtonMask.Left | MouseButtonMask.Right)) != 0:
                _drag += motion.Relative;
                break;
            case InputEventKey { Pressed: true } key when Arrow(key.Keycode) is { } step:
                _drag += step * KeyStep;
                _frame.AcceptEvent();
                break;
        }
    }
}
