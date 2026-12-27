"""The generated Plains' ground recipe for ground_textures.py: short-grass
prairie, red-brown breaks earth, ripe and young wheat, ploughed fallow, stubble, and the drought's scoured earth
and drift sand, the settlements' gravel yard, the river's sand bed, with edge overlays that fade the breaks and the drift onto their neighbours, and a dirt-track overlay that
section roads and farm lanes draw along quad sides, and every generated world's roads along their centrelines, and the
gravel road between the towns. No chapter shows the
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

# The river's bed (the profile's lines.bed_texture) is no role of the profile's grounds, and its name carries no biome.
FILES = {"river_sand": {"texture": "river_sand"}}

# TUNE. Each ground's normal map, as the RMS slope of its relief at 1024 px: the fallow's furrows deepest.
RELIEF = {"sand": 0.2, "rock": 0.45, "wheat_ripe": 0.3, "wheat_young": 0.3, "fallow": 0.5, "stubble": 0.25,
          "scoured": 0.15, "beach": 0.15, "yard": 0.2, "river_sand": 0.12}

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
    # breaks-02's sandbar again, the river's: a little redder than the drift, its darkest shares the damp sand.
    "river_sand": [((0.610, 0.510, 0.390), 0.08), ((0.690, 0.590, 0.460), 0.18), ((0.745, 0.645, 0.515), 0.30),
                   ((0.785, 0.690, 0.560), 0.28), ((0.825, 0.735, 0.610), 0.16)],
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

RIVER_EDGE = {"from": 0.5, "ramp": 2.0, "patches": ((0.35, 48), (0.25, 14), (0.1, 4))}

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


def river_sand(rng):
    # A wide river's sand bed: broad bars, damp hollows between them and a ripple grain. No streaks along the flow: the bed
    # maps its two halves as mirror images, which any direction in the picture would show.
    bar = band(rng, 40) + 0.5 * band(rng, 14)
    damp = np.maximum(-band(rng, 22), 0) ** 2
    field = 0.6 * bar - 0.35 * damp + 0.35 * band(rng, 5, 0.6) + 0.3 * band(rng, 1.5, 0.7)
    return relief(paint(field, PALETTES["river_sand"]), bar, 0.02), 0.4 * bar + band(rng, 2, 0.6)


def smooth(lo, hi, x):
    t = np.clip((x - lo) / (hi - lo), 0, 1)
    return t * t * (3 - 2 * t)


# The dirt track's colours, outward from the line: a grassy crown, the wheel ruts, the dust beside them, a darker verge.
# Dusty brown-grey at farmstead-02's and derelict-02's track brightness (black and white). TUNE.
TRACK = {"crown": (0.460, 0.440, 0.310), "rut": (0.430, 0.390, 0.320), "dust": (0.600, 0.550, 0.460),
         "verge": (0.380, 0.370, 0.260)}
# The track's brightness grain, each noise's share. TUNE.
GRAIN = {"patch": 0.06, "grit": 0.05, "mottle": 0.10, "gravel": 0.10, "sand": 0.08, "tuft": 0.5}
# The track's picture: metres across (its middle on the line) and along per repeat, as GeneratedWorld.TrackMetresAcross and
# TrackMetresPerRepeat map it, and its pixels at the HD size, about 25 a metre across and 32 along.
TRACK_METRES = (10.0, 64.0)
TRACK_PIXELS = (256, 2048)
# How far from its line the track's paint reaches: a lane is cut there (GeneratedWorld's TrackHalf and a road's half width).
TRACK_HALF = 3.5
# The junction's picture, centred on the crossing, as GeneratedWorld.JunctionMetres maps it, at the track's 32 px a metre.
JUNCTION_METRES = (24.0, 24.0)
JUNCTION_PIXELS = (768, 768)


def track_band(rng, wavelength, width=0.5, pixels=TRACK_PIXELS, metres=TRACK_METRES):
    """band() on a track picture: tileable noise with its energy around `wavelength` metres, zero mean, unit spread."""
    fy, fx = (np.fft.fftfreq(n, m / n) for n, m in zip(pixels, metres))
    r = np.hypot(fy[:, None], fx[None, :]) * wavelength
    spectrum = np.exp(-(np.log(np.maximum(r, 1e-6)) ** 2) / (2 * width ** 2))
    spectrum[0, 0] = 0
    n = np.real(np.fft.ifft2(np.fft.fft2(rng.standard_normal(pixels)) * spectrum))
    return (n - n.mean()) / n.std()


def track_grain(rng, patch, pixels, metres):
    """The track's shade over its colours: wheel-churned patches, grit, clods a few metres long, gravel and a fine sand grain."""
    noise = {k: track_band(rng, w, s, pixels, metres) for k, w, s in (("grit", 1.5, 0.7), ("gravel", 0.9, 0.7), ("sand", 0.25, 0.7))}
    mottle = track_band(rng, 4, 0.5, pixels, metres) + 0.6 * track_band(rng, 1.8, 0.6, pixels, metres)
    return (1 + GRAIN["patch"] * patch + GRAIN["mottle"] * mottle + sum(GRAIN[k] * n for k, n in noise.items()))[..., None]


def track(rng, colours=TRACK):
    # A whole 7 m section-line track, its middle on the line, so the two halves are not mirror images. The track wanders a
    # little along the line and each verge frays on its own, clear by TRACK_HALF, where a lane's piece ends. Its ruts,
    # about 0.2 m across, keep their lines at this density.
    rows, cols = TRACK_PIXELS
    s = (np.arange(rows)[:, None] + 0.5) / rows * TRACK_METRES[0] - TRACK_METRES[0] / 2
    wander = 0.15 * np.clip(track_band(rng, 24)[:1], -1.3, 1.3)
    patch = np.clip(track_band(rng, 16), -1.6, 1.6)
    ragged = 0.1 * np.clip(track_band(rng, 1.2, 0.6), -2, 2)
    d = np.abs(s - wander)
    rut = smooth(0.35, 0.55, d) * (1 - smooth(1.05, 1.25, d))
    verge = smooth(2.0, 2.3, d + 0.2 * patch + ragged)
    dust = smooth(1.05, 1.25, d) * (1 - verge)
    crown = np.clip(1 - rut - dust - verge, 0, 1)
    rgb = sum(w[..., None] * np.array(colours[k]) for k, w in (("crown", crown), ("rut", rut), ("dust", dust), ("verge", verge)))
    tuft = np.maximum(track_band(rng, 2.5, 0.6), 0) ** 2 * (crown + verge)
    # The tufts keep the grain, or at this density they read as flat cut-out blobs.
    rgb = (rgb + np.clip(GRAIN["tuft"] * tuft, 0, 0.6)[..., None] * (np.array(colours["verge"]) * 0.8 - rgb))
    rgb = rgb * track_grain(rng, patch, TRACK_PIXELS, TRACK_METRES)
    alpha = 1 - smooth(2.6, 3.0, np.abs(s) + 0.15 * patch + ragged)
    assert alpha[np.abs(s[:, 0]) >= TRACK_HALF].max() == 0, "the track's paint reaches past a lane's edge"
    return np.dstack([np.clip(rgb, 0, 1), alpha])


def junction(rng):
    # A worn crossing, its middle on the corner where two tracks meet, drawn over the two tracks' pictures in world x and z, so
    # the quads round the corner continue it unmirrored. Packed dust over the middle and out along the four arms, fading by
    # 9 m so their ruts come back; each inside corner rounded where wheels cut it, some crossed by a faint rut curving
    # across. The track's colours and grain, clear by the picture's edges, which the world clamps.
    rows, cols = JUNCTION_PIXELS
    x = np.abs((np.arange(cols)[None, :] + 0.5) / cols * JUNCTION_METRES[1] - JUNCTION_METRES[1] / 2)
    z = np.abs((np.arange(rows)[:, None] + 0.5) / rows * JUNCTION_METRES[0] - JUNCTION_METRES[0] / 2)
    band_here = lambda w, s=0.5: track_band(rng, w, s, JUNCTION_PIXELS, JUNCTION_METRES)  # noqa: E731
    patch = np.clip(band_here(16), -1.6, 1.6)
    ragged = 0.1 * np.clip(band_here(1.2, 0.6), -2, 2)
    rf, near = 5.0, 2.6
    # Metres outside the dust: past the arms' sides, or inside an inside corner's rounding.
    inner = (x < near + rf) & (z < near + rf)
    out = np.where(inner, rf - np.hypot(x - near - rf, z - near - rf), np.minimum(x, z) - near)
    body = 1 - smooth(-0.3, 0.3, out + 0.2 * patch + ragged)
    alpha = body * (1 - smooth(5.0, 9.0, np.maximum(x, z) - 0.5 * np.minimum(x, z) + 0.6 * patch))
    # A faint rut curving across some inside corners, each its own strength, and the tracks' own ruts faint under the dust.
    r = 0.85 + rf + 1.0
    sx = (np.arange(cols)[None, :] >= cols // 2).astype(int)
    sz = (np.arange(rows)[:, None] >= rows // 2).astype(int)
    strength = np.array([[0.9, 0.0], [0.4, 0.7]])[sz, sx]
    curve = strength * (1 - smooth(0.1, 0.25, np.abs(np.hypot(x - r, z - r) - (r - 0.85)))) * (x < r) * (z < r)
    straight = 0.3 * np.maximum(smooth(0.35, 0.55, z) * (1 - smooth(1.05, 1.25, z)), smooth(0.35, 0.55, x) * (1 - smooth(1.05, 1.25, x)))
    dust = np.array(TRACK["dust"])
    rgb = dust + np.clip(curve + straight, 0, 1)[..., None] * (np.array(TRACK["rut"]) - dust)
    rgb = rgb * track_grain(rng, patch, JUNCTION_PIXELS, JUNCTION_METRES)
    alpha = np.clip(alpha, 0, 1)
    assert max(alpha[[0, -1]].max(), alpha[:, [0, -1]].max()) == 0, "the junction reaches its picture's edge, which the world clamps"
    return np.dstack([np.clip(rgb, 0, 1), alpha])



def river_edge(rng):
    # The river sand's edge, over 40 m of bank in long lobes and grass islands, softer than the grounds' edges. The sand is
    # its group's one picture, so a fresh generator on the group's seed draws it again. Those lobes leave holes at the bed's
    # own row, so the last tenth closes to whole sand, or the join would draw as a line. No more of it may: the game draws a
    # picture whose ink is 45 % opaque as a hard cutout (TextureArchive.AlphaIsSoft).
    picture = ground_textures.edge(river_sand(np.random.default_rng(SEED + 2))[0], rng, RIVER_EDGE)
    whole = np.clip(np.linspace(-9.0, 1.1, len(picture)), 0, 1)[:, None]
    picture[..., 3] += (1 - picture[..., 3]) * whole
    ink = picture[..., 3][picture[..., 3] >= 32 / 255]
    assert np.mean(ink >= 200 / 255) < 0.44, "the river's edge would draw as a hard cutout"
    return picture


# The town road, crowned gravel between shallow ditches (sRGB). TUNE.
GRAVEL = {"lane": (0.680, 0.640, 0.555), "loose": (0.560, 0.520, 0.435), "berm": (0.470, 0.430, 0.330),
          "bank": (0.440, 0.430, 0.300), "ditch": (0.310, 0.310, 0.195)}
# The share of the track's grain (track_grain) gravel takes: graded stone is more even than churned earth.
GRAVEL_GRAIN = 0.45
# Its picture and its junction's, as GeneratedWorld.TownRoadMetresAcross and TownJunctionMetres map them, 32 pixels a metre.
GRAVEL_METRES = (16.0, 64.0)
GRAVEL_PIXELS = (512, 2048)
GRAVEL_JUNCTION_METRES = (32.0, 32.0)
GRAVEL_JUNCTION_PIXELS = (1024, 1024)
# How far from its line the paint reaches past the ditches, and in a town (GeneratedWorld.TownRoadHalf, TownStreetHalf).
GRAVEL_HALF, STREET_HALF = 7.0, 4.4


def gravel(rng, pixels, metres, lanes, loose):
    """Gravel's colours: worn wheel lanes by weight, the loose stone between them, dusty patches and a stony grain."""
    rgb = np.array(GRAVEL["loose"]) + np.clip(lanes, 0, 1)[..., None] * (np.array(GRAVEL["lane"]) - np.array(GRAVEL["loose"]))
    rgb = rgb + np.clip(loose, 0, 1)[..., None] * (np.array(GRAVEL["berm"]) - rgb)
    grain = track_grain(rng, np.clip(track_band(rng, 16, 0.5, pixels, metres), -1.6, 1.6), pixels, metres)
    return rgb * (1 + GRAVEL_GRAIN * (grain - 1))


def gravel_road(ditched):
    # A whole road, its middle on the line. Traffic shares the crown and spreads to a lane either side, throwing loose stone
    # into the ridges between and the berm. Past the berm a grass bank falls to a damp ditch and rises to the field. A town's
    # street ends at its berm.
    def draw(rng):
        rows = GRAVEL_PIXELS[0]
        here = lambda w, s=0.5: track_band(rng, w, s, GRAVEL_PIXELS, GRAVEL_METRES)  # noqa: E731
        s = (np.arange(rows)[:, None] + 0.5) / rows * GRAVEL_METRES[0] - GRAVEL_METRES[0] / 2
        wander = 0.2 * np.clip(here(28)[:1], -1.3, 1.3)
        ragged = 0.12 * np.clip(here(1.5, 0.6), -2, 2)
        d = np.abs(s - wander)
        lanes = np.maximum(1 - smooth(0.3, 0.9, d), smooth(1.5, 1.9, d) * (1 - smooth(2.7, 3.2, d))) + 0.12 * here(3)
        rgb = gravel(rng, GRAVEL_PIXELS, GRAVEL_METRES, lanes, smooth(3.2, 3.9, d + ragged))
        e = np.abs(s) + ragged
        if ditched:
            grass = smooth(4.1, 4.5, e)
            damp = smooth(4.7, 5.3, e) * (1 - smooth(5.7, 6.4, e))
            green = np.array(GRAVEL["bank"]) + damp[..., None] * (np.array(GRAVEL["ditch"]) - np.array(GRAVEL["bank"]))
            rgb = rgb + grass[..., None] * (green * (1 + 0.12 * here(1.8, 0.6) + 0.08 * here(0.4, 0.6))[..., None] - rgb)
        half = GRAVEL_HALF if ditched else STREET_HALF
        alpha = 1 - smooth(half - 0.7, half - 0.25, e)
        assert alpha[np.abs(s[:, 0]) >= half].max() == 0, "the gravel road's paint reaches past its half width"
        return np.dstack([np.clip(rgb, 0, 1), alpha])
    return draw


def gravel_junction(rng):
    # The town road's crossing, on the corner where it meets a track or itself, as junction() is the tracks'. Its gravel runs a
    # little way out along all four arms, over the ditches as over a culvert, each inside corner rounded.
    rows, cols = GRAVEL_JUNCTION_PIXELS
    x = np.abs((np.arange(cols)[None, :] + 0.5) / cols * GRAVEL_JUNCTION_METRES[1] - GRAVEL_JUNCTION_METRES[1] / 2)
    z = np.abs((np.arange(rows)[:, None] + 0.5) / rows * GRAVEL_JUNCTION_METRES[0] - GRAVEL_JUNCTION_METRES[0] / 2)
    here = lambda w, s=0.5: track_band(rng, w, s, GRAVEL_JUNCTION_PIXELS, GRAVEL_JUNCTION_METRES)  # noqa: E731
    patch = np.clip(here(16), -1.6, 1.6)
    ragged = 0.12 * np.clip(here(1.5, 0.6), -2, 2)
    rf, near = 7.0, 4.4
    inner = (x < near + rf) & (z < near + rf)
    out = np.where(inner, rf - np.hypot(x - near - rf, z - near - rf), np.minimum(x, z) - near)
    body = 1 - smooth(-0.4, 0.4, out + ragged)
    alpha = np.clip(body * (1 - smooth(7.0, 12.0, np.maximum(x, z) - 0.5 * np.minimum(x, z) + 0.6 * patch)), 0, 1)
    rgb = gravel(rng, GRAVEL_JUNCTION_PIXELS, GRAVEL_JUNCTION_METRES, 0.75 + 0.2 * here(3), smooth(-0.9, -0.2, out + ragged))
    assert max(alpha[[0, -1]].max(), alpha[:, [0, -1]].max()) == 0, "the gravel junction reaches its picture's edge, which the world clamps"
    return np.dstack([np.clip(rgb, 0, 1), alpha])


OVERLAYS = {"dirt_track_edge": track, "dirt_track_junction": junction, "river_sand_edge": river_edge,
            "gravel_road": gravel_road(True), "gravel_road_street": gravel_road(False), "gravel_road_junction": gravel_junction}

GROUNDS = {"sand": prairie, "rock": breaks, "wheat_ripe": wheat("wheat_ripe"), "wheat_young": wheat("wheat_young"),
           "fallow": fallow, "stubble": stubble, "scoured": scoured, "beach": drift, "yard": yard, "river_sand": river_sand}
GROUPS = (("sand", "rock", "wheat_ripe", "wheat_young", "fallow", "stubble", "scoured", "beach"), ("yard",), ("river_sand",))
# The overlays keep the seed they had before the yard's and the river's groups, so their bytes do not move.
OVERLAY_SEED = SEED + 1

if __name__ == "__main__":
    ground_textures.main(sys.modules[__name__], sys.argv[1:])
