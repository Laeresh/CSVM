using System.Text;
using CSVM.Flight.Airframe;
using CSVM.Mech3.Anim;
using CSVM.Session.Objectives;
using CSVM.Utils;
using Godot;

namespace CSVM.Session.Campaign;

/// <summary>The sortie log's trace of a mission's <c>TRAVELERS</c> objectives, on the parent-driven clock. Every reference
/// is resolved and logged once. Then each such objective's state and the player's distance to it go out once every
/// <see cref="StepsPerLine"/> steps.</summary>
internal sealed class ObjectiveTrace
{
    private const int StepsPerLine = 60;

    private readonly ObjectiveScript _script;
    private int _tick;
    private bool _refsDone;

    public ObjectiveTrace(ObjectiveScript script) => _script = script;

    /// <summary>One step. <paramref name="runtime"/> finds the nodes a reference names, and <paramref name="player"/> is
    /// whose distance is told.</summary>
    public void Step(ObjectiveGraph graph, AnimRuntime? runtime, FlightController? player)
    {
        if (!_refsDone)
        {
            _refsDone = true;
            LogReferences(runtime);
        }

        if ((_tick++ % StepsPerLine) == 0)
        {
            LogDistances(graph, runtime, player);
        }
    }

    private void LogReferences(AnimRuntime? runtime)
    {
        foreach (var def in _script.Objectives)
        {
            if (def.Travelers is not { } spec)
            {
                continue;
            }

            string where;
            if (spec.WherePoint is { } pt)
            {
                where = Log.Format($"POINT ({pt[0]:0},{pt[1]:0},{pt[2]:0})");
            }
            else
            {
                var found = runtime?.FindNodes(spec.WhereNode ?? "");
                where = found is { Count: > 0 }
                    ? Log.Format($"NODE '{spec.WhereNode}' x{found.Count} -> ({found[0].GlobalPosition.X:0},{found[0].GlobalPosition.Y:0},{found[0].GlobalPosition.Z:0}) inTree={found[0].IsInsideTree()} vis={found[0].Visible}")
                    : $"NODE '{spec.WhereNode}' UNRESOLVED";
            }

            Log.Info("core", $"DIAGREF OBJ{def.Number} id={def.Identity?.Class.ToString() ?? "-"}/{def.Identity?.Priority.ToString() ?? "-"} dormant={def.BeginDormant}:{def.DormantUntil} who='{spec.Who}' r={spec.Radius:0} {where}");
        }
    }

    private void LogDistances(ObjectiveGraph graph, AnimRuntime? runtime, FlightController? player)
    {
        var sb = new StringBuilder();
        sb.Append($"DIAG t={_tick / StepsPerLine}s ");
        if (player != null)
        {
            sb.Append(Log.Format($"player=({player.WorldPosition.X:0},{player.WorldPosition.Y:0},{player.WorldPosition.Z:0}) "));
        }

        foreach (var def in _script.Objectives)
        {
            if (def.Travelers is not { } spec)
            {
                continue;
            }

            Vector3? refPos = spec.WherePoint is { } pt
                ? new Vector3(pt[0], pt[1], pt[2])
                : runtime?.FindNodes(spec.WhereNode ?? "") is { Count: > 0 } f
                    ? f[0].GlobalPosition
                    : null;
            string d = refPos is { } r && player != null ? Log.Format($"{player.WorldPosition.DistanceTo(r):0}") : "?";
            sb.Append(Log.Format($"| O{def.Number} {graph.StateOf(def.Number)}{(graph.CompletedOf(def.Number) ? "*" : "")} d={d}/r{spec.Radius:0} "));
        }

        Log.Info("core", $"{sb}");
    }
}
