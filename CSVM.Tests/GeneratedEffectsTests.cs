using System;
using System.IO;
using System.Linq;
using CSVM.Flight.Airframe;
using CSVM.Mech3.Files;
using CSVM.Mech3.Generated;
using Godot;
using Xunit;

namespace CSVM.Tests;

/// <summary>Our own world effects (<see cref="GeneratedEffects"/>) and the debris fall a model naming them takes,
/// without the engine.</summary>
[Trait("Tier", "Quick")]
public class GeneratedEffectsTests
{
    /// <summary>Each effect of ours has a definition on its own root and a pool. Each puffer draws sprites that lie
    /// in the folder, is switched off again, and is out before the effect's own length ends its instance.</summary>
    [Fact]
    public void EveryEffectOfOursResolves()
    {
        var defs = GeneratedEffects.Definitions();
        Assert.Equal(GeneratedEffects.Names, defs.Select(d => d.AnimName));
        foreach (var def in defs)
        {
            string name = def.AnimName!;
            Assert.True(GeneratedEffects.Owns(name), name);
            Assert.Equal(name, def.Name);
            Assert.True(GeneratedEffects.SlotsOf(name) > 0, name);
            var puffs = def.Sequences.SelectMany(s => s.Events).Where(e => e.Kind == "PufferState").ToList();
            var on = puffs.Where(e => e.Data.Num("active_state") >= 1f).ToList();
            Assert.NotEmpty(on);
            foreach (var ev in on)
            {
                var state = PufferState.FromAnimEvent(ev.Data);
                var off = Assert.Single(puffs, e => e.Data.Num("active_state") < 1f && e.Data.Str("name") == state.Name);
                Assert.True(off.StartTime > ev.StartTime, $"{name}: {state.Name}");
                Assert.True(off.StartTime + state.LifetimeMax < GeneratedEffects.SecondsOf(name), $"{name}: {state.Name} outlives its instance");
                var frames = state.Textures.Concat(state.TextureSequence.Select(f => f.Texture)).ToList();
                Assert.NotEmpty(frames);
                foreach (string frame in frames)
                {
                    Assert.StartsWith("pm_", frame);
                    Assert.Contains(frame[3..], GeneratedEffects.Stems);
                    Assert.True(File.Exists(Path.Combine(GeneratedEffects.Folder, frame[3..] + ".png.bin")), frame);
                }
            }
        }
    }

    /// <summary>The keys no original state authors reach the puffer state where an effect of ours writes them
    /// and keep their inert defaults elsewhere. A blast, and nothing else of ours, is in the burst light's sets.</summary>
    [Fact]
    public void OurOwnKeysAndTheBurstLightSets()
    {
        PufferState State(string effect, string puffer) => GeneratedEffects.Definitions().Single(d => d.AnimName == effect).Sequences
            .SelectMany(s => s.Events).Where(e => e.Kind == "PufferState" && e.Data.Num("active_state") >= 1f)
            .Select(e => PufferState.FromAnimEvent(e.Data)).Single(s => s.Name == puffer);

        Assert.True(State(GeneratedEffects.HouseBlast, "embers").Bounce > 0f);
        Assert.Equal(9f, State(GeneratedEffects.HouseFire, "flames").FireLightSize);
        Assert.True(State(GeneratedEffects.HouseSmoke, "column").SoftParticles);
        var dust = State(GeneratedEffects.DebrisDust, "dust");
        Assert.Equal((0f, 0f, (bool?)null, 0f), (dust.Bounce, dust.FireLightSize, dust.SoftParticles, dust.NearSoft));

        // A sprite of ours fades in past a cull depth far inside the original's 70 m.
        var flames = State(GeneratedEffects.HouseFire, "flames");
        Assert.True(flames.NearSoft > 0f && flames.NearFadeStart < 20f && flames.NearFadeEnd == flames.NearFadeStart);

        foreach (string name in GeneratedEffects.Names)
        {
            bool blast = name.EndsWith("_blast", StringComparison.Ordinal);
            Assert.Equal(blast, EffectCatalogue.IsBurstLight(name));
            Assert.Equal(blast, EffectCatalogue.BurstLightShape(name) != null);
        }

        // A standing smoke's puffs live no longer than one call emits, so two calls of a source overlap and no more.
        foreach (string name in new[] { GeneratedEffects.StackSmoke, GeneratedEffects.HeapSmoke })
        {
            Assert.InRange(GeneratedEffects.SecondsOf(name), GeneratedEffects.StandingEvery, (2f * GeneratedEffects.StandingEvery) + 1f);
            Assert.True(GeneratedEffects.SlotsOf(name) >= 2);
        }

        // A locomotive's smoke is called every TrainSmokeEvery seconds; every call still emitting or puffing has a copy.
        Assert.True(GeneratedEffects.SlotsOf(GeneratedEffects.TrainSmoke)
            >= MathF.Ceiling(GeneratedEffects.SecondsOf(GeneratedEffects.TrainSmoke) / GeneratedEffects.TrainSmokeEvery));
    }
    /// <summary>A program gains our definitions only where the gamez holds their anchor roots, and the world-effects
    /// bind list names them only then. The program it was given stays as it was.</summary>
    [Fact]
    public void AProgramGainsOurEffectsOnlyWhereTheirRootsAreStaged()
    {
        var gamez = new GameZ();
        var program = AnimProgram.FromDefinitions(Array.Empty<AnimDefinition>());
        Assert.Same(program, GeneratedEffects.Extend(program, gamez));
        Assert.DoesNotContain(EffectCatalogue.WorldEffectAnimNames(program), GeneratedEffects.Owns);

        GeneratedEffects.Stage(gamez);
        GeneratedEffects.Stage(gamez);
        Assert.Equal(GeneratedEffects.Names, gamez.Nodes.Select(n => n.Name));
        var extended = GeneratedEffects.Extend(program, gamez);
        Assert.All(GeneratedEffects.Names, n => Assert.Single(extended.ByAnimName(n)));
        Assert.Equal(GeneratedEffects.Names, EffectCatalogue.WorldEffectAnimNames(extended).Where(GeneratedEffects.Owns));
        Assert.Empty(program.Defs);
    }

    /// <summary>Every destructible model with a baked atlas names effects of our own for its death, by class, over
    /// the chapter set it replaced. Every model of tiling materials and every landmark names chapter effects alone.</summary>
    [Fact]
    public void TheBakedModelsNameOurEffectsAndTheOthersTheChapters()
    {
        var building = GeneratedModels.EffectsOf("house");
        foreach (string name in GeneratedModels.Names)
        {
            var fx = GeneratedModels.EffectsOf(name);
            Assert.All(new[] { fx.Smoke, fx.Fire }, n => Assert.Contains(n, EffectCatalogue.EffectAnimNames));
            if (!GeneratedCatalogueTests.Baked(name) || GeneratedModels.Stands(name))
            {
                Assert.Null(fx.Landing);
                Assert.Null(fx.Borrowed);
                Assert.All(fx.Death, n => Assert.Contains(n, EffectCatalogue.EffectAnimNames));
                continue;
            }
            Assert.NotEmpty(fx.Death);
            Assert.All(fx.Death.Append(fx.Landing!), n => Assert.True(GeneratedEffects.Owns(n), $"{name}: {n}"));
            Assert.All(fx.Borrowed!.Death, n => Assert.Contains(n, EffectCatalogue.EffectAnimNames));
            Assert.Same(fx.Borrowed, GeneratedModels.EffectsOf(name + "_borrowed"));
        }
        Assert.Equal(new[] { "large_fireball", "great_balls_of_fire", "large_black_smokeball" }, building.Death);
        Assert.Equal(("sputter_black_smoke_obj", "sputter_fire_smoke_obj"), (building.Smoke, building.Fire));
        Assert.Same(building, GeneratedModels.EffectsOf("company_house_borrowed"));
        Assert.Same(GeneratedModels.EffectsOf("company_house"), GeneratedModels.EffectsOf("company_house_3"));
        Assert.Equal("company_house", GeneratedModels.BaseOf("company_house_borrowed"));

        // One model of each class.
        Assert.Contains(GeneratedEffects.HouseBlast, GeneratedModels.EffectsOf("company_house").Death);
        Assert.Same(GeneratedModels.EffectsOf("company_house"), GeneratedModels.EffectsOf("control_tower"));
        Assert.Contains(GeneratedEffects.LargeBlast, GeneratedModels.EffectsOf("tipple").Death);
        Assert.Contains(GeneratedEffects.SmallBlast, GeneratedModels.EffectsOf("boxcar").Death);
        Assert.Contains(GeneratedEffects.OilFire, GeneratedModels.EffectsOf("fuel_dump").Death);
        Assert.Same(GeneratedModels.EffectsOf("fuel_dump"), GeneratedModels.EffectsOf("still"));
        Assert.True(GeneratedModels.EffectsOf("still").Pops > 0);
        // The sortie models: ammunition cooks off after a small blast, the drums burn as fuel, the tarpaulin as a shed.
        Assert.Contains(GeneratedEffects.SmallBlast, GeneratedModels.EffectsOf("flak_pit").Death);
        Assert.True(GeneratedModels.EffectsOf("flak_pit").Pops > 0);
        Assert.Same(GeneratedModels.EffectsOf("flak_pit"), GeneratedModels.EffectsOf("dump_stack"));
        Assert.Same(GeneratedModels.EffectsOf("fuel_dump"), GeneratedModels.EffectsOf("dump_drums"));
        Assert.Same(GeneratedModels.EffectsOf("boxcar"), GeneratedModels.EffectsOf("dump_tarp"));
        Assert.DoesNotContain(GeneratedModels.EffectsOf("log_deck").Death, n => n.EndsWith("_blast", StringComparison.Ordinal));
        Assert.Contains(GeneratedEffects.TimberFire, GeneratedModels.EffectsOf("fence_split").Death);
        var mast = GeneratedModels.EffectsOf("radio_mast");
        Assert.True(mast.Topple);
        Assert.Equal(GeneratedEffects.DebrisDust, mast.Landing);
        Assert.DoesNotContain(mast.Death, n => n.EndsWith("_blast", StringComparison.Ordinal));
    }

    /// <summary>Every model that dies plays the original sounds of the chapter object closest to its class, at that
    /// object's times. Each pop adds a crate's sound at the middle of the pop's draw.</summary>
    [Fact]
    public void EveryModelThatDiesPlaysItsClosestChapterObjectsSounds()
    {
        const string air = "air_mixed_exp_sg", ground = "ground_mixed_exp_sg";
        Assert.All(GeneratedModels.Names.Where(n => !GeneratedModels.Stands(n)), n => Assert.NotEmpty(GeneratedModels.SoundsOf(n)));
        void Same(string model, params (float At, string Name)[] want)
        {
            var got = GeneratedModels.SoundsOf(model);
            Assert.Equal(want.Select(w => w.Name), got.Select(g => g.Name));
            Assert.All(want.Zip(got), p => Assert.Equal(p.First.At, p.Second.At, 3));
        }

        Same("company_house", (0f, ground), (0f, air), (3.5f, air)); // C1 s_build, m_build
        Same("tipple", (0.6f, air)); // C4 shaft, mineshack
        Same("house", (0.6f, air)); // the mineshack, whose burst a building plays
        Same("boxcar", (0f, ground)); // C1 crate, trcargo, C1B freight: box_gen_destroy
        Same("log_deck", (0f, ground));
        Same("crate", (0f, ground));
        Same("locomotive", (0f, air), (0.5f, air), (1f, air)); // C4 train01, destroy_car01
        Same("radio_mast", (0.6f, air)); // C1 ap_radiotwr
        Same("fuel_dump", (0f, "plane_destroy_sg"), (0f, air), (3.5f, air), (0.6f, ground), (1.2f, ground), (1.8f, ground)); // C1 refuel
        Same("flak_pit", (0f, ground), (0.6f, ground), (1.2f, ground), (1.8f, ground));
        Assert.Equal(new[] { air, ground, "plane_destroy_sg" }.Order(), GeneratedModels.SoundNames.Order());
    }
    /// <summary>A debris piece's fall is a function of the seed, the model and the piece: drawn twice it is the same
    /// arc at every step. It starts inside the body, never sinks under its rest height and lands without a jump.
    /// It rests exactly where the wreck lays it, inside the five seconds the in-engine suite waits.</summary>
    [Fact]
    public void ADebrisPieceFallsTheSameWayTwiceAndRestsWhereTheWreckLaysIt()
    {
        var rest = new Transform3D(new Basis(Vector3.Up, 0.7f), new Vector3(5f, 0.05f, -3f));
        for (int piece = 0; piece < 7; piece++)
        {
            var a = GeneratedModels.Arc.Draw(7, 3, piece, rest, 6f, 3f);
            var b = GeneratedModels.Arc.Draw(7, 3, piece, rest, 6f, 3f);
            Assert.Equal(a, b);
            Assert.NotEqual(a, GeneratedModels.Arc.Draw(8, 3, piece, rest, 6f, 3f));
            Assert.InRange(a.Seconds, 1f, 5f);
            Assert.Equal(a.From, a.At(0f).Origin);
            Assert.InRange(a.From.Y, 1.8f, 4.2f);
            float top = a.From.Y;
            for (float t = 0f; t < a.Seconds; t += 1f / 60f)
            {
                var pose = a.At(t);
                Assert.Equal(pose, b.At(t));
                Assert.True(pose.Origin.Y >= rest.Origin.Y - 1e-3f, $"piece {piece} at {t} s is under its rest height");
                top = Math.Max(top, pose.Origin.Y);
            }
            Assert.True(top > a.From.Y + 1f, $"piece {piece} rises");
            Assert.True(a.At(a.Flight - 1e-3f).Origin.DistanceTo(a.At(a.Flight + 1e-3f).Origin) < 0.1f, $"piece {piece} lands without a jump");
            Assert.Equal(rest, a.At(a.Seconds));
            Assert.Equal(rest, a.At(100f));
        }

        // A long piece is heavy: it rises less than a short one on the same draws, so it is down sooner.
        Assert.True(GeneratedModels.Arc.Draw(7, 3, 0, rest, 6f, 4.5f).Flight < GeneratedModels.Arc.Draw(7, 3, 0, rest, 6f, 1f).Flight);
    }

    /// <summary>A toppling model stands at first, lies flat at the end and leans ever faster between.</summary>
    [Fact]
    public void ATopplingModelLeansEverFasterAndLiesFlat()
    {
        Assert.Equal(0f, GeneratedModels.Tip(0f, 3f));
        Assert.Equal(Mathf.Pi * 0.5f, GeneratedModels.Tip(3f, 3f), 4);
        Assert.Equal(GeneratedModels.Tip(3f, 3f), GeneratedModels.Tip(9f, 3f));
        float first = GeneratedModels.Tip(1f, 3f), second = GeneratedModels.Tip(2f, 3f) - first, third = GeneratedModels.Tip(3f, 3f) - GeneratedModels.Tip(2f, 3f);
        Assert.True(first > 0f && second > first && third > second);
    }
}