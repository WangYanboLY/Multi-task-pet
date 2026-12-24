"""Draws the app icon, the cream cat from the pixel theme on a purple tile, as an .ico file."""

import json
import struct
import sys

COLUMNS, ROWS = 32, 23


def picture(blocks, size):
    """Rows of (red, green, blue, alpha), with the cat as large as whole pixels allow."""
    clear, tile, ink = (0, 0, 0, 0), (0xC8, 0xB3, 0xF7, 255), (0x1C, 0x1B, 0x17, 255)
    step = max(1, size // 32)
    rows = []
    for y in range(size):
        row = []
        for x in range(size):
            corner = min(x, size - 1 - x) // step + min(y, size - 1 - y) // step
            edge = min(x, y, size - 1 - x, size - 1 - y) // step
            row.append(clear if corner < 3 else ink if edge < 1 or corner < 5 else tile)
        rows.append(row)
    cell = max(1, (size - 4 * step) // COLUMNS)
    left, top = (size - COLUMNS * cell) // 2, (size - ROWS * cell) // 2
    for row, start, end, color in blocks:
        paint = tuple(int(color[index:index + 2], 16) for index in (1, 3, 5)) + (255,)
        for y in range(top + int(row) * cell, top + (int(row) + 1) * cell):
            for x in range(left + int(start) * cell, left + int(end) * cell):
                rows[y][x] = paint
    return rows


def shrunk(rows, size):
    """Averages a larger picture down, for sizes where whole pixels would leave the cat too small."""
    ratio = len(rows) // size
    result = []
    for y in range(size):
        row = []
        for x in range(size):
            cells = [rows[y * ratio + j][x * ratio + i] for j in range(ratio) for i in range(ratio)]
            alpha = sum(cell[3] for cell in cells)
            row.append(tuple(sum(cell[k] * cell[3] for cell in cells) // alpha if alpha else 0 for k in range(3)) +
                       (alpha // len(cells),))
        result.append(row)
    return result


def bitmap(rows):
    size = len(rows)
    header = struct.pack("<IiiHHIIiiII", 40, size, size * 2, 1, 32, 0, 0, 0, 0, 0, 0)
    colors = b"".join(bytes((b, g, r, a)) for row in reversed(rows) for r, g, b, a in row)
    mask = bytes(((size + 31) // 32) * 4 * size)
    return header + colors + mask


def main():
    with open(sys.argv[1], encoding="utf-8") as source:
        cat = json.load(source)["themes"][0]["pets"][0]["awake"]
    large = {size: picture(cat, size) for size in (256, 192, 128)}
    images = {size: bitmap(large[size] if size in large else shrunk(large[256 if 256 % size == 0 else 192], size))
              for size in (16, 24, 32, 48, 64, 128, 256)}
    offset = 6 + 16 * len(images)
    with open(sys.argv[2], "wb") as output:
        output.write(struct.pack("<HHH", 0, 1, len(images)))
        for size, data in images.items():
            output.write(struct.pack("<BBBBHHII", size % 256, size % 256, 0, 0, 1, 32, len(data), offset))
            offset += len(data)
        for data in images.values():
            output.write(data)


if __name__ == "__main__":
    main()
