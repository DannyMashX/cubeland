using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Cubeland;

// (testing, Beta 0.1.7.0) --snowtest: winter's test lines for the four test worlds (the weather test's), the same lines as the web
// version's, to compare the two editions bit for bit. --snowcells=PATH takes the cells from a file of SNOWCELL lines (the web
// version's), in their order; --weatherworld=NAME only that world; --snowout=PATH writes the lines there (LF).
//  SNOWCELL <land> <cx>,<cz> way=<dx>,<dz> M=<M> kind=<k> R=<R> Tn=<Tn> d=<d>: every 10 minutes from day 12 to day 36.
//  ICEYEAR <land> <cx>,<cz> frozen= firstFrozen= firstOpen= drips= warm= icicle= full= hash=: the same cells and window.
//  SNOWSELF <land> cells= tn= fold=: the self-checks (TnAt = AtCell's tn; the fold = the minute-by-minute steps), 0 = all agree.
public partial class Main
{
	static void SnowTest()
	{
		var args = OS.GetCmdlineUserArgs();
		string only = args.FirstOrDefault(a => a.StartsWith("--weatherworld="))?[15..], outPath = args.FirstOrDefault(a => a.StartsWith("--snowout="))?[10..];
		string cellsPath = args.FirstOrDefault(a => a.StartsWith("--snowcells="))?[12..];
		var given = new Dictionary<string, List<(int, int)>>();
		if (cellsPath != null)
			foreach (var l in System.IO.File.ReadAllLines(cellsPath))
			{
				var p = l.Split(' '); if (p.Length < 5 || p[0] != "SNOWCELL" || p[4] != "M=480") continue;   // (each cell's first line: a cell can come twice)
				var c = p[2].Split(','); var cell = (int.Parse(c[0]), int.Parse(c[1]));
				if (!given.TryGetValue(p[1], out var list)) given[p[1]] = list = new();
				list.Add(cell);
			}
		var lines = new List<string>();
		foreach (var (name, gen, seed, size) in new[] { ("earth777", 4, 777L, 1024), ("earth12345", 4, 12345L, 2048), ("biomes777", 3, 777L, 512), ("hills777", 1, 777L, 512) })
		{
			if (only != null && only != name) continue;
			var sw = System.Diagnostics.Stopwatch.StartNew();
			EarthPlan plan = null; WorldGen wg = null; int wx = size, wz = size;
			if (gen == 4) plan = new EarthPlan(seed, size, World.EarthRoom);
			else if (gen == 3) { var w = new World(seed, 3, 192, size, 1, 0); wg = w.Gen; wx = World.WX; wz = World.WZ; }
			var wt = new Weather(seed, gen, wx, wz, plan, wg);
			var cells = given.TryGetValue(name, out var gl) ? gl : DefaultSnowCells(wt);
			SnowLines(name, new Winter(wt, plan), cells, lines);
			GD.Print($"(snowtest {name}: {cells.Count} cells, {sw.ElapsedMilliseconds} ms)");
		}
		if (outPath != null) System.IO.File.WriteAllText(outPath, string.Join("\n", lines) + "\n");
		else foreach (var l in lines) GD.Print(l);
	}
	// (until the web version's list is in: the 6 x 6 cells round the world's middle)
	static List<(int, int)> DefaultSnowCells(Weather w)
	{
		var l = new List<(int, int)>(); int mx = w.CellsX / 2 - 3, mz = w.CellsZ / 2 - 3;
		for (int j = 0; j < 6; j++) for (int i = 0; i < 6; i++) l.Add((mx + i, mz + j));
		return l;
	}
	static void SnowLines(string name, Winter win, List<(int cx, int cz)> cells, List<string> outl)
	{
		var w = win.Weather; const long W0 = 12 * 40, W1 = 36 * 40;
		int tnBad = 0, foldBad = 0; var ice = new List<string>();
		foreach (var (cx, cz) in cells)
		{
			// the warmth for every minute the look-backs can reach (from minute 0)
			long lo = Math.Max(0, W0 - Winter.Year - 1); var tnA = new long[W1 - lo];
			for (long m = lo; m < W1; m++) tnA[m - lo] = w.TnAt(cx, cz, m);
			long Tn(long m) => tnA[m - lo];
			for (long m = W0; m < W1; m += 97) if (w.AtCell(cx, cz, m).Tn != Tn(m)) tnBad++;
			// SNOWCELL: the fold at the window's start, then the minutes stepped on (a reset sets 0)
			var (dx, dz) = win.DriftWay(cx, cz);
			long d = win.Depth(cx, cz, W0, Tn); uint hd = 2166136261;
			for (long M = W0; M < W1; M++)
			{
				if (M > W0) d = win.IsReset(cx, cz, M, Tn) ? 0 : win.Step(cx, cz, M, d);
				if (M % 120 == 61 && win.Depth(cx, cz, M, Tn) != d) foldBad++;
				for (int b = 0; b < 4; b++) hd = unchecked((hd ^ (uint)(((int)d >> (8 * b)) & 255)) * 16777619);   // (d's 4 bytes, low first)
				if (M % 10 != 0) continue;
				var r = w.AtCell(cx, cz, M);
				outl.Add($"SNOWCELL {name} {cx},{cz} way={dx},{dz} M={M} kind={r.Kind} R={r.R} Tn={r.Tn} d={d}");
			}
			outl.Add($"SNOWCELLHASH {name} {cx},{cz} {hd:x8}");
			// ICEYEAR
			int frozen = 0, drips = 0, warm = 0, icicle = 0, full = 0; long firstFrozen = -1, firstOpen = -1; uint h = 2166136261;
			for (long M = W0; M < W1; M++)
			{
				bool f = Winter.Frozen(M, Tn); int k = Winter.Drips(M, Tn);
				if (f) { frozen++; if (firstFrozen < 0) firstFrozen = M; } else if (firstOpen < 0) firstOpen = M;
				if (M >= 1 && Tn(M) < Nums.N.ICE.dripAt && Tn(M - 1) >= Nums.N.ICE.dripAt) drips++;
				if (Tn(M) > Nums.N.ICE.meltAbove) warm++;
				if (k >= 1) icicle++; if (k >= 2) full++;
				h = unchecked((h ^ (uint)((f ? 1 : 0) + 2 * Math.Min(2, k))) * 16777619);
			}
			ice.Add($"ICEYEAR {name} {cx},{cz} frozen={frozen} firstFrozen={firstFrozen} firstOpen={firstOpen} drips={drips} warm={warm} icicle={icicle} full={full} hash={h:x8}");
		}
		outl.AddRange(ice);   // (the web version's order: each cell's SNOWCELL lines and hash, then the land's ICEYEAR lines)
		GD.Print($"SNOWSELF {name} cells={cells.Count} tn={tnBad} fold={foldBad}");
	}
}
