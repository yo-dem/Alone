namespace Alone.World;

/// <summary>A stack in an inventory slot, as saved.</summary>
public readonly record struct SlotSave(Resource Resource, int Count);

/// <summary>
/// What the player carries: <see cref="SlotCount"/> slots, each holding a stack of one material
/// (as much as <see cref="Resources.StackLimit"/>: a jar of seeds holds 100). Picked-up material
/// joins its stack, then the first empty slot.
/// </summary>
public sealed class Inventory
{
    public static readonly string[] Names = ["Legno", "Pietra", "Cristallo", "Semi d'erba", "Vetro", "Semi di canna", "Frutti", "Intonaco", "Tegole", "Assi", "Mattoni", "Pietra squadrata", "Selciato", "Piastrelle", "Parquet", "Ardesia", "Legno dipinto", "Assi chiare", "Lastre"];
    public const int SlotCount = 8;

    private readonly Amount?[] _slots = new Amount?[SlotCount];

    public void Clear() => Array.Clear(_slots);

    public Amount? this[int slot] => _slots[slot];

    /// <summary>How much of a material there is, over all slots.</summary>
    public int Count(Resource resource)
    {
        int total = 0;
        foreach (var slot in _slots)
            if (slot is { } s && s.Resource == resource) total += s.Count;
        return total;
    }

    /// <summary>Whether there is a stack of this material with room left, or an empty slot to put it in.</summary>
    public bool HasRoomFor(Resource resource) =>
        _slots.Any(s => s is null || (s.Value.Resource == resource && s.Value.Count < resource.StackLimit()));

    /// <summary>
    /// Adds to the material's stacks while they have room, then to the first empty slots; false if
    /// not all of it found room (what did stays).
    /// </summary>
    public bool Add(Resource resource, int count)
    {
        int limit = resource.StackLimit();
        for (int pass = 0; pass < 2 && count > 0; pass++)
            for (int i = 0; i < SlotCount && count > 0; i++)
            {
                if (pass == 0 ? _slots[i] is not { } a || a.Resource != resource : _slots[i] is not null) continue;
                int have = _slots[i]?.Count ?? 0, put = (int)Math.Min(count, (long)limit - have);
                if (put <= 0) continue;
                _slots[i] = new Amount(resource, have + put);
                count -= put;
            }
        return count == 0;
    }

    /// <summary>Takes some of a material (from the last stacks first), if there is enough.</summary>
    public bool Take(Resource resource, int count)
    {
        if (Count(resource) < count) return false;
        for (int i = SlotCount - 1; i >= 0 && count > 0; i--)
        {
            if (_slots[i] is not { } s || s.Resource != resource) continue;
            int taken = Math.Min(count, s.Count);
            count -= taken;
            _slots[i] = s.Count == taken ? null : s with { Count = s.Count - taken };
        }
        return true;
    }

    public List<SlotSave?> Save() => _slots.Select(s => s is { } a ? new SlotSave(a.Resource, a.Count) : (SlotSave?)null).ToList();

    public void Load(IReadOnlyList<SlotSave?> slots)
    {
        Array.Clear(_slots);
        for (int i = 0; i < Math.Min(slots.Count, SlotCount); i++)
            if (slots[i] is { Count: > 0 } s && Enum.IsDefined(s.Resource)) _slots[i] = new Amount(s.Resource, s.Count);
    }
}
