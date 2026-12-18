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

# Our own addition to the copies: from above, whatever stands between the camera and the player is cut away.
# Walls nearer the camera than the player end at 1.3 m, with a flat dark cap (Game/Caps.cs); leaves in the way are thinned to a veil.
# Shadows are left whole, so a cut wall still stops the torch.
CUT = """
global uniform vec4 cut_focus;   // the player (scene metres); w = 1 when on
global uniform vec4 cut_view;    // the way the camera looks
"""
CUT_WALL = """
	if (!IN_SHADOW_PASS && cut_focus.w > 0.5) {
		vec3 cut_p = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz - cut_focus.xyz;
		if (cut_p.y > 1.3 + max(0.0, dot(cut_p.xz, normalize(cut_view.xz)) - 2.0) * 6.0) discard;
	}"""
CUT_CAP = """
	if (!FRONT_FACING) { ALBEDO = vec3(0.0); SPECULAR = 0.0; ROUGHNESS = 1.0; EMISSION = vec3(0.0085, 0.0095, 0.0100); }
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
PATCHES = {"Shaders/building.gdshader": "wall", "Shaders/Trees/Canopy.gdshader": "leaves", "Shaders/Trees/TreeBark.gdshader": "leaves", "Shaders/Grass.gdshader": "grass"}

def patch(text, kind):
    if kind == "grass":      # it thins out away from the camera, which here is 60 m up: away from the player instead
        line = "float d = distance(origin, CAMERA_POSITION_WORLD);"
        assert line in text
        return text.replace(line, "float d = distance(origin, cut_focus.xyz);").replace("void vertex() {", CUT + "void vertex() {", 1)
    wall = kind == "wall"
    head, body = text.split("void fragment() {", 1)
    body = (CUT_WALL if wall else CUT_LEAVES) + body
    if wall:
        head = head.replace("cull_back", "cull_disabled")
        end = body.rindex("}")
        body = body[:end] + CUT_CAP + body[end:]
    return head + CUT + "void fragment() {" + body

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
