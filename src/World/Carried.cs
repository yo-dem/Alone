namespace Alone.World;

/// <summary>What can be held in the hand (more are to be found in the world later).</summary>
public enum Weapon { Sword, Pickaxe, Axe, Lantern, Bow }

/// <summary>What <see cref="Carried"/> keeps between games.</summary>
public sealed class CarriedSave
{
    public List<Weapon> Owned { get; set; } = new();
    /// <summary>The place held (see <see cref="Carried.HeldIndex"/>; -1: the hand is empty).</summary>
    public int Held { get; set; } = -1;
    /// <summary>Whether the lantern is in the left hand.</summary>
    public bool Lantern { get; set; }
    /// <summary>What is collected, the belt then the bag (none: as at a new game).</summary>
    public List<Slot>? Things { get; set; }
    /// <summary>The arrows for the bow (none: as at a new game).</summary>
    public int? Arrows { get; set; }
}

/// <summary>
/// What the player has and holds: the tools (<see cref="Tools"/>: the sword, the bow, the axe, the
/// pickaxe, in that order since 24 October 2026), then the places of the belt (<see cref="Things"/>:
/// what is collected, an apple held is eaten with the left button), then the empty hand; the wheel
/// goes through them in turn (past the belt's empty places), the number keys take the tools. The
/// lantern is not among them: it is taken in the left hand and put away again
/// (<see cref="ToggleLantern"/>), whatever the right hand holds. (Until 15 October 2026 the
/// inventory's slots came after the tools: a material held was a block to set.)
/// </summary>
public sealed class Carried
{
    private static readonly Weapon[] Start = [Weapon.Sword, Weapon.Bow, Weapon.Axe, Weapon.Pickaxe, Weapon.Lantern]; // owned from the first moment, in the column's order
    private readonly List<Weapon> _owned = [.. Start];
    private readonly List<Weapon> _tools = [Weapon.Sword, Weapon.Bow, Weapon.Axe, Weapon.Pickaxe];
    private int _held;

    public IReadOnlyList<Weapon> Owned => _owned;
    /// <summary>The tools in the column, in their order (what is owned, but the lantern).</summary>
    public IReadOnlyList<Weapon> Tools => _tools;
    /// <summary>What is collected: the belt and the bag.</summary>
    public Belongings Things { get; } = new();
    /// <summary>The arrows for the bow: not a thing held, only a count, shown in the bow's box (24 October 2026); <see cref="World.Arrows.Store"/>.</summary>
    public int Arrows { get; set; } = StartArrows;
    public const int StartArrows = 10;
    /// <summary>The place held: a tool (0 to <see cref="Tools"/>.Count − 1), a place of the belt (<see cref="BeltStart"/> on), or -1 (the hand is empty).</summary>
    public int HeldIndex => _held;
    /// <summary>The tool in the right hand, if it holds one.</summary>
    public Weapon? Held => _held >= 0 && _held < _tools.Count ? _tools[_held] : null;
    /// <summary>Where the belt's places begin among those held.</summary>
    public int BeltStart => _tools.Count;
    /// <summary>The belt's place held (0 to <see cref="Belongings.BeltSize"/> − 1), if one is.</summary>
    public int? BeltHeld => _held >= BeltStart && _held < BeltStart + Belongings.BeltSize ? _held - BeltStart : null;
    /// <summary>The thing in the right hand (from the belt), if any.</summary>
    public Item HeldItem => BeltHeld is { } b && !Things[b].Empty ? Things[b].Item : Item.None;
    /// <summary>Whether the hand holds an apple.</summary>
    public bool HoldsApple => HeldItem == Item.Apple;
    /// <summary>Whether the right hand holds nothing.</summary>
    public bool EmptyHand => Held is null && HeldItem == Item.None;
    /// <summary>Whether the lantern is in the left hand.</summary>
    public bool LanternLit { get; private set; }

    /// <summary>The apple in the hand eaten: the next in the hand while the place has any.</summary>
    public void AteApple()
    {
        if (HoldsApple) Things.TakeFrom(BeltHeld!.Value);
    }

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
        _tools.AddRange(Start.Where(_owned.Contains).Concat(_owned.Except(Start)).Where(w => w != Weapon.Lantern));
    }

    /// <summary>The lantern taken in the left hand, or put away (if it is owned).</summary>
    public void ToggleLantern()
    {
        if (_owned.Contains(Weapon.Lantern)) LanternLit = !LanternLit;
    }

    /// <summary>One step of the wheel: the next place (or the one before) among the tools, the belt's places that hold something, and the empty hand.</summary>
    public void Scroll(int step)
    {
        int empty = BeltStart + Belongings.BeltSize, count = empty + 1, at = _held < 0 || _held > empty ? empty : _held;
        do at = ((at + step) % count + count) % count;
        while (at >= BeltStart && at < empty && Things[at - BeltStart].Empty);
        _held = at == empty ? -1 : at;
    }

    /// <summary>A number key: the tool at that place (none past the last: nothing changes).</summary>
    public void Hold(int tool)
    {
        if (tool >= 0 && tool < _tools.Count) _held = tool;
    }

    /// <summary>A tool by its name (if owned).</summary>
    public void Hold(Weapon tool) => Hold(_tools.IndexOf(tool));

    /// <summary>The hand emptied (into the water).</summary>
    public void Empty() => _held = -1;

    public CarriedSave Save() => new() { Owned = [.. _owned], Held = _held, Lantern = LanternLit, Things = Things.Save(), Arrows = Arrows };

    /// <summary>
    /// A save without this (or with nothing owned) is a fresh start: the sword, in the hand. What a
    /// game starts with is owned whatever the save says (one written before the pickaxe, the axe or the lantern gains them).
    /// </summary>
    public void Load(CarriedSave? save)
    {
        _owned.Clear();
        _owned.AddRange(save is { Owned.Count: > 0 } ? save.Owned.Union(Start) : Start);
        Sorted();
        Things.Load(save?.Things);
        Arrows = Math.Max(0, save?.Arrows ?? StartArrows);
        _held = save is { Owned.Count: > 0 } ? (save.Held >= 0 && save.Held < BeltStart + Belongings.BeltSize ? save.Held : -1) : 0;
        LanternLit = save?.Lantern ?? false;
    }
}
