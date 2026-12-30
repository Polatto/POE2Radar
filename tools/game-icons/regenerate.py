"""Rebuilds Assets/GameIcons (minimap.* and temple.*) from the installed game. Run it after a patch that adds map or temple icons.

    npm install --no-save pathofexile-dat     (once, in this folder)
    python regenerate.py ["C:/.../Path of Exile 2"]

The game keeps every map icon in one sheet, 14 columns of 64 px, in the row order of MinimapIcons.dat; the row id is the
name Poe2Live.ReadMinimapIconId reads from memory. The loot-filter shapes are left out (nothing here uses them).
After the map icons come the faces of the NPCs, cut from the portraits of the dialogue window ("FaceAsala"); faces.txt says which NPC has which.
temple.* holds the Temple Console's room and medallion art, named after the TempleRoom / TempleMedal it stands for.
"""
import collections, json, re, struct, subprocess, sys, tempfile
from pathlib import Path
from PIL import Image, ImageChops, ImageDraw

HERE = Path(__file__).resolve().parent
OUT = HERE.parents[1] / "src/POE2Radar.Overlay/Assets/GameIcons"
GAME = sys.argv[1] if len(sys.argv) > 1 else "C:/Program Files (x86)/Steam/steamapps/common/Path of Exile 2"
CELL, GAME_COLS, COLS = 64, 14, 32

UI = "Art/Textures/Interface/2D/2DArt/UIImages/InGame/Incursion2/"
TEMPLE = {name: f"{UI}RoomIcons/4K/Icon{art}.dds" for name, art in {
    "Garrison": "Garrison", "Commander": "Commander", "Armoury": "Armoury", "Smithy": "Smithy", "Generator": "Generator", "Spymaster": "ViperSpymaster",
    "LegionBarracks": "ViperLegionBarracks", "TranscendentBarracks": "TranscendentBarracks", "SynthfleshLab": "Synthflesh", "FleshSurgeon": "FleshSurgeon",
    "GolemWorks": "GolemWorks", "AlchemyLab": "AlchemyLab", "Thaumaturge": "Thaumaturge", "CorruptionChamber": "Corruption",
    "SacrificialChamber": "SacrificialChamber", "TreasureVault": "Vault", "Architect": "Architect", "RoyalAccessChamber": "AccessChamber", "Atziri": "Atziri",
    "CurrencyVault": "RewardCurrency", "LineageGemsVault": "RewardGem", "AugmentsVault": "RewardSocketable", "TabletsVault": "RewardTablet",
    "UniquesVault": "RewardUnique", "ExtractionChamber": "RewardExtract", "TerraformingWater": "BiomeWater", "TerraformingMountain": "BiomeMountain",
    "TerraformingGrass": "BiomeGrass", "TerraformingForest": "BiomeForest", "TerraformingSwamp": "BiomeSwamp", "TerraformingDesert": "BiomeDesert"}.items()}
TEMPLE["SacrificeRoom"] = f"{UI}RoomIcons/4K/SacrificeRoom.dds"
TEMPLE |= {name: f"{UI}4K/Medallion{art}.dds" for name, art in {
    "Juatalotli": "PreventDeletionOfRoom", "Hayoxi": "RerollRewardRoom", "Quipolatl": "LevelUpRoom", "Uromoti": "BonusRoom", "Estazunti": "ExtraRewardRoom",
    "Puhuarte": "RerollRemainingRewardRoom", "Zantipi": "RandomWaystoneModifier"}.items()}

# Where the face is not at the top middle of the portrait: (right, down, size), the first two in parts of the usual square.
FACE_AT = {"ironcount": (-0.3, 0, 1), "zarka": (0.12, 0, 1.5), "gwendolyn": (0, 0.32, 1), "cleric": (0.05, 0.05, 1.2), "doryanihelmet": (0, 0.12, 1.45),
    "bloodmage": (0.12, 0.2, 1.15), "bloodpriestess": (0, 0.2, 1.15), "thebitterone": (-0.12, 0.05, 1), "hinekora": (0, 0, 1.2), "shambrin": (0, 0.1, 1)}


class Table:
    """A .datc64: fixed rows, then the marker, then the strings."""
    def __init__(self, file):
        self.d = Path(file).read_bytes()
        self.rows = struct.unpack_from("<I", self.d)[0]
        self.data = self.d.index(b"\xbb" * 8, 4)
        self.size = (self.data - 4) // self.rows

    def number(self, row, column):
        return struct.unpack_from("<Q", self.d, 4 + row * self.size + column)[0]

    def text(self, row, column=0):
        start = end = self.data + self.number(row, column)
        while end < len(self.d) and self.d[end:end + 2] != b"\0\0":
            end += 2
        return self.d[start:end].decode("utf-16le", "replace")


def read(tmp, *files):
    subprocess.run(["node", HERE / "read-game-files.mjs", GAME, tmp, *files], check=True, cwd=HERE)


def face(portrait, name):
    """The head as a round picture. Portraits are busts on a clear ground: the head is at the top, in the middle of what is up there."""
    solid = portrait.getchannel("A").point(lambda a: 255 * (a > 60))
    left, top, right, bottom = solid.getbbox()
    upper = solid.crop((0, top, portrait.width, top + int((bottom - top) * 0.45))).resize((portrait.width, 1), Image.BOX)
    weight = upper.tobytes()
    x = sum(i * w for i, w in enumerate(weight)) / sum(weight)
    right, down, scale = FACE_AT.get(name.lower(), (0, 0, 1))
    side = min(portrait.width, bottom - top) * 0.62
    x, y, w = x + right * side, top + (down - 0.02) * side, side * scale
    head = portrait.crop((int(x - w / 2), int(y), int(x + w / 2), int(y + w))).resize((CELL * 4, CELL * 4), Image.LANCZOS)
    r, g, b, a = head.split()
    r, g, b = (c.point(lambda v: round(255 * (v / 255) ** 0.7)) for c in (r, g, b))      # painted for a big dark window: a little lighter reads better small
    disc = Image.new("L", head.size)
    ImageDraw.Draw(disc).ellipse((2, 2, head.width - 3, head.height - 3), fill=255)
    return Image.merge("RGBA", (r, g, b, ImageChops.multiply(a, disc))).resize((CELL, CELL), Image.LANCZOS)


def person():
    """Head and shoulders, for the NPCs without a portrait. Ivory: gold is what treasure looks like, and a guard should not outshine a quest NPC."""
    n = CELL * 8
    shape, disc = Image.new("L", (n, n)), Image.new("L", (n, n))
    draw = ImageDraw.Draw(shape)
    draw.ellipse((60, 322, 452, 800), fill=255)
    draw.rounded_rectangle((212, 250, 300, 360), 30, fill=255)
    draw.ellipse((166, 92, 346, 312), fill=255)
    ImageDraw.Draw(disc).ellipse((4, 4, n - 5, n - 5), fill=255)
    out = Image.composite(Image.new("RGB", (n, n), (140, 134, 120)), Image.new("RGB", (n, n), (226, 220, 204)), Image.linear_gradient("L").resize((n, n))).convert("RGBA")
    out.putalpha(ImageChops.multiply(shape, disc))
    return out.resize((CELL, CELL), Image.LANCZOS)


faces, face_of = {}, {}
with tempfile.TemporaryDirectory() as tmp:
    read(tmp, "Data/Balance/NPCs.datc64", "Data/Balance/NPCPortraits.datc64")
    npcs, portraits = Table(Path(tmp) / "NPCs.datc64"), Table(Path(tmp) / "NPCPortraits.datc64")
    who = [portraits.text(i).lower() for i in range(portraits.rows)]
    named = [[w.lower() for w in re.findall(r"\w{4,}", npcs.text(i, 8))] for i in range(npcs.rows)]
    # The column that points to the portrait moves with patches: it is the one where the NPC and the portrait have the same name.
    def agree(column):
        rows = ((named[i], npcs.number(i, column)) for i in range(npcs.rows))
        return sum(v < len(who) and any(w in who[v] for w in words) for words, v in rows)
    column = max(range(npcs.size - 7), key=agree)
    assert agree(column) > 300, "NPCs.datc64 changed shape"
    art = {}
    for i in range(npcs.rows):
        if (v := npcs.number(i, column)) < portraits.rows and "wayfarer" not in (file := portraits.text(v, 8)).lower():      # those are stones to read
            name = "Face" + re.sub(r"\W", "", file.split("/")[-1])
            art[name] = file.replace("Art/2DArt/", "Art/Textures/Interface/2D/2DArt/") + ".dds"
            if npcs.text(i).startswith("Metadata/Terrain/") and not any(w in who[v] for w in named[i]):
                continue                                      # an object someone talks over (Asala's map table)
            face_of[npcs.text(i)] = name
    # The table forgets some places of a character (Alva in the Machinarium): same name, same face.
    known = json.loads((HERE.parents[1] / "src/POE2Radar.Core/Game/entity_names.json").read_text(encoding="utf-8-sig"))
    lower, by_name = {p.lower().rstrip("_") for p in face_of}, collections.defaultdict(collections.Counter)
    for path, name in face_of.items():
        if full := known.get(path.lower()):
            by_name[full][name] += 1
    for path, full in known.items():
        if "/npc/" in path and path.rstrip("_") not in lower and full in by_name:
            face_of[path] = by_name[full].most_common(1)[0][0]
    read(tmp, *art.values())
    for name, file in sorted(art.items()):
        with Image.open(Path(tmp) / Path(file).name) as dds:
            faces[name] = face(dds.convert("RGBA"), Path(file).stem)
    faces["FacePerson"] = person()

with tempfile.TemporaryDirectory() as tmp:
    subprocess.run(["node", HERE / "read-game-files.mjs", GAME, tmp, "Data/Balance/MinimapIcons.datc64", "Art/2DArt/Minimap/Player.dds", *TEMPLE.values()], check=True, cwd=HERE)
    dat = (Path(tmp) / "MinimapIcons.datc64").read_bytes()
    with Image.open(Path(tmp) / "Player.dds") as dds:
        sheet = dds.convert("RGBA")
    temple = {}
    for name, file in TEMPLE.items():
        with Image.open(Path(tmp) / Path(file).name) as dds:
            art = dds.convert("RGBA")
        art = art.crop(art.getchannel("A").point(lambda a: 255 * (a > 24)).getbbox())     # the margins differ from one to the other
        art.thumbnail((CELL - 2, CELL - 2), Image.LANCZOS)
        temple[name] = art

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
out = Image.new("RGBA", (COLS * CELL, -(-(len(keep) + len(faces)) // COLS) * CELL))
for k, (i, _) in enumerate(keep):
    x, y = i % GAME_COLS * CELL, i // GAME_COLS * CELL
    out.paste(sheet.crop((x, y, x + CELL, y + CELL)), (k % COLS * CELL, k // COLS * CELL))
for k, art in enumerate(faces.values(), len(keep)):
    out.paste(art, (k % COLS * CELL, k // COLS * CELL))
OUT.mkdir(parents=True, exist_ok=True)
out.save(OUT / "minimap.png", optimize=True)
(OUT / "minimap.txt").write_text("\n".join([n for _, n in keep] + list(faces)) + "\n", encoding="utf-8", newline="\n")
(OUT / "faces.txt").write_text("".join(f"{npc}\t{name}\n" for npc, name in sorted(face_of.items())), encoding="utf-8", newline="\n")
print(f"{len(faces)} faces for {len(face_of)} NPCs")
print(f"{len(keep)} icons, {out.width}x{out.height}, {(OUT / 'minimap.png').stat().st_size / 1e6:.1f} MB")

out = Image.new("RGBA", (COLS * CELL, -(-len(temple) // COLS) * CELL))
for k, art in enumerate(temple.values()):
    out.paste(art, (k % COLS * CELL + (CELL - art.width) // 2, k // COLS * CELL + (CELL - art.height) // 2))
out.save(OUT / "temple.png", optimize=True)
(OUT / "temple.txt").write_text("\n".join(temple) + "\n", encoding="utf-8", newline="\n")
print(f"{len(temple)} temple icons, {(OUT / 'temple.png').stat().st_size / 1e3:.0f} KB")
