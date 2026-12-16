using Godot;

namespace CSVM.UI.Paint;

/// <summary>The painting tools' column at the window's left. A tool adds its own buttons and options. The column takes no room
/// while it holds none.</summary>
internal sealed partial class PaintToolBar : PanelContainer
{
    private readonly VBoxContainer _tools = new();

    public PaintToolBar()
    {
        Visible = false;
        AddChild(_tools);
    }

    /// <summary>Adds one tool's controls below the ones before.</summary>
    public void Add(Control tool)
    {
        _tools.AddChild(tool);
        Visible = true;
    }
}
