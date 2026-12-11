"""Blender 5.3 High-bit Pixel Art Sprite-Stacking Baker for EmberConvoy Main Menu.

Slices Blender 3D models into horizontal watertight Z-wafers using per-object
bmesh.ops.bisect_plane, renders each wafer with clean, decoupled EEVEE top-down
lighting (no double-darkening or muddy dusk tint baked into the asset), applies
gentle height AO, crisp directional wall sculpting, and subtle lit-edge highlights,
and packs all slices into a horizontal sprite-stack strip PNG.
"""

from __future__ import annotations

import math
import struct
import tempfile
import zlib
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils import Vector

PX_PER_METER = 29.0  # 2x linear precision vs v1 (14.5 px/m) for High-bit Pixel Art
BASE_LOGICAL_PX_PER_METER = 14.5
SLICE_METERS = 0.047  # Ensures layer_step <= 0.99 native px (eliminates 1.44px stair-stepping gaps)
ELEVATION_RATIO = 0.725  # Preserves exact v1 vertical 3D projection height (~46 deg top-down stack ratio)

# Clean top-right key light direction in screen space (+X right, +Y down)
LIGHT_2D = np.array([0.55, -0.835], dtype=np.float32)
LIGHT_2D /= np.linalg.norm(LIGHT_2D)


def write_png(path: Path | str, rgba: np.ndarray) -> None:
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)

    def chunk(tag: bytes, data: bytes) -> bytes:
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)

    h, w, _ = rgba.shape
    raw = b"".join(b"\x00" + row.tobytes() for row in rgba)
    png_bytes = (
        b"\x89PNG\r\n\x1a\n"
        + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0))
        + chunk(b"IDAT", zlib.compress(raw, 9))
        + chunk(b"IEND", b"")
    )
    path.write_bytes(png_bytes)


def _compute_world_bounds(mesh_objs: list[bpy.types.Object]) -> tuple[Vector, Vector]:
    min_v = Vector((1e9, 1e9, 1e9))
    max_v = Vector((-1e9, -1e9, -1e9))
    for obj in mesh_objs:
        for c in obj.bound_box:
            wc = obj.matrix_world @ Vector(c)
            min_v.x = min(min_v.x, wc.x)
            min_v.y = min(min_v.y, wc.y)
            min_v.z = min(min_v.z, wc.z)
            max_v.x = max(max_v.x, wc.x)
            max_v.y = max(max_v.y, wc.y)
            max_v.z = max(max_v.z, wc.z)
    return min_v, max_v


def _setup_clean_studio_lighting_and_camera(
    scene: bpy.types.Scene,
    frame_w: int,
    frame_h: int,
    ortho_scale: float,
) -> bpy.types.Object:
    """Clean, decoupled studio lighting so assets have clear value/material separation before scene dusk grading."""
    for obj in list(bpy.data.objects):
        if obj.type in {"LIGHT", "CAMERA"}:
            bpy.data.objects.remove(obj, do_unlink=True)

    world = scene.world
    if world is None:
        world = bpy.data.worlds.new("MenuStackWorld")
        scene.world = world
    world.use_nodes = True
    nt = world.node_tree
    nt.nodes.clear()
    bg = nt.nodes.new("ShaderNodeBackground")
    # Clean cool-neutral skylight fill so dark armor & glass keep readable value structure
    bg.inputs["Color"].default_value = (0.36, 0.39, 0.46, 1.0)
    bg.inputs["Strength"].default_value = 0.82
    out = nt.nodes.new("ShaderNodeOutputWorld")
    nt.links.new(bg.outputs["Background"], out.inputs["Surface"])

    # Warm-neutral directional key sun from upper-right-high (grounded metallic contrast, never washed out)
    key_data = bpy.data.lights.new("StudioKey", type="SUN")
    key_data.energy = 2.65
    key_data.color = (1.0, 0.91, 0.82)
    key_data.angle = math.radians(14.0)
    key_obj = bpy.data.objects.new("StudioKey", key_data)
    scene.collection.objects.link(key_obj)
    key_obj.rotation_euler = (math.radians(32.0), math.radians(-24.0), math.radians(-28.0))

    # Cool subtle rim/fill from opposite side to separate dark silhouettes & bevels
    fill_data = bpy.data.lights.new("StudioRim", type="SUN")
    fill_data.energy = 0.92
    fill_data.color = (0.70, 0.78, 0.93)
    fill_data.angle = math.radians(32.0)
    fill_obj = bpy.data.objects.new("StudioRim", fill_data)
    scene.collection.objects.link(fill_obj)
    fill_obj.rotation_euler = (math.radians(-40.0), math.radians(28.0), math.radians(152.0))

    cam_data = bpy.data.cameras.new("StackCam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = ortho_scale
    cam_data.clip_start = 0.1
    cam_data.clip_end = 100.0
    cam_obj = bpy.data.objects.new("StackCam", cam_data)
    scene.collection.objects.link(cam_obj)
    cam_obj.location = (0.0, 0.0, 25.0)
    cam_obj.rotation_euler = (0.0, 0.0, 0.0)
    scene.camera = cam_obj

    scene.render.engine = "BLENDER_EEVEE"
    scene.render.film_transparent = True
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.resolution_x = frame_w
    scene.render.resolution_y = frame_h
    scene.render.resolution_percentage = 100
    scene.render.filter_size = 0.01  # Crisp pixel-art boundaries, zero blur
    if hasattr(scene, "eevee"):
        if hasattr(scene.eevee, "taa_render_samples"):
            scene.eevee.taa_render_samples = 8
        if hasattr(scene.eevee, "use_shadows"):
            scene.eevee.use_shadows = False

    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    scene.view_settings.exposure = 0.0
    scene.view_settings.gamma = 1.0
    return cam_obj


def _evaluate_source_meshes(
    scene: bpy.types.Scene,
    mesh_objs: list[bpy.types.Object],
    center_xy: tuple[float, float],
    z_floor: float,
    yaw_deg: float = 0.0,
    scale_mul: float = 1.0,
) -> list[tuple[bmesh.types.BMesh, list[bpy.types.Material | None], float, float]]:
    """Evaluate all meshes in world space, centered on XY and grounded on Z=0, split by material."""
    depsgraph = bpy.context.evaluated_depsgraph_get()
    cx, cy = center_xy
    yaw_rad = math.radians(yaw_deg)
    cos_y, sin_y = math.cos(yaw_rad), math.sin(yaw_rad)

    prepared: list[tuple[bmesh.types.BMesh, list[bpy.types.Material | None], float, float]] = []

    for obj in mesh_objs:
        eval_obj = obj.evaluated_get(depsgraph)
        me = eval_obj.to_mesh()
        if me is None or len(me.polygons) == 0:
            if me is not None:
                eval_obj.to_mesh_clear()
            continue

        mats = list(obj.data.materials) if len(obj.data.materials) > 0 else [None]
        mat_indices = set(p.material_index for p in me.polygons)

        for m_idx in mat_indices:
            bm = bmesh.new()
            bm.from_mesh(me)

            if len(mat_indices) > 1:
                del_faces = [f for f in bm.faces if f.material_index != m_idx]
                if del_faces:
                    bmesh.ops.delete(bm, geom=del_faces, context="FACES")

            if len(bm.faces) == 0:
                bm.free()
                continue

            mw = obj.matrix_world
            z_lo_obj = 1e9
            z_hi_obj = -1e9
            for v in bm.verts:
                w = mw @ v.co
                lx = (w.x - cx) * scale_mul
                ly = (w.y - cy) * scale_mul
                lz = (w.z - z_floor) * scale_mul
                rx = lx * cos_y - ly * sin_y
                ry = lx * sin_y + ly * cos_y
                v.co = Vector((rx, ry, lz))
                if lz < z_lo_obj:
                    z_lo_obj = lz
                if lz > z_hi_obj:
                    z_hi_obj = lz

            for f in bm.faces:
                f.material_index = 0

            mat = mats[m_idx] if m_idx < len(mats) else None
            prepared.append((bm, [mat], z_lo_obj, z_hi_obj))

        eval_obj.to_mesh_clear()

    return prepared


def _slice_bmesh_wafer(src_bm: bmesh.types.BMesh, z_lo: float, z_hi: float) -> bpy.types.Mesh | None:
    bm = src_bm.copy()

    geom = bm.verts[:] + bm.edges[:] + bm.faces[:]
    if not geom:
        bm.free()
        return None

    bmesh.ops.bisect_plane(
        bm,
        geom=geom,
        dist=1e-5,
        plane_co=(0.0, 0.0, z_hi),
        plane_no=(0.0, 0.0, 1.0),
        use_snap_center=False,
        clear_outer=True,
        clear_inner=False,
    )

    top_edges = [
        e for e in bm.edges
        if e.is_boundary and abs(e.verts[0].co.z - z_hi) < 2e-4 and abs(e.verts[1].co.z - z_hi) < 2e-4
    ]
    if top_edges:
        try:
            bmesh.ops.holes_fill(bm, edges=top_edges, sides=0)
        except Exception:
            try:
                bmesh.ops.contextual_create(bm, geom=top_edges)
            except Exception:
                pass

    geom2 = bm.verts[:] + bm.edges[:] + bm.faces[:]
    if geom2:
        bmesh.ops.bisect_plane(
            bm,
            geom=geom2,
            dist=1e-5,
            plane_co=(0.0, 0.0, z_lo),
            plane_no=(0.0, 0.0, 1.0),
            use_snap_center=False,
            clear_outer=False,
            clear_inner=True,
        )

    if len(bm.faces) == 0:
        bm.free()
        return None

    for f in bm.faces:
        if f.normal.z < -0.9 and abs(f.calc_center_median().z - z_hi) < 2e-3:
            f.normal_flip()

    mesh = bpy.data.meshes.new("SliceTemp")
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    return mesh


def _postprocess_stack_slices(
    raw_slices: list[np.ndarray],
    desaturate: float = 0.08,
    brightness: float = 1.04,
    alpha_threshold: int = 92,
) -> list[np.ndarray]:
    """Decoupled High-bit Pixel Art shading: clean volume, gentle height AO, crisp lit-edge readability."""
    num_slices = len(raw_slices)
    processed: list[np.ndarray] = []

    opaques = [s[:, :, 3] >= alpha_threshold for s in raw_slices]

    for k, raw in enumerate(raw_slices):
        h, w, _ = raw.shape
        opaque = opaques[k]
        if not np.any(opaque):
            processed.append(np.zeros((h, w, 4), dtype=np.uint8))
            continue

        rgb = raw[:, :, :3].astype(np.float32) / 255.0
        above = opaques[k + 1] if k + 1 < num_slices else np.zeros_like(opaque)
        exposed_top = opaque & (~above)

        # 2D outward silhouette normal for directional vertical-wall sculpting & metallic top-edge bevels
        pad = np.pad(opaque.astype(np.float32), 1, mode="constant", constant_values=0.0)
        gx = (pad[1:-1, :-2] - pad[1:-1, 2:]) * 2.0 + (pad[:-2, :-2] - pad[:-2, 2:]) + (pad[2:, :-2] - pad[2:, 2:])
        gy = (pad[:-2, 1:-1] - pad[2:, 1:-1]) * 2.0 + (pad[:-2, :-2] - pad[2:, :-2]) + (pad[:-2, 2:] - pad[2:, 2:])
        glen = np.sqrt(gx * gx + gy * gy)
        is_rim = opaque & (glen > 0.1)

        nx = np.where(glen > 1e-4, gx / np.maximum(glen, 1e-4), 0.0)
        ny = np.where(glen > 1e-4, gy / np.maximum(glen, 1e-4), 0.0)
        ndotl = nx * LIGHT_2D[0] + ny * LIGHT_2D[1]

        # Restrained Height AO: keeps lower bumpers, wheels, and frames clearly readable
        z_frac = k / max(1, num_slices - 1)
        height_ao = 0.84 + 0.19 * (z_frac ** 0.78)

        # Sculpted directional shading on vertical walls & subtle lit-edge metallic bevel on exposed tops
        is_wall_rim = is_rim & (~exposed_top)
        wall_shade = np.ones((h, w), dtype=np.float32)
        wall_shade = np.where(is_wall_rim, 0.90 + 0.16 * ndotl, wall_shade)

        top_rim = exposed_top & is_rim
        wall_shade = np.where(top_rim, 0.98 + 0.10 * ndotl, wall_shade)
        # Subtle crisp highlight on upper-right facing exposed bevel corners
        top_spec = top_rim & (ndotl > 0.28)
        wall_shade = np.where(top_spec, wall_shade + 0.055, wall_shade)

        # Preserve deliberate warm emissive lights (headlights, red taillights, ember brazier)
        lum = rgb[:, :, 0] * 0.299 + rgb[:, :, 1] * 0.587 + rgb[:, :, 2] * 0.114
        is_emissive = (
            ((lum > 0.78) & (rgb[:, :, 0] > 0.82))
            | ((rgb[:, :, 0] > 0.54) & (rgb[:, :, 1] < 0.24) & (rgb[:, :, 2] < 0.15))
            | ((rgb[:, :, 0] > 0.68) & (rgb[:, :, 1] > 0.22) & (rgb[:, :, 1] < 0.54) & (rgb[:, :, 2] < 0.16))
        )

        if desaturate > 0.0:
            gray = lum[:, :, None]
            desat_rgb = rgb * (1.0 - desaturate) + gray * desaturate
            rgb = np.where(is_emissive[:, :, None], rgb, desat_rgb)

        shade_mul = np.where(is_emissive, 1.0, height_ao * wall_shade * brightness)
        rgb = rgb * shade_mul[:, :, None]

        # Very slight cool tint only on deep shadow-facing side rims (keeps asset clean & decoupled from scene dusk)
        shadow_rim = np.where(is_wall_rim & (~is_emissive), np.clip(-ndotl * 0.10, 0.0, 0.10), 0.0)
        cool_shadow = np.array([0.11, 0.13, 0.17], dtype=np.float32)
        rgb = rgb * (1.0 - shadow_rim[:, :, None]) + cool_shadow[None, None, :] * shadow_rim[:, :, None]

        out = np.zeros((h, w, 4), dtype=np.uint8)
        out[opaque, :3] = np.clip(np.round(rgb[opaque] * 255.0), 0, 255).astype(np.uint8)
        out[opaque, 3] = 255
        processed.append(out)

    return processed


def _rotate_nearest_rgba(arr: np.ndarray, angle_deg: float) -> np.ndarray:
    if abs(angle_deg) <= 0.01:
        return arr
    h, w, _ = arr.shape
    rad = math.radians(angle_deg)
    c, s = math.cos(rad), math.sin(rad)
    cx, cy = (w - 1) * 0.5, (h - 1) * 0.5
    ys, xs = np.indices((h, w), dtype=np.float32)
    dx = xs - cx
    dy = ys - cy
    src_x = np.round(c * dx + s * dy + cx).astype(np.int32)
    src_y = np.round(-s * dx + c * dy + cy).astype(np.int32)
    valid = (src_x >= 0) & (src_x < w) & (src_y >= 0) & (src_y < h)
    out = np.zeros_like(arr)
    out[valid] = arr[src_y[valid], src_x[valid]]
    return out


def render_stack_preview(
    slices: list[np.ndarray],
    angle_deg: float = 0.0,
    layer_step: float = 1.44,
    outline: bool = True,
    scale: int = 2,
) -> np.ndarray:
    """Pure-numpy sprite-stack compositor for crisp 1:1 or 2x visual inspection."""
    h, w, _ = slices[0].shape
    num = len(slices)
    pad_top = int(math.ceil(num * layer_step)) + 14
    pad_side = 16
    cw = w + pad_side * 2
    ch = h + pad_top + 16
    fg = np.zeros((ch, cw, 4), dtype=np.uint8)

    base_x = pad_side
    base_y = pad_top

    for k, sl in enumerate(slices):
        rot = _rotate_nearest_rgba(sl, angle_deg)
        oy = int(round(base_y - k * layer_step))
        y0, y1 = max(0, oy), min(ch, oy + h)
        sy0 = y0 - oy
        sy1 = sy0 + (y1 - y0)
        patch = rot[sy0:sy1, :, :]
        mask = patch[:, :, 3] >= 128
        dst = fg[y0:y1, base_x : base_x + w, :]
        dst[mask] = patch[mask]

    canvas = np.zeros((ch, cw, 4), dtype=np.uint8)
    canvas[:, :] = (26, 27, 32, 255)

    if outline:
        opaque = fg[:, :, 3] >= 128
        pad = np.pad(opaque, 1)
        edge = (pad[1:-1, 2:] | pad[1:-1, :-2] | pad[:-2, 1:-1] | pad[2:, 1:-1]) & (~opaque)
        # Subtle semi-transparent dark ink outline (matching menu_stack_outline.gdshader)
        canvas[edge, :3] = (
            canvas[edge, :3].astype(np.float32) * 0.35 + np.array([14, 15, 20], dtype=np.float32) * 0.65
        ).astype(np.uint8)

    mask_fg = fg[:, :, 3] >= 128
    canvas[mask_fg] = fg[mask_fg]
    if scale > 1:
        canvas = np.repeat(np.repeat(canvas, scale, axis=0), scale, axis=1)
    return canvas


def bake_current_scene_to_stack(
    out_png: Path | str,
    *,
    frame_w: int = 176,
    frame_h: int = 176,
    px_per_meter: float = PX_PER_METER,
    slice_meters: float = SLICE_METERS,
    target_slices: int | None = None,
    layer_step: float | None = None,
    max_slices: int = 72,
    yaw_deg: float = 0.0,
    scale_mul: float = 1.0,
    desaturate: float = 0.08,
    brightness: float = 1.04,
    alpha_threshold: int = 92,
    preview_path: Path | str | None = None,
    preview_angles: tuple[float, ...] = (0.0, 6.0, -14.0),
    preview_scale: int = 2,
) -> dict:
    """Bake all visible mesh objects in the current Blender scene into a horizontal Sprite Stack PNG."""
    scene = bpy.context.scene
    mesh_objs = [o for o in scene.objects if o.type == "MESH" and not o.hide_render]
    if not mesh_objs:
        raise RuntimeError("No renderable MESH objects found in scene")

    min_v, max_v = _compute_world_bounds(mesh_objs)
    cx = (min_v.x + max_v.x) * 0.5
    cy = (min_v.y + max_v.y) * 0.5
    z_floor = min_v.z
    total_height = max(0.05, (max_v.z - min_v.z) * scale_mul)

    if target_slices is not None:
        num_slices = max(4, min(max_slices, target_slices))
    else:
        num_slices = max(4, min(max_slices, int(round(total_height / slice_meters))))
    dz = total_height / num_slices

    prepared = _evaluate_source_meshes(scene, mesh_objs, (cx, cy), z_floor, yaw_deg=yaw_deg, scale_mul=scale_mul)

    for o in mesh_objs:
        o.hide_render = True
        o.hide_viewport = True

    ortho_scale = max(frame_w, frame_h) / px_per_meter
    _setup_clean_studio_lighting_and_camera(scene, frame_w, frame_h, ortho_scale)

    slice_col = bpy.data.collections.new("TempSliceCol")
    scene.collection.children.link(slice_col)

    raw_slices: list[np.ndarray] = []
    with tempfile.TemporaryDirectory() as tmp_dir:
        frame_file = Path(tmp_dir) / "slice.png"
        scene.render.filepath = str(frame_file)

        for k in range(num_slices):
            z_lo = k * dz - dz * 0.10
            z_hi = (k + 1) * dz + dz * 0.10

            temp_objs: list[bpy.types.Object] = []
            temp_meshes: list[bpy.types.Mesh] = []

            for idx, (src_bm, mats, o_zlo, o_zhi) in enumerate(prepared):
                if o_zhi < z_lo - 1e-4 or o_zlo > z_hi + 1e-4:
                    continue
                sliced_mesh = _slice_bmesh_wafer(src_bm, z_lo, z_hi)
                if sliced_mesh is None:
                    continue
                if mats and mats[0] is not None:
                    sliced_mesh.materials.append(mats[0])
                tobj = bpy.data.objects.new(f"SliceObj_{k}_{idx}", sliced_mesh)
                slice_col.objects.link(tobj)
                temp_objs.append(tobj)
                temp_meshes.append(sliced_mesh)

            if not temp_objs:
                raw_slices.append(np.zeros((frame_h, frame_w, 4), dtype=np.uint8))
                continue

            bpy.ops.render.render(write_still=True)
            img = bpy.data.images.load(str(frame_file), check_existing=False)
            pix = np.empty(frame_w * frame_h * 4, dtype=np.float32)
            img.pixels.foreach_get(pix)
            bpy.data.images.remove(img)

            arr = np.uint8(np.clip(pix.reshape(frame_h, frame_w, 4)[::-1] * 255.0 + 0.5, 0, 255))
            raw_slices.append(arr)

            for tobj in temp_objs:
                bpy.data.objects.remove(tobj, do_unlink=True)
            for tmesh in temp_meshes:
                bpy.data.meshes.remove(tmesh, do_unlink=True)

    for src_bm, _, _, _ in prepared:
        src_bm.free()
    bpy.data.collections.remove(slice_col)

    processed = _postprocess_stack_slices(
        raw_slices,
        desaturate=desaturate,
        brightness=brightness,
        alpha_threshold=alpha_threshold,
    )

    non_empty = [i for i, sl in enumerate(processed) if np.any(sl[:, :, 3] > 0)]
    if non_empty:
        processed = processed[non_empty[0] : non_empty[-1] + 1]

    final_slices = len(processed)

    # Preserve exact 3D elevation height regardless of px_per_meter or slice count
    if layer_step is None:
        computed_step = round(dz * px_per_meter * ELEVATION_RATIO, 4)
    else:
        computed_step = layer_step

    sheet = np.zeros((frame_h, frame_w * final_slices, 4), dtype=np.uint8)
    for k, sl in enumerate(processed):
        sheet[:, k * frame_w : (k + 1) * frame_w] = sl

    write_png(out_png, sheet)

    if preview_path is not None:
        panels = [
            render_stack_preview(processed, angle_deg=a, layer_step=computed_step, outline=True, scale=preview_scale)
            for a in preview_angles
        ]
        combo = np.concatenate(panels, axis=1)
        write_png(preview_path, combo)

    return {
        "texture": Path(out_png).name,
        "frame_w": frame_w,
        "frame_h": frame_h,
        "slices": final_slices,
        "layer_step": computed_step,
        "px_per_meter": px_per_meter,
        "height_m": round(total_height, 3),
    }
