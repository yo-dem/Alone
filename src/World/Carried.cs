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
    /// <summary>The apples gathered (in the objects' column).</summary>
    public int Apples { get; set; }
}

/// <summary>
/// What the player has and holds: the tools (<see cref="Tools"/>: the sword, the pickaxe, the axe,
/// the bow (21 October 2026), held in the left hand),
/// then the empty hand; the wheel goes through them in turn, the number keys take the tools. The
/// lantern is not among them: it is taken in the left hand and put away again
/// (<see cref="ToggleLantern"/>), whatever the right hand holds. (Until 15 October 2026 the
/// inventory's slots came after the tools: a material held was a block to set.) Since 24 October 2026
/// the apples walked over are gathered (<see cref="Apples"/>, in the objects' column with the arrows);
/// after the tools the wheel goes to them, and held (<see cref="HoldsApple"/>) one is eaten with the
/// left button: the hand holds the next while any is left, as a stack in a hand in Minecraft.
/// </summary>
public sealed class Carried
{
    private static readonly Weapon[] Start = [Weapon.Sword, Weapon.Pickaxe, Weapon.Axe, Weapon.Bow, Weapon.Lantern]; // owned from the first moment
    private readonly List<Weapon> _owned = [.. Start];
    private readonly List<Weapon> _tools = [Weapon.Sword, Weapon.Pickaxe, Weapon.Axe, Weapon.Bow];
    private int _held;

    public IReadOnlyList<Weapon> Owned => _owned;
    /// <summary>The tools in the column, in their order (what is owned, but the lantern).</summary>
    public IReadOnlyList<Weapon> Tools => _tools;
    /// <summary>The place held: a tool (0 to <see cref="Tools"/>.Count − 1), or -1 (the hand is empty).</summary>
    public int HeldIndex => _held;
    /// <summary>The tool in the right hand, if it holds one.</summary>
    public Weapon? Held => _held >= 0 && _held < _tools.Count ? _tools[_held] : null;
    /// <summary>Whether the lantern is in the left hand.</summary>
    public bool LanternLit { get; private set; }
    /// <summary>The apples gathered.</summary>
    public int Apples { get; private set; }
    /// <summary>The place of the apples among those the wheel goes through (after the tools).</summary>
    public int ApplePlace => _tools.Count;
    /// <summary>Whether the hand holds an apple.</summary>
    public bool HoldsApple => _held == ApplePlace && Apples > 0;

    /// <summary>An apple walked over: into the column.</summary>
    public void Gather() => Apples++;

    /// <summary>The apple in the hand eaten: the next in the hand if any is left, else the hand is empty.</summary>
    public void AteApple()
    {
        if (Apples > 0) Apples--;
        if (Apples == 0 && _held == ApplePlace) _held = -1;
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
        _tools.AddRange(_owned.Where(w => w != Weapon.Lantern));
    }

    /// <summary>The lantern taken in the left hand, or put away (if it is owned).</summary>
    public void ToggleLantern()
    {
        if (_owned.Contains(Weapon.Lantern)) LanternLit = !LanternLit;
    }

    /// <summary>One step of the wheel: the next place (or the one before) among the tools, the apples (when there are any) and the empty hand.</summary>
    public void Scroll(int step)
    {
        // (Places: the tools, the apples, the empty hand last.)
        int count = _tools.Count + 2, empty = _tools.Count + 1, at = _held < 0 || _held > ApplePlace ? empty : _held;
        do at = ((at + step) % count + count) % count;
        while (at == ApplePlace && Apples == 0);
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

    public CarriedSave Save() => new() { Owned = [.. _owned], Held = _held, Lantern = LanternLit, Apples = Apples };

    /// <summary>
    /// A save without this (or with nothing owned) is a fresh start: the sword, in the hand. What a
    /// game starts with is owned whatever the save says (one written before the pickaxe, the axe or the lantern gains them).
    /// </summary>
    public void Load(CarriedSave? save)
    {
        _owned.Clear();
        _owned.AddRange(save is { Owned.Count: > 0 } ? save.Owned.Union(Start) : Start);
        Sorted();
        Apples = Math.Max(0, save?.Apples ?? 0);
        _held = save is { Owned.Count: > 0 } ? (save.Held >= 0 && save.Held < _tools.Count || save.Held == ApplePlace && Apples > 0 ? save.Held : -1) : 0;
        LanternLit = save?.Lantern ?? false;
    }
}
