"""
The three men who pull the flying island across the desert (docs/game/flying-island.md): the old one with a long grey beard under a wound
headcloth with a flap over his neck; the burly one with a cropped head, a red sweat band, a heavy black moustache, a leather jerkin and bare
forearms; the young one under a wide straw hat, with a bedroll across his back. Labourers of the sand: loose trousers wrapped at the shins,
worn boots and gloves, and on all three the same hauling harness (two straps over the right shoulder under a thick pad, where the rope runs:
SurvivorBody.PoseHaulArms, and a heavy belt), a waist sash, a water skin and a coil of spare rope. They use the survivors' face generator,
skeleton, weight rules and pipeline, and go into Models/Haulers.
"""
import random
from math import asin, degrees
import numpy as np
from mathutils import Euler, Matrix, noise
from kit import *
import skeleton as sk
import body as bd
import face as fc
import garments as gm
import gunmen as gu
import hair as hr
import mats
import characters as ch

ORDER = ['anziano', 'robusto', 'giovane']

SPEC = {
    'anziano': dict(
        title="L'Anziano",
        body=dict(shoulder=0.97, chest=0.95, waist=0.96, hips=0.98, belly=0.010, arm=0.94, thigh=0.95, neck=0.96,
                  face=dict(width=0.97, jaw=0.96, chin=0.98, nose_h=1.14, nose_w=1.04, nose_len=1.12, brow=1.15, lip=0.82, cheek=1.14,
                            hollow=0.70, age=1.0, mouth_w=1.0, eye=0.84, eye_tilt=-0.03)),
    ),
    'robusto': dict(
        title='Il Robusto',
        body=dict(shoulder=1.11, chest=1.13, waist=1.13, hips=1.05, belly=0.028, arm=1.20, thigh=1.11, neck=1.22,
                  face=dict(width=1.08, jaw=1.12, chin=1.08, nose_h=1.02, nose_w=1.18, nose_len=0.95, brow=1.35, lip=1.02, cheek=0.92,
                            age=0.45, mouth_w=1.08, eye=0.87)),
    ),
    'giovane': dict(
        title='Il Giovane',
        body=dict(shoulder=0.96, chest=0.94, waist=0.89, hips=0.97, belly=0.0, arm=0.95, thigh=0.97, neck=0.95,
                  face=dict(width=0.95, jaw=0.95, chin=1.03, nose_h=0.95, nose_w=0.98, nose_len=0.98, brow=0.95, lip=1.08, cheek=1.14,
                            hollow=0.30, age=0.05, mouth_w=1.0, eye=0.93)),
    ),
}

CROP = [(0, 0.058), (38, 0.054), (52, 0.030), (60, 0.008), (66, -0.016), (74, -0.012), (82, 0.020), (116, 0.020), (124, -0.004),
        (136, -0.028), (150, -0.040), (165, -0.046), (180, -0.048)]
UNDER_HAT = [(0, 0.062), (60, 0.060), (90, 0.052), (110, 0.040), (130, 0.026), (180, 0.022)]

LOOKS = {
    'anziano': dict(
        skin=(0.235, 0.130, 0.076), stubble=0.35, stubble_col=(0.26, 0.25, 0.23), weather=0.80, ruddy=0.45,
        hair=(0.130, 0.122, 0.110), hair_light=(0.400, 0.388, 0.362), iris=(0.062, 0.050, 0.038),
        hair_style=dict(start=[(0, 0.074), (40, 0.072), (60, 0.062), (90, 0.052), (110, 0.040), (130, 0.026), (180, 0.022)],
                        edge=[(0, 0.071), (38, 0.066)] + CROP[2:-3] + [(150, -0.052), (165, -0.060), (180, -0.062)],
                        top=0.0075, side=0.0085, clump=5.0, relief=0.0012, tips=0.0040, saw=0.0042, seed=12.0),
        moustache=dict(size=1.20, droop=1.12, thick=0.0090), brows=dict(thick=0.0017, scale=0.95), brow_hair=(0.056, 0.052, 0.046), beard=dict(thick=0.0115), beard_tail=True,
        linen=(0.250, 0.184, 0.103), linen_light=(0.292, 0.222, 0.130), trim=(0.092, 0.050, 0.026),
        head=(0.019, 0.031, 0.068), head_light=(0.044, 0.065, 0.122),
        trousers=(0.112, 0.078, 0.047), wraps=(0.225, 0.175, 0.108), sash=(0.175, 0.045, 0.028),
        leather=(0.078, 0.039, 0.018), gloves=(0.118, 0.064, 0.030), boots=(0.052, 0.031, 0.017),
    ),
    'robusto': dict(
        skin=(0.215, 0.118, 0.072), stubble=1.0, stubble_col=(0.020, 0.014, 0.011), weather=0.45, ruddy=0.30,
        hair=(0.008, 0.006, 0.0045), hair_light=(0.036, 0.024, 0.015), iris=(0.085, 0.046, 0.022),
        hair_style=dict(edge=CROP, top=0.0030, side=0.0028, clump=11.0, relief=0.0005, tips=0.0012, saw=0.0012, seed=13.0),
        moustache=dict(size=1.18, droop=1.05, thick=0.0085), brows=dict(thick=0.0010, scale=1.05), beard=None,
        shirt=(0.070, 0.078, 0.054), shirt_light=(0.098, 0.106, 0.074), jerkin=(0.060, 0.029, 0.013), trim=(0.028, 0.017, 0.010),
        head=(0.140, 0.020, 0.013), head_light=(0.215, 0.044, 0.024),
        trousers=(0.030, 0.036, 0.052), wraps=(0.105, 0.076, 0.048), sash=(0.062, 0.083, 0.048),
        leather=(0.066, 0.032, 0.015), gloves=(0.040, 0.022, 0.011), boots=(0.036, 0.022, 0.014),
    ),
    'giovane': dict(
        skin=(0.258, 0.148, 0.092), stubble=0.18, stubble_col=(0.100, 0.066, 0.042), weather=0.32, ruddy=0.35,
        hair=(0.046, 0.025, 0.012), hair_light=(0.150, 0.084, 0.036), iris=(0.17, 0.135, 0.058),
        hair_style=dict(edge=[(0, 0.048), (25, 0.052), (42, 0.040), (60, 0.012), (68, -0.016), (75, -0.012), (82, 0.024), (115, 0.022), (124, -0.004),
                              (136, -0.032), (150, -0.046), (165, -0.052), (180, -0.054)],
                        top=0.0095, side=0.0080, front=0.003, front_w=50.0, clump=7.0, relief=0.0014, wobble=0.16, tips=0.0055, saw=0.0052, part=(18.0, 2.0), seed=14.0),
        moustache=None, brows=dict(thick=0.0009, scale=0.92), beard=None,
        shirt=(0.064, 0.100, 0.172), shirt_light=(0.088, 0.128, 0.205), vest=(0.150, 0.084, 0.038), trim=(0.060, 0.033, 0.017),
        straw=(0.470, 0.325, 0.108), straw_light=(0.660, 0.500, 0.210), straw_band=(0.085, 0.038, 0.016), scarf=(0.330, 0.062, 0.022),
        trousers=(0.255, 0.168, 0.068), wraps=(0.300, 0.245, 0.165), sash=(0.070, 0.095, 0.118),
        leather=(0.092, 0.048, 0.022), gloves=(0.155, 0.086, 0.038), boots=(0.082, 0.046, 0.024), bedroll=(0.112, 0.134, 0.082),
    ),
}

RES = {}                    # the texture sizes of the survivors
_BUDGET = {'head': 4600, 'ears': 700, 'neck': 600, 'forearms': 1300, 'jacket': 5200, 'robe_front_L': 500, 'robe_front_R': 500,
           'robe_back_L': 500, 'robe_back_R': 500, 'trousers': 3400, 'boots': 2000, 'soles': 600, 'glove_L': 1100, 'glove_R': 1100,
           'headwrap': 2600, 'cowl_flap': 700, 'cuff_tunic': 1000, 'bootstraps': 400, 'harness': 1500, 'shoulderpad': 1100, 'belt': 460,
           'sash': 900, 'robe_sash_L': 200, 'waterskin': 600, 'hair': 1300, 'beard': 1800, 'beard_tail': 1000, 'moustache': 700, 'brows': 350,
           'hat': 700, 'hatbrim': 900, 'bedroll': 700, 'scarf': 900, 'jerkin': 1600, 'bracer_L': 300, 'bracer_R': 300}
BUDGET = {p: _BUDGET for p in ORDER}       # up to twelve of them walk together: about as heavy as the human enemies


# ----------------------------------------------------------------------------- helpers
def arm_points(side):
    m = gu.side_of(side)
    return m(sk.J['shoulder']), m(sk.J['elbow']), m(sk.J['wrist'])


def arm_at(side, end):
    """The point of an arm at 'end' (0 the shoulder, 0.5 the elbow, 1 the wrist), the radius of the bare arm there and the direction."""
    sh, el, wr = arm_points(side)
    if end <= 0.5:
        t = end / 0.5
        return sh.lerp(el, t), lerp(0.052, 0.041, t), (el - sh).normalized()
    t = (end - 0.5) / 0.5
    return el.lerp(wr, t), lerp(0.040, 0.030, t), (wr - el).normalized()


def skin_r(P, t):
    """Radius of the bare forearm of a hauler at t (0 the elbow, 1 the wrist): a thick swell of muscle below the elbow."""
    return (lerp(0.0405, 0.0436, t / 0.3) if t < 0.3 else lerp(0.0436, 0.0265, (t - 0.3) / 0.7)) * P['arm']


def hidden(ob):
    """A low-poly stand-in for a part that decimation would wreck: not rendered, taken by the export instead of the part (export.low_part)."""
    ob.hide_render = True
    ob['group'] = 'lowproxy'
    return ob


LEG_GAP = 0.0060            # half the slit kept between the cloth of the two legs below the pelvis (at 3.6 mm the 4.5 mm voxels still welded them)
WRAP_GAP = 0.0045           # half the room between the two shin wraps: more than half the bake's cage, or each bakes the inside of the other


def wrap_r(P, t):
    """The radius of a wrapped shin at the fraction t from the knee to the ankle. Under the knee the strips are drawn tight and the loose
    trousers are tucked under them (wrapped as loose as his trousers, the burly one's shins would take all the room between his legs); lower
    down they stay clear of the boot."""
    return gu.shin_r(P, t) + (lerp(0.012, 0.0163, smoothstep(0.30, 0.60, t)) if t <= 0.60 else lerp(0.024, 0.006, (t - 0.30) / 0.70))


def tuck_shins(ob, P):
    """Draws the cloth of the trousers into the shin wraps, so that no crease of it comes through them. Above and below them it is already
    narrower than their turned-in edges: cloth bellying over an edge would be baked onto it from the inside."""
    for s in ('L', 'R'):
        m = gu.side_of(s)
        kn, an = m(sk.J['knee']), m(sk.J['ankle'])
        d = an - kn
        for v in ob.data.vertices:
            if (v.co.x > 0.0) != (s == 'L'):
                continue
            t = (v.co - kn).dot(d) / d.length_squared
            w = smoothstep(0.050, 0.086, t) * (1.0 - smoothstep(0.80, 0.86, t))
            if w <= 0.0:
                continue
            c = kn + d * t
            r = v.co - c
            lim = wrap_r(P, t) - 0.0056
            if r.length > lim:
                v.co = c + r * lerp(1.0, lim / r.length, w)
    ob.data.update()


def keep_side(bm, before, side, gap):
    """Presses onto its own side of the midline whatever has been added to bm since 'before' (a set of its vertices). The cloth of the two thick
    legs of these men would otherwise run together: the remesh welds it and a stride drags the weld into long shards between the legs."""
    for v in bm.verts:
        if v not in before:
            v.co.x = max(v.co.x, gap) if side == 'L' else min(v.co.x, -gap)


def trim_neck(ob):
    """Of the skin under the collar only the column of the neck shows. The block of chest below it, left whole, was bound to the arms like the
    shirt and came through it when one was raised."""
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z < 1.372 or (abs(v.co.x) > 0.082 and v.co.z < 1.43)], context='VERTS')
    bm.to_mesh(ob.data)
    bm.free()
    return ob


def join(name, obs):
    ob = join_objects(name, obs)
    ob.name = ob.data.name = name
    return ob


def smooth_run(values, passes):
    out = list(values)
    for _ in range(passes):
        out = [out[0]] + [(out[i - 1] + out[i] * 2.0 + out[i + 1]) / 4.0 for i in range(1, len(out) - 1)] + [out[-1]]
    return out


# ----------------------------------------------------------------------------- straps that lie on the clothes
SHOULDER_Z = 1.36


def ray(kind, x, v):
    """A ray onto the body for a point of a strap: from the front ('f', x, z), the back ('b', x, z) or over the shoulder ('s', x, degrees,
    0 from the front, 90 from above, 180 from the back)."""
    if kind == 'f':
        return V(x, -0.8, v), V(0, 1, 0)
    if kind == 'b':
        return V(x, 0.8, v), V(0, -1, 0)
    u = V(0.0, -cos(radians(v)), sin(radians(v)))
    return V(x, 0.0, SHOULDER_Z) + u * 0.8, -u


def hit(bvhs, origin, direction):
    best = None
    for b in bvhs:
        loc, n, _, d = b.ray_cast(origin, direction, 1.6)
        if loc is not None and (best is None or d < best[2]):
            if n.dot(direction) > 0:
                n = -n
            best = (loc, n.copy(), d)
    return best


def strap(name, mat, bvhs, ctrl, width, thick, lift, sub=7, cols=5):
    """A strap that lies on the garments (bvhs) along a path of ray points (see ray): its centre line is smoothed, then every point across
    its width is pressed onto the cloth again, so it follows the body instead of floating or sinking into it."""
    centre = []
    for (ka, xa, va), (kb, xb, vb) in zip(ctrl, ctrl[1:]):
        if ka != kb:
            continue
        for s in range(sub):
            t = s / sub
            h = hit(bvhs, *ray(ka, lerp(xa, xb, t), lerp(va, vb, t)))
            if h:
                centre.append((h[0], h[1]))
    h = hit(bvhs, *ray(*ctrl[-1]))
    if h:
        centre.append((h[0], h[1]))
    pos = smooth_run([c[0] for c in centre], 3)
    nrm = [n.normalized() for n in smooth_run([c[1] for c in centre], 6)]
    n = len(pos)
    grid = [[None] * cols for _ in range(n)]
    side_prev = None
    for i in range(n):
        t = (pos[min(i + 1, n - 1)] - pos[max(i - 1, 0)]).normalized()
        side = t.cross(nrm[i]).normalized()
        if side_prev is not None and side.dot(side_prev) < 0:
            side = -side
        side_prev = side
        for j in range(cols):
            p = pos[i] + side * lerp(-width / 2, width / 2, j / (cols - 1))
            h = hit(bvhs, p + nrm[i] * 0.05, -nrm[i])
            q = h[0] if h and (h[0] - p).length < 0.028 else p
            grid[i][j] = q
    for j in range(cols):
        col = smooth_run([grid[i][j] for i in range(n)], 2)
        for i in range(n):
            grid[i][j] = col[i]
    return gu.sheet(name, mat, [[(grid[i][j] + nrm[i] * lift, nrm[i]) for j in range(cols)] for i in range(n)], thick)


# ----------------------------------------------------------------------------- clothes
def shirt(P, mat, name, g, sleeve_g, sleeve_end=1.0, hem=0.87, flare=(0.12, 0.012), amp=0.0022, seed=21.0):
    """Torso and sleeves as one solid; sleeves that stop short of the wrist end in a thick rolled hem."""
    def fill(bm):
        bd.torso_fill(bm, P, grow=g, top=1.445, bottom=hem, flare=flare)
        k = P['arm']
        for s in ('L', 'R'):
            sh, el, wr = arm_points(s)
            bm_sphere(bm, sh, 0.047 * k + sleeve_g, 16)
            p, r, d = arm_at(s, sleeve_end)
            if sleeve_end <= 0.5:
                gu.bm_cone(bm, sh, p, 0.052 * k + sleeve_g, r * k + sleeve_g, 20)
            else:
                bm_capsule(bm, sh, el, 0.052 * k + sleeve_g, 0.041 * k + sleeve_g, seg=16)
                gu.bm_cone(bm, el, p, 0.041 * k + sleeve_g, r * k + sleeve_g, 20)
            if sleeve_end < 0.98:
                for i in range(2):
                    bm_ring(bm, p - d * (0.006 + 0.017 * i), d, r * k + sleeve_g, 0.0090 - 0.0012 * i, seg=36, rseg=10)
    ob = organic(name, fill, 0.0042, sm_iter=3, sm_fac=0.4)
    gm.wrinkles(ob, seed=seed, amp=amp)
    assign(ob, mat)
    return ob


def cuffs(P, mat, sleeve_g, name):
    bm = bmesh.new()
    for s in ('L', 'R'):
        sh, el, wr = arm_points(s)
        d = (wr - el).normalized()
        bm_ring(bm, wr - d * 0.016, d, 0.0315 * P['arm'] + sleeve_g, 0.0080, seg=36, rseg=10)
        bm_ring(bm, wr - d * 0.038, d, 0.0340 * P['arm'] + sleeve_g, 0.0062, seg=36, rseg=10)
    return gm.finish(bm, name, mat)


def forearms(P, mat, start):
    """The bare arms from inside the rolled sleeves (start, see arm_at) to the wrists."""
    def fill(bm):
        for s in ('L', 'R'):
            sh, el, wr = arm_points(s)
            if start < 0.5:
                a, r, _ = arm_at(s, start)
                bm_capsule(bm, a, el, r * P['arm'] - 0.0015, skin_r(P, 0.0), seg=18)
            mid = el.lerp(wr, 0.3)
            bm_capsule(bm, el, mid, skin_r(P, 0.0), skin_r(P, 0.3), seg=18)
            bm_capsule(bm, mid, wr, skin_r(P, 0.3), skin_r(P, 1.0), seg=18)
    ob = organic('forearms', fill, 0.0035, sm_iter=4, sm_fac=0.45)
    fc.paint(ob, P, 'arm')
    assign(ob, mat)
    return ob


def bracers(P, leather, buckle):
    objs = []
    for s in ('L', 'R'):
        sh, el, wr = arm_points(s)
        grid = gu.limb_grid(el, wr, 0.50, 0.96, lambda t: skin_r(P, t) + 0.0030, 0.0, 360.0, V(0, -1, 0), rows=7, cols=25)
        objs.append(gu.sheet(f'bracer_{s}', leather, grid, 0.0045))
    bm = bmesh.new()
    for s in ('L', 'R'):
        sh, el, wr = arm_points(s)
        for t in (0.55, 0.73, 0.91):
            gu.limb_band(bm, el.lerp(wr, t), wr - el, skin_r(P, t) + 0.0072, 0.010, 0.0034, seg=20)
    objs.append(gm.finish(bm, 'bracer_straps', buckle, smooth=False))
    return objs


def trousers(P, mat, patch, thread, g=0.024, ga=0.006):
    """Loose over the thighs and the knees, tight at the shins where the wraps hold them, patched at the knees."""
    def fill(bm):
        bd.torso_fill(bm, P, grow=0.012, top=1.05, bottom=0.84, shoulders=False)
        for s in ('L', 'R'):
            before = set(bm.verts)
            bd.leg_fill(bm, s, P, grow=g, foot=False, ankle_grow=ga)
            m = gu.side_of(s)
            kn, hip = m(sk.J['knee']), m(sk.J['hip'])
            r = 0.062 * P['thigh'] + g
            bm_ellipsoid(bm, kn.lerp(hip, 0.10), (r + 0.007, r + 0.005, 0.075), None, 18)       # the cloth bags over the knees
            keep_side(bm, before, s, LEG_GAP)
    ob = organic('trousers', fill, 0.0045, sm_iter=3, sm_fac=0.4)
    gm.wrinkles(ob, seed=22.0, amp=0.0026)
    tuck_shins(ob, P)
    assign(ob, mat)
    bvh = bvh_of(ob)
    objs = [ob]
    for s, tilt in (('L', 0.10), ('R', -0.16)):             # a square of other cloth sewn over each knee, not quite straight
        kn = gu.side_of(s)(sk.J['knee'])
        grid = []
        for i in range(9):
            v = lerp(-1.0, 1.0, i / 8.0)
            row = []
            for j in range(7):
                u = lerp(-1.0, 1.0, j / 6.0)
                x, z = kn.x + 0.030 * u + 0.040 * tilt * v, kn.z + 0.012 + 0.043 * v - 0.030 * tilt * u
                h = hit([bvh], V(x, -0.8, z), V(0, 1, 0))
                row.append((h[0], h[1].normalized()) if h else (V(x, -(0.062 * P['thigh'] + g), z), V(0, -1, 0)))
            grid.append(row)
        sheet = [[(p + n * 0.0014, n) for p, n in row] for row in grid]
        objs.append(gu.sheet(f'patch_{s}', patch, sheet, 0.0024))
        loop = [sheet[1][j] for j in range(1, 6)] + [sheet[i][5] for i in range(2, 8)] + [sheet[7][j] for j in range(4, 0, -1)] + [sheet[i][1] for i in range(6, 1, -1)]
        bm = bmesh.new()
        gu.ribbon(bm, [p + n * 0.0030 for p, n in loop], [n for p, n in loop], 0.0018, 0.0014, closed=True)
        objs.append(gm.finish(bm, f'stitch_{s}', thread, smooth=False))
    return [ob, join('patches', objs[1:])]


def shin_tube(bm, a, b, radius, t0, t1, rows, seg, rim):
    """A skin of cloth round the limb from a to b, between the fractions t0 and t1, its two edges turned in to the radius 'rim' (inside the cloth
    under it), so that nobody looks down into it when the knee bends."""
    d = (b - a).normalized()
    q = d.to_track_quat('Z', 'Y').to_matrix()
    levels = [(t, radius(t)) for t in (lerp(t0, t1, i / (rows - 1)) for i in range(rows))]
    levels = [(t0, rim(t0))] + levels + [(t1, rim(t1))]
    rings = [[bm.verts.new(a.lerp(b, t) + q @ V(cos(2 * pi * j / seg), sin(2 * pi * j / seg), 0.0) * r) for j in range(seg)] for t, r in levels]
    for lo, hi in zip(rings, rings[1:]):
        for j in range(seg):
            bm.faces.new((lo[j], lo[(j + 1) % seg], hi[(j + 1) % seg], hi[j]))


def leg_wraps(P, mat):
    """Strips of cloth wound round the shins over an under-layer of the same, down into the boots. The game gets one smooth tube per shin with
    the strips baked on it: decimated one by one they would leave gaps like the rungs of a ladder. Every strip stays inside the length of the
    tube: one sticking out past its edge would be baked from its inside."""
    def over(t):
        return wrap_r(P, t)

    rng = random.Random(41)
    bm, low = bmesh.new(), bmesh.new()
    for s in ('L', 'R'):
        m = gu.side_of(s)
        kn, an = m(sk.J['knee']), m(sk.J['ankle'])
        had, had_low = set(bm.verts), set(low.verts)
        shin_tube(bm, kn, an, lambda t: over(t) + 0.0024, 0.110, 0.755, 24, 40, lambda t: over(t) - 0.0045)
        shin_tube(low, kn, an, lambda t: over(t) + (0.0030 if t < 0.14 or t > 0.74 else 0.0064), 0.105, 0.765, 11, 16, lambda t: over(t) - 0.0040)
        for i in range(12):
            t = lerp(0.17, 0.70, i / 11.0)
            r = over(t) + 0.0030 + 0.0010 * (i % 2)
            gu.limb_band(bm, kn.lerp(an, t), an - kn, r, 0.029, 0.0042, seg=28,
                         tilt=(0.11 if i % 2 else -0.09) + rng.uniform(-0.04, 0.04), spin=rng.random() * 6.283)
        keep_side(bm, had, s, WRAP_GAP)
        keep_side(low, had_low, s, WRAP_GAP)
    hi = gm.finish(bm, 'legwraps', mat, smooth=False)
    proxy = bm_obj(low, 'legwraps_low')
    proxy.data.shade_smooth()
    hi['lowproxy'] = hidden(proxy).name
    return hi


def sash(P, cloth, g, z=0.952, knot_x=0.088):
    """A twisted cloth sash round the waist, knotted at the left front, with its ends hanging over the left hip."""
    rx, ry, cy = bd.torso_section(z, P, g)

    def fill(bm):
        for i, (dz, r, grow) in enumerate(((-0.022, 0.0150, 0.000), (0.002, 0.0165, 0.003), (0.025, 0.0135, 0.000))):
            bm_ring(bm, (0.0, cy, z + dz), V(0.03 * (i - 1), 0.05, 1.0), rx - 0.008 + grow, r, seg=64, rseg=10, squash=(ry - 0.008 + grow) / (rx - 0.008 + grow))
        pos, n = gu.torso_pt(P, z, knot_x, g, off=0.010)
        bm_ellipsoid(bm, pos, (0.030, 0.020, 0.026), None, 16)
    ob = organic('sash', fill, 0.0035, sm_iter=3, sm_fac=0.4)
    gm.wrinkles(ob, seed=23.0, amp=0.0022, gain=0.0, freq=70.0)
    assign(ob, cloth)
    pos, n = gu.torso_pt(P, z, knot_x, g, off=0.020)
    bm = bmesh.new()
    for dx, ln, w in ((0.000, 0.225, 0.046), (0.030, 0.170, 0.034)):
        pts = [pos + V(dx * 0.4, 0, -0.008), pos + V(0.008 + dx, -0.012, -ln * 0.35), pos + V(0.014 + dx * 1.3, -0.008, -ln * 0.7), pos + V(0.018 + dx * 1.5, 0.002, -ln)]
        gm.bm_ribbon(bm, pts, w, 0.0065, up=V(1, 0, 0))
    tail = gm.finish(bm, 'robe_sash_L', cloth, smooth=False)
    return [ob, tail]


def panel(name, cloth, P, g, a0, a1, bottom, seed, hem=None):
    """One of the four hanging pieces of a long tunic, split at the sides; each follows its own leg (export.robe_weights). With 'hem', a
    stripe of that cloth is sewn a little above its edge."""
    rows, cols = 16, 11
    rx0, ry0, cy = bd.torso_section(0.975, P, g)
    grid = []
    for i in range(rows):
        tz = i / (rows - 1)
        row = []
        for j in range(cols):
            a = lerp(a0, a1, j / (cols - 1))
            low = bottom + 0.026 * noise.noise(V(a * 5.0, seed, 0.5)) + 0.012 * noise.noise(V(a * 17.0, 1.0, seed))
            z = lerp(0.975, low, tz)
            flare = smoothstep(0.0, 0.85, tz)
            rx, ry = rx0 + 0.006 + 0.045 * flare, ry0 + 0.008 + 0.040 * flare
            n = V(cos(a) / rx, sin(a) / ry, 0.0).normalized()
            fold = (0.0090 * sin(a * 17.0 + seed * 2.0 + z * 8.0) + 0.0045 * noise.noise(V(a * 9.0, z * 14.0, seed))) * smoothstep(0.0, 0.45, tz)
            row.append((V(rx * cos(a), cy + ry * sin(a), z) + n * fold, n))
        grid.append(row)
    ob = gu.sheet(name, cloth, grid, 0.0046)
    if hem is None:
        return ob
    bm = bmesh.new()
    run = [grid[rows - 3][j] for j in range(cols)]
    gu.ribbon(bm, [p + n * 0.0050 for p, n in run], [n for p, n in run], 0.022, 0.0018)
    return join(name, [ob, gm.finish(bm, name + '_hem', hem, smooth=False)])


def vest(P, name, mat, under, g, z0=0.945, z1=1.385, open_x=0.034, lace=None):
    """An open waistcoat: two fronts and a back, straps over the shoulders and, with 'lace', cords crossed over the opening."""
    objs = []
    rows, cols = 22, 12
    for side in (1.0, -1.0):
        grid = []
        for i in range(rows):
            z = lerp(z0, z1, i / (rows - 1))
            rx = bd.torso_section(z, P, g)[0]
            x0 = open_x + 0.030 * smoothstep(1.20, z1, z)          # the neckline opens upwards
            grid.append([gu.torso_pt(P, z, side * lerp(x0, rx * 0.985, j / (cols - 1)), g) for j in range(cols)])
        objs.append(gu.sheet(f'{name}_f{int(side)}', mat, grid, 0.0050))
    back = gu.torso_grid(P, z0, z1, lambda z: bd.torso_section(z, P, g)[0] * 0.985, g, 0.0, rows, 2 * cols, back=True)
    objs.append(gu.sheet(f'{name}_back', mat, back, 0.0050))
    for sx in (-1.0, 1.0):
        x = sx * 0.086
        ctrl = [('f', x, 1.33), ('f', x, SHOULDER_Z), ('s', x, 0), ('s', x, 45), ('s', x, 90), ('s', x, 135), ('s', x, 180), ('b', x, SHOULDER_Z), ('b', x, 1.33)]
        objs.append(strap(f'{name}_sh{int(sx)}', mat, [bvh_of(under)], ctrl, 0.052, 0.0046, 0.0060))
    if lace is not None:
        bm = bmesh.new()
        zs = [lerp(z0 + 0.05, 1.18, i / 6.0) for i in range(7)]
        for a, b in zip(zs, zs[1:]):
            for s in (1.0, -1.0):
                p0, n0 = gu.torso_pt(P, a, -s * (open_x + 0.006), g, off=0.0075)
                p1, n1 = gu.torso_pt(P, b, s * (open_x + 0.006), g, off=0.0075)
                gm.bm_ribbon(bm, [p0, (p0 + p1) * 0.5 + (n0 + n1) * 0.001, p1], 0.0065, 0.0032, up=V(0, 0, 1))
        objs.append(gm.finish(bm, f'{name}_lace', lace, smooth=False))
    return join(name, objs)


# ----------------------------------------------------------------------------- the harness and what hangs from it
def shoulder_pad(mat, edge, bvhs, x=-0.119, half=0.046, a0=36.0, a1=146.0):
    """The thick cushion of leather the rope runs on: it saddles the right shoulder over the straps, puffed in the middle, its rim and a seam
    just inside it stitched on."""
    rows, cols = 23, 13
    hits = []
    for i in range(rows):
        row = []
        for j in range(cols):
            h = hit(bvhs, *ray('s', x + lerp(-half, half, j / (cols - 1)), lerp(a0, a1, i / (rows - 1))))
            row.append((h[0], h[1].normalized()) if h else (row[-1] if row else hits[-1][j]))
        hits.append(row)
    pos = [[hits[i][j][0] for j in range(cols)] for i in range(rows)]
    nrm = [[hits[i][j][1] for j in range(cols)] for i in range(rows)]
    for _ in range(3):                  # a cushion is stiff: it bridges the folds under it
        pos = [list(r) for r in zip(*[smooth_run(list(c), 1) for c in zip(*[smooth_run(r, 1) for r in pos])])]
        nrm = [list(r) for r in zip(*[smooth_run(list(c), 1) for c in zip(*[smooth_run(r, 1) for r in nrm])])]
    grid = []
    for i in range(rows):
        v = lerp(-1.0, 1.0, i / (rows - 1))
        row = []
        for j in range(cols):
            u = lerp(-1.0, 1.0, j / (cols - 1))
            n = nrm[i][j].normalized()
            puff = sqrt(max(0.0, 1.0 - u ** 4) * max(0.0, 1.0 - v ** 4))
            row.append((pos[i][j] + n * (0.0030 + 0.0100 * puff), n))
        grid.append(row)
    ob = gu.sheet('shoulderpad', mat, grid, 0.0048)
    gm.wrinkles(ob, seed=24.0, amp=0.0008, gain=0.0, freq=90.0)
    objs = [ob]
    for name, inset, width, thick, lift in (('pad_rim', 0, 0.0062, 0.0058, 0.0024), ('pad_seam', 2, 0.0022, 0.0016, 0.0054)):
        loop = [grid[inset][j] for j in range(inset, cols - inset)] + [grid[i][cols - 1 - inset] for i in range(inset + 1, rows - inset)]
        loop += [grid[rows - 1 - inset][j] for j in range(cols - 2 - inset, inset - 1, -1)] + [grid[i][inset] for i in range(rows - 2 - inset, inset, -1)]
        bm = bmesh.new()
        gu.ribbon(bm, [p + n * lift for p, n in loop], [n for p, n in loop], width, thick, closed=True)
        objs.append(gm.finish(bm, name, edge, smooth=False))
    return join('shoulderpad', objs)


def harness(P, leather, pad, iron, bvhs, belt_g):
    """The two broad straps of a hauler over the right shoulder, under a thick pad where the rope runs, an iron guide ring, and the belt."""
    objs = []
    main = [('f', 0.128, 1.005), ('f', 0.084, 1.080), ('f', 0.030, 1.165), ('f', -0.030, 1.250), ('f', -0.078, 1.318), ('f', -0.100, SHOULDER_Z),
            ('s', -0.100, 0), ('s', -0.106, 45), ('s', -0.108, 90), ('s', -0.105, 135), ('s', -0.100, 180),
            ('b', -0.100, SHOULDER_Z), ('b', -0.068, 1.300), ('b', -0.018, 1.222), ('b', 0.042, 1.142), ('b', 0.096, 1.068), ('b', 0.128, 1.005)]
    second = [('f', -0.112, 1.005), ('f', -0.118, 1.125), ('f', -0.124, 1.250), ('f', -0.130, SHOULDER_Z),
              ('s', -0.130, 0), ('s', -0.136, 45), ('s', -0.138, 90), ('s', -0.134, 135), ('s', -0.130, 180),
              ('b', -0.130, SHOULDER_Z), ('b', -0.122, 1.220), ('b', -0.112, 1.005)]
    a = strap('harness_a', leather, bvhs, main, 0.058, 0.0075, 0.0030)
    b = strap('harness_b', leather, bvhs, second, 0.032, 0.0065, 0.0026)
    objs.append(join('harness', [a, b]))
    objs.append(shoulder_pad(pad, leather, bvhs + [bvh_of(objs[0])]))          # weighted like the shirt under it (export.TORSO_ONLY)
    # belt, buckle and the guide ring under the pad
    bm = bmesh.new()
    gu.waist_band(bm, P, 1.006, belt_g, 0.052, 0.008)
    objs.append(gm.finish(bm, 'belt', leather))
    bm = bmesh.new()
    pos, nn = gu.torso_pt(P, 1.006, 0.118, belt_g, off=0.011)
    bm_ring(bm, pos, nn, 0.023, 0.0050, seg=28, rseg=8)
    h = hit(bvhs + [bvh_of(objs[0])], *ray('f', -0.108, 1.338))
    pos, nn = h[0], h[1].normalized()
    bm_ring(bm, pos + nn * 0.012, nn, 0.0165, 0.0040, seg=24, rseg=8)
    bm_box(bm, pos + nn * 0.004, (0.026, 0.010, 0.014))
    objs.append(gm.finish(bm, 'buckle', iron))
    return objs


def boot_straps(P, leather, buckle):
    """Two straps round each ankle of the worn boots, with a small iron buckle on the outside."""
    bm, br = bmesh.new(), bmesh.new()
    for s in ('L', 'R'):
        m = gu.side_of(s)
        an, kn = m(sk.J['ankle']), m(sk.J['knee'])
        d = (kn - an).normalized()
        for k, t in enumerate((0.050, 0.118)):
            gu.limb_band(bm, an + d * t, d, 0.0618 - 0.0006 * k, 0.012, 0.0042, seg=24, tilt=0.10 if k else -0.06)
        bm_box(br, an + d * 0.118 + V((0.067 if s == 'L' else -0.067), -0.004, 0.0), (0.006, 0.016, 0.016))
    return [gm.finish(bm, 'bootstraps', leather, smooth=False), gm.finish(br, 'bootbuckles', buckle, smooth=False)]


def waterskin(P, skinm, strapm, wood):
    """A leather water skin at the left hip."""
    rx, ry, cy = bd.torso_section(0.93, P, 0.03)
    c = V(rx * 0.90 + 0.040, cy + 0.052, 0.842)

    def fill(bm):
        bm_ellipsoid(bm, c, (0.036, 0.058, 0.080), Euler((radians(-8), radians(-7), 0)).to_matrix(), 24)
        bm_ellipsoid(bm, c + V(0.002, 0.004, -0.034), (0.040, 0.064, 0.048), None, 20)
        bm_capsule(bm, c + V(0.0, -0.004, 0.060), c + V(-0.008, -0.012, 0.108), 0.018, 0.012, seg=14)
    ob = organic('waterskin', fill, 0.0034, sm_iter=4, sm_fac=0.45)
    gm.wrinkles(ob, seed=25.0, amp=0.0016, gain=0.0, freq=60.0)
    assign(ob, skinm)
    bm = bmesh.new()
    top = c + V(-0.008, -0.012, 0.108)
    gm.bm_cyl(bm, top - V(0, 0, 0.004), top + V(-0.003, -0.002, 0.022), 0.0125, 14)
    stop = gm.finish(bm, 'waterskin_stopper', wood)
    bm = bmesh.new()
    gm.bm_ribbon(bm, [V(c.x - 0.030, c.y - 0.008, 1.012), V(c.x - 0.004, c.y - 0.014, 0.975), c + V(-0.004, -0.012, 0.100)], 0.018, 0.0050, up=V(0, 1, 0))
    bm_ring(bm, c + V(-0.006, -0.010, 0.090), V(0, 0, 1), 0.017, 0.0036, seg=24, rseg=6)
    gm.bm_band(bm, c.x + 0.001, c.y + 0.003, c.z - 0.022, 0.0405, 0.0635, 0.012, 0.0032, seg=40)
    tie = gm.finish(bm, 'waterskin_tie', strapm, smooth=False)
    return [gu.rig(join('waterskin', [ob, stop, tie]), {'Hips': 1.0})]


def coil(P, rope):
    """A coil of spare rope tied at the right hip (with a coarser stand-in for the game)."""
    rx, ry, cy = bd.torso_section(0.92, P, 0.03)
    c = V(-(rx + 0.032), cy + 0.016, 0.852)

    def build(name, seg, rseg):
        rng = random.Random(31)
        bm = bmesh.new()
        for i in range(7):
            off = V(-0.0100 * (i % 3) + rng.uniform(-0.003, 0.003), rng.uniform(-0.007, 0.007), rng.uniform(-0.009, 0.009))
            axis = V(1.0, rng.uniform(-0.13, 0.13), rng.uniform(-0.12, 0.12))
            bm_ring(bm, c + off, axis, 0.080 - 0.0055 * (i // 3) + rng.uniform(-0.004, 0.004), 0.0072, seg=seg, rseg=rseg)
        gm.bm_ribbon(bm, [V(c.x + 0.022, c.y, 0.990), V(c.x - 0.018, c.y, 0.952), V(c.x - 0.026, c.y, 0.918), V(c.x - 0.012, c.y, 0.900)],
                     0.024, 0.0060, up=V(0, 1, 0))
        return gm.finish(bm, name, rope)
    hi = build('coil', 48, 10)
    hi['lowproxy'] = hidden(build('coil_low', 20, 5)).name
    return [gu.rig(hi, {'Hips': 1.0})]


def bedroll(P, cloth, strapm, g):
    """A blanket rolled and tied across the small of the back."""
    rx, ry, cy = bd.torso_section(1.10, P, g)
    y, z = cy + ry + 0.050, 1.092

    def fill(bm):
        gm.bm_cyl(bm, V(-0.180, y, z), V(0.180, y, z), 0.050, 28)
        for sx in (-1.0, 1.0):
            for r in (0.043, 0.026, 0.009):
                bm_ring(bm, V(sx * 0.181, y, z), V(1, 0, 0), r, 0.0058, seg=30, rseg=8)
    ob = organic('bedroll', fill, 0.0036, sm_iter=2, sm_fac=0.4)
    gm.wrinkles(ob, seed=26.0, amp=0.0020, gain=0.0, freq=48.0)
    assign(ob, cloth)
    bm = bmesh.new()
    for sx in (-0.105, 0.105):
        bm_ring(bm, V(sx, y, z), V(1, 0, 0), 0.0525, 0.0048, seg=32, rseg=8)
    ties = gm.finish(bm, 'bedroll_ties', strapm)
    return [gu.rig(join('bedroll', [ob, ties]), {'Spine': 0.35, 'Chest': 0.65})]


# ----------------------------------------------------------------------------- beards and headgear
def beard(head, P, mat, thick=0.006):
    """A full beard: a patch over the cheeks, the jaw and the chin below the mouth, thickest on the chin (with the lips left clear)."""
    p = fc.params(P.get('face', {}))
    mw = p['mouth_w']

    def w(x, y, z):
        X = np.abs(x)
        top = np.interp(X, [0.0, 0.019, 0.030, 0.044, 0.056, 0.066, 0.080], [-0.0895, -0.0860, -0.0680, -0.0500, -0.0380, -0.0180, -0.0080])
        top = top + 0.0017 * np.sin(X * 330.0 + y * 190.0) + 0.0010 * np.sin(y * 470.0 - X * 150.0)          # a cheek line that is not ruled
        m = fc.sstep(top + 0.006, top - 0.012, z) * fc.sstep(0.022, -0.004, y) * fc.sstep(-0.140, -0.126, z)
        mouth = np.sqrt((X / (0.0250 * mw)) ** 2 + ((z + 0.0790) / 0.0098) ** 2)
        m *= 1.0 - fc.sstep(1.30, 0.80, mouth) * (y < -0.060)
        chin = np.exp(-0.5 * ((X / 0.033) ** 2 + ((z + 0.108) / 0.022) ** 2))
        return m * (0.52 + 0.48 * chin)

    def flow(x, y, z):
        v = np.stack([np.sign(x + 1e-9) * 0.22, -0.18 * np.ones_like(x), -np.ones_like(x)], axis=1)
        return v / np.linalg.norm(v, axis=1, keepdims=True)

    ob = hr.patch(head, w, lambda wv: 0.0003 + thick * np.power(wv, 1.8), flow, mat, 'beard', wmin=0.06)
    co = fc.vertex_array(ob)
    att = ob.data.color_attributes['hf']
    fid = np.zeros((len(co), 4), dtype=np.float32)
    att.data.foreach_get('color', fid.ravel())
    around = np.arctan2(co[:, 0], sk.HEAD_C.y + 0.02 - co[:, 1])                                     # locks that hang, round the jaw
    lock = np.floor((around + 4.0) * 34.0 + 1.7 * np.sin(co[:, 2] * 150.0))
    fid[:, 0] = hr.hrand(lock * 1.31 + np.floor((co[:, 2] + 1.0) * 34.0 + 3.0 * hr.hrand(lock * 0.53)) * 0.77)
    fid[:, 1] = np.clip((1.585 - co[:, 2]) / 0.09, 0.0, 1.0)
    att.data.foreach_set('color', fid.ravel())
    return gu.rig(ob, {'Head': 1.0})


def bushy(ob, seed=0.0, lift=0.0008, ragged=0.0017):
    """Breaks up a patch of hair that reads as a strip of tape: tufts in the surface, a ragged outline."""
    me = ob.data
    bm = bmesh.new()
    bm.from_mesh(me)
    edge = {v.index for e in bm.edges if e.is_boundary for v in e.verts}
    bm.free()
    nrm = [v.normal.copy() for v in me.vertices]
    for v, n in zip(me.vertices, nrm):
        k = noise.noise(V(v.co.x * 560.0 + seed, v.co.z * 240.0, v.co.y * 200.0))
        v.co += n * (max(0.0, k) * lift)
        if v.index in edge:
            v.co.z += noise.noise(V(v.co.x * 430.0, seed + 5.0, v.co.z * 120.0)) * ragged
    me.update()
    return ob


def strands(ob, flow):
    """Gives a solid piece of hair the attributes of the hair material (the strands along 'flow', locks that differ in tone)."""
    me = ob.data
    n = len(me.vertices)
    co = fc.vertex_array(ob)
    d = np.array(flow, dtype=np.float32)
    d /= np.linalg.norm(d)
    fl = np.ones((n, 4), dtype=np.float32)
    fl[:, :3] = 0.5 + 0.5 * d
    fid = np.zeros((n, 4), dtype=np.float32)
    fid[:, 0] = hr.hrand(np.floor((co[:, 0] + 1.0) * 190.0) * 1.31 + np.floor((co[:, 1] + 1.0) * 170.0) * 0.77)
    fid[:, 1] = np.clip((1.53 - co[:, 2]) / 0.09, 0.0, 1.0)
    fid[:, 3] = 1.0
    for nm, arr in (('hf', fid), ('hflow', fl)):
        at = me.color_attributes.new(nm, 'FLOAT_COLOR', 'POINT')
        at.data.foreach_set('color', arr.ravel())


def beard_tail(mat):
    """The long end of an old man's beard hanging below the chin."""
    c = sk.HEAD_C

    def fill(bm):
        bm_chain(bm, [c + V(0.0, -0.0760, -0.104), c + V(0.0, -0.0850, -0.123), c + V(0.0, -0.0890, -0.143), c + V(0.0, -0.0870, -0.162), c + V(0.0, -0.0820, -0.178)],
                 [0.0250, 0.0245, 0.0190, 0.0115, 0.0045], 14)
        for s in (-1.0, 1.0):
            bm_chain(bm, [c + V(s * 0.033, -0.062, -0.100), c + V(s * 0.022, -0.074, -0.126), c + V(s * 0.012, -0.082, -0.152)], [0.0170, 0.0120, 0.0050], 12)
    ob = organic('beard_tail', fill, 0.0022, sm_iter=2, sm_fac=0.4)
    me = ob.data
    nrm = [v.normal.copy() for v in me.vertices]
    for v, n in zip(me.vertices, nrm):
        k = noise.noise(V(v.co.x * 330.0, v.co.y * 300.0, v.co.z * 34.0)) + 0.5 * noise.noise(V(v.co.x * 700.0, v.co.y * 650.0, v.co.z * 70.0))
        v.co += n * (k * 0.0030)
    me.update()
    strands(ob, (0.0, -0.12, -1.0))
    assign(ob, mat)
    return gu.rig(ob, {'Head': 1.0})


# The passes of the headcloth: tilt about x and y, latitude and half width (degrees) of the band on the dome, how high it lies, the darker side
PASSES = ((-12.0, 0.0, -17.0, 13.0, 0.0095, False), (9.0, -22.0, -2.0, 10.0, 0.0105, False), (-6.0, 23.0, 7.0, 10.0, 0.0132, False),
          (-4.0, 24.0, 3.5, 2.6, 0.0146, True), (-23.0, -12.0, 21.0, 10.0, 0.0100, False), (17.0, 15.0, 29.0, 9.0, 0.0078, True),
          (-9.0, -31.0, 43.0, 11.0, 0.0118, False), (-8.0, -30.0, 40.5, 2.4, 0.0130, True), (25.0, 7.0, 51.0, 12.0, 0.0084, False),
          (-36.0, 40.0, 66.0, 18.0, 0.0096, False), (12.0, -8.0, 90.0, 34.0, 0.0048, True))


def headcloth(cloth, dark):
    """The old man's headcloth: a soft dome wound in passes, each a band round its own tilted axis, the higher ones over the others so that
    their edges cross above the brow, and a folded flap over the nape. One closed surface: it keeps its shape when decimated."""
    c = sk.HEAD_C
    centre, radii = c + V(0.0, 0.024, 0.082), V(0.090, 0.108, 0.062)

    def fill(bm):
        bm_ellipsoid(bm, c + V(0.0, 0.022, 0.085), (0.0872, 0.1052, 0.0535), None, 40)
        bm_ellipsoid(bm, c + V(0.004, 0.030, 0.104), (0.0705, 0.0855, 0.0455), None, 32)
    cap = organic('headwrap', fill, 0.0027, sm_iter=4, sm_fac=0.5)
    sub = cap.modifiers.new('sub', 'SUBSURF')                      # fine enough that the edge of a darker pass is not a staircase
    sub.subdivision_type, sub.levels = 'SIMPLE', 1
    apply_all(cap)
    axes = [Euler((radians(tx), radians(ty), 0.0)).to_matrix() @ V(0.0, 0.0, 1.0) for tx, ty, *_ in PASSES]

    def wound(p):
        """Height of the cloth over the dome at p, and whether the darker side shows there."""
        d = p - centre
        u = V(d.x / radii.x, d.y / radii.y, d.z / radii.z).normalized()
        best, shade = 0.0, False
        for k, (_, _, lat, half, height, side) in enumerate(PASSES):
            a = degrees(asin(clamp(u.dot(axes[k]), -1.0, 1.0)))
            s = (a - lat - 3.5 * noise.noise(u * 2.6 + V(k * 7.1, 0.0, 0.0))) / half
            if abs(s) < 1.0:
                crease = 0.0012 * sin(s * 8.5 + 3.0 * noise.noise(u * 4.0 + V(0.0, k * 3.3, 0.0))) * (half > 5.0)
                h = height * (1.0 - abs(s) ** 8) ** 0.35 + crease
                if h > best:
                    best, shade = h, side
        return best, shade

    me = cap.data
    nrm = [v.normal.copy() for v in me.vertices]
    for v, n in zip(me.vertices, nrm):
        v.co += n * (wound(v.co)[0] * smoothstep(c.z + 0.030, c.z + 0.052, v.co.z))
    me.update()
    me.materials.clear()
    me.materials.append(cloth)
    me.materials.append(dark)
    for poly in me.polygons:
        poly.material_index = 1 if wound(poly.center)[1] else 0
    gm.wrinkles(cap, amp=0.0010, freq=95.0, seed=27.0, gain=0.0)
    prof = [(1.440, 0.140, 0.110, 0.030), (1.500, 0.098, 0.106, 0.030), (1.560, 0.086, 0.106, 0.022), (1.625, 0.088, 0.108, 0.020), (1.705, 0.082, 0.102, 0.018)]
    rows, cols = 20, 41
    grid = []
    for i in range(rows):
        v = i / (rows - 1)
        row = []
        for j in range(cols):
            a = lerp(radians(20), radians(160), j / (cols - 1))          # 90 degrees = the back of the head
            bottom = lerp(1.505, 1.425, smoothstep(0.30, 1.0, sin(a))) + 0.022 * noise.noise(V(a * 6.0, 3.0, 0.0))
            z = lerp(1.700, bottom, v)
            rx, ry, cy = bd.catmull(prof, z)
            n = V(cos(a) / rx, sin(a) / ry, 0.0).normalized()
            fold = (0.0095 * sin(a * 13.0 + 3.0 * noise.noise(V(cos(a) * 3.0, z * 7.0, 1.0))) + 0.0045 * noise.noise(V(a * 9.0, z * 30.0, 4.0))) * smoothstep(0.05, 0.65, v)
            row.append((V(rx * cos(a), cy + ry * sin(a), z) + n * fold, n))
        grid.append(row)
    return [cap, gu.sheet('cowl_flap', cloth, grid, 0.0035)]


def sweatband(head, cloth):
    """A cloth rolled and tied round the brow, knotted behind with two short ends."""
    bvh = bvh_of(head)
    c = sk.HEAD_C + V(0, 0.016, 0.020)
    tilt = Euler((radians(-11.5), 0.0, 0.0)).to_matrix()

    def ring(lat, lift):
        pts = []
        for i in range(64):
            a = 2.0 * pi * i / 64
            d = tilt @ V(cos(a) * cos(lat), sin(a) * cos(lat), sin(lat))
            loc = bvh.ray_cast(c + d * 0.45, -d)[0]
            pts.append(loc + d * lift)
        return pts

    d = tilt @ V(0.0, cos(radians(11.5)), sin(radians(11.5)))
    k = bvh.ray_cast(c + d * 0.45, -d)[0] + d * 0.015

    def fill(bm):
        for lat, lift, r, wob in ((radians(8.5), 0.0070, 0.0074, 0.0), (radians(15.5), 0.0078, 0.0066, 1.9)):
            pts = ring(lat, lift)
            pts = [p + V(0.0, 0.0, 0.0016 * sin(i * 0.65 + wob)) for i, p in enumerate(pts)]
            for i in range(len(pts)):
                bm_capsule(bm, pts[i], pts[(i + 1) % len(pts)], r, r, seg=10)
        bm_ellipsoid(bm, k, (0.020, 0.013, 0.014), None, 14)
        for sx, ln in ((-1.0, 0.095), (1.0, 0.072)):
            bm_chain(bm, [k + V(sx * 0.007, 0.002, -0.006), k + V(sx * 0.020, 0.010, -ln * 0.5), k + V(sx * 0.027, 0.004, -ln)], [0.0062, 0.0055, 0.0036], 8)
    ob = organic('headwrap', fill, 0.0024, sm_iter=2, sm_fac=0.4)
    gm.wrinkles(ob, seed=30.0, amp=0.0012, gain=0.0, freq=110.0)
    assign(ob, cloth)
    return ob


def straw_material(name, color, light):
    """Plaited straw: coils a centimetre wide round the crown and out to the edge of the brim, each of short strands slanted the other way."""
    m = bpy.data.materials.new(name)
    nt = NT(m)
    p = nt.vmath('SUBTRACT', nt.obj, (0.0, 0.016, 0.0))
    x, y, z = nt.xyz(p)
    r = nt.math('SQRT', nt.math('ADD', nt.math('MULTIPLY', x, x), nt.math('MULTIPLY', y, y)))
    run = nt.math('DIVIDE', nt.math('SUBTRACT', r, z), 0.0105)
    coil = nt.math('FLOOR', run)
    across = nt.math('SINE', nt.math('MULTIPLY', nt.math('FRACT', run), pi))
    flip = nt.math('SUBTRACT', nt.math('MULTIPLY', nt.math('FLOORED_MODULO', coil, 2.0), 2.0), 1.0)
    strand = nt.math('SINE', nt.math('ADD', nt.math('MULTIPLY', nt.math('ARCTAN2', y, x), 120.0), nt.math('MULTIPLY', nt.math('MULTIPLY', run, flip), 5.0)))
    tone = nt.noise(nt.comb(coil, nt.math('MULTIPLY', nt.math('ARCTAN2', y, x), 6.0), 0.0), 0.9, 2.0, 0.6)
    col = nt.mix(nt.mr(strand, -0.5, 0.8, 0.0, 1.0), color, light)
    col = nt.mix(nt.mr(tone, 0.35, 0.65, 0.0, 0.55), col, tuple(c * 0.62 for c in color))
    col = nt.mix(nt.mr(across, 0.0, 0.55, 0.75, 0.0), col, tuple(c * 0.32 for c in color))
    stain = nt.mr(nt.noise(nt.obj, 14.0, 5.0, 0.6), 0.50, 0.74, 0.0, 0.7)
    col = nt.mix(stain, col, (0.060, 0.042, 0.022))
    height = nt.math('ADD', nt.math('MULTIPLY', across, 0.75), nt.math('MULTIPLY', strand, 0.25))
    nt.bsdf({'Base Color': col, 'Roughness': 0.66, 'Normal': nt.bump(height, 0.85, 0.0022), 'Specular IOR Level': 0.35, 'Sheen Weight': 0.2})
    return m


def straw_hat(straw, band, cord):
    """A wide sun hat of plaited straw, its brim dipping at the sides and behind, held by a cord under the chin."""
    c = sk.HEAD_C
    crown = gm.shell('hat', straw, c + V(0.0, 0.016, 0.088), (0.0885, 0.1045, 0.064), lambda p: p.z > c.z + 0.082, 0.0045, offset=0.0, seg=56, sub=1)
    rows, cols = 9, 73
    grid = []
    for i in range(rows):
        t = i / (rows - 1)
        row = []
        for j in range(cols):
            a = 2.0 * pi * j / (cols - 1)
            wob = noise.noise(V(cos(a) * 4.0, sin(a) * 4.0, 2.0))
            rx, ry = lerp(0.084, 0.198, t), lerp(0.100, 0.212, t)
            if i == rows - 1:
                rx, ry = rx + 0.006 * noise.noise(V(cos(a) * 23.0, sin(a) * 23.0, 7.0)), ry + 0.006 * noise.noise(V(cos(a) * 23.0, sin(a) * 23.0, 9.0))
            front = max(0.0, -sin(a))
            z = c.z + 0.090 - 0.034 * t * t + 0.024 * t * front + 0.007 * wob * t
            n = V(cos(a) * 0.34 * t, sin(a) * 0.34 * t, 1.0).normalized()
            row.append((V(rx * cos(a), 0.016 + ry * sin(a), z), n))
        grid.append(row)
    brim = gu.sheet('hatbrim', straw, grid, 0.0045)
    bm = bmesh.new()
    gm.bm_band(bm, 0.0, 0.016, c.z + 0.099, 0.0875, 0.1035, 0.015, 0.0040, seg=72)
    hb = gm.finish(bm, 'hatband', band)
    bm = bmesh.new()
    for s in (-1.0, 1.0):
        pts = [c + V(s * 0.087, 0.006, 0.076), c + V(s * 0.079, -0.006, -0.030), c + V(s * 0.056, -0.028, -0.097), c + V(s * 0.026, -0.054, -0.126), c + V(0.0, -0.062, -0.134)]
        gm.bm_ribbon(bm, pts, 0.0032, 0.0022, up=V(0, 0, 1))
    bm_sphere(bm, c + V(0.0, -0.064, -0.140), 0.0055, 8)
    ch_ = gm.finish(bm, 'chincord', cord, smooth=False)
    return [gu.rig(o, {'Head': 1.0}) for o in (crown, brim, hb, ch_)]


# ----------------------------------------------------------------------------- the three men
def build_hauler(name, P, L, head_only=False):
    parts = []
    t0 = [time.time()]

    def add(obs, group):
        for o in (obs if isinstance(obs, (list, tuple)) else [obs]):
            parts.append((o, group))
        print('[build] %-12s %-7s %.1fs' % (parts[-1][0].name, group, time.time() - t0[0]), flush=True)
        t0[0] = time.time()

    skin = ch.skin_material(L, P)
    hair = mats.hair('cabelo', color=L['hair'], light=L['hair_light'])
    leather = mats.leather('cuoio', L['leather'], wear=0.65)
    dark = mats.leather('cuoio_guanti', L['gloves'], wear=0.6)
    boot = mats.leather('bota', L['boots'], wear=0.55)
    rubber = mats.rubber('suola')
    iron = mats.surface('ferro', (0.090, 0.075, 0.058), rough=0.52, grain=(600.0, 0.4), fold=(60.0, 0.2), stain=0.6, dirt=0.2, wear=0.7)
    wood = mats.surface('legno', (0.080, 0.043, 0.019), rough=0.65, grain=(300.0, 0.6), stain=0.4)
    rope = mats.surface('corda', (0.300, 0.215, 0.112), rough=0.92, grain=(760.0, 1.0), fold=(150.0, 0.6), stain=0.45, dirt=0.45, pattern='twill', light=(0.410, 0.310, 0.170))
    trouser = mats.fabric('calzoni', L['trousers'], pattern='twill', stain=0.55, dirt=0.65)
    wrapm = mats.fabric('fasce', L['wraps'], grain=(300.0, 0.9), fold=(44.0, 0.5), stain=0.70, dirt=0.65)
    sashm = mats.fabric('fascia', L['sash'], grain=(260.0, 0.9), stain=0.55, dirt=0.35, sheen=0.35)
    eye = mats.eye_material(iris=L['iris'])

    style = L['hair_style']
    head = fc.build_head(P, subdiv=7 if head_only else 8, verbose=True)
    fc.paint(head, P, 'head', hr.hairline_tint(style))
    head.data.materials.append(skin)
    ears = fc.build_ears(P)
    fc.paint(ears, P, 'ears')
    ears.data.materials.append(skin)
    neck = trim_neck(gm.neck_skin(P, skin))
    fc.paint(neck, P, 'neck')
    add([head, ears, neck], 'skin')
    eyes = fc.build_eyes(P)
    for e in eyes:
        e.data.materials.append(eye)
    add(eyes, 'eyes')
    hi, lo = hr.hair(P, style, hair)
    add(hi, 'hair')
    if L.get('moustache'):
        add(hr.moustache(head, P, hair, **L['moustache']), 'hair')
    brow_hair = mats.hair('sopracciglia', color=L['brow_hair'], light=tuple(c * 2.4 for c in L['brow_hair'])) if 'brow_hair' in L else hair
    brows = hr.brows(head, P, brow_hair, **L.get('brows', {}))
    if name == 'anziano':
        brows = bushy(brows, 3.0)
    elif name == 'robusto':
        brows = bushy(brows, 5.0, lift=0.0004, ragged=0.0012)          # flat slabs read as drawn on
    add(brows, 'hair')
    if L.get('beard'):
        add(beard(head, P, hair, **L['beard']), 'hair')
    if L.get('beard_tail'):
        add(beard_tail(hair), 'hair')

    if name == 'anziano':
        linen = mats.fabric('lino', L['linen'], grain=(280.0, 1.0), fold=(40.0, 0.65), stain=0.62, dirt=0.45, light=L['linen_light'])
        trim = mats.fabric('bordo', L['trim'], pattern='twill', stain=0.45)
        cloth = mats.fabric('telo', L['head'], grain=(300.0, 1.0), fold=(50.0, 0.6), stain=0.45, dirt=0.10, light=L['head_light'])
        add(headcloth(cloth, mats.fabric('telo_scuro', tuple(c * 0.55 for c in L['head']), grain=(300.0, 1.0), fold=(50.0, 0.6), stain=0.40,
                                         dirt=0.10)), 'outfit')
        tunic = shirt(P, linen, 'jacket', g=0.018, sleeve_g=0.018, hem=0.885, amp=0.0018, seed=31.0)
        add(tunic, 'outfit')
        if head_only:
            return parts
        add(cuffs(P, trim, 0.018, 'cuff_tunic'), 'outfit')
        # the neck opening of the tunic: a V of darker hem, laced
        bm = bmesh.new()
        for s in (1.0, -1.0):
            pn = [gu.torso_pt(P, z, s * x, 0.018, off=0.0050) for x, z in ((0.054, 1.418), (0.036, 1.372), (0.018, 1.322), (0.002, 1.272))]
            gu.ribbon(bm, [p for p, n in pn], [n for p, n in pn], 0.017, 0.0050)
        for z in (1.385, 1.348, 1.310):
            x = 0.046 * (z - 1.272) / 0.146
            p0, n0 = gu.torso_pt(P, z, -x, 0.018, off=0.0078)
            p1, n1 = gu.torso_pt(P, z - 0.022, x * 0.55, 0.018, off=0.0078)
            gm.bm_ribbon(bm, [p0, p1], 0.0050, 0.0030, up=V(0, 0, 1))
        add(gm.finish(bm, 'lapel', trim, smooth=False), 'outfit')
        for nm, a0, a1, low, seed in (('robe_front_L', -pi / 2 - 0.04, -0.17, 0.540, 1.0), ('robe_front_R', -pi + 0.17, -pi / 2 + 0.04, 0.555, 2.0),
                                      ('robe_back_L', 0.17, pi / 2 + 0.04, 0.505, 3.0), ('robe_back_R', pi / 2 - 0.04, pi - 0.17, 0.520, 4.0)):
            add(panel(nm, linen, P, 0.020, a0, a1, low, seed, hem=trim), 'outfit')
        over, bvhs, belt_g, sash_g = None, [bvh_of(tunic)], 0.024, 0.036
        glove_cuff = 0.055
    elif name == 'robusto':
        linen = mats.fabric('tela', L['shirt'], grain=(300.0, 0.9), fold=(44.0, 0.6), stain=0.68, dirt=0.40, light=L['shirt_light'])
        jerkin = mats.leather('giubba', L['jerkin'], wear=0.75, stain=0.45)
        trim = mats.leather('laccio', L['trim'], wear=0.3)
        band = mats.fabric('benda', L['head'], grain=(300.0, 0.9), fold=(60.0, 0.5), stain=0.50, dirt=0.15, light=L['head_light'])
        add(sweatband(head, band), 'outfit')
        under = shirt(P, linen, 'jacket', g=0.014, sleeve_g=0.014, sleeve_end=0.37, hem=0.885, seed=41.0)
        add(under, 'outfit')
        over = vest(P, 'jerkin', jerkin, under, 0.0235, lace=trim)
        add(over, 'outfit')
        if head_only:
            return parts
        add(forearms(P, skin, 0.27), 'skin')
        add(bracers(P, leather, trim), 'outfit')
        bvhs, belt_g, sash_g = [bvh_of(under), bvh_of(over)], 0.031, 0.037
        glove_cuff = 0.022
    else:
        linen = mats.fabric('camicia', L['shirt'], pattern='twill', stain=0.50, dirt=0.35, light=L['shirt_light'])
        wais = mats.fabric('panciotto', L['vest'], pattern='twill', stain=0.55, dirt=0.35)
        trim = mats.fabric('cordone', L['trim'], stain=0.4)
        straw = straw_material('paglia', L['straw'], L['straw_light'])
        hatband = mats.fabric('nastro', L['straw_band'], stain=0.4)
        add(straw_hat(straw, hatband, trim), 'outfit')
        under = shirt(P, linen, 'jacket', g=0.014, sleeve_g=0.013, sleeve_end=0.565, hem=0.885, seed=51.0)
        add(under, 'outfit')
        add(gm.scarf(P, mats.fabric('fazzoletto', L['scarf'], grain=(260.0, 0.9), stain=0.40, sheen=0.35), turns=2, z0=1.446, tail=False, g=-0.002), 'outfit')
        over = vest(P, 'jerkin', wais, under, 0.0230, open_x=0.046)
        add(over, 'outfit')
        if head_only:
            return parts
        add(forearms(P, skin, 0.47), 'skin')
        add(bedroll(P, mats.fabric('coperta', L['bedroll'], grain=(200.0, 1.0), fold=(36.0, 0.7), stain=0.55, dirt=0.30), leather, 0.034), 'outfit')
        bvhs, belt_g, sash_g = [bvh_of(under), bvh_of(over)], 0.031, 0.037
        glove_cuff = 0.045

    add(trousers(P, trouser, mats.fabric('toppa', tuple(c * 0.66 for c in L['trousers']), pattern='twill', stain=0.5, dirt=0.5),
                 mats.fabric('filo', L['wraps'], stain=0.3)), 'outfit')
    add(leg_wraps(P, wrapm), 'outfit')
    add(gm.boots(P, boot, rubber, height=0.160, g=0.0012), 'outfit')
    add(boot_straps(P, leather, iron), 'outfit')
    add(gm.gloves(P, dark, cuff=glove_cuff, grow=0.0020), 'outfit')
    add(sash(P, sashm, sash_g), 'outfit')
    add(harness(P, leather, dark, iron, bvhs, belt_g), 'outfit')
    add(waterskin(P, mats.leather('otre', (0.120, 0.058, 0.024), wear=0.55), leather, wood), 'outfit')
    add(coil(P, rope), 'outfit')
    return parts


def build(name, head_only=False):
    P = bd.body_params(**SPEC[name]['body'])
    return build_hauler(name, P, LOOKS[name], head_only), P
