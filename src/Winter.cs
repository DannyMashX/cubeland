using System;

namespace Cubeland;

// (Beta 0.1.7.0) Winter, worked out like the weather: a pure function of the seed, the clock and the place, the same whole-number
// maths as the web version (the joint winter draft). Nothing here is saved or sent. Per weather cell:
//  - the snow depth d (1/256 of a layer), stepped minute by minute from the unforced weather, from the latest reset;
//  - FROZEN: still water freezes under -2 degrees and opens over +1 (the last crossing, looking back);
//  - DRIPS: how often the warmth fell through 0 since it was last over 3 degrees (icicles: 0, 1, 2 or more);
//  - the drift way: the axis the wind piles snow along.
// Every look-back stops at minute 0 and never goes back more than a year (960 minutes): the warmth repeats every year.
public sealed class Winter
{
	static SnowNumbers S => Nums.N.SNOW;
	static IceNumbers I => Nums.N.ICE;
	public const int Year = 960;
	readonly Weather w; readonly EarthPlan plan;
	public Winter(Weather w, EarthPlan plan) { this.w = w; this.plan = plan; }
	public Weather Weather => w;

	static long PMod(long a, long b) => ((a % b) + b) % b;

	// ---- the snow depth of a cell ----
	// a reset minute (d is 0 after it): minute 0, a warm minute (Tn >= clearAt), or the first minute of the cell's midsummer day
	public bool IsReset(int cx, int cz, long m, Func<long, long> tn)
	{
		if (m <= 0) return true;
		if (tn(m) >= S.clearAt) return true;
		return PMod(m, 40) == 0 && PMod(Weather.FDiv(m, 40), 24) == (w.SouthOf(cz) ? 21 : 9);
	}
	// one minute's step (the unforced weather of minute m)
	public long Step(int cx, int cz, long m, long d)
	{
		var r = w.AtCell(cx, cz, m);
		long fall = r.Kind is Weather.Snow or Weather.Blizzard ? Weather.FDiv(r.R, S.fallDiv) : 0;
		long melt = r.Tn >= S.meltAt ? Weather.FDiv(r.Tn - S.meltAt + 16, S.meltDiv) + (Weather.Rains(r.Kind) ? Weather.FDiv(r.R, S.rainDiv) : 0) : 0;
		return Math.Min((long)S.layers * S.unit, Math.Max(0, d + fall - melt));
	}
	// d at minute M: the fold from the latest reset (at most a year back)
	public long Depth(int cx, int cz, long M) => Depth(cx, cz, M, m => w.TnAt(cx, cz, m));
	public long Depth(int cx, int cz, long M, Func<long, long> tn)
	{
		(cx, cz) = w.ClampCell(cx, cz);
		long r0 = 0;
		for (long m = M; m >= 0 && m > M - Year; m--) if (IsReset(cx, cz, m, tn)) { r0 = m; break; }
		long d = 0;
		for (long m = r0 + 1; m <= M; m++) d = IsReset(cx, cz, m, tn) ? 0 : Step(cx, cz, m, d);
		return d;
	}
	// a column's base layers: the four nearest cells' depths blended, then dithered (depth: d of a cell, clamped by the caller)
	public int Base(long x, long z, Func<int, int, long> depth)
	{
		int C = w.CellSize; long fx = x - C / 2, fz = z - C / 2;
		int cx0 = (int)Weather.FDiv(fx, C), cz0 = (int)Weather.FDiv(fz, C); long tx = fx - (long)C * cx0, tz = fz - (long)C * cz0;
		long D = Weather.FDiv(depth(cx0, cz0) * (C - tx) * (C - tz) + depth(cx0 + 1, cz0) * tx * (C - tz)
			+ depth(cx0, cz0 + 1) * (C - tx) * tz + depth(cx0 + 1, cz0 + 1) * tx * tz, (long)C * C);
		return (int)Math.Min(S.layers, Weather.FDiv(D + (w.H32(x, z, S.salt) >> 24), S.unit));
	}

	// ---- freezing water: frozen after the last minute under freezeBelow, open after the last over openAbove ----
	public bool Frozen(int cx, int cz, long M) => Frozen(M, m => w.TnAt(cx, cz, m));
	public static bool Frozen(long M, Func<long, long> tn)
	{
		for (long m = M; m >= 0 && m > M - Year; m--)
		{
			long t = tn(m);
			if (t < I.freezeBelow) return true;
			if (t > I.openAbove) return false;
		}
		return false;
	}

	// ---- icicles: the minutes since the last one over meltAbove where the warmth fell through dripAt (only 0, 1, 2+ matter) ----
	public int Drips(int cx, int cz, long M) => Drips(M, m => w.TnAt(cx, cz, m));
	public static int Drips(long M, Func<long, long> tn)
	{
		int n = 0;
		for (long m = M; m >= 1 && m > M - Year; m--)
		{
			long t = tn(m);
			if (t > I.meltAbove) break;
			if (t < I.dripAt && tn(m - 1) >= I.dripAt && ++n >= 2) break;
		}
		return n;
	}
	// an eave's own hash: under noneBelow it never has an icicle
	public bool IcicleHere(long x, long y, long z) => w.H10(x + 7919 * y, z, I.salt) >= I.noneBelow;

	// ---- the drift way: east in the other world types; Earthlike: the plan's wind at the cell centre in the cell's own midwinter,
	// along its bigger part (no wind: no drifts) ----
	public (int dx, int dz) DriftWay(int cx, int cz)
	{
		(cx, cz) = w.ClampCell(cx, cz);
		if (!w.Earth || plan == null) return (1, 0);
		int C = w.CellSize; double bx = C * cx + C / 2, bz = C * cz + C / 2;
		var (ax, az) = plan.WindAt(bx, bz, w.SouthOf(cz) ? 1 : -1);
		return Math.Abs(ax) >= Math.Abs(az) ? (Math.Sign(ax), 0) : (0, Math.Sign(az));
	}
}
