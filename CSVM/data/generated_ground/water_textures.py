"""The inland water's pictures, shared by every biome that lays lines (GeneratedWater). Run it to write
them beside this script: python water_textures.py [--sheet <path>].

Both pictures tile and are laid in a line's own frame: u runs downstream, v across. The runtime scrolls u
with the flow, so the streaks run with the water.

  water_normal.png.bin  the surface's small waves as a tangent-space normal map (x along u, y along v, z out,
                        each 0.5 + 0.5 n): boils and wavelets drawn out along the flow.
  water_foam.png.bin    R: white-water streaks drawn far out along the flow, ranked so a threshold picks a
                        share of the picture. G: a finer foam lace, ranked. B: round boulder blobs a rapid
                        breaks over, ranked.

Written as PNG bytes under .png.bin, as the ground pictures are (Godot imports no .bin).
"""

import os
import sys

import numpy as np
from PIL import Image

sys.dont_write_bytecode = True

HERE = os.path.dirname(os.path.abspath(__file__))
SIZE = 512
SEED = 5150


def band(rng, wavelength, stretch=1.0, width=0.5):
    """Tileable noise with its energy around one wavelength in pixels across, `stretch` times longer along
    u. Zero mean, unit spread."""
    f = np.fft.fftfreq(SIZE)
    r = np.hypot(f[None, :] * stretch, f[:, None])
    f0 = 1.0 / wavelength
    spectrum = np.exp(-((np.log(np.maximum(r, 1e-6) / f0)) ** 2) / (2 * width ** 2))
    spectrum[0, 0] = 0
    n = np.real(np.fft.ifft2(np.fft.fft2(rng.standard_normal((SIZE, SIZE))) * spectrum))
    return (n - n.mean()) / n.std()


def rank(field):
    """The field's values replaced by their rank, 0..1, so a threshold in the shader is a share of the picture."""
    order = field.ravel().argsort()
    out = np.empty(field.size)
    out[order] = np.linspace(0.0, 1.0, field.size)
    return out.reshape(field.shape)


def normals(height, slope):
    """A tangent-space normal map of the height field at an RMS slope of `slope`; x along +u, y along +v."""
    gx = np.roll(height, -1, 1) - np.roll(height, 1, 1)
    gy = np.roll(height, -1, 0) - np.roll(height, 1, 0)
    k = slope / np.sqrt(np.mean(gx ** 2 + gy ** 2))
    n = np.dstack([-k * gx, -k * gy, np.ones_like(height)])
    return 0.5 + 0.5 * n / np.linalg.norm(n, axis=2, keepdims=True)


def blobs(rng, count, radius):
    """Round blobs on a torus, each its own size, 1 at a blob's middle falling to 0 at its rim."""
    y, x = np.mgrid[0:SIZE, 0:SIZE]
    out = np.zeros((SIZE, SIZE))
    for _ in range(count):
        cx, cy = rng.uniform(0, SIZE, 2)
        r = radius * rng.uniform(0.5, 1.5)
        dx = (x - cx + SIZE / 2) % SIZE - SIZE / 2
        dy = (y - cy + SIZE / 2) % SIZE - SIZE / 2
        out = np.maximum(out, 1 - np.hypot(dx * rng.uniform(0.8, 1.6), dy) / r)
    return np.clip(out, 0, 1)


def save(rgb, path):
    data = np.clip(np.round(rgb * 255), 0, 255).astype(np.uint8)
    Image.fromarray(data, "RGB").save(path, "PNG", optimize=True)


def main(argv):
    rng = np.random.default_rng(SEED)
    # Wavelets a sixteenth to a quarter of the picture across, two to three times longer along the flow.
    height = 1.0 * band(rng, 96, 2.0) + 0.6 * band(rng, 40, 2.5) + 0.35 * band(rng, 16, 3.0)
    normal = normals(height, 0.22)
    streaks = rank(band(rng, 48, 6.0) + 0.5 * band(rng, 14, 4.0))
    lace = rank(band(rng, 10, 1.5) + 0.5 * band(rng, 5, 1.0))
    rocks = rank(blobs(rng, 40, 18) + 0.02 * band(rng, 8))
    save(normal, os.path.join(HERE, "water_normal.png.bin"))
    save(np.dstack([streaks, lace, rocks]), os.path.join(HERE, "water_foam.png.bin"))
    if "--sheet" in argv:
        sheet = np.concatenate([normal, np.dstack([streaks] * 3), np.dstack([lace] * 3), np.dstack([rocks] * 3)], axis=1)
        save(sheet, argv[argv.index("--sheet") + 1])


if __name__ == "__main__":
    main(sys.argv[1:])
