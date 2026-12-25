using CSVM.Display;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary><see cref="StereoEyes.Span"/>, the one view the volumetric clouds are traced from for both of a headset's
/// eyes. It must hold every direction either eye sees, at the eye's own detail, or an eye's edge shows a smeared cloud.</summary>
public class StereoEyesTests
{
    private const float Out = 1.376f, In = 0.839f, Up = 0.966f, Down = 1.376f;

    /// <summary>Eyes that see further out than in, as a real headset's do, facing alike and turned outward.</summary>
    [Theory]
    [InlineData(0f)]
    [InlineData(5f)]
    public void The_span_holds_both_lopsided_eyes(float cantDeg)
    {
        var head = new Basis(new Vector3(0.3f, 0.8f, 0.5f).Normalized(), 1.1f);
        var at = new Vector3(-6578f, 1803f, -9038f);
        var left = Eye(head, at, -0.032f, cantDeg, -Out, In);
        var right = Eye(head, at, 0.032f, -cantDeg, -In, Out);
        var (view, scale) = StereoEyes.Span(left, right);

        Assert.True(view.Camera.Origin.DistanceTo(at) < 1e-2f);
        if (cantDeg == 0f)
        {
            Assert.Equal((Out + Out) / (Out + In), scale.X, 3);
            Assert.Equal(1f, scale.Y, 3);
        }

        var lowest = Vector2.Inf;
        var highest = -Vector2.Inf;
        foreach (var eye in new[] { left, right })
        {
            for (int k = 0; k < 25; k++)
            {
                var ndc = new Vector2((k % 5 / 2f) - 1f, (k / 5 / 2f) - 1f);
                var ray = Ray(eye, ndc);
                // The slab's lookup: the direction alone, at infinity.
                var local = view.Camera.Basis.Inverse() * ray;
                var clip = view.Lens * new Vector4(local.X, local.Y, local.Z, 0f);
                var found = new Vector2(clip.X, clip.Y) / clip.W;
                Assert.True(clip.W > 0f && Mathf.Abs(found.X) < 1.0001f && Mathf.Abs(found.Y) < 1.0001f, $"{ndc} falls at {found}");
                // The march traces that place along the very same direction.
                Assert.True(Ray(view, found).DistanceTo(ray) < 1e-4f);
                lowest = lowest.Min(found);
                highest = highest.Max(found);
            }
        }

        // No wider than the eyes need.
        Assert.True(lowest.DistanceTo(-Vector2.One) < 1e-3f && highest.DistanceTo(Vector2.One) < 1e-3f);
    }

    private static StereoEye Eye(Basis head, Vector3 at, float aside, float cantDeg, float low, float high)
    {
        const float N = StereoEyes.NearM;
        var turned = head * new Basis(Vector3.Up, Mathf.DegToRad(cantDeg));
        return new StereoEye(new Transform3D(turned, at + (head.X * aside)),
            Projection.CreateFrustum(low * N, high * N, -Down * N, Up * N, N, StereoEyes.FarM));
    }

    private static Vector3 Ray(StereoEye eye, Vector2 ndc)
    {
        var v = eye.Lens.Inverse() * new Vector4(ndc.X, ndc.Y, 1f, 1f);
        return (eye.Camera.Basis * (new Vector3(v.X, v.Y, v.Z) / v.W)).Normalized();
    }
}
