using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Cubeland;

// (Beta 0.1.6.3) Earthlike's 3D clouds, drawn from the cloud field (Clouds.cs; the same columns as the web version's). Every 2 s,
// at a whole second, the columns within reach are worked out on a worker thread and built into one mesh of their outer faces
// (a side only where the neighbour doesn't cover it); in between, the mesh slides on with the drift. Shaded like today's clouds
// (bright tops, mid sides, grey bases, darker where the cover is thick), tinted by the sky, fading over the last part of the reach.
public partial class CloudsLook : Node3D
{
	static CloudNumbers N => Nums.N.CLOUDS;
	readonly CloudField build;                 // (the worker's own: the field keeps a cache)
	public readonly CloudField Here;           // (the main thread's: the column at your eye, a bolt's base)
	public readonly Weather Weather; readonly int room;
	MeshInstance3D mi; ShaderMaterial mat;
	Task<Built> job; long builtS = long.MinValue, nextS = long.MinValue; double builtX0, builtZ0;
	public int Columns, Faces;                 // (the last build's size, for tests)
	struct Built { public Vector3[] Pos; public Color[] Col; public long S; public double X0, Z0; public int Cols; }

	public CloudsLook(Weather w, EarthPlan plan) { Weather = w; build = new CloudField(w, plan); Here = new CloudField(w, plan); room = plan.Room; }
	public override void _Ready()
	{
		mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://src/clouds3d.gdshader"), RenderPriority = 2 };
		mi = new MeshInstance3D { MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, ExtraCullMargin = 2000 };
		AddChild(mi);
	}
	// the column holding block x, z at second S
	public static (long qx, long qz) ColumnAt(double x, double z, long S)
	{
		var dr = Nums.N.WEATHER.drift;
		return (Weather.FDiv(16L * (long)Math.Floor(x) - dr[0] * S, 128), Weather.FDiv(16L * (long)Math.Floor(z) - dr[1] * S, 128));
	}

	public void Tick(double clock, Vector3 cam, Color tint, float alpha)
	{
		long S = (long)Math.Floor(clock);
		if (job != null && job.IsCompleted)
		{
			var b = job.Result; job = null;
			if (b.Pos.Length > 0)
			{
				var arr = new Godot.Collections.Array(); arr.Resize((int)Mesh.ArrayType.Max);
				arr[(int)Mesh.ArrayType.Vertex] = b.Pos; arr[(int)Mesh.ArrayType.Color] = b.Col;
				var m = new ArrayMesh(); m.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arr); mi.Mesh = m;
			}
			else mi.Mesh = null;
			builtS = b.S; builtX0 = b.X0; builtZ0 = b.Z0; Columns = b.Cols; Faces = b.Pos.Length / 6;
		}
		if (job == null && (S >= nextS || S < builtS))
		{
			nextS = S + 2; long s0 = S; double cx = cam.X, cz = cam.Z;
			job = Task.Run(() => Build(s0, cx, cz));
		}
		var dr = Nums.N.WEATHER.drift;   // (sliding on with the drift since the build)
		if (builtS != long.MinValue) mi.Position = new Vector3((float)(builtX0 + dr[0] * (clock - builtS) / 16.0), room, (float)(builtZ0 + dr[1] * (clock - builtS) / 16.0));
		mat.SetShaderParameter("color", new Color(tint.R, tint.G, tint.B, alpha));
		mat.SetShaderParameter("reach", (float)N.reach); mat.SetShaderParameter("fade", (float)N.fade);
	}

	// the columns round (cx, cz) at second S, as one mesh of outer faces (relative to X0, Z0 and the sea)
	Built Build(long S, double cx, double cz)
	{
		var dr = Nums.N.WEATHER.drift; long dx16 = dr[0] * S, dz16 = dr[1] * S; int R = N.reach;
		var (q0x, q0z) = ColumnAt(cx - R - 8, cz - R - 8, S); var (q1x, q1z) = ColumnAt(cx + R + 8, cz + R + 8, S);
		int nx = (int)(q1x - q0x + 1), nz = (int)(q1z - q0z + 1);
		var spans = new List<(int lo, int hi)>[nx * nz]; var cover = new int[nx * nz]; int cols = 0;
		for (int j = 0; j < nz; j++) for (int i = 0; i < nx; i++)
		{
			long qx = q0x + i, qz = q0z + j;
			double mx = (128 * qx + dx16) / 16.0 + 4, mz = (128 * qz + dz16) / 16.0 + 4;
			if ((mx - cx) * (mx - cx) + (mz - cz) * (mz - cz) > (double)R * R) continue;
			var c = build.Column(qx, qz, S);
			if (c.Yt == -1 && c.Lyt == -1) continue;
			var list = new List<(int, int)>();
			if (c.Yt != -1) list.Add((c.Yb, c.Yt));
			if (c.Lyt != -1) list.Add((c.Lyb, c.Lyt));
			if (list.Count == 2)
			{   // (where both show and touch, drawn as one)
				list.Sort();
				if (list[1].Item1 <= list[0].Item2) list = new List<(int, int)> { (list[0].Item1, Math.Max(list[0].Item2, list[1].Item2)) };
			}
			spans[j * nx + i] = list; cover[j * nx + i] = c.C; cols++;
		}
		double X0 = Math.Floor(cx), Z0 = Math.Floor(cz);
		var pos = new List<Vector3>(); var col = new List<Color>();
		void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float shade) { pos.AddRange(new[] { a, b, c, a, c, d }); var k = new Color(shade, shade, shade); for (int n = 0; n < 6; n++) col.Add(k); }
		List<(int lo, int hi)> At(int i, int j) => i < 0 || j < 0 || i >= nx || j >= nz ? null : spans[j * nx + i];
		IEnumerable<(int, int)> Open(int lo, int hi, List<(int lo, int hi)> nb)
		{   // the parts of lo..hi a neighbour's spans don't cover
			int y = lo;
			if (nb != null) foreach (var s in nb)
			{
				if (s.hi <= y || s.lo >= hi) continue;
				if (s.lo > y) yield return (y, s.lo);
				y = Math.Max(y, s.hi); if (y >= hi) yield break;
			}
			if (y < hi) yield return (y, hi);
		}
		for (int j = 0; j < nz; j++) for (int i = 0; i < nx; i++)
		{
			var sp = spans[j * nx + i]; if (sp == null) continue;
			float d = Math.Clamp((cover[j * nx + i] - 640) / 384f, 0, 1);
			float top = 1 - 0.18f * d, ew = 0.84f - 0.24f * d, ns = ew - 0.04f, bottom = 0.68f - 0.3f * d;
			long qx = q0x + i, qz = q0z + j;
			float x0 = (float)((128 * qx + dx16) / 16.0 - X0), x1 = x0 + 8, z0 = (float)((128 * qz + dz16) / 16.0 - Z0), z1 = z0 + 8;
			foreach (var (lo, hi) in sp)
			{
				Quad(new(x0, hi, z0), new(x0, hi, z1), new(x1, hi, z1), new(x1, hi, z0), top);
				Quad(new(x0, lo, z0), new(x1, lo, z0), new(x1, lo, z1), new(x0, lo, z1), bottom);
				foreach (var (a, b) in Open(lo, hi, At(i - 1, j))) Quad(new(x0, a, z0), new(x0, a, z1), new(x0, b, z1), new(x0, b, z0), ew);
				foreach (var (a, b) in Open(lo, hi, At(i + 1, j))) Quad(new(x1, a, z1), new(x1, a, z0), new(x1, b, z0), new(x1, b, z1), ew);
				foreach (var (a, b) in Open(lo, hi, At(i, j - 1))) Quad(new(x1, a, z0), new(x0, a, z0), new(x0, b, z0), new(x1, b, z0), ns);
				foreach (var (a, b) in Open(lo, hi, At(i, j + 1))) Quad(new(x0, a, z1), new(x1, a, z1), new(x1, b, z1), new(x0, b, z1), ns);
			}
		}
		return new Built { Pos = pos.ToArray(), Col = col.ToArray(), S = S, X0 = X0, Z0 = Z0, Cols = cols };
	}
}
