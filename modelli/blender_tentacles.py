"""Curves and bone weights of the tentacles (the jellyfish and the eye)."""
import math
from mathutils import Vector


def catmull(pts, n):
    pts = [Vector(p) for p in pts]
    ext = [pts[0] * 2 - pts[1]] + pts + [pts[-1] * 2 - pts[-2]]
    out = []
    segs = len(pts) - 1
    for i in range(n + 1):
        u = i / n * segs
        j = min(int(u), segs - 1)
        t = u - j
        p0, p1, p2, p3 = ext[j], ext[j + 1], ext[j + 2], ext[j + 3]
        out.append(0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (-p0 + 3 * p1 - 3 * p2 + p3) * t ** 3))
    return out


def resample(curve, n):
    """Punti equidistanti (per lunghezza d'arco) lungo una poligonale. Ritorna (punti, lunghezza)."""
    ls = [0.0]
    for a, b in zip(curve, curve[1:]):
        ls.append(ls[-1] + (b - a).length)
    tot = ls[-1]
    out, j = [], 0
    for i in range(n + 1):
        d = tot * i / n
        while j < len(curve) - 2 and ls[j + 1] < d:
            j += 1
        seg = ls[j + 1] - ls[j]
        t = 0 if seg < 1e-9 else (d - ls[j]) / seg
        out.append(curve[j] + (curve[j + 1] - curve[j]) * t)
    return out, tot


def radius_at(radii, q):
    q = min(max(q, 0.0), 1.0) * (len(radii) - 1)
    j = min(int(q), len(radii) - 2)
    t = q - j
    t = t * t * (3 - 2 * t)
    return radii[j] * (1 - t) + radii[j + 1] * t


def chain_weights(joints, names, p):
    """Peso di un punto lungo una catena: mescola le due ossa piu' vicine in base alla posizione sull'asse."""
    best, bj, bt = 1e9, 0, 0.0
    for j in range(len(joints) - 1):
        a, b = joints[j], joints[j + 1]
        ab = b - a
        t = max(0.0, min(1.0, (p - a).dot(ab) / max(ab.length_squared, 1e-12)))
        d = (p - (a + ab * t)).length
        if d < best:
            best, bj, bt = d, j, t
    c = bj + bt - 0.5
    j0 = int(math.floor(c))
    f = c - j0
    w = {}
    for jj, ww in ((j0, 1 - f), (j0 + 1, f)):
        jj = min(max(jj, 0), len(names) - 1)
        w[names[jj]] = w.get(names[jj], 0.0) + ww
    return w
