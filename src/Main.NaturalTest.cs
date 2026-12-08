using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Cubeland;

// (testing, Beta 0.1.8.0 groundwork) --naturaltest: fix B (a change the game makes by itself keeps a block's standing) and the
// per-column player-block count (Earthlike only), through the game's own grazing, pecking and regrowth code. Prints NATURALTEST
// lines and "NATURALTEST done: P passed, F failed", then quits.
public partial class Main
{
	bool naturalTestOn;
	void NaturalTestTick()
	{
		if (naturalTestOn || menuOpen || world == null || shotTimer < 0.5f) return;
		naturalTestOn = true;
		NaturalTest().ContinueWith(e => { GD.Print("NATURALTEST ERROR " + e.Exception); Callable.From(() => GetTree().Quit()).CallDeferred(); }, TaskContinuationOptions.OnlyOnFaulted);
	}
	async Task NaturalTest()
	{
		async Task Wait(float sec) => await ToSignal(GetTree().CreateTimer(sec), SceneTreeTimer.SignalName.Timeout);
		int pass = 0, fail = 0;
		void Check(string what, bool ok) { if (ok) pass++; else fail++; GD.Print($"{(ok ? "PASS" : "FAIL")} {what}"); }
		bool earth = world.Lazy;
		int px = (int)MathF.Floor(player.Pos.X), pz = (int)MathF.Floor(player.Pos.Z);
		// a natural grassy top near the player, and another, in grown columns
		(int x, int y, int z)? FindGrass(int fromX)
		{
			for (int dz = 0; dz < 24; dz++) for (int dx = 0; dx < 24; dx++)
			{
				int x = fromX + dx, z = pz + dz;
				if (!world.ColumnGrown(x >> 4, z >> 4)) continue;
				for (int y = World.WY - 2; y > 1; y--)
				{
					int b = world.GetBlock(x, y, z);
					if (b == 0) continue;
					if (GrassFor(b) && world.GetBlock(x, y + 1, z) == 0 && world.IsNatural(x, y, z)) return (x, y, z);
					break;
				}
			}
			return null;
		}
		for (float t = 0; t < 30 && !(world.ColumnGrown(px >> 4, pz >> 4) && world.ColumnGrown((px + 40) >> 4, pz >> 4)); t += 0.1f) await Wait(0.1f);
		await Wait(1);
		GD.Print($"NATURALTEST {(earth ? "Earthlike" : "Biomes")} world, player at {px},{pz}");
		if (FindGrass(px) is not { } a || FindGrass(px + 30) is not { } b) { Check("found two natural grassy tops to graze", false); Finish(); return; }
		long ia = World.Idx(a.x, a.y, a.z), ib = World.Idx(b.x, b.y, b.z);
		// A: natural grass grazed (the cow's own Graze) stays natural; B: a player's lawn grazed stays the player's
		world.SetBlock(b.x, b.y, b.z, world.GetBlock(b.x, b.y, b.z));   // (put down by the player: the same grass)
		Check("a placed lawn is the player's", !world.IsNatural(b.x, b.y, b.z));
		int ba = world.GetBlock(a.x, a.y, a.z);
		Graze(a.x, a.y, a.z); Graze(b.x, b.y, b.z);
		Check($"natural grass grazed: bare ({world.GetBlock(a.x, a.y, a.z)}), still natural (in Grown)", world.GetBlock(a.x, a.y, a.z) != ba && world.IsNatural(a.x, a.y, a.z) && world.Grown.Contains(ia));
		Check("a player's lawn grazed: bare, still the player's", !GrassFor(world.GetBlock(b.x, b.y, b.z)) && !world.IsNatural(b.x, b.y, b.z) && !world.Grown.Contains(ib));
		// both grow back (World's regrowth) and keep their standing
		world.Grazed[ia] = 0.01f; world.Grazed[ib] = 0.01f;
		for (float t = 0; t < 5 && (world.Grazed.ContainsKey(ia) || world.Grazed.ContainsKey(ib)); t += 0.1f) await Wait(0.1f);
		Check("grown back: natural grass natural again", GrassFor(world.GetBlock(a.x, a.y, a.z)) && world.IsNatural(a.x, a.y, a.z));
		Check("grown back: the player's lawn still the player's", GrassFor(world.GetBlock(b.x, b.y, b.z)) && !world.IsNatural(b.x, b.y, b.z));
		// a chicken pecks a player's crop back a stage: still the player's
		int cy = a.y + 1, cx = a.x, cz = a.z;
		world.SetBlock(cx, a.y, cz, Blocks.Tilled); world.SetBlock(cx, cy, cz, Blocks.CropBlock("potato", 2));
		PeckCrop(cx, cy, cz);
		Check($"a pecked crop goes back a stage ({world.GetBlock(cx, cy, cz)}) and stays the player's", world.GetBlock(cx, cy, cz) == Blocks.CropBlock("potato", 1) && !world.IsNatural(cx, cy, cz));
		world.SetBlock(cx, cy, cz, 0); world.SetBlock(cx, a.y, cz, ba);
		// a natural change on natural ground in a column nobody touched: a deer nibbling a natural sapling
		// (the helper itself, as every listed change uses it)
		int sx = b.x + 3, sz = b.z;
		int sy = -1; for (int y = World.WY - 2; y > 1; y--) if (world.GetBlock(sx, y, sz) != 0) { sy = y + 1; break; }
		if (sy > 0 && world.GetBlock(sx, sy, sz) == 0 && world.IsNatural(sx, sy, sz))
		{
			world.SetNatural(sx, sy, sz, Blocks.Stone);
			Check("SetNatural on a natural spot: in Edits and Grown, natural", world.Edits.ContainsKey(World.Idx(sx, sy, sz)) && world.IsNatural(sx, sy, sz));
			world.SetNatural(sx, sy, sz, 0);
			Check("and changed back by nature: still natural", world.IsNatural(sx, sy, sz));
		}
		// PLAYER-BLOCK COUNT
		if (!earth)
		{
			world.SetBlock(px + 50, 150, pz, Blocks.Stone);
			Check("other world types keep no player-block count", world.BuildsIn((px + 50) >> 4, pz >> 4) == 0 && !world.BuildsNear(px + 50, pz, 32));
			world.SetBlock(px + 50, 150, pz, 0);
		}
		else
		{
			int qx = px + 200, qz = pz + 200, qy = 0;   // (far from the player and the spots above)
			for (int t = 0; t < 10 && !world.ColumnGrown(qx >> 4, qz >> 4); t++) { player.Pos = new Vector3(qx, player.Pos.Y, qz); await Wait(1); }
			for (int y = World.WY - 2; y > 1; y--) { int g = world.GetBlock(qx, y, qz); if (g != 0 && !(Blocks.Get(g)?.Liquid ?? false)) { qy = y; break; } }
			int qcx = qx >> 4, qcz = qz >> 4, n0 = world.BuildsIn(qcx, qcz);
			GD.Print($"NATURALTEST count spot {qx},{qy},{qz}: column {qcx},{qcz} starts at {n0}");
			world.SetBlock(qx, qy + 1, qz, Blocks.Stone);
			Check("a placed Stone counts", world.BuildsIn(qcx, qcz) == n0 + 1);
			Check("builds near within 32 (and the same column)", world.BuildsNear(qx, qz, 0) && world.BuildsNear(qx + 32, qz, 32) && world.BuildsNear(qx + 20, qz + 20, 32));
			bool Brute(int x, int z, int r)
			{   // (every column, the slow way)
				for (int k = 0; k < World.NCX * World.NCZ; k++)
				{
					int ccx = k % World.NCX, ccz = k / World.NCX; if (world.BuildsIn(ccx, ccz) == 0) continue;
					long dx = Math.Max(0, Math.Max(ccx * 16 - x, x - (ccx * 16 + 15))), dz = Math.Max(0, Math.Max(ccz * 16 - z, z - (ccz * 16 + 15)));
					if (dx * dx + dz * dz <= (long)r * r) return true;
				}
				return false;
			}
			var probes = new[] { (qx, qz, 32), (qcx * 16 + 15 + 32, qz, 32), (qcx * 16 + 15 + 33, qz, 32), (qcx * 16 - 23, qcz * 16 - 23, 32), (qcx * 16 - 24, qcz * 16 - 24, 32), (qx + 100, qz, 32), (qx, qz + 64, 48) };
			Check("builds near = every column checked the slow way, at 7 probes (edges at 32 and 33)", probes.All(p => world.BuildsNear(p.Item1, p.Item2, p.Item3) == Brute(p.Item1, p.Item2, p.Item3)));
			Check("the column's east edge: 32 away is near, 33 away isn't (unless another build is)", world.BuildsNear(qcx * 16 + 15 + 32, qz, 32) && (world.BuildsNear(qcx * 16 + 15 + 33, qz, 32) == Brute(qcx * 16 + 15 + 33, qz, 32)));
			world.SetBlock(qx, qy + 1, qz, 0);
			Check("broken again: air doesn't count", world.BuildsIn(qcx, qcz) == n0);
			world.SetBlock(qx, qy, qz, 0);
			Check("a dug hole (air) doesn't count", world.BuildsIn(qcx, qcz) == n0);
			world.SetBlock(qx, qy, qz, Blocks.Water);
			Check("water put down doesn't count", world.BuildsIn(qcx, qcz) == n0);
			world.SetBlock(qx, qy, qz, Blocks.Grass); int n1 = world.BuildsIn(qcx, qcz);
			Check("a placed grassy block counts", n1 == n0 + 1);
			Graze(qx, qy, qz);
			Check("a player's lawn grazed still counts (it stays the player's)", world.BuildsIn(qcx, qcz) == n1);
			// a natural pasture grazed: the spot goes in Edits but doesn't count
			if (FindGrass(qx + 1) is { } c && (c.x >> 4) == qcx && (c.z >> 4) == qcz)
			{
				Graze(c.x, c.y, c.z);
				Check("a natural pasture grazed doesn't count", world.BuildsIn(qcx, qcz) == n1 && world.Edits.ContainsKey(World.Idx(c.x, c.y, c.z)));
			}
			var inc = Enumerable.Range(0, World.NCX * World.NCZ).Select(k => world.BuildsIn(k % World.NCX, k / World.NCX)).ToArray();
			world.RecountBuilds();
			var full = Enumerable.Range(0, World.NCX * World.NCZ).Select(k => world.BuildsIn(k % World.NCX, k / World.NCX)).ToArray();
			Check($"kept up to date = worked out afresh ({inc.Sum()} counted)", inc.SequenceEqual(full));
		}
		Finish();
		void Finish() { GD.Print($"NATURALTEST done: {pass} passed, {fail} failed"); GetTree().Quit(); }
	}
}
