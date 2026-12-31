"""The sprites of our own explosion, fire, smoke and ember effects (src/Mech3/Generated/GeneratedEffects.cs): python effects.py.

Writes effects/fx_*.png.bin beside this file, each a square RGBA sprite a puffer draws as a camera-facing quad. The
look follows the original game's puffer sprites, soft lumps at low resolution, at twice their 64 pixels:

  fx_burst1..6  the fireball's flipbook, white-hot lumps cooling through orange to dark red, hot out to its edge
  fx_flame1..4  the wreck fire's flipbook, standing tongues that rise, tear and darken
  fx_smoke1..3  smoke puffs lit from the upper left, a neutral grey the effect's COLORS ramp tints
  fx_ember      one spark, tinted by its ramp as it cools
  fx_jet1..5    a tongue of white water thrown up, torn at its tip
  fx_drops1..2  a handful of falling drops
  fx_foam       the foam a splash leaves, seen from above

Every sprite is drawn from its own fixed seed, so a rerun writes the same bytes. Needs numpy only.
"""

import os
import struct
import sys
import zlib

import numpy as np

sys.dont_write_bytecode = True

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "effects")
N = 128

# Temperature to colour, black body by eye: soot, dark red, red, orange, yellow, white-hot. TUNE.
HEAT = [(0.00, (22, 14, 12)), (0.22, (110, 18, 8)), (0.42, (212, 58, 10)), (0.62, (250, 136, 20)),
        (0.80, (255, 212, 88)), (1.00, (255, 246, 214))]


def grid(n=N):
    """The sprite's pixel centres as x right and y up, both in [-1, 1]."""
    a = (np.arange(n) + 0.5) / n * 2.0 - 1.0
    return np.meshgrid(a, -a)


def smoothstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def noise(rng, n, cells):
    """Smooth value noise in [0, 1]: a random lattice of cells x cells, bilinearly read with eased weights."""
    lattice = rng.random((cells + 1, cells + 1))
    at = np.arange(n) / n * cells
    i = at.astype(int)
    f = at - i
    f = f * f * (3.0 - 2.0 * f)
    top = lattice[i][:, i] * (1 - f)[None, :] + lattice[i][:, i + 1] * f[None, :]
    bottom = lattice[i + 1][:, i] * (1 - f)[None, :] + lattice[i + 1][:, i + 1] * f[None, :]
    return top * (1 - f)[:, None] + bottom * f[:, None]


def fbm(rng, n=N, cells=4, octaves=4):
    total, weight, amp = np.zeros((n, n)), 0.0, 1.0
    for o in range(octaves):
        total += amp * noise(rng, n, cells << o)
        weight += amp
        amp *= 0.5
    return total / weight


def lumps(rng, count, spread, small, large, drift=1.0, squash=1.0):
    """Soft round lumps scattered inside a disc of radius spread: the cauliflower body of a burst or a puff, as
    the union of their densities. drift pushes each lump out from the middle, squash flattens the scatter in y."""
    x, y = grid()
    body = np.zeros((N, N))
    for i in range(count):
        # Even in angle and in area, each jittered, so no side of the body is left bare.
        r, a = spread * np.sqrt((i + rng.random()) / count), i * 2.39996 + rng.uniform(-0.4, 0.4)
        cx, cy = r * np.cos(a) * drift, r * np.sin(a) * drift * squash
        size = small + (large - small) * rng.random()
        body = np.maximum(body, np.exp(-(((x - cx) ** 2 + (y - cy) ** 2) / (size * size))))
    return body


def blur(a, passes=1):
    for _ in range(passes):
        p = np.pad(a, 1, mode="edge")
        a = (p[:-2, 1:-1] + p[2:, 1:-1] + p[1:-1, :-2] + p[1:-1, 2:] + 4.0 * p[1:-1, 1:-1]) / 8.0
    return a


def heat_colour(t):
    stops = np.array([s for s, _ in HEAT])
    return np.stack([np.interp(t, stops, np.array([c[k] for _, c in HEAT], dtype=float)) for k in range(3)], axis=-1)


def edge(x, y, inner=0.72, outer=0.97):
    """One at the middle, zero at the sprite's rim, so no quad shows its square."""
    return 1.0 - smoothstep(inner, outer, np.sqrt(x * x + y * y))


def burst(k):
    """Frame k of 6. One lump layout for the whole flipbook, drifting outward as it cools and tears.

    The colour stays hot out to the sprite's edge and only the alpha falls there. A sprite that darkened toward its
    own rim would read as a ball of its own, and a fireball of them as a cluster of small blasts. The whole frame
    cools instead, so overlapping sprites of one age merge into one body."""
    x, y = grid()
    body = lumps(np.random.default_rng(4101), 19, 0.58, 0.22, 0.34, drift=1.0 + 0.05 * k)
    core = lumps(np.random.default_rng(4102), 9, 0.40, 0.16, 0.26, drift=1.0 + 0.05 * k)
    detail = fbm(np.random.default_rng(4110 + k), cells=5)
    tear = fbm(np.random.default_rng(4103), cells=6, octaves=3)
    level = (0.66, 0.59, 0.52, 0.45, 0.38, 0.30)[k]
    hole = (0.00, 0.00, 0.05, 0.16, 0.30, 0.44)[k]
    heat = np.clip(level + 0.40 * core + 0.08 * body + 0.24 * (detail - 0.5), 0.0, 1.0)
    alpha = smoothstep(0.06, 0.66, body - hole * smoothstep(0.35, 0.75, tear) * 1.6) * edge(x, y, 0.60)
    alpha *= (1.0, 1.0, 0.96, 0.88, 0.74, 0.52)[k]
    return heat_colour(blur(heat, 3)), blur(alpha, 3)


def flame(k):
    """Frame k of 4: tongues standing on the sprite's lower edge, each leaning and tapering to its tip."""
    rng = np.random.default_rng(4201)
    x, y = grid()
    up = (y + 0.92) / 1.84
    # A slow sideways warp, stronger up the tongue, so no edge is a ruled curve.
    x = x + 0.16 * (fbm(np.random.default_rng(4202 + k), cells=3, octaves=3) - 0.5) * (0.4 + up)
    lick = np.zeros((N, N))
    for i in range(7):
        cx, tall, wide = -0.5 + i / 6.0 + rng.uniform(-0.07, 0.07), rng.uniform(0.5, 1.0), rng.uniform(0.15, 0.26)
        lean, phase = rng.uniform(-0.18, 0.18), rng.uniform(0.0, 6.28)
        tall *= (0.85, 1.0, 1.05, 1.0)[k]
        h = np.clip(up / tall, 0.0, 1.0)
        mid = cx + lean * h + 0.07 * np.sin(phase + 7.0 * h + 1.7 * k) * h
        width = wide * (1.0 - h) ** 0.8 + 0.015
        lick = np.maximum(lick, np.exp(-((x - mid) / width) ** 2) * (1.0 - h ** 3) * (up >= 0.0))
    # A bed of fire under the tongues, so a flame is rooted and not a row of separate blades.
    bed = np.clip(1.0 - up / (0.42, 0.40, 0.34, 0.24)[k], 0.0, 1.0) ** 0.6
    lick = np.maximum(lick, 0.9 * np.exp(-(x / 0.62) ** 2) * bed * (up >= 0.0))
    detail = fbm(np.random.default_rng(4210 + k), cells=6)
    tear = fbm(np.random.default_rng(4203), cells=7, octaves=3)
    # Hot at the root and the tongue's heart, red at its edge and tip, cooling frame by frame. The floor keeps a
    # tongue's edge red and not soot: a dark edge outlines each sprite of a fire.
    floor = (0.40, 0.38, 0.35, 0.31)[k]
    heat = np.clip(floor + lick * (0.56 - 0.34 * up) * (1.0, 0.9, 0.74, 0.55)[k] + 0.22 * (detail - 0.5), 0.0, 1.0)
    hole = (0.0, 0.10, 0.34, 0.56)[k]
    alpha = smoothstep(0.14, 0.60, lick - hole * smoothstep(0.30, 0.70, tear) * 1.5) * (1.0 - smoothstep(0.78, 0.98, np.maximum(np.abs(x), y)))
    alpha *= smoothstep(-0.98, -0.80, y) * (1.0, 1.0, 0.9, 0.7)[k]
    return heat_colour(blur(heat, 2)), blur(alpha, 2)


def smoke(k):
    """Puff k of 3: lumps shaded by a light from the upper left, read off the density's own slope.

    The shading is shallow and the alpha falls over half the puff's radius, so a column of puffs reads as one
    body of smoke and not as a chain of balls."""
    rng = np.random.default_rng(4301 + k)
    x, y = grid()
    body = blur(lumps(rng, 14, 0.58, 0.19, 0.32), 2)
    detail = fbm(rng, cells=5)
    dense = np.clip(body + 0.30 * (detail - 0.5), 0.0, 1.0)
    gy, gx = np.gradient(dense)
    # The image's rows run down, so a lump's upper left flank has both slopes positive.
    lit = np.clip(0.5 + 2.6 * (gx + gy), 0.0, 1.0)
    grey = 138.0 + 84.0 * blur(lit, 4)
    alpha = smoothstep(0.08, 0.74, dense) * edge(x, y, 0.55) * 0.9
    return np.repeat(np.clip(grey, 0.0, 255.0)[..., None], 3, axis=-1), blur(alpha, 3)

def ember():
    n = 32
    x, y = grid(n)
    d = np.sqrt(x * x + y * y)
    rgb = np.stack([np.full((n, n), 255.0), 235.0 - 70.0 * smoothstep(0.1, 0.7, d), 190.0 - 150.0 * smoothstep(0.05, 0.6, d)], axis=-1)
    return rgb, np.exp(-(d / 0.42) ** 2) * (1.0 - smoothstep(0.75, 1.0, d))


def jet(k):
    """Tongue k of 5 of white water: strands that part toward the tip, on a body widest at two thirds of its height."""
    rng = np.random.default_rng(4501 + k)
    x, y = grid()
    up = (y + 1.0) / 2.0
    x = x + 0.22 * (fbm(rng, cells=2, octaves=3) - 0.5) * up
    body = np.zeros((N, N))
    for i in range(11):
        lean, tall, wide = rng.uniform(-0.55, 0.55), rng.uniform(0.55, 0.98), rng.uniform(0.07, 0.16)
        h = np.clip(up / tall, 0.0, 1.0)
        width = wide * (0.7 + 1.1 * h) * (1.0 - h ** 6)
        body = np.maximum(body, np.exp(-((x - lean * h ** 1.3) / (width + 1e-3)) ** 2) * (up < tall))
    # Strands: noise fine across the tongue and long along it.
    fine = noise(rng, N, 30)
    fine = np.mean([np.roll(fine, s, axis=0) for s in range(-10, 11)], axis=0) * 2.2 - 0.6
    strands = 0.6 * fine + 0.4 * fbm(rng, cells=9, octaves=3)
    tear = smoothstep(0.25, 0.75, strands + 0.25 - 0.45 * up)
    alpha = body * (0.35 + 0.65 * tear) * smoothstep(-0.98, -0.45, y) * (1.0 - smoothstep(0.74, 0.97, np.maximum(np.abs(x), y)))
    # Specks torn off the tips.
    for _ in range(46):
        cx, cy, r = rng.normal(0.0, 0.36), rng.uniform(-0.1, 0.85), rng.uniform(0.008, 0.024)
        alpha = np.maximum(alpha, 0.8 * np.exp(-(((x - cx) / r) ** 2 + ((y - cy) / (1.7 * r)) ** 2)) * (abs(cx) < 0.85))
    grey = 226.0 + 29.0 * np.clip(0.25 + 0.8 * strands, 0.0, 1.0)
    return np.repeat(grey[..., None], 3, axis=-1), blur(np.clip(alpha, 0.0, 1.0), 1)


def drops(k):
    rng = np.random.default_rng(4601 + k)
    x, y = grid()
    alpha = np.zeros((N, N))
    for _ in range(38):
        a, d, r = rng.uniform(0.0, 6.28), 0.86 * np.sqrt(rng.random()), rng.uniform(0.010, 0.034)
        alpha = np.maximum(alpha, rng.uniform(0.5, 1.0) * np.exp(-(((x - d * np.cos(a)) / r) ** 2 + ((y - d * np.sin(a)) / (1.8 * r)) ** 2)))
    return np.full((N, N, 3), 240.0), alpha


def foam():
    """Lace: the thin walls between cells of open water, dense round the middle and in a torn ring at the rim."""
    n = 256
    rng = np.random.default_rng(4701)
    x, y = grid(n)
    far = np.sqrt(x * x + y * y) + 0.16 * (fbm(rng, n, 4) - 0.5) * 2.0
    lace = np.zeros((n, n))
    for cells, share in ((13, 0.6), (27, 0.4)):
        px, py = rng.random((cells, cells)), rng.random((cells, cells))
        gx, gy = (x + 1.0) / 2.0 * cells, (y + 1.0) / 2.0 * cells
        gx, gy = gx + 2.6 * (fbm(rng, n, 5) - 0.5), gy + 2.6 * (fbm(rng, n, 5) - 0.5)
        near = np.full((2, n, n), 9.0)
        for dy in (-1, 0, 1):
            for dx in (-1, 0, 1):
                cx, cy = np.floor(gx).astype(int) + dx, np.floor(gy).astype(int) + dy
                d = np.hypot(cx + px[cy % cells, cx % cells] - gx, cy + py[cy % cells, cx % cells] - gy)
                near = np.sort(np.concatenate([near, d[None]]), axis=0)[:2]
        lace += share * (1.0 - smoothstep(0.03, 0.34, near[1] - near[0]))
    dense = 0.75 * (1.0 - smoothstep(0.05, 0.62, far)) + 0.6 * np.exp(-((far - 0.74) / 0.1) ** 2)
    alpha = np.clip(lace * 1.25 + dense - 0.55 + 0.5 * (fbm(rng, n, 6) - 0.5), 0.0, 1.0) * (1.0 - smoothstep(0.76, 0.95, far))
    alpha *= 1.0 - smoothstep(0.88, 0.99, np.sqrt(x * x + y * y))
    return np.full((n, n, 3), 238.0), blur(alpha, 1)


def write(name, rgb, alpha):
    """An 8-bit RGBA PNG, written by hand so the script needs no image library."""
    pixels = np.dstack([np.clip(rgb, 0.0, 255.0), np.clip(alpha, 0.0, 1.0) * 255.0]).round().astype(np.uint8)
    h, w = pixels.shape[:2]
    rows = b"".join(b"\x00" + pixels[r].tobytes() for r in range(h))

    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))

    png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0)) \
        + chunk(b"IDAT", zlib.compress(rows, 9)) + chunk(b"IEND", b"")
    with open(os.path.join(OUT, name + ".png.bin"), "wb") as f:
        f.write(png)
    print(f"{name}: {w}x{h}, {len(png)} bytes")


def main():
    os.makedirs(OUT, exist_ok=True)
    for k in range(6):
        write(f"fx_burst{k + 1}", *burst(k))
    for k in range(4):
        write(f"fx_flame{k + 1}", *flame(k))
    for k in range(3):
        write(f"fx_smoke{k + 1}", *smoke(k))
    write("fx_ember", *ember())
    for k in range(5):
        write(f"fx_jet{k + 1}", *jet(k))
    for k in range(2):
        write(f"fx_drops{k + 1}", *drops(k))
    write("fx_foam", *foam())


if __name__ == "__main__":
    main()
