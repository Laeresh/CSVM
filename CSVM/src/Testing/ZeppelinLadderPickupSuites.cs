using System.Linq;
using System.Text;
using CSVM.Mech3;
using Godot;

namespace CSVM.Testing;

/// <summary>The suite over CM22's ladder pickup of Waldo, flown on a hull turned off the world axes.
/// Each of three definitions hangs the composition frame on a gas bag, and the pickup film is keyed
/// inside it. The original's OBJECT_ADD_CHILD keeps the child's local transform, so the frame turns
/// with the hull (docs/formats/anim-definitions/cutscenes.md).</summary>
internal static class ZeppelinLadderPickupSuites
{
    private const string Chapter = "C5";
    private const string Folder = "M02";
    private const float StepDt = 1f / 60f;
    private const string Hull = "workersvoyagezep";
    private const string Frame = "carney_pickup_parent";
    private const string PickupAnim = "lookat_carneypkup";

    // An off-axis hull heading, near the reported error, so a frame left on the world axes misses
    // the hull by far more than the tolerance.
    private const float HullYawDeg = 120f;

    // How far the film's aircraft may head off the hull's axis: the SI script itself flies it
    // about 3 degrees off.
    private const float HeadingToleranceDeg = 6f;

    // How far into the film the heading is read, long enough for the player's script to pose it.
    private const int FilmFrames = 60;

    // The three definitions carney_chooses picks between, one per gas bag.
    private static readonly string[] Hangs = { "carney_front", "carney_middle", "carney_back" };

    [Suite("anim-zeppelin-ladder-facing",
        "CM22's ladder pickup over C5/M02's BUILT world with the zeppelin turned off the world "
        + "axes: each of carney_front, carney_middle and carney_back hangs carney_pickup_parent on "
        + "its gas bag turning with the hull, and the pickup film's aircraft and rope ladder keyed "
        + "inside it head along the zeppelin within a few degrees")]
    internal static void ZeppelinLadderFacing(TestContext ctx)
    {
        ctx.RequireData(ctx.ChapterTextures(Chapter), $"{Chapter} textures");
        var report = new StringBuilder();
        ctx.CutsceneRoots = true;
        try
        {
            foreach (var hang in Hangs)
            {
                ctx.WithWorld(Chapter, collision: false, Folder, world => Drive(ctx, world, hang, report));
            }
        }
        finally
        {
            ctx.CutsceneRoots = false;
        }

        ctx.WriteArtifact($"test-zeppelin-ladder-facing-{Chapter}-{Folder}.txt", report.ToString());
        ctx.Note($"hung {Chapter}/{Folder}'s pickup frame on each gas bag and read the film's heading against the hull");
    }

    private static void Drive(TestContext ctx, TestWorld world, string hang, StringBuilder report)
    {
        var hulls = world.Runtime.FindNodes(Hull);
        ctx.Check(hulls.Count == 1, $"{Chapter}/{Folder} builds one '{Hull}'");
        if (hulls.Count != 1)
        {
            return;
        }

        var hull = hulls[0];
        hull.GlobalTransform = new Transform3D(
            Basis.FromEuler(new Vector3(0f, Mathf.DegToRad(HullYawDeg), 0f)), hull.GlobalPosition);
        string? bag = GasBagOf(world, hang);
        world.Runtime.Play(hang);
        world.Runtime.Advance(StepDt);
        var frames = world.Runtime.FindNodes(Frame);
        var frame = frames.Count > 0 ? frames[0] : null;
        string? parent = (frame?.GetParent() as Node)?.Name;
        ctx.Check(bag != null && parent == bag, $"'{hang}' hangs '{Frame}' on '{bag}' (read '{parent}')");
        if (frame == null)
        {
            return;
        }

        float frameOff = Off(frame.GlobalBasis, hull.GlobalBasis);
        ctx.Check(frameOff < 1f,
            $"'{hang}': the frame on '{bag}' turns with the hull ({frameOff:0.#} deg off it)");

        world.Runtime.Play(PickupAnim);
        for (int i = 0; i < FilmFrames; i++)
        {
            world.Runtime.Advance(StepDt);
        }

        // The index scopes by where a node was built, and both were reparented in since.
        var players = world.Runtime.FindNodes("player").Where(n => n.GetParent() == frame).ToList();
        var ladders = world.Runtime.FindNodes("rope_ladder").Where(n => n.GetParent() == frame).ToList();
        ctx.Check(players.Count > 0 && ladders.Count > 0,
            $"'{PickupAnim}' keys the aircraft and the rope ladder inside the frame");
        if (players.Count == 0 || ladders.Count == 0)
        {
            return;
        }

        float heading = Off(players[0].GlobalBasis, hull.GlobalBasis);
        report.AppendLine($"{hang}: bag={bag} frame-off={frameOff:0.##} aircraft-off={heading:0.##} " +
            $"ladder-yaw-in-hull={Yaw(hull.GlobalBasis.Inverse() * ladders[0].GlobalBasis):0.##} " +
            $"ladder-yaw-in-frame={Yaw(ladders[0].Basis):0.##}");
        ctx.Check(heading < HeadingToleranceDeg,
            $"'{hang}': the pickup's aircraft heads along the zeppelin ({heading:0.#} deg off it)");
        float ladderGap = Mathf.Abs(Mathf.AngleDifference(
            Mathf.DegToRad(Yaw(hull.GlobalBasis.Inverse() * ladders[0].GlobalBasis)),
            Mathf.DegToRad(Yaw(ladders[0].Basis))));
        ctx.Check(Mathf.RadToDeg(ladderGap) < 1f,
            $"'{hang}': the rope ladder faces the hull the way its script faces it in the frame");
    }

    // The gas bag the definition's own OBJECT_ADD_CHILD names for the frame.
    private static string? GasBagOf(TestWorld world, string hang)
    {
        foreach (var def in world.Session.Program.ByAnimName(hang))
        {
            foreach (var seq in def.Sequences)
            {
                foreach (var ev in seq.Events)
                {
                    if (ev.Kind == "ObjectAddChild" && ev.Data.Str("child") == Frame)
                    {
                        return ev.Data.Str("parent");
                    }
                }
            }
        }

        return null;
    }

    // The ground-plane angle between two forward (-Z) axes, in degrees.
    private static float Off(Basis a, Basis b) =>
        Mathf.RadToDeg(Mathf.Abs(Mathf.AngleDifference(Mathf.DegToRad(Yaw(a)), Mathf.DegToRad(Yaw(b)))));

    private static float Yaw(Basis b)
    {
        var f = -b.Z;
        return Mathf.RadToDeg(Mathf.Atan2(-f.X, -f.Z));
    }
}
