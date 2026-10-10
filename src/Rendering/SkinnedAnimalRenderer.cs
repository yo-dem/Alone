using System.Buffers.Binary;
using System.Numerics;
using System.Text.Json;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// The playable animal of the Quaternius Ultimate Animated Animals pack (the fox): a glTF mesh
/// with a skeleton, its clips sampled and its vertices skinned on the CPU every frame (a few
/// thousand vertices, one animal), then drawn by the object shader like any other thing.
/// </summary>
public sealed unsafe class SkinnedAnimalRenderer : IDisposable
{
    private readonly record struct Pose(Vector3 Position, Quaternion Rotation, Vector3 Scale)
    {
        public static Pose Blend(Pose a, Pose b, float t) => new(
            Vector3.Lerp(a.Position, b.Position, t), Quaternion.Slerp(a.Rotation, b.Rotation, t), Vector3.Lerp(a.Scale, b.Scale, t));
        public Matrix4x4 Matrix => Matrix4x4.CreateScale(Scale) * Matrix4x4.CreateFromQuaternion(Rotation) * Matrix4x4.CreateTranslation(Position);
    }

    private sealed class Track
    {
        public required float[] Times;
        public required float[] Values;
        public int Components;

        public Vector4 At(float seconds)
        {
            int next = Array.BinarySearch(Times, seconds);
            if (next < 0) next = ~next;
            if (next >= Times.Length) next = Times.Length - 1;
            int previous = Math.Max(0, next - 1);
            float span = Times[next] - Times[previous];
            float blend = span > 0f ? Math.Clamp((seconds - Times[previous]) / span, 0f, 1f) : 0f;
            float Component(int i) => i < Components
                ? float.Lerp(Values[previous * Components + i], Values[next * Components + i], blend) : 0f;
            return new Vector4(Component(0), Component(1), Component(2), Component(3));
        }
    }

    private sealed class Clip
    {
        public float Duration;
        public Track?[] Translation = [], Rotation = [];
    }

    // How tall the animal stands, ears included (metres).
    private const float Height = 0.9f;
    // The jump clip: the paws leave the ground, the top of the leap, the paws touch again (seconds).
    private const float JumpLeaves = 0.42f, JumpTop = 0.71f, JumpLands = 0.92f;
    // A nod or a shake of the head (the pack has no such clips): a few swings in a row.
    private const float GestureSeconds = 0.9f, GestureCycles = 3f;
    private const int Stride = 10;

    private readonly GL _gl;
    private readonly Shader _shadowShader;
    private readonly uint _vao, _vbo, _ebo;
    private readonly int _indexCount;
    private readonly byte[] _buffer;
    private readonly JsonElement[] _views, _accessors;
    private readonly string[] _names;
    private readonly int[] _parents, _order;
    private readonly Pose[] _rest;
    private readonly Dictionary<string, Clip> _clips = new();
    private readonly int[] _joints;
    private readonly Matrix4x4[] _inverseBind, _world, _skin;
    private readonly float[] _restPositions, _restNormals, _weights, _vertices;
    private readonly ushort[] _influences;
    private readonly Matrix4x4 _fit;
    private readonly int _body, _head, _neck;

    private float _idleTime, _eatTime, _stride, _walkBlend, _runBlend, _air, _airProgress = 0.5f, _eatBlend;
    private bool _positive;
    private float _gestureTime = -1f;

    public SkinnedAnimalRenderer(GL gl, string file)
    {
        _gl = gl;
        _shadowShader = new Shader(gl, TerrainShaders.ObjectVertex, "#version 330 core\nvoid main() { }\n");
        byte[] bytes = File.ReadAllBytes(file);
        if (BinaryPrimitives.ReadUInt32LittleEndian(bytes) != 0x46546C67) throw new InvalidDataException("Not a GLB file");
        int jsonLength = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(12));
        using var document = JsonDocument.Parse(bytes.AsMemory(20, jsonLength));
        var root = document.RootElement;
        int binaryAt = 20 + jsonLength;
        _buffer = bytes.AsSpan(binaryAt + 8, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(binaryAt))).ToArray();
        _views = root.GetProperty("bufferViews").EnumerateArray().Select(e => e.Clone()).ToArray();
        _accessors = root.GetProperty("accessors").EnumerateArray().Select(e => e.Clone()).ToArray();

        var nodes = root.GetProperty("nodes").EnumerateArray().ToArray();
        _names = nodes.Select(e => e.TryGetProperty("name", out var name) ? name.GetString() ?? "" : "").ToArray();
        _rest = nodes.Select(e => new Pose(ReadVec3(e, "translation", Vector3.Zero), ReadQuat(e), ReadVec3(e, "scale", Vector3.One))).ToArray();
        _parents = Enumerable.Repeat(-1, nodes.Length).ToArray();
        for (int i = 0; i < nodes.Length; i++)
            if (nodes[i].TryGetProperty("children", out var children))
                foreach (var child in children.EnumerateArray()) _parents[child.GetInt32()] = i;
        // (Parents before children, whatever order the file lists them in.)
        int Depth(int node) => _parents[node] < 0 ? 0 : 1 + Depth(_parents[node]);
        _order = Enumerable.Range(0, nodes.Length).OrderBy(Depth).ToArray();
        _world = new Matrix4x4[nodes.Length];
        _body = Array.IndexOf(_names, "Body");
        _head = Array.IndexOf(_names, "Head");
        _neck = Array.IndexOf(_names, "Neck2");

        var skin = root.GetProperty("skins")[0];
        _joints = skin.GetProperty("joints").EnumerateArray().Select(e => e.GetInt32()).ToArray();
        float[] bind = Floats(skin.GetProperty("inverseBindMatrices").GetInt32(), 16);
        _inverseBind = new Matrix4x4[_joints.Length];
        // (glTF stores column-major matrices for column vectors: read in order, they are the
        // row-vector matrices System.Numerics wants.)
        for (int i = 0; i < _joints.Length; i++)
        {
            var m = bind.AsSpan(i * 16, 16);
            _inverseBind[i] = new Matrix4x4(m[0], m[1], m[2], m[3], m[4], m[5], m[6], m[7], m[8], m[9], m[10], m[11], m[12], m[13], m[14], m[15]);
        }
        _skin = new Matrix4x4[_joints.Length];

        // One mesh, a primitive per material: the pack colours by material, with no texture.
        var materials = root.GetProperty("materials").EnumerateArray().Select(m =>
        {
            var c = m.GetProperty("pbrMetallicRoughness").GetProperty("baseColorFactor");
            return new Vector3(c[0].GetSingle(), c[1].GetSingle(), c[2].GetSingle());
        }).ToArray();
        List<float> positions = new(), normals = new(), weights = new(), colors = new();
        List<ushort> influences = new();
        List<uint> indices = new();
        foreach (var primitive in root.GetProperty("meshes")[0].GetProperty("primitives").EnumerateArray())
        {
            var attributes = primitive.GetProperty("attributes");
            uint first = (uint)(positions.Count / 3);
            positions.AddRange(Floats(attributes.GetProperty("POSITION").GetInt32(), 3));
            normals.AddRange(Floats(attributes.GetProperty("NORMAL").GetInt32(), 3));
            weights.AddRange(Floats(attributes.GetProperty("WEIGHTS_0").GetInt32(), 4));
            influences.AddRange(Shorts(attributes.GetProperty("JOINTS_0").GetInt32(), 4).Select(i => (ushort)i));
            indices.AddRange(Shorts(primitive.GetProperty("indices").GetInt32(), 1).Select(i => first + (uint)i));
            var color = materials[primitive.GetProperty("material").GetInt32()];
            for (uint i = first; i < positions.Count / 3; i++) colors.AddRange([color.X, color.Y, color.Z]);
        }
        _restPositions = positions.ToArray();
        _restNormals = normals.ToArray();
        _weights = weights.ToArray();
        _influences = influences.ToArray();
        int count = _restPositions.Length / 3;
        _vertices = new float[count * Stride];
        for (int i = 0; i < count; i++) colors.CopyTo(i * 3, _vertices, i * Stride + 6, 3);
        _indexCount = indices.Count;

        foreach (var animation in root.GetProperty("animations").EnumerateArray())
        {
            string name = animation.GetProperty("name").GetString()!;
            if (name.Contains('|')) continue; // (the file holds every clip twice, once under the armature's name)
            var clip = new Clip { Translation = new Track?[nodes.Length], Rotation = new Track?[nodes.Length] };
            var samplers = animation.GetProperty("samplers").EnumerateArray().ToArray();
            foreach (var channel in animation.GetProperty("channels").EnumerateArray())
            {
                var sampler = samplers[channel.GetProperty("sampler").GetInt32()];
                var target = channel.GetProperty("target");
                string path = target.GetProperty("path").GetString()!;
                if (path is not ("translation" or "rotation")) continue;
                int components = path == "rotation" ? 4 : 3;
                var track = new Track
                {
                    Times = Floats(sampler.GetProperty("input").GetInt32(), 1),
                    Values = Floats(sampler.GetProperty("output").GetInt32(), components),
                    Components = components,
                };
                (path == "rotation" ? clip.Rotation : clip.Translation)[target.GetProperty("node").GetInt32()] = track;
                clip.Duration = MathF.Max(clip.Duration, track.Times[^1]);
            }
            _clips[name] = clip;
        }

        // The model as it stands still gives its size and which way it faces: it is set on its
        // paws, Height tall, nose along +Z.
        for (int i = 0; i < _rest.Length; i++) _world[i] = Matrix4x4.Identity;
        Skin(n => Sample("Idle", n, 0f));
        Vector3 low = new(float.MaxValue), high = new(float.MinValue);
        for (int i = 0; i < count; i++)
        {
            var p = new Vector3(_vertices[i * Stride], _vertices[i * Stride + 1], _vertices[i * Stride + 2]);
            low = Vector3.Min(low, p);
            high = Vector3.Max(high, p);
        }
        bool backwards = _world[_head].Translation.Z < _world[_body].Translation.Z;
        _fit = Matrix4x4.CreateTranslation(-(low.X + high.X) / 2f, -low.Y, -_world[_body].Translation.Z)
            * Matrix4x4.CreateRotationY(backwards ? MathF.PI : 0f) * Matrix4x4.CreateScale(Height / (high.Y - low.Y));

        _vao = gl.GenVertexArray();
        _vbo = gl.GenBuffer();
        _ebo = gl.GenBuffer();
        gl.BindVertexArray(_vao);
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        fixed (float* p = _vertices) gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(_vertices.Length * sizeof(float)), p, BufferUsageARB.DynamicDraw);
        gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _ebo);
        var elements = indices.ToArray();
        fixed (uint* p = elements) gl.BufferData(BufferTargetARB.ElementArrayBuffer, (nuint)(elements.Length * sizeof(uint)), p, BufferUsageARB.StaticDraw);
        for (uint attribute = 0; attribute < 4; attribute++)
        {
            int size = attribute == 3 ? 1 : 3;
            gl.VertexAttribPointer(attribute, size, VertexAttribPointerType.Float, false, Stride * sizeof(float), (void*)((attribute == 3 ? 9 : attribute * 3) * sizeof(float)));
            gl.EnableVertexAttribArray(attribute);
        }
        gl.BindVertexArray(0);
    }

    public IReadOnlyCollection<string> AnimationNames => _clips.Keys;

    private static Vector3 ReadVec3(JsonElement node, string property, Vector3 fallback) => !node.TryGetProperty(property, out var v) ? fallback
        : new Vector3(v[0].GetSingle(), v[1].GetSingle(), v[2].GetSingle());

    private static Quaternion ReadQuat(JsonElement node) => !node.TryGetProperty("rotation", out var v) ? Quaternion.Identity
        : new Quaternion(v[0].GetSingle(), v[1].GetSingle(), v[2].GetSingle(), v[3].GetSingle());

    private (int Offset, int Count, int Type, int Stride) Accessor(int index, int bytes)
    {
        var accessor = _accessors[index];
        var view = _views[accessor.GetProperty("bufferView").GetInt32()];
        int offset = (view.TryGetProperty("byteOffset", out var baseOffset) ? baseOffset.GetInt32() : 0)
            + (accessor.TryGetProperty("byteOffset", out var localOffset) ? localOffset.GetInt32() : 0);
        int type = accessor.GetProperty("componentType").GetInt32();
        int width = type switch { 5121 => 1, 5123 => 2, 5125 or 5126 => 4, _ => throw new InvalidDataException("Unsupported component type") };
        return (offset, accessor.GetProperty("count").GetInt32(), type, view.TryGetProperty("byteStride", out var stride) ? stride.GetInt32() : bytes * width);
    }

    private float[] Floats(int accessorIndex, int components)
    {
        var (offset, count, type, stride) = Accessor(accessorIndex, components);
        if (type != 5126) throw new InvalidDataException("Expected float accessor");
        var values = new float[count * components];
        for (int i = 0; i < count; i++)
        for (int c = 0; c < components; c++) values[i * components + c] = BitConverter.ToSingle(_buffer, offset + i * stride + c * 4);
        return values;
    }

    private int[] Shorts(int accessorIndex, int components)
    {
        var (offset, count, type, stride) = Accessor(accessorIndex, components);
        var values = new int[count * components];
        for (int i = 0; i < count; i++)
        for (int c = 0; c < components; c++) values[i * components + c] = type switch
        {
            5121 => _buffer[offset + i * stride + c],
            5123 => BinaryPrimitives.ReadUInt16LittleEndian(_buffer.AsSpan(offset + i * stride + c * 2)),
            5125 => (int)BinaryPrimitives.ReadUInt32LittleEndian(_buffer.AsSpan(offset + i * stride + c * 4)),
            _ => throw new InvalidDataException("Expected integer accessor"),
        };
        return values;
    }

    private Pose Sample(string name, int node, float seconds)
    {
        var clip = _clips[name];
        Pose pose = _rest[node];
        if (clip.Translation[node] is { } translation)
        {
            var v = translation.At(seconds);
            pose = pose with { Position = new Vector3(v.X, v.Y, v.Z) };
        }
        if (clip.Rotation[node] is { } rotation)
        {
            var v = rotation.At(seconds);
            pose = pose with { Rotation = Quaternion.Normalize(new Quaternion(v.X, v.Y, v.Z, v.W)) };
        }
        return pose;
    }

    private float Length(string name) => _clips[name].Duration;

    /// <summary>The animal says yes (a nod) or no (a shake of the head).</summary>
    public void Gesture(bool positive)
    {
        _positive = positive;
        _gestureTime = 0f;
    }

    /// <param name="airborne">In the air of a jump or a fall (not swimming or flying).</param>
    /// <param name="stepHopPhase">The hop up a step (0 leaving, 0.75 landing, 1 settled), negative when not hopping.</param>
    /// <param name="stepDropPhase">The hop down a step, likewise.</param>
    /// <param name="eatProgress">How far through eating a fruit (0 to 1), negative when not eating.</param>
    public void Update(float dt, float horizontalSpeed, bool grounded, bool airborne, float verticalSpeed, float jumpSpeed, float stepHopPhase, float stepDropPhase, float eatProgress)
    {
        if (_gestureTime >= 0f && (_gestureTime += dt) >= GestureSeconds) _gestureTime = -1f;
        _idleTime = (_idleTime + dt) % Length("Idle");
        bool eating = eatProgress >= 0f;
        _eatTime = eating || _eatBlend > 0.02f ? (_eatTime + dt) % Length("Eating") : 0.45f; // (starts as the head goes down)
        _eatBlend = float.Lerp(_eatBlend, eating ? 1f : 0f, 1f - MathF.Exp(-9f * dt));

        // How far through a leap (0 leaving the ground, 0.5 at the top, 1 landing): a step hop
        // gives it by its phase, a jump or a fall by how fast the body rises or falls.
        float phase = stepHopPhase >= 0f ? stepHopPhase : stepDropPhase;
        bool hopping = phase >= 0f && phase < 0.75f;
        if (hopping) _airProgress = stepHopPhase >= 0f ? phase / 0.75f : 0.35f + 0.65f * phase / 0.75f;
        else if (airborne)
            _airProgress = float.Lerp(_airProgress, Math.Clamp(0.5f - 0.5f * verticalSpeed / jumpSpeed, 0f, 1f), 1f - MathF.Exp(-30f * dt));
        bool leaping = hopping || airborne;
        _air = float.Lerp(_air, leaping ? 1f : 0f, 1f - MathF.Exp(-(leaping ? 26f : 12f) * dt));

        float desiredWalk = grounded || hopping ? Math.Clamp(horizontalSpeed / 1.2f, 0f, 1f) : 0f;
        float desiredRun = grounded || hopping ? Math.Clamp((horizontalSpeed - 1.4f) / 2.5f, 0f, 1f) : 0f;
        float rate = 1f - MathF.Exp(-8f * dt);
        _walkBlend = float.Lerp(_walkBlend, desiredWalk, rate);
        _runBlend = float.Lerp(_runBlend, desiredRun, rate);
        if (!leaping) _stride = (_stride + dt * float.Lerp(1.15f, 1.9f, _runBlend)) % 1f;

        Skin(Posed);
    }

    private Pose Posed(int node)
    {
        Pose pose = Sample("Idle", node, _idleTime);
        if (_walkBlend > 0.001f) pose = Pose.Blend(pose, Sample("Walk", node, _stride * Length("Walk")), _walkBlend);
        if (_runBlend > 0.001f) pose = Pose.Blend(pose, Sample("Gallop", node, _stride * Length("Gallop")), _runBlend);
        if (_eatBlend > 0.001f) pose = Pose.Blend(pose, Sample("Eating", node, _eatTime), _eatBlend);
        if (_air > 0.001f)
        {
            float seconds = _airProgress < 0.5f ? float.Lerp(JumpLeaves, JumpTop, _airProgress * 2f) : float.Lerp(JumpTop, JumpLands, _airProgress * 2f - 1f);
            Pose leap = Sample("Gallop_Jump", node, seconds);
            // (The clip lifts the body through its leap; here the player's own motion does that.)
            if (node == _body) leap = leap with { Position = pose.Position };
            pose = Pose.Blend(pose, leap, _air);
        }
        if (_gestureTime >= 0f && (node == _head || node == _neck))
        {
            float fade = Math.Clamp(_gestureTime / 0.1f, 0f, 1f) * Math.Clamp((GestureSeconds - _gestureTime) / 0.15f, 0f, 1f);
            float swing = MathF.Sin(_gestureTime / GestureSeconds * GestureCycles * MathF.Tau) * fade * (node == _head ? 0.3f : 0.15f);
            // (Blender bones run along their Y: X nods, Z turns the head from side to side.)
            pose = pose with { Rotation = Quaternion.Normalize(pose.Rotation * Quaternion.CreateFromAxisAngle(_positive ? Vector3.UnitX : Vector3.UnitZ, swing)) };
        }
        return pose;
    }

    private void Skin(Func<int, Pose> posed)
    {
        foreach (int node in _order)
            _world[node] = posed(node).Matrix * (_parents[node] >= 0 ? _world[_parents[node]] : Matrix4x4.Identity);
        for (int j = 0; j < _joints.Length; j++) _skin[j] = _inverseBind[j] * _world[_joints[j]];
        int count = _restPositions.Length / 3;
        for (int i = 0; i < count; i++)
        {
            Matrix4x4 blend = default;
            for (int k = 0; k < 4; k++)
            {
                float weight = _weights[i * 4 + k];
                if (weight > 0f) blend += _skin[_influences[i * 4 + k]] * weight;
            }
            var position = Vector3.Transform(new Vector3(_restPositions[i * 3], _restPositions[i * 3 + 1], _restPositions[i * 3 + 2]), blend);
            var normal = Vector3.Normalize(Vector3.TransformNormal(new Vector3(_restNormals[i * 3], _restNormals[i * 3 + 1], _restNormals[i * 3 + 2]), blend));
            int at = i * Stride;
            (_vertices[at], _vertices[at + 1], _vertices[at + 2]) = (position.X, position.Y, position.Z);
            (_vertices[at + 3], _vertices[at + 4], _vertices[at + 5]) = (normal.X, normal.Y, normal.Z);
        }
        if (_vbo == 0) return; // (the first pose, taken before the buffers exist, to measure the model)
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        fixed (float* p = _vertices) _gl.BufferSubData(BufferTargetARB.ArrayBuffer, 0, (nuint)(_vertices.Length * sizeof(float)), p);
    }

    public void Draw(Shader shader, Vector3 feet, float heading)
    {
        shader.Set("uModel", _fit * Matrix4x4.CreateRotationY(MathF.PI / 2f - heading) * Matrix4x4.CreateTranslation(feet));
        _gl.BindVertexArray(_vao);
        _gl.DrawElements(PrimitiveType.Triangles, (uint)_indexCount, DrawElementsType.UnsignedInt, null);
        _gl.BindVertexArray(0);
    }

    public void DrawShadow(Matrix4x4 lightViewProjection, Vector3 feet, float heading)
    {
        _shadowShader.Use();
        _shadowShader.Set("uViewProj", lightViewProjection);
        Draw(_shadowShader, feet, heading);
    }

    public void Dispose()
    {
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteBuffer(_ebo);
        _gl.DeleteVertexArray(_vao);
        _shadowShader.Dispose();
    }
}
