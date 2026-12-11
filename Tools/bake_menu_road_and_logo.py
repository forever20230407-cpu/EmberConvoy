#!/usr/bin/env python3
"""Generate seamless pixel-art wasteland highway texture and restrained ember crest for MainMenu."""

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
    """Smooth tileable value noise periodic along Y (and X)."""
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


def generate_highway_strip() -> None:
    """Create 160x256 vertically seamless post-apocalyptic cracked asphalt highway strip (transparent outer edges)."""
    w, h = 160, 256
    img = np.zeros((h, w, 4), dtype=np.uint8)

    rng = np.random.default_rng(771)
    n_coarse = periodic_noise_2d(h, w, 8, 8, 11)
    n_med = periodic_noise_2d(h, w, 24, 20, 29)
    n_fine = rng.random((h, w), dtype=np.float32)

    # Low-saturation dusk asphalt & dusty shoulder palette
    asphalt_dark = np.array([34, 34, 38], dtype=np.float32)
    asphalt_mid = np.array([45, 44, 48], dtype=np.float32)
    asphalt_light = np.array([58, 56, 58], dtype=np.float32)
    dust_drift = np.array([72, 62, 51], dtype=np.float32)
    shoulder_dirt = np.array([56, 48, 40], dtype=np.float32)
    crack_col = np.array([21, 20, 23], dtype=np.float32)
    stripe_ochre = np.array([106, 91, 64], dtype=np.float32)
    stripe_edge = np.array([74, 69, 62], dtype=np.float32)

    cx = w * 0.5
    half_road = 58.0  # Road asphalt spans ~116px wide inside 160px strip, leaving 22px soft eroded shoulders each side

    ys = np.arange(h, dtype=np.float32)[:, None]
    xs = np.arange(w, dtype=np.float32)[None, :]
    dist_center = np.abs(xs - cx)

    # Irregular broken asphalt edge modulated by periodic noise
    edge_jag = (n_coarse - 0.5) * 9.0 + (n_med - 0.5) * 4.5 + (n_fine - 0.5) * 2.0
    asphalt_edge = half_road + edge_jag
    shoulder_edge = half_road + 14.0 + (n_coarse - 0.5) * 10.0 + (n_med - 0.5) * 4.0

    in_asphalt = dist_center <= asphalt_edge
    in_shoulder = (dist_center > asphalt_edge) & (dist_center <= shoulder_edge)

    # Base pixel-art asphalt grain
    grain = n_coarse * 0.40 + n_med * 0.35 + n_fine * 0.25
    rgb = np.zeros((h, w, 3), dtype=np.float32)
    alpha = np.zeros((h, w), dtype=np.float32)

    # Quantize asphalt into subtle crisp pixel bands
    band = np.where(grain < 0.38, 0.0, np.where(grain < 0.72, 0.5, 1.0))
    road_rgb = np.where(
        band[:, :, None] < 0.25,
        asphalt_dark,
        np.where(band[:, :, None] < 0.75, asphalt_mid, asphalt_light),
    )

    # Worn twin tire tracks along the convoy's travel lane (slightly offset around center)
    rut_left = np.exp(-((xs - (cx - 12.0)) ** 2) / 28.0)
    rut_right = np.exp(-((xs - (cx + 12.0)) ** 2) / 28.0)
    rut_mask = np.clip(rut_left + rut_right, 0.0, 1.0)
    road_rgb = road_rgb * (1.0 - rut_mask[:, :, None] * 0.16)

    # Also subtle faint older opposite-lane ruts
    old_rut = np.exp(-((xs - (cx - 34.0)) ** 2) / 24.0) + np.exp(-((xs - (cx + 34.0)) ** 2) / 24.0)
    road_rgb = road_rgb * (1.0 - np.clip(old_rut, 0.0, 1.0)[:, :, None] * 0.08)

    # Sand/dust blowing across asphalt edges
    edge_prox = np.clip(1.0 - (asphalt_edge - dist_center) / 16.0, 0.0, 1.0)
    dust_chance = edge_prox * 0.75 + (n_coarse - 0.35) * 0.45
    dust_mask = in_asphalt & (dust_chance > 0.52) & (n_fine > 0.32)
    road_rgb = np.where(dust_mask[:, :, None], road_rgb * 0.42 + dust_drift * 0.58, road_rgb)

    # Broken crumbled dark rim at exact asphalt edge
    broken_rim = in_asphalt & (dist_center > asphalt_edge - 2.2)
    road_rgb = np.where(broken_rim[:, :, None], crack_col * 0.7 + shoulder_dirt * 0.3, road_rgb)

    # Faded weathered dashed highway centerline (2 dashes per 256px strip -> seamless loop!)
    dash_y = (ys % 64.0)
    is_dash = (dash_y >= 10.0) & (dash_y <= 40.0) & (np.abs(xs - cx) <= 1.8) & in_asphalt
    # Erode paint chips organically
    paint_wear = (n_med * 0.65 + n_fine * 0.35) > 0.36
    is_dash = is_dash & paint_wear & (~dust_mask)
    road_rgb = np.where(is_dash[:, :, None], stripe_ochre, road_rgb)

    # Faded weathered shoulder lines (broken/eroded)
    is_edge_line = (np.abs(dist_center - (half_road - 9.0)) <= 1.1) & in_asphalt
    edge_paint_wear = (n_coarse * 0.55 + n_med * 0.30 + n_fine * 0.15) > 0.44
    is_edge_line = is_edge_line & edge_paint_wear & (~dust_mask)
    road_rgb = np.where(is_edge_line[:, :, None], stripe_edge, road_rgb)

    # Assign asphalt pixels
    rgb[in_asphalt] = road_rgb[in_asphalt]
    alpha[in_asphalt] = 1.0

    # Eroded dusty gravel shoulder fading cleanly into the surrounding wasteland tile
    shoulder_t = np.clip((dist_center - asphalt_edge) / np.maximum(1.0, shoulder_edge - asphalt_edge), 0.0, 1.0)
    # Ordered pixel-dither alpha falloff for crisp pixel art blend
    bayer = np.array([[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]], dtype=np.float32) / 16.0
    bayer_tile = np.tile(bayer, (h // 4, w // 4))
    shoulder_vis = in_shoulder & ((1.0 - shoulder_t) > bayer_tile * 0.92)
    sh_rgb = shoulder_dirt * (0.85 + 0.25 * n_fine[:, :, None])
    rgb[shoulder_vis] = sh_rgb[shoulder_vis]
    alpha[shoulder_vis] = 0.82

    # Procedural branching asphalt tar cracks (wrapped vertically for seamless loop!)
    py_rng = random.Random(903)
    for _ in range(18):
        x = py_rng.uniform(cx - half_road + 6, cx + half_road - 6)
        y = py_rng.uniform(0, h)
        steps = py_rng.randint(14, 34)
        ang = py_rng.uniform(-math.pi, math.pi)
        for _s in range(steps):
            ix = int(round(x))
            iy = int(round(y)) % h
            if 0 <= ix < w and in_asphalt[iy, ix]:
                rgb[iy, ix] = crack_col
                if py_rng.random() < 0.28 and ix + 1 < w and in_asphalt[iy, ix + 1]:
                    rgb[iy, ix + 1] = asphalt_dark
            ang += py_rng.uniform(-0.55, 0.55)
            x += math.cos(ang) * 1.15
            y += math.sin(ang) * 1.15

    # Scattered dark oil smudges & tiny roadside gravel pebbles
    for _ in range(95):
        px = py_rng.randint(8, w - 9)
        py = py_rng.randint(0, h - 1)
        if alpha[py, px] > 0.5:
            col = crack_col if py_rng.random() < 0.45 else dust_drift
            rgb[py, px] = col

    img[:, :, :3] = np.clip(np.round(rgb), 0, 255).astype(np.uint8)
    img[:, :, 3] = np.clip(np.round(alpha * 255.0), 0, 255).astype(np.uint8)
    write_png(OUT_DIR / "menu_highway_strip.png", img)
    write_png(PREVIEW_DIR / "preview_highway_strip.png", np.repeat(np.repeat(img, 2, axis=0), 2, axis=1))


def generate_ember_crest() -> None:
    """Create a restrained 24x24 retro-industrial iron & glowing-ember pixel crest (zero neon)."""
    s = 24
    img = np.zeros((s, s, 4), dtype=np.uint8)

    ink = (14, 15, 19, 255)
    iron_dark = (36, 40, 46, 255)
    iron_mid = (62, 67, 74, 255)
    iron_hi = (98, 102, 106, 255)
    rust = (96, 56, 38, 255)
    ember_deep = (148, 56, 24, 255)
    ember_mid = (206, 98, 36, 255)
    ember_core = (238, 166, 84, 255)
    ember_hot = (250, 224, 168, 255)

    cx, cy = 11.5, 11.5
    for y in range(s):
        for x in range(s):
            dx = abs(x - cx)
            dy = abs(y - cy)
            manh = dx + dy
            # Octagonal/diamond heavy industrial lantern badge
            if manh <= 10.6 and dx <= 8.6 and dy <= 10.6:
                if manh >= 9.4 or dx >= 7.8:
                    img[y, x] = ink
                elif manh >= 8.2 or dx >= 6.8:
                    img[y, x] = iron_hi if (x + y) < 22 else iron_dark
                elif manh >= 6.2:
                    img[y, x] = rust if ((x + y) % 5 == 0) else iron_mid
                elif manh >= 5.1:
                    img[y, x] = ink
                elif manh >= 3.6:
                    img[y, x] = ember_deep
                elif manh >= 2.2:
                    img[y, x] = ember_mid
                elif manh >= 1.1:
                    img[y, x] = ember_core
                else:
                    img[y, x] = ember_hot

    # Subtle horizontal riveted wing ticks on left and right
    for y in (10, 11, 12, 13):
        for x in (0, 1, 2, 21, 22, 23):
            if y in (10, 13) or x in (0, 23):
                img[y, x] = ink
            else:
                img[y, x] = iron_hi if y == 11 else iron_dark

    # Save 2x crisp nearest-neighbor
    scaled = np.repeat(np.repeat(img, 2, axis=0), 2, axis=1)
    write_png(OUT_DIR / "menu_ember_crest.png", scaled)
    write_png(PREVIEW_DIR / "preview_ember_crest.png", np.repeat(np.repeat(scaled, 3, axis=0), 3, axis=1))


if __name__ == "__main__":
    generate_highway_strip()
    generate_ember_crest()
    print("Generated menu_highway_strip.png and menu_ember_crest.png")
