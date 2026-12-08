using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Cubeland;

// (Beta 0.1.6.2) The weather in play: made when a world opens and read where you stand; INDOORS (for the looks, the sounds and the
// slowing); storms slowing you and the mobs walking into the wind (the user's M4, M5); rain putting out burning (M2). The same
// rules as the web version.
public partial class Main
{
	public Weather.Reading Here;   // the weather where you stand, this minute
	float indoorsTarget, indoors, indoorsTimer; bool weatherArgDone;
	static WeatherNumbers WN => Nums.N.WEATHER;

	void TickWeather(float dt)
	{
		if (world == null) { look?.Clear(); Sound.I?.WeatherSound(0, 0, 0); return; }
		if (world.Weather == null && (!world.Lazy || world.Plan != null))
		{
			world.Weather = new Weather(world.Gen.Seed, world.Gen.Kind, World.WX, World.WZ, world.Plan, world.Gen);
			world.ClockNow = () => sky.Clock;
		}
		var w = world.Weather; if (w == null) { SeasonLooksTick(); return; }
		if (!weatherArgDone)
		{   // (test: --weather=KIND[,R] forces the weather everywhere: clear, cloudy, rain, snow, thunder, blizzard, fog, sandstorm)
			weatherArgDone = true;
			if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--weather=")) is { } wa) ForceWeather(wa[10..]);
			world.WinterOff = OS.GetCmdlineUserArgs().Contains("--nowinter");   // (test: the land as 0.1.6.5 showed it)
		}
		var p = player.Pos; Here = w.Now(p.X, p.Z, sky.Clock); sky.ClearHere = Here.Kind == Weather.Clear;   // (Beta 0.1.6.3: auroras want a clear sky)
		if ((indoorsTimer -= dt) <= 0) { indoorsTimer = 0.25f; indoorsTarget = IndoorsAt(p); }
		indoors = Mathf.MoveToward(indoors, indoorsTarget, dt);
		player.StormSlow = StormSlow(Here) * (1 - indoors);
		player.Wind = WindAt(p.X, p.Z);
		WeatherLooks(dt);
		SeasonLooksTick();   // (Beta 0.1.6.4)
		world.TickWinter(p.X, p.Z, (int)RenderBlocks + 32, WinterBudgetMs);   // (Beta 0.1.7.0: snow, ice and icicles near you)
		world.BushTick(Sky.DayOf(sky.Clock));   // (Beta 0.1.8.0: the bushes' day)
		world.SpreadHost = !netClient; world.SpreadTick(1.5);   // (Beta 0.1.8.0: spread-in's round at the day's turn, a little each frame)
		if (!netClient && (musselTimer -= dt) <= 0) { musselTimer += 1; if (musselTimer < 0) musselTimer = 1; world.MusselTick(rnd); }   // (Beta 0.1.8.0: the Mussel Beds, once a second, on the host or alone)
	}
	float musselTimer = 1;
	const double WinterBudgetMs = 3;
	// (Beta 0.1.7.0) a falling icicle at p: does it hit you? (Survival: a quarter heart)
	bool IcicleHits(Vector3 p)
	{
		var q = player.Pos;
		if (MathF.Abs(p.X - q.X) > 0.6f || MathF.Abs(p.Z - q.Z) > 0.6f || p.Y < q.Y || p.Y > q.Y + 1.8f) return false;
		HurtPlayer(1); return true;
	}
	// (test) force the weather everywhere ("" or "off": the real weather again)
	public void ForceWeather(string spec)
	{
		var w = world?.Weather; if (w == null) return;
		var parts = spec.Split(','); int k = Array.IndexOf(Weather.Names, parts[0] == "sandstorm" ? "sand" : parts[0]);
		w.ForceKind = k; w.ForceR = parts.Length > 1 && int.TryParse(parts[1], out int r) ? r : 1024; world.ForgetSoak();
	}

	// ---- storms slow you walking into the wind ----
	// how much a storm slows walking straight into the wind (0 none): a sandstorm or a blizzard, by its strength
	public static float StormSlow(Weather.Reading r) => r.Kind == Weather.Sand ? (float)(WN.slow.sandstorm * r.R / 1024.0) : r.Kind == Weather.Blizzard ? (float)(WN.slow.blizzard * r.R / 1024.0) : 0;
	// how straight into the wind a walk is: 1 straight into it, 0 across it or with it
	public static float IntoWind(Vector2 move, Vector2 wind) => move.LengthSquared() < 1e-6f ? 0 : Math.Max(0, -move.Normalized().Dot(wind));
	// the way the wind blows (unit, flat): east in every world type but Earthlike, where it's the plan's wind for the season (read
	// at the live clock); none (no slowing) where the plan's wind is still
	public Vector2 WindAt(float x, float z)
	{
		if (world?.Plan == null || !world.Lazy) return new Vector2(1, 0);
		var (wx, wz) = world.Plan.WindAt(x, z, Sky.S1024(sky.Clock, false) / 1024.0);
		var v = new Vector2((float)wx, (float)wz); return v.LengthSquared() > 1e-12f ? v.Normalized() : Vector2.Zero;
	}
	// a mob's walking speed in a storm: slowed the same way, unless it's sheltered (its indoors is 1 then, 0 otherwise)
	float MobStorm(Mob m, float vx, float vz)
	{
		var w = world.Weather; if (w == null) return 1;
		float slow = StormSlow(w.Now(m.X, m.Z, sky.Clock)); if (slow <= 0 || MobSheltered(m)) return 1;
		return 1 - slow * IntoWind(new Vector2(vx, vz), WindAt(m.X, m.Z));
	}
	// rain or snow at a spot (its cell's weather is wet): Zombies and Skeletons don't burn there by day (the user's M2); under
	// a roof they never burn, as ever (leaves let the sun through, so under leaves they burn on a dry day)
	bool WetWeatherAt(float x, float z) => world.Weather is { } w && Weather.IsWet(w.Now(x, z, sky.Clock).Kind);

	// ---- INDOORS (0-1): under a roof (the rain stop above your head block), then how many of 8 directions meet a wall within 12
	// blocks, at head or feet height, before a column open to the sky; 16 or more blocks under the rain stop is underground (1).
	// Your feet block is floor(y) and your head block the one above it ----
	public float IndoorsAt(Vector3 feet)
	{
		int x = (int)MathF.Floor(feet.X), z = (int)MathF.Floor(feet.Z), fy = (int)MathF.Floor(feet.Y), hy = fy + 1;
		int stop = world.RainStop(x, z);
		if (stop <= hy) return 0;
		if (stop >= hy + 16) return 1;
		return IndoorsTarget(ShutDirections(x, z, hy, fy));
	}
	public static float IndoorsTarget(int shut) { float t = Math.Clamp((shut / 8f - 0.5f) / (7 / 8f - 0.5f), 0, 1); return t * t * (3 - 2 * t); }
	public int ShutDirections(int x, int z, int hy, int fy)
	{
		int shut = 0;
		for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++)
			if ((dx != 0 || dz != 0) && !OpensOut(x, z, dx, dz, hy) && !OpensOut(x, z, dx, dz, fy)) shut++;
		return shut;
	}
	bool OpensOut(int x, int z, int dx, int dz, int y)
	{
		for (int k = 1; k <= 12; k++)
		{
			int ax = x + dx * k, az = z + dz * k;
			if (ax < 0 || az < 0 || ax >= World.WX || az >= World.WZ) return true;   // (past the world's edge: open sky)
			if (world.Solid(ax, y, az)) return false;                                // (a wall: a shut door counts, an open one doesn't)
			if (world.RainStop(ax, az) < y) return true;                              // (open sky at this height)
		}
		return false;
	}
}
