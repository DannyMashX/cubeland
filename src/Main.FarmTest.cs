using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Cubeland;

// (testing, Beta 0.1.6.5 groundwork) --farmtest: seasonal farming's test lines (rules draft 2, section 8) for the four test worlds,
// the same lines as the web version's, to compare the two editions byte for byte. --weatherworld=NAME only that world;
// --farmout=PATH writes the lines there (LF) instead of printing them. Per world:
//  CROPWARM <world> x= z= M= Ts= Tn= DRY=: the block's blended warmth at the 12 SEASONLOOK spots, M = 20, 260, 500, 740.
//  CROPRUN <world> <crop> <wet|dry|fert> x= z= M0= @<minute|second> <n>@<step> .. ripe@<step> melon@<step> .. | withered@<step> |
//   waiting: a crop planted at M0 (y = 100, the soil as given) stepped until ripe (a vine: 3 melons, each picked at once) or
//   withered, else 24 days. Spots: the 3 DRAWHASH spots (and earth777's savanna 368,600); M0 = 7, 247, 487, 727.
//  SAPLINGRUN <world> <oak|cherry> x= z= M0= @<unit> grown@<step> | waiting: the same spots and M0 (room given).
//  FRUITDAY <world> day= cherry= orange= juniper= dates=: the middle spot at minute 40 day + 20.
//  CROPHASH <world> <hash>: FNV-1a 32 over the characters of the world's lines (no line ends), in order.
// --farmtest --harvest: only the HARVEST lines (the harvests-a-year table for Ideas): HARVEST <world> <place> x= z= <crop> <wet|dry>
//  harvests= withered=: one year (minutes 0-959) of an empty plot planted whenever the warmth is in the crop's window and above its
//  frost mark (the planted crop takes that step too), picked the step it's ripe (a vine: each melon, picked at once; the vine stays
//  until it withers) and planted again from the next step; a withered one is cleared and the plot waits for planting weather.
// --catchuptest (with --earth --play --shot): CATCHUP <world> M0= live <hash> <counts> caught <hash> <counts>: a test plot in the
//  temperate woods column (the harvest table's woods spot) stepped live for 10 days, against the same plot dropped at once and caught up 10 days later.
public partial class Main
{
	static readonly string[] FarmCrops = { "turnip", "potato", "grain", "flax", "corn", "cantaloupe" };
	static int CropStart(string crop) => crop == "grain" ? Blocks.GrainStages[0] : Blocks.CropBlock(crop, 0);
	static void FarmTest()
	{
		var args = OS.GetCmdlineUserArgs();
		string only = args.FirstOrDefault(a => a.StartsWith("--weatherworld="))?[15..], outPath = args.FirstOrDefault(a => a.StartsWith("--farmout="))?[10..];
		var lines = new List<string>();
		foreach (var (name, gen, seed, size) in new[] { ("earth777", 4, 777L, 1024), ("earth12345", 4, 12345L, 2048), ("biomes777", 3, 777L, 512), ("hills777", 1, 777L, 512) })
		{
			if (only != null && only != name) continue;
			var sw = System.Diagnostics.Stopwatch.StartNew();
			EarthPlan plan = null; WorldGen wg = null; int wx = size, wz = size;
			if (gen == 4) plan = new EarthPlan(seed, size, World.EarthRoom);
			else if (gen == 3) { var w = new World(seed, 3, 192, size, 1, 0); wg = w.Gen; wx = World.WX; wz = World.WZ; }
			var sl = new SeasonLook(new Weather(seed, gen, wx, wz, plan, wg), gen == 4, wz);
			if (args.Contains("--farmspots") && plan != null) { FarmSpotsLine(name, sl, plan); continue; }
			if (args.Contains("--harvest")) { HarvestLines(name, sl, wx, wz, seed, gen == 4, lines); continue; }
			int first = lines.Count;
			FarmLines(name, sl, wx, wz, seed, gen == 4, lines);
			uint h = 2166136261;
			for (int k = first; k < lines.Count; k++) foreach (char ch in lines[k]) h = unchecked((h ^ ch) * 16777619);
			lines.Add($"CROPHASH {name} {h:x8}");
			GD.Print($"(farmtest {name}: {sw.ElapsedMilliseconds} ms)");
		}
		if (outPath != null) System.IO.File.WriteAllText(outPath, string.Join("\n", lines) + "\n");
		else foreach (var l in lines) GD.Print(l);
	}
	static void FarmLines(string name, SeasonLook sl, int wx, int wz, long seed, bool earth, List<string> outl)
	{
		string unit = earth ? "minute" : "second"; long L = World.StepLen(earth), perDay = 2400 / L;
		// a spot's blended warmth by minute (worked out once a minute)
		Func<long, SeasonLook.Blended> Warm(int x, int z)
		{
			long m = long.MinValue; SeasonLook.Blended b = default;
			return M => { if (M != m) { m = M; b = sl.BlendAt(x, z, sl.Minute(M)); } return b; };
		}
		for (int j = 0; j < 12; j++)
		{
			int x = (397 * j + 64) % wx, z = (263 * j + 96) % wz;
			foreach (long M in new long[] { 20, 260, 500, 740 }) { var b = sl.BlendAt(x, z, sl.Minute(M)); outl.Add($"CROPWARM {name} x={x} z={z} M={M} Ts={b.Ts} Tn={b.Tn} DRY={b.Dry}"); }
		}
		var spots = new List<(int, int)> { (wx / 2, wz / 2), (wx / 4, wz / 4), (3 * wx / 4, 3 * wz / 4) };
		if (name == "earth777") spots.Add((368, 600));
		const int y = 100;
		foreach (var (x, z) in spots)
			foreach (long M0 in new long[] { 7, 247, 487, 727 })
			{
				var warm = Warm(x, z); long s0 = M0 * 60 / L, sEnd = s0 + 24 * perDay;
				foreach (string crop in FarmCrops)
					foreach (var (soilName, soil) in new[] { ("wet", Blocks.WetTilled), ("dry", Blocks.Tilled), ("fert", Blocks.WetFertilized) })
					{
						int id = CropStart(crop), ticks = 0, melons = 0; var ev = new List<string>(); string end = "waiting";
						for (long s = s0; s < sEnd; s++)
						{
							var r = World.CropStep(seed, earth, id, soil, ref ticks, warm(earth ? s : Weather.FDiv(s, 60)), s, x, y, z);
							if (r == World.Step.Withers) { end = $"withered@{s}"; break; }
							if (r == World.Step.Grows)
							{
								id = Blocks.CropNext(id); ev.Add($"{World.CropStage(id)}@{s}");
								bool vine = Blocks.B[id] is { Crop: "cantaloupe", Stage: 3 };
								if (vine || !Blocks.CropGrows(id)) ev.Add($"ripe@{s}");
								if (!vine && !Blocks.CropGrows(id)) { end = null; break; }
							}
							if (r == World.Step.Melon) { ev.Add($"melon@{s}"); if (++melons == 3) { end = null; break; } }
						}
						if (end != null) ev.Add(end);
						outl.Add($"CROPRUN {name} {crop} {soilName} x={x} z={z} M0={M0} @{unit} {string.Join(" ", ev)}");
					}
				foreach (string tree in new[] { "oak", "cherry" })
				{
					int ticks = 0; string got = "waiting";
					for (long s = s0; s < sEnd; s++)
						if (World.SaplingStep(seed, earth, ref ticks, warm(earth ? s : Weather.FDiv(s, 60)), s, x, y, z) == World.Step.Grows) { got = $"grown@{s}"; break; }
					outl.Add($"SAPLINGRUN {name} {tree} x={x} z={z} M0={M0} @{unit} {got}");
				}
			}
		var (fx, fz) = spots[0];
		for (int d = 0; d < 24; d++)
		{
			long M = 40 * d + 20;
			outl.Add($"FRUITDAY {name} day={d} cherry={(World.FruitShows(sl, 1, fx, fz, M) ? 1 : 0)} orange={(World.FruitShows(sl, 2, fx, fz, M) ? 1 : 0)} juniper={(World.FruitShows(sl, 3, fx, fz, M) ? 1 : 0)} dates=1");
		}
	}
	// the harvest table's places: Earthlike lands (from --farmspots: each biome's middle-warmth cell) and the other worlds' middles
	static readonly Dictionary<string, (string place, int x, int z)[]> HarvestPlaces = new()
	{
		["earth777"] = new[] { ("woods", 208, 752), ("taiga", 848, 880), ("rainforest", 80, 496), ("savanna", 368, 600) },
		["earth12345"] = new[] { ("woods", 1200, 1584), ("taiga", 1200, 1744), ("rainforest", 1360, 912), ("plains", 1296, 592) },
		["biomes777"] = new[] { ("middle", 256, 256) },
		["hills777"] = new[] { ("middle", 256, 256) },
	};
	static void HarvestLines(string name, SeasonLook sl, int wx, int wz, long seed, bool earth, List<string> outl)
	{
		long L = World.StepLen(earth), steps = 960 * 60 / L; const int y = 100;
		foreach (var (place, x, z) in HarvestPlaces[name])
		{
			var warm = new SeasonLook.Blended[960];
			for (int M = 0; M < 960; M++) warm[M] = sl.BlendAt(x, z, sl.Minute(M));
			foreach (string crop in FarmCrops)
			{
				var f = Nums.N.FARMSEASON.crops[crop];
				foreach (var (soilName, soil) in new[] { ("wet", Blocks.WetTilled), ("dry", Blocks.Tilled) })
				{
					int id = 0, ticks = 0, harvests = 0, withered = 0;
					for (long s = 0; s < steps; s++)
					{
						var w = warm[earth ? s : Weather.FDiv(s, 60)];
						if (id == 0) { if (w.Ts < f.low || w.Ts > f.high || w.Tn < f.frost) continue; id = CropStart(crop); ticks = 0; }
						var r = World.CropStep(seed, earth, id, soil, ref ticks, w, s, x, y, z);
						if (r == World.Step.Withers) { withered++; id = 0; }
						else if (r == World.Step.Melon) harvests++;
						else if (r == World.Step.Grows) { id = Blocks.CropNext(id); if (!Blocks.CropGrows(id)) { harvests++; id = 0; } }
					}
					outl.Add($"HARVEST {name} {place} x={x} z={z} {crop} {soilName} harvests={harvests} withered={withered}");
				}
			}
		}
	}
	// (--farmspots) the Earthlike spots for the harvest table: per biome the cell whose T0 is the middle one of that biome's cells
	static void FarmSpotsLine(string name, SeasonLook sl, EarthPlan plan)
	{
		var w = sl.W;
		foreach (string bn in new[] { "woods", "taiga", "rainforest", "savanna", "plains", "meadow", "dry_scrub" })
		{
			int b = Array.IndexOf(EarthPlan.BiomeNames, bn); var cells = new List<(int t0, int k, int x, int z, int sw, int se)>();
			for (int cz = 0; cz < w.CellsZ; cz++) for (int cx = 0; cx < w.CellsX; cx++)
			{
				int bx = 32 * cx + 16, bz = 32 * cz + 16;
				if (plan.Biome[(bz / plan.Cell) * plan.N + bx / plan.Cell] != b) continue;
				var c = w.Climate(cx, cz); cells.Add((c.t0, cz * w.CellsX + cx, bx, bz, c.sw, c.se));
			}
			if (cells.Count == 0) { GD.Print($"FARMSPOT {name} {bn} none"); continue; }
			var m = cells.OrderBy(c => c.t0).ThenBy(c => c.k).ElementAt(cells.Count / 2);
			GD.Print($"FARMSPOT {name} {bn} x={m.x} z={m.z} t0={m.t0} sw={m.sw} se={m.se} (of {cells.Count} cells)");
		}
	}

	// (the older farm tests: crops follow the clock now, so a test second moves it; they start on day 9 at noon, in the warm part
	// of the year)
	void FarmTestClock() { sky.Clock = 22800; world.FarmResync(); world.TickTimers(0); }
	void FarmTick(float s) { sky.Clock += s; world.TickTimers(s); }

	// ---- --wintertest (survival, a Rolling Hills world): a farm in play (TickFarm, the clock moved 10 s at a time) from the start
	// of autumn (day 12) through winter (18-23) into spring (24-27 = 0-3 of the next year): one crop of each kind on wet soil,
	// replanted as soon as it's ripe or withered (a vine's melons picked); an Oak sapling planted at the start of winter; fruit leaves
	// broken by hand 100 times each in and out of season. Prints each day's warmth and each crop's stage-ups / harvests / withered. ----
	bool winterTested;
	void WinterTest()
	{
		winterTested = true;
		void Check(string what, bool ok) => GD.Print((ok ? "PASS " : "FAIL ") + what);
		void Aim(int x, int yy, int z) { player.Pos = new Vector3(x + 0.5f, yy + 1.2f, z + 0.5f); player.Vel = Vector3.Zero; player.Flying = true; player.Pitch = -MathF.PI / 2 + 0.001f; player.Yaw = 0; }
		int x0 = (int)MathF.Floor(player.Pos.X) + 3, z0 = (int)MathF.Floor(player.Pos.Z) + 3, y = 0;
		for (int dz = -1; dz < 9; dz++) for (int dx = -1; dx < 13; dx++) y = Math.Max(y, world.Heights[(z0 + dz) * World.WX + x0 + dx]);
		y += 1;
		for (int dz = -1; dz < 9; dz++) for (int dx = -1; dx < 13; dx++)
		{
			world.SetBlock(x0 + dx, y - 1, z0 + dz, Blocks.Stone);
			for (int u = 0; u < 8; u++) world.SetBlock(x0 + dx, y + u, z0 + dz, 0);
		}
		for (int dx = -1; dx < 12; dx++) { world.SetBlock(x0 + dx, y, z0, Blocks.Stone); world.SetBlock(x0 + dx, y, z0 + 2, Blocks.Stone); }
		world.SetBlock(x0 - 1, y, z0 + 1, Blocks.Stone); world.SetBlock(x0, y, z0 + 1, Blocks.Water);
		for (int k = 0; k < 6; k++) { world.SetBlock(x0 + 1 + k, y, z0 + 1, Blocks.Tilled); world.SetBlock(x0 + 1 + k, y + 1, z0 + 1, CropStart(FarmCrops[k])); }
		world.SetBlock(x0 + 7, y, z0 + 1, Blocks.Dirt); world.SetBlock(x0 + 8, y, z0 + 1, Blocks.Stone);
		int sap = DataKeys.IdOf("oak_sapling"), sx = x0 + 10, sz = z0 + 5; world.SetBlock(sx, y, sz, Blocks.Grass);
		sky.Clock = 12 * 2400; world.FarmResync(); world.TickTimers(0);
		string Fruit()
		{
			var parts = new List<string>();
			foreach (string lk in new[] { "cherry_leaves", "orange_leaves", "juniper_leaves", "palm_leaves" })
			{
				int leaf = DataKeys.IdOf(lk), fruit = Blocks.B[leaf].Fruit, got = 0;
				for (int n = 0; n < 100; n++)
				{
					foreach (var dr in drops.All.ToArray()) drops.Remove(dr);
					world.SetBlock(x0 + 2, y, z0 + 6, leaf); inv.SetSlot(0, 0); SelectSlot(0); Aim(x0 + 2, y, z0 + 6); Break();
					got += drops.All.Count(d => d.Id == fruit);
				}
				parts.Add($"{lk[..^7]} {got}/100{(world.FruitNow(leaf, x0 + 2, z0 + 6) ? " (showing)" : "")}");
			}
			foreach (var dr in drops.All.ToArray()) drops.Remove(dr);
			return string.Join(", ", parts);
		}
		int Got(string f, string kind) => int.Parse(f.Split(", ").First(p => p.StartsWith(kind + " "))[(kind.Length + 1)..].Split('/')[0]);
		const int Days = 16;
		var ups = new int[6, Days]; var ripe = new int[6, Days]; var wither = new int[6, Days]; var prev = new int[6];
		for (int k = 0; k < 6; k++) prev[k] = world.GetBlock(x0 + 1 + k, y + 1, z0 + 1);
		var fruitAt = new Queue<double>(new[] { 13.5 * 2400, 19.5 * 2400, 27.5 * 2400 }); var fruit = new List<(int day, string got)>();
		double end = 27.5 * 2400, grewAt = -1;
		while (sky.Clock < end)
		{
			FarmTick(10);
			int day = Math.Min(Days - 1, (int)(sky.Clock / 2400) - 12);
			for (int k = 0; k < 6; k++)
			{
				int cx = x0 + 1 + k, b = world.GetBlock(cx, y + 1, z0 + 1);
				if (b != prev[k])
				{
					if (b == World.WitheredCrop) wither[k, day]++;
					else if (Blocks.IsAnyCrop(b) && World.CropStage(b) > World.CropStage(prev[k])) ups[k, day]++;
				}
				bool vine = Blocks.B[b] is { Crop: "cantaloupe", Stage: 3 };
				if (vine && world.GetBlock(x0 + 7, y + 1, z0 + 1) == Blocks.Cantaloupe) { ripe[k, day]++; world.SetBlock(x0 + 7, y + 1, z0 + 1, 0); }
				bool isRipe = Blocks.IsAnyCrop(b) && !Blocks.CropGrows(b);
				if (b == World.WitheredCrop || isRipe)
				{
					if (isRipe) ripe[k, day]++;
					if (Blocks.B[b] is { Crop: "corn" }) world.SetBlock(cx, y + 2, z0 + 1, 0);
					world.SetBlock(cx, y + 1, z0 + 1, CropStart(FarmCrops[k]));
					b = world.GetBlock(cx, y + 1, z0 + 1);
				}
				prev[k] = b;
			}
			if (day == 6 && world.GetBlock(sx, y + 1, sz) == 0 && grewAt < 0) world.SetBlock(sx, y + 1, sz, sap);   // (winter's first day: the sapling)
			if (day >= 6 && grewAt < 0 && world.GetBlock(sx, y + 1, sz) != sap && world.GetBlock(sx, y + 1, sz) != 0) grewAt = sky.Clock;
			if (fruitAt.Count > 0 && sky.Clock >= fruitAt.Peek()) { fruitAt.Dequeue(); fruit.Add(((int)(sky.Clock / 2400), Fruit())); }
		}
		if (fruitAt.Count > 0) fruit.Add(((int)(sky.Clock / 2400), Fruit()));
		GD.Print($"WINTER Rolling Hills seed {world.Gen.Seed}, plot at {x0},{y},{z0}: days 12-27 (autumn 12-17, winter 18-23, spring 24-27 = 0-3 of the next year)");
		string Deg(int v) => (v / 16.0).ToString("0.0");
		GD.Print("WINTER day      " + string.Join(" ", Enumerable.Range(0, Days).Select(d => $"{d + 12,7}")));
		GD.Print("WINTER Ts noon  " + string.Join(" ", Enumerable.Range(0, Days).Select(d => $"{Deg(world.FarmWarmth(x0 + 3, z0 + 1, (12 + d) * 40 + 20).Ts),7}")));
		GD.Print("WINTER Tn dawn  " + string.Join(" ", Enumerable.Range(0, Days).Select(d => $"{Deg(Enumerable.Range(0, 40).Min(m => world.FarmWarmth(x0 + 3, z0 + 1, (12 + d) * 40 + m).Tn)),7}")));
		GD.Print("WINTER (each crop, each day: stage-ups/harvests/withered)");
		for (int k = 0; k < 6; k++) GD.Print($"WINTER {FarmCrops[k],-10} " + string.Join(" ", Enumerable.Range(0, Days).Select(d => $"{ups[k, d] + "/" + ripe[k, d] + "/" + wither[k, d],7}")));
		int W(int k) => Enumerable.Range(0, Days).Sum(d => wither[k, d]);
		int FirstW(int k) => Enumerable.Range(0, Days).FirstOrDefault(d => wither[k, d] > 0, 99);
		Check($"frost withers the warm crops in the cold (Cantaloupe {W(5)}, Corn {W(4)} withered)", W(5) > 0 && W(4) > 0);
		Check($"Turnip lasts longest: it withers least ({W(0)}) and last ({(FirstW(0) == 99 ? "never" : $"day {FirstW(0) + 12}")})", Enumerable.Range(1, 5).All(k => W(0) <= W(k) && FirstW(0) >= FirstW(k)));
		bool calm = true;
		for (int d = 0; d < Days; d++)
		{
			int hi = Enumerable.Range(0, 40).Max(m => world.FarmWarmth(x0 + 3, z0 + 1, (12 + d) * 40 + m).Ts);
			for (int k = 0; k < 6; k++) if (hi < FarmSeason(FarmCrops[k]).low && ups[k, d] > 0) calm = false;
		}
		Check("nothing grows on a day too cold for it (Ts below its window all day)", calm);
		if (grewAt >= 0) { var w = world.FarmWarmth(sx, sz, (long)(grewAt / 60)); GD.Print($"WINTER the Oak sapling (planted day 18) grew on day {(int)(grewAt / 2400)} at {Deg(w.Ts)} degrees"); Check("the sapling grew only on a growing day (5 degrees or warmer)", w.Ts >= Nums.N.FARMSEASON.saplingAt); }
		else GD.Print("WINTER the Oak sapling (planted day 18) hadn't grown by day 27");
		foreach (var (d, got) in fruit) GD.Print($"WINTER fruit on day {d}: {got}");
		if (fruit.Count == 3)
		{
			Check("day 13: Juniper berries only (in season), no Cherries or Oranges", Got(fruit[0].got, "juniper") > 0 && Got(fruit[0].got, "cherry") == 0 && Got(fruit[0].got, "orange") == 0);
			Check("day 19: Oranges and Juniper berries, no Cherries", Got(fruit[1].got, "orange") > 0 && Got(fruit[1].got, "juniper") > 0 && Got(fruit[1].got, "cherry") == 0);
			Check("day 27 (3 of the next year): Cherries only", Got(fruit[2].got, "cherry") > 0 && Got(fruit[2].got, "orange") == 0 && Got(fruit[2].got, "juniper") == 0);
			Check("Palm Leaves give Dates all year (1 in 4)", fruit.All(f => Got(f.got, "palm") > 0));
			Check("in season, about 1 in 2 (30-70 of 100)", new[] { Got(fruit[0].got, "juniper"), Got(fruit[1].got, "orange"), Got(fruit[1].got, "juniper"), Got(fruit[2].got, "cherry") }.All(n => n is >= 30 and <= 70));
		}
		GD.Print("WINTERTEST done");
	}
	static FarmCropSeason FarmSeason(string crop) => Nums.N.FARMSEASON.crops[crop];

	// ---- --farmsavetest=1 / =2 (an Earthlike world in the worlds folder, 777 1024): run 1 builds the catch-up test's plot in the
	// woods column at minute 247, drops the column (as walking away does), puts a Withered Crop on tilled soil by the start, moves
	// the clock 400 minutes on and saves. Run 2 checks the save (that column's farm minute 246, no crop or sapling ticks), walks to
	// the plot: the column grows, catches up over frames in play, and must match the catch-up test's live blocks for minute 247.
	// (--back: run 2 after an older version saved the world: no farm minute, no Withered Crop; the plot just there.) ----
	bool farmSaveTested; int fsPhase, fsFrames; ulong fsAt;
	void FarmSaveTest()
	{
		void Check(string what, bool ok) => GD.Print((ok ? "PASS " : "FAIL ") + what);
		string name = $"earth{world.Gen.Seed}"; var (_, wsx, wsz) = HarvestPlaces[name][0];
		int cx = wsx >> 4, cz = wsz >> 4, k = cz * World.NCX + cx, x0 = cx * 16, z0 = cz * 16;
		int sx = (int)spawnPoint.X + 3, sz = (int)spawnPoint.Z + 2;
		bool run1 = HasArg("--farmsavetest=1"), back = HasArg("--back");
		if (run1)
		{
			farmSaveTested = true;
			GrowNow(cx, cz, 0); int Y = PlotY(x0, z0);
			sky.Clock = 60 * 247; world.FarmResync(); world.TickTimers(0);
			BuildPlot(x0, z0, Y);
			int sy = world.Heights[sz * World.WX + sx] + 1;
			world.SetBlock(sx, sy - 1, sz, Blocks.Tilled); world.SetBlock(sx, sy, sz, World.WitheredCrop);
			world.ReleaseColumn(cx, cz); grownCols.Remove(k);
			Check($"the dropped column keeps its farm's last minute (246: {world.FarmMinutes.GetValueOrDefault(k, -1)}), and its crops leave the lists", world.FarmMinutes.GetValueOrDefault(k, -1) == 246 && world.FarmSpots(cx, cz).Count == 0);
			sky.Clock = 60 * (247 + 400);
			GD.Print($"FARMSAVE run 1: plot at {x0},{Y},{z0}; Withered Crop at {sx},{sy},{sz}; saved = {SaveWorld()}");
			GetTree().Quit(); return;
		}
		if (fsPhase == 0)
		{
			var s = Worlds.LoadSave(current.Id);
			if (!back)
			{
				Check($"the save holds the column's farm minute ({string.Join(" ", (s.FarmMinutes ?? Array.Empty<long[]>()).Select(e => string.Join(",", e)))})", s.FarmMinutes != null && s.FarmMinutes.Any(e => e[0] == cx && e[1] == cz && e[2] == 246));
				Check("and no crop or sapling ticks", s.Crops.Count == 0 && s.Saplings.Count == 0);
				Check("loaded: the column away keeps its minute", world.FarmMinutes.GetValueOrDefault(k, -1) == 246);
			}
			else Check("an older version's save: no farm minutes (its farm just carries on when it grows)", s.FarmMinutes == null && world.FarmMinutes.Count == 0);
			int wc = world.Edits.Count(e => e.Value == World.WitheredCrop);
			Check(back ? $"the Withered Crop is gone (an older version doesn't know it): {wc}" : $"the Withered Crop came back: {wc}", back ? wc == 0 : wc == 1);
			player.Pos = new Vector3(wsx + 0.5f, 600, wsz + 0.5f); player.Flying = true; player.Vel = Vector3.Zero;   // (to the plot: its column grows)
			fsPhase = 1; fsAt = Time.GetTicksMsec(); return;
		}
		if (!world.ColumnGrown(cx, cz) || world.FarmCatching) { if (world.FarmCatching) fsFrames++; if (Time.GetTicksMsec() - fsAt < 60000) return; }
		farmSaveTested = true;
		int Yp = -1;
		for (int y = World.WY - 2; y > 0 && Yp < 0; y--) if (world.GetBlock(x0 + 1, y, z0 + 1) == Blocks.Water && world.GetBlock(x0, y, z0 + 1) == Blocks.Stone && Blocks.IsSoil(world.GetBlock(x0 + 2, y, z0 + 1))) Yp = y;
		string got = Yp < 0 ? "no plot" : ReadPlot(x0, z0, Yp);
		GD.Print($"FARMSAVE run 2{(back ? " (back)" : "")}: column grown {world.ColumnGrown(cx, cz)}, caught up over {fsFrames} frames, clock minute {(long)(sky.Clock / 60)}; plot y {Yp}: {got}");
		if (!back) Check("walking back: the plot caught up in play to the same blocks as live play (the catch-up test, minute 247: a73244da)", name != "earth777" || got.StartsWith("a73244da ") && !world.FarmMinutes.ContainsKey(k));
		else Check("the plot is there and its crops grow on", Yp > 0 && world.FarmSpots(cx, cz).Count > 0);
		GetTree().Quit();
	}

	// ---- --mixfarm (mixed multiplayer, the Earthlike mixe world 777 1024, Creative). HOST: at the start the clock goes to minute 647;
	// 10 s after a friend is in, it flies to the woods spot, builds the catch-up test's plot there plus a Withered Crop on tilled
	// soil at lx 5, lz 14, drops the column with its farm last stepped at minute 246 and grows it again at once: it catches up in
	// play over frames (minutes 247-646: the catch-up test's a73244da, with the Withered Crop's 2 blocks in the hash). Then every
	// 5 s "MIXFARM host minute=M ...". FRIEND (roaming at the start meanwhile): 20 s after it's in, flies there; once the column has
	// grown (3 s more), and every 5 s after (5 lines): "MIXFARM friend minute=M ..." = the host's line for that minute. ----
	int mfPhase, mfFrames; ulong mfAt, mfLast;
	void MixFarm()
	{
		string name = $"earth{world.Gen.Seed}"; var (_, wsx, wsz) = HarvestPlaces[name][0];
		int cx = wsx >> 4, cz = wsz >> 4, k = cz * World.NCX + cx, x0 = cx * 16, z0 = cz * 16; ulong now = Time.GetTicksMsec();
		int FindY() { for (int y = World.WY - 2; y > 0; y--) if (world.GetBlock(x0 + 1, y, z0 + 1) == Blocks.Water && world.GetBlock(x0, y, z0 + 1) == Blocks.Stone && Blocks.IsSoil(world.GetBlock(x0 + 2, y, z0 + 1))) return y; return -1; }
		string Line(int Y) => $"minute={(long)(sky.Clock / 60)} y={Y} withered={(Y > 0 ? world.GetBlock(x0 + 5, Y + 1, z0 + 14) : -1)} {(Y > 0 ? ReadPlot(x0, z0, Y) : "no plot")}";
		void Fly() { player.Pos = new Vector3(wsx + 0.5f, 600, wsz + 0.5f); player.Flying = true; player.Vel = Vector3.Zero; }
		if (hosting)
		{
			if (mfPhase == 0) { sky.Clock = 60 * 647; world.FarmResync(); mfPhase = 1; GD.Print("MIXFARM host: the clock to minute 647"); return; }
			if (mfPhase == 1)
			{
				if (friends.Count == 0) return;
				if (mfAt == 0) { mfAt = now; return; }
				if (now - mfAt < 10000) return;
				sky.Clock = 60 * 647; world.FarmResync(); world.TickTimers(0);   // (again at the build: a late join can't change the 400 minutes)
				Fly(); GrowNow(cx, cz, 0); int Y = PlotY(x0, z0); BuildPlot(x0, z0, Y);
				world.SetBlock(x0 + 5, Y, z0 + 14, Blocks.Tilled); world.SetBlock(x0 + 5, Y + 1, z0 + 14, World.WitheredCrop);
				world.ReleaseColumn(cx, cz); grownCols.Remove(k); world.FarmMinutes[k] = 246;
				GrowNow(cx, cz, 0);
				GD.Print($"MIXFARM host: plot built at {x0},{Y},{z0} at minute {(long)(sky.Clock / 60)}; its column dropped (farm minute 246) and grown again: catching up");
				mfPhase = 2; return;
			}
			if (mfPhase == 2) { if (world.FarmCatching) { mfFrames++; return; } GD.Print($"MIXFARM host caught up over {mfFrames} frames: {Line(FindY())}"); mfPhase = 3; mfLast = now; return; }
			if (now - mfLast >= 5000) { mfLast = now; GD.Print($"MIXFARM host {Line(FindY())}"); }
			return;
		}
		if (!netClient || !welcomed || mfPhase > 6) return;
		if (mfPhase == 0) { if (mfAt == 0) { mfAt = now; return; } if (now - mfAt < 20000) return; Fly(); mfPhase = 1; mfAt = now; return; }
		if (mfPhase == 1) { Fly(); if (!world.ColumnGrown(cx, cz)) { mfAt = now; return; } if (now - mfAt < 3000) return; }
		else if (now - mfLast < 5000) return;
		mfLast = now; mfPhase++; GD.Print($"MIXFARM friend {Line(FindY())}");
	}

	// ---- --skiptest: T pressed as you would (Beta 0.1.6.5: Creative only). Alone (or hosting): the clock skips 5 minutes in a
	// Creative world and doesn't move in a Survival one. A friend (--join): 4 s after T, its clock (the host's ticks) is about 5
	// minutes ahead in a Creative world, and only those 4 s in a Survival one. ----
	bool skipTested; int skipPhase; double skipBefore; ulong skipAt;
	void SkipTest()
	{
		if (skipPhase == 0)
		{
			if (netClient && !welcomed) return;
			if (skipAt == 0) { skipAt = Time.GetTicksMsec(); return; }
			if (netClient && Time.GetTicksMsec() - skipAt < (ulong)(1000 * ArgInt("--skipwait=", 8))) return;   // (a friend: settled in first)
			Lock(); skipBefore = sky.Clock;
			_UnhandledInput(new InputEventKey { PhysicalKeycode = Key.T, Keycode = Key.T, Pressed = true });
			double after = sky.Clock; string mode = inv.Survival ? "survival" : "creative";
			GD.Print($"SKIPTEST T pressed: {mode}{(netClient ? " friend" : hosting ? " host" : "")}, clock {skipBefore:0.0} -> {after:0.0}");
			if (!netClient)
			{
				bool ok = inv.Survival ? after == skipBefore : after == skipBefore + Nums.N.CLOCK.skip;
				GD.Print($"{(ok ? "PASS" : "FAIL")} T {(inv.Survival ? "in a Survival world does nothing" : "in a Creative world skips 5 minutes")}");
				skipTested = true; return;
			}
			GD.Print($"{(after == skipBefore ? "PASS" : "FAIL")} a friend's own clock doesn't move at T (the host's does)");
			skipPhase = 1; skipAt = Time.GetTicksMsec(); return;
		}
		if (Time.GetTicksMsec() - skipAt < 4000) return;
		double moved = sky.Clock - skipBefore, skip = Nums.N.CLOCK.skip;
		bool ok2 = inv.Survival ? moved < 30 : moved > skip && moved < skip + 30;
		GD.Print($"{(ok2 ? "PASS" : "FAIL")} a friend's T {(inv.Survival ? "in a Survival world does nothing" : "in a Creative world skips the host's clock 5 minutes")}: the clock moved {moved:0.0} s in 4 s");
		skipTested = true;
	}

	// (the catch-up test's plot in the column at x0, z0: 6 rows of 13 crops, one crop each, on wet / fertilized / dry-ish soil (water at
	// lx 1); Y = 2 above the column's top)
	int PlotY(int x0, int z0)
	{
		int Y = 0;
		for (int lz = 0; lz < 16; lz++) for (int lx = 0; lx < 16; lx++) for (int y = World.WY - 1; y > Y; y--) if (world.GetBlock(x0 + lx, y, z0 + lz) != 0) { Y = y; break; }
		return Y + 2;
	}
	void BuildPlot(int x0, int z0, int Y)
	{
		int water = Blocks.Water, stone = Blocks.Stone, dirt = Blocks.Dirt;
		for (int y = Y - 1; y <= Y + 2; y++) for (int lz = 0; lz < 16; lz++) for (int lx = 0; lx < 16; lx++) world.SetBlock(x0 + lx, y, z0 + lz, 0);
		for (int lz = 0; lz < 16; lz++) for (int lx = 0; lx < 16; lx++)
		{
			world.SetBlock(x0 + lx, Y - 1, z0 + lz, stone);
			int row = lz % 2 == 1 && lz <= 11 ? lz / 2 : -1, b = lz == 12 ? dirt : stone;
			if (row >= 0) b = lx == 0 || lx == 15 ? stone : lx == 1 ? water : lx <= 3 || lx >= 13 ? Blocks.Fertilized : Blocks.Tilled;
			world.SetBlock(x0 + lx, Y, z0 + lz, b);
			if (row >= 0 && lx >= 2 && lx <= 14) world.SetBlock(x0 + lx, Y + 1, z0 + lz, CropStart(FarmCrops[row]));
		}
	}
	string ReadPlot(int x0, int z0, int Y)
	{
		uint h = 2166136261; int melons = 0;
		for (int y = Y; y <= Y + 2; y++) for (int lz = 0; lz < 16; lz++) for (int lx = 0; lx < 16; lx++)
		{
			int b = world.GetBlock(x0 + lx, y, z0 + lz); h = unchecked((h ^ (uint)b) * 16777619);
			if (b == Blocks.Cantaloupe) melons++;
		}
		var parts = new List<string> { h.ToString("x8") };
		for (int row = 0; row < 6; row++)
		{
			var n = new int[FarmCrops[row] == "grain" ? 9 : 5];
			for (int lx = 2; lx <= 14; lx++)
			{
				int b = world.GetBlock(x0 + lx, Y + 1, z0 + 1 + 2 * row);
				if (b == World.WitheredCrop) n[^1]++; else if (Blocks.IsAnyCrop(b)) n[World.CropStage(b)]++;
			}
			parts.Add($"{FarmCrops[row]}={string.Join(",", n)}");
		}
		parts.Add($"melons={melons}");
		return string.Join(" ", parts);
	}

	// ---- --catchuptest: an Earthlike world's middle column, stepped live against dropped and caught up ----
	bool catchUpTested;
	void CatchUpTest()
	{
		catchUpTested = true;
		string name = $"earth{world.Gen.Seed}";
		var (_, wsx, wsz) = HarvestPlaces[name][0];   // (the temperate woods spot: frost, waiting and the seasons all show in 10 days)
		int cx = wsx >> 4, cz = wsz >> 4, k = cz * World.NCX + cx, x0 = cx * 16, z0 = cz * 16;
		GrowNow(cx, cz, 0);
		int Y = PlotY(x0, z0);
		void Build() => BuildPlot(x0, z0, Y);
		string Read() => ReadPlot(x0, z0, Y);
		bool all = true;
		foreach (long M0 in new long[] { 247, 487 })
		{
			Build(); sky.Clock = 60 * M0;
			var spots = world.FarmSpots(cx, cz);
			var sw = System.Diagnostics.Stopwatch.StartNew();
			for (long M = M0; M < M0 + 400; M++) { sky.Clock = 60 * (M + 1); world.FarmStep(M, true, spots, world.WetAt(M)); }
			long liveMs = sw.ElapsedMilliseconds; string live = Read();
			// dropped (its farm last stepped at M0 - 1), grown again 400 minutes later: it catches up, all at once ...
			Build(); sky.Clock = 60 * M0;
			world.ReleaseColumn(cx, cz); grownCols.Remove(k); world.FarmMinutes[k] = M0 - 1;
			sky.Clock = 60 * (M0 + 400); GrowNow(cx, cz, 0);
			sw.Restart(); int n = world.FarmCatchUpTick(double.MaxValue); long caughtMs = sw.ElapsedMilliseconds;
			string caught = Read();
			// ... and spread over frames, CatchUpMs each, as the game does it
			Build(); sky.Clock = 60 * M0;
			world.ReleaseColumn(cx, cz); grownCols.Remove(k); world.FarmMinutes[k] = M0 - 1;
			sky.Clock = 60 * (M0 + 400); GrowNow(cx, cz, 0);
			int frames = 0, n3 = 0; while (world.FarmCatching && frames < 100000) { n3 += world.FarmCatchUpTick(World.CatchUpMs); frames++; }
			string spread = Read();
			GD.Print($"CATCHUP {name} M0={M0} live {live} caught {caught}");
			GD.Print($"({(live == caught ? "PASS" : "FAIL")} catch-up = live at M0 {M0}: {n} minutes caught up in {caughtMs} ms; live {liveMs} ms; plot y {Y})");
			GD.Print($"({(live == spread ? "PASS" : "FAIL")} spread over {frames} frames of {World.CatchUpMs} ms: {n3} minutes, the same blocks)");
			all &= live == caught && live == spread && n == 400 && n3 == 400 && !world.FarmMinutes.ContainsKey(k);
		}
		{   // (the cost of the longest catch-up: the plot gone 240 days, all at once and spread over frames)
			Build(); world.ReleaseColumn(cx, cz); grownCols.Remove(k); world.FarmMinutes[k] = 246;
			sky.Clock = 60 * (247 + 9600 + 500); GrowNow(cx, cz, 0);
			var sw = System.Diagnostics.Stopwatch.StartNew(); int n = world.FarmCatchUpTick(double.MaxValue); long ms = sw.ElapsedMilliseconds; string once = Read();
			Build(); world.ReleaseColumn(cx, cz); grownCols.Remove(k); world.FarmMinutes[k] = 246; GrowNow(cx, cz, 0);
			int frames = 0; while (world.FarmCatching && frames < 100000) { world.FarmCatchUpTick(World.CatchUpMs); frames++; }
			GD.Print($"(the longest catch-up: {n} minutes x {6 * 13} crops in {ms} ms, or {frames} frames of {World.CatchUpMs} ms; after it {once})");
			all &= n == 9600 && Read() == once;
		}
		GD.Print($"CATCHUPTEST {(all ? "passed" : "FAILED")}");
		GetTree().Quit();
	}
}
