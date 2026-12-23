"""Grey "clay" renders of a generated shape, to judge the sculpt on its own.

  blender -b --factory-startup -P clay.py -- MODEL.glb OUTDIR"""
import math
import os
import sys

import bpy
from mathutils import Vector

model, out = sys.argv[sys.argv.index('--') + 1:][:2]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=model)
scene = bpy.context.scene
meshes = [o for o in scene.objects if o.type == 'MESH']
for o in meshes:
    for p in o.data.polygons:
        p.use_smooth = True
pts = [o.matrix_world @ v.co for o in meshes for v in o.data.vertices]
lo = Vector([min(p[i] for p in pts) for i in range(3)])
hi = Vector([max(p[i] for p in pts) for i in range(3)])
centre, size = (lo + hi) / 2, hi - lo
cam = bpy.data.cameras.new('cam')
cam.type = 'ORTHO'
cam.sensor_fit = 'VERTICAL'
cam.ortho_scale = max(size.z, max(size.x, size.y) / 0.76) * 1.06
co = bpy.data.objects.new('cam', cam)
scene.collection.objects.link(co)
scene.camera = co
scene.render.engine = 'BLENDER_WORKBENCH'
shading = scene.display.shading
shading.light = 'STUDIO'
shading.color_type = 'SINGLE'
shading.single_color = (0.62, 0.60, 0.58)
shading.show_cavity = True
shading.cavity_type = 'BOTH'
scene.render.resolution_x, scene.render.resolution_y = 1140, 1500
scene.render.film_transparent = True
scene.view_settings.view_transform = 'Standard'
os.makedirs(out, exist_ok=True)
for name, yaw in (('game', 0), ('quarter', -55), ('side', 90), ('back', 180)):
    a, e = math.radians(yaw), math.radians(10)
    d = Vector((math.sin(a) * math.cos(e), -math.cos(a) * math.cos(e), math.sin(e)))
    co.location = centre + d * 20
    co.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
    scene.render.filepath = os.path.join(out, name + '.png')
    bpy.ops.render.render(write_still=True)
print('CLAY done, size', [round(v, 2) for v in size])
