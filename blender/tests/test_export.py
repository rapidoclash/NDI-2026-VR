"""Game export of two rooms: GLB files, anchors, data copies and pictures in game/Assets/Museum.

    blender -b --factory-startup --python-exit-code 1 --python blender/tests/test_export.py
"""

import filecmp
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))

import export_game  # noqa: E402
from museum.layout import load_data  # noqa: E402

GAME = export_game.GAME_DIR
DATA = os.path.join(export_game.REPO_ROOT, 'src', 'data')


def check(cond, message):
    if not cond:
        print(f'[test_export] FAIL: {message}', flush=True)
        sys.exit(1)


def main():
    export_game.export(only={'hall', 'energie'}, texel_per_m=64)
    _, rooms = load_data()
    energie = next(r for r in rooms if r['id'] == 'energie')

    for room in ('hall', 'energie'):
        glb = os.path.join(GAME, 'Rooms', f'{room}.glb')
        check(os.path.isfile(glb) and os.path.getsize(glb) > 100_000, f'{glb} missing or too small')
    with open(os.path.join(GAME, 'Rooms', 'anchors.json'), encoding='utf-8') as f:
        anchors = json.load(f)['rooms']
    names = {(a['kind'], a['id']) for a in anchors['hall']['anchors']}
    check(('node', 'hall') in names, 'node:hall missing from anchors.json')
    check(('slot', None) in names, 'slot missing from anchors.json')
    energie_items = {a['id'] for a in anchors['energie']['anchors'] if a['kind'] == 'item'}
    for item in energie['items']:
        check(item['id'] in energie_items or item['id'] in anchors['energie']['skipped'],
              f'item {item["id"]} missing from anchors.json')

    copies = [('museum.json', 'museum.json')] + [(f'rooms/{r["id"]}.json', f'rooms/{r["id"]}.json') for r in rooms]
    for src, dst in copies:
        target = os.path.join(GAME, 'Resources', 'Data', dst)
        check(os.path.isfile(target) and filecmp.cmp(os.path.join(DATA, src), target, shallow=False),
              f'{dst} is not a byte-identical copy')
    for item in energie['items']:
        if item.get('image'):
            png = export_game.picture_target(item['image'])
            check(os.path.isfile(png), f'picture of {item["id"]} missing: {png}')

    stale = os.path.join(GAME, 'Resources', 'Images', 'energie', 'stale.png')
    with open(stale, 'wb') as f:
        f.write(b'stale')
    export_game.export_content()
    check(not os.path.exists(stale), 'stale picture survived a new export')
    print('[test_export] export ok', flush=True)


main()
