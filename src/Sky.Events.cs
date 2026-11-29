using System;
using System.Globalization;
using Godot;

namespace Cubeland;

// (Beta 0.1.6.3) Sky events: solar and lunar eclipses, the blood moon night, the big moon's light, meteor showers and Earthlike
// auroras. They all come from the seed and the clock, through the moon's own path (Beta 0.1.6.1), in whole numbers, the same
// as the web version (the sky events' exact rules). Nothing is saved or sent: every game works them out from the shared clock.
public partial class Sky
{
	static SkyEventNumbers EN => Nums.N.SKYEVENTS;
	// the moon's month in whole seconds (new moon to new moon)
	public static long MoonSecsL => (long)Math.Round(CN.moonDays * DayLength);
	static long FDivL(long a, long b) => a >= 0 ? a / b : -((-a + b - 1) / b);
	static long CDivL(long a, long b) => -FDivL(-a, b);
	// the land's hash (WorldGen.Hash) as an unsigned 32-bit number, and its top 10 bits (0-1023), as the weather's
	public static uint LandHash(long seed, long x, long z, int s)
	{
		int h = unchecked(Imul(x, 374761393) + Imul(z, 668265263) + Imul(seed + s, 1442695041));
		h = Imul(h ^ (int)((uint)h >> 13), 1274126177);
		h ^= (int)((uint)h >> 16);
		return (uint)h;
	}
	public static int H10(long seed, long x, long z, int s) => (int)(LandHash(seed, x, z, s) >> 22);

	// ---- each new and full moon's middle: the first whole second at or after EL reaches 0 (new) or 32768 (full) ----
	public static long NewMid(long m, long seed) => CDivL((65536 * m - Start(seed, 7320)) * MoonSecsL, 65536);
	public static long FullMid(long m, long seed) => CDivL((65536 * m + 32768 - Start(seed, 7320)) * MoonSecsL, 65536);
	static long ER(double clock, long seed) => FDivL((long)Math.Floor(clock) * 65536, MoonSecsL) + Start(seed, 7320);
	// the nearest new and full moon middles to a clock (for the mixed games' CLOUDNOW line)
	public static (long nw, long fl) MidsNear(double clock, long seed) { long er = ER(clock, seed); return (NewMid(FDivL(er + 32768, 65536), seed), FullMid(FDivL(er, 65536), seed)); }
	// how near the moon's path crosses the sun's at a middle: 0 (exactly) to 16384
	public static int CrossAt(long c, long seed) { int n = MoonWhole(c, seed).node % 32768; return Math.Min(n, 32768 - n); }
	// 0 none, 1 partial, 2 total
	public static int SolarClass(int x) => x <= EN.solarTotal ? 2 : x <= EN.solarPartial ? 1 : 0;
	public static int LunarClass(int x) => x <= EN.lunarTotal ? 2 : x <= EN.lunarPartial ? 1 : 0;
	// how much of the sun is covered (0-1024), tau seconds from the middle
	public static int SolarCover(int cls, int x, long tau)
	{
		long a = Math.Abs(tau), span = EN.solarSpan, tot = EN.solarTotality;
		if (cls == 2) return a <= tot ? 1024 : a < span ? (int)FDivL(1024 * (span - a), span - tot) : 0;
		if (cls == 1) { long qm = FDivL(1024L * (EN.solarPartial - x), EN.solarPartial - EN.solarTotal); return (int)FDivL(qm * Math.Max(0, span - a), span); }
		return 0;
	}
	// how many of the moon's 16 columns are in the land's shadow
	public static int LunarShadow(int cls, int x, long tau)
	{
		long a = Math.Abs(tau), span = EN.lunarSpan, tot = EN.lunarTotality;
		if (cls == 2) return a <= tot ? 16 : a < span ? (int)FDivL(16 * (span - a), span - tot) : 0;
		if (cls == 1) { long sm = FDivL(16L * (EN.lunarPartial - x), EN.lunarPartial - EN.lunarTotal); return (int)FDivL(sm * Math.Max(0, span - a), span); }
		return 0;
	}
	public struct SkyEvents
	{
		public long SolarMid, LunarMid, SolarTau, LunarTau;
		public int SolarX, LunarX, SolarKind, LunarKind, Q, S;
		public bool Totality;
	}
	// the eclipses going on at a clock (the nearest new moon's and full moon's)
	public static SkyEvents EventsAt(double clock, long seed)
	{
		var e = new SkyEvents(); long er = ER(clock, seed), s = (long)Math.Floor(clock);
		e.SolarMid = NewMid(FDivL(er + 32768, 65536), seed); e.SolarX = CrossAt(e.SolarMid, seed); e.SolarKind = SolarClass(e.SolarX);
		e.SolarTau = s - e.SolarMid; e.Q = SolarCover(e.SolarKind, e.SolarX, e.SolarTau);
		e.Totality = e.SolarKind == 2 && Math.Abs(e.SolarTau) <= EN.solarTotality;
		e.LunarMid = FullMid(FDivL(er, 65536), seed); e.LunarX = CrossAt(e.LunarMid, seed); e.LunarKind = LunarClass(e.LunarX);
		e.LunarTau = s - e.LunarMid; e.S = LunarShadow(e.LunarKind, e.LunarX, e.LunarTau);
		return e;
	}
	// a blood moon night at a place: the night (sunset to the next sunrise, the end of the day) in which a total lunar eclipse's
	// middle falls. If the middle comes by day, with the moon down, there's none
	public static bool BloodNight(double clock, long seed, double k, bool south)
	{
		long d = DayOf(clock); double D = DayLight(d, k, south);
		if (clock - DayLength * d < D) return false;
		long mf = FDivL(ER(clock, seed), 65536);
		for (long m = mf - 1; m <= mf + 1; m++)
		{
			long c = FullMid(m, seed);
			if (DayOf(c) == d && c - DayLength * d >= D && LunarClass(CrossAt(c, seed)) == 2) return true;
		}
		return false;
	}
	// ---- meteor showers: two days of the world's year (the same every year), a meteor in some seconds of their nights ----
	public static int ShowerDay(long seed) => (int)Math.Floor(24 * SeedHash(seed, 7323));
	public static bool ShowerOn(long day, long seed) { int d = (int)(((day % 24) + 24) % 24), m1 = ShowerDay(seed); return d == m1 || d == (m1 + 12) % 24; }
	public static bool MeteorIn(long s, long seed) => H10(seed, s, 0, 7324) < EN.meteorChance;
	// ---- Earthlike auroras: near the poles (latitude from auroraLat), on clear winter nights, 3 nights in 4 ----
	public static bool AuroraPick(long day, bool south, long seed) => H10(seed, day, south ? 1 : 0, 7326) < EN.auroraNights;
	public static double AuroraStrength(double lat) => Math.Clamp((lat - EN.auroraLat) / EN.auroraFull, 0, 1);

	// (testing: --skytest) the same lines as the web version's
	public static void SkyTest()
	{
		var ic = CultureInfo.InvariantCulture; var seeds = new long[] { 5, 777, 12345 };
		string Cls(int c) => c == 2 ? "total" : "partial";
		GD.Print(string.Format(ic, "SKYMOON moonDays={0} MS={1}", CN.moonDays.ToString("R", ic), MoonSecsL));
		foreach (long seed in seeds)
			for (long m = 1; m <= 40; m++)
			{
				long c = NewMid(m, seed); int x = CrossAt(c, seed), k = SolarClass(x);
				if (k > 0) GD.Print($"SKYEVENT seed={seed} kind=solar m={m} C={c} day={DayOf(c)} t={c - 2400 * DayOf(c)} X={x} class={Cls(k)}");
				c = FullMid(m, seed); x = CrossAt(c, seed); k = LunarClass(x);
				if (k > 0) GD.Print($"SKYEVENT seed={seed} kind=lunar m={m} C={c} day={DayOf(c)} t={c - 2400 * DayOf(c)} X={x} class={Cls(k)}");
			}
		uint h = 2166136261; void Mix(long v) { h = unchecked((h ^ (uint)v) * 16777619); }
		foreach (long seed in seeds)
		{
			int st = 0, sp = 0, lt = 0, lp = 0, sd = 0, bn = 0;
			for (long m = 1; m <= 3000; m++)
			{
				long c = NewMid(m, seed); int x = CrossAt(c, seed), k = SolarClass(x);
				if (k == 2) { st++; if (c - 2400 * DayOf(c) < DayLight(DayOf(c), 1, false)) sd++; } else if (k == 1) sp++;
				if (k > 0) { Mix(0); Mix(k); Mix(c & 0xFFFFFFFF); Mix(c >> 32); Mix(x); }
				c = FullMid(m, seed); x = CrossAt(c, seed); k = LunarClass(x);
				if (k == 2) { lt++; if (c - 2400 * DayOf(c) >= DayLight(DayOf(c), 1, false)) bn++; } else if (k == 1) lp++;
				if (k > 0) { Mix(1); Mix(k); Mix(c & 0xFFFFFFFF); Mix(c >> 32); Mix(x); }
			}
			GD.Print($"SKYRATE seed={seed} solarTotal={st} solarPartial={sp} lunarTotal={lt} lunarPartial={lp} solarByDay={sd} bloodNights={bn}");
		}
		GD.Print("SKYEVENTHASH " + h.ToString("x8"));
		// around seed 777's first total solar eclipse and its first blood moon
		long First(Func<long, long> mid, Func<int, int> cls) { for (long m = 1; ; m++) if (cls(CrossAt(mid(m), 777)) == 2) return mid(m); }
		long cs = First(m => NewMid(m, 777), SolarClass), cl = First(m => FullMid(m, 777), LunarClass);
		void At(long c) { var e = EventsAt(c, 777); GD.Print($"SKYAT seed=777 c={c} Q={e.Q} total={(e.Totality ? 1 : 0)} S={e.S} blood={(BloodNight(c, 777, 1, false) ? 1 : 0)}"); }
		foreach (int tau in new[] { -300, -270, -269, -200, -31, -30, 0, 30, 31, 200, 269, 270 }) At(cs + tau);
		foreach (int tau in new[] { -600, -599, -450, -151, -150, 0, 150, 151, 599, 600 }) At(cl + tau);
		// seed 777's first shower night, its first 120 seconds
		long sd0 = ShowerDay(777), s0 = 2400 * sd0 + (long)Math.Ceiling(DayLight(sd0, 1, false));
		GD.Print($"METEORNIGHT seed=777 day={sd0} start={s0}");
		for (long s = s0; s < s0 + 120; s++)
			if (MeteorIn(s, 777)) GD.Print($"METEOR s={s} h0={H10(777, s, 0, 7325)} h1={H10(777, s, 1, 7325)} h2={H10(777, s, 2, 7325)} h3={H10(777, s, 3, 7325)}");
		// auroras' inputs at places of a 2048 world (the weather in the cell must also be Clear)
		foreach (int z in new[] { 100, 250, 400, 1024, 1700, 1950 })
			for (long d = 0; d < 48; d++)
			{
				bool south = z >= 1024; double lat = Math.Abs(z - 1024) / 1024.0;
				GD.Print($"AURORA z={z} day={d} L1000={(int)Math.Floor(1000 * lat)} winter={(SeasonOf(d, south) == 3 ? 1 : 0)} pick={(AuroraPick(d, south, 777) ? 1 : 0)} a1000={(int)Math.Floor(1000 * AuroraStrength(lat))}");
			}
	}
}
