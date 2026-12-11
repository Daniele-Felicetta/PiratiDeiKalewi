#!/usr/bin/env python
"""Paints the stained glass of Pirati dei Kalewi (python -I paint_glass.py [--preview DIR]).

The lancet windows keep their leaded diamonds and colours; the three medallions of each one (two quatrefoils and an eye)
become a ship's wheel, a skull over crossed bones and a ship under sail. It reads the Unity windows
(godot/DesertPrototype/assets/Textures/Hotel/vetrata0..3.png) and writes godot/DesertPrototype/PirateArt/Vetrate/vetrata0..3.bytes
(PNG). Needs numpy and Pillow.
"""
import argparse
import math
import os

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
SOURCE = os.path.normpath(os.path.join(HERE, "..", "..", "godot", "DesertPrototype", "assets", "Textures", "Hotel"))
OUT = os.path.normpath(os.path.join(HERE, "..", "..", "godot", "DesertPrototype", "PirateArt", "Vetrate"))
CENTRES = ((256, 468), (256, 813), (256, 1090))
RADIUS = 105                       # the glass inside the medallion's ring
SS = 4
LEAD = (16, 16, 20)
PANE = 2 * RADIUS


class Disc:
    """One medallion drawn at SS times its size, in coordinates of -1..1 round its centre."""

    def __init__(self):
        self.size = PANE * SS
        self.mask = []                      # (shape mask, colour) of every pane, in order
        self.lead = Image.new("L", (self.size, self.size), 0)

    def p(self, x, y):
        return ((x + 1) * 0.5 * self.size, (y + 1) * 0.5 * self.size)

    def pane(self, points, colour, lead=0.055):
        mask = Image.new("L", (self.size, self.size), 0)
        pts = [self.p(x, y) for x, y in points]
        ImageDraw.Draw(mask).polygon(pts, fill=255)
        self.mask.append((mask, colour))
        edge = ImageDraw.Draw(self.lead)
        # a new pane covers the lead of what is under it
        edge.polygon(pts, fill=0)
        edge.line(pts + pts[:2], fill=255, width=int(lead * self.size / 2), joint="curve")

    def circle(self, x, y, r, colour, lead=0.055, ry=None):
        self.pane([(x + r * math.cos(a), y + (ry or r) * math.sin(a)) for a in np.linspace(0, math.tau, 72, endpoint=False)], colour, lead)

    def bar(self, x0, y0, x1, y1, width, colour, lead=0.05):
        length = math.hypot(x1 - x0, y1 - y0)
        nx, ny = -(y1 - y0) / length * width / 2, (x1 - x0) / length * width / 2
        self.pane([(x0 + nx, y0 + ny), (x1 + nx, y1 + ny), (x1 - nx, y1 - ny), (x0 - nx, y0 - ny)], colour, lead)


def wheel(d):
    wood, brass = (150, 92, 44), (214, 170, 76)
    for k in range(6):
        a = math.radians(-90 + k * 60)
        d.bar(0, 0, 0.86 * math.cos(a), 0.86 * math.sin(a), 0.12, wood)
        d.circle(0.86 * math.cos(a), 0.86 * math.sin(a), 0.085, wood)
    ring = [(0.66 * math.cos(a), 0.66 * math.sin(a)) for a in np.linspace(0, math.tau, 13)]
    for a, b in zip(ring, ring[1:]):
        d.bar(a[0] * 1.02, a[1] * 1.02, b[0] * 1.02, b[1] * 1.02, 0.17, brass)
    d.circle(0, 0, 0.22, brass)
    d.circle(0, 0, 0.09, wood)


def skull(d):
    bone, shade = (226, 218, 190), (40, 30, 34)
    for sx in (-1, 1):
        d.bar(-sx * 0.66, 0.66, sx * 0.66, -0.12, 0.17, bone)
        for ex, ey in ((-sx * 0.66, 0.66), (sx * 0.66, -0.12)):
            d.circle(ex - 0.07, ey, 0.11, bone)
            d.circle(ex + 0.07, ey, 0.11, bone)
    d.pane([(-0.30, 0.10), (0.30, 0.10), (0.22, 0.52), (-0.22, 0.52)], bone)
    d.circle(0, -0.18, 0.47, bone, ry=0.44)
    for sx in (-1, 1):
        d.circle(sx * 0.19, -0.13, 0.135, shade, ry=0.12)
    d.pane([(0.0, 0.02), (0.08, 0.17), (-0.08, 0.17)], shade, 0.03)
    for x in (-0.11, 0.0, 0.11):
        d.bar(x, 0.30, x, 0.50, 0.025, shade, 0.01)


def ship(d):
    hull, sail, sea, flag = (132, 78, 38), (228, 220, 196), (46, 104, 128), (170, 46, 36)
    d.pane([(-0.95, 0.46), (-0.62, 0.36), (-0.30, 0.50), (0.02, 0.38), (0.36, 0.50), (0.66, 0.36), (0.95, 0.46),
            (0.78, 0.74), (0.40, 0.90), (-0.40, 0.90), (-0.78, 0.74)], sea)
    for x, top, bottom in ((-0.34, -0.50, 0.20), (0.16, -0.72, 0.20)):
        d.bar(x, top, x, 0.34, 0.06, hull)
        d.pane([(x - 0.24, top + 0.10), (x + 0.24, top + 0.10), (x + 0.36, (top + bottom) / 2 + 0.06), (x + 0.30, bottom),
                (x, bottom - 0.08), (x - 0.30, bottom), (x - 0.18, (top + bottom) / 2 + 0.06)], sail)
    d.pane([(0.16, -0.86), (0.50, -0.80), (0.38, -0.73), (0.50, -0.65), (0.16, -0.70)], flag)
    d.pane([(-0.78, 0.22), (-0.50, 0.30), (0.40, 0.30), (0.64, 0.14), (0.86, 0.16), (0.52, 0.56), (-0.54, 0.56)], hull)
    d.pane([(-0.80, 0.56), (-0.52, 0.46), (-0.22, 0.60), (0.08, 0.48), (0.40, 0.60), (0.70, 0.48), (0.80, 0.56),
            (0.52, 0.72), (-0.52, 0.72)], sea)


def mottle(rng, size, scale):
    small = rng.standard_normal((size // scale + 3, size // scale + 3)).astype(np.float32)
    return np.asarray(Image.fromarray(small).resize((size, size), Image.BICUBIC), np.float32)


def paint(source, draw, rng):
    """The medallion's glass with the new picture leaded into it."""
    d = Disc()
    draw(d)
    n = d.size
    glass = np.asarray(source, np.float32)
    h, w = glass.shape[:2]
    yy, xx = np.mgrid[0:h, 0:w]
    rim = (np.abs(np.hypot(xx - w / 2, yy - h / 2) - 0.86 * RADIUS) < 8)
    ground = np.median(glass[rim], axis=0)
    col = np.empty((n, n, 3), np.float32)
    col[:] = ground
    for mask, colour in d.mask:
        m = (np.asarray(mask, np.float32) / 255.0)[..., None]
        col = col * (1 - m) + np.array(colour, np.float32) * m
    # old glass: uneven in thickness and colour, with a few bubbles
    shade = 1.0 + mottle(rng, n, 96)[..., None] * 0.10 + mottle(rng, n, 28)[..., None] * 0.06 + mottle(rng, n, 6)[..., None] * 0.025
    col *= shade
    lead = (np.asarray(d.lead.filter(ImageFilter.GaussianBlur(1.2)), np.float32) / 255.0)[..., None]
    col = col * (1 - lead) + np.array(LEAD, np.float32) * lead
    return Image.fromarray(np.clip(col, 0, 255).astype(np.uint8)).resize((PANE, PANE), Image.LANCZOS)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--preview", default="", help="folder for a sheet of the four windows")
    args = ap.parse_args()
    os.makedirs(OUT, exist_ok=True)
    round_ = Image.new("L", (PANE * SS, PANE * SS), 0)
    ImageDraw.Draw(round_).ellipse((0, 0, PANE * SS - 1, PANE * SS - 1), fill=255)
    round_ = round_.resize((PANE, PANE), Image.LANCZOS)
    sheet = Image.new("RGB", (4 * 522, 1280), (255, 255, 255))
    for k in range(4):
        rng = np.random.default_rng(300 + k)
        window = Image.open(os.path.join(SOURCE, "vetrata%d.png" % k)).convert("RGB")
        for (cx, cy), draw in zip(CENTRES, (wheel, skull, ship)):
            box = (cx - RADIUS, cy - RADIUS, cx + RADIUS, cy + RADIUS)
            window.paste(paint(window.crop(box), draw, rng), box, round_)
        path = os.path.join(OUT, "vetrata%d.bytes" % k)
        window.save(path, format="PNG", optimize=True)
        print("vetrata%d: %.2f MB" % (k, os.path.getsize(path) / 1e6))
        sheet.paste(window, (k * 522, 0))
    if args.preview:
        os.makedirs(args.preview, exist_ok=True)
        sheet.resize((sheet.width // 2, sheet.height // 2), Image.LANCZOS).save(os.path.join(args.preview, "pirate_glass.png"))


if __name__ == "__main__":
    main()
