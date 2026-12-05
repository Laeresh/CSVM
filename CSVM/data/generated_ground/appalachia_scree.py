"""The rock faces' talus picture (PLAN-appalachia-biome B24): the talus as a tiling picture whose
alpha is a stone-sized noise from 0.5 to 1. The world draws it on the faces' tilted map with the fade as vertex
alpha and cuts it out where the two multiplied fall under 0.5, so a fringe ends in islands, not on a gradient.
More than 45 % of the texels stand at 200 or above, so the runtime scissors it (TextureArchive.AlphaIsSoft).
Run after appalachia_ground.py: python appalachia_scree.py. Writes <stem>_scree.png.bin into hd/ and beside it."""

import os
import sys

import numpy as np
from PIL import Image

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from ground_textures import BASE, HERE, band, rank  # noqa: E402

SEED = 9024
# (gain, wavelength in metres at the ground's 256 m repeat): stones and their clusters. TUNE.
NOISE = ((1.0, 6), (0.5, 2))


def scree(stem, rng):
    rgb = np.asarray(Image.open(os.path.join(HERE, "hd", stem + ".png.bin")).convert("RGB"))
    q = rank(sum(gain * band(rng, wavelength) for gain, wavelength in NOISE))
    alpha = np.round(255 * (0.5 + (0.5 * q ** 0.7))).astype(np.uint8)
    big = Image.fromarray(np.dstack([rgb, alpha]), "RGBA")
    big.save(os.path.join(HERE, "hd", stem + "_scree.png.bin"), "PNG", optimize=True)
    small = big.resize((BASE, BASE), Image.BOX)
    small.save(os.path.join(HERE, stem + "_scree.png.bin"), "PNG", optimize=True)
    for name, pic in (("hd", big), ("256", small)):
        a = np.asarray(pic)[:, :, 3]
        print(f"{stem} {name}: {(a >= 200).mean():.2f} of texels at 200 or above, alpha {a.min()}..{a.max()}")


if __name__ == "__main__":
    generator = np.random.default_rng(SEED)
    scree("appalachia_talus", generator)
