// Earthlike auroras (Beta 0.1.6.3): curtains of light, green 3CFF8C at the bottom fading into violet A050FF at the top, swaying
// slowly; soft at their ends, their top and their bottom edge. strength: how strongly they show (0-1).
shader_type spatial;
render_mode unshaded, cull_disabled, blend_add, depth_draw_never, fog_disabled;

uniform float strength = 0.0;
void vertex() {
	VERTEX.x += sin(TIME * 0.35 + UV.x * 2.3) * 6.0 * UV.y;
	VERTEX.z += cos(TIME * 0.28 + UV.x * 1.7) * 6.0 * UV.y;
}
void fragment() {
	float v = UV.y, u = fract(UV.x);
	vec3 c = mix(vec3(0.235, 1.0, 0.549), vec3(0.627, 0.314, 1.0), smoothstep(0.25, 0.95, v));
	float a = smoothstep(0.0, 0.12, v) * (1.0 - smoothstep(0.55, 1.0, v)) * smoothstep(0.0, 0.2, u) * (1.0 - smoothstep(0.8, 1.0, u));
	a *= 0.55 + 0.45 * sin(UV.x * 9.0 + TIME * 0.6);
	ALBEDO = c * a * strength * 0.7;
}
