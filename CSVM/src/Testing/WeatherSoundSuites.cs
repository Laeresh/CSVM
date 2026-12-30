using System;
using System.Collections.Generic;
using System.Linq;
using CSVM.Effects;
using CSVM.Mech3.Scene;
using CSVM.Session.World;
using CSVM.Utils;
using Godot;

namespace CSVM.Testing;

/// <summary>The weather kinds' sound over no world: the players each kind builds, the loops' levels by height,
/// and a seeded flash's clap time.</summary>
internal static class WeatherSoundSuites
{
    [Suite("weather-sound",
        "every weather kind's sound over no world: no kind, clear, light, medium and heavy build no player, rain builds the rain "
        + "loop, a storm the rain and wind loops and the clap, a sandstorm the wind loop, each off its shipped file with the "
        + "loops looping. Rain fades out through the rain's band, a storm's wind is the same at every height, and a sandstorm's "
        + "falls to its floor over the dust's top. A rewound storm's first flash schedules its clap at its distance over the "
        + "speed of sound, and the clap plays on the frame the lightning's clock passes it")]
    internal static void WeatherKindsSound(TestContext ctx)
    {
        var savedClock = GameClock.Current;
        var camera = new Camera3D { Name = "sound-eye" };
        var hud = new Node { Name = "sound-hud" };
        var sun = new DirectionalLight3D { Name = "sound-sun" };
        var root = new Node3D { Name = "sound-root" };
        var owned = new List<Node> { camera, hud, sun, root };
        foreach (var node in owned)
            ctx.Host.AddChild(node);
        try
        {
            var clock = GameClock.Current = new GameClock { Mode = GameClock.RunMode.FixedStep };
            var rigs = new List<Flight.Rigs.PlayerRig> { new() { Index = 0, Camera = camera, HudParent = hud } };
            (WeatherRig Rig, WeatherAudio? Audio) Fly(string biome, string? kind)
            {
                Rng.Rewind();
                var args = new List<string> { $"--stage=generated:{biome},1" };
                if (kind != null)
                    args.Add($"--weather={kind}");
                var rigSpec = Spec.SessionSpec.Parse(args.ToArray());
                var rig = new WeatherRig(rigSpec.World, rigSpec.Look, root, sun);
                rig.Build(BiomeSky.Weather(biome, "day"), rigs, Array.Empty<HorizonZone>(), _ => { });
                var audio = WeatherAudio.Create(rig);
                if (audio != null)
                {
                    ctx.Host.AddChild(audio);
                    owned.Add(audio);
                }
                return (rig, audio);
            }

            foreach (string? kind in new[] { null, "clear", "light", "medium", "heavy" })
            {
                var (_, silent) = Fly("islands", kind);
                ctx.Check(silent == null, $"{kind ?? "no kind"}: no weather sound is built");
            }

            static string Describe(WeatherAudio audio) =>
                string.Join(", ", audio.Players.Select(p => $"{((AudioStreamMP3)p.Stream).Loop}/{p.Bus}"));
            bool Built(WeatherAudio? audio, int loops, int claps) => audio != null
                && audio.Players.Count() == loops + claps
                && audio.Players.All(p => p.Stream is AudioStreamMP3 && p.Bus == AudioBuses.Effects)
                && audio.Players.Count(p => ((AudioStreamMP3)p.Stream).Loop) == loops;

            var (rainRig, rain) = Fly("islands", "rain");
            ctx.Check(Built(rain, 1, 0) && rain!.Levels == (0f, 0f), $"rain: one looping player, {(rain == null ? "none" : Describe(rain))}");
            var (stormRig, storm) = Fly("islands", "storm");
            ctx.Check(Built(storm, 2, 1), $"a storm: two looping players and the clap, {(storm == null ? "none" : Describe(storm))}");
            var (dustRig, dust) = Fly("plains", "sandstorm");
            ctx.Check(Built(dust, 1, 0), $"a sandstorm: one looping player, {(dust == null ? "none" : Describe(dust))}");
            if (rain == null || storm == null || dust == null)
                return;

            var band = stormRig.Mission!.PrecipBand;
            float full = Effects.WeatherSound.RainLevel(2f);
            storm.Tick(band.Bottom - 100f);
            var low = storm.Levels;
            storm.Tick(band.Top + 100f);
            var high = storm.Levels;
            ctx.Check(MathF.Abs(low.Rain - full) < 1e-5f && high.Rain == 0f && low.Wind > 0f && low.Wind == high.Wind,
                $"a storm's rain {low.Rain:0.000} under its band {band.Bottom:0}-{band.Top:0} m and {high.Rain:0.000} over it; its wind {low.Wind:0.000} and {high.Wind:0.000}");
            rain.Tick(rainRig.Mission!.PrecipBand.Bottom - 100f);
            ctx.Check(rain.Levels.Rain > 0f && rain.Levels.Rain < full && rain.Levels.Wind == 0f,
                $"rain's loop {rain.Levels.Rain:0.000} is under a storm's {full:0.000}, and it has no wind");
            var held = rain.Players.First();
            bool sounding = held.Playing;
            held.StreamPaused = true;
            rain.Tick(rainRig.Mission!.PrecipBand.Bottom - 100f);
            ctx.Check(sounding && held.StreamPaused && !held.Playing, $"a sounding rain loop ({sounding}) the pause menu holds stays held through a tick");
            held.StreamPaused = false;
            var layer = dustRig.Mission!.DustLayer!.Value;
            dust.Tick(layer.Bottom - 50f);
            float inside = dust.Levels.Wind;
            dust.Tick(layer.Top + 50f);
            ctx.Check(inside == Effects.WeatherSound.WindLevel(5f) && MathF.Abs(dust.Levels.Wind - (inside * Effects.WeatherSound.DustFloor)) < 1e-5f,
                $"a sandstorm's wind {inside:0.000} in the dust {layer.Bottom:0}-{layer.Top:0} m and {dust.Levels.Wind:0.000} over its top");

            // The first flash of a rewound storm, and its clap a distance over the speed of sound later.
            Lightning.Flash? first = null;
            stormRig.Flashed += flash => first ??= flash;
            float? scheduled = null, played = null;
            for (int i = 0; i < 60 * 30 && played == null; i++)
            {
                clock.BeginFrame(GameClock.FixedDt);
                stormRig.Tick(rigs);
                storm.Tick(camera.Position.Y);
                if (scheduled == null && storm.Due.Count > 0)
                    scheduled = storm.Due[0].At;
                if (scheduled != null && storm.Due.Count == 0)
                    played = stormRig.Lightning!.Time;
            }
            ctx.Check(first is { } f && scheduled is { } at && MathF.Abs(at - (f.Time + (f.Distance / 343f))) < 1e-4f
                && MathF.Abs(f.Time - 2.135f) < 0.01f,
                $"the first flash at {first?.Time:0.000} s, {first?.Distance:0} m off, schedules its clap at {scheduled:0.000} s");
            ctx.Check(played is { } p && scheduled is { } s && p >= s && p < s + (GameClock.FixedDt * 1.5f),
                $"the clap plays at {played:0.000} s on the lightning's clock");
        }
        finally
        {
            GameClock.Current = savedClock;
            RenderingServer.GlobalShaderParameterSet(WeatherRig.FlashParam, Vector4.Zero);
            FogViewTable.Clear();
            foreach (var node in owned)
                node.QueueFree();
        }
    }
}
