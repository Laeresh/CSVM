using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using CSVM.Utils;
using Godot;

namespace CSVM.Mech3;

/// <summary>The paint a scheme has of its own for a skin, or null for none. The skin is named as
/// <see cref="PlanePainter.SkinNameFor"/> names it, in any case. <paramref name="surface"/> is a name of
/// <see cref="SkinSurfaces"/>, or null for the skin every other surface shares. A copy is a whole skin.</summary>
public delegate PaintBitmap? SurfacePaint(string skin, string? surface);

/// <summary>
/// Applies a <see cref="PaintScheme"/> to one aircraft: paints its skins from the original's
/// per-pattern region masks and swaps the three decal placeholders. Built per plane instance,
/// since two players in the same aircraft can wear different liveries, and it never mutates the
/// shared <see cref="TextureArchive"/> cache.
/// Composite formula, mask/decal layout and <see cref="PatternLibrary.PatternsFor"/>'s per-plane
/// pattern list: <c>docs/formats/paint.md</c> and <c>docs/formats/rof.md</c>.
/// </summary>
public sealed class PlanePainter
{
    // The three decal slots' texture suffixes, in paint-UI order: nose, tail, wing.
    private static readonly string[] DecalSuffixes = { "_noselogo", "_taillogo", "_winglogo" };

    // The original pairs each `.BM` with the model texture it replaces in a static per-airframe
    // table, so the two names need not match, and on one pair of the eleven tables they do not.
    // ⚠ Do not rename either side to close the gap; both names are the original's own
    // (docs/formats/paint.md).
    private static readonly Dictionary<string, string> SkinAliases =
        new(StringComparer.OrdinalIgnoreCase) { ["dev_fusalage"] = "dev_fusalage1" };

    // Every painter still reachable, so a live graphics-mode switch can repaint the textures whose
    // alpha depth follows the mode (FollowAlphaDepth). Weak, so a plane freed is a painter dropped.
    private static readonly List<WeakReference<PlanePainter>> Live = new();

    // The decal textures made over each archive, by texture name, shared by every painter on it: a
    // decal is its image whatever the colours. Under an HD pack each is a decode of ~15 ms and several
    // MB, paid per slot by every hangar rebuild and AI spawn. They go with the archive.
    private static readonly ConditionalWeakTable<TextureArchive, Dictionary<string, ImageTexture?>> Decals = new();

    private readonly TextureArchive _textures;
    private readonly PatternLibrary _library;
    private readonly PaintScheme _scheme;
    private readonly string _prefix;
    private readonly AirframeLivery? _livery;
    // baseName -> the substitute texture (painted skin or swapped decal); null = leave as is.
    private readonly Dictionary<string, ImageTexture?> _cache = new(StringComparer.OrdinalIgnoreCase);

    // The surfaces' own copies, by baseName and surface; null = the surface shares the skin.
    private readonly Dictionary<(string Skin, string Surface), ImageTexture?> _copies = new();

    // The textures Follow keeps up to date, by baseName and surface. The surface is null for the skin itself.
    private readonly Dictionary<(string Skin, string? Surface), PaintPicture> _followed = new();

    // baseName -> the archive texture a painted skin copied its alpha from.
    private readonly Dictionary<string, ImageTexture?> _originals = new(StringComparer.OrdinalIgnoreCase);

    // What SkinImage reads of the archive for each skin, taken on the main thread for Compose, else empty.
    private readonly Dictionary<string, (TextureImage? Source, bool Nibble)> _ahead = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="skinPrefix">The aircraft's skin-texture prefix without the underscore
    /// ("blo", "kes", …). <see cref="PrefixFor"/> derives it from the model's own materials.</param>
    /// <param name="livery">The airframe's own paint (<see cref="AirframeLivery.For"/>), null for none.</param>
    public PlanePainter(TextureArchive textures, PatternLibrary library, PaintScheme scheme, string skinPrefix, AirframeLivery? livery = null)
    {
        _textures = textures;
        _library = library;
        _scheme = scheme;
        _prefix = skinPrefix;
        _livery = livery;
        if (scheme.WhereMissing is { } fallback && PatternMissesAircraft)
        {
            _scheme = scheme.Copy();
            _scheme.Pattern = fallback;
            _scheme.WhereMissing = null;
        }

        lock (Live)
        {
            Live.RemoveAll(w => !w.TryGetTarget(out _));
            Live.Add(new WeakReference<PlanePainter>(this));
        }
    }

    public PaintScheme Scheme => _scheme;

    /// <summary>The skins and decals this painter substituted, for an instrument to read.</summary>
    public IEnumerable<ImageTexture> Painted => _cache.Values.Concat(_copies.Values).OfType<ImageTexture>();

    /// <summary>Whether a surface can have a paint of its own (<see cref="CopyFor"/>).</summary>
    public bool HasCopies => _scheme.SurfacePaint != null && _scheme.CopiesSurfaces;

    /// <summary>Skins this painter actually repainted, for a one-line build summary.</summary>
    public int PaintedSkins { get; private set; }

    /// <summary>True when this scheme's pattern ships no skins for this aircraft, so only its
    /// decals can change. The original's UI never offers such a combination. An airframe's tint takes any
    /// pattern's colours, so it never misses, nor does a pattern the airframe ships any paint for.</summary>
    public bool PatternMissesAircraft => _livery?.Paints(_scheme.FolderName) != true && !_library.Covers(_scheme.FolderName, _prefix);

    /// <summary>Paints again, in place, every live painter's skins and decals over
    /// <paramref name="textures"/> whose alpha depth follows the graphics mode. Runs after the
    /// archive's own <see cref="TextureArchive.FollowAlphaDepth"/>. Returns the textures painted.</summary>
    public static int FollowAlphaDepth(TextureArchive textures) =>
        LiveOver(textures).Sum(painter => painter.RepaintAlphaDepth());

    /// <summary>The painters still reachable that paint from <paramref name="textures"/>.</summary>
    public static List<PlanePainter> LiveOver(TextureArchive textures)
    {
        var painters = new List<PlanePainter>();
        lock (Live)
        {
            foreach (var weak in Live)
            {
                if (weak.TryGetTarget(out var painter) && painter._textures == textures)
                    painters.Add(painter);
            }
        }
        return painters;
    }

    /// <summary>The aircraft's skin-texture prefix, read off the model's own material names
    /// (every skin of one aircraft shares it: blo_wing, blo_fin, blo_noselogo…). Data-driven
    /// rather than a node-name table, so it survives node renames. Null if nothing matches.</summary>
    public static string? PrefixFor(GameZ gamez, GameZNode root)
    {
        // ⚠ Match any of the three decal placeholders, never the nose alone. The Firebrand
        // ships no fir_noselogo, so a nose-only test leaves it unpainted (docs/formats/paint.md).
        string? found = null;
        void Walk(GameZNode n)
        {
            if (found != null)
                return;
            if (n.MeshIndex >= 0 && n.MeshIndex < gamez.Meshes.Count && gamez.Meshes[n.MeshIndex] is { } mesh)
                foreach (var poly in mesh.Polygons)
                {
                    if (poly.MaterialIndex < 0 || poly.MaterialIndex >= gamez.Materials.Count)
                        continue;
                    var tex = gamez.Materials[poly.MaterialIndex].TextureName;
                    if (tex == null)
                        continue;
                    foreach (var marker in DecalSuffixes)
                    {
                        int cut = tex.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                        if (cut > 0)
                        {
                            found = tex[..cut];
                            return;
                        }
                    }
                }
            foreach (int c in n.Children)
                Walk(gamez.Nodes[c]);
        }
        Walk(root);
        // A mod's own materials name no original texture. One with its own interior takes the prefix of
        // its interior donor (docs/formats/mod-planes.md, "Paint").
        if (found == null && ModAirframes.DonorOf(root.Name) is { } donor && gamez.FindByName(donor) is { } stock)
            Walk(stock);
        return found;
    }

    /// <summary>The `.BM` a model texture is painted from, which is the model texture's own name
    /// for every part but the Devastator's fuselage sides (<c>docs/formats/paint.md</c>). A part
    /// no pattern ships a `.BM` for maps to itself and stays its shipped ZBD skin.</summary>
    public static string SkinNameFor(string modelTextureName) =>
        SkinAliases.TryGetValue(modelTextureName, out var skin) ? skin : modelTextureName;

    /// <summary>The texture to use in place of <paramref name="original"/>, or the original
    /// itself when this scheme does not touch it. Called for every material the plane's
    /// <see cref="SceneBuilder"/> resolves.</summary>
    public ImageTexture? Substitute(string materialTextureName, ImageTexture? original)
    {
        var baseName = System.IO.Path.GetFileNameWithoutExtension(materialTextureName);
        if (_cache.TryGetValue(baseName, out var cached))
            return cached ?? original;

        // A decal slot never falls through to the skin paint: its 16x16 placeholder shares the
        // <prefix>_ and no pattern ships a .BM for it anyway. Then the airframe's own .BM for this
        // pattern, its tints (AirframeLivery.TintFor), and crimson.rof's .BM, in that order.
        int decalSlot = Array.FindIndex(DecalSuffixes,
            s => baseName.EndsWith(s, StringComparison.OrdinalIgnoreCase));
        ImageTexture? made = decalSlot >= 0 ? DecalFor(decalSlot)
            : TintOf(baseName) is { } tint ? TintedSkin(tint, original)
            : PaintedSkin(baseName, original);
        _cache[baseName] = made;
        _originals[baseName] = original;
        return made ?? original;
    }

    /// <summary>The texture one surface wears in place of the skin <see cref="Substitute"/> gave, or null
    /// where it shares that skin. Composited once, so a wave of one livery shares it.</summary>
    public ImageTexture? CopyFor(string materialTextureName, string surface)
    {
        if (!HasCopies)
            return null;
        var baseName = System.IO.Path.GetFileNameWithoutExtension(materialTextureName).ToLowerInvariant();
        if (!_copies.TryGetValue((baseName, surface), out var copy))
            _copies[(baseName, surface)] = copy = PaintedSkin(baseName, _originals.GetValueOrDefault(baseName), surface);
        return copy;
    }

    /// <summary>The colours <paramref name="bm"/> has on the plane under three paint colours, as opaque RGBA8 with its rows
    /// top-down.</summary>
    internal static byte[] Tinted(PaintBitmap bm, byte[][] colors)
    {
        var data = new byte[bm.Width * bm.Height * 4];
        Array.Fill(data, (byte)255);
        TintArea(bm, colors, new PaintArea(0, 0, bm.Width, bm.Height), data);
        return data;
    }

    /// <summary>Writes those colours for one area of the skin into <paramref name="rgba"/>, which starts with the whole skin's
    /// RGBA8 texels, rows top-down. The alpha stays as it is.</summary>
    internal static void TintArea(PaintBitmap bm, byte[][] colors, PaintArea area, byte[] rgba)
    {
        // ⚠ `.BM` rows are bottom-up, Godot's Image is top-down; read every source texel through
        // PaintBitmap.At or the livery mirrors along V (docs/formats/rof.md).
        // On every core: a paint job's skin holds sixteen times the original's texels.
        System.Threading.Tasks.Parallel.For(area.Y, area.Bottom, y =>
        {
            for (int x = area.X; x < area.Right; x++)
            {
                int d = ((y * bm.Width) + x) * 4;
                (rgba[d], rgba[d + 1], rgba[d + 2]) = bm.Tinted(bm.At(x, y), colors);
            }
        });
    }

    // The original loader's integer arithmetic, bit for bit (docs/formats/paint.md). Div255 is one
    // off rounded division on some triple products, as in the loader.
    internal static int Div255(int x) => (int)(((257u * (uint)x) + 32768u) >> 16);

    // One mask slot: blend amount m toward the value tinted by colour c, all 0..255.
    internal static int Tint(int v, int m, int c) => Div255(Div255(m * v * c) + ((255 - m) * v));

    // The overlay's fourth byte a is its blend amount over the painted value.
    internal static int Over(int v, int o, int a) => Div255((a * o) + ((255 - a) * v));

    /// <summary>Takes an area of a skin or a copy from <see cref="PaintScheme.SurfacePaint"/> again, in the textures the plane
    /// wears. Answers whether a copy has come or gone, which its material has to follow.</summary>
    internal bool Follow(string skin, string? surface, PaintArea area)
    {
        bool other = false;
        var bm = _scheme.SurfacePaint?.Invoke(skin, surface);

        // Two model textures can wear one skin (SkinAliases).
        foreach (string baseName in _originals.Keys.Where(b => SkinNameFor(b).Equals(skin, StringComparison.OrdinalIgnoreCase)).Select(b => b.ToLowerInvariant()).ToArray())
        {
            var worn = surface == null ? _cache.GetValueOrDefault(baseName) : _copies.GetValueOrDefault((baseName, surface));
            if (bm == null || (surface == null && worn == null))
            {
                _followed.Remove((baseName, surface));
                other |= surface != null && _copies.Remove((baseName, surface));
                continue;
            }

            if (_followed.TryGetValue((baseName, surface), out var picture))
            {
                picture.Update(bm, Tints(), area);
                continue;
            }

            _followed[(baseName, surface)] = picture = new PaintPicture(SkinImage(baseName, _originals[baseName], surface)!, worn);
            if (surface != null && worn == null)
            {
                _copies[(baseName, surface)] = picture.Texture;
                other = true;
            }
        }

        return other;
    }

    /// <summary>A painter in <paramref name="scheme"/> for the plane this one painted, with no skin made yet.
    /// <see cref="Compose"/> and <see cref="Take"/> make them before the plane changes over.</summary>
    internal PlanePainter Successor(PaintScheme scheme)
    {
        var next = new PlanePainter(_textures, _library, scheme, _prefix, _livery);
        foreach (var (name, original) in _originals)
        {
            next._originals[name] = original;
            next._ahead[name] = (_textures.Lookup(name), _textures.TruncatesAlpha(name));
        }

        return next;
    }

    /// <summary>The pictures of every skin the followed painter was asked for, and of each surface in
    /// <paramref name="surfaces"/>. One this paint leaves alone is null. Off the main thread, as a
    /// paint job's skins take long. A decal and a mod's tint are left to <see cref="Substitute"/>.</summary>
    internal List<(string Skin, string? Surface, Image? Picture)> Compose(IReadOnlyList<(string Texture, string Surface)> surfaces)
    {
        var made = new List<(string, string?, Image?)>();
        foreach (var (name, original) in _originals)
        {
            if (!DecalSuffixes.Any(s => name.EndsWith(s, StringComparison.OrdinalIgnoreCase)) && TintOf(name) == null)
                made.Add((name, null, SkinImage(name, original)));
        }

        foreach (var (texture, surface) in surfaces)
            made.Add((texture, surface, HasCopies ? SkinImage(texture, _originals.GetValueOrDefault(texture), surface) : null));
        _ahead.Clear();
        return made;
    }

    /// <summary>Uploads one picture of <see cref="Compose"/>, on the main thread.</summary>
    internal void Take(string skin, string? surface, Image? picture)
    {
        var texture = picture == null ? null : TextureUpload.Create(picture);
        PaintedSkins += texture == null ? 0 : 1;
        if (surface == null)
            _cache[skin] = texture;
        else
            _copies[(skin.ToLowerInvariant(), surface)] = texture;
    }

    private static int ToByte(float c) => Mathf.Clamp((int)((c * 255f) + 0.5f), 0, 255);

    private static void CopyAlphaFrom(TextureImage? archived, ImageTexture? original, byte[] data, int w, int h)
    {
        // ⚠ The archive's own pixels, never original.GetImage(). Under an HD pack that reads the
        // replacement back off the GPU, mipmaps and all, only to shrink it to this size.
        if (original == null || archived is not { HasAlphaChannel: true } src)
            return;
        // The texture's size is the original skin's, also under an HD replacement (HdArt).
        if (original.GetWidth() != src.Width || original.GetHeight() != src.Height)
            return;
        int scale = w / src.Width;
        if (scale < 1 || w != src.Width * scale || h != src.Height * scale)
            return;
        // ⚠ Nearest, never a smooth filter, which gives a cut-out a half-transparent rim and a
        // four-bit alpha values between its steps.
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                data[(((y * w) + x) * 4) + 3] = src.Pixels[((((y / scale) * src.Width) + (x / scale)) * 4) + 3];
    }

    // <prefix>_noselogo / _taillogo / _winglogo are 16x16 placeholders, never artwork: the
    // engine swaps the chosen 64x64 decal onto these slots at load. Both are alpha=Full, so
    // the substitution does not disturb SceneBuilder's alpha classification. A player's own
    // picture is this painter's alone, as no other plane wears it.
    private ImageTexture? DecalFor(int slot)
    {
        if (_scheme.CustomDecals?[slot] is { Length: DecalPixels.Bytes } pixels)
        {
            var own = Image.CreateFromData(DecalPixels.Side, DecalPixels.Side, false, Image.Format.Rgba8, pixels);
            own.GenerateMipmaps();
            return TextureUpload.Create(own);
        }

        if (DecalTextureName(slot) is not { } texName)
            return null;
        var made = Decals.GetOrCreateValue(_textures);
        lock (made)
        {
            if (!made.TryGetValue(texName, out var texture))
                made[texName] = texture = DecalImage(texName) is { } img ? TextureUpload.Create(img) : null;
            return texture;
        }
    }

    private string? DecalTextureName(int slot) => _textures.FindByDecalIndex(
        slot switch { 0 => _scheme.NoseDecal, 1 => _scheme.TailDecal, _ => _scheme.WingDecal });

    private Image? DecalImage(string texName)
    {
        var img = _textures.FindImage(texName);
        if (img == null)
            return null;
        img.GenerateMipmaps();
        // The swapped-in decal is uploaded like the archive's own textures (see TextureArchive.Find).
        if (_textures.TruncatesAlpha(texName))
            TextureArchive.TruncateAlphaToNibble(img);
        return img;
    }

    // Paints one skin from the pattern's mask set. Null when this pattern ships no .BM for
    // that part (it stays the shipped ZBD texture), which is normal: a pattern covers the
    // airframe skins, not spinners, shadows or cockpit interiors.
    private ImageTexture? PaintedSkin(string baseName, ImageTexture? original, string? surface = null)
    {
        if (SkinImage(baseName, original, surface) is not { } img)
            return null;
        PaintedSkins++;
        return TextureUpload.Create(img);
    }

    // A mod surface's base texture tinted through its mask and detail map. Null without a base texture,
    // since the tint shows through a texture's UVs and an untextured surface has none to read.
    private ImageTexture? TintedSkin(ModTint tint, ImageTexture? original)
    {
        if (original?.GetImage() is not { } source || source.IsEmpty())
            return null;
        // ⚠ A copy: headless hands back the texture's own Image, which every builder of the mod shares.
        var img = (Image)source.Duplicate();
        if (img.IsCompressed())
            img.Decompress();
        img.ClearMipmaps();
        img.Convert(Image.Format.Rgba8);
        int w = img.GetWidth(), h = img.GetHeight();
        var data = img.GetData();
        tint.Composite(data, w, h, _scheme.Color1, _scheme.Color2, _scheme.Color3);
        img = Image.CreateFromData(w, h, false, Image.Format.Rgba8, data);
        img.GenerateMipmaps();
        PaintedSkins++;
        return TextureUpload.Create(img);
    }

    // The airframe's tint for a surface with no .BM of its own for this pattern. A tinted surface's UVs
    // no longer follow the original's, so crimson.rof's .BM never reaches it.
    private ModTint? TintOf(string baseName) =>
        _scheme.SurfacePaint?.Invoke(SkinNameFor(baseName), null) == null && _livery?.Mask(_scheme.FolderName, SkinNameFor(baseName)) == null
            ? _livery?.TintFor(_scheme.FolderName, baseName) : null;

    // The original's tints are bytes; the composite runs in the DX7-era sRGB space the skin
    // shader samples in.
    private byte[][] Tints() => new[] { _scheme.Color1, _scheme.Color2, _scheme.Color3 }
        .Select(c => new[] { (byte)ToByte(c.R), (byte)ToByte(c.G), (byte)ToByte(c.B) }).ToArray();

    private Image? SkinImage(string baseName, ImageTexture? original, string? surface = null)
    {
        string skin = SkinNameFor(baseName);
        var bm = _scheme.SurfacePaint?.Invoke(skin, surface);
        if (surface == null)
        {
            bm ??= _livery?.Mask(_scheme.FolderName, skin)
                ?? (TintOf(baseName) == null && baseName.StartsWith(_prefix + "_", StringComparison.OrdinalIgnoreCase)
                    ? _library.Skin(_scheme.FolderName, skin)
                    : null);
        }

        if (bm == null)
            return null;

        int w = bm.Width, h = bm.Height;
        byte[] data = Tinted(bm, Tints());

        // Carries the ZBD skin's alpha so SceneBuilder's blend-vs-scissor choice stays valid.
        // A size that is no whole multiple of it (rof.md) comes back opaque rather than mis-sampled.
        var (source, nibble) = _ahead.TryGetValue(baseName, out var ahead) ? ahead : (_textures.Lookup(baseName), _textures.TruncatesAlpha(baseName));
        CopyAlphaFrom(source, original, data, w, h);

        var img = Image.CreateFromData(w, h, false, Image.Format.Rgba8, data);
        img.GenerateMipmaps();
        // The copied base alpha is already truncated; the box-filtered levels below it are not.
        if (nibble)
            TextureArchive.TruncateAlphaToNibble(img);
        return img;
    }

    // Paints again, in place, each skin and decal whose alpha depth follows the graphics mode. The
    // archive has already uploaded the skins' own textures at the standing depth.
    private int RepaintAlphaDepth()
    {
        int repainted = 0;
        _followed.Clear();
        foreach (var (baseName, made) in _cache)
        {
            if (made == null)
                continue;
            int slot = Array.FindIndex(DecalSuffixes, s => baseName.EndsWith(s, StringComparison.OrdinalIgnoreCase));
            Image? img = null;
            if (slot >= 0)
            {
                if (_scheme.CustomDecals?[slot] == null && DecalTextureName(slot) is { } texName && _textures.UploadsFourBitAlpha(texName))
                    img = DecalImage(texName);
            }
            else if (_textures.UploadsFourBitAlpha(baseName))
            {
                img = SkinImage(baseName, _originals.GetValueOrDefault(baseName));
            }
            if (img != null)
            {
                TextureUpload.Replace(made, img);
                repainted++;
            }
        }

        foreach (var ((baseName, surface), made) in _copies)
        {
            if (made != null && _textures.UploadsFourBitAlpha(baseName)
                && SkinImage(baseName, _originals.GetValueOrDefault(baseName), surface) is { } img)
            {
                TextureUpload.Replace(made, img);
                repainted++;
            }
        }

        return repainted;
    }
}
