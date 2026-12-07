using System;
using System.Collections.Generic;
using System.Linq;

namespace CSVM.Mech3;

/// <summary>
/// Parser for the zrdr sounds.json reader file: the SETS block maps snd_* names to
/// WAV files with playback flags. Entry shape: [snd_name, wav, FLAG..., KEY, [vals], ...]
/// where LOOPED/3D/FREQUENCY/SFX/PURGEABLE/OPTIONAL are bare flags and RANGE/VOLUME/QUEUE
/// carry a value list.
/// </summary>
public static class SoundDefs
{
    /// <summary>The shipped enhanced_sound.json's bytes, handed down by <c>EnhancedSoundTuning.Reload</c>
    /// at launch. Null until then, so a unit test reads none.</summary>
    internal static byte[]? ShippedEnhanced { get; set; }

    /// <summary>Loads all SETS entries from sounds.json in a zrdr extraction (zip or dir).</summary>
    public static Dictionary<string, SoundDef> Load(ZrdrSet zrdr)
    {
        static float? Num(object? v) => v switch
        {
            float f => f,
            double d => (float)d,
            int i => i,
            _ => null,
        };

        var defs = new Dictionary<string, SoundDef>(StringComparer.OrdinalIgnoreCase);
        var root = zrdr.LoadFile("sounds.json")[0] as List<object?>
            ?? throw new InvalidOperationException("sounds.json: unexpected root shape");
        var sets = ZrdrDict.FromAlternating(root).List("SETS")
            ?? throw new InvalidOperationException("sounds.json: no SETS block");

        // SETS alternates: set-name, [entry, entry, ...]
        for (int i = 0; i + 1 < sets.Count; i += 2)
        {
            if (sets[i + 1] is not List<object?> entries)
                continue;
            foreach (var e in entries)
                if (e is List<object?> { Count: >= 2 } entry
                    && entry[0] is string name && entry[1] is string wav)
                {
                    var def = new SoundDef { Name = name, WavName = wav };
                    // The level callback tests VOICE before MUSIC before SFX and gives none the Voice level.
                    var flags = entry.Skip(2).OfType<string>().ToList();
                    def.Bus = flags.Contains("VOICE") ? CSVM.Utils.AudioBuses.Voice
                        : flags.Contains("MUSIC") ? CSVM.Utils.AudioBuses.Music
                        : flags.Contains("SFX") ? CSVM.Utils.AudioBuses.Effects
                        : CSVM.Utils.AudioBuses.Voice;
                    for (int j = 2; j < entry.Count; j++)
                    {
                        if (entry[j] is not string flag)
                            continue; // value list, consumed by the key before it
                        List<object?>? Val() => j + 1 < entry.Count ? entry[j + 1] as List<object?> : null;
                        switch (flag)
                        {
                            case "QUEUE" when Val() is { Count: >= 1 } q && Num(q[0]) is { } secs:
                                def.QueueSeconds = secs;
                                break;
                            case "LOOPED": def.Looped = true; break;
                            case "3D": def.Is3D = true; break;
                            case "FREQUENCY": def.Frequency = true; break;
                            case "RANGE" when Val() is { Count: >= 2 } r
                                && r[0] is float min && r[1] is float max:
                                def.RangeMin = min;
                                def.RangeMax = max;
                                def.Is3D = true; // the original's loader sets its positional bit on RANGE too
                                break;
                            case "VOLUME" when Val() is { Count: >= 1 } v && v[0] is float vol:
                                def.Volume = vol;
                                break;
                        }
                    }
                    defs[name] = def;
                }
        }

        // The enhanced_sound.json volume/range blocks (Enhanced Sound only), then config.json's sound
        // block, both multiplying. Every play site reads them here.
        if (CSVM.Utils.SoundModeSetting.EnhancedOn)
        {
            foreach (var ((block, name), value) in EnhancedBlocks().Scales)
            {
                Scale(defs, block, name, value, "enhanced_sound.json");
            }
        }
        foreach (string block in new[] { "volume", "range" })
        {
            foreach (var (name, value) in CSVM.Utils.Config.FloatsUnder($"sound.{block}."))
            {
                Scale(defs, block, name, value, "config.json sound");
            }
        }
        return defs;
    }

    /// <summary>
    /// Loads the <c>SOUND_GROUPS</c> block: the weighted random sound groups a one-shot SOUND event
    /// resolves through. See <c>docs/formats/sounds.md</c> for the entry shape. A dialogue-chain
    /// member is kept as <see cref="SoundGroup.Chains"/> rather than a weighted member. A group
    /// with neither members nor chains is not registered.
    /// </summary>
    public static Dictionary<string, SoundGroup> LoadGroups(ZrdrSet zrdr)
    {
        var groups = new Dictionary<string, SoundGroup>(StringComparer.OrdinalIgnoreCase);
        var root = zrdr.LoadFile("sounds.json")[0] as List<object?>
            ?? throw new InvalidOperationException("sounds.json: unexpected root shape");
        var list = ZrdrDict.FromAlternating(root).List("SOUND_GROUPS");
        if (list == null)
        {
            return groups;
        }

        static float? AsFloat(object? v) => v switch
        {
            float f => f,
            double d => (float)d,
            int i => i,
            _ => null,
        };

        foreach (var e in list)
        {
            if (e is not List<object?> { Count: >= 2 } entry || entry[0] is not string name)
            {
                continue;
            }
            var group = new SoundGroup { Name = name };
            for (int j = 1; j < entry.Count; j++)
            {
                if (entry[j] is string token)
                {
                    // "MUSIC" is a category marker (its members still follow); "DYNAMIC_WEIGHTS" is
                    // followed by the bare recency factor.
                    if (token == "DYNAMIC_WEIGHTS" && j + 1 < entry.Count && AsFloat(entry[j + 1]) is { } factor)
                    {
                        group.RecencyFactor = factor;
                        j++;
                    }
                    continue;
                }
                if (entry[j] is List<object?> { Count: >= 1 } member && member[0] is string memberName)
                {
                    if (member.Count == 1)
                    {
                        group.Members.Add((memberName, 1f));
                    }
                    else if (member.Count >= 3 && member[1] as string == "WEIGHT" && AsFloat(member[2]) is { } w)
                    {
                        group.Members.Add((memberName, w));
                    }
                    else if (member[1] is List<object?>)
                    {
                        // A dialogue chain: the first line bare, each further line in its own list.
                        var chain = new List<string> { memberName };
                        for (int k = 1; k < member.Count; k++)
                        {
                            if (member[k] is List<object?> { Count: >= 1 } line && line[0] is string lineName)
                            {
                                chain.Add(lineName);
                            }
                        }
                        group.Chains.Add(chain);
                    }
                }
            }
            if (group.Members.Count > 0 || group.Chains.Count > 0)
            {
                groups[name] = group;
            }
        }
        return groups;
    }

    /// <summary>The world-sound blocks of the shipped enhanced_sound.json with the sound pack's
    /// override over them. A pack entry replaces the shipped one of its key. A caller gates this on
    /// Enhanced Sound.</summary>
    internal static EnhancedSoundBlocks EnhancedBlocks()
    {
        var blocks = new EnhancedSoundBlocks();
        var problems = new List<string>();
        if (ShippedEnhanced is { } shipped)
        {
            ReadBlocks(shipped, blocks, problems);
        }
        var pack = Extraction.HdSounds.Current;
        if (pack.OverrideBytes() is { } bytes)
        {
            ReadBlocks(bytes, blocks, problems);
        }
        foreach (string problem in problems)
        {
            CSVM.Utils.Log.Warn("sound", $"enhanced_sound.json: {problem}");
        }
        return blocks;
    }

    /// <summary>Reads an enhanced_sound.json's "volume", "range" and "swap" blocks into
    /// <paramref name="into"/>, over what it holds (docs/formats/sounds.md). A malformed file or
    /// entry is named in <paramref name="problems"/> and skipped, never thrown.</summary>
    internal static void ReadBlocks(byte[] bytes, EnhancedSoundBlocks into, List<string> problems)
    {
        try
        {
            int bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
            using var doc = System.Text.Json.JsonDocument.Parse(bytes.AsMemory(bom), new System.Text.Json.JsonDocumentOptions
            {
                CommentHandling = System.Text.Json.JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            });
            if (doc.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object)
            {
                problems.Add("not a JSON object, ignored");
                return;
            }
            foreach (string block in new[] { "volume", "range" })
            {
                foreach (var entry in Entries(doc.RootElement, block, problems))
                {
                    if (entry.Value.ValueKind == System.Text.Json.JsonValueKind.Number && entry.Value.TryGetSingle(out float v))
                    {
                        // Lower-cased so a pack's entry replaces the shipped one whatever its case.
                        into.Scales[(block, entry.Name.ToLowerInvariant())] = v;
                    }
                    else
                    {
                        problems.Add($"{block}.{entry.Name} is not a number, ignored");
                    }
                }
            }
            foreach (var host in Entries(doc.RootElement, "swap", problems))
            {
                foreach (var entry in Entries(host.Value, null, problems, $"swap.{host.Name}"))
                {
                    if (entry.Value.ValueKind == System.Text.Json.JsonValueKind.String && entry.Value.GetString() is { Length: > 0 } to)
                    {
                        into.SwapsAt(host.Name)[entry.Name] = to;
                    }
                    else
                    {
                        problems.Add($"swap.{host.Name}.{entry.Name} is not a sound definition name, ignored");
                    }
                }
            }
        }
        catch (System.Text.Json.JsonException e)
        {
            problems.Add($"not valid JSON, ignored: {e.Message}");
        }
    }

    // "volume" multiplies VOLUME, "range" both RANGE radii. The name is a definition, or a WAV as a
    // pack file names it (HdSounds.KeyFor), which reaches every definition playing that WAV.
    private static void Scale(Dictionary<string, SoundDef> defs, string block, string name, float value, string origin)
    {
        var hits = defs.TryGetValue(name, out var named)
            ? new List<SoundDef> { named }
            : defs.Values.Where(d => Extraction.HdSounds.KeyFor(d.WavName) == Extraction.HdSounds.KeyFor(name)).ToList();
        if (hits.Count == 0)
        {
            CSVM.Utils.Log.Warn("sound", $"{origin} {block} names no sound definition or WAV: {name}");
        }
        foreach (var def in hits)
        {
            if (block == "volume")
            {
                def.Volume *= value;
                continue;
            }
            def.RangeMin *= value;
            def.RangeMax *= value;
        }
    }

    // The members of an object, the root's `key` member or `element` itself when key is null. A
    // member that is not an object is named and yields nothing.
    private static IEnumerable<System.Text.Json.JsonProperty> Entries(System.Text.Json.JsonElement element, string? key,
        List<string> problems, string? label = null)
    {
        if (key != null && !element.TryGetProperty(key, out element))
        {
            return Array.Empty<System.Text.Json.JsonProperty>();
        }
        if (element.ValueKind != System.Text.Json.JsonValueKind.Object)
        {
            problems.Add($"{label ?? key} is not an object, ignored");
            return Array.Empty<System.Text.Json.JsonProperty>();
        }
        return element.EnumerateObject().ToList();
    }
}

/// <summary>One sound definition from sounds.json (name → WAV + playback flags). The data sorts
/// every definition into one playback class and the flags are the sorter: <c>3D</c> (always with
/// <c>RANGE</c>) is the positional opt-in, <c>QUEUE</c> marks a queued radio line, <c>MUSIC</c>
/// the streaming channel, and a definition carrying none of them is cockpit or UI audio. See
/// docs/formats/sounds.md.</summary>
public sealed class SoundDef
{
    public string Name = "";
    public string WavName = "";
    public bool Looped;          // LOOPED flag: plays as a forward loop
    public bool Is3D;            // 3D flag or RANGE key: positional
    public bool Frequency;       // FREQUENCY flag: the engine pitch-shifts this sound
    public float RangeMin = 130f, RangeMax = 1020f; // RANGE [full-volume dist, audible dist], m
    public float Volume = 1f;    // VOLUME base gain

    /// <summary>The bus <see cref="WorldSounds"/> plays the definition on, from its <c>VOICE</c>,
    /// <c>MUSIC</c> or <c>SFX</c> flag; none takes Voice, as the original does. Other players keep a
    /// fixed bus (docs/formats/sounds.md).</summary>
    public string Bus = CSVM.Utils.AudioBuses.Voice;

    /// <summary>QUEUE's value: how long this line may wait in the mission radio queue before it is
    /// dropped as stale, in seconds. Null when the definition is not a queued line. No definition
    /// in the shipped data carries both this and <see cref="Is3D"/>.</summary>
    public float? QueueSeconds;

    /// <summary>Whether this definition is a radio line: it plays on the non-positional mission
    /// radio queue rather than from a point in the world.</summary>
    public bool Queued => QueueSeconds != null;
}

/// <summary>
/// One <c>SOUND_GROUPS</c> entry: a set of member sounds an event picks one of at random when it
/// names the group instead of a plain <c>snd_*</c> definition. The combat/destruction one-shots go
/// through these, <c>air_mixed_exp_sg</c>, <c>ground_mixed_exp_sg</c>, <c>plane_destroy_sg</c>,
/// <c>bullet_hit_sg</c>, <c>bullet_warning_sg</c>, <c>window_hit_sg</c>.
///
/// <para><c>DYNAMIC_WEIGHTS</c> groups carry a recency factor (0.5 everywhere it appears): the
/// member returned last has its weight scaled by it on the next pick, so the same clip is less
/// likely to repeat back-to-back, that is what the bare <c>0.5</c> after the token decodes to.
/// Explicit-<c>WEIGHT</c> groups (<c>snd_plane_die</c>/<c>snd_plane_dmg</c>, whose <c>snd_nothing</c>
/// carries 0.7, a 70% chance of silence) give each member its own weight and no recency decay.</para>
/// </summary>
public sealed class SoundGroup
{
    public readonly List<(string Name, float Weight)> Members = new();

    /// <summary>The group's dialogue chains: each an ordered list of snd names (the mission VO
    /// sequences; <c>snd_HI1Start</c> plays five lines in order). Not weighted members and never
    /// returned by <see cref="Pick"/>; kept so the comms/mission layer can consume them, and so
    /// <c>WorldSounds.Prewarm</c> can decode the lines. Playback wiring is that layer's, not
    /// this parser's.</summary>
    public readonly List<IReadOnlyList<string>> Chains = new();
    public string Name = "";
    public float RecencyFactor = 1f;   // DYNAMIC_WEIGHTS scalar on the last-picked member; 1 = none
    private int _last = -1;             // index Pick last returned (the recency memory)

    /// <summary>Picks a member by weight through the caller's RNG (the runtime's seedable
    /// <c>_rng</c>, so a lab replay is deterministic), scaling the last pick down by
    /// <see cref="RecencyFactor"/>. Null only when the group is empty.</summary>
    public string? Pick(Random rng)
    {
        if (Members.Count == 0)
        {
            return null;
        }
        if (Members.Count == 1)
        {
            return Members[0].Name;
        }
        float Weight(int i) => Members[i].Weight * (i == _last ? RecencyFactor : 1f);
        float total = 0f;
        for (int i = 0; i < Members.Count; i++)
        {
            total += Weight(i);
        }
        double roll = rng.NextDouble() * total;
        int chosen = Members.Count - 1;
        for (int i = 0; i < Members.Count; i++)
        {
            roll -= Weight(i);
            if (roll <= 0.0)
            {
                chosen = i;
                break;
            }
        }
        _last = chosen;
        return Members[chosen].Name;
    }

    /// <summary>Forgets which member was picked last. The recency memory lives outside the RNG, so
    /// re-seeding a runtime alone would not replay a pick sequence, whoever re-seeds calls this
    /// too (<see cref="AnimRuntime.Reseed"/> via <c>WorldSounds</c>).</summary>
    public void ResetRecency() => _last = -1;
}

/// <summary>The world-sound blocks of enhanced_sound.json (<see cref="SoundDefs.ReadBlocks"/>).</summary>
internal sealed class EnhancedSoundBlocks
{
    /// <summary>"volume" and "range": (block, definition or WAV name) to its factor.</summary>
    public Dictionary<(string Block, string Name), float> Scales { get; } = new();

    /// <summary>"swap": host gamez node to (definition the data names, definition played instead).</summary>
    public Dictionary<string, Dictionary<string, string>> Swaps { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The host's swap map, created empty when absent.</summary>
    public Dictionary<string, string> SwapsAt(string host)
    {
        if (!Swaps.TryGetValue(host, out var map))
        {
            Swaps[host] = map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
        return map;
    }
}
