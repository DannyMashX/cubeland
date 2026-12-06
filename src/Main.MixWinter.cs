using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Cubeland;

// (testing, Beta 0.1.7.0) --mixwinter=host / --mixwinter=friend: the joint mixed-multiplayer winter test (MIXWINTER, as the web
// version worded it on 2026-11-30). A Rolling hills 777 world (gen 2, land 7, 192 tall, 512 wide, biome scale 1), Creative, no
// mobs, the eerie roll off; test spot (256, 256), g 63.
//   HOST (a saved world, with --worlds and a scratch APPDATA; no --host, it hosts by itself once its marks are made):
//     --play --nomobs --eerieroll=0 --mixwinter=host --shot=... --stay=2000
//     the TEST BUILD; the clock at minute 921 exactly; the 4 welcome marks by its own winter breaks (W1-W4); then it hosts. Once a
//     friend is in and its first mark is here (5 marks): H1, H2. With all 9 marks: 1 s, then the roof block R broken the Creative
//     way (the edit, then DropTorchesAround); the icicle under it falls here and, through the edit, in the friend's game.
//   FRIEND: --play --nomobs --eerieroll=0 --mixwinter=friend --join=CODE --shot=... --stay=2000
//     once welcomed: F1, F2, F3 by its own winter breaks.
//   Each prints its MIXWINTER lines 3 s after it has all 9 marks and R reads as air; the friend leaves 2 s later, the host 30 s later.
public partial class Main
{
	bool mixWinterOn;
	int mixFalls;
	void MixWinterTick()
	{
		if (mixWinterOn || menuOpen || world?.Weather == null || shotTimer < 0.5f) return;
		mixWinterOn = true;
		string role = OS.GetCmdlineUserArgs().First(a => a.StartsWith("--mixwinter"))["--mixwinter".Length..].TrimStart('=');
		Task t = role == "host" ? MixWinterHost() : role == "friend" ? MixWinterFriend() : null;
		if (t == null) { GD.Print("MIXWINTER: --mixwinter=host or --mixwinter=friend"); GetTree().Quit(); return; }
		t.ContinueWith(e => { GD.Print("MIXWINTER ERROR " + e.Exception); Callable.From(() => GetTree().Quit()).CallDeferred(); }, TaskContinuationOptions.OnlyOnFaulted);
	}

	const int MixX = 256, MixZ = 256;
	static readonly (string name, int x, int y, int z)[] MixSpots = {
		("W1", 256, 69, 256), ("W2", 253, 67, 256), ("W3", 244, 64, 256), ("W4", 244, 63, 256), ("H1", 263, 64, 256), ("H2", 263, 63, 256),
		("F1", 265, 64, 256), ("F2", 265, 63, 256), ("F3", 257, 67, 259), ("R", 259, 68, 257), ("U", 259, 67, 257) };
	async Task MixWait(float sec) => await ToSignal(GetTree().CreateTimer(sec), SceneTreeTimer.SignalName.Timeout);
	long MixMinute => Cubeland.Weather.Minute(sky.Clock);
	int MixMarks => world.WinterMarks().Count();
	void MixCountFalls() { var was = world.IcicleFalls; world.IcicleFalls = (x, y, z) => { mixFalls++; was?.Invoke(x, y, z); }; }
	void MixAim(Vector3 eye, Vector3 at)
	{
		player.Pos = eye - new Vector3(0, Player.Eye, 0); player.Vel = Vector3.Zero; player.Flying = true;
		var d = (at - eye).Normalized(); player.Pitch = MathF.Asin(Math.Clamp(d.Y, -0.9999f, 0.9999f)); player.Yaw = MathF.Atan2(-d.X, -d.Z);
	}
	// a left click's winter break: straight down onto a spot (its snow, then what's under it), or level at an icicle from the side
	void MixBreakDown(int x, int y, int z) { MixAim(new Vector3(x + 0.5f, y + 2.8f, z + 0.5f), new Vector3(x + 0.5f, y, z + 0.5f)); Break(); }
	void MixBreakIcicle(int x, int y, int z, int dx, int dz)
	{
		MixAim(new Vector3(x + 0.5f + 3 * dx, y + 0.75f, z + 0.5f + 3 * dz), new Vector3(x + 0.5f, y + 0.75f, z + 0.5f)); Break();
	}

	async Task MixWinterHost()
	{
		MixCountFalls(); inv.SetSlot(0, 0, 0); SelectSlot(0);
		player.Pos = new Vector3(MixX + 0.5f, player.Pos.Y, MixZ + 0.5f); player.Flying = true;
		var (g, _, _) = WinterTestBuild(MixX, MixZ);
		sky.Clock = 60 * 921; world.WinterNow(MixX, MixZ, 80);
		MixBreakDown(256, 69, 256);           // W1: the snow on the roof's middle
		MixBreakIcicle(253, 67, 256, -1, 0);  // W2: the icicle under the roof's west edge, from the west
		MixBreakDown(244, 64, 256);           // W3: the snow on the sea ice,
		MixBreakDown(244, 64, 256);           // W4: then the ice under it (the same aim: the snow's gone)
		GD.Print($"MIXWINTER host set up: g={g} minute={MixMinute} welcome marks {MixMarks}/4");
		Host();
		while (friends.Count == 0) await MixWait(0.05f);
		GD.Print($"MIXWINTER host: a friend is in at minute {MixMinute}");
		while (MixMarks < 5) await MixWait(0.02f);
		world.WinterNow(MixX, MixZ, 80);
		MixBreakDown(263, 64, 256);           // H1: snow by the wall's west side,
		MixBreakDown(263, 64, 256);           // H2: and the ice under it
		while (MixMarks < 9) await MixWait(0.02f);
		await MixWait(1);
		world.SetBlock(259, 68, 257, 0); world.DropTorchesAround(259, 68, 257, DropFor);   // R, the Creative way
		await MixLines("host");
		await MixWait(30);
		GetTree().Quit();
	}

	async Task MixWinterFriend()
	{
		while (!welcomed) await MixWait(0.02f);
		MixCountFalls(); inv.SetSlot(0, 0, 0); SelectSlot(0);
		GD.Print($"MIXWINTER friend: welcomed at minute {MixMinute} with {MixMarks} marks");
		world.WinterNow(MixX, MixZ, 80);
		MixBreakDown(265, 64, 256);           // F1: snow east of the wall,
		MixBreakDown(265, 64, 256);           // F2: and the ice under it
		MixBreakIcicle(257, 67, 259, 0, 1);   // F3: the icicle under the roof's south edge, from the south
		await MixLines("friend");
		await MixWait(2);
		GetTree().Quit();
	}

	// the lines: 3 s after all 9 marks are here and R reads as air
	async Task MixLines(string role)
	{
		while (MixMarks < 9 || world.GetBlock(259, 68, 257) != 0) await MixWait(0.02f);
		await MixWait(3);
		string P = "MIXWINTER " + role + " ";
		GD.Print(P + "minute=" + MixMinute);
		var ms = world.WinterMarks().OrderBy(m => m.i).ToList();
		GD.Print(P + $"marks={ms.Count} " + string.Join(" ", ms.Select(m => { var (x, y, z) = World.FromIdx(m.i); return $"{x},{y},{z}:{m.k}"; })));
		GD.Print(P + "markminutes " + string.Join(",", ms.Select(m => m.m)));
		double live = sky.Clock;
		foreach (long M in new long[] { 930, 940, 950 })
		{
			sky.Clock = M * 60; world.WinterNow(MixX, MixZ, 80);
			foreach (var l in WinterHashes("mix", MixX, MixZ, M)) GD.Print(P + l);
		}
		sky.Clock = live; world.WinterNow(MixX, MixZ, 80);
		GD.Print(P + "seen " + string.Join(" ", MixSpots.Select(s => $"{s.name}:{world.See(s.x, s.y, s.z)}")));
		GD.Print(P + $"falls={mixFalls} roof={world.GetBlock(259, 68, 257)}");
	}
}
