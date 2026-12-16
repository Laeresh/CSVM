using CSVM.Mech3;
using CSVM.Utils;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>The flat view: the finished texture as the plane wears it, fitted to its half of the window.</summary>
internal sealed partial class PaintTextureView : PanelContainer
{
    private readonly TextureRect _picture = new()
    {
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        TextureFilter = TextureFilterEnum.LinearWithMipmaps,
    };

    public PaintTextureView() => AddChild(_picture);

    /// <summary>Gets the texture shown, its rows top-down, or null before the first.</summary>
    public Texture2D? Picture => _picture.Texture;

    /// <summary>Shows <paramref name="skin"/> in the three paint colours.</summary>
    public void Show(PaintBitmap skin, byte[][] colours)
    {
        var image = Image.CreateFromData(skin.Width, skin.Height, false, Image.Format.Rgba8, PlanePainter.Tinted(skin, colours));
        image.GenerateMipmaps();
        _picture.Texture = TextureUpload.Create(image);
    }
}
