using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Cubeland;

// (testing, Beta 0.1.6.2) --weatherplay: the weather in play, in the test layout agreed with the web version, so the two editions'
// INDOORS / FARMLAND / BURNING / SLOW / SHELTER lines can be compared. Run in a new creative Rolling hills world, seed 777, 512
// wide, 192 tall, with no natural mobs (--seed=777 --size=512 --short --nomobs), headless with --fixed-fps 60 so its 10 minutes of
// play go by fast; --weatherout=PATH also writes the lines there. It builds on a stone platform at y 150 (x, z 200-239): a hut
// with a cedar door and a window, a porch, a leaf canopy, a cave roof, a barn roof, two tilled soils and a pen for the bear.
public partial class Main
{
	bool weatherPlayed;
	void WeatherPlayTick()
	{
		if (weatherPlayed || menuOpen || world?.Weather == null || shotTimer < 0.5f) return;
		weatherPlayed = true; _ = WeatherPlay();
	}
	async Task WeatherPlay()
	{
		var lines = new List<string>(); var ic = CultureInfo.InvariantCulture;
		void Out(string s) { GD.Print(s); lines.Add(s); }
		string F4(double v) => v.ToString("F4", ic);
		async Task Wait(float sec) => await ToSignal(GetTree().CreateTimer(sec), SceneTreeTimer.SignalName.Timeout);
		var w = world.Weather;
		void Force(string kind, int r) { ForceWeather(kind + "," + r); world.ForgetSoak(); }
		void Fill(int x0, int x1, int y0, int y1, int z0, int z1, int id) { for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) for (int z = z0; z <= z1; z++) world.SetBlock(x, y, z, id); }
		sky.Clock = 400;   // (noon of day 0)
		// ---- the layout ----
		Fill(195, 245, 151, 175, 195, 245, 0);
		Fill(200, 239, 150, 150, 200, 239, Blocks.Stone);                                       // the platform
		Fill(199, 240, 151, 152, 199, 199, Blocks.Stone); Fill(199, 240, 151, 152, 240, 240, Blocks.Stone);   // its rim
		Fill(199, 199, 151, 152, 199, 240, Blocks.Stone); Fill(240, 240, 151, 152, 199, 240, Blocks.Stone);
		Fill(209, 215, 151, 153, 209, 215, Blocks.Planks); Fill(210, 214, 151, 153, 210, 214, 0);   // the hut: walls,
		Fill(209, 215, 154, 154, 209, 215, Blocks.Planks);                                      // roof,
		world.SetBlock(209, 152, 212, Blocks.Glass);                                            // window,
		int cedar = DataKeys.IdOf("cedar_door");                                                // and door
		void Door(bool open) { world.SetBlock(212, 151, 215, Blocks.DoorState(cedar, 0, 0, open, 0)); world.SetBlock(212, 152, 215, Blocks.DoorState(cedar, 0, 0, open, 1)); }
		Door(false);
		Fill(219, 225, 154, 154, 209, 215, Blocks.Planks); Fill(219, 225, 151, 153, 209, 209, Blocks.Planks);   // the porch
		Fill(230, 234, 155, 155, 210, 214, Blocks.Leaves);                                      // the canopy
		Fill(200, 208, 170, 170, 230, 238, Blocks.Stone);                                       // the cave's roof
		Fill(222, 229, 155, 155, 222, 229, Blocks.Planks);                                      // the barn's roof
		Fill(199, 209, 151, 152, 219, 219, Blocks.Stone); Fill(209, 209, 151, 152, 219, 240, Blocks.Stone);   // the bear's pen
		world.SetBlock(204, 150, 204, Blocks.Tilled); world.SetBlock(211, 150, 211, Blocks.Tilled);   // the soils
		player.Pos = new Vector3(216.5f, 151, 203.5f); player.Vel = Vector3.Zero; player.Flying = false; inv.SetSlot(inv.Selected, 0);
		Out($"DOOR cedar_door shut={Blocks.DoorState(cedar, 0, 0, false, 0)},{Blocks.DoorState(cedar, 0, 0, false, 1)} open={Blocks.DoorState(cedar, 0, 0, true, 0)},{Blocks.DoorState(cedar, 0, 0, true, 1)}");
		await Wait(0.5f);

		// ---- INDOORS <spot> x= y= z= stop= roof= shut= target= ----
		void Indoors(string spot, float x, float z)
		{
			int bx = (int)MathF.Floor(x), bz = (int)MathF.Floor(z), stop = world.RainStop(bx, bz);
			Out($"INDOORS {spot} x={x.ToString("F1", ic)} y=151 z={z.ToString("F1", ic)} stop={stop} roof={(stop > 152 ? 1 : 0)} shut={ShutDirections(bx, bz, 152, 151)} target={F4(IndoorsAt(new Vector3(x, 151, z)))}");
		}
		Indoors("open", 205.5f, 225.5f);
		Indoors("hut_shut", 212.5f, 212.5f);
		Door(true); Indoors("hut_open", 212.5f, 212.5f);
		world.SetBlock(209, 152, 212, 0); Indoors("hut_hole", 212.5f, 212.5f);
		Indoors("porch", 222.5f, 212.5f);
		Indoors("canopy", 232.5f, 212.5f);
		Indoors("cave", 204.5f, 234.5f);
		// (and in play: standing in the hut with the hole, the eased indoors gets to the target)
		player.Pos = new Vector3(212.5f, 151, 212.5f); await Wait(1.6f);
		Out($"INDOORSPLAY hut_hole target={F4(indoorsTarget)} eased={F4(indoors)}");
		player.Pos = new Vector3(216.5f, 151, 203.5f);
		Door(false); world.SetBlock(209, 152, 212, Blocks.Glass);

		// ---- FARMLAND <phase> open= roofed= ----
		foreach (var (kind, r) in new[] { ("rain", 1024), ("clear", 0), ("thunder", 1024), ("snow", 1024) })
		{
			Force(kind, r); await Wait(3);
			Out($"FARMLAND {kind} open={(Blocks.SoilWet(world.GetBlock(204, 150, 204)) ? 1 : 0)} roofed={(Blocks.SoilWet(world.GetBlock(211, 150, 211)) ? 1 : 0)}");
		}

		// ---- BURNING <case> burning= ----
		foreach (var (name, kind, r, x, z) in new[] { ("dry", "clear", 0, 205.5f, 225.5f), ("rain", "rain", 1024, 205.5f, 225.5f), ("snow", "snow", 1024, 205.5f, 225.5f),
			("canopy_dry", "clear", 0, 232.5f, 212.5f), ("canopy_rain", "rain", 1024, 232.5f, 212.5f), ("porch_dry", "clear", 0, 222.5f, 212.5f) })
		{
			Force(kind, r); sky.Clock = 400;
			var z0 = SpawnMob("zombie", x, 151, z); z0.Walking = false; z0.Timer = 1000;
			await Wait(2);
			Out($"BURNING {name} burning={(z0.Burning ? 1 : 0)}");
			RemoveMob(z0);
		}

		// ---- SLOW <case> kind= R= dir= into= indoors= factor= (indoors: the target) ----
		void Slow(string name, string kind, int r, float x, float z, Vector2 dir, bool flying = false)
		{
			Force(kind, r);
			var rd = w.Now(x, z, sky.Clock); var d = dir.Normalized(); float into = IntoWind(d, WindAt(x, z)), ind = IndoorsAt(new Vector3(x, 151, z));
			float f = flying ? 1 : 1 - StormSlow(rd) * (1 - ind) * into;
			Out($"SLOW {name} kind={Weather.Names[rd.Kind]} R={rd.R} dir={dir.X.ToString("0", ic)},{dir.Y.ToString("0", ic)} into={F4(into)} indoors={F4(ind)} factor={F4(f)}");
		}
		var W = new Vector2(-1, 0);
		Slow("sand_w", "sand", 1024, 205.5f, 225.5f, W);
		Slow("sand_e", "sand", 1024, 205.5f, 225.5f, new Vector2(1, 0));
		Slow("sand_n", "sand", 1024, 205.5f, 225.5f, new Vector2(0, -1));
		Slow("sand_nw", "sand", 1024, 205.5f, 225.5f, new Vector2(-1, -1));
		Slow("sand512_w", "sand", 512, 205.5f, 225.5f, W);
		Slow("bliz_w", "blizzard", 1024, 205.5f, 225.5f, W);
		Slow("bliz410_w", "blizzard", 410, 205.5f, 225.5f, W);
		Slow("rain_w", "rain", 1024, 205.5f, 225.5f, W);
		Slow("hut_shut_w", "sand", 1024, 212.5f, 212.5f, W);
		Door(true); world.SetBlock(209, 152, 212, 0);
		Slow("hut_hole_w", "sand", 1024, 212.5f, 212.5f, W);
		Door(false); world.SetBlock(209, 152, 212, Blocks.Glass);
		Slow("flying_w", "sand", 1024, 205.5f, 225.5f, W, true);
		foreach (var (name, x, z) in new[] { ("mob_open_w", 205.5f, 225.5f), ("mob_barn_w", 225.5f, 225.5f) })
		{
			Force("sand", 1024); var cow = SpawnCow(x, 151, z);
			Out($"SLOW {name} kind=sand R=1024 dir=-1,0 factor={F4(MobStorm(cow, -1, 0))}");
			RemoveMob(cow);
		}

		// ---- SHELTER <phase> <type> calling= sheltered= ----
		var starts = new (string type, float x, float z)[] { ("cow", 218.5f, 225.5f), ("chicken", 233.5f, 225.5f), ("deer", 225.5f, 218.5f), ("goat", 225.5f, 233.5f),
			("boar", 219.5f, 219.5f), ("danthechocolateman", 232.5f, 232.5f), ("duck", 219.5f, 232.5f), ("bear", 203.5f, 226.5f) };
		foreach (var (phase, kind, r) in new[] { ("rain1024", "rain", 1024), ("rain400", "rain", 400), ("thunder", "thunder", 1024), ("blizzard", "blizzard", 1024), ("sand", "sand", 1024) })
		{
			Force(kind, r); sky.Clock = 400;
			var ms = new List<Mob>();
			foreach (var (type, x, z) in starts)
			{
				var m = type == "cow" ? SpawnCow(x, 151, z) : type == "danthechocolateman" ? SpawnMob(type, x, 151, z) : SpawnAnimal(type, x, 151, z);
				if (type == "bear") m.HungerIn = 1e6f;   // (fed: it doesn't hunt)
				ms.Add(m);
			}
			await Wait(120);
			foreach (var m in ms)
				Out($"SHELTER {phase} {m.Type} calling={(m.Sheltering ? 1 : 0)} sheltered={(m.Sheltering ? (MobSheltered(m) ? "1" : "0") : "-")}" + (m.Dead > 0 || !mobList.Contains(m) ? " (gone)" : ""));
			foreach (var m in ms) if (mobList.Contains(m)) RemoveMob(m);
		}
		ForceWeather("off");
		Out("WEATHERPLAY done");
		if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--weatherout=")) is { } wo) System.IO.File.WriteAllText(wo[13..], string.Join("\n", lines) + "\n");
		GetTree().Quit();
	}
}
