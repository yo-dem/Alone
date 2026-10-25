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
/// What the player has and holds (25 October 2026, "nessuna distinzione tra un'accetta o una mela"):
/// the right hand holds what is on one of the belt's places (<see cref="Things"/>: the tools among the
/// rest, the bow too with its arrows, <see cref="Arrows"/>), chosen by the number keys (1 to
/// <see cref="Belongings.BeltSize"/>, an empty place too) or the wheel (the places that hold something,
/// then the empty hand); an apple held is eaten with the left button. The lantern is not among them: it
/// is taken in the left hand and put away again (<see cref="ToggleLantern"/>), whatever the right hand
/// holds. (Until 25 October 2026 the tools were a column, or a group of the bar, apart from the things.)
/// </summary>
public sealed class Carried
{
    private static readonly Weapon[] Start = [Weapon.Sword, Weapon.Bow, Weapon.Axe, Weapon.Pickaxe, Weapon.Lantern]; // owned from the first moment
    private readonly List<Weapon> _owned = [.. Start];
    private int _held;

    public IReadOnlyList<Weapon> Owned => _owned;
    /// <summary>What is held and collected: the belt and the bag.</summary>
    public Belongings Things { get; } = new();
    /// <summary>The arrows for the bow: not a thing held, only a count, shown in the bow's box wherever it is (24 October 2026); <see cref="World.Arrows.Store"/>.</summary>
    public int Arrows { get; set; } = StartArrows;
    public const int StartArrows = 10;
    /// <summary>The belt's place chosen (0 to <see cref="Belongings.BeltSize"/> − 1), or -1 (the empty hand, past the last on the wheel).</summary>
    public int HeldIndex => _held;
    /// <summary>The thing in the right hand, if any.</summary>
    public Item HeldItem => _held >= 0 && _held < Belongings.BeltSize && !Things[_held].Empty ? Things[_held].Item : Item.None;
    /// <summary>The tool in the right hand, if it holds one.</summary>
    public Weapon? Held => ToolOf(HeldItem);
    /// <summary>Whether the hand holds an apple.</summary>
    public bool HoldsApple => HeldItem == Item.Apple;
    /// <summary>Whether the right hand holds nothing.</summary>
    public bool EmptyHand => HeldItem == Item.None;
    /// <summary>Whether the lantern is in the left hand.</summary>
    public bool LanternLit { get; private set; }

    /// <summary>The tool a thing is, if it is one.</summary>
    public static Weapon? ToolOf(Item item) => item switch
    {
        Item.Sword => Weapon.Sword, Item.Bow => Weapon.Bow, Item.Axe => Weapon.Axe, Item.Pickaxe => Weapon.Pickaxe, _ => null,
    };

    /// <summary>The thing a tool is.</summary>
    public static Item ItemOf(Weapon tool) => tool switch
    {
        Weapon.Sword => Item.Sword, Weapon.Bow => Item.Bow, Weapon.Axe => Item.Axe, Weapon.Pickaxe => Item.Pickaxe, _ => Item.None,
    };

    /// <summary>The apple in the hand eaten: the next in the hand while the place has any.</summary>
    public void AteApple()
    {
        if (HoldsApple) Things.TakeFrom(_held);
    }

    /// <summary>The lantern taken in the left hand, or put away (if it is owned).</summary>
    public void ToggleLantern()
    {
        if (_owned.Contains(Weapon.Lantern)) LanternLit = !LanternLit;
    }

    /// <summary>One step of the wheel: the next place (or the one before) among the belt's places that hold something, and the empty hand.</summary>
    public void Scroll(int step)
    {
        int empty = Belongings.BeltSize, count = empty + 1, at = _held < 0 || _held > empty ? empty : _held;
        do at = ((at + step) % count + count) % count;
        while (at < empty && Things[at].Empty);
        _held = at == empty ? -1 : at;
    }

    /// <summary>A number key: the belt's place at that number (empty or not; none past the last: nothing changes).</summary>
    public void Hold(int place)
    {
        if (place >= 0 && place < Belongings.BeltSize) _held = place;
    }

    /// <summary>A tool by its name, if it is on the belt.</summary>
    public void Hold(Weapon tool)
    {
        int at = Things.Find(ItemOf(tool));
        if (at >= 0 && at < Belongings.BeltSize) _held = at;
    }

    /// <summary>The hand emptied (into the water).</summary>
    public void Empty() => _held = -1;

    public CarriedSave Save() => new() { Owned = [.. _owned], Held = _held, Lantern = LanternLit, Things = Things.Save(), Arrows = Arrows };

    /// <summary>
    /// A save without this is a fresh start: the sword, in the hand. The lantern is owned whatever the
    /// save says; every tool is on some place (<see cref="Belongings.Load"/>).
    /// </summary>
    public void Load(CarriedSave? save)
    {
        _owned.Clear();
        _owned.AddRange(save is { Owned.Count: > 0 } ? save.Owned.Union(Start) : Start);
        Things.Load(save?.Things);
        Arrows = Math.Max(0, save?.Arrows ?? StartArrows);
        _held = save is { Owned.Count: > 0 } ? (save.Held >= 0 && save.Held < Belongings.BeltSize ? save.Held : -1) : 0;
        LanternLit = save?.Lantern ?? false;
    }
}
