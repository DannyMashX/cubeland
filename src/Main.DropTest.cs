using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Cubeland;

// (testing, Beta 0.1.7.0) --droptest=host (with --host, in a saved world) / --droptest=friend (with --join=CODE): the link to the
// multiplayer server lost in play. 3 s after a friend is in (host) or after the welcome (friend), the game closes its OWN link to the
// PeerJS server (as if the server went away); then every 5 s, 12 times, it puts a Stone in its own row (host: x 300-311, y 150,
// z 300; friend: the same at z 302). 70 s after its drop (well past the 30 s a silent friend is dropped after) it prints
//   DROPTEST <role> other=<Stones of the other's row here>/12 linked=<host: friends here | friend: the host's link open, not left>
// The host also waits to be back on the server (Beta 0.1.7.0: it reconnects with the same code) and says when, so a second friend can
// join after the drop (then the host's linked= is 2). The host stays 20 s more; the friend leaves 2 s after printing.
public partial class Main
{
	bool dropTestOn;
	void DropTestTick()
	{
		if (dropTestOn || menuOpen || world == null || shotTimer < 0.5f) return;
		dropTestOn = true;
		string role = OS.GetCmdlineUserArgs().First(a => a.StartsWith("--droptest="))[11..];
		DropTest(role == "host").ContinueWith(e => { GD.Print("DROPTEST ERROR " + e.Exception); Callable.From(() => GetTree().Quit()).CallDeferred(); }, TaskContinuationOptions.OnlyOnFaulted);
	}
	async Task DropTest(bool host)
	{
		async Task Wait(float sec) => await ToSignal(GetTree().CreateTimer(sec), SceneTreeTimer.SignalName.Timeout);
		string role = host ? "host" : "friend";
		if (host) while (friends.Count == 0) await Wait(0.05f);
		else while (!welcomed) await Wait(0.05f);
		await Wait(3);
		var p = peer; p?.TestDropServer();
		GD.Print($"DROPTEST {role}: closed its own link to the server");
		if (host && p != null)
		{   // (Beta 0.1.7.0: the host gets back on the server with the same code; a second friend can join then)
			float t = 0;
			while (p.Open && t < 10) { await Wait(0.05f); t += 0.05f; }
			while (!p.Open && t < 60) { await Wait(0.05f); t += 0.05f; }
			GD.Print(p.Open ? $"DROPTEST host: back on the server {t:0.0} s after the drop, code {netCode}" : "DROPTEST host: NOT back on the server after 60 s");
		}
		int mine = host ? 300 : 302, theirs = host ? 302 : 300;
		for (int k = 0; k < 12; k++) { await Wait(5); world.SetBlock(300 + k, 150, mine, Blocks.Stone); }
		await Wait(10);
		int seen = Enumerable.Range(300, 12).Count(x => world.GetBlock(x, 150, theirs) == Blocks.Stone);
		string linked = host ? $"{friends.Count}" : $"{(hostConn != null && hostConn.IsOpen && !netLeft ? 1 : 0)}";
		GD.Print($"DROPTEST {role} other={seen}/12 linked={linked}");
		await Wait(host ? 20 : 2);
		GetTree().Quit();
	}
}
