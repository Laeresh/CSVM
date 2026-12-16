using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Mech3;
using CSVM.Spec;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>
/// The open job's working area. The tools and the texture list stand on the left, the colours and layers on the right, the
/// flat and the 3D view between them. It passes the session to its parts and keeps the two views on the same paint. Whoever
/// changes the session's document hands each change to <see cref="Painting"/>, then calls <see cref="Painted"/>.
/// </summary>
internal sealed partial class PaintWorkbench : HBoxContainer
{
    private readonly VBoxContainer _left = new();
    private PaintSession? _session;
    private PaintArea _changed;
    private (PaintedPlane? Faces, PaintTarget? Target) _outlined;

    public PaintWorkbench(GameData data, string dataRoot, PaintMessageBar messages)
    {
        Messages = messages;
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
        AddChild(new PaintHand(this));
        Skins.Picked += _ => ShowTexture();
        Layers.ViewPicked += Look;
        Layers.Outline.Toggled += on => Texture.ShowsOutline = on;
        Layers.Fitting.Pressed += Texture.Fit;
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

    /// <summary>Gets the job's three colours, or null without one.</summary>
    public byte[][]? Colours => _session?.Job.Colors;

    /// <summary>Shows <paramref name="session"/>'s open plane in every part.</summary>
    public void Show(PaintSession session)
    {
        _session = session;
        Layers.Show(session.Job.Colors);
        if (session.Document is { } document)
        {
            Skins.Show(document);
        }

        Repaint();
    }

    /// <summary>Notes changes of the document for the next save. The flat view takes their area on its next step.</summary>
    public void Painting(IReadOnlyList<PaintChange> changes)
    {
        _session?.Changed();
        _changed = changes.Where(c => c.Target == Texture.Target).Aggregate(_changed, (area, c) => area.With(c.Area));
    }

    /// <summary>Shows the finished change on the 3D view.</summary>
    // shortcut: the 3D view paints every texture again, up to 0.5 s with all surfaces copied, so it follows at a stroke's end.
    // A PaintPicture onto each texture the plane wears would follow the brush.
    public void Painted()
    {
        if (_session is { } session)
        {
            Plane.Show(session);
        }
    }

    /// <summary>Shows the document in both views again, whole.</summary>
    public void Repaint()
    {
        ShowTexture();
        Painted();
    }

    /// <summary>Shows one of the flat view's four views.</summary>
    public void Look(PaintViewKind kind)
    {
        Texture.Kind = kind;
        Layers.Look(kind);
        ShowTexture();
    }

    /// <summary>One frame: the 3D view, and what changed on the flat one since the last.</summary>
    public void Step(float dt)
    {
        Plane.Step(dt);
        Tools.Undo.Disabled = Document?.CanUndo != true;
        Tools.Redo.Disabled = Document?.CanRedo != true;
        if (!_changed.IsEmpty && _session is { Document: { } document } session && Texture.Target is { } target)
        {
            Texture.Refresh(document.Finished(target), session.Job.Colors, _changed);
            _changed = default;
        }

        // The plane's faces arrive from another thread, some time after it opened.
        if (Plane.FacesReady && _outlined != (Plane.Faces, Texture.Target))
        {
            _outlined = (Plane.Faces, Texture.Target);
            Texture.Outline = _outlined is ({ } faces, { } shown) ? PaintOutline.Of(faces, shown.Skin) : Array.Empty<Vector2>();
        }
    }

    public void Fit(float scale)
    {
        _left.CustomMinimumSize = new Vector2(150f * scale, 0f);
        Layers.CustomMinimumSize = new Vector2(150f * scale, 0f);
        Layers.Fit(scale);
    }

    private void ShowTexture()
    {
        if (_session is { Document: { } document } session && Skins.Skin is { } skin)
        {
            var target = document.Targets.First(t => t.Surface == null && t.Skin == skin);
            Texture.Show(target, document.Finished(target), session.Job.Colors);
            _changed = default;
        }
    }
}
