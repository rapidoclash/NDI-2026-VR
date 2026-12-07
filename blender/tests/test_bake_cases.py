"""Edge cases of the bake and the anchors, on small objects built here.

    blender -b --factory-startup --python-exit-code 1 --python blender/tests/test_bake_cases.py

- one material in two slots of the same object bakes without error;
- an Emission Strength driven by nodes (mask x 8) keeps its strength in the baked material;
- a room collection with no mesh bakes nothing and does not fail;
- a second anchor with a name already taken is refused, not renamed `slot.001`.
"""

import os
import shutil
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))

import bpy  # noqa: E402

import build_museum as bm  # noqa: E402
from museum import anchors, bake  # noqa: E402

OUT = os.path.join(os.path.dirname(HERE), 'out', 'test-bake-cases')


def check(cond, message):
    if not cond:
        print(f'[test_bake_cases] FAIL: {message}', flush=True)
        sys.exit(1)


def collection(name):
    col = bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(col)
    return col


def cube(col, name, materials):
    bpy.ops.mesh.primitive_cube_add(size=1)
    obj = bpy.context.active_object
    obj.name = name
    for c in obj.users_collection:
        c.objects.unlink(obj)
    col.objects.link(obj)
    for mat in materials:
        obj.data.materials.append(mat)
    for i, poly in enumerate(obj.data.polygons):
        poly.material_index = i % len(materials)
    return obj


def plain(name):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    mat.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (0.6, 0.5, 0.4, 1)
    return mat


def glowing_mask(name, factor):
    """Emission Color white, Emission Strength = checker mask x factor."""
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    tree = mat.node_tree
    bsdf = tree.nodes['Principled BSDF']
    bsdf.inputs['Emission Color'].default_value = (1, 1, 1, 1)
    checker = tree.nodes.new('ShaderNodeTexChecker')
    checker.inputs['Scale'].default_value = 4
    mul = tree.nodes.new('ShaderNodeMath')
    mul.operation = 'MULTIPLY'
    mul.inputs[1].default_value = factor
    tree.links.new(checker.outputs['Fac'], mul.inputs[0])
    tree.links.new(mul.outputs[0], bsdf.inputs['Emission Strength'])
    return mat


def baked_strength(obj):
    mat = obj.material_slots[0].material
    return mat.node_tree.nodes['Principled BSDF'].inputs['Emission Strength'].default_value


def main():
    shutil.rmtree(OUT, ignore_errors=True)
    bm.reset_scene()

    col = collection('cases')
    stone = plain('stone')
    twice = cube(col, 'twice', [stone, stone])
    stars = cube(col, 'stars', [glowing_mask('stars', 8.0)])
    stars.location.x = 3
    bake.bake_room(col, OUT, texel_per_m=64)
    check(twice.material_slots[0].material.name == 'baked_twice', 'twice: not baked')
    out = next(n for n in stone.node_tree.nodes if n.type == 'OUTPUT_MATERIAL')
    surface = out.inputs['Surface']
    check(surface.is_linked and surface.links[0].from_node.type == 'BSDF_PRINCIPLED',
          'stone: source material not restored after the bake')
    extra = [n.name for n in stone.node_tree.nodes if n.type in ('EMISSION', 'TEX_IMAGE', 'MATH')]
    check(not extra, f'stone: bake nodes left behind: {extra}')
    print('[test_bake_cases] one material in two slots ok', flush=True)

    strength = baked_strength(stars)
    check(7.5 <= strength <= 8.5, f'stars: baked strength {strength:.2f}, expected about 8')
    emit = bpy.data.images.load(os.path.join(OUT, 'stars_emit.png'))
    peak = max(list(emit.pixels)[0::4])
    check(peak > 0.95, f'stars: emission map peaks at {peak:.2f}, expected 1')
    print(f'[test_bake_cases] node-driven emission ok: strength {strength:.2f}', flush=True)

    empty = collection('empty_room')
    anchors.add(empty, 'node', 'nowhere', (0, 0, 0), 0)
    check(bake.bake_room(empty, OUT) == [], 'a room without mesh wrote images')
    print('[test_bake_cases] room without mesh ok', flush=True)

    anchors.add(empty, 'slot', None, (0, 0, 0), 0)
    try:
        anchors.add(empty, 'slot', None, (1, 0, 0), 0)
    except ValueError as err:
        print(f'[test_bake_cases] duplicate anchor refused: {err}', flush=True)
    else:
        check(False, 'a second `slot` anchor was accepted')
    check('slot.001' not in bpy.data.objects, 'slot.001 left in the scene')


main()
