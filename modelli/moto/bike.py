"""
The bikes of the track mode (Blender 4.5, headless): the chassis that every style shares (wheels, fork, swing arm, frame, engine, exhaust) and the
bodywork of each style: 0 superbike, 1 supersport, 2 naked roadster.

A bike is a Gun of the weapons' hard-surface kit (modelli/armi/kit.py): primitives drawn in a part and a role. A part is an object of the file with its
origin at the pivot of the node of the game's rig that moves it, a role is a material name that the game turns into one of its own:

  part   pivot                moves with
  body   the origin           the whole bike (it leans and pitches): frame, engine, exhaust, the bodywork, the seat, the screen, the lights
  swing  the swing arm pivot  the swing arm (a little turn with the shock): the arm, the chain
  rear   the rear axle        the rear wheel (it spins): tyre, rim, disc, sprocket
  steer  the steering head    the fork, the bars, the front mudguard (they turn); the headlamp of the naked bike
  front  the front axle       the front wheel (it spins, and rises and falls with the fork): tyre, rim, discs

Roles: paint and paint2 (the livery), frame, metal, steel, titan, engine, black, carbon, seat, glass (the mirrors), smoke (the windscreen), gold, caliper, grip, chain, radiator, tyre, lens, tailglass, taillight,
rim (the rim, spokes and hub with the livery's own finish), discF and discR (the drilled brake discs).
Axes and constants are those of geom.py (x right, y forward, z up, metres); docs/engineering/track-models.md explains the pipeline.
"""
import os, sys
import struct
from bisect import bisect_right
from itertools import accumulate
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from geom import *

K = load_armikit()


# ----------------------------------------------------------------------------- shapes
def spl(vals, t):
    """Catmull-Rom through a list of numbers, at the parameter t (0 .. len - 1)."""
    n = len(vals)
    i = max(0, min(int(t), n - 2))
    u = t - i
    p0, p1, p2, p3 = vals[max(i - 1, 0)], vals[i], vals[i + 1], vals[min(i + 2, n - 1)]
    return 0.5 * (2 * p1 + (p2 - p0) * u + (2 * p0 - 5 * p1 + 4 * p2 - p3) * u * u + (3 * p1 - p0 - 3 * p2 + p3) * u ** 3)


def rrsec(hw, hwt, zb, zt, rb, rt, seg=2):
    """A rounded trapezoid in (x, z), counter-clockwise: half width hw at the bottom and hwt at the top, the corners rounded with rb below and rt above and
    made of seg segments each (with 40 degrees of smoothing limit a 45-degree facet is a hard edge: the bodywork of a sport bike is flat panels and chamfers)."""
    hh = zt - zb
    rb = max(min(rb, hw - 1e-4, hh / 2 - 1e-4), 1e-4)
    rt = max(min(rt, hwt - 1e-4, hh / 2 - 1e-4), 1e-4)
    out = []
    for cx, cz, r, a0 in ((hwt - rt, zt - rt, rt, 0), (-(hwt - rt), zt - rt, rt, 90), (-(hw - rb), zb + rb, rb, 180), (hw - rb, zb + rb, rb, 270)):
        for k in range(seg + 1):
            a = radians(a0 + 90.0 * k / seg)
            out.append((cx + r * cos(a), cz + r * sin(a)))
    return out


def rr_rings(rows, per=3, seg=2):
    """rows: (y, hw, hwt, zb, zt, rb, rt), in ascending y. Smooth between the rows: [(y, section)] for Gun.loft."""
    cols = list(zip(*rows))
    out = []
    for k in range((len(rows) - 1) * per + 1):
        t = k / per
        v = [spl(c, t) for c in cols]
        zb, zt = v[3], max(v[4], v[3] + 0.006)
        hw = max(v[1], 0.003)
        out.append((v[0], rrsec(hw, clamp(v[2], 0.002, hw), zb, zt, max(v[5], 0.001), max(v[6], 0.001), seg)))
    return out

def rpoly(pts, radii, seg=2):
    """A convex polygon in (x, z), counter-clockwise, with every corner rounded by a quadratic arc of seg + 1 points: whatever the corners, the same number of points, so that
    the sections of a loft can be blended into each other."""
    n = len(pts)
    out = []
    for i in range(n):
        p = Vector(pts[i])
        a = Vector(pts[i - 1]) - p
        b = Vector(pts[(i + 1) % n]) - p
        la, lb = a.length, b.length
        a.normalize()
        b.normalize()
        th = acos(clamp(a.dot(b), -0.9999, 0.9999))
        d = min(radii[i] / max(math.tan(th / 2), 1e-4), 0.45 * la, 0.45 * lb)
        A, B = p + a * d, p + b * d
        for k in range(seg + 1):
            t = k / seg
            q = A * (1 - t) ** 2 + p * (2 * t * (1 - t)) + B * (t * t)
            out.append((q.x, q.y))
    return out


HEX_COLS = 10                                       # a row of a flank loft: (y, hwb, hwm, hwt, zb, zm, zt, rb, rm, rt)


def hex_outline(v, seg=2):
    """The section of a flank loft for the blended values v of a row: a bottom edge (half width hwb, height zb), a shoulder (hwm at zm: the widest place, where the side has
    its crease) and a top edge (hwt at zt); rb, rm and rt round the corners of the bottom, of the shoulder and of the top."""
    y, hwb, hwm, hwt, zb, zm, zt, rb, rm, rt = v
    zt = max(zt, zb + 0.012)
    zm = clamp(zm, zb + 0.004, zt - 0.004)
    hwm = max(hwm, 0.004)
    hwb, hwt = clamp(hwb, 0.002, hwm), clamp(hwt, 0.002, hwm)
    rb, rm, rt = max(rb, 0.001), max(rm, 0.001), max(rt, 0.001)
    return rpoly([(hwt, zt), (-hwt, zt), (-hwm, zm), (-hwb, zb), (hwb, zb), (hwm, zm)], [rt, rt, rm, rb, rb, rm], seg)


def hex_values(rows, t):
    return [spl([r[c] for r in rows], t) for c in range(HEX_COLS)]


def hex_rings(rows, per=3, seg=2):
    """rows: (y, hwb, hwm, hwt, zb, zm, zt, rb, rm, rt). Smooth between the rows (a Catmull-Rom of every column): [(y, section)] for Gun.loft."""
    out = []
    for k in range((len(rows) - 1) * per + 1):
        v = hex_values(rows, k / per)
        out.append((v[0], hex_outline(v, seg)))
    return out


def outline_at(rings, y):
    """Interpolate between the actual loft rings, in order from nose to tail."""
    for (a, front), (b, rear) in zip(rings, rings[1:]):
        if y >= b:
            t = clamp((y - b) / (a - b), 0.0, 1.0)
            return [(rx + (fx - rx) * t, rz + (fz - rz) * t) for (fx, fz), (rx, rz) in zip(front, rear)]
    return rings[-1][1]


def flank_x(rows, y, z):
    """The x of the right flank of a flank loft at the distance y and the height z (the vents, the mirrors' stalks and the gills sit on it)."""
    pts = outline_at(rows, y)
    xs = []
    for i in range(len(pts)):
        (x0, z0), (x1, z1) = pts[i], pts[(i + 1) % len(pts)]
        if (z0 - z) * (z1 - z) <= 0 and z0 != z1:
            xs.append(x0 + (x1 - x0) * (z - z0) / (z1 - z0))
    return max(xs) if xs else 0.0


def flank(rows, y, z, sd):
    """Where a plate lies on the flank (side sd, +1 right, -1 left): (its centre, the Euler degrees that lay it on the surface)."""
    x = flank_x(rows, y, z)
    dxdy = (flank_x(rows, y + 0.03, z) - flank_x(rows, y - 0.03, z)) / 0.06
    dxdz = (flank_x(rows, y, z + 0.03) - flank_x(rows, y, z - 0.03)) / 0.06
    return V(sd * x, y, z), (0, sd * degrees(math.atan(dxdz)), sd * -degrees(math.atan(dxdy)))


def seam(g, rings, path):
    """Recess a narrow gap into each flank, with a dark seal below each cut."""
    dense = []
    for (y0, z0), (y1, z1) in zip(path[:-1], path[1:]):
        n = max(1, math.ceil(math.hypot(y1 - y0, z1 - z0) / 0.012))
        dense += [(y0 + (y1 - y0) * k / n, z0 + (z1 - z0) * k / n) for k in range(n)]
    dense.append(tuple(path[-1]))
    points = [(flank_x(rings, y, z), y, z) for y, z in dense]
    for sd in (-1, 1):
        pipe(g, 'paint', [V(sd * (x + 0.0004), y, z) for x, y, z in points],
             0.0040, 0.00185, n=8, seg=1, cut=True)
        pipe(g, 'black', [V(sd * (x - 0.0029), y, z) for x, y, z in points],
             0.00055, 0.0011, n=6, seg=1)


def ring_seam(g, rings, y):
    """Cut the nose joint with a closed collar and set its seal into the recess."""
    for role, cut, half_width, inner, outer in (
        ('paint', True, 0.00165, -0.0039, 0.0031),
        ('black', False, 0.00105, -0.0036, -0.0020),
    ):
        bm = g._bm(role, cut)
        n0 = len(bm.faces)
        loops = []
        for dy, depth in ((-half_width, inner), (-half_width, outer), (half_width, outer), (half_width, inner)):
            section = [Vector(p) for p in outline_at(rings, y + dy)]
            center = sum(section, Vector((0, 0))) / len(section)
            loop = [p + (p - center).normalized() * depth for p in section]
            loops.append([bm.verts.new((p.x, y + dy, p.y)) for p in loop])
        for a, b in zip(loops, loops[1:] + loops[:1]):
            for i in range(len(a)):
                j = (i + 1) % len(a)
                bm.faces.new((a[i], a[j], b[j], b[i]))
        g._fin(bm, n0)


def fasteners(g, rows, path, step=0.085, r=0.0052):
    """The quarter-turn fasteners of a race fairing: low domes of steel along 'path' (control points (y, z)) on both flanks, one every 'step' metres of the line, laid on the surface."""
    pts = [path[0]]
    run = 0.0
    for (y0, z0), (y1, z1) in zip(path[:-1], path[1:]):
        L = math.hypot(y1 - y0, z1 - z0)
        t = step - run
        while t <= L:
            pts.append((y0 + (y1 - y0) * t / L, z0 + (z1 - z0) * t / L))
            t += step
        run = (run + L) % step
    for y, z in pts:
        for sd in (-1, 1):
            c, rot = flank(rows, y, z, sd)
            blob(g, 'metal', c, (0.0016, r, r), rot=rot, segs=10)


def arch(hw, zc, th, rise, m=9):
    """A thin curved plate in (x, z): thickness th, higher by 'rise' in the middle (a screen, a lens cover)."""
    top = [(hw * (1 - 2.0 * k / (m - 1)), zc + rise * (1 - (1 - 2.0 * k / (m - 1)) ** 2) + th / 2) for k in range(m)]
    bot = [(x, z - th) for x, z in reversed(top)]
    return top + bot


def windscreen(g, rows, width=1.0):
    g.part('screen', pivot=(0, 0, 0))
    segments = 5
    cross_points = 25
    columns = list(zip(*rows))
    sections = [tuple(spl(column, i / segments) for column in columns)
                for i in range(segments * (len(rows) - 1) + 1)]
    g.loft('smoke', [(y, arch(hw * width, z, 0.004, rise, m=cross_points))
                     for y, hw, z, rise in sections], cap=True)
    for side in (-1, 1):
        pipe(g, 'black', [V(side * hw * width, y, z) for y, hw, z, _ in sections],
             0.0019, n=8, seg=1)
    y, hw, z, rise = rows[-1]
    top_edge = arch(hw * width, z, 0.0, rise, m=cross_points)[:cross_points]
    pipe(g, 'black', [V(x, y, u) for x, u in top_edge], 0.0017, n=8, seg=1, ref=V(0, 1, 0))
    g.part('body')


def pipe(g, role, pts, rx, rz=None, n=14, seg=6, cap=True, ref=V(1, 0, 0), cut=False):
    """A pipe through control points (a Catmull-Rom). rx is the radius along the direction 'ref' (the part of it that is square to the pipe: always the same side, so that
    the rings do not twist), rz the radius along the other axis; numbers or one per point."""
    rz = rx if rz is None else rz
    rx = rx if isinstance(rx, (list, tuple)) else [rx] * len(pts)
    rz = rz if isinstance(rz, (list, tuple)) else [rz] * len(pts)
    path, par = catmull(pts, seg)
    bm = g._bm(role, cut)
    n0 = len(bm.faces)
    rings = []
    for i, p in enumerate(path):
        t = (path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)]).normalized()
        s = ref - t * ref.dot(t)
        if s.length < 1e-3:
            s = V(0, 0, 1) - t * t.z
        s.normalize()
        u = s.cross(t)
        a, b = spl(rx, par[i]), spl(rz, par[i])
        rings.append([bm.verts.new(p + s * (a * cos(2 * pi * j / n)) + u * (b * sin(2 * pi * j / n))) for j in range(n)])
    for A, B in zip(rings[:-1], rings[1:]):
        for j in range(n):
            bm.faces.new((A[j], A[(j + 1) % n], B[(j + 1) % n], B[j]))
    if cap:
        bm.faces.new(rings[0][::-1])
        bm.faces.new(rings[-1])
    g._fin(bm, n0)
    return g


def blob(g, role, c, r, squash=(1, 1, 1), rot=None, segs=16):
    """An ellipsoid (a headlamp, a mirror, a cap), optionally turned: rot is Euler degrees like the kit's."""
    bm = g._bm(role)
    n0 = len(bm.faces)
    vs = bmesh.ops.create_uvsphere(bm, u_segments=segs, v_segments=max(6, segs // 2), radius=1.0)['verts']
    bmesh.ops.transform(bm, matrix=Matrix.Translation(Vector(c)) @ K.rotm(rot) @ Matrix.Diagonal((r[0] * squash[0], r[1] * squash[1], r[2] * squash[2], 1.0)), verts=vs)
    g._fin(bm, n0)
    return g


def tangent_strip(c1, r1, c2, r2, side):
    """The matching points on the two sprocket pitch circles in the y-z plane."""
    d = c2 - c1
    L = d.length
    beta = math.asin(clamp((r2 - r1) / L, -1, 1))
    base = atan2(d.y, d.x)
    a = base + side * (pi / 2 + beta)
    n = Vector((cos(a), sin(a)))
    return c1 + n * r1, c2 + n * r2


CHAIN_X = -0.143
CHAIN_PITCH = 0.015875
SPROCKET_F = V(CHAIN_X, -0.190, 0.385)
SPROCKET_F_TEETH, SPROCKET_R_TEETH = 16, 34


def pitch_radius(teeth):
    return CHAIN_PITCH / (2 * sin(pi / teeth))


def chain_path(front, rear):
    """Sample both common tangents and both wrapped arcs by distance."""
    cf, cr = Vector(front.yz), Vector(rear.yz)
    rf, rr = pitch_radius(SPROCKET_F_TEETH), pitch_radius(SPROCKET_R_TEETH)
    fa, ra = tangent_strip(cf, rf, cr, rr, 1)
    fb, rb = tangent_strip(cf, rf, cr, rr, -1)
    # From the lower run to the rear wheel, both arcs turn clockwise in y/z.
    knots = [fa, ra]
    for center, start, end, radius in ((cr, ra, rb, rr), (cf, fb, fa, rf)):
        a = atan2(start.y - center.y, start.x - center.x)
        b = atan2(end.y - center.y, end.x - center.x)
        span = (a - b) % (2 * pi)
        for i in range(1, 49):
            angle = a - span * i / 48
            knots.append(center + radius * Vector((cos(angle), sin(angle))))
        if center == cr:
            knots.append(fb)
    along = [0.0, *accumulate((b - a).length for a, b in zip(knots, knots[1:]))]

    def at(turn):
        distance = along[-1] * (turn % 1.0)
        i = bisect_right(along, distance) - 1
        return knots[i].lerp(knots[i + 1], (distance - along[i]) / (along[i + 1] - along[i]))

    return at, 2 * round(along[-1] / (2 * CHAIN_PITCH))


def chain_route(front, rear):
    at, count = chain_path(front, rear)
    return [at(i / count) for i in range(count)]


def export_chain_path(path):
    """A repeating strip of chain centre positions, in the exported swingarm frame."""
    at, count = chain_path(SPROCKET_F, V(CHAIN_X, AXLE_R.y, AXLE_R.z))
    with open(path, 'wb') as output:
        output.write(bytes((count, SPROCKET_F_TEETH, SPROCKET_R_TEETH)))
        for i in range(1024):
            y, z = at((i + 0.5) / 1024)
            output.write(struct.pack('<4f', z - SWING_PIVOT.z, y - SWING_PIVOT.y, 0.0, 1.0))


def sprocket_phase(pins, center, opposite, teeth):
    """Align the tooth roots with the rollers on the wrapped half of the chain."""
    origin = Vector(center.yz)
    outward = origin - Vector(opposite.yz)
    angles = [teeth * atan2(p.y - origin.y, p.x - origin.x) for p in pins if (p - origin).dot(outward) > 0]
    return atan2(sum(sin(a) for a in angles), sum(cos(a) for a in angles)) / teeth


def sprocket(g, center, teeth, bore, phase):
    """Machine chamfers into the tooth flanks of a closed annulus."""
    pitch = pitch_radius(teeth)
    outline = [(phase + (k + offset) * math.tau / teeth, pitch + height)
               for k in range(teeth)
               for offset, height in ((0.00, -0.0048), (0.10, -0.0047), (0.20, -0.0039),
                                      (0.30, -0.0010), (0.39, 0.0035), (0.45, 0.0042),
                                      (0.55, 0.0042), (0.61, 0.0035), (0.70, -0.0010),
                                      (0.80, -0.0039), (0.90, -0.0047))]
    bm = g._bm('sprocket')
    n0 = len(bm.faces)
    rings = []
    for x, outside, chamfer in ((-0.0031, False, 0.0), (-0.0031, True, 0.0009),
                                (-0.0021, True, 0.0), (0.0021, True, 0.0),
                                (0.0031, True, 0.0009), (0.0031, False, 0.0)):
        ring = []
        for a, tooth in outline:
            r = tooth - chamfer if outside else bore
            ring.append(bm.verts.new(center + V(x, cos(a) * r, sin(a) * r)))
        rings.append(ring)
    for outer, inner in zip(rings, rings[1:] + rings[:1]):
        for i in range(len(outline)):
            j = (i + 1) % len(outline)
            bm.faces.new((outer[i], outer[j], inner[j], inner[i]))
    g._fin(bm, n0)


def drive_chain(g):
    rear = V(CHAIN_X, AXLE_R.y, AXLE_R.z)
    pins = chain_route(SPROCKET_F, rear)
    g.part('drive_chain', pivot=SWING_PIVOT, parent='swing')
    # A stamped plate has rounded ends and a narrow waist between its two rivets.
    profile = [(-0.24, -0.22), (-0.08, -0.34), (0.18, -0.31), (0.50, -0.22),
               (0.82, -0.31), (1.08, -0.34), (1.24, -0.22), (1.24, 0.22),
               (1.08, 0.34), (0.82, 0.31), (0.50, 0.22), (0.18, 0.31),
               (-0.08, 0.34), (-0.24, 0.22)]
    for i, a in enumerate(pins):
        b = pins[(i + 1) % len(pins)]
        d = b - a
        across = Vector((-d.y, d.x)).normalized() * CHAIN_PITCH
        plate = [a + u * d + v * across for u, v in profile]
        x = 0.0086 if i % 2 == 0 else 0.0061
        for side in (-1, 1):
            g.prism('chain', plate, CHAIN_X + side * (x - 0.0014), CHAIN_X + side * x)
        roller = V(CHAIN_X, a.x, a.y)
        g.lathe('chainpin', roller,
                [(-0.0101, 0.0021), (-0.0090, 0.0028), (0.0090, 0.0028), (0.0101, 0.0021)],
                segs=8, axis='x')
        g.lathe('chainpin', roller, [(-0.0047, 0.0040), (-0.0041, 0.0045),
                                     (0.0041, 0.0045), (0.0047, 0.0040)], axis='x', segs=12)
        for side in (-1, 1):
            g.rod('black', roller + V(side * 0.0058, 0, 0), roller + V(side * 0.0076, 0, 0), 0.0035, segs=10)
    g.part('drive_pin', pivot=SPROCKET_F, parent='swing')
    sprocket(g, SPROCKET_F, SPROCKET_F_TEETH, 0.016,
             sprocket_phase(pins, SPROCKET_F, rear, SPROCKET_F_TEETH))
    g.lathe('metal', SPROCKET_F, [(-0.007, 0), (-0.007, 0.016), (0.008, 0.016), (0.008, 0)],
            segs=16, axis='x')
    g.part('swing')


def tag_chain_mesh(mesh, plate_material):
    """Bind each disconnected stamped part to its own roller or pair of rollers."""
    pins = chain_route(SPROCKET_F, V(CHAIN_X, AXLE_R.y, AXLE_R.z))
    centres = [pin - Vector(SWING_PIVOT.yz) for pin in pins]
    midpoints = [p.lerp(centres[(i + 1) % len(centres)], 0.5) for i, p in enumerate(centres)]
    neighbours = [[] for _ in mesh.vertices]
    for edge in mesh.edges:
        a, b = edge.vertices
        neighbours[a].append(b)
        neighbours[b].append(a)
    plate_slot = mesh.materials.find(plate_material.name)
    plate_vertices = {v for face in mesh.polygons if face.material_index == plate_slot for v in face.vertices}
    tags = [None] * len(mesh.vertices)
    for index in range(len(tags)):
        if tags[index] is not None:
            continue
        component = [index]
        tags[index] = True
        for v in component:
            for other in neighbours[v]:
                if tags[other] is None:
                    tags[other] = True
                    component.append(other)
        centre = sum((mesh.vertices[v].co.yz for v in component), Vector((0, 0))) / len(component)
        is_plate = index in plate_vertices
        candidates = midpoints if is_plate else centres
        pin = min(range(len(candidates)), key=lambda i: (candidates[i] - centre).length_squared)
        for v in component:
            tags[v] = (pin / len(pins), float(is_plate))
    uv = mesh.uv_layers.new(name='UVMap').data
    for loop in mesh.loops:
        uv[loop.index].uv = tags[loop.vertex_index]


# ----------------------------------------------------------------------------- wheels
def brake_track(g, role, center, inner, outer):
    """Build the swept ring with chamfered through-holes and solid inner and outer walls."""
    bm = g._bm(role)
    n0 = len(bm.faces)
    sectors = 24
    step = 2 * pi / sectors
    band = (outer - inner) * 0.5
    # Equal samples on each sector edge let neighbouring faces share vertices after welding.
    edge = [(-1, -1), (-0.5, -1), (0, -1), (0.5, -1),
            (1, -1), (1, -0.5), (1, 0), (1, 0.5),
            (1, 1), (0.5, 1), (0, 1), (-0.5, 1),
            (-1, 1), (-1, 0.5), (-1, 0), (-1, -0.5)]
    half = 0.0028
    bore = 0.0032

    def connect(a, b):
        for i in range(len(a)):
            j = (i + 1) % len(a)
            bm.faces.new((a[i], a[j], b[j], b[i]))

    for row in range(2):
        radius = inner + (row + 0.5) * band
        for sector in range(sectors):
            angle = sector * step
            hole_angle = angle + (0.21 if row else -0.21) * step
            radial = V(0, cos(hole_angle), sin(hole_angle))
            tangent = V(0, -sin(hole_angle), cos(hole_angle))
            hole = center + radial * radius
            boundary = [V(0, cos(angle + a * step * 0.5), sin(angle + a * step * 0.5))
                        * (radius + b * band * 0.5) for a, b in edge]
            directions = [(tangent * a + radial * b).normalized() for a, b in edge]
            left = [bm.verts.new(center + p - V(half, 0, 0)) for p in boundary]
            right = [bm.verts.new(center + p + V(half, 0, 0)) for p in boundary]
            loops = [[bm.verts.new(hole + d * size + V(x, 0, 0)) for d in directions]
                     for x, size in ((-half, bore + 0.00055), (-half + 0.00055, bore),
                                     (half - 0.00055, bore), (half, bore + 0.00055))]
            for a, b in zip([left] + loops, loops + [right]):
                connect(a, b)
            for start in range(4) if row == 0 else range(8, 12):
                bm.faces.new((left[start], right[start], right[start + 1], left[start + 1]))
    # Recalculate a connected surface while the wheel still has its original coordinates.
    bm.faces.ensure_lookup_table()
    faces = list(bm.faces)[n0:]
    verts = list({v for face in faces for v in face.verts})
    bmesh.ops.remove_doubles(bm, verts=verts, dist=1e-6)
    g._fin(bm, n0)


TREAD_PITCH = (-0.5, -0.24, -0.085, -0.031, -0.021, -0.012,
               0.012, 0.021, 0.031, 0.085, 0.24)
TREAD_COUNT = 20


def tread_phase(x, width):
    shoulder = abs(x) / width
    return math.copysign(0.75 * shoulder - 0.55 * shoulder * shoulder, x)


def tread_depth(phase):
    slope = clamp((0.031 - abs(phase)) / 0.019, 0.0, 1.0)
    return slope * slope * (3 - 2 * slope)


def tyre(g, center, rear):
    """Revolve the carcass with chamfered grooves in the two tread shoulders."""
    width = 0.095 if rear else 0.060
    if rear:
        tp = [(-0.060, 0.222), (-0.074, 0.234), (-0.088, 0.258), (-0.095, 0.284), (-0.086, 0.300), (-0.062, 0.3085), (-0.030, 0.3098), (0.0, 0.31)]
    else:
        tp = [(-0.040, 0.222), (-0.050, 0.232), (-0.057, 0.250), (-0.060, 0.272), (-0.055, 0.292), (-0.042, 0.3045), (-0.022, 0.3092), (0.0, 0.31)]
    tp = tp + [(-x, r) for x, r in reversed(tp[:-1])]
    xs, radii = zip(*tp)
    bm = g._bm('treaded')
    n0 = len(bm.faces)
    rings = []
    for k in range(2 * (len(tp) - 1) + 1):
        x = spl(xs, k / 2)
        radius = min(R_WHEEL, spl(radii, k / 2))
        shoulder = abs(x) / width
        edge = clamp((shoulder - 0.16) / 0.24, 0.0, 1.0)
        edge *= clamp((radius - 0.278) / 0.029, 0.0, 1.0)
        phase = tread_phase(x, width)
        ring = []
        for pitch in range(TREAD_COUNT):
            for slot in TREAD_PITCH:
                a = math.tau * (pitch + slot + phase) / TREAD_COUNT
                r = radius - 0.0040 * edge * tread_depth(slot)
                ring.append(bm.verts.new(center + V(x, cos(a) * r, sin(a) * r)))
        rings.append(ring)
    for a, b in zip(rings, rings[1:] + rings[:1]):
        for i in range(len(a)):
            j = (i + 1) % len(a)
            bm.faces.new((a[i], a[j], b[j], b[i]))
    g._fin(bm, n0)


def forged_spokes(g, center, rear):
    """Five rounded Y-spokes with a dished section that thickens at the hub."""
    outline = [(-0.027, 0.024), (-0.024, 0.068), (-0.020, 0.096), (-0.027, 0.140),
               (-0.043, 0.199), (-0.018, 0.199), (-0.013, 0.167), (-0.001, 0.124),
               (0.014, 0.167), (0.023, 0.199), (0.050, 0.199), (0.036, 0.153),
               (0.026, 0.107), (0.024, 0.068), (0.026, 0.024)]
    profile = rpoly(outline, [0.010 if r < 0.130 else 0.005 for _, r in outline], seg=5)
    bm = g._bm('rim')
    n0 = len(bm.faces)
    sections = ((-1.0, 0.81), (-0.94, 0.89), (-0.68, 0.97), (0.0, 1.0),
                (0.68, 0.97), (0.94, 0.89), (1.0, 0.81))
    for k in range(5):
        a = radians(72 * k + 18)
        across = V(0, cos(a), sin(a))
        radial = V(0, -sin(a), cos(a))
        rings = []
        for side, width in sections:
            ring = []
            for u, r in profile:
                travel = clamp((r - 0.029) / 0.170, 0.0, 1.0)
                root = 1.0 - clamp((r - 0.036) / 0.066, 0.0, 1.0)
                foot = clamp((r - 0.165) / 0.034, 0.0, 1.0)
                half = 0.009 + 0.010 * root * root + 0.008 * foot * foot
                dish = (0.007 if rear else 0.004) * (1.0 - travel) ** 2
                p = center + across * (u * width) + radial * r + V(dish + side * half, 0, 0)
                ring.append(bm.verts.new(p))
            rings.append(ring)
        for a_ring, b_ring in zip(rings, rings[1:]):
            for i in range(len(profile)):
                j = (i + 1) % len(profile)
                bm.faces.new((a_ring[i], a_ring[j], b_ring[j], b_ring[i]))
        bm.faces.new(rings[0][::-1])
        bm.faces.new(rings[-1])
    g._fin(bm, n0)


def wheel(g, c, rear):
    """The tyre, split-spoke rim, hub, floating brake tracks and rear sprocket."""
    tyre(g, c, rear)
    # the rim: the lips, the well, and the inside (a barrel, hidden by the spokes)
    w = 0.0675 if rear else 0.046
    rim = [(-w, 0.2255), (-w + 0.005, 0.2255), (-w + 0.009, 0.2175), (-w + 0.017, 0.2045), (-w + 0.033, 0.1995), (w - 0.033, 0.1995), (w - 0.017, 0.2045), (w - 0.009, 0.2175), (w - 0.005, 0.2255), (w, 0.2255),
           (w, 0.2165), (w - 0.014, 0.1995), (w - 0.031, 0.191), (-w + 0.031, 0.191), (-w + 0.014, 0.1995), (-w, 0.2165)]
    g.lathe('rim', c, rim, segs=112, axis='x', loop=True)
    for side in (-1, 1):
        lip = [(side * (w + x), radius) for x, radius in
               ((-0.002, 0.2185), (0.0007, 0.2185), (0.0007, 0.2210), (-0.002, 0.2220))]
        g.lathe('rimlip', c, lip, segs=112, axis='x', loop=True)
    valve = c + V(w * 0.55, -0.211, 0.026)
    g.rod('black', valve, valve + V(0.005, 0.015, 0), 0.0040, segs=12)
    g.rod('steel', valve + V(0.005, 0.014, 0), valve + V(0.008, 0.024, 0), 0.0033, segs=12)
    forged_spokes(g, c, rear)
    half_hub = 0.064 if rear else 0.052
    half_profile = [(0.0, 0.043), (0.015, 0.043), (0.024, 0.037), (0.033, 0.032),
                    (half_hub - 0.006, 0.030), (half_hub - 0.003, 0.028), (half_hub, 0.024)]
    hub = [(-x, r) for x, r in reversed(half_profile[1:])] + half_profile
    g.lathe('rim', c, hub + [(half_hub, 0.015), (-half_hub, 0.015)], segs=56, axis='x', loop=True)
    for side in (-1, 1):
        bearing = [(side * (half_hub + x), r) for x, r in
                   ((-0.005, 0.014), (-0.005, 0.023), (-0.001, 0.023),
                    (0.002, 0.021), (0.002, 0.017), (-0.001, 0.016))]
        g.lathe('rimlip', c, bearing, segs=36, axis='x', loop=True)
        g.rod('black', c + V(side * (half_hub - 0.001), 0, 0),
              c + V(side * (half_hub + 0.002), 0, 0), 0.016, segs=32)
    g.rod('metal', c - V(half_hub + 0.014, 0, 0), c + V(half_hub + 0.014, 0, 0), 0.012, segs=24)
    if not rear:
        for sd in (-1, 1):
            brake_track(g, 'discF', c + V(sd * 0.057, 0, 0), 0.112, 0.165)
            for k in range(6):
                angle = 2 * pi * k / 6
                radial = V(0, cos(angle), sin(angle))
                inner = c + 0.027 * radial + V(sd * 0.040, 0, 0)
                outer = c + 0.116 * radial + V(sd * 0.055, 0, 0)
                pipe(g, 'frame', [inner, (inner + outer) * 0.5, outer], [0.010, 0.007, 0.008], n=6, seg=1)
                g.rod('steel', outer, outer + V(sd * 0.006, 0, 0), 0.0058, segs=12)
    else:
        brake_track(g, 'discR', c + V(0.060, 0, 0), 0.082, 0.130)
        g.lathe('frame', c, [(0.039, 0.031), (0.045, 0.037), (0.053, 0.036),
                             (0.056, 0.024), (0.046, 0.024)], axis='x', loop=True, segs=32)
        for k in range(5):
            angle = 2 * pi * k / 5
            radial = V(0, cos(angle), sin(angle))
            tangent = V(0, -sin(angle), cos(angle))
            root = c + 0.033 * radial + V(0.049, 0, 0)
            knee = c + 0.060 * radial + tangent * 0.009 + V(0.054, 0, 0)
            mount = c + 0.085 * radial + V(0.059, 0, 0)
            pipe(g, 'forkcast', [root, knee, mount], [0.0040, 0.0032, 0.0036],
                 [0.0110, 0.0065, 0.0077], n=12, seg=4)
            g.rod('steel', mount, mount + V(0.005, 0, 0), 0.0054, segs=16)
            g.rod('black', mount + V(0.0047, 0, 0), mount + V(0.0052, 0, 0), 0.0026, segs=8)
        g.lathe('metal', c + V(-0.106, 0, 0), [(-0.032, 0.0), (-0.032, 0.026), (0.030, 0.026), (0.030, 0.0)], segs=20, axis='x')                         # the spacer through the swing arm
        drive = V(CHAIN_X, c.y, c.z)
        sprocket(g, drive, SPROCKET_R_TEETH, 0.066,
                 sprocket_phase(chain_route(SPROCKET_F, drive), drive, SPROCKET_F, SPROCKET_R_TEETH))
        g.lathe('forkcast', drive, [(-0.006, 0.031), (-0.006, 0.041), (-0.002, 0.045),
                                   (0.001, 0.044), (0.003, 0.034), (0.003, 0.031)],
                segs=48, axis='x', loop=True)
        g.lathe('rimlip', drive, [(-0.005, 0.066), (-0.005, 0.072), (-0.002, 0.073),
                                 (0.004, 0.070), (0.004, 0.066)], segs=72, axis='x', loop=True)
        for i in range(5):
            a = 2 * pi * i / 5
            radial = V(0, cos(a), sin(a))
            tangent = V(0, -sin(a), cos(a))
            root = drive + radial * 0.037
            arm = drive + radial * 0.052 + tangent * 0.009
            lug = drive + radial * 0.069 + tangent * 0.009
            pipe(g, 'forkcast', [root, arm, lug], [0.005, 0.004, 0.0048],
                 [0.008, 0.006, 0.0075], n=14, seg=4)
            bolt = lug - V(0.004, 0, 0)
            g.rod('rimlip', bolt, bolt - V(0.003, 0, 0), 0.0048, segs=20)
            g.rod('steel', bolt - V(0.002, 0, 0), bolt - V(0.005, 0, 0), 0.0036, segs=8)


# ----------------------------------------------------------------------------- the chassis
def fork_axis(s, side=0.0):
    """A point on the steering axis (or on a fork leg, 'side' metres to the right of it), s metres up from the front axle."""
    return AXLE_F + STEER_AXIS * s + V(side, 0, 0)


def caliper(g, axle, side, disc_x, angle, radius, size, rear=False):
    """Split cast body with a rotor slot, pad retainers and a banjo connection."""
    center = axle + V(side * disc_x, 0, 0)
    radial = V(0, cos(angle), sin(angle))
    tangent = V(0, -sin(angle), cos(angle))
    lateral = V(side, 0, 0)

    def at(t, r, x=0.0):
        return center + tangent * (t * size) + radial * (radius + r * size) + lateral * x

    def casting(role, outline, start, end, fillet):
        points = [at(t, r) for t, r in outline]
        g.prism(role, [(p.y, p.z) for p in points],
                center.x + side * start, center.x + side * end, r=fillet * size, seg=4)

    cheek = [(-0.044, -0.018), (-0.036, -0.035), (-0.024, -0.041),
             (0.023, -0.041), (0.038, -0.027), (0.044, -0.007),
             (0.034, 0.012), (-0.032, 0.012)]
    if rear:
        cheek = [(-0.038, -0.012), (-0.031, -0.031), (-0.016, -0.039),
                 (0.013, -0.041), (0.032, -0.027), (0.041, -0.007),
                 (0.033, 0.011), (-0.023, 0.012)]
    casting('caliper', cheek, 0.007, 0.023 * size + 0.007, 0.006)
    casting('caliper', cheek, -0.019 * size - 0.007, -0.007, 0.005)
    # The bridge and pad pins span the slot outside the swept radius.
    bridge = [(-0.036, 0.007), (0.036, 0.007), (0.028, 0.016), (-0.027, 0.016)]
    casting('caliper', bridge, -0.018 * size - 0.007, 0.018 * size + 0.007, 0.003)
    pad = [(-0.027, -0.034), (0.026, -0.034), (0.031, -0.013), (-0.031, -0.013)]
    casting('frame', pad, 0.0040, 0.009, 0.0015)
    casting('frame', pad, -0.009, -0.0040, 0.0015)
    pistons = ((0.004, 0.021),) if rear else ((-0.017, 0.013), (0.016, 0.015))
    for t, piston in pistons:
        x = 0.023 * size + 0.007
        g.rod('caliper', at(t, -0.019, x - 0.001), at(t, -0.019, x + 0.003),
              piston * size, segs=20)
        if rear:
            g.rod('frame', at(t, -0.019, x + 0.002), at(t, -0.019, x + 0.0045),
                  0.014 * size, segs=18)
    for t in (-0.017, 0.016):
        g.rod('steel', at(t, 0.009, -0.020 * size - 0.007),
              at(t, 0.009, 0.023 * size + 0.009), 0.0023 * size, segs=10)

    banjo = at(0.030, 0.004, 0.018 * size + 0.007)
    g.rod('steel', banjo, banjo + lateral * 0.009, 0.006 * size, segs=12)
    g.rod('metal', banjo + lateral * 0.008, banjo + lateral * 0.011, 0.0048 * size, segs=6)
    ferrule = banjo + lateral * 0.004
    tip = ferrule + tangent * (0.014 * size)
    g.rod('steel', ferrule, tip, 0.0048 * size, segs=12)
    return tip


def projector(g, center, radius, yaw=0):
    """A projector with a stepped shell, a recessed optic and an annular running light."""
    rotation = (0, 0, yaw)
    angle = radians(yaw)
    forward = V(-sin(angle), cos(angle), 0)
    for role, profile in (
        ('frame', [(-0.49, 0.72), (-0.37, 0.96), (0.25, 1.0), (0.43, 0.91),
                   (0.43, 0.79), (-0.49, 0.69)]),
        ('steel', [(0.23, 0.81), (0.36, 0.85), (0.42, 0.79), (0.34, 0.74)]),
        ('lens', [(0.29, 0.74), (0.34, 0.74), (0.34, 0.66), (0.29, 0.66)]),
    ):
        g.lathe(role, center, [(radius * y, radius * r) for y, r in profile],
                axis='y', rot=rotation, segs=32, loop=True)
    blob(g, 'glass', center + forward * (0.31 * radius),
         (0.65 * radius, 0.22 * radius, 0.65 * radius), rot=rotation, segs=28)
    blob(g, 'lens', center + forward * (0.51 * radius),
         (0.25 * radius, 0.07 * radius, 0.25 * radius), rot=rotation, segs=24)


INSTRUMENT_CENTERS = (V(0, 0.335, 1.030), V(0, 0.514, 1.052))
INSTRUMENT_TILT = 22
TACH_CENTER = V(-0.032, 0, 0)
TACH_RADIUS = 0.0245
LCD_CENTER = V(0.033, 0.001, 0.0088)
LCD_HALF_WIDTH, LCD_HALF_HEIGHT = 0.023, 0.015


def instruments(g, style):
    """Recess the analogue dial and the LCD inside separate bezels."""
    center = INSTRUMENT_CENTERS[style == 2]
    rotation = (INSTRUMENT_TILT, 0, 0)
    basis = Euler((radians(INSTRUMENT_TILT), 0, 0)).to_matrix()

    def at(x, y, z):
        return center + basis @ V(x, y, z)

    if style < 2:
        g.box('frame', at(0, 0, -0.010), (0.158, 0.082, 0.030), r=0.010, seg=4, rot=rotation)
        for side in (-1, 1):
            g.rod('frame', at(side * 0.052, 0.019, -0.018),
                  at(side * 0.052, 0.044, -0.061), 0.008, segs=12)

    dial = center + basis @ TACH_CENTER
    g.lathe('frame', dial, [(-0.028, 0.021), (-0.021, 0.030), (0.006, 0.031),
                            (0.009, 0.027), (0.009, 0.025), (-0.028, 0.020)],
            axis='z', rot=rotation, loop=True, segs=32)
    g.lathe('steel', dial, [(0.007, 0.026), (0.010, 0.027), (0.010, 0.025)],
            axis='z', rot=rotation, loop=True, segs=32)
    g.rod('black', dial, at(-0.032, 0, 0.003), 0.026, segs=32)
    g.rod('tachface', dial + basis @ V(0, 0, 0.0028),
          dial + basis @ V(0, 0, 0.0036), TACH_RADIUS, segs=48)

    mount = g.cur
    g.part('needle', pivot=dial, parent=mount)
    up = basis @ V(0, 0, 1)
    zero = basis @ V(cos(radians(210)), sin(radians(210)), 0)
    hub = dial + up * 0.0058
    pipe(g, 'tachneedle', [hub - zero * 0.005, hub, hub + zero * 0.021],
         [0.00155, 0.00118, 0.00036], [0.00054, 0.00054, 0.00031],
         n=8, seg=2, ref=up.cross(zero))
    g.rod('frame', dial + up * 0.004, dial + up * 0.008, 0.0040, segs=16)
    g.part(mount)

    display = at(0.033, 0, 0)
    if style == 2:
        g.lathe('frame', display, [(-0.024, 0.020), (-0.017, 0.028), (0.004, 0.030),
                                   (0.008, 0.026), (0.008, 0.024), (-0.024, 0.017)],
                axis='z', rot=rotation, loop=True, segs=32)
        g.rod('black', display, at(0.033, 0, 0.003), 0.025, segs=32)
    g.box('black', at(0.033, 0.001, 0.004), (0.056, 0.042, 0.008), r=0.005, seg=3, rot=rotation)
    lcd = g._bm('lcd')
    lcd.faces.new([lcd.verts.new(center + basis @ (LCD_CENTER + V(x * LCD_HALF_WIDTH, y * LCD_HALF_HEIGHT, 0)))
                   for x, y in ((-1, -1), (1, -1), (1, 1), (-1, 1))])
    for x, role in ((0.020, 'caliper'), (0.033, 'glass'), (0.046, 'glass')):
        g.box(role, at(x, 0.024, 0.008), (0.007, 0.003, 0.002), r=0.0007, rot=rotation)


def rearview_mirror(g, side, base, center, round_head=False):
    """A mounting boss, adjustable ball, moulded housing and convex mirror."""
    socket = center + V(-side * 0.036, 0.006, -0.010)
    mount_axis = (socket - base).normalized()
    g.rod('frame', base - mount_axis * 0.005, base + mount_axis * 0.004, 0.012, segs=16)
    g.rod('metal', base + mount_axis * 0.003, base + mount_axis * 0.011, 0.0085, segs=6)
    pipe(g, 'black', [base + mount_axis * 0.010, base.lerp(socket, 0.47) + V(0, 0.008, 0.016), socket],
         [0.0060, 0.0050, 0.0065], n=12, seg=5)
    blob(g, 'frame', socket, (0.009, 0.008, 0.009), segs=12)

    if round_head:
        sections = [(0.048 * cos(a * pi / 16), 0.035 * sin(a * pi / 16)) for a in range(32)]
    else:
        outline = [(-0.049, -0.012), (0.005, -0.026), (0.043, -0.016),
                   (0.052, 0.012), (0.032, 0.027), (-0.037, 0.020)]
        sections = rpoly(outline, [0.007] * len(outline), seg=3)

    for role, layers in (
        ('black', [(-0.016, 0.97), (-0.010, 1.0), (0.007, 0.94), (0.018, 0.71), (0.023, 0.38)]),
        ('frame', [(-0.018, 0.91), (-0.015, 0.97), (-0.013, 0.92)]),
        ('mirrorglass', [(-0.0155, 0.89), (-0.0195, 0.89), (-0.0207, 0.59), (-0.0216, 0.30), (-0.0219, 0.06)]),
    ):
        g.loft(role, [(center.y + d, [(center.x + side * x * scale, center.z + z * scale)
                                      for x, z in sections])
                      for d, scale in layers], cap=True)


def bar_grip(g, side, y, z):
    """Moulded rubber with rolled collars and a recessed bar-end screw."""
    origin = V(side * 0.239, y, z)
    orient = (0, 0, 0 if side == 1 else 180)
    profile = [(0.000, 0.0105), (0.000, 0.0180), (0.003, 0.0195), (0.007, 0.0195),
               (0.011, 0.0172), (0.035, 0.0170), (0.060, 0.0178), (0.086, 0.0175),
               (0.111, 0.0162), (0.115, 0.0173), (0.120, 0.0173), (0.123, 0.0146),
               (0.123, 0.0105)]
    g.lathe('handgrip', origin, profile, axis='x', rot=orient, loop=True, segs=32)
    end = origin + V(side * 0.122, 0, 0)
    g.lathe('metal', end, [(0, 0.010), (0, 0.015), (0.003, 0.016),
                           (0.009, 0.014), (0.011, 0.009), (0.011, 0.005), (0.003, 0.005)],
            axis='x', rot=orient, loop=True, segs=28)
    g.rod('black', end + V(side * 0.006, 0, 0), end + V(side * 0.009, 0, 0), 0.0040, segs=12)
    g.rod('steel', end + V(side * 0.007, 0, 0), end + V(side * 0.010, 0, 0), 0.0028, segs=6)


def lever_controls(g, side, pivot, junction):
    """Switchgear and the two different lever perches."""
    g.box('frame', pivot, (0.041, 0.037, 0.031), r=0.006, seg=4)
    g.box('black', pivot + V(side * 0.002, -0.014, 0), (0.038, 0.012, 0.027), r=0.004, seg=4)
    g.rod('steel', pivot + V(0, 0.004, -0.019), pivot + V(0, 0.004, 0.018), 0.006, segs=12)
    for z in (-0.008, 0.008):
        switch = pivot + V(side * 0.006, -0.020, z)
        role = 'caliper' if side == 1 and z > 0 else 'grip'
        g.box(role, switch, (0.014, 0.005, 0.008), r=0.0015, seg=3)
    if side == 1:
        reservoir = pivot + V(-0.027, 0.006, 0.031)
        g.box('frame', pivot + V(-0.019, 0.006, 0.014), (0.022, 0.021, 0.019), r=0.004, seg=3)
        g.box('frame', reservoir, (0.042, 0.031, 0.025), r=0.005, seg=4)
        g.box('black', reservoir + V(0, 0, 0.013), (0.042, 0.031, 0.0055), r=0.002, seg=3)
        for x in (-0.013, 0.013):
            tip = reservoir + V(x, 0, 0.015)
            g.rod('steel', tip, tip + V(0, 0, 0.0016), 0.0028, segs=8)
        g.box('steel', reservoir + V(0, -0.015, -0.003), (0.017, 0.0025, 0.009), r=0.002, seg=3)
        g.box('fluidwindow', reservoir + V(0, -0.017, -0.003), (0.013, 0.0025, 0.006), r=0.0015, seg=3)
        outlet = pivot + V(-0.022, 0.006, -0.006)
        g.rod('steel', outlet, outlet + V(-0.012, 0, 0), 0.0049, segs=10)
        pipe(g, 'black', [outlet + V(-0.012, 0, 0), outlet + V(-0.045, 0.016, -0.035),
                          junction + V(0.050, 0.013, 0.046), junction + V(0, 0, 0.008)],
             0.0040, n=10, seg=5)
    else:
        outlet = pivot + V(0.015, 0.006, -0.006)
        collar = outlet + V(0.020, 0, 0)
        g.rod('metal', outlet, collar, 0.0052, segs=12)
        g.rod('steel', collar - V(0.005, 0, 0), collar + V(0.002, 0, 0), 0.0068, segs=6)
        pipe(g, 'black', [collar, collar + V(0.038, 0.008, -0.012),
                          junction + V(-0.060, 0.007, 0.033), junction + V(-0.018, 0.001, -0.020)],
             0.0027, n=9, seg=5)


def fork_foot(g, side):
    """A cast axle foot with short radial-caliper ears behind the stanchion."""
    outline = [(0.019, -0.024), (0.032, 0.001), (0.020, 0.035), (-0.010, 0.069),
               (-0.029, 0.109), (-0.064, 0.130), (-0.089, 0.119), (-0.098, 0.094),
               (-0.123, 0.074), (-0.122, 0.058), (-0.099, 0.052), (-0.058, 0.058),
               (-0.029, 0.025), (-0.021, -0.017)]
    profile = [(AXLE_F.y + y, AXLE_F.z + z) for y, z in outline]
    g.prism('forkcast', profile, side * 0.082, side * 0.112, r=0.005, seg=4)
    collar = fork_axis(0.055, side * 0.090)
    g.rod('forkcast', collar - STEER_AXIS * 0.022, collar + STEER_AXIS * 0.018, 0.023, segs=24)
    for y, z in ((-0.090, 0.109), (-0.115, 0.070)):
        bolt = AXLE_F + V(side * 0.109, y, z)
        g.rod('metal', bolt, bolt + V(side * 0.007, 0, 0), 0.0070, segs=16)
        g.rod('steel', bolt + V(side * 0.0065, 0, 0), bolt + V(side * 0.010, 0, 0), 0.0048, segs=6)


def fork(g, style):
    g.part('steer', pivot=HEAD)
    rake = degrees(RAKE)
    junction = fork_axis(0.60) + V(0, 0.049, 0)
    hose_paths = {}
    for sd in (-1, 1):
        side = sd * 0.090
        g.rod('black' if style == 2 else 'gold', fork_axis(0.385, side), fork_axis(0.715, side), 0.0245, segs=20)
        g.rod('gold', fork_axis(0.384, side), fork_axis(0.396, side), 0.0258, segs=24)
        g.rod('black', fork_axis(0.371, side), fork_axis(0.385, side), 0.0230, segs=24)
        cable_side = V(sd * 0.019, 0.025, 0)
        sleeve = fork_axis(0.390, side) + cable_side
        g.box('metal', sleeve - V(sd * 0.009, 0.006, 0), (0.026, 0.014, 0.012), r=0.003)
        pipe(g, 'black', [sleeve, fork_axis(0.54, side) + cable_side,
                          junction + V(sd * 0.011, 0, 0)], 0.0042, n=10, seg=5)

        g.part('forklow', pivot=AXLE_F)
        g.rod('steel', fork_axis(0.045, side), fork_axis(0.455, side), 0.0185, segs=24)
        fork_foot(g, sd)
        g.lathe('forkcast', AXLE_F + V(sd * 0.101, 0, 0),
                [(-0.019, 0.020), (-0.014, 0.028), (0.010, 0.028), (0.017, 0.022)],
                axis='x', segs=28)
        g.rod('metal', AXLE_F + V(sd * 0.064, 0, 0), AXLE_F + V(sd * 0.112, 0, 0), 0.0135, segs=14)       # the axle
        g.rod('steel', AXLE_F + V(sd * 0.117, 0, 0), AXLE_F + V(sd * 0.121, 0, 0), 0.0095, segs=6)
        a = radians(137)
        hose = caliper(g, AXLE_F, sd, 0.057, a, 0.165, 1.0)
        g.part('steer')
        tangent = V(0, -sin(a), cos(a))
        route = [hose, hose + tangent * 0.019 + V(sd * 0.003, 0, 0),
                 fork_axis(0.24, side) + cable_side + V(sd * 0.028, -0.011, 0),
                 sleeve - STEER_AXIS * 0.052, sleeve]
        pipe(g, 'brakehose', route, 0.0036, n=10, seg=7)
        hose_paths[sd] = catmull(route, 7)[0]
    g.box('metal', junction, (0.030, 0.017, 0.018), r=0.004)
    g.box('metal', fork_axis(0.700), (0.215, 0.066, 0.026), r=0.007, rot=(rake, 0, 0))                    # the upper yoke
    g.box('metal', fork_axis(0.590), (0.205, 0.072, 0.030), r=0.007, rot=(rake, 0, 0))                    # the lower yoke
    g.rod('metal', fork_axis(0.545), fork_axis(0.745), 0.021, segs=16)                                    # the steering stem and its nut
    g.rod('metal', fork_axis(0.712), fork_axis(0.724), 0.027, segs=16)
    # the front mudguard follows the wheel at a distance, and is wider in the middle
    g.part('forklow')
    pts = [(AXLE_F.y + 0.352 * cos(radians(a)), AXLE_F.z + 0.352 * sin(radians(a))) for a in range(16, 146, 10)]
    hws = [0.040, 0.056, 0.070, 0.080, 0.085, 0.086, 0.084, 0.080, 0.074, 0.066, 0.056, 0.046, 0.040, 0.034]
    g.sweep('fender', pts, hws[:len(pts)], 0.0035, rad=0.002, seg=2)
    g.part('steer')
    # the bars
    if style < 2:
        g_pts = lambda sd: [fork_axis(0.612, sd * 0.090), V(sd * 0.150, 0.448, 0.878), V(sd * 0.220, 0.428, 0.893), V(sd * 0.262, 0.404, 0.905)]
        bar_y, bar_z = GRIP_FAIRING.y, GRIP_FAIRING.z
    else:
        g_pts = lambda sd: [V(sd * 0.045, 0.404, 0.975), V(sd * 0.150, 0.386, 0.992), V(sd * 0.225, 0.356, 1.000), V(sd * 0.262, 0.340, 1.000)]
        bar_y, bar_z = GRIP_NAKED.y, GRIP_NAKED.z
    for sd in (-1, 1):
        pipe(g, 'metal', g_pts(sd), 0.0108, n=10, ref=V(0, 1, 0))
        bar_grip(g, sd, bar_y, bar_z)
        pivot = V(sd * 0.209, bar_y + 0.030, bar_z)
        lever_controls(g, sd, pivot, junction)
        if style == 2:
            rearview_mirror(g, sd, pivot + V(sd * 0.013, 0, 0.011),
                            V(sd * 0.344, 0.398, 1.119), round_head=True)
        lever = [pivot, V(sd * 0.236, bar_y + 0.057, bar_z - 0.004),
                 V(sd * 0.295, bar_y + 0.064, bar_z - 0.016),
                 V(sd * 0.345, bar_y + 0.047, bar_z - 0.015)]
        pipe(g, 'metal', lever, 0.0039, 0.0060, n=10, ref=V(0, 0, 1))
        blob(g, 'metal', lever[-1], (0.0073, 0.0073, 0.005), segs=12)
    if style == 2:
        g.box('frame', V(0, 0.609, 1.002), (0.155, 0.075, 0.151), r=0.024, seg=4, rot=(-12, 0, 0))
        projector(g, V(0, 0.665, 1.049), 0.053)
        projector(g, V(0, 0.677, 0.950), 0.043)
        for sd in (-1, 1):
            g.box('frame', V(sd * 0.057, 0.634, 1.008), (0.019, 0.066, 0.124),
                  r=0.008, seg=4, rot=(-12, 0, 0))
        for sd in (-1, 1):
            bracket = [(0.452, 0.901), (0.464, 0.936), (0.592, 0.996),
                       (0.627, 0.984), (0.599, 0.953)]
            g.prism('metal', bracket, sd * 0.086, sd * 0.099, r=0.005, seg=3)
            for y, z in ((0.475, 0.930), (0.600, 0.975)):
                p = V(sd * 0.097, y, z)
                g.rod('steel', p, p + V(sd * 0.007, 0, 0), 0.0065, segs=10)
        g.box('frame', V(0, 0.524, 1.021), (0.125, 0.101, 0.022), r=0.008, seg=4)
        instruments(g, style)
        for sd in (-1, 1):
            bolt = V(sd * 0.084, 0.515, 1.145)
            pipe(g, 'frame', [V(sd * 0.071, 0.602, 1.044), V(sd * 0.079, 0.581, 1.079),
                              V(sd * 0.085, 0.546, 1.107), bolt],
                 [0.010, 0.011, 0.008, 0.010], [0.014, 0.016, 0.006, 0.007], n=14, seg=5)
            normal = V(0, 0.65, 0.76)
            g.rod('black', bolt - normal * 0.006, bolt + normal * 0.002, 0.0075, segs=16)
            g.rod('steel', bolt + normal * 0.001, bolt + normal * 0.004, 0.0045, segs=8)
    return hose_paths


def swing(g):
    g.part('swing', pivot=SWING_PIVOT)
    for sd in (-1, 1):
        x = sd * 0.114
        g.sweep('metal', [(-0.30, 0.450), (-0.38, 0.428), (-0.50, 0.388), (-0.62, 0.347), (-0.70, 0.318)], [0.020, 0.019, 0.015, 0.015, 0.015], [0.042, 0.038, 0.032, 0.027, 0.023], rad=0.006, seg=2, x=x)
        plate = [(-0.654, 0.335), (-0.678, 0.348), (-0.721, 0.346),
                 (-0.740, 0.331), (-0.745, 0.303), (-0.722, 0.280),
                 (-0.679, 0.278), (-0.654, 0.291)]
        g.prism('forkcast', plate, sd * 0.113, sd * 0.137, r=0.006, seg=4)
        g.lathe('metal', AXLE_R, [(sd * 0.130, 0.029), (sd * 0.138, 0.027),
                                 (sd * 0.142, 0.024), (sd * 0.142, 0.018),
                                 (sd * 0.130, 0.018)], axis='x', segs=32, loop=True)
        g.rod('steel', AXLE_R + V(sd * 0.138, 0, 0), AXLE_R + V(sd * 0.148, 0, 0), 0.016, segs=8)
        adjuster_x = sd * (0.126 if sd < 0 else 0.134)
        g.box('forkcast', V(adjuster_x, -0.745, 0.310), (0.018, 0.016, 0.025), r=0.003)
        pocket = [(-0.379, 0.426), (-0.418, 0.433), (-0.593, 0.382),
                  (-0.614, 0.363), (-0.590, 0.350), (-0.399, 0.397)]
        g.prism('metal', pocket, sd * 0.121, sd * 0.151, r=0.005, seg=3, cut=True)
        screw = V(adjuster_x, -0.736, 0.310)
        g.rod('steel', screw, screw + V(0, -0.031, 0), 0.0039, segs=12)
        for offset in (-0.010, -0.022):
            g.rod('metal', screw + V(0, offset, 0), screw + V(0, offset - 0.005, 0), 0.0066, segs=6)
    g.box('metal', V(0, -0.379, 0.428), (0.240, 0.038, 0.035), r=0.010)  # ahead of the tyre crown
    g.box('black', V(0, -0.34, 0.455), (0.225, 0.050, 0.030), r=0.008)  # bridge to the shock linkage
    hose = caliper(g, AXLE_R, 1, 0.060, radians(29), 0.130, 0.76, rear=True)
    carrier = [(-0.718, 0.321), (-0.690, 0.340), (-0.634, 0.358),
               (-0.610, 0.385), (-0.576, 0.390), (-0.560, 0.372),
               (-0.591, 0.348), (-0.647, 0.328), (-0.685, 0.303)]
    g.prism('forkcast', carrier, 0.089, 0.101, r=0.006, seg=4)
    g.lathe('metal', AXLE_R, [(0.071, 0.016), (0.071, 0.021), (0.089, 0.022),
                             (0.118, 0.022), (0.118, 0.016)], axis='x', loop=True, segs=32)
    for y, z in ((-0.609, 0.368), (-0.579, 0.378)):
        bolt = V(0.083, y, z)
        g.rod('metal', bolt, bolt + V(0.022, 0, 0), 0.0075, segs=14)
        g.rod('steel', bolt + V(0.020, 0, 0), bolt + V(0.026, 0, 0), 0.0053, segs=8)
    pipe(g, 'black', [hose, V(0.122, -0.574, 0.408), V(0.126, -0.48, 0.435),
                      V(0.108, -0.339, 0.484)], 0.0032, n=8, seg=4)
    drive_chain(g)
    g.sweep('black', [(-0.310, 0.442), (-0.375, 0.413), (-0.490, 0.404), (-0.565, 0.404)],
            [0.010, 0.011, 0.011, 0.008], 0.004, x=CHAIN_X, rad=0.0014)


def foot_controls(g, side):
    """Folding footrest with distinct gearshift and rear-brake linkages."""
    peg_x = 0.179 if side < 0 else 0.151
    peg = V(side * peg_x, PEG.y, PEG.z)
    if side < 0:
        pipe(g, 'forkcast', [V(-0.122, -0.246, 0.481), V(-0.174, -0.245, 0.476),
                              V(-0.181, -0.236, 0.447), peg],
             [0.010, 0.010, 0.008, 0.010], n=14, seg=4)
        g.prism('forkcast', [(-0.277, 0.428), (-0.252, 0.450),
                             (-0.235, 0.440), (-0.242, 0.414), (-0.269, 0.408)],
                -0.173, -0.187, r=0.004, seg=3)
    else:
        g.box('forkcast', peg - V(side * 0.010, 0, 0), (0.036, 0.032, 0.022), r=0.005, seg=4)
    for y in (-0.012, 0.012):
        g.box('forkcast', peg + V(side * 0.013, y, 0), (0.024, 0.008, 0.021), r=0.003, seg=3)
    g.rod('steel', peg + V(side * 0.011, -0.017, 0),
          peg + V(side * 0.011, 0.017, 0), 0.0054, segs=12)
    g.prism('forkcast', [(PEG.y - 0.011, PEG.z + 0.006), (PEG.y + 0.011, PEG.z + 0.006),
                         (PEG.y + 0.010, PEG.z - 0.004), (PEG.y + 0.004, PEG.z - 0.009),
                         (PEG.y - 0.007, PEG.z - 0.008)],
            side * (peg_x + 0.010), side * 0.287, r=0.0025, seg=3)
    g.box('frame', V(side * 0.289, PEG.y, PEG.z - 0.001), (0.007, 0.019, 0.013), r=0.003, seg=3)
    for i in range(14):
        x = side * (peg_x + 0.019 + (0.265 - peg_x) * i / 13)
        for y, yaw in ((-0.0054, -26), (0.0054, 26)):
            g.box('steel', V(x, PEG.y + y, PEG.z + 0.0064),
                  (0.0034, 0.0107, 0.0035), r=0.0007, seg=2, rot=(0, 0, side * yaw))

    pivot = V(side * (0.188 if side < 0 else 0.165), -0.267, 0.417)
    toe = V(side * 0.207, -0.137, 0.379)
    spindle = 0.013 if side < 0 else 0.038
    g.rod('forkcast', pivot - V(side * spindle, 0, 0), pivot - V(side * 0.001, 0, 0), 0.012, segs=16)
    g.rod('steel', pivot, pivot + V(side * 0.006, 0, 0), 0.0075, segs=8)
    pipe(g, 'forkcast', [pivot, V(side * 0.176, -0.221, 0.394), toe],
         [0.0105, 0.0080, 0.0065], [0.0130, 0.0090, 0.0055], n=10, seg=4)
    if side < 0:
        g.rod('steel', toe, toe + V(-0.027, 0, 0), 0.006, segs=12)
        grip_end = toe + V(-0.027, 0, 0)
        g.rod('grip', toe + V(-0.005, 0, 0), grip_end, 0.0082, segs=16)
        for x in (0.008, 0.015, 0.022):
            g.rod('grip', toe + V(-x, 0, 0), toe + V(-x - 0.0018, 0, 0), 0.0089, segs=16)
        lower = pivot + V(0, -0.010, 0.043)
        upper = V(-0.167, -0.082, 0.482)
        g.rod('forkcast', pivot, lower, 0.0075, segs=10)
        g.rod('metal', V(-0.126, upper.y, upper.z), upper, 0.007, segs=12)
        g.rod('steel', lower, upper, 0.0035, segs=14)
        for end in (lower, upper):
            blob(g, 'metal', end, (0.0067, 0.0072, 0.0072), segs=12)
            g.rod('steel', end, end + V(-0.0075, 0, 0), 0.0046, segs=8)
    else:
        pad = toe + V(0.013, 0, 0.002)
        g.box('forkcast', pad, (0.030, 0.025, 0.007), r=0.003, seg=3)
        for y in (-0.008, 0, 0.008):
            g.box('steel', pad + V(0, y, 0.0042), (0.025, 0.0034, 0.0028), r=0.0008, seg=2)
        lower = pivot + V(0.003, -0.019, 0.009)
        cylinder = V(0.166, -0.279, 0.523)
        g.rod('forkcast', pivot, lower, 0.0075, segs=10)
        g.rod('steel', lower, cylinder, 0.0048, segs=12)
        g.rod('forkcast', cylinder - V(0, 0, 0.027), cylinder + V(0, 0, 0.026), 0.0106, segs=18)
        g.box('frame', cylinder - V(0.023, 0, 0), (0.042, 0.027, 0.048), r=0.003, seg=3)
        g.rod('black', cylinder + V(0, 0, 0.020), cylinder + V(0, 0, 0.029), 0.0112, segs=18)
        pipe(g, 'black', [cylinder + V(0, 0, 0.027), V(0.165, -0.310, 0.560),
                          V(0.136, -0.273, 0.592), V(0.112, -0.248, 0.625)],
             0.0032, n=10, seg=4)


def frame(g, style):
    g.part('body', pivot=(0, 0, 0))
    head_lower, head_upper = fork_axis(0.596), fork_axis(0.700)
    g.rod('frame', head_lower, head_upper, 0.034, segs=24)
    for start, end in ((0.595, 0.608), (0.685, 0.701)):
        g.rod('frame', fork_axis(start), fork_axis(end), 0.038, segs=24)
    for sd in (-1, 1):
        upper = V(sd * 0.114, -0.046, 0.797)
        rear = V(sd * 0.110, -0.248, 0.601)
        if style == 2:
            front = V(sd * 0.102, 0.243, 0.804)
            lower = V(sd * 0.115, 0.032, 0.661)
            pipe(g, 'frame', [head_upper + V(sd * 0.018, 0, -0.009),
                              V(sd * 0.082, 0.269, 0.878), upper, rear],
                 [0.014, 0.016, 0.017, 0.018], n=16, seg=5)
            pipe(g, 'frame', [head_lower + V(sd * 0.016, 0, 0), front, lower, rear],
                 [0.013, 0.014, 0.015, 0.016], n=16, seg=5)
            for a, b in ((front, upper), (upper, lower)):
                g.rod('frame', a, b, 0.011, segs=16)
            for node, opposite in ((front, upper), (upper, lower)):
                direction = (opposite - node).normalized()
                g.rod('frame', node + direction * 0.010, node + direction * 0.015, 0.013, segs=16)
            g.rod('frame', lower, V(sd * 0.100, lower.y, 0.613), 0.015, segs=16)
            g.rod('steel', V(sd * 0.112, lower.y, 0.634), V(sd * 0.128, lower.y, 0.634), 0.008, segs=8)
        else:
            main_spar = [head_upper + V(sd * 0.022, 0.013, -0.024),
                         V(sd * 0.079, 0.287, 0.888), V(sd * 0.107, 0.091, 0.849),
                         upper, V(sd * 0.118, -0.177, 0.714), rear]
            pipe(g, 'frame', main_spar, [0.018, 0.025, 0.028, 0.026, 0.023, 0.017],
                 [0.031, 0.043, 0.045, 0.041, 0.032, 0.024], n=16, seg=5)
            pipe(g, 'frame', [head_lower + V(sd * 0.016, 0, 0),
                              V(sd * 0.062, 0.342, 0.842), main_spar[1]],
                 [0.015, 0.022, 0.022], [0.023, 0.021, 0.020], n=14, seg=5)
        g.prism('frame', [(-0.261, 0.634), (-0.307, 0.615), (-0.334, 0.504),
                          (-0.333, 0.440), (-0.310, 0.420), (-0.278, 0.420),
                          (-0.254, 0.455), (-0.216, 0.561), (-0.220, 0.595)],
                sd * 0.089, sd * 0.125, r=0.012)
        pivot = V(sd * 0.124, SWING_PIVOT.y, SWING_PIVOT.z)
        g.rod('frame', pivot, pivot + V(sd * 0.009, 0, 0), 0.026, segs=24)
        g.rod('steel', pivot + V(sd * 0.009, 0, 0), pivot + V(sd * 0.012, 0, 0), 0.020, segs=24)
        g.rod('frame', pivot + V(sd * 0.012, 0, 0), pivot + V(sd * 0.015, 0, 0), 0.012, segs=12)
        g.prism('forkcast', [(-0.164, 0.491), (-0.276, 0.508), (-0.311, 0.470),
                            (-0.276, 0.435), (-0.259, 0.381), (-0.181, 0.385),
                            (-0.177, 0.416), (-0.224, 0.435), (-0.212, 0.458)],
                sd * 0.119, sd * 0.131, r=0.009)
        for y, z in ((-0.276, 0.483), (-0.286, 0.452)):
            bolt = V(sd * 0.131, y, z)
            g.rod('steel', bolt, bolt + V(sd * 0.004, 0, 0), 0.007, segs=8)
        g.prism('carbon', [(-0.315, 0.438), (-0.373, 0.456), (-0.351, 0.529), (-0.258, 0.520),
                           (-0.226, 0.495)], sd * 0.125, sd * 0.132, r=0.005)
        foot_controls(g, sd)


def rear_subframe(g, style):
    """Seat rails, stays and rubber-mounted seat pan."""
    g.part('body')
    for side in (-1, 1):
        shock_mount = V(side * 0.077, -0.266, 0.828)
        joint = V(side * 0.071, -0.366, 0.830)
        nodes = [V(side * 0.112, -0.065, 0.784), V(side * 0.098, -0.149, 0.805),
                 shock_mount, joint, V(side * 0.046, -0.475, 0.831),
                 V(side * 0.048, -0.689, 0.849), V(side * 0.038, -0.889, 0.888)]
        if style == 2:
            pipe(g, 'frame', nodes, 0.013, n=20, seg=6)
        else:
            pipe(g, 'frame', nodes, [0.015, 0.015, 0.015, 0.014, 0.012, 0.013, 0.011],
                 [0.020, 0.018, 0.017, 0.016, 0.014, 0.014, 0.012], n=20, seg=6)

        anchor = V(side * 0.114, -0.281, 0.593)
        stay = joint.lerp(anchor, 0.52) + V(0, -0.014, 0)
        pipe(g, 'frame', [anchor, stay, joint], [0.013, 0.011, 0.012], n=18, seg=6)
        g.prism('frame', [(-0.370, 0.834), (-0.385, 0.818), (-0.371, 0.802),
                          (-0.349, 0.793), (-0.338, 0.812), (-0.343, 0.831)],
                side * 0.064, side * 0.080, r=0.004, seg=3)
        for mount in (anchor, joint):
            washer = mount + V(side * (0.012 if mount == joint else 0.015), 0, 0)
            g.rod('metal', washer - V(side * 0.003, 0, 0), washer + V(side * 0.002, 0, 0),
                  0.008, segs=24)
            g.rod('steel', washer, washer + V(side * 0.005, 0, 0), 0.005, segs=8)
        for y, z, width in ((-0.281, 0.831, 0.060), (-0.394, 0.839, 0.062)):
            cushion = V(side * width, y, z)
            g.rod('metal', cushion - V(0, 0, 0.005), cushion + V(0, 0, 0.003), 0.012, segs=20)
            g.rod('black', cushion + V(0, 0, 0.002), cushion + V(0, 0, 0.014), 0.013, segs=24)

    g.loft('black', rr_rings([
        (-0.242, 0.047, 0.042, 0.844, 0.856, 0.006, 0.009),
        (-0.296, 0.079, 0.065, 0.841, 0.863, 0.009, 0.010),
        (-0.358, 0.096, 0.084, 0.842, 0.868, 0.010, 0.011),
        (-0.429, 0.084, 0.094, 0.851, 0.878, 0.010, 0.012),
        (-0.495, 0.072, 0.077, 0.870, 0.901, 0.010, 0.011),
        (-0.525, 0.060, 0.066, 0.885, 0.905, 0.008, 0.010),
    ], per=5, seg=5), cap=True)


def rear_shock(g):
    """The damper, sliding shaft and spring with independent pivots."""
    lower, upper = V(0, -0.364, 0.466), V(0, -0.266, 0.812)
    axis = (upper - lower).normalized()
    radial = axis.cross(V(1, 0, 0))
    orient = (degrees(atan2(axis.z, axis.y)), 0, 0)
    seat = upper - axis * 0.068

    g.part('body')
    cross = upper + V(0, 0, 0.016)
    g.rod('frame', cross - V(0.083, 0, 0), cross + V(0.083, 0, 0), 0.012, segs=20)
    for side in (-1, 1):
        x = side * 0.019
        g.rod('forkcast', cross + V(x, 0, 0.006), upper + V(x, 0, 0), 0.013, segs=18)
    g.part('swing')
    for side in (-1, 1):
        x = side * 0.019
        g.rod('forkcast', V(x, -0.354, 0.441), lower + V(x, 0, 0), 0.012, segs=18)

    g.part('shock_top', pivot=upper)
    g.lathe('frame', upper, [(-0.219, 0.014), (-0.215, 0.018), (-0.196, 0.019),
                            (-0.036, 0.019), (-0.027, 0.015), (-0.011, 0.011)], rot=orient, segs=32)
    g.lathe('metal', upper, [(-0.219, 0.013), (-0.219, 0.018), (-0.208, 0.018),
                            (-0.206, 0.015), (-0.206, 0.013)], rot=orient, loop=True, segs=32)
    g.lathe('gold', seat, [(0, 0.019), (0, 0.038), (0.004, 0.038), (0.010, 0.030),
                           (0.017, 0.030), (0.018, 0.019)], rot=orient, loop=True, segs=36)
    for k in range(12):
        angle = math.tau * k / 12
        tooth = seat + axis * 0.010 + (V(cos(angle), 0, 0) + radial * sin(angle)) * 0.029
        g.rod('gold', tooth - axis * 0.004, tooth + axis * 0.007, 0.0025, segs=8)
    for offset in (0.020, 0.025, 0.030, 0.035):
        g.lathe('metal', seat, [(offset, 0.0185), (offset + 0.0014, 0.021),
                               (offset + 0.0028, 0.0185)], rot=orient, loop=True, segs=32)
    reservoir = upper + V(0.052, 0, 0) - axis * 0.018
    pipe(g, 'forkcast', [upper - axis * 0.022, reservoir - axis * 0.012], [0.010, 0.009], n=14, seg=1)
    g.lathe('metal', reservoir, [(-0.071, 0.013), (-0.068, 0.017), (-0.019, 0.017),
                                (-0.015, 0.015)], rot=orient, segs=32)
    g.rod('gold', reservoir - axis * 0.070, reservoir - axis * 0.077, 0.014, segs=24)
    g.rod('steel', reservoir - axis * 0.077, reservoir - axis * 0.081, 0.006, segs=12)

    g.part('shock_rod', pivot=lower)
    g.rod('steel', lower + axis * 0.012, lower + axis * 0.212, 0.009, segs=28)
    g.lathe('forkcast', lower, [(0.007, 0.012), (0.024, 0.012), (0.040, 0.018),
                               (0.057, 0.018)], rot=orient, segs=28)
    g.lathe('metal', lower, [(0.046, 0.017), (0.046, 0.032), (0.052, 0.037),
                            (0.057, 0.037), (0.057, 0.017)], rot=orient, loop=True, segs=36)
    g.rod('black', lower + axis * 0.057, lower + axis * 0.080, 0.014, segs=24)

    for name, anchor in (('shock_top', upper), ('shock_rod', lower)):
        g.part(name)
        g.lathe('forkcast', anchor, [(-0.016, 0.008), (-0.016, 0.014), (0.016, 0.014),
                                     (0.016, 0.008)], axis='x', loop=True, segs=28)
        g.rod('steel', anchor - V(0.025, 0, 0), anchor + V(0.025, 0, 0), 0.007, segs=16)
        g.rod('metal', anchor + V(0.024, 0, 0), anchor + V(0.029, 0, 0), 0.009, segs=6)

    g.part('shock_spring', pivot=seat)
    bottom = lower + axis * 0.0615
    top = seat - axis * 0.0045
    spring = []
    for k in range(225):
        t = k / 224
        a = math.tau * 7 * t
        offset = V(cos(a), 0, 0) + radial * sin(a)
        height = 0.15 * t + 0.85 * t * t * (3 - 2 * t)
        spring.append(bottom.lerp(top, height) + offset * 0.030)
    pipe(g, 'shockcoat', spring, 0.0045, n=12, seg=1)


def coolant_hose(g, route, radius):
    """Moulded rubber with a captive worm-drive clamp at each end."""
    pipe(g, 'coolant', route, radius, n=16, seg=7)
    for end, neighbor in ((route[0], route[1]), (route[-1], route[-2])):
        axis = (neighbor - end).normalized()
        band = end + axis * 0.0065
        g.rod('steel', band - axis * 0.0027, band + axis * 0.0027, radius + 0.0015, segs=22)
        radial = V(1 if end.x > 0 else -1, 0, 0)
        radial = (radial - axis * axis.dot(radial)).normalized()
        screw = band + radial * (radius + 0.002)
        g.box('metal', screw, (0.006, 0.008, 0.007), r=0.0014, seg=3)
        tangent = axis.cross(radial).normalized()
        g.rod('steel', screw, screw + tangent * 0.005, 0.0027, segs=8)


def radiator(g):
    """Curved coolant tubes, corrugated fin ribbons, end tanks and mounts."""
    half = 0.111
    low, high = 0.512, 0.711

    def point(x, z, depth=0.0):
        return V(x, 0.302 + 0.17 * (z - 0.60) - 0.023 * (x / half) ** 2 - depth, z)

    xs = [half * (i / 6 - 1) for i in range(13)]
    pitch = (high - low) / 22
    for row in range(23):
        z = low + pitch * row
        pipe(g, 'radiator', [point(x, z, 0.009) for x in xs], 0.0021, 0.009,
             n=8, seg=1, ref=V(0, 0, 1))

    bm = g._bm('radiator')
    n0 = len(bm.faces)
    for row in range(22):
        z = low + pitch * row
        ribbon = []
        for i in range(49):
            x = half * (i / 24 - 1)
            level = z + (0.0084 if i % 2 else 0.0016)
            ribbon.append([bm.verts.new(point(x, level + dz, depth))
                           for dz, depth in ((-0.00024, 0.002), (0.00024, 0.002),
                                              (0.00024, 0.017), (-0.00024, 0.017))])
        for a, b in zip(ribbon, ribbon[1:]):
            for i in range(4):
                j = (i + 1) % 4
                bm.faces.new((a[i], a[j], b[j], b[i]))
        bm.faces.new(ribbon[0][::-1])
        bm.faces.new(ribbon[-1])
    g._fin(bm, n0)

    for z in (low - 0.004, high + 0.004):
        pipe(g, 'forkcast', [point(x, z, 0.011) for x in xs], 0.004, 0.013,
             n=8, seg=1, ref=V(0, 0, 1))
    for sd in (-1, 1):
        side = sd * (half + 0.008)
        spine = [point(side, z, 0.015) for z in (low + 0.004, 0.540, 0.646, high - 0.005)]
        pipe(g, 'forkcast', spine, [0.010, 0.015, 0.016, 0.009], [0.014, 0.020, 0.021, 0.013],
             n=14, seg=5)
        pipe(g, 'steel', [p + V(sd * 0.008, 0.010, 0) for p in spine], 0.0015, n=8, seg=4)
        for rad_z, frame_y, frame_z in ((0.676, 0.227, 0.798), (0.529, 0.244, 0.479)):
            lug = point(side, rad_z, 0.013)
            mount = V(sd * 0.105, frame_y, frame_z)
            pipe(g, 'frame', [lug, lug.lerp(mount, 0.42) + V(sd * 0.012, -0.003, 0), mount],
                 [0.007, 0.010, 0.009], n=9, seg=3)
            g.rod('black', lug, lug + V(sd * 0.014, 0, 0), 0.0076, segs=16)
            g.rod('steel', lug + V(sd * 0.012, 0, 0), lug + V(sd * 0.018, 0, 0), 0.0048, segs=8)
        if sd > 0:
            outlet = point(side, 0.646, 0.014)
            elbow = outlet + V(0.022, -0.022, 0.011)
            flange = V(0.102, 0.150, 0.688)
            spigot = V(0.134, 0.154, 0.702)
            g.rod('headalloy', flange, flange + V(0.020, 0.001, 0.005), 0.016, segs=22)
            route = [elbow, V(0.151, 0.221, 0.672), V(0.153, 0.181, 0.691), spigot]
        else:
            outlet = point(side, 0.523, 0.014)
            elbow = outlet + V(-0.023, -0.023, -0.006)
            flange = V(-0.121, 0.094, 0.374)
            spigot = V(-0.144, 0.113, 0.392)
            g.rod('forkcast', flange, flange + V(-0.012, 0.005, 0.009), 0.015, segs=22)
            route = [elbow, V(-0.154, 0.203, 0.489), V(-0.155, 0.161, 0.428), spigot]
        g.rod('forkcast', outlet, elbow + (route[1] - elbow).normalized() * 0.010, 0.0105, segs=18)
        g.rod('forkcast', flange, spigot + (route[-2] - spigot).normalized() * 0.011, 0.010, segs=18)
        coolant_hose(g, route, 0.0105 if sd < 0 else 0.010)


def cylinder_head(g):
    """Four scalloped jackets and a separate, tapered cam cover."""
    foot = V(0, 0.10, 0.47)
    tilt = (-18, 0, 0)
    basis = K.rotm(tilt).to_3x3()

    def at(x, y, z):
        return foot + basis @ V(x, y, z)

    for x in (-0.080, -0.027, 0.027, 0.080):
        jacket = [(0.007, 0.028), (0.023, 0.033), (0.060, 0.034),
                  (0.126, 0.035), (0.181, 0.032), (0.203, 0.029)]
        g.lathe('engine', at(x, 0, 0), jacket, axis='z', rot=tilt, squash=(1, 1.94), segs=32)
        for i, h in enumerate((0.037, 0.069, 0.101, 0.134, 0.165)):
            r = 0.038 - 0.0007 * abs(i - 2)
            fin = [(h - 0.0026, 0.031), (h - 0.0024, r - 0.0014),
                   (h - 0.0009, r), (h + 0.0008, r),
                   (h + 0.0021, r - 0.0014), (h + 0.0021, 0.031)]
            g.lathe('headalloy', at(x, 0, 0), fin, axis='z', rot=tilt, squash=(1, 1.88), segs=32, loop=True)

    def stack(role, layers):
        bm = g._bm(role)
        n0 = len(bm.faces)
        rings = []
        for h, width, depth in layers:
            outline = [(-width * 0.73, -depth), (width * 0.73, -depth),
                       (width, -depth * 0.42), (width, depth * 0.55),
                       (width * 0.81, depth), (-width * 0.81, depth),
                       (-width, depth * 0.55), (-width, -depth * 0.42)]
            rim = rpoly(outline, [0.010] * len(outline), seg=4)
            rings.append([bm.verts.new(at(x, y, h)) for x, y in rim])
        for a, b in zip(rings, rings[1:]):
            for i in range(len(a)):
                j = (i + 1) % len(a)
                bm.faces.new((a[i], a[j], b[j], b[i]))
        bm.faces.new(rings[0][::-1])
        bm.faces.new(rings[-1])
        g._fin(bm, n0)

    stack('engine', [(0.181, 0.098, 0.069), (0.193, 0.114, 0.081),
                     (0.222, 0.115, 0.085), (0.241, 0.105, 0.078)])
    stack('black', [(0.239, 0.105, 0.077), (0.246, 0.105, 0.077)])
    stack('headalloy', [(0.245, 0.107, 0.077), (0.252, 0.106, 0.078),
                        (0.269, 0.101, 0.069), (0.287, 0.092, 0.058),
                        (0.293, 0.082, 0.048)])
    for side in (-1, 1):
        for y in (-0.049, 0.047):
            x = side * 0.083
            g.rod('headalloy', at(x, y, 0.263), at(x, y, 0.290), 0.0105, segs=16)
            g.rod('black', at(x, y, 0.289), at(x, y, 0.292), 0.0080, segs=16)
            g.rod('steel', at(x, y, 0.291), at(x, y, 0.296), 0.0058, segs=8)
        pipe(g, 'headalloy', [at(side * 0.097, -0.052, 0.195), at(side * 0.109, -0.015, 0.209),
                              at(side * 0.109, 0.049, 0.214)], [0.0040, 0.0065, 0.0039],
             n=10, seg=4)
    for x in (-0.080, -0.027, 0.027, 0.080):
        pipe(g, 'black', [at(x, -0.056, 0.271), at(x, -0.088, 0.274),
                          at(x * 0.94, -0.108, 0.294), at(x * 0.81, -0.130, 0.303)],
             [0.0054, 0.0043, 0.0030, 0.0030], n=9, seg=4)


def engine(g, style):
    g.part('body')
    # The upper casting follows the crank and transmission shafts. The sump is a separate, shallower casting.
    cases = [(-0.233, 0.059, 0.068, 0.348, 0.425, 0.017, 0.019),
             (-0.193, 0.091, 0.103, 0.309, 0.458, 0.021, 0.027),
             (-0.103, 0.111, 0.124, 0.289, 0.474, 0.026, 0.031),
             (-0.006, 0.107, 0.122, 0.281, 0.474, 0.022, 0.027),
             (0.090, 0.092, 0.103, 0.291, 0.453, 0.029, 0.028),
             (0.163, 0.069, 0.086, 0.325, 0.436, 0.020, 0.028),
             (0.191, 0.057, 0.060, 0.360, 0.419, 0.013, 0.014)]
    g.loft('engine', rr_rings(cases, per=4, seg=4), cap=True)
    sump = [(-0.138, 0.051, 0.073, 0.272, 0.310, 0.011, 0.014),
            (-0.083, 0.068, 0.093, 0.251, 0.312, 0.010, 0.014),
            (0.013, 0.065, 0.093, 0.251, 0.315, 0.009, 0.014),
            (0.096, 0.052, 0.074, 0.275, 0.327, 0.013, 0.015)]
    g.loft('casecoat', rr_rings(sump, per=4, seg=3), cap=True)
    deck = [(-0.043, 0.079, 0.079, 0.419, 0.467, 0.014, 0.014),
            (0.012, 0.106, 0.099, 0.422, 0.536, 0.021, 0.017),
            (0.103, 0.098, 0.103, 0.420, 0.545, 0.017, 0.018),
            (0.182, 0.072, 0.094, 0.408, 0.535, 0.017, 0.019),
            (0.210, 0.058, 0.076, 0.429, 0.495, 0.015, 0.014)]
    g.loft('engine', rr_rings(deck, per=3, seg=3), cap=True)
    cylinder_head(g)

    def cover(side, y, z, radius, depth, bolt_count, squash):
        center = V(side * 0.107, y, z)
        profile = [(0.000, 0.94), (0.009, 1.0), (0.014, 1.0),
                   (0.023, 0.91), (depth - 0.006, 0.78), (depth, 0.67), (depth, 0)]
        g.lathe('casecoat', center, [(side * x, fraction * radius) for x, fraction in profile],
                segs=40, axis='x', squash=squash)
        gasket = [(side * x, fraction * radius) for x, fraction in
                  ((0.006, 0.969), (0.009, 1.007), (0.011, 1.008), (0.011, 0.955))]
        g.lathe('black', center, gasket, segs=40, axis='x', squash=squash, loop=True)
        for k in range(bolt_count):
            angle = 2 * pi * k / bolt_count
            radial = V(0, cos(angle) * squash[0], sin(angle) * squash[1])
            ear = center + radial * (0.99 * radius) + V(side * 0.006, 0, 0)
            stud = ear + V(side * 0.016, 0, 0)
            g.rod('casecoat', ear, stud, 0.009, segs=12)
            g.rod('steel', stud, stud + V(side * 0.004, 0, 0), 0.0044, segs=8)
            if k % 2 == 0:
                # Shallow stiffening ribs follow the dome down into the mounting ears.
                face = center + radial * (0.71 * radius) + V(side * (depth - 0.004), 0, 0)
                pipe(g, 'casecoat', [face, face.lerp(stud, 0.55), stud], [0.0030, 0.0046, 0.005], n=7, seg=1)
        plug = center + V(side * depth, 0, 0)
        g.lathe('metal', plug, [(0, 0.021), (side * 0.003, 0.020),
                               (side * 0.003, 0.014), (0, 0.014)], segs=28, axis='x', loop=True)
        g.rod('engine', plug, plug + V(side * 0.003, 0, 0), 0.0125, segs=10)

    cover(1, -0.055, 0.380, 0.092 if style != 1 else 0.080, 0.046, 8, (1.0, 0.91))
    cover(-1, -0.040, 0.383, 0.078, 0.041, 7, (0.94, 1.0))
    cover(-1, 0.079, 0.363, 0.042, 0.030, 5, (1.02, 0.89))
    # Cast-in ribs link the forward housing to the bottom joint where it projects below the fairing.
    for sd in (-1, 1):
        for y in (0.042, 0.071, 0.100):
            pipe(g, 'engine', [V(sd * 0.082, y - 0.012, 0.293), V(sd * 0.102, y, 0.334),
                               V(sd * 0.099, y + 0.008, 0.406)], [0.004, 0.006, 0.004], n=7, seg=1)
    radiator(g)
    if style == 2:
        for sd in (-1, 1):
            g.rod('frame', V(sd * 0.105, 0.252, 0.816), V(sd * 0.112, 0.137, 0.589), 0.024, segs=12)
    g.rod('steel', V(-0.118, SPROCKET_F.y, SPROCKET_F.z), V(-0.142, SPROCKET_F.y, SPROCKET_F.z), 0.016, segs=14)             # the output shaft


def silencer(g, start, tip):
    """A tapered canister with a rolled inlet, recessed tailpipe and hanger."""
    length = (tip - start).length
    axis = (tip - start).normalized()
    basis = V(0, 1, 0).rotation_difference(axis)
    rotation = tuple(degrees(v) for v in basis.to_euler())

    def at(x, y, z):
        return start + basis @ V(x, y, z)

    pipe(g, 'titan', [V(0.0, -0.068, 0.240), V(0.056, -0.158, 0.246),
                     start - axis * 0.050, start + axis * 0.012],
         [0.044, 0.043, 0.0374, 0.0374], n=32)

    g.lathe('titan', start, [(-0.006, 0.0368), (-0.006, 0.0382), (0.008, 0.0383),
                            (0.035, 0.045), (0.066, 0.052), (length * 0.34, 0.057),
                            (length * 0.72, 0.055), (length - 0.022, 0.049),
                            (length - 0.009, 0.0475), (length - 0.009, 0.044),
                            (0.025, 0.034), (-0.006, 0.034)],
            segs=52, axis='y', rot=rotation, loop=True)
    g.lathe('metal', start, [(-0.011, 0.0366), (-0.010, 0.0388),
                            (0.002, 0.0388), (0.005, 0.0380), (0.004, 0.0366)],
            segs=44, axis='y', rot=rotation, loop=True)

    g.lathe('carbon', tip, [(-0.024, 0.0470), (-0.017, 0.0491), (-0.004, 0.0482),
                           (0.011, 0.0438), (0.019, 0.0395), (0.019, 0.0278),
                           (0.009, 0.0271), (-0.024, 0.0328)],
            segs=48, axis='y', rot=rotation, loop=True)
    g.lathe('tailpipe', tip, [(-0.064, 0.028), (0.011, 0.0279), (0.017, 0.0277),
                             (0.019, 0.0258), (0.016, 0.0231), (-0.064, 0.0231)],
            segs=40, axis='y', rot=rotation, loop=True)
    g.rod('black', tip - axis * 0.072, tip - axis * 0.063, 0.0240, segs=32)
    for angle in (pi / 4, 3 * pi / 4, 5 * pi / 4, 7 * pi / 4):
        fastener = at(0.034 * cos(angle), length + 0.018, 0.034 * sin(angle))
        g.rod('steel', fastener, fastener + axis * 0.002, 0.0026, segs=12)
        g.rod('black', fastener + axis * 0.0019, fastener + axis * 0.0021, 0.00135, segs=6)

    band = start + axis * (length * 0.39)
    g.lathe('metal', band, [(-0.010, 0.0554), (-0.009, 0.0573), (0.009, 0.0573),
                           (0.010, 0.0554)], segs=48, axis='y', rot=rotation, loop=True)
    mount = at(0.019, length * 0.39, 0.054)
    anchor = V(0.131, -0.265, 0.460)
    pipe(g, 'forkcast', [mount, mount.lerp(anchor, 0.50) + V(0.017, 0, 0), anchor],
         [0.0105, 0.0080, 0.0105], [0.0055, 0.0050, 0.0065], n=12, seg=4, ref=V(0, 1, 0))
    for p in (anchor, mount):
        g.rod('steel', p, p + V(0.007, 0, 0), 0.0048, segs=8)


def exhaust(g, style):
    g.part('body')
    for side in (-1, 1):
        junction = V(side * 0.038, -0.028, 0.246)
        for i, spacing in enumerate((0.028, 0.083)):
            x = side * spacing
            port = V(x, 0.258, 0.665)
            path = [port, V(x, 0.219, 0.567), V(x * 1.07, 0.216, 0.493), V(x * 1.13, 0.256, 0.410),
                    V(x * 1.12, 0.229, 0.297), V(x * 0.95, 0.130, 0.246),
                    junction + V(side * (0.011 if i else -0.011), 0.031, 0.002)]
            pipe(g, 'header', path, 0.0172, n=14)
            g.rod('casecoat', port + V(0, -0.019, 0.006), port + V(0, 0.010, -0.006), 0.024, segs=16)
            for index in (1, 4, 5):
                p = path[index]
                tangent = (path[index + 1] - path[index - 1]).normalized()
                pipe(g, 'titan', [p - tangent * 0.0019, p, p + tangent * 0.0019],
                     [0.01745, 0.0186, 0.01745], n=14, seg=1, cap=False)
        pipe(g, 'header', [junction + V(0, 0.052, 0.001), junction, V(side * 0.027, -0.081, 0.240)],
             [0.028, 0.029, 0.025], n=16)
    start = (V(0.174, -0.28, 0.315), V(0.184, -0.375, 0.414), V(0.174, -0.28, 0.307))[style]
    tip = (V(0.232, -0.68, 0.455), V(0.225, -0.595, 0.497), V(0.239, -0.77, 0.486))[style]
    silencer(g, start, tip)


# ----------------------------------------------------------------------------- the bodywork
# The fairing with its belly pan, one shell: rows (y, hwb, hwm, hwt, zb, zm, zt, rb, rm, rt) of a flank loft (hex_outline). Ahead of y = 0.40 the lower edge keeps clear of the front wheel and its
# mudguard (they rise and turn); behind the wheel it drops to the belly, whose bottom stays above the collector of the exhaust (z 0.28).
FAIR = [
    (0.881, 0.060, 0.101, 0.077, 0.726, 0.769, 0.808, 0.012, 0.012, 0.016),
    (0.844, 0.084, 0.135, 0.090, 0.701, 0.771, 0.827, 0.019, 0.019, 0.021),
    (0.780, 0.101, 0.156, 0.104, 0.681, 0.773, 0.851, 0.023, 0.018, 0.029),
    (0.690, 0.111, 0.176, 0.119, 0.663, 0.791, 0.895, 0.027, 0.031, 0.035),
    (0.580, 0.125, 0.191, 0.128, 0.631, 0.800, 0.941, 0.031, 0.038, 0.040),
    (0.470, 0.131, 0.205, 0.139, 0.578, 0.803, 0.983, 0.035, 0.046, 0.043),
    (0.360, 0.144, 0.220, 0.122, 0.456, 0.784, 0.959, 0.044, 0.045, 0.045),
    (0.240, 0.151, 0.223, 0.091, 0.343, 0.737, 0.898, 0.049, 0.038, 0.035),
    (0.120, 0.143, 0.203, 0.075, 0.300, 0.696, 0.842, 0.052, 0.029, 0.030),
    (0.020, 0.152, 0.184, 0.073, 0.285, 0.662, 0.790, 0.050, 0.026, 0.030),
    (-0.080, 0.128, 0.150, 0.067, 0.285, 0.612, 0.730, 0.040, 0.030, 0.032),
    (-0.180, 0.085, 0.100, 0.060, 0.305, 0.600, 0.790, 0.030, 0.035, 0.030),
    (-0.260, 0.035, 0.050, 0.030, 0.345, 0.510, 0.640, 0.020, 0.020, 0.020),
]
TANK = [
    (0.370, 0.025, 0.034, 0.020, 0.935, 0.964, 0.985, 0.010, 0.012, 0.010),
    (0.300, 0.074, 0.105, 0.073, 0.900, 0.974, 1.023, 0.025, 0.030, 0.029),
    (0.180, 0.093, 0.152, 0.101, 0.864, 0.982, 1.052, 0.029, 0.038, 0.042),
    (0.040, 0.107, 0.167, 0.104, 0.844, 0.973, 1.042, 0.031, 0.044, 0.045),
    (-0.100, 0.103, 0.148, 0.094, 0.833, 0.948, 1.009, 0.031, 0.041, 0.042),
    (-0.200, 0.087, 0.116, 0.077, 0.836, 0.914, 0.954, 0.026, 0.033, 0.031),
    (-0.265, 0.069, 0.092, 0.057, 0.848, 0.892, 0.918, 0.024, 0.024, 0.021),
    (-0.285, 0.058, 0.070, 0.047, 0.854, 0.882, 0.901, 0.016, 0.018, 0.016),
]
TANK_NAKED = [
    (0.410, 0.022, 0.042, 0.023, 0.930, 0.961, 0.990, 0.010, 0.011, 0.010),
    (0.340, 0.073, 0.123, 0.078, 0.901, 0.978, 1.045, 0.020, 0.028, 0.032),
    (0.200, 0.112, 0.173, 0.113, 0.862, 0.986, 1.068, 0.039, 0.032, 0.042),
    (0.040, 0.106, 0.174, 0.119, 0.846, 0.979, 1.058, 0.044, 0.029, 0.045),
    (-0.100, 0.093, 0.150, 0.104, 0.843, 0.953, 1.030, 0.040, 0.031, 0.042),
    (-0.200, 0.083, 0.119, 0.090, 0.843, 0.921, 0.983, 0.029, 0.024, 0.035),
    (-0.261, 0.074, 0.094, 0.065, 0.848, 0.889, 0.923, 0.023, 0.023, 0.025),
    (-0.290, 0.056, 0.067, 0.046, 0.853, 0.875, 0.904, 0.019, 0.016, 0.017),
]
SEAT = [
    (-0.247, 0.066, 0.052, 0.853, 0.904, 0.016, 0.019),
    (-0.283, 0.086, 0.067, 0.854, 0.910, 0.018, 0.024),
    (-0.335, 0.114, 0.094, 0.856, 0.915, 0.023, 0.028),
    (-0.408, 0.122, 0.105, 0.861, 0.924, 0.024, 0.030),
    (-0.486, 0.109, 0.087, 0.874, 0.932, 0.021, 0.027),
    (-0.526, 0.087, 0.064, 0.895, 0.927, 0.013, 0.014),
]
# The seat cowl: a box with a bevelled top, its sides nearly upright up to the shoulder, which is where the side number plates are (PistaBikeMesh puts them at x 0.1135, z 0.89, y -0.64).
TAIL = [
    (-0.400, 0.062, 0.074, 0.056, 0.792, 0.872, 0.905, 0.022, 0.020, 0.022),
    (-0.500, 0.084, 0.102, 0.068, 0.775, 0.890, 0.922, 0.030, 0.030, 0.030),
    (-0.620, 0.100, 0.116, 0.076, 0.770, 0.912, 0.946, 0.034, 0.032, 0.034),
    (-0.760, 0.088, 0.106, 0.066, 0.795, 0.945, 0.982, 0.030, 0.030, 0.032),
    (-0.880, 0.068, 0.085, 0.053, 0.830, 0.953, 1.000, 0.024, 0.027, 0.025),
    (-0.950, 0.055, 0.069, 0.044, 0.869, 0.966, 1.009, 0.020, 0.022, 0.021),
    (-0.988, 0.041, 0.056, 0.035, 0.912, 0.974, 0.997, 0.015, 0.017, 0.013),
]
SCREEN = [(0.470, 0.150, 0.985, 0.012), (0.390, 0.156, 1.046, 0.022), (0.310, 0.146, 1.106, 0.030), (0.230, 0.120, 1.166, 0.034), (0.190, 0.084, 1.196, 0.030)]
# The joints of the fairing: the line where the upper fairing (the vent, the gills) meets the lower one (it climbs toward the nose and runs level under the knee), as (y, z) on the flank, and the
# distance of the section where the nose cone meets the rest. The quarter-turn fasteners sit a finger above the first line.
LOWER_SEAM = [(0.819, 0.761), (0.730, 0.733), (0.600, 0.690), (0.520, 0.662),
              (0.420, 0.600), (0.300, 0.535), (0.160, 0.495), (0.066, 0.477)]
ENGINE_REVEAL = [(-0.370, 0.366), (-0.130, 0.371), (-0.033, 0.407), (0.035, 0.471),
                 (0.063, 0.555), (0.049, 0.640), (0.010, 0.724), (-0.050, 0.782),
                 (-0.140, 0.846), (-0.370, 0.846)]
NOSE_SEAM_Y = 0.60


def fairing_shell(g, rows, style):
    """Loft the ducts and the thin-walled opening around the engine."""
    steps = 6
    corner_segments = 4
    rings = hex_rings(rows, per=steps, seg=corner_segments)
    bm = g._bm('paint')
    n0 = len(bm.faces)
    verts = [[bm.verts.new((x, y, z)) for x, z in outline] for y, outline in rings]
    points = len(verts[0])
    start, end = 5 * steps, 7 * steps
    # Each opening replaces the flat span between the rounded shoulder and lower edge.
    left = 3 * (corner_segments + 1) - 1
    right = 5 * (corner_segments + 1) - 1
    throat = 0.036 if style == 0 else 0.030
    for i, (front, rear) in enumerate(zip(verts, verts[1:])):
        for j in range(points):
            if start <= i < end and j in (left, right):
                continue
            k = (j + 1) % points
            bm.faces.new((front[j], front[k], rear[k], rear[j]))
    bm.faces.new(verts[0][::-1])

    def connect(frame, inset):
        for i in range(len(frame)):
            j = (i + 1) % len(frame)
            bm.faces.new((frame[i], frame[j], inset[j], inset[i]))

    # Start behind the ducts so their floors remain closed. The rear opening
    # has a return edge instead of the solid bulkhead left by a side cut.
    inner = []
    for y, outline in rings[8 * steps:]:
        center = V(0, y, (max(z for _, z in outline) + min(z for _, z in outline)) * 0.5)
        edge = [V(x, y, z) for x, z in outline]
        inner.append([bm.verts.new(p + (center - p).normalized() * 0.004) for p in edge])
    bm.faces.new(inner[0])
    for front, rear in zip(inner, inner[1:]):
        connect(rear, front)
    connect(verts[-1], inner[-1])

    for sd, low, high in ((-1, left + 1, left), (1, right, right + 1)):
        # The boundary is shared vertex-for-vertex with the undisturbed loft.
        walk = [(i, high, 1) for i in range(start, end + 1)]
        walk += [(i, low, -1) for i in range(end, start - 1, -1)]
        boundary = [verts[i][j] for i, j, _ in walk]
        for span, rise, depth in ((1.0, 1.0, 0.0), (0.89, 0.84, 0.009), (0.73, 0.68, 0.041)):
            recess = []
            for i, _, v in walk:
                u = 1 - 2 * (i - start) / (end - start)
                round_end = (abs(u) ** 6 + 1) ** (-1 / 6)
                y = 0.353 + 0.095 * u * span * round_end
                z = 0.656 + 0.36 * (y - 0.353) + throat * v * rise * round_end
                x = flank_x(rings, y, z) - depth
                recess.append(bm.verts.new((sd * x, y, z)))
            connect(boundary, recess)
            boundary = recess
        # Back the recess with a dark insert just forward of the moulded floor.
        insert = g._bm('black')
        liner = [insert.verts.new(v.co + V(sd * 0.0008, 0, 0)) for v in boundary]
        for i in range(len(boundary) // 2 - 1):
            ids = (i, i + 1, -2 - i, -1 - i)
            bm.faces.new([boundary[j] for j in ids])
            insert.faces.new([liner[j] for j in (ids if sd == 1 else ids[::-1])])
        for y in (0.318, 0.347, 0.376):
            z = 0.656 + 0.36 * (y - 0.353)
            x = flank_x(rings, y, z) - 0.029
            g.box('carbon', V(sd * x, y, z), (0.016, 0.007, 0.032),
                  r=0.002, seg=3, rot=(-18, 0, sd * -26))

    g._fin(bm, n0)
    return rings


NOSE_NUMBER = (0.148, 0.736, 0.824)
SIDE_NUMBER = (0.122, -0.640, 0.845, 0.920)


def number_decal(g, points):
    """Lay a thin UV patch over the painted surface with a uniform grid."""
    g.part('number_decals', pivot=(0, 0, 0), parent='body')
    decal = g._bm('race_decal')
    resolution = 24
    grid = [[decal.verts.new(points(i / resolution, j / resolution))
             for i in range(resolution + 1)] for j in range(resolution + 1)]
    for near, far in zip(grid, grid[1:]):
        for i in range(resolution):
            decal.faces.new((near[i], near[i + 1], far[i + 1], far[i]))
    g.part('body')


def nose_number(g, rings):
    width, tail, nose = NOSE_NUMBER

    def point(u, v):
        x, y = (0.5 - u) * width, nose + (tail - nose) * v
        outline = outline_at(rings, y)
        z = max(z0 + (z1 - z0) * (x - x0) / (x1 - x0)
                for (x0, z0), (x1, z1) in zip(outline, outline[1:] + outline[:1])
                if min(x0, x1) <= x <= max(x0, x1) and x1 != x0)
        return V(x, y, z + 0.00075)

    number_decal(g, point)


def tailwork(g):
    """Seat cowl, undertray, lamp and the physical mounts for the race numbers."""
    rings = hex_rings(TAIL, per=5, seg=4)
    g.loft('paint', rings, cap=True)
    g.loft('seat', rr_rings([(-0.617, 0.054, 0.045, 0.941, 0.953, 0.006, 0.006),
                             (-0.699, 0.060, 0.051, 0.959, 0.980, 0.009, 0.009),
                             (-0.804, 0.051, 0.042, 0.975, 1.003, 0.009, 0.009),
                             (-0.867, 0.037, 0.032, 0.989, 1.007, 0.006, 0.006)], per=4, seg=3), cap=True)
    g.loft('black', rr_rings([
        (-0.512, 0.059, 0.076, 0.755, 0.806, 0.013, 0.012),
        (-0.640, 0.072, 0.094, 0.752, 0.801, 0.019, 0.015),
        (-0.755, 0.065, 0.086, 0.774, 0.823, 0.018, 0.017),
        (-0.875, 0.052, 0.069, 0.815, 0.853, 0.016, 0.014),
        (-0.970, 0.043, 0.054, 0.864, 0.922, 0.013, 0.016),
        (-0.992, 0.035, 0.041, 0.895, 0.927, 0.009, 0.011),
    ], per=5, seg=4), cap=True)
    # A light pipe and individual brake optics follow the curved red lens.
    g.loft('black', rr_rings([(-0.968, 0.068, 0.064, 0.925, 0.971, 0.014, 0.012),
                              (-0.985, 0.064, 0.060, 0.930, 0.969, 0.013, 0.010),
                              (-1.005, 0.046, 0.052, 0.937, 0.965, 0.010, 0.009)], per=4, seg=4), cap=True)
    g.loft('tailglass', rr_rings([(-0.990, 0.058, 0.062, 0.932, 0.966, 0.011, 0.010),
                                  (-1.003, 0.050, 0.054, 0.936, 0.963, 0.010, 0.008),
                                  (-1.009, 0.033, 0.041, 0.939, 0.960, 0.007, 0.007)], per=4, seg=4), cap=True)
    light = [(-0.054, -1.001, 0.951), (-0.041, -1.008, 0.958), (-0.020, -1.010, 0.961),
             (0.0, -1.011, 0.962), (0.020, -1.010, 0.961), (0.041, -1.008, 0.958), (0.054, -1.001, 0.951)]
    pipe(g, 'taillight', [V(*p) for p in light], 0.0016, 0.0024, n=10, seg=4, ref=V(0, 1, 0))
    for x in (-0.032, -0.016, 0, 0.016, 0.032):
        g.rod('tailglass', V(x, -1.007, 0.948), V(x, -1.012, 0.948), 0.0040, segs=16)
        g.rod('taillight', V(x, -1.0115, 0.948), V(x, -1.013, 0.948), 0.0014, segs=10)

    g.box('black', V(0, -1.008, 0.853), (0.119, 0.009, 0.085), r=0.005, seg=4)
    for sd in (-1, 1):
        bracket = [(-0.897, 0.855), (-0.916, 0.878), (-0.999, 0.881),
                   (-1.010, 0.855), (-1.005, 0.811), (-0.987, 0.825)]
        g.prism('frame', bracket, sd * 0.037, sd * 0.052, r=0.004, seg=4)
        for y, z in ((-0.932, 0.861), (-0.997, 0.834)):
            p = V(sd * 0.051, y, z)
            g.rod('steel', p, p + V(sd * 0.004, 0, 0), 0.004, segs=10)
        width, mid, bottom, top = SIDE_NUMBER

        def point(u, v):
            y, z = mid + sd * (u - 0.5) * width, bottom + (top - bottom) * v
            return V(sd * (flank_x(rings, y, z) + 0.00075), y, z)

        number_decal(g, point)


def fuel_cap(g, rings):
    """Seat the filler neck and gasket in the curved painted tank."""
    y = 0.108

    def crown(at):
        return max(z for _, z in outline_at(rings, at))

    angle = atan2(crown(y + 0.015) - crown(y - 0.015), 0.030)
    rotation = (degrees(angle), 0, 0)
    basis = Euler((angle, 0, 0)).to_matrix()
    center = V(0, y, crown(y))

    def at(x, y, z):
        return center + basis @ V(x, y, z)

    g.lathe('paint', center, [(-0.013, 0), (-0.013, 0.035), (-0.008, 0.041),
                              (0.014, 0.041), (0.014, 0)],
            axis='z', rot=rotation, segs=64, cut=True)
    g.lathe('black', center, [(-0.010, 0.037), (-0.008, 0.0407), (0.0007, 0.0409),
                             (0.0014, 0.0395), (-0.001, 0.0375)],
            axis='z', rot=rotation, segs=64, loop=True)
    g.lathe('fuelcap', center, [(-0.007, 0.034), (-0.004, 0.0395), (0.001, 0.0397),
                               (0.0026, 0.0382), (0.0026, 0.0274), (0.0004, 0.0263),
                               (-0.006, 0.0263)],
            axis='z', rot=rotation, segs=64, loop=True)
    g.lathe('black', center, [(-0.007, 0), (-0.007, 0.0273), (0.0004, 0.0271), (0.0004, 0)],
            axis='z', rot=rotation, segs=56)
    g.lathe('fuelcap', center, [(-0.003, 0), (-0.003, 0.0258), (0.001, 0.0258),
                               (0.0035, 0.0236), (0.0035, 0)],
            axis='z', rot=rotation, segs=56)

    for i in range(5):
        theta = 2 * pi * i / 5 + pi / 2
        x, y = 0.0333 * cos(theta), 0.0333 * sin(theta)
        g.lathe('steel', at(x, y, 0.001), [(0, 0.0030), (0.0014, 0.0032),
                                           (0.0020, 0.0026), (0.0020, 0.00155),
                                           (0.0007, 0.00135)],
                axis='z', rot=rotation, segs=18, loop=True)
        g.rod('black', at(x, y, 0.0020), at(x, y, 0.0021), 0.00145, segs=6)

    g.box('frame', at(0, 0.007, 0.0037), (0.022, 0.026, 0.005), r=0.003, seg=4, rot=rotation)
    g.rod('fuelcap', at(-0.009, 0.018, 0.0052), at(0.009, 0.018, 0.0052), 0.0030, segs=16)
    g.rod('fuelcap', at(0, -0.001, 0.005), at(0, -0.001, 0.0061), 0.0052, segs=24)
    g.box('black', at(0.0007, -0.001, 0.0062), (0.0066, 0.0017, 0.0010), r=0.00045, rot=rotation)


def bodywork(g, style):
    g.part('body')
    fair = style < 2
    s = 0.97 if style == 1 else 1.0

    def fscaled(rows):                                                                                           # the half widths of a flank loft (columns 1, 2, 3)
        if style != 1:
            return rows
        # The supersport tapers toward the knee and has a higher, narrower lower fairing.
        return [(y, wb * 0.87, wm * 0.91, wt * s, zb + 0.038 * max(0, 1 - abs(y) / 0.62),
                 zm - 0.018, zt, rb, rm * 0.82, rt) for y, wb, wm, wt, zb, zm, zt, rb, rm, rt in rows]

    fr = fscaled(FAIR)
    if fair:
        rings = fairing_shell(g, fr, style)
        nose_number(g, rings)
        g.prism('paint', ENGINE_REVEAL, -0.255, 0.255, r=0.009, seg=3, cut=True)
        # A local opening underneath gives the headers room to emerge behind the radiator.
        g.box('paint', V(0, 0.224, 0.299), (0.238, 0.270, 0.304), r=0.019, seg=4, cut=True)
        windscreen(g, SCREEN, s)
        seam(g, rings, LOWER_SEAM)
        ring_seam(g, rings, NOSE_SEAM_Y)
        fasteners(g, rings, [(y, z + 0.020) for y, z in LOWER_SEAM[3:]])
        instruments(g, style)
        # A wraparound mask makes the two lamps and the centre duct one assembly.
        fascia = [(0.821, 0.145, 0.132, 0.748, 0.804, 0.012, 0.016),
                  (0.864, 0.116, 0.107, 0.745, 0.800, 0.011, 0.013),
                  (0.892, 0.078, 0.073, 0.749, 0.796, 0.009, 0.011)]
        g.loft('black', rr_rings(fascia, per=4, seg=4), cap=True)
        g.box('paint', V(0, 0.881, 0.757), (0.058, 0.070, 0.030), r=0.010, seg=4, cut=True)
        g.box('black', V(0, 0.902, 0.768), (0.059, 0.023, 0.022), r=0.004, cut=True)
        for sd in (-1, 1):
            yaw = sd * -26
            housing = V(sd * 0.087, 0.877, 0.780)
            g.box('paint', housing, (0.110, 0.064, 0.028), r=0.011, seg=4, rot=(4, 0, yaw), cut=True)
            g.box('black', housing - V(0, 0.017, 0), (0.122, 0.025, 0.033), r=0.012, seg=4, rot=(4, 0, yaw))
            if style == 0:
                # Individual projector lenses seated in dark bezels.
                for x, y, z, radius in ((0.066, 0.892, 0.780, 0.010), (0.098, 0.878, 0.780, 0.011)):
                    projector(g, V(sd * x, y + 0.003, z), radius * 1.12, yaw)
            else:
                for x in (0.058, 0.075, 0.092, 0.109):
                    y = 0.899 - (x - 0.058) * 0.47
                    g.box('steel', V(sd * x, y, 0.780), (0.016, 0.009, 0.012), r=0.003, seg=3, rot=(4, 0, yaw))
                    g.box('lens', V(sd * x, y + 0.004, 0.780), (0.012, 0.006, 0.006), r=0.002, seg=3, rot=(4, 0, yaw))
            for k in range(3):                                                                                     # the gills on the flank, ahead of the engine cutout
                c, rot = flank(rings, 0.194 - 0.031 * k, 0.690 - 0.015 * k, sd)
                g.box('black', c - V(sd * 0.004, 0, 0), (0.010, 0.033, 0.007), r=0.002, rot=(-30, rot[1], rot[2]))
            seat, _ = flank(rings, 0.428, 0.930, sd)
            rearview_mirror(g, sd, seat, V(sd * 0.310, 0.405, 1.060))
        tank = [(y, wb * s, wm * s, wt * s, zb, zm, zt, rb, rm, rt)
                for y, wb, wm, wt, zb, zm, zt, rb, rm, rt in TANK]
        tank_rings = hex_rings(tank, per=5, seg=4)
    else:
        tank_rings = hex_rings(TANK_NAKED, per=5, seg=4)
        windscreen(g, [(0.560, 0.110, 1.100, 0.010), (0.500, 0.115, 1.150, 0.014), (0.450, 0.095, 1.190, 0.012)])
        for sd in (-1, 1):
            # The shroud broadens around the end tank and tapers into the knee cutout.
            rows = [(0.114, 0.125, 0.139, 0.847, 0.901),
                    (0.191, 0.114, 0.161, 0.729, 0.895),
                    (0.262, 0.120, 0.170, 0.679, 0.887),
                    (0.327, 0.125, 0.176, 0.641, 0.860),
                    (0.388, 0.136, 0.164, 0.663, 0.812),
                    (0.411, 0.142, 0.150, 0.721, 0.780)]
            shells = []
            columns = list(zip(*rows))
            for i in range(4 * (len(rows) - 1) + 1):
                y, inside, outside, bottom, top = (spl(col, i / 4) for col in columns)
                outline = [(inside, bottom + 0.016), (outside - 0.011, bottom),
                           (outside, bottom + 0.11 * (top - bottom)),
                           (outside - 0.004, top - 0.014), (inside + 0.007, top)]
                section = rpoly(outline, [0.008] * len(outline), seg=4)
                shells.append((y, [(sd * x, z) for x, z in section]))
            g.loft('carbon', shells, cap=True)
            for y, z, outer in ((0.329, 0.803, 0.174), (0.335, 0.679, 0.175)):
                g.rod('metal', V(sd * outer, y, z), V(sd * (outer + 0.003), y, z), 0.0040, segs=10)
    g.loft('seat', rr_rings(SEAT, per=4, seg=4), cap=True)
    g.loft('paint', tank_rings, cap=True)
    uncut_panels = g._bm('paint').copy()
    fuel_cap(g, tank_rings)
    tailwork(g)
    return uncut_panels


def restore_panel_normals(g, uncut_panels, paint, smooth_deg):
    """Keep the moulded surfaces smooth around cut openings."""
    for edge in uncut_panels.edges:
        edge.smooth = edge.calc_face_angle(0.0) < radians(smooth_deg)
    for face in uncut_panels.faces:
        face.smooth = True
    source = g._obj('uncut_panels', uncut_panels)
    uncut_panels.free()
    body = g.objs['body']
    source.matrix_world = body.matrix_world.copy()
    mesh = body.data
    vertices = {v for face in mesh.polygons if mesh.materials[face.material_index] == paint
                for v in face.vertices}
    mask = body.vertex_groups.new(name='Panel normal transfer')
    mask_name = mask.name
    mask.add(sorted(vertices), 1.0, 'REPLACE')
    # Data Transfer needs a destination layer. Zero vectors keep the built-in
    # split normals at corners that do not map to the uncut shell.
    mesh.normals_split_custom_set([(0.0, 0.0, 0.0)] * len(mesh.loops))
    transfer = body.modifiers.new('Moulded surface normals', 'DATA_TRANSFER')
    transfer.object = source
    transfer.use_loop_data = True
    transfer.data_types_loops = {'CUSTOM_NORMAL'}
    transfer.loop_mapping = 'POLYINTERP_NEAREST'
    transfer.use_max_distance = True
    transfer.max_distance = 0.0007
    transfer.vertex_group = mask_name
    with bpy.context.temp_override(object=body):
        bpy.ops.object.modifier_apply(modifier=transfer.name)
    body.vertex_groups.remove(body.vertex_groups[mask_name])
    source_mesh = source.data
    bpy.data.objects.remove(source, do_unlink=True)
    bpy.data.meshes.remove(source_mesh)


def plates_preview(g, style):
    """Where the game puts the number plates (PistaBikeMesh.cs), as white boards: for the photographs only, they are not exported."""
    g.part('plates_preview', pivot=(0, 0, 0))
    if style == 2:
        g.box('plate', V(0, 0.539, 1.139), (0.156, 0.005, 0.080), r=0.001, rot=(40, 0, 0))
    for sd in (-1, 1):
        g.box('plate', V(sd * 0.1135, -0.64, 0.89), (0.008, 0.16, 0.094), r=0.001, rot=(0, 0, sd * -5))
    g.box('plate', V(0, -1.015, 0.853), (0.101, 0.004, 0.068), r=0.001)


# ----------------------------------------------------------------------------- the whole bike
def bike_materials(style, preview):
    """The materials of the photographs: one per role (the game makes its own from the names)."""
    M = {}

    def mk(role, color, rough, metal=0.0, coat=0.0, emit=None, alpha=1.0):
        M[role] = preview_material(role, color, rough, metal, coat, emit, alpha)
    colors = ((0.29, 0.006, 0.012), (0.007, 0.028, 0.20), (0.027, 0.034, 0.043))
    mk('paint', colors[style], 0.31, 0.18, 0.9)
    accents = ((0.80, 0.73, 0.61), (0.63, 0.31, 0.025), (0.28, 0.16, 0.075))
    mk('paint2', accents[style], 0.32, 0.25, 0.8)
    mk('frame', (0.07, 0.07, 0.075), 0.45, 0.8)
    mk('metal', (0.62, 0.63, 0.66), 0.32, 1.0)
    mk('steel', (0.55, 0.55, 0.57), 0.30, 1.0)
    mk('rim', (0.07, 0.075, 0.082), 0.33, 0.9)
    mk('rimlip', (0.52, 0.53, 0.55), 0.36, 0.9)
    mk('discF', (0.55, 0.55, 0.57), 0.30, 1.0)
    mk('discR', (0.55, 0.55, 0.57), 0.30, 1.0)
    mk('titan', (0.58, 0.55, 0.50), 0.28, 1.0)
    mk('header', (0.48, 0.40, 0.33), 0.34, 0.9)
    mk('casecoat', (0.23, 0.22, 0.20), 0.43, 0.70)
    mk('engine', (0.16, 0.16, 0.17), 0.45, 0.9)
    mk('black', (0.012, 0.012, 0.014), 0.45)
    mk('carbon', (0.02, 0.02, 0.022), 0.30, 0.3, 0.6)
    mk('fender', (0.02, 0.02, 0.022), 0.30, 0.3, 0.6)
    mk('forkcast', (0.45, 0.46, 0.48), 0.43, 0.84)
    mk('headalloy', (0.28, 0.30, 0.29), 0.46, 0.68)
    mk('brakehose', (0.019, 0.019, 0.021), 0.57)
    mk('coolant', (0.025, 0.026, 0.026), 0.69)
    mk('tailpipe', (0.067, 0.062, 0.055), 0.48, 0.68)
    mk('seat', (0.025, 0.025, 0.027), 0.55)
    mk('glass', (0.045, 0.05, 0.058), 0.16, 0.75)
    mk('lcd', (0.043, 0.061, 0.056), 0.24)
    mk('tachface', (0.027, 0.027, 0.025), 0.72)
    mk('tachneedle', (0.58, 0.030, 0.013), 0.42)
    mk('race_decal', (0.83, 0.82, 0.77), 0.34)
    mk('fuelcap', (0.49, 0.50, 0.52), 0.28, 0.85)
    mk('mirrorglass', (0.63, 0.65, 0.68), 0.11, 0.98)
    mk('smoke', (0.02, 0.022, 0.026), 0.04, 0.0, 0.0, None, 0.42)                                                 # the windscreen: smoked, seen through
    mk('gold', (0.80, 0.58, 0.14), 0.30, 1.0)
    mk('shockcoat', (0.67, 0.35, 0.015), 0.42, 0.0, 0.27)
    mk('caliper', (0.65, 0.05, 0.04), 0.30, 0.6)
    mk('grip', (0.015, 0.015, 0.016), 0.70)
    mk('handgrip', (0.022, 0.022, 0.023), 0.72)
    mk('fluidwindow', (0.20, 0.095, 0.027), 0.27, 0.03)
    mk('chain', (0.20, 0.195, 0.18), 0.43, 0.85)
    mk('chainpin', (0.42, 0.41, 0.38), 0.30, 0.90)
    mk('sprocket', (0.39, 0.40, 0.42), 0.38, 0.88)
    mk('radiator', (0.02, 0.02, 0.025), 0.60, 0.5)
    mk('treaded', (0.016, 0.016, 0.018), 0.78)
    mk('lens', (0.14, 0.17, 0.20), 0.10, 0.0, 0.4, (0.33, 0.37, 0.42))
    mk('taillight', (0.36, 0.011, 0.014), 0.20, 0.0, 0.35, (0.40, 0.022, 0.018))
    mk('tailglass', (0.23, 0.012, 0.018), 0.26, 0.0, 0.35)
    mk('plate', (0.92, 0.92, 0.90), 0.5)
    if preview:
        dial = M['tachface'].node_tree
        print_texture = dial.nodes.new('ShaderNodeTexImage')
        print_texture.image = bpy.data.images.load(os.path.join(OUT_DIR, 'TachometerFace.png'), check_existing=True)
        dial.links.new(print_texture.outputs['Color'], dial.nodes['Principled BSDF'].inputs['Base Color'])
        for roles, filename, size, relief in (
            (('carbon', 'fender'), 'CarbonTwill', 0.055, 0.00008),
            (('seat',), 'SeatGrain', 0.19, 0.00055),
            (('handgrip',), 'GripRubber', 0.075, 0.00027),
            (('engine',), 'CastAlloy', 0.14, 0.00020),
            (('frame',), 'CastAlloy', 0.14, 0.000115),
            (('forkcast',), 'ForgedAlloy', 0.085, 0.00010),
            (('brakehose',), 'BrakeBraid', 0.034, 0.00006),
            (('coolant',), 'TyreGrain', 0.077, 0.000045),
            (('radiator',), 'RadiatorAlloy', 0.060, 0.000025),
            (('headalloy',), 'HeadAlloy', 0.095, 0.00007),
            (('rim',), 'ForgedAlloy', 0.11, 0.00007),
            (('casecoat',), 'CeramicCoat', 0.12, 0.00009),
            (('shockcoat',), 'CeramicCoat', 0.034, 0.000045),
            (('chain',), 'NitridedSteel', 0.09, 0.00015),
            (('sprocket',), 'BrushedAlloy', 0.18, 0.00006),
            (('metal',), 'BrushedAlloy', 0.30, 0.000082),
            (('steel',), 'BrushedAlloy', 0.24, 0.000055),
            (('titan', 'header'), 'BrushedAlloy', 0.32, 0.00006),
            (('fuelcap',), 'BrushedAlloy', 0.10, 0.000035),
            (('treaded',), 'TyreGrain', 0.20, 0.00023),
        ):
            image = bpy.data.images.load(os.path.join(OUT_DIR, filename + '.png'), check_existing=True)
            image.colorspace_settings.name = 'Non-Color'
            for role in roles:
                nodes = M[role].node_tree.nodes
                links = M[role].node_tree.links
                scale = nodes.new('ShaderNodeVectorMath')
                scale.operation = 'SCALE'
                scale.inputs['Scale'].default_value = 1 / size
                links.new(nodes.new('ShaderNodeTexCoord').outputs['Object'], scale.inputs[0])
                scan = nodes.new('ShaderNodeTexImage')
                scan.image = image
                scan.projection = 'BOX'
                scan.projection_blend = 0.2
                links.new(scale.outputs[0], scan.inputs['Vector'])
                bump = nodes.new('ShaderNodeBump')
                bump.inputs['Distance'].default_value = relief
                links.new(scan.outputs['Color'], bump.inputs['Height'])
                links.new(bump.outputs['Normal'], nodes['Principled BSDF'].inputs['Normal'])
    return M


def build_bike(style, preview=False, plates=True):
    """Build the bike, optionally with the preview materials and number boards."""
    mats = bike_materials(style, preview)
    g = K.Gun('moto%d' % style)
    for role in ('paint', 'paint2', 'glass', 'smoke', 'seat', 'treaded', 'black', 'chain', 'chainpin', 'sprocket', 'discF', 'discR', 'radiator'):
        g.bevel[role] = 0.0
    hose_paths = fork(g, style)
    swing(g)
    g.part('front', pivot=AXLE_F)
    wheel(g, AXLE_F, False)
    g.part('rear', pivot=AXLE_R)
    wheel(g, AXLE_R, True)
    frame(g, style)
    rear_subframe(g, style)
    rear_shock(g)
    engine(g, style)
    exhaust(g, style)
    uncut_panels = bodywork(g, style)
    if preview and plates:
        plates_preview(g, style)
    smooth_deg = 40
    root = g.build(bevel=0.0007, smooth_deg=smooth_deg, material_fn=lambda role, gun: mats[role])
    tag_chain_mesh(g.objs['drive_chain'].data, mats['chain'])
    restore_panel_normals(g, uncut_panels, mats['paint'], smooth_deg)
    decal = g.objs['number_decals'].data
    decal_uv = decal.uv_layers.new(name='UVMap').data
    for loop in decal.loops:
        x, y, z = decal.vertices[loop.vertex_index].co
        if y > 0:
            width, tail, nose = NOSE_NUMBER
            decal_uv[loop.index].uv = (0.5 - x / width, (nose - y) / (nose - tail))
        else:
            width, mid, bottom, top = SIDE_NUMBER
            decal_uv[loop.index].uv = (0.5 + math.copysign(1, x) * (y - mid) / width, (z - bottom) / (top - bottom))
    for name, width in (('front', 0.060), ('rear', 0.095)):
        wheel_mesh = g.objs[name].data
        tyre_uv = wheel_mesh.uv_layers.new(name='UVMap').data
        for face in wheel_mesh.polygons:
            if wheel_mesh.materials[face.material_index] != mats['treaded']:
                continue
            for i in face.loop_indices:
                x, y, z = wheel_mesh.vertices[wheel_mesh.loops[i].vertex_index].co
                phase = math.atan2(z, y) * TREAD_COUNT / math.tau - tread_phase(x, width)
                groove = tread_depth(phase - round(phase))
                shoulder = abs(x) / width
                radius = math.hypot(y, z)
                tyre_uv[i].uv = groove * clamp((shoulder - 0.16) / 0.24, 0.0, 1.0) * clamp((radius - 0.274) / 0.029, 0.0, 1.0), shoulder
    steer = g.objs['steer'].data
    hose_uv = steer.uv_layers.new(name='UVMap').data
    hose_u = {}
    for face in steer.polygons:
        if steer.materials[face.material_index] != mats['brakehose']:
            continue
        for i in face.loop_indices:
            vertex = steer.loops[i].vertex_index
            if vertex not in hose_u:
                p = steer.vertices[vertex].co + HEAD
                path = hose_paths[1 if p.x > 0 else -1]
                candidates = []
                for j, (a, b) in enumerate(zip(path, path[1:])):
                    tangent = b - a
                    t = clamp((p - a).dot(tangent) / tangent.length_squared, 0.0, 1.0)
                    candidates.append(((p - a - t * tangent).length_squared, (j + t) / (len(path) - 1)))
                hose_u[vertex] = min(candidates)[1]
            hose_uv[i].uv = hose_u[vertex], 0.0
    part = 'steer' if style == 2 else 'body'
    panel = g.objs[part].data
    display_uv = (panel.uv_layers.get('UVMap') or panel.uv_layers.new(name='UVMap')).data
    unrotate = Euler((-radians(INSTRUMENT_TILT), 0, 0)).to_matrix()
    center = INSTRUMENT_CENTERS[style == 2]
    regions = {mats['lcd']: (LCD_CENTER, LCD_HALF_WIDTH, LCD_HALF_HEIGHT),
               mats['tachface']: (TACH_CENTER, TACH_RADIUS, TACH_RADIUS)}
    for face in panel.polygons:
        region = regions.get(panel.materials[face.material_index])
        if region is None:
            continue
        face_center, width, height = region
        for i in face.loop_indices:
            p = panel.vertices[panel.loops[i].vertex_index].co + g.pivots[part]
            local = unrotate @ (p - center) - face_center
            display_uv[i].uv = (0.5 + local.x / (2 * width), 0.5 + local.y / (2 * height))
    steer = g.objs['forklow'].data
    weave_uv = steer.uv_layers.new(name='UVMap').data
    for face in steer.polygons:
        if steer.materials[face.material_index] != mats['fender']:
            continue
        for i in face.loop_indices:
            p = steer.vertices[steer.loops[i].vertex_index].co
            weave_uv[i].uv = p.x, math.atan2(p.z, p.y) * 0.352
    return g, root
