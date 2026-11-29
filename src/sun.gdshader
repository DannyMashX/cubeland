// The sun (Beta 0.1.6.3): a flat colour, with a solar eclipse's bite drawn on it: the moon's dark side covers whole pixel columns of a
// 16 x 16 grid, coming in at the right edge and leaving past the left (the moon drifts east past it). The same as the web version.
shader_type spatial;
render_mode unshaded, cull_disabled, blend_mix, depth_prepass_alpha, fog_disabled;

uniform vec4 color = vec4(1.0);
uniform float cover_cols = 0.0;    // how many of the 16 columns the moon covers
uniform float from_right = 1.0;    // 1: covered from the right edge (coming in), 0: from the left (leaving)
uniform vec3 dark = vec3(0.0627, 0.0627, 0.0941);   // the moon's dark side, 101018
void fragment() {
	float col = floor(clamp(UV.x, 0.0, 0.9999) * 16.0);
	bool covered = from_right > 0.5 ? col >= 16.0 - cover_cols : col < cover_cols;
	ALBEDO = covered ? dark : color.rgb * COLOR.rgb;
	ALPHA = color.a;
}
