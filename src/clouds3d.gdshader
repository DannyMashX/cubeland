// Earthlike's 3D clouds (Beta 0.1.6.3): as today's clouds (a flat colour x the vertex shading, slightly see-through, never hazed,
// only the faces turned towards you), fading out over the last part of their reach round you.
// (The mesh is wound the other way round from what Godot calls front, as today's clouds, hence cull_front.)
shader_type spatial;
render_mode unshaded, cull_front, blend_mix, depth_prepass_alpha, fog_disabled;

uniform vec4 color = vec4(1.0);
uniform float reach = 512.0;
uniform float fade = 128.0;
varying vec3 wpos;
void vertex() { wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
void fragment() {
	float d = length(wpos.xz - CAMERA_POSITION_WORLD.xz);
	ALBEDO = color.rgb * COLOR.rgb;
	ALPHA = color.a * (1.0 - smoothstep(reach - fade, reach, d));
}
