shader_type spatial;
render_mode cull_disabled, unshaded, shadows_disabled;

// The dark inside of a building that is cut open for the camera (Caps.cs). Where the building stands whole, this lies
// hidden inside it.

global uniform vec4 cut_focus;

varying vec3 at;

void vertex() {
	vec3 w = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	w.y = cut_focus.y + 1.27;      // a hair under the cut (CUT_WALL in tools/borrow.py)
	at = w;
	VERTEX = (inverse(MODEL_MATRIX) * vec4(w, 1.0)).xyz;
}

void fragment() {
	// faint slanted hatching, as on an architect's section
	float h = step(0.86, fract((at.x + at.z) * 0.9));
	ALBEDO = mix(vec3(0.0085, 0.0095, 0.0100), vec3(0.018, 0.020, 0.020), h);
}
