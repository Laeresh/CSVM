"""Lays out the farm-town model cells (CSVM/data/generated_models/farm_town_render.py) for the C5 verdict.

montage.png: every model in a row, intact | derelict | wreck | derelict wreck (the wreck on the derelict twins), two blocks side by side, then the
fly-through barn end on with its gauge, the farmstead group and the town row. montage-ref.png:
the farmstead group and the town row beside the brief's farmstead-03, elevator-02 and town-01.

    python analysis/plains-models/montage.py <cells dir> <out dir> <brief pictures dir>
"""

import os
import sys

from PIL import Image, ImageDraw, ImageFont

ROWS = [("house", "Farmhouse"), ("barn", "Gambrel barn"), ("windmill", "Windmill"), ("grain_bin", "Grain bin"),
        ("big_barn", "Fly-through barn"), ("elevator_timber", "Timber elevator"), ("elevator_concrete", "Concrete elevator"),
        ("store_a", "Store A"), ("store_b", "Store B"), ("store_c", "Store C"), ("town_house_a", "Town house A"),
        ("town_house_b", "Town house B"), ("tent_wall", "Wall tent"), ("tent_bell", "Bell tent"), ("crate", "Crate"),
        ("crate_stack", "Crate stack")]
CW, CH, LW, HEAD = 300, 225, 150, 40


def font(size):
    for f in ("arial.ttf", "DejaVuSans.ttf"):
        try:
            return ImageFont.truetype(f, size)
        except OSError:
            pass
    return ImageFont.load_default()


def cell(path, w=CW, h=CH):
    if not os.path.exists(path):
        im = Image.new("RGB", (w, h), (235, 235, 235))
        ImageDraw.Draw(im).text((w // 2 - 40, h // 2 - 8), "no variant", fill=(140, 140, 140), font=font(16))
        return im
    im = Image.open(path).convert("RGB")
    im.thumbnail((w, h))
    return im


def main(cells, out, pics):
    half = (len(ROWS) + 1) // 2
    bw = LW + 4 * CW
    big_h = 2 * CH
    W, H = 2 * bw + 20, HEAD + half * CH + big_h + HEAD
    m = Image.new("RGB", (W, H), (250, 250, 248))
    d = ImageDraw.Draw(m)
    f, fb = font(18), font(20)
    for b in range(2):
        x0 = b * (bw + 20)
        for c, name in enumerate(("intact", "derelict", "wreck", "derelict wreck")):
            d.text((x0 + LW + c * CW + CW // 2 - 45, 10), name, fill=(0, 0, 0), font=fb)
        for r, (stem, label) in enumerate(ROWS[b * half:(b + 1) * half]):
            y = HEAD + r * CH
            d.text((x0 + 8, y + CH // 2 - 10), label, fill=(0, 0, 0), font=f)
            for c, v in enumerate(("intact", "derelict", "wreck", "derelict_wreck")):
                m.paste(cell(os.path.join(cells, "%s__%s.png" % (stem, v))), (x0 + LW + c * CW, y))
    y = HEAD + half * CH
    shots = [("big_barn__endon.png", "Fly-through barn end on, a Brigand-sized gauge (12.6 m span) in the 24 x 12 m passage"),
             ("group_farmstead.png", "Farmstead group"), ("group_town.png", "Town row")]
    sw = W // 3
    for i, (fname, label) in enumerate(shots):
        m.paste(cell(os.path.join(cells, fname), sw - 10, big_h - 40), (i * sw + 5, y + 30))
        d.text((i * sw + 8, y + 6), label, fill=(0, 0, 0), font=font(15))
    m.save(os.path.join(out, "montage.png"))

    pairs = [("group_farmstead.png", "Farmstead group (generated)"), ("farmstead-03.jpg", "farmstead-03 (brief)"),
             ("big_barn__gauge.png", "Fly-through barn with the gauge"),
             ("group_town.png", "Town row (generated)"), ("elevator-02.jpg", "elevator-02 (brief)"), ("town-01.jpg", "town-01 (brief)")]
    rw, rh = 640, 480
    r = Image.new("RGB", (3 * rw + 40, 2 * (rh + 40)), (250, 250, 248))
    dr = ImageDraw.Draw(r)
    for i, (fname, label) in enumerate(pairs):
        src = os.path.join(pics if fname.endswith(".jpg") else cells, fname)
        x, y = (i % 3) * (rw + 20), (i // 3) * (rh + 40)
        r.paste(cell(src, rw, rh), (x, y + 30))
        dr.text((x + 4, y + 6), label, fill=(0, 0, 0), font=f)
    r.save(os.path.join(out, "montage-ref.png"))


if __name__ == "__main__":
    os.makedirs(sys.argv[2], exist_ok=True)
    main(*sys.argv[1:4])
