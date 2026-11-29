using System;
using System.Collections.Generic;
using Godot;

namespace Cubeland;

// (Beta 0.1.6.3) How the sky events look: meteor streaks on shower nights, and Earthlike auroras. (The eclipses are drawn on the
// sun and the moon themselves: sun.gdshader, moon.gdshader.) Looks only; the rules are in Sky.Events.cs.
public partial class Sky
{
	// the place, for the auroras (set with the place: Main.SetSkyPlace) and the weather there (Main.Weather.cs)
	public bool PlaceEarth; public double PlaceLat; public bool ClearHere;
	MeshInstance3D meteor, aurora; ImmediateMesh meteorMesh; ShaderMaterial meteorMat, auroraMat;
	public float AuroraNow, MeteorNow;   // (how strongly each shows right now, 0-1: for tests and pictures)

	void SetupEventLooks()
	{
		meteorMesh = new ImmediateMesh();
		meteorMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://src/streak.gdshader"), RenderPriority = -1 };
		meteor = new MeshInstance3D { Mesh = meteorMesh, MaterialOverride = meteorMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, ExtraCullMargin = 2000, Visible = false };
		AddChild(meteor);
		auroraMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://src/aurora.gdshader"), RenderPriority = 0 };
		aurora = new MeshInstance3D { Mesh = AuroraMesh(), MaterialOverride = auroraMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, ExtraCullMargin = 2000, Visible = false };
		AddChild(aurora);
	}
	// curtains low in the sky toward -z (turned to the nearer pole when drawn): 8 ribbons over 60 degrees either side, from 8 to 40
	// degrees up, each a wavy strip; green at the bottom fading into violet at the top (the colours and the sway are the shader's)
	static ArrayMesh AuroraMesh()
	{
		var pos = new List<Vector3>(); var uv = new List<Vector2>(); var r = SkyRng(9191);
		const float dist = SkyDist - 60; const int ribbons = 8, steps = 24;
		for (int k = 0; k < ribbons; k++)
		{
			double a0 = -60 + 120.0 * k / ribbons + r() * 6, span = 14 + r() * 10, lo = 8 + r() * 4, hi = 30 + r() * 10, phase = r() * 6.28;
			for (int s = 0; s < steps; s++)
			{
				Vector3 P(double t, double el) { double az = (a0 + span * t + 1.2 * Math.Sin(phase + 7 * t)) * Math.PI / 180, e = el * Math.PI / 180;   // (a gentle wave that never folds back)
					return new Vector3((float)(Math.Sin(az) * Math.Cos(e)), (float)Math.Sin(e), (float)(-Math.Cos(az) * Math.Cos(e))) * dist; }
				double t0 = (double)s / steps, t1 = (double)(s + 1) / steps;
				Vector3 a = P(t0, lo), b = P(t1, lo), c = P(t1, hi), d = P(t0, hi);
				pos.AddRange(new[] { a, b, c, a, c, d });
				float u0 = (float)(k + t0), u1 = (float)(k + t1);   // (u: along the curtains, for the sway and the ends' fade; v: 0 bottom, 1 top)
				uv.AddRange(new[] { new Vector2(u0, 0), new Vector2(u1, 0), new Vector2(u1, 1), new Vector2(u0, 0), new Vector2(u1, 1), new Vector2(u0, 1) });
			}
		}
		var arr = new Godot.Collections.Array(); arr.Resize((int)Mesh.ArrayType.Max);
		arr[(int)Mesh.ArrayType.Vertex] = pos.ToArray(); arr[(int)Mesh.ArrayType.TexUV] = uv.ToArray();
		var m = new ArrayMesh(); m.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arr); return m;
	}

	void TickEventLooks(Vector3 c, float day, float seen)
	{
		long d = DayOf(Clock); double t = Clock - DayLength * d, D = DayLight(d, PlaceK, PlaceSouth);
		bool night = t >= D; float dark = 1 - Smooth(0.05f, 0.3f, day);
		// meteors: on a shower night, a streak in some seconds
		long s = (long)Math.Floor(Clock); double f = Clock - s, life = EN.meteorLife;
		MeteorNow = night && ShowerOn(d, Seed) && MeteorIn(s, Seed) && f < life ? dark * seen : 0;
		meteor.Visible = MeteorNow > 0;
		if (meteor.Visible) DrawMeteor(c, s, (float)(f / life));
		// auroras: Earthlike, near the poles, on clear winter nights (3 in 4)
		AuroraNow = PlaceEarth && night && ClearHere && SeasonOf(d, PlaceSouth) == 3 && AuroraPick(d, PlaceSouth, Seed) ? (float)AuroraStrength(PlaceLat) * dark * seen : 0;
		aurora.Visible = AuroraNow > 0;
		if (aurora.Visible)
		{
			aurora.GlobalPosition = c; aurora.GlobalRotation = new Vector3(0, PlaceSouth ? MathF.PI : 0, 0);   // (toward -z in the north half, +z in the south)
			auroraMat.SetShaderParameter("strength", AuroraNow);
		}
	}
	// one meteor: from its start (direction round the sky, height), along its heading on the sky, over its length; p = 0-1 through
	// its streak. The head is white, the tail fades behind it
	void DrawMeteor(Vector3 c, long s, float p)
	{
		double az = H10(Seed, s, 0, 7325) * 2 * Math.PI / 1024, el = (25 + H10(Seed, s, 1, 7325) * 50.0 / 1024) * Math.PI / 180;
		double head = H10(Seed, s, 2, 7325) * 2 * Math.PI / 1024, len = (8 + H10(Seed, s, 3, 7325) * 12.0 / 1024) * Math.PI / 180;
		var d0 = new Vector3((float)(Math.Cos(el) * Math.Cos(az)), (float)Math.Sin(el), (float)(Math.Cos(el) * Math.Sin(az)));
		var down = (Vector3.Down - d0 * d0.Dot(Vector3.Down)).Normalized(); var side = d0.Cross(down);   // (heading 0 straight down, turning toward side)
		var u = down * (float)Math.Cos(head) + side * (float)Math.Sin(head);
		Vector3 At(double phi) => (d0 * (float)Math.Cos(phi) + u * (float)Math.Sin(phi)).Normalized();
		const float dist = SkyDist - 30, width = 3.2f; const int segs = 12;
		double hp = p * len, tp = Math.Max(0, hp - 0.45 * len);
		meteorMesh.ClearSurfaces(); meteorMesh.SurfaceBegin(Mesh.PrimitiveType.Triangles);
		void V(Vector3 v, float alpha) { meteorMesh.SurfaceSetColor(new Color(1, 1, 1, alpha)); meteorMesh.SurfaceAddVertex(v); }
		for (int i = 0; i < segs; i++)
		{   // (the tail: from a third of the head's width and a fifth of its brightness up to the head)
			float fa = 0.2f + 0.8f * i / segs, fb = 0.2f + 0.8f * (i + 1) / segs;
			double a = tp + (hp - tp) * i / segs, b = tp + (hp - tp) * (i + 1) / segs;
			Vector3 pa = At(a) * dist, pb = At(b) * dist, wa = u.Cross(At(a)).Normalized() * width * (0.33f + 0.67f * i / segs), wb = u.Cross(At(b)).Normalized() * width * (0.33f + 0.67f * (i + 1) / segs);
			V(pa - wa, MeteorNow * fa); V(pb - wb, MeteorNow * fb); V(pb + wb, MeteorNow * fb); V(pa - wa, MeteorNow * fa); V(pb + wb, MeteorNow * fb); V(pa + wa, MeteorNow * fa);
		}
		{   // the head: a small bright square
			Vector3 h = At(hp) * dist, s1 = u * 4.5f, s2 = u.Cross(At(hp)).Normalized() * 4.5f;
			V(h - s1 - s2, MeteorNow); V(h + s1 - s2, MeteorNow); V(h + s1 + s2, MeteorNow); V(h - s1 - s2, MeteorNow); V(h + s1 + s2, MeteorNow); V(h - s1 + s2, MeteorNow);
		}
		meteorMesh.SurfaceEnd();
		meteor.GlobalPosition = c; meteor.GlobalRotation = Vector3.Zero;
	}
}
