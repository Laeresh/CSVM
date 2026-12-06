"""The shared field crops' ground recipe for ground_textures.py: standing corn and mown hay, pictures that carry no biome,
for any biome profile whose `grounds` name them as its `corn` and `hay` kinds (BiomeProfile.FieldTune's corn and hay
shares grow them, on the survey grid and on the farm strips alike).

Rows run along u, as the Plains' field kinds' do, and the world turns a field's rows along its strip. Every period divides
the 256 m repeat, so the rows tile. The corn's rows average out of the far levels evenly; its planter passes and the
hay's mown stripes are wide enough to stay, so a field still reads as corn or hay from a crest. No profile names these
files, so FILES does. Run it to write them: python field_ground.py; ground_textures.py says what a recipe provides.
"""

import os
import sys

import numpy as np

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import ground_textures  # noqa: E402
from ground_textures import BASE, SCALE, SIZE, band, paint, relief  # noqa: E402
from plains_ground import smooth, streak  # noqa: E402

BIOME = "field"
SEED = 97

FILES = {
    "corn": {"texture": "field_corn"},
    "hay": {"texture": "field_hay"},
}

# TUNE. Each kind's normal map, as the RMS slope of its relief at 1024 px.
RELIEF = {"corn": 0.35, "hay": 0.2}

# (sRGB colour, share of the texture) darkest first. TUNE.
PALETTES = {
    # Standing green corn: soil in the shade between the rows, then leaves from shaded to sunlit. TUNE.
    "corn": [((0.085, 0.080, 0.060), 0.22), ((0.110, 0.150, 0.060), 0.16), ((0.180, 0.265, 0.095), 0.24),
             ((0.235, 0.330, 0.120), 0.24), ((0.300, 0.395, 0.160), 0.14)],
    # A fresh-mown hay field: green-grey regrowth and cut grass drying toward straw.
    "hay": [((0.250, 0.280, 0.150), 0.12), ((0.340, 0.375, 0.200), 0.26), ((0.425, 0.450, 0.255), 0.32),
            ((0.520, 0.520, 0.320), 0.20), ((0.620, 0.590, 0.400), 0.10)],
}

# The corn's rows, metres apart: the profile's `cover_rows`, so its cards stand on them. Wider than a planter's 0.75 m,
# so the original-resolution picture, a metre a texel, holds a row in one texel and its gap in the next. Its mips
# then average the rows out evenly, so no level fades them by hand (no ROWS).
CORN_ROW_M = 2

EDGE = {"from": 0.55, "ramp": 3.0, "patches": ((0.45, 20), (0.15, 6))}

# Each pixel row's v in metres.
V = np.arange(SIZE)[:, None] / SCALE


def tint(rgb, mask, colour, amount):
    """Blends toward `colour` by `amount` where the 0..1 mask is set."""
    a = (amount * mask)[..., None]
    return rgb * (1 - a) + a * np.array(colour)


def patches(rng, wavelength, lo, hi, detail=0.5):
    """A 0..1 mask of soft-edged patches about `wavelength` metres across, broken by a finer noise."""
    return smooth(lo, hi, band(rng, wavelength) + detail * band(rng, wavelength / 4, 0.6))


def rows(rng, period, wander, jitter):
    """Rows along u `period` metres apart, laid by eye: they swing sideways over tens of metres, each row's spacing
    jitters, and their contrast comes and goes, so no clean line runs to the horizon."""
    assert BASE % period == 0, "rows that do not divide the repeat break at its edge"
    shift = wander * (streak(rng, 96, 40) + 0.35 * streak(rng, 32, 12))
    each_row = jitter * streak(rng, 48, period * 1.2)
    row = np.cos(2 * np.pi * (V + shift + each_row) / period)
    return row * (0.3 + 0.7 * smooth(-0.9, 0.9, band(rng, 28)))


def straight_rows(period):
    """Straight rows along u `period` metres apart, 1 on a row's middle and -1 midway between. A row's middle lies a
    quarter period past each multiple of it, where GroundCover stands a profile's `cover_rows` cards."""
    assert BASE % period == 0, "rows that do not divide the repeat break at its edge"
    middle = (np.arange(SIZE)[:, None] + 0.5) / SCALE
    return np.cos(2 * np.pi * (middle / period - 0.25))


def passes(rng, width):
    """A machine's passes `width` metres wide along u, alternating light and dark as it went up and back, -1..1 with a
    soft step between passes and a slow drift so the passes wander a little."""
    assert BASE % (2 * width) == 0, "passes that do not divide the repeat break at its edge"
    drift = 1.5 * streak(rng, 128, 60)
    return np.tanh(3 * np.sin(np.pi * (V + drift) / width))


def corn(rng):
    # Standing green corn in straight rows over shaded soil, the planter's 8 m passes banded light and dark, lodged
    # patches where the rows blur, weeds in the low spots. Seen from above, the tassels fleck the leaves tan. The group's
    # generator draws as it always has, so the hay after it keeps its bytes; the tassels draw on their own.
    rows(rng, 1, 1.2, 0.12)  # the old wandering rows, drawn only so the generator reaches the hay where it did
    row = np.tanh(2.0 * straight_rows(CORN_ROW_M)) / np.tanh(2.0)
    lodged = patches(rng, 8, 0.7, 1.7)
    weeds = patches(rng, 12, 1.0, 2.0)
    row = row * (1 - 0.3 * lodged) * (1 - 0.3 * weeds)
    leaf = band(rng, 0.6, 0.7)
    band_ = passes(rng, 8)
    field = 0.1 * band(rng, 64) + 1.2 * row + 0.3 * leaf + 0.15 * band(rng, 4) + 0.15 * lodged + 0.25 * band_
    rgb = paint(field, PALETTES["corn"])
    tassels = smooth(1.6, 2.4, band(np.random.default_rng(SEED + 50), 0.5, 0.6)) * smooth(-0.2, 0.6, row)
    rgb = tint(rgb, tassels, (0.620, 0.520, 0.300), 0.8)
    rgb = tint(rgb, patches(rng, 14, 0.6, 1.8), (0.330, 0.400, 0.160), 0.2)
    return relief(rgb, row, 0.02), row + 0.3 * lodged + 0.2 * leaf


def hay(rng):
    # A hay field mown in 8 m passes up and back, the cut grass lying light one way and dark the other, raked into
    # windrows of drying straw every other pass, with patches of thinner and thicker regrowth.
    stripe = passes(rng, 8)
    windrow = smooth(0.55, 0.9, np.cos(2 * np.pi * (V + 1.5 * streak(rng, 64, 30)) / 16) + 0.15 * band(rng, 3, 0.6))
    blade = band(rng, 1.0, 0.7)
    lost = patches(rng, 14, 0.6, 1.6)
    field = 0.1 * band(rng, 64) + 0.45 * stripe * (1 - 0.6 * lost) + 0.5 * band(rng, 5) + 0.5 * blade
    rgb = paint(field, PALETTES["hay"])
    # The windrows' straw is more saturated than any regrowth, so a cover gated on saturation stands on them alone.
    rgb = tint(rgb, windrow, (0.700, 0.560, 0.240), 0.7)
    return relief(rgb, field + 1.5 * windrow, 0.015), 0.4 * stripe + 0.3 * blade + windrow


GROUNDS = {"corn": corn, "hay": hay}
GROUPS = (("corn", "hay"),)

if __name__ == "__main__":
    ground_textures.main(sys.modules[__name__], sys.argv[1:])
