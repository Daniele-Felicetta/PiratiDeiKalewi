#!/usr/bin/env python
"""Paints the pictures of the island-ship of Pirati dei Kalewi (python -I paint_ship.py [--preview DIR]).

It writes, into godot/DesertPrototype/PirateArt/Quadri/:
  galeone.bytes   a galleon under sail at sunset: the great painting behind the captain's table (PNG)
  carta.bytes     a navigation chart for the table: coasts, rhumb lines, a compass rose, a route (PNG)
Neither carries lettering. Needs numpy, opencv-python and Pillow.
"""
import argparse
import math
import os

import cv2
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.normpath(os.path.join(HERE, "..", "..", "godot", "DesertPrototype", "PirateArt", "Quadri"))
W, H, SS = 1024, 640, 2


def noise(rng, h, w, cell):
    """Smooth value noise in 0..1."""
    small = rng.random((h // cell + 2, w // cell + 2)).astype(np.float32)
    return cv2.resize(small, (w + 2 * cell, h + 2 * cell), interpolation=cv2.INTER_CUBIC)[cell:cell + h, cell:cell + w].clip(0, 1)


def poly(draw, points, fill, outline=None, width=1):
    pts = [(x * SS, y * SS) for x, y in points]
    draw.polygon(pts, fill=fill, outline=outline)
    if outline and width > 1:
        draw.line(pts + [pts[0]], fill=outline, width=width * SS)


def line(draw, a, b, fill, width=1):
    draw.line([(a[0] * SS, a[1] * SS), (b[0] * SS, b[1] * SS)], fill=fill, width=max(1, int(width * SS)))


def skull(draw, cx, cy, r, bone, hole):
    for sx in (-1, 1):
        line(draw, (cx - sx * r * 1.35, cy + r * 0.45), (cx + sx * r * 1.35, cy + r * 1.75), bone, r * 0.30)
    draw.ellipse([(cx - r) * SS, (cy - r) * SS, (cx + r) * SS, (cy + r * 0.8) * SS], fill=bone)
    draw.rectangle([(cx - r * 0.55) * SS, (cy + r * 0.45) * SS, (cx + r * 0.55) * SS, (cy + r * 1.1) * SS], fill=bone)
    for sx in (-1, 1):
        ex, ey = cx + sx * r * 0.42, cy + r * 0.02
        draw.ellipse([(ex - r * 0.27) * SS, (ey - r * 0.27) * SS, (ex + r * 0.27) * SS, (ey + r * 0.27) * SS], fill=hole)
    poly(draw, [(cx, cy + r * 0.28), (cx - r * 0.14, cy + r * 0.55), (cx + r * 0.14, cy + r * 0.55)], hole)
    for k in range(-2, 3):
        line(draw, (cx + k * r * 0.22, cy + r * 0.75), (cx + k * r * 0.22, cy + r * 1.1), hole, r * 0.07)


def sail(draw, x, y0, y1, half, bulge, base, shade):
    """A square sail hung from a yard at y0, its foot at y1, bellying towards the right."""
    n = 16
    left, right = [], []
    for i in range(n + 1):
        t = i / n
        y = y0 + (y1 - y0) * t
        b = bulge * math.sin(math.pi * min(1.0, t * 0.92))
        left.append((x - half * (1 + 0.04 * t) + b, y))
        right.append((x + half * (1 + 0.04 * t) + b, y))
    poly(draw, left + right[::-1], base)
    for i, k in enumerate((0.18, 0.42, 0.66, 0.9)):
        strip = [(lx + (rx - lx) * k, ly) for (lx, ly), (rx, ry) in zip(left, right)]
        for a, b in zip(strip, strip[1:]):
            line(draw, a, b, shade, 1.4)
    for a, b in zip(left, left[1:]):
        line(draw, a, b, shade, 3.0)
    line(draw, (x - half - 8, y0), (x + half + 8, y0), (58, 34, 18, 255), 5.5)


def painting():
    rng = np.random.default_rng(7)
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    horizon = H * 0.66
    t = np.clip(yy / horizon, 0, 1)[..., None]
    top, mid, low = np.array([28, 40, 74.0]), np.array([150, 82, 78.0]), np.array([246, 170, 88.0])
    sky = np.where(t < 0.55, top + (mid - top) * (t / 0.55), mid + (low - mid) * ((t - 0.55) / 0.45))
    sun = np.hypot(xx - W * 0.76, yy - horizon + 46)
    sky += np.exp(-(sun / 120.0) ** 2)[..., None] * np.array([80, 60, 20.0])
    sky[sun < 34] = (255, 222, 150)
    clouds = np.clip((noise(rng, H, W, 90) * 0.7 + noise(rng, H, W, 30) * 0.3 - 0.55) * 4.0, 0, 1)[..., None]
    clouds *= np.clip(1 - yy / horizon, 0, 1)[..., None] ** 0.4
    sky = sky * (1 - clouds * 0.65) + np.array([228, 150, 110.0]) * clouds * 0.65

    depth = np.clip((yy - horizon) / (H - horizon), 0, 1)[..., None]
    sea = np.array([96, 92, 96.0]) + (np.array([10, 34, 52.0]) - np.array([96, 92, 96.0])) * depth ** 0.55
    waves = noise(rng, H, W // 7, 6)
    waves = cv2.resize(waves, (W, H), interpolation=cv2.INTER_CUBIC)
    sea += ((waves - 0.5) * 70)[..., None] * (0.3 + depth)
    glint = np.exp(-((xx - W * 0.76) / (24 + 150 * depth[..., 0])) ** 2) * (waves > 0.58)
    sea += glint[..., None] * np.array([170, 120, 60.0]) * (1 - depth * 0.4)

    picture = np.where((yy < horizon)[..., None], sky, sea).clip(0, 255).astype(np.uint8)
    img = Image.fromarray(picture).resize((W * SS, H * SS), Image.BICUBIC).convert("RGBA")
    d = ImageDraw.Draw(img)

    wood, wood_hi, ink = (66, 36, 20, 255), (118, 70, 36, 255), (26, 14, 10, 255)
    cream, seam = (232, 214, 178, 255), (160, 128, 96, 255)
    # masts and sails, behind the hull
    masts = [(300, 96, 458, 78), (468, 52, 448, 104), (628, 120, 452, 70)]
    for x, tip, foot, half in masts:
        line(d, (x, tip), (x, foot), wood, 10)
        span = foot - tip
        sail(d, x, tip + span * 0.08, tip + span * 0.30, half * 0.62, 12, cream, seam)
        sail(d, x, tip + span * 0.36, tip + span * 0.62, half * 0.86, 18, cream, seam)
        sail(d, x, tip + span * 0.68, tip + span * 0.90, half, 24, cream, seam)
        for sx in (-1, 1):
            line(d, (x, tip + span * 0.1), (x + sx * half * 1.3, foot - 4), (40, 24, 16, 170), 1.4)
    skull(d, 492, 214, 17, (30, 18, 14, 255), cream)
    # the black flag at the main top
    poly(d, [(468, 22), (546, 30), (532, 50), (548, 66), (468, 60)], (18, 14, 14, 255))
    skull(d, 502, 36, 7.5, (236, 232, 220, 255), (18, 14, 14, 255))
    line(d, (468, 16), (468, 62), wood, 5)
    # bowsprit and jib
    line(d, (762, 438), (912, 348), wood, 8)
    poly(d, [(636, 160), (902, 350), (736, 392)], (216, 198, 164, 255), seam, 2)
    # hull: a high stern on the left, the beakhead on the right
    hull = [(178, 360), (262, 366), (268, 420), (356, 428), (690, 428), (700, 404), (780, 410), (812, 424),
            (766, 478), (700, 520), (300, 522), (232, 494), (196, 436)]
    poly(d, hull, wood, ink, 2)
    for y, c, w in ((444, wood_hi, 9), (470, (150, 34, 28, 255), 11), (492, wood_hi, 6)):
        line(d, (214, y - 6), (360, y + 4), c, w)
        line(d, (360, y + 4), (690, y + 4), c, w)
        line(d, (690, y + 4), (776, y - 12), c, w)
    for x in range(316, 700, 48):
        d.rectangle([x * SS, 462 * SS, (x + 18) * SS, 478 * SS], fill=(20, 10, 8, 255), outline=(190, 140, 60, 255), width=2 * SS)
    for x in (192, 214, 236):
        d.rectangle([x * SS, 384 * SS, (x + 14) * SS, 408 * SS], fill=(255, 196, 96, 255), outline=ink, width=2 * SS)
    for x in (182, 258):
        d.ellipse([(x - 7) * SS, 340 * SS, (x + 7) * SS, 358 * SS], fill=(255, 214, 128, 255), outline=ink, width=SS)
        line(d, (x, 358), (x, 366), ink, 3)
    line(d, (268, 420), (690, 420), (176, 132, 60, 255), 4)
    # foam along the waterline
    for k in range(170):
        x = 214 + rng.random() * 600
        y = 516 + rng.random() * 18 - abs(x - 520) * 0.03
        d.ellipse([x * SS, y * SS, (x + 6 + rng.random() * 22) * SS, (y + 2 + rng.random() * 3) * SS], fill=(214, 220, 214, int(90 + rng.random() * 120)))
    out = np.array(img.resize((W, H), Image.LANCZOS).convert("RGB")).astype(np.float32)
    # an old canvas: weave, darkened edges, yellowed varnish
    out *= (0.94 + 0.12 * noise(rng, H, W, 2))[..., None]
    edge = np.clip(1.0 - (((xx - W / 2) / (W * 0.62)) ** 4 + ((yy - H / 2) / (H * 0.66)) ** 4), 0, 1)
    out *= (0.55 + 0.45 * edge ** 0.5)[..., None]
    out *= np.array([1.03, 0.98, 0.88])
    return Image.fromarray(out.clip(0, 255).astype(np.uint8))


def coast(rng, draw, cx, cy, radius, ink, land):
    pts = []
    for i in range(46):
        a = i / 46 * math.tau
        r = radius * (0.55 + 0.45 * rng.random()) * (1 + 0.25 * math.sin(a * 3 + cx))
        pts.append((cx + math.cos(a) * r * 1.35, cy + math.sin(a) * r))
    for grow, alpha in ((9, 50), (5, 80)):
        ring = [(cx + (x - cx) * (1 + grow / radius), cy + (y - cy) * (1 + grow / radius)) for x, y in pts]
        draw.line([(x * SS, y * SS) for x, y in ring + [ring[0]]], fill=(ink[0], ink[1], ink[2], alpha), width=SS)
    poly(draw, pts, land, ink, 2)
    for _ in range(int(radius / 9)):
        x, y = cx + (rng.random() - 0.5) * radius, cy + (rng.random() - 0.5) * radius * 0.7
        draw.line([((x - 7) * SS, y * SS), (x * SS, (y - 10) * SS), ((x + 7) * SS, y * SS)], fill=ink, width=SS)


def chart():
    rng = np.random.default_rng(11)
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    paper = np.array([206, 180, 132.0]) * (0.86 + 0.2 * noise(rng, H, W, 70) + 0.08 * noise(rng, H, W, 6))[..., None]
    edge = np.minimum(np.minimum(xx, W - xx), np.minimum(yy, H - yy))
    paper *= (0.62 + 0.38 * np.clip(edge / 70.0, 0, 1))[..., None]
    img = Image.fromarray(paper.clip(0, 255).astype(np.uint8)).resize((W * SS, H * SS), Image.BICUBIC).convert("RGBA")
    layer = Image.new("RGBA", img.size, (0, 0, 0, 0))
    d = ImageDraw.Draw(layer)
    ink, faint, red = (62, 40, 22, 255), (62, 40, 22, 90), (128, 40, 24, 255)
    rx, ry = 748, 420
    for k in range(32):
        a = k / 32 * math.tau
        line(d, (rx, ry), (rx + math.cos(a) * 1200, ry + math.sin(a) * 1200), faint, 0.7)
    land = (178, 146, 96, 255)
    coast(rng, d, 190, 170, 120, ink, land)
    coast(rng, d, 520, 118, 62, ink, land)
    coast(rng, d, 372, 462, 92, ink, land)
    coast(rng, d, 872, 150, 96, ink, land)
    coast(rng, d, 610, 296, 38, ink, land)
    # the route, from one anchorage to a ringed spot
    route = [(262, 232), (330, 300), (452, 318), (548, 232), (668, 214), (790, 232)]
    for a, b in zip(route, route[1:]):
        n = int(math.dist(a, b) / 18)
        for i in range(n):
            p = tuple(a[k] + (b[k] - a[k]) * i / n for k in range(2))
            q = tuple(a[k] + (b[k] - a[k]) * (i + 0.55) / n for k in range(2))
            line(d, p, q, red, 3.4)
    for r in (16, 8):
        d.ellipse([(790 - r) * SS, (232 - r) * SS, (790 + r) * SS, (232 + r) * SS], outline=red, width=3 * SS)
    # compass rose
    for r, w in ((74, 2), (60, 1)):
        d.ellipse([(rx - r) * SS, (ry - r) * SS, (rx + r) * SS, (ry + r) * SS], outline=ink, width=w * SS)
    for k in range(16):
        a = k / 16 * math.tau - math.pi / 2
        long = 92 if k % 4 == 0 else 62 if k % 2 == 0 else 42
        tip = (rx + math.cos(a) * long, ry + math.sin(a) * long)
        for side, fill in ((-1, ink), (1, (214, 190, 142, 255))):
            b = a + side * math.pi / 2
            poly(d, [(rx, ry), (rx + math.cos(b) * 9, ry + math.sin(b) * 9), tip], fill, ink)
    # a ship and wave marks in the open water
    poly(d, [(112, 420), (196, 420), (178, 446), (128, 446)], ink)
    for x, top in ((138, 366), (168, 356)):
        line(d, (x, top), (x, 420), ink, 3)
        poly(d, [(x + 2, top + 8), (x + 30, top + 30), (x + 2, top + 52)], (214, 190, 142, 255), ink)
    for _ in range(46):
        x, y = 50 + rng.random() * 900, 50 + rng.random() * 540
        d.arc([x * SS, y * SS, (x + 14) * SS, (y + 8) * SS], 200, 340, fill=faint, width=SS)
        d.arc([(x + 13) * SS, y * SS, (x + 27) * SS, (y + 8) * SS], 200, 340, fill=faint, width=SS)
    d.rectangle([22 * SS, 22 * SS, (W - 22) * SS, (H - 22) * SS], outline=ink, width=3 * SS)
    d.rectangle([32 * SS, 32 * SS, (W - 32) * SS, (H - 32) * SS], outline=ink, width=SS)
    img = Image.alpha_composite(img, layer.filter(ImageFilter.GaussianBlur(0.6)))
    return img.resize((W, H), Image.LANCZOS).convert("RGB")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--preview", help="also save .png copies into this folder")
    args = parser.parse_args()
    os.makedirs(OUT, exist_ok=True)
    for name, picture in (("galeone", painting()), ("carta", chart())):
        picture.save(os.path.join(OUT, name + ".bytes"), "PNG", optimize=True)
        if args.preview:
            os.makedirs(args.preview, exist_ok=True)
            picture.save(os.path.join(args.preview, name + ".png"), "PNG")
        print(name, picture.size)


if __name__ == "__main__":
    main()
