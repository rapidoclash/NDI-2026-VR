"""Anchors of the game export: one empty per node, per placed exhibit, and the slot machine.

    blender -b --factory-startup --python blender/tests/test_anchors.py

Exits with 1 on the first failed check.
"""

import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))

import bpy  # noqa: E402

import build_museum as bm  # noqa: E402
from museum.layout import load_data  # noqa: E402


def check(cond, message):
    if not cond:
        print(f'[test_anchors] FAIL: {message}', flush=True)
        sys.exit(1)


def main():
    scene = bm.reset_scene()
    bm.setup_world(scene)
    _, builders = bm.build(scene)

    museum, rooms = load_data()
    nodes = [n['id'] for r in rooms for n in r['nodes']]
    placed = [m['item'] for r in rooms for n in r['nodes'] for m in n.get('markers', [])]
    empties = [o for o in bpy.data.objects if o.type == 'EMPTY' and 'museum_anchor' in o]
    names = [o.name for o in empties]

    for node in nodes:
        check(names.count(f'node:{node}') == 1, f'no node: anchor (or several) for "{node}"')
    skipped = [i for b in builders for i in b.skipped]
    for item in placed:
        check(names.count(f'item:{item}') == 1 or item in skipped, f'no item: anchor for "{item}"')
    slots = [o for o in empties if o.name == 'slot']
    check(len(slots) == 1, f'expected one slot anchor, found {len(slots)}')
    hall = next(b for b in builders if b.r.kind == 'hall')
    check(any(a['kind'] == 'slot' for a in hall.anchors), 'slot anchor is not in the hall')

    by_name = {o.name: o for o in empties}
    count = 0
    for b in builders:
        for a in b.anchors:
            name = a['kind'] if a['id'] is None else f"{a['kind']}:{a['id']}"
            world = by_name[name].matrix_world.translation
            gap = max(abs(world[k] - a['position'][k]) for k in range(3))
            check(gap < 0.001, f'{name}: recorded position is {gap:.4f} m away from the empty')
            count += 1
    n_items = sum(1 for b in builders for a in b.anchors if a['kind'] == 'item')
    print(f'[test_anchors] anchors ok: {len(nodes)} nodes, {n_items} items, 1 slot ({count} total), '
          f'skipped: {skipped or "none"}', flush=True)


main()
