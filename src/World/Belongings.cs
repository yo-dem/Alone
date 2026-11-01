namespace Alone.World;

/// <summary>What can be collected (more to come: blocks, what skeletons and hunted animals leave). (Arrow, 1, was
/// among them until 24 October 2026: not held in the hand, they are only the bow's count, <see cref="Carried.Arrows"/>.)
/// Since 25 October 2026 the tools are things too, in the places like the rest ("nessuna distinzione tra
/// un'accetta o una mela"): one to a place.</summary>
public enum Item { None, Apple = 2, Wood = 3, Sword = 10, Bow = 11, Axe = 12, Pickaxe = 13, Steel = 14 }

/// <summary>A place for things: what is in it and how many (none: <see cref="Item.None"/>, 0).</summary>
public record struct Slot(Item Item, int Count)
{
    public readonly bool Empty => Item == Item.None || Count <= 0;
}

/// <summary>
/// What the player has (24 October 2026, the user's design; since 25 October, "cambiamo paradigma"):
/// <see cref="BeltSize"/> places always shown in a column on the left, numbered (the number keys and
/// the wheel take them in the hand), the last (<see cref="HandPlace"/>) set a little apart; and a bag of <see cref="BagSize"/> opened
/// with TAB. Any thing may lie on any place (since 25 October 2026, evening: "anche gli slot usati per i
/// tool possano essere usati per le mele... anche i tool possono essere messi a piacere in ciascuno
/// slot"; until then the first four took only tools). Things are moved with clicks: clicked on a
/// place what it holds is taken up (<see cref="Lifted"/>; with the right button half of it,
/// <see cref="LiftHalf"/>), clicked on another it is put down, joined to the same thing up to
/// <see cref="StackMost"/> or swapped (<see cref="Drop"/>); while taken up, the right button leaves one
/// (<see cref="PutOne"/>); clicked out of the bag it is thrown to the ground (<see cref="Throw"/>, <see cref="Dropped"/>).
/// One starts with the bow alone, in the hand; the other tools and an apple wait in the wardrobe of the first tower
/// (<see cref="Stock"/>; until 1 November 2026 one started with all of it on the belt and in the bag).
/// </summary>
public sealed class Belongings
{
    public const int BeltSize = 5, BagSize = 20, StackMost = 100, StartApples = 5, WardrobeApples = 1; // (BeltSize 4 until the tools joined it, then 8 for an afternoon; StackMost 64, as Minecraft, until 25 October 2026)
    public const int ToolPlaces = 4, HandPlace = ToolPlaces;
    private readonly Slot[] _places = new Slot[BeltSize + BagSize]; // (the belt first, then the bag)
    // (A store opened beside the bag, its places after the bag's: the wardrobe of the tower, 28 October 2026, "deve potersi
    // aprire e fornire nuovo spazio per inserire oggetti, come le armi i tools o le mele". What is collected never goes there.)
    private Slot[]? _store;

    public Belongings() => Reset();

    /// <summary>A place: 0 to <see cref="BeltSize"/> − 1 the belt, then the bag, then the store opened beside it (<see cref="Attach"/>).</summary>
    public Slot this[int place] => At(place);
    public int Count => _places.Length + (_store?.Length ?? 0);
    /// <summary>The belt's and the bag's places (the store's come after them).</summary>
    public int OwnCount => _places.Length;
    private ref Slot At(int place) => ref place < _places.Length ? ref _places[place] : ref _store![place - _places.Length];

    /// <summary>A store's places opened beside the bag (a wardrobe), or none: what is taken up goes back first.</summary>
    public void Attach(Slot[]? store)
    {
        PutBack();
        _store = store;
    }

    /// <summary>A tool taken off the belt and the bag (it was found in a store at loading: a tool is one).</summary>
    public void Remove(Item tool)
    {
        int at = Find(tool);
        if (at >= 0) _places[at] = default;
    }
    /// <summary>What a click has taken up in the open bag (it goes with the cursor), if anything.</summary>
    public Slot Lifted { get; private set; }
    private int _liftedFrom = -1;

    /// <summary>The tools, one of each to a place, in their order on the belt at a new game; last the fire steel, in the bag (1 November 2026: "crea un oggetto acciarino nella mia borsa").</summary>
    public static readonly Item[] Tools = [Item.Sword, Item.Bow, Item.Axe, Item.Pickaxe, Item.Steel];

    /// <summary>How many of a thing one place holds: a tool alone.</summary>
    public static int StackOf(Item item) => Tools.Contains(item) ? 1 : StackMost;


    /// <summary>As at a new game (1 November 2026: "si deve partire con solo l'arco in mano"): the bow on the first place, nothing else.</summary>
    public void Reset()
    {
        Array.Clear(_places);
        _places[0] = new(Item.Bow, 1);
        _places[^1] = new(Item.Steel, 1);
        (Lifted, _liftedFrom) = (default, -1);
    }

    /// <summary>A store filled at a new game ("tutti i tool e una mela devono essere nell'armadio della prima torre"): every tool not carried, and an apple.</summary>
    public void Stock(Slot[] store)
    {
        Array.Clear(store);
        int at = 0;
        foreach (var tool in Tools) if (Find(tool) < 0) store[at++] = new(tool, 1);
        store[at] = new(Item.Apple, WardrobeApples);
    }

    /// <summary>Everything at hand, as one started until 1 November 2026: the tools on the belt, the hand empty, the apples in the bag (the checks and the test views).</summary>
    public void AllAtHand()
    {
        Array.Clear(_places);
        for (int i = 0; i < ToolPlaces; i++) _places[i] = new(Tools[i], 1);
        _places[BeltSize] = new(Item.Apple, StartApples);
        _places[^1] = new(Item.Steel, 1);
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
    /// empty one in the bag (an empty place of the belt stays empty: it may be the hand, held free). The pieces of what one breaks go
    /// on the belt first, on one like them or an empty place, then as the rest (31 October 2026: "deve finire in uno slot disponibile
    /// del mio inventario a mano. Se non ce ne sono disponibili deve finire nella borsa"). Returns how many found no room.
    /// </summary>
    public int Add(Item item, int count = 1)
    {
        if (BeltFirst(item))
        {
            for (int i = 0; i < BeltSize && count > 0; i++)
                if (_places[i].Item == item && _places[i].Count < StackOf(item)) count -= Put(i, item, count);
            for (int i = 0; i < BeltSize && count > 0; i++)
                if (_places[i].Empty) count -= Put(i, item, count);
        }
        for (int i = 0; i < _places.Length && count > 0; i++)
            if (_places[i].Item == item && _places[i].Count < StackOf(item)) count -= Put(i, item, count);
        for (int i = BeltSize; i < _places.Length && count > 0; i++)
            if (_places[i].Empty) count -= Put(i, item, count);
        return count;
    }

    private static bool BeltFirst(Item item) => item == Item.Wood; // (a stone, when there is one, beside it)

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
        if (place < 0 || place >= Count) return;
        var here = At(place);
        if (Lifted.Empty)
        {
            if (here.Empty) return;
            (Lifted, _liftedFrom, At(place)) = (here, place, default);
            return;
        }
        if (here.Empty) (At(place), Lifted) = (Lifted, default);
        else if (here.Item == Lifted.Item && StackOf(here.Item) > 1)
        {
            int room = Math.Min(Lifted.Count, StackOf(here.Item) - here.Count);
            At(place) = here with { Count = here.Count + room };
            Lifted = Lifted.Count > room ? Lifted with { Count = Lifted.Count - room } : default;
        }
        else (At(place), Lifted) = (Lifted, here);
        if (Lifted.Empty) _liftedFrom = -1;
    }

    /// <summary>
    /// What is taken up put down with a second click (a drag and drop for an afternoon of 25 October 2026): on a place it is put
    /// down, joined or swapped, and what was there, or what does not fit, stays taken up, as Minecraft (26 October
    /// 2026, "voglio che il secondo oggetto... sia nella mia mano": until then it went where the first came from);
    /// anywhere else it goes back.
    /// </summary>
    public void Drop(int? place)
    {
        if (Lifted.Empty) return;
        if (place is { } p) Click(p);
        else PutBack();
    }

    /// <summary>
    /// Half of what a place holds taken up (the right button, 25 October 2026: "dividerli a metà e
    /// prenderne metà"), the larger half when odd, as Minecraft; a single one, all of it.
    /// </summary>
    public void LiftHalf(int place)
    {
        if (place < 0 || place >= Count || !Lifted.Empty || At(place).Empty) return;
        var here = At(place);
        int half = (here.Count + 1) / 2;
        (Lifted, _liftedFrom) = (here with { Count = half }, place);
        At(place) = here.Count > half ? here with { Count = here.Count - half } : default;
    }

    /// <summary>
    /// One of what is lifted left on a place (the right button while something is taken up: "lascia sullo slot un
    /// solo elemento dello stack"), if it may lie there: empty, or the same thing with room.
    /// </summary>
    public void PutOne(int place)
    {
        if (place < 0 || place >= Count || Lifted.Empty) return;
        var here = At(place);
        if (!here.Empty && (here.Item != Lifted.Item || here.Count >= StackOf(here.Item))) return;
        At(place) = new(Lifted.Item, (here.Empty ? 0 : here.Count) + 1);
        Lifted = Lifted.Count > 1 ? Lifted with { Count = Lifted.Count - 1 } : default;
        if (Lifted.Empty) _liftedFrom = -1;
    }

    /// <summary>
    /// What is taken up clicked out of the bag and the column: thrown away ("permetti di gettare gli
    /// oggetti"), to fall to the ground (<see cref="Dropped"/>). A tool is never thrown: it goes back. What was thrown.
    /// </summary>
    public Slot Throw()
    {
        if (Lifted.Empty) return default;
        if (Tools.Contains(Lifted.Item)) { PutBack(); return default; }
        var thrown = Lifted;
        (Lifted, _liftedFrom) = (default, -1);
        return thrown;
    }

    /// <summary>The bag closed with something lifted: back where it came from (joined to what is left there), or wherever there is room.</summary>
    public void PutBack()
    {
        if (Lifted.Empty) return;
        var (lifted, from) = (Lifted, _liftedFrom);
        (Lifted, _liftedFrom) = (default, -1);
        if (from >= 0 && from < Count && (At(from).Empty || At(from).Item == lifted.Item && At(from).Count + lifted.Count <= StackOf(lifted.Item)))
            At(from) = lifted with { Count = (At(from).Empty ? 0 : At(from).Count) + lifted.Count };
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
        (Lifted, _liftedFrom) = (default, -1);
        var astray = new List<Slot>();
        for (int i = 0; i < saved.Count; i++)
        {
            if (saved[i].Empty || !Enum.IsDefined(saved[i].Item)) continue;
            var slot = saved[i] with { Count = Math.Min(saved[i].Count, StackOf(saved[i].Item)) };
            bool tool = Tools.Contains(slot.Item);
            if (i < _places.Length && !(tool && Find(slot.Item) >= 0)) _places[i] = slot;
            else if (!tool) astray.Add(slot);
        }
        // (Every tool once: one missing comes back in the bag; a thing past the places of an older save goes
        // to the bag.)
        foreach (var tool in Tools) if (Find(tool) < 0) Add(tool);
        foreach (var slot in astray) Add(slot.Item, slot.Count);
    }
}
