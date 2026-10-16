using System.Numerics;
using System.Text.Json;
using Alone.Rendering;

namespace Alone.World;

public enum MapObjectKind { Tree, Stone, AnimalGroup }
public readonly record struct MapSource(MapObjectKind Kind, Vector3 Position, int Variant);

/// <summary>A placed instance. Id zero denotes an unmodified procedural instance.</summary>
public sealed record MapObject(int Id, MapObjectKind Kind, int Variant, Vector3 Position, Vector3 Scale,
    float Yaw = 0f, float Tilt = 0f, float Shade = 1f, int Count = 5, float Roam = 10f)
{
    public MapSource Source => new(Kind, Position, Variant);
    public static MapObject From(TreeInstance t) => new(0, MapObjectKind.Tree, t.Variant, t.Position, new(t.Scale), t.Yaw);
    public static MapObject From(Stones.Stone s) => new(0, MapObjectKind.Stone, s.Variant, s.At, s.Scale, s.Yaw, s.Tilt, s.Shade);
    public TreeInstance Tree => new(Position, Yaw, Scale.X, Variant);
    public Stones.Stone Stone => new(Variant, Position, Yaw, Tilt, Scale, Shade);
}

/// <summary>The authored layer, separate from a player's save. Format and generator are versioned.</summary>
public sealed class MapDocument
{
    public int Format { get; set; } = 1;
    public int Generator { get; set; } = 1;
    public int Seed { get; set; } = SaveData.DefaultSeed;
    public List<MapSource> Hidden { get; set; } = [];
    public List<MapObject> Objects { get; set; } = [];
    public Vector3? Spawn { get; set; }
    public List<MapGridPoint> Terrain { get; set; } = [];
    public List<MapGridPoint> Paths { get; set; } = [];
}

/// <summary>Immutable, indexed composition of procedural instances and authored changes.</summary>
public sealed class MapSnapshot
{
    internal readonly MapSource[] Hidden;
    internal readonly MapObject[] Objects;
    private readonly HashSet<MapSource> _hidden;
    private readonly Dictionary<(MapObjectKind Kind, int X, int Z), MapObject[]> _cells;
    private readonly HashSet<(MapObjectKind Kind, int X, int Z)> _hiddenCells;
    public Vector3? Spawn { get; }
    public int ObjectCount => Objects.Length;
    public int HiddenCount => Hidden.Length;
    public MapGrid Terrain { get; }
    public MapGrid Paths { get; }
    public IEnumerable<MapObject> AnimalGroups => Objects.Where(o => o.Kind == MapObjectKind.AnimalGroup);

    public MapSnapshot(IEnumerable<MapSource> hidden, IEnumerable<MapObject> objects, Vector3? spawn, MapGrid? terrain = null, MapGrid? paths = null)
    {
        Hidden = hidden.Distinct().ToArray();
        Objects = objects.ToArray();
        Spawn = spawn;
        Terrain = terrain ?? new MapGrid(2f);
        Paths = paths ?? new MapGrid(1f);
        _hidden = new HashSet<MapSource>(Hidden, MapSourcePositionComparer.Instance);
        _hiddenCells = Hidden.Select(h => Cell(h.Kind, h.Position)).ToHashSet();
        _cells = Objects.GroupBy(o => Cell(o.Kind, o.Position)).ToDictionary(g => g.Key, g => g.ToArray());
    }

    public MapSnapshot Copy(IEnumerable<MapSource>? hidden = null, IEnumerable<MapObject>? objects = null, MapGrid? terrain = null, MapGrid? paths = null) =>
        new(hidden ?? Hidden, objects ?? Objects, Spawn, terrain ?? Terrain, paths ?? Paths);

    // A source's horizontal position survives sculpting its ground; its generated height does not.
    private sealed class MapSourcePositionComparer : IEqualityComparer<MapSource>
    {
        public static readonly MapSourcePositionComparer Instance = new();
        public bool Equals(MapSource a, MapSource b) => a.Kind == b.Kind && a.Variant == b.Variant && a.Position.X == b.Position.X && a.Position.Z == b.Position.Z;
        public int GetHashCode(MapSource p) => unchecked((p.Position.X.GetHashCode() * 397 ^ p.Position.Z.GetHashCode()) * 397 ^ (int)p.Kind * 31 ^ p.Variant);
    }

    private static (MapObjectKind, int, int) Cell(MapObjectKind kind, Vector3 p)
    {
        float size = kind == MapObjectKind.Tree ? TreeField.CellSize : Stones.CellSize;
        return (kind, (int)MathF.Floor(p.X / size), (int)MathF.Floor(p.Z / size));
    }

    public IEnumerable<(int X, int Z)> TouchedCells(MapObjectKind kind) => Hidden.Where(h => h.Kind == kind)
        .Select(h => Cell(kind, h.Position)).Concat(_cells.Keys.Where(k => k.Kind == kind)).Select(k => (k.Item2, k.Item3)).Distinct();

    public bool IsHidden(MapSource source) => _hidden.Contains(source);

    public MapObject Identify(MapObject instance) => _cells.TryGetValue(Cell(instance.Kind, instance.Position), out var objects)
        ? objects.FirstOrDefault(o => o.Source == instance.Source) ?? instance : instance;

    public TreeInstance[] Trees(int x, int z, TreeInstance[] natural)
    {
        bool hidden = _hiddenCells.Contains((MapObjectKind.Tree, x, z));
        bool hasAdded = _cells.TryGetValue((MapObjectKind.Tree, x, z), out var added);
        if (!hidden && !hasAdded) return natural;
        IEnumerable<TreeInstance> trees = hidden ? natural.Where(t => !_hidden.Contains(new(MapObjectKind.Tree, t.Position, t.Variant))) : natural;
        if (hasAdded) trees = trees.Concat(added!.Select(o => o.Tree));
        return trees.ToArray();
    }

    public List<Stones.Stone> StonesIn(int x, int z, List<Stones.Stone> natural)
    {
        if (Hidden.Length == 0 && Objects.Length == 0) return natural;
        natural.RemoveAll(s => _hidden.Contains(new(MapObjectKind.Stone, s.At, s.Variant)));
        if (_cells.TryGetValue((MapObjectKind.Stone, x, z), out var added)) natural.AddRange(added.Select(o => o.Stone));
        return natural;
    }

    public MapDocument Document(int seed) => new() { Seed = seed, Hidden = [.. Hidden], Objects = [.. Objects], Spawn = Spawn, Terrain = [.. Terrain.Points()], Paths = [.. Paths.Points()] };
}

/// <summary>Editor commands and bounded history, with no input, rendering or filesystem dependencies.</summary>
public sealed partial class MapEditor
{
    private const int HistoryLimit = 128;
    private readonly List<MapSnapshot> _undo = [], _redo = [];
    private MapSnapshot _saved;
    private int _nextId;
    private MapSnapshot? _gesture;
    public bool InGesture => _gesture is not null;
    public int Seed { get; }
    public MapSnapshot Snapshot { get; private set; }
    public bool Dirty => !ReferenceEquals(Snapshot, _saved);
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    public MapEditor(MapDocument document)
    {
        Validate(document);
        Seed = document.Seed;
        Snapshot = _saved = new(document.Hidden, document.Objects, document.Spawn, new MapGrid(2f).With(document.Terrain), new MapGrid(1f).With(document.Paths));
        _nextId = document.Objects.Select(o => o.Id).DefaultIfEmpty().Max() + 1;
    }

    public static void Validate(MapDocument d)
    {
        if (d.Format != 1 || d.Generator != 1) throw new InvalidDataException("Versione della mappa non supportata.");
        if (d.Objects is null || d.Hidden is null || d.Objects.Any(o => o is null)) throw new InvalidDataException("Elenco oggetti non valido.");
        static bool Point(Vector3 p) => float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z)
            && MathF.Abs(p.X) <= 1_000_000f && MathF.Abs(p.Y) <= 100_000f && MathF.Abs(p.Z) <= 1_000_000f;
        static bool Model(MapObjectKind k, int v) => k switch
        { MapObjectKind.Tree => v >= 0 && v < TreeModels.VariantCount, MapObjectKind.Stone => v >= 0 && v < 10, MapObjectKind.AnimalGroup => v is >= 0 and < 3, _ => false };
        if (d.Spawn is { } spawn && !Point(spawn)) throw new InvalidDataException("Partenza non valida.");
        var ids = new HashSet<int>();
        foreach (var o in d.Objects)
            if (o.Id <= 0 || o.Id == int.MaxValue || !ids.Add(o.Id) || !Point(o.Position) || !Model(o.Kind, o.Variant)
                || !float.IsFinite(o.Yaw) || !float.IsFinite(o.Tilt) || !float.IsFinite(o.Shade) || o.Shade is < 0f or > 4f
                || !Point(o.Scale) || o.Scale.X is < 0.02f or > 30f || o.Scale.Y is < 0.02f or > 30f || o.Scale.Z is < 0.02f or > 30f
                || o.Kind != MapObjectKind.Stone && (o.Scale.X != o.Scale.Y || o.Scale.X != o.Scale.Z)
                || o.Count is < 1 or > 40 || !float.IsFinite(o.Roam) || o.Roam is < 1f or > 100f)
                throw new InvalidDataException("Oggetto della mappa non valido.");
        if (d.Hidden.Any(h => !Point(h.Position) || !Model(h.Kind, h.Variant))) throw new InvalidDataException("Rimozione non valida.");
        if (d.Terrain is null || d.Paths is null || d.Terrain.Any(p => Math.Abs((long)p.X) > 500001 || Math.Abs((long)p.Z) > 500001 || !float.IsFinite(p.Value) || MathF.Abs(p.Value) > 2000f)
            || d.Paths.Any(p => Math.Abs((long)p.X) > 1000001 || Math.Abs((long)p.Z) > 1000001 || !float.IsFinite(p.Value) || p.Value is < 0f or > 1f))
            throw new InvalidDataException("Terreno o sentieri della mappa non validi.");
    }

    private void Commit(MapSnapshot next)
    {
        if (ReferenceEquals(next, Snapshot)) return;
        if (!InGesture) PushHistory(Snapshot);
        Snapshot = next;
    }

    private void PushHistory(MapSnapshot state)
    {
        _undo.Add(state);
        if (_undo.Count > HistoryLimit) _undo.RemoveAt(0);
        _redo.Clear();
    }

    public void BeginGesture() { if (!InGesture) _gesture = Snapshot; }
    public void EndGesture()
    {
        if (_gesture is not { } before) return;
        _gesture = null;
        if (!ReferenceEquals(before, Snapshot)) PushHistory(before);
    }
    public void CancelGesture() { if (_gesture is { } before) Snapshot = before; _gesture = null; }

    public MapObject Add(MapObject instance)
    {
        var added = instance with { Id = _nextId++ };
        Validate(new MapDocument { Objects = [added] });
        Commit(Snapshot.Copy(objects: Snapshot.Objects.Append(added)));
        return added;
    }

    public MapObject? Replace(MapObject target, MapObject? replacement)
    {
        var hidden = target.Id == 0 ? Snapshot.Hidden.Append(target.Source) : Snapshot.Hidden;
        var objects = Snapshot.Objects.Where(o => o.Id != target.Id);
        MapObject? added = replacement is null ? null : replacement with { Id = target.Id > 0 ? target.Id : _nextId++ };
        if (added is not null) objects = objects.Append(added);
        if (added is not null) Validate(new MapDocument { Objects = [added] });
        Commit(Snapshot.Copy(hidden: hidden, objects: objects));
        return added;
    }

    public void SetSpawn(Vector3 spawn)
    {
        if (Snapshot.Spawn != spawn) Commit(new(Snapshot.Hidden, Snapshot.Objects, spawn, Snapshot.Terrain, Snapshot.Paths));
    }

    /// <summary>One erase command for authored instances and persistent procedural-source removals.</summary>
    public int RemoveAll(IEnumerable<MapObject> instances)
    {
        var targets = instances.Select(Snapshot.Identify).ToArray();
        var existingIds = Snapshot.Objects.Select(o => o.Id).ToHashSet();
        var ids = targets.Where(o => o.Id > 0 && existingIds.Contains(o.Id)).Select(o => o.Id).ToHashSet();
        var sources = targets.Where(o => o.Id == 0 && !Snapshot.IsHidden(o.Source)).Select(o => o.Source)
            .DistinctBy(s => (s.Kind, s.Position.X, s.Position.Z, s.Variant)).ToArray();
        if (ids.Count + sources.Length == 0) return 0;
        Commit(Snapshot.Copy(hidden: Snapshot.Hidden.Concat(sources), objects: Snapshot.Objects.Where(o => !ids.Contains(o.Id))));
        return ids.Count + sources.Length;
    }

    public bool Undo()
    {
        if (InGesture || !CanUndo) return false;
        _redo.Add(Snapshot);
        Snapshot = _undo[^1]; _undo.RemoveAt(_undo.Count - 1);
        return true;
    }

    public bool Redo()
    {
        if (InGesture || !CanRedo) return false;
        _undo.Add(Snapshot);
        Snapshot = _redo[^1]; _redo.RemoveAt(_redo.Count - 1);
        return true;
    }

    public void MarkSaved() => _saved = Snapshot;
}

public static class MapStorage
{
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true, WriteIndented = true, IgnoreReadOnlyProperties = true };

    /// <summary>Where maps are kept: the user's application data, in Alone/maps (the user's choice, 16 October 2026).</summary>
    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Alone", "maps");

    /// <summary>
    /// The map of the world of <paramref name="seed"/>: ALONE_MAP if set (none: no file, maps are
    /// not written; also with ALONE_SAVE=none), else mappa-{seed}.json in <see cref="Folder"/>. A map
    /// saved where they used to be (Alone/mappe) is copied there the first time.
    /// </summary>
    public static string? PathFor(int seed)
    {
        string? custom = Environment.GetEnvironmentVariable("ALONE_MAP");
        if (custom == "none" || custom is null && Environment.GetEnvironmentVariable("ALONE_SAVE") == "none") return null;
        if (custom is not null) return custom;
        string file = Path.Combine(Folder, $"mappa-{seed}.json");
        string old = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Alone", "mappe", $"mappa-{seed}.json");
        try
        {
            if (!File.Exists(file) && File.Exists(old))
            {
                Directory.CreateDirectory(Folder);
                File.Copy(old, file);
            }
        }
        catch (IOException) { } // (a map that cannot be copied is simply not there yet)
        return file;
    }

    /// <summary>The map in <paramref name="path"/>, whatever its seed (read from it).</summary>
    public static MapEditor LoadFile(string path)
    {
        var document = JsonSerializer.Deserialize<MapDocument>(File.ReadAllText(path), Json) ?? throw new InvalidDataException("Mappa vuota.");
        return new MapEditor(document);
    }

    /// <summary>The maps in <see cref="Folder"/>, newest first.</summary>
    public static IReadOnlyList<string> All()
    {
        if (!Directory.Exists(Folder)) return [];
        return Directory.GetFiles(Folder, "*.json").OrderByDescending(File.GetLastWriteTimeUtc).ToList();
    }

    public static MapEditor Load(int seed, string? path)
    {
        var document = path is not null && File.Exists(path) ? JsonSerializer.Deserialize<MapDocument>(File.ReadAllText(path), Json)
            ?? throw new InvalidDataException("Mappa vuota.") : new MapDocument { Seed = seed };
        if (document.Seed != seed) throw new InvalidDataException("Il seme della mappa non corrisponde al mondo.");
        return new MapEditor(document);
    }

    public static bool Write(MapEditor editor, string? path)
    {
        if (path is null) return false;
        var document = editor.Snapshot.Document(editor.Seed);
        MapEditor.Validate(document);
        string full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        string temporary = full + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(document, Json));
        File.Move(temporary, full, true);
        editor.MarkSaved();
        return true;
    }
}
