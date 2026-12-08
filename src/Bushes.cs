using System;

namespace Cubeland;

// (Beta 0.1.8.0) Berry bushes: the stage a bush shows on a day, worked out from the weather the same way on every machine (rules
// draft 2, section 2; the same as the web version). A bush's stored block is always its leafy one (5061 + kind x 4 + 1); what's
// shown, aimed at and picked is the day's stage, read through World.See over it. Nothing ticks; only the picked list is saved.
public static class Bushes
{
	public const int First = 5061, Last = 5088, Guava = 6, Year = 24;
	public const int LeafOn = 64, LeafOff = 48, DryAt = 512;   // (1/16 degree: 4 and 3 degrees; the dry season's mark, FARMSEASON dryAt)
	public static int KindOf(int id) => id >= First && id <= Last ? (id - First) / 4 : -1;
	public static bool Leafy(int id) => id >= First && id <= Last && (id - First) % 4 == 1;
	public static int Id(int kind, int stage) => First + kind * 4 + stage;
	// by kind (Blocks.BushKinds: blueberry, lingonberry, raspberry, blackberry, saskatoon, prickly pear, guava): the flowering
	// mark F (1/16 degree), the days it flowers R, the days it's ripe, and whether it drops its leaves
	static readonly int[] F = { 160, 128, 192, 224, 128, 320, 0 }, R = { 6, 9, 4, 6, 4, 5, 5 }, Ripe = { 3, 4, 3, 3, 3, 4, 3 };
	static readonly bool[] Drops = { true, false, true, true, true, false, false };

	// the stage shown on day D: 0 bare, 1 leafy, 2 flowering, 3 ripe. day(k): day k's blended warmth Ts and Dry at its first minute
	// (k x Sky.DayLength); h: the guava's calendar shift (GuavaShift); south: the place's year runs 12 days on (Sky.PlaceOf);
	// picked: the day it was picked (-1: not picked). Days below 0 are never looked at.
	public static int Stage(int kind, long D, Func<long, (int ts, int dry)> day, int h, bool south, long picked) => Stage(kind, D, day, h, south, picked, out _);
	// (and b: the fruiting day it goes by, -1 if none)
	public static int Stage(int kind, long D, Func<long, (int ts, int dry)> day, int h, bool south, long picked, out long b)
	{
		b = -1;
		long lo = Math.Max(0, D - (Year - 1));
		if (Drops[kind])
		{   // LEAVES: going back from D, the first day at 4 degrees or more (in leaf) or under 3 (bare); none in 24 days: in leaf
			for (long k = D; k >= lo; k--) { int t = day(k).ts; if (t >= LeafOn) break; if (t < LeafOff) return 0; }
		}
		if (kind == Guava)
		{   // the wet season's start (Dry from >= 512 to under it); a year with no dry day: the calendar's days 3 + h and 15 + h
			bool dry = false;
			for (long k = D; k >= lo && !dry; k--) dry = day(k).dry >= DryAt;
			if (dry) { for (long k = D; k >= Math.Max(1, lo); k--) if (day(k).dry < DryAt && day(k - 1).dry >= DryAt) { b = k; break; } }
			else for (long k = D; k >= lo; k--) { long d = (k + (south ? 12 : 0)) % Year; if (d == 3 + h || d == 15 + h) { b = k; break; } }
		}
		else for (long k = D; k >= Math.Max(1, lo); k--) if (day(k).ts >= F[kind] && day(k - 1).ts < F[kind]) { b = k; break; }   // (the warmth rising through F)
		if (b < 0 || picked >= 0 && b <= picked) return 1;
		long a = D - b;
		return a < R[kind] ? 2 : a < R[kind] + Ripe[kind] ? 3 : 1;
	}
	// the guava's calendar shift: floor(hash(x >> 6, z >> 6, 7239) x 4), the Earthlike plan's hash with the world's seed (EarthPlan.Hash)
	public static int GuavaShift(long seed, int x, int z) => (int)Math.Floor(PlanHash(seed, x >> 6, z >> 6, 7239) * 4);
	static int Imul(long a, int b) => unchecked((int)a * b);
	public static double PlanHash(long seed, int x, int z, int s)
	{
		int h = unchecked(Imul(x, 374761393) + Imul(z, 668265263) + Imul(seed + s, 1442695041));
		h = Imul(h ^ (int)((uint)h >> 13), 1274126177);
		h ^= (int)((uint)h >> 16);
		return (uint)h / 4294967296.0;
	}
}
