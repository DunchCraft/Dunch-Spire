"""Shared Blender export settings, so every model reaches Unity the same way."""
import os
import bpy


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def export_fbx(path, objects):
    """Armature + skinned meshes to FBX. Blender: Z up, the model's front faces -Y, 1 unit = 1 m.
    Unity (with Bake Axis Conversion on): Y up, front faces +Z, scale 1."""
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.object.select_all(action='DESELECT')
    for o in objects:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={'ARMATURE', 'MESH'},
        apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
        add_leaf_bones=False, bake_anim=False, use_armature_deform_only=False,
        mesh_smooth_type='OFF', use_tspace=False, use_mesh_modifiers=True,
        path_mode='AUTO', embed_textures=False)
