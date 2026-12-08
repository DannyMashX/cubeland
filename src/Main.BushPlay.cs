using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Cubeland;

// (testing, Beta 0.1.8.0) --bushplay: berry bushes in play, by rules draft 2/3: planted where they may go; the day's stage shown
// through See (ripe on a ripe day); picked (berries 1-3, the picked list, leafy after, nothing the second time); broken by hand
// (ripe: berries; leafy: nothing) and with a Hoe (the bush); a bush losing its ground; the bramble's slowing (not flying) and the
// prickly pear's quarter hearts (0, 1, 3 after 0.6, 1.2, 3.2 s; again from 0 after stepping out; none in Creative, armour no help);
// the sections drawn again at the day's turn. Run in a new Rolling hills world, with or without --survival:
//   --seed=777 --size=512 --short --play --nomobs --bushplay   (headless)
public partial class Main
{
	bool bushPlayed;
	void BushPlayTick()
	{
		if (bushPlayed || menuOpen || world?.Weather == null || shotTimer < 0.5f) return;
		bushPlayed = true; BushPlay().ContinueWith(t => { GD.Print("BUSHPLAY ERROR " + t.Exception); GetTree().Quit(); }, TaskContinuationOptions.OnlyOnFaulted);
	}
	async Task BushPlay()
	{
		int passed = 0, failed = 0; bool surv = inv.Survival;
		void Check(string what, bool ok) { GD.Print((ok ? "PASS " : "FAIL ") + what); if (ok) passed++; else failed++; }
		void Say(string s) => GD.Print("BUSHPLAY " + s);
		async Task Wait(float sec) => await ToSignal(GetTree().CreateTimer(sec), SceneTreeTimer.SignalName.Timeout);
		void End() { Say($"done: {passed} passed, {failed} failed ({(surv ? "Survival" : "Creative")})"); GetTree().Quit(); }
		void Fill(int x0, int x1, int y0, int y1, int z0, int z1, int id) { for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) for (int z = z0; z <= z1; z++) world.SetBlock(x, y, z, id); }
		void ClearDrops() { foreach (var d in drops.All.ToArray()) drops.Remove(d); }
		int Dropped(int id) => drops.All.Count(d => d.Id == id);
		void AimAt(Vector3 eye, Vector3 at)
		{
			player.Pos = eye - new Vector3(0, Player.Eye, 0); player.Vel = Vector3.Zero; player.Flying = true;
			var d = (at - eye).Normalized(); player.Pitch = MathF.Asin(Math.Clamp(d.Y, -0.9999f, 0.9999f)); player.Yaw = MathF.Atan2(-d.X, -d.Z);
		}
		void Down(int x, int y, int z) => AimAt(new Vector3(x + 0.5f, y + 2.8f, z + 0.5f), new Vector3(x + 0.5f, y + 0.5f, z + 0.5f));
		void Hold(int id) { inv.SetSlot(0, id, id == 0 ? 0 : 8); SelectSlot(0); }
		void Day(long d) { sky.Clock = d * Sky.DayLength + 30; world.BushTick(d); }
		int Leafy(int k) => Bushes.Id(k, 1);
		if (!Locked) Lock();

		// ---- the ground: stone at y 150 (x, z 200-239), air over it; Dirt, Peat and Sand patches ----
		const int Y = 150;
		Fill(200, 239, Y - 1, Y, 200, 239, Blocks.Stone); Fill(200, 239, Y + 1, Y + 6, 200, 239, 0);   // (two deep: Dirt and Sand need something under them)
		Fill(204, 212, Y, Y, 204, 206, Blocks.Dirt); world.SetBlock(220, Y, 220, Blocks.Peat); world.SetBlock(222, Y, 220, Blocks.Sand);
		world.SetBlock(224, Y, 220, Blocks.Sand);
		await Wait(0.3f);

		// ---- planting ----
		bool Plant(int kind, int x, int z) { Hold(Leafy(kind)); Down(x, Y, z); Place(); return world.GetBlock(x, Y + 1, z) == Leafy(kind); }
		Check("a Blueberry Bush planted on Dirt", Plant(0, 205, 205));
		Check("not on Stone", !Plant(0, 230, 230));
		Check("a Blueberry Bush on Peat", Plant(0, 220, 220));
		Check("not on Sand", !Plant(0, 222, 220));
		Check("a Prickly Pear on Sand", Plant(Main.PricklyPear, 224, 220));
		foreach (int x in new[] { 207, 209, 211 }) Plant(0, x, 205);
		Check("the stored block is the leafy one (5062)", world.GetBlock(205, Y + 1, 205) == 5062);

		// ---- the day the blueberries at (205-211, 205) are all ripe ----
		long D = -1; int[] xs = { 205, 207, 209, 211 };
		for (long d = 24; d < 200 && D < 0; d++) { Day(d); if (xs.All(x => world.See(x, Y + 1, 205) == Bushes.Id(0, 3))) D = d; }
		if (D < 0) { Check("a day the blueberries are ripe (none in days 24-199)", false); End(); return; }
		Day(D); Say($"Rolling hills seed {world.Gen.Seed}: the blueberries at x 205-211, z 205 are ripe on day {D}");
		Check("shown ripe through See on that day (5064); the stored block stays leafy", world.See(205, Y + 1, 205) == 5064 && world.GetBlock(205, Y + 1, 205) == 5062);
		long iA = World.Idx(205, Y + 1, 205);

		// ---- picking ----
		ClearDrops(); Hold(0); Down(205, Y + 1, 205); Place();
		int got = Dropped(World.BerryItem(0));
		Check($"picked: {(surv ? $"{got} Blueberries (1-3)" : "nothing given (Creative)")}, on the picked list with day {D}, shown leafy after",
			(surv ? got is >= 1 and <= 3 : got == 0) && world.Picked.TryGetValue(iA, out long pd) && pd == D && world.See(205, Y + 1, 205) == Leafy(0));
		ClearDrops(); Place();
		Check("picking it again does nothing", Dropped(World.BerryItem(0)) == 0 && world.GetBlock(205, Y + 1, 205) == Leafy(0));

		// ---- breaking ----
		ClearDrops(); Down(205, Y + 1, 205); Break();
		Check("a picked (leafy) bush broken by hand: nothing, and it's gone", Dropped(World.BerryItem(0)) == 0 && Dropped(Leafy(0)) == 0 && world.GetBlock(205, Y + 1, 205) == 0);
		Check("its picked entry stays", world.Picked.ContainsKey(iA));
		ClearDrops(); Down(207, Y + 1, 205); Break(); got = Dropped(World.BerryItem(0));
		Check($"a ripe bush broken by hand: {(surv ? $"{got} Blueberries (1-3)" : "nothing (Creative)")}, and it's gone",
			(surv ? got is >= 1 and <= 3 : got == 0) && world.GetBlock(207, Y + 1, 205) == 0);
		ClearDrops(); Hold(211); Down(209, Y + 1, 205); Break();
		Check($"with a Hoe: {(surv ? "the bush itself (1 leafy Blueberry Bush)" : "nothing (Creative)")}, no berries",
			Dropped(Leafy(0)) == (surv ? 1 : 0) && Dropped(World.BerryItem(0)) == 0 && world.GetBlock(209, Y + 1, 205) == 0);
		ClearDrops(); world.SetBlock(211, Y, 205, 0); world.DropTorchesAround(211, Y, 205, DropFor); got = Dropped(World.BerryItem(0));
		Check($"a ripe bush losing its ground: {(surv ? $"{got} Blueberries (1-3)" : "nothing (Creative)")}, and it's gone",
			(surv ? got is >= 1 and <= 3 : got == 0) && world.GetBlock(211, Y + 1, 205) == 0);
		Hold(0);

		// ---- the bramble and the prickly pear ----
		Plant(Main.Bramble, 205, 205);   // (the Blackberry Bramble, on the Dirt the picked bush stood on)
		void Stand(int x, int z, bool fly) { player.Pos = new Vector3(x + 0.5f, Y + 1, z + 0.5f); player.Vel = Vector3.Zero; player.Flying = fly; }
		Stand(205, 205, false); BushTouch(0.1f); float inB = player.BushSlow;
		Stand(205, 205, true); BushTouch(0.1f); float flyB = player.BushSlow;
		Stand(215, 215, false); BushTouch(0.1f); float outB = player.BushSlow;
		Check($"walking in a bramble: x {inB}; flying: x {flyB}; out of it: x {outB}", inB == 0.7f && flyB == 1 && outB == 1);
		health = MaxHealth; int[] lost = new int[3]; float t = 0;
		Stand(224, 220, false); prickle = 0;
		for (int n = 1; n <= 16; n++) { BushTouch(0.2f); t += 0.2f; if (n == 3) lost[0] = MaxHealth - health; if (n == 6) lost[1] = MaxHealth - health; }
		lost[2] = MaxHealth - health;
		Stand(215, 215, false); BushTouch(0.2f); Stand(224, 220, false); for (int n = 0; n < 3; n++) BushTouch(0.2f);
		int after = MaxHealth - health;
		Check($"in a prickly pear: {lost[0]}, {lost[1]}, {lost[2]} quarter hearts after 0.6, 1.2, 3.2 s; stepping out and back for 0.6 s: {after - lost[2]} more" +
			(surv ? "" : " (Creative: none)"), surv ? lost[0] == 0 && lost[1] == 1 && lost[2] == 3 && after == 3 : lost.All(l => l == 0) && after == 0);
		health = MaxHealth; Stand(215, 215, false); BushTouch(0.1f);

		// ---- the day's turn: the sections drawn with bushes are drawn again ----
		Down(220, Y + 1, 220); await Wait(1.0f);
		int key = World.ChunkKey(220 / World.CS, (Y + 1) / World.CS, 220 / World.CS);
		bool noted = world.BushSections.ContainsKey(key);
		Day(D + 1); bool cleared = !world.BushSections.ContainsKey(key);
		await Wait(1.0f); bool again = world.BushSections.ContainsKey(key);
		Check($"the section with the Peat bush was noted when drawn ({noted}), let go at the day's turn ({cleared}) and drawn again ({again})", noted && cleared && again);
		Check($"the picked entry still there on day {D + 1}; it runs out 24 days after it was picked", world.Picked.ContainsKey(iA));
		Day(D + 24); Check($"on day {D + 24} it's gone", !world.Picked.ContainsKey(iA));
		Check($"spreadFrom was set ({world.SpreadFrom})", world.SpreadFrom >= 0);
		End();
	}
}
