using System.Numerics;

namespace Alone.World;

/// <summary>What the player can stand on: the land, the blocks placed and the architecture of the world.</summary>
public sealed class Ground(TerrainField terrain, Blocks blocks, Structures? structures = null)
{
    /// <summary>
    /// Height of the surface under (x, z) for something currently at height <paramref name="y"/>;
    /// blocks count within <paramref name="blockRadius"/> (the player stands on an edge, a small
    /// cube only on the block under it: beside a wall it would find the wall's top).
    /// </summary>
    public float Height(float x, float z, float y, float blockRadius = 0.2f)
    {
        float land = terrain.Height(x, z);
        if (blocks.GroundBelow(x, z, y, out float block, blockRadius)) land = MathF.Max(land, block);
        if (structures is not null && structures.GroundBelow(x, z, y, out float stone, blockRadius)) land = MathF.Max(land, stone);
        return land;
    }

    /// <summary>The height of the land alone under (x, z): its slopes are no steps.</summary>
    public float Land(float x, float z) => terrain.Height(x, z);

    /// <summary>Whether a point is inside a block (small things falling bounce off them).</summary>
    public bool Solid(Vector3 p) => blocks.Inside(p) || (structures?.Inside(p) ?? false);

    /// <summary>Where a segment first meets the architecture (arrows stick in the tower's walls); null if it does not.</summary>
    public Vector3? Architecture(Vector3 from, Vector3 to) => structures?.Hit(from, to);

    /// <summary>Whether a body overlaps blocks or the architecture.</summary>
    public bool Blocked(Vector3 min, Vector3 max) => blocks.Overlaps(min, max) || (structures?.Overlaps(min, max) ?? false);
}
