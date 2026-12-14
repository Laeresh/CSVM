using CSVM.Utils;
using Godot;

namespace CSVM.Flight.Hud;

/// <summary>One of CSVM's own HUD pictures, an SVG from <c>CSVM/data/hud</c>. It is rasterised again
/// whenever the size it is drawn at moves, so it stays sharp at any resolution.</summary>
public sealed class HudSvg
{
    private readonly string _path;
    private readonly string _svg;
    private ImageTexture? _texture;
    private float _unit = -1f; // px per SVG unit the texture holds

    private HudSvg(string path)
    {
        _path = path;
        _svg = FileAccess.GetFileAsString(path);
    }

    /// <summary>The picture named <paramref name="name"/>, or null when the build lacks it.</summary>
    public static HudSvg? Load(string name)
    {
        string path = $"res://data/hud/{name}.svg.bin";
        if (FileAccess.FileExists(path))
        {
            return new HudSvg(path);
        }

        Log.Warn("flight", $"hud art: {path} missing");
        return null;
    }

    /// <summary>The picture at <paramref name="unit"/> pixels per SVG unit, null when it does not
    /// rasterise.</summary>
    public ImageTexture? At(float unit)
    {
        if (Mathf.Abs(unit - _unit) < 0.001f)
        {
            return _texture;
        }

        _unit = unit;
        var image = new Image();
        if (image.LoadSvgFromString(_svg, unit) == Error.Ok)
        {
            return _texture = TextureUpload.Create(image);
        }

        Log.Warn("flight", $"hud art: {_path} did not rasterise at {unit:0.000} px per unit");
        return _texture = null;
    }
}
