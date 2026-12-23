"""Rebuilds Assets/GameIcons (minimap.png + minimap.txt) from the installed game. Run it after a patch that adds map icons.

    npm install --no-save pathofexile-dat     (once, in this folder)
    python regenerate.py ["C:/.../Path of Exile 2"]

The game keeps every map icon in one sheet, 14 columns of 64 px, in the row order of MinimapIcons.dat; the row id is the
name Poe2Live.ReadMinimapIconId reads from memory. The loot-filter shapes are left out (nothing here uses them).
"""
import struct, subprocess, sys, tempfile
from pathlib import Path
from PIL import Image

HERE = Path(__file__).resolve().parent
OUT = HERE.parents[1] / "src/POE2Radar.Overlay/Assets/GameIcons"
GAME = sys.argv[1] if len(sys.argv) > 1 else "C:/Program Files (x86)/Steam/steamapps/common/Path of Exile 2"
CELL, GAME_COLS, COLS = 64, 14, 32

with tempfile.TemporaryDirectory() as tmp:
    subprocess.run(["node", HERE / "read-game-files.mjs", GAME, tmp, "Data/Balance/MinimapIcons.datc64", "Art/2DArt/Minimap/Player.dds"], check=True, cwd=HERE)
    dat = (Path(tmp) / "MinimapIcons.datc64").read_bytes()
    with Image.open(Path(tmp) / "Player.dds") as dds:
        sheet = dds.convert("RGBA")

rows = struct.unpack_from("<I", dat)[0]
data = dat.index(b"\xbb" * 8, 4)          # fixed rows, then the marker, then the strings
size = (data - 4) // rows

def text(offset):
    start = end = data + offset
    while dat[end:end + 2] != b"\0\0":
        end += 2
    return dat[start:end].decode("utf-16le")

names = [text(struct.unpack_from("<Q", dat, 4 + i * size)[0]) for i in range(rows)]
assert "Waypoint" in names and rows <= sheet.width // CELL * (sheet.height // CELL), "the table or the sheet changed shape"
keep = [(i, n) for i, n in enumerate(names) if not n.startswith("LootFilter")]
out = Image.new("RGBA", (COLS * CELL, -(-len(keep) // COLS) * CELL))
for k, (i, _) in enumerate(keep):
    x, y = i % GAME_COLS * CELL, i // GAME_COLS * CELL
    out.paste(sheet.crop((x, y, x + CELL, y + CELL)), (k % COLS * CELL, k // COLS * CELL))
OUT.mkdir(parents=True, exist_ok=True)
out.save(OUT / "minimap.png", optimize=True)
(OUT / "minimap.txt").write_text("\n".join(n for _, n in keep) + "\n", encoding="utf-8", newline="\n")
print(f"{len(keep)} icons, {out.width}x{out.height}, {(OUT / 'minimap.png').stat().st_size / 1e6:.1f} MB")
