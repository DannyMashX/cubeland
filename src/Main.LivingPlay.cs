using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Cubeland;

// (testing, Beta 0.1.8.0) --livingplay: lichen and Mussel Beds in play, by rules d1-d3 (the same as the web version), in a land 10
// Earthlike world on the coast (777, 1024, at 104, 104, where land 10 put Mussel Beds):
//   LICHEN (on a stone frame high in the air): put on a floor, a ceiling and a wall, each face from the side clicked; a stage more
//   aimed at it, or at its host's face again; an overgrown patch takes nothing (and uses nothing); a space whose lichen is on another
//   face takes nothing; not on Glass or Leaves, not into Water; broken by hand it gives stage + 1 Lichen; it falls with its Lichen
//   when the block it grows on goes.
//   MUSSEL BEDS: the host's ticks (rolled to always pass) grow beds up to crowded and spread sparse beds only to still, natural sea
//   water 1-8 deep over natural stone, gravel or Sand; a crowded natural bed harvested gives Raw Mussels 1-3 and is left sparse and
//   still natural; a sparse one breaks away to Water with nothing; a bed losing its floor is Water; water a player touched never
//   takes a bed.
//   --earth --land=10 --seed=777 --size=1024 --play --nomobs --livingplay [--survival]   (headless)
public partial class Main
{
	sealed class AlwaysRoll : Random { public AlwaysRoll(int s) : base(s) { } public override double NextDouble() => 0; }
	bool livingPlayed;
	void LivingPlayTick()
	{
		if (livingPlayed || menuOpen || world?.Weather == null || shotTimer < 0.5f) return;
		livingPlayed = true; LivingPlay().ContinueWith(t => { GD.Print("LIVINGPLAY ERROR " + t.Exception); GetTree().Quit(); }, TaskContinuationOptions.OnlyOnFaulted);
	}
	async Task LivingPlay()
	{
		int passed = 0, failed = 0; bool surv = inv.Survival;
		void Check(string what, bool ok) { GD.Print((ok ? "PASS " : "FAIL ") + what); if (ok) passed++; else failed++; }
		void Say(string s) => GD.Print("LIVINGPLAY " + s);
		async Task Wait(float sec) => await ToSignal(GetTree().CreateTimer(sec), SceneTreeTimer.SignalName.Timeout);
		void End() { Say($"done: {passed} passed, {failed} failed ({(surv ? "Survival" : "Creative")})"); GetTree().Quit(); }
		void ClearDrops() { foreach (var d in drops.All.ToArray()) drops.Remove(d); }
		int Dropped(int id) => drops.All.Where(d => d.Id == id).Count();
		void AimAt(Vector3 eye, Vector3 at)
		{
			player.Pos = eye - new Vector3(0, Player.Eye, 0); player.Vel = Vector3.Zero; player.Flying = true;
			var d = (at - eye).Normalized(); player.Pitch = MathF.Asin(Math.Clamp(d.Y, -0.9999f, 0.9999f)); player.Yaw = MathF.Atan2(-d.X, -d.Z);
		}
		void Hold(int id, int n = 8) { inv.SetSlot(0, id, id == 0 ? 0 : n); SelectSlot(0); }
		int HeldCount() => inv.Count[0];
		if (!Locked) Lock();
		Check($"a land 10 Earthlike world (land {world.Gen.Land})", world.Lazy && world.Plan != null && world.Gen.Land >= 10);

		// ---- to the coast: the columns there grown, their beds listed ----
		const int CX = 104, CZ = 104;
		player.Pos = new Vector3(CX + 0.5f, 400, CZ + 0.5f); player.Flying = true; player.Vel = Vector3.Zero;
		ulong t0 = Time.GetTicksMsec(); int last = -1, still = 0;
		while (Time.GetTicksMsec() - t0 < 120000)
		{
			await Wait(1); int n = world.BedCount;
			if (n == last && n > 0 && drawing.Count == 0 && drawn.IsEmpty && world.ColumnGrown(CX >> 4, CZ >> 4)) { if (++still >= 2) break; } else still = 0;
			last = n;
		}
		Say($"{world.BedCount} Mussel Beds listed in {grownCols.Count} grown columns");
		Check("Mussel Beds are on the tick list", world.BedCount > 0);

		// ---- LICHEN: a stone frame at y 500 over the coast (x 100-108, z 100-108) ----
		const int Y = 500; int X0 = CX - 4, Z0 = CZ - 4;
		for (int x = X0; x <= X0 + 8; x++) for (int z = Z0; z <= Z0 + 8; z++) for (int y = Y - 1; y <= Y + 6; y++) world.SetBlock(x, y, z, 0);
		for (int x = X0; x <= X0 + 8; x++) for (int z = Z0; z <= Z0 + 8; z++) world.SetBlock(x, Y, z, Blocks.Stone);   // (the floor)
		world.SetBlock(X0 + 4, Y + 1, Z0 + 4, Blocks.Stone);   // (a pillar: its sides are walls)
		world.SetBlock(X0 + 2, Y + 4, Z0 + 2, Blocks.Stone);   // (a block in the air: its underside is a ceiling)
		world.SetBlock(X0 + 6, Y, Z0 + 6, Blocks.Glass); world.SetBlock(X0 + 6, Y, Z0 + 2, Blocks.Leaves);
		await Wait(0.3f);
		const int L = Blocks.LichenBlock;
		Vector3 C(int x, int y, int z) => new(x + 0.5f, y + 0.5f, z + 0.5f);
		void Down(int x, int y, int z) => AimAt(C(x, y, z) + new Vector3(0, 2.3f, 0), C(x, y, z));   // (from above: its top face)
		// floor: aimed down at the floor's top: face 0, patchy
		Hold(L, 20); Down(X0 + 1, Y, Z0 + 1); Place();   // (20: enough for every patch below)
		Check($"on the floor: Lichen face 0, patchy ({world.GetBlock(X0 + 1, Y + 1, Z0 + 1)}); {(surv ? $"one used ({HeldCount()} left)" : "Creative")}",
			world.GetBlock(X0 + 1, Y + 1, Z0 + 1) == L && (!surv || HeldCount() == 19));
		// a stage more aimed at it, up to overgrown, then nothing (and none used)
		for (int n = 0; n < 3; n++) { Down(X0 + 1, Y + 1, Z0 + 1); Place(); }
		int c3 = HeldCount(); Down(X0 + 1, Y + 1, Z0 + 1); Place();
		Check($"aimed at it: a stage each time up to overgrown ({world.GetBlock(X0 + 1, Y + 1, Z0 + 1)}); overgrown takes nothing and uses nothing ({c3} -> {HeldCount()})",
			world.GetBlock(X0 + 1, Y + 1, Z0 + 1) == L + 3 && HeldCount() == c3);
		// the floor's top again under the patch (the host's face, not the patch): the same face, so a stage more as well (a fresh patch)
		Down(X0 + 3, Y, Z0 + 1); Place();
		lastAim = new Player.Hit { X = X0 + 3, Y = Y, Z = Z0 + 1, Ny = 1, Sub = -1, Id = Blocks.Stone }; PlaceLichen(lastAim);
		Check($"the host's face again with the same face there: a stage more ({world.GetBlock(X0 + 3, Y + 1, Z0 + 1)})", world.GetBlock(X0 + 3, Y + 1, Z0 + 1) == L + 1);
		// wall: the pillar's -x side (aimed from -x): face 2 at x - 1; its +z side: face 5 at z + 1
		int px = X0 + 4, pz = Z0 + 4, py = Y + 1;
		AimAt(C(px, py, pz) + new Vector3(-2.3f, 0, 0), C(px, py, pz)); Place();
		AimAt(C(px, py, pz) + new Vector3(0, 0, 2.3f), C(px, py, pz)); Place();
		Check($"on the pillar's -x side: face 2 at x - 1 ({world.GetBlock(px - 1, py, pz)}); on its +z side: face 5 at z + 1 ({world.GetBlock(px, py, pz + 1)})",
			world.GetBlock(px - 1, py, pz) == L + 8 && world.GetBlock(px, py, pz + 1) == L + 20);
		// ceiling: the block in the air's underside (aimed up): face 1 under it
		AimAt(C(X0 + 2, Y + 4, Z0 + 2) + new Vector3(0, -2.3f, 0), C(X0 + 2, Y + 4, Z0 + 2)); Place();
		Check($"under a block: face 1 ({world.GetBlock(X0 + 2, Y + 3, Z0 + 2)})", world.GetBlock(X0 + 2, Y + 3, Z0 + 2) == L + 4);
		// another face: the floor's top under the face-2 lichen (that space holds face 2): nothing
		int cA = HeldCount(); Down(px - 1, Y, pz); Place();
		Check($"a space whose lichen is on another face takes nothing ({world.GetBlock(px - 1, py, pz)}, {cA} -> {HeldCount()})", world.GetBlock(px - 1, py, pz) == L + 8 && HeldCount() == cA);
		// not on Glass or Leaves, not into Water (Water put on the floor just for this, taken away before it runs)
		Down(X0 + 6, Y, Z0 + 6); Place(); Down(X0 + 6, Y, Z0 + 2); Place();
		world.SetBlock(X0 + 2, Y + 1, Z0 + 6, Blocks.Water); Down(X0 + 2, Y, Z0 + 6); Place();
		Check($"not on Glass ({world.GetBlock(X0 + 6, Y + 1, Z0 + 6)}) or Leaves ({world.GetBlock(X0 + 6, Y + 1, Z0 + 2)}), not into Water ({world.GetBlock(X0 + 2, Y + 1, Z0 + 6)})",
			world.GetBlock(X0 + 6, Y + 1, Z0 + 6) == 0 && world.GetBlock(X0 + 6, Y + 1, Z0 + 2) == 0 && Blocks.IsWater(world.GetBlock(X0 + 2, Y + 1, Z0 + 6)));
		world.SetBlock(X0 + 2, Y + 1, Z0 + 6, 0);
		// broken by hand: stage + 1 Lichen
		ClearDrops(); Hold(0); Down(X0 + 1, Y + 1, Z0 + 1); Break();
		Check($"an overgrown patch broken: {(surv ? $"{Dropped(L)} Lichen (4)" : "nothing (Creative)")}, and it's gone", Dropped(L) == (surv ? 4 : 0) && world.GetBlock(X0 + 1, Y + 1, Z0 + 1) == 0);
		// falls with its Lichen when the block it grows on goes (the pillar: both its wall patches; the ceiling block)
		ClearDrops(); world.SetBlock(px, py, pz, 0); world.DropTorchesAround(px, py, pz, DropFor);
		Check($"the pillar broken: its two wall patches fall ({world.GetBlock(px - 1, py, pz)}, {world.GetBlock(px, py, pz + 1)}){(surv ? $" with {Dropped(L)} Lichen (2)" : "")}",
			world.GetBlock(px - 1, py, pz) == 0 && world.GetBlock(px, py, pz + 1) == 0 && Dropped(L) == (surv ? 2 : 0));
		ClearDrops(); world.SetBlock(X0 + 2, Y + 4, Z0 + 2, 0); world.DropTorchesAround(X0 + 2, Y + 4, Z0 + 2, DropFor);
		Check($"the ceiling block gone: its patch falls ({world.GetBlock(X0 + 2, Y + 3, Z0 + 2)}){(surv ? $" with {Dropped(L)} Lichen (1)" : "")}", world.GetBlock(X0 + 2, Y + 3, Z0 + 2) == 0 && Dropped(L) == (surv ? 1 : 0));
		ClearDrops();

		// ---- MUSSEL BEDS: the ticks (rolled to always pass) ----
		var before = world.BedSpots.ToDictionary(i => i, i => { var (x, y, z) = World.FromIdx(i); return world.GetBlock(x, y, z); });
		var roll = new AlwaysRoll(7);
		for (int n = 0; n < 6; n++) world.MusselTick(roll);
		var after = world.BedSpots.ToDictionary(i => i, i => { var (x, y, z) = World.FromIdx(i); return world.GetBlock(x, y, z); });
		int grew = before.Count(kv => after.TryGetValue(kv.Key, out int b) && b > kv.Value), fresh = 0, badNew = 0, badStage = 0;
		foreach (var (i, id) in after)
		{
			var (x, y, z) = World.FromIdx(i);
			if (!World.IsBed(id) || !world.IsNatural(x, y, z)) badStage++;
			if (before.ContainsKey(i)) continue;
			fresh++;
			int deep = 0; for (int k = y + 1; Blocks.IsWater(world.GetBlock(x, k, z)) && world.GetBlock(x, k, z) == Blocks.Water; k++) deep++;
			int n = world.Plan.N, c = world.Plan.Cell;
			bool ok = EarthCol.SeaBedRock(world.GetBlock(x, y - 1, z)) && world.IsNatural(x, y - 1, z) && deep + 1 <= 8 && world.Plan.Sea[Math.Clamp(z / c, 0, n - 1) * n + Math.Clamp(x / c, 0, n - 1)];
			if (!ok && badNew++ < 3) Say($"a new bed where it shouldn't be: {x},{y},{z} floor {world.GetBlock(x, y - 1, z)} depth {deep + 1}");
		}
		Say($"6 ticks, every roll passing: {before.Count} beds -> {after.Count}; {grew} grew a stage; {fresh} new");
		Check($"beds grew a stage ({grew}) and spread ({fresh} new beds), every one a bed, natural ({badStage} not), every new one in still sea water 1-8 deep over natural rock ({badNew} not)",
			grew > 0 && fresh > 0 && badStage == 0 && badNew == 0);
		Check($"none above crowded", after.Values.All(id => id <= World.Bed2));

		// a crowded natural bed harvested; then the sparse one it leaves broken
		long ci = after.FirstOrDefault(kv => kv.Value == World.Bed2 && world.IsNatural(World.FromIdx(kv.Key).x, World.FromIdx(kv.Key).y, World.FromIdx(kv.Key).z)).Key;
		var (bx, by, bz) = World.FromIdx(ci);
		Check($"a crowded natural bed to harvest at {bx},{by},{bz}", ci != 0 && world.GetBlock(bx, by, bz) == World.Bed2);
		ClearDrops(); BreakBed(new Player.Hit { X = bx, Y = by, Z = bz, Sub = -1, Id = World.Bed2 }, World.Bed2);
		int got = Dropped(Blocks.B[World.Bed2].Drop);
		Check($"harvested: {(surv ? $"{got} Raw Mussels (1-3)" : "nothing (Creative)")}, left sparse ({world.GetBlock(bx, by, bz)}) and still natural ({world.IsNatural(bx, by, bz)})",
			(surv ? got is >= 1 and <= 3 : got == 0) && world.GetBlock(bx, by, bz) == World.Bed0 && world.IsNatural(bx, by, bz));
		ClearDrops(); BreakBed(new Player.Hit { X = bx, Y = by, Z = bz, Sub = -1, Id = World.Bed0 }, World.Bed0);
		Check($"the sparse bed broken: nothing ({drops.All.Count}), and it's Water ({world.GetBlock(bx, by, bz)}), off the tick list", drops.All.Count == 0 && world.GetBlock(bx, by, bz) == Blocks.Water && !world.BedSpots.Contains(ci));
		Check("that water (a player's change now) never takes a bed", !world.BedFits(bx, by, bz));
		// a bed losing its floor
		long fi = world.BedSpots.FirstOrDefault(i => { var (x, y, z) = World.FromIdx(i); return World.Inside(x, y - 1, z) && !Blocks.IsWater(world.GetBlock(x, y - 1, z)); });
		var (fx, fy, fz) = World.FromIdx(fi);
		world.SetBlock(fx, fy - 1, fz, 0); world.DropTorchesAround(fx, fy - 1, fz, DropFor);
		Check($"a bed losing its floor ({fx},{fy},{fz}): Water ({world.GetBlock(fx, fy, fz)}), nothing dropped ({drops.All.Count})", world.GetBlock(fx, fy, fz) == Blocks.Water && drops.All.Count == 0);
		// a natural water spot that takes a bed, and the same spot once a player has touched it
		long wi = -1;
		foreach (long i in world.BedSpots)
		{
			var (x, y, z) = World.FromIdx(i);
			for (int dx = -2; dx <= 2 && wi < 0; dx++) for (int dz = -2; dz <= 2 && wi < 0; dz++) if (world.BedFits(x + dx, y, z + dz)) wi = World.Idx(x + dx, y, z + dz);
			if (wi >= 0) break;
		}
		var (wx, wy, wz) = World.FromIdx(Math.Max(0, wi));
		bool fitsNow = wi >= 0 && world.BedFits(wx, wy, wz);
		if (wi >= 0) { world.SetBlock(wx, wy, wz, Blocks.Stone); world.SetBlock(wx, wy, wz, Blocks.Water); }
		Check($"a natural sea spot by a bed takes one ({fitsNow}); once a player has put a block there and taken it out, it doesn't ({(wi >= 0 && world.BedFits(wx, wy, wz))})", fitsNow && !world.BedFits(wx, wy, wz));
		End();
	}
}
