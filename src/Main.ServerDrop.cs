using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Cubeland;

// (testing, Beta 0.1.7.0) --serverdrop=host / --serverdrop=friend: the joint SERVERDROP test (web's spec, 2026-11-30): a game's own
// link to the multiplayer server lost in a mixed game. The MIXWINTER world (Rolling hills 777, gen 2, land 7, 192 tall, 512 wide,
// Creative, no mobs, eerie roll off) WITHOUT the TEST BUILD.
//   HOST (a saved world; no --host): the clock at minute 921, then it hosts; it closes its own server link 5 s after the first
//     friend is in.   FRIEND (--join=CODE): closes its own 10 s after it's welcomed.
//   60 s after its own drop each puts Stone (host 250,120,250; friend 251,120,250) and digs the weather snow at the top of its
//   column (host 240,240; friend 241,240) by the winter break; then waits (at most 30 s) for both Stones and both marks, 2 s more,
//   and prints its end line. Lines: "closed", the state 2 s and 60 s after the drop, "dug", the state at the end.
public partial class Main
{
	bool serverDropOn;
	void ServerDropTick()
	{
		if (serverDropOn || menuOpen || world?.Weather == null || shotTimer < 0.5f) return;
		serverDropOn = true;
		bool host = OS.GetCmdlineUserArgs().First(a => a.StartsWith("--serverdrop="))[13..] == "host";
		ServerDrop(host).ContinueWith(e => { GD.Print("SERVERDROP ERROR " + e.Exception); Callable.From(() => GetTree().Quit()).CallDeferred(); }, TaskContinuationOptions.OnlyOnFaulted);
	}
	async Task ServerDrop(bool host)
	{
		async Task Wait(float sec) => await ToSignal(GetTree().CreateTimer(sec), SceneTreeTimer.SignalName.Timeout);
		static string Tf(bool b) => b ? "true" : "false";
		string role = host ? "host" : "friend", P = "SERVERDROP " + role + " ";
		inv.SetSlot(0, 0, 0); SelectSlot(0);
		if (host)
		{
			sky.Clock = 60 * 921; world.WinterNow(245, 245, 80); Host();
			while (friends.Count == 0) await Wait(0.02f);
			await Wait(5);
		}
		else { while (!welcomed) await Wait(0.02f); await Wait(10); }
		peer?.TestDropServer();
		GD.Print(P + $"closed 1 server link(s) at minute {MixMinute}");
		bool HasMark(int x, int z) => world.WinterMarks().Any(m => { var (mx, _, mz) = World.FromIdx(m.i); return mx == x && mz == z; });
		bool AllIn() => world.GetBlock(250, 120, 250) == Blocks.Stone && world.GetBlock(251, 120, 250) == Blocks.Stone && HasMark(240, 240) && HasMark(241, 240);
		string State(string when) => P + $"minute={MixMinute} " + (host ? $"friends={friends.Count} hosting={Tf(hosting)}" : $"client={Tf(netClient)} left={Tf(netLeft)}")
			+ $" blocks={world.GetBlock(250, 120, 250)},{world.GetBlock(251, 120, 250)} marks={MixMarks} host-mark={Tf(HasMark(240, 240))} friend-mark={Tf(HasMark(241, 240))}"
			+ $" server={(peer == null ? "none" : peer.ServerState.ToString())} ({when})";
		await Wait(2); GD.Print(State("2 s after"));
		await Wait(58); GD.Print(State("60 s after"));
		world.SetBlock(host ? 250 : 251, 120, 250, Blocks.Stone);
		int cx = host ? 240 : 241;
		world.WinterNow(cx, 240, 80); MixBreakDown(cx, 64, 240);   // (straight down onto the column: its top weather snow)
		var dug = world.WinterMarks().Where(m => { var (mx, _, mz) = World.FromIdx(m.i); return mx == cx && mz == 240; }).Select(m => World.FromIdx(m.i)).ToList();
		GD.Print(P + "dug " + (dug.Count > 0 ? $"{dug[0].Item1},{dug[0].Item2},{dug[0].Item3}" : "nothing"));
		for (float t = 0; t < 30 && !AllIn(); t += 0.05f) await Wait(0.05f);
		await Wait(2); GD.Print(State("end"));
		await Wait(host ? 30 : 2);
		GetTree().Quit();
	}
}
