using System;
using System.Linq;
using CSVM.Mech3;
using CSVM.Spec;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>
/// The open job's working area. The tools and the texture list stand on the left, the colours and layers on the right, the
/// flat and the 3D view between them. It passes the session to its parts and keeps the two views on the same paint. A tool
/// draws into the session's document, then calls <see cref="Painted"/>.
/// </summary>
internal sealed partial class PaintWorkbench : HBoxContainer
{
    private readonly VBoxContainer _left = new();
    private PaintSession? _session;

    public PaintWorkbench(GameData data, string dataRoot, PaintMessageBar messages)
    {
        Messages = messages;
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
        Skins.Picked += _ => ShowTexture();
    }

    /// <summary>Gets the window's message bar, where a tool says why it does not paint.</summary>
    public PaintMessageBar Messages { get; }

    public PaintToolBar Tools { get; } = new();

    public PaintSkinList Skins { get; } = new();

    public PaintTextureView Texture { get; } = new();

    public PaintPlaneView Plane { get; }

    public PaintLayerPanel Layers { get; } = new();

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

    /// <summary>Notes a finished change of the document for the next save and shows it.</summary>
    public void Painted()
    {
        _session?.Changed();
        Repaint();
    }

    /// <summary>Shows the document in both views again, whole.</summary>
    // shortcut: every texture is tinted and uploaded again, so no brush may call it per dab. The brush uploads a PaintChange's area instead.
    public void Repaint()
    {
        if (_session is { } session)
        {
            ShowTexture();
            Plane.Show(session);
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
            Texture.Show(document.Finished(document.Targets.First(t => t.Surface == null && t.Skin == skin)), session.Job.Colors);
        }
    }
}
