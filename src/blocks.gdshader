// The world's blocks: the atlas picture x corner shading x light (sky light by time of day, or torch light,
// whichever is brighter), fading into the haze with distance. Worked out in the same colour space as the
// web version.
// (Beta 0.1.6.4) The seasons' looks: a face with seasonal flags (CUSTOM0: its block's x, z, the flags, two hashes; see
// ChunkMesher.Season.cs) blends the weather cells' shares for its block in whole numbers (as SeasonLook.BlendAt) and picks its
// picture (bare twigs, no fruit, a flower's green leaves), its colour (autumn, pale new leaves, straw) and its overlays (blossom
// or litter, then frost). Recoloured pixels keep their own light and dark: min(1, colour x (r + g + b) / the picture's mean green
// r + g + b), from the picture's own pixel, and take no biome tint; straw mixes into the tinted pixel.
shader_type spatial;
render_mode unshaded, cull_back, depth_draw_opaque, skip_vertex_transform;

uniform sampler2D atlas : filter_nearest, repeat_disable;
uniform sampler2D season_cells : filter_nearest, repeat_disable;   // 3 texels a cell: (COL, BARE, PALE, LITTER), (STRAW, DRY, FROST, Ts), (CHERRY, ORANGE, JUNIPER, 0)
uniform sampler2D season_green : filter_nearest, repeat_disable;   // each picture's mean r + g + b of its green pixels (0-765), 64 to a row
uniform bool season_on = false;
uniform ivec4 season_box;        // the cells in season_cells: the first cell's x, z, and how many across and down
uniform ivec2 season_world;      // the world's cells across and down
uniform int atlas_rows = 1;
uniform ivec4 season_tiles;      // the pictures: bare twigs, cherry blossom, frost, leaf litter
uniform int season_flower;       // flower_green_leaves
uniform int season_bloom_top = 416;
uniform vec3 col_red; uniform vec3 col_gold; uniform vec3 col_brown; uniform vec3 col_pale; uniform vec3 col_straw;
global uniform vec3 day_tint;         // daylight brightness / colour (set by the day and night cycle)
global uniform vec3 torch_color;
global uniform float held_light;      // a torch in your hand: how far its light reaches (0 = none). Measured from your eye, so walls don't stop it
global uniform vec3 fog_color;
global uniform float fog_thickness;   // how fast the haze builds up with distance
global uniform float fog_max;
global uniform float fog_edge;          // the render distance, in blocks         // the most it can ever cover

varying float v_torch;
varying float v_sky;
varying float v_depth;
varying vec3 v_eye;
varying flat vec2 v_pic;      // (the seasons) from the face's picture to the one it draws, and to the blossom, litter and frost
varying flat vec2 v_ob;
varying flat vec2 v_ol;
varying flat vec2 v_of;
varying flat int v_rec;       // recoloured: 0 no, 1 red, 2 gold, 3 brown, 4 pale
varying flat int v_over;      // overlays: 1 blossom, 2 litter, 4 frost
varying flat float v_g;       // the drawn picture's mean green r + g + b
varying flat float v_straw;   // how far to straw (0-1)

int fdiv(int a, int b) { return a >= 0 ? a / b : -((-a + b - 1) / b); }
// a weather cell's texel k (clamped into the world, then into the cells the texture holds)
vec4 cellv(int cx, int cz, int k) {
	cx = clamp(cx, 0, season_world.x - 1); cz = clamp(cz, 0, season_world.y - 1);
	int tx = clamp(cx - season_box.x, 0, season_box.z - 1), tz = clamp(cz - season_box.y, 0, season_box.w - 1);
	return texelFetch(season_cells, ivec2(3 * tx + k, tz), 0);
}
// texel k of the 4 cells round a block, blended by its place between their middles (whole numbers)
ivec4 blend(int c0, int r0, int fx, int fz, int k) {
	ivec4 a = ivec4(round(cellv(c0, r0, k))), b = ivec4(round(cellv(c0 + 1, r0, k)));
	ivec4 c = ivec4(round(cellv(c0, r0 + 1, k))), d = ivec4(round(cellv(c0 + 1, r0 + 1, k)));
	ivec4 v = (a * ivec4(32 - fx) + b * ivec4(fx)) * ivec4(32 - fz) + (c * ivec4(32 - fx) + d * ivec4(fx)) * ivec4(fz);
	return ivec4(fdiv(v.x, 1024), fdiv(v.y, 1024), fdiv(v.z, 1024), fdiv(v.w, 1024));
}
// from picture `own` (column, row in the atlas) to picture t, in the atlas's u, v
vec2 toff(int t, ivec2 own) { return vec2(float(t % 64 - own.x) / 64.0, float(t / 64 - own.y) / float(atlas_rows)); }
vec3 recol(int r) { return r == 1 ? col_red : r == 2 ? col_gold : r == 3 ? col_brown : col_pale; }

void vertex() {
	v_torch = UV2.x;
	v_sky = UV2.y;
	v_pic = vec2(0.0); v_ob = vec2(0.0); v_ol = vec2(0.0); v_of = vec2(0.0); v_rec = 0; v_over = 0; v_g = 0.0; v_straw = 0.0;
	int code = int(round(CUSTOM0.z));
	if (season_on && code > 0) {
		ivec2 b = ivec2(round(CUSTOM0.xy));
		int hs = int(round(CUSTOM0.w)), h1 = hs % 1024, h2 = hs / 1024;
		ivec2 own = ivec2(int(floor(UV.x * 64.0)), int(floor(UV.y * float(atlas_rows))));
		int pic = own.y * 64 + own.x;
		int gx = b.x - 16, gz = b.y - 16, c0 = fdiv(gx, 32), r0 = fdiv(gz, 32), fx = gx - 32 * c0, fz = gz - 32 * r0;
		ivec4 s0 = blend(c0, r0, fx, fz, 0), s1 = blend(c0, r0, fx, fz, 1);
		int fam = code & 7, fruit = (code >> 3) & 3, alt = (code >> 10) - 1;
		if (fam > 0 || fruit > 0) {
			// leaves: 3 bare, 2 coloured, 1 pale, 0 green; and the fruit's state in the block's own cell
			int st = fam == 4 ? (h1 < s1.y ? 3 : 0) : fam > 0 ? (h1 < s0.y ? 3 : h1 < s0.x ? 2 : h1 < s0.z ? 1 : 0) : 0;
			int fr = 0;
			if (fruit > 0) { ivec4 o = ivec4(round(cellv(fdiv(b.x, 32), fdiv(b.y, 32), 2))); fr = fruit == 1 ? o.x : fruit == 2 ? o.y : o.z; }
			if (st == 3) pic = season_tiles.x;
			else {
				if (alt >= 0 && (fruit == 1 ? fr != 2 : fr == 0)) pic = alt;
				v_rec = st == 2 ? fam : st == 1 ? 4 : 0;
			}
			if (fruit == 1 && fr == 1) v_over |= 1;
			if ((code & 32) != 0 && s1.z > h2) v_over |= 4;
		} else {
			if ((code & 32) != 0 && s1.z > h1) v_over |= 4;
			if ((code & 64) != 0 && ((code & 128) != 0 ? s1.y : s0.w) > h2) v_over |= 2;
			if ((code & 256) != 0) v_straw = float(s1.x) / 1024.0;
			if ((code & 512) != 0) { int t = s1.w + fdiv(h1 - 512, 32); if (t < h2 || t > season_bloom_top) pic = season_flower; }
		}
		v_pic = toff(pic, own); v_g = texelFetch(season_green, ivec2(pic % 64, pic / 64), 0).r;
		v_ob = toff(season_tiles.y, own); v_ol = toff(season_tiles.w, own); v_of = toff(season_tiles.z, own);
	}
	VERTEX = (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
	v_depth = -VERTEX.z;
	v_eye = VERTEX;
}

void fragment() {
	vec4 t = texture(atlas, UV + v_pic);
	vec4 bl = vec4(0.0);
	if ((v_over & 1) != 0) { bl = texture(atlas, UV + v_ob); t.a = max(t.a, bl.a); }   // (blossom fills the twigs' and leaves' holes)
	if (t.a < 0.5) discard;
	float held = held_light > 0.0 ? min(1.2, pow(max(0.0, held_light - length(v_eye)) / 14.0, 1.4)) : 0.0;   // (the same curve as World.LightCurve)
	bool green = t.g > t.r && t.g > t.b;
	vec3 base;
	float k = (t.r + t.g + t.b) * 255.0 / max(v_g, 1.0);
	if (green && v_rec > 0 && v_g > 0.0) base = min(vec3(1.0), recol(v_rec) * k) * COLOR.a;   // (recoloured: no biome tint)
	else {
		vec3 shade = green ? COLOR.rgb : vec3(COLOR.a);   // the biome tint (in COLOR) only colours green pixels: grass, not the dirt under it
		base = t.rgb * shade;
		if (green && v_straw > 0.0 && v_g > 0.0) base = mix(base, min(vec3(1.0), col_straw * k) * COLOR.a, v_straw);
	}
	if ((v_over & 1) != 0) base = mix(base, bl.rgb * COLOR.a, bl.a);
	if ((v_over & 2) != 0) { vec4 l = texture(atlas, UV + v_ol); base = mix(base, l.rgb * COLOR.a, l.a); }
	if ((v_over & 4) != 0) { vec4 f = texture(atlas, UV + v_of); base = mix(base, f.rgb * COLOR.a, f.a); }
	vec3 c = base * max(day_tint * v_sky, max(v_torch, held) * torch_color);
	float haze = (1.0 - exp(-fog_thickness * v_depth)) * fog_max;
	if (fog_edge > 0.0) haze = max(haze, smoothstep(fog_edge * 0.6, fog_edge, length(v_eye)));   // the render distance: fully hazed at its edge, so nothing pops in or out
	ALBEDO = mix(c, fog_color, haze);   // (the Compatibility renderer shows this as-is, like the web version did)
}
