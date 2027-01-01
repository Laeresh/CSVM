using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CSVM.Flight.Hangar;
using CSVM.Mech3.Paint;
using CSVM.Spec;
using CSVM.UI.Hangar;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>
/// The 3D view: the plane in the open document's paint, its lights and camera the hangar's <see cref="HangarPreviewStage"/> held
/// still. The middle or right button and the arrow keys turn it, and the wheel zooms about the mouse. It paints nothing.
/// A click on <see cref="Gizmo"/> looks straight at a side.
/// The left button comes out as <see cref="Pressed"/>, <see cref="Moved"/> and <see cref="Released"/>, and
/// <see cref="Drawing"/> lets a tool draw over it.
/// </summary>
internal sealed partial class PaintPlaneView : PanelContainer
{
    /// <summary>The decals of a job that suggests none.</summary>
    internal static readonly int[] NoDecals = { -1, -1, -1 };

    // What an arrow key turns the plane by, in the stage's drag pixels. TUNE.
    private const float KeyStep = 12f;

    // The texels a frame takes during a stroke, unless one texture alone has more. A surface's first paint brings its whole copy,
    // and a wide brush meets a dozen at once. TUNE.
    private const int MostTexels = 512 * 1024;

    private readonly SubViewportContainer _frame = new() { Stretch = true, FocusMode = FocusModeEnum.All, MouseDefaultCursorShape = CursorShape.Cross };
    private readonly Control _over = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly HangarPreviewStage? _stage;
    private PaintSession? _session;
    private Vector2 _drag;
    private Vector2? _mouse;
    private Vector3[] _lines = Array.Empty<Vector3>();
    private Dictionary<PaintTarget, PaintArea> _changed = new();
    private Task<PaintedPlane>? _faces;
    private Dictionary<string, (int Width, int Height)>? _sizes;

    // What Faces answers while some part is hidden.
    private PaintedPlane? _shown;

    // The part whose stripes were asked for, the thread that finds them, and the last found.
    private (PaintedPlane Plane, int Part, PaintView View)? _asked;
    private Task<(byte[] Hatch, Vector2I Size, Vector2 From)>? _finding;
    private (ImageTexture Texture, Vector2 From)? _part;

    public PaintPlaneView(GameData data, string dataRoot)
    {
        AddChild(_frame);
        _stage = HangarPreviewStage.Open(data, dataRoot, Livery);
        if (_stage != null)
        {
            _stage.Orbit.Still = true;
            _frame.AddChild(_stage);
        }

        AddChild(_over);
        AddChild(Corner);
        if (_stage != null)
        {
            Gizmo = new PaintGizmo(_stage.Orbit);
            Gizmo.Picked += side =>
            {
                // As after a press on the view, so the next key is no letter of a text.
                _frame.GrabFocus();
                Look(side);
            };
            AddChild(Gizmo);
        }

        _over.Draw += () =>
        {
            DrawLines();
            Drawing?.Invoke();
        };
        _frame.GuiInput += Take;
        _frame.MouseExited += () =>
        {
            _mouse = null;
            Redraw();
        };
    }

    /// <summary>Raised with the view's point under the mouse when the left button goes down.</summary>
    public event Action<Vector2>? Pressed;

    /// <summary>Raised with that point as the mouse moves with the button down. It may lie outside the view.</summary>
    public event Action<Vector2>? Moved;

    /// <summary>Raised when the button is up, also where it went up unseen.</summary>
    public event Action? Released;

    /// <summary>Raised while the layer over the plane draws, for <see cref="DrawBrush"/> and <see cref="DrawLine"/>.</summary>
    public event Action? Drawing;

    /// <summary>Gets what the camera sees, or null without a plane.</summary>
    public PaintView? View => _stage?.View;

    /// <summary>Gets the point of the view under the mouse, or null while that is elsewhere.</summary>
    public Vector2? Under => _mouse;

    /// <summary>Gets or sets lines on the plane as pairs of points in its frame. One the plane hides from the eye shows faint,
    /// so a place on its far side is known too.</summary>
    public Vector3[] Outline
    {
        get => _lines;
        set
        {
            if (_lines.Length + value.Length > 0)
            {
                _lines = value;
                Redraw();
            }
        }
    }

    /// <summary>Gets or sets a value indicating whether the plane stands still, so a stroke keeps its view.</summary>
    public bool Held { get; set; }

    /// <summary>Gets the stage the plane stands on, or null without plane data.</summary>
    public HangarPreviewStage? Stage => _stage;

    /// <summary>Gets where buttons stand over the view's left corner.</summary>
    public VBoxContainer Corner { get; } = new() { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ShrinkBegin, SizeFlagsVertical = SizeFlags.ShrinkBegin };

    /// <summary>Gets a value indicating whether <see cref="Faces"/> answers at once.</summary>
    public bool FacesReady => _faces?.IsCompleted != false;

    /// <summary>Gets a value indicating whether the plane stands ready and has more than one part to hide.</summary>
    public bool HasParts => FacesReady && Whole is { Parts.Count: > 1 };

    /// <summary>Gets the plane as the view shows it, without its hidden parts. Another plane starts whole. It waits as
    /// <see cref="Whole"/> does.</summary>
    public PaintedPlane? Faces => Whole is { } whole ? _shown ?? whole : null;

    /// <summary>Gets the plane made ready for painting, or null without one. ⚠ It waits up to some tenths of a second where
    /// the plane has only just opened.</summary>
    public PaintedPlane? Whole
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

    /// <summary>Gets the labels of the plane's sides, or null without a plane.</summary>
    public PaintGizmo? Gizmo { get; }

    internal Control Frame => _frame;

    /// <summary>Gets what <see cref="Drawing"/> draws on, in the view's pixels.</summary>
    internal Control Layer => _over;

    /// <summary>The textures of a plane that can take paint.</summary>
    public IReadOnlyList<PaintSkinSize> Skins(string plane) => _stage?.Skins(plane) ?? Array.Empty<PaintSkinSize>();

    /// <summary>Shows the session's open plane with every texture painted again.</summary>
    public void Show(PaintSession session)
    {
        _changed.Clear();
        bool same = _session == session && _stage?.Shown?.Node == session.Plane;
        _session = session;
        var sizes = session.Document is { } document
            ? document.Targets.Where(t => t.Surface == null).ToDictionary(t => t.Skin, t => (document.Finished(t).Width, document.Finished(t).Height)) : null;
        if (same && sizes != null && _sizes != null && sizes.Count == _sizes.Count && !sizes.Except(_sizes).Any())
        {
            _stage?.Repaint();
            return;
        }

        _stage?.Hide(null);
        if (!same && session.Plane is { } plane)
        {
            _stage?.Show(PoseOf(plane));
        }

        // A texture painted at another size needs the faces' texels again, on the same plane too.
        (_shown, _asked, _part, _sizes) = (null, null, null, sizes);
        _stage?.Repaint();
        _faces = sizes != null ? _stage?.Painted(sizes) : null;
    }

    /// <summary>Hides the part of the plane at a point of the view, unless it is the last one.</summary>
    public void HidePart(Vector2 at)
    {
        if (HasParts && View is { } view && Faces is { } faces && faces.HidePartUnder(view, at) is { } part)
        {
            Show(faces.Without(part));
        }
    }

    /// <summary>Shows the part of the plane at a point of the view and no other.</summary>
    public void ShowPart(Vector2 at)
    {
        if (HasParts && View is { } view && Faces is { } faces && faces.HidePartUnder(view, at) is { } part)
        {
            Show(faces.Only(part));
        }
    }

    /// <summary>Shows every part of the plane again.</summary>
    public void ShowParts()
    {
        if (_shown != null)
        {
            Show(Whole);
        }
    }

    /// <summary>Notes changed areas, which the plane's textures take on the next <see cref="Step"/>.</summary>
    public void Take(IReadOnlyList<PaintChange> changes)
    {
        foreach (var (target, area) in changes)
        {
            _changed[target] = _changed.GetValueOrDefault(target).With(area);
        }
    }

    public void Step(float dt)
    {
        var view = View;
        if (!Held)
        {
            _stage?.Step(dt, _drag.X, _drag.Y);
        }

        _drag = Vector2.Zero;
        if (_finding is { IsCompleted: true } found)
        {
            _finding = null;
            _part = found.IsCompletedSuccessfully && found.Result is var (hatch, size, from) && hatch is { Length: > 0 }
                ? (TextureUpload.Create(size.X, size.Y, Image.Format.La8, hatch), from) : null;
            Redraw();
        }

        if (_changed.Count > 0)
        {
            var changed = _changed;
            _changed = new();
            int texels = 0;
            foreach (var (target, area) in changed)
            {
                // What is left goes first in the next step.
                if (Held && texels > 0 && texels + (area.Width * area.Height) > MostTexels)
                {
                    _changed[target] = area;
                    continue;
                }

                texels += area.Width * area.Height;
                _stage?.Follow(target.Skin, target.Surface, area);
            }
        }

        if (View != view)
        {
            Redraw();
        }
    }

    /// <summary>Turns the camera straight to a side, without perspective, and shows the whole plane. Nothing while the
    /// plane is <see cref="Held"/>.</summary>
    public void Look(HangarPreviewSide side)
    {
        if (!Held)
        {
            _stage?.Orbit.Look(side);
            Redraw();
        }
    }

    /// <summary>Shows the whole plane again.</summary>
    public void Fit()
    {
        _stage?.Orbit.ShowAll();
        Redraw();
    }

    public void Redraw()
    {
        _over.QueueRedraw();
        Gizmo?.QueueRedraw();
    }

    /// <summary>Zooms about the middle.</summary>
    public void Zoom(float steps) => Zoom(_frame.Size / 2f, steps);

    /// <summary>The brush's edge on the surface under the mouse, <paramref name="size"/> texels across.</summary>
    public void DrawBrush(float size)
    {
        if (_mouse is { } at)
        {
            DrawRing(at, size);
        }
    }

    /// <summary>A shape of the view's points that a release will paint on what lies under it.</summary>
    public void DrawShape(Vector2[] points, Color colour, Vector2[]? hole) => PaintLook.Shape(_over, points, colour, hole);

    /// <summary>The way of a line the brush will take over what shows between two points, with its edge at both ends.</summary>
    public void DrawLine(Vector2 from, Vector2 to, float size)
    {
        PaintLook.Edge(_over, new[] { from, to });
        DrawRing(from, size);
        if (_mouse != to)
        {
            DrawRing(to, size);
        }
    }

    /// <summary>How a stage shows <paramref name="plane"/>, a model node, whose paint comes from the stage's livery.</summary>
    internal static HangarPreviewPose PoseOf(string plane) =>
        new(ModPlanes.Current.AirframeOf(plane) ?? 0, 0, 0, 0, default, default, default, -1, -1, -1, StockAirframes.IdOf(plane) == null ? plane : null);

    /// <summary>FORTUNE in three colours with <paramref name="job"/>'s decals, which the job's own paint goes over.</summary>
    internal static PaintScheme Fortune(PaintJob job, byte[][] colours)
    {
        int[] decals = job.Decals ?? NoDecals;
        Color Colour(int slot) => PaintScheme.FromBytes(colours[slot][0], colours[slot][1], colours[slot][2]);
        return new PaintScheme
        {
            Pattern = "FORTUNE",
            Color1 = Colour(0),
            Color2 = Colour(1),
            Color3 = Colour(2),
            NoseDecal = decals[0],
            TailDecal = decals[1],
            WingDecal = decals[2],

            // An empty slot shows nothing, as on a faction's plane. The model's own logo there is a placeholder.
            CustomDecals = Array.ConvertAll(decals, d => d < 0 ? DecalPixels.Blank : null),
        };
    }

    /// <summary>The way an arrow key turns what a view shows, or null for another key.</summary>
    internal static Vector2? Arrow(Key key) => key switch
    {
        Key.Left => Vector2.Left,
        Key.Right => Vector2.Right,
        Key.Up => Vector2.Up,
        Key.Down => Vector2.Down,
        _ => null,
    };

    /// <summary>The part under the mouse in stripes, which another thread finds, so they can come a few frames late.</summary>
    internal void DrawPart()
    {
        if (_mouse is not { } at || !HasParts || View is not { } view || Faces is not { } faces || faces.HidePartUnder(view, at) is not { } part)
        {
            return;
        }

        if (_asked != (faces, part, view))
        {
            // One question at a time. The next draw asks for what changed meanwhile.
            if (_finding == null)
            {
                (_asked, _part) = ((faces, part, view), null);
                _finding = Task.Run(() => PaintSelection.Hatch(view, faces, part));
            }
        }
        else if (_part is var (texture, from))
        {
            PaintSelection.Draw(_over, texture, from);
        }
    }

    /// <summary>The brush's edge at a point of the view: a circle flat on the surface there, as the view shows it. Null off
    /// the paint, or while the plane's faces are still being made ready.</summary>
    internal Vector2[]? Ring(Vector2 at, float size)
    {
        if (!FacesReady || Faces is not { } faces || View is not { } view || faces.Pick(view, at) is not { Target: not null } hit)
        {
            return null;
        }

        float radius = size / 2f * faces.Texel;
        var across = hit.Normal.Cross(MathF.Abs(hit.Normal.Y) < 0.9f ? Vector3.Up : Vector3.Right).Normalized();
        var along = hit.Normal.Cross(across);
        var ring = Enumerable.Range(0, 49).Select(i => view.Project(hit.At + (((across * MathF.Cos(MathF.Tau * i / 48f)) + (along * MathF.Sin(MathF.Tau * i / 48f))) * radius))).ToArray();
        return Array.Exists(ring, p => p == null) ? null : Array.ConvertAll(ring, p => p!.Value);
    }

    // The document's finished skins and copies through the hook a saved job's go through.
    private PaintScheme Livery()
    {
        if (_session is not { Document: { } document, Plane: { } plane } session)
        {
            return new PaintScheme { Pattern = "FORTUNE" };
        }

        var fortune = Fortune(session.Job, session.Job.Colors);
        var livery = fortune.Copy();
        livery.Pattern = session.Job.Planes[plane].Base;

        // Asked while the plane is painted, so a copy that came since the last repaint is found too.
        livery.SurfacePaint = (skin, surface) => document.Targets.FirstOrDefault(t => t.Surface == surface && t.Skin.Equals(skin, StringComparison.OrdinalIgnoreCase)) is { Skin: not null } target
            ? document.Finished(target) : null;
        (livery.Fits, livery.Instead) = ((_, skin) => !session.Aside.Contains(skin), fortune);
        (livery.PaintJob, livery.DividesSurfaces) = (session.Id, true);
        return livery;
    }

    private void Show(PaintedPlane? plane)
    {
        _shown = plane is { HidesSome: true } ? plane : null;
        _stage?.Hide(_shown);
        Redraw();
    }

    private void DrawLines()
    {
        if (_lines.Length == 0 || View is not { } view || !FacesReady || Faces is not { } faces)
        {
            return;
        }

        var (near, far) = (new List<Vector2>(), new List<Vector2>());
        for (int i = 0; i + 1 < _lines.Length; i += 2)
        {
            if (view.Project(_lines[i]) is { } from && view.Project(_lines[i + 1]) is { } to)
            {
                (PaintProjection.Seen(faces, view.Eye.Plain(), ((_lines[i] + _lines[i + 1]) / 2f).Plain()) ? near : far).AddRange(new[] { from, to });
            }
        }

        foreach (var (lines, strength) in new[] { (far, 0.35f), (near, 1f) })
        {
            if (lines.Count > 0)
            {
                _over.DrawMultiline(lines.ToArray(), new Color(0f, 0f, 0f, 0.55f * strength), 4f);
                _over.DrawMultiline(lines.ToArray(), new Color(PaintLook.Place, strength), 2f);
            }
        }
    }

    private void DrawRing(Vector2 at, float size)
    {
        if (Ring(at, size) is { } ring)
        {
            PaintLook.Edge(_over, ring);
        }
    }

    private void Zoom(Vector2 at, float steps)
    {
        if (!Held && View is { } view)
        {
            _stage!.Zoom(at, FacesReady ? Faces?.Pick(view, at)?.At : null, MathF.Pow(PaintLook.WheelStep, -steps));
        }
    }

    // The press keeps the mouse with this control until the release, wherever that is.
    private void Take(InputEvent @event)
    {
        switch (@event)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                _mouse = button.Position;
                if (button.Pressed)
                {
                    // The keys of a focused button would work during the stroke.
                    _frame.GrabFocus();
                    Pressed?.Invoke(button.Position);
                }
                else
                {
                    Released?.Invoke();
                }

                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel:
                Zoom(wheel.Position, (wheel.ButtonIndex == MouseButton.WheelUp ? 1f : -1f) * (wheel.Factor > 0f ? wheel.Factor : 1f));
                break;
            case InputEventMouseMotion motion:
                _mouse = motion.Position;
                if ((motion.ButtonMask & (MouseButtonMask.Middle | MouseButtonMask.Right)) != 0)
                {
                    _drag += motion.Relative;
                }

                // A release that got lost with the focus ends the stroke here.
                if ((motion.ButtonMask & MouseButtonMask.Left) != 0)
                {
                    Moved?.Invoke(motion.Position);
                }
                else
                {
                    Released?.Invoke();
                }

                break;
            case InputEventKey { Pressed: true } key when Arrow(key.Keycode) is { } step:
                _drag += step * KeyStep;
                break;
            default:
                return;
        }

        Redraw();
        _frame.AcceptEvent();
    }
}
