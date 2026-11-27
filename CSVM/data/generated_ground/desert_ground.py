"""Generates the generated desert's own ground textures: sand, scrub, rock, the airfield's paving and
the shore's beach, and the three edge overlays that fade scrub, rock and beach onto their neighbours. Nothing here is drawn from the game's
pixels: each texture is tileable noise shaped for its ground, mapped onto a five-colour palette
whose colours and shares were read off C2's terpat04, terpat01 and cliff01 (k-means, k=5), the
way the vegetation generators take their colours from the cards. Each ground also gets a
<name>_normal map from the height-like field its picture was painted from.

Writes <name>.png.bin beside this script (Godot imports no .bin, so the game reads the PNG bytes
as written). Run with --sheet <path> to also write a contact sheet for review.
"""

import os
import sys

import numpy as np
from PIL import Image

sys.dont_write_bytecode = True

# Generated at the HD packs' 1024 px; the original-resolution set is this one downsampled, so the
# two show the same ground. Wavelengths below are in 256 px units and scale with SIZE.
SIZE = 1024
BASE = 256
SCALE = SIZE / BASE
SEED = 7

# TUNE. Each ground's normal map, as the RMS slope of its relief at 1024 px: sand rippled, scrub
# bushes standing off it, rock rough and cracked. The shader's strength scales all three.
RELIEF = {"desert_sand": 0.25, "desert_scrub": 0.4, "desert_rock": 0.5, "desert_paved": 0.08, "desert_beach": 0.15}

# (sRGB colour, share of the texture) darkest first, from C2's own textures.
PALETTES = {
    "sand": [((0.414, 0.415, 0.268), 0.173), ((0.503, 0.481, 0.321), 0.187), ((0.592, 0.526, 0.389), 0.180),
             ((0.653, 0.559, 0.424), 0.282), ((0.704, 0.597, 0.453), 0.177)],
    "scrub": [((0.274, 0.297, 0.220), 0.116), ((0.424, 0.429, 0.281), 0.260), ((0.565, 0.511, 0.334), 0.267),
              ((0.715, 0.602, 0.415), 0.207), ((0.914, 0.743, 0.518), 0.151)],
    "rock": [((0.295, 0.288, 0.214), 0.072), ((0.389, 0.378, 0.302), 0.188), ((0.457, 0.447, 0.371), 0.269),
             ((0.523, 0.515, 0.441), 0.319), ((0.614, 0.606, 0.536), 0.151)],
}
# The airfield's oiled, rolled surface: not read off C2, which paints no runway. Rock's greys at
# PAVED_SHADE, so it reads darker than the sand round it. TUNE.
PAVED_SHADE = 0.62
PALETTES["paved"] = [(tuple(PAVED_SHADE * c for c in colour), share) for colour, share in PALETTES["rock"]]
# The beach's washed sand: sand's three palest colours lifted BEACH_LIFT toward white, so it reads pale
# against the desert, with none of its olive. Not read off C2's beach1, a strip that paints its sand and
# its water in one. TUNE.
BEACH_LIFT = 0.3
PALETTES["beach"] = [(tuple(c + BEACH_LIFT * (1 - c) for c in colour), share) for colour, share in PALETTES["sand"][2:]]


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
    """Maps a ranked field onto the palette by cumulative share, blending over a soft band."""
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


def sand(rng):
    # Broad pale and dark drifts, a fine grain, and the darkest share as sparse olive speckles.
    drift = band(rng, 96) + 0.5 * band(rng, 32)
    grain = band(rng, 3, 0.7)
    speck = np.maximum(band(rng, 5, 0.6), 0) ** 2
    field = drift + 0.35 * grain - 1.2 * speck + 0.2 * band(rng, 0.75, 0.7)
    # The relief map raises the speckles as tufts, where the picture darkens them.
    return relief(paint(field, PALETTES["sand"]), field, 0.02), field + 2.4 * speck


def scrub(rng):
    # Bushes in clumps: a mid-scale clumping times a small blob scale, the darkest shares, with the
    # pale sand between them; each bush shaded so it stands off the ground.
    clump = band(rng, 48)
    bush = np.maximum(band(rng, 7, 0.5) + 0.8 * clump, 0)
    ground = band(rng, 64) + 0.3 * band(rng, 3, 0.7)
    field = 0.6 * ground - 1.6 * bush + 0.15 * band(rng, 0.75, 0.7)
    return relief(paint(field, PALETTES["scrub"]), -bush, 0.04), bush + 0.3 * ground


def rock(rng):
    # Isotropic blotches cut by ridged cracks, so a face stretched down its slope shows no grain.
    blotch = band(rng, 40) + 0.6 * band(rng, 12) + 0.25 * band(rng, 3, 0.7) + 0.12 * band(rng, 0.75, 0.7)
    cracks = 1 - np.abs(band(rng, 24, 0.4))
    field = blotch - 1.4 * np.clip(cracks - 0.75, 0, None) * 4
    groove = np.clip(cracks - 0.75, 0, None) * 4
    # The relief map cuts the cracks in as grooves; the baked shade keeps the blotches alone.
    return relief(paint(field, PALETTES["rock"]), blotch, 0.05), blotch - groove


def paved(rng):
    # Broad, faint oil stains and a fine grit, isotropic, since the world maps it unturned under a turned runway.
    stain = band(rng, 64) + 0.5 * band(rng, 16)
    grit = band(rng, 1.5, 0.7)
    field = stain + 0.6 * grit
    return relief(paint(field, PALETTES["paved"]), grit, 0.01), grit + 0.3 * stain


def beach(rng):
    # Broad, faint drifts under a fine grain of wind ripples; no speckle, since nothing grows on it.
    drift = band(rng, 96) + 0.5 * band(rng, 24)
    ripple = band(rng, 2, 0.6)
    field = drift + 0.4 * ripple
    return relief(paint(field, PALETTES["beach"]), field, 0.015), 0.3 * drift + ripple


def edge(rgb, rng):
    """The texture as an overlay that is opaque along its bottom row (v = 1) and breaks into
    patches that thin out toward the top. Isotropic noise only: a term varying along u alone
    draws upright spikes, which read as grass blades. A quarter as tall as wide, as C2's own
    edge strip is: the world lays one repeat 256 m along the border and 64 m across it. It tiles
    along u only."""
    rows = SIZE // 4
    v = np.linspace(0.0, 1.0, rows)[:, None]
    patches = 0.45 * band(rng, 20)[:rows] + 0.15 * band(rng, 6)[:rows]
    alpha = np.clip(((v - 0.55) * 3.0) + patches, 0, 1)
    return np.dstack([rgb[:rows], alpha])


def save(rgb, path):
    data = np.clip(np.round(rgb * 255), 0, 255).astype(np.uint8)
    Image.fromarray(data, "RGBA" if data.shape[2] == 4 else "RGB").save(path, "PNG", optimize=True)


def main(argv):
    here = os.path.dirname(os.path.abspath(__file__))
    rng = np.random.default_rng(SEED)
    grounds = {"desert_sand": sand(rng), "desert_scrub": scrub(rng), "desert_rock": rock(rng)}
    textures = {name: rgb for name, (rgb, _) in grounds.items()}
    textures["desert_scrub_edge"] = edge(textures["desert_scrub"], rng)
    textures["desert_rock_edge"] = edge(textures["desert_rock"], rng)
    # Paving draws from its own generator, so the older grounds keep their bytes.
    grounds["desert_paved"] = paved(np.random.default_rng(SEED + 1))
    textures["desert_paved"] = grounds["desert_paved"][0]
    # So do the beach and its edge overlay.
    beach_rng = np.random.default_rng(SEED + 2)
    grounds["desert_beach"] = beach(beach_rng)
    textures["desert_beach"] = grounds["desert_beach"][0]
    textures["desert_beach_edge"] = edge(textures["desert_beach"], beach_rng)
    # The edge overlays blend over a ground that has its own, so they take none.
    for name, (_, height) in grounds.items():
        textures[name + "_normal"] = normals(height, RELIEF[name])
    # A height rising along +u leans the normal toward -u.
    assert normals(np.tile(np.sin(np.linspace(0, 2 * np.pi, SIZE, endpoint=False)), (SIZE, 1)), 0.5)[0, 0, 0] < 0.5
    os.makedirs(os.path.join(here, "hd"), exist_ok=True)
    for name, rgb in textures.items():
        save(rgb, os.path.join(here, "hd", name + ".png.bin"))
        # Box-filtered, as a texture's own mip would be, so both sets read alike from a distance.
        big = Image.open(os.path.join(here, "hd", name + ".png.bin"))
        small = big.resize((big.width // int(SCALE), big.height // int(SCALE)), Image.BOX)
        small.save(os.path.join(here, name + ".png.bin"), "PNG", optimize=True)

    if "--sheet" in argv:
        # Each texture tiled 2 x 2 at the original's size, an edge over the sand it is laid on.
        sheet = Image.new("RGB", (BASE * 2 * len(textures), BASE * 2))
        sand_img = Image.open(os.path.join(here, "desert_sand.png.bin")).convert("RGBA")
        for k, name in enumerate(textures):
            img = Image.open(os.path.join(here, name + ".png.bin")).convert("RGBA")
            # An edge strip is drawn 64 m across a 256 m repeat, so shown stretched to square.
            img = img.resize((BASE, BASE))
            over = sand_img.copy() if name.endswith("_edge") else Image.new("RGBA", img.size)
            over.alpha_composite(img)
            for dx in (0, BASE):
                for dy in (0, BASE):
                    sheet.paste(over.convert("RGB"), (k * BASE * 2 + dx, dy))
        sheet.save(argv[argv.index("--sheet") + 1])


if __name__ == "__main__":
    main(sys.argv[1:])
