#!/usr/bin/env python3
"""Render Luciferium Overhaul's own UI icons into Common/Textures/UI/LO/... and a contact sheet (tools/art/out).

  uv run --with resvg-py --with pillow --with numpy python3 tools/art/build.py

House style and primitives come from Hearth & Harbor (hhart, read-only import). All icons 128 px, flat, one light and
one shadow line per shape, warm near-black outline, readable at 32-64 px. Luciferium motifs: the red pill, mechanite
hexagons, gold mechanite dots.
"""
import io, math, sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(Path(__file__).resolve().parents[3] / "HearthHarbor" / "tools" / "art"))  # the hhart pipeline next to this repo
import resvg_py
from PIL import Image, ImageDraw
from hhart.style import Canvas, P, OUT, light, dark, f2
from hhart.parts import shield_pts, spark

ROOT = HERE.parents[1]
TEX = ROOT / "Common" / "Textures"
OUT_DIR = HERE / "out"

PILL = "#c8302c"       # luciferium red
PILL_L = "#e8574d"
GOLD = P["gold"]
REG = []


def icon(path):
    def deco(fn):
        REG.append((path, fn))
        return fn
    return deco


def render(c, px=128):
    b = resvg_py.svg_to_bytes(svg_string=c.svg(), width=px, height=px)
    return Image.open(io.BytesIO(bytes(b))).convert("RGBA")


# ------------------------------------------------------------------ shared parts
def disc(c, col, r=58):
    c.circle(64, 64, r, col, sw=4)
    c.circle(64, 64, r - 8, dark(col, .18), sw=0, hl=False, sh=False)


def tline(c, pts, w, col):
    c.pline(pts, OUT, w + 5)
    c.pline(pts, col, w)


def pill(c, cx, cy, r, col=PILL):
    """the luciferium pill: a round red tablet with a groove and a highlight"""
    c.circle(cx, cy, r, col, sw=3.8, lt=.28)
    c.line(cx - r * .62, cy + r * .1, cx + r * .62, cy - r * .1, dark(col, .35), w=max(2.2, r * .14))
    c.circle(cx - r * .38, cy - r * .42, r * .16, light(col, .55), sw=0, hl=False, sh=False)


def hexagon(c, cx, cy, r, col, sw=3.2, rot=0):
    pts = [(cx + r * math.cos(math.radians(60 * i + rot)), cy + r * math.sin(math.radians(60 * i + rot))) for i in range(6)]
    c.poly(pts, col, sw=sw, hl=False)


def mechanites(c, pts, r=4.2, col=GOLD):
    for x, y in pts:
        c.circle(x, y, r, col, sw=2.2, hl=False, sh=False)


# ------------------------------------------------------------------ genes
@icon("UI/LO/Genes/LuciferiumDependency")
def g_dependency():
    """red pill on a chain that runs out of the frame: you will need another one"""
    c = Canvas(1, 1)
    disc(c, P["red_d"])
    for i, (x, y) in enumerate(((30, 30), (44, 44))):
        c.ellipse(x, y, 13, 8, P["steel"], sw=3.4)
        c.ellipse(x, y, 6, 2.6, dark(P["red_d"], .1), sw=0, hl=False, sh=False)
    c.ellipse(57, 57, 8, 13, P["steel"], sw=3.4)
    c.ellipse(57, 57, 2.6, 6, dark(P["red_d"], .1), sw=0, hl=False, sh=False)
    pill(c, 78, 78, 26)
    return c


@icon("UI/LO/Genes/LuciferiumImpervious")
def g_impervious():
    """a shield the pill bounces off; the pill leaves a fading trail"""
    c = Canvas(1, 1)
    disc(c, P["navy"])
    c.poly(shield_pts(30, 22, 68, 84), P["steel"], sw=4)
    c.poly(shield_pts(40, 32, 48, 62), light(P["steel"], .25), sw=0, hl=False)
    for i, (x, y, r) in enumerate(((98, 32, 4), (90, 40, 5.5), (80, 50, 7))):
        c.circle(x, y, r, light(PILL, .25 + .15 * (2 - i)), sw=2, hl=False, sh=False)
    pill(c, 64, 66, 17)
    return c


@icon("UI/LO/Genes/MechaniteHost")
def g_host():
    """a heart with gold mechanites living in it"""
    c = Canvas(1, 1)
    disc(c, P["teal"])
    c.path("M64 104 C30 80 18 62 24 44 C30 26 54 24 64 42 C74 24 98 26 104 44 C110 62 98 80 64 104 Z", PILL, sw=4.2)
    c.path("M40 40 C46 34 54 36 56 42", None, sw=0)
    c.pline([(36, 46), (42, 38), (52, 38)], light(PILL, .45), 4)
    mechanites(c, ((52, 58), (70, 54), (62, 72), (80, 68), (46, 72), (64, 88)), r=5)
    return c


@icon("UI/LO/Genes/MechaniteRegeneration")
def g_regen():
    """a hand half grown back: solid palm, ghost fingers in dashed outline, mechanites at the growth edge, a spark"""
    c = Canvas(1, 1)
    disc(c, P["green"])
    sk = "#e9c9a0"
    c.rect(44, 92, 40, 26, sk, r=8, sw=3.8)            # wrist
    c.rect(34, 62, 60, 40, sk, r=14, sw=4)             # palm
    c.poly([(36, 76), (22, 60), (30, 52), (44, 66)], sk, sw=3.6, hl=False)  # thumb
    for x, top in ((44, 26), (58, 18), (72, 20), (86, 30)):
        c.raw('<rect x="%s" y="%s" width="12" height="%s" rx="6" fill="%s" fill-opacity="0.45" stroke="%s" stroke-width="3" '
              'stroke-dasharray="6 5"/>' % (x - 6, top, 66 - top, light(sk, .4), OUT))
    mechanites(c, ((42, 62), (56, 60), (70, 60), (84, 62), (62, 50), (78, 48)), r=4.6)
    spark(c, 104, 28, 12)
    return c


@icon("UI/LO/Genes/StableMechanites")
def g_stable():
    """the pill held in a hexagon lattice by six gold mechanites"""
    c = Canvas(1, 1)
    disc(c, P["violet"])
    hexagon(c, 64, 64, 42, light(P["violet"], .35), sw=4, rot=30)
    hexagon(c, 64, 64, 31, dark(P["violet"], .15), sw=0, rot=30)
    pill(c, 64, 64, 20)
    mechanites(c, [(64 + 42 * math.cos(math.radians(60 * i + 30)), 64 + 42 * math.sin(math.radians(60 * i + 30))) for i in range(6)], r=6.5)
    return c


# ------------------------------------------------------------------ xenotype (white silhouette, the game tints it)
@icon("UI/LO/Xenotypes/Luciferian")
def x_luciferian():
    c = Canvas(1, 1)
    W = "#ffffff"
    c.raw('<circle cx="64" cy="54" r="25" fill="%s"/>' % W)
    c.raw('<path d="M22 120 Q24 84 64 84 Q104 84 106 120 Z" fill="%s"/>' % W)
    # two short horns curving outwards
    c.raw('<path d="M46 38 Q30 30 30 14 Q40 26 54 31 Z" fill="%s"/>' % W)
    c.raw('<path d="M82 38 Q98 30 98 14 Q88 26 74 31 Z" fill="%s"/>' % W)
    return c


# ------------------------------------------------------------------ issue
@icon("UI/LO/Issues/Luciferium")
def i_luciferium():
    """the pill on a small altar, with a halo: luciferium as a matter of faith"""
    c = Canvas(1, 1)
    for i in range(10):
        a = math.radians(i * 36 - 90)
        c.line(64 + math.cos(a) * 34, 52 + math.sin(a) * 34, 64 + math.cos(a) * 48, 52 + math.sin(a) * 48, GOLD, w=6)
        c.line(64 + math.cos(a) * 34, 52 + math.sin(a) * 34, 64 + math.cos(a) * 48, 52 + math.sin(a) * 48, OUT, w=1.2)
    c.rect(28, 84, 72, 16, P["stone"], r=4, sw=3.8)
    c.rect(38, 98, 52, 18, dark(P["stone"], .12), r=3, sw=3.6)
    pill(c, 64, 52, 26)
    return c


def main():
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    tiles = []
    for path, fn in REG:
        im = render(fn())
        dst = TEX / (path + ".png")
        dst.parent.mkdir(parents=True, exist_ok=True)
        im.save(dst, optimize=True)
        tiles.append((path, im))
        print("wrote", dst.relative_to(ROOT))
    # contact sheet: each icon at 128, 64 and 32 px on light and dark backgrounds
    cell = 128 + 64 + 32 + 40
    sheet = Image.new("RGBA", (cell * len(tiles), 2 * 150), (0, 0, 0, 0))
    for row, bg in enumerate(((236, 230, 214, 255), (42, 44, 48, 255))):
        ImageDraw.Draw(sheet).rectangle([0, row * 150, sheet.width, row * 150 + 150], fill=bg)
        for i, (path, im) in enumerate(tiles):
            x = i * cell + 8
            for s in (128, 64, 32):
                sheet.alpha_composite(im.resize((s, s), Image.LANCZOS), (x, row * 150 + 11 + (128 - s) // 2))
                x += s + 8
    sheet.save(OUT_DIR / "sheet.png")
    print("sheet", OUT_DIR / "sheet.png")


if __name__ == "__main__":
    main()
