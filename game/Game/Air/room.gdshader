shader_type spatial;
render_mode cull_disabled, diffuse_burley;

// The insides of buildings (Rooms.cs). Everything above the storey the player is on is left out; walls between the camera
// and the player stand low (or open round you, as leaves do outside, if the player likes); furniture stays whole. The cut edges of
// walls are dark.
// Shadows keep the whole building, so rooms stay as dark as rooms are.

uniform vec3 colour = vec3(0.6);      // linear
uniform bool painted = false;         // furniture models carry their colours in their corners; they are never cut low
uniform bool kept = false;            // glass and doors: they aren't cut low either, so that you know where windows and doors are
uniform float strength = 1.0;         // alpha, for glass (GLASS below)
uniform float rough = 0.9;
uniform float metal = 0.0;
uniform int finish = 0;               // 0 plain, 1 floorboards, 2 tiles
instance uniform float cut_y = 1000000.0;      // scene height where this building ends; huge: not the one you're in
global uniform vec4 cut_focus;
global uniform vec4 cut_view;
instance uniform vec2 open_at = vec2(0.0);       // where its ground floor lies, and where it is cut when it stands open
global uniform sampler2D open_mask : filter_nearest, repeat_disable;
global uniform vec4 open_frame;
global uniform vec4 cut_room;         // x: where the building is cut, y: the floor you're on, z: 1 low walls

float hash(vec2 p) {
	uvec2 q = uvec2(ivec2(p)) * uvec2(1597334673u, 3812015801u);
	return float(((q.x ^ q.y) * 1597334673u) >> 8u) / 16777215.0;
}

void fragment() {
	vec3 p = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
	if (!IN_SHADOW_PASS && cut_y < 100000.0) {
		if (p.y > cut_y) discard;
		float above = painted || kept ? -1.0 : p.y - cut_room.y;
		vec3 to = p - cut_focus.xyz - vec3(0.0, 1.0, 0.0);
		// a piece of furniture right in front of you: every other pixel of it, so that you're seen behind it
		if (painted) {
			float before = dot(to, cut_view.xyz);
			if (before < -0.35 && length(to - cut_view.xyz * before) < 1.15 && ((int(FRAGCOORD.x) + int(FRAGCOORD.y)) & 1) == 0) discard;
		}
		if (cut_room.z > 0.5) {
			if (above > 0.45 && dot(to.xz, normalize(cut_view.xz)) < -0.15 && length(to.xz) < 8.0) discard;      // only what stands between the camera and you
		} else if (above > 0.8) {
			float side = dot(to, cut_view.xyz);
			float open = side < -0.3 ? 1.0 - smoothstep(1.7, 3.0, length(to - cut_view.xyz * side)) : 0.0;
			ivec2 px = ivec2(FRAGCOORD.xy) & ivec2(1);
			if (open * 0.95 > float(px.x * 2 + (px.x ^ px.y)) * 0.25) discard;
		}
	}
	// a building that hides you stands open (Openings.cs, D75): its ground floor shows, with low walls
	else if (!IN_SHADOW_PASS && open_frame.z > 0.0) {
		vec2 at = (p.xz - open_frame.xy) * open_frame.zw;
		if (at == clamp(at, 0.0, 1.0) && texture(open_mask, at).r > 0.5 && (p.y > open_at.y || !painted && !kept && p.y > open_at.x + 0.45)) discard;
	}
	vec3 c = painted ? COLOR.rgb : colour;
	vec2 m = UV;
	if (finish == 1) {
		float row = floor(m.x / 0.11);
		float along = m.y / 0.9 + hash(vec2(row, 3.0));
		c *= 0.82 + 0.34 * hash(vec2(row, floor(along)));
		c *= 1.0 - 0.35 * step(0.93, fract(m.x / 0.11));
	} else if (finish == 2) {
		vec2 t = m / 0.25;
		c *= 0.92 + 0.14 * hash(floor(t));
		c *= 1.0 - 0.3 * max(step(0.94, fract(t.x)), step(0.94, fract(t.y)));
	}
	ALBEDO = c;
	ROUGHNESS = rough;
	METALLIC = metal;
	SPECULAR = 0.3;
	//GLASS
	if (!FRONT_FACING) { ALBEDO = vec3(0.0); SPECULAR = 0.0; EMISSION = vec3(0.0085, 0.0095, 0.0100); }
}
