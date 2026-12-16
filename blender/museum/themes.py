"""Visual identity of each room.

The shared architecture (stone vault, pilasters, plinths) is the same
everywhere. A theme only changes the floor, the stone tint, the light and adds
a signature decor, so each room is recognisable at a glance:

- historique: oak parquet, brass timeline on the floor, archive shelves
- energie:    anthracite floor veined with gold, glowing fusion ring, copper fins
- ia:         black lacquered floor with a violet grid, white panels,
              a constellation of "neurons" under the vault
- espace:     starry night vault, suspended planet, orbits engraved in the floor
- sport:      red running track with lanes, podium, stadium light
- ville:      pale sand stone, mashrabiya screens, olive trees and a balcony
              opening on a desert city skyline (Lusail)

Themes are keyed by room id. A room without a theme keeps the plain museum
look, so adding a room in the data never breaks the build.
"""

import math
import random

import bmesh
import bpy
from mathutils import Matrix, Vector

from . import anchors as A
from . import materials as M
from .builder import MeshBuilder, cylinder_mesh


# --------------------------------------------------------------------- helpers

def torus(mb, center, major, minor, tilt=0.0, seg=96, ring=16):
    bm = mb.bm
    rot = Matrix.Rotation(tilt, 3, 'X')
    c = Vector(center)
    grid = []
    for i in range(seg):
        a = 2 * math.pi * i / seg
        row = []
        for j in range(ring):
            b = 2 * math.pi * j / ring
            p = Vector(((major + minor * math.cos(b)) * math.cos(a),
                        (major + minor * math.cos(b)) * math.sin(a),
                        minor * math.sin(b)))
            row.append(bm.verts.new(c + rot @ p))
        grid.append(row)
    for i in range(seg):
        for j in range(ring):
            f = bm.faces.new((grid[i][j], grid[(i + 1) % seg][j],
                              grid[(i + 1) % seg][(j + 1) % ring], grid[i][(j + 1) % ring]))
            f.smooth = True


def flat_ring(mb, cx, cy, a, b, width, z=0.003, seg=128):
    """Elliptical line on the floor."""
    for i in range(seg):
        t0, t1 = 2 * math.pi * i / seg, 2 * math.pi * (i + 1) / seg
        pts = [(cx + (a - width / 2) * math.cos(t0), cy + (b - width / 2) * math.sin(t0)),
               (cx + (a + width / 2) * math.cos(t0), cy + (b + width / 2) * math.sin(t0)),
               (cx + (a + width / 2) * math.cos(t1), cy + (b + width / 2) * math.sin(t1)),
               (cx + (a - width / 2) * math.cos(t1), cy + (b - width / 2) * math.sin(t1))]
        mb.prism(pts, lambda x, y, t: (x, y, t), 0.0, z)


def floor_text(rb, text, x, y, size, mat, angle=0.0, z=0.003):
    curve = bpy.data.curves.new(f'sol_{text}', 'FONT')
    curve.body = text
    curve.align_x = 'CENTER'
    curve.align_y = 'CENTER'
    curve.size = size
    curve.extrude = 0.0015
    from .rooms import _font
    font = _font()
    if font:
        curve.font = font
    obj = bpy.data.objects.new(curve.name, curve)
    obj.data.materials.append(mat)
    obj.location = (x, y, z)
    obj.rotation_euler = (0, 0, angle)
    rb.col.objects.link(obj)


def point_light(rb, name, pos, energy, color, radius=0.3):
    light = bpy.data.lights.new(name, 'POINT')
    light.energy = energy
    light.color = color
    light.shadow_soft_size = radius
    obj = bpy.data.objects.new(name, light)
    obj.location = pos
    rb.col.objects.link(obj)


def bays(rb, wall, margin=0.35):
    """Free spans between pilasters on a wall (u0, u1)."""
    f = rb.r.walls[wall]
    cuts = sorted(rb.pilasters[wall])
    bounds = [0.0] + cuts + [f.length]
    spans = []
    for a, b in zip(bounds, bounds[1:]):
        lo, hi = a + (0.47 + margin if a > 0 else margin), b - (0.47 + margin if b < f.length else margin)
        for d in rb.wall_doors[wall]:
            dl, dh = d.u - d.width / 2 - 0.45, d.u + d.width / 2 + 0.45
            if dl < hi and lo < dh:
                if dl - lo > hi - dh:
                    hi = dl
                else:
                    lo = dh
        for (w, u, wd, _, _) in rb.openings:
            if w == wall:
                dl, dh = u - wd / 2 - 0.45, u + wd / 2 + 0.45
                if dl < hi and lo < dh:
                    if dl - lo > hi - dh:
                        hi = dl
                    else:
                        lo = dh
        if hi - lo > 1.2:
            spans.append((lo, hi))
    return spans


def olive_tree(rb, p, rng):
    """Olive tree in a stone planter, standing at floor point p."""
    planters = rb.mb(rb.mat('dressed'))
    soil, bark, leaves = rb.mb(rb.t['soil']), rb.mb(rb.t['bark']), rb.mb(rb.t['leaves'])
    planters.box(p.x - 0.55, p.x + 0.55, p.y - 0.55, p.y + 0.55, 0, 0.55)
    soil.box(p.x - 0.48, p.x + 0.48, p.y - 0.48, p.y + 0.48, 0.5, 0.53)
    trunk_top = Vector((p.x + rng.uniform(-0.15, 0.15), p.y + rng.uniform(-0.15, 0.15), 1.9))
    base = Vector((p.x, p.y, 0.5))
    cylinder_mesh(bark, 0.07, (base + trunk_top) / 2, trunk_top - base, (trunk_top - base).length, 10)
    for _ in range(3):
        tip = trunk_top + Vector((rng.uniform(-0.5, 0.5), rng.uniform(-0.5, 0.5), rng.uniform(0.3, 0.6)))
        cylinder_mesh(bark, 0.035, (trunk_top + tip) / 2, tip - trunk_top, (tip - trunk_top).length, 8)
    for _ in range(60):
        c = trunk_top + Vector((rng.gauss(0, 0.45), rng.gauss(0, 0.45), rng.uniform(0.1, 1.0)))
        leaves.sphere(c, rng.uniform(0.08, 0.17), 1)


# ------------------------------------------------------------------------ hall

def _text(rb, text, size, mat, matrix, extrude=0.008, align='CENTER'):
    curve = bpy.data.curves.new(f'texte_{text[:12]}', 'FONT')
    curve.body = text
    curve.align_x = align
    curve.align_y = 'CENTER'
    curve.size = size
    curve.space_character = 1.15
    curve.extrude = extrude
    from .rooms import _font
    font = _font()
    if font:
        curve.font = font
    obj = bpy.data.objects.new(curve.name, curve)
    obj.data.materials.append(mat)
    obj.matrix_basis = matrix
    rb.col.objects.link(obj)


def _wall_matrix(f, u, v, z, spin=0.0):
    """Text standing on a wall, facing the room; spin turns it in its plane."""
    return (Matrix.Translation(f(u, v, z)) @ Matrix.Rotation(f.rotation_z(), 4, 'Z')
            @ Matrix.Rotation(math.pi / 2, 4, 'X') @ Matrix.Rotation(spin, 4, 'Z'))


# Drum envelope of the game's reels (Unity builds the drums): centre at (v, z) in the wall frame.
REEL_V, REEL_Z = 0.34, 1.35
# Recess behind each window: half width, back, front, bottom, top (the drum is 0.15 wide, radius 0.15).
RECESS = (0.085, 0.15, 0.5, 1.185, 1.515)


def _reel_box_open(f, body, chrome, recess, u, w):
    """Game build: reel box with a dark recess behind each window, chrome frame with three openings."""
    half, back, front, bottom, top = RECESS
    f.box(body, u - w, u + w, 0.0, back, 1.08, 1.62)              # back block
    f.box(body, u - w, u + w, back, front, 1.08, bottom)          # below the recesses
    f.box(body, u - w, u + w, back, front, top, 1.62)             # above
    edges = [u - w] + [x for k in (-1, 0, 1) for x in (u + k * 0.2 - half, u + k * 0.2 + half)] + [u + w]
    for a, b in zip(edges[0::2], edges[1::2]):                    # columns between the recesses
        f.box(body, a, b, back, front, bottom, top)
    lining = 0.005
    for k in (-1, 0, 1):
        c = u + k * 0.2
        f.box(recess, c - half, c + half, back, back + lining, bottom, top)
        f.box(recess, c - half, c + half, back, front, bottom, bottom + lining)
        f.box(recess, c - half, c + half, back, front, top - lining, top)
        f.box(recess, c - half, c - half + lining, back, front, bottom, top)
        f.box(recess, c + half - lining, c + half, back, front, bottom, top)
    # Chrome frame: bars above and below the windows, mullions between them
    f.box(chrome, u - w + 0.03, u + w - 0.03, 0.5, 0.52, 1.18, 1.22)
    f.box(chrome, u - w + 0.03, u + w - 0.03, 0.5, 0.52, 1.48, 1.52)
    bars = [u - w + 0.03] + [x for k in (-1, 0, 1) for x in (u + k * 0.2 - half, u + k * 0.2 + half)] + [u + w - 0.03]
    for a, b in zip(bars[0::2], bars[1::2]):
        f.box(chrome, a, b, 0.5, 0.52, 1.22, 1.48)


def _lever_objects(rb, lever, ball, pivot):
    """Game build: the lever as `slot_lever` (origin at the hinge) with its ball `slot_lever_ball`."""
    obj = lever.to_object('slot_lever', rb.t['chrome'], rb.col)
    knob = ball.to_object('slot_lever_ball', rb.t['slot_ball'], rb.col)
    for o in (obj, knob):
        o.data.transform(Matrix.Translation(-pivot))
    obj.location = pivot
    knob.parent = obj


def slot_machine(rb, f, u):
    """Slot machine standing against a wall, at u along it."""
    t = rb.t
    body, chrome = rb.mb(t['slot_body']), rb.mb(t['chrome'])
    screen, marquee = rb.mb(t['slot_screen']), rb.mb(t['slot_marquee'])
    w = 0.38   # half width
    # Cabinet: base, slanted button deck, reel box, top marquee
    f.box(body, u - w, u + w, 0.0, 0.62, 0.0, 0.95)
    deck = [(0.0, 0.95), (0.70, 0.95), (0.50, 1.08), (0.0, 1.08)]   # (v, z) slanted profile
    body.prism(deck, lambda v, z, a: f(a, v, z), u - w, u + w)
    if rb.game:
        _reel_box_open(f, body, chrome, rb.mb(t['slot_recess']), u, w)
    else:
        f.box(body, u - w, u + w, 0.0, 0.5, 1.08, 1.62)
    f.box(chrome, u - w - 0.02, u + w + 0.02, 0.0, 0.52, 1.62, 1.65)
    f.box(body, u - w - 0.03, u + w + 0.03, 0.0, 0.42, 1.65, 2.05)
    f.box(marquee, u - w + 0.03, u + w - 0.03, 0.42, 0.425, 1.70, 2.00)
    # Three reels behind a chrome frame (the game turns real drums in open windows)
    if not rb.game:
        f.box(chrome, u - w + 0.03, u + w - 0.03, 0.5, 0.52, 1.18, 1.52)
        for k in (-1, 0, 1):
            c = u + k * 0.2
            f.box(screen, c - 0.085, c + 0.085, 0.52, 0.525, 1.22, 1.48)
            _text(rb, '7', 0.22, t['slot_red'], _wall_matrix(f, c, 0.527, 1.35), 0.004)
    _text(rb, 'JACKPOT', 0.14, t['slot_seven'], _wall_matrix(f, u, 0.428, 1.85), 0.006)
    # Chasing bulbs around the marquee
    bulbs = rb.mb(t['slot_bulb'])
    for k in range(9):
        uu = u - w + 0.02 + k * (2 * w - 0.04) / 8
        bulbs.sphere(f(uu, 0.43, 2.03), 0.018, 1)
        bulbs.sphere(f(uu, 0.43, 1.67), 0.018, 1)
    # Buttons on the deck, coin tray, lever
    colors = t['slot_buttons']
    for k, mat in enumerate(colors):
        c = u - 0.24 + k * 0.16
        rb.mb(mat).box(c - 0.05, c + 0.05, 0.42, 0.55, 1.0, 1.04)
    f.box(chrome, u - 0.25, u + 0.25, 0.62, 0.70, 0.30, 0.34)
    f.box(chrome, u - 0.25, u + 0.25, 0.62, 0.64, 0.34, 0.45)
    pivot = f(u + w + 0.03, 0.3, 1.25)
    top = f(u + w + 0.09, 0.36, 1.75)
    lever, ball = (MeshBuilder(), MeshBuilder()) if rb.game else (chrome, rb.mb(t['slot_ball']))
    cylinder_mesh(lever, 0.05, pivot, (f.dir.x, f.dir.y, 0), 0.08, 16)
    cylinder_mesh(lever, 0.015, (pivot + top) / 2, top - pivot, (top - pivot).length, 10)
    ball.sphere(top, 0.045, 2)
    if rb.game:
        _lever_objects(rb, lever, ball, pivot)
    # Stool
    sp = f(u, 1.15, 0)
    cylinder_mesh(chrome, 0.025, (sp.x, sp.y, 0.33), (0, 0, 1), 0.62, 12)
    cylinder_mesh(chrome, 0.2, (sp.x, sp.y, 0.01), (0, 0, 1), 0.02, 32)
    cylinder_mesh(body, 0.19, (sp.x, sp.y, 0.68), (0, 0, 1), 0.08, 32)
    p = f(u, 0.35, 0)
    rb.plinths.append((p.x, p.y, 1.6))
    rb.obstacles.append((p.x, p.y, 1.0))
    light = bpy.data.lights.new('machine_a_sous', 'POINT')
    light.energy = 15
    light.color = (1.0, 0.6, 0.3)
    light.shadow_soft_size = 0.2
    obj = bpy.data.objects.new(light.name, light)
    obj.location = f(u, 0.75, 1.85)
    rb.col.objects.link(obj)
    front, inward = f(u, 0.75, 0), f(u, 1.75, 0) - f(u, 0.75, 0)
    yaw = A.yaw_of((inward.x, inward.y))
    rb.anchor(A.add(rb.col, 'slot', None, front, yaw))
    if rb.game:
        rb.anchor(A.add(rb.col, 'slot', 'lever', pivot, yaw))
        right = Vector((-inward.y, inward.x))     # right of a player facing the machine
        centres = sorted((f(u + k * 0.2, REEL_V, REEL_Z) for k in (-1, 0, 1)), key=lambda p: p.to_2d().dot(right))
        for k, c in enumerate(centres):
            rb.anchor(A.add(rb.col, 'slot', f'reel-{k}', c, yaw))


def hall_prepare(rb):
    f = rb.r.walls['E']
    rb.slot_u = f.length - 3.0          # between the olive tree and the first banner
    rb.reserved['E'].append((rb.slot_u - 0.6, rb.slot_u + 0.6))


def hall_decor(rb):
    r = rb.r
    S = rb.S
    h = r.walls['S'].length / 2
    rng = random.Random('hall')
    oak, white, bronze = rb.mb(rb.t['oak']), rb.mb(rb.mat('plinth')), rb.mb(rb.shared['bronze'])

    # --- Banners in the colours of the rooms, on the side of their room
    ring = sorted((x for x in rb.rooms.values() if x.kind != 'hall'), key=lambda x: x.phi % (2 * math.pi))
    east = [x for x in ring if 0 < x.phi % (2 * math.pi) < math.pi]
    west = [x for x in ring if x not in east]
    for wall, group in (('E', east), ('W', west[::-1])):
        f = r.walls[wall]
        n = len(group)
        for k, room in enumerate(group):
            # E wall runs south -> north, so the first (northern) room is last
            u = f.length * (n - k) / (n + 1) if wall == 'E' else f.length * (k + 1) / (n + 1)
            mat = rb.t['fabric'].get(room.id)
            if mat is None:
                from .builder import hex_to_linear
                mat = M.simple(f'Banniere_{room.id}', hex_to_linear(room.color), 0.85)
                rb.t['fabric'][room.id] = mat
            f.box(rb.mb(mat), u - 0.55, u + 0.55, 0.62, 0.64, 1.5, S - 0.6)
            f.box(bronze, u - 0.68, u + 0.68, 0.6, 0.66, S - 0.62, S - 0.56)
            f.box(bronze, u - 0.02, u + 0.02, 0.0, 0.64, S - 0.62, S - 0.56)
            # pointed lower edge (two small dark triangles would be overkill: a bronze weight bar)
            f.box(bronze, u - 0.56, u + 0.56, 0.6, 0.66, 1.46, 1.5)
            _text(rb, room.name.upper(), 0.3, rb.t['banner_text'],
                  _wall_matrix(f, u, 0.646, (1.5 + S - 0.6) / 2, spin=math.pi / 2), 0.002)

    # --- Gift shop along the south wall
    f = r.walls['S']
    shelf_top = 2.7
    items = rb.t['souvenirs']
    for k in range(6):
        lo = 1.2 + k * (f.length - 2.4) / 6 + 0.05
        hi = 1.2 + (k + 1) * (f.length - 2.4) / 6 - 0.05
        f.box(oak, lo, lo + 0.05, 0, 0.5, 0, shelf_top)
        f.box(oak, hi - 0.05, hi, 0, 0.5, 0, shelf_top)
        f.box(oak, lo, hi, 0, 0.02, 0, shelf_top)
        for z in (0.1, 0.65, 1.2, 1.75, 2.3):
            f.box(oak, lo + 0.05, hi - 0.05, 0, 0.5, z, z + 0.035)
            u = lo + 0.12
            while u < hi - 0.2:
                kind = rng.random()
                mat = rb.mb(rng.choice(items))
                p = f(u, 0.25, z + 0.035)
                if kind < 0.45:      # books
                    w = rng.uniform(0.03, 0.06)
                    f.box(mat, u, u + w, 0.08, 0.36, z + 0.035, z + 0.035 + rng.uniform(0.2, 0.32))
                    u += w + 0.004
                elif kind < 0.7:     # mugs
                    cylinder_mesh(mat, 0.045, (p.x, p.y, z + 0.085), (0, 0, 1), 0.1, 16)
                    u += 0.14
                elif kind < 0.85:    # small globes and planets
                    mat.sphere((p.x, p.y, z + 0.035 + 0.08), 0.08, 2)
                    u += 0.2
                else:                # boxed models
                    f.box(mat, u, u + 0.18, 0.1, 0.34, z + 0.035, z + 0.035 + 0.22)
                    u += 0.24
    _text(rb, 'BOUTIQUE', 0.42, rb.shared['bronze'], _wall_matrix(f, f.length / 2, 0.03, 3.45))

    # Display tables with souvenirs
    for x in (-3.4, 0.0, 3.4):
        y = -h + 2.6
        oak.box(x - 0.85, x + 0.85, y - 0.45, y + 0.45, 0.80, 0.85)
        white.box(x - 0.75, x + 0.75, y - 0.38, y + 0.38, 0.0, 0.80)
        for _ in range(10):
            px, py = x + rng.uniform(-0.7, 0.6), y + rng.uniform(-0.32, 0.25)
            mat = rb.mb(rng.choice(items))
            if rng.random() < 0.5:
                mat.box(px, px + 0.16, py, py + 0.22, 0.85, 0.85 + rng.uniform(0.03, 0.12))
            else:
                cylinder_mesh(mat, 0.045, (px, py, 0.9), (0, 0, 1), 0.1, 16)
        rb.plinths.append((x, y, 0.9))
        rb.obstacles.append((x, y, 1.0))

    # Cash desk
    cx, cy = h - 1.6, -h + 3.4
    white.box(cx - 0.35, cx + 0.35, cy - 1.1, cy + 1.1, 0, 1.0)
    oak.box(cx - 0.42, cx + 0.42, cy - 1.18, cy + 1.18, 1.0, 1.05)
    rb.mb(rb.shared['metal']).box(cx - 0.1, cx + 0.1, cy + 0.4, cy + 0.65, 1.05, 1.3)
    rb.plinths.append((cx, cy, 1.05))
    rb.obstacles.append((cx, cy, 1.2))

    # --- Welcome desk (curved), west side, facing the centre
    dx, dy = -h + 2.2, 1.5
    pts_out = [(dx + 1.6 * math.cos(a), dy + 1.6 * math.sin(a))
               for a in [math.radians(t) for t in range(-60, 61, 6)]]
    pts_in = [(dx + 1.15 * math.cos(a), dy + 1.15 * math.sin(a))
              for a in [math.radians(t) for t in range(60, -61, -6)]]
    white.prism(pts_out + pts_in, lambda a, b, t: (a, b, t), 0.0, 1.05, smooth_sides=True)
    pts_out = [(dx + 1.68 * math.cos(a), dy + 1.68 * math.sin(a))
               for a in [math.radians(t) for t in range(-62, 63, 6)]]
    pts_in = [(dx + 1.07 * math.cos(a), dy + 1.07 * math.sin(a))
              for a in [math.radians(t) for t in range(62, -63, -6)]]
    oak.prism(pts_out + pts_in, lambda a, b, t: (a, b, t), 1.05, 1.1, smooth_sides=True)
    from .builder import Frame
    front = Frame((dx + 1.62, dy + 1.0), (dx + 1.62, dy - 1.0))
    _text(rb, 'ACCUEIL', 0.17, rb.shared['bronze'], _wall_matrix(front, 1.0, 0.0, 0.72), 0.006)
    rb.plinths.append((dx + 1.0, dy, 1.1))
    rb.obstacles.append((dx + 1.0, dy, 1.8))

    # --- Benches facing the centre
    for x in (-4.0, 4.0):
        if x < 0:
            continue   # west side has the welcome desk
        oak.box(x - 0.25, x + 0.25, -1.1, 1.1, 0.42, 0.47)
        white.box(x - 0.2, x + 0.2, -1.0, -0.8, 0.0, 0.42)
        white.box(x - 0.2, x + 0.2, 0.8, 1.0, 0.0, 0.42)
        rb.obstacles.append((x, 0.0, 1.2))

    # --- Olive trees in the northern corners
    for x in (-h + 1.5, h - 1.5):
        olive_tree(rb, Vector((x, h - 1.5, 0)), rng)
        rb.obstacles.append((x, h - 1.5, 0.8))

    # --- Slot machine against the east wall
    slot_machine(rb, r.walls['E'], rb.slot_u)

    # --- Bronze ring chandelier under the oculus
    zc = S + 2.6
    torus(bronze, (0, 0, zc), 3.0, 0.05, seg=128, ring=10)
    torus(bronze, (0, 0, zc + 0.35), 2.2, 0.035, seg=96, ring=8)
    globes = rb.mb(rb.t['globe'])
    for k in range(28):
        a = 2 * math.pi * k / 28
        globes.sphere((3.0 * math.cos(a), 3.0 * math.sin(a), zc - 0.12), 0.075, 2)
    for k in range(3):
        a = 2 * math.pi * k / 3 + 0.3
        x, y = 3.0 * math.cos(a), 3.0 * math.sin(a)
        rb.mb(rb.shared['metal']).box(x - 0.005, x + 0.005, y - 0.005, y + 0.005, zc, rb.ceiling_z(x, y) + 0.05)
    point_light(rb, 'lustre', (0, 0, zc - 0.3), 700, (1.0, 0.78, 0.5), 2.0)


# ------------------------------------------------------------------ historique

def historique_decor(rb):
    r = rb.r
    cc = r.center_cross
    brass = rb.t['brass']
    mb = rb.mb(brass)
    x0, x1 = rb.x_span(cc, 0.8)
    mb.box(x0, x1, cc - 0.025, cc + 0.025, 0.0, 0.003)
    years = (2006, 2046)
    x = x0
    k = 0
    while x <= x1 + 1e-6:
        long_tick = k % 4 == 0
        h = 0.22 if long_tick else 0.1
        mb.box(x - 0.012, x + 0.012, cc - h, cc + h, 0.0, 0.003)
        x += 0.5
        k += 1
    for i, year in enumerate(range(years[0], years[1] + 1, 10)):
        xx = x0 + (x1 - x0) * (year - years[0]) / (years[1] - years[0])
        floor_text(rb, str(year), xx, cc - 0.55, 0.24, brass)

    # Archive shelves in the bays of the outer wall
    oak, card, card2 = rb.t['oak'], rb.t['card'], rb.t['card2']
    f = r.walls['outer']
    rng = random.Random('archives')
    wood, boxes = rb.mb(oak), {card: rb.mb(card), card2: rb.mb(card2)}
    for lo, hi in bays(rb, 'outer', 0.2):
        rb.reserved['outer'].append((lo, hi))
        depth, top = 0.42, 3.5
        f.box(wood, lo, lo + 0.05, 0, depth, 0, top)
        f.box(wood, hi - 0.05, hi, 0, depth, 0, top)
        f.box(wood, lo, hi, 0, 0.02, 0, top)
        f.box(wood, lo, hi, 0, depth, top - 0.05, top)
        shelves = 7
        for s in range(shelves):
            z = 0.08 + s * (top - 0.15) / shelves
            f.box(wood, lo + 0.05, hi - 0.05, 0, depth, z, z + 0.035)
            u = lo + 0.08
            while u < hi - 0.2:
                w = rng.uniform(0.07, 0.12)
                hgt = rng.uniform(0.26, 0.34)
                if rng.random() < 0.08:
                    u += w * 2   # gap
                    continue
                f.box(boxes[card if rng.random() < 0.65 else card2],
                      u, u + w - 0.006, 0.04, depth - 0.04, z + 0.035, z + 0.035 + hgt)
                u += w


# --------------------------------------------------------------------- energie

def energie_decor(rb):
    r = rb.r
    cc = r.center_cross
    glow = rb.t['glow']
    mb = rb.mb(glow)
    torus(mb, (0, cc, 6.0), 2.2, 0.07)
    torus(mb, (0, cc, 6.0), 1.55, 0.045, tilt=math.radians(18))
    point_light(rb, 'fusion', (0, cc, 6.0), 900, (1.0, 0.62, 0.25), 1.2)
    # Copper fins along the outer wall
    copper = rb.mb(rb.t['copper'])
    f = r.walls['outer']
    for lo, hi in bays(rb, 'outer', 0.15):
        u = lo + 0.1
        while u < hi - 0.05:
            f.box(copper, u, u + 0.035, 0.02, 0.16, 0.55, rb.S - 0.5)
            u += 0.2
        f.box(copper, lo, hi, 0, 0.18, 0.47, 0.55)
        f.box(copper, lo, hi, 0, 0.18, rb.S - 0.5, rb.S - 0.44)


# -------------------------------------------------------------------------- ia

def ia_decor(rb):
    r = rb.r
    cc, S = r.center_cross, rb.S
    panel, led = rb.mb(rb.t['panel']), rb.mb(rb.t['led'])
    for w in ('inner', 'outer'):
        f = r.walls[w]
        for lo, hi in bays(rb, w, 0.1):
            f.box(panel, lo, hi, 0, 0.05, 0.0, 3.4)
            f.box(led, lo + 0.05, hi - 0.05, 0.05, 0.06, 0.12, 0.15)
            f.box(led, lo + 0.05, hi - 0.05, 0.05, 0.06, 3.25, 3.28)
    # Constellation of neurons under the vault
    rng = random.Random('neurones')
    nodes = []
    tries = 0
    while len(nodes) < 220 and tries < 5000:
        tries += 1
        y = rng.uniform(cc - 3.2, cc + 3.2)
        z = rng.uniform(S + 0.6, rb.ceiling_z(0, y) - 0.5)
        x0, x1 = rb.x_span(y, 0.8)
        x = rng.uniform(x0, x1)
        if abs(y - (cc - 2.4)) < 0.25 or abs(y - (cc + 2.4)) < 0.25:
            continue   # keep clear of the light rails
        nodes.append(Vector((x, y, z)))
    dots = rb.mb(rb.t['neuron'])
    for p in nodes:
        dots.sphere(p, rng.uniform(0.025, 0.06), 1)
    lines = rb.mb(rb.t['synapse'])
    for i, p in enumerate(nodes):
        near = sorted(((q - p).length, j) for j, q in enumerate(nodes) if j != i)[:2]
        for dist, j in near:
            if j > i and dist < 1.8:
                q = nodes[j]
                cylinder_mesh(lines, 0.004, (p + q) / 2, q - p, dist, 6, smooth=False)
    point_light(rb, 'neurones', (0, cc, S + 2.2), 250, (0.7, 0.6, 1.0), 2.0)


# ---------------------------------------------------------------------- espace

def espace_decor(rb):
    r = rb.r
    cc = r.center_cross
    silver = rb.mb(rb.t['silver'])
    for a, b in ((2.2, 1.1), (3.6, 1.9), (5.2, 2.8), (6.8, 3.6)):
        flat_ring(silver, 0, cc, a, b, 0.03)
    silver.sphere((0, cc, 0.0), 0.32, 2)       # the Sun, half sunk in the floor
    planet = rb.mb(rb.t['mars'])
    planet.sphere((1.2, cc, 6.5), 0.95, 4)
    moon = rb.mb(rb.t['moon'])
    moon.sphere((-0.6, cc - 0.6, 7.0), 0.22, 3)
    metal = rb.mb(rb.shared['metal'])
    for x, y, z, rad in ((1.2, cc, 6.5, 0.95), (-0.6, cc - 0.6, 7.0, 0.22)):
        metal.box(x - 0.004, x + 0.004, y - 0.004, y + 0.004, z + rad, rb.ceiling_z(x, y) + 0.05)
    point_light(rb, 'planete', (-1.5, cc + 1.0, 5.0), 120, (1.0, 0.9, 0.8), 0.2)


# ----------------------------------------------------------------------- sport

def sport_decor(rb):
    r = rb.r
    cc = r.center_cross
    white = rb.mb(rb.t['line'])
    lane = 1.22
    lanes = 4
    y0 = cc - lane * lanes / 2
    for k in range(lanes + 1):
        y = y0 + k * lane
        x0, x1 = rb.x_span(y, 0.25)
        white.box(x0, x1, y - 0.025, y + 0.025, 0.0, 0.003)
    xs, _ = rb.x_span(y0, 0.25)
    xs = max(xs, rb.x_span(y0 + lanes * lane, 0.25)[0]) + 0.8
    white.box(xs - 0.025, xs + 0.025, y0, y0 + lanes * lane, 0.0, 0.003)
    for k in range(lanes):
        floor_text(rb, str(k + 1), xs + 0.7, y0 + (k + 0.5) * lane, 0.5, rb.t['line'],
                   angle=math.pi / 2)
    # Podium near the outer wall
    plinth = rb.mb(rb.mat('plinth'))
    gold = rb.t['gold']
    yp = cc + 3.3
    for xc in (0.0, 2.5, -2.5, 4.5, -4.5):
        if all(rb.free(xc + dx, yp, 0.5) for dx in (-1.6, 0, 1.6)):
            break
    for dx, h, label in ((0.0, 0.62, '1'), (-1.12, 0.44, '2'), (1.12, 0.30, '3')):
        x = xc + dx
        plinth.box(x - 0.55, x + 0.55, yp - 0.45, yp + 0.45, 0, h)
        curve = bpy.data.curves.new(f'podium_{label}', 'FONT')
        curve.body = label
        curve.align_x = 'CENTER'
        curve.align_y = 'CENTER'
        curve.size = 0.26
        curve.extrude = 0.01
        obj = bpy.data.objects.new(curve.name, curve)
        obj.data.materials.append(gold)
        obj.location = (x, yp - 0.46, h / 2)
        obj.rotation_euler = (math.pi / 2, 0, 0)
        rb.col.objects.link(obj)
        rb.plinths.append((x, yp, h))
    rb.obstacles.append((xc, yp, 1.8))


# ----------------------------------------------------------------------- ville

def ville_prepare(rb):
    """Balcony on Lusail: a wide opening in the outer wall near the last node."""
    r = rb.r
    f = r.walls['outer']
    fond = r.cameras[-1]
    u = f.u_of(fond.local)
    u = min(max(u, 2.4), f.length - 2.4)
    rb.openings.append(('outer', u, 3.6, 0.95, 2.4))


def ville_decor(rb):
    r = rb.r
    cc = r.center_cross
    # Mashrabiya screens with a warm glow behind, on the inner wall
    f = r.walls['inner']
    lat, glow = rb.mb(rb.t['lattice']), rb.mb(rb.t['glow'])
    for lo, hi in bays(rb, 'inner', 0.2):
        rb.reserved['inner'].append((lo, hi))
        f.box(glow, lo + 0.1, hi - 0.1, 0.0, 0.01, 0.7, 3.4)
        f.box(lat, lo + 0.05, hi - 0.05, 0.09, 0.11, 0.6, 3.5)
        wood = rb.mb(rb.t['wood'])
        f.box(wood, lo, hi, 0.0, 0.14, 0.5, 0.6)
        f.box(wood, lo, hi, 0.0, 0.14, 3.5, 3.6)
        f.box(wood, lo, lo + 0.08, 0.0, 0.14, 0.5, 3.6)
        f.box(wood, hi - 0.08, hi, 0.0, 0.14, 0.5, 3.6)

    # A glass pane closes the balcony opening (the game player must not fall out). It sits in the
    # middle of the wall, a little larger than the arched cut: the stone hides its edges.
    for (w, u, width, sill, spring) in rb.openings:
        hw = width / 2
        r.walls[w].box(rb.mb(rb.mat('glass')), u - hw - 0.1, u + hw + 0.1, -0.52, -0.48,
                       sill - 0.1, spring + hw + 0.1)

    # Olive trees in stone planters along the outer wall
    fo = r.walls['outer']
    rng = random.Random('oliviers')
    for lo, hi in bays(rb, 'outer', 0.3):
        u = (lo + hi) / 2
        p = fo(u, 1.1, 0)
        if not rb.free(p.x, p.y, 0.6):
            continue
        olive_tree(rb, p, rng)
        rb.obstacles.append((p.x, p.y, 0.8))
        rb.plinths.append((p.x, p.y, 2.0))

    # Exterior: desert, sea and the skyline, seen through the balcony
    out = r.walls['outer']
    sand, sea = rb.mb(rb.t['sand']), rb.mb(rb.t['sea'])
    sand.box(-400, 400, 21.0, 260, -12.0, -11.9)
    sea.box(-900, 900, 260, 1500, -12.0, -11.95)
    rng = random.Random('lusail')
    towers = [rb.mb(rb.t['tower_a']), rb.mb(rb.t['tower_b'])]
    for _ in range(46):
        x = rng.gauss(0, 70)
        y = rng.uniform(120, 300)
        h = rng.uniform(25, 75) + (110 if rng.random() < 0.15 else 0)
        w = rng.uniform(10, 24)
        d = rng.uniform(10, 24)
        mb = towers[rng.random() < 0.5]
        if rng.random() < 0.3:
            cylinder_mesh(mb, w / 2, (x, y, -12 + h / 2), (0, 0, 1), h, 32)
        else:
            mb.box(x - w / 2, x + w / 2, y - d / 2, y + d / 2, -12, -12 + h)
    for _ in range(80):   # low-rise districts
        x = rng.uniform(-220, 220)
        y = rng.uniform(60, 240)
        s = rng.uniform(8, 20)
        rb.mb(rb.t['sand_build']).box(x - s / 2, x + s / 2, y - s / 2, y + s / 2, -12, -12 + rng.uniform(4, 14))
    del out


# ---------------------------------------------------------------------- themes

def make_themes(shared):
    themes = {}
    tree = dict(
        soil=M.simple('Terre', (0.08, 0.06, 0.04), 0.95),
        bark=M.noisy('Ecorce', (0.25, 0.21, 0.16), (0.14, 0.11, 0.08), 20.0, 0.9, bump=0.6),
        leaves=M.noisy('Feuillage_olivier', (0.22, 0.27, 0.16), (0.36, 0.40, 0.27), 12.0, 0.7, bump=0.8),
    )
    oak = M.tile_floor('Chene', (2.0, 0.08), [(0.30, 0.17, 0.08), (0.26, 0.14, 0.06),
                                              (0.22, 0.12, 0.05)], roughness=0.5, coat=0.0)

    themes['hall'] = dict(
        light=(1.0, 0.80, 0.58), niches=False, ledge_walls=('E', 'W'), spot_energy=360,
        oak=oak, fabric={},
        banner_text=M.simple('Texte_banniere', (0.92, 0.9, 0.85), 0.6),
        globe=M.simple('Globe_lumineux', (1.0, 0.9, 0.75), 0.3, emission=(1.0, 0.8, 0.55), strength=30),
        souvenirs=[M.simple(f'Souvenir_{i}', c, 0.45) for i, c in enumerate(
            [(0.55, 0.30, 0.12), (0.35, 0.12, 0.08), (0.10, 0.20, 0.35), (0.40, 0.33, 0.55),
             (0.20, 0.32, 0.22), (0.75, 0.70, 0.62), (0.05, 0.05, 0.06), (0.65, 0.45, 0.15)])],
        slot_body=M.simple('Laque_rouge', (0.32, 0.015, 0.02), 0.22, 0.3),
        chrome=M.simple('Chrome', (0.9, 0.9, 0.9), 0.06, 1.0),
        slot_screen=M.simple('Rouleaux', (1.0, 0.97, 0.9), 0.4, emission=(1.0, 0.95, 0.85), strength=0.8),
        slot_red=M.simple('Sept_rouge', (0.8, 0.02, 0.02), 0.3, emission=(1.0, 0.03, 0.02), strength=3),
        slot_marquee=M.simple('Fronton', (0.15, 0.01, 0.01), 0.3, emission=(0.6, 0.05, 0.02), strength=1.5),
        slot_seven=M.simple('Or_sept', (1.0, 0.75, 0.2), 0.2, 1.0, emission=(1.0, 0.65, 0.15), strength=8),
        slot_bulb=M.simple('Ampoules', (1.0, 0.9, 0.6), 0.3, emission=(1.0, 0.85, 0.5), strength=25),
        slot_ball=M.simple('Boule_rouge', (0.6, 0.02, 0.02), 0.15),
        slot_recess=M.simple('Rouleaux_fond', (0.02, 0.02, 0.02), 0.8),
        slot_buttons=[M.simple(f'Bouton_{n}', c, 0.3, emission=c, strength=5) for n, c in
                      (('rouge', (1.0, 0.1, 0.05)), ('jaune', (1.0, 0.8, 0.1)),
                       ('vert', (0.2, 1.0, 0.3)), ('bleu', (0.2, 0.5, 1.0)))],
        prepare=hall_prepare, decor=hall_decor, **tree,
    )

    themes['historique'] = dict(
        light=(1.0, 0.72, 0.46), cove_accent=0.15, niches=False, ledge_walls=('inner',),
        stone=M.stone_variant('Pierre_historique', [(0.58, 0.44, 0.27), (0.46, 0.34, 0.20),
                                                    (0.30, 0.24, 0.16)], dirt=0.7),
        floor=M.tile_floor('Parquet_chene', (0.9, 0.13), [(0.36, 0.20, 0.09), (0.27, 0.14, 0.06),
                                                         (0.10, 0.06, 0.03)],
                           roughness=0.35, coat=0.3, offset=0.5),
        brass=M.simple('Laiton', (0.75, 0.52, 0.22), 0.25, 1.0),
        oak=oak,
        card=M.simple('Carton_archive', (0.55, 0.47, 0.36), 0.8),
        card2=M.simple('Carton_gris', (0.25, 0.27, 0.30), 0.7),
        decor=historique_decor,
    )
    themes['energie'] = dict(
        light=(1.0, 0.82, 0.62), cove_accent=0.25, niches=False,
        floor=M.tile_floor('Sol_anthracite_or', (1.0, 1.0), [(0.05, 0.05, 0.055), (0.035, 0.035, 0.04),
                                                             (0.9, 0.6, 0.2)],
                           roughness=0.15, coat=0.5, mortar_metal=True, dirt=0.15),
        glow=M.simple('Anneau_fusion', (1.0, 0.6, 0.2), 0.3, emission=(1.0, 0.55, 0.15), strength=25),
        copper=M.simple('Cuivre', (0.75, 0.38, 0.22), 0.28, 1.0),
        decor=energie_decor,
    )
    themes['ia'] = dict(
        light=(0.92, 0.92, 1.0), cove_light=(0.9, 0.9, 1.0), cove_accent=0.55, niches=False,
        ledges=False, spot_energy=260,
        floor=M.tile_floor('Sol_noir_trame', (0.8, 0.8), [(0.012, 0.012, 0.016), (0.018, 0.018, 0.022),
                                                          (0.35, 0.25, 0.9)],
                           roughness=0.08, coat=0.7, mortar_metal=True, dirt=0.1),
        panel=M.simple('Panneau_blanc', (0.82, 0.82, 0.84), 0.35),
        led=M.simple('LED_violet', (0.5, 0.4, 1.0), 0.3, emission=(0.55, 0.42, 1.0), strength=12),
        neuron=M.simple('Neurone', (0.9, 0.85, 1.0), 0.3, emission=(0.8, 0.7, 1.0), strength=25),
        synapse=M.simple('Synapse', (0.6, 0.5, 1.0), 0.3, emission=(0.55, 0.45, 1.0), strength=6),
        decor=ia_decor,
    )
    themes['espace'] = dict(
        light=(0.86, 0.9, 1.0), cove_light=(0.75, 0.85, 1.0), cove_accent=0.4, cove_energy=3.5,
        spot_energy=240,
        stone=M.stone_variant('Pierre_espace', [(0.42, 0.42, 0.43), (0.34, 0.34, 0.36),
                                                (0.22, 0.22, 0.24)], dirt=0.4),
        dressed=M.dressed_variant('Pierre_taillee_espace', (0.52, 0.53, 0.56)),
        vault=M.starry_vault('Voute_etoilee'),
        floor=M.tile_floor('Sol_bleu_nuit', (1.2, 1.2), [(0.03, 0.045, 0.08), (0.04, 0.055, 0.095),
                                                         (0.55, 0.6, 0.65)],
                           roughness=0.18, coat=0.5, mortar_metal=True, dirt=0.15),
        silver=M.simple('Argent', (0.85, 0.87, 0.9), 0.15, 1.0),
        mars=M.noisy('Mars', (0.55, 0.18, 0.07), (0.32, 0.10, 0.05), 2.5, 0.85, bump=0.5),
        moon=M.noisy('Lune', (0.5, 0.5, 0.5), (0.3, 0.3, 0.3), 6.0, 0.9, bump=0.6),
        decor=espace_decor,
    )
    themes['sport'] = dict(
        light=(0.96, 0.97, 1.0), cove_light=(1.0, 0.96, 0.92), cove_accent=0.15, spot_energy=420,
        stone=M.stone_variant('Pierre_sport', [(0.62, 0.54, 0.40), (0.52, 0.44, 0.31),
                                               (0.36, 0.31, 0.24)], dirt=0.4),
        floor=M.noisy('Piste_tartan', (0.42, 0.08, 0.04), (0.34, 0.06, 0.03), 80.0, 0.75, bump=0.3),
        line=M.simple('Ligne_blanche', (0.85, 0.85, 0.85), 0.6),
        gold=M.simple('Or', (0.95, 0.7, 0.25), 0.2, 1.0),
        decor=sport_decor,
    )
    themes['ville'] = dict(
        light=(1.0, 0.86, 0.68), cove_accent=0.3, niches=False, ledge_walls=('outer',),
        stone=M.stone_variant('Pierre_sable', [(0.74, 0.64, 0.48), (0.66, 0.56, 0.41),
                                               (0.52, 0.46, 0.36)], dirt=0.35),
        dressed=M.dressed_variant('Pierre_taillee_sable', (0.78, 0.70, 0.55)),
        floor=M.tile_floor('Travertin', (0.8, 0.4), [(0.66, 0.58, 0.46), (0.60, 0.53, 0.42),
                                                    (0.42, 0.38, 0.30)],
                           roughness=0.25, coat=0.2, offset=0.5),
        lattice=M.lattice('Moucharabieh', (0.33, 0.20, 0.10)),
        wood=M.simple('Bois_sombre', (0.28, 0.16, 0.08), 0.5),
        glow=M.simple('Lueur_ambre', (1.0, 0.7, 0.4), 0.5, emission=(1.0, 0.62, 0.3), strength=4),
        sand=M.noisy('Sable', (0.80, 0.66, 0.45), (0.70, 0.56, 0.38), 0.05, 0.95, bump=0.1),
        sea=M.simple('Mer', (0.05, 0.25, 0.32), 0.05, 0.0),
        tower_a=M.tower_glass('Tour_verre_bleu', (0.30, 0.45, 0.55)),
        tower_b=M.tower_glass('Tour_verre_or', (0.65, 0.55, 0.40)),
        sand_build=M.simple('Batiment_sable', (0.78, 0.68, 0.52), 0.8),
        prepare=ville_prepare,
        decor=ville_decor, **tree,
    )
    return themes
