using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Cubeland;

// (testing, Beta 0.1.7.0) --winterlines [--winterout=FILE]: the joint winter test's land lines (draft 2 section 10, as the web
// version worded them on 2026-11-30): the TEST BUILD at the land's test spot, then at each of its 3 clocks the 8 SNOWCOL lines,
// SNOWHASH, ICEHASH and ICICLEHASH. One land a run (with --play --nomobs --shot=... --stay=2000):
//   earth777 --earth --seed=777 --size=1024; earth12345 --earth --seed=12345 --size=2048; biomes777 --biomes --seed=777 --size=512;
//   hills777 --seed=777 --size=512 (both --short)
public partial class Main
{
	// (test, for picking the panorama) --snowscan=x,z: the snow's base (layers) at a spot, and its cell's weather, each game
	// day's noon-ish minute (20) through the first two years: SNOWSCAN M=<M> day=<d> base=<b> kind=<k> frozen=<0|1> drips=<n>
	void SnowScan(string at)
	{
		var xz = at.Split(','); int x = int.Parse(xz[0]), z = int.Parse(xz[1]); var w = world.Weather; var wt = world.Wint ?? new Winter(w, world.Plan);
		int C = w.CellSize, cx = (int)Weather.FDiv(x, C), cz = (int)Weather.FDiv(z, C);
		for (long M = 20; M < 1920; M += 40)
			GD.Print($"SNOWSCAN M={M} day={M / 40} base={wt.Base(x, z, (a, b) => wt.Depth(a, b, M))} kind={w.AtCell(cx, cz, M).Kind} frozen={(wt.Frozen(cx, cz, M) ? 1 : 0)} drips={wt.Drips(cx, cz, M)}");
	}
	// the TEST BUILD at a test spot (also the MIXWINTER test's): g, the posts', the wall's and the pond pit's TOPs, all read before
	// anything is built; then the roof on its posts, the wall, the pond's pit cleared top-down to g + 2, and the pond
	(int g, int[] posts, int[] wall) WinterTestBuild(int x0, int z0)
	{
		int g = world.SnowTop(x0, z0);
		var posts = new[] { (x0 - 3, z0 - 3), (x0 + 3, z0 - 3), (x0 - 3, z0 + 3), (x0 + 3, z0 + 3) }.Select(c => (c.Item1, c.Item2, top: world.SnowTop(c.Item1, c.Item2))).ToArray();
		var wallTop = Enumerable.Range(z0 - 3, 7).Select(z => world.SnowTop(x0 + 8, z)).ToArray();
		var pitTop = new int[5, 5]; for (int z = z0 - 2; z <= z0 + 2; z++) for (int x = x0 + 10; x <= x0 + 14; x++) pitTop[z - z0 + 2, x - x0 - 10] = world.SnowTop(x, z);
		void Put(int x, int y, int z, int id) => world.SetBlock(x, y, z, id);
		for (int z = z0 - 3; z <= z0 + 3; z++) for (int x = x0 - 3; x <= x0 + 3; x++) Put(x, g + 5, z, Blocks.Stone);
		foreach (var (px, pz, top) in posts) for (int y = top + 1; y <= g + 4; y++) Put(px, y, pz, Blocks.Stone);
		for (int z = z0 - 3; z <= z0 + 3; z++) for (int y = wallTop[z - z0 + 3] + 1; y <= g + 3; y++) Put(x0 + 8, y, z, Blocks.Stone);
		for (int z = z0 - 2; z <= z0 + 2; z++) for (int x = x0 + 10; x <= x0 + 14; x++)   // (the pond's pit: each column cleared from its TOP down to g + 2, so nothing falls)
			for (int y = pitTop[z - z0 + 2, x - x0 - 10]; y >= g + 2; y--) Put(x, y, z, 0);
		for (int z = z0 - 2; z <= z0 + 2; z++) for (int x = x0 + 10; x <= x0 + 14; x++)
		{
			bool inner = Math.Abs(z - z0) <= 1 && x >= x0 + 11 && x <= x0 + 13;
			if (inner) Put(x, g, z, Blocks.Stone);
			Put(x, g + 1, z, inner ? Blocks.Water : Blocks.Stone);
		}
		return (g, posts.Select(q => q.top).ToArray(), wallTop);
	}
	int WinterIdOf(int x, int y, int z, int b) => b == World.Icicle ? World.Icicle * 4 + world.IcicleStage(x, y, z) : b;
	static uint WinterFnv(uint h, int v) { for (int k = 0; k < 4; k++) { h ^= (uint)(v >> (8 * k)) & 255; h *= 16777619; } return h; }
	// SNOWHASH, ICEHASH, ICICLEHASH at the minute the winter is now worked out for (the 96 x 96 columns round x0, z0)
	string[] WinterHashes(string land, int x0, int z0, long M)
	{
		uint[] h = { 2166136261, 2166136261, 2166136261 }; int[] n = new int[3]; int rivers = 0;
		for (int x = x0 - 48; x < x0 + 48; x++) for (int z = z0 - 48; z < z0 + 48; z++)
		{
			if (x < 0 || z < 0 || x >= World.WX || z >= World.WZ) continue;
			foreach (var (y, b) in world.WinterShown(x, z).OrderBy(p => p.y))
			{
				int k = Blocks.IsSnow(b) || Blocks.SnowIn(b) > 0 ? 0 : b == Blocks.Ice ? 1 : 2;
				h[k] = WinterFnv(WinterFnv(WinterFnv(WinterFnv(h[k], x), y), z), WinterIdOf(x, y, z, b)); n[k]++;
			}
			for (int y = Math.Min(World.WY, world.ChunkTop[(z >> 4) * World.NCX + (x >> 4)]) - 1; y >= 0; y--)
			{
				int b = world.GetBlock(x, y, z); if (b == 0) continue;
				if (b >= 3891 && b <= 3915) rivers++;
				break;
			}
		}
		return new[] { $"SNOWHASH {land} M={M} n={n[0]} {h[0]:x8}", $"ICEHASH {land} M={M} n={n[1]} rivers={rivers} {h[1]:x8}", $"ICICLEHASH {land} M={M} n={n[2]} {h[2]:x8}" };
	}
	bool winterLined;
	void WinterLinesTick()
	{
		if (winterLined || menuOpen || world?.Weather == null || shotTimer < 0.3f) return;
		winterLined = true;
		if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--snowscan=")) is { } ss) { SnowScan(ss[11..]); GetTree().Quit(); return; }
		if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--snowmap=")) is { } sm && world.Plan is { } pl)
		{   // (test, for picking the panorama) an Earthlike world's land cells by their snow depth at minute M (deepest first, 60 of them):
			// SNOWMAP cell=<cx>,<cz> mid=<x>,<z> d=<d> biome=<name> elev=<plan Elev> lake=<blocks to a lake> sea=<blocks to the sea>
			long M = long.Parse(sm[10..]); var wt = world.Wint ?? new Winter(world.Weather, pl); int C = world.Weather.CellSize; var rows = new List<(long d, string s)>();
			for (int cz = 0; cz < world.Weather.CellsZ; cz++) for (int cx = 0; cx < world.Weather.CellsX; cx++)
			{
				int x = cx * C + C / 2, z = cz * C + C / 2, i = Math.Min(pl.N - 1, z / pl.Cell) * pl.N + Math.Min(pl.N - 1, x / pl.Cell);
				if (pl.Sea[i]) continue;
				long d = wt.Depth(cx, cz, M);
				rows.Add((d, $"SNOWMAP cell={cx},{cz} mid={x},{z} d={d} biome={EarthPlan.BiomeNames[pl.Biome[i]]} elev={pl.Elev[i]:0.0} lake={pl.LakeDist[i] * pl.Cell:0} sea={pl.SeaDist[i] * pl.Cell:0}"));
			}
			foreach (var r in rows.OrderByDescending(r => r.d).Take(60)) GD.Print(r.s);
			GetTree().Quit(); return;
		}
		string land = (current.Gen == 4 ? "earth" : current.Gen == 3 ? "biomes" : "hills") + world.Gen.Seed;
		var spots = new Dictionary<string, (int x, int z, long[] clocks)> {
			["earth777"] = (848, 144, new long[] { 708, 797, 1299 }), ["earth12345"] = (240, 1776, new long[] { 480, 748, 952 }),
			["biomes777"] = (208, 80, new long[] { 727, 965, 1144 }), ["hills777"] = (256, 256, new long[] { 713, 897, 1014 }) };
		var lines = new List<string>();
		if (!spots.TryGetValue(land, out var sp)) { GD.Print("WINTERLINES not a test land: " + land); GetTree().Quit(); return; }
		var (x0, z0, clocks) = sp;
		player.Pos = new Vector3(x0 + 0.5f, player.Pos.Y, z0 + 0.5f); player.Vel = Vector3.Zero; player.Flying = true;
		if (world.Lazy) GrowNow(x0 >> 4, z0 >> 4, 6);
		var (g, posts, wallTop) = WinterTestBuild(x0, z0);
		GD.Print($"WINTERLINES {land} g={g} posts {string.Join(",", posts)} wall {string.Join(",", wallTop)}");
		for (int z = z0 - 1; z <= z0 + 1; z++) for (int x = x0 + 11; x <= x0 + 13; x++)   // (the pond as built: its real blocks g-1 .. g+4)
			GD.Print($"WINTERPOND {land} {x},{z} " + string.Join(" ", Enumerable.Range(g - 1, 6).Select(y => $"{y}:{world.GetBlock(x, y, z)}")));
		(int dx, int dz)[] cols = { (0, 0), (-3, 0), (-12, 0), (7, 0), (9, 0), (10, 0), (11, 1), (12, 0) };
		foreach (long M in clocks)
		{
			sky.Clock = M * 60 + 1; world.WinterNow(x0, z0, 80);
			foreach (var (dx, dz) in cols)
			{
				int x = x0 + dx, z = z0 + dz;
				var e = world.WinterShown(x, z).OrderByDescending(p => p.y).Select(p => $"{p.y}:{WinterIdOf(x, p.y, z, p.id)}").ToList();
				lines.Add($"SNOWCOL {land} M={M} {x},{z} base={world.WinterBase(x, z)} top={world.SnowTop(x, z)} {(e.Count > 0 ? string.Join(" ", e) : "-")}");
			}
			lines.AddRange(WinterHashes(land, x0, z0, M));
		}
		foreach (var l in lines) GD.Print(l);
		if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--winterout=")) is { } wo) System.IO.File.WriteAllText(wo[12..], string.Join("\n", lines) + "\n");
		GD.Print("WINTERLINES done");
		GetTree().Quit();
	}
}
