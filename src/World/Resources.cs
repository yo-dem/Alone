namespace Alone.World;

/// <summary>Stable IDs for the world's blocks and saves. The kitten carries nothing: of these it only eats Fruit, where it lies.</summary>
public enum Resource
{
    Wood,    // cubes of wood, from trees and palms
    Stone,   // cubes of stone, from rocks
    Crystal, // cubes of glowing crystal, from the veins in the rock spires
    Seeds,   // grass seeds, from tearing up meadows: sown elsewhere, where grass springs up (not a block)
    Glass,   // blocks of clear glass, from the veins in the rock spires: windows
    ReedSeeds, // reed seeds, from tearing up reed clumps: sown elsewhere, where a clump springs up (not a block)
    Fruit,   // glowing fruit shaken down from some trees and shrubs: eaten (not a block)
    Plaster, // pale lime plaster: walls (this and the materials below came with a village of blocks, since removed: found nowhere now)
    Tile,    // warm roof tiles in courses
    Planks,  // dark sawn boards: beams, frames
    Brick,   // bricks in pale mortar: chimneys, footings, lower floors
    Masonry, // dressed stone in courses: towers, piers, footings
    Cobble,  // rounded stones close set: paving, ground floors, porches
    Ceramic, // floor tiles, cream and terracotta in a chequer
    Parquet, // pale narrow floorboards: the floors of the rooms
    Slate,   // blue-grey roof slates: the roofs of towers and halls
    Painted, // boards painted teal, worn: shutters and doors
    Larch,   // pale boards: the ceilings, light over the dark beams
    Flagstone, // big squared slabs in the violet of the spires' rock: the floor laid where a block on the ground is broken (gives nothing back)
}

public static class Resources
{
    /// <summary>Whether a material is seeds (sown, not built with: see Game.Sow), and so carried in a jar.</summary>
    public static bool IsSeeds(this Resource resource) => resource is Resource.Seeds or Resource.ReedSeeds;

    /// <summary>Whether a material is built with: placed in the world as a block (seeds are sown, fruit is eaten).</summary>
    public static bool IsPlaceable(this Resource resource) => !resource.IsSeeds() && resource != Resource.Fruit;

    /// <summary>How much of a material one slot holds: a jar of seeds holds <see cref="JarSize"/>; the rest has no limit.</summary>
    public static int StackLimit(this Resource resource) => resource.IsSeeds() ? JarSize : int.MaxValue;

    public const int JarSize = 100;
}

/// <summary>A quantity of one material: a line of a recipe or of a harvest.</summary>
public readonly record struct Amount(Resource Resource, int Count);
