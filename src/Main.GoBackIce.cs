using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Cubeland;

// (testing, Beta 0.1.7.0) --gobackice=1 / --gobackice=2,X,Y,Z: going back to 0.1.6.5 with a placed Icicle (web's GBI test, desktop side).
// run 1 (0.1.7.0): Stone at X,Y+1,Z, an Icicle placed under it at X,Y,Z, Glass beside it at X+1,Y,Z; slot 1 five Icicles, slot 2 Glass,
// the offhand three Icicles; saves. run 2 (0.1.7.0 again, after 0.1.6.5 has played and saved it): what is at those spots and in the
// slots, then saves again. Each prints what it sees and what its save holds.
public partial class Main
{
	bool goBackIceOn;
	void GoBackIceTick()
	{
		if (goBackIceOn || menuOpen || world == null || shotTimer < 0.5f) return;
		goBackIceOn = true;
		GoBackIce(OS.GetCmdlineUserArgs().First(a => a.StartsWith("--gobackice="))[12..]).ContinueWith(e => { GD.Print("GOBACKICE ERROR " + e.Exception); Callable.From(() => GetTree().Quit()).CallDeferred(); }, TaskContinuationOptions.OnlyOnFaulted);
	}
	async Task GoBackIce(string arg)
	{
		async Task Wait(float sec) => await ToSignal(GetTree().CreateTimer(sec), SceneTreeTimer.SignalName.Timeout);
		static string Name(int id) => id == 0 ? "air" : id == World.Icicle ? "Icicle" : id == Blocks.Stone ? "Stone" : id == Blocks.Glass ? "Glass" : id.ToString();
		string Slots() => $"slot 1 {Name(inv.Id[0])} x{inv.Count[0]}, slot 2 {Name(inv.Id[1])} x{inv.Count[1]}, offhand {Name(inv.Id[72])} x{inv.Count[72]}";
		bool first = arg == "1";
		player.Flying = true; player.Vel = Vector3.Zero;
		int x, y, z;
		if (first) { x = (int)MathF.Floor(player.Pos.X) + 3; y = 150; z = (int)MathF.Floor(player.Pos.Z); }
		else { var p = arg.Split(',').Skip(1).Select(int.Parse).ToArray(); x = p[0]; y = p[1]; z = p[2]; }
		for (float t = 0; t < 20 && !(world.ColumnGrown(x >> 4, z >> 4) && world.ColumnGrown((x + 1) >> 4, z >> 4)); t += 0.1f) await Wait(0.1f);
		await Wait(1);
		if (first)
		{
			world.SetBlock(x, y + 1, z, Blocks.Stone); world.SetBlock(x, y, z, World.Icicle); world.SetBlock(x + 1, y, z, Blocks.Glass);
			inv.SetSlot(0, World.Icicle, 5); inv.SetSlot(1, Blocks.Glass, 1); inv.SetSlot(72, World.Icicle, 3);
			await Wait(1);
		}
		string role = first ? "run 1 (0.1.7.0 makes it)" : "run 3 (0.1.7.0 again)";
		GD.Print($"GOBACKICE {role} {current.Mode} at {x},{y},{z}: icicle spot {Name(world.GetBlock(x, y, z))}, above {Name(world.GetBlock(x, y + 1, z))}, beside {Name(world.GetBlock(x + 1, y, z))}; {Slots()}");
		bool saved = SaveWorld(true);
		var s = Worlds.LoadSave(current.Id);
		GD.Print($"GOBACKICE {role} saved={saved}: saved slots [{string.Join(",", s.Hotbar.Take(3))}] counts [{string.Join(",", s.Counts.Take(3))}], offhand {s.Hotbar[72]} x{s.Counts[72]}; Icicles in the saved land {s.Ids.Count(i => i == World.Icicle)}");
		await Wait(1);
		GetTree().Quit();
	}
}
