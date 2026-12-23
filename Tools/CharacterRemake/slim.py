"""Cut a generated model down to a game budget and export it for Unity.

blender -b --factory-startup -P slim.py -- MODEL.glb OUTDIR NAME [triangles] [height]

Writes OUTDIR/NAME.fbx, NAME.glb (to re-check with inspect_glb.py) and NAME_Albedo/_Normal/_MaskMap.png.
The mask follows URP: metallic in red, occlusion in green, smoothness in alpha.
"""
import sys
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

args = sys.argv[sys.argv.index("--") + 1:]
src, out, name = Path(args[0]), Path(args[1]), args[2]
budget = int(args[3]) if len(args) > 3 else 60000
height = float(args[4]) if len(args) > 4 else 1.9
out.mkdir(parents=True, exist_ok=True)

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=str(src))
meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
for o in meshes:
    o.data.transform(o.matrix_world)
    o.parent = None
    o.matrix_world = Matrix.Identity(4)
for o in list(bpy.context.scene.objects):
    if o.type != "MESH":
        bpy.data.objects.remove(o)
for o in meshes:
    o.select_set(True)
bpy.context.view_layer.objects.active = meshes[0]
if len(meshes) > 1:
    bpy.ops.object.join()
obj = bpy.context.view_layer.objects.active
obj.name = obj.data.name = name
mesh = obj.data

# glTF splits vertices along every UV seam; weld them first or decimation opens cracks there.
bm = bmesh.new()
bm.from_mesh(mesh)
bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
bm.to_mesh(mesh)
bm.free()
if mesh.has_custom_normals:
    bpy.ops.mesh.customdata_custom_splitnormals_clear()

before = sum(len(p.vertices) - 2 for p in mesh.polygons)
mod = obj.modifiers.new("slim", "DECIMATE")
mod.ratio = min(1.0, budget / before)
mod.use_collapse_triangulate = True
bpy.ops.object.modifier_apply(modifier=mod.name)
mesh.polygons.foreach_set("use_smooth", [True] * len(mesh.polygons))

# Stand it on the origin at the asked height.
lo = Vector([min(v.co[i] for v in mesh.vertices) for i in range(3)])
hi = Vector([max(v.co[i] for v in mesh.vertices) for i in range(3)])
s = height / (hi.z - lo.z)
mesh.transform(Matrix.Scale(s, 4) @ Matrix.Translation((-(lo.x + hi.x) / 2, -(lo.y + hi.y) / 2, -lo.z)))
print(f"TRIS {before} -> {len(mesh.polygons)}")


def pixels(image):
    w, h = image.size
    data = np.empty(w * h * 4, dtype=np.float32)
    image.pixels.foreach_get(data)
    return data.reshape(h, w, 4)


def save(array, path):
    h, w = array.shape[:2]
    image = bpy.data.images.new(path.stem, w, h, alpha=True)
    image.pixels.foreach_set(np.ascontiguousarray(array, dtype=np.float32).ravel())
    image.filepath_raw = str(path)
    image.file_format = "PNG"
    image.save()


tree = mesh.materials[0].node_tree
bsdf = next(n for n in tree.nodes if n.bl_idname == "ShaderNodeBsdfPrincipled")


def source(socket):
    node = bsdf.inputs[socket].links[0].from_node
    while node.bl_idname != "ShaderNodeTexImage":
        node = next(i for i in node.inputs if i.is_linked).links[0].from_node
    return node.image


save(pixels(source("Base Color")), out / f"{name}_Albedo.png")
save(pixels(source("Normal")), out / f"{name}_Normal.png")
# glTF packs roughness in green and metallic in blue.
packed = pixels(source("Metallic"))
mask = np.ones_like(packed)
mask[..., 0] = packed[..., 2]
mask[..., 3] = 1.0 - packed[..., 1]
save(mask, out / f"{name}_MaskMap.png")

bpy.ops.export_scene.gltf(filepath=str(out / f"{name}.glb"), export_format="GLB")
bpy.ops.export_scene.fbx(filepath=str(out / f"{name}.fbx"), object_types={"MESH"}, use_tspace=True,
                         apply_scale_options="FBX_SCALE_ALL", bake_space_transform=False,
                         axis_forward="-Z", axis_up="Y", path_mode="STRIP")
print("DONE")
