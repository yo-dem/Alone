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
        _player.Position = new Vector3(spawn.X, _terrainField.Height(spawn.X, spawn.Y), spawn.Y);
        _player.Velocity = Vector3.Zero;
        _catHeading = _player.Yaw;
        _player.Flying = SpawnHeight > 0f && !afterDeath;
        if (_player.Flying) _player.Position += new Vector3(0, SpawnHeight, 0);
    }

    /// <summary>
    /// Builds the world of the saved seed (WorldScene.Build), then what the game adds:
    /// the hands that eat and break, and the player's changes to that world.
    /// </summary>
    private void BuildWorld()
    {
        _scene.Build(_save.Seed);
        _hands = new Interaction(_terrainField, _blocks, _debris, _fruits, _treeField, _vitals);
        BuildSkeletons();
        LoadWorldState();
    }

    /// <summary>Restores what the player built and gathered in this world (before anything around is generated).</summary>
    private void LoadWorldState()
    {
        if (!_save.Options.SaveWorld || _save.World is not { } world) return;
        RestoreWorldState(world);
    }

    private void RestoreWorldState(WorldSave world)
    {
        _blocks.Load(world.Blocks);
        _blocks.LoadGrass(world.TornGrass, world.PlantedGrass);
        _treeField.LoadGathered(world.Gathered.Select(g => new Vector3(g.X, g.Y, g.Z)));
        _treeField.LoadPlantedReeds(world.PlantedReeds.Select(r => (new Vector3(r.X, r.Y, r.Z), r.At)));
        _fruits.Load(world.PickedFruit);
        _dropped.Load(world.Dropped);
        // (What was kept in the stores; a tool kept there is one: not also on the belt or in the bag, where loading put any missing.)
        foreach (var kept in world.Stores)
            if (kept.Building >= 0 && kept.Building < _scene.Buildings.Count && kept.Store >= 0 && kept.Store < _scene.Buildings[kept.Building].Stores.Count)
            {
                var slots = _scene.Buildings[kept.Building].Stores[kept.Store].Slots;
                for (int i = 0; i < slots.Length; i++)
                {
                    var slot = i < kept.Slots.Count && !kept.Slots[i].Empty && Enum.IsDefined(kept.Slots[i].Item) ? kept.Slots[i] : default;
                    slots[i] = slot;
                    if (Carried.ToolOf(slot.Item) is not null) _carried.Things.Remove(slot.Item);
                }
            }
    }

    /// <summary>Writes the health and the world's changes to the save file.</summary>
    private void SaveState()
    {
        _save.Vitals = _vitals.Save();
        _save.Carried = _carried.Save();
        _save.Carried.Arrows += _arrows.Count; // (those about are not saved: they come back)
        // With world saving off nothing of the world is kept: the next start finds it as it was generated.
        _save.World = !_save.Options.SaveWorld ? null : CaptureWorld();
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
            Stores = _scene.Buildings.SelectMany((b, i) => b.Stores.Select((s, k) => new StoreSave(i, k, [.. s.Slots]))).ToList(),
        };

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
        _arrows.Clear(); // (those about back first: the new game starts with its own)
        _carried.Load(null);
        (_cameraZoom, _eyesChosen) = (1f, false); // (the usual view at every new game)
        _shown = Chosen;
        BuildWorld();
        Respawn();
        _menu.Close();
        SetMouseCaptured(true);
        _opening = 0;
        _loadedAt = double.NaN;
        SaveState();
    }
}
