"""Copies the art and shaders this game borrows from Baltic Drive into game/ (never the other way round).

The C# isn't copied: game/Mist.csproj compiles it straight from ../BalticDrive. Godot can only load art from inside the
project, so that has to be copied. The copies are not in git; run this again after Baltic Drive's art changes:

    python tools/borrow.py
"""
import shutil
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SOURCE, TARGET = ROOT.parent / "BalticDrive", ROOT / "game"
FOLDERS = ["Shaders", "Assets/Trees", "Assets/Ground", "Assets/People", "Assets/Vegetation"]
FILES = ["GameData/regions.json"]

# Our own additions to the copies. Leaves between the camera and the player are thinned to a veil (buildings are left whole:
# the player turns the camera). And what fades with distance is measured from where the player is, not from our camera,
# which stands 110 m back.
CUT = """
global uniform vec4 cut_focus;   // the player (scene metres); w = 1 when on
global uniform vec4 cut_view;    // the way the camera looks
"""
CUT_LEAVES = """
	if (!IN_SHADOW_PASS && cut_focus.w > 0.5) {
		vec3 cut_p = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz - cut_focus.xyz - vec3(0.0, 1.0, 0.0);
		float cut_side = dot(cut_p, cut_view.xyz);
		if (cut_side < -0.6) {
			float cut_open = 1.0 - smoothstep(3.0, 5.5, length(cut_p - cut_view.xyz * cut_side));
			ivec2 cut_px = ivec2(FRAGCOORD.xy) & ivec2(1);
			if (cut_open * 0.9 > float(cut_px.x * 2 + (cut_px.x ^ cut_px.y)) * 0.25) discard;
		}
	}"""
DISTANCE = "float dist = length(VERTEX);"
PATCHES = {"Shaders/Trees/Canopy.gdshader": "leaves", "Shaders/Trees/TreeBark.gdshader": "leaves", "Shaders/Grass.gdshader": "grass",
           "Shaders/building.gdshader": "distance", "Shaders/barrier.gdshader": "distance", "Shaders/map_road.gdshader": "distance",
           "Shaders/terrain.gdshader": "distance", "Shaders/Water/Water.gdshader": "distance"}

def patch(text, kind):
    if kind == "distance":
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
print(f"{copied} files copied")
