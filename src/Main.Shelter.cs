using System;
using System.Linq;
using Godot;

namespace Cubeland;

// (Beta 0.1.6.2) ANIMALS SHELTER FROM THE WEATHER (the user's M1; the host's game). mobs.json WEATHER.who says who:
// "most" (cows, chickens, deer, goats, boar, Dan the chocolate man) in rain or snow of strength shelterAt or more, any
// thunderstorm, blizzard or sandstorm; "storms" (ducks, which like the rain) only thunderstorms and sandstorms; "worst" (bears)
// only thunderstorms and blizzards. The call is checked every 0.5 s at the animal's own spot; it ends when the kind leaves its
// list, or for rain and snow when the strength drops below clearAt. Called, a grown animal that isn't sheltered (the rain stop
// at or above the top of its head) looks for the nearest spot within shelterRange where it could stand sheltered (8 tries a
// second), walks there and stands, turning now and then; after giveUp seconds without finding one it waits where it is.
// Meanwhile it doesn't graze or forage; feeding, breeding and fleeing work as ever, and the young follow their mothers in.
// Monsters never shelter. While it rains (not storms), ducks wander and look for water duckRainBoost times as often.
public partial class Main
{
	static MobWeather MW => Nums.Mobs.WEATHER;
	// sheltered: the rain stop of its column is at or above the top of its head
	bool MobSheltered(Mob m) => MobShelteredAt(m.X, m.Y, m.Z, m.Height);
	bool MobShelteredAt(float x, float y, float z, float height) => world.RainStop((int)MathF.Floor(x), (int)MathF.Floor(z)) >= (int)MathF.Ceiling(y + height);

	// does the weather at its spot call it to shelter? (a call already going holds rain and snow down to clearAt)
	bool ShelterCall(Mob m)
	{
		var w = world.Weather; if (w == null || MW?.who == null || !MW.who.TryGetValue(m.Type, out var who)) return false;
		var r = w.Now(m.X, m.Z, sky.Clock); int k = r.Kind;
		bool wet = (k == Weather.Rain || k == Weather.Snow) && r.R >= (m.Sheltering ? MW.clearAt : MW.shelterAt);
		return who switch
		{
			"most" => wet || k is Weather.Thunder or Weather.Blizzard or Weather.Sand,
			"storms" => k is Weather.Thunder or Weather.Sand,
			"worst" => k is Weather.Thunder or Weather.Blizzard,
			_ => false,
		};
	}
	// each frame, before its own thinking: the call (every 0.5 s), no grazing while called, and a duck enjoying the rain
	void ShelterUpdate(Mob m, float dt)
	{
		if (world.Weather == null) return;
		if ((m.ShelterCheck -= dt) <= 0)
		{
			m.ShelterCheck = 0.5f;
			bool call = ShelterCall(m);
			if (call != m.Sheltering)
			{
				m.Sheltering = call; m.ShelterT = 0; m.ShelterGoal = null; m.ShelterBad = null;
				if (!call) m.Timer = Math.Min(m.Timer, 0.5f + (float)rnd.NextDouble());   // (back to what it was doing)
			}
			m.DuckRain = m.Type == "duck" && world.Weather.Now(m.X, m.Z, sky.Clock).Kind == Weather.Rain;
		}
		if (m.Sheltering) m.Grazing = 0;
		if (m.DuckRain) { float extra = dt * (float)(MW.duckRainBoost - 1); m.Timer -= extra; m.WaterCheck -= extra; }
	}
	// called: going to shelter or standing in it. True while busy (so grazing, foraging and wandering wait)
	bool ShelterMove(Mob m, float dt)
	{
		if (!m.Sheltering || m.Mate != null) return false;   // (one going to its mate still does)
		if (m.Baby > 0)
		{   // the young follow their mothers in: the nearest grown one of its kind that's sheltering
			var mum = mobList.Where(o => o != m && o.Type == m.Type && o.Baby <= 0 && o.Dead == 0 && o.Sheltering && D2(o, m) < 16 * 16).OrderBy(o => D2(o, m)).FirstOrDefault();
			if (mum != null)
			{
				if (D2(mum, m) > 1.5f * 1.5f && !MobSheltered(m)) WalkToward(m, mum.X, mum.Z, dt); else ShelterStand(m, dt);
				return true;
			}
		}
		if (MobSheltered(m)) { m.ShelterGoal = null; ShelterStand(m, dt); return true; }
		if (m.ShelterGoal is { } g)
		{
			float gd2 = (g.X - m.X) * (g.X - m.X) + (g.Z - m.Z) * (g.Z - m.Z);
			if ((m.ShelterGoalT -= dt) <= 0 || gd2 < 0.25f || !MobShelteredAt(g.X, g.Y, g.Z, m.Height)) { m.ShelterBad = g; m.ShelterGoal = null; }   // (can't get there, or its roof went)
			else WalkToward(m, g.X, g.Z, dt);
		}
		if (m.ShelterGoal == null) m.ShelterT += dt;
		if ((m.ShelterGoal != null || m.ShelterT < MW.giveUp) && (m.ShelterLook -= dt) <= 0)
		{   // looking (8 tries a second): a spot within shelterRange where it could stand sheltered, nearer than the one it has
			m.ShelterLook = 1 / 8f;
			float a = (float)rnd.NextDouble() * MathF.Tau, rr = 1 + (float)rnd.NextDouble() * (MW.shelterRange - 1);
			float x = m.X + MathF.Cos(a) * rr, z = m.Z + MathF.Sin(a) * rr;
			if (StandSpot(x, m.Y, z) is { } y)
			{
				var c = new Vector3(MathF.Floor(x) + 0.5f, y, MathF.Floor(z) + 0.5f);
				float cd2 = (c.X - m.X) * (c.X - m.X) + (c.Z - m.Z) * (c.Z - m.Z);
				bool bad = m.ShelterBad is { } b && (b - c).LengthSquared() < 2;
				if (!bad && MobShelteredAt(c.X, c.Y, c.Z, m.Height) && (m.ShelterGoal is not { } old || cd2 < (old.X - m.X) * (old.X - m.X) + (old.Z - m.Z) * (old.Z - m.Z)))
				{ m.ShelterGoal = c; m.ShelterGoalT = 20; m.ShelterT = 0; }
			}
		}
		if (m.ShelterGoal == null) ShelterStand(m, dt);   // (still looking, or given up: it waits where it is)
		return true;
	}
	// standing: turning now and then
	void ShelterStand(Mob m, float dt)
	{
		m.Walking = false;
		if ((m.ShelterTurn -= dt) <= 0) { m.ShelterTurn = 2 + (float)rnd.NextDouble() * 4; m.TurnTo = m.Yaw + ((float)rnd.NextDouble() - 0.5f) * MathF.PI; }
		if (m.TurnTo is { } tt) m.Yaw += Turn(m.Yaw, tt) * Math.Min(1, dt * 3);
	}
	// the same for one with no thinking of its own (Dan the chocolate man)
	bool ShelterThink(Mob m, float dt) { ShelterUpdate(m, dt); return ShelterMove(m, dt); }
}
