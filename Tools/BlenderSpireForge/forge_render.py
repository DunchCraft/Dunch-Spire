"""Blender stage of the contact sheet: re-import each exported FBX with its textures and render it.

  blender -b --factory-startup -P forge_render.py -- OUTDIR [--pose] KEY=catalog.json [...]"""
import json
import math
import os
import sys

import bpy
from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from spire_forge import export, paths   # noqa: E402


def image(path, srgb, packed=False):
    im = bpy.data.images.load(path, check_existing=True)
    im.colorspace_settings.name = 'sRGB' if srgb else 'Non-Color'
    if packed:
        im.alpha_mode = 'CHANNEL_PACKED'
    return im


def material(m, tex, fx):
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()

    def node(kind, **kw):
        n = nt.nodes.new(kind)
        for k, v in kw.items():
            setattr(n, k, v)
        return n

    def img_node(path, srgb, packed=False):
        n = node('ShaderNodeTexImage')
        n.image = image(path, srgb, packed)
        n.extension = 'EXTEND'
        return n
    out = node('ShaderNodeOutputMaterial')
    link = nt.links.new
    emi = img_node(tex['emission'], True, True) if 'emission' in tex else None
    if fx:
        em = node('ShaderNodeEmission'); tr = node('ShaderNodeBsdfTransparent'); mix = node('ShaderNodeMixShader')
        link(emi.outputs['Color'], em.inputs['Color'])
        link(emi.outputs['Alpha'], mix.inputs['Fac'])
        link(tr.outputs[0], mix.inputs[1]); link(em.outputs[0], mix.inputs[2])
        link(mix.outputs[0], out.inputs['Surface'])
        m.surface_render_method = 'BLENDED'
        return
    alb = img_node(tex['albedo'], True, True)
    bsdf = node('ShaderNodeBsdfPrincipled')
    if 'mask' in tex:
        msk = img_node(tex['mask'], False, True)
        sep = node('ShaderNodeSeparateColor')
        link(msk.outputs['Color'], sep.inputs['Color'])
        ao = node('ShaderNodeMix', data_type='RGBA', blend_type='MULTIPLY')
        ao.inputs['Factor'].default_value = 0.6
        link(alb.outputs['Color'], ao.inputs[6]); link(sep.outputs['Green'], ao.inputs[7])
        link(ao.outputs[2], bsdf.inputs['Base Color'])
        link(sep.outputs['Red'], bsdf.inputs['Metallic'])
        inv = node('ShaderNodeMath', operation='SUBTRACT'); inv.inputs[0].default_value = 1.0
        link(msk.outputs['Alpha'], inv.inputs[1]); link(inv.outputs[0], bsdf.inputs['Roughness'])
    else:
        link(alb.outputs['Color'], bsdf.inputs['Base Color'])
    if 'normal' in tex:
        nm = node('ShaderNodeNormalMap')
        link(img_node(tex['normal'], False).outputs['Color'], nm.inputs['Color'])
        link(nm.outputs['Normal'], bsdf.inputs['Normal'])
    if emi:
        link(emi.outputs['Color'], bsdf.inputs['Emission Color'])
        bsdf.inputs['Emission Strength'].default_value = 1.2
    clip = node('ShaderNodeMath', operation='GREATER_THAN'); clip.inputs[1].default_value = 0.45
    link(alb.outputs['Alpha'], clip.inputs[0]); link(clip.outputs[0], bsdf.inputs['Alpha'])
    link(bsdf.outputs[0], out.inputs['Surface'])


def pose(rig, entry):
    """A strong test pose: swing the attack parts, turn the head, move whatever trails."""
    bpy.context.view_layer.objects.active = rig
    roles = entry.get('roles', {})
    moves = {}
    attack = entry.get('attack', [])
    if attack:
        moves[attack[0]] = -28
    for role, ang in (('head', 14), ('cape', 14), ('tail', 14), ('wing', -16), ('leg', 5), ('robe', 6)):
        for i, b in enumerate(roles.get(role, [])[:6]):
            moves.setdefault(b, ang if i % 2 == 0 else ang * 0.6)
    for name, ang in moves.items():
        pb = rig.pose.bones.get(name)
        if not pb:
            continue
        head = pb.bone.matrix_local.translation
        axis = rig.data.bones[name].matrix_local.to_3x3().inverted() @ Vector((0, 1, 0))   # toward the back
        pb.rotation_mode = 'QUATERNION'
        pb.rotation_quaternion = Matrix.Rotation(math.radians(ang), 3, axis).to_quaternion()


def render(key, entry, outdir, posed):
    export.reset_scene()
    scene = bpy.context.scene
    bpy.ops.wm.fbx_import(filepath=os.path.join(paths.OUT, entry['model'].replace('/', os.sep)))
    meshes = [o for o in scene.objects if o.type == 'MESH']
    rigs = [o for o in scene.objects if o.type == 'ARMATURE']
    tex = {k: os.path.join(paths.OUT, v.replace('/', os.sep)) for k, v in entry['textures'].items()}
    for o in meshes:
        for slot in o.material_slots:
            material(slot.material, tex, slot.material.name.startswith('Fx'))
    bpy.context.view_layer.update()
    pts = [o.matrix_world @ v.co for o in meshes for v in o.data.vertices]
    lo = Vector([min(p[i] for p in pts) for i in range(3)]); hi = Vector([max(p[i] for p in pts) for i in range(3)])
    if posed and rigs:
        pose(rigs[0], entry)
    ctr = (lo + hi) / 2
    W, H = 512, 683
    cam = bpy.data.cameras.new('cam'); cam.type = 'ORTHO'
    span = hi - lo
    cam.ortho_scale = max(span.z * 1.04, span.x * 1.04 * H / W)
    co = bpy.data.objects.new('cam', cam); scene.collection.objects.link(co); scene.camera = co
    yaw, pitch = (math.radians(32), math.radians(10)) if posed else (0.0, 0.0)
    d = Vector((math.sin(yaw) * math.cos(pitch), -math.cos(yaw) * math.cos(pitch), math.sin(pitch)))
    co.location = ctr + d * 20
    co.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
    for rot, energy, col in (((50, 0, 35), 2.6, (1.0, 0.95, 0.88)), ((60, 0, -60), 0.9, (0.75, 0.82, 1.0))):
        l = bpy.data.lights.new('s', 'SUN'); l.energy = energy; l.color = col
        lo_ = bpy.data.objects.new('s', l); scene.collection.objects.link(lo_)
        lo_.rotation_euler = [math.radians(a) for a in rot]
    w = bpy.data.worlds.new('w'); scene.world = w
    w.use_nodes = True
    bg = w.node_tree.nodes['Background']
    bg.inputs['Color'].default_value = (0.32, 0.33, 0.37, 1); bg.inputs['Strength'].default_value = 1.0
    scene.render.engine = 'BLENDER_EEVEE'
    scene.render.resolution_x, scene.render.resolution_y = W, H
    scene.render.film_transparent = True
    scene.view_settings.view_transform = 'Standard'
    scene.render.filepath = os.path.join(outdir, key + ('_pose' if posed else '') + '.png')
    bpy.ops.render.render(write_still=True)
    tris = sum(len(p.vertices) - 2 for o in meshes for p in o.data.polygons)
    bad = [o.name for o in meshes if not o.vertex_groups]
    print('RENDERED', key, 'tris', tris, 'bones', len(rigs[0].data.bones) if rigs else 0, 'height %.2f' % span.z,
          'unskinned' if bad else '')


args = sys.argv[sys.argv.index('--') + 1:]
outdir, args = args[0], args[1:]
posed = '--pose' in args
for a in [x for x in args if x != '--pose']:
    key, cat = a.split('=', 1)
    data = json.load(open(cat, encoding='utf-8'))
    entry = data if isinstance(data, dict) and 'model' in data else next(
        e for e in (data['characters'] if isinstance(data, dict) else data) if e['key'] == key)
    render(key, entry, outdir, posed)
