"""Blender 5.2: original periodic PBR authoring, independent of AI albedo images.

blender -b --factory-startup --python Tools/author_production_surfaces.py -- --size 2048
All channels use the same authored relief. Nothing is inferred from photograph luminance.
Outputs remain candidates outside Packages until close-up and hardware review.
"""
import argparse
import hashlib
import json
import math
from pathlib import Path
import sys
import bpy

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / 'ArtSource/Textures/ProductionCandidates/PBR-v1'
SOURCE = ROOT / 'ArtSource/Blender/trama_roads_surfaces_v1.blend'
parser = argparse.ArgumentParser()
parser.add_argument('--size', type=int, default=2048, choices=(256, 2048, 4096))
args = parser.parse_args(sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else [])
OUT.mkdir(parents=True, exist_ok=True)
SOURCE.parent.mkdir(parents=True, exist_ok=True)
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete(use_global=False)
scene = bpy.context.scene
scene.render.engine = 'CYCLES'
scene.cycles.samples = 4
scene.cycles.use_denoising = False
scene.render.bake.use_clear = True
scene.render.bake.margin = 0
scene.view_settings.view_transform = 'Standard'
scene.render.image_settings.file_format = 'PNG'


def nodes_material(name):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    mat.node_tree.nodes.clear()
    return mat, mat.node_tree.nodes, mat.node_tree.links


class Author:
    def __init__(self, name, tile):
        self.mat, self.nodes, self.links = nodes_material(name)
        self.tile = tile
        self.output = self.nodes.new('ShaderNodeOutputMaterial')
        self.bsdf = self.nodes.new('ShaderNodeBsdfPrincipled')
        self.links.new(self.bsdf.outputs['BSDF'], self.output.inputs['Surface'])
        uv = self.nodes.new('ShaderNodeTexCoord')
        sep = self.nodes.new('ShaderNodeSeparateXYZ')
        self.links.new(uv.outputs['UV'], sep.inputs[0])
        self.u, self.v = sep.outputs['X'], sep.outputs['Y']
        # A 4D torus gives exactly periodic noise, with local scale measured in metres.
        au, av = self.math('MULTIPLY', self.u, math.tau), self.math('MULTIPLY', self.v, math.tau)
        radius = tile / math.tau
        self.vector = self.combine(self.math('MULTIPLY', self.math('COSINE', au), radius),
                                   self.math('MULTIPLY', self.math('SINE', au), radius),
                                   self.math('MULTIPLY', self.math('COSINE', av), radius))
        self.w = self.math('MULTIPLY', self.math('SINE', av), radius)

    def connect(self, value, socket):
        if isinstance(value, (float, int, tuple)):
            socket.default_value = value
        else:
            self.links.new(value, socket)

    def math(self, operation, a, b=0):
        node = self.nodes.new('ShaderNodeMath')
        node.operation = operation
        self.connect(a, node.inputs[0]); self.connect(b, node.inputs[1])
        return node.outputs[0]

    def combine(self, x, y, z):
        node = self.nodes.new('ShaderNodeCombineXYZ')
        for value, socket in zip((x, y, z), node.inputs): self.connect(value, socket)
        return node.outputs[0]

    def noise(self, scale, detail=2):
        node = self.nodes.new('ShaderNodeTexNoise')
        node.noise_dimensions = '4D'
        self.connect(self.vector, node.inputs['Vector']); self.connect(self.w, node.inputs['W'])
        node.inputs['Scale'].default_value = scale
        node.inputs['Detail'].default_value = detail
        node.inputs['Roughness'].default_value = 0.63
        return node.outputs['Fac']

    def remap(self, value, low, high):
        return self.math('ADD', low, self.math('MULTIPLY', value, high - low))

    def ramp(self, value, entries):
        node = self.nodes.new('ShaderNodeValToRGB')
        for elem in list(node.color_ramp.elements)[2:]: node.color_ramp.elements.remove(elem)
        for i, (position, color) in enumerate(entries):
            elem = node.color_ramp.elements[i] if i < 2 else node.color_ramp.elements.new(position)
            elem.position = position; elem.color = (*color, 1)
        node.color_ramp.interpolation = 'EASE'
        self.connect(value, node.inputs[0])
        return node.outputs['Color']

    def finish(self, base, height, rough, ao, metallic=0):
        self.base, self.height = base, height
        self.mask = self.combine(metallic, ao, 1)
        # Separate alpha smoothness is joined while baking; R metal/G AO/B detail/A smoothness.
        self.smooth = self.math('SUBTRACT', 1, rough)
        self.connect(base, self.bsdf.inputs['Base Color'])
        self.connect(rough, self.bsdf.inputs['Roughness'])
        self.bsdf.inputs['Metallic'].default_value = metallic
        bump = self.nodes.new('ShaderNodeBump')
        bump.inputs['Distance'].default_value = 1
        bump.inputs['Strength'].default_value = 1
        self.connect(height, bump.inputs['Height'])
        self.links.new(bump.outputs['Normal'], self.bsdf.inputs['Normal'])


def author(kind):
    a = Author(kind, 2.0)
    micro = a.noise(160, 2)
    grain = a.noise(95, 1)
    coarse = a.noise(3, 3)
    if kind == 'asphalt':
        pebbles = a.ramp(grain, [(0.30, (0.018, 0.019, 0.020)),
            (0.48, (0.037, 0.038, 0.039)), (0.63, (0.11, 0.105, 0.097)), (0.76, (0.16, 0.153, 0.14))])
        mix = a.nodes.new('ShaderNodeMixRGB'); mix.blend_type = 'MULTIPLY'
        a.connect(pebbles, mix.inputs[1]); a.connect(a.remap(coarse, 0.86, 1.12), mix.inputs[2])
        mix.inputs[0].default_value = 1
        h = a.math('ADD', a.remap(grain, -0.0014, 0.0014), a.remap(micro, -0.00025, 0.00025))
        a.finish(mix.outputs[0], h, a.remap(grain, 0.91, 0.69), a.remap(grain, 0.86, 1))
    elif kind == 'sidewalk':
        # Four 50 cm slabs per axis. Rounded shoulders and a 4 mm mortar joint.
        def grid_distance(coord):
            fraction = a.math('FRACT', a.math('MULTIPLY', coord, 4))
            return a.math('MULTIPLY', a.math('MINIMUM', fraction, a.math('SUBTRACT', 1, fraction)), 0.5)
        distance = a.math('MINIMUM', grid_distance(a.u), grid_distance(a.v))
        shoulder = a.nodes.new('ShaderNodeMapRange'); shoulder.interpolation_type = 'SMOOTHSTEP'
        a.connect(distance, shoulder.inputs['Value'])
        shoulder.inputs['From Min'].default_value = .002
        shoulder.inputs['From Max'].default_value = .009
        top = shoulder.outputs[0]
        h = a.math('ADD', a.remap(top, -.004, 0), a.remap(micro, -.00025, .00025))
        base = a.math('MULTIPLY', a.remap(top, .15, .34), a.remap(coarse, .92, 1.08))
        base = a.math('MULTIPLY', base, a.remap(micro, .94, 1.06))
        a.finish(base, h, a.remap(micro, .78, .88), a.remap(top, .68, 1))
    elif kind == 'concrete':
        h = a.math('ADD', a.remap(micro, -.0003, .0003), a.remap(grain, -.0001, .0001))
        base = a.math('MULTIPLY', a.remap(micro, .29, .35), a.remap(coarse, .94, 1.06))
        a.finish(base, h, a.remap(micro, .72, .88), a.remap(micro, .94, 1))
    else:
        cell = a.nodes.new('ShaderNodeTexVoronoi'); cell.voronoi_dimensions = '4D'; cell.feature = 'F1'
        a.connect(a.vector, cell.inputs['Vector']); a.connect(a.w, cell.inputs['W'])
        cell.inputs['Scale'].default_value = 80
        base = a.ramp(cell.outputs['Color'], [(0, (.43, .44, .46)), (1, (.62, .63, .65))])
        a.finish(base, a.remap(micro, -.00001, .00001), a.remap(grain, .27, .39), 1, metallic=1)
    return a


def bake(a, obj, channel, value, alpha=None):
    image = bpy.data.images.new(f'{a.mat.name}-{channel}', width=args.size, height=args.size, alpha=True, float_buffer=True)
    image.colorspace_settings.name = 'sRGB' if channel == 'albedo' else 'Non-Color'
    target = a.nodes.new('ShaderNodeTexImage'); target.image = image
    a.nodes.active = target; target.select = True
    emission = None
    if channel != 'normal':
        emission = a.nodes.new('ShaderNodeEmission')
        a.connect(value, emission.inputs['Color'])
        a.links.new(emission.outputs[0], a.output.inputs['Surface'])
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.select_all(action='DESELECT'); obj.select_set(True)
    print(f'Baking {image.name} at native {args.size}px', flush=True)
    bpy.ops.object.bake(type='NORMAL' if channel == 'normal' else 'EMIT', normal_space='TANGENT')
    if alpha is not None:
        # Bake smoothness from the same node graph, then pack only the channel values.
        smooth = bpy.data.images.new(f'{a.mat.name}-smoothness', width=args.size, height=args.size, alpha=True, float_buffer=True)
        smooth.colorspace_settings.name = 'Non-Color'; target.image = smooth
        a.connect(alpha, emission.inputs['Color'])
        bpy.ops.object.bake(type='EMIT')
        # This packs original Blender bake outputs; no generated/reference image is edited.
        import numpy as np
        packed = np.empty(args.size * args.size * 4, dtype=np.float32)
        smooth_pixels = np.empty_like(packed)
        image.pixels.foreach_get(packed); smooth.pixels.foreach_get(smooth_pixels)
        packed[3::4] = smooth_pixels[0::4]
        image.pixels.foreach_set(packed); image.update()
        bpy.data.images.remove(smooth); target.image = image
    image.filepath_raw = str(OUT / (image.name + '.png'))
    image.file_format = 'PNG'
    scene.render.image_settings.color_mode = 'RGBA'
    scene.render.image_settings.color_depth = '16' if channel == 'height' else '8'
    image.save_render(image.filepath_raw, scene=scene)
    if emission is not None: a.nodes.remove(emission)
    a.links.new(a.bsdf.outputs[0], a.output.inputs['Surface'])
    return image


records = []
for index, kind in enumerate(('asphalt', 'sidewalk', 'concrete', 'galvanized-metal')):
    a = author(kind)
    bpy.ops.mesh.primitive_plane_add(size=a.tile, location=(index * 2.2, 0, 0))
    obj = bpy.context.object; obj.name = kind; obj.data.materials.append(a.mat)
    # Apply units before tangent-space bump bake.
    obj.scale = (1, 1, 1)
    maps = {}
    height_range = .006 if kind == 'sidewalk' else (.002 if kind == 'asphalt' else .0005)
    encoded_height = a.remap(a.height, .5, .5 + 1 / (2 * height_range))
    for channel, value, alpha in (('albedo', a.base, None), ('normal', None, None),
                                   ('mask', a.mask, a.smooth), ('height', encoded_height, None)):
        image = bake(a, obj, channel, value, alpha)
        file = Path(image.filepath_raw)
        maps[channel] = {'path': file.relative_to(ROOT).as_posix(), 'sha256': hashlib.sha256(file.read_bytes()).hexdigest()}
    records.append({'id': kind, 'size': args.size, 'tileMeters': [a.tile, a.tile],
        'heightRangeMeters': [-height_range, height_range], 'maps': maps})

# The .blend stores editable procedural sources, without temporary bake targets or
# missing generated-image dependencies. The PNG exports have their own manifest.
for mat in bpy.data.materials:
    if not mat.use_nodes: continue
    graph = mat.node_tree
    for node in list(graph.nodes):
        if node.type == 'TEX_IMAGE': graph.nodes.remove(node)
    incoming = {node: [] for node in graph.nodes}
    for link in graph.links: incoming[link.to_node].append(link.from_node)
    depth_cache = {}
    def depth(node):
        if node not in depth_cache:
            depth_cache[node] = 0 if not incoming[node] else max(depth(parent) for parent in incoming[node]) + 1
        return depth_cache[node]
    rows = {}
    for node in graph.nodes:
        layer = depth(node); row = rows.get(layer, 0); rows[layer] = row + 1
        node.location = (layer * 240, -row * 300)
for image in list(bpy.data.images):
    if image.users == 0: bpy.data.images.remove(image)
bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE))
(OUT / 'manifest.json').write_text(json.dumps({'schemaVersion': 1, 'status': 'candidate-not-approved',
    'authoring': 'Original Blender procedural nodes; periodic 4D torus. AI sources are visual references only.',
    'maskChannels': 'R metallic, G cavity AO, B detail, A smoothness',
    'heightEncoding': '16-bit linear PNG. 0.5 = road datum; height=(pixel-0.5)*2*heightRangeMeters[1].',
    'normalConvention': 'Tangent +Y, Blender/OpenGL; import Unity normal map without green flip',
    'surfaces': records}, indent=2), encoding='utf-8')
print('Candidate surface authoring complete; final release approval remains pending.', flush=True)
