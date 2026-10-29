using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using System.Text.Json;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// One animal of the Kenney Cube Pets pack: glTF node animation, sampled on the CPU for its few
/// rigid parts. The playable cat keeps its own pose here (<see cref="Update"/>, <see cref="Draw"/>);
/// animals of the world (the pigs) are drawn pose by pose with <see cref="DrawAt"/>.
/// </summary>
public sealed unsafe class KenneyPetRenderer : IDisposable
{
    private sealed class Part
    {
        public uint Vao, Vbo;
        public int Count;
    }

    private readonly record struct Pose(Vector3 Position, Quaternion Rotation, Vector3 Scale)
    {
        public static Pose Identity => new(Vector3.Zero, Quaternion.Identity, Vector3.One);
        public static Pose Blend(Pose a, Pose b, float t) => new(
            Vector3.Lerp(a.Position, b.Position, t), Quaternion.Slerp(a.Rotation, b.Rotation, t), Vector3.Lerp(a.Scale, b.Scale, t));
        public Matrix4x4 Matrix => Matrix4x4.CreateScale(Scale) * Matrix4x4.CreateFromQuaternion(Rotation) * Matrix4x4.CreateTranslation(Position);
    }

    private sealed class Node
    {
        public int Parent = -1, Mesh = -1;
        public string Name = "";
        public Pose Rest = Pose.Identity;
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
            if (next <= 0) next = 0;
            if (next >= Times.Length) next = Times.Length - 1;
            int previous = Math.Max(0, next - 1);
            float span = Times[next] - Times[previous];
            float blend = span > 0f ? (seconds - Times[previous]) / span : 0f;
            float Component(int i) => i < Components
                ? float.Lerp(Values[previous * Components + i], Values[next * Components + i], blend) : 0f;
            return new Vector4(Component(0), Component(1), Component(2), Component(3));
        }
    }

    private sealed class Clip
    {
        public required string Name;
        public float Duration;
        public readonly Dictionary<(int Node, string Path), Track> Tracks = new();
    }

    private readonly GL _gl;
    private readonly Shader _shadowShader;
    private readonly Part[] _parts;
    private readonly Node[] _nodes;
    private readonly Dictionary<string, Clip> _clips = new();
    private readonly byte[] _buffer;
    private readonly JsonElement[] _views, _accessors;
    private float _walkBlend, _runBlend, _stride, _stepHopPhase = -1f;
    private bool _hopsDown;
    // A jump or a fall: how much of its pose shows (0..1) and which end of it (1 rising, -1 falling).
    private float _air, _airRise;
    private float _eatBlend, _eatClip;
    // A nod or a shake of the head: the pack's quarter-second gesture clips, a few in a row.
    private const float GestureSeconds = 0.9f, GestureCycles = 3f;
    private string? _gesture;
    private float _gestureTime;
    private Matrix4x4[] _world = [];

    public KenneyPetRenderer(GL gl, string directory, string model = "animal-cat.glb")
    {
        _gl = gl;
        _shadowShader = new Shader(gl, TerrainShaders.ObjectVertex, "#version 330 core\nvoid main() { }\n");
        byte[] file = File.ReadAllBytes(Path.Combine(directory, model));
        if (BinaryPrimitives.ReadUInt32LittleEndian(file) != 0x46546C67) throw new InvalidDataException("Not a GLB file");
        int jsonLength = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(12));
        using var document = JsonDocument.Parse(file.AsMemory(20, jsonLength));
        var root = document.RootElement;
        int binaryAt = 20 + jsonLength;
        int binaryLength = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(binaryAt));
        _buffer = file.AsSpan(binaryAt + 8, binaryLength).ToArray();
        _views = root.GetProperty("bufferViews").EnumerateArray().Select(e => e.Clone()).ToArray();
        _accessors = root.GetProperty("accessors").EnumerateArray().Select(e => e.Clone()).ToArray();
        var texture = PngRgba.Read(Path.Combine(directory, "colormap.png"), out int texWidth, out int texHeight);

        _nodes = root.GetProperty("nodes").EnumerateArray().Select(e => new Node
        {
            Mesh = e.TryGetProperty("mesh", out var mesh) ? mesh.GetInt32() : -1,
            Name = e.TryGetProperty("name", out var name) ? name.GetString() ?? "" : "",
            Rest = new Pose(ReadVec3(e, "translation", Vector3.Zero), ReadQuat(e), ReadVec3(e, "scale", Vector3.One)),
        }).ToArray();
        int parent = 0;
        foreach (var element in root.GetProperty("nodes").EnumerateArray())
        {
            if (element.TryGetProperty("children", out var children))
                foreach (var child in children.EnumerateArray()) _nodes[child.GetInt32()].Parent = parent;
            parent++;
        }

        var meshes = root.GetProperty("meshes").EnumerateArray().ToArray();
        _parts = new Part[meshes.Length];
        for (int i = 0; i < meshes.Length; i++)
        {
            var primitive = meshes[i].GetProperty("primitives")[0];
            var attributes = primitive.GetProperty("attributes");
            float[] positions = Floats(attributes.GetProperty("POSITION").GetInt32(), 3);
            float[] normals = Floats(attributes.GetProperty("NORMAL").GetInt32(), 3);
            float[] uv = Floats(attributes.GetProperty("TEXCOORD_0").GetInt32(), 2);
            int[] indices = Indices(primitive.GetProperty("indices").GetInt32());
            var vertices = new float[indices.Length * 10];
            for (int j = 0; j < indices.Length; j++)
            {
                int source = indices[j], dest = j * 10;
                Array.Copy(positions, source * 3, vertices, dest, 3);
                Array.Copy(normals, source * 3, vertices, dest + 3, 3);
                int x = Math.Clamp((int)(uv[source * 2] * texWidth), 0, texWidth - 1);
                int y = Math.Clamp((int)(uv[source * 2 + 1] * texHeight), 0, texHeight - 1);
                int pixel = (y * texWidth + x) * 4;
                vertices[dest + 6] = texture[pixel] / 255f;
                vertices[dest + 7] = texture[pixel + 1] / 255f;
                vertices[dest + 8] = texture[pixel + 2] / 255f;
            }
            _parts[i] = Upload(vertices);
        }

        foreach (var animation in root.GetProperty("animations").EnumerateArray())
        {
            var clip = new Clip { Name = animation.GetProperty("name").GetString()! };
            var samplers = animation.GetProperty("samplers").EnumerateArray().ToArray();
            foreach (var channel in animation.GetProperty("channels").EnumerateArray())
            {
                var sampler = samplers[channel.GetProperty("sampler").GetInt32()];
                int input = sampler.GetProperty("input").GetInt32();
                int output = sampler.GetProperty("output").GetInt32();
                int components = _accessors[output].GetProperty("type").GetString() == "VEC4" ? 4 : 3;
                var track = new Track { Times = Floats(input, 1), Values = Floats(output, components), Components = components };
                clip.Tracks[(channel.GetProperty("target").GetProperty("node").GetInt32(), channel.GetProperty("target").GetProperty("path").GetString()!)] = track;
                clip.Duration = MathF.Max(clip.Duration, track.Times[^1]);
            }
            _clips.Add(clip.Name, clip);
        }
    }

    public IReadOnlyCollection<string> AnimationNames => _clips.Keys;

    private static Vector3 ReadVec3(JsonElement node, string property, Vector3 fallback)
    {
        if (!node.TryGetProperty(property, out var values)) return fallback;
        return new Vector3(values[0].GetSingle(), values[1].GetSingle(), values[2].GetSingle());
    }

    private static Quaternion ReadQuat(JsonElement node)
    {
        if (!node.TryGetProperty("rotation", out var values)) return Quaternion.Identity;
        return new Quaternion(values[0].GetSingle(), values[1].GetSingle(), values[2].GetSingle(), values[3].GetSingle());
    }

    private float[] Floats(int accessorIndex, int components)
    {
        var accessor = _accessors[accessorIndex];
        if (accessor.GetProperty("componentType").GetInt32() != 5126) throw new InvalidDataException("Expected float accessor");
        int viewIndex = accessor.GetProperty("bufferView").GetInt32();
        var view = _views[viewIndex];
        int count = accessor.GetProperty("count").GetInt32();
        int offset = (view.TryGetProperty("byteOffset", out var baseOffset) ? baseOffset.GetInt32() : 0)
            + (accessor.TryGetProperty("byteOffset", out var localOffset) ? localOffset.GetInt32() : 0);
        int stride = view.TryGetProperty("byteStride", out var byteStride) ? byteStride.GetInt32() : components * 4;
        var values = new float[count * components];
        for (int i = 0; i < count; i++)
        for (int c = 0; c < components; c++) values[i * components + c] = BitConverter.ToSingle(_buffer, offset + i * stride + c * 4);
        return values;
    }

    private int[] Indices(int accessorIndex)
    {
        var accessor = _accessors[accessorIndex];
        var view = _views[accessor.GetProperty("bufferView").GetInt32()];
        int offset = (view.TryGetProperty("byteOffset", out var baseOffset) ? baseOffset.GetInt32() : 0)
            + (accessor.TryGetProperty("byteOffset", out var localOffset) ? localOffset.GetInt32() : 0);
        int type = accessor.GetProperty("componentType").GetInt32();
        int count = accessor.GetProperty("count").GetInt32();
        var indices = new int[count];
        for (int i = 0; i < count; i++) indices[i] = type switch
        {
            5121 => _buffer[offset + i],
            5123 => BinaryPrimitives.ReadUInt16LittleEndian(_buffer.AsSpan(offset + i * 2)),
            _ => throw new InvalidDataException("Unsupported index type"),
        };
        return indices;
    }

    private Part Upload(float[] vertices)
    {
        var part = new Part { Vao = _gl.GenVertexArray(), Vbo = _gl.GenBuffer(), Count = vertices.Length / 10 };
        _gl.BindVertexArray(part.Vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, part.Vbo);
        fixed (float* p = vertices) _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(vertices.Length * sizeof(float)), p, BufferUsageARB.StaticDraw);
        for (uint attribute = 0; attribute < 4; attribute++)
        {
            int size = attribute == 3 ? 1 : 3;
            _gl.VertexAttribPointer(attribute, size, VertexAttribPointerType.Float, false, 10 * sizeof(float), (void*)((attribute == 3 ? 9 : attribute * 3) * sizeof(float)));
            _gl.EnableVertexAttribArray(attribute);
        }
        _gl.BindVertexArray(0);
        return part;
    }

    private Pose Sample(string name, int node, float progress)
    {
        var clip = _clips[name];
        float time = progress * clip.Duration;
        Pose rest = _nodes[node].Rest;
        Vector3 position = rest.Position, scale = rest.Scale;
        Quaternion rotation = rest.Rotation;
        if (clip.Tracks.TryGetValue((node, "translation"), out var translation))
        {
            var v = translation.At(time);
            position = new Vector3(v.X, v.Y, v.Z);
        }
        if (clip.Tracks.TryGetValue((node, "rotation"), out var turn))
        {
            var v = turn.At(time);
            rotation = Quaternion.Normalize(new Quaternion(v.X, v.Y, v.Z, v.W));
        }
        if (clip.Tracks.TryGetValue((node, "scale"), out var sizing))
        {
            var v = sizing.At(time);
            scale = new Vector3(v.X, v.Y, v.Z);
        }
        return new Pose(position, rotation, scale);
    }

    /// <param name="eatProgress">How far through eating a fruit (0 to 1), negative when not eating.</param>
    /// <summary>The cat says yes (a nod) or no (a shake of the head).</summary>
    public void Gesture(bool positive)
    {
        _gesture = positive ? "gesture-positive" : "gesture-negative";
        _gestureTime = 0f;
    }

    /// <param name="airborne">In the air of a jump or a fall (not swimming, flying or hopping a step).</param>
    public void Update(float dt, float horizontalSpeed, bool grounded, bool airborne, float verticalSpeed, float stepHopPhase, float stepDropPhase, float eatProgress)
    {
        airborne &= stepHopPhase < 0f && stepDropPhase < 0f;
        // (Quick in, slower out: the landing is taken with the legs still gathered.)
        _air = float.Lerp(_air, airborne ? 1f : 0f, 1f - MathF.Exp(-(airborne ? 22f : 11f) * dt));
        if (airborne) _airRise = float.Lerp(_airRise, Math.Clamp(verticalSpeed / 4f, -1f, 1f), 1f - MathF.Exp(-14f * dt));
        if (_gesture is not null && (_gestureTime += dt) >= GestureSeconds) _gesture = null;
        // The pack's "eat" clip is one peck of the head (and a lift of the tail): played once per
        // bite, its lowest point falling on the bite, when the crumbs fly.
        float pecks = eatProgress < 0f ? -1f : (eatProgress - Interaction.BiteAt(0)) / (Interaction.BiteAt(1) - Interaction.BiteAt(0)) + 0.5f;
        bool pecking = pecks >= 0f && pecks < Interaction.Bites;
        if (pecking) _eatClip = pecks % 1f;
        _eatBlend = float.Lerp(_eatBlend, pecking ? 1f : 0f, 1f - MathF.Exp(-25f * dt));
        _hopsDown = stepHopPhase < 0f && stepDropPhase >= 0f;
        if (_hopsDown) stepHopPhase = stepDropPhase;
        _stepHopPhase = stepHopPhase;
        // In the air the walk cycle is held where it was, to be picked up again on landing.
        if (stepHopPhase >= 0f && stepHopPhase < 0.75f) return;
        float desiredWalk = grounded ? Math.Clamp(horizontalSpeed / 1.2f, 0f, 1f) : 0f;
        float desiredRun = grounded ? Math.Clamp((horizontalSpeed - 1.4f) / 2.5f, 0f, 1f) : 0f;
        float rate = 1f - MathF.Exp(-8f * dt);
        _walkBlend = float.Lerp(_walkBlend, desiredWalk, rate);
        _runBlend = float.Lerp(_runBlend, desiredRun, rate);
        _stride = (_stride + dt * float.Lerp(1.1f, 3.3f, _runBlend)) % 1f;
    }

    public void Draw(Shader shader, Vector3 feet, float heading) =>
        DrawParts(shader, feet, heading, 0.53f, _walkBlend, _runBlend, _stride, _eatBlend, _eatClip, own: true);

    /// <summary>
    /// Any animal of this model: its feet, heading and size, how much it walks, runs and eats
    /// (0..1 each) and how far through a stride and through the eat clip it is (0..1 each).
    /// </summary>
    public void DrawAt(Shader shader, Vector3 feet, float heading, float scale, float walk, float run, float stride, float eat, float eatClip, float tilt = 0f, float hop = 0f) =>
        DrawParts(shader, feet, heading, scale, walk, run, stride, eat, eatClip, own: false, tilt, hop);

    /// <summary>The shader to hand to <see cref="DrawAt"/> for the shadow map, bound and set.</summary>
    public Shader BeginShadow(Matrix4x4 lightViewProjection)
    {
        _shadowShader.Use();
        _shadowShader.Set("uViewProj", lightViewProjection);
        return _shadowShader;
    }

    /// <summary>Where a model drawn by <see cref="DrawAt"/> stands: its frame before the clips move its parts.</summary>
    public static Matrix4x4 Placed(Vector3 feet, float heading, float scale, float tilt = 0f, float hop = 0f)
    {
        var body = Matrix4x4.CreateScale(scale) * Matrix4x4.CreateRotationY(MathF.PI / 2f - heading) * Matrix4x4.CreateTranslation(feet + new Vector3(0f, hop, 0f));
        if (tilt == 0f) return body;
        var pivot = new Vector3(0f, World.Pigs.BuckPivot.Y, World.Pigs.BuckPivot.X);
        return Matrix4x4.CreateTranslation(-pivot) * Matrix4x4.CreateRotationX(tilt) * Matrix4x4.CreateTranslation(pivot) * body;
    }

    /// <summary>
    /// How the clips of a model drawn by <see cref="DrawAt"/> move its trunk (the "body" node), in
    /// the model's frame: from where it is at rest to where it is now. What sits on the trunk (an
    /// arrow stuck in a pig) goes the same way as it rolls in the walk, pitches in the trot and dips to graze.
    /// </summary>
    public Matrix4x4 TrunkSway(float walk, float run, float stride, float eat, float eatClip)
    {
        Matrix4x4 rest = Matrix4x4.Identity, now = Matrix4x4.Identity;
        for (int i = Array.FindIndex(_nodes, n => n.Name == "body"); i >= 0; i = _nodes[i].Parent)
        {
            Pose pose = Pose.Blend(Pose.Blend(Sample("idle", i, stride), Sample("walk", i, stride), walk), Sample("run", i, stride), run);
            if (eat > 0.001f && _nodes[i].Name == "body") pose = Pose.Blend(pose, Sample("eat", i, eatClip), eat);
            rest *= _nodes[i].Rest.Matrix;
            now *= pose.Matrix;
        }
        return Matrix4x4.Invert(rest, out var back) ? back * now : Matrix4x4.Identity;
    }

    // (own: the playable cat, with its hops and gestures over the clips.)
    // (tilt, hop: a pig bucking, Pig.Tilt about its front feet, Pigs.BuckPivot, and Pig.Hop.)
    private void DrawParts(Shader shader, Vector3 feet, float heading, float scale, float walk, float run, float stride, float eat, float eatClip, bool own, float tilt = 0f, float hop = 0f)
    {
        if (_world.Length != _nodes.Length) _world = new Matrix4x4[_nodes.Length];
        var world = _world;
        var body = Placed(feet, heading, scale, tilt, hop);
        float gesture = 0f, gestureClip = 0f;
        if (own && _gesture is not null)
        {
            // (The clips start at one end of the swing: a quarter in, the head is level.)
            float fadeIn = Math.Clamp(_gestureTime / 0.1f, 0f, 1f), fadeOut = Math.Clamp((GestureSeconds - _gestureTime) / 0.15f, 0f, 1f);
            gesture = fadeIn * fadeOut;
            gestureClip = (_gestureTime / GestureSeconds * GestureCycles + 0.25f) % 1f;
        }
        for (int i = 0; i < _nodes.Length; i++)
        {
            Pose pose = Pose.Blend(Sample("idle", i, stride), Sample("walk", i, stride), walk);
            pose = Pose.Blend(pose, Sample("run", i, stride), run);
            bool trunk = _nodes[i].Name is "body" or "tail";
            if (eat > 0.001f && trunk) pose = Pose.Blend(pose, Sample("eat", i, eatClip), eat);
            if (gesture > 0f && trunk) pose = Pose.Blend(pose, Sample(_gesture!, i, gestureClip), gesture);
            if (own && _stepHopPhase >= 0f) pose = StepHopPose(pose, i, _stepHopPhase);
            else if (own && _air > 0.01f) pose = AirPose(pose, i);
            Matrix4x4 local = pose.Matrix;
            world[i] = local * (_nodes[i].Parent >= 0 ? world[_nodes[i].Parent] : body);
            if (_nodes[i].Mesh < 0) continue;
            var part = _parts[_nodes[i].Mesh];
            shader.Set("uModel", world[i]);
            _gl.BindVertexArray(part.Vao);
            _gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)part.Count);
        }
        _gl.BindVertexArray(0);
    }

    // The Kenney GLB has no jump clip, so the hop is keyed here (phase, radians; a negative pitch
    // lifts the nose or swings a paw forward). Front paws reach for the step while the hind legs
    // push off and trail, then the hind legs gather under the body and the front ones take the landing.
    private static readonly float[] HopBody = [0f, 0f, 0.12f, -0.30f, 0.40f, -0.16f, 0.62f, 0.06f, 0.80f, 0.12f, 1f, 0f];
    // The legs are rigid stubs half hidden in the body: swung alone they still read as four straight
    // legs, so each also slides out of the body as it stretches and up into it as it folds
    // (the *Reach curves, in the model's units, negative out).
    private static readonly float[] HopFront = [0f, 0f, 0.15f, -1.05f, 0.45f, -0.90f, 0.72f, -0.25f, 0.86f, 0.18f, 1f, 0f];
    private static readonly float[] HopBack = [0f, 0f, 0.14f, 1.10f, 0.38f, 0.85f, 0.66f, -0.80f, 0.82f, -0.30f, 1f, 0f];
    private static readonly float[] HopFrontReach = [0f, 0f, 0.15f, 0.05f, 0.45f, -0.08f, 0.72f, -0.08f, 0.86f, 0.05f, 1f, 0f];
    private static readonly float[] HopBackReach = [0f, 0f, 0.14f, -0.12f, 0.38f, -0.06f, 0.66f, 0.08f, 0.82f, 0.03f, 1f, 0f];
    private static readonly float[] HopTail = [0f, 0f, 0.15f, 0.22f, 0.60f, -0.10f, 0.85f, -0.16f, 1f, 0f];
    private static readonly float[] HopCrouch = [0f, 0f, 0.72f, 0f, 0.86f, -0.06f, 1f, 0f];
    // The hop down a step: nose down, front paws stretched to the ground below while the hind legs
    // leave the edge last, then swing under as the front ones land and the body dips.
    private static readonly float[] DropBody = [0f, 0f, 0.20f, 0.28f, 0.55f, 0.20f, 0.80f, -0.06f, 1f, 0f];
    private static readonly float[] DropFront = [0f, 0f, 0.20f, -0.95f, 0.60f, -0.75f, 0.80f, 0.15f, 1f, 0f];
    private static readonly float[] DropBack = [0f, 0f, 0.18f, 0.95f, 0.50f, 0.60f, 0.74f, -0.70f, 0.86f, -0.25f, 1f, 0f];
    private static readonly float[] DropFrontReach = [0f, 0f, 0.20f, -0.10f, 0.60f, -0.10f, 0.80f, 0.05f, 1f, 0f];
    private static readonly float[] DropBackReach = [0f, 0f, 0.18f, -0.08f, 0.50f, -0.03f, 0.74f, 0.08f, 0.86f, 0.03f, 1f, 0f];
    private static readonly float[] DropTail = [0f, 0f, 0.20f, -0.20f, 0.80f, 0.15f, 1f, 0f];
    private static readonly float[] DropCrouch = [0f, 0f, 0.70f, 0f, 0.84f, -0.07f, 1f, 0f];

    private static float Curve(float[] keys, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        for (int i = 2; i < keys.Length; i += 2)
        {
            if (t > keys[i]) continue;
            float x = (t - keys[i - 2]) / (keys[i] - keys[i - 2]);
            return float.Lerp(keys[i - 1], keys[i + 1], x * x * (3f - 2f * x));
        }
        return keys[^1];
    }

    private Pose StepHopPose(Pose pose, int index, float phase)
    {
        // The stride's leg swing fades out for the flight (paddling in the air is what read as a
        // spring) and back in over the landing; the left side leads the right by a hair.
        float fadeIn = Math.Clamp(phase / 0.08f, 0f, 1f), fadeOut = Math.Clamp((1f - phase) / 0.2f, 0f, 1f);
        pose = Pose.Blend(pose, Sample("idle", index, 0f), fadeIn * fadeIn * (3f - 2f * fadeIn) * fadeOut * fadeOut * (3f - 2f * fadeOut));
        string node = _nodes[index].Name;
        float side = node.EndsWith("left") ? 0.02f : -0.02f;
        float pitch = node switch
        {
            "root" => Curve(_hopsDown ? DropBody : HopBody, phase),
            "leg-back-left" or "leg-back-right" => Curve(_hopsDown ? DropBack : HopBack, phase + side),
            "leg-front-left" or "leg-front-right" => Curve(_hopsDown ? DropFront : HopFront, phase + side),
            "tail" => Curve(_hopsDown ? DropTail : HopTail, phase),
            _ => 0f,
        };
        Quaternion rotation = pitch == 0f ? pose.Rotation
            : Quaternion.Normalize(pose.Rotation * Splay(node, pitch) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitch));
        float lift = node switch
        {
            "root" => Curve(_hopsDown ? DropCrouch : HopCrouch, phase),
            "leg-back-left" or "leg-back-right" => Curve(_hopsDown ? DropBackReach : HopBackReach, phase + side),
            "leg-front-left" or "leg-front-right" => Curve(_hopsDown ? DropFrontReach : HopFrontReach, phase + side),
            _ => 0f,
        };
        // (A leg that swings also slides that way along the body, or the swing stays inside it.)
        float slide = node.StartsWith("leg-") ? -0.14f * MathF.Sin(pitch) : 0f;
        Vector3 position = pose.Position + new Vector3(0f, lift, slide);
        return pose with { Position = position, Rotation = rotation };
    }

    // A jump (or a fall off an edge) has no clip either. Rising, the cat is stretched: nose up, front
    // legs reaching ahead, hind legs trailing from the push. Falling, the nose drops, the front legs
    // reach down for the ground and the hind ones gather under the body.
    // The camera follows from behind, where a leg swung fore and aft hides behind the body or
    // points at the eye: the four still read as parallel. So a swung leg also opens outward.
    private const float LegSplay = 0.55f;
    private static Quaternion Splay(string node, float pitch) => !node.StartsWith("leg-") ? Quaternion.Identity
        : Quaternion.CreateFromAxisAngle(Vector3.UnitZ, (node.EndsWith("left") ? LegSplay : -LegSplay) * MathF.Min(MathF.Abs(pitch), 1f));

    private Pose AirPose(Pose pose, int index)
    {
        string node = _nodes[index].Name;
        float rise = _airRise * 0.5f + 0.5f; // (0 falling, 1 rising)
        (float pitch, float lift) = node switch
        {
            "root" => (float.Lerp(0.26f, -0.32f, rise), 0f),
            "leg-back-left" or "leg-back-right" => (float.Lerp(-0.75f, 1.10f, rise), float.Lerp(0.07f, -0.12f, rise)),
            "leg-front-left" or "leg-front-right" => (float.Lerp(-0.70f, -1.05f, rise), float.Lerp(-0.10f, -0.06f, rise)),
            "tail" => (float.Lerp(-0.20f, 0.22f, rise), 0f),
            _ => (0f, 0f),
        };
        if (pitch == 0f) return pose;
        if (node.EndsWith("left")) pitch *= 0.92f; // (not two pairs of legs moving as one)
        pitch *= _air;
        float slide = node.StartsWith("leg-") ? -0.14f * MathF.Sin(pitch) : 0f;
        return pose with
        {
            Position = pose.Position + new Vector3(0f, lift * _air, slide),
            Rotation = Quaternion.Normalize(pose.Rotation * Splay(node, pitch) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitch)),
        };
    }

    public void DrawShadow(Matrix4x4 lightViewProjection, Vector3 feet, float heading)
    {
        Draw(BeginShadow(lightViewProjection), feet, heading);
    }

    public void Dispose()
    {
        _shadowShader.Dispose();
        foreach (var part in _parts)
        {
            _gl.DeleteBuffer(part.Vbo);
            _gl.DeleteVertexArray(part.Vao);
        }
    }
}

/// <summary>Reads the RGBA8 palette supplied with the Kenney model, without platform image APIs. (Also RGB, grey and palette pictures at 8 bits, from a file or from memory: the packs' furniture, 29 October 2026.)</summary>
internal static class PngRgba
{
    public static byte[] Read(string path, out int width, out int height) => Read(File.ReadAllBytes(path), out width, out height);

    public static byte[] Read(byte[] png, out int width, out int height)
    {
        if (!png.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) throw new InvalidDataException("Not a PNG");
        width = height = 0;
        int colour = 6;
        byte[] palette = [], alpha = [];
        using var compressed = new MemoryStream();
        for (int offset = 8; offset < png.Length;)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(offset));
            string type = System.Text.Encoding.ASCII.GetString(png, offset + 4, 4);
            if (type == "IHDR")
            {
                width = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(offset + 8));
                height = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(offset + 12));
                colour = png[offset + 17];
                if (png[offset + 16] != 8 || colour is not (0 or 2 or 3 or 4 or 6) || png[offset + 20] != 0) throw new InvalidDataException("Expected an 8-bit PNG, not interlaced");
            }
            else if (type == "PLTE") palette = png.AsSpan(offset + 8, length).ToArray();
            else if (type == "tRNS") alpha = png.AsSpan(offset + 8, length).ToArray();
            else if (type == "IDAT") compressed.Write(png, offset + 8, length);
            offset += length + 12;
            if (type == "IEND") break;
        }
        int channels = colour switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, _ => 4 };
        int rowBytes = width * channels;
        var filtered = new byte[(rowBytes + 1) * height];
        compressed.Position = 0;
        using (var zlib = new ZLibStream(compressed, CompressionMode.Decompress)) zlib.ReadExactly(filtered);
        var raw = new byte[rowBytes * height];
        for (int y = 0; y < height; y++)
        {
            int source = y * (rowBytes + 1), dest = y * rowBytes;
            byte filter = filtered[source++];
            for (int x = 0; x < rowBytes; x++)
            {
                int left = x >= channels ? raw[dest + x - channels] : 0;
                int up = y > 0 ? raw[dest + x - rowBytes] : 0;
                int upperLeft = y > 0 && x >= channels ? raw[dest + x - rowBytes - channels] : 0;
                int prediction = filter switch
                {
                    0 => 0,
                    1 => left,
                    2 => up,
                    3 => (left + up) / 2,
                    4 => Paeth(left, up, upperLeft),
                    _ => throw new InvalidDataException("Unknown PNG filter"),
                };
                raw[dest + x] = unchecked((byte)(filtered[source + x] + prediction));
            }
        }
        if (colour == 6) return raw;
        var pixels = new byte[width * height * 4];
        for (int i = 0; i < width * height; i++)
        {
            (byte r, byte g, byte b, byte a) = colour switch
            {
                0 => (raw[i], raw[i], raw[i], (byte)255),
                2 => (raw[i * 3], raw[i * 3 + 1], raw[i * 3 + 2], (byte)255),
                3 => (palette[raw[i] * 3], palette[raw[i] * 3 + 1], palette[raw[i] * 3 + 2], raw[i] < alpha.Length ? alpha[raw[i]] : (byte)255),
                _ => (raw[i * 2], raw[i * 2], raw[i * 2], raw[i * 2 + 1]),
            };
            (pixels[i * 4], pixels[i * 4 + 1], pixels[i * 4 + 2], pixels[i * 4 + 3]) = (r, g, b, a);
        }
        return pixels;
    }

    private static int Paeth(int left, int up, int upperLeft)
    {
        int p = left + up - upperLeft;
        int a = Math.Abs(p - left), b = Math.Abs(p - up), c = Math.Abs(p - upperLeft);
        return a <= b && a <= c ? left : b <= c ? up : upperLeft;
    }
}
