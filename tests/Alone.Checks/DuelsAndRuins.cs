using System.Numerics;
using Alone;
using Alone.Rendering;
using Alone.World;

static partial class Checks
{
    // An arrow shot with the target almost at the start goes along the view, never up the wall (1 November 2026).
    public static void ArrowAtCloseQuarters()
    {
        var look = Vector3.Normalize(new Vector3(1f, 0f, 0.3f));
        var from = new Vector3(0f, 2f, 0f);
        var way = Arrows.Aim(from, from + Vector3.UnitY * 0.08f, 40f, look);
        Require(Vector3.Distance(way, look * 40f) < 1e-3f, "col bersaglio addosso la freccia non segue la vista");
        var far = from + look * 20f;
        Require(Vector3.Distance(Arrows.Aim(from, far, 40f, look), look * 40f) < 1e-2f, "col bersaglio lontano la freccia non va al bersaglio");
    }

    // What the checks of the belt start from: the tools on it, the hand free, the apples in the bag.
    public static Belongings AtHand()
    {
        var things = new Belongings();
        things.AllAtHand();
        return things;
    }

    // What each thing in the hand is worth against a skeleton (31 October 2026): the sword most, then the axe, the pickaxe, and last
    // what else is held; nothing for the apple, the bow and the empty hand.
    // The pieces of what one breaks (31 October 2026): on the belt, on an empty place if there is no pile, past 100 on the next empty
    // one; the belt full, in the bag. Apples keep to their rule: never alone on an empty place of the belt.
    public static void PiecesGoToTheBelt()
    {
        var things = AtHand();
        Require(things.Add(Item.Wood, 3) == 0 && things[Belongings.HandPlace] == new Slot(Item.Wood, 3), "la legna non va nel posto libero della colonna");
        things.Add(Item.Wood, 4);
        Require(things[Belongings.HandPlace].Count == 7 && things.Total(Item.Wood) == 7, "la legna non si unisce alla sua pila");
        things.Add(Item.Wood, 95);
        Require(things[Belongings.HandPlace].Count == 100 && things.Total(Item.Wood) == 102 && things.Find(Item.Wood) == Belongings.HandPlace, "oltre i 100 la legna si perde");
        Require(Enumerable.Range(Belongings.BeltSize, Belongings.BagSize).Any(p => things[p] == new Slot(Item.Wood, 2)), "colonna piena: la legna non va nella borsa");
        var apples = AtHand();
        apples.Add(Item.Apple, 2);
        Require(apples[Belongings.HandPlace].Empty, "le mele vanno nella mano libera");
    }

    public static void HarmOfThings()
    {
        Require(Skeletons.Harm(Item.Sword) > Skeletons.Harm(Item.Axe) && Skeletons.Harm(Item.Axe) > Skeletons.Harm(Item.Pickaxe)
            && Skeletons.Harm(Item.Pickaxe) > Skeletons.Harm(Item.Wood) && Skeletons.Harm(Item.Wood) > 0f, "colpi agli scheletri non in ordine decrescente");
        Require(Skeletons.Harm(Item.Apple) == 0f && Skeletons.Harm(Item.Bow) == 0f && Skeletons.Harm(Item.None) == 0f, "colpi agli scheletri con ciò che non colpisce");
    }

    public static void AncientDestinations()
    {
        foreach (int seed in new[] { 1337, 42, 2026 })
        {
            var terrain = new TerrainField(seed);
            var spawn = WorldScene.FindSpawn(terrain);
            var world = new AncientWorld(terrain, spawn, seed);
            var copy = new AncientWorld(terrain, spawn, seed);
            terrain.Antiquities = world;
            Require(world.FirstTrail.Points.Count >= 14, $"seme {seed}: il sentiero iniziale è troppo corto");
            Require(world.FirstTrail.Points.SequenceEqual(copy.FirstTrail.Points), "sentiero iniziale non deterministico");
            // The joining points of the regions round the origin: every path must start and end on one of them.
            bool IsJoint(Vector2 p)
            {
                for (int z = -5; z <= 5; z++)
                for (int x = -5; x <= 5; x++)
                    if (world.Joint(x, z) == p) return true;
                return false;
            }
            // The introductory path joins the network at a joining point, or fades out where it cannot.
            if (world.FirstTrail.Reached)
                Require(IsJoint(world.FirstTrail.Points[0]) && IsJoint(world.FirstTrail.Points[^1]), $"seme {seed}: il sentiero iniziale non finisce su punti di giunzione");
            // No path stops short: at both ends its wear has faded away into the ground.
            void Fades(Trail trail, string which)
            {
                var (first, last) = (trail.Points[0], trail.Points[^1]);
                Require(trail.Wear(first.X, first.Y) < 0.15f && trail.Wear(last.X, last.Y) < 0.15f,
                    $"seme {seed}: {which} finisce di netto (usura {trail.Wear(first.X, first.Y):0.00} all'inizio, {trail.Wear(last.X, last.Y):0.00} alla fine)");
            }
            Fades(world.FirstTrail, "il sentiero iniziale");
            // No path goes back on itself (a step, then one nearly straight back: they bounced to and fro
            // where they were blocked, and the skeletons walking them stood on the spot).
            static int Reversals(Trail trail)
            {
                int back = 0;
                for (int i = 1; i + 1 < trail.Points.Count; i++)
                {
                    Vector2 a = trail.Points[i] - trail.Points[i - 1], b = trail.Points[i + 1] - trail.Points[i];
                    if (a.LengthSquared() > 1e-6f && b.LengthSquared() > 1e-6f && Vector2.Dot(Vector2.Normalize(a), Vector2.Normalize(b)) < MathF.Cos(2f)) back++;
                }
                return back;
            }
            int reversals = Reversals(world.FirstTrail), reversing = reversals > 0 ? 1 : 0;
            int paths = 0, clearings = 0, joints = 0, lonely = 0, lost = 0;
            var widths = new HashSet<int>();
            for (int z = -3; z <= 3; z++)
            for (int x = -3; x <= 3; x++)
            {
                Require(world.Joint(x, z) == copy.Joint(x, z), "un punto di giunzione dipende dall'ordine di visita");
                var here = world.TrailsIn(x, z);
                var again = copy.TrailsIn(x, z);
                if (world.HasJoint(x, z))
                {
                    Require(here.Count <= 3, $"seme {seed}, regione {x},{z}: {here.Count} sentieri al punto di giunzione, più di 3");
                    if (here.Count < 2 && here.All(t => t.Reached)) lonely++;
                    joints++;
                }
                else Require(here.All(t => !t.Reached), $"seme {seed}, regione {x},{z}: un sentiero completo senza punto di giunzione");
                for (int i = 0; i < here.Count; i++)
                {
                    var trail = here[i];
                    Require(trail.Points.SequenceEqual(again[i].Points), "sentiero diverso con lo stesso seme");
                    // It starts on a joining point; a whole path ends on one too, one that could not get there
                    // fades out instead (it is at least two points long).
                    Require(IsJoint(trail.Points[0]), $"seme {seed}: un sentiero non parte da un punto di giunzione");
                    if (trail.Reached) Require(IsJoint(trail.Points[^1]), $"seme {seed}: un sentiero completo non finisce su un punto di giunzione");
                    else lost++;
                    Require(trail.Points.Count >= (trail.Reached ? 14 : 2), "sentiero troppo corto");
                    // Never on water, nor by its shore (its wear reaches about 7 m), and only where there is grass.
                    foreach (var p in trail.Points)
                    {
                        Require(terrain.Height(p.X, p.Y) > TerrainField.WaterLevel + 2f, $"seme {seed}: un sentiero tocca l'acqua (quota {terrain.Height(p.X, p.Y):0.00}, punto {p.X:0.0},{p.Y:0.0})");
                        for (int k = 0; k < 8; k++)
                        {
                            var q = p + new Vector2(MathF.Cos(k * MathF.PI / 4f), MathF.Sin(k * MathF.PI / 4f)) * 8f;
                            Require(terrain.Height(q.X, q.Y) > TerrainField.WaterLevel + 0.5f, $"seme {seed}: un sentiero arriva fino all'acqua (punto {p.X:0.0},{p.Y:0.0})");
                        }
                        Require(GroundMaterials.GrassDensity(p.X, p.Y) > 0.5f, $"seme {seed}: un sentiero dove non c'è erba (densità {GroundMaterials.GrassDensity(p.X, p.Y):0.00}, punto {p.X:0},{p.Y:0})");
                    }
                    // No straight run across what lies between its points (a lake, say): every step is one step long.
                    for (int step = 1; step < trail.Points.Count; step++)
                        Require(Vector2.Distance(trail.Points[step], trail.Points[step - 1]) < 2.5f, $"seme {seed}: un sentiero attraversa un tratto senza punti (regione {x},{z})");
                    Fades(trail, "un sentiero della rete");
                    // Well inside a path (clear of its fading ends, 90 m) the earth is worn; a short one has no such place.
                    float total = 0f;
                    for (int step = 1; step < trail.Points.Count; step++) total += Vector2.Distance(trail.Points[step], trail.Points[step - 1]);
                    if (total >= 200f)
                    {
                        float run = 0f;
                        for (int step = 1; step < trail.Points.Count; step++)
                        {
                            run += Vector2.Distance(trail.Points[step], trail.Points[step - 1]);
                            if (run < 90f || total - run < 90f) continue;
                            Require(world.Wear(trail.Points[step].X, trail.Points[step].Y) > 0.8f, "il sentiero non consuma la terra dove passa");
                            break;
                        }
                    }
                    widths.Add((int)(trail.Width * 10f));
                    int back = Reversals(trail);
                    if (back > 0) { reversals += back; reversing++; }
                    paths++;
                }
                if (world.GroundAt(world.Joint(x, z).X, world.Joint(x, z).Y) is not null) clearings++;
            }
            Require(widths.Count >= 3, $"seme {seed}: sentieri tutti della stessa larghezza");
            Require(reversals == 0, $"seme {seed}: {reversing} sentieri tornano su se' stessi ({reversals} volte)");
            Console.WriteLine($"        seme {seed}: {joints} punti di giunzione su 49, {lonely} vicoli ciechi (un solo sentiero completo); {lost} tratti che sfumano; {paths} tratti; {clearings} radure; {reversing} sentieri tornano su se' stessi ({reversals} volte); primo a {world.FirstTrail.Points[0].X:0.0},{world.FirstTrail.Points[0].Y:0.0}");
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
            Require(swing.Started && swing.Heavy && swing.Cut != SwordCut.Stab && !swing.Charging, "rilascio non sferra il colpo forte");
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
        Require(slash.Started && slash.Power == 0f && !slash.Heavy, "clic breve perso fra fotogrammi");
        slash.Update(2f, false, false, true); Require(slash.Landed && !slash.Active, "fotogramma lungo perde impatto");
        slash.Update(2f, false, false, true); Require(!slash.Landed, "impatto ripetuto");
        slash.Update(0.1f, true, false, false);
        slash.Update(0.1f, true, false, true);
        Require(!slash.Active && !slash.Charging, "menu/cambio arma crea una carica dal mouse gia' premuto");
        slash.Update(0.01f, false, false, true);
        slash.Update(0.01f, true, false, true);
        Require(!slash.Charging && !slash.Started, "la barra compare subito alla pressione");
        slash.Update(SwordSwing.HoldToCharge - 0.02f, true, false, true);
        Require(!slash.Charging, "la barra compare prima di mezzo secondo");
        slash.Update(0.02f, true, false, true);
        Require(slash.Charging && !slash.Started && slash.Charge == 0f, "tenuta mezzo secondo la pressione non avvia la carica");
        slash.Update(SwordSwing.ChargeSeconds * 0.5f, true, false, true);
        Near(slash.Charge, 0.5f, 0.001f, "barra non proporzionale alla pressione");
        slash.Update(0f, false, false, true);
        Near(slash.Damage, 2f, 0.001f, "carica parziale non proporzionale");
        Require(!slash.Heavy, "mezza carica diventa un colpo massimo");
        slash.Update(2f, false, false, true); Require(slash.Landed && !slash.Active, "colpo caricato senza impatto");
        // Held less than HoldToCharge and let go: a light blow, no bar.
        var brief = new SwordSwing();
        brief.Update(0.01f, true, false, true);
        brief.Update(SwordSwing.HoldToCharge * 0.8f, true, false, true);
        Require(!brief.Charging, "barra prima di mezzo secondo");
        brief.Update(0.01f, false, false, true);
        Require(brief.Started && !brief.Heavy && brief.Power == 0f, "pressione breve senza colpo leggero");
        // The full charge's cut is any of the broad ones at random, never the same twice running.
        var heavies = new List<SwordCut>();
        for (int i = 0; i < 16; i++)
        {
            slash.Update(0.01f, true, false, true);
            slash.Update(SwordSwing.HoldToCharge, true, false, true);
            slash.Update(SwordSwing.ChargeSeconds + 0.1f, true, false, true);
            slash.Update(0.01f, false, false, true);
            Require(slash.Started && slash.Heavy, "carica piena senza colpo forte");
            heavies.Add(slash.Cut);
            slash.Update(3f, false, false, true); slash.Update(3f, false, false, true);
        }
        Require(heavies.Distinct().Count() >= 3 && heavies.Zip(heavies.Skip(1)).All(p => p.First != p.Second) && !heavies.Contains(SwordCut.Stab),
            $"colpi forti poco vari: {string.Join(",", heavies)}");
        Console.WriteLine($"        carica 0-100%, rilascio, clic laterale; colpi forti a caso ({string.Join(",", heavies.Take(6))}...); 144/60/20/10 Hz");
    }

    public static void SwordHitRhythm()
    {
        var swing = new SwordSwing();
        swing.Update(0f, false, true, true);
        Near(swing.Rate, SwordSwing.BaseRate, 0.001f, "primo colpo ancora lento");
        float firstDuration = swing.Duration; var first = swing.Cut;
        swing.Update(swing.ImpactSeconds, false, false, true);
        Require(swing.Landed, "manca il primo impatto");
        swing.ConfirmHit(); swing.ConfirmHit();
        Near(swing.Duration, firstDuration, 0.001f, "il bonus riavvia o taglia l'animazione corrente");
        swing.Update(SwordSwing.RestartAt * firstDuration - swing.ImpactSeconds + 0.01f, false, true, true);
        Require(swing.Started && !swing.Heavy && swing.Cut != first, "clic all'80% non riparte subito con un altro colpo");
        Near(swing.Rate, SwordSwing.HitRate, 0.001f, "colpo riuscito non accelera il secondo");
        // After a pause, a miss: the plain rate again.
        swing.Update(2f, false, false, true);
        swing.Update(1f, false, false, true);
        Require(!swing.Started && !swing.Active, "colpi fantasma senza clic");
        swing.Update(0f, false, true, true);
        Near(swing.Rate, SwordSwing.BaseRate, 0.001f, "colpo a vuoto conserva il bonus");

        var expired = new SwordSwing();
        expired.Update(0f, false, true, true);
        expired.Update(expired.ImpactSeconds, false, false, true); expired.ConfirmHit();
        expired.Update(SwordSwing.FollowUpSeconds + 0.1f, false, false, true);
        expired.Update(SwordSwing.ChainGap + 0.1f, false, false, true);
        expired.Update(0f, false, true, true);
        Near(expired.Rate, SwordSwing.BaseRate, 0.001f, "bonus permanente dopo lunga attesa");

        var cancel = new SwordSwing();
        cancel.Update(0f, false, true, true);
        cancel.Update(0.05f, false, true, true);
        cancel.Update(0f, true, false, false);
        cancel.Update(1f, true, false, true);
        Require(!cancel.Started && !cancel.Active && !cancel.Charging, "menu/focus conserva il clic in attesa");
        Console.WriteLine("        primo colpo a ritmo 1.2; il seguente 1.6; dopo una pausa di nuovo 1.2; bonus che scade");
    }

    public static void SwordQuickRestart()
    {
        foreach (float dt in new[] { 1f / 144f, 1f / 60f, 0.05f, 0.1f })
        {
            // A click past RestartAt of the stroke cuts it short and starts again from the top, in the same update.
            var late = new SwordSwing();
            late.Update(0f, false, true, true);
            while (late.Progress < SwordSwing.RestartAt) late.Update(dt, false, false, true);
            late.Update(dt, false, true, true);
            Require(late.Started && late.Progress == 0f && !late.Landed, $"clic all'80% non riavvia subito il colpo a dt={dt}");

            // A click earlier than that is kept: the stroke plays on to RestartAt, then the next starts.
            var early = new SwordSwing();
            early.Update(0f, false, true, true);
            early.Update(dt, false, true, true);
            Require(!early.Started, "un clic prima dell'80% interrompe subito il colpo");
            int starts = 0; float reached = 0f, firstDuration = early.Duration;
            for (float t = 0f; t < 3f && starts == 0; t += dt)
            {
                float before = early.Progress;
                early.Update(dt, false, false, true);
                if (early.Started) { starts++; reached = before + dt / firstDuration; }
            }
            Require(starts == 1 && reached >= SwordSwing.RestartAt - 1e-3f, $"un clic prima dell'80% perso o anticipato a dt={dt}");

            // Pressed during the stroke (early or late) and held: it charges once held long, and the full bar fells.
            foreach (float pressAt in new[] { 0.3f, 0.9f })
            {
                var hold = new SwordSwing();
                hold.Update(0f, false, true, true);
                while (hold.Progress < pressAt) hold.Update(dt, false, false, true);
                bool pressedNow = true; int lightStarts = 0;
                for (float t = 0f; t < 3f && !hold.Charging; t += dt)
                {
                    hold.Update(dt, true, pressedNow, true); pressedNow = false;
                    if (hold.Started) lightStarts++;
                }
                // (Not yet held long at RestartAt, it is first a light blow, then the charge.)
                Require(hold.Charging && lightStarts <= 1, $"tenere premuto durante il colpo ({pressAt:0.0}) non carica a dt={dt}");
                for (float t = 0f; t < SwordSwing.ChargeSeconds + dt; t += dt) hold.Update(dt, true, false, true);
                hold.Update(dt, false, false, true);
                Require(hold.Started && hold.Heavy, $"carica dal colpo precedente senza colpo forte a dt={dt}");
            }

            // Clicking on and on: a steady flow of quick blows, one every RestartAt of a stroke, assorted.
            var spam = new SwordSwing(); int landed = 0, started = 0;
            var cuts = new List<SwordCut>();
            for (float s = 0f; s < 3f; s += dt)
            {
                bool click = (int)(s / 0.05f) != (int)((s - dt) / 0.05f) || s == 0f;
                spam.Update(dt, false, click, true);
                if (spam.Started) { started++; cuts.Add(spam.Cut); }
                if (spam.Landed) landed++;
                Require(!(spam.Started && spam.Landed), "raffica con due impatti in un fotogramma");
            }
            float least = SwordSwing.RestartAt * 0.7f / SwordSwing.HitRate, most = SwordSwing.RestartAt * 1f / SwordSwing.HitRate + dt;
            Require(started <= (int)(3f / least) + 1 && started >= (int)(3f / (most + dt)) && landed >= started - 1, $"raffica: {started} colpi, {landed} impatti a dt={dt}");
            Require(cuts.Distinct().Count() >= 3 && cuts.Zip(cuts.Skip(1)).All(p => p.First != p.Second), $"raffica poco assortita: {string.Join(",", cuts)}");
            if (dt == 1f / 60f) Console.WriteLine($"        raffica a 60 Hz: {started} colpi in 3 s ({string.Join(",", cuts.Take(8))}...)");
        }
        Console.WriteLine("        clic durante il colpo: tenuto e sferrato all'80%; raffica continua e assortita; tenuto premuto carica; 144/60/20/10 Hz");
    }

    public static void SwordChain()
    {
        foreach (float dt in new[] { 1f / 144f, 1f / 60f, 0.05f })
        {
            // Restarts are assorted at random, never the same twice running, quick; each impact before RestartAt.
            var swing = new SwordSwing();
            swing.Update(0f, false, true, true);
            var seen = new List<SwordCut> { swing.Cut };
            for (int i = 0; i < 16; i++)
            {
                Require(swing.ImpactSeconds / swing.Duration < SwordSwing.RestartAt - 0.05f, $"{swing.Cut}: impatto dopo l'80%");
                while (swing.Progress < SwordSwing.RestartAt) swing.Update(dt, false, false, true);
                swing.Update(dt, false, true, true);
                Require(swing.Started && !swing.Heavy && swing.Rate == SwordSwing.HitRate, "colpo seguente perso o lento");
                seen.Add(swing.Cut);
            }
            Require(seen.Distinct().Count() == 4 && seen.Zip(seen.Skip(1)).All(p => p.First != p.Second) && !seen.Contains(SwordCut.Overhead),
                $"colpi poco assortiti: {string.Join(",", seen)} a dt={dt}");
            // Soon after a stroke ends, still quick; after a pause, the plain rate.
            while (swing.Active) swing.Update(dt, false, false, true);
            swing.Update(dt, false, true, true);
            Require(swing.Rate == SwordSwing.HitRate, "clic subito dopo la fine non prosegue rapido");
            while (swing.Active) swing.Update(dt, false, false, true);
            for (float t = 0f; t < 1f; t += dt) swing.Update(dt, false, false, true);
            swing.Update(dt, false, true, true);
            Require(swing.Rate == SwordSwing.BaseRate, "dopo una pausa il colpo resta rapido");
        }
        Console.WriteLine("        colpi a caso fra orizzontale, rovescio, affondo e diagonale, mai uguali di fila; rapidi in sequenza; 144/60/20 Hz");
    }

    public static void GuardAndFlank()
    {
        var terrain = new TerrainField(1337); var spawn = WorldScene.FindSpawn(terrain);
        var player = new Vector3(spawn.X, terrain.Height(spawn.X, spawn.Y), spawn.Y);
        using var trees = new TreeField(terrain, 1337);
        var ground = new Ground(terrain, new Blocks(terrain));
        // With no guard, the one in front hurts.
        var open = new Skeletons(terrain, ground, trees, 1337) { Rising = false };
        open.Summon(Skeletons.Kind.Warrior, player + Vector3.UnitX * 1.2f, spawn).State = Skeletons.State.Chasing;
        float hurt = 0f; Vector2 shoved = Vector2.Zero;
        for (float t = 0f; t < 3f && hurt == 0f; t += 0.02f) { hurt += open.Update(player, true, true, 0.02f); shoved += open.PlayerShove; }
        Require(hurt > 0f, "senza parata il colpo non ferisce");
        Require(MathF.Abs(shoved.Length() - Skeletons.HitShove) < 0.01f && shoved.X < -0.9f * Skeletons.HitShove, $"il colpo non spinge indietro: {shoved}");
        // The shove carries the body back about that far, slowing down.
        var body = new Player { Position = player };
        body.Update(ground, 0f, Vector2.Zero, false, false, false);
        var before = body.Position;
        body.Shove(shoved, shoved.Length());
        for (int i = 0; i < 90; i++) body.Update(ground, 1f / 60f, Vector2.Zero, false, false, false);
        float went = Vector2.Distance(new(body.Position.X, body.Position.Z), new(before.X, before.Z));
        Require(went > 0.75f * Skeletons.HitShove && went < 1.1f * Skeletons.HitShove && body.Position.X < before.X, $"spinta del corpo: {went:0.00} m");

        // On guard facing it, its blows are parried; held on, another goes round behind and strikes there.
        var skeletons = new Skeletons(terrain, ground, trees, 1337) { Rising = false, Guarding = true, GuardFacing = 0f };
        var front = skeletons.Summon(Skeletons.Kind.Warrior, player + Vector3.UnitX * 1.2f, spawn);
        var other = skeletons.Summon(Skeletons.Kind.Rogue, player + Vector3.UnitZ * 5f, spawn);
        front.State = other.State = Skeletons.State.Chasing;
        float frontHurt = 0f, behindHurt = 0f, flankedAt = -1f, struckAt = -1f, parryShove = 0f;
        for (float t = 0f; t < 10f && behindHurt == 0f; t += 0.02f)
        {
            int touches = front.Touches;
            float damage = skeletons.Update(player, true, true, 0.02f);
            if (front.Touches != touches) frontHurt += damage;
            if (damage == 0f) parryShove = MathF.Max(parryShove, skeletons.PlayerShove.Length());
            else if (damage > 0f)
            {
                behindHurt += damage; struckAt = t;
                Require(other.Position.X < player.X, "il colpo che passa non viene da dietro");
            }
            if (flankedAt < 0f && skeletons.Flanker == other) flankedAt = t;
            Require(skeletons.Flanker is null || t >= Skeletons.GuardPatience - 0.03f, "aggirata prima del tempo");
        }
        Require(skeletons.Parries >= 1 && frontHurt == 0f, $"parata: {skeletons.Parries} colpi parati, {frontHurt} danni davanti");
        Require(MathF.Abs(parryShove - Skeletons.ParryShove) < 0.01f, $"la parata non spinge un poco indietro: {parryShove:0.00}");
        Require(flankedAt >= 0f && behindHurt > 0f, "in parata a lungo nessuno arriva da dietro");
        // Lowering the guard, the one behind goes back to waiting.
        skeletons.Guarding = false;
        skeletons.Update(player, true, true, 0.02f);
        Require(skeletons.Flanker is null, "abbassata la guardia l'aggiramento continua");
        Console.WriteLine($"        colpo subito: spinta di {went:0.00} m; {skeletons.Parries} colpi parati davanti (spinta {Skeletons.ParryShove} m); dopo {flankedAt:0.0} s uno gira alle spalle e colpisce a {struckAt:0.0} s");
    }

    public static void SkeletonTricks()
    {
        var terrain = new TerrainField(1337); var spawn = WorldScene.FindSpawn(terrain);
        var player = new Vector3(spawn.X, terrain.Height(spawn.X, spawn.Y), spawn.Y);
        using var trees = new TreeField(terrain, 1337);
        var ground = new Ground(terrain, new Blocks(terrain));
        var skeletons = new Skeletons(terrain, ground, trees, 1337) { Rising = false };
        var foe = skeletons.Summon(Skeletons.Kind.Warrior, player + Vector3.UnitX * 1.4f, spawn);
        foe.State = Skeletons.State.Chasing; foe.Heading = MathF.PI;
        // Swung at, now and then it guards and now and then it dodges.
        int guards = 0, dodges = 0, swings = 0;
        bool halved = false, fullBehind = false, broken = false, missed = false;
        for (; swings < 80 && (guards < 2 || dodges < 1); swings++)
        {
            foe.Position = player + Vector3.UnitX * 1.4f; foe.Heading = MathF.PI; foe.State = Skeletons.State.Chasing;
            foe.Health = Skeletons.Health;
            skeletons.PlayerSwings(player, 0f);
            if (foe.State == Skeletons.State.Guarding)
            {
                guards++;
                float before = foe.Health;
                Require(skeletons.Strike(player, 0f, 2.3f) && skeletons.LastBlocked, "la parata non prende il colpo");
                Near(before - foe.Health, Skeletons.BlockedShare, 0.001f, "la parata non dimezza il danno");
                Require(foe.State == Skeletons.State.Guarding && foe.Blocks == guards * 2 - 1, "la parata cede a un colpo leggero");
                halved = true;
                // A heavy blow breaks it, still halved.
                before = foe.Health;
                Require(skeletons.Strike(player, 0f, 2.3f, 3f, 1f) && skeletons.LastBlocked && foe.State == Skeletons.State.Staggered, "il colpo forte non rompe la parata");
                Near(before - foe.Health, 1.5f, 0.001f, "il colpo forte parato non e' dimezzato");
                broken = true;
                // From behind there is no guard.
                foe.Position = player + Vector3.UnitX * 1.4f; foe.State = Skeletons.State.Guarding; foe.Heading = 0f;
                before = foe.Health;
                Require(skeletons.Strike(player, 0f, 2.3f) && !skeletons.LastBlocked && before - foe.Health == 1f, "parato anche da dietro");
                fullBehind = true;
            }
            else if (foe.State == Skeletons.State.Dodging)
            {
                dodges++;
                Require(!skeletons.Strike(player, 0f, 2.3f), "colpito mentre schiva");
                var from = foe.Position;
                for (int i = 0; i < 60; i++) skeletons.Update(player, true, true, 0.01f);
                Require(Vector2.Distance(new(foe.Position.X, foe.Position.Z), new(from.X, from.Z)) > 1.2f, "la schivata non sposta");
                missed = true;
            }
            for (int i = 0; i < 160; i++) skeletons.Update(player + Vector3.UnitY * 50f, false, true, 0.01f); // (time for the next reaction)
        }
        Require(halved && broken && fullBehind && missed, $"parate {guards}, schivate {dodges} su {swings} fendenti");
        skeletons.Clear();

        // Coming from afar, the attacker sometimes takes the player's side or back.
        int flanks = 0, tries = 0;
        for (; tries < 30; tries++)
        {
            var s = skeletons.Summon(Skeletons.Kind.Rogue, player + Vector3.UnitX * 7f, spawn);
            s.State = Skeletons.State.Chasing;
            skeletons.PlayerFacing = 0f; // (facing it)
            for (int i = 0; i < 800 && s.Attacks == 0; i++) skeletons.Update(player, true, true, 0.01f);
            Require(s.Attacks == 1, "l'attaccante non arriva mai a colpire");
            float from = MathF.Atan2(s.Position.Z - player.Z, s.Position.X - player.X);
            if (MathF.Abs(from) > 1f) flanks++;
            skeletons.Clear();
        }
        Require(flanks >= 4 && flanks <= 20, $"aggiramenti: {flanks} su {tries}");
        Console.WriteLine($"        su {swings} fendenti {guards} parate (danno dimezzato, il colpo forte la rompe, da dietro nulla) e {dodges} schivate; {flanks} attacchi su {tries} di fianco o alle spalle");
    }

    public static void BowAndArrows()
    {
        // Held, the bow draws over a second from the press while it takes the pose; let go, the arrow
        // goes, as fast and hard as it was drawn.
        var bow = new BowDraw();
        bow.Update(0.01f, true, true);
        Require(bow.Started && bow.Drawing, "tenere premuto non tende l'arco");
        // (Minecraft's draw: (t² + 2t) / 3, fast at first.)
        static float Drawn(float t) => (t * t + 2f * t) / 3f;
        bow.Update(0.29f, true, true);
        Near(bow.Tension, Drawn(0.29f), 0.005f, "la tensione non cresce subito dalla pressione");
        bow.Update(0.4f, true, true);
        Near(bow.Tension, Drawn(0.69f), 0.005f, "la tensione non cresce come quella di Minecraft");
        bow.Update(0.01f, false, true);
        Require(bow.Loosed && !bow.Drawing && MathF.Abs(bow.Power - Drawn(0.7f)) < 0.005f && MathF.Abs(bow.ArrowSpeed - BowDraw.FastestArrow * bow.Power) < 0.01f, "rilasciare non scocca");
        // As in Minecraft, the next is drawn at once, with no time to nock it.
        bow.Update(0.01f, true, true);
        Require(bow.Started && bow.Drawing, "dopo un tiro non si ritende subito");
        bow.Update(BowDraw.FullSeconds + 0.5f, true, true);
        bow.Update(0.01f, false, true);
        Require(bow.Loosed && bow.Power == 1f && bow.Damage == 3f, "la tensione piena non da' il tiro pieno");
        // Held on past the full draw, the extra draw grows to ExtraSpeed × the full speed (twice the
        // longest shot), and no further; under the full draw there is none.
        bow.Update(0.01f, true, true);
        bow.Update(BowDraw.FullSeconds + BowDraw.ExtraSeconds * 0.5f, true, true);
        Near(bow.Extra, 0.5f, 0.02f, "l'extra forza non cresce oltre la tensione piena");
        bow.Update(BowDraw.ExtraSeconds, true, true);
        bow.Update(0.01f, false, true);
        Require(bow.Loosed && bow.ExtraPower == 1f && MathF.Abs(bow.ArrowSpeed - BowDraw.FastestArrow * BowDraw.ExtraSpeed) < 0.01f && bow.Damage == 3f, $"l'extra forza piena non da' la velocita' giusta: {bow.ArrowSpeed:0.0}");
        bow.Update(0.01f, true, true);
        bow.Update(0.9f, true, true);
        Require(bow.Extra == 0f, "c'e' extra forza prima della tensione piena");
        bow.Update(0.01f, false, true);
        Require(bow.ExtraPower == 0f, "un tiro sotto la tensione piena ha extra forza");
        // A mere click, under a tenth drawn (Minecraft's least): nothing goes.
        bow.Update(0.01f, true, true);
        bow.Update(0.05f, true, true);
        bow.Update(0.01f, false, true);
        Require(!bow.Loosed && !bow.Drawing, "un clic brevissimo scocca la freccia o lascia l'arco teso");
        // Let go any time past it, before the drawing's gesture is over too, it goes as drawn so far.
        bow.Update(0.01f, true, true);
        bow.Update(0.2f, true, true);
        bow.Update(0.01f, false, true);
        Require(bow.Loosed && 0.21f < BowDraw.PoseSeconds && MathF.Abs(bow.Power - Drawn(0.21f)) < 0.005f, $"prima della fine della posa non scocca come in Minecraft: {bow.Power:0.00}");
        // In the sight the bow is up already: no pose, the tension grows from the press, and it must still be drawn.
        bow.Update(0.01f, false, true, drawn: true);
        bow.Update(0.01f, true, true, drawn: true);
        Require(bow.Started && !bow.Loosed && bow.Tension < 0.02f, "nel mirino il clic scocca come una pistola");
        bow.Update(0.5f, true, true, drawn: true);
        Near(bow.Tension, Drawn(0.5f), 0.005f, "nel mirino la tensione non cresce subito");
        bow.Update(0.01f, false, true, drawn: true);
        Require(bow.Loosed && MathF.Abs(bow.Power - Drawn(0.51f)) < 0.005f, "nel mirino rilasciare non scocca con la tensione raggiunta");
        bow.Update(0.01f, true, false);
        bow.Update(0.5f, true, true);
        Require(!bow.Drawing, "un tasto gia' premuto prendendo l'arco lo tende");

        var terrain = new TerrainField(1337); var spawn = WorldScene.FindSpawn(terrain);
        var ground = new Ground(terrain, new Blocks(terrain));
        using var trees = new TreeField(terrain, 1337);
        var skeletons = new Skeletons(terrain, ground, trees, 1337) { Rising = false };
        var player = new Vector3(spawn.X, terrain.Height(spawn.X, spawn.Y), spawn.Y);
        // An arrow aimed at a skeleton 15 m off reaches it, gravity allowed for, and wounds it as the sword does.
        var arrows = new Arrows();
        Skeletons.Skeleton Target(float heading)
        {
            var at = new Vector2(spawn.X + 15f, spawn.Y);
            var foe = skeletons.Summon(Skeletons.Kind.Warrior, new Vector3(at.X, terrain.Height(at.X, at.Y), at.Y), at);
            foe.State = Skeletons.State.Idle; foe.Aware = false; foe.Heading = heading;
            return foe;
        }
        // A hard shot goes to the cross; a weak one along the look too, falling short: neither ever over the line to the cross.
        float highest = 0f, highestHard = 0f;
        foreach (float speed in new[] { BowDraw.FastestArrow, BowDraw.SlowestArrow })
        {
            var foe = Target(0f);
            arrows = new Arrows();
            var from = player + new Vector3(0f, 1.1f, 0f);
            var aim = foe.Position + new Vector3(0f, 1.5f, 0f); // (at the head: at 15 m it comes down half a metre or more)
            arrows.Loose(from, Arrows.Aim(from, aim, speed), 1f, 0f);
            var flying = new List<ArrowView>();
            for (int i = 0; i < 300 && arrows.Hits.Count == 0 && arrows.Count > 0; i++)
            {
                arrows.Update(1f / 60f, ground, trees, null, skeletons, null);
                arrows.Collect(flying);
                foreach (var v in flying)
                {
                    float along = Math.Clamp((v.Position.X - from.X) / (aim.X - from.X), 0f, 1f);
                    float over = v.Position.Y - float.Lerp(from.Y, aim.Y, along);
                    if (speed == BowDraw.SlowestArrow) highest = MathF.Max(highest, over); else highestHard = MathF.Max(highestHard, over);
                }
                if (flying.All(v => v.Stuck)) break;
            }
            if (speed == BowDraw.FastestArrow)
            {
                Require(arrows.Hits.Count == 1 && arrows.Hits[0].Struck == foe && foe.Health == Skeletons.Health - 1f && foe.Aware,
                    "la freccia scoccata forte non colpisce lo scheletro a 15 m");
                Require(arrows.Count == 1 && arrows.Quiver == Arrows.QuiverSize - 1, "la freccia che colpisce non resta da raccogliere");
                for (int i = 0; i < 180; i++) arrows.Update(1f / 60f, ground, trees, null, skeletons, null);
                arrows.Collect(flying);
                Require(flying.Count == 1 && flying[0].Stuck && foe.Health == Skeletons.Health - 1f, "la freccia che ha colpito non cade a terra (o colpisce ancora)");
            }
            else Require(highest < 0.01f, $"la freccia debole vola in alto: {highest:0.00} m sopra la linea di mira");
            if (speed == BowDraw.FastestArrow) Require(highestHard < 0.01f, $"la freccia forte sale sopra la linea della croce: {highestHard:0.00} m");
            skeletons.Clear();
        }
        // On guard facing it, the arrow does half.
        var guard = Target(MathF.PI);
        guard.State = Skeletons.State.Guarding; guard.GuardFor = 10f;
        arrows = new Arrows();
        var bowAt = player + new Vector3(0f, 1.1f, 0f);
        arrows.Loose(bowAt, Arrows.Aim(bowAt, guard.Position + new Vector3(0f, 1.5f, 0f), BowDraw.FastestArrow), 1f, 0f);
        for (int i = 0; i < 300 && arrows.Hits.Count == 0; i++) arrows.Update(1f / 60f, ground, trees, null, skeletons, null);
        Require(arrows.Hits.Count == 1 && arrows.Hits[0].Blocked && guard.Health == Skeletons.Health - Skeletons.BlockedShare, "la parata non dimezza la freccia");
        skeletons.Clear();
        // The aid, when it comes: an arrow aimed half a metre aside a skeleton 15 m off is drawn into it;
        // without it, it misses; aimed a metre and a half aside, never.
        foreach (var (aided, aside, hits) in new[] { (false, 0.55f, false), (true, 0.55f, true), (true, 1.5f, false) })
        {
            var foe = Target(0f);
            arrows = new Arrows();
            arrows.Loose(bowAt, Arrows.Aim(bowAt, foe.Position + new Vector3(0f, 1f, aside), BowDraw.FastestArrow), 1f, 1f, aided);
            for (int i = 0; i < 120 && arrows.Hits.Count == 0; i++) arrows.Update(1f / 60f, ground, trees, null, skeletons, null);
            Require((arrows.Hits.Count == 1) == hits, $"aiuto alla mira {(aided ? "attivo" : "spento")} a {aside} m: {(arrows.Hits.Count == 1 ? "colpisce" : "manca")}");
            skeletons.Clear();
        }
        // It comes for about one shot in two drawn at least halfway, never for a weak one.
        int aidedShots = Enumerable.Range(1, 100).Count(id => Arrows.Aids(id, 1f));
        Require(aidedShots > 35 && aidedShots < 65 && !Enumerable.Range(1, 100).Any(id => Arrows.Aids(id, 0.4f)),
            $"l'aiuto alla mira arriva in {aidedShots} tiri pieni su 100, o anche ai deboli");
        // Into the ground it sticks, and stays; passing by, it comes back to the quiver.
        var down = new Vector3(spawn.X + 8f, terrain.Height(spawn.X + 8f, spawn.Y), spawn.Y);
        arrows = new Arrows();
        arrows.Loose(bowAt, Arrows.Aim(bowAt, down, 30f), 1f, 0f);
        for (int i = 0; i < 120; i++) arrows.Update(1f / 60f, ground, trees, null, skeletons, null);
        var views = new List<ArrowView>(); arrows.Collect(views);
        float fledFar = 0f;
        // (Loosed straight at it, gravity brings it down a little short: aimed low across the ground, 1.7 m at 8 m.)
        Require(views.Count == 1 && views[0].Stuck && views[0].Position.X < down.X && Vector2.Distance(new(views[0].Position.X, views[0].Position.Z), new(down.X, down.Z)) < 2.5f,
            $"la freccia non si pianta dove si mirava: {Vector2.Distance(new(views[0].Position.X, views[0].Position.Z), new(down.X, down.Z)):0.00} m");
        for (int i = 0; i < 60; i++) arrows.Update(1f, ground, trees, null, skeletons, player + new Vector3(0f, 0.7f, 0f));
        Require(arrows.Count == 1 && arrows.Quiver == Arrows.QuiverSize - 1, "la freccia piantata sparisce o torna da lontano");
        var by = views[0].Position with { Y = down.Y } + new Vector3(1.5f, 0.7f, 0f);
        for (int i = 0; i < 60 && arrows.Count > 0; i++) arrows.Update(1f / 60f, ground, trees, null, skeletons, by);
        Require(arrows.Count == 0 && arrows.Quiver == Arrows.QuiverSize, "passandoci vicino la freccia non torna nella faretra");
        // Loosed at full draw 35 degrees up, an arrow comes down some 90 m off (Minecraft's some 125 blocks, on our scale).
        arrows = new Arrows();
        arrows.Loose(bowAt, new Vector3(MathF.Cos(0.61f), MathF.Sin(0.61f), 0f) * BowDraw.FastestArrow, 1f, 0f);
        for (int i = 0; i < 600 && arrows.Count > 0; i++) { arrows.Update(1f / 60f, ground, trees, null, skeletons, null); arrows.Collect(views); if (views[0].Stuck) break; }
        float carried = views[0].Position.X - bowAt.X;
        Require(views[0].Stuck && carried > 70f && carried < 100f, $"il tiro pieno a 35 gradi va a {carried:0} m");
        // With all the extra draw, the same shot goes about twice as far.
        arrows = new Arrows();
        arrows.Loose(bowAt, new Vector3(MathF.Cos(0.61f), MathF.Sin(0.61f), 0f) * BowDraw.FastestArrow * BowDraw.ExtraSpeed, 1f, 0f);
        for (int i = 0; i < 1200 && arrows.Count > 0; i++) { arrows.Update(1f / 60f, ground, trees, null, skeletons, null); arrows.Collect(views); if (views[0].Stuck) break; }
        float extraCarried = views[0].Position.X - bowAt.X;
        Require(views[0].Stuck && extraCarried > 1.7f * carried && extraCarried < 2.3f * carried, $"l'extra forza piena a 35 gradi va a {extraCarried:0} m (il tiro pieno {carried:0})");
        // The draw matters (Minecraft's arrows, on our scale): loosed level in the air, a full shot has
        // fallen a little at 10 m, one loosed as soon as the pose much more, and gravity holds it from the first moment.
        float DropAt(float power, float across)
        {
            var high = bowAt + new Vector3(0f, 50f, 0f); // (over everything: only the fall counts)
            var flier = new Arrows();
            flier.Loose(high, Vector3.UnitX * MathF.Max(BowDraw.SlowestArrow, BowDraw.FastestArrow * power), 1f, power, aided: false);
            var seen = new List<ArrowView>();
            for (int i = 0; i < 1200; i++)
            {
                flier.Update(1f / 240f, ground, trees, null, skeletons, null); flier.Collect(seen);
                if (seen[0].Position.X - high.X >= across) return high.Y - seen[0].Position.Y;
            }
            return float.MaxValue;
        }
        float posed = (BowDraw.PoseSeconds * BowDraw.PoseSeconds + 2f * BowDraw.PoseSeconds) / 3f;
        float fullAt10 = DropAt(1f, 10f), fullAt3 = DropAt(1f, 3f), posedAt10 = DropAt(posed, 10f), fullAt20 = DropAt(1f, 20f);
        Require(fullAt3 > 0.02f && fullAt10 > 0.2f && fullAt10 < 0.8f && fullAt20 > 1.2f && posedAt10 > 3f * fullAt10,
            $"la forza non conta: tiro pieno cala {fullAt3:0.00} m a 3 m, {fullAt10:0.00} a 10, {fullAt20:0.00} a 20; appena in posa {posedAt10:0.00} a 10");
        // Loosed level from the hand, as soon as the pose: down within some 10 m.
        arrows = new Arrows();
        arrows.Loose(bowAt, Vector3.UnitX * BowDraw.FastestArrow * posed, 1f, posed);
        for (int i = 0; i < 600 && arrows.Count > 0; i++) { arrows.Update(1f / 60f, ground, trees, null, skeletons, null); arrows.Collect(views); if (views[0].Stuck) break; }
        float gentle = views[0].Position.X - bowAt.X;
        Require(views[0].Stuck && gentle > 3f && gentle < 14f, $"il tiro appena in posa, in piano, va a {gentle:0.0} m");
        // A shot is a little off its line, as a bow's are: some centimetres at 15 m, the same each time for an arrow.
        float scatter = 0f;
        for (int id = 1; id <= 200; id++) scatter += Vector3.Distance(Vector3.Normalize(Arrows.Scattered(Vector3.UnitX * 30f, id)), Vector3.UnitX) * 15f;
        scatter /= 200f;
        Require(scatter > 0.05f && scatter < 0.25f && Arrows.Scattered(Vector3.UnitX, 7) == Arrows.Scattered(Vector3.UnitX, 7), $"la dispersione dei tiri e' {scatter:0.00} m a 15 m");
        arrows = new Arrows();
        // Into a trunk and into a block they stick where they meet them.
        using (var grove = new TreeField(terrain, 1337))
        {
            while (!grove.Ready) { grove.Update(player); Thread.Sleep(5); }
            var tree = grove.All.Where(t => TreeModels.TrunkRadius(t.Variant) * t.Scale > 0.05f)
                .MinBy(t => Vector2.Distance(new(t.Position.X, t.Position.Z), spawn));
            float r = TreeModels.TrunkRadius(tree.Variant) * tree.Scale;
            var shotFrom = tree.Position + new Vector3(-6f, 1f, 0.05f);
            arrows = new Arrows();
            arrows.Loose(shotFrom, Vector3.UnitX * BowDraw.FastestArrow, 1f, 0f);
            for (int i = 0; i < 120; i++) arrows.Update(1f / 60f, ground, grove, null, skeletons, null);
            arrows.Collect(views);
            Require(views.Count == 1 && views[0].Stuck && Vector2.Distance(new(views[0].Position.X, views[0].Position.Z), new(tree.Position.X, tree.Position.Z)) < r + 0.2f
                && views[0].Position.Y > tree.Position.Y + 0.5f, "la freccia non si pianta nel tronco");
            // Up close, shot hard up the trunk from the hand, it sticks up there, not at the foot.
            {
                var axis = TreeModels.TrunkAxis(tree.Variant);
                var local = axis[axis.Length / 2].At * tree.Scale;
                float tc = MathF.Cos(tree.Yaw), ts = MathF.Sin(tree.Yaw);
                var high = tree.Position + new Vector3(tc * local.X - ts * local.Z, local.Y, ts * local.X + tc * local.Z);
                var hand = high with { Y = tree.Position.Y + 0.7f } - Vector3.UnitX * (r + 0.4f);
                arrows = new Arrows();
                arrows.Loose(hand, Arrows.Aim(hand, high, BowDraw.FastestArrow), 1f, 1f);
                for (int i = 0; i < 120; i++) arrows.Update(1f / 60f, ground, grove, null, skeletons, null);
                arrows.Collect(views);
                Require(high.Y > tree.Position.Y + 1.5f && views.Count == 1 && views[0].Stuck && views[0].Position.Y - tree.Position.Y > 0.7f * (high.Y - tree.Position.Y),
                    $"a bruciapelo verso {high.Y - tree.Position.Y:0.0} m del tronco la freccia si pianta a {(views.Count > 0 ? views[0].Position.Y - tree.Position.Y : 0):0.0} m");
            }
            // Nor through a leaning palm's trunk high up, however hard: it is met where it is drawn.
            int palmsTried = 0;
            foreach (var palm in grove.All.Where(t => TreeModels.TrunkAxis(t.Variant) is { Length: > 2 } axis && MathF.Abs(axis[^1].At.X) > 1f)
                .OrderBy(t => Vector2.Distance(new(t.Position.X, t.Position.Z), spawn)).Take(6))
            {
                var axis = TreeModels.TrunkAxis(palm.Variant);
                var local = axis[axis.Length * 2 / 3].At * palm.Scale;
                float pc = MathF.Cos(palm.Yaw), ps = MathF.Sin(palm.Yaw);
                var aimAt = palm.Position + new Vector3(pc * local.X - ps * local.Z, local.Y, ps * local.X + pc * local.Z);
                foreach (var way in new[] { Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitX })
                {
                    arrows = new Arrows();
                    arrows.Loose(aimAt - way * 6f, way * BowDraw.FastestArrow, 1f, 0f);
                    for (int i = 0; i < 60; i++) arrows.Update(1f / 60f, ground, grove, null, skeletons, null);
                    arrows.Collect(views);
                    Require(views.Count == 1 && views[0].Stuck && Vector3.Distance(views[0].Position, aimAt) < 0.6f,
                        $"la freccia attraversa il tronco della palma a {local.Y:0.0} m: {(views.Count > 0 ? Vector3.Distance(views[0].Position, aimAt) : -1):0.0} m dal tronco");
                }
                palmsTried++;
            }
            Require(palmsTried > 0, "nessuna palma inclinata vicino alla partenza per la prova");
        }
        var wall = new Blocks(terrain);
        int wx = (int)MathF.Floor(spawn.X) + 5, wz = (int)MathF.Floor(spawn.Y);
        var brick = new BlockPos(wx, (int)MathF.Floor(terrain.Height(wx + 0.5f, wz + 0.5f) / Blocks.Step) + 2, wz);
        wall.Add(brick, Resource.Stone);
        var atBlock = new Vector3(wx - 4f, brick.Y * Blocks.Step + Blocks.Size / 2f, wz + 0.5f);
        arrows = new Arrows();
        arrows.Loose(atBlock, Vector3.UnitX * BowDraw.FastestArrow, 1f, 0f);
        for (int i = 0; i < 120; i++) arrows.Update(1f / 60f, ground, trees, wall, skeletons, null);
        arrows.Collect(views);
        Require(views.Count == 1 && views[0].Stuck && MathF.Abs(views[0].Position.X - wx) < 0.3f, $"la freccia non si pianta nel blocco: {(views.Count > 0 ? views[0].Position.X - wx : 0):0.00}");
        // Into a pig it sticks and stays, and the pig bolts farther than from the player's feet; a rabbit as a pig.
        string startled = "";
        foreach (var kind in new[] { Pigs.Pig, Pigs.Rabbit })
        {
            var pigs = new Pigs(terrain, ground, 1337, kind);
            Vector2? home = null;
            for (int z = -3; z <= 3 && home is null; z++)
            for (int x = -3; x <= 3 && home is null; x++)
                if (pigs.HerdAt((int)MathF.Floor(spawn.X / Pigs.Cell) + x, (int)MathF.Floor(spawn.Y / Pigs.Cell) + z, out var h, out _)) home = h;
            Require(home is not null, "nessun branco di maialini vicino alla partenza per la prova");
            var watcher = new Vector3(home!.Value.X + 30f, terrain.Height(home.Value.X + 30f, home.Value.Y), home.Value.Y);
            for (int i = 0; i < 40; i++) pigs.Update(watcher, 1f / 60f);
            Require(pigs.All.Count > 0, "il branco di maialini non si sveglia");
            var target = pigs.All[0];
            var middle = target.Position + new Vector3(0f, 0.75f * target.Scale, 0f);
            arrows = new Arrows();
            arrows.Loose(middle - Vector3.UnitX * 5f, Vector3.UnitX * BowDraw.FastestArrow, 1f, 0f);
            for (int i = 0; i < 30 && arrows.PigsStruck == 0; i++) { pigs.Update(watcher, 1f / 60f); arrows.Update(1f / 60f, ground, trees, null, skeletons, null, [pigs]); }
            Require(arrows.PigsStruck == 1, $"la freccia non colpisce il {(kind == Pigs.Pig ? "maialino" : "coniglio")}");
            var start = new Vector2(target.Position.X, target.Position.Z);
            float hopped = 0f, slipped = 0f, turned = 0f;
            Vector3? tipOnModel = null, tailOnModel = null;
            for (int i = 0; i < 360; i++)
            {
                pigs.Update(watcher, 1f / 60f); arrows.Update(1f / 60f, ground, trees, null, skeletons, null, [pigs]);
                if (pigs.Find(target.Id) is not { } bucking) continue;
                hopped = MathF.Max(hopped, bucking.Hop);
                // Seen on the model as drawn (scale, turn, then the buck about the front feet), the
                // arrow stays put however the pig turns, hops and tilts.
                Matrix4x4.Invert(KenneyPetRenderer.Placed(bucking.Position, bucking.Heading, bucking.Scale, bucking.Tilt, bucking.Hop), out var toModel);
                arrows.Collect(views);
                if (views.Count != 1 || !views[0].Stuck) continue;
                var tip = Vector3.Transform(views[0].Position + views[0].Direction * 0.3f, toModel);
                var tail = Vector3.Transform(views[0].Position - views[0].Direction * 0.3f, toModel);
                tipOnModel ??= tip; tailOnModel ??= tail;
                slipped = MathF.Max(slipped, MathF.Max(Vector3.Distance(tip, tipOnModel.Value), Vector3.Distance(tail, tailOnModel.Value)));
                turned = MathF.Max(turned, MathF.Abs(MathF.IEEERemainder(bucking.Heading - target.Heading, MathF.Tau)));
            }
            Require(turned > 0.3f && slipped < 0.01f, $"la freccia nel maialino si sposta sul corpo mentre si gira (di {turned:0.0} rad): {slipped:0.000} unita' del modello");
            Require(hopped > 0.05f, $"il maialino colpito non si imbizzarrisce: salta {hopped:0.00} m");
            var now = pigs.Find(target.Id);
            arrows.Collect(views);
            Require(now is { } fled && views.Count == 1 && views[0].Stuck && Vector3.Distance(views[0].Position, fled.Position) < 1.2f, // (on the back of a grown one, about a metre over its feet)
                $"la freccia non resta conficcata nel maialino ({kind == Pigs.Pig}: trovato {now is not null}, frecce {views.Count}, piantata {(views.Count > 0 && views[0].Stuck)}, distanza {(now is { } nn && views.Count > 0 ? Vector3.Distance(views[0].Position, nn.Position) : -1f):0.00}, a {start})");
            fledFar = Vector2.Distance(new(now!.Value.Position.X, now.Value.Position.Z), start);
            Require(fledFar > 8f, $"il maialino colpito scappa solo {fledFar:0.0} m");
            // Coming by, the arrow leaves the pig for the quiver, still known as from a pig (drawn at its size).
            {
                var pig = now.Value;
                var gatherer = pig.Position + new Vector3(1.2f, 0.7f, 0f);
                float leftPig = 0f, seconds = 0f;
                bool fromPig = true;
                for (int i = 0; i < 120 && arrows.Count > 0; i++, seconds += 1f / 60f)
                {
                    arrows.Update(1f / 60f, ground, trees, null, skeletons, gatherer, [pigs]);
                    arrows.Collect(views);
                    if (views.Count == 0) break;
                    fromPig &= views[0].Pig == target.Id;
                    if (pigs.Find(target.Id) is { } bolted) leftPig = MathF.Max(leftPig, Vector3.Distance(views[0].Position, bolted.Position));
                }
                Require(arrows.Count == 0 && arrows.Quiver == Arrows.QuiverSize && seconds < 1f && fromPig && leftPig > 0.5f,
                    $"la freccia raccolta dal maialino non lo lascia per la faretra: {seconds:0.00} s, si allontana {leftPig:0.00} m, {(fromPig ? "" : "non ")}riconosciuta come del maialino");
            }
            // The aid draws a full shot aimed half a metre beside a pig into it.
            var other = pigs.All.FirstOrDefault(q => q.Id != target.Id);
            Require(other.Id != 0, "un solo maialino nel branco per la prova dell'aiuto");
            {
                var beside = other.Position + new Vector3(0f, 0.8f * other.Scale, 0.3f + 0.625f * other.Scale);
                arrows = new Arrows();
                arrows.Loose(beside - Vector3.UnitX * 8f, Vector3.UnitX * BowDraw.FastestArrow, 1f, 1f, true);
                for (int i = 0; i < 60 && arrows.PigsStruck == 0; i++) { pigs.Update(watcher, 1f / 60f); arrows.Update(1f / 60f, ground, trees, null, skeletons, null, [pigs]); }
                Require(arrows.PigsStruck == 1, "l'aiuto alla mira non porta la freccia sul maialino");
            }
            // An arrow come down beside a herd without striking: the near ones jump back and look at it,
            // not all of them alike, and none bolts far. (A fresh herd, the same seed: calm again.)
            {
                var calm = new Pigs(terrain, ground, 1337, kind);
                for (int i = 0; i < 40; i++) calm.Update(watcher, 1f / 60f);
                var before = calm.All.ToDictionary(q => q.Id);
                var first = calm.All[0];
                var drop = first.Position + new Vector3(0.5f + first.Scale, 3f, 0.3f);
                arrows = new Arrows();
                arrows.Loose(drop, new Vector3(0f, -10f, 0f), 1f, 0f);
                for (int i = 0; i < 30; i++) { calm.Update(watcher, 1f / 60f); arrows.Update(1f / 60f, ground, trees, null, skeletons, null, [calm]); }
                Require(arrows.PigsStruck == 0, "la freccia di prova colpisce l'animale invece di cadergli accanto");
                var spot = new Vector2(drop.X, drop.Z);
                var hop = new Dictionary<int, float>();
                var facing = new Dictionary<int, float>();
                for (int i = 0; i < 150; i++)
                {
                    calm.Update(watcher, 1f / 60f);
                    foreach (var q in calm.All)
                    {
                        hop[q.Id] = MathF.Max(hop.GetValueOrDefault(q.Id), q.Hop);
                        var to = spot - new Vector2(q.Position.X, q.Position.Z);
                        facing[q.Id] = MathF.Max(facing.GetValueOrDefault(q.Id), Vector2.Dot(Vector2.Normalize(to), new Vector2(MathF.Cos(q.Heading), MathF.Sin(q.Heading))));
                    }
                }
                var near = before.Values.Where(q => Vector2.Distance(new(q.Position.X, q.Position.Z), spot) < 2f + (kind == Pigs.Pig ? 1.5f : 3f)).ToList();
                int leapt = near.Count(q => hop.GetValueOrDefault(q.Id) > 0.05f), looked = near.Count(q => facing.GetValueOrDefault(q.Id) > 0.95f);
                var firstNow = calm.Find(first.Id)!.Value;
                float backed = Vector2.Distance(new(firstNow.Position.X, firstNow.Position.Z), spot) - Vector2.Distance(new(first.Position.X, first.Position.Z), spot);
                float farthest = calm.All.Max(q => before.TryGetValue(q.Id, out var b) ? Vector2.Distance(new(q.Position.X, q.Position.Z), new(b.Position.X, b.Position.Z)) : 0f);
                Require(leapt >= 1 && looked >= 1 && farthest < 7f, $"la freccia caduta accanto: {leapt} saltano, {looked} la guardano su {near.Count} vicini, il piu' lontano va a {farthest:0.0} m");
                Require(near.Count < 2 || leapt < near.Count, "tutti gli animali vicini reagiscono saltando allo stesso modo");
                startled += $" {(kind == Pigs.Pig ? "maialini" : "conigli")} {leapt}/{near.Count} saltano, {looked} guardano, il primo indietreggia {backed:0.0} m;";
            }
        }
        {
            // Wherever struck, the arrow stays at a set place, its point just in: from behind the rump on
            // that side, on the body the flank, in the face the back (frame: ahead, up, aside).
            var still = new Pig { Scale = 0.56f };
            float half = 0.3f, sc = still.Scale;
            var (rump, rumpWay) = Pigs.ArrowSpot(still, new Vector3(-0.6f, 0.7f, 0.2f) * sc, half);
            var (flank, flankWay) = Pigs.ArrowSpot(still, new Vector3(0.1f, 0.6f, -0.6f) * sc, half);
            var (back, backWay) = Pigs.ArrowSpot(still, new Vector3(0.7f, 0.7f, -0.1f) * sc, half);
            Require(rump.X < -0.6f * sc && rump.Z > 0f && rumpWay.X > 0.5f, "da dietro la freccia non va sul gluteo dal lato colpito");
            Require(flank.Z < -0.6f * sc && flankWay.Z > 0.5f && MathF.Abs(flank.X) < 0.3f, "di fianco la freccia non va sul fianco dal lato colpito");
            Require(back.Y > 1.3f * sc && backWay.Y < -0.5f, "in faccia la freccia non va sulla schiena");
            // More in the same place spread on it, apart enough to be seen as so many.
            var spots = new List<(Vector3 Mid, Vector3 Way)> { (rump, rumpWay), (flank, flankWay), (back, backWay) };
            foreach (var hit in new[] { new Vector3(-0.6f, 0.7f, 0.2f), new Vector3(0.1f, 0.6f, -0.6f), new Vector3(0.7f, 0.7f, -0.1f) })
            {
                var same = Enumerable.Range(0, 5).Select(k => Pigs.ArrowSpot(still, hit * sc, half, k)).ToList();
                for (int k = 0; k < same.Count; k++)
                for (int j = 0; j < k; j++)
                    Require(Vector3.Distance(same[k].Middle + same[k].Way * (half - 0.25f * sc), same[j].Middle + same[j].Way * (half - 0.25f * sc)) > 0.05f
                        && Vector3.Distance(same[k].Middle - same[k].Way * half, same[j].Middle - same[j].Way * half) > 0.08f,
                        $"due frecce nello stesso punto del maialino si confondono ({j} e {k})");
                spots.AddRange(same.Skip(1));
            }
            foreach (var (mid, way) in spots)
            {
                Require(way.X > 0.2f, "la freccia nel maialino non ha la coda verso dietro");
                var tip = mid + way * half;
                Require(MathF.Abs(tip.X) < 0.6f * sc && MathF.Abs(tip.Z) < 0.6f * sc && tip.Y < 1.43f * sc && tip.Y > 0.2f * sc
                    && (mid - way * half - tip).Length() > 0.5f, "la freccia nel maialino non ha la punta appena dentro e la coda fuori");
            }
        }
        arrows = new Arrows();
        // Ten and no more.
        int loosed = 0;
        while (arrows.Loose(bowAt, Vector3.UnitX * 20f, 1f, 0f)) loosed++;
        Require(loosed == Arrows.QuiverSize && arrows.Quiver == 0, $"la faretra non ne tiene {Arrows.QuiverSize}: {loosed}");
        Console.WriteLine($"        tensione in {BowDraw.FullSeconds} s; a {BowDraw.FastestArrow} m/s a segno a 15 m, a {BowDraw.SlowestArrow} m/s al piu' {highest:0.00} m sopra la mira; parata a meta'; aiuto alla mira in {aidedShots} tiri su 100; tiro pieno in piano cala {fullAt10:0.00} m a 10 m e {fullAt20:0.00} a 20, appena in posa {posedAt10:0.00} a 10 e a terra a {gentle:0.0} m; dispersione {scatter:0.00} m a 15 m; a 35 gradi a {carried:0} m; tronchi e palme inclinate tengono; maialino colpito si imbizzarrisce e fugge {fledFar:0} m in 6 s con la freccia al suo posto; piantata in terra, raccolta a {Arrows.GatherReach} m; faretra da {Arrows.QuiverSize};{startled}");
    }

    public static void SkeletonsHideAndMend()
    {
        var terrain = new TerrainField(1337); var spawn = WorldScene.FindSpawn(terrain);
        var player = new Vector3(spawn.X, terrain.Height(spawn.X, spawn.Y), spawn.Y);
        using var trees = new TreeField(terrain, 1337);
        while (!trees.Ready) { trees.Update(player); Thread.Sleep(5); }
        var skeletons = new Skeletons(terrain, new Ground(terrain, new Blocks(terrain)), trees, 1337) { Rising = false };
        var enemy = skeletons.Summon(Skeletons.Kind.Warrior, player + Vector3.UnitX * 1.5f, spawn);
        enemy.State = Skeletons.State.Chasing;
        skeletons.Update(player, true, true, 0.01f);

        // Unhurt for a while, a wounded one mends slowly by itself, up to full.
        enemy.Health = 9f;
        for (int i = 0; i < 500; i++) skeletons.Update(player, true, true, 0.01f);
        Require(enemy.Health > 9.5f && enemy.Health <= Skeletons.Health, $"non guarisce da solo: {enemy.Health:0.00}");

        // In trouble it breaks off and hides away from the player, mends faster, then comes back.
        float flee = 0f, hidAt = -1f, back = -1f;
        bool hid = false;
        for (int round = 0; round < 3; round++)
        {
            // (Back in the fight, it comes near again before the next blow.)
            for (float w = 0f; w < 10f && Vector2.Distance(new(enemy.Position.X, enemy.Position.Z), spawn) > 1.6f; w += 0.02f)
                skeletons.Update(player, true, true, 0.02f);
            enemy.Health = Skeletons.FleeBelow + 0.9f;
            enemy.State = Skeletons.State.Chasing;
            float facing = MathF.Atan2(enemy.Position.Z - player.Z, enemy.Position.X - player.X);
            Require(skeletons.Strike(player, facing, 20f), "colpo non a segno");
            float t = 0f, farthest = 0f; bool seen = false; float health = enemy.Health;
            for (; t < 25f; t += 0.02f)
            {
                skeletons.Update(player, true, true, 0.02f);
                seen |= enemy.State == Skeletons.State.Hiding;
                if (enemy.State == Skeletons.State.Hiding)
                    farthest = MathF.Max(farthest, Vector2.Distance(new(enemy.Position.X, enemy.Position.Z), spawn));
                if (seen && enemy.State is Skeletons.State.Chasing or Skeletons.State.Attacking) break;
            }
            if (round < 2)
            {
                Require(seen, $"fuga {round + 1}: non fugge con {health:0.0} di salute");
                Require(farthest > 9f, $"fuga {round + 1}: non si allontana ({farthest:0.0} m)");
                Require(enemy.Health >= Skeletons.ComeBackAt - 0.1f || t > 12f, $"fuga {round + 1}: torna senza essersi rimesso ({enemy.Health:0.0})");
                Require(t < 20f, $"fuga {round + 1}: non torna a combattere");
                if (round == 0) (flee, hidAt, back) = (farthest, health, t);
                hid = true;
            }
            else Require(!seen, "fugge oltre le due volte");
        }
        Require(hid && enemy.Escapes == 2, "conteggio delle fughe");
        Console.WriteLine($"        guarisce {Skeletons.HealRate}/s, nascosto {Skeletons.HideHealRate}/s; fugge a {hidAt:0.0} di salute fino a {flee:0.0} m, torna dopo {back:0.0} s; non più di 2 volte");
    }

    public static void StrikeSparks()
    {
        var terrain = new TerrainField(1337);
        var start = WorldScene.FindSpawn(terrain);
        var ground = new Ground(terrain, new Blocks(terrain));
        var at = new Vector3(start.X, terrain.Height(start.X, start.Y) + 0.9f, start.Y);
        var sparks = new Sparks(); var list = new List<Spark>();
        sparks.Burst(at, Vector3.UnitX, 36, 1f);
        Require(sparks.Count == 36, "scintille non create");
        float highest = 0f;
        for (float t = 0f; t < 2f; t += 1f / 60f)
        {
            sparks.Update(1f / 60f, ground);
            sparks.Collect(list);
            foreach (var k in list)
            {
                Require(k.Life is > 0f and <= 1f, "vita della scintilla fuori scala");
                Require(k.Position.Y >= ground.Height(k.Position.X, k.Position.Z, k.Position.Y + 0.3f) - 0.02f, "scintilla sotto terra");
                highest = MathF.Max(highest, k.Position.Y - at.Y);
            }
        }
        Require(sparks.Count == 0 && highest is > 0.05f and < 3f, $"scintille non si spengono o volano male ({sparks.Count}, {highest:0.00} m)");
        Console.WriteLine($"        36 scintille: salgono fino a {highest:0.00} m, mai sotto terra, spente entro 2 s");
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
        var slash = new SwordSwing(); int landed = 0; int contacts = 0, handovers = 0; float lastContact = -10f;
        Skeletons.Skeleton? fighter = null;
        var fought = new Dictionary<Skeletons.Skeleton, float>();
        for (int i = 0; i < 1500; i++)
        {
            float t = i * 0.01f;
            // (Who has the turn: one that gives way while still standing is a handover.)
            if (skeletons.ActiveFighter is { } now && now != fighter)
            {
                if (fighter is { Alive: true }) handovers++;
                fighter = now;
            }
            if (fighter is not null) fought[fighter] = t;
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
            // (One that has just given way walks back out to the ring.)
            foreach (var waiting in skeletons.All.Where(k => k.Alive && k != skeletons.ActiveFighter && (!fought.TryGetValue(k, out var last) || t - last > 1.5f)))
                if (t > 2f) Require(Vector2.Distance(new(waiting.Position.X, waiting.Position.Z), spawn) > 2.4f, "gli altri invadono lo scontro");
        }
        // (With turns handed over, the ten blows a skeleton takes are shared among those that come;
        // an attacker coming round to the side is out of reach meanwhile.)
        Require(landed >= 6 && enemies.Sum(e => e.Hits) == landed, $"clic normali: {landed} colpi a segno in 15 s");
        Require(contacts * Skeletons.BlowDamage < Vitals.Max, "clic separati a ritmo normale uccidono il giocatore prima del nemico");
        Require(enemies.Count(e => e.Touches > 0) >= 2 || enemies.Count(e => e.Hits > 0) >= 2, "dopo il primo non arriva il prossimo");
        Require(handovers >= 1, "gli scheletri non si danno mai il cambio");
        Console.WriteLine($"        15 s di clic separati: {landed} impatti, {contacts} contatti dannosi, {handovers} cambi di turno; colpi per scheletro {string.Join("/", enemies.Select(e => e.Hits))}");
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
        Require(impacts == 1 && enemy.Hits == 1 && enemy.Health >= 7f && enemy.Health < 7f + Skeletons.HealRate * 5f && enemy.Alive, "pressione lunga non infligge un unico colpo potente");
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
            0f, 0f, 0, new(Stone.Rubble), new(Stone.Rubble));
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
