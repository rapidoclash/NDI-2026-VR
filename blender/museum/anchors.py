"""Named empties marking where the game puts things: exhibits, nodes, the slot machine.

The game export keeps them in the room files; the game finds them by name:
`item:<item-id>`, `node:<node-id>`, `slot`, and in the game build the slot machine's
moving parts: `slot:lever` (lever hinge), `slot:reel-0` to `slot:reel-2` (drum centres,
left to right). Yaw follows the museum data:
degrees, 0 = top of the plan (+Y), growing clockwise (towards +X).
"""

import math

import bpy

KINDS = ('item', 'node', 'slot')


def add(collection, kind, ident, location, yaw_deg):
    """Empty named after `kind` (and `ident`), at `location`, facing `yaw_deg`."""
    if kind not in KINDS:
        raise ValueError(f'unknown anchor kind: {kind!r}')
    name = kind if ident is None else f'{kind}:{ident}'
    obj = bpy.data.objects.new(name, None)
    if obj.name != name:
        # Blender renames a taken name (`slot.001`) and cuts names past 63 bytes: the game,
        # which finds anchors by name, would miss this one.
        got = obj.name
        bpy.data.objects.remove(obj)
        raise ValueError(f'anchor {name!r} is already taken or too long (Blender named it {got!r})')
    obj.empty_display_type = 'ARROWS'
    obj.empty_display_size = 0.3
    obj.location = tuple(location)
    obj.rotation_euler = (0.0, 0.0, -math.radians(yaw_deg))
    obj['museum_anchor'] = kind
    if ident is not None:
        obj['museum_id'] = ident
    collection.objects.link(obj)
    return obj


def yaw_of(direction):
    """Yaw (degrees) of a 2D direction (x, y)."""
    return math.degrees(math.atan2(direction[0], direction[1]))


def record(obj, room_id):
    """World position and yaw of an anchor, once its parents are in place."""
    m = obj.matrix_world
    return {
        'kind': obj['museum_anchor'],
        'id': obj.get('museum_id'),
        'room': room_id,
        'position': [round(v, 4) for v in m.translation],
        'yaw': round(-math.degrees(m.to_euler().z), 2),
    }
