shader_type canvas_item;

// Enlarges the small picture with hard, even pixels, after laying the mood's colours over it and rounding them off to a
// few steps with a dither pattern.

uniform vec2 seen = vec2(640.0, 360.0);     // the picture without its spare border
uniform vec2 rest;                          // the part of a pixel the camera couldn't move
uniform vec3 shadows = vec3(1.0);
uniform vec3 lights = vec3(1.0);
uniform vec3 lift = vec3(0.0);
uniform float saturation = 1.0;
uniform float contrast = 1.0;
uniform float steps = 20.0;
uniform bool whole = false;                 // high fidelity: the picture is as big as the window, nothing to enlarge

uniform sampler2D outlined : filter_nearest;      // those who are seen but hidden (Outlines.cs)
uniform bool outlining = false;
uniform vec4 self;                          // where you are in that picture, and half your size; 0: not hidden

// a thin green line just outside them; yours is paler, so that you know which one you are
vec3 lined(vec3 c, ivec2 p) {
	if (!outlining) return c;
	if (texelFetch(outlined, p, 0).a > 0.5) return c;
	int wide = whole ? max(1, int(seen.y / 450.0 + 0.5)) : 1;
	ivec2 most = textureSize(outlined, 0) - 1;
	for (int x = -wide; x <= wide; x++) for (int y = -wide; y <= wide; y++) {
		if (abs(x) + abs(y) > wide) continue;
		if (texelFetch(outlined, clamp(p + ivec2(x, y), ivec2(0), most), 0).a > 0.5) {
			bool you = self.z > 0.0 && all(lessThan(abs(vec2(p) - self.xy), self.zw));
			return mix(c, you ? vec3(0.72, 0.86, 0.74) : vec3(0.25, 0.92, 0.38), 0.85);
		}
	}
	return c;
}

float bayer(ivec2 p) {
	const float m[16] = float[16](0.0, 8.0, 2.0, 10.0, 12.0, 4.0, 14.0, 6.0, 3.0, 11.0, 1.0, 9.0, 15.0, 7.0, 13.0, 5.0);
	return m[(p.x & 3) + (p.y & 3) * 4] / 16.0;
}

vec3 graded(vec3 c, ivec2 p) {
	float y = dot(c, vec3(0.299, 0.587, 0.114));
	c = max(vec3(0.0), mix(vec3(y), c, saturation));
	c *= mix(shadows, lights, smoothstep(0.05, 0.6, y));
	c = (c - 0.25) * contrast + 0.25 + lift * (1.0 - y);
	if (steps > 0.5) c = floor(clamp(c, 0.0, 1.0) * steps + bayer(p)) / steps;
	return lined(c, p);
}

void fragment() {
	vec2 p = UV * seen + 1.0 + rest;
	vec2 wide = max(fwidth(p), vec2(1e-5));
	if (whole) { COLOR = vec4(graded(texelFetch(TEXTURE, ivec2(p), 0).rgb, ivec2(p)), 1.0); }
	else {
	ivec2 i = ivec2(floor(p)), top = textureSize(TEXTURE, 0) - 1;
	vec2 f = clamp((fract(p) - (1.0 - wide)) / wide, 0.0, 1.0);      // only the last sliver of a pixel mixes with the next
	ivec2 j = min(i + 1, top);
	vec3 a = mix(graded(texelFetch(TEXTURE, i, 0).rgb, i), graded(texelFetch(TEXTURE, ivec2(j.x, i.y), 0).rgb, ivec2(j.x, i.y)), f.x);
	vec3 b = mix(graded(texelFetch(TEXTURE, ivec2(i.x, j.y), 0).rgb, ivec2(i.x, j.y)), graded(texelFetch(TEXTURE, j, 0).rgb, j), f.x);
	COLOR = vec4(mix(a, b, f.y), 1.0);
	}
}
