"""The shared ground texture generator of the generated biomes. A biome's recipe, <biome>_ground.py
beside this file, holds its values and noise and calls main() with itself; run the recipe to write
that biome's pictures: python desert_ground.py [--sheet <path>].

main() reads the biome's profile, ../generated_tiles/<biome>_profile.json, for the file names: each
ground kind's `texture` stem gets the kind's picture and a <texture>_normal map, and each `edge` stem
an edge overlay of the kind's picture (a `bare` name is no file; the runtime draws the kind's own
picture under it). Every picture is written at the HD packs' 1024 px into hd/ and box-filtered to the
original's 256 px beside this script, as <name>.png.bin (Godot imports no .bin, so the game reads the
PNG bytes as written). --sheet <path> also writes a contact sheet for review.

A recipe module provides:
  BIOME    its name, which finds its profile.
  FILES    optional: {kind: files} for kinds drawn before the profile names them, as its `grounds` would; a
           biome with no profile yet names every kind here.
           A kind the profile names but GROUPS leaves out borrows files another kind or biome draws.
  SEED     the first noise generator's seed.
  GROUNDS  {kind: function(rng) -> (rgb, height)}, keyed by the profile's ground kinds: the picture,
           sRGB 0..1 at SIZE x SIZE, and the height-like field its normal map is cut from. The
           helpers below (band, paint, relief) are what the desert's functions are built from.
  RELIEF   {kind: the RMS slope of its normal map at 1024 px}.
  GROUPS   the kinds in drawing order, as groups. Each group draws from its own generator, seeded
           SEED plus the group's index: each kind's picture in order, then the edge overlays of the
           kinds whose profile names an `edge`. A kind added to a biome goes in a new group, so the
           grounds already drawn keep their bytes.
  OVERLAYS optional {file name: function(rng) -> RGBA picture at the HD size, each side a multiple of 4} for overlays
           no ground owns.
  OVERLAY_SEED optional: the first overlay's seed, SEED plus the group count by default. A recipe that adds a
           group pins the old value so its overlays keep their bytes.
  ROWS     optional {kind: row period in metres}: kinds whose rows fade_rows takes out of the far levels.
  ROW_FADE with ROWS, the rows' share kept at each of the HD picture's first mip levels; the runtime installs
           <name>_<level>.png.bin over the levels it would box-filter.  EDGE     the edge overlays' shape: `from`, the height (0 top, 1 bottom) its opaque ramp starts
           at; `ramp`, how fast it turns opaque below that; `patches`, (gain, wavelength) noise
           layers that break the line into patches.
"""

import json
import os
import sys

import numpy as np
from PIL import Image

sys.dont_write_bytecode = True

HERE = os.path.dirname(os.path.abspath(__file__))
# Generated at the HD packs' 1024 px; the original-resolution set is this one downsampled, so the
# two show the same ground. Wavelengths are in 256 px units and scale with SIZE.
SIZE = 1024
BASE = 256
SCALE = SIZE / BASE


def band(rng, wavelength, width=0.5):
    """Tileable noise with its energy around one wavelength in pixels, zero mean, unit spread."""
    f = np.fft.fftfreq(SIZE)
    r = np.hypot(f[:, None], f[None, :])
    f0 = 1.0 / (wavelength * SCALE)
    spectrum = np.exp(-((np.log(np.maximum(r, 1e-6) / f0)) ** 2) / (2 * width ** 2))
    spectrum[0, 0] = 0
    n = np.real(np.fft.ifft2(np.fft.fft2(rng.standard_normal((SIZE, SIZE))) * spectrum))
    return (n - n.mean()) / n.std()


def rank(field):
    """The field's values replaced by their rank, 0..1, so any shape maps onto the shares exactly."""
    order = field.ravel().argsort()
    out = np.empty(field.size)
    out[order] = np.linspace(0.0, 1.0, field.size)
    return out.reshape(field.shape)


def paint(field, palette, soft=0.02):
    """Maps a ranked field onto a palette of (sRGB colour, share) by cumulative share, blending over
    a soft band."""
    colours = np.array([c for c, _ in palette])
    edges = np.cumsum([s for _, s in palette])
    edges = edges / edges[-1]
    t = rank(field)
    out = np.zeros(field.shape + (3,))
    weight = np.zeros(field.shape)
    lo = 0.0
    for colour, hi in zip(colours, edges):
        w = np.clip((t - lo + soft) / (2 * soft), 0, 1) * np.clip((hi - t + soft) / (2 * soft), 0, 1)
        out += w[..., None] * colour
        weight += w
        lo = hi
    return out / weight[..., None]


def relief(rgb, height, strength):
    """Shades the colours by the height field's slope toward a light from the upper left."""
    gx = np.roll(height, -1, 1) - np.roll(height, 1, 1)
    gy = np.roll(height, -1, 0) - np.roll(height, 1, 0)
    return np.clip(rgb * (1 + strength * SCALE * (-gx - gy))[..., None], 0, 1)


def normals(height, slope):
    """A tangent-space normal map of the height field, scaled to an RMS slope of `slope`. x runs
    along +u (right), y along +v (down the image), z out of the surface, each stored as 0.5 + 0.5 n.
    The world shader reads it in that frame (SceneBuilder's ground normal arm). Tiles as the
    height does."""
    gx = np.roll(height, -1, 1) - np.roll(height, 1, 1)
    gy = np.roll(height, -1, 0) - np.roll(height, 1, 0)
    k = slope / np.sqrt(np.mean(gx ** 2 + gy ** 2))
    n = np.dstack([-k * gx, -k * gy, np.ones_like(height)])
    return 0.5 + 0.5 * n / np.linalg.norm(n, axis=2, keepdims=True)


def edge(rgb, rng, shape):
    """The texture as an overlay that is opaque along its bottom row (v = 1) and breaks into
    patches that thin out toward the top. Isotropic noise only: a term varying along u alone
    draws upright spikes, which read as grass blades. A quarter as tall as wide, as C2's own
    edge strip is: the world lays one repeat 256 m along the border and 64 m across it. It tiles
    along u only."""
    rows = SIZE // 4
    v = np.linspace(0.0, 1.0, rows)[:, None]
    patches = sum(gain * band(rng, wavelength)[:rows] for gain, wavelength in shape["patches"])
    alpha = np.clip(((v - shape["from"]) * shape["ramp"]) + patches, 0, 1)
    return np.dstack([rgb[:rows], alpha])


def save(rgb, path):
    data = np.clip(np.round(rgb * 255), 0, 255).astype(np.uint8)
    Image.fromarray(data, "RGBA" if data.shape[2] == 4 else "RGB").save(path, "PNG", optimize=True)


def fade_rows(stem, period, keeps):
    """Writes the HD picture's first mip levels as <stem>_<level>.png.bin, each keeping its share of the rows
    `period` metres apart, and the original-resolution picture without them: at a metre a pixel they alias."""
    big = np.asarray(Image.open(os.path.join(HERE, "hd", stem + ".png.bin"))).astype(float)
    n = int(period * SCALE)
    # A box one period long across the rows (down the image), run twice, takes them out and keeps the rest; the second
    # pass also takes out what rows a little closer or wider apart leave after the first.
    def box(pic):
        return sum(np.roll(pic, s, 0) for s in range(-(n // 2), n - (n // 2))) / n
    flat = box(box(big))

    def shrink(pic, factor):
        return Image.fromarray(np.clip(np.round(pic), 0, 255).astype(np.uint8)).resize((SIZE // factor, SIZE // factor), Image.BOX)

    for level, keep in enumerate(keeps, 1):
        shrink(keep * big + (1 - keep) * flat, 2 ** level).save(os.path.join(HERE, "hd", f"{stem}_{level}.png.bin"), "PNG", optimize=True)
    shrink(flat, int(SCALE)).save(os.path.join(HERE, stem + ".png.bin"), "PNG", optimize=True)


def main(recipe, argv):
    profile = os.path.join(HERE, "..", "generated_tiles", recipe.BIOME + "_profile.json")
    grounds = {}
    # A biome drawn before its profile is written takes every file name from its FILES.
    if os.path.exists(profile):
        with open(profile, encoding="utf-8") as f:
            # A key with no picture, such as `detail`, is no ground.
            grounds = {k: g for k, g in json.load(f)["grounds"].items() if isinstance(g, dict)}
    # Kinds drawn before the world lays them name their files in the recipe, as the profile would.
    grounds = getattr(recipe, "FILES", {}) | grounds
    kinds = [kind for group in recipe.GROUPS for kind in group]
    # A kind the profile names but GROUPS does not draw borrows files another kind or biome draws (the Plains' scrub, paving).
    borrowed = {f for kind in set(grounds) - set(kinds) for f in (grounds[kind]["texture"], grounds[kind].get("edge")) if f}
    assert set(kinds) <= set(grounds), f"{recipe.BIOME}: GROUPS draws {kinds}, the profile names {sorted(grounds)}"
    drawn, textures = {}, {}
    for index, group in enumerate(recipe.GROUPS):
        rng = np.random.default_rng(recipe.SEED + index)
        for kind in group:
            drawn[kind] = recipe.GROUNDS[kind](rng)
            textures[grounds[kind]["texture"]] = drawn[kind][0]
        for kind in group:
            if "edge" in grounds[kind]:
                textures[grounds[kind]["edge"]] = edge(drawn[kind][0], rng, recipe.EDGE)
    # The edge overlays blend over a ground that has its own, so they take none.
    for kind, (_, height) in drawn.items():
        textures[grounds[kind]["texture"] + "_normal"] = normals(height, recipe.RELIEF[kind])
    # Overlays no ground owns, each on a generator after the groups', so the grounds keep their bytes.
    overlay_seed = getattr(recipe, "OVERLAY_SEED", recipe.SEED + len(recipe.GROUPS))
    for k, (name, draw) in enumerate(getattr(recipe, "OVERLAYS", {}).items()):
        textures[name] = draw(np.random.default_rng(overlay_seed + k))
    missing = [f for f in borrowed if f not in textures and not os.path.exists(os.path.join(HERE, f + ".png.bin"))]
    assert not missing, f"{recipe.BIOME}: no kind draws {missing}"
    # A height rising along +u leans the normal toward -u.
    assert normals(np.tile(np.sin(np.linspace(0, 2 * np.pi, SIZE, endpoint=False)), (SIZE, 1)), 0.5)[0, 0, 0] < 0.5
    os.makedirs(os.path.join(HERE, "hd"), exist_ok=True)
    for name, rgb in textures.items():
        save(rgb, os.path.join(HERE, "hd", name + ".png.bin"))
        # Box-filtered, as a texture's own mip would be, so both sets read alike from a distance.
        big = Image.open(os.path.join(HERE, "hd", name + ".png.bin"))
        small = big.resize((big.width // int(SCALE), big.height // int(SCALE)), Image.BOX)
        small.save(os.path.join(HERE, name + ".png.bin"), "PNG", optimize=True)
    for kind, period in getattr(recipe, "ROWS", {}).items():
        for stem in (grounds[kind]["texture"], grounds[kind]["texture"] + "_normal"):
            fade_rows(stem, period, recipe.ROW_FADE)

    if "--sheet" in argv:
        # Each texture tiled 2 x 2 at the original's size, an edge over the sand kind's ground.
        edges = {g["edge"] for g in grounds.values() if "edge" in g}
        sheet = Image.new("RGB", (BASE * 2 * len(textures), BASE * 2))
        under = Image.open(os.path.join(HERE, grounds["sand"]["texture"] + ".png.bin")).convert("RGBA")
        for k, name in enumerate(textures):
            img = Image.open(os.path.join(HERE, name + ".png.bin")).convert("RGBA")
            # An edge strip is drawn 64 m across a 256 m repeat, so shown stretched to square.
            img = img.resize((BASE, BASE))
            over = under.copy() if name in edges else Image.new("RGBA", img.size)
            over.alpha_composite(img)
            for dx in (0, BASE):
                for dy in (0, BASE):
                    sheet.paste(over.convert("RGB"), (k * BASE * 2 + dx, dy))
        sheet.save(argv[argv.index("--sheet") + 1])
