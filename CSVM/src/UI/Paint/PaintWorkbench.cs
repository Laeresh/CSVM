using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Mech3;
using CSVM.Spec;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>
/// The open job's working area. The tools and the texture list stand on the left, the colours and layers on the right, the
/// flat and the 3D view between them. It passes the session to its parts and keeps the two views on the same paint. Whoever
/// changes the session's document hands each change to <see cref="Painting"/>, and whoever reads it calls
/// <see cref="Settle"/> first.
/// </summary>
internal sealed partial class PaintWorkbench : HBoxContainer
{
    private readonly VBoxContainer _left = new();
    private readonly PaintHand _hand;
    private readonly OptionsStore? _options;
    private PaintSession? _session;
    private PaintArea _changed;
    private (PaintedPlane? Faces, string? Skin) _outlined;

    // The surface last opened from the 3D view, or null for the skin all share.
    private string? _surface;

    /// <param name="options">Where the player's choice of views is kept, or null to neither read nor write it.</param>
    public PaintWorkbench(GameData data, string dataRoot, PaintMessageBar messages, OptionsStore? options)
    {
        (Messages, _options) = (messages, options);
        Tools = new PaintToolBar(Pen);
        Layers = new PaintLayerPanel(Pen);
        Plane = new PaintPlaneView(data, dataRoot);
        _left.AddChild(Tools);
        _left.AddChild(Skins);
        Skins.SizeFlagsVertical = SizeFlags.ExpandFill;
        AddChild(_left);
        foreach (var view in new Control[] { Texture, Plane })
        {
            view.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            AddChild(view);
        }

        AddChild(Layers);
        Tools.Add(new PaintBrushTool(Lines.Text("paint.brush"), Key.B, erases: false));
        Tools.Add(new PaintBrushTool(Lines.Text("paint.eraser"), Key.E, erases: true));
        Tools.Add(new PaintShapeTool(Lines.Text("paint.line"), Key.L, PaintShapeTool.Shape.Line));
        Tools.Add(new PaintFillTool(Lines.Text("paint.fill"), Key.G));
        Tools.Add(new PaintShapeTool(Lines.Text("paint.rectangle"), Key.R, PaintShapeTool.Shape.Rectangle));
        Tools.Add(new PaintShapeTool(Lines.Text("paint.ellipse"), Key.O, PaintShapeTool.Shape.Ellipse));
        Tools.Add(new PaintPickTool(Lines.Text("paint.picker"), Key.I));
        AddChild(_hand = new PaintHand(this));
        Skins.Picked += _ => OpenShared();
        Layers.ViewPicked += Look;
        Layers.Outline.Toggled += on => Texture.ShowsOutline = on;
        Layers.Fitting.Pressed += Fit;
        Layers.Texture.Toggled += ShowTextures;
        Layers.Texture.ButtonPressed = options?.Load().PaintTextureView != false;
    }

    /// <summary>Gets the window's message bar, where a tool says why it does not paint.</summary>
    public PaintMessageBar Messages { get; }

    /// <summary>Gets what every tool paints with.</summary>
    public PaintPen Pen { get; } = new();

    public PaintToolBar Tools { get; }

    public PaintSkinList Skins { get; } = new();

    public PaintTextureView Texture { get; } = new();

    public PaintPlaneView Plane { get; }

    public PaintLayerPanel Layers { get; }

    /// <summary>Gets the open plane's layers, or null.</summary>
    public PaintDocument? Document => _session?.Document;

    /// <summary>Gets a value indicating whether the flat view stands beside the plane. Nothing may need it: every tool
    /// works on the plane too.</summary>
    public bool ShowsTexture => Texture.Visible;

    /// <summary>Gets the job's three colours, or null without one.</summary>
    public byte[][]? Colours => _session?.Job.Colors;

    private PaintTarget? Wanted => Document is { } document && Skins.Skin is { } skin
        ? document.Targets.Where(t => t.Skin == skin && (t.Surface == null || t.Surface == _surface)).Last() : null;

    /// <summary>Shows <paramref name="session"/>'s open plane in every part.</summary>
    public void Show(PaintSession session)
    {
        (_session, _surface) = (session, null);
        Layers.Show(session.Job.Colors);
        if (session.Document is { } document)
        {
            Skins.Show(document);
        }

        Repaint();
    }

    /// <summary>Ends the stroke under way and waits until the document holds all of it, up to some tenths of a second.</summary>
    public void Settle() => _hand.Settle();

    /// <summary>Opens a surface's texture in the flat view, its own copy once it has one.</summary>
    public void Open(PaintTarget target)
    {
        Skins.Pick(target.Skin);
        _surface = target.Surface;
    }

    /// <summary>Opens the skin all surfaces share, which the flat view paints.</summary>
    public void OpenShared()
    {
        _surface = null;
        if (Texture.Target != Wanted)
        {
            ShowTexture();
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
        _changed = changes.Where(c => c.Target == Texture.Target).Aggregate(_changed, (area, c) => area.With(c.Area));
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
        _hand.Step();

        Plane.Step(dt);
        Tools.Undo.Disabled = Document?.CanUndo != true;
        Tools.Redo.Disabled = Document?.CanRedo != true;
        if (ShowsTexture && Texture.Target != Wanted)
        {
            ShowTexture();
        }
        else if (!_changed.IsEmpty && ShowsTexture && _session is { Document: { } document } session && Texture.Target is { } target)
        {
            Texture.Refresh(document.Finished(target), session.Job.Colors, _changed);
            _changed = default;
        }

        // The plane's faces arrive from another thread, some time after it opened.
        if (Plane.FacesReady && _outlined != (Plane.Faces, Texture.Target?.Skin))
        {
            _outlined = (Plane.Faces, Texture.Target?.Skin);
            Texture.Outline = _outlined is ({ } faces, { } skin) ? PaintOutline.Of(faces, skin) : Array.Empty<Vector2>();
        }
    }

    public void Fit(float scale)
    {
        _left.CustomMinimumSize = new Vector2(150f * scale, 0f);
        Layers.CustomMinimumSize = new Vector2(150f * scale, 0f);
        Layers.Fit(scale);
    }

    // The player's switch. The flat view keeps its zoom and its kind of view while it is gone.
    private void ShowTextures(bool on)
    {
        (Texture.Visible, Skins.Visible) = (on, on);
        ShowTexture();
        if (_options?.Load() is not { } saved || (saved.PaintTextureView ?? true) == on)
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
}
