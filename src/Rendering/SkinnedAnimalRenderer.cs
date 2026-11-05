using System.Buffers.Binary;
using System.Numerics;
using System.Text.Json;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// The playable character: a glTF model with a skeleton (the hooded rogue of the KayKit
/// Adventurers pack, or the fox of the Quaternius Ultimate Animated Animals pack), its clips
/// sampled and its vertices skinned on the CPU every frame (a few thousand vertices, one
/// character), then drawn by the object shader like any other thing.
/// </summary>
public sealed unsafe class SkinnedAnimalRenderer : IDisposable
{
    /// <summary>What differs from one model to the next: its file, size, clips and bones.</summary>
    /// <param name="Clips">Other files beside it that hold its clips (the model's own are read too).</param>
    /// <param name="Texture">The picture its colours are read from, beside the file (null: one colour a material).</param>
    /// <param name="Height">How tall it stands (metres).</param>
    /// <param name="Attached">Rigid meshes hung on bones that are drawn too (a cape; the weapons are left out).</param>
    /// <param name="Front">A bone ahead of <paramref name="Centre"/>, to tell which way the model faces.</param>
    /// <param name="Leap">The clip of a jump, and when in it the feet leave the ground, the leap tops and
    /// the feet land (seconds); all zero for a clip that only loops in the air.</param>
    /// <param name="LeapStill">The clip that loops in the air of a jump from standing, feet together (null: <paramref name="Leap"/> always).</param>
    /// <param name="Use">With it, eating is two clips: <paramref name="Eat"/> bends down to take the food, then this one
    /// holds it up before the face (null: <paramref name="Eat"/> alone, looping).</param>
    /// <param name="Arm">The end of the name of the mesh that is the right arm, drawn alone in the first person (or null).</param>
    /// <param name="Lifted">The bone the leap clip lifts by itself (the player's motion does that here), or null.</param>
    /// <param name="Shake">The axis of the head bone that turns the head from side to side (X nods).</param>
    /// <param name="Glow">The end of the name of the meshes that shine with their own light (a skeleton's eyes), or null.</param>
    /// <param name="Pale">How much the rest shines too (a skeleton's bones, faintly: pale figures in the dark).</param>
    public sealed record Profile(string File, string[] Clips, string? Texture, float Height, string[] Attached, string Front, string Centre,
        string Idle, string Walk, string Run, string Eat, float EatFrom, string? Use, string? Arm, string Leap, float LeapLeaves, float LeapTop, float LeapLands, string? LeapStill,
        string? Lifted, string Head, string? Neck, Vector3 Shake, string? Glow = null, float Pale = 0f);

    public static readonly Profile Fox = new("fox.glb", [], null, 0.9f, [], "Head", "Body",
        "Idle", "Walk", "Gallop", "Eating", 0.45f, null, null, "Gallop_Jump", 0.42f, 0.71f, 0.92f, null, "Body", "Head", "Neck2", Vector3.UnitZ);

    public static readonly Profile Rogue = Adventurer("Rogue_Hooded", "rogue");

    /// <summary>
    /// One of the KayKit adventurers (version 2.0 of the pack: every part is skinned, the weapons are
    /// separate files that are not used, and the clips are in files shared by all of them: two of the
    /// pack, and the blows of sword and pickaxe, and the bow's, from KayKit Character Animations 1.1).
    /// </summary>
    public static Profile Adventurer(string model, string texture) => new(model + ".glb",
        ["Rig_Medium_General.glb", "Rig_Medium_MovementBasic.glb", "Rig_Medium_CombatMelee.glb", "Rig_Medium_Tools.glb", "Rig_Medium_CombatRanged.glb"], texture + "_texture.png", 1.25f, [], "toes.l", "hips",
        "Idle_A", "Walking_A", "Running_A", "PickUp", 0f, "Use_Item", "_ArmRight", "Running_A", 0.32f, 0.4f, 0.46f, "Jump_Idle", null, "head", null, Vector3.UnitY);
    // (In the air of a jump on the run: the widest stride of the run, one leg ahead and one behind.
    // The pack's own jump clips keep the feet together: that is the jump from standing.)

    /// <summary>
    /// One of the KayKit skeletons (the night's enemies, assets/kaykit/skeletons): the same rig as
    /// the adventurers, its clips read from theirs (assets/kaykit/adventurers); a little taller.
    /// </summary>
    public static Profile Skeleton(string model) => new(model + ".glb",
        ["../adventurers/Rig_Medium_General.glb", "../adventurers/Rig_Medium_MovementBasic.glb", "../adventurers/Rig_Medium_CombatMelee.glb"], "skeleton_texture.png", 1.35f, [], "toes.l", "hips",
        "Idle_B", "Walking_C", "Running_B", "PickUp", 0f, null, "_ArmRight", "Running_B", 0.32f, 0.4f, 0.46f, null, null, "head", null, Vector3.UnitY, Glow: "_Eyes", Pale: 0.3f);

    /// <summary>The characters to choose from: the name kept in the save, the one shown in the menu, the model.</summary>
    public static readonly (string Key, string Label, Profile Profile)[] Heroes =
    [
        ("hooded", "Viandante", Rogue),
        ("rogue", "Ladra", Adventurer("Rogue", "rogue")),
        ("ranger", "Arciere", Adventurer("Ranger", "ranger")),
        ("mage", "Mago", Adventurer("Mage", "mage")),
        ("knight", "Cavaliere", Adventurer("Knight", "knight")),
        ("barbarian", "Barbaro", Adventurer("Barbarian", "barbarian")),
    ];

    /// <summary>Which of <see cref="Heroes"/> has that name (the first, for none or an unknown one).</summary>
    public static int HeroIndex(string? key) => Math.Max(0, Array.FindIndex(Heroes, hero => hero.Key == key?.ToLowerInvariant()));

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
        public Track?[] Translation = [], Rotation = [], Scale = [];
    }

    // A nod or a shake of the head (the pack has no such clips): a few swings in a row.
    private const float GestureSeconds = 0.9f, GestureCycles = 3f;
    private const int Stride = 10;
    // Of the adventurers' PickUp clip, the part played to take food from the ground (the hand is down
    // at about 0.55 s of it, and up again by the end of this); of Use_Item, the part with the hand up.
    private const float TakeSeconds = 1.0f, UseFrom = 0.2f, UseTo = 1.45f;

    private readonly GL _gl;
    private readonly Profile _profile;
    private readonly Shader _shadowShader;
    private readonly uint _vao, _vbo, _ebo;
    private readonly int _indexCount;
    // The right arm as it rests (straight out to the side), for the first person: a part of the same mesh.
    private readonly uint _armVao, _armVbo;
    private readonly int _armCount;
    private readonly Vector3 _armHand, _armShoulder;
    // (The file being read: the model, then each file of clips in turn.)
    private byte[] _buffer = [];
    private JsonElement[] _views = [], _accessors = [];
    private readonly string[] _names;
    private readonly int[] _parents, _order, _twin;
    private readonly Pose[] _rest;
    private readonly Dictionary<string, Clip> _clips = new();
    private readonly int[] _joints;
    private readonly Matrix4x4[] _inverseBind, _world, _skin;
    private readonly float[] _restPositions, _restNormals, _weights, _vertices;
    private readonly ushort[] _influences;
    private readonly Matrix4x4 _fit;
    private readonly int _body, _head, _neck, _lifted;
    private readonly bool[] _upper; // the bones from the spine up: a blow moves them even while the legs walk
    private readonly bool[] _rightArm; // the right arm down to the hand: it alone carries a tool upright
    private string? _carryClip;
    private float _carryBlend;
    private readonly int _upperArmRight, _upperArmLeft, _lowerArmRight, _spine, _chest, _hips, _upperLegRight, _upperLegLeft, _lowerLegRight, _lowerLegLeft;
    private readonly bool[] _leftArm;
    // Swimming (SwimSpeed >= 0): a breaststroke of the arms made here (the packs have no swimming clip).
    private float _swimBlend, _swimPhase, _swimLean;
    private bool _wasLeaping;
    // Where in the run's stride the leap's pose is taken (in strides): 0 leads with the right leg, a half
    // with the left. Each leap changes it (the first leads with the right).
    private float _leapLead = 0.5f;
    private float _leapStill, _stillTime; // (how much of the jump from standing this leap is, fixed as it leaves the ground)
    private float _landed = float.MaxValue; // (seconds since the last leap ended)
    private const float StillBelow = 1f, RunAbove = 3f; // (metres a second at leaving the ground: feet together, the stride of the run)
    private float _carryOut, _carryLift, _leftLift; // (eased toward CarryOut, CarryLift and LeftLift)

    private float _eatProgress;
    private float _idleTime, _eatTime, _airTime, _stride, _walkBlend, _runBlend, _air, _airProgress = 0.5f, _eatBlend;
    private bool _positive;
    private float _gestureTime = -1f;
    // Blows with what is held: each a stretch of a clip played over the rest, one after the other
    // while StrikeHeld; _strikeBlend brings them in and lets them go.
    private Blow[] _blows = [];
    private int _blow;
    // (One blow runs into the next over CrossSeconds, from where the last one had got: they need not end where the next starts.)
    private const float CrossSeconds = 0.12f;
    private string? _crossClip;
    private float _crossFrom, _crossTime = CrossSeconds, _crossDuration = CrossSeconds;
    private bool _strikeThrough; // every blow of the list once, whatever StrikeHeld (a gesture, not blows)
    private string? _strikeClip;
    private bool _striking;
    private float _strikeFrom, _strikeSpan, _strikeWrap, _strikeSeconds, _strikeTime, _strikeBlend;
    private Blow _currentBlow;

    public SkinnedAnimalRenderer(GL gl, string directory, Profile profile)
    {
        _gl = gl;
        _profile = profile;
        string file = Path.Combine(directory, profile.File);
        _shadowShader = new Shader(gl, TerrainShaders.ObjectVertex, "#version 330 core\nvoid main() { }\n");
        using var document = Open(file);
        var root = document.RootElement;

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
        _body = Array.IndexOf(_names, profile.Centre);
        _head = Array.IndexOf(_names, profile.Head);
        _upper = new bool[nodes.Length];
        for (int i = 0; i < nodes.Length; i++)
        for (int at = i; at >= 0 && !_upper[i]; at = _parents[at]) _upper[i] = _names[at] == "spine";
        _upperArmRight = Array.IndexOf(_names, "upperarm.r");
        _upperArmLeft = Array.IndexOf(_names, "upperarm.l");
        _lowerArmRight = Array.IndexOf(_names, "lowerarm.r");
        _spine = Array.IndexOf(_names, "spine");
        _chest = Array.IndexOf(_names, "chest");
        _hips = Array.IndexOf(_names, "hips");
        _upperLegRight = Array.IndexOf(_names, "upperleg.r");
        _upperLegLeft = Array.IndexOf(_names, "upperleg.l");
        _lowerLegRight = Array.IndexOf(_names, "lowerleg.r");
        _lowerLegLeft = Array.IndexOf(_names, "lowerleg.l");
        _leftArm = new bool[nodes.Length];
        for (int i = 0; i < nodes.Length; i++)
        for (int at = i; at >= 0 && !_leftArm[i]; at = _parents[at]) _leftArm[i] = _names[at] == "upperarm.l";
        _rightArm = new bool[nodes.Length];
        for (int i = 0; i < nodes.Length; i++)
        for (int at = i; at >= 0 && !_rightArm[i]; at = _parents[at]) _rightArm[i] = _names[at] == "upperarm.r";
        // (Each node's twin across the body, ".l" and ".r", for the mirrored clips; the others their own.)
        _twin = new int[nodes.Length];
        for (int i = 0; i < nodes.Length; i++)
        {
            string name = _names[i];
            string other = name.EndsWith(".l") ? name[..^2] + ".r" : name.EndsWith(".r") ? name[..^2] + ".l" : name;
            int twin = Array.IndexOf(_names, other);
            _twin[i] = twin >= 0 ? twin : i;
        }
        _neck = profile.Neck is null ? -1 : Array.IndexOf(_names, profile.Neck);
        _lifted = profile.Lifted is null ? -1 : Array.IndexOf(_names, profile.Lifted);
        int front = Array.IndexOf(_names, profile.Front);

        var skin = root.GetProperty("skins")[0];
        var joints = skin.GetProperty("joints").EnumerateArray().Select(e => e.GetInt32()).ToList();
        int bones = joints.Count;
        // (A rigid mesh hung on a bone is skinned too, wholly to its own node, as one joint more.)
        var attached = Enumerable.Range(0, nodes.Length).Where(i => profile.Attached.Contains(_names[i]) && nodes[i].TryGetProperty("mesh", out _)).ToArray();
        joints.AddRange(attached);
        _joints = joints.ToArray();
        float[] bind = Floats(skin.GetProperty("inverseBindMatrices").GetInt32(), 16);
        _inverseBind = Enumerable.Repeat(Matrix4x4.Identity, _joints.Length).ToArray();
        // (glTF stores column-major matrices for column vectors: read in order, they are the
        // row-vector matrices System.Numerics wants.)
        for (int i = 0; i < bones; i++)
        {
            var m = bind.AsSpan(i * 16, 16);
            _inverseBind[i] = new Matrix4x4(m[0], m[1], m[2], m[3], m[4], m[5], m[6], m[7], m[8], m[9], m[10], m[11], m[12], m[13], m[14], m[15]);
        }
        _skin = new Matrix4x4[_joints.Length];

        // Colours are baked into the vertices: one a material (the fox), or read from the
        // picture of the pack where each vertex points into it (the adventurers).
        var materials = root.GetProperty("materials").EnumerateArray().Select(m =>
            m.GetProperty("pbrMetallicRoughness").TryGetProperty("baseColorFactor", out var c)
                ? new Vector3(c[0].GetSingle(), c[1].GetSingle(), c[2].GetSingle()) : Vector3.One).ToArray();
        int texWidth = 0, texHeight = 0;
        byte[]? texture = profile.Texture is null ? null : PngRgba.Read(Path.Combine(directory, profile.Texture), out texWidth, out texHeight);
        List<float> positions = new(), normals = new(), weights = new(), colors = new(), glows = new();
        List<ushort> influences = new();
        List<uint> indices = new();
        var meshes = root.GetProperty("meshes").EnumerateArray().ToArray();
        int armFirst = -1, armCount = 0;
        for (int node = 0; node < nodes.Length; node++)
        {
            bool skinned = nodes[node].TryGetProperty("skin", out _);
            int hung = Array.IndexOf(attached, node);
            if (!nodes[node].TryGetProperty("mesh", out var mesh) || !skinned && hung < 0) continue;
            if (_names[node].EndsWith("_Cape")) continue; // (the adventurers go without their cape: the user asked, 11 October 2026)
            foreach (var primitive in meshes[mesh.GetInt32()].GetProperty("primitives").EnumerateArray())
            {
                var attributes = primitive.GetProperty("attributes");
                uint first = (uint)(positions.Count / 3);
                if (profile.Arm is not null && _names[node].EndsWith(profile.Arm)) armFirst = indices.Count;
                positions.AddRange(Floats(attributes.GetProperty("POSITION").GetInt32(), 3));
                normals.AddRange(Floats(attributes.GetProperty("NORMAL").GetInt32(), 3));
                int count = positions.Count / 3 - (int)first;
                if (skinned)
                {
                    weights.AddRange(Floats(attributes.GetProperty("WEIGHTS_0").GetInt32(), 4));
                    influences.AddRange(Shorts(attributes.GetProperty("JOINTS_0").GetInt32(), 4).Select(i => (ushort)i));
                }
                else
                    for (int i = 0; i < count; i++)
                    {
                        weights.AddRange([1f, 0f, 0f, 0f]);
                        influences.AddRange([(ushort)(bones + hung), 0, 0, 0]);
                    }
                indices.AddRange(Shorts(primitive.GetProperty("indices").GetInt32(), 1).Select(i => first + (uint)i));
                if (armFirst >= 0 && armCount == 0) armCount = indices.Count - armFirst;
                var color = materials[primitive.GetProperty("material").GetInt32()];
                bool glowing = profile.Glow is not null && _names[node].EndsWith(profile.Glow);
                for (int i = 0; i < count; i++) glows.Add(glowing ? 1f : profile.Pale);
                float[]? uv = texture is null ? null : Floats(attributes.GetProperty("TEXCOORD_0").GetInt32(), 2);
                for (int i = 0; i < count; i++)
                {
                    if (uv is null || texture is null)
                    {
                        colors.AddRange([color.X, color.Y, color.Z]);
                        continue;
                    }
                    int x = Math.Clamp((int)(uv[i * 2] * texWidth), 0, texWidth - 1), y = Math.Clamp((int)(uv[i * 2 + 1] * texHeight), 0, texHeight - 1);
                    int pixel = (y * texWidth + x) * 4;
                    // (As it is in the picture: turned to linear light the browns went red and the greens dark.)
                    for (int c = 0; c < 3; c++) colors.Add(texture[pixel + c] / 255f);
                }
            }
        }
        _restPositions = positions.ToArray();
        _restNormals = normals.ToArray();
        _weights = weights.ToArray();
        _influences = influences.ToArray();
        int total = _restPositions.Length / 3;
        _vertices = new float[total * Stride];
        for (int i = 0; i < total; i++)
        {
            colors.CopyTo(i * 3, _vertices, i * Stride + 6, 3);
            _vertices[i * Stride + 9] = glows[i];
        }
        _indexCount = indices.Count;

        // The clips: the model's own, and those of files that hold only a skeleton moving (the
        // KayKit packs keep them apart, one set for every character), bone to bone by name.
        ReadClips(root, Enumerable.Range(0, nodes.Length).ToArray());
        foreach (string clips in profile.Clips)
        {
            using var other = Open(Path.Combine(directory, clips));
            ReadClips(other.RootElement, other.RootElement.GetProperty("nodes").EnumerateArray()
                .Select(e => e.TryGetProperty("name", out var name) ? Array.IndexOf(_names, name.GetString()) : -1).ToArray());
        }

        // The model as it stands still gives its size and which way it faces: it is set on its
        // paws, Height tall, nose along +Z.
        for (int i = 0; i < _rest.Length; i++) _world[i] = Matrix4x4.Identity;
        Skin(n => Sample(profile.Idle, n, 0f));
        Vector3 low = new(float.MaxValue), high = new(float.MinValue);
        for (int i = 0; i < total; i++)
        {
            var p = new Vector3(_vertices[i * Stride], _vertices[i * Stride + 1], _vertices[i * Stride + 2]);
            low = Vector3.Min(low, p);
            high = Vector3.Max(high, p);
        }
        bool backwards = _world[front].Translation.Z < _world[_body].Translation.Z;
        _fit = Matrix4x4.CreateTranslation(-(low.X + high.X) / 2f, -low.Y, -_world[_body].Translation.Z)
            * Matrix4x4.CreateRotationY(backwards ? MathF.PI : 0f) * Matrix4x4.CreateScale(profile.Height / (high.Y - low.Y));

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

        if (armCount > 0)
        {
            // (Unindexed, in the colours baked above; the hand is its end farthest from the body.)
            var arm = new float[armCount * Stride];
            Vector3 armLow = new(float.MaxValue), armHigh = new(float.MinValue);
            for (int i = 0; i < armCount; i++)
            {
                int v = (int)elements[armFirst + i];
                var at = new Vector3(_restPositions[v * 3], _restPositions[v * 3 + 1], _restPositions[v * 3 + 2]);
                (armLow, armHigh) = (Vector3.Min(armLow, at), Vector3.Max(armHigh, at));
                Array.Copy(_restPositions, v * 3, arm, i * Stride, 3);
                Array.Copy(_restNormals, v * 3, arm, i * Stride + 3, 3);
                Array.Copy(_vertices, v * Stride + 6, arm, i * Stride + 6, 3);
            }
            bool leftward = MathF.Abs(armLow.X) > MathF.Abs(armHigh.X);
            _armHand = new Vector3(leftward ? armLow.X : armHigh.X, (armLow.Y + armHigh.Y) / 2f, (armLow.Z + armHigh.Z) / 2f);
            _armShoulder = _armHand with { X = leftward ? armHigh.X : armLow.X };
            _armCount = armCount;
            _armVao = gl.GenVertexArray();
            _armVbo = gl.GenBuffer();
            gl.BindVertexArray(_armVao);
            gl.BindBuffer(BufferTargetARB.ArrayBuffer, _armVbo);
            fixed (float* p = arm) gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(arm.Length * sizeof(float)), p, BufferUsageARB.StaticDraw);
            for (uint attribute = 0; attribute < 4; attribute++)
            {
                int size = attribute == 3 ? 1 : 3;
                gl.VertexAttribPointer(attribute, size, VertexAttribPointerType.Float, false, Stride * sizeof(float), (void*)((attribute == 3 ? 9 : attribute * 3) * sizeof(float)));
                gl.EnableVertexAttribArray(attribute);
            }
            gl.BindVertexArray(0);
        }
    }

    public IReadOnlyCollection<string> AnimationNames => _clips.Keys;

    /// <summary>A GLB file: its description, with its numbers ready for <see cref="Floats"/> and <see cref="Shorts"/>.</summary>
    private JsonDocument Open(string file)
    {
        byte[] bytes = File.ReadAllBytes(file);
        if (BinaryPrimitives.ReadUInt32LittleEndian(bytes) != 0x46546C67) throw new InvalidDataException("Not a GLB file");
        int jsonLength = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(12));
        var document = JsonDocument.Parse(bytes.AsMemory(20, jsonLength));
        int binaryAt = 20 + jsonLength;
        _buffer = bytes.AsSpan(binaryAt + 8, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(binaryAt))).ToArray();
        _views = document.RootElement.GetProperty("bufferViews").EnumerateArray().Select(e => e.Clone()).ToArray();
        _accessors = document.RootElement.GetProperty("accessors").EnumerateArray().Select(e => e.Clone()).ToArray();
        return document;
    }

    /// <param name="nodeOf">For each node of the file read, the node of the model it moves (negative: none).</param>
    private void ReadClips(JsonElement root, int[] nodeOf)
    {
        if (!root.TryGetProperty("animations", out var animations)) return;
        foreach (var animation in animations.EnumerateArray())
        {
            string name = animation.GetProperty("name").GetString()!;
            if (name.Contains('|')) continue; // (the fox holds every clip twice, once under the name of its armature)
            var clip = new Clip { Translation = new Track?[_names.Length], Rotation = new Track?[_names.Length], Scale = new Track?[_names.Length] };
            var samplers = animation.GetProperty("samplers").EnumerateArray().ToArray();
            foreach (var channel in animation.GetProperty("channels").EnumerateArray())
            {
                var sampler = samplers[channel.GetProperty("sampler").GetInt32()];
                var target = channel.GetProperty("target");
                string path = target.GetProperty("path").GetString()!;
                int node = nodeOf[target.GetProperty("node").GetInt32()];
                if (node < 0 || path is not ("translation" or "rotation" or "scale")) continue;
                int components = path == "rotation" ? 4 : 3;
                var track = new Track
                {
                    Times = Floats(sampler.GetProperty("input").GetInt32(), 1),
                    Values = Floats(sampler.GetProperty("output").GetInt32(), components),
                    Components = components,
                };
                (path == "rotation" ? clip.Rotation : path == "scale" ? clip.Scale : clip.Translation)[node] = track;
                clip.Duration = MathF.Max(clip.Duration, track.Times[^1]);
            }
            _clips[name] = clip;
        }
    }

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

    /// <summary>
    /// A clip's name with this after it plays it mirrored, left for right (24 October 2026: the bow in
    /// the right hand, "specchiare l'animazione"): made the first time it is asked for. Each node takes
    /// its twin's track (".l" for ".r"), turned across its X: the rig is symmetric so (every twin's rest
    /// is its twin's with X and the rotation's Y and Z the other way, to 2e-7), so the posed mesh is the
    /// clip's posed mesh seen in a mirror, exactly, and its own details (the eye patch) stay where they are.
    /// </summary>
    public const string Mirror = " mirrored";

    // The clip of that name, or its mirror made now; none if the character has no such clip.
    private Clip? Find(string name)
    {
        if (_clips.TryGetValue(name, out var clip)) return clip;
        if (!name.EndsWith(Mirror) || !_clips.TryGetValue(name[..^Mirror.Length], out var source)) return null;
        int n = _names.Length;
        var mirrored = new Clip { Duration = source.Duration, Translation = new Track?[n], Rotation = new Track?[n], Scale = new Track?[n] };
        static Track? Turned(Track? track, Vector4 signs) => track is null ? null : new Track
        {
            Times = track.Times, Components = track.Components,
            Values = track.Values.Select((v, k) => v * signs[k % track.Components]).ToArray(),
        };
        for (int i = 0; i < n; i++)
        {
            int twin = _twin[i];
            mirrored.Translation[i] = Turned(source.Translation[twin], new Vector4(-1f, 1f, 1f, 1f));
            mirrored.Rotation[i] = Turned(source.Rotation[twin], new Vector4(1f, -1f, -1f, 1f));
            mirrored.Scale[i] = source.Scale[twin];
        }
        return _clips[name] = mirrored;
    }

    private bool Has(string name) => Find(name) is not null;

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
        if (clip.Scale[node] is { } scale)
        {
            var v = scale.At(seconds);
            pose = pose with { Scale = new Vector3(v.X, v.Y, v.Z) };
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

    // A clip of the whole body over everything else (Play: rising from the ground, a hit taken, a
    // death), brought in over WholeIn seconds; held at its end or let go when it is over.
    private string? _wholeClip;
    private float _wholeTime, _wholeBlend;
    private bool _wholeHold;
    private bool _wholeFixed, _wholeReleased;
    private const float WholeIn = 0.08f;

    /// <summary>
    /// Plays <paramref name="clip"/> with the whole body, over whatever else it does; with
    /// <paramref name="hold"/> its last pose stays (a death) until another is played. Nothing for a
    /// clip the character does not have.
    /// </summary>
    public void Play(string clip, bool hold = false)
    {
        if (!Has(clip)) return;
        _wholeFixed = _wholeReleased = false;
        (_wholeClip, _wholeTime, _wholeHold) = (clip, 0f, hold);
    }

    /// <summary>A whole-body pose at a simulation-owned clip time (fall, wait on back, get up).</summary>
    public void PoseAt(string clip, float seconds)
    {
        if (!Has(clip)) return;
        _wholeClip = clip; _wholeTime = Math.Clamp(seconds, 0f, Length(clip));
        _wholeHold = _wholeFixed = true;
        _wholeReleased = false;
    }

    /// <summary>Whether a clip of the whole body (<see cref="Play"/>) is under way (or held).</summary>
    public bool Playing => _wholeClip is not null && !_wholeReleased && (_wholeHold || _wholeTime < Length(_wholeClip));

    /// <summary>Lets a reaction pose fade out when a new deliberate action takes over.</summary>
    public void ReleasePose()
    {
        if (_wholeClip is null) return;
        _wholeHold = false; _wholeFixed = _wholeReleased = true;
    }

    /// <summary>
    /// A blow with what the hand holds: the stretch of <paramref name="Clip"/> between two moments,
    /// optionally bent on the way by turns of the right arm eased from <paramref name="TurnFrom"/> to
    /// <paramref name="TurnTo"/> (upper arm round the shoulder's X, Y, Z; the elbow round X; radians)
    /// and the chest turned round the upright from <paramref name="Twist"/>'s X to its Y,
    /// played in <paramref name="Seconds"/>. A stretch that ends before it starts goes round the end
    /// of a clip that loops every <paramref name="Wrap"/> seconds, or with no <paramref name="Wrap"/> is played backwards.
    /// </summary>
    public readonly record struct Blow(string Clip, float From, float To, float Seconds, float Wrap = 0f, bool BroadSweep = false,
        Vector4 TurnFrom = default, Vector4 TurnTo = default, Vector2 Twist = default)
    {
        // Spend 32% of the gesture on the authored 15–25% side-to-side blade pass.
        public float ClipPhase(float p) => !BroadSweep ? p : p < 0.1f ? p * 1.5f
            : p < 0.42f ? 0.15f + (p - 0.1f) * (0.1f / 0.32f)
            : 0.25f + (p - 0.42f) * (0.75f / 0.58f);
    }

    /// <summary>
    /// The first of these blows (nothing for a character without its clip, or while a blow lasts);
    /// while <see cref="StrikeHeld"/> the others follow in turn, and round again. With
    /// <paramref name="through"/> the whole list is played once and no more (a gesture in several parts).
    /// <paramref name="replace"/> crossfades from the current pose when the simulation allows a new stroke.
    /// </summary>
    public void Strike(Blow[] blows, bool through = false, bool replace = false)
    {
        if (_striking && !replace || blows.Length == 0 || !blows.All(b => Has(b.Clip))) return;
        if (replace && _strikeClip is not null)
        {
            (_crossClip, _crossFrom, _crossTime) = (_strikeClip, StrikeClipSeconds(_strikeTime), 0f);
            _crossDuration = 0.06f;
        }
        (_blows, _blow, _strikeTime, _striking, _strikeThrough) = (blows, 0, 0f, true, through);
        Begin(blows[0]);
    }

    private void Begin(Blow blow)
    {
        _currentBlow = blow;
        (_strikeClip, _strikeFrom, _strikeSpan, _strikeWrap, _strikeSeconds) = (blow.Clip, blow.From, blow.To > blow.From ? blow.To - blow.From : blow.To + blow.Wrap - blow.From, blow.Wrap, blow.Seconds);
    }

    /// <summary>
    /// A clip whose right arm replaces the one of standing, walking and running (null: none): how a
    /// tool is carried when the arm hanging by the side would point it at the ground.
    /// </summary>
    public string? Carry { get; set; }

    /// <summary>The moment of <see cref="Carry"/> held still (seconds), or negative to play it with the idle.</summary>
    public float CarryAt { get; set; } = -1f;

    /// <summary>
    /// Turns added to <see cref="Carry"/>'s right arm (radians): the upper arm raised round the
    /// shoulder's X and turned round its Y, the elbow bent round X (the guard: sword before the face).
    /// </summary>
    public Vector3 CarryTurn { get; set; }

    /// <summary>How far the character crouches, 0 to 1: thighs ahead, knees bent, the hips lowered with the feet kept on the ground.</summary>
    public float Crouch { get; set; }
    /// <summary>How far the trunk leans ahead (radians, spine and chest), the head kept up to look ahead: on guard.</summary>
    public float Lean { get; set; }
    private float _crouch, _lean;
    // (At full crouch the thighs go CrouchThigh ahead and the knees twice that back; the hips come
    // down as far as that raises the feet, measured on the rig as it rests: CrouchRise.)
    private const float CrouchThigh = 1f;

    // How far bending the legs so raises the right foot under the hips (the left is its mirror).
    private float CrouchRise(float thigh)
    {
        int foot = Array.IndexOf(_names, "foot.r");
        if (foot < 0 || _upperLegRight < 0 || _lowerLegRight < 0) return 0f;
        Matrix4x4 Leg(float a)
        {
            var upper = _rest[_upperLegRight];
            var lower = _rest[_lowerLegRight];
            upper = upper with { Rotation = Quaternion.Normalize(Quaternion.Concatenate(upper.Rotation, Quaternion.CreateFromAxisAngle(Vector3.UnitX, -a))) };
            lower = lower with { Rotation = Quaternion.Normalize(Quaternion.Concatenate(lower.Rotation, Quaternion.CreateFromAxisAngle(Vector3.UnitX, 2f * a))) };
            return _rest[foot].Matrix * lower.Matrix * upper.Matrix;
        }
        return Leg(thigh).Translation.Y - Leg(0f).Translation.Y;
    }

    /// <summary>
    /// How far the right arm is swung out to the side, round the upright of the chest (radians),
    /// while standing, walking and running: what the hand holds then shows beside the body, seen from behind.
    /// </summary>
    public float CarryOut { get; set; }

    /// <summary>
    /// How far the right arm is raised from the shoulder (radians) while what it carries is before
    /// the chest: the trunk leans into the run and would lower the hand with it.
    /// </summary>
    public float CarryLift { get; set; }

    /// <summary>How far the left arm is raised from the shoulder (radians, as <see cref="CarryLift"/>): the lantern in the left hand.</summary>
    public float LeftLift { get; set; }

    /// <summary>How far the left arm is swung out to the side (radians, round the shoulder's ahead): the bow held away from the legs.</summary>
    public float LeftOut { get; set; }
    private float _leftOut;

    /// <summary>The same for the right arm (the bow in the right hand), out to the other side.</summary>
    public float RightOut { get; set; }
    private float _rightOut;

    /// <summary>How far the right elbow is bent on top of what the arm does (radians, round its X): an apple held before the waist, the arm still swinging with the steps.</summary>
    public float RightBend { get; set; }
    private float _rightBend;

    /// <summary>How fast the character swims (metres a second), negative out of the water.</summary>
    public float SwimSpeed { get; set; } = -1f;

    /// <summary>How far under the surface the swimmer is: 0 afloat, 1 wholly under (diving). Under, the body lies level.</summary>
    public float Submerged { get; set; }

    /// <summary>How much lower the head is for leaning into the water (metres): the swimmer is drawn that much higher, so it stays out.</summary>
    /// <remarks>(Only the lean of the surface counts: the deeper one of a dive keeps no head out.)</remarks>
    public float SwimRise => _profile.Height * 0.8f * (1f - MathF.Cos(MathF.Min(_swimLean, SwimLeanMoving)));

    /// <summary>While set, a blow that ends is followed at once by the next (the button is held).</summary>
    public bool StrikeHeld { get; set; }
    public void CancelStrike() { _striking = false; StrikeHeld = false; }

    /// <summary>How many times faster than written the blows go (the quick swings seen through the eyes).</summary>
    public float StrikeSpeed { get; set; } = 1f;

    /// <summary>How far through a blow (0 to 1), negative when there is none.</summary>
    public float StrikeProgress => _striking ? _strikeTime / _strikeSeconds : -1f;

    /// <param name="airborne">In the air of a jump or a fall (not swimming or flying).</param>
    /// <param name="stepHopPhase">The hop up a step (0 leaving, 0.75 landing, 1 settled), negative when not hopping.</param>
    /// <param name="stepDropPhase">The hop down a step, likewise.</param>
    /// <param name="eatProgress">How far through eating a fruit (0 to 1), negative when not eating.</param>
    public void Update(float dt, float horizontalSpeed, bool grounded, bool airborne, float verticalSpeed, float jumpSpeed, float stepHopPhase, float stepDropPhase, float eatProgress)
    {
        if (_gestureTime >= 0f && (_gestureTime += dt) >= GestureSeconds) _gestureTime = -1f;
        if (_wholeClip is not null)
        {
            if (!_wholeFixed) _wholeTime = MathF.Min(_wholeTime + dt, Length(_wholeClip));
            bool on = !_wholeReleased && (_wholeHold || _wholeTime < Length(_wholeClip));
            _wholeBlend = on ? MathF.Min(1f, _wholeBlend + dt / WholeIn) : MathF.Max(0f, _wholeBlend - dt / 0.2f);
            if (!on && _wholeBlend <= 0f) _wholeClip = null;
        }
        if (_striking && (_strikeTime += dt * StrikeSpeed) >= _strikeSeconds)
        {
            if (_strikeThrough ? _blow + 1 < _blows.Length : StrikeHeld)
            {
                (_crossClip, _crossFrom, _crossTime) = (_strikeClip, StrikeClipSeconds(_strikeSeconds), 0f);
                _crossDuration = CrossSeconds;
                _strikeTime -= _strikeSeconds;
                Begin(_blows[_blow = (_blow + 1) % _blows.Length]);
            }
            else (_striking, _strikeTime) = (false, _strikeSeconds); // (its last pose stays while it lets go)
        }
        _crossTime += dt;
        bool swimming = SwimSpeed >= 0f && _upperArmRight >= 0 && _upperArmLeft >= 0;
        float pace = Math.Clamp(SwimSpeed / 4f, 0f, 1f);
        _swimBlend = float.Lerp(_swimBlend, swimming ? 1f : 0f, 1f - MathF.Exp(-8f * dt));
        float lean = float.Lerp(float.Lerp(SwimLeanStill, SwimLeanMoving, pace), float.Lerp(DiveLeanStill, DiveLeanMoving, pace), Math.Clamp(Submerged, 0f, 1f));
        _swimLean = float.Lerp(_swimLean, swimming ? lean : 0f, 1f - MathF.Exp(-5f * dt));
        if (swimming) _swimPhase = (_swimPhase + dt * float.Lerp(0.45f, 1.15f, pace)) % 1f; // (strokes a second: treading water, swimming)
        bool carrying = Carry is not null && Has(Carry);
        if (carrying) _carryClip = Carry;
        _carryBlend = float.Lerp(_carryBlend, carrying ? 1f : 0f, 1f - MathF.Exp(-12f * dt));
        _carryOut = float.Lerp(_carryOut, CarryOut, 1f - MathF.Exp(-12f * dt));
        _carryLift = float.Lerp(_carryLift, CarryLift, 1f - MathF.Exp(-12f * dt));
        _leftLift = float.Lerp(_leftLift, LeftLift, 1f - MathF.Exp(-12f * dt));
        _leftOut = float.Lerp(_leftOut, LeftOut, 1f - MathF.Exp(-12f * dt));
        _rightOut = float.Lerp(_rightOut, RightOut, 1f - MathF.Exp(-12f * dt));
        _rightBend = float.Lerp(_rightBend, RightBend, 1f - MathF.Exp(-12f * dt));
        _crouch = float.Lerp(_crouch, Crouch, 1f - MathF.Exp(-12f * dt));
        _lean = float.Lerp(_lean, Lean, 1f - MathF.Exp(-12f * dt));
        _strikeBlend = float.Lerp(_strikeBlend, _striking ? 1f : 0f, 1f - MathF.Exp(-(_striking ? 30f : 14f) * dt));
        _idleTime = (_idleTime + dt) % Length(_profile.Idle);
        _airTime = (_airTime + dt) % Length(_profile.Leap);
        bool eating = eatProgress >= 0f;
        if (_profile.Use is null)
            _eatTime = eating || _eatBlend > 0.02f ? (_eatTime + dt) % Length(_profile.Eat) : _profile.EatFrom; // (starts as the head goes down)
        else if (eating) _eatProgress = eatProgress;
        _eatBlend = float.Lerp(_eatBlend, eating ? 1f : 0f, 1f - MathF.Exp(-9f * dt));

        // How far through a leap (0 leaving the ground, 0.5 at the top, 1 landing): a step hop
        // gives it by its phase, a jump or a fall by how fast the body rises or falls.
        float phase = stepHopPhase >= 0f ? stepHopPhase : stepDropPhase;
        bool hopping = phase >= 0f && phase < 0.75f;
        if (hopping) _airProgress = stepHopPhase >= 0f ? phase / 0.75f : 0.35f + 0.65f * phase / 0.75f;
        else if (airborne)
            _airProgress = float.Lerp(_airProgress, Math.Clamp(0.5f - 0.5f * verticalSpeed / jumpSpeed, 0f, 1f), 1f - MathF.Exp(-30f * dt));
        bool leaping = hopping || airborne;
        if (leaping && !_wasLeaping)
        {
            _leapLead = 0.5f - _leapLead;
            (_leapStill, _stillTime) = (_profile.LeapStill is null ? 0f : 1f - Math.Clamp((horizontalSpeed - StillBelow) / (RunAbove - StillBelow), 0f, 1f), 0f);
        }
        // Landing on the run, the legs go on from the stride they were held in.
        bool runLeap = _profile.Leap == _profile.Run && _profile.LeapLands > 0f;
        if (!leaping && _wasLeaping)
        {
            _landed = 0f;
            if (runLeap && _leapStill < 0.5f) _stride = (_profile.LeapLands / Length(_profile.Run) + _leapLead) % 1f;
        }
        else if (!leaping) _landed += dt;
        _wasLeaping = leaping;
        _stillTime += dt;
        _air = float.Lerp(_air, leaping ? 1f : 0f, 1f - MathF.Exp(-(leaping ? 26f : 12f) * dt));

        float desiredWalk = grounded || hopping ? Math.Clamp(horizontalSpeed / (MatchWalk ? 0.25f : 1.2f), 0f, 1f) : 0f;
        float desiredRun = grounded || hopping ? Math.Clamp((horizontalSpeed - RunFrom) / 2.5f, 0f, 1f) : 0f;
        float rate = 1f - MathF.Exp(-8f * dt);
        _walkBlend = float.Lerp(_walkBlend, desiredWalk, rate);
        _runBlend = float.Lerp(_runBlend, desiredRun, rate);
        // (Faster than the run clip was made for, as with the hands empty, the legs turn over faster.)
        float walkTurnover = 1f / Length(_profile.Walk) * (MatchWalk ? MathF.Max(horizontalSpeed, 0.2f) / WalkGroundSpeed : 1f);
        float turnover = float.Lerp(walkTurnover, 1f / Length(_profile.Run), _runBlend) * MathF.Max(horizontalSpeed / RunClipSpeed, 1f);
        // The three short steps between two jumps (Player.JumpRest long, with the key held) end where
        // the next leap, led by the other leg, leaves the ground.
        if (runLeap && _landed < Player.JumpRest)
            turnover = MathF.Max(turnover, (1.5f - (_profile.LeapLands - _profile.LeapLeaves) / Length(_profile.Run)) / Player.JumpRest);
        if (!leaping) _stride = (_stride + dt * turnover) % 1f;

        Skin(Posed);
    }


    private const float SwimLeanStill = 0.3f, SwimLeanMoving = 0.95f; // how far the trunk leans forward in the water (radians)
    // Under the surface the body lies (almost) level, the head turned up from it only DiveHeadUp to look ahead.
    private const float DiveLeanStill = 1.15f, DiveLeanMoving = 1.5f, DiveHeadUp = 0.6f;

    /// <summary>
    /// Where the legs are so far through a stroke (radians): the thigh swung back (forward when
    /// negative) and out to the side, and the knee bent.
    /// </summary>
    private static (float Swing, float Spread, float Knee) SwimLeg(float phase)
    {
        // Trailing straight while the arms pull; drawn up and apart (0.68); thrown out (0.82); together again.
        ReadOnlySpan<(float At, float Swing, float Spread, float Knee)> keys =
            [(0f, 0.1f, 0.08f, 0.15f), (0.45f, 0.1f, 0.08f, 0.15f), (0.68f, -0.75f, 0.55f, 1.5f), (0.82f, -0.15f, 0.6f, 0.25f), (1f, 0.1f, 0.08f, 0.15f)];
        for (int i = 1; i < keys.Length; i++)
        {
            if (phase > keys[i].At) continue;
            float t = (phase - keys[i - 1].At) / (keys[i].At - keys[i - 1].At);
            t = t * t * (3f - 2f * t);
            return (float.Lerp(keys[i - 1].Swing, keys[i].Swing, t), float.Lerp(keys[i - 1].Spread, keys[i].Spread, t), float.Lerp(keys[i - 1].Knee, keys[i].Knee, t));
        }
        return (keys[0].Swing, keys[0].Spread, keys[0].Knee);
    }

    /// <summary>
    /// Where the arms are so far through a stroke: how far turned ahead of the sides (radians: a
    /// quarter turn is straight ahead) and how far lowered toward the body.
    /// </summary>
    private static (float Ahead, float Down) SwimArm(float phase)
    {
        // Stretched ahead; pulled out to the sides (to 0.4); folded down along the body (to 0.62); brought ahead again.
        ReadOnlySpan<(float At, float Ahead, float Down)> keys = [(0f, 1.45f, 0.1f), (0.4f, 0.05f, 0.4f), (0.62f, 0.3f, 1.2f), (1f, 1.45f, 0.1f)];
        for (int i = 1; i < keys.Length; i++)
        {
            if (phase > keys[i].At) continue;
            float t = (phase - keys[i - 1].At) / (keys[i].At - keys[i - 1].At);
            t = t * t * (3f - 2f * t);
            return (float.Lerp(keys[i - 1].Ahead, keys[i].Ahead, t), float.Lerp(keys[i - 1].Down, keys[i].Down, t));
        }
        return (keys[0].Ahead, keys[0].Down);
    }

    /// <summary>The moment of the blow's clip that is shown so far into the blow.</summary>
    private float StrikeClipSeconds(float time)
    {
        float phase = _currentBlow.ClipPhase(Math.Clamp(time / _strikeSeconds, 0f, 1f));
        float seconds = _strikeFrom + _strikeSpan * phase;
        return _strikeWrap > 0f ? seconds % _strikeWrap : seconds;
    }

    private const float RunClipSpeed = 5.5f; // (metres a second: the sprint with something in the hand)

    /// <summary>
    /// Whether the walk's steps keep to the speed (the skeletons walking a path, 23 October 2026: "muovono
    /// i piedi troppo lentamente"): the stride stays whole from a slow pace on, and the clip turns over
    /// as fast as the body goes against <see cref="WalkGroundSpeed"/>. Off, below 1.2 m/s the walk was
    /// blended with standing: a shorter stride at the clip's own pace, the feet sliding.
    /// </summary>
    public bool MatchWalk { get; set; }
    /// <summary>Metres a second where the run starts to blend in, full 2.5 over it (the player's, over its walk: 5 November 2026).</summary>
    public float RunFrom { get; set; } = 1.4f;

    /// <summary>
    /// How fast the ground goes by under the planted foot of the walk clip at its own pace (metres a
    /// second, in the world): the foot's longest steady slide one way (the stance: the swing back is the
    /// shorter), measured once from the clip.
    /// </summary>
    public float WalkGroundSpeed => _walkGround ??= MeasureGround(_profile.Walk);
    private float? _walkGround;
    /// <summary>What <see cref="WalkGroundSpeed"/> was worked out from (for a log).</summary>
    public string WalkMeasure { get; private set; } = "";

    private float MeasureGround(string clip)
    {
        int foot = Array.IndexOf(_names, _profile.Front);
        if (foot < 0 || !Has(clip)) return 1f;
        const int Samples = 120;
        float length = Length(clip);
        var at = new Vector3[Samples];
        for (int i = 0; i < Samples; i++)
        {
            var m = Matrix4x4.Identity;
            for (int k = foot; k >= 0; k = _parents[k]) m *= Sample(clip, k, length * i / Samples).Matrix;
            at[i] = m.Translation;
        }
        // (Along whichever level axis the foot swings the wider.)
        float rangeX = at.Max(p => p.X) - at.Min(p => p.X), rangeZ = at.Max(p => p.Z) - at.Min(p => p.Z);
        float Along(int i) => rangeX > rangeZ ? at[i % Samples].X : at[i % Samples].Z;
        WalkMeasure = $"clip {length:0.00} s, piede avanti e indietro per {MathF.Max(rangeX, rangeZ) * UnitScale:0.00} m";
        float best = 0f, speed = 1f;
        foreach (float sign in new[] { 1f, -1f })
            for (int start = 0; start < Samples; start++)
            {
                int run = 0;
                while (run < Samples - 1 && sign * (Along(start + run + 1) - Along(start + run)) > 0f) run++;
                if (run <= best) continue;
                best = run;
                speed = MathF.Abs(Along(start + run) - Along(start)) / (length * run / Samples);
            }
        return MathF.Max(0.1f, speed * UnitScale);
    }

    private Pose Posed(int node)
    {
        Pose pose = Sample(_profile.Idle, node, _idleTime);
        if (_walkBlend > 0.001f) pose = Pose.Blend(pose, Sample(_profile.Walk, node, _stride * Length(_profile.Walk)), _walkBlend);
        if (_runBlend > 0.001f) pose = Pose.Blend(pose, Sample(_profile.Run, node, _stride * Length(_profile.Run)), _runBlend);
        if (_carryClip is not null && _carryBlend > 0.001f && _rightArm[node])
        {
            pose = Pose.Blend(pose, Sample(_carryClip, node, CarryAt >= 0f ? CarryAt : _idleTime % Length(_carryClip)), _carryBlend);
            if (node == _upperArmRight && CarryTurn != Vector3.Zero)
                pose = pose with { Rotation = Quaternion.Normalize(Quaternion.Concatenate(Quaternion.Concatenate(pose.Rotation,
                    Quaternion.CreateFromAxisAngle(Vector3.UnitX, CarryTurn.X * _carryBlend)), Quaternion.CreateFromAxisAngle(Vector3.UnitY, CarryTurn.Y * _carryBlend))) };
            else if (node == _lowerArmRight && CarryTurn.Z != 0f)
                pose = pose with { Rotation = Quaternion.Normalize(Quaternion.Concatenate(pose.Rotation, Quaternion.CreateFromAxisAngle(Vector3.UnitX, CarryTurn.Z * _carryBlend))) };
        }
        if (_crouch > 0.001f)
        {
            float thigh = CrouchThigh * _crouch;
            if (node == _upperLegRight || node == _upperLegLeft)
                pose = pose with { Rotation = Quaternion.Normalize(Quaternion.Concatenate(pose.Rotation, Quaternion.CreateFromAxisAngle(Vector3.UnitX, -thigh))) };
            else if (node == _lowerLegRight || node == _lowerLegLeft)
                pose = pose with { Rotation = Quaternion.Normalize(Quaternion.Concatenate(pose.Rotation, Quaternion.CreateFromAxisAngle(Vector3.UnitX, 2f * thigh))) };
            else if (node == _hips)
                pose = pose with { Position = pose.Position - new Vector3(0f, CrouchRise(thigh), 0f) };
        }
        if (MathF.Abs(_lean) > 0.001f && (node == _spine || node == _chest || node == _head))
        {
            // (Most of it in the spine, the rest in the chest; the head turned back up by part of it, to look ahead and a little down.)
            float turn = _lean * (node == _spine ? 0.7f : node == _chest ? 0.3f : -0.45f);
            pose = pose with { Rotation = Quaternion.Normalize(Quaternion.Concatenate(pose.Rotation, Quaternion.CreateFromAxisAngle(Vector3.UnitX, turn))) };
        }
        if (node == _upperArmRight && MathF.Abs(_carryOut) > 0.001f)
            pose = pose with { Rotation = Quaternion.Normalize(Quaternion.Concatenate(pose.Rotation, Quaternion.CreateFromAxisAngle(Vector3.UnitY, _carryOut * (1f - _swimBlend)))) };
        if (node == _upperArmLeft && MathF.Abs(_leftOut) > 0.001f)
            pose = pose with { Rotation = Quaternion.Normalize(Quaternion.Concatenate(pose.Rotation, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, _leftOut * (1f - _swimBlend)))) };
        if (node == _upperArmRight && MathF.Abs(_rightOut) > 0.001f) // (the left's turn mirrored: about Z the other way)
            pose = pose with { Rotation = Quaternion.Normalize(Quaternion.Concatenate(pose.Rotation, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -_rightOut * (1f - _swimBlend)))) };
        if (node == _upperArmLeft && MathF.Abs(_leftLift) > 0.001f)
            pose = pose with { Rotation = Quaternion.Normalize(Quaternion.Concatenate(pose.Rotation, Quaternion.CreateFromAxisAngle(Vector3.UnitX, _leftLift * (1f - _swimBlend)))) };
        if (node == _upperArmRight && MathF.Abs(_carryLift) > 0.001f)
            pose = pose with { Rotation = Quaternion.Normalize(Quaternion.Concatenate(pose.Rotation, Quaternion.CreateFromAxisAngle(Vector3.UnitX, _carryLift * (1f - _swimBlend)))) };
        if (node == _lowerArmRight && MathF.Abs(_rightBend) > 0.001f)
            pose = pose with { Rotation = Quaternion.Normalize(Quaternion.Concatenate(pose.Rotation, Quaternion.CreateFromAxisAngle(Vector3.UnitX, _rightBend * (1f - _swimBlend)))) };
        if (_swimBlend > 0.001f)
        {
            // The arms straight as the model rests (out to the sides) and turned from the shoulder:
            // ahead, swept out and back, down along the body, and ahead again. The trunk leans into
            // the water from the hips and the head stays up.
            bool right = _rightArm[node], left = _leftArm[node];
            if (right || left)
            {
                Pose arm = _rest[node];
                if (node == _upperArmRight || node == _upperArmLeft)
                {
                    var (ahead, down) = SwimArm(_swimPhase);
                    float side = right ? 1f : -1f;
                    var turned = Quaternion.Concatenate(Quaternion.Concatenate(arm.Rotation, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, side * down)),
                        Quaternion.CreateFromAxisAngle(Vector3.UnitY, side * ahead));
                    arm = arm with { Rotation = Quaternion.Normalize(turned) };
                }
                pose = Pose.Blend(pose, arm, _swimBlend);
            }
            else if (node == _upperLegRight || node == _upperLegLeft || node == _lowerLegRight || node == _lowerLegLeft)
            {
                // The frog's kick: the knees drawn up and apart as the arms come back, then the legs
                // thrown out and brought together straight.
                var (swing, spread, knee) = SwimLeg(_swimPhase);
                Pose leg = _rest[node];
                float side = node == _upperLegLeft ? 1f : -1f;
                var turned = node == _lowerLegRight || node == _lowerLegLeft
                    ? Quaternion.Concatenate(leg.Rotation, Quaternion.CreateFromAxisAngle(Vector3.UnitX, knee))
                    : Quaternion.Concatenate(Quaternion.Concatenate(leg.Rotation, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, side * spread)),
                        Quaternion.CreateFromAxisAngle(Vector3.UnitX, swing));
                pose = Pose.Blend(pose, leg with { Rotation = Quaternion.Normalize(turned) }, _swimBlend);
            }
            else if (node == _hips)
                pose = pose with { Rotation = Quaternion.Normalize(Quaternion.Concatenate(pose.Rotation, Quaternion.CreateFromAxisAngle(Vector3.UnitX, _swimLean))) };
            else if (node == _head)
                pose = pose with { Rotation = Quaternion.Normalize(Quaternion.Concatenate(pose.Rotation, Quaternion.CreateFromAxisAngle(Vector3.UnitX,
                    -float.Lerp(_swimLean, MathF.Min(_swimLean, DiveHeadUp), Math.Clamp(Submerged, 0f, 1f))))) };
        }
        if (_eatBlend > 0.001f)
        {
            // Bending down for the food while Interaction.TakeShare of the eating lasts, then holding it up.
            Pose eat = _profile.Use is null ? Sample(_profile.Eat, node, _eatTime)
                : _eatProgress < Interaction.TakeShare ? Sample(_profile.Eat, node, _eatProgress / Interaction.TakeShare * TakeSeconds)
                : Sample(_profile.Use, node, float.Lerp(UseFrom, UseTo, (_eatProgress - Interaction.TakeShare) / (1f - Interaction.TakeShare)));
            pose = Pose.Blend(pose, eat, _eatBlend);
        }
        if (_air > 0.001f)
        {
            float seconds = _profile.LeapLands <= 0f ? _airTime
                : _airProgress < 0.5f ? float.Lerp(_profile.LeapLeaves, _profile.LeapTop, _airProgress * 2f)
                : float.Lerp(_profile.LeapTop, _profile.LeapLands, _airProgress * 2f - 1f);
            // (When the leap is a stride of the run, half a stride later is the same pose with the legs and arms changed over.)
            if (_profile.Leap == _profile.Run) seconds = (seconds + Length(_profile.Leap) * _leapLead) % Length(_profile.Leap);
            Pose leap = Sample(_profile.Leap, node, seconds);
            if (_profile.LeapStill is { } still && _leapStill > 0.001f)
                leap = Pose.Blend(leap, Sample(still, node, _stillTime % Length(still)), _leapStill);
            // (The clip lifts the body through its leap; here the player's own motion does that.)
            if (node == _lifted) leap = leap with { Position = pose.Position };
            pose = Pose.Blend(pose, leap, _air);
        }
        if (_strikeClip is not null && _strikeBlend > 0.001f)
        {
            // The arms and the trunk strike whatever the legs do; standing still, the whole body does.
            float fade = _strikeBlend;
            if (!_upper[node]) fade *= (1f - _walkBlend) * (1f - _air);
            if (fade > 0.001f)
            {
                Pose blow = Sample(_strikeClip, node, StrikeClipSeconds(_strikeTime));
                if (_crossClip is not null && _crossTime < _crossDuration) blow = Pose.Blend(Sample(_crossClip, node, _crossFrom), blow, _crossTime / _crossDuration);
                pose = Pose.Blend(pose, blow, fade);
                if ((node == _upperArmRight || node == _lowerArmRight) && (_currentBlow.TurnFrom != Vector4.Zero || _currentBlow.TurnTo != Vector4.Zero))
                {
                    float p = Math.Clamp(_strikeTime / _strikeSeconds, 0f, 1f);
                    var turn = Vector4.Lerp(_currentBlow.TurnFrom, _currentBlow.TurnTo, p * p * (3f - 2f * p)) * fade;
                    var q = node == _lowerArmRight ? Quaternion.Concatenate(pose.Rotation, Quaternion.CreateFromAxisAngle(Vector3.UnitX, turn.W))
                        : Quaternion.Concatenate(Quaternion.Concatenate(Quaternion.Concatenate(pose.Rotation, Quaternion.CreateFromAxisAngle(Vector3.UnitX, turn.X)),
                            Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn.Y)), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, turn.Z));
                    pose = pose with { Rotation = Quaternion.Normalize(q) };
                }
                else if (node == _chest && _currentBlow.Twist != Vector2.Zero)
                {
                    float p = Math.Clamp(_strikeTime / _strikeSeconds, 0f, 1f);
                    float twist = float.Lerp(_currentBlow.Twist.X, _currentBlow.Twist.Y, p * p * (3f - 2f * p)) * fade;
                    pose = pose with { Rotation = Quaternion.Normalize(Quaternion.Concatenate(pose.Rotation, Quaternion.CreateFromAxisAngle(Vector3.UnitY, twist))) };
                }
            }
        }
        if (_wholeClip is not null && _wholeBlend > 0.001f)
            pose = Pose.Blend(pose, Sample(_wholeClip, node, _wholeTime), _wholeBlend);
        if (_gestureTime >= 0f && (node == _head || node == _neck))
        {
            float fade = Math.Clamp(_gestureTime / 0.1f, 0f, 1f) * Math.Clamp((GestureSeconds - _gestureTime) / 0.15f, 0f, 1f);
            float swing = MathF.Sin(_gestureTime / GestureSeconds * GestureCycles * MathF.Tau) * fade * (node == _head ? 0.3f : 0.15f);
            pose = pose with { Rotation = Quaternion.Normalize(pose.Rotation * Quaternion.CreateFromAxisAngle(_positive ? Vector3.UnitX : _profile.Shake, swing)) };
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

    public void DrawShadow(Matrix4x4 lightViewProjection, Vector3 feet, float heading) => Draw(BeginShadow(lightViewProjection), feet, heading);

    /// <summary>The shader for the shadow map, bound and set (for what the character holds).</summary>
    public Shader BeginShadow(Matrix4x4 lightViewProjection)
    {
        _shadowShader.Use();
        _shadowShader.Set("uViewProj", lightViewProjection);
        return _shadowShader;
    }

    /// <summary>
    /// Where that bone is in the world as last posed, for a character standing at <paramref name="feet"/>:
    /// what is held is drawn with this matrix (the hand slots), crumbs fly from the head.
    /// </summary>
    public Matrix4x4 Bone(string name, Vector3 feet, float heading)
    {
        int node = Array.IndexOf(_names, name);
        return (node < 0 ? Matrix4x4.Identity : _world[node]) * _fit * Matrix4x4.CreateRotationY(MathF.PI / 2f - heading) * Matrix4x4.CreateTranslation(feet);
    }

    /// <summary>How long the model's units are in the world (what is held is made in the same units).</summary>
    public float UnitScale => new Vector3(_fit.M11, _fit.M12, _fit.M13).Length();

    public bool HasArm => _armCount > 0;

    /// <summary>
    /// The right arm alone, as it rests: <paramref name="placed"/> takes it from a frame where the
    /// hand is at the origin and the arm runs back along +Z from it (metres) to where it is seen.
    /// </summary>
    public void DrawArm(Shader shader, Matrix4x4 placed)
    {
        if (_armCount == 0) return;
        // (The arm lies along X in the model: the hand to the origin, the shoulder turned to +Z.)
        float turn = _armShoulder.X > _armHand.X ? -MathF.PI / 2f : MathF.PI / 2f;
        shader.Set("uModel", Matrix4x4.CreateTranslation(-_armHand) * Matrix4x4.CreateRotationY(turn) * Matrix4x4.CreateScale(UnitScale) * placed);
        _gl.BindVertexArray(_armVao);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)_armCount);
        _gl.BindVertexArray(0);
    }

    public void Dispose()
    {
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteBuffer(_ebo);
        _gl.DeleteVertexArray(_vao);
        if (_armCount > 0)
        {
            _gl.DeleteBuffer(_armVbo);
            _gl.DeleteVertexArray(_armVao);
        }
        _shadowShader.Dispose();
    }
}
