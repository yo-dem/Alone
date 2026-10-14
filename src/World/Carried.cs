namespace Alone.World;

/// <summary>What can be held in the hand (more are to be found in the world later).</summary>
public enum Weapon { Sword, Pickaxe, Axe, Lantern }

/// <summary>What <see cref="Carried"/> keeps between games.</summary>
public sealed class CarriedSave
{
    public List<Weapon> Owned { get; set; } = new();
    /// <summary>The place in the column held (see <see cref="Carried.HeldIndex"/>; -1: the hand is empty).</summary>
    public int Held { get; set; } = -1;
    /// <summary>Whether the lantern is in the left hand.</summary>
    public bool Lantern { get; set; }
}

/// <summary>
/// What the player has and holds. One column (the user's design of 14 October 2026): the tools
/// first, in places of their own (<see cref="Tools"/>: the sword, the pickaxe, the axe), then the
/// inventory's slots (a material held is a block to set), and past them the empty hand; the wheel
/// goes through the tools, the slots with something in them and the empty hand in turn, the
/// number keys take the tools. The lantern is not in the column: it is taken in the left hand
/// and put away again (<see cref="ToggleLantern"/>), whatever the right hand holds.
/// </summary>
public sealed class Carried
{
    private static readonly Weapon[] Start = [Weapon.Sword, Weapon.Pickaxe, Weapon.Axe, Weapon.Lantern]; // owned from the first moment
    private readonly List<Weapon> _owned = [.. Start];
    private readonly List<Weapon> _tools = [Weapon.Sword, Weapon.Pickaxe, Weapon.Axe];
    private int _held;

    public IReadOnlyList<Weapon> Owned => _owned;
    /// <summary>The tools in the column, in their order (what is owned, but the lantern).</summary>
    public IReadOnlyList<Weapon> Tools => _tools;
    /// <summary>The place in the column held: a tool (0 to <see cref="Tools"/>.Count − 1), an inventory slot after them, or -1 (the hand is empty).</summary>
    public int HeldIndex => _held;
    /// <summary>The tool in the right hand, if it holds one.</summary>
    public Weapon? Held => _held >= 0 && _held < _tools.Count ? _tools[_held] : null;
    /// <summary>The inventory slot in the right hand, if it holds a material.</summary>
    public int? HeldSlot => _held >= _tools.Count ? _held - _tools.Count : null;
    /// <summary>Whether the lantern is in the left hand.</summary>
    public bool LanternLit { get; private set; }

    /// <summary>A weapon found: owned from now on (once).</summary>
    public bool Add(Weapon weapon)
    {
        if (_owned.Contains(weapon)) return false;
        _owned.Add(weapon);
        Sorted();
        return true;
    }

    private void Sorted()
    {
        _tools.Clear();
        _tools.AddRange(_owned.Where(w => w != Weapon.Lantern));
    }

    /// <summary>The lantern taken in the left hand, or put away (if it is owned).</summary>
    public void ToggleLantern()
    {
        if (_owned.Contains(Weapon.Lantern)) LanternLit = !LanternLit;
    }

    /// <summary>
    /// One step of the wheel: the next place (or the one before) among the tools, the slots of
    /// <paramref name="slots"/> that have something in them (<paramref name="filled"/>) and the empty hand.
    /// </summary>
    public void Scroll(int step, int slots = 0, Func<int, bool>? filled = null)
    {
        var places = Places(slots, filled);
        int at = places.IndexOf(_held);
        if (at < 0) at = places.Count - 1; // (from a slot just emptied: as from the empty hand)
        _held = places[((at + step) % places.Count + places.Count) % places.Count];
    }

    private List<int> Places(int slots, Func<int, bool>? filled)
    {
        var places = Enumerable.Range(0, _tools.Count).ToList();
        for (int i = 0; i < slots; i++)
            if (filled?.Invoke(i) == true) places.Add(_tools.Count + i);
        places.Add(-1);
        return places;
    }

    /// <summary>A number key: the tool at that place (none past the last: nothing changes).</summary>
    public void Hold(int tool)
    {
        if (tool >= 0 && tool < _tools.Count) _held = tool;
    }

    /// <summary>A tool by its name (if owned).</summary>
    public void Hold(Weapon tool) => Hold(_tools.IndexOf(tool));

    /// <summary>The hand emptied (into the water, or a slot held run out).</summary>
    public void Empty() => _held = -1;

    /// <summary>An inventory slot taken in the hand.</summary>
    public void HoldSlot(int slot) => _held = _tools.Count + slot;

    public CarriedSave Save() => new() { Owned = [.. _owned], Held = _held, Lantern = LanternLit };

    /// <summary>
    /// A save without this (or with nothing owned) is a fresh start: the sword, in the hand. What a
    /// game starts with is owned whatever the save says (one written before the pickaxe, the axe or the lantern gains them).
    /// </summary>
    public void Load(CarriedSave? save)
    {
        _owned.Clear();
        _owned.AddRange(save is { Owned.Count: > 0 } ? save.Owned.Union(Start) : Start);
        Sorted();
        _held = save is { Owned.Count: > 0 } ? Math.Max(save.Held, -1) : 0;
        LanternLit = save?.Lantern ?? false;
    }
}
