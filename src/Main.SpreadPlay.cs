using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Cubeland;

// (testing, Beta 0.1.8.0) --spreadplay: spread-in in play, in a land 9 Earthlike world in a scratch worlds folder (777, 1024).
// RUN 1 (--spreadplay): once the columns round the start have grown, every listed spot's day is worked out again two ways (the
// game's W and the --spreadtest W: they must agree), and at each check day (D0, D0 + 1, D0 + 30, D0 + 60) every spot is audited:
// none filled before its day, every filled one holds its block (a Mussel Bed may have grown a stage) and is natural, and none whose
// day has come is left unfilled while it fits. A spot due later whose space a player touched (a block put in and taken out) never
// fills; an untouched one due on D0 + 1 fills then, natural. A filled bush is picked; the world is saved: the save holds spreadFrom
// D0 and the picked entry. RUN 2 (--spreadplay=2): the world opened again has the same spreadFrom and picked list.
public partial class Main
{
	bool spreadPlayed;
	void SpreadPlayTick()
	{
		if (spreadPlayed || menuOpen || world?.Weather == null || shotTimer < 0.5f) return;
		spreadPlayed = true; SpreadPlay().ContinueWith(t => { GD.Print("SPREADPLAY ERROR " + t.Exception); GetTree().Quit(); }, TaskContinuationOptions.OnlyOnFaulted);
	}
	async Task SpreadPlay()
	{
		int passed = 0, failed = 0;
		void Check(string what, bool ok) { GD.Print((ok ? "PASS " : "FAIL ") + what); if (ok) passed++; else failed++; }
		void Say(string s) => GD.Print("SPREADPLAY " + s);
		async Task Wait(float sec) => await ToSignal(GetTree().CreateTimer(sec), SceneTreeTimer.SignalName.Timeout);
		void End() { Say($"done: {passed} passed, {failed} failed"); GetTree().Quit(); }
		long seed = world.Gen.Seed;

		if (HasArg("--spreadplay=2"))
		{
			var s = Worlds.LoadSave(current.Id);
			Check($"opened again: spreadFrom {world.SpreadFrom} (saved {s?.SpreadFrom})", s?.SpreadFrom is long sf && world.SpreadFrom == sf);
			var want = s?.Picked ?? Array.Empty<long>();
			Check($"the picked list came back ({world.Picked.Count} entries: {string.Join(" ", world.PickedList())})", want.Length > 0 && world.PickedList().SequenceEqual(want));
			End(); return;
		}

		Check($"a land 9 Earthlike world (land {world.Gen.Land}): spread-in on", world.SpreadOn && world.Gen.Land == 9);
		player.Flying = true; player.Vel = Vector3.Zero;
		if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--spreadat=")) is { } at)
		{   // (--spreadat=X,Z: play there instead, e.g. on a coast, for Mussel Beds and lichen)
			var p = at[11..].Split(','); player.Pos = new Vector3(int.Parse(p[0]) + 0.5f, 400, int.Parse(p[1]) + 0.5f);
		}
		// ---- the columns round the start grown (nothing being drawn, the spot count still for 2 s) ----
		int last = -1, still = 0; ulong t0 = Time.GetTicksMsec();
		while (Time.GetTicksMsec() - t0 < 120000)
		{
			await Wait(1); int n = world.SpreadSpots;
			if (n == last && drawing.Count == 0 && drawn.IsEmpty) { if (++still >= 2) break; } else still = 0;
			last = n;
		}
		await Wait(1);
		long D0 = world.SpreadFrom, today = Sky.DayOf(sky.Clock);
		var lists = world.SpreadLists.ToList();
		Say($"{lists.Count} columns with spots ({grownCols.Count} grown), {world.SpreadSpots} spots; today {today}, spreadFrom {D0}");
		Check($"spreadFrom set to today ({D0})", D0 == today && D0 >= 0);

		// ---- the spots' days: the game's W (world.SpreadW) and --spreadtest's (a SeasonLook of its own) agree ----
		var sl = new SeasonLook(new Weather(seed, 4, World.WX, World.WZ, world.Plan, null), true, World.WZ);
		var memo = new Dictionary<(int, int, long), int>();
		int TestW(int x, int z, long k) { if (!memo.TryGetValue((x, z, k), out int v)) memo[(x, z, k)] = v = sl.BlendAt(x, z, sl.Minute(40 * k)).Ts; return v; }
		var spots = new List<(int col, int j, int x, int y, int z, int id, int under, long day)>();
		int differ = 0;
		foreach (var (k, l) in lists)
			for (int j = 0; j < l.Length; j += 6)
			{
				int x = (int)l[j], y = (int)l[j + 1], z = (int)l[j + 2], id = (int)l[j + 3];
				long a = World.SpreadDay(seed, x, y, z, id, D0, D0 + 60, kk => world.SpreadW(x, z, kk)), b = World.SpreadDay(seed, x, y, z, id, D0, D0 + 60, kk => TestW(x, z, kk));
				if (a != b) { if (differ++ < 5) Say($"day differs at {x},{y},{z} id {id}: game {a}, test {b}"); }
				spots.Add((k, j, x, y, z, id, (int)l[j + 4], a));
			}
		Check($"every spot's day the same with the game's W and the test's ({spots.Count} spots, {differ} differ)", differ == 0 && spots.Count > 0);
		var kinds = spots.GroupBy(s => s.id >= 5061 && s.id <= 5088 ? "bush" : s.id == 3733 ? "milkweed" : World.IsBed(s.id) ? "mussel" : "lichen").Select(g => $"{g.Key} {g.Count()}");
		Say("spots: " + string.Join(", ", kinds));

		bool Done(int k, int j) => world.SpreadLists.FirstOrDefault(e => e.Key == k).Value is { } l && l[j + 5] == -2;
		bool Holds(int x, int y, int z, int id) { int b = world.GetBlock(x, y, z); return b == id || World.IsBed(id) && World.IsBed(b); }
		// every spot at day D: (due, filled, early, wrong, missed)
		(int due, int filled, int bad) Audit(long D, string when)
		{
			int due = 0, filled = 0, early = 0, wrong = 0, missed = 0;
			foreach (var s in spots)
			{
				if (!world.ColumnGrown(s.x >> 4, s.z >> 4)) continue;
				bool isDue = s.day >= 0 && s.day <= D, done = Done(s.col, s.j);
				if (isDue) due++;
				if (done) { filled++; if (!isDue) early++; if (!Holds(s.x, s.y, s.z, s.id) || !world.IsNatural(s.x, s.y, s.z)) { if (wrong++ < 3) Say($"{when}: filled {s.x},{s.y},{s.z} holds {world.GetBlock(s.x, s.y, s.z)} (want {s.id}), natural {world.IsNatural(s.x, s.y, s.z)}"); } }
				else if (isDue && world.SpreadFits(s.x, s.y, s.z, s.id, s.under)) { if (missed++ < 3) Say($"{when}: missed {s.x},{s.y},{s.z} id {s.id} (day {s.day})"); }
			}
			Check($"{when} (day {D}): {due} due, {filled} filled; none early ({early}), every filled one holds its block and is natural ({wrong} not), none due left that fits ({missed})", early == 0 && wrong == 0 && missed == 0);
			return (due, filled, early + wrong + missed);
		}
		async Task ToDay(long d) { sky.Clock = d * Sky.DayLength + 30; await Wait(1.5f); for (int n = 0; n < 20 && world.SpreadRoundOn; n++) await Wait(0.25f); }

		var a0 = Audit(D0, "the first day");
		{   // (the Mussel Beds filled are on the host's tick list)
			var beds = new HashSet<long>(world.BedSpots); var filledBeds = spots.Where(s => World.IsBed(s.id) && Done(s.col, s.j)).ToList();
			if (filledBeds.Count > 0) Check($"the {filledBeds.Count} Mussel Beds filled are on the tick list", filledBeds.All(s => beds.Contains(World.Idx(s.x, s.y, s.z))));
		}
		Check($"some spots filled on the first day ({a0.filled})", a0.filled > 0);
		// ---- a spot due later whose space a player touched; an untouched one due tomorrow ----
		var touched = spots.FirstOrDefault(s => s.day >= D0 + 5 && s.day <= D0 + 20 && !World.IsBed(s.id) && world.GetBlock(s.x, s.y, s.z) == 0 && world.SpreadFits(s.x, s.y, s.z, s.id, s.under));
		var tomorrow = spots.FirstOrDefault(s => s.day == D0 + 1 && world.SpreadFits(s.x, s.y, s.z, s.id, s.under));
		Check($"a spot due on day {touched.day} to touch ({touched.x},{touched.y},{touched.z} id {touched.id}) and an untouched one due on day {tomorrow.day} ({tomorrow.x},{tomorrow.y},{tomorrow.z} id {tomorrow.id})", touched.id > 0 && tomorrow.id > 0);
		if (touched.id > 0) { world.SetBlock(touched.x, touched.y, touched.z, Blocks.Stone); world.SetBlock(touched.x, touched.y, touched.z, 0); }

		await ToDay(D0 + 1);
		Audit(D0 + 1, "the next day");
		if (tomorrow.id > 0) Check($"the untouched spot due today is filled ({world.GetBlock(tomorrow.x, tomorrow.y, tomorrow.z)}), natural ({world.IsNatural(tomorrow.x, tomorrow.y, tomorrow.z)})",
			Holds(tomorrow.x, tomorrow.y, tomorrow.z, tomorrow.id) && world.IsNatural(tomorrow.x, tomorrow.y, tomorrow.z) && Done(tomorrow.col, tomorrow.j));

		await ToDay(D0 + 30);
		var a30 = Audit(D0 + 30, "a month on");
		if (touched.id > 0) Check($"the touched spot (due day {touched.day}) never filled ({world.GetBlock(touched.x, touched.y, touched.z)})", world.GetBlock(touched.x, touched.y, touched.z) == 0 && !Done(touched.col, touched.j));
		int shown = 0;
		foreach (var s in spots.Where(s => s.day >= 0 && s.day <= D0 + 30 && !Done(s.col, s.j) && world.ColumnGrown(s.x >> 4, s.z >> 4)))
			if (shown++ < 12) Say($"due but not filled: {s.x},{s.y},{s.z} id {s.id} day {s.day}: space {world.GetBlock(s.x, s.y, s.z)} natural {world.IsNatural(s.x, s.y, s.z)}, under {world.GetBlock(s.x, s.y - 1, s.z)} (grown {s.under}) natural {world.IsNatural(s.x, s.y - 1, s.z)}");
		Say($"due but not filled a month on: {a30.due - a30.filled}");

		await ToDay(D0 + 60);
		Audit(D0 + 60, "two months on");

		// ---- the save: spreadFrom and a picked bush ----
		var bush = spots.FirstOrDefault(s => Bushes.KindOf(s.id) >= 0 && Done(s.col, s.j));
		if (bush.id > 0) { long i = World.Idx(bush.x, bush.y, bush.z); world.PickBush(i, D0 + 60); }
		bool saved = SaveWorld(true);
		var sv = Worlds.LoadSave(current.Id);
		Check($"saved ({saved}): the save holds spreadFrom {sv?.SpreadFrom} and the picked list ({string.Join(" ", sv?.Picked ?? Array.Empty<long>())})",
			saved && sv?.SpreadFrom == D0 && (bush.id == 0 || sv.Picked != null && sv.Picked.SequenceEqual(new[] { World.Idx(bush.x, bush.y, bush.z), D0 + 60 })));
		End();
	}
}
