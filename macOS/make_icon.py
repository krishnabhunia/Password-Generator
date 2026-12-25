"""Draws the app icon for macOS and writes macOS/PasswordGenerator.icns.

The Mac icon is the same blue tile with the white key as the Windows icon, drawn again at 1024 pixels
(a Retina Dock shows it that large) and with the margin and corner shape macOS icons have.
Run it again only when the icon changes:  python macOS/make_icon.py   (needs Pillow)
"""
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter

SIZE = 1024          # the largest picture in an .icns file
SCALE = 4            # drawn four times larger, then reduced, so the edges are smooth
TILE = 824           # macOS icons leave a margin around the tile
RADIUS = 185         # the corner of a macOS icon tile
BLUE = (15, 108, 189, 255)
WHITE = (255, 255, 255, 255)


def draw_icon() -> Image.Image:
    big = SIZE * SCALE
    edge = (SIZE - TILE) // 2 * SCALE
    tile_box = (edge, edge, big - edge, big - edge)

    # A soft shadow under the tile, as the icons of other Mac apps have.
    shadow = Image.new("RGBA", (big, big), (0, 0, 0, 0))
    ImageDraw.Draw(shadow).rounded_rectangle(
        (tile_box[0], tile_box[1] + 10 * SCALE, tile_box[2], tile_box[3] + 10 * SCALE), RADIUS * SCALE, fill=(0, 0, 0, 70))
    shadow = shadow.filter(ImageFilter.GaussianBlur(12 * SCALE))

    tile = Image.new("RGBA", (big, big), (0, 0, 0, 0))
    draw = ImageDraw.Draw(tile)
    draw.rounded_rectangle(tile_box, RADIUS * SCALE, fill=BLUE)

    # The key, on a 256 grid like the Windows icon: a ring at the lower left, the shaft up to the right, two teeth.
    unit = TILE * SCALE / 256

    def at(x: float, y: float) -> tuple[float, float]:
        return edge + x * unit, edge + y * unit

    def line(a: tuple[float, float], b: tuple[float, float], width: float) -> None:
        draw.line([at(*a), at(*b)], fill=WHITE, width=round(width * unit))

    stroke = 22
    ring, outer = (93, 160), 44
    cx, cy = at(*ring)
    draw.ellipse((cx - outer * unit, cy - outer * unit, cx + outer * unit, cy + outer * unit), fill=WHITE)
    inner = outer - stroke
    draw.ellipse((cx - inner * unit, cy - inner * unit, cx + inner * unit, cy + inner * unit), fill=BLUE)
    line((122, 131), (198, 55), stroke)        # the shaft
    line((192, 49), (214, 71), 18)             # the tooth at the end
    line((166, 87), (184, 105), 18)            # the second, shorter tooth

    icon = Image.alpha_composite(shadow, tile)
    return icon.resize((SIZE, SIZE), Image.LANCZOS)


if __name__ == "__main__":
    target = Path(__file__).with_name("PasswordGenerator.icns")
    draw_icon().save(target, format="ICNS", sizes=[(16, 16), (32, 32), (64, 64), (128, 128), (256, 256), (512, 512), (1024, 1024)])
    print(f"wrote {target} ({target.stat().st_size:,} bytes)")
