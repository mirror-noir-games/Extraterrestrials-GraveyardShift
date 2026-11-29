"""Evens out the squad portraits' head sizes (used by clean_sprites.py).

The portraits are 48x48 and drawn in the same 96x96 box on the squad cards, but PixelLab draws the heads at
different sizes. Each portrait whose head is off by more than 6% is scaled so its head (helmet or scalp top to
chin) is HEAD pixels tall, with the head's top at row TOP and its centre in the middle.

Scaling uses majority resampling: each new pixel takes the original colour that covers most of its area, so no
colours are mixed and the pixels stay as crisp as the hand-drawn ones (blending made them look blurry). A smaller
portrait that ends above the bottom edge gets its last row of shoulders carried down to the edge.

The measurements in HEADS are for the picked versions in clean_sprites.py; measure again when a pick changes.
"""
from PIL import Image

HEAD, TOP = 28.0, 9.0
SIZE = 48

# Portrait name: (head top y, chin y, head centre x), measured on the picked 48x48 portrait (2026-11-10; Lindqvist
# and Kowal 2026-11-18; Okafor's and Doyle's pictures swapped, Moreno and Doyle redrawn 2026-11-20).
HEADS = {
    "okafor": (9, 37, 24), "lindqvist": (8, 32, 24), "moreno": (4, 38, 24.5), "nakamura": (2.5, 33, 24),
    "brandt": (7.5, 36.5, 26), "achebe": (9.5, 37, 25), "kowal": (8, 34, 25), "silva": (10, 35, 25.5),
    "doyle": (6, 37.5, 25.5), "1": (11, 37, 25), "2": (3, 39, 23), "3": (11, 36, 24.5),
}


def majority_resize(image, size):
    """Scales a SIZE x SIZE image to size x size, each new pixel the colour covering most of its area."""
    src = image.load()
    out = Image.new("RGBA", (size, size))
    dst = out.load()
    step = SIZE / size
    for y in range(size):
        for x in range(size):
            x0, x1, y0, y1 = x * step, (x + 1) * step, y * step, (y + 1) * step
            votes = {}
            for sy in range(int(y0), min(SIZE, int(y1 + 0.999))):
                for sx in range(int(x0), min(SIZE, int(x1 + 0.999))):
                    weight = (min(x1, sx + 1) - max(x0, sx)) * (min(y1, sy + 1) - max(y0, sy))
                    if weight > 0:
                        colour = src[sx, sy] if src[sx, sy][3] > 8 else (0, 0, 0, 0)
                        votes[colour] = votes.get(colour, 0) + weight
            dst[x, y] = max(votes, key=votes.get)
    return out


def drop_stray_bottom_line(image):
    """PixelLab sometimes draws a pale line along a portrait's bottom edge: that row becomes a copy of the one above."""
    alpha = image.getchannel("A")
    box = alpha.getbbox()
    if box is None or box[3] < 2:
        return image
    bottom = box[3] - 1
    px = image.load()
    opaque = [px[x, bottom] for x in range(image.width) if px[x, bottom][3] > 8]
    if opaque and sum(1 for p in opaque if sum(p[:3]) > 600) > 0.6 * len(opaque):
        image = image.copy()
        px = image.load()
        for x in range(image.width):
            px[x, bottom] = px[x, bottom - 1]
    return image


def even_head(image, name):
    """The portrait with its head at the shared size and height, or unchanged if it's close enough or unmeasured."""
    image = drop_stray_bottom_line(image)
    if name not in HEADS:
        return image
    top, chin, centre = HEADS[name]
    factor = HEAD / (chin - top)
    if abs(factor - 1) < 0.06:
        return image
    size = round(SIZE * factor)
    small = majority_resize(image, size)
    out = Image.new("RGBA", (SIZE, SIZE))
    out.paste(small, (round(SIZE / 2 - centre * factor), round(TOP - top * factor)), small)
    alpha = out.getchannel("A")
    bottom = max(y for y in range(SIZE) if any(alpha.getpixel((x, y)) for x in range(SIZE)))
    for y in range(bottom + 1, SIZE):
        for x in range(SIZE):
            out.putpixel((x, y), out.getpixel((x, bottom)))
    return out
