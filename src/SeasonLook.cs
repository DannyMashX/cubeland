using System;
using System.Collections.Generic;

namespace Cubeland;

// (Beta 0.1.6.4) The seasons' looks: leaves that colour, go bare and come back pale; Teak and Acacia bare in the dry season; grass
// turning to straw; flowers in and out of bloom; frost; fallen leaves; cherry blossom and the fruit's days. Drawing only, a pure
// function of the seed, the clock and the place (nothing saved or sent), in whole numbers: the two editions' rules draft 3, the
// same bits as the web version. Worked out per weather cell and game minute from the cell's climate (Weather.Climate); a block
// blends the 4 nearest cells' middles, as the cloud field does, and its own hashes decide which blocks of a forest have turned.
public sealed class SeasonLook
{
	static SeasonLookNumbers N => Nums.N.SEASONLOOK;
	public const int SaltFrost = 7210, SaltLitter = 7211, SaltLeaf = 7212, SaltBloom = 7213;
	public const int Red = 1, Gold = 2, Brown = 3, Dry = 4;   // (BlockDef.Season: blocks.json "season")
	public static int SeasonCode(string s) => s switch { null => 0, "red" => Red, "gold" => Gold, "brown" => Brown, "dry" => Dry,
		_ => throw new InvalidOperationException($"data/blocks.json: \"season\": \"{s}\" isn't red, gold, brown or dry") };
	public readonly Weather W; readonly bool earth; readonly int wz, cell;
	readonly int[] c8;   // (each cell's cherry minute of its year: -2 not yet worked out, -1 none)
	public SeasonLook(Weather w, bool earthlike, int worldZ)
	{
		W = w; earth = earthlike; wz = worldZ; cell = w.CellSize;
		c8 = new int[w.CellsX * w.CellsZ]; Array.Fill(c8, -2);
	}
	public SeasonLook(Weather w) : this(w, w.Earth, w.WorldZ) { }

	static long F(long a, long b) => Weather.FDiv(a, b);
	static int Clamp(long v) => (int)Math.Clamp(v, 0, 1024);
	static int Mod(long a, int n) => (int)(((a % n) + n) % n);
	// the season (S1024) at a minute of the place's year P (0-959)
	static int SAt(int P) => Sky.S1024(60.0 * P, false);

	public struct Shares
	{
		public int P, D, Ts, Tn, Col, Bare, Pale, Litter, Straw, Dry, Frost, Cherry, Orange, Juniper; public bool Rising;
	}
	// the shares of weather cell (cx, cz) (clamped into the world) at game minute M
	public Shares At(int cx, int cz, long M)
	{
		cx = Math.Clamp(cx, 0, W.CellsX - 1); cz = Math.Clamp(cz, 0, W.CellsZ - 1);
		var c = W.Climate(cx, cz); var n = N;
		int bz = cell * cz + cell / 2;
		var (k, south) = Sky.PlaceOf(earth, bz, wz);
		var r = new Shares();
		r.P = Mod(M + (south ? 480 : 0), 960); r.D = r.P / 40;
		long s = Sky.S1024(60.0 * M, south);
		r.Ts = (int)(c.t0 + F(c.sw * s, 1024));
		r.Tn = r.Ts + Nums.N.WEATHER.daySwing[Sky.PartOf(Sky.Fraction(60.0 * M, k, south))];
		int tmax = c.t0 + Math.Abs(c.sw), tmin = c.t0 - Math.Abs(c.sw);
		r.Rising = !(r.D >= 9 && r.D <= 20);
		r.Dry = Clamp(F((-F(c.se * s, 1024) - n.dryAt) * 1024, n.dryRamp));
		// leaves that drop
		int hot = Math.Min(n.colourAt, tmax - n.margin);
		int B(long T) => Clamp(F((n.bareAt - T) * 1024, n.bareRamp));
		int AH(long T) => Math.Max(Clamp(F((hot - T) * 1024, n.colourRamp)), B(T));
		if (tmax < n.backAt) r.Col = r.Bare = r.Pale = r.Litter = 1024;
		else if (!r.Rising) { r.Col = r.Pale = AH(r.Ts); r.Bare = B(r.Ts); r.Litter = r.Bare; }
		else
		{
			int bas = Math.Max(tmin, Math.Min(n.backAt, tmax - n.margin - 2 * n.backRamp));
			int ramp = (int)Math.Max(1, Math.Min(n.backRamp, F(tmax - n.margin - bas, 2)));
			int rr = Clamp(F((long)(r.Ts - bas) * 1024, ramp)), r2 = Clamp(F((long)(r.Ts - bas - ramp) * 1024, ramp));
			int a = AH(tmin), b = B(tmin);
			r.Col = (int)F((long)a * (1024 - rr), 1024); r.Pale = (int)F((long)a * (1024 - r2), 1024);
			r.Bare = Math.Min(b, r.Col); r.Litter = (int)F((long)b * (1024 - r2), 1024);
		}
		r.Straw = Math.Max(Clamp(F((long)(n.strawAt - r.Ts) * 1024, n.strawRamp)), r.Dry);
		r.Frost = Clamp(F((long)(n.frostAt - r.Tn) * 1024, n.frostRamp));
		// cherry blossom, then cherries, round the spring minute the cell first reaches cherryAt
		int ci = cz * W.CellsX + cx;
		if (c8[ci] == -2)
		{
			c8[ci] = -1;
			if (tmin < n.cherryAt && tmax >= n.cherryAt)
				for (int i = 0; i < 480; i++) { int p = (840 + i) % 960; if (c.t0 + F((long)c.sw * SAt(p), 1024) >= n.cherryAt) { c8[ci] = p; break; } }
		}
		if (c8[ci] >= 0)
		{
			int before = Mod(c8[ci] - r.P, 960), after = Mod(r.P - c8[ci], 960);
			r.Cherry = before >= 1 && before <= n.blossomMin ? 1 : after < n.cherryMin ? 2 : 0;
		}
		r.Orange = r.D >= n.orangeDays[0] && r.D <= n.orangeDays[1] ? 1 : 0;
		r.Juniper = r.D >= n.juniperDays[0] && r.D <= n.juniperDays[1] ? 1 : 0;
		return r;
	}
	// a block's hash (0-1023)
	public int Hash(long x, long y, long z, int salt) => W.H10(x + 65537 * y, z, salt);
	public static int Hash(long seed, long x, long y, long z, int salt) => (int)(Weather.H32(seed, x + 65537 * y, z, salt) >> 22);

	// ---- per block: the 4 nearest cells' middles blended by the block's x, z ----
	public struct Blended { public int Ts, Tn, Col, Bare, Pale, Litter, Straw, Dry, Frost; }
	public static int Blend(int a, int b, int c, int d, int fx, int fz) => (int)F(((long)a * (32 - fx) + (long)b * fx) * (32 - fz) + ((long)c * (32 - fx) + (long)d * fx) * fz, 1024);
	// (shares: the cells' shares at the minute, by cell; cached by the caller)
	public Blended BlendAt(long x, long z, Func<int, int, Shares> shares)
	{
		long gx = x - cell / 2, gz = z - cell / 2, c0 = F(gx, cell), r0 = F(gz, cell);
		int fx = (int)(gx - cell * c0), fz = (int)(gz - cell * r0);
		Shares A = shares((int)c0, (int)r0), B = shares((int)c0 + 1, (int)r0), C = shares((int)c0, (int)r0 + 1), D = shares((int)c0 + 1, (int)r0 + 1);
		int Bl(Func<Shares, int> f) => Blend(f(A), f(B), f(C), f(D), fx, fz);
		return new Blended { Ts = Bl(s => s.Ts), Tn = Bl(s => s.Tn), Col = Bl(s => s.Col), Bare = Bl(s => s.Bare), Pale = Bl(s => s.Pale), Litter = Bl(s => s.Litter),
			Straw = Bl(s => s.Straw), Dry = Bl(s => s.Dry), Frost = Bl(s => s.Frost) };
	}
	// a minute's shares, cell by cell, worked out once each
	public Func<int, int, Shares> Minute(long M)
	{
		var got = new Dictionary<long, Shares>();
		return (cx, cz) =>
		{
			cx = Math.Clamp(cx, 0, W.CellsX - 1); cz = Math.Clamp(cz, 0, W.CellsZ - 1); long key = (long)cz * 65536 + cx;
			if (!got.TryGetValue(key, out var s)) got[key] = s = At(cx, cz, M);
			return s;
		};
	}
	// a dropping family's leaf block: 0 green, 1 pale, 2 coloured, 3 bare (u: its hash 7212)
	public static int LeafState(int u, int bare, int col, int pale) => u < bare ? 3 : u < col ? 2 : u < pale ? 1 : 0;
	// a flower in bloom (o: from its hash 7213)
	public static int BloomOffset(int h) => (int)F(h - 512, 32);
	public static bool InBloom(int bloom, int tsb, int o) => bloom <= tsb + o && tsb + o <= N.bloomTop;
}
