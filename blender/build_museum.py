"""Build the museum in Blender and render its panoramas.

Run with Blender 4.5+ / 5.x (Cycles):

    blender -b --factory-startup --python blender/build_museum.py -- [options]

Options (after `--`):
    --render pano|preview|all|none   what to render (default: none)
    --only id1,id2                   restrict to these room ids or node ids
    --res 4096                       panorama width (height = width / 2)
    --samples 256                    Cycles samples
    --save                           also save the scene as blender/out/musee.blend

Every output goes to blender/out/ (no path is taken from the command line).

Panoramas are equirectangular 2:1 WebP named after the museum.json node id.
Image centre = top of the plan (yaw 0), yaw grows to the right.
"""

import argparse
import json
import math
import os
import sys

import bpy

HERE = os.path.dirname(os.path.abspath(__file__))
OUT_DIR = os.path.join(HERE, 'out')
BLEND_FILE = os.path.join(OUT_DIR, 'musee.blend')
sys.path.insert(0, HERE)

from museum.layout import build_layout  # noqa: E402
from museum.paths import data_file  # noqa: E402
from museum.materials import make_materials  # noqa: E402
from museum.rooms import RoomBuilder  # noqa: E402
from museum.themes import make_themes  # noqa: E402


def parse_args():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    p = argparse.ArgumentParser()
    p.add_argument('--render', default='none', choices=['pano', 'preview', 'all', 'none'])
    p.add_argument('--only', default='')
    p.add_argument('--res', type=int, default=4096)
    p.add_argument('--samples', type=int, default=256)
    p.add_argument('--save', action='store_true')
    args = p.parse_args(argv)
    return args


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    return bpy.context.scene


def setup_world(scene):
    """Soft sky, only visible through the hall oculus."""
    world = bpy.data.worlds.new('Ciel')
    world.use_nodes = True
    nodes, links = world.node_tree.nodes, world.node_tree.links
    bg = nodes.get('Background')
    sky = nodes.new('ShaderNodeTexSky')
    try:
        sky.sky_type = 'NISHITA'
    except TypeError:
        pass
    links.new(sky.outputs[0], bg.inputs['Color'])
    bg.inputs['Strength'].default_value = 0.25
    scene.world = world

    sun = bpy.data.lights.new('Soleil', 'SUN')
    sun.energy = 6.0
    sun.angle = math.radians(1.5)
    sun.color = (1.0, 0.93, 0.82)
    obj = bpy.data.objects.new('Soleil', sun)
    # Late-afternoon sun, high enough to enter the hall oculus
    from mathutils import Vector
    b, e = math.radians(320), math.radians(48)
    d = Vector((math.sin(b) * math.cos(e), math.cos(b) * math.cos(e), -math.sin(e)))
    obj.rotation_mode = 'QUATERNION'
    obj.rotation_quaternion = Vector((0, 0, -1)).rotation_difference(d)
    scene.collection.objects.link(obj)


def setup_render(scene, args):
    scene.render.engine = 'CYCLES'
    prefs = bpy.context.preferences.addons['cycles'].preferences
    for kind in ('OPTIX', 'CUDA', 'HIP', 'METAL', 'ONEAPI'):
        try:
            prefs.compute_device_type = kind
            prefs.get_devices()
            gpus = [d for d in prefs.devices if d.type == kind]
            if gpus:
                for d in prefs.devices:
                    d.use = d.type == kind
                scene.cycles.device = 'GPU'
                print(f'[museum] rendering on {kind}: {[d.name for d in gpus]}')
                break
        except (TypeError, ValueError):
            continue
    c = scene.cycles
    c.samples = args.samples
    c.use_adaptive_sampling = True
    c.adaptive_threshold = 0.02
    c.use_denoising = True
    c.max_bounces = 8
    c.diffuse_bounces = 4
    c.glossy_bounces = 4
    c.transmission_bounces = 6
    c.sample_clamp_indirect = 8.0
    c.blur_glossy = 1.0
    scene.render.film_transparent = False

    vs = scene.view_settings
    vs.view_transform = 'AgX'
    for look in ('AgX - Medium High Contrast', 'Medium High Contrast', 'AgX - Punchy', 'Punchy'):
        try:
            vs.look = look
            print(f'[museum] look: {look}')
            break
        except TypeError:
            continue
    vs.exposure = 0.9

    scene.render.image_settings.file_format = 'WEBP'
    scene.render.image_settings.quality = 88
    setup_compositor(scene)


def setup_compositor(scene):
    """Gentle bloom on the highlights, for the game-like glow."""
    try:
        tree = bpy.data.node_groups.new('Compositing', 'CompositorNodeTree')
        tree.interface.new_socket('Image', in_out='OUTPUT', socket_type='NodeSocketColor')
        scene.compositing_node_group = tree
        rl = tree.nodes.new('CompositorNodeRLayers')
        glare = tree.nodes.new('CompositorNodeGlare')
        out = tree.nodes.new('NodeGroupOutput')
        glare.inputs['Type'].default_value = 'Bloom'
        glare.inputs['Threshold'].default_value = 1.2
        glare.inputs['Strength'].default_value = 0.35
        glare.inputs['Size'].default_value = 0.6
        tree.links.new(rl.outputs['Image'], glare.inputs['Image'])
        tree.links.new(glare.outputs['Image'], out.inputs[0])
    except Exception as e:  # compositor API differs between versions
        print(f'[museum] compositor skipped: {e}')


def build(scene, game=False):
    """Build every room; `game` builds the game export's variant (slot machine with moving parts)."""
    shared = make_materials()
    shared['plinth'] = shared['white']
    from museum.materials import simple
    shared['paper'] = simple('Cartel_papier', (0.82, 0.79, 0.71), 0.6)
    shared['ink'] = simple('Cartel_encre', (0.06, 0.055, 0.05), 0.5)
    shared['ink_light'] = simple('Cartel_gris', (0.35, 0.33, 0.30), 0.5)
    themes = make_themes(shared)
    museum, rooms = build_layout()
    by_id = {r.id: r for r in rooms}
    root = bpy.data.collections.new('Musee')
    scene.collection.children.link(root)
    cams = bpy.data.collections.new('Cameras')
    scene.collection.children.link(cams)
    builders = []
    for room in rooms:
        builder = RoomBuilder(room, themes.get(room.id, {}), shared, root, by_id, museum, game)
        builder.build(cams)
        builders.append(builder)
    return rooms, builders


def door_report(rooms, path):
    """Real direction of each door seen from each node, versus the plan bearing.

    If a gap is large, set `yaw` on the link in src/data/rooms/<id>.json.
    """
    nodes = {c.node: c for r in rooms for c in r.cameras}
    doors = [(r, d) for r in rooms for d in r.doors]
    report = {}
    for r in rooms:
        for cam in r.cameras:
            for target in cam.links:
                t = nodes[target]
                plan = math.degrees(math.atan2(t.world[0] - cam.world[0], t.world[1] - cam.world[1]))
                # Door of this room (or of the target room) leading towards the target
                tr = next(x for x in rooms if any(c.node == target for c in x.cameras))
                cand = [d.world for rr, d in doors if (rr is r and d.to == tr.id) or (rr is tr and d.to == r.id)]
                if tr is r or not cand:
                    door_yaw = plan
                else:
                    dx, dy = min(cand, key=lambda p: (p[0] - cam.world[0]) ** 2 + (p[1] - cam.world[1]) ** 2)
                    door_yaw = math.degrees(math.atan2(dx - cam.world[0], dy - cam.world[1]))
                gap = (door_yaw - plan + 180) % 360 - 180
                report.setdefault(cam.node, {})[target] = {
                    'planYaw': round(plan, 1), 'doorYaw': round(door_yaw, 1), 'gap': round(gap, 1)}
    with open(path, 'w', encoding='utf-8') as f:
        json.dump(report, f, indent=2, ensure_ascii=False)
    print(f'[museum] door report: {path}')


def render(scene, rooms, args):
    os.makedirs(OUT_DIR, exist_ok=True)
    only = {s for s in args.only.split(',') if s}

    def wanted(room_id, node_id=None):
        return not only or room_id in only or (node_id and node_id in only)

    jobs = []
    if args.render in ('pano', 'all'):
        for r in rooms:
            for cam in r.cameras:
                if wanted(r.id, cam.node):
                    jobs.append((f'pano_{cam.node}', cam.node, args.res, args.res // 2))
    if args.render in ('preview', 'all'):
        for r in rooms:
            if wanted(r.id):
                w = min(1920, args.res)
                jobs.append((f'apercu_{r.id}', f'apercu_{r.id}', w, w * 9 // 16))

    for cam_name, file_id, w, h in jobs:
        scene.camera = bpy.data.objects[cam_name]
        scene.render.resolution_x, scene.render.resolution_y = w, h
        scene.render.resolution_percentage = 100
        scene.render.filepath = data_file(OUT_DIR, file_id, '.webp')
        print(f'[museum] rendering {file_id} ({w}x{h})', flush=True)
        bpy.ops.render.render(write_still=True)


def main():
    args = parse_args()
    scene = reset_scene()
    setup_world(scene)
    setup_render(scene, args)
    rooms, _ = build(scene)
    os.makedirs(OUT_DIR, exist_ok=True)
    door_report(rooms, os.path.join(OUT_DIR, 'door-yaws.json'))
    if args.save:
        bpy.ops.wm.save_as_mainfile(filepath=BLEND_FILE)
        print(f'[museum] saved {BLEND_FILE}')
    if args.render != 'none':
        render(scene, rooms, args)


if __name__ == '__main__':
    main()
