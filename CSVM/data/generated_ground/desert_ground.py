"""Generates the generated desert's own ground textures: sand, scrub and rock, and the two edge
overlays that fade scrub and rock onto their neighbours. Nothing here is drawn from the game's
pixels: each texture is tileable noise shaped for its ground, mapped onto a five-colour palette
whose colours and shares were read off C2's terpat04, terpat01 and cliff01 (k-means, k=5), the
way the vegetation generators take their colours from the cards.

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

# (sRGB colour, share of the texture) darkest first, from C2's own textures.
PALETTES = {
    "sand": [((0.414, 0.415, 0.268), 0.173), ((0.503, 0.481, 0.321), 0.187), ((0.592, 0.526, 0.389), 0.180),
             ((0.653, 0.559, 0.424), 0.282), ((0.704, 0.597, 0.453), 0.177)],
    "scrub": [((0.274, 0.297, 0.220), 0.116), ((0.424, 0.429, 0.281), 0.260), ((0.565, 0.511, 0.334), 0.267),
              ((0.715, 0.602, 0.415), 0.207), ((0.914, 0.743, 0.518), 0.151)],
    "rock": [((0.295, 0.288, 0.214), 0.072), ((0.389, 0.378, 0.302), 0.188), ((0.457, 0.447, 0.371), 0.269),
             ((0.523, 0.515, 0.441), 0.319), ((0.614, 0.606, 0.536), 0.151)],
}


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


def sand(rng):
    # Broad pale and dark drifts, a fine grain, and the darkest share as sparse olive speckles.
    drift = band(rng, 96) + 0.5 * band(rng, 32)
    grain = band(rng, 3, 0.7)
    speck = np.maximum(band(rng, 5, 0.6), 0) ** 2
    field = drift + 0.35 * grain - 1.2 * speck + 0.2 * band(rng, 0.75, 0.7)
    return relief(paint(field, PALETTES["sand"]), field, 0.02)


def scrub(rng):
    # Bushes in clumps: a mid-scale clumping times a small blob scale, the darkest shares, with the
    # pale sand between them; each bush shaded so it stands off the ground.
    clump = band(rng, 48)
    bush = np.maximum(band(rng, 7, 0.5) + 0.8 * clump, 0)
    ground = band(rng, 64) + 0.3 * band(rng, 3, 0.7)
    field = 0.6 * ground - 1.6 * bush + 0.15 * band(rng, 0.75, 0.7)
    return relief(paint(field, PALETTES["scrub"]), -bush, 0.04)


def rock(rng):
    # Isotropic blotches cut by ridged cracks, so a face stretched down its slope shows no grain.
    blotch = band(rng, 40) + 0.6 * band(rng, 12) + 0.25 * band(rng, 3, 0.7) + 0.12 * band(rng, 0.75, 0.7)
    cracks = 1 - np.abs(band(rng, 24, 0.4))
    field = blotch - 1.4 * np.clip(cracks - 0.75, 0, None) * 4
    return relief(paint(field, PALETTES["rock"]), blotch, 0.05)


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
    textures = {"desert_sand": sand(rng), "desert_scrub": scrub(rng), "desert_rock": rock(rng)}
    textures["desert_scrub_edge"] = edge(textures["desert_scrub"], rng)
    textures["desert_rock_edge"] = edge(textures["desert_rock"], rng)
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
