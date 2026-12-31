using Godot;

namespace CSVM.UI.Paint;

/// <summary>The line at the window's foot where a refusal stands until the next action that works, or where
/// files were written. A failed save shows here, and so does a plane with no room left (<see cref="Mech3.Paint.PaintDocument.CanPaint"/>).</summary>
internal sealed partial class PaintMessageBar : Label
{
    public PaintMessageBar()
    {
        AutowrapMode = TextServer.AutowrapMode.WordSmart;
        Clear();
    }

    public void Refuse(string text) => Show(text, new Color(1f, 0.62f, 0.5f));

    public void Tell(string text) => Show(text, new Color(0.9f, 0.9f, 0.9f));

    public void Clear() => (Text, Visible) = (string.Empty, false);

    private void Show(string text, Color ink)
    {
        AddThemeColorOverride("font_color", ink);
        (Text, Visible) = (text, true);
    }
}
