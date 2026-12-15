using System.Numerics;
using Alone.Rendering;
using Alone.World;
using Silk.NET.Input;
using Silk.NET.Maths;
using Silk.NET.OpenGL;
using Silk.NET.Windowing;
using Shader = Alone.Rendering.Shader;

namespace Alone;

public sealed partial class Game
{
    private void Respawn(bool afterDeath = false)
    {
        if (_diedAt >= 0d) { _diedAt = -1d; _cat?.ReleasePose(); }
        _swordSwing.Reset(held: true); _swordPressed = false; _bow.Reset(held: true);
        if (_cat is not null) _cat.CancelStrike();
        var spawn = SpawnAt ?? _scene.Spawn;
        _player.Position = afterDeath && _bed is { } bed ? bed : new Vector3(spawn.X, _terrainField.Height(spawn.X, spawn.Y), spawn.Y); // (by the bed last slept in)
        _player.Velocity = Vector3.Zero;
        _catHeading = _player.Yaw + TestTurn; // (ALONE_TURN: the character turned from the view, to see it from aside)
        _player.Flying = SpawnHeight > 0f && !afterDeath;
        if (_player.Flying) _player.Position += new Vector3(0, SpawnHeight, 0);
    }

    /// <summary>
    /// Builds the world of the saved seed (WorldScene.Build; from <paramref name="laid"/> if it was laid out already, the
    /// game's start), then what the game adds: the hands that eat and break, and the player's changes to that world.
    /// </summary>
    private void BuildWorld(WorldScene.Plan? laid = null)
    {
        _scene.Build(laid ?? WorldScene.Lay(_save.Seed));
        AfterBuild();
    }

    /// <summary>What the game makes round a world once the scene has built it.</summary>
    private void AfterBuild()
    {
        _map = new WorldMap(_terrainField, _scene.Footpaths, _treeField);
        _hands = new Interaction(_terrainField, _blocks, _debris, _treeField, _vitals) { Furniture = _scene.Smashing, Spilled = (item, count, at, high) => _dropped.Spill(item, count, at, high) };
        BuildSkeletons();
        LoadWorldState();
    }

    /// <summary>Restores what the player built and gathered in this world (before anything around is generated).</summary>
    private void LoadWorldState()
    {
        if (_save.Options.SaveWorld && _save.World is { } world) RestoreWorldState(world);
        else StockFirstStore();
    }

    // A world starting from nothing (with world saving off, always): what one does not carry waits in the wardrobe of the first
    // tower. Should a seed have no tower to stand by the start, nothing may be lost: it goes in the bag.
    private void StockFirstStore()
    {
        var tower = _scene.Buildings.FirstOrDefault(b => b.Stores.Count > 0);
        var store = tower?.Stores[0].Slots ?? new Slot[Building.StoreSize];
        _carried.Things.Stock(store);
        if (tower is not null) return;
        foreach (var slot in store) if (!slot.Empty) _carried.Things.Add(slot.Item, slot.Count);
    }

    private void RestoreWorldState(WorldSave world)
    {
        _blocks.Load(world.Blocks);
        _blocks.LoadGrass(world.TornGrass, world.PlantedGrass);
        _treeField.LoadGathered(world.Gathered.Select(g => new Vector3(g.X, g.Y, g.Z)));
        _treeField.LoadPlantedReeds(world.PlantedReeds.Select(r => (new Vector3(r.X, r.Y, r.Z), r.At)));
        _fruits.Load(world.PickedFruit);
        _dropped.Load(world.Dropped);
        _map.Load(world.Explored);
        // (What was kept in the stores; a tool kept there is one: not also on the belt or in the bag, where loading put any missing.)
        // A tower of the world is known by its key and may be worked out only later: its stores wait in _keptStores until then.
        _keptStores.Clear();
        foreach (var kept in world.Stores)
        {
            var slots = kept.Slots.Select(k => !k.Empty && Enum.IsDefined(k.Item) ? k : default).ToList();
            foreach (var slot in slots) if (Carried.ToolOf(slot.Item) is not null) _carried.Things.Remove(slot.Item);
            if (kept.Key is { } key) { _keptStores[(key, kept.Store)] = slots; continue; }
            if (kept.Building >= 0 && kept.Building < _scene.Buildings.Count && kept.Store >= 0 && kept.Store < _scene.Buildings[kept.Building].Stores.Count)
                Fill(_scene.Buildings[kept.Building].Stores[kept.Store].Slots, slots);
        }
        // (The furniture broken, the same way.)
        _keptBroken.Clear();
        var fixedOnes = _scene.Buildings.Where(b => b.Key is null).ToList();
        foreach (var broken in world.Broken)
        {
            if (broken.Key is { } key) _keptBroken.GetOrAdd(key, _ => new()).Add(broken.Index);
            else if (broken.Building >= 0 && broken.Building < fixedOnes.Count) fixedOnes[broken.Building].Break(broken.Index);
        }
        _keptTorches.Clear();
        foreach (var torch in world.Torches)
        {
            if (torch.Key is { } key) _keptTorches.GetOrAdd(key, _ => new()).Add(torch.Index);
            else if (torch.Building >= 0 && torch.Building < fixedOnes.Count) fixedOnes[torch.Building].ChangeTorch(torch.Index);
        }
        if (_scene.Towers is { } towers)
        {
            towers.Made = RestoreStores;
            foreach (var t in towers.Known) RestoreStores(t);
        }
        _scene.FurnitureRestored();
        _bed = world.Bed is { } bed ? new Vector3(bed.X, bed.Y, bed.Z) : null;
    }

    private readonly System.Collections.Concurrent.ConcurrentDictionary<(string Key, int Store), List<Slot>> _keptStores = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, List<int>> _keptBroken = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, List<int>> _keptTorches = new();
    private static void Fill(Slot[] slots, List<Slot> kept) { for (int i = 0; i < slots.Length; i++) slots[i] = i < kept.Count ? kept[i] : default; }

    // A tower of the world worked out (on whichever thread): what its stores kept, from the save.
    private void RestoreStores(Building b)
    {
        if (b.Key is not { } key) return;
        for (int k = 0; k < b.Stores.Count; k++)
            if (_keptStores.TryRemove((key, k), out var kept)) Fill(b.Stores[k].Slots, kept);
        if (_keptBroken.TryRemove(key, out var broken))
            foreach (int i in broken) b.Break(i);
        if (_keptTorches.TryRemove(key, out var lit))
            foreach (int i in lit) b.LightTorch(i);
    }

    /// <summary>Writes the health and the world's changes to the save file.</summary>
    private void SaveState()
    {
        // With world saving off nothing is kept: the next start finds all as at a new game (31 October 2026: "devo trovare tutto
        // di default"; until then the health and what one carried stayed, and the wood taken from a world forgotten with them).
        bool keep = _save.Options.SaveWorld;
        _save.Vitals = keep ? _vitals.Save() : null;
        _save.Carried = keep ? _carried.Save() : null;
        if (_save.Carried is { } carried) carried.Arrows += _arrows.Count; // (those about are not saved: they come back)
        _save.World = keep ? CaptureWorld() : null;
        SaveGame.Write(_save);
        _dirty = false;
        _sinceSave = 0;
    }

    private WorldSave CaptureWorld() => new()
        {
            Blocks = _blocks.Save(),
            TornGrass = _blocks.SaveTorn(),
            PlantedGrass = _blocks.SavePlanted(),
            Gathered = _treeField.SaveGathered().Select(g => new GatheredSave(g.X, g.Y, g.Z)).ToList(),
            PlantedReeds = _treeField.SavePlantedReeds().Select(r => new PlantedReedSave(r.Position.X, r.Position.Y, r.Position.Z, r.At)).ToList(),
            PickedFruit = _fruits.Save(),
            Dropped = _dropped.Save(),
            Stores = SavedStores(),
            Broken = SavedBroken(),
            Torches = SavedTorches(),
            Bed = _bed is { } bed ? new BedSave(bed.X, bed.Y, bed.Z) : null,
            Explored = _map.Save(),
        };

    // The furniture broken: as the stores (SavedStores).
    private List<BrokenSave> SavedBroken()
    {
        var saved = new List<BrokenSave>();
        var fixedOnes = _scene.Buildings.Where(b => b.Key is null).ToList();
        for (int i = 0; i < fixedOnes.Count; i++)
            foreach (int piece in fixedOnes[i].BrokenFurniture) saved.Add(new BrokenSave(i, piece));
        foreach (var t in _scene.Towers?.Known ?? [])
            foreach (int piece in t.BrokenFurniture) saved.Add(new BrokenSave(-1, piece, t.Key));
        foreach (var (key, pieces) in _keptBroken) saved.AddRange(pieces.Select(p => new BrokenSave(-1, p, key)));
        return saved;
    }

    // The torches lit: as the furniture broken (those by the start, lit at a new game, by those put out: Building.ChangedTorches).
    private List<BrokenSave> SavedTorches()
    {
        var saved = new List<BrokenSave>();
        var fixedOnes = _scene.Buildings.Where(b => b.Key is null).ToList();
        for (int i = 0; i < fixedOnes.Count; i++)
            foreach (int torch in fixedOnes[i].ChangedTorches) saved.Add(new BrokenSave(i, torch));
        foreach (var t in _scene.Towers?.Known ?? [])
            foreach (int torch in t.LitTorches) saved.Add(new BrokenSave(-1, torch, t.Key));
        foreach (var (key, torches) in _keptTorches) saved.AddRange(torches.Select(p => new BrokenSave(-1, p, key)));
        return saved;
    }

    // The stores: those of the buildings by the start by their order, those of the towers of the world worked out by their
    // key (only what holds something), and those of towers kept from the save but not worked out again this time.
    private List<StoreSave> SavedStores()
    {
        var saved = new List<StoreSave>();
        var fixedOnes = _scene.Buildings.Where(b => b.Key is null).ToList();
        for (int i = 0; i < fixedOnes.Count; i++)
            for (int k = 0; k < fixedOnes[i].Stores.Count; k++) saved.Add(new StoreSave(i, k, [.. fixedOnes[i].Stores[k].Slots]));
        foreach (var t in _scene.Towers?.Known ?? [])
            for (int k = 0; k < t.Stores.Count; k++)
                if (t.Stores[k].Slots.Any(s => !s.Empty)) saved.Add(new StoreSave(-1, k, [.. t.Stores[k].Slots], t.Key));
        foreach (var ((key, k), slots) in _keptStores) saved.Add(new StoreSave(-1, k, slots, key));
        return saved;
    }

    private const float PickaxeRestLift = -0.35f, PickaxeLift = -0.15f; // (moving too, a little: its point almost brushed the ground) // (radians, up: the arm with the pickaxe, standing still)
    private const float PickaxeGrip = 0.25f; // (the model's units: how much higher up the handle the hand holds the pickaxe)
    // (Standing still, the pickaxe tilted up round the hand, its head raised: hanging, its lower point touched a
    // slope; the user's wish, 24 October 2026. Radians; eased in and out, as the lift.)
    private const float PickaxeRestTilt = 0.35f;
    private float _pickaxeTilt;
    private const float HeldOut = -0.6f; // how far the arm with the sword or the pickaxe swings out to the side (radians)

    /// <summary>
    /// How far the lantern swings from upright, about its handle (radians: ahead and back, to the
    /// sides), with the steps while the character moves (the user's wish, 15 October 2026).
    /// </summary>
    private Vector2 LanternSwing => new Vector2(LanternSwingAhead * MathF.Sin(_bobPhase), LanternSwingAside * MathF.Sin(_bobPhase * 0.5f)) * _bobWeight;

    /// <summary>
    /// A new game in the world of <paramref name="seed"/>: everything built from the world is made
    /// anew with nothing of the old world's changes (the health is reset), the player starts
    /// over in a prairie, and the opening plays again over the building.
    /// </summary>
    private void StartNewGame(int seed)
    {
        _save.Seed = seed;
        _save.World = null;
        _vitals.Reset();
        _keptStores.Clear(); // (the old world's towers' stores)
        _keptTorches.Clear();
        _keptBroken.Clear();
        (_bed, _sleptAt) = (null, -1d); // (the old world's bed)
        _arrows.Clear(); // (those about back first: the new game starts with its own)
        _carried.Load(null);
        (_cameraZoom, _eyesChosen, _firstView) = (1f, StartsAtEyes, StartsAtEyes ? 1f : 0f); // (the usual view at every new game)
        _shown = Chosen;
        BuildWorld();
        Respawn();
        _menu.Close();
        SetMouseCaptured(true);
        _opening = 0;
        _loadedAt = double.NaN;
        (_barShown, _barAt) = (LoadedShare, 0);
        SaveState();
    }
}
