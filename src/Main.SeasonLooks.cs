using System;
using Godot;

namespace Cubeland;

// (Beta 0.1.6.4) The seasons' looks where you are: once a game minute, the weather cells' shares (SeasonLook.At) round you go into
// a small texture (3 texels a cell: COL, BARE, PALE, LITTER; STRAW, DRY, FROST, Ts; CHERRY, ORANGE, JUNIPER), which the block
// shader blends for each block by its x, z, in whole numbers, as the web version does. The whole world when it's 40 cells or
// fewer across, else 40 x 40 cells round you (moved when you're 6 cells off its middle). On every Weather setting (the seasons run
// anyway). Nothing chunk-sized is rebuilt when a minute turns.
public partial class Main
{
	const int SeasonWindow = 40;
	SeasonLook seasonLook; Image seasonImg; ImageTexture seasonTex; long seasonMinute = long.MinValue; Vector2I seasonAt = new(-1, -1);
	public static bool SeasonsOff;   // (test: --noseasons draws today's looks, to compare)
	bool seasonSpeed; float seasonSlowest;

	// the pictures and colours the shader needs, once the atlas is made
	void SeasonDrawSetUp()
	{
		SeasonsOff = HasArg("--noseasons"); seasonSpeed = HasArg("--seasonspeed");
		var n = Nums.N.SEASONLOOK;
		Vector3 C(string k) { var c = n.colours[k]; return new Vector3(c[0] / 255f, c[1] / 255f, c[2] / 255f); }
		blockMat.SetShaderParameter("season_green", Atlas.GreenTexture);
		blockMat.SetShaderParameter("atlas_rows", Atlas.GpuRows);
		blockMat.SetShaderParameter("season_tiles", new Vector4I(Atlas.BareTile, Atlas.BlossomTile, Atlas.FrostTile, Atlas.LitterTile));
		blockMat.SetShaderParameter("season_flower", Atlas.FlowerLeavesTile);
		blockMat.SetShaderParameter("season_bloom_top", n.bloomTop);
		blockMat.SetShaderParameter("col_red", C("red")); blockMat.SetShaderParameter("col_gold", C("gold")); blockMat.SetShaderParameter("col_brown", C("brown"));
		blockMat.SetShaderParameter("col_pale", C("pale")); blockMat.SetShaderParameter("col_straw", C("straw"));
		blockMat.SetShaderParameter("season_on", false);
	}
	void SeasonLooksTick()
	{
		var w = world?.Weather;
		if (w == null || SeasonsOff) { blockMat.SetShaderParameter("season_on", false); seasonMinute = long.MinValue; return; }
		if (seasonLook == null || seasonLook.W != w) { seasonLook = new SeasonLook(w); seasonMinute = long.MinValue; seasonAt = new(-1, -1); }
		int nx = w.CellsX, nz = w.CellsZ, ww = Math.Min(nx, SeasonWindow), wh = Math.Min(nz, SeasonWindow), C = w.CellSize;
		var p = player.Pos; int pcx = (int)Weather.FDiv((long)Math.Floor(p.X), C), pcz = (int)Weather.FDiv((long)Math.Floor(p.Z), C);
		var at = seasonAt;
		if (at.X < 0 || Math.Abs(pcx - (at.X + ww / 2)) > 6 || Math.Abs(pcz - (at.Y + wh / 2)) > 6)
			at = new Vector2I(Math.Clamp(pcx - ww / 2, 0, nx - ww), Math.Clamp(pcz - wh / 2, 0, nz - wh));
		long M = Weather.Minute(sky.Clock);
		if (seasonSpeed) seasonSlowest = Math.Max(seasonSlowest, (float)GetProcessDeltaTime());
		if (M == seasonMinute && at == seasonAt) return;
		var sw = seasonSpeed ? System.Diagnostics.Stopwatch.StartNew() : null;
		seasonMinute = M; seasonAt = at;
		if (seasonImg == null || seasonImg.GetWidth() != 3 * ww || seasonImg.GetHeight() != wh) { seasonImg = Image.CreateEmpty(3 * ww, wh, false, Image.Format.Rgbaf); seasonTex = null; }
		for (int j = 0; j < wh; j++) for (int i = 0; i < ww; i++)
		{
			var s = seasonLook.At(at.X + i, at.Y + j, M);
			seasonImg.SetPixel(3 * i, j, new Color(s.Col, s.Bare, s.Pale, s.Litter));
			seasonImg.SetPixel(3 * i + 1, j, new Color(s.Straw, s.Dry, s.Frost, s.Ts));
			seasonImg.SetPixel(3 * i + 2, j, new Color(s.Cherry, s.Orange, s.Juniper, 0));
		}
		if (seasonTex == null) { seasonTex = ImageTexture.CreateFromImage(seasonImg); blockMat.SetShaderParameter("season_cells", seasonTex); }
		else seasonTex.Update(seasonImg);
		blockMat.SetShaderParameter("season_box", new Vector4I(at.X, at.Y, ww, wh));
		blockMat.SetShaderParameter("season_world", new Vector2I(nx, nz));
		blockMat.SetShaderParameter("season_on", true);
		if (sw != null)
		{   // (test: --seasonspeed: how long each minute's update takes, and the slowest frame since the last one)
			GD.Print($"SEASONSPEED M={M} cells={ww * wh} update={sw.Elapsed.TotalMilliseconds:F2} ms slowest frame {1000 * seasonSlowest:F1} ms");
			seasonSlowest = 0;
		}
	}
	// (test: --seasonscene) seven trees (Oak, Maple, Birch, Cherry, Teak, Orange, Juniper: a 2-block trunk under a 3 x 3 x 3 crown)
	// on a grass floor, a maple slab and stairs, the eight flowers with Short and Tall Grass in front, a stone path, seen from the front
	bool seasonSceneBuilt, shotClean;
	void BuildSeasonScene()
	{
		seasonSceneBuilt = true;
		if (HasArg("--clean"))
		{   // (pictures: no hand, outline or hotbar)
			shotClean = true;
			if (outline != null) outline.Visible = false;
			foreach (var nd in GetChildren()) if (nd is CanvasLayer cl) cl.Visible = false;
		}
		if (HasArg("--sceneview")) { GD.Print($"SEASONVIEW at {player.Pos} clock {sky.Clock:F0}"); return; }   // (pictures: the land as it is)
		int cx = (int)player.Pos.X, cz = (int)player.Pos.Z, y = world.Heights[cz * World.WX + cx] + 1;
		for (int x = -16; x <= 16; x++) for (int z = -4; z <= 16; z++)
		{
			for (int u = -1; u < 14; u++) if (world.GetBlock(cx + x, y + u, cz + z) != 0) world.SetBlock(cx + x, y + u, cz + z, 0);
			world.SetBlock(cx + x, y - 1, cz + z, z == 8 ? Blocks.Stone : Blocks.Grass);
		}
		var trees = new[] { (Blocks.Log, Blocks.Leaves), (2300, 2303), (2400, 2403), (2700, 2703), (4300, 4303), (3200, 3203), (2900, 2903) };
		for (int i = 0; i < trees.Length; i++)
		{
			int tx = cx - 12 + 4 * i; var (log, leaf) = trees[i];
			world.SetBlock(tx, y, cz, log); world.SetBlock(tx, y + 1, cz, log);
			for (int u = 2; u <= 4; u++) for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++) world.SetBlock(tx + dx, y + u, cz + dz, leaf);
		}
		world.SetSpots(cx - 14, y, cz + 4, 0x33, 2303);                        // a maple leaf slab
		world.SetSpots(cx + 14, y, cz + 4, Blocks.ShapeMasks["stairs"][2], 2303);   // maple leaf stairs
		var plants = new[] { 194, 195, 196, 197, 198, 3942, 3943, 3944, 3945, 3946 };
		for (int k = 0; k < plants.Length; k++)
		{
			world.SetBlock(cx - 12 + 3 * k, y, cz + 4, plants[k]);
			if (plants[k] == 3946) world.SetBlock(cx - 12 + 3 * k, y + 1, cz + 4, 3947);
		}
		player.Pos = new Vector3(cx + 0.5f, y + 3.5f, cz + 15.5f); player.Vel = Vector3.Zero; player.Flying = true;
		var to = new Vector3(cx + 0.5f, y + 2f, cz + 0.5f) - (player.Pos + new Vector3(0, 1.62f, 0));
		player.Yaw = MathF.Atan2(-to.X, -to.Z); player.Pitch = MathF.Atan2(to.Y, new Vector2(to.X, to.Z).Length());
		GD.Print($"SEASONSCENE at {cx},{y},{cz} clock {sky.Clock:F0}");
	}
}
