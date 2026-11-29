// (Beta 0.1.6.2) The weather's rain streaks, snowflakes, sand grains, splashes and lightning: each instance is a thin quad
// stretched along its own up axis (the instance basis's Y gives the direction and length, the length of its X the width),
// turned about that axis to face you. Flat colour (x the instance colour), never hazed.
shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_draw_never, fog_disabled, shadows_disabled;

uniform vec4 color = vec4(1.0);
void vertex() {
	vec3 c = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
	vec3 ax = (MODEL_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz;
	float w = length((MODEL_MATRIX * vec4(1.0, 0.0, 0.0, 0.0)).xyz);
	vec3 cam = INV_VIEW_MATRIX[3].xyz;
	vec3 side = cross(ax, cam - c);
	side = length(side) > 1e-6 ? normalize(side) : vec3(1.0, 0.0, 0.0);
	vec3 wp = c + ax * VERTEX.y + side * (w * VERTEX.x);
	POSITION = PROJECTION_MATRIX * VIEW_MATRIX * vec4(wp, 1.0);
}
void fragment() {
	ALBEDO = color.rgb * COLOR.rgb;
	ALPHA = color.a * COLOR.a;
}
