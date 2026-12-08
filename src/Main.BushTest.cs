using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Cubeland;

// (testing, Beta 0.1.8.0) --bushtest: the berry bushes' stage lines, the same as the web version's, to compare the editions
// (rules draft 2, section 2). BUSHYEAR <world> kind= x= z= <72 digits>: the stage shown on days 0-71, no picks (0 bare, 1 leafy,
// 2 flowering, 3 ripe); BUSHW <world> x= z= Ts|DRY <24 numbers>: days 0-23's blended warmth and dry share at each day's first minute.
// --bushout=PATH writes the lines there (LF) instead of printing them.
// --bushstageout=PATH: web's BUSHSTAGE lines too (2026-12-07), written there (LF): the same two worlds, a 4 x 4 grid of spots
// (x = (2i + 1) size / 8, z = (2j + 1) size / 8, z outer), every kind; earth777 also the guavas at 688,272 and 300,200. For each spot
// and kind: BUSHSTAGE D=0 and D=480 (48 days each, no picks); BUSHPICK p=<p1> (p1: the first ripe day in 480-527, days p1..p1+47
// picked on p1 while D - p1 < 24; "p=-: none" with no ripe day); BUSHPICK p=503 (picked on day 503, the year's last day, the same way).
public partial class Main
{
	static void BushTest()
	{
		var args = OS.GetCmdlineUserArgs(); string outPath = args.FirstOrDefault(a => a.StartsWith("--bushout="))?[10..];
		var lines = new List<string>(); var stageLines = new List<string>(); string stageOut = args.FirstOrDefault(a => a.StartsWith("--bushstageout="))?[15..];
		foreach (var (name, gen, seedText, size, spots) in new[] {
			("pumpkin768", 3, "pumpkin", 768, new[] { (387, 383), (100, 50), (100, 700) }),
			("earth777", 4, "777", 1024, new[] { (300, 200), (300, 800), (512, 512), (688, 272) }) })
		{
			long seed = Worlds.SeedFrom(seedText);
			EarthPlan plan = null; WorldGen wg = null; int wx = size, wz = size;
			if (gen == 4) plan = new EarthPlan(seed, size, World.EarthRoom);
			else { var w = new World(seed, 3, 192, size, 1, 0); wg = w.Gen; wx = World.WX; wz = World.WZ; }
			var sl = new SeasonLook(new Weather(seed, gen, wx, wz, plan, wg), gen == 4, wz);
			if (stageOut != null)
			{
				var grid = new List<(int x, int z)>(); for (int j = 0; j < 4; j++) for (int i = 0; i < 4; i++) grid.Add(((2 * i + 1) * size / 8, (2 * j + 1) * size / 8));
				var extra = gen == 4 ? new[] { (688, 272), (300, 200) } : Array.Empty<(int, int)>();
				foreach (var (x, z) in grid.Concat(extra.Select(e => (e.Item1, e.Item2))))
				{
					var got = new Dictionary<long, (int, int)>();
					(int ts, int dry) Day(long k) { if (!got.TryGetValue(k, out var v)) { var b = sl.BlendAt(x, z, sl.Minute(40 * k)); got[k] = v = (b.Ts, b.Dry); } return v; }
					var (_, south) = Sky.PlaceOf(gen == 4, z, wz); int h = Bushes.GuavaShift(seed, x, z);
					foreach (int kind in grid.Contains((x, z)) ? Enumerable.Range(0, Blocks.BushKinds.Length) : new[] { Bushes.Guava })
					{
						string head = $"{name} x={x} z={z} kind={Blocks.BushKinds[kind]}";
						string Run(long from, long p) { var sb = new System.Text.StringBuilder(); for (long D = from; D < from + 48; D++) sb.Append(Bushes.Stage(kind, D, Day, h, south, p >= 0 && D - p < Bushes.Year ? p : -1)); return sb.ToString(); }
						stageLines.Add($"BUSHSTAGE {head} D=0: {Run(0, -1)}");
						stageLines.Add($"BUSHSTAGE {head} D=480: {Run(480, -1)}");
						long p1 = -1; for (long D = 480; D < 528 && p1 < 0; D++) if (Bushes.Stage(kind, D, Day, h, south, -1) == 3) p1 = D;
						stageLines.Add(p1 < 0 ? $"BUSHPICK {head} p=-: none" : $"BUSHPICK {head} p={p1}: {Run(p1, p1)}");
						stageLines.Add($"BUSHPICK {head} p=503: {Run(503, 503)}");
					}
				}
			}
			foreach (var (x, z) in spots)
			{
				var got = new Dictionary<long, (int, int)>();
				(int ts, int dry) Day(long k) { if (!got.TryGetValue(k, out var v)) { var b = sl.BlendAt(x, z, sl.Minute(40 * k)); got[k] = v = (b.Ts, b.Dry); } return v; }
				var (_, south) = Sky.PlaceOf(gen == 4, z, wz); int h = Bushes.GuavaShift(seed, x, z);
				for (int kind = 0; kind < Blocks.BushKinds.Length; kind++)
				{
					var sb = new System.Text.StringBuilder();
					for (long D = 0; D < 72; D++) sb.Append(Bushes.Stage(kind, D, Day, h, south, -1));
					lines.Add($"BUSHYEAR {name} kind={Blocks.BushKinds[kind]} x={x} z={z} {sb}");
				}
				lines.Add($"BUSHW {name} x={x} z={z} Ts {string.Join(" ", Enumerable.Range(0, 24).Select(k => Day(k).ts))}");
				lines.Add($"BUSHW {name} x={x} z={z} DRY {string.Join(" ", Enumerable.Range(0, 24).Select(k => Day(k).dry))}");
			}
		}
		if (stageOut != null) System.IO.File.WriteAllText(stageOut, string.Join("\n", stageLines) + "\n");
		if (outPath != null) System.IO.File.WriteAllText(outPath, string.Join("\n", lines) + "\n");
		else foreach (var l in lines) GD.Print(l);
	}
}
