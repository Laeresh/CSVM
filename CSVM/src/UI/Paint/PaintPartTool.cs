using System;
using System.Collections.Generic;
using CSVM.Mech3.Paint;
using Godot;

namespace CSVM.UI.Paint;

/// <summary>Does something with the whole part of the plane a click meets, as hiding it, and stripes the part under the mouse.
/// It paints nothing and does nothing on the flat view. <see cref="PaintPlaneHand"/> gives it the press alone,
/// since there is nothing to do until the release.</summary>
internal sealed class PaintPartTool(string name, Key key, Action<Vector2> act) : PaintTool(name, key)
{
    public override bool Paints => false;

    public override PaintOptions Options(PaintPen pen) => PaintOptions.None;

    public override IReadOnlyList<PaintChange> Press(PaintSpot spot, Vector2 at) => Nothing;

    public override void Press(PaintAim aim, Vector2 at) => Press(at);

    public void Press(Vector2 at) => act(at);

    public override void Draw(PaintPlaneView view, PaintPen pen, Color colour) => view.DrawPart();
}
