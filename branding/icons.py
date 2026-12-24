#!/usr/bin/env python3
"""Renders the icons of the toolbars, menus and connections. Needs rsvg-convert and Pillow.

Run it from the root of the repository: python3 branding/icons.py [--import FOLDER]
The glyphs are in branding/icons: "fluent" has those of Fluent UI System Icons, "own" those made for this project.
--import copies the glyphs named below from the folder "icons" of the npm package @fluentui/svg-icons.
"""
import glob
import io
import os
import re
import shutil
import sys

from PIL import Image

from raster import embed, ico, png, svg, write

# Every color stands out by at least 3 : 1 from white and from the dark background #252526.
GREY, BLUE, GREEN, RED, AMBER, FOLDER = "#7A828C", "#2E86DE", "#2E9A4B", "#E0484D", "#B97A00", "#B98230"

RESOURCES = {
    "ASPWebSite_16x": ("globe", BLUE), "AddFolder_16x": ("folder_add", FOLDER), "AddItem_16x": ("add_square", GREEN),
    "Add_16x": ("add", GREEN), "AppearanceEditor_16x": ("paint_brush", BLUE), "CloseSolution_16x": ("dismiss_circle", RED),
    "Close_16x": ("dismiss", GREY), "CollapseAll_16x": ("arrow_collapse_all", GREY), "Console_16x": ("console", GREY),
    "Copy_16x": ("copy", GREY), "Diagram_16x": ("flowchart", GREY), "Disconnect_16x": ("plug_disconnected", RED),
    "DocumentsFolder_16x": ("folder_open", FOLDER), "Document_16x": ("document", GREY),
    "ExpandAll_16x": ("arrow_expand_all", GREY), "ExpandDown_16x": ("chevron_down", GREY), "Export_16x": ("arrow_export", BLUE),
    "ExtendedProperty_16x": ("options", GREY), "F1Help_16x": ("question_circle", BLUE), "Favorite_16x": ("star", AMBER),
    "FolderClosed_16x": ("folder", FOLDER), "FullScreen_16x": ("full_screen_maximize", GREY),
    "GlyphDown_16x": ("caret_down", GREY), "GlyphLeft_16x": ("caret_left", GREY), "GlyphRight_16x": ("caret_right", GREY),
    "GlyphUp_16x": ("caret_up", GREY), "HostStatus_Check": ("circle_hint", GREY), "HostStatus_Off": ("dismiss_circle", RED),
    "HostStatus_On": ("checkmark_circle", GREEN), "InsertPanel_16x": ("window_new", GREY), "Key_16x": ("key", GREY),
    "Lock_16x": ("lock_closed", GREY), "LogError_16x": ("error_circle", RED), "LogWarning_16x": ("warning", AMBER),
    "Message_16x": ("comment", GREY), "Monitor_16x": ("desktop", GREY), "NewFile_16x": ("document_add", GREY),
    "OpenFile_16x": ("folder_open", FOLDER), "Panel_16x": ("window", GREY), "Property_16x": ("wrench", GREY),
    "PuttyConfig": ("window_wrench", GREY), "PuttySessions": ("window_multiple", BLUE), "Refresh_16x": ("arrow_clockwise", BLUE),
    "Remove_16x": ("subtract", GREY), "Rename_16x": ("rename", GREY), "Resize_16x": ("resize", GREY),
    "RunUpdate_16x": ("arrow_sync", GREEN), "Run_16x": ("play", GREEN), "SQLDatabase_16x": ("database", BLUE),
    "Save_16x": ("save", BLUE), "SchemaObjectProperty_16x": ("organization_horizontal", GREY), "Schema_16x": ("organization", GREY),
    "SearchAndApps_16x": ("search_square", GREY), "Search_16x": ("search", GREY), "Settings_16x": ("settings", GREY),
    "SortAscending_16x": ("text_sort_ascending", GREY), "SortDescending_16x": ("text_sort_descending", GREY),
    "StartupProject_16x": ("play_circle", GREEN), "StatusInformation_16x": ("info", BLUE), "Stop_16x": ("stop", RED),
    "SyncArrow_16x": ("arrow_swap", GREY), "Tab_16x": ("tab", GREY), "Test_16x": ("beaker", GREEN),
    "ToggleOfficeKeyboardScheme_16x": ("keyboard", GREY), "UIAboutBox_16x": ("info", GREY),
    "UniqueKeyError_16x": ("key", RED), "ViewDownBySchema_16x": ("branch", GREY), "ConnectedOverlay": ("connected", GREEN),
}

# Connections files name these icons, so the names stay, also those of products. The pictures show the purpose only.
CONNECTIONS = {
    "Admin": ("person_key", "#3B6FD4"), "Anti Virus": ("shield_checkmark", "#0E9393"), "Apple": ("laptop", "#76808A"),
    "Backup": ("archive", "#A63D3D"), "Build Server": ("wrench", "#1F7A34"), "Console": ("prompt", "#4A5568"),
    "Database": ("database", "#9A8118"), "Domain Controller": ("organization", "#5C8A2E"), "ESX": ("stack", "#17645F"),
    "Fax": ("fax", "#666B73"), "File Server": ("folder", "#6680AE"), "Finance": ("money", "#A0628C"),
    "Firewall": ("fire", "#E4570B"), "Infrastructure": ("server", "#9B8E00"), "Linux": ("code", "#B86E00"),
    "Log": ("document_text", "#2F7D68"), "Mail Server": ("mail", "#5F6B7C"), "PowerShell": ("flash", "#2D6CC0"),
    "Production": ("rocket", "#CC2E4B"), "PuTTY": ("keyboard", "#7759B8"), "RaspberryPi": ("developer_board", "#B0224F"),
    "Remote Desktop": ("desktop_arrow_right", "#5146A0"), "Router": ("router", "#4F8068"), "SSH": ("key", "#5A9418"),
    "SharePoint": ("share_android", "#CC421C"), "Staging": ("clipboard_task", "#C030CE"), "Switch": ("arrow_swap", "#7C8649"),
    "Tel": ("call", "#7A7A7A"), "Telnet": ("plug_connected", "#2A78AB"), "Terminal Server": ("people", "#2B40D4"),
    "Test Server": ("beaker", "#1E5E22"), "Virtual Machine": ("cube", "#D26C0A"), "WSL": ("window_multiple", "#A35F2A"),
    "Web Server": ("globe", "#0D9E60"), "WiFi": ("wifi_1", "#6C2FD0"), "Windows": ("window_apps", "#1B82C9"),
    "Workstation": ("desktop", "#424B59"), "mRemote": ("connector", "#5E8508"),
}

# The windows of the connectors for password managers: icon file and form
CONNECTORS = {"CPS/CPS.ico CPS/CPSConnectionForm.resx": ("password", "#C2620A"),
              "DSS/DSS.ico DSS/SSConnectionForm.resx": ("lock_shield", "#2A7F62")}

# Pictures inside of forms: resource file, name, size, glyph
FORMS = {
    ("UI/Window/ConnectionWindow.resx", "cmenTabReconnect.Image", 16): ("arrow_clockwise", GREEN),
    ("UI/Window/ConnectionWindow.resx", "cmenTabExternalApps.Image", 16): ("console", GREY),
    ("UI/Window/UltraVNCWindow.resx", "btnDisconnect.Image", 16): ("plug_disconnected", RED),
    ("UI/Forms/OptionsPages/SqlServerPage.resx", "picboxLogo.Image", 48): ("database", BLUE),
}

SIZES = (16, 20, 24, 32, 48)


def glyph(name, size):
    """The drawing made for the size, or the next larger one, or the largest."""
    own = f"branding/icons/own/{name}.svg"
    if os.path.exists(own):
        path = own
    else:
        drawn = sorted((int(re.search(r"_(\d+)_filled", file)[1]), file) for file in glob.glob(f"branding/icons/fluent/{name}_*_filled.svg")
                       if re.fullmatch(re.escape(name) + r"_\d+_filled\.svg", os.path.basename(file)))
        if not drawn:
            raise SystemExit(f"There is no glyph {name}")
        path = next((file for width, file in drawn if width >= size), drawn[-1][1])
    with open(path, encoding="utf-8") as file:
        source = file.read()
    width = float(re.search(r'viewBox="0 0 (\S+)', source)[1])
    return width, re.search(r"<svg[^>]*>(.*)</svg>", source, re.S)[1]


def plain(name, color, size=16):
    width, body = glyph(name, size)
    return svg(size, size, f'<g fill="{color}" transform="scale({size / width})">{body}</g>')


def badge(name, color, size):
    """A white glyph on a rounded square: readable on any background, and the color helps to tell the connections apart."""
    width, body = glyph(name, size)
    inner = size * 14 / 16
    margin = (size - inner) / 2
    return svg(size, size, f'<rect width="{size}" height="{size}" rx="{size * 3 / 16}" fill="{color}"/>'
                           f'<g fill="#FFFFFF" transform="translate({margin} {margin}) scale({inner / width})">{body}</g>')


def spinner(frames=8, size=16):
    """GIF knows no partly transparent pixels, so the dots are drawn without smoothing."""
    images = []
    for step in range(frames):
        dots = ""
        for dot in range(frames):
            age = (step - dot) % frames
            shade = ("#1B5FA8", "#2E86DE", "#5EA0E4", "#8DBCEC")[min(age, 3)]
            dots += f'<rect x="6.5" y="0.5" width="3" height="3" fill="{shade}" transform="rotate({dot * 360 / frames} 8 8)"/>'
        image = Image.open(io.BytesIO(png(svg(size, size, dots)))).convert("RGBA")
        solid = image.getchannel("A").point(lambda alpha: 255 if alpha >= 128 else 0)
        colors = Image.composite(image.convert("RGB"), Image.new("RGB", image.size, "#FF00FF"), solid).quantize(16, dither=Image.Dither.NONE)
        colors.info["transparency"] = colors.getpixel((8, 8))
        images.append(colors)
    data = io.BytesIO()
    images[0].save(data, "GIF", save_all=True, append_images=images[1:], duration=100, loop=0, disposal=2, optimize=False)
    return data.getvalue()


def import_glyphs(folder):
    """Toolbars show 16 pixels only. The icons of connections grow with the scaling of the screen."""
    for old in glob.glob("branding/icons/fluent/*.svg"):
        os.remove(old)
    for table, sizes in ((RESOURCES, SIZES[:1]), (CONNECTIONS, SIZES), (CONNECTORS, SIZES), (FORMS, SIZES)):
        for name, _ in table.values():
            files = [f"{folder}/{name}_{size}_filled.svg" for size in SIZES]
            for file in [file for file in files if os.path.exists(file)][:len(sizes)]:
                shutil.copy(file, "branding/icons/fluent")


if __name__ == "__main__":
    if sys.argv[1:2] == ["--import"]:
        import_glyphs(sys.argv[2])
    for name, (shape, color) in RESOURCES.items():
        write(f"HuherkoRemote/Resources/{name}.png", png(plain(shape, color)))
    for name, (shape, color) in CONNECTIONS.items():
        write(f"HuherkoRemote/Icons/{name}.ico", ico(lambda size: badge(shape, color, size), SIZES))
    for paths, (shape, color) in CONNECTORS.items():
        icon, form = (f"ExternalConnectors/{path}" for path in paths.split())
        write(icon, ico(lambda size: badge(shape, color, size), SIZES))
        embed(form, "$this.Icon", ico(lambda size: badge(shape, color, size), SIZES))
    for (form, name, size), (shape, color) in FORMS.items():
        embed(f"HuherkoRemote/{form}", name, png(plain(shape, color, size)))
    write("HuherkoRemote/Resources/Loading_Spinner.gif", spinner())
