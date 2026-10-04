"""Blender 5.2: reproducible metre-scale bridge/tunnel modules and source file.

blender --background --factory-startup --python Tools/generate_structure_catalog.py
"""
from pathlib import Path
import math
import json
import bpy

ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / 'ArtSource/Blender/trama_roads_structures.blend'
EXPORT = ROOT / 'Packages/com.tramaroads.core/Runtime/Art/Structures'


def material(name, color, metallic=0.0, roughness=0.7):
    mat = bpy.data.materials.new(name)
    mat.diffuse_color = (*color, 1)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get('Principled BSDF')
    bsdf.inputs['Base Color'].default_value = (*color, 1)
    bsdf.inputs['Metallic'].default_value = metallic
    bsdf.inputs['Roughness'].default_value = roughness
    return mat


def box(name, size, location, mat, bevel=0.025):
    bpy.ops.mesh.primitive_cube_add(size=1, location=location)
    obj = bpy.context.object
    obj.name = name
    obj.dimensions = size
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    obj.data.materials.append(mat)
    if bevel:
        mod = obj.modifiers.new('Edge radius', 'BEVEL')
        mod.width, mod.segments = bevel, 2
        bpy.ops.object.modifier_apply(modifier=mod.name)
    return obj


def join(name, parts):
    bpy.ops.object.select_all(action='DESELECT')
    for obj in parts:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    if len(parts) > 1:
        bpy.ops.object.join()
    obj = parts[0]
    obj.name = name
    bpy.context.scene.cursor.location = (0, 0, 0)
    bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    # Real UVs for future concrete/steel texture sets.
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.02)
    bpy.ops.object.mode_set(mode='OBJECT')
    return obj


def girder(name, width, height, mat):
    flange = 0.18
    return join(name, [
        box('Lower flange', (width, 5, flange), (0, 2.5, flange / 2), mat),
        box('Web', (0.18, 5, height - 2 * flange), (0, 2.5, height / 2), mat),
        box('Upper flange', (width, 5, flange), (0, 2.5, height - flange / 2), mat),
    ])


def rectangular_shell(name, width, height, mat, thickness=0.45):
    return join(name, [
        box('Left wall', (thickness, 5, height + thickness),
            (-(width + thickness) / 2, 2.5, (height + thickness) / 2), mat),
        box('Right wall', (thickness, 5, height + thickness),
            ((width + thickness) / 2, 2.5, (height + thickness) / 2), mat),
        box('Roof', (width + 2 * thickness, 5, thickness),
            (0, 2.5, height + thickness / 2), mat),
    ])


def arch_shell(name, mat):
    radius, thickness, spring, segments = 5.0, 0.45, 2.0, 32
    verts, faces = [], []
    for y in (0.0, 5.0):
        for r in (radius, radius + thickness):
            for i in range(segments + 1):
                angle = math.pi * i / segments
                verts.append((r * math.cos(angle), y, spring + r * math.sin(angle)))
    ring = segments + 1
    for i in range(segments):
        faces.extend([
            (i, i + 1, 2 * ring + i + 1, 2 * ring + i),
            (ring + i, 3 * ring + i, 3 * ring + i + 1, ring + i + 1),
            (i, ring + i, ring + i + 1, i + 1),
            (2 * ring + i, 2 * ring + i + 1, 3 * ring + i + 1, 3 * ring + i),
        ])
    faces.extend([(0, 2 * ring, 3 * ring, ring),
                  (ring - 1, 2 * ring - 1, 4 * ring - 1, 3 * ring - 1)])
    mesh = bpy.data.meshes.new(name + 'Mesh')
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(mat)
    return join(name, [obj,
        box('Left spring wall', (thickness, 5, spring), (-radius - thickness / 2, 2.5, spring / 2), mat),
        box('Right spring wall', (thickness, 5, spring), (radius + thickness / 2, 2.5, spring / 2), mat)])


def main():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete(use_global=False)
    bpy.context.scene.unit_settings.system = 'METRIC'
    bpy.context.scene.unit_settings.scale_length = 1
    concrete = material('TR_Concrete', (0.38, 0.39, 0.39))
    steel = material('TR_Steel', (0.09, 0.12, 0.16), 0.85, 0.32)
    metal = material('TR_Galvanized', (0.34, 0.38, 0.41), 0.75, 0.38)
    rubber = material('TR_Rubber', (0.025, 0.025, 0.028), 0, 0.9)
    modules = []
    for name, size, position, mat in [
        ('Bridge_UrbanSlab_5m', (10, 5, 0.65), (0, 2.5, -0.325), concrete),
        ('Bridge_ConcreteDeck_5m', (10, 5, 0.4), (0, 2.5, -0.2), concrete),
        ('Bridge_Barrier_5m', (0.4, 5, 1.05), (0, 2.5, 0.525), concrete),
        ('Bridge_PierCap', (10, 1.5, 0.9), (0, 0, 0.45), concrete),
        ('Bridge_PierWall', (7, 1.1, 5), (0, 0, 2.5), concrete),
        ('Bridge_Abutment', (10, 1.5, 4), (0, 0, 2), concrete),
        ('Bridge_Bearing', (0.55, 0.45, 0.16), (0, 0, 0.08), rubber),
        ('Bridge_ExpansionJoint', (10, 0.2, 0.07), (0, 0, 0.035), steel),
        ('Tunnel_ServiceWalk_5m', (1, 5, 0.2), (0, 2.5, 0.1), concrete),
        ('Tunnel_LightHousing', (0.25, 1.2, 0.12), (0, 0, 0), metal),
        ('Tunnel_VentHousing', (0.9, 1.4, 0.6), (0, 0, 0), metal),
    ]:
        modules.append(join(name, [box(name, size, position, mat)]))
    modules.append(girder('Bridge_PrecastGirder_5m', 0.95, 1.5, concrete))
    modules.append(girder('Bridge_SteelGirder_5m', 0.8, 1.8, steel))
    modules.append(rectangular_shell('Tunnel_Underpass_5m', 10, 5.5, concrete, 0.65))
    modules.append(rectangular_shell('Tunnel_CutCover_5m', 10, 5.5, concrete))
    modules.append(arch_shell('Tunnel_Arched_5m', concrete))
    rail = [box('Handrail', (0.07, 5, 0.07), (0, 2.5, 1.1), metal, 0.012)]
    for y in (0, 1.25, 2.5, 3.75, 5):
        rail.append(box('Post', (0.06, 0.06, 1.1), (0, y, 0.55), metal, 0.01))
    modules.append(join('Bridge_Railing_5m', rail))
    # One source catalog; the generator's runtime meshing supplies continuous geometry.
    SOURCE.parent.mkdir(parents=True, exist_ok=True)
    EXPORT.mkdir(parents=True, exist_ok=True)
    manifest = []
    for obj in modules:
        bpy.ops.object.select_all(action='DESELECT')
        obj.select_set(True)
        bpy.context.view_layer.objects.active = obj
        bpy.ops.export_scene.fbx(filepath=str(EXPORT / (obj.name + '.fbx')),
            use_selection=True, global_scale=1, apply_unit_scale=True,
            apply_scale_options='FBX_SCALE_UNITS', bake_space_transform=True,
            object_types={'MESH'}, use_tspace=True, bake_anim=False,
            axis_forward='-Z', axis_up='Y', path_mode='AUTO')
        manifest.append({'name': obj.name, 'metres': list(obj.dimensions),
                         'vertices': len(obj.data.vertices), 'faces': len(obj.data.polygons)})
    (SOURCE.parent / 'structure-catalog.json').write_text(json.dumps(manifest, indent=2), encoding='utf-8')
    # Arrange the source as an inspectable catalog only after export at each module's origin.
    for i, obj in enumerate(modules):
        obj.location = ((i % 5) * 15, (i // 5) * 13, 0)
    bpy.ops.object.camera_add(location=(82, -56, 66))
    camera = bpy.context.object
    from mathutils import Vector
    camera.rotation_euler = (Vector((28, 20, 1.5)) - camera.location).to_track_quat('-Z', 'Y').to_euler()
    camera.data.type = 'ORTHO'
    camera.data.ortho_scale = 82
    bpy.context.scene.camera = camera
    bpy.ops.object.light_add(type='AREA', location=(25, 10, 55))
    light = bpy.context.object
    light.data.energy, light.data.shape, light.data.size = 120000, 'DISK', 40
    bpy.ops.object.light_add(type='SUN', location=(0, 0, 20))
    bpy.context.object.rotation_euler = (math.radians(25), math.radians(-20), math.radians(-30))
    bpy.context.object.data.energy = 1.8
    bpy.context.scene.world.color = (0.2, 0.2, 0.2)
    bpy.context.scene.render.engine = 'CYCLES'
    bpy.context.scene.cycles.samples = 24
    bpy.context.scene.render.resolution_x = 1400
    bpy.context.scene.render.resolution_y = 1000
    bpy.context.scene.render.resolution_percentage = 100
    preview = ROOT / 'Reports/VisualQA/structure-catalog-blender.png'
    preview.parent.mkdir(parents=True, exist_ok=True)
    bpy.context.scene.render.filepath = str(preview)
    bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE))
    bpy.ops.render.render(write_still=True)
    print('TRAMA STRUCTURE CATALOG:', len(modules), 'modules')


if __name__ == '__main__':
    main()
