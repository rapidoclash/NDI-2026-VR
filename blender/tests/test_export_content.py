"""Content export keeps Unity's .meta files of what stays and removes stale files with theirs.

    blender -b --factory-startup --python-exit-code 1 --python blender/tests/test_export_content.py
"""

import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))

import export_game  # noqa: E402
from museum.layout import load_data  # noqa: E402


def check(cond, message):
    if not cond:
        print(f'[test_export_content] FAIL: {message}', flush=True)
        sys.exit(1)


def main():
    export_game.export_content()
    _, rooms = load_data()
    item = next(i for r in rooms for i in r.get('items', []) if i.get('image'))
    kept = export_game.picture_target(item['image'])
    kept_meta = kept + '.meta'
    data_meta = os.path.join(export_game.DATA_DIR, 'museum.json.meta')
    saved = {}
    for meta in (kept_meta, data_meta):
        if os.path.isfile(meta):
            with open(meta, 'rb') as f:
                saved[meta] = f.read()
        else:
            with open(meta, 'w') as f:
                f.write('fileFormatVersion: 2\nguid: test\n')
            saved[meta] = None

    stale_dir = os.path.join(export_game.IMAGES_DIR, 'salle-disparue')
    os.makedirs(stale_dir, exist_ok=True)
    stale = os.path.join(stale_dir, 'stale.png')
    for path in (stale, stale + '.meta', stale_dir + '.meta'):
        with open(path, 'wb') as f:
            f.write(b'stale')

    try:
        export_game.export_content()
        check(os.path.isfile(kept_meta), f'{kept_meta} was removed by the export')
        check(os.path.isfile(data_meta), f'{data_meta} was removed by the export')
        check(not os.path.exists(stale), 'stale picture survived a new export')
        check(not os.path.exists(stale + '.meta'), 'meta of a stale picture survived')
        check(not os.path.exists(stale_dir), 'empty folder of a removed room survived')
        check(not os.path.exists(stale_dir + '.meta'), 'meta of a removed folder survived')
    finally:
        for meta, content in saved.items():
            if content is None:
                if os.path.exists(meta):
                    os.remove(meta)
            else:
                with open(meta, 'wb') as f:
                    f.write(content)
    print('[test_export_content] ok', flush=True)


main()
