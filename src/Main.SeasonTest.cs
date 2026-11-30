using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;

namespace Cubeland;

// (testing, Beta 0.1.6.4) --seasontest: the seasons' looks' test lines for the four test worlds, the same lines as the web
// version's, to compare the two editions bit for bit (rules draft 3, section 4). --weatherworld=NAME only that world;
// --seasonout=PATH writes the lines there (LF) instead of printing them.
//  SEASONLOOK <world> x= z= c= M= d= half= Ts= Tn= COL= BARE= PALE= LITTER= STRAW= DRY= FROST= CHERRY= ORANGE= JUNIPER=: the cell
//   of each of the WEATHER lines' 12 spots x 9 clocks; SEASONYEAR: the same at the world's middle, twice a day for a year.
//  SEASONHASH <world> <hash>: 16 x 16 cells x 24 clocks (the WEATHERHASH clocks), every share.
//  DRAWHASH <world> spot= c= <hash> leaf=<green>,<pale>,<coloured>,<bare> frost= litter= bloom= gentian=: 64 x 64 columns round
//   3 spots at 4 clocks, a block at y = 100 in each; DRAWCOL: 9 of spot 0's columns at the 4 clocks, every number.
// (hashes: FNV-1a 32 bits over whole numbers)
public partial class Main
{
	static void SeasonTest()
	{
		var args = OS.GetCmdlineUserArgs();
		string only = args.FirstOrDefault(a => a.StartsWith("--weatherworld="))?[15..], outPath = args.FirstOrDefault(a => a.StartsWith("--seasonout="))?[12..];
		var lines = new List<string>();
		foreach (var (name, gen, seed, size) in new[] { ("earth777", 4, 777L, 1024), ("earth12345", 4, 12345L, 2048), ("biomes777", 3, 777L, 512), ("hills777", 1, 777L, 512) })
		{
			if (only != null && only != name) continue;
			var sw = System.Diagnostics.Stopwatch.StartNew();
			EarthPlan plan = null; WorldGen wg = null; int wx = size, wz = size;
			if (gen == 4) plan = new EarthPlan(seed, size, World.EarthRoom);
			else if (gen == 3) { var w = new World(seed, 3, 192, size, 1, 0); wg = w.Gen; wx = World.WX; wz = World.WZ; }
			var sl = new SeasonLook(new Weather(seed, gen, wx, wz, plan, wg), gen == 4, wz);
			if (args.Contains("--savannaspot") && plan != null)
			{   // (for pictures: savanna cells in their dry season at clock 22200, the driest first)
				var w = sl.W; var spots = new List<(int dry, int x, int z, string b)>();
				for (int cz = 0; cz < w.CellsZ; cz++) for (int cx = 0; cx < w.CellsX; cx++)
				{
					int bx = 32 * cx + 16, bz = 32 * cz + 16, b = plan.Biome[(bz / plan.Cell) * plan.N + bx / plan.Cell];
					if (b == EarthPlan.Savanna) spots.Add((sl.At(cx, cz, Weather.Minute(22200)).Dry, bx, bz, EarthPlan.BiomeNames[b]));
				}
				foreach (var s in spots.OrderByDescending(s => s.dry).Take(12)) GD.Print($"SAVANNASPOT {name} {s.x},{s.z} DRY={s.dry} {s.b}");
				continue;
			}
			SeasonLines(name, sl, wx, wz, lines);
			GD.Print($"(seasontest {name}: {sw.ElapsedMilliseconds} ms)");
		}
		if (outPath != null) System.IO.File.WriteAllText(outPath, string.Join("\n", lines) + "\n");
		else foreach (var l in lines) GD.Print(l);
	}
	static void SeasonLines(string name, SeasonLook sl, int wx, int wz, List<string> outl)
	{
		static uint Fnv(uint h, long v) => unchecked((h ^ (uint)(int)v) * 16777619);
		static string Hex(uint h) => h.ToString("x8");
		var ic = CultureInfo.InvariantCulture; var w = sl.W; int nx = w.CellsX, nz = w.CellsZ, C = w.CellSize;
		static string Fields(SeasonLook.Shares s) => $"d={s.D} half={(s.Rising ? "R" : "F")} Ts={s.Ts} Tn={s.Tn} COL={s.Col} BARE={s.Bare} PALE={s.Pale} LITTER={s.Litter} STRAW={s.Straw} DRY={s.Dry} FROST={s.Frost} CHERRY={s.Cherry} ORANGE={s.Orange} JUNIPER={s.Juniper}";
		string Line(string kind, int x, int z, double c)
		{
			long M = Weather.Minute(c);
			var s = sl.At((int)Weather.FDiv(x, C), (int)Weather.FDiv(z, C), M);
			return $"{kind} {name} x={x} z={z} c={c.ToString("F1", ic)} M={M} {Fields(s)}";
		}
		for (int j = 0; j < 12; j++)
		{
			int x = (397 * j + 64) % wx, z = (263 * j + 96) % wz;
			foreach (double c in new[] { 0, 240, 1499.5, 2399.9, 8200, 22200, 52200, 72123, 129634 }) outl.Add(Line("SEASONLOOK", x, z, c));
		}
		for (int d = 0; d < 24; d++) foreach (int c in new[] { 2400 * d + 180, 2400 * d + 1200 }) outl.Add(Line("SEASONYEAR", wx / 2, wz / 2, c));
		uint h = 2166136261;
		for (int k = 0; k < 24; k++) for (int j = 0; j < 16; j++) for (int i = 0; i < 16; i++)
		{
			var s = sl.At((int)Weather.FDiv(i * nx, 16), (int)Weather.FDiv(j * nz, 16), (long)Math.Floor((2460 * k + 37.5) / 60));
			foreach (long v in new long[] { s.Ts, s.Tn, s.Col, s.Bare, s.Pale, s.Litter, s.Straw, s.Dry, s.Frost, s.Cherry, s.Orange, s.Juniper }) h = Fnv(h, v);
		}
		outl.Add($"SEASONHASH {name} {Hex(h)}");
		// the blocks: a dropping family's leaf, frost, litter and the two kinds of flowers, at y = 100
		var spots = new[] { (wx / 2, wz / 2), (wx / 4, wz / 4), (3 * wx / 4, 3 * wz / 4) };
		var clocks = new[] { 36780, 50430, 5580, 22140 };
		(SeasonLook.Blended b, int u, int hf, int hl, int o, int leaf, bool frost, bool litter, bool bloom, bool gentian) Col(Func<int, int, SeasonLook.Shares> sh, int x, int z)
		{
			var b = sl.BlendAt(x, z, sh);
			int u = sl.Hash(x, 100, z, SeasonLook.SaltLeaf), hf = sl.Hash(x, 100, z, SeasonLook.SaltFrost), hl = sl.Hash(x, 100, z, SeasonLook.SaltLitter), o = SeasonLook.BloomOffset(sl.Hash(x, 100, z, SeasonLook.SaltBloom));
			return (b, u, hf, hl, o, SeasonLook.LeafState(u, b.Bare, b.Col, b.Pale), b.Frost > hf, b.Litter > hl, SeasonLook.InBloom(128, b.Ts, o), SeasonLook.InBloom(80, b.Ts, o));
		}
		for (int sp = 0; sp < 3; sp++)
			foreach (int c in clocks)
			{
				var sh = sl.Minute(Weather.Minute(c)); var (sx, sz) = spots[sp];
				h = 2166136261; var leaf = new int[4]; int nf = 0, nl = 0, nb = 0, ng = 0;
				for (int j = 0; j < 64; j++) for (int i = 0; i < 64; i++)
				{
					var q = Col(sh, sx - 32 + i, sz - 32 + j);
					h = Fnv(h, q.leaf + 4 * (q.frost ? 1 : 0) + 8 * (q.litter ? 1 : 0) + 16 * (q.bloom ? 1 : 0) + 32 * (q.gentian ? 1 : 0));
					leaf[q.leaf]++; if (q.frost) nf++; if (q.litter) nl++; if (q.bloom) nb++; if (q.gentian) ng++;
				}
				outl.Add($"DRAWHASH {name} spot={sp} c={c} {Hex(h)} leaf={leaf[0]},{leaf[1]},{leaf[2]},{leaf[3]} frost={nf} litter={nl} bloom={nb} gentian={ng}");
			}
		foreach (int c in clocks)
		{
			var sh = sl.Minute(Weather.Minute(c)); var (sx, sz) = spots[0];
			for (int k = -4; k <= 4; k++)
			{
				int x = sx + 7 * k, z = sz + 5 * k; var q = Col(sh, x, z);
				outl.Add($"DRAWCOL {name} x={x} z={z} c={c} Tsb={q.b.Ts} COLb={q.b.Col} BAREb={q.b.Bare} PALEb={q.b.Pale} LITTERb={q.b.Litter} FROSTb={q.b.Frost} u={q.u} hf={q.hf} hl={q.hl} o={q.o} leaf={q.leaf} frost={(q.frost ? 1 : 0)} litter={(q.litter ? 1 : 0)} bloom={(q.bloom ? 1 : 0)} gentian={(q.gentian ? 1 : 0)}");
			}
		}
	}
	// (test, --drawcheck in a windowed run) the block shader against the whole-number rules: for the DRAWHASH spots and clocks of
	// the four test worlds, a quad per column drawn by a copy of the shader whose fragment shows what it picked (leaf state, frost,
	// litter, a flower out of bloom), seen from above at a pixel per column; the pixels give DRAWHASH lines, which must equal the
	// ones worked out on the CPU (= web's). Then it quits.
	bool drawChecked;
	async void DrawCheck()
	{
		string src = GD.Load<Shader>("res://src/blocks.gdshader").Code; int fi = src.IndexOf("void fragment()");
		var sh = new Shader { Code = src[..fi].Replace("cull_back", "cull_disabled")
			+ "void fragment() {\n\tint st = v_pic != vec2(0.0) ? 3 : v_rec == 4 ? 1 : v_rec > 0 ? 2 : 0;\n"
			+ "\tALBEDO = vec3(float(st & 1) + ((v_over & 2) != 0 ? 1.0 : 0.0), float(st >> 1), (v_over & 4) != 0 ? 1.0 : 0.0);\n}\n" };
		var mat = new ShaderMaterial { Shader = sh };
		foreach (var p in new[] { "atlas", "season_green", "atlas_rows", "season_tiles", "season_flower", "season_bloom_top" }) mat.SetShaderParameter(p, blockMat.GetShaderParameter(p));
		mat.SetShaderParameter("season_on", true);
		var vp = new SubViewport { Size = new Vector2I(64, 64), OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always, Msaa3D = Viewport.Msaa.Disabled };
		AddChild(vp);
		var c3 = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = 64, Near = 0.1f, Far = 100 }; vp.AddChild(c3);
		c3.LookAtFromPosition(new Vector3(32, 10, 32), new Vector3(32, 0, 32), new Vector3(0, 0, -1));   // (screen right +x, down +z)
		var mi = new MeshInstance3D { MaterialOverride = mat }; vp.AddChild(mi);
		int leafTile = Blocks.B[2303].T[0], grassTile = Blocks.B[Blocks.Grass].T[1], flowerTile = Blocks.B[194].T[0];
		static uint Fnv(uint h, long v) => unchecked((h ^ (uint)(int)v) * 16777619);
		int same = 0, lines = 0; long diffCols = 0;
		foreach (var (name, gen, seed, size) in new[] { ("earth777", 4, 777L, 1024), ("earth12345", 4, 12345L, 2048), ("biomes777", 3, 777L, 512), ("hills777", 1, 777L, 512) })
		{
			EarthPlan plan = null; WorldGen wg = null; int wx = size, wz = size;
			if (gen == 4) plan = new EarthPlan(seed, size, World.EarthRoom);
			else if (gen == 3) { var w = new World(seed, 3, 192, size, 1, 0); wg = w.Gen; wx = World.WX; wz = World.WZ; }
			var sl = new SeasonLook(new Weather(seed, gen, wx, wz, plan, wg), gen == 4, wz); var wt = sl.W;
			var cpu = new List<string>(); SeasonLines(name, sl, wx, wz, cpu); cpu = cpu.Where(l => l.StartsWith("DRAWHASH ")).ToList();
			var spots = new[] { (wx / 2, wz / 2), (wx / 4, wz / 4), (3 * wx / 4, 3 * wz / 4) };
			int nx = wt.CellsX, nz = wt.CellsZ; var img = Image.CreateEmpty(3 * nx, nz, false, Image.Format.Rgbaf); ImageTexture tex = null;
			for (int sp = 0; sp < 3; sp++)
				foreach (int c in new[] { 36780, 50430, 5580, 22140 })
				{
					long M = Weather.Minute(c);
					for (int j = 0; j < nz; j++) for (int i = 0; i < nx; i++)
					{
						var s = sl.At(i, j, M);
						img.SetPixel(3 * i, j, new Color(s.Col, s.Bare, s.Pale, s.Litter)); img.SetPixel(3 * i + 1, j, new Color(s.Straw, s.Dry, s.Frost, s.Ts)); img.SetPixel(3 * i + 2, j, new Color(s.Cherry, s.Orange, s.Juniper, 0));
					}
					if (tex == null) tex = ImageTexture.CreateFromImage(img); else tex.Update(img);
					mat.SetShaderParameter("season_cells", tex); mat.SetShaderParameter("season_box", new Vector4I(0, 0, nx, nz)); mat.SetShaderParameter("season_world", new Vector2I(nx, nz));
					var (sx, sz) = spots[sp];
					// 4 passes: a red leaf (with frost), a grass top (litter), a bloom-128 flower, a bloom-80 flower
					var got = new int[4][];
					var passes = new (int tile, Func<int, int, (int code, int hash)> f)[]
					{
						(leafTile, (x, z) => (SeasonLook.Red | ChunkMesher.FrostBit, sl.Hash(x, 100, z, SeasonLook.SaltLeaf) + 1024 * sl.Hash(x, 100, z, SeasonLook.SaltFrost))),
						(grassTile, (x, z) => (ChunkMesher.LitterBit, sl.Hash(x, 100, z, SeasonLook.SaltFrost) + 1024 * sl.Hash(x, 100, z, SeasonLook.SaltLitter))),
						(flowerTile, (x, z) => (ChunkMesher.FlowerBit, sl.Hash(x, 100, z, SeasonLook.SaltBloom) + 1024 * 128)),
						(flowerTile, (x, z) => (ChunkMesher.FlowerBit, sl.Hash(x, 100, z, SeasonLook.SaltBloom) + 1024 * 80)),
					};
					for (int pass = 0; pass < 4; pass++)
					{
						mi.Mesh = CheckQuads(sx, sz, passes[pass].tile, passes[pass].f);
						for (int f = 0; f < 3; f++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
						var shot = vp.GetTexture().GetImage(); got[pass] = new int[4096];
						for (int j = 0; j < 64; j++) for (int i = 0; i < 64; i++) { var px = shot.GetPixel(i, j); got[pass][j * 64 + i] = (px.R > 0.5f ? 1 : 0) | (px.G > 0.5f ? 2 : 0) | (px.B > 0.5f ? 4 : 0); }
					}
					uint h = 2166136261; var leaf = new int[4]; int nf = 0, nl = 0, nb = 0, ng = 0;
					for (int k = 0; k < 4096; k++)
					{
						int st = got[0][k] & 3; bool fr = (got[0][k] & 4) != 0, li = (got[1][k] & 1) != 0, bl = (got[2][k] & 3) == 0, ge = (got[3][k] & 3) == 0;
						h = Fnv(h, st + 4 * (fr ? 1 : 0) + 8 * (li ? 1 : 0) + 16 * (bl ? 1 : 0) + 32 * (ge ? 1 : 0));
						leaf[st]++; if (fr) nf++; if (li) nl++; if (bl) nb++; if (ge) ng++;
					}
					string line = $"DRAWHASH {name} spot={sp} c={c} {h:x8} leaf={leaf[0]},{leaf[1]},{leaf[2]},{leaf[3]} frost={nf} litter={nl} bloom={nb} gentian={ng}";
					bool ok = cpu.Contains(line); lines++; if (ok) same++;
					GD.Print($"DRAWCHECK {(ok ? "SAME" : "DIFFERS")} {line}");
				}
		}
		GD.Print($"DRAWCHECK done: {same} of {lines} GPU lines the same as the CPU's DRAWHASH lines");
		GetTree().Quit();
	}
	static ArrayMesh CheckQuads(int sx, int sz, int tile, Func<int, int, (int code, int hash)> f)
	{
		int n = 4096; var pos = new Vector3[4 * n]; var uv = new Vector2[4 * n]; var uv2 = new Vector2[4 * n]; var col = new Color[4 * n]; var cu = new float[16 * n]; var ind = new int[6 * n];
		var tuv = Atlas.UV(tile, 0.5f, 0.5f);
		for (int j = 0; j < 64; j++) for (int i = 0; i < 64; i++)
		{
			int k = j * 64 + i, b = 4 * k; var (code, hash) = f(sx - 32 + i, sz - 32 + j);
			pos[b] = new Vector3(i, 0, j); pos[b + 1] = new Vector3(i + 1, 0, j); pos[b + 2] = new Vector3(i, 0, j + 1); pos[b + 3] = new Vector3(i + 1, 0, j + 1);
			for (int q = 0; q < 4; q++) { uv[b + q] = tuv; uv2[b + q] = new Vector2(0, 1); col[b + q] = new Color(1, 1, 1, 1); cu[4 * (b + q)] = sx - 32 + i; cu[4 * (b + q) + 1] = sz - 32 + j; cu[4 * (b + q) + 2] = code; cu[4 * (b + q) + 3] = hash; }
			ind[6 * k] = b; ind[6 * k + 1] = b + 1; ind[6 * k + 2] = b + 2; ind[6 * k + 3] = b + 2; ind[6 * k + 4] = b + 1; ind[6 * k + 5] = b + 3;
		}
		var arr = new Godot.Collections.Array(); arr.Resize((int)Mesh.ArrayType.Max);
		arr[(int)Mesh.ArrayType.Vertex] = pos; arr[(int)Mesh.ArrayType.TexUV] = uv; arr[(int)Mesh.ArrayType.TexUV2] = uv2; arr[(int)Mesh.ArrayType.Color] = col;
		arr[(int)Mesh.ArrayType.Custom0] = cu; arr[(int)Mesh.ArrayType.Index] = ind;
		var m = new ArrayMesh();
		m.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arr, null, null, (Mesh.ArrayFormat)((long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom0Shift));
		return m;
	}
	// (test, --mixtest: the mixed games' SEASONNOW lines, the same as web's) the seasons' looks at the world's middle for the
	// minutes M0 - 1 .. M0 + 1 round the shared clock: the middle cell's SEASONLOOK fields, then the DRAWHASH maths over the 64 x 64
	// columns round it at y 100; and SEASONDRAWN (not compared between editions): the minute the block shader was last given
	SeasonLook mixSeason;
	void SeasonNowLines(Weather w)
	{
		if (mixSeason == null || mixSeason.W != w) mixSeason = new SeasonLook(w);
		var sl = mixSeason; int x = World.WX / 2, z = World.WZ / 2, C = w.CellSize; long M0 = Weather.Minute(sky.Clock);
		static uint Fnv(uint h, long v) => unchecked((h ^ (uint)(int)v) * 16777619);
		for (long M = M0 - 1; M <= M0 + 1; M++)
		{
			var s = sl.At((int)Weather.FDiv(x, C), (int)Weather.FDiv(z, C), M); var sh = sl.Minute(M);
			uint h = 2166136261; var leaf = new int[4]; int nf = 0, nl = 0, nb = 0, ng = 0;
			for (int j = 0; j < 64; j++) for (int i = 0; i < 64; i++)
			{
				int bx = x - 32 + i, bz = z - 32 + j; var b = sl.BlendAt(bx, bz, sh);
				int u = sl.Hash(bx, 100, bz, SeasonLook.SaltLeaf), hf = sl.Hash(bx, 100, bz, SeasonLook.SaltFrost), hl = sl.Hash(bx, 100, bz, SeasonLook.SaltLitter), o = SeasonLook.BloomOffset(sl.Hash(bx, 100, bz, SeasonLook.SaltBloom));
				int st = SeasonLook.LeafState(u, b.Bare, b.Col, b.Pale); bool fr = b.Frost > hf, li = b.Litter > hl, bl = SeasonLook.InBloom(128, b.Ts, o), ge = SeasonLook.InBloom(80, b.Ts, o);
				h = Fnv(h, st + 4 * (fr ? 1 : 0) + 8 * (li ? 1 : 0) + 16 * (bl ? 1 : 0) + 32 * (ge ? 1 : 0));
				leaf[st]++; if (fr) nf++; if (li) nl++; if (bl) nb++; if (ge) ng++;
			}
			GD.Print($"SEASONNOW M={M} x={x} z={z} d={s.D} half={(s.Rising ? "R" : "F")} Ts={s.Ts} Tn={s.Tn} COL={s.Col} BARE={s.Bare} PALE={s.Pale} LITTER={s.Litter} STRAW={s.Straw} DRY={s.Dry} FROST={s.Frost} CHERRY={s.Cherry} ORANGE={s.Orange} JUNIPER={s.Juniper} draw={h:x8} leaf={leaf[0]},{leaf[1]},{leaf[2]},{leaf[3]} frost={nf} litter={nl} bloom={nb} gentian={ng}");
		}
		GD.Print($"SEASONDRAWN M={(seasonMinute == long.MinValue ? -1 : seasonMinute)} clockM={M0} gpu={(seasonMinute != long.MinValue && !SeasonsOff ? 1 : 0)}");
	}
}
