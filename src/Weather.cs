using System;
using System.Collections.Generic;
using Godot;

namespace Cubeland;

// (Beta 0.1.6.2) The weather. A pure function of the world's seed, the clock and the place: nothing about it is saved or sent, so
// every game (the host, its friends, either edition) works out the same rain, storms and bolts from the shared clock. Whole-number
// maths, the same bits as the web version (the two editions' "exact rules", draft 3). It changes once a game minute (the drawing
// eases between minutes). The world is split into weather cells (32 blocks), each with its own climate, read once and kept.
public sealed class Weather
{
	public const int Clear = 0, Cloudy = 1, Rain = 2, Snow = 3, Thunder = 4, Blizzard = 5, Fog = 6, Sand = 7;
	public static readonly string[] Names = { "clear", "cloudy", "rain", "snow", "thunder", "blizzard", "fog", "sand" };
	public static bool IsWet(int kind) => kind is Rain or Snow or Thunder or Blizzard;   // (rain or snow falling)
	public static bool Rains(int kind) => kind is Rain or Thunder;                       // (rain, which waters soil)
	static WeatherNumbers N => Nums.N.WEATHER;

	readonly long seed; readonly bool earth; readonly int gen, wx, wz, cell, ncx, ncz;
	readonly EarthPlan plan; readonly WorldGen wg;
	readonly int[] t0, sw, rn, se, hu; readonly byte[] flags;   // (flags: 1 sandy, 2 foggy, 4 read)
	public int CellsX => ncx; public int CellsZ => ncz; public int CellSize => cell;
	public bool Earth => earth; public int WorldZ => wz;   // (Beta 0.1.6.4: for the seasons' looks)

	// gen: 4 Earthlike (reads the plan), 3 Biomes (reads the generator's warmth and wetness), 1-2 Plateaus and Rolling hills
	public Weather(long seed, int gen, int worldX, int worldZ, EarthPlan plan, WorldGen wg)
	{
		this.seed = seed; this.gen = gen; earth = gen == 4; wx = worldX; wz = worldZ; this.plan = plan; this.wg = wg;
		cell = N.cell; ncx = (wx + cell - 1) / cell; ncz = (wz + cell - 1) / cell;
		if (N.lattice != 256) throw new InvalidOperationException("data/numbers.json WEATHER.lattice: the pattern's easing is worked out for 256");
		int n = ncx * ncz; t0 = new int[n]; sw = new int[n]; rn = new int[n]; se = new int[n]; hu = new int[n]; flags = new byte[n];
	}

	// ---- whole-number helpers, as the web version's ----
	public static long FDiv(long a, long b) => a >= 0 ? a / b : -((-a + b - 1) / b);   // floor(a / b), b > 0
	static int Imul(long a, int b) => unchecked((int)a * b);
	public uint H32(long x, long z, int s) => H32(seed, x, z, s);
	public static uint H32(long seed, long x, long z, int s)
	{   // (the land hash, WorldGen.Hash, as its unsigned 32-bit number)
		int h = unchecked(Imul(x, 374761393) + Imul(z, 668265263) + Imul(seed + s, 1442695041));
		h = Imul(h ^ (int)((uint)h >> 13), 1274126177);
		h ^= (int)((uint)h >> 16);
		return (uint)h;
	}
	public int H10(long x, long z, int s) => (int)(H32(x, z, s) >> 22);
	static long Tw(long u, long l) => FDiv(u * u * (3 * l - 2 * u) * 4096, l * l * l);
	static long Lerp(long a, long b, long w) => a + FDiv((b - a) * w, 4096);
	static long Sw(long f) => FDiv(f * f * (768 - 2 * f), 4096);
	static long Rnd(double v) => (long)Math.Floor(v + 0.5);
	static long Clamp(long v, long lo, long hi) => v < lo ? lo : v > hi ? hi : v;

	// ---- the climate of a weather cell (clamped into the world), read at its middle ----
	public (int t0, int sw, int rn, int se, int hu, bool sandy, bool foggy) Climate(int cx, int cz)
	{
		cx = Math.Clamp(cx, 0, ncx - 1); cz = Math.Clamp(cz, 0, ncz - 1); int i = cz * ncx + cx;
		if ((flags[i] & 4) == 0) Read(i, cx, cz);
		return (t0[i], sw[i], rn[i], se[i], hu[i], (flags[i] & 1) != 0, (flags[i] & 2) != 0);
	}
	void Read(int i, int cx, int cz)
	{
		int bx = cell * cx + cell / 2, bz = cell * cz + cell / 2; bool sandy = false, foggy = false;
		if (earth && plan != null)
		{
			var c = plan.ClimateAt(bx, bz);
			t0[i] = (int)Rnd(16 * c.temp); sw[i] = (int)Rnd(16 * c.swing); rn[i] = (int)Clamp(Rnd(1024 * c.rain), 0, 1024);
			se[i] = (int)Rnd(1024 * c.season); hu[i] = (int)Rnd(1024 * c.humid);
			int pc = Math.Clamp(bz / plan.Cell, 0, plan.N - 1) * plan.N + Math.Clamp(bx / plan.Cell, 0, plan.N - 1); int b = plan.Biome[pc];
			sandy = b is EarthPlan.HotWaste or EarthPlan.Desert or EarthPlan.DryScrub or EarthPlan.Badlands;
			foggy = b == EarthPlan.Swamp || plan.SubAt(bx, bz) == EarthPlan.FogCoast;
		}
		else if (gen == 3 && wg != null)
		{
			double w = wg.WarmthAt(bx, bz), r = wg.WetnessAt(bx, bz);
			t0[i] = (int)Rnd(16 * (80 * w - 30)); sw[i] = N.biomesSwing; rn[i] = (int)Clamp(Rnd(1024 * (r - 0.30) / 0.35), 0, 1024); se[i] = 0; hu[i] = rn[i];
			int b = wg.BiomeAt(bx, bz); sandy = b is WorldGen.Desert or WorldGen.Badlands; foggy = b == WorldGen.Swamp;
		}
		else { var h = N.hills; t0[i] = h[0]; sw[i] = h[1]; rn[i] = h[2]; se[i] = h[3]; hu[i] = h[4]; }
		flags[i] = (byte)(4 | (sandy ? 1 : 0) | (foggy ? 2 : 0));
	}

	// ---- the weather of a cell at game minute M ----
	public readonly struct Reading
	{
		public readonly int Kind, R, W, P, S, Tn, Lx, Lz;   // (Lx, Lz: the drifting pattern's lattice cell, for the storms and bolts)
		public Reading(int kind, int r, int w, int p, int s, int tn, int lx, int lz) { Kind = kind; R = r; W = w; P = p; S = s; Tn = tn; Lx = lx; Lz = lz; }
	}
	public static long Minute(double clock) => (long)Math.Floor(clock / 60);
	public Reading At(double x, double z, double clock) => AtCell((int)FDiv((long)Math.Floor(x), cell), (int)FDiv((long)Math.Floor(z), cell), Minute(clock));
	public Reading AtMinute(double x, double z, long m) => AtCell((int)FDiv((long)Math.Floor(x), cell), (int)FDiv((long)Math.Floor(z), cell), m);
	public long DriftX(long m) => FDiv((long)N.drift[0] * 60 * m, 16);
	public long DriftZ(long m) => FDiv((long)N.drift[1] * 60 * m, 16);
	// (Beta 0.1.7.0) the warmth alone, AtCell's tn to the bit, for winter (the snow's resets, freezing, icicles), and the cell's
	// half of the world (the place of its centre, as AtCell takes it)
	public long TnAt(int cx, int cz, long M)
	{
		cx = Math.Clamp(cx, 0, ncx - 1); cz = Math.Clamp(cz, 0, ncz - 1);
		var c = Climate(cx, cz);
		int bz = cell * cz + cell / 2;
		var (k, south) = Sky.PlaceOf(earth, bz, wz);
		long s = Sky.S1024(60.0 * M, south);
		int part = Sky.PartOf(Sky.Fraction(60.0 * M, k, south));
		return c.t0 + FDiv(c.sw * s, 1024) + N.daySwing[part];
	}
	public bool SouthOf(int cz) { cz = Math.Clamp(cz, 0, ncz - 1); return Sky.PlaceOf(earth, cell * cz + cell / 2, wz).south; }
	public (int cx, int cz) ClampCell(int cx, int cz) => (Math.Clamp(cx, 0, ncx - 1), Math.Clamp(cz, 0, ncz - 1));
	public Reading AtCell(int cx, int cz, long M)
	{
		cx = Math.Clamp(cx, 0, ncx - 1); cz = Math.Clamp(cz, 0, ncz - 1);
		var c = Climate(cx, cz);
		int bx = cell * cx + cell / 2, bz = cell * cz + cell / 2;
		long day = FDiv(M, 40); int m = (int)(M - 40 * day);
		var (k, south) = Sky.PlaceOf(earth, bz, wz);
		long s = Sky.S1024(60.0 * M, south);
		int part = Sky.PartOf(Sky.Fraction(60.0 * M, k, south));
		long tn = c.t0 + FDiv(c.sw * s, 1024) + N.daySwing[part];
		long p = Clamp(FDiv(c.rn * (1024 + FDiv(c.se * s, 1024)), 1024), 0, 1024);
		// wetness: a world-wide spell, plus a pattern drifting with today's clouds
		long L1 = N.slowKnot, L2 = N.fastKnot;
		long ks = FDiv(M, L1), us = M - L1 * ks, kf = FDiv(M, L2), uf = M - L2 * kf;
		long nt = FDiv(3 * Lerp(H10(ks, 0, 7300), H10(ks + 1, 0, 7300), Tw(us, L1)) + Lerp(H10(kf, 1, 7300), H10(kf + 1, 1, 7300), Tw(uf, L2)), 4);
		long px = bx - DriftX(M), pz = bz - DriftZ(M);
		long lx = FDiv(px, 256), fx = px - 256 * lx, lz = FDiv(pz, 256), fz = pz - 256 * lz;
		long Plane(long kk)
		{
			long V(long a, long b) => H10(a + 7919 * kk, b, 7301);
			return Lerp(Lerp(V(lx, lz), V(lx + 1, lz), Sw(fx)), Lerp(V(lx, lz + 1), V(lx + 1, lz + 1), Sw(fx)), Sw(fz));
		}
		long nx = Lerp(Plane(ks), Plane(ks + 1), Tw(us, L1));
		long w = FDiv(5 * nt + 3 * nx, 8);
		// the thresholds for this rain chance
		long Th(int[] t) { int j = (int)(p >> 6), f = (int)(p & 63); return j >= 16 ? t[16] : t[j] + FDiv((long)(t[j + 1] - t[j]) * f, 64); }
		long wetAt = Th(N.wetAt), cloudAt = Th(N.cloudAt);
		bool windy = H10(kf, 1, 7303) >= N.windyAt, calm = H10(kf, 2, 7303) < N.calmBelow;
		int kind; long r;
		long h;
		if (w > wetAt)
		{
			r = FDiv((w - wetAt) * 1024, 1024 - wetAt);
			if (tn < N.snowBelow) kind = r >= N.blizzardR && windy ? Blizzard : Snow;
			else kind = r >= N.stormR && tn >= N.stormWarm && H10(lx + 7919 * kf, lz, 7302) < N.stormChance ? Thunder : Rain;
		}
		else if (c.sandy && c.se * s <= 0 && (h = H10(kf, 3, 7304)) >= N.sandWindAt) { kind = Sand; r = 205 + FDiv((h - N.sandWindAt) * 819, 1023 - N.sandWindAt); }
		else if (calm && (c.foggy || c.hu >= N.fogHumid && (m >= N.dawnFog[0] || m <= N.dawnFog[1])))
		{ kind = Fog; r = c.foggy ? Math.Max(c.hu, 512) : FDiv((c.hu - N.fogHumid) * 1024, 1024 - N.fogHumid); }
		else if (w > cloudAt) { kind = Cloudy; r = FDiv((w - cloudAt) * 1024, wetAt - cloudAt); }
		else { kind = Clear; r = 0; }
		return new Reading(kind, (int)r, (int)w, (int)p, (int)s, (int)tn, (int)lx, (int)lz);
	}

	// ---- for play: each cell's reading kept for its minute; and the test switch (--weather=KIND[,R]) that forces the weather
	// everywhere until cleared (play only: the test lines read AtCell, which it never touches) ----
	public int ForceKind = -1, ForceR = 1024;
	readonly Dictionary<long, (long m, Reading r)> cache = new();
	public Reading Cached(int cx, int cz, long M)
	{
		cx = Math.Clamp(cx, 0, ncx - 1); cz = Math.Clamp(cz, 0, ncz - 1); long key = (long)cz * 65536 + cx;
		if (!cache.TryGetValue(key, out var hit) || hit.m != M) { if (cache.Count > 4096) cache.Clear(); cache[key] = hit = (M, AtCell(cx, cz, M)); }
		var r = hit.r;
		return ForceKind < 0 ? r : new Reading(ForceKind, ForceR, r.W, r.P, r.S, r.Tn, r.Lx, r.Lz);
	}
	public Reading Now(double x, double z, double clock) => Cached((int)FDiv((long)Math.Floor(x), cell), (int)FDiv((long)Math.Floor(z), cell), Minute(clock));

	// ---- lightning (sight and sound only): the bolts of minute M in the drifting pattern's lattice cell (lx, lz) ----
	public List<(long x, long z, int sec)> BoltsIn(long M, long lx, long lz)
	{
		var list = new List<(long, long, int)>();
		long dx = DriftX(M), dz = DriftZ(M);
		long mx = 256 * lx + 128 + dx, mz = 256 * lz + 128 + dz;
		if (mx < 0 || mz < 0 || mx >= wx || mz >= wz || AtCell((int)FDiv(mx, cell), (int)FDiv(mz, cell), M).Kind != Thunder) return list;   // (a middle past the world's edge has none)
		uint hh = H32(lx + 7919 * M, lz, 7305); int n = new[] { 0, 1, 1, 2 }[hh & 3];
		for (int j = 0; j < n; j++)
		{
			long a = lx + 7919 * M, b = lz + 4096 * (j + 1);
			list.Add((256 * lx + (H10(a, b, 7306) >> 2) + dx, 256 * lz + (H10(a, b, 7307) >> 2) + dz, (H10(a, b, 7308) * 60) >> 10));
		}
		return list;
	}
	// every lattice cell of the drifting pattern that overlaps the world at minute M
	public IEnumerable<(long lx, long lz)> LatticeCells(long M)
	{
		long dx = DriftX(M), dz = DriftZ(M);
		for (long lz = FDiv(0 - dz, 256); lz <= FDiv(wz - 1 - dz, 256); lz++)
			for (long lx = FDiv(0 - dx, 256); lx <= FDiv(wx - 1 - dx, 256); lx++) yield return (lx, lz);
	}
}
