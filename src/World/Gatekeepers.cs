using System.Numerics;

namespace Alone.World;

/// <summary>
/// Two skeletons keeping the door of La Torre (9 November 2026, the user: "aggiungere due scheletri all'ingresso della torre
/// principale e, con del testo sopra la testa, fai in modo che possa interagire con loro inventando una brevissima quest
/// linguistica da completare prima di sbloccare l'ingresso"): the warden asks for the password, the mage beside him knows it
/// but, dead, speaks backwards. Said the right way round, they step aside and the door opens to the action key.
/// They stand shoulder to shoulder before the door (what stops the player is the host's: <see cref="Push"/>), face the player
/// near by, and speak a line at a time (<see cref="Saying"/>), the action key passing to the next; answers are chosen by number.
/// Simulation only: the host draws them and their words.
/// </summary>
public sealed class Gatekeepers
{
    public const int Warden = 0, Mage = 1;
    public static readonly string[] Names = ["IL GUARDIANO", "IL MAGO"];

    public sealed class Keeper
    {
        public required Skeletons.Kind Kind;
        public Vector3 Position;
        public float Heading;
        public float Speed; // (how fast it walked this step: the legs follow it)
        public required Vector3 Post, Aside; // (before the door, and out of the way once the password is said)
    }

    public readonly record struct Line(int Speaker, string Text)
    {
        /// <summary>How long it stays if the action key does not pass it on.</summary>
        public float Seconds => 1.8f + 0.075f * Text.Length;
    }

    public IReadOnlyList<Keeper> Keepers => _keepers;
    private readonly Keeper[] _keepers;
    private readonly Vector2 _outward;
    private readonly Ground _ground;

    /// <summary>Whether the password has been said: the door is free.</summary>
    public bool Open { get; private set; }
    /// <summary>Whether the mage has been heard (the password among the answers from then).</summary>
    public bool HeardMage { get; private set; }

    /// <summary>The line being said, and for how long it has been.</summary>
    public Line? Saying => _queue.Count > 0 ? _queue.Peek() : null;
    public float SaidFor { get; private set; }
    private readonly Queue<Line> _queue = new();

    /// <summary>The answers the player can give the warden now (empty: none asked).</summary>
    public IReadOnlyList<string> Choices => _asking && _queue.Count == 0 ? (HeardMage ? Password : Guesses) : [];
    private bool _asking;
    private static readonly string[] Guesses = ["APRITI SESAMO", "NON LA SO"];
    private static readonly string[] Password = ["ANRETNAL", "LUCERNA", "LANTERNA"];

    public const float TalkRange = 3.6f, LeaveRange = 7f, FaceRange = 10f, Body = 0.38f, WalkSpeed = 1.1f;
    private const float PostOut = 1.5f, PostApart = 0.42f, AsideOut = 1.3f, AsideApart = 1.75f;

    /// <param name="door">The middle of the door kept.</param>
    /// <param name="outward">Which way out of the building the door looks (on the ground's plane).</param>
    public Gatekeepers(Vector3 door, Vector2 outward, Ground ground, bool open)
    {
        _ground = ground;
        _outward = Vector2.Normalize(outward);
        var across = new Vector2(-_outward.Y, _outward.X);
        var at = new Vector2(door.X, door.Z);
        Vector3 On(Vector2 p) => new(p.X, ground.Height(p.X, p.Y, door.Y + 0.5f), p.Y);
        _keepers =
        [
            new Keeper { Kind = Skeletons.Kind.Warrior, Post = On(at + _outward * PostOut - across * PostApart), Aside = On(at + _outward * AsideOut - across * AsideApart) },
            new Keeper { Kind = Skeletons.Kind.Mage, Post = On(at + _outward * PostOut + across * PostApart), Aside = On(at + _outward * AsideOut + across * AsideApart) },
        ];
        Open = open;
        float facing = MathF.Atan2(_outward.Y, _outward.X);
        foreach (var k in _keepers) (k.Position, k.Heading) = (open ? k.Aside : k.Post, facing);
    }

    /// <summary>The password said long ago (a game loaded): the keepers already aside.</summary>
    public void OpenAtOnce()
    {
        Open = true;
        foreach (var k in _keepers) k.Position = k.Aside;
    }

    /// <summary>
    /// The action key pressed, the view from <paramref name="eye"/> along <paramref name="look"/>: a line being said passes on;
    /// else a keeper looked at near by is spoken to. Whether the key was taken.
    /// </summary>
    public bool Talk(Vector3 feet, Vector3 eye, Vector3 look)
    {
        if (_queue.Count > 0 && Near(feet) is not null)
        {
            _queue.Dequeue();
            SaidFor = 0f;
            return true;
        }
        if (Looked(feet, eye, look) is not { } who) return false;
        if (who == Mage) HearMage();
        else if (Open) Say(Warden, "LA TORRE È TUA, VIANDANTE.");
        else
        {
            Say(Warden, "ALT! NESSUNO ENTRA NELLA TORRE.");
            Say(Warden, HeardMage ? "ALLORA? LA PAROLA SEGRETA." : "SOLO CHI DICE LA PAROLA SEGRETA.");
            _asking = true;
        }
        return true;
    }

    private void HearMage()
    {
        if (Open) { Say(Mage, "!OIAC"); return; } // (CIAO!)
        if (!HeardMage)
        {
            Say(Mage, "!OIAC");
            Say(Warden, "NON FARCI CASO. DA QUANDO È MORTO PARLA AL CONTRARIO.");
        }
        Say(Mage, "ANRETNAL E ATERGES ALORAP AL"); // (LA PAROLA SEGRETA E LANTERNA)
        HeardMage = true;
    }

    /// <summary>The answer numbered <paramref name="index"/> (from 0) given to the warden. Whether there was one to give.</summary>
    public bool Choose(int index)
    {
        var choices = Choices;
        if (index < 0 || index >= choices.Count) return false;
        _asking = false;
        switch (choices[index])
        {
            case "APRITI SESAMO": Say(Warden, "QUESTA È UNA TORRE, NON UNA CAVERNA."); break;
            case "NON LA SO": Say(Warden, "ALLORA CHIEDILA AL MIO COMPAGNO."); break;
            case "ANRETNAL": Say(Warden, "COSÌ LA DICE LUI. TU DILLA PER IL VERSO GIUSTO."); break;
            case "LUCERNA": Say(Warden, "QUASI. MA NO."); break;
            default:
                Say(Warden, "... GIUSTO. PASSA, VIANDANTE.");
                Say(Mage, "!OVARB"); // (BRAVO!)
                Open = true;
                break;
        }
        return true;
    }

    private void Say(int who, string text)
    {
        if (_queue.Count == 0) SaidFor = 0f;
        _queue.Enqueue(new Line(who, text));
    }

    /// <summary>The keeper whose middle the view passes near, within <see cref="TalkRange"/> of the feet.</summary>
    private int? Looked(Vector3 feet, Vector3 eye, Vector3 look)
    {
        int? best = null;
        float nearest = float.MaxValue;
        for (int i = 0; i < _keepers.Length; i++)
        {
            var chest = _keepers[i].Position + new Vector3(0f, 1f, 0f);
            if (Flat(feet, _keepers[i].Position) > TalkRange) continue;
            float along = Vector3.Dot(chest - eye, look);
            if (along <= 0f) continue;
            float off = Vector3.Distance(eye + look * along, chest);
            if (off < 0.75f && along < nearest) (best, nearest) = (i, along);
        }
        return best;
    }

    private int? Near(Vector3 feet)
    {
        for (int i = 0; i < _keepers.Length; i++)
            if (Flat(feet, _keepers[i].Position) < LeaveRange) return i;
        return null;
    }

    private static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new(a.X, a.Z), new(b.X, b.Z));

    /// <summary>A step: the lines run on and stop if the player goes away; the keepers face the player near by, and go aside once the door is free.</summary>
    public void Update(float dt, Vector3 feet)
    {
        if (Near(feet) is null) { _queue.Clear(); _asking = false; SaidFor = 0f; }
        else if (_queue.Count > 0)
        {
            SaidFor += dt;
            if (SaidFor >= _queue.Peek().Seconds) { _queue.Dequeue(); SaidFor = 0f; }
        }
        float outward = MathF.Atan2(_outward.Y, _outward.X);
        foreach (var k in _keepers)
        {
            var target = Open ? k.Aside : k.Post;
            var way = new Vector2(target.X - k.Position.X, target.Z - k.Position.Z);
            float left = way.Length();
            float want;
            if (left > 0.02f)
            {
                float step = MathF.Min(left, WalkSpeed * dt);
                var p = new Vector2(k.Position.X, k.Position.Z) + way / left * step;
                k.Position = new Vector3(p.X, _ground.Height(p.X, p.Y, k.Position.Y + 0.5f), p.Y);
                k.Speed = dt > 0f ? step / dt : 0f;
                want = MathF.Atan2(way.Y, way.X);
            }
            else
            {
                k.Speed = 0f;
                var toPlayer = new Vector2(feet.X - k.Position.X, feet.Z - k.Position.Z);
                want = toPlayer.Length() < FaceRange && toPlayer.LengthSquared() > 0.01f ? MathF.Atan2(toPlayer.Y, toPlayer.X) : outward;
            }
            float turn = MathF.IEEERemainder(want - k.Heading, MathF.Tau);
            k.Heading += turn * (1f - MathF.Exp(-6f * dt));
        }
    }

    /// <summary>The player's feet pushed out of the keepers' bodies (a body of <paramref name="radius"/>).</summary>
    public void Push(ref Vector3 feet, float radius)
    {
        foreach (var k in _keepers)
        {
            var off = new Vector2(feet.X - k.Position.X, feet.Z - k.Position.Z);
            float reach = Body + radius, d = off.Length();
            if (d >= reach) continue;
            off = d > 1e-4f ? off / d : _outward;
            feet.X = k.Position.X + off.X * reach;
            feet.Z = k.Position.Z + off.Y * reach;
        }
    }
}
