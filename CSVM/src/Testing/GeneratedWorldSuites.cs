using System.Collections.Generic;
using System.IO;
using System.Linq;
using CSVM.Flight.Camera;
using CSVM.Mech3;
using CSVM.UI.Labs;
using Godot;

namespace CSVM.Testing;

/// <summary>The generated worlds' engine surfaces: the biome lab over the desert's profile, read through Godot as a session
/// reads it. Module entry: docs/architecture/Testing.md on src/Testing/*Suites.cs.</summary>
internal static class GeneratedWorldSuites
{
    [Suite("biome-lab",
        "the biome lab over the desert's profile: an applied hill edit replaces the read profile, so the next solve of desert seed 1 "
        + "lays higher ground; it asks for one restart and the next lab stands its camera at the pose the apply left. An apply with "
        + "nothing changed asks for none. Save writes a copy of the shipped profile with only that number changed, which reads back as "
        + "the applied profile, and a lab with no save path refuses Save and leaves the file alone")]
    internal static void BiomeLabApplies(TestContext ctx)
    {
        string source = ProjectSettings.GlobalizePath(BiomeProfile.FileOf("desert"));
        ctx.RequireData(source, $"the desert's profile on disk (a repo checkout's)");
        if (BiomeProfile.Named("desert") is not { } shipped)
        {
            ctx.Check(false, $"the desert's profile reads through Godot");
            return;
        }

        string file = Path.Combine(ctx.ScratchDir, "biome-lab", "desert_profile.json");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.Copy(source, file, overwrite: true);
        string text = File.ReadAllText(file);
        byte[] repo = File.ReadAllBytes(source);
        // Nodes the suite makes outside the tree, freed at the end; the restarted lab joins the tree for its _Ready.
        var made = new List<Node>();
        T Made<T>(T node)
            where T : Node
        {
            made.Add(node);
            return node;
        }

        var eye = Made(new Camera3D());
        var next = Made(new Camera3D());
        BiomeLab? restarted = null;
        try
        {
            var before = GeneratedWorld.Solve(SeamTiles.Load("desert"), 1);
            var spectator = Made(new SpectatorCamera(eye, new Vector3(-6000f, 700f, -6100f), new Vector3(-5000f, 400f, -5500f)));
            int restarts = 0;
            var lab = Made(new BiomeLab(shipped, shipped, () => restarts++, file, spectator));
            lab.Set("hills.depth", 260);
            bool applied = lab.Apply();
            var after = GeneratedWorld.Solve(SeamTiles.Load("desert"), 1);
            int rose = 0, fell = 0;
            float fade = before!.Profile.Pads.FadeMetres + 128f;
            // Deeper hills move field pads, which level the ground to their own mean, so pad ground is not compared.
            // The two quads past the fade cover the height samples the levelling's interpolation reaches.
            bool OnPad(float x, float z) => before.Pads.Concat(after!.Pads).Any(p => new Vector2(p.Position.X - x, p.Position.Z - z).Length() < (1.3f * p.Radius) + fade);
            for (int i = 0; i < 64; i++)
            {
                for (int j = 0; j < 64; j++)
                {
                    float x = GeneratedWorld.Centre.X + ((i - 31.5f) * 250f), z = GeneratedWorld.Centre.Y + ((j - 31.5f) * 250f);
                    if (OnPad(x, z))
                    {
                        continue;
                    }

                    float dh = after!.HeightAt(x, z) - before.HeightAt(x, z);
                    rose += dh > 0.01f ? 1 : 0;
                    fell += dh < -0.01f ? 1 : 0;
                }
            }

            ctx.Check(applied && restarts == 1 && ReferenceEquals(BiomeProfile.Named("desert"), lab.Edited) && after!.Profile.Hills.Depth == 260f,
                $"an applied hill edit replaces the read profile and asks for one restart (applied={applied}, restarts={restarts}, solved depth {after?.Profile.Hills.Depth})");
            ctx.Check(rose > 0 && fell == 0, $"the next solve of desert seed 1 lays higher ground, none lower ({rose} of 4096 points rose, {fell} fell)");

            var nextSpectator = Made(new SpectatorCamera(next, Vector3.Zero, Vector3.Forward));
            restarted = new BiomeLab(lab.Edited, shipped, () => restarts++, file, nextSpectator);
            ctx.Host.AddChild(restarted);
            ctx.Check(nextSpectator.Pose == spectator.Pose && !restarted.IsOpen,
                $"the lab of the restarted session stands its camera at the pose the apply left ({nextSpectator.Pose} against {spectator.Pose})");
            ctx.Check(!lab.Apply() && restarts == 1, $"an apply with nothing changed asks for no restart ({restarts})");

            string? saved = lab.Save();
            string written = File.ReadAllText(file);
            ctx.Check(saved == file && written == text.Replace("\"depth\": 130", "\"depth\": 260")
                    && BiomeProfile.Parse(written).ToJson() == lab.Edited.ToJson(),
                $"Save writes the copy with only the hill depth changed, and it reads back as the applied profile ({saved})");

            var exported = Made(new BiomeLab(lab.Edited, shipped, () => restarts++, null, null));
            ctx.Check(exported.Save() == null && File.ReadAllBytes(source).SequenceEqual(repo),
                $"a lab with no save path refuses Save and leaves the profile file alone");
        }
        finally
        {
            BiomeProfile.Replace(shipped);
            BiomeLab.DropCarried();
            restarted?.QueueFree();
            foreach (var node in made)
            {
                node.Free();
            }
        }
    }
}
