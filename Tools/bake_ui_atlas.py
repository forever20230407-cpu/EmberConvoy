#!/usr/bin/env python3
"""High-bit Pixel Art UI Atlas Baker for Ember Convoy (2x Nearest-Neighbor PNGs)."""

from dataclasses import dataclass
from pathlib import Path
from PIL import Image

OUT_DIR = Path(__file__).resolve().parent.parent / "Assets" / "Sprites" / "UI"
OUT_DIR.mkdir(parents=True, exist_ok=True)

RgbaColor = tuple[int, int, int, int]
ChamferTuple = tuple[int, int, int, int]

# 基础装甲灰阶色板
TRANSPARENT: RgbaColor = (0, 0, 0, 0)
OUTLINE: RgbaColor = (9, 11, 14, 255)
ARMOR_VOID: RgbaColor = (12, 15, 21, 255)
ARMOR_DEEP: RgbaColor = (16, 20, 27, 255)
ARMOR_BASE: RgbaColor = (24, 30, 39, 255)
ARMOR_MID: RgbaColor = (31, 39, 50, 255)
ARMOR_PLATE: RgbaColor = (38, 47, 60, 255)
ARMOR_TRIM: RgbaColor = (54, 65, 81, 255)
ARMOR_HI: RgbaColor = (84, 99, 119, 255)
ARMOR_SPEC: RgbaColor = (126, 144, 168, 255)
ARMOR_SHAD: RgbaColor = (13, 17, 23, 255)
WHITE_SPEC: RgbaColor = (240, 247, 255, 255)

# 余烬橙（主车头 / 主动作按钮）
EMBER_DARK: RgbaColor = (98, 40, 12, 255)
EMBER_MID: RgbaColor = (204, 88, 22, 255)
EMBER_CORE: RgbaColor = (255, 138, 43, 255)
EMBER_BRIGHT: RgbaColor = (255, 193, 94, 255)
EMBER_WHITE: RgbaColor = (255, 240, 205, 255)

# 离子青（护盾 / 信息按钮）
ION_DARK: RgbaColor = (15, 62, 78, 255)
ION_MID: RgbaColor = (24, 154, 184, 255)
ION_CORE: RgbaColor = (46, 230, 255, 255)
ION_BRIGHT: RgbaColor = (162, 246, 255, 255)

# 聚变金（废铁 / 三合一升级）
GOLD_DARK: RgbaColor = (102, 68, 12, 255)
GOLD_MID: RgbaColor = (204, 144, 26, 255)
GOLD_CORE: RgbaColor = (255, 212, 71, 255)
GOLD_BRIGHT: RgbaColor = (255, 242, 168, 255)

# 辅助薄荷绿（支援光环）
MINT_DARK: RgbaColor = (16, 86, 68, 255)
MINT_MID: RgbaColor = (34, 176, 132, 255)
MINT_CORE: RgbaColor = (66, 245, 184, 255)
MINT_BRIGHT: RgbaColor = (185, 255, 230, 255)

# 火力青柠绿
LIME_DARK: RgbaColor = (30, 82, 32, 255)
LIME_CORE: RgbaColor = (116, 227, 107, 255)
LIME_BRIGHT: RgbaColor = (196, 255, 186, 255)

# 警戒猩红
CRIMSON_DARK: RgbaColor = (86, 22, 22, 255)
CRIMSON_MID: RgbaColor = (176, 42, 38, 255)
CRIMSON_CORE: RgbaColor = (255, 62, 54, 255)
CRIMSON_BRIGHT: RgbaColor = (255, 156, 146, 255)

# 警示条纹
HAZARD_YELLOW: RgbaColor = (216, 146, 28, 255)
HAZARD_DARK: RgbaColor = (20, 24, 30, 255)


@dataclass(frozen=True)
class PanelSpec:
    """九宫格切角装甲面板配置。"""

    filename: str
    width: int
    height: int
    chamfers: ChamferTuple
    fill: RgbaColor
    inner_fill: RgbaColor | None
    bevel_tl: RgbaColor
    bevel_br: RgbaColor
    inner_trim: RgbaColor
    accent: RgbaColor | None = None
    accent_corners: bool = False
    rivets: bool = True
    inset_margin: int = 4
    alpha_bg: int = 255


@dataclass(frozen=True)
class ButtonSpec:
    """机械切角按钮状态贴图配置。"""

    filename: str
    width: int
    height: int
    fill: RgbaColor
    top_highlight: RgbaColor
    bottom_shadow: RgbaColor
    inner_color: RgbaColor
    accent_edge: RgbaColor | None = None
    pressed: bool = False
    hazard_ends: bool = False
    disabled: bool = False


def new_canvas(width: int, height: int) -> Image.Image:
    return Image.new("RGBA", (width, height), TRANSPARENT)


def save_2x(img: Image.Image, filename: str) -> None:
    scaled = img.resize((img.width * 2, img.height * 2), Image.Resampling.NEAREST)
    scaled.save(OUT_DIR / filename)


def in_chamfer(x: int, y: int, width: int, height: int, chamfers: ChamferTuple) -> bool:
    if not (0 <= x < width and 0 <= y < height):
        return False

    c_tl, c_tr, c_bl, c_br = chamfers
    return (
        x + y >= c_tl
        and (width - 1 - x) + y >= c_tr
        and x + (height - 1 - y) >= c_bl
        and (width - 1 - x) + (height - 1 - y) >= c_br
    )


def chamfer_base(
    width: int,
    height: int,
    chamfers: ChamferTuple,
    fill: RgbaColor,
    border: RgbaColor = OUTLINE,
):
    img = new_canvas(width, height)
    pixels = img.load()
    neighbor_offsets = ((-1, 0), (1, 0), (0, -1), (0, 1))

    for y in range(height):
        for x in range(width):
            if not in_chamfer(x, y, width, height, chamfers):
                continue

            is_edge = any(
                not in_chamfer(x + dx, y + dy, width, height, chamfers)
                for dx, dy in neighbor_offsets
            )
            pixels[x, y] = border if is_edge else fill

    border_mask = [[pixels[x, y] == border for x in range(width)] for y in range(height)]
    return img, pixels, border_mask


def draw_chamfer_panel(spec: PanelSpec) -> Image.Image:
    width = spec.width
    height = spec.height
    body_fill = (*spec.fill[:3], spec.alpha_bg)

    img, pixels, border_mask = chamfer_base(width, height, spec.chamfers, body_fill, OUTLINE)
    c_tl, c_tr, c_bl, c_br = spec.chamfers

    # 绘制外框内侧高光与阴影斜边
    for y in range(1, height - 1):
        for x in range(1, width - 1):
            if pixels[x, y] == TRANSPARENT or border_mask[y][x]:
                continue

            top_edge = border_mask[y - 1][x]
            left_edge = border_mask[y][x - 1]
            bottom_edge = border_mask[y + 1][x]
            right_edge = border_mask[y][x + 1]

            if top_edge and left_edge:
                pixels[x, y] = ARMOR_SPEC if spec.accent is None else spec.accent
            elif top_edge or left_edge:
                pixels[x, y] = spec.bevel_tl
            elif bottom_edge or right_edge:
                pixels[x, y] = spec.bevel_br

    # 绘制内嵌凹槽面板
    if spec.inner_fill is not None and spec.inset_margin >= 3:
        margin = spec.inset_margin
        inner_w = width - margin * 2
        inner_h = height - margin * 2
        inner_chamfers = tuple(max(1, val - margin + 1) for val in spec.chamfers)
        inner_body = (*spec.inner_fill[:3], spec.alpha_bg)

        for iy in range(inner_h):
            for ix in range(inner_w):
                if not in_chamfer(ix, iy, inner_w, inner_h, inner_chamfers):
                    continue

                is_inner_tl = (
                    not in_chamfer(ix, iy - 1, inner_w, inner_h, inner_chamfers)
                    or not in_chamfer(ix - 1, iy, inner_w, inner_h, inner_chamfers)
                )
                is_inner_br = (
                    not in_chamfer(ix, iy + 1, inner_w, inner_h, inner_chamfers)
                    or not in_chamfer(ix + 1, iy, inner_w, inner_h, inner_chamfers)
                )

                if is_inner_tl:
                    pixels[ix + margin, iy + margin] = ARMOR_VOID
                elif is_inner_br:
                    pixels[ix + margin, iy + margin] = spec.inner_trim
                else:
                    pixels[ix + margin, iy + margin] = inner_body

    # 四角工业铆钉
    if spec.rivets and width >= 32 and height >= 32:
        rivet_positions = (
            (max(c_tl, 4), 2),
            (width - 2 - max(c_tr, 4), 2),
            (max(c_bl, 4), height - 4),
            (width - 2 - max(c_br, 4), height - 4),
        )
        for rx, ry in rivet_positions:
            if 2 <= rx < width - 3 and 2 <= ry < height - 3:
                pixels[rx, ry] = ARMOR_SPEC
                pixels[rx + 1, ry] = ARMOR_TRIM
                pixels[rx, ry + 1] = ARMOR_TRIM
                pixels[rx + 1, ry + 1] = OUTLINE

    # 可选四角高亮条纹
    if spec.accent is not None and spec.accent_corners:
        for dx in range(3):
            for y, cl, cr in ((1, c_tl, c_tr), (height - 2, c_bl, c_br)):
                if cl + 1 + dx < width // 2 - 2:
                    pixels[cl + 1 + dx, y] = spec.accent
                if width - 2 - cr - dx > width // 2 + 2:
                    pixels[width - 2 - cr - dx, y] = spec.accent

    return img


def draw_mech_button(spec: ButtonSpec) -> Image.Image:
    width = spec.width
    height = spec.height
    img, pixels, border_mask = chamfer_base(width, height, (3, 2, 2, 3), spec.fill)

    for y in range(1, height - 1):
        for x in range(1, width - 1):
            if pixels[x, y] == TRANSPARENT or border_mask[y][x]:
                continue

            tl_edge = border_mask[y - 1][x] or border_mask[y][x - 1]
            br_edge = border_mask[y + 1][x] or border_mask[y][x + 1]

            if spec.pressed:
                if tl_edge:
                    pixels[x, y] = spec.bottom_shadow
                elif br_edge:
                    pixels[x, y] = spec.top_highlight
                else:
                    pixels[x, y] = spec.inner_color
            elif tl_edge:
                pixels[x, y] = spec.top_highlight
            elif br_edge or (y == height - 3 and not spec.disabled):
                pixels[x, y] = spec.bottom_shadow
            elif y == 2 and spec.accent_edge is not None:
                pixels[x, y] = spec.accent_edge
            else:
                pixels[x, y] = spec.inner_color

    if spec.hazard_ends and not spec.disabled:
        end_columns = (2, 3, 4, width - 5, width - 4, width - 3)
        for y in range(3, height - 3):
            for x in end_columns:
                if not border_mask[y][x] and pixels[x, y] != TRANSPARENT:
                    pixels[x, y] = HAZARD_YELLOW if (x + y) % 4 < 2 else HAZARD_DARK

    return img


def bake_panels() -> None:
    panel_specs = [
        PanelSpec(
            filename="panel_armor_main.png",
            width=48,
            height=48,
            chamfers=(5, 5, 5, 5),
            fill=ARMOR_PLATE,
            inner_fill=ARMOR_BASE,
            bevel_tl=ARMOR_HI,
            bevel_br=ARMOR_SHAD,
            inner_trim=ARMOR_TRIM,
            rivets=True,
            inset_margin=4,
            alpha_bg=246,
        ),
        PanelSpec(
            filename="panel_armor_sub.png",
            width=36,
            height=36,
            chamfers=(3, 3, 3, 3),
            fill=ARMOR_MID,
            inner_fill=ARMOR_DEEP,
            bevel_tl=ARMOR_HI,
            bevel_br=ARMOR_SHAD,
            inner_trim=ARMOR_TRIM,
            rivets=True,
            inset_margin=3,
            alpha_bg=238,
        ),
        PanelSpec(
            filename="panel_slot_active.png",
            width=40,
            height=40,
            chamfers=(4, 4, 4, 4),
            fill=ARMOR_PLATE,
            inner_fill=ARMOR_DEEP,
            bevel_tl=ARMOR_HI,
            bevel_br=ARMOR_SHAD,
            inner_trim=ARMOR_TRIM,
            rivets=True,
            inset_margin=3,
            alpha_bg=248,
        ),
        PanelSpec(
            filename="panel_slot_tractor.png",
            width=40,
            height=40,
            chamfers=(4, 4, 4, 4),
            fill=(44, 38, 36, 255),
            inner_fill=(22, 18, 17, 255),
            bevel_tl=EMBER_CORE,
            bevel_br=EMBER_DARK,
            inner_trim=(92, 56, 32, 255),
            accent=EMBER_BRIGHT,
            accent_corners=True,
            rivets=True,
            inset_margin=3,
            alpha_bg=250,
        ),
        PanelSpec(
            filename="panel_slot_empty.png",
            width=40,
            height=40,
            chamfers=(4, 4, 4, 4),
            fill=ARMOR_VOID,
            inner_fill=(10, 13, 18, 255),
            bevel_tl=ARMOR_TRIM,
            bevel_br=OUTLINE,
            inner_trim=ARMOR_BASE,
            rivets=False,
            inset_margin=3,
            alpha_bg=205,
        ),
        PanelSpec(
            filename="panel_slot_fusion.png",
            width=40,
            height=40,
            chamfers=(4, 4, 4, 4),
            fill=(56, 46, 20, 255),
            inner_fill=(24, 21, 14, 255),
            bevel_tl=GOLD_CORE,
            bevel_br=GOLD_DARK,
            inner_trim=GOLD_MID,
            accent=GOLD_BRIGHT,
            accent_corners=True,
            rivets=True,
            inset_margin=3,
            alpha_bg=252,
        ),
        PanelSpec(
            filename="panel_slot_drop_target.png",
            width=40,
            height=40,
            chamfers=(4, 4, 4, 4),
            fill=ION_DARK,
            inner_fill=(10, 28, 36, 255),
            bevel_tl=ION_CORE,
            bevel_br=ION_MID,
            inner_trim=ION_CORE,
            accent=ION_BRIGHT,
            accent_corners=True,
            rivets=False,
            inset_margin=3,
            alpha_bg=225,
        ),
        PanelSpec(
            filename="panel_supply_bay.png",
            width=40,
            height=40,
            chamfers=(2, 2, 5, 5),
            fill=ARMOR_PLATE,
            inner_fill=ARMOR_DEEP,
            bevel_tl=ARMOR_HI,
            bevel_br=ARMOR_SHAD,
            inner_trim=ARMOR_TRIM,
            rivets=True,
            inset_margin=3,
            alpha_bg=248,
        ),
        PanelSpec(
            filename="panel_inspector.png",
            width=40,
            height=40,
            chamfers=(4, 4, 4, 4),
            fill=ARMOR_MID,
            inner_fill=(11, 16, 22, 255),
            bevel_tl=ARMOR_HI,
            bevel_br=ARMOR_SHAD,
            inner_trim=ION_DARK,
            accent=ION_CORE,
            accent_corners=True,
            rivets=True,
            inset_margin=3,
            alpha_bg=248,
        ),
        PanelSpec(
            filename="panel_armor_alert.png",
            width=40,
            height=40,
            chamfers=(5, 5, 5, 5),
            fill=(42, 22, 24, 255),
            inner_fill=(20, 12, 14, 255),
            bevel_tl=CRIMSON_CORE,
            bevel_br=CRIMSON_DARK,
            inner_trim=CRIMSON_MID,
            accent=CRIMSON_BRIGHT,
            accent_corners=True,
            rivets=True,
            inset_margin=4,
            alpha_bg=250,
        ),
    ]

    for spec in panel_specs:
        img = draw_chamfer_panel(spec)
        if spec.filename == "panel_slot_empty.png":
            pixels = img.load()
            for i in range(4):
                corner_brackets = (
                    (5 + i, 5),
                    (5, 5 + i),
                    (34 - i, 5),
                    (34, 5 + i),
                    (5 + i, 34),
                    (5, 34 - i),
                    (34 - i, 34),
                    (34, 34 - i),
                )
                for x, y in corner_brackets:
                    pixels[x, y] = ARMOR_TRIM

        save_2x(img, spec.filename)


def bake_buttons() -> None:
    button_specs = [
        ButtonSpec("btn_mech_normal.png", 32, 22, ARMOR_PLATE, ARMOR_HI, ARMOR_SHAD, ARMOR_MID),
        ButtonSpec("btn_mech_hover.png", 32, 22, ARMOR_TRIM, ARMOR_SPEC, ARMOR_SHAD, ARMOR_PLATE, accent_edge=ION_CORE),
        ButtonSpec("btn_mech_pressed.png", 32, 22, ARMOR_DEEP, ARMOR_TRIM, ARMOR_VOID, (20, 26, 34, 255), pressed=True),
        ButtonSpec("btn_mech_disabled.png", 32, 22, ARMOR_DEEP, ARMOR_BASE, ARMOR_VOID, ARMOR_VOID, disabled=True),
        ButtonSpec("btn_ember_normal.png", 36, 26, EMBER_MID, EMBER_BRIGHT, EMBER_DARK, (186, 76, 18, 255), accent_edge=EMBER_CORE, hazard_ends=True),
        ButtonSpec("btn_ember_hover.png", 36, 26, EMBER_CORE, EMBER_WHITE, EMBER_DARK, EMBER_CORE, accent_edge=EMBER_BRIGHT, hazard_ends=True),
        ButtonSpec("btn_ember_pressed.png", 36, 26, EMBER_DARK, EMBER_CORE, (64, 24, 8, 255), (132, 52, 14, 255), pressed=True, hazard_ends=True),
        ButtonSpec("btn_ion_normal.png", 32, 22, ION_DARK, ION_CORE, (10, 38, 50, 255), (18, 56, 72, 255), accent_edge=ION_MID),
        ButtonSpec("btn_ion_hover.png", 32, 22, ION_MID, ION_BRIGHT, ION_DARK, (26, 98, 122, 255), accent_edge=ION_CORE),
        ButtonSpec("btn_ion_pressed.png", 32, 22, (12, 34, 44, 255), ION_MID, (8, 24, 32, 255), (14, 42, 54, 255), pressed=True),
        ButtonSpec("btn_fusion_normal.png", 36, 24, GOLD_MID, GOLD_BRIGHT, GOLD_DARK, (166, 112, 18, 255), accent_edge=GOLD_CORE),
        ButtonSpec("btn_fusion_hover.png", 36, 24, GOLD_CORE, EMBER_WHITE, GOLD_DARK, (216, 158, 30, 255), accent_edge=GOLD_BRIGHT),
        ButtonSpec("btn_fusion_pressed.png", 36, 24, GOLD_DARK, GOLD_CORE, (68, 44, 8, 255), (118, 78, 12, 255), pressed=True),
        ButtonSpec("btn_danger_normal.png", 32, 22, CRIMSON_DARK, CRIMSON_CORE, (54, 14, 16, 255), (72, 22, 24, 255), accent_edge=CRIMSON_MID),
        ButtonSpec("btn_danger_hover.png", 32, 22, CRIMSON_MID, CRIMSON_BRIGHT, CRIMSON_DARK, (126, 34, 34, 255), accent_edge=CRIMSON_CORE),
        ButtonSpec("btn_danger_pressed.png", 32, 22, (46, 14, 16, 255), CRIMSON_MID, (32, 10, 12, 255), (50, 16, 18, 255), pressed=True),
    ]

    for spec in button_specs:
        save_2x(draw_mech_button(spec), spec.filename)


def bake_signature_hardware() -> None:
    # 车厢连接挂钩图标（已激活 / 空槽 / 光环连接）
    for mode in ("active", "empty", "aura"):
        img = new_canvas(20, 16)
        pixels = img.load()

        rail_hi = ARMOR_SPEC if mode != "empty" else ARMOR_TRIM
        rail_mid = ARMOR_TRIM if mode != "empty" else ARMOR_BASE
        pin_core = EMBER_CORE if mode == "active" else MINT_CORE if mode == "aura" else ARMOR_MID
        pin_hi = EMBER_BRIGHT if mode == "active" else MINT_BRIGHT if mode == "aura" else ARMOR_TRIM

        for y in range(3, 13):
            for x in (0, 1, 2, 17, 18, 19):
                pixels[x, y] = OUTLINE if y in (3, 12) or x in (0, 19) else rail_mid
            pixels[1, 4] = rail_hi
            pixels[18, 4] = rail_hi

        for x in range(3, 17):
            row_colors = (
                (4, OUTLINE),
                (5, rail_hi),
                (6, rail_mid),
                (7, OUTLINE),
                (8, OUTLINE),
                (9, rail_hi),
                (10, rail_mid),
                (11, OUTLINE),
            )
            for y, color in row_colors:
                pixels[x, y] = color

        center_fill = ARMOR_PLATE if mode != "empty" else ARMOR_DEEP
        for y in range(4, 12):
            for x in range(7, 13):
                is_collar_edge = y in (4, 11) or x in (7, 12)
                pixels[x, y] = OUTLINE if is_collar_edge else center_fill

        pixels[8, 5] = rail_hi
        pixels[9, 5] = rail_hi

        for y in (7, 8):
            for x in (9, 10):
                pixels[x, y] = pin_core
        pixels[9, 7] = pin_hi

        if mode == "aura":
            for x in range(1, 19):
                if x < 7 or x > 12:
                    pixels[x, 7] = MINT_CORE
                    pixels[x, 8] = MINT_BRIGHT if x % 3 == 0 else MINT_MID
            pixels[8, 7] = MINT_BRIGHT
            pixels[11, 8] = MINT_BRIGHT

        save_2x(img, f"coupler_hitch_{mode}.png")

    energy_frame = draw_chamfer_panel(
        PanelSpec(
            filename="energy_bar_frame.png",
            width=24,
            height=12,
            chamfers=(2, 2, 2, 2),
            fill=ARMOR_TRIM,
            inner_fill=ARMOR_VOID,
            bevel_tl=ARMOR_SHAD,
            bevel_br=ARMOR_HI,
            inner_trim=OUTLINE,
            rivets=False,
            inset_margin=2,
        )
    )
    save_2x(energy_frame, "energy_bar_frame.png")

    # 黄黑警戒条纹贴图
    hazard = new_canvas(16, 6)
    h_pixels = hazard.load()
    for y in range(6):
        for x in range(16):
            if y in (0, 5):
                h_pixels[x, y] = OUTLINE
            else:
                h_pixels[x, y] = HAZARD_YELLOW if ((x + y) // 4) % 2 == 0 else HAZARD_DARK
    save_2x(hazard, "hazard_strip_tile.png")

    # 7 色状态指示灯
    leds = {
        "led_off.png": (ARMOR_BASE, ARMOR_TRIM, ARMOR_MID),
        "led_ember.png": (EMBER_DARK, EMBER_CORE, EMBER_WHITE),
        "led_ion.png": (ION_DARK, ION_CORE, ION_BRIGHT),
        "led_mint.png": (MINT_DARK, MINT_CORE, MINT_BRIGHT),
        "led_gold.png": (GOLD_DARK, GOLD_CORE, GOLD_BRIGHT),
        "led_crimson.png": (CRIMSON_DARK, CRIMSON_CORE, CRIMSON_BRIGHT),
        "led_lime.png": (LIME_DARK, LIME_CORE, LIME_BRIGHT),
    }
    for fname, (dark, core, specular) in leds.items():
        led_img = new_canvas(6, 6)
        led_px = led_img.load()
        for y in range(6):
            for x in range(6):
                if x in (0, 5) and y in (0, 5):
                    continue
                led_px[x, y] = OUTLINE if x in (0, 5) or y in (0, 5) else dark

        for y in (2, 3):
            for x in (2, 3):
                led_px[x, y] = core
        led_px[1, 1] = core
        led_px[2, 2] = specular
        save_2x(led_img, fname)


def draw_pattern(encoded: str, palette: dict[str, RgbaColor]) -> Image.Image:
    rows = encoded.split("/")
    img = new_canvas(len(rows[0]), len(rows))
    pixels = img.load()

    for y, row in enumerate(rows):
        for x, char in enumerate(row):
            if char in palette:
                pixels[x, y] = palette[char]

    return img


def bake_icons() -> None:
    palette: dict[str, RgbaColor] = {
        ".": TRANSPARENT,
        "k": OUTLINE,
        "s": ARMOR_SPEC,
        "h": ARMOR_HI,
        "m": ARMOR_TRIM,
        "d": ARMOR_BASE,
        "o": EMBER_CORE,
        "O": EMBER_BRIGHT,
        "e": EMBER_DARK,
        "c": ION_CORE,
        "C": ION_BRIGHT,
        "i": ION_DARK,
        "g": GOLD_CORE,
        "G": GOLD_BRIGHT,
        "y": GOLD_MID,
        "a": MINT_CORE,
        "A": MINT_BRIGHT,
        "n": MINT_DARK,
        "l": LIME_CORE,
        "L": LIME_BRIGHT,
        "r": CRIMSON_CORE,
        "R": CRIMSON_BRIGHT,
        "b": CRIMSON_DARK,
        "w": WHITE_SPEC,
    }

    icons = {
        "icon_scrap.png":      ".....kkkk...../....kGggyk..../..kkkGggyk.k../.kGgkggyykGgk./.kggkGggykggk./..kkGgyykkky../.kkGgkkkkGgyk./.kGgykddkgyyk./.kgyykddkyyyk./..kgykkkkgyk../.kGgyygggyGyk./.kgykgyyykgyk./..kkkgyyykkk../.....kkkk.....",
        "icon_convoy.png":     "............../....kkkkkkk.../...kshmmmdok../..kshmmmdoOk../.kssmmmmddook./kssmmmmmmdook./kshmmmmmmdoOk./kddmmmmmmddokk/kkddddddddkkek/.kskkddkskk.../.kmmkddkmmk.../..kk....kk..../............../..............",
        "icon_reroll.png":     "....kkkkkk..../..kkCCccCkk.../.kCckkkkkcCk../.kck..k..kcck./kck..kCk..kck./kck.kCck..kkk./kkk..kk......./.......kk..kkk/.kkk..kcCk.kck/.kck..kCk..kck/.kcck..k..kck./..kCckkkkkcCk./...kkCccCCkk../....kkkkkk....",
        "icon_fusion.png":     ".....kkkk...../....kGggGk..../....kGwwGk..../.....kggk...../...kk.kk.kk.../..kGgkGGkgGk../.kGggGwwGggGk./.kGggGwwGggGk./..kggkGGkggk../.kkkk.kk.kkkk./kGggk....kggGk/kGwgk....kgwGk/.kkk......kkk./..............",
        "icon_launch.png":     "............../.kkk....kkk.../.kOOk...kOOk../..kOOk...kOOk./...kOok...kOok/....kwok...kwo/....kwok...kwo/...kOok...kOok/..kOOk...kOOk./.kOOk...kOOk../.kkk....kkk.../............../............../..............",
        "icon_dismantle.png":  "....kk..kk..../...kRrkkrRk.../..kRrk..krRk../..krk.kk.krk../..krkksskkrk../...kkshmmkk.../....kshmmk..../....ksmmdk..../....ksmmdk..../...kssmmddk.../...kshmmddk.../....kkkkkk..../............../..............",
        "icon_shield.png":     "....kkkkkk..../..kkCCccCCkk../.kCCccccccCCk./.kCccwwwwccCk./.kCccwCCwccCk./.kCccwccwccCk./.kCccwwwwccCk./..kCccccccCk../..kCcciiicCk../...kCciicCk.../....kCccCk..../.....kCCk...../......kk....../..............",
        "icon_nitro.png":      "......kkkk..../.....kOook..../....kOOok...../...kOwwok...../..kOOwookkkk../.kOOwwOOOOOk../.kkkkkwwOOk.../.....kOwwk..../....kOOok...../...kOook....../..kOook......./..kOek......../..kkk........./..............",
        "icon_wave.png":       "....kkkkkk..../..kkshmmshkk../.kshddddddhsk./.ksdkkOOkkdsk./kshdkOkkOkdhsk/ksddkOkwkOddsk/ksddkOwwwOddsk/ksddkOkwkOddsk/kshdkOkkOkdhsk/.ksdkkOOkkdsk./.kshddddddhsk./..kkshmmshkk../....kkkkkk..../..............",
        "icon_skull.png":      "....kkkkkk..../..kkshhhhskk../.kshhhhhhhhsk./.kshhsssshhsk./.kshddddddhsk./.kshdkkkdhksk./.kshdkrdkdksk./..kshddkdhsk../...kshhhhsk.../...ksdkdksk.../...ksdkdksk.../....kkkkkk..../............../..............",
        "icon_lock.png":       "....kkkkkk..../...kshmmhsk.../..ksk....ksk../..ksk....ksk../.kkkkkkkkkkkk./.kshmmmmmmhsk./.ksmoOmmOomsk./.ksmoOkkOomsk./.ksmmmkkmmmsk./.ksmmmkkmmmsk./.kddddddddddk./..kkkkkkkkkk../............../..............",
        "icon_arrow_l.png":    "............../.......kkk..../......kCCk..../.....kCCck..../....kCCcck..../...kCCccck..../..kCCcccck..../..kCCcccck..../...kCCccck..../....kCCcck..../.....kCCck..../......kCCk..../.......kkk..../..............",
        "icon_arrow_r.png":    "............../....kkk......./....kCCk....../....kcCCk...../....kccCCk..../....kcccCCk.../....kccccCCk../....kccccCCk../....kcccCCk.../....kccCCk..../....kcCCk...../....kCCk....../....kkk......./..............",
        "icon_role_gun.png":   "......kk....../....kkLLkk..../..kkLkkkkLkk../.kLkk....kkLk./.kLk..kk..kLk./.kk..kLLk..kk./kLkk.kLwk.kkLk/kLkk.kwwk.kkLk/.kk..kLLk..kk./.kLk..kk..kLk./.kLkk....kkLk./..kkLkkkkLkk../....kkLLkk..../......kk......",
        "icon_role_saw.png":   ".....kkkk...../..kk.kOOk.kk../.kOOkkoOkkoOk./.koOkoOookOOk./..kkoOkkOokk../kkkOOkddkOOkkk/kOookdwwdkooOk/kOOokdwwdkoOOk/kkkOOkddkOOkkk/..kkoOkkOokk../.kOOkkoOokoOk./.koOkkOokkOOk./..kk.kOOk.kk../.....kkkk.....",
        "icon_role_gen.png":   "............../..kkkk..kkkk../.kGggk..kggGk./.kGggk..kggGk./.kGggk..kggGk./.kGggk..kggGk./.kshsk..kshsk./.kshsk..kshsk./.kshskkkkshsk./..kshmmmmhsk../...kshmmhsk.../....kkkkkk..../............../..............",
        "icon_role_sup.png":   ".....kkkk...../....kAAaak..../....kAwwak..../....kAaaak..../.kkkkAaaakkkk./kAAaaAwwaaAAak/kAwwAAwwAAwwak/kAaaaAwwaaaaak/.kkkkAaaakkkk./....kAaaak..../....kAwwak..../....kAAaak..../.....kkkk...../..............",
        "icon_pip_filled.png": "....k..../...kGk.../..kGwgk../.kGwwggk./kGwwwggyk/.kGggggk./..kggyk../...kyk.../....k....",
        "icon_pip_empty.png":  "....k..../...kmk.../..kmddk../.kmdddkk./kmdddddkk/.kddddkk./..kddkk../...kkk.../....k....",
    }

    for fname, pattern in icons.items():
        save_2x(draw_pattern(pattern, palette), fname)

    # 主标题徽章：余烬核心 + 两侧机械翼片
    emblem = new_canvas(48, 24)
    ep = emblem.load()

    for y in range(24):
        for x in range(48):
            dx = abs(x - 23.5)
            dy = abs(y - 11.5)
            diamond_dist = dx + dy * 1.1

            if diamond_dist <= 9.5 and dy <= 7.5:
                if diamond_dist >= 8.2 or dy >= 6.6:
                    ep[x, y] = OUTLINE
                elif diamond_dist >= 6.8:
                    ep[x, y] = ARMOR_HI if y < 12 else ARMOR_TRIM
                elif diamond_dist >= 5.2:
                    ep[x, y] = OUTLINE
                elif diamond_dist >= 3.5:
                    ep[x, y] = EMBER_CORE
                elif diamond_dist >= 2.0:
                    ep[x, y] = EMBER_BRIGHT
                else:
                    ep[x, y] = EMBER_WHITE
            elif 9.5 < dx <= 22.5:
                wing_top = 4 + int((dx - 9.5) * 0.32)
                wing_bottom = 19 - int((dx - 9.5) * 0.48)
                if wing_top <= y <= wing_bottom:
                    if y in (wing_top, wing_bottom) or dx >= 21.5:
                        ep[x, y] = OUTLINE
                    elif y == wing_top + 1:
                        ep[x, y] = ARMOR_SPEC
                    elif y == wing_bottom - 1:
                        ep[x, y] = ARMOR_SHAD
                    elif y in (11, 12):
                        ep[x, y] = ION_CORE if dx < 18.5 else ARMOR_TRIM
                    else:
                        ep[x, y] = ARMOR_PLATE

    save_2x(emblem, "emblem_ember_convoy.png")


if __name__ == "__main__":
    bake_panels()
    bake_buttons()
    bake_signature_hardware()
    bake_icons()
    print(f"Baked {len(list(OUT_DIR.glob('*.png')))} High-bit UI pixel assets into {OUT_DIR}")
