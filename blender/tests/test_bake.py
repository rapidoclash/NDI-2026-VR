"""Baking one room: every mesh gets UVs and a material made of image textures.

    blender -b --factory-startup --python-exit-code 1 --python blender/tests/test_bake.py
"""

import os
import shutil
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))

import bpy  # noqa: E402

import build_museum as bm  # noqa: E402
from museum import bake  # noqa: E402

OUT = os.path.join(os.path.dirname(HERE), 'out', 'test-bake')


def check(cond, message):
    if not cond:
        print(f'[test_bake] FAIL: {message}', flush=True)
        sys.exit(1)


def pixel_std(image):
    px = list(image.pixels)[0::4]   # red channel
    mean = sum(px) / len(px)
    return (sum((p - mean) ** 2 for p in px) / len(px)) ** 0.5


def main():
    shutil.rmtree(OUT, ignore_errors=True)
    scene = bm.reset_scene()
    bm.setup_world(scene)
    bm.build(scene)
    col = bpy.data.collections['salle_energie']
    written = bake.bake_room(col, OUT)
    check(written, 'no image written')

    meshes = [o for o in col.all_objects if o.type == 'MESH']
    check(meshes, 'no mesh left in the room')
    check(not [o for o in col.all_objects if o.type == 'FONT'], 'text objects were not converted')
    for obj in meshes:
        check('UVMap' in obj.data.uv_layers, f'{obj.name}: no UVMap')
        mats = [s.material for s in obj.material_slots]
        check(len(mats) == 1, f'{obj.name}: {len(mats)} materials, expected 1')
        mat = mats[0]
        if mat.name.startswith('glass'):
            continue
        check(mat.name == f'baked_{obj.name}', f'{obj.name}: material {mat.name}')
        images = [n.image for n in mat.node_tree.nodes if n.type == 'TEX_IMAGE']
        check(len(images) >= 3, f'{obj.name}: {len(images)} image textures')
        for im in images:
            path = bpy.path.abspath(im.filepath)
            check(os.path.isfile(path), f'{obj.name}: missing {path}')
            check(64 <= im.size[0] <= 2048 and 64 <= im.size[1] <= 2048, f'{im.name}: size {tuple(im.size)}')

    floor = bpy.data.images.load(os.path.join(OUT, 'energie_sol_color.png'))
    std = pixel_std(floor)
    check(std > 0.01, f'floor colour is uniform (std {std:.4f})')
    print(f'[test_bake] bake ok: {len(meshes)} meshes, {len(written)} images, floor std {std:.3f}', flush=True)

    # An object joining glowing and plain materials (the espace masonry and its starry vault):
    # only the glow is baked into the emission map, the plain stone stays black.
    bake.bake_room(bpy.data.collections['salle_espace'], OUT, texel_per_m=32)
    emit = bpy.data.images.load(os.path.join(OUT, 'espace_maconnerie_emit.png'))
    red = list(emit.pixels)[0::4]
    lit = sum(1 for p in red if p > 0.5) / len(red)
    check(lit < 0.1, f'espace masonry emission map is {lit:.0%} lit: plain stone baked as glowing')
    print(f'[test_bake] espace masonry emission ok: {lit:.1%} lit', flush=True)


main()
