"""Draws the app icon as an .ico file, from the same pixel cat as native/GenerateIcon.swift.

Usage: make_icon.py <repository folder> <output.ico>
"""

from pathlib import Path
import re
import struct
import sys

# Corner radius of the tile, as a share of its width.
ROUNDNESS = 218 / 1024
# Only the face stays clear in the smaller sizes. 24 is averaged down from 48.
DRAWINGS = {16: "face", 32: "body", 48: "face", 64: "body", 128: "body", 256: "body"}


def main():
    source = (Path(sys.argv[1]) / "native" / "GenerateIcon.swift").read_text(encoding="utf-8")
    drawings = {name: (rows.split("\n"), int(grid), int(left), int(top)) for name, rows, grid, left, top in re.findall(
        r'let (\w+) = Drawing\(rows: """\n(.*?)\n"""\.components\(separatedBy: "\\n"\), grid: (\d+), left: (\d+), top: (\d+)\)', source, re.S)}
    tile, shadow = re.search(r'"main": Backdrop\(color: 0x(\w{6}), shadow: 0x(\w{6})\)', source).groups()
    colors = dict(re.findall(r'"(.)": 0x(\w{6})', source[source.index("let colors"):]), s=shadow)
    images = {size: picture(drawings[name], tile, colors, size) for size, name in DRAWINGS.items()}
    images[24] = halved(images[48])
    write(Path(sys.argv[2]), images)


def color(hexadecimal):
    return tuple(int(hexadecimal[index:index + 2], 16) for index in (0, 2, 4))


def picture(drawing, tile, colors, size):
    """Rows of (red, green, blue, alpha)."""
    art, grid, left, top = drawing
    pixel = size // grid
    rows = [[color(tile) + (coverage(x, y, size),) for x in range(size)] for y in range(size)]
    for y, line in enumerate(art):
        for x, cell in enumerate(line):
            if cell in colors:
                for row in rows[(top + y) * pixel:(top + y + 1) * pixel]:
                    row[(left + x) * pixel:(left + x + 1) * pixel] = [color(colors[cell]) + (255,)] * pixel
    return rows


def coverage(x, y, size):
    """How much of a pixel lies inside the rounded tile, from 0 to 255."""
    radius = size * ROUNDNESS
    inside = 0
    for dx in (0.125, 0.375, 0.625, 0.875):
        for dy in (0.125, 0.375, 0.625, 0.875):
            across = max(radius - x - dx, x + dx - size + radius, 0)
            down = max(radius - y - dy, y + dy - size + radius, 0)
            inside += across * across + down * down <= radius * radius
    return inside * 255 // 16


def halved(rows):
    def average(cells):
        alpha = sum(cell[3] for cell in cells)
        return tuple(sum(cell[k] * cell[3] for cell in cells) // max(alpha, 1) for k in range(3)) + (alpha // 4,)
    return [[average((rows[y][x], rows[y][x + 1], rows[y + 1][x], rows[y + 1][x + 1])) for x in range(0, len(rows), 2)]
            for y in range(0, len(rows), 2)]


def write(path, images):
    entries, blobs, offset = b"", b"", 6 + 16 * len(images)
    for size, rows in sorted(images.items()):
        header = struct.pack("<IiiHHIIiiII", 40, size, size * 2, 1, 32, 0, 0, 0, 0, 0, 0)
        pixels = b"".join(bytes((blue, green, red, alpha)) for row in reversed(rows) for red, green, blue, alpha in row)
        blob = header + pixels + bytes((size + 31) // 32 * 4 * size)
        entries += struct.pack("<BBBBHHII", size % 256, size % 256, 0, 0, 1, 32, len(blob), offset + len(blobs))
        blobs += blob
    path.write_bytes(struct.pack("<HHH", 0, 1, len(images)) + entries + blobs)


if __name__ == "__main__":
    main()
