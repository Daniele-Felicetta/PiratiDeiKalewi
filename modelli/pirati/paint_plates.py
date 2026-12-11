#!/usr/bin/env python
"""Paints the two sea charts that stand in for the grimoire plates in Pirati dei Kalewi
(python -I paint_plates.py [--preview DIR]).

The charts keep the rules of the plates of prepara_tavole.py: 19 hollows (outer 0..11 clockwise from the one just left of
the top, inner 0..5 clockwise from the top, every inner k between outer 2k and 2k+1, and the centre for the supreme node),
where the game draws the icon of each node. Everything else is painted here: parchment, rhumb lines, coasts, routes,
brass portholes, rope rings, compass rose, ship, kraken, banner.

It writes, into godot/DesertPrototype/PirateArt/Grimori/:
  tavola_arsenale.bytes, tavola_stregoneria.bytes   PNG with alpha
  tavole.json                                       size and slots of each chart, in chart pixels
Needs numpy, opencv-python and Pillow; the lettering is Gabriola, which comes with Windows.
"""
import argparse
import json
import math
import os

import cv2
import numpy as np
from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.normpath(os.path.join(HERE, "..", "..", "godot", "DesertPrototype", "PirateArt", "Grimori"))
FONT = os.path.join(os.environ.get("WINDIR", "Windows"), "Fonts", "Gabriola.ttf")

W, H, SS = 1447, 1087, 2                   # chart size and supersampling
CX, CY = 723.5, 566.0
RING_OUTER, RING_INNER = 336.0, 176.0      # distance of the hollows from the centre
HOLLOW_OUTER, HOLLOW_INNER, HOLLOW_CENTRE = 52.0, 43.0, 104.0
INK = (82, 48, 26)
BONE = (226, 214, 184)
BRASS = (186, 134, 56)
HEMP = (186, 146, 90)
STEEL = (176, 182, 190)
WOOD = (120, 72, 36)
LIGHT = np.array([-0.52, -0.62, 0.58], np.float32) / np.linalg.norm([-0.52, -0.62, 0.58])


def at(radius, degrees, cx=CX, cy=CY):
    a = math.radians(degrees)
    return cx + radius * math.cos(a), cy + radius * math.sin(a)


OUTER = [at(RING_OUTER, -90 + (i - 1) * 30) for i in range(12)]
INNER = [at(RING_INNER, -90 + k * 60) for k in range(6)]


class Chart:
    def __init__(self, seed):
        self.rng = np.random.default_rng(seed)
        self.img = np.zeros((H * SS, W * SS, 3), np.float32)
        self.alpha = np.zeros((H * SS, W * SS), np.float32)

    # ------------------------------------------------------------------ masks (uint8, supersampled)
    def blank(self):
        return np.zeros((H * SS, W * SS), np.uint8)

    @staticmethod
    def pts(points):
        return np.array([(round(x * SS * 16), round(y * SS * 16)) for x, y in points], np.int32)

    def poly(self, points, mask=None, value=255):
        mask = self.blank() if mask is None else mask
        cv2.fillPoly(mask, [self.pts(points)], value, cv2.LINE_AA, 4)
        return mask

    def disc(self, x, y, r, mask=None, value=255):
        return self.ellipse(x, y, r, r, 0, mask, value)

    def ellipse(self, x, y, rx, ry, turn=0, mask=None, value=255):
        mask = self.blank() if mask is None else mask
        cv2.ellipse(mask, (round(x * SS), round(y * SS)), (max(1, round(rx * SS)), max(1, round(ry * SS))), turn, 0, 360, value, -1, cv2.LINE_AA)
        return mask

    def line(self, points, width, mask=None, value=255, closed=False):
        mask = self.blank() if mask is None else mask
        cv2.polylines(mask, [self.pts(points)], closed, value, max(1, round(width * SS)), cv2.LINE_AA, 4)
        return mask

    def annulus(self, x, y, r0, r1):
        mask = self.disc(x, y, r1)
        return self.disc(x, y, r0, mask, 0)

    # ------------------------------------------------------------------ painting
    def box(self, mask, pad):
        x, y, w, h = cv2.boundingRect(mask)
        if w == 0 or h == 0:
            return None
        pad *= SS
        return slice(max(0, y - pad), min(H * SS, y + h + pad)), slice(max(0, x - pad), min(W * SS, x + w + pad))

    def flat(self, mask, color, strength=1.0, solid=True):
        box = self.box(mask, 2)
        if box is None:
            return
        a = mask[box].astype(np.float32)[..., None] / 255.0 * strength
        self.img[box] = self.img[box] * (1 - a) + np.array(color, np.float32) * a
        if solid:
            self.alpha[box] = np.maximum(self.alpha[box], a[..., 0])

    def shade(self, mask, strength=0.5, dx=5, dy=6, blur=5.0):
        """A soft shadow under what is about to be painted with that mask."""
        box = self.box(mask, 24)
        if box is None:
            return
        m = mask[box].astype(np.float32) / 255.0
        shift = np.float32([[1, 0, dx * SS], [0, 1, dy * SS]])
        s = cv2.GaussianBlur(cv2.warpAffine(m, shift, (m.shape[1], m.shape[0])), (0, 0), blur * SS)
        self.img[box] *= (1 - s * strength * (1 - m))[..., None]
        self.alpha[box] = np.maximum(self.alpha[box], s * strength)

    def relief(self, mask, color, bevel, shine=0.35, shadow=0.45, mottle=0.10):
        """Paints the mask as a rounded solid lit from the upper left."""
        if shadow:
            self.shade(mask, shadow)
        box = self.box(mask, 6)
        if box is None:
            return
        m = mask[box]
        d = cv2.distanceTransform((m > 110).astype(np.uint8), cv2.DIST_L2, 5)
        b = max(1.0, bevel * SS)
        t = np.clip(d / b, 0, 1)
        height = cv2.GaussianBlur((b * np.sqrt(np.clip(1 - (1 - t) ** 2, 0, 1))).astype(np.float32), (0, 0), 0.7 * SS)
        gx = cv2.Sobel(height, cv2.CV_32F, 1, 0, ksize=3) / 8.0
        gy = cv2.Sobel(height, cv2.CV_32F, 0, 1, ksize=3) / 8.0
        norm = np.sqrt(gx * gx + gy * gy + 1.0)
        nx, ny, nz = -gx / norm, -gy / norm, 1.0 / norm
        diffuse = np.clip(nx * LIGHT[0] + ny * LIGHT[1] + nz * LIGHT[2], 0, 1)
        half = (LIGHT + np.array([0, 0, 1], np.float32)) / np.linalg.norm(LIGHT + np.array([0, 0, 1], np.float32))
        spec = np.clip(nx * half[0] + ny * half[1] + nz * half[2], 0, 1) ** 38
        noise = 1.0 + self.noise(m.shape, 3.0) * mottle + self.noise(m.shape, 14.0) * mottle
        col = np.array(color, np.float32) * ((0.34 + 0.98 * diffuse) * noise)[..., None] + (spec * shine)[..., None] * np.array([255, 236, 190], np.float32)
        a = (cv2.GaussianBlur(m.astype(np.float32), (0, 0), 0.5 * SS) / 255.0)[..., None]
        self.img[box] = self.img[box] * (1 - a) + col * a
        self.alpha[box] = np.maximum(self.alpha[box], a[..., 0])

    def noise(self, shape, scale):
        h, w = shape
        step = max(1.0, scale * SS)
        small = self.rng.standard_normal((int(h / step) + 3, int(w / step) + 3)).astype(np.float32)
        return cv2.resize(small, (w, h), interpolation=cv2.INTER_CUBIC)

    def text(self, words, x, y, size, color, strength=0.95):
        layer = Image.new("L", (W * SS, H * SS), 0)
        draw = ImageDraw.Draw(layer)
        font = ImageFont.truetype(FONT, size * SS)
        left, top, right, bottom = draw.textbbox((0, 0), words, font=font)
        draw.text((x * SS - (left + right) / 2, y * SS - (top + bottom) / 2), words, font=font, fill=255)
        self.flat(np.asarray(layer, np.uint8).copy(), color, strength)

    # ------------------------------------------------------------------ the sheet
    def parchment(self):
        h, w = H * SS, W * SS
        shape = (h, w)
        col = np.empty((h, w, 3), np.float32)
        col[:] = (204, 174, 122)
        col += self.noise(shape, 190.0)[..., None] * np.array([13, 12, 9], np.float32)
        col += self.noise(shape, 46.0)[..., None] * np.array([7, 7, 6], np.float32)
        col += self.noise(shape, 7.0)[..., None] * 3.2 + self.noise(shape, 1.2)[..., None] * 3.6
        damp = np.clip((self.noise(shape, 120.0) + 0.5 * self.noise(shape, 40.0) - 0.9) * 0.9, 0, 1)[..., None]
        col = col * (1 - damp * 0.55) + np.array([150, 108, 62], np.float32) * damp * 0.55
        self.img[:] = col
        # rings left by wet glasses
        for _ in range(4):
            x, y, r = self.rng.uniform(120, W - 120), self.rng.uniform(120, H - 120), self.rng.uniform(34, 70)
            ring = cv2.GaussianBlur(self.annulus(x, y, r - 5, r), (0, 0), 3.0 * SS)
            self.flat(ring, (128, 88, 48), 0.22, solid=False)
        # fibres and flecks
        dark, pale = self.blank(), self.blank()
        for k in range(5200):
            x, y, a, length = self.rng.uniform(0, W), self.rng.uniform(0, H), self.rng.uniform(0, math.tau), self.rng.uniform(2, 9)
            self.line([(x, y), (x + math.cos(a) * length, y + math.sin(a) * length)], 0.6, dark if k % 2 else pale)
        self.flat(dark, (110, 76, 40), 0.22, solid=False)
        self.flat(pale, (242, 220, 170), 0.22, solid=False)
        # the folds
        for x0, y0, x1, y1 in ((W * 0.335, 0, W * 0.33, H), (W * 0.668, 0, W * 0.672, H), (0, H * 0.52, W, H * 0.515)):
            for off, tone in ((-3.0, (248, 228, 180)), (2.0, (116, 80, 44))):
                crease = cv2.GaussianBlur(self.line([(x0 + off, y0 + off), (x1 + off, y1 + off)], 3.0), (0, 0), 3.0 * SS)
                self.flat(crease, tone, 0.45, solid=False)
        # torn and burnt edge
        yy, xx = np.mgrid[0:h, 0:w].astype(np.float32) / SS
        dist = np.minimum(np.minimum(xx - 18, W - 18 - xx), np.minimum(yy - 16, H - 16 - yy))
        dist += self.noise(shape, 34.0) * 7.0 + self.noise(shape, 8.0) * 3.0 + self.noise(shape, 2.0) * 1.0
        burn = np.clip(1 - dist / 74.0, 0, 1) ** 1.6
        self.img = self.img * (1 - burn[..., None] * 0.80) + np.array([66, 36, 16], np.float32) * burn[..., None] * 0.80
        char = np.clip(1 - dist / 11.0, 0, 1)
        self.img = self.img * (1 - char[..., None]) + np.array([26, 14, 8], np.float32) * char[..., None]
        self.alpha = np.clip(dist * 1.2, 0, 1)

    def ink(self, mask, strength=0.8, color=INK):
        self.flat(mask, color, strength, solid=False)

    def rhumbs(self):
        for px, py in ((CX, CY), (150.0, 200.0), (1310.0, 900.0)):
            mask = self.blank()
            for k in range(32):
                self.line([(px, py), at(1500, k * 11.25, px, py)], 1.0 if k % 4 else 1.6, mask)
            self.ink(mask, 0.13 if px == CX else 0.10)
        grid = self.blank()
        for x in range(80, W, 160):
            self.line([(x, 40), (x, H - 40)], 0.8, grid)
        for y in range(80, H, 160):
            self.line([(40, y), (W - 40, y)], 0.8, grid)
        self.ink(grid, 0.10)

    def coast(self, x, y, radius):
        """An island drawn in ink: a ragged shore, its hatching, a few hills."""
        points = [at(radius * self.rng.uniform(0.72, 1.15), k * 36, x, y) for k in range(10)]
        for rough in (0.24, 0.20, 0.16):
            finer = []
            for i, (px, py) in enumerate(points):
                qx, qy = points[(i + 1) % len(points)]
                d = math.hypot(qx - px, qy - py)
                finer += [(px, py), ((px + qx) / 2 + self.rng.uniform(-rough, rough) * d, (py + qy) / 2 + self.rng.uniform(-rough, rough) * d)]
            points = finer
        land = self.poly(points)
        self.flat(land, (176, 138, 84), 0.40, solid=False)
        self.ink(self.line(points, 2.0, closed=True), 0.75)
        for gap, strength in ((5, 0.34), (11, 0.20)):
            grown = cv2.dilate(land, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (gap * SS * 2 + 1, gap * SS * 2 + 1)))
            edges = cv2.Canny(grown, 80, 160)
            self.ink(cv2.GaussianBlur(cv2.dilate(edges, np.ones((2, 2), np.uint8)), (0, 0), 0.6), strength)
        hills = self.blank()
        for _ in range(7):
            hx, hy, s = x + self.rng.uniform(-0.45, 0.45) * radius, y + self.rng.uniform(-0.45, 0.45) * radius, self.rng.uniform(7, 14)
            self.line([(hx - s, hy + s * 0.7), (hx, hy - s * 0.7), (hx + s, hy + s * 0.7)], 1.6, hills)
            for k in range(1, 4):
                self.line([(hx + s * 0.2 * k, hy - s * 0.7 + s * 0.35 * k), (hx + s * 0.1 * k, hy + s * 0.7)], 0.8, hills)
        self.ink(hills, 0.7)

    def waves(self, count):
        mask = self.blank()
        placed = 0
        while placed < count:
            x, y = self.rng.uniform(60, W - 60), self.rng.uniform(170, H - 60)
            if math.hypot(x - CX, y - CY) < RING_OUTER + 110:
                continue
            placed += 1
            s = self.rng.uniform(6, 11)
            self.line([(x - 2 * s, y), (x - 1.5 * s, y - s * 0.55), (x - s, y), (x - 0.5 * s, y + s * 0.2), (x, y),
                       (x + 0.5 * s, y - s * 0.55), (x + s, y)], 1.2, mask)
        self.ink(mask, 0.42)

    def ship(self, x, y, s):
        """A three-masted ship under sail, in ink."""
        P = lambda u, v: (x + u * s, y + v * s)
        hull = [P(-1.05, 0.30), P(-0.75, 0.36), P(0.55, 0.36), P(0.82, 0.16), P(1.15, 0.12), P(0.78, 0.66), P(-0.72, 0.66), P(-1.0, 0.48)]
        self.flat(self.poly(hull), (112, 70, 36), 0.92, solid=False)
        self.ink(self.line(hull, 2.4, closed=True), 0.95)
        planks = self.blank()
        for v in (0.44, 0.52, 0.59):
            self.line([P(-0.9, v), P(0.0, v + 0.02), P(0.9, v - 0.05)], 1.0, planks)
        for u in np.linspace(-0.6, 0.5, 6):
            self.disc(*P(u, 0.49), 0.028 * s, planks)
        self.ink(planks, 0.8, (58, 32, 16))
        rig = self.blank()
        for u, top, half in ((-0.55, -0.78, 0.30), (0.02, -1.08, 0.38), (0.55, -0.70, 0.28)):
            self.line([P(u, 0.36), P(u, top)], 2.6, rig)
            level = top + 0.10
            for tier, height in ((0.75, 0.30), (1.0, 0.40), (1.1, 0.42)):
                if level > 0.12:
                    break
                w, hh = half * tier * 0.82, min(height * (half / 0.38), 0.24 - level)
                sail = [P(u - w * 0.82, level), P(u + w * 0.82, level), P(u + w * 1.08, level + hh * 0.55), P(u + w, level + hh),
                        P(u + 0.06, level + hh * 0.80), P(u - w, level + hh), P(u - w * 0.74, level + hh * 0.5)]
                self.flat(self.poly(sail), (236, 214, 166), 0.95, solid=False)
                self.ink(self.line(sail, 1.6, closed=True), 0.9)
                self.ink(self.line([P(u + w * 0.35, level + 0.02), P(u + w * 0.55, level + hh * 0.8)], 1.0), 0.45)
                level += hh + 0.05
            self.line([P(u, top), P(u - 0.55, 0.34)], 0.8, rig)
            self.line([P(u, top), P(u + 0.5, 0.30)], 0.8, rig)
        self.line([P(0.95, 0.15), P(1.42, -0.18)], 2.0, rig)
        self.line([P(1.42, -0.18), P(0.55, -0.70)], 0.8, rig)
        self.ink(rig, 0.9)
        flag = [P(0.02, -1.30), P(0.40, -1.25), P(0.34, -1.14), P(0.40, -1.04), P(0.02, -1.08)]
        self.ink(self.line([P(0.02, -1.08), P(0.02, -1.32)], 2.0), 0.95)
        self.flat(self.poly(flag), (36, 24, 18), 0.95, solid=False)
        self.flat(self.disc(*P(0.19, -1.18), 0.045 * s), BONE, 0.95, solid=False)
        sea = self.blank()
        for row, v in enumerate((0.70, 0.80, 0.90)):
            u = -1.35 + row * 0.12
            while u < 1.25 - row * 0.12:
                self.line([P(u, v), P(u + 0.08, v - 0.05), P(u + 0.17, v), P(u + 0.25, v + 0.01)], 1.5, sea)
                u += 0.30
        self.ink(sea, 0.75)

    def tentacle(self, points, width, side, color=(138, 54, 48)):
        """A kraken's arm along a smooth curve through the points, thick at the first, curled to a tip at the last."""
        p = [points[0]] + points + [points[-1]]
        curve = []
        for i in range(1, len(p) - 2):
            for t in np.linspace(0, 1, 40, endpoint=False):
                t2, t3 = t * t, t * t * t
                curve.append(tuple(0.5 * ((2 * p[i][k]) + (-p[i - 1][k] + p[i + 1][k]) * t
                                          + (2 * p[i - 1][k] - 5 * p[i][k] + 4 * p[i + 1][k] - p[i + 2][k]) * t2
                                          + (-p[i - 1][k] + 3 * p[i][k] - 3 * p[i + 1][k] + p[i + 2][k]) * t3) for k in (0, 1)))
        curve.append(points[-1])
        n = len(curve)
        left, right, suckers = [], [], []
        for i, (x, y) in enumerate(curve):
            ax, ay = curve[max(0, i - 1)]
            bx, by = curve[min(n - 1, i + 1)]
            length = math.hypot(bx - ax, by - ay) or 1.0
            nx, ny = -(by - ay) / length, (bx - ax) / length
            half = width * 0.5 * (1 - i / (n - 1)) ** 0.8 + 1.6
            left.append((x + nx * half, y + ny * half))
            right.append((x - nx * half, y - ny * half))
            suckers.append((x + nx * half * 0.52 * side, y + ny * half * 0.52 * side, half * 0.34))
        arm = self.poly(left + right[::-1])
        self.relief(arm, color, width * 0.52, shine=0.22, mottle=0.16)
        step = 0
        while step < n - 4:
            x, y, r = suckers[step]
            if r > 1.6:
                self.relief(self.disc(x, y, r), (206, 150, 120), r * 0.8, shine=0.2, shadow=0.15)
                self.flat(self.disc(x, y, r * 0.42), (112, 52, 44), 0.9)
            step += max(3, int(r * 0.9))

    def skull(self, x, y, s):
        head = self.ellipse(x, y - s * 0.12, s * 0.66, s * 0.60)
        self.poly([(x - s * 0.40, y + s * 0.20), (x + s * 0.40, y + s * 0.20), (x + s * 0.30, y + s * 0.70),
                   (x + s * 0.14, y + s * 0.76), (x - s * 0.14, y + s * 0.76), (x - s * 0.30, y + s * 0.70)], head)
        self.relief(head, BONE, s * 0.30, shine=0.16, mottle=0.06)
        for side in (-1, 1):
            socket = self.ellipse(x + side * s * 0.27, y - s * 0.04, s * 0.19, s * 0.165, side * 14)
            self.flat(socket, (24, 14, 10))
        self.flat(self.poly([(x, y + s * 0.13), (x + s * 0.09, y + s * 0.32), (x, y + s * 0.28), (x - s * 0.09, y + s * 0.32)]), (30, 18, 12))
        teeth = self.line([(x - s * 0.28, y + s * 0.52), (x + s * 0.28, y + s * 0.52)], s * 0.025)
        for u in (-0.17, -0.057, 0.057, 0.17):
            self.line([(x + u * s, y + s * 0.43), (x + u * s, y + s * 0.65)], s * 0.025, teeth)
        self.flat(teeth, (58, 40, 24), 0.9)

    def cutlass(self, x, y, s, turn):
        c, n = math.cos(math.radians(turn)), math.sin(math.radians(turn))
        P = lambda u, v: (x + (u * c - v * n) * s, y + (u * n + v * c) * s)
        blade = [P(-0.35, -0.065), P(0.25, -0.09), P(0.75, -0.17), P(1.05, -0.34), P(0.95, -0.10), P(0.62, 0.05), P(0.1, 0.10), P(-0.35, 0.085)]
        self.relief(self.poly(blade), STEEL, s * 0.05, shine=0.7)
        grip = self.line([P(-0.40, 0.01), P(-0.72, 0.01)], s * 0.11)
        self.relief(grip, (74, 40, 22), s * 0.05)
        guard = self.line([P(-0.36, -0.17), P(-0.36, 0.17)], s * 0.075)
        self.line([P(-0.36, 0.15), P(-0.55, 0.21), P(-0.72, 0.12), P(-0.76, 0.02)], s * 0.055, guard)
        self.disc(*P(-0.78, 0.01), s * 0.07, guard)
        self.relief(guard, BRASS, s * 0.045, shine=0.6)

    def routes(self):
        pairs = [(OUTER[i], HOLLOW_OUTER, OUTER[(i + 1) % 12], HOLLOW_OUTER) for i in range(12)]
        pairs += [(OUTER[i], HOLLOW_OUTER, INNER[i // 2], HOLLOW_INNER) for i in range(12)]
        pairs += [(INNER[k], HOLLOW_INNER, INNER[(k + 1) % 6], HOLLOW_INNER) for k in range(6)]
        mask = self.blank()
        for (ax, ay), ra, (bx, by), rb in pairs:
            length = math.hypot(bx - ax, by - ay)
            ux, uy = (bx - ax) / length, (by - ay) / length
            d = ra + 18
            while d < length - rb - 18:
                e = min(d + 11, length - rb - 18)
                self.line([(ax + ux * d, ay + uy * d), (ax + ux * e, ay + uy * e)], 3.6, mask)
                d += 19
        self.ink(mask, 0.85, (122, 30, 20))

    def rose(self):
        for r, width, strength in ((132, 2.4, 0.8), (150, 1.2, 0.7), (226, 1.0, 0.35)):
            self.ink(self.line([at(r, k * 3) for k in range(120)], width, closed=True), strength)
        ticks = self.blank()
        for k in range(120):
            self.line([at(132, k * 3), at(141 if k % 5 else 150, k * 3)], 1.0, ticks)
        self.ink(ticks, 0.7)
        for angle, reach, width in [(-60 + k * 60, 232, 15) for k in range(6)] + [(-90 + k * 60, 168, 12) for k in range(6)]:
            tip, left, right, mid = at(reach, angle), at(104, angle - width), at(104, angle + width), at(96, angle)
            self.flat(self.poly([tip, left, mid]), (70, 40, 22), 0.9, solid=False)
            self.flat(self.poly([tip, mid, right]), (232, 202, 142), 0.9, solid=False)
            self.ink(self.line([tip, left, mid, right], 1.6, closed=True), 0.9)

    def porthole(self, x, y):
        r = HOLLOW_OUTER
        self.relief(self.annulus(x, y, r - 1, r + 15), BRASS, 7.5, shine=0.55)
        self.hollow(x, y, r)
        for k in range(8):
            px, py = at(r + 8, 22.5 + k * 45, x, y)
            self.relief(self.disc(px, py, 3.6), (214, 168, 84), 3.0, shine=0.8, shadow=0.35)

    def rope_ring(self, x, y):
        r = HOLLOW_INNER
        self.shade(self.annulus(x, y, r - 1, r + 13), 0.5)
        self.hollow(x, y, r)
        count = int(math.tau * (r + 6) / 8.5)
        for k in range(count):
            a = 360.0 * k / count
            px, py = at(r + 6.5, a, x, y)
            self.relief(self.ellipse(px, py, 8.6, 4.6, a + 90 + 38), HEMP, 4.2, shine=0.1, shadow=0.12, mottle=0.14)

    def hollow(self, x, y, r, tint=(22, 15, 16)):
        """The dark glass where the game draws a node."""
        mask = self.disc(x, y, r)
        box = self.box(mask, 2)
        yy, xx = np.mgrid[box[0], box[1]].astype(np.float32)
        d = np.hypot(xx / SS - x, yy / SS - y) / r
        col = np.array(tint, np.float32) * (1.5 - 0.9 * np.clip(d, 0, 1) ** 1.6)[..., None]
        col += self.noise(d.shape, 2.5)[..., None] * 2.0
        sheen = np.clip(1 - np.abs(d - 0.80) / 0.07, 0, 1) * np.clip(-((xx / SS - x) + (yy / SS - y)) / r, 0, 1)
        col += sheen[..., None] * np.array([40, 36, 34], np.float32)
        a = (mask[box].astype(np.float32) / 255.0)[..., None]
        self.img[box] = self.img[box] * (1 - a) + col * a
        self.alpha[box] = np.maximum(self.alpha[box], a[..., 0])

    def wheel(self, emblem):
        """The helm round the supreme hollow, and the emblem inside it."""
        r = HOLLOW_CENTRE
        spokes = self.blank()
        for k in range(6):
            a = -60 + k * 60
            self.line([at(r + 6, a), at(r + 30, a)], 11, spokes)
            self.ellipse(*at(r + 32, a), 11, 7, a, spokes)
            self.disc(*at(r + 44, a), 6, spokes)
        self.relief(spokes, WOOD, 6, shine=0.25, mottle=0.18)
        self.relief(self.annulus(CX, CY, r, r + 15), WOOD, 7.5, shine=0.3, mottle=0.18)
        self.hollow(CX, CY, r, (16, 22, 34))
        self.relief(self.annulus(CX, CY, r - 3, r + 2), BRASS, 2.6, shine=0.7, shadow=0.0)
        for k in range(12):
            self.relief(self.disc(*at(r + 8, k * 30), 3.4), BRASS, 3.0, shine=0.8, shadow=0.3)
        emblem(self)

    def banner(self, title, below):
        top = lambda x: 44 + 13 * ((x - CX) / 330.0) ** 2
        for side in (-1, 1):
            tail = [(CX + side * 300, top(CX + 300) + 18), (CX + side * 420, top(CX + 300) + 26), (CX + side * 388, top(CX + 300) + 66),
                    (CX + side * 428, top(CX + 300) + 104), (CX + side * 300, top(CX + 300) + 104)]
            self.relief(self.poly(tail), (168, 130, 82), 5, shine=0.05)
        xs = np.linspace(CX - 332, CX + 332, 60)
        ribbon = [(x, top(x)) for x in xs] + [(x, top(x) + 94) for x in xs[::-1]]
        self.relief(self.poly(ribbon), (224, 198, 146), 7, shine=0.05, mottle=0.07)
        for off in (7, 87):
            self.ink(self.line([(x, top(x) + off) for x in xs[2:-2]], 1.6), 0.7, (122, 30, 20))
        self.text(title, CX, top(CX) + 37, 52, (56, 24, 12))
        self.text(below, CX, top(CX) + 77, 24, (122, 30, 20))

    def barrel(self, x, y, w, h):
        side = [(x + w * 0.5 * (0.82 + 0.18 * math.sin(math.pi * t)), y - h / 2 + h * t) for t in np.linspace(0, 1, 20)]
        body = side + [(2 * x - px, py) for px, py in side[::-1]]
        self.relief(self.poly(body), WOOD, w * 0.42, shine=0.2, mottle=0.2)
        staves = self.blank()
        for u in (-0.55, -0.2, 0.18, 0.54):
            self.line([(x + u * w * 0.5 * (0.82 + 0.18 * math.sin(math.pi * t)), y - h / 2 + h * t) for t in np.linspace(0.03, 0.97, 12)], 1.6, staves)
        self.flat(staves, (50, 28, 12), 0.75)
        for t in (0.12, 0.30, 0.70, 0.88):
            half = w * 0.5 * (0.82 + 0.18 * math.sin(math.pi * t)) + 1.5
            yy = y - h / 2 + h * t
            self.relief(self.line([(x - half, yy), (x, yy + 4), (x + half, yy)], 6), (86, 80, 78), 3, shine=0.45, shadow=0.2)

    def coins(self, x, y, count):
        spots = sorted([(x + self.rng.normal(0, 38), y + self.rng.normal(0, 13)) for _ in range(count)], key=lambda p: p[1])
        for px, py in spots:
            turn = self.rng.uniform(-25, 25)
            self.relief(self.ellipse(px, py, 15, 9.5, turn), (206, 158, 56), 3.5, shine=0.75, shadow=0.4)
            self.ink(cv2.subtract(self.ellipse(px, py, 10, 6, turn), self.ellipse(px, py, 8.4, 4.6, turn)), 0.55, (110, 70, 20))

    def result(self):
        rgb = cv2.resize(np.clip(self.img, 0, 255), (W, H), interpolation=cv2.INTER_AREA)
        a = cv2.resize(np.clip(self.alpha, 0, 1), (W, H), interpolation=cv2.INTER_AREA)
        return np.dstack([rgb, a * 255.0]).astype(np.uint8)


def jolly_roger(chart):
    for turn in (-38, -142):
        chart.cutlass(CX, CY + 6, 100, turn)
    chart.skull(CX, CY - 2, 58)


def captain(chart):
    bones = chart.blank()
    for sx in (-1, 1):
        chart.line([(CX - sx * 66, CY + 66), (CX + sx * 66, CY - 20)], 12, bones)
        for ex, ey in ((CX - sx * 66, CY + 66), (CX + sx * 66, CY - 20)):
            chart.disc(ex - 6, ey, 8.5, bones)
            chart.disc(ex + 6, ey, 8.5, bones)
    chart.relief(bones, BONE, 6, shine=0.2)
    chart.skull(CX, CY + 12, 60)
    hat = [(CX - 80, CY - 14), (CX - 56, CY - 38), (CX - 34, CY - 34), (CX - 24, CY - 66), (CX, CY - 74), (CX + 24, CY - 66),
           (CX + 34, CY - 34), (CX + 56, CY - 38), (CX + 80, CY - 14), (CX + 40, CY - 24), (CX, CY - 20), (CX - 40, CY - 24)]
    chart.relief(chart.poly(hat), (46, 30, 34), 9, shine=0.18)
    chart.relief(chart.line(hat[-4:] + [hat[0]], 4.5), BRASS, 2.4, shine=0.6, shadow=0.2)
    feather = [(CX + 18, CY - 58), (CX + 44, CY - 84), (CX + 74, CY - 78), (CX + 88, CY - 58), (CX + 62, CY - 66), (CX + 36, CY - 52)]
    chart.relief(chart.poly(feather), (168, 30, 24), 6, shine=0.2)
    chart.relief(chart.disc(CX, CY - 46, 8), BONE, 5, shine=0.3, shadow=0.2)


def arsenal():
    chart = Chart(41)
    chart.parchment()
    chart.rhumbs()
    chart.coast(150, 118, 70)
    chart.coast(1305, 150, 86)
    chart.coast(1318, 760, 58)
    chart.waves(46)
    chart.rose()
    chart.routes()
    chart.ship(1272, 420, 100)
    # the kraken rises out of the lower left corner
    chart.tentacle([(30, 1060), (150, 930), (120, 790), (200, 690), (170, 610), (118, 626), (130, 664)], 70, 1)
    chart.tentacle([(0, 940), (70, 800), (40, 640), (92, 520), (180, 470), (228, 506), (200, 534)], 52, -1)
    chart.tentacle([(120, 1087), (250, 1000), (350, 1020), (400, 960), (372, 922), (350, 940)], 46, -1)
    chart.relief(chart.ellipse(62, 1030, 120, 96, -30), (126, 46, 42), 60, shine=0.2, mottle=0.18)
    for ex, ey in ((74, 972), (140, 1010)):
        chart.relief(chart.ellipse(ex, ey, 20, 15, -30), (232, 184, 70), 9, shine=0.8)
        chart.flat(chart.ellipse(ex, ey, 4.5, 12, -30), (30, 12, 6))
    chart.barrel(1150, 970, 104, 138)
    for bx, by in ((1228, 1012), (1274, 1014), (1320, 1010), (1250, 976), (1298, 974), (1274, 940)):
        chart.relief(chart.disc(bx, by, 25), (62, 62, 68), 25, shine=0.55)
    chart.cutlass(1280, 878, 130, -16)
    for i, (x, y) in enumerate(OUTER):
        chart.porthole(x, y)
    for x, y in INNER:
        chart.rope_ring(x, y)
    chart.wheel(jolly_roger)
    chart.banner("L'Armeria di Bordo", "le diciannove modifiche del mastro d'armi")
    return chart


def secrets():
    chart = Chart(97)
    chart.parchment()
    chart.rhumbs()
    chart.coast(140, 160, 92)
    chart.coast(1320, 112, 62)
    chart.coast(108, 700, 54)
    chart.waves(46)
    chart.rose()
    chart.routes()
    chart.ship(176, 430, 102)
    # here the kraken comes from the right
    chart.tentacle([(1430, 1070), (1300, 940), (1340, 800), (1250, 700), (1272, 612), (1330, 618), (1322, 660)], 72, -1, (52, 100, 92))
    chart.tentacle([(1447, 900), (1380, 760), (1420, 600), (1360, 480), (1262, 452), (1210, 492), (1236, 522)], 54, 1, (52, 100, 92))
    chart.tentacle([(1330, 1087), (1190, 1006), (1100, 1030), (1048, 972), (1074, 930), (1100, 944)], 48, 1, (52, 100, 92))
    chart.relief(chart.ellipse(1396, 1036, 118, 94, 30), (46, 90, 84), 58, shine=0.2, mottle=0.18)
    for ex, ey in ((1384, 976), (1318, 1014)):
        chart.relief(chart.ellipse(ex, ey, 20, 15, 30), (232, 184, 70), 9, shine=0.8)
        chart.flat(chart.ellipse(ex, ey, 4.5, 12, 30), (30, 12, 6))
    # a chest of coins and a corked bottle with its message
    chart.barrel(150, 962, 96, 128)
    chart.coins(262, 1002, 34)
    bottle = chart.ellipse(190, 844, 74, 30, -18)
    chart.poly([(248, 814), (292, 800), (298, 818), (255, 834)], bottle)
    chart.relief(bottle, (46, 108, 74), 26, shine=0.9)
    chart.relief(chart.poly([(292, 799), (310, 793), (316, 810), (298, 818)]), (170, 126, 76), 6)
    chart.relief(chart.line([(146, 860), (230, 833)], 17), (232, 214, 168), 8, shine=0.1, shadow=0.0)
    for x, y in OUTER:
        chart.porthole(x, y)
    for x, y in INNER:
        chart.rope_ring(x, y)
    chart.wheel(captain)
    chart.banner("I Segreti della Ciurma", "diciannove trucchi che nessuno insegna a terra")
    return chart


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--preview", default="", help="folder for a preview of each chart over a dark ground")
    args = ap.parse_args()
    os.makedirs(OUT, exist_ok=True)
    plates = []
    for name, paint in (("arsenale", arsenal), ("stregoneria", secrets)):
        rgba = paint().result()
        png = os.path.join(OUT, "tavola_%s.bytes" % name)
        Image.fromarray(rgba).save(png, format="PNG", optimize=True)
        print("%s: %dx%d, %.2f MB" % (name, W, H, os.path.getsize(png) / 1e6))
        plates.append(dict(book=name, w=W, h=H,
                           outer=[round(v, 1) for x, y in OUTER for v in (x, y, HOLLOW_OUTER)],
                           inner=[round(v, 1) for x, y in INNER for v in (x, y, HOLLOW_INNER)],
                           center=[CX, CY, HOLLOW_CENTRE]))
        if args.preview:
            os.makedirs(args.preview, exist_ok=True)
            ground = Image.new("RGBA", (W, H), (14, 16, 20, 255))
            ground.alpha_composite(Image.fromarray(rgba))
            ground.convert("RGB").save(os.path.join(args.preview, "pirate_%s.png" % name))
    with open(os.path.join(OUT, "tavole.json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump(dict(plates=plates), f, indent=1)
        f.write("\n")


if __name__ == "__main__":
    main()
