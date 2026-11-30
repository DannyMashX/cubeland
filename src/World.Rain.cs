using System;
using System.Collections.Generic;
using B = Cubeland.Blocks;

namespace Cubeland;

// (Beta 0.1.6.2) Where rain falls, and rain on farmland. The same rules as the web version.
public partial class World
{
	// ---- THE RAIN STOP: the highest block in a column that isn't air and isn't walk-through (noCollide and not a liquid: plants,
	// flowers, tufts, crops, saplings, torches, the first snow layer). Leaves, glass, slabs, stairs, doors (open or shut), fences,
	// pieces and water stop rain. Kept per column, worked out when first asked, renewed when a block in the column changes. ----
	short[] rainTop;
	const short RainUnknown = short.MinValue;
	public static bool StopsRain(int id) => id != 0 && (!B.B[id].NoCollide || B.B[id].Liquid);
	public int RainStop(int x, int z)
	{
		if (x < 0 || z < 0 || x >= WX || z >= WZ) return -1;
		if (rainTop == null) { rainTop = new short[WX * WZ]; Array.Fill(rainTop, RainUnknown); }
		int c = z * WX + x;
		if (rainTop[c] != RainUnknown) return rainTop[c];
		int y = Math.Min(WY - 1, ChunkTop[(z / CS) * NCX + x / CS]);   // (nothing in the chunk column stands higher)
		while (y >= 0 && !StopsRain(Blocks.Get(x, y, z))) y--;
		rainTop[c] = (short)y; return y;
	}
	// open sky at (x, y, z): nothing that stops rain above it. Under a roof: something is.
	public bool OpenSky(int x, int y, int z) => RainStop(x, z) < y;
	public bool UnderRoof(int x, int y, int z) => RainStop(x, z) > y;
	void RainChanged(int x, int y, int z, int id)
	{
		if (rainTop == null) return;
		int c = z * WX + x; if (rainTop[c] == RainUnknown) return;
		if (StopsRain(id)) { if (y > rainTop[c]) rainTop[c] = (short)y; }
		else if (y == rainTop[c]) rainTop[c] = RainUnknown;   // (the top went: look again when asked)
	}
	void RainForget(int c) { if (rainTop != null) rainTop[c] = RainUnknown; }
	void RainForgetChunk(int cx, int cz)
	{
		if (rainTop == null) return;
		for (int z = cz * CS; z < cz * CS + CS; z++) for (int x = cx * CS; x < cx * CS + CS; x++) rainTop[z * WX + x] = RainUnknown;
	}

	// ---- RAIN WATERS OPEN FARMLAND (the user's W1): a tilled soil with nothing that stops rain above it counts as touching water
	// while its weather cell has had rain or a thunderstorm in any of the last rainWetMinutes game minutes (worked out from the
	// clock: nothing is saved). The wet-soil update spreads it through joined soil as from water. Snow doesn't water. ----
	public Weather Weather;            // (set when the world opens)
	public Func<double> ClockNow;      // (the shared clock)
	readonly Dictionary<long, (long m, bool wet)> soakCache = new();
	public void ForgetSoak() => soakCache.Clear();   // (the test switch changed the weather)
	public bool RainSoaked(int x, int y, int z, long? minute = null)   // (Beta 0.1.6.5: minute = as of that game minute; else now)
	{
		if (Weather == null || (minute == null && ClockNow == null) || RainStop(x, z) != y) return false;
		long m = minute ?? Weather.Minute(ClockNow()); int cell = Weather.CellSize;
		int cx = (int)Weather.FDiv(x, cell), cz = (int)Weather.FDiv(z, cell); long key = (long)cz * 65536 + cx;
		if (soakCache.TryGetValue(key, out var hit) && hit.m == m) return hit.wet;
		bool wet = false;   // (the test switch forces every minute, past ones too)
		if (Weather.ForceKind >= 0) wet = Weather.Rains(Weather.ForceKind);
		else for (long k = m - Nums.N.WEATHER.rainWetMinutes + 1; k <= m && !wet; k++) wet = Weather.Rains(Weather.AtCell(cx, cz, k).Kind);
		soakCache[key] = (m, wet);
		return wet;
	}
}
