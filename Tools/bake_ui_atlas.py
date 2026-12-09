#!/usr/bin/env python3
"""High-bit Pixel Art UI Atlas Baker for Ember Convoy (2x Nearest-Neighbor PNGs)."""

from pathlib import Path
from PIL import Image

OUT_DIR = Path(__file__).resolve().parent.parent / "Assets" / "Sprites" / "UI"
OUT_DIR.mkdir(parents=True, exist_ok=True)

TRANSPARENT, OUTLINE      = (0, 0, 0, 0),      (9, 11, 14, 255)
ARMOR_VOID, ARMOR_DEEP    = (12, 15, 21, 255), (16, 20, 27, 255)
ARMOR_BASE, ARMOR_MID     = (24, 30, 39, 255), (31, 39, 50, 255)
ARMOR_PLATE, ARMOR_TRIM   = (38, 47, 60, 255), (54, 65, 81, 255)
ARMOR_HI, ARMOR_SPEC      = (84, 99, 119, 255), (126, 144, 168, 255)
ARMOR_SHAD, WHITE_SPEC    = (13, 17, 23, 255), (240, 247, 255, 255)
EMBER_DARK, EMBER_MID, EMBER_CORE, EMBER_BRIGHT, EMBER_WHITE = (98, 40, 12, 255), (204, 88, 22, 255), (255, 138, 43, 255), (255, 193, 94, 255), (255, 240, 205, 255)
ION_DARK, ION_MID, ION_CORE, ION_BRIGHT = (15, 62, 78, 255), (24, 154, 184, 255), (46, 230, 255, 255), (162, 246, 255, 255)
GOLD_DARK, GOLD_MID, GOLD_CORE, GOLD_BRIGHT = (102, 68, 12, 255), (204, 144, 26, 255), (255, 212, 71, 255), (255, 242, 168, 255)
MINT_DARK, MINT_MID, MINT_CORE, MINT_BRIGHT = (16, 86, 68, 255), (34, 176, 132, 255), (66, 245, 184, 255), (185, 255, 230, 255)
LIME_DARK, LIME_CORE, LIME_BRIGHT = (30, 82, 32, 255), (116, 227, 107, 255), (196, 255, 186, 255)
CRIMSON_DARK, CRIMSON_MID, CRIMSON_CORE, CRIMSON_BRIGHT = (86, 22, 22, 255), (176, 42, 38, 255), (255, 62, 54, 255), (255, 156, 146, 255)
HAZARD_YELLOW, HAZARD_DARK = (216, 146, 28, 255), (20, 24, 30, 255)


def new_canvas(w: int, h: int) -> Image.Image:
    return Image.new("RGBA", (w, h), TRANSPARENT)


def save_2x(img: Image.Image, name: str) -> None:
    img.resize((img.width * 2, img.height * 2), Image.Resampling.NEAREST).save(OUT_DIR / name)


def in_chamfer(x: int, y: int, w: int, h: int, c: tuple[int, int, int, int]) -> bool:
    return 0 <= x < w and 0 <= y < h and x + y >= c[0] and (w - 1 - x) + y >= c[1] and x + (h - 1 - y) >= c[2] and (w - 1 - x) + (h - 1 - y) >= c[3]


def chamfer_base(w: int, h: int, c: tuple[int, int, int, int], fill, border=OUTLINE):
    img = new_canvas(w, h)
    px = img.load()
    for y in range(h):
        for x in range(w):
            if not in_chamfer(x, y, w, h, c):
                continue
            edge = any(not in_chamfer(x + dx, y + dy, w, h, c) for dx, dy in ((-1, 0), (1, 0), (0, -1), (0, 1)))
            px[x, y] = border if edge else fill
    mask = [[px[x, y] == border for x in range(w)] for y in range(h)]
    return img, px, mask


def draw_chamfer_panel(w, h, chamfers=(4, 4, 4, 4), fill=ARMOR_BASE, inner_fill=None, outer_border=OUTLINE,
                       bevel_tl=ARMOR_HI, bevel_br=ARMOR_SHAD, inner_trim=ARMOR_TRIM, accent=None,
                       accent_corners=False, rivets=True, inset_margin=4, alpha_bg=255) -> Image.Image:
    img, px, mask = chamfer_base(w, h, chamfers, (*fill[:3], alpha_bg), outer_border)
    c_tl, c_tr, c_bl, c_br = chamfers

    for y in range(1, h - 1):
        for x in range(1, w - 1):
            if px[x, y] == TRANSPARENT or mask[y][x]:
                continue
            t, l, b, r = mask[y - 1][x], mask[y][x - 1], mask[y + 1][x], mask[y][x + 1]
            if t and l: px[x, y] = ARMOR_SPEC if accent is None else accent
            elif t or l: px[x, y] = bevel_tl
            elif b or r: px[x, y] = bevel_br

    if inner_fill is not None and inset_margin >= 3:
        m, iw, ih = inset_margin, w - inset_margin * 2, h - inset_margin * 2
        ic = tuple(max(1, v - m + 1) for v in chamfers)
        for iy in range(ih):
            for ix in range(iw):
                if not in_chamfer(ix, iy, iw, ih, ic):
                    continue
                if not in_chamfer(ix, iy - 1, iw, ih, ic) or not in_chamfer(ix - 1, iy, iw, ih, ic):
                    px[ix + m, iy + m] = ARMOR_VOID
                elif not in_chamfer(ix, iy + 1, iw, ih, ic) or not in_chamfer(ix + 1, iy, iw, ih, ic):
                    px[ix + m, iy + m] = inner_trim
                else:
                    px[ix + m, iy + m] = (*inner_fill[:3], alpha_bg)

    if rivets and w >= 32 and h >= 32:
        for rx, ry in ((max(c_tl, 4), 2), (w - 2 - max(c_tr, 4), 2), (max(c_bl, 4), h - 4), (w - 2 - max(c_br, 4), h - 4)):
            if 2 <= rx < w - 3 and 2 <= ry < h - 3:
                px[rx, ry], px[rx + 1, ry], px[rx, ry + 1], px[rx + 1, ry + 1] = ARMOR_SPEC, ARMOR_TRIM, ARMOR_TRIM, OUTLINE

    if accent is not None and accent_corners:
        for dx in range(3):
            for y, cl, cr in ((1, c_tl, c_tr), (h - 2, c_bl, c_br)):
                if cl + 1 + dx < w // 2 - 2: px[cl + 1 + dx, y] = accent
                if w - 2 - cr - dx > w // 2 + 2: px[w - 2 - cr - dx, y] = accent
    return img


def draw_mech_button(w, h, fill, top_hi, bot_sh, inner_col, accent_edge=None, pressed=False, hazard_ends=False, disabled=False) -> Image.Image:
    img, px, mask = chamfer_base(w, h, (3, 2, 2, 3), fill)
    for y in range(1, h - 1):
        for x in range(1, w - 1):
            if px[x, y] == TRANSPARENT or mask[y][x]:
                continue
            tl, br = mask[y - 1][x] or mask[y][x - 1], mask[y + 1][x] or mask[y][x + 1]
            if pressed:
                px[x, y] = bot_sh if tl else top_hi if br else inner_col
            elif tl: px[x, y] = top_hi
            elif br or (y == h - 3 and not disabled): px[x, y] = bot_sh
            elif y == 2 and accent_edge is not None: px[x, y] = accent_edge
            else: px[x, y] = inner_col
    if hazard_ends and not disabled:
        for y in range(3, h - 3):
            for x in (2, 3, 4, w - 5, w - 4, w - 3):
                if not mask[y][x] and px[x, y] != TRANSPARENT:
                    px[x, y] = HAZARD_YELLOW if (x + y) % 4 < 2 else HAZARD_DARK
    return img


def bake_panels():
    specs = [
        ("panel_armor_main.png",       48, (5, 5, 5, 5), ARMOR_PLATE,     ARMOR_BASE,         ARMOR_HI,     ARMOR_SHAD,   ARMOR_TRIM,     None,           False, True,  4, 246),
        ("panel_armor_sub.png",        36, (3, 3, 3, 3), ARMOR_MID,       ARMOR_DEEP,         ARMOR_HI,     ARMOR_SHAD,   ARMOR_TRIM,     None,           False, True,  3, 238),
        ("panel_slot_active.png",      40, (4, 4, 4, 4), ARMOR_PLATE,     ARMOR_DEEP,         ARMOR_HI,     ARMOR_SHAD,   ARMOR_TRIM,     None,           False, True,  3, 248),
        ("panel_slot_tractor.png",     40, (4, 4, 4, 4), (44, 38, 36, 255), (22, 18, 17, 255), EMBER_CORE,  EMBER_DARK,   (92, 56, 32, 255), EMBER_BRIGHT, True,  True,  3, 250),
        ("panel_slot_empty.png",       40, (4, 4, 4, 4), ARMOR_VOID,      (10, 13, 18, 255),  ARMOR_TRIM,   OUTLINE,      ARMOR_BASE,     None,           False, False, 3, 205),
        ("panel_slot_fusion.png",      40, (4, 4, 4, 4), (56, 46, 20, 255), (24, 21, 14, 255), GOLD_CORE,   GOLD_DARK,    GOLD_MID,       GOLD_BRIGHT,    True,  True,  3, 252),
        ("panel_slot_drop_target.png", 40, (4, 4, 4, 4), ION_DARK,        (10, 28, 36, 255),  ION_CORE,     ION_MID,      ION_CORE,       ION_BRIGHT,     True,  False, 3, 225),
        ("panel_supply_bay.png",       40, (2, 2, 5, 5), ARMOR_PLATE,     ARMOR_DEEP,         ARMOR_HI,     ARMOR_SHAD,   ARMOR_TRIM,     None,           False, True,  3, 248),
        ("panel_inspector.png",        40, (4, 4, 4, 4), ARMOR_MID,       (11, 16, 22, 255),  ARMOR_HI,     ARMOR_SHAD,   ION_DARK,       ION_CORE,       True,  True,  3, 248),
        ("panel_armor_alert.png",      40, (5, 5, 5, 5), (42, 22, 24, 255), (20, 12, 14, 255), CRIMSON_CORE, CRIMSON_DARK, CRIMSON_MID,   CRIMSON_BRIGHT, True,  True,  4, 250),
    ]
    for name, sz, ch, fill, inner, tl, br, trim, acc, ac, riv, m, a in specs:
        img = draw_chamfer_panel(sz, sz, ch, fill, inner, OUTLINE, tl, br, trim, acc, ac, riv, m, a)
        if name == "panel_slot_empty.png":
            px = img.load()
            for i in range(4):
                for x, y in ((5 + i, 5), (5, 5 + i), (34 - i, 5), (34, 5 + i), (5 + i, 34), (5, 34 - i), (34 - i, 34), (34, 34 - i)):
                    px[x, y] = ARMOR_TRIM
        save_2x(img, name)


def bake_buttons():
    specs = [
        ("btn_mech_normal.png",    32, 22, ARMOR_PLATE,       ARMOR_HI,       ARMOR_SHAD,        ARMOR_MID,         None,           False, False, False),
        ("btn_mech_hover.png",     32, 22, ARMOR_TRIM,        ARMOR_SPEC,     ARMOR_SHAD,        ARMOR_PLATE,       ION_CORE,       False, False, False),
        ("btn_mech_pressed.png",   32, 22, ARMOR_DEEP,        ARMOR_TRIM,     ARMOR_VOID,        (20, 26, 34, 255), None,           True,  False, False),
        ("btn_mech_disabled.png",  32, 22, ARMOR_DEEP,        ARMOR_BASE,     ARMOR_VOID,        ARMOR_VOID,        None,           False, False, True),
        ("btn_ember_normal.png",   36, 26, EMBER_MID,         EMBER_BRIGHT,   EMBER_DARK,        (186, 76, 18, 255), EMBER_CORE,    False, True,  False),
        ("btn_ember_hover.png",    36, 26, EMBER_CORE,        EMBER_WHITE,    EMBER_DARK,        EMBER_CORE,        EMBER_BRIGHT,   False, True,  False),
        ("btn_ember_pressed.png",  36, 26, EMBER_DARK,        EMBER_CORE,     (64, 24, 8, 255),  (132, 52, 14, 255), None,          True,  True,  False),
        ("btn_ion_normal.png",     32, 22, ION_DARK,          ION_CORE,       (10, 38, 50, 255), (18, 56, 72, 255), ION_MID,        False, False, False),
        ("btn_ion_hover.png",      32, 22, ION_MID,           ION_BRIGHT,     ION_DARK,          (26, 98, 122, 255), ION_CORE,      False, False, False),
        ("btn_ion_pressed.png",    32, 22, (12, 34, 44, 255), ION_MID,        (8, 24, 32, 255),  (14, 42, 54, 255), None,           True,  False, False),
        ("btn_fusion_normal.png",  36, 24, GOLD_MID,          GOLD_BRIGHT,    GOLD_DARK,         (166, 112, 18, 255), GOLD_CORE,    False, False, False),
        ("btn_fusion_hover.png",   36, 24, GOLD_CORE,         EMBER_WHITE,    GOLD_DARK,         (216, 158, 30, 255), GOLD_BRIGHT,  False, False, False),
        ("btn_fusion_pressed.png", 36, 24, GOLD_DARK,         GOLD_CORE,      (68, 44, 8, 255),  (118, 78, 12, 255), None,          True,  False, False),
        ("btn_danger_normal.png",  32, 22, CRIMSON_DARK,      CRIMSON_CORE,   (54, 14, 16, 255), (72, 22, 24, 255), CRIMSON_MID,    False, False, False),
        ("btn_danger_hover.png",   32, 22, CRIMSON_MID,       CRIMSON_BRIGHT, CRIMSON_DARK,      (126, 34, 34, 255), CRIMSON_CORE,  False, False, False),
        ("btn_danger_pressed.png", 32, 22, (46, 14, 16, 255), CRIMSON_MID,    (32, 10, 12, 255), (50, 16, 18, 255), None,           True,  False, False),
    ]
    for name, *args in specs:
        save_2x(draw_mech_button(*args), name)


def bake_signature_hardware():
    for mode in ("active", "empty", "aura"):
        img = new_canvas(20, 16); px = img.load()
        r_hi = ARMOR_SPEC if mode != "empty" else ARMOR_TRIM
        r_mid = ARMOR_TRIM if mode != "empty" else ARMOR_BASE
        p_col = EMBER_CORE if mode == "active" else MINT_CORE if mode == "aura" else ARMOR_MID
        p_hi = EMBER_BRIGHT if mode == "active" else MINT_BRIGHT if mode == "aura" else ARMOR_TRIM
        for y in range(3, 13):
            for x in (0, 1, 2, 17, 18, 19):
                px[x, y] = OUTLINE if y in (3, 12) or x in (0, 19) else r_mid
            px[1, 4] = px[18, 4] = r_hi
        for x in range(3, 17):
            for y, c in ((4, OUTLINE), (5, r_hi), (6, r_mid), (7, OUTLINE), (8, OUTLINE), (9, r_hi), (10, r_mid), (11, OUTLINE)):
                px[x, y] = c
        for y in range(4, 12):
            for x in range(7, 13):
                px[x, y] = OUTLINE if y in (4, 11) or x in (7, 12) else (ARMOR_PLATE if mode != "empty" else ARMOR_DEEP)
        px[8, 5] = px[9, 5] = r_hi
        for y in (7, 8):
            for x in (9, 10): px[x, y] = p_col
        px[9, 7] = p_hi
        if mode == "aura":
            for x in range(1, 19):
                if x < 7 or x > 12:
                    px[x, 7], px[x, 8] = MINT_CORE, (MINT_BRIGHT if x % 3 == 0 else MINT_MID)
            px[8, 7] = px[11, 8] = MINT_BRIGHT
        save_2x(img, f"coupler_hitch_{mode}.png")

    save_2x(draw_chamfer_panel(24, 12, (2, 2, 2, 2), ARMOR_TRIM, ARMOR_VOID, OUTLINE, ARMOR_SHAD, ARMOR_HI, OUTLINE, rivets=False, inset_margin=2), "energy_bar_frame.png")

    hz = new_canvas(16, 6); px = hz.load()
    for y in range(6):
        for x in range(16):
            px[x, y] = OUTLINE if y in (0, 5) else (HAZARD_YELLOW if ((x + y) // 4) % 2 == 0 else HAZARD_DARK)
    save_2x(hz, "hazard_strip_tile.png")

    leds = {
        "led_off.png": (ARMOR_BASE, ARMOR_TRIM, ARMOR_MID), "led_ember.png": (EMBER_DARK, EMBER_CORE, EMBER_WHITE),
        "led_ion.png": (ION_DARK, ION_CORE, ION_BRIGHT), "led_mint.png": (MINT_DARK, MINT_CORE, MINT_BRIGHT),
        "led_gold.png": (GOLD_DARK, GOLD_CORE, GOLD_BRIGHT), "led_crimson.png": (CRIMSON_DARK, CRIMSON_CORE, CRIMSON_BRIGHT),
        "led_lime.png": (LIME_DARK, LIME_CORE, LIME_BRIGHT),
    }
    for fname, (dark, core, spec) in leds.items():
        img = new_canvas(6, 6); p = img.load()
        for y in range(6):
            for x in range(6):
                if not (x in (0, 5) and y in (0, 5)):
                    p[x, y] = OUTLINE if x in (0, 5) or y in (0, 5) else dark
        for y in (2, 3):
            for x in (2, 3): p[x, y] = core
        p[1, 1], p[2, 2] = core, spec
        save_2x(img, fname)


def draw_pattern(encoded: str, pal: dict[str, tuple[int, int, int, int]]) -> Image.Image:
    rows = encoded.split("/")
    img = new_canvas(len(rows[0]), len(rows)); px = img.load()
    for y, row in enumerate(rows):
        for x, ch in enumerate(row):
            if ch in pal: px[x, y] = pal[ch]
    return img


def bake_icons():
    P = {
        ".": TRANSPARENT, "k": OUTLINE, "s": ARMOR_SPEC, "h": ARMOR_HI, "m": ARMOR_TRIM, "d": ARMOR_BASE,
        "o": EMBER_CORE, "O": EMBER_BRIGHT, "e": EMBER_DARK, "c": ION_CORE, "C": ION_BRIGHT, "i": ION_DARK,
        "g": GOLD_CORE, "G": GOLD_BRIGHT, "y": GOLD_MID, "a": MINT_CORE, "A": MINT_BRIGHT, "n": MINT_DARK,
        "l": LIME_CORE, "L": LIME_BRIGHT, "r": CRIMSON_CORE, "R": CRIMSON_BRIGHT, "b": CRIMSON_DARK, "w": WHITE_SPEC,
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
    for fname, pat in icons.items():
        save_2x(draw_pattern(pat, P), fname)

    emblem = new_canvas(48, 24); ep = emblem.load()
    for y in range(24):
        for x in range(48):
            dx, dy = abs(x - 23.5), abs(y - 11.5)
            d = dx + dy * 1.1
            if d <= 9.5 and dy <= 7.5:
                ep[x, y] = (OUTLINE if d >= 8.2 or dy >= 6.6 else (ARMOR_HI if y < 12 else ARMOR_TRIM) if d >= 6.8
                            else OUTLINE if d >= 5.2 else EMBER_CORE if d >= 3.5 else EMBER_BRIGHT if d >= 2.0 else EMBER_WHITE)
            elif 9.5 < dx <= 22.5:
                yt, yb = 4 + int((dx - 9.5) * 0.32), 19 - int((dx - 9.5) * 0.48)
                if yt <= y <= yb:
                    ep[x, y] = (OUTLINE if y in (yt, yb) or dx >= 21.5 else ARMOR_SPEC if y == yt + 1 else ARMOR_SHAD if y == yb - 1
                                else (ION_CORE if dx < 18.5 else ARMOR_TRIM) if y in (11, 12) else ARMOR_PLATE)
    save_2x(emblem, "emblem_ember_convoy.png")


if __name__ == "__main__":
    bake_panels(); bake_buttons(); bake_signature_hardware(); bake_icons()
    print(f"Baked {len(list(OUT_DIR.glob('*.png')))} High-bit UI pixel assets into {OUT_DIR}")
