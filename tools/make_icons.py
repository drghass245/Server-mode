#!/usr/bin/env python3
"""Generates the Server Mode icons: a rounded square with three stacked server units and status LEDs.

Usage: python3 tools/make_icons.py <output_dir> [preview_png_dir]
Writes app.ico, on.ico, off.ico, attention.ico and battery.ico with sizes 16-256.
"""
import os
import sys

from PIL import Image, ImageDraw

VARIANTS = {
    "app": ((37, 99, 235), (134, 239, 172)),
    "on": ((22, 140, 64), (187, 247, 208)),
    "off": ((107, 114, 128), (209, 213, 219)),
    "attention": ((196, 120, 0), (255, 236, 179)),
    "battery": ((200, 30, 30), (254, 202, 202)),
}
SIZES = [16, 20, 24, 32, 40, 48, 64, 128, 256]


def draw(size, background, led):
    scale = 4  # draw large, then downsample for smooth edges
    s = size * scale
    image = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    d = ImageDraw.Draw(image)
    d.rounded_rectangle((0, 0, s - 1, s - 1), radius=int(s * 0.22), fill=background + (255,))
    margin = s * (0.17 if size >= 32 else 0.14)
    gap = s * (0.06 if size >= 32 else 0.08)
    unit_h = (s - 2 * margin - 2 * gap) / 3
    for i in range(3):
        top = margin + i * (unit_h + gap)
        d.rounded_rectangle((margin, top, s - margin, top + unit_h), radius=unit_h * 0.28, fill=(255, 255, 255, 255))
        r = unit_h * 0.2
        cx, cy = s - margin - unit_h * 0.45, top + unit_h / 2
        d.ellipse((cx - r, cy - r, cx + r, cy + r), fill=background + (255,) if i else led + (255,))
        if i == 0:
            d.ellipse((cx - r * 0.55, cy - r * 0.55, cx + r * 0.55, cy + r * 0.55), fill=background + (255,))
    return image.resize((size, size), Image.LANCZOS)


def main():
    out = sys.argv[1]
    preview = sys.argv[2] if len(sys.argv) > 2 else None
    os.makedirs(out, exist_ok=True)
    for name, (background, led) in VARIANTS.items():
        images = [draw(size, background, led) for size in SIZES]
        images[-1].save(os.path.join(out, name + ".ico"), sizes=[(i.width, i.height) for i in images],
                        append_images=images[:-1])
        if preview:
            os.makedirs(preview, exist_ok=True)
            images[-1].save(os.path.join(preview, name + ".png"))


if __name__ == "__main__":
    main()
