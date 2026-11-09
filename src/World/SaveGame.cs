using System.Text.Json;

namespace Alone.World;

/// <summary>Everything that is saved: the options, the health, and what the player changed in the world.</summary>
public sealed class SaveData
{
    /// <summary>The seed a new game starts with, unless the player types another (menu, Nuova partita).</summary>
    public const int DefaultSeed = 1337;
    /// <summary>The seed of the world being played.</summary>
    public int Seed { get; set; } = DefaultSeed;
    public GameOptions Options { get; set; } = new();
    /// <summary>The player's health (null: a fresh start at full health).</summary>
    public VitalsSave? Vitals { get; set; }
    /// <summary>The weapons owned and the one in the hand (null: a fresh start, with the sword).</summary>
    public CarriedSave? Carried { get; set; }
    /// <summary>What the player changed in the world; null for a fresh one.</summary>
    public WorldSave? World { get; set; }
}

/// <summary>The options switched in the menu (Esc) (null: not chosen yet, the default applies).</summary>
public sealed class GameOptions
{
    public bool? VSync { get; set; }
    public bool SaveWorld { get; set; } = true; // off: nothing is kept but the options, each start is as a new game
}

/// <summary>What the player changed in the world.</summary>
public sealed class WorldSave
{
    public List<BlockSave> Blocks { get; set; } = new();
    public List<ColumnSave> TornGrass { get; set; } = new();
    public List<ColumnSave> PlantedGrass { get; set; } = new();
    public List<GatheredSave> Gathered { get; set; } = new();
    public List<PlantedReedSave> PlantedReeds { get; set; } = new();
    public List<PickedFruitSave> PickedFruit { get; set; } = new();
    public List<DroppedSave> Dropped { get; set; } = new(); // (thrown out of the bag, lying about)
    public List<StoreSave> Stores { get; set; } = new(); // (what is kept in the buildings' stores: the wardrobe)
    public List<BrokenSave> Broken { get; set; } = new(); // (the furniture broken)
    public List<BrokenSave> Torches { get; set; } = new(); // (the torches lit: as the furniture broken; for the buildings by the start, lit at a new game, those put out)
    public BedSave? Bed { get; set; } // (where the player last slept: dying, one wakes there; null: at the start)
    public List<long> Explored { get; set; } = new(); // (the map's cells explored: WorldMap)
    public bool GateOpen { get; set; } // (the password said to La Torre's skeletons: Gatekeepers)
}

/// <summary>Where the player stood by the bed they last slept in (the feet, in the world).</summary>
public readonly record struct BedSave(float X, float Y, float Z);

/// <summary>A reed clump the player planted: where, and when (Unix ms; it grows from then).</summary>
public readonly record struct PlantedReedSave(float X, float Y, float Z, long At);

/// <summary>What is in a store of a building (their numbers in the scene), place by place.</summary>
/// <summary>What a store kept: a building by the start by its order (<paramref name="Building"/>), a tower of the world by its <paramref name="Key"/> (<see cref="World.Building.Key"/>).</summary>
public sealed record StoreSave(int Building, int Store, List<Slot> Slots, string? Key = null);
public sealed record BrokenSave(int Building, int Index, string? Key = null); // (a piece of furniture broken: as Stores, by its building)

/// <summary>Something the player broke (by its exact position): it never comes back.</summary>
public readonly record struct GatheredSave(float X, float Y, float Z);

/// <summary>
/// Reads and writes the save file: JSON in the user's application data folder (Alone/salvataggio.json).
/// ALONE_SAVE=path uses another file, ALONE_SAVE=none saves nothing.
/// </summary>
public static class SaveGame
{
    public static readonly string? FilePath = ResolvePath();

    private static string? ResolvePath()
    {
        string? custom = Environment.GetEnvironmentVariable("ALONE_SAVE");
        if (custom == "none") return null;
        if (!string.IsNullOrEmpty(custom)) return custom;
        string folder = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(folder, "Alone", "salvataggio.json");
    }

    /// <summary>The saved game, or null if there is none (or it cannot be read).</summary>
    public static SaveData? Load()
    {
        try
        {
            if (FilePath is null || !File.Exists(FilePath)) return null;
            return JsonSerializer.Deserialize<SaveData>(File.ReadAllText(FilePath));
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"Salvataggio illeggibile ({e.Message}): si riparte da capo.");
            return null;
        }
    }

    /// <summary>Writes the save (to a temporary file first, so a crash never leaves it half written).</summary>
    public static void Write(SaveData data)
    {
        if (FilePath is null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            string temporary = FilePath + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(data));
            File.Move(temporary, FilePath, overwrite: true);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"Impossibile salvare: {e.Message}");
        }
    }
}
