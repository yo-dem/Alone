namespace Alone.World;

/// <summary>What can be held in the hand (more are to be found in the world later).</summary>
public enum Weapon { Sword, Pickaxe, Axe, Lantern }

/// <summary>What <see cref="Carried"/> keeps between games.</summary>
public sealed class CarriedSave
{
    public List<Weapon> Owned { get; set; } = new();
    /// <summary>Which of <see cref="Owned"/> is in the hand (-1: none, the hand is empty).</summary>
    public int Held { get; set; } = -1;
}

/// <summary>
/// The weapons the player has and the one in the hand. A game starts with a sword, held, a
/// pickaxe (it breaks blocks), an axe (it fells trees) and a lantern (it gives light); the wheel
/// goes through the empty hand and each weapon owned in turn.
/// </summary>
public sealed class Carried
{
    private static readonly Weapon[] Start = [Weapon.Sword, Weapon.Pickaxe, Weapon.Axe, Weapon.Lantern]; // owned from the first moment
    private readonly List<Weapon> _owned = [.. Start];
    private int _held;

    public IReadOnlyList<Weapon> Owned => _owned;
    /// <summary>Which of <see cref="Owned"/> is in the hand (-1: the hand is empty).</summary>
    public int HeldIndex => _held;
    public Weapon? Held => _held >= 0 ? _owned[_held] : null;

    /// <summary>A weapon found: owned from now on (once).</summary>
    public bool Add(Weapon weapon)
    {
        if (_owned.Contains(weapon)) return false;
        _owned.Add(weapon);
        return true;
    }

    /// <summary>One step of the wheel: the next choice (or the one before), the empty hand among them.</summary>
    public void Scroll(int step)
    {
        int choices = _owned.Count + 1; // (the empty hand is choice 0)
        _held = ((_held + 1 + step) % choices + choices) % choices - 1;
    }

    /// <summary>A number key: the weapon owned at that place, or past the last one the empty hand.</summary>
    public void Hold(int choice)
    {
        if (choice >= 0 && choice <= _owned.Count) _held = choice < _owned.Count ? choice : -1;
    }

    public CarriedSave Save() => new() { Owned = [.. _owned], Held = _held };

    /// <summary>
    /// A save without this (or with nothing owned) is a fresh start: the sword, in the hand. What a
    /// game starts with is owned whatever the save says (one written before the pickaxe, the axe or the lantern gains them).
    /// </summary>
    public void Load(CarriedSave? save)
    {
        _owned.Clear();
        _owned.AddRange(save is { Owned.Count: > 0 } ? save.Owned.Union(Start) : Start);
        _held = save is { Owned.Count: > 0 } ? Math.Clamp(save.Held, -1, _owned.Count - 1) : 0;
    }
}
