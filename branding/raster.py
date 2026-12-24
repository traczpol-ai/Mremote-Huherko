"""Turns SVG into the picture files that Windows needs. Used by generate.py and icons.py."""
import base64
import io
import re
import struct
import subprocess

from PIL import Image


def svg(width, height, body):
    return f'<svg xmlns="http://www.w3.org/2000/svg" width="{width}" height="{height}" viewBox="0 0 {width} {height}">{body}</svg>'


def png(source, width=None):
    command = ["rsvg-convert", "-f", "png"] + (["-w", str(width)] if width else [])
    return subprocess.run(command, input=source.encode(), stdout=subprocess.PIPE, check=True).stdout


def ico(draw, sizes):
    """32-bit frames: bitmaps, which every Windows component reads, and PNG for the largest. draw(size) returns SVG."""
    frames = []
    for size in sizes:
        data = png(draw(size), size)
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


def embed(resx, name, data):
    """Replaces a picture inside a resource file of a form."""
    with open(resx, encoding="utf-8", newline="") as file:
        text = file.read()
    line = "\r\n" if "\r\n" in text else "\n"
    encoded = base64.b64encode(data).decode()
    rows = "".join(f"{line}        " + encoded[i:i + 80] for i in range(0, len(encoded), 80)) + line
    text, count = re.subn(rf'(<data name="{re.escape(name)}"[^>]*>\s*<value>).*?(</value>)', lambda m: m[1] + rows + m[2], text, flags=re.S)
    if count != 1:
        raise SystemExit(f"{resx} has {count} pictures {name} instead of 1")
    with open(resx, "w", encoding="utf-8", newline="") as file:
        file.write(text)
