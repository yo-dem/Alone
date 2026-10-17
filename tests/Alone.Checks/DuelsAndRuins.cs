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

    public static void SwordSwingRules()
    {
        foreach (float dt in new[] { 1f / 144f, 1f / 60f, 0.05f, 0.1f })
        {
            var swing = new SwordSwing(); int starts = 0, hits = 0;
            float impact = -1f, finished = -1f;
            for (float t = 0; t < 2f; t += dt)
            {
                bool was = swing.Active;
                swing.Update(dt, held: true, pressed: false, enabled: true);
                if (swing.Started) starts++;
                if (swing.Landed) { hits++; impact = t; }
                if (was && !swing.Active) finished = t;
            }
            Require(starts == 1 && hits == 1, $"mouse tenuto: {starts} fendenti e {hits} impatti a dt={dt}");
            Require(impact >= SwordSwing.ImpactAt - 0.001f && impact <= SwordSwing.ImpactAt + dt + 0.001f, "impatto anticipato o ritardato");
            Require(finished >= SwordSwing.Seconds - 0.001f && finished <= SwordSwing.Seconds + dt + 0.001f, "fendente tagliato o accelerato");
        }
        var slash = new SwordSwing();
        slash.Update(0.01f, false, true, true); // a click released between updates
        Require(slash.Started, "clic breve perso fra due fotogrammi");
        for (int i = 0; i < 70; i++) slash.Update(0.01f, false, true, true);
        Require(slash.Active && !slash.Started, "i clic rapidi riavviano il fendente");
        slash.Update(0.3f, false, true, true);
        Require(!slash.Active && !slash.Started && !slash.Landed, "clic accodato nel fotogramma finale o impatto duplicato");
        slash.Update(0.1f, false, false, true);
        Require(!slash.Active && !slash.Landed, "fendente nascosto in coda dopo il rilascio");
        slash.Update(0.01f, false, true, true); Require(slash.Started, "nuovo clic dopo il recupero ignorato");
        slash.Update(0.1f, true, false, false);
        slash.Update(0.1f, true, false, true);
        Require(!slash.Active, "ritorno da menu/cambio arma attacca con mouse gia' premuto");
        slash.Update(0.01f, false, false, true);
        slash.Update(0.01f, true, false, true); Require(slash.Started, "rilasciare e premere non permette un nuovo colpo");
        slash.Update(2f, false, false, true); Require(slash.Landed && !slash.Active, "fotogramma lungo perde l'unico impatto");
        slash.Update(2f, false, false, true); Require(!slash.Landed, "impatto duplicato dopo il recupero");

        var spam = new SwordSwing(); var times = new List<float>();
        for (int i = 0; i < 300; i++)
        {
            spam.Update(0.01f, false, i % 5 == 0, true);
            if (spam.Started) times.Add(i * 0.01f);
        }
        Require(times.Count is >= 3 and <= 4, $"spam di 60 clic in 3 s genera {times.Count} fendenti");
        for (int i = 1; i < times.Count; i++) Require(times[i] - times[i - 1] >= SwordSwing.Seconds - 0.001f, "fendenti sovrapposti");
        Console.WriteLine($"        60 clic/3 s: {times.Count} fendenti completi; durata {SwordSwing.Seconds:0.00} s, impatto {SwordSwing.ImpactAt:0.00} s");
    }

    public static void ContactCombatRules()
    {
        var terrain = new TerrainField(1337); var spawn = WorldScene.FindSpawn(terrain);
        var player = new Vector3(spawn.X, terrain.Height(spawn.X, spawn.Y), spawn.Y);
        using var trees = new TreeField(terrain, 1337);
        var skeletons = new Skeletons(terrain, new Ground(terrain, new Blocks(terrain)), trees, 1337) { Rising = false };
        Skeletons.Skeleton Summon(float distance)
        {
            var enemy = skeletons.Summon(Skeletons.Kind.Warrior, player + new Vector3(distance, 0, 0), spawn);
            enemy.State = Skeletons.State.Chasing; enemy.Heading = MathF.PI; return enemy;
        }
        var s = Summon(1.8f);
        Near(skeletons.Update(player, true, true, 0f), 0f, 0.001f, "danno prima del contatto");
        s.Position = player + new Vector3(0.7f, 0f, 0f);
        Near(skeletons.Update(player, true, true, 0.01f), 0f, 0.001f, "danno prima che passi la lama");
        Require(s.State == Skeletons.State.Attacking && s.Attacks == 1, "manca il fendente nemico al contatto");
        Near(skeletons.Update(player, true, true, SwordSwing.ImpactAt - 0.01f), 0f, 0.001f, "danno anticipato rispetto all'animazione");
        Near(skeletons.Update(player, true, true, 0.02f), Skeletons.BlowDamage, 0.001f, "il fendente non fa male al passaggio della lama");
        float hurt = 0f;
        for (int i = 0; i < 100; i++) hurt += skeletons.Update(player, true, true, 0.01f);
        Near(hurt, 0f, 0.001f, "danno applicato a ogni fotogramma di contatto");
        for (int i = 0; i < 30; i++) hurt += skeletons.Update(player, true, true, 0.01f);
        Near(hurt, Skeletons.BlowDamage, 0.001f, "nessun danno dopo il tempo di contatto");
        hurt = 0f;
        for (int i = 0; i < 200; i++) hurt += skeletons.Update(player + new Vector3(0, 100f, 0), true, true, 0.01f);
        Near(hurt, 0f, 0.001f, "contatto fra piani diversi");
        float hp = s.Health;
        Require(!skeletons.Strike(player, MathF.PI, 2.3f) && s.Health == hp, "la spada colpisce dietro");
        var before = s.Position;
        Require(skeletons.Strike(player, 0f, 2.3f) && s.Health == hp - 1f && s.State == Skeletons.State.Staggered, "il fendente viene parato o ignorato");
        skeletons.Update(player, true, true, 0.25f);
        Require(s.Position.X > before.X + 1.5f && s.Lift > 0.6f && s.Hits == 1, "manca il forte contraccolpo in volo");
        for (int hit = 1; hit < 10; hit++)
        {
            s.Position = player + Vector3.UnitX;
            Require(skeletons.Strike(player, 0f, 2.3f), "colpo valido perso");
        }
        Require(!s.Alive && s.Hits == 10, "non bastano dieci fendenti, o ci sono bonus nascosti");
        skeletons.Clear();
        var enemies = Enumerable.Range(0, 3).Select(i =>
        {
            var enemy = skeletons.Summon((Skeletons.Kind)i, player + new Vector3(2f + i, 0f, (i - 1) * 2f), spawn);
            enemy.State = Skeletons.State.Chasing; return enemy;
        }).ToArray();
        var slash = new SwordSwing(); int landed = 0; int contacts = 0; float lastContact = -10f;
        for (int i = 0; i < 1500; i++)
        {
            float t = i * 0.01f;
            slash.Update(0.01f, false, i % 90 == 0, true);
            if (slash.Landed && skeletons.ActiveFighter is { } target)
            {
                float heading = MathF.Atan2(target.Position.Z - player.Z, target.Position.X - player.X);
                if (skeletons.Strike(player, heading, 2.3f)) landed++;
            }
            float damage = skeletons.Update(player, true, true, 0.01f);
            Require(damage <= Skeletons.BlowDamage, "piu' scheletri fanno male contemporaneamente");
            if (damage > 0f)
            {
                Require(t - lastContact >= Skeletons.TouchInterval - 0.02f, "contatti troppo ravvicinati");
                lastContact = t; contacts++;
            }
            foreach (var waiting in skeletons.All.Where(k => k.Alive && k != skeletons.ActiveFighter))
                if (t > 2f) Require(Vector2.Distance(new(waiting.Position.X, waiting.Position.Z), spawn) > 2.4f, "gli altri invadono lo scontro");
        }
        Require(enemies.Any(e => !e.Alive) && landed >= 10, "clic normali non abbattono uno scheletro che si avvicina");
        Require(enemies.Count(e => e.Touches > 0) >= 2 || enemies.Count(e => e.Hits > 0) >= 2, "dopo il primo non arriva il prossimo");
        Console.WriteLine($"        15 s di clic separati: {landed} impatti, {contacts} contatti dannosi; uno scheletro abbattuto");
        skeletons.Clear(); Require(skeletons.ActiveFighter is null, "Clear lascia uno scheletro attivo");
    }

    public static void SkeletonLockAndRecoil()
    {
        var terrain = new TerrainField(1337); var spawn = WorldScene.FindSpawn(terrain);
        var player = new Vector3(spawn.X, terrain.Height(spawn.X, spawn.Y), spawn.Y);
        using var trees = new TreeField(terrain, 1337);
        var architecture = new Structures();
        var skeletons = new Skeletons(terrain, new Ground(terrain, new Blocks(terrain), architecture), trees, 1337)
            { Rising = false, Architecture = architecture };
        Skeletons.Skeleton At(float x, float z = 0f)
        {
            var s = skeletons.Summon(Skeletons.Kind.Warrior, player + new Vector3(x, 0f, z), spawn);
            s.State = Skeletons.State.Chasing; return s;
        }
        var behind = At(-2f);
        Require(skeletons.LockTarget(player, null) == behind, "nemico alle spalle non agganciato");
        var closer = At(1f);
        Require(skeletons.LockTarget(player, behind) == behind, "aggancio cambia continuamente nemico");
        behind.Position = player - Vector3.UnitX * 5f;
        Require(skeletons.LockTarget(player, behind) == behind, "contraccolpo libera l'aggancio");
        behind.Position = player - Vector3.UnitX * 6f;
        Require(skeletons.LockTarget(player, behind) == closer, "aggancio non passa al prossimo quando ci si allontana");
        closer.Health = 0f; closer.State = Skeletons.State.Dying;
        Require(skeletons.LockTarget(player, closer) is null, "agganciato uno scheletro morto o troppo lontano");
        behind.Position = player + Vector3.UnitY * 10f;
        Require(skeletons.LockTarget(player, null) is null, "aggancio fra piani diversi");
        skeletons.Clear();
        foreach (float dt in new[] { 1f / 144f, 1f / 60f, 0.1f, 0.3f, 1f })
        {
            var s = At(1.2f); var start = s.Position;
            Require(skeletons.Strike(player, 0f, 2.3f), "manca colpo di prova");
            Require(s.Position == start, "contraccolpo teletrasporta anziche' animare il volo");
            for (float t = 0; t < Skeletons.RecoilSeconds;)
            {
                float step = MathF.Min(dt, Skeletons.RecoilSeconds - t);
                skeletons.Update(player, true, true, step); t += step;
            }
            Near(s.Position.X - start.X, Skeletons.RecoilDistance, 0.02f, $"contraccolpo dipendente dagli FPS ({dt})");
            Near(s.Position.Z, start.Z, 0.02f, "contraccolpo nella direzione sbagliata");
            Near(s.Lift, 0f, 0.001f, "lo scheletro resta sospeso");
            skeletons.Clear();
        }
        // A large frame cannot throw a body through a wall; fatal hits recoil as well.
        var wall = new Piece(PieceKind.Box, player + new Vector3(2f, -2f, -2f), player + new Vector3(2.2f, 4f, 2f),
            0f, 0f, 0, new(Stone.Ashlar), new(Stone.Ashlar));
        architecture.Add([wall]);
        var blocked = At(1.2f);
        skeletons.Strike(player, 0f, 2.3f, Skeletons.Health);
        skeletons.Update(player, true, true, 0.5f);
        Require(!blocked.Alive && blocked.Position.X < player.X + 1.7f, "colpo mortale attraversa il muro");
        skeletons.Clear();
        var attack = At(0.7f);
        skeletons.Update(player, true, true, 0.01f);
        Require(attack.Attacks == 1, "nessuna animazione di spada nemica");
        float damage = skeletons.Update(player + Vector3.UnitZ * 3f, true, true, 0.4f);
        Near(damage, 0f, 0.001f, "spada nemica colpisce dopo essersi allontanati");
        skeletons.Clear(); attack = At(0.7f);
        skeletons.Update(player, true, true, 0.01f);
        skeletons.Strike(player, 0f, 2.3f);
        Near(skeletons.Update(player, true, true, 0.4f), 0f, 0.001f, "attacco interrotto infligge danno invisibile");
        Console.WriteLine("        aggancio a 360 gradi stabile fino a 5.5 m; volo 2.4 m in 0.5 s a 144/60/10 Hz e fotogrammi lunghi; muro e interruzione verificati");
    }
}
