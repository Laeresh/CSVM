"""The rail line's pictures, one pair per look a biome names in its profile (rail_texture, GeneratedTrack). Run it to
write them beside this script: python rail_textures.py [--sheet <path>].

Both are laid in the line's own frame: u runs across the formation, 8 m from its left edge to its right, v along it.

  rail_track.png.bin    the track near: four ties of a 1930s single track (1.435 m gauge, ties 2.6 m long at
                        0.55 m centres) on a crushed-stone ballast crest, its slopes and a cinder shoulder. RGB is the
                        colour, A the bright running top of each rail, which the shader makes shine.
  rail_track_far.png.bin  the same picture averaged along v, one row repeated: what the track is past the distance at
                        which the ties would shimmer. The regular ties fade into it, so nothing periodic is ever drawn
                        smaller than a few pixels. Far off it reads as a dark line with a pale ballast edge.

rail_track_plains   the plains' line: its ballast dark cinder through, weeds on the shoulders and between the ties.
rail_track_desert   the desert's: pale sun-bleached stone and grey ties, sand drifted over the shoulders and the ties' ends.
Each has its _far twin. The pictures share the random draws, so rail_track keeps its bytes whatever the others do.

Written as PNG bytes under .png.bin, as the ground pictures are (Godot imports no .bin).
"""

import os
import sys

import numpy as np
from PIL import Image

sys.dont_write_bytecode = True

HERE = os.path.dirname(os.path.abspath(__file__))
WIDE, LONG = 512, 128
FORMATION, REPEAT = 8.0, 2.2
GAUGE, HEAD, FOOT = 1.435, 0.07, 0.14
TIE_LONG, TIE_WIDE, TIES = 2.6, 0.23, 4
CREST, TOE = 1.9, 2.9
SEED = 1930


def noise(rng, scale_u, scale_v):
    """Tileable smooth noise with features about scale_u by scale_v pixels, zero mean, unit spread."""
    f_u = np.fft.fftfreq(WIDE)[None, :] * scale_u
    f_v = np.fft.fftfreq(LONG)[:, None] * scale_v
    spectrum = np.exp(-(f_u ** 2 + f_v ** 2) * 4.0)
    spectrum[0, 0] = 0
    n = np.real(np.fft.ifft2(np.fft.fft2(rng.standard_normal((LONG, WIDE))) * spectrum))
    return (n - n.mean()) / n.std()


def stones(rng, size):
    """Ballast: packed stones about `size` pixels across, each its own grey, with a dark gap between them."""
    y, x = np.mgrid[0:LONG, 0:WIDE]
    count = int(WIDE * LONG / (size * size) * 1.3)
    cx, cy = rng.uniform(0, WIDE, count), rng.uniform(0, LONG, count)
    best = np.full((LONG, WIDE), 1e9)
    second = np.full((LONG, WIDE), 1e9)
    shade = np.zeros((LONG, WIDE))
    tone = rng.uniform(-1, 1, count)
    for k in range(count):
        dx = (x - cx[k] + WIDE / 2) % WIDE - WIDE / 2
        dy = (y - cy[k] + LONG / 2) % LONG - LONG / 2
        d = np.hypot(dx, dy)
        closer = d < best
        second = np.where(closer, best, np.minimum(second, d))
        shade = np.where(closer, tone[k], shade)
        best = np.where(closer, d, best)
    edge = np.clip((second - best) / (0.35 * size), 0, 1)
    return shade, edge


# Each look's colours: the ballast's grey and tint, how far its crest is fouled, the shoulder's cinder and weeds, the
# ties' wood, and the sand drifted over it all (none for the first).
LOOKS = {
    "rail_track": dict(grey=0.58, tint=(1.0, 0.97, 0.92), foul=0.75, cinder=0.2, weeds=(0.30, 0.31, 0.16), reach=0.0, wood=0.12, wood_tint=(1.0, 0.86, 0.70), sand=0.0),
    "rail_track_plains": dict(grey=0.30, tint=(1.0, 0.93, 0.86), foul=0.85, cinder=0.17, weeds=(0.33, 0.33, 0.17), reach=0.9, wood=0.13, wood_tint=(1.0, 0.86, 0.70), sand=0.0),
    "rail_track_desert": dict(grey=0.74, tint=(1.0, 0.95, 0.86), foul=0.35, cinder=0.42, weeds=(0.52, 0.45, 0.32), reach=0.0, wood=0.36, wood_tint=(1.0, 0.94, 0.86), sand=1.0),
}


def main(argv):
    sheets = []
    for name, look in LOOKS.items():
        near, profile = paint(look)
        save(near, os.path.join(HERE, name + ".png.bin"))
        save(profile, os.path.join(HERE, name + "_far.png.bin"))
        sheets.append(np.concatenate([near[..., :3], profile[..., :3].repeat(LONG // 8, 0), np.dstack([near[..., 3]] * 3)], axis=0))
    if "--sheet" in argv:
        sheet = np.concatenate(sheets, axis=1)
        Image.fromarray(np.clip(np.round(sheet * 255), 0, 255).astype(np.uint8), "RGB").save(argv[argv.index("--sheet") + 1])


def paint(look):
    """One look's near picture (RGBA) and its far row."""
    rng = np.random.default_rng(SEED)
    metres = (np.arange(WIDE) + 0.5) / WIDE * FORMATION - FORMATION / 2
    across = np.abs(metres)[None, :].repeat(LONG, 0)
    along = ((np.arange(LONG) + 0.5) / LONG * REPEAT)[:, None].repeat(WIDE, 1)
    grain = noise(rng, 30, 30)

    shade, edge = stones(rng, 5)
    grey = look["grey"] + 0.07 * shade + 0.03 * grain
    t = look["tint"]
    ballast = np.dstack([grey * t[0], grey * t[1], grey * t[2]]) * (0.72 + 0.28 * edge)[..., None]
    # The crest is fouled dark between and under the ties, cinder and rust brown; its slopes stay pale clean stone.
    foul = np.clip((CREST - across) / 0.6, 0, 1) * look["foul"]
    ballast = ballast * (1 - foul[..., None]) + np.array([0.30, 0.22, 0.15]) * foul[..., None]
    rust = np.exp(-((across / (GAUGE * 0.45)) ** 2)) * 0.35
    ballast = ballast * (1 - rust[..., None]) + np.array([0.27, 0.15, 0.08]) * rust[..., None]

    cinder_shade, cinder_edge = stones(rng, 3)
    c = look["cinder"] + 0.04 * cinder_shade + 0.04 * grain
    cinder = np.dstack([c * 1.05, c * 0.98, c * 0.86]) * (0.8 + 0.2 * cinder_edge)[..., None]
    weed_noise = noise(rng, 12, 12)
    weeds = np.clip(weed_noise * 0.5 + (across - TOE) * 1.6, 0, 1)
    cinder = cinder * (1 - 0.8 * weeds[..., None]) + np.array(look["weeds"]) * 0.8 * weeds[..., None]
    colour = np.where((across > TOE)[..., None], cinder, ballast)
    # The ballast's slope darkens into the cinder as it goes down.
    slope = np.clip((across - CREST) / (TOE - CREST), 0, 1)
    colour = colour * (1 - 0.25 * slope[..., None])

    # Ties: sawn, creosoted, weathered grey-brown, each its own shade, their ends ragged in the ballast.
    phase = (along / (REPEAT / TIES)) % 1.0
    index = np.floor(along / (REPEAT / TIES)).astype(int)
    tie_tone = rng.uniform(-1, 1, TIES)[index]
    end = TIE_LONG / 2 + 0.04 * noise(rng, 4, 40)
    tie = (np.abs(phase - 0.5) * (REPEAT / TIES) < TIE_WIDE / 2) & (across < end)
    wood = look["wood"] + 0.03 * tie_tone + 0.03 * noise(rng, 60, 2)
    w = look["wood_tint"]
    timber = np.dstack([wood * w[0], wood * w[1], wood * w[2]])
    colour = np.where(tie[..., None], timber, colour)
    # Weeds reaching in from the shoulders over the ballast's slope and between the ties, never over a tie.
    if look["reach"] > 0:
        tufts = np.clip(weed_noise * 0.7 + (across - TOE + look["reach"]) * 1.2 - 0.5, 0, 1) * (~tie)
        colour = colour * (1 - 0.75 * tufts[..., None]) + np.array(look["weeds"]) * 0.75 * tufts[..., None]
    # Sand blown over the shoulders and the ties' ends, thinning toward the crest. Its own draws keep the others' bytes.
    if look["sand"] > 0:
        drift_rng = np.random.default_rng(SEED + 1)
        dust = noise(drift_rng, 8, 20)
        drift = np.clip(dust * 0.25 + (across - CREST - 0.4) * 0.9, 0, 1) * look["sand"]
        sand = np.dstack([0.78 + 0.03 * dust, 0.68 + 0.03 * dust, 0.52 + 0.03 * dust])
        colour = colour * (1 - drift[..., None]) + sand * drift[..., None]

    # Rails: a rusty web and foot either side of a bright worn head, with tie plates under them.
    off = np.abs(across - GAUGE / 2 - HEAD / 2)
    plate = tie & (off < 0.10)
    colour = np.where(plate[..., None], np.array([0.20, 0.15, 0.12]), colour)
    foot = off < FOOT / 2
    colour = np.where(foot[..., None], np.array([0.24, 0.15, 0.10]), colour)
    head = off < HEAD / 2
    top = off < HEAD * 0.28
    colour = np.where(head[..., None], np.array([0.33, 0.27, 0.23]), colour)
    colour = np.where(top[..., None], np.array([0.70, 0.69, 0.67]), colour)
    metal = np.where(top, 1.0, np.where(head, 0.35, 0.0))

    near = np.dstack([np.clip(colour, 0, 1), metal])
    return near, near.mean(axis=0, keepdims=True).repeat(8, 0)


def save(rgba, path):
    data = np.clip(np.round(rgba * 255), 0, 255).astype(np.uint8)
    Image.fromarray(data, "RGBA").save(path, "PNG", optimize=True)


if __name__ == "__main__":
    main(sys.argv[1:])
