using System.Numerics;

namespace Alone.World;

/// <summary>
/// The skeletons of the night (16 October 2026, the user's rules; since 22 October they come and go
/// as Minecraft's monsters; since 23 October they walk the old paths, <see cref="Rise"/>): only at
/// night, packs of one to four, of assorted kinds, come out of sight onto a path round the player,
/// <see cref="MarchNear"/> to <see cref="MarchFar"/> away, never by a light (<see cref="Lights"/>), and
/// walk it slowly, as if they had somewhere to go (<see cref="State.Marching"/>).
/// They do not know the player is there: one notices only when the player comes within
/// <see cref="NoticeRange"/> in front of it (<see cref="NoticeCone"/>), or strikes it, and then calls
/// its group. Aware, it follows (it sees within <see cref="SightRange"/>) and hurts on contact until one
/// of the two dies (five of its blows take all the health: <see cref="BlowDamage"/>; ten of the
/// sword's ordinary hits fell it: <see cref="Health"/>). One global turn grants an attacker, the
/// others wait outside; now and then the attacker steps back and another takes its place (never two
/// blows together). Sword hits always hurt and visibly knock it back; one in trouble breaks off to
/// hide behind a tree and mend, then comes back. Each moves at its own pace and
/// keeps apart. Left behind by more than <see cref="LoseRange"/> it loses the player and goes back to
/// its path; far off, out of sight, it is gone. In the sun they burn, glow, char and burst
/// (<see cref="BurnSeconds"/>); the shade of thick boughs (<see cref="Shaded"/>) keeps them by day.
/// Pure: the game draws them (SkinnedAnimalRenderer, a model of the KayKit Skeletons pack each).
/// </summary>
public sealed class Skeletons(TerrainField terrain, Ground ground, TreeField trees, int seed)
{
    public enum Kind { Minion, Warrior, Rogue, Mage }
    public enum State { Rising, Idle, Marching, Chasing, Attacking, Returning, Staggered, KnockedDown, GettingUp, Hiding, Guarding, Dodging, Burning, Burnt, Vanishing, Dying, Gone }

    /// <summary>
    /// What a blow with a thing in the hand is worth against a skeleton, the sword's being 1 (31 October 2026: "la spada massima, l'ascia
    /// al secondo posto poi il piccone e infine a egual posto i colpi di oggetti tenuti in mano come legno o pietra"). The apple is eaten, the
    /// bow shoots, the empty hand does nothing.
    /// </summary>
    public static float Harm(Item item) => item switch { Item.Sword => 1f, Item.Axe => 0.6f, Item.Pickaxe => 0.4f, Item.Wood => 0.2f, _ => 0f };

    public const float Health = 10f;                     // (blows of the sword)
    public const float BlowDamage = Vitals.Max / 5f;     // (five blows take all the player's health)
    public const float SightRange = 20f, LoseRange = 50f;
    public const float NoticeRange = 9f, NoticeCone = 1.05f; // (metres; radians either side of where it faces: about 60°)
    // Spawning as Minecraft's (22 October 2026, "verifica che lo spawn degli scheletri avvenga in maniera
    // del tutto simile a come avviene in minecraft", then the plan the user chose): never within
    // SpawnNear of the player (Minecraft's 24 blocks), at most SpawnFar (Minecraft's 128 is past our
    // sight); a try every SpawnEvery (Minecraft tries each tick: the cap fills at once) up to MostAlive
    // (Minecraft's 70 for all monsters: ours stays low, one fights at a time); packs of up to PackMost.
    // (Since 23 October on the paths, below: SpawnFar is left for those summoned, wandering.)
    public const float SpawnNear = 24f, SpawnFar = 64f;
    public const int PackMost = 4;
    private const float ChaseSpeed = 4.5f, WalkSpeed = 1.4f, FleeSpeed = 5f; // (metres a second: the player runs at 5 with a tool, 6.8 empty-handed)
    public const float TouchRange = 0.8f, TouchInterval = 1.25f;
    public const float RecoilDistance = 2.4f, RecoilSeconds = 0.5f, RecoilHeight = 0.65f;
    public const float AssistRange = 2.7f;
    public const float FallSeconds = 0.8f, DownSeconds = 0.65f, GetUpSeconds = 0.9f;
    private const float HitPause = 0.95f;
    private const float Apart = 1.6f;                    // (metres they keep between them: they used to crowd)
    private const float PaceLeast = 0.8f, PaceMost = 1.2f; // (each its own pace, against the speeds above)
    // (The player dies the same way: Game.UpdateDeath.)
    public const float RiseSeconds = 1.6f, StaggerSeconds = 0.65f, DeathSeconds = 4.5f, SinkSeconds = 1.3f, SinkDepth = 1.6f;
    private const float Body = 0.35f;                    // (its radius, against trees, walls and the others)
    private const float WanderRadius = 8f;               // (metres round where it rose that it wanders, unaware)
    private const float SpawnEvery = 0.5f;               // (seconds between tries)
    private const float GroupsApart = 14f;               // (metres between where two groups rise)
    // Despawning as Minecraft's: past SpawnFar of the player, at once (Minecraft's 128 blocks); farther
    // than LonelyFar (32 blocks) for more than LonelySeconds (30 s; the count starts again when the
    // player comes near or strikes it), one chance in LonelyChance each twentieth of a second (a tick).
    // They sink into the ground (Vanishing). Until then: only unaware ones farther than 90 m.
    private const float LonelyFar = 32f, LonelySeconds = 30f, LonelyChance = 800f;
    // The dark by day (Minecraft's monsters spawn wherever the light is low, dense woods too): at least
    // ShadeTrees trees that cast a shadow within ShadeRadius. In the sun they flee to where they rose,
    // to sink there; one that rose in the shade stays there.
    private const float ShadeRadius = 6f;
    private const int ShadeTrees = 7;
    // Out of sight (23 October 2026, "la notte vedo gli scheletri nascere e sparire continuamente"):
    // they rise and go only where the view does not look, farther than ViewCone either side of it, as
    // Minecraft's monsters come and go mostly unseen in the dark. Seen, they stay.
    private const float ViewCone = 1.4f;
    // Round what blocks the way (a trunk, a wall, the water): turned to one side, wider until it gets
    // on, keeping that side DetourHold seconds after the last block (they used to stick among trunks).
    private const float DetourHold = 1.2f;
    private const int MostAlive = 7, MostNear = 5;       // (at most, all groups together; within LoseRange of the player: 9 and 6 until the paths made them rare, then 5 and 4 until the rounds came more often)
    // On the old paths (23 October 2026, the user's wish: at night they do not rise before the eyes;
    // they are seen walking the paths slowly, alone, in twos or more, as if they had somewhere to go,
    // and the sight of the player blinds them with rage): a pack comes into the world out of sight on
    // a path MarchNear to MarchFar from the player, already walking (Marching) at MarchSpeed, side by
    // side in rows of two RowGap apart; at a path's end it goes on along another path met there, or
    // turns back. One is lost only past MarchGone (no lonely chance: it is going somewhere).
    public const float MarchNear = 40f, MarchFar = 110f, MarchSpeed = 0.85f; // (never nearer than MarchNear: 30 until the user found them too near, then 50 to 120 until "avviciniamo di poco la distanza, tra i 40 e i 110 metri", 24 October 2026; MarchFar 80 until the far and the hidden counted as unseen)
    private const float MarchGone = 140f, RowGap = 2.2f, Abreast = 0.85f, MarchAhead = 2f, PackApart = 1f, HeldInFile = 0.6f;
    // The sun (23 October 2026, the user's wish): caught in it, one catches fire (Burning) and burns
    // to the end, even in the shade: its health goes down in BurnSeconds from full, it darkens (Burn,
    // 0 to 1) wrapped in flames, forgets the player and runs about wildly (23 October 2026, "caotica,
    // con momenti in cui scappano, altri in cui girano in un senso, altri in cui sembra che si girino a
    // destra e poi a sinistra"): spells chosen by chance one after another, bolting nearly straight
    // (BoltSpeed, BoltShare of the spells), running round one way or the other (CircleSpeed, turning
    // CircleTurn, CircleShare), or lurching right and left (WhipSpeed, the turn WhipTurn flipping every
    // 0.18 to 0.4 s); burnt out, it stands trembling CharSeconds and bursts into a puff of earth and
    // bones (Crumbled). None comes by day.
    public const float BurnSeconds = 6f, CharSeconds = 1.3f; // (12 s of agony until the user halved it)
    private const float BoltSpeed = 7f, CircleSpeed = 5.5f, WhipSpeed = 5f, WhipTurn = 7f, BoltShare = 0.35f, CircleShare = 0.35f;
    private static readonly (float Least, float Most) CircleTurn = (2.5f, 4.5f);
    // Turns: after each of its blows the attacker may give way (TurnChance, always after TurnStrokes
    // blows, and when knocked down) to one waiting within TurnReach; it waits TurnRest before its next turn.
    private const float TurnChance = 0.35f, TurnReach = 9f, TurnRest = 3f;
    private const int TurnStrokes = 3;
    // In trouble (FleeBelow of its health left, after a blow threw it back) it breaks off, runs to
    // hide behind a tree away from the player and mends there, then comes back to the fight
    // (ComeBackAt, or after HideMost); at most MostEscapes times. Untouched for HealDelay, all of
    // them mend at HealRate, hidden at HideHealRate (blows a second).
    public const float FleeBelow = 0.4f * Health, ComeBackAt = 0.8f * Health;
    public const float HealRate = 0.35f, HideHealRate = 1.2f, HealDelay = 2.5f;
    private const float HideFar = 14f, HideLeast = 1.5f, HideMost = 12f, Found = 3f;
    private const int MostEscapes = 2;
    // The player's guard (the right button with the sword, 20 October 2026, the user's wish): blows
    // from within GuardCone of where the player faces are parried (no harm, the striker thrown back
    // ParryPush); held GuardPatience on end, another goes round behind and strikes there, its blows
    // apart from the attacker's (the one time two come at once). From behind there is no guard.
    public const float GuardCone = 1.2f, GuardPatience = 1.5f, ParryPush = 0.8f;
    // (Their blows throw the player back too, as the sword throws them: metres.)
    public const float HitShove = 1f, ParryShove = 0.45f;
    private const float FlankRing = 3.4f, FlankBehind = 0.6f;
    // Their own tricks (20 October 2026, the user's wish), when the player swings at one in front
    // within ReactReach: it raises its guard (GuardChance, for GuardLeast to GuardMost seconds: blows
    // from in front, within its GuardCone, do BlockedShare of their harm and throw it back ParryPush;
    // a heavy one breaks the guard) or dodges aside and back (DodgeChance, DodgeDistance, untouchable
    // meanwhile); not again within ReactRest. And the attacker now and then comes round (FlankChance)
    // to the player's side or back (FlankSideShare of the times the side) before closing in.
    public const float GuardChance = 0.3f, DodgeChance = 0.2f, BlockedShare = 0.5f, DodgeDistance = 1.8f;
    private const float ReactReach = 3f, ReactRest = 1.5f, GuardLeast = 0.9f, GuardMost = 1.6f, DodgeSeconds = 0.5f, DodgeHop = 0.3f;
    public const float FlankChance = 0.35f;
    private const float FlankSideShare = 0.6f, FlankMost = 4f;

    /// <summary>One skeleton: what it does, where it is, its wood; and counts of what happened to it, for whoever draws it.</summary>
    public sealed class Skeleton
    {
        private static int _serial;
        /// <summary>Which one this is (its footprints know it).</summary>
        public int Serial { get; } = Interlocked.Increment(ref _serial);
        public required Kind Kind;
        /// <summary>Where it rose, round which it wanders, and where it goes back to sink at dawn.</summary>
        public required Vector2 Home;
        /// <summary>Whether it knows the player is there (summoned ones do; those that rise do not).</summary>
        public bool Aware = true;
        public Vector3 Position;
        public float Heading;
        public State State = State.Rising;
        public float Health = Skeletons.Health;
        public float Speed;          // (how fast it moved this step: the legs follow it)
        public float Sink;           // (how far into the ground it has gone: 0 to 1)
        public float StateTime;
        public int Touches, Hits, Attacks;
        /// <summary>Visual hop during knockback; Position stays on the collision-tested ground.</summary>
        public float Lift => RecoilLeft > 0f ? RecoilLift * MathF.Sin(MathF.PI * RecoilLeft / RecoilSeconds) : 0f;
        public float FallPose => State == State.GettingUp ? FallSeconds * (1f - Math.Clamp(StateTime / GetUpSeconds, 0f, 1f))
            : MathF.Min(FallSeconds, FallFrom + StateTime);
        internal float Pace = 1f, ContactRest;
        internal float RecoilLeft, RecoilTravel, RecoilLift, FallFrom;
        internal Vector2 RecoilDirection;
        internal bool SwingHit;
        internal Vector2 Wander;
        internal float Linger, Turning; // (seconds it stands where it got to, unaware; how it turns its head meanwhile)
        internal float TurnWait;     // (seconds before it may have the attacking turn again)
        internal int Strokes;        // (blows in its present turn)
        internal float SinceHit = HealDelay, Hidden; // (seconds since the sword last hurt it; it has been at its hiding place)
        internal Vector2 Hideout;
        internal float GuardFor, ReactWait, FlankTime;
        internal float FlankAngle = float.NaN; // (where round the player, from the way the player faces, it means to come from; NaN: straight)
        internal int Reactions;
        /// <summary>How many sword blows its guard has taken, and how many it has dodged.</summary>
        public int Blocks, Dodges;
        /// <summary>How many times it has broken off the fight to hide and mend.</summary>
        public int Escapes;
        internal int Group, Id, Steps;
        internal float Lonely;        // (seconds farther than LonelyFar from the player, unstruck)
        internal bool InDark;         // (at night, or in the shade by day: this step)
        internal float DetourSide, DetourLeft; // (the side it goes round by, and how long it keeps it)
        /// <summary>How burnt by the sun it is: 0 untouched, 1 as dark as it gets (still to be made out), when it bursts.</summary>
        public float Burn;
        internal float CharFrom;
        /// <summary>The path it walks (none: it rose as before and wanders where it rose).</summary>
        public Trail? Path;
        internal float Along, Slot, Aside, MarchPace = 1f; // (where on its path, in points; its row behind the head, in points; how far aside of the line)
        internal int Dir = 1;        // (which way along the path: +1 toward its last point)
        /// <summary>On fire, what it is doing: 0 bolting, 1 running round, 2 lurching right and left.</summary>
        public int PanicMode;
        internal float Whip;         // (seconds before its next lurch the other way)
        internal float Held;         // (seconds it has been held up walking its path)
        /// <summary>Seconds since it came into the world.</summary>
        public float Age;
        public bool Alive => State is not (State.Dying or State.Gone);
    }

    private readonly List<Skeleton> _all = new();
    private readonly List<TreeInstance> _near = new();
    private float _look, _clock;
    // How long between the packs of a night (seconds; the first FirstPack after nightfall, the time
    // turned back with R too): rare, as the user wants them (23 October 2026: "un incontro raro", other
    // creatures will people the world), but with none within MarchFar the wait runs EmptyHurry times
    // as fast (24 October 2026: "a notte fatta non vedo uno scheletro se non cercandolo per svariati
    // minuti di cammino. Va resa un po' più dinamica"). The checks shorten it.
    public (float Least, float Most) PackWait { get; set; } = (40f, 100f); // (150 to 330 s until the user wanted the rounds more often; then 60 to 150 until "aumentiamo la probabilità che questi si palesino del 50%", 24 October 2026: half as many again)
    private static readonly (float Least, float Most) FirstPack = (2f, 6f); // (6 to 40 s until then)
    private const float EmptyHurry = 3f;
    private float _packWait;
    private bool _wasNight;
    private int _groups, _serial;
    private Skeleton? _attacker;
    private float _touchRest;
    public Skeleton? ActiveFighter => _attacker;
    private Skeleton? _flanker;
    private float _guardTime;
    /// <summary>The one going round behind a player who has stood too long on guard, if any.</summary>
    public Skeleton? Flanker => _flanker;
    /// <summary>Whether the player is on guard this step, and the way they face (radians, as the headings).</summary>
    public bool Guarding { get; set; }
    public float GuardFacing { get; set; }
    /// <summary>The way the player faces (radians, as the headings): flanks are taken from it.</summary>
    public float PlayerFacing { get; set; }
    /// <summary>How many blows the guard has parried; the one that struck the last.</summary>
    public int Parries { get; private set; }
    /// <summary>Where and how far their blows this step throw the player (a direction times metres; zero for none).</summary>
    public Vector2 PlayerShove { get; private set; }
    public Skeleton? LastParried { get; private set; }

    public IReadOnlyList<Skeleton> All => _all;
    /// <summary>A group rose: where, and how many (for a log).</summary>
    public Action<Vector2, int>? Risen { get; set; }
    /// <summary>Whether groups rise at night (off: only those summoned; for checks).</summary>
    public bool Rising { get; set; } = true;
    /// <summary>The lights about (where, and how far they reach): none rises within one (Minecraft's block light 0). The game fills it.</summary>
    public List<(Vector2 At, float Reach)> Lights { get; } = new();
    /// <summary>Where the view looks (radians, as the headings); NaN: nowhere, all out of sight (checks).</summary>
    public float ViewFacing { get; set; } = float.NaN;

    // Whether a point is out of the view: behind it, beyond ViewCone either side.
    private bool OutOfSight(Vector2 at, Vector2 player)
    {
        if (float.IsNaN(ViewFacing)) return true;
        var d = at - player;
        float far = d.Length();
        return far > 1e-3f && Vector2.Dot(d / far, new Vector2(MathF.Cos(ViewFacing), MathF.Sin(ViewFacing))) < MathF.Cos(ViewCone);
    }

    /// <summary>Whether a point is in the shade of thick boughs, dark enough by day for them.</summary>
    public bool Shaded(Vector2 at)
    {
        _shade.Clear();
        trees.Near(new Vector3(at.X, terrain.Height(at.X, at.Y), at.Y), ShadeRadius + 3f, _shade); // (Near measures in 3D: margin for the slopes)
        int boughs = 0;
        foreach (var tree in _shade)
            if (Vector2.DistanceSquared(new(tree.Position.X, tree.Position.Z), at) < ShadeRadius * ShadeRadius && Rendering.TreeModels.CastsShadow(tree.Variant) && ++boughs >= ShadeTrees) return true;
        return false;
    }
    private readonly List<TreeInstance> _shade = new();

    // Where one of a pack may come: dry, not too near the player, by no light, unseen; never by day
    // (not even in the shade: 23 October 2026).
    private bool CanRise(Vector2 at, Vector2 player, bool night) =>
        night
        && terrain.Height(at.X, at.Y) >= TerrainField.WaterLevel + 0.3f
        && Vector2.Distance(at, player) >= SpawnNear
        && !Lights.Any(l => Vector2.DistanceSquared(l.At, at) < l.Reach * l.Reach)
        && Unseen(at, player)
        && trees.Built(at); // (the trees there are there: it would stand inside a trunk)

    /// <summary>
    /// Whether one there cannot be seen coming or going (24 October 2026: the paths ahead are in the view,
    /// and those that came only behind were never met): out of the view, or past <see cref="FarUnseen"/>
    /// (a speck of a few pixels at night), or behind the lie of the land from the eyes.
    /// </summary>
    public bool Unseen(Vector2 at, Vector2 player)
    {
        if (OutOfSight(at, player) || Vector2.Distance(at, player) >= FarUnseen) return true;
        // The land between the eyes and its head, every few metres, short of it.
        var top = new Vector3(at.X, terrain.Height(at.X, at.Y) + 1.3f, at.Y);
        var line = top - _eye;
        float length = new Vector2(line.X, line.Z).Length();
        for (float d = 3f; d < length - 3f; d += 3f)
        {
            var q = _eye + line * (d / length);
            if (terrain.Height(q.X, q.Z) > q.Y + 0.2f) return true;
        }
        return false;
    }
    public const float FarUnseen = 95f;
    private Vector3 _eye;
    private Vector2 _motion, _lastPlayer = new(float.NaN); // (the player's way, metres a second, smoothed)
    /// <summary>The old paths they walk at night (none: none comes).</summary>
    public AncientWorld? Paths { get; set; }
    /// <summary>Where those burnt out by the sun burst this step (the host throws the earth and bones).</summary>
    public List<Vector3> Crumbled { get; } = new();
    /// <summary>Temple walls/columns they cannot walk through, if any.</summary>
    public Structures? Architecture { get; set; }

    /// <summary>
    /// A step: groups rise at night, see, follow, strike, go back, flee the sun. Returns the damage
    /// they deal the player this step. <paramref name="playerHere"/>: whether the player can be seen
    /// and struck at all (not dead, not flying, the game under way).
    /// </summary>
    public float Update(Vector3 player, bool playerHere, bool night, float dt)
    {
        float damage = 0f;
        var to = new Vector2(player.X, player.Z);
        PlayerShove = Vector2.Zero;
        Crumbled.Clear();
        _clock += dt;
        _day = !night;
        _eye = player + new Vector3(0f, 1.6f, 0f);
        if (!float.IsNaN(_lastPlayer.X) && dt > 0f)
            _motion = Vector2.Lerp(_motion, (to - _lastPlayer) / dt, 1f - MathF.Exp(-2f * dt));
        _lastPlayer = to;
        // (By day those in the shade are as at night: worked out for each in its step, the newcomers too.)
        _touchRest = MathF.Max(0f, _touchRest - dt);
        // (Burning, they fight on: blind with rage.)
        if (!playerHere || _attacker is { } current && (!current.Alive
            || current.State is not (State.Chasing or State.Attacking or State.Staggered or State.KnockedDown or State.GettingUp or State.Guarding or State.Dodging)
            || Vector2.Distance(new(current.Position.X, current.Position.Z), to) > LoseRange)) ReleaseTurn();
        if (_attacker is null && playerHere)
            // (The nearest that has not just given way; one that has, if nobody else is there.)
        {
            _attacker = _all.Where(s => s.State == State.Chasing && Vector2.Distance(new(s.Position.X, s.Position.Z), to) < LoseRange)
                .OrderBy(s => s.TurnWait > 0f).ThenBy(s => Vector2.DistanceSquared(new(s.Position.X, s.Position.Z), to)).FirstOrDefault();
            // (Already at the player, it strikes; from farther it may come round first.)
            if (_attacker is { } next && Vector2.Distance(new(next.Position.X, next.Position.Z), to) > 2f * TouchRange) MayFlank(next);
        }
        // Too long on guard: one of those waiting goes round behind.
        _guardTime = Guarding && playerHere ? _guardTime + dt : 0f;
        if (_flanker is { } flank && (_guardTime < GuardPatience || flank == _attacker
            || flank.State is not (State.Chasing or State.Attacking))) _flanker = null;
        if (_flanker is null && _guardTime >= GuardPatience)
            _flanker = _all.Where(s => s != _attacker && s.State == State.Chasing && Vector2.Distance(new(s.Position.X, s.Position.Z), to) < TurnReach)
                .OrderBy(s => Vector2.DistanceSquared(new(s.Position.X, s.Position.Z), to)).FirstOrDefault();
        // Now and then, at night, a pack comes onto a path somewhere round the player (a rare meeting:
        // the first of a night FirstPack after it falls, the others PackWait apart, sooner with none
        // about; not before the trees round the player are there: they would stand inside trunks).
        if (night && !_wasNight) _packWait = MathF.Min(PackWait.Least, float.Lerp(FirstPack.Least, FirstPack.Most, Hash(_groups + 1, 240)));
        _wasNight = night;
        if (night) _packWait -= _all.Any(k => k.Alive && Vector2.Distance(new(k.Position.X, k.Position.Z), to) < MarchFar) ? dt : EmptyHurry * dt;
        if (Rising && night && _packWait <= 0f && (_look -= dt) <= 0f)
        {
            _look = SpawnEvery;
            int before = _all.Count;
            if (_all.Count(k => k.Alive) < MostAlive
                && _all.Count(k => k.Alive && Vector2.Distance(new(k.Position.X, k.Position.Z), to) < LoseRange) < MostNear
                && Rise(to, night))
            {
                Risen?.Invoke(_all[^1].Home, _all.Count - before);
                _packWait = float.Lerp(PackWait.Least, PackWait.Most, Hash(_groups, 230));
            }
        }
        TurnAtEnds();
        foreach (var s in _all)
        {
            s.StateTime += dt;
            s.Age += dt;
            s.TurnWait = MathF.Max(0f, s.TurnWait - dt);
            s.Speed = 0f;
            s.ContactRest = MathF.Max(0f, s.ContactRest - dt);
            Recoil(s, dt);
            Mend(s, dt);
            var at = new Vector2(s.Position.X, s.Position.Z);
            float distance = Vector2.Distance(at, to);
            bool sees = playerHere && distance < SightRange;
            // Gone as Minecraft's monsters go: at once past SpawnFar, by chance when long alone; unseen.
            // (Those walking a path go only far off: they are going somewhere.)
            s.Lonely = distance > LonelyFar && s.Path is null ? s.Lonely + dt : 0f;
            if (Rising && s.Alive && s.State is not (State.Vanishing or State.Rising or State.Burnt) && (s.Path is null ? OutOfSight(at, to) : Unseen(at, to))
                && (distance > (s.Path is null ? SpawnFar : MarchGone) || s.Lonely > LonelySeconds && Hash(s.Id, 900_000 + (int)(_clock * 20f)) < 1f - MathF.Pow(1f - 1f / LonelyChance, 20f * dt)))
            {
                Enter(s, State.Vanishing);
                continue;
            }
            bool notices = s.Aware ? sees : Notices(s, to, distance, playerHere);
            s.ReactWait = MathF.Max(0f, s.ReactWait - dt);
            s.InDark = night || s.Alive && Shaded(at);
            // The sun sets them on fire, whatever they were doing: they forget the player.
            if (!s.InDark && s.Alive && s.State is not (State.Vanishing or State.Burning or State.Burnt))
            {
                if (s == _attacker) ReleaseTurn();
                if (s == _flanker) _flanker = null;
                (s.Aware, s.Linger, s.RecoilLeft) = (false, 0f, 0f);
                Enter(s, State.Burning);
            }
            switch (s.State)
            {
                case State.Burning:
                    s.Burn = MathF.Min(1f, s.Burn + dt / BurnSeconds);
                    s.Health -= Health / BurnSeconds * dt;
                    s.SinceHit = 0f; // (no mending on fire)
                    if (s.Health <= 0f)
                    {
                        (s.Health, s.CharFrom) = (0f, s.Burn);
                        Enter(s, State.Burnt);
                        break;
                    }
                    Panic(s, at, dt);
                    break;
                case State.Rising:
                    if (s.StateTime >= RiseSeconds)
                    {
                        if (notices) Alert(s);
                        else Enter(s, State.Idle);
                    }
                    break;
                case State.Idle:
                    // Unaware, they wander about where they rose: walk somewhere near, stand a while
                    // looking round, walk on.
                    if (notices) { Alert(s); break; }
                    if (s.Linger > 0f)
                    {
                        s.Linger -= dt;
                        s.Heading += s.Turning * dt;
                        if (s.Linger <= 0f) { s.Wander = WanderPoint(s); s.StateTime = 0f; }
                        break;
                    }
                    if (s.StateTime > 14f || Vector2.Distance(at, s.Wander) < 0.8f) { Linger(s); break; }
                    Steer(s, s.Wander, PatrolSpeed * s.Pace, dt);
                    break;
                case State.Marching:
                    if (notices) { Alert(s); break; }
                    March(s, dt);
                    break;
                case State.Returning:
                    // (Back to where it rose, or to its path, unaware again, and about there.)
                    if (notices) { Alert(s); break; }
                    if (Vector2.Distance(at, s.Home) < 1.5f)
                    {
                        if (s.Path is not null) Enter(s, State.Marching);
                        else { Enter(s, State.Idle); Linger(s); }
                    }
                    else Steer(s, s.Home, WalkSpeed * s.Pace, dt);
                    break;
                case State.Chasing:
                    if (!playerHere || distance > LoseRange) { Lose(s); break; }
                    if (s == _flanker) { Flank(s, player, to, dt); break; }
                    if (s != _attacker) { Circle(s, to, distance, dt); break; }
                    // (Coming round to the player's side or back first, now and then.)
                    if (!float.IsNaN(s.FlankAngle))
                    {
                        s.FlankTime += dt;
                        if (s.FlankTime < FlankMost && !RoundTo(s, to, dt, PlayerFacing + s.FlankAngle)) break;
                        s.FlankAngle = float.NaN;
                    }
                    Steer(s, to, ChaseSpeed * s.Pace, dt, keepAway: Player.BodyRadius + Body);
                    Face(s, to, dt);
                    if (Vector2.Distance(new(s.Position.X, s.Position.Z), to) <= TouchRange
                        && MathF.Abs(player.Y - s.Position.Y) < 1.2f && _touchRest <= 0f && s.ContactRest <= 0f)
                    {
                        Enter(s, State.Attacking);
                        s.Attacks++;
                        s.Strokes++;
                        s.SwingHit = false;
                        _touchRest = TouchInterval;
                    }
                    break;
                case State.Attacking:
                    // A single visible sword stroke at contact, with damage at its crossing.
                    if (!playerHere || distance > LoseRange) { Lose(s); break; }
                    if (!s.SwingHit && s.StateTime >= SwordSwing.ImpactAt)
                    {
                        s.SwingHit = true;
                        if (distance <= 1.25f && MathF.Abs(player.Y - s.Position.Y) < 1.2f)
                        {
                            var back = to - at;
                            back = back.LengthSquared() > 1e-6f ? Vector2.Normalize(back) : new Vector2(MathF.Cos(s.Heading), MathF.Sin(s.Heading));
                            if (Parried(s, to)) { Parry(s, to); PlayerShove += back * ParryShove; }
                            else
                            {
                                damage += BlowDamage;
                                s.Touches++;
                                PlayerShove += back * HitShove;
                            }
                        }
                    }
                    if (s.StateTime >= SwordSwing.Seconds)
                    {
                        Enter(s, State.Chasing);
                        MayGiveWay(s, to);
                        if (s == _attacker) MayFlank(s);
                    }
                    break;
                case State.Guarding:
                    // On guard facing the player, standing, until it lowers it.
                    if (!playerHere || distance > LoseRange) { Lose(s); break; }
                    Face(s, to, dt);
                    if (s.StateTime >= s.GuardFor) Enter(s, State.Chasing);
                    break;
                case State.Dodging:
                    // (The hop aside is the recoil's; then back to it.)
                    Face(s, to, dt);
                    if (s.StateTime >= DodgeSeconds && s.RecoilLeft <= 0f) Enter(s, State.Chasing);
                    break;
                case State.Staggered:
                    Face(s, to, dt);
                    if (s.StateTime >= StaggerSeconds && !MayHide(s, to)) { Enter(s, State.Chasing); MayGiveWay(s, to); }
                    break;
                case State.KnockedDown:
                    if (s.StateTime >= FallSeconds - s.FallFrom + DownSeconds) Enter(s, State.GettingUp);
                    break;
                case State.GettingUp:
                    if (s.StateTime >= GetUpSeconds && !MayHide(s, to)) Enter(s, State.Chasing);
                    break;
                case State.Hiding:
                    // Off to its hiding place, there to mend facing the player's way; back to the fight
                    // mended, or when it has waited long, or at once if the player finds it.
                    if (!playerHere || distance > LoseRange) { Lose(s); break; }
                    if (s.RecoilLeft > 0f) break;
                    if (s.Hidden > 0f && distance < Found || s.StateTime > HideMost || s.Hidden > HideLeast && s.Health >= ComeBackAt)
                    {
                        Enter(s, State.Chasing);
                        break;
                    }
                    if (Vector2.Distance(at, s.Hideout) > 0.6f) Steer(s, s.Hideout, FleeSpeed * s.Pace, dt);
                    else { s.Hidden += dt; Face(s, to, dt); }
                    break;
                case State.Burnt:
                    // Darkening to the end where it stands, trembling, then a burst of earth and bones.
                    s.Burn = MathF.Max(s.Burn, float.Lerp(s.CharFrom, 1f, MathF.Min(1f, s.StateTime / (0.6f * CharSeconds))));
                    if (s.StateTime >= CharSeconds)
                    {
                        Crumbled.Add(s.Position);
                        Enter(s, State.Gone);
                    }
                    break;
                case State.Vanishing:
                    s.Sink = MathF.Min(1f, s.StateTime / SinkSeconds);
                    if (s.Sink >= 1f) Enter(s, State.Gone);
                    break;
                case State.Dying:
                    s.Sink = Math.Clamp((s.StateTime - DeathSeconds + SinkSeconds) / SinkSeconds, 0f, 1f);
                    if (s.StateTime >= DeathSeconds) Enter(s, State.Gone);
                    break;
            }
        }
        _all.RemoveAll(s => s.State == State.Gone);
        return damage;
    }

    private const float PatrolSpeed = 1f; // (metres a second, wandering)

    // On fire: a spell of bolting, of running round, or of lurching right and left, then another.
    private void Panic(Skeleton s, Vector2 at, float dt)
    {
        if ((s.Linger -= dt) <= 0f)
        {
            s.Steps++;
            float roll = Hash(s.Id, 6000 + s.Steps), side = Hash(s.Id, 6100 + s.Steps) < 0.5f ? -1f : 1f, more = Hash(s.Id, 6200 + s.Steps);
            (s.PanicMode, s.Linger, s.Turning) = roll < BoltShare ? (0, 0.5f + 0.8f * more, side * 0.4f * more)
                : roll < BoltShare + CircleShare ? (1, 0.8f + 1f * more, side * float.Lerp(CircleTurn.Least, CircleTurn.Most, more))
                : (2, 0.7f + 0.8f * more, side * WhipTurn);
            s.Whip = 0.09f + 0.1f * more; // (the first lurch half as long: it swings about where it was going)
        }
        if (s.PanicMode == 2 && (s.Whip -= dt) <= 0f)
        {
            s.Steps++;
            (s.Whip, s.Turning) = (0.18f + 0.22f * Hash(s.Id, 6300 + s.Steps), -s.Turning);
        }
        s.Heading += s.Turning * dt;
        float speed = s.PanicMode switch { 0 => BoltSpeed, 1 => CircleSpeed, _ => WhipSpeed };
        Steer(s, at + new Vector2(MathF.Cos(s.Heading), MathF.Sin(s.Heading)) * 2f, speed * s.Pace, dt);
    }
    private bool _day;

    // Whether the guard stops this one's blow: on guard, and it strikes from in front.
    private bool Parried(Skeleton s, Vector2 player)
    {
        if (!Guarding) return false;
        var d = new Vector2(s.Position.X, s.Position.Z) - player;
        if (d.LengthSquared() < 1e-6f) return true;
        return Vector2.Dot(Vector2.Normalize(d), new Vector2(MathF.Cos(GuardFacing), MathF.Sin(GuardFacing))) > MathF.Cos(GuardCone);
    }

    // The blade meets the guard: no harm, and the striker is thrown back a little.
    private void Parry(Skeleton s, Vector2 player)
    {
        Parries++;
        LastParried = s;
        var away = new Vector2(s.Position.X, s.Position.Z) - player;
        s.RecoilDirection = away.LengthSquared() > 1e-6f ? Vector2.Normalize(away) : new Vector2(MathF.Cos(GuardFacing), MathF.Sin(GuardFacing));
        (s.RecoilLeft, s.RecoilTravel, s.RecoilLift) = (RecoilSeconds, ParryPush, 0f);
    }

    // Round the ring to behind the player's guard, then in to strike there (its own blows, not the turn's).
    private void Flank(Skeleton s, Vector3 player, Vector2 to, float dt)
    {
        if (!RoundTo(s, to, dt, GuardFacing + MathF.PI)) return;
        Steer(s, to, ChaseSpeed * s.Pace, dt, keepAway: Player.BodyRadius + Body);
        Face(s, to, dt);
        if (Vector2.Distance(new(s.Position.X, s.Position.Z), to) <= TouchRange && MathF.Abs(player.Y - s.Position.Y) < 1.2f && s.ContactRest <= 0f)
        {
            Enter(s, State.Attacking);
            s.Attacks++;
            s.SwingHit = false;
            s.ContactRest = TouchInterval + SwordSwing.Seconds;
        }
    }

    // Round the ring about the player toward `angle` (radians round the player, as the headings);
    // whether it is there (within FlankBehind), to close in from that side.
    private bool RoundTo(Skeleton s, Vector2 to, float dt, float angle)
    {
        var at = new Vector2(s.Position.X, s.Position.Z);
        float current = MathF.Atan2(at.Y - to.Y, at.X - to.X);
        float off = MathF.IEEERemainder(angle - current, MathF.Tau);
        if (MathF.Abs(off) <= FlankBehind) return true;
        float step = current + Math.Clamp(off, -0.5f, 0.5f);
        Steer(s, to + new Vector2(MathF.Cos(step), MathF.Sin(step)) * FlankRing, ChaseSpeed * s.Pace, dt, avoid: to);
        Face(s, to, dt);
        return false;
    }

    // The attacker sometimes means to come at the player's side or back.
    private void MayFlank(Skeleton s)
    {
        s.FlankAngle = float.NaN;
        if (Hash(s.Id, 8000 + s.Attacks * 7 + s.Hits) >= FlankChance) return;
        float side = Hash(s.Id, 8100 + s.Attacks) < 0.5f ? 1f : -1f;
        s.FlankAngle = Hash(s.Id, 8200 + s.Attacks) < FlankSideShare ? side * MathF.PI / 2f : MathF.PI;
        s.FlankTime = 0f;
    }

    /// <summary>
    /// The player swings from <paramref name="from"/> toward <paramref name="facing"/>: the one in
    /// front within reach may raise its guard or dodge (once in a while each).
    /// </summary>
    public void PlayerSwings(Vector3 from, float facing)
    {
        var ahead = new Vector2(MathF.Cos(facing), MathF.Sin(facing));
        Skeleton? target = null;
        float best = ReactReach;
        foreach (var s in _all)
        {
            if (s.State != State.Chasing || s.ReactWait > 0f || MathF.Abs(s.Position.Y - from.Y) > 1.7f) continue;
            var d = new Vector2(s.Position.X - from.X, s.Position.Z - from.Z);
            float distance = d.Length();
            if (distance > best || distance > 1e-4f && Vector2.Dot(d / distance, ahead) < 0.35f) continue;
            (target, best) = (s, distance);
        }
        if (target is not { } t) return;
        t.Reactions++;
        t.ReactWait = ReactRest;
        float roll = Hash(t.Id, 7000 + t.Reactions);
        if (roll < GuardChance)
        {
            t.GuardFor = float.Lerp(GuardLeast, GuardMost, Hash(t.Id, 7100 + t.Reactions));
            Enter(t, State.Guarding);
        }
        else if (roll < GuardChance + DodgeChance)
        {
            // Aside and a little back, to one side or the other.
            var away = new Vector2(t.Position.X - from.X, t.Position.Z - from.Z);
            away = away.LengthSquared() > 1e-6f ? Vector2.Normalize(away) : ahead;
            float side = Hash(t.Id, 7200 + t.Reactions) < 0.5f ? 1f : -1f;
            t.RecoilDirection = Vector2.Normalize(away * 0.5f + new Vector2(-away.Y, away.X) * side);
            (t.RecoilLeft, t.RecoilTravel, t.RecoilLift) = (RecoilSeconds, DodgeDistance, DodgeHop);
            t.Dodges++;
            Enter(t, State.Dodging);
        }
    }

    // Untouched a while, it mends; hidden, faster.
    private static void Mend(Skeleton s, float dt)
    {
        s.SinceHit += dt;
        if (!s.Alive || s.State is State.KnockedDown or State.GettingUp || s.SinceHit < HealDelay) return;
        float rate = s.State == State.Hiding && s.Hidden > 0f ? HideHealRate : HealRate;
        s.Health = MathF.Min(Health, s.Health + rate * dt);
    }

    // In trouble, it breaks off and goes to hide (whether it did).
    private bool MayHide(Skeleton s, Vector2 player)
    {
        if (s.Health > FleeBelow || s.Escapes >= MostEscapes) return false;
        s.Escapes++;
        s.Hideout = Hideout(s, player);
        s.Hidden = 0f;
        if (s == _attacker) ReleaseTurn();
        Enter(s, State.Hiding);
        return true;
    }

    // Behind the nearest tree that stands away from the player (the trunk between them); with none
    // near, just away from the player.
    private Vector2 Hideout(Skeleton s, Vector2 player)
    {
        var at = new Vector2(s.Position.X, s.Position.Z);
        var away = at - player;
        away = away.LengthSquared() > 1e-4f ? Vector2.Normalize(away) : new Vector2(MathF.Cos(s.Heading + MathF.PI), MathF.Sin(s.Heading + MathF.PI));
        _near.Clear();
        trees.Near(s.Position, 22f, _near);
        Vector2? best = null;
        float closest = float.MaxValue;
        foreach (var tree in _near)
        {
            float thick = Rendering.TreeModels.TrunkRadius(tree.Variant) * tree.Scale;
            if (thick < 0.12f) continue; // (flowers and reeds hide nothing)
            var trunk = new Vector2(tree.Position.X, tree.Position.Z);
            var from = trunk - player;
            float far = from.Length();
            if (far < HideFar - 4f || far < 1e-3f || Vector2.Dot(from / far, away) < 0.2f) continue;
            var behind = trunk + from / far * (thick + Body + 0.15f);
            if (terrain.Height(behind.X, behind.Y) < TerrainField.WaterLevel + 0.3f) continue;
            float d = Vector2.DistanceSquared(behind, at);
            if (d < closest) (best, closest) = (behind, d);
        }
        if (best is { } hide) return hide;
        for (float turn = 0f; turn < 3f; turn += 0.6f)
            foreach (float side in new[] { turn, -turn })
            {
                var d = new Vector2(away.X * MathF.Cos(side) - away.Y * MathF.Sin(side), away.X * MathF.Sin(side) + away.Y * MathF.Cos(side));
                var spot = player + d * HideFar;
                if (terrain.Height(spot.X, spot.Y) > TerrainField.WaterLevel + 0.3f) return spot;
            }
        return at;
    }

    private void ReleaseTurn()
    {
        if (_attacker is null) return;
        _attacker.Strokes = 0;
        _attacker = null;
    }

    // After its blow, or a blow of the player's that threw it back: sometimes, and always after a
    // few of its own blows, it steps back and lets another come.
    private void MayGiveWay(Skeleton s, Vector2 player)
    {
        if (s.Strokes >= TurnStrokes || Hash(s.Id, 1000 + s.Attacks * 31 + s.Hits) < TurnChance) GiveWay(s, player);
    }

    // The attacker gives way to another waiting near, if there is one: it goes back to the ring
    // and the other comes (the global TouchInterval still keeps their blows apart).
    private void GiveWay(Skeleton s, Vector2 player)
    {
        if (s != _attacker || !_all.Any(k => k != s && k.State == State.Chasing
            && Vector2.Distance(new(k.Position.X, k.Position.Z), player) < TurnReach)) return;
        s.TurnWait = TurnRest;
        ReleaseTurn();
    }

    // Unaware, it notices the player only near and in front of it.
    private static bool Notices(Skeleton s, Vector2 player, float distance, bool playerHere)
    {
        if (!playerHere || distance >= NoticeRange) return false;
        if (distance < 1e-3f) return true;
        var d = (player - new Vector2(s.Position.X, s.Position.Z)) / distance;
        return Vector2.Dot(d, new Vector2(MathF.Cos(s.Heading), MathF.Sin(s.Heading))) > MathF.Cos(NoticeCone);
    }

    private static void Lose(Skeleton s)
    {
        s.Aware = false;
        // (One of a path goes back to the nearest point of it, to walk on from there.)
        if (s.Path is { } path)
        {
            var at = new Vector2(s.Position.X, s.Position.Z);
            int nearest = 0;
            for (int i = 1; i < path.Points.Count; i++)
                if (Vector2.DistanceSquared(path.Points[i], at) < Vector2.DistanceSquared(path.Points[nearest], at)) nearest = i;
            (s.Along, s.Home) = (nearest, path.Points[nearest]);
        }
        Enter(s, State.Returning);
    }

    // It stands a while where it got to, turning its head now one way, now the other.
    private void Linger(Skeleton s)
    {
        s.Steps++;
        s.Linger = 1.5f + 3.5f * Hash(s.Id, 2000 + s.Steps);
        s.Turning = (Hash(s.Id, 3000 + s.Steps) - 0.5f) * 1.2f;
    }

    // Somewhere to walk to round where it rose, on dry ground (by day in the shade).
    private Vector2 WanderPoint(Skeleton s)
    {
        for (int k = 0; k < 6; k++)
        {
            s.Steps++;
            float a = Hash(s.Id, 4000 + s.Steps) * MathF.Tau, r = WanderRadius * MathF.Sqrt(Hash(s.Id, 5000 + s.Steps));
            var at = s.Home + new Vector2(MathF.Cos(a), MathF.Sin(a)) * r;
            if (terrain.Height(at.X, at.Y) > TerrainField.WaterLevel + 0.3f && (!_day || Shaded(at))) return at;
        }
        return s.Home;
    }

    private void Circle(Skeleton s, Vector2 player, float distance, float dt)
    {
        // Stable slots spread waiting opponents around the duel; they never start a blow.
        int slot = _all.IndexOf(s);
        var offset = new Vector2(s.Position.X, s.Position.Z) - player;
        float current = MathF.Atan2(offset.Y, offset.X);
        float desired = slot * 2.39996f + _clock * 0.22f;
        // Follow the ring, never a chord through the player to a far-side slot.
        float angle = current + Math.Clamp(MathF.IEEERemainder(desired - current, MathF.Tau), -0.4f, 0.4f);
        var target = player + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (4.3f + slot % 3 * 0.5f);
        Steer(s, target, (distance > 7f ? ChaseSpeed : WalkSpeed) * s.Pace, dt, avoid: player);
        Face(s, player, dt);
    }

    private static void Enter(Skeleton s, State state)
    {
        s.State = state;
        s.StateTime = 0f;
    }

    private void Recoil(Skeleton s, float dt)
    {
        if (s.RecoilLeft <= 0f) return;
        float before = s.RecoilLeft / RecoilSeconds;
        s.RecoilLeft = MathF.Max(0f, s.RecoilLeft - dt);
        float after = s.RecoilLeft / RecoilSeconds;
        var travel = s.RecoilDirection * (s.RecoilTravel * (before * before - after * after));
        int steps = Math.Max(1, (int)MathF.Ceiling(travel.Length() / 0.12f));
        for (int i = 0; i < steps; i++)
        {
            var p = s.Position + new Vector3(travel.X, 0f, travel.Y) / steps;
            if (terrain.Height(p.X, p.Z) < TerrainField.WaterLevel - 0.3f) break;
            trees.ResolveCollision(ref p, Body);
            var velocity = Vector3.Zero;
            Architecture?.ResolveCollision(ref p, ref velocity, Body, 1.35f, 0.55f);
            p.Y = ground.Height(p.X, p.Z, s.Position.Y + 0.6f);
            s.Position = p;
        }
    }

    // One that notices the player calls the others of its group near it.
    private void Alert(Skeleton seen)
    {
        foreach (var s in _all)
            if (s.Group == seen.Group && s.State is State.Idle or State.Returning or State.Marching
                && Vector2.Distance(new(s.Position.X, s.Position.Z), new(seen.Position.X, seen.Position.Z)) < SightRange)
            {
                s.Aware = true; s.Linger = 0f;
                Enter(s, State.Chasing);
            }
        seen.Aware = true; seen.Linger = 0f;
        if (seen.State != State.Chasing) Enter(seen, State.Chasing);
    }

    private static void Face(Skeleton s, Vector2 target, float dt)
    {
        var d = target - new Vector2(s.Position.X, s.Position.Z);
        if (d.LengthSquared() < 1e-4f) return;
        s.Heading += MathF.IEEERemainder(MathF.Atan2(d.Y, d.X) - s.Heading, MathF.Tau) * (1f - MathF.Exp(-10f * dt));
    }

    // A step toward `target` (stopping `keepAway` short of it), round the trees and walls, never
    // into the water, kept apart from the others; its feet on the ground. By day, in the shade, it
    // never steps out into the sun: it stands at the edge facing its way (it used to step out, flee
    // back in and turn again, trembling there).
    private void Steer(Skeleton s, Vector2 target, float speed, float dt, float keepAway = 0f, Vector2? avoid = null)
    {
        var at = new Vector2(s.Position.X, s.Position.Z);
        var d = target - at;
        float distance = d.Length();
        s.DetourLeft = MathF.Max(0f, s.DetourLeft - dt);
        if (distance <= keepAway + 0.05f) return;
        Face(s, target, dt);
        float step = MathF.Min(speed * dt, distance - keepAway);
        var way = d / distance;
        var p = Moved(s, at, way, step, out bool edge);
        if (!edge && Vector2.Dot(new Vector2(p.X, p.Z) - at, way) < 0.4f * step)
        {
            // Blocked: round it by the side it keeps, else a new one; wider until it gets on.
            if (s.DetourLeft <= 0f) s.DetourSide = Hash(s.Id, 9000 + (int)(_clock * 10f)) < 0.5f ? 1f : -1f;
            s.DetourLeft = DetourHold;
            foreach (float side in new[] { s.DetourSide, -s.DetourSide })
            {
                bool got = false;
                for (float turn = 0.5f; turn < 2.3f && !got; turn += 0.5f)
                {
                    float c = MathF.Cos(turn * side), n = MathF.Sin(turn * side);
                    var round = Moved(s, at, new Vector2(way.X * c - way.Y * n, way.X * n + way.Y * c), step, out bool sun);
                    if (!sun && Vector2.Distance(new(round.X, round.Z), at) >= 0.5f * step) (p, got) = (round, true);
                }
                if (got) { s.DetourSide = side; break; }
            }
        }
        foreach (var other in _all)
        {
            if (other == s || !other.Alive) continue;
            var apart = new Vector2(p.X - other.Position.X, p.Z - other.Position.Z);
            float gap = apart.Length();
            // (Walking together, closer: abreast by a trunk, 1.6 m between them wedged one against it.)
            float least = s.State == State.Marching && other.State == State.Marching && other.Group == s.Group ? PackApart : Apart;
            if (gap < least && gap > 1e-4f)
            {
                var pushed = new Vector2(other.Position.X, other.Position.Z) + apart / gap * least;
                (p.X, p.Z) = (pushed.X, pushed.Y);
            }
        }
        if (avoid is { } center && Vector2.DistanceSquared(new(p.X, p.Z), center) < 3.1f * 3.1f
            && Vector2.DistanceSquared(new(p.X, p.Z), center) < Vector2.DistanceSquared(at, center)) return;
        s.Speed = Vector2.Distance(new(p.X, p.Z), at) / MathF.Max(dt, 1e-4f);
        p.Y = ground.Height(p.X, p.Z, s.Position.Y + 0.6f);
        s.Position = p;
    }

    // Where a step `way` would take it, out of the trunks and walls; where it is if that is water, or
    // (`edge`) the sun by day for one in the shade.
    private Vector3 Moved(Skeleton s, Vector2 at, Vector2 way, float step, out bool edge)
    {
        var next = at + way * step;
        var p = new Vector3(next.X, s.Position.Y, next.Y);
        edge = false;
        if (terrain.Height(next.X, next.Y) < TerrainField.WaterLevel - 0.3f) return s.Position; // (they do not swim)
        trees.ResolveCollision(ref p, Body);
        var velocity = Vector3.Zero;
        Architecture?.ResolveCollision(ref p, ref velocity, Body, 1.35f, 0.55f);
        if (_day && s.InDark && !Shaded(new(p.X, p.Z))) { edge = true; return s.Position; }
        return p;
    }

    /// <summary>
    /// One sword impact: the nearest living skeleton in the forward arc takes one hit and recoils.
    /// No guards, random evasion, bonuses or timing-dependent immunity.
    /// </summary>
    public bool Strike(Vector3 from, float facing, float reach, float damage = 1f, float power = 0f)
    {
        var ahead = new Vector2(MathF.Cos(facing), MathF.Sin(facing));
        Skeleton? struck = null;
        float best = reach;
        foreach (var s in _all)
        {
            if (!s.Alive || s.State is State.Vanishing or State.Rising or State.Dodging or State.Burnt || MathF.Abs(s.Position.Y - from.Y) > 1.7f) continue;
            var d = new Vector2(s.Position.X - from.X, s.Position.Z - from.Z);
            float distance = d.Length();
            if (distance > best || distance > 1e-4f && Vector2.Dot(d / distance, ahead) < 0.35f) continue;
            (struck, best) = (s, distance);
        }
        if (struck is null) return false;
        return Wound(struck, from, ahead, damage, power);
    }

    /// <summary>
    /// An arrow's step from <paramref name="a"/> to <paramref name="b"/>: the first skeleton whose
    /// body (<see cref="ArrowBody"/> round, up to its height) the line passes through takes the shot,
    /// as a blow of the sword from where the arrow came (its guard too). The one struck, or none.
    /// </summary>
    public Skeleton? Shot(Vector3 a, Vector3 b, float damage, float power)
    {
        Skeleton? struck = null;
        float first = float.MaxValue;
        var flat = new Vector2(b.X - a.X, b.Z - a.Z);
        float length2 = flat.LengthSquared();
        foreach (var s in _all)
        {
            if (!Shootable(s)) continue;
            var to = new Vector2(s.Position.X - a.X, s.Position.Z - a.Z);
            float t = length2 > 1e-8f ? Math.Clamp(Vector2.Dot(to, flat) / length2, 0f, 1f) : 0f;
            if (Vector2.DistanceSquared(flat * t, to) > ArrowBody * ArrowBody) continue;
            float y = float.Lerp(a.Y, b.Y, t) - (s.Position.Y + s.Lift);
            if (y < 0f || y > ArrowHeight || t >= first) continue;
            (struck, first) = (s, t);
        }
        if (struck is null) return null;
        var along = flat.LengthSquared() > 1e-8f ? Vector2.Normalize(flat) : new Vector2(1f, 0f);
        // (Wounded as by a blow from a little behind where the arrow met it.)
        var from = new Vector3(struck.Position.X - along.X * 1.5f, struck.Position.Y, struck.Position.Z - along.Y * 1.5f);
        Wound(struck, from, along, damage, power);
        return struck;
    }

    private const float ArrowBody = 0.42f, ArrowHeight = 1.75f; // (metres: a skeleton's body, for arrows)
    private static bool Shootable(Skeleton s) => s.Alive && s.State is not (State.Vanishing or State.Rising or State.Dodging or State.KnockedDown or State.Burnt);

    /// <summary>Where the arrows' aid draws them (<see cref="Arrows"/>): the chest of each skeleton an arrow can strike.</summary>
    public void ArrowMarks(List<Vector3> into)
    {
        foreach (var s in _all)
            if (Shootable(s)) into.Add(s.Position + new Vector3(0f, s.Lift + 0.55f * ArrowHeight, 0f));
    }

    // What a blow does to the one it struck, from `from` (the striker), `ahead` its way.
    private bool Wound(Skeleton struck, Vector3 from, Vector2 ahead, float damage, float power)
    {
        LastStruck = struck;
        // On guard and struck from in front: half the harm, thrown back a little, still on guard
        // (a heavy blow breaks the guard: thrown back as ever, but not down).
        var toPlayer = new Vector2(from.X - struck.Position.X, from.Z - struck.Position.Z);
        LastBlocked = struck.State == State.Guarding && (toPlayer.LengthSquared() < 1e-6f
            || Vector2.Dot(Vector2.Normalize(toPlayer), new Vector2(MathF.Cos(struck.Heading), MathF.Sin(struck.Heading))) > MathF.Cos(GuardCone));
        if (LastBlocked)
        {
            struck.Health -= damage * BlockedShare;
            struck.Blocks++;
            struck.SinceHit = struck.Lonely = 0f;
            var pushed = -toPlayer;
            struck.RecoilDirection = pushed.LengthSquared() > 1e-6f ? Vector2.Normalize(pushed) : ahead;
            bool breaks = power >= SwordSwing.HeavyAt;
            (struck.RecoilLeft, struck.RecoilTravel, struck.RecoilLift) = (RecoilSeconds, breaks ? RecoilDistance * 0.6f : ParryPush, 0f);
            if (struck.Health <= 0f) { struck.FallFrom = 0f; Enter(struck, State.Dying); }
            else if (breaks) Enter(struck, State.Staggered);
            struck.ContactRest = HitPause;
            return true;
        }
        struck.Health -= damage;
        struck.Hits++;
        struck.SinceHit = struck.Lonely = 0f;
        power = Math.Clamp(power, 0f, 1f);
        bool heavy = power >= SwordSwing.HeavyAt;
        float fallFrom = struck.State is State.KnockedDown or State.GettingUp ? struck.FallPose : 0f;
        var back = new Vector2(struck.Position.X - from.X, struck.Position.Z - from.Z);
        var away = back.LengthSquared() > 1e-4f ? Vector2.Normalize(back) : ahead;
        // Small alternating sideways recoils, with charged blows thrown straight back.
        float aside = heavy ? 0f : struck.Hits % 2 == 0 ? 0.12f : -0.12f;
        struck.RecoilDirection = Vector2.Normalize(away + new Vector2(-away.Y, away.X) * aside);
        struck.RecoilLeft = RecoilSeconds;
        struck.RecoilTravel = float.Lerp(0.6f, RecoilDistance, power);
        struck.RecoilLift = heavy ? RecoilHeight : 0f;
        // (Struck unaware, it knows now, and so does its group.)
        if (!struck.Aware && struck.Health > 0f && struck.State is State.Idle or State.Returning or State.Marching) Alert(struck);
        // (On fire it heeds nothing: thrown back, it runs on round.)
        if (struck.State != State.Burning) struck.Aware = true;
        if (struck.Health <= 0f) { struck.FallFrom = fallFrom; Enter(struck, State.Dying); }
        else if (struck.State == State.Burning) { }
        else if (heavy)
        {
            struck.FallFrom = fallFrom;
            Enter(struck, State.KnockedDown);
            // (Knocked down, it lets another come on, if one waits near.)
            GiveWay(struck, new(from.X, from.Z));
        }
        else if (struck.State is not (State.KnockedDown or State.GettingUp)) Enter(struck, State.Staggered);
        struck.ContactRest = HitPause;
        return true;
    }

    /// <summary>The one the last <see cref="Strike"/> that landed struck (where its sparks fly from), and whether its guard took it.</summary>
    public Skeleton? LastStruck { get; private set; }
    public bool LastBlocked { get; private set; }

    /// <summary>One-shot direction assistance, queried only when the player releases a stroke.</summary>
    public Skeleton? AssistTarget(Vector3 at) => Nearest(at, AssistRange);

    /// <summary>The nearest skeleton that can be struck within <paramref name="reach"/> of <paramref name="at"/> (the sword turns to it), or none.</summary>
    public Skeleton? Nearest(Vector3 at, float reach)
    {
        Skeleton? nearest = null;
        float best = reach * reach;
        foreach (var s in _all)
        {
            if (!s.Alive || s.State is State.Vanishing or State.Rising or State.Burnt || MathF.Abs(s.Position.Y - at.Y) > 1.7f) continue;
            float d = Vector2.DistanceSquared(new(s.Position.X, s.Position.Z), new(at.X, at.Z));
            if (d < best) (nearest, best) = (s, d);
        }
        return nearest;
    }

    /// <summary>Keeps the player (a body of <paramref name="radius"/>) out of the skeletons.</summary>
    public void ResolveCollision(ref Vector3 position, float radius)
    {
        foreach (var s in _all)
        {
            if (!s.Alive || MathF.Abs(position.Y - s.Position.Y) > 1.7f) continue;
            var apart = new Vector2(position.X - s.Position.X, position.Z - s.Position.Z);
            float gap = apart.Length(), least = radius + Body;
            if (gap >= least || gap < 1e-4f) continue;
            var pushed = new Vector2(s.Position.X, s.Position.Z) + apart / gap * least;
            (position.X, position.Z) = (pushed.X, pushed.Y);
        }
    }

    /// <summary>One skeleton of <paramref name="kind"/> rises at <paramref name="at"/>, its wood round <paramref name="home"/> (debug and checks).</summary>
    public Skeleton Summon(Kind kind, Vector3 at, Vector2 home)
    {
        var s = new Skeleton { Kind = kind, Home = home, Position = at, Group = ++_groups, Id = ++_serial, Wander = home };
        s.Pace = float.Lerp(PaceLeast, PaceMost, Hash(s.Group, 800));
        _all.Add(s);
        return s;
    }

    /// <summary>All of them gone at once (a new game, the player waking up far away).</summary>
    public void Clear() { _all.Clear(); _attacker = _flanker = null; _touchRest = _guardTime = 0f; LastStruck = LastParried = null; }

    // A pack comes onto an old path somewhere round the player, MarchNear to MarchFar away, out of
    // sight (CanRise: dry, by no light, unseen, at night), already walking it one way or the other:
    // alone (PackShares), in twos side by side, or three or four in rows of two; of assorted kinds,
    // one pace for the pack, unaware; away from the other packs. Whether one came.
    private bool Rise(Vector2 player, bool night)
    {
        if (Paths is null) return false;
        Paths.TrailsNear(player, MarchFar, _paths);
        if (_paths.Count == 0) return false;
        int group = ++_groups;
        // Of the places it may come, the one most ahead of where the player goes (or looks, standing):
        // those that came anywhere round were mostly left behind by a player on the run, never met.
        var way = _motion.Length() > 0.5f ? Vector2.Normalize(_motion)
            : float.IsNaN(ViewFacing) ? Vector2.Zero : new Vector2(MathF.Cos(ViewFacing), MathF.Sin(ViewFacing));
        Trail? best = null;
        float bestAlong = 0f, bestAhead = float.MinValue;
        for (int k = 0; k < PlaceTries; k++)
        {
            var path = _paths[(int)(Hash(group, k) * _paths.Count) % _paths.Count];
            int last = path.Points.Count - 1;
            if (last < 4) continue;
            float along = Hash(group, k + 500) * last;
            var home = PointOn(path, along);
            float r = Vector2.Distance(home, player);
            if (r < MarchNear || r > MarchFar || !CanRise(home, player, night)) continue;
            if (_all.Any(o => o.Alive && Vector2.Distance(new(o.Position.X, o.Position.Z), home) < GroupsApart)) continue;
            float ahead = Vector2.Dot((home - player) / r, way);
            if (ahead > bestAhead) (best, bestAlong, bestAhead) = (path, along, ahead);
        }
        if (best is null) return false;
        float roll = Hash(group, 200);
        int many = roll < PackShares[0] ? 1 : roll < PackShares[1] ? 2 : roll < PackShares[2] ? 3 : 4;
        // (Mostly on the way toward the player: going somewhere, and that way lies the meeting.)
        int toward = Vector2.Distance(PointOn(best, bestAlong + 1f), player) < Vector2.Distance(PointOn(best, bestAlong - 1f), player) ? 1 : -1;
        int dir = Hash(group, 210) < TowardShare ? toward : -toward;
        return Place(best, bestAlong, Math.Min(many, MostAlive - _all.Count(o => o.Alive)), dir, group, player, night) > 0;
    }

    private const int PlaceTries = 40;
    private const float TowardShare = 0.7f;

    /// <summary>A pack of <paramref name="many"/> walking the path nearest <paramref name="near"/>, its head there, toward <paramref name="toward"/> (a test view: ALONE_SKELETONS=2). Whether there was a path.</summary>
    public bool OnPath(Vector2 near, Vector2 toward, int many)
    {
        if (Paths is null) return false;
        Paths.TrailsNear(near, 40f, _paths);
        Trail? best = null;
        float along = 0f, closest = float.MaxValue;
        foreach (var t in _paths)
            for (int i = 0; i < t.Points.Count; i++)
                if (Vector2.Distance(t.Points[i], near) < closest) (best, along, closest) = (t, i, Vector2.Distance(t.Points[i], near));
        if (best is null) return false;
        int dir = Vector2.Distance(PointOn(best, along + 1f), toward) < Vector2.Distance(PointOn(best, along - 1f), toward) ? 1 : -1;
        return Place(best, along, many, dir, ++_groups, toward, true, check: false) > 0;
    }

    // A pack's members on a path, its head at `along` going `dir`: rows of two from the head back,
    // the odd last one in the middle of the path; each where it may come (unless not `check`ed). How many.
    private int Place(Trail path, float along, int many, int dir, int group, Vector2 player, bool night, bool check = true)
    {
        int risen = 0;
        var home = PointOn(path, along);
        float pace = float.Lerp(PaceLeast, PaceMost, Hash(group, 220));
        for (int i = 0; i < many; i++)
        {
            float slot = i / 2 * RowGap / Trail.Step, mine = along - dir * slot;
            float aside = many == 1 || i % 2 == 0 && i == many - 1 ? 0f : i % 2 == 0 ? -Abreast : Abreast;
            var at = PointOn(path, mine) + Across(path, mine) * aside;
            if (check && i > 0 && !CanRise(at, player, night)) continue;
            var p = new Vector3(at.X, terrain.Height(at.X, at.Y), at.Y);
            trees.ResolveCollision(ref p, Body);
            p.Y = ground.Height(p.X, p.Z, terrain.Height(p.X, p.Z) + 2f);
            var way = PointOn(path, mine + dir) - PointOn(path, mine);
            // (Assorted: the kinds in turn from one picked at random, so a pack has two of one kind only when four.)
            var kind = (Kind)(((int)(Hash(group, 400) * 4f) + i) % 4);
            _all.Add(new Skeleton
            {
                Kind = kind, Home = home, Position = p, Heading = MathF.Atan2(way.Y, way.X), Group = group,
                Id = ++_serial, Wander = at, Aware = false, Pace = float.Lerp(PaceLeast, PaceMost, Hash(group, 510 + i)),
                State = State.Marching, Path = path, Along = mine, Slot = slot, Aside = aside, Dir = dir, MarchPace = pace,
            });
            risen++;
        }
        return risen;
    }

    // How often a pack is of one, of up to two, of up to three (the rest four).
    private static readonly float[] PackShares = [0.4f, 0.75f, 0.92f];
    private readonly List<Trail> _paths = new();
    private readonly List<Trail> _ways = new();
    private int _turns;

    // A point of a path, between its points (`along` counts them; past the ends, the end).
    private static Vector2 PointOn(Trail path, float along)
    {
        var points = path.Points;
        along = Math.Clamp(along, 0f, points.Count - 1);
        int i = Math.Min((int)along, points.Count - 2);
        return Vector2.Lerp(points[i], points[i + 1], along - i);
    }

    // Across a path there (to the left of its way toward the last point).
    private static Vector2 Across(Trail path, float along)
    {
        var points = path.Points;
        int i = Math.Clamp((int)along, 0, points.Count - 2);
        var d = points[i + 1] - points[i];
        d = d.LengthSquared() > 1e-6f ? Vector2.Normalize(d) : Vector2.UnitX;
        return new Vector2(-d.Y, d.X);
    }

    // Along its path at the pack's pace, each in its place in the rows: behind its place it hurries
    // a little, ahead of it it slows.
    private void March(Skeleton s, float dt)
    {
        var path = s.Path!;
        float head = 0f;
        int n = 0;
        foreach (var o in _all)
            if (o.Group == s.Group && o.State == State.Marching && o.Path == path && o.Dir == s.Dir) { head += o.Along + o.Dir * o.Slot; n++; }
        float behind = (head / n - s.Dir * s.Slot - s.Along) * s.Dir * Trail.Step;
        float speed = MarchSpeed * s.MarchPace * Math.Clamp(1f + 0.35f * behind, 0.4f, 1.6f);
        float ahead = s.Along + s.Dir * MarchAhead;
        var was = new Vector2(s.Position.X, s.Position.Z);
        // (Held up, it closes in to the middle of the path, in file, until it is past.)
        float aside = s.Aside * (1f - Math.Clamp(s.Held / HeldInFile, 0f, 1f));
        Steer(s, PointOn(path, ahead) + Across(path, ahead) * aside, speed, dt);
        float moved = Vector2.Distance(new(s.Position.X, s.Position.Z), was);
        s.Held = moved < 0.3f * speed * dt ? s.Held + dt : MathF.Max(0f, s.Held - 0.5f * dt);
        s.Along += s.Dir * moved / Trail.Step;
    }

    // At its path's end a pack goes on along another path that ends there (one of them, by chance),
    // or, with none, turns back (the rows reversed: the last now lead).
    private void TurnAtEnds()
    {
        foreach (var s in _all)
        {
            if (s.State != State.Marching || s.Path is not { } path) continue;
            int last = path.Points.Count - 1;
            float head = s.Along + s.Dir * s.Slot;
            var end = path.Points[s.Dir > 0 ? last : 0];
            // (At the end by its count along the path, or there in fact: the count, kept from the way it
            // went, can fall short, and one standing on the last point waited for it for ever.)
            if ((s.Dir > 0 ? head < last - 1f : head > 1f) && Vector2.Distance(new(s.Position.X, s.Position.Z), end) > 2.5f) continue;
            _ways.Clear();
            if (Paths is { } paths)
            {
                paths.TrailsNear(end, 10f, _ways);
                _ways.RemoveAll(t => t == path || Vector2.Distance(t.Points[0], end) > 10f && Vector2.Distance(t.Points[^1], end) > 10f);
            }
            var next = _ways.Count > 0 ? _ways[(int)(Hash(s.Group, 700 + ++_turns) * _ways.Count) % _ways.Count] : null;
            bool fromStart = next is not null && Vector2.Distance(next.Points[0], end) <= Vector2.Distance(next.Points[^1], end);
            int dir = s.Dir;
            float most = _all.Where(o => o.Group == s.Group && o.State == State.Marching && o.Path == path && o.Dir == dir).Max(o => o.Slot);
            foreach (var o in _all)
            {
                if (o.Group != s.Group || o.State != State.Marching || o.Path != path || o.Dir != dir) continue;
                if (next is null) { o.Dir = -dir; o.Slot = most - o.Slot; continue; }
                // (As far behind the new path's start as it was behind the old one's end: it walks there first.)
                float back = ((dir > 0 ? last : 0) - o.Along) * dir;
                (o.Path, o.Dir) = (next, fromStart ? 1 : -1);
                o.Along = (fromStart ? 0f : next.Points.Count - 1) - o.Dir * back;
            }
        }
    }

    // The project's own hash (seeded: what rises where comes from the world's seed and the count of groups).
    private float Hash(int a, int b)
    {
        unchecked
        {
            uint h = (uint)(a * 374761393 + b * 668265263 + seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
        }
    }
}
