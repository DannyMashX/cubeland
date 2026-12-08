using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace Cubeland;

// (Beta 0.1.8.0) Berry bushes in play (rules draft 2, section 2; the same as the web version). A bush's stored block is always
// its leafy one; the stage it shows on the day (Bushes.Stage) is read through See after the winter's view, by drawing, aiming,
// picking and breaking alike, so nothing ticks and saves keep the leafy block. The picked list (block index -> the day picked)
// is the host's, saved and sent to friends. The sections drawn with a bush are drawn again at the day's turn.
public partial class World
{
	public readonly ConcurrentDictionary<long, long> Picked = new();
	public long BushDay = -1;   // (the calendar day the bushes show: the game sets it, BushTick)
	public long SpreadFrom = -1;   // (the first day a 0.1.7.1 or later game ran this world: saved; set by BushTick when missing)
	// the picked list as saved and sent: block index, day, ... (by index)
	public long[] PickedList() { var l = new List<long>(); foreach (var kv in System.Linq.Enumerable.OrderBy(Picked, kv => kv.Key)) { l.Add(kv.Key); l.Add(kv.Value); } return l.ToArray(); }
	public readonly ConcurrentDictionary<int, byte> BushSections = new();   // (ChunkKey of each section the mesher drew a bush in)
	SeasonLook bushLook; readonly object bushLock = new();
	readonly Dictionary<long, SeasonLook.Shares> bushShares = new();   // ((day, cell) -> the cell's shares at the day's first minute)
	readonly Dictionary<long, (long D, int kind, int stage, long b)> bushStage = new();   // (block index -> its stage today, before picks)

	// the stage block shown for the leafy bush `id` at (x, y, z) on BushDay (the leafy block itself with no weather or day yet)
	public int BushShown(int x, int y, int z, int id)
	{
		long D = BushDay; var w = Weather; int kind = Bushes.KindOf(id);
		if (D < 0 || w == null || kind < 0) return id;
		long i = Idx(x, y, z); int stage; long b;
		lock (bushLock)
		{
			if (bushStage.TryGetValue(i, out var e) && e.D == D && e.kind == kind) { stage = e.stage; b = e.b; }
			else
			{
				bushLook ??= new SeasonLook(w);
				var (_, south) = Sky.PlaceOf(w.Earth, z, w.WorldZ);
				stage = Bushes.Stage(kind, D, k => BushDayAt(w, x, z, k), Bushes.GuavaShift(Gen.Seed, x, z), south, -1, out b);
				bushStage[i] = (D, kind, stage, b);
			}
		}
		if (stage >= 2 && Picked.TryGetValue(i, out long p) && b <= p) stage = 1;   // (picked: leafy until its next fruiting)
		return Bushes.Id(kind, stage);
	}
	// day k's blended warmth and dry share at (x, z), at the day's first minute (under bushLock)
	(int ts, int dry) BushDayAt(Weather w, int x, int z, long k)
	{
		long minute = (long)Math.Round(k * Sky.DayLength / 60);
		var bl = bushLook.BlendAt(x, z, (cx, cz) =>
		{
			(cx, cz) = w.ClampCell(cx, cz); long key = (k * 65536 + cz) * 65536 + cx;
			if (!bushShares.TryGetValue(key, out var s)) bushShares[key] = s = bushLook.At(cx, cz, minute);
			return s;
		});
		return (bl.Ts, bl.Dry);
	}
	// the game's thread, each frame: the day's turn draws the bushes' sections again (and old picks and old days are let go)
	public void BushTick(long day)
	{
		if (day == BushDay) return;
		if (SpreadFrom < 0 && day >= 0) SpreadFrom = day;
		lock (bushLock)
		{
			BushDay = day; bushStage.Clear();
			var old = new List<long>(); foreach (var key in bushShares.Keys) if (key / 65536 / 65536 < day - Bushes.Year - 1) old.Add(key);
			foreach (var key in old) bushShares.Remove(key);
		}
		foreach (var kv in Picked) if (day - kv.Value >= Bushes.Year) Picked.TryRemove(kv.Key, out _);
		var dirty = new HashSet<int>();
		foreach (var key in BushSections.Keys) if (BushSections.TryRemove(key, out _)) dirty.Add(key);
		if (dirty.Count > 0) ChunksChanged?.Invoke(dirty);
	}
	// a bush picked on day d (here, or a friend's or the host's word): it shows leafy until its next fruiting
	public void PickBush(long i, long d)
	{
		Picked[i] = d;
		int x = (int)(i % WX), z = (int)(i / WX % WZ), y = (int)(i / WX / WZ);
		ChunksChanged?.Invoke(new HashSet<int> { ChunkKey(x / CS, y / CS, z / CS) });
	}
	// the berries a bush shown ripe gives, picked or broken by hand: 1-3 (Prickly Pear and Guava 1-2) of its fruit
	public static int BerryItem(int kind) => Cubeland.Blocks.B[Bushes.Id(kind, 3)].Drop;
	public static int BerryCount(int kind, Random r) => 1 + r.Next(kind >= 5 ? 2 : 3);
}
