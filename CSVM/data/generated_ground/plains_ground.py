"""The generated Plains' ground recipe for ground_textures.py: short-grass
prairie, red-brown breaks earth, ripe and young wheat, ploughed fallow, stubble, and the drought's scoured earth
and drift sand, the settlements' gravel yard, with edge overlays that fade the breaks and the drift onto their neighbours, and a dirt-track edge overlay that
section roads and farm lanes draw along quad sides. No chapter shows the
Plains, so the palettes were read off the look brief's pictures (k-means, k=5, outside the repo) where they are
in colour, and coloured to the brief's black-and-white ones' brightness where they are not; each PALETTES entry
names its picture.

The field kinds' rows run along u, so a field's rows lie across v in the texture. The world turns a field's rows
by 90 degrees by swapping its quads' u and v (the ground normal arm reads its frame off the UVs), so no turned
picture is drawn. Every period is a divisor of the 256 m repeat, so the rows tile.

The kinds plains_profile.json names are keyed by their role there: prairie is sand, breaks earth rock, drift sand beach
(the scrub role borrows the drift's files, the paving desert_ground.py's), the field kinds by their own names. Run it to write the Plains' pictures: python plains_ground.py; ground_textures.py says what a recipe
provides.
"""

import os
import sys

import numpy as np

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import ground_textures  # noqa: E402
from ground_textures import BASE, SCALE, SIZE, band, paint, relief  # noqa: E402

BIOME = "plains"
SEED = 53

# TUNE. Each ground's normal map, as the RMS slope of its relief at 1024 px: the fallow's furrows deepest.
RELIEF = {"sand": 0.2, "rock": 0.45, "wheat_ripe": 0.3, "wheat_young": 0.3, "fallow": 0.5, "stubble": 0.25,
          "scoured": 0.15, "beach": 0.15, "yard": 0.2}

# (sRGB colour, share of the texture) darkest first. TUNE.
PALETTES = {
    # prairie-01 (dry short grass, overcast) brightness, warmed halfway to prairie-03's olive.
    "prairie": [((0.300, 0.300, 0.200), 0.10), ((0.390, 0.380, 0.270), 0.24), ((0.460, 0.440, 0.320), 0.32),
                ((0.530, 0.500, 0.380), 0.24), ((0.610, 0.570, 0.450), 0.10)],
    # breaks-02's red slopes (pixels with r > 1.25 g), a little darker than the sunlit photograph.
    "breaks": [((0.300, 0.190, 0.080), 0.10), ((0.460, 0.310, 0.180), 0.20), ((0.570, 0.400, 0.260), 0.25),
               ((0.670, 0.490, 0.340), 0.27), ((0.770, 0.580, 0.430), 0.18)],
    # wheat-field-04's gold-brown middle field, pushed toward gold.
    "wheat_ripe": [((0.470, 0.370, 0.170), 0.10), ((0.600, 0.480, 0.220), 0.22), ((0.680, 0.560, 0.270), 0.34),
                   ((0.750, 0.630, 0.320), 0.24), ((0.820, 0.710, 0.400), 0.10)],
    # prairie-03's green grass brightness, greener, then each green a fifth of the way back to prairie-03's olive
    # at its rank; the darkest share is the soil between the drill rows.
    "wheat_young": [((0.300, 0.270, 0.170), 0.13), ((0.295, 0.388, 0.174), 0.30), ((0.356, 0.448, 0.219), 0.32),
                    ((0.425, 0.509, 0.280), 0.20), ((0.517, 0.585, 0.365), 0.05)],
    # fallow-01's ploughed ground (black and white): its five brightnesses and shares in a loam brown.
    "fallow": [((0.200, 0.150, 0.110), 0.15), ((0.290, 0.230, 0.170), 0.14), ((0.380, 0.310, 0.230), 0.18),
               ((0.450, 0.370, 0.280), 0.27), ((0.520, 0.440, 0.340), 0.26)],
    # wheat-field-04's foreground straw, greyed toward soil.
    "stubble": [((0.380, 0.320, 0.210), 0.15), ((0.530, 0.460, 0.300), 0.25), ((0.630, 0.550, 0.380), 0.33),
                ((0.720, 0.640, 0.470), 0.20), ((0.800, 0.730, 0.580), 0.07)],
    # drought-03's pale scoured ground (black and white), in a grey-brown hardpan.
    "scoured": [((0.450, 0.380, 0.290), 0.05), ((0.560, 0.480, 0.370), 0.15), ((0.630, 0.550, 0.430), 0.30),
                ((0.680, 0.600, 0.480), 0.32), ((0.730, 0.650, 0.530), 0.18)],
    # breaks-02's dry sandbar hue at drought-01's drift shares, darkened from the overexposed photograph.
    "drift": [((0.580, 0.500, 0.370), 0.06), ((0.660, 0.570, 0.430), 0.16), ((0.730, 0.640, 0.500), 0.26),
              ((0.780, 0.700, 0.570), 0.29), ((0.820, 0.750, 0.630), 0.23)],
    # A settlement's packed yard: gravel pressed into trodden dirt, a warm brown-grey, greyer than the fallow and the
    # stubble and darker than the scoured ground and the track's dust. No picture; the brief describes gravelled farmyards.
    "yard": [((0.310, 0.275, 0.235), 0.10), ((0.395, 0.355, 0.305), 0.22), ((0.465, 0.425, 0.370), 0.34),
             ((0.530, 0.490, 0.430), 0.24), ((0.600, 0.560, 0.495), 0.10)],
}

# The fields read too saturated from altitude: each colour is pulled this share toward the stubble and prairie mean at
# its rank, the shares kept. TUNE.
MUTE = {"wheat_ripe": 0.15, "wheat_young": 0.15, "fallow": 0.08}
for _kind, _share in MUTE.items():
    PALETTES[_kind] = [(tuple(c + _share * ((s + p) / 2 - c) for c, s, p in zip(rgb, PALETTES["stubble"][k][0], PALETTES["prairie"][k][0])), w)
                       for k, (rgb, w) in enumerate(PALETTES[_kind])]

# The field kinds' rows, metres apart, and the share of them the HD picture's mip levels 1 and 2 keep. Rows four pixels
# apart or closer alias into moire stripes at distance, so neither level nor the original-resolution picture keeps any. TUNE.
ROWS = {"wheat_ripe": 2, "wheat_young": 2, "fallow": 2, "stubble": 2}
ROW_FADE = (0.0, 0.0)

# The desert's edge overlays. TUNE.
EDGE = {"from": 0.55, "ramp": 3.0, "patches": ((0.45, 20), (0.15, 6))}

# Each pixel row's v and column's u in metres (a pixel is a metre at 256 px).
V = np.arange(SIZE)[:, None] / SCALE
U = np.arange(SIZE)[None, :] / SCALE


def rows(rng, period, wobble, shift=0.0):
    """Rows along u, `period` metres apart (a divisor of 256), their lines bent up to about `wobble` metres and moved
    `shift` metres across."""
    assert BASE % period == 0, "rows that do not divide the repeat break at its edge"
    return np.cos(2 * np.pi * (V + wobble * band(rng, 48) + shift) / period)


def streak(rng, along, across, width=0.5):
    """Tileable noise stretched along the rows: wavelength `along` metres along u, `across` metres along v."""
    f = np.fft.fftfreq(SIZE) * SCALE
    r = np.hypot(f[None, :] * along, f[:, None] * across)
    spectrum = np.exp(-(np.log(np.maximum(r, 1e-6)) ** 2) / (2 * width ** 2))
    spectrum[0, 0] = 0
    n = np.real(np.fft.ifft2(np.fft.fft2(rng.standard_normal((SIZE, SIZE))) * spectrum))
    return (n - n.mean()) / n.std()


# A horse or an early tractor ploughed by eye: how far a furrow wanders, its spacing's jitter, in metres. TUNE.
HAND = {"wander": 0.6, "jitter": 0.12}
# Each field kind's own generators for its hand-laid rows, wheel tracks and clumps.
HAND_SEEDS = {"wheat_ripe": 5310, "wheat_young": 5320, "fallow": 5330, "stubble": 5340}


def hand(seed):
    """The shift across and the strength of rows laid by eye: a slow wander along each row, a little spacing jitter,
    furrow by furrow depth, and short broken stretches. Its own generator, so the recipe's draws keep their order."""
    side = np.random.default_rng(seed)
    shift = HAND["wander"] * streak(side, 128, 32) + HAND["jitter"] * streak(side, 128, 12)
    depth = np.clip(1 + 0.35 * streak(side, 24, 4), 0.3, None)
    broken = smooth(0.8, 1.6, streak(side, 6, 2))
    return shift, depth * (1 - 0.6 * broken)


def wheel_tracks(seed, count):
    """`count` faint curved wheel tracks, two ruts 1.5 m apart, crossing the rows; each bend is one sine over the repeat,
    so they tile. 1 in a rut."""
    side = np.random.default_rng(seed)
    ruts = np.zeros((SIZE, SIZE))
    for _ in range(count):
        v0, amp, phase = side.uniform(0, BASE), side.uniform(20, 50), side.uniform(0, 2 * np.pi)
        centre = v0 + amp * np.sin(2 * np.pi * U / BASE + phase)
        slope = np.hypot(1, amp * 2 * np.pi / BASE * np.cos(2 * np.pi * U / BASE + phase))
        for side_m in (-0.75, 0.75):
            d = np.abs((V - centre - side_m + BASE / 2) % BASE - BASE / 2) / slope
            ruts = np.maximum(ruts, 1 - smooth(0.15, 0.35, d))
    return ruts


def passes(rng, width):
    """A shade per pass of the plough or drill, `width` metres wide: rows of passes along u."""
    n = int(BASE // width)
    assert n * width == BASE, "passes that do not divide the repeat break at its edge"
    return np.broadcast_to(rng.standard_normal(n)[(V // width).astype(int) % n], (SIZE, SIZE))


def prairie(rng):
    # As the islands' grass: broad sweeps, a fine blade grain, the darkest share as small buffalo-grass tussocks,
    # fine and sparse enough that they read as texture from the air, not as specks. The draws keep their order, so
    # the other grounds keep their bytes.
    sweep = band(rng, 80) + 0.5 * band(rng, 24)
    grain = band(rng, 1.2, 0.7)
    tuft = np.maximum(band(rng, 2.5, 0.6), 0) ** 3
    field = sweep + 0.6 * grain - 0.45 * tuft
    return relief(paint(field, PALETTES["prairie"]), field, 0.02), 0.5 * sweep + grain + 2.0 * tuft


def breaks(rng):
    # Isotropic blotches cut by gullies, so a wall stretched down its slope shows no grain.
    blotch = band(rng, 40) + 0.6 * band(rng, 12) + 0.25 * band(rng, 3, 0.7) + 0.12 * band(rng, 0.75, 0.7)
    groove = np.clip(0.8 - np.abs(band(rng, 20, 0.4)) - 0.55, 0, None) * 4
    field = blotch - 1.2 * groove
    return relief(paint(field, PALETTES["breaks"]), blotch, 0.05), blotch - groove


def wheat(kind):
    def draw(rng):
        # Drill rows 2 m apart in 8 m drill passes, laid by eye, over broad patches of thicker and thinner stand.
        stand = band(rng, 96) + 0.6 * band(rng, 32)
        shift, strength = hand(HAND_SEEDS[kind])
        drill = strength * rows(rng, 2, 0.15, shift)
        # A field is far more even than the noise: the drill rows, not the patches, set which pixels take the soil.
        field = 0.3 * stand + 0.5 * passes(rng, 8) + 0.7 * drill + 0.25 * band(rng, 1.5, 0.7)
        return relief(paint(field, PALETTES[kind]), drill, 0.02), drill + 0.2 * stand
    return draw


def fallow(rng):
    # Lister furrows 2 m apart, ridged, laid by eye in 8 m plough passes, over damp and dry patches, a clod grain and
    # clumps, crossed by two wheel tracks that pressed the ridges flat.
    shift, strength = hand(HAND_SEEDS["fallow"])
    ruts = wheel_tracks(HAND_SEEDS["fallow"] + 1, 2)
    c = rows(rng, 2, 0.2, shift)
    furrow = strength * np.sign(c) * np.abs(c) ** 0.6 * (1 - 0.8 * ruts)
    damp = band(rng, 64) + 0.5 * band(rng, 20)
    clods = band(rng, 0.75, 0.7)
    clumps = np.maximum(band(np.random.default_rng(HAND_SEEDS["fallow"] + 2), 1.5, 0.6), 0) ** 2
    field = furrow + 0.4 * passes(rng, 8) + 0.35 * damp + 0.25 * clods + 0.15 * clumps - 1.0 * ruts
    height = furrow + 0.2 * clods + 0.2 * clumps - 0.3 * ruts
    return relief(paint(field, PALETTES["fallow"]), height, 0.03), height


def stubble(rng):
    # Cut straw rows 2 m apart in 4 m swaths, laid by eye, a straw windrow every 16 m, soil showing through in specks.
    shift, strength = hand(HAND_SEEDS["stubble"])
    straw = strength * rows(rng, 2, 0.15, shift)
    windrow = np.maximum(rows(rng, 16, 0.5, shift), 0) ** 6
    soil = np.maximum(band(rng, 4, 0.6), 0) ** 2
    field = (0.3 * band(rng, 96) + 0.4 * passes(rng, 4) + 0.35 * straw + 0.8 * windrow
             + 0.3 * band(rng, 1.5, 0.7) - 0.6 * soil)
    return relief(paint(field, PALETTES["stubble"]), field, 0.015), 0.5 * straw + windrow - 0.5 * soil


def scoured(rng):
    # Hardpan blown bare: broad pale and dark blotches cut by a fine crust of cracks, small and faint enough that
    # they read as a grain from the air.
    blotch = band(rng, 64) + 0.6 * band(rng, 16)
    crust = np.clip(0.8 - np.abs(band(rng, 3, 0.4)) - 0.6, 0, None) * 4
    field = blotch + 0.35 * band(rng, 1.0, 0.7) - 0.45 * crust
    return relief(paint(field, PALETTES["scoured"]), blotch, 0.015), 0.3 * blotch - crust


def drift(rng):
    # As the desert's beach: broad drifts under a fine grain of wind ripples, the crests shaded a little more.
    dune = band(rng, 96) + 0.5 * band(rng, 24)
    ripple = band(rng, 2, 0.6)
    field = dune + 0.4 * ripple
    return relief(paint(field, PALETTES["drift"]), field, 0.025), 0.3 * dune + ripple


def yard(rng):
    # A fine gravel grain over a pebble mottle; faint worn patches where wheels and stock tread, and small weed tufts.
    # The grain, not the patches, sets each pixel's shade, so the yard reads as an even fine texture from the air.
    wear = band(rng, 64) + 0.4 * band(rng, 16)
    gravel = band(rng, 0.75, 0.7)
    pebble = band(rng, 2, 0.6)
    weed = np.maximum(band(rng, 2.5, 0.6), 0) ** 4
    field = 0.3 * wear + 0.8 * gravel + 0.9 * pebble - 0.4 * weed
    rgb = relief(paint(field, PALETTES["yard"]), field, 0.015)
    # Colour variety the brightness ranking cannot give: patches of warmer and cooler, lighter and darker packed earth
    # at a few scales, laid over the grain as a tint, so the fine detail stays.
    warm = band(rng, 40) + 0.6 * band(rng, 10)
    light = band(rng, 24) + 0.5 * band(rng, 6)
    tint = np.dstack([1 + 0.025 * warm, 1 + 0.008 * warm, 1 - 0.025 * warm]) * (1 + 0.05 * light)[..., None]
    return np.clip(rgb * tint, 0, 1), 0.15 * wear + gravel + 0.5 * pebble


def smooth(lo, hi, x):
    t = np.clip((x - lo) / (hi - lo), 0, 1)
    return t * t * (3 - 2 * t)


# The dirt track's colours, outward from the line: a grassy crown, the wheel ruts, the dust beside them, a darker verge.
# Dusty brown-grey at farmstead-02's and derelict-02's track brightness (black and white). TUNE.
TRACK = {"crown": (0.460, 0.440, 0.310), "rut": (0.430, 0.390, 0.320), "dust": (0.600, 0.550, 0.460),
         "verge": (0.380, 0.370, 0.260)}
# The track's brightness grain along the line, each noise's share: set so a pixel row along the road varies as much as
# the meadow beside it does, at both picture sizes. TUNE.
GRAIN = {"patch": 0.06, "grit": 0.05, "mottle": 0.10, "gravel": 0.10, "tuft": 0.5}


def track(rng):
    # Half a 7 m section-line track in an edge strip: the line at v = 1, the strip 64 m (one quad) across, so the quad
    # beyond the line draws the other half mirrored. The ruts wander a little along the line; the verge's far side frays.
    rows_n = SIZE // 4
    d = (1 - np.linspace(0.0, 1.0, rows_n)[:, None]) * 64.0
    wander = 0.15 * band(rng, 24)[:1]
    patch = band(rng, 16)[:rows_n]
    grit = band(rng, 1.5, 0.7)[:rows_n]
    rut = smooth(0.35, 0.55, d + wander) * (1 - smooth(1.15, 1.35, d + wander))
    dust = smooth(1.15, 1.35, d + wander) * (1 - smooth(2.6, 3.0, d + 0.3 * patch))
    verge = smooth(2.6, 3.0, d + 0.3 * patch)
    crown = np.clip(1 - rut - dust - verge, 0, 1)
    rgb = sum(w[..., None] * np.array(TRACK[k]) for k, w in (("crown", crown), ("rut", rut), ("dust", dust), ("verge", verge)))
    # The half track is four pixel rows at the original's size, so the ruts' and the dust's lines blur together; the
    # grain lies along it instead: clods and wheel-churned patches a few metres long, gravel, and grass tufts on the
    # crown and verge, at the meadow's strength. Each band of the track reads its grain off another quarter of the noise,
    # so the bands' blotches do not line up into bars across the road. Drawn after the alpha's noise, so the strip's
    # shape keeps its bytes.
    zones = (crown, rut, dust, verge)
    coarse, fine = band(rng, 4) + 0.6 * band(rng, 1.8, 0.6), band(rng, 0.9, 0.7)
    mottle = sum(w * coarse[k * rows_n:(k + 1) * rows_n] for k, w in enumerate(zones))
    gravel = sum(w * fine[k * rows_n:(k + 1) * rows_n] for k, w in enumerate(zones))
    tuft = np.maximum(band(rng, 2.5, 0.6)[:rows_n], 0) ** 2 * (crown + verge)
    shade = 1 + GRAIN["patch"] * patch + GRAIN["grit"] * grit + GRAIN["mottle"] * mottle + GRAIN["gravel"] * gravel
    rgb = rgb * shade[..., None]
    rgb = rgb + np.clip(GRAIN["tuft"] * tuft, 0, 1)[..., None] * (np.array(TRACK["verge"]) * 0.75 - rgb)
    rgb = np.clip(rgb, 0, 1)
    alpha = 1 - smooth(3.2, 3.8, d + 0.25 * patch)
    return np.dstack([np.broadcast_to(rgb, (rows_n, SIZE, 3)), np.broadcast_to(alpha, (rows_n, SIZE))])


def junction(rng):
    # A quarter of a worn junction, for a quad whose two track sides meet at a corner: that corner at (0, 0), the strip
    # 64 m (one quad) each way, mirrored by the other quads round the corner. Packed dust over both tracks' near halves
    # out to about 6 m, fading by 12 m so their ruts come back; the inside corner rounded where wheels cut it, with one
    # faint rut curving across. It draws over the two side passes.
    n = SIZE // 4
    x = (np.arange(n)[None, :] + 0.5) / n * 64.0
    z = (np.arange(n)[:, None] + 0.5) / n * 64.0
    patch = band(rng, 16)[:n, :n]
    grit = band(rng, 1.5, 0.7)[:n, :n]
    rf = 5.0
    near = 2.8 + 0.3 * patch
    fillet = (x < near + rf) & (z < near + rf) & (np.hypot(x - near - rf, z - near - rf) > rf)
    arm = np.minimum(x, z)
    body = np.where(fillet | (x < near) | (z < near), 1.0, 0.0)
    alpha = body * (1 - smooth(6.0, 12.0, np.maximum(x, z) - 0.5 * arm + 0.6 * patch))
    r = 0.85 + rf + 1.0
    curve = (1 - smooth(0.25, 0.55, np.abs(np.hypot(x - r, z - r) - (r - 0.85)))) * (x < r) * (z < r)
    dust = np.array(TRACK["dust"]) * (1 + 0.06 * patch + 0.05 * grit)[..., None]
    rgb = dust + 0.5 * curve[..., None] * (np.array(TRACK["rut"]) - dust)
    return np.dstack([np.clip(rgb, 0, 1), np.clip(alpha, 0, 1)])


OVERLAYS = {"dirt_track_edge": track, "dirt_track_junction": junction}

GROUNDS = {"sand": prairie, "rock": breaks, "wheat_ripe": wheat("wheat_ripe"), "wheat_young": wheat("wheat_young"),
           "fallow": fallow, "stubble": stubble, "scoured": scoured, "beach": drift, "yard": yard}
GROUPS = (("sand", "rock", "wheat_ripe", "wheat_young", "fallow", "stubble", "scoured", "beach"), ("yard",))
# The overlays keep the seed they had before the yard's group, so their bytes do not move.
OVERLAY_SEED = SEED + 1

if __name__ == "__main__":
    ground_textures.main(sys.modules[__name__], sys.argv[1:])
