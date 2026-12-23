"""Blender stage: build armature + skinned mesh from _work/mesh/<key>.npz and export the FBX.

  blender -b --factory-startup -P forge_blender.py -- KEY [KEY...]"""
import json
import os
import sys

import bpy
import numpy as np
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from spire_forge import export, paths   # noqa: E402


def material(name):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    return m


def build(key):
    export.reset_scene()
    d = np.load(os.path.join(paths.WORK, 'mesh', key + '.npz'))
    skel = json.loads(str(d['skel']))
    scene = bpy.context.scene

    arm = bpy.data.armatures.new('Rig')
    rig = bpy.data.objects.new('Rig', arm)
    scene.collection.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode='EDIT')
    made = {}
    for b in skel:
        e = arm.edit_bones.new(b['name'])
        head, tail = Vector(b['head']), Vector(b['tail'])
        if (tail - head).length < 0.02:
            tail = head + Vector((0, 0, 0.02))
        e.head, e.tail = head, tail
        y = (tail - head).normalized()
        e.align_roll(Vector((0, -1, 0)) if abs(y.y) < 0.95 else Vector((0, 0, 1)))
        if b['parent']:
            e.parent = made[b['parent']]
        made[b['name']] = e
    bpy.ops.object.mode_set(mode='OBJECT')

    verts, faces = d['verts'], d['faces']
    me = bpy.data.meshes.new(key)
    me.from_pydata(verts.tolist(), [], faces.tolist())
    me.materials.append(material('Body'))
    if d['mats'].any():
        me.materials.append(material('Fx'))
    me.polygons.foreach_set('material_index', d['mats'].astype(np.int32))
    me.polygons.foreach_set('use_smooth', np.ones(len(faces), bool))
    uv = me.uv_layers.new(name='UVMap')
    loops = np.zeros(len(me.loops), np.int32)
    me.loops.foreach_get('vertex_index', loops)
    uv.data.foreach_set('uv', d['uvs'][loops].astype(np.float32).ravel())
    me.update()
    ob = bpy.data.objects.new(key, me)
    scene.collection.objects.link(ob)

    widx, wval = d['widx'], d['wval']
    groups = {}
    for i, b in enumerate(skel):
        sel = (widx == i) & (wval > 0)
        if not sel.any():
            continue
        g = ob.vertex_groups.new(name=b['name'])
        groups[i] = g
        vs, slot = np.nonzero(sel)
        for v, s_ in zip(vs.tolist(), slot.tolist()):
            g.add([v], float(wval[v, s_]), 'REPLACE')
    ob.parent = rig
    mod = ob.modifiers.new('Armature', 'ARMATURE')
    mod.object = rig
    export.export_fbx(str(d['fbx']), [rig, ob])
    print('EXPORTED', key, len(verts), 'verts')


for k in sys.argv[sys.argv.index('--') + 1:]:
    build(k)
