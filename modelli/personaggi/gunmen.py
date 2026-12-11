"""
The two kinds of human enemy: the dune raider (head wrapped in linen strips, brass goggles and breather, draped cowl and shoulder cape,
bandoliers, long panels) and the soldier (closed helmet with a lit visor, graphite suit with hard plates, power pack). They share the
skeleton, the pipeline and some garment patterns of the survivors. They show no skin, hair or eyes, so their texture sets are 'outfit'
(cloth, leather, rubber), 'armor' (hard parts: metallic in Unity) and, for the soldier, 'glow' (lit strips: emissive in Unity).
docs/game/gunmen.md

Parts that must follow bones in a way the rules of skeleton.py cannot guess (rigid plates, gear) carry a 'rig' property with their
weights (JSON), which export.py reads; parts whose name starts with 'robe' hang from the belt over the leg their name ends with (_L, _R),
those with 'cowl' from head to chest.
"""
import json
import random
from kit import *
import skeleton as sk
import body as bd
import garments as gm
import mats
from mathutils import Euler, noise

ORDER = ['predone', 'soldato']
SPEC = {
    'predone': dict(title='Il Predone', body=dict(shoulder=1.04, chest=1.03, waist=1.02, hips=1.0, arm=1.02, thigh=1.02, neck=1.05)),
    'soldato': dict(title='Il Soldato', body=dict(shoulder=1.07, chest=1.07, waist=1.0, hips=1.0, arm=1.07, thigh=1.05, neck=1.1)),
}
RES = {'predone': {'outfit': 2048, 'armor': 1024}, 'soldato': {'outfit': 2048, 'armor': 2048, 'glow': 256}}
METAL = {'predone': 0.7, 'soldato': 0.5}          # metalness of the 'armor' set in Unity (a mask constant: colour is baked without it)
# tighter triangle counts than the survivors (several of them are on screen at once)
BUDGET = {p: {'jacket': 6000, 'trousers': 4200, 'boots': 2400, 'glove_L': 1200, 'glove_R': 1200, 'headwrap': 2200, 'scarf': 1300,
              'hoses': 1500, 'collar': 1200, 'cowl_hood': 2600, 'capelet': 2400} for p in ORDER}


# ----------------------------------------------------------------------------- helpers
def rig(ob, weights):
    """The part follows these bones with these weights (rigid plates and gear), whatever its shape."""
    ob['rig'] = json.dumps(weights)
    return ob


def bevel(ob, width=0.0022, seg=2):
    m = ob.modifiers.new('bev', 'BEVEL')
    m.width, m.segments, m.limit_method, m.angle_limit = width, seg, 'ANGLE', radians(38)
    apply_all(ob)
    ob.data.shade_smooth()
    ob.data.set_sharp_from_angle(angle=radians(42))
    return ob


def side_of(s):
    return (lambda v: v) if s == 'L' else sk.mirror


def torso_pt(P, z, x, g, back=False, off=0.0):
    """Point of the front (or back) of the torso at height z and lateral offset x, inflated by g, pushed out by off; and the normal."""
    rx, ry, cy = bd.torso_section(z, P, g)
    x = clamp(x, -rx * 0.97, rx * 0.97)
    s = sqrt(max(0.0, 1.0 - (x / rx) ** 2))
    sy = 1.0 if back else -1.0
    n = V(x / (rx * rx), sy * s / ry, 0.0).normalized()
    return V(x, cy + sy * ry * s, z) + n * off, n


def torso_grid(P, z0, z1, width, g, off, rows=9, cols=17, back=False):
    grid = []
    for i in range(rows):
        z = lerp(z0, z1, i / (rows - 1))
        w = width(z) if callable(width) else width
        row = []
        for j in range(cols):
            x = lerp(-w, w, j / (cols - 1))
            row.append(torso_pt(P, z, x, g, back, off(x, z) if callable(off) else off))
        grid.append(row)
    return grid


def limb_grid(a, b, t0, t1, radius, ang0, ang1, front, rows=8, cols=11):
    """Points and normals on a tube from a to b, between the fractions t0 and t1, from ang0 to ang1 degrees around the 'front' side."""
    d = (b - a).normalized()
    f = (front - d * front.dot(d)).normalized()
    s = d.cross(f).normalized()
    grid = []
    for i in range(rows):
        t = lerp(t0, t1, i / (rows - 1))
        c, r = a.lerp(b, t), radius(t)
        row = []
        for j in range(cols):
            ang = radians(lerp(ang0, ang1, j / (cols - 1)))
            n = f * cos(ang) + s * sin(ang)
            row.append((c + n * r, n))
        grid.append(row)
    return grid


def lifted(grid, h):
    return [[(p + n * h, n) for p, n in row] for row in grid]


def sheet(name, mat, grid, thick, smooth=True):
    """A closed slab over a grid of (point, outward normal): plates and cloth flaps."""
    bm = bmesh.new()
    inner = [[bm.verts.new(p) for p, n in row] for row in grid]
    outer = [[bm.verts.new(p + n * thick) for p, n in row] for row in grid]
    R, C = len(grid), len(grid[0])
    for i in range(R - 1):
        for j in range(C - 1):
            bm.faces.new((outer[i][j], outer[i][j + 1], outer[i + 1][j + 1], outer[i + 1][j]))
            bm.faces.new((inner[i][j], inner[i + 1][j], inner[i + 1][j + 1], inner[i][j + 1]))
    for j in range(C - 1):
        bm.faces.new((inner[0][j], inner[0][j + 1], outer[0][j + 1], outer[0][j]))
        bm.faces.new((inner[R - 1][j + 1], inner[R - 1][j], outer[R - 1][j], outer[R - 1][j + 1]))
    for i in range(R - 1):
        bm.faces.new((inner[i + 1][0], inner[i][0], outer[i][0], outer[i + 1][0]))
        bm.faces.new((inner[i][C - 1], inner[i + 1][C - 1], outer[i + 1][C - 1], outer[i][C - 1]))
    return gm.finish(bm, name, mat, smooth)


def ribbon(bm, pts, nrms, width, thick, closed=False):
    """Flat strip along pts with its own normal at every point (cloth wrapped on a surface, straps, panel lines)."""
    n = len(pts)
    rows = []
    for i in range(n):
        t = (pts[(i + 1) % n] - pts[(i - 1) % n]) if closed else (pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)])
        t.normalize()
        nr = nrms[i]
        side = t.cross(nr).normalized()
        rows.append([bm.verts.new(pts[i] + side * sx * width / 2 + nr * sn * thick / 2) for sx, sn in ((-1, -1), (1, -1), (1, 1), (-1, 1))])
    for i in range(n if closed else n - 1):
        a, b = rows[i], rows[(i + 1) % n]
        for k in range(4):
            bm.faces.new((a[k], a[(k + 1) % 4], b[(k + 1) % 4], b[k]))
    if not closed:
        bm.faces.new(rows[0][::-1])
        bm.faces.new(rows[-1])


def line(name, mat, pts_nrms, width, thick, closed=False):
    bm = bmesh.new()
    ribbon(bm, [p for p, n in pts_nrms], [n for p, n in pts_nrms], width, thick, closed)
    return gm.finish(bm, name, mat, smooth=False)


def wrap_strip(bm, bvh, centre, tilt, lat, width, thick, lift, seg=44, a0=0.0, a1=2 * pi):
    """A strip wound around 'centre' on the surface of bvh: the circle at latitude lat, tilted by 'tilt'."""
    closed = a1 - a0 >= 2 * pi - 1e-3
    pts, nrms = [], []
    for i in range(seg if closed else seg + 1):
        a = lerp(a0, a1, i / seg)
        d = tilt @ V(cos(a) * cos(lat), sin(a) * cos(lat), sin(lat))
        loc, n, _, _ = bvh.ray_cast(centre + d * 0.45, -d)
        if loc is None:
            continue
        if n.dot(d) < 0:
            n = -n
        pts.append(loc + n * lift)
        nrms.append(n)
    if len(pts) > 2:
        ribbon(bm, pts, nrms, width, thick, closed)


def limb_band(bm, c, axis, r, width, thick, seg=18, tilt=0.0, spin=0.0):
    """A low band around a limb: rectangular section, a few segments."""
    axis = axis.normalized()
    q = axis.to_track_quat('Z', 'Y').to_matrix()
    if tilt:
        q = Matrix.Rotation(tilt, 3, axis.orthogonal().normalized()) @ q
    rings = []
    for i in range(seg):
        a = 2 * pi * i / seg + spin
        n = V(cos(a), sin(a), 0.0)
        rings.append([bm.verts.new(c + q @ (n * (r + o) + V(0.0, 0.0, dz))) for o, dz in ((0.0, -width / 2), (0.0, width / 2), (thick, width / 2), (thick, -width / 2))])
    for i in range(seg):
        a, b = rings[i], rings[(i + 1) % seg]
        for k in range(4):
            bm.faces.new((a[k], b[k], b[(k + 1) % 4], a[(k + 1) % 4]))


def waist_band(bm, P, z, g, height, thick, slant=0.0, seg=56):
    """A band around the waist, following the torso section; 'slant' raises one hip and lowers the other."""
    rings = []
    for i in range(seg):
        a = 2 * pi * i / seg
        zz = z + slant * cos(a)
        rx, ry, cy = bd.torso_section(zz, P, g)
        n = V(cos(a) / rx, sin(a) / ry, 0.0).normalized()
        p = V(rx * cos(a), cy + ry * sin(a), zz)
        rings.append([bm.verts.new(p + n * o + V(0, 0, dz)) for o, dz in ((0.0, -height / 2), (0.0, height / 2), (thick, height / 2), (thick, -height / 2))])
    for i in range(seg):
        a, b = rings[i], rings[(i + 1) % seg]
        for k in range(4):
            bm.faces.new((a[k], b[k], b[(k + 1) % 4], a[(k + 1) % 4]))


def bm_cone(bm, a, b, ra, rb, seg=10):
    d = b - a
    M = Matrix.Translation((a + b) / 2) @ d.to_track_quat('Z', 'Y').to_matrix().to_4x4()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=seg, radius1=ra, radius2=rb, depth=d.length, matrix=M)


def thigh_r(P, t):
    return lerp(0.092, 0.062, t) * P['thigh']


def shin_r(P, t):
    return (lerp(0.062, 0.060, t / 0.3) if t < 0.3 else lerp(0.060, 0.040, (t - 0.3) / 0.7)) * P['thigh']


def forearm_r(P, t):
    return lerp(0.040, 0.030, t) * P['arm']


def upper_cloth(P, mat, name, g, sleeve_g, hem=0.86, flare=None, amp=0.0016, voxel=0.0045, seed=1.0):
    """Torso and sleeves as one solid, without the zip and pockets of the survivors' jacket."""
    def fill(bm):
        bd.torso_fill(bm, P, grow=g, top=1.445, bottom=hem, flare=flare)
        for s in ('L', 'R'):
            bd.arm_fill(bm, s, P, grow=sleeve_g, shoulder_r=0.047)
    ob = organic(name, fill, voxel, sm_iter=3, sm_fac=0.4)
    gm.wrinkles(ob, seed=seed, amp=amp)
    assign(ob, mat)
    return ob


def painted_plate(name, paint, bare=(0.19, 0.195, 0.20), rough=0.44, wear=1.0):
    """Painted armour: blotches, grime in the hollows, paint chipped on the edges and fine scratches down to the metal."""
    m = bpy.data.materials.new(name)
    nt = NT(m)
    x, y, z = nt.xyz(nt.obj)
    big = nt.noise(nt.obj, 9.0, 5.0, 0.55)
    col = nt.mix(nt.mr(big, 0.34, 0.66, 0.0, 1.0), tuple(c * 0.74 for c in paint), tuple(min(1.0, c * 1.26) for c in paint))
    ao = nt.ao(0.030)
    col = nt.mix(nt.mr(ao, 0.2, 0.95, 0.0, 1.0), nt.mix(0.6, col, (0.008, 0.008, 0.009)), col)
    grime = nt.mr(nt.noise(nt.obj, 15.0, 6.0, 0.62), 0.52, 0.75, 0.0, 0.75)
    col = nt.mix(grime, col, (0.040, 0.029, 0.019))
    low = nt.mr(z, 0.05, 0.75, 0.55, 0.0)
    col = nt.mix(nt.math('MULTIPLY', low, nt.mr(nt.noise(nt.obj, 30.0, 4.0, 0.6), 0.35, 0.65, 0.3, 1.0)), col, (0.075, 0.055, 0.035))
    slant = nt.comb(nt.math('ADD', x, nt.math('MULTIPLY', z, 0.55)), y, z)
    scr = nt.mr(nt.noise(nt.vmath('MULTIPLY', slant, (640.0, 640.0, 34.0)), 1.0, 2.0, 0.5), 0.668, 0.692, 0.0, 1.0)
    scr = nt.math('MULTIPLY', scr, nt.mr(nt.noise(nt.obj, 23.0, 3.0, 0.5), 0.50, 0.62, 0.0, 1.0))
    edge_ao = nt.node('ShaderNodeAmbientOcclusion', inside=True, only_local=True, samples=16)
    edge_ao.inputs['Distance'].default_value = 0.0045
    edge = nt.mr(edge_ao.outputs['AO'], 0.45, 0.85, 1.0, 0.0)
    chips = nt.math('MULTIPLY', edge, nt.mr(nt.noise(nt.obj, 170.0, 3.0, 0.65), 0.47, 0.57, 0.0, 1.0))
    worn = nt.math('MULTIPLY', nt.math('MAXIMUM', scr, chips, clamp=True), wear, clamp=True)
    col = nt.mix(worn, col, bare)
    h = nt.math('ADD', nt.math('MULTIPLY', nt.noise(nt.obj, 650.0, 4.0, 0.6), 0.22), nt.math('MULTIPLY', worn, -0.35))
    nrm = nt.bump(h, 1.0, 0.0018)
    r = nt.mixf(nt.mr(grime, 0.0, 0.75, 0.0, 1.0), rough, min(1.0, rough + 0.28))
    r = nt.mixf(worn, r, max(0.05, rough - 0.14))
    nt.bsdf({'Base Color': col, 'Roughness': r, 'Normal': nrm, 'Specular IOR Level': 0.5})
    return m


# ----------------------------------------------------------------------------- the dune raider
# the cowl: height, half width, half depth, centre y, half angle of the opening for the face (radians)
COWL = [(1.452, 0.178, 0.140, 0.022, 0.62), (1.490, 0.134, 0.126, 0.028, 0.82), (1.530, 0.109, 0.123, 0.030, 1.00),
        (1.575, 0.113, 0.131, 0.030, 1.16), (1.630, 0.119, 0.135, 0.026, 1.20), (1.690, 0.117, 0.133, 0.022, 1.12),
        (1.735, 0.109, 0.127, 0.022, 1.00), (1.765, 0.094, 0.109, 0.026, 0.76), (1.786, 0.060, 0.072, 0.032, 0.32),
        (1.798, 0.010, 0.014, 0.035, 0.00)]


def cowl(cloth):
    rows, cols = 30, 44
    grid, left, right = [], [], []
    for i in range(rows):
        z = lerp(COWL[0][0], COWL[-1][0], i / (rows - 1))
        rx, ry, cy, h = bd.catmull(COWL, z)
        row = []
        for j in range(cols):
            a = lerp(-pi / 2 + h, 1.5 * pi - h, j / (cols - 1))
            n = V(cos(a) / max(rx, 0.01), sin(a) / max(ry, 0.01), 0.0).normalized()
            n = V(n.x, n.y, smoothstep(1.72, 1.80, z) * 1.8).normalized()
            fold = 0.0058 * sin(a * 7.0 + 1.6 * sin(z * 24.0)) * smoothstep(1.765, 1.66, z) + 0.0030 * noise.noise(V(a * 2.2, z * 26.0, 4.0))
            row.append((V(rx * cos(a), cy + ry * sin(a), z) + n * fold, n))
        grid.append(row)
        left.append(row[0][0])
        right.append(row[-1][0])
    hood = sheet('cowl_hood', cloth, grid, 0.0050)
    bm = bmesh.new()
    edge = left + right[::-1][1:]
    bm_chain(bm, edge, [0.0062] * len(edge), 8)
    hem = gm.finish(bm, 'cowl_hem', cloth)
    return [hood, hem]


def raider_head(P, linen, linen_dark, hoodcloth, leather, brass, rust, iron, lens):
    parts = []

    def fill(bm):
        bm_ellipsoid(bm, (0, 0.012, 1.655), (0.090, 0.107, 0.114), seg=32)
        bm_ellipsoid(bm, (0, -0.028, 1.578), (0.068, 0.072, 0.062), seg=24)
        bm_capsule(bm, (0, 0.004, 1.49), (0, -0.012, 1.57), 0.062, 0.060, seg=18)
    base = organic('headwrap', fill, 0.004, sm_iter=5, sm_fac=0.5)
    gm.wrinkles(base, amp=0.0018, freq=70.0, seed=7.0, gain=0.0)
    assign(base, linen_dark)
    parts.append((base, 'outfit'))
    bvh = bvh_of(base)
    c = V(0.0, 0.0, 1.632)
    rng = random.Random(23)
    bm = bmesh.new()
    # (tilt about X, tilt about Y, latitude, width, layer)
    bands = [(0, 0, 45, 0.029, 1), (6, -9, 30, 0.026, 2), (-4, 11, 17, 0.024, 1), (3, 2, 5, 0.021, 0), (-5, -4, -16, 0.025, 1),
             (8, 7, -28, 0.024, 2), (-9, -12, -41, 0.027, 1), (2, 0, -55, 0.029, 0), (24, 31, 24, 0.021, 3), (-18, -34, 21, 0.020, 4),
             (66, 8, 2, 0.025, 0), (-58, -12, 18, 0.023, 2), (14, -22, -35, 0.018, 3), (-12, 26, -22, 0.017, 3), (9, 4, 60, 0.027, 0),
             (-30, 6, 38, 0.019, 3), (4, -3, -9, 0.015, 1), (-6, 8, -49, 0.022, 2)]
    for k, (tx, ty, lat, w, layer) in enumerate(bands):
        tilt = Euler((radians(tx), radians(ty), rng.uniform(-0.3, 0.3))).to_matrix()
        wrap_strip(bm, bvh, c, tilt, radians(lat), w, 0.0028, 0.0015 + 0.0010 * layer)
    wraps = gm.finish(bm, 'wraps', linen)
    gm.wrinkles(wraps, amp=0.0012, freq=95.0, seed=9.0, gain=0.0)
    parts.append((wraps, 'outfit'))
    # goggles: two brass tubes with dark lenses on a leather pad, a strap around the head
    strap = bmesh.new()
    wrap_strip(strap, bvh, c, Matrix.Identity(3), radians(4.0), 0.018, 0.0042, 0.0064)
    pads = bmesh.new()
    tubes = bmesh.new()
    glass = bmesh.new()
    front = {}
    for sx in (-1, 1):
        x, z = sx * 0.034, 1.642
        loc = bvh.ray_cast(V(x, -0.40, z), V(0, 1, 0))[0]
        y = loc.y if loc is not None else -0.092
        d = V(sx * 0.13, -1.0, 0.0).normalized()
        o = V(x, y, z)
        gm.bm_cyl(pads, o - d * 0.006, o + d * 0.007, 0.0292, 18)
        gm.bm_cyl(tubes, o + d * 0.002, o + d * 0.032, 0.0220, 20)
        bm_ring(tubes, o + d * 0.032, d, 0.0197, 0.0042, seg=24, rseg=8)
        bm_ring(tubes, o + d * 0.012, d, 0.0222, 0.0024, seg=24, rseg=6)
        gm.bm_cyl(glass, o + d * 0.028, o + d * 0.033, 0.0180, 20)
        side = d.cross(V(0, 0, 1)).normalized()
        for k in range(5):
            a = radians(72 * k + 20)
            bm_sphere(tubes, o + d * 0.0355 + (side * cos(a) + V(0, 0, 1) * sin(a)) * 0.0197, 0.0026, 6)
        front[sx] = o + d * 0.014
    bm_box(tubes, (front[-1] + front[1]) / 2, (0.030, 0.007, 0.008))
    parts.append((gm.finish(strap, 'gogglestrap', leather), 'outfit'))
    parts.append((gm.finish(pads, 'gogglepads', leather), 'outfit'))
    parts.append((gm.finish(tubes, 'goggles', brass), 'armor'))
    parts.append((gm.finish(glass, 'lenses', lens), 'armor'))
    # breather: a slotted iron mouthpiece, two canisters and ribbed hoses running to the back of the neck
    loc = bvh.ray_cast(V(0.0, -0.40, 1.566), V(0, 1, 0))[0]
    ym = loc.y if loc is not None else -0.095
    box = bmesh.new()
    bm_box(box, (0.0, ym - 0.008, 1.5645), (0.050, 0.028, 0.040))
    bm_box(box, (0.0, ym - 0.002, 1.5885), (0.022, 0.022, 0.016))
    parts.append((bevel(gm.finish(box, 'respirator', rust, smooth=False), 0.0075, 2), 'armor'))
    cans = bmesh.new()
    for sx in (-1, 1):
        a, b = V(sx * 0.025, ym - 0.004, 1.557), V(sx * 0.064, ym - 0.006, 1.541)
        gm.bm_cyl(cans, a, b, 0.0168, 14)
        d = (b - a).normalized()
        for t in (0.40, 0.70, 0.99):
            bm_ring(cans, a.lerp(b, t), d, 0.0168, 0.0024, seg=18, rseg=6)
    parts.append((gm.finish(cans, 'canisters', iron), 'armor'))
    slats = bmesh.new()
    for k in (-1.5, -0.5, 0.5, 1.5):
        bm_box(slats, (k * 0.0100, ym - 0.0235, 1.562), (0.0040, 0.0050, 0.026 - abs(k) * 0.003))
    for sx in (-1, 1):
        bm_sphere(slats, (sx * 0.0185, ym - 0.0215, 1.5795), 0.0032, 8)
    parts.append((gm.finish(slats, 'slats', iron, smooth=False), 'armor'))
    hoses = bmesh.new()
    for sx in (-1, 1):
        pts = [V(sx * 0.066, ym - 0.006, 1.540), V(sx * 0.088, -0.044, 1.514), V(sx * 0.086, 0.020, 1.482), V(sx * 0.052, 0.084, 1.456)]
        bm_chain(hoses, pts, [0.0082] * len(pts), 10)
        for i in range(len(pts) - 1):
            seg = pts[i + 1] - pts[i]
            for k in range(1, int(seg.length / 0.013)):
                bm_ring(hoses, pts[i] + seg.normalized() * 0.013 * k, seg.normalized(), 0.0086, 0.0019, seg=12, rseg=5)
    parts.append((gm.finish(hoses, 'hoses', leather), 'outfit'))
    # short horn-like pins around the brow
    pins = bmesh.new()
    for d, ln in ((V(0.0, -0.70, 0.71), 0.042), (V(0.48, -0.62, 0.60), 0.035), (V(-0.48, -0.62, 0.60), 0.035),
                  (V(0.76, -0.62, 0.22), 0.028), (V(-0.76, -0.62, 0.22), 0.028)):
        d.normalize()
        loc, n, _, _ = bvh.ray_cast(c + d * 0.45, -d)
        if loc is None:
            continue
        gm.bm_cyl(pins, loc - d * 0.004, loc + d * 0.010, 0.0115, 12)
        bm_cone(pins, loc + d * 0.007, loc + d * (0.010 + ln), 0.0080, 0.0010, 10)
    parts.append((gm.finish(pins, 'pins', iron, smooth=False), 'armor'))
    for ob in cowl(hoodcloth):
        parts.append((ob, 'outfit'))
    return parts


# the shoulder cape: height, half width, half depth
CAPE = [(1.170, 0.212, 0.176), (1.300, 0.262, 0.166), (1.370, 0.286, 0.160), (1.400, 0.276, 0.151), (1.430, 0.252, 0.141),
        (1.460, 0.198, 0.122), (1.486, 0.122, 0.098), (1.508, 0.078, 0.076)]


def cape(cloth):
    rows, cols = 18, 72
    grid = []
    for i in range(rows):
        v = i / (rows - 1)          # 0 at the neck, 1 at the ragged edge
        row = []
        for j in range(cols):
            a = -pi / 2 + 2 * pi * j / (cols - 1)
            s, c = sin(a), cos(a)
            bottom = lerp(1.292, 1.185, smoothstep(-1.0, 1.0, s))
            bottom = lerp(bottom, 1.372, abs(c) ** 3)
            bottom += 0.026 * noise.noise(V(cos(a) * 7.0, sin(a) * 7.0, 1.3)) + 0.012 * noise.noise(V(cos(a) * 21.0, sin(a) * 21.0, 5.0))
            z = lerp(1.508, bottom, v)
            rx, ry = bd.catmull(CAPE, z)
            e = 2.0 / 2.35
            p = V(rx * abs(c) ** e * (1.0 if c >= 0 else -1.0), 0.008 + ry * abs(s) ** e * (1.0 if s >= 0 else -1.0), z)
            n = V(c / rx, s / ry, 0.0).normalized()
            n = V(n.x, n.y, smoothstep(1.41, 1.51, z) * 1.5).normalized()
            fold = (0.0085 * sin(a * 12.0 + 2.2 * noise.noise(V(c * 3.0, s * 3.0, z * 6.0))) + 0.0040 * noise.noise(V(c * 11.0, s * 11.0, z * 30.0))) * smoothstep(0.05, 0.55, v)
            row.append((p + n * fold, n))
        grid.append(row)
    return sheet('capelet', cloth, grid, 0.0052)


# the panels hanging from the belt: height, half width, half depth
SKIRT = [(0.480, 0.172, 0.130), (0.600, 0.182, 0.135), (0.750, 0.199, 0.141), (0.900, 0.216, 0.153), (0.978, 0.194, 0.151)]


def hip_panel(name, cloth, a0, a1, bottom, seed, lift=0.0, cols=8):
    """One hanging panel. The names end in _L or _R: each follows its own leg (export.robe_weights), so a stride opens the robe instead of
    pulling the thigh through it. Two halves that meet overlap a little, the second one 'lift' metres further out."""
    rows = 15
    grid = []
    for i in range(rows):
        tz = i / (rows - 1)
        row = []
        for j in range(cols):
            a = lerp(a0, a1, j / (cols - 1))
            low = bottom + 0.032 * noise.noise(V(a * 5.0, seed, 0.5)) + 0.017 * noise.noise(V(a * 17.0, 1.0, seed))
            z = lerp(0.978, low, tz)
            rx, ry = bd.catmull(SKIRT, z)
            rx, ry = rx + lift, ry + lift
            n = V(cos(a) / rx, sin(a) / ry, 0.0).normalized()
            fold = (0.0085 * sin(a * 19.0 + seed * 2.0 + z * 9.0) + 0.0040 * noise.noise(V(a * 9.0, z * 14.0, seed))) * smoothstep(0.0, 0.45, tz)
            row.append((V(rx * cos(a), 0.005 + ry * sin(a), z) + n * fold, n))
        grid.append(row)
    return sheet(name, cloth, grid, 0.0048)


def raider(P):
    linen = mats.fabric('benda', (0.235, 0.168, 0.092), grain=(300.0, 0.9), fold=(44.0, 0.6), stain=0.70, dirt=0.30, light=(0.34, 0.26, 0.16))
    linen_dark = mats.fabric('benda_scura', (0.092, 0.062, 0.034), grain=(300.0, 0.8), stain=0.60, dirt=0.30)
    hoodcloth = mats.fabric('cappuccio', (0.118, 0.080, 0.043), grain=(260.0, 0.9), fold=(36.0, 0.6), stain=0.60, dirt=0.30, light=(0.165, 0.116, 0.064))
    tunic = mats.fabric('tunica', (0.122, 0.082, 0.043), pattern='twill', stain=0.62, dirt=0.60, light=(0.17, 0.12, 0.068))
    cloak = mats.fabric('mantello', (0.058, 0.037, 0.021), grain=(240.0, 0.9), fold=(40.0, 0.6), stain=0.55, dirt=0.55, light=(0.088, 0.060, 0.035))
    sash = mats.fabric('fascia', (0.120, 0.037, 0.017), grain=(260.0, 0.9), stain=0.55, dirt=0.40, light=(0.165, 0.060, 0.026))
    trousers = mats.fabric('calzoni', (0.068, 0.050, 0.032), pattern='twill', stain=0.50, dirt=0.65)
    leather = mats.leather('cuoio', (0.044, 0.022, 0.011), wear=0.70)
    glove = mats.leather('cuoio_scuro', (0.022, 0.014, 0.009), wear=0.55)
    sole = mats.rubber('suola')
    # hard parts are baked without metalness (a metal has no diffuse colour to bake): Unity gets it from the mask
    brass = mats.surface('ottone', (0.255, 0.160, 0.055), rough=0.40, grain=(700.0, 0.25), fold=(60.0, 0.1), stain=0.65, dirt=0.15, wear=0.45)
    rust = mats.surface('ruggine', (0.118, 0.068, 0.038), rough=0.60, grain=(520.0, 0.6), fold=(46.0, 0.35), stain=0.70, dirt=0.20, wear=0.55,
                        light=(0.165, 0.130, 0.105))
    iron = painted_plate('ferro', (0.050, 0.044, 0.038), bare=(0.20, 0.17, 0.13), rough=0.50)
    lens = mats.surface('vetro', (0.016, 0.011, 0.007), rough=0.06, grain=(900.0, 0.03), fold=(80.0, 0.02), stain=0.15, dirt=0.05)
    parts = raider_head(P, linen, linen_dark, hoodcloth, leather, brass, rust, iron, lens)

    def add(ob, group):
        parts.append((ob, group))
        return ob

    add(upper_cloth(P, tunic, 'jacket', g=0.019, sleeve_g=0.017, hem=0.85, flare=(0.12, 0.016), amp=0.0024, seed=12.0), 'outfit')
    add(gm.scarf(P, linen_dark, name='scarf', turns=3, z0=1.446, tail=False, g=0.002), 'outfit')
    # crossed lapels
    bm = bmesh.new()
    for sx, o in ((1, 0.0075), (-1, 0.0100)):
        path = [(sx * 0.088, 1.418), (sx * 0.062, 1.34), (sx * 0.030, 1.25), (-sx * 0.012, 1.15), (-sx * 0.060, 1.05), (-sx * 0.080, 0.99)]
        pn = [torso_pt(P, z, x, 0.019, off=o) for x, z in path]
        ribbon(bm, [p for p, n in pn], [n for p, n in pn], 0.048, 0.0065)
    add(gm.finish(bm, 'lapel', cloak), 'outfit')
    # bandolier from the right shoulder to the left hip, front and back, with its rounds
    bm = bmesh.new()
    rounds = bmesh.new()
    tips = bmesh.new()
    diag = [(-0.108, 1.420), (-0.072, 1.345), (-0.030, 1.265), (0.015, 1.185), (0.060, 1.105), (0.105, 1.040), (0.132, 1.010)]
    for back in (False, True):
        pn = [torso_pt(P, z, x, 0.019, back=back, off=0.018) for x, z in diag]
        ribbon(bm, [p for p, n in pn], [n for p, n in pn], 0.047, 0.0072)
        if back:
            continue
        for k in range(2, 16):
            t = k / 18.0 * (len(pn) - 1)
            i = min(int(t), len(pn) - 2)
            f = t - i
            p = pn[i][0].lerp(pn[i + 1][0], f)
            n = pn[i][1].lerp(pn[i + 1][1], f).normalized()
            along = (pn[i + 1][0] - pn[i][0]).normalized()
            across = n.cross(along).normalized()
            if across.z < 0:
                across = -across
            q = p + n * 0.0088
            gm.bm_cyl(rounds, q - across * 0.022, q + across * 0.014, 0.0064, 8)
            bm_cone(tips, q + across * 0.014, q + across * 0.029, 0.0053, 0.0012, 8)
    add(gm.finish(bm, 'bandolier', leather), 'outfit')
    add(gm.finish(rounds, 'cartridges', brass, smooth=False), 'armor')
    add(gm.finish(tips, 'cartridgetips', iron, smooth=False), 'armor')
    add(cape(cloak), 'outfit')
    # long panels from the belt down to the knees, split so the legs can swing
    add(hip_panel('robe_front_R', tunic, -pi / 2 - 0.80, -pi / 2 + 0.07, 0.525, 1.0), 'outfit')
    add(hip_panel('robe_front_L', tunic, -pi / 2 - 0.07, -pi / 2 + 0.80, 0.525, 1.0, lift=0.0065), 'outfit')
    add(hip_panel('robe_back_L', cloak, pi / 2 - 0.78, pi / 2 + 0.07, 0.495, 2.0), 'outfit')
    add(hip_panel('robe_back_R', cloak, pi / 2 - 0.07, pi / 2 + 0.78, 0.495, 2.0, lift=0.0065), 'outfit')
    add(hip_panel('robe_side_L', hoodcloth, -0.54, 0.54, 0.615, 3.0), 'outfit')
    add(hip_panel('robe_side_R', hoodcloth, pi - 0.54, pi + 0.54, 0.640, 4.0), 'outfit')
    # a rust-coloured sash wound twice, one end hanging
    bm = bmesh.new()
    waist_band(bm, P, 1.040, 0.027, 0.036, 0.0070, slant=0.012)
    waist_band(bm, P, 1.012, 0.030, 0.034, 0.0070, slant=-0.015)
    folded = gm.finish(bm, 'sash', sash)
    add(folded, 'outfit')
    bm = bmesh.new()
    tail = [V(-0.092, -0.150, 1.020), V(-0.108, -0.168, 0.930), V(-0.118, -0.171, 0.820), V(-0.116, -0.166, 0.715), V(-0.122, -0.160, 0.640)]
    gm.bm_ribbon(bm, tail, 0.056, 0.0070, up=V(1, 0, 0))
    ob = gm.finish(bm, 'robe_tail_R', sash)
    add(ob, 'outfit')
    # wide belt, buckle and pouches
    bm = bmesh.new()
    waist_band(bm, P, 0.968, 0.0330, 0.044, 0.0075)
    add(rig(gm.finish(bm, 'belt', leather), {'Hips': 0.75, 'Spine': 0.25}), 'outfit')
    bm = bmesh.new()
    p, n = torso_pt(P, 0.968, 0.030, 0.033, off=0.011)
    bm_box(bm, p, (0.052, 0.010, 0.046), gm.ZR(atan2(n.x, -n.y)))
    add(rig(bevel(gm.finish(bm, 'buckle', brass, smooth=False), 0.0030), {'Hips': 0.75, 'Spine': 0.25}), 'armor')
    bm = bmesh.new()
    for x, back, w, h in ((0.118, False, 0.052, 0.074), (-0.140, False, 0.044, 0.062), (0.060, True, 0.075, 0.062), (-0.085, True, 0.050, 0.070)):
        p, n = torso_pt(P, 0.935, x, 0.036, back=back, off=0.024)
        R = gm.ZR(atan2(n.x, -n.y))
        bm_box(bm, p, (w, 0.034, h), R)
        bm_box(bm, p + n * 0.0045 + V(0, 0, h * 0.36), (w * 1.07, 0.038, h * 0.36), R)
    add(rig(bevel(gm.finish(bm, 'pouches', leather, smooth=False), 0.0065), {'Hips': 1.0}), 'outfit')
    for o in gm.trousers(P, trousers, leather, g=0.020, name='trousers', patches=False):
        add(o, 'outfit')
    for o in gm.boots(P, leather, sole, height=0.215, g=0.004):
        add(o, 'outfit')
    # boot straps, cloth wound around shins and forearms
    rng = random.Random(41)
    straps = bmesh.new()
    legs = bmesh.new()
    arms = bmesh.new()
    for s in ('L', 'R'):
        m = side_of(s)
        kn, an = m(sk.J['knee']), m(sk.J['ankle'])
        up = (kn - an).normalized()
        limb_band(straps, an + up * 0.205, up, 0.0625, 0.024, 0.0075, 22)
        limb_band(straps, an + up * 0.090, up, 0.0600, 0.016, 0.0075, 22, 0.14)
        for k in range(8):
            t = 0.16 + k * 0.052 + rng.uniform(-0.010, 0.010)
            limb_band(legs, kn.lerp(an, t), an - kn, shin_r(P, t) + 0.0192 + rng.uniform(0.0, 0.0034), rng.uniform(0.020, 0.032), 0.0032, 18, rng.uniform(-0.19, 0.19), rng.uniform(0, 1))
        for t, tilt in ((0.28, 0.46), (0.43, -0.40)):
            limb_band(legs, kn.lerp(an, t), an - kn, shin_r(P, t) + 0.0232, 0.017, 0.0030, 20, tilt)
        el, wr = m(sk.J['elbow']), m(sk.J['wrist'])
        for k in range(8):
            t = 0.20 + k * 0.096 + rng.uniform(-0.016, 0.016)
            limb_band(arms, el.lerp(wr, t), wr - el, forearm_r(P, t) + 0.0165 + rng.uniform(0.0, 0.0030), rng.uniform(0.019, 0.031), 0.0032, 16, rng.uniform(-0.20, 0.20), rng.uniform(0, 1))
        for t, tilt in ((0.42, 0.50), (0.66, -0.46)):
            limb_band(arms, el.lerp(wr, t), wr - el, forearm_r(P, t) + 0.0205, 0.015, 0.0028, 18, tilt)
    add(gm.finish(straps, 'wrap_boot', leather), 'outfit')
    add(gm.finish(legs, 'wrap_shin', linen_dark), 'outfit')
    add(gm.finish(arms, 'cuff_wrap', linen), 'outfit')
    for o in gm.gloves(P, glove, cuff=0.055, grow=0.0022):
        add(o, 'outfit')
    # a rolled blanket across the small of the back and a flask on the hip
    bm = bmesh.new()
    bm_capsule(bm, (-0.140, 0.172, 1.108), (0.140, 0.172, 1.126), 0.046, 0.046, seg=18)
    roll = gm.finish(bm, 'bag', cloak)
    gm.wrinkles(roll, amp=0.0030, freq=60.0, seed=17.0, gain=0.0)
    add(rig(roll, {'Spine': 0.6, 'Chest': 0.4}), 'outfit')
    bm = bmesh.new()
    for x in (-0.088, 0.088):
        limb_band(bm, V(x, 0.172, 1.117), V(1, 0, 0), 0.047, 0.022, 0.0058, 18)
    add(rig(gm.finish(bm, 'bagstraps', leather), {'Spine': 0.6, 'Chest': 0.4}), 'outfit')
    bm = bmesh.new()
    bm_ellipsoid(bm, (0.226, 0.030, 0.875), (0.026, 0.047, 0.060), None, 22)
    gm.bm_cyl(bm, V(0.228, 0.030, 0.928), V(0.230, 0.030, 0.958), 0.011, 12)
    add(rig(gm.finish(bm, 'flask', rust), {'Hips': 0.6, 'Thigh_L': 0.4}), 'armor')
    return parts


# ----------------------------------------------------------------------------- the soldier
HELMET = [  # z, half width, front y, back y
    (1.522, 0.050, -0.064, 0.046), (1.548, 0.073, -0.098, 0.075), (1.580, 0.087, -0.110, 0.094), (1.612, 0.095, -0.105, 0.110),
    (1.642, 0.099, -0.104, 0.119), (1.674, 0.102, -0.111, 0.122), (1.716, 0.096, -0.098, 0.116), (1.752, 0.079, -0.075, 0.097),
    (1.778, 0.052, -0.048, 0.068), (1.792, 0.018, -0.016, 0.028),
]


def helmet_pt(z, a, grow=0.0, n=2.5):
    """Point of the helmet at height z and angle a around it (-pi/2 is the front), pushed out by grow; and the outward normal."""
    w, yf, yb = bd.catmull(HELMET, z)
    c, s = cos(a), sin(a)
    x = (w + grow) * abs(c) ** (2.0 / n) * (1.0 if c >= 0 else -1.0)
    ay = (yb + grow) if s >= 0 else (-yf + grow)
    y = ay * abs(s) ** (2.0 / n) * (1.0 if s >= 0 else -1.0)
    nz = smoothstep(1.70, 1.79, z) * 1.6 if z > 1.70 else 0.0
    nv = V(x / max(w, 1e-3) ** 2, y / max(abs(ay), 1e-3) ** 2, 0.0).normalized()
    return V(x, y, z), V(nv.x, nv.y, nz).normalized()


def helmet_grid(z0, z1, half_angle, grow, rows=6, cols=33, centre=-pi / 2):
    return [[helmet_pt(lerp(z0, z1, i / (rows - 1)), centre + lerp(-half_angle, half_angle, j / (cols - 1)), grow) for j in range(cols)]
            for i in range(rows)]


def soldier_head(shellm, trim, accent, visor, glow):
    parts = []
    bm = bmesh.new()
    seg, rows = 60, 34
    rings = []
    for i in range(rows):
        z = lerp(HELMET[0][0], HELMET[-1][0], i / (rows - 1))
        rings.append([bm.verts.new(helmet_pt(z, 2 * pi * k / seg)[0]) for k in range(seg)])
    for i in range(rows - 1):
        a, b = rings[i], rings[i + 1]
        for k in range(seg):
            bm.faces.new((a[k], a[(k + 1) % seg], b[(k + 1) % seg], b[k]))
    bm.faces.new(rings[0][::-1])
    bm.faces.new(rings[-1])
    helm = gm.finish(bm, 'helmet', shellm)
    helm.data.set_sharp_from_angle(angle=radians(50))
    parts.append((helm, 'armor'))
    parts.append((sheet('visor_glass', visor, helmet_grid(1.616, 1.664, 1.28, 0.0008), 0.0040), 'armor'))
    parts.append((sheet('visor_glow', glow, helmet_grid(1.636, 1.645, 1.10, 0.0052, rows=3), 0.0016), 'glow'))
    # frame above and below the visor, ridge over the crown, plate behind the neck
    bm = bmesh.new()
    for z, w in ((1.6115, 0.011), (1.6690, 0.015)):
        pn = [helmet_pt(z, -pi / 2 + lerp(-1.38, 1.38, j / 36), 0.0040) for j in range(37)]
        ribbon(bm, [p for p, n in pn], [n for p, n in pn], w, 0.0085)
    pn = [helmet_pt(z, -pi / 2, 0.001) for z in (1.690, 1.712, 1.735, 1.755, 1.772, 1.787)]
    pn += [helmet_pt(z, pi / 2, 0.001) for z in (1.790, 1.776, 1.757, 1.734, 1.708, 1.680, 1.650)]
    ribbon(bm, [p for p, n in pn], [n for p, n in pn], 0.022, 0.0100)
    parts.append((bevel(gm.finish(bm, 'helm_frame', trim, smooth=False), 0.0018), 'armor'))
    nape = sheet('helm_nape', shellm, helmet_grid(1.512, 1.585, 0.95, 0.0058, rows=5, cols=21, centre=pi / 2), 0.0075)
    parts.append((bevel(nape), 'armor'))
    cheek = bmesh.new()
    for sx in (-1, 1):
        pn = [helmet_pt(z, -pi / 2 + sx * a, 0.0045) for z, a in ((1.604, 0.98), (1.585, 0.84), (1.566, 0.66), (1.552, 0.46), (1.545, 0.24))]
        ribbon(cheek, [p for p, n in pn], [n for p, n in pn], 0.017, 0.0085)
    parts.append((bevel(gm.finish(cheek, 'helm_cheek', trim, smooth=False), 0.0018), 'armor'))
    vents = bmesh.new()
    for k in range(-2, 3):
        p, n = helmet_pt(1.563, -pi / 2 + k * 0.115, 0.0016)
        bm_box(vents, p, (0.0050, 0.0075, 0.026 - abs(k) * 0.0035), gm.ZR(atan2(n.x, -n.y)))
    parts.append((gm.finish(vents, 'helm_vents', trim, smooth=False), 'armor'))
    # panel lines around the crown
    seams = bmesh.new()
    for sx in (-1, 1):
        pn = [helmet_pt(z, -pi / 2 + sx * a, 0.0012) for z, a in ((1.690, 1.05), (1.712, 1.22), (1.718, 1.55), (1.712, 1.95), (1.690, 2.35), (1.655, 2.62))]
        ribbon(seams, [p for p, n in pn], [n for p, n in pn], 0.0042, 0.0022)
    parts.append((gm.finish(seams, 'helm_seams', trim, smooth=False), 'armor'))
    # side modules and an antenna on the left one
    side = bmesh.new()
    for sx in (-1, 1):
        o = V(sx * 0.094, 0.020, 1.628)
        gm.bm_cyl(side, o, o + V(sx * 0.022, 0, 0), 0.0300, 18)
        gm.bm_cyl(side, o + V(sx * 0.022, 0, 0), o + V(sx * 0.029, 0, 0), 0.0170, 16)
        bm_box(side, o + V(sx * 0.013, 0.030, -0.004), (0.016, 0.040, 0.022))
    gm.bm_cyl(side, V(0.108, 0.040, 1.640), V(0.122, 0.082, 1.808), 0.0033, 8)
    bm_sphere(side, V(0.122, 0.082, 1.810), 0.0058, 8)
    parts.append((bevel(gm.finish(side, 'helm_side', trim, smooth=False), 0.0016, 1), 'armor'))
    dots = bmesh.new()
    gm.bm_cyl(dots, V(-0.1225, 0.020, 1.628), V(-0.1250, 0.020, 1.628), 0.0072, 14)
    for k in (0, 1):
        p, n = helmet_pt(1.690, -pi / 2 - 0.62 - k * 0.14, 0.0042)
        gm.bm_cyl(dots, p - n * 0.002, p + n * 0.0016, 0.0044, 10)
    parts.append((gm.finish(dots, 'helm_dots', glow), 'glow'))
    # a faded red band over the left of the crown
    pn = [helmet_pt(z, -pi / 2 + 0.52, 0.0022) for z in (1.682, 1.702, 1.722, 1.742, 1.760)]
    parts.append((line('helm_stripe', accent, pn, 0.020, 0.0030), 'armor'))
    return parts


def soldier(P):
    suit = mats.fabric('tuta', (0.0125, 0.0145, 0.019), pattern='twill', stain=0.30, dirt=0.55, rough=0.84, light=(0.019, 0.022, 0.028),
                       dirt_col=(0.030, 0.023, 0.015))
    suit2 = mats.fabric('calzoni', (0.021, 0.023, 0.026), pattern='twill', stain=0.40, dirt=0.65, rough=0.88, dirt_col=(0.040, 0.030, 0.019))
    shellm = painted_plate('piastra', (0.046, 0.052, 0.062))
    trim = painted_plate('profilo', (0.016, 0.018, 0.022), bare=(0.11, 0.115, 0.12), rough=0.50, wear=0.8)
    accent = painted_plate('segno', (0.27, 0.033, 0.016), rough=0.50)
    visor = mats.surface('visiera', (0.012, 0.015, 0.020), rough=0.07, grain=(900.0, 0.02), fold=(80.0, 0.01), stain=0.12, dirt=0.05)
    leather = mats.leather('guanto', (0.016, 0.016, 0.018), wear=0.45)
    webbing = mats.fabric('cinghia', (0.040, 0.046, 0.034), grain=(200.0, 1.0), stain=0.45, dirt=0.35)
    boot = mats.leather('stivale', (0.018, 0.016, 0.015), wear=0.6)
    rubber = mats.rubber('gomma')
    glow = flat_material('luce', (0.035, 0.62, 0.86), 0.35)
    parts = soldier_head(shellm, trim, accent, visor, glow)

    def add(ob, group):
        parts.append((ob, group))
        return ob

    add(upper_cloth(P, suit, 'jacket', g=0.008, sleeve_g=0.008, hem=0.87, amp=0.0013, seed=21.0), 'outfit')
    bm = bmesh.new()
    for i, (z, R, r) in enumerate(((1.452, 0.072, 0.0135), (1.477, 0.068, 0.0125), (1.502, 0.065, 0.0120), (1.526, 0.062, 0.0105))):
        bm_ring(bm, (0, -0.002 - 0.002 * i, z), (0, 0, 1), R, r, seg=36, rseg=8, squash=0.93)
    add(gm.finish(bm, 'collar', rubber), 'outfit')
    for o in gm.trousers(P, suit2, suit2, g=0.012, top=1.055, name='trousers', patches=False):
        add(o, 'outfit')
    for o in gm.boots(P, boot, rubber, height=0.215, g=0.004):
        add(o, 'outfit')
    for o in gm.gloves(P, leather, cuff=0.045, grow=0.0022):
        add(o, 'outfit')
    # chest, belly and back plates
    torso_rig = {'UpperChest': 0.72, 'Chest': 0.28}

    def chest_w(z):
        return bd.catmull([(1.222, 0.092), (1.268, 0.122), (1.340, 0.130), (1.372, 0.112), (1.402, 0.074)], z)[0]

    def ridge(x, z):
        return 0.010 + 0.011 * (1.0 - smoothstep(0.0, 0.060, abs(x))) + 0.004 * smoothstep(1.30, 1.35, z)

    def on_chest(path, h=0.0128):
        return [torso_pt(P, z, x, 0.008, off=ridge(x, z) + h) for x, z in path]
    add(rig(bevel(sheet('chestplate', shellm, torso_grid(P, 1.222, 1.402, chest_w, 0.008, ridge, rows=10, cols=19), 0.012, smooth=False), 0.0030), torso_rig), 'armor')
    add(rig(line('chest_seam', trim, on_chest([(-0.104, 1.350), (-0.066, 1.318), (-0.030, 1.284), (0.0, 1.262), (0.030, 1.284), (0.066, 1.318), (0.104, 1.350)]), 0.0045, 0.0022), torso_rig), 'armor')
    add(rig(line('chest_seam_low', trim, on_chest([(-0.080, 1.240), (-0.040, 1.238), (0.0, 1.237), (0.040, 1.238), (0.080, 1.240)]), 0.0040, 0.0022), torso_rig), 'armor')
    add(rig(line('chest_mark', accent, on_chest([(-0.105 + 0.015 * k, 1.368) for k in range(5)]), 0.014, 0.0028), torso_rig), 'armor')
    bm = bmesh.new()
    for x, z in ((-0.100, 1.385), (0.100, 1.385), (-0.082, 1.232), (0.082, 1.232), (-0.118, 1.300), (0.118, 1.300)):
        p, n = on_chest([(x, z)], 0.0130)[0]
        bm_sphere(bm, p, 0.0042, 8)
    add(rig(gm.finish(bm, 'chest_rivets', trim), torso_rig), 'armor')
    bm = bmesh.new()
    for k in range(3):
        p, n = on_chest([(0.052 + 0.014 * k, 1.322)], 0.0125)[0]
        bm_box(bm, p, (0.0080, 0.0042, 0.0080), gm.ZR(atan2(n.x, -n.y)))
    add(rig(gm.finish(bm, 'glow_chest', glow, smooth=False), torso_rig), 'glow')
    for i, (z0, z1, w, wr) in enumerate(((1.150, 1.208, 0.083, {'Chest': 0.75, 'Spine': 0.25}), (1.078, 1.136, 0.092, {'Spine': 0.85, 'Chest': 0.15}))):
        add(rig(bevel(sheet(f'abplates_{i}', trim, torso_grid(P, z0, z1, w, 0.008, 0.009, rows=4, cols=15), 0.0095, smooth=False), 0.0025), wr), 'armor')
    add(rig(bevel(sheet('backplate', shellm, torso_grid(P, 1.130, 1.398, lambda z: 0.098 + 0.030 * smoothstep(1.13, 1.30, z) - 0.034 * smoothstep(1.34, 1.40, z), 0.008, 0.010, rows=11, cols=17, back=True), 0.011, smooth=False), 0.0030), torso_rig), 'armor')
    # power pack on the back, with a cable to the helmet
    pack_rig = {'UpperChest': 0.55, 'Chest': 0.45}
    bm = bmesh.new()
    bm_box(bm, (0.0, 0.178, 1.252), (0.158, 0.072, 0.225))
    bm_box(bm, (0.0, 0.205, 1.298), (0.100, 0.030, 0.095))
    for sx in (-1, 1):
        gm.bm_cyl(bm, V(sx * 0.098, 0.172, 1.155), V(sx * 0.098, 0.172, 1.345), 0.0235, 16)
        gm.bm_cyl(bm, V(sx * 0.098, 0.172, 1.345), V(sx * 0.098, 0.172, 1.368), 0.0115, 12)
    for k in range(4):
        bm_box(bm, (0.0, 0.2150, 1.160 + 0.017 * k), (0.110, 0.0050, 0.0062))
    add(rig(bevel(gm.finish(bm, 'backpack', trim, smooth=False), 0.0045), pack_rig), 'armor')
    bm = bmesh.new()
    for sx in (-1, 1):
        bm_box(bm, (sx * 0.030, 0.2215, 1.298), (0.0090, 0.0030, 0.062))
        bm_box(bm, (sx * 0.098, 0.1962, 1.250), (0.0065, 0.0030, 0.100))
    add(rig(gm.finish(bm, 'glow_back', glow, smooth=False), pack_rig), 'glow')
    bm = bmesh.new()
    cable = [V(0.062, 0.196, 1.362), V(0.098, 0.168, 1.432), V(0.112, 0.112, 1.500), V(0.110, 0.070, 1.568), V(0.104, 0.048, 1.606)]
    bm_chain(bm, cable, [0.0072] * len(cable), 9)
    add(gm.finish(bm, 'cowl_cable', rubber), 'outfit')
    # harness over the shoulders, belt and pouches
    bm = bmesh.new()
    for sx in (-1, 1):
        pn = [torso_pt(P, z, sx * x, 0.008, off=0.007) for z, x in ((0.995, 0.060), (1.09, 0.068), (1.19, 0.074), (1.29, 0.080), (1.385, 0.080))]
        pn += [(V(sx * 0.080, -0.050, 1.456), V(0, -0.45, 0.9).normalized()), (V(sx * 0.082, 0.002, 1.476), V(0, 0, 1)), (V(sx * 0.080, 0.052, 1.458), V(0, 0.45, 0.9).normalized())]
        pn += [torso_pt(P, z, sx * x, 0.008, back=True, off=0.007) for z, x in ((1.385, 0.078), (1.29, 0.080), (1.19, 0.070), (1.09, 0.064), (0.995, 0.058))]
        ribbon(bm, [p for p, n in pn], [n for p, n in pn], 0.030, 0.0065)
    add(gm.finish(bm, 'harness', webbing, smooth=False), 'outfit')
    belt_rig = {'Hips': 0.7, 'Spine': 0.3}
    bm = bmesh.new()
    waist_band(bm, P, 0.975, 0.0165, 0.052, 0.0085)
    add(rig(gm.finish(bm, 'belt', webbing), belt_rig), 'outfit')
    pouches = bmesh.new()
    for x, back, w in ((-0.122, False, 0.046), (-0.068, False, 0.046), (0.095, False, 0.058), (-0.080, True, 0.070), (0.070, True, 0.070)):
        p, n = torso_pt(P, 0.945, x, 0.018, back=back, off=0.019)
        R = gm.ZR(atan2(n.x, -n.y))
        bm_box(pouches, p, (w, 0.034, 0.068), R)
        bm_box(pouches, p + n * 0.0045 + V(0, 0, 0.026), (w * 1.07, 0.038, 0.024), R)
    add(rig(bevel(gm.finish(pouches, 'pouches', webbing, smooth=False), 0.0055), {'Hips': 1.0}), 'outfit')
    bm = bmesh.new()
    p, n = torso_pt(P, 0.975, 0.0, 0.0165, off=0.0125)
    bm_box(bm, p, (0.060, 0.012, 0.044))
    add(rig(bevel(gm.finish(bm, 'buckle', shellm, smooth=False), 0.0030), belt_rig), 'armor')
    bm = bmesh.new()
    p, n = torso_pt(P, 0.975, 0.0, 0.0165, off=0.0192)
    bm_box(bm, p, (0.026, 0.0030, 0.0060))
    add(rig(gm.finish(bm, 'glow_belt', glow, smooth=False), belt_rig), 'glow')
    # limbs: pauldrons, forearm guards, thigh plates, knees, shins, toe caps
    for s in ('L', 'R'):
        m = side_of(s)
        sx = 1.0 if s == 'L' else -1.0
        sh, el, wr = m(sk.J['shoulder']), m(sk.J['elbow']), m(sk.J['wrist'])
        hip, kn, an = m(sk.J['hip']), m(sk.J['knee']), m(sk.J['ankle'])
        centre = sh + V(sx * 0.014, 0.0, 0.004)
        rot = Euler((0.0, radians(sx * 33.0), 0.0)).to_matrix()
        up = rot @ V(0, 0, 1)

        def keep(p, centre=centre, up=up):
            return (p - centre).dot(up) > -0.010
        shoulder_rig = {f'UpperArm_{s}': 0.68, 'UpperChest': 0.32}
        pl = gm.shell(f'pauldron_{s}', shellm, centre, (0.082 * P['arm'], 0.083 * P['arm'], 0.068 * P['arm']), keep, thick=0.0085, offset=1.0, rot=rot, seg=28, sub=0)
        add(rig(bevel(pl, 0.0028), shoulder_rig), 'armor')
        for k, (lean, mat, w) in enumerate(((26, accent if s == 'L' else trim, 0.016), (-12, trim, 0.0045))):
            pts, nrms = [], []
            for i in range(13):
                a = radians(-95 + 190 * i / 12)
                nn = V(sx * sin(radians(lean)), sin(a), cos(a) * cos(radians(lean))).normalized()
                local = V(nn.x * 0.082, nn.y * 0.083, nn.z * 0.068) * P['arm']
                pts.append(centre + rot @ (local * 1.115))
                nrms.append((rot @ nn).normalized())
            bm = bmesh.new()
            ribbon(bm, pts, nrms, w, 0.0038)
            add(rig(gm.finish(bm, f'pauldron_mark{k}_{s}', mat), shoulder_rig), 'armor')
        out = V(sx, -0.45, 0.25).normalized()

        def guard_r(t):
            return forearm_r(P, t) + 0.0105
        guard = sheet(f'guard_{s}', shellm, limb_grid(el, wr, 0.24, 0.86, guard_r, -118, 118, out), 0.0085, smooth=False)
        add(rig(bevel(guard, 0.0024), {f'LowerArm_{s}': 1.0}), 'armor')
        add(rig(line(f'guard_seam_{s}', trim, [(p + n * 0.0092, n) for p, n in (row[3] for row in limb_grid(el, wr, 0.27, 0.83, guard_r, -118, 118, out))], 0.0040, 0.0022), {f'LowerArm_{s}': 1.0}), 'armor')
        add(rig(line(f'glow_arm_{s}', glow, [(p + n * 0.0094, n) for p, n in (row[5] for row in limb_grid(el, wr, 0.40, 0.68, guard_r, -118, 118, out))], 0.0052, 0.0020), {f'LowerArm_{s}': 1.0}), 'glow')
        elbow = bmesh.new()
        limb_band(elbow, el.lerp(wr, 0.045), wr - el, forearm_r(P, 0.05) + 0.0100, 0.030, 0.0070, 18)
        add(rig(bevel(gm.finish(elbow, f'elbow_{s}', trim, smooth=False), 0.0020, 1), {f'LowerArm_{s}': 0.6, f'UpperArm_{s}': 0.4}), 'armor')
        front = V(sx * 0.18, -1.0, 0.0).normalized()

        def thigh_pr(t):
            return thigh_r(P, t) + 0.0165
        thigh = sheet(f'thighplate_{s}', shellm, limb_grid(hip, kn, 0.27, 0.78, thigh_pr, -66, 66, front), 0.0105, smooth=False)
        add(rig(bevel(thigh, 0.0028), {f'Thigh_{s}': 1.0}), 'armor')
        grid = limb_grid(hip, kn, 0.62, 0.66, thigh_pr, -62, 62, front, rows=3)
        add(rig(line(f'thigh_seam_{s}', trim, [(p + n * 0.0112, n) for p, n in grid[1]], 0.0050, 0.0022), {f'Thigh_{s}': 1.0}), 'armor')
        grid = limb_grid(hip, kn, 0.32, 0.46, thigh_pr, -48, -44, front, rows=7, cols=3)
        add(rig(line(f'thigh_mark_{s}', accent if s == 'R' else trim, [(row[1][0] + row[1][1] * 0.0112, row[1][1]) for row in grid], 0.011, 0.0022), {f'Thigh_{s}': 1.0}), 'armor')
        bm = bmesh.new()
        grid = limb_grid(hip, kn, 0.31, 0.74, thigh_pr, -56, 56, front, rows=2, cols=2)
        for row in grid:
            for p, n in row:
                bm_sphere(bm, p + n * 0.0112, 0.0038, 8)
        add(rig(gm.finish(bm, f'thigh_rivets_{s}', trim), {f'Thigh_{s}': 1.0}), 'armor')
        kc = kn + V(0.0, -(shin_r(P, 0.0) + 0.0185), -0.004)

        def keepk(p, kc=kc):
            return p.y < kc.y + 0.004
        knee_rig = {f'Shin_{s}': 0.65, f'Thigh_{s}': 0.35}
        knee = gm.shell(f'knee_{s}', trim, kc, (0.046, 0.026, 0.056), keepk, thick=0.0070, offset=1.0, seg=22, sub=0)
        add(rig(bevel(knee, 0.0022), knee_rig), 'armor')
        bm = bmesh.new()
        gm.bm_cyl(bm, kc + V(0, -0.0315, 0.004), kc + V(0, -0.0345, 0.004), 0.0075, 12)
        add(rig(gm.finish(bm, f'glow_knee_{s}', glow, smooth=False), knee_rig), 'glow')

        def shin_pr(t):
            return shin_r(P, t) + 0.0150
        shinp = sheet(f'shinplate_{s}', shellm, limb_grid(kn, an, 0.16, 0.74, shin_pr, -82, 82, V(0.0, -1.0, 0.0)), 0.0095, smooth=False)
        add(rig(bevel(shinp, 0.0026), {f'Shin_{s}': 1.0}), 'armor')
        grid = limb_grid(kn, an, 0.19, 0.71, shin_pr, -2, 2, V(0.0, -1.0, 0.0), rows=9, cols=3)
        add(rig(line(f'shin_seam_{s}', trim, [(row[1][0] + row[1][1] * 0.0102, row[1][1]) for row in grid], 0.0085, 0.0024), {f'Shin_{s}': 1.0}), 'armor')
        bm = bmesh.new()
        limb_band(bm, kn.lerp(an, 0.30), an - kn, shin_r(P, 0.30) + 0.0145, 0.014, 0.0050, 22)
        limb_band(bm, kn.lerp(an, 0.62), an - kn, shin_r(P, 0.62) + 0.0145, 0.014, 0.0050, 22)
        add(rig(gm.finish(bm, f'shin_straps_{s}', webbing, smooth=False), {f'Shin_{s}': 1.0}), 'outfit')
        tc = an + V(0.0, -0.132, -0.047)

        def keept(p, tc=tc):
            return p.z > tc.z - 0.004 and p.y < tc.y + 0.040
        toe = gm.shell(f'toecap_{s}', trim, tc, (0.058, 0.068, 0.043), keept, thick=0.0055, offset=1.0, seg=22, sub=0)
        add(rig(bevel(toe, 0.0018, 1), {f'Foot_{s}': 1.0}), 'armor')
    # holster on the right thigh
    m = side_of('R')
    hip, kn = m(sk.J['hip']), m(sk.J['knee'])
    c = hip.lerp(kn, 0.40)
    bm = bmesh.new()
    bm_box(bm, c + V(-(thigh_r(P, 0.4) + 0.030), -0.004, 0.0), (0.030, 0.064, 0.150))
    bm_box(bm, c + V(-(thigh_r(P, 0.4) + 0.034), 0.008, 0.090), (0.026, 0.040, 0.040))
    add(rig(bevel(gm.finish(bm, 'holster', trim, smooth=False), 0.0055), {'Thigh_R': 1.0}), 'armor')
    bm = bmesh.new()
    for t in (0.27, 0.54):
        limb_band(bm, hip.lerp(kn, t), kn - hip, thigh_r(P, t) + 0.0135, 0.022, 0.0055, 22)
    add(rig(gm.finish(bm, 'holsterstraps', webbing, smooth=False), {'Thigh_R': 1.0}), 'outfit')
    return parts


BUILDERS = {'predone': raider, 'soldato': soldier}


def build(name, head_only=False):
    """The high-poly parts as (object, group) pairs, and the body parameters."""
    P = bd.body_params(**SPEC[name]['body'])
    t = time.time()
    parts = BUILDERS[name](P)
    if head_only:
        parts = [(o, g) for o, g in parts if o.data.vertices and max(v.co.z for v in o.data.vertices) > 1.50]
    print('[build] %s: %d parts in %.1fs' % (name, len(parts), time.time() - t), flush=True)
    return parts, P
