"""Builds one room: stone shell, Greek-inspired details, furniture, lights.

The room is built in its local frame (see layout.py), then every object is
parented to an empty that rotates it into place. Cameras are created in world
coordinates, exactly on the nodes of the museum data.
"""

import math
import os

import bpy
from mathutils import Vector

from .builder import (Frame, MeshBuilder, clipped_barrel, cylinder_mesh,
                      fluted_profile, hex_to_linear, line_intersection)
from .layout import EYE, HALF_WALL
from . import anchors as A
from . import materials as M

PIL_W = 0.66
PIL_D = 0.24
NICHE_W, NICHE_D, NICHE_SILL, NICHE_SPRING = 1.9, 0.34, 0.55, 2.7
VESTIBULE_H = 5.0
FONT_CANDIDATES = ['C:/Windows/Fonts/pala.ttf', 'C:/Windows/Fonts/georgia.ttf']


def _font():
    if 'museum_font' in bpy.data.fonts:
        return bpy.data.fonts['museum_font']
    for path in FONT_CANDIDATES:
        if os.path.exists(path):
            f = bpy.data.fonts.load(path)
            f.name = 'museum_font'
            return f
    return None


def _collection(name, parent):
    col = bpy.data.collections.new(name)
    parent.children.link(col)
    return col


class RoomBuilder:
    def __init__(self, room, theme, shared, parent, rooms_by_id, museum, game=False):
        self.r = room
        self.game = game                # game export: moving parts as their own objects
        self.t = theme
        self.shared = shared            # shared materials
        self.rooms = rooms_by_id
        self.museum = museum
        self.col = _collection(f'salle_{room.id}', parent)
        self.S = room.spring
        self.radius = room.radius
        self.builders = {}              # material -> MeshBuilder
        self.obstacles = []             # (x, y, radius) on the floor
        self.plinths = []               # (x, y, top_z) spot targets
        self.reserved = {w: [] for w in room.walls}   # (u0, u1) kept free by the theme
        self.openings = []              # extra wall openings (wall, u, width, sill, spring)
        self.light_color = theme.get('light', (1.0, 0.80, 0.60))
        self.anchor_objects = []        # empties found by the game (anchors.py)
        self.anchors = []               # their world position and yaw, after build()
        self.skipped = []               # items of the data with no room for a plinth

    # --------------------------------------------------------------- helpers
    def mb(self, mat):
        if mat not in self.builders:
            self.builders[mat] = MeshBuilder()
        return self.builders[mat]

    def mat(self, key):
        return self.t.get(key) or self.shared[key]

    def ray_to_wall(self, origin, direction):
        best = 1e9
        poly = self.r.interior
        n = len(poly)
        o, d = Vector(origin), Vector(direction)
        for i in range(n):
            p0, p1 = Vector(poly[i]), Vector(poly[(i + 1) % n])
            e = p1 - p0
            den = d.x * e.y - d.y * e.x
            if abs(den) < 1e-9:
                continue
            t = ((p0.x - o.x) * e.y - (p0.y - o.y) * e.x) / den
            s = ((p0.x - o.x) * d.y - (p0.y - o.y) * d.x) / den
            if t > 0 and 0 <= s <= 1:
                best = min(best, t)
        return best

    def x_span(self, y, margin=0.0):
        """Interior extent along local x at a given y."""
        poly = self.r.interior
        xs = []
        n = len(poly)
        for i in range(n):
            (x0, y0), (x1, y1) = poly[i], poly[(i + 1) % n]
            if (y0 - y) * (y1 - y) <= 0 and y0 != y1:
                xs.append(x0 + (y - y0) / (y1 - y0) * (x1 - x0))
        return min(xs) + margin, max(xs) - margin

    def ceiling_z(self, x, y):
        r, S, R = self.r, self.S, self.radius
        hs = []
        if r.vault == 'barrel-x':
            d = y - r.center_cross
            if abs(d) < R:
                hs.append(math.sqrt(R * R - d * d))
        else:
            for d in (x, y):
                if abs(d) < R:
                    hs.append(math.sqrt(R * R - d * d))
        return S + (max(hs) if hs else 0.0)

    def free(self, x, y, clear=0.9):
        for ox, oy, rad in self.obstacles:
            if math.hypot(x - ox, y - oy) < clear + rad:
                return False
        for c in self.r.cameras:
            if math.hypot(x - c.local[0], y - c.local[1]) < clear + 0.6:
                return False
        return True

    # ------------------------------------------------------------------ plan
    def plan(self):
        """Decide pilasters, niches and openings on every wall."""
        r = self.r
        self.wall_doors = {w: [d for d in r.doors if d.wall == w] for w in r.walls}
        self.pilasters, self.niches = {}, {}
        ring = r.kind != 'hall'
        if ring:
            half_in = min(abs(r.interior[0][0]), abs(r.interior[1][0]))
            sp = 3.6
            m = int((half_in - 1.4) // sp)
            self.rib_x = [k * sp for k in range(-m, m + 1)]
        else:
            self.rib_x = []
        for w, f in r.walls.items():
            blocked = [(d.u - d.width / 2 - 0.5, d.u + d.width / 2 + 0.5) for d in self.wall_doors[w]]
            blocked += [(u - wd / 2 - 0.5, u + wd / 2 + 0.5)
                        for (ww, u, wd, _, _) in self.openings if ww == w]
            pil = []
            if ring and w in ('inner', 'outer'):
                ends = [PIL_W / 2 + 0.05, f.length - PIL_W / 2 - 0.05]
                ribs = [f.u_of((x, f.p0.y)) for x in self.rib_x]
                pil = sorted(ends + ribs)
            elif not ring:
                pil = [PIL_W / 2 + 0.05, f.length - PIL_W / 2 - 0.05]
            pil = [u for u in pil if not any(a - PIL_W / 2 < u < b + PIL_W / 2 for a, b in blocked)]
            self.pilasters[w] = pil
            niches = []
            want = self.t.get('niches', True)
            hall_wall = not ring and w != getattr(r, 'vestibule_wall', None)
            if want and (hall_wall or (ring and w == 'outer')):
                if ring:
                    bounds = sorted(set([0.0] + pil + [f.length]))
                    cands = [(a + b) / 2 for a, b in zip(bounds, bounds[1:]) if b - a > NICHE_W + 1.0]
                else:
                    cands = [f.length / 2]
                taken = blocked + self.reserved[w]
                for u in cands:
                    span = (u - NICHE_W / 2 - 0.4, u + NICHE_W / 2 + 0.4)
                    if not any(span[0] < b and a < span[1] for a, b in taken):
                        niches.append(u)
            self.niches[w] = niches

    # ----------------------------------------------------------------- shell
    def shell(self):
        r, S, R = self.r, self.S, self.radius
        cutters = _collection(f'decoupes_{r.id}', self.col)
        cutters.hide_render = True
        stone = self.mat('stone')
        vault_mat = self.t.get('vault') or stone
        top = S + R + 1.0

        mass_mb = MeshBuilder()
        mass_mb.prism(r.footprint, lambda a, b, t: (a, b, t), 0.0, top)
        mass = mass_mb.to_object(f'{r.id}_maconnerie', stone, self.col, sharp_angle=1)
        if vault_mat is not stone:
            mass.data.materials.append(vault_mat)

        self.cutter_objects = []

        def cutter(name, mb, material):
            obj = mb.to_object(name, material, cutters, sharp_angle=60)
            obj.display_type = 'WIRE'
            self.cutter_objects.append(obj)
            return obj

        mb = MeshBuilder()
        mb.prism(r.interior, lambda a, b, t: (a, b, t), -0.5, S)
        cutter(f'{r.id}_volume', mb, stone)
        mb = MeshBuilder()
        if r.vault == 'barrel-x':
            clipped_barrel(mb, r.interior, 'x', r.center_cross, S, R)
        else:
            clipped_barrel(mb, r.interior, 'x', 0.0, S, R)
            clipped_barrel(mb, r.interior, 'y', 0.0, S, R)
        cutter(f'{r.id}_voute', mb, vault_mat)
        if r.kind == 'hall':
            mb = MeshBuilder()
            cylinder_mesh(mb, 1.1, (0, 0, S + R), (0, 0, 1), 4.0, 64)
            cutter(f'{r.id}_oculus', mb, stone)
            if r.vestibule:
                mb = MeshBuilder()
                mb.prism(r.vestibule, lambda a, b, t: (a, b, t), -0.5, VESTIBULE_H)
                cutter(f'{r.id}_vestibule', mb, stone)

        for d in r.doors:
            f = r.walls[d.wall]
            depth = 2 * HALF_WALL + 0.15 if d.wall == 'inner' else HALF_WALL + 0.15
            self._arched_cut(cutter, f, d.u, d.width, -0.5, d.spring, depth, f'porte_{d.to}', stone)
        for (w, u, width, sill, spring) in self.openings:
            self._arched_cut(cutter, r.walls[w], u, width, sill, spring,
                             2 * HALF_WALL + 0.15, 'baie', stone)
        for w, us in self.niches.items():
            f = r.walls[w]
            for u in us:
                mb = MeshBuilder()
                f.box(mb, u - NICHE_W / 2, u + NICHE_W / 2, -NICHE_D, 0.1, NICHE_SILL, NICHE_SPRING)
                cylinder_mesh(mb, NICHE_W / 2, f(u, (0.1 - NICHE_D) / 2, NICHE_SPRING),
                              (f.n.x, f.n.y, 0), NICHE_D + 0.1, 48)
                cutter(f'{r.id}_niche', mb, stone)

        mod = mass.modifiers.new('Creusement', 'BOOLEAN')
        mod.operation = 'DIFFERENCE'
        mod.operand_type = 'COLLECTION'
        mod.collection = cutters
        mod.solver = 'EXACT'
        mod.material_mode = 'TRANSFER'
        mod.use_self = True           # cutters overlap each other
        mod.use_hole_tolerant = True

        mb = MeshBuilder()
        mb.prism(r.footprint, lambda a, b, t: (a, b, t), -0.2, 0.0)
        mb.to_object(f'{r.id}_sol', self.mat('floor'), self.col)

    def _arched_cut(self, cutter, f, u, width, sill, spring, depth, name, mat):
        # One prism of the arch profile (u, z): the rectangle from the sill to the spring, then
        # the half circle above. A full cylinder would also cut below the sill when the sill is
        # higher than spring - width / 2 (the city balcony).
        mb = MeshBuilder()
        hw = width / 2
        arc = [(u + hw * math.cos(math.pi * i / 64), spring + hw * math.sin(math.pi * i / 64)) for i in range(65)]
        mb.prism([(u - hw, sill), (u + hw, sill)] + arc, lambda a, b, t: f(a, t, b), -depth + 0.1, 0.1)
        cutter(f'{self.r.id}_{name}', mb, mat)

    # --------------------------------------------------------------- details
    def lunette(self, w):
        r = self.r
        f = r.walls[w]
        if r.kind == 'hall':
            return f.length / 2, 1.0
        if w in ('left', 'right'):
            p = line_intersection((0, r.center_cross), (1, 0), f.p0, f.dir)
            return f.u_of(p), r.end_scale[w]
        return None

    def pilaster(self, f, u):
        S, mb = self.S, self.mb(self.mat('dressed'))
        f.box(mb, u - 0.45, u + 0.45, 0, PIL_D + 0.12, 0.0, 0.22)
        f.box(mb, u - 0.40, u + 0.40, 0, PIL_D + 0.07, 0.22, 0.32)
        prof = fluted_profile(PIL_W, PIL_D, 5, 0.045)
        mb.prism(prof, lambda a, b, t: f(u + a, b, t), 0.32, S - 0.42)
        f.box(mb, u - 0.38, u + 0.38, 0, PIL_D + 0.06, S - 0.42, S - 0.30)
        f.box(mb, u - 0.47, u + 0.47, 0, PIL_D + 0.14, S - 0.30, S)

    def cornice(self, f):
        S, mb = self.S, self.mb(self.mat('dressed'))
        L = f.length
        f.box(mb, 0, L, 0, 0.14, S - 0.28, S - 0.04)
        f.box(mb, 0, L, 0, 0.19, S - 0.04, S + 0.04)
        u = 0.1
        while u < L - 0.1:
            f.box(mb, u, u + 0.08, 0, 0.09, S - 0.40, S - 0.28)
            u += 0.17

    def door_surround(self, f, u, width, spring, sill=0.0):
        mb, hw = self.mb(self.mat('dressed')), width / 2
        f.box(mb, u - hw - 0.28, u - hw, 0, 0.07, sill, spring)
        f.box(mb, u + hw, u + hw + 0.28, 0, 0.07, sill, spring)
        f.arch(mb, u, spring, hw, hw + 0.28, 0, 0.07)
        f.box(mb, u - 0.17, u + 0.17, 0, 0.12, spring + hw - 0.06, spring + hw + 0.36)

    def ledges(self, w, f):
        r = self.r
        if not self.t.get('ledges', True):
            return
        if r.kind != 'hall' and w not in ('inner', 'outer'):
            return
        if r.kind == 'hall' and w == getattr(r, 'vestibule_wall', None):
            return
        if w not in self.t.get('ledge_walls', (w,)):
            return
        blocked = [(u - 0.55, u + 0.55) for u in self.pilasters[w]]
        blocked += [(d.u - d.width / 2 - 0.5, d.u + d.width / 2 + 0.5) for d in self.wall_doors[w]]
        blocked += [(u - NICHE_W / 2 - 0.35, u + NICHE_W / 2 + 0.35) for u in self.niches[w]]
        blocked += [(u - wd / 2 - 0.5, u + wd / 2 + 0.5)
                    for (ww, u, wd, _, _) in self.openings if ww == w]
        blocked += self.reserved[w]
        blocked.sort()
        segs, cur = [], 0.0
        for lo, hi in blocked:
            if lo > cur:
                segs.append((cur, lo))
            cur = max(cur, hi)
        if cur < f.length:
            segs.append((cur, f.length))
        dressed, grille = self.mb(self.mat('dressed')), self.mb(self.shared['grille'])
        for lo, hi in segs:
            if hi - lo < 1.2:
                continue
            f.box(dressed, lo, hi, 0, 0.48, 0, 0.40)
            f.box(dressed, lo - 0.02, hi + 0.02, 0, 0.55, 0.40, 0.47)
            n = max(1, int((hi - lo) / 2.6))
            for k in range(n):
                c = lo + (hi - lo) * (k + 0.5) / n
                f.box(grille, c - 0.5, c + 0.5, 0.47, 0.485, 0.10, 0.28)

    def transverse_ribs(self):
        r, S, R = self.r, self.S, self.radius
        if r.vault != 'barrel-x':
            return
        mb = self.mb(self.mat('dressed'))
        segs = 64
        outer = [(r.center_cross + (R + 0.02) * math.cos(math.pi * i / segs),
                  S + (R + 0.02) * math.sin(math.pi * i / segs)) for i in range(segs + 1)]
        inner = [(r.center_cross + (R - 0.30) * math.cos(math.pi * i / segs),
                  S + (R - 0.30) * math.sin(math.pi * i / segs)) for i in range(segs, -1, -1)]
        for x in self.rib_x:
            mb.prism(outer + inner, lambda a, b, t, x=x: Vector((x + t, a, b)), -0.32, 0.32,
                     smooth_sides=True)

    def inscription(self, f, text, u, z, size, depth=0.012, v=0.02, mat=None):
        curve = bpy.data.curves.new(f'inscription_{text[:12]}', 'FONT')
        curve.body = text
        curve.align_x = 'CENTER'
        curve.align_y = 'CENTER'
        curve.size = size
        curve.space_character = 1.22
        curve.extrude = depth
        font = _font()
        if font:
            curve.font = font
        obj = bpy.data.objects.new(curve.name, curve)
        obj.data.materials.append(mat or self.shared['bronze'])
        obj.location = f(u, v + depth, z)
        obj.rotation_euler = (math.pi / 2, 0, f.rotation_z())
        self.col.objects.link(obj)
        return obj

    def details(self):
        r, S = self.r, self.S
        dressed = self.mb(self.mat('dressed'))
        for w, f in r.walls.items():
            for u in self.pilasters[w]:
                self.pilaster(f, u)
            self.cornice(f)
            self.ledges(w, f)
            lun = self.lunette(w)
            if lun:
                uc, sx = lun
                f.arch(dressed, uc, S, self.radius - 0.26, self.radius + 0.02, 0, 0.16, 64, sx=sx)
            for u in self.niches[w]:
                hw = NICHE_W / 2
                f.box(dressed, u - hw - 0.22, u + hw + 0.22, 0, 0.1, 0, NICHE_SILL)
                f.box(dressed, u - hw - 0.26, u + hw + 0.26, 0, 0.14, NICHE_SILL - 0.06, NICHE_SILL)
                f.box(dressed, u - hw - 0.22, u - hw, 0, 0.06, NICHE_SILL, NICHE_SPRING)
                f.box(dressed, u + hw, u + hw + 0.22, 0, 0.06, NICHE_SILL, NICHE_SPRING)
                f.arch(dressed, u, NICHE_SPRING, hw, hw + 0.22, 0, 0.06)
        self.transverse_ribs()

        for d in r.doors:
            f = r.walls[d.wall]
            self.door_surround(f, d.u, d.width, d.spring)
            name = self.rooms[d.to].name.upper()
            if self.lunette(d.wall):
                self.inscription(f, name, d.u, S + 0.9, 0.5)
            else:
                self.inscription(f, name, d.u, S - 0.16, 0.16, 0.006, v=0.14)
            if d.wall == 'inner':
                # Name of this room, seen from the hall vestibule.
                shift = Vector((0, -2 * HALF_WALL))
                back = Frame(f.p1 + shift, f.p0 + shift)
                ub = back.length - d.u
                self.door_surround(back, ub, d.width, d.spring)
                self.inscription(back, r.name.upper(), ub, d.spring + d.width / 2 + 0.62, 0.26)
        for (w, u, width, sill, spring) in self.openings:
            self.door_surround(r.walls[w], u, width, spring, sill)

        if r.kind == 'hall':
            self.hall_details()

    def hall_details(self):
        r, S = self.r, self.S
        meta = self.museum['meta']
        vw = getattr(r, 'vestibule_wall', 'N')
        f = r.walls[vw]
        self.inscription(f, meta['title'].upper(), f.length / 2, S + 0.75, 0.25)
        self.inscription(f, meta.get('subtitle', ''), f.length / 2, S + 1.35, 0.30)
        opposite = {'N': 'S', 'S': 'N', 'E': 'W', 'W': 'E'}[vw]
        fo = r.walls[opposite]
        self.inscription(fo, r.tagline.upper(), fo.length / 2, S + 0.9, 0.28)
        half = getattr(r, 'vestibule_half', 3.5)
        u0, u1 = f.length / 2 - half, f.length / 2 + half
        dressed = self.mb(self.mat('dressed'))
        f.box(dressed, u0 - 0.3, u1 + 0.3, 0, 0.08, VESTIBULE_H, VESTIBULE_H + 0.45)
        f.box(dressed, u0 - 0.3, u0, 0, 0.08, 0, VESTIBULE_H)
        f.box(dressed, u1, u1 + 0.3, 0, 0.08, 0, VESTIBULE_H)
        self.meander()
        light = bpy.data.lights.new('vestibule', 'AREA')
        light.shape = 'DISK'
        light.size = 1.6
        light.energy = 260
        light.color = self.light_color
        obj = bpy.data.objects.new('vestibule', light)
        vx = sum(p[0] for p in r.vestibule) / len(r.vestibule)
        vy = sum(p[1] for p in r.vestibule) / len(r.vestibule)
        obj.location = (vx, vy, VESTIBULE_H - 0.05)
        self.col.objects.link(obj)

    def meander(self):
        """Greek key (meander) inlay band around the hall floor medallion."""
        inlay = self.mb(self.shared['inlay'])
        unit = 0.08
        key = [(0, 0), (0, 4), (4, 4), (4, 1), (2, 1), (2, 2), (3, 2), (3, 3), (1, 3), (1, 0), (6, 0)]
        periods = 13
        half = periods * 6 * unit / 2
        lw = 0.032
        z0, z1 = 0.0, 0.002

        def band(mapper):
            for p in range(periods):
                pts = [mapper(p * 6 + x, y) for x, y in key]
                for (x0, y0), (x1, y1) in zip(pts, pts[1:]):
                    inlay.box(min(x0, x1) - lw / 2, max(x0, x1) + lw / 2,
                              min(y0, y1) - lw / 2, max(y0, y1) + lw / 2, z0, z1)
            a0, b0 = mapper(0, 5.2)
            a1, b1 = mapper(periods * 6, 5.2)
            inlay.box(min(a0, a1) - lw / 2, max(a0, a1) + lw / 2,
                      min(b0, b1) - lw / 2, max(b0, b1) + lw / 2, z0, z1)

        inner = half - 5.2 * unit
        band(lambda s, t: (-half + s * unit, -inner - t * unit))
        band(lambda s, t: (half - s * unit, inner + t * unit))
        band(lambda s, t: (inner + t * unit, -half + s * unit))
        band(lambda s, t: (-inner - t * unit, half - s * unit))
        segs = 96
        for rad in (1.4, 1.48):
            for i in range(segs):
                a0 = 2 * math.pi * i / segs
                a1 = 2 * math.pi * (i + 1) / segs
                pts = [((rad - lw / 2) * math.cos(a0), (rad - lw / 2) * math.sin(a0)),
                       ((rad + lw / 2) * math.cos(a0), (rad + lw / 2) * math.sin(a0)),
                       ((rad + lw / 2) * math.cos(a1), (rad + lw / 2) * math.sin(a1)),
                       ((rad - lw / 2) * math.cos(a1), (rad - lw / 2) * math.sin(a1))]
                inlay.prism(pts, lambda a, b, t: (a, b, t), z0, z1)

    # -------------------------------------------------------------- furniture
    def plinth(self, x, y, size=0.62, height=1.1, facing=None):
        """White plinth; with `facing`, a slanted reading desk with a label on top."""
        white = self.mb(self.mat('plinth'))
        white.box(x - size / 2, x + size / 2, y - size / 2, y + size / 2, 0, height)
        top = height
        if facing is not None:
            top = self.label_desk(x, y, height, facing)
        self.plinths.append((x, y, top))
        self.obstacles.append((x, y, size * 0.7))

    def label_desk(self, x, y, h, facing):
        """Slanted desk carrying a museum label filled with fake text.

        The text is made of blocks (title bar, lines of "words", a thumbnail):
        it reads as text from afar but contains no real letters.
        """
        fwd = Vector((facing[0], facing[1], 0)).normalized()   # towards the visitor
        side = Vector((-fwd.y, fwd.x, 0))
        base = Vector((x, y, h))
        depth, half_w, tilt = 0.30, 0.23, math.radians(32)
        rise = depth * math.tan(tilt)
        # Wedge: front edge low (towards the visitor), back edge high
        prof = [(depth / 2, 0.0), (depth / 2, 0.03), (-depth / 2, 0.03 + rise), (-depth / 2, 0.0)]
        self.mb(self.mat('plinth')).prism(
            prof, lambda d, z, a: base + fwd * d + side * a + Vector((0, 0, z)), -half_w, half_w)
        # Frame of the sloped face: origin at the front edge, t goes up the slope
        origin = base + fwd * (depth / 2) + Vector((0, 0, 0.03))
        up = (-fwd * depth + Vector((0, 0, rise))).normalized()
        normal = side.cross(up)
        if normal.z < 0:
            normal = -normal
        length = math.hypot(depth, rise)

        def quad(mb, s0, s1, t0, t1, lift):
            mb.prism([(s0, t0), (s1, t0), (s1, t1), (s0, t1)],
                     lambda s, t, k: origin + side * s + up * t + normal * k, lift, lift + 0.0015)

        paper, ink = self.mb(self.shared['paper']), self.mb(self.shared['ink'])
        margin = 0.025
        quad(paper, -half_w + margin, half_w - margin, margin, length - margin, 0.0)
        rng = self._label_rng()
        left, right = -half_w + 0.05, half_w - 0.05
        t = length - 0.06
        quad(ink, left, left + rng.uniform(0.18, 0.3), t - 0.022, t, 0.0015)          # title
        t -= 0.04
        quad(self.mb(self.shared['ink_light']), left, left + rng.uniform(0.1, 0.16), t - 0.012, t, 0.0015)
        t -= 0.03
        thumb = rng.random() < 0.6
        if thumb:
            quad(self.mb(self.shared['ink_light']), right - 0.1, right, t - 0.11, t, 0.0015)
        while t > 0.05:
            end = right - (0.12 if thumb and t > length - 0.25 else 0.0)
            s = left
            while s < end - 0.03:
                w = rng.uniform(0.015, 0.06)
                quad(ink, s, min(s + w, end), t - 0.008, t, 0.0015)
                s += w + 0.012
            t -= 0.018
            if rng.random() < 0.15:
                t -= 0.014    # paragraph break
        return h + 0.03 + rise

    def _label_rng(self):
        import random
        self._labels = getattr(self, '_labels', 0) + 1
        return random.Random(f'{self.r.id}-{self._labels}')

    def marker_plinths(self):
        """A plinth in the direction of every exhibit marker of the data."""
        for cam in self.r.cameras:
            for item, yaw, pitch in cam.markers:
                d = self.r.dir_to_local(yaw)
                wall = self.ray_to_wall(cam.local, d)
                dist = min(2.6, wall - 1.1)
                if dist < 1.2:
                    self.skipped.append(item)
                    print(f'[museum] item {item}: no room for a plinth')
                    continue
                x, y = cam.local[0] + d[0] * dist, cam.local[1] + d[1] * dist
                height = max(0.8, min(1.2, EYE + math.tan(math.radians(pitch)) * dist - 0.45))
                self.plinth(x, y, 0.62, height, facing=(-d[0], -d[1]))
                top = self.plinths[-1][2]
                self.anchor(A.add(self.col, 'item', item, (x, y, top), A.yaw_of((-d[0], -d[1]))))

    def anchor(self, obj):
        self.anchor_objects.append(obj)
        return obj

    # ----------------------------------------------------------------- lights
    def track_lights(self):
        r, S = self.r, self.S
        metal = self.mb(self.shared['metal'])
        if r.kind == 'hall':
            h = r.walls['S'].length / 2
            rails = [((-h + 1.5, y), (h - 1.5, y)) for y in (-h + 2.6, h - 2.6)]
            z = S + 1.4
        else:
            rails = []
            for off in (-2.4, 2.4):
                y = r.center_cross + off
                x0, x1 = self.x_span(y, 0.9)
                rails.append(((x0, y), (x1, y)))
            z = S + 1.7
        for (x0, y), (x1, _) in rails:
            metal.box(x0, x1, y - 0.03, y + 0.03, z - 0.03, z + 0.03)
            n = max(2, int((x1 - x0) / 3))
            for k in range(n + 1):
                x = x0 + (x1 - x0) * k / n
                metal.box(x - 0.006, x + 0.006, y - 0.006, y + 0.006, z, self.ceiling_z(x, y) + 0.05)
            n = max(2, int((x1 - x0) / 2.2))
            for k in range(n + 1):
                x = x0 + (x1 - x0) * k / n
                self.spot(Vector((x, y, z - 0.12)))

    def spot(self, pos):
        target, best = None, 4.5
        aimed = getattr(self, '_aimed', set())
        for px, py, top in self.plinths:
            dd = math.hypot(px - pos.x, py - pos.y)
            if dd < best and (px, py) not in aimed:
                best, target = dd, Vector((px, py, top + 0.2))
        if target is None:
            mid = 0.0 if self.r.kind == 'hall' else self.r.center_cross
            side = 1 if pos.y > mid else -1
            target = Vector((pos.x, pos.y + side * 3.0, 1.4))
        else:
            aimed.add((target.x, target.y))
            self._aimed = aimed
        direction = (target - pos).normalized()
        light = bpy.data.lights.new(f'spot_{self.r.id}', 'SPOT')
        light.energy = self.t.get('spot_energy', 300)
        light.color = self.light_color
        light.spot_size = math.radians(38)
        light.spot_blend = 0.4
        light.shadow_soft_size = 0.04
        obj = bpy.data.objects.new(light.name, light)
        obj.location = pos + direction * 0.13
        obj.rotation_mode = 'QUATERNION'
        obj.rotation_quaternion = Vector((0, 0, -1)).rotation_difference(direction)
        self.col.objects.link(obj)
        metal = self.mb(self.shared['metal'])
        cylinder_mesh(metal, 0.045, pos + direction * 0.02, direction, 0.16, 16)
        metal.box(pos.x - 0.01, pos.x + 0.01, pos.y - 0.01, pos.y + 0.01, pos.z, pos.z + 0.12)

    def cove_lights(self):
        r, S = self.r, self.S
        accent = hex_to_linear(r.color)
        k = self.t.get('cove_accent', 0.2)
        warm = self.t.get('cove_light', self.light_color)
        mixed = tuple((1 - k) * w + k * a / max(accent) for w, a in zip(warm, accent))
        for w, f in r.walls.items():
            light = bpy.data.lights.new(f'corniche_{r.id}_{w}', 'AREA')
            light.shape = 'RECTANGLE'
            light.size = max(0.5, f.length - 0.4)
            light.size_y = 0.08
            light.energy = self.t.get('cove_energy', 7) * f.length
            light.color = mixed
            light.spread = math.radians(140)
            obj = bpy.data.objects.new(light.name, light)
            obj.location = f(f.length / 2, 0.1, S + 0.06)
            ang = math.atan2(f.dir.y, f.dir.x)
            obj.rotation_euler = (math.pi, 0, -ang)   # pointing up, long side along the wall
            self.col.objects.link(obj)
        strip = MeshBuilder()
        for w, f in r.walls.items():
            f.box(strip, 0.2, f.length - 0.2, 0.19, 0.2, S - 0.02, S + 0.02)
        strip.to_object(f'{r.id}_lisere', M.accent_emission(f'Accent_{r.id}', accent, 3.0), self.col)

    # ---------------------------------------------------------------- cameras
    def cameras(self, scene_col):
        for cam in self.r.cameras:
            data = bpy.data.cameras.new(cam.node)
            data.type = 'PANO'
            data.panorama_type = 'EQUIRECTANGULAR'
            data.clip_start = 0.05
            obj = bpy.data.objects.new(f'pano_{cam.node}', data)
            obj.location = (cam.world[0], cam.world[1], EYE)
            # Image centre = +Y (top of the plan), yaw grows to the right (+X).
            obj.rotation_euler = (math.pi / 2, 0, 0)
            obj['node_id'] = cam.node
            scene_col.objects.link(obj)
            self.anchor(A.add(self.col, 'node', cam.node, (cam.world[0], cam.world[1], 0.0), 0.0))

    def preview_camera(self, scene_col):
        r = self.r
        if r.kind == 'hall':
            h = r.walls['S'].length / 2
            eye, target = (h - 2.0, h - 2.5, 1.7), (-h * 0.4, -h, 1.9)
        else:
            cams = r.cameras
            a, b = Vector(cams[0].local), Vector(cams[-1].local)
            d = (b - a).normalized()
            e = a - d * 1.2
            eye = r.to_world((e.x, e.y)) + (1.6,)
            t = b + d * 3.0
            target = r.to_world((t.x, t.y)) + (2.9,)
        data = bpy.data.cameras.new(f'apercu_{r.id}')
        data.lens = 16
        data.clip_start = 0.05
        obj = bpy.data.objects.new(f'apercu_{r.id}', data)
        obj.location = eye
        obj.rotation_mode = 'QUATERNION'
        obj.rotation_quaternion = (Vector(target) - Vector(eye)).to_track_quat('-Z', 'Y')
        scene_col.objects.link(obj)

    # ------------------------------------------------------------------ build
    def build(self, scene_col):
        prepare = self.t.get('prepare')
        if prepare:
            prepare(self)
        self.plan()
        self.shell()
        self.details()
        self.marker_plinths()
        decor = self.t.get('decor')
        if decor:
            decor(self)
        self.track_lights()
        self.cove_lights()
        for mat, mb in self.builders.items():
            if len(mb.bm.verts):
                mb.to_object(f'{self.r.id}_{mat.name}', mat, self.col)
            else:
                mb.bm.free()
        pivot = bpy.data.objects.new(f'repere_{self.r.id}', None)
        pivot.rotation_euler = (0, 0, -self.r.phi)
        self.col.objects.link(pivot)
        for obj in list(self.col.all_objects):
            if obj is not pivot and obj.parent is None:
                obj.parent = pivot
        # Hide the boolean cutters in the viewport (they still drive the modifier)
        for obj in self.cutter_objects:
            obj.hide_set(True)
        self.cameras(scene_col)
        self.preview_camera(scene_col)
        bpy.context.view_layer.update()
        self.anchors = [A.record(o, self.r.id) for o in self.anchor_objects]
