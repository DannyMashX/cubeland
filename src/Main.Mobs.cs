using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

namespace Cubeland;

// Mobs. Models come from your Blockbench .json files in model/, skins from textures/entity/mobs/<name>/.
// Sizes are in model pixels: 16 = one block.
public partial class Main
{
	public class MobType
	{
		public string Name; public int Health; public float Speed; public int Max;
		public bool Hostile, Night, Dark, Burns, Shamble, Glow, Curious; public int Damage; public float Sight, Reach, Hearing, LightRange, Scale = 1;
		public bool Thrower, Deep, Snuffer; public float Near, Far, Faint;   // (what each one means: data/mobs.json's notes)
		public bool Cow;                                                     // (see Main.Cows.cs)
		public bool Animal; public AnimalNumbers A;                          // (the other animals: see Main.Animals.cs)
		public string Growl; public (int id, int lo, int hi, float chance)[] Drops = Array.Empty<(int, int, int, float)>();
	}
	// drops: (item, fewest, most, chance) dropped when killed. hostile: chases and attacks you, survival only. dark: spawns anywhere dark (caves any time, open ground at night).
	// burns: catches fire in daylight when nothing is over its head (water puts it out), losing 1 health a second.
	// growl: its voice, heard every so often (and when hit) up to ~28 blocks away. curious: drawn to block sounds and torches.
	// The Zombie arrived in Fear & Foes (Alpha 0.0.8.0), taking over from Grr Angry as the night mob (false brings Grr back;
	// it must match ZOMBIE_READY in the web game's index.html, or web and desktop players see different mobs).
	public static readonly bool ZombieReady = true;
	// every mob, in spawning order: data/mobs.json (with the Zombie or Grr Angry, as ZombieReady says)
	public static readonly Dictionary<string, MobType> MobTypes = MobTypesFrom(Nums.Mobs, ZombieReady);

	// data/mobs.json as the mob types, in spawning order. zombie: the Zombie, not Grr Angry (only one of the two is in the game).
	public static Dictionary<string, MobType> MobTypesFrom(MobsData d, bool zombie)
	{
		var types = new Dictionary<string, MobType>();
		foreach (var m in d.MOBS.Where(m => m.type != (zombie ? "grrangry" : "zombie")))
			types.Add(m.type, new MobType
			{
				Name = m.name, Health = m.health, Speed = m.speed, Max = m.max, Hostile = m.hostile, Night = m.night, Dark = m.dark, Burns = m.burns, Shamble = m.shamble,
				Glow = m.glow, Curious = m.curious, Damage = m.damage, Sight = m.sight, Reach = m.reach, Hearing = m.hearing, LightRange = m.lightRange, Scale = m.scale,
				Thrower = m.thrower, Deep = m.deep, Snuffer = m.snuffer, Near = m.near, Far = m.far, Faint = m.faint, Cow = m.cow, Growl = m.growl,
				Animal = m.animal, A = m.animal && d.ANIMALS != null && d.ANIMALS.TryGetValue(m.type, out var an) ? an : null,
				Drops = (m.drops ?? Array.Empty<JsonElement[]>()).Select(Drop).ToArray(),
			});
		return types;
	}
	// a drop: [key, fewest, most, chance] (chance left out: always)
	public static (int id, int lo, int hi, float chance) Drop(JsonElement[] e) => e.Length is 3 or 4
		? (DataKeys.IdOf(e[0].ValueKind == JsonValueKind.String ? e[0].GetString() : null), e[1].GetInt32(), e[2].GetInt32(), e.Length == 4 ? e[3].GetSingle() : 1f)
		: throw new InvalidOperationException($"data/mobs.json: a drop has {e.Length} things in it ([key, fewest, most] or [key, fewest, most, chance])");

	public class Mob
	{
		public string Type; public MobType T;
		public float X, Y, Z, Vx, Vy, Vz, Yaw, Walk, Stride, Timer, Hurt, Flee, Dead, AttackCool, Swing, LightTimer, GoalCheck, GrowlIn = -1, Sky = 1, Torch, BurnIn = 1;
		public float? TurnTo; public int Health, Layer = 1; public bool Walking, OnGround, Bumped, Burning;
		public int K, Hue = -1; public float Tx, Ty, Tz, Tyaw; public bool NetHurt;   // K: its own number (multiplayer); T: where the host's game says it is; Hue: recoloured skin (players)
		public (string kind, float x, float y, float z, float time)? Goal;
		public Node3D Root; public List<Limb> Legs = new(), Arms = new(); public List<ShaderMaterial> Mats = new();
		public Node3D Head, Figure; public float Anim, HeadY;   // Head: nods/tilts from the neck. Figure: the scaled model inside Root (sways)
		public int HeldId; public MeshInstance3D HeldMesh;     // the item shown in its right hand (other players)
		public bool HeldFull;                                  // (a bag in its hand holds something: its full picture)
		public float Cx, Cz; public Dictionary<string, Limb> LimbOf;   // the model's middle, and its arms and legs by name
		public string GearKey = ""; public List<Node3D> GearMeshes = new();   // what armor, backpack and belt it wears (other players)
		public Texture2D Skin;                                 // a picture of its own instead of the model's (your skin, a friend's)
		public float Half = 0.3f, Height = 1;
		public float Fade, ThrowT, ThrowCool = -1, SnuffCheck, Snuffing; public bool Thrown, Backing;   // fading away (Gloomling), throwing (Skeleton)
		public (int x, int y, int z, float time)? Snuff;                                                  // the torch a Gloomling is heading for
		// cows: Baby = seconds until a calf grows up (0 = grown), Fed = Grain eaten, Happy = seconds of happiness left, Room = 0 (crowded) .. 1
		// (-1 = not worked out yet), Variant = which model it wears (see Main.Cows.cs)
		public float Baby, Happy, Room, MateCool, MateCheck, MateFor, RoomIn, Grazing, GrazeIn, GrazeAnim, HeartIn; public int Fed, Near, Variant; public Mob Mate;
		public float Stare;   // seconds it stands still, looking at you
		// the other animals (see Main.Animals.cs): an egg on its way, a goat's milk, a bear's hunger (seconds); the sapling a deer
		// carries; angry at you (boar, bear); running from (a bear); what a bear is chasing; and their own timers
		public float EggIn, Milky, HungerIn, Angry, AlertIn, ScratchIn, PeckIn, LookIn, SowIn, NibbleIn, WaterCheck, ChaseT, HuntRetry, PreyCheck, BiteCool;
		public int Sow; public bool Eaten, Chase, Ashore; public Mob FleeFrom, Prey; public Vector2? WaterGoal;
		// (Beta 0.1.6.2) sheltering from the weather (see Main.Shelter.cs): called, and its timers; the spot it's heading for and one
		// it couldn't reach; a duck out in the rain
		public bool Sheltering, DuckRain; public float ShelterT, ShelterCheck, ShelterLook, ShelterTurn, ShelterGoalT; public Vector3? ShelterGoal, ShelterBad;
	}
	// an arm or leg: swings at Pivot (shoulder/hip); Lower (forearm/shin, if the model has one) bends at the elbow/knee
	public class Limb { public Node3D Pivot, Lower; public float Phase; }
	readonly List<Mob> mobList = new();
	static readonly bool walkInPlace = OS.GetCmdlineUserArgs().Contains("--walkinplace");   // (test: mobs walk on the spot)
	Node3D mobRoot; float mobSpawnTimer; int mobCount; bool bloodHalfDone;   // (Beta 0.1.6.3: a blood moon night's extra try done this pass)
	static Dictionary<string, (JsonElement json, string folder)> models;
	static readonly Dictionary<string, Texture2D> mobTex = new();
	static Shader itemShader;

	// ---- reading the models ----
	static void LoadModels()
	{
		if (models != null) return;
		models = new();
		foreach (var f in DirAccess.GetFilesAt("res://model"))
		{
			if (!f.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;
			try
			{
				string name = f[..^5];
				models[name.ToLowerInvariant()] = (JsonDocument.Parse(FileAccess.GetFileAsString("res://model/" + f)).RootElement.Clone(), name);
			}
			catch (Exception e) { GD.PrintErr($"couldn't read model {f}: {e.Message}"); }
		}
	}
	// res:// names are case-sensitive once the game is exported: find a picture whatever the capitals in its name
	static string FindRes(string path)
	{
		if (ResourceLoader.Exists(path)) return path;
		string at = "res:/";
		foreach (var part in path["res://".Length..].Split('/'))
		{
			string dir = at == "res:/" ? "res://" : at;
			bool last = part.Contains('.');
			var names = last ? DirAccess.GetFilesAt(dir).Select(n => n.Replace(".import", "").Replace(".remap", "")) : DirAccess.GetDirectoriesAt(dir);
			string hit = names.FirstOrDefault(n => string.Equals(n, part, StringComparison.OrdinalIgnoreCase));
			if (hit == null) return null;
			at = (at == "res:/" ? "res://" : at + "/") + hit;
		}
		return at;
	}
	static Texture2D MobTexture(string key, int hue = -1)
	{
		string ck = hue < 0 ? key : key + "#hue" + hue;
		if (mobTex.TryGetValue(ck, out var t)) return t;
		var p = FindRes("res://textures/" + key + ".png");
		var tex = p == null ? null : ResourceLoader.Load<Texture2D>(p);
		if (tex != null && hue >= 0) tex = ImageTexture.CreateFromImage(Recolor(tex.GetImage(), hue));
		return mobTex[ck] = tex;
	}
	// shift every pixel's colour around the colour wheel so the skin's main colour (its most common hue) becomes `hue`;
	// shading and the darker/lighter details stay the same (used for other players' bodies)
	static Image Recolor(Image src, int hue)
	{
		var img = (Image)src.Duplicate(); if (img.IsCompressed()) img.Decompress(); img.Convert(Image.Format.Rgba8);
		static (float h, float s, float l) Hsl(Color c)
		{
			float r = c.R, g = c.G, b = c.B, mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b)), l = (mx + mn) / 2;
			if (mx == mn) return (0, 0, l);
			float d = mx - mn, s = l > 0.5f ? d / (2 - mx - mn) : d / (mx + mn);
			float h = mx == r ? (g - b) / d + (g < b ? 6 : 0) : mx == g ? (b - r) / d + 2 : (r - g) / d + 4;
			return (h * 60, s, l);
		}
		var counts = new int[36];
		for (int y = 0; y < img.GetHeight(); y++) for (int x = 0; x < img.GetWidth(); x++) { var c = img.GetPixel(x, y); if (c.A > 0.5f) { var (h, s, _) = Hsl(c); if (s > 0.25f) counts[(int)(h / 10) % 36]++; } }
		float shift = hue - (Array.IndexOf(counts, counts.Max()) * 10 + 5);
		for (int y = 0; y < img.GetHeight(); y++) for (int x = 0; x < img.GetWidth(); x++)
		{
			var c = img.GetPixel(x, y); if (c.A == 0) continue;
			var (h, s, l) = Hsl(c);
			float hh = (((h + shift) % 360) + 360) % 360 / 360;
			float q = l < 0.5f ? l * (1 + s) : l + s - l * s, pp = 2 * l - q;
			float Ch(float tt) { tt = ((tt % 1) + 1) % 1; return tt < 1 / 6f ? pp + (q - pp) * 6 * tt : tt < 0.5f ? q : tt < 2 / 3f ? pp + (q - pp) * (2 / 3f - tt) * 6 : pp; }
			img.SetPixel(x, y, new Color(Ch(hh + 1 / 3f), Ch(hh), Ch(hh - 1 / 3f), c.A));
		}
		return img;
	}

	static float[] Vec(JsonElement e) => e.EnumerateArray().Select(v => (float)v.GetDouble()).ToArray();
	// Blockbench face name -> box face (+x, -x, +y, -y, +z, -z), laid out like three.js's BoxGeometry so your uv's land the same way
	static readonly string[] McFaces = { "east", "west", "up", "down", "south", "north" };
	// (u axis, v axis, w axis, udir, vdir, w sign) for each box face
	static readonly (int u, int v, int w, int ud, int vd, int ws)[] Planes =
		{ (2, 1, 0, -1, -1, 1), (2, 1, 0, 1, -1, -1), (0, 2, 1, 1, 1, 1), (0, 2, 1, 1, -1, -1), (0, 1, 2, 1, -1, 1), (0, 1, 2, -1, -1, -1) };
	static readonly int[][] TurnOrder = { new[] { 0, 1, 2, 3 }, new[] { 2, 0, 3, 1 }, new[] { 3, 2, 1, 0 }, new[] { 1, 3, 0, 2 } };

	void BuildMob(Mob m)
	{
		var root = new Node3D(); m.Root = root; mobRoot.AddChild(root);
		if (!models.TryGetValue(ModelOf(m), out var md)) return;
		var model = md.json; float S = m.T.Scale;
		var body = new Node3D { Scale = Vector3.One * S }; root.AddChild(body); m.Figure = body;
		var limbOf = new Dictionary<string, Limb>(); var lowers = new List<(JsonElement e, MeshInstance3D mi, Vector3 mid)>();
		var headParts = new List<(MeshInstance3D mi, Vector3 mid)>();   // the rest of a "head" group (a cow's snout, ears, horns): they turn with the head
		var els = model.GetProperty("elements").EnumerateArray().ToList();
		// Blockbench groups (outliner folders) named like "arms" / "legs" mark which parts are arms and legs
		var groupOf = new Dictionary<int, string>();
		// the "head" group's own pivot point (its origin; the first such group): the head turns from there, like where a cow's neck
		// meets its body, so a grazing head takes its neck down with it and no gap opens behind it (agreed with the web version)
		float[] headOrigin = null;
		void Walk(JsonElement list, string tag)
		{
			if (list.ValueKind != JsonValueKind.Array) return;
			foreach (var c in list.EnumerateArray())
			{
				if (c.ValueKind == JsonValueKind.Number) { if (tag != null) groupOf[c.GetInt32()] = tag; continue; }
				string gn = c.TryGetProperty("name", out var g) ? g.GetString() ?? "" : "";
				if (headOrigin == null && gn.Equals("head", StringComparison.OrdinalIgnoreCase) && c.TryGetProperty("origin", out var og) && og.ValueKind == JsonValueKind.Array) headOrigin = Vec(og);
				Walk(c.TryGetProperty("children", out var ch) ? ch : default, gn.Contains("arm", StringComparison.OrdinalIgnoreCase) ? "arm" : gn.Contains("leg", StringComparison.OrdinalIgnoreCase) ? "leg"
					: gn.Equals("head", StringComparison.OrdinalIgnoreCase) ? "head" : tag);
			}
		}
		if (model.TryGetProperty("groups", out var groups)) Walk(groups, null);
		string PartOf(JsonElement e, int ei)
		{
			string en = e.TryGetProperty("name", out var nm) ? nm.GetString() ?? "" : "";
			return en.Contains("arm", StringComparison.OrdinalIgnoreCase) ? "arm" : en.Contains("leg", StringComparison.OrdinalIgnoreCase) ? "leg" : groupOf.GetValueOrDefault(ei);
		}
		// centre the model on its footprint so it turns around its middle (arms reaching out, like a zombie's, don't count)
		float mnx = 1e9f, mxx = -1e9f, mnz = 1e9f, mxz = -1e9f, top = 0;
		for (int ei = 0; ei < els.Count; ei++)
		{
			var f = Vec(els[ei].GetProperty("from")); var t = Vec(els[ei].GetProperty("to")); top = Math.Max(top, t[1]);
			if (PartOf(els[ei], ei) == "arm") continue;
			mnx = Math.Min(mnx, f[0]); mxx = Math.Max(mxx, t[0]); mnz = Math.Min(mnz, f[2]); mxz = Math.Max(mxz, t[2]);
		}
		float cx = (mnx + mxx) / 2, cz = (mnz + mxz) / 2, foot = 0;
		var texNames = model.TryGetProperty("textures", out var tx) ? tx : default;
		ShaderMaterial MatFor(string reff)
		{
			string id = reff.Replace("#", "");
			string name = texNames.ValueKind == JsonValueKind.Object && texNames.TryGetProperty(id, out var n) ? n.GetString() : "missing";
			// a plain name ("body") lives in the mob's own folder; a path ("Textures/entity/mobs/GrrAngry/grr_angry") is used as-is
			// Blockbench may save a project prefix ("Game:entity/mobs/Cow/cow"); the part before the colon is dropped
			string key = name.Contains('/') ? System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Replace(name, @"^[\w.-]+:", ""), "^textures/", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase) : $"entity/mobs/{md.folder}/{name}";
			var tex = m.Skin ?? MobTexture(key, m.Hue);
			var have = m.Mats.FirstOrDefault(x => (Texture2D)x.GetShaderParameter("tex") == tex);
			if (have != null) return have;
			itemShader ??= GD.Load<Shader>("res://src/item.gdshader");
			var mat = new ShaderMaterial { Shader = itemShader }; mat.SetShaderParameter("tex", tex); m.Mats.Add(mat);
			return mat;
		}
		for (int ei = 0; ei < els.Count; ei++)
		{
			var e = els[ei]; var from = Vec(e.GetProperty("from")); var to = Vec(e.GetProperty("to"));
			float w = (to[0] - from[0]) / 16, h = (to[1] - from[1]) / 16, d = (to[2] - from[2]) / 16;
			var size = new[] { w, h, d };
			// one surface per picture
			var surf = new Dictionary<ShaderMaterial, (List<Vector3> v, List<Vector2> uv, List<int> idx)>();
			e.TryGetProperty("faces", out var faces);
			for (int fi = 0; fi < 6; fi++)
			{
				JsonElement face = default; bool has = faces.ValueKind == JsonValueKind.Object && faces.TryGetProperty(McFaces[fi], out face);
				var mat = has && face.TryGetProperty("texture", out var ft) && ft.ValueKind == JsonValueKind.String ? MatFor(ft.GetString()) : (m.Mats.FirstOrDefault() ?? MatFor("#0"));
				if (!surf.TryGetValue(mat, out var s)) surf[mat] = s = (new(), new(), new());
				float[] fuv = has && face.TryGetProperty("uv", out var fu) ? Vec(fu) : new float[] { 0, 0, 16, 16 };
				int turn = has && face.TryGetProperty("rotation", out var fr) ? ((int)(fr.GetDouble() / 90)) & 3 : 0;
				var c = new[] { new Vector2(fuv[0], fuv[1]), new Vector2(fuv[2], fuv[1]), new Vector2(fuv[0], fuv[3]), new Vector2(fuv[2], fuv[3]) };
				var p = Planes[fi]; int b = s.v.Count;
				for (int k = 0; k < 4; k++)
				{
					int ix = k & 1, iy = k >> 1;
					var pos = new float[3];
					pos[p.u] = (ix - 0.5f) * size[p.u] * p.ud;
					pos[p.v] = (iy - 0.5f) * size[p.v] * p.vd;
					pos[p.w] = size[p.w] / 2 * p.ws;
					s.v.Add(new Vector3(pos[0], pos[1], pos[2]));
					s.uv.Add(c[TurnOrder[turn][k]] / 16);
				}
				s.idx.AddRange(new[] { b, b + 1, b + 2, b + 2, b + 1, b + 3 });
			}
			var mesh = new ArrayMesh();
			foreach (var (mat, s) in surf)
			{
				var arr = new Godot.Collections.Array(); arr.Resize((int)Mesh.ArrayType.Max);
				arr[(int)Mesh.ArrayType.Vertex] = s.v.ToArray(); arr[(int)Mesh.ArrayType.TexUV] = s.uv.ToArray(); arr[(int)Mesh.ArrayType.Index] = s.idx.ToArray();
				mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arr);
				mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, mat);
			}
			var mi = new MeshInstance3D { Mesh = mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
			var mid = new Vector3(((from[0] + to[0]) / 2 - cx) / 16, (from[1] + to[1]) / 2 / 16, ((from[2] + to[2]) / 2 - cz) / 16);
			string part = PartOf(e, ei);
			if (part != "arm")   // arms sticking out don't count
				foot = new[] { foot, Math.Abs(from[0] - cx) * 2, Math.Abs(to[0] - cx) * 2, Math.Abs(from[2] - cz) * 2, Math.Abs(to[2] - cz) * 2 }.Max();
			e.TryGetProperty("rotation", out var rot);
			string en = (e.TryGetProperty("name", out var enm) ? enm.GetString() ?? "" : "").ToLowerInvariant();
			bool angled = rot.ValueKind == JsonValueKind.Object && rot.TryGetProperty("angle", out var an0) && an0.GetDouble() != 0;
			if (en.EndsWith("_lower")) { lowers.Add((e, mi, mid)); continue; }   // (joined on below, once its limb exists)
			if (part == "head" && en != "head" && !angled) { headParts.Add((mi, mid)); continue; }   // (joined on below, once the head exists)
			if (en == "head" && !angled)
			{   // the head: turns from its group's pivot point, or (no head group with one) from the middle of its bottom
				var pivot = new Node3D { Position = headOrigin is { } ho ? new Vector3((ho[0] - cx) / 16, ho[1] / 16, (ho[2] - cz) / 16) : new Vector3(mid.X, from[1] / 16, mid.Z) };
				mi.Position = mid - pivot.Position; pivot.AddChild(mi); body.AddChild(pivot);
				m.Head = pivot; m.HeadY = pivot.Position.Y;
			}
			else if (part == "leg" || (part == null && from[1] == 0 && to[1] < top))
			{   // a leg: swings from its top; diagonal pairs move together
				var pivot = new Node3D { Position = new Vector3(mid.X, to[1] / 16, mid.Z) };
				mi.Position = new Vector3(0, -h / 2, 0); pivot.AddChild(mi); body.AddChild(pivot);
				var limb = new Limb { Pivot = pivot, Phase = MathF.Sign((mid.X == 0 ? 1 : mid.X) * (mid.Z == 0 ? 1 : mid.Z)) };
				m.Legs.Add(limb); limbOf[en] = limb;
			}
			else if (part == "arm")
			{   // an arm: swings from its pivot point (the shoulder) when attacking
				var o = rot.ValueKind == JsonValueKind.Object ? Vec(rot.GetProperty("origin")) : new[] { (from[0] + to[0]) / 2, to[1], to[2] };
				var pivot = new Node3D { Position = new Vector3((o[0] - cx) / 16, o[1] / 16, (o[2] - cz) / 16) };
				mi.Position = mid - pivot.Position; pivot.AddChild(mi); body.AddChild(pivot);
				var limb = new Limb { Pivot = pivot }; m.Arms.Add(limb); limbOf[en] = limb;
			}
			else if (rot.ValueKind == JsonValueKind.Object && rot.TryGetProperty("angle", out var ang) && ang.GetDouble() != 0)
			{
				var o = Vec(rot.GetProperty("origin"));
				var pivot = new Node3D { Position = new Vector3((o[0] - cx) / 16, o[1] / 16, (o[2] - cz) / 16) };
				float a = (float)(ang.GetDouble() * Math.PI / 180);
				var r = rot.GetProperty("axis").GetString(); pivot.Rotation = r == "x" ? new Vector3(a, 0, 0) : r == "y" ? new Vector3(0, a, 0) : new Vector3(0, 0, a);
				mi.Position = mid - pivot.Position; pivot.AddChild(mi); body.AddChild(pivot);
			}
			else { mi.Position = mid; body.AddChild(mi); }
		}
		foreach (var (mi, mid) in headParts)
			if (m.Head != null) { mi.Position = mid - m.Head.Position; m.Head.AddChild(mi); } else { mi.Position = mid; body.AddChild(mi); }
		// elbows and knees: a part named "<limb>_lower" (arm_left_lower, leg_right_lower...) hangs off its limb and bends at its
		// pivot point (or the middle of its top), so arms and legs can bend as well as swing
		foreach (var (e, mi, mid) in lowers)
		{
			string en = e.GetProperty("name").GetString().ToLowerInvariant();
			var from = Vec(e.GetProperty("from")); var to = Vec(e.GetProperty("to"));
			var o = e.TryGetProperty("rotation", out var rot) && rot.ValueKind == JsonValueKind.Object ? Vec(rot.GetProperty("origin")) : new[] { (from[0] + to[0]) / 2, to[1], (from[2] + to[2]) / 2 };
			var j = new Vector3((o[0] - cx) / 16, o[1] / 16, (o[2] - cz) / 16);
			var joint = new Node3D();
			if (limbOf.TryGetValue(en[..^"_lower".Length], out var limb)) { joint.Position = j - limb.Pivot.Position; limb.Pivot.AddChild(joint); limb.Lower = joint; }
			else { joint.Position = j; body.AddChild(joint); }   // (no limb with that name: it just stays put)
			mi.Position = mid - j; joint.AddChild(mi);
		}
		m.Cx = cx; m.Cz = cz; m.LimbOf = limbOf;
		// Half = half the width of its body for bumping into blocks; Height = how tall it stands (both in blocks)
		m.Half = Math.Min(0.49f, foot / 32 * 0.85f * S); m.Height = top / 16 * S;
	}

	// moves a body's arms, legs and head for this frame. Stride counts steps (it goes up as it moves), Walk is 0 standing
	// still .. 1 walking, swipe is how far into an attack its arms are (0 = not attacking).
	// Rotations: + on x swings a hanging limb forward (its end towards the front), - swings it back. (Same as the web game's poseBody.)
	// throwing (0..1..0): the right arm swings up over the shoulder and comes down forward (a Skeleton throwing a Rock)
	static void PoseBody(Mob b, float dt, float swipe, bool shamble, float throwing = 0)
	{
		b.Anim += dt;
		float s = b.Stride, w = b.Walk, t = b.Anim;
		if (shamble)
		{   // the Zombie: arms held out in front (one a little lower), hands drooping, swaying as it lurches along;
			// short stiff steps, dragging its left leg; head hanging forward and lolled over to one side
			foreach (var l in b.Legs)
			{
				bool drag = l.Phase < 0;
				l.Pivot.Rotation = new Vector3(MathF.Sin(s) * (drag ? 0.18f : 0.38f) * w * l.Phase, 0, 0);
				if (l.Lower != null) l.Lower.Rotation = new Vector3(drag ? 0 : -Math.Max(0, MathF.Cos(s) * l.Phase) * 0.4f * w, 0, 0);
			}
			for (int k = 0; k < b.Arms.Count; k++)
			{
				var a = b.Arms[k];
				a.Pivot.Rotation = new Vector3((k > 0 ? 1.42f : 1.26f) + MathF.Sin(t * 1.7f + k * 1.3f) * 0.06f + MathF.Sin(s + k * MathF.PI) * 0.08f * w - swipe, 0, 0);
				if (a.Lower != null) a.Lower.Rotation = new Vector3(-0.28f + MathF.Sin(t * 2.3f + k) * 0.08f + swipe * 0.5f, 0, 0);
			}
			if (b.Head != null) b.Head.Rotation = new Vector3(-0.24f + MathF.Sin(t * 0.9f) * 0.05f, 0, 0.2f + MathF.Sin(t * 0.7f) * 0.06f);
			if (b.Figure != null) b.Figure.Rotation = new Vector3(0, 0, MathF.Sin(s) * 0.07f * w + MathF.Sin(t * 1.1f) * 0.025f);   // lurching side to side
			return;
		}
		// walking: legs swing in turns and the knee bends as each leg comes forward (then straightens to step down);
		// arms swing the other way, elbows bending a little as each arm comes forward
		foreach (var l in b.Legs)
		{
			l.Pivot.Rotation = new Vector3(MathF.Sin(s) * 0.6f * w * l.Phase, 0, 0);
			if (l.Lower != null) l.Lower.Rotation = new Vector3(-Math.Max(0, MathF.Cos(s) * l.Phase) * 0.9f * w, 0, 0);
		}
		// breathing while standing still (jointed bodies): about every 3 seconds the shoulders rise and the arms ease out a touch
		float breath = b.Head != null ? (MathF.Sin(t * 2.1f) + 1) / 2 * (1 - w) : 0;
		for (int k = 0; k < b.Arms.Count; k++)
		{
			var a = b.Arms[k]; float swing = MathF.Sin(s + k * MathF.PI), hold = k == 1 && b.HeldMesh != null ? 1 : 0;   // (k 1 = the right arm, holding the item)
			float side = a.Lower != null ? (k > 0 ? 1 : -1) * breath * 0.035f : 0;
			a.Pivot.Rotation = new Vector3(swing * (a.Lower != null ? 0.5f : 0.12f) * w * (hold > 0 ? 0.4f : 1) + hold * 0.22f - swipe - (k == 1 ? throwing * 2.8f : 0), 0, side);   // (jointed arms swing fully; stubby ones just sway)
			if (a.Lower != null) a.Lower.Rotation = new Vector3((0.12f + Math.Max(0, swing) * 0.4f) * w * (hold > 0 ? 0.3f : 1) + hold * 0.45f + swipe * 0.4f, 0, 0);
		}
		if (b.Head != null) { b.Head.Rotation = Vector3.Zero; b.Head.Position = new Vector3(b.Head.Position.X, b.HeadY + breath * 0.012f, b.Head.Position.Z); }
		if (b.Figure != null) b.Figure.Rotation = Vector3.Zero;
	}
	// ---- what another player wears: [helmet, chestplate, leggings, boots, backpack, belt] (item ids, 0 = none) ----
	// Each is drawn from the Armor, Backpack and UtilityBelt models, with that tier's picture, on the part of the body it covers.
	static readonly string[] GearModel = { "armor", "armor", "armor", "armor", "backpack", "utilitybelt" };
	static readonly System.Text.RegularExpressions.Regex[] GearParts =
		{ new("^helmet$"), new("^(chestplate|arm_(left|right)_armor)$"), new("^leg_(left|right)(_lower)?_armor$"), new("^boot_"), new("^backpack"), new("^belt") };
	static string GearTex(int k, string m) => k < 4 ? $"entity/armor/{m}_armor" : k == 4 ? $"entity/backpack/{m}_backpack" : $"entity/belt/{m}_utility_belt";
	void SetGear(Mob b, int[] gear)
	{
		string key = gear == null ? "" : string.Join(",", gear);
		if (b.GearKey == key || b.LimbOf == null || b.Figure == null) return;
		b.GearKey = key;
		foreach (var n in b.GearMeshes) n.QueueFree();
		b.GearMeshes.Clear();
		for (int k = 0; k < (gear?.Length ?? 0) && k < 6; k++)
		{
			var def = Blocks.Get(gear[k]);
			if (def?.Material == null || !models.TryGetValue(GearModel[k], out var md)) continue;
			var tex = MobTexture(GearTex(k, def.Material)); if (tex == null) continue;
			var mat = b.Mats.FirstOrDefault(x => (Texture2D)x.GetShaderParameter("tex") == tex);
			if (mat == null) { itemShader ??= GD.Load<Shader>("res://src/item.gdshader"); mat = new ShaderMaterial { Shader = itemShader }; mat.SetShaderParameter("tex", tex); b.Mats.Add(mat); }
			foreach (var e in md.json.GetProperty("elements").EnumerateArray())
			{
				string n = (e.TryGetProperty("name", out var nm) ? nm.GetString() ?? "" : "").ToLowerInvariant();
				if (!GearParts[k].IsMatch(n)) continue;
				var from = Vec(e.GetProperty("from")); var to = Vec(e.GetProperty("to"));
				var mi = new MeshInstance3D { Mesh = BoxMesh(from, to, e.TryGetProperty("faces", out var fc) ? fc : default, mat), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
				string side = n.Contains("left") ? "left" : "right";
				Limb L(string name) => b.LimbOf.GetValueOrDefault(name);
				Node3D on = b.Figure;
				if (k == 0) on = b.Head ?? b.Figure;
				else if (n.StartsWith("arm_")) on = L("arm_" + side)?.Pivot ?? b.Figure;
				else if (n.EndsWith("_lower_armor") || n.StartsWith("boot_")) on = L("leg_" + side)?.Lower ?? L("leg_" + side)?.Pivot ?? b.Figure;
				else if (n.StartsWith("leg_")) on = L("leg_" + side)?.Pivot ?? b.Figure;
				// its middle in the model, less where that part sits on the body
				var pos = new Vector3(((from[0] + to[0]) / 2 - b.Cx) / 16, (from[1] + to[1]) / 2 / 16, ((from[2] + to[2]) / 2 - b.Cz) / 16);
				for (var o = on; o != null && o != b.Figure; o = o.GetParent() as Node3D) pos -= o == b.Head ? new Vector3(o.Position.X, b.HeadY, o.Position.Z) : o.Position;
				mi.Position = pos;
				on.AddChild(mi); b.GearMeshes.Add(mi);
			}
		}
	}
	// one model box, all faces with one picture (the same layout as BuildMob's)
	static ArrayMesh BoxMesh(float[] from, float[] to, JsonElement faces, ShaderMaterial mat)
	{
		var size = new[] { (to[0] - from[0]) / 16, (to[1] - from[1]) / 16, (to[2] - from[2]) / 16 };
		var v = new List<Vector3>(); var uv = new List<Vector2>(); var idx = new List<int>();
		for (int fi = 0; fi < 6; fi++)
		{
			JsonElement face = default; bool has = faces.ValueKind == JsonValueKind.Object && faces.TryGetProperty(McFaces[fi], out face);
			if (!has) continue;
			float[] fuv = face.TryGetProperty("uv", out var fu) ? Vec(fu) : new float[] { 0, 0, 16, 16 };
			int turn = face.TryGetProperty("rotation", out var fr) ? ((int)(fr.GetDouble() / 90)) & 3 : 0;
			var c = new[] { new Vector2(fuv[0], fuv[1]), new Vector2(fuv[2], fuv[1]), new Vector2(fuv[0], fuv[3]), new Vector2(fuv[2], fuv[3]) };
			var p = Planes[fi]; int b0 = v.Count;
			for (int k = 0; k < 4; k++)
			{
				int ix = k & 1, iy = k >> 1;
				var pos = new float[3];
				pos[p.u] = (ix - 0.5f) * size[p.u] * p.ud; pos[p.v] = (iy - 0.5f) * size[p.v] * p.vd; pos[p.w] = size[p.w] / 2 * p.ws;
				v.Add(new Vector3(pos[0], pos[1], pos[2])); uv.Add(c[TurnOrder[turn][k]] / 16);
			}
			idx.AddRange(new[] { b0, b0 + 1, b0 + 2, b0 + 2, b0 + 1, b0 + 3 });
		}
		var mesh = new ArrayMesh();
		if (v.Count == 0) return mesh;
		var arr = new Godot.Collections.Array(); arr.Resize((int)Mesh.ArrayType.Max);
		arr[(int)Mesh.ArrayType.Vertex] = v.ToArray(); arr[(int)Mesh.ArrayType.TexUV] = uv.ToArray(); arr[(int)Mesh.ArrayType.Index] = idx.ToArray();
		mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arr);
		mesh.SurfaceSetMaterial(0, mat);
		return mesh;
	}
	// shows item `id` in a body's right hand (0 = empty-handed). Needs a model with a right forearm (arm_right_lower).
	static QuadMesh heldQuad;
	static void SetHeld(Mob b, int id, bool full = false)
	{
		full &= Blocks.IsBag(id);
		if (b.HeldId == id)
		{   // (the same thing: a bag that's been filled or emptied just changes its picture)
			if (b.HeldFull != full && b.HeldMesh?.MaterialOverride is ShaderMaterial hm) hm.SetShaderParameter("tex", Atlas.BagIcon(id, full));
			b.HeldFull = full; return;
		}
		b.HeldId = id; b.HeldFull = full;
		if (b.HeldMesh != null) { b.Mats.Remove((ShaderMaterial)b.HeldMesh.MaterialOverride); b.HeldMesh.QueueFree(); b.HeldMesh = null; }
		if (id == 0 || Blocks.Get(id) == null || b.Arms.Count < 2 || b.Arms[1].Lower == null) return;
		var (mi, mat, cube) = HeldModel(id);
		if (full) mat.SetShaderParameter("tex", Atlas.BagIcon(id, true));
		if (cube) { mi.Position = new Vector3(0, -8f / 16, -0.06f); mi.Rotation = new Vector3(0, MathF.PI / 4, 0); }   // a block: a little cube in the fist
		else if (IsHeldTool(id))
		{   // a tool: gripped near the end of its handle, which points forward out of the fist
			mi.Position = new Vector3(0, -5f / 16, 0); mi.RotationOrder = EulerOrder.Xyz; mi.Rotation = new Vector3(-(MathF.PI / 2 - 0.35f), MathF.PI / 2, 0);
		}
		else
		{   // an item: in the fist at the end of the forearm, flat side-on, tipped forward
			mi.Position = new Vector3(0, -6.5f / 16, -0.1f); mi.RotationOrder = EulerOrder.Yxz; mi.Rotation = new Vector3(-MathF.PI / 4, MathF.PI / 2, 0);
		}
		b.Arms[1].Lower.AddChild(mi);
		b.Mats.Add(mat); b.HeldMesh = mi;
	}
	// tools (and sticks) are held by the handle. Their pictures all run corner to corner with the handle at the bottom left;
	// the grip is the handle a few pixels up from its end, at pixel (4, 11) of 16.
	static bool IsHeldTool(int id) { var b = Blocks.Get(id); return b != null && (b.Tool != null || id == Blocks.Stick); }
	static readonly Dictionary<int, ArrayMesh> heldTools = new();
	// a tool's picture, 0.5 wide and one of its pixels thick, with its grip moved to the middle and its handle standing
	// straight up: the picture on the front and back, and a little wall along every edge of its solid pixels, in that
	// pixel's colour, shaded a bit darker so the thickness shows
	static ArrayMesh ThickTool(int id)
	{
		if (heldTools.TryGetValue(id, out var done)) return done;
		var img = Atlas.Icon(id); int n = img.GetWidth();
		float s = 0.5f / n, h = s / 2;
		var grip = new Vector2((4f / 16 - 0.5f) * 0.5f, (0.5f - 11f / 16) * 0.5f);
		bool Solid(int i, int j) => i >= 0 && j >= 0 && i < n && j < n && img.GetPixel(i, j).A >= 0.5f;
		var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
		bool hoe = Blocks.Get(id)?.Tool == "hoe";   // (the hoe's blade faces the other way, so it's turned round its handle)
		Vector3 Place(Vector3 p) { var q = (new Vector2(p.X, p.Y) - grip).Rotated(MathF.PI / 4); return hoe ? new Vector3(-q.X, q.Y, -p.Z) : new Vector3(q.X, q.Y, p.Z); }
		void Quad(Vector3[] p, Vector2[] uv, float c)
		{
			foreach (int k in new[] { 0, 1, 2, 0, 2, 3 }) { st.SetColor(new Color(c, c, c)); st.SetUV(uv.Length == 1 ? uv[0] : uv[k]); st.AddVertex(Place(p[k])); }
		}
		Vector2[] corners = { new(0, 1), new(1, 1), new(1, 0), new(0, 0) };   // (uv: bottom-left, bottom-right, top-right, top-left)
		foreach (float z in new[] { h, -h })
			Quad(corners.Select(c => new Vector3((c.X - 0.5f) * 0.5f, (0.5f - c.Y) * 0.5f, z)).ToArray(), corners, 1);
		for (int j = 0; j < n; j++)
			for (int i = 0; i < n; i++)
			{
				if (!Solid(i, j)) continue;
				float x0 = i * s - 0.25f, x1 = x0 + s, y1 = 0.25f - j * s, y0 = y1 - s;
				var u = new[] { new Vector2((i + 0.5f) / n, (j + 0.5f) / n) };
				if (!Solid(i, j - 1)) Quad(new Vector3[] { new(x0, y1, h), new(x1, y1, h), new(x1, y1, -h), new(x0, y1, -h) }, u, 0.85f);   // top edge
				if (!Solid(i, j + 1)) Quad(new Vector3[] { new(x0, y0, h), new(x0, y0, -h), new(x1, y0, -h), new(x1, y0, h) }, u, 0.6f);    // bottom edge
				if (!Solid(i - 1, j)) Quad(new Vector3[] { new(x0, y0, h), new(x0, y1, h), new(x0, y1, -h), new(x0, y0, -h) }, u, 0.72f);   // left edge
				if (!Solid(i + 1, j)) Quad(new Vector3[] { new(x1, y0, h), new(x1, y0, -h), new(x1, y1, -h), new(x1, y1, h) }, u, 0.72f);   // right edge
			}
		return heldTools[id] = st.Commit();
	}
	// a model of item `id` to hold: a small cube for an ordinary block, a small model of its shape for a slab, stairs,
	// quarter or piece (the same one it drops as), otherwise its flat picture (both sides)
	static readonly Dictionary<int, Mesh> heldCubes = new();
	// (a slab, stairs, quarter, piece, the Cutter, a layer of snow or a torch: held as a model of its shape; flowers stay pictures)
	// (items, Rock, Clay Ball and Brick included, are flat pictures in the hand; only tools are made thick)
	static bool IsHeldShape(int id) => Blocks.Get(id) is { } b && (Blocks.IsPiece(id) || Blocks.FormOf(id) != null || (!b.Item && b.Shape is "half" or "snow" or "torch" or "fence")) && Atlas.Is3DIcon(id);
	static (MeshInstance3D mi, ShaderMaterial mat, bool cube) HeldModel(int id)
	{
		itemShader ??= GD.Load<Shader>("res://src/item.gdshader");
		var b = Blocks.Get(id);
		bool cube = b != null && b.T != null && b.T.Length >= 3 && !b.Item && b.Shape == null && !b.Liquid && !Blocks.IsPiece(id) && Blocks.FormOf(id) == null;
		var mat = new ShaderMaterial { Shader = itemShader };
		Mesh mesh;
		if (IsHeldShape(id))
		{   // (the model is 1 for a whole block: shrunk to the held cube's size)
			var (bm, btex) = Atlas.BoxModel(id);
			mat.SetShaderParameter("tex", btex);
			return (new MeshInstance3D { Mesh = bm, MaterialOverride = mat, Scale = Vector3.One * (Blocks.IsTorch(id) ? 0.5f : 0.3f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off }, mat, true);
		}
		if (cube)
		{
			mat.SetShaderParameter("tex", Atlas.Texture);
			if (!heldCubes.TryGetValue(id, out mesh))
			{
				const float h = 0.15f;
				var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
				// each face: its picture, its shade (lit from above, like the world's blocks), and its corners (bottom-left, bottom-right, top-right, top-left seen from outside)
				void Face(int tile, float shade, Vector3 o, Vector3 r, Vector3 u)
				{
					var c = new Color(shade, shade, shade);
					Vector3[] p = { o, o + r, o + r + u, o + u }; Vector2[] uv = { new(0, 0), new(1, 0), new(1, 1), new(0, 1) };
					foreach (int k in new[] { 0, 2, 1, 0, 3, 2 }) { st.SetColor(c); st.SetUV(Atlas.UV(tile, uv[k].X, uv[k].Y)); st.AddVertex(p[k] * h * 2 - Vector3.One * h); }
				}
				int side = b.T[0], front = b.T.Length > 3 ? b.T[3] : b.T[0];
				Face(front, 0.9f, new(0, 0, 1), new(1, 0, 0), new(0, 1, 0));    // +z (the front, if it has one)
				Face(side, 0.9f, new(1, 0, 0), new(-1, 0, 0), new(0, 1, 0));    // -z
				Face(side, 0.8f, new(1, 0, 1), new(0, 0, -1), new(0, 1, 0));    // +x
				Face(side, 0.8f, new(0, 0, 0), new(0, 0, 1), new(0, 1, 0));     // -x
				Face(b.T[1], 1f, new(0, 1, 1), new(1, 0, 0), new(0, 0, -1));    // top
				Face(b.T[2], 0.55f, new(0, 0, 0), new(1, 0, 0), new(0, 0, 1));  // bottom
				heldCubes[id] = mesh = st.Commit();
			}
		}
		else
		{
			mat.SetShaderParameter("tex", Atlas.IconTexture(id));   // (the same picture a dropped item uses)
			mesh = IsHeldTool(id) ? ThickTool(id) : (heldQuad ??= new QuadMesh { Size = new Vector2(0.5f, 0.5f) });
		}
		return (new MeshInstance3D { Mesh = mesh, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off }, mat, cube);
	}

	// ===================== Your hand =====================
	// Your right forearm (from the Player model, in your skin) at the bottom right of the screen, holding what's selected.
	// It's drawn small and close to your eye, so it doesn't poke into walls. It bobs as you walk, swings when you click,
	// and dips out of sight and back when you change what you're holding.
	// how a tool sits in your own hand: by the handle, side-on (its flat side lined up with the way you face, not toward
	// you), leaning up and away, its head pointing ahead, so the swing leads with the pick's point or the axe's blade.
	// Same as the web's HAND_TOOL.
	static readonly Vector3 HandTool = new(-2.07f, MathF.PI / 2, 0);
	float testSwing = -1;
	Node3D handRoot, handArm; Mob handBody; int handId = -1; bool handFull; float handSwing, handDip, handBob, handWalk, handLightTimer, handSky = 1, handTorch;
	void SwingHand() => handSwing = 1;
	// your skin changed: your hand is made again with it
	void RemakeHand() { handRoot?.QueueFree(); handRoot = null; handBody = null; handId = -1; }
	// A torch in your hand lights up what's around you (0 = no light, otherwise how far it reaches, like a placed torch's
	// light level). It's worked out from how far each spot is from your eye, so walls don't stop it, but it doesn't reach far.
	float heldLight;
	float HeldLightAt(Vector3 p) => heldLight > 0 ? World.LightCurve(Math.Max(0, heldLight - p.DistanceTo(cam.Position))) : 0;
	void UpdateHand(float dt)
	{
		if (handBody == null)
		{   // (made once the models have loaded)
			if (mobRoot == null || models == null || !models.ContainsKey("player")) return;
			handRoot = new Node3D(); cam.AddChild(handRoot);
			handArm = new Node3D { RotationOrder = EulerOrder.Yxz }; handRoot.AddChild(handArm);
			handBody = new Mob { Type = "player", T = new MobType { Scale = 1 }, Skin = PlayerSkin.Texture };
			BuildMob(handBody);
			// the whole right arm, upper arm and all, held straight with the elbow at the middle of handArm: the upper arm
			// carries on behind the forearm, so the arm runs off the edge of the screen instead of stopping short
			var arm = handBody.Arms.Count > 1 ? handBody.Arms[1] : null;
			if (arm?.Lower != null) { arm.Pivot.GetParent().RemoveChild(arm.Pivot); arm.Pivot.Position = -arm.Lower.Position; arm.Pivot.Rotation = Vector3.Zero; handArm.AddChild(arm.Pivot); }
			handBody.Root.QueueFree(); handBody.Root = null;   // (only the arm is kept)
		}
		handRoot.Visible = !dead && !menuOpen && !panoCapturing && !shotClean;   // (no hand in the main menu's panorama, or in --clean pictures)
		int id = inv.Held;
		// (a bag: its full picture while it holds anything)
		if (handBody.HeldMesh?.MaterialOverride is ShaderMaterial hm && Blocks.IsBag(id) && id == handId && (inv.Data[inv.ActSlot] != null) != handFull)
			hm.SetShaderParameter("tex", Atlas.BagIcon(id, handFull = inv.Data[inv.ActSlot] != null));
		if (id != handId)
		{
			if (handId != -1) handDip = 1;
			handId = id;
			SetHeld(handBody, id);
			handFull = false;   // (SetHeld shows a bag's own picture; it's swapped above next time if it holds anything)
			var m = handBody.HeldMesh;   // facing you, instead of side-on like other players'
			if (m != null && (heldCubes.ContainsKey(id) && m.Mesh == heldCubes[id] || IsHeldShape(id))) { m.Position = new Vector3(0, -8.5f / 16, 0); m.RotationOrder = EulerOrder.Xyz; m.Rotation = new Vector3(-1.55f, MathF.PI / 4, 0); }   // (upright, its top tipped toward you)
			else if (m != null && IsHeldTool(id)) { m.Position = new Vector3(0, -5f / 16, 0); m.RotationOrder = EulerOrder.Xyz; m.Rotation = HandTool; m.Scale = Vector3.One * 1.5f; }   // (by the handle, side-on, half as big again)
			else if (m != null) { m.Position = new Vector3(0, -7.5f / 16, -0.04f); m.RotationOrder = EulerOrder.Xyz; m.Rotation = new Vector3(-MathF.PI / 2, 0, 0); }
		}
		// swinging: one swing per click, and over and over while the left button is held (breaking)
		bool locked = Locked;
		if (handSwing > 0) handSwing = Math.Max(0, handSwing - dt / 0.28f);
		else if (locked && !invOpen && LeftDown) handSwing = 1;
		handDip = Math.Max(0, handDip - dt * 5);
		float speed = player.OnGround && !player.Flying ? new Vector2(player.Vel.X, player.Vel.Z).Length() : 0;
		handBob += speed * dt * 1.6f;
		// how much the walking bob shows: eased in and out, so leaving the ground (a sprint jump) doesn't make it jump
		handWalk += (Math.Min(1, speed / 4) - handWalk) * Math.Min(1, dt * 8);
		float walk = handWalk, sw = handSwing > 0 ? MathF.Sin(MathF.PI * (1 - handSwing)) : 0;
		if (testSwing >= 0) sw = testSwing;   // (test: held part way through a swing)
		const float S = 0.4f;   // drawn at 0.4 size, 0.4 as far away: looks the same, but stays clear of walls
		handRoot.Scale = Vector3.One * S;
		handRoot.Position = new Vector3(
			(0.5f + MathF.Sin(handBob) * 0.025f * walk - sw * 0.08f) * S,
			(-0.5f - MathF.Abs(MathF.Cos(handBob)) * 0.022f * walk - MathF.Sin(handDip * MathF.PI / 2) * 0.35f + sw * 0.05f) * S,
			(-0.8f - sw * 0.06f) * S);
		handArm.Rotation = new Vector3(1.9f - sw * 0.75f, 0.35f + sw * 0.3f, 0);
		// lit like everything else: daylight where you stand, or torch light, whichever is brighter
		if ((handLightTimer -= dt) <= 0)
		{
			handLightTimer = 0.25f;
			int bx = (int)MathF.Floor(player.Pos.X), by = (int)MathF.Floor(player.Pos.Y + 1), bz = (int)MathF.Floor(player.Pos.Z);
			handSky = world.SkyExposure(bx, by, bz, null); handTorch = World.LightCurve(world.LightAt(bx, by, bz));
		}
		// a torch in your hand: lights the world around you (a smoldering one half as far, a burnt one not at all)
		var hb = Blocks.Get(id);
		static float TorchLightOf(int t) => Blocks.Get(t) is { } tb && Blocks.IsTorch(t) && tb.Burn != 2 ? (tb.Burn == 1 ? MathF.Round(World.TorchLight / 2f) : World.TorchLight) : 0;
		heldLight = dead ? 0 : Math.Max(TorchLightOf(id), inv.Survival ? TorchLightOf(inv.Id[Inventory.Off0 + inv.OffSel]) : 0);   // (a torch in the offhand too)
		RenderingServer.GlobalShaderParameterSet("held_light", heldLight);
		var t = sky.DayTint; var tc = new Vector3(1, 0.82f, 0.58f) * Math.Max(handTorch, World.LightCurve(heldLight));
		var light = new Vector3(Math.Max(t.X * handSky, tc.X), Math.Max(t.Y * handSky, tc.Y), Math.Max(t.Z * handSky, tc.Z));
		foreach (var mat in handBody.Mats) mat.SetShaderParameter("light", light);
	}

	void InitMobs() { LoadModels(); mobRoot = new Node3D(); AddChild(mobRoot); }
	// Deeper strata breed tougher monsters: a hostile (or deep-dwelling) mob is 10% stronger (health and the damage it does) for every
	// strata layer below the first one it spawns in, so at the bottom layer (8) it's 1.7x as strong. It keeps that strength wherever it goes.
	static readonly float MobLayerBoost = Nums.Mobs.LAYER_BOOST;
	int StrataLayerAt(float y) => World.WY == 640 ? Math.Clamp(1 + (world.SeaLevel - (int)MathF.Floor(y)) / Blocks.StrataThick, 1, Blocks.StrataLayers) : 1;
	static float LayerBoost(int layer) => 1 + MobLayerBoost * (Math.Max(1, layer) - 1);
	static int MobDamage(Mob m) => (int)MathF.Round(m.T.Damage * LayerBoost(m.Layer), MidpointRounding.AwayFromZero);
	Mob SpawnMob(string type, float x, float y, float z, int variant = 0, int layer = 0)
	{
		var t = MobTypes[type];
		if (layer <= 0) layer = t.Hostile || t.Deep ? StrataLayerAt(y) : 1;
		var m = new Mob { K = ++mobCount, Type = type, T = t, X = x, Y = y, Z = z, Yaw = (float)(rnd.NextDouble() * Math.PI * 2), Timer = 1 + (float)rnd.NextDouble() * 3, Layer = layer,
			Health = (int)MathF.Round(t.Health * LayerBoost(layer), MidpointRounding.AwayFromZero), Variant = variant };
		BuildMob(m); mobList.Add(m);
		return m;
	}
	void RemoveMob(Mob m) { m.Root.QueueFree(); mobList.Remove(m); }
	// a grassy spot with room to stand, between minR and maxR blocks from you
	// grassy: in Earthlike any grassy top counts as Grass (the cows; and with EarthMobGrass, on in 0.1.5.5, the other mobs too)
	Vector3? FindMobSpot(float minR, float maxR, bool grassy = false)
	{
		for (int tries = 0; tries < 12; tries++)
		{
			double a = rnd.NextDouble() * Math.PI * 2, r = minR + rnd.NextDouble() * (maxR - minR);
			int x = (int)Math.Floor(player.Pos.X + Math.Cos(a) * r), z = (int)Math.Floor(player.Pos.Z + Math.Sin(a) * r);
			if (x < 2 || z < 2 || x >= World.WX - 2 || z >= World.WZ - 2) continue;
			int y = World.WY - 1;
			while (y > 0 && world.GetBlock(x, y, z) == 0) y--;
			int top = world.GetBlock(x, y, z);
			if (!(top == Blocks.Grass || (grassy || EarthMobGrass) && GrassFor(top)) || world.GetBlock(x, y + 1, z) != 0 || world.GetBlock(x, y + 2, z) != 0 || world.WeatherSnowAt(x, y + 1, z) >= 2) continue;
			return new Vector3(x + 0.5f, y + 1, z + 0.5f);
		}
		return null;
	}
	// how bright a spot is right now: sky light x time of day, or torch light, whichever is brighter
	float SpotLight(int x, int y, int z) => Math.Max(world.SkyExposure(x, y, z, null) * sky.SkyDay, World.LightCurve(world.LightAt(x, y, z)));
	// a dark spot with room to stand (a cave at any time, or open ground at night), not too far above or below you
	// deep: only pitch-dark spots underground (no sky above and no torch light at all), for the Gloomling
	Vector3? FindDarkSpot(float minR, float maxR, bool deep = false)
	{
		for (int tries = 0; tries < 16; tries++)
		{
			double a = rnd.NextDouble() * Math.PI * 2, r = minR + rnd.NextDouble() * (maxR - minR);
			int x = (int)Math.Floor(player.Pos.X + Math.Cos(a) * r), z = (int)Math.Floor(player.Pos.Z + Math.Sin(a) * r);
			if (x < 2 || z < 2 || x >= World.WX - 2 || z >= World.WZ - 2) continue;
			// start somewhere between 20 blocks below you and the top of the column, then drop down to a floor
			int top = World.WY - 1;
			while (top > 0 && world.GetBlock(x, top, z) == 0) top--;
			int lo = Math.Max(1, (int)MathF.Floor(player.Pos.Y) - 20);
			if (top < lo) continue;
			int y = lo + rnd.Next(top - lo + 1);
			while (y >= lo && !(world.MobSolid(x, y, z) && !Blocks.IsWater(world.GetBlock(x, y, z)) && world.GetBlock(x, y + 1, z) == 0 && world.GetBlock(x, y + 2, z) == 0 && world.WeatherSnowAt(x, y + 1, z) < 2)) y--;
			if (y < lo || Math.Abs(y + 1 - player.Pos.Y) > 20) continue;
			if (deep ? world.SkyExposure(x, y + 1, z, null) == 0 && world.LightAt(x, y + 1, z) == 0 : SpotLight(x, y + 1, z) < 0.25f) return new Vector3(x + 0.5f, y + 1, z + 0.5f);
		}
		return null;
	}
	// damage a mob without knocking it back (burning in daylight); it still drops its loot when it dies
	void HurtMob(Mob m, int n)
	{
		if (m.Dead > 0) return;
		m.Hurt = 0.3f; m.Health -= n;
		if (m.Health <= 0) MobDies(m);
	}
	void MobDies(Mob m)
	{
		m.Dead = 0.001f;
		if (m.T.Cow) CowDrops(m);
		if (m.T.Animal && m.Baby > 0) return;   // (an animal's young drop nothing; one a bear caught leaves only its Feathers: the bear ate the rest)
		foreach (var (id, lo, hi, chance) in m.T.Drops)
			if ((!m.Eaten || id == Feather) && rnd.NextDouble() < chance) for (int n = lo + rnd.Next(hi - lo + 1); n > 0; n--) drops.Add(id, m.X, m.Y + 0.5f, m.Z);
	}
	bool MobBlocked(Mob m, float x, float y, float z)
	{
		int x0 = (int)MathF.Floor(x - m.Half), x1 = (int)MathF.Floor(x + m.Half - 1e-6f), z0 = (int)MathF.Floor(z - m.Half), z1 = (int)MathF.Floor(z + m.Half - 1e-6f);
		int y0 = (int)MathF.Floor(y), y1 = (int)MathF.Floor(y + m.Height - 1e-6f);
		for (int yy = y0; yy <= y1; yy++) for (int zz = z0; zz <= z1; zz++) for (int xx = x0; xx <= x1; xx++) if (world.MobSolid(xx, yy, zz)) return true;   // (Beta 0.1.7.0: wading through worked-out snow)
		return false;
	}
	// a mob's voice from where it stands: fades out by ~28 blocks
	void MobGrowl(Mob m)
	{
		float d = new Vector3(m.X - player.Pos.X, m.Y - player.Pos.Y, m.Z - player.Pos.Z).Length();
		float vol = 0.85f * MathF.Pow(Math.Max(0, 1 - d / 28), 1.5f) * m.T.Growl switch { "hrr" => 0.8f, "moo" => 0.7f, "cluck" or "quack" => 0.6f, "bleat" => 0.7f, "grunt" => 0.8f, _ => 1 };
		Sound.I?.PlayAt(m.T.Growl, new Vector3(m.X, m.Y + m.Height * 0.8f, m.Z), vol);
	}
	// a block broke or was placed: curious mobs that can hear it go and check it out (newest sound wins)
	void MobNoise(int x, int y, int z)
	{
		foreach (var m in mobList)
		{
			if (!m.T.Curious || m.Dead > 0) continue;
			float d = new Vector3(m.X - x - 0.5f, m.Y - y, m.Z - z - 0.5f).Length();
			if (d < m.T.Hearing) m.Goal = ("noise", x + 0.5f, y, z + 0.5f, 6 + d * 0.6f);
		}
	}
	(string, float, float, float, float)? NearestTorchGoal(Mob m, float range)
	{
		(string, float, float, float, float)? best = null; float bd = range;
		foreach (long i in world.Torches)
		{
			if (Blocks.B[world.Blocks[i]].Burn == 2) continue;   // (a burnt torch gives no light)
			var (x, y, z) = World.FromIdx(i);
			float d = new Vector3(x + 0.5f - m.X, y - m.Y, z + 0.5f - m.Z).Length();
			if (d < bd) { bd = d; best = ("light", x + 0.5f, y, z + 0.5f, 8 + (float)rnd.NextDouble() * 6); }
		}
		return best;
	}
	// each mob type in turn, up to its limit (on a blood moon night the hostile dark and night spawners' limit is bloodSpawn
	// times as big; bloodOnly: just them, the blood moon night's extra try)
	void SpawnMonsters(bool bloodOnly)
	{
		foreach (var (type, t) in MobTypes)
		{
			if (!models.ContainsKey(type) || (t.Night && sky.SkyDay > 0.3f)) continue;
			if (bloodOnly && !BloodSpawner(t)) continue;
			if (mobList.Count(m => m.Type == type) < SpawnLimit(type, t))
			{
				bool first = mobList.Count == 0;
				if ((t.Dark || t.Deep ? FindDarkSpot(first ? 12 : 24, first ? 30 : 56, t.Deep) : FindMobSpot(first ? 8 : 24, first ? 30 : 56)) is { } s) SpawnMob(type, s.X, s.Y, s.Z);
			}
		}
	}
	bool BloodSpawner(MobType t) => sky.BloodHere && t.Hostile && (t.Dark || t.Night);
	int SpawnLimit(string type, MobType t) => t.Max * (BloodSpawner(t) ? Nums.N.SKYEVENTS.bloodSpawn : 1);
	// (Beta 0.1.6.3) an animal settles during a total solar eclipse's totality, where the sun was up
	bool Settled(Mob m) => sky.Totality && (world.Lazy ? sky.PlainDayAt(true, m.Z, World.WZ) : sky.PlainDay) > 0.3f;
	static float Turn(float from, float to) => MathF.Atan2(MathF.Sin(to - from), MathF.Cos(to - from));

	void UpdateMobs(float dt)
	{
		// keep a few around you: spawn out of the way, forget ones that wandered far off
		bool canSpawn = dirty.Count == 0 && !HasArg("--nomobs") && !netClient;   // (a joined game shows the host's mobs)
		if ((mobSpawnTimer -= dt) <= 0 && canSpawn)
		{
			mobSpawnTimer = 3; bloodHalfDone = false;
			if (models.ContainsKey("cow")) SpawnCows();
			SpawnAnimals();
			SpawnMonsters(false);
		}
		// (Beta 0.1.6.3) a blood moon night: the hostile monsters that spawn in the dark get a second try halfway through
		else if (sky.BloodHere && !bloodHalfDone && mobSpawnTimer <= 1.5f && canSpawn) { bloodHalfDone = true; BloodTries++; SpawnMonsters(true); }
		var P = player.Pos;
		foreach (var m in mobList.ToArray())
		{
			var t = m.T; float ox = m.X, oz = m.Z;
			if (m.Dead > 0)
			{   // tips over, then disappears
				m.Dead += dt;
				m.Root.Rotation = new Vector3(0, m.Yaw, Math.Min(1, m.Dead / 0.35f) * MathF.PI / 2);
				if (m.Dead > 0.9f) { RemoveMob(m); continue; }
			}
			else if (netClient)
			{   // joined game: glide toward where the host's game says it is
				float a = Math.Min(1, dt * 10);
				m.X += (m.Tx - m.X) * a; m.Y += (m.Ty - m.Y) * a; m.Z += (m.Tz - m.Z) * a;
				m.Yaw += Turn(m.Yaw, m.Tyaw) * a;
			}
			else if (MathF.Sqrt((m.X - P.X) * (m.X - P.X) + (m.Z - P.Z) * (m.Z - P.Z)) > MobRange(t) && !NearAFriend(m))
			{   // past the render distance from everyone: forgotten, except cows, which just wait where they are, unseen
				// (they're saved with the world)
				if (t.Cow || t.Animal) { m.Root.Visible = false; continue; }
				RemoveMob(m); continue;
			}
			else
			{
				m.Root.Visible = true;   // (a cow back within the render distance)
				// wander: stand around, then walk somewhere for a bit. After being hit, run away from you.
				m.Timer -= dt;
				m.AttackCool = Math.Max(0, m.AttackCool - dt);
				if (t.Animal) AnimalAlert(m, dt);   // (running from a bear, a deer from you, a bear guarding its cubs: see Main.Animals.cs)
				float pdist = MathF.Sqrt((m.X - P.X) * (m.X - P.X) + (m.Z - P.Z) * (m.Z - P.Z));
				// (a boar or bear you've angered comes at you like a hostile mob, in survival)
				bool hunting = (t.Hostile || m.Angry > 0) && inv.Survival && !dead && !player.Flying && pdist < (t.Sight > 0 ? t.Sight : 24) && Math.Abs(P.Y - m.Y) < 6;
				m.Backing = false;
				// a Gloomling: fades away when someone holding a lit torch comes near (it drops nothing)
				if (t.Snuffer && m.Fade == 0 && TorchBearerNear(new Vector3(m.X, m.Y + 0.5f, m.Z), GloomFadeRange)) StartFade(m);
				var snuff = t.Snuffer && m.Fade == 0 && m.Flee <= 0 ? SnuffGoal(m, dt) : null;
				if (m.Fade > 0) m.Walking = false;
				else if (m.Stare > 0)
				{   // stands still and turns to look at you
					m.Stare -= dt; m.Walking = false; m.Grazing = 0;
					float toward = MathF.Atan2(m.X - P.X, m.Z - P.Z);
					m.Yaw += Turn(m.Yaw, toward) * Math.Min(1, dt * 5); m.TurnTo = m.Yaw;
				}
				else if (hunting && t.Thrower)
				{   // a Skeleton: faces you, keeps between Near and Far blocks away, and throws a Rock whenever it can see you
					float toward = MathF.Atan2(m.X - P.X, m.Z - P.Z);
					m.Yaw += Turn(m.Yaw, toward) * Math.Min(1, dt * 6); m.TurnTo = m.Yaw; m.Flee = 0;
					m.Backing = pdist < t.Near;
					m.Walking = pdist > t.Far || m.Backing;
					if (m.ThrowCool < 0) m.ThrowCool = 1 + (float)rnd.NextDouble();
					m.ThrowCool -= dt;
					if (m.ThrowCool <= 0 && m.ThrowT == 0 && SeesPlayer(m)) { m.ThrowT = 0.001f; m.ThrowCool = 2.2f + (float)rnd.NextDouble() * 1.3f; }
				}
				else if (snuff is { } sn)
				{   // a Gloomling with a torch to put out: creep over to it, then reach up and snuff it out a stage at a time
					float gd = MathF.Sqrt((sn.x + 0.5f - m.X) * (sn.x + 0.5f - m.X) + (sn.z + 0.5f - m.Z) * (sn.z + 0.5f - m.Z));
					float toward = MathF.Atan2(m.X - sn.x - 0.5f, m.Z - sn.z - 0.5f);
					m.Yaw += Turn(m.Yaw, toward) * Math.Min(1, dt * 4); m.TurnTo = m.Yaw;
					if (gd < 1.2f)
					{
						m.Walking = false;
						if (m.Swing <= 0) m.Swing = 0.35f;   // (reaching for it)
						if ((m.Snuffing += dt) >= 1.5f)
						{
							m.Snuffing = 0;
							var b = Blocks.B[world.GetBlock(sn.x, sn.y, sn.z)];
							world.SetNatural(sn.x, sn.y, sn.z, Blocks.WithSnow(Blocks.TorchVariant(b.Wi, b.Count, b.Burn + 1), b.Snowed));
						}
					}
					else { m.Walking = true; m.Snuffing = 0; }
				}
				else if (hunting)
				{   // hostile, survival only: walk straight at you and hit you when in reach
					m.Walking = true; m.Flee = 0;
					float toward = MathF.Atan2(m.X - P.X, m.Z - P.Z);
					m.Yaw += Turn(m.Yaw, toward) * Math.Min(1, dt * 6); m.TurnTo = m.Yaw;
					// (only when it's really next to you: about level with you, with nothing solid in between, so one in a cave under you or behind a wall can't hit you)
					if (pdist < t.Reach && Math.Abs(P.Y - m.Y) < 1.5f && m.AttackCool <= 0 && SeesPlayer(m)) { m.AttackCool = 1; m.Swing = 0.35f; HurtPlayer(MobDamage(m), new Vector3(m.X, m.Y, m.Z)); }
				}
				else if (t.Curious && m.Flee <= 0 && (m.Goal != null || (m.GoalCheck -= dt) <= 0))
				{   // curious: heads for the last noise heard, otherwise the nearest torch
					if (m.Goal == null) { m.GoalCheck = 1 + (float)rnd.NextDouble(); m.Goal = NearestTorchGoal(m, t.LightRange); }
					if (m.Goal is { } g)
					{
						g.time -= dt; m.Goal = g;
						float gd = MathF.Sqrt((g.x - m.X) * (g.x - m.X) + (g.z - m.Z) * (g.z - m.Z));
						if (g.time <= 0 || (g.kind == "noise" && gd < 1.5f)) { m.Goal = null; m.Walking = false; m.Timer = 1 + (float)rnd.NextDouble() * 2; }
						else if (gd < (g.kind == "light" ? 2.5f : 1.5f)) { m.Walking = false; m.Timer = 0.5f; }   // made it: hang around the light
						else { m.Walking = true; float toward = MathF.Atan2(m.X - g.x, m.Z - g.z); m.Yaw += Turn(m.Yaw, toward) * Math.Min(1, dt * 4); m.TurnTo = m.Yaw; }
					}
				}
				else if (m.Flee > 0)
				{
					m.Flee -= dt; m.Walking = true;
					var from = m.FleeFrom is { Dead: 0 } fb ? new Vector3(fb.X, fb.Y, fb.Z) : P;   // (from you, or from a bear)
					float away = MathF.Atan2(-(m.X - from.X), -(m.Z - from.Z));
					m.Yaw += Turn(m.Yaw, away) * Math.Min(1, dt * 6);
				}
				else if (t.Cow && CowThink(m, dt)) { }   // (grazing, going to a mate, a calf following: see Main.Cows.cs)
				else if (t.Animal && AnimalThink(m, dt)) { }   // (foraging, hunting, going to a mate, the young following, a duck keeping to the water)
				else if (!t.Cow && !t.Animal && ShelterThink(m, dt)) { }   // (Beta 0.1.6.2: Dan the chocolate man sheltering from the weather)
				else if (m.Timer <= 0)
				{
					if (!m.Walking) { m.Walking = true; m.Timer = 1.5f + (float)rnd.NextDouble() * 4; m.TurnTo = m.Yaw + ((float)rnd.NextDouble() - 0.5f) * MathF.PI * 1.6f; }
					else { m.Walking = false; m.Timer = 1 + (float)rnd.NextDouble() * 5; }
				}
				if (m.Walking && m.Flee <= 0 && m.TurnTo is { } tt) m.Yaw += Turn(m.Yaw, tt) * Math.Min(1, dt * 3);
				float sp = m.Walking ? t.Speed * (m.Flee > 0 ? 2.4f : hunting ? 1.6f : m.Chase ? 1.5f : 1) * (hunting && pdist < t.Reach * 0.7f ? 0 : 1) * (m.Backing ? -0.6f : 1) : 0;
				float tvx = -MathF.Sin(m.Yaw) * sp, tvz = -MathF.Cos(m.Yaw) * sp;   // the front of the model is its north side
				if (sp != 0 && world.Weather != null) { float sf = MobStorm(m, tvx, tvz); tvx *= sf; tvz *= sf; }   // (Beta 0.1.6.2: storms slow it walking into the wind)
				float acc = Math.Min(1, dt * (m.OnGround ? 10 : 2));
				m.Vx += (tvx - m.Vx) * acc; m.Vz += (tvz - m.Vz) * acc;
				// hop up one-block steps; turn around at anything taller
				if (m.Bumped && m.OnGround)
				{
					int fx = (int)MathF.Floor(m.X - MathF.Sin(m.Yaw) * (m.Half + 0.3f)), fz = (int)MathF.Floor(m.Z - MathF.Cos(m.Yaw) * (m.Half + 0.3f)), fy = (int)MathF.Floor(m.Y);
					if (world.MobSolid(fx, fy, fz) && !Blocks.IsFence(world.GetBlock(fx, fy, fz)) && !world.MobSolid(fx, fy + 1, fz) && !world.MobSolid(fx, fy + 2, fz)) m.Vy = 7.5f;   // (never onto a fence)
					else if (m.Flee <= 0) m.TurnTo = m.Yaw + MathF.PI * (0.6f + (float)rnd.NextDouble() * 0.8f);
				}
			}
			// falling, swimming and bumping into blocks (in a joined game the host's game does this)
			if (!netClient) {
			int riverMid = m.Type == "duck" ? 0 : world.GetBlock((int)MathF.Floor(m.X), (int)MathF.Floor(m.Y + 0.5f), (int)MathF.Floor(m.Z));   // (0.1.5.5: rivers carry mobs, not ducks: the water where the swim test looks)
			if (riverMid == Blocks.FallingWater) m.Vy = -3;   // (down falling water at 3 a second)
			else if (player.WaterAt(m.X, m.Y + 0.5f, m.Z)) { m.Vy += (2 - m.Vy) * Math.Min(1, dt * 3); if (m.Bumped && !(m.Type == "duck" && !m.Ashore)) m.Vy = 5; }   // float up, paddle out over edges (a duck stays in, unless it's coming to you for food)
			else m.Vy = Math.Max(-40, m.Vy - 28 * dt);
			ox = m.X; oz = m.Z; m.OnGround = false; m.Bumped = false;
			int steps = Math.Max(1, (int)MathF.Ceiling(Math.Max(Math.Abs(m.Vx), Math.Max(Math.Abs(m.Vy), Math.Abs(m.Vz))) * dt / 0.3f));
			for (int s = 0; s < steps; s++)
			{
				if (m.Vx != 0) { float b = m.X; m.X += m.Vx * dt / steps; if (MobBlocked(m, m.X, m.Y, m.Z)) { m.X = b; m.Bumped = true; m.Vx = 0; } }
				if (m.Vz != 0) { float b = m.Z; m.Z += m.Vz * dt / steps; if (MobBlocked(m, m.X, m.Y, m.Z)) { m.Z = b; m.Bumped = true; m.Vz = 0; } }
				if (m.Vy != 0) { float b = m.Y, v = m.Vy; m.Y += m.Vy * dt / steps; if (MobBlocked(m, m.X, m.Y, m.Z)) { m.Y = b; if (v < 0) m.OnGround = true; m.Vy = 0; } }
			}
			if (Blocks.RiverCurrent(riverMid, out float rcx, out float rcz))
			{   // (0.1.5.5) a river carries it along, after its own walking, through its usual collision
				float b = m.X; m.X += rcx * dt; if (MobBlocked(m, m.X, m.Y, m.Z)) m.X = b;
				b = m.Z; m.Z += rcz * dt; if (MobBlocked(m, m.X, m.Y, m.Z)) m.Z = b;
			}
			if (m.Y < -10) { RemoveMob(m); continue; }
			}
			// walking: legs swing in diagonal pairs while moving
			float moved = MathF.Sqrt((m.X - ox) * (m.X - ox) + (m.Z - oz) * (m.Z - oz));
			if (walkInPlace) moved = dt * 1.5f;   // (test: walk on the spot, to see the walking animation)
			m.Stride += moved * 5.5f;
			m.Walk += ((moved > 0.002f ? 1 : 0) - m.Walk) * Math.Min(1, dt * 8);
			// arms: sway while walking, and a downward swipe when attacking
			m.Swing = Math.Max(0, m.Swing - dt);
			float swipe = m.Swing > 0 ? MathF.Sin((1 - m.Swing / 0.35f) * MathF.PI) * 0.9f : 0;
			// throwing a Rock: the arm winds up over the shoulder, lets go, and follows through forward
			float throwing = 0;
			if (m.ThrowT > 0)
			{
				m.ThrowT += dt;
				float p = m.ThrowT / 0.5f;
				throwing = p < 0.6f ? p / 0.6f : Math.Max(-0.3f, 1 - (p - 0.6f) / 0.4f * 1.3f);
				if (!m.Thrown && p >= 0.6f) { m.Thrown = true; if (!netClient && m.Dead == 0) ThrowRock(m); }
				if (p >= 1) { m.ThrowT = 0; m.Thrown = false; }
			}
			PoseBody(m, dt, swipe, t.Shamble, throwing);
			if (t.Cow || t.Animal) CowShow(m, dt);   // (head down while eating, hearts while happy)
			m.Root.Position = new Vector3(m.X, m.Y, m.Z);
			if (m.Dead == 0) m.Root.Rotation = new Vector3(0, m.Yaw, 0);
			if (t.Growl != null && m.Dead == 0)
			{
				if (m.GrowlIn < 0) m.GrowlIn = 2 + (float)rnd.NextDouble() * 8;
				if ((m.GrowlIn -= dt) <= 0) { m.GrowlIn = (6 + (float)rnd.NextDouble() * 10) * (t.Cow || t.Animal ? 2.5f : 1); MobGrowl(m); }   // (cows and the other animals call less often)
			}
			// lighting: the same as blocks (sky light x time of day, or torch light, whichever is brighter)
			if ((m.LightTimer -= dt) <= 0)
			{
				m.LightTimer = 0.25f;
				int bx = (int)MathF.Floor(m.X), by = (int)MathF.Floor(m.Y + 0.4f), bz = (int)MathF.Floor(m.Z);
				m.Sky = world.SkyExposure(bx, by, bz, null); m.Torch = World.LightCurve(world.LightAt(bx, by, bz));
			}
			var dtint = sky.DayTint; var tc = new Vector3(1, 0.82f, 0.58f) * Math.Max(m.Torch, HeldLightAt(new Vector3(m.X, m.Y + 0.8f, m.Z)));
			var light = new Vector3(Math.Max(dtint.X * m.Sky, tc.X), Math.Max(dtint.Y * m.Sky, tc.Y), Math.Max(dtint.Z * m.Sky, tc.Z));
			// glow: lights himself up, so he shows at full brightness in the dark (fades in as night falls)
			if (t.Glow) { float gl = 1 - sky.LookDay; light = new Vector3(Math.Max(light.X, gl), Math.Max(light.Y, gl), Math.Max(light.Z, gl)); }
			if (t.Faint > 0) light = new Vector3(Math.Max(light.X, t.Faint), Math.Max(light.Y, t.Faint), Math.Max(light.Z, t.Faint));
			// burning: in daylight with open sky straight above its head (and not in water). The host's game does the damage.
			int hx = (int)MathF.Floor(m.X), hz = (int)MathF.Floor(m.Z);
			m.Burning = t.Burns && m.Dead == 0 && (world.Lazy ? sky.SkyDayAt(true, m.Z, World.WZ) : sky.SkyDay) > 0.6f && hx >= 0 && hz >= 0 && hx < World.WX && hz < World.WZ &&
				(int)MathF.Floor(m.Y + m.Height) > world.SkyTop[hz * World.WX + hx] && !player.WaterAt(m.X, m.Y + 0.5f, m.Z)
				&& !WetWeatherAt(m.X, m.Z);   // (Beta 0.1.6.2: rain or snow at its spot puts it out)
			if (m.Burning)
			{
				if (!netClient && (m.BurnIn -= dt) <= 0) { m.BurnIn = 1; HurtMob(m, 1); }
				light = light.Lerp(new Vector3(1, 0.55f, 0.15f), 0.35f + 0.2f * MathF.Sin(Time.GetTicksMsec() / 60f));   // orange flicker
			}
			else m.BurnIn = 1;
			if (m.Hurt > 0) { m.Hurt -= dt; light = light.Lerp(new Vector3(1, 0.15f, 0.1f), 0.6f); }
			foreach (var mat in m.Mats) mat.SetShaderParameter("light", light);
			// fading away (a Gloomling near a lit torch): it drifts up and thins out, then it's gone
			if (m.Fade > 0)
			{
				m.Fade += dt;
				float f = Math.Min(1, m.Fade / GloomFadeTime);
				foreach (var mat in m.Mats) mat.SetShaderParameter("fade", f);
				m.Root.Position = new Vector3(m.X, m.Y + f * 0.6f, m.Z);
				if (f >= 1 && !netClient) RemoveMob(m);
			}
		}
		UpdateRocks(dt);
		UpdateHearts(dt);
	}
	// how close (in blocks) someone holding a lit torch has to come for a Gloomling to fade away, and how long fading takes (seconds)
	static readonly float GloomFadeRange = Nums.Mobs.GLOOM_FADE.range, GloomFadeTime = Nums.Mobs.GLOOM_FADE.time;
	static bool IsLitTorch(int id) => Blocks.IsTorch(id) && (Blocks.B[id].Burn == 0 || Blocks.B[id].Burn == 3);
	// a Gloomling starts fading away
	void StartFade(Mob m) { m.Fade = 0.001f; m.Walking = false; }
	// is anyone (you, or a friend in a game you're hosting) holding a lit torch within r blocks of p?
	bool TorchBearerNear(Vector3 p, float r) =>
		(!dead && (IsLitTorch(inv.Held) || (inv.Survival && IsLitTorch(inv.Id[Inventory.Off0 + inv.OffSel]))) && new Vector3(player.Pos.X - p.X, player.Pos.Y + 1 - p.Y, player.Pos.Z - p.Z).Length() < r) || FriendTorchNear(p, r);
	// the burning torch a Gloomling is heading for, or null. It looks for the nearest one every couple of seconds, and gives up on
	// one it can't get to in time (then wanders for a while).
	(int x, int y, int z, float time)? SnuffGoal(Mob m, float dt)
	{
		if (m.Snuff is { } g)
		{
			var b = Blocks.Get(world.GetBlock(g.x, g.y, g.z));
			g.time -= dt;
			if (b != null && b.Shape == "torch" && b.Burn < 2 && g.time > 0) { m.Snuff = g; return g; }
			m.Snuff = null;
			if (g.time <= 0) { m.SnuffCheck = 8; return null; }   // (couldn't reach it)
		}
		if ((m.SnuffCheck -= dt) > 0) return null;
		m.SnuffCheck = 2;
		float bd = 20;
		foreach (long i in world.Torches)
		{
			if (Blocks.B[world.Blocks[i]].Burn >= 2) continue;   // (lit or smoldering only: not burnt, and not an Ever Torch)
			var (x, y, z) = World.FromIdx(i);
			float d = new Vector3(x + 0.5f - m.X, y - m.Y, z + 0.5f - m.Z).Length();
			if (d < bd) { bd = d; m.Snuff = (x, y, z, 25); }
		}
		return m.Snuff;
	}
	// can this mob see you? (nothing solid on the line from its eyes to yours)
	bool SeesPlayer(Mob m)
	{
		var o = new Vector3(m.X, m.Y + m.Height * 0.85f, m.Z); var d = player.Pos + new Vector3(0, 1.5f, 0) - o;
		int n = (int)MathF.Ceiling(d.Length() / 0.3f);
		for (int k = 1; k < n; k++) { var q = o + d * k / n; if (world.Solid((int)MathF.Floor(q.X), (int)MathF.Floor(q.Y), (int)MathF.Floor(q.Z))) return false; }
		return true;
	}

	// ---- Thrown things: Rocks (Skeletons) and Snowballs (players). They fly in an arc; the host's game moves them. ----
	// A Rock that hits you hurts, one that hits a block breaks. A Snowball bursts on whatever it hits and knocks mobs
	// and players back a little, doing no harm. In the air each is its flat item picture, always facing you.
	public class Rock { public int K, Damage, Item = Blocks.Rock; public string Owner; public Vector3 P, V, T; public float Age, LightTimer, Sky = 1, Torch; public MeshInstance3D Mesh; public ShaderMaterial Mat; }
	readonly List<Rock> rocks = new();
	int rockCount;
	const float RockGravity = 20, SnowballSpeed = 22, SnowballPush = 4, SnowballLift = 3;
	static QuadMesh rockMesh;
	float throwCool, lastThrow = -9;   // (lastThrow: when you last threw, by the game clock)
	Rock MakeRock(Vector3 at, int item = Blocks.Rock)
	{
		itemShader ??= GD.Load<Shader>("res://src/item.gdshader");
		var mat = new ShaderMaterial { Shader = itemShader }; mat.SetShaderParameter("tex", Atlas.IconTexture(item));
		var mi = new MeshInstance3D { Mesh = rockMesh ??= new QuadMesh { Size = Vector2.One * 0.35f }, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Position = at };
		mobRoot.AddChild(mi);
		var r = new Rock { K = ++rockCount, P = at, T = at, Item = item, Mesh = mi, Mat = mat };
		rocks.Add(r);
		return r;
	}
	void RemoveRock(Rock r) { r.Mesh.QueueFree(); rocks.Remove(r); }
	// a sound from a spot in the world (throws, splats): fades out by ~24 blocks
	void SoundAt(string name, Vector3 at, float loud = 1, string ch = "block")
	{
		float d = at.DistanceTo(player.EyePos), vol = loud * MathF.Pow(Math.Max(0, 1 - d / 24), 1.5f);
		if (vol > 0.01f) Sound.I?.PlayAt(name, at, vol, ch);
	}
	void ThrowRock(Mob m)
	{
		// from its right hand, aimed where you'll be when it gets there, a little off at random
		var h = new Vector3(m.X - MathF.Cos(m.Yaw) * 0.3f, m.Y + m.Height * 0.85f, m.Z + MathF.Sin(m.Yaw) * 0.3f);
		var P = player.Pos;
		float dist = new Vector2(P.X - h.X, P.Z - h.Z).Length(), T = Math.Min(1.3f, Math.Max(0.35f, dist / 14));
		float tx = P.X + player.Vel.X * T * 0.6f + ((float)rnd.NextDouble() - 0.5f) * 0.8f, tz = P.Z + player.Vel.Z * T * 0.6f + ((float)rnd.NextDouble() - 0.5f) * 0.8f, ty = P.Y + 1.1f;
		var r = MakeRock(h);
		r.Damage = MobDamage(m);
		r.V = new Vector3((tx - h.X) / T, (ty - h.Y) / T + 0.5f * RockGravity * T, (tz - h.Z) / T);
		SoundAt("throw", h, 0.7f, "mob");
	}
	// right-click holding a Snowball: throw it where you're looking
	bool ThrowSnowball()
	{
		if (inv.Held != Blocks.Snowball) return false;
		if (dead || throwCool > 0) return true;
		throwCool = 0.25f; lastThrow = Now;
		var dir = player.LookDir; var at = player.EyePos + dir * 0.4f; var v = dir * SnowballSpeed;
		if (netClient) hostConn?.Send(new Dictionary<string, object> { ["t"] = "throw", ["id"] = Blocks.Snowball, ["x"] = at.X, ["y"] = at.Y, ["z"] = at.Z, ["vx"] = v.X, ["vy"] = v.Y, ["vz"] = v.Z });
		else AddSnowball(at, v, "host");
		Sound.I?.Throw(); SwingHand(); inv.UseOne();
		return true;
	}
	void AddSnowball(Vector3 at, Vector3 v, string owner)
	{
		var r = MakeRock(at, Blocks.Snowball); r.V = v; r.Owner = owner;
		if (owner != "host") SoundAt("throw", at, 0.7f, "mob");
	}
	// a Snowball bursts: everyone sees the puff and hears the splat
	void EndSnowball(Rock r)
	{
		Splat(r.P);
		foreach (var (_, f) in friends) f.conn.Send(new Dictionary<string, object> { ["t"] = "splat", ["x"] = R2(r.P.X), ["y"] = R2(r.P.Y), ["z"] = R2(r.P.Z) });
		RemoveRock(r);
	}
	void Splat(Vector3 at) { SoundAt("splat", at); SnowPuff(at); }
	// knocked by a Snowball: pushed the way it was flying, and lifted a little
	void Knock(Vector3 v)
	{
		var h = new Vector2(v.X, v.Z); if (h.Length() > 0) h = h.Normalized() * SnowballPush;
		player.Vel.X += h.X; player.Vel.Z += h.Y; player.Vel.Y = Math.Max(player.Vel.Y, SnowballLift);
	}
	// the puff of snow: little white squares flying out, falling and fading (lit and hazed like everything else)
	class Bit { public Vector3 P, V; public float Age; public MeshInstance3D Mesh; public ShaderMaterial Mat; }
	readonly List<Bit> bits = new();
	void SnowPuff(Vector3 at)
	{
		for (int i = 0; i < 8; i++)
		{
			var d = new Vector3((float)rnd.NextDouble() - 0.5f, (float)rnd.NextDouble() * 0.8f, (float)rnd.NextDouble() - 0.5f).Normalized() * 1.5f;
			var (mi, mat) = Sprite(null, default, new Vector3(0.95f, 0.97f, 1f), 0.08f, at);
			bits.Add(new Bit { P = at, V = d, Mesh = mi, Mat = mat });
		}
	}
	void UpdateBits(float dt)
	{
		foreach (var b in bits.ToArray())
		{
			b.Age += dt;
			if (b.Age >= 0.4f) { b.Mesh.QueueFree(); bits.Remove(b); continue; }
			b.V.Y -= 10 * dt; b.P += b.V * dt; b.Mesh.Position = b.P;
			b.Mat.SetShaderParameter("alpha", 1 - b.Age / 0.4f);
		}
	}
	// is a flying thing inside a standing body (feet at f)?
	static bool InBody(Vector3 p, Vector3 f, float half, float height) => Math.Abs(p.X - f.X) < half && Math.Abs(p.Z - f.Z) < half && p.Y > f.Y && p.Y < f.Y + height;
	void UpdateRocks(float dt)
	{
		throwCool -= dt;
		UpdateBits(dt);
		foreach (var r in rocks.ToArray())
		{
			r.Age += dt;
			if (netClient) r.P += (r.T - r.P) * Math.Min(1, dt * 12);   // a joined game: the host's game moves them
			else
			{
				r.V.Y -= RockGravity * dt; r.P += r.V * dt;
				bool snow = r.Item == Blocks.Snowball;
				if (r.Age > 5 || r.P.Y < -10) { if (snow) EndSnowball(r); else RemoveRock(r); continue; }
				var P = player.Pos;
				bool fresh = r.Age < 0.3f;   // (a Snowball can't hit whoever threw it as it leaves their hand)
				if (!dead && !(snow && fresh && r.Owner == "host") && InBody(r.P, P, 0.45f, 1.85f))
				{
					if (snow) { Knock(r.V); EndSnowball(r); }
					else { HurtPlayer(r.Damage > 0 ? r.Damage : MobTypes["skeleton"].Damage, r.P - r.V); RemoveRock(r); }
					continue;
				}
				if (snow)
				{
					bool hit = false;
					foreach (var (id, f) in friends)
						if (others.TryGetValue(id, out var o) && !(fresh && r.Owner == id) && InBody(r.P, new Vector3(o.X, o.Y, o.Z), 0.45f, 1.85f))
						{ f.conn.Send(new Dictionary<string, object> { ["t"] = "knock", ["vx"] = R2(r.V.X), ["vz"] = R2(r.V.Z) }); hit = true; break; }
					if (!hit)
						foreach (var m in mobList)
							if (m.Dead == 0 && InBody(r.P, new Vector3(m.X, m.Y, m.Z), m.Half + 0.1f, m.Height))
							{
								var h = new Vector2(r.V.X, r.V.Z); if (h.Length() > 0) h = h.Normalized() * SnowballPush;
								m.Vx += h.X; m.Vz += h.Y; m.Vy = Math.Max(m.Vy, SnowballLift);
								hit = true; break;
							}
					if (hit) { EndSnowball(r); continue; }
				}
				if (world.Solid((int)MathF.Floor(r.P.X), (int)MathF.Floor(r.P.Y), (int)MathF.Floor(r.P.Z)))
				{
					if (snow) EndSnowball(r);
					else { if (r.P.DistanceTo(P) < 16) Sound.I?.Place(Blocks.RockBlock); RemoveRock(r); }   // (a clack, if you're close enough to hear it)
					continue;
				}
			}
			r.Mesh.Position = r.P;
			if (cam != null) r.Mesh.GlobalBasis = cam.GlobalBasis;   // (always facing you)
			if ((r.LightTimer -= dt) <= 0)
			{
				r.LightTimer = 0.2f;
				int bx = (int)MathF.Floor(r.P.X), by = (int)MathF.Floor(r.P.Y), bz = (int)MathF.Floor(r.P.Z);
				r.Sky = world.SkyExposure(bx, by, bz, null); r.Torch = World.LightCurve(world.LightAt(bx, by, bz));
			}
			var dtint = sky.DayTint; var tc = new Vector3(1, 0.82f, 0.58f) * Math.Max(r.Torch, HeldLightAt(r.P));
			r.Mat.SetShaderParameter("light", new Vector3(Math.Max(dtint.X * r.Sky, tc.X), Math.Max(dtint.Y * r.Sky, tc.Y), Math.Max(dtint.Z * r.Sky, tc.Z)));
		}
	}
	// distance along the look ray to a mob's box, or infinity
	static float RayToMob(Vector3 o, Vector3 d, Mob m, float max)
	{
		var lo = new Vector3(m.X - m.Half, m.Y, m.Z - m.Half); var hi = new Vector3(m.X + m.Half, m.Y + m.Height, m.Z + m.Half);
		float t0 = 0, t1 = max;
		for (int a = 0; a < 3; a++)
		{
			if (Math.Abs(d[a]) < 1e-9f) { if (o[a] < lo[a] || o[a] > hi[a]) return float.PositiveInfinity; continue; }
			float ta = (lo[a] - o[a]) / d[a], tb = (hi[a] - o[a]) / d[a];
			if (ta > tb) (ta, tb) = (tb, ta);
			t0 = Math.Max(t0, ta); t1 = Math.Min(t1, tb);
			if (t0 > t1) return float.PositiveInfinity;
		}
		return t0;
	}
	Mob MobInSights(float max = 4)
	{
		var o = cam.GlobalPosition; var d = -cam.GlobalBasis.Z;
		Mob best = null; float bt = float.PositiveInfinity;
		foreach (var m in mobList) { if (m.Dead > 0) continue; float t = RayToMob(o, d, m, max); if (t < bt) { bt = t; best = m; } }
		if (best == null) return null;
		// a block in the way wins
		if (player.Raycast() is { } h && new Vector3(h.X + 0.5f - o.X, h.Y + 0.5f - o.Y, h.Z + 0.5f - o.Z).Length() - 0.5f < bt) return null;
		return best;
	}
	// from: who hit it (you, or another player in a hosted game); it gets knocked away from them
	void HitMob(Mob m, Vector3? from = null)
	{
		if (netClient) { hostConn?.Send(new Dictionary<string, object> { ["t"] = "hit", ["k"] = m.K }); m.Hurt = 0.3f; return; }   // joined game: the host's game does the rest
		var P = from ?? player.Pos;
		float d = MathF.Sqrt((m.X - P.X) * (m.X - P.X) + (m.Z - P.Z) * (m.Z - P.Z)); if (d == 0) d = 1;
		m.Vx = (m.X - P.X) / d * 6; m.Vz = (m.Z - P.Z) / d * 6; m.Vy = 5;
		int dmg = from == null ? Blocks.Get(inv.Held)?.Damage ?? 0 : 0;   // a sword (or axe) hits harder; friends' hits count as 1
		m.Hurt = 0.3f; m.Health -= dmg > 0 ? dmg : 1;
		// peaceful mobs run off; hostile ones don't back down. A grown boar or bear you hit turns on you (survival: see Main.Animals.cs)
		if (m.T.A is { angerTime: > 0 } an && m.Baby <= 0 && from == null && inv.Survival) { m.Angry = an.angerTime; m.Flee = 0; }
		else if (!m.T.Hostile) { m.Flee = 4; m.FleeFrom = null; }
		if (m.T.Growl != null) { MobGrowl(m); m.GrowlIn = 4 + (float)rnd.NextDouble() * 6; }
		if (m.Health <= 0) MobDies(m);
	}
}
