using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using CSVM.Effects;
using CSVM.Mech3.Files;
using CSVM.Session.Career;
using CSVM.Session.World;

namespace CSVM.Testing;

/// <summary>Suites for the career's weather table, the data a contract rolls its weather from.</summary>
internal static class CareerWeatherSuites
{
    // Every world a port flies, in the install's order.
    private static readonly string[] Worlds = { "C1", "C1B", "C1C", "C2", "C2B", "C3", "C4", "C5" };

    [Suite("career-weather",
        "CSVM/data/career_weather.json lists exactly, per world, whether its Instant Action weather is a night zone by its fog "
        + "colour, and each campaign mission whose weather.json differs from IA1's and from every earlier one, in campaign order, "
        + "with its label derived from how it differs, and each variant's below-cloud zone keeps its world's day or night, so a "
        + "career sortie flying it claims no night the world lacks, and each world whose IA1 authors precipitation and each variant "
        + "authoring precipitation or a nearer fog is marked wet; the weather kinds' weights are carried from the committed file; on a mismatch the measured file is written to the scratch folder")]
    internal static void CareerWeatherTable(TestContext ctx)
    {
        var missions = CampaignSequence.Load(ctx.Zrdr);
        var measured = new Dictionary<string, (bool Night, bool Wet, IReadOnlyList<WeatherVariant> Variants)>();
        foreach (string chapter in Worlds)
        {
            var host = ctx.Data.LoadMissionZrdr(chapter, CareerDirector.HostMission);
            ctx.RequireZrdrEntry(host, "weather.json");
            var hostWeather = WeatherState.Load(host)!;
            var seen = new HashSet<string>(StringComparer.Ordinal) { Text(host) };
            bool night = NightOf(hostWeather);
            var variants = new List<WeatherVariant>();
            foreach (string mission in missions
                .Where(m => string.Equals(m.ChapterFolder, chapter, StringComparison.OrdinalIgnoreCase))
                .Select(m => m.MissionFolder.ToUpperInvariant()))
            {
                var zrdr = ctx.Data.LoadMissionZrdr(chapter, mission);
                if (zrdr.Exists && zrdr.HasFile("weather.json") && seen.Add(Text(zrdr)))
                {
                    var variant = WeatherState.Load(zrdr)!;
                    variants.Add(new WeatherVariant(mission, Label(hostWeather, variant, mission), Wet(hostWeather, variant)));
                    // A career sortie flies the variant under the world's day or night (full-board decision 11).
                    ctx.Check(NightOf(variant) == night, $"{chapter}/{mission}'s weather keeps the world's {(night ? "night" : "day")}");
                }
            }

            measured[chapter] = (night, hostWeather.Precip != null, variants);
            ctx.Note($"{chapter}: {(night ? "night" : "day")}, {variants.Count} weather variant(s): {string.Join("; ", variants.Select(v => v.Mission + " " + v.Label))}");
        }

        // The weather kinds' weights are no measurement, so the committed file's are kept.
        string fresh = CareerWeather.Write(measured, CareerWeather.Load());
        // Through res://, since an exported build has no checkout to read. A missing file reads as empty, which differs too.
        if (Godot.FileAccess.GetFileAsString(CareerWeather.DefaultPath).Replace("\r\n", "\n", StringComparison.Ordinal) != fresh)
        {
            ctx.WriteArtifact("career_weather.json", fresh);
            ctx.Check(false, $"the committed weather table differs from the install; the measured file is in {ctx.ScratchDir}");
        }
    }

    // Night as the table has it: the below-cloud zone's fog colour.
    private static bool NightOf(WeatherState weather) => WeatherRig.IsNightZone(weather.Zone(weather.ZoneForState(1)));

    // The reader's whole weather.json as text, so two missions compare as the files they ship.
    private static string Text(ZrdrSet zrdr) => JsonSerializer.Serialize(zrdr.LoadFile("weather.json"));

    // Whether a variant authors its own wet weather: precipitation, or a nearer fog than IA1's in any zone.
    private static bool Wet(WeatherState host, WeatherState variant) =>
        variant.Precip != null || variant.ZoneNames.Intersect(host.ZoneNames).Any(z => variant.Zone(z).FogFar < host.Zone(z).FogFar);

    // A coarse label against IA1, zone by zone, never a claim about the look. It names a changed
    // precipitation, a nearer ("fog") or farther ("clear") fog limit, a stronger ("bright") or
    // weaker ("dim") sun. A variant none of these catch is labelled by its folder.
    private static string Label(WeatherState host, WeatherState variant, string mission)
    {
        var parts = new List<string>();
        if (variant.Precip?.Kind != host.Precip?.Kind)
        {
            parts.Add(variant.Precip?.Kind.ToString().ToLowerInvariant() ?? "dry");
        }

        var zones = variant.ZoneNames.Intersect(host.ZoneNames).Select(z => (Host: host.Zone(z), Variant: variant.Zone(z))).ToList();
        if (zones.Any(z => z.Variant.FogFar < z.Host.FogFar))
        {
            parts.Add("fog");
        }
        else if (zones.Any(z => z.Variant.FogFar > z.Host.FogFar))
        {
            parts.Add("clear");
        }

        if (zones.Any(z => z.Variant.SunDiffuse > z.Host.SunDiffuse))
        {
            parts.Add("bright");
        }
        else if (zones.Any(z => z.Variant.SunDiffuse < z.Host.SunDiffuse))
        {
            parts.Add("dim");
        }

        return parts.Count > 0 ? string.Join(", ", parts) : mission;
    }
}
