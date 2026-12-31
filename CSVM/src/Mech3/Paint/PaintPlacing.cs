using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;

namespace CSVM.Mech3.Paint;

/// <summary>The items the editor can place. A job can hold others, which it shows and keeps.</summary>
public enum PaintItemKind
{
    Image,
    Text,
    Line,
    Rectangle,
    Ellipse,
}

/// <summary>
/// How a <see cref="PaintItem"/> lies on the plane: a box in a view of the plane, or in the texels of one skin, with what
/// fills it. A placed item keeps its view, so it can be moved later whatever the camera sees. It never changes. Its fields
/// are the item's own ones in the file, and <see cref="Read"/> takes them from an untrusted one.
/// Format: docs/formats/paint-jobs.md, "The editor's items".
/// </summary>
public sealed record PaintPlacing(PaintItemKind Kind)
{
    /// <summary>The most characters a text item holds.</summary>
    public const int MostText = 64;

    // Pixels or texels an item may lie off its view and be wide.
    private const float Far = 65536f;

    // The most hidden parts a file may give one.
    private const int MostBehind = 256;

    /// <summary>The view it is projected from, or null for one that lies on <see cref="On"/>.</summary>
    public PaintView? View { get; init; }

    /// <summary>The skin or surface it lies on, where it has no <see cref="View"/>.</summary>
    public PaintTarget On { get; init; }

    /// <summary>Whether one with a <see cref="View"/> paints the skins all surfaces share.</summary>
    public bool Linked { get; init; }

    /// <summary>Whether an image or a text with a <see cref="View"/> covers the part of the plane under its middle alone. Else it
    /// covers all it meets, as the other kinds do.</summary>
    public bool OnePart { get; init; }

    /// <summary>The outline it is cut to, or null. It stays where it is when the item moves.</summary>
    public PaintClip? Clip { get; init; }

    /// <summary>A place on each part of the plane that was hidden when it was placed, or null. It lies behind those for good, so a
    /// later change draws it where it was.</summary>
    public IReadOnlyList<Vector3>? Behind { get; init; }

    /// <summary>The middle of its box, in pixels of the view or texels of the skin.</summary>
    public Vector2 At { get; init; }

    /// <summary>The box before it is turned. A line runs along its width and has no height. Under zero, an image or a text is
    /// mirrored that way. The other kinds look the same either way and are never under zero.</summary>
    public Vector2 Size { get; init; } = Vector2.One;

    /// <summary>The turn about the middle in radians, clockwise as it shows.</summary>
    public float Turn { get; init; }

    public PaintLayer Layer { get; init; } = PaintLayer.Paint;

    /// <summary>The value it puts down. An image on <see cref="PaintLayer.Paint"/> has its own colours instead.</summary>
    public (byte R, byte G, byte B) Ink { get; init; }

    /// <summary>How far it covers what lies below, in percent.</summary>
    public int Strength { get; init; } = 100;

    /// <summary>The brush's diameter in texels for a line, and the width of an outline.</summary>
    public int Width { get; init; } = 1;

    /// <summary>A line's hardness in percent.</summary>
    public int Hardness { get; init; } = 100;

    /// <summary>Whether a rectangle or an ellipse is filled, or its outline alone.</summary>
    public bool Filled { get; init; } = true;

    public string Text { get; init; } = string.Empty;

    /// <summary>The font's name. The text stays as it was drawn where no such font is.</summary>
    public string Font { get; init; } = string.Empty;

    /// <summary>The picture of an image, or a text's, whose alpha alone counts.</summary>
    public PaintImage? Image { get; init; }

    /// <summary>Whether it takes its colours from <see cref="Image"/> and not from <see cref="Ink"/>.</summary>
    public bool OwnColours => Kind == PaintItemKind.Image && Layer == PaintLayer.Paint;

    /// <summary>A line's two ends.</summary>
    public (Vector2 From, Vector2 To) Ends => (Place(new Vector2(-Size.X / 2f, 0f)), Place(new Vector2(Size.X / 2f, 0f)));

    /// <summary>The item as the job holds it, or null for one this editor did not make or whose fields make no sense.</summary>
    public static PaintPlacing? Read(PaintItem item)
    {
        if (!Enum.TryParse<PaintItemKind>(item.Kind, ignoreCase: true, out var kind) || kind.ToString().ToLowerInvariant() != item.Kind || item.Data is not { ValueKind: JsonValueKind.Object } data)
        {
            return null;
        }

        int Whole(string key, int least, int most) => data.GetProperty(key).GetInt32() is var n && n >= least && n <= most ? n : throw new InvalidDataException(key);
        string Words(string key) => data.GetProperty(key).GetString() is { Length: > 0 and <= MostText } text && !text.Any(char.IsControl) ? text : throw new InvalidDataException(key);
        try
        {
            float[] at = Numbers(data, "at", 2), size = Numbers(data, "size", 2), ink = Numbers(data, "ink", 3, 255f);
            var placing = new PaintPlacing(kind)
            {
                At = new Vector2(at[0], at[1]),
                Size = new Vector2(size[0], size[1]),
                Turn = Numbers(data, "turn", 1)[0],
                Layer = item.Layer,
                Ink = ((byte)ink[0], (byte)ink[1], (byte)ink[2]),
                Strength = Whole("strength", 1, 100),
                Image = item.Image,
            };
            if (kind is PaintItemKind.Image or PaintItemKind.Text ? item.Image == null || size.Contains(0f) : size.Min() < 0f)
            {
                return null;
            }

            placing = kind switch
            {
                PaintItemKind.Image => placing,
                PaintItemKind.Text => placing with { Text = Words("text"), Font = Words("font") },
                PaintItemKind.Line => placing with { Width = Whole("width", 1, PaintJobFile.MaxSide), Hardness = Whole("hardness", 0, 100) },
                _ => placing with { Width = Whole("width", 1, PaintJobFile.MaxSide), Filled = data.GetProperty("filled").GetBoolean() },
            };
            if (data.TryGetProperty("clip", out var clip))
            {
                float[] outline = Numbers(clip, "outline", null);
                if (ViewIn(clip) is not { } from || outline.Length % 2 != 0 || outline.Length > 2 * PaintClip.MostPoints)
                {
                    return null;
                }

                placing = placing with { Clip = new PaintClip(from, outline.Chunk(2).Select(p => new Vector2(p[0], p[1])).ToArray()) };
            }

            if (data.TryGetProperty("behind", out _))
            {
                float[] places = Numbers(data, "behind", null);
                if (places.Length % 3 != 0 || places.Length > 3 * MostBehind)
                {
                    return null;
                }

                placing = placing with { Behind = places.Chunk(3).Select(p => new Vector3(p[0], p[1], p[2])).ToArray() };
            }

            if (!data.TryGetProperty("view", out _))
            {
                string? surface = data.TryGetProperty("surface", out var s) ? s.GetString() : null;
                return surface == null || PaintJobFile.IsSurfaceName(surface) ? placing with { On = new PaintTarget(Words("skin"), surface) } : null;
            }

            bool part = data.TryGetProperty("part", out var one) && one.GetBoolean() && kind is PaintItemKind.Image or PaintItemKind.Text;
            return ViewIn(data) is { } view && view.Ray(placing.At) is var ray && ray.IsFinite() && ray.IsNormalized()
                ? placing with { View = view, Linked = data.GetProperty("linked").GetBoolean(), OnePart = part } : null;
        }
        catch (Exception e) when (e is InvalidDataException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    /// <summary>The item for the job, with what it drew.</summary>
    public PaintItem Write(IEnumerable<PaintPiece> drawn)
    {
        var item = new PaintItem { Kind = Kind.ToString().ToLowerInvariant(), Layer = Layer, Image = Image, Data = JsonSerializer.SerializeToElement(Fields()) };
        item.Drawn.AddRange(drawn);
        return item;
    }

    /// <summary>A point of the box, counted from its middle before the turn, where the item lies.</summary>
    public Vector2 Place(Vector2 inside) => At + inside.Rotated(Turn);

    /// <summary>The item as a mirror shows it, about its middle: left for right in its view, or top for bottom. What cuts it
    /// stays.</summary>
    public PaintPlacing Flipped(bool down) => this with
    {
        Turn = 0f - Turn,
        Size = Kind is PaintItemKind.Image or PaintItemKind.Text ? Size * (down ? new Vector2(1f, -1f) : new Vector2(-1f, 1f)) : Size,
    };

    /// <summary>The box's corners, clockwise from the top left of what it shows, as it was before the turn. Where that is
    /// mirrored one way, they run the other way round.</summary>
    public Vector2[] Corners()
    {
        var half = Size / 2f;
        return new[] { Place(-half), Place(new Vector2(half.X, -half.Y)), Place(half), Place(new Vector2(-half.X, half.Y)) };
    }

    /// <summary>The edge of a rectangle or an ellipse. An outline <paramref name="line"/> wide is what lies between it grown and
    /// shrunk by half of that, so it has a hole, unless it closes.</summary>
    public (Vector2[] Points, Vector2[]? Hole) Edge(float line)
    {
        var half = Size / 2f;
        if (Filled)
        {
            return (Points(half), null);
        }

        var grow = new Vector2(line, line) / 2f;
        var inner = half - grow;
        return (Points(half + grow), inner is { X: > 0f, Y: > 0f } ? Points(inner) : null);
    }

    private static float[] Numbers(JsonElement data, string key, int? count, float most = Far)
    {
        var found = data.GetProperty(key).EnumerateArray().Select(n => n.GetSingle()).ToArray();
        return (count ?? found.Length) == found.Length && found.All(n => MathF.Abs(n) <= most) ? found : throw new InvalidDataException(key);
    }

    private static PaintView? ViewIn(JsonElement data)
    {
        float[] clip = Numbers(data, "view", 16, float.MaxValue), eye = Numbers(data, "eye", 3), pixels = Numbers(data, "pixels", 2);
        var lens = new Projection(
            new Vector4(clip[0], clip[1], clip[2], clip[3]), new Vector4(clip[4], clip[5], clip[6], clip[7]),
            new Vector4(clip[8], clip[9], clip[10], clip[11]), new Vector4(clip[12], clip[13], clip[14], clip[15]));
        var view = new PaintView(lens, new Vector3(eye[0], eye[1], eye[2]), new Vector2(pixels[0], pixels[1]));

        // A lens that cannot be turned round gives no ray.
        return pixels.Min() >= 1f && view.Ray(view.Size / 2f) is var ray && ray.IsFinite() && ray.IsNormalized() ? view : null;
    }

    private static void Put(IDictionary<string, object> fields, PaintView view)
    {
        fields["view"] = new[] { view.Clip.X, view.Clip.Y, view.Clip.Z, view.Clip.W }.SelectMany(c => new[] { c.X, c.Y, c.Z, c.W }).ToArray();
        (fields["eye"], fields["pixels"]) = (new[] { view.Eye.X, view.Eye.Y, view.Eye.Z }, new[] { view.Size.X, view.Size.Y });
    }

    private Vector2[] Points(Vector2 half)
    {
        if (Kind != PaintItemKind.Ellipse)
        {
            return new[] { Place(-half), Place(new Vector2(half.X, -half.Y)), Place(half), Place(new Vector2(-half.X, half.Y)) };
        }

        const int Round = 64;
        return Enumerable.Range(0, Round).Select(i => Place(Vector2.FromAngle(MathF.Tau * i / Round) * half)).ToArray();
    }

    private SortedDictionary<string, object> Fields()
    {
        var fields = new SortedDictionary<string, object>(StringComparer.Ordinal)
        {
            ["at"] = new[] { At.X, At.Y },
            ["size"] = new[] { Size.X, Size.Y },
            ["turn"] = new[] { Turn },
            ["ink"] = new int[] { Ink.R, Ink.G, Ink.B },
            ["strength"] = Strength,
        };
        switch (Kind)
        {
            case PaintItemKind.Image:
                break;
            case PaintItemKind.Text:
                (fields["text"], fields["font"]) = (Text, Font);
                break;
            case PaintItemKind.Line:
                (fields["width"], fields["hardness"]) = (Width, Hardness);
                break;
            default:
                (fields["width"], fields["filled"]) = (Width, Filled);
                break;
        }

        if (Clip is { } clip)
        {
            var cut = new SortedDictionary<string, object>(StringComparer.Ordinal) { ["outline"] = clip.Outline.SelectMany(p => new[] { p.X, p.Y }).ToArray() };
            Put(cut, clip.View);
            fields["clip"] = cut;
        }

        if (Behind is { } places)
        {
            fields["behind"] = places.SelectMany(p => new[] { p.X, p.Y, p.Z }).ToArray();
        }

        if (View is { } view)
        {
            Put(fields, view);
            fields["linked"] = Linked;
            if (OnePart)
            {
                fields["part"] = true;
            }
        }
        else
        {
            fields["skin"] = On.Skin.ToLowerInvariant();
            if (On.Surface != null)
            {
                fields["surface"] = On.Surface;
            }
        }

        return fields;
    }
}
