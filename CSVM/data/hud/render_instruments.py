"""Writes the still parts of CSVM's own HUD instruments: the heading tape's housing, and the
horizon gauge's bezel and glass.

Remake art, not game data, drawn from shapes alone, because Godot's SVG rasteriser (ThorVG) reads
no filters and no <text>. Everything that moves, and every glyph, is drawn by HeadingTape.cs and
HorizonGauge.cs, which read the geometry constants below; keep them in step.

    python render_instruments.py   (writes beside itself)
"""
import math
import os

# The tape, in its own units: the card window's top centre is the origin.
W, H = 400.0, 50.0           # the card window
LIP = 11.0                   # housing above and below the window
SIDE = 25.0                  # housing beside the window, where the screws stand
TAB = 39.0                   # how far the counter tab hangs below the window
PAD = 2.0                    # room for the outline

# The gauge, centred on the origin.
BEZEL_R = 85.0
BALL_R = 70.0
CREAM = "#e3dfb4"
WINGS = "#f7f3dc"


def svg(x, y, w, h, body):
    return (f'<svg xmlns="http://www.w3.org/2000/svg" width="{w:g}" height="{h:g}" '
            f'viewBox="{x:g} {y:g} {w:g} {h:g}">\n' + "\n".join(body) + "\n</svg>")


def stops(*pairs):
    return "".join(f'<stop offset="{o}" stop-color="{c}"/>' for o, c in pairs)


def tape():
    body = [
        "<defs>",
        f'<linearGradient id="metal" x1="0" y1="0" x2="0" y2="1">'
        f'{stops((0, "#77746a"), (0.12, "#3b3a36"), (0.85, "#1b1b1a"), (1, "#050505"))}</linearGradient>',
        f'<linearGradient id="card" x1="0" y1="0" x2="0" y2="1">'
        f'{stops((0, "#0a0a08"), (0.5, "#33301c"), (1, "#0b0a06"))}</linearGradient>',
        "</defs>",
        f'<rect x="{-W / 2 - SIDE}" y="{-LIP}" width="{W + 2 * SIDE}" height="{H + 2 * LIP}" rx="13" '
        f'fill="url(#metal)" stroke="#000" stroke-width="2"/>',
        f'<path d="M-46 {H + LIP - 2} H46 L36 {H + TAB} H-36 Z" fill="#1b1b1a" stroke="#000" stroke-width="2"/>',
        f'<rect x="{-W / 2}" y="0" width="{W}" height="{H}" rx="5" fill="url(#card)"/>',
        f'<rect x="-29" y="{H + 6}" width="58" height="26" rx="2" fill="#000" stroke="#555"/>',
    ]
    for side in (-1, 1):
        x = side * (W / 2 + 12)
        body.append(f'<circle cx="{x}" cy="{H / 2}" r="6" fill="#8b877a" stroke="#000"/>')
        body.append(f'<path d="M{x - 4} {H / 2 - 3} L{x + 4} {H / 2 + 3}" stroke="#222" stroke-width="2"/>')
    return svg(-W / 2 - SIDE - PAD, -LIP - PAD, W + 2 * (SIDE + PAD), H + LIP + TAB + 2 * PAD, body)


def bezel():
    r = BEZEL_R + PAD
    return svg(-r, -r, 2 * r, 2 * r, [
        '<defs><linearGradient id="bezel" x1="0" y1="0" x2="1" y2="1">'
        f'{stops((0, "#4a4a46"), (0.35, "#141413"), (1, "#000"))}</linearGradient></defs>',
        f'<circle cx="0" cy="0" r="{BEZEL_R}" fill="url(#bezel)" stroke="#000" stroke-width="2"/>',
        f'<circle cx="0" cy="0" r="{BEZEL_R - 8}" fill="#0c0c0b"/>',
    ])


def glass():
    r = BALL_R + 4
    body = [
        '<defs><radialGradient id="shade" cx="0.5" cy="0.35" r="0.5">'
        '<stop offset="0.45" stop-color="#000" stop-opacity="0"/>'
        '<stop offset="1" stop-color="#000" stop-opacity="0.62"/></radialGradient></defs>',
        f'<circle cx="0" cy="0" r="{BALL_R}" fill="url(#shade)"/>',
        # Covers the ball's hard polygon edge.
        f'<circle cx="0" cy="0" r="{BALL_R + 1.5}" fill="none" stroke="#0c0c0b" stroke-width="4"/>',
    ]
    for bank in (-60, -45, -30, -20, -10, 0, 10, 20, 30, 45, 60):
        a = math.radians(bank - 90)
        inner = BALL_R - (9 if bank % 30 == 0 else 5)
        body.append(f'<path d="M{math.cos(a) * inner:.2f} {math.sin(a) * inner:.2f} '
                    f'L{math.cos(a) * BALL_R:.2f} {math.sin(a) * BALL_R:.2f}" stroke="{CREAM}" stroke-width="2.2"/>')
    for colour, width in (("#000", 7), (WINGS, 4)):
        body.append(f'<path d="M-46 0 H-18 L-10 7 M46 0 H18 L10 7" fill="none" stroke="{colour}" stroke-width="{width}"/>')
        body.append(f'<circle cx="0" cy="0" r="{width / 2 + 1}" fill="{colour}"/>')
    body.append(f'<ellipse cx="{-BALL_R * 0.3:g}" cy="{-BALL_R * 0.5:g}" rx="{BALL_R * 0.5:g}" ry="{BALL_R * 0.22:g}" '
                f'fill="#fff" opacity="0.07" transform="rotate(-25)"/>')
    return svg(-r, -r, 2 * r, 2 * r, body)


if __name__ == "__main__":
    here = os.path.dirname(os.path.abspath(__file__))
    for name, art in (("heading_tape.svg.bin", tape()), ("horizon_bezel.svg.bin", bezel()), ("horizon_glass.svg.bin", glass())):
        with open(os.path.join(here, name), "w", encoding="ascii", newline="\n") as f:
            f.write(art + "\n")
