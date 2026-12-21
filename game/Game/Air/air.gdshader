shader_type spatial;
render_mode unshaded, depth_test_disabled, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

// A sheet over the whole small picture: the mist lying on the ground (lit where the torch goes through it) and the dark
// outlines round things.

#include "res://Game/Air/pixel_edges.gdshaderinc"

uniform sampler2D depth_tex : hint_depth_texture, filter_nearest, repeat_disable;
uniform sampler2D normal_tex : hint_normal_roughness_texture, filter_nearest, repeat_disable;
uniform sampler2D screen_tex : hint_screen_texture, filter_nearest, repeat_disable;
uniform int lines = 0;          // 0: dark lines only, 1: dark and light, 2: the same as in Leo Peltola's demo
uniform float mist = 0.5;
uniform vec3 mist_colour;
uniform vec3 torch_colour;
uniform vec3 torch_at;
uniform vec3 torch_way;
uniform vec4 lamps[10];      // place, strength
uniform vec3 lamp_colour;
uniform vec3 focus;
uniform float outline = 0.5;
uniform sampler2D inside_mask : filter_linear, repeat_disable;
uniform vec4 inside_frame = vec4(0.0);
global uniform vec2 world_offset;
uniform sampler2D sight : filter_linear, repeat_disable;      // Sight.cs: r seen now, g ever seen
uniform vec4 sight_frame;                                      // its corner, one over its size, how bright remembered places are
uniform bool sight_on = false;
global uniform sampler2D open_mask : filter_nearest, repeat_disable;      // Openings.cs
global uniform vec4 open_frame;
uniform float sight_high = 1.0;                                // 1 outdoors: roofs and treetops show over houses; 0 indoors

// (whole numbers all the way: the usual fract() hash rounds differently in neighbouring cells this far from the map's
// centre, which cut the mist into slabs)
float hash(vec2 p) {
	uvec2 q = uvec2(ivec2(p)) * uvec2(1597334673u, 3812015801u);
	uint h = (q.x ^ q.y) * 1597334673u;
	return float(h >> 8u) / 16777215.0;
}

float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), f.x), f.y);
}

void vertex() {
	POSITION = vec4(VERTEX.xy, 1.0, 1.0);
}

vec3 seen_at(vec2 uv, mat4 inv) {
	vec4 v = inv * vec4(uv * 2.0 - 1.0, texture(depth_tex, uv).r, 1.0);
	return v.xyz / v.w;
}

void fragment() {
	vec3 here = seen_at(SCREEN_UV, INV_PROJECTION_MATRIX);
	vec3 p = (INV_VIEW_MATRIX * vec4(here, 1.0)).xyz;

	// outline: this pixel is clearly nearer than one beside it, by more than the slope of the surface explains
	vec2 px = 1.0 / VIEWPORT_SIZE;
	float l = seen_at(SCREEN_UV - vec2(px.x, 0.0), INV_PROJECTION_MATRIX).z, r = seen_at(SCREEN_UV + vec2(px.x, 0.0), INV_PROJECTION_MATRIX).z;
	float u = seen_at(SCREEN_UV - vec2(0.0, px.y), INV_PROJECTION_MATRIX).z, d = seen_at(SCREEN_UV + vec2(0.0, px.y), INV_PROJECTION_MATRIX).z;
	float bend = max(2.0 * here.z - l - r, 2.0 * here.z - u - d);
	float line = smoothstep(0.35, 0.9, bend) * outline;
	vec3 ink = vec3(0.0);
	if (lines > 0 && outline > 0.0) {
		vec2 sx = vec2(px.x, 0.0), sy = vec2(0.0, px.y);
		vec2 e = pixel_edges(-here.z, -vec4(u, r, d, l), texture(normal_tex, SCREEN_UV).rgb * 2.0 - 1.0,
			texture(normal_tex, SCREEN_UV - sy).rgb * 2.0 - 1.0, texture(normal_tex, SCREEN_UV + sx).rgb * 2.0 - 1.0,
			texture(normal_tex, SCREEN_UV + sy).rgb * 2.0 - 1.0, texture(normal_tex, SCREEN_UV - sx).rgb * 2.0 - 1.0);
		vec3 was = texture(screen_tex, SCREEN_UV).rgb;
		// in the demo light edges lean towards white; at night that glows, so ours only catch more of the light that is there
		vec3 light = lines == 2 ? mix(was, vec3(1.0), 0.18 * outline) : was * (1.0 + 4.5 * outline) + vec3(0.012, 0.013, 0.012) * outline;
		ink = mix(mix(was, light, e.y), was * (1.0 - 0.73 * outline), e.x);
		line = max(e.x, e.y) > 0.01 ? 1.0 : 0.0;
	}

	// mist: banks drifting over the ground, thinner the higher you look, and a little thinner round you
	vec2 w = p.xz + world_offset;
	vec2 drift = vec2(TIME * 0.35, TIME * 0.14);
	vec2 curl = vec2(noise(w * 0.11 + drift * 0.15), noise(w * 0.11 + 31.0 - drift * 0.12)) * 5.0;      // pulls the banks into wisps
	vec2 q = vec2(w.x * 0.8 + w.y * 0.6, (w.y * 0.8 - w.x * 0.6) * 1.7);
	float n = noise(q * 0.06 + curl * 0.12 + drift * 0.10) * 0.5 + noise(q * 0.17 + curl * 0.25 - drift * 0.12) * 0.27
		+ noise(q * 0.45 + curl * 0.4 + drift * 0.3) * 0.15 + noise(q * 1.3 + curl - drift * 0.5) * 0.08;
	float high = max(0.0, p.y - focus.y);
	float bank = smoothstep(0.60 - mist * 0.5, 1.10 - mist * 0.5, n) * exp(-high / 2.6);
	bank *= mix(0.45, 1.0, smoothstep(1.5, 7.0, distance(p.xz, focus.xz)));
	bank = clamp(bank * min(1.0, mist * 1.5), 0.0, 0.85);

	vec2 in_uv = (p.xz - inside_frame.xy) * inside_frame.zw;
	if (inside_frame.z > 0.0 && in_uv == clamp(in_uv, 0.0, 1.0)) bank *= 1.0 - texture(inside_mask, in_uv).r;

	// the torch lights the mist it passes through
	vec2 way = normalize(torch_way.xz + vec2(1e-5)), to = p.xz - torch_at.xz;
	float along = dot(to, way), off = abs(dot(to, vec2(-way.y, way.x)));
	float cone = step(0.0, along) * (1.0 - smoothstep(0.15, 0.5, off / max(along, 0.4))) * exp(-along / 9.0) * exp(-high / 1.6);
	vec3 col = mist_colour + torch_colour * cone;
	for (int i = 0; i < 10; i++) {
		float from = distance(p.xz, lamps[i].xz);
		col += lamp_colour * lamps[i].w * exp(-from * from / 34.0);
	}

	float a = 1.0 - (1.0 - bank) * (1.0 - line);
	vec3 over = col * bank + ink * line * (1.0 - bank);
	if (sight_on) {
		// black where you've never looked, dimmed where you have; outdoors, roofs and upper floors stand out above what hides their feet
		vec2 at = (p.xz - sight_frame.xy) * sight_frame.z;
		vec2 seen = at == clamp(at, 0.0, 1.0) ? texture(sight, at).rg : vec2(0.0);
		// what is left of an open building is low, and no more to be seen than its rooms
		vec2 in_open = (p.xz - open_frame.xy) * open_frame.zw;
		float tall = open_frame.z > 0.0 && in_open == clamp(in_open, 0.0, 1.0) ? 1.0 - texture(open_mask, in_open).r : 1.0;
		float clear = max(max(seen.r, seen.g * sight_frame.w), smoothstep(3.0, 4.6, p.y - focus.y) * sight_high * tall);
		over *= clear;
		a = 1.0 - (1.0 - a) * clear;
	}
	ALBEDO = a > 0.001 ? over / a : vec3(0.0);
	ALPHA = a;
}
