"""Meshes from overlapping bmesh primitives, remeshed into one "organic" skin (the monk and the characters)."""
import bpy, bmesh
from mathutils import Vector, Matrix
from blender_scene import link, select_only


def bm_obj(bm, name, coll=None):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    link(ob, coll)
    return ob


def apply_all(ob):
    """Apply every modifier (evaluated mesh) without operators."""
    dg = bpy.context.evaluated_depsgraph_get()
    dg.update()
    ev = ob.evaluated_get(dg)
    me = bpy.data.meshes.new_from_object(ev, preserve_all_data_layers=True, depsgraph=dg)
    me.name = ob.name
    old = ob.data
    ob.modifiers.clear()
    ob.data = me
    if old.users == 0:
        bpy.data.meshes.remove(old)


def join_objects(name, obs):
    if len(obs) > 1:
        select_only(obs)
        bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active if len(obs) > 1 else obs[0]
    ob.name = name
    ob.data.name = name
    return ob


def bm_ellipsoid(bm, c, r, rot=None, seg=24):
    R = rot.to_4x4() if rot is not None else Matrix.Identity(4)
    M = Matrix.Translation(Vector(c)) @ R @ Matrix.Diagonal((r[0], r[1], r[2], 1.0))
    bmesh.ops.create_uvsphere(bm, u_segments=seg, v_segments=max(6, seg // 2), radius=1.0, matrix=M)


def bm_sphere(bm, c, r, seg=12):
    bmesh.ops.create_uvsphere(bm, u_segments=seg, v_segments=max(6, seg // 2), radius=r,
                              matrix=Matrix.Translation(Vector(c)))


def bm_capsule(bm, a, b, ra, rb, seg=14):
    a, b = Vector(a), Vector(b)
    d = b - a
    L = d.length
    if L < 1e-6:
        bm_sphere(bm, a, max(ra, rb), seg)
        return
    q = d.to_track_quat('Z', 'Y')
    M = Matrix.Translation((a + b) / 2) @ q.to_matrix().to_4x4()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=seg, radius1=ra, radius2=rb, depth=L, matrix=M)
    bm_sphere(bm, a, ra, seg)
    bm_sphere(bm, b, rb, seg)


def bm_chain(bm, pts, radii, seg=12):
    for i in range(len(pts) - 1):
        bm_capsule(bm, pts[i], pts[i + 1], radii[i], radii[i + 1], seg)


def assign(ob, *mats):
    ob.data.materials.clear()
    for m in mats:
        ob.data.materials.append(m)


def organic(name, fill, voxel, sm_iter=6, sm_fac=0.5, coll=None):
    """Union of overlapping primitives -> voxel remesh -> smoothing."""
    bm = bmesh.new()
    fill(bm)
    ob = bm_obj(bm, name, coll)
    m = ob.modifiers.new('remesh', 'REMESH')
    m.mode = 'VOXEL'
    m.voxel_size = voxel
    m.adaptivity = 0.0
    m.use_smooth_shade = True
    if sm_iter:
        s = ob.modifiers.new('smooth', 'SMOOTH')
        s.factor = sm_fac
        s.iterations = sm_iter
    apply_all(ob)
    return ob
