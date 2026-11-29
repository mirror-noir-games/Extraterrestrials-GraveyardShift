#!/usr/bin/env python3
"""Copies the picked PixelLab sprites into the game, cleaned up.

Picks come from the Sprite Board and the Colony Buildings page. Each one is copied from Art/PixelLab/ to Assets/Art/Sprites/ (in the game) or
Assets/Art/UI/ (for the UI art pass), with stray half-transparent pixels removed. For aliens, the glowing eye
pixels are also copied to a separate <name>_eyes.png, which the game draws unlit so the eyes glow in the dark.

NightSceneBuilder uses a sprite from Assets/Art/Sprites/ when there is one, and the placeholder otherwise.

Usage: python3 Tools/Art/clean_sprites.py
"""
import pathlib
import sys

from PIL import Image

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
import palette  # noqa: E402  (Tools/Art/palette.py: the game's shared palette)
import portrait_heads  # noqa: E402  (evens out the squad portraits' head sizes)

ROOT = pathlib.Path(__file__).resolve().parents[2]
SRC = ROOT / "Art" / "PixelLab"
SPRITES = ROOT / "Assets" / "Art" / "Sprites"
UI = ROOT / "Assets" / "Art" / "UI"

# Picked version -> name in the game (paths relative to Art/PixelLab/).
PICKS = {
    SPRITES: {
        # Aliens redrawn for the 960x540 view (2026-11-09), strictly top-down, four looks per type picked at random
        # when one spawns (<type>, <type>_2 to _4); each look has its own animations.
        **{f"pro/{prefix}_{n:02d}": name for prefix, looks in {
            "sm_runner": ((21, "runner"), (12, "runner_2"), (36, "runner_3"), (26, "runner_4")),
            "sm_crawler": ((53, "crawler"), (25, "crawler_2"), (13, "crawler_3"), (47, "crawler_4")),
            "sm48_brute": ((2, "brute"), (9, "brute_2"), (15, "brute_3"), (20, "brute_4")),
            "sm_snatcher": ((13, "snatcher"), (21, "snatcher_2"), (4, "snatcher_3"), (22, "snatcher_4")),
            "sm_spitter": ((13, "spitter"), (12, "spitter_2"), (31, "spitter_3"), (52, "spitter_4")),
            "sm2_leaper": ((12, "leaper"), (21, "leaper_2"), (38, "leaper_3"), (49, "leaper_4")),
        }.items() for n, name in looks},
        "explosion_1": "explosion",
        # Generator, turret base and splats replaced on the Art Style Pass page (PixelLab Pro, 2026-11-07).
        # Shelter and generator redrawn at 1x for the 960x540 view (2026-11-09), strictly top-down.
        "pro/b1_generator_04": "generator",
        # The generator after it blows up (2026-11-11), the generator as the Pro reference: same footprint, wrecked.
        "pro/generator_wreck_06": "generator_wreck",
        "pro/hr_shelter_02": "shelter",
        # The squad's looks: PixelLab Pro variations, one per marine (picked by name in the game), with the rifle painted
        # out (2026-11-20, Tools/Art/marine_weapons.py, picked on the Marine Gun Overlays page): the gun in hand is its own
        # sprite on top (gun_<weapon> below). Made from pro/marine_06, 08, 12, 13, 14, 22, 37, 40 and 64.
        **{f"weapons/body_{n}_{v}": f"marine_{n}" for n, v in ((1, 2), (2, 2), (3, 2), (4, 2), (5, 1), (6, 1), (7, 2), (8, 2), (9, 1))},
        # The gun each marine holds, drawn over the body, pointing right (PixelLab Pro, Tools/Art/guns/*.json, picked on
        # the Marine Gun Overlays page, 2026-11-20). Cropped to the gun, loose specks dropped.
        "v2/gunpro_rifle3_08": "gun_rifle",
        "v2/gunpro_shotgun_38": "gun_shotgun",
        "v2/gunpro_mg2_04": "gun_mg",
        "v2/gunpro_flamer_47": "gun_flamer",
        "turret_head_1": "turret_head",
        "pro/turret_base_pro_36": "turret_base",
        "turret_wreck_1": "turret_wreck",
        "flame_1": "flame",
        "muzzle_flash_1": "muzzle_flash",
        "pro/fx_splat_01": "splat_1",
        "pro/fx_splat_02": "splat_2",
        "pro/fx_splat_03": "splat_3",
        # Side tasks (picked 2026-11-09): the supply drop's landing pad and its crate. The pad was redone at 6x6 cells
        # (96 px, the slab filling the frame) on 2026-11-11.
        "pro/sd_pad6b_01": "landing_pad",
        "pro/sd_crate_03": "supply_crate",
        "pro/lo_breaker_60": "breaker_box",
        # The Cold Store quest (picked on the Cold Store Task Art page, 2026-11-11): the hatch over the store by the
        # mine head, the transmitter mast for night 10, and the two carried items.
        # The hatch redone 2026-11-12 (Cold Store Hatch Redo page): a 3x3-cell concrete pad over the store with a
        # compressor and the power cable, plain (closed) on early nights and once the quest is lost, frosted from the
        # story's power cut, open once the data core is taken (the last two made with the first as the reference).
        "pro/cs_hatch2_04": "cold_store_hatch",
        "pro/cs_hatch3_frost_01": "cold_store_hatch_frost",
        "pro/cs_hatch3_open_03": "cold_store_hatch_open",
        "pro/cs_mast_39": "transmitter_mast",
        "pro/cs_mastwreck_62": "transmitter_mast_wreck",
        "pro/cs_toolcase_57": "tool_case",
        "pro/cs_datacore_01": "data_core",
        # Top-down street lamp, burning barrel and crate stacks (Art Style Pass, PixelLab Pro).
        "pro/tw_lamp_06": "lamp_post",
        "pro/tw_firebarrel_14": "fire_barrel",
        # Crates, lamp, barrel and colonists redrawn strictly top-down (2026-11-09): only lids, rims and heads seen
        # from straight above.
        **{f"pro/tw2_crates_{n:02d}": f"crates_{i}" for i, n in enumerate((6, 10, 14, 22, 38, 42, 45, 58), start=1)},
        # Each marine look lying dead, face down (PixelLab Pro, one job per look, picked on the Fallen Marines page).
        "pro/corpse_62": "marine_dead_1",
        "pro/corpse_m2_25": "marine_dead_2",
        "pro/corpse_m3_62": "marine_dead_3",
        "pro/corpse_m4_27": "marine_dead_4",
        "pro/corpse_m5_29": "marine_dead_5",
        "pro/corpse_m6_09": "marine_dead_6",
        "pro/corpse_m7_14": "marine_dead_7",
        "pro/corpse_m8_34": "marine_dead_8",
        "pro/corpse_m9_25": "marine_dead_9",
        # Colonists a Snatcher carries off: ten picked at random from the 64 candidates, for variety.
        **{f"pro/tw_colonist_{n:02d}": f"colonist_{i}" for i, n in enumerate((1, 4, 5, 8, 14, 20, 29, 40, 60, 64), start=1)},
    },
    UI: {
        # UI frames redrawn for UiPixels.Size 2 (2026-11-09): about 1.5x the art pixels of the first ones, so they
        # keep their size on screen with finer pixels. The ammo plate is now a plain info plate (HUD code).
        "pro/ui15_panel_09": "panel",
        "pro/ui15_button_01": "button",
        "pro/ui15_day_panel_01": "day_panel",
        "pro/ui15_plate_info_01": "plate_info",
        "pro/ui15_icon_backing_01": "icon_backing",
        # The day-shift backdrop tile behind the map (seamless, 64x64).
        "pro/ui_backdrop_13": "backdrop",
        # Weapon icons, portraits and the title redrawn for UiPixels.Size 2 (2026-11-09): 48 px, each portrait the same
        # person as before (picked on the Art Decisions page); the title is a 32:9 night scene, marines behind the closed
        # gate and aliens outside, whose middle 16:9 holds the action (cropped on narrower screens).
        "pro/pv_icon_rifle_09": "icon_rifle",
        "pro/pv_icon_shotgun_01": "icon_shotgun",
        "pro/pv_icon_machinegun_02": "icon_machinegun",
        "pro/pv_icon_flamethrower_09": "icon_flamethrower",
        "pro/title_night2_b_01": "title",
        **{f"pro/pv_portrait_{who}_{n:02d}": f"portrait_{who}" for who, n in (
            ("brandt", 1), ("1", 1), ("2", 1), ("3", 1))},

        # Redrawn (2026-11-10) at Okafor's framing and head size, from the old portrait (same person) and Okafor's:
        # Moreno's head was too big, Achebe's and Nakamura's too small (pv2_, generate_pro.py with both references).
        **{f"pro/pv2_portrait_{who}_{n:02d}": f"portrait_{who}" for who, n in (
            ("achebe", 2), ("nakamura", 12), ("silva", 23))},
        # Lindqvist and Kowal redrawn as women (2026-11-18), so the portraits match their voices (pv3_, generate_pro.py
        # with Okafor's and Brandt's portraits as style references).
        **{f"pro/pv3_portrait_{who}_{n:02d}": f"portrait_{who}" for who, n in (("lindqvist", 13), ("kowal", 9))},
        # Moreno and Doyle redrawn young (2026-11-20), to fit their young voices: Moreno a young Latino private,
        # Doyle a young Irish one (pv3_, generate_pro.py with Silva's and Kowal's portraits as style references).
        **{f"pro/pv3_portrait_{who}_{n:02d}": f"portrait_{who}" for who, n in (("moreno", 15), ("doyle", 17))},
        # Okafor redrawn as an older Nigerian sergeant with a grey beard (2026-11-20), so the face fits the name.
        "pro/pv3_portrait_okafor_02": "portrait_okafor",
    },
}
# Colony buildings (PixelLab Pro), redrawn at 1x for the 960x540 view (2026-11-09), strictly top-down (roof only).
# The bigger map (2026-11-09) uses every high-res version of the five big types, and five spare generator drafts as
# machinery; no sheds or tanks. Each is cropped to its opaque part and padded up to whole cells (the picture at the
# bottom-left), so its bottom-left corner is the cell NightSceneBuilder places it at.
BUILDINGS_DIR = SPRITES / "Buildings"
BUILDINGS = {
    # barracks_11_01 is left out: it was drawn at double pixel size (blurry next to the rest).
    **{f"bld_barracks_{a}_{b:02}": f"b1_barracks_{a}_{b:02}" for a in ("08", "11") for b in range(1, 5) if (a, b) != ("11", 1)},
    **{f"bld_comms_{a}_{b:02}": f"b1_comms_{a}_{b:02}" for a in ("13", "19") for b in range(1, 5)},
    **{f"bld_messhall_{a}_{b:02}": f"b1_messhall_{a}_{b:02}" for a in ("01", "04") for b in range(1, 5)},
    **{f"bld_workshop_{a}_{b:02}": f"b1_workshop_{a}_{b:02}" for a in ("02", "14") for b in range(1, 5)},
    "bld_warehouse_07": "b1_warehouse_07_01", "bld_warehouse_09": "b1_warehouse_09_01",
    "bld_warehouse_07_a": "b2_warehouse_07_a_01", "bld_warehouse_07_b": "b2_warehouse_07_b_01",
    "bld_warehouse_09_a": "b2_warehouse_09_a_01", "bld_warehouse_09_b": "b2_warehouse_09_b_01",
    **{f"bld_machine_{n:02}": f"b1_generator_{n:02}" for n in (2, 3, 5, 6, 8)},
}

# Not snapped to the palette: portraits (skin tones turn yellow-green), the day backdrop and the title picture, which
# keeps the painted colours of the ending pictures.
NO_PALETTE = ("portrait_", "backdrop", "title")

# Changed by hand in the game after the pick (the title's CLOSED sign painted over, 2026-11-10): not copied again
# while the game's file exists, so a rerun doesn't undo the edit.
HAND_EDITED = {"title"}

# Sprites that get a separate glowing-eyes layer.
EYES = {"crawler", "runner", "brute", "snatcher", "spitter", "leaper"}
# Brightness factors for picks that are too bright or too dark where they are used.
TONE = {"backdrop": 0.55}


_PALETTE = palette.palette()
_NEAREST = {}


def clean(image, snap=True):
    """Snaps alpha to fully on or off, so no faint fringe shows against the dark floor, and every colour to the
    game's palette (Tools/Art/palette.py)."""
    pixels = image.load()
    for y in range(image.height):
        for x in range(image.width):
            r, g, b, a = pixels[x, y]
            if a < 128:
                pixels[x, y] = (0, 0, 0, 0)
            else:
                pixels[x, y] = (*(palette.nearest((r, g, b), _PALETTE, _NEAREST) if snap else (r, g, b)), 255)
    return image


def drop_specks(image, smallest=14):
    """Clears loose bits next to the main shape (a stray piece of ammo belt): every 8-connected group of pixels
    smaller than `smallest`, except the biggest."""
    pixels = image.load()
    seen, groups = set(), []
    for y in range(image.height):
        for x in range(image.width):
            if pixels[x, y][3] and (x, y) not in seen:
                stack, group = [(x, y)], []
                seen.add((x, y))
                while stack:
                    px, py = stack.pop()
                    group.append((px, py))
                    for nx in (px - 1, px, px + 1):
                        for ny in (py - 1, py, py + 1):
                            if 0 <= nx < image.width and 0 <= ny < image.height and pixels[nx, ny][3] and (nx, ny) not in seen:
                                seen.add((nx, ny))
                                stack.append((nx, ny))
                groups.append(group)
    groups.sort(key=len, reverse=True)
    for group in groups[1:]:
        if len(group) < smallest:
            for point in group:
                pixels[point] = (0, 0, 0, 0)
    return image


# The palette's glow colours: yellow and fire for eyes, the brightest acid greens for the Drooler's sacs. Sprites
# are snapped to the palette first, so these match exactly (an orange shell highlight doesn't glow).
GLOW = {(0xf9, 0xc2, 0x2b), (0xfb, 0xff, 0x86), (0xf7, 0x96, 0x17), (0xa5, 0xd8, 0x3a), (0xd5, 0xf0, 0x7a)}
EYE = (0xf9, 0xc2, 0x2b, 255)


def eyes(image):
    """The glowing pixels: eyes (and acid sacs), drawn unlit by the game so they glow in the dark."""
    out = Image.new("RGBA", image.size)
    src, dst = image.load(), out.load()
    for y in range(image.height):
        for x in range(image.width):
            r, g, b, a = src[x, y]
            if a and (r, g, b) in GLOW:
                dst[x, y] = (r, g, b, 255)
    return out


def add_eyes(image):
    """Two yellow eye pixels on the head (the front, facing right) of an alien that has no glow colours."""
    alpha = image.getchannel("A")
    box = alpha.getbbox()
    if box is None:
        return image
    pixels = image.load()
    front = box[2] - 1
    rows = [y for y in range(box[1], box[3]) if alpha.getpixel((front, y))]
    cy = (min(rows) + max(rows)) // 2 if rows else (box[1] + box[3]) // 2
    # A few pixels back from the very tip, on the head, one eye either side of the middle.
    for dy in (-2, 2):
        for x in range(front - 2, box[0], -1):
            y = cy + dy
            if 0 <= y < image.height and alpha.getpixel((x, y)) and alpha.getpixel((x - 1, y)):
                pixels[x - 1, y] = EYE
                break
    return image


# Frames drawn open in the middle that the game shows with a dark screen inside.
FILLED = {"day_panel", "plate_info"}
SCREEN = (0x12, 0x14, 0x16, 255)


# Colours swapped after the palette snap: the menu window's PixelLab panel came with a purple screen that clashes
# with the other frames' dark slate.
RECOLOUR = {"panel": {(0x2b, 0x22, 0x36): SCREEN}}


def recolour(image, swaps):
    out = image.copy()
    out.putdata([swaps.get(p[:3], p) if p[3] else p for p in out.getdata()])
    return out


def fill_middle(image):
    """Fills the transparent middle of an open frame (everything transparent joined to the centre) with dark."""
    out = image.copy()
    pixels = out.load()
    w, h = out.size
    todo, seen = [(w // 2, h // 2)], set()
    while todo:
        x, y = todo.pop()
        if (x, y) in seen or not (0 <= x < w and 0 <= y < h) or pixels[x, y][3]:
            continue
        seen.add((x, y))
        pixels[x, y] = SCREEN
        todo += [(x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)]
    return out


def see_through(image):
    """The frame without its dark screen: the dark pixels joined to the middle become transparent."""
    out = image.copy()
    pixels = out.load()
    w, h = out.size
    dark = lambda p: p[3] and (p[0] + p[1] + p[2]) < 75
    todo, seen = [(w // 2, h // 2)], set()
    while todo:
        x, y = todo.pop()
        if (x, y) in seen or not (0 <= x < w and 0 <= y < h) or not dark(pixels[x, y]):
            continue
        seen.add((x, y))
        pixels[x, y] = (0, 0, 0, 0)
        todo += [(x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)]
    return out


# The steel and glass ramp of the palette (Tools/Art/palette.py), dark to light.
STEEL = [(0x1f, 0x2a, 0x36), (0x33, 0x47, 0x5a), (0x55, 0x70, 0x86), (0x8f, 0xb0, 0xc2)]


def steel_face(image):
    """The menu button was drawn with a green face; recoloured to the blue-grey steel of the HUD frames (picked
    2026-11-09), each green pixel to the steel shade of about the same brightness."""
    pixels = image.load()
    for y in range(image.height):
        for x in range(image.width):
            r, g, b, a = pixels[x, y]
            if a and g > r + 8 and g > b + 8:
                lum = r * 0.3 + g * 0.59 + b * 0.11
                pixels[x, y] = (*STEEL[0 if lum < 38 else 1 if lum < 62 else 2 if lum < 95 else 3], 255)
    return image


def main():
    for folder, picks in PICKS.items():
        folder.mkdir(parents=True, exist_ok=True)
        for source, name in picks.items():
            if name in HAND_EDITED and (folder / f"{name}.png").exists():
                print(f"{source}: kept {folder.relative_to(ROOT)}/{name}.png (edited by hand after the pick)")
                continue
            image = clean(Image.open(SRC / f"{source}.png").convert("RGBA"), snap=not name.startswith(NO_PALETTE))
            if name.startswith("gun_"):
                image = drop_specks(image)
                image = image.crop(image.getchannel("A").getbbox())
            if source.startswith("pro/ui"):
                # UI frames are 9-sliced: crop the transparent margin so the slice borders sit on the frame.
                image = image.crop(image.getchannel("A").getbbox())
            if name == "button":
                image = steel_face(image)
            if name in TONE:
                r, g, b, a = image.split()
                r, g, b = (c.point(lambda v: min(255, round(v * TONE[name]))) for c in (r, g, b))
                image = Image.merge("RGBA", (r, g, b, a))
            if name == "day_panel" and source.startswith("pro/ui15_"):
                # Drawn open in the middle: that is the frame around the day map as it is.
                image.save(folder / "map_frame.png")
            if name.startswith("portrait_"):
                image = portrait_heads.even_head(image, name.removeprefix("portrait_"))
            if name in RECOLOUR:
                image = recolour(image, RECOLOUR[name])
            if name in FILLED:
                image = fill_middle(image)
            image.save(folder / f"{name}.png")
            if name == "day_panel" and not source.startswith("pro/ui15_"):
                # The same frame around the day map, open in the middle so the map shows through.
                see_through(image).save(folder / "map_frame.png")
            if name in EYES or name.rsplit("_", 1)[0] in EYES:
                glow = eyes(image)
                if glow.getbbox() is None:
                    image = add_eyes(image)
                    image.save(folder / f"{name}.png")
                    glow = eyes(image)
                    print(f"{source}: no glow colours, eyes painted on the head")
                glow.save(folder / f"{name}_eyes.png")
            print(f"{source} -> {folder.relative_to(ROOT)}/{name}.png")


def copy_buildings():
    BUILDINGS_DIR.mkdir(parents=True, exist_ok=True)
    for old in BUILDINGS_DIR.glob("bld_*.png"):
        if old.stem not in BUILDINGS:
            old.unlink()
            old.with_suffix(".png.meta").unlink(missing_ok=True)
    for name, source in BUILDINGS.items():
        raw = Image.open(SRC / "pro" / f"{source}.png").convert("RGBA")
        opaque = raw.crop(raw.getbbox())
        cells = Image.new("RGBA", (-(-opaque.width // 16) * 16, -(-opaque.height // 16) * 16))
        cells.paste(opaque, (0, cells.height - opaque.height))
        clean(cells).save(BUILDINGS_DIR / f"{name}.png")
    print(f"{len(BUILDINGS)} buildings -> {BUILDINGS_DIR.relative_to(ROOT)}")


# Colony props (PixelLab Pro, strictly top-down; Colony Dressing review, 2026-11-13): cropped to their opaque part and
# centred in whole cells, so NightSceneBuilder's ColonyProps can block the cells they cover.
PROPS_DIR = SPRITES / "Props"
# Kind -> the picked PixelLab Pro images; each copy on the map takes one at random (<kind>_<n>.png). All of a kind's
# variants are padded to the same whole-cell size, so any of them fits the spot the placer found.
PROPS = {
    "prop_tank": ["cp_tank_21", "cp_tank_04", "cp_tank_08", "cp_tank_55"],
    "prop_container": ["cp_container_03", "cp_container_13", "cp_container_12", "cp_container_06", "cp_container_02", "cp_container_07"],
    "prop_pallet": ["cp_pallet_01", "cp_pallet_45"],
    "prop_gasrack": ["cp_gasrack_04", "cp_gasrack_13", "cp_gasrack_22", "cp_gasrack_36"],
    "prop_hydro": ["cp_hydro_01", "cp_hydro_24", "cp_hydro_34"],
    "prop_junction": ["cp_junction_22", "cp_junction_44", "cp_junction_55", "cp_junction_03", "cp_junction_36", "cp_junction_08"],
    "prop_solar": ["cp_solar_04", "cp_solar_18", "cp_solar_23", "cp_solar_36", "cp_solar_13", "cp_solar_61"],
    "prop_spool": ["cp_spool_05", "cp_spool_49"],
    "prop_charger": ["cp_charger_01"],
    "prop_drone": ["cp_drone_01"],
    "prop_weather": ["cp_weather_12", "cp_weather_04", "cp_weather_23", "cp_weather_33"],
    # Redrawn strictly top-down (the first round showed front faces), 2026-11-13.
    "prop_scrubber": ["cp2_scrubber_03", "cp2_scrubber_09", "cp2_scrubber_18", "cp2_scrubber_26", "cp2_scrubber_31"],
    "prop_lockers": ["cp2_lockers_01", "cp2_lockers_05", "cp2_lockers_16", "cp2_lockers_22", "cp2_lockers_35"],
    "prop_compactor": ["cp2_compactor_01", "cp2_compactor_02", "cp2_compactor_04", "cp2_compactor_18", "cp2_compactor_21"],
    "prop_hauler": ["cp2_hauler_01", "cp2_hauler_07", "cp2_hauler_14", "cp2_hauler_19", "cp2_hauler_26"],
    "prop_heatx": ["cp2_heatx_03", "cp2_heatx_10", "cp2_heatx_17", "cp2_heatx_21", "cp2_heatx_27"],
    "cable": ["cd_cable_01", "cd_cable_25"],
}


# Props whose fans spin: one PixelLab loop per variant, in the same order as PROPS (Colony Dressing review: the fans
# turned in code looked broken at this size).
PROP_SPINS = {
    "prop_heatx": [f"heatx_spin_{n}" for n in range(1, 6)],
    "prop_scrubber": [f"scrubber_spin_{n}" for n in range(1, 6)],
}


# Where a kind's fans are, as a part of its opaque box (left, top, right, bottom fractions): the scrubbers' one fan
# is in the top half, and their loops nudged the lower body.
SPIN_AREA = {"prop_scrubber": (0.0, 0.0, 1.0, 0.5)}


def spin_mask(still, frames, area=None):
    """Where a spin loop really moves: the pixels any frame changes, grown by a pixel, keeping only the big patches
    (the fans); stray specks and a body nudged by a pixel are left out."""
    w, h = still.size
    sp = still.load()
    changed = set()
    for frame in frames:
        fp = frame.load()
        for y in range(h):
            for x in range(w):
                if abs(sum(fp[x, y][:3]) - sum(sp[x, y][:3])) > 60 or (fp[x, y][3] > 128) != (sp[x, y][3] > 128):
                    changed.add((x, y))
    grown = {(x + dx, y + dy) for x, y in changed for dx in (-1, 0, 1) for dy in (-1, 0, 1)}
    keep = set()
    seen = set()
    for start in grown:
        if start in seen:
            continue
        stack, patch = [start], []
        seen.add(start)
        while stack:
            c = stack.pop()
            patch.append(c)
            for d in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                n = (c[0] + d[0], c[1] + d[1])
                if n in grown and n not in seen:
                    seen.add(n)
                    stack.append(n)
        if len(patch) >= 40:
            keep.update(patch)
    if area is not None:
        l, t, r, b = still.getbbox()
        x0, y0 = l + (r - l) * area[0], t + (b - t) * area[1]
        x1, y1 = l + (r - l) * area[2], t + (b - t) * area[3]
        keep = {(x, y) for x, y in keep if x0 <= x < x1 and y0 <= y < y1}
    mask = Image.new("L", (w, h), 0)
    for x, y in keep:
        if 0 <= x < w and 0 <= y < h and sp[x, y][3] > 0:
            mask.putpixel((x, y), 255)
    return mask


def copy_props():
    PROPS_DIR.mkdir(parents=True, exist_ok=True)
    wanted = {f"{kind}_{i}" for kind, sources in PROPS.items() for i in range(1, len(sources) + 1)}
    for old in PROPS_DIR.glob("*.png"):
        if old.stem not in wanted:
            old.unlink()
            old.with_suffix(".png.meta").unlink(missing_ok=True)
    for kind, sources in PROPS.items():
        crops = []
        for source in sources:
            raw = Image.open(SRC / "pro" / f"{source}.png").convert("RGBA")
            crops.append(raw.crop(raw.getbbox()))
        width = -(-max(c.width for c in crops) // 16) * 16
        height = -(-max(c.height for c in crops) // 16) * 16
        for i, opaque in enumerate(crops, start=1):
            cells = Image.new("RGBA", (width, height))
            cells.paste(opaque, ((width - opaque.width) // 2, (height - opaque.height) // 2))
            clean(cells).save(PROPS_DIR / f"{kind}_{i}.png")
            # A variant with its own loop (fans spinning, animate.py) gets its frames cut exactly like the sprite.
            spins = PROP_SPINS.get(kind)
            if spins:
                raw = Image.open(SRC / "pro" / f"{sources[i - 1]}.png").convert("RGBA")
                box = raw.getbbox()
                out = ANIM_DIR / "props" / f"{kind}_{i}"
                out.mkdir(parents=True, exist_ok=True)
                # The loop's last frame repeats its first; dropped so the spin doesn't hitch.
                frames = [Image.open(f).convert("RGBA") for f in sorted((SRC / "anim" / spins[i - 1]).glob("frame_*.png"))[:-1]]
                mask = spin_mask(raw, frames, SPIN_AREA.get(kind))
                for n, frame in enumerate(frames, start=1):
                    # Only the fans move: the still sprite, with the moving patches taken from the loop.
                    still = raw.copy()
                    still.paste(frame, (0, 0), mask)
                    cut = still.crop(box)
                    cells = Image.new("RGBA", (width, height))
                    cells.paste(cut, ((width - cut.width) // 2, (height - cut.height) // 2))
                    clean(cells).save(out / f"frame_{n:02d}.png")
    print(f"{len(wanted)} prop variants -> {PROPS_DIR.relative_to(ROOT)}")


ANIM_SRC = SRC / "anim"
ANIM_DIR = SPRITES / "Anim"
# Kept on the Alien Animations page (the Snatcher's on the Snatcher and Lamps page). Each frame gets its own glowing-eyes layer, so the eyes follow the head.
# Since 2026-11-09 every alien type has four looks (<type>, <type>_2 to _4), each with its own animations.
ANIMATIONS = [f"{alien}{look}_{kind}"
              for alien, kinds in (("runner", ("move", "bite")), ("crawler", ("move", "bite")), ("brute", ("move", "bite")),
                                   ("snatcher", ("move", "carry")), ("spitter", ("move", "bite")), ("leaper", ("move", "bite")))
              for look in ("", "_2", "_3", "_4") for kind in kinds]


# Prop animations (no eyes layer): the burning barrel picked on the Art Style Pass page.
PROP_ANIMATIONS = ["fire_barrel", "fx_smoke", "fx_spark", "windsock"] + [f"marine_death_{n}" for n in range(1, 10)]   # each marine look falling dead
# Frames kept from a prop animation (the spark's last frame flashes back to full; the burst ends on the one before).
PROP_FRAMES = {"fx_spark": 6}
# The marines' dive roll (style A, the tuck somersault, picked on the New Aliens and Dive Roll page), one per look:
# marine_roll_a was made from marine_1, marine_roll_a_<n> from marine_<n>. Copied as Anim/marine_roll_<n>.
ROLLS = {"marine_roll_a": "marine_roll_1", **{f"marine_roll_a_{n}": f"marine_roll_{n}" for n in range(2, 10)}}


def copy_animations():
    for source, name in ROLLS.items():
        out = ANIM_DIR / name
        out.mkdir(parents=True, exist_ok=True)
        for frame in sorted((ANIM_SRC / source).glob("frame_*.png")):
            clean(Image.open(frame).convert("RGBA")).save(out / frame.name)
    for name in PROP_ANIMATIONS:
        out = ANIM_DIR / name
        out.mkdir(parents=True, exist_ok=True)
        frames = sorted((ANIM_SRC / name).glob("frame_*.png"))
        for frame in frames[:PROP_FRAMES.get(name, len(frames))]:
            clean(Image.open(frame).convert("RGBA")).save(out / frame.name)
    for name in ANIMATIONS:
        out = ANIM_DIR / name
        out.mkdir(parents=True, exist_ok=True)
        for frame in sorted((ANIM_SRC / name).glob("frame_*.png")):
            image = clean(Image.open(frame).convert("RGBA"))
            image.save(out / frame.name)
            eyes(image).save(out / frame.name.replace(".png", "_eyes.png"))
    print(f"{len(ANIMATIONS)} animations -> {ANIM_DIR.relative_to(ROOT)}")


if __name__ == "__main__":
    copy_buildings()
    copy_props()
    copy_animations()
    main()
