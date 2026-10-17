using System.Numerics;
using Alone.Rendering;

namespace Alone.World;

public enum TerrainBrush { Raise, Lower, Flatten, Smooth }
public readonly record struct MapBrush(float Radius, float Softness, float Strength)
{
    public float Weight(float distance)
    {
        if (distance >= Radius) return 0f;
        float inner = Radius * (1f - Math.Clamp(Softness, 0.01f, 1f));
        float t = Math.Clamp((distance - inner) / MathF.Max(0.01f, Radius - inner), 0f, 1f);
        return 1f - t * t * (3f - 2f * t);
    }
    public void Validate()
    {
        if (!float.IsFinite(Radius) || Radius is < 1f or > 100f || !float.IsFinite(Softness) || Softness is < 0f or > 1f
            || !float.IsFinite(Strength) || Strength is < 0f or > 200f) throw new ArgumentOutOfRangeException(nameof(MapBrush));
    }
}

public readonly record struct MapPaletteEntry(int Variant, int Percent);

public sealed partial class MapEditor
{
    public void Sculpt(TerrainField field, Vector2 at, MapBrush brush, TerrainBrush mode, float seconds, float level)
    {
        brush.Validate();
        if (!float.IsFinite(seconds) || seconds <= 0 || !float.IsFinite(level)) return;
        var before = Snapshot.Terrain;
        var samples = new List<MapGridPoint>();
        float spacing = before.Spacing;
        var area = MapArea.Around(at, brush.Radius);
        float H(float x, float z) => field.NaturalHeight(x, z) + before.Sample(x, z);
        foreach (var (x, z) in area.Cells(spacing))
        {
            var p = new Vector2(x * spacing, z * spacing);
            float weight = brush.Weight(Vector2.Distance(at, p));
            if (weight <= 0f) continue;
            float h = H(p.X, p.Y), next = h;
            float amount = brush.Strength * Math.Min(seconds, 1f) * weight;
            if (mode == TerrainBrush.Raise) next += amount;
            if (mode == TerrainBrush.Lower) next -= amount;
            if (mode == TerrainBrush.Flatten) next = float.Lerp(h, level, 1f - MathF.Exp(-amount));
            if (mode == TerrainBrush.Smooth)
            {
                float average = (H(p.X - spacing, p.Y) + H(p.X + spacing, p.Y) + H(p.X, p.Y - spacing) + H(p.X, p.Y + spacing)) / 4f;
                next = float.Lerp(h, average, 1f - MathF.Exp(-amount));
            }
            float delta = Math.Clamp(next - field.NaturalHeight(p.X, p.Y), -1500f, 1500f);
            if (MathF.Abs(delta - (before.At(x, z) ?? 0f)) > 1e-5f) samples.Add(new(x, z, delta));
        }
        var after = before.With(samples);
        if (ReferenceEquals(before, after)) return;
        // Authored instances follow the changed surface, retaining their deliberate height offset.
        var objects = Snapshot.Objects.Select(o =>
        {
            if (!area.Expand(spacing).Contains(o.Position.X, o.Position.Z) || o.Kind == MapObjectKind.Tree && TreeModels.Floats(o.Variant)) return o;
            float delta = after.Sample(o.Position.X, o.Position.Z) - before.Sample(o.Position.X, o.Position.Z);
            return delta == 0f ? o : o with { Position = o.Position + new Vector3(0, delta, 0) };
        });
        var spawn = Snapshot.Spawn;
        if (spawn is { } start) spawn = start + Vector3.UnitY * (after.Sample(start.X, start.Z) - before.Sample(start.X, start.Z));
        Commit(new(Snapshot.Hidden, objects, spawn, after, Snapshot.Paths));
    }

    public void PaintPath(Vector2 at, MapBrush brush, bool erase, Func<float, float, float> naturalWear)
    {
        brush.Validate();
        var changes = new List<MapGridPoint>();
        foreach (var (x, z) in MapArea.Around(at, brush.Radius).Cells(1f))
        {
            float w = brush.Weight(Vector2.Distance(at, new Vector2(x, z)));
            if (w <= 0f) continue;
            float previous = Snapshot.Paths.At(x, z) ?? naturalWear(x, z);
            float next = erase ? MathF.Min(previous, 1f - w) : MathF.Max(previous, w);
            // Explicit zero overrides are needed to erase the procedural path too.
            if (next != previous || erase && Snapshot.Paths.At(x, z) is null) changes.Add(new(x, z, next));
        }
        var paths = Snapshot.Paths.With(changes);
        if (!ReferenceEquals(paths, Snapshot.Paths)) Commit(Snapshot.Copy(paths: paths));
    }

    public IReadOnlyList<MapObject> AddPatch(TerrainField terrain, Vector2 center, MapBrush brush, IReadOnlyList<MapPaletteEntry> palette,
        int count, float scaleVariation = 0.2f, float baseScale = 1f, float yaw = 0f)
    {
        brush.Validate();
        if (!float.IsFinite(baseScale) || baseScale is < 0.02f or > 30f || !float.IsFinite(yaw))
            throw new ArgumentOutOfRangeException(nameof(baseScale));
        var entries = palette.Where(e => e.Percent > 0 && e.Variant >= 0 && e.Variant < TreeModels.VariantCount).ToArray();
        if (entries.Length == 0 || count <= 0) return [];
        count = Math.Clamp(count, 1, 500);
        int total = entries.Sum(e => e.Percent);
        // Largest remainders give the requested proportions over the whole patch, not an unlucky
        // random roll per plant (the positions and orientations still have a deterministic stream).
        var counts = entries.Select(e => (int)((long)count * e.Percent / total)).ToArray();
        foreach (int i in Enumerable.Range(0, entries.Length).OrderByDescending(i => (long)count * entries[i].Percent % total).Take(count - counts.Sum())) counts[i]++;
        uint random = unchecked((uint)(Seed * 7919 + _nextId * 104729 + 17));
        float R() { random ^= random << 13; random ^= random >> 17; random ^= random << 5; return (random & 0xFFFFFF) / 16777216f; }
        var added = new List<MapObject>();
        float maxSpacing = entries.Max(e => MapCatalog.PatchSpacing(e.Variant, baseScale * (1f + Math.Clamp(scaleVariation, 0f, 0.8f))));
        // Include previous stamps so repeated passes cannot pack new clumps between old roots.
        var occupied = Snapshot.Objects.Where(o => o.Kind == MapObjectKind.Tree)
            .Select(o => (At: new Vector2(o.Position.X, o.Position.Z), Spacing: MapCatalog.PatchSpacing(o.Variant, o.Scale.X)))
            .Where(o => Vector2.Distance(center, o.At) <= brush.Radius + (maxSpacing + o.Spacing) * 0.5f).ToList();
        for (int species = 0; species < entries.Length; species++)
        for (int n = 0; n < counts[species]; n++)
        {
            int variant = entries[species].Variant;
            bool placed = false;
            for (int attempt = 0; attempt < 48 && !placed; attempt++)
            {
                float angle = R() * MathF.Tau, radius = MathF.Sqrt(R()) * brush.Radius;
                var at = center + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius;
                if (R() > brush.Weight(radius)) continue;
                float y = terrain.Height(at.X, at.Y);
                if (!MapCatalog.CanPlace(terrain, variant, at)) continue;
                float scale = Math.Clamp(baseScale * (1f + (R() * 2f - 1f) * Math.Clamp(scaleVariation, 0f, 0.8f)), 0.02f, 30f);
                float spacing = MapCatalog.PatchSpacing(variant, scale);
                if (occupied.Any(o => { float apart = (spacing + o.Spacing) * 0.5f; return Vector2.DistanceSquared(o.At, at) < apart * apart; })) continue;
                if (TreeModels.Floats(variant)) y = TerrainField.WaterLevel;
                added.Add(new(_nextId++, MapObjectKind.Tree, variant, new(at.X, y - (TreeModels.Floats(variant) ? 0f : 0.03f), at.Y), new(scale), yaw + R() * MathF.Tau));
                occupied.Add((at, spacing));
                placed = true;
            }
        }
        if (added.Count > 0) Commit(Snapshot.Copy(objects: Snapshot.Objects.Concat(added)));
        return added;
    }
}

public static class MapCatalog
{
    public static float PatchSpacing(int variant, float scale)
    {
        float trunk = TreeModels.TrunkRadius(variant);
        float spacing = trunk > 0f ? Math.Clamp(trunk * 18f, 2.5f, 9f)
            : variant == TreeModels.VariantOf(TreeModels.Decoration.Reeds) ? 2.5f : 1.5f;
        return spacing * scale;
    }

    public static bool CanPlace(TerrainField terrain, int variant, Vector2 at)
    {
        float y = terrain.Height(at.X, at.Y);
        if (TreeModels.Floats(variant)) return y < TerrainField.WaterLevel - 0.15f && y > TerrainField.WaterLevel - 8f;
        if (variant == TreeModels.VariantOf(TreeModels.Decoration.Reeds))
            return y >= TerrainField.WaterLevel + 0.05f && y <= TerrainField.WaterLevel + 2.5f;
        return y >= TerrainField.WaterLevel + 0.15f;
    }

    public static string Name(MapObject o) => o.Kind switch
    {
        MapObjectKind.Tree => TreeModels.NameOf(o.Variant),
        MapObjectKind.Stone => $"Roccia {o.Variant + 1}",
        _ => o.Variant switch { 0 => "Maialini", 1 => "Pulcini", _ => "Conigli" },
    };
}
