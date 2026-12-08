"""Bake the procedural materials of a room to image textures, for the game export.

glTF cannot carry Cycles node graphs: every mesh of the room gets a UV map and
one material, `baked_<object>`, made of image textures (colour, roughness,
normal, and emission when the source glows). Glass is not baked: it gets a
plain material named `glass`, replaced by a transparent one in the game.

Colour, roughness and emission are baked through an Emission shader wired to
the source value, so lighting never ends up in the textures: the game lights
the rooms itself.
"""

import math
import os

import bmesh
import bpy
import numpy as np

from .paths import contained

GLASS_TRANSMISSION = 0.5
SAMPLES = 16
MARGIN = 8


def bake_room(collection, out_dir, texel_per_m=256, max_px=2048):
    """Bake every mesh of `collection` into `out_dir`; returns the written image paths."""
    out_dir = contained(out_dir)
    os.makedirs(out_dir, exist_ok=True)
    scene = bpy.context.scene
    _prepare_scene(scene)
    objects = _convert_to_meshes(collection)
    glass = _glass_material()
    written = []
    for obj in objects:
        if _is_glass(obj):
            _assign(obj, glass)
            continue
        written += _bake_object(scene, obj, out_dir, texel_per_m, max_px)
    return written


# ------------------------------------------------------------------ preparation
def _prepare_scene(scene):
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = SAMPLES
    scene.cycles.use_denoising = False
    scene.render.bake.margin = MARGIN
    scene.render.bake.use_clear = True


def _cutters(collection):
    """Objects used by boolean modifiers, directly or through a collection."""
    found = set()
    for obj in collection.all_objects:
        for mod in getattr(obj, 'modifiers', []):
            if mod.type != 'BOOLEAN':
                continue
            if mod.operand_type == 'COLLECTION' and mod.collection is not None:
                found.update(mod.collection.all_objects)
            elif mod.object is not None:
                found.add(mod.object)
    return found


def _convert_to_meshes(collection):
    """Apply modifiers, turn text into meshes, and drop the boolean cutters."""
    cutters = _cutters(collection)
    targets = [o for o in collection.all_objects
               if o.type in ('MESH', 'FONT') and o not in cutters]
    if not targets:
        return []
    bpy.ops.object.select_all(action='DESELECT')
    for obj in targets:
        obj.hide_set(False)
        obj.select_set(True)
    bpy.context.view_layer.objects.active = targets[0]
    bpy.ops.object.convert(target='MESH')
    for obj in cutters:
        bpy.data.objects.remove(obj, do_unlink=True)
    for child in list(collection.children):
        if not child.all_objects:
            bpy.data.collections.remove(child)
    return [o for o in collection.all_objects if o.type == 'MESH']


def _principled_nodes(mat):
    if not mat or not mat.use_nodes:
        return []
    return [n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED']


def _is_glass(obj):
    for slot in obj.material_slots:
        for bsdf in _principled_nodes(slot.material):
            sock = bsdf.inputs['Transmission Weight']
            if not sock.is_linked and sock.default_value >= GLASS_TRANSMISSION:
                return True
    return False


def _glass_material():
    mat = bpy.data.materials.get('glass') or bpy.data.materials.new('glass')
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get('Principled BSDF')
    bsdf.inputs['Transmission Weight'].default_value = 1.0
    bsdf.inputs['Roughness'].default_value = 0.05
    return mat


def _assign(obj, mat):
    obj.data.materials.clear()
    obj.data.materials.append(mat)


# ----------------------------------------------------------------------- UVs
def _surface(obj):
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bm.transform(obj.matrix_world)
    area = sum(f.calc_area() for f in bm.faces)
    bm.free()
    return area


def _image_size(obj, texel_per_m, max_px):
    side = math.sqrt(max(_surface(obj), 1e-6)) * texel_per_m
    size = 2 ** math.ceil(math.log2(max(side, 1)))
    return int(min(max(size, 64), max_px))


def _unwrap(obj):
    mesh = obj.data
    while mesh.uv_layers:
        mesh.uv_layers.remove(mesh.uv_layers[0])
    mesh.uv_layers.new(name='UVMap')
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.02)
    bpy.ops.uv.pack_islands(margin=0.01)
    bpy.ops.object.mode_set(mode='OBJECT')


# ---------------------------------------------------------------------- bake
def _source_socket(bsdf, name):
    """What feeds a Principled input: (linked socket or None, default value)."""
    sock = bsdf.inputs[name]
    if sock.is_linked:
        return sock.links[0].from_socket, None
    return None, sock.default_value


def _emits(obj):
    for slot in obj.material_slots:
        for bsdf in _principled_nodes(slot.material):
            strength = bsdf.inputs['Emission Strength']
            if strength.is_linked or strength.default_value > 0:
                return True
    return False


def _material_output(mat):
    outs = [n for n in mat.node_tree.nodes if n.type == 'OUTPUT_MATERIAL']
    active = [n for n in outs if n.is_active_output]
    return (active or outs)[0]


class _Rewire:
    """Temporarily feeds a Principled input into an Emission shader for baking.

    For 'Emission Color' the strength is baked too, divided by `strength` (the one the baked
    material gets): a plain material, whose Emission Color is white with a strength of 0,
    bakes black, and a mask wired into the strength (stars) shows.
    """

    def __init__(self, mat, input_name, strength=1.0):
        self.mat = mat
        self.input_name = input_name
        self.strength = strength

    def __enter__(self):
        tree = self.mat.node_tree
        out = _material_output(self.mat)
        self.previous = out.inputs['Surface'].links[0].from_socket if out.inputs['Surface'].is_linked else None
        self.emit = tree.nodes.new('ShaderNodeEmission')
        self.emit.inputs['Strength'].default_value = 1.0
        self.scale = None
        bsdfs = _principled_nodes(self.mat)
        if bsdfs:
            linked, value = _source_socket(bsdfs[0], self.input_name)
            if linked is not None:
                tree.links.new(linked, self.emit.inputs['Color'])
            elif isinstance(value, float):
                self.emit.inputs['Color'].default_value = (value, value, value, 1.0)
            else:
                self.emit.inputs['Color'].default_value = tuple(value)
            if self.input_name == 'Emission Color':
                self._bake_strength(tree, bsdfs[0])
        tree.links.new(self.emit.outputs['Emission'], out.inputs['Surface'])
        return self

    def _bake_strength(self, tree, bsdf):
        linked, value = _source_socket(bsdf, 'Emission Strength')
        if linked is None:
            self.emit.inputs['Strength'].default_value = value / self.strength
            return
        self.scale = tree.nodes.new('ShaderNodeMath')
        self.scale.operation = 'MULTIPLY'
        self.scale.inputs[1].default_value = 1.0 / self.strength
        tree.links.new(linked, self.scale.inputs[0])
        tree.links.new(self.scale.outputs[0], self.emit.inputs['Strength'])

    def __exit__(self, *exc):
        tree = self.mat.node_tree
        out = _material_output(self.mat)
        if self.previous is not None:
            tree.links.new(self.previous, out.inputs['Surface'])
        tree.nodes.remove(self.emit)
        if self.scale is not None:
            tree.nodes.remove(self.scale)


def _new_image(name, size, non_color, float_buffer=False):
    old = bpy.data.images.get(name)
    if old:
        bpy.data.images.remove(old)
    image = bpy.data.images.new(name, size, size, alpha=False, float_buffer=float_buffer)
    image.colorspace_settings.name = 'Non-Color' if non_color else 'sRGB'
    return image


def _bake_pass(scene, obj, image, kind, rewire=None, strength=1.0):
    # One entry per material: two slots sharing one would get two image nodes and two
    # nested rewires of the same node tree.
    mats = list(dict.fromkeys(s.material for s in obj.material_slots if s.material))
    added = []
    for mat in mats:
        node = mat.node_tree.nodes.new('ShaderNodeTexImage')
        node.image = image
        mat.node_tree.nodes.active = node
        added.append((mat, node))
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    try:
        if rewire:
            contexts = [_Rewire(m, rewire, strength) for m in mats]
            for c in contexts:
                c.__enter__()
            try:
                bpy.ops.object.bake(type='EMIT')
            finally:
                for c in contexts:
                    c.__exit__(None, None, None)
        elif kind == 'NORMAL':
            bpy.ops.object.bake(type='NORMAL', normal_space='TANGENT')
        else:
            bpy.ops.object.bake(type=kind)
    finally:
        for mat, node in added:
            mat.node_tree.nodes.remove(node)


def _save(image, out_dir):
    path = contained(os.path.join(out_dir, image.name + '.png'), out_dir)
    image.filepath_raw = path
    image.file_format = 'PNG'
    image.save()
    image.filepath = path
    return path


def _metallic(obj):
    for slot in obj.material_slots:
        for bsdf in _principled_nodes(slot.material):
            sock = bsdf.inputs['Metallic']
            if not sock.is_linked:
                return sock.default_value
    return 0.0


def _srgb(linear):
    return np.where(linear <= 0.0031308, linear * 12.92, 1.055 * np.power(linear, 1 / 2.4) - 0.055)


def _bake_emission(scene, obj, size):
    """Emission (colour x strength), scaled into [0, 1] for an 8-bit map.

    Baked first into a float image, so strengths above 1, set or driven by nodes (a star
    mask x 8), are not clipped; the peak becomes the baked material's strength.
    Returns (image, strength), or (None, 0.0) when nothing glows.
    """
    raw = _new_image(f'{obj.name}_emit_raw', size, True, float_buffer=True)
    _bake_pass(scene, obj, raw, 'EMIT', rewire='Emission Color', strength=1.0)
    px = np.empty(size * size * 4, dtype=np.float32)
    raw.pixels.foreach_get(px)
    bpy.data.images.remove(raw)
    rgb = np.clip(px.reshape(-1, 4)[:, :3], 0.0, None)
    peak = float(rgb.max())
    if peak <= 0.0:
        return None, 0.0
    out = np.ones((size * size, 4), dtype=np.float32)
    out[:, :3] = _srgb(rgb / peak)
    emit = _new_image(f'{obj.name}_emit', size, False)
    emit.pixels.foreach_set(out.ravel())
    emit.update()
    return emit, peak


def _bake_object(scene, obj, out_dir, texel_per_m, max_px):
    if not obj.material_slots or not any(s.material for s in obj.material_slots):
        return []
    _unwrap(obj)
    size = _image_size(obj, texel_per_m, max_px)
    color = _new_image(f'{obj.name}_color', size, False)
    rough = _new_image(f'{obj.name}_rough', size, True)
    normal = _new_image(f'{obj.name}_normal', size, True)
    _bake_pass(scene, obj, color, 'EMIT', rewire='Base Color')
    _bake_pass(scene, obj, rough, 'EMIT', rewire='Roughness')
    _bake_pass(scene, obj, normal, 'NORMAL')
    images = [color, rough, normal]
    emit, strength = _bake_emission(scene, obj, size) if _emits(obj) else (None, 0.0)
    if emit is not None:
        images.append(emit)
    written = [_save(im, out_dir) for im in images]
    _assign(obj, _baked_material(obj, color, rough, normal, emit, strength))
    return written


def _baked_material(obj, color, rough, normal, emit, strength):
    metallic = _metallic(obj)
    mat = bpy.data.materials.new(f'baked_{obj.name}')
    mat.use_nodes = True
    tree = mat.node_tree
    bsdf = tree.nodes.get('Principled BSDF')

    def tex(image, x, y):
        node = tree.nodes.new('ShaderNodeTexImage')
        node.image = image
        node.location = (x, y)
        return node

    tree.links.new(tex(color, -600, 300).outputs['Color'], bsdf.inputs['Base Color'])
    tree.links.new(tex(rough, -600, 0).outputs['Color'], bsdf.inputs['Roughness'])
    nmap = tree.nodes.new('ShaderNodeNormalMap')
    nmap.location = (-300, -300)
    tree.links.new(tex(normal, -600, -300).outputs['Color'], nmap.inputs['Color'])
    tree.links.new(nmap.outputs['Normal'], bsdf.inputs['Normal'])
    bsdf.inputs['Metallic'].default_value = metallic
    if emit is not None:
        tree.links.new(tex(emit, -600, -600).outputs['Color'], bsdf.inputs['Emission Color'])
        bsdf.inputs['Emission Strength'].default_value = strength
    return mat
