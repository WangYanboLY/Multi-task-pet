"""Reads the pixel theme out of the Mac app's source, so both apps always show the same pets.

Usage: pixels.py <repository folder> <output.json>
The other themes are pictures in skins/, which both apps read directly.
"""

import json
from pathlib import Path
import re
import sys

COLUMNS, ROWS = 32, 23
INK = "#1C1B17"

PET = re.compile(r'PetSkin\("(?P<id>\w+)", "(?P<name>[^"]+)", \[(?P<colors>[^\]]*)\](?P<options>[^\n]*?)"""\n(?P<art>.*?)\n(?P<indent> *)"""\)', re.S)


def main():
    native = Path(sys.argv[1]) / "native"
    skins = (native / "PetSkins.swift").read_text(encoding="utf-8")
    theme = (native / "PanelTheme.swift").read_text(encoding="utf-8")
    pets = [pet(match) for match in PET.finditer(skins)]
    if len(pets) != skins.count("PetSkin(\""):
        sys.exit("PetSkins.swift has a pet this script cannot read")
    identifier, name, colors = re.search(r'id: "(\w+)", name: "([^"]+)", style: \.pixel,\s*colors: Colors\((.*?)\),\s*pets:', theme, re.S).groups()
    colors = {key: "#" + value for key, value in re.findall(r"(\w+): Color\(hex: 0x(\w{6})\)", colors)}
    result = {"themes": [{"id": identifier, "name": name, "shape": "pixel", "colors": colors, "pets": pets}]}
    Path(sys.argv[2]).write_text(json.dumps(result, ensure_ascii=False), encoding="utf-8")


def pet(match):
    colors = {key: "#" + value for key, value in re.findall(r'"(\w)": 0x(\w{6})', match["colors"])}
    colors["#"] = INK
    indent = len(match["indent"])
    art = [line[indent:].ljust(COLUMNS) for line in match["art"].split("\n")]
    art += [" " * COLUMNS] * (ROWS - len(art))
    options = match["options"]
    bend = re.search(r"bend: (\d+)", options)
    return {"id": match["id"], "name": match["name"], "awake": blocks(art, colors),
            "asleep": blocks(art if "eyes: nil" in options else close(art, options), colors),
            "bend": int(bend.group(1)) if bend else 20}


def close(art, options):
    """The same pet with its eyes shut. The right eye mirrors the left one."""
    def option(name, default):
        found = re.search(r"\b" + name + r': "?([^",)]+)', options)
        return found.group(1) if found else default
    column, row, width, height = (int(option(*pair)) for pair in (("column", 8), ("row", 9), ("width", 2), ("height", 4)))
    right = int(option("right", 28 - column - width))
    rows = [list(line) for line in art]
    for start, is_left in ((column, True), (right, False)):
        end = start + width
        for y in range(row, row + height):
            beside = [art[y][start - 1], art[y][end]]
            fill = option("fill", None) or next((cell for cell in (beside if is_left else reversed(beside)) if cell != "#"), "#")
            rows[y][start:end] = [option("lid", "#") if y == row + height - 1 else fill] * width
    return ["".join(line) for line in rows]


def blocks(art, colors):
    """Neighboring pixels of one color, as row, first column, end column and color."""
    return [[str(y), str(run.start()), str(run.end()), colors[run.group(1)]]
            for y, line in enumerate(art) for run in re.finditer(r"(.)\1*", line) if run.group(1) in colors]


if __name__ == "__main__":
    main()
