"""Stats and textured views of a model file.

blender -b --factory-startup -P inspect_glb.py -- MODEL.glb OUTDIR
"""
import math
import sys
from pathlib import Path

import bpy
from mathutils import Vector

src, out = (Path(a) for a in sys.argv[sys.argv.index("--") + 1:][:2])
out.mkdir(parents=True, exist_ok=True)

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=str(src))
meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]

for o in meshes:
    tris = sum(len(p.vertices) - 2 for p in o.data.polygons)
    print(f"MESH {o.name}: verts={len(o.data.vertices)} tris={tris} "
          f"uvs={len(o.data.uv_layers)} mats={[m.name for m in o.data.materials]}")
for img in bpy.data.images:
    print(f"IMAGE {img.name}: {img.size[0]}x{img.size[1]} {img.file_format}")
for m in bpy.data.materials:
    if m.use_nodes:
        links = [(l.from_node.bl_idname, l.to_node.bl_idname, l.to_socket.name) for l in m.node_tree.links]
        print(f"MATERIAL {m.name}: {links}")

pts = [o.matrix_world @ Vector(c) for o in meshes for c in o.bound_box]
lo = Vector([min(p[i] for p in pts) for i in range(3)])
hi = Vector([max(p[i] for p in pts) for i in range(3)])
size = hi - lo
centre = (lo + hi) / 2
print(f"BOUNDS lo={tuple(round(v, 3) for v in lo)} hi={tuple(round(v, 3) for v in hi)}")

scene = bpy.context.scene
scene.render.engine = "BLENDER_EEVEE"
scene.render.resolution_x, scene.render.resolution_y = 700, 1000
scene.render.film_transparent = False
scene.view_settings.view_transform = "Standard"
world = bpy.data.worlds.new("w")
world.use_nodes = True
bg = world.node_tree.nodes["Background"]
bg.inputs["Color"].default_value = (0.05, 0.055, 0.07, 1)
bg.inputs["Strength"].default_value = 1.0
scene.world = world

for rot, energy in (((55, 0, -35), 3.2), ((65, 0, 60), 1.6), ((60, 0, 180), 2.2)):
    light = bpy.data.lights.new("sun", "SUN")
    light.energy = energy
    obj = bpy.data.objects.new("sun", light)
    obj.rotation_euler = [math.radians(a) for a in rot]
    scene.collection.objects.link(obj)

cam = bpy.data.cameras.new("cam")
cam.type = "ORTHO"
cam.ortho_scale = max(size.z, size.x * 1.45) * 1.08
camera = bpy.data.objects.new("cam", cam)
scene.collection.objects.link(camera)
scene.camera = camera

# glTF's +Z forward arrives in Blender as -Y, so a camera on -Y sees the front.
for name, azimuth in (("front", 0), ("quarter", -35), ("side", -90), ("back", 180)):
    a = math.radians(azimuth)
    direction = Vector((math.sin(a), -math.cos(a), 0.0))
    camera.location = centre + direction * 10
    camera.rotation_euler = (-direction).to_track_quat("-Z", "Y").to_euler()
    scene.render.filepath = str(out / f"{name}.png")
    bpy.ops.render.render(write_still=True)
print("DONE")
