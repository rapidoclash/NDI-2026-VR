"""Game export of two rooms: GLB files, anchors, data copies and pictures.

Writes to blender/out/test-export, never to game/Assets/Museum: the committed assets stay
as the full export made them.

    blender -b --factory-startup --python-exit-code 1 --python blender/tests/test_export.py
"""

import filecmp
import json
import os
import shutil
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))

import export_game  # noqa: E402
from museum.layout import load_data  # noqa: E402

GAME = os.path.join(os.path.dirname(HERE), 'out', 'test-export')
DATA = os.path.join(export_game.REPO_ROOT, 'src', 'data')


def check(cond, message):
    if not cond:
        print(f'[test_export] FAIL: {message}', flush=True)
        sys.exit(1)


def touch(path, content=b'x'):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, 'wb') as f:
        f.write(content)


def main():
    real_game = export_game.GAME_DIR
    shutil.rmtree(GAME, ignore_errors=True)
    export_game.set_game_dir(GAME)
    rooms_dir = os.path.join(GAME, 'Rooms')
    # Unity's .meta of anchors.json must survive; a room no longer in the data must go.
    touch(os.path.join(rooms_dir, 'anchors.json.meta'), b'guid: kept')
    touch(os.path.join(rooms_dir, 'gone.glb'))
    touch(os.path.join(rooms_dir, 'gone.glb.meta'))

    export_game.export(only={'hall', 'energie'}, texel_per_m=64)
    check(export_game.GAME_DIR != real_game and not GAME.startswith(real_game),
          'the test wrote into game/Assets/Museum')
    check(os.path.isfile(os.path.join(rooms_dir, 'anchors.json.meta')), 'anchors.json.meta was removed')
    for name in ('gone.glb', 'gone.glb.meta'):
        check(not os.path.exists(os.path.join(rooms_dir, name)), f'stale {name} survived the export')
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
    touch(stale, b'stale')
    export_game.export_content()
    check(not os.path.exists(stale), 'stale picture survived a new export')
    print('[test_export] export ok', flush=True)


main()
