#!/usr/bin/env python3
"""Renders the Huherko Remote graphics from the shapes below. Needs rsvg-convert, Pillow and the Inter font.

Run it from the root of the repository: python3 branding/generate.py
"""
from raster import embed, ico, png, svg, write

DARK, LIGHT, TEAL, INK = "#16232E", "#E8EBEE", "#2DD4BF", "#0F766E"


def mark(post, link):
    """The letter H as two computers joined by a connection, on a 256 x 256 grid."""
    return (f'<g fill="{post}"><rect x="58" y="52" width="36" height="152" rx="12"/>'
            f'<rect x="162" y="52" width="36" height="152" rx="12"/></g>'
            f'<rect x="76" y="117" width="104" height="22" fill="{link}"/>'
            f'<circle cx="76" cy="128" r="25" fill="{link}"/><circle cx="180" cy="128" r="25" fill="{link}"/>')


def name(x, y, size, first, second, anchor="start"):
    return (f'<text x="{x}" y="{y}" font-family="Inter" font-weight="600" font-size="{size}" text-anchor="{anchor}">'
            f'<tspan fill="{first}">Huherko</tspan><tspan fill="{second}" dx="0.25em">Remote</tspan></text>')


ICON = svg(256, 256, f'<rect width="256" height="256" rx="44" fill="{DARK}"/>' + mark(LIGHT, TEAL))


def placed(x, y, scale, post, link):
    return f'<g transform="translate({x} {y}) scale({scale})">{mark(post, link)}</g>'


write("branding/huherko-remote-icon.svg", ICON.encode())
icon = ico(lambda size: ICON, (16, 20, 24, 32, 40, 48, 64, 128, 256))
for target in ("HuherkoRemote/Icons/mRemoteNG.ico", "HuherkoRemote/Resources/HuherkoRemote_Icon.ico", "HuherkoRemote.Installer/Installer/Resources/AppIcon.ico"):
    write(target, icon)

# The icon of the main window is embedded in its resource file.
embed("HuherkoRemote/UI/Forms/frmMain.resx", "$this.Icon", icon)

header = svg(450, 120, f'<rect width="450" height="120" fill="{DARK}"/>' + placed(8, 8, 0.4, LIGHT, TEAL)
             + name(110, 64, 38, TEAL, LIGHT)
             + f'<text x="112" y="90" font-family="Inter" font-size="16" fill="{LIGHT}">Based on mRemoteNG</text>')
write("HuherkoRemote/Resources/Header_dark.png", png(header))
for size in (150, 70):
    tile = svg(256, 256, f'<rect width="256" height="256" fill="{DARK}"/>' + placed(38, 38, 0.7, LIGHT, TEAL))
    write(f"HuherkoRemote/VisualElements_{size}.png", png(tile, size))
write("HuherkoRemote.Installer/Installer/Resources/Installer_Header.png",
      png(svg(497, 57, f'<rect width="497" height="57" fill="{LIGHT}"/>' + placed(284, 6, 0.17, DARK, INK) + name(484, 36, 19, INK, DARK, "end"))))
write("HuherkoRemote.Installer/Installer/Resources/Installer_Side.png",
      png(svg(493, 312, f'<rect width="493" height="312" fill="#FFFFFF"/><rect width="164" height="312" fill="{LIGHT}"/>'
              + placed(18, 160, 0.5, DARK, INK) + name(82, 296, 15, INK, DARK, "middle"))))
write("HuherkoRemote.Documentation/logo.png", png(ICON))
