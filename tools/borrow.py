"""Fetches what this game borrows (never the other way round): Baltic Drive's art and shaders into game/, and one fixed
version of Tecton's building generator into lib/Tecton.

The C# isn't copied: game/Mist.csproj compiles it straight from ../BalticDrive. Godot can only load art from inside the
project, so that has to be copied. The copies are not in git; run this again after Baltic Drive's art changes:

    python tools/borrow.py
"""
import hashlib
import io
import json
import os
import shutil
import subprocess
import tarfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SOURCE, TARGET = ROOT.parent / "BalticDrive", ROOT / "game"
# Tecton makes the buildings and their insides. It keeps changing, so the game uses exactly this version of it and moves on
# only when we choose: change the line, run this, run the tests, look at the pictures.
TECTON = Path(os.environ.get("TECTON", "D:/Sage/Tecton"))
TECTON_VERSION = "5d7b283"

# Mistakes found in that version and mended in our copy only, until Tecton has mended them itself (docs/FOR_TECTON.md). When a
# newer version no longer has the old text, this stops and says so: take the fix out then.
# Each: (file, the text as Tecton has it, the text mended). None now: the first one is in Tecton since 5d7b283.
TECTON_FIXES = []

def fetch_tecton():
    target, stamp = ROOT / "lib/Tecton", ROOT / "lib/Tecton/version.txt"
    version = TECTON_VERSION + " " + hashlib.sha1(repr(TECTON_FIXES).encode()).hexdigest()[:8]
    if stamp.exists() and stamp.read_text() == version:
        return
    packed = subprocess.run(["git", "-C", str(TECTON), "archive", TECTON_VERSION, "BadBuilding/src/BadBuilding.Core"], check=True, capture_output=True).stdout
    if target.exists():
        shutil.rmtree(target)
    with tarfile.open(fileobj=io.BytesIO(packed)) as t:
        t.extractall(target, filter="data")
    for file, old, new in TECTON_FIXES:
        text = (target / file).read_text(encoding="utf-8")
        if text.count(old) != 1:
            raise SystemExit(f"Tecton {TECTON_VERSION}: {file} has changed where we mend it. Look whether the fix is still needed.")
        (target / file).write_text(text.replace(old, new), encoding="utf-8", newline="\n")
    stamp.write_text(version)
    print(f"Tecton {TECTON_VERSION} fetched")

fetch_tecton()

FOLDERS = ["Shaders", "Assets/Trees", "Assets/Ground", "Assets/People", "Assets/Vegetation", "Assets/UI"]
FILES = ["GameData/regions.json", "GameData/recipes.json", "GameData/lang/en.json", "GameData/lang/pl.json"]

# Our own additions to the copies. Leaves between the camera and the player are thinned to a veil (buildings are left whole:
# the player turns the camera). And what fades with distance is measured from where the player is, not from our camera,
# which stands 110 m back.
CUT = """
global uniform vec4 cut_focus;   // the player (scene metres); w = how wide leaves open round them (1 outside, more indoors)
global uniform vec4 cut_view;    // the way the camera looks
"""
CUT_LEAVES = """
	if (!IN_SHADOW_PASS && cut_focus.w > 0.5) {
		vec3 cut_p = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz - cut_focus.xyz - vec3(0.0, 1.0, 0.0);
		float cut_side = dot(cut_p, cut_view.xyz);
		if (cut_side < -0.6) {
			float cut_open = 1.0 - smoothstep(3.0 * cut_focus.w, 5.5 * cut_focus.w, length(cut_p - cut_view.xyz * cut_side));
			ivec2 cut_px = ivec2(FRAGCOORD.xy) & ivec2(1);
			if (cut_open * 0.9 > float(cut_px.x * 2 + (cut_px.x ^ cut_px.y)) * 0.25) discard;
		}
	}"""
# The facade of the building the player is in: cut off above the storey they're on, and opened (or low) where its walls stand
# between the camera and them. The same rules as Game/Air/room.gdshader; shadows stay whole.
HOUSE = """
uniform sampler2D inside_mask : filter_linear, repeat_disable;
uniform vec4 inside_frame = vec4(0.0);      // the mask's corner (scene metres) and one over its size; zero: not inside
global uniform vec4 cut_room;
"""
HOUSE_CUT = """
	vec3 in_p = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
	vec2 in_uv = (in_p.xz - inside_frame.xy) * inside_frame.zw;
	bool in_me = inside_frame.z > 0.0 && in_uv == clamp(in_uv, 0.0, 1.0) && texture(inside_mask, in_uv).r > 0.5;
	if (!FRONT_FACING && (!in_me || abs(COLOR.a - 0.5) < 0.02)) discard;
	// shop doors are glass and garage doors steel: open ones leave a gap as wide as a door
	if (abs(COLOR.a - 0.5) < 0.02 || abs(COLOR.a - 0.72) < 0.02 || abs(COLOR.a - 0.6) < 0.02) {
		vec4 in_doors[4] = vec4[4](open_door0, open_door1, open_door2, open_door3);
		for (int i = 0; i < 4; i++)
			if (in_doors[i].w > 0.0 && distance(in_p.xz, in_doors[i].xz) < 0.75 && abs(in_p.y - in_doors[i].y) < 1.1) discard;
	}
	if (in_me && !IN_SHADOW_PASS) {
		if (in_p.y > cut_room.x) discard;
		float in_above = in_p.y - cut_room.y;
		vec3 in_to = in_p - cut_focus.xyz - vec3(0.0, 1.0, 0.0);
		if (cut_room.z > 0.5) {
			if (in_above > 1.1 && dot(in_to.xz, normalize(cut_view.xz)) < 0.6) discard;
		} else if (in_above > 0.8) {
			float in_side = dot(in_to, cut_view.xyz);
			float in_open = in_side < -0.3 ? 1.0 - smoothstep(1.7, 3.0, length(in_to - cut_view.xyz * in_side)) : 0.0;
			ivec2 in_px = ivec2(FRAGCOORD.xy) & ivec2(1);
			if (in_open * 0.95 > float(in_px.x * 2 + (in_px.x ^ in_px.y)) * 0.25) discard;
		}
	}"""
HOUSE_EDGE = """
	if (!FRONT_FACING) { ALBEDO = vec3(0.0); SPECULAR = 0.0; ROUGHNESS = 1.0; EMISSION = vec3(0.0085, 0.0095, 0.0100); }
"""
DISTANCE = "float dist = length(VERTEX);"
PATCHES = {"Shaders/Trees/Canopy.gdshader": "leaves", "Shaders/Trees/TreeBark.gdshader": "leaves", "Shaders/Grass.gdshader": "grass",
           "Shaders/building.gdshader": "house", "Shaders/barrier.gdshader": "distance", "Shaders/map_road.gdshader": "distance",
           "Shaders/terrain.gdshader": "distance", "Shaders/Water/Water.gdshader": "distance"}

def patch(text, kind):
    if kind == "house":
        assert "cull_back" in text
        text = text.replace("cull_back", "cull_disabled").replace("void fragment() {", CUT + HOUSE + "void fragment() {" + HOUSE_CUT, 1)
        end = text.rindex("}")
        text = text[:end] + HOUSE_EDGE + text[end:]
    if kind in ("distance", "house"):
        assert DISTANCE in text
        return text.replace(DISTANCE, "float dist = max(1.0, length(VERTEX) - 95.0);")
    if kind == "grass":
        line = "float d = distance(origin, CAMERA_POSITION_WORLD);"
        assert line in text
        return text.replace(line, "float d = distance(origin, cut_focus.xyz);").replace("void vertex() {", CUT + "void vertex() {", 1)
    head, body = text.split("void fragment() {", 1)
    return head + CUT + "void fragment() {" + CUT_LEAVES + body

def newer(src, dst):
    return not dst.exists() or src.stat().st_size != dst.stat().st_size or src.stat().st_mtime > dst.stat().st_mtime

copied = 0
for src in [p for f in FOLDERS for p in (SOURCE / f).rglob("*") if p.is_file()] + [SOURCE / f for f in FILES]:
    dst = TARGET / src.relative_to(SOURCE)
    if src.suffix == ".import" and dst.exists():      # Godot 4.8 rewrites these for itself
        continue
    name = src.relative_to(SOURCE).as_posix()
    if name in PATCHES:
        dst.parent.mkdir(parents=True, exist_ok=True)
        dst.write_text(patch(src.read_text(encoding="utf-8"), PATCHES[name]), encoding="utf-8", newline="\n")
    elif newer(src, dst):
        dst.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(src, dst)
        copied += 1
# our own things beside Baltic Drive's, and a picture for each
things = json.loads((SOURCE / "GameData/items.json").read_text(encoding="utf-8"))
ours = json.loads((TARGET / "Data/items.json").read_text(encoding="utf-8"))
things["items"] += ours["items"]
(TARGET / "GameData/items.json").write_text(json.dumps(things, ensure_ascii=False, indent=1), encoding="utf-8", newline="\n")
pictures = TARGET / "Assets/UI/icons/items"
for thing in ours["items"]:
    if not (pictures / f"{thing['id']}.png").exists():
        (pictures / f"{thing['id']}.png").write_bytes((pictures / f"{ours['picture']}.png").read_bytes())
# what is found where: Baltic Drive's lists with ours laid over them
loot = json.loads((SOURCE / "GameData/loot.json").read_text(encoding="utf-8"))
loot["containers"].update(json.loads((TARGET / "Data/loot.json").read_text(encoding="utf-8"))["containers"])
(TARGET / "GameData/loot.json").write_text(json.dumps(loot, ensure_ascii=False, indent=1), encoding="utf-8", newline="\n")
print(f"{copied} files copied")
