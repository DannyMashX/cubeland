// A meteor's streak (Beta 0.1.6.3): white, its alpha from the vertices (the tail fades out behind the head).
shader_type spatial;
render_mode unshaded, cull_disabled, blend_mix, depth_draw_never, fog_disabled;

void fragment() {
	ALBEDO = vec3(1.0);
	ALPHA = COLOR.a;
}
