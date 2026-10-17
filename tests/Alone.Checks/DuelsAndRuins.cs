using System.Numerics;
using Alone;
using Alone.Rendering;
using Alone.World;

static partial class Checks
{
    public static void AncientDestinations()
    {
        foreach (int seed in new[] { 1337, 42, 2026 })
        {
            var terrain = new TerrainField(seed);
            var spawn = WorldScene.FindSpawn(terrain);
            var world = new AncientWorld(terrain, spawn, seed);
            var copy = new AncientWorld(terrain, spawn, seed);
            terrain.Antiquities = world;
            Require(world.First is not null, $"seme {seed}: il sentiero iniziale non arriva a un tempio");
            Require(world.First!.Center == copy.First!.Center, "destinazione iniziale non deterministica");
            var sites = new List<AncientWorld.Site> { world.First };
            for (int z = -2; z <= 2; z++)
            for (int x = -2; x <= 2; x++)
            {
                var site = world.In(x, z);
                var same = copy.In(x, z);
                Require((site is null) == (same is null), "una regione dipende dall'ordine di visita");
                if (site is null) continue;
                Require(site.Center == same!.Center && site.Trail.Points.SequenceEqual(same.Trail.Points)
                    && site.Pieces.SequenceEqual(same.Pieces), "sentiero o tempio diversi con lo stesso seme");
                Require(site.Trail.Min.X > x * AncientWorld.CellSize && site.Trail.Max.X < (x + 1) * AncientWorld.CellSize
                    && site.Trail.Min.Y > z * AncientWorld.CellSize && site.Trail.Max.Y < (z + 1) * AncientWorld.CellSize, "sentiero tagliato dal confine di una regione");
                sites.Add(site);
            }
            Require(sites.Count >= 6, $"seme {seed}: solo {sites.Count} destinazioni nel mondo");
            foreach (var site in sites)
            {
                Require(site.Trail.Points.Count >= 55 && site.Trail.Points[^1] == site.Center, "il sentiero non raggiunge la radura");
                foreach (var p in site.Trail.Points)
                    Require(terrain.Height(p.X, p.Y) > TerrainField.WaterLevel + 0.7f, "sentiero in acqua");
                var paths = new MapPaths(world.FirstTrail, new MapGrid(1f), world);
                var midpoint = site.Trail.Points[site.Trail.Points.Count / 2];
                var erased = new MapEditor(new MapDocument { Seed = seed });
                Require(paths.NaturalWear(midpoint.X, midpoint.Y) > 0.9f, "il sentiero regionale non colora il terreno");
                erased.PaintPath(midpoint, new(5f, 0f, 1f), true, paths.NaturalWear);
                var erasedPaths = new MapPaths(world.FirstTrail, erased.Snapshot.Paths, world);
                Near(erasedPaths.Wear(midpoint.X, midpoint.Y), 0f, 0.001f, "la gomma ignora i sentieri regionali");
                Require(paths.ClearTree(site.Center.X + 22f, site.Center.Y) && world.Covers(site.Center.X, site.Center.Y), "alberi o erba dentro il tempio");
                Require(paths.Verge(site.Center.X + 17f, site.Center.Y) < 0.3f, "erba alta nella radura");
                Near(terrain.Height(site.Center.X, site.Center.Y), site.Ground.Level, 0.001f, "basamento su terreno non piano");
                Require(site.Pieces.Count >= 30 && site.Pieces.Any(p => p.Kind == PieceKind.Drum && p.Axis == 1)
                    && site.Pieces.Any(p => p.Kind == PieceKind.Drum && p.Axis != 1), "mancano colonne erette o spezzate");
                var architecture = new Structures(); architecture.Add(site.Pieces);
                var ground = new Ground(terrain, new Blocks(terrain), architecture);
                Near(ground.Height(site.Center.X, site.Center.Y, site.Ground.Level + 0.6f), site.Ground.Level + 0.5f, 0.001f, "non si cammina sul basamento");
                var column = site.Pieces.First(p => p.Kind == PieceKind.Drum && p.Axis == 1);
                var p3 = column.A + new Vector3(0.1f, 0f, 0f); var velocity = Vector3.Zero;
                architecture.ResolveCollision(ref p3, ref velocity, Player.BodyRadius, Player.Height, 0.55f);
                Require(Vector2.Distance(new(p3.X, p3.Z), new(column.A.X, column.A.Z)) > 0.5f, "si attraversa una colonna");
                Require(world.Near(site.Center, 10f).Contains(site), "il tempio non viene caricato quando ci si avvicina");
            }
            // Concurrent readers share completed immutable regions; editing does not change identity.
            var chosen = sites[^1];
            Parallel.For(0, 24, _ => Require(ReferenceEquals(world.In(chosen.X, chosen.Z), chosen), "regione ricreata da un worker"));
            var before = terrain.Capture();
            var editor = new MapEditor(new MapDocument { Seed = seed });
            editor.Sculpt(terrain, chosen.Center, new(5f, 0f, 5f), TerrainBrush.Raise, 1f, 0f);
            terrain.SetEdits(editor.Snapshot.Terrain);
            Require(terrain.Height(chosen.Center.X, chosen.Center.Y) > before.Height(chosen.Center.X, chosen.Center.Y) + 1f,
                "la spianatura procedurale annulla l'editing");
            Require(world.In(chosen.X, chosen.Z)!.Center == chosen.Center, "l'editing rigenera il tempio");
            var flatten = new MapEditor(new MapDocument { Seed = seed });
            terrain.SetEdits(flatten.Snapshot.Terrain);
            flatten.Sculpt(terrain, chosen.Center, new(8f, 0f, 20f), TerrainBrush.Flatten, 1f, chosen.Ground.Level + 2f);
            terrain.SetEdits(flatten.Snapshot.Terrain);
            Near(terrain.Height(chosen.Center.X, chosen.Center.Y), chosen.Ground.Level + 2f, 0.005f, "Spiana ignora la quota visibile della radura");
            Console.WriteLine($"        seme {seed}: {sites.Count} templi verificati; primo a {world.First.Center.X:0.0},{world.First.Center.Y:0.0}, quota {world.First.Ground.Level:0.0}");
        }
    }

    public static void SwordDuelRules()
    {
        var duel = new SwordDuel();
        void Step(float dt, bool attack = false, bool guard = false, bool dodge = false) => duel.Update(dt, attack, guard, dodge, Vector2.UnitY, true);
        Step(0.01f, guard: true);
        Require(duel.Defend(false, true) == SwordDuel.Defense.Parried, "parata tempestiva non riconosciuta");
        Step(0.3f, guard: true);
        Require(duel.Defend(false, true) == SwordDuel.Defense.Blocked, "tenere la guardia ripete la parata perfetta");
        Require(duel.Defend(true, true) == SwordDuel.Defense.GuardBroken, "il colpo pesante non rompe la guardia");
        duel.Reset(); Step(0.01f, guard: true);
        Require(duel.Defend(false, false) == SwordDuel.Defense.Hit, "guardia efficace alle spalle");
        duel.Reset(); Step(0.01f, dodge: true); Step(0.08f);
        Require(duel.Invulnerable && duel.Travel.Y > 0f && duel.Defend(true, false) == SwordDuel.Defense.Evaded, "schivata non evita il colpo");
        Step(0.25f); Require(!duel.Invulnerable, "invulnerabilita' permanente dopo la schivata");
        Step(0.01f, dodge: true); Require(!duel.StartedDodge, "schivate senza recupero");
        duel.Reset(); int attacks = 0, hits = 0;
        for (int i = 0; i < 100; i++)
        {
            Step(0.02f, attack: true);
            if (duel.StartedAttack) attacks++;
            if (duel.Landed) hits++;
        }
        Require(attacks == 1 && hits == 1, $"tenere premuto produce {attacks} attacchi e {hits} impatti");
        duel.Reset(); Step(0.01f, attack: true); Require(duel.Combo == 1, "primo fendente errato");
        Step(0.22f); Step(0.01f, attack: true); // queued near the end, not lost
        Step(0.12f); Require(duel.StartedAttack && duel.Combo == 2, "clic accodato perso");
        Step(0.22f); Step(0.01f, attack: true); Step(0.12f);
        Require(duel.Combo == 3 && duel.Damage == 2f, "manca il finale della concatenazione");
        duel.Update(0.02f, false, false, false, Vector2.Zero, false);
        Require(!duel.Attacking && !duel.Guarding && !duel.Dodging, "menu o cambio arma lasciano azioni attive");

        // Combat travel uses ordinary collision, rather than teleporting past a thin wall.
        var terrain = new TerrainField(1337); var spawn = WorldScene.FindSpawn(terrain);
        float y = terrain.Height(spawn.X, spawn.Y);
        var walls = new Structures();
        walls.Add([new(PieceKind.Box, new(spawn.X + 1f, y - 1f, spawn.Y - 3f), new(spawn.X + 1.2f, y + 3f, spawn.Y + 3f), 0, 0, 1, new(Stone.Ashlar), new(Stone.Ashlar))]);
        var ground = new Ground(terrain, new Blocks(terrain), walls);
        var player = new Player { Position = new(spawn.X, y, spawn.Y) };
        player.CombatMove(ground, new Vector2(3f, 0));
        Require(player.Position.X < spawn.X + 1f, "la schivata attraversa un muro");
    }

    public static void SkeletonDuelRules()
    {
        var terrain = new TerrainField(1337); var spawn = WorldScene.FindSpawn(terrain);
        var player = new Vector3(spawn.X, terrain.Height(spawn.X, spawn.Y), spawn.Y);
        using var trees = new TreeField(terrain, 1337);
        var skeletons = new Skeletons(terrain, new Ground(terrain, new Blocks(terrain)), trees, 1337) { Rising = false };
        for (int i = 0; i < 3; i++)
        {
            float angle = i * MathF.Tau / 3f;
            var s = skeletons.Summon((Skeletons.Kind)i, player + new Vector3(MathF.Cos(angle) * 3f, 0, MathF.Sin(angle) * 3f), spawn);
            s.State = Skeletons.State.Chasing; s.Heading = angle + MathF.PI;
        }
        int maxConcurrent = 0; float damage = 0f;
        for (int i = 0; i < 3000; i++)
        {
            damage += skeletons.Update(player, true, true, 0.02f);
            maxConcurrent = Math.Max(maxConcurrent, skeletons.All.Count(s => s.AttackTime >= 0f));
            Require(maxConcurrent <= 1, "due scheletri attaccano contemporaneamente");
            if (i > 200)
                foreach (var s in skeletons.All.Where(s => s != skeletons.ActiveFighter && s.State == Skeletons.State.Chasing))
                    Require(Vector2.Distance(new(s.Position.X, s.Position.Z), spawn) > 2.4f, $"uno spettatore invade il duello: {s.Kind}, t={i * 0.02f:0.00}, distanza={Vector2.Distance(new(s.Position.X, s.Position.Z), spawn):0.00}");
        }
        Require(maxConcurrent == 1 && damage > 0f && skeletons.All.All(s => s.Blows >= 2), "turni bloccati o uno scheletro monopolizza il duello");
        Console.WriteLine($"        60 s, massimo {maxConcurrent} attaccante; turni: {string.Join(",", skeletons.All.Select(s => s.Blows))}");
        Skeletons.Skeleton? interrupted = null;
        for (int i = 0; i < 500 && interrupted is null; i++)
        {
            skeletons.Update(player, true, true, 0.02f);
            if (skeletons.ActiveFighter is { Recovering: true } recovering) interrupted = recovering;
        }
        Require(interrupted is not null, "nessuna finestra di recupero");
        int otherBlows = skeletons.All.Where(s => s != interrupted).Sum(s => s.Blows);
        skeletons.Strike(player, MathF.Atan2(interrupted!.Position.Z - player.Z, interrupted.Position.X - player.X), 2.3f);
        Require(skeletons.ActiveFighter is null, "colpire durante il recupero monopolizza il turno");
        for (int i = 0; i < 200; i++) skeletons.Update(player, true, true, 0.02f);
        Require(skeletons.All.Where(s => s != interrupted).Sum(s => s.Blows) > otherBlows, "nessun altro prende il turno dopo il colpo nel recupero");
        skeletons.Clear();
        var enemy = skeletons.Summon(Skeletons.Kind.Warrior, player + new Vector3(1.7f, 0, 0), spawn);
        enemy.State = Skeletons.State.Chasing; enemy.Heading = MathF.PI;
        float hp = enemy.Health;
        Require(skeletons.Strike(player, 0f, 2.3f) && enemy.Health == hp, "la guardia pronta non ferma lo spam frontale");
        skeletons.Update(player, true, true, 0.02f);
        Require(enemy.Preparing, "nessuna preparazione leggibile");
        skeletons.Strike(player, 0f, 2.3f);
        Require(enemy.Preparing && enemy.Health == hp - 1f, "un colpo blocca per sempre l'attacco preparato");
        while (enemy.AttackTime < enemy.Preparation - 0.15f) skeletons.Update(player, true, true, 0.02f);
        float locked = enemy.Heading; float hurt = 0f;
        for (int i = 0; i < 14; i++) hurt += skeletons.Update(player + new Vector3(0f, 0f, 2.7f), true, true, 0.02f);
        Near(hurt, 0f, 0.001f, "un affondo ruota e colpisce dopo la schivata laterale");
        Near(enemy.Heading, locked, 0.001f, "rotazione durante l'affondo impegnato");

        skeletons.Clear();
        enemy = skeletons.Summon(Skeletons.Kind.Minion, player + new Vector3(1.7f, 0, 0), spawn);
        enemy.State = Skeletons.State.Chasing; enemy.Heading = MathF.PI;
        int parries = 0;
        for (int i = 0; i < 60 && parries == 0; i++)
            Near(skeletons.Update(player, true, true, 0.02f, _ => { parries++; return SwordDuel.Defense.Parried; }), 0f, 0.001f, "la parata infligge danno");
        Require(parries == 1 && enemy.State == Skeletons.State.Staggered && enemy.Exposed > 1f, "parata senza apertura");
        skeletons.Strike(player, MathF.Atan2(enemy.Position.Z - player.Z, enemy.Position.X - player.X), 2.3f);
        Near(enemy.Health, Skeletons.Health - 2f, 0.001f, "contrattacco senza premio");
        skeletons.Update(player + new Vector3(0, 100, 0), true, true, 0.02f);
        float farDamage = 0f;
        for (int i = 0; i < 150; i++) farDamage += skeletons.Update(player + new Vector3(0, 100, 0), true, true, 0.02f);
        Near(farDamage, 0f, 0.001f, "scheletro colpisce cento metri sopra");
        skeletons.Clear(); Require(skeletons.ActiveFighter is null, "Clear mantiene un turno fantasma");
    }
}
