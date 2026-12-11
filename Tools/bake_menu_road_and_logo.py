#!/usr/bin/env python3
"""Generate High-bit Pixel Art seamless highway strip (320x512), desert ground (256x256), and ember crest."""

from __future__ import annotations

import math
import random
import struct
import zlib
from pathlib import Path

import numpy as np

OUT_DIR = Path(__file__).resolve().parent.parent / "Assets" / "Sprites" / "Menu"
PREVIEW_DIR = Path(r"C:\Users\17661\.gemini\antigravity\brain\abeb3802-3c42-42ba-a280-33227aa494ec\scratch")


def write_png(path: Path, rgba: np.ndarray) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)

    def chunk(tag: bytes, data: bytes) -> bytes:
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)

    h, w, _ = rgba.shape
    raw = b"".join(b"\x00" + row.tobytes() for row in rgba)
    path.write_bytes(
        b"\x89PNG\r\n\x1a\n"
        + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0))
        + chunk(b"IDAT", zlib.compress(raw, 9))
        + chunk(b"IEND", b"")
    )


def periodic_noise_2d(h: int, w: int, cell_y: int, cell_x: int, seed: int) -> np.ndarray:
    """Smooth tileable value noise periodic along both X and Y."""
    rng = np.random.default_rng(seed)
    grid = rng.random((cell_y, cell_x), dtype=np.float32)
    ys = (np.arange(h, dtype=np.float32) / h) * cell_y
    xs = (np.arange(w, dtype=np.float32) / w) * cell_x
    y0 = np.floor(ys).astype(np.int32) % cell_y
    y1 = (y0 + 1) % cell_y
    fy = ys - np.floor(ys)
    fy = fy * fy * (3.0 - 2.0 * fy)

    x0 = np.floor(xs).astype(np.int32) % cell_x
    x1 = (x0 + 1) % cell_x
    fx = xs - np.floor(xs)
    fx = fx * fx * (3.0 - 2.0 * fx)

    v00 = grid[y0[:, None], x0[None, :]]
    v10 = grid[y0[:, None], x1[None, :]]
    v01 = grid[y1[:, None], x0[None, :]]
    v11 = grid[y1[:, None], x1[None, :]]
    top = v00 * (1.0 - fx[None, :]) + v10 * fx[None, :]
    bot = v01 * (1.0 - fx[None, :]) + v11 * fx[None, :]
    return top * (1.0 - fy[:, None]) + bot * fy[:, None]


def generate_highway_strip_hi() -> None:
    """Create 320x512 High-bit Pixel Art vertically seamless post-apocalyptic asphalt highway strip."""
    w, h = 320, 512
    img = np.zeros((h, w, 4), dtype=np.uint8)

    rng = np.random.default_rng(771)
    n_macro = periodic_noise_2d(h, w, 6, 4, 7)
    n_coarse = periodic_noise_2d(h, w, 16, 10, 11)
    n_med = periodic_noise_2d(h, w, 48, 32, 29)
    n_micro = periodic_noise_2d(h, w, 128, 80, 47)
    n_fine = rng.random((h, w), dtype=np.float32)

    # Low-saturation, refined dusk asphalt palette (subtle tonal layering, zero harsh pixel static)
    asphalt_deep = np.array([34, 34, 38], dtype=np.float32)
    asphalt_mid = np.array([44, 44, 48], dtype=np.float32)
    asphalt_worn = np.array([54, 53, 56], dtype=np.float32)
    dust_drift = np.array([72, 62, 52], dtype=np.float32)
    shoulder_gravel = np.array([54, 47, 40], dtype=np.float32)
    crack_col = np.array([22, 21, 25], dtype=np.float32)
    crack_lip = np.array([56, 54, 57], dtype=np.float32)
    stripe_ochre = np.array([104, 89, 63], dtype=np.float32)
    stripe_ochre_worn = np.array([76, 68, 54], dtype=np.float32)
    stripe_edge = np.array([76, 71, 64], dtype=np.float32)

    cx = w * 0.5
    half_road = 116.0  # Exact 2x match for v1's 58px logical half-road width

    ys = np.arange(h, dtype=np.float32)[:, None]
    xs = np.arange(w, dtype=np.float32)[None, :]
    dist_center = np.abs(xs - cx)

    # Organic broken asphalt edge with fine fractured concrete chips
    edge_jag = (n_coarse - 0.5) * 14.0 + (n_med - 0.5) * 6.5 + (n_micro - 0.5) * 2.5
    asphalt_edge = half_road + edge_jag
    shoulder_edge = half_road + 24.0 + (n_coarse - 0.5) * 16.0 + (n_med - 0.5) * 7.0

    in_asphalt = dist_center <= asphalt_edge
    in_shoulder = (dist_center > asphalt_edge) & (dist_center <= shoulder_edge)

    # Refined multi-scale aggregate (gentle low-contrast tonal modulation, NOT noisy salt-and-pepper)
    grain = n_macro * 0.35 + n_coarse * 0.30 + n_med * 0.22 + n_micro * 0.09 + n_fine * 0.04
    t_road = np.clip((grain - 0.24) / 0.52, 0.0, 1.0)
    # Soft 6-step High-bit pixel banding for tactile pixel-art surface without harsh posterization
    t_road_q = np.floor(t_road * 6.0) / 6.0
    road_rgb = np.where(
        t_road_q[:, :, None] < 0.5,
        asphalt_deep + (asphalt_mid - asphalt_deep) * (t_road_q[:, :, None] * 2.0),
        asphalt_mid + (asphalt_worn - asphalt_mid) * ((t_road_q[:, :, None] - 0.5) * 2.0),
    )

    # Subtle twin worn wheel ruts along the convoy's travel lane
    rut_left = np.exp(-((xs - (cx - 24.0)) ** 2) / 115.0)
    rut_right = np.exp(-((xs - (cx + 24.0)) ** 2) / 115.0)
    rut_mask = np.clip(rut_left + rut_right, 0.0, 1.0)
    road_rgb = road_rgb * (1.0 - rut_mask[:, :, None] * 0.14)

    # Faint older outer lane tracks
    old_rut = np.exp(-((xs - (cx - 68.0)) ** 2) / 96.0) + np.exp(-((xs - (cx + 68.0)) ** 2) / 96.0)
    road_rgb = road_rgb * (1.0 - np.clip(old_rut, 0.0, 1.0)[:, :, None] * 0.07)

    # Wind-blown sand drifts softly encroaching across broken edges
    edge_prox = np.clip(1.0 - (asphalt_edge - dist_center) / 30.0, 0.0, 1.0)
    drift_val = edge_prox * 0.78 + (n_coarse - 0.42) * 0.46 + (n_med - 0.5) * 0.18
    dust_strength = np.clip((drift_val - 0.44) / 0.34, 0.0, 1.0)
    dust_q = np.floor(dust_strength * 4.0) / 4.0
    road_rgb = road_rgb * (1.0 - dust_q[:, :, None] * 0.62) + dust_drift * (dust_q[:, :, None] * 0.62)

    # Crumbled dark asphalt lip + slight sunlit curb chip along broken road rim
    broken_rim = in_asphalt & (dist_center > asphalt_edge - 3.2)
    road_rgb = np.where(broken_rim[:, :, None], crack_col * 0.72 + shoulder_gravel * 0.28, road_rgb)

    # Faded weathered dashed highway centerline (4 dashes per 512px strip -> exact 128px repeat = 64px logical)
    dash_y = ys % 128.0
    is_dash = (dash_y >= 20.0) & (dash_y <= 80.0) & (np.abs(xs - cx) <= 3.2) & in_asphalt
    paint_field = n_med * 0.65 + n_micro * 0.25 + n_fine * 0.10
    dash_solid = is_dash & (paint_field > 0.36) & (dust_q < 0.45)
    dash_chipped = is_dash & (paint_field > 0.26) & (paint_field <= 0.36) & (dust_q < 0.45)
    road_rgb = np.where(dash_solid[:, :, None], stripe_ochre, road_rgb)
    road_rgb = np.where(dash_chipped[:, :, None], stripe_ochre_worn, road_rgb)

    # Faded shoulder edge lines (broken and dust-eroded)
    is_edge_line = (np.abs(dist_center - (half_road - 18.0)) <= 2.0) & in_asphalt
    edge_wear = (n_coarse * 0.55 + n_med * 0.32 + n_micro * 0.13) > 0.44
    is_edge_line = is_edge_line & edge_wear & (dust_q < 0.50)
    road_rgb = np.where(is_edge_line[:, :, None], stripe_edge, road_rgb)

    rgb = np.zeros((h, w, 3), dtype=np.float32)
    alpha = np.zeros((h, w), dtype=np.float32)
    rgb[in_asphalt] = road_rgb[in_asphalt]
    alpha[in_asphalt] = 1.0

    # Natural organic gravel shoulder fade (smooth fine pixel edge, replacing coarse Bayer pattern)
    shoulder_t = np.clip((dist_center - asphalt_edge) / np.maximum(1.0, shoulder_edge - asphalt_edge), 0.0, 1.0)
    organic_mask = (1.0 - shoulder_t) + (n_med - 0.5) * 0.35 + (n_micro - 0.5) * 0.22
    sh_alpha = np.clip((organic_mask - 0.18) / 0.65, 0.0, 1.0)
    sh_alpha_q = np.floor(sh_alpha * 5.0) / 5.0
    sh_vis = in_shoulder & (sh_alpha_q > 0.01)
    sh_col = shoulder_gravel * (0.90 + 0.16 * n_med[:, :, None])
    rgb[sh_vis] = sh_col[sh_vis]
    alpha[sh_vis] = sh_alpha_q[sh_vis] * 0.76

    # Crisp fine branching tar-sealed asphalt cracks (wrapped vertically for seamless loop)
    py_rng = random.Random(903)
    for _ in range(22):
        x = py_rng.uniform(cx - half_road + 12, cx + half_road - 12)
        y = py_rng.uniform(0, h)
        steps = py_rng.randint(24, 58)
        ang = py_rng.uniform(-math.pi, math.pi)
        for s_idx in range(steps):
            ix = int(round(x))
            iy = int(round(y)) % h
            if 1 <= ix < w - 1 and in_asphalt[iy, ix]:
                rgb[iy, ix] = crack_col
                # Subtle 1px highlight lip next to major cracks for High-bit relief
                if s_idx % 3 == 0 and in_asphalt[iy, ix + 1]:
                    rgb[iy, ix + 1] = rgb[iy, ix + 1] * 0.7 + crack_lip * 0.3
            ang += py_rng.uniform(-0.42, 0.42)
            x += math.cos(ang) * 1.15
            y += math.sin(ang) * 1.15

    # Sparse small gravel stones along crumbled shoulder verge
    for _ in range(70):
        side = -1 if py_rng.random() < 0.5 else 1
        px = int(round(cx + side * (half_road + py_rng.uniform(-4, 14))))
        py = py_rng.randint(0, h - 1)
        if 1 <= px < w - 1 and alpha[py, px] > 0.25:
            col = crack_col if py_rng.random() < 0.45 else dust_drift
            rgb[py, px] = col
            if py_rng.random() < 0.45:
                rgb[py, px + 1] = col * 0.85

    img[:, :, :3] = np.clip(np.round(rgb), 0, 255).astype(np.uint8)
    img[:, :, 3] = np.clip(np.round(alpha * 255.0), 0, 255).astype(np.uint8)
    write_png(OUT_DIR / "menu_highway_strip.png", img)
    write_png(PREVIEW_DIR / "preview_highway_strip_hi.png", img)


def generate_wasteland_sand_hi() -> None:
    """Create 256x256 High-bit seamless low-contrast dusk wasteland desert earth tile (zero noisy static)."""
    w, h = 256, 256
    n_macro = periodic_noise_2d(h, w, 4, 4, 101)
    n_med = periodic_noise_2d(h, w, 12, 12, 203)
    n_wind = periodic_noise_2d(h, w, 24, 6, 307)  # Gentle horizontal wind-rippled dust bands
    n_fine = periodic_noise_2d(h, w, 64, 64, 409)

    # Neutral bright-ish sepia-ochre base matching outer_sand_tile.png luminance (WorldSandTint darkens to dusk!)
    base_lo = np.array([108, 86, 66], dtype=np.float32)
    base_hi = np.array([138, 112, 86], dtype=np.float32)
    pebble_dark = np.array([82, 66, 52], dtype=np.float32)
    pebble_lit = np.array([152, 126, 98], dtype=np.float32)

    field = n_macro * 0.44 + n_med * 0.28 + n_wind * 0.20 + n_fine * 0.08
    t = np.clip((field - 0.22) / 0.56, 0.0, 1.0)
    # Soft 6-band High-bit pixel tone steps — tactile earth without harsh noise or blurry gradients
    t_q = np.floor(t * 6.0) / 6.0
    rgb = base_lo + (base_hi - base_lo) * t_q[:, :, None]

    # Very subtle sparse tiny pebbles & wind-etched grit (restrained so ground stays quiet)
    py_rng = random.Random(517)
    for _ in range(110):
        px = py_rng.randint(0, w - 1)
        py = py_rng.randint(0, h - 1)
        if py_rng.random() < 0.62:
            rgb[py, px] = pebble_dark
            if py_rng.random() < 0.35:
                rgb[py, (px + 1) % w] = pebble_dark * 0.92 + base_lo * 0.08
        else:
            rgb[py, px] = pebble_lit

    # Faint subtle hairline dry-earth cracks (very low contrast)
    for _ in range(9):
        x = py_rng.uniform(0, w)
        y = py_rng.uniform(0, h)
        ang = py_rng.uniform(0, math.tau)
        for _s in range(py_rng.randint(12, 26)):
            ix = int(round(x)) % w
            iy = int(round(y)) % h
            rgb[iy, ix] = rgb[iy, ix] * 0.86 + pebble_dark * 0.14
            ang += py_rng.uniform(-0.5, 0.5)
            x += math.cos(ang) * 1.1
            y += math.sin(ang) * 1.1

    out = np.zeros((h, w, 4), dtype=np.uint8)
    out[:, :, :3] = np.clip(np.round(rgb), 0, 255).astype(np.uint8)
    out[:, :, 3] = 255
    write_png(OUT_DIR / "menu_wasteland_sand_hi.png", out)
    write_png(PREVIEW_DIR / "preview_wasteland_sand_hi.png", out)


if __name__ == "__main__":
    generate_highway_strip_hi()
    generate_wasteland_sand_hi()
    print("Generated High-bit menu_highway_strip.png (320x512) and menu_wasteland_sand_hi.png (256x256)")
