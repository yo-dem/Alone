namespace Alone.World;

/// <summary>What can be collected (more to come: blocks, what skeletons and hunted animals leave). (Arrow, 1, was
/// among them until 24 October 2026: not held in the hand, they are only the bow's count, <see cref="Carried.Arrows"/>.)
/// Since 25 October 2026 the tools are things too, in the places like the rest ("nessuna distinzione tra
/// un'accetta o una mela"): one to a place.</summary>
public enum Item { None, Apple = 2, Sword = 10, Bow = 11, Axe = 12, Pickaxe = 13 }

/// <summary>A place for things: what is in it and how many (none: <see cref="Item.None"/>, 0).</summary>
public record struct Slot(Item Item, int Count)
{
    public readonly bool Empty => Item == Item.None || Count <= 0;
}

/// <summary>
/// What the player has (24 October 2026, the user's design; 25 October the tools among them):
/// <see cref="BeltSize"/> places always shown at the bottom of the screen, numbered (the number keys
/// and the wheel take them in the hand), and a bag of <see cref="BagSize"/> opened with TAB, where things
/// are dragged by hand: pressed on a place what it holds is taken up (<see cref="Lifted"/>), let go on
/// another it is put down, joined to the same thing or swapped (<see cref="Drop"/>). One starts with
/// the sword, the bow, the axe and the pickaxe, then <see cref="StartApples"/> apples, on the belt.
/// </summary>
public sealed class Belongings
{
    public const int BeltSize = 8, BagSize = 20, StackMost = 64, StartApples = 5; // (BeltSize 4 until the tools joined it)
    private readonly Slot[] _places = new Slot[BeltSize + BagSize]; // (the belt first, then the bag)

    public Belongings() => Reset();

    /// <summary>A place: 0 to <see cref="BeltSize"/> − 1 the belt, then the bag.</summary>
    public Slot this[int place] => _places[place];
    public int Count => _places.Length;
    /// <summary>What a click has taken up in the open bag (it goes with the cursor), if anything.</summary>
    public Slot Lifted { get; private set; }
    private int _liftedFrom = -1;

    /// <summary>The tools, in their order on the belt at a new game.</summary>
    public static readonly Item[] Tools = [Item.Sword, Item.Bow, Item.Axe, Item.Pickaxe];

    /// <summary>How many of a thing one place holds: a tool alone.</summary>
    public static int StackOf(Item item) => Tools.Contains(item) ? 1 : StackMost;

    /// <summary>As at a new game: the tools and the apples on the belt, the bag empty.</summary>
    public void Reset()
    {
        Array.Clear(_places);
        for (int i = 0; i < Tools.Length; i++) _places[i] = new(Tools[i], 1);
        _places[Tools.Length] = new(Item.Apple, StartApples);
        (Lifted, _liftedFrom) = (default, -1);
    }

    /// <summary>Where a thing is (the first place holding it; -1: in none, or on the cursor).</summary>
    public int Find(Item item) => Array.FindIndex(_places, p => p.Item == item && !p.Empty);

    /// <summary>How many of a thing there are, in all the places (and on the cursor).</summary>
    public int Total(Item item)
    {
        int n = Lifted.Item == item ? Lifted.Count : 0;
        foreach (var p in _places) if (p.Item == item) n += p.Count;
        return n;
    }

    /// <summary>
    /// Things collected: on a place with the same first (the belt before the bag), then the first
    /// empty one (the belt first). Returns how many found no room.
    /// </summary>
    public int Add(Item item, int count = 1)
    {
        for (int i = 0; i < _places.Length && count > 0; i++)
            if (_places[i].Item == item && _places[i].Count < StackOf(item)) count -= Put(i, item, count);
        for (int i = 0; i < _places.Length && count > 0; i++)
            if (_places[i].Empty) count -= Put(i, item, count);
        return count;
    }

    private int Put(int place, Item item, int count)
    {
        int room = Math.Min(count, StackOf(item) - (_places[place].Empty ? 0 : _places[place].Count));
        _places[place] = new(item, (_places[place].Empty ? 0 : _places[place].Count) + room);
        return room;
    }

    /// <summary>One of a thing used up: from the bag first, so the belt keeps its own longest. Whether there was one.</summary>
    public bool Take(Item item)
    {
        for (int i = _places.Length - 1; i >= 0; i--)
            if (_places[i].Item == item && _places[i].Count > 0) { TakeFrom(i); return true; }
        return false;
    }

    /// <summary>One taken from a place (the apple eaten from the hand).</summary>
    public void TakeFrom(int place)
    {
        var p = _places[place];
        _places[place] = p.Count > 1 ? p with { Count = p.Count - 1 } : default;
    }

    /// <summary>
    /// A click on a place in the open bag: nothing lifted, what it holds is taken up; else what is
    /// lifted is put down there, joined to the same thing, or swapped with what is there.
    /// </summary>
    public void Click(int place)
    {
        if (place < 0 || place >= _places.Length) return;
        var here = _places[place];
        if (Lifted.Empty)
        {
            if (here.Empty) return;
            (Lifted, _liftedFrom, _places[place]) = (here, place, default);
            return;
        }
        if (here.Empty) (_places[place], Lifted) = (Lifted, default);
        else if (here.Item == Lifted.Item && StackOf(here.Item) > 1)
        {
            int room = Math.Min(Lifted.Count, StackOf(here.Item) - here.Count);
            _places[place] = here with { Count = here.Count + room };
            Lifted = Lifted.Count > room ? Lifted with { Count = Lifted.Count - room } : default;
        }
        else (_places[place], Lifted) = (Lifted, here);
        if (Lifted.Empty) _liftedFrom = -1;
    }

    /// <summary>
    /// What is dragged let go (25 October 2026, "deve essere un drag and drop"): on a place it is put
    /// down, joined or swapped (what was there goes where the dragged came from); anywhere else, or what
    /// does not fit, goes back.
    /// </summary>
    public void Drop(int? place)
    {
        if (Lifted.Empty) return;
        if (place is { } p) Click(p);
        // (Swapped: what was there goes where the dragged came from.)
        PutBack();
    }

    /// <summary>The bag closed with something lifted: back where it came from, or wherever there is room.</summary>
    public void PutBack()
    {
        if (Lifted.Empty) return;
        var (lifted, from) = (Lifted, _liftedFrom);
        (Lifted, _liftedFrom) = (default, -1);
        if (from >= 0 && _places[from].Empty) _places[from] = lifted;
        else Add(lifted.Item, lifted.Count);
    }

    public List<Slot> Save()
    {
        PutBack();
        return [.. _places];
    }

    /// <summary>What was saved (none: as at a new game).</summary>
    public void Load(List<Slot>? saved)
    {
        if (saved is null || saved.Count == 0) { Reset(); return; }
        Array.Clear(_places);
        for (int i = 0; i < Math.Min(saved.Count, _places.Length); i++)
            _places[i] = saved[i].Empty || !Enum.IsDefined(saved[i].Item) ? default : saved[i] with { Count = Math.Min(saved[i].Count, StackOf(saved[i].Item)) };
        (Lifted, _liftedFrom) = (default, -1);
        // (Every tool is somewhere: one missing from an older save comes back in the first free place.)
        foreach (var tool in Tools) if (Find(tool) < 0) Add(tool);
    }
}
