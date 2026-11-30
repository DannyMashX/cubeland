using Godot;

namespace Cubeland;

// (Beta 0.1.6.4) The seasons' looks, at chunk build: what each face can show, for the block shader to decide each game minute
// (SeasonLook.cs has the rules). A face's CUSTOM0 is (the block's x, z, its flags, two hashes): the shader blends the weather
// cells' shares by the block's x, z and compares them with the hashes. Faces with nothing seasonal carry 0 and draw as ever.
// Flags: the leaf family (1 red, 2 gold, 3 brown, 4 dry), the fruit (8 x: 1 cherry, 2 orange, 3 juniper), frost 32, litter 64
// (+ 128: Teak's or Acacia's), straw 256, a flower 512, and 1024 x (the no-fruit picture + 1). Hashes: leaves (7212) + 1024 frost
// (7210); tops: frost + 1024 litter (7211); flowers: bloom (7213) + 1024 x its bloom start. The same faces as the web version.
public partial class ChunkMesher
{
	public const int FrostBit = 32, LitterBit = 64, LitterDryBit = 128, StrawBit = 256, FlowerBit = 512, AltMul = 1024;
	int Hs(int x, int y, int z, int salt) => SeasonLook.Hash(W.Gen.Seed, x, y, z, salt);
	// nothing opaque above the space (x, y, z) in its column (the open sky frost needs; outside the world counts as open)
	bool OpenSky(int x, int y, int z) => x < 0 || z < 0 || x >= World.WX || z >= World.WZ || y >= World.WY || y > W.SkyTop[z * World.WX + x];
	// a top that takes frost: a whole cube block (or a piece of one), not liquid, glass, ice, see-through (but leaves), lit or snow
	static bool FrostTop(BlockDef b, int id) => b.Shape == null && !b.Liquid && (!b.Transparent || b.Leaves) && b.Sound != "glass" && !b.Lit
		&& id != Blocks.SnowBlock && id != Blocks.SnowyGrass && !Blocks.IsPieces(id);
	// a face of block id at (x, y, z) facing dir, its space in front in block (fx, fy, fz); baseTile: the block's own picture for
	// this face, mask: the quarters a piece's face shows (0: a whole block's face); top-only things only on a whole block's top
	Vector4 FaceLook(int x, int y, int z, int id, BlockDef b, int[] dir, int fx, int fy, int fz, int baseTile, int mask)
	{
		int code;
		if (b.Leaves)
		{
			var (fk, noFruit) = Atlas.FruitOf(baseTile);
			if (b.Season == 0 && fk == 0) return default;   // (evergreen, with no fruit days)
			code = b.Season | fk << 3;
			if (noFruit >= 0) code += AltMul * ((mask != 0 ? Atlas.ShapeTile(noFruit, mask) : noFruit) + 1);
			if (OpenSky(fx, fy, fz)) code |= FrostBit;
			return new Vector4(x, z, code, Hs(x, y, z, SeasonLook.SaltLeaf) + 1024 * Hs(x, y, z, SeasonLook.SaltFrost));
		}
		code = 0;
		if (dir[1] > 0 && FrostTop(b, id) && OpenSky(fx, fy, fz)) code |= FrostBit;
		if (dir[1] > 0 && mask == 0 && b.LitterTop) { int l = LitterUnder(x, y, z); if (l > 0) code |= LitterBit | (l == 2 ? LitterDryBit : 0); }
		if (b.Straw) code |= StrawBit;
		if (code == 0) return default;
		return new Vector4(x, z, code, Hs(x, y, z, SeasonLook.SaltFrost) + 1024 * Hs(x, y, z, SeasonLook.SaltLitter));
	}
	// a cross plant: a flower's bloom, or grass turning to straw
	Vector4 PlantLook(int x, int y, int z, BlockDef b) =>
		b.Bloom > 0 ? new Vector4(x, z, FlowerBit, Hs(x, y, z, SeasonLook.SaltBloom) + 1024 * b.Bloom)
		: b.Straw ? new Vector4(x, z, StrawBit, 0) : default;
	// litter on the top of (x, y, z): 0 none, 1 under leaves that drop (LITTER), 2 under Teak or Acacia (DRY). The space above must
	// be air or a cross plant without snow; going up for litterReach blocks, air, plants and any leaves let it carry on, and the
	// first leaves with a season decide (a pieces space: its first such piece, else it stops); anything else stops it.
	int LitterUnder(int x, int y, int z)
	{
		int above = W.GetBlock(x, y + 1, z);
		if (above != 0 && !(Blocks.B[above].Shape == "plant" && Blocks.B[above].Snowed == 0)) return 0;
		for (int k = 1, reach = Nums.N.SEASONLOOK.litterReach; k <= reach; k++)
		{
			int n = W.GetBlock(x, y + k, z);
			if (n == 0) continue;
			if (Blocks.IsPieces(n))
			{
				if (!W.PieceMap.TryGetValue(World.Idx(x, y + k, z), out var a)) return 0;
				foreach (int raw in a) { int pid = World.SpotBlock(raw); if (pid != 0 && Blocks.B[pid] is { Leaves: true, Season: > 0 } pd) return pd.Season == SeasonLook.Dry ? 2 : 1; }
				return 0;
			}
			var d = Blocks.B[n];
			if (d.Leaves) { if (d.Season > 0) return d.Season == SeasonLook.Dry ? 2 : 1; continue; }
			if (d.Shape == "plant") continue;
			return 0;
		}
		return 0;
	}
}
