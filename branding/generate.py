#!/usr/bin/env python3
"""Renders the Huherko Remote graphics from the shapes below. Needs rsvg-convert, Pillow and the Inter font.

Run it from the root of the repository: python3 branding/generate.py
"""
import base64
import io
import re
import struct
import subprocess

from PIL import Image

DARK, LIGHT, TEAL, INK = "#16232E", "#E8EBEE", "#2DD4BF", "#0F766E"


def mark(post, link):
    """The letter H as two computers joined by a connection, on a 256 x 256 grid."""
    return (f'<g fill="{post}"><rect x="58" y="52" width="36" height="152" rx="12"/>'
            f'<rect x="162" y="52" width="36" height="152" rx="12"/></g>'
            f'<rect x="76" y="117" width="104" height="22" fill="{link}"/>'
            f'<circle cx="76" cy="128" r="25" fill="{link}"/><circle cx="180" cy="128" r="25" fill="{link}"/>')


def svg(width, height, body):
    return f'<svg xmlns="http://www.w3.org/2000/svg" width="{width}" height="{height}" viewBox="0 0 {width} {height}">{body}</svg>'


def name(x, y, size, first, second, anchor="start"):
    return (f'<text x="{x}" y="{y}" font-family="Inter" font-weight="600" font-size="{size}" text-anchor="{anchor}">'
            f'<tspan fill="{first}">Huherko</tspan><tspan fill="{second}" dx="0.25em">Remote</tspan></text>')


ICON = svg(256, 256, f'<rect width="256" height="256" rx="44" fill="{DARK}"/>' + mark(LIGHT, TEAL))


def png(source, width=None):
    command = ["rsvg-convert", "-f", "png"] + (["-w", str(width)] if width else [])
    return subprocess.run(command, input=source.encode(), stdout=subprocess.PIPE, check=True).stdout


def ico(source, sizes=(16, 20, 24, 32, 40, 48, 64, 128, 256)):
    """32-bit frames: bitmaps, which every Windows component reads, and PNG for the largest."""
    frames = []
    for size in sizes:
        data = png(source, size)
        if size < 256:
            image = Image.open(io.BytesIO(data)).convert("RGBA").transpose(Image.Transpose.FLIP_TOP_BOTTOM)
            red, green, blue, alpha = image.split()
            pixels = Image.merge("RGBA", (blue, green, red, alpha)).tobytes()
            mask_row = (size + 31) // 32 * 4
            data = struct.pack("<IiiHHIIiiII", 40, size, size * 2, 1, 32, 0, 0, 0, 0, 0, 0) + pixels + bytes(mask_row * size)
        frames.append((size, data))
    offset = 6 + 16 * len(frames)
    header = struct.pack("<HHH", 0, 1, len(frames))
    for size, data in frames:
        header += struct.pack("<BBBBHHII", size % 256, size % 256, 0, 0, 1, 32, len(data), offset)
        offset += len(data)
    return header + b"".join(data for _, data in frames)


def write(path, data):
    with open(path, "wb") as file:
        file.write(data)


def placed(x, y, scale, post, link):
    return f'<g transform="translate({x} {y}) scale({scale})">{mark(post, link)}</g>'


write("branding/huherko-remote-icon.svg", ICON.encode())
icon = ico(ICON)
for target in ("mRemoteNG/Icons/mRemoteNG.ico", "mRemoteNG/Resources/mRemoteNG_Icon.ico", "mRemoteNGInstaller/Installer/Resources/AppIcon.ico"):
    write(target, icon)

# The icon of the main window is embedded in its resource file.
form = "mRemoteNG/UI/Forms/frmMain.resx"
with open(form, encoding="utf-8", newline="") as file:
    resx = file.read()
encoded = base64.b64encode(icon).decode()
rows = "".join("\n        " + encoded[i:i + 80] for i in range(0, len(encoded), 80)) + "\n"
resx, count = re.subn(r'(<data name="\$this\.Icon"[^>]*>\s*<value>).*?(</value>)', lambda m: m[1] + rows + m[2], resx, flags=re.S)
if count != 1:
    raise SystemExit(f"{form} has {count} icons instead of 1")
with open(form, "w", encoding="utf-8", newline="") as file:
    file.write(resx)

header = svg(450, 120, f'<rect width="450" height="120" fill="{DARK}"/>' + placed(8, 8, 0.4, LIGHT, TEAL)
             + name(110, 64, 38, TEAL, LIGHT)
             + f'<text x="112" y="90" font-family="Inter" font-size="16" fill="{LIGHT}">Based on mRemoteNG</text>')
write("mRemoteNG/Resources/Header_dark.png", png(header))
for size in (150, 70):
    tile = svg(256, 256, f'<rect width="256" height="256" fill="{DARK}"/>' + placed(38, 38, 0.7, LIGHT, TEAL))
    write(f"mRemoteNG/VisualElements_{size}.png", png(tile, size))
write("mRemoteNGInstaller/Installer/Resources/Installer_Header.png",
      png(svg(497, 57, f'<rect width="497" height="57" fill="{LIGHT}"/>' + placed(284, 6, 0.17, DARK, INK) + name(484, 36, 19, INK, DARK, "end"))))
write("mRemoteNGInstaller/Installer/Resources/Installer_Side.png",
      png(svg(493, 312, f'<rect width="493" height="312" fill="#FFFFFF"/><rect width="164" height="312" fill="{LIGHT}"/>'
              + placed(18, 160, 0.5, DARK, INK) + name(82, 296, 15, INK, DARK, "middle"))))
write("mRemoteNGDocumentation/logo.png", png(ICON))
