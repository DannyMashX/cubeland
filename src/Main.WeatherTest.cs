using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;

namespace Cubeland;

// (testing, Beta 0.1.6.2) --weathertest: the weather's test lines for the four test worlds, the same lines as the web version's
// window.__weatherLines(), to compare the two editions bit for bit. --weatherworld=NAME only that world; --weatherout=PATH writes
// the lines there (LF) instead of printing them.
//  WEATHERGRID <world> <nx>x<nz> <hash>: every cell's climate [T0, SW, RN, SE, HU, flags (1 sandy, 2 foggy)], rows north to south.
//  WEATHER <world> x= z= c= M= W= P= s= Tn= kind= R=: 12 spots x 9 clocks.
//  WEATHERHASH <world> <hash>: 16 x 16 cells across the world x 24 clocks (each day a minute later), kind x 2048 + R.
//  LIGHTNING <world> M= x= z= sec=: the first 20 bolts in minutes 0-1999; LIGHTNINGHASH <world> n= <hash> over all of them.
//  WEATHERFRAC <world> <biome> cells= clear= .. sand=: each kind's share over 8 years (every 7th minute) at the cells' middles.
// (hashes: FNV-1a 32 bits over whole numbers)
public partial class Main
{
	static void WeatherTest()
	{
		var args = OS.GetCmdlineUserArgs();
		string only = args.FirstOrDefault(a => a.StartsWith("--weatherworld="))?[15..], outPath = args.FirstOrDefault(a => a.StartsWith("--weatherout="))?[13..];
		var lines = new List<string>();
		foreach (var (name, gen, seed, size) in new[] { ("earth777", 4, 777L, 1024), ("earth12345", 4, 12345L, 2048), ("biomes777", 3, 777L, 512), ("hills777", 1, 777L, 512) })
		{
			if (only != null && only != name) continue;
			var sw = System.Diagnostics.Stopwatch.StartNew();
			EarthPlan plan = null; WorldGen wg = null; int wx = size, wz = size;
			if (gen == 4) plan = new EarthPlan(seed, size, World.EarthRoom);
			else if (gen == 3) { var w = new World(seed, 3, 192, size, 1, 0); wg = w.Gen; wx = World.WX; wz = World.WZ; }
			var wt = new Weather(seed, gen, wx, wz, plan, wg);
			string Biome(int bx, int bz) => plan != null ? EarthPlan.BiomeNames[plan.Biome[(bz / plan.Cell) * plan.N + bx / plan.Cell]] : wg != null ? WorldGen.BiomeNames[wg.BiomeAt(bx, bz)] : "all";
			WeatherLines(name, wt, wx, wz, Biome, lines);
			GD.Print($"(weathertest {name}: {sw.ElapsedMilliseconds} ms)");
		}
		if (outPath != null) System.IO.File.WriteAllText(outPath, string.Join("\n", lines) + "\n");
		else foreach (var l in lines) GD.Print(l);
	}
	static void WeatherLines(string name, Weather w, int wx, int wz, Func<int, int, string> biome, List<string> outl)
	{
		static uint Fnv(uint h, long v) => unchecked((h ^ (uint)(int)v) * 16777619);
		static string Hex(uint h) => h.ToString("x8");
		var ic = CultureInfo.InvariantCulture; int nx = w.CellsX, nz = w.CellsZ, C = w.CellSize;
		uint h = 2166136261;
		for (int cz = 0; cz < nz; cz++) for (int cx = 0; cx < nx; cx++)
		{
			var c = w.Climate(cx, cz);
			foreach (long v in new long[] { c.t0, c.sw, c.rn, c.se, c.hu, (c.sandy ? 1 : 0) | (c.foggy ? 2 : 0) }) h = Fnv(h, v);
		}
		outl.Add($"WEATHERGRID {name} {nx}x{nz} {Hex(h)}");
		for (int j = 0; j < 12; j++)
		{
			int x = (397 * j + 64) % wx, z = (263 * j + 96) % wz;
			foreach (double c in new[] { 0, 240, 1499.5, 2399.9, 8200, 22200, 52200, 72123, 129634 })
			{
				var r = w.At(x, z, c);
				outl.Add($"WEATHER {name} x={x} z={z} c={c.ToString("F1", ic)} M={Weather.Minute(c)} W={r.W} P={r.P} s={r.S} Tn={r.Tn} kind={r.Kind} R={r.R}");
			}
		}
		h = 2166136261;
		for (int k = 0; k < 24; k++) for (int j = 0; j < 16; j++) for (int i = 0; i < 16; i++)
		{
			var r = w.AtCell((int)Weather.FDiv(i * nx, 16), (int)Weather.FDiv(j * nz, 16), (long)Math.Floor((2460 * k + 37.5) / 60));
			h = Fnv(h, r.Kind * 2048 + r.R);
		}
		outl.Add($"WEATHERHASH {name} {Hex(h)}");
		h = 2166136261; int nb = 0;
		for (long M = 0; M < 2000; M++)
			foreach (var (lx, lz) in w.LatticeCells(M))
				foreach (var (x, z, sec) in w.BoltsIn(M, lx, lz))
				{
					if (nb < 20) outl.Add($"LIGHTNING {name} M={M} x={x} z={z} sec={sec}");
					nb++; foreach (long v in new[] { M, x, z, sec }) h = Fnv(h, v);
				}
		outl.Add($"LIGHTNINGHASH {name} n={nb} {Hex(h)}");
		var by = new Dictionary<string, (int cells, int[] n)>();
		for (int cz = 0; cz < nz; cz++) for (int cx = 0; cx < nx; cx++)
		{
			string b = biome(C * cx + C / 2, C * cz + C / 2);
			if (!by.TryGetValue(b, out var e)) e = (0, new int[8]);
			e.cells++;
			for (long M = 0; M < 7680; M += 7) e.n[w.AtCell(cx, cz, M).Kind]++;   // (every 7th minute for 8 years: 1098 samples)
			by[b] = e;
		}
		foreach (var b in by.Keys.OrderBy(k => k, StringComparer.Ordinal))
		{
			var e = by[b]; double t = e.cells * 1098.0;
			outl.Add($"WEATHERFRAC {name} {b} cells={e.cells} " + string.Join(" ", Weather.Names.Select((k, i) => $"{k}={(e.n[i] / t).ToString("F3", ic)}")));
		}
		// SOAK: at the 12 spots, the minutes M = 0..7679 that soak open tilled soil (rain or thunder in some minute M-9 .. M, the
		// minutes before 0 as the function gives them): how many, and the first; SOAKHASH: the soaked bits, spots then minutes
		h = 2166136261; int total = 0, wm = Nums.N.WEATHER.rainWetMinutes;
		for (int j = 0; j < 12; j++)
		{
			int x = (397 * j + 64) % wx, z = (263 * j + 96) % wz, cx = (int)Weather.FDiv(x, C), cz = (int)Weather.FDiv(z, C);
			var rains = new bool[7680 + wm - 1];   // (rains[k]: minute k - (wm - 1))
			for (int k = 0; k < rains.Length; k++) rains[k] = Weather.Rains(w.AtCell(cx, cz, k - (wm - 1)).Kind);
			int n = 0, first = -1, inWindow = 0;
			for (int k = 0; k < wm - 1; k++) if (rains[k]) inWindow++;
			for (int M = 0; M < 7680; M++)
			{
				if (rains[M + wm - 1]) inWindow++;
				bool soaked = inWindow > 0;
				if (soaked) { n++; if (first < 0) first = M; }
				h = Fnv(h, soaked ? 1 : 0);
				if (rains[M]) inWindow--;
			}
			total += n;
			outl.Add($"SOAK {name} x={x} z={z} wet={n} first={first}");
		}
		outl.Add($"SOAKHASH {name} n={total} {Hex(h)}");
	}
}
