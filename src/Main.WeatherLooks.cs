using System;
using System.Collections.Generic;
using Godot;

namespace Cubeland;

// (Beta 0.1.6.2) How the weather looks and sounds where you are (section 8 of the two editions' rules). Everything drawn eases
// over about 3 s toward the weather at your own spot, so nothing steps at a cell edge or a minute:
// - today's clouds cover 0.42 of the sky on a clear day (and in fog and sandstorms), 0.42 + 0.38 R in cloudy weather, 0.8 + 0.2 R
//   in rain, snow, thunder and blizzards (R 0-1), greyer in rain and snow and darker in thunder; the sky greys by
//   grey x (cover - 0.42) / 0.58; the sun, moon and stars fade from cover 0.8 to gone at 1;
// - thunder dims the daylight on the blocks by up to dim (looks only: night mobs and burning never see it);
// - the view closes in fog (96 - 72 R blocks), sandstorms (40 - 24 R, orange) and blizzards (to 48), opening again indoors;
// - rain streaks, snowflakes and sand grains by R; lightning within lightRange blocks: a bolt and two flashes, thunder after
//   distance / 340 s; the sounds muffled indoors.
// The setting: Full; Simple (a third of the drops and flakes, no splashes, a flash without the bolt); Off (a clear sky, no
// weather drawn or heard; the weather still happens).
public partial class Main
{
	WeatherLook look;
	float lkRain, lkSnow, lkSand, lkCover = 0.42f, lkShade = 1, lkDim, lkClose, lkWind; Vector3 lkFog = new(0.78f, 0.8f, 0.83f);
	float viewShown = -1, flashT = 99, flashK, weatherSecs, testBoltIn;
	long boltMinute = long.MinValue;
	readonly List<(double at, float x, float z, float dist, int seed)> boltsDue = new();
	readonly List<(float at, float dist)> thunderDue = new();
	CloudsLook clouds3d;   // (Beta 0.1.6.3: Earthlike's 3D clouds)
	string WeatherSetting => settings?.Weather is "simple" or "off" ? settings.Weather : "full";

	void WeatherLooks(float dt)
	{
		var w = world.Weather; bool off = WeatherSetting == "off";
		if (look == null) { look = new WeatherLook(); AddChild(look); if (TestRun) GD.Print($"WEATHERSETTING {WeatherSetting}"); }
		look.World = world; look.Simple = WeatherSetting == "simple";
		weatherSecs += dt;
		var r = Here; float s = r.R / 1024f;
		// (Beta 0.1.6.3) Earthlike worlds with Weather Full: the 3D clouds instead of today's flat ones
		bool want3d = !off && WeatherSetting == "full" && world.Lazy && world.Plan != null;
		if (want3d && (clouds3d == null || clouds3d.Weather != w)) { clouds3d?.QueueFree(); clouds3d = new CloudsLook(w, world.Plan); AddChild(clouds3d); }
		if (clouds3d != null) clouds3d.Visible = want3d;
		sky.FlatClouds = !want3d;
		// what it should look like here now
		float tRain = 0, tSnow = 0, tSand = 0, tCover = 0.42f, tShade = 1, tDim = 0, tClose = 0, tWind = 0, view = RenderBlocks; var tFog = lkFog;
		if (!off) switch (r.Kind)
		{
			case Weather.Cloudy: tCover = 0.42f + 0.38f * s; tShade = 1 - 0.15f * s; break;
			case Weather.Rain: tRain = Math.Max(0.05f, s); tCover = 0.8f + 0.2f * s; tShade = 0.72f; tWind = 0.1f * s; break;
			case Weather.Thunder: tRain = Math.Max(0.05f, s); tCover = 0.8f + 0.2f * s; tShade = 0.48f; tDim = (float)WN.dim * s; tWind = 0.3f; break;
			case Weather.Snow: tSnow = Math.Max(0.05f, s); tCover = 0.8f + 0.2f * s; tShade = 0.82f; tWind = 0.25f * s; break;
			case Weather.Blizzard:
				tSnow = Math.Max(0.05f, s); tCover = 0.8f + 0.2f * s; tShade = 0.7f; tWind = 0.6f + 0.4f * s;
				view = RenderBlocks + (WN.view.blizzard - RenderBlocks) * s; tFog = new Vector3(0.88f, 0.9f, 0.94f); break;
			case Weather.Fog: view = WN.view.fog[0] - (float)Weather.FDiv((long)(WN.view.fog[0] - WN.view.fog[1]) * r.R, 1024); tFog = new Vector3(0.78f, 0.8f, 0.83f); break;
			case Weather.Sand:
				tSand = Math.Max(0.05f, s); tWind = 0.6f + 0.4f * s; tFog = new Vector3(0.85f, 0.62f, 0.38f);
				view = WN.view.sand[0] - (float)Weather.FDiv((long)(WN.view.sand[0] - WN.view.sand[1]) * r.R, 1024); break;
		}
		if (want3d)
		{   // (Beta 0.1.6.3) inside a cloud the view closes in; Earthlike's valley fog only while you're below its top
			var eye = cam.GlobalPosition; long S = (long)Math.Floor(sky.Clock); var (qx, qz) = CloudsLook.ColumnAt(eye.X, eye.Z, S);
			var c = clouds3d.Here.Column(qx, qz, S); float ey = eye.Y - world.Plan.Room;
			if (r.Kind == Weather.Fog) view = RenderBlocks + (view - RenderBlocks) * Math.Clamp((c.LT - ey) / 4f, 0, 1);
			if (c.Yt != -1 && ey >= c.Yb && ey < c.Yt || r.Kind != Weather.Fog && c.Lyt != -1 && ey >= c.Lyb && ey < c.Lyt)
			{ view = Math.Min(view, Nums.N.CLOUDS.inside); tFog = new Vector3(0.8f, 0.82f, 0.85f); }
		}
		view = Math.Min(view, RenderBlocks);
		view += (RenderBlocks - view) * indoors;   // (indoors: the normal view again)
		tClose = 1 - view / RenderBlocks;
		// eased over about 3 s (and straight to clear when the setting is Off)
		float e = off ? 1 : 1 - MathF.Exp(-dt);
		lkRain += (tRain - lkRain) * e; lkSnow += (tSnow - lkSnow) * e; lkSand += (tSand - lkSand) * e; lkCover += (tCover - lkCover) * e;
		lkShade += (tShade - lkShade) * e; lkDim += (tDim - lkDim) * e; lkClose += (tClose - lkClose) * e; lkWind += (tWind - lkWind) * e;
		lkFog = lkFog.Lerp(tFog, e);
		// the falling and blowing
		look.Rain = lkRain; look.Snow = lkSnow; look.Sand = lkSand; look.Blizzard = r.Kind == Weather.Blizzard; look.Wind = player.Wind;
		if (off) look.Clear(); else look.Tick(dt, cam.GlobalPosition);
		// the clouds and the sky
		// (fog, sand and blizzards also hide the clouds, sun, moon and stars as much as they close the view)
		if (want3d) clouds3d.Tick(sky.Clock, cam.GlobalPosition, sky.CloudTint, 0.88f * (1 - lkClose));
		sky.CloudCover = lkCover; sky.CloudShade = lkShade; sky.CloudFade = lkClose; sky.Hide = Math.Max(Math.Clamp((lkCover - 0.8f) / 0.2f, 0, 1), lkClose);
		float grey = (float)WN.grey * Math.Max(0, (lkCover - 0.42f) / 0.58f), day = sky.LookDay;
		var now = sky.Now.Lerp(new Color(0.52f, 0.54f, 0.57f) * day, grey);
		float light = Math.Max(0.06f, day);
		now = now.Lerp(new Color(lkFog.X * light, lkFog.Y * light, lkFog.Z * light), lkClose);   // (fog: the sky goes the fog's colour)
		// lightning: each minute, the bolts within lightRange; each strikes at its second, the thunder after distance / 340 s
		LightningTick(w, dt, off);
		float fl = Flash() * flashK;
		sky.Now = new Color(Math.Min(1, now.R + fl * 0.5f), Math.Min(1, now.G + fl * 0.5f), Math.Min(1, now.B + fl * 0.55f));
		sky.DayTint = sky.DayTint * (1 - lkDim) + Vector3.One * (fl * 0.7f);
		RenderingServer.GlobalShaderParameterSet("day_tint", sky.DayTint);
		RenderingServer.GlobalShaderParameterSet("fog_edge", view < RenderBlocks - 0.5f || lkClose > 0.002f ? RenderBlocks * (1 - lkClose) : RenderBlocks);
		// the sounds
		Sound.I?.WeatherSound(off ? 0 : Math.Min(1, lkRain * 1.2f), off ? 0 : lkWind, indoors);
		for (int i = thunderDue.Count - 1; i >= 0; i--) if (thunderDue[i].at <= weatherSecs) { if (!off) Sound.I?.Thunder(thunderDue[i].dist); thunderDue.RemoveAt(i); }
	}
	// the flash of the last bolt: twice, then gone (0-1)
	float Flash()
	{
		float t = flashT;
		return t < 0.07f ? 1 : t < 0.13f ? 0.15f : t < 0.2f ? 0.75f : Math.Max(0, 0.75f - (t - 0.2f) * 4);
	}
	void LightningTick(Weather w, float dt, bool off)
	{
		flashT += dt;
		long M = Weather.Minute(sky.Clock); var p = player.Pos; float range = WN.lightRange;
		if (M != boltMinute)
		{
			boltMinute = M; boltsDue.Clear();
			foreach (var (lx, lz) in w.LatticeCells(M))
				foreach (var (x, z, sec) in w.BoltsIn(M, lx, lz))
				{
					float d = MathF.Sqrt((x + 0.5f - p.X) * (x + 0.5f - p.X) + (z + 0.5f - p.Z) * (z + 0.5f - p.Z));
					if (d <= range) boltsDue.Add((60.0 * M + sec, x + 0.5f, z + 0.5f, d, unchecked((int)(M * 7919 + x * 31 + z))));
				}
		}
		if (w.ForceKind == Weather.Thunder && (testBoltIn -= dt) <= 0)
		{   // (test: with the weather forced to thunder, a bolt every 6 s somewhere near you)
			testBoltIn = 6; float a = (float)GD.Randf() * MathF.Tau, d = 25 + GD.Randf() * 50;
			if (HasArg("--boltshot")) { testBoltIn = 0.25f; var fw = -cam.GlobalBasis.Z; a = MathF.Atan2(fw.Z, fw.X); d = 40; }   // (pictures: one always showing, 40 ahead)
			boltsDue.Add((sky.Clock, p.X + MathF.Cos(a) * d, p.Z + MathF.Sin(a) * d, d, (int)GD.Randi()));
		}
		for (int i = boltsDue.Count - 1; i >= 0; i--)
		{
			var b = boltsDue[i]; if (b.at > sky.Clock) continue;
			boltsDue.RemoveAt(i);
			if (b.at < sky.Clock - 1.5 || off) continue;   // (one already gone by)
			// re-measured now (you may have moved), the flash fainter far off
			float d = MathF.Sqrt((b.x - p.X) * (b.x - p.X) + (b.z - p.Z) * (b.z - p.Z));
			float topY = Sky.CloudY0;
			if (clouds3d != null && clouds3d.Visible)
			{   // (Beta 0.1.6.3) Earthlike: from the main layer's base over the bolt
				long S = (long)Math.Floor(sky.Clock); var (qx, qz) = CloudsLook.ColumnAt(b.x, b.z, S);
				topY = world.Plan.Room + clouds3d.Here.Column(qx, qz, S).B;
			}
			look.Strike(b.x, b.z, topY, b.seed);
			flashT = 0; flashK = Math.Clamp(1 - d / (range * 1.4f), 0.3f, 1) * (1 - 0.6f * indoors);
			thunderDue.Add((weatherSecs + d / 340, d));
		}
	}
}
