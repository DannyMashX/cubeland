using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Cubeland;

// (testing, Beta 0.1.7.0) --winterplay: winter in play, this edition's own play list from the joint winter draft 2 (section 10):
// snow on open ground, under leaves and on them; a drift by a wall (and walking in it); digging snow (Snowballs, the mark, the
// snow back at the next snowfall); a block put into snow; a Snow layer on weather snow; a buried Fern; a snow-logged Torch; a
// frozen pond (stood on, broken: Ice given and the water shown, frozen again when the next day starts; a block put on it);
// icicles under a roof's edges (just where the rule says; broken: nothing given, back the next day; the roof over one broken
// while you stand under it: a quarter heart in Survival, nothing in Creative); placed icicles (where they hang, what knocks them
// off, all year); a thaw; Weather Off and --nowinter. Run in a new Rolling hills world, with or without --survival:
//   --seed=777 --size=512 --short --play --nomobs --winterplay   (headless)
// It builds on a stone platform at y 150 (x, z 200-239), clears the air over it, and picks a winter minute from the weather where
// the platform's cells all have 2+ layers of snow, freeze and drip (and the next snowfall and day start are useful).
public partial class Main
{
	bool winterPlayed;
	void WinterPlayTick()
	{
		if (winterPlayed || menuOpen || world?.Weather == null || shotTimer < 0.5f) return;
		winterPlayed = true; WinterPlay().ContinueWith(t => { GD.Print("WINTERPLAY ERROR " + t.Exception); GetTree().Quit(); }, TaskContinuationOptions.OnlyOnFaulted);
	}
	async Task WinterPlay()
	{
		int passed = 0, failed = 0;
		void Check(string what, bool ok) { GD.Print((ok ? "PASS " : "FAIL ") + what); if (ok) passed++; else failed++; }
		void Say(string s) => GD.Print("WINTERPLAY " + s);
		async Task Wait(float sec) => await ToSignal(GetTree().CreateTimer(sec), SceneTreeTimer.SignalName.Timeout);
		void End() { Say($"done: {passed} passed, {failed} failed ({(inv.Survival ? "Survival" : "Creative")})"); GetTree().Quit(); }
		var w = world.Weather; var wt = world.Wint ?? new Winter(w, world.Plan); bool surv = inv.Survival;
		void Fill(int x0, int x1, int y0, int y1, int z0, int z1, int id) { for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) for (int z = z0; z <= z1; z++) world.SetBlock(x, y, z, id); }
		void ClearDrops() { foreach (var d in drops.All.ToArray()) drops.Remove(d); }
		int Dropped(int id) => drops.All.Count(d => d.Id == id);
		void AimAt(Vector3 eye, Vector3 at)
		{
			player.Pos = eye - new Vector3(0, Player.Eye, 0); player.Vel = Vector3.Zero; player.Flying = true;
			var d = (at - eye).Normalized(); player.Pitch = MathF.Asin(Math.Clamp(d.Y, -0.9999f, 0.9999f)); player.Yaw = MathF.Atan2(-d.X, -d.Z);
		}
		void Down(int x, int y, int z) => AimAt(new Vector3(x + 0.5f, y + 2.8f, z + 0.5f), new Vector3(x + 0.5f, y, z + 0.5f));
		void Up(int x, int y, int z) => AimAt(new Vector3(x + 0.5f, y - 1.4f, z + 0.5f), new Vector3(x + 0.5f, y, z + 0.5f));
		void Hold(int id) { inv.SetSlot(0, id, id == 0 ? 0 : 8); SelectSlot(0); }
		bool Snow(int b) => b >= Blocks.Snow && b < Blocks.SnowBlock;
		int Lay(int b) => Snow(b) ? b - Blocks.Snow + 1 : 0;
		bool Marked(int x, int y, int z, int k) => world.WinterMarks().Any(m => m.i == World.Idx(x, y, z) && m.k == k);

		// ---- the minute: from the weather, cell by cell (5-7 in x and z: the platform's cells and those its snow blends) ----
		const int Len = 2700; int C = w.CellSize;
		var tnOf = new Dictionary<(int, int), long[]>(); var dOf = new Dictionary<(int, int), long[]>();
		for (int cz = 5; cz <= 7; cz++) for (int cx = 5; cx <= 7; cx++)
		{
			var tn = new long[Len]; for (int m = 0; m < Len; m++) tn[m] = w.TnAt(cx, cz, m);
			var d = new long[Len]; long cur = 0; int ccx = cx, ccz = cz;
			for (int m = 0; m < Len; m++) { cur = m == 0 || wt.IsReset(ccx, ccz, m, mm => tn[mm]) ? 0 : wt.Step(ccx, ccz, m, cur); d[m] = cur; }
			tnOf[(cx, cz)] = tn; dOf[(cx, cz)] = d;
		}
		(int, int)[] own = { (6, 6), (7, 6), (6, 7), (7, 7) };
		bool Fr(int cx, int cz, long m) => Winter.Frozen(m, mm => tnOf[(cx, cz)][mm]);
		int Dr(int cx, int cz, long m) => Winter.Drips(m, mm => tnOf[(cx, cz)][mm]);
		bool Deep(long m, long need) => dOf.Values.All(d => d[m] >= need);
		int BaseAt(int x, int z, long m) => wt.Base(x, z, (cx, cz) => dOf.TryGetValue((cx, cz), out var d) ? d[m] : 0);
		bool Falls(int cx, int cz, long m) => w.AtCell(cx, cz, m).Kind is Weather.Snow or Weather.Blizzard;
		long M = -1, M2 = -1, N = -1, S = -1;
		for (long m = 600; m < 2000 && M < 0; m++)
		{
			if (!Deep(m, 512) || !own.All(c => Fr(c.Item1, c.Item2, m) && Dr(c.Item1, c.Item2, m) >= 2)) continue;
			long n = 40 * (m / 40 + 1);
			if (!Deep(n, 256) || !Fr(7, 6, n) || Dr(6, 6, n) < 1) continue;
			long m2 = -1; for (long k = m + 1; k <= m + 300 && m2 < 0; k++) if (Falls(6, 7, k)) m2 = k;
			if (m2 < m + 2 || !Deep(m2, 256)) continue;
			M = m; N = n; M2 = m2;
		}
		if (M < 0) { Check("a winter minute to test at (none found in minutes 600-1999)", false); End(); return; }
		for (long m = M + 200; m < Len && S < 0; m++) if (dOf.Values.All(d => d[m] == 0) && own.All(c => !Fr(c.Item1, c.Item2, m) && Dr(c.Item1, c.Item2, m) == 0)) S = m;
		Say($"Rolling hills seed {world.Gen.Seed}: minute {M} (day {M / 40}), next snowfall over the dig {M2}, next day start {N}, thaw {S}; " +
			$"depth {string.Join(" ", own.Select(c => $"{c.Item1},{c.Item2}={dOf[c][M]}"))}; drips {Dr(6, 6, M)}; way {wt.DriftWay(6, 6)}");
		Check("the test's own step-by-step depth = Winter.Depth (the fold) at the minute", own.All(c => dOf[c][M] == wt.Depth(c.Item1, c.Item2, M)));
		void At(long m) { sky.Clock = m * 60 + 1; world.WinterNow(220, 220, 96); }

		// ---- the platform ----
		player.Pos = new Vector3(220.5f, 152, 220.5f); player.Flying = true; await Wait(0.3f);
		Fill(195, 245, 151, 175, 195, 245, 0);
		Fill(200, 239, 150, 150, 200, 239, Blocks.Stone);
		Fill(204, 208, 154, 154, 204, 208, Blocks.Stone);                     // a roof,
		foreach (var (px, pz) in new[] { (204, 204), (208, 204), (204, 208), (208, 208) }) Fill(px, px, 151, 153, pz, pz, Blocks.Stone);   // on posts
		Fill(214, 214, 151, 153, 214, 222, Blocks.Stone);                     // a wall across the wind
		Fill(224, 226, 149, 149, 204, 206, Blocks.Stone); Fill(224, 226, 150, 150, 204, 206, Blocks.Water);   // a pond
		Fill(230, 234, 155, 155, 230, 234, Blocks.Leaves);                    // a leaf canopy
		int fern = DataKeys.IdOf("fern");
		world.SetBlock(208, 151, 236, fern); world.SetBlock(212, 151, 236, Blocks.Torch);
		At(M); await Wait(0.3f); At(M);

		// ---- snow on the ground ----
		int bad = 0;
		for (int x = 200; x < 240; x++) { int want = Math.Min(7, BaseAt(x, 226, M)); if (Lay(world.See(x, 151, 226)) != want || world.GetBlock(x, 151, 226) != 0) bad++; }
		Check($"open ground: each spot's layers are the rule's (row z 226, 40 spots, {bad} differ), and the real block stays air", bad == 0);
		Check("leaves get 1 layer on them, and 1 under them", world.See(232, 156, 232) == Blocks.Snow && world.See(232, 151, 232) == Blocks.Snow);
		Check("under the roof the ground stays clear; the roof has snow on it", world.See(206, 151, 206) == 0 && Snow(world.See(206, 155, 206)));
		var drift = new[] { 213, 215, 216, 217, 218, 219 }.Select(x => (x, got: Lay(world.See(x, 151, 218)), want: Math.Min(7, BaseAt(x, 218, M) + (x - 214) switch { 1 => 4, 2 => 3, 3 => 2, 4 => 1, _ => 0 }))).ToArray();
		Say("drift by the wall (x got/want): " + string.Join(" ", drift.Select(d => $"{d.x}:{d.got}/{d.want}")));
		Check("the drift on the wall's downwind side is 4, 3, 2, 1 deeper, the upwind side none", drift.All(d => d.got == d.want));
		Check("the Fern is buried (snow shows; the Fern is still there)", Snow(world.See(208, 151, 236)) && world.GetBlock(208, 151, 236) == fern);
		int torch = world.GetBlock(212, 151, 236);
		Check("the Torch shows snow-logged", world.See(212, 151, 236) == Blocks.WithSnow(torch, 1) && Blocks.WithSnow(torch, 1) != torch);
		Check("the pond is ice (all 9), with snow on it, and solid", Enumerable.Range(0, 9).All(k => world.See(224 + k % 3, 150, 204 + k / 3) == Blocks.Ice) && Snow(world.See(225, 151, 205)) && world.Solid(225, 150, 205));

		// ---- icicles: just at the roof's edges, where the rule says ----
		var edges = new List<(int x, int z, int ox, int oz)>();
		for (int k = 205; k <= 207; k++) { edges.Add((204, k, -1, 0)); edges.Add((208, k, 1, 0)); edges.Add((k, 204, 0, -1)); edges.Add((k, 208, 0, 1)); }
		var wantIc = edges.Where(e => wt.IcicleHere(e.x, 153, e.z)).ToList();
		var gotIc = new List<(int, int, int)>();
		for (int x = 200; x < 240; x++) for (int z = 200; z < 240; z++) for (int y = 151; y < 160; y++) if (world.See(x, y, z) == World.Icicle) gotIc.Add((x, y, z));
		Say($"icicles: {gotIc.Count} on the platform, {wantIc.Count} of the roof's 12 edge spots by the rule; stages {string.Join(",", gotIc.Select(i => world.IcicleStage(i.Item1, i.Item2, i.Item3)))}");
		Check("icicles hang under the roof's edges, exactly where the rule puts them", gotIc.Count == wantIc.Count && wantIc.All(e => gotIc.Contains((e.x, 153, e.z))));
		Check($"each is at the stage its drips give ({Math.Min(2, Dr(6, 6, M))})", gotIc.All(i => world.IcicleStage(i.Item1, i.Item2, i.Item3) == Math.Min(2, Dr(6, 6, M))));
		if (wantIc.Count < 2) { Check("2 icicles to test with", false); End(); return; }

		// ---- Weather Off and --nowinter ----
		long Hash() { long h = 17; for (int x = 200; x < 240; x++) for (int z = 200; z < 240; z++) for (int y = 149; y < 160; y++) h = h * 31 + world.See(x, y, z) * 7 + world.IcicleStage(x, y, z); return h; }
		long full = Hash();
		if (settings != null)
		{
			string was = settings.Weather; settings.Weather = "off"; await Wait(0.5f); At(M);
			Check("Weather Off: the same blocks", Hash() == full);
			settings.Weather = was; await Wait(0.2f);
		}
		world.WinterOff = true; world.TickWinter(220, 220, 96, 1e9);
		bool raw = true;
		for (int x = 200; x < 240; x++) for (int z = 200; z < 240; z++) for (int y = 149; y < 160; y++) if (world.See(x, y, z) != world.GetBlock(x, y, z) || world.WorkedOut(x, y, z)) raw = false;
		Check("--nowinter: the land as 0.1.6.5 showed it (every block the real one)", raw);
		world.WinterOff = false; At(M);
		Check("and winter back: the same blocks as before", Hash() == full);

		// ---- walking in the drift, standing on the frozen pond ----
		async Task<float> Stand(float x, float y, float z) { At(M); player.Pos = new Vector3(x, y, z); player.Vel = Vector3.Zero; player.Flying = false; await Wait(1.0f); return player.Pos.Y; }
		float fy = await Stand(215.5f, 153.2f, 218.5f), fwant = 151 + (drift[1].want - 1) / 8f;
		Check($"walking in the drift: you stand in it, one layer sunk (feet {fy:0.000}, want {fwant:0.000})", MathF.Abs(fy - fwant) < 0.01f);
		int pl = Lay(world.See(225, 151, 205)); float py = await Stand(225.5f, 152.6f, 205.5f), pwant = 151 + (pl - 1) / 8f;
		Check($"standing on the frozen pond: on its snow, not in the water (feet {py:0.000}, want {pwant:0.000})", MathF.Abs(py - pwant) < 0.01f);
		At(M);

		// ---- digging snow ----
		ClearDrops(); Hold(0); int dl = Lay(world.See(220, 151, 230));
		Down(220, 151, 230); Break();
		Check($"digging {dl} layers of snow: Snowballs ({Dropped(Blocks.Snowball)}{(surv ? "" : ", none in Creative")}), the spot clear, the real block still air, a snow mark",
			(surv ? Dropped(Blocks.Snowball) > 0 : drops.All.Count == 0) && world.See(220, 151, 230) == 0 && world.GetBlock(220, 151, 230) == 0 && Marked(220, 151, 230, 0));
		// ---- a Snow layer on weather snow: real snow, one deeper than shown ----
		int sl = Lay(world.See(204, 151, 236)); Hold(Blocks.Snow); Down(204, 151, 236); Place(); At(M);
		int slWant = sl + 1 == 8 ? Blocks.SnowBlock : Blocks.Snow + sl;
		Check($"a Snow layer on {sl} layers of weather snow is real snow, {sl + 1} layers (a player change)", world.GetBlock(204, 151, 236) == slWant && world.See(204, 151, 236) == slWant);
		ClearDrops(); Hold(0); Down(204, 151, 236); Break(); At(M);
		Check("digging that real snow leaves a snow mark too: the weather's snow doesn't come straight back", world.GetBlock(204, 151, 236) == 0 && world.See(204, 151, 236) == 0 && Marked(204, 151, 236, 0) && (!surv || Dropped(Blocks.Snowball) > 0));
		// ---- the buried Fern ----
		Hold(Blocks.Stone); Down(208, 151, 236); Place(); At(M);
		Check("a block aimed into a buried Fern's space isn't put down (as into the Fern's space today)", world.GetBlock(208, 151, 236) == fern && world.GetBlock(208, 152, 236) == 0);
		ClearDrops(); Hold(0); Down(208, 151, 236); Break(); At(M);
		Check("digging the snow over the Fern shows the Fern (a snow mark)", world.See(208, 151, 236) == fern && Marked(208, 151, 236, 0) && (!surv || Dropped(Blocks.Snowball) > 0));
		// ---- the snow-logged Torch ----
		ClearDrops(); Down(212, 151, 236); Break(); At(M);
		Check($"breaking the snow-logged Torch takes the Torch out{(surv ? " (given)" : "")}; then the ground's snow shows there", world.GetBlock(212, 151, 236) == 0 && Snow(world.See(212, 151, 236)) && (!surv || drops.All.Count == 1));
		// ---- a block into snow ----
		Hold(Blocks.Stone); Down(236, 151, 236); Place(); bool atOnce = Snow(world.See(236, 152, 236)); At(M);
		Check("a block put into snow goes in like into empty space, and snow lies on it AT ONCE (the next read, before any tick)", world.GetBlock(236, 151, 236) == Blocks.Stone && atOnce && Snow(world.See(236, 152, 236)));

		// ---- the pond: broken, and a block put on it ----
		ClearDrops(); Hold(0); Down(225, 151, 205); Break(); ClearDrops(); Break();
		Check("breaking the ice (under its snow) gives nothing; the water shows; an ice mark",
			drops.All.Count == 0 && world.See(225, 150, 205) == Blocks.Water && !world.Solid(225, 150, 205) && Marked(225, 150, 205, 1));
		Hold(Blocks.Stone); Down(224, 151, 204); Place(); At(M);
		Check("a block put on the frozen pond stays; the water under it, covered, isn't ice now", world.GetBlock(224, 151, 204) == Blocks.Stone && world.See(224, 150, 204) == Blocks.Water);
		// ---- the land's own Ice (a real block: breakable, and like any Ice it gives nothing, as in 0.1.6.5) ----
		world.SetBlock(206, 151, 206, Blocks.Ice); At(M); ClearDrops(); Hold(0); Down(206, 151, 206); Break(); At(M);
		Check("breaking the land's own Ice (a real block) gives nothing, and leaves air",
			drops.All.Count == 0 && world.GetBlock(206, 151, 206) == 0 && world.See(206, 151, 206) == 0);
		// ---- Ice put down by hand (in Survival from a stack), broken: nothing either ----
		Hold(Blocks.Ice); Down(206, 151, 206); Place(); At(M);
		int iy = Enumerable.Range(150, 4).FirstOrDefault(y => world.GetBlock(206, y, 206) == Blocks.Ice, -1);
		ClearDrops(); Hold(0); if (iy > 0) { Down(206, iy, 206); Break(); At(M); }
		Check($"Ice put down by hand (at y {iy}), broken, gives nothing, and leaves air", iy > 0 && drops.All.Count == 0 && world.GetBlock(206, iy, 206) == 0);
		// ---- Glacier Ice and Blue Ice (real blocks, in the Creative menu), broken with a pickaxe: nothing (any snow on top gives its Snowballs) ----
		foreach (int gi in new[] { 3922, 3923 })
		{
			world.SetBlock(206, 151, 206, gi); At(M); ClearDrops(); Hold(650);
			for (int n = 0; n < 3 && world.GetBlock(206, 151, 206) != 0; n++) { Down(206, 151, 206); Break(); At(M); }
			Check($"breaking {Blocks.B[gi].Name} with an Iron Pickaxe gives nothing, and leaves air", Dropped(gi) == 0 && drops.All.All(d => d.Id == Blocks.Snowball) && world.GetBlock(206, 151, 206) == 0);
		}
		Hold(0);

		// ---- an icicle broken ----
		var (ix, iz, iox, ioz) = wantIc[0];
		ClearDrops(); Hold(0); AimAt(new Vector3(ix + 0.5f + 3 * iox, 152.62f, iz + 0.5f + 3 * ioz), new Vector3(ix + 0.5f, 153.7f, iz + 0.5f)); Break();
		Check("breaking an icicle gives nothing; it's gone; an icicle mark", drops.All.Count == 0 && world.See(ix, 153, iz) == 0 && Marked(ix, 153, iz, 2));

		// ---- the roof over an icicle broken while you stand under it ----
		var (jx, jz, _, _) = wantIc[1];
		At(M); health = MaxHealth; if (!Locked) Lock();
		player.Pos = new Vector3(jx + 0.5f, 151, jz + 0.5f); player.Vel = Vector3.Zero; player.Flying = false; ClearDrops();
		world.SetBlock(jx, 154, jz, 0); world.DropTorchesAround(jx, 154, jz, DropFor);
		int falls = falling.Icicles.Count;
		await Wait(1.0f);
		Check($"the roof over an icicle broken: it falls ({falls}) and breaks; you're hurt {(surv ? "a quarter heart" : "not at all (Creative)")} (health {health} of {MaxHealth}); nothing given",
			falls == 1 && falling.Icicles.Count == 0 && health == (surv ? MaxHealth - 1 : MaxHealth) && Dropped(World.Icicle) == 0);
		At(M);
		Check("and with the roof gone it isn't there any more", world.See(jx, 153, jz) == 0);
		world.SetBlock(jx, 154, jz, Blocks.Stone); At(M);
		Check("the roof put back: the icicle hangs there again (no fall)", world.See(jx, 153, jz) == World.Icicle && falling.Icicles.Count == 0);
		health = MaxHealth;

		// ---- placed icicles ----
		Hold(World.Icicle); Up(206, 154, 206); Place(); At(M);
		Check($"an icicle put up under the roof hangs from it (a real block, FULL){(surv ? ", one used" : "")}", world.GetBlock(206, 153, 206) == World.Icicle && world.IcicleStage(206, 153, 206) == 2 && (!surv || inv.CountOf(World.Icicle) == 7));
		Hold(World.Icicle); AimAt(new Vector3(206.5f, 152.62f, 204.5f), new Vector3(205.0f, 152.5f, 204.5f)); Place();
		Check("not against a side with nothing above", world.GetBlock(205, 152, 204) == 0);
		world.Blocks.Set(207, 154, 207, Blocks.Sand); world.WinterTouch(207, 207);
		Hold(World.Icicle); Up(207, 154, 207); Place();
		Check("not under Sand (a block that falls)", world.GetBlock(207, 153, 207) == 0);
		world.Blocks.Set(207, 154, 207, Blocks.Stone); world.WinterTouch(207, 207);
		world.SetBlock(205, 154, 207, Blocks.Leaves); Hold(World.Icicle); Up(205, 154, 207); Place();
		Check("under Leaves, yes", world.GetBlock(205, 153, 207) == World.Icicle);
		world.SetBlock(205, 152, 205, Blocks.Stone); world.SetBlock(205, 153, 205, World.Icicle);
		world.SetBlock(205, 152, 205, 0); world.DropTorchesAround(205, 152, 205, DropFor);
		Check("breaking the block under a placed icicle leaves it hanging", world.GetBlock(205, 153, 205) == World.Icicle);
		ClearDrops(); falls = falling.Icicles.Count;
		player.Pos = new Vector3(210.5f, 151, 210.5f); world.SetBlock(206, 154, 206, 0); world.DropTorchesAround(206, 154, 206, DropFor);
		Check("breaking the block a placed icicle hangs from knocks it off: it falls and breaks, nothing given", world.GetBlock(206, 153, 206) == 0 && falling.Icicles.Count == falls + 1 && Dropped(World.Icicle) == 0);
		world.SetBlock(206, 154, 206, Blocks.Stone); await Wait(1.0f);
		ClearDrops(); Hold(0); Up(205, 154, 207); Break();
		Check("breaking a placed icicle gives nothing", world.GetBlock(205, 153, 207) == 0 && drops.All.Count == 0);
		Hold(0);

		// ---- the marks end by the rule: snow at the next snowfall in its cell, ice and icicles when the next day starts ----
		foreach (long t in new[] { M2 - 1, M2, N }.Distinct().OrderBy(t => t))
		{
			At(t);
			bool snowBack = t >= M2, dayOn = t >= N;
			bool digOk = Marked(220, 151, 230, 0) == !snowBack && (snowBack ? Lay(world.See(220, 151, 230)) == Math.Min(7, BaseAt(220, 230, t)) : world.See(220, 151, 230) == 0);
			bool iceOk = Marked(225, 150, 205, 1) == !dayOn && world.See(225, 150, 205) == (dayOn && Fr(7, 6, t) ? Blocks.Ice : Blocks.Water);
			bool icOk = Marked(ix, 153, iz, 2) == !dayOn && (world.See(ix, 153, iz) == World.Icicle) == (dayOn && Dr(6, 6, t) >= 1 && BaseAt(ix, iz, t) >= 1);
			Check($"minute {t}: the dug snow {(snowBack ? "back (it snowed)" : "still dug")}, the ice {(dayOn ? "frozen again (a new day)" : "still broken")}, the icicle {(dayOn ? "back" : "still gone")}", digOk && iceOk && icOk);
		}

		// ---- a thaw ----
		if (S < 0) Check("a thaw to test with", false);
		else
		{
			At(S); bool clear = true;
			for (int x = 200; x < 240; x++) for (int z = 200; z < 240; z++) for (int y = 149; y < 160; y++) if (world.WorkedOut(x, y, z)) clear = false;
			Check($"a thaw (minute {S}, day {S / 40}): no snow, ice or icicles left; the pond is water", clear && world.See(226, 150, 206) == Blocks.Water);
			Check("the placed icicle stays all year (FULL), and the block on the pond stays", world.GetBlock(205, 153, 205) == World.Icicle && world.IcicleStage(205, 153, 205) == 2
				&& world.GetBlock(224, 151, 204) == Blocks.Stone);
		}
		End();
	}
}
