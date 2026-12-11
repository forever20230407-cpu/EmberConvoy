"""Build and bake EmberConvoy Main Menu High-bit Pixel Art convoy models in Blender 5.3.

Preserves exact vehicle silhouettes, proportions, and wasteland theme from v1 while
upgrading material separation, clean low-noise weathering, crisp mechanical anatomy,
and 2x native sprite-stack resolution (29 px/m: 176x176 lead rig, 152x152 trailers).
"""

from __future__ import annotations

import json
import math
import random
from pathlib import Path

import bpy
from mathutils import Euler, Vector

import menu_sprite_stack_baker as baker

ROOT = Path(r"d:\code\EmberConvoy")
BLEND_DIR = ROOT / "Assets" / "blender" / "menu"
SPRITE_DIR = ROOT / "Assets" / "Sprites" / "Menu"
PREVIEW_DIR = Path(r"C:\Users\17661\.gemini\antigravity\brain\abeb3802-3c42-42ba-a280-33227aa494ec\scratch")


def clear_scene() -> None:
    scene = bpy.context.scene
    for obj in list(bpy.data.objects):
        bpy.data.objects.remove(obj, do_unlink=True)
    for col in list(bpy.data.collections):
        bpy.data.collections.remove(col)
    for mesh in list(bpy.data.meshes):
        bpy.data.meshes.remove(mesh)
    for mat in list(bpy.data.materials):
        bpy.data.materials.remove(mat)
    for cam in list(bpy.data.cameras):
        bpy.data.cameras.remove(cam)
    for light in list(bpy.data.lights):
        bpy.data.lights.remove(light)
    if scene.world is None:
        scene.world = bpy.data.worlds.new("World")


def make_weathered_mat(
    name: str,
    col_a: tuple[float, float, float],
    col_b: tuple[float, float, float],
    *,
    roughness: float = 0.78,
    metallic: float = 0.25,
    noise_scale: float = 2.4,
    noise_detail: float = 2.2,
    mix_bias: float = 0.50,
    emission: tuple[float, float, float] | None = None,
    emission_strength: float = 0.0,
) -> bpy.types.Material:
    """Clean, low-noise weathered industrial PBR material for High-bit Pixel Art."""
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic

    if emission is not None and emission_strength > 0.0:
        bsdf.inputs["Base Color"].default_value = (*col_a, 1.0)
        bsdf.inputs["Emission Color"].default_value = (*emission, 1.0)
        bsdf.inputs["Emission Strength"].default_value = emission_strength
        nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
        return mat

    tex_coord = nt.nodes.new("ShaderNodeTexCoord")
    noise = nt.nodes.new("ShaderNodeTexNoise")
    noise.inputs["Scale"].default_value = noise_scale
    noise.inputs["Detail"].default_value = noise_detail
    noise.inputs["Roughness"].default_value = 0.45

    ramp = nt.nodes.new("ShaderNodeValToRGB")
    ramp.color_ramp.elements[0].position = max(0.10, mix_bias - 0.26)
    ramp.color_ramp.elements[0].color = (*col_a, 1.0)
    ramp.color_ramp.elements[1].position = min(0.90, mix_bias + 0.26)
    ramp.color_ramp.elements[1].color = (*col_b, 1.0)

    nt.links.new(tex_coord.outputs["Object"], noise.inputs["Vector"])
    nt.links.new(noise.outputs["Fac"], ramp.inputs["Fac"])
    nt.links.new(ramp.outputs["Color"], bsdf.inputs["Base Color"])
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return mat


def create_palette() -> dict[str, bpy.types.Material]:
    """Weathered heavy-iron industrial wasteland palette: grounded dark-mid values, clear structural hierarchy, zero plastic."""
    return {
        # Main battered sheet-metal hull (weathered dark ash-iron / dusty olive-brown patina — never bright primer)
        "sheet": make_weathered_mat("Mat_MenuSheet", (0.095, 0.094, 0.088), (0.138, 0.118, 0.100), roughness=0.80, metallic=0.42, noise_scale=1.9),
        # Worn bare-steel edges, panel trim, bezels, clasps, hinges (controlled metallic gleam against weathered hull)
        "steel_hi": make_weathered_mat("Mat_MenuSteelHi", (0.205, 0.202, 0.196), (0.155, 0.152, 0.148), roughness=0.52, metallic=0.60, noise_scale=3.2),
        # Bolted darker gunmetal armor patches
        "patch": make_weathered_mat("Mat_MenuPatch", (0.062, 0.068, 0.075), (0.092, 0.096, 0.102), roughness=0.74, metallic=0.52, noise_scale=2.6),
        # Targeted deep iron-oxide rust patina (fenders, bullbar bash plate, exhaust, weld seams)
        "rust": make_weathered_mat("Mat_MenuRust", (0.195, 0.088, 0.052), (0.132, 0.064, 0.040), roughness=0.88, metallic=0.32, noise_scale=3.0),
        # Heavy forged structural steel (frame, grille recess, bullbar posts, rack bars)
        "steel": make_weathered_mat("Mat_MenuSteel", (0.046, 0.050, 0.058), (0.068, 0.072, 0.080), roughness=0.68, metallic=0.64, noise_scale=3.8),
        # Dusty charcoal mud-tire rubber
        "tire": make_weathered_mat("Mat_MenuTire", (0.032, 0.033, 0.036), (0.052, 0.049, 0.046), roughness=0.92, metallic=0.0, noise_scale=5.0),
        # Distinct dusty wheel rim steel
        "rim": make_weathered_mat("Mat_MenuRim", (0.178, 0.178, 0.174), (0.132, 0.132, 0.128), roughness=0.58, metallic=0.55, noise_scale=4.0),
        # Armored smoky slate-blue glass + subtle angled reflection sheen
        "glass": make_weathered_mat("Mat_MenuGlass", (0.058, 0.096, 0.122), (0.082, 0.126, 0.152), roughness=0.20, metallic=0.18, noise_scale=2.2),
        "glass_hi": make_weathered_mat("Mat_MenuGlassHi", (0.155, 0.212, 0.242), (0.125, 0.175, 0.205), roughness=0.18, metallic=0.15, noise_scale=3.0),
        # Weathered timber planks & wooden supply crates
        "wood": make_weathered_mat("Mat_MenuWood", (0.175, 0.128, 0.084), (0.128, 0.092, 0.060), roughness=0.90, metallic=0.0, noise_scale=3.4),
        "wood_dark": make_weathered_mat("Mat_MenuWoodDark", (0.115, 0.086, 0.058), (0.086, 0.064, 0.044), roughness=0.92, metallic=0.0, noise_scale=3.8),
        "crate_olive": make_weathered_mat("Mat_MenuCrateOlive", (0.105, 0.124, 0.082), (0.078, 0.094, 0.064), roughness=0.82, metallic=0.18, noise_scale=2.6),
        # Draped weathered canvas tarp & stitched darker cloth patch
        "tarp": make_weathered_mat("Mat_MenuTarp", (0.195, 0.176, 0.142), (0.146, 0.132, 0.106), roughness=0.92, metallic=0.0, noise_scale=2.0),
        "tarp_patch": make_weathered_mat("Mat_MenuTarpPatch", (0.132, 0.118, 0.094), (0.102, 0.092, 0.074), roughness=0.92, metallic=0.0, noise_scale=2.8),
        # Fuel cistern & drums (muted industrial wasteland hues, zero neon)
        "drum_rust": make_weathered_mat("Mat_MenuDrumRust", (0.228, 0.102, 0.064), (0.160, 0.074, 0.048), roughness=0.76, metallic=0.42, noise_scale=2.8),
        "drum_slate": make_weathered_mat("Mat_MenuDrumSlate", (0.098, 0.134, 0.148), (0.072, 0.100, 0.112), roughness=0.74, metallic=0.40, noise_scale=2.6),
        "drum_ochre": make_weathered_mat("Mat_MenuDrumOchre", (0.235, 0.168, 0.086), (0.168, 0.120, 0.064), roughness=0.80, metallic=0.34, noise_scale=2.8),
        "rope": make_weathered_mat("Mat_MenuRope", (0.115, 0.092, 0.064), (0.082, 0.066, 0.046), roughness=0.94, metallic=0.0, noise_scale=5.0),
        # Restrained warm lights (headlights, muted crimson taillights, warm ember brazier)
        "headlight": make_weathered_mat("Mat_MenuHeadlight", (0.96, 0.80, 0.48), (0.96, 0.80, 0.48), roughness=0.15, metallic=0.0, emission=(0.98, 0.82, 0.50), emission_strength=1.55),
        "taillight": make_weathered_mat("Mat_MenuTaillight", (0.72, 0.12, 0.06), (0.72, 0.12, 0.06), roughness=0.20, metallic=0.0, emission=(0.82, 0.13, 0.06), emission_strength=0.95),
        "ember": make_weathered_mat("Mat_MenuEmber", (0.90, 0.34, 0.07), (0.90, 0.34, 0.07), roughness=0.25, metallic=0.0, emission=(0.95, 0.37, 0.08), emission_strength=1.18),
    }


def add_box(
    name: str,
    loc: tuple[float, float, float],
    size: tuple[float, float, float],
    mat: bpy.types.Material,
    *,
    rot_deg: tuple[float, float, float] = (0.0, 0.0, 0.0),
    bevel: float = 0.0,
) -> bpy.types.Object:
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=loc)
    obj = bpy.context.active_object
    obj.name = name
    obj.scale = size
    obj.rotation_euler = Euler([math.radians(a) for a in rot_deg], "XYZ")
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    if bevel > 0.0:
        mod = obj.modifiers.new("Bevel", "BEVEL")
        mod.width = bevel
        mod.segments = 1
        mod.use_clamp_overlap = True
    obj.data.materials.append(mat)
    return obj


def add_cyl(
    name: str,
    loc: tuple[float, float, float],
    radius: float,
    depth: float,
    mat: bpy.types.Material,
    *,
    rot_deg: tuple[float, float, float] = (0.0, 0.0, 0.0),
    verts: int = 16,
) -> bpy.types.Object:
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=radius, depth=depth, location=loc)
    obj = bpy.context.active_object
    obj.name = name
    obj.rotation_euler = Euler([math.radians(a) for a in rot_deg], "XYZ")
    obj.data.materials.append(mat)
    return obj


def add_wheel(
    prefix: str,
    x: float,
    y: float,
    radius: float,
    width: float,
    mats: dict[str, bpy.types.Material],
) -> None:
    z = radius
    sign = 1.0 if x >= 0.0 else -1.0
    # Main chunky rubber tire
    add_cyl(f"{prefix}_Tire", (x, y, z), radius, width, mats["tire"], rot_deg=(0.0, 90.0, 0.0), verts=18)
    # Recessed dark steel dish + bright worn rim lip
    add_cyl(f"{prefix}_Dish", (x + sign * 0.03, y, z), radius * 0.60, width * 0.94, mats["steel"], rot_deg=(0.0, 90.0, 0.0), verts=14)
    add_cyl(f"{prefix}_Rim", (x + sign * 0.055, y, z), radius * 0.50, width * 0.90, mats["rim"], rot_deg=(0.0, 90.0, 0.0), verts=12)
    add_cyl(f"{prefix}_Hub", (x + sign * 0.08, y, z), radius * 0.22, width * 0.88, mats["rust"], rot_deg=(0.0, 90.0, 0.0), verts=8)
    # Chunky mud-tire tread blocks around circumference
    for i in range(10):
        ang = i * (math.tau / 10.0)
        ly = y + math.cos(ang) * (radius * 0.97)
        lz = z + math.sin(ang) * (radius * 0.97)
        add_box(f"{prefix}_Lug{i}", (x, ly, lz), (width * 0.88, 0.065, 0.065), mats["tire"], rot_deg=(math.degrees(ang), 0.0, 0.0))


def build_offroad_rig(
    *,
    target_slices: int | None = 36,
    slice_meters: float = baker.SLICE_METERS,
    preview_suffix: str = "hi",
) -> dict:
    """Build high-precision weathered sheet-metal off-road survivor vehicle facing +Y."""
    clear_scene()
    m = create_palette()

    # ---- 1. Heavy ladder chassis, axles & skid plate ----
    for sx in (-0.54, 0.54):
        add_box(f"FrameRail_{sx}", (sx, -0.05, 0.42), (0.14, 4.10, 0.16), m["steel"])
    for cy in (-1.65, -0.70, 0.30, 1.35, 1.98):
        add_box(f"CrossMember_{cy}", (0.0, cy, 0.40), (1.35, 0.14, 0.13), m["steel"])
    add_cyl("AxleFront", (0.0, 1.28, 0.46), 0.08, 1.88, m["steel"], rot_deg=(0.0, 90.0, 0.0), verts=10)
    add_cyl("AxleRear", (0.0, -1.25, 0.46), 0.08, 1.88, m["steel"], rot_deg=(0.0, 90.0, 0.0), verts=10)
    add_cyl("DiffFront", (0.12, 1.28, 0.46), 0.18, 0.26, m["rust"], rot_deg=(90.0, 0.0, 0.0), verts=10)
    add_cyl("DiffRear", (-0.10, -1.25, 0.46), 0.20, 0.28, m["rust"], rot_deg=(90.0, 0.0, 0.0), verts=10)
    add_box("SkidPlate", (0.0, 1.72, 0.36), (0.96, 0.62, 0.08), m["rust"], rot_deg=(-22.0, 0.0, 0.0))

    # ---- 2. Four chunky off-road tires with readable rims ----
    for sx in (-0.98, 0.98):
        add_wheel(f"WheelF_{sx}", sx, 1.28, radius=0.47, width=0.38, mats=m)
        add_wheel(f"WheelR_{sx}", sx, -1.25, radius=0.49, width=0.40, mats=m)

    # ---- 3. Lower riveted sheet-metal body tub, sculpted hood & armor wear edges ----
    add_box("BodyTub", (0.0, -0.04, 0.88), (1.68, 3.88, 0.66), m["sheet"], bevel=0.05)
    # Crisp beltline armor trim strip along both flanks
    for sx in (-0.85, 0.85):
        add_box(f"BeltTrim_{sx}", (sx, -0.06, 1.18), (0.05, 3.68, 0.06), m["steel_hi"])

    # Sculpted boxy 4x4 hood with clear edge framing
    add_box("HoodMain", (0.0, 1.22, 1.16), (1.44, 1.48, 0.32), m["sheet"], bevel=0.05)
    # Crisp worn-steel hood side seam rails & front hood lip
    for sx in (-0.70, 0.70):
        add_box(f"HoodSeam_{sx}", (sx, 1.22, 1.32), (0.055, 1.42, 0.035), m["steel_hi"])
    add_box("HoodFrontLip", (0.0, 1.93, 1.30), (1.38, 0.07, 0.05), m["steel_hi"])
    # Central hood reinforcement rib
    add_box("HoodCenterRib", (0.0, 1.45, 1.325), (0.07, 0.94, 0.03), m["patch"])

    # Engine radiator cooling louver vents on right side of hood (clear dark recessed slots + bright fins)
    add_box("HoodVentRecess", (0.37, 1.12, 1.315), (0.44, 0.62, 0.035), m["steel"])
    for vy in (0.90, 1.01, 1.12, 1.23, 1.34):
        add_box(f"HoodLouver_{vy}", (0.37, vy, 1.335), (0.38, 0.045, 0.03), m["steel_hi"])

    # Bolted left hood scrap armor patch plate with visible corner rivet studs & rust edge
    add_box("HoodPatchL", (-0.34, 1.30, 1.33), (0.56, 0.78, 0.045), m["patch"], rot_deg=(0.0, 0.0, 2.5))
    add_box("HoodPatchRustEdge", (-0.61, 1.30, 1.335), (0.06, 0.74, 0.04), m["rust"], rot_deg=(0.0, 0.0, 2.5))
    for rx, ry in ((-0.56, 0.96), (-0.12, 0.96), (-0.56, 1.64), (-0.12, 1.64)):
        add_box(f"HoodRivet_{rx}_{ry}", (rx, ry, 1.36), (0.05, 0.05, 0.035), m["steel_hi"])

    # Twin front hood latches
    for sx in (-0.56, 0.56):
        add_box(f"HoodLatch_{sx}", (sx, 1.84, 1.33), (0.07, 0.14, 0.045), m["steel_hi"])

    # Raised rusted intake scoop / filter box with crisp steel rim & dark intake recess
    add_box("HoodScoopBody", (-0.06, 1.06, 1.40), (0.48, 0.58, 0.16), m["steel"], bevel=0.025)
    add_box("HoodScoopRim", (-0.06, 1.06, 1.485), (0.42, 0.50, 0.035), m["steel_hi"])
    add_box("HoodScoopTopPatch", (-0.06, 1.02, 1.495), (0.32, 0.36, 0.03), m["patch"])
    add_box("HoodScoopGrille", (-0.06, 1.35, 1.40), (0.36, 0.06, 0.10), m["rust"])

    # Front & rear bolted flared fenders with metallic edge wear
    for sx in (-0.94, 0.94):
        add_box(f"FenderF_{sx}", (sx, 1.28, 1.04), (0.36, 1.04, 0.18), m["rust" if sx < 0 else "patch"], bevel=0.03)
        add_box(f"FenderFEdge_{sx}", (sx * 1.15, 1.28, 1.09), (0.05, 0.96, 0.06), m["steel_hi"])
        add_box(f"FenderR_{sx}", (sx, -1.25, 1.06), (0.38, 1.10, 0.18), m["patch" if sx < 0 else "rust"], bevel=0.03)
        add_box(f"FenderREdge_{sx}", (sx * 1.15, -1.25, 1.11), (0.05, 1.02, 0.06), m["steel_hi"])
        add_box(f"RockSlider_{sx}", (sx * 0.96, 0.02, 0.50), (0.24, 1.46, 0.11), m["steel"])
        add_box(f"DoorPatch_{sx}", (sx * 0.90, 0.04, 0.96), (0.08, 1.32, 0.52), m["patch" if sx > 0 else "rust"], rot_deg=(0.0, 0.0, 1.0 if sx > 0 else -1.0))

    # ---- 4. Heavy bullbar, radiator grille & crisp ringed halogen headlights ----
    add_box("FrontBumper", (0.0, 2.08, 0.62), (1.98, 0.26, 0.22), m["steel"], bevel=0.03)
    add_box("FrontBumperTopEdge", (0.0, 2.12, 0.74), (1.90, 0.08, 0.045), m["steel_hi"])
    add_box("BullbarCenter", (0.0, 2.22, 0.88), (1.16, 0.12, 0.42), m["rust"], rot_deg=(8.0, 0.0, 1.2))
    for sx in (-0.64, -0.30, 0.30, 0.64):
        add_box(f"BullbarPost_{sx}", (sx, 2.20, 0.92), (0.09, 0.11, 0.58), m["steel"], rot_deg=(10.0, 0.0, 0.0))
    add_box("BullbarTopRail", (0.0, 2.24, 1.19), (1.58, 0.09, 0.09), m["steel_hi"])
    # Tow shackles on front bumper
    for sx in (-0.52, 0.52):
        add_box(f"TowShackle_{sx}", (sx, 2.26, 0.62), (0.10, 0.14, 0.12), m["steel_hi"])
    # Radiator grille & crisp metallic bars
    add_box("RadiatorGrille", (0.0, 1.94, 0.96), (1.10, 0.10, 0.38), m["steel"])
    for gx in (-0.36, -0.18, 0.0, 0.18, 0.36):
        add_box(f"GrilleBar_{gx}", (gx, 1.98, 0.96), (0.05, 0.06, 0.34), m["steel_hi"])
    # Twin circular headlights with crisp outer steel bezel + warm halogen lens
    for sx in (-0.64, 0.64):
        add_cyl(f"HeadlightRing_{sx}", (sx, 1.95, 1.00), 0.18, 0.15, m["steel_hi"], rot_deg=(90.0, 0.0, 0.0), verts=14)
        add_cyl(f"HeadlightCup_{sx}", (sx, 1.98, 1.00), 0.15, 0.12, m["steel"], rot_deg=(90.0, 0.0, 0.0), verts=14)
        add_cyl(f"HeadlightLens_{sx}", (sx, 2.02, 1.00), 0.125, 0.10, m["headlight"], rot_deg=(90.0, 0.0, 0.0), verts=12)

    # ---- 5. Armored cabin, clear angled windshield with sheen & side mirrors ----
    add_box("CabinGlassCore", (0.0, -0.58, 1.50), (1.46, 2.18, 0.54), m["glass"], bevel=0.04)
    # Prominent sloped armored windshield clearly readable from top-down right behind hood
    add_box("WindshieldFrame", (0.0, 0.60, 1.54), (1.50, 0.62, 0.11), m["steel"], rot_deg=(-50.0, 0.0, 0.0))
    add_box("WindshieldPane", (0.0, 0.62, 1.56), (1.36, 0.50, 0.09), m["glass"], rot_deg=(-50.0, 0.0, 0.0))
    # Subtle diagonal sky-reflection sheen bands across windshield glass (makes cockpit pop immediately)
    add_box("WindshieldSheenL", (-0.34, 0.65, 1.58), (0.22, 0.44, 0.045), m["glass_hi"], rot_deg=(-50.0, 0.0, -18.0))
    add_box("WindshieldSheenR", (0.22, 0.65, 1.58), (0.14, 0.42, 0.045), m["glass_hi"], rot_deg=(-50.0, 0.0, -18.0))
    # Protective vertical windshield bars
    for wx in (-0.42, 0.0, 0.42):
        add_box(f"WindshieldBar_{wx}", (wx, 0.66, 1.59), (0.045, 0.52, 0.045), m["steel_hi"], rot_deg=(-50.0, 0.0, 0.0))
    add_box("WindshieldVisor", (0.0, 0.40, 1.80), (1.54, 0.22, 0.07), m["rust"], rot_deg=(-14.0, 0.0, 0.0))
    add_box("WindshieldVisorTrim", (0.0, 0.49, 1.79), (1.50, 0.05, 0.05), m["steel_hi"], rot_deg=(-14.0, 0.0, 0.0))

    # Rear window glass + clear steel frame & sheen accent
    add_box("RearGlassFrame", (0.0, -1.78, 1.54), (1.28, 0.16, 0.42), m["steel"])
    add_box("RearGlassPane", (0.0, -1.82, 1.54), (1.12, 0.10, 0.30), m["glass"])
    add_box("RearGlassSheen", (0.24, -1.84, 1.57), (0.22, 0.06, 0.22), m["glass_hi"], rot_deg=(0.0, 24.0, 0.0))

    # Solid riveted roof slab with worn metallic rain-gutter border
    add_box("CabinRoof", (0.0, -0.68, 1.81), (1.58, 2.24, 0.14), m["sheet"], bevel=0.04)
    for sx in (-0.77, 0.77):
        add_box(f"RoofGutter_{sx}", (sx, -0.68, 1.87), (0.055, 2.18, 0.045), m["steel_hi"])
    add_box("RoofRearTrim", (0.0, -1.78, 1.87), (1.52, 0.06, 0.045), m["steel_hi"])
    add_box("RoofPatch", (0.22, -0.26, 1.89), (0.64, 0.74, 0.04), m["rust"], rot_deg=(0.0, 0.0, -3.5))

    # Thick armored pillars & side mirrors
    for sx in (-0.72, 0.72):
        add_box(f"APillar_{sx}", (sx, 0.44, 1.50), (0.14, 0.16, 0.58), m["sheet"], rot_deg=(-16.0, 0.0, 0.0))
        add_box(f"BPillar_{sx}", (sx, -0.35, 1.50), (0.14, 0.16, 0.58), m["sheet"])
        add_box(f"CPillar_{sx}", (sx, -1.12, 1.50), (0.15, 0.24, 0.58), m["patch"])
        add_box(f"DPillar_{sx}", (sx, -1.78, 1.50), (0.16, 0.22, 0.58), m["sheet"])
        add_box(f"RearSideSheet_{sx}", (sx * 1.02, -1.44, 1.50), (0.09, 0.78, 0.52), m["patch"])
        # Side mirrors mounted on A-pillars
        add_box(f"MirrorArm_{sx}", (sx * 1.24, 0.36, 1.38), (0.20, 0.06, 0.05), m["steel"])
        add_box(f"MirrorHead_{sx}", (sx * 1.36, 0.34, 1.42), (0.09, 0.14, 0.18), m["steel_hi"])

    # Snorkel exhaust pipe up right A-pillar
    add_cyl("SnorkelPipe", (0.86, 0.52, 1.44), 0.07, 0.88, m["rust"], rot_deg=(-10.0, 0.0, 0.0), verts=10)
    add_box("SnorkelHead", (0.86, 0.45, 1.88), (0.16, 0.20, 0.14), m["steel_hi"])

    # ---- 6. Welded roof rack & crisp survival cargo ----
    for sx in (-0.68, 0.68):
        add_box(f"RackSide_{sx}", (sx, -0.78, 1.98), (0.075, 1.86, 0.075), m["steel_hi"])
    for ry in (-1.68, -1.08, -0.48, 0.12):
        add_box(f"RackCross_{ry}", (0.0, ry, 1.94), (1.42, 0.06, 0.06), m["steel"])
    # Roof spare tire (clear black tread + bright rim + rust hub!)
    add_cyl("RoofSpareTire", (-0.18, -1.16, 2.04), 0.41, 0.24, m["tire"], verts=16)
    add_cyl("RoofSpareRim", (-0.18, -1.16, 2.055), 0.22, 0.25, m["rim"], verts=12)
    add_cyl("RoofSpareHub", (-0.18, -1.16, 2.07), 0.10, 0.26, m["rust"], verts=8)
    # Rolled dusty canvas bedroll with dark straps
    add_cyl("RoofBedroll", (0.36, -0.46, 2.04), 0.17, 0.82, m["tarp"], rot_deg=(0.0, 0.0, 8.0), verts=12)
    for sy in (-0.64, -0.28):
        add_cyl(f"BedrollStrap_{sy}", (0.36, sy, 2.04), 0.185, 0.06, m["rope"], rot_deg=(0.0, 0.0, 8.0), verts=12)
    # Olive-drab metal toolbox with metallic lid trim & latches
    add_box("RoofToolbox", (-0.28, -0.26, 2.02), (0.56, 0.48, 0.22), m["crate_olive"], rot_deg=(0.0, 0.0, -5.0), bevel=0.02)
    add_box("RoofToolboxRim", (-0.28, -0.26, 2.135), (0.52, 0.44, 0.03), m["steel_hi"], rot_deg=(0.0, 0.0, -5.0))
    add_box("RoofToolboxLid", (-0.28, -0.26, 2.15), (0.42, 0.34, 0.025), m["crate_olive"], rot_deg=(0.0, 0.0, -5.0))
    # Fuel jerrycan on rear-right corner of rack
    add_box("RoofJerrycan", (0.42, -1.24, 2.02), (0.28, 0.42, 0.22), m["drum_rust"], rot_deg=(0.0, 0.0, 4.0), bevel=0.02)
    add_box("RoofJerryCap", (0.42, -1.06, 2.13), (0.10, 0.08, 0.06), m["steel_hi"], rot_deg=(0.0, 0.0, 4.0))

    # ---- 7. Rear bumper, dim crimson taillights, rear jerrycan & heavy tow hitch ----
    add_box("RearBumper", (0.0, -2.06, 0.62), (1.84, 0.22, 0.22), m["steel"], bevel=0.02)
    add_box("RearBumperTop", (0.0, -2.06, 0.74), (1.76, 0.16, 0.04), m["steel_hi"])
    for sx in (-0.68, 0.68):
        add_box(f"TaillightBezel_{sx}", (sx, -2.00, 0.94), (0.26, 0.09, 0.18), m["steel"])
        add_box(f"Taillight_{sx}", (sx, -2.03, 0.94), (0.20, 0.08, 0.13), m["taillight"])
    add_box("RearJerrycan", (0.54, -2.06, 1.24), (0.36, 0.20, 0.46), m["drum_rust"], bevel=0.02)
    add_box("RearHitchStem", (0.0, -2.22, 0.56), (0.24, 0.34, 0.14), m["steel"])
    add_cyl("RearHitchPin", (0.0, -2.32, 0.58), 0.09, 0.24, m["steel_hi"], verts=10)

    BLEND_DIR.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(BLEND_DIR / "menu_offroad_rig.blend"))

    return baker.bake_current_scene_to_stack(
        SPRITE_DIR / "menu_offroad_rig_stack.png",
        frame_w=176,
        frame_h=176,
        px_per_meter=baker.PX_PER_METER,
        slice_meters=slice_meters,
        target_slices=target_slices,
        desaturate=0.08,
        brightness=1.04,
        preview_path=PREVIEW_DIR / f"preview_offroad_rig_{preview_suffix}.png",
        preview_angles=(0.0, 6.0, -14.0),
        preview_scale=1,
    )


def build_flatbed_base(m: dict[str, bpy.types.Material]) -> None:
    """Shared rugged twin-axle wasteland flatbed cargo trailer base facing +Y with crisp framing."""
    for sx in (-0.66, 0.66):
        add_box(f"BedBeam_{sx}", (sx, -0.10, 0.46), (0.14, 2.95, 0.16), m["steel"])
    # A-frame tow tongue extending forward (+Y)
    add_box("TongueL", (-0.34, 1.56, 0.48), (0.11, 0.88, 0.11), m["steel"], rot_deg=(0.0, 0.0, -28.0))
    add_box("TongueR", (0.34, 1.56, 0.48), (0.11, 0.88, 0.11), m["steel"], rot_deg=(0.0, 0.0, 28.0))
    add_box("TongueCenter", (0.0, 1.72, 0.48), (0.14, 0.62, 0.12), m["steel"])
    add_cyl("HitchRing", (0.0, 1.98, 0.48), 0.135, 0.11, m["steel_hi"], verts=12)

    # Rear hitch coupler
    add_box("RearHitch", (0.0, -1.70, 0.48), (0.18, 0.30, 0.12), m["steel"])
    add_cyl("RearPin", (0.0, -1.80, 0.50), 0.075, 0.20, m["steel_hi"], verts=10)

    # Twin axles & 4 chunky trailer tires with readable rims
    for ay in (-0.72, 0.32):
        add_cyl(f"Axle_{ay}", (0.0, ay, 0.38), 0.07, 1.84, m["steel"], rot_deg=(0.0, 90.0, 0.0), verts=8)
        for sx in (-0.94, 0.94):
            add_wheel(f"TrWheel_{sx}_{ay}", sx, ay, radius=0.38, width=0.30, mats=m)

    # Side wheel fenders with worn metallic edge
    for sx in (-0.94, 0.94):
        add_box(f"TrFender_{sx}", (sx, -0.20, 0.82), (0.32, 1.92, 0.10), m["rust"], bevel=0.02)
        add_box(f"TrFenderTrim_{sx}", (sx * 1.13, -0.20, 0.86), (0.05, 1.84, 0.045), m["steel_hi"])

    # Flatbed steel perimeter frame + crisp weathered timber deck planks
    add_box("DeckFrame", (0.0, -0.10, 0.62), (1.76, 3.00, 0.14), m["steel"])
    for idx in range(11):
        py = -1.44 + idx * 0.27
        plank_mat = m["wood"] if idx % 3 != 1 else m["wood_dark"]
        add_box(f"DeckPlank_{idx}", (0.0, py, 0.72), (1.64, 0.22, 0.08), plank_mat)

    # Side rails, corner stakes & metallic corner caps
    for sx in (-0.84, 0.84):
        add_box(f"SideRail_{sx}", (sx, -0.10, 0.96), (0.08, 2.94, 0.08), m["rust"])
        add_box(f"SideRailTop_{sx}", (sx, -0.10, 1.005), (0.05, 2.90, 0.03), m["steel_hi"])
        for sy in (-1.52, -0.58, 0.38, 1.32):
            add_box(f"Stake_{sx}_{sy}", (sx, sy, 0.86), (0.095, 0.095, 0.36), m["steel"])
    add_box("FrontBoard", (0.0, 1.34, 0.94), (1.72, 0.09, 0.36), m["patch"])
    add_box("FrontBoardTop", (0.0, 1.34, 1.13), (1.70, 0.07, 0.04), m["steel_hi"])
    # Rear bumper trim & dim crimson taillights
    add_box("TrRearEdge", (0.0, -1.60, 0.68), (1.72, 0.07, 0.05), m["steel_hi"])
    for sx in (-0.66, 0.66):
        add_box(f"TrTail_{sx}", (sx, -1.63, 0.64), (0.16, 0.07, 0.10), m["taillight"])


def build_trailer_crates(*, slice_meters: float = baker.SLICE_METERS) -> dict:
    """Trailer 1: Wooden & steel supply crates with corner iron brackets, strapped boxes & spare wheel."""
    clear_scene()
    m = create_palette()
    build_flatbed_base(m)

    # Large main timber supply crate with crisp steel corner frame & plank divider
    add_box("BigCrate", (-0.16, 0.42, 1.18), (1.02, 1.12, 0.86), m["wood"], rot_deg=(0.0, 0.0, 3.5), bevel=0.03)
    for dy in (-0.42, 0.0, 0.42):
        add_box(f"CrateRib_{dy}", (-0.16, 0.42 + dy, 1.19), (1.06, 0.09, 0.88), m["steel"], rot_deg=(0.0, 0.0, 3.5))
    add_box("BigCrateTopFrame", (-0.16, 0.42, 1.62), (0.98, 1.08, 0.035), m["steel_hi"], rot_deg=(0.0, 0.0, 3.5))
    add_box("BigCrateTopInset", (-0.16, 0.42, 1.635), (0.84, 0.94, 0.03), m["wood"], rot_deg=(0.0, 0.0, 3.5))

    # Olive-drab steel supply chest with metallic clasp edge
    add_box("OliveChest", (0.48, 0.56, 1.04), (0.46, 0.86, 0.56), m["crate_olive"], rot_deg=(0.0, 0.0, -4.0), bevel=0.02)
    add_box("OliveChestTrim", (0.48, 0.56, 1.325), (0.44, 0.82, 0.035), m["steel_hi"], rot_deg=(0.0, 0.0, -4.0))
    add_box("OliveChestLid", (0.48, 0.56, 1.34), (0.36, 0.72, 0.025), m["crate_olive"], rot_deg=(0.0, 0.0, -4.0))

    # Rear stacked crates
    add_box("RearCrateL", (-0.34, -0.76, 1.08), (0.76, 0.88, 0.66), m["wood_dark"], rot_deg=(0.0, 0.0, -5.0), bevel=0.02)
    add_box("RearCrateR", (0.40, -0.72, 1.02), (0.64, 0.82, 0.54), m["patch"], rot_deg=(0.0, 0.0, 6.0), bevel=0.02)
    add_box("RearCrateRTrim", (0.40, -0.72, 1.295), (0.60, 0.76, 0.03), m["steel_hi"], rot_deg=(0.0, 0.0, 6.0))
    add_box("TopCrate", (-0.12, -0.70, 1.56), (0.74, 0.68, 0.42), m["crate_olive"], rot_deg=(0.0, 0.0, 9.0), bevel=0.02)
    add_box("TopCrateTrim", (-0.12, -0.70, 1.775), (0.68, 0.62, 0.03), m["steel_hi"], rot_deg=(0.0, 0.0, 9.0))
    add_box("TopCrateCenter", (-0.12, -0.70, 1.79), (0.56, 0.50, 0.025), m["crate_olive"], rot_deg=(0.0, 0.0, 9.0))

    # Coiled cable spool & spare tire with crisp rim at rear
    add_cyl("CableSpool", (0.44, -1.26, 1.06), 0.28, 0.44, m["rope"], rot_deg=(0.0, 90.0, 15.0), verts=14)
    add_cyl("CableFlangeL", (0.24, -1.21, 1.06), 0.31, 0.05, m["steel_hi"], rot_deg=(0.0, 90.0, 15.0), verts=14)
    add_cyl("CableFlangeR", (0.64, -1.31, 1.06), 0.31, 0.05, m["steel_hi"], rot_deg=(0.0, 90.0, 15.0), verts=14)
    add_cyl("SpareWheel", (-0.28, -1.32, 0.90), 0.36, 0.24, m["tire"], rot_deg=(12.0, 0.0, 0.0), verts=16)
    add_cyl("SpareRim", (-0.28, -1.32, 0.915), 0.20, 0.25, m["rim"], rot_deg=(12.0, 0.0, 0.0), verts=12)

    # Cargo tie-down straps & buckle hardware
    for sy in (-0.72, 0.36):
        add_box(f"StrapTop_{sy}", (0.0, sy, 1.80 if sy < 0 else 1.65), (1.66, 0.075, 0.05), m["rope"])
        add_box(f"StrapBuckle_{sy}", (0.08, sy, 1.82 if sy < 0 else 1.67), (0.14, 0.10, 0.045), m["steel_hi"])
        for sx in (-0.82, 0.82):
            add_box(f"StrapSide_{sy}_{sx}", (sx, sy, 1.24), (0.06, 0.075, 0.78), m["rope"])

    bpy.ops.wm.save_as_mainfile(filepath=str(BLEND_DIR / "menu_trailer_crates.blend"))
    return baker.bake_current_scene_to_stack(
        SPRITE_DIR / "menu_trailer_crates_stack.png",
        frame_w=152,
        frame_h=152,
        px_per_meter=baker.PX_PER_METER,
        slice_meters=slice_meters,
        desaturate=0.08,
        brightness=1.04,
        preview_path=PREVIEW_DIR / "preview_trailer_crates_hi.png",
        preview_angles=(0.0, 6.0, -14.0),
        preview_scale=1,
    )


def build_trailer_fuel(*, slice_meters: float = baker.SLICE_METERS) -> dict:
    """Trailer 2: Horizontal salvaged cistern tank with steel bands & valve, ribbed fuel drums & pipes."""
    clear_scene()
    m = create_palette()
    build_flatbed_base(m)

    # Horizontal weathered steel-slate cistern tank
    add_cyl("FuelCistern", (0.0, -0.58, 1.26), 0.56, 1.54, m["drum_slate"], rot_deg=(90.0, 0.0, 0.0), verts=20)
    for ty in (-1.34, 0.18):
        add_cyl(f"TankCap_{ty}", (0.0, ty, 1.26), 0.50, 0.10, m["rust"], rot_deg=(90.0, 0.0, 0.0), verts=16)
    for ty in (-1.04, -0.58, -0.14):
        band_mat = m["steel_hi"] if abs(ty + 0.58) < 0.05 else m["steel"]
        add_cyl(f"TankBand_{ty}", (0.0, ty, 1.26), 0.585, 0.085, band_mat, rot_deg=(90.0, 0.0, 0.0), verts=18)
    for ty in (-1.04, -0.14):
        add_box(f"TankSaddle_{ty}", (0.0, ty, 0.84), (1.28, 0.14, 0.24), m["steel"])
    # Top filler hatch, rim ring & pressure pipe
    add_cyl("TankHatchBase", (0.0, -0.56, 1.83), 0.22, 0.12, m["steel"], verts=14)
    add_cyl("TankHatchCap", (0.0, -0.56, 1.90), 0.18, 0.06, m["steel_hi"], verts=12)
    add_cyl("TankPipe", (0.36, -0.44, 1.72), 0.055, 0.52, m["steel_hi"], rot_deg=(90.0, 0.0, 0.0), verts=10)
    add_cyl("TankValve", (0.36, -0.16, 1.78), 0.10, 0.05, m["rust"], verts=10)

    # Three upright ribbed 55-gallon fuel drums with bright metallic top rims & bungs
    drums = [
        (-0.44, 0.78, m["drum_rust"]),
        (0.24, 0.86, m["drum_ochre"]),
        (0.46, 0.34, m["drum_rust"]),
    ]
    for idx, (dx, dy, dmat) in enumerate(drums):
        add_cyl(f"Drum_{idx}", (dx, dy, 1.18), 0.30, 0.88, dmat, verts=16)
        for rz in (0.98, 1.38):
            add_cyl(f"DrumRib_{idx}_{rz}", (dx, dy, rz), 0.322, 0.055, m["steel"], verts=16)
        add_cyl(f"DrumTopRim_{idx}", (dx, dy, 1.625), 0.305, 0.035, m["steel_hi"], verts=16)
        add_cyl(f"DrumTopInset_{idx}", (dx, dy, 1.635), 0.255, 0.03, dmat, verts=16)
        add_cyl(f"DrumCap_{idx}", (dx + 0.10, dy + 0.08, 1.66), 0.05, 0.05, m["steel_hi"], verts=8)

    # Extra jerrycans & lashed steel pipes along left rail
    add_box("SideCanL", (-0.64, 0.26, 1.00), (0.24, 0.42, 0.48), m["crate_olive"], rot_deg=(0.0, 0.0, 5.0), bevel=0.02)
    add_box("SideCanR", (0.64, -1.16, 0.96), (0.22, 0.38, 0.42), m["drum_ochre"], rot_deg=(0.0, 0.0, -8.0), bevel=0.02)
    add_cyl("PipeA", (-0.70, -0.48, 1.08), 0.068, 1.76, m["steel_hi"], rot_deg=(90.0, 0.0, 2.0), verts=10)
    add_cyl("PipeB", (-0.62, -0.52, 1.20), 0.058, 1.56, m["rust"], rot_deg=(90.0, 0.0, -1.0), verts=10)

    bpy.ops.wm.save_as_mainfile(filepath=str(BLEND_DIR / "menu_trailer_fuel.blend"))
    return baker.bake_current_scene_to_stack(
        SPRITE_DIR / "menu_trailer_fuel_stack.png",
        frame_w=152,
        frame_h=152,
        px_per_meter=baker.PX_PER_METER,
        slice_meters=slice_meters,
        desaturate=0.08,
        brightness=1.04,
        preview_path=PREVIEW_DIR / "preview_trailer_fuel_hi.png",
        preview_angles=(0.0, 6.0, -14.0),
        preview_scale=1,
    )


def build_trailer_tarp(*, slice_meters: float = baker.SLICE_METERS) -> dict:
    """Trailer 3: Draped canvas tarp over survival cargo + iron-caged ember brazier lantern."""
    clear_scene()
    m = create_palette()
    build_flatbed_base(m)

    # Under-crates peeking out at the front edge
    add_box("PeekCrateL", (-0.38, 0.96, 1.02), (0.66, 0.56, 0.52), m["wood"], rot_deg=(0.0, 0.0, 4.0))
    add_box("PeekCrateR", (0.36, 0.92, 0.98), (0.58, 0.54, 0.44), m["crate_olive"], rot_deg=(0.0, 0.0, -6.0))

    # Draped weathered canvas tarp over rectangular cargo bulk
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=(0.0, -0.04, 1.18))
    tarp = bpy.context.active_object
    tarp.name = "DrapedCanvasTarp"
    tarp.scale = (1.56, 1.98, 0.86)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    bev = tarp.modifiers.new("Bevel", "BEVEL")
    bev.width = 0.14
    bev.segments = 2
    bev.use_clamp_overlap = True
    sub = tarp.modifiers.new("Subd", "SUBSURF")
    sub.subdivision_type = "SIMPLE"
    sub.levels = 2
    sub.render_levels = 2
    bpy.ops.object.modifier_apply(modifier="Bevel")
    bpy.ops.object.modifier_apply(modifier="Subd")
    rng = random.Random(42)
    for v in tarp.data.vertices:
        if v.co.z > -0.35:
            fold = 0.032 * math.sin(v.co.y * 5.2 + v.co.x * 1.4) + 0.022 * math.cos(v.co.x * 6.0)
            v.co.x += fold * (0.42 if v.co.x > 0 else -0.42)
            v.co.z += fold * 0.48 + rng.uniform(-0.01, 0.01)
            if v.co.y > 0.05 and v.co.x < 0.25:
                v.co.z += 0.09
    tarp.data.update()
    tarp.data.materials.append(m["tarp"])

    # Stitched darker cloth patch & crisp taut cargo lash straps with steel buckles
    add_box("TarpPatch", (0.28, -0.26, 1.62), (0.58, 0.72, 0.055), m["tarp_patch"], rot_deg=(2.0, 4.0, -5.0), bevel=0.02)
    for sy in (-0.68, -0.04, 0.56):
        add_box(f"TarpRopeTop_{sy}", (0.0, sy, 1.66), (1.60, 0.07, 0.055), m["rope"])
        add_box(f"TarpBuckle_{sy}", (-0.36 if sy < 0 else 0.36, sy, 1.68), (0.12, 0.09, 0.04), m["steel_hi"])
        for sx in (-0.79, 0.79):
            add_box(f"TarpRopeSide_{sy}_{sx}", (sx, sy, 1.22), (0.06, 0.07, 0.88), m["rope"])

    # Signature storytelling prop: Rusted iron brazier/ember-core lantern cage ("文明最后的火种")
    bx, by = 0.0, -1.32
    add_cyl("EmberBase", (bx, by, 0.86), 0.30, 0.24, m["steel"], verts=14)
    add_cyl("EmberBaseRim", (bx, by, 0.98), 0.32, 0.045, m["steel_hi"], verts=14)
    add_cyl("EmberCore", (bx, by, 1.13), 0.21, 0.34, m["ember"], verts=14)
    add_cyl("EmberCap", (bx, by, 1.37), 0.32, 0.11, m["rust"], verts=14)
    add_cyl("EmberCapRim", (bx, by, 1.43), 0.26, 0.04, m["steel_hi"], verts=14)
    add_cyl("EmberChimney", (bx, by, 1.52), 0.11, 0.20, m["steel"], verts=10)
    for i in range(6):
        ang = i * (math.tau / 6.0)
        cx = bx + math.cos(ang) * 0.265
        cy = by + math.sin(ang) * 0.265
        add_box(f"EmberCage_{i}", (cx, cy, 1.13), (0.045, 0.045, 0.42), m["steel"])

    bpy.ops.wm.save_as_mainfile(filepath=str(BLEND_DIR / "menu_trailer_tarp.blend"))
    return baker.bake_current_scene_to_stack(
        SPRITE_DIR / "menu_trailer_tarp_stack.png",
        frame_w=152,
        frame_h=152,
        px_per_meter=baker.PX_PER_METER,
        slice_meters=slice_meters,
        desaturate=0.08,
        brightness=1.04,
        preview_path=PREVIEW_DIR / "preview_trailer_tarp_hi.png",
        preview_angles=(0.0, 6.0, -14.0),
        preview_scale=1,
    )


def build_hero_validation_only(target_slices: int | None = 36, preview_suffix: str = "36sl") -> dict:
    """Bake ONLY the Lead Off-Road Rig and update its single entry in menu_stacks_manifest.json."""
    meta = build_offroad_rig(target_slices=target_slices, preview_suffix=preview_suffix)
    mp = SPRITE_DIR / "menu_stacks_manifest.json"
    data = json.loads(mp.read_text(encoding="utf-8")) if mp.exists() else {}
    data["menu_offroad_rig"] = meta
    mp.write_text(json.dumps(data, indent=2, ensure_ascii=False), encoding="utf-8")
    return meta


def build_all_convoy(*, lead_slice_meters: float = 0.048, trailer_slice_meters: float = 0.048) -> dict[str, dict]:
    manifest = {
        "menu_offroad_rig": build_offroad_rig(target_slices=None, slice_meters=lead_slice_meters, preview_suffix="final"),
        "menu_trailer_crates": build_trailer_crates(slice_meters=trailer_slice_meters),
        "menu_trailer_fuel": build_trailer_fuel(slice_meters=trailer_slice_meters),
        "menu_trailer_tarp": build_trailer_tarp(slice_meters=trailer_slice_meters),
    }
    mp = SPRITE_DIR / "menu_stacks_manifest.json"
    data = json.loads(mp.read_text(encoding="utf-8")) if mp.exists() else {}
    data.update(manifest)
    mp.write_text(json.dumps(data, indent=2, ensure_ascii=False), encoding="utf-8")
    return manifest
