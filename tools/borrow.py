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

# Roadworks makes the roads (game/Game/NewRoads.cs): one fixed version of it, like Tecton.
ROADWORKS, ROADWORKS_VERSION = Path(os.environ.get("ROADWORKS", ROOT.parent / "Roadworks")), "c2d15f9"

def fetch_roadworks():
    target, stamp = ROOT / "lib/Roadworks", ROOT / "lib/Roadworks/version.txt"
    if stamp.exists() and stamp.read_text() == ROADWORKS_VERSION:
        return
    packed = subprocess.run(["git", "-C", str(ROADWORKS), "archive", ROADWORKS_VERSION, "src/Roadworks.Core", "LICENSE"], check=True, capture_output=True).stdout
    if target.exists():
        shutil.rmtree(target)
    with tarfile.open(fileobj=io.BytesIO(packed)) as t:
        t.extractall(target, filter="data")
    stamp.write_text(ROADWORKS_VERSION)
    print(f"Roadworks {ROADWORKS_VERSION} fetched")

fetch_roadworks()

# Four of Baltic Drive's source files are compiled from copies, in lib/Baltic, so that Roadworks' roads (game/Game/NewRoads.cs) can
# take the place of its own where we have them: the old surfaces stay away, the ground, the posts and the trees make room.
# If one of these texts is gone, Baltic Drive has changed there: look at what it does now, then mend the change here.
NEW = "Mist.NewRoads"
CODE = {
    "Map/MapMesher.cs": [
        ("if (s.Road.IsTram) { if (lod <= 1) AddTramSegment(geo.Roads, ctx, s); }\n",
         "if (" + NEW + ".Replace(ctx.Ox + mx, ctx.Oz + mz, s.Road)) { }\n            else if (s.Road.IsTram) { if (lod <= 1) AddTramSegment(geo.Roads, ctx, s); }\n"),
        ("if (j.Ghost || cx < 0 || cx >= size || cz < 0 || cz >= size) continue;\n",
         "if (j.Ghost || cx < 0 || cx >= size || cz < 0 || cz >= size || " + NEW + ".Instead(ctx, jr)) continue;\n"),
        ("        AddGapFills(ctx, size, lod, geo);\n", "        " + NEW + ".AddTo(ctx.Ox, ctx.Oz, geo);\n        AddGapFills(ctx, size, lod, geo);\n"),
        ("if (mx < 0 || mx >= size || mz < 0 || mz >= size) continue;\n                if (ja.OffX",
         "if (mx < 0 || mx >= size || mz < 0 || mz >= size || " + NEW + ".Here(ctx.Ox + mx, ctx.Oz + mz)) continue;\n                if (ja.OffX"),
        ("        var n = new Vector2(-d.Y, d.X);\n        Span<Vector2> q",
         "        if (" + NEW + ".Here(ctx.Ox + c.X, ctx.Oz + c.Y)) return;\n        var n = new Vector2(-d.Y, d.X);\n        Span<Vector2> q"),
        ("                        bool near = false;\n                        foreach (var q in poles)",
         "                        if (!" + NEW + ".StepOff(ctx.Ox, ctx.Oz, ref pole.X, ref pole.Y)) continue;\n                        bool near = false;\n                        foreach (var q in poles)"),
        ("        const float Clear = 0.7f;\n", "        if (" + NEW + ".Here(ctx.Ox + x, ctx.Oz + z)) return " + NEW + ".StepOff(ctx.Ox, ctx.Oz, ref x, ref z);\n        const float Clear = 0.7f;\n"),
        # lamps and the trams' poles stand on our bridges, not under them
        ("            if (!StepOffRoad(ctx, ref p.X, ref p.Z)) continue;\n", "            float bridge = kind == MapPointKind.Lamp ? " + NEW + ".OnDeck(ctx, ref p.X, ref p.Z) : float.NaN;\n            if (float.IsNaN(bridge) && !StepOffRoad(ctx, ref p.X, ref p.Z)) continue;\n"),
        ("            if (!float.IsNaN(onDeck)) y = onDeck;\n", "            if (!float.IsNaN(bridge)) y = bridge;\n            else if (!float.IsNaN(onDeck)) y = onDeck;\n"),
        ("                float gy = ctx.Height(pole.X, pole.Y, 0f, out _), wy = s.Ya + (s.Yb - s.Ya) * t + 5.6f;\n",
         "                float wy = s.Ya + (s.Yb - s.Ya) * t + 5.6f, gy = " + NEW + ".OnDeck(ctx, ref pole.X, ref pole.Y, wy);\n                if (float.IsNaN(gy)) gy = ctx.Height(pole.X, pole.Y, 0f, out _);\n"),
    ],
    "Map/MapWorld.cs": [
        ("            bool loose = road != null && (road.Unpaved || road.IsRail);\n",
         "            bool ours = (road == null || !road.IsRail) && " + NEW + ".Here(Ox + lx, Oz + lz) && !" + NEW + ".Kept(this, lx, lz);\n            bool loose = road != null && (road.Unpaved || road.IsRail);\n"),
        ("            dirt = MathF.Max(dirt, loose", "            if (!ours) dirt = MathF.Max(dirt, loose"),
        ("            if (depress > 0f) h -=", "            if (depress > 0f && !ours) h -="),
        ("        // a stream's channel (D148), after the roads", "        if (!_bare) " + NEW + ".Ground(Ox + lx, Oz + lz, depress, ref h, ref dirt);\n        // a stream's channel (D148), after the roads"),
        # and a building's plot is level (Plots.cs)
        ("        // a stream's channel (D148), after the roads: their", "        if (!_bare) h = Mist.Plots.Ground(this, lx, lz, h, edge);\n        // a stream's channel (D148), after the roads: their"),
        # the ground our roads are built on: as it is before they change it
        ("    public float Height(float lx, float lz, float depress, out float dirt)\n",
         "    public float Height(float lx, float lz, float depress, out float dirt) => Height(lx, lz, depress, out dirt, false);\n\n    public float Bare(float lx, float lz) => Height(lx, lz, 0, out _, true);\n\n    private float Height(float lx, float lz, float depress, out float dirt, bool _bare)\n"),
    ],
    # the floor is set by the land as it is, not by the plot levelled for it
    "Map/BadBuildingAdapter.cs": [
        ("float g = ctx.Height(px, pz, 0f, out _), w", "float g = ctx.Bare(px, pz), w"),
    ],
    "World/MapContentStreamer.cs": [
        ("        if (!geo.Buildings.Empty) node", "        if (" + NEW + ".Lawns(key) is { } lawns) node.AddChild(new MeshInstance3D { Mesh = lawns, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });\n        if (!geo.Buildings.Empty) node"),
    ],
    "Trees/TreePlacement.cs": [
        ("        if (World.Clearings.At(wx, wz)) return;", "        if (!" + NEW + ".Grows(wx, wz, strict)) return;\n        if (World.Clearings.At(wx, wz)) return;"),
    ],
}

def change_code():
    (ROOT / "lib/Baltic").mkdir(parents=True, exist_ok=True)
    for file, changes in CODE.items():
        text = (SOURCE / "Game" / file).read_text(encoding="utf-8-sig").replace("\r\n", "\n")
        for old, new in changes:
            if text.count(old) != 1:
                raise SystemExit(f"Baltic Drive's {file} has changed where we change it ({text.count(old)} times): {old.strip()[:80]}")
            text = text.replace(old, new)
        target = ROOT / "lib/Baltic" / Path(file).name
        if not target.exists() or target.read_text(encoding="utf-8") != text:
            target.write_text(text, encoding="utf-8", newline="\n")

change_code()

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
global uniform sampler2D open_mask : filter_nearest, repeat_disable;
global uniform vec4 open_frame;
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
		// glass and doors stay when the walls stand low, so that you know where windows and doors are
		bool in_kept = abs(COLOR.a - 0.51) < 0.02 || abs(COLOR.a - 0.84) < 0.02;      // glass, balcony doors, doors
		float in_above = in_kept && cut_room.z > 0.5 ? -1.0 : in_p.y - cut_room.y;
		// where the wall stands low, its windows are a faint pane you see through: one pixel in four
		if (in_kept && cut_room.z > 0.5 && abs(COLOR.a - 0.51) < 0.02 && in_p.y - cut_room.y > 0.45 && dot((in_p - cut_focus.xyz).xz, normalize(cut_view.xz)) < -0.15 && distance(in_p.xz, cut_focus.xz) < 8.0) {
			ivec2 in_px = ivec2(FRAGCOORD.xy) & ivec2(1);
			if (in_px.x + in_px.y != 0) discard;
		}
		vec3 in_to = in_p - cut_focus.xyz - vec3(0.0, 1.0, 0.0);
		if (cut_room.z > 0.5) {
			if (in_above > 0.45 && dot(in_to.xz, normalize(cut_view.xz)) < -0.15 && length(in_to.xz) < 8.0) discard;
		} else if (in_above > 0.8) {
			float in_side = dot(in_to, cut_view.xyz);
			float in_open = in_side < -0.3 ? 1.0 - smoothstep(1.7, 3.0, length(in_to - cut_view.xyz * in_side)) : 0.0;
			ivec2 in_px = ivec2(FRAGCOORD.xy) & ivec2(1);
			if (in_open * 0.95 > float(in_px.x * 2 + (in_px.x ^ in_px.y)) * 0.25) discard;
		}
	}
	// a building that hides you stands open as a whole (Openings.cs, D75)
	if (!in_me && !IN_SHADOW_PASS && open_frame.z > 0.0) {
		// (from a little inside the wall: on the line between two houses it could be either's)
		vec2 open_in = (INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).xz * 0.45;
		vec2 open_uv = (in_p.xz - open_in - open_frame.xy) * open_frame.zw;
		float open_here = texture(open_mask, open_uv).r;
		if (abs((INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).y) > 0.5) {      // a roof's edge goes with its roof
			vec2 open_by = open_frame.zw * 0.4;
			open_here = max(open_here, max(max(texture(open_mask, open_uv + vec2(open_by.x, 0.0)).r, texture(open_mask, open_uv - vec2(open_by.x, 0.0)).r),
				max(texture(open_mask, open_uv + vec2(0.0, open_by.y)).r, texture(open_mask, open_uv - vec2(0.0, open_by.y)).r)));
		}
		ivec2 open_px = ivec2(FRAGCOORD.xy) & ivec2(1);
		if (open_uv == clamp(open_uv, 0.0, 1.0) && open_here * 0.999 > float(open_px.x * 2 + (open_px.x ^ open_px.y)) * 0.25) discard;
	}"""
HOUSE_EDGE = """
	if (!FRONT_FACING) { ALBEDO = vec3(0.0); SPECULAR = 0.0; ROUGHNESS = 1.0; EMISSION = vec3(0.0085, 0.0095, 0.0100); }
"""
DISTANCE = "float dist = length(VERTEX);"
PATCHES = {"Shaders/Trees/Canopy.gdshader": "leaves", "Shaders/Trees/TreeBark.gdshader": "leaves", "Shaders/Grass.gdshader": "grass",
           "Shaders/building.gdshader": "house", "Shaders/barrier.gdshader": "distance", "Shaders/map_road.gdshader": "road",
           "Shaders/terrain.gdshader": "distance", "Shaders/Water/Water.gdshader": "water"}

# The water was written for an eye close by. Ours stands 110 m back and sees everything in parallel: depth is measured along the
# view, every pixel is the same size, and what is "near" is near the player, not the camera.
WATER = [
    ("vec3 to_eye_w = normalize((INV_VIEW_MATRIX * vec4(-VERTEX, 0.0)).xyz);", "vec3 to_eye_w = normalize((INV_VIEW_MATRIX * vec4(0.0, 0.0, 1.0, 0.0)).xyz);"),
    ("float foot = dist * 2.0 / abs(PROJECTION_MATRIX[1][1]) / VIEWPORT_SIZE.y / max(cos_eye, 0.05);", "float foot = 2.0 / abs(PROJECTION_MATRIX[1][1]) / VIEWPORT_SIZE.y / max(cos_eye, 0.05);"),
    ("clamp(dot(n, normalize(-VERTEX)), 0.0, 1.0)", "clamp(n.z, 0.0, 1.0)"),
    ("float straight = max(0.0, length(behind) - dist);", "float straight = max(0.0, VERTEX.z - behind.z);"),
    ("float path = max(0.0, length(rb) - dist);", "float path = max(0.0, VERTEX.z - rb.z);"),
    ("reflect(normalize(VERTEX), n)", "reflect(vec3(0.0, 0.0, -1.0), n)"),
    ("vec2 away = abs(world.xz - CAMERA_POSITION_WORLD.xz);", "vec2 away = abs(world.xz - cut_focus.xz);"),
    ("mat3 m = carried(world.xz, CAMERA_POSITION_WORLD.xz);", "mat3 m = carried(world.xz, cut_focus.xz);"),
    ("mat3 n = carried(o, CAMERA_POSITION_WORLD.xz)", "mat3 n = carried(o, cut_focus.xz)"),
    ("carried(o + vec2(coarse, 0.0), CAMERA_POSITION_WORLD.xz)", "carried(o + vec2(coarse, 0.0), cut_focus.xz)"),
    ("carried(o + vec2(0.0, coarse), CAMERA_POSITION_WORLD.xz)", "carried(o + vec2(0.0, coarse), cut_focus.xz)"),
    ("carried(o + vec2(coarse), CAMERA_POSITION_WORLD.xz)", "carried(o + vec2(coarse), cut_focus.xz)"),
    # no white caps in a breeze: seen from so near they were crumbs all over the lake
    ("* smoothstep(0.02, 0.2, folds);   // solid when young, lace as it dies", "* smoothstep(0.02, 0.2, folds) * smoothstep(6.0, 10.0, water_wind);"),
    # the rafts of foam that drift on every quiet river: from above, at 2 cm a pixel, they were dandruff. Whole only on rapids
    ("river_foam(pb, world, cover, foot) * (1.0 - first));", "river_foam(pb, world, cover, foot) * (1.0 - first)) * mix(0.16, 1.0, clamp(wild * 2.0 + broken, 0.0, 1.0)));"),
    ("cap = max(cap, river_foam(pa,", "cap = max(cap, (river_foam(pa,"),
    # sheltered water hardly moves, and from above that is a sheet of glass: the waves of a step or less are never quite gone
    ("vec4 share = wave_share(room.x, bed);", "vec4 share = max(wave_share(room.x, bed), vec4(0.0, 0.06, 0.5, 0.6) * smoothstep(0.05, 0.5, bed));"),
    # looking straight down there is hardly a reflection to show the waves: their slopes catch some of the sky's light instead
    ("\twhite = foam;\n", "\tfloat tilt = dot(slope, vec2(0.78, -0.62)) * 15.0;\n\tEMISSION += (night_sky + scatter) * (smoothstep(0.25, 1.1, tilt) * 0.55 - smoothstep(0.1, 1.0, -tilt) * 0.12) * smoothstep(0.1, 0.8, deep) * (1.0 - foam);\n\twhite = foam;\n"),
    ("global uniform vec2 world_offset;", "global uniform vec2 world_offset;\nglobal uniform vec4 cut_focus;"),
]

# Roadworks' surfaces share the old roads' shader. UV2.x says so: from 100000 a surface (no gravel beyond the "half width"),
# from 200000 white paint, from 300000 a red cycle lane.
ROAD = [
    # the old cracks follow the road's length; on a whole surface they were worms, so ours are thin and only here and there
    ("\tasphalt *= 1.0 - 0.55 * crack * step(0.55, vnoise(vec2(v * 0.02, 3.0)));",
     "\tif (UV2.x > 50000.0) asphalt *= 1.0 - 0.45 * smoothstep(0.014, 0.0, abs(vnoise(UV * vec2(1.9, 0.65)) - 0.5)) * smoothstep(0.55, 0.75, vnoise(UV * vec2(0.22, 0.07) + 5.0)) * fade;\n\telse asphalt *= 1.0 - 0.55 * crack * step(0.55, vnoise(vec2(v * 0.02, 3.0)));"),
    ("\tvec3 col = mix(asphalt, vec3(0.42, 0.40, 0.34), paint);",
     "\tif (UV2.x > 50000.0) paint = UV2.x > 150000.0 && UV2.x < 250000.0 ? mix(0.35, 0.95, wear) : 0.0;\n\tif (UV2.x > 250000.0 && UV2.x < 350000.0) asphalt *= vec3(2.6, 1.15, 0.95);\n\tvec3 col = mix(asphalt, vec3(0.42, 0.40, 0.34), paint);"),
    ("\tcol = mix(col, gravel, shoulder);", "\tif (UV2.x > 50000.0) shoulder = 0.0;\n\tcol = mix(col, gravel, shoulder);"),
]

# a bridge over your head opens round you, like leaves do
ROAD_CUT = """
	if (!IN_SHADOW_PASS && cut_focus.w > 0.5) {
		vec3 cut_p = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz - cut_focus.xyz - vec3(0.0, 1.0, 0.0);
		float cut_side = dot(cut_p, cut_view.xyz);
		if (cut_p.y > 1.5 && cut_side < -0.6) {
			float cut_open = 1.0 - smoothstep(5.0, 8.0, length(cut_p - cut_view.xyz * cut_side));
			ivec2 cut_px = ivec2(FRAGCOORD.xy) & ivec2(1);
			if (cut_open * 0.95 > float(cut_px.x * 2 + (cut_px.x ^ cut_px.y)) * 0.25) discard;
		}
	}"""

def patch(text, kind):
    if kind == "road":
        text = text.replace("void fragment() {", CUT + "void fragment() {" + ROAD_CUT, 1)
        for old, new in ROAD:
            assert text.count(old) == 1, old
            text = text.replace(old, new)
        kind = "distance"
    if kind == "water":
        for old, new in WATER:
            assert text.count(old) == 1, old
            text = text.replace(old, new)
        assert "CAMERA_POSITION_WORLD" not in text
        kind = "distance"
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
