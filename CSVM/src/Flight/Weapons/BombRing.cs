using CSVM.Flight.Airframe;
using CSVM.Utils;
using Godot;

namespace CSVM.Flight.Weapons;

/// <summary>
/// The glidebomb's aim on the ground. While the selected pylon holds an armed bomb, a thin ring marks where a
/// drop now lands. The point is <see cref="Ballistics.BombImpact"/>'s, the fall the pool flies. It sizes with the eye's distance so it reads alike near and far. Built only for a fit carrying a bomb,
/// so no other flight draws anything new.
/// </summary>
public sealed partial class BombRing : MeshInstance3D
{
    /// <summary>TUNE. The ring's radius per metre from the eye, about a degree across, and its least radius, m.</summary>
    public const float RadiusPerMetre = 0.018f, MinRadius = 3f;

    /// <summary>TUNE. The ring's width as a share of its radius.</summary>
    public const float Width = 0.14f;

    // The fall is asked of the ground once per this many fixed steps, a ray each frame per chord. A chord of 24 sags
    // under 0.2 m at 60 Hz, well inside the ring's least radius.
    internal const int Stride = 24;

    // The longest fall the ring looks along, in fixed steps: 20 s at 60 Hz, a drop of about 2 km. Past it no ring shows,
    // which caps a fall that meets nothing at 50 rays a frame.
    internal const int MaxSteps = 1200;

    // Lifted off the struck surface along its normal, so the ground does not cover it.
    private const float Lift = 0.4f;

    private const int Segments = 48;

    private static readonly Color Tint = new(1f, 0.86f, 0.45f, 0.6f);

    private readonly FlightController _pilot;
    private readonly PhysicsRayQueryParameters3D _ray = new() { CollisionMask = CollisionLayers.World };

    /// <summary>A ring for <paramref name="pilot"/>'s bomb, hidden until a bomb is selected.</summary>
    public BombRing(FlightController pilot)
    {
        _pilot = pilot;
        Name = "bomb_ring";
        TopLevel = true;
        Visible = false;
        CastShadow = ShadowCastingSetting.Off;
        Mesh = RingMesh();
    }

    /// <summary>Where the ring last lay, or null while it is hidden.</summary>
    public Vector3? Point { get; private set; }

    /// <summary>Places the ring for this frame's drawn pose.</summary>
    public override void _Process(double delta) => Place(GetViewport()?.GetCamera3D()?.GlobalPosition);

    /// <summary>Places the ring for a drop now, sized for an eye at <paramref name="eye"/> (else the release
    /// point). It hides when no armed bomb is selected or the fall meets nothing.</summary>
    public void Place(Vector3? eye)
    {
        var weapons = _pilot.Weapons;
        int pylon = weapons.SelectedPylon;
        Point = null;
        if (weapons.Loadout is { } fit && pylon >= 0 && pylon < fit.Hardpoints.Count
            && fit.Hardpoints[pylon] is { Weapon.IsBomb: true } hp && hp.Armed(weapons.InfiniteAmmo)
            && GetWorld3D()?.DirectSpaceState is { } space)
        {
            var normal = Vector3.Up;
            var from = hp.Pylon.GlobalPosition;
            Point = Ballistics.BombImpact(from, _pilot.WorldVelocity, GameClock.FixedDt, (a, b) =>
            {
                (_ray.From, _ray.To) = (a, b);
                using var hit = space.IntersectRay(_ray);
                if (hit.Count == 0)
                    return null;
                normal = (Vector3)hit["normal"];
                return (Vector3)hit["position"];
            }, Stride, MaxSteps);
            if (Point is { } at)
            {
                float radius = Mathf.Max(MinRadius, at.DistanceTo(eye ?? from) * RadiusPerMetre);
                var up = normal.Normalized();
                var side = up.Cross(Mathf.Abs(up.Dot(Vector3.Forward)) > 0.9f ? Vector3.Right : Vector3.Forward).Normalized();
                GlobalTransform = new Transform3D(new Basis(side, up, side.Cross(up)).Scaled(Vector3.One * radius), at + (up * Lift));
            }
        }
        Visible = Point != null;
    }

    // A flat annulus in XZ, outer radius 1, unshaded and see-through, drawn from both sides.
    private static ArrayMesh RingMesh()
    {
        var verts = new Vector3[Segments * 2];
        var index = new int[Segments * 6];
        for (int i = 0; i < Segments; i++)
        {
            float a = Mathf.Tau * i / Segments;
            var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            verts[i * 2] = dir * (1f - Width);
            verts[(i * 2) + 1] = dir;
            int j = (i + 1) % Segments;
            index[(i * 6) + 0] = i * 2;
            index[(i * 6) + 1] = (i * 2) + 1;
            index[(i * 6) + 2] = (j * 2) + 1;
            index[(i * 6) + 3] = i * 2;
            index[(i * 6) + 4] = (j * 2) + 1;
            index[(i * 6) + 5] = j * 2;
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)ArrayMesh.ArrayType.Max);
        arrays[(int)ArrayMesh.ArrayType.Vertex] = verts;
        arrays[(int)ArrayMesh.ArrayType.Index] = index;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(0, new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            AlbedoColor = Tint,
            NoDepthTest = false,
        });
        return mesh;
    }
}
