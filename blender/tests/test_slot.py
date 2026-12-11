"""Slot machine of the hall: the game build exports the lever and the reel recesses, the render build is unchanged.

    blender -b --factory-startup --python-exit-code 1 --python blender/tests/test_slot.py

Exits with 1 on the first failed check.
"""

import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))

import bpy  # noqa: E402
from mathutils import Vector  # noqa: E402

import build_museum as bm  # noqa: E402

PARTS = {'lever', 'reel-0', 'reel-1', 'reel-2'}


def check(cond, message):
    if not cond:
        print(f'[test_slot] FAIL: {message}', flush=True)
        sys.exit(1)


def base(name):
    """Object name without Blender's .001 suffix."""
    return re.sub(r'\.\d{3}$', '', name)


def build(game):
    scene = bm.reset_scene()
    bm.setup_world(scene)
    _, builders = bm.build(scene, game=game) if game else bm.build(scene)
    hall = next(b for b in builders if b.r.kind == 'hall')
    return scene, hall


def slot_ids(hall):
    return {a['id'] for a in hall.anchors if a['kind'] == 'slot'}


def render_build():
    _, hall = build(False)
    names = [o.name for o in hall.col.all_objects]
    check(not any(n.startswith('slot_lever') for n in names), 'render build has a slot_lever')
    check(sum(1 for n in names if base(n) == 'texte_7') == 3, 'render build lost its three "7"')
    check('hall_Rouleaux' in names, 'render build lost its reel screens')
    check(slot_ids(hall) == {None}, f'render build slot anchors: {slot_ids(hall)}')
    return {base(o.name) for o in hall.col.all_objects if 'museum_anchor' not in o}


def game_build():
    scene, hall = build(True)
    objects = {o.name: o for o in hall.col.all_objects}
    names = set(objects)
    lever = objects.get('slot_lever')
    check(lever is not None, 'game build has no slot_lever')
    ball = objects.get('slot_lever_ball')
    check(ball is not None and ball.parent is lever, 'slot_lever_ball is missing or not a child of slot_lever')
    check(not any(base(n) == 'texte_7' for n in names), 'game build still has the "7"')
    check('hall_Rouleaux' not in names, 'game build still has the reel screens')
    check('hall_Rouleaux_fond' in names, 'game build has no reel recess')
    check(slot_ids(hall) == {None} | PARTS, f'game build slot anchors: {slot_ids(hall)}')

    anchors = {a['id']: a for a in hall.anchors if a['kind'] == 'slot'}
    pos = {k: Vector(a['position']) for k, a in anchors.items()}
    gap = (lever.matrix_world.translation - pos['lever']).length
    check(gap < 0.001, f'slot_lever origin is {gap:.4f} m from slot:lever')

    reels = [pos[f'reel-{k}'] for k in range(3)]
    inward = (pos[None] - reels[1]).to_2d()
    inward.normalize()
    d = -inward
    right = Vector((d.y, -d.x))
    along = [r.to_2d().dot(right) for r in reels]
    check(along[0] < along[1] < along[2], f'reels not left to right: {along}')
    for a, b in ((0, 1), (1, 2)):
        spacing = (reels[a] - reels[b]).length
        check(abs(spacing - 0.2) < 0.002, f'reels {a} and {b} are {spacing:.3f} m apart')
    check(max(r.z for r in reels) - min(r.z for r in reels) < 0.001, 'reels at different heights')

    depsgraph = bpy.context.evaluated_depsgraph_get()
    forward = Vector((inward.x, inward.y, 0))
    for k, r in enumerate(reels):
        origin = r + forward * 0.3
        hit, location, *_ = scene.ray_cast(depsgraph, origin, -forward, distance=0.3 - 0.16)
        check(not hit, f'reel {k}: the recess is closed (hit at {tuple(round(v, 3) for v in location)})')
    return {base(n) for n, o in objects.items() if 'museum_anchor' not in o}


def main():
    render = render_build()
    game = game_build()
    removed, added = render - game, game - render
    check(removed == {'texte_7', 'hall_Rouleaux', 'hall_Boule_rouge'}, f'game build removed {sorted(removed)}')
    check(added == {'slot_lever', 'slot_lever_ball', 'hall_Rouleaux_fond'}, f'game build added {sorted(added)}')
    print('[test_slot] slot machine ok', flush=True)


main()
