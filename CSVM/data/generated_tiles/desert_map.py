"""Draws the generated desert's tiles (desert.json beside this script) as a stylised paper map.

An exploration for PLAN-generated-worlds C10: a briefing map drawn offline from our own tile data,
to compare with the top-down render the game makes of each tile (C9). It reads desert.json and
the ground palettes in ../generated_ground/desert_ground.py, and nothing of the game's files or
pixels, so its images could ship.

The 16 x 16 map it assembles is NOT the game's seed-N world. No grid is dumped from the game yet,
so this script fills its own: basin or mesa corner classes from a smooth random field, an arroyo
flag on a random share of basin-to-basin edges, a crossing position per cliff or arroyo edge, and
per cell a tile and quarter turn whose four seams read those (the same corner rule TileSolver
relies on, without its collapse order or weights per neighbour). Turns follow SeamTiles: a quarter turn carries (u, v) to (1 - v, u),
and edge k's seam moves to edge k + 1.

Two styles, so the user has a choice:
  a  survey: pale flat tints per ground type, light hill shading, 20 m contours with a heavier
     line every 100 m, cliffs drawn as hachures, washes as a blue stipple with a channel line.
  b  briefing: khaki paper, strong hill shading, 50 m contours only, cliffs as a dark rim with
     ticks pointing down the face, washes as a dotted blue line, a lettered 1 km grid.

Maps are drawn with +x to the right and -z up. Arroyo channels are read off the heights (a narrow
trough), since the tiles store no wash grid, so a dune field's troughs can show as wash too.

Usage: python desert_map.py [seed] [out_dir]
Writes contact_<style>.png (every tile unturned, named) and map_<style>.png (the filled
16 x 16 map, 16 km at 1024 px) for each style.
"""

import importlib.util
import json
import os
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFont

sys.dont_write_bytecode = True

HERE = os.path.dirname(os.path.abspath(__file__))
GRID = 16
MAP_PX = 1024
TILE_PX = 256
# Drawn at twice the size and scaled down, which antialiases the contours and hachures.
SUPER = 2
BASIN = 120.0
MESA_TOP = BASIN + 60.0
CLIFF_SLOPE = 0.7

# Contour levels sit off the basin floor (120 m) and the mesa seam height (270 m): a level on a
# seam's flat profile would trace the tile grid. `exag` scales heights for the shading only.
STYLES = {
    "a": dict(paper=(0.95, 0.92, 0.84), tint_mix=0.55, shade=0.45, exag=1.5, contour=20.0, index=100.0,
              offset=5.0, contour_rgb=(0.55, 0.36, 0.22), cliffs="hachure", grid=False),
    "b": dict(paper=(0.88, 0.84, 0.72), tint_mix=0.45, shade=0.9, exag=2.5, contour=50.0, index=None,
              offset=0.0, contour_rgb=(0.45, 0.33, 0.22), cliffs="rim", grid=True),
}
WASH_RGB = np.array((0.36, 0.52, 0.66))
SEA_RGB = np.array((0.42, 0.6, 0.72))
INK = np.array((0.24, 0.17, 0.12))
HACHURE = np.array((0.36, 0.27, 0.2))


def load_palettes():
    spec = importlib.util.spec_from_file_location(
        "desert_ground", os.path.join(HERE, "..", "generated_ground", "desert_ground.py"))
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    return mod.PALETTES


def tints(palettes):
    """One flat colour per ground type (0 sand, 1 scrub, 2 rock, 3 water, drawn as sea). Scrub takes its two darkest
    shades, its plants, because its mean is too close to sand's to tell apart on a map."""
    out = []
    for name in ("sand", "scrub", "rock"):
        pal = sorted(palettes[name], key=lambda e: sum(e[0]))
        if name == "scrub":
            pal = pal[:2]
        rgb = np.array([c for c, _ in pal])
        w = np.array([s for _, s in pal])
        out.append((rgb * w[:, None]).sum(0) / w.sum())
    return np.array(out + [SEA_RGB])


def turn(a, rotation):
    """The array of a tile turned `rotation` quarter turns, read the way SeamTiles.HeightOf reads it."""
    last = a.shape[0] - 1
    i, j = np.meshgrid(np.arange(last + 1), np.arange(last + 1))
    for _ in range(rotation % 4):
        i, j = j, last - i
    return a[j, i]


def reverse(seam):
    """SeamTiles.Reverse: corners swapped, a crossing at tenth d read at 10 - d."""
    tail = seam[2:]
    if tail[-1:].isdigit():
        tail = tail[:-1] + str(10 - int(tail[-1]))
    return seam[1] + seam[0] + tail


def load_tiles():
    with open(os.path.join(HERE, "desert.json"), encoding="utf-8") as f:
        data = json.load(f)
    n, q = data["height_samples"], data["ground_quads"]
    tiles = []
    for t in data["tiles"]:
        # Multi-cell tiles (a pinned base) are placed only by a mission, which this fill has none of.
        if "cells" in t:
            continue
        tiles.append(dict(name=t["name"], edges=t["edges"], weight=t["weight"],
                          h=np.array(t["heights"], dtype=float).reshape(n, n),
                          g=np.array([int(c) for c in t["ground"]]).reshape(q, q)))
    return tiles


def fill(tiles, rng):
    """A 16 x 16 grid of (tile, turn) whose every seam meets its neighbour's reverse."""
    by_seams = {}
    for t, tile in enumerate(tiles):
        for r in range(4):
            key = tuple(tile["edges"][(side - r) % 4] for side in range(4))
            by_seams.setdefault(key, []).append((t, r, tile["weight"]))
    coarse = rng.random((6, 6))
    pos = np.linspace(0, 5, GRID + 1)
    i0 = np.minimum(pos.astype(int), 4)
    f = pos - i0
    field = (coarse[i0][:, i0] * (1 - f)[None, :] + coarse[i0][:, i0 + 1] * f[None, :]) * (1 - f)[:, None] \
        + (coarse[i0 + 1][:, i0] * (1 - f)[None, :] + coarse[i0 + 1][:, i0 + 1] * f[None, :]) * f[:, None]
    field = field + 0.25 * rng.random(field.shape)
    high = field > np.quantile(field, 0.68)
    corner = np.where(high, "H", "L")
    # Arroyo flags on vertical (x = const) and horizontal (z = const) lattice edges, and a crossing
    # position per edge in tenths toward +z or +x, drawn from the positions the tile set names.
    names = {e for t in tiles for e in t["edges"]}
    cliff_at = sorted({int(e[-1]) for e in names if e[0] != e[1] and "S" not in e[:2]})
    wash_at = sorted({int(e[-1]) for e in names if "w" in e})
    wash_v = rng.random((GRID, GRID + 1)) < 0.35
    wash_h = rng.random((GRID + 1, GRID)) < 0.35
    pick = lambda shape: rng.integers(0, 1 << 30, shape)
    at_v, at_h = pick((GRID, GRID + 1)), pick((GRID + 1, GRID))
    grid = []
    for cz in range(GRID):
        row = []
        for cx in range(GRID):
            c = [corner[cz, cx + 1], corner[cz + 1, cx + 1], corner[cz + 1, cx], corner[cz, cx]]
            w = [wash_v[cz, cx + 1], wash_h[cz + 1, cx], wash_v[cz, cx], wash_h[cz, cx]]
            at = [at_v[cz, cx + 1], at_h[cz + 1, cx], at_v[cz, cx], at_h[cz, cx]]
            seams = []
            for k in range(4):
                a, b = c[k], c[(k + 1) % 4]
                washed = w[k] and a == b == "L"
                name = a + b + ("w" if washed else "")
                if a != b or washed:
                    choices = cliff_at if a != b else wash_at
                    d = choices[at[k] % len(choices)]
                    # Edges 0 and 3 walk toward +z and +x; edges 1 and 2 walk back.
                    name += str(d if k in (0, 3) else 10 - d)
                seams.append(name)
            seams = tuple(seams)
            options = by_seams.get(seams)
            assert options, f"no tile for seams {seams}"
            weights = np.array([o[2] for o in options])
            t, r, _ = options[rng.choice(len(options), p=weights / weights.sum())]
            row.append((t, r))
        grid.append(row)
    return grid


def assemble(tiles, grid):
    n = tiles[0]["h"].shape[0] - 1
    q = tiles[0]["g"].shape[0]
    h = np.zeros((GRID * n + 1, GRID * n + 1))
    g = np.zeros((GRID * q, GRID * q), dtype=int)
    for cz in range(GRID):
        for cx in range(GRID):
            t, r = grid[cz][cx]
            th, tg = turn(tiles[t]["h"], r), turn(tiles[t]["g"], r)
            # A seam both tiles wrote must agree: the check that turns and seam names line up.
            if cx:
                assert np.abs(h[cz * n:cz * n + n + 1, cx * n] - th[:, 0]).max() < 0.15, (cx, cz)
                assert tiles[t]["edges"][(2 - r) % 4] == reverse(tiles[grid[cz][cx - 1][0]]["edges"][(0 - grid[cz][cx - 1][1]) % 4])
            if cz:
                assert np.abs(h[cz * n, cx * n:cx * n + n + 1] - th[0, :]).max() < 0.15, (cx, cz)
            h[cz * n:cz * n + n + 1, cx * n:cx * n + n + 1] = th
            g[cz * q:cz * q + q, cx * q:cx * q + q] = tg
    return h, g


def resize(a, size, box, resample):
    return np.asarray(Image.fromarray(a.astype(np.float32), "F").resize((size, size), resample, box=box), dtype=float)


def blur(a, r):
    """About a Gaussian of radius r pixels: three box passes along each axis."""
    r = max(1, int(r))
    for axis in (0, 1):
        for _ in range(3):
            pad = [(0, 0), (0, 0)]
            pad[axis] = (r + 1, r)
            c = np.cumsum(np.pad(a, pad, mode="edge"), axis=axis)
            a = (np.take(c, range(2 * r + 1, c.shape[axis]), axis=axis)
                 - np.take(c, range(0, c.shape[axis] - 2 * r - 1), axis=axis)) / (2 * r + 1)
    return a


def smoothstep(lo, hi, x):
    t = np.clip((x - lo) / (hi - lo), 0.0, 1.0)
    return t * t * (3 - 2 * t)


def contour(h, slope_px, interval, offset, width):
    """Line coverage 0..1 where h crosses offset + k * interval, a constant `width` pixels wide:
    the height's distance to the nearest level over its gradient is the distance in pixels."""
    d = np.abs((h - offset + interval / 2) % interval - interval / 2)
    return np.clip(width / 2 + 0.5 - d / np.maximum(slope_px, 1e-3), 0, 1)


def strokes(img, rng, steep, gx, gz, spacing, length, width, rgb):
    """Short ink strokes down the slope from jittered points where `steep` holds."""
    draw = ImageDraw.Draw(img)
    size = steep.shape[0]
    col = tuple(int(c * 255) for c in rgb)
    for y in np.arange(spacing / 2, size, spacing):
        for x in np.arange(spacing / 2, size, spacing):
            px = int(x + (rng.random() - 0.5) * spacing * 0.6)
            py = int(y + (rng.random() - 0.5) * spacing * 0.6)
            if not (0 <= px < size and 0 <= py < size and steep[py, px]):
                continue
            dx, dz = -gx[py, px], -gz[py, px]
            norm = np.hypot(dx, dz)
            if norm < 1e-6:
                continue
            draw.line((px, py, px + dx / norm * length, py + dz / norm * length), fill=col, width=width)


def render(h, g, extent, out_px, style, palette, seed=0):
    """A map image of heights `h` (samples over `extent` metres) and ground quads `g`."""
    s = STYLES[style]
    rng = np.random.default_rng(seed)
    size = out_px * SUPER
    m_px = extent / size
    n, q = h.shape[0], g.shape[0]
    hs = resize(h, size, (0.5, 0.5, n - 0.5, n - 0.5), Image.BICUBIC)
    gz, gx = np.gradient(hs)
    slope = np.hypot(gx, gz) / m_px

    # Flat tints: each ground type's mask scaled up and rounded off, then the strongest wins.
    masks = np.stack([blur(resize((g == k).astype(float), size, (0, 0, q, q), Image.BILINEAR), size / q * 0.6)
                      for k in range(4)])
    cls = masks.argmax(0)
    tint = np.array(s["paper"]) * (1 - s["tint_mix"]) + tints(palette) * s["tint_mix"]
    col = tint[cls]

    # Washes: basin scrub is the arroyo floor (desert_tiles.ground marks wash as scrub), but a
    # 64 m quad passes its wash threshold mostly where a seam pins the arroyo, so the channel
    # itself is read off the heights: a trough below its surroundings, away from cliff feet
    # (also concave) and off the mesas.
    wash_q = ((g == 1) & (resize(h, q, (0.5, 0.5, n - 0.5, n - 0.5), Image.BILINEAR) < MESA_TOP)).astype(float)
    wash = smoothstep(0.35, 0.6, blur(resize(wash_q, size, (0, 0, q, q), Image.BILINEAR), size / q * 0.5))
    # A 45 m half-width trough stands out against a 50 m blur; the basin's 400 m swells and the
    # broad concave feet of mesas do not.
    near_cliff = blur((slope > 0.45).astype(float), 130 / m_px) > 0.01
    trough = smoothstep(-2.0, -3.5, hs - blur(hs, 50 / m_px))
    # The 32 m samples bead a meandering channel; a blur and a low threshold join the beads.
    channel = smoothstep(0.12, 0.3, blur(trough * (hs < MESA_TOP) * ~near_cliff, 25 / m_px))

    # Hill shading, light from the north-west, heights exaggerated so the basin's few metres show.
    e = s["exag"] / m_px
    nx, nz = -gx * e, -gz * e
    lit = (nx * -0.5 + nz * -0.5 + 0.7071) / np.sqrt(nx * nx + nz * nz + 1) / 0.7071
    col = col * np.clip(1 + s["shade"] * (lit - 1), 0.35, 1.25)[..., None]

    if style == "a":
        dots = rng.random((size, size)) < 0.08
        area = np.maximum(wash, smoothstep(0.1, 0.5, blur(channel, 25 / m_px))) * 0.3
        col = col * (1 - area[..., None]) + WASH_RGB * area[..., None]
        col = np.where((dots & (area > 0.15))[..., None], WASH_RGB * 0.8, col)
        cov = contour(hs, slope * m_px, s["contour"], s["offset"], 0.8 * SUPER)
        cov = np.maximum(cov, contour(hs, slope * m_px, s["index"], s["offset"], 1.6 * SUPER))
        line = channel > 0.5
        col = np.where(line[..., None], WASH_RGB * 0.75, col)
    else:
        dotted = (np.indices((size, size)).sum(0) // (3 * SUPER)) % 2 == 0
        line = (channel > 0.45) & dotted
        col = np.where(line[..., None], WASH_RGB * 0.8, col)
        cov = 0.7 * contour(hs, slope * m_px, s["contour"], s["offset"], 0.8 * SUPER)
    # Contours give way to the cliff symbol where they would pack into a solid band.
    # A near-flat stretch sitting on a level would draw a blob, not a line.
    cov = cov * (1 - smoothstep(0.45, CLIFF_SLOPE, slope)) * smoothstep(0.002, 0.008, slope)
    col = col * (1 - cov[..., None]) + np.array(s["contour_rgb"]) * cov[..., None]

    # Paper grain: a faint blotchy tone and fibre speckle over everything.
    grain = 1 + 0.035 * (blur(rng.standard_normal((size, size)), 6 * SUPER) * 6) + 0.02 * rng.standard_normal((size, size))
    col = np.clip(col * grain[..., None], 0, 1)
    img = Image.fromarray((col * 255).astype(np.uint8), "RGB")

    steep = slope > CLIFF_SLOPE
    if s["cliffs"] == "hachure":
        strokes(img, rng, steep, gx, gz, 2.5 * SUPER, 3.0 * SUPER, 1, HACHURE)
    else:
        # The cliff's top edge is where the face is convex: higher than its surroundings.
        rim = steep & (hs - blur(hs, 60 / m_px) > 3.0)
        dark = Image.fromarray((rim * 255).astype(np.uint8), "L")
        img.paste(Image.new("RGB", img.size, tuple(int(c * 255) for c in INK)), mask=dark)
        strokes(img, rng, rim, gx, gz, 3.5 * SUPER, 2.5 * SUPER, max(1, SUPER // 2 + 1), INK)
    return img.resize((out_px, out_px), Image.LANCZOS)


def font(size):
    return ImageFont.load_default(size=size)


def frame(map_img, style, extent):
    """A margin with a neat line, a scale bar and, in the briefing style, a lettered 1 km grid."""
    s = STYLES[style]
    px = map_img.size[0]
    margin = 36
    paper = tuple(int(c * 255) for c in s["paper"])
    ink = tuple(int(c * 255) for c in INK)
    out = Image.new("RGB", (px + 2 * margin, px + 2 * margin + 28), paper)
    out.paste(map_img, (margin, margin))
    draw = ImageDraw.Draw(out)
    cell = px / GRID
    if s["grid"]:
        faint = tuple((a + b) // 2 for a, b in zip(ink, paper))
        for k in range(GRID + 1):
            p = margin + round(k * cell)
            draw.line((p, margin, p, margin + px), fill=faint, width=1)
            draw.line((margin, p, margin + px, p), fill=faint, width=1)
        f = font(14)
        for k in range(GRID):
            c = margin + (k + 0.5) * cell
            draw.text((c, margin / 2), chr(ord("A") + k), fill=ink, font=f, anchor="mm")
            draw.text((margin / 2, c), str(k + 1), fill=ink, font=f, anchor="mm")
    draw.rectangle((margin - 1, margin - 1, margin + px, margin + px), outline=ink, width=2)
    km = px / (extent / 1000)
    y = margin + px + 18
    for k in range(4):
        draw.rectangle((margin + k * km, y, margin + (k + 1) * km, y + 6), fill=ink if k % 2 == 0 else paper, outline=ink)
    f = font(13)
    for k in (0, 2, 4):
        draw.text((margin + k * km, y + 16), f"{k} km", fill=ink, font=f, anchor="mm")
    draw.text((margin + px, y + 6), "Generated desert, filled by desert_map.py (not the game's seed-N world)",
              fill=ink, font=f, anchor="rm")
    return out


def contact(tiles, style, palette):
    cols = 5
    rows = (len(tiles) + cols - 1) // cols
    pad, label = 12, 22
    paper = tuple(int(c * 255) for c in STYLES[style]["paper"])
    ink = tuple(int(c * 255) for c in INK)
    sheet = Image.new("RGB", (cols * (TILE_PX + pad) + pad, rows * (TILE_PX + pad + label) + pad), paper)
    draw = ImageDraw.Draw(sheet)
    f = font(13)
    for k, t in enumerate(tiles):
        x = pad + (k % cols) * (TILE_PX + pad)
        y = pad + (k // cols) * (TILE_PX + pad + label)
        sheet.paste(render(t["h"], t["g"], 1024.0, TILE_PX, style, palette, seed=k), (x, y))
        draw.rectangle((x - 1, y - 1, x + TILE_PX, y + TILE_PX), outline=ink)
        draw.text((x + TILE_PX / 2, y + TILE_PX + label / 2 + 1), f"{t['name']}  {' '.join(t['edges'])}",
                  fill=ink, font=f, anchor="mm")
    return sheet


def main():
    seed = int(sys.argv[1]) if len(sys.argv) > 1 else 1
    out_dir = sys.argv[2] if len(sys.argv) > 2 else os.path.join(HERE, "..", "..", "..", ".scratch", "desert_map")
    os.makedirs(out_dir, exist_ok=True)
    palette = load_palettes()
    tiles = load_tiles()
    grid = fill(tiles, np.random.default_rng(seed))
    h, g = assemble(tiles, grid)
    extent = GRID * 1024.0
    for style in STYLES:
        contact(tiles, style, palette).save(os.path.join(out_dir, f"contact_{style}.png"))
        frame(render(h, g, extent, MAP_PX, style, palette, seed), style, extent).save(
            os.path.join(out_dir, f"map_{style}.png"))
    print(f"seed {seed}: {len(tiles)} tiles, map {h.shape[0]} samples, written to {os.path.abspath(out_dir)}")


if __name__ == "__main__":
    main()
