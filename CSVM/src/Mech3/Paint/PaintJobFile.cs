using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using CSVM.Mech3.Files;
using CSVM.Utils;

namespace CSVM.Mech3.Paint;

/// <summary>
/// Reads and writes a <see cref="PaintJob"/> as a folder or one zip: <c>job.json</c> beside
/// <c>images/&lt;sha-256&gt;.png</c>. Every file is untrusted: fields, PNG headers and totals are checked
/// before a pixel is decoded. A job that fails is refused whole with a reason.
/// No path comes out of a file: a picture is named by its content, so <see cref="HashOf"/> covers the
/// pictures without reading them. Engine-free. Format: docs/formats/paint-jobs.md.
/// </summary>
public static class PaintJobFile
{
    /// <summary>The job's description, at its top (or under a zip's one top folder).</summary>
    public const string DefinitionFile = "job.json";

    /// <summary>The longest side of a finished skin or a picture, in texels.</summary>
    public const int MaxSide = 4096;

    /// <summary>The most texels one plane's pictures may hold together, and separately the most its finished
    /// skins and surface copies may.</summary>
    public const int MaxPlaneTexels = 64 * 1024 * 1024;

    /// <summary>The largest <c>job.json</c> read, in bytes, which also bounds every count in it.</summary>
    public const int MaxDefinitionBytes = 1024 * 1024;

    /// <summary>The most files a zip may list.</summary>
    public const int MaxZipEntries = 4096;

    /// <summary>The most factions a job may repaint.</summary>
    public const int MaxFactions = 64;

    private const int Format = 1;
    private const int MaxText = 64;
    private const int PngHeaderBytes = 33;
    private const string ImageFolder = "images";

    // What Godot's importer passes over, after the name of a picture in the game's own data.
    private const string ShippedEnding = ".bin";

    private static readonly string[] LayerNames = { "zones", "erase", "paint", "shading" };

    /// <summary>The first <paramref name="most"/> bytes of the file <paramref name="name"/> inside a job, or null when there is none.</summary>
    public delegate byte[]? Opener(string name, int most);

    /// <summary>The job in the folder or zip at <paramref name="path"/>. Throws
    /// <see cref="InvalidDataException"/> with the reason for a job that breaks a rule, and an
    /// <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> for one that does not read.</summary>
    public static PaintJob Load(string path)
    {
        if (!Directory.Exists(path))
        {
            return ReadZip(() => ZipFile.OpenRead(path));
        }

        byte[]? Open(string name, int most)
        {
            string file = Path.Combine(path, name);
            if (!File.Exists(file))
            {
                return null;
            }

            using var stream = File.OpenRead(file);
            return UpTo(stream, most);
        }

        return new Reader(Open, Open).Read();
    }

    /// <summary>The job in a zip held in memory, checked as <see cref="Load"/> checks one on disk, with at most
    /// <paramref name="maxTexels"/> where <see cref="MaxPlaneTexels"/> is the limit there.</summary>
    public static PaintJob FromZip(byte[] zip, int maxTexels = MaxPlaneTexels) =>
        ReadZip(() => new ZipArchive(new MemoryStream(zip, writable: false)), maxTexels);

    /// <summary>A job of the game's own data, checked as <see cref="Load"/> checks one. <paramref name="open"/> reads its files,
    /// whose pictures end in <c>.png.bin</c>.</summary>
    public static PaintJob Shipped(Opener open)
    {
        byte[]? Open(string name, int most) => open(name == DefinitionFile ? name : name + ShippedEnding, most);
        return new Reader(Open, Open).Read();
    }

    /// <summary>The job as the game ships it, which is what a plane shows. The factions it repaints stay behind, and so do its
    /// items' source pictures and own fields.</summary>
    public static PaintJob ToShip(PaintJob job)
    {
        var shipped = new PaintJob { Name = job.Name, Colors = job.Colors, Decals = job.Decals, Scale = job.Scale };
        foreach (var (node, plane) in job.Planes)
        {
            shipped.Planes.Add(node, Finished(plane));
        }

        return shipped;
    }

    /// <summary>The one plane of <paramref name="job"/> as another machine may have it: what a rebuild of its skins
    /// reads. The job's name, colours, decals and factions stay behind, and so do its items' source pictures and own fields.</summary>
    public static PaintJob Flown(PaintJob job, string plane)
    {
        var flown = new PaintJob { Name = "flown", Scale = job.Scale };
        flown.Planes.Add(plane, Finished(job.Planes[plane]));
        return flown;
    }

    /// <summary>Writes the job to <paramref name="path"/>, a zip when it ends in <c>.zip</c> and else a folder.
    /// A failure at any point leaves the version before it whole. A job <see cref="Load"/> would refuse throws
    /// <see cref="InvalidDataException"/> before anything is written.</summary>
    public static void Save(PaintJob job, string path)
    {
        if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            byte[] zip = ToZip(job);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            AtomicFile.WriteAllBytes(path, zip);
            return;
        }

        SaveFolder(Pack(job), path);
    }

    /// <summary>Writes the job <see cref="Shipped"/> reads from the folder <paramref name="path"/>, as <see cref="Save"/> writes one.</summary>
    public static void SaveShipped(PaintJob job, string path) => SaveFolder(ShippedFiles(job), path);

    /// <summary>Every file <see cref="SaveShipped"/> writes, by its name in the folder.</summary>
    public static Dictionary<string, byte[]> ShippedFiles(PaintJob job) =>
        Pack(job).ToDictionary(f => f.Key == DefinitionFile ? f.Key : f.Key + ShippedEnding, f => f.Value, StringComparer.Ordinal);

    /// <summary>The job as the bytes of one zip, under the rules of <see cref="Save"/>.</summary>
    public static byte[] ToZip(PaintJob job)
    {
        using var bytes = new MemoryStream();
        using (var zip = new ZipArchive(bytes, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in Pack(job))
            {
                // A PNG is deflated already.
                var level = name == DefinitionFile ? CompressionLevel.Optimal : CompressionLevel.NoCompression;
                using var entry = zip.CreateEntry(name, level).Open();
                entry.Write(content);
            }
        }

        return bytes.ToArray();
    }

    /// <summary>SHA-256, lower-case hex, over everything that decides how <paramref name="plane"/> looks in this
    /// job: the scale, its base, its layers and its items. The pictures count through their names. A folder and a zip of
    /// one job hash alike. The job's name, colours, decals and other planes do not count.</summary>
    public static string HashOf(PaintJob job, string plane)
    {
        byte[] text = Json(w =>
        {
            w.WriteNumber("format", Format);
            w.WriteNumber("scale", job.Scale);
            WritePlane(w, plane.ToLowerInvariant(), job.Planes[plane]);
        });
        return Convert.ToHexString(SHA256.HashData(text)).ToLowerInvariant();
    }

    /// <summary>Whether <paramref name="name"/> can name a surface or an item kind: 1 to 64 lower-case ASCII
    /// letters, digits, underscores and hyphens.</summary>
    public static bool IsSurfaceName(string name) =>
        name.Length is > 0 and <= MaxText && name.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_' or '-');

    /// <summary>Every picture <paramref name="plane"/> names, one named twice also twice.</summary>
    internal static IEnumerable<PaintImage> ImagesOf(PaintJobPlane plane)
    {
        var layers = plane.Skins.Values.SelectMany(s => s.Surfaces.Values.Prepend(s.Layers)).SelectMany(l => l.Values);
        var drawn = plane.Items.SelectMany(i => i.Drawn).Select(d => d.Image);
        return layers.Concat(drawn).Concat(plane.Items.Select(i => i.Image).OfType<PaintImage>());
    }

    private static bool IsFileName(string name) =>
        name.Length == SHA256.HashSizeInBytes * 2 && name.All(c => c is (>= 'a' and <= 'f') or (>= '0' and <= '9'));

    private static PaintJobPlane Finished(PaintJobPlane part)
    {
        var copy = new PaintJobPlane { Base = part.Base, Blank = part.Blank };
        foreach (var (name, skin) in part.Skins)
        {
            copy.Skins.Add(name, skin);
        }

        foreach (var item in part.Items)
        {
            var drawn = new PaintItem { Kind = item.Kind, Layer = item.Layer };
            drawn.Drawn.AddRange(item.Drawn);
            copy.Items.Add(drawn);
        }

        return copy;
    }

    // ⚠ Pictures first, job.json last, the sweep after it: until job.json is replaced, the one on disk
    // still finds every picture it names.
    private static void SaveFolder(Dictionary<string, byte[]> files, string path)
    {
        string images = Path.Combine(path, ImageFolder);
        Directory.CreateDirectory(images);
        foreach (var (name, bytes) in files.Where(f => f.Key != DefinitionFile))
        {
            string file = Path.Combine(path, name);
            if (!File.Exists(file) || !File.ReadAllBytes(file).AsSpan().SequenceEqual(bytes))
            {
                AtomicFile.WriteAllBytes(file, bytes);
            }
        }

        AtomicFile.WriteAllBytes(Path.Combine(path, DefinitionFile), files[DefinitionFile]);
        foreach (string file in Directory.GetFiles(images))
        {
            // Only names this writer gives, so a file of the player's own stays.
            string name = Path.GetFileName(file);
            int end = name.IndexOf(".png", StringComparison.Ordinal);
            if (end > 0 && IsFileName(name[..end]) && name[(end + 4)..] is "" or ".tmp" or ShippedEnding or ShippedEnding + ".tmp" && !files.ContainsKey($"{ImageFolder}/{name}"))
            {
                Discard(file);
            }
        }
    }

    private static string ImagePath(string file) => $"{ImageFolder}/{file}.png";

    private static void Discard(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Info("world", $"[paint] unused picture {file} stays until the next save ({e.Message})");
        }
    }

    private static PaintJob ReadZip(Func<ZipArchive> open, int maxTexels = MaxPlaneTexels)
    {
        using var archive = open();
        string top = TopOf(archive);

        // The pictures are read long after this archive is closed, so each read opens its own.
        byte[]? Later(string name, int most)
        {
            using var again = open();
            return Entry(again, top + name, most);
        }

        return new Reader((name, most) => Entry(archive, top + name, most), Later, maxTexels).Read();
    }

    // A zip written on Windows may name its entries with backslashes.
    private static byte[]? Entry(ZipArchive archive, string name, int most)
    {
        using var stream = archive.Entries.FirstOrDefault(e => e.FullName.Replace('\\', '/') == name)?.Open();
        return stream == null ? null : UpTo(stream, most);
    }

    // The folder job.json sits in: the zip's own top, or its one top folder.
    private static string TopOf(ZipArchive archive)
    {
        if (archive.Entries.Count > MaxZipEntries)
        {
            throw new InvalidDataException($"the zip lists more than {MaxZipEntries} files");
        }

        var tops = new List<string>();
        foreach (var entry in archive.Entries)
        {
            string name = entry.FullName.Replace('\\', '/');
            string[] parts = name.Split('/');
            if (parts[0].Length == 0 || name.Contains(':') || parts.Contains(".."))
            {
                throw new InvalidDataException($"the zip's path {name} leaves the job's folder");
            }

            if (parts[^1] == DefinitionFile && parts.Length <= 2)
            {
                tops.Add(name[..^DefinitionFile.Length]);
            }
        }

        return tops.Contains(string.Empty) ? string.Empty
            : tops.Count == 1 ? tops[0]
            : throw new InvalidDataException(tops.Count == 0 ? $"no {DefinitionFile} at its top" : $"{DefinitionFile} under several top folders");
    }

    // ⚠ Never trust a length the file states: an archive entry inflates to whatever it likes.
    private static byte[] UpTo(Stream stream, int most)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[Math.Min(most, 81920)];
        for (int n; buffer.Length < most && (n = stream.Read(chunk, 0, (int)Math.Min(chunk.Length, most - buffer.Length))) > 0;)
        {
            buffer.Write(chunk, 0, n);
        }

        return buffer.ToArray();
    }

    // No PNG worth reading is larger than its own pixels stored raw, with room for chunks and metadata.
    private static int MaxPngBytes(int width, int height)
    {
        int raw = height * ((width * 4) + 1);
        return raw + (raw / 1000) + 65536;
    }

    // Every file of the job by its name in the folder, read back as a check that it loads.
    private static Dictionary<string, byte[]> Pack(PaintJob job)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal) { [DefinitionFile] = Json(w => WriteJob(w, job), indented: true) };
        foreach (var image in job.Planes.Values.SelectMany(ImagesOf))
        {
            if (!files.ContainsKey(ImagePath(image.File)))
            {
                files[ImagePath(image.File)] = image.Png();
            }
        }

        byte[]? Open(string name, int most) =>
            files.TryGetValue(name, out byte[]? bytes) ? bytes[..Math.Min(bytes.Length, most)] : null;
        new Reader(Open, Open).Read();
        return files;
    }

    private static byte[] Json(Action<Utf8JsonWriter> write, bool indented = false)
    {
        using var bytes = new MemoryStream();
        using (var w = new Utf8JsonWriter(bytes, new JsonWriterOptions { Indented = indented }))
        {
            w.WriteStartObject();
            write(w);
            w.WriteEndObject();
        }

        return bytes.ToArray();
    }

    private static void WriteJob(Utf8JsonWriter w, PaintJob job)
    {
        w.WriteNumber("format", Format);
        w.WriteString("name", job.Name);
        WriteLook(w, job.Colors, job.Decals);
        w.WriteNumber("scale", job.Scale);
        if (job.Factions.Count > 0)
        {
            w.WriteStartObject("factions");
            foreach (var (id, look) in job.Factions)
            {
                w.WriteStartObject(id);
                WriteLook(w, look.Colors, look.Decals);
                w.WriteEndObject();
            }

            w.WriteEndObject();
        }
        w.WriteStartObject("planes");
        foreach (var (name, plane) in job.Planes)
        {
            WritePlane(w, name.ToLowerInvariant(), plane);
        }

        w.WriteEndObject();
    }

    private static void WriteLook(Utf8JsonWriter w, byte[][]? colors, int[]? decals)
    {
        if (colors != null)
        {
            w.WriteStartArray("colors");
            foreach (byte[] color in colors)
            {
                w.WriteStartArray();
                foreach (byte part in color)
                {
                    w.WriteNumberValue(part);
                }

                w.WriteEndArray();
            }

            w.WriteEndArray();
        }

        if (decals != null)
        {
            WriteNumbers(w, "decals", decals);
        }
    }

    // ⚠ HashOf hashes this text. A change here gives every paint job another hash.
    private static void WritePlane(Utf8JsonWriter w, string key, PaintJobPlane plane)
    {
        w.WriteStartObject(key);
        w.WriteString("base", plane.Base.ToUpperInvariant());
        if (plane.Blank)
        {
            w.WriteBoolean("blank", true);
        }

        w.WriteStartObject("skins");
        foreach (var (name, skin) in plane.Skins)
        {
            w.WriteStartObject(name.ToLowerInvariant());
            WriteNumbers(w, "size", skin.Width, skin.Height);
            if (skin.Scale is { } scale)
            {
                w.WriteNumber("scale", scale);
            }

            if (skin.Layout is { } layout)
            {
                WriteNumbers(w, "layout", layout.Numbers.ToArray());
            }

            WriteLayers(w, "layers", skin.Layers);
            w.WriteStartObject("surfaces");
            foreach (var (surface, layers) in skin.Surfaces)
            {
                WriteLayers(w, surface, layers);
            }

            w.WriteEndObject();
            w.WriteEndObject();
        }

        w.WriteEndObject();
        w.WriteStartArray("items");
        foreach (var item in plane.Items)
        {
            WriteItem(w, item);
        }

        w.WriteEndArray();
        w.WriteEndObject();
    }

    private static void WriteItem(Utf8JsonWriter w, PaintItem item)
    {
        w.WriteStartObject();
        w.WriteString("kind", item.Kind);
        w.WriteString("layer", LayerNames[(int)item.Layer]);
        if (item.Image != null)
        {
            w.WriteStartObject("image");
            WriteImage(w, item.Image);
            w.WriteEndObject();
        }

        if (item.Data is { } data)
        {
            w.WritePropertyName("data");
            data.WriteTo(w);
        }

        w.WriteStartArray("drawn");
        foreach (var piece in item.Drawn)
        {
            w.WriteStartObject();
            w.WriteString("skin", piece.Skin.ToLowerInvariant());
            if (piece.Surface != null)
            {
                w.WriteString("surface", piece.Surface);
            }

            WriteImage(w, piece.Image);
            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteEndObject();
    }

    private static void WriteLayers(Utf8JsonWriter w, string key, SortedDictionary<PaintLayer, PaintImage> layers)
    {
        w.WriteStartObject(key);
        foreach (var (layer, image) in layers)
        {
            w.WriteStartObject(LayerNames[(int)layer]);
            WriteImage(w, image);
            w.WriteEndObject();
        }

        w.WriteEndObject();
    }

    private static void WriteImage(Utf8JsonWriter w, PaintImage image)
    {
        WriteNumbers(w, "at", image.X, image.Y);
        WriteNumbers(w, "size", image.Width, image.Height);
        w.WriteString("file", image.File);
    }

    private static void WriteNumbers(Utf8JsonWriter w, string key, params int[] numbers)
    {
        w.WriteStartArray(key);
        foreach (int n in numbers)
        {
            w.WriteNumberValue(n);
        }

        w.WriteEndArray();
    }

    // One read of one job. Files open through `now` during it, and through `later` when a picture is asked for.
    private sealed class Reader(Opener now, Opener later, int maxTexels = MaxPlaneTexels)
    {
        private readonly Dictionary<string, (int Width, int Height)> _sizes = new(StringComparer.Ordinal);
        private int _scale;
        private long _stored;
        private long _finished;

        public PaintJob Read()
        {
            try
            {
                byte[] text = now(DefinitionFile, MaxDefinitionBytes + 1) ?? throw new InvalidDataException($"no {DefinitionFile} at its top");
                if (text.Length > MaxDefinitionBytes)
                {
                    throw new InvalidDataException($"{DefinitionFile} is over {MaxDefinitionBytes} bytes");
                }

                // Through a stream, which skips a UTF-8 byte order mark; the byte overload refuses one.
                using var doc = JsonDocument.Parse(new MemoryStream(text));
                return Job(doc.RootElement);
            }
            catch (Exception e) when (e is JsonException or InvalidOperationException)
            {
                // The second is text .NET cannot hold, such as a lone surrogate.
                throw new InvalidDataException($"{DefinitionFile} is not readable: {e.Message}", e);
            }
        }

        private static Dictionary<string, JsonElement> Object(JsonElement value, string at, params string[] keys)
        {
            if (value.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidDataException($"{at} is not an object");
            }

            var fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var field in value.EnumerateObject().Where(f => !f.Name.StartsWith('_')))
            {
                if (!keys.Contains(field.Name))
                {
                    throw new InvalidDataException($"unknown key {field.Name} in {at}");
                }

                if (!fields.TryAdd(field.Name, field.Value))
                {
                    throw new InvalidDataException($"{field.Name} is given twice in {at}");
                }
            }

            return fields;
        }

        // An object whose keys are names the painter or the game gave. A leading _ is part of such a name.
        private static IEnumerable<(string Name, JsonElement Value)> ByName(JsonElement value, string at)
        {
            if (value.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidDataException($"{at} is not an object");
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var field in value.EnumerateObject())
            {
                string name = IsText(field.Name) ? field.Name.ToLowerInvariant() : throw new InvalidDataException($"a name in {at} is not 1 to {MaxText} readable characters");
                yield return seen.Add(name) ? (name, field.Value) : throw new InvalidDataException($"{name} is given twice in {at}");
            }
        }

        private static JsonElement Need(Dictionary<string, JsonElement> fields, string key, string at) =>
            fields.TryGetValue(key, out var value) ? value : throw new InvalidDataException($"{at} has no {key}");

        private static bool IsText(string text) => text.Length <= MaxText && !string.IsNullOrWhiteSpace(text) && !text.Any(char.IsControl);

        private static string Text(JsonElement value, string at) =>
            value.ValueKind == JsonValueKind.String && value.GetString() is { } text && IsText(text) ? text
                : throw new InvalidDataException($"{at} is not a text of 1 to {MaxText} characters");

        private static int[] Numbers(JsonElement value, string at, int count, int least, int most)
        {
            var numbers = new List<int>();
            if (value.ValueKind == JsonValueKind.Array && value.GetArrayLength() == count)
            {
                foreach (var n in value.EnumerateArray())
                {
                    if (n.ValueKind == JsonValueKind.Number && n.TryGetInt32(out int i) && i >= least && i <= most)
                    {
                        numbers.Add(i);
                    }
                }
            }

            return numbers.Count == count ? numbers.ToArray()
                : throw new InvalidDataException($"{at} is not {count} whole numbers from {least} to {most}");
        }

        private static JsonElement.ArrayEnumerator List(JsonElement value, string at) =>
            value.ValueKind == JsonValueKind.Array ? value.EnumerateArray() : throw new InvalidDataException($"{at} is not a list");

        private static byte[][] Colours(JsonElement value, string at)
        {
            byte[][] colours = List(value, at).Select(c => Array.ConvertAll(Numbers(c, "a colour", 3, 0, 255), n => (byte)n)).ToArray();
            return colours.Length == 3 ? colours : throw new InvalidDataException($"{at} is not three colours");
        }

        private static int[] Decals(JsonElement value, string at) => Numbers(value, at, 3, -1, 49);

        // ⚠ Over the file's own spelling: the faction table's ids have capitals. Which of them exist is not known here.
        private static void Factions(JsonElement value, SortedDictionary<string, PaintJobFaction> into)
        {
            foreach (var entry in value.ValueKind == JsonValueKind.Object ? value.EnumerateObject() : throw new InvalidDataException("factions is not an object"))
            {
                string id = IsText(entry.Name) ? entry.Name : throw new InvalidDataException($"a name in factions is not 1 to {MaxText} readable characters");
                var look = Object(entry.Value, $"faction {id}", "colors", "decals");
                if (into.Count == MaxFactions)
                {
                    throw new InvalidDataException($"factions lists more than {MaxFactions}");
                }

                if (!into.TryAdd(id, new PaintJobFaction(
                    look.TryGetValue("colors", out var colors) ? Colours(colors, $"faction {id} colors") : null,
                    look.TryGetValue("decals", out var decals) ? Decals(decals, $"faction {id} decals") : null)))
                {
                    throw new InvalidDataException($"{id} is given twice in factions");
                }
            }
        }

        private static string SurfaceName(string name, string at) =>
            IsSurfaceName(name) ? name : throw new InvalidDataException($"{at} {name} is not 1 to {MaxText} of a-z, 0-9, _ and -");

        private long Within(long sum, long more, string what) =>
            sum + more <= maxTexels ? sum + more : throw new InvalidDataException($"{what} hold more than {maxTexels} texels");

        private PaintJob Job(JsonElement root)
        {
            // First, so a file of a later format gives this one reason and not its first unknown key.
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("format", out var format)
                || format.ValueKind != JsonValueKind.Number || !format.TryGetInt32(out int version) || version != Format)
            {
                throw new InvalidDataException($"{DefinitionFile} is not format {Format}");
            }

            var fields = Object(root, DefinitionFile, "format", "name", "colors", "decals", "scale", "factions", "planes");
            var job = new PaintJob { Name = Text(Need(fields, "name", DefinitionFile), "name") };
            job.Colors = Colours(Need(fields, "colors", DefinitionFile), "colors");
            if (fields.TryGetValue("decals", out var decals))
            {
                job.Decals = Decals(decals, "decals");
            }

            if (fields.TryGetValue("factions", out var factions))
            {
                Factions(factions, job.Factions);
            }

            var scale = Need(fields, "scale", DefinitionFile);
            job.Scale = _scale = scale.ValueKind == JsonValueKind.Number && scale.TryGetInt32(out int n) && n is 1 or 2 or 4 ? n
                : throw new InvalidDataException("scale is not 1, 2 or 4");
            foreach (var (name, plane) in ByName(Need(fields, "planes", DefinitionFile), "planes"))
            {
                job.Planes.Add(name, Plane(plane, name));
            }

            return job;
        }

        private PaintJobPlane Plane(JsonElement value, string at)
        {
            _stored = 0;
            _finished = 0;
            var fields = Object(value, at, "base", "blank", "skins", "items");
            var plane = new PaintJobPlane { Base = Text(Need(fields, "base", at), $"{at} base").ToUpperInvariant() };
            if (fields.TryGetValue("blank", out var blank))
            {
                plane.Blank = blank.ValueKind is JsonValueKind.True or JsonValueKind.False ? blank.GetBoolean()
                    : throw new InvalidDataException($"{at} blank is not true or false");
            }

            if (fields.TryGetValue("skins", out var skins))
            {
                foreach (var (name, skin) in ByName(skins, $"{at} skins"))
                {
                    plane.Skins.Add(name, Skin(skin, $"{at} {name}"));
                }
            }

            if (fields.TryGetValue("items", out var items))
            {
                foreach (var item in List(items, $"{at} items"))
                {
                    plane.Items.Add(Item(item, plane, $"{at} item {plane.Items.Count + 1}"));
                }
            }

            return plane;
        }

        private PaintJobSkin Skin(JsonElement value, string at)
        {
            var fields = Object(value, at, "size", "scale", "layout", "layers", "surfaces");
            int? skinScale = null;
            if (fields.TryGetValue("scale", out var given))
            {
                skinScale = given.ValueKind == JsonValueKind.Number && given.TryGetInt32(out int n) && PaintJob.IsSkinScale(n) ? n
                    : throw new InvalidDataException($"{at} scale is not 1, 2, 4 or 8");
            }

            int scale = skinScale ?? _scale;
            int[] size = Numbers(Need(fields, "size", at), $"{at} size", 2, 1, MaxSide / scale);
            var skin = new PaintJobSkin(size[0], size[1]) { Scale = skinScale };
            if (fields.TryGetValue("layout", out var layout))
            {
                skin.Layout = PaintLayout.Read(Numbers(layout, $"{at} layout", PaintLayout.Points * PaintLayout.PerPoint, -PaintLayout.Reach, PaintLayout.Reach))
                    ?? throw new InvalidDataException($"{at} layout names a texel outside the texture");
            }

            if (fields.TryGetValue("layers", out var layers))
            {
                Layers(layers, skin, skin.Layers, at);
            }

            if (fields.TryGetValue("surfaces", out var surfaces))
            {
                // ⚠ Over the file's own spelling: a surface name in capitals is refused, never folded.
                foreach (var own in surfaces.ValueKind == JsonValueKind.Object ? surfaces.EnumerateObject() : throw new InvalidDataException($"{at} surfaces is not an object"))
                {
                    var copy = new SortedDictionary<PaintLayer, PaintImage>();
                    if (!skin.Surfaces.TryAdd(SurfaceName(own.Name, $"{at} surface"), copy))
                    {
                        throw new InvalidDataException($"{own.Name} is given twice in {at} surfaces");
                    }

                    Layers(own.Value, skin, copy, $"{at} {own.Name}");
                }
            }

            long texels = (long)size[0] * size[1] * scale * scale;
            _finished = Within(_finished, texels * (1 + skin.Surfaces.Count), $"{at}: the plane's finished skins");
            return skin;
        }

        private void Layers(JsonElement value, PaintJobSkin skin, SortedDictionary<PaintLayer, PaintImage> into, string at)
        {
            foreach (var (name, image) in Object(value, at, LayerNames))
            {
                var fields = Object(image, $"{at} {name}", "at", "size", "file");
                into.Add((PaintLayer)Array.IndexOf(LayerNames, name), Image(fields, skin.Width * (skin.Scale ?? _scale), skin.Height * (skin.Scale ?? _scale), $"{at} {name}"));
            }
        }

        private PaintItem Item(JsonElement value, PaintJobPlane plane, string at)
        {
            var fields = Object(value, at, "kind", "layer", "image", "data", "drawn");
            int layer = Array.IndexOf(LayerNames, Text(Need(fields, "layer", at), $"{at} layer"));
            var item = new PaintItem
            {
                Kind = SurfaceName(Text(Need(fields, "kind", at), $"{at} kind"), $"{at} kind"),
                Layer = layer >= 0 && layer != (int)PaintLayer.Erase ? (PaintLayer)layer : throw new InvalidDataException($"{at} layer is not zones, paint or shading"),
            };
            if (fields.TryGetValue("image", out var image))
            {
                item.Image = Image(Object(image, $"{at} image", "at", "size", "file"), MaxSide, MaxSide, $"{at} image");
            }

            if (fields.TryGetValue("data", out var data))
            {
                item.Data = data.ValueKind == JsonValueKind.Object ? data.Clone() : throw new InvalidDataException($"{at} data is not an object");

                // Text that cannot be written again fails here, not at the next save.
                Json(w =>
                {
                    w.WritePropertyName("data");
                    data.WriteTo(w);
                });
            }

            foreach (var entry in List(Need(fields, "drawn", at), $"{at} drawn"))
            {
                var piece = Object(entry, $"{at} drawn", "skin", "surface", "at", "size", "file");
                string name = Text(Need(piece, "skin", at), $"{at} skin").ToLowerInvariant();
                string? surface = piece.TryGetValue("surface", out var s) ? Text(s, $"{at} surface") : null;
                if (!plane.Skins.TryGetValue(name, out var skin) || (surface != null && !skin.Surfaces.ContainsKey(surface)))
                {
                    throw new InvalidDataException($"{at} is drawn on {name} {surface}, which the plane's skins do not list");
                }

                item.Drawn.Add(new PaintPiece(name, surface, Image(piece, skin.Width * (skin.Scale ?? _scale), skin.Height * (skin.Scale ?? _scale), at)));
            }

            return item;
        }

        // A picture's place, checked against the grid it lies on, the plane's total and its own PNG header.
        private PaintImage Image(Dictionary<string, JsonElement> fields, int width, int height, string at)
        {
            int[] corner = fields.TryGetValue("at", out var place) ? Numbers(place, $"{at} at", 2, 0, MaxSide) : new int[2];
            int[] size = Numbers(Need(fields, "size", at), $"{at} size", 2, 1, MaxSide);
            if (corner[0] + size[0] > width || corner[1] + size[1] > height)
            {
                throw new InvalidDataException($"{at}: {size[0]}x{size[1]} at {corner[0]},{corner[1]} reaches outside {width}x{height}");
            }

            var named = Need(fields, "file", at);
            if (named.ValueKind != JsonValueKind.String || named.GetString() is not { } file || !IsFileName(file))
            {
                throw new InvalidDataException($"{at} file is no SHA-256 in lower-case hex");
            }

            _stored = Within(_stored, (long)size[0] * size[1], $"{at}: the plane's pictures");
            string path = ImagePath(file);
            if (!_sizes.TryGetValue(file, out var actual))
            {
                byte[] head = now(path, PngHeaderBytes) ?? throw new InvalidDataException($"{at}: {path} is missing");
                actual = _sizes[file] = PngImage.ReadSize(head) ?? throw new InvalidDataException($"{at}: {path} is no 8-bit RGB or RGBA PNG");
            }

            if (actual != (size[0], size[1]))
            {
                throw new InvalidDataException($"{at}: {path} is {actual.Width}x{actual.Height}, not {size[0]}x{size[1]}");
            }

            int most = MaxPngBytes(size[0], size[1]);
            return new PaintImage(corner[0], corner[1], size[0], size[1], file, () =>
            {
                byte[] png = later(path, most + 1) ?? throw new InvalidDataException($"{path} is missing");
                return png.Length <= most ? png : throw new InvalidDataException($"{path} is over {most} bytes");
            });
        }
    }
}
