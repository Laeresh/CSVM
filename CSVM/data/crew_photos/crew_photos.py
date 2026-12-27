"""Makes the crew photos' candidates from prompts.txt with a local image model, for a person to pick from.
The people are invented: no photo shows a real person or a character of the original game.

    python crew_photos.py <tool folder> [--count 4] [--picks picks.json] [stem ...]

With no stem it runs the whole list, and it carries on where it stopped: a stem that has its candidates is skipped.
Delete a stem's folder to make it again. Candidates and one contact sheet per group go to .scratch/crew-photos.
--picks holds a candidate's number by stem, as {"pilot_man_01": 2}, and writes those as the game's <stem>.jpg.bin here.
career_crew_files.json lists the stems the game draws from.

The tool folder, tools/crew-photos in the main checkout (git-ignored), holds stable-diffusion.cpp (sd/sd-cli.exe), its CUDA libraries (cuda/) and models/:
  z_image_turbo-Q8_0.gguf   leejet/Z-Image-Turbo-GGUF, Apache 2.0
  Qwen3-4B-Q8_0.gguf        Qwen/Qwen3-4B-GGUF, Apache 2.0
  ae.safetensors            Comfy-Org/z_image_turbo, split_files/vae, Apache 2.0

It fills the graphics card, so it holds between portraits while the game or a test run is on this PC (Windows only).
"""

import argparse
import json
import os
import pathlib
import subprocess
import time
import zlib

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageOps

HERE = pathlib.Path(__file__).resolve().parent
OUT = HERE.parents[2] / ".scratch" / "crew-photos"
WIDE, HIGH = 800, 960
FINAL = (384, 464)
SHOWN = (298, 360)
BOX = (96, 116)
PAD = 8
EDGE = 14


def prompts():
    """The full prompt per stem: the person, the setting its line names, then the shared style."""
    lines = [line.strip() for line in (HERE / "prompts.txt").read_text(encoding="utf-8").splitlines()]
    entries = dict(line.split(": ", 1) for line in lines if line and not line.startswith("#"))
    portraits = {tuple(key.split()): person for key, person in entries.items() if " " in key}
    return {stem: f"{person} {entries[setting]} {entries['style']}" for (stem, setting), person in portraits.items()}


def candidates(stem):
    return sorted((OUT / stem).glob("*.png"))


def worn(grey, name):
    """An old print: a little soft, with grain, a few scratches and specks, and the white paper round it."""
    rng = np.random.default_rng(zlib.crc32(name.encode()))
    wide, high = FINAL
    marks = Image.new("L", FINAL)
    draw = ImageDraw.Draw(marks)
    for _ in range(rng.integers(2, 5)):
        x, y = rng.uniform(0, wide), rng.uniform(0, high)
        angle, bend, step = rng.uniform(0, 2 * np.pi), rng.uniform(-0.015, 0.015), rng.uniform(3, 14)
        path = [(x, y)]
        for _ in range(12):
            x, y, angle = x + step * np.cos(angle), y + step * np.sin(angle), angle + bend + rng.normal(0, 0.03)
            path.append((x, y))
        draw.line(path, fill=int(rng.integers(35, 110)))
    for x, y in rng.uniform((0, 0), FINAL, (18, 2)):
        draw.ellipse((x, y, x + 1.5, y + 1.5), fill=int(rng.integers(60, 150)))
    print_ = np.asarray(grey.filter(ImageFilter.GaussianBlur(0.8)), float) + rng.normal(0, 6, (high, wide))
    print_ += np.asarray(marks.filter(ImageFilter.GaussianBlur(0.4)), float)
    across, down = np.arange(wide), np.arange(high)
    inside = np.minimum(np.minimum(across, across[::-1])[None, :], np.minimum(down, down[::-1])[:, None])
    paper = np.clip((EDGE + 5 - inside) / 5, 0, 1)
    print_ = print_ * (1 - paper) + (242 + rng.normal(0, 2, (high, wide))) * paper
    return Image.fromarray(np.clip(print_, 0, 255).astype(np.uint8))


def toned(file):
    """The picture as the game shows it: the final size in the brown of the original's briefing portraits."""
    with Image.open(file) as picture:
        grey = ImageOps.autocontrast(ImageOps.fit(picture.convert("L"), FINAL, Image.LANCZOS), cutoff=1)
    return ImageOps.colorize(worn(grey, file.stem), black="#100a08", mid="#8c7963", white="#faf8f0")


def hold():
    """Waits while the game or a test run is on this PC, since either would disturb the other."""
    while any(name in subprocess.run(["tasklist"], capture_output=True, text=True).stdout
              for name in ("Godot", "testhost", "CSVM")):
        time.sleep(60)


def make(tool, stem, prompt, count):
    folder = OUT / stem
    folder.mkdir(parents=True, exist_ok=True)
    models = tool / "models"
    # The seed comes from the stem, so a longer prompt list leaves the other portraits as they were.
    subprocess.run(
        [tool / "sd" / "sd-cli.exe",
         "--diffusion-model", models / "z_image_turbo-Q8_0.gguf",
         "--llm", models / "Qwen3-4B-Q8_0.gguf",
         "--vae", models / "ae.safetensors",
         "--cfg-scale", "1.0", "--steps", "8", "--offload-to-cpu",
         "-W", str(WIDE), "-H", str(HIGH), "-b", str(count),
         "-s", str(zlib.crc32(stem.encode()) % 2**31),
         "-p", prompt, "-o", folder / f"{stem}.png"],
        env={**os.environ, "PATH": f"{tool / 'cuda'}{os.pathsep}{os.environ['PATH']}"},
        check=True)


def sheet(group, stems):
    """One row per portrait: each candidate large, and beside it at the size of the box on the page."""
    rows = [(stem, candidates(stem)) for stem in stems]
    cell = (SHOWN[0] + BOX[0] + 2 * PAD, SHOWN[1] + 24)
    page = Image.new("RGB", (cell[0] * max(len(files) for _, files in rows), cell[1] * len(rows)), "#d8ccb0")
    draw = ImageDraw.Draw(page)
    for row, (stem, files) in enumerate(rows):
        for column, file in enumerate(files):
            x, y = column * cell[0], row * cell[1]
            draw.text((x + 2, y + 6), f"{stem}  {column + 1}", fill="black")
            picture = toned(file)
            page.paste(picture.resize(SHOWN, Image.LANCZOS), (x, y + 24))
            page.paste(picture.resize(BOX, Image.LANCZOS), (x + SHOWN[0] + PAD, y + 24))
    page.save(OUT / f"sheet_{group}.jpg", quality=90)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("tool", type=pathlib.Path)
    parser.add_argument("stems", nargs="*")
    parser.add_argument("--count", type=int, default=4)
    parser.add_argument("--picks", type=pathlib.Path)
    args = parser.parse_args()
    every = prompts()
    unknown = [stem for stem in args.stems if stem not in every]
    if unknown:
        parser.error(f"not in prompts.txt: {', '.join(unknown)}")
    for stem in args.stems or every:
        if len(candidates(stem)) < args.count:
            hold()
            make(args.tool.resolve(), stem, every[stem], args.count)
    groups = {}
    for stem in every:
        if candidates(stem):
            groups.setdefault(stem.rsplit("_", 1)[0], []).append(stem)
    for group, stems in groups.items():
        sheet(group, stems)
    if args.picks:
        for stem, number in json.loads(args.picks.read_text(encoding="utf-8")).items():
            toned(candidates(stem)[number - 1]).save(HERE / f"{stem}.jpg.bin", format="JPEG", quality=88)


if __name__ == "__main__":
    main()
