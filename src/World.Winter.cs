using System;
using System.Collections.Generic;
using B = Cubeland.Blocks;

namespace Cubeland;

// (Beta 0.1.7.0) Winter on the land: snow on the ground, frozen still water and icicles, worked out from the weather (Winter.cs)
// and the real blocks by the same rules as the web version (the joint winter draft 2, as the user answered it). Nothing here is
// saved or changes a block. It's an overlay that play reads through See (walking, drawing, aiming, breaking, placing, mobs
// walking), while GetBlock stays the real block (saves and edits, water, the farm, light, the staircases). Only the marks a
// player leaves by digging snow, breaking ice or an icicle are kept, until they end by rule; they're never saved either.
public partial class World
{
	public Winter Wint;                // (made with the weather)
	public bool WinterOff;             // (test: --nowinter, the land as 0.1.6.5 showed it)
	public Action<int, int, int> IcicleFalls;   // (an icicle came away: the game drops one, see SetBlock)
	static SnowNumbers SN => Nums.N.SNOW;
	static IceNumbers IN => Nums.N.ICE;
	public const int Icicle = 5108;
	const byte KOpen = 1, KUnder = 2, KLeaf = 3, KLogged = 4, KBuried = 5, KLand = 6;

	// ---- the weather cells' winter: the warmth of the last year (a ring), the snow depth, frozen or not, the drips ----
	sealed class WCell
	{
		public long M = -1; public long D; public bool Frozen; public int Drips; public long DripsM = -1;
		public readonly int[] Ring = new int[Winter.Year + 1];
		public int Dx, Dz; public bool WayOk;
	}
	readonly Dictionary<int, WCell> wcells = new();
	long winterM = -1;
	WCell CellAt(int cx, int cz) { (cx, cz) = Weather.ClampCell(cx, cz); return wcells.TryGetValue(cz * 65536 + cx, out var c) && c.M == winterM ? c : null; }
	WCell CellFor(int cx, int cz)
	{
		(cx, cz) = Weather.ClampCell(cx, cz); int k = cz * 65536 + cx;
		if (!wcells.TryGetValue(k, out var c)) wcells[k] = c = new WCell();
		return c;
	}
	long RingTn(WCell c, long m) => c.Ring[(int)(m % (Winter.Year + 1))];
	// worked out afresh at minute M (the expensive part: the snow's fold, at most a year of the weather)
	void CellFresh(WCell c, int cx, int cz, long M)
	{
		(cx, cz) = Weather.ClampCell(cx, cz);
		long lo = Math.Max(0, M - Winter.Year);
		for (long m = lo; m <= M; m++) c.Ring[(int)(m % (Winter.Year + 1))] = (int)Weather.TnAt(cx, cz, m);
		Func<long, long> tn = m => RingTn(c, m);
		c.Frozen = Winter.Frozen(M, tn);
		long r0 = 0;
		for (long m = M; m >= lo; m--) if (Wint.IsReset(cx, cz, m, tn)) { r0 = m; break; }
		bool cold = false;
		for (long m = r0 + 1; m <= M && !cold; m++) if (tn(m) < Nums.N.WEATHER.snowBelow) cold = true;   // (no snow can have fallen: d stays 0)
		long d = 0;
		if (cold) for (long m = r0 + 1; m <= M; m++) d = Wint.Step(cx, cz, m, d);
		c.D = d; c.M = M; c.DripsM = -1;
	}
	// a minute on
	void CellStep(WCell c, int cx, int cz)
	{
		(cx, cz) = Weather.ClampCell(cx, cz);
		long m = c.M + 1; int t = (int)Weather.TnAt(cx, cz, m);
		c.Ring[(int)(m % (Winter.Year + 1))] = t;
		if (t < IN.freezeBelow) c.Frozen = true; else if (t > IN.openAbove) c.Frozen = false;
		c.D = Wint.IsReset(cx, cz, m, mm => RingTn(c, mm)) ? 0 : Wint.Step(cx, cz, m, c.D);
		c.M = m; c.DripsM = -1;
	}
	int CellDrips(WCell c)
	{
		if (c.DripsM != c.M) { c.Drips = Winter.Drips(c.M, m => RingTn(c, m)); c.DripsM = c.M; }
		return c.Drips;
	}
	(int dx, int dz) CellWay(int cx, int cz)
	{
		var c = CellFor(cx, cz);
		if (!c.WayOk) { (c.Dx, c.Dz) = Wint.DriftWay(cx, cz); c.WayOk = true; }
		return (c.Dx, c.Dz);
	}

	// ---- each 16x16 column of chunks: its snow spots, still water and eaves (from the real blocks), and what shows now ----
	struct WSpot { public short Y; public byte Kind, L, Drift; public bool Open; public int Id; }
	sealed class WCol
	{
		public bool StaticOk;
		public WSpot[][] Spots = new WSpot[256][];
		public short[] WaterY = new short[256]; public bool[] WaterOpen = new bool[256]; public byte[] WaterDrift = new byte[256];
		public short[][] Eaves = new short[256][];
		public bool Any;   // (any spot, water or eave at all)
		public long DynM = -1; public bool DynDirty = true;
		public bool Edited;   // (a real edit touched it: the next read on the game's own thread works it out again at once)
		public Dictionary<int, int> Shown = new(); public Dictionary<int, byte> Stage = new();
		public int MinY = int.MaxValue, MaxY = int.MinValue;
	}
	WCol[] wcols;
	public static int WKey(int lx, int y, int lz) => (y << 8) | (lz << 4) | lx;

	// the block as play sees it: the worked-out snow, ice or icicle there, else the real block. A column a real edit touched is worked
	// out again by the first read after it on the game's own thread (so the new state, snow on a block just put down included, is there
	// at once for walking, aiming and breaking, as in the web version; the drawing follows). The drawing threads read what's worked out.
	public int See(int x, int y, int z)
	{
		if (y < 0) return 3;
		if (x < 0 || z < 0 || x >= WX || z >= WZ || y >= WY) return 0;
		var cols = wcols;
		if (cols != null)
		{
			var wc = cols[(z >> 4) * NCX + (x >> 4)];
			if (wc != null && wc.Edited) Settle(wc, x >> 4, z >> 4);
			if (wc != null && y >= wc.MinY && y <= wc.MaxY && wc.Shown.TryGetValue(WKey(x & 15, y, z & 15), out int s)) return s;
		}
		int r = Blocks.Get(x, y, z);
		return Bushes.Leafy(r) ? BushShown(x, y, z, r) : r;   // (Beta 0.1.8.0: a bush shows its day's stage)
	}
	// an icicle's stage (1 short, 2 full; a placed one is always full), 0 if none
	public int IcicleStage(int x, int y, int z)
	{
		if (!Inside(x, y, z)) return 0;
		var wc = wcols?[(z >> 4) * NCX + (x >> 4)];
		if (wc != null && wc.Edited) Settle(wc, x >> 4, z >> 4);
		if (wc != null && wc.Stage.TryGetValue(WKey(x & 15, y, z & 15), out byte st)) return st;
		return Blocks.Get(x, y, z) == Icicle ? 2 : 0;
	}
	// (Beta 0.1.7.0) the game's own thread (set by the game at start): only it works an edited column out on a read
	public static int PlayThread = -1;
	// an edited column worked out again now, on a read on the game's own thread, when its weather cells are ready for this minute
	// (else the next tick does it, nearest first, as before)
	void Settle(WCol wc, int ccx, int ccz)
	{
		if (Environment.CurrentManagedThreadId != PlayThread || winterM < 0 || Weather == null || Lazy && !Blocks.Grown(ccx, ccz)) return;
		foreach (var (cx, cz) in CellsOf(ccx, ccz)) if (CellAt(cx, cz) == null) return;
		if (!wc.StaticOk) WinterStatic(wc, ccx, ccz);
		var dirty = new HashSet<int>(); WinterDynamic(wc, ccx, ccz, dirty);
		if (dirty.Count > 0) ChunksChanged?.Invoke(dirty);
	}
	// is what shows here worked out (not the real block)?
	public bool WorkedOut(int x, int y, int z)
	{
		if (!Inside(x, y, z)) return false;
		var wc = wcols?[(z >> 4) * NCX + (x >> 4)];
		if (wc != null && wc.Edited) Settle(wc, x >> 4, z >> 4);
		return wc != null && wc.Shown.ContainsKey(WKey(x & 15, y, z & 15));
	}
	// the highest worked-out spot in a column of chunks (-1 if none), so its chunks are drawn up to it
	public int WinterTop(int cx, int cz) { var wc = wcols?[cz * NCX + cx]; return wc != null && wc.MaxY >= 0 ? wc.MaxY : -1; }
	// how many weather snow layers lie in a spot (0 if none: for spawning)
	public int WeatherSnowAt(int x, int y, int z)
	{
		if (!WorkedOut(x, y, z)) return 0;
		int s = See(x, y, z); return IsSnowLayer(s) ? s - B.Snow + 1 : 0;
	}

	// ---- the rules' pieces ----
	static bool Holds(int b) => b != 0 && B.Get(b) is { } d && d.Shape == null && !d.Liquid && !d.NoCollide && !d.Item && !B.IsSoil(b);
	public static bool HoldsSnow(int b) => Holds(b);
	static bool OneBlockPlant(int b) => B.Get(b) is { Shape: "plant", NoCollide: true, Top: false, Grows: null, Crop: null } d
		&& (d.Box == null || d.Box[4] < 1) && b != WitheredCrop && !B.IsAnyCrop(b);
	static bool IsSnowLayer(int b) => b >= B.Snow && b < B.SnowBlock;
	// (Beta 0.1.8.0) lichen: on the floor (face 0) it's buried by snow like a plant; on a side or a ceiling (faces 1-5) the walk
	// down (and under leaves) and each spot's above and below reads pass it like air, so snow lies there as in air and shows over
	// it. The eaves still want real air. (The same as the web version)
	static bool FloorLichen(int b) => B.Get(b) is { Shape: "lichen", Face: 0 };
	static bool SideLichen(int b) => B.Get(b) is { Shape: "lichen", Face: > 0 };
	static int AirIfSide(int b) => SideLichen(b) ? 0 : b;
	const int NoTop = int.MinValue;
	// a column's TOP for drifts and eaves: its highest real block that isn't air, walked through or a snow layer (liquids count)
	int TopAt(int x, int z)
	{
		if (x < 0 || z < 0 || x >= WX || z >= WZ) return NoTop;
		if (Lazy && !Blocks.Grown(x >> 4, z >> 4)) return NoTop;
		for (int y = Math.Min(WY - 1, ChunkTop[(z >> 4) * NCX + (x >> 4)] - 1); y >= 0; y--)
		{
			int b = Blocks.Get(x, y, z);
			if (b == 0) continue;
			var d = B.B[b];
			if (d.Liquid || (!d.NoCollide && !IsSnowLayer(b))) return y;
		}
		return -1;
	}
	byte DriftAt(int x, int z, int y, Dictionary<int, int> tops)
	{
		var (dx, dz) = CellWay((int)Weather.FDiv(x, Weather.CellSize), (int)Weather.FDiv(z, Weather.CellSize));
		if (dx == 0 && dz == 0) return 0;
		for (int k = 1; k <= 4; k++)
		{
			int nx = x - k * dx, nz = z - k * dz, key = nz * 65536 + nx;
			if (nx < 0 || nz < 0 || nx >= WX || nz >= WZ) continue;
			if (!tops.TryGetValue(key, out int t)) tops[key] = t = TopAt(nx, nz);
			if (t == NoTop) continue;
			if (t >= y) return (byte)SN.drift[k - 1];
		}
		return 0;
	}
	// a column of chunks' spots, water and eaves, from the real blocks
	void WinterStatic(WCol wc, int ccx, int ccz)
	{
		wc.Any = false; var tops = new Dictionary<int, int>(); var spots = new List<WSpot>(); var eaves = new List<short>();
		bool grown = !Lazy || Blocks.Grown(ccx, ccz);
		for (int lz = 0; lz < 16; lz++) for (int lx = 0; lx < 16; lx++)
		{
			int s = lz * 16 + lx, x = ccx * CS + lx, z = ccz * CS + lz;
			wc.Spots[s] = null; wc.Eaves[s] = null; wc.WaterY[s] = -1;
			if (!grown) continue;
			spots.Clear(); eaves.Clear();
			bool leaves = false; int y = Math.Min(WY - 1, ChunkTop[ccz * NCX + ccx] - 1);
			while (y >= 0)
			{
				int b = Blocks.Get(x, y, z);
				if (b == 0 || SideLichen(b)) { y--; continue; }   // (Beta 0.1.8.0: side and ceiling lichen passed over like air)
				int below = y > 0 ? AirIfSide(Blocks.Get(x, y - 1, z)) : 3;
				if (B.CanSnowLog(b) && (B.IsPieces(b) || Holds(below))) { spots.Add(new WSpot { Y = (short)y, Kind = KLogged, Open = !leaves, Id = B.WithSnow(b, 1) }); break; }
				if ((OneBlockPlant(b) || FloorLichen(b)) && Holds(below)) { spots.Add(new WSpot { Y = (short)y, Kind = KBuried, Open = !leaves }); break; }   // (floor lichen: buried like a plant)
				if (IsSnowLayer(b)) { spots.Add(new WSpot { Y = (short)y, Kind = KLand, Open = !leaves, L = (byte)B.B[b].Layers }); break; }
				int above = y + 1 < WY ? AirIfSide(Blocks.Get(x, y + 1, z)) : 0;
				if (b == B.Water)
				{   // still water with air above: it freezes in a FROZEN cell, and then it holds snow (the spot above it)
					if (above == 0) { wc.WaterY[s] = (short)y; wc.WaterOpen[s] = !leaves; wc.WaterDrift[s] = y + 1 < WY ? DriftAt(x, z, y + 1, tops) : (byte)0; wc.Any = true; }
					break;
				}
				if (Holds(b) && above == 0 && y + 1 < WY)
					spots.Add(new WSpot { Y = (short)(y + 1), Kind = B.IsLeaves(b) ? KLeaf : leaves ? KUnder : KOpen, Open = !leaves && !B.IsLeaves(b) });
				if (!B.IsLeaves(b)) break;
				leaves = true; y--;
			}
			for (int k = 0; k < spots.Count; k++)
				if (spots[k].Open && spots[k].Kind is KOpen or KBuried or KLand) { var sp = spots[k]; sp.Drift = DriftAt(x, z, sp.Y, tops); spots[k] = sp; }
			if (spots.Count > 0) { wc.Spots[s] = spots.ToArray(); wc.Any = true; }
			// eaves: air under a block that holds snow (not leaves), beside air open to the sky
			int minN = int.MaxValue;
			foreach (var (ox, oz) in Sides4)
			{
				int key = (z + oz) * 65536 + x + ox;
				if (!tops.TryGetValue(key, out int t)) tops[key] = t = TopAt(x + ox, z + oz);
				if (t != NoTop) minN = Math.Min(minN, t);
			}
			if (minN == int.MaxValue) continue;
			for (int ey = Math.Max(0, minN + 1); ey < Math.Min(WY - 1, ChunkTop[ccz * NCX + ccx] - 1); ey++)
			{
				if (Blocks.Get(x, ey, z) != 0) continue;
				int r = Blocks.Get(x, ey + 1, z);
				if (!Holds(r) || B.IsLeaves(r)) continue;
				foreach (var (ox, oz) in Sides4)
				{
					int nx = x + ox, nz = z + oz;
					if (!Inside(nx, ey, nz) || Blocks.Get(nx, ey, nz) != 0) continue;
					if (tops.TryGetValue(nz * 65536 + nx, out int t) && t != NoTop && t < ey) { eaves.Add((short)ey); break; }
				}
			}
			if (eaves.Count > 0) { wc.Eaves[s] = eaves.ToArray(); wc.Any = true; }
		}
		wc.StaticOk = true; wc.DynDirty = true;   // (marks end only by their rule, in every game alike: one on a spot that isn't a spot now does nothing)
	}
	static readonly (int, int)[] Sides4 = { (1, 0), (-1, 0), (0, 1), (0, -1) };

	// the cells a column of chunks reads (the base blends cells round each column; frozen and drips read each column's own cell)
	IEnumerable<(int, int)> CellsOf(int ccx, int ccz)
	{
		int C = Weather.CellSize;
		int x0 = (int)Weather.FDiv(ccx * CS - C / 2, C), x1 = (int)Weather.FDiv(ccx * CS + 15 - C / 2, C) + 1;
		int z0 = (int)Weather.FDiv(ccz * CS - C / 2, C), z1 = (int)Weather.FDiv(ccz * CS + 15 - C / 2, C) + 1;
		for (int cz = z0; cz <= z1; cz++) for (int cx = x0; cx <= x1; cx++) yield return (cx, cz);
	}
	// what shows now in a column of chunks (its cells ready); the spots that changed are drawn again
	void WinterDynamic(WCol wc, int ccx, int ccz, HashSet<int> dirty)
	{
		var shown = new Dictionary<int, int>(); var stage = new Dictionary<int, byte>(); int minY = int.MaxValue, maxY = int.MinValue;
		if (wc.Any)
		{
			int C = Weather.CellSize; bool marks = winterMarks.Count > 0;
			bool Marked(int x, int y, int z, int k) => marks && winterMarks.TryGetValue(Idx(x, y, z), out var mk) && mk.K == k;
			void Show(int lx, int y, int lz, int id) { shown[WKey(lx, y, lz)] = id; minY = Math.Min(minY, y); maxY = Math.Max(maxY, y); }
			for (int lz = 0; lz < 16; lz++) for (int lx = 0; lx < 16; lx++)
			{
				int s = lz * 16 + lx, x = ccx * CS + lx, z = ccz * CS + lz;
				var sp = wc.Spots[s]; var ev = wc.Eaves[s]; int wy = wc.WaterY[s];
				if (sp == null && ev == null && wy < 0) continue;
				int bse = Wint.Base(x, z, (cx, cz) => CellAt(cx, cz)?.D ?? 0);
				var own = CellAt((int)Weather.FDiv(x, C), (int)Weather.FDiv(z, C));
				int Lay(bool open, int drift) => bse < 1 ? 0 : open ? Math.Min(SN.layers, bse + drift) : Math.Min(SN.underLayers, bse);
				bool first = false;
				if (sp != null)
				{
					first = true;
					foreach (var p in sp)
					{
						if (Marked(x, p.Y, z, 0)) continue;
						switch (p.Kind)
						{
							case KOpen: { int n = Lay(true, p.Drift); if (n > 0) Show(lx, p.Y, lz, B.Snow + n - 1); break; }
							case KUnder: { int n = Math.Min(SN.underLayers, Math.Max(0, bse)); if (n > 0) Show(lx, p.Y, lz, B.Snow + n - 1); break; }
							case KLeaf: { int n = Math.Min(SN.leafLayers, Math.Max(0, bse)); if (n > 0) Show(lx, p.Y, lz, B.Snow + n - 1); break; }
							case KLogged: if (bse >= 1 && p.Id != Blocks.Get(x, p.Y, z)) Show(lx, p.Y, lz, p.Id); break;
							case KBuried: { int n = Lay(p.Open, p.Drift); if (n > 0) Show(lx, p.Y, lz, B.Snow + n - 1); break; }
							case KLand: { int n = Math.Max(p.L, Lay(p.Open, p.Drift)); if (n != p.L) Show(lx, p.Y, lz, B.Snow + n - 1); break; }
						}
					}
				}
				if (wy >= 0 && own != null && own.Frozen && !Marked(x, wy, z, 1))
				{
					Show(lx, wy, lz, B.Ice); first = true;
					int n = Lay(wc.WaterOpen[s], wc.WaterDrift[s]);
					if (n > 0 && wy + 1 < WY && !Marked(x, wy + 1, z, 0)) Show(lx, wy + 1, lz, B.Snow + n - 1);
				}
				if (ev != null && first && bse >= 1 && own != null && CellDrips(own) is int dr && dr >= 1)
					foreach (short ey in ev)
						if (!Marked(x, ey, z, 2) && Wint.IcicleHere(x, ey, z)) { Show(lx, ey, lz, Icicle); stage[WKey(lx, ey, lz)] = (byte)Math.Min(2, dr); }
			}
		}
		// what changed is drawn again
		var old = wc.Shown; var oldStage = wc.Stage;
		void Changed(int key) { int y = key >> 8, x = ccx * CS + (key & 15), z = ccz * CS + ((key >> 4) & 15); MarkDirty(x, y, z, dirty); }
		foreach (var (k, v) in shown) if (!old.TryGetValue(k, out int o) || o != v || (stage.TryGetValue(k, out byte st) && (!oldStage.TryGetValue(k, out byte ost) || ost != st))) Changed(k);
		foreach (var k in old.Keys) if (!shown.ContainsKey(k)) Changed(k);
		wc.Shown = shown; wc.Stage = stage; wc.MinY = minY; wc.MaxY = maxY == int.MinValue ? -1 : maxY;
		if (minY == int.MaxValue) wc.MinY = int.MaxValue;
		wc.DynM = winterM; wc.DynDirty = false; wc.Edited = false;
	}

	// ---- marks: snow dug, ice broken, an icicle broken (never saved; they end by rule) ----
	public readonly struct WMark { public readonly int K; public readonly long M, Checked; public WMark(int k, long m, long c) { K = k; M = m; Checked = c; } }
	readonly Dictionary<long, WMark> winterMarks = new();
	public IEnumerable<(long i, int k, long m)> WinterMarks() { foreach (var (i, mk) in winterMarks) yield return (i, mk.K, mk.M); }
	public Action<long, int, long> MarkMade;   // (a mark made here: multiplayer sends it)
	public void AddWinterMark(long i, int k, long m, bool send)
	{
		if (k < 0 || k > 2) return;
		winterMarks[i] = new WMark(k, m, m);
		if (send) MarkMade?.Invoke(i, k, m);
		ExpireMarks();   // (one made in a past minute may have ended already)
		var (x, _, z) = FromIdx(i); var wc = wcols?[(z >> 4) * NCX + (x >> 4)];
		if (wc == null) return;
		if (wc.StaticOk && wc.DynM == winterM)
		{   // (its column worked out this minute, so its cells are ready: what shows changes at once, for walking and aiming)
			var dirty = new HashSet<int>(); WinterDynamic(wc, x >> 4, z >> 4, dirty);
			if (dirty.Count > 0) ChunksChanged?.Invoke(dirty);
		}
		else wc.DynDirty = true;
	}
	void ExpireMarks()
	{
		if (winterMarks.Count == 0 || winterM < 0 || Weather == null) return;
		List<long> gone = null; List<(long, WMark)> moved = null;
		foreach (var (i, mk) in winterMarks)
		{
			bool end = false;
			if (mk.K == 0)
			{   // snow: at the first minute after it with snow falling in its column's own cell
				var (x, _, z) = FromIdx(i); int cx = (int)Weather.FDiv(x, Weather.CellSize), cz = (int)Weather.FDiv(z, Weather.CellSize);
				long from = Math.Max(mk.Checked, mk.M) + 1;
				for (long m = from; m <= winterM && !end; m++) { int kind = Weather.AtCell(cx, cz, m).Kind; end = kind is Weather.Snow or Weather.Blizzard; }
				if (!end && winterM > mk.Checked) (moved ??= new()).Add((i, new WMark(mk.K, mk.M, winterM)));
			}
			else end = winterM >= 40 * (Weather.FDiv(mk.M, 40) + 1);   // (ice and icicles: when the next game day starts)
			if (end) (gone ??= new()).Add(i);
		}
		if (moved != null) foreach (var (i, mk) in moved) winterMarks[i] = mk;
		if (gone != null)
			foreach (long i in gone)
			{
				winterMarks.Remove(i); var (x, _, z) = FromIdx(i);
				var wc = wcols?[(z >> 4) * NCX + (x >> 4)]; if (wc != null) wc.DynDirty = true;
			}
	}

	// ---- edits: the columns of chunks within reach of a change work their spots out again ----
	// a real block changed at (x, y, z): what showed there, just above it (snow lying on it) and just under it (an icicle hanging
	// from it) goes at once (a new copy, for the drawing threads), so nothing drawn meets it; the columns in reach are marked edited,
	// and the next read works them out again (see See), or else the next tick
	public void WinterEdited(int x, int y, int z)
	{
		WinterTouch(x, z);
		var wc = wcols?[(z >> 4) * NCX + (x >> 4)];
		if (wc == null || wc.Shown.Count == 0 || y + 1 < wc.MinY || y - 1 > wc.MaxY) return;
		HashSet<int> dirty = null; Dictionary<int, int> shown = null; Dictionary<int, byte> stage = null;
		for (int yy = Math.Max(0, y - 1); yy <= y + 1; yy++)
		{
			int key = WKey(x & 15, yy, z & 15);
			if (!wc.Shown.ContainsKey(key)) continue;
			shown ??= new Dictionary<int, int>(wc.Shown); stage ??= new Dictionary<int, byte>(wc.Stage);
			shown.Remove(key); stage.Remove(key); MarkDirty(x, yy, z, dirty ??= new());
		}
		if (shown != null) { wc.Stage = stage; wc.Shown = shown; }
		if (dirty != null) ChunksChanged?.Invoke(dirty);
	}
	public void WinterTouch(int x, int z)
	{
		if (wcols == null) return;
		for (int ccz = Math.Max(0, (z - 5) >> 4); ccz <= Math.Min(NCZ - 1, (z + 5) >> 4); ccz++)
			for (int ccx = Math.Max(0, (x - 5) >> 4); ccx <= Math.Min(NCX - 1, (x + 5) >> 4); ccx++)
				if (wcols[ccz * NCX + ccx] is { } wc) { wc.StaticOk = false; wc.Edited = true; }
	}
	void WinterColumnGone(int ccx, int ccz)
	{
		if (wcols == null) return;
		if (wcols[ccz * NCX + ccx] is { } wc && wc.Shown.Count > 0)
		{   // (its worked-out blocks go with it)
			var dirty = new HashSet<int>();
			foreach (int key in wc.Shown.Keys) MarkDirty(ccx * CS + (key & 15), key >> 8, ccz * CS + ((key >> 4) & 15), dirty);
			wcols[ccz * NCX + ccx] = null;
			ChunksChanged?.Invoke(dirty);
		}
		else wcols[ccz * NCX + ccx] = null;
		WinterTouchColumn(ccx, ccz);
	}
	// a column of chunks grown or gone: it and its neighbours (whose drifts and eaves read across) work their spots out again
	void WinterTouchColumn(int ccx, int ccz)
	{
		if (wcols == null) return;
		for (int cz = Math.Max(0, ccz - 1); cz <= Math.Min(NCZ - 1, ccz + 1); cz++)
			for (int cx = Math.Max(0, ccx - 1); cx <= Math.Min(NCX - 1, ccx + 1); cx++)
				if (wcols[cz * NCX + cx] is { } wc) wc.StaticOk = false;
	}
	// the falling-icicle rule: a live edit turning a block that holds snow into one that doesn't, over an icicle
	void WinterBeforeEdit(int x, int y, int z, int old, int id)
	{
		if (y > 0 && Holds(old) && !Holds(id) && See(x, y - 1, z) == Icicle) IcicleFalls?.Invoke(x, y - 1, z);
	}

	// ---- each frame: the clock's minute, the cells, the columns of chunks near the player (nearest first, within a time budget) ----
	int winterPcx = int.MinValue, winterPcz, winterR;
	readonly List<int> winterNear = new();
	int winterNext;
	public void TickWinter(float px, float pz, int radiusBlocks, double budgetMs)
	{
		if (Weather == null || ClockNow == null) return;
		if (WinterOff) { if (wcols != null) { for (int k = 0; k < wcols.Length; k++) if (wcols[k] != null) WinterColumnGone(k % NCX, k / NCX); wcols = null; } return; }
		Wint ??= new Winter(Weather, Plan);
		wcols ??= new WCol[NCX * NCZ];
		var sw = System.Diagnostics.Stopwatch.StartNew();
		long M = Weather.Minute(ClockNow());
		if (M != winterM)
		{
			bool jump = winterM < 0 || M < winterM || M - winterM > 60;
			foreach (var (k, c) in wcells)
			{
				if (c.M < 0) continue;
				if (jump || c.M != winterM) { c.M = -1; continue; }   // (worked out again when needed)
				int cx = k % 65536, cz = k / 65536;
				while (c.M < M) CellStep(c, cx, cz);
			}
			winterM = M;
			foreach (var wc in wcols) if (wc != null) wc.DynDirty = true;
			ExpireMarks();
			winterNext = 0;
		}
		// the columns of chunks near the player, nearest first
		int pcx = (int)px >> 4, pcz = (int)pz >> 4, r = radiusBlocks / CS + 1;
		if (pcx != winterPcx || pcz != winterPcz || r != winterR)
		{
			winterPcx = pcx; winterPcz = pcz; winterR = r; winterNear.Clear();
			for (int cz = Math.Max(0, pcz - r); cz <= Math.Min(NCZ - 1, pcz + r); cz++)
				for (int cx = Math.Max(0, pcx - r); cx <= Math.Min(NCX - 1, pcx + r); cx++)
					if ((cx - pcx) * (cx - pcx) + (cz - pcz) * (cz - pcz) <= r * r) winterNear.Add(cz * NCX + cx);
			winterNear.Sort((a, b) => ((a % NCX - pcx) * (a % NCX - pcx) + (a / NCX - pcz) * (a / NCX - pcz)).CompareTo((b % NCX - pcx) * (b % NCX - pcx) + (b / NCX - pcz) * (b / NCX - pcz)));
			// (columns of chunks far away go)
			var keep = new HashSet<int>(winterNear);
			for (int k = 0; k < wcols.Length; k++) if (wcols[k] != null && !keep.Contains(k)) { int cx = k % NCX, cz = k / NCX; if (Math.Abs(cx - pcx) > r + 2 || Math.Abs(cz - pcz) > r + 2) WinterColumnGone(cx, cz); }
			winterNext = 0;
		}
		var dirty = new HashSet<int>();
		for (int n = 0; n < winterNear.Count && sw.Elapsed.TotalMilliseconds < budgetMs; n++)
		{
			int k = winterNear[n], ccx = k % NCX, ccz = k / NCX;
			if (Lazy && !Blocks.Grown(ccx, ccz)) continue;
			var wc = wcols[k] ??= new WCol();
			if (!wc.StaticOk) WinterStatic(wc, ccx, ccz);
			if (!wc.DynDirty && wc.DynM == winterM) continue;
			bool ready = true;
			foreach (var (cx, cz) in CellsOf(ccx, ccz))
			{
				var c = CellFor(cx, cz);
				if (c.M != winterM) { if (sw.Elapsed.TotalMilliseconds >= budgetMs) { ready = false; break; } CellFresh(c, cx, cz, winterM); }
			}
			if (!ready) break;
			WinterDynamic(wc, ccx, ccz, dirty);
		}
		if (dirty.Count > 0) ChunksChanged?.Invoke(dirty);
	}
	// (tests) a column's TOP; the base (layers) at a spot now; what shows in a column now, as (y, id)
	public int SnowTop(int x, int z) => TopAt(x, z);
	public int WinterBase(int x, int z) => Wint == null ? 0 : Wint.Base(x, z, (cx, cz) => CellAt(cx, cz)?.D ?? 0);
	public List<(int y, int id)> WinterShown(int x, int z)
	{
		var list = new List<(int y, int id)>(); var wc = wcols?[(z >> 4) * NCX + (x >> 4)];
		if (wc != null) foreach (var (k, v) in wc.Shown) if ((k & 15) == (x & 15) && ((k >> 4) & 15) == (z & 15)) list.Add((k >> 8, v));
		return list;
	}
	// (tests) everything near (x, z) worked out now, whatever the time it takes
	public void WinterNow(float px, float pz, int radiusBlocks) => TickWinter(px, pz, radiusBlocks, double.MaxValue);
}
