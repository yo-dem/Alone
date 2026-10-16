using System.Numerics;
using Alone.World;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// Draws the trees with instancing: one batch per model variant and level of detail, each a mesh
/// plus a buffer of instances (position, yaw, scale). The instance lists are re-sorted into
/// detail levels when the set of trees changes or the camera has moved a few metres: on the thread
/// pool (it took ~7 ms for ~100k instances, a hitch every few metres), then uploaded here.
/// Each batch's instances are grouped by the direction they lie in from the camera (the near ones
/// first, then <see cref="Sectors"/> slices around it), so <see cref="Draw"/> skips the slices
/// out of view; the shadow pass still draws them all.
/// </summary>
public sealed unsafe class TreeRenderer : IDisposable
{
    private const int FloatsPerInstance = 5;
    private const float ResortDistance = 8f;

    // Detail level by distance: full below the first, medium below the second (these also cast
    // shadows, the shadow map covering about that far), simple below the third, a silhouette beyond.
    private static readonly float[] LodDistances = [50f, 170f, 380f];

    // Direction slices around the camera. Trees nearer than NearRadius are always drawn; farther
    // ones only when their slice is within the view, with SliceMargin to spare for their crowns and
    // for the camera moving up to ResortDistance (and a frame or two of sorting) before the next sort.
    private const int Sectors = 16;
    private const float NearRadius = 40f;
    private const float SliceMargin = 0.5f;

    private sealed class Batch
    {
        public uint Vao, MeshVbo, InstanceVbo, StemVbo; // (StemVbo: 0 for what does not bend)
        public int VertexCount, InstanceCount;
        // First instance of each group (0 = near, 1.. = the slices; the total at the end), as uploaded.
        public readonly int[] GroupStart = new int[Sectors + 2];
        // Filled by the sort on the thread pool, read here once it is done.
        public readonly List<float>[] Groups = Enumerable.Range(0, Sectors + 1).Select(_ => new List<float>()).ToArray();
        public readonly List<float> Instances = new();
        public readonly int[] SortedStart = new int[Sectors + 2];
    }

    private readonly GL _gl;
    private readonly Batch[,] _batches;
    private int _version = -1;
    private Vector3 _sortedAt = new(float.MaxValue);
    private Task? _sorting;

    /// <summary>A replacement world field must be sorted even if its version matches the previous field.</summary>
    public void Invalidate() => _version = -1;

    public TreeRenderer(GL gl)
    {
        _gl = gl;
        _batches = new Batch[TreeModels.VariantCount, TreeModels.LodCount + 1];
        for (int v = 0; v < TreeModels.VariantCount; v++)
        {
            for (int lod = 0; lod < TreeModels.LodCount; lod++)
                _batches[v, lod] = CreateBatch(TreeModels.Build(v, lod), false);
            _batches[v, JointLod] = CreateBatch(TreeModels.Bends(v) ? TreeModels.Build(v, 0) : [], TreeModels.Bends(v));
        }
    }

    // One more level of detail, before the first: flowers and reeds within JointRadius of the camera
    // (so round the player, with room for the camera's distance and for ResortDistance) are drawn
    // with joints along their stems (TreeModels.Jointed, several times the vertices) and bend to
    // who walks through them; farther off nothing is near enough to the player to bend.
    private const int JointLod = TreeModels.LodCount;
    private const float JointRadius = 20f;

    public void Update(TreeField field, Vector3 camera)
    {
        if (_sorting is { } sorting)
        {
            if (!sorting.IsCompleted) return;
            _sorting = null;
            sorting.Wait(); // (rethrows what went wrong)
            Upload();
        }
        var moved = new Vector2(camera.X - _sortedAt.X, camera.Z - _sortedAt.Z);
        if (field.Version == _version && moved.LengthSquared() < ResortDistance * ResortDistance) return;
        _version = field.Version;
        _sortedAt = camera;
        var cells = field.Snapshot();
        _sorting = Task.Run(() => Sort(cells, camera));
    }

    // Sorts the instances into the batches' groups (on the thread pool: the batches' lists are its own meanwhile).
    private void Sort(TreeInstance[][] cells, Vector3 camera)
    {
        foreach (var batch in _batches)
            foreach (var group in batch.Groups) group.Clear();
        foreach (var trees in cells)
        foreach (var tree in trees)
        {
            float dx = tree.Position.X - camera.X, dz = tree.Position.Z - camera.Z;
            float distance = MathF.Sqrt(dx * dx + dz * dz);
            if (distance > TreeField.Radius || distance > TreeModels.MaxDistance(tree.Variant)) continue;
            int lod = 0;
            while (lod < LodDistances.Length && distance >= LodDistances[lod]) lod++;
            if (distance < JointRadius && TreeModels.Bends(tree.Variant)) lod = JointLod;
            int group = distance < NearRadius ? 0 : 1 + Sector(MathF.Atan2(dz, dx));
            var list = _batches[tree.Variant, lod].Groups[group];
            list.Add(tree.Position.X);
            list.Add(tree.Position.Y);
            list.Add(tree.Position.Z);
            list.Add(tree.Yaw);
            list.Add(tree.Scale);
        }

        foreach (var batch in _batches)
        {
            batch.Instances.Clear();
            for (int g = 0; g <= Sectors; g++)
            {
                batch.SortedStart[g] = batch.Instances.Count / FloatsPerInstance;
                batch.Instances.AddRange(batch.Groups[g]);
            }
            batch.SortedStart[Sectors + 1] = batch.Instances.Count / FloatsPerInstance;
        }
    }

    private void Upload()
    {
        foreach (var batch in _batches)
        {
            int count = batch.Instances.Count / FloatsPerInstance;
            if (count == 0 && batch.InstanceCount == 0) continue;
            Array.Copy(batch.SortedStart, batch.GroupStart, batch.GroupStart.Length);
            batch.InstanceCount = count;
            _gl.BindBuffer(BufferTargetARB.ArrayBuffer, batch.InstanceVbo);
            var data = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(batch.Instances);
            fixed (float* p = data)
                _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(data.Length * sizeof(float)), p, BufferUsageARB.DynamicDraw);
        }
    }

    private static int Sector(float angle) =>
        Math.Clamp((int)((angle + MathF.PI) / MathF.Tau * Sectors), 0, Sectors - 1);

    private readonly bool[] _visible = new bool[Sectors];

    /// <summary>Per detail level, the instances and vertices the last <see cref="Draw"/> sent (for measuring).</summary>
    public readonly (int Instances, long Vertices)[] Drawn = new (int, long)[TreeModels.LodCount + 1];
    private int _drawingLod = -1;

    /// <summary>
    /// Draws the trees in view: <paramref name="look"/> is the view direction, the field of view
    /// vertical. <paramref name="floating"/>
    /// is told, before each variant, whether it floats on the water (<see cref="TreeModels.Floats"/>),
    /// and <paramref name="bending"/> which variant it is if it leans away from the player (<see cref="TreeModels.Bends"/>; -1 if not).
    /// </summary>
    public void Draw(Vector3 look, float verticalFov, float aspect, Action<bool>? floating = null, Action<int>? bending = null)
    {
        bool floats = false, bends = false;
        floating?.Invoke(false);
        bending?.Invoke(-1);
        // The horizontal half-angle of the view, widened as the view tilts (the frustum then
        // reaches farther to the sides at the ground); looking steeply up or down, everything.
        float pitch = MathF.Asin(Math.Clamp(look.Y, -1f, 1f));
        float halfView = MathF.Atan(MathF.Tan(verticalFov / 2) * aspect) + MathF.Abs(pitch) * 0.6f + SliceMargin;
        bool all = MathF.Abs(pitch) > 0.8f;
        float yaw = MathF.Atan2(look.Z, look.X);
        for (int s = 0; s < Sectors; s++)
        {
            float center = -MathF.PI + (s + 0.5f) * MathF.Tau / Sectors;
            float delta = MathF.Abs(MathF.IEEERemainder(center - yaw, MathF.Tau));
            _visible[s] = all || delta <= halfView + MathF.PI / Sectors;
        }

        Array.Clear(Drawn);
        for (int v = 0; v < _batches.GetLength(0); v++)
        for (int lod = 0; lod < _batches.GetLength(1); lod++)
        {
            var batch = _batches[v, lod];
            _drawingLod = lod;
            if (batch.InstanceCount == 0) continue;
            if (TreeModels.Floats(v) != floats) floating?.Invoke(floats = !floats);
            // (Only the jointed plants round the player bend: the rest must not pay for it in the shader.)
            bool bendsNow = lod == JointLod && TreeModels.Bends(v);
            if (bendsNow) bending?.Invoke(v);
            else if (bends) bending?.Invoke(-1);
            bends = bendsNow;
            // The near group, then each run of visible slices in one draw (the groups are contiguous).
            int runStart = 0, runEnd = batch.GroupStart[1];
            for (int s = 0; s < Sectors; s++)
            {
                if (_visible[s])
                {
                    runEnd = batch.GroupStart[s + 2];
                    continue;
                }
                DrawRange(batch, runStart, runEnd - runStart);
                runStart = runEnd = batch.GroupStart[s + 2];
            }
            DrawRange(batch, runStart, runEnd - runStart);
        }
        _drawingLod = -1;
        if (floats) floating?.Invoke(false);
        if (bends) bending?.Invoke(-1);
    }

    /// <summary>The trees near the camera, for the shadow map (same vertex layout, read by its instanced path).</summary>
    public void DrawShadowCasters()
    {
        for (int v = 0; v < TreeModels.VariantCount; v++)
        {
            if (!TreeModels.CastsShadow(v)) continue;
            DrawBatch(_batches[v, JointLod]);
            DrawBatch(_batches[v, 0]);
            DrawBatch(_batches[v, 1]);
        }
    }

    private void DrawBatch(Batch batch) => DrawRange(batch, 0, batch.InstanceCount);

    // Draws instances first..first+count (GL 3.3 has no base instance: the instance attributes
    // are pointed at the first one).
    private void DrawRange(Batch batch, int first, int count)
    {
        if (count <= 0) return;
        if (_drawingLod >= 0) Drawn[_drawingLod] = (Drawn[_drawingLod].Instances + count, Drawn[_drawingLod].Vertices + (long)count * batch.VertexCount);
        _gl.BindVertexArray(batch.Vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, batch.InstanceVbo);
        uint stride = FloatsPerInstance * sizeof(float);
        Attribute(5, 4, stride, first * FloatsPerInstance);
        Attribute(6, 1, stride, first * FloatsPerInstance + 4);
        _gl.DrawArraysInstanced(PrimitiveType.Triangles, 0, (uint)batch.VertexCount, (uint)count);
    }

    private Batch CreateBatch(float[] mesh, bool bends)
    {
        if (bends) mesh = TreeModels.Jointed(mesh);
        var batch = new Batch
        {
            Vao = _gl.GenVertexArray(),
            MeshVbo = _gl.GenBuffer(),
            InstanceVbo = _gl.GenBuffer(),
            VertexCount = mesh.Length / TreeModels.FloatsPerVertex,
        };
        _gl.BindVertexArray(batch.Vao);

        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, batch.MeshVbo);
        fixed (float* p = mesh)
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(mesh.Length * sizeof(float)), p, BufferUsageARB.StaticDraw);
        uint stride = TreeModels.FloatsPerVertex * sizeof(float);
        Attribute(0, 3, stride, 0);  // position
        Attribute(1, 3, stride, 3);  // normal
        Attribute(2, 3, stride, 6);  // colour
        Attribute(3, 1, stride, 9);  // emissive
        Attribute(4, 1, stride, 10); // sway
        if (bends)
        {
            // The joints of flowers and reeds, beside the mesh (the rest leaves attribute 7 off: zero, no bending).
            float[] stems = TreeModels.Stems(mesh);
            batch.StemVbo = _gl.GenBuffer();
            _gl.BindBuffer(BufferTargetARB.ArrayBuffer, batch.StemVbo);
            fixed (float* p = stems)
                _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(stems.Length * sizeof(float)), p, BufferUsageARB.StaticDraw);
            Attribute(7, 3, 3 * sizeof(float), 0); // stem foot x, z and how far the vertex follows it
        }

        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, batch.InstanceVbo);
        uint instanceStride = FloatsPerInstance * sizeof(float);
        Attribute(5, 4, instanceStride, 0); // position, yaw
        Attribute(6, 1, instanceStride, 4); // scale
        _gl.VertexAttribDivisor(5, 1);
        _gl.VertexAttribDivisor(6, 1);

        _gl.BindVertexArray(0);
        return batch;
    }

    private void Attribute(uint index, int size, uint stride, int offsetFloats)
    {
        _gl.VertexAttribPointer(index, size, VertexAttribPointerType.Float, false, stride, (void*)(offsetFloats * sizeof(float)));
        _gl.EnableVertexAttribArray(index);
    }

    public void Dispose()
    {
        foreach (var batch in _batches)
        {
            _gl.DeleteBuffer(batch.MeshVbo);
            _gl.DeleteBuffer(batch.InstanceVbo);
            if (batch.StemVbo != 0) _gl.DeleteBuffer(batch.StemVbo);
            _gl.DeleteVertexArray(batch.Vao);
        }
    }
}
