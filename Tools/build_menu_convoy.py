"""Build and bake EmberConvoy Main Menu hero convoy models in Blender 5.3.

Creates 4 detailed low-saturation wasteland models saved to Assets/blender/menu/
and bakes watertight Sprite Stack strips to Assets/Sprites/Menu/:
  1. menu_offroad_rig     - Battered riveted sheet-metal off-road vehicle
  2. menu_trailer_crates  - Flatbed cargo trailer loaded with crates & supplies
  3. menu_trailer_fuel    - Flatbed cargo trailer loaded with cistern & fuel drums
  4. menu_trailer_tarp    - Flatbed cargo trailer with draped tarp & ember lantern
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
    noise_scale: float = 4.5,
    mix_bias: float = 0.48,
    emission: tuple[float, float, float] | None = None,
    emission_strength: float = 0.0,
) -> bpy.types.Material:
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
    noise.inputs["Detail"].default_value = 6.0
    noise.inputs["Roughness"].default_value = 0.65

    ramp = nt.nodes.new("ShaderNodeValToRGB")
    ramp.color_ramp.elements[0].position = max(0.05, mix_bias - 0.18)
    ramp.color_ramp.elements[0].color = (*col_a, 1.0)
    ramp.color_ramp.elements[1].position = min(0.95, mix_bias + 0.18)
    ramp.color_ramp.elements[1].color = (*col_b, 1.0)

    nt.links.new(tex_coord.outputs["Object"], noise.inputs["Vector"])
    nt.links.new(noise.outputs["Fac"], ramp.inputs["Fac"])
    nt.links.new(ramp.outputs["Color"], bsdf.inputs["Base Color"])
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return mat


def create_palette() -> dict[str, bpy.types.Material]:
    return {
        # Weathered iron sheet metal (cool dusty slate-olive + rust patches)
        "sheet": make_weathered_mat("Mat_MenuSheet", (0.14, 0.15, 0.15), (0.24, 0.16, 0.12), roughness=0.80, metallic=0.45, noise_scale=2.8),
        # Patched riveted scrap plates (slightly darker worn gunmetal + oxide)
        "patch": make_weathered_mat("Mat_MenuPatch", (0.09, 0.10, 0.11), (0.20, 0.12, 0.09), roughness=0.74, metallic=0.55, noise_scale=3.8),
        # Corroded rust iron
        "rust": make_weathered_mat("Mat_MenuRust", (0.23, 0.11, 0.07), (0.13, 0.07, 0.05), roughness=0.88, metallic=0.35, noise_scale=5.2),
        # Heavy dark structural steel (frame, hitch, bars, bumpers)
        "steel": make_weathered_mat("Mat_MenuSteel", (0.06, 0.065, 0.075), (0.11, 0.11, 0.12), roughness=0.68, metallic=0.68, noise_scale=6.0),
        # Lighter worn steel trim / edges / rims
        "steel_hi": make_weathered_mat("Mat_MenuSteelHi", (0.20, 0.21, 0.22), (0.13, 0.13, 0.14), roughness=0.58, metallic=0.62, noise_scale=5.0),
        # Dusty rubber tires
        "tire": make_weathered_mat("Mat_MenuTire", (0.04, 0.04, 0.045), (0.09, 0.08, 0.07), roughness=0.92, metallic=0.0, noise_scale=8.0),
        # Dusty cracked armored windshield glass
        "glass": make_weathered_mat("Mat_MenuGlass", (0.07, 0.10, 0.12), (0.12, 0.15, 0.17), roughness=0.22, metallic=0.20, noise_scale=4.0),
        # Weathered timber planks & wooden supply crates
        "wood": make_weathered_mat("Mat_MenuWood", (0.20, 0.15, 0.10), (0.12, 0.09, 0.06), roughness=0.90, metallic=0.0, noise_scale=6.5),
        "crate_olive": make_weathered_mat("Mat_MenuCrateOlive", (0.13, 0.15, 0.10), (0.08, 0.09, 0.07), roughness=0.84, metallic=0.15, noise_scale=4.5),
        # Faded dusty canvas tarp & bedrolls
        "tarp": make_weathered_mat("Mat_MenuTarp", (0.22, 0.20, 0.16), (0.14, 0.13, 0.10), roughness=0.94, metallic=0.0, noise_scale=3.2),
        "tarp_patch": make_weathered_mat("Mat_MenuTarpPatch", (0.16, 0.14, 0.11), (0.11, 0.10, 0.08), roughness=0.94, metallic=0.0, noise_scale=5.0),
        # Fuel drums & jerrycans (muted wasteland hues, zero neon)
        "drum_rust": make_weathered_mat("Mat_MenuDrumRust", (0.26, 0.12, 0.08), (0.16, 0.08, 0.06), roughness=0.76, metallic=0.45, noise_scale=4.0),
        "drum_slate": make_weathered_mat("Mat_MenuDrumSlate", (0.11, 0.15, 0.16), (0.07, 0.09, 0.10), roughness=0.78, metallic=0.40, noise_scale=4.2),
        "drum_ochre": make_weathered_mat("Mat_MenuDrumOchre", (0.27, 0.20, 0.10), (0.16, 0.11, 0.07), roughness=0.80, metallic=0.35, noise_scale=4.0),
        "rope": make_weathered_mat("Mat_MenuRope", (0.16, 0.13, 0.09), (0.10, 0.08, 0.06), roughness=0.95, metallic=0.0, noise_scale=9.0),
        # Restrained warm lights (headlights, deep muted crimson taillights, warm molten ember brazier)
        "headlight": make_weathered_mat("Mat_MenuHeadlight", (0.95, 0.78, 0.46), (0.95, 0.78, 0.46), roughness=0.15, metallic=0.0, emission=(0.98, 0.80, 0.48), emission_strength=1.55),
        "taillight": make_weathered_mat("Mat_MenuTaillight", (0.68, 0.10, 0.05), (0.68, 0.10, 0.05), roughness=0.20, metallic=0.0, emission=(0.76, 0.11, 0.05), emission_strength=0.92),
        "ember": make_weathered_mat("Mat_MenuEmber", (0.86, 0.30, 0.06), (0.86, 0.30, 0.06), roughness=0.25, metallic=0.0, emission=(0.92, 0.33, 0.07), emission_strength=1.08),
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
    # Main tire
    add_cyl(f"{prefix}_Tire", (x, y, z), radius, width, mats["tire"], rot_deg=(0.0, 90.0, 0.0), verts=16)
    # Recessed rim hub
    add_cyl(f"{prefix}_Rim", (x + (0.04 if x > 0 else -0.04), y, z), radius * 0.56, width * 0.92, mats["steel_hi"], rot_deg=(0.0, 90.0, 0.0), verts=12)
    add_cyl(f"{prefix}_Cap", (x + (0.07 if x > 0 else -0.07), y, z), radius * 0.24, width * 0.90, mats["rust"], rot_deg=(0.0, 90.0, 0.0), verts=8)
    # Subtle tread lugs for rich pixel silhouette
    for i in range(8):
        ang = i * (math.tau / 8.0)
        ly = y + math.cos(ang) * (radius * 0.96)
        lz = z + math.sin(ang) * (radius * 0.96)
        add_box(f"{prefix}_Lug{i}", (x, ly, lz), (width * 0.88, 0.07, 0.07), mats["tire"], rot_deg=(math.degrees(ang), 0.0, 0.0))


def build_offroad_rig() -> dict:
    """Build battered rusted sheet-metal off-road survivor vehicle facing +Y."""
    clear_scene()
    m = create_palette()

    # ---- 1. Undercarriage, ladder frame & axles ----
    for sx in (-0.54, 0.54):
        add_box(f"FrameRail_{sx}", (sx, -0.05, 0.42), (0.14, 4.10, 0.16), m["steel"])
    for cy in (-1.65, -0.70, 0.30, 1.35, 1.98):
        add_box(f"CrossMember_{cy}", (0.0, cy, 0.40), (1.35, 0.14, 0.13), m["steel"])
    # Axles & differentials
    add_cyl("AxleFront", (0.0, 1.28, 0.46), 0.08, 1.88, m["steel"], rot_deg=(0.0, 90.0, 0.0), verts=10)
    add_cyl("AxleRear", (0.0, -1.25, 0.46), 0.08, 1.88, m["steel"], rot_deg=(0.0, 90.0, 0.0), verts=10)
    add_cyl("DiffFront", (0.12, 1.28, 0.46), 0.18, 0.26, m["rust"], rot_deg=(90.0, 0.0, 0.0), verts=10)
    add_cyl("DiffRear", (-0.10, -1.25, 0.46), 0.20, 0.28, m["rust"], rot_deg=(90.0, 0.0, 0.0), verts=10)
    # Skid plate under front nose
    add_box("SkidPlate", (0.0, 1.72, 0.36), (0.96, 0.62, 0.08), m["rust"], rot_deg=(-22.0, 0.0, 0.0))

    # ---- 2. Four chunky mud tires ----
    for sx in (-0.98, 0.98):
        add_wheel(f"WheelF_{sx}", sx, 1.28, radius=0.47, width=0.38, mats=m)
        add_wheel(f"WheelR_{sx}", sx, -1.25, radius=0.49, width=0.40, mats=m)

    # ---- 3. Lower riveted sheet-metal body tub & flared wheel arches ----
    # Main body lower tub (spans from nose Y=+1.95 to tailgate Y=-2.02)
    add_box("BodyTub", (0.0, -0.04, 0.88), (1.68, 3.88, 0.66), m["sheet"], bevel=0.05)
    # Slightly narrower sculpted hood section
    add_box("HoodMain", (0.0, 1.22, 1.16), (1.44, 1.48, 0.32), m["sheet"], bevel=0.05)
    # Asymmetric bolted scrap patch plates on hood & sides (battered iron aesthetic)
    add_box("HoodPatchL", (-0.30, 1.32, 1.33), (0.64, 0.82, 0.05), m["patch"], rot_deg=(0.0, 0.0, 3.5))
    add_box("HoodPatchR", (0.36, 1.05, 1.33), (0.48, 0.52, 0.045), m["rust"], rot_deg=(0.0, 0.0, -2.5))
    # Exposed air intake scoop / filter box on hood
    add_box("HoodScoop", (-0.06, 1.12, 1.41), (0.46, 0.56, 0.16), m["steel"], bevel=0.03)
    add_box("HoodScoopGrille", (-0.06, 1.40, 1.41), (0.36, 0.06, 0.10), m["rust"])

    # Front & rear flared fenders over wheels
    for sx in (-0.94, 0.94):
        add_box(f"FenderF_{sx}", (sx, 1.28, 1.04), (0.36, 1.04, 0.18), m["rust" if sx < 0 else "patch"], bevel=0.03)
        add_box(f"FenderR_{sx}", (sx, -1.25, 1.06), (0.38, 1.10, 0.18), m["patch" if sx < 0 else "rust"], bevel=0.03)
        # Welded side rock sliders / running boards
        add_box(f"RockSlider_{sx}", (sx * 0.96, 0.02, 0.50), (0.24, 1.46, 0.11), m["steel"])
        # Side door welded sheet-metal armor panels
        add_box(f"DoorPatch_{sx}", (sx * 0.90, 0.04, 0.96), (0.08, 1.32, 0.52), m["patch" if sx > 0 else "rust"], rot_deg=(0.0, 0.0, 1.2 if sx > 0 else -1.0))

    # ---- 4. Front grille, heavy bullbar & twin halogen headlights ----
    add_box("FrontBumper", (0.0, 2.08, 0.62), (1.96, 0.26, 0.22), m["steel"], bevel=0.03)
    # Slightly crooked reinforced bash plate on bumper
    add_box("BullbarCenter", (0.0, 2.22, 0.88), (1.16, 0.12, 0.42), m["rust"], rot_deg=(8.0, 0.0, 1.5))
    for sx in (-0.64, -0.30, 0.30, 0.64):
        add_box(f"BullbarPost_{sx}", (sx, 2.20, 0.92), (0.09, 0.11, 0.58), m["steel"], rot_deg=(10.0, 0.0, 0.0))
    add_box("BullbarTopRail", (0.0, 2.24, 1.18), (1.56, 0.09, 0.09), m["steel_hi"])
    # Radiator grille & slats
    add_box("RadiatorGrille", (0.0, 1.94, 0.96), (1.10, 0.10, 0.38), m["steel"])
    for gx in (-0.36, -0.18, 0.0, 0.18, 0.36):
        add_box(f"GrilleBar_{gx}", (gx, 1.98, 0.96), (0.05, 0.06, 0.34), m["steel_hi"])
    # Twin round inset warm headlights
    for sx in (-0.64, 0.64):
        add_cyl(f"HeadlightRing_{sx}", (sx, 1.95, 1.00), 0.17, 0.14, m["steel"], rot_deg=(90.0, 0.0, 0.0), verts=12)
        add_cyl(f"HeadlightLens_{sx}", (sx, 2.01, 1.00), 0.13, 0.10, m["headlight"], rot_deg=(90.0, 0.0, 0.0), verts=12)

    # ---- 5. Armored cabin, windshield with protective slats, & boxy rear utility shell ----
    # Cabin upper greenhouse (Y from -1.86 to +0.52)
    add_box("CabinGlassCore", (0.0, -0.58, 1.50), (1.46, 2.18, 0.54), m["glass"], bevel=0.04)
    # Solid metal roof slab
    add_box("CabinRoof", (0.0, -0.66, 1.80), (1.58, 2.28, 0.14), m["sheet"], bevel=0.04)
    # Welded roof patch
    add_box("RoofPatch", (0.22, -0.25, 1.88), (0.68, 0.78, 0.045), m["rust"], rot_deg=(0.0, 0.0, -4.0))
    # Thick armored A/B/C/D pillars
    for sx in (-0.72, 0.72):
        add_box(f"APillar_{sx}", (sx, 0.44, 1.50), (0.14, 0.16, 0.58), m["sheet"], rot_deg=(-16.0, 0.0, 0.0))
        add_box(f"BPillar_{sx}", (sx, -0.35, 1.50), (0.14, 0.16, 0.58), m["sheet"])
        add_box(f"CPillar_{sx}", (sx, -1.12, 1.50), (0.15, 0.24, 0.58), m["patch"])
        add_box(f"DPillar_{sx}", (sx, -1.78, 1.50), (0.16, 0.22, 0.58), m["sheet"])
        # Welded metal cargo window cover on rear half
        add_box(f"RearSideSheet_{sx}", (sx * 1.02, -1.44, 1.50), (0.09, 0.78, 0.52), m["patch"])
    # Sloped dark windshield plane clearly visible from top-down + armored slat bars
    add_box("WindshieldSlope", (0.0, 0.56, 1.56), (1.38, 0.46, 0.09), m["glass"], rot_deg=(-46.0, 0.0, 0.0))
    add_box("WindshieldVisor", (0.0, 0.46, 1.79), (1.52, 0.22, 0.07), m["rust"], rot_deg=(-14.0, 0.0, 0.0))
    for wx in (-0.42, 0.0, 0.42):
        add_box(f"WindshieldBar_{wx}", (wx, 0.58, 1.57), (0.05, 0.44, 0.05), m["steel"], rot_deg=(-46.0, 0.0, 0.0))
    # Faint warm dash/cabin ember hint behind glass
    add_box("CabinGlowHint", (-0.18, 0.15, 1.36), (0.42, 0.22, 0.14), m["ember"])

    # Snorkel / exhaust stack along right A-pillar
    add_cyl("SnorkelPipe", (0.86, 0.52, 1.44), 0.07, 0.88, m["rust"], rot_deg=(-10.0, 0.0, 0.0), verts=10)
    add_box("SnorkelHead", (0.86, 0.45, 1.88), (0.16, 0.20, 0.14), m["steel"])

    # ---- 6. Welded Roof Rack & Survival Gear ----
    for sx in (-0.68, 0.68):
        add_box(f"RackSide_{sx}", (sx, -0.78, 1.98), (0.07, 1.86, 0.07), m["steel"])
    for ry in (-1.68, -1.08, -0.48, 0.12):
        add_box(f"RackCross_{ry}", (0.0, ry, 1.94), (1.42, 0.06, 0.06), m["steel"])
    # Spare tire strapped onto rear of roof rack
    add_cyl("RoofSpareTire", (-0.18, -1.16, 2.04), 0.40, 0.24, m["tire"], verts=14)
    add_cyl("RoofSpareRim", (-0.18, -1.16, 2.05), 0.21, 0.26, m["rust"], verts=10)
    # Rolled dusty canvas bedroll & battered supply box on roof rack
    add_cyl("RoofBedroll", (0.36, -0.46, 2.04), 0.17, 0.82, m["tarp"], rot_deg=(0.0, 0.0, 8.0), verts=10)
    add_box("RoofToolbox", (-0.28, -0.26, 2.02), (0.56, 0.48, 0.22), m["crate_olive"], rot_deg=(0.0, 0.0, -5.0))
    add_box("RoofJerrycan", (0.42, -1.24, 2.02), (0.28, 0.42, 0.22), m["drum_rust"], rot_deg=(0.0, 0.0, 4.0))

    # ---- 7. Rear bumper, dim taillights, rear jerrycan & heavy tow hitch ----
    add_box("RearBumper", (0.0, -2.06, 0.62), (1.84, 0.22, 0.22), m["steel"], bevel=0.02)
    for sx in (-0.68, 0.68):
        add_box(f"Taillight_{sx}", (sx, -2.02, 0.94), (0.20, 0.08, 0.14), m["taillight"])
    add_box("RearJerrycan", (0.54, -2.06, 1.24), (0.36, 0.20, 0.46), m["drum_rust"])
    # Heavy rear tow hitch clevis (connects to Trailer 1)
    add_box("RearHitchStem", (0.0, -2.22, 0.56), (0.24, 0.34, 0.14), m["steel"])
    add_cyl("RearHitchPin", (0.0, -2.32, 0.58), 0.09, 0.24, m["steel_hi"], verts=10)

    BLEND_DIR.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(BLEND_DIR / "menu_offroad_rig.blend"))

    return baker.bake_current_scene_to_stack(
        SPRITE_DIR / "menu_offroad_rig_stack.png",
        frame_w=88,
        frame_h=88,
        desaturate=0.14,
        brightness=1.10,
        preview_path=PREVIEW_DIR / "preview_offroad_rig.png",
        preview_angles=(0.0, 6.0, -14.0),
    )


def build_flatbed_base(m: dict[str, bpy.types.Material]) -> None:
    """Shared rugged twin-axle wasteland flatbed cargo trailer base facing +Y."""
    # Main longitudinal steel I-beams
    for sx in (-0.66, 0.66):
        add_box(f"BedBeam_{sx}", (sx, -0.10, 0.46), (0.14, 2.95, 0.16), m["steel"])
    # A-frame tow tongue extending forward (+Y) to connect to vehicle ahead
    add_box("TongueL", (-0.34, 1.56, 0.48), (0.11, 0.88, 0.11), m["steel"], rot_deg=(0.0, 0.0, -28.0))
    add_box("TongueR", (0.34, 1.56, 0.48), (0.11, 0.88, 0.11), m["steel"], rot_deg=(0.0, 0.0, 28.0))
    add_box("TongueCenter", (0.0, 1.72, 0.48), (0.14, 0.62, 0.12), m["steel"])
    add_cyl("HitchRing", (0.0, 1.98, 0.48), 0.13, 0.10, m["steel_hi"], verts=10)

    # Rear hitch stem for chaining the next trailer
    add_box("RearHitch", (0.0, -1.70, 0.48), (0.18, 0.30, 0.12), m["steel"])
    add_cyl("RearPin", (0.0, -1.80, 0.50), 0.07, 0.20, m["steel_hi"], verts=8)

    # Twin axles & 4 rugged trailer tires
    for ay in (-0.72, 0.32):
        add_cyl(f"Axle_{ay}", (0.0, ay, 0.38), 0.07, 1.84, m["steel"], rot_deg=(0.0, 90.0, 0.0), verts=8)
        for sx in (-0.94, 0.94):
            add_wheel(f"TrWheel_{sx}_{ay}", sx, ay, radius=0.38, width=0.30, mats=m)

    # Side wheel fenders
    for sx in (-0.94, 0.94):
        add_box(f"TrFender_{sx}", (sx, -0.20, 0.82), (0.32, 1.92, 0.10), m["rust"], bevel=0.02)

    # Flatbed steel rim + individual weathered timber deck planks
    add_box("DeckFrame", (0.0, -0.10, 0.62), (1.76, 3.00, 0.14), m["steel"])
    for idx in range(11):
        py = -1.44 + idx * 0.27
        plank_mat = m["wood"] if idx % 3 != 1 else m["patch"]
        add_box(f"DeckPlank_{idx}", (0.0, py, 0.72), (1.64, 0.23, 0.08), plank_mat)

    # Low battered side rails & corner stakes
    for sx in (-0.84, 0.84):
        add_box(f"SideRail_{sx}", (sx, -0.10, 0.96), (0.08, 2.94, 0.08), m["rust"])
        for sy in (-1.52, -0.58, 0.38, 1.32):
            add_box(f"Stake_{sx}_{sy}", (sx, sy, 0.86), (0.09, 0.09, 0.36), m["steel"])
    # Front headboard rail
    add_box("FrontBoard", (0.0, 1.34, 0.94), (1.72, 0.09, 0.36), m["patch"])
    # Dim red rear marker lights
    for sx in (-0.66, 0.66):
        add_box(f"TrTail_{sx}", (sx, -1.62, 0.64), (0.16, 0.07, 0.10), m["taillight"])


def build_trailer_crates() -> dict:
    """Trailer 1: Wooden & steel supply crates, strapped boxes, spare tire & cable reel."""
    clear_scene()
    m = create_palette()
    build_flatbed_base(m)

    # Large main timber supply crate (slightly angled for lived-in feel)
    add_box("BigCrate", (-0.16, 0.42, 1.18), (1.02, 1.12, 0.86), m["wood"], rot_deg=(0.0, 0.0, 3.5), bevel=0.03)
    # Reinforcement ribs on big crate
    for dy in (-0.42, 0.0, 0.42):
        add_box(f"CrateRib_{dy}", (-0.16, 0.42 + dy, 1.19), (1.06, 0.10, 0.88), m["steel"], rot_deg=(0.0, 0.0, 3.5))

    # Olive-drab steel ammo/supply chest beside it
    add_box("OliveChest", (0.48, 0.56, 1.04), (0.46, 0.86, 0.56), m["crate_olive"], rot_deg=(0.0, 0.0, -4.0), bevel=0.02)

    # Rear stacked crates
    add_box("RearCrateL", (-0.34, -0.76, 1.08), (0.76, 0.88, 0.66), m["wood"], rot_deg=(0.0, 0.0, -5.0), bevel=0.02)
    add_box("RearCrateR", (0.40, -0.72, 1.02), (0.64, 0.82, 0.54), m["patch"], rot_deg=(0.0, 0.0, 6.0), bevel=0.02)
    # Top smaller crate lashed above rear stack
    add_box("TopCrate", (-0.12, -0.70, 1.56), (0.74, 0.68, 0.42), m["crate_olive"], rot_deg=(0.0, 0.0, 9.0), bevel=0.02)

    # Coiled cable/hose spool & spare tire wedged at rear
    add_cyl("CableSpool", (0.44, -1.26, 1.06), 0.28, 0.44, m["rope"], rot_deg=(0.0, 90.0, 15.0), verts=12)
    add_cyl("SpareWheel", (-0.28, -1.32, 0.90), 0.36, 0.24, m["tire"], rot_deg=(12.0, 0.0, 0.0), verts=14)
    add_cyl("SpareHub", (-0.28, -1.32, 0.91), 0.18, 0.25, m["rust"], rot_deg=(12.0, 0.0, 0.0), verts=10)

    # Cargo tie-down straps crossing over crates
    for sy in (-0.72, 0.36):
        add_box(f"StrapTop_{sy}", (0.0, sy, 1.66 if sy < 0 else 1.63), (1.66, 0.08, 0.06), m["rope"])
        for sx in (-0.82, 0.82):
            add_box(f"StrapSide_{sy}_{sx}", (sx, sy, 1.24), (0.06, 0.08, 0.78), m["rope"])

    bpy.ops.wm.save_as_mainfile(filepath=str(BLEND_DIR / "menu_trailer_crates.blend"))
    return baker.bake_current_scene_to_stack(
        SPRITE_DIR / "menu_trailer_crates_stack.png",
        frame_w=76,
        frame_h=76,
        desaturate=0.14,
        brightness=1.10,
        preview_path=PREVIEW_DIR / "preview_trailer_crates.png",
        preview_angles=(0.0, 6.0, -14.0),
    )


def build_trailer_fuel() -> dict:
    """Trailer 2: Horizontal salvaged cistern tank, ribbed fuel drums & jerrycans."""
    clear_scene()
    m = create_palette()
    build_flatbed_base(m)

    # Horizontal weathered fuel/water cistern tank on rear half
    add_cyl("FuelCistern", (0.0, -0.58, 1.26), 0.56, 1.54, m["drum_slate"], rot_deg=(90.0, 0.0, 0.0), verts=16)
    # Tank end caps & steel mounting hoops
    for ty in (-1.34, 0.18):
        add_cyl(f"TankCap_{ty}", (0.0, ty, 1.26), 0.50, 0.10, m["rust"], rot_deg=(90.0, 0.0, 0.0), verts=14)
    for ty in (-1.04, -0.14):
        add_cyl(f"TankBand_{ty}", (0.0, ty, 1.26), 0.59, 0.10, m["steel"], rot_deg=(90.0, 0.0, 0.0), verts=16)
        add_box(f"TankSaddle_{ty}", (0.0, ty, 0.84), (1.28, 0.14, 0.24), m["steel"])
    # Top filler hatch & pressure valve pipe
    add_cyl("TankHatch", (0.0, -0.56, 1.84), 0.20, 0.14, m["steel_hi"], verts=12)
    add_cyl("TankPipe", (0.36, -0.44, 1.72), 0.06, 0.52, m["rust"], rot_deg=(90.0, 0.0, 0.0), verts=8)

    # Three upright ribbed 55-gallon fuel drums at front half
    drums = [
        (-0.44, 0.78, m["drum_rust"]),
        (0.24, 0.86, m["drum_ochre"]),
        (0.46, 0.34, m["drum_rust"]),
    ]
    for idx, (dx, dy, dmat) in enumerate(drums):
        add_cyl(f"Drum_{idx}", (dx, dy, 1.18), 0.30, 0.88, dmat, verts=14)
        for rz in (0.98, 1.38):
            add_cyl(f"DrumRib_{idx}_{rz}", (dx, dy, rz), 0.325, 0.06, m["steel"], verts=14)
        add_cyl(f"DrumCap_{idx}", (dx + 0.10, dy + 0.08, 1.63), 0.05, 0.06, m["steel_hi"], verts=8)

    # Extra jerrycans tucked alongside the cistern
    add_box("SideCanL", (-0.64, 0.26, 1.00), (0.24, 0.42, 0.48), m["crate_olive"], rot_deg=(0.0, 0.0, 5.0))
    add_box("SideCanR", (0.64, -1.16, 0.96), (0.22, 0.38, 0.42), m["drum_ochre"], rot_deg=(0.0, 0.0, -8.0))
    # Salvaged steel conduit pipes lashed along left rail
    add_cyl("PipeA", (-0.70, -0.48, 1.08), 0.07, 1.76, m["steel_hi"], rot_deg=(90.0, 0.0, 2.0), verts=8)
    add_cyl("PipeB", (-0.62, -0.52, 1.20), 0.06, 1.56, m["rust"], rot_deg=(90.0, 0.0, -1.0), verts=8)

    bpy.ops.wm.save_as_mainfile(filepath=str(BLEND_DIR / "menu_trailer_fuel.blend"))
    return baker.bake_current_scene_to_stack(
        SPRITE_DIR / "menu_trailer_fuel_stack.png",
        frame_w=76,
        frame_h=76,
        desaturate=0.14,
        brightness=1.10,
        preview_path=PREVIEW_DIR / "preview_trailer_fuel.png",
        preview_angles=(0.0, 6.0, -14.0),
    )


def build_trailer_tarp() -> dict:
    """Trailer 3: Mounded survival cargo under a draped canvas tarp + glowing ember lantern."""
    clear_scene()
    m = create_palette()
    build_flatbed_base(m)

    # Under-crates peeking out at the front edge
    add_box("PeekCrateL", (-0.38, 0.96, 1.02), (0.66, 0.56, 0.52), m["wood"], rot_deg=(0.0, 0.0, 4.0))
    add_box("PeekCrateR", (0.36, 0.92, 0.98), (0.58, 0.54, 0.44), m["crate_olive"], rot_deg=(0.0, 0.0, -6.0))

    # Draped weathered canvas tarp over rectangular stacked cargo (distinct flat-topped crate silhouette under cloth)
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=(0.0, -0.04, 1.18))
    tarp = bpy.context.active_object
    tarp.name = "DrapedCanvasTarp"
    tarp.scale = (1.56, 1.98, 0.86)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    sub = tarp.modifiers.new("Subd", "SUBSURF")
    sub.subdivision_type = "SIMPLE"
    sub.levels = 2
    sub.render_levels = 2
    bev = tarp.modifiers.new("Bevel", "BEVEL")
    bev.width = 0.14
    bev.segments = 2
    bev.use_clamp_overlap = True
    bpy.ops.object.modifier_apply(modifier="Bevel")
    bpy.ops.object.modifier_apply(modifier="Subd")
    rng = random.Random(42)
    for v in tarp.data.vertices:
        if v.co.z > -0.35:
            # Gentle cloth folds & uneven cargo bulk underneath
            fold = 0.038 * math.sin(v.co.y * 5.5 + v.co.x * 1.4) + 0.025 * math.cos(v.co.x * 6.5)
            v.co.x += fold * (0.45 if v.co.x > 0 else -0.45)
            v.co.z += fold * 0.55 + rng.uniform(-0.015, 0.015)
            # Slightly higher cargo step toward front-left under the tarp
            if v.co.y > 0.05 and v.co.x < 0.25:
                v.co.z += 0.10
    tarp.data.update()
    tarp.data.materials.append(m["tarp"])

    # Patched darker cloth section stitched onto tarp
    add_box("TarpPatch", (0.28, -0.26, 1.62), (0.58, 0.72, 0.06), m["tarp_patch"], rot_deg=(2.0, 4.0, -5.0), bevel=0.02)

    # Criss-cross lash ropes securing the tarp
    for sy in (-0.68, -0.04, 0.56):
        add_box(f"TarpRopeTop_{sy}", (0.0, sy, 1.66), (1.60, 0.07, 0.06), m["rope"])
        for sx in (-0.79, 0.79):
            add_box(f"TarpRopeSide_{sy}_{sx}", (sx, sy, 1.22), (0.06, 0.07, 0.88), m["rope"])

    # Signature storytelling prop: Rusted iron brazier/ember-core heater cage on rear deck ("文明最后的火种")
    bx, by = 0.0, -1.32
    add_cyl("EmberBase", (bx, by, 0.86), 0.30, 0.24, m["steel"], verts=12)
    add_cyl("EmberCore", (bx, by, 1.12), 0.21, 0.34, m["ember"], verts=12)
    add_cyl("EmberCap", (bx, by, 1.36), 0.31, 0.12, m["rust"], verts=12)
    add_cyl("EmberChimney", (bx, by, 1.50), 0.11, 0.20, m["steel"], verts=10)
    # Protective vertical cage bars around the glowing ember core
    for i in range(6):
        ang = i * (math.tau / 6.0)
        cx = bx + math.cos(ang) * 0.26
        cy = by + math.sin(ang) * 0.26
        add_box(f"EmberCage_{i}", (cx, cy, 1.12), (0.05, 0.05, 0.44), m["steel"])

    bpy.ops.wm.save_as_mainfile(filepath=str(BLEND_DIR / "menu_trailer_tarp.blend"))
    return baker.bake_current_scene_to_stack(
        SPRITE_DIR / "menu_trailer_tarp_stack.png",
        frame_w=76,
        frame_h=76,
        desaturate=0.14,
        brightness=1.10,
        preview_path=PREVIEW_DIR / "preview_trailer_tarp.png",
        preview_angles=(0.0, 6.0, -14.0),
    )


def build_all_convoy() -> dict[str, dict]:
    manifest = {
        "menu_offroad_rig": build_offroad_rig(),
        "menu_trailer_crates": build_trailer_crates(),
        "menu_trailer_fuel": build_trailer_fuel(),
        "menu_trailer_tarp": build_trailer_tarp(),
    }
    return manifest
