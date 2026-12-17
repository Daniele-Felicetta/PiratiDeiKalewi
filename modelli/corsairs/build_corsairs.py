"""
Blender 4.5 procedural generator for Pirati dei Kalewi enemy models.
Builds 8 rigged, textured, NLA-animated enemies (.blend + .glb):
  1. boarder.glb   (Arrembatore - twin-axe boarding pirate)
  2. harpooner.glb (Arpioniere - oilskin whaler with barbed harpoon)
  3. grenadier.glb (Granatiere - quilted red coat bomber with bandolier)
  4. keg.glb       (Barilotto - barefoot powder monkey hoisting powder keg)
  5. drowned.glb   (Naufrago - weathered skeletal drowned corsair with cutlass)
  6. hauler.glb    (Alatore - striped deckhand with marlinspike)
  7. shark.glb     (Squalo - sculpted desert sand-shark with jaw & tail rig)
  8. parrot.glb    (Pappagallo - scarlet macaw lookout with wing & tail rig)

Coordinate convention:
  Blender Z-up, character faces -Y (exports via glTF Y-up to Godot +Z, matching EnemyRig).
  Feet rest at Z = 0.0, humanoid eye height ~1.60 m, total height ~1.74 m.

NLA animation clips exported in every GLB (recognized automatically by GodotKit.CreatureClips):
  fermo, cammina, mischia, attacco, colpito, morte
"""

import math
import os
import sys
from pathlib import Path
import bpy
import bmesh
from mathutils import Vector, Euler, Matrix

ROOT = Path(__file__).resolve().parents[2]
TEX_DIR = ROOT / "godot" / "DesertPrototype" / "assets" / "Models" / "Corsairs"
OUT_GLB_DIR = TEX_DIR
OUT_BLEND_DIR = Path(__file__).resolve().parent / "blend"


# ------------------------------------------------------------------ Scene & Material helpers

def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.unit_settings.system = 'METRIC'
    sc.render.fps = 30
    return sc


def make_material(name, tex_file=None, tint=(1.0, 1.0, 1.0), roughness=0.72, metallic=0.0, emission=None, emission_strength=0.0):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    if emission is not None and emission_strength > 0.0:
        bsdf.inputs["Emission Color"].default_value = (*emission, 1.0)
        bsdf.inputs["Emission Strength"].default_value = emission_strength
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    tex_path = TEX_DIR / tex_file if tex_file else None
    if tex_path and tex_path.is_file():
        img = bpy.data.images.load(str(tex_path), check_existing=True)
        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.image = img
        if tint != (1.0, 1.0, 1.0):
            mix = nt.nodes.new("ShaderNodeMix")
            mix.data_type = 'RGBA'
            mix.blend_type = 'MULTIPLY'
            mix.inputs["Factor"].default_value = 1.0
            mix.inputs["B"].default_value = (*tint, 1.0)
            nt.links.new(tex.outputs["Color"], mix.inputs["A"])
            nt.links.new(mix.outputs["Result"], bsdf.inputs["Base Color"])
        else:
            nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    else:
        bsdf.inputs["Base Color"].default_value = (*tint, 1.0)
    return mat


def smooth_mesh(obj):
    me = obj.data
    me.polygons.foreach_set("use_smooth", [True] * len(me.polygons))
    me.update()


def auto_uv_box(obj, scale=1.6):
    """Assign clean box-projected UVs in bmesh so every procedural part maps textures seamlessly."""
    me = obj.data
    bm = bmesh.new()
    bm.from_mesh(me)
    uv_layer = bm.loops.layers.uv.verify()
    for face in bm.faces:
        n = face.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop in face.loops:
            co = loop.vert.co
            if az >= ax and az >= ay:
                u, v = co.x, co.y
            elif ax >= ay and ax >= az:
                u, v = co.y, co.z
            else:
                u, v = co.x, co.z
            loop[uv_layer].uv = (u * scale + 0.5, v * scale + 0.5)
    bm.to_mesh(me)
    bm.free()


def add_lathe_part(name, profile, segments=18, mat=None, location=(0, 0, 0), rotation=(0, 0, 0), scale=(1, 1, 1), oval=(1.0, 1.0)):
    """Create a smooth sculpted revolved mesh along local Z from [(radius, z), ...]."""
    bm = bmesh.new()
    rings = []
    for r, z in profile:
        if r <= 1e-4:
            v = bm.verts.new((0.0, 0.0, z))
            rings.append([v])
        else:
            ring = []
            for i in range(segments):
                a = 2.0 * math.pi * i / segments
                ring.append(bm.verts.new((math.cos(a) * r * oval[0], math.sin(a) * r * oval[1], z)))
            rings.append(ring)
    for k in range(len(rings) - 1):
        r0, r1 = rings[k], rings[k + 1]
        if len(r0) == 1 and len(r1) > 1:
            for i in range(segments):
                bm.faces.new((r0[0], r1[(i + 1) % segments], r1[i]))
        elif len(r1) == 1 and len(r0) > 1:
            for i in range(segments):
                bm.faces.new((r0[i], r0[(i + 1) % segments], r1[0]))
        elif len(r0) > 1 and len(r1) > 1:
            for i in range(segments):
                ni = (i + 1) % segments
                bm.faces.new((r0[i], r0[ni], r1[ni], r1[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    ob.location = location
    ob.rotation_euler = rotation
    ob.scale = scale
    if mat:
        ob.data.materials.append(mat)
    auto_uv_box(ob)
    smooth_mesh(ob)
    return ob


def add_box_part(name, size, mat=None, location=(0, 0, 0), rotation=(0, 0, 0), bevel=0.0):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=size, verts=bm.verts)
    if bevel > 0.0:
        bmesh.ops.bevel(bm, geom=bm.edges[:], offset=bevel, segments=2, affect='EDGES', clamp_overlap=True)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    ob.location = location
    ob.rotation_euler = rotation
    if mat:
        ob.data.materials.append(mat)
    auto_uv_box(ob)
    smooth_mesh(ob)
    return ob


def add_cylinder_part(name, r1, r2, height, segments=14, mat=None, location=(0, 0, 0), rotation=(0, 0, 0)):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segments, radius1=r1, radius2=r2, depth=height)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    ob.location = location
    ob.rotation_euler = rotation
    if mat:
        ob.data.materials.append(mat)
    auto_uv_box(ob)
    smooth_mesh(ob)
    return ob


def join_and_assign_bone(parts, name, arm_obj, bone_name):
    """Join parts into one mesh object, parent to armature, and weight 100% to bone_name."""
    bpy.ops.object.select_all(action='DESELECT')
    for p in parts:
        p.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    if len(parts) > 1:
        bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    ob.name = name
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    vg = ob.vertex_groups.new(name=bone_name)
    vg.add(list(range(len(ob.data.vertices))), 1.0, 'REPLACE')
    return ob


def finalize_skinned_mesh(bone_meshes, name, arm_obj):
    """Merge all bone-weighted submeshes into a single clean rigged mesh with Armature modifier."""
    bpy.ops.object.select_all(action='DESELECT')
    for ob in bone_meshes:
        ob.select_set(True)
    bpy.context.view_layer.objects.active = bone_meshes[0]
    if len(bone_meshes) > 1:
        bpy.ops.object.join()
    mesh_obj = bpy.context.view_layer.objects.active
    mesh_obj.name = name
    mesh_obj.parent = arm_obj
    mod = mesh_obj.modifiers.new(name="Armature", type='ARMATURE')
    mod.object = arm_obj
    smooth_mesh(mesh_obj)
    return mesh_obj


# ------------------------------------------------------------------ Animation & Export helpers

def push_action_to_nla(arm_obj, action_name):
    ad = arm_obj.animation_data
    if ad is None or ad.action is None:
        return
    act = ad.action
    act.name = action_name
    track = ad.nla_tracks.new()
    track.name = action_name
    start = int(act.frame_range[0])
    track.strips.new(action_name, start, act)
    ad.action = None


def set_bone_rot(arm_obj, bone_name, deg_xyz, frame):
    pb = arm_obj.pose.bones.get(bone_name)
    if pb is None:
        return
    pb.rotation_mode = 'XYZ'
    pb.rotation_euler = Euler((math.radians(deg_xyz[0]), math.radians(deg_xyz[1]), math.radians(deg_xyz[2])), 'XYZ')
    pb.keyframe_insert(data_path="rotation_euler", frame=frame)


def set_bone_loc(arm_obj, bone_name, loc_xyz, frame):
    pb = arm_obj.pose.bones.get(bone_name)
    if pb is None:
        return
    pb.location = Vector(loc_xyz)
    pb.keyframe_insert(data_path="location", frame=frame)


def clear_pose(arm_obj):
    for pb in arm_obj.pose.bones:
        pb.location = (0.0, 0.0, 0.0)
        pb.rotation_mode = 'XYZ'
        pb.rotation_euler = (0.0, 0.0, 0.0)
        pb.scale = (1.0, 1.0, 1.0)


def save_and_export(name):
    OUT_BLEND_DIR.mkdir(parents=True, exist_ok=True)
    OUT_GLB_DIR.mkdir(parents=True, exist_ok=True)
    blend_path = OUT_BLEND_DIR / f"{name}.blend"
    glb_path = OUT_GLB_DIR / f"{name}.glb"
    bpy.ops.file.pack_all()
    bpy.ops.wm.save_as_mainfile(filepath=str(blend_path))
    bpy.ops.export_scene.gltf(
        filepath=str(glb_path),
        export_format='GLB',
        export_yup=True,
        export_apply=False,
        export_animations=True,
        export_nla_strips=True,
        export_skins=True,
        export_materials='EXPORT',
        export_image_format='AUTO',
        export_optimize_animation_size=True,
    )
    print(f"[EXPORTED] {glb_path.name} ({glb_path.stat().st_size // 1024} KB)")


# ------------------------------------------------------------------ Humanoid Corsair Rig & Animations

def create_humanoid_armature(name, girth=1.0):
    arm_data = bpy.data.armatures.new(name + "_Arm")
    arm_obj = bpy.data.objects.new(name + "_Rig", arm_data)
    bpy.context.scene.collection.objects.link(arm_obj)
    bpy.context.view_layer.objects.active = arm_obj
    bpy.ops.object.mode_set(mode='EDIT')

    eb = arm_data.edit_bones
    def bone(bname, head, tail, parent=None):
        b = eb.new(bname)
        b.head = Vector(head)
        b.tail = Vector(tail)
        if parent:
            b.parent = eb[parent]
        return b

    sw = 0.20 * girth
    hw = 0.105 * girth
    bone("Hips",     (0, 0, 0.90),  (0, 0, 1.04))
    bone("Spine",    (0, 0, 1.04),  (0, 0, 1.38), "Hips")
    bone("Head",     (0, 0, 1.40),  (0, 0, 1.72), "Spine")

    for side, sx in (("L", 1.0), ("R", -1.0)):
        bone(f"UpperArm_{side}", (sx * sw, 0, 1.36),        (sx * (sw + 0.04), 0, 1.08), "Spine")
        bone(f"ForeArm_{side}",  (sx * (sw + 0.04), 0, 1.08), (sx * (sw + 0.05), -0.04, 0.80), f"UpperArm_{side}")
        bone(f"Thigh_{side}",    (sx * hw, 0, 0.88),        (sx * hw, 0, 0.48),          "Hips")
        bone(f"Shin_{side}",     (sx * hw, 0, 0.48),        (sx * hw, 0, 0.08),          f"Thigh_{side}")
        bone(f"Foot_{side}",     (sx * hw, 0, 0.08),        (sx * hw, -0.14, 0.02),      f"Shin_{side}")

    bpy.ops.object.mode_set(mode='OBJECT')
    return arm_obj


def animate_humanoid(arm_obj, style="boarder"):
    """Author 6 smooth NLA clips: fermo, cammina, mischia, attacco, colpito, morte."""
    bpy.context.view_layer.objects.active = arm_obj
    bpy.ops.object.mode_set(mode='POSE')
    arm_obj.animation_data_create()

    def new_clip(clip_name, end_frame):
        clear_pose(arm_obj)
        act = bpy.data.actions.new(clip_name)
        arm_obj.animation_data.action = act
        bpy.context.scene.frame_start = 1
        bpy.context.scene.frame_end = end_frame
        return act

    # 1. FERMO (idle loop: 60 frames = 2.0 s)
    new_clip("fermo", 60)
    for f, k in ((1, 0.0), (16, 1.0), (31, 0.0), (46, -1.0), (60, 0.0)):
        set_bone_loc(arm_obj, "Hips", (0, 0, 0.012 * k), f)
        set_bone_rot(arm_obj, "Hips", (0, 0, 2.5 * k), f)
        set_bone_rot(arm_obj, "Spine", (3.0 + 2.2 * k, 0, -2.5 * k), f)
        set_bone_rot(arm_obj, "Head", (-2.0 - 1.5 * k, 0, 4.0 * k), f)
        if style == "keg":
            set_bone_rot(arm_obj, "Spine", (14.0 + 2.5 * k, 0, 3.0 * k), f)
            set_bone_rot(arm_obj, "UpperArm_L", (-135.0, 0, 18.0), f)
            set_bone_rot(arm_obj, "ForeArm_L", (-65.0, 0, 0), f)
            set_bone_rot(arm_obj, "UpperArm_R", (-135.0, 0, -18.0), f)
            set_bone_rot(arm_obj, "ForeArm_R", (-65.0, 0, 0), f)
        elif style == "harpooner":
            set_bone_rot(arm_obj, "UpperArm_R", (-38.0 - 3.0 * k, 0, -12.0), f)
            set_bone_rot(arm_obj, "ForeArm_R", (-42.0, 0, 0), f)
            set_bone_rot(arm_obj, "UpperArm_L", (-22.0 + 3.0 * k, 0, 14.0), f)
            set_bone_rot(arm_obj, "ForeArm_L", (-30.0, 0, 0), f)
        else:
            set_bone_rot(arm_obj, "UpperArm_L", (-14.0 - 4.0 * k, 0, 12.0), f)
            set_bone_rot(arm_obj, "ForeArm_L", (-24.0 - 3.0 * k, 0, 0), f)
            set_bone_rot(arm_obj, "UpperArm_R", (-24.0 + 4.0 * k, 0, -12.0), f)
            set_bone_rot(arm_obj, "ForeArm_R", (-32.0 + 3.0 * k, 0, 0), f)
        set_bone_rot(arm_obj, "Thigh_L", (-4.0, 0, 2.0), f)
        set_bone_rot(arm_obj, "Shin_L", (7.0, 0, 0), f)
        set_bone_rot(arm_obj, "Thigh_R", (4.0, 0, -2.0), f)
        set_bone_rot(arm_obj, "Shin_R", (7.0, 0, 0), f)
    push_action_to_nla(arm_obj, "fermo")

    # 2. CAMMINA (walk/run loop: 24 frames = 0.8 s, speed-scaled by CreatureClips)
    new_clip("cammina", 24)
    walk_keys = (
        (1,   0.0,  32.0,  10.0, -28.0,  22.0,  1.0),
        (7,   0.032, 6.0,  46.0,   4.0,  14.0,  0.0),
        (13,  0.0, -28.0,  22.0,  32.0,  10.0, -1.0),
        (19,  0.032, 4.0,  14.0,   6.0,  46.0,  0.0),
        (24,  0.0,  32.0,  10.0, -28.0,  22.0,  1.0),
    )
    for f, bob, tl, sl, tr, sr, sw in walk_keys:
        set_bone_loc(arm_obj, "Hips", (0, 0, bob - 0.02), f)
        set_bone_rot(arm_obj, "Hips", (4.0, 0, 7.0 * sw), f)
        lean = 18.0 if style == "keg" else 10.0
        set_bone_rot(arm_obj, "Spine", (lean, 0, -9.0 * sw), f)
        set_bone_rot(arm_obj, "Head", (-6.0, 0, 4.0 * sw), f)
        set_bone_rot(arm_obj, "Thigh_L", (tl, 0, 0), f)
        set_bone_rot(arm_obj, "Shin_L", (sl, 0, 0), f)
        set_bone_rot(arm_obj, "Foot_L", (-sl * 0.35, 0, 0), f)
        set_bone_rot(arm_obj, "Thigh_R", (tr, 0, 0), f)
        set_bone_rot(arm_obj, "Shin_R", (sr, 0, 0), f)
        set_bone_rot(arm_obj, "Foot_R", (-sr * 0.35, 0, 0), f)
        if style == "keg":
            set_bone_rot(arm_obj, "UpperArm_L", (-138.0 + 4.0 * sw, 0, 18.0), f)
            set_bone_rot(arm_obj, "ForeArm_L", (-68.0, 0, 0), f)
            set_bone_rot(arm_obj, "UpperArm_R", (-138.0 - 4.0 * sw, 0, -18.0), f)
            set_bone_rot(arm_obj, "ForeArm_R", (-68.0, 0, 0), f)
        else:
            set_bone_rot(arm_obj, "UpperArm_L", (-12.0 - 26.0 * sw, 0, 10.0), f)
            set_bone_rot(arm_obj, "ForeArm_L", (-28.0 - 12.0 * max(0.0, sw), 0, 0), f)
            set_bone_rot(arm_obj, "UpperArm_R", (-18.0 + 26.0 * sw, 0, -10.0), f)
            set_bone_rot(arm_obj, "ForeArm_R", (-32.0 - 12.0 * max(0.0, -sw), 0, 0), f)
    push_action_to_nla(arm_obj, "cammina")

    # 3. MISCHIA (melee slash/chop: 26 frames = 0.87 s — crisp windup, strike at f14, follow-through)
    new_clip("mischia", 26)
    melee_keys = (
        (1,  (0, 0, 0.0),   (6, 0, 0),    (-20, 0, -12), (-25, 0, 0), (-15, 0, 12), (-25, 0, 0)),
        (9,  (0, 0.05, 0.02),(-12, 0, -28),(-138, 0, -26),(-52, 0, 0), (-45, 0, 22), (-40, 0, 0)),
        (14, (0, -0.10,-0.04),(22, 0, 26), (-22, 0, 18),  (-14, 0, 0), (18, 0, 26),  (-35, 0, 0)),
        (19, (0, -0.06,-0.02),(14, 0, 18), (12, 0, 12),   (-18, 0, 0), (6, 0, 18),   (-30, 0, 0)),
        (26, (0, 0, 0.0),   (4, 0, 0),    (-20, 0, -12), (-25, 0, 0), (-15, 0, 12), (-25, 0, 0)),
    )
    for f, hloc, sp, uR, fR, uL, fL in melee_keys:
        set_bone_loc(arm_obj, "Hips", hloc, f)
        set_bone_rot(arm_obj, "Spine", sp, f)
        set_bone_rot(arm_obj, "Head", (-sp[0] * 0.45, 0, -sp[2] * 0.5), f)
        set_bone_rot(arm_obj, "UpperArm_R", uR, f)
        set_bone_rot(arm_obj, "ForeArm_R", fR, f)
        set_bone_rot(arm_obj, "UpperArm_L", uL, f)
        set_bone_rot(arm_obj, "ForeArm_L", fL, f)
        set_bone_rot(arm_obj, "Thigh_L", (-14.0 if f == 14 else -4.0, 0, 0), f)
        set_bone_rot(arm_obj, "Shin_L", (26.0 if f == 14 else 8.0, 0, 0), f)
        set_bone_rot(arm_obj, "Thigh_R", (18.0 if f == 14 else 4.0, 0, 0), f)
        set_bone_rot(arm_obj, "Shin_R", (14.0 if f == 14 else 8.0, 0, 0), f)
    push_action_to_nla(arm_obj, "mischia")

    # 4. ATTACCO (throw/harpoon/bomb windup & release: 26 frames)
    new_clip("attacco", 26)
    for f, sp, uR, fR, uL in (
        (1,  (4, 0, 0),    (-25, 0, -12), (-30, 0, 0), (-20, 0, 12)),
        (10, (-14, 0, -34),(-145, 0, -20),(-45, 0, 0), (-68, 0, 18)),
        (16, (20, 0, 24),  (-55, 0, 10),  (-10, 0, 0), (14, 0, 24)),
        (26, (4, 0, 0),    (-25, 0, -12), (-30, 0, 0), (-20, 0, 12)),
    ):
        set_bone_rot(arm_obj, "Spine", sp, f)
        set_bone_rot(arm_obj, "UpperArm_R", uR, f)
        set_bone_rot(arm_obj, "ForeArm_R", fR, f)
        set_bone_rot(arm_obj, "UpperArm_L", uL, f)
    push_action_to_nla(arm_obj, "attacco")

    # 5. COLPITO (crisp hit flinch: 12 frames = 0.4 s)
    new_clip("colpito", 12)
    for f, sp, hd, arm in (
        (1,  (0, 0, 0),    (0, 0, 0),    (-18, 0, 12)),
        (4,  (-18, 0, 10), (-26, 0, -12),(-42, 0, 32)),
        (8,  (-6, 0, 4),   (-8, 0, -4),  (-26, 0, 18)),
        (12, (0, 0, 0),    (0, 0, 0),    (-18, 0, 12)),
    ):
        set_bone_rot(arm_obj, "Spine", sp, f)
        set_bone_rot(arm_obj, "Head", hd, f)
        set_bone_rot(arm_obj, "UpperArm_L", arm, f)
        set_bone_rot(arm_obj, "UpperArm_R", (arm[0], 0, -arm[2]), f)
    push_action_to_nla(arm_obj, "colpito")

    # 6. MORTE (natural articulated collapse onto the sand: 28 frames = 0.93 s)
    new_clip("morte", 28)
    death_keys = (
        (1,  (0, 0, 0.0),    (0, 0, 0),    (0, 0, 0),    (0, 0, 0),    (-18, 0, 12), (-18, 0, -12), (0, 0, 0),   (0, 0, 0)),
        (8,  (0, 0.14,-0.18),(-22, 0, 8),  (18, 0, 12),  (-15, 0, -10),(-52, 0, 34), (-44, 0, -28), (-28, 0, 0), (54, 0, 0)),
        (17, (0, 0.34,-0.56),(-62, 0, 16), (24, 0, 16),  (18, 0, -16), (-36, 0, 58), (-22, 0, -48), (-42, 0, 0), (76, 0, 0)),
        (28, (0, 0.48,-0.78),(-86, 0, 18), (12, 0, 12),  (28, 0, -22), (-16, 0, 68), (-8, 0, -56),  (-18, 0, 0), (32, 0, 0)),
    )
    for f, hloc, hrot, sp, hd, uL, uR, th, sh in death_keys:
        set_bone_loc(arm_obj, "Hips", hloc, f)
        set_bone_rot(arm_obj, "Hips", hrot, f)
        set_bone_rot(arm_obj, "Spine", sp, f)
        set_bone_rot(arm_obj, "Head", hd, f)
        set_bone_rot(arm_obj, "UpperArm_L", uL, f)
        set_bone_rot(arm_obj, "ForeArm_L", (-24, 0, 0), f)
        set_bone_rot(arm_obj, "UpperArm_R", uR, f)
        set_bone_rot(arm_obj, "ForeArm_R", (-36, 0, 0), f)
        set_bone_rot(arm_obj, "Thigh_L", th, f)
        set_bone_rot(arm_obj, "Shin_L", sh, f)
        set_bone_rot(arm_obj, "Thigh_R", (th[0] * 0.6, 0, -10), f)
        set_bone_rot(arm_obj, "Shin_R", (sh[0] * 0.7, 0, 0), f)
    push_action_to_nla(arm_obj, "morte")

    bpy.ops.object.mode_set(mode='OBJECT')


# ------------------------------------------------------------------ Shared Humanoid Body Builder

def build_humanoid_corsair(name, palette_fn, style="boarder", girth=1.0, skeletal=False):
    reset_scene()
    palette = palette_fn()
    arm = create_humanoid_armature(name, girth=girth)
    g = girth
    sw = 0.20 * g
    hw = 0.105 * g

    skin = palette["skin"]
    shirt = palette["shirt"]
    trousers = palette["trousers"]
    boots = palette["boots"]
    accent = palette["accent"]
    leather = palette["leather"]
    steel = palette["steel"]
    wood = palette["wood"]

    bone_meshes = []

    # --- HIPS (pelvis + waist sash/belt)
    hips_parts = [
        add_lathe_part("pelvis", [(0.001, 0.80), (0.145 * g, 0.84), (0.158 * g, 0.94), (0.140 * g, 1.04), (0.001, 1.06)],
                       segments=16, mat=trousers, oval=(1.08, 0.76)),
        add_lathe_part("belt", [(0.156 * g, 0.94), (0.168 * g, 0.96), (0.168 * g, 1.03), (0.154 * g, 1.05)],
                       segments=18, mat=accent, oval=(1.08, 0.78)),
        add_box_part("buckle", (0.065, 0.03, 0.065), mat=steel, location=(0, -0.125 * g, 0.995), bevel=0.006),
    ]
    bone_meshes.append(join_and_assign_bone(hips_parts, "M_Hips", arm, "Hips"))

    # --- SPINE (sculpted chest/coat/ribs + bandoliers + style props)
    spine_parts = []
    if skeletal:
        # sculpted spine + curved ribcage for Drowned
        spine_parts.append(add_cylinder_part("backbone", 0.034, 0.030, 0.42, 10, mat=skin, location=(0, 0.04, 1.22)))
        for rz in (1.13, 1.20, 1.27, 1.34):
            w = 0.145 if rz > 1.22 else 0.125
            spine_parts.append(add_lathe_part(f"rib_{rz}", [(w, rz - 0.014), (w + 0.012, rz), (w, rz + 0.014)],
                                              segments=16, mat=skin, oval=(1.08, 0.72)))
        # tattered vest strips
        spine_parts.append(add_lathe_part("tatter", [(0.155, 1.02), (0.172, 1.20), (0.185, 1.38)],
                                          segments=16, mat=shirt, oval=(1.08, 0.78)))
    else:
        spine_parts.append(add_lathe_part("chest",
            [(0.001, 1.00), (0.148 * g, 1.04), (0.168 * g, 1.18), (0.195 * g, 1.34), (0.162 * g, 1.42), (0.065 * g, 1.45)],
            segments=18, mat=shirt, oval=(1.12, 0.76)))
        # collar / scarf
        spine_parts.append(add_lathe_part("collar", [(0.092 * g, 1.39), (0.108 * g, 1.44), (0.088 * g, 1.48)],
                                          segments=14, mat=accent, oval=(1.05, 0.95)))
        # crossed leather straps
        for sign in (-1.0, 1.0):
            spine_parts.append(add_box_part(f"strap_{sign}", (0.042, 0.25 * g, 0.44), mat=leather,
                                            location=(0, 0, 1.21), rotation=(0, sign * 0.56, 0), bevel=0.005))

    if style == "grenadier":
        # bandolier of 3 iron bombs across chest
        for idx, (bx, bz) in enumerate(((-0.09, 1.29), (0.0, 1.21), (0.09, 1.13))):
            spine_parts.append(add_lathe_part(f"chest_bomb_{idx}",
                [(0.001, bz - 0.048), (0.042, bz - 0.03), (0.050, bz), (0.042, bz + 0.03), (0.001, bz + 0.048)],
                segments=12, mat=steel, location=(bx, -0.145 * g, 0)))
    elif style == "keg":
        # hoisted wooden powder keg across shoulders with iron hoops and glowing fuse
        keg_mat = palette["keg"]
        flame_mat = palette["flame"]
        spine_parts.append(add_lathe_part("keg_body",
            [(0.001, -0.26), (0.145, -0.26), (0.185, -0.12), (0.198, 0.0), (0.185, 0.12), (0.145, 0.26), (0.001, 0.26)],
            segments=16, mat=keg_mat, location=(0, 0.08, 1.66), rotation=(0, math.pi * 0.5, 0)))
        for hx in (-0.20, -0.07, 0.07, 0.20):
            r = 0.202 - abs(hx) * 0.17
            spine_parts.append(add_cylinder_part(f"hoop_{hx}", r, r, 0.024, 16, mat=steel,
                                                 location=(hx, 0.08, 1.66), rotation=(0, math.pi * 0.5, 0)))
        spine_parts.append(add_cylinder_part("fuse_cord", 0.012, 0.010, 0.11, 8, mat=leather, location=(0, 0.08, 1.89)))
        spine_parts.append(add_lathe_part("fuse_spark",
            [(0.001, 1.93), (0.032, 1.96), (0.018, 2.01), (0.001, 2.05)], segments=10, mat=flame_mat, location=(0, 0.08, 0)))
    elif style == "harpooner":
        # heavy rain-slicker coat tails
        spine_parts.append(add_lathe_part("coat_flare",
            [(0.20 * g, 0.74), (0.185 * g, 0.90), (0.168 * g, 1.05)], segments=16, mat=shirt, oval=(1.12, 0.84)))

    bone_meshes.append(join_and_assign_bone(spine_parts, "M_Spine", arm, "Spine"))

    # --- HEAD (sculpted head/skull + pirate headwear)
    head_parts = [
        add_lathe_part("neck", [(0.052, 1.40), (0.048, 1.49)], segments=12, mat=skin),
        add_lathe_part("cranium",
            [(0.001, 1.48), (0.078, 1.52), (0.098, 1.60), (0.095, 1.68), (0.068, 1.73), (0.001, 1.75)],
            segments=16, mat=skin, oval=(0.94, 1.05)),
        add_box_part("brow", (0.125, 0.032, 0.022), mat=leather if not skeletal else steel, location=(0, -0.092, 1.635), bevel=0.004),
    ]
    dark_eye = make_material("EyeDark", tint=(0.04, 0.035, 0.03), roughness=0.4)
    for ex in (-0.034, 0.034):
        head_parts.append(add_box_part(f"eye_{ex}", (0.022, 0.016, 0.016), mat=dark_eye, location=(ex, -0.094, 1.612), bevel=0.003))

    if style == "boarder":
        # indigo pirate headwrap + trailing scarf + face veil
        head_parts.append(add_lathe_part("wrap",
            [(0.104, 1.62), (0.114, 1.68), (0.096, 1.75), (0.001, 1.77)], segments=16, mat=shirt, oval=(0.98, 1.06)))
        head_parts.append(add_box_part("veil", (0.14, 0.05, 0.08), mat=accent, location=(0, -0.078, 1.545), bevel=0.01))
        head_parts.append(add_box_part("tail", (0.055, 0.025, 0.22), mat=shirt, location=(0.03, 0.10, 1.56), rotation=(0.35, 0, 0), bevel=0.005))
    elif style == "harpooner":
        # wide-brimmed sou'wester oilskin hat
        head_parts.append(add_lathe_part("souwester_brim",
            [(0.095, 1.66), (0.195, 1.64), (0.205, 1.655), (0.105, 1.69)], segments=18, mat=shirt, oval=(0.95, 1.18)))
        head_parts.append(add_lathe_part("souwester_crown",
            [(0.104, 1.67), (0.098, 1.75), (0.060, 1.79), (0.001, 1.80)], segments=16, mat=shirt))
    elif style == "grenadier":
        # classic pirate tricorn hat with gold/red band
        head_parts.append(add_lathe_part("tricorn_brim",
            [(0.10, 1.66), (0.21, 1.71), (0.18, 1.74), (0.10, 1.70)], segments=3, mat=leather, rotation=(0, 0, math.pi / 6)))
        head_parts.append(add_lathe_part("tricorn_crown",
            [(0.102, 1.66), (0.095, 1.76), (0.001, 1.78)], segments=14, mat=leather))
        head_parts.append(add_lathe_part("hat_band", [(0.105, 1.66), (0.105, 1.69)], segments=14, mat=accent))
    elif style in ("drowned", "hauler"):
        # knotted pirate bandana / knit sailor cap
        head_parts.append(add_lathe_part("cap",
            [(0.102, 1.63), (0.108, 1.70), (0.078, 1.76), (0.001, 1.78)], segments=16, mat=accent, oval=(0.96, 1.06)))

    bone_meshes.append(join_and_assign_bone(head_parts, "M_Head", arm, "Head"))

    # --- ARMS + WEAPONS
    for side, sx in (("L", 1.0), ("R", -1.0)):
        u_r = 0.036 if skeletal else 0.056 * g
        f_r = 0.028 if skeletal else 0.044 * g
        sleeve_mat = shirt if style in ("harpooner", "grenadier", "hauler") else skin

        ua_parts = [
            add_lathe_part(f"shld_{side}", [(0.001, -0.05), (u_r * 1.15, 0), (0.001, 0.05)], segments=12, mat=sleeve_mat,
                           location=(sx * sw, 0, 1.35)),
            add_cylinder_part(f"uarm_{side}", u_r * 0.88, u_r, 0.28, 12, mat=sleeve_mat,
                              location=(sx * (sw + 0.02), 0, 1.22), rotation=(0, -sx * 0.12, 0)),
        ]
        bone_meshes.append(join_and_assign_bone(ua_parts, f"M_UpperArm_{side}", arm, f"UpperArm_{side}"))

        fa_parts = [
            add_cylinder_part(f"farm_{side}", f_r * 0.80, f_r, 0.27, 12, mat=skin,
                              location=(sx * (sw + 0.045), -0.02, 0.94), rotation=(0.14, 0, 0)),
            add_lathe_part(f"hand_{side}", [(0.001, -0.045), (0.038, 0), (0.001, 0.045)], segments=10, mat=skin,
                           location=(sx * (sw + 0.05), -0.045, 0.79)),
        ]

        # Weapons attached to forearms/hands
        hx, hy, hz = sx * (sw + 0.05), -0.06, 0.79
        if style == "boarder":
            # twin boarding axes (one in each hand!)
            fa_parts.append(add_cylinder_part(f"axe_haft_{side}", 0.015, 0.017, 0.56, 10, mat=wood,
                                              location=(hx, hy - 0.18, hz + 0.02), rotation=(math.pi * 0.5, 0, 0)))
            fa_parts.append(add_box_part(f"axe_head_{side}", (0.022, 0.14, 0.17), mat=steel,
                                         location=(hx, hy - 0.42, hz - 0.03), bevel=0.004))
        elif style == "harpooner" and side == "R":
            # long barbed harpoon spear
            fa_parts.append(add_cylinder_part("harp_shaft", 0.016, 0.016, 1.55, 10, mat=wood,
                                              location=(hx, hy - 0.30, hz + 0.04), rotation=(math.pi * 0.5, 0, 0)))
            fa_parts.append(add_cylinder_part("harp_tip", 0.042, 0.001, 0.24, 8, mat=steel,
                                              location=(hx, hy - 1.12, hz + 0.04), rotation=(-math.pi * 0.5, 0, 0)))
        elif style == "grenadier" and side == "R":
            # iron grenade held ready
            fa_parts.append(add_lathe_part("hand_bomb",
                [(0.001, -0.07), (0.065, -0.04), (0.075, 0), (0.065, 0.04), (0.001, 0.07)],
                segments=12, mat=steel, location=(hx, hy - 0.06, hz - 0.02)))
        elif style == "drowned" and side == "R":
            # rusted pirate cutlass
            fa_parts.append(add_cylinder_part("cut_grip", 0.015, 0.017, 0.14, 8, mat=leather,
                                              location=(hx, hy - 0.02, hz), rotation=(math.pi * 0.5, 0, 0)))
            fa_parts.append(add_box_part("cut_blade", (0.012, 0.62, 0.052), mat=steel,
                                         location=(hx, hy - 0.38, hz + 0.01), bevel=0.003))
        elif style == "hauler" and side == "R":
            # heavy wooden belaying pin / club
            fa_parts.append(add_cylinder_part("pin", 0.018, 0.032, 0.46, 10, mat=wood,
                                              location=(hx, hy - 0.20, hz), rotation=(math.pi * 0.5, 0, 0)))

        bone_meshes.append(join_and_assign_bone(fa_parts, f"M_ForeArm_{side}", arm, f"ForeArm_{side}"))

    # --- LEGS & BOOTS
    for side, sx in (("L", 1.0), ("R", -1.0)):
        tr = 0.042 if skeletal else 0.076 * g
        sr = 0.032 if skeletal else 0.058 * g
        th_parts = [
            add_cylinder_part(f"thigh_{side}", tr * 0.82, tr, 0.41, 14, mat=trousers, location=(sx * hw, 0, 0.68)),
        ]
        bone_meshes.append(join_and_assign_bone(th_parts, f"M_Thigh_{side}", arm, f"Thigh_{side}"))

        sh_parts = [
            add_cylinder_part(f"shin_{side}", sr * 0.78, sr, 0.40, 14, mat=boots if not skeletal else skin, location=(sx * hw, 0, 0.28)),
        ]
        if not skeletal and style != "keg":
            sh_parts.append(add_lathe_part(f"boot_cuff_{side}", [(sr * 1.12, 0.36), (sr * 1.18, 0.42), (sr * 1.05, 0.44)],
                                           segments=14, mat=boots, location=(sx * hw, 0, 0)))
        bone_meshes.append(join_and_assign_bone(sh_parts, f"M_Shin_{side}", arm, f"Shin_{side}"))

        ft_parts = [
            add_box_part(f"foot_{side}", (0.095, 0.21, 0.075), mat=boots if style != "keg" else skin,
                         location=(sx * hw, -0.045, 0.038), bevel=0.018),
        ]
        bone_meshes.append(join_and_assign_bone(ft_parts, f"M_Foot_{side}", arm, f"Foot_{side}"))

    finalize_skinned_mesh(bone_meshes, name + "_Mesh", arm)
    animate_humanoid(arm, style=style)
    save_and_export(name)


# ------------------------------------------------------------------ Desert Sand-Shark (Squalo)

def build_shark():
    reset_scene()
    shark_skin = make_material("SharkSkin", "shark-skin.png", tint=(0.95, 0.92, 0.86), roughness=0.62)
    belly = make_material("SharkBelly", tint=(0.86, 0.81, 0.70), roughness=0.72)
    teeth = make_material("SharkTeeth", "weathered-bone.png", tint=(0.98, 0.95, 0.88), roughness=0.45)
    eye = make_material("SharkEye", tint=(0.04, 0.03, 0.03), roughness=0.2)

    arm_data = bpy.data.armatures.new("shark_Arm")
    arm = bpy.data.objects.new("shark_Rig", arm_data)
    bpy.context.scene.collection.objects.link(arm)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode='EDIT')
    eb = arm_data.edit_bones
    def bone(n, h, t, p=None):
        b = eb.new(n); b.head = Vector(h); b.tail = Vector(t)
        if p: b.parent = eb[p]
        return b
    bone("Body",   (0,  0.0, 0.50), (0, -0.85, 0.50))
    bone("Jaw",    (0, -0.45, 0.42),(0, -0.92, 0.36), "Body")
    bone("Tail1",  (0,  0.0, 0.50), (0,  0.65, 0.50), "Body")
    bone("Tail2",  (0,  0.65, 0.50),(0,  1.25, 0.55), "Tail1")
    bpy.ops.object.mode_set(mode='OBJECT')

    # Sculpted hydrodynamic front torso + dorsal & pectoral fins (facing -Y)
    body_parts = [
        add_lathe_part("shark_front",
            [(0.001, -1.05), (0.14, -0.90), (0.27, -0.62), (0.34, -0.25), (0.32, 0.12), (0.22, 0.25)],
            segments=20, mat=shark_skin, location=(0, 0, 0.50), rotation=(math.pi * 0.5, 0, 0), oval=(0.92, 0.88)),
        # dorsal fin
        add_box_part("dorsal_fin", (0.045, 0.42, 0.46), mat=shark_skin, location=(0, 0.02, 0.88), rotation=(-0.42, 0, 0), bevel=0.015),
    ]
    for sx in (-1.0, 1.0):
        body_parts.append(add_box_part(f"pec_{sx}", (0.44, 0.22, 0.04), mat=shark_skin,
                                       location=(sx * 0.42, -0.26, 0.34), rotation=(0.12, sx * 0.25, sx * 0.32), bevel=0.012))
        body_parts.append(add_box_part(f"eye_{sx}", (0.04, 0.05, 0.045), mat=eye, location=(sx * 0.18, -0.74, 0.56), bevel=0.01))
    # upper teeth
    for tx in (-0.11, -0.06, 0.0, 0.06, 0.11):
        body_parts.append(add_cylinder_part(f"ut_{tx}", 0.014, 0.002, 0.055, 6, mat=teeth,
                                            location=(tx, -0.82 + abs(tx) * 0.5, 0.41), rotation=(math.pi, 0, 0)))

    jaw_parts = [
        add_box_part("lower_jaw", (0.26, 0.44, 0.10), mat=belly, location=(0, -0.68, 0.33), bevel=0.03),
    ]
    for tx in (-0.09, -0.04, 0.04, 0.09):
        jaw_parts.append(add_cylinder_part(f"lt_{tx}", 0.012, 0.002, 0.048, 6, mat=teeth,
                                           location=(tx, -0.80 + abs(tx) * 0.5, 0.39)))

    t1_parts = [
        add_lathe_part("shark_mid", [(0.24, 0.0), (0.16, 0.65)], segments=16, mat=shark_skin,
                       location=(0, 0, 0.50), rotation=(math.pi * 0.5, 0, 0), oval=(0.85, 0.92)),
    ]
    t2_parts = [
        add_lathe_part("shark_rear", [(0.16, 0.60), (0.05, 1.15)], segments=14, mat=shark_skin,
                       location=(0, 0, 0.50), rotation=(math.pi * 0.5, 0, 0)),
        add_box_part("caudal_top", (0.035, 0.32, 0.52), mat=shark_skin, location=(0, 1.24, 0.72), rotation=(-0.55, 0, 0), bevel=0.012),
        add_box_part("caudal_bot", (0.035, 0.24, 0.32), mat=shark_skin, location=(0, 1.20, 0.36), rotation=(0.55, 0, 0), bevel=0.012),
    ]

    meshes = [
        join_and_assign_bone(body_parts, "M_SharkBody", arm, "Body"),
        join_and_assign_bone(jaw_parts, "M_SharkJaw", arm, "Jaw"),
        join_and_assign_bone(t1_parts, "M_SharkT1", arm, "Tail1"),
        join_and_assign_bone(t2_parts, "M_SharkT2", arm, "Tail2"),
    ]
    finalize_skinned_mesh(meshes, "shark_Mesh", arm)

    # Animations
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode='POSE')
    arm.animation_data_create()

    def clip(cname, end_f):
        clear_pose(arm)
        act = bpy.data.actions.new(cname)
        arm.animation_data.action = act
        bpy.context.scene.frame_start = 1
        bpy.context.scene.frame_end = end_f

    # fermo & cammina (sinusoidal tail swim)
    for cname, end_f, amp in (("fermo", 36, 16.0), ("cammina", 20, 28.0)):
        clip(cname, end_f)
        for i in range(5):
            f = 1 + int(round(i * (end_f - 1) / 4))
            s = math.sin(i * math.pi * 0.5)
            c = math.cos(i * math.pi * 0.5)
            set_bone_rot(arm, "Body", (0, 6.0 * s, 5.0 * s), f)
            set_bone_rot(arm, "Tail1", (0, 0, -amp * s), f)
            set_bone_rot(arm, "Tail2", (0, 0, -amp * 1.4 * c), f)
            set_bone_rot(arm, "Jaw", (6.0 + 4.0 * abs(s), 0, 0), f)
        push_action_to_nla(arm, cname)

    # mischia (breach leap & jaw snap)
    clip("mischia", 24)
    for f, bp, jw, t1 in ((1, 0, 8, 0), (8, -28, 48, 22), (14, 18, 2, -24), (24, 0, 8, 0)):
        set_bone_rot(arm, "Body", (bp, 0, 0), f)
        set_bone_rot(arm, "Jaw", (jw, 0, 0), f)
        set_bone_rot(arm, "Tail1", (0, 0, t1), f)
        set_bone_rot(arm, "Tail2", (0, 0, -t1 * 1.3), f)
    push_action_to_nla(arm, "mischia")

    # attacco / colpito / morte
    clip("attacco", 16)
    for f, jw in ((1, 6), (8, 44), (16, 6)):
        set_bone_rot(arm, "Jaw", (jw, 0, 0), f)
    push_action_to_nla(arm, "attacco")

    clip("colpito", 12)
    for f, r in ((1, 0), (4, 24), (12, 0)):
        set_bone_rot(arm, "Body", (0, r, 0), f)
    push_action_to_nla(arm, "colpito")

    clip("morte", 24)
    for f, roll, jw, z in ((1, 0, 8, 0.0), (10, 95, 34, -0.10), (24, 165, 28, -0.22)):
        set_bone_loc(arm, "Body", (0, 0, z), f)
        set_bone_rot(arm, "Body", (0, roll, 0), f)
        set_bone_rot(arm, "Jaw", (jw, 0, 0), f)
    push_action_to_nla(arm, "morte")

    bpy.ops.object.mode_set(mode='OBJECT')
    save_and_export("shark")


# ------------------------------------------------------------------ Lookout Scarlet Macaw (Pappagallo)

def build_parrot():
    reset_scene()
    scarlet = make_material("MacawScarlet", "scarlet-feathers.png", tint=(1.0, 0.95, 0.92), roughness=0.58)
    gold = make_material("MacawGold", tint=(0.95, 0.74, 0.14), roughness=0.55)
    blue = make_material("MacawBlue", tint=(0.12, 0.34, 0.80), roughness=0.55)
    beak = make_material("MacawBeak", "weathered-bone.png", tint=(0.92, 0.88, 0.78), roughness=0.38)
    face = make_material("MacawFace", tint=(0.96, 0.94, 0.90), roughness=0.65)
    dark = make_material("MacawEye", tint=(0.04, 0.04, 0.04), roughness=0.2)

    arm_data = bpy.data.armatures.new("parrot_Arm")
    arm = bpy.data.objects.new("parrot_Rig", arm_data)
    bpy.context.scene.collection.objects.link(arm)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode='EDIT')
    eb = arm_data.edit_bones
    def bone(n, h, t, p=None):
        b = eb.new(n); b.head = Vector(h); b.tail = Vector(t)
        if p: b.parent = eb[p]
        return b
    bone("Body",   (0,  0.0, 0.45), (0, -0.26, 0.50))
    bone("Head",   (0, -0.24, 0.50),(0, -0.40, 0.52), "Body")
    bone("Tail",   (0,  0.22, 0.42),(0,  0.76, 0.38), "Body")
    for side, sx in (("L", 1.0), ("R", -1.0)):
        bone(f"WingIn_{side}",  (sx * 0.08, -0.05, 0.48), (sx * 0.38, -0.04, 0.50), "Body")
        bone(f"WingOut_{side}", (sx * 0.38, -0.04, 0.50), (sx * 0.72,  0.04, 0.50), f"WingIn_{side}")
    bpy.ops.object.mode_set(mode='OBJECT')

    body_parts = [
        add_lathe_part("trunk",
            [(0.001, -0.24), (0.095, -0.15), (0.125, 0.0), (0.10, 0.16), (0.001, 0.26)],
            segments=16, mat=scarlet, location=(0, 0, 0.45), rotation=(math.pi * 0.5, 0, 0)),
    ]
    head_parts = [
        add_lathe_part("phead", [(0.001, -0.09), (0.085, -0.04), (0.092, 0.02), (0.001, 0.095)],
                       segments=14, mat=scarlet, location=(0, -0.26, 0.52)),
        add_box_part("pface", (0.15, 0.08, 0.07), mat=face, location=(0, -0.30, 0.52), bevel=0.02),
        add_cylinder_part("beak_top", 0.042, 0.004, 0.13, 8, mat=beak, location=(0, -0.38, 0.50), rotation=(-math.pi * 0.62, 0, 0)),
        add_box_part("eye_L", (0.018, 0.018, 0.018), mat=dark, location=(0.072, -0.31, 0.53), bevel=0.004),
        add_box_part("eye_R", (0.018, 0.018, 0.018), mat=dark, location=(-0.072, -0.31, 0.53), bevel=0.004),
    ]
    tail_parts = [
        add_box_part("tail_c", (0.08, 0.52, 0.018), mat=scarlet, location=(0, 0.48, 0.40), bevel=0.005),
        add_box_part("tail_b", (0.055, 0.60, 0.014), mat=blue, location=(0, 0.54, 0.39), bevel=0.004),
    ]

    meshes = [
        join_and_assign_bone(body_parts, "M_ParrotBody", arm, "Body"),
        join_and_assign_bone(head_parts, "M_ParrotHead", arm, "Head"),
        join_and_assign_bone(tail_parts, "M_ParrotTail", arm, "Tail"),
    ]
    for side, sx in (("L", 1.0), ("R", -1.0)):
        wi = [
            add_box_part(f"wi_r_{side}", (0.32, 0.18, 0.028), mat=scarlet, location=(sx * 0.23, -0.02, 0.49), bevel=0.008),
            add_box_part(f"wi_y_{side}", (0.30, 0.10, 0.020), mat=gold, location=(sx * 0.23, 0.08, 0.485), bevel=0.006),
        ]
        wo = [
            add_box_part(f"wo_b_{side}", (0.36, 0.16, 0.020), mat=blue, location=(sx * 0.55, 0.04, 0.49), rotation=(0, 0, -sx * 0.14), bevel=0.006),
        ]
        meshes.append(join_and_assign_bone(wi, f"M_WingIn_{side}", arm, f"WingIn_{side}"))
        meshes.append(join_and_assign_bone(wo, f"M_WingOut_{side}", arm, f"WingOut_{side}"))

    finalize_skinned_mesh(meshes, "parrot_Mesh", arm)

    # Animations
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode='POSE')
    arm.animation_data_create()

    def clip(cname, end_f):
        clear_pose(arm)
        act = bpy.data.actions.new(cname)
        arm.animation_data.action = act
        bpy.context.scene.frame_start = 1
        bpy.context.scene.frame_end = end_f

    for cname, end_f, amp in (("fermo", 18, 42.0), ("cammina", 14, 52.0)):
        clip(cname, end_f)
        for i in range(5):
            f = 1 + int(round(i * (end_f - 1) / 4))
            s = math.sin(i * math.pi * 0.5)
            c = math.cos(i * math.pi * 0.5)
            set_bone_loc(arm, "Body", (0, 0, -0.03 * s), f)
            set_bone_rot(arm, "WingIn_L", (0, amp * s, 0), f)
            set_bone_rot(arm, "WingOut_L", (0, amp * 0.7 * c, 0), f)
            set_bone_rot(arm, "WingIn_R", (0, -amp * s, 0), f)
            set_bone_rot(arm, "WingOut_R", (0, -amp * 0.7 * c, 0), f)
            set_bone_rot(arm, "Tail", (-8.0 * c, 0, 0), f)
        push_action_to_nla(arm, cname)

    clip("mischia", 16)
    for f, p, w in ((1, 0, 10), (7, 32, 58), (16, 0, 10)):
        set_bone_rot(arm, "Body", (p, 0, 0), f)
        set_bone_rot(arm, "WingIn_L", (0, w, -32), f)
        set_bone_rot(arm, "WingIn_R", (0, -w, 32), f)
    push_action_to_nla(arm, "mischia")

    clip("attacco", 16)
    for f, h in ((1, 0), (8, -28), (16, 0)):
        set_bone_rot(arm, "Head", (h, 0, 0), f)
    push_action_to_nla(arm, "attacco")

    clip("colpito", 10)
    for f, r in ((1, 0), (4, 28), (10, 0)):
        set_bone_rot(arm, "Body", (0, r, 0), f)
    push_action_to_nla(arm, "colpito")

    clip("morte", 20)
    for f, r, z in ((1, 0, 0.0), (10, 120, -0.18), (20, 175, -0.34)):
        set_bone_loc(arm, "Body", (0, 0, z), f)
        set_bone_rot(arm, "Body", (12, r, 0), f)
    push_action_to_nla(arm, "morte")

    bpy.ops.object.mode_set(mode='OBJECT')
    save_and_export("parrot")


# ------------------------------------------------------------------ Build all 8 Corsair enemies

def main():
    # 1. Arrembatore (Boarder)
    build_humanoid_corsair("boarder", lambda: {
        "skin":     make_material("BoarderSkin", "weathered-skin.png", tint=(0.76, 0.56, 0.42), roughness=0.72),
        "shirt":    make_material("BoarderIndigo", "indigo-sailcloth.png", tint=(0.45, 0.52, 0.85), roughness=0.82),
        "trousers": make_material("BoarderOchre", "weathered-twill.png", tint=(0.86, 0.68, 0.42), roughness=0.84),
        "boots":    make_material("BoarderBoots", "harness-leather.png", tint=(0.42, 0.28, 0.18), roughness=0.65),
        "accent":   make_material("BoarderSash", "red-quilted-cloth.png", tint=(0.82, 0.22, 0.18), roughness=0.78),
        "leather":  make_material("BoarderLeather", "harness-leather.png", tint=(0.55, 0.38, 0.24), roughness=0.62),
        "steel":    make_material("BoarderSteel", "pitted-iron.png", tint=(0.82, 0.84, 0.88), roughness=0.35, metallic=0.85),
        "wood":     make_material("BoarderWood", "barrel-staves.png", tint=(0.62, 0.42, 0.26), roughness=0.72),
    }, style="boarder", girth=1.08)

    # 2. Arpioniere (Harpooner)
    build_humanoid_corsair("harpooner", lambda: {
        "skin":     make_material("HarpSkin", "weathered-skin.png", tint=(0.82, 0.64, 0.50), roughness=0.74),
        "shirt":    make_material("HarpOilskin", "scuffed-oilskin.png", tint=(0.94, 0.78, 0.34), roughness=0.48),
        "trousers": make_material("HarpTwill", "indigo-sailcloth.png", tint=(0.35, 0.40, 0.48), roughness=0.80),
        "boots":    make_material("HarpBoots", "harness-leather.png", tint=(0.24, 0.18, 0.14), roughness=0.58),
        "accent":   make_material("HarpScarf", "indigo-sailcloth.png", tint=(0.28, 0.48, 0.62), roughness=0.82),
        "leather":  make_material("HarpLeather", "harness-leather.png", tint=(0.45, 0.30, 0.20), roughness=0.60),
        "steel":    make_material("HarpIron", "pitted-iron.png", tint=(0.70, 0.74, 0.78), roughness=0.38, metallic=0.85),
        "wood":     make_material("HarpWood", "barrel-staves.png", tint=(0.56, 0.38, 0.24), roughness=0.74),
    }, style="harpooner", girth=1.12)

    # 3. Granatiere (Grenadier)
    build_humanoid_corsair("grenadier", lambda: {
        "skin":     make_material("GrenSkin", "weathered-skin.png", tint=(0.80, 0.60, 0.46), roughness=0.74),
        "shirt":    make_material("GrenCoat", "red-quilted-cloth.png", tint=(0.88, 0.28, 0.22), roughness=0.76),
        "trousers": make_material("GrenTrousers", "weathered-twill.png", tint=(0.34, 0.30, 0.28), roughness=0.82),
        "boots":    make_material("GrenBoots", "harness-leather.png", tint=(0.26, 0.18, 0.14), roughness=0.60),
        "accent":   make_material("GrenGold", "weathered-twill.png", tint=(0.92, 0.72, 0.26), roughness=0.62),
        "leather":  make_material("GrenLeather", "harness-leather.png", tint=(0.30, 0.22, 0.16), roughness=0.60),
        "steel":    make_material("GrenIron", "pitted-iron.png", tint=(0.32, 0.32, 0.35), roughness=0.45, metallic=0.78),
        "wood":     make_material("GrenWood", "barrel-staves.png", tint=(0.55, 0.38, 0.24), roughness=0.72),
    }, style="grenadier", girth=1.06)

    # 4. Barilotto (Keg)
    build_humanoid_corsair("keg", lambda: {
        "skin":     make_material("KegSkin", "weathered-skin.png", tint=(0.66, 0.46, 0.32), roughness=0.76),
        "shirt":    make_material("KegRag", "striped-linen.png", tint=(0.92, 0.86, 0.72), roughness=0.86),
        "trousers": make_material("KegRust", "weathered-twill.png", tint=(0.66, 0.34, 0.22), roughness=0.84),
        "boots":    make_material("KegFeet", "weathered-skin.png", tint=(0.62, 0.42, 0.28), roughness=0.80),
        "accent":   make_material("KegRope", "weathered-twill.png", tint=(0.76, 0.62, 0.40), roughness=0.90),
        "leather":  make_material("KegLeather", "harness-leather.png", tint=(0.40, 0.28, 0.18), roughness=0.70),
        "steel":    make_material("KegHoops", "pitted-iron.png", tint=(0.34, 0.34, 0.36), roughness=0.48, metallic=0.80),
        "wood":     make_material("KegWood", "barrel-staves.png", tint=(0.72, 0.50, 0.30), roughness=0.74),
        "keg":      make_material("KegStaves", "barrel-staves.png", tint=(0.76, 0.54, 0.32), roughness=0.74),
        "flame":    make_material("KegFlame", tint=(1.0, 0.62, 0.18), roughness=0.3, emission=(1.0, 0.55, 0.12), emission_strength=5.0),
    }, style="keg", girth=0.88)

    # 5. Naufrago (Drowned)
    build_humanoid_corsair("drowned", lambda: {
        "skin":     make_material("DrownedBone", "weathered-bone.png", tint=(0.92, 0.90, 0.82), roughness=0.78),
        "shirt":    make_material("DrownedRag", "indigo-sailcloth.png", tint=(0.30, 0.44, 0.42), roughness=0.88),
        "trousers": make_material("DrownedCloth", "weathered-twill.png", tint=(0.34, 0.42, 0.38), roughness=0.88),
        "boots":    make_material("DrownedBoots", "harness-leather.png", tint=(0.24, 0.22, 0.20), roughness=0.72),
        "accent":   make_material("DrownedBandana", "indigo-sailcloth.png", tint=(0.24, 0.58, 0.54), roughness=0.84),
        "leather":  make_material("DrownedBelt", "harness-leather.png", tint=(0.30, 0.26, 0.22), roughness=0.72),
        "steel":    make_material("DrownedCutlass", "pitted-iron.png", tint=(0.64, 0.68, 0.66), roughness=0.45, metallic=0.82),
        "wood":     make_material("DrownedWood", "barrel-staves.png", tint=(0.40, 0.36, 0.30), roughness=0.80),
    }, style="drowned", girth=0.92, skeletal=True)

    # 6. Alatore (Hauler)
    build_humanoid_corsair("hauler", lambda: {
        "skin":     make_material("HaulSkin", "weathered-skin.png", tint=(0.78, 0.58, 0.44), roughness=0.74),
        "shirt":    make_material("HaulStripe", "striped-linen.png", tint=(0.95, 0.90, 0.86), roughness=0.84),
        "trousers": make_material("HaulCanvas", "weathered-twill.png", tint=(0.60, 0.54, 0.42), roughness=0.86),
        "boots":    make_material("HaulBoots", "harness-leather.png", tint=(0.34, 0.24, 0.16), roughness=0.66),
        "accent":   make_material("HaulCap", "red-quilted-cloth.png", tint=(0.76, 0.22, 0.18), roughness=0.82),
        "leather":  make_material("HaulLeather", "harness-leather.png", tint=(0.48, 0.34, 0.22), roughness=0.64),
        "steel":    make_material("HaulBuckle", "pitted-iron.png", tint=(0.76, 0.72, 0.64), roughness=0.40, metallic=0.80),
        "wood":     make_material("HaulPin", "barrel-staves.png", tint=(0.66, 0.46, 0.28), roughness=0.72),
    }, style="hauler", girth=1.04)

    # 7. Squalo (Shark)
    build_shark()

    # 8. Pappagallo (Parrot)
    build_parrot()
    print("ALL_CORSAIRS_GENERATED")


if __name__ == "__main__":
    main()
