using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Mech3.Paint;
using CSVM.Spec;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>
/// The open job's working area. The tools, items and textures stand on the left, the colours and layers on the right, the
/// flat and the 3D view between them. It passes the session to its parts and keeps the two views on the same paint. Whoever
/// changes the session's document hands each change to <see cref="Painting"/>, and whoever reads it calls
/// <see cref="Settle"/> first.
/// </summary>
internal sealed partial class PaintWorkbench : HBoxContainer
{
    // TUNE: the least radius in metres of the area whose places are outlined, with a fine brush and with a tool that has no size.
    private const float Least = 0.04f;
    private const float Plain = 0.1f;

    private readonly VBoxContainer _left = new();
    private readonly PaintHand _hand;
    private readonly OptionsStore? _options;
    private readonly Button[] _parts;
    private readonly Button _all;
    private PaintSession? _session;
    private PaintArea _changed;
    private (PaintedPlane? Faces, PaintTarget? Target) _outlined;
    private (PaintedPlane? Faces, string? Skin) _listed;
    private Pointed? _pointed;

    /// <param name="options">Where the player's choice of views is kept, or null to neither read nor write it.</param>
    public PaintWorkbench(GameData data, string dataRoot, PaintMessageBar messages, OptionsStore? options)
    {
        (Messages, _options) = (messages, options);
        Selection = new PaintSelection(this);
        Tools = new PaintToolBar(Pen);
        Layers = new PaintLayerPanel(Pen);
        Plane = new PaintPlaneView(data, dataRoot);
        _left.AddChild(Tools);
        _left.AddChild(Items);
        _left.AddChild(Skins);
        Skins.SizeFlagsVertical = SizeFlags.ExpandFill;
        AddChild(_left);
        foreach (var view in new Control[] { Texture, Plane })
        {
            view.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            AddChild(view);
        }

        Overview = new PaintOverview(data, dataRoot) { Visible = false, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        AddChild(Overview);
        AddChild(Layers);
        Layers.ColourMoved += Overview.Colour;
        Tools.Add(new PaintBrushTool(Lines.Text("paint.brush"), Key.B, erases: false));
        Tools.Add(new PaintBrushTool(Lines.Text("paint.eraser"), Key.E, erases: true));
        Tools.Add(new PaintShapeTool(Lines.Text("paint.line"), Key.L, PaintItemKind.Line));
        Tools.Add(new PaintFillTool(Lines.Text("paint.fill"), Key.G));
        Tools.Add(new PaintShapeTool(Lines.Text("paint.rectangle"), Key.R, PaintItemKind.Rectangle));
        Tools.Add(new PaintShapeTool(Lines.Text("paint.ellipse"), Key.O, PaintItemKind.Ellipse));
        Tools.Add(new PaintPolygonTool(Lines.Text("paint.polygon"), Key.P, Selection));
        Tools.Add(new PaintPickTool(Lines.Text("paint.picker"), Key.I));
        Tools.Add(new PaintDetailTool(Lines.Text("paint.rivets"), Key.N, PaintDetailKind.Rivets));
        Tools.Add(new PaintDetailTool(Lines.Text("paint.panel_line"), Key.J, PaintDetailKind.Line));
        Tools.Add(new PaintDetailTool(Lines.Text("paint.wear"), Key.W, PaintDetailKind.Wear));
        Tools.Add(new PaintDetailTool(Lines.Text("paint.smooth"), Key.S, PaintDetailKind.Smooth));
        _parts = new[]
        {
            Tools.Add(new PaintPartTool(Lines.Text("paint.hide_part"), Key.H, Plane.HidePart), Plane.Corner),
            Tools.Add(new PaintPartTool(Lines.Text("paint.only_part"), Key.K, Plane.ShowPart), Plane.Corner),
        };
        Plane.Corner.AddChild(_all = PaintLook.Press(Lines.Text("paint.show_parts"), Plane.ShowParts));
        AddChild(_hand = new PaintHand(this));
        Outside = new PaintOutsideHand(this);
        Layers.Surface.Reset.Pressed += ResetSurface;
        Layers.ViewPicked += Look;
        Layers.InkPicked += () =>
        {
            // So the next Enter fills the outline and does not press that button again.
            if (Selection.Closed)
            {
                Plane.Frame.GrabFocus();
            }
        };
        Layers.Outline.Toggled += on => Texture.ShowsOutline = on;
        Layers.Fitting.Pressed += Fit;
        Layers.Texture.Toggled += ShowTextures;
        (Texture.Visible, Skins.Visible) = (false, false);
        Layers.Texture.ButtonPressed = options?.Load().PaintTextureView == true;
    }

    /// <summary>Gets the window's message bar, where a tool says why it does not paint.</summary>
    public PaintMessageBar Messages { get; }

    /// <summary>Gets what every tool paints with.</summary>
    public PaintPen Pen { get; } = new();

    public PaintToolBar Tools { get; }

    /// <summary>Gets the outline the player set, which paint stays inside of.</summary>
    public PaintSelection Selection { get; }

    /// <summary>Gets the list of the placed items, with what changes one.</summary>
    public PaintItemPanel Items { get; } = new();

    /// <summary>Gets the hand on the placed items.</summary>
    public PaintItemHand ItemHand => _hand.Items;

    public PaintSkinList Skins { get; } = new();

    public PaintTextureView Texture { get; } = new();

    public PaintPlaneView Plane { get; }

    public PaintLayerPanel Layers { get; }

    /// <summary>Gets the view of all the job's planes, which stands in place of the open one while <see cref="ShowAll"/> has it on.</summary>
    public PaintOverview Overview { get; }

    /// <summary>Gets a value indicating whether the player sees the open plane, so that keys and files are for it.</summary>
    public bool Paints => IsVisibleInTree() && !Overview.Visible;

    /// <summary>Gets the hand on the copies other paint programs work on.</summary>
    public PaintOutsideHand Outside { get; }

    /// <summary>Gets the open job, or null before the first.</summary>
    public PaintSession? Session => _session;

    /// <summary>Gets the open plane's layers, or null.</summary>
    public PaintDocument? Document => _session?.Document;

    /// <summary>Gets a value indicating whether the mouse holds a stroke or an item, which nothing else may end.</summary>
    public bool Busy => _hand.Busy;

    /// <summary>Gets a value indicating whether the flat view stands beside the plane, which it does not until the player turns it
    /// on. Nothing may need it: every tool works on the plane too.</summary>
    public bool ShowsTexture => Texture.Visible;

    /// <summary>Gets the job's three colours, or null without one.</summary>
    public byte[][]? Colours => _session?.Job.Colors;

    /// <summary>Gets or sets what answers the clipboard's picture, or null where it holds none. ⚠ A test puts its own here: the
    /// clipboard is the player's.</summary>
    internal Func<Image?> Clipboard { get; set; } = () => DisplayServer.ClipboardHasImage() ? DisplayServer.ClipboardGetImage() : null;

    /// <summary>Gets what the next stroke on the flat view paints, and what it shows, or null without a plane.</summary>
    internal PaintTarget? Wanted
    {
        get
        {
            var faces = Plane.FacesReady ? Plane.Whole : null;
            if (_listed != (faces, Skins.Skin))
            {
                _listed = (faces, Skins.Skin);
                Layers.Surface.Show(_listed is ({ } plane, { } open) ? plane.SurfacesOf(open) : Array.Empty<string>());
            }

            return Document != null && Skins.Skin is { } skin ? new PaintTarget(skin, Layers.Surface.Surface) : null;
        }
    }

    /// <summary>Shows <paramref name="session"/>'s open plane in every part.</summary>
    public void Show(PaintSession session)
    {
        _session = session;
        Selection.Clear();
        ItemHand.Open();
        Layers.Show(session.Job.Colors);
        if (session.Document is { } document)
        {
            Skins.Show(document);
        }

        Repaint();
    }

    /// <summary>Ends the stroke under way and waits until the document holds all of it, up to some tenths of a second.</summary>
    public void Settle() => _hand.Settle();

    /// <summary>Takes one whole step of the document, between two strokes.</summary>
    public void Turn(Func<PaintDocument, IReadOnlyList<PaintChange>> step) => _hand.Turn(step);

    /// <summary>Opens a surface of the plane and its texture. With the places linked, the flat view shows the shared skin.</summary>
    public void Open(PaintTarget target)
    {
        Skins.Pick(target.Skin);
        if (Wanted != null && target.Surface is { } surface)
        {
            Layers.Surface.Pick(surface);
        }
    }

    /// <summary>Brings the flat view to what the next stroke paints.</summary>
    public void Follow()
    {
        if (Texture.Target != Wanted)
        {
            ShowTexture();
        }
    }

    /// <summary>Puts all the job's planes in place of the open one and its tools, or takes them away again.</summary>
    public void ShowAll(bool on)
    {
        (Overview.Visible, _left.Visible, Plane.Visible) = (on, !on, !on);
        Layers.ShowAll(on);
        Texture.Visible = !on && Layers.Texture.ButtonPressed;
        if (!on)
        {
            Overview.Rest();
        }
    }

    /// <summary>Zooms the flat view, or the plane where that stands alone.</summary>
    public void Zoom(float steps)
    {
        if (ShowsTexture)
        {
            Texture.Zoom(steps);
        }
        else
        {
            Plane.Zoom(steps);
        }
    }

    /// <summary>Shows the whole texture and the whole plane.</summary>
    public void Fit()
    {
        Texture.Fit();
        Plane.Fit();
    }

    /// <summary>Notes changes of the document for the next save. Both views take their areas on the next step.</summary>
    public void Painting(IReadOnlyList<PaintChange> changes)
    {
        _session?.Changed();
        Overview.Stale = true;
        Showing(changes);
    }

    /// <summary>The same for a change that is only to see, as the skins without the item the mouse holds.</summary>
    public void Showing(IReadOnlyList<PaintChange> changes)
    {
        // The shared skin shows through a copy, and is all a surface without one shows.
        _changed = changes.Where(c => c.Target.Skin == Texture.Target?.Skin && (c.Target.Surface == null || c.Target == Texture.Target)).Aggregate(_changed, (area, c) => area.With(c.Area));
        Plane.Take(changes);
    }

    /// <summary>Shows the document in both views again, whole.</summary>
    public void Repaint()
    {
        ShowTexture();
        if (_session is { } session)
        {
            Plane.Show(session);
        }
    }

    /// <summary>Shows one of the flat view's four views.</summary>
    public void Look(PaintViewKind kind)
    {
        Texture.Kind = kind;
        Layers.Look(kind);
        ShowTexture();
    }

    /// <summary>One frame: what the projections found, then the 3D view and what changed on the flat one since the last.</summary>
    public void Step(float dt)
    {
        _hand.Step(dt);
        Outside.Step(dt);
        Plane.Step(dt);
        Selection.Step(dt);
        Tools.Undo.Disabled = Document?.CanUndo != true && !_hand.Setting;
        Tools.Redo.Disabled = Document?.CanRedo != true;
        ShowParts();
        var wanted = Wanted;
        Layers.Surface.Reset.Disabled = wanted is not { Surface: not null } own || Document?.Targets.Contains(own) != true;
        Layers.Surface.Outside.Disabled = wanted == null || Outside.Writing;
        if (ShowsTexture && Texture.Target != wanted)
        {
            ShowTexture();
        }
        else if (!_changed.IsEmpty && ShowsTexture && _session is { Document: { } document } session && Texture.Target is { } target)
        {
            Texture.Refresh(document.Finished(target), session.Job.Colors, _changed);
            _changed = default;
        }

        // The plane's faces arrive from another thread, some time after it opened.
        if (ShowsTexture && Plane.FacesReady && _outlined != (Plane.Whole, Texture.Target))
        {
            _outlined = (Plane.Whole, Texture.Target);
            Texture.Outline = _outlined is ({ } faces, { } target) ? PaintOutline.Of(faces, target.Skin, target.Surface) : Array.Empty<Vector2>();
            Texture.Shade(_outlined is ({ } plane, { Surface: not null } surface) ? plane.Shown(surface) : null);
        }

        Point(wanted);
        if (Overview.Visible)
        {
            Overview.Step();
        }
    }

    public void Fit(float scale)
    {
        _left.CustomMinimumSize = new Vector2(150f * scale, 0f);
        Layers.CustomMinimumSize = new Vector2(200f * scale, 0f);
        Layers.Fit(scale);
        Items.Fit(scale);
        Plane.Gizmo?.Fit(scale);
        ItemHand.Fit(scale);
        Selection.Scale = scale;
    }

    private static Vector3[] Around(IReadOnlyList<PaintPlace> places) => places.SelectMany(p => PaintOutline.Around(p.Pieces)).ToArray();

    private static PaintArea Square(Vector2 middle, float radius)
    {
        int left = Mathf.FloorToInt(middle.X - radius), top = Mathf.FloorToInt(middle.Y - radius);
        return new PaintArea(left, top, Mathf.CeilToInt(middle.X + radius) - left, Mathf.CeilToInt(middle.Y + radius) - top);
    }

    // Where the plane is all one part, nothing can be hidden.
    private void ShowParts()
    {
        bool none = !Plane.HasParts;
        foreach (var button in _parts)
        {
            button.Disabled = none;
        }

        _all.Disabled = none || Plane.Faces?.HidesSome != true;
        if (none && Plane.FacesReady && Tools.Tool is PaintPartTool)
        {
            Tools.Pick(Tools.Tools.First());
        }
    }

    private void ResetSurface()
    {
        if (Wanted is { } target)
        {
            Turn(d => d.Reset(target));
        }
    }

    // With the places linked, both views mark where the area under the mouse shows. Else the plane outlines the picked surface
    // while the mouse is on the flat view or on the picker. An open list shows the entry under the mouse. Otherwise the livery stays bare.
    private void Point(PaintTarget? wanted)
    {
        var faces = Plane.FacesReady ? Plane.Faces : null;
        bool linked = Layers.Surface.Linked;
        var meant = Plane.Under == null && (Texture.Under != null || Layers.Surface.Hovered) ? Layers.Surface.Meant : null;
        var now = new Pointed(faces, wanted, meant, linked ? Plane.Under : null, linked ? Texture.Under : null, linked ? Plane.View : null, linked && faces != null ? Reach(faces) : 0f);
        if (now == _pointed)
        {
            return;
        }

        _pointed = now;
        (Vector2, float)? mark = null;
        var lines = Array.Empty<Vector3>();
        if (faces != null && wanted is { } target)
        {
            if (meant != null || !linked)
            {
                lines = meant != null ? PaintOutline.On(faces, target with { Surface = meant }) : lines;
            }
            else if (Plane.Under is { } at)
            {
                if (Plane.View is { } view && faces.Pick(view, at) is { Target: { } under } hit)
                {
                    var (place, radius) = (new Vector2(hit.X + 0.5f, hit.Y + 0.5f), now.Radius / hit.TexelMetres);
                    lines = Around(faces.Places(under.Skin, Square(place, radius), hit));
                    mark = under.Skin == target.Skin ? (place, radius) : null;
                }
            }
            else if (Texture.Under is { } texel)
            {
                lines = Around(faces.Places(target.Skin, Square(texel, now.Radius / faces.Texel)));
            }
        }

        Plane.Outline = lines;
        Texture.Mark(mark);
    }

    // The radius in metres of the area whose places are marked: the brush's, where the tool has one.
    private float Reach(PaintedPlane plane) =>
        Tools.Tool?.Cursor(Pen, plane.Texel) is { } size ? Math.Max(size / 2f * plane.Texel, Least) : Plain;

    // The player's switch. The flat view keeps its zoom and its kind of view while it is gone.
    private void ShowTextures(bool on)
    {
        (Texture.Visible, Skins.Visible) = (on, on);
        ShowTexture();
        if (_options?.Load() is not { } saved || (saved.PaintTextureView ?? false) == on)
        {
            return;
        }

        try
        {
            saved.PaintTextureView = on;
            _options.Save(saved);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn("ui", $"paint editor: the choice of views is not kept: {e.Message}");
        }
    }

    private void ShowTexture()
    {
        if (ShowsTexture && _session is { Document: { } document } session && Wanted is { } target)
        {
            Texture.Show(target, document.Finished(target), session.Job.Colors);
            _changed = default;
        }
    }

    // What the outlines on both views follow from.
    private sealed record Pointed(PaintedPlane? Faces, PaintTarget? Target, string? Meant, Vector2? OnPlane, Vector2? OnTexture, PaintView? View, float Radius);
}
