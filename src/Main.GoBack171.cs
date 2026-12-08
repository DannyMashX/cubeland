using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Cubeland;

// (testing, Beta 0.1.8.0) --goback171=1 / --goback171=3: going back from 0.1.7.1 to 0.1.7.0 (question C; web's goback171, desktop
// side). Both runs fly to the coast at (104, 104) and wait for the columns round it to grow.
// A LAND 10 WORLD: run 1 puts Stone at y 499-500 under x 100-104, z 100-102, Dirt at (101, 500, 101) with a Guava Bush on it, Lichen
// on the Stone at (103, 501, 101); slot 1 five Blueberries, slot 2 three Raw Mussels, slot 3 four Lichen; saves. Run 3 (after the
// released 0.1.7.0 has played and saved the world) looks again and saves. Each prints those spots, the land's own lichen
// (106, 321, 96) and Mussel Bed (111, 319, 97), and the slots.
// A LAND 9 WORLD: run 1 moves the clock to day 30 and lets the day's spread-in round finish; run 3 opens it on the return day, lets
// its round finish, then moves on 5 days and lets that round finish. Each prints spreadFrom and how many listed spots hold their plant.
public partial class Main
{
	bool goBack171On;
	void GoBack171Tick()
	{
		if (goBack171On || menuOpen || world?.Weather == null || shotTimer < 0.5f) return;
		goBack171On = true;
		GoBack171(OS.GetCmdlineUserArgs().First(a => a.StartsWith("--goback171="))[12..] == "1").ContinueWith(e => { GD.Print("GOBACK171 ERROR " + e.Exception); Callable.From(() => GetTree().Quit()).CallDeferred(); }, TaskContinuationOptions.OnlyOnFaulted);
	}
	async Task GoBack171(bool first)
	{
		async Task Wait(float sec) => await ToSignal(GetTree().CreateTimer(sec), SceneTreeTimer.SignalName.Timeout);
		string role = first ? "run 1 (0.1.7.1)" : "run 3 (0.1.7.1 again)";
		void Say(string s) => GD.Print($"GOBACK171 land {world.Gen.Land} {role}: {s}");
		await HerdsToCoast();
		await Wait(1);
		if (world.Gen.Land >= 10)
		{
			if (first)
			{
				for (int x = 100; x <= 104; x++) for (int z = 100; z <= 102; z++) { world.SetBlock(x, 499, z, Blocks.Stone); world.SetBlock(x, 500, z, Blocks.Stone); }
				world.SetBlock(101, 500, 101, Blocks.Dirt); world.SetBlock(101, 501, 101, Bushes.Id(Bushes.Guava, 1));
				world.SetBlock(103, 501, 101, Blocks.LichenBlock);
				inv.SetSlot(0, 727, 5); inv.SetSlot(1, 736, 3); inv.SetSlot(2, Blocks.LichenBlock, 4);
				await Wait(1);
			}
			Say($"guava spot {world.GetBlock(101, 501, 101)} on {world.GetBlock(101, 500, 101)}; placed lichen spot {world.GetBlock(103, 501, 101)}; the land's lichen {world.GetBlock(106, 321, 96)}, its bed {world.GetBlock(111, 319, 97)}; " +
				$"slots {inv.Id[0]} x{inv.Count[0]}, {inv.Id[1]} x{inv.Count[1]}, {inv.Id[2]} x{inv.Count[2]}");
		}
		else
		{
			int Filled() { int n = 0; foreach (var (_, l) in world.SpreadLists) for (int j = 0; j < l.Length; j += 6) { int b = world.GetBlock((int)l[j], (int)l[j + 1], (int)l[j + 2]); if (b == l[j + 3] || World.IsBed(b) && World.IsBed((int)l[j + 3])) n++; } return n; }
			async Task Round() { await Wait(1.5f); ulong t0 = Time.GetTicksMsec(); while (world.SpreadRoundOn && Time.GetTicksMsec() - t0 < 30000) await Wait(0.1f); await Wait(1); }
			if (first) { sky.Clock = 30 * Sky.DayLength + 30; }
			await Round();
			Say($"day {Sky.DayOf(sky.Clock)}, spreadFrom {world.SpreadFrom}: {Filled()} of {world.SpreadSpots} listed spots hold their plant");
			if (!first)
			{
				sky.Clock += 5 * Sky.DayLength; await Round();
				Say($"5 days on, day {Sky.DayOf(sky.Clock)}: {Filled()} of {world.SpreadSpots} listed spots hold their plant");
			}
		}
		Say($"saved={SaveWorld(true)}");
		await Wait(1);
		GetTree().Quit();
	}
}
