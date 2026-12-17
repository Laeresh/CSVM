"""The generated ridge-and-valley Appalachians' ground recipe for ground_textures.py, in early autumn: oak-forest
leaf litter and conifer needle duff for the ridges, late-season meadow, hay aftermath and standing dry corn for the
valley floors, grey-buff sandstone and its talus, the river's gravel bar and bank mud, the coal towns' black culm and
its burnt red-ash variant, cut-over slopes of slash and stumps, cinder ballast and yard dirt, and the packed dirt of a
landing strip, with edge overlays that fray the natural grounds onto their neighbours. No chapter shows these ridges,
so each palette is judged against the look brief's pictures and descriptions, which stay outside the repo; each
PALETTES entry names the picture it was read from.

The kinds a role will take are keyed by that role: meadow is sand, the forest's leaf litter scrub, sandstone rock,
the gravel bar beach (the biome is landlocked; its rivers lay the beach role) and the cinder yard paved. The others
keep their own names for the world layers that will name them in the profile's `grounds`, as the Plains' field kinds
do. The profile names the five roles' files; the others keep theirs in FILES until a world layer names them.

The field kinds' rows and the sandstone's bedding run along u (world x), as the Plains' rows do. Run it to write the
pictures: python appalachia_ground.py; ground_textures.py says what a recipe provides.
"""

import os
import sys

import numpy as np

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import ground_textures  # noqa: E402
from ground_textures import BASE, SCALE, SIZE, band, paint, relief  # noqa: E402
from plains_ground import smooth, streak  # noqa: E402

BIOME = "appalachia"
SEED = 71

FILES = {
    "duff": {"texture": "appalachia_duff", "edge": "appalachia_duff_edge"},
    "aftermath": {"texture": "appalachia_hay"},
    "standing_corn": {"texture": "appalachia_corn"},
    "talus": {"texture": "appalachia_talus", "edge": "appalachia_talus_edge"},
    "mud": {"texture": "appalachia_mud", "edge": "appalachia_mud_edge"},
    "culm": {"texture": "appalachia_culm", "edge": "appalachia_culm_edge"},
    "redash": {"texture": "appalachia_redash", "edge": "appalachia_redash_edge"},
    "cutover": {"texture": "appalachia_cutover", "edge": "appalachia_cutover_edge"},
    "strip": {"texture": "appalachia_strip"},
}

# TUNE. Each ground's normal map, as the RMS slope of its relief at 1024 px: the blocky rock and talus roughest.
RELIEF = {"sand": 0.2, "scrub": 0.3, "rock": 0.5, "beach": 0.35, "paved": 0.15, "duff": 0.2, "aftermath": 0.2, "standing_corn": 0.35,
          "talus": 0.6, "mud": 0.1, "culm": 0.25, "redash": 0.25, "cutover": 0.35, "strip": 0.12}

# (sRGB colour, share of the texture) darkest first. TUNE.
PALETTES = {
    # edge-01's straw and olive grass, a little greener toward autumn-02's pastures, muted.
    "sand": [((0.270, 0.270, 0.150), 0.10), ((0.360, 0.355, 0.205), 0.24), ((0.440, 0.420, 0.255), 0.32),
             ((0.520, 0.480, 0.310), 0.24), ((0.600, 0.550, 0.380), 0.10)],
    # Oak litter over humus: no picture shows the floor, so warm browns darker than the meadow, as the brief describes.
    "scrub": [((0.110, 0.085, 0.060), 0.12), ((0.200, 0.150, 0.095), 0.25), ((0.285, 0.215, 0.135), 0.30),
              ((0.370, 0.285, 0.170), 0.22), ((0.460, 0.360, 0.200), 0.11)],
    # reservoir-02's sandstone walls, greyed from the sunlit buff.
    "rock": [((0.300, 0.285, 0.255), 0.08), ((0.420, 0.395, 0.350), 0.20), ((0.520, 0.490, 0.430), 0.32),
             ((0.600, 0.565, 0.495), 0.27), ((0.690, 0.655, 0.580), 0.13)],
    # spoil-01's creek bed stones (black and white), in a grey-buff river cobble.
    "beach": [((0.300, 0.285, 0.255), 0.10), ((0.410, 0.390, 0.350), 0.22), ((0.500, 0.475, 0.425), 0.32),
              ((0.585, 0.560, 0.500), 0.24), ((0.680, 0.650, 0.580), 0.12)],
    # railyard-02's and coaltown-02's yard ground (black and white): cinders, a dark warm grey.
    "paved": [((0.140, 0.130, 0.120), 0.12), ((0.215, 0.200, 0.185), 0.25), ((0.290, 0.270, 0.245), 0.30),
              ((0.365, 0.340, 0.305), 0.23), ((0.450, 0.420, 0.375), 0.10)],
    # Needle duff under pine and hemlock: darker and redder than the oak litter.
    "duff": [((0.085, 0.065, 0.048), 0.15), ((0.160, 0.115, 0.078), 0.27), ((0.230, 0.165, 0.105), 0.30),
             ((0.305, 0.215, 0.135), 0.20), ((0.385, 0.280, 0.175), 0.08)],
    # autumn-02's mown pasture, dulled toward straw for a late cutting's aftermath.
    "aftermath": [((0.260, 0.285, 0.150), 0.12), ((0.345, 0.380, 0.205), 0.26), ((0.425, 0.450, 0.260), 0.32),
            ((0.515, 0.515, 0.320), 0.20), ((0.615, 0.585, 0.400), 0.10)],
    # autumn-02's standing dry corn; the darkest share is the shade between the rows.
    "standing_corn": [((0.220, 0.180, 0.125), 0.18), ((0.380, 0.320, 0.215), 0.22), ((0.515, 0.445, 0.305), 0.28),
             ((0.610, 0.535, 0.375), 0.22), ((0.700, 0.625, 0.455), 0.10)],
    # The sandstone's colours a little darker, for the shade between broken blocks.
    "talus": [((0.180, 0.170, 0.150), 0.12), ((0.360, 0.340, 0.300), 0.20), ((0.480, 0.455, 0.400), 0.30),
              ((0.570, 0.540, 0.475), 0.26), ((0.670, 0.635, 0.560), 0.12)],
    # spoil-01's wet flats (black and white), in a grey-brown silt.
    "mud": [((0.200, 0.175, 0.140), 0.12), ((0.285, 0.255, 0.205), 0.25), ((0.360, 0.325, 0.265), 0.30),
            ((0.430, 0.395, 0.325), 0.23), ((0.510, 0.470, 0.390), 0.10)],
    # spoil-01's and spoil-02's heaps (black and white): black to dark grey fines and shale.
    "culm": [((0.060, 0.058, 0.055), 0.15), ((0.115, 0.110, 0.105), 0.27), ((0.170, 0.162, 0.152), 0.30),
             ((0.235, 0.225, 0.210), 0.20), ((0.320, 0.305, 0.285), 0.08)],
    # Burnt shale ("red dog"): no picture; the brief's description, a muted brick pink.
    "redash": [((0.300, 0.165, 0.120), 0.12), ((0.430, 0.245, 0.180), 0.25), ((0.520, 0.315, 0.235), 0.30),
               ((0.595, 0.385, 0.295), 0.23), ((0.680, 0.475, 0.380), 0.10)],
    # cutover-01's bare ground (black and white), in a dry grey-brown clay paler than the litter.
    "cutover": [((0.240, 0.200, 0.150), 0.12), ((0.340, 0.290, 0.220), 0.25), ((0.420, 0.365, 0.285), 0.30),
                ((0.490, 0.430, 0.345), 0.23), ((0.570, 0.505, 0.415), 0.10)],
    # spoil-02's dirt track (black and white), in a packed clay brown, lighter than the cut-over's earth.
    "strip": [((0.300, 0.250, 0.180), 0.10), ((0.400, 0.340, 0.250), 0.24), ((0.480, 0.410, 0.305), 0.32),
              ((0.550, 0.475, 0.360), 0.24), ((0.630, 0.550, 0.430), 0.10)],
}

# The field kinds' rows, metres apart; neither the HD picture's first two mips nor the 256 px picture keeps any. TUNE.
ROWS = {"aftermath": 2, "standing_corn": 1}
ROW_FADE = (0.0, 0.0)

# The desert's edge overlays. TUNE.
EDGE = {"from": 0.55, "ramp": 3.0, "patches": ((0.45, 20), (0.15, 6))}

# The reworked kinds' own generators. Each still moves the group's generator as its first version did (PASSED), so
# the kinds drawn after it keep the bytes the user passed.
OWN_SEEDS = {"rock": 7130, "aftermath": 7150, "standing_corn": 7160, "talus": 7140}
N = (SIZE, SIZE)
# Each pixel row's v in metres.
V = np.arange(SIZE)[:, None] / SCALE
PASSED = {"rock": [("cells", 43)] + [N] * 9, "aftermath": [N, N, 64, N, N, N], "standing_corn": [N, N, N, N, 128, N, N, N, N],
          "talus": [("cells", 102), ("cells", 256)] + [N] * 8}


def own(kind, rng):
    """The kind's own generator, after moving the group's as the kind's first version drew from it."""
    for draw in PASSED[kind]:
        if isinstance(draw, tuple) and draw[0] == "cells":
            rng.uniform(-1, 1, (draw[1], draw[1]))
            rng.uniform(0.15, 0.85, (draw[1], draw[1], 2))
        else:
            rng.standard_normal(draw)
    return np.random.default_rng(OWN_SEEDS[kind])


def tint(rgb, mask, colour, amount):
    """Blends toward `colour` by `amount` where the 0..1 mask is set."""
    a = (amount * mask)[..., None]
    return rgb * (1 - a) + a * np.array(colour)


def patches(rng, wavelength, lo, hi, detail=0.5):
    """A 0..1 mask of soft-edged patches about `wavelength` metres across, broken by a finer noise."""
    return smooth(lo, hi, band(rng, wavelength) + detail * band(rng, wavelength / 4, 0.6))


def cells(rng, size, aspect=1.0, blocky=False):
    """Tileable jittered cells about `size` metres across (a divisor of the repeat), `aspect` times wider along u.
    Returns each pixel's cell tone (-1..1), the gap to the next cell over the cell size (0 on a joint) and its distance
    from its own point over the cell size. Chebyshev distance (`blocky`) gives squared-off blocks."""
    n = int(round(BASE / size))
    tone = rng.uniform(-1, 1, (n, n))
    jitter = rng.uniform(0.15, 0.85, (n, n, 2))
    y = np.arange(SIZE)[:, None] * n / SIZE + np.zeros((1, SIZE))
    x = np.arange(SIZE)[None, :] * n / SIZE + np.zeros((SIZE, 1))
    cy, cx = np.floor(y).astype(int), np.floor(x).astype(int)
    f1, f2, best = np.full(y.shape, 9.0), np.full(y.shape, 9.0), np.zeros(y.shape)
    for dy in (-1, 0, 1):
        for dx in (-1, 0, 1):
            iy, ix = (cy + dy) % n, (cx + dx) % n
            ddy = y - (cy + dy + jitter[iy, ix, 0])
            ddx = (x - (cx + dx + jitter[iy, ix, 1])) / aspect
            d = np.maximum(np.abs(ddy), np.abs(ddx)) if blocky else np.hypot(ddy, ddx)
            nearer = d < f1
            f2 = np.where(nearer, f1, np.minimum(f2, d))
            best = np.where(nearer, tone[iy, ix], best)
            f1 = np.where(nearer, d, f1)
    return best, f2 - f1, f1


def strokes(rng, count, length, width):
    """`count` straight strokes at random headings, `length` (lo, hi) metres long and `width` (lo, hi) metres wide,
    1 on a stroke, wrapping at the repeat's edges: fallen branches, slash, or dots when the length is 0."""
    out = np.zeros((SIZE, SIZE))
    for _ in range(count):
        cy, cx = rng.uniform(0, SIZE, 2)
        half = rng.uniform(*length) * SCALE / 2
        w = rng.uniform(*width) * SCALE / 2
        angle = rng.uniform(0, np.pi)
        dy, dx = np.sin(angle), np.cos(angle)
        r = int(half + w + 2)
        ys = np.arange(int(cy) - r, int(cy) + r + 1)
        xs = np.arange(int(cx) - r, int(cx) + r + 1)
        py, px = ys[:, None] + 0.5 - cy, xs[None, :] + 0.5 - cx
        along = np.clip(py * dy + px * dx, -half, half)
        d = np.hypot(py - along * dy, px - along * dx)
        value = 1 - smooth(w - 0.5, w + 0.5, d)
        index = np.ix_(ys % SIZE, xs % SIZE)
        out[index] = np.maximum(out[index], value)
    return out


# Broad features tens of metres across repeat four times a kilometre and show as a pattern from the air, so each kind
# keeps its contrast at a few metres and lets only a faint share live at the broad scale.

def meadow(rng):
    # Late grass: a fine blade grain and small tussocks over a mottle a few metres across, pale seed-head patches,
    # greener damp hollows and faint rust patches of the low berry brush edge-01 shows among the grass.
    sweep = band(rng, 64) + 0.5 * band(rng, 20)
    mottle = band(rng, 6) + 0.5 * band(rng, 2.5, 0.6)
    grain = band(rng, 1.0, 0.7)
    tuft = np.maximum(band(rng, 2.5, 0.6), 0) ** 3
    field = 0.3 * sweep + 0.6 * mottle + 0.6 * grain - 0.25 * tuft
    rgb = paint(field, PALETTES["sand"])
    rgb = tint(rgb, patches(rng, 14, 0.5, 1.6), (0.300, 0.350, 0.170), 0.3)
    rgb = tint(rgb, patches(rng, 5, 0.7, 1.7, 0.6), (0.660, 0.600, 0.430), 0.35)
    rgb = tint(rgb, patches(rng, 9, 1.0, 2.0), (0.420, 0.240, 0.160), 0.3)
    # Shaded without the tussocks, whose sharp peaks shade as dark pits.
    return relief(rgb, 0.3 * sweep + 0.6 * mottle + 0.6 * grain, 0.015), 0.3 * sweep + grain + tuft


def litter(rng):
    # Fallen oak leaves over humus: a fine leaf grain in clumps and drifts a few metres across, clusters of fresh yellow
    # and rust leaves, green patches of fern and seedlings, twigs, and fallen branches and chestnut logs grey with age.
    drift = band(rng, 48) + 0.5 * band(rng, 16)
    clump = band(rng, 6) + 0.6 * band(rng, 2.5, 0.6)
    grain = band(rng, 0.6, 0.7)
    field = 0.25 * drift + 0.6 * clump + 0.8 * grain
    rgb = paint(field, PALETTES["scrub"])
    fresh = patches(rng, 3, 0.9, 1.8, 0.8)
    hue = smooth(-0.5, 0.5, band(rng, 8))[..., None]
    leaf = hue * np.array((0.600, 0.470, 0.170)) + (1 - hue) * np.array((0.480, 0.240, 0.120))
    rgb = rgb * (1 - 0.45 * fresh[..., None]) + 0.45 * fresh[..., None] * leaf
    rgb = tint(rgb, patches(rng, 10, 0.7, 1.7), (0.200, 0.240, 0.110), 0.4)
    twig = strokes(rng, 5000, (0.4, 1.5), (0.1, 0.2))
    branch = strokes(rng, 140, (2.5, 9.0), (0.15, 0.45))
    rgb = tint(rgb, twig, (0.090, 0.070, 0.050), 0.5)
    rgb = tint(rgb, branch, (0.380, 0.350, 0.300), 0.7)
    height = 0.2 * drift + 0.4 * clump + grain + 0.3 * fresh + 0.4 * twig + 2.0 * branch
    return relief(rgb, height, 0.02), height


def duff(rng):
    # Pine and hemlock needles: a finer, more even grain than the oak litter, moss cushions, cones and twigs, a few
    # fallen branches.
    drift = band(rng, 40) + 0.5 * band(rng, 12)
    clump = band(rng, 4) + 0.5 * band(rng, 1.5, 0.6)
    grain = band(rng, 0.5, 0.7)
    field = 0.2 * drift + 0.5 * clump + 0.9 * grain
    rgb = paint(field, PALETTES["duff"])
    rgb = tint(rgb, patches(rng, 6, 0.8, 1.8), (0.170, 0.210, 0.090), 0.5)
    rgb = tint(rgb, patches(rng, 2, 0.8, 1.6, 0.8), (0.420, 0.270, 0.150), 0.4)
    twig = strokes(rng, 3000, (0.4, 1.2), (0.1, 0.15))
    branch = strokes(rng, 80, (2.0, 7.0), (0.12, 0.35))
    rgb = tint(rgb, twig, (0.060, 0.045, 0.035), 0.4)
    rgb = tint(rgb, branch, (0.330, 0.290, 0.240), 0.7)
    height = 0.2 * drift + 0.4 * clump + grain + 0.4 * twig + 2.0 * branch
    return relief(rgb, height, 0.02), height


def field_rows(side, period, wander, jitter):
    """Rows along u `period` metres apart, laid by eye: the whole field's rows swing up to about `wander` metres sideways
    over tens of metres, each row's spacing jitters by about `jitter` metres, rows break, and their contrast comes and
    goes across the picture, so no long clean line runs to the horizon to beat against the screen."""
    assert BASE % period == 0, "rows that do not divide the repeat break at its edge"
    shift = wander * (streak(side, 96, 40) + 0.35 * streak(side, 32, 12))
    each_row = jitter * streak(side, 48, period * 1.2)
    row = np.cos(2 * np.pi * (V + shift + each_row) / period)
    contrast = 0.3 + 0.7 * smooth(-0.9, 0.9, band(side, 28))
    broken = 1 - 0.75 * smooth(0.5, 1.3, streak(side, 6, period * 1.5))
    return row * contrast * broken


def hay(rng):
    # A late cutting's aftermath, the hay carried off: short green regrowth in faint 2 m mower swaths laid by eye, lost
    # where weeds and wet spots took over, and small patches of thinner and thicker stand. No mower passes: a stripe
    # wider than the rows survives the rows' fade and beats in the far mips.
    side = own("aftermath", rng)
    swath = field_rows(side, 2, 1.5, 0.25)
    lost = patches(side, 14, 0.6, 1.6)
    swath = swath * (1 - lost)
    blade = band(side, 1.0, 0.7)
    field = 0.12 * band(side, 64) + 0.4 * swath + 0.5 * band(side, 5) + 0.55 * blade + 0.2 * lost * band(side, 2, 0.6)
    rgb = tint(paint(field, PALETTES["aftermath"]), lost, (0.380, 0.390, 0.210), 0.15)
    return relief(rgb, field, 0.015), 0.4 * swath + 0.3 * blade


def corn(rng):
    # Standing dry corn in faint rows a metre apart, planted by eye; leaves rustle across the rows, stalks lie lodged in
    # patches and weeds fill others, where the rows are lost, and a little late green stays in the leaves.
    side = own("standing_corn", rng)
    row = field_rows(side, 1, 1.2, 0.12)
    lodged = patches(side, 8, 0.7, 1.7)
    weeds = patches(side, 12, 1.0, 2.0)
    row = row * (1 - lodged) * (1 - 0.7 * weeds)
    leaf = band(side, 0.6, 0.7)
    field = 0.1 * band(side, 64) + 0.65 * row + 0.6 * leaf + 0.3 * band(side, 4) + 0.25 * lodged
    rgb = paint(field, PALETTES["standing_corn"])
    rgb = tint(rgb, patches(side, 14, 0.6, 1.8), (0.450, 0.440, 0.270), 0.25)
    rgb = tint(rgb, weeds, (0.400, 0.390, 0.240), 0.2)
    return relief(rgb, row, 0.02), row + 0.3 * lodged + 0.2 * leaf


def strip_noise(side, wavelength):
    """One row of tileable noise along u: a 1D field for things that run the length of a bedding plane."""
    return band(side, wavelength)[0]


def sandstone(rng):
    # Bedded sandstone outcropping as ledges: bands of unequal thickness running along u (world x), bent and pinched
    # along their length; each ledge's foot a shadowed undercut under a lit, rounded nose; a few cross joints, some
    # gaping; grey to buff faces with dark lichen and rust stains; and soil, moss and litter lying on the ledges' backs
    # and wherever a bed is buried. A steep face stretches the picture down the slope, so the bands read as strata.
    side = own("rock", rng)
    thick = []
    while sum(thick) < BASE:
        thick.append(float(np.clip(side.lognormal(np.log(5.5), 0.7), 1.2, 20.0)))
    thick = np.array(thick) * BASE / sum(thick)
    tops = np.concatenate([[0.0], np.cumsum(thick)[:-1]])
    k = len(thick)
    # Bent gently enough that a bedding plane never folds back on itself into a closed loop.
    p = (V + 3.5 * streak(side, 160, 80) + 0.5 * streak(side, 40, 20)) % BASE
    bed = np.clip(np.searchsorted(tops, p, side="right") - 1, 0, k - 1)
    down = p - tops[bed]
    foot = thick[bed] - down
    # Each bed reads its own stretch of three 1D noises, so ledges start and end at their own places.
    cols = (np.arange(SIZE)[None, :] + side.integers(0, SIZE, k)[bed]) % SIZE
    long, short, under_n, back_n = (strip_noise(side, w) for w in (48, 12, 8, 5))
    # A 2D noise rags each ledge's ends, so they never stop on one upright line.
    exposed = smooth(-0.3, 0.3, long[cols] + 0.4 * short[cols] + side.normal(1.1, 0.5, k)[bed] + 0.35 * band(side, 8, 0.6))
    under = 0.3 + 1.2 * smooth(-1, 1, under_n[cols])
    shadow = (1 - smooth(0.7 * under, under, foot)) * exposed
    nose = smooth(under, under + 0.3, foot) * (1 - smooth(under + 0.3, under + 1.4, foot)) * exposed
    back = (1 - smooth(0.2, 0.6 + 1.6 * smooth(-1, 1, back_n[cols]), down)) * smooth(-0.2, 0.4, band(side, 7))
    cover = np.clip(1 - exposed + 0.7 * back, 0, 1)
    # A few cross joints a bed, slanting a little, some opened into dark gaps.
    joint = np.zeros(N)
    px = np.arange(SIZE)[None, :] + np.zeros((SIZE, 1))
    for b in range(k):
        sel = bed == b
        x, t = px[sel], down[sel] * SCALE
        mark = np.zeros(x.shape)
        for _ in range(side.poisson(BASE / 22)):
            at, slant, width = side.uniform(0, SIZE), side.normal(0, 0.3), side.choice((1.0, 1.0, 1.8, 3.5))
            d = np.abs((x - at - slant * t + SIZE / 2) % SIZE - SIZE / 2)
            mark = np.maximum(mark, 1 - smooth(0.5 * width, 0.5 * width + 1.0, d))
        joint[sel] = mark
    joint = joint * exposed
    face = streak(side, 12, 2) + 0.6 * band(side, 2, 0.6) + 0.5 * band(side, 0.6, 0.7)
    field = 0.25 * side.uniform(-1, 1, k)[bed] + 0.5 * face + 0.5 * nose
    # The faces are lifted so the shadows, joints and soil leave the mean where the first version's was.
    rgb = 1.2 * paint(field, PALETTES["rock"])
    rgb = tint(rgb, smooth(-0.5, 0.5, side.uniform(-1, 1, k)[bed] + 0.3 * band(side, 20)), (0.520, 0.515, 0.490), 0.35)
    rgb = tint(rgb, patches(side, 4, 1.0, 2.0) * exposed, (0.220, 0.220, 0.190), 0.45)
    rgb = tint(rgb, patches(side, 1.5, 0.9, 1.8, 0.8), (0.600, 0.620, 0.550), 0.3)
    # Rust runs down the face from the joints and ledges, so its streaks lie across the beds.
    rgb = tint(rgb, smooth(0.8, 1.8, streak(side, 1.5, 8)) * exposed, (0.580, 0.360, 0.220), 0.25)
    soil = smooth(-0.6, 0.6, band(side, 3))[..., None]
    ground = soil * np.array((0.300, 0.230, 0.140)) + (1 - soil) * np.array((0.240, 0.280, 0.140))
    ground = ground * (1 + 0.12 * band(side, 1.5, 0.6))[..., None]
    rgb = rgb * (1 - 0.9 * cover[..., None]) + 0.9 * cover[..., None] * ground
    rgb = tint(rgb, nose, (0.780, 0.740, 0.660), 0.35)
    rgb = rgb * (1 - 0.65 * shadow - 0.6 * joint)[..., None]
    height = exposed * (0.4 * down / thick[bed] + 0.6 * smooth(0.0, 0.8, foot)) + 0.1 * face - 0.6 * joint
    return relief(np.clip(rgb, 0, 1), height, 0.02), height


# The gaps between talus blocks: dark soil and leaf litter, darkest first.
TALUS_GAPS = [((0.090, 0.080, 0.065), 0.25), ((0.150, 0.130, 0.100), 0.30), ((0.220, 0.180, 0.125), 0.25),
              ((0.300, 0.240, 0.150), 0.15), ((0.380, 0.300, 0.180), 0.05)]
# Light from the upper left and above, as `relief` shades.
LIGHT = np.array((-0.45, -0.45, 0.77))


def talus(rng):
    # An unsorted field of angular blocks, many small and a few very large, overlapping, each tilted so one face takes
    # the light and the other falls in shade, casting a shadow on what lies below it; dark gaps between, leaf litter
    # and soil in pockets where no block lies, and lichen grey over the stone.
    side = own("talus", rng)
    rgb = paint(band(side, 3) + 0.6 * band(side, 0.6, 0.7), TALUS_GAPS)
    height = np.full(N, -1.0)
    pocket = patches(side, 9, 0.6, 1.6)
    # Sizes in metres from a heavy tail, then drawn smallest first so the big blocks lie on the scree.
    blocks, area = [], 0.0
    while area < 3.2 * BASE * BASE:
        s = min(0.5 * (1 + side.pareto(1.15)), 5.4)
        blocks.append((s, side.uniform(0, SIZE, 2), side.integers(5, 9), side.random(32)))
        area += 0.6 * s * s
    blocks.sort(key=lambda b: b[0])
    palette = np.array([c for c, _ in PALETTES["talus"][1:]])
    for s, (cy, cx), corners, r in blocks:
        if pocket[int(cy), int(cx)] > r[0]:
            continue
        radius = s * SCALE / 2
        angle = np.sort(r[1:1 + corners] * 2 * np.pi)
        reach = radius * (0.75 + 0.25 * r[24:24 + corners])
        turn, stretch = r[16] * np.pi, 1 + 0.4 * r[17]
        vx = reach * np.cos(angle) * stretch
        vy = reach * np.sin(angle) / stretch
        vx, vy = vx * np.cos(turn) - vy * np.sin(turn), vx * np.sin(turn) + vy * np.cos(turn)
        span = int(radius * stretch + radius * 0.45 + 2)
        ys = np.arange(int(cy) - span, int(cy) + span + 1)
        xs = np.arange(int(cx) - span, int(cx) + span + 1)
        py, pxs = ys[:, None] + 0.5 - cy, xs[None, :] + 0.5 - cx
        index = np.ix_(ys % SIZE, xs % SIZE)

        def inside(ox, oy):
            hit = np.zeros((len(ys), len(xs)), bool)
            for a in range(corners):
                x0, y0, x1, y1 = vx[a] + ox, vy[a] + oy, vx[a - 1] + ox, vy[a - 1] + oy
                crosses = (y0 > py) != (y1 > py)
                hit ^= crosses & (pxs < (x1 - x0) * (py - y0) / np.where(y1 == y0, 1e-9, y1 - y0) + x0)
            return hit

        cast = inside(0.35 * radius, 0.35 * radius)
        rgb[index] = np.where(cast[..., None], rgb[index] * 0.55, rgb[index])
        hit = inside(0.0, 0.0)
        # Two faces meeting on a ridge across the block, tilted 25 to 50 degrees each way.
        dx, dy = np.cos(r[18] * 2 * np.pi), np.sin(r[18] * 2 * np.pi)
        ridge = (r[19] - 0.5) * 0.6 * radius
        along = pxs * dx + py * dy - ridge
        tilt = 0.45 + 0.4 * r[20]
        one = np.array((dx * np.sin(tilt), dy * np.sin(tilt), np.cos(tilt)))
        other = np.array((-dx * np.sin(tilt), -dy * np.sin(tilt), np.cos(tilt)))
        lit = np.where(along > 0, max(one @ LIGHT, 0.15), max(other @ LIGHT, 0.15)) / LIGHT[2]
        colour = palette[min(int(r[21] * len(palette)), len(palette) - 1)] * (1.3 + 0.2 * r[22])
        shaded = colour[None, None, :] * (0.55 + 0.45 * lit)[..., None]
        rgb[index] = np.where(hit[..., None], shaded, rgb[index])
        top = s * 0.4 - np.abs(along) * np.tan(tilt) / SCALE
        height[index] = np.where(hit, top, height[index])
    stone = height > -1.0
    rgb = rgb * (1 + 0.08 * band(side, 0.6, 0.7))[..., None]
    rgb = tint(rgb, patches(side, 2, 0.9, 1.8, 0.8) * stone, (0.580, 0.600, 0.530), 0.3)
    rgb = tint(rgb, patches(side, 5, 1.0, 2.0) * stone, (0.200, 0.200, 0.180), 0.35)
    return relief(np.clip(rgb, 0, 1), height, 0.01), height

def gravel(rng):
    # A river's gravel bar: rounded cobbles over finer gravel, sand settled in the hollows, and a few bleached sticks.
    tone, gap, centre = cells(rng, 0.8)
    cobble = tone + 0.8 * (1 - centre ** 2) - 1.2 * (1 - smooth(0.0, 0.15, gap))
    sand = patches(rng, 6, 0.9, 1.9)
    field = 0.15 * band(rng, 32) + 0.25 * band(rng, 4) + 0.6 * cobble * (1 - 0.6 * sand) + 0.3 * band(rng, 0.6, 0.7)
    rgb = paint(field, PALETTES["beach"])
    rgb = tint(rgb, sand, (0.580, 0.545, 0.465), 0.35)
    stick = strokes(rng, 40, (1.0, 4.0), (0.1, 0.25))
    rgb = tint(rgb, stick, (0.690, 0.660, 0.600), 0.6)
    height = cobble * (1 - 0.7 * sand) + stick
    return relief(rgb, height, 0.03), height


def mud(rng):
    # Bank mud and silt: smooth ground with faint wet and dry patches, a fine crack net where it dried, footprint-sized
    # dimples, and a green scum on the wettest ground.
    wet = band(rng, 40) + 0.5 * band(rng, 10)
    _, gap, _ = cells(rng, 1.5)
    crack = (1 - smooth(0.0, 0.06, gap)) * smooth(0.0, 1.0, wet)
    field = 0.3 * wet + 0.45 * band(rng, 4) + 0.2 * band(rng, 1.2, 0.6) - 0.6 * crack
    rgb = paint(field, PALETTES["mud"])
    rgb = tint(rgb, smooth(0.8, 1.8, -(band(rng, 8) + 0.3 * wet)), (0.240, 0.250, 0.180), 0.25)
    height = 0.2 * wet + 0.5 * band(rng, 1.2, 0.6) - crack
    return relief(rgb, height, 0.01), height


def culm(rng):
    # Coal waste: black fines and slabs of shale, rills where rain ran off, rust where pyrite weathered, and pale ash.
    slab, gap, _ = cells(rng, 1.2)
    rill = np.clip(0.8 - np.abs(band(rng, 12, 0.4)) - 0.55, 0, None) * 4
    field = (0.15 * band(rng, 40) + 0.3 * band(rng, 5) + 0.35 * slab + 0.6 * band(rng, 0.5, 0.7) - 0.5 * rill
             - 0.4 * (1 - smooth(0, 0.1, gap)))
    rgb = paint(field, PALETTES["culm"])
    rgb = tint(rgb, patches(rng, 8, 1.0, 2.0), (0.330, 0.220, 0.140), 0.3)
    rgb = tint(rgb, patches(rng, 10, 1.1, 2.1), (0.420, 0.405, 0.385), 0.25)
    height = 0.3 * slab + 0.5 * band(rng, 0.5, 0.7) - rill
    return relief(rgb, height, 0.02), height


def redash(rng):
    # A burnt heap: the culm's slabs and rills fired to brick pink, grey ash in patches, and dark unburnt pockets.
    slab, gap, _ = cells(rng, 1.2)
    rill = np.clip(0.8 - np.abs(band(rng, 12, 0.4)) - 0.55, 0, None) * 4
    field = (0.15 * band(rng, 40) + 0.3 * band(rng, 5) + 0.35 * slab + 0.6 * band(rng, 0.5, 0.7) - 0.5 * rill
             - 0.4 * (1 - smooth(0, 0.1, gap)))
    rgb = paint(field, PALETTES["redash"])
    rgb = tint(rgb, patches(rng, 9, 1.0, 2.0), (0.500, 0.470, 0.440), 0.3)
    rgb = tint(rgb, patches(rng, 7, 1.2, 2.2), (0.160, 0.130, 0.115), 0.35)
    height = 0.3 * slab + 0.5 * band(rng, 0.5, 0.7) - rill
    return relief(rgb, height, 0.02), height


def cutover(rng):
    # A logged slope: bare earth and old litter, grey slash lying every way, stumps as dark dots, fire-blackened
    # patches and the brush coming back.
    drift = band(rng, 48) + 0.5 * band(rng, 16)
    field = 0.2 * drift + 0.5 * band(rng, 5) + 0.6 * band(rng, 0.6, 0.7) + 0.3 * band(rng, 2, 0.6)
    rgb = paint(field, PALETTES["cutover"])
    rgb = tint(rgb, patches(rng, 9, 1.0, 2.0), (0.120, 0.105, 0.090), 0.45)
    brush = patches(rng, 7, 0.6, 1.6, 0.8)
    rgb = tint(rgb, brush, (0.300, 0.330, 0.170), 0.5)
    # Slash lies thick enough that the slope reads pale grey from the air, as cutover-01's does.
    slash = strokes(rng, 4500, (1.5, 8.0), (0.12, 0.4))
    rgb = tint(rgb, slash, (0.560, 0.535, 0.490), 0.75)
    stump = strokes(rng, 1600, (0.0, 0.0), (0.5, 1.0))
    rgb = tint(rgb, stump, (0.100, 0.080, 0.060), 0.85)
    height = 0.2 * drift + 0.5 * brush + 1.5 * slash + 2.0 * stump
    return relief(rgb, height, 0.02), height


def cinder(rng):
    # Cinder ballast and yard dirt: a coarse clinker grain, browner packed dirt where wheels and feet go, rust from the
    # iron, and dark oil-soaked spots.
    grain = band(rng, 0.6, 0.7) + 0.6 * band(rng, 1.5, 0.6)
    field = 0.12 * band(rng, 48) + 0.3 * band(rng, 5) + grain
    rgb = paint(field, PALETTES["paved"])
    rgb = tint(rgb, patches(rng, 10, 0.5, 1.6), (0.400, 0.345, 0.265), 0.4)
    rgb = tint(rgb, patches(rng, 6, 1.0, 2.0), (0.380, 0.240, 0.150), 0.25)
    rgb = tint(rgb, patches(rng, 3, 1.2, 2.0), (0.070, 0.065, 0.060), 0.45)
    return relief(rgb, grain, 0.015), grain


def strip(rng):
    # Packed dirt for a landing strip and lanes: smooth worn ground with a pebble grain, scuffs, and sparse tufts of
    # grass that survived the traffic.
    wear = band(rng, 64) + 0.4 * band(rng, 16)
    pebble = band(rng, 1.5, 0.6) + 0.5 * band(rng, 0.6, 0.7)
    field = 0.15 * wear + 0.3 * band(rng, 6) + 0.5 * pebble
    rgb = paint(field, PALETTES["strip"])
    rgb = tint(rgb, patches(rng, 2, 1.1, 1.9, 0.8), (0.330, 0.340, 0.190), 0.55)
    rgb = tint(rgb, patches(rng, 8, 0.8, 1.8), (0.380, 0.310, 0.220), 0.25)
    return relief(rgb, pebble, 0.01), 0.15 * wear + pebble


GROUNDS = {"sand": meadow, "scrub": litter, "rock": sandstone, "beach": gravel, "paved": cinder, "duff": duff,
           "aftermath": hay, "standing_corn": corn, "talus": talus, "mud": mud, "culm": culm, "redash": redash, "cutover": cutover,
           "strip": strip}
GROUPS = (("sand", "scrub", "rock", "beach", "paved", "duff", "aftermath", "standing_corn", "talus", "mud", "culm", "redash",
           "cutover", "strip"),)


def meadow_edge(rng):
    # The meadow as an edge overlay, for a farm field's rim open to the meadow (the profile's farms fringe_texture). The
    # meadow is its group's first picture, so a fresh generator on the group's seed draws it again.
    return ground_textures.edge(meadow(np.random.default_rng(SEED))[0], rng, EDGE)


OVERLAYS = {"appalachia_meadow_edge": meadow_edge}

if __name__ == "__main__":
    ground_textures.main(sys.modules[__name__], sys.argv[1:])


