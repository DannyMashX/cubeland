using System;
using System.Collections.Generic;
using System.Linq;
using B = Cubeland.Blocks;

namespace Cubeland;

// (Beta 0.1.6.5, seasonal farming: rules draft 2 with the web version; the host runs it from
// TickFarm.) One pure rule for every crop, grown Cantaloupe Vine and sapling, step by step: a step is a game second in the other
// world types and a game minute in Earthlike ones, taken once the clock has passed it. In a step a crop that isn't ripe withers
// below its frost mark; it waits outside its warmth window, off soil, and (on dry soil) in the dry season; otherwise it rolls for
// a lucky tick by hash (the spot and the step), and 3 lucky ticks make a stage. The warmth is the block's blend of the 4 nearest
// weather cells, as the seasons' looks (SeasonLook: Ts for the window, Tn for frost, DRY for the dry season). An Earthlike column
// dropped out of reach keeps the last minute it was stepped (FarmMinutes) and steps every minute it missed when it grows again.
// The same whole numbers as the web version (data/numbers.json FARMSEASON).
public partial class World
{
	public const int SaltCrop = 7214, SaltSapling = 7215, SaltMelon = 7216;
	static FarmSeasonNumbers FS => Nums.N.FARMSEASON;
	public static int WitheredCrop => DataKeys.IdOf("withered_crop");
	public static string CropKind(int id) => B.IsCrop(id) ? "grain" : B.Get(id)?.Crop;
	public static int CropStage(int id) => B.IsCrop(id) ? id - B.GrainStages[0] : B.Get(id)?.Stage ?? 0;
	public static long StepLen(bool earth) => earth ? 60 : 1;
	// the chance of a lucky tick in a step, in 65536ths: L seconds a step, rate r (1024ths), T seconds a stage in `hits` ticks
	public static int Chance(long L, long r, long T, int hits) => (int)Math.Min(65536, Weather.FDiv(L * hits * r * 64, T));
	// the step's hash for a spot (each of x + 65537 y and z + 65537 s taken as its low 32 bits, as the land hash does)
	public static uint StepHash(long seed, int x, int y, int z, long s, int salt) => Weather.H32(seed, x + 65537L * y, z + 65537L * s, salt);
	public static bool Lucky(long seed, int x, int y, int z, long s, int salt, int c) => (StepHash(seed, x, y, z, s, salt) >> 16) < (uint)c;
	static int R1024(double v) => (int)Math.Floor(v * 1024);
	public enum Step { Withers, Waits, Rolled, Ticked, Grows, Melon }

	// ONE CROP, ONE STEP (pure): id = the crop block (one that grows: not ripe, or a grown vine), soil = the block under it, ticks =
	// its lucky ticks in this stage (updated), w = its warmth for the step's minute, s = the step; melonBeside = a grown vine has a
	// melon touching it; duck1024 = a grown Duck's speed-up near wet soil (live only)
	public static Step CropStep(long seed, bool earth, int id, int soil, ref int ticks, SeasonLook.Blended w, long s, int x, int y, int z, bool melonBeside = false, int duck1024 = 1024)
	{
		var f = FS.crops[CropKind(id)]; var cn = B.CropNums(id);
		bool vine = B.B[id] is { Crop: "cantaloupe", Stage: 3 };
		if (w.Tn < f.frost) return Step.Withers;   // (F4's lean: a grown vine too)
		if (w.Ts < f.low || w.Ts > f.high || !B.IsSoil(soil)) return Step.Waits;
		bool wet = B.SoilWet(soil);
		if (!wet && w.Dry >= FS.dryAt) return Step.Waits;   // (the dry season, on dry soil)
		if (vine && melonBeside) { ticks = 0; return Step.Waits; }
		int r = wet ? 1024 : R1024(cn?.dryRate ?? DryRate);
		if (B.SoilFert(soil)) r = (int)Weather.FDiv(r * (long)R1024(FertRate), 1024);
		if (duck1024 != 1024) r = (int)Weather.FDiv(r * (long)duck1024, 1024);
		long T = vine ? (earth ? f.earthMelon : (long)cn.melonTime) : earth ? f.earthStage : (long)(cn?.stageTime ?? StageTime);
		if (!Lucky(seed, x, y, z, s, SaltCrop, Chance(StepLen(earth), r, T, StageHits))) return Step.Rolled;
		if (++ticks < StageHits) return Step.Ticked;
		ticks = 0; return vine ? Step.Melon : Step.Grows;
	}
	// ONE SAPLING, ONE STEP (pure): Step.Grows = its third lucky tick (it grows if it has room)
	public static Step SaplingStep(long seed, bool earth, ref int ticks, SeasonLook.Blended w, long s, int x, int y, int z)
	{
		if (w.Ts < FS.saplingAt) return Step.Waits;
		if (!Lucky(seed, x, y, z, s, SaltSapling, Chance(StepLen(earth), 1024, earth ? FS.earthSapling : (long)SaplingTime, SaplingHits))) return Step.Rolled;
		if (++ticks < SaplingHits) return Step.Ticked;
		ticks = 0; return Step.Grows;
	}
	// the side a grown vine's melon tries first (0-3: +x, -x, +z, -z, then round in that order)
	public static int MelonStart(long seed, int x, int y, int z, long s) => (int)(StepHash(seed, x, y, z, s, SaltMelon) >> 30);
	// fruit leaves' kind (1 cherry, 2 orange, 3 juniper; 0 the rest, like Palm's Dates: as today) and whether their own weather cell
	// shows the fruit at minute M (as the 0.1.6.4 shader draws it)
	public static int FruitKind(int leaves) => leaves == DataKeys.IdOf("cherry_leaves") ? 1 : leaves == DataKeys.IdOf("orange_leaves") ? 2 : leaves == DataKeys.IdOf("juniper_leaves") ? 3 : 0;
	public static bool FruitShows(SeasonLook sl, int kind, int x, int z, long M)
	{
		if (kind == 0) return true;
		var c = sl.At((int)Weather.FDiv(x, sl.W.CellSize), (int)Weather.FDiv(z, sl.W.CellSize), M);
		return kind == 1 ? c.Cherry == 2 : kind == 2 ? c.Orange == 1 : c.Juniper == 1;
	}

	// may these leaves give their fruit now (Cherry, Orange, Juniper: only while their cell shows it; the others as today), and the
	// chance they do (fruitChance; the others 1 in 4, as today)
	public bool FruitNow(int leaves, int x, int z)
	{
		int kind = FruitKind(leaves);
		return kind == 0 || Weather == null || ClockNow == null || FruitShows(FarmLook, kind, x, z, Weather.Minute(ClockNow()));
	}
	public static double FruitOdds(int leaves) => FruitKind(leaves) > 0 ? FS.fruitChance : 0.25;

	// ---- in the world (the host: TickFarm) ----
	SeasonLook farmLook; long farmM = long.MinValue; Func<int, int, SeasonLook.Shares> farmShares;
	public SeasonLook FarmLook => farmLook ??= new SeasonLook(Weather);
	public SeasonLook.Blended FarmWarmth(int x, int z, long M)
	{
		if (M != farmM) { farmM = M; farmShares = FarmLook.Minute(M); }
		return FarmLook.BlendAt(x, z, farmShares);
	}
	public bool FarmEarth => Lazy && Plan != null;
	static int ColumnOf(long i) { var (x, _, z) = FromIdx(i); return (z >> 4) * NCX + (x >> 4); }
	bool InColumn(long i, int cx, int cz) { var (x, _, z) = FromIdx(i); return x >> 4 == cx && z >> 4 == cz; }
	// (an Earthlike column still catching up: live stepping, the wet-soil look and soil turning back to Dirt leave it alone)
	bool Catching(long i) => catching.Count > 0 && catching.Contains(ColumnOf(i));
	bool TouchesWater(long i)
	{
		var (x, y, z) = FromIdx(i);
		foreach (var (dx, dy, dz) in wetTouch) if (B.IsWater(GetBlock(x + dx, y + dy, z + dz))) return true;
		return false;
	}
	// which of these soils are wet: the sources (touching water, or rain-soaked) and soil joined to them through these soils, within
	// WetReach (UpdateWetSoil's rule, worked out without changing any block)
	HashSet<long> WetFrom(HashSet<long> soils, IEnumerable<long> sources)
	{
		var dist = new Dictionary<long, int>(); var queue = new List<long>();
		foreach (long i in sources) if (dist.TryAdd(i, 0)) queue.Add(i);
		for (int q = 0; q < queue.Count; q++)
		{
			long i = queue[q]; int d = dist[i];
			if (d >= WetReach) continue;
			var (x, y, z) = FromIdx(i);
			foreach (var (dx, dy, dz) in around6)
			{
				int xx = x + dx, yy = y + dy, zz = z + dz;
				if (!Inside(xx, yy, zz)) continue;
				long n = Idx(xx, yy, zz);
				if (soils.Contains(n) && !dist.ContainsKey(n)) { dist[n] = d + 1; queue.Add(n); }
			}
		}
		return new HashSet<long>(dist.Keys);
	}
	HashSet<long> RainSources(HashSet<long> soils, HashSet<long> water, long M)
	{
		var r = new HashSet<long>();
		foreach (long i in soils) { if (water.Contains(i)) continue; var (x, y, z) = FromIdx(i); if (RainSoaked(x, y, z, M)) r.Add(i); }
		return r;
	}
	// Earthlike, live: the wet soil as of minute M, over the soils of the grown columns that aren't catching up
	public HashSet<long> WetAt(long M)
	{
		var soils = catching.Count == 0 ? Soils : new HashSet<long>(Soils.Where(i => !Catching(i)));
		var water = new HashSet<long>(soils.Where(TouchesWater));
		return WetFrom(soils, water.Concat(RainSources(soils, water, M)));
	}

	// step s for the crops, grown vines and saplings at these spots (ascending world index), as the host does live and in catch-up
	// (wet: the wet soil as of the step's minute; null: each soil as it is; live: a grown Duck near wet soil speeds a crop up)
	public void FarmStep(long s, bool earth, IList<long> spots, HashSet<long> wet = null, bool live = false)
	{
		long M = earth ? s : Weather.FDiv(s, 60), seed = Gen.Seed;
		foreach (long i in spots)
		{
			int id = Blocks[i]; var (x, y, z) = FromIdx(i);
			if (Crops.TryGetValue(i, out float tf) && B.CropGrows(id))
			{
				int t = (int)tf, soil = i >= Up ? Blocks[i - Up] : 0;
				if (wet != null && B.IsSoil(soil)) soil = B.SoilId(wet.Contains(i - Up), B.SoilFert(soil));
				int duck = live && B.SoilWet(soil) && DuckNear?.Invoke(i - Up) == true ? R1024(DuckRate) : 1024;
				var r = CropStep(seed, earth, id, soil, ref t, FarmWarmth(x, z, M), s, x, y, z, B.B[id] is { Crop: "cantaloupe", Stage: 3 } && MelonBeside(x, y, z), duck);
				if (r == Step.Withers)
				{
					if (Inside(x, y + 1, z) && B.Get(GetBlock(x, y + 1, z)) is { Crop: "corn", Top: true }) SetNatural(x, y + 1, z, 0);
					SetNatural(x, y, z, WitheredCrop); continue;
				}
				if (r == Step.Melon) { if (GrowMelonFrom(x, y, z, MelonStart(seed, x, y, z, s))) UseFertilizer(i - Up); else t = StageHits - 1; }
				else if (r == Step.Grows)
				{
					int next = B.CropNext(id);
					if (B.B[next] is { Crop: "corn", Stage: 2 } && (!Inside(x, y + 1, z) || GetBlock(x, y + 1, z) != 0)) t = StageHits - 1;   // (Corn grows its top into air only)
					else { SetNatural(x, y, z, next); if (B.B[next] is { Crop: "corn", Stage: >= 2 } nb) SetNatural(x, y + 1, z, B.CropBlock("corn", nb.Stage, true)); continue; }
				}
				Crops[i] = t;
			}
			else if (Saplings.TryGetValue(i, out float sf) && B.Get(id)?.Grows != null)
			{
				int t = (int)sf;
				if (SaplingStep(seed, earth, ref t, FarmWarmth(x, z, M), s, x, y, z) == Step.Grows && GrowSapling(x, y, z) != Growth.Grew) t = SaplingHits - 1;
				if (Saplings.ContainsKey(i)) Saplings[i] = t;   // (grown: gone from the list)
			}
		}
	}
	// a grown vine's melon on the first free side from side s0 (GrowMelon's rule, the side by hash)
	bool GrowMelonFrom(int x, int y, int z, int s0)
	{
		if (MelonBeside(x, y, z)) return false;
		for (int k = 0; k < 4; k++)
		{
			var (dx, dz) = sides4[(s0 + k) % 4]; int mx = x + dx, mz = z + dz;
			if (!Inside(mx, y, mz) || GetBlock(mx, y, mz) != 0 || !B.MelonGround(GetBlock(mx, y - 1, mz))) continue;
			SetNatural(mx, y, mz, B.Cantaloupe);
			return true;
		}
		return false;
	}

	// LIVE (every frame, the host): every step the clock has passed since the last one (at most LiveCap at once). Opening the world,
	// or the clock set back (the eerie jump), starts from the step now: steps are taken again, never waited out.
	long farmDone = long.MinValue;
	const long LiveCap = 9600;
	public void FarmLive()
	{
		if (ClockNow == null || Weather == null) return;
		bool earth = FarmEarth; long L = StepLen(earth), now = (long)Math.Floor(ClockNow() / L) - 1;
		if (farmDone == long.MinValue || now < farmDone) { farmDone = now; return; }
		if (now == farmDone) return;
		long from = Math.Max(farmDone + 1, now - LiveCap + 1);
		var spots = Crops.Keys.Concat(Saplings.Keys).Where(i => !Catching(i)).Distinct().OrderBy(i => i).ToList();
		for (long s = from; s <= now && spots.Count > 0; s++) FarmStep(s, earth, spots, earth ? WetAt(s) : null, live: true);
		farmDone = now;
	}
	long LastStepped => farmDone != long.MinValue ? farmDone : ClockNow != null ? (long)Math.Floor(ClockNow() / 60) - 1 : 0;
	// (tests) the clock was set by hand: live stepping starts again from the step now
	public void FarmResync() => farmDone = long.MinValue;
	public bool FarmCatching => catchQueue.Count > 0;
	public const double CatchUpMs = 3;   // (each frame's time for catching up, in milliseconds)

	// ---- Earthlike: out of reach ----
	public readonly Dictionary<int, long> FarmMinutes = new();   // column (cz NCX + cx) with crops, vines or saplings, dropped or catching up -> the last minute stepped
	readonly HashSet<int> catching = new();
	readonly List<int> catchQueue = new();
	readonly Dictionary<int, (List<long> spots, HashSet<long> soils)> catchOf = new();
	// the crops, vines and saplings in a column, by world index
	public List<long> FarmSpots(int cx, int cz) => Crops.Keys.Concat(Saplings.Keys).Where(i => InColumn(i, cx, cz)).Distinct().OrderBy(i => i).ToList();
	// a column dropped (ReleaseColumn): its farm leaves the live lists, keeping the last minute it was stepped
	public void FarmRelease(int cx, int cz)
	{
		int k = cz * NCX + cx; long last;
		if (catching.Remove(k)) { catchQueue.Remove(k); catchOf.Remove(k); last = FarmMinutes[k]; }
		else last = LastStepped;
		var spots = FarmSpots(cx, cz);
		if (spots.Count > 0) FarmMinutes[k] = last; else FarmMinutes.Remove(k);
		foreach (long i in spots) { Crops.Remove(i); Saplings.Remove(i); }
		foreach (long i in Soils.Where(i => InColumn(i, cx, cz)).ToList()) { Soils.Remove(i); soilIdle.Remove(i); }
	}
	// a column grown (InstallColumn): its farm back in the lists from its changes (soil idle counts start again), and, if it has a
	// last minute, queued to step the minutes it missed (at most catchUpDays: the oldest are skipped)
	public void FarmInstall(int cx, int cz)
	{
		int k = cz * NCX + cx; var soils = new HashSet<long>();
		if (colEdits.TryGetValue(k, out var l))
			foreach (long i in l.Distinct())
			{
				if (!Edits.TryGetValue(i, out int id)) continue;
				if (B.IsSoil(id)) { Soils.Add(i); soilIdle.Remove(i); soils.Add(i); }
				if (B.CropGrows(id)) Crops[i] = 0;
				if (B.Get(id)?.Grows != null) Saplings[i] = 0;
			}
		if (!FarmMinutes.TryGetValue(k, out long last) || catching.Contains(k)) return;
		long now = ClockNow != null ? (long)Math.Floor(ClockNow() / 60) - 1 : last;
		FarmMinutes[k] = Math.Max(last, now - (long)FS.catchUpDays * 40);
		catching.Add(k); catchQueue.Add(k); catchOf[k] = (FarmSpots(cx, cz), soils);
	}
	// each frame (the host): the queued columns' missed minutes, oldest queued first, for up to budgetMs; a column that has caught up
	// to the minute before now carries on live (its ticks too). Its wet soil: its own soils, the water worked out again each slice.
	// Gives the minutes stepped.
	public int FarmCatchUpTick(double budgetMs)
	{
		if (catchQueue.Count == 0 || ClockNow == null || Weather == null) return 0;
		var sw = System.Diagnostics.Stopwatch.StartNew(); long now = (long)Math.Floor(ClockNow() / 60) - 1; int n = 0;
		while (catchQueue.Count > 0)
		{
			int k = catchQueue[0]; var (spots, soils) = catchOf[k]; long last = FarmMinutes[k];
			var water = new HashSet<long>(soils.Where(TouchesWater)); HashSet<long> dryWet = null;
			while (last < now && sw.Elapsed.TotalMilliseconds < budgetMs)
			{
				long M = last + 1; var rain = RainSources(soils, water, M);
				var wet = rain.Count == 0 ? dryWet ??= WetFrom(soils, water) : WetFrom(soils, water.Concat(rain));
				FarmStep(M, true, spots, wet); last = M; n++;
			}
			FarmMinutes[k] = last;
			if (last < now) return n;   // (the budget's used: more next frame)
			catchQueue.RemoveAt(0); catching.Remove(k); catchOf.Remove(k); FarmMinutes.Remove(k);
		}
		return n;
	}
	// the save's FarmMinutes: dropped and catching-up columns their stored minute, loaded ones the last minute live stepped
	public long[][] FarmMinutesSave()
	{
		if (!Lazy) return null;
		var d = new Dictionary<int, long>(FarmMinutes); long done = LastStepped;
		foreach (long i in Crops.Keys.Concat(Saplings.Keys)) d.TryAdd(ColumnOf(i), done);
		return d.OrderBy(e => e.Key).Select(e => new long[] { e.Key % NCX, e.Key / NCX, e.Value }).ToArray();
	}
	// a save put back (after ApplyEdits): FarmMinutes from it; the columns not grown yet leave the live lists (they come back, and
	// catch up, as they grow); any already grown with a minute catch up now
	public void FarmLoaded(long[][] saved)
	{
		FarmMinutes.Clear(); catching.Clear(); catchQueue.Clear(); catchOf.Clear();
		if (!Lazy) return;
		if (saved != null)
			foreach (var e in saved)
				if (e is { Length: 3 } && e[0] >= 0 && e[0] < NCX && e[1] >= 0 && e[1] < NCZ) FarmMinutes[(int)(e[1] * NCX + e[0])] = e[2];
		foreach (long i in Crops.Keys.Concat(Saplings.Keys).Concat(Soils).ToList())
		{
			int k = ColumnOf(i); if (Blocks.Grown(k % NCX, k / NCX)) continue;
			Crops.Remove(i); Saplings.Remove(i); Soils.Remove(i); soilIdle.Remove(i);
		}
		foreach (int k in FarmMinutes.Keys.ToList()) if (Blocks.Grown(k % NCX, k / NCX)) FarmInstall(k % NCX, k / NCX);
	}
}
