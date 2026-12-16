using Godot;

namespace CSVM.UI.Paint;

/// <summary>The line at the window's foot where a refusal stands until the next action that works. A failed save shows here, and
/// so does a plane with no room left (<see cref="Mech3.PaintDocument.CanPaint"/>).</summary>
internal sealed partial class PaintMessageBar : Label
{
    public PaintMessageBar()
    {
        AutowrapMode = TextServer.AutowrapMode.WordSmart;
        AddThemeColorOverride("font_color", new Color(1f, 0.62f, 0.5f));
        Clear();
    }

    public void Refuse(string text) => (Text, Visible) = (text, true);

    public void Clear() => (Text, Visible) = (string.Empty, false);
}
