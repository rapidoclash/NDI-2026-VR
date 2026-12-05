"""Export the museum for the Unity game (game/Assets/Museum).

    blender -b --factory-startup --python blender/export_game.py -- [--only room1,room2] [--texel 256]

Writes, under game/Assets/Museum/:
    Rooms/<room-id>.glb         one per room, in world coordinates, with its anchors
                                (item:<id>, node:<id>, slot) and lights, baked textures embedded
    Rooms/anchors.json          anchors of every room and the items left without a plinth,
                                positions in Blender world coordinates (metres, Z up)
    Resources/Data/...          byte-identical copies of src/data/museum.json and rooms/<id>.json
    Resources/Images/...        item pictures converted to PNG, same sub-path as their `image`

Files of rooms or pictures no longer in the data are removed. Bakes go to blender/out/bake/.
"""

import argparse
import json
import os
import shutil
import sys

import bpy

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

import build_museum as bm  # noqa: E402
from museum.bake import bake_room  # noqa: E402
from museum.layout import load_data  # noqa: E402
from museum.paths import REPO_ROOT, contained, data_file  # noqa: E402

GAME_DIR = contained(os.path.join(REPO_ROOT, 'game', 'Assets', 'Museum'))
ROOMS_DIR = os.path.join(GAME_DIR, 'Rooms')
DATA_DIR = os.path.join(GAME_DIR, 'Resources', 'Data')
IMAGES_DIR = os.path.join(GAME_DIR, 'Resources', 'Images')
BAKE_DIR = os.path.join(HERE, 'out', 'bake')
SRC_DATA = os.path.join(REPO_ROOT, 'src', 'data')
PUBLIC = os.path.join(REPO_ROOT, 'public')


def parse_args():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    p = argparse.ArgumentParser()
    p.add_argument('--only', default='')
    p.add_argument('--texel', type=int, default=256)
    return p.parse_args(argv)


def picture_target(image):
    """PNG path in the game for an item `image` such as /images/ia/x.webp."""
    rel = image.lstrip('/')
    if not rel.startswith('images/'):
        raise ValueError(f'unexpected picture path: {image}')
    stem = os.path.splitext(rel[len('images/'):])[0]
    return contained(os.path.join(IMAGES_DIR, stem + '.png'), IMAGES_DIR)


def export_content():
    """Copy the data files and convert the item pictures, removing stale ones."""
    museum, rooms = load_data()
    shutil.rmtree(DATA_DIR, ignore_errors=True)
    os.makedirs(os.path.join(DATA_DIR, 'rooms'))
    shutil.copyfile(os.path.join(SRC_DATA, 'museum.json'), os.path.join(DATA_DIR, 'museum.json'))
    for room in rooms:
        src = data_file(os.path.join(SRC_DATA, 'rooms'), room['id'])
        shutil.copyfile(src, data_file(os.path.join(DATA_DIR, 'rooms'), room['id']))

    shutil.rmtree(IMAGES_DIR, ignore_errors=True)
    count = 0
    for room in rooms:
        for item in room.get('items', []):
            if not item.get('image'):
                continue
            src = contained(os.path.join(PUBLIC, item['image'].lstrip('/')), PUBLIC)
            target = picture_target(item['image'])
            os.makedirs(os.path.dirname(target), exist_ok=True)
            image = bpy.data.images.load(src)
            if not image.has_data:
                image.pixels[0]   # forces Blender to decode the file
            image.filepath_raw = target
            image.file_format = 'PNG'
            image.save()
            bpy.data.images.remove(image)
            count += 1
    print(f'[museum] content: {len(rooms)} rooms, {count} pictures')


def _select_room(collection):
    bpy.ops.object.select_all(action='DESELECT')
    for obj in collection.all_objects:
        obj.hide_set(False)
        obj.select_set(True)


def export_rooms(builders, only, texel_per_m):
    os.makedirs(ROOMS_DIR, exist_ok=True)
    path = os.path.join(ROOMS_DIR, 'anchors.json')
    previous = {}
    if os.path.isfile(path):
        with open(path, encoding='utf-8') as f:
            previous = json.load(f).get('rooms', {})
    ids = [b.r.id for b in builders]
    result = {rid: previous[rid] for rid in ids if rid in previous}

    for builder in builders:
        rid = builder.r.id
        if only and rid not in only:
            continue
        collection = builder.col
        bake_room(collection, data_file(BAKE_DIR, rid, ''), texel_per_m)
        _select_room(collection)
        bpy.ops.export_scene.gltf(
            filepath=data_file(ROOMS_DIR, rid, '.glb'), export_format='GLB', use_selection=True,
            export_apply=True, export_cameras=False, export_lights=True, export_extras=True,
            export_yup=True)
        result[rid] = {'anchors': builder.anchors, 'skipped': builder.skipped}
        print(f'[museum] room {rid}: exported')

    for name in os.listdir(ROOMS_DIR):
        stem, ext = os.path.splitext(name)
        if ext in ('.glb', '.meta') and stem.split('.')[0] not in ids:
            os.remove(os.path.join(ROOMS_DIR, name))
    with open(path, 'w', encoding='utf-8') as f:
        json.dump({'rooms': result}, f, indent=2, ensure_ascii=False)
    return result


def export(only=frozenset(), texel_per_m=256):
    scene = bm.reset_scene()
    bm.setup_world(scene)
    _, builders = bm.build(scene)
    rooms = export_rooms(builders, set(only), texel_per_m)
    export_content()
    items = sum(1 for r in rooms.values() for a in r['anchors'] if a['kind'] == 'item')
    skipped = [i for r in rooms.values() for i in r['skipped']]
    print(f'[museum] export: {len(rooms)} rooms, {items} items, '
          f'{len(skipped)} skipped{": " + ", ".join(skipped) if skipped else ""}')


if __name__ == '__main__':
    args = parse_args()
    export({s for s in args.only.split(',') if s}, args.texel)
