#!/usr/bin/env python3
"""Generate the installer's static artwork (build-time only).

The built installer is pure C# / .NET Framework 4.8 and never needs Python.
This script is only used when the artwork needs to be regenerated:

    python installer/tools/make-assets.py

Requires Pillow and qrcode.  Outputs (all inside installer/assets/):
  * icon.ico      - multi-size application icon (red rounded square + "中")
  * logo.png      - 256px logo used in the header / About page
  * qr-trc20.png  - TRC-20 (Tron) donation QR for the support address

The support address below must stay in sync with installer/src/AppInfo.cs.
"""

from __future__ import annotations

import hashlib
import sys
from pathlib import Path

try:
    from PIL import Image, ImageDraw, ImageFont
    import qrcode
except ImportError as exc:  # pragma: no cover - build-time helper
    raise SystemExit(
        "make-assets.py needs Pillow and qrcode (pip install pillow qrcode): %s" % exc
    )

ROOT = Path(__file__).resolve().parent.parent
ASSETS = ROOT / "assets"
SUPPORT_ADDRESS = "TVi9di5dPZQySo37uLqEpRuABu13Cia2Ww"
FONT_CANDIDATES = [
    r"C:\Windows\Fonts\msyhbd.ttc",
    r"C:\Windows\Fonts\msyh.ttc",
    r"C:\Windows\Fonts\simhei.ttf",
]


def pick_font(size: int) -> ImageFont.FreeTypeFont:
    for candidate in FONT_CANDIDATES:
        if Path(candidate).exists():
            try:
                return ImageFont.truetype(candidate, size=size)
            except OSError:
                continue
    raise SystemExit("No Chinese-capable bold font found (expected msyhbd.ttc / msyh.ttc / simhei.ttf).")


def vertical_gradient(size: int, top: tuple[int, int, int], bottom: tuple[int, int, int]) -> Image.Image:
    image = Image.new("RGB", (size, size))
    pixels = image.load()
    for y in range(size):
        t = y / max(1, size - 1)
        color = tuple(int(round(top[i] + (bottom[i] - top[i]) * t)) for i in range(3))
        for x in range(size):
            pixels[x, y] = color
    return image


def make_logo() -> Image.Image:
    """Draw the logo at 1024px and downsample to 256px."""
    big = 1024
    canvas = Image.new("RGBA", (big, big), (0, 0, 0, 0))
    gradient = vertical_gradient(big, (176, 36, 44), (231, 74, 78)).convert("RGBA")

    mask = Image.new("L", (big, big), 0)
    ImageDraw.Draw(mask).rounded_rectangle((40, 40, big - 40, big - 40), radius=232, fill=255)
    canvas.paste(gradient, (0, 0), mask)

    draw = ImageDraw.Draw(canvas)
    # Soft highlight ring for a little depth.
    draw.rounded_rectangle(
        (78, 78, big - 78, big - 78),
        radius=204,
        outline=(255, 255, 255, 46),
        width=10,
    )
    font = pick_font(590)
    # Center the glyph optically with its ink box.
    bbox = draw.textbbox((0, 0), "中", font=font)
    text_w, text_h = bbox[2] - bbox[0], bbox[3] - bbox[1]
    x = (big - text_w) / 2 - bbox[0]
    y = (big - text_h) / 2 - bbox[1] - 8
    draw.text((x + 8, y + 12), "中", font=font, fill=(90, 12, 18, 70))
    draw.text((x, y), "中", font=font, fill=(255, 255, 255, 255))
    return canvas.resize((256, 256), Image.LANCZOS)


def make_icon(logo: Image.Image) -> None:
    ico_path = ASSETS / "icon.ico"
    logo.save(
        ico_path,
        format="ICO",
        sizes=[(16, 16), (20, 20), (24, 24), (32, 32), (40, 40), (48, 48), (64, 64), (128, 128), (256, 256)],
    )


def make_qr() -> None:
    qr = qrcode.QRCode(
        version=None,
        error_correction=qrcode.constants.ERROR_CORRECT_M,
        box_size=12,
        border=4,
    )
    qr.add_data(SUPPORT_ADDRESS)
    qr.make(fit=True)
    image = qr.make_image(fill_color=(17, 24, 39), back_color=(255, 255, 255)).convert("RGB")
    image.save(ASSETS / "qr-trc20.png", format="PNG", optimize=True)
    print("QR modules: %d x %d, image: %s" % (qr.modules_count, qr.modules_count, image.size))


def main() -> int:
    ASSETS.mkdir(parents=True, exist_ok=True)
    logo = make_logo()
    logo.save(ASSETS / "logo.png", format="PNG", optimize=True)
    make_icon(logo)
    make_qr()
    for name in ("icon.ico", "logo.png", "qr-trc20.png"):
        path = ASSETS / name
        digest = hashlib.sha256(path.read_bytes()).hexdigest()
        print("%-14s %8d bytes  sha256=%s" % (name, path.stat().st_size, digest))
    print("Support address embedded in QR: %s" % SUPPORT_ADDRESS)
    return 0


if __name__ == "__main__":
    sys.exit(main())
