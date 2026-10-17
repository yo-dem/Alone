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
            Require(world.First is not null, $"seme {seed}: il sentiero iniziale non arriva a una radura");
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
                Require(site.Pieces.Count == 0, "le rovine rimosse sono ancora generate");
                var architecture = new Structures(); architecture.Add(site.Pieces);
                var ground = new Ground(terrain, new Blocks(terrain), architecture);
                Near(ground.Height(site.Center.X, site.Center.Y, site.Ground.Level + 0.6f), site.Ground.Level, 0.001f,
                    "piattaforma invisibile rimasta nella radura");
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
            Console.WriteLine($"        seme {seed}: {sites.Count} radure senza rovine verificate; primo a {world.First.Center.X:0.0},{world.First.Center.Y:0.0}, quota {world.First.Ground.Level:0.0}");
        }
    }

    public static void SwordSwingRules()
    {
        foreach (float dt in new[] { 1f / 144f, 1f / 60f, 0.05f, 0.1f })
        {
            var swing = new SwordSwing();
            for (float t = 0; t < 2f; t += dt)
            {
                swing.Update(dt, true, false, true);
                Require(!swing.Started && !swing.Landed && !swing.Active, "tenere premuto sferra colpi anziche' caricare");
            }
            Require(swing.Charging && swing.Charge == 1f, "carica non limitata al 100%");
            swing.Update(dt, false, false, true);
            Require(swing.Started && swing.Heavy && swing.Cut == SwordCut.Overhead && !swing.Charging, "rilascio non sferra il colpo forte");
            Near(swing.Damage, 3f, 0.001f, "forza massima senza danno maggiore");
            int impacts = 0; float impact = -1f, finished = -1f;
            for (float t = dt; t < 2f; t += dt)
            {
                bool was = swing.Active;
                swing.Update(dt, false, false, true);
                if (swing.Landed) { impacts++; impact = t; }
                if (was && !swing.Active) finished = t;
            }
            Require(impacts == 1, "colpo caricato perso o duplicato");
            Require(impact >= swing.ImpactSeconds - 0.001f && impact <= swing.ImpactSeconds + dt + 0.001f, "impatto fuori dal fendente");
            Require(finished >= swing.Duration - 0.001f && finished <= swing.Duration + dt + 0.001f, "fendente tagliato o accelerato");
        }
        var slash = new SwordSwing();
        slash.Update(0.01f, false, true, true);
        Require(slash.Started && slash.Power == 0f, "clic breve perso fra fotogrammi");
        for (int i = 0; i < 70; i++) slash.Update(0.01f, false, true, true);
        Require(slash.Active && !slash.Started, "clic rapidi riavviano il colpo");
        slash.Update(0.3f, false, true, true);
        Require(!slash.Active && !slash.Started && !slash.Landed && !slash.Charging, "clic accodato nel fotogramma finale");
        slash.Update(0.1f, true, false, false);
        slash.Update(0.1f, true, false, true);
        Require(!slash.Active && !slash.Charging, "menu/cambio arma crea una carica dal mouse gia' premuto");
        slash.Update(0.01f, false, false, true);
        slash.Update(0.01f, true, false, true);
        Require(slash.Charging && !slash.Started, "nuova pressione non avvia carica");
        slash.Update(0.55f, true, false, true);
        Near(slash.Charge, 0.5f, 0.001f, "barra non proporzionale alla pressione");
        slash.Update(0f, false, false, true);
        Near(slash.Damage, 2f, 0.001f, "carica parziale non proporzionale");
        Require(!slash.Heavy, "mezza carica diventa un colpo massimo");
        slash.Update(2f, false, false, true); Require(slash.Landed && !slash.Active, "fotogramma lungo perde impatto");
        slash.Update(2f, false, false, true); Require(!slash.Landed, "impatto ripetuto");
        var variety = new SwordSwing(); var cuts = new HashSet<SwordCut>();
        for (int i = 0; i < 9; i++)
        {
            variety.Update(0.01f, false, true, true); cuts.Add(variety.Cut);
            Require(variety.Duration is >= 0.65f and <= 0.9f && variety.ImpactSeconds < variety.Duration, "ritmo frenetico o impatto dopo la fine");
            variety.Update(2f, false, false, true); Require(variety.Landed, "variante senza impatto");
        }
        Require(cuts.SetEquals(Enum.GetValues<SwordCut>()), "mancano fendenti laterali, diagonali o verticali");
        var spam = new SwordSwing(); var times = new List<(float At, float Duration)>();
        for (int i = 0; i < 300; i++)
        {
            spam.Update(0.01f, false, i % 5 == 0, true);
            if (spam.Started) times.Add((i * 0.01f, spam.Duration));
        }
        Require(times.Count is >= 3 and <= 4, $"60 clic/3 s producono {times.Count} colpi");
        for (int i = 1; i < times.Count; i++) Require(times[i].At - times[i - 1].At >= times[i - 1].Duration - 0.001f, "colpi sovrapposti");
        Console.WriteLine($"        carica 0-100%, rilascio e 3 varianti; 60 clic/3 s: {times.Count} gesti completi; 144/60/20/10 Hz");
    }

    public static void SwordHitRhythm()
    {
        var swing = new SwordSwing();
        swing.Update(0f, false, true, true);
        float firstDuration = swing.Duration;
        Near(firstDuration, 0.85f / 1.2f, 0.001f, "primo colpo ancora lento");
        swing.Update(swing.ImpactSeconds, false, false, true);
        Require(swing.Landed, "manca il primo impatto");
        swing.ConfirmHit(); swing.ConfirmHit();
        Near(swing.Duration, firstDuration, 0.001f, "il bonus riavvia o taglia l'animazione corrente");
        swing.Update(firstDuration - swing.ImpactSeconds - 0.1f, false, false, true);
        Require(swing.AcceptsPress, "clic di recupero non accettato dopo un colpo riuscito");
        for (int i = 0; i < 5; i++) swing.Update(0.01f, false, true, true);
        Require(!swing.Started, "il clic interrompe il fendente corrente");
        swing.Update(0.06f, false, false, true);
        Require(!swing.Active && !swing.Started, "fendenti sovrapposti");
        swing.Update(0.01f, false, false, true);
        Require(swing.Started && swing.Cut == SwordCut.Horizontal, "clic leggermente anticipato perso");
        Near(swing.Rate, SwordSwing.HitRate, 0.001f, "colpo riuscito non accelera il secondo");
        Near(swing.Duration, 0.625f, 0.001f, "secondo fendente non abbastanza rapido");
        // A miss consumes the bonus; queued spam cannot create a third stroke.
        swing.Update(2f, false, false, true);
        swing.Update(0.01f, false, false, true);
        Require(!swing.Started && !swing.Active, "una raffica genera altri colpi in coda");
        swing.Update(0f, false, true, true);
        Near(swing.Rate, SwordSwing.BaseRate, 0.001f, "colpo a vuoto conserva il bonus");

        var expired = new SwordSwing();
        expired.Update(0f, false, true, true);
        expired.Update(expired.ImpactSeconds, false, false, true); expired.ConfirmHit();
        expired.Update(SwordSwing.FollowUpSeconds + 0.1f, false, false, true);
        expired.Update(0f, false, true, true);
        Near(expired.Rate, SwordSwing.BaseRate, 0.001f, "bonus permanente dopo lunga attesa");

        var held = new SwordSwing();
        held.Update(0f, false, true, true);
        held.Update(held.ImpactSeconds, false, false, true); held.ConfirmHit();
        held.Update(held.Duration - held.ImpactSeconds - 0.1f, false, false, true);
        held.Update(0f, true, true, true);
        Require(held.Active && held.Charging && !held.Started, "caricare in recupero interrompe il primo colpo");
        held.Update(0.15f, true, false, true);
        held.Update(0.6f, true, false, true);
        held.Update(0f, false, false, true);
        Require(held.Started && held.Heavy && held.Rate == SwordSwing.HitRate, "carica durante il recupero persa o automatica");

        var cancel = new SwordSwing();
        cancel.Update(0f, false, true, true);
        cancel.Update(cancel.ImpactSeconds, false, false, true); cancel.ConfirmHit();
        cancel.Update(cancel.Duration - cancel.ImpactSeconds - 0.05f, false, true, true);
        cancel.Update(0f, true, false, false);
        cancel.Update(1f, true, false, true);
        Require(!cancel.Started && !cancel.Active && !cancel.Charging, "menu/focus conserva il clic in attesa");

        foreach (float dt in new[] { 1f / 144f, 1f / 60f, 0.05f, 0.1f })
        {
            var edge = new SwordSwing();
            edge.Update(0f, false, true, true);
            edge.Update(edge.ImpactSeconds, false, false, true); edge.ConfirmHit();
            edge.Update(edge.Duration - edge.ImpactSeconds - SwordSwing.InputBufferSeconds + 0.001f, false, true, true);
            while (edge.Active) edge.Update(dt, false, false, true);
            edge.Update(dt, false, false, true);
            Require(edge.Started && edge.Rate == SwordSwing.HitRate, $"clic al bordo del recupero perso a dt={dt}");
            var chain = new SwordSwing(); int hits = 0;
            for (int stroke = 0; stroke < 12; stroke++)
            {
                chain.Update(0f, false, true, true);
                Require(chain.Started, "pressione fra due colpi persa");
                Require(chain.Duration >= 0.5f && chain.Rate <= SwordSwing.HitRate, "accelerazione senza limite");
                int landed = 0;
                while (chain.Active)
                {
                    chain.Update(dt, false, false, true);
                    if (chain.Landed) { landed++; chain.ConfirmHit(); }
                }
                Require(landed == 1, "bonus duplica o perde impatti"); hits += landed;
                if (stroke > 0) Near(chain.Rate, SwordSwing.HitRate, 0.001f, "colpi riusciti non mantengono il ritmo");
            }
            Require(hits == 12, "catena incompleta");
            chain.Update(0.01f, true, false, false);
            chain.Update(0.01f, true, false, true);
            Require(!chain.Charging && !chain.Started && chain.Rate == SwordSwing.BaseRate, "reset conserva ritmo o mouse premuto");
        }
        Console.WriteLine("        primo diagonale 0.708 s; secondo laterale riuscito 0.625 s (-25%); buffer singolo, scadenza e limite a 144/60/20/10 Hz");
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
        Require(s.Position.X > before.X + 0.4f && s.Lift == 0f && s.Hits == 1, "il colpo leggero non arretra a terra");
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
            slash.Update(0.01f, false, i % 110 == 0, true);
            if (slash.Landed && skeletons.ActiveFighter is { } target)
            {
                float heading = MathF.Atan2(target.Position.Z - player.Z, target.Position.X - player.X);
                if (skeletons.Strike(player, heading, 2.3f)) { landed++; slash.ConfirmHit(); }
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
        Require(contacts * Skeletons.BlowDamage < Vitals.Max, "clic separati a ritmo normale uccidono il giocatore prima del nemico");
        Require(enemies.Count(e => e.Touches > 0) >= 2 || enemies.Count(e => e.Hits > 0) >= 2, "dopo il primo non arriva il prossimo");
        Console.WriteLine($"        15 s di clic separati: {landed} impatti, {contacts} contatti dannosi; uno scheletro abbattuto");
        skeletons.Clear(); Require(skeletons.ActiveFighter is null, "Clear lascia uno scheletro attivo");
    }

    public static void ChargedCombatSequence()
    {
        var terrain = new TerrainField(1337); var spawn = WorldScene.FindSpawn(terrain);
        var player = new Vector3(spawn.X, terrain.Height(spawn.X, spawn.Y), spawn.Y);
        using var trees = new TreeField(terrain, 1337);
        var skeletons = new Skeletons(terrain, new Ground(terrain, new Blocks(terrain)), trees, 1337) { Rising = false };
        var enemy = skeletons.Summon(Skeletons.Kind.Warrior, player + Vector3.UnitX, spawn);
        enemy.State = Skeletons.State.Chasing;
        var sword = new SwordSwing(); int impacts = 0; bool down = false, up = false, resumed = false;
        float heading = 0f, health = Vitals.Max, peak = 0f;
        for (int i = 0; i < 500; i++)
        {
            sword.Update(0.01f, i < 120, i == 0, true);
            if (sword.Started && skeletons.AssistTarget(player) is { } foe)
                heading = MathF.Atan2(foe.Position.Z - player.Z, foe.Position.X - player.X);
            if (sword.Landed && skeletons.Strike(player, heading, 2.3f, sword.Damage, sword.Power)) { impacts++; sword.ConfirmHit(); }
            health -= skeletons.Update(player, true, true, 0.01f);
            down |= enemy.State == Skeletons.State.KnockedDown;
            up |= enemy.State == Skeletons.State.GettingUp;
            resumed |= up && enemy.State is Skeletons.State.Chasing or Skeletons.State.Attacking;
            peak = MathF.Max(peak, enemy.Lift);
        }
        Require(impacts == 1 && enemy.Health == 7f && enemy.Alive, "pressione lunga non infligge un unico colpo potente");
        Require(down && up && resumed && peak > 0.6f, "carica reale non produce volo, caduta e rialzata");
        Require(health > 0f, "caricare un fendente e' impossibile prima di morire");
        Console.WriteLine($"        pressione 1.2 s: un impatto da 3 danni, caduta e rialzata; salute giocatore {health:0}");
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
        Require(skeletons.AssistTarget(player) == behind, "aiuto al fendente non trova il nemico vicino alle spalle");
        var closer = At(1f);
        Require(skeletons.AssistTarget(player) == closer, "aiuto conserva un vecchio aggancio");
        behind.Position = player - Vector3.UnitX * 5f;
        closer.State = Skeletons.State.Dying;
        Require(skeletons.AssistTarget(player) is null, "aiuto trattiene un nemico lontano o morto");
        behind.Position = player + Vector3.UnitY * 10f;
        Require(skeletons.AssistTarget(player) is null, "aiuto fra piani diversi");
        skeletons.Clear();
        foreach (float dt in new[] { 1f / 144f, 1f / 60f, 0.1f, 0.3f, 1f })
        {
            var s = At(1.2f); var start = s.Position;
            Require(skeletons.Strike(player, 0f, 2.3f, power: 1f), "manca colpo di prova");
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
        skeletons.Strike(player, 0f, 2.3f, Skeletons.Health, 1f);
        skeletons.Update(player, true, true, 0.5f);
        Require(!blocked.Alive && blocked.Position.X < player.X + 1.7f, "colpo mortale attraversa il muro");
        skeletons.Clear(); architecture.Clear();
        var fallen = At(1f);
        skeletons.Strike(player, 0f, 2.3f, 3f, 1f);
        Require(fallen.State == Skeletons.State.KnockedDown && fallen.Health == 7f, "colpo forte non abbatte lo scheletro vivo");
        bool lay = false, rose = false, chased = false;
        for (int i = 0; i < 260; i++)
        {
            var state = fallen.State;
            float hurtWhileDown = skeletons.Update(player, true, true, 0.01f);
            if (state is Skeletons.State.KnockedDown or Skeletons.State.GettingUp) Near(hurtWhileDown, 0f, 0.001f, "scheletro a terra attacca");
            lay |= fallen.State == Skeletons.State.KnockedDown && fallen.FallPose >= Skeletons.FallSeconds - 0.001f;
            rose |= fallen.State == Skeletons.State.GettingUp && fallen.FallPose < 0.4f;
            chased |= rose && fallen.State == Skeletons.State.Chasing;
        }
        Require(lay && rose && chased && fallen.Alive, "manca caduta supina, rialzata o ripresa inseguimento");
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
        Console.WriteLine("        aiuto al solo fendente entro 2.7 m; leggero arretra, forte cade e si rialza; volo 2.4 m, muro e interruzione verificati");
    }
}
