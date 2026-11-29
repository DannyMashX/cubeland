using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;

namespace Cubeland;

// (testing, Beta 0.1.6.3) sky events in play:
//  --facesky=sun|moon|meteor|pole turns you to face it every frame (for pictures); --holdclock keeps the clock at --clock= (so an
//    eclipse or a meteor holds still for its picture).
//  --eclipsetest (Rolling hills seed 777, --clock= 40 s before a daytime totality): gameplay daylight is 0 for exactly the 61 s of
//    totality and untouched by the partial phases; a zombie can spawn in the open during it and burns after; a chicken stands still
//    through it and walks again after.
//  --bloodtest (Rolling hills seed 12, --clock= early in its blood moon night): the hostile dark spawners' limits doubled and an
//    extra spawn try halfway through each 3 s; the night before, neither.
public partial class Main
{
	double? heldClock; int skyTestOn = -1;   // (-1: not looked yet)
	public int BloodTries;                   // (the blood moon night's extra spawn tries so far)
	void FaceSkyTest()
	{
		var args = OS.GetCmdlineUserArgs();
		if (skyTestOn < 0) skyTestOn = args.Any(a => a.StartsWith("--facesky=")) || args.Contains("--holdclock") || args.Contains("--eclipsetest") || args.Contains("--bloodtest") ? 1 : 0;
		if (skyTestOn == 0) return;
		if (args.Contains("--eclipsetest")) EclipseTestTick();
		if (args.Contains("--bloodtest")) BloodTestTick();
		if (args.Contains("--holdclock") && args.FirstOrDefault(a => a.StartsWith("--clock=")) is { } ca)
		{ heldClock ??= double.Parse(ca[8..], CultureInfo.InvariantCulture); sky.Clock = heldClock.Value; }
		if (args.FirstOrDefault(a => a.StartsWith("--facesky=")) is not { } fa) return;
		Vector3 d;
		switch (fa[10..])
		{
			case "sun": d = sky.SunDirNow; break;
			case "moon": d = sky.MoonDirNow; break;
			case "meteor":
			{   // the middle of this second's meteor (or the next one's)
				long s = (long)Math.Floor(sky.Clock); int k = 0;
				while (!Sky.MeteorIn(s, sky.Seed) && k++ < 30) s++;
				double az = Sky.H10(sky.Seed, s, 0, 7325) * 2 * Math.PI / 1024, el = (25 + Sky.H10(sky.Seed, s, 1, 7325) * 50.0 / 1024 - 6) * Math.PI / 180;
				d = new Vector3((float)(Math.Cos(el) * Math.Cos(az)), (float)Math.Sin(el), (float)(Math.Cos(el) * Math.Sin(az)));
				break;
			}
			default: d = new Vector3(0, 0.36f, sky.PlaceSouth ? 1 : -1).Normalized(); break;   // (pole: low in the sky toward the nearer pole)
		}
		if (d.LengthSquared() < 1e-6f) return;
		player.Yaw = MathF.Atan2(-d.X, -d.Z); player.Pitch = Math.Clamp(MathF.Atan2(d.Y, new Vector2(d.X, d.Z).Length()), -1.55f, 1.55f);
	}

	int skyStage, skyPass, skyFail; long etC; Mob etChick; Vector3? etChickAt; bool etBadPartial, etChickWalked, etChickMoved, etChickAfter;
	readonly HashSet<long> etDay0 = new(); readonly HashSet<int> etKnown = new(), etOpen = new(), etBurnt = new();
	void SkyCheck(string what, bool ok) { GD.Print((ok ? "PASS " : "FAIL ") + what); if (ok) skyPass++; else skyFail++; }
	void SkyTestEnd(string name) { GD.Print($"{name}: {skyPass} passed, {skyFail} failed"); Engine.TimeScale = 1; SetProcess(false); GetTree().Quit(); }

	void EclipseTestTick()
	{
		if (menuOpen || shotTimer < 0.5f || skyStage < 0) return;
		long s = (long)Math.Floor(sky.Clock);
		if (skyStage == 0)
		{
			skyStage = 1; Engine.TimeScale = 2;
			var e = Sky.EventsAt(sky.Clock, sky.Seed); etC = e.SolarMid;
			GD.Print($"ECLIPSETEST seed={sky.Seed} C={etC} kind={e.SolarKind} X={e.SolarX} clock={sky.Clock.ToString("F1", CultureInfo.InvariantCulture)} plainDay={sky.PlainDay:F2}");
			var p = player.Pos; float cx = p.X + 4, cz = p.Z + 1;
			etChick = SpawnAnimal("chicken", cx, StandSpot(cx, p.Y + 3, cz) ?? p.Y, cz, 0);
			foreach (var m in mobList) etKnown.Add(m.K);
			return;
		}
		long tau = s - etC;
		if (tau == -31) foreach (var m in mobList.Where(m => m.Type == "zombie").ToArray()) RemoveMob(m);   // (room for new ones: the limit is 5)
		if (sky.SkyDay == 0 && sky.PlainDay > 0.3f) etDay0.Add(s);
		if (Math.Abs(tau) > 30 && Math.Abs(tau) <= 270 && sky.SkyDay != sky.PlainDay) etBadPartial = true;
		foreach (var m in mobList)
		{
			if (etKnown.Add(m.K) && m.Type == "zombie" && Math.Abs(tau) <= 30
				&& world.SkyExposure((int)MathF.Floor(m.X), (int)MathF.Floor(m.Y + 1.5f), (int)MathF.Floor(m.Z), null) > 0.5f) etOpen.Add(m.K);
			if (etOpen.Contains(m.K) && m.Burning) etBurnt.Add(m.K);
		}
		if (etChick is { Dead: 0 } ch)
		{
			if (Math.Abs(tau) <= 30)
			{
				if (ch.Walking) etChickWalked = true;
				var at = new Vector3(ch.X, 0, ch.Z); etChickAt ??= at;
				if ((at - etChickAt.Value).Length() > 0.3f) etChickMoved = true;
			}
			else if (tau > 30 && ch.Walking) etChickAfter = true;
		}
		if (tau < 80) return;
		skyStage = -1;
		var want = Enumerable.Range(-30, 61).Select(k => etC + k).ToHashSet();
		SkyCheck($"gameplay daylight is 0 for exactly the 61 s of totality ({etDay0.Count} s, {(etDay0.Count > 0 ? etDay0.Min() - etC : 0)} .. {(etDay0.Count > 0 ? etDay0.Max() - etC : 0)})", etDay0.SetEquals(want));
		SkyCheck("the partial phases leave gameplay daylight alone", !etBadPartial);
		SkyCheck($"zombies spawned in the open during totality ({etOpen.Count})", etOpen.Count > 0);
		SkyCheck($"and burned once the sun came back ({etBurnt.Count} of {etOpen.Count})", etOpen.Count > 0 && etBurnt.Count == etOpen.Count);
		SkyCheck("the chicken stood still through totality", etChick != null && !etChickWalked && !etChickMoved);
		SkyCheck("and walked again after it", etChickAfter);
		SkyTestEnd("eclipsetest");
	}

	double btStart;
	void BloodTestTick()
	{
		if (menuOpen || shotTimer < 0.5f || skyStage < 0) return;
		int Lim(string type) => SpawnLimit(type, MobTypes[type]);
		if (skyStage == 0)
		{
			skyStage = 1; btStart = sky.Clock; BloodTries = 0;
			GD.Print($"BLOODTEST seed={sky.Seed} clock={sky.Clock.ToString("F1", CultureInfo.InvariantCulture)} day={sky.Day}");
			SkyCheck("a blood moon night where you are", sky.BloodHere);
			SkyCheck($"limits: Zombie {Lim("zombie")}, Skeleton {Lim("skeleton")} (doubled); Dan {Lim("danthechocolateman")}, Gloomling {Lim("gloomling")} (as ever)",
				Lim("zombie") == 10 && Lim("skeleton") == 6 && Lim("danthechocolateman") == MobTypes["danthechocolateman"].Max && Lim("gloomling") == MobTypes["gloomling"].Max);
			return;
		}
		if (skyStage == 1 && sky.Clock - btStart >= 12)
		{
			SkyCheck($"an extra try halfway through each 3 s ({BloodTries} in 12 s)", BloodTries >= 3 && BloodTries <= 5);
			skyStage = 2; sky.Clock -= 2 * Sky.DayLength; btStart = sky.Clock; BloodTries = 0;   // (the same time two nights before)
			return;
		}
		if (skyStage == 2 && sky.Clock - btStart >= 0.5 && sky.Clock - btStart < 1)
		{
			SkyCheck($"two nights before (day {sky.Day}): no blood moon night", !sky.BloodHere);
			SkyCheck($"limits back: Zombie {Lim("zombie")}, Skeleton {Lim("skeleton")}", Lim("zombie") == MobTypes["zombie"].Max && Lim("skeleton") == MobTypes["skeleton"].Max);
			skyStage = 3;
		}
		if (skyStage == 3 && sky.Clock - btStart >= 12)
		{
			SkyCheck($"no extra tries ({BloodTries} in 12 s)", BloodTries == 0);
			skyStage = -1; SkyTestEnd("bloodtest");
		}
	}
}
