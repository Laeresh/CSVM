using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Tasks;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3;

/// <summary>
/// The generated shaders behind every shader cache, kept one per text, and the materials that wear
/// them. Godot compiles each <see cref="Shader"/> object on its own, so two cache keys whose texts
/// agree share one. A material keeps the key it was made for. A live switch moves it onto that key's
/// shader for the other mode, and no text changes (<see cref="Regenerate"/>).
/// Main thread only, but for the warm-up's compiles (<see cref="StartWarm"/>).
/// Process-lifetime in the game, like the caches.
/// </summary>
internal static class ShaderTwins
{
    /// <summary>The family a fade copy's shader reports.</summary>
    internal const string FadeFamily = "fade-twin";

    /// <summary>How many loads in a row a warm list entry may go unworn before it drops out. Each listed
    /// shader holds about 21 MB in Enhanced for the whole process, worn or not.</summary>
    internal const int WarmListIdleLimit = 3;

    // The one shader per text, and its family.
    private static readonly Dictionary<string, Shader> ByText = new(StringComparer.Ordinal);
    private static readonly ConditionalWeakTable<Shader, StrongBox<bool>> OpacityReaders = new();
    private static readonly Dictionary<Shader, string> FamilyByShader = new(ReferenceEqualityComparer.Instance);
    private static readonly List<ModeShader> All = new();

    // Every material a cache shader was handed to, with its key, whether it wears the fade copy,
    // and its test world (BuildingWorld). Held until a later session finds nothing else holds it
    // (ReleaseUnused), or until the harness destroys its world (Untrack).
    // ⚠ Hold the wrapper; never a WeakReference or an instance id. Godot remakes a material's C#
    // wrapper while the material lives. A weak one loses materials still drawing, and a wrapper
    // remade from an id can release its material twice at exit.
    private static readonly Dictionary<ShaderMaterial, (ModeShader Twins, bool Fade, object? World)> Tracked =
        new(ReferenceEqualityComparer.Instance);

    // The one-faced keys FaceCopy made, by the two-sided key and whether it is the back.
    private static readonly Dictionary<(ModeShader Twins, bool Back), ModeShader> Faces = new();

    // Each shader RetextInPlace rewrote, worn by a material of its own until two frames have drawn.
    // ⚠ Keep a rewritten shader pinned until then. Godot recompiles new text only on a wearer's
    // material update, and the first TAA frame's advanced-variant build (ShaderRD::enable_group)
    // clears that pending recompile. An unworn shader would keep its old code for good.
    private static readonly List<ShaderMaterial> Pins = new();

    // Texts handed out since a load wrote the list, with their family, Original's then Enhanced's. An
    // explosion's fade twin is made mid-flight and worn by no material when the next load writes, so
    // without this it is never listed.
    private static readonly Dictionary<string, string>[] Late = { new(StringComparer.Ordinal), new(StringComparer.Ordinal) };

    // The mode the tracked materials last followed, null before the first.
    private static bool? _textEnhanced;

    // Engine.GetFramesDrawn when the last pin went on.
    private static int _pinnedAt;

    // The warm lists' file (null when this process keeps none) and the lists as last read or written.
    // Then the first load's warm-up thread, and the flag that stops it at quit.
    private static string? _warmListPath;
    private static WarmLists _warmLists = new();
    private static Task? _warm;
    private static volatile bool _stopWarm;

    private static bool _listWritten;

    /// <summary>Gets or sets a value indicating whether an Enhanced frame has drawn in this process.
    /// That is when Godot builds the advanced shader variants its passes need.</summary>
    public static bool EnhancedDrawn { get; set; }

    /// <summary>Gets or sets the test world being built, which each material first tracked meanwhile
    /// belongs to, with every copy and fade copy of it. Null outside a test harness's world build.</summary>
    public static object? BuildingWorld { get; set; }

    /// <summary>Gets how many shaders have been made in this process, one per text.</summary>
    public static int Made { get; private set; }

    /// <summary>Gets how many shaders the cache holds now, which <see cref="ReleaseUnworn"/> lowers.
    /// For an instrument.</summary>
    public static int Live => ByText.Count;

    /// <summary>Gets how many materials follow a key. For an instrument.</summary>
    public static int TrackedCount => Tracked.Count;

    /// <summary>Gets how many times a text was asked for again and found made, each a compile saved.</summary>
    public static int Reused { get; private set; }

    /// <summary>Gets how many shaders had their text rewritten in this process, each one Godot
    /// compiles again. Only a first switch to Enhanced before one has drawn does it.</summary>
    public static int TextRewrites { get; private set; }

    /// <summary>Gets whether every key has its other mode's shader.</summary>
    public static bool OtherModeWarm => All.All(t => t.WarmFor(!GraphicsMode.Enhanced));

    /// <summary>A key's twins, for a cache whose text reads <see cref="GraphicsMode.Enhanced"/>.
    /// <paramref name="label"/> names the key for an instrument.</summary>
    public static ModeShader Make(Func<string> code, string family, string label)
    {
        EnsureCurrent();
        var twins = new ModeShader(code, family, label);
        All.Add(twins);
        return twins;
    }

    /// <summary>Puts <paramref name="twins"/>' standing shader, or its fade copy, on
    /// <paramref name="material"/> and keeps the material on that key across a switch. Every
    /// material a cache shader goes on passes here, and so does one moved to another key.</summary>
    public static ShaderMaterial Follow(ShaderMaterial material, ModeShader twins, bool fade = false) =>
        Follow(material, twins, fade, Tracked.TryGetValue(material, out var known) ? known.World : BuildingWorld);

    /// <summary>A copy of <paramref name="source"/> that follows the same key, for a caller that
    /// needs its own material (the cockpit gauges' cells).</summary>
    public static ShaderMaterial Copy(ShaderMaterial source)
    {
        var copy = (ShaderMaterial)source.Duplicate();
        SceneBuilder.FollowSlabAs(source, copy);
        if (Tracked.TryGetValue(source, out var follow))
            Tracked[copy] = follow;
        return copy;
    }

    /// <summary>Whether <paramref name="material"/> follows a key and draws both faces of its surface.</summary>
    public static bool IsTwoSided(ShaderMaterial material) =>
        Tracked.TryGetValue(material, out var follow) && follow.Twins.Current.Code.Contains("cull_disabled", StringComparison.Ordinal);

    /// <summary>A copy of a two-sided <paramref name="source"/> that draws one face alone, its
    /// <paramref name="back"/> or its front, shaded as the pair shades it. It follows a key of its own.</summary>
    public static ShaderMaterial FaceCopy(ShaderMaterial source, bool back)
    {
        var copy = Copy(source);
        var follow = Tracked[source];
        if (!Faces.TryGetValue((follow.Twins, back), out var face))
        {
            // The models show the side Godot culls as a back face (docs/formats/gotchas.md).
            string cull = back ? "cull_back" : "cull_front";
            Faces[(follow.Twins, back)] = face = Make(
                () => follow.Twins.TextFor(GraphicsMode.Enhanced).Replace("cull_disabled", cull, StringComparison.Ordinal),
                follow.Twins.Family, $"{follow.Twins.Label} {cull}");
        }

        return Follow(copy, face, fade: false, follow.World);
    }

    /// <summary>A translucent copy of <paramref name="source"/> for one instance's fade, its shader
    /// the fade copy of the key it wears. Null when the text has no <c>ALPHA</c> path to take the
    /// line. A material no cache made gets a fade shader of its own text, which no switch moves.
    /// ⚠ Install it per instance, never into the shared caches: ALPHA moves it to the transparent
    /// pass.</summary>
    public static ShaderMaterial? FadeCopy(ShaderMaterial source)
    {
        if (source.Shader is not { } shader || FadeCode(shader.Code) is not { } code)
            return null;
        var copy = (ShaderMaterial)source.Duplicate();
        SceneBuilder.FollowSlabAs(source, copy);
        if (Tracked.TryGetValue(source, out var follow) && !follow.Fade)
            return Follow(copy, follow.Twins, fade: true, follow.World);
        copy.Shader = Pooled(code, FadeFamily);
        return copy;
    }

    /// <summary>Moves every tracked material onto its key's shader for the current
    /// <see cref="GraphicsMode.Enhanced"/>, making a shader not made yet. No shader's text changes,
    /// so nothing Godot compiled is thrown away. The exception is a first switch to Enhanced before
    /// an Enhanced frame has drawn, which rewrites in place (<see cref="EnhancedDrawn"/>). It pins
    /// each rewritten shader until Godot has recompiled it.</summary>
    public static RegenerateStats Regenerate()
    {
        _textEnhanced = GraphicsMode.Enhanced;
        ReleasePins();
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        int made = Made;
        int retexted = 0;
        // ⚠ Until an Enhanced frame has drawn, Godot has not built the advanced variants its passes
        // need, and building them later covers every live shader. A second twin here would double
        // that, so the one live shader takes the Enhanced text instead.
        if (GraphicsMode.Enhanced && !EnhancedDrawn)
            retexted = RetextInPlace(true);
        var dead = Tracked.Keys.Where(m => !GodotObject.IsInstanceValid(m)).ToList();
        foreach (var material in dead)
            Tracked.Remove(material);
        int moved = 0;
        foreach (var (material, follow) in Tracked)
        {
            var target = follow.Fade ? follow.Twins.FadeFor(GraphicsMode.Enhanced) : follow.Twins.Current;
            if (ReferenceEquals(material.Shader, target))
                continue;
            material.Shader = target;
            moved++;
        }
        return new RegenerateStats(All.Count, Tracked.Count, moved, Made - made, retexted,
            System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds);
    }

    /// <summary>Moves the tracked materials when the mode moved since they last followed. Every cache
    /// getter calls it first, so no cache hands out the other mode's shader.</summary>
    public static void EnsureCurrent()
    {
        if (_textEnhanced != GraphicsMode.Enhanced)
            Regenerate();
    }

    /// <summary>Makes every key's other-mode shader and has Godot compile it now, so a later switch
    /// finds it compiled. <paramref name="budgetMs"/> bounds one call. Returns how many keys it
    /// warmed.</summary>
    public static int WarmOtherMode(double budgetMs = double.PositiveInfinity)
    {
        bool other = !GraphicsMode.Enhanced;
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        int warmed = 0;
        foreach (var twins in All)
        {
            if (twins.WarmFor(other))
                continue;
            // Asking for the RID has Godot create the shader and start its compile now. A key worn
            // as a fade copy (a splash) needs the other mode's fade copy too.
            twins.For(other).GetRid();
            if (twins.HasFade(!other))
                twins.FadeFor(other).GetRid();
            warmed++;
            if (System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds >= budgetMs)
                break;
        }
        return warmed;
    }

    /// <summary>Drops every tracked material nothing but this table holds any more. A new session
    /// calls it before it builds, when the last one's world is gone. A standing test world's materials
    /// stay, since its unworn fade copies are held only from C#. ⚠ Never during a build or a
    /// switch: a builder makes its materials before it puts them on meshes.</summary>
    public static void ReleaseUnused()
    {
        var unused = Tracked.Where(kv => !GodotObject.IsInstanceValid(kv.Key)
            || (kv.Value.World == null && kv.Key.GetReferenceCount() <= 1)).Select(kv => kv.Key).ToList();
        foreach (var material in unused)
            Tracked.Remove(material);
        ReleasePins();
    }

    /// <summary>Drops every shader no material wears, and the collector then frees its variants. A key
    /// whose shader went makes it again on next use. Returns how many went. ⚠ Tests and probes only:
    /// the game keeps every shader to spare a compile, and so does the harness between suites, for
    /// wall time. The other mode's warmed twins go too. Safe with compiles still queued, since Godot's
    /// free of a drawn shader waits for them (analysis/shard-memory/FINDINGS.md).</summary>
    public static int ReleaseUnworn()
    {
        // A build holds a shader before any material wears it, so it would read as unworn.
        if (BuildingWorld != null)
            return 0;
        var unworn = ByText.Where(kv => Unworn(kv.Value)).ToList();
        if (unworn.Count == 0)
            return 0;
        var gone = new HashSet<Shader>(unworn.Select(kv => kv.Value), ReferenceEqualityComparer.Instance);
        foreach (var twins in All)
            twins.Drop(gone);
        foreach (var (text, shader) in unworn)
        {
            ByText.Remove(text);
            FamilyByShader.Remove(shader);
        }
        return unworn.Count;
    }

    /// <summary>Stops tracking every material of <paramref name="world"/>, for a test harness that
    /// has destroyed it. ⚠ Only once the world is gone: an untracked material no switch moves.</summary>
    public static void Untrack(object world)
    {
        var gone = Tracked.Where(kv => ReferenceEquals(kv.Value.World, world)).Select(kv => kv.Key).ToList();
        foreach (var material in gone)
            Tracked.Remove(material);
    }

    /// <summary>Whether some key holds <paramref name="shader"/>. For a suite.</summary>
    public static bool IsKeyShader(Shader? shader) => shader != null && All.Any(t => t.Slots().Contains(shader));

    /// <summary>Whether a rewritten <paramref name="shader"/> is still worn by its pin. For a suite.</summary>
    public static bool IsPinned(Shader shader) => Pins.Any(p => ReferenceEquals(p.Shader, shader));

    /// <summary>Whether <paramref name="material"/> follows a key. For a suite.</summary>
    public static bool IsTracked(ShaderMaterial material) => Tracked.ContainsKey(material);

    /// <summary>Whether <paramref name="material"/> follows a key and wears a shader other than that
    /// key's for the standing mode. For a suite.</summary>
    public static bool IsStale(ShaderMaterial material) =>
        Tracked.TryGetValue(material, out var follow) && !ReferenceEquals(material.Shader,
            follow.Fade ? follow.Twins.FadeFor(GraphicsMode.Enhanced) : follow.Twins.Current);

    /// <summary>Which family made a shader, or null for one no cache made. For an instrument.</summary>
    public static string? FamilyOf(Shader? shader) =>
        shader != null && FamilyByShader.TryGetValue(shader, out var family) ? family : null;

    /// <summary>Every shader made, with its family, for an instrument.</summary>
    public static IEnumerable<(Shader Shader, string Family)> Registered() =>
        FamilyByShader.Select(kv => (kv.Key, kv.Value));

    /// <summary>Keys whose standing-mode texts agree, by family, for an instrument: how many keys
    /// share a shader with another key.</summary>
    public static string SharedCensus()
    {
        bool enhanced = GraphicsMode.Enhanced;
        var groups = All.Where(t => t.Has(enhanced)).GroupBy(t => t.Peek(enhanced)!, ReferenceEqualityComparer.Instance)
            .Where(g => g.Count() > 1).ToList();
        var byFamily = groups.GroupBy(g => g.First().Family).Select(f => $"{f.Key}:{f.Sum(g => g.Count() - 1)}");
        var examples = groups.Take(4).Select(g => string.Join("=", g.Select(t => t.Label)));
        return $"keys={All.Count} sharing=[{string.Join(" ", byFamily)}] e.g.=[{string.Join(" ", examples)}]";
    }

    /// <summary>The labels of <paramref name="family"/>'s keys some live material follows, for an
    /// instrument: which key bits a chapter's drawn shaders differ in.</summary>
    public static IEnumerable<string> WornKeys(string family) =>
        Tracked.Where(kv => kv.Value.Twins.Family == family && GodotObject.IsInstanceValid(kv.Key))
            .Select(kv => kv.Value.Twins.Label).Distinct().OrderBy(l => l, StringComparer.Ordinal);

    /// <summary>Reads the warm lists at <paramref name="path"/> at launch, compiling nothing yet
    /// (<see cref="StartWarm"/>). Returns how many entries the standing mode's holds. A null path keeps
    /// no list.</summary>
    public static int LoadWarmList(string? path)
    {
        _warmListPath = path;
        if (path == null || !File.Exists(path))
            return 0;
        try
        {
            _warmLists = JsonSerializer.Deserialize<WarmLists>(File.ReadAllText(path)) ?? new();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            Log.Warn("world", $"shader warm list {path} unreadable, starting a new one: {e.Message}");
            return 0;
        }
        return _warmLists.For(GraphicsMode.Enhanced).Count;
    }

    /// <summary>Compiles the standing mode's listed shaders on one background thread, beside the first
    /// load's build, which <see cref="WaitWarm"/>s for it. Once per process; returns how many it queued.
    /// ⚠ Never while a menu stands. Each compile holds a lock the render thread's frame waits on.
    /// ⚠ Keep it one thread. Godot creates one shader at a time whatever the caller count, and
    /// parallel callers held the main thread's own server calls up for longer.</summary>
    public static int StartWarm()
    {
        var list = _warmLists.For(GraphicsMode.Enhanced);
        if (_warm != null || list.Count == 0)
            return 0;
        var shaders = list.Where(e => !ByText.ContainsKey(e.Text)).Select(e => Pooled(e.Text, e.Family)).ToList();
        long start = Stopwatch.GetTimestamp();
        _warm = Task.Factory.StartNew(() =>
        {
            int done = 0;
            foreach (var shader in shaders.TakeWhile(_ => !_stopWarm))
            {
                shader.GetRid();
                done++;
            }
            Log.Info("world", $"shader warm-up: {done} of {shaders.Count} listed shader(s) compiled in {Stopwatch.GetElapsedTime(start).TotalMilliseconds:0} ms");
        }, TaskCreationOptions.LongRunning);
        return shaders.Count;
    }

    /// <summary>Waits for the warm-up <see cref="StartWarm"/> began, as the load ends, so no compile
    /// is left to stall the mission's first frames. Returns the milliseconds waited.</summary>
    public static double WaitWarm()
    {
        if (_warm is not { IsCompleted: false } warm)
            return 0;
        long start = Stopwatch.GetTimestamp();
        // In slices, so the load screen or a command-line build's window check keeps running through a long wait.
        while (!warm.Wait(TimeSpan.FromSeconds(LoadProgress.PumpSeconds)))
            LoadProgress.Tick();
        return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    /// <summary>Stops the warm-up after the compile in hand. ⚠ Call it before the engine tears
    /// down: a compile still running would reach a freed server.</summary>
    public static void StopWarm()
    {
        _stopWarm = true;
        _warm?.Wait();
    }

    /// <summary>Writes the standing mode's warm list back, as a load finishes. Every text a material
    /// wears, or that was handed out since the last write, comes first, in the order made. The list's
    /// other entries follow one load older, and one unworn for <see cref="WarmListIdleLimit"/> loads
    /// drops out. The other mode's list does not age.</summary>
    public static void SaveWarmList()
    {
        if (_warmListPath == null)
            return;
        bool enhanced = GraphicsMode.Enhanced;
        var late = Late[enhanced ? 1 : 0];
        _warmLists = _warmLists.With(enhanced, Aged(_warmLists.For(enhanced), ByText.Where(kv => !Unworn(kv.Value) || late.ContainsKey(kv.Key)).Select(kv => kv.Key).ToList()));
        late.Clear();
        _listWritten = true;
        WriteWarmList();
    }

    /// <summary>Lists the texts handed out since the last load wrote the list, at quit, without aging
    /// the rest: a load ages it.</summary>
    public static void SaveLateWarmList()
    {
        if (_warmListPath == null || Late.All(l => l.Count == 0))
            return;
        foreach (bool enhanced in new[] { false, true })
        {
            _warmLists = _warmLists.With(enhanced, Touched(_warmLists.For(enhanced), Late[enhanced ? 1 : 0]));
            Late[enhanced ? 1 : 0].Clear();
        }

        WriteWarmList();
    }

    /// <summary>The warm list with <paramref name="touched"/>'s texts first at idle 0, keeping a listed
    /// text's family, and the other entries as they were.</summary>
    internal static List<WarmEntry> Touched(IReadOnlyList<WarmEntry> list, IReadOnlyDictionary<string, string> touched)
    {
        var known = list.ToDictionary(e => e.Text, e => e.Family, StringComparer.Ordinal);
        return touched.Select(kv => new WarmEntry(known.TryGetValue(kv.Key, out var f) ? f : kv.Value, kv.Key, 0))
            .Concat(list.Where(e => !touched.ContainsKey(e.Text)))
            .ToList();
    }

    /// <summary>The warm list after a load that wore <paramref name="worn"/>, those first in the order
    /// made. Then <paramref name="list"/>'s others one load older, any past the limit dropped. A worn
    /// text the list lacks takes the family its shader was made under.</summary>
    internal static List<WarmEntry> Aged(IReadOnlyList<WarmEntry> list, IReadOnlyList<string> worn)
    {
        var wornSet = worn.ToHashSet(StringComparer.Ordinal);
        var known = list.ToDictionary(e => e.Text, e => e.Family, StringComparer.Ordinal);
        return worn.Select(t => new WarmEntry(known.TryGetValue(t, out var f) ? f : FamilyByShader[ByText[t]], t, 0))
            .Concat(list.Where(e => !wornSet.Contains(e.Text) && e.Idle < WarmListIdleLimit).Select(e => e with { Idle = e.Idle + 1 }))
            .ToList();
    }

    /// <summary>The one shader with this text, made on first use. For a key's twins, and for a
    /// shader whose text no mode moves, which a caller would otherwise make once per instance.
    /// The text is for the mode <paramref name="enhanced"/> names, by default the standing one.</summary>
    internal static Shader Pooled(string text, string family, bool? enhanced = null)
    {
        ShaderCensus.Note(text);
        if (_listWritten)
            Late[enhanced ?? GraphicsMode.Enhanced ? 1 : 0].TryAdd(text, family);
        if (ByText.TryGetValue(text, out var known))
        {
            Reused++;
            return known;
        }
        var shader = new Shader { Code = text };
        ByText[text] = shader;
        FamilyByShader[shader] = family;
        Made++;
        return shader;
    }

    /// <summary>Gives a live <paramref name="shader"/> new <paramref name="text"/>. ⚠ Never assign
    /// <c>Code</c> of a shader that has drawn. Godot marks its version dirty before it waits for the
    /// pipeline compiles still queued. Each such compile then rebuilds the version on a worker thread,
    /// whose free_rid calls fail. An empty text in between, of no shader type, deletes the shader's
    /// data, which waits for those compiles first. The object, its wearers and their parameters stay.</summary>
    internal static void Rewrite(Shader shader, string text)
    {
        ShaderCensus.Note(text);
        shader.Code = "";
        shader.Code = text;
        OpacityReaders.Remove(shader);
    }

    /// <summary>Whether a shader's text multiplies its alpha by the instance opacity. Remembered per shader until
    /// <see cref="Rewrite"/>, since reading <c>Code</c> copies the whole text out of the engine.</summary>
    internal static bool ReadsOpacity(Shader shader) => OpacityReaders.GetValue(shader,
        s => new StrongBox<bool>(s.Code.Contains(ShaderText.OpacityTerm, StringComparison.Ordinal))).Value;

    // A fade copy's text off its source's: the source with an ALPHA line before fragment()'s closing
    // brace. That brace is the last one unless a light() follows, as on the terrain shadow's arms.
    // Null when the code cannot take it (no csky_opacity preamble, or no col local).
    internal static string? FadeCode(string code)
    {
        if (!code.Contains(ShaderText.InstanceUniformsInclude, StringComparison.Ordinal)
            || !code.Contains("vec4 col = ", StringComparison.Ordinal))
            return null;
        int light = code.IndexOf("\nvoid light()", StringComparison.Ordinal);
        int close = light < 0 ? code.LastIndexOf('}') : code.LastIndexOf('}', light);
        // ⚠ Never write ALPHA behind a covered cut. Its edge goes on over the constant the cut leaves there.
        int cut = code.IndexOf(CutoutCoverage.CutStart, StringComparison.Ordinal);
        if (cut >= 0)
            close = cut;
        if (close < 0)
            return null;
        // A blended source's veil multiplies the ALPHA written last, so it follows this line too.
        string veil = code.Contains("uniform bool over_slab", StringComparison.Ordinal) ? ShaderText.SlabVeilLine + "\n" : string.Empty;
        if (code.Contains(ShaderText.SlabFogLine, StringComparison.Ordinal))
            veil += ShaderText.SlabFogLine + "\n";
        return code[..close] + $"    ALPHA = col.a{ShaderText.OpacityTerm};\n" + veil + code[close..];
    }

    // Gives each other-mode shader that only keys lacking this mode hold the first such key's text
    // in place. Every further text among them is made or found. Returns how many it rewrote.
    // ⚠ Never rewrite a shader another key holds in another slot; its text must not move.
    private static int RetextInPlace(bool enhanced)
    {
        var holders = new Dictionary<Shader, int>(ReferenceEqualityComparer.Instance);
        foreach (var twins in All)
        {
            foreach (var shader in twins.Slots())
            {
                if (shader != null)
                    holders[shader] = holders.GetValueOrDefault(shader) + 1;
            }
        }
        var groups = All.Where(t => !t.Has(enhanced) && t.Has(!enhanced))
            .GroupBy(t => t.Peek(!enhanced)!, ReferenceEqualityComparer.Instance);
        int rewrote = 0;
        foreach (var group in groups)
        {
            var from = (Shader)group.Key!;
            bool free = holders[from] == group.Count();
            bool rewritten = false;
            foreach (var twins in group)
            {
                string text = twins.TextFor(enhanced);
                if (free && !rewritten && !ByText.ContainsKey(text))
                {
                    ByText.Remove(from.Code);
                    Rewrite(from, text);
                    ByText[text] = from;
                    Pin(from);
                    TextRewrites++;
                    rewrote++;
                    rewritten = true;
                    twins.Set(enhanced, from);
                }
                else
                {
                    twins.Set(enhanced, Pooled(text, twins.Family, enhanced));
                }
            }
            // The other mode's shader now carries this mode's text, so no key keeps it there.
            if (rewritten)
            {
                foreach (var twins in group)
                    twins.Forget(!enhanced);
            }
        }
        return rewrote;
    }

    private static void WriteWarmList()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_warmListPath)!);
            File.WriteAllText(_warmListPath, JsonSerializer.Serialize(_warmLists));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn("world", $"shader warm list {_warmListPath} not written: {e.Message}");
        }
    }

    // No material wears it: the cache's own wrapper holds its one reference.
    private static bool Unworn(Shader shader) => shader.GetReferenceCount() <= 1;

    private static ShaderMaterial Follow(ShaderMaterial material, ModeShader twins, bool fade, object? world)
    {
        material.Shader = fade ? twins.FadeFor(GraphicsMode.Enhanced) : twins.Current;
        Tracked[material] = (twins, fade, world);
        return material;
    }

    // Puts a rewritten shader on a material of its own. Asking for the RID makes the server material,
    // whose queued update recompiles the shader before the next frame draws a viewport.
    private static void Pin(Shader shader)
    {
        var pin = new ShaderMaterial { Shader = shader };
        pin.GetRid();
        Pins.Add(pin);
        _pinnedAt = Engine.GetFramesDrawn();
    }

    // Drops the pins once two frames have drawn since the last went on. The first draw carries the
    // update that recompiles them, and the second is margin, so no free reaches the render thread first.
    private static void ReleasePins()
    {
        if (Pins.Count == 0 || Engine.GetFramesDrawn() < _pinnedAt + 2)
            return;
        foreach (var pin in Pins)
            pin.Dispose();
        Pins.Clear();
    }

    /// <summary>What one <see cref="Regenerate"/> did. It names the keys, the tracked materials and
    /// how many moved, the shaders made, the shaders rewritten and the wall time.</summary>
    internal readonly record struct RegenerateStats(int Entries, int Tracked, int Moved, int TwinsMade, int Retexted, double Ms);

    /// <summary>One warm list entry: a shader text, its family, and how many loads in a row have not
    /// worn it.</summary>
    internal sealed record WarmEntry(string Family, string Text, int Idle);

    /// <summary>The warm list file: one list per graphics mode, since the two modes' texts differ.</summary>
    internal sealed record WarmLists
    {
        /// <summary>Gets what loads in Original wear.</summary>
        public IReadOnlyList<WarmEntry> Original { get; init; } = Array.Empty<WarmEntry>();

        /// <summary>Gets what loads in Enhanced wear.</summary>
        public IReadOnlyList<WarmEntry> Enhanced { get; init; } = Array.Empty<WarmEntry>();

        /// <summary>The mode's list.</summary>
        public IReadOnlyList<WarmEntry> For(bool enhanced) => enhanced ? Enhanced : Original;

        /// <summary>These lists with <paramref name="list"/> as the mode's.</summary>
        public WarmLists With(bool enhanced, IReadOnlyList<WarmEntry> list) => enhanced ? this with { Enhanced = list } : this with { Original = list };
    }
}

/// <summary>
/// One generated shader per graphics mode for one cache key, made on first use. The text is a pure
/// function of the key and <see cref="GraphicsMode.Enhanced"/>, written under the mode it is for.
/// Two keys whose texts agree in a mode share one <see cref="Shader"/> there (<see cref="ShaderTwins"/>).
/// </summary>
internal sealed class ModeShader
{
    private readonly Func<string> _code;
    private Shader? _original;
    private Shader? _enhanced;
    private Shader? _fadeOriginal;
    private Shader? _fadeEnhanced;

    internal ModeShader(Func<string> code, string family, string label)
    {
        _code = code;
        Family = family;
        Label = label;
    }

    /// <summary>Gets the cache family that made it, for an instrument.</summary>
    public string Family { get; }

    /// <summary>Gets the cache key it stands for, for an instrument.</summary>
    public string Label { get; }

    /// <summary>Gets the standing mode's shader.</summary>
    public Shader Current => For(GraphicsMode.Enhanced);

    /// <summary>Whether the mode's shader is made yet.</summary>
    public bool Has(bool enhanced) => Peek(enhanced) != null;

    /// <summary>Whether the mode's fade copy is made yet.</summary>
    public bool HasFade(bool enhanced) => (enhanced ? _fadeEnhanced : _fadeOriginal) != null;

    /// <summary>Whether a switch to <paramref name="enhanced"/> would make nothing: its shader is
    /// made, and so is its fade copy wherever the other mode's fade copy is.</summary>
    public bool WarmFor(bool enhanced) => Has(enhanced) && (HasFade(enhanced) || !HasFade(!enhanced));

    /// <summary>The mode's shader, made on first use.</summary>
    public Shader For(bool enhanced) => Peek(enhanced) ?? Set(enhanced, ShaderTwins.Pooled(TextFor(enhanced), Family, enhanced));

    /// <summary>The translucent copy of the mode's shader, its appended <c>ALPHA</c> line driving a
    /// runtime fade. A text with no ALPHA path keeps its piece opaque, so a fade across a switch shows
    /// it whole rather than in the other mode.</summary>
    public Shader FadeFor(bool enhanced)
    {
        if ((enhanced ? _fadeEnhanced : _fadeOriginal) is { } known)
            return known;
        string source = For(enhanced).Code;
        var fade = ShaderTwins.Pooled(ShaderTwins.FadeCode(source) ?? source, ShaderTwins.FadeFamily, enhanced);
        if (enhanced)
            _fadeEnhanced = fade;
        else
            _fadeOriginal = fade;
        return fade;
    }

    internal Shader? Peek(bool enhanced) => enhanced ? _enhanced : _original;

    internal Shader Set(bool enhanced, Shader shader)
    {
        if (enhanced)
            _enhanced = shader;
        else
            _original = shader;
        return shader;
    }

    internal void Forget(bool enhanced)
    {
        if (enhanced)
            _enhanced = null;
        else
            _original = null;
    }

    // Forgets each slot holding one of gone, which its next use makes again.
    internal void Drop(HashSet<Shader> gone)
    {
        Shader? Keep(Shader? slot) => slot != null && gone.Contains(slot) ? null : slot;
        _original = Keep(_original);
        _enhanced = Keep(_enhanced);
        _fadeOriginal = Keep(_fadeOriginal);
        _fadeEnhanced = Keep(_fadeEnhanced);
    }

    // Every shader it holds: each mode's, then each mode's fade copy.
    internal IEnumerable<Shader?> Slots() => new[] { _original, _enhanced, _fadeOriginal, _fadeEnhanced };

    // The text under the mode it is for, the flag put back after.
    internal string TextFor(bool enhanced)
    {
        bool standing = GraphicsMode.Enhanced;
        GraphicsMode.Set(enhanced);
        try
        {
            return _code();
        }
        finally
        {
            GraphicsMode.Set(standing);
        }
    }
}
