// Pixel-art edges: a dark line where something stands before something further away, and a light line along edges that stick out
// towards you. From "Godot 4 3D Pixelart Shader Demo" by Leo Peltola (https://github.com/leopeltola/Godot-3d-pixelart-demo),
// after three.js's pixel pass by Kody King; taken into functions here, and measured in metres.
//
// MIT License, Copyright (c) 2023 Leo Peltola
//
// Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files
// (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify,
// merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is
// furnished to do so, subject to the following conditions: The above copyright notice and this permission notice shall be included
// in all copies or substantial portions of the Software. THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN
// NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF
// CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

float edge_turn(vec3 here, vec3 there, float deeper) {
	float side = clamp(smoothstep(-0.01, 0.01, dot(here - there, vec3(1.0))), 0.0, 1.0);
	float near = clamp(sign(deeper * 0.25 + 0.0025), 0.0, 1.0);
	return (1.0 - dot(here, there)) * near * side;
}

// depths: how far this pixel and the ones above, right, below and left of it are (m); normals likewise.
// x: the dark line, y: the light one, 0..1
vec2 pixel_edges(float d, vec4 around, vec3 n, vec3 up, vec3 right, vec3 down, vec3 left) {
	vec4 further = clamp(around - d, 0.0, 1.0);
	float deeper = further.x + further.y + further.z + further.w;
	float nearer = clamp(0.5 + dot(vec4(d) - around, vec4(1.0)), 0.0, 1.0);
	nearer = nearer > 0.5 ? 1.0 : 0.0;
	deeper = smoothstep(0.2, 0.3, deeper);
	float turn = edge_turn(n, up, deeper) + edge_turn(n, right, deeper) + edge_turn(n, down, deeper) + edge_turn(n, left, deeper);
	return vec2(deeper, clamp(smoothstep(0.2, 0.8, turn) - nearer, 0.0, 1.0));
}
