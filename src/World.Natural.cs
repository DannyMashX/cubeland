using System;

namespace Cubeland;

// Beta 0.1.8.0 groundwork (agreed with web, 2026-12-07).
// FIX B: a change the game makes by itself (grazing, rooting, a goat or deer eating, chickens pecking and fertilizing, grass growing
// back, crops growing and withering, melons, soil wetting and drying, tilled soil going back, fertilizer used up, a torch snuffed)
// keeps the block's standing: a natural block stays natural (it goes into Grown, saved like what saplings grow), and a player's block
// stays the player's. Natural = nobody has put it down or changed it (not in Edits), or nature put it there (in Grown).
// PLAYER BLOCKS PER COLUMN (Earthlike only; for "no hunter appears within 32 of builds"): a spot counts when it's in Edits, not in
// Grown, and holds something other than air or a liquid, so a dug hole, a grazed pasture or flowing water isn't a build. Kept up to
// date as blocks change; never saved (worked out again when the world loads).
public partial class World
{
	public bool IsNatural(int x, int y, int z) { long i = Idx(x, y, z); return !Edits.ContainsKey(i) || Grown.Contains(i); }
	public void SetNatural(int x, int y, int z, int id)
	{
		if (!Inside(x, y, z)) return;
		bool nat = IsNatural(x, y, z);
		SetBlock(x, y, z, id);
		if (nat) MarkGrown(Idx(x, y, z));
	}
	// nature put this block here (a sapling grew it, a deer sowed it, or a natural change)
	public void MarkGrown(long i)
	{
		bool was = BuildCols != null && CountsAsBuild(i);
		Grown.Add(i);
		if (BuildCols != null) Recount(i, was);
	}

	int[] buildCols;
	int[] BuildCols => buildCols ??= Lazy ? new int[NCX * NCZ] : null;
	bool CountsAsBuild(long i) => Edits.TryGetValue(i, out int id) && id != 0 && !(Cubeland.Blocks.Get(id)?.Liquid ?? false) && !Grown.Contains(i);
	void Recount(long i, bool was)
	{
		bool now = CountsAsBuild(i);
		if (now == was) return;
		var (x, _, z) = FromIdx(i);
		BuildCols[(z >> 4) * NCX + (x >> 4)] += now ? 1 : -1;
	}
	// every column's count worked out afresh (after a world loads)
	public void RecountBuilds()
	{
		if (BuildCols == null) return;
		Array.Clear(buildCols);
		foreach (var (i, _) in Edits) if (CountsAsBuild(i)) { var (x, _, z) = FromIdx(i); buildCols[(z >> 4) * NCX + (x >> 4)]++; }
	}
	public int BuildsIn(int cx, int cz) => BuildCols == null || cx < 0 || cz < 0 || cx >= NCX || cz >= NCZ ? 0 : buildCols[cz * NCX + cx];
	// any player's block in a column whose 16 x 16 square comes within r of (x, z) (straight-line distance to its nearest block)
	public bool BuildsNear(int x, int z, int r)
	{
		if (BuildCols == null) return false;
		for (int cz = Math.Max(0, (z - r) >> 4); cz <= Math.Min(NCZ - 1, (z + r) >> 4); cz++)
			for (int cx = Math.Max(0, (x - r) >> 4); cx <= Math.Min(NCX - 1, (x + r) >> 4); cx++)
			{
				if (buildCols[cz * NCX + cx] == 0) continue;
				long dx = Math.Max(0, Math.Max(cx * 16 - x, x - (cx * 16 + 15))), dz = Math.Max(0, Math.Max(cz * 16 - z, z - (cz * 16 + 15)));
				if (dx * dx + dz * dz <= (long)r * r) return true;
			}
		return false;
	}
}
