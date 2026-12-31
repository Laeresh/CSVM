using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CSVM.Mech3.Generated;
using CSVM.Mech3.Scene;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3.Files;

/// <summary>The texture drop-in instruments (<c>--tex-override</c>/<c>--tex-census</c>,
/// docs/cli.md), hooked into <see cref="TextureArchive.Find"/> because that is the one place
/// every consumer resolves a name. ⚠ Only RGB bytes change, size, pixel format, alpha channel
/// and mip chain stay the original's, so a diagnostic never alters what it measures. Census
/// colours are a pure hash of the name, read back by chromaticity (docs/cli.md).</summary>
public static class TextureDropIn
{
    /// <summary>How far a pixel's chromaticity may sit from a census colour's and still be counted
    /// as it. Measured, not guessed: see docs/cli.md for the sweep this and
    /// <see cref="Separation"/> come from.</summary>
    public const float Tolerance = 0.045f;

    /// <summary>The runner-up must be at least this much further away than the winner, or the pixel
    /// is reported contested rather than credited to a texture it may not belong to. An absolute
    /// gap, not a ratio: a pixel sitting exactly on a flat has a winning distance of ~0, and any
    /// ratio test passes trivially there however close the rival sits.</summary>
    public const float Separation = 0.03f;

    /// <summary>Pixels whose brightest linear channel is below this carry too little signal for a
    /// ratio to survive 8-bit quantisation; they are counted as dark, never classified.</summary>
    public const float DarkFloor = 0.02f;

    /// <summary>The colour an override with no explicit one gets. Deliberately the same magenta
    /// <c>SceneBuilder</c> paints an unresolvable texture, loud, and never a real texture, so a
    /// pose that may contain a genuine lookup failure wants an explicit colour instead.</summary>
    public static readonly Color DefaultOverride = new(1f, 0f, 1f);

    private static readonly Dictionary<string, Color> Overrides = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> OverridesSeen = new(StringComparer.OrdinalIgnoreCase);
    // Archive base name -> census colour, for every texture this session actually resolved. The
    // colour is a pure function of the name, so this is a record of what was loaded, not a source
    // of truth that has to exist before a lookup can be answered.
    private static readonly Dictionary<string, Color> Registered = new(StringComparer.OrdinalIgnoreCase);
    // Colour hex -> the first texture that claimed it, so a second claimant is reported, not lost.
    private static readonly Dictionary<string, string> ByColor = new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<string> Extra = new();

    private static bool _census;
    private static bool _flushQueued;
    private static bool _unusedQueued;
    private static string _scratchDir = "";

    /// <summary>True when either instrument is on, the flag <see cref="TextureCycler"/> reads to
    /// hold its flipbooks still, and the aircraft paint substitution reads to step aside.</summary>
    public static bool Active => _census || Overrides.Count > 0;

    /// <summary>Where <c>tex_census*.json</c> lands. Set once from the repo root.</summary>
    public static void SetScratchDir(string repoRoot) => _scratchDir = Path.Combine(repoRoot, ".scratch");

    /// <summary>Parses one <c>--tex-override=</c> value: <c>name</c>, or <c>name=color</c> where
    /// the colour is anything Godot's own parser takes (<c>ff0000</c>, <c>#ff0000</c>,
    /// <c>lime</c>). Several may be given by repeating the flag.</summary>
    public static void AddOverride(string spec)
    {
        int eq = spec.LastIndexOf('=');
        string name = eq < 0 ? spec : spec[..eq];
        string colorText = eq < 0 ? "" : spec[(eq + 1)..];
        name = Path.GetFileNameWithoutExtension(name.Trim());
        if (name.Length == 0)
        {
            Log.Warn("world", $"tex override has no texture name spec={spec}");
            return;
        }
        Color color = DefaultOverride;
        if (colorText.Length > 0)
        {
            // A sentinel no colour string can produce, so an unreadable value is told apart from
            // one that happens to equal the default.
            var sentinel = new Color(-1f, -1f, -1f);
            if (Color.HtmlIsValid(colorText))
            {
                color = Color.FromHtml(colorText);
            }
            else if (Color.FromString(colorText, sentinel) is var named && named != sentinel)
            {
                color = named;
            }
            else
            {
                Log.Warn("world", $"tex override colour unreadable texture={name} color={colorText}, using magenta");
            }
        }
        Overrides[name] = color;
        Log.Info("world", $"tex override texture={name} color={Hex(color)}");
    }

    /// <summary>Turns the census on. <paramref name="extraNames"/> are textures to include in a
    /// count report even when this chapter's archive has none of them, the able-to-fail control
    /// for "texture X is visible here".</summary>
    public static void EnableCensus(string extraNames)
    {
        _census = true;
        foreach (string n in extraNames.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            string name = Path.GetFileNameWithoutExtension(n.Trim());
            if (name.Length > 0 && !Extra.Contains(name))
            {
                Extra.Add(name);
            }
        }
        Log.Info("world", $"tex census on tolerance={Tolerance:0.###} separation={Separation:0.###} extra={(Extra.Count == 0 ? "-" : string.Join(",", Extra))}");
    }

    /// <summary>The flat colour a texture must resolve to, or null when neither instrument covers
    /// it. <paramref name="archiveName"/> is the PNG's own base name and owns the identity;
    /// <paramref name="requestedName"/> is the (possibly truncated) name the material asked for,
    /// matched too so either spelling works on the command line.</summary>
    public static Color? ColorFor(string archiveName, string requestedName)
    {
        if (Overrides.Count > 0)
        {
            string? key = Overrides.ContainsKey(archiveName) ? archiveName
                : Overrides.ContainsKey(requestedName) ? requestedName
                : null;
            if (key != null)
            {
                if (OverridesSeen.Add(key))
                {
                    Log.Info("world", $"tex override applied texture={archiveName} requested={requestedName} color={Hex(Overrides[key])}");
                }
                return Overrides[key];
            }
        }
        if (!_census)
        {
            return null;
        }
        var census = ColorForName(archiveName);
        if (!Registered.ContainsKey(archiveName))
        {
            Registered[archiveName] = census;
            string hex = Hex(census);
            // Eight bits per channel cap the palette at ~200k colours, so a few hundred textures
            // do occasionally land on the same one. Said out loud rather than left to be inferred
            // from a count that quietly covers two surfaces.
            if (ByColor.TryGetValue(hex, out var twin))
            {
                Log.Warn("world", $"tex census colour collision texture={archiveName} shares={twin} color={hex}, counts for both are one number");
            }
            else
            {
                ByColor[hex] = archiveName;
            }
            Log.Debug("world", $"tex census texture={archiveName} color={hex}");
            QueueFlush();
        }
        return census;
    }

    /// <summary>True when the aircraft paint substitution must stand aside: a hand-composited skin
    /// would paint over the very colour the instrument put there.</summary>
    public static bool Covers(string requestedName) =>
        Active && (_census || Overrides.ContainsKey(Path.GetFileNameWithoutExtension(requestedName)));

    /// <summary>Warns about an override naming a texture the archive does not hold. Checked per
    /// archive rather than once, because "not in this chapter" is itself the answer sometimes.</summary>
    public static void CheckNames(string archive, IEnumerable<string> names)
    {
        if (Overrides.Count == 0)
        {
            return;
        }
        var have = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
        foreach (var name in Overrides.Keys)
        {
            if (!have.Contains(name))
            {
                Log.Warn("world", $"tex override names a texture this archive lacks texture={name} archive={archive}");
            }
        }
        // Present in the archive but used by no material is the other half of the same lie, and it
        // is only knowable after the build, end of frame, once every material has resolved.
        if (!_unusedQueued)
        {
            _unusedQueued = true;
            Callable.From(ReportUnusedOverrides).CallDeferred();
        }
    }

    /// <summary>The census colour of any name, a pure hash, one texture wears one colour in every
    /// chapter and run. Full brightness, never grey: the readback classifies by channel ratios.
    /// ⚠ Draw the two free channels in LINEAR ratio, not sRGB bytes: sRGB draws bunch into the
    /// corners once gamma is undone.</summary>
    public static Color ColorForName(string name)
    {
        ulong h = Mix(Fnv1a(name.ToLowerInvariant()));
        // Continuous space of billions: an outright collision is vanishing. Crowding is the real
        // hazard, reported via the map's nearest-neighbour column and a shot's contested counts.
        float a = ((h >> 8) & 0xFFFF) / 65535f * 0.9f;
        float b = ((h >> 32) & 0xFFFF) / 65535f * 0.9f;
        var linear = (int)(h % 3) switch
        {
            0 => new Color(1f, a, b),
            1 => new Color(b, 1f, a),
            _ => new Color(a, b, 1f),
        };
        return linear.LinearToSrgb();
    }

    /// <summary>Repaints every texel's RGB, leaving size, format, alpha and (absent) mipmaps
    /// alone. Works on the raw buffer: a per-pixel setter would marshal tens of millions of calls
    /// across a chapter's textures.</summary>
    public static void Flatten(Image img, Color color)
    {
        var fmt = img.GetFormat();
        if (fmt is not (Image.Format.Rgb8 or Image.Format.Rgba8))
        {
            // Grayscale and packed formats have nowhere to put three channels. Converting is safe
            // here and only here: the alpha class was already read off the original pixels, and
            // the sampler sees the same values either way.
            img.Convert(fmt is Image.Format.La8 or Image.Format.Rgba4444 ? Image.Format.Rgba8 : Image.Format.Rgb8);
            fmt = img.GetFormat();
        }
        int stride = fmt == Image.Format.Rgba8 ? 4 : 3;
        var data = img.GetData();
        byte r = (byte)color.R8, g = (byte)color.G8, b = (byte)color.B8;
        for (int i = 0; i + stride <= data.Length; i += stride)
        {
            data[i] = r;
            data[i + 1] = g;
            data[i + 2] = b;
        }
        img.SetData(img.GetWidth(), img.GetHeight(), false, fmt, data);
    }

    /// <summary>Counts, per texture, how many of a rendered frame's pixels that texture painted.
    /// Candidates are every texture the session resolved plus any <c>--tex-census=</c> extras, so a
    /// name that cannot be on screen is measured alongside the ones that can.</summary>
    public static ShotCensus Count(Image image)
    {
        var names = new List<string>(Registered.Count + Extra.Count);
        var chroma = new List<Vector3>(Registered.Count + Extra.Count);
        var exact = new Dictionary<uint, string>();
        foreach (var (name, color) in Registered)
        {
            Add(name, color);
        }
        foreach (var name in Extra)
        {
            if (!Registered.ContainsKey(name))
            {
                Add(name, ColorForName(name));
            }
        }

        void Add(string name, Color color)
        {
            names.Add(name);
            chroma.Add(ChromaSrgb(color));
            exact[Key((byte)color.R8, (byte)color.G8, (byte)color.B8)] = name;
        }

        var img = image;
        if (img.GetFormat() is not (Image.Format.Rgb8 or Image.Format.Rgba8))
        {
            img = (Image)image.Duplicate();
            img.Convert(Image.Format.Rgba8);
        }
        int stride = img.GetFormat() == Image.Format.Rgba8 ? 4 : 3;
        var data = img.GetData();

        // Distinct colours first: a frame holds far fewer of them than pixels, and each one only
        // has to be classified against the candidate set once.
        var histogram = new Dictionary<uint, int>();
        int total = 0;
        for (int i = 0; i + stride <= data.Length; i += stride)
        {
            uint key = Key(data[i], data[i + 1], data[i + 2]);
            histogram.TryGetValue(key, out int n);
            histogram[key] = n + 1;
            total++;
        }

        var byName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var contestedByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var rivalPx = new Dictionary<string, Dictionary<string, int>>(StringComparer.OrdinalIgnoreCase);
        var exactByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        int classified = 0, exactPx = 0, contested = 0, dark = 0, unmatched = 0;
        foreach (var (key, count) in histogram)
        {
            if (exact.TryGetValue(key, out var hit))
            {
                exactByName.TryGetValue(hit, out int e);
                exactByName[hit] = e + count;
                exactPx += count;
            }
            var c = new Color(((key >> 16) & 0xFF) / 255f, ((key >> 8) & 0xFF) / 255f, (key & 0xFF) / 255f).SrgbToLinear();
            if (Mathf.Max(c.R, Mathf.Max(c.G, c.B)) < DarkFloor)
            {
                dark += count;
                continue;
            }
            var q = ChromaLinear(c);
            int best = -1, runnerUp = -1;
            float bestD = float.MaxValue, nextD = float.MaxValue;
            for (int i = 0; i < chroma.Count; i++)
            {
                float d = (chroma[i] - q).Length();
                if (d < bestD)
                {
                    nextD = bestD;
                    runnerUp = best;
                    bestD = d;
                    best = i;
                }
                else if (d < nextD)
                {
                    nextD = d;
                    runnerUp = i;
                }
            }
            if (best < 0 || bestD > Tolerance)
            {
                unmatched += count;
                continue;
            }
            if (nextD - bestD < Separation)
            {
                contestedByName.TryGetValue(names[best], out int a);
                contestedByName[names[best]] = a + count;
                if (runnerUp >= 0)
                {
                    if (!rivalPx.TryGetValue(names[best], out var rivals))
                    {
                        rivals = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                        rivalPx[names[best]] = rivals;
                    }
                    rivals.TryGetValue(names[runnerUp], out int rp);
                    rivals[names[runnerUp]] = rp + count;
                }
                contested += count;
                continue;
            }
            byName.TryGetValue(names[best], out int m);
            byName[names[best]] = m + count;
            classified += count;
        }
        var rivalByName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, rivals) in rivalPx)
        {
            string top = "";
            int topPx = -1;
            foreach (var (rival, px) in rivals)
            {
                if (px > topPx)
                {
                    topPx = px;
                    top = rival;
                }
            }
            rivalByName[name] = top;
        }
        return new ShotCensus
        {
            Total = total,
            Classified = classified,
            Exact = exactPx,
            Contested = contested,
            Dark = dark,
            Unmatched = unmatched,
            ByName = byName,
            ContestedByName = contestedByName,
            RivalByName = rivalByName,
            ExactByName = exactByName,
        };
    }

    /// <summary>Counts a saved frame and writes the report beside the census map. Called from the
    /// screenshot site, so one <c>--det --tex-census --screenshot</c> run answers "≥N px of texture
    /// X from pose Y" without a second tool.</summary>
    public static void CountShot(Image image, string shotPath)
    {
        if (!_census)
        {
            return;
        }
        Flush();
        var r = Count(image);
        // Ranked by the upper bound, so a texture whose coverage is mostly contested still shows up
        // near the top instead of hiding behind a confident but smaller neighbour.
        var seen = new List<string>();
        foreach (var name in r.ByName.Keys)
        {
            seen.Add(name);
        }
        foreach (var name in r.ContestedByName.Keys)
        {
            if (!r.ByName.ContainsKey(name))
            {
                seen.Add(name);
            }
        }
        int Upper(string n)
        {
            r.ByName.TryGetValue(n, out int p);
            r.ContestedByName.TryGetValue(n, out int a);
            return p + a;
        }
        seen.Sort((x, y) => Upper(y).CompareTo(Upper(x)));
        var json = new StringBuilder();
        json.AppendLine("{");
        json.AppendLine($"  \"shot\": {Quote(shotPath)},");
        json.AppendLine($"  \"tolerance\": {Tolerance.ToString("0.####", CultureInfo.InvariantCulture)},");
        json.AppendLine($"  \"separation\": {Separation.ToString("0.####", CultureInfo.InvariantCulture)},");
        json.AppendLine($"  \"pixels\": {r.Total},");
        json.AppendLine($"  \"classified\": {r.Classified},");
        json.AppendLine($"  \"exact\": {r.Exact},");
        json.AppendLine($"  \"contested\": {r.Contested},");
        json.AppendLine($"  \"dark\": {r.Dark},");
        json.AppendLine($"  \"unmatched\": {r.Unmatched},");
        json.AppendLine("  \"textures\": [");
        for (int i = 0; i < seen.Count; i++)
        {
            r.ByName.TryGetValue(seen[i], out int px);
            r.ContestedByName.TryGetValue(seen[i], out int cont);
            r.ExactByName.TryGetValue(seen[i], out int e);
            r.RivalByName.TryGetValue(seen[i], out var rival);
            json.AppendLine($"    {{\"name\": {Quote(seen[i])}, \"px\": {px}, \"contested\": {cont}, "
                + $"\"exact\": {e}, \"rival\": {Quote(rival ?? "")}}}"
                + (i == seen.Count - 1 ? "" : ","));
        }
        json.AppendLine("  ],");
        // Every candidate that painted nothing, named rather than merely absent: "0 px" is the
        // answer this instrument is asked for as often as a positive count.
        var zero = new List<string>();
        foreach (var name in Registered.Keys)
        {
            if (Upper(name) == 0)
            {
                zero.Add(name);
            }
        }
        foreach (var name in Extra)
        {
            if (Upper(name) == 0 && !Registered.ContainsKey(name))
            {
                zero.Add(name);
            }
        }
        zero.Sort(StringComparer.OrdinalIgnoreCase);
        json.AppendLine($"  \"absent\": [{string.Join(", ", zero.ConvertAll(Quote))}]");
        json.AppendLine("}");
        string path = Path.Combine(ScratchDir(), $"tex_census_{Path.GetFileNameWithoutExtension(shotPath)}.json");
        Directory.CreateDirectory(ScratchDir());
        File.WriteAllText(path, json.ToString());
        Log.Info("world", $"tex census shot={Path.GetFileName(shotPath)} px={r.Total} confident={r.Classified} contested={r.Contested} exact={r.Exact} dark={r.Dark} unmatched={r.Unmatched} textures={seen.Count} report={path}");
        for (int i = 0; i < seen.Count && i < 12; i++)
        {
            r.ByName.TryGetValue(seen[i], out int px);
            r.ContestedByName.TryGetValue(seen[i], out int cont);
            r.RivalByName.TryGetValue(seen[i], out var rival);
            Log.Info("world", $"tex census top texture={seen[i]} px={px} contested={cont} rival={(cont > 0 ? rival ?? "-" : "-")}");
        }
    }

    /// <summary>Writes the name→colour map. Deferred and coalesced: textures resolve in bursts
    /// during a world build, and the map carries a nearest-neighbour column that is quadratic in
    /// the entry count.</summary>
    public static void Flush()
    {
        _flushQueued = false;
        if (!_census || Registered.Count == 0)
        {
            return;
        }
        var names = new List<string>(Registered.Keys);
        names.Sort(StringComparer.OrdinalIgnoreCase);
        var chroma = new List<Vector3>(names.Count);
        foreach (var n in names)
        {
            chroma.Add(ChromaSrgb(Registered[n]));
        }
        var json = new StringBuilder();
        json.AppendLine("{");
        json.AppendLine($"  \"tolerance\": {Tolerance.ToString("0.####", CultureInfo.InvariantCulture)},");
        json.AppendLine($"  \"separation\": {Separation.ToString("0.####", CultureInfo.InvariantCulture)},");
        json.AppendLine($"  \"count\": {names.Count},");
        json.AppendLine($"  \"collisions\": {names.Count - ByColor.Count},");
        json.AppendLine("  \"textures\": [");
        for (int i = 0; i < names.Count; i++)
        {
            float nearest = float.MaxValue;
            string nearestName = "";
            for (int j = 0; j < names.Count; j++)
            {
                if (j == i)
                {
                    continue;
                }
                float d = (chroma[i] - chroma[j]).Length();
                if (d < nearest)
                {
                    nearest = d;
                    nearestName = names[j];
                }
            }
            var c = Registered[names[i]];
            json.AppendLine($"    {{\"name\": {Quote(names[i])}, \"color\": {Quote(Hex(c))}, "
                + $"\"rgb\": [{c.R8}, {c.G8}, {c.B8}], \"nearest\": {Quote(nearestName)}, "
                + $"\"nearest_dist\": {(names.Count > 1 ? nearest : 0f).ToString("0.####", CultureInfo.InvariantCulture)}}}"
                + (i == names.Count - 1 ? "" : ","));
        }
        json.AppendLine("  ]");
        json.AppendLine("}");
        string path = Path.Combine(ScratchDir(), "tex_census.json");
        Directory.CreateDirectory(ScratchDir());
        File.WriteAllText(path, json.ToString());
        Log.Info("world", $"tex census map textures={names.Count} collisions={names.Count - ByColor.Count} file={path}");
    }

    /// <summary>Override names that never matched a resolved texture, the loud half of the
    /// answer, since an override that coloured nothing looks exactly like an object that never
    /// drew.</summary>
    public static IReadOnlyList<string> UnusedOverrides()
    {
        var unused = new List<string>();
        foreach (var name in Overrides.Keys)
        {
            if (!OverridesSeen.Contains(name))
            {
                unused.Add(name);
            }
        }
        return unused;
    }

    private static void ReportUnusedOverrides()
    {
        _unusedQueued = false;
        foreach (var name in UnusedOverrides())
        {
            Log.Warn("world", $"tex override coloured nothing texture={name}, no material resolved it this session");
        }
    }

    private static void QueueFlush()
    {
        if (_flushQueued)
        {
            return;
        }
        _flushQueued = true;
        // End of this frame, once the build burst has stopped adding names.
        Callable.From(Flush).CallDeferred();
    }

    private static string ScratchDir() =>
        _scratchDir.Length > 0 ? _scratchDir : Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", ".scratch"));

    // The identity a shaded pixel keeps: the linear colour divided by its brightest channel, which
    // any scalar dimming leaves exactly where it was.
    private static Vector3 ChromaSrgb(Color srgb) => ChromaLinear(srgb.SrgbToLinear());

    private static Vector3 ChromaLinear(Color linear)
    {
        float max = Mathf.Max(linear.R, Mathf.Max(linear.G, linear.B));
        return max <= 0f ? Vector3.Zero : new Vector3(linear.R / max, linear.G / max, linear.B / max);
    }

    private static uint Key(byte r, byte g, byte b) => ((uint)r << 16) | ((uint)g << 8) | b;

    private static string Hex(Color c) => $"{c.R8:x2}{c.G8:x2}{c.B8:x2}";

    private static string Quote(string s) =>
        "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    private static ulong Fnv1a(string s)
    {
        ulong h = 14695981039346656037UL;
        foreach (char c in s)
        {
            h = (h ^ (byte)c) * 1099511628211UL;
            h = (h ^ (byte)(c >> 8)) * 1099511628211UL;
        }
        return h;
    }

    private static ulong Mix(ulong z)
    {
        z += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>One frame read back as texture coverage. <see cref="ByName"/> is a <b>lower
    /// bound</b> per texture and <see cref="ByName"/> + <see cref="ContestedByName"/> an upper one:
    /// a pixel whose runner-up census colour is nearly as close is never credited outright, because
    /// the renderer's per-vertex tinting moves a flat far enough to swap two crowded neighbours.</summary>
    public sealed class ShotCensus
    {
        public required int Total { get; init; }
        public required int Classified { get; init; }
        public required int Exact { get; init; }
        public required int Contested { get; init; }
        public required int Dark { get; init; }
        public required int Unmatched { get; init; }
        /// <summary>Texture name → pixels credited to it outright.</summary>
        public required Dictionary<string, int> ByName { get; init; }
        /// <summary>Texture name → pixels it won, but not by the required margin.</summary>
        public required Dictionary<string, int> ContestedByName { get; init; }
        /// <summary>Texture name → the runner-up that contested it most.</summary>
        public required Dictionary<string, string> RivalByName { get; init; }
        public required Dictionary<string, int> ExactByName { get; init; }
    }
}

/// <summary>Texture lookup over one decoded texture archive (<see cref="TextureSet"/>), building
/// each image the first time a material asks. Absorbs the stored-name quirks (20-char truncation,
/// doubled periods, docs/formats/gamez.md) so a truncated material name still resolves.
/// Mip levels: <see cref="Mips"/>, docs/formats/gamez.md. Plumbing: this module's entry in
/// docs/architecture.md.</summary>
public sealed class TextureArchive : IDisposable
{
    /// <summary>The clamp the original's <c>MipBias</c> command applies before the bias reaches the
    /// device, and the bound <see cref="MipBias"/> keeps (docs/org/textures.md).</summary>
    public const float MipBiasLimit = 1.0f;

    // Bit 2 of the render-flags word at offset 0x0E of the 16-byte texture header: the original
    // draws a sprite from a texture carrying it with DESTBLEND ONE and alpha-mixes every other.
    // The decode, the other bits and the install-wide census are in docs/org/textures.md.
    private const int AdditiveTransparentBit = 0x04;

    // Bit 3 of the same word: an alpha-plane texture carrying it uploads as ARGB8888.
    // Every other one uploads as ARGB4444, keeping four bits of alpha (docs/org/textures.md).
    private const int FullAlphaUploadBit = 0x08;

    // Bumped when Build's HD path changes the picture it makes, so no index entry outlives it.
    private const int HdBuildVersion = 1;

    // Texture names referenced by gamez meshes that ship in NO archive of a retail
    // install, verified absent across all extracted chapters. The
    // original engine tolerates them (renders neutral), so we do too: a quiet gray
    // fallback instead of the debug magenta, and a one-line data-gap note instead of
    // a lookup-failure warning. Anything NOT on this list that goes missing is likely
    // our own name-resolution failing and stays loud (magenta + the "not found" line).
    private static readonly HashSet<string> KnownAbsentFromGameData = new(StringComparer.OrdinalIgnoreCase)
    {
        "pir_spinner", // referenced by every chapter's gamez (a pirate-zeppelin spinner disc)
        "barngrill",   // C5 only
    };

    // Absent from the retail data like the set above, but drawn as NOTHING rather than as a
    // neutral card: the original shows empty sky where these are referenced. Kept a separate set
    // because the two answers differ where it matters, a gray card is right where the original
    // drew something blank, and wrong where it drew nothing at all. See docs/org/textures.md.
    private static readonly HashSet<string> AbsentAndUndrawn = new(StringComparer.OrdinalIgnoreCase)
    {
        "cloud1", // C3's skydome names both, and C3 alone of the eight chapters ships neither
        "cloud2",
    };

    // The coastline sheets: the waterline where a land tile meets water, authored as a wide
    // feathered alpha ramp. Their dry-land half is solid, which carries the whole-sheet
    // opaque/ink ratio above the cutout threshold even though the waterline itself is
    // translucent, so the pixel rule alone scissors that ramp to a 1-bit sawtooth. The inland
    // transition sheets (`cliff*_trans*`, `terpat*_trans*`) measure 0.81-0.93 binary and are
    // genuine cutouts.
    private static readonly string[] SoftAlphaCoastline =
    {
        "beach1",      // C2
        "shore1",      // C3, C4
        "shore1_end",  // C4
        "shore2",      // C3
        "shore_trans", // C3
    };

    // The textures whose waterline is painted into their pixels on flat polygons at sea level, each
    // read for its crossing (CoastProfileOf). Not listed: cliff1_watertrans3, whose water is a wedge
    // no one-axis crossing places, and shore1_end, which lies only on C4's raised lake.
    private static readonly string[] PaintedCoastline =
    {
        "beach1", "cliff01_trans2", "cliff1_watertrans", "cliff1_watertrans2", "shore1", "shore_trans",
    };

    // C1's coast tiles. Their colour fades with no step, so they are sea up to the rock overlay over
    // their landward strip, with no crossing of their own.
    private static readonly HashSet<string> PaintedSeaTiles = new(StringComparer.OrdinalIgnoreCase)
    {
        "water1_trans1", "water1_trans2",
    };

    // Tree, bush and brush cards. Blended rather than cut because the original alpha-tests nothing,
    // so a 1-bit edge here is ours and not a reproduction (docs/org/textures.md). Every name is a
    // currently-scissored member of the family from the install-wide census in
    // analysis/alpha-classification/; a card the census already calls soft is absent, since naming
    // it would change nothing.
    private static readonly string[] SoftAlphaTrees =
    {
        "brush1", "brush2", "brush3", "brush4", "bush1", "bush2", "dougfirtree1",
        "firtree1", "firtree2", "palm1", "palm2", "palm3", "spruce",
    };

    // Fence, railing, ladder, stair and grate cards, the same decision as the tree family. Densest
    // over C4's Jimmy's camp, which is where the choice was judged.
    private static readonly string[] SoftAlphaRails =
    {
        "dockrails1", "gantry_tracks2", "gantry_tracks3", "grate01", "irongate", "jim_rail1",
        "ladder1", "ladder_01", "rail01", "rail02", "rail03", "rail1", "rail2", "scaffold1",
        "scaffold2", "scafolding1", "scafolding2", "shouse_rail01", "stair01", "steps",
    };

    // Tower lattice, girder, support and cable cards, the same decision again. Judged over C2's
    // Eiffel replica, with the radio mast and the suspension bridge's cables in frame.
    private static readonly string[] SoftAlphaLattice =
    {
        "bhf_ibeam", "brace01", "bridge_cables", "bridgesupport", "bsupport64", "cable_insulator",
        "cgcable1", "cgcable12", "cnine_wire1", "cranechain1", "eiffel1", "inthangbeam", "jim_sup1",
        "jim_sup2", "jim_sup3", "roofjoists01", "spar", "support1", "woodlegs01", "woodsupport2",
        "z_support01", "zepsupport01", "zepsupport03",
    };

    // The four families above as one lookup. Kept as separate lists so a family can be flipped back
    // to the pixel rule on its own; a name outside every list keeps that rule.
    private static readonly HashSet<string> SoftAlphaNamed = NamedSoftAlphaSet();

    // Lookup name (the record's Key, today's PNG base name) -> the record.
    private readonly Dictionary<string, TextureImage> _byBaseName = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ImageTexture?> _cache = new(StringComparer.OrdinalIgnoreCase);
    // The grounds a release ships block-compressed with their mips (AddPacked), by record key.
    private readonly Dictionary<string, Image> _packed = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ImageTexture> _normals = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, float> _details = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (bool HasAlpha, bool Soft, AlphaClass Class)> _alphaInfo = new(StringComparer.OrdinalIgnoreCase);
    // "texture|base sheet" -> its coast profile, null where the pixels give no crossing.
    private readonly Dictionary<string, CoastProfile?> _coastProfiles = new(StringComparer.OrdinalIgnoreCase);

    // Every cached texture whose alpha depth depends on the graphics mode, by base name. A live
    // switch uploads each one again at the other depth (FollowAlphaDepth).
    private readonly Dictionary<string, ImageTexture> _depthFollowers = new(StringComparer.OrdinalIgnoreCase);
    // Stored name -> the header's alpha class. Looked up by the resolved Key, so a renamed texture
    // falls back to the pixel test (no shipped archive renames one).
    private readonly Dictionary<string, AlphaClass> _alphaClasses = new(StringComparer.OrdinalIgnoreCase);
    // Stored name -> the header's render-flags word, raw. An unknown name reads 0 and alpha-mixes.
    private readonly Dictionary<string, int> _renderFlags = new(StringComparer.OrdinalIgnoreCase);
    // Distinct texture names this archive failed to resolve, each already logged once.
    private readonly HashSet<string> _reportedMissing = new(StringComparer.OrdinalIgnoreCase);
    // Authored _N siblings whose dimensions disagreed with the level they claim, logged once each.
    private readonly HashSet<string> _reportedOddMips = new(StringComparer.OrdinalIgnoreCase);
    // The archive's HD pack name (TextureSet.Archive), which names its replacements' chapter entries.
    private readonly string _archive;
    // Base name -> the archive a borrowed record came from (AddBorrowed), whose HD entry names it.
    private readonly Dictionary<string, string> _borrowedFrom = new(StringComparer.OrdinalIgnoreCase);
    // Base name -> the original's size, for every texture an HD replacement took over. Its texture
    // reports that size, as HdArt's 2D art does: the compass tape draws archive art by pixel rects.
    private readonly Dictionary<string, Vector2I> _hdSizes = new(StringComparer.OrdinalIgnoreCase);

    // Archive name -> its HD replacement decoding on the thread pool, taken once by Build.
    private readonly Dictionary<string, (HdPrep Prep, Task<Image?> Image)> _hdAhead = new(StringComparer.OrdinalIgnoreCase);
    private bool _disposed;

    public TextureArchive(TextureSet textures)
    {
        _archive = textures.Archive;
        foreach (var texture in textures.Images)
        {
            _byBaseName[texture.Key] = texture;
            _alphaClasses[texture.Name] = texture.Alpha;
            _renderFlags[texture.Name] = texture.RenderFlags;
        }
        // Every (base, level) pair the archive ships, counted once up front so the adoption log can
        // say "N of the M this chapter ships", a bare adopted count cannot show a level was missed.
        var bases = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in _byBaseName.Keys)
        {
            if (MipLevelOf(name) is > 0 && _byBaseName.ContainsKey(name[..^2]))
            {
                AuthoredMipsAvailable++;
                bases.Add(name[..^2]);
            }
        }
        AuthoredMipBases = new List<string>(bases);
        // An override naming a texture this archive does not hold would silently colour nothing,
        // which reads exactly like "the object is not drawing", the answer the flag exists to give.
        TextureDropIn.CheckNames(_archive, _byBaseName.Keys);
    }

    /// <summary>Where a texture's upper mip levels come from.</summary>
    public enum MipSource
    {
        /// <summary>Levels 1 and 2 are the archive's own <c>_N</c> siblings wherever one exists and
        /// is exactly half/quarter the base's size; everything below is box-filtered as before, and
        /// a texture with no sibling is untouched.</summary>
        Authored,

        /// <summary>Every level is box-filtered from the base by <c>Image.GenerateMipmaps()</c>,
        /// kept as <c>--mips=generated</c> so the two are A/B-able in
        /// one build and the goldens of either can be reproduced.</summary>
        Generated,
    }

    /// <summary>A texture's alpha class as read out of the archive's own header (storage flags,
    /// docs/formats/texture-archive.md), not off the decoded pixels. The original's hardware draw
    /// keys only its routing through the sorted transparent queue on it (docs/org/vertexLighting.md).
    /// The header is the one source that sees the <see cref="Simple"/> textures at all.</summary>
    public enum AlphaClass
    {
        /// <summary>No alpha channel: header bit <c>0x04</c>.</summary>
        None,

        /// <summary>An alpha channel carried in the pixel data: header bits <c>0x02</c> without
        /// <c>0x08</c>. One to ten textures per chapter, invisible to a PNG alpha test.</summary>
        Simple,

        /// <summary>An alpha channel in a plane of its own: header bits <c>0x02</c> and
        /// <c>0x08</c>.</summary>
        Full,
    }

    /// <summary>Which mip policy every archive built afterwards follows (<c>--mips=</c>). A static
    /// for the same reason <see cref="TextureDropIn"/>'s state is: it is a launch setting read
    /// during a build, not a per-archive property anyone chooses.</summary>
    public static MipSource Mips { get; set; } = MipSource.Authored;

    /// <summary>The textures whose waterline is painted into their pixels, by archive name: the
    /// names <see cref="CoastProfileOf"/> reads a profile for.</summary>
    public static IReadOnlyList<string> PaintedCoasts => PaintedCoastline;

    /// <summary>Distinct texture names this archive could not resolve, for an end-of-build
    /// summary line. Each was already reported once (one line, no stack trace) by Find.</summary>
    public IReadOnlyCollection<string> MissingTextures => _reportedMissing;

    /// <summary>Authored <c>_1</c>/<c>_2</c> levels this archive ships whose base is present too,
    /// the denominator of the adoption count, known before anything is loaded.</summary>
    public int AuthoredMipsAvailable { get; private set; }

    /// <summary>The base textures those levels belong to, sorted, what <c>--dump-mips</c> sweeps.</summary>
    public IReadOnlyList<string> AuthoredMipBases { get; } = Array.Empty<string>();

    /// <summary>Authored levels actually installed this session, and the base textures they were
    /// installed on. Below <see cref="AuthoredMipsAvailable"/> by however many of those textures no
    /// material asked for, a chapter never loads its whole archive.</summary>
    public int AuthoredMipsInstalled { get; private set; }

    /// <inheritdoc cref="AuthoredMipsInstalled"/>
    public int AuthoredMipTextures { get; private set; }

    /// <summary>Authored levels refused because the sibling was not exactly half/quarter the base's
    /// size. A name-convention match is a lead, not a guarantee; each refusal is logged.</summary>
    public int AuthoredMipsRefused { get; private set; }

    /// <summary>True if the last texture returned by Find had an alpha channel.</summary>
    public bool LastHadAlpha { get; private set; }

    /// <summary>True when the last texture's alpha is "soft", mostly partial alpha, which a
    /// 1-bit scissor at 0.5 misrepresents (threshold and census: docs/org/textures.md).
    /// True for translucent art (shadows, fire, glow, neon); false for
    /// genuine cutouts (fences, trees), which scissor correctly.</summary>
    public bool LastAlphaIsSoft { get; private set; }

    /// <summary>The archive header's own alpha class for the last texture returned by
    /// <see cref="Find"/>. ⚠ Not interchangeable with <see cref="LastHadAlpha"/>: this is the
    /// extractor's field, so it holds for the <see cref="AlphaClass.Simple"/> textures a pixel
    /// test misses. Falls back to the pixel test only where no manifest ships.</summary>
    public AlphaClass LastAlphaClass { get; private set; }

    /// <summary>The textures whose alpha depth follows the graphics mode, as <see cref="Find"/>
    /// handed them out.</summary>
    public IReadOnlyCollection<ImageTexture> AlphaDepthFollowers => _depthFollowers.Values;

    /// <summary>Textures the extraction manifest classified, and how many of those carry an alpha
    /// channel. Zero means no manifest shipped and <see cref="LastAlphaClass"/> is running on the
    /// pixel fallback; the population per chapter is in docs/org/vertexLighting.md.</summary>
    public int ManifestTextureCount => _alphaClasses.Count;

    /// <inheritdoc cref="ManifestTextureCount"/>
    public int ManifestAlphaCount
    {
        get
        {
            int n = 0;
            foreach (var cls in _alphaClasses.Values)
                if (cls != AlphaClass.None)
                    n++;
            return n;
        }
    }

    /// <summary>True if the name is a texture the retail game data itself lacks (see
    /// KnownAbsentFromGameData), callers render a neutral fallback, not the debug magenta.</summary>
    public static bool IsKnownAbsent(string materialTextureName) =>
        KnownAbsentFromGameData.Contains(Path.GetFileNameWithoutExtension(materialTextureName));

    /// <summary>True if the name is in the soft-alpha family table, the coastline, tree, rail and
    /// lattice cards that blend whatever their pixels measure (docs/org/textures.md). The named
    /// half of the classification only; the pixel rule decides every other texture.</summary>
    public static bool IsNamedSoftAlpha(string materialTextureName) =>
        SoftAlphaNamed.Contains(Path.GetFileNameWithoutExtension(materialTextureName));

    /// <summary>True for a painted coast tile that is sea throughout, with no crossing of its own:
    /// C1's <c>water1_trans1</c> and <c>water1_trans2</c>.</summary>
    public static bool IsPaintedSeaTile(string materialTextureName) =>
        PaintedSeaTiles.Contains(Path.GetFileNameWithoutExtension(materialTextureName));

    /// <summary>True for a blended decal of painted shallows and foam laid flat on the sea: C3's
    /// <c>shore2</c>. It paints water, though <c>SurfaceClass.Of</c> calls it land.</summary>
    public static bool IsPaintedShallows(string materialTextureName) =>
        Path.GetFileNameWithoutExtension(materialTextureName).Equals("shore2", StringComparison.OrdinalIgnoreCase);

    /// <summary>True for the sea: a water surface (<see cref="SurfaceClass.Of"/>) or the painted shallows laid on it.</summary>
    public static bool IsSea(string materialTextureName) =>
        SurfaceClass.Of(materialTextureName) == "water" || IsPaintedShallows(materialTextureName);

    /// <summary>True for natural cliff rock: C1's and C2's <c>cliff01</c>, C3's <c>cliff1</c>. C2's
    /// breakwaters are <c>stacktop</c>, so they throw no cliff spray where they cross the beach.</summary>
    public static bool IsCliffRock(string materialTextureName) =>
        Path.GetFileNameWithoutExtension(materialTextureName).StartsWith("cliff", StringComparison.OrdinalIgnoreCase);

    /// <summary>The chapter's authored mip LOD bias, read from the boot scripts'
    /// <c>MipBias</c> lines and clamped like the original's own command. It is 0 without scripts or
    /// when the chapter authors none, which is every chapter but C5 (docs/org/textures.md).
    /// ⚠ Read <c>adjust.gw</c> only. <c>load.gw</c> is the data-compile path, which a retail
    /// install cannot run: it sources the terrain <c>.flt</c> the install does not ship.</summary>
    public static float MipBias(InterpScripts? interp, string chapter)
    {
        float bias = 0f;
        foreach (var line in interp?.Lines($"support\\{chapter.ToLowerInvariant()}\\adjust.gw") ?? [])
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 && parts[0] == "MipBias"
                && float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float v))
            {
                bias = Math.Clamp(v, -MipBiasLimit, MipBiasLimit);
            }
        }

        return bias;
    }

    /// <summary>Keeps the top four bits of every alpha byte, mip levels included. They expand back
    /// by nibble replication (<c>a4 * 17</c>), as a card reads a 4-bit channel. Colour bytes
    /// are untouched. A format with no 8-bit alpha channel is left alone.</summary>
    public static void TruncateAlphaToNibble(Image img)
    {
        int stride = img.GetFormat() switch
        {
            Image.Format.Rgba8 => 4,
            Image.Format.La8 => 2,
            _ => 0,
        };
        if (stride == 0)
        {
            return;
        }

        var data = img.GetData();
        TruncateAlphaToNibble(data, stride);
        img.SetData(img.GetWidth(), img.GetHeight(), img.HasMipmaps(), img.GetFormat(), data);
    }

    /// <summary>The byte form of <see cref="TruncateAlphaToNibble(Image)"/>: alpha is the last byte
    /// of each <paramref name="stride"/>-byte texel.</summary>
    public static void TruncateAlphaToNibble(byte[] texels, int stride)
    {
        for (int i = stride - 1; i < texels.Length; i += stride)
        {
            texels[i] = (byte)((texels[i] >> 4) * 17);
        }
    }

    /// <summary>A fresh <see cref="Image"/> of one record, RGBA8 or RGB8 as the record carries it,
    /// the format a PNG decode of the same texture gave.</summary>
    public static Image ImageOf(TextureImage texture) =>
        Image.CreateFromData(texture.Width, texture.Height, false,
            texture.HasAlphaChannel ? Image.Format.Rgba8 : Image.Format.Rgb8, texture.Pixels);

    /// <summary>True when the name is one the original draws nothing for (see AbsentAndUndrawn)
    /// AND this archive cannot resolve it, so the caller drops the polygon instead of surfacing it.
    /// ⚠ Both halves are required: the chapters that DO ship the texture must keep drawing it, so
    /// this is a per-archive question and not a name test.</summary>
    public bool IsAbsentAndUndrawn(string materialTextureName) =>
        AbsentAndUndrawn.Contains(Path.GetFileNameWithoutExtension(materialTextureName))
        && Find(materialTextureName) == null;

    /// <summary>The texture header's render-flags word, raw, 0 for a name this archive does not
    /// hold. Bit 2 is the blend flag; bits 0, 1 and 3 are named by data correlation only
    /// (docs/org/textures.md).</summary>
    public int RenderFlags(string materialTextureName)
    {
        // ⚠ Read the flags off the RESOLVED archive name, never the material's: a truncated or
        // period-doubled material name is not a stored name (see Resolve).
        var resolved = Resolve(Path.GetFileNameWithoutExtension(materialTextureName));
        return resolved != null && _renderFlags.TryGetValue(resolved.Key, out int flags) ? flags : 0;
    }

    /// <summary>True when the texture carries the additive-transparent bit, which is the whole of
    /// the original's blend rule: a sprite drawn from it adds, every other alpha-mixes
    /// (docs/org/textures.md). Unknown reads as alpha-mixed, the engine's own fallback.</summary>
    public bool IsAdditive(string materialTextureName) =>
        (RenderFlags(materialTextureName) & AdditiveTransparentBit) != 0;

    /// <summary>True when the original uploads this texture as ARGB4444, keeping four bits of alpha:
    /// an alpha-plane texture without render-flags bit 3 (docs/org/textures.md). A name the archive
    /// cannot resolve reads false.</summary>
    public bool UploadsFourBitAlpha(string materialTextureName)
    {
        if (Resolve(Path.GetFileNameWithoutExtension(materialTextureName)) is not { } resolved)
        {
            return false;
        }

        // A renamed texture falls back to the pixels and passes too, which is harmless: 255 stays 255.
        return AlphaClassOf(resolved.Key, hasPixelAlpha: true) == AlphaClass.Full
            && (RenderFlags(materialTextureName) & FullAlphaUploadBit) == 0;
    }

    /// <summary>True when this build truncates the texture's alpha: faithful graphics and
    /// <see cref="UploadsFourBitAlpha"/>. Enhanced mode keeps the full 8-bit alpha.</summary>
    public bool TruncatesAlpha(string materialTextureName) =>
        !GraphicsMode.Enhanced && UploadsFourBitAlpha(materialTextureName);

    /// <summary>Each picture <see cref="Find"/> would upload through <see cref="TextureUpload.CreateColor"/>,
    /// built as Find builds it: every base record outside the soft-alpha ones Find keeps readable.
    /// It skips those the cache index already holds.</summary>
    public IEnumerable<Image> ColorPictures()
    {
        // The HD decodes, the bulk of the pass, run ahead a batch at a time, bounding the decoded pictures held.
        foreach (var batch in new List<string>(_byBaseName.Keys).Where(static n => MipLevelOf(n) is not > 0).Chunk(System.Environment.ProcessorCount))
        {
            DecodeHdAhead(batch);
            foreach (var name in batch)
            {
                if (Build(name, out _, out _, named: true, uncached: true) is not { } img)
                    continue;
                if (LastHadAlpha && LastAlphaIsSoft)
                    img.Dispose();
                else
                    yield return img;
            }
        }
        ReleaseHdAhead();
    }

    public ImageTexture? Find(string materialTextureName)
    {
        var baseName = Path.GetFileNameWithoutExtension(materialTextureName);
        // A truncated name like "blo_fusalagebottom.t" keeps its bogus extension after
        // GetFileNameWithoutExtension strips ".t"; that is exactly the prefix we want.
        if (_cache.TryGetValue(baseName, out var cached))
        {
            (LastHadAlpha, LastAlphaIsSoft, LastAlphaClass) = _alphaInfo[baseName];
            return cached;
        }

        var img = Build(baseName, out bool resolved, out _, named: true);
        // A soft-alpha texture is the one the builders edge-fill, so it keeps its picture for that copy.
        ImageTexture? tex = img == null ? null
            : LastHadAlpha && LastAlphaIsSoft ? TextureUpload.CreateReadable(img) : TextureUpload.CreateColor(img);
        if (tex != null && _hdSizes.TryGetValue(baseName, out var authored))
        {
            tex.SetSizeOverride(authored);
        }
        if (!resolved && _reportedMissing.Add(baseName))
        {
            // Report each distinct miss once. Log.Warn is a plain line, GD.PushWarning would
            // print a full managed stack trace per call in Godot .NET, burying real errors.
            if (AbsentAndUndrawn.Contains(baseName))
            {
                Log.Warn("world", $"texture absent from game data texture={materialTextureName}, polygons undrawn");
            }
            else if (IsKnownAbsent(materialTextureName))
            {
                Log.Warn("world", $"texture absent from game data texture={materialTextureName}, gray fallback");
            }
            else
            {
                Log.Warn("world", $"texture not found in archive texture={materialTextureName}");
            }
        }
        _cache[baseName] = tex;
        _alphaInfo[baseName] = (LastHadAlpha, LastAlphaIsSoft, LastAlphaClass);
        if (tex != null && LastHadAlpha && UploadsFourBitAlpha(baseName))
        {
            _depthFollowers[baseName] = tex;
        }
        return tex;
    }

    /// <summary>Starts decoding the HD replacement of each of <paramref name="materialTextureNames"/>
    /// on the thread pool. The build's <see cref="Find"/> then takes a finished image rather than
    /// decoding each in turn on the main thread. Returns how many it started; none without a pack.
    /// <see cref="ReleaseHdAhead"/> frees what no lookup took.</summary>
    public int DecodeHdAhead(IEnumerable<string> materialTextureNames)
    {
        var hd = Extraction.HdTextures.Current;
        if (hd.Count == 0)
        {
            return 0;
        }

        int started = 0;
        foreach (var material in materialTextureNames)
        {
            string baseName = Path.GetFileNameWithoutExtension(material);
            if (_cache.ContainsKey(baseName) || Read(baseName) is not { } texture || _hdAhead.ContainsKey(texture.Key) || _packed.ContainsKey(texture.Key))
            {
                continue;
            }

            // The alpha reads Build makes, so the worker can build the chain Build would.
            string name = texture.Key;
            var original = PictureOf(texture);
            bool alpha = ImageHasAlpha(original);
            var prep = new HdPrep(original.GetFormat(), alpha && !SoftAlpha(original, baseName));
            original.Dispose();
            // A build the cache index answers reads no replacement at all.
            if ((!alpha || prep.Scissor) && TextureDropIn.ColorFor(texture.Key, baseName) == null
                && HdIdentity(texture.Key, baseName, prep, alpha) is { } id && BlockCompression.Has(id))
            {
                continue;
            }
            // ⚠ The worker touches only the pack, which locks its reads, and its own new Image.
            string archive = ArchiveOf(name);
            _hdAhead[name] = (prep, Task.Run(() => HdArt.Decode(hd.ForWorld(archive, name)) is { } big ? Prepared(big, prep) : null));
            started++;
        }

        return started;
    }

    /// <summary>Drops the decodes ahead no lookup took, disposing each once it finishes. Returns how
    /// many it dropped.</summary>
    public int ReleaseHdAhead()
    {
        int dropped = _hdAhead.Count;
        foreach (var (_, ahead) in _hdAhead.Values)
        {
            Drop(ahead);
        }

        _hdAhead.Clear();
        return dropped;
    }

    /// <summary>True when <see cref="Find"/> has handed out this texture and its alpha depth
    /// follows the graphics mode.</summary>
    public bool FollowsAlphaDepth(string materialTextureName) =>
        _depthFollowers.ContainsKey(Path.GetFileNameWithoutExtension(materialTextureName));

    /// <summary>Uploads every texture whose alpha depth follows the graphics mode again at the
    /// standing mode's depth, in place, so every material holding one follows. Decodes each from
    /// the archive as <see cref="Find"/> first did. Returns the bytes uploaded.
    /// ⚠ Never move the truncation into a shader instead. Cutting after filtering is not the same
    /// pixels as cutting before, and the faithful goldens would move.</summary>
    public long FollowAlphaDepth()
    {
        var last = (LastHadAlpha, LastAlphaIsSoft, LastAlphaClass);
        var counters = (AuthoredMipsInstalled, AuthoredMipTextures, AuthoredMipsRefused);
        long bytes = 0;
        foreach (var (baseName, tex) in _depthFollowers)
        {
            if (Build(baseName, out _, out _) is { } img)
            {
                bytes += img.GetDataSize();
                // ⚠ Update refuses an image of another size than the texture reports.
                var reported = tex.GetSize();
                tex.SetSizeOverride(img.GetSize());
                TextureUpload.Replace(tex, img);
                tex.SetSizeOverride(new Vector2I((int)reported.X, (int)reported.Y));
            }
        }
        (LastHadAlpha, LastAlphaIsSoft, LastAlphaClass) = last;
        (AuthoredMipsInstalled, AuthoredMipTextures, AuthoredMipsRefused) = counters;
        return bytes;
    }

    /// <summary>The exact <see cref="Image"/> <see cref="Find"/> installs, freshly decoded, alpha
    /// classified, drop-in applied and mip chain built, handed back un-cached so an instrument
    /// measures the chain the renderer got rather than a re-derivation of it. Reports how many of
    /// its levels came from authored siblings. Not for render code: it rebuilds every call, and it
    /// moves <see cref="LastHadAlpha"/> and the adoption counters exactly as a lookup would.</summary>
    public Image? BuildMipped(string materialTextureName, out int authoredLevels) =>
        Build(Path.GetFileNameWithoutExtension(materialTextureName), out _, out authoredLevels);

    /// <summary>The texture as a fresh, un-mipmapped <see cref="Image"/>, the source
    /// <c>PlanePainter</c> recolours. Deliberately NOT the ImageTexture cache, which every
    /// plane and world instance shares and must never be mutated. Its images also carry mipmaps
    /// already. Each call returns a new Image. <paramref name="authored"/> skips an HD replacement
    /// for a reader that measures the original itself, such as a cloud mask's tint.</summary>
    public Image? FindImage(string materialTextureName, bool authored = false)
    {
        // a synchronous decode on the frame path, PlanePainter calls this
        // per decal slot at AI spawn (players draw at build) and at livery repaint.
        using var _ = PerfSample.Scope(PerfSite.ResourceLoad);
        if (Lookup(materialTextureName) is not { } texture)
            return null;
        var img = PictureOf(texture);
        if (authored || HdArt.Decode(Extraction.HdTextures.Current.ForWorld(ArchiveOf(texture.Key), texture.Key)) is not { } big)
            return img;
        if (big.GetFormat() != img.GetFormat())
            big.Convert(img.GetFormat());
        img.Dispose();
        return big;
    }

    /// <summary>The archive's texture whose name begins with a zero-padded two-digit
    /// number, e.g. 21 → "21ace_star", how <c>paint_decalN</c> indexes the gapless 00–49
    /// decal set every chapter ships. Null when out of range. The half-size "_1" LOD twins
    /// are excluded (they share the numeric prefix but are not the decal itself).</summary>
    public string? FindByDecalIndex(int index)
    {
        if (index is < 0 or > 99)
            return null;
        var prefix = index.ToString("00");
        foreach (var name in _byBaseName.Keys)
            if (name.Length > 2 && name.StartsWith(prefix, StringComparison.Ordinal)
                && !char.IsDigit(name[2]) && !name.EndsWith("_1", StringComparison.Ordinal))
                return name;
        return null;
    }

    /// <summary>The record a material name resolves to, or null when the archive lacks it. The read
    /// primitive under <see cref="Find"/>, public because <see cref="Find"/> returns a Godot resource
    /// a unit test cannot construct; the after-<see cref="Dispose"/> contract is asserted here.</summary>
    public TextureImage? Lookup(string materialTextureName) =>
        Read(Path.GetFileNameWithoutExtension(materialTextureName));

    /// <summary>Answers <paramref name="name"/> with <paramref name="image"/> from now on, in place of
    /// any texture the game ships by that name; the generated world's ground. The record's key is
    /// <paramref name="key"/>, the name an HD pack is asked for, so no pack paints over it.
    /// The optional tangent-space normal map (<paramref name="normal"/>) is what <see cref="NormalOf"/> answers.
    /// <paramref name="levels"/> and <paramref name="normalLevels"/> are drawn mip levels 1 and 2 of each. A null keeps
    /// the box filter's level. <paramref name="detail"/> is the strength of its fine detail near the camera (<see cref="DetailOf"/>).</summary>
    public void AddGenerated(string name, string key, Image image, Image? normal = null, Image?[]? levels = null, Image?[]? normalLevels = null, float detail = 0f)
    {
        _details[name] = detail;
        _packed.Remove(key);
        bool alpha = image.DetectAlpha() != Image.AlphaMode.None;
        var format = alpha ? Image.Format.Rgba8 : Image.Format.Rgb8;
        image.Convert(format);
        _byBaseName[name] = new TextureImage(name, key, image.GetWidth(), image.GetHeight(),
            alpha ? AlphaClass.Full : AlphaClass.None, 0, alpha, image.GetData());
        for (int i = 0; levels != null && i < levels.Length; i++)
        {
            if (levels[i] is { } level)
            {
                level.Convert(format);
                string sibling = $"{key}_{i + 1}";
                _byBaseName[sibling] = new TextureImage(sibling, null, level.GetWidth(), level.GetHeight(),
                    alpha ? AlphaClass.Full : AlphaClass.None, 0, alpha, level.GetData());
            }
        }
        _cache.Remove(name);
        _normals.Remove(name);
        if (normal != null)
        {
            normal.Convert(Image.Format.Rgb8);
            normal.GenerateMipmaps();
            var data = normal.GetData();
            for (int i = 0; normalLevels != null && i < normalLevels.Length; i++)
            {
                // A level of any other size is not this map's; the box filter's stays.
                if (normalLevels[i] is { } level && i + 1 <= normal.GetMipmapCount()
                    && level.GetWidth() == normal.GetWidth() >> (i + 1) && level.GetHeight() == normal.GetHeight() >> (i + 1))
                {
                    level.Convert(Image.Format.Rgb8);
                    var src = level.GetData();
                    Buffer.BlockCopy(src, 0, data, (int)normal.GetMipmapOffset(i + 1), src.Length);
                }
            }
            normal.SetData(normal.GetWidth(), normal.GetHeight(), true, Image.Format.Rgb8, data);
            _normals[name] = TextureUpload.CreateColor(normal, fine: true);
        }
    }

    /// <summary>Answers <paramref name="name"/> as <see cref="AddGenerated"/> does, with a picture a release ships
    /// block-compressed with its mips, authored levels in place (<see cref="TexturePack"/>). Opaque only.
    /// A reader of its pixels gets them decompressed.</summary>
    public void AddPacked(string name, string key, Image packed, Image? normal = null, float detail = 0f)
    {
        _details[name] = detail;
        _packed[key] = packed;
        _byBaseName[name] = new TextureImage(name, key, packed.GetWidth(), packed.GetHeight(), AlphaClass.None, 0, false, Array.Empty<byte>());
        _cache.Remove(name);
        _normals.Remove(name);
        if (normal != null)
        {
            _normals[name] = TextureUpload.Create(normal);
        }
    }

    /// <summary>Takes each of <paramref name="names"/> this archive does not hold by its exact name from
    /// <paramref name="donor"/>, another chapter's archive, with its authored <c>_1</c>/<c>_2</c> levels. A name both hold
    /// keeps this archive's record unless <paramref name="takeOver"/>. An HD pack is asked for a taken record under the
    /// donor's entry. Returns how many it took.</summary>
    public int AddBorrowed(TextureSet donor, IEnumerable<string> names, bool takeOver = false)
    {
        int took = 0;
        foreach (string name in names)
        {
            string baseName = Path.GetFileNameWithoutExtension(name);
            if ((!takeOver && _byBaseName.ContainsKey(baseName)) || donor.Find(baseName) is null)
            {
                continue;
            }
            _cache.Remove(baseName);
            // A taken-over name's levels are the donor's, or none.
            _byBaseName.Remove($"{baseName}_1");
            _byBaseName.Remove($"{baseName}_2");
            foreach (string key in new[] { baseName, $"{baseName}_1", $"{baseName}_2" })
            {
                if (donor.Find(key) is not { } texture)
                {
                    continue;
                }
                _byBaseName[texture.Key] = texture;
                _alphaClasses[texture.Name] = texture.Alpha;
                _renderFlags[texture.Name] = texture.RenderFlags;
                _borrowedFrom[texture.Key] = donor.Archive;
            }
            took++;
        }
        return took;
    }

    /// <summary>The normal map <see cref="AddGenerated"/> gave a texture, null for every texture the
    /// game ships. A world surface wearing one takes the ground normal arm.</summary>
    public ImageTexture? NormalOf(string materialTextureName) =>
        _normals.GetValueOrDefault(Path.GetFileNameWithoutExtension(materialTextureName));

    /// <summary>The fine detail strength <see cref="AddGenerated"/> gave a texture, 0 for every texture the game ships.
    /// Only a surface on the ground normal arm draws it.</summary>
    public float DetailOf(string materialTextureName) =>
        _details.GetValueOrDefault(Path.GetFileNameWithoutExtension(materialTextureName));

    /// <summary>The coast profile of a <see cref="PaintedCoasts"/> texture, read off its authored
    /// pixels against the mean colour of the base sheet <paramref name="baseTexture"/>, and cached.
    /// Null for any other texture, one this archive lacks, or pixels with no crossing. An HD
    /// replacement never moves it.</summary>
    public CoastProfile? CoastProfileOf(string materialTextureName, string baseTexture)
    {
        string name = Path.GetFileNameWithoutExtension(materialTextureName);
        if (Array.FindIndex(PaintedCoastline, n => n.Equals(name, StringComparison.OrdinalIgnoreCase)) < 0)
            return null;
        string key = name + "|" + baseTexture;
        if (_coastProfiles.TryGetValue(key, out var kept))
            return kept;
        // The archive's own record holds the pixels FindImage(authored: true) would wrap.
        var profile = Lookup(name) is { } texture && Lookup(baseTexture) is { } sheet
            ? CoastProfile.Of(texture, CoastProfile.MeanColour(sheet))
            : null;
        _coastProfiles[key] = profile;
        return profile;
    }

    /// <summary>Ends the archive's usable life: a later uncached read throws
    /// <see cref="ObjectDisposedException"/>. ⚠ Keep it strict. A session that reads its archive
    /// after the build closed it is a lifetime bug, and a lenient read hides it.</summary>
    public void Dispose()
    {
        _disposed = true;
        ReleaseHdAhead();
    }

    // The level an archive name claims by its `_N` suffix, or 0 for a base texture. Only 1 and 2
    // ship; anything else is a texture whose real name happens to end in a digit.
    private static int MipLevelOf(string archiveBaseName) =>
        archiveBaseName.Length > 2 && archiveBaseName[^2] == '_' && archiveBaseName[^1] is '1' or '2'
            ? archiveBaseName[^1] - '0'
            : 0;

    private static HashSet<string> NamedSoftAlphaSet()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var family in new[] { SoftAlphaCoastline, SoftAlphaTrees, SoftAlphaRails, SoftAlphaLattice })
        {
            set.UnionWith(family);
        }

        return set;
    }

    // Fraction of ink texels (a >= 32) that are truly opaque (a >= 200); below the threshold is
    // soft (the value and the census are on docs/org/textures.md).
    private static bool AlphaIsSoft(Image img)
    {
        var rgba = img;
        if (img.GetFormat() != Image.Format.Rgba8)
        {
            rgba = (Image)img.Duplicate();
            rgba.Convert(Image.Format.Rgba8);
        }
        var data = rgba.GetData();
        int ink = 0, opaque = 0;
        for (int i = 3; i < data.Length; i += 4)
        {
            int a = data[i];
            if (a >= 32)
            {
                ink++;
                if (a >= 200)
                    opaque++;
            }
        }
        // No ink at all draws nothing either way; call it soft.
        return opaque < ink * 0.45f || ink == 0;
    }

    // Before mipmaps: raw pixels only. A texture in the family table is soft whatever the pixel
    // rule says about it (see SoftAlphaNamed).
    private static bool SoftAlpha(Image img, string baseName) =>
        AlphaIsSoft(img) || SoftAlphaNamed.Contains(baseName) || baseName.Contains("trans");

    // The box-filtered chain, and a scissor cutout's coverage kept down it. Pure on the image, so a
    // decode ahead runs it on its worker.
    private static void Prepare(Image img, bool scissor)
    {
        // Box-filter the whole chain first either way: it allocates the levels and fixes their
        // offsets. Levels 3-and-below have no authored sibling to take their place.
        img.GenerateMipmaps();
        // Scissor cutouts only: box-filtered alpha sinks below the 0.5 threshold at distance and
        // the object thins away. Must run BEFORE the authored install.
        if (scissor)
        {
            ScissorMipsKeepCoverage(img);
        }
    }

    // A decoded replacement in the original's format with its chain built, for a worker.
    private static Image Prepared(Image big, HdPrep prep)
    {
        if (big.GetFormat() != prep.Format)
        {
            big.Convert(prep.Format);
        }

        Prepare(big, prep.Scissor);
        return big;
    }

    private static void Drop(Task<Image?> ahead) =>
        ahead.ContinueWith(t => t.Result?.Dispose(), TaskContinuationOptions.OnlyOnRanToCompletion);

    private static bool ImageHasAlpha(Image img) =>
        img.GetFormat() is Image.Format.Rgba8 or Image.Format.La8 or Image.Format.Rgba4444 && img.DetectAlpha() != Image.AlphaMode.None;

    // Rescales each generated mip level's alpha so its scissor coverage (a > 127) matches the
    // base level's, instead of letting the box filter erode it, the fix for lattices/foliage
    // thinning at distance. Boost-only; a level
    // already at coverage is untouched. Blend-class textures (no scissor) never reach this.
    private static void ScissorMipsKeepCoverage(Image img)
    {
        int mips = img.GetMipmapCount();
        if (img.GetFormat() != Image.Format.Rgba8 || mips < 1)
        {
            return;
        }
        var data = img.GetData();
        int baseW = img.GetWidth(), baseH = img.GetHeight();
        long basePixels = (long)baseW * baseH;
        long covered = 0;
        for (long i = 3; i < basePixels * 4; i += 4)
        {
            if (data[i] > 127)
            {
                covered++;
            }
        }
        if (covered == 0)
        {
            return; // nothing passes the scissor even at full resolution; leave the chain alone
        }
        double coverage = (double)covered / basePixels;
        var hist = new int[256];
        bool changed = false;
        for (int level = 1; level <= mips; level++)
        {
            long offset = img.GetMipmapOffset(level);
            long end = level < mips ? img.GetMipmapOffset(level + 1) : data.Length;
            System.Array.Clear(hist, 0, hist.Length);
            for (long i = offset + 3; i < end; i += 4)
            {
                hist[data[i]]++;
            }
            long want = (long)System.Math.Round(coverage * ((end - offset) / 4));
            if (want <= 0)
            {
                continue;
            }
            long above = 0;
            int v = 0;
            for (int a = 255; a >= 0; a--)
            {
                above += hist[a];
                if (above >= want)
                {
                    v = a;
                    break;
                }
            }
            if (v >= 128)
            {
                continue; // this level already keeps the base's coverage
            }
            float scale = System.Math.Min(127.5f / System.Math.Max(v, 1), 8f);
            for (long i = offset + 3; i < end; i += 4)
            {
                data[i] = (byte)System.Math.Min((int)(data[i] * scale + 0.5f), 255);
            }
            changed = true;
        }
        if (changed)
        {
            img.SetData(baseW, baseH, true, Image.Format.Rgba8, data);
        }
    }

    // The header's class, and the decoded pixels where the stored name is not the lookup name.
    // ⚠ The fallback is a degradation, not an equivalent: it cannot see the `Simple` textures,
    // which carry the alpha bit with no alpha channel (docs/org/vertexLighting.md).
    private AlphaClass AlphaClassOf(string archiveBaseName, bool hasPixelAlpha) =>
        _alphaClasses.TryGetValue(archiveBaseName, out var stored)
            ? stored
            : hasPixelAlpha ? AlphaClass.Full : AlphaClass.None;

    // Builds one texture's image and its whole mip chain. `resolved` says whether the name found a
    // record at all.
    private Image? Build(string baseName, out bool resolved, out int authoredLevels, bool named = false, bool uncached = false)
    {
        authoredLevels = 0;
        LastHadAlpha = false;
        LastAlphaIsSoft = false;
        LastAlphaClass = AlphaClass.None;
        var texture = Read(baseName);
        resolved = texture != null;
        if (texture == null)
        {
            return null;
        }
        string name = texture.Key;
        // A packed ground arrives with its chain built: opaque, no HD pack paints over it.
        if (_packed.TryGetValue(name, out var packed) && TextureDropIn.ColorFor(name, baseName) == null)
        {
            return (Image)packed.Duplicate();
        }
        var img = PictureOf(texture);
        LastHadAlpha = ImageHasAlpha(img);
        // ⚠ Read the class off the RESOLVED archive name, never the material's: a truncated or
        // period-doubled material name is not a stored name (see Resolve).
        LastAlphaClass = AlphaClassOf(name, LastHadAlpha);
        LastAlphaIsSoft = LastHadAlpha && SoftAlpha(img, baseName);
        // The drop-in instruments repaint the RGB flat and keep size, format and alpha channel. The
        // alpha class read just above, its blend/scissor choice and cutout silhouette, holds.
        var flat = TextureDropIn.ColorFor(name, baseName);
        // After the alpha reads, which stay the original's, so the blend/scissor choice is unchanged.
        // Converted to the original's format, so an opaque original stays opaque.
        bool hd = false;
        var prep = new HdPrep(img.GetFormat(), LastHadAlpha && !LastAlphaIsSoft);
        string? id = named && flat == null && !LastAlphaIsSoft ? HdIdentity(name, baseName, prep, LastHadAlpha) : null;
        // The prepare wants only what the cache lacks.
        if (id != null && uncached && BlockCompression.Has(id))
        {
            img.Dispose();
            return null;
        }
        if (id != null && BlockCompression.Cached(id) is { } compressed)
        {
            _hdSizes[baseName] = img.GetSize();
            img.Dispose();
            if (_hdAhead.Remove(name, out var unused))
            {
                Drop(unused.Image);
            }
            return compressed;
        }
        if (DecodeHd(name, flat == null ? prep : null) is { } big)
        {
            if (big.GetFormat() != img.GetFormat())
            {
                big.Convert(img.GetFormat());
            }
            _hdSizes[baseName] = img.GetSize();
            img.Dispose();
            img = big;
            hd = true;
        }
        if (flat is { } color)
        {
            TextureDropIn.Flatten(img, color);
        }
        // A decode ahead arrives with the two steps below done (Prepare).
        if (!img.HasMipmaps())
        {
            Prepare(img, prep.Scissor);
        }
        // A replacement's authored siblings are the original's size, a level it does not have.
        if (Mips == MipSource.Authored && !hd)
        {
            authoredLevels = InstallAuthoredMips(img, name, flat);
            if (authoredLevels > 0)
            {
                AuthoredMipsInstalled += authoredLevels;
                AuthoredMipTextures++;
            }
        }
        // Last, so every level is truncated as the original converts each level it uploads. The
        // alpha class and softness above stay read off the raw 8-bit alpha.
        if (LastHadAlpha && TruncatesAlpha(baseName))
        {
            TruncateAlphaToNibble(img);
        }
        if (hd && id != null)
        {
            BlockCompression.Name(img, id);
        }
        return img;
    }

    // Everything Build's HD path reads, as one line: the replacement file's version, the prep and the alpha cut.
    // The names reach the picture only through those, so chapters sharing a replacement share the entry.
    // Null without a replacement or with compression off.
    private string? HdIdentity(string name, string baseName, HdPrep prep, bool alpha)
    {
        if (!BlockCompression.On || Extraction.HdTextures.Current.VersionForWorld(ArchiveOf(name), name) is not { } file)
        {
            return null;
        }
        return $"v{HdBuildVersion}|{file}|{prep.Format}|{prep.Scissor}|{alpha && TruncatesAlpha(baseName)}";
    }

    // Overwrites levels 1 and 2 with the archive's authored `_1`/`_2` siblings where they exist.
    // Runs on the already-generated chain, so a level with no sibling, and every level below 2,
    // keeps its box filter, and a texture with no siblings at all is bit-identical to before.
    private int InstallAuthoredMips(Image img, string archiveBaseName, Color? flat)
    {
        // A level image is not itself a base: `cblock1_1` has no `cblock1_1_1`, and asking would
        // only cost a dictionary probe per texture.
        if (MipLevelOf(archiveBaseName) > 0)
        {
            return 0;
        }
        int mipCount = img.GetMipmapCount();
        if (mipCount < 1)
        {
            return 0;
        }
        var format = img.GetFormat();
        int baseW = img.GetWidth(), baseH = img.GetHeight();
        byte[]? data = null;
        int installed = 0;
        for (int level = 1; level <= 2 && level <= mipCount; level++)
        {
            if (!_byBaseName.TryGetValue($"{archiveBaseName}_{level}", out var authoredLevel))
            {
                continue;
            }
            var sibling = ImageOf(authoredLevel);
            // The name convention is a lead; the dimensions decide. A sibling that is not exactly
            // this level's size is some other texture that happens to be spelled like one.
            int wantW = Mathf.Max(1, baseW >> level), wantH = Mathf.Max(1, baseH >> level);
            if (sibling.GetWidth() != wantW || sibling.GetHeight() != wantH)
            {
                Refuse(level, $"{sibling.GetWidth()}x{sibling.GetHeight()}, level {level} of "
                              + $"{baseW}x{baseH} wants {wantW}x{wantH}");
                continue;
            }
            if (sibling.GetFormat() != format)
            {
                sibling.Convert(format);
            }
            // An instrument that repainted the base and not its authored levels would report the
            // distance a texture painted in some other texture's colour.
            if (flat is { } color)
            {
                TextureDropIn.Flatten(sibling, color);
            }
            data ??= img.GetData();
            long offset = img.GetMipmapOffset(level);
            long end = level + 1 <= mipCount ? img.GetMipmapOffset(level + 1) : data.Length;
            var src = sibling.GetData();
            if (src.Length != end - offset)
            {
                Refuse(level, $"{src.Length} bytes where the level holds {end - offset}");
                continue;
            }
            Buffer.BlockCopy(src, 0, data, (int)offset, src.Length);
            installed++;
        }
        if (installed > 0)
        {
            img.SetData(baseW, baseH, true, format, data!);
        }
        return installed;

        void Refuse(int level, string why)
        {
            AuthoredMipsRefused++;
            if (_reportedOddMips.Add($"{archiveBaseName}_{level}"))
            {
                Log.Warn("world", $"authored mip level refused texture={archiveBaseName}_{level} reason={why}");
            }
        }
    }

    // The HD replacement of one archive texture. The decode ahead is taken once when it was prepared
    // as `want` asks (null wants no chain); otherwise a plain decode in place.
    private Image? DecodeHd(string archiveName, HdPrep? want)
    {
        if (_hdAhead.Remove(archiveName, out var ahead))
        {
            if (ahead.Prep == want)
            {
                return ahead.Image.GetAwaiter().GetResult();
            }

            Drop(ahead.Image);
        }

        return HdArt.Decode(Extraction.HdTextures.Current.ForWorld(ArchiveOf(archiveName), archiveName));
    }

    private string ArchiveOf(string key) => _borrowedFrom.GetValueOrDefault(key, _archive);

    // A record's picture as ImageOf gives it; a packed one decompressed, its top level alone.
    private Image PictureOf(TextureImage texture)
    {
        if (!_packed.TryGetValue(texture.Key, out var packed))
        {
            return ImageOf(texture);
        }
        var img = (Image)packed.Duplicate();
        img.Decompress();
        img.ClearMipmaps();
        img.Convert(Image.Format.Rgb8);
        return img;
    }

    // Resolve, then the after-Dispose contract on a name that resolved.
    private TextureImage? Read(string baseName)
    {
        var texture = Resolve(baseName);
        ObjectDisposedException.ThrowIf(_disposed && texture != null, this);
        return texture;
    }

    private TextureImage? Resolve(string baseName)
    {
        if (_byBaseName.TryGetValue(baseName, out var exact))
            return exact;
        // Trailing doubled periods: fork-only, decode in docs/formats/gamez.md.
        var trimmed = baseName.TrimEnd('.');
        if (trimmed.Length != baseName.Length && _byBaseName.TryGetValue(trimmed, out var undoubled))
            return undoubled;
        // fixed-width truncation fallback: unique prefix match
        TextureImage? match = null;
        foreach (var (name, texture) in _byBaseName)
        {
            if (name.StartsWith(baseName, StringComparison.OrdinalIgnoreCase))
            {
                if (match != null)
                    return null; // ambiguous
                match = texture;
            }
        }
        return match;
    }

    // What a decode ahead builds on its worker: the original's format, and whether its chain keeps
    // scissor coverage.
    private readonly record struct HdPrep(Image.Format Format, bool Scissor);
}
