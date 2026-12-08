#!/usr/bin/env python3
"""
High-bit Pixel Art UI Atlas Baker for Ember Convoy (Wasteland Modularism)
Crafts crisp 1x art-pixel sprites in the "精工军用重械风 (Refined Military Heavy-Mech)"
aesthetic with the "余烬双核 (Ember Dual-Core)" palette, then saves exact 2x
Nearest-Neighbor PNGs into Assets/Sprites/UI/ so Godot StyleBoxTexture 9-slice
borders and TextureRect icons render at locked 2x High-bit pixel density on 1280x720.
"""

from pathlib import Path
from PIL import Image

OUT_DIR = Path(__file__).resolve().parent.parent / "Assets" / "Sprites" / "UI"
OUT_DIR.mkdir(parents=True, exist_ok=True)

# ==============================================================================
# EMBER DUAL-CORE PALETTE (RGBA)
# ==============================================================================
TRANSPARENT    = (0, 0, 0, 0)
OUTLINE        = (9, 11, 14, 255)       # #090B0E
ARMOR_VOID     = (12, 15, 21, 255)      # #0C0F15
ARMOR_DEEP     = (16, 20, 27, 255)      # #10141B
ARMOR_BASE     = (24, 30, 39, 255)      # #181E27
ARMOR_MID      = (31, 39, 50, 255)      # #1F2732
ARMOR_PLATE    = (38, 47, 60, 255)      # #262F3C
ARMOR_TRIM     = (54, 65, 81, 255)      # #364151
ARMOR_HI       = (84, 99, 119, 255)     # #546377
ARMOR_SPEC     = (126, 144, 168, 255)   # #7E90A8
ARMOR_SHAD     = (13, 17, 23, 255)      # #0D1117

# Energy Cores
EMBER_DARK     = (98, 40, 12, 255)
EMBER_MID      = (204, 88, 22, 255)
EMBER_CORE     = (255, 138, 43, 255)    # #FF8A2B
EMBER_BRIGHT   = (255, 193, 94, 255)    # #FFC15E
EMBER_WHITE    = (255, 240, 205, 255)

ION_DARK       = (15, 62, 78, 255)
ION_MID        = (24, 154, 184, 255)
ION_CORE       = (46, 230, 255, 255)    # #2EE6FF
ION_BRIGHT     = (162, 246, 255, 255)

GOLD_DARK      = (102, 68, 12, 255)
GOLD_MID       = (204, 144, 26, 255)
GOLD_CORE      = (255, 212, 71, 255)    # #FFD447
GOLD_BRIGHT    = (255, 242, 168, 255)

MINT_DARK      = (16, 86, 68, 255)
MINT_MID       = (34, 176, 132, 255)
MINT_CORE      = (66, 245, 184, 255)    # #42F5B8
MINT_BRIGHT    = (185, 255, 230, 255)

LIME_DARK      = (30, 82, 32, 255)
LIME_CORE      = (116, 227, 107, 255)   # #74E36B
LIME_BRIGHT    = (196, 255, 186, 255)

CRIMSON_DARK   = (86, 22, 22, 255)
CRIMSON_MID    = (176, 42, 38, 255)
CRIMSON_CORE   = (255, 62, 54, 255)     # #FF3E36
CRIMSON_BRIGHT = (255, 156, 146, 255)

HAZARD_YELLOW  = (216, 146, 28, 255)
HAZARD_DARK    = (20, 24, 30, 255)
WHITE_SPEC     = (240, 247, 255, 255)


def new_canvas(w: int, h: int) -> Image.Image:
    return Image.new("RGBA", (w, h), TRANSPARENT)


def save_2x(img: Image.Image, name: str) -> None:
    out = img.resize((img.width * 2, img.height * 2), Image.Resampling.NEAREST)
    out.save(OUT_DIR / name)


def in_chamfer_rect(x: int, y: int, w: int, h: int, c_tl: int, c_tr: int, c_bl: int, c_br: int) -> bool:
    if x < 0 or y < 0 or x >= w or y >= h:
        return False
    if x + y < c_tl:
        return False
    if (w - 1 - x) + y < c_tr:
        return False
    if x + (h - 1 - y) < c_bl:
        return False
    if (w - 1 - x) + (h - 1 - y) < c_br:
        return False
    return True


def draw_chamfer_panel(
    w: int,
    h: int,
    chamfers=(4, 4, 4, 4),
    fill=ARMOR_BASE,
    inner_fill=None,
    outer_border=OUTLINE,
    bevel_tl=ARMOR_HI,
    bevel_br=ARMOR_SHAD,
    inner_trim=ARMOR_TRIM,
    accent=None,
    accent_corners=False,
    rivets=True,
    inset_margin=4,
    alpha_bg=255,
) -> Image.Image:
    """Renders a 45-degree chamfered High-bit armored hardware panel."""
    img = new_canvas(w, h)
    px = img.load()
    c_tl, c_tr, c_bl, c_br = chamfers

    # Helper to apply alpha to interior fill if desired
    def with_a(col, a):
        return (col[0], col[1], col[2], a)

    # 1. Fill shape + crisp 1px outer outline
    for y in range(h):
        for x in range(w):
            if not in_chamfer_rect(x, y, w, h, c_tl, c_tr, c_bl, c_br):
                continue
            # Check 4-neighbors to detect boundary
            is_edge = (
                not in_chamfer_rect(x - 1, y, w, h, c_tl, c_tr, c_bl, c_br)
                or not in_chamfer_rect(x + 1, y, w, h, c_tl, c_tr, c_bl, c_br)
                or not in_chamfer_rect(x, y - 1, w, h, c_tl, c_tr, c_bl, c_br)
                or not in_chamfer_rect(x, y + 1, w, h, c_tl, c_tr, c_bl, c_br)
            )
            if is_edge:
                px[x, y] = outer_border
            else:
                px[x, y] = with_a(fill, alpha_bg)

    # 2. Directional 1px metallic outer bevel (compute from original outline mask to avoid in-place cascade!)
    outline_mask = [[px[x, y] == outer_border for x in range(w)] for y in range(h)]
    for y in range(1, h - 1):
        for x in range(1, w - 1):
            if px[x, y] == TRANSPARENT or outline_mask[y][x]:
                continue
            top_out = outline_mask[y - 1][x]
            left_out = outline_mask[y][x - 1]
            bot_out = outline_mask[y + 1][x]
            right_out = outline_mask[y][x + 1]

            if top_out and left_out:
                px[x, y] = ARMOR_SPEC if accent is None else accent
            elif top_out or left_out:
                px[x, y] = bevel_tl
            elif bot_out or right_out:
                px[x, y] = bevel_br

    # 3. Recessed inner cavity (gives layered heavy-plate mechanical depth)
    if inner_fill is not None and inset_margin >= 3:
        m = inset_margin
        ic_tl = max(1, c_tl - m + 1)
        ic_tr = max(1, c_tr - m + 1)
        ic_bl = max(1, c_bl - m + 1)
        ic_br = max(1, c_br - m + 1)
        iw, ih = w - m * 2, h - m * 2
        for iy in range(ih):
            for ix in range(iw):
                if not in_chamfer_rect(ix, iy, iw, ih, ic_tl, ic_tr, ic_bl, ic_br):
                    continue
                gx, gy = ix + m, iy + m
                top_e = not in_chamfer_rect(ix, iy - 1, iw, ih, ic_tl, ic_tr, ic_bl, ic_br)
                left_e = not in_chamfer_rect(ix - 1, iy, iw, ih, ic_tl, ic_tr, ic_bl, ic_br)
                bot_e = not in_chamfer_rect(ix, iy + 1, iw, ih, ic_tl, ic_tr, ic_bl, ic_br)
                right_e = not in_chamfer_rect(ix + 1, iy, iw, ih, ic_tl, ic_tr, ic_bl, ic_br)

                if top_e or left_e:
                    px[gx, gy] = ARMOR_VOID  # Recessed top/left shadow lip
                elif bot_e or right_e:
                    px[gx, gy] = inner_trim  # Recessed bottom/right catch-light
                else:
                    px[gx, gy] = with_a(inner_fill, alpha_bg)

    # 4. Restrained steel corner micro-rivets (inside the safe 9-patch corner margin!)
    if rivets and w >= 32 and h >= 32:
        # Place clean 2x2 pixel rivets neatly inside chamfer corners
        r_off_tl = max(c_tl + 2, 5)
        r_off_tr = max(c_tr + 2, 5)
        r_off_bl = max(c_bl + 2, 5)
        r_off_br = max(c_br + 2, 5)
        rivet_coords = [
            (r_off_tl, 2), (2, r_off_tl),
            (w - 1 - r_off_tr, 2), (w - 3, r_off_tr),
            (r_off_bl, h - 3), (2, h - 1 - r_off_bl),
            (w - 1 - r_off_br, h - 3), (w - 3, h - 1 - r_off_br),
        ]
        # Keep only the clean corner rivet set (4 corners, 1 rivet per corner)
        rivet_coords = [
            (max(c_tl, 4), 2),
            (w - 1 - max(c_tr, 4) - 1, 2),
            (max(c_bl, 4), h - 4),
            (w - 1 - max(c_br, 4) - 1, h - 4),
        ]
        for rx, ry in rivet_coords:
            if 2 <= rx < w - 3 and 2 <= ry < h - 3:
                px[rx, ry] = ARMOR_SPEC
                px[rx + 1, ry] = ARMOR_TRIM
                px[rx, ry + 1] = ARMOR_TRIM
                px[rx + 1, ry + 1] = OUTLINE

    # 5. Optional energized corner clamp ticks (signature Wasteland Modularism touch)
    if accent is not None and accent_corners:
        # Top-left & top-right corner energy lock ticks
        for dx in range(3):
            if c_tl + 1 + dx < w // 2 - 2:
                px[c_tl + 1 + dx, 1] = accent
            if w - 2 - c_tr - dx > w // 2 + 2:
                px[w - 2 - c_tr - dx, 1] = accent
        # Bottom-left & bottom-right ticks
        for dx in range(3):
            if c_bl + 1 + dx < w // 2 - 2:
                px[c_bl + 1 + dx, h - 2] = accent
            if w - 2 - c_br - dx > w // 2 + 2:
                px[w - 2 - c_br - dx, h - 2] = accent

    return img


def bake_panels():
    # 1. Main Armored Master Module (48x48 art -> 96x96 PNG, 9-patch margin 28px)
    p_main = draw_chamfer_panel(
        48, 48, chamfers=(5, 5, 5, 5),
        fill=ARMOR_PLATE, inner_fill=ARMOR_BASE,
        bevel_tl=ARMOR_HI, bevel_br=ARMOR_SHAD, inner_trim=ARMOR_TRIM,
        rivets=True, inset_margin=4, alpha_bg=246
    )
    save_2x(p_main, "panel_armor_main.png")

    # 2. Sub Armored HUD / Pod Module (36x36 art -> 72x72 PNG, margin 20px)
    p_sub = draw_chamfer_panel(
        36, 36, chamfers=(3, 3, 3, 3),
        fill=ARMOR_MID, inner_fill=ARMOR_DEEP,
        bevel_tl=ARMOR_HI, bevel_br=ARMOR_SHAD, inner_trim=ARMOR_TRIM,
        rivets=True, inset_margin=3, alpha_bg=238
    )
    save_2x(p_sub, "panel_armor_sub.png")

    # 3. Gantry Active Carriage Bay (40x40 art -> 80x80 PNG, margin 24px)
    p_slot = draw_chamfer_panel(
        40, 40, chamfers=(4, 4, 4, 4),
        fill=ARMOR_PLATE, inner_fill=ARMOR_DEEP,
        bevel_tl=ARMOR_HI, bevel_br=ARMOR_SHAD, inner_trim=ARMOR_TRIM,
        rivets=True, inset_margin=3, alpha_bg=248
    )
    save_2x(p_slot, "panel_slot_active.png")

    # 4. Gantry Main Tractor Command Bay (Ember accented)
    p_tractor = draw_chamfer_panel(
        40, 40, chamfers=(4, 4, 4, 4),
        fill=(44, 38, 36, 255), inner_fill=(22, 18, 17, 255),
        bevel_tl=EMBER_CORE, bevel_br=EMBER_DARK, inner_trim=(92, 56, 32, 255),
        accent=EMBER_BRIGHT, accent_corners=True, rivets=True, inset_margin=3, alpha_bg=250
    )
    save_2x(p_tractor, "panel_slot_tractor.png")

    # 5. Gantry Empty Open Socket (recessed dark dock with corner lock brackets)
    p_empty = draw_chamfer_panel(
        40, 40, chamfers=(4, 4, 4, 4),
        fill=ARMOR_VOID, inner_fill=(10, 13, 18, 255),
        bevel_tl=ARMOR_TRIM, bevel_br=OUTLINE, inner_trim=ARMOR_BASE,
        rivets=False, inset_margin=3, alpha_bg=205
    )
    px = p_empty.load()
    # Add crisp inner corner docking brackets
    for i in range(4):
        px[5 + i, 5] = ARMOR_TRIM
        px[5, 5 + i] = ARMOR_TRIM
        px[34 - i, 5] = ARMOR_TRIM
        px[34, 5 + i] = ARMOR_TRIM
        px[5 + i, 34] = ARMOR_TRIM
        px[5, 34 - i] = ARMOR_TRIM
        px[34 - i, 34] = ARMOR_TRIM
        px[34, 34 - i] = ARMOR_TRIM
    save_2x(p_empty, "panel_slot_empty.png")

    # 6. 3-in-1 Fusion Ready Highlight Bay (Molten Gold energized collar)
    p_fusion = draw_chamfer_panel(
        40, 40, chamfers=(4, 4, 4, 4),
        fill=(56, 46, 20, 255), inner_fill=(24, 21, 14, 255),
        bevel_tl=GOLD_CORE, bevel_br=GOLD_DARK, inner_trim=GOLD_MID,
        accent=GOLD_BRIGHT, accent_corners=True, rivets=True, inset_margin=3, alpha_bg=252
    )
    save_2x(p_fusion, "panel_slot_fusion.png")

    # 7. Drag-and-drop Target Lock Frame (Ion Cyan energized dock)
    p_drop = draw_chamfer_panel(
        40, 40, chamfers=(4, 4, 4, 4),
        fill=ION_DARK, inner_fill=(10, 28, 36, 255),
        bevel_tl=ION_CORE, bevel_br=ION_MID, inner_trim=ION_CORE,
        accent=ION_BRIGHT, accent_corners=True, rivets=False, inset_margin=3, alpha_bg=225
    )
    save_2x(p_drop, "panel_slot_drop_target.png")

    # 8. Supply Conveyor Cargo Bay (asymmetric industrial pallet cradle)
    p_supply = draw_chamfer_panel(
        40, 40, chamfers=(2, 2, 5, 5),
        fill=ARMOR_PLATE, inner_fill=ARMOR_DEEP,
        bevel_tl=ARMOR_HI, bevel_br=ARMOR_SHAD, inner_trim=ARMOR_TRIM,
        rivets=True, inset_margin=3, alpha_bg=248
    )
    save_2x(p_supply, "panel_supply_bay.png")

    # 9. Hardware Diagnostics Monitor Panel (Ion Cyan ticks, dark telemetry cavity)
    p_insp = draw_chamfer_panel(
        40, 40, chamfers=(4, 4, 4, 4),
        fill=ARMOR_MID, inner_fill=(11, 16, 22, 255),
        bevel_tl=ARMOR_HI, bevel_br=ARMOR_SHAD, inner_trim=ION_DARK,
        accent=ION_CORE, accent_corners=True, rivets=True, inset_margin=3, alpha_bg=248
    )
    save_2x(p_insp, "panel_inspector.png")

    # 10. Alert Crimson Panel (Game Over / Warning banner)
    p_alert = draw_chamfer_panel(
        40, 40, chamfers=(5, 5, 5, 5),
        fill=(42, 22, 24, 255), inner_fill=(20, 12, 14, 255),
        bevel_tl=CRIMSON_CORE, bevel_br=CRIMSON_DARK, inner_trim=CRIMSON_MID,
        accent=CRIMSON_BRIGHT, accent_corners=True, rivets=True, inset_margin=4, alpha_bg=250
    )
    save_2x(p_alert, "panel_armor_alert.png")


def draw_mech_button(
    w: int, h: int,
    fill, top_hi, bot_sh, inner_col, accent_edge=None,
    pressed=False, hazard_ends=False, disabled=False
) -> Image.Image:
    """Heavy industrial beveled mechanical switch with 45° asymmetric cut."""
    img = new_canvas(w, h)
    px = img.load()
    c_tl, c_tr, c_bl, c_br = (3, 2, 2, 3)

    for y in range(h):
        for x in range(w):
            if not in_chamfer_rect(x, y, w, h, c_tl, c_tr, c_bl, c_br):
                continue
            is_edge = (
                not in_chamfer_rect(x - 1, y, w, h, c_tl, c_tr, c_bl, c_br)
                or not in_chamfer_rect(x + 1, y, w, h, c_tl, c_tr, c_bl, c_br)
                or not in_chamfer_rect(x, y - 1, w, h, c_tl, c_tr, c_bl, c_br)
                or not in_chamfer_rect(x, y + 1, w, h, c_tl, c_tr, c_bl, c_br)
            )
            if is_edge:
                px[x, y] = OUTLINE
            else:
                px[x, y] = fill

    # Bevels & depth (read from immutable outline mask so pressed/dark shadows never cascade!)
    outline_mask = [[px[x, y] == OUTLINE for x in range(w)] for y in range(h)]
    for y in range(1, h - 1):
        for x in range(1, w - 1):
            if px[x, y] == TRANSPARENT or outline_mask[y][x]:
                continue
            top_e = outline_mask[y - 1][x]
            left_e = outline_mask[y][x - 1]
            bot_e = outline_mask[y + 1][x]
            right_e = outline_mask[y][x + 1]

            if pressed:
                if top_e or left_e:
                    px[x, y] = bot_sh
                elif bot_e or right_e:
                    px[x, y] = top_hi
                else:
                    px[x, y] = inner_col
            else:
                if top_e or left_e:
                    px[x, y] = top_hi
                elif bot_e or right_e:
                    px[x, y] = bot_sh
                elif y == h - 3 and not disabled:
                    px[x, y] = bot_sh  # 2px bottom mechanical lip thickness
                elif y == 2 and accent_edge is not None:
                    px[x, y] = accent_edge
                else:
                    px[x, y] = inner_col

    # Optional restrained micro hazard stripe ticks inside left & right ends
    if hazard_ends and not disabled:
        for y in range(3, h - 3):
            for x in (2, 3, 4, w - 5, w - 4, w - 3):
                if not outline_mask[y][x] and px[x, y] != TRANSPARENT:
                    px[x, y] = HAZARD_YELLOW if ((x + y) % 4 < 2) else HAZARD_DARK

    return img


def bake_buttons():
    # Neutral Steel Mech Switch
    save_2x(draw_mech_button(32, 22, ARMOR_PLATE, ARMOR_HI, ARMOR_SHAD, ARMOR_MID), "btn_mech_normal.png")
    save_2x(draw_mech_button(32, 22, ARMOR_TRIM, ARMOR_SPEC, ARMOR_SHAD, ARMOR_PLATE, accent_edge=ION_CORE), "btn_mech_hover.png")
    save_2x(draw_mech_button(32, 22, ARMOR_DEEP, ARMOR_TRIM, ARMOR_VOID, (20, 26, 34, 255), pressed=True), "btn_mech_pressed.png")
    save_2x(draw_mech_button(32, 22, ARMOR_DEEP, ARMOR_BASE, ARMOR_VOID, ARMOR_VOID, disabled=True), "btn_mech_disabled.png")

    # Ember Primary Master Latch (with restrained hazard ticks on ends)
    save_2x(draw_mech_button(36, 26, EMBER_MID, EMBER_BRIGHT, EMBER_DARK, (186, 76, 18, 255), accent_edge=EMBER_CORE, hazard_ends=True), "btn_ember_normal.png")
    save_2x(draw_mech_button(36, 26, EMBER_CORE, EMBER_WHITE, EMBER_DARK, EMBER_CORE, accent_edge=EMBER_BRIGHT, hazard_ends=True), "btn_ember_hover.png")
    save_2x(draw_mech_button(36, 26, EMBER_DARK, EMBER_CORE, (64, 24, 8, 255), (132, 52, 14, 255), pressed=True, hazard_ends=True), "btn_ember_pressed.png")

    # Ion Cyan Tactical Switch (Reroll / Install / Tech)
    save_2x(draw_mech_button(32, 22, ION_DARK, ION_CORE, (10, 38, 50, 255), (18, 56, 72, 255), accent_edge=ION_MID), "btn_ion_normal.png")
    save_2x(draw_mech_button(32, 22, ION_MID, ION_BRIGHT, ION_DARK, (26, 98, 122, 255), accent_edge=ION_CORE), "btn_ion_hover.png")
    save_2x(draw_mech_button(32, 22, (12, 34, 44, 255), ION_MID, (8, 24, 32, 255), (14, 42, 54, 255), pressed=True), "btn_ion_pressed.png")

    # Molten Gold Fusion Switch (3-in-1 Merge)
    save_2x(draw_mech_button(36, 24, GOLD_MID, GOLD_BRIGHT, GOLD_DARK, (166, 112, 18, 255), accent_edge=GOLD_CORE), "btn_fusion_normal.png")
    save_2x(draw_mech_button(36, 24, GOLD_CORE, EMBER_WHITE, GOLD_DARK, (216, 158, 30, 255), accent_edge=GOLD_BRIGHT), "btn_fusion_hover.png")
    save_2x(draw_mech_button(36, 24, GOLD_DARK, GOLD_CORE, (68, 44, 8, 255), (118, 78, 12, 255), pressed=True), "btn_fusion_pressed.png")

    # Alert Crimson Dismantle / Danger Switch
    save_2x(draw_mech_button(32, 22, CRIMSON_DARK, CRIMSON_CORE, (54, 14, 16, 255), (72, 22, 24, 255), accent_edge=CRIMSON_MID), "btn_danger_normal.png")
    save_2x(draw_mech_button(32, 22, CRIMSON_MID, CRIMSON_BRIGHT, CRIMSON_DARK, (126, 34, 34, 255), accent_edge=CRIMSON_CORE), "btn_danger_hover.png")
    save_2x(draw_mech_button(32, 22, (46, 14, 16, 255), CRIMSON_MID, (32, 10, 12, 255), (50, 16, 18, 255), pressed=True), "btn_danger_pressed.png")


def bake_signature_hardware():
    # 1. Mechanical Hitch Coupler (Active / Empty / Support-Aura) — 20x16 art -> 40x32 PNG
    def make_coupler(mode: str) -> Image.Image:
        img = new_canvas(20, 16)
        px = img.load()
        rail_hi = ARMOR_SPEC if mode != "empty" else ARMOR_TRIM
        rail_mid = ARMOR_TRIM if mode != "empty" else ARMOR_BASE
        pin_col = EMBER_CORE if mode == "active" else (MINT_CORE if mode == "aura" else ARMOR_MID)
        pin_hi = EMBER_BRIGHT if mode == "active" else (MINT_BRIGHT if mode == "aura" else ARMOR_TRIM)

        # Left & right mounting clevis ears
        for y in range(3, 13):
            for x in (0, 1, 2, 17, 18, 19):
                px[x, y] = OUTLINE if (y in (3, 12) or x in (0, 19)) else rail_mid
            px[1, 4] = rail_hi
            px[18, 4] = rail_hi

        # Twin upper & lower steel drawbar rails
        for x in range(3, 17):
            # Top rail
            px[x, 4] = OUTLINE
            px[x, 5] = rail_hi
            px[x, 6] = rail_mid
            px[x, 7] = OUTLINE
            # Bottom rail
            px[x, 8] = OUTLINE
            px[x, 9] = rail_hi
            px[x, 10] = rail_mid
            px[x, 11] = OUTLINE

        # Central hydraulic locking coupler hub
        for y in range(4, 12):
            for x in range(7, 13):
                if y in (4, 11) or x in (7, 12):
                    px[x, y] = OUTLINE
                else:
                    px[x, y] = ARMOR_PLATE if mode != "empty" else ARMOR_DEEP
        px[8, 5] = rail_hi
        px[9, 5] = rail_hi
        # Central energy locking pin
        for y in (7, 8):
            for x in (9, 10):
                px[x, y] = pin_col
        px[9, 7] = pin_hi

        # Support Aura glowing mint plasma conduit across center!
        if mode == "aura":
            for x in range(1, 19):
                if x < 7 or x > 12:
                    px[x, 7] = MINT_CORE
                    px[x, 8] = MINT_BRIGHT if (x % 3 == 0) else MINT_MID
            px[8, 7] = MINT_BRIGHT
            px[11, 8] = MINT_BRIGHT

        return img

    save_2x(make_coupler("active"), "coupler_hitch_active.png")
    save_2x(make_coupler("empty"), "coupler_hitch_empty.png")
    save_2x(make_coupler("aura"), "coupler_hitch_aura.png")

    # 2. Recessed Energy Bar Housing (24x12 art -> 48x24 PNG, margin 8px)
    eb = draw_chamfer_panel(
        24, 12, chamfers=(2, 2, 2, 2),
        fill=ARMOR_TRIM, inner_fill=ARMOR_VOID,
        bevel_tl=ARMOR_SHAD, bevel_br=ARMOR_HI, inner_trim=OUTLINE,
        rivets=False, inset_margin=2
    )
    save_2x(eb, "energy_bar_frame.png")

    # 3. Restrained Micro Hazard Strip Tile (16x6 art -> 32x12 PNG)
    hz = new_canvas(16, 6)
    px = hz.load()
    for y in range(6):
        for x in range(16):
            if y == 0 or y == 5:
                px[x, y] = OUTLINE
            else:
                stripe = ((x + y) // 4) % 2
                px[x, y] = HAZARD_YELLOW if stripe == 0 else HAZARD_DARK
    save_2x(hz, "hazard_strip_tile.png")

    # 4. Status Jewel LEDs (6x6 art -> 12x12 PNG)
    leds = {
        "led_off.png": (ARMOR_BASE, ARMOR_TRIM, ARMOR_MID),
        "led_ember.png": (EMBER_DARK, EMBER_CORE, EMBER_WHITE),
        "led_ion.png": (ION_DARK, ION_CORE, ION_BRIGHT),
        "led_mint.png": (MINT_DARK, MINT_CORE, MINT_BRIGHT),
        "led_gold.png": (GOLD_DARK, GOLD_CORE, GOLD_BRIGHT),
        "led_crimson.png": (CRIMSON_DARK, CRIMSON_CORE, CRIMSON_BRIGHT),
        "led_lime.png": (LIME_DARK, LIME_CORE, LIME_BRIGHT),
    }
    for fname, (dark, core, spec) in leds.items():
        img = new_canvas(6, 6)
        p = img.load()
        for y in range(6):
            for x in range(6):
                if (x in (0, 5) and y in (0, 5)):
                    continue
                if x in (0, 5) or y in (0, 5):
                    p[x, y] = OUTLINE
                else:
                    p[x, y] = dark
        for y in (2, 3):
            for x in (2, 3):
                p[x, y] = core
        p[1, 1] = core
        p[2, 2] = spec
        save_2x(img, fname)


def draw_pattern(pattern: list[str], palette: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    h = len(pattern)
    w = len(pattern[0])
    img = new_canvas(w, h)
    px = img.load()
    for y, row in enumerate(pattern):
        for x, ch in enumerate(row):
            if ch in palette:
                px[x, y] = palette[ch]
    return img


def bake_icons():
    P = {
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

    # 14x14 High-bit Pixel Icons (saved as 28x28 PNGs)
    icons = {
        # Scrap Gear-Ingot
        "icon_scrap.png": [
            ".....kkkk.....",
            "....kGggyk....",
            "..kkkGggyk.k..",
            ".kGgkggyykGgk.",
            ".kggkGggykggk.",
            "..kkGgyykkky..",
            ".kkGgkkkkGgyk.",
            ".kGgykddkgyyk.",
            ".kgyykddkyyyk.",
            "..kgykkkkgyk..",
            ".kGgyygggyGyk.",
            ".kgykgyyykgyk.",
            "..kkkgyyykkk..",
            ".....kkkk.....",
        ],
        # Convoy Armored Tractor silhouette
        "icon_convoy.png": [
            "..............",
            "....kkkkkkk...",
            "...kshmmmdok..",
            "..kshmmmdoOk..",
            ".kssmmmmddook.",
            "kssmmmmmmdook.",
            "kshmmmmmmdoOk.",
            "kddmmmmmmddokk",
            "kkddddddddkkek",
            ".kskkddkskk...",
            ".kmmkddkmmk...",
            "..kk....kk....",
            "..............",
            "..............",
        ],
        # Reroll Conveyor Arrows (Ion Cyan)
        "icon_reroll.png": [
            "....kkkkkk....",
            "..kkCCccCkk...",
            ".kCckkkkkcCk..",
            ".kck..k..kcck.",
            "kck..kCk..kck.",
            "kck.kCck..kkk.",
            "kkk..kk.......",
            ".......kk..kkk",
            ".kkk..kcCk.kck",
            ".kck..kCk..kck",
            ".kcck..k..kck.",
            "..kCckkkkkcCk.",
            "...kkCccCCkk..",
            "....kkkkkk....",
        ],
        # 3-in-1 Fusion Tri-Core (Molten Gold)
        "icon_fusion.png": [
            ".....kkkk.....",
            "....kGggGk....",
            "....kGwwGk....",
            ".....kggk.....",
            "...kk.kk.kk...",
            "..kGgkGGkgGk..",
            ".kGggGwwGggGk.",
            ".kGggGwwGggGk.",
            "..kggkGGkggk..",
            ".kkkk.kk.kkkk.",
            "kGggk....kggGk",
            "kGwgk....kgwGk",
            ".kkk......kkk.",
            "..............",
        ],
        # Launch Twin Chevrons (Ember Bright)
        "icon_launch.png": [
            "..............",
            ".kkk....kkk...",
            ".kOOk...kOOk..",
            "..kOOk...kOOk.",
            "...kOok...kOok",
            "....kwok...kwo",
            "....kwok...kwo",
            "...kOok...kOok",
            "..kOOk...kOOk.",
            ".kOOk...kOOk..",
            ".kkk....kkk...",
            "..............",
            "..............",
            "..............",
        ],
        # Dismantle Salvage Claw (Alert Crimson + Steel)
        "icon_dismantle.png": [
            "....kk..kk....",
            "...kRrkkrRk...",
            "..kRrk..krRk..",
            "..krk.kk.krk..",
            "..krkksskkrk..",
            "...kkshmmkk...",
            "....kshmmk....",
            "....ksmmdk....",
            "....ksmmdk....",
            "...kssmmddk...",
            "...kshmmddk...",
            "....kkkkkk....",
            "..............",
            "..............",
        ],
        # Ion Energy Shield
        "icon_shield.png": [
            "....kkkkkk....",
            "..kkCCccCCkk..",
            ".kCCccccccCCk.",
            ".kCccwwwwccCk.",
            ".kCccwCCwccCk.",
            ".kCccwccwccCk.",
            ".kCccwwwwccCk.",
            "..kCccccccCk..",
            "..kCcciiicCk..",
            "...kCciicCk...",
            "....kCccCk....",
            ".....kCCk.....",
            "......kk......",
            "..............",
        ],
        # Nitro Boost Injector
        "icon_nitro.png": [
            "......kkkk....",
            ".....kOook....",
            "....kOOok.....",
            "...kOwwok.....",
            "..kOOwookkkk..",
            ".kOOwwOOOOOk..",
            ".kkkkkwwOOk...",
            ".....kOwwk....",
            "....kOOok.....",
            "...kOook......",
            "..kOook.......",
            "..kOek........",
            "..kkk.........",
            "..............",
        ],
        # Wave Tactical Radar Pulse
        "icon_wave.png": [
            "....kkkkkk....",
            "..kkshmmshkk..",
            ".kshddddddhsk.",
            ".ksdkkOOkkdsk.",
            "kshdkOkkOkdhsk",
            "ksddkOkwkOddsk",
            "ksddkOwwwOddsk",
            "ksddkOkwkOddsk",
            "kshdkOkkOkdhsk",
            ".ksdkkOOkkdsk.",
            ".kshddddddhsk.",
            "..kkshmmshkk..",
            "....kkkkkk....",
            "..............",
        ],
        # Hazard Skull (Zombie / Kills)
        "icon_skull.png": [
            "....kkkkkk....",
            "..kkshhhhsKk..".replace("K", "k"),
            ".kshhhhhhhhsk.",
            ".kshhsssshhsk.",
            ".kshddddddhsk.",
            ".kshdkkkdhksk.",
            ".kshdkrdkdksk.",
            "..kshddkdhsk..",
            "...kshhhhsk...",
            "...ksdkdksk...",
            "...ksdkdksk...",
            "....kkkkkk....",
            "..............",
            "..............",
        ],
        # Mechanical Lock (#1 Main Tractor)
        "icon_lock.png": [
            "....kkkkkk....",
            "...kshmmhsk...",
            "..ksk....ksk..",
            "..ksk....ksk..",
            ".kkkkkkkkkkkk.",
            ".kshmmmmmmhsk.",
            ".ksmoOmmOomsk.",
            ".ksmoOkkOomsk.",
            ".ksmmmkkmmmsk.",
            ".ksmmmkkmmmsk.",
            ".kddddddddddk.",
            "..kkkkkkkkkk..",
            "..............",
            "..............",
        ],
        # Left Nudge Chevron
        "icon_arrow_l.png": [
            "..............",
            ".......kkk....",
            "......kCCk....",
            ".....kCCck....",
            "....kCCcck....",
            "...kCCccck....",
            "..kCCcccck....",
            "..kCCcccck....",
            "...kCCccck....",
            "....kCCcck....",
            ".....kCCck....",
            "......kCCk....",
            ".......kkk....",
            "..............",
        ],
        # Right Nudge Chevron
        "icon_arrow_r.png": [
            "..............",
            "....kkk.......",
            "....kCCk......",
            "....kcCCk.....",
            "....kccCCk....",
            "....kcccCCk...",
            "....kccccCCk..",
            "....kccccCCk..",
            "....kcccCCk...",
            "....kccCCk....",
            "....kcCCk.....",
            "....kCCk......",
            "....kkk.......",
            "..............",
        ],
        # Role: Gun (Turret Crosshair - Tactical Lime)
        "icon_role_gun.png": [
            "......kk......",
            "....kkLLkk....",
            "..kkLkkkkLkk..",
            ".kLkk....kkLk.",
            ".kLk..kk..kLk.",
            ".kk..kLLk..kk.",
            "kLkk.kLwk.kkLk",
            "kLkk.kwwk.kkLk",
            ".kk..kLLk..kk.",
            ".kLk..kk..kLk.",
            ".kLkk....kkLk.",
            "..kkLkkkkLkk..",
            "....kkLLkk....",
            "......kk......",
        ],
        # Role: Saw (Spinning Toothed Sawblade - Ember Orange)
        "icon_role_saw.png": [
            ".....kkkk.....",
            "..kk.kOOk.kk..",
            ".kOOkkoOkkoOk.",
            ".koOkoOookOOk.",
            "..kkoOkkOokk..",
            "kkkOOkddkOOkkk",
            "kOookdwwdkooOk",
            "kOOokdwwdkoOOk",
            "kkkOOkddkOOkkk",
            "..kkoOkkOokk..",
            ".kOOkkoOokoOk.",
            ".koOkkOokkOOk.",
            "..kk.kOOk.kk..",
            ".....kkkk.....",
        ],
        # Role: Gen (Magnetic Flux Coil - Gold/Cyan)
        "icon_role_gen.png": [
            "..............",
            "..kkkk..kkkk..",
            ".kGggk..kggGk.",
            ".kGggk..kggGk.",
            ".kGggk..kggGk.",
            ".kGggk..kggGk.",
            ".kshsk..kshsk.",
            ".kshsk..kshsk.",
            ".kshskkkkshsk.",
            "..kshmmmmhsk..",
            "...kshmmhsk...",
            "....kkkkkk....",
            "..............",
            "..............",
        ],
        # Role: Sup (Prism Aura Node - Mint)
        "icon_role_sup.png": [
            ".....kkkk.....",
            "....kAAaak....",
            "....kAwwak....",
            "....kAaaak....",
            ".kkkkAaaakkkk.",
            "kAAaaAwwaaAAak",
            "kAwwAAwwAAwwak",
            "kAaaaAwwaaaaak",
            ".kkkkAaaakkkk.",
            "....kAaaak....",
            "....kAwwak....",
            "....kAAaak....",
            ".....kkkk.....",
            "..............",
        ],
    }

    for fname, pat in icons.items():
        save_2x(draw_pattern(pat, P), fname)

    # 9x9 Mechanical Tier Energy Diamond Pips (saved as 18x18 PNGs)
    pip_filled = draw_pattern([
        "....k....",
        "...kGk...",
        "..kGwgk..",
        ".kGwwggk.",
        "kGwwwggyk",
        ".kGggggk.",
        "..kggyk..",
        "...kyk...",
        "....k....",
    ], P)
    pip_empty = draw_pattern([
        "....k....",
        "...kmk...",
        "..kmddk..",
        ".kmdddkk.",
        "kmdddddkk",
        ".kddddkk.",
        "..kddkk..",
        "...kkk...",
        "....k....",
    ], P)
    save_2x(pip_filled, "icon_pip_filled.png")
    save_2x(pip_empty, "icon_pip_empty.png")

    # Title Screen Armored Crest Emblem (48x24 art -> 96x48 PNG)
    emblem = new_canvas(48, 24)
    ep = emblem.load()
    # Armored symmetric chevron wings + central glowing ember reactor hexagon
    cx, cy = 24, 12
    for y in range(24):
        for x in range(48):
            dx = abs(x - cx + 0.5)
            dy = abs(y - cy + 0.5)
            # Central hexagonal reactor housing
            if dx + dy * 1.1 <= 9.5 and dy <= 7.5:
                if dx + dy * 1.1 >= 8.2 or dy >= 6.6:
                    ep[x, y] = OUTLINE
                elif dx + dy * 1.1 >= 6.8:
                    ep[x, y] = ARMOR_HI if y < cy else ARMOR_TRIM
                elif dx + dy * 1.1 >= 5.2:
                    ep[x, y] = OUTLINE
                elif dx + dy * 1.1 >= 3.5:
                    ep[x, y] = EMBER_CORE
                elif dx + dy * 1.1 >= 2.0:
                    ep[x, y] = EMBER_BRIGHT
                else:
                    ep[x, y] = EMBER_WHITE
            # Twin steel armored wing blades extending left and right
            elif 9.5 < dx <= 22.5:
                wing_y_top = 4 + int((dx - 9.5) * 0.32)
                wing_y_bot = 19 - int((dx - 9.5) * 0.48)
                if wing_y_top <= y <= wing_y_bot:
                    if y in (wing_y_top, wing_y_bot) or dx >= 21.5:
                        ep[x, y] = OUTLINE
                    elif y == wing_y_top + 1:
                        ep[x, y] = ARMOR_SPEC
                    elif y == wing_y_bot - 1:
                        ep[x, y] = ARMOR_SHAD
                    elif y == cy - 1 or y == cy:
                        # Ion cyan energy conduit stripe running through wings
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
