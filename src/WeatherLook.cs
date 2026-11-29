using System;
using System.Collections.Generic;
using Godot;

namespace Cubeland;

// (Beta 0.1.6.2) The weather drawn around you: rain streaks, snowflakes, blowing sand, splashes and lightning bolts. Looks only
// (the weather itself is Weather.cs; Main.Weather.cs sets the amounts, eased, so nothing steps at a cell edge or a minute). Rain
// and snow fall in a 40-block ring around you and stop at each column's rain stop (never below a roof); sand blows low over the
// ground. Simple (the setting) draws a third of the drops and flakes, no splashes and no bolts.
public partial class WeatherLook : Node3D
{
	public const int MaxRain = 3000, MaxSnow = 2000, MaxSand = 900, MaxSplash = 300, MaxBolt = 96;
	const float Ring = 40, SandRing = 24, RainFall = 20;
	public World World;
	public float Rain, Snow, Sand;          // how much of each is falling or blowing here (0-1, eased)
	public bool Blizzard, Simple;
	public Vector2 Wind = new(1, 0);         // the way the wind blows (unit, flat; zero: still)
	readonly Random rnd = new();
	struct Drop { public Vector3 P; public float Phase, Speed; public bool Live; }
	readonly Drop[] rain = new Drop[MaxRain], snow = new Drop[MaxSnow], sand = new Drop[MaxSand];
	readonly (Vector3 p, float t)[] splash = new (Vector3, float)[MaxSplash]; int splashNext;
	readonly List<(List<Vector3> pts, float t, bool drawn)> bolts = new();
	MultiMesh rainMM, snowMM, sandMM, splashMM, boltMM;

	MultiMesh Layer(int max, Color c)
	{
		var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = new QuadMesh { Size = Vector2.One }, InstanceCount = max, VisibleInstanceCount = 0 };
		var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://src/weather.gdshader"), RenderPriority = 3 };   // (after the clouds, 2: the weather is always nearer than they are)
		mat.SetShaderParameter("color", c);
		var mi = new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			CustomAabb = new Aabb(new Vector3(-1e5f, -1e5f, -1e5f), new Vector3(2e5f, 2e5f, 2e5f)) };
		AddChild(mi);
		return mm;
	}
	public override void _Ready()
	{
		rainMM = Layer(MaxRain, new Color(0.72f, 0.8f, 0.95f, 0.45f));
		snowMM = Layer(MaxSnow, new Color(1, 1, 1, 0.9f));
		sandMM = Layer(MaxSand, new Color(0.86f, 0.66f, 0.42f, 0.75f));
		splashMM = Layer(MaxSplash, new Color(0.8f, 0.86f, 1, 0.5f));
		boltMM = Layer(MaxBolt, new Color(0.96f, 0.97f, 1, 1));
	}
	float R() => (float)rnd.NextDouble();
	int StopAt(float x, float z) => World.RainStop((int)MathF.Floor(x), (int)MathF.Floor(z));
	static Transform3D Streak(Vector3 p, Vector3 along, float width) => new(new Basis(new Vector3(width, 0, 0), along, new Vector3(0, 0, 1)), p);

	// a new drop or flake somewhere in the ring, high (or anywhere up and down when the weather has just come); none under a roof
	void Spawn(ref Drop d, Vector3 cam, float ring, bool fresh)
	{
		float a = R() * MathF.Tau, r = ring * MathF.Sqrt(R());
		float x = cam.X + MathF.Cos(a) * r, z = cam.Z + MathF.Sin(a) * r, y = fresh ? cam.Y - 10 + R() * 40 : cam.Y + 10 + R() * 20;
		d.Live = y > StopAt(x, z) + 1; d.P = new Vector3(x, y, z); d.Phase = R() * MathF.Tau; d.Speed = 0.8f + 0.4f * R();
	}
	public void Tick(float dt, Vector3 cam)
	{
		if (World == null) return;
		float k = Simple ? 1 / 3f : 1;
		// rain: falls 20 blocks a second, slanted by the wind; splashes where it lands
		int nr = (int)(MaxRain * Math.Clamp(Rain, 0, 1) * k), shown = 0;
		var rv = new Vector3(Wind.X * 3, -RainFall, Wind.Y * 3);
		for (int i = 0; i < nr; i++)
		{
			ref var d = ref rain[i];
			if (!d.Live) { Spawn(ref d, cam, Ring, d.Speed == 0); if (!d.Live) continue; }
			d.P += rv * d.Speed * dt;
			float dx = d.P.X - cam.X, dz = d.P.Z - cam.Z; int stop = StopAt(d.P.X, d.P.Z);
			if (d.P.Y <= stop + 1 || d.P.Y < cam.Y - 24 || dx * dx + dz * dz > (Ring + 4) * (Ring + 4))
			{
				if (d.P.Y <= stop + 1 && !Simple && R() < 0.3f && dx * dx + dz * dz < 24 * 24) { splash[splashNext] = (new Vector3(d.P.X, stop + 1.03f, d.P.Z), 0.2f); splashNext = (splashNext + 1) % MaxSplash; }
				Spawn(ref d, cam, Ring, false); if (!d.Live) continue;
			}
			if ((d.P - cam).LengthSquared() < 1) continue;   // (none right at your eyes)
			rainMM.SetInstanceTransform(shown, Streak(d.P, rv.Normalized() * 0.9f, 0.035f)); rainMM.SetInstanceColor(shown, Colors.White); shown++;
		}
		rainMM.VisibleInstanceCount = shown;
		for (int i = nr; i < MaxRain; i++) { rain[i].Live = false; rain[i].Speed = 0; }
		// snow: 2-3 blocks a second, swaying; a blizzard drives it sideways
		int ns = (int)(MaxSnow * Math.Clamp(Snow, 0, 1) * k); shown = 0;
		float side = Blizzard ? 9 : 0.8f, down = Blizzard ? 3.5f : 2.5f, ring = Blizzard ? 20 : Ring;   // (a blizzard: thick, close round you)
		for (int i = 0; i < ns; i++)
		{
			ref var d = ref snow[i];
			if (!d.Live)
			{
				Spawn(ref d, cam, ring, d.Speed == 0); if (!d.Live) continue;
				if (Blizzard) { d.P.Y = cam.Y - 6 + R() * 18; if (d.P.Y <= StopAt(d.P.X, d.P.Z) + 1) { d.Live = false; continue; } }
			}
			d.Phase += dt * 1.7f;
			d.P += new Vector3(Wind.X * side + MathF.Sin(d.Phase) * 0.6f, -down * d.Speed, Wind.Y * side + MathF.Cos(d.Phase * 0.8f) * 0.6f) * dt;
			float dx = d.P.X - cam.X, dz = d.P.Z - cam.Z;
			bool outside = dx * dx + dz * dz > (ring + 4) * (ring + 4);
			if (d.P.Y <= StopAt(d.P.X, d.P.Z) + 1 || d.P.Y < cam.Y - 24 || outside)
			{
				Spawn(ref d, cam, ring, false); if (!d.Live) continue;
				d.P.Y = Blizzard ? cam.Y - 6 + R() * 18 : cam.Y + 4 + R() * 16;   // (snow falls slowly: new flakes start not far above you)
				if (d.P.Y <= StopAt(d.P.X, d.P.Z) + 1) { d.Live = false; continue; }
			}
			if ((d.P - cam).LengthSquared() < 6.25f) continue;   // (none right at your eyes)
			snowMM.SetInstanceTransform(shown, Streak(d.P, new Vector3(0, 0.1f, 0), 0.1f)); snowMM.SetInstanceColor(shown, Colors.White); shown++;
		}
		snowMM.VisibleInstanceCount = shown;
		for (int i = ns; i < MaxSnow; i++) { snow[i].Live = false; snow[i].Speed = 0; }
		// sand: low blowing grains, near the ground, with the wind
		int nsand = (int)(MaxSand * Math.Clamp(Sand, 0, 1) * (Simple ? 1 / 3f : 1)); shown = 0;
		var wind3 = new Vector3(Wind.X, 0, Wind.Y); if (wind3.LengthSquared() < 1e-6f) wind3 = new Vector3(1, 0, 0);
		for (int i = 0; i < nsand; i++)
		{
			ref var d = ref sand[i];
			float dx = d.P.X - cam.X, dz = d.P.Z - cam.Z;
			if (!d.Live || dx * dx + dz * dz > (SandRing + 2) * (SandRing + 2))
			{   // (a new grain: anywhere at first, then on the side the wind comes from)
				float a = R() * MathF.Tau, r = SandRing * MathF.Sqrt(R());
				float x = cam.X + MathF.Cos(a) * r, z = cam.Z + MathF.Sin(a) * r;
				if (d.Live) { x = cam.X - wind3.X * SandRing * 0.95f + wind3.Z * (R() - 0.5f) * 2 * SandRing; z = cam.Z - wind3.Z * SandRing * 0.95f - wind3.X * (R() - 0.5f) * 2 * SandRing; }
				d.P = new Vector3(x, StopAt(x, z) + 1 + R() * R() * 3, z); d.Speed = 7 + R() * 5; d.Phase = R() * MathF.Tau; d.Live = MathF.Abs(d.P.Y - cam.Y) < 16;
				if (!d.Live) continue;
			}
			d.Phase += dt * 3;
			d.P += (wind3 * d.Speed + new Vector3(0, MathF.Sin(d.Phase) * 0.6f, 0)) * dt;
			float floor = StopAt(d.P.X, d.P.Z) + 1.05f; if (d.P.Y < floor) d.P.Y = floor;
			if ((d.P - cam).LengthSquared() < 2.25f) continue;   // (none right at your eyes)
			sandMM.SetInstanceTransform(shown, Streak(d.P, wind3 * 0.18f, 0.035f)); sandMM.SetInstanceColor(shown, Colors.White); shown++;
		}
		sandMM.VisibleInstanceCount = shown;
		for (int i = nsand; i < MaxSand; i++) sand[i].Live = false;
		// splashes: a moment each, flattening out
		shown = 0;
		for (int i = 0; i < MaxSplash; i++)
		{
			if (splash[i].t <= 0) continue;
			splash[i].t -= dt; if (splash[i].t <= 0) continue;
			float u = splash[i].t / 0.2f;
			splashMM.SetInstanceTransform(shown, Streak(splash[i].p, new Vector3(0, 0.1f * u, 0), 0.16f * (1.4f - u))); splashMM.SetInstanceColor(shown, new Color(1, 1, 1, u)); shown++;
		}
		splashMM.VisibleInstanceCount = shown;
		// bolts: a jagged line for 0.3 s
		shown = 0;
		for (int b = bolts.Count - 1; b >= 0; b--)
		{
			var (pts, t, drawn) = bolts[b]; t -= dt;
			if (t <= 0) { bolts.RemoveAt(b); continue; }
			bolts[b] = (pts, t, drawn);
			if (!drawn) continue;
			for (int j = 0; j + 1 < pts.Count && shown < MaxBolt; j++)
			{
				if (j == 12) continue;   // (points 0-12 are the bolt, then its fork: nothing joins the two)
				var a = pts[j]; var c = pts[j + 1];
				boltMM.SetInstanceTransform(shown, Streak((a + c) / 2, c - a, j < 12 ? 0.45f : 0.25f)); boltMM.SetInstanceColor(shown, new Color(1, 1, 1, Math.Min(1, t / 0.1f))); shown++;
			}
		}
		boltMM.VisibleInstanceCount = shown;
	}
	// a bolt from the clouds down to the top of column (x, z): its jagged path (and a branch). Simple: the flash only
	public void Strike(float x, float z, float topY, int seed)
	{
		var r = new Random(seed); float F() => (float)r.NextDouble() - 0.5f;
		float bottom = StopAt(x, z) + 1, y0 = Math.Max(topY, bottom + 40);
		var pts = new List<Vector3>(); var p = new Vector3(x + F() * 6, y0, z + F() * 6);
		for (int j = 0; j <= 12; j++)
		{
			float u = j / 12f; var q = new Vector3(x, y0 + (bottom - y0) * u, z);
			pts.Add(j == 12 ? new Vector3(x, bottom, z) : new Vector3(q.X + F() * 5 * (1 - u) + (p.X - x) * (1 - u), q.Y, q.Z + F() * 5 * (1 - u) + (p.Z - z) * (1 - u)));
		}
		var branch = new List<Vector3> { pts[4] };   // (a short fork from a third of the way down)
		for (int j = 1; j <= 4; j++) branch.Add(branch[^1] + new Vector3(F() * 6, -(y0 - bottom) / 14, F() * 6));
		pts.AddRange(branch);
		bolts.Add((pts, 0.3f, !Simple));
	}
	public void Clear()
	{
		Rain = Snow = Sand = 0; bolts.Clear();
		for (int i = 0; i < MaxSplash; i++) splash[i].t = 0;
		foreach (var mm in new[] { rainMM, snowMM, sandMM, splashMM, boltMM }) if (mm != null) mm.VisibleInstanceCount = 0;
	}
}
