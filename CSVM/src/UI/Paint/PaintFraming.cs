using System;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>Where a picture lies in a view: its zoom in pixels a texel and the view's point its top left corner is at.
/// Engine-free.</summary>
internal sealed class PaintFraming
{
    /// <summary>The most pixels a texel takes.</summary>
    public const float Most = 40f;

    // TUNE: the share of the view a fitted picture takes.
    private const float Fitted = 0.96f;

    private Vector2 _view = Vector2.One;
    private Vector2 _picture = Vector2.One;
    private bool _fits = true;

    public float Zoom { get; private set; } = 1f;

    public Vector2 Origin { get; private set; }

    private float FitZoom => MathF.Max(MathF.Min(_view.X / _picture.X, _view.Y / _picture.Y) * Fitted, 0.001f);

    public Vector2 ToTexel(Vector2 at) => (at - Origin) / Zoom;

    public Vector2 ToView(Vector2 texel) => Origin + (texel * Zoom);

    /// <summary>A view of another size. A fitted picture is fitted again, another one keeps the texel in the middle.</summary>
    public void Resize(Vector2 view)
    {
        var middle = ToTexel(_view / 2f);
        _view = view.Max(Vector2.One);
        if (_fits)
        {
            Fit();
        }
        else
        {
            Place(middle, _view / 2f);
        }
    }

    /// <summary>Fits a picture of <paramref name="size"/> texels.</summary>
    public void Open(Vector2 size)
    {
        _picture = size;
        Fit();
    }

    public void Fit()
    {
        _fits = true;
        Zoom = FitZoom;
        Place(_picture / 2f, _view / 2f);
    }

    /// <summary>Zooms with the texel under a point of the view staying there.</summary>
    public void ZoomAt(Vector2 at, float factor)
    {
        var texel = ToTexel(at);
        _fits = false;
        Zoom = Math.Clamp(Zoom * factor, FitZoom / 2f, MathF.Max(Most, FitZoom));
        Place(texel, at);
    }

    public void Pan(Vector2 by)
    {
        _fits = false;
        Place(Vector2.Zero, Origin + by);
    }

    // The view's middle never leaves the picture, so that cannot get lost.
    private void Place(Vector2 texel, Vector2 at)
    {
        Origin = (at - (texel * Zoom)).Clamp((_view / 2f) - (_picture * Zoom), _view / 2f);
    }
}
