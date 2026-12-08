using System;
using System.Collections.Generic;

namespace Cubeland;

// (Beta 0.1.8.0) SPREAD-IN (land 9 Earthlike worlds; web's spread-in draft 1, from rules d1 section 4 and d2's StepHash; the same as
// the web version): the spots land 10 fills (pass Q's), filled over the days on untouched natural ground. As a column grows its
// drawer runs Q on it into a list (EarthCol.QList: nothing put in), with the block the column held under each spot as grown. The
// list isn't saved: it's made again each time the column grows and dropped when the column goes. A spot's DAY is the first whole
// day k from spreadFrom on with StepHash(x, y, z, k, 7238) >> 16 < 16384 (1 in 4), and for bushes and Milkweed a growing day too:
// W(k) >= 64 at the spot (the bush maths' W: the season's blended Ts at day k's first minute). The host (or a single player) checks
// a column's list as it grows and at each day's turn: a spot whose day has come (its day <= today) is filled, keeping its standing
// (natural), if it's untouched and natural: the space air (Water for a Mussel Bed) and natural, and the block under it natural and
// the one land 9 grew. A spot filled is done; one whose day has come but doesn't fit is looked at again at each check (only the
// game's own changes can make it fit again). A day after today never fills (the clock put back). Land 10 and Biomes worlds don't
// spread. Friends get the fills as block changes.
public partial class World
{
	public const int SpreadSalt = 7238;
	// column (cz * NCX + cx) -> x, y, z, id, under, day, ... (day: the spot's day; -1 not looked for yet; -3 - k looked for up to day
	// k - 1; -2 done)
	readonly Dictionary<int, long[]> spreadCols = new();
	public bool SpreadHost;   // (the game sets it each frame: not a friend)
	long spreadDay = long.MinValue; List<int> spreadRound; int spreadAt;
	public bool SpreadOn => Lazy && Plan != null && Gen.Land == 9 && !NoSpreadTest;
	static readonly bool NoSpreadTest = System.Array.IndexOf(Godot.OS.GetCmdlineUserArgs(), "--nospread") >= 0;   // (testing: older tests' land 9 worlds as 0.1.7.0 made them)
	public int SpreadSpots { get { int n = 0; foreach (var l in spreadCols.Values) n += l.Length / 6; return n; } }
	public IEnumerable<KeyValuePair<int, long[]>> SpreadLists => spreadCols;   // (testing)
	public bool SpreadRoundOn => spreadRound != null;   // (testing)

	static bool SpreadPlant(int id) => id == 3733 || Bushes.KindOf(id) >= 0;   // (Milkweed and the bushes wait for a growing day)
	// the first day from `from` to D (whole days) the spot fills on, or -1 for none yet; W(k): the bush maths' W at the spot on day k
	public static long SpreadDay(long seed, int x, int y, int z, int id, long from, long D, Func<long, int> W)
	{
		bool plant = SpreadPlant(id);
		for (long k = Math.Max(0, from); k <= D; k++)
		{
			if ((StepHash(seed, x, y, z, k, SpreadSalt) >> 16) >= 16384) continue;
			if (!plant || W(k) >= 64) return k;
		}
		return -1;
	}
	// the bush maths' W at (x, z) on day k in this world (BushDayAt: the blended Ts at day k's first minute)
	public int SpreadW(int x, int z, long k)
	{
		var w = Weather; if (w == null) return 0;
		lock (bushLock) { bushLook ??= new SeasonLook(w); return BushDayAt(w, x, z, k).ts; }
	}
	public bool SpreadFits(int x, int y, int z, int id, int under)
	{
		if (!Inside(x, y, z) || y < 1) return false;
		if (Blocks.Get(x, y, z) != (IsBed(id) ? Cubeland.Blocks.Water : 0) || !IsNatural(x, y, z)) return false;
		return Blocks.Get(x, y - 1, z) == under && IsNatural(x, y - 1, z);
	}
	// a column going in (after its changes are put back): its list, and a check
	void SpreadInstall(int cx, int cz, int[] q)
	{
		if (q == null || !SpreadOn) return;
		var l = new long[q.Length / 5 * 6];
		for (int j = 0, n = 0; j < q.Length; j += 5, n += 6) { for (int c = 0; c < 5; c++) l[n + c] = q[j + c]; l[n + 5] = -1; }
		int k = cz * NCX + cx;
		spreadCols[k] = l;
		SpreadCheck(k);
	}
	public void SpreadCheck(int k)
	{
		if (!SpreadHost || !spreadCols.TryGetValue(k, out var l) || Weather == null || ClockNow == null) return;
		long D = Sky.DayOf(ClockNow());
		if (SpreadFrom < 0) SpreadFrom = D;
		for (int j = 0; j < l.Length; j += 6)
		{
			long d = l[j + 5];
			if (d == -2) continue;
			int x = (int)l[j], y = (int)l[j + 1], z = (int)l[j + 2], id = (int)l[j + 3];
			if (d < 0)
			{   // (its day not found yet: -1 never looked for, from spreadFrom; -3 - k: looked for up to day k - 1, so from k)
				long from = d == -1 ? SpreadFrom : -3 - d;
				if (from > D) continue;
				d = SpreadDay(Gen.Seed, x, y, z, id, from, D, kk => SpreadW(x, z, kk));
				if (d < 0) { l[j + 5] = -3 - (D + 1); continue; }
				l[j + 5] = d;
			}
			if (d > D) continue;   // (the clock was put back)
			if (SpreadFits(x, y, z, id, (int)l[j + 4])) { SetNatural(x, y, z, id); l[j + 5] = -2; }
		}
	}
	// the game's thread, each frame, after BushTick: at the day's turn every grown column's list is looked at again, a little each
	// frame (budgetMs)
	public void SpreadTick(double budgetMs)
	{
		if (!SpreadOn || !SpreadHost) return;
		if (BushDay != spreadDay) { spreadDay = BushDay; spreadRound = spreadCols.Count > 0 ? new List<int>(spreadCols.Keys) : null; spreadAt = 0; }
		if (spreadRound == null) return;
		long t0 = System.Diagnostics.Stopwatch.GetTimestamp(), budget = (long)(budgetMs * System.Diagnostics.Stopwatch.Frequency / 1000);
		while (spreadAt < spreadRound.Count && System.Diagnostics.Stopwatch.GetTimestamp() - t0 < budget) SpreadCheck(spreadRound[spreadAt++]);
		if (spreadAt >= spreadRound.Count) spreadRound = null;
	}
}
