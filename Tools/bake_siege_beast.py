"""Build the Siege Beast source scene and bake the game's nearest-filtered sprite sheets."""
from pathlib import Path
from math import cos, sin, radians, tau
import random
import struct
import tempfile
import zlib

import bpy
import numpy as np
from mathutils import Vector


KEY = "corrupted_siege_beast"
DIRECTIONS, COLS, TILE, ORTHO = 16, 8, 116, 9.0
rng = random.Random(319)


def material(name, hex_color):
    values = [int(hex_color[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    matte = bpy.data.materials.new(name)
    matte.diffuse_color = (*[v ** 2.2 for v in values], 1)
    matte.roughness = 0.82
    return matte


def root(name):
    obj = bpy.data.objects.new(name, None)
    bpy.context.collection.objects.link(obj)
    return obj


def part(name, parent, mat, pos, size, *, rotation=(0, 0, 0), shape="organic"):
    if shape == "organic":
        bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=2, radius=1, location=pos)
        obj = bpy.context.object
        for vert in obj.data.vertices:
            vert.co *= rng.uniform(0.87, 1.13)
    elif shape == "plate":
        bpy.ops.mesh.primitive_cube_add(size=2, location=pos)
        obj = bpy.context.object
        bevel = obj.modifiers.new("Chipped plate bevel", "BEVEL")
        bevel.width, bevel.segments = 0.21, 1
    else:
        bpy.ops.mesh.primitive_cylinder_add(vertices=12, radius=1, depth=2, location=pos)
        obj = bpy.context.object

    obj.name, obj.parent = name, parent
    obj.scale, obj.rotation_euler = size, rotation
    obj.data.materials.append(mat)
    return obj


def tube(name, parent, mat, inside, start, end, outer, inner):
    verts, faces = [], []
    sides = 12
    for x, radius in ((start, outer), (end, outer), (end, inner), (start, inner)):
        for i in range(sides):
            a = tau * i / sides
            verts.append((x, cos(a) * radius, sin(a) * radius))
    for ring in range(4):
        for i in range(sides):
            a, b = ring * sides + i, ring * sides + (i + 1) % sides
            c, d = (a + sides) % len(verts), (b + sides) % len(verts)
            faces.append((a, b, d, c))
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.parent = parent
    mesh.materials.append(mat)
    mesh.materials.append(inside)
    for poly in mesh.polygons:
        poly.material_index = int(poly.index // sides == 2)


def build(root_dir):
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete(use_global=False)
    body, gun = root("01 · Siege Beast — chassis"), root("02 · Saddle cannon — pivot")
    bio, heavy = root("03 · Bio round"), root("04 · Heavy round")
    spore, mine, fragment = root("05 · Spore bomb"), root("06 · Armed mine"), root("07 · Death fragment")
    hide_groups = (body, gun, bio, heavy, spore, mine, fragment)

    skin = material("Petrified olive hide", "696b53")
    hide = material("Weathered grey-brown hide", "756a55")
    claw = material("Ash bone and talons", "8a8065")
    flesh = material("Coagulated infection tissue", "693a34")
    vein = material("Rust-red sinew", "8d493c")
    armor = material("Sooted iron scales", "3b4340")
    edge = material("Battered iron edge", "62635a")
    hollow = material("Muzzle and mouth cavity", "211e1a")
    core = material("Amber infection nodules", "b47d45")
    toxin = material("Oxidized bile sac", "929750")

    part("Slab thorax", body, skin, (0.42, 0, 1.28), (1.83, 1.51, 1.20))
    part("Low rear haunch", body, hide, (-1.33, 0.08, 0.86), (1.31, 1.12, 0.83))
    part("Exposed thoracic tissue", body, flesh, (-0.6, 0, 1.38), (1.35, 1.49, 0.72))
    part("Armored bowed skull", body, hide, (1.89, 0.04, 1.03), (0.97, 0.82, 0.62))
    part("Split jaw", body, hollow, (2.53, 0.01, 0.90), (0.38, 0.57, 0.18))
    part("Heavy mandible", body, flesh, (2.29, 0, 0.70), (0.68, 0.57, 0.21))
    part("Saddle mount", body, armor, (-0.35, 0, 1.78), (0.93, 0.8, 0.42), shape="plate")
    for side in (-1, 1):
        part("Forequarter muscle", body, hide, (0.98, 1.24 * side, 0.92), (0.82, 0.7, 0.87))
        part("Forearm", body, skin, (1.24, 1.48 * side, 0.59), (0.60, 0.46, 0.64))
        part("Splayed forefoot", body, armor, (1.55, 1.51 * side, 0.16), (0.66, 0.43, 0.23))
        part("Rear leg", body, flesh, (-1.4, 1.05 * side, 0.54), (0.75, 0.60, 0.58))
        part("Snap joint", body, hide, (-1.64, 1.29 * side, 0.26), (0.58, 0.42, 0.29))
        part("Scabbed shoulder plating", body, armor, (0.77, 1.03 * side, 1.52),
             (0.80, 0.60, 0.36), rotation=(side * 0.48, -0.14, side * 0.19), shape="plate")
        part("Brow shield", body, armor, (2.18, 0.47 * side, 1.35), (0.47, 0.30, 0.18))
        part("Sunken eye", body, core, (2.40, 0.57 * side, 1.15), (0.15, 0.11, 0.11))
        for i in range(3):
            part("Rib ridge", body, vein, (-0.20 - i * 0.42, side * (1.42 - i * 0.05), 0.96 + i * 0.17),
                 (0.18, 0.17, 0.45 - i * 0.05), rotation=(0.3 * side, -0.4, 0))
            part("Foreclaw", body, claw, (2.04, side * 1.51 + (i - 1) * 0.21, 0.14), (0.21, 0.10, 0.12))
            part("Broken fang", body, claw, (2.65 - i * 0.18, side * (0.26 + i * 0.12), 0.88),
                 (0.11, 0.11, 0.15 - i * 0.02))
        for i in range(7):
            part("Subdermal growth", body, vein if i % 3 else hide,
                 (rng.uniform(-2.1, 0.25), side * rng.uniform(1.05, 1.47), rng.uniform(0.71, 1.59)),
                 tuple(rng.uniform(0.09, 0.26) for _ in range(3)))

    part("Infected breech", gun, flesh, (-0.47, 0, 0.20), (1.07, 0.87, 0.67))
    part("Receiver plate", gun, armor, (-0.55, 0, 0.53), (0.96, 0.64, 0.30), shape="plate")
    tube("Hollow bore", gun, armor, hollow, 0.08, 2.48, 0.48, 0.30)
    tube("Collar", gun, edge, hollow, 0.60, 0.85, 0.57, 0.30)
    tube("Scorched muzzle brake", gun, edge, hollow, 2.26, 2.78, 0.59, 0.34)
    tube("Muzzle lip", gun, armor, hollow, 2.68, 2.83, 0.62, 0.33)
    for side in (-1, 1):
        for i in range(4):
            part("Breech pressure sac", gun, core if i in (1, 2) else vein,
                 (-1.08 + i * 0.37, 0.65 * side, 0.26 + i * 0.04), (0.19, 0.20, 0.25))
        part("Barrel tendon", gun, flesh, (0.70, 0.42 * side, -0.28), (0.99, 0.16, 0.18))
    for i in range(3):
        part("Barrel baffle", gun, edge, (1.07 + i * 0.36, 0, 0.43), (0.14, 0.40, 0.11), shape="plate")

    part("Bile projectile", bio, toxin, (0.05, 0, 0), (0.51, 0.29, 0.30))
    part("Coagulated trail", bio, skin, (-0.38, 0, 0), (0.36, 0.18, 0.16))
    part("Heavy shell casing", heavy, armor, (0, 0, 0), (0.61, 0.28, 0.28),
         rotation=(0, tau / 4, 0), shape="cylinder")
    part("Heavy shell payload", heavy, core, (0.40, 0, 0), (0.38, 0.26, 0.26))
    part("Spore sac", spore, skin, (0, 0, 0.03), (0.47, 0.43, 0.44))
    part("Mine crust", mine, flesh, (0, 0, 0.04), (0.77, 0.66, 0.22))
    for i in range(6):
        angle = i * tau / 6
        for parent, radius, height in ((spore, 0.32, 0.23), (mine, 0.48, 0.17)):
            part("Pressure gland", parent, toxin if i % 2 == 0 else vein,
                 (cos(angle) * radius, sin(angle) * radius, height), (0.23, 0.19, 0.19))
    part("Timed ignition node", mine, core, (0, 0, 0.18), (0.27, 0.25, 0.18))
    part("Torn shell", fragment, flesh, (0, 0, 0), (0.47, 0.31, 0.21))
    part("Embedded scale", fragment, armor, (0.09, 0.06, 0.15), (0.32, 0.16, 0.11), shape="plate")

    scene = bpy.context.scene
    camera_data = bpy.data.cameras.new("38 degree sprite projection")
    camera = bpy.data.objects.new("38 degree sprite projection", camera_data)
    bpy.context.collection.objects.link(camera)
    scene.camera = camera
    angle = radians(38)
    camera.location = (0, -sin(angle) * 20, cos(angle) * 20)
    camera.rotation_euler = (-Vector(camera.location)).to_track_quat("-Z", "Y").to_euler()
    camera_data.type, camera_data.ortho_scale = "ORTHO", ORTHO
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.render.film_transparent = True
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.resolution_percentage = 100
    scene.view_settings.view_transform = "Standard"
    shade = scene.display.shading
    shade.light, shade.color_type = "STUDIO", "MATERIAL"
    shade.studio_light = "paint.sl"
    shade.show_cavity = True
    shade.cavity_type = "BOTH"
    shade.curvature_ridge_factor, shade.curvature_valley_factor = 0.8, 1.0
    shade.show_shadows = False
    scene.display.render_aa = "OFF"

    # Store the assembled source; the bake isolates the independent turret layer.
    gun.location = (-0.35, 0, 2.00)
    for index, obj in enumerate(hide_groups[2:]):
        obj.location = (-2 + index, 4, 0)
    target = root_dir / "Assets" / "Models" / (KEY + ".blend")
    target.parent.mkdir(parents=True, exist_ok=True)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(target), compress=True)

    gun.location = (0, 0, 0)
    for obj in hide_groups[2:]:
        obj.location = (0, 0, 0)
    sprite_dir = root_dir / "Assets" / "Sprites" / "Prerendered"
    with tempfile.TemporaryDirectory() as temp_dir:
        frame_path = Path(temp_dir) / "frame.png"
        for group, suffix, size, ortho, count in (
            (body, "body_16dir", TILE, ORTHO, DIRECTIONS),
            (gun, "cannon_16dir", TILE, ORTHO, DIRECTIONS),
            (bio, "bio_round", 20, 1.9, 8),
            (heavy, "heavy_round", 24, 2.1, 8),
            (spore, "spore", 22, 2.05, 1),
            (mine, "mine", 32, 2.25, 1),
            (fragment, "fragment", 16, 1.6, 1),
        ):
            for obj in hide_groups:
                for child in obj.children:
                    child.hide_render = obj != group
            camera_data.ortho_scale = ortho
            scene.render.resolution_x = scene.render.resolution_y = size
            cols = min(COLS, count)
            sheet = np.zeros((size * ((count + cols - 1) // cols), size * cols, 4), dtype=np.uint8)
            for direction in range(count):
                group.rotation_euler.z = -direction * tau / count
                scene.render.filepath = str(frame_path)
                bpy.ops.render.render(write_still=True)
                rendered = bpy.data.images.load(str(frame_path), check_existing=False)
                data = np.empty(size * size * 4, dtype=np.float32)
                rendered.pixels.foreach_get(data)
                bpy.data.images.remove(rendered)
                frame = np.uint8(np.clip(data.reshape(size, size, 4)[::-1] * 255 + 0.5, 0, 255))
                opaque = frame[:, :, 3] >= 128
                pad = np.pad(opaque, 1)
                edge_mask = (pad[1:-1, 2:] | pad[1:-1, :-2] | pad[:-2, 1:-1] | pad[2:, 1:-1]) & ~opaque
                frame[~opaque] = (0, 0, 0, 0)
                frame[opaque, 3] = 255
                frame[edge_mask] = (33, 28, 23, 255)
                x, y = direction % cols * size, direction // cols * size
                sheet[y:y + size, x:x + size] = frame
            write_png(sprite_dir / f"{KEY}_{suffix}.png", sheet)


def write_png(path, rgba):
    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data))
    h, w, _ = rgba.shape
    rows = b"".join(b"\0" + row.tobytes() for row in rgba)
    path.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0))
                     + chunk(b"IDAT", zlib.compress(rows, 9)) + chunk(b"IEND", b""))
