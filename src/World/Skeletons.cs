using System.Numerics;
using Alone.Rendering;

namespace Alone.World;

/// <summary>
/// The skeletons of the night (16 October 2026, the user's rules): at night, each time the player
/// comes near a wood, a group of two or three, of assorted kinds, rises on its edge and walks round
/// it. One that sees the player (within <see cref="SightRange"/>) follows and strikes until one of
/// the two dies (five of its blows take all the health: <see cref="BlowDamage"/>; ten of the
/// sword's ordinary hits fell it: <see cref="Health"/>). One global turn grants an attacker;
/// the others circle outside. Telegraph, committed lunge and recovery create defensive openings.
/// Each moves at its own pace and keeps apart. Left behind
/// by more than <see cref="LoseRange"/> it loses the player and walks back to its wood. For now
/// only the sun makes them retreat: at dawn they run to the middle of their wood and sink into
/// the ground there. Pure: the game draws them (SkinnedAnimalRenderer, a model of the KayKit
/// Skeletons pack each).
/// </summary>
public sealed class Skeletons(TerrainField terrain, Ground ground, TreeField trees, int seed)
{
    public enum Kind { Minion, Warrior, Rogue, Mage }
    public enum State { Rising, Idle, Chasing, Resting, Returning, Staggered, Fleeing, Vanishing, Dying, Gone }

    public const float Health = 10f;                     // (blows of the sword)
    public const float BlowDamage = Vitals.Max / 5f;     // (five blows take all the player's health)
    public const float SightRange = 20f, LoseRange = 50f;
    private const float ChaseSpeed = 4.5f, WalkSpeed = 1.4f, FleeSpeed = 5f; // (metres a second: the player runs at 5.5 with a tool, 7.5 empty-handed)
    private const float Reach = 1.8f;
    public const float Windup = 0.62f, HeavyWindup = 0.9f, Swing = 0.2f, Recovery = 0.48f;
    // Retreat between turns; deterministic defensive openings replace random impact-time dodges.
    private const float RestLeast = 1.1f, RestMost = 1.7f, RestAway = 4.3f;
    private const float Apart = 1.6f;                    // (metres they keep between them: they used to crowd)
    private const float PaceLeast = 0.8f, PaceMost = 1.2f; // (each its own pace, against the speeds above)
    private const float RiseSeconds = 1.6f, StaggerSeconds = 0.45f, DeathSeconds = 4.5f, SinkSeconds = 1.3f;
    private const float Body = 0.35f;                    // (its radius, against trees, walls and the others)
    private const float WoodRadius = 14f;                // (metres: what counts as a wood round a place)
    private const int WoodTrees = 5;                     // (trees with a trunk in it, at least: the world's trees are big and far apart, 8 at most near the start)
    private const float WoodNear = 25f, WoodFar = 70f;   // (a wood that comes within WoodFar of the player, and not nearer than WoodNear, has its group rise)
    private const float FirstWait = 8f, LookEvery = 2f;  // (seconds after nightfall before the first; how often the woods round are looked at)
    private const float WoodAgain = 60f;                 // (seconds after its group is gone before a wood has another)
    private const int MostAlive = 9;                     // (at most, all groups together)

    /// <summary>One skeleton: what it does, where it is, its wood; and counts of what happened to it, for whoever draws it.</summary>
    public sealed class Skeleton
    {
        public required Kind Kind;
        public required Vector2 Home;
        /// <summary>How far from <see cref="Home"/> its wood's edge is, where it walks at night (metres).</summary>
        public float Edge = 6f;
        public Vector3 Position;
        public float Heading;
        public State State = State.Rising;
        public float Health = Skeletons.Health;
        public float Speed;          // (how fast it moved this step: the legs follow it)
        public float Sink;           // (how far into the ground it has gone: 0 to 1)
        public float StateTime;
        public int Blows, Hits, Dodges; // (how many it has struck, taken and dodged: each a gesture to play)
        public bool Heavy { get; internal set; }
        public float AttackTime => BlowTime;
        public float Preparation => Heavy ? HeavyWindup : Windup;
        public bool Preparing => BlowTime >= 0f && BlowTime < Preparation;
        public bool Recovering => BlowTime >= Preparation + Swing;
        public float Exposed { get; internal set; }
        internal float AttackHeading, LastTurn = -100f, StaggerFor = StaggerSeconds;
        internal float BlowTime = -1f, Rest, RestFor, Pace = 1f;
        internal float Side = 1f;    // (which way it steps aside to rest)
        internal bool Landed;
        internal Vector2 Wander;
        internal float Patrol;       // (where along its wood's edge it walks to: an angle round the middle)
        internal int Way = 1;        // (and which way round)
        internal int Group;
        public bool Alive => State is not (State.Dying or State.Gone);
    }

    private readonly List<Skeleton> _all = new();
    private readonly List<TreeInstance> _scratch = new();
    private readonly List<(Vector2 Home, float Until)> _spent = new(); // (woods whose group is gone, until when they stay empty)
    private float _dark, _look, _clock;
    private int _groups;
    private Skeleton? _attacker;
    private float _turnGap;
    public Skeleton? ActiveFighter => _attacker;

    public IReadOnlyList<Skeleton> All => _all;
    /// <summary>A group rose: the middle of its wood, and how many (for a log).</summary>
    public Action<Vector2, int>? Risen { get; set; }
    /// <summary>Whether groups rise at night (off: only those summoned; for checks).</summary>
    public bool Rising { get; set; } = true;
    /// <summary>Temple walls/columns they cannot walk through, if any.</summary>
    public Structures? Architecture { get; set; }

    /// <summary>
    /// A step: groups rise at night, see, follow, strike, go back, flee the sun. Returns the damage
    /// they deal the player this step. <paramref name="playerHere"/>: whether the player can be seen
    /// and struck at all (not dead, not flying, the game under way).
    /// </summary>
    public float Update(Vector3 player, bool playerHere, bool night, float dt, Func<Skeleton, SwordDuel.Defense>? defend = null)
    {
        float damage = 0f;
        var to = new Vector2(player.X, player.Z);
        _clock += dt;
        _dark = night ? _dark + dt : 0f;
        _turnGap = MathF.Max(0f, _turnGap - dt);
        if (!night || !playerHere || _attacker is { } current && (!current.Alive
            || current.State is not (State.Chasing or State.Staggered)
            || Vector2.Distance(new(current.Position.X, current.Position.Z), to) > LoseRange)) ReleaseTurn();
        if (_attacker is null && night && playerHere && _turnGap <= 0f)
            _attacker = _all.Where(s => s.State == State.Chasing && Vector2.Distance(new(s.Position.X, s.Position.Z), to) < LoseRange)
                .OrderBy(s => s.LastTurn).ThenBy(s => Vector2.DistanceSquared(new(s.Position.X, s.Position.Z), to)).FirstOrDefault();
        // Each wood the player comes near rises its group (not before the trees round the player
        // are there: with half of them built, the wood found was another, or none).
        if (Rising && night && _dark >= FirstWait && (_look -= dt) <= 0f && trees.Ready)
        {
            _look = LookEvery;
            int before = _all.Count;
            if (_all.Count(k => k.Alive) < MostAlive && Rise(to)) Risen?.Invoke(_all[^1].Home, _all.Count - before);
        }
        foreach (var s in _all)
        {
            s.StateTime += dt;
            s.Speed = 0f;
            s.Exposed = MathF.Max(0f, s.Exposed - dt);
            var at = new Vector2(s.Position.X, s.Position.Z);
            float distance = Vector2.Distance(at, to);
            bool sees = playerHere && distance < SightRange;
            // The sun: back to the middle of the wood, running, to sink there.
            if (!night && s.State is State.Idle or State.Chasing or State.Resting or State.Returning or State.Staggered or State.Rising)
                Enter(s, State.Fleeing);
            switch (s.State)
            {
                case State.Rising:
                    if (s.StateTime >= RiseSeconds) Enter(s, sees ? State.Chasing : State.Idle);
                    break;
                case State.Idle:
                    // At night they walk round the edge of their wood, where the grass is lower and
                    // they can be seen from afar (the user's choice: in the middle of the wood, behind
                    // the meadow and the trunks, they could not be found).
                    if (sees) { Alert(s); break; }
                    if (s.StateTime > 12f || Vector2.Distance(at, s.Wander) < 0.8f)
                    {
                        s.StateTime = 0f;
                        s.Wander = EdgePoint(s, s.Patrol += s.Way * PatrolStep);
                    }
                    Steer(s, s.Wander, PatrolSpeed * s.Pace, dt);
                    break;
                case State.Returning:
                    // (Back to the nearest point of its wood's edge, and round it again from there.)
                    if (sees) { Alert(s); break; }
                    var away = at - s.Home;
                    s.Patrol = MathF.Atan2(away.Y, away.X);
                    s.Wander = EdgePoint(s, s.Patrol);
                    if (Vector2.Distance(at, s.Wander) < 1.5f) Enter(s, State.Idle);
                    else Steer(s, s.Wander, WalkSpeed * s.Pace, dt);
                    break;
                case State.Chasing:
                    if (!playerHere || distance > LoseRange) { Enter(s, State.Returning); break; }
                    if (s != _attacker) { Circle(s, to, distance, dt); break; }
                    if (s.BlowTime >= 0f)
                    {
                        // Tracking stops before the committed lunge: a sidestep can beat its arc.
                        if (s.BlowTime < s.Preparation - 0.22f)
                        {
                            Face(s, to, dt); s.AttackHeading = s.Heading;
                        }
                        else s.Heading = s.AttackHeading;
                        float previous = s.BlowTime;
                        s.BlowTime += dt;
                        if (s.BlowTime >= s.Preparation && previous < s.Preparation + Swing)
                        {
                            var way = new Vector2(MathF.Cos(s.AttackHeading), MathF.Sin(s.AttackHeading));
                            float lunge = MathF.Max(0f, MathF.Min(s.BlowTime, s.Preparation + Swing) - MathF.Max(previous, s.Preparation));
                            float advance = Math.Clamp(Vector2.Dot(to - at, way) - 0.85f, 0f, 2f);
                            Steer(s, at + way * advance, 3.5f, lunge);
                            s.Heading = s.AttackHeading;
                        }
                        if (!s.Landed && s.BlowTime >= s.Preparation + Swing * 0.5f)
                        {
                            s.Landed = true;
                            var offset = to - new Vector2(s.Position.X, s.Position.Z);
                            float gap = offset.Length();
                            var way = new Vector2(MathF.Cos(s.AttackHeading), MathF.Sin(s.AttackHeading));
                            if (gap < Reach + 0.35f && MathF.Abs(player.Y - s.Position.Y) < 1.7f
                                && (gap < 1e-4f || Vector2.Dot(offset / gap, way) > 0.5f))
                            {
                                var defense = defend?.Invoke(s) ?? SwordDuel.Defense.Hit;
                                if (defense is SwordDuel.Defense.Hit or SwordDuel.Defense.GuardBroken) damage += BlowDamage;
                                if (defense == SwordDuel.Defense.Parried)
                                {
                                    s.Exposed = 1.3f; s.StaggerFor = 1.1f; s.Dodges++;
                                    Enter(s, State.Staggered); ReleaseTurn(); break;
                                }
                                if (defense == SwordDuel.Defense.Blocked) s.Rest = 0.15f;
                            }
                        }
                        if (s.BlowTime < s.Preparation + Swing + Recovery) break;
                        Enter(s, State.Resting);
                        s.RestFor = float.Lerp(RestLeast, RestMost, Hash(s.Group * 31 + s.Blows, 600));
                        s.Side = s.Group % 2 == 0 ? -1f : 1f;
                        s.LastTurn = _clock;
                        ReleaseTurn();
                    }
                    else if (distance <= Reach && (s.Rest -= dt) <= 0f)
                    {
                        Face(s, to, dt);
                        s.Heavy = s.Blows % 3 == 2;
                        s.AttackHeading = s.Heading;
                        (s.BlowTime, s.Landed, s.Blows) = (0f, false, s.Blows + 1);
                    }
                    else if (distance > Reach * 0.8f) Steer(s, to, ChaseSpeed * s.Pace, dt, keepAway: Reach * 0.8f);
                    break;
                case State.Resting:
                {
                    if (!playerHere || distance > LoseRange) { Enter(s, State.Returning); break; }
                    // Back and to one side of the player, facing it, until it has rested.
                    var from = distance > 1e-3f ? (at - to) / distance : Vector2.UnitX;
                    float turn = 0.25f * s.Side;
                    var aside = new Vector2(from.X * MathF.Cos(turn) - from.Y * MathF.Sin(turn), from.X * MathF.Sin(turn) + from.Y * MathF.Cos(turn));
                    Steer(s, to + aside * RestAway, WalkSpeed * 1.3f * s.Pace, dt);
                    Face(s, to, dt);
                    if (s.StateTime >= s.RestFor && distance >= 3.1f) Enter(s, State.Chasing);
                    break;
                }
                case State.Staggered:
                    Face(s, to, dt);
                    if (s.StateTime >= s.StaggerFor) Enter(s, State.Chasing);
                    break;
                case State.Fleeing:
                    if (Vector2.Distance(at, s.Home) < 1.5f) Enter(s, State.Vanishing);
                    else Steer(s, s.Home, FleeSpeed * s.Pace, dt);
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
        // A wood whose group is all gone stays empty a while.
        foreach (var gone in _all.Where(k => k.State == State.Gone).Select(k => k.Group).Distinct().ToList())
            if (_all.All(k => k.Group != gone || k.State == State.Gone))
                _spent.Add((_all.First(k => k.Group == gone).Home, _clock + WoodAgain));
        _all.RemoveAll(s => s.State == State.Gone);
        _spent.RemoveAll(w => w.Until <= _clock);
        return damage;
    }

    private const float PatrolStep = 0.45f, PatrolSpeed = 1f; // (radians round the wood from one place on its edge to the next; metres a second)

    private void ReleaseTurn()
    {
        if (_attacker is null) return;
        _attacker.LastTurn = _clock; _attacker = null; _turnGap = 0.55f;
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

    // The place on the wood's edge `angle` round its middle; over water, the edge nearer in.
    private Vector2 EdgePoint(Skeleton s, float angle)
    {
        var way = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        for (float r = s.Edge; r > 1f; r -= 1.5f)
        {
            var at = s.Home + way * r;
            if (terrain.Height(at.X, at.Y) > TerrainField.WaterLevel + 0.3f) return at;
        }
        return s.Home;
    }

    private static void Enter(Skeleton s, State state)
    {
        s.State = state;
        s.StateTime = 0f;
        s.BlowTime = -1f;
    }

    // One that sees the player calls the others of its group near it.
    private void Alert(Skeleton seen)
    {
        foreach (var s in _all)
            if (s.Group == seen.Group && s.State is State.Idle or State.Returning
                && Vector2.Distance(new(s.Position.X, s.Position.Z), new(seen.Position.X, seen.Position.Z)) < SightRange)
                Enter(s, State.Chasing);
        if (seen.State != State.Chasing) Enter(seen, State.Chasing);
    }

    private static void Face(Skeleton s, Vector2 target, float dt)
    {
        var d = target - new Vector2(s.Position.X, s.Position.Z);
        if (d.LengthSquared() < 1e-4f) return;
        s.Heading += MathF.IEEERemainder(MathF.Atan2(d.Y, d.X) - s.Heading, MathF.Tau) * (1f - MathF.Exp(-10f * dt));
    }

    // A step toward `target` (stopping `keepAway` short of it), round the trees and walls, never
    // into the water, kept apart from the others; its feet on the ground.
    private void Steer(Skeleton s, Vector2 target, float speed, float dt, float keepAway = 0f, Vector2? avoid = null)
    {
        var at = new Vector2(s.Position.X, s.Position.Z);
        var d = target - at;
        float distance = d.Length();
        if (distance <= keepAway + 0.05f) return;
        Face(s, target, dt);
        var next = at + d / distance * MathF.Min(speed * dt, distance - keepAway);
        if (terrain.Height(next.X, next.Y) < TerrainField.WaterLevel - 0.3f) return; // (they do not swim)
        var p = new Vector3(next.X, s.Position.Y, next.Y);
        trees.ResolveCollision(ref p, Body);
        var velocity = Vector3.Zero;
        Architecture?.ResolveCollision(ref p, ref velocity, Body, 1.35f, 0.55f);
        foreach (var other in _all)
        {
            if (other == s || !other.Alive) continue;
            var apart = new Vector2(p.X - other.Position.X, p.Z - other.Position.Z);
            float gap = apart.Length();
            if (gap < Apart && gap > 1e-4f)
            {
                var pushed = new Vector2(other.Position.X, other.Position.Z) + apart / gap * Apart;
                (p.X, p.Z) = (pushed.X, pushed.Y);
            }
        }
        if (avoid is { } center && Vector2.DistanceSquared(new(p.X, p.Z), center) < 3.1f * 3.1f
            && Vector2.DistanceSquared(new(p.X, p.Z), center) < Vector2.DistanceSquared(at, center)) return;
        s.Speed = Vector2.Distance(new(p.X, p.Z), at) / MathF.Max(dt, 1e-4f);
        p.Y = ground.Height(p.X, p.Z, s.Position.Y + 0.6f);
        s.Position = p;
    }

    /// <summary>
    /// A blow of the sword lands, from <paramref name="from"/> the way <paramref name="facing"/>
    /// says (a yaw): the nearest skeleton within <paramref name="reach"/> before it is struck (a tenth
    /// of its life for an ordinary hit). Ready frontal guard consumes the impact; openings permit
    /// stagger and counters. Returns whether a skeleton consumed the blow, including its guard.
    /// </summary>
    public bool Strike(Vector3 from, float facing, float reach, float damage = 1f)
    {
        var ahead = new Vector2(MathF.Cos(facing), MathF.Sin(facing));
        Skeleton? struck = null;
        float best = reach;
        foreach (var s in _all)
        {
            if (!s.Alive || s.State is State.Vanishing or State.Rising || MathF.Abs(s.Position.Y - from.Y) > 1.7f) continue;
            var d = new Vector2(s.Position.X - from.X, s.Position.Z - from.Z);
            float distance = d.Length();
            if (distance > best || distance > 1e-4f && Vector2.Dot(d / distance, ahead) < 0.35f) continue;
            (struck, best) = (s, distance);
        }
        if (struck is null) return false;
        // A ready opponent covers its front. Recovery, flanks and a parry create real openings,
        // replacing the old random chance to evade a sword that had already landed.
        var toward = new Vector2(from.X - struck.Position.X, from.Z - struck.Position.Z);
        bool frontal = toward.LengthSquared() < 1e-4f || Vector2.Dot(Vector2.Normalize(toward), new(MathF.Cos(struck.Heading), MathF.Sin(struck.Heading))) > 0.3f;
        if (struck.State == State.Chasing && struck.BlowTime < 0f && struck.Exposed <= 0f && frontal)
        {
            struck.Dodges++;
            return true; // consumed by the guard, never passed on to a tree behind it
        }
        bool counter = struck.Exposed > 0f;
        struck.Health -= damage * (counter ? 2f : 1f);
        struck.Exposed = 0f;
        struck.Hits++;
        if (struck.Health <= 0f) { Enter(struck, State.Dying); return true; }
        var back = new Vector2(struck.Position.X - from.X, struck.Position.Z - from.Z);
        if (back.LengthSquared() > 1e-4f)
        {
            back = Vector2.Normalize(back) * (counter ? 0.55f : 0.12f);
            var p = struck.Position + new Vector3(back.X, 0f, back.Y);
            trees.ResolveCollision(ref p, Body);
            var velocity = Vector3.Zero;
            Architecture?.ResolveCollision(ref p, ref velocity, Body, 1.35f, 0.55f);
            struck.Position = p with { Y = ground.Height(p.X, p.Z, struck.Position.Y + 0.6f) };
        }
        // Committed attacks cannot be stun-locked by holding the sword button.
        if (struck.State != State.Fleeing && (counter || struck.Recovering || struck.State == State.Resting))
        {
            struck.StaggerFor = counter ? 0.8f : 0.3f;
            Enter(struck, State.Staggered);
            if (struck == _attacker) ReleaseTurn();
        }
        return true;
    }

    /// <summary>The nearest skeleton that can be struck within <paramref name="reach"/> of <paramref name="at"/> (the sword turns to it), or none.</summary>
    public Skeleton? Nearest(Vector3 at, float reach)
    {
        Skeleton? nearest = null;
        float best = reach * reach;
        foreach (var s in _all)
        {
            if (!s.Alive || s.State is State.Vanishing or State.Rising || MathF.Abs(s.Position.Y - at.Y) > 1.7f) continue;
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
            if (!s.Alive) continue;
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
        var s = new Skeleton { Kind = kind, Home = home, Position = at, Group = ++_groups, Wander = home };
        s.Pace = float.Lerp(PaceLeast, PaceMost, Hash(s.Group, 800));
        _all.Add(s);
        return s;
    }

    /// <summary>All of them gone at once (a new game, the player waking up far away).</summary>
    public void Clear() { _all.Clear(); _attacker = null; _turnGap = 0f; }

    // A group rises on the edge of a wood the player has come near: the nearest place round the
    // player (WoodNear to WoodFar metres) with WoodTrees or more trees within WoodRadius, whose
    // middle (the mean of their trunks) has no group yet nor had one gone lately. Two or three, of
    // assorted kinds, each at its own pace. Whether one rose.
    private bool Rise(Vector2 player)
    {
        _groups++;
        Vector2? best = null;
        float nearest = float.MaxValue;
        for (int k = 0; k < 48; k++)
        {
            float a = (k + Hash(_groups, k)) * MathF.Tau / 48f, r = float.Lerp(WoodNear, WoodFar, Hash(_groups, k + 100));
            var at = player + new Vector2(MathF.Cos(a), MathF.Sin(a)) * r;
            _scratch.Clear();
            // (TreeField.Near measures in three dimensions: asked wide round the ground there, the trees are then taken by their distance over the ground.)
            trees.Near(new Vector3(at.X, terrain.Height(at.X, at.Y), at.Y), WoodRadius * 2f, _scratch);
            int count = 0;
            var sum = Vector2.Zero;
            foreach (var tree in _scratch)
            {
                if (TreeModels.TrunkRadius(tree.Variant) <= 0f) continue; // (flowers and reeds are not a wood)
                if (Vector2.Distance(new(tree.Position.X, tree.Position.Z), at) > WoodRadius) continue;
                count++;
                sum += new Vector2(tree.Position.X, tree.Position.Z);
            }
            if (count < WoodTrees) continue;
            var middle = sum / count;
            float away = Vector2.Distance(middle, player);
            if (away >= nearest || away < WoodNear * 0.6f) continue;
            if (_all.Any(k => k.Alive && Vector2.Distance(k.Home, middle) < WoodRadius * 1.5f)) continue;
            if (_spent.Any(w => Vector2.Distance(w.Home, middle) < WoodRadius * 1.5f)) continue;
            if (Trunks(middle) < WoodTrees) continue; // (round the middle itself, not only round the place tried)
            (nearest, best) = (away, middle);
        }
        // The wood's edge: a little past the mean distance of its trunks from its middle.
        float edge = 6f;
        if (best is { } wood)
        {
            _scratch.Clear();
            trees.Near(new Vector3(wood.X, terrain.Height(wood.X, wood.Y), wood.Y), WoodRadius * 2f, _scratch);
            var far = _scratch.Where(t => TreeModels.TrunkRadius(t.Variant) > 0f)
                .Select(t => Vector2.Distance(new(t.Position.X, t.Position.Z), wood)).Where(d => d <= WoodRadius).ToList();
            if (far.Count > 0) edge = Math.Clamp(far.Average() * 1.3f + 2f, 6f, 18f);
        }
        if (best is not { } home || terrain.Height(home.X, home.Y) < TerrainField.WaterLevel + 0.3f) return false;
        int many = Math.Min(2 + (Hash(_groups, 200) < 0.5f ? 1 : 0), MostAlive - _all.Count(k => k.Alive));
        // (They rise on the wood's edge, on the side toward the player, a little apart, and walk round it.)
        var toward = player - home;
        float side = MathF.Atan2(toward.Y, toward.X);
        for (int i = 0; i < many; i++)
        {
            float a = side + (i - (many - 1) / 2f) * MathF.Max(0.25f, Apart / edge);
            var probe = new Skeleton { Kind = Kind.Minion, Home = home, Edge = edge };
            var at = EdgePoint(probe, a);
            var p = new Vector3(at.X, 0f, at.Y);
            trees.ResolveCollision(ref p, Body);
            p.Y = ground.Height(p.X, p.Z, terrain.Height(p.X, p.Z) + 2f);
            // (Assorted: the kinds in turn from one picked at random, so a group never has two of one kind before all four.)
            var kind = (Kind)(((int)(Hash(_groups, 400) * 4f) + i) % 4);
            _all.Add(new Skeleton
            {
                Kind = kind, Home = home, Edge = edge, Position = p, Heading = a, Group = _groups, Patrol = a, Wander = at,
                Way = Hash(_groups, 500) < 0.5f ? 1 : -1, Pace = float.Lerp(PaceLeast, PaceMost, Hash(_groups, 510 + i)),
            });
        }
        return many > 0;
    }

    // How many trees with a trunk stand within WoodRadius of `middle`, over the ground.
    private int Trunks(Vector2 middle)
    {
        var near = new List<TreeInstance>();
        trees.Near(new Vector3(middle.X, terrain.Height(middle.X, middle.Y), middle.Y), WoodRadius * 2f, near);
        return near.Count(t => TreeModels.TrunkRadius(t.Variant) > 0f && Vector2.Distance(new(t.Position.X, t.Position.Z), middle) <= WoodRadius);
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
