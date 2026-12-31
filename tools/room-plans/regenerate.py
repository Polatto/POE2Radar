"""Rebuilds src/POE2Radar.Core/Game/room_plans.json.gz from the installed game: the plan of every campaign room that holds an objective.
    python tools/room-plans/regenerate.py <cache folder>          (needs tools/game-icons/node_modules, see tools/game-icons/regenerate.py)
Run after a patch that adds or changes campaign areas, with an EMPTY cache folder: about 2 minutes, one process per act.

A room (.arm) says, per tile, which edges (.et) and which tag the tile there must have; a tile (.tdt) carries its own edges and tag. Same set = same
"kind", so a room is recognised in a loaded map by its kinds alone (RoomPlans.cs), turned or mirrored. The point is the object that owns the map icon,
the name is the game's own title card when the room has one, and the reward comes from the quest flag the game sets once it is done."""
import collections,gzip,json,re,struct,subprocess,sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
HERE=Path(__file__).resolve().parent; ROOT=HERE.parent.parent; BUNDLES=HERE.parent/"game-icons/node_modules/pathofexile-dat/dist/bundles.js"; ACTS="123456"
OUT=ROOT/"src/POE2Radar.Core/Game/room_plans.json.gz"; SKIP=r"/rooms/(fills?|fillers?|\d+x\d+[^/]*|rails[^/]*|corridors?|paths?|walls?|edges?|cavern)/|\.rs$"
# Rooms without a title card: what the icon shows, in plain words. Empty = left out: the cellars are the inside, off the walkable map; the table marks the ladders.
NAMES={"HuntingGroundsSecret":"Ritual Site","FarmlandsSecret":"Crop Circle","MudBurrowsEggLandmark":"Devourer Eggs","GraveyardSecret":"Sarcophagus","MausoleumSecret":"Secret Room","TombWraithLandmark":"Embattled Trove",
"G2_10_1FaridunWarCache":"Faridun War Cache","LowerTempleDistrictBeetleAmbush":"Beetle Ambush","KethSanctumOfferingEncounter":"Elemental Offering","MastodonBadlandsEffigyLandmark":"Fossilised Memorial","G2_7TitanSword":"Titan's Sword",
"G2_8ForgottenHollow":"Forgotten Hollow","MournersPathVaseLandmark":"Shifting Vases","SandsweptMarshCorpseSecret":"Marsh Corpse","UtzaalUltimatumKeyLandmark":"Hidden Key","UtzaalGoldenIdolLandmark":"Golden Idol","SnakePitLandmark":"Snake Pit Chest",
"UpperMachinariumTreasureRoomLandmark":"Treasure Vault","DrownedCrawlerAmbush":"Drowned Ambush","G4_11_1b_MedicineWoman":"Medicine Woman","G4_11_2_PaHoldout":"Holdout","IsleOfKinDelveRoomLandmark":"Delve Site","Act4TreasureMap_BoatAshore":"Treasure Map Piece",
"Act4TreasureMap_Petrified":"Treasure Map Piece","Act4TreasureMap_Cave":"Treasure Map Piece","Act4TreasureMapRoomLandmark":"Treasure Map Piece","IsleOfKinRhoaPenLandmarkRare":"Rhoa Pen","IsleOfKinSulphiteSpireLandmark":"Sulphite Spire","VolcanicWarrensRattlecageLandmark":"Rattlecage",
"G4_2_1TidalArena":"Boss - Tidal Arena","G4_2_1_BoatLandmark":"Shipwreck","G4_3_1_Crab":"Crab Cave","G4_3_2BeckoningClam":"Beckoning Clam","G4_3_2SirenEggs":"Siren Eggs","G4_4_1TrialKaom":"Trial of Kaom","G4_4_1TrialMaata":"Trial of Maata","G4_4_1TrialRakiata":"Trial of Rakiata",
"G4_4_2Boss":"Navali","G4_4_2_Yama":"Boss - Yama","G4_4_2_Encounter_ValakoTribe":"Valako Tribe","G4_4_2_Encounter_TasalioTribe":"Tasalio Tribe","G4_4_2_Encounter_NgamahuTribe":"Ngamahu Tribe","G4_5_1Armoury":"Armoury","G4_5_1_Cells":"Prison Cells","G4_5_2GoddessOfJusticeLandmark":"Goddess of Justice",
"G4_7_ImpaledKarui":"Impaled Karui","G5_1_Cannoneer":"Cannoneer","G5_1_FaustusBoat":"Faustus' Boat","G5_10_RareArcher":"Sniper","G5_10_Gate":"Estate Gate","G5_10_WineCellar":"Wine Cellar","G5_11_Bedroom":"Bedroom","G5_11_MapDevice":"Map Device Room","G5_12_SpiderAmbush":"Spider Ambush",
"G5_12_SmugglersStash":"Smugglers' Stash","G5_12_Prisoner":"Prisoner","G5_12_VaseMonster":"Vase Storage","G5_13_Headmaster":"Headmaster","G5_13_OrianaOffice":"Oriana's Office","G5_13_Library":"Library","G5_14_Assassin":"Assassin","G5_14_Reliquary":"Reliquary","G5_16_Chest1":"Chest","G5_16_Chest2":"Chest","G5_16_Chest3":"Chest",
"G5_2_Nun":"Nun","G5_2_CagesAmbush":"Cages","G5_2_Cellar1":"","G5_2_Cellar2":"","G5_2_Cellar3":"","G5_3_1_RafesSupplies":"Rafe's Supplies","G5_3_1_CockroachMan":"Cockroach Man","G5_3_1_StolenArt":"Stolen Art","G5_3_1_Waterwheel":"Waterwheel","G5_5_Sculptor":"Sculptor","G5_6_RareBeasts":"Rare Beasts",
"G5_7_StatuePuzzle":"Statue Puzzle","G5_7_Innocence":"Temple of Innocence","G5_8_1_Groundskeeper":"Groundskeeper","G5_8_1_SkeletonAmbush":"Skeleton Ambush","G5_8_2_Parasite":"Parasite Nest","G5_8_2_Sarchophagus":"Sarcophagus","G5_9_ChessBoard":"Chess Board","G5_9_RarePainter":"Painter",
"ClearfellCampsite":"Campsite","G5_3_1_SmugglersStash":"Smugglers' Stash","G5_11_CurrencyDisplay":"Currency Display","G5_11_GemCrafting":"Gem Crafting","TreasureVaultHammer":"","G6_1_OrianaEntrance":"Blocked Entrance","G6_2_Ambush":"Ambush","G6_2_WaterPriestess":"Water Priestess","G6_4_JadeAkoya":"Jade Akoya","LavaChannel":""}
REWARDS=[("ArtificerOrb","Artificer's Orb"),("JewellersOrb","Jeweller's Orb"),("SpiritGem","Spirit Gem"),("SupportGem","Support Gem"),(r"Gem(Acquired|PickedUp)","Gem"),(r"Ring(PickedUp|Acquired)","Ring"),("RareWeapon","Rare weapon"),(r"Rune(Acquired|PickedUp)","Rune"),
("(Sanctum|Ultimatum)Key","Trial key"),("ReforgingHammer","Reforging Hammer"),("Flask","Flasks"),("Currency","Currency"),(r"(Defeated|Killed|RareDead|RareComplete|VampireComplete)$","Rare monster"),(r"(Chest|Looted|Reward|DropTaken|GiftTaken)","Reward")]
# Objects that are an objective without an icon of their own saying so, and what to call them.
EXTRA={"Gates_Switch":"Gate Mechanism","Gates_Switch2":"Gate Mechanism","CassiusTheWounded@0":"Survivor - Cassius the Wounded"}
cache=Path(sys.argv[1]); cache.mkdir(parents=True,exist_ok=True)
def read(name,folders,files,skip=""):
    f=cache/(name+".json")
    if not f.exists():
        q=cache/(name+".request"); q.write_text(json.dumps({"pastas":folders,"arquivos":files,"pula":skip})); r=subprocess.run(["node",str(HERE/"read-rooms.mjs"),str(BUNDLES),str(f),str(q)],capture_output=True,text=True)
        if r.returncode: raise SystemExit(f"{name}: {r.stderr[-800:]}")
    return json.loads(f.read_text(encoding="utf-8"))
words=lambda t: re.findall(r"[A-Za-z0-9_/.\-]{3,}",t.encode("latin1").decode("utf-16le","ignore"))
edges=lambda names: tuple(sorted({n.split("/")[-1].lower() for n in names if n.lower().endswith(".et") and "wildcard" not in n.lower()}))
def mother(t):   # a variant ("Door_01a.tdt") only names the tile it dresses up, after its own model (.tgt) when it has one: the edges and the tag are the mother's
    w=words(t); w=w[1:] if w and w[0].lower().endswith(".tgt") else w; return w[0].lower() if w and w[0].lower().endswith(".tdt") else ""
def tile_kind(t):
    while (m:=mother(t)): t=tiles.get(m,"")
    w=words(t); tag=next((x for x in w if "/" not in x and "." not in x),""); return edges(w),"" if tag.lower().startswith("overlay") else tag   # an overlay replaces a plain tile once the room is built
PIECE=re.compile(r"k (?:-?\d+ ){23}-?\d+|[snf](?: \d+)?")
def plan(t):   # -> width, height, {(x, y): kind}; None when the file is not a plain grid
    ls=t.split("\n"); n=int(ls[1]); names=[x.strip('"') for x in ls[2:2+n]]; k0=next((i for i,l in enumerate(ls) if l.startswith("k ")),None)
    if k0 is None: return None
    W,H=map(int,ls[k0].split()[1:3]); g=[PIECE.findall(l) for l in ls[k0+1:] if re.match(r"[ksnf]( |$)",l)][:H]
    if len(g)<H or any(len(r)!=W for r in g): return None
    tag=lambda i: names[i-1] if 0<i<=n else ""; cells={}
    for y,row in enumerate(g):
        for x,p in enumerate(row):
            v=p.split()
            if v[0]=="k":
                kind=(edges(names[e-1] for e in map(int,v[3:7]) if 0<e<=n),tag(int(v[23])))
                for a in range(int(v[1])):
                    for b in range(int(v[2])): cells[(x+a,y+b)]=kind
            elif v[0]=="f" and len(v)>1: cells[(x,y)]=((),tag(int(v[1])))
    return W,H,cells
def strings(t):
    b=t.encode("latin1"); n=struct.unpack("<I",b[:4])[0]; v=b.find(b"\xbb"*8); size=(v-4)//n
    def s(o):
        e=b.find(b"\0\0",v+o)
        while e>=0 and (e-v-o)%2: e=b.find(b"\0\0",e+1)
        return b[v+o:e].decode("utf-16le","replace")
    return {s(struct.unpack("<Q",b[4+i*size:12+i*size])[0]):s(struct.unpack("<Q",b[12+i*size:20+i*size])[0]) for i in range(n)}
def label(icon,obj,titles,flags,alone):   # alone: the only objective of its room, so the title card is about it
    stem=re.sub("Active$","",icon); boss="BossRoom" in obj or stem.endswith("_Yama"); titles=[t for t in titles if t!="Pact of Blood" or re.search("Vampire|BloodBasin",stem)]
    name=NAMES[stem] if not alone and NAMES.get(stem) else titles[0] if titles else NAMES.get(stem,"Boss" if boss else None)
    if name is None: print("no name for",icon,obj); return ""
    if not name: return ""
    if boss: return name if name.startswith("Boss") else "Boss - "+name
    if name.startswith("Boss"): return name
    reward=next((r for k,r in REWARDS for f in flags if re.search(k,f)),""); return f"{name} ({reward})" if reward else name
with ThreadPoolExecutor(6) as pool:
    rooms=dict(zip(ACTS,pool.map(lambda a: read("rooms"+a,[f"Metadata/Terrain/Gallows/Act{a}"],[],SKIP),ACTS)))
    refs={a:sorted({x+".ot" for t in d.values() for x in re.findall(r'"(Metadata/[^"]*/Objects/[^"]+|Metadata/[^"]*MinimapIcon[^"]*)" \d',t)}|{re.sub(r"/(graphs|rooms)/.*","/tiles.tst",f) for f in d}) for a,d in rooms.items()}
    objs=dict(zip(ACTS,pool.map(lambda a: read("objects"+a,[],refs[a]),ACTS)))
    tdts=sorted({p for d in objs.values() for f,t in d.items() if f.endswith(".tst") for p in re.findall(r'"([^"]+\.tdt)"',t)}|{"Metadata/Terrain/forced_blank.tdt"}); parts=[tdts[i::10] for i in range(10)]
    tiles={k.lower():v for d in pool.map(lambda i: read(f"tiles{i}",[],parts[i]),range(10)) for k,v in d.items()}
    for step in range(4):
        if not (lost:=sorted({m for v in tiles.values() if (m:=mother(v)) and m not in tiles})): break
        tiles.update((k.lower(),v) for k,v in read(f"mothers{step}",[],lost).items())
text={}
for f in ("clientstrings","clientstrings2"): text.update(strings(read(f,[],[f"data/balance/{f}.datc64"])[f"data/balance/{f}.datc64"]))
def shape(cells,W,H):   # what the map shows of a room: the league camp's tile ("missiontile") is laid as a forced blank
    return frozenset((c,(k[0],"forcedblank" if k[1].lower()=="missiontile" else k[1].lower())) for c,k in cells.items() if 0<c[0]<W-1 and 0<c[1]<H-1)
PLAIN=((),""); plans=[]; kinds={PLAIN:0}   # 0 = no edge and no tag. Ground fill is not in any tile list, so the radar takes every tile it does not know for plain
for a in ACTS:
    low={k.lower():v for k,v in objs[a].items()}; camps={shape(p[2],*p[:2]) for f,t in rooms[a].items() if f.endswith(".arm") and "missiontile" in t.lower() and (p:=plan(t))}   # the league camp every area has
    for f,t in sorted(rooms[a].items()):
        if not f.endswith(".arm") or t.count("\n")<4: continue
        found=[]; titles=[]; extra=[]
        for x,y,o in re.findall(r'^(\d+) (\d+) .*"(Metadata/[^"]+)" \d',t,re.M):
            q=low.get(o.lower()+".ot","")
            if o.split("/")[-1] in EXTRA: extra.append((int(x),int(y),EXTRA[o.split("/")[-1]])); continue
            titles+=[text[k] for k in re.findall(r"ShowTitleCard\(\s*(\w+)",q) if text.get(k)]; m=re.search(r'\bicon = "(\w+Active)"',q)
            if m and "QuestChestBase" not in o: found.append((int(x),int(y),o.split("/")[-1],m[1],re.findall(r'quest_flag[a-z_0-9]* = "([^"]+)"',q)))
        if not (found or extra) or not (p:=plan(t)): continue
        W,H,cells=p
        if shape(cells,W,H) in camps: print("same as the league camp, left out:",f); continue   # Ravaged Camp: nothing on the map tells the two apart
        inner={c:k for c,k in cells.items() if 0<c[0]<W-1 and 0<c[1]<H-1}   # the outer ring is shared with the next room
        if sum(1 for k in inner.values() if k!=PLAIN)<12: continue                      # too plain to tell apart
        for x,y,name in [(x,y,label(icon,o,titles,flags,len(found)==1)) for x,y,o,icon,flags in found]+extra:
            if name:
                grid=[[-1]*W for _ in range(H)]
                for (cx,cy),k in inner.items(): grid[cy][cx]=kinds.setdefault(k,len(kinds))
                plans.append({"act":int(a),"room":f.split("/act"+a+"/")[1].replace("/rooms/","/")[:-4],"label":name,"w":W,"x":x,"y":y,"cells":[v for r in grid for v in r]})
by=collections.defaultdict(list)
for p in tdts:
    if p.lower() in tiles and (k:=tile_kind(tiles[p.lower()])) in kinds and k!=PLAIN: by[kinds[k]].append(p[len("Metadata/Terrain/"):].lower())
OUT.write_bytes(gzip.compress(json.dumps({"tiles":[by.get(i,[]) for i in range(len(kinds))],"plans":plans},separators=(",",":")).encode(),9,mtime=0))
print(len(plans),"plans of",len({p['label'] for p in plans}),"objectives,",len(kinds),"kinds,",sum(map(len,by.values())),"tiles,",round(OUT.stat().st_size/1024),"KB")
