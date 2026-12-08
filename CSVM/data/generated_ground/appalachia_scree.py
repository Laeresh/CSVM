"""The rock faces' talus picture (PLAN-appalachia-biome B24): the talus ground picture with its contrast eased and
its tone moved between the rock and the meadow, so the band sits between them. The alpha follows an island-sized
noise, whole on its top quarter and 0.7 to 0.78 elsewhere. The world draws it blended on the faces' tilted
map with the fade as vertex alpha, so a fringe thins out with no cut edge. Fewer than 45 % of the texels stand at
200 or above, so the runtime blends it (TextureArchive.AlphaIsSoft).
Run after appalachia_ground.py: python appalachia_scree.py. Writes <stem>_scree.png.bin into hd/ and beside it."""

import os
import sys

import numpy as np
from PIL import Image

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from ground_textures import BASE, HERE, band, rank  # noqa: E402

SEED = 9024
# (gain, wavelength in 256 px units): islands of 6 m and 2 m at the rock's 48 m repeat, which the talus shares. TUNE.
NOISE = ((1.0, 32), (0.5, 10.7))

# TUNE. The share of texels drawn whole, and the alpha of the rest. The runtime classifies the 256 px picture,
# whose box filter lifts 0.25 to 0.37 of its texels to 200 or above; 0.45 there would make it scissor.
WHOLE = 0.25
GAP_ALPHA = (0.7, 0.78)
# TUNE. How much of the talus picture's contrast is kept, and the mean colour it is moved to: halfway between the
# sandstone's and the meadow's, darker, so the stones neither glow beside the grass nor beside the shaded rock.
CONTRAST = 0.9
MEAN = (98, 94, 80)


def scree(stem, rng):
    rgb = np.asarray(Image.open(os.path.join(HERE, "hd", stem + ".png.bin")).convert("RGB")).astype(float)
    q = rank(sum(gain * band(rng, wavelength) for gain, wavelength in NOISE))
    lo, hi = GAP_ALPHA
    alpha = np.where(q >= 1 - WHOLE, 1.0, lo + ((hi - lo) * q / (1 - WHOLE)))
    mean = rgb.reshape(-1, 3).mean(axis=0)
    rgb = np.asarray(MEAN) + (CONTRAST * (rgb - mean))
    big = Image.fromarray(np.dstack([np.clip(np.round(rgb), 0, 255), np.round(255 * alpha)]).astype(np.uint8), "RGBA")
    big.save(os.path.join(HERE, "hd", stem + "_scree.png.bin"), "PNG", optimize=True)
    small = big.resize((BASE, BASE), Image.BOX)
    small.save(os.path.join(HERE, stem + "_scree.png.bin"), "PNG", optimize=True)
    for name, pic in (("hd", big), ("256", small)):
        a = np.asarray(pic)[:, :, 3]
        print(f"{stem} {name}: {(a >= 200).mean():.2f} of texels at 200 or above, alpha {a.min()}..{a.max()}")


if __name__ == "__main__":
    generator = np.random.default_rng(SEED)
    scree("appalachia_talus", generator)
