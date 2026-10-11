using System.Text.Json;

namespace Alone.World;

/// <summary>Everything that is saved: the options, the health, and what the player changed in the world.</summary>
public sealed class SaveData
{
    /// <summary>The seed a new game starts with, unless the player types another (menu, Nuova partita).</summary>
    public const int DefaultSeed = 1337;
    /// <summary>The seed of the world being played.</summary>
    public int Seed { get; set; } = DefaultSeed;
    /// <summary>The inventory's slots (null: empty); null for a new game.</summary>
    public List<SlotSave?>? Slots { get; set; }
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
    /// <summary>Which character is played (null: the first of them).</summary>
    public string? Hero { get; set; }
    /// <summary>Seen through the character's eyes rather than from behind.</summary>
    public bool FirstPerson { get; set; }
    /// <summary>How far the third-person camera stays, as a multiple of the usual distance (Ctrl + wheel).</summary>
    public float CameraZoom { get; set; } = 1f;
    public bool SaveWorld { get; set; } = true; // off: nothing of the world is kept, each start is a fresh world
}

/// <summary>What the player changed in the world.</summary>
public sealed class WorldSave
{
    public List<BlockSave> Blocks { get; set; } = new();
    public List<DugSave> Dug { get; set; } = new();
    public List<ColumnSave> TornGrass { get; set; } = new();
    public List<ColumnSave> PlantedGrass { get; set; } = new();
    public List<GatheredSave> Gathered { get; set; } = new();
    public List<PlantedReedSave> PlantedReeds { get; set; } = new();
    public List<DropSave> Drops { get; set; } = new();
    public List<PickedFruitSave> PickedFruit { get; set; } = new();
}

/// <summary>A reed clump the player planted: where, and when (Unix ms; it grows from then).</summary>
public readonly record struct PlantedReedSave(float X, float Y, float Z, long At);

/// <summary>Something the player broke (by its exact position): it never comes back.</summary>
public readonly record struct GatheredSave(float X, float Y, float Z);

/// <summary>A cube of material lying on the ground, not picked up yet.</summary>
public readonly record struct DropSave(Resource Resource, float X, float Y, float Z);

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
