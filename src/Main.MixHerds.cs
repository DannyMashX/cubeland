using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Cubeland;

// (testing, Beta 0.1.8.0) --mixherds=host / --mixherds=friend: the joint mixed-multiplayer test for 0.1.7.1 (MIXHERDS, desktop's draft
// 1 with web's two changes, agreed 2026-12-07). Earthlike 777 1024, Creative, no mobs, the eerie roll off; the coast at (104, 104).
// The frame is Stone at y 499 and 500 (x, z 100-108), air over it to y 506, a Stone roof at y 507 (web's fixes: Dirt falls with air
// under it; the cold coast's winter view would show snow over the bushes).
// The part goes by the world's land: PART A in a land 10 world, PART B in a land 9 world.
//   A, HOST (a saved world; it hosts by itself once set up): the frame at y 500 (x, z 100-108) with a pillar at (104, 501, 104) and
//     Guava Bushes P1-P4 at (101, 103, 105, 107; 501; 101) on Dirt (this cold coast ripens no other kind; the guava follows the
//     calendar there); the clock to D (the first day from 24 on all four show ripe); picks P1, then hosts; once a friend is in, picks P3.
//   A, FRIEND: once welcomed and P1 reads as picked: picks P2; breaks the crowded bed at (111, 319, 97); Lichen on the floor at
//     (101, 501, 103), then a stage more; Lichen on the pillar's -x side (103, 501, 104); breaks land 10's lichen at (106, 321, 96)
//     (clicks until it reads as air, at most 3: the winter's snow lies over it, so the first click digs the snow).
//   Both, 3 s after all of it reads as done: MIXHERDS <role> picked / shown / blocks (the host also: natural).
//   B, HOST: the clock at day 0 (spreadFrom 0); hosts; once a friend is in, the clock to day 30 and the day's round to its end.
//   B, FRIEND: waits for day 30.
//   Both, 5 s after that (the friend 8 s): MIXSPREAD <role> cx,cz: x,y,z,id,block ... for the 3 x 3 columns round (6, 6) (the
//   host also: due <n> filled <m>, and how many unfilled due spots fit: 0).
// The friend leaves 2 s after its lines, the host 30 s after its own.
public partial class Main
{
	bool mixHerdsOn;
	void MixHerdsTick()
	{
		if (mixHerdsOn || menuOpen || world?.Weather == null || shotTimer < 0.5f) return;
		string role = OS.GetCmdlineUserArgs().First(a => a.StartsWith("--mixherds"))["--mixherds".Length..].TrimStart('=');
		if (role == "friend" && !welcomed) return;
		mixHerdsOn = true;
		Task t = role == "host" ? (world.Gen.Land >= 10 ? MixHerdsHostA() : MixSpreadHost()) : role == "friend" ? (world.Gen.Land >= 10 ? MixHerdsFriendA() : MixSpreadFriend()) : null;
		if (t == null) { GD.Print("MIXHERDS: --mixherds=host or --mixherds=friend"); GetTree().Quit(); return; }
		t.ContinueWith(e => { GD.Print("MIXHERDS ERROR " + e.Exception); Callable.From(() => GetTree().Quit()).CallDeferred(); }, TaskContinuationOptions.OnlyOnFaulted);
	}
	const int HerdsX = 104, HerdsZ = 104, HerdsY = 500;
	static readonly (int x, int y, int z)[] HerdsBushes = { (101, 501, 101), (103, 501, 101), (105, 501, 101), (107, 501, 101) };
	static readonly (int x, int y, int z)[] HerdsBlocks = { (111, 319, 97), (101, 501, 103), (103, 501, 104), (106, 321, 96) };
	static readonly int[] HerdsWant = { World.Bed0, Blocks.LichenBlock + 1, Blocks.LichenBlock + 8, 0 };
	// to the coast, flying, and on once the columns round it have grown (nothing being drawn for 2 s)
	async Task HerdsToCoast()
	{
		player.Pos = new Vector3(HerdsX + 0.5f, HerdsY + 10, HerdsZ + 0.5f); player.Flying = true; player.Vel = Vector3.Zero;
		ulong t0 = Time.GetTicksMsec(); int still = 0;
		while (Time.GetTicksMsec() - t0 < 120000)
		{
			await MixWait(1);
			bool all = true; for (int cz = 5; cz <= 7; cz++) for (int cx = 5; cx <= 7; cx++) all &= world.ColumnGrown(cx, cz);
			if (all && drawing.Count == 0 && drawn.IsEmpty) { if (++still >= 2) break; } else still = 0;
		}
	}
	// (what an aim hits, for the log)
	string HerdsAimed() => player.Raycast() is { } h ? $"{h.X},{h.Y},{h.Z} seen {h.Id} raw {world.GetBlock(h.X, h.Y, h.Z)} n {h.Nx},{h.Ny},{h.Nz}" : "nothing";
	void HerdsPick(int x, int y, int z) { inv.SetSlot(0, 0, 0); SelectSlot(0); MixAim(new Vector3(x + 0.5f, y + 2.8f, z + 0.5f), new Vector3(x + 0.5f, y + 0.5f, z + 0.5f)); Place(); }
	bool HerdsPicked(int k) => world.Picked.ContainsKey(World.Idx(HerdsBushes[k].x, HerdsBushes[k].y, HerdsBushes[k].z));
	bool HerdsDone() => Enumerable.Range(0, 3).All(HerdsPicked) && Enumerable.Range(0, 4).All(k => world.GetBlock(HerdsBlocks[k].x, HerdsBlocks[k].y, HerdsBlocks[k].z) == HerdsWant[k]);
	async Task HerdsLines(string role)
	{
		ulong t0 = Time.GetTicksMsec();
		while (!HerdsDone() && Time.GetTicksMsec() - t0 < 120000) await MixWait(0.05f);
		await MixWait(3);
		string P = "MIXHERDS " + role + " ";
		var pl = world.PickedList();
		GD.Print(P + "picked: " + string.Join(" ", Enumerable.Range(0, pl.Length / 2).Select(n => $"{pl[2 * n]},{pl[2 * n + 1]}")));
		GD.Print(P + "shown: " + string.Join(" ", HerdsBushes.Select(b => world.See(b.x, b.y, b.z))));
		GD.Print(P + "blocks: " + string.Join(" ", HerdsBlocks.Select(b => world.GetBlock(b.x, b.y, b.z))));
		if (role == "host") GD.Print(P + $"natural: (111,319,97) {world.IsNatural(111, 319, 97).ToString().ToLowerInvariant()}");
	}

	async Task MixHerdsHostA()
	{
		await HerdsToCoast();
		for (int x = 100; x <= 108; x++) for (int z = 100; z <= 108; z++) for (int y = HerdsY - 1; y <= HerdsY + 6; y++) world.SetBlock(x, y, z, 0);
		for (int x = 100; x <= 108; x++) for (int z = 100; z <= 108; z++) { world.SetBlock(x, HerdsY - 1, z, Blocks.Stone); world.SetBlock(x, HerdsY, z, Blocks.Stone); world.SetBlock(x, HerdsY + 7, z, Blocks.Stone); }   // (two deep: the Dirt needs something under it; a roof: no snow on the bushes)
		world.SetBlock(104, HerdsY + 1, 104, Blocks.Stone);
		foreach (var b in HerdsBushes) { world.SetBlock(b.x, HerdsY, b.z, Blocks.Dirt); world.SetBlock(b.x, b.y, b.z, Bushes.Id(Bushes.Guava, 1)); }
		long D = -1;
		for (long d = 24; d < 400 && D < 0; d++) { world.BushTick(d); if (HerdsBushes.All(b => world.See(b.x, b.y, b.z) == Bushes.Id(Bushes.Guava, 3))) D = d; }
		if (D < 0) { GD.Print("MIXHERDS host: no day from 24 to 399 with all four ripe"); GetTree().Quit(); return; }
		sky.Clock = D * Sky.DayLength + 30; world.BushTick(D);
		HerdsPick(HerdsBushes[0].x, HerdsBushes[0].y, HerdsBushes[0].z);   // P1, before hosting: it goes in the welcome
		GD.Print($"MIXHERDS host set up: D={D}, P1 picked {HerdsPicked(0)}");
		Host();
		while (friends.Count == 0) await MixWait(0.05f);
		await MixWait(1);
		GD.Print($"MIXHERDS host: a friend is in on day {Sky.DayOf(sky.Clock)}");
		HerdsPick(HerdsBushes[2].x, HerdsBushes[2].y, HerdsBushes[2].z);   // P3, the host's word reaching a friend
		await HerdsLines("host");
		await MixWait(30);
		GetTree().Quit();
	}
	async Task MixHerdsFriendA()
	{
		GD.Print($"MIXHERDS friend: welcomed on day {Sky.DayOf(sky.Clock)}, land {world.Gen.Land}, picked {world.Picked.Count}");
		await HerdsToCoast();
		ulong t0 = Time.GetTicksMsec();
		while (!HerdsPicked(0) && Time.GetTicksMsec() - t0 < 60000) await MixWait(0.05f);
		GD.Print($"MIXHERDS friend: P1 reads as picked: {HerdsPicked(0)}");
		HerdsPick(HerdsBushes[1].x, HerdsBushes[1].y, HerdsBushes[1].z);   // P2: asks the host
		MixAim(new Vector3(111.5f, 319 + 2.8f, 97.5f), new Vector3(111.5f, 319.05f, 97.5f)); Break();   // the crowded bed
		inv.SetSlot(0, Blocks.LichenBlock, 8); SelectSlot(0);
		MixAim(new Vector3(101.5f, HerdsY + 2.8f, 103.5f), new Vector3(101.5f, HerdsY + 0.5f, 103.5f)); Place();   // on the floor
		Place();   // (aimed at it now: a stage more)
		MixAim(new Vector3(104.5f - 2.3f, HerdsY + 1.5f, 104.5f), new Vector3(104.5f, HerdsY + 1.5f, 104.5f));
		GD.Print($"MIXHERDS friend: aimed at the pillar's -x side: {HerdsAimed()}; the space {world.GetBlock(103, HerdsY + 1, 104)} seen {world.See(103, HerdsY + 1, 104)}");
		Place();   // the pillar's -x side
		inv.SetSlot(0, 0, 0); SelectSlot(0);
		// land 10's overgrown lichen: real clicks until it reads as air, at most 3 (out in the open the winter's snow lies over it, so
		// the first click digs the snow), each logged as seen->raw/seen
		var breaks = new List<string>();
		for (int n = 0; n < 3 && world.GetBlock(106, 321, 96) != 0; n++)
		{
			MixAim(new Vector3(106.5f, 321 + 2.8f, 96.5f), new Vector3(106.5f, 321.03f, 96.5f));
			int seen = world.See(106, 321, 96); Break();
			breaks.Add($"{seen}->{world.GetBlock(106, 321, 96)}/{world.See(106, 321, 96)}");
		}
		GD.Print("MIXHERDS friend: land 10's lichen at 106,321,96, breaks " + string.Join(" ", breaks));
		await HerdsLines("friend");
		await MixWait(2);
		GetTree().Quit();
	}

	// ---- PART B: spread-in reaching a friend ----
	async Task MixSpreadLines(string role)
	{
		string P = "MIXSPREAD " + role + " ";
		var lists = world.SpreadLists.ToDictionary(kv => kv.Key, kv => kv.Value);
		int due = 0, filled = 0, fit = 0; long D0 = world.SpreadFrom, D = Sky.DayOf(sky.Clock);
		for (int cz = 5; cz <= 7; cz++)
			for (int cx = 5; cx <= 7; cx++)
			{
				var s = new List<string>();
				if (lists.TryGetValue(cz * World.NCX + cx, out var l))
					for (int j = 0; j < l.Length; j += 6)
					{
						int x = (int)l[j], y = (int)l[j + 1], z = (int)l[j + 2], id = (int)l[j + 3];
						s.Add($"{x},{y},{z},{id},{world.GetBlock(x, y, z)}");
						if (role != "host") continue;
						long d = World.SpreadDay(world.Gen.Seed, x, y, z, id, D0, D, k => world.SpreadW(x, z, k));
						if (d < 0) continue;
						due++; if (l[j + 5] == -2) filled++; else if (world.SpreadFits(x, y, z, id, (int)l[j + 4])) fit++;
					}
				GD.Print(P + $"{cx},{cz}: " + (s.Count == 0 ? "none" : string.Join(" ", s)));
			}
		if (role == "host") { GD.Print(P + $"due {due} filled {filled}"); GD.Print(P + $"unfilled due spots that fit: {fit}"); }
		await Task.CompletedTask;
	}
	async Task MixSpreadHost()
	{
		await HerdsToCoast();
		GD.Print($"MIXSPREAD host set up: land {world.Gen.Land}, day {Sky.DayOf(sky.Clock)}, spreadFrom {world.SpreadFrom}, {world.SpreadSpots} spots listed");
		Host();
		while (friends.Count == 0) await MixWait(0.05f);
		await MixWait(2);
		sky.Clock = 30 * Sky.DayLength + 30;
		await MixWait(1.5f); ulong t0 = Time.GetTicksMsec();
		while (world.SpreadRoundOn && Time.GetTicksMsec() - t0 < 30000) await MixWait(0.1f);
		await MixWait(5);
		await MixSpreadLines("host");
		await MixWait(30);
		GetTree().Quit();
	}
	async Task MixSpreadFriend()
	{
		GD.Print($"MIXSPREAD friend: welcomed on day {Sky.DayOf(sky.Clock)}, land {world.Gen.Land}");
		await HerdsToCoast();
		ulong t0 = Time.GetTicksMsec();
		while (Sky.DayOf(sky.Clock) < 30 && Time.GetTicksMsec() - t0 < 120000) await MixWait(0.1f);
		await MixWait(8);
		await MixSpreadLines("friend");
		await MixWait(2);
		GetTree().Quit();
	}
}
