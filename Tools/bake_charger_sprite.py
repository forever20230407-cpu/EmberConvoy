#!/usr/bin/env python3
"""3D-to-Pixel 16-direction x 7-frame sprite sheet baker for the Charger enemy.

Uses the exact orthographic 38-degree camera projection (12.903 px/m) and 1px
dark-outline pixelization pipeline conventions of Ember Convoy's prerendered
enemies so zombie_charger_px_16dir.png blends seamlessly with existing sprites.
"""

from __future__ import annotations

import math
from pathlib import Path
import numpy as np
from PIL import Image

OUT_PATH = (
    Path(__file__).resolve().parent.parent
    / "Assets"
    / "Sprites"
    / "Prerendered"
    / "zombie_charger_px_16dir.png"
)

FRAME_W = 48
FRAME_H = 48
DIRECTIONS = 16
ANIM_FRAMES = 7
COLS = 8
ROWS = (DIRECTIONS * ANIM_FRAMES) // COLS  # 14 rows

ORTHO_SCALE = 3.72  # 48 / 3.72 = 12.9032 px/m, matching all other prerenders
PIXELS_PER_METER = FRAME_W / ORTHO_SCALE
CAMERA_TILT_RAD = math.radians(38.0)

# Camera basis in world coordinates (+X right, +Y down/south, +Z up)
CAM_U = np.array([1.0, 0.0, 0.0], dtype=np.float32)
CAM_V = np.array([0.0, math.cos(CAMERA_TILT_RAD), -math.sin(CAMERA_TILT_RAD)], dtype=np.float32)
CAM_TO_EYE = np.array([0.0, math.sin(CAMERA_TILT_RAD), math.cos(CAMERA_TILT_RAD)], dtype=np.float32)

# Sun shines from upper-left-high to match SunShadowOffset = (3.5, 4.5)
LIGHT_DIR = np.array([-0.42, -0.50, 0.76], dtype=np.float32)
LIGHT_DIR /= np.linalg.norm(LIGHT_DIR)
RIM_DIR = np.array([0.55, 0.45, 0.35], dtype=np.float32)
RIM_DIR /= np.linalg.norm(RIM_DIR)

OUTLINE_COLOR = np.array([22, 15, 17, 255], dtype=np.uint8)

# Material definitions: (base_rgb, shadow_rgb, hi_rgb, emissive_rgb)
MATERIALS = {
    "hide": (
        np.array([124, 52, 56], dtype=np.float32),
        np.array([62, 26, 30], dtype=np.float32),
        np.array([168, 82, 78], dtype=np.float32),
        np.array([0, 0, 0], dtype=np.float32),
    ),
    "armor": (
        np.array([58, 52, 62], dtype=np.float32),
        np.array([30, 26, 34], dtype=np.float32),
        np.array([104, 96, 112], dtype=np.float32),
        np.array([0, 0, 0], dtype=np.float32),
    ),
    "armor_trim": (
        np.array([156, 74, 42], dtype=np.float32),
        np.array([86, 38, 22], dtype=np.float32),
        np.array([218, 122, 64], dtype=np.float32),
        np.array([0, 0, 0], dtype=np.float32),
    ),
    "horn": (
        np.array([232, 220, 192], dtype=np.float32),
        np.array([138, 122, 98], dtype=np.float32),
        np.array([255, 250, 232], dtype=np.float32),
        np.array([0, 0, 0], dtype=np.float32),
    ),
    "ember": (
        np.array([255, 134, 44], dtype=np.float32),
        np.array([214, 62, 24], dtype=np.float32),
        np.array([255, 234, 146], dtype=np.float32),
        np.array([255, 128, 36], dtype=np.float32),
    ),
    "eye": (
        np.array([255, 235, 120], dtype=np.float32),
        np.array([255, 160, 40], dtype=np.float32),
        np.array([255, 255, 225], dtype=np.float32),
        np.array([255, 220, 90], dtype=np.float32),
    ),
    "hoof": (
        np.array([44, 34, 34], dtype=np.float32),
        np.array([24, 18, 20], dtype=np.float32),
        np.array([76, 62, 58], dtype=np.float32),
        np.array([0, 0, 0], dtype=np.float32),
    ),
}


def rot_x(a: float) -> np.ndarray:
    c, s = math.cos(a), math.sin(a)
    return np.array([[1, 0, 0], [0, c, -s], [0, s, c]], dtype=np.float32)


def rot_y(a: float) -> np.ndarray:
    c, s = math.cos(a), math.sin(a)
    return np.array([[c, 0, s], [0, 1, 0], [-s, 0, c]], dtype=np.float32)


def rot_z(a: float) -> np.ndarray:
    c, s = math.cos(a), math.sin(a)
    return np.array([[c, -s, 0], [s, c, 0], [0, 0, 1]], dtype=np.float32)


def build_charger_parts(anim_frame: int) -> list[tuple[np.ndarray, np.ndarray, np.ndarray, str]]:
    """Build local-space ellipsoids: (center, radii, local_rot_3x3, material).

    Local axes: +X forward (direction of charge), +Y right, +Z up.
    Units are meters (matches ~12.9 px/m).
    """
    if anim_frame == 0:
        # Braced / coiled ready stance
        phase = 0.0
        gallop = 0.0
        bob = -0.04
        head_dip = -0.05
    else:
        # 6-frame heavy bull-gallop stride cycle
        phase = ((anim_frame - 1) / 6.0) * math.tau
        gallop = math.sin(phase)
        bob = 0.06 * math.cos(phase * 2.0)
        head_dip = 0.04 * math.sin(phase)

    opp = -gallop
    fl_lift = max(0.0, math.sin(phase + 0.4)) * 0.16
    fr_lift = max(0.0, math.sin(phase + 0.4 + math.pi)) * 0.16
    bl_lift = max(0.0, math.sin(phase + math.pi + 0.2)) * 0.15
    br_lift = max(0.0, math.sin(phase + 0.2)) * 0.15

    parts: list[tuple[np.ndarray, np.ndarray, np.ndarray, str]] = []

    def add(center, radii, mat: str, rx: float = 0.0, ry: float = 0.0, rz: float = 0.0):
        r = rot_z(rz) @ rot_y(ry) @ rot_x(rx)
        parts.append(
            (
                np.array(center, dtype=np.float32),
                np.array(radii, dtype=np.float32),
                r,
                mat,
            )
        )

    # ---- Muscular hunched torso & hindquarters ----
    # Massive forward-heavy chest/shoulders
    add((0.18, 0.0, 0.72 + bob), (0.58, 0.56, 0.46), "hide", ry=0.18)
    # Tapered powerful waist & haunches
    add((-0.38, 0.0, 0.62 + bob * 0.6), (0.48, 0.42, 0.36), "hide", ry=-0.12)
    # Thick armored hump / back carapace
    add((0.10, 0.0, 0.94 + bob), (0.56, 0.54, 0.30), "armor", ry=0.22)
    add((-0.30, 0.0, 0.80 + bob * 0.7), (0.38, 0.40, 0.22), "armor", ry=-0.15)

    # Heavy bronze-iron shoulder pauldrons with forward spikes
    for side in (-1.0, 1.0):
        add(
            (0.24, side * 0.48, 0.80 + bob),
            (0.32, 0.24, 0.28),
            "armor_trim",
            rx=side * 0.35,
            ry=0.15,
            rz=-side * 0.20,
        )
        # Shoulder bone spike pointing slightly forward-outward
        add(
            (0.38, side * 0.62, 0.92 + bob),
            (0.18, 0.08, 0.09),
            "horn",
            rz=side * 0.52,
            ry=-0.30,
        )

    # ---- Glowing molten dorsal vents / charge ridge along spine ----
    add((0.22, 0.0, 1.15 + bob), (0.20, 0.14, 0.14), "ember", ry=0.15)
    add((-0.08, 0.0, 1.09 + bob), (0.18, 0.13, 0.13), "ember", ry=0.05)
    add((-0.36, 0.0, 0.95 + bob * 0.7), (0.14, 0.10, 0.11), "ember", ry=-0.15)
    # Lateral rib vents
    for side in (-1.0, 1.0):
        add((-0.02, side * 0.44, 0.86 + bob), (0.16, 0.09, 0.08), "ember", rz=side * 0.25)

    # ---- Lowered armored bull-skull head ----
    hx = 0.68
    hz = 0.56 + bob + head_dip
    add((hx, 0.0, hz), (0.30, 0.27, 0.26), "hide", ry=0.25)
    # Reinforced iron brow ramming plate
    add((hx + 0.10, 0.0, hz + 0.12), (0.24, 0.26, 0.16), "armor", ry=0.35)
    add((hx + 0.18, 0.0, hz + 0.07), (0.16, 0.20, 0.11), "armor_trim", ry=0.40)

    # Glowing fierce eyes tucked under brow
    for side in (-1.0, 1.0):
        add((hx + 0.22, side * 0.14, hz + 0.02), (0.07, 0.06, 0.06), "eye")

    # ---- Signature massive curved ivory battering horns (3 segmented tapers per side) ----
    for side in (-1.0, 1.0):
        # Horn base curving out from brow
        add(
            (hx + 0.16, side * 0.26, hz + 0.12),
            (0.18, 0.13, 0.12),
            "horn",
            rz=side * 0.75,
            ry=-0.15,
        )
        # Horn mid sweep curving strongly forward
        add(
            (hx + 0.36, side * 0.40, hz + 0.14),
            (0.24, 0.10, 0.10),
            "horn",
            rz=side * 0.28,
            ry=-0.08,
        )
        # Horn sharp tip aiming dead ahead & slightly up
        add(
            (hx + 0.58, side * 0.38, hz + 0.20),
            (0.22, 0.065, 0.065),
            "horn",
            rz=-side * 0.18,
            ry=-0.22,
        )

    # ---- Muscular forelegs (heavy charging forearms) ----
    fl_x = 0.34 + gallop * 0.26
    fr_x = 0.34 + opp * 0.26
    add((fl_x, -0.46, 0.36 + fl_lift), (0.20, 0.18, 0.30), "hide", ry=-gallop * 0.45)
    add((fl_x + 0.06, -0.46, 0.13 + fl_lift), (0.15, 0.14, 0.14), "hoof")

    add((fr_x, 0.46, 0.36 + fr_lift), (0.20, 0.18, 0.30), "hide", ry=-opp * 0.45)
    add((fr_x + 0.06, 0.46, 0.13 + fr_lift), (0.15, 0.14, 0.14), "hoof")

    # ---- Powerful hind legs ----
    bl_x = -0.52 + opp * 0.26
    br_x = -0.52 + gallop * 0.26
    add((bl_x, -0.36, 0.32 + bl_lift), (0.20, 0.16, 0.26), "hide", ry=-opp * 0.45)
    add((bl_x - 0.04, -0.36, 0.12 + bl_lift), (0.14, 0.13, 0.13), "hoof")

    add((br_x, 0.36, 0.32 + br_lift), (0.20, 0.16, 0.26), "hide", ry=-gallop * 0.45)
    add((br_x - 0.04, 0.36, 0.12 + br_lift), (0.14, 0.13, 0.13), "hoof")

    return parts


def render_tile(yaw_rad: float, anim_frame: int) -> np.ndarray:
    """Orthographically raycast all 3D ellipsoids for one (direction, anim_frame) tile."""
    # 2x2 supersampling for crisp shape silhouette, then nearest-style quantized shading
    ss = 2
    w = FRAME_W * ss
    h = FRAME_H * ss

    # Pixel coordinates relative to ground anchor (slightly below center like other 48-52px sprites)
    cx = w * 0.5
    cy = h * 0.56
    xs = (np.arange(w, dtype=np.float32) + 0.5 - cx) / (PIXELS_PER_METER * ss)
    ys = (np.arange(h, dtype=np.float32) + 0.5 - cy) / (PIXELS_PER_METER * ss)
    gx, gy = np.meshgrid(xs, ys)  # shape (h, w)

    # Ray origin on the viewing plane far toward the eye, ray direction into the scene
    ray_dir = -CAM_TO_EYE  # shape (3,)
    plane_pts = (
        gx[:, :, None] * CAM_U[None, None, :]
        + gy[:, :, None] * CAM_V[None, None, :]
        + 6.0 * CAM_TO_EYE[None, None, :]
    )  # shape (h, w, 3)

    yaw_mat = rot_z(yaw_rad)
    parts = build_charger_parts(anim_frame)

    best_t = np.full((h, w), np.inf, dtype=np.float32)
    best_norm = np.zeros((h, w, 3), dtype=np.float32)
    best_mat_idx = np.full((h, w), -1, dtype=np.int16)
    mat_names = list(MATERIALS.keys())
    mat_to_idx = {name: i for i, name in enumerate(mat_names)}

    for center_l, radii, local_rot, mat_name in parts:
        world_center = yaw_mat @ center_l
        world_rot = yaw_mat @ local_rot  # columns are ellipsoid local axes in world space

        # Transform ray origin and ray direction into ellipsoid unit-sphere space
        rel_o = plane_pts - world_center[None, None, :]
        # o_local = rel_o @ world_rot / radii
        o_local = np.einsum("hwj,jk->hwk", rel_o, world_rot) / radii[None, None, :]
        d_local = (ray_dir @ world_rot) / radii  # shape (3,)

        a = float(np.dot(d_local, d_local))
        b = np.einsum("hwk,k->hw", o_local, d_local)
        c = np.einsum("hwk,hwk->hw", o_local, o_local) - 1.0
        disc = b * b - a * c

        hit = disc > 0.0
        if not np.any(hit):
            continue

        sqrt_d = np.sqrt(np.maximum(disc, 0.0))
        t = (-b - sqrt_d) / a
        closer = hit & (t > 0.0) & (t < best_t)
        if not np.any(closer):
            continue

        best_t[closer] = t[closer]
        best_mat_idx[closer] = mat_to_idx[mat_name]

        # Surface normal in ellipsoid space -> world space
        p_local = o_local[closer] + t[closer, None] * d_local[None, :]
        n_local = p_local / radii[None, :]
        n_world = n_local @ world_rot.T
        n_len = np.linalg.norm(n_world, axis=-1, keepdims=True)
        best_norm[closer] = n_world / np.maximum(n_len, 1e-6)

    # Shade hit pixels with punchy 3D-pixel toon lighting (matching Blender prerenders)
    rgb_ss = np.zeros((h, w, 3), dtype=np.float32)
    alpha_ss = best_mat_idx >= 0

    ndotl = np.einsum("hwk,k->hw", best_norm, LIGHT_DIR)
    ndotv = np.einsum("hwk,k->hw", best_norm, CAM_TO_EYE)
    ndotrim = np.einsum("hwk,k->hw", best_norm, RIM_DIR)
    half_vec = LIGHT_DIR + CAM_TO_EYE
    half_vec /= np.linalg.norm(half_vec)
    spec = np.power(np.clip(np.einsum("hwk,k->hw", best_norm, half_vec), 0.0, 1.0), 14.0)

    # Softly quantized 4-band toon ramp for crisp pixel-art readability
    lit = np.clip(ndotl * 0.62 + 0.44, 0.0, 1.0)
    lit_q = np.floor(lit * 4.5 + 0.25) / 4.5

    for idx, name in enumerate(mat_names):
        mask = best_mat_idx == idx
        if not np.any(mask):
            continue
        base_c, shad_c, hi_c, emissive_c = MATERIALS[name]
        t_lit = lit_q[mask, None]
        # Blend shadow -> base -> highlight
        col = np.where(
            t_lit < 0.5,
            shad_c + (base_c - shad_c) * (t_lit * 2.0),
            base_c + (hi_c - base_c) * ((t_lit - 0.5) * 2.0),
        )
        # Subtle specular pop and top-rim contrast
        if name in ("armor", "armor_trim", "horn"):
            col += spec[mask, None] * np.array([58.0, 54.0, 48.0], dtype=np.float32)
        if np.any(emissive_c > 0):
            glow = 0.55 + 0.45 * np.clip(ndotv[mask, None], 0.0, 1.0)
            col = col * 0.45 + emissive_c * glow + spec[mask, None] * 45.0
        else:
            rim = np.clip(ndotrim[mask, None], 0.0, 1.0) * (1.0 - np.clip(ndotv[mask, None], 0.0, 1.0))
            col += rim * np.array([28.0, 18.0, 16.0], dtype=np.float32)
        rgb_ss[mask] = np.clip(col, 0.0, 255.0)

    # Downsample 2x2 to target 48x48 pixel grid with crisp alpha cutoff
    alpha_blocks = alpha_ss.reshape(FRAME_H, ss, FRAME_W, ss)
    cov = alpha_blocks.sum(axis=(1, 3))
    fg = cov >= 2  # at least 2 of 4 subpixels covered

    rgb_blocks = rgb_ss.reshape(FRAME_H, ss, FRAME_W, ss, 3)
    weight_blocks = alpha_blocks[:, :, :, :, None].astype(np.float32)
    denom = np.maximum(weight_blocks.sum(axis=(1, 3)), 1.0)
    rgb_avg = (rgb_blocks * weight_blocks).sum(axis=(1, 3)) / denom

    out = np.zeros((FRAME_H, FRAME_W, 4), dtype=np.uint8)
    out[fg, :3] = np.clip(np.round(rgb_avg[fg]), 0, 255).astype(np.uint8)
    out[fg, 3] = 255

    # Add 1px dark outer outline (4-connected dilation around silhouette, matching other sprites)
    padded = np.pad(fg, 1, mode="constant", constant_values=False)
    dilated = (
        padded[:-2, 1:-1]
        | padded[2:, 1:-1]
        | padded[1:-1, :-2]
        | padded[1:-1, 2:]
    )
    outline_mask = dilated & (~fg)
    out[outline_mask] = OUTLINE_COLOR
    return out


def bake() -> None:
    sheet = np.zeros((ROWS * FRAME_H, COLS * FRAME_W, 4), dtype=np.uint8)

    for anim_frame in range(ANIM_FRAMES):
        for dir_index in range(DIRECTIONS):
            yaw = (dir_index / DIRECTIONS) * math.tau
            tile = render_tile(yaw, anim_frame)

            frame_index = anim_frame * DIRECTIONS + dir_index
            col = frame_index % COLS
            row = frame_index // COLS
            sheet[
                row * FRAME_H : (row + 1) * FRAME_H,
                col * FRAME_W : (col + 1) * FRAME_W,
            ] = tile

    OUT_PATH.parent.mkdir(parents=True, exist_ok=True)
    Image.fromarray(sheet, mode="RGBA").save(OUT_PATH)
    print(f"Baked {OUT_PATH} ({sheet.shape[1]}x{sheet.shape[0]}, {DIRECTIONS} dirs x {ANIM_FRAMES} frames)")


if __name__ == "__main__":
    bake()
