using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;

namespace Cubeland;

// (Beta 0.1.6.3) Earthlike's clouds: a cloud field per weather cell and game minute, read from the weather (Weather.cs) and the
// plan's land and wind, in whole numbers, the same as the web version (web's cloud rules). Each cell has a main layer (base B,
// top T, cover C, ramp K: heaps, the deck, the rain layer, storm towers) and a low one (LB, LT, LC: valley fog or a cap on a
// summit). The drawn clouds are 8 x 8-block columns drifting with the weather, each blended from the 4 nearest cells and eased
// minute to minute, shown where a noise is under the cover, in 4-block layers. Heights are "shown": blocks above the sea.
public sealed class CloudField
{
	static CloudNumbers N => Nums.N.CLOUDS;
	static WeatherNumbers WN => Nums.N.WEATHER;
	readonly Weather w; readonly EarthPlan plan; readonly int size, ncx, ncz;
	readonly int[] el, elmax, up; readonly bool[] read;
	public CloudField(Weather weather, EarthPlan plan)
	{
		w = weather; this.plan = plan; size = plan.Size; ncx = w.CellsX; ncz = w.CellsZ;
		el = new int[ncx * ncz]; elmax = new int[ncx * ncz]; up = new int[ncx * ncz]; read = new bool[ncx * ncz];
	}
	static long FDiv(long a, long b) => Weather.FDiv(a, b);
	static long Rnd(double v) => (long)Math.Floor(v + 0.5);
	static long Clamp(long v, long lo, long hi) => v < lo ? lo : v > hi ? hi : v;
	static long Lerp(long a, long b, long t) => a + FDiv((b - a) * t, 4096);
	static long Sw(long f) => FDiv(f * f * (768 - 2 * f), 4096);
	static long Dome(long x) => 1024 - FDiv((1024 - x) * (1024 - x), 1024);
	static long Soft(long x) => FDiv(FDiv(x * x, 1024) * (3072 - 2 * x), 1024);   // (a smoothstep, 0-1024)

	// ---- each cell's ground: EL (the plan's height at the middle), ELMAX (the highest ground in a 4 x 4 sample), UP (how much
	// the year's wind climbs to reach it) ----
	public (int el, int elmax, int up) Ground(int cx, int cz)
	{
		cx = Math.Clamp(cx, 0, ncx - 1); cz = Math.Clamp(cz, 0, ncz - 1); int i = cz * ncx + cx;
		if (!read[i])
		{
			int mx = 32 * cx + 16, mz = 32 * cz + 16;
			long e = Rnd(plan.At(plan.Elev, mx, mz)), top = long.MinValue;
			for (int b = 0; b < 4; b++) for (int a = 0; a < 4; a++)
				top = Math.Max(top, plan.GroundAt(Math.Clamp(32 * cx + 4 + 8 * a, 0, size - 1), Math.Clamp(32 * cz + 4 + 8 * b, 0, size - 1)) - plan.Room);
			var (w0, w1) = plan.WindAt(mx, mz, 0); double l = Math.Sqrt(w0 * w0 + w1 * w1); long eu = e;
			if (l >= N.lift.still) { long dx = Rnd(N.lift.reach * w0 / l), dz = Rnd(N.lift.reach * w1 / l); eu = Rnd(plan.At(plan.Elev, mx - dx, mz - dz)); }
			el[i] = (int)e; elmax[i] = (int)top; up[i] = (int)Clamp(e - eu, -N.lift.max, N.lift.max); read[i] = true;
		}
		return (el[i], elmax[i], up[i]);
	}

	// ---- a cell's cloud field in minute M: B, T, C, K, LB, LT, LC ----
	readonly Dictionary<long, int[]> cache = new();
	public int[] Field(int cx, int cz, long M)
	{
		cx = Math.Clamp(cx, 0, ncx - 1); cz = Math.Clamp(cz, 0, ncz - 1);
		long key = (M * 4096 + cz) * 4096 + cx;
		if (cache.TryGetValue(key, out var hit)) return hit;
		if (cache.Count > 200000) cache.Clear();
		var r = w.AtCell(cx, cz, M); var cl = w.Climate(cx, cz); var (e, emax, u) = Ground(cx, cz);
		long hu = cl.hu, dry = 1024 - hu, R = r.R, W = r.W, p = r.P, G = Math.Max(e, 0);
		long cloud = Th(WN.cloudAt, p);
		var (k, south) = Sky.PlaceOf(true, 32 * cz + 16, size);   // (as the weather's own reading: Earthlike worlds are square)
		int part = Sky.PartOf(Sky.Fraction(60.0 * M, k, south));
		int kind = r.Kind; long B, T, C, K;
		switch (kind)
		{
			case Weather.Cloudy:
				C = N.deck.cover[0] + FDiv(N.deck.cover[1] * R, 1024); B = Math.Max(G + N.deck.ground, N.deck.@base[0] + FDiv(N.deck.@base[1] * dry, 1024));
				T = B + N.deck.thick[0] + FDiv(N.deck.thick[1] * R, 1024); K = N.deck.ramp; break;
			case Weather.Rain: case Weather.Snow: case Weather.Blizzard: case Weather.Thunder:
				C = N.rain.cover[0] + FDiv(N.rain.cover[1] * R, 1024);
				B = kind == Weather.Blizzard ? Math.Max(G + N.blizzard.ground, N.blizzard.@base[0] + FDiv(N.blizzard.@base[1] * dry, 1024))
					: Math.Max(G + N.rain.ground, N.rain.@base[0] + FDiv(N.rain.@base[1] * dry, 1024));
				if (kind == Weather.Thunder) { T = N.storm.top[0] + FDiv(N.storm.top[1] * R, 1024); K = N.storm.ramp; }
				else { T = B + N.rain.thick[0] + FDiv(N.rain.thick[1] * R, 1024); K = N.rain.ramp; }
				break;
			default:   // clear, fog, sand: fair-weather heaps
				long t = Clamp(W - cloud + N.heaps.near, 0, N.heaps.near);
				C = FDiv(FDiv(FDiv(N.heaps.cover * t, N.heaps.near) * (N.heaps.dry[0] + FDiv(N.heaps.dry[1] * hu, 1024)), 1024) * N.heapDay[part], 1024);
				B = G + N.heaps.@base[0] + FDiv(N.heaps.@base[1] * dry, 1024); T = B + N.heaps.thick[0] + FDiv(N.heaps.thick[1] * hu, 1024); K = N.heaps.ramp; break;
		}
		if (kind != Weather.Thunder)
		{   // uplift: wind climbing a slope thickens the cloud and lowers its base, coming down thins it
			C = Clamp(C + FDiv(Clamp(N.lift.cover * u, -N.lift.coverMax, N.lift.coverMax) * hu, 1024), 0, 1024);
			B = Math.Max(G + N.lift.floor, B - Clamp(FDiv(u, 2), -N.lift.@base, N.lift.@base));
		}
		T = Math.Max(T, B + 4);
		long LB = G - N.fog.below, LT = G + N.fog.above, LC = 0;
		if (kind == Weather.Fog) LC = Math.Min(1024, N.fog.cover + FDiv(R, 2));
		else if (hu >= N.cap.humid && emax >= N.cap.min && emax >= B - N.cap.near &&
			(kind is Weather.Cloudy or Weather.Rain or Weather.Snow or Weather.Blizzard or Weather.Thunder || kind == Weather.Clear && W > cloud - N.cap.clearNear))
		{ LB = emax - N.cap.below; LT = emax + N.cap.above; LC = N.cap.cover[0] + FDiv(N.cap.cover[1] * hu, 1024); }
		var f = new[] { (int)B, (int)T, (int)C, (int)K, (int)LB, (int)LT, (int)LC };
		cache[key] = f; return f;
	}
	static long Th(int[] t, long p) { int j = (int)(p >> 6), f = (int)(p & 63); return j >= 16 ? t[16] : t[j] + FDiv((long)(t[j + 1] - t[j]) * f, 64); }

	// ---- the columns ----
	public struct Col { public int V, C, Yb, Yt, Lv, LC, Lyb, Lyt, B, LT, T, K; }   // (B, LT: the blended field's main base and low top)
	public Col Column(long qx, long qz, long S)
	{
		long M = FDiv(S, 60), u = S - 60 * M, dx16 = WN.drift[0] * S, dz16 = WN.drift[1] * S;
		long xm = FDiv(128 * qx + dx16, 16) + 4, zm = FDiv(128 * qz + dz16, 16) + 4;
		long gx = xm - 16, gz = zm - 16, c0 = FDiv(gx, 32), r0 = FDiv(gz, 32), fx = gx - 32 * c0, fz = gz - 32 * r0;
		long[] At(long m)
		{
			int[] a = Field((int)c0, (int)r0, m), b = Field((int)c0 + 1, (int)r0, m), c = Field((int)c0, (int)r0 + 1, m), d = Field((int)c0 + 1, (int)r0 + 1, m);
			var v = new long[7];
			for (int i = 0; i < 7; i++) v[i] = FDiv((a[i] * (32 - fx) + b[i] * fx) * (32 - fz) + (c[i] * (32 - fx) + d[i] * fx) * fz, 1024);
			return v;
		}
		long[] v0 = At(M), v1 = At(M + 1), f = new long[7];
		for (int i = 0; i < 7; i++) f[i] = v0[i] + FDiv((v1[i] - v0[i]) * u, 60);
		long B = f[0], T = f[1], C = f[2], K = f[3], LB = f[4], LT = f[5], LC = f[6];
		long VN(int s, long L)
		{   // (a smooth noise over a lattice L columns wide)
			long lx = FDiv(qx, L), lz = FDiv(qz, L), wx = Sw(FDiv(256 * (qx - L * lx), L)), wz = Sw(FDiv(256 * (qz - L * lz), L));
			return Lerp(Lerp(w.H10(lx, lz, s), w.H10(lx + 1, lz, s), wx), Lerp(w.H10(lx, lz + 1, s), w.H10(lx + 1, lz + 1, s), wx), wz);
		}
		long v = FDiv(3 * VN(7330, 4) + VN(7331, 2), 4), lv = FDiv(3 * VN(7332, 4) + VN(7333, 2), 4), bumps = VN(7334, 2), size = VN(7335, 8);
		var col = new Col { V = (int)v, C = (int)C, Lv = (int)lv, LC = (int)LC, Yb = -1, Yt = -1, Lyb = -1, Lyt = -1, B = (int)B, LT = (int)LT, T = (int)T, K = (int)K };
		if (v < C)
		{
			// (cloud draft 3) d: the edge's ramp, e: domed; h: a slower reading for the tops' mounds; fl: thick decks' flat top;
			// p: the share of the height; then the size noise, small bumps faded out at the edges, and the base rising where it's thin
			var P = N.puff;
			long d = Math.Min(1024, FDiv((C - v) * 1024, Math.Max(1, K))), e = Dome(d);
			long h = Math.Min(1024, FDiv((C - v) * 1024, Math.Max(Math.Max(1, K), FDiv(C * P.crown, 1024))));
			long fl = FDiv(P.floor[1] * Math.Max(0, Math.Min(1024, FDiv((C - P.floor[0]) * 1024, 1024 - P.floor[0]))), 1024);
			long p = FDiv(fl * e + (1024 - fl) * Dome(h), 1024);
			long sz = P.size[0] + FDiv(P.size[1] * size, 1024);
			long top = B + 4 + FDiv(FDiv((T - B - 4) * p, 1024) * sz, 1024);
			top += FDiv(FDiv((bumps - 512) * Math.Min(P.bump[1], FDiv((top - B) * P.bump[0], 1024)), 512) * e, 1024);
			long yb = 4 * FDiv(B + FDiv(FDiv(FDiv((top - B) * P.under, 1024) * (1024 - p), 1024) * (1024 - fl), 1024), 4);
			// (cloud draft 3b, 3c) thunderstorms: a deck top at Q.deck of the height, eased in over Q.edge from the edge, broad
			// round mounds rising over it where a wide noise is under Q.peak, with their own small bumps; blended in by the ramp K
			var Q = P.storm;
			long sa = Math.Max(0, Math.Min(1024, FDiv((K - Q.ramp[0]) * 1024, Q.ramp[1] - Q.ramp[0])));
			if (sa > 0)
			{
				long eb = Soft(Math.Min(1024, FDiv((C - v) * 1024, Math.Max(1, Q.edge))));
				long us = VN(7336, Q.lattice), mk = Math.Max(0, FDiv((Q.peak - us) * 1024, Q.peak));
				long tb = B + 4 + FDiv(FDiv(FDiv((T - B - 4) * eb, 1024) * (Q.deck + FDiv((1024 - Q.deck) * Soft(mk), 1024)), 1024) * sz, 1024);
				tb += FDiv(FDiv((bumps - 512) * Math.Min(Q.bump[1], FDiv((tb - B) * Q.bump[0], 1024)), 512) * eb, 1024);
				top += FDiv((tb - top) * sa, 1024);
			}
			col.Yb = (int)yb; col.Yt = (int)Math.Max(yb + 4, 4 * FDiv(top + 3, 4));
		}
		if (lv < LC)
		{
			long lr = Math.Min(1024, FDiv((LC - lv) * 1024, N.lowRamp)), ltop = LB + 4 + FDiv((LT - LB - 4) * lr, 1024);
			long lyb = 4 * FDiv(LB, 4); col.Lyb = (int)lyb; col.Lyt = (int)Math.Max(lyb + 4, 4 * FDiv(ltop + 3, 4));
		}
		return col;
	}

	// ---- (the mixed games' check line, agreed with web) at the minute's start S: the column over the world's middle, a hash of
	// the 8 x 8 cells' fields round it, and the nearest new and full moon middles; "none" for the clouds outside Earthlike worlds
	public static string NowLine(CloudField cf, int wx, int wz, double clock, long seed)
	{
		long S = 60 * (long)Math.Floor(clock / 60), M = S / 60; var (nw, fl) = Sky.MidsNear(S, seed); string cl = "none";
		if (cf != null)
		{
			var (qx, qz) = CloudsLook.ColumnAt(wx / 2, wz / 2, S); var col = cf.Column(qx, qz, S);
			int c0x = (int)FDiv(wx / 2, 32) - 4, c0z = (int)FDiv(wz / 2, 32) - 4; uint ch = 2166136261;
			for (int j = 0; j < 8; j++) for (int i = 0; i < 8; i++) foreach (int v in cf.Field(c0x + i, c0z + j, M)) ch = unchecked((ch ^ (uint)v) * 16777619);
			cl = $"{qx},{qz} {col.Yb} {col.Yt} {col.Lyb} {col.Lyt} {ch:x8}";
		}
		return $"CLOUDNOW {M} {cl} SKY {nw} {fl}";
	}
	// (testing: --stormtest, cloud draft 3b) web's one-off check over a natural storm: earth777 at S 48630, the 64 x 64 columns
	// from 32 before the one holding block (269, 797) (STORMHASH: yb, yt, lyb, lyt as COLHASH; shown = a main layer, stormy =
	// the blended K over 256) and 9 columns every 4th east-west through it (STORMCOL)
	public static void StormTest()
	{
		static uint Fnv(uint h, long v) => unchecked((h ^ (uint)(int)v) * 16777619);
		var plan = new EarthPlan(777, 1024, World.EarthRoom); var cf = new CloudField(new Weather(777, 4, 1024, 1024, plan, null), plan);
		long S = 48630; var (qx, qz) = CloudsLook.ColumnAt(269, 797, S); long qx0 = qx - 32, qz0 = qz - 32;
		uint h = 2166136261; int shown = 0, stormy = 0;
		for (int b = 0; b < 64; b++) for (int a = 0; a < 64; a++)
		{
			var col = cf.Column(qx0 + a, qz0 + b, S);
			if (col.Yt != -1) shown++; if (col.K > 256) stormy++;
			h = Fnv(Fnv(Fnv(Fnv(h, col.Yb), col.Yt), col.Lyb), col.Lyt);
		}
		GD.Print($"STORMHASH earth777 S={S} qx0={qx0} qz0={qz0} shown={shown} stormy={stormy} {h:x8}");
		for (int j = -4; j <= 4; j++)
		{
			var c = cf.Column(qx + 4 * j, qz, S);
			GD.Print($"STORMCOL earth777 qx={qx + 4 * j} qz={qz} S={S} v={c.V} C={c.C} K={c.K} B={c.B} T={c.T} yb={c.Yb} yt={c.Yt}");
		}
	}
	// (testing: --cloudnowtest) the line for earth777 and a Biomes world (777, 512) at 3 clocks, as web's sample lines
	public static void CloudNowTest()
	{
		var plan = new EarthPlan(777, 1024, World.EarthRoom); var cf = new CloudField(new Weather(777, 4, 1024, 1024, plan, null), plan);
		foreach (double c in new[] { 0, 8230.5, 52203 }) GD.Print($"earth777 clock {c.ToString(CultureInfo.InvariantCulture)}: {NowLine(cf, 1024, 1024, c, 777)}");
		foreach (double c in new[] { 0, 8230.5, 52203 }) GD.Print($"biomes777 clock {c.ToString(CultureInfo.InvariantCulture)}: {NowLine(null, 512, 512, c, 777)}");
	}

	// ---- (testing: --cloudtest) the same lines as the web version's window.__cloudLines(name) ----
	public static void CloudTest()
	{
		var ic = CultureInfo.InvariantCulture;
		static uint Fnv(uint h, long v) => unchecked((h ^ (uint)(int)v) * 16777619);
		foreach (var (name, seed, size) in new[] { ("earth777", 777L, 1024), ("earth12345", 12345L, 2048) })
		{
			var sw = System.Diagnostics.Stopwatch.StartNew();
			var plan = new EarthPlan(seed, size, World.EarthRoom); var wt = new Weather(seed, 4, size, size, plan, null); var cf = new CloudField(wt, plan);
			int nx = wt.CellsX, nz = wt.CellsZ; uint h = 2166136261;
			for (int cz = 0; cz < nz; cz++) for (int cx = 0; cx < nx; cx++) { var g = cf.Ground(cx, cz); h = Fnv(Fnv(Fnv(h, g.el), g.elmax), g.up); }
			GD.Print($"CLOUDGRID {name} {nx}x{nz} {h:x8}");
			for (int j = 0; j < 12; j++)
			{
				int x = (397 * j + 64) % size, z = (263 * j + 96) % size, cx = (int)FDiv(x, 32), cz = (int)FDiv(z, 32);
				foreach (double c in new[] { 0, 240, 1499.5, 2399.9, 8200, 22200, 52200, 72123, 129634 })
				{
					long M = Weather.Minute(c); var g = cf.Ground(cx, cz); var r = wt.AtCell(cx, cz, M); var f = cf.Field(cx, cz, M);
					GD.Print($"CLOUD {name} x={x} z={z} c={c.ToString("F1", ic)} M={M} EL={g.el} ELMAX={g.elmax} UP={g.up} kind={r.Kind} R={r.R} B={f[0]} T={f[1]} C={f[2]} K={f[3]} LB={f[4]} LT={f[5]} LC={f[6]}");
				}
			}
			h = 2166136261;
			for (int k = 0; k < 24; k++) for (int j = 0; j < 16; j++) for (int i = 0; i < 16; i++)
				foreach (int v in cf.Field((int)FDiv(i * nx, 16), (int)FDiv(j * nz, 16), (long)Math.Floor((2460 * k + 37.5) / 60))) h = Fnv(h, v);
			GD.Print($"CLOUDHASH {name} {h:x8}");
			var spots = new[] { 0, 4, 8 }; var times = new long[] { 0, 8207, 52203 };
			foreach (int j in spots)
				foreach (long S in times)
				{
					int x = (397 * j + 64) % size, z = (263 * j + 96) % size;
					long qx = FDiv(16L * x - WN.drift[0] * S, 128), qz = FDiv(16L * z - WN.drift[1] * S, 128);
					foreach (var (a, b) in new[] { (0, 0), (1, 0), (0, 1), (1, 1) })
					{
						var col = cf.Column(qx + a, qz + b, S);
						GD.Print($"CLOUDCOL {name} qx={qx + a} qz={qz + b} S={S} v={col.V} C={col.C} yb={col.Yb} yt={col.Yt} lv={col.Lv} LC={col.LC} lyb={col.Lyb} lyt={col.Lyt}");
					}
				}
			h = 2166136261; int shown = 0, low = 0;
			foreach (int j in spots)
				foreach (long S in times)
				{
					int x = (397 * j + 64) % size, z = (263 * j + 96) % size;
					long qx = FDiv(16L * x - WN.drift[0] * S, 128), qz = FDiv(16L * z - WN.drift[1] * S, 128);
					for (int b = 0; b < 64; b++) for (int a = 0; a < 64; a++)
					{
						var col = cf.Column(qx + a, qz + b, S);
						if (col.Yt != -1) shown++; if (col.Lyt != -1) low++;
						h = Fnv(Fnv(Fnv(Fnv(h, col.Yb), col.Yt), col.Lyb), col.Lyt);
					}
				}
			GD.Print($"COLHASH {name} shown={shown} low={low} {h:x8}");
			GD.Print($"(cloudtest {name}: {sw.ElapsedMilliseconds} ms)");
		}
	}
}
