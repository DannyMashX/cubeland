using System;
using Godot;

namespace Cubeland;

// (Beta 0.1.8.0) Berry bushes you walk into (rules draft 2 (b); the same as the web version): a Blackberry Bramble slows your
// walking to 0.7 while your box overlaps one (any stage; times the wind's slowing; not flying), and a Prickly Pear takes a quarter
// heart for each whole second you're in one (survival; armour doesn't help), counted again from 0 when you step out.
public partial class Main
{
	float prickle;   // (seconds in a Prickly Pear so far)
	public const int Bramble = 3, PricklyPear = 5;   // (Blocks.BushKinds)
	void BushTouch(float dt)
	{
		var p = player.Pos; bool bramble = false, prickly = false;
		for (int y = (int)MathF.Floor(p.Y); y <= (int)MathF.Floor(p.Y + Player.Height); y++)
			for (int z = (int)MathF.Floor(p.Z - Player.Half); z <= (int)MathF.Floor(p.Z + Player.Half); z++)
				for (int x = (int)MathF.Floor(p.X - Player.Half); x <= (int)MathF.Floor(p.X + Player.Half); x++)
				{
					if (!World.Inside(x, y, z)) continue;
					int b = world.GetBlock(x, y, z), k = Bushes.KindOf(b); if (k != Bramble && k != PricklyPear) continue;
					var box = Blocks.B[b].Box ?? new float[] { 0, 0, 0, 1, 1, 1 };   // (its own box: the part you can aim at)
					if (x + box[3] <= p.X - Player.Half || x + box[0] >= p.X + Player.Half || y + box[4] <= p.Y || y + box[1] >= p.Y + Player.Height
						|| z + box[5] <= p.Z - Player.Half || z + box[2] >= p.Z + Player.Half) continue;
					if (k == Bramble) bramble = true; else prickly = true;
				}
		player.BushSlow = bramble && !player.Flying ? 0.7f : 1;
		if (!prickly) { prickle = 0; return; }
		float was = prickle; prickle += dt;
		for (int n = (int)prickle - (int)was; n > 0; n--) HurtPlayer(1, armor: false);
	}
}
