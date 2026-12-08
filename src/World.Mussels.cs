using System;
using System.Collections.Generic;

namespace Cubeland;

// (Beta 0.1.8.0) Mussel Beds (web's animal draft 4, 12; rules draft 2/3; the same as the web version). The host keeps a list of the
// beds in the grown columns and ticks them once a second, the lichen way: at most 4096 beds picked at random from the list, each
// roll's chance times count / picks. GROW: a stage every 2 game days on average, up to crowded. SPREAD: from thick and crowded beds,
// every 4 game days on average, to one of the 75 spots round it (dx, dz -2..2, dy -1..1) at random: one still sea Water 1-8 deep
// over natural stone, gravel or Sand (EarthCol.SeaBedRock), untouched and natural, gets a sparse bed. Both keep the standing (fix B).
public partial class World
{
	public const int Bed0 = 5090, Bed2 = 5092;   // (sparse, thick, crowded)
	public static bool IsBed(int id) => id >= Bed0 && id <= Bed2;
	static bool MusselDown(int old, int id) => IsBed(old) && IsBed(id) && id < old;
	readonly Dictionary<int, HashSet<long>> bedCols = new();   // (column key -> its beds' block indexes)
	long[] bedList; bool bedsChanged = true;
	public IEnumerable<long> BedSpots { get { foreach (var s in bedCols.Values) foreach (long i in s) yield return i; } }   // (testing)
	public int BedCount { get { int n = 0; foreach (var s in bedCols.Values) n += s.Count; return n; } }

	void MusselChanged(long i, int old, int id)
	{
		if (IsBed(old) == IsBed(id)) return;
		var (x, _, z) = FromIdx(i); int k = (z >> 4) * NCX + (x >> 4);
		if (!Lazy || !Blocks.Grown(x >> 4, z >> 4)) return;   // (Earthlike worlds only, in their grown columns)
		if (IsBed(id)) { if (!bedCols.TryGetValue(k, out var s)) bedCols[k] = s = new HashSet<long>(); s.Add(i); }
		else if (bedCols.TryGetValue(k, out var s)) { s.Remove(i); if (s.Count == 0) bedCols.Remove(k); }
		bedsChanged = true;
	}
	// a column going in: the beds it grew with (Prepare's list, still beds after its changes went back) and its changed spots that are beds
	void MusselInstall(int cx, int cz, List<int> grown)
	{
		int k = cz * NCX + cx; var s = new HashSet<long>();
		foreach (int j in grown) { int y = j >> 8, x = cx * CS + (j & 15), z = cz * CS + ((j >> 4) & 15); if (IsBed(Blocks.Get(x, y, z))) s.Add(Idx(x, y, z)); }
		if (colEdits.TryGetValue(k, out var l)) foreach (long i in l) if (Edits.TryGetValue(i, out int id) && IsBed(id)) s.Add(i);
		if (s.Count > 0) bedCols[k] = s; else bedCols.Remove(k);
		bedsChanged = true;
	}
	void MusselRelease(int cx, int cz) { if (bedCols.Remove(cz * NCX + cx)) bedsChanged = true; }

	// once a game second, on the host (or alone), in Earthlike worlds (a bed put in another world just stays as it is)
	public void MusselTick(Random r)
	{
		if (!Lazy) return;
		if (bedsChanged) { var l = new List<long>(); foreach (var s in bedCols.Values) l.AddRange(s); bedList = l.ToArray(); bedsChanged = false; }
		int count = bedList.Length; if (count == 0) return;
		int picks = Math.Min(count, 4096); double scale = (double)count / picks;
		double grow = scale / (2 * Sky.DayLength), spread = scale / (4 * Sky.DayLength);
		var list = bedList;
		for (int p = 0; p < picks; p++)
		{
			long i = list[r.Next(list.Length)]; var (x, y, z) = FromIdx(i); int id = Blocks.Get(x, y, z);
			if (!IsBed(id)) continue;
			if (id < Bed2 && r.NextDouble() < grow) SetNatural(x, y, z, id + 1);
			if (id > Bed0 && r.NextDouble() < spread) SpreadBed(x, y, z, r);
		}
	}
	void SpreadBed(int x, int y, int z, Random r)
	{
		int t = r.Next(75), tx = x + t % 5 - 2, tz = z + t / 5 % 5 - 2, ty = y + t / 25 - 1;
		if (BedFits(tx, ty, tz)) SetNatural(tx, ty, tz, Bed0);
	}
	// a spot a bed may spread to: still Water 1-8 deep (counting up from it) in the sea (the plan's, at the spot's own cell), over
	// natural stone, gravel or Sand, the spot and its floor untouched and natural, in a grown column
	public bool BedFits(int x, int y, int z)
	{
		if (Plan == null || !Inside(x, y, z) || y < 1 || !Blocks.Grown(x >> 4, z >> 4)) return false;
		if (Blocks.Get(x, y, z) != Cubeland.Blocks.Water || !EarthCol.SeaBedRock(Blocks.Get(x, y - 1, z))) return false;
		int n = Plan.N, c = Plan.Cell, cell = Math.Clamp(z / c, 0, n - 1) * n + Math.Clamp(x / c, 0, n - 1);
		if (!Plan.Sea[cell]) return false;
		int deep = 0; for (int k = y; k < WY && Blocks.Get(x, k, z) == Cubeland.Blocks.Water; k++) deep++;
		return deep >= 1 && deep <= 8 && IsNatural(x, y, z) && IsNatural(x, y - 1, z);
	}
}
