"""Build and bake High-bit Pixel Art roadside props (29 px/m) via Blender MCP.

Reused existing EmberConvoy .blend assets (re-baked at 2x linear precision):
  - Assets/blender/props/rusted_car_wreck.blend    -> prop_rusted_car_wreck    (152x152)
  - Assets/blender/props/highway_sign_gantry.blend -> prop_highway_sign_gantry (152x152)
  - Assets/blender/props/barricade.blend           -> prop_barricade           (128x128)

High-precision modeled wasteland roadside props (saved under Assets/blender/menu/):
  - prop_dead_tree_a, prop_dead_tree_b   (144x144)
  - prop_utility_pole                    (128x128)
  - prop_broken_sign                     (112x112)
  - prop_dry_grass_a, prop_dry_grass_b   (88x88)
  - prop_rubble_a, prop_rubble_b         (96x96)
"""

from __future__ import annotations

import json
import math
import random
from pathlib import Path

import bpy
from mathutils import Euler, Vector

import build_menu_convoy as convoy_mod
import menu_sprite_stack_baker as baker

ROOT = Path(r"d:\code\EmberConvoy")
PROPS_BLEND_DIR = ROOT / "Assets" / "blender" / "props"
MENU_BLEND_DIR = ROOT / "Assets" / "blender" / "menu"
SPRITE_DIR = ROOT / "Assets" / "Sprites" / "Menu"
PREVIEW_DIR = Path(r"C:\Users\17661\.gemini\antigravity\brain\abeb3802-3c42-42ba-a280-33227aa494ec\scratch")


def clear_scene() -> None:
    convoy_mod.clear_scene()


def create_prop_palette() -> dict[str, bpy.types.Material]:
    """Low-noise, muted industrial wasteland prop materials aligned with High-bit Pixel Art hierarchy."""
    mk = convoy_mod.make_weathered_mat
    return {
        "bark_dark": mk("Mat_DeadBarkDark", (0.092, 0.080, 0.070), (0.062, 0.055, 0.048), roughness=0.95, metallic=0.0, noise_scale=3.2),
        "bark_ash": mk("Mat_DeadBarkAsh", (0.145, 0.130, 0.114), (0.098, 0.088, 0.078), roughness=0.94, metallic=0.0, noise_scale=3.4),
        "pole_wood": mk("Mat_PoleWood", (0.125, 0.102, 0.078), (0.085, 0.070, 0.055), roughness=0.92, metallic=0.0, noise_scale=2.8),
        "concrete": mk("Mat_PropConcrete", (0.175, 0.168, 0.158), (0.122, 0.118, 0.112), roughness=0.94, metallic=0.0, noise_scale=3.2),
        "rock_dark": mk("Mat_RockDark", (0.105, 0.098, 0.090), (0.074, 0.070, 0.065), roughness=0.95, metallic=0.0, noise_scale=3.0),
        "rock_dust": mk("Mat_RockDust", (0.182, 0.158, 0.128), (0.128, 0.112, 0.092), roughness=0.94, metallic=0.0, noise_scale=3.2),
        "rust": mk("Mat_PropRust", (0.185, 0.088, 0.054), (0.122, 0.062, 0.040), roughness=0.88, metallic=0.32, noise_scale=3.2),
        "steel": mk("Mat_PropSteel", (0.078, 0.084, 0.092), (0.115, 0.120, 0.128), roughness=0.72, metallic=0.58, noise_scale=3.4),
        "steel_hi": mk("Mat_PropSteelHi", (0.185, 0.188, 0.190), (0.140, 0.142, 0.145), roughness=0.58, metallic=0.56, noise_scale=3.6),
        "insulator": mk("Mat_Insulator", (0.215, 0.238, 0.232), (0.155, 0.170, 0.166), roughness=0.36, metallic=0.10, noise_scale=4.0),
        "sign_teal": mk("Mat_SignMutedTeal", (0.088, 0.145, 0.132), (0.115, 0.125, 0.112), roughness=0.84, metallic=0.22, noise_scale=2.4),
        "sign_ochre": mk("Mat_SignMutedOchre", (0.215, 0.162, 0.088), (0.155, 0.114, 0.065), roughness=0.86, metallic=0.18, noise_scale=2.6),
        "sign_stripe": mk("Mat_SignFadedWhite", (0.285, 0.272, 0.245), (0.220, 0.208, 0.188), roughness=0.88, metallic=0.0, noise_scale=3.8),
        "grass_ochre": mk("Mat_DryGrassOchre", (0.185, 0.150, 0.092), (0.125, 0.102, 0.064), roughness=0.96, metallic=0.0, noise_scale=4.0),
        "grass_olive": mk("Mat_DryGrassOlive", (0.128, 0.128, 0.086), (0.086, 0.086, 0.060), roughness=0.96, metallic=0.0, noise_scale=4.0),
    }


def add_branch_segment(
    name: str,
    p0: Vector,
    p1: Vector,
    r0: float,
    r1: float,
    mat: bpy.types.Material,
    verts: int = 8,
) -> bpy.types.Object:
    vec = p1 - p0
    length = vec.length
    if length < 1e-4:
        length = 0.05
    mid = (p0 + p1) * 0.5
    bpy.ops.mesh.primitive_cone_add(vertices=verts, radius1=r0, radius2=r1, depth=length, location=mid)
    obj = bpy.context.active_object
    obj.name = name
    obj.rotation_euler = vec.to_track_quat("Z", "Y").to_euler()
    obj.data.materials.append(mat)
    return obj


def build_dead_tree(variant: str, seed: int) -> dict:
    """Build gnarled desiccated wasteland dead tree with twisted trunk, roots & bare branches."""
    clear_scene()
    m = create_prop_palette()
    rng = random.Random(seed)
    bark = m["bark_dark"] if variant == "a" else m["bark_ash"]
    bark_alt = m["bark_ash"] if variant == "a" else m["bark_dark"]

    for i in range(5):
        ang = i * (math.tau / 5.0) + rng.uniform(-0.28, 0.28)
        r_len = rng.uniform(0.70, 1.08)
        p0 = Vector((math.cos(ang) * 0.14, math.sin(ang) * 0.14, 0.34))
        p1 = Vector((math.cos(ang) * r_len, math.sin(ang) * r_len, 0.05))
        add_branch_segment(f"Root_{i}", p0, p1, 0.18, 0.075, bark, verts=8)

    lean_x = 0.28 if variant == "a" else -0.34
    lean_y = -0.18 if variant == "a" else 0.22
    pts = [
        Vector((0.0, 0.0, 0.0)),
        Vector((lean_x * 0.35, lean_y * 0.35, 0.85)),
        Vector((lean_x * 0.78, lean_y * 0.70, 1.65)),
        Vector((lean_x * 1.15, lean_y * 1.05, 2.38 if variant == "a" else 2.15)),
    ]
    radii = [0.34, 0.27, 0.20, 0.13]
    for i in range(len(pts) - 1):
        add_branch_segment(f"Trunk_{i}", pts[i], pts[i + 1], radii[i], radii[i + 1], bark, verts=10)

    limb_specs = (
        [
            (pts[1], Vector((1.15, 0.62, 1.85)), 0.16, 0.07),
            (pts[2], Vector((-1.28, 0.48, 2.48)), 0.15, 0.065),
            (pts[2], Vector((0.36, -1.25, 2.52)), 0.14, 0.06),
            (pts[3], Vector((1.12, -0.45, 3.02)), 0.12, 0.055),
            (pts[3], Vector((-0.58, -0.78, 3.12)), 0.11, 0.05),
            (pts[3], Vector((0.18, 1.04, 2.95)), 0.11, 0.05),
        ]
        if variant == "a"
        else [
            (pts[1], Vector((-1.18, -0.52, 1.68)), 0.17, 0.075),
            (pts[2], Vector((1.12, -0.74, 2.28)), 0.15, 0.065),
            (pts[2], Vector((-0.25, 1.18, 2.34)), 0.14, 0.06),
            (pts[3], Vector((-1.26, 0.68, 2.86)), 0.12, 0.055),
            (pts[3], Vector((0.68, 0.82, 2.88)), 0.11, 0.05),
        ]
    )

    for idx, (start, end, r0, r1) in enumerate(limb_specs):
        mid = start.lerp(end, 0.54) + Vector((rng.uniform(-0.16, 0.16), rng.uniform(-0.16, 0.16), rng.uniform(0.05, 0.18)))
        add_branch_segment(f"LimbA_{idx}", start, mid, r0, (r0 + r1) * 0.55, bark_alt, verts=8)
        add_branch_segment(f"LimbB_{idx}", mid, end, (r0 + r1) * 0.55, r1, bark_alt, verts=8)
        fork_dir = Vector((rng.uniform(-0.65, 0.65), rng.uniform(-0.65, 0.65), rng.uniform(0.32, 0.68)))
        add_branch_segment(f"Twig_{idx}", mid, mid + fork_dir, r1 * 1.05, 0.045, bark_alt, verts=6)

    name = f"prop_dead_tree_{variant}"
    bpy.ops.wm.save_as_mainfile(filepath=str(MENU_BLEND_DIR / f"{name}.blend"))
    return baker.bake_current_scene_to_stack(
        SPRITE_DIR / f"{name}_stack.png",
        frame_w=144,
        frame_h=144,
        px_per_meter=baker.PX_PER_METER,
        slice_meters=0.068,
        max_slices=58,
        desaturate=0.10,
        brightness=1.04,
        preview_path=PREVIEW_DIR / f"preview_{name}_hi.png",
        preview_angles=(0.0, 22.0),
        preview_scale=1,
    )


def build_utility_pole() -> dict:
    """Build weathered leaning wasteland highway utility pole with crossarm, braces & transformer."""
    clear_scene()
    m = create_prop_palette()
    add_box = convoy_mod.add_box
    add_cyl = convoy_mod.add_cyl

    add_cyl("PoleBase", (0.0, 0.0, 0.18), 0.34, 0.36, m["concrete"], verts=12)
    add_cyl("PoleCollar", (0.0, 0.0, 0.38), 0.24, 0.08, m["rust"], verts=12)

    lean = 0.26
    p_bot = Vector((0.0, 0.0, 0.05))
    p_top = Vector((lean, 0.06, 4.10))
    add_branch_segment("MainPole", p_bot, p_top, 0.20, 0.14, m["pole_wood"], verts=12)

    arm_z = 3.58
    arm_x = lean * (arm_z / 4.10)
    add_box("CrossArm", (arm_x, 0.06, arm_z), (1.92, 0.15, 0.16), m["pole_wood"], rot_deg=(0.0, 6.0, 4.0))
    add_box("CrossArmBoltPlate", (arm_x, 0.06, arm_z), (0.28, 0.20, 0.20), m["steel_hi"], rot_deg=(0.0, 6.0, 4.0))
    add_box("BraceL", (arm_x - 0.36, 0.06, arm_z - 0.28), (0.06, 0.06, 0.68), m["rust"], rot_deg=(0.0, 44.0, 4.0))
    add_box("BraceR", (arm_x + 0.36, 0.06, arm_z - 0.28), (0.06, 0.06, 0.68), m["rust"], rot_deg=(0.0, -44.0, 4.0))

    for ix in (-0.80, -0.34, 0.34, 0.80):
        iz = arm_z + 0.14 - ix * math.tan(math.radians(6.0))
        add_cyl(f"Insulator_{ix}", (arm_x + ix, 0.06, iz), 0.08, 0.18, m["insulator"], verts=10)
        if abs(ix) > 0.6:
            add_branch_segment(
                f"WireStub_{ix}",
                Vector((arm_x + ix, 0.06, iz + 0.04)),
                Vector((arm_x + ix + (0.14 if ix > 0 else -0.18), -0.32 if ix > 0 else 0.28, iz - 0.56)),
                0.035,
                0.03,
                m["steel"],
                verts=6,
            )

    tf_z = 2.86
    tf_x = lean * (tf_z / 4.10)
    add_cyl("Transformer", (tf_x + 0.34, -0.14, tf_z), 0.24, 0.62, m["steel"], verts=14)
    add_cyl("TransformerLid", (tf_x + 0.34, -0.14, tf_z + 0.32), 0.255, 0.05, m["steel_hi"], verts=14)
    add_box("TransMount", (tf_x + 0.18, -0.06, tf_z), (0.28, 0.12, 0.42), m["rust"])

    for rz in (1.35, 1.85, 2.35):
        rx = lean * (rz / 4.10)
        add_box(f"Rung_{rz}", (rx, 0.05, rz), (0.48, 0.06, 0.06), m["rust"])

    bpy.ops.wm.save_as_mainfile(filepath=str(MENU_BLEND_DIR / "prop_utility_pole.blend"))
    return baker.bake_current_scene_to_stack(
        SPRITE_DIR / "prop_utility_pole_stack.png",
        frame_w=128,
        frame_h=128,
        px_per_meter=baker.PX_PER_METER,
        slice_meters=0.072,
        max_slices=60,
        desaturate=0.10,
        brightness=1.06,
        preview_path=PREVIEW_DIR / "preview_utility_pole_hi.png",
        preview_angles=(0.0, 12.0),
        preview_scale=1,
    )


def build_broken_sign() -> dict:
    """Build bent weathered wasteland roadside directional sign post."""
    clear_scene()
    m = create_prop_palette()
    add_box = convoy_mod.add_box
    add_cyl = convoy_mod.add_cyl

    add_cyl("SignFoot", (0.0, 0.0, 0.14), 0.34, 0.28, m["concrete"], verts=10)
    add_box("FootChip", (0.26, -0.18, 0.08), (0.24, 0.20, 0.16), m["rock_dust"], rot_deg=(8.0, -12.0, 25.0))

    p0 = Vector((0.0, 0.0, 0.10))
    p1 = Vector((0.04, -0.02, 1.25))
    p2 = Vector((0.42, -0.22, 2.65))
    add_branch_segment("PostLower", p0, p1, 0.095, 0.09, m["rust"], verts=8)
    add_branch_segment("PostUpper", p1, p2, 0.09, 0.08, m["steel_hi"], verts=8)

    # Crooked hanging faded highway directional sign plate with clean border trim & rust corner
    add_box("SignPlateMain", (0.34, -0.24, 2.26), (1.42, 0.14, 0.78), m["sign_teal"], rot_deg=(-14.0, 18.0, -12.0), bevel=0.02)
    add_box("SignBorderTop", (0.34, -0.26, 2.62), (1.38, 0.15, 0.06), m["sign_stripe"], rot_deg=(-14.0, 18.0, -12.0))
    add_box("SignStripeTop", (0.34, -0.32, 2.40), (1.06, 0.05, 0.10), m["sign_stripe"], rot_deg=(-14.0, 18.0, -12.0))
    add_box("SignStripeBot", (0.22, -0.28, 2.12), (0.78, 0.05, 0.09), m["sign_stripe"], rot_deg=(-14.0, 18.0, -12.0))
    add_box("SignRustCorner", (0.86, -0.28, 2.02), (0.32, 0.16, 0.28), m["rust"], rot_deg=(-14.0, 18.0, -12.0))
    add_box("SubSign", (0.10, -0.14, 1.48), (0.56, 0.12, 0.56), m["sign_ochre"], rot_deg=(-8.0, 42.0, -8.0))

    bpy.ops.wm.save_as_mainfile(filepath=str(MENU_BLEND_DIR / "prop_broken_sign.blend"))
    return baker.bake_current_scene_to_stack(
        SPRITE_DIR / "prop_broken_sign_stack.png",
        frame_w=112,
        frame_h=112,
        px_per_meter=baker.PX_PER_METER,
        slice_meters=0.058,
        max_slices=54,
        desaturate=0.10,
        brightness=1.06,
        preview_path=PREVIEW_DIR / "preview_broken_sign_hi.png",
        preview_angles=(0.0, -16.0),
        preview_scale=1,
    )


def build_dry_grass(variant: str, seed: int) -> dict:
    """Build withered wasteland scrub & dry grass tuft cluster."""
    clear_scene()
    m = create_prop_palette()
    rng = random.Random(seed)

    count = 18 if variant == "a" else 15
    for i in range(count):
        ang = rng.uniform(0.0, math.tau)
        dist = rng.uniform(0.0, 0.52)
        base = Vector((math.cos(ang) * dist, math.sin(ang) * dist, 0.0))
        tilt_r = rng.uniform(0.28, 0.68)
        height = rng.uniform(0.45, 0.92 if variant == "a" else 0.76)
        tip = base + Vector((math.cos(ang + rng.uniform(-0.4, 0.4)) * tilt_r, math.sin(ang + rng.uniform(-0.4, 0.4)) * tilt_r, height))
        mat = m["grass_ochre"] if i % 3 != 0 else m["grass_olive"]
        add_branch_segment(f"Stalk_{i}", base, tip, 0.075, 0.032, mat, verts=5)

    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=1, radius=0.42, location=(0.0, 0.0, 0.08))
    mound = bpy.context.active_object
    mound.scale = (1.15, 0.95, 0.35)
    mound.data.materials.append(m["rock_dark"])

    name = f"prop_dry_grass_{variant}"
    bpy.ops.wm.save_as_mainfile(filepath=str(MENU_BLEND_DIR / f"{name}.blend"))
    return baker.bake_current_scene_to_stack(
        SPRITE_DIR / f"{name}_stack.png",
        frame_w=88,
        frame_h=88,
        px_per_meter=baker.PX_PER_METER,
        slice_meters=0.055,
        desaturate=0.12,
        brightness=1.04,
        preview_path=PREVIEW_DIR / f"preview_{name}_hi.png",
        preview_angles=(0.0, 35.0),
        preview_scale=1,
    )


def build_rubble(variant: str, seed: int) -> dict:
    """Build angular wasteland basalt rock & fractured concrete rubble cluster."""
    clear_scene()
    m = create_prop_palette()
    rng = random.Random(seed)

    specs = (
        [
            ((0.0, 0.0, 0.34), (0.68, 0.56, 0.44), "rock_dark"),
            ((0.54, 0.26, 0.22), (0.44, 0.38, 0.28), "concrete"),
            ((-0.48, -0.28, 0.20), (0.42, 0.36, 0.24), "rock_dust"),
            ((0.14, -0.54, 0.16), (0.34, 0.28, 0.20), "rock_dark"),
            ((-0.42, 0.42, 0.15), (0.28, 0.26, 0.18), "concrete"),
        ]
        if variant == "a"
        else [
            ((0.08, -0.06, 0.26), (0.76, 0.48, 0.30), "concrete"),
            ((-0.46, 0.18, 0.22), (0.46, 0.42, 0.28), "rock_dust"),
            ((0.48, 0.36, 0.16), (0.36, 0.32, 0.20), "rock_dark"),
            ((-0.14, -0.48, 0.14), (0.32, 0.28, 0.18), "rock_dark"),
        ]
    )

    for idx, (loc, scale, mkey) in enumerate(specs):
        bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=1, radius=1.0, location=loc)
        rock = bpy.context.active_object
        rock.name = f"Rock_{idx}"
        for v in rock.data.vertices:
            v.co.x *= scale[0] * rng.uniform(0.82, 1.18)
            v.co.y *= scale[1] * rng.uniform(0.82, 1.18)
            v.co.z *= scale[2] * rng.uniform(0.78, 1.12)
            if v.co.z < -loc[2]:
                v.co.z = -loc[2]
        rock.data.update()
        rock.rotation_euler = Euler((0.0, 0.0, rng.uniform(0.0, math.tau)), "XYZ")
        rock.data.materials.append(m[mkey])

    if variant == "b":
        add_branch_segment("Rebar1", Vector((0.12, -0.04, 0.28)), Vector((0.68, -0.32, 0.62)), 0.045, 0.035, m["rust"], verts=6)
        add_branch_segment("Rebar2", Vector((-0.05, 0.06, 0.26)), Vector((-0.45, -0.36, 0.50)), 0.04, 0.03, m["rust"], verts=6)

    name = f"prop_rubble_{variant}"
    bpy.ops.wm.save_as_mainfile(filepath=str(MENU_BLEND_DIR / f"{name}.blend"))
    return baker.bake_current_scene_to_stack(
        SPRITE_DIR / f"{name}_stack.png",
        frame_w=96,
        frame_h=96,
        px_per_meter=baker.PX_PER_METER,
        slice_meters=0.048,
        desaturate=0.10,
        brightness=1.04,
        preview_path=PREVIEW_DIR / f"preview_{name}_hi.png",
        preview_angles=(0.0, 28.0),
        preview_scale=1,
    )


def suppress_bright_emissions_in_reused_prop() -> None:
    """Mute active furnace/headlight emissions and calm excessive high-frequency noise on reused roadside wrecks."""
    for mat in bpy.data.materials:
        if not mat.use_nodes or not mat.node_tree:
            continue
        for node in mat.node_tree.nodes:
            if node.type == "BSDF_PRINCIPLED":
                es = node.inputs.get("Emission Strength")
                if es and es.default_value > 0.0:
                    es.default_value = 0.0
                bc = node.inputs.get("Base Color")
                if bc and not bc.is_linked and mat.name in {"Mat_FurnaceGlow", "Mat_HeadlightGlow", "Mat_BeaconAmber"}:
                    bc.default_value = (0.12, 0.10, 0.08, 1.0)
            elif node.type == "TEX_NOISE":
                det = node.inputs.get("Detail")
                if det and not det.is_linked and det.default_value > 3.5:
                    det.default_value = 2.8


def bake_reused_props() -> dict[str, dict]:
    out: dict[str, dict] = {}

    # 1. Reused abandoned rusted car wreck at 29 px/m (152x152)
    bpy.ops.wm.open_mainfile(filepath=str(PROPS_BLEND_DIR / "rusted_car_wreck.blend"))
    suppress_bright_emissions_in_reused_prop()
    out["prop_rusted_car_wreck"] = baker.bake_current_scene_to_stack(
        SPRITE_DIR / "prop_rusted_car_wreck_stack.png",
        frame_w=152,
        frame_h=152,
        px_per_meter=baker.PX_PER_METER,
        slice_meters=0.048,
        yaw_deg=90.0,
        desaturate=0.22,
        brightness=1.04,
        preview_path=PREVIEW_DIR / "preview_prop_rusted_car_wreck_hi.png",
        preview_angles=(0.0, 22.0),
        preview_scale=1,
    )

    # 2. Reused highway sign gantry at 29 px/m (152x152) with weathered muted signage
    bpy.ops.wm.open_mainfile(filepath=str(PROPS_BLEND_DIR / "highway_sign_gantry.blend"))
    suppress_bright_emissions_in_reused_prop()
    for mat in bpy.data.materials:
        if mat.name in ("Mat_SignWhite", "Mat_SiloSilver") and mat.use_nodes and mat.node_tree:
            for n in mat.node_tree.nodes:
                if n.type == "BSDF_PRINCIPLED":
                    bc = n.inputs.get("Base Color")
                    if bc and bc.is_linked:
                        for link in list(bc.links):
                            mat.node_tree.links.remove(link)
                    if bc:
                        bc.default_value = (0.16, 0.17, 0.16, 1.0) if mat.name == "Mat_SignWhite" else (0.13, 0.14, 0.15, 1.0)
    out["prop_highway_sign_gantry"] = baker.bake_current_scene_to_stack(
        SPRITE_DIR / "prop_highway_sign_gantry_stack.png",
        frame_w=152,
        frame_h=152,
        px_per_meter=baker.PX_PER_METER,
        yaw_deg=180.0,
        scale_mul=0.72,
        slice_meters=0.065,
        max_slices=54,
        desaturate=0.24,
        brightness=1.04,
        preview_path=PREVIEW_DIR / "preview_prop_highway_sign_gantry_hi.png",
        preview_angles=(0.0, -14.0),
        preview_scale=1,
    )

    # 3. Reused concrete road barricade at 29 px/m (128x128)
    bpy.ops.wm.open_mainfile(filepath=str(PROPS_BLEND_DIR / "barricade.blend"))
    suppress_bright_emissions_in_reused_prop()
    out["prop_barricade"] = baker.bake_current_scene_to_stack(
        SPRITE_DIR / "prop_barricade_stack.png",
        frame_w=128,
        frame_h=128,
        px_per_meter=baker.PX_PER_METER,
        scale_mul=0.78,
        slice_meters=0.048,
        desaturate=0.30,
        brightness=1.02,
        preview_path=PREVIEW_DIR / "preview_prop_barricade_hi.png",
        preview_angles=(0.0, 18.0),
        preview_scale=1,
    )

    return out


def build_all_props_and_write_manifest(convoy_manifest: dict[str, dict] | None = None) -> dict:
    MENU_BLEND_DIR.mkdir(parents=True, exist_ok=True)
    SPRITE_DIR.mkdir(parents=True, exist_ok=True)

    manifest_path = SPRITE_DIR / "menu_stacks_manifest.json"
    existing: dict = {}
    if manifest_path.exists():
        try:
            existing = json.loads(manifest_path.read_text(encoding="utf-8"))
        except Exception:
            existing = {}

    if convoy_manifest:
        existing.update(convoy_manifest)

    props = {
        "prop_dead_tree_a": build_dead_tree("a", 101),
        "prop_dead_tree_b": build_dead_tree("b", 207),
        "prop_utility_pole": build_utility_pole(),
        "prop_broken_sign": build_broken_sign(),
        "prop_dry_grass_a": build_dry_grass("a", 303),
        "prop_dry_grass_b": build_dry_grass("b", 409),
        "prop_rubble_a": build_rubble("a", 505),
        "prop_rubble_b": build_rubble("b", 611),
    }
    props.update(bake_reused_props())

    existing.update(props)
    manifest_path.write_text(json.dumps(existing, indent=2, ensure_ascii=False), encoding="utf-8")
    return existing
