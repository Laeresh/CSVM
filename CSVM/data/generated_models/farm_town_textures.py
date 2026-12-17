"""The farm-town models' tiling textures, painted in numpy: one small sRGB image per material.

Every image is original work, no game texture is read. A tiling material is painted seamless over
TILE_M metres (its tile), and a model maps it by metres (farm_town.py, poly). A face-normalised
material (a window, a door, a lattice bay) is painted for one face and mapped 0..1 across it.
Rows run bottom up: row 0 is v = 0, the foot of the surface, so the PNG written as is puts it there
through the glTF exporter's v flip (city_blender.to_object). A material named *.cutout carries
alpha, is double sided, and is discarded below half alpha, the city's cut-out convention.
"""

import math
import zlib

import numpy as np

from city_atlas import _blur  # noqa: F401  (a wrapped box blur, seamless across tile edges)

N = 128


def _rng(name):
    return np.random.default_rng(zlib.crc32(name.encode()))


def _noise(shape, r, rng):
    a = _blur(rng.standard_normal(shape), r)
    return a / (a.std() + 1e-9)


def _grain(n, along, rng, vertical):
    """Wood grain: noise blurred long along the board and short across it, wrapped."""
    a = rng.standard_normal((n, n))
    ax = 0 if vertical else 1
    a = sum(np.roll(a, k, axis=ax) for k in range(-along, along + 1)) / (2 * along + 1)
    return a / (a.std() + 1e-9)


def _rgb(shade, col):
    return np.clip(shade[..., None] * np.array(col)[None, None, :], 0, 1)


def boards(name, col, k=16, vertical=False, weather=0.0, bands=0):
    """Board siding over a 2 m tile: k boards a tile, clapboard (horizontal, a lap shadow under
    each board) or board and batten (vertical, a pale batten on each seam). weather greys and
    blotches it; bands puts that many darker trim boards across the tile (an elevator's girts)."""
    rng = _rng(name)
    n = N
    px = n // k
    t = np.arange(n)
    idx = (t // px)
    across = (t % px)
    jit = rng.uniform(-1, 1, k) * (0.05 + 0.08 * weather)
    shade = 1 + 0.05 * (1 + weather) * _grain(n, 10, rng, vertical)
    if vertical:
        shade += jit[idx][None, :]
        shade = np.where((across == 0)[None, :], shade * 0.62, shade)
        shade = np.where((across == 1)[None, :], shade * 1.12, shade)
    else:
        shade += jit[idx][:, None]
        shade = np.where((across == px - 1)[:, None], shade * 0.68, shade)
        shade = np.where((across == px - 2)[:, None], shade * 0.86, shade)
    # Butt joints: one dark line across each board at a random point along it.
    for b in range(k):
        j = rng.integers(0, n)
        if vertical:
            shade[j, b * px:(b + 1) * px] *= 0.75
        else:
            shade[b * px:(b + 1) * px, j] *= 0.75
    for b in range(bands):
        y = (b * n) // max(bands, 1)
        shade[y:y + 4, :] *= 0.8
        shade[y + 4, :] *= 0.6
    img = _rgb(shade, col)
    if weather:
        blot = _noise((n, n), 6, rng)
        grey = np.mean(img, axis=2, keepdims=True)
        mix = np.clip(0.35 + 0.25 * blot, 0, 1)[..., None] * weather
        img = img * (1 - mix) + grey * 1.05 * mix
        streak = _blur(rng.standard_normal((1, n)), 1)[0]
        img *= (1 + 0.06 * weather * streak)[None, :, None]
    return np.clip(img, 0, 1)


def char():
    """Charred timber and ash: black with brown char and grey ash patches, cracked into blocks."""
    rng = _rng("char")
    n = N
    big = _noise((n, n), 8, rng)
    fine = _noise((n, n), 1, rng)
    img = np.ones((n, n, 3)) * np.array((0.07, 0.06, 0.05))
    brown = np.array((0.17, 0.10, 0.06))
    ash = np.array((0.26, 0.25, 0.24))
    img = img + np.clip(big - 0.5, 0, 1.5)[..., None] / 1.5 * (brown - img)
    img = img + np.clip(-big - 1.3, 0, 1.0)[..., None] * (ash - img)
    # Alligator cracks: a jittered block grid, the seams darker.
    y, x = np.mgrid[0:n, 0:n]
    off = (y // 8 % 2) * 5
    seam = ((x + off) % 11 == 0) | (y % 8 == 0)
    img = np.where(seam[..., None], img * 0.45, img)
    img *= (1 + 0.15 * fine)[..., None]
    return np.clip(img, 0, 1)


def shingle(name, col):
    """Wood shingles over a 2 m tile: rows of 0.25 m, tabs of random width, a shadow under each row."""
    rng = _rng(name)
    n = N
    rows = 8
    px = n // rows
    shade = 1 + 0.06 * _grain(n, 3, rng, True)
    for r in range(rows):
        x = int(rng.integers(0, 20))
        while x < n + 20:
            w = int(rng.integers(10, 24))
            shade[r * px:(r + 1) * px, [i % n for i in range(x, x + w)]] += rng.uniform(-0.1, 0.1)
            shade[r * px:(r + 1) * px, x % n] *= 0.6
            x += w
        shade[r * px:r * px + 2, :] *= 0.55
    return _rgb(shade, col)


def tin(name, col, rust=0.0):
    """Standing-seam tin over a 2.4 m tile: a seam every 0.6 m, streaks down the slope; rust mixes
    in rust-brown patches and runs."""
    rng = _rng(name)
    n = N
    shade = 1 + 0.03 * _noise((n, n), 3, rng)
    x = np.arange(n)
    shade = shade * np.where((x % 32 == 0)[None, :], 1.25, 1.0) * np.where((x % 32 == 1)[None, :], 0.7, 1.0)
    streak = _blur(rng.standard_normal((1, n)), 1)[0]
    shade = shade * (1 + 0.05 * streak)[None, :]
    img = _rgb(shade, col)
    if rust:
        run = _noise((n, n), 2, rng) + 1.5 * np.repeat(_blur(rng.standard_normal((1, n)), 2), n, axis=0)
        r = np.clip((run + 0.3) * rust, 0, 1)[..., None]
        img = img * (1 - r) + np.array((0.40, 0.22, 0.12)) * shade[..., None] * r
    return np.clip(img, 0, 1)


def corrugated(name, rust=0.0, tone=(0.60, 0.61, 0.62)):
    """A grain bin's corrugated galvanised sheet over a 2 m tile: a horizontal rib every 0.0625 m,
    a vertical sheet lap every metre with a rivet row; rust runs down from the laps."""
    rng = _rng(name)
    n = N
    y, x = np.mgrid[0:n, 0:n]
    shade = 1 + 0.13 * np.sin(2 * np.pi * y / 4) + 0.03 * _noise((n, n), 2, rng)
    shade = np.where(x % 64 == 0, shade * 0.6, shade)
    shade = np.where((x % 64 == 3) & (y % 8 == 2), shade * 0.5, shade)
    shade = np.where(y % 64 == 0, shade * 0.75, shade)
    if rust:
        # Streaks run down (to lower rows) from points on the horizontal seams, the sheet laps and
        # a few dents, each a narrow wavering trail fading with distance; the sheet stays grey between.
        src = [(rng.uniform(0, n), s, 1.0) for s in (0, 64) for _ in range(5)]
        src += [(lap + 3, rng.uniform(0, n), 0.8) for lap in (0, 64) for _ in range(3)]
        dents = [(rng.uniform(0, n), rng.uniform(0, n)) for _ in range(3)]
        src += [(dx, dy, 1.0) for dx, dy in dents]
        mask = np.zeros((n, n))
        for sx, sy, s in src:
            down = (sy - y) % n
            wob = sx + 1.5 * np.sin(down / 6.0 + sx)
            dx = (x - wob + n / 2) % n - n / 2
            length, width = rng.uniform(18, 45), rng.uniform(1.2, 2.6)
            mask += s * rng.uniform(0.5, 0.9) * np.exp(-down / length) * np.exp(-(dx / width) ** 2) * (down < 0.7 * n)
        for dx0, dy0 in dents:
            d = np.hypot((x - dx0 + n / 2) % n - n / 2, (y - dy0 + n / 2) % n - n / 2)
            shade = shade * np.where(d < 5, 0.78 + 0.04 * d, 1.0)
    img = _rgb(shade, tone)
    if rust:
        r = np.clip(mask, 0, 0.85)[..., None] * rust
        img = img * (1 - r) + np.array((0.40, 0.22, 0.11)) * shade[..., None] * r
    return np.clip(img, 0, 1)


def concrete():
    """Slip-formed concrete over a 4.8 m tile: a form line every 1.2 m, mottling, faint streaks."""
    rng = _rng("concrete")
    n = N
    shade = 1 + 0.035 * _noise((n, n), 4, rng) + 0.02 * _noise((n, n), 1, rng)
    y = np.arange(n)
    shade = shade * np.where((y % 32 == 0)[:, None], 0.9, 1.0)
    streak = _blur(rng.standard_normal((1, n)), 2)[0]
    shade = shade * (1 + 0.04 * streak)[None, :]
    return _rgb(shade, (0.71, 0.70, 0.67))


def silo():
    """A silo's slip-formed concrete over a 4.8 m tile: the plain concrete's form lines and mottle, a
    vertical form seam every 1.2 m, and grey-brown water stains streaking down."""
    rng = _rng("silo")
    n = N
    img = concrete()
    x = np.arange(n)
    img = img * np.where((x % 32 == 0)[None, :, None], 0.9, 1.0)
    runs = np.clip(_blur(rng.standard_normal((1, n)), 2)[0] * 1.6 - 0.6, 0, 1)[None, :]
    stain = (runs * np.clip(0.7 + 0.3 * _noise((n, n), 6, rng), 0, 1))[..., None]
    return np.clip(img * (1 - 0.16 * stain) + np.array((0.08, 0.05, 0.02)) * 0.16 * stain, 0, 1)


def band_paint(col):
    """A painted band on concrete over a 2 m tile: the paint a little mottled, flaked to the concrete in spots."""
    rng = _rng("band_paint")
    n = N
    img = _rgb(1 + 0.05 * _noise((n, n), 3, rng), col)
    flake = (_noise((n, n), 1, rng) > 1.9)[..., None]
    return np.where(flake, np.array((0.66, 0.65, 0.62)), img)


# The name board's block letters, 5 x 7, rows top down.
GLYPHS = {
    "M": ("10001", "11011", "10101", "10101", "10001", "10001", "10001"),
    "E": ("11111", "10000", "10000", "11110", "10000", "10000", "11111"),
    "A": ("01110", "10001", "10001", "11111", "10001", "10001", "10001"),
    "D": ("11110", "10001", "10001", "10001", "10001", "10001", "11110"),
    "O": ("01110", "10001", "10001", "10001", "10001", "10001", "01110"),
    "W": ("10001", "10001", "10001", "10101", "10101", "11011", "10001"),
    "L": ("10000", "10000", "10000", "10000", "10000", "10000", "11111"),
    "R": ("11110", "10001", "10001", "11110", "10100", "10010", "10001"),
    "K": ("10001", "10010", "10100", "11000", "10100", "10010", "10001"),
    "C": ("01110", "10001", "10000", "10000", "10000", "10001", "01110"),
    "P": ("11110", "10001", "10001", "11110", "10000", "10000", "10000"),
    "B": ("11110", "10001", "10001", "11110", "10001", "10001", "11110"),
    "N": ("10001", "10001", "11001", "10101", "10011", "10001", "10001"),
    "G": ("01110", "10001", "10000", "10111", "10001", "10001", "01111"),
    "I": ("01110", "00100", "00100", "00100", "00100", "00100", "01110"),
    "S": ("01111", "10000", "10000", "01110", "00001", "00001", "11110"),
    "T": ("11111", "00100", "00100", "00100", "00100", "00100", "00100"),
    "X": ("10001", "10001", "01010", "00100", "01010", "10001", "10001"),
    "V": ("10001", "10001", "10001", "10001", "10001", "01010", "00100"),
    "H": ("10001", "10001", "10001", "11111", "10001", "10001", "10001"),
    "-": ("00000", "00000", "00000", "11111", "00000", "00000", "00000"),
    " ": ("00000",) * 7,
}


def coop_sign(text="MEADOWLARK CO-OP"):
    """An elevator's painted name board, face-normalised (448 x 64): cream block letters on a dark red
    panel inside a cream rule, weathered. Every name is made up, a 1930s farmers' co-op's or grain company's;
    at most 18 letters fit."""
    assert len(text) <= 18, text
    rng = _rng("coop_sign")
    h, w, s = 64, 448, 4
    y, x = np.mgrid[0:h, 0:w]
    red, cream = np.array((0.46, 0.13, 0.10)), np.array((0.86, 0.83, 0.72))
    on = ((x >= 6) & (x < 9) | (x >= w - 9) & (x < w - 6)) & (y >= 6) & (y < h - 6)
    on |= ((y >= 6) & (y < 9) | (y >= h - 9) & (y < h - 6)) & (x >= 6) & (x < w - 6)
    x0, y0 = (w - (len(text) * 6 - 1) * s) // 2, (h - 7 * s) // 2
    for i, ch in enumerate(text):
        for r, row in enumerate(GLYPHS[ch]):
            for c, bit in enumerate(row):
                if bit == "1":
                    on[y0 + r * s:y0 + (r + 1) * s, x0 + (i * 6 + c) * s:x0 + (i * 6 + c + 1) * s] = True
    img = np.where(on[..., None], cream, red) * (1 + 0.06 * _noise((h, w), 2, rng))[..., None]
    # Drawn top down; the rows run bottom up (the module's convention).
    return np.clip(img[::-1], 0, 1)


def ladder():
    """One rung's height of a steel ladder, face-normalised RGBA (64 x 64), repeated up its face: two
    rails and a rung."""
    n = 64
    y, x = np.mgrid[0:n, 0:n]
    img = np.ones((n, n, 4))
    img[..., :3] = (0.30, 0.31, 0.32)
    img[..., 3] = ((x < 8) | (x >= n - 8) | ((y >= 28) & (y < 35))).astype(float)
    return img


def canvas(name, col):
    """Tent canvas over a 2 m tile: a faint weave, a double-stitched seam every metre. Neutral, so
    it reads on any map."""
    rng = _rng(name)
    n = N
    y, x = np.mgrid[0:n, 0:n]
    shade = 1 + 0.025 * rng.standard_normal((n, n)) + 0.04 * _noise((n, n), 5, rng)
    shade = np.where((x % 64 == 0) | (x % 64 == 3), shade * 0.82, shade)
    return _rgb(shade, col)


def flap(col):
    """A tent door, face-normalised: canvas, a dark slit up the middle and two tie strips."""
    img = canvas("flap", col) * 0.92
    n = N
    img[:, n // 2 - 1:n // 2 + 1] = img[:, n // 2 - 1:n // 2 + 1] * 0.25
    for y in (n // 3, 2 * n // 3):
        img[y:y + 3, n // 2 - 8:n // 2 + 8] *= 0.7
    return img


def crate():
    """A crate face, face-normalised: a plank frame round five horizontal boards and a diagonal brace."""
    rng = _rng("crate")
    n = N
    shade = 1 + 0.06 * _grain(n, 10, rng, False)
    y, x = np.mgrid[0:n, 0:n]
    k = 5
    shade += rng.uniform(-0.06, 0.06, k)[np.minimum(y * k // n, k - 1)]
    shade = np.where(y % (n // k) == 0, shade * 0.7, shade)
    frame = (x < 12) | (x >= n - 12) | (y < 12) | (y >= n - 12)
    brace = np.abs(x - y) < 7
    shade = np.where(frame | brace, shade * 0.86, shade)
    edge = (x == 12) | (x == n - 13) | (y == 12) | (y == n - 13) | (np.abs(x - y) == 7)
    shade = np.where(edge & ~frame | (frame & ((x == 0) | (y == 0))), shade * 0.6, shade)
    return _rgb(shade, (0.64, 0.52, 0.34))


def window(broken=False):
    """A two-sash window, face-normalised (64 x 96): a white frame, 2 x 2 panes, dark glass a little
    lighter at the top. Broken: a grey frame and panes missing or cracked."""
    rng = _rng("window_broken" if broken else "window")
    h, w = 96, 64
    y, x = np.mgrid[0:h, 0:w]
    glass = np.array((0.10, 0.12, 0.15)) + 0.08 * (y / h)[..., None]
    img = np.ones((h, w, 3)) * glass
    frame = (x < 6) | (x >= w - 6) | (y < 6) | (y >= h - 6) | (np.abs(y - h // 2) < 3) | (np.abs(x - w // 2) < 2)
    fcol = np.array((0.50, 0.48, 0.44)) if broken else np.array((0.86, 0.85, 0.80))
    img = np.where(frame[..., None], fcol, img)
    if broken:
        panes = [(0, 0), (0, 1), (1, 0), (1, 1)]
        for py, pxx in panes:
            sl = (slice(6 + py * (h // 2), (py + 1) * (h // 2) - 3), slice(6 + pxx * (w // 2), (pxx + 1) * (w // 2) - 2))
            if rng.uniform() < 0.6:
                img[sl] = (0.02, 0.02, 0.02)
            else:
                sub = img[sl]
                yy, xx = np.mgrid[0:sub.shape[0], 0:sub.shape[1]]
                a = rng.uniform(0.5, 2.0)
                sub[np.abs(yy - a * xx - rng.uniform(0, 10)) < 1] = (0.45, 0.47, 0.5)
    return np.clip(img, 0, 1)


def shopwindow():
    """A store front's glass, face-normalised (128 x 96): two big panes over a kick panel."""
    h, w = 96, 128
    y, x = np.mgrid[0:h, 0:w]
    img = np.ones((h, w, 3)) * (np.array((0.10, 0.12, 0.15)) + 0.10 * (y / h)[..., None])
    frame = (x < 5) | (x >= w - 5) | (y >= h - 5) | (np.abs(x - w // 2) < 3) | (np.abs(y - 24) < 3)
    img = np.where(frame[..., None], (0.84, 0.83, 0.78), img)
    img[:22] = (0.55, 0.50, 0.42)
    return img


def door(col):
    """A four-panel door, face-normalised (64 x 128)."""
    h, w = 128, 64
    y, x = np.mgrid[0:h, 0:w]
    shade = np.ones((h, w))
    for py0, py1 in ((10, 56), (66, 118)):
        for px0, px1 in ((8, 29), (35, 56)):
            inner = (y >= py0) & (y < py1) & (x >= px0) & (x < px1)
            shade = np.where(inner, 0.88, shade)
            shade = np.where(inner & ((y == py0) | (x == px0)), 0.65, shade)
    shade = np.where((x < 3) | (x >= w - 3) | (y >= h - 3), 0.7, shade)
    return _rgb(shade, col)


def barn_door(col, trim):
    """A sliding barn door, face-normalised: vertical boards, a trim border and an X brace."""
    img = boards("barn_door_%s" % col[0], col, k=8, vertical=True)
    n = N
    y, x = np.mgrid[0:n, 0:n]
    band = (x < 7) | (x >= n - 7) | (y < 7) | (y >= n - 7) | (np.abs(x - y) < 5) | (np.abs(x + y - n) < 5) \
        | (np.abs(y - n // 2) < 4)
    return np.where(band[..., None], np.array(trim) * (0.95 + 0.05 * img[..., :1] / max(img.max(), 1e-6)), img)


def opening():
    """A dark doorway or driveway, face-normalised: the unlit inside behind a board frame."""
    n = 64
    y, x = np.mgrid[0:n, 0:n]
    img = np.ones((n, n, 3)) * np.array((0.05, 0.045, 0.04)) * (1 + 0.6 * (y / n))[..., None]
    frame = (x < 3) | (x >= n - 3) | (y >= n - 3)
    return np.where(frame[..., None], (0.40, 0.36, 0.30), img)


def sign():
    """A store's sign board, face-normalised: a cream panel inside a dark red border. No lettering."""
    h, w = 32, 128
    y, x = np.mgrid[0:h, 0:w]
    img = np.ones((h, w, 3)) * np.array((0.80, 0.76, 0.62))
    border = (x < 4) | (x >= w - 4) | (y < 4) | (y >= h - 4)
    return np.where(border[..., None], (0.42, 0.14, 0.11), img)


def hole():
    """A ragged hole, face-normalised RGBA: near black inside an irregular edge of broken board ends."""
    rng = _rng("hole")
    n = N
    y, x = np.mgrid[0:n, 0:n]
    r = np.hypot(x - n / 2 + 0.5, y - n / 2 + 0.5) / (n / 2)
    edge = 0.72 + 0.18 * _noise((n, n), 4, rng) * 0.6
    # Board ends: the edge is stepped along one axis, as torn boards break.
    edge = edge + 0.08 * np.sign(np.sin(x / 3.0))
    inside = r < edge
    rim = (r < edge + 0.06) & ~inside
    img = np.ones((n, n, 4))
    img[..., :3] = (0.02, 0.02, 0.02)
    img[rim, :3] = (0.25, 0.20, 0.15)
    img[..., 3] = (inside | rim).astype(float)
    return img


def lattice(col):
    """One bay of a steel windmill tower, face-normalised RGBA (64 x 64): corner legs, a girt at
    top and foot, and an X brace."""
    n = 64
    y, x = np.mgrid[0:n, 0:n] / (n - 1.0)
    a = (x < 0.08) | (x > 0.92) | (y < 0.05) | (y > 0.95) | (np.abs(x - y) < 0.035) | (np.abs(x + y - 1) < 0.035)
    img = np.ones((n, n, 4))
    img[..., :3] = np.array(col) * (0.9 + 0.1 * x)[..., None]
    img[..., 3] = a.astype(float)
    return img


def wheel(broken=False):
    """A multi-blade windmill wheel, face-normalised RGBA (256): a hub and spokes, an inner and an
    outer ring, 18 twisted sheet blades. Broken: seven blades gone and the outer ring torn."""
    rng = _rng("wheel_broken" if broken else "wheel")
    n = 256
    y, x = np.mgrid[0:n, 0:n]
    dx, dy = (x - n / 2 + 0.5) / (n / 2), (y - n / 2 + 0.5) / (n / 2)
    r = np.hypot(dx, dy)
    th = np.arctan2(dy, dx)
    blades = 18
    gone = set(rng.choice(blades, 7, replace=False).tolist()) if broken else set()
    ph = (th / (2 * np.pi) * blades + 0.25 * r) % blades
    k = np.floor(ph).astype(int) % blades
    f = ph - np.floor(ph)
    blade = (r > 0.33) & (r < 0.97) & (f < 0.62) & ~np.isin(k, list(gone))
    ring = ((r > 0.30) & (r < 0.34)) | ((r > 0.91) & (r < 0.95))
    if broken:
        ring &= ~((r > 0.9) & (np.abs(np.sin(th - 0.7)) < 0.35))
    spoke = (r < 0.32) & (np.abs(np.sin(th * 3)) < 0.06)
    hub = r < 0.08
    a = blade | ring | spoke | hub
    shade = np.where(blade, 0.8 + 0.25 * (k % 2) + 0.1 * f, 0.6)
    img = np.ones((n, n, 4))
    img[..., :3] = (shade[..., None] * np.array((0.60, 0.61, 0.62)))
    if broken:
        img[..., :3] = img[..., :3] * 0.8 + np.array((0.30, 0.17, 0.09)) * 0.25
    img[..., 3] = a.astype(float)
    return np.clip(img, 0, 1)


def _rusted(img, name, amount):
    """Rust patches over a painted metal image (its rgb), by a blurred noise threshold."""
    n = img.shape[0]
    r = np.clip(0.5 + 0.6 * _noise((n, img.shape[1]), 3, _rng(name)), 0, 1)[..., None] * amount
    img[..., :3] = img[..., :3] * (1 - r) + np.array((0.36, 0.20, 0.10)) * r
    return img


def vane(rust=0.0):
    """A windmill tail vane, face-normalised RGBA: painted sheet with a darker edge, fully opaque."""
    n = 64
    y, x = np.mgrid[0:n, 0:n]
    img = np.ones((n, n, 4))
    edge = (x < 3) | (x >= n - 3) | (y < 3) | (y >= n - 3)
    img[..., :3] = np.where(edge[..., None], (0.30, 0.31, 0.32), (0.56, 0.57, 0.58))
    return _rusted(img, "vane_rust", rust) if rust else img


def steel(rust=0.0):
    img = _rgb(1 + 0.04 * _noise((N, N), 3, _rng("steel")), (0.32, 0.33, 0.34))
    return _rusted(img, "steel_rust", rust) if rust else img


def brick():
    """Chimney brick, through the city atlas's brick finish (8 m tile)."""
    from city_atlas import _finish
    return np.clip(_finish(dict(wall=(0.50, 0.28, 0.21), finish="brick"), _rng("brick")), 0, 1)


def collision():
    return np.ones((4, 4, 3)) * np.array((1.0, 0.0, 1.0))
