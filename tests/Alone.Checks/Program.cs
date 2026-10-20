using System.Numerics;
using System.Text.Json;
using Alone;
using Alone.Rendering;
using Alone.World;
using Silk.NET.Input;

// Headless checks of the game's rules: everything here runs without a window or a GPU.
// Run them all with `dotnet run --project tests/Alone.Checks`, or only those whose name
// contains a word with `dotnet run --project tests/Alone.Checks -- word`. Exit code 1 if any fails.
// (What needs the GPU, the ground map against its C# mirror, is checked by the game itself:
// ALONE_CHECK=groundmap.)

var checks = new List<(string Name, Action Run)>
{
    ("terreno: stesso seme, stesso mondo, pendii senza gradini", Checks.TerrainIsDeterministic),
    ("biomi: quote che sommano a 1, deserto e neve mai insieme", Checks.BiomesBlend),
    ("prato: fieno per circa il 60%, verde il resto, nessuna macchia cosmica per ora", Checks.MeadowPalette),
    ("giorno: alba alle 5, tramonto alle 19, zenit a mezzogiorno", Checks.SunFollowsTheClock),
    ("camminatori: solo di notte, fermati dalla luce e dai muri, colpiscono senza ritirarsi", Checks.WalkersFearTheLight),
    ("salute: danni, cure, tempo, cadute, risveglio", Checks.VitalsRules),
    ("giocatore: una caduta alta fa male, un gradino no", Checks.FallsHurt),
    ("pendii: correndo e saltando in salita e in discesa si resta sul terreno, senza fermarsi", Checks.SlopesAreRunSmoothly),
    ("acqua: Shift scende verso il fondale, si resta dove si è, Spazio riporta a galla", Checks.DivingDown),
    ("sentiero: dal seme, vicino alla partenza, lungo, all'asciutto, consumato al centro e non fuori; irregolare, con biforcazioni che si riuniscono, il bordo sfuma con sassi; sassi sparsi ovunque", Checks.FootpathIsLaid),
    ("mappe: nella cartella Alone/maps, lette da file col loro seme", Checks.MapFiles),
    ("supporto case inattivo: moduli, texture e collisioni conservati", Checks.VillageTest),
    ("radure: sentieri dal seme, nessuna rovina o piattaforma residua, regioni lontane", Checks.AncientDestinations),
    ("spada: carica e rilascio, laterale al clic e dall'alto a carica piena", Checks.SwordSwingRules),
    ("ritmo spada: secondo colpo piu' rapido dopo un impatto, bonus che scade", Checks.SwordHitRhythm),
    ("clic rapido: il clic durante il colpo parte all'80%, raffica continua", Checks.SwordQuickRestart),
    ("colpi assortiti: orizzontale, rovescio, affondo, diagonale", Checks.SwordChain),
    ("parata: davanti nessun danno, troppo a lungo uno arriva da dietro", Checks.GuardAndFlank),
    ("scheletri: parano (meta' danno), schivano, prendono di fianco o alle spalle", Checks.SkeletonTricks),
    ("scheletri in difficolta': fuggono, si nascondono dietro un albero, guariscono e tornano", Checks.SkeletonsHideAndMend),
    ("scintille dei colpi: volano, rimbalzano a terra e si spengono", Checks.StrikeSparks),
    ("combattimento: contatto avvia fendente, danno sincronizzato, uno alla volta, cambi di turno", Checks.ContactCombatRules),
    ("aiuto e contraccolpo: nessun aggancio persistente, colpi forti, caduta e rialzata", Checks.SkeletonLockAndRecoil),
    ("carica nel combattimento: pressione, impatto potente, caduta, rialzata e inseguimento", Checks.ChargedCombatSequence),
    ("scheletri: sorgono attorno di notte, si accorgono solo vicini e di fronte, separazione, velocità diverse, contatto, 5 danni loro e 10 colpi di spada, perdita a 50 m e alba", Checks.SkeletonsOfTheNight),
    ("menu: pagine, seme, azioni", Checks.MenuNavigates),
    ("editor: composizione, annulla/ripristina, salvataggio e ricaricamento delle celle", Checks.EditorMaps),
    ("editor: raggi del mouse, terreno e selezione", Checks.EditorRays),
    ("editor: WASD dopo rilascio mouse, editing e perdita del focus", Checks.EditorKeyboardTravel),
    ("editor: velocita' costante dopo editing e fotogrammi lenti", Checks.EditorTravelSpeed),
    ("editor: anteprima provvisoria, scala Alt e rotazione Ctrl prima della posa", Checks.EditorPlacementPreview),
    ("editor: cursore a mano libera e gomma per categoria, annulla e salvataggio", Checks.EditorCategoryErasers),
    ("editor: pennelli terreno, bordi, snapshot e annulla per pennellata", Checks.EditorTerrainBrushes),
    ("editor: sentieri dipinti e cancellati, macchie miste e gruppi persistenti", Checks.EditorLandscape),
    ("attrezzi: una colonna sola, attrezzi e caselle, la lanterna nella mano sinistra", Checks.CarriedWeapons),
    ("salvataggio: andata e ritorno", Checks.SaveRoundTrips),
    ("forme: lastre e scale si posano, si salgono, si mirano e si salvano", Checks.SlabsAndStairs),
    ("blocchi del mondo: disegni dei materiali", Checks.BlockPicturesAreValid),
    ("alberi: stesso seme, stessi alberi; frutti stabili", Checks.TreesAndFruitAreDeterministic),
    ("mele: mangiate da terra a morsi, intere se lasciate, rifiutate a salute piena", Checks.GroundForaging),
    ("ascia e piccone: i colpi abbattono un albero", Checks.PickaxeBreaks),
    ("piante: steli di fiori e canne con il loro piede, per piegarsi al passaggio", Checks.PlantStems),
    ("maialini: branchi dal seme, sempre all'asciutto e vicino a casa", Checks.PigHerdsBelongToPlaces),
};

int failed = 0;
foreach (var (name, run) in checks)
{
    if (args.Length > 0 && !args.Any(a => name.Contains(a, StringComparison.OrdinalIgnoreCase))) continue;
    var watch = System.Diagnostics.Stopwatch.StartNew();
    try
    {
        run();
        Console.WriteLine($"ok      {name} ({watch.ElapsedMilliseconds} ms)");
    }
    catch (Exception e)
    {
        failed++;
        Console.WriteLine($"FALLITO {name}: {e.Message}");
    }
}
Console.WriteLine(failed == 0 ? "Tutte le verifiche passano." : $"{failed} verifiche fallite.");
return failed == 0 ? 0 : 1;

static partial class Checks
{
    private static void Require(bool condition, string what)
    {
        if (!condition) throw new Exception(what);
    }

    private static void Near(float actual, float expected, float tolerance, string what) =>
        Require(MathF.Abs(actual - expected) <= tolerance, $"{what}: {actual} invece di {expected} (±{tolerance})");

    // A grid of points over the land round the start.
    private static IEnumerable<(float X, float Z)> Grid(float half, float step)
    {
        for (float z = -half; z <= half; z += step)
        for (float x = -half; x <= half; x += step)
            yield return (x, z);
    }

    public static void TerrainIsDeterministic()
    {
        var a = new TerrainField(1337);
        var b = new TerrainField(1337);
        var other = new TerrainField(42);
        int different = 0;
        foreach (var (x, z) in Grid(3000f, 97f))
        {
            Require(a.Height(x, z) == b.Height(x, z), $"altezze diverse in {x},{z} con lo stesso seme");
            Require(a.SmoothHeight(x, z) == b.SmoothHeight(x, z), $"superficie diversa in {x},{z} con lo stesso seme");
            if (a.Height(x, z) != other.Height(x, z)) different++;
            // Soft slopes, no steps: ten centimetres aside the land rises or falls by a few at most
            // (above the water: under it the land drops three times faster).
            if (a.Height(x, z) < TerrainField.WaterLevel) continue;
            float rise = MathF.Max(MathF.Abs(a.Height(x + 0.1f, z) - a.Height(x, z)), MathF.Abs(a.Height(x, z + 0.1f) - a.Height(x, z)));
            Require(rise < 0.1f, $"il terreno fa un gradino in {x},{z}: {rise} m in 10 cm, a {a.Height(x, z)} m");
        }
        Require(different > 100, "un altro seme dà lo stesso mondo");
    }

    public static void BiomesBlend()
    {
        var seen = new bool[GroundMaterials.BiomeMix.Names.Length];
        foreach (var (x, z) in Grid(8000f, 160f))
        {
            var mix = GroundMaterials.Biomes(x, z);
            Near(mix.Desert + mix.Prairie + mix.Hills + mix.Islands + mix.Snow, 1f, 1e-3f, $"quote dei biomi in {x},{z}");
            Require(GroundMaterials.Desert(x, z) * GroundMaterials.Snow(x, z) == 0f, $"deserto e neve insieme in {x},{z}");
            seen[mix.Dominant()] = true;
        }
        Require(seen.All(s => s), "non tutti i biomi compaiono in 16 km");
    }

    public static void MeadowPalette()
    {
        int hay = 0, green = 0, accent = 0, total = 0;
        foreach (var (x, z) in Grid(4000f, 40f))
        {
            var c = GroundMaterials.GrassColor(x, z);
            Require(c == GroundMaterials.GrassColor(x, z), "colore dell'erba non stabile");
            Require(c.X is >= 0f and <= 1.2f && c.Y is >= 0f and <= 1.2f && c.Z is >= 0f and <= 1.2f, $"colore fuori scala in {x},{z}: {c}");
            total++;
            if (c.X >= c.Y && c.X >= c.Z && c.Y > c.Z) hay++;
            else if (c.Y >= c.X && c.Y >= c.Z) green++;
            else accent++;
        }
        Require(hay * 100 / total is >= 52 and <= 68 && accent == 0, $"proporzioni del prato: fieno {hay}, verde {green}, altro {accent} su {total}");
    }

    public static void SunFollowsTheClock()
    {
        var day = new DayCycle();
        float SunHeight(float hour) { day.TimeOfDay = hour / 24f; return day.Sample().SunDirection.Y; }
        Near(SunHeight(DayCycle.SunriseHour), 0f, 0.02f, "sole all'alba");
        Near(SunHeight(DayCycle.SunsetHour), 0f, 0.02f, "sole al tramonto");
        Near(SunHeight(12f), 1f, 0.01f, "sole a mezzogiorno");
        Require(SunHeight(9f) > 0.3f && SunHeight(23f) < -0.3f, "sole alto di notte o basso di giorno");
        Near(SunHeight(8f), SunHeight(16f), 0.02f, "arco del sole non simmetrico");
        day.TimeOfDay = 0.01f;
        day.Update(-DayCycle.DayLength * 0.02f);
        Require(day.TimeOfDay is > 0.98f and < 1f, "l'ora non torna indietro oltre la mezzanotte");
        // Daylight and night each last HalfLength real seconds.
        float Lasts(float fromHour, float toHour)
        {
            day.TimeOfDay = fromHour / 24f;
            float seconds = 0f;
            for (; MathF.Abs(day.TimeOfDay * 24f - toHour) > 0.02f && seconds < 5000f; seconds += 0.1f) day.Update(0.1f);
            return seconds;
        }
        Near(Lasts(DayCycle.SunriseHour, DayCycle.SunsetHour), DayCycle.HalfLength, 5f, "durata del giorno");
        Near(Lasts(DayCycle.SunsetHour, DayCycle.SunriseHour), DayCycle.HalfLength, 5f, "durata della notte");
        day.TimeOfDay = 12f / 24f;
        Require(!day.Dark, "buio a mezzogiorno");
        day.TimeOfDay = 23f / 24f;
        Require(day.Dark, "giorno a mezzanotte meno un'ora");
    }

    public static void WalkersFearTheLight()
    {
        var terrain = new TerrainField(1337);
        var blocks = new Blocks(terrain);
        var ground = new Ground(terrain, blocks);
        // (A stretch of land well above the water all round, so they can rise anywhere.)
        var (px, pz) = Grid(400f, 40f).First(g => Grid(48f, 12f).All(o => terrain.Height(g.X + o.X, g.Z + o.Z) > TerrainField.WaterLevel + 0.5f));
        var player = new Vector3(px, terrain.Height(px, pz), pz);
        Vector3[] none = [];
        const float dt = 1f / 30f;

        // By day none appears.
        var walkers = new Walkers(ground, blocks);
        float damage = 0f;
        for (float t = 0f; t < 60f; t += dt) damage += walkers.Update(player, night: false, sheltered: false, none, dt);
        Require(walkers.Count == 0 && damage == 0f, "camminatori di giorno");

        // By night they rise far off, a few, and come.
        for (float t = 0f; t < 3f; t += dt) walkers.Update(player, night: true, sheltered: false, none, dt);
        Require(walkers.Count == 1, $"camminatori dopo tre secondi di notte: {walkers.Count}");
        float born = Vector3.Distance(walkers.Positions.First(), player);
        Require(born > Walkers.SpawnNear - 6f && born < Walkers.SpawnFar + 6f, $"camminatore nato a {born} m");
        // Once there they strike again and again, without drawing back.
        int blows = 0;
        float farthestAfterFirst = 0f;
        for (float t = 0f; t < 60f; t += dt)
        {
            float hurt = walkers.Update(player, night: true, sheltered: false, none, dt);
            Require(hurt == 0f || hurt % Walkers.Damage == 0f, $"danno di un colpo: {hurt}");
            if (hurt > 0f) blows += (int)(hurt / Walkers.Damage);
            damage += hurt;
            Require(walkers.Count <= Walkers.Max, "troppi camminatori");
            if (blows > 0) farthestAfterFirst = MathF.Max(farthestAfterFirst, walkers.Positions.Min(p => Vector2.Distance(new(p.X, p.Z), new(player.X, player.Z))));
        }
        Require(blows >= 10, $"i camminatori colpiscono poco: {blows} colpi in un minuto");
        Require(farthestAfterFirst < Walkers.Reach, $"il camminatore si allontana dopo il colpo: {farthestAfterFirst} m");
        Require(damage <= 60f / Walkers.StrikeEvery * Walkers.Max * Walkers.Damage + Walkers.Max * Walkers.Damage, $"colpi senza tregua: {damage}");

        // At dawn they all sink away.
        for (float t = 0f; t < 3f; t += dt) walkers.Update(player, night: false, sheltered: false, none, dt);
        Require(walkers.Count == 0, "camminatori dopo l'alba");

        // A light by the player: none appears; one already about never comes within its reach, nor strikes.
        Vector3[] lamp = [player + new Vector3(1f, 1f, 0f)];
        walkers = new Walkers(ground, blocks);
        damage = 0f;
        for (float t = 0f; t < 30f; t += dt) damage += walkers.Update(player, night: true, sheltered: false, lamp, dt);
        Require(walkers.Count == 0 && damage == 0f, "camminatori accanto a una luce");
        walkers.Summon(player.X + 20f, player.Z);
        float nearest = float.MaxValue;
        for (float t = 0f; t < 40f; t += dt)
        {
            damage += walkers.Update(player, night: true, sheltered: false, lamp, dt);
            foreach (var p in walkers.Positions) nearest = MathF.Min(nearest, Vector3.Distance(p, lamp[0]));
        }
        Require(damage == 0f && walkers.Count == 1, "la luce non ferma il camminatore");
        Require(nearest >= Walkers.LightRadius - 0.01f && nearest < Walkers.LightRadius + 1.5f, $"il camminatore si ferma a {nearest} m dalla luce");
        // Lit where it stands, it sinks away; under a roof, none appears.
        Vector3[] onIt = [walkers.Positions.First()];
        for (float t = 0f; t < 3f; t += dt) walkers.Update(player, night: true, sheltered: true, onIt, dt); // (sheltered: no new ones meanwhile)
        Require(walkers.Count == 0, "un camminatore resta nella luce");
        for (float t = 0f; t < 30f; t += dt) walkers.Update(player, night: true, sheltered: true, none, dt);
        Require(walkers.Count == 0, "camminatori mentre si è al coperto");

        // A wall two blocks high between it and the player stops it.
        walkers.Summon(player.X + 8f, player.Z);
        for (int z = -6; z <= 6; z++)
        for (int y = 0; y < 3; y++)
        {
            int wx = (int)MathF.Floor(player.X + 4f), wz = (int)MathF.Floor(player.Z) + z;
            blocks.Add(new BlockPos(wx, (int)MathF.Floor(terrain.Height(wx + 0.5f, wz + 0.5f) / Blocks.Step) + y * (int)(Blocks.Size / Blocks.Step), wz), Resource.Stone);
        }
        damage = 0f;
        for (float t = 0f; t < 20f; t += dt) damage += walkers.Update(player, night: true, sheltered: true, none, dt);
        float behind = walkers.Positions.First().X - player.X;
        Require(damage == 0f && behind > 4f, $"il muro non ferma il camminatore: è a {behind} m, danno {damage}");
    }

    public static void VitalsRules()
    {
        // The breath: a sprint lasts SprintSeconds, comes back in RestSeconds, and a fruit gives it all back.
        var runner = new Vitals();
        int sprinted = 0;
        while (runner.Sprint(0.1f, true)) sprinted++;
        Require(Math.Abs(sprinted * 0.1f - Vitals.SprintSeconds) < 0.25f && runner.Winded, $"lo scatto dura {sprinted * 0.1f} s");
        // Out of breath there is no sprint, asked for or not, until the breath is all back.
        for (int i = 0; i < 10; i++) Require(!runner.Sprint(1f, true), "senza fiato si scatta ancora");
        Near(runner.Stamina, 10f / Vitals.RestSeconds, 0.02f, "il fiato non torna piano da solo");
        for (int i = 0; i < 25; i++) runner.Sprint(1f, false);
        Require(runner.Stamina == 1f && !runner.Winded && runner.Sprint(0.1f, true), "a fiato pieno non si torna a scattare");
        runner.Tire(0f);
        Require(runner.CanEat && runner.Eat() && runner.Stamina == 1f && runner.Health == Vitals.Max && !runner.CanEat, "la mela non ridà tutto il fiato");
        var v = new Vitals();
        v.Update(2400f);
        Near(v.Health, Vitals.Max, 0.01f, "la salute cala da sola");
        v.Damage(35f);
        Near(v.Health, 65f, 0.01f, "il danno non riduce la salute");
        Require(v.Hurt == 1f, "il colpo non si vede");
        v.Update(2400f);
        Near(v.Health, 65f, 0.01f, "la salute cambia col tempo");
        Require(v.Hurt == 0f, "l'effetto del colpo non svanisce");

        Require(v.Eat(), "non si riesce a mangiare da feriti");
        Near(v.Health, 65f + Vitals.FruitHealth, 0.01f, "il frutto non cura");
        Require(v.Eat() && v.Health == Vitals.Max, "il frutto supera la salute massima");
        Require(!v.Eat(), "si mangia a salute piena");
        v.Load(new VitalsSave(99.5f));
        Require(v.Eat() && v.Health == Vitals.Max, "non si cura una ferita piccola");

        var faller = new Vitals();
        faller.Land(Vitals.SafeLanding - 1f);
        Require(faller.Health == Vitals.Max && faller.Hurt == 0f, "un atterraggio dolce fa male");
        faller.Land(Vitals.SafeLanding + 5f);
        Near(faller.Health, Vitals.Max - 5f * Vitals.FallDamage, 0.01f, "danno da caduta");
        faller.Land(60f);
        Require(faller.Dead && !faller.Eat(), "si mangia da morti");
        faller.Revive();
        Require(faller.Health == Vitals.Max / 2, "risveglio non a metà salute");

        var loaded = new Vitals();
        loaded.Load(new VitalsSave(0f));
        Require(!loaded.Dead && loaded.Health == Vitals.Max / 2, "un salvataggio da morti non si risveglia");
        loaded.Load(new VitalsSave(40f));
        Near(loaded.Health, 40f, 0.01f, "la salute salvata non torna");
    }

    public static void FallsHurt()
    {
        var terrain = new TerrainField(1337);
        var ground = new Ground(terrain, new Blocks(terrain));
        var (x, z) = DryPlace(terrain);
        float Drop(float height)
        {
            var player = new Player { Position = new Vector3(x, terrain.Height(x, z) + height, z) };
            float impact = 0f;
            for (int i = 0; i < 600 && !player.OnGround; i++)
            {
                player.Update(ground, 1f / 60f, Vector2.Zero, up: false, down: false, sprint: false);
                impact = MathF.Max(impact, player.Impact);
            }
            Require(player.OnGround, $"da {height} m non si arriva a terra");
            return impact;
        }
        Require(Drop(1.5f) < Vitals.SafeLanding, "un salto fa male");
        Require(Drop(3f) < Vitals.SafeLanding, "tre metri fanno male");
        Require(Drop(8f) > Vitals.SafeLanding, "otto metri non fanno male");
        var vitals = new Vitals();
        vitals.Land(Drop(30f));
        Require(vitals.Dead, "trenta metri non uccidono");
    }

    public static void SlopesAreRunSmoothly()
    {
        var terrain = new TerrainField(1337);
        var ground = new Ground(terrain, new Blocks(terrain));
        // A dry hillside: the land rising by a fifth to a half of a metre a metre.
        Vector3? found = null;
        for (float r = 0; r < 3000f && found is null; r += 16f)
        for (float a = 0; a < MathF.Tau && found is null; a += 0.15f)
        {
            float x = MathF.Cos(a) * r, z = MathF.Sin(a) * r;
            var n = terrain.Normal(x, z);
            float steep = MathF.Sqrt(1f - n.Y * n.Y) / n.Y;
            if (terrain.Height(x, z) > TerrainField.WaterLevel + 6f && steep is > 0.2f and < 0.5f) found = new Vector3(x, 0f, z);
        }
        Require(found is { } , "nessun pendio asciutto");
        var at = found!.Value;
        var down = terrain.Normal(at.X, at.Z);
        float yaw = MathF.Atan2(down.Z, down.X); // (the normal leans downhill)
        foreach (var (way, name) in new[] { (yaw + MathF.PI, "in salita"), (yaw, "in discesa") })
        foreach (bool jumping in new[] { false, true })
        {
            var player = new Player { Position = at with { Y = terrain.Height(at.X, at.Z) }, Yaw = way };
            var start = player.Position;
            float worst = 0f;
            for (int i = 0; i < 120; i++)
            {
                player.Update(ground, 1f / 60f, new Vector2(0, 1), up: jumping, down: false, sprint: true);
                if (player.OnGround && i > 20) worst = MathF.Max(worst, MathF.Abs(player.VisualPosition.Y - terrain.Height(player.Position.X, player.Position.Z)));
            }
            float travelled = new Vector2(player.Position.X - start.X, player.Position.Z - start.Z).Length();
            Require(worst < 0.04f, $"{name}{(jumping ? " saltando" : "")} il corpo si stacca dal terreno di {worst} m");
            Require(travelled > 2f * 4f, $"{name}{(jumping ? " saltando" : "")} si avanza solo di {travelled} m in due secondi");
        }
    }

    public static void DivingDown()
    {
        var terrain = new TerrainField(1337);
        var ground = new Ground(terrain, new Blocks(terrain));
        Vector2? deep = null;
        for (float r = 0; r < 3000f && deep is null; r += 16f)
        for (float a = 0; a < MathF.Tau && deep is null; a += 0.15f)
            if (terrain.Height(MathF.Cos(a) * r, MathF.Sin(a) * r) < TerrainField.WaterLevel - 8f) deep = new Vector2(MathF.Cos(a) * r, MathF.Sin(a) * r);
        Require(deep is not null, "nessun lago profondo");
        float rest = TerrainField.WaterLevel - Player.FloatDepth;
        var player = new Player { Position = new Vector3(deep!.Value.X, rest, deep.Value.Y) };
        void Run(float seconds, bool up, bool down)
        {
            for (int i = 0; i < seconds * 60; i++) player.Update(ground, 1f / 60f, Vector2.Zero, up, down, sprint: false);
        }
        Run(1f, false, false);
        Near(player.Position.Y, rest, 0.15f, "a riposo non si galleggia");
        Run(2f, false, true);
        float dived = player.Position.Y;
        Require(dived < rest - 3f && player.Swimming, $"con Shift non si scende: {rest - dived} m sotto");
        Run(3f, false, false);
        Require(MathF.Abs(player.Position.Y - dived) < 0.5f, $"lasciato Shift non si resta giù: da {dived} a {player.Position.Y}");
        Run(4f, true, false);
        Run(2f, false, false);
        Near(player.Position.Y, rest, 0.15f, "con Spazio non si torna a galla");
    }

    public static void FootpathIsLaid()
    {
        var terrain = new TerrainField(1337);
        var (sx, sz) = DryPlace(terrain);
        var start = new Vector2(sx, sz);
        var trail = Trail.Lay(terrain, start, 0f, 1337);
        var again = Trail.Lay(new TerrainField(1337), start, 0f, 1337);
        Require(trail.Points.SequenceEqual(again.Points), "lo stesso seme non dà lo stesso sentiero");
        Require(trail.Points.Count * Trail.Step > 100f, $"il sentiero è lungo solo {trail.Points.Count * Trail.Step} m");
        Require(Vector2.Distance(trail.Points[0], start) < 1f, "il sentiero non parte da dove gli si chiede");
        for (int i = 0; i < trail.Points.Count; i++)
        {
            var p = trail.Points[i];
            Require(terrain.Height(p.X, p.Y) > TerrainField.WaterLevel, $"il sentiero passa nell'acqua a {p}");
            if (i > 0) Require(Vector2.Distance(p, trail.Points[i - 1]) < Trail.Step * 1.2f, "il sentiero fa un salto");
        }
        // Well along it, bare in the middle; a few metres aside, untouched.
        var middle = trail.Points[trail.Points.Count / 2];
        var next = trail.Points[trail.Points.Count / 2 + 1];
        var across = Vector2.Normalize(new Vector2(-(next - middle).Y, (next - middle).X));
        Require(trail.Bare(middle.X, middle.Y) > 0.9f && trail.Wear(middle.X, middle.Y) > 0.9f, "il centro del sentiero non è sentiero");
        Require(trail.Wear(start.X + 500f, start.Y + 500f) == 0f, "lontano dal sentiero il terreno è consumato");
        // Its width changes along it; past its edge the earth's colour fades out (somewhere it is
        // coloured but no longer path), and a few metres from any of its lines nothing is left.
        var widths = new List<float>();
        bool fades = false;
        for (int i = 8; i < trail.Points.Count - 8; i += 6)
        {
            var p0 = trail.Points[i];
            var way = Vector2.Normalize(trail.Points[i + 1] - p0);
            var side = new Vector2(-way.Y, way.X);
            float w = 0f;
            while (trail.Bare(p0.X + side.X * w, p0.Y + side.Y * w) > 0.5f && w < 8f) w += 0.05f;
            widths.Add(w);
            for (float d = 0f; d < 8f; d += 0.1f)
            {
                var q = p0 + side * d;
                if (trail.Wear(q.X, q.Y) > 0f && trail.Bare(q.X, q.Y) == 0f && trail.Border(q.X, q.Y) > 0f) fades = true;
                if (trail.Distance(q.X, q.Y) > 6f) Require(trail.Wear(q.X, q.Y) == 0f, $"a sei metri dal sentiero il terreno è consumato, a {q}");
            }
        }
        widths.Sort(); // (the median, as a fork beside the path widens a few of them)
        Require(widths.Min() < 2.2f && widths.Max() > 2.6f && widths[widths.Count / 2] < 4f, $"metà larghezza fra {widths.Min()} e {widths.Max()} m: troppo regolare o troppo largo");
        Require(fades, "il colore del sentiero non sfuma oltre il bordo");
        // Past the edge the meadow starts short and grows to its full height a few metres out.
        Require(trail.Verge(start.X + 500f, start.Y + 500f) == 1f, "lontano dal sentiero l'erba è accorciata");
        int verges = 0;
        for (int i = 8; i < trail.Points.Count - 8; i += 6)
        {
            var p0 = trail.Points[i];
            var way = Vector2.Normalize(trail.Points[i + 1] - p0);
            var side = new Vector2(-way.Y, way.X);
            for (float d = 0f; d < 6f; d += 0.05f)
            {
                var q = p0 + side * d;
                if (trail.Bare(q.X, q.Y) > 0f) continue;
                Require(trail.Verge(q.X, q.Y) < 0.3f, $"al bordo del sentiero l'erba è già alta ({trail.Verge(q.X, q.Y)})");
                var beyond = q + side * 4f; // (past the widest rise and the ragged edge)
                if (trail.Distance(beyond.X, beyond.Y) > trail.Distance(q.X, q.Y) + 3f)
                {
                    Require(trail.Verge(beyond.X, beyond.Y) > 0.99f, "quattro metri oltre il bordo l'erba non è ancora alta");
                    verges++;
                }
                break;
            }
        }
        Require(verges > 5, $"il bordo del sentiero si trova solo {verges} volte");
        // Forks that join again: branches start and end on the main path and bow out between.
        Require(trail.Strands.Count >= 3, $"solo {trail.Strands.Count - 1} biforcazioni");
        foreach (var branch in trail.Strands.Skip(1))
        {
            float main(Vector2 q) => trail.Points.Min(m => Vector2.Distance(m, q));
            Require(main(branch[0]) < 0.5f && main(branch[^1]) < 0.5f, "una biforcazione non parte o non torna sul sentiero");
            Require(main(branch[branch.Count / 2]) > 6f, "una biforcazione non si allontana dal sentiero");
        }
        // Loose stones, from the seed, all over the land and not only along the path: none in the
        // water, none on its trodden middle, sitting on the ground; a few on its edges.
        var stones = new Stones(terrain, trail, 1337, 10);
        var stonesAgain = new Stones(new TerrainField(1337), again, 1337, 10);
        int cx = Stones.Cell(start.X), cz = Stones.Cell(start.Y), far = 0, edge = 0;
        for (int z = cz - 4; z <= cz + 4; z++)
        for (int x = cx - 4; x <= cx + 4; x++)
        {
            var cell = stones.In(x, z);
            Require(cell.SequenceEqual(stonesAgain.In(x, z)), "lo stesso seme non dà gli stessi sassi");
            foreach (var st in cell)
            {
                float d = trail.Distance(st.At.X, st.At.Z);
                if (d > 20f) far++;
                if (d > 1.5f && d < 6f) edge++;
                Require(st.Variant >= 0 && st.Variant < 10 && trail.Bare(st.At.X, st.At.Z) <= 0.5f, $"un sasso sul sentiero a {st.At}");
                Require(terrain.Height(st.At.X, st.At.Z) > TerrainField.WaterLevel, $"un sasso in acqua a {st.At}");
                Near(st.At.Y, terrain.Height(st.At.X, st.At.Z), st.Scale.Y, "un sasso non poggia sul terreno");
            }
        }
        Require(far > 60 && edge > 10, $"sassi lontano dal sentiero {far}, sui suoi bordi {edge}");
        // No winding back on itself: no two stretches far apart along it come close.
        for (int i = 0; i < trail.Points.Count; i += 4)
        for (int j = i + 40; j < trail.Points.Count; j += 4)
            Require(Vector2.Distance(trail.Points[i], trail.Points[j]) > 8f, "il sentiero torna su sé stesso");
    }

    public static void EditorTerrainBrushes()
    {
        var terrain = new TerrainField(1337);
        var editor = new MapEditor(new MapDocument());
        var at = new Vector2(-660, -548);
        float initial = terrain.Height(at.X, at.Y);
        var brush = new MapBrush(16, 0.75f, 8f);
        var frozen = terrain.Capture();
        editor.BeginGesture();
        for (int i = 0; i < 10; i++)
        {
            editor.Sculpt(terrain, at, brush, TerrainBrush.Raise, 0.1f, 0);
            terrain.SetEdits(editor.Snapshot.Terrain);
        }
        editor.EndGesture();
        Near(terrain.Height(at.X, at.Y), initial + 8f, 0.01f, "rialzo accumulato al centro");
        Near(frozen.Height(at.X, at.Y), initial, 1e-5f, "un worker vede cambiare la sua superficie congelata");
        Require(editor.Snapshot.Terrain.Sample(at.X + 14, at.Y) is > 0f and < 2f, "bordo morbido non sfuma");
        Require(editor.Snapshot.Terrain.Sample(at.X + 20, at.Y) == 0f, "il pennello modifica fuori dal raggio");
        var raised = editor.Snapshot;
        Require(editor.Undo() && editor.Snapshot.Terrain.Empty && !editor.CanUndo, "una pennellata richiede piu' annullamenti");
        Require(editor.Redo() && ReferenceEquals(raised, editor.Snapshot), "ripristina non restituisce la stessa collina");
        editor.BeginGesture();
        editor.Sculpt(terrain, at, brush, TerrainBrush.Lower, 0.5f, 0);
        editor.CancelGesture();
        Require(ReferenceEquals(raised, editor.Snapshot), "Esc non annulla il gesto corrente");
        for (int i = 0; i < 10; i++) editor.Sculpt(terrain, at, new(16, 0.6f, 12f), TerrainBrush.Flatten, 0.1f, 10f);
        terrain.SetEdits(editor.Snapshot.Terrain);
        Near(terrain.Height(at.X, at.Y), 10f, 0.01f, "spianamento a quota numerica");
        Require(terrain.Height(at.X, at.Y) < TerrainField.WaterLevel, "il bacino scavato non raggiunge l'acqua");
        float peakBefore = terrain.Height(at.X, at.Y);
        editor.Sculpt(terrain, at, new(2, 1f, 20f), TerrainBrush.Raise, 1f, 0);
        terrain.SetEdits(editor.Snapshot.Terrain);
        float peak = terrain.Height(at.X, at.Y);
        editor.Sculpt(terrain, at, new(8, 0.5f, 10f), TerrainBrush.Smooth, 1f, 0);
        terrain.SetEdits(editor.Snapshot.Terrain);
        Require(terrain.Height(at.X, at.Y) < peak - 1f && terrain.Height(at.X, at.Y) >= peakBefore - 1f, "leviga non smussa il picco");
        Require(float.IsFinite(terrain.Normal(at.X, at.Y).Y), "normale non finita dopo scultura");
        // Sources stay hidden when sculpting changes their generated height.
        var source = new TreeInstance(new(at.X, initial, at.Y), 0, 1, 0);
        editor.Replace(MapObject.From(source), null);
        var shifted = source with { Position = source.Position + Vector3.UnitY * 2f };
        Require(editor.Snapshot.Trees(-21, -18, [shifted]).Length == 0, "un albero rimosso ricompare dopo un cambio di quota");
    }

    public static void EditorLandscape()
    {
        var terrain = new TerrainField(1337);
        var center = new Vector2(-660, -548);
        var path = Trail.Lay(terrain, center, 0, 1337);
        var editor = new MapEditor(new MapDocument());
        var brush = new MapBrush(4, 0.5f, 1f);
        var segment = center + new Vector2(0, -25);
        editor.BeginGesture();
        for (int i = 0; i <= 20; i++) editor.PaintPath(segment + new Vector2(i, 0), brush, false, path.Wear);
        editor.EndGesture();
        var paths = new MapPaths(path, editor.Snapshot.Paths);
        Require(paths.Wear(segment.X + 10, segment.Y) > 0.99f && paths.Bare(segment.X + 10, segment.Y) > 0.99f, "sentiero dipinto non continuo al centro");
        Require(paths.Wear(segment.X + 10, segment.Y + 3) is > 0f and < 1f, "bordo del sentiero senza sfumatura");
        Near(paths.Wear(segment.X + 10, segment.Y + 20), path.Wear(segment.X + 10, segment.Y + 20), 0f, "sentiero esterno cambiato");
        editor.PaintPath(segment + new Vector2(10, 0), brush, true, path.Wear);
        paths = new MapPaths(path, editor.Snapshot.Paths);
        Require(paths.Wear(segment.X + 10, segment.Y) < 0.01f && paths.Bare(segment.X + 10, segment.Y) < 0.01f, "gomma non cancella il percorso");
        var naturalMiddle = path.Points[path.Points.Count / 3];
        editor.PaintPath(naturalMiddle, new(8, 0.3f, 1f), true, path.Wear);
        paths = new MapPaths(path, editor.Snapshot.Paths);
        Require(paths.Wear(naturalMiddle.X, naturalMiddle.Y) < 0.01f, "gomma non cancella il sentiero procedurale");

        var palette = new[] { new MapPaletteEntry(TreeModels.VariantOf(TreeModels.Decoration.Daisies), 30), new MapPaletteEntry(TreeModels.VariantOf(TreeModels.Decoration.Tulips), 70) };
        var a = new MapEditor(new MapDocument()); var b = new MapEditor(new MapDocument());
        var patch = a.AddPatch(terrain, center, new(20, 0.4f, 1f), palette, 100);
        var again = b.AddPatch(terrain, center, new(20, 0.4f, 1f), palette, 100);
        Require(patch.Count == 100 && patch.Count(o => o.Variant == palette[0].Variant) == 30 && patch.Count(o => o.Variant == palette[1].Variant) == 70, "percentuali della macchia non rispettate");
        Require(patch.SequenceEqual(again), "macchie non riproducibili");
        Require(patch.All(o => Vector2.Distance(center, new(o.Position.X, o.Position.Z)) <= 20 && MathF.Abs(o.Position.Y - terrain.Height(o.Position.X, o.Position.Z)) < 0.04f), "piante fuori raggio o staccate da terra");
        static float Closest(IReadOnlyList<MapObject> plants) => plants.SelectMany((p, i) => plants.Skip(i + 1)
            .Select(q => Vector2.Distance(new(p.Position.X, p.Position.Z), new(q.Position.X, q.Position.Z)))).DefaultIfEmpty(float.PositiveInfinity).Min();
        Require(Closest(patch) >= 1.2f, "ciuffi di fiori ancora sovrapposti");
        var overlapping = b.AddPatch(terrain, center + new Vector2(4, 0), new(20, 0.4f, 1f), palette, 100);
        Require(overlapping.Count > 0 && Closest(again.Concat(overlapping).ToArray()) >= 1.2f, "passaggi vicini accumulano fiori senza distanza");
        var grove = new MapEditor(new MapDocument());
        var trees = grove.AddPatch(terrain, center, new(20, 0.4f, 1f), [new(0, 100)], 8, scaleVariation: 0);
        Require(trees.Count == 8 && Closest(trees) >= 6.48f - 0.001f, "chiome della macchia di alberi troppo fitte");
        var moreTrees = grove.AddPatch(terrain, center, new(20, 0.4f, 1f), [new(0, 100)], 120, scaleVariation: 0);
        Require(moreTrees.Count < 120 && Closest(trees.Concat(moreTrees).ToArray()) >= 6.48f - 0.001f, "ripassare sul boschetto annulla la spaziatura");
        a.Add(new(0, MapObjectKind.AnimalGroup, 0, new(center.X, terrain.Height(center.X, center.Y), center.Y), Vector3.One, Count: 7, Roam: 8));
        a.Sculpt(terrain, center, new(8, 0.7f, 2f), TerrainBrush.Raise, 0.3f, 0);
        a.PaintPath(segment, brush, false, path.Wear);
        string folder = Path.Combine(Path.GetTempPath(), "alone-landscape-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(folder, "map.json");
        try
        {
            MapStorage.Write(a, file);
            var loaded = MapStorage.Load(1337, file);
            Require(loaded.Snapshot.Document(1337).Terrain.SequenceEqual(a.Snapshot.Document(1337).Terrain) && loaded.Snapshot.Document(1337).Paths.SequenceEqual(a.Snapshot.Document(1337).Paths), "terreno o percorsi persi dal file");
            Require(loaded.Snapshot.AnimalGroups.Single().Count == 7 && loaded.Snapshot.AnimalGroups.Single().Roam == 8, "impostazioni del gruppo perse");
            File.WriteAllText(file, "{\"Seed\":1337,\"Objects\":[],\"Hidden\":[]}");
            var old = MapStorage.Load(1337, file);
            Require(old.Snapshot.Terrain.Empty && old.Snapshot.Paths.Empty, "mappa precedente non carica i valori predefiniti");
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }

        var groups = a.Snapshot.AnimalGroups.ToArray();
        var pigs = new Pigs(terrain, new Ground(terrain, new Blocks(terrain)), 1337);
        pigs.SetAuthored(groups);
        pigs.Preview(new(center.X, terrain.Height(center.X, center.Y) + 10, center.Y), 0.02f);
        Require(pigs.All.Count(p => p.GroupId == groups[0].Id) == 7, "numero di animali del gruppo non rispettato");
        for (int i = 0; i < 600; i++) pigs.Preview(new(center.X, terrain.Height(center.X, center.Y) + 10, center.Y), 1f / 30f);
        Require(pigs.All.All(p => Vector2.Distance(new(p.Position.X, p.Position.Z), center) < 9f), "gruppo fuori dall'area assegnata");
    }

    public static void CarriedWeapons()
    {
        // The tools (1, 2, 3), then the empty hand; the lantern is not among them but in the left
        // hand (F), whatever the right one holds.
        var carried = new Carried();
        Require(carried.Held == Weapon.Sword && carried.Owned.Count == 4 && carried.Tools.SequenceEqual([Weapon.Sword, Weapon.Pickaxe, Weapon.Axe]) && !carried.LanternLit,
            "non si parte con la spada in mano, il piccone, l'ascia e la lanterna spenta");
        carried.Scroll(1);
        Require(carried.Held == Weapon.Pickaxe, "la rotellina non passa dalla spada al piccone");
        carried.Scroll(1);
        Require(carried.Held == Weapon.Axe, "la rotellina non passa dal piccone all'ascia");
        carried.Scroll(1);
        Require(carried.HeldIndex == -1, "la rotellina non svuota la mano dopo l'ascia");
        carried.Scroll(1);
        Require(carried.Held == Weapon.Sword, "la rotellina non rimette la spada");
        carried.Scroll(-1);
        Require(carried.HeldIndex == -1, "la rotellina al contrario non svuota la mano");
        carried.Hold(1);
        Require(carried.Held == Weapon.Pickaxe, "il tasto 2 non prende il piccone");
        carried.Hold(2);
        Require(carried.Held == Weapon.Axe, "il tasto 3 non prende l'ascia");
        carried.Hold(3);
        Require(carried.Held == Weapon.Axe, "un tasto senza attrezzo cambia la mano");
        carried.Hold(0);
        Require(carried.Held == Weapon.Sword, "il tasto 1 non prende la spada");
        carried.ToggleLantern();
        Require(carried.LanternLit && carried.Held == Weapon.Sword, "la lanterna non si prende nella mano sinistra, o toglie la spada");
        Require(!carried.Add(Weapon.Sword) && carried.Owned.Count == 4, "la stessa arma due volte");
        // What is held and the lantern are saved (a slot of the old inventory held reads as the empty hand); a save without weapons is a fresh start.
        carried.Hold(2);
        var again = new Carried();
        again.Load(JsonSerializer.Deserialize<CarriedSave>(JsonSerializer.Serialize(carried.Save())));
        Require(again.Held == Weapon.Axe && again.LanternLit && again.Owned.Count == 4, "l'attrezzo in mano o la lanterna non si salvano");
        again.Load(new CarriedSave { Owned = [Weapon.Sword, Weapon.Pickaxe, Weapon.Axe], Held = 7 });
        Require(again.HeldIndex == -1, "una casella dell'inventario di prima resta in mano");
        carried.Empty();
        again.Load(JsonSerializer.Deserialize<CarriedSave>(JsonSerializer.Serialize(carried.Save())));
        Require(again.HeldIndex == -1, "la mano vuota non si salva");
        again.Load(new CarriedSave { Owned = [Weapon.Sword], Held = 0 });
        Require(again.Held == Weapon.Sword && again.Owned.Contains(Weapon.Pickaxe) && again.Owned.Contains(Weapon.Axe) && again.Owned.Contains(Weapon.Lantern), "un salvataggio di prima di piccone, ascia e lanterna non li riceve");
        again.Load(null);
        Require(again.Held == Weapon.Sword && !again.LanternLit, "un salvataggio senza armi non riparte dalla spada");
        again.Load(JsonSerializer.Deserialize<SaveData>("{}")!.Carried);
        Require(again.Held == Weapon.Sword, "un salvataggio vecchio non riparte dalla spada");
    }

    public static void MapFiles()
    {
        // (Unless ALONE_MAP or ALONE_SAVE=none say otherwise, which this check leaves alone.)
        if (Environment.GetEnvironmentVariable("ALONE_MAP") is null && Environment.GetEnvironmentVariable("ALONE_SAVE") != "none")
        {
            string path = MapStorage.PathFor(4242)!;
            Require(Path.GetDirectoryName(path) == MapStorage.Folder && Path.GetFileName(path) == "mappa-4242.json", $"mappa del seme 4242 in {path}");
            Require(MapStorage.Folder.EndsWith(Path.Combine("Alone", "maps")), $"cartella delle mappe: {MapStorage.Folder}");
        }
        string folder = Path.Combine(Path.GetTempPath(), "alone-mapfile-" + Guid.NewGuid().ToString("N"));
        try
        {
            var map = new MapEditor(new MapDocument { Seed = 777 });
            map.SetSpawn(new Vector3(10, 20, 30));
            string file = Path.Combine(folder, "isola.json");
            Require(MapStorage.Write(map, file), "mappa non scritta");
            var loaded = MapStorage.LoadFile(file);
            Require(loaded.Seed == 777 && loaded.Snapshot.Spawn == new Vector3(10, 20, 30), "la mappa letta dal file perde il seme o la partenza");
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    public static void VillageTest()
    {
        var terrain = new TerrainField(1337);
        var start = WorldScene.FindSpawn(terrain);
        var trail = Trail.Lay(terrain, start + new Vector2(4f, 0f), 0f, 1337);
        var village = Village.Near(terrain, start, trail.Distance);
        Require(village is not null, "nessun posto per il villaggio vicino alla partenza");
        var v = village!;
        float away = Vector2.Distance(v.Center, start);
        Require(away is >= 29.9f and <= 150f && trail.Distance(v.Center.X, v.Center.Y) > 20f, $"villaggio a {away} m dalla partenza, {trail.Distance(v.Center.X, v.Center.Y)} m dal sentiero");
        terrain.SetSites([v.Site]);
        Require(v.Site.Level > TerrainField.WaterLevel + 1f, "il villaggio è in acqua");
        Require(v.Houses.Count >= 4, $"solo {v.Houses.Count} case");
        // Every house on level ground, under its own footprint, apart from the others and off the street.
        foreach (var house in v.Houses)
        {
            var front = new Vector2(MathF.Cos(house.Facing), MathF.Sin(house.Facing));
            var aside = new Vector2(-front.Y, front.X);
            foreach (var (f, a2) in new[] { (0f, 0f), (1f, 1f), (-1f, 1f), (1f, -1f), (-1f, -1f) })
            {
                var corner = house.Center + front * (f * house.HalfDepth) + aside * (a2 * house.HalfWidth);
                Near(terrain.Height(corner.X, corner.Y), v.Site.Level, 0.001f, "il terreno sotto una casa non è piano");
            }
            Require(Vector2.Distance(house.Center, v.Center) > 3f + house.HalfDepth, "una casa sulla strada");
            foreach (var other in v.Houses)
                if (other != house)
                    Require(Vector2.Distance(other.Center, house.Center) > MathF.Max(house.HalfWidth, other.HalfWidth) * 2f, "due case si sovrappongono");
        }
        // Its pieces all read, with the pack's pictures, the roofs over one or two storeys.
        float top = float.MinValue;
        foreach (var piece in v.Pieces)
        {
            var model = BuildingKit.Piece(piece.Name);
            Require(model.Count > 0 && model.Count % BuildingKit.Stride == 0, $"pezzo {piece.Name} vuoto");
            for (int i = 0; i < model.Count; i += BuildingKit.Stride)
            {
                Require(model[i + 12] >= -1f && model[i + 12] < KitAtlas.Pictures.Length, $"pezzo {piece.Name}: figura {model[i + 12]} fuori dall'atlante");
                top = MathF.Max(top, Vector3.Transform(new Vector3(model[i], model[i + 1], model[i + 2]), piece.Place).Y);
            }
        }
        Require(v.Pieces.Count > 300 && top - v.Site.Level is > 9f and < 14f, $"{v.Pieces.Count} pezzi, tetti fino a {top - v.Site.Level} m");
        // The walls block the way, but not the doorway (the first house's door is in the middle of
        // its front): walking at the door from outside leads in; walking at a wall stops at it.
        var first = v.Houses[0];
        var ahead = new Vector2(MathF.Cos(first.Facing), MathF.Sin(first.Facing));
        var across = new Vector2(-ahead.Y, ahead.X);
        Vector3 Walk(Vector2 from, Vector2 to)
        {
            var p = new Vector3(from.X, v.Site.Level, from.Y);
            for (int i = 1; i <= 200; i++)
            {
                var step = (to - from) / 200f;
                p += new Vector3(step.X, 0f, step.Y);
                v.ResolveCollision(ref p, Player.BodyRadius);
            }
            return p;
        }
        var inside = first.Center + across * 0.1f;
        var throughDoor = Walk(first.Center + ahead * (first.HalfDepth + 2f) + across * 0.1f, inside);
        Require(Vector2.Distance(new Vector2(throughDoor.X, throughDoor.Z), inside) < 0.3f, "dalla porta non si entra");
        var atWall = Walk(first.Center + ahead * (first.HalfDepth + 2f) + across * 1.5f, first.Center + across * 1.5f);
        float stopped = Vector2.Dot(new Vector2(atWall.X, atWall.Z) - first.Center, ahead);
        Require(stopped > first.HalfDepth, $"si attraversa il muro: fermi a {stopped} m dal centro (il muro a {first.HalfDepth})");
        var flying = new Vector3(first.Center.X, v.Site.Level + 20f, first.Center.Y);
        var before = flying;
        v.ResolveCollision(ref flying, Player.BodyRadius);
        Require(flying == before, "in volo sopra le case i muri fermano");
        // Nothing grows on the street nor in the houses.
        Require(v.Covers(v.Center.X, v.Center.Y, 0f) && v.Covers(first.Center.X, first.Center.Y, 0f), "erba sulla strada o in casa");
    }

    public static void SkeletonsOfTheNight()
    {
        Require(MathF.Abs(Skeletons.BlowDamage * 5f - Vitals.Max) < 1e-3f && Skeletons.Health == 10f, "i colpi per morire non sono 5 e 10");
        var terrain = new TerrainField(1337);
        var start = WorldScene.FindSpawn(terrain);
        var ground = new Ground(terrain, new Blocks(terrain));
        using var trees = new TreeField(terrain, 1337);
        var center = new Vector3(start.X, terrain.Height(start.X, start.Y), start.Y);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        trees.Update(center);
        while (!trees.Ready && watch.Elapsed.TotalSeconds < 20) { Thread.Sleep(10); trees.Update(center); }
        var skeletons = new Skeletons(terrain, ground, trees, 1337);
        const float dt = 0.05f;
        float Run(Vector3 player, bool night, float seconds, bool here = true)
        {
            float hurt = 0f;
            for (float t = 0; t < seconds; t += dt) hurt += skeletons.Update(player, here, night, dt);
            return hurt;
        }
        // At night groups of one to three, assorted, rise round the player, 30-45 m away, unaware of it.
        var risen = new List<(Vector2 Home, int Count)>();
        skeletons.Risen = (home, count) => risen.Add((home, count));
        var feet = new Vector2(center.X, center.Z);
        Run(center + new Vector3(0f, 200f, 0f), night: true, 40f, here: false);
        Require(risen.Count >= 2 && skeletons.All.Count <= 9, $"di notte {risen.Count} gruppi, {skeletons.All.Count} scheletri");
        foreach (var (home, count) in risen)
        {
            float away = Vector2.Distance(home, feet);
            Require(away is >= Skeletons.SpawnNear - 0.1f and <= Skeletons.SpawnFar + 0.1f && count is >= 1 and <= 3,
                $"un gruppo di {count} sorge a {away:0.0} m");
        }
        foreach (var g in skeletons.All.GroupBy(k => k.Home))
            Require(g.Select(k => k.Kind).Distinct().Count() == g.Count(), $"un gruppo di {g.Count()} non assortito");
        Require(skeletons.All.All(k => !k.Aware), "appena sorti sanno gia' del giocatore");
        // Unaware, they wander about where they rose.
        Run(center + new Vector3(0f, 200f, 0f), night: true, 40f, here: false);
        foreach (var k in skeletons.All)
        {
            float off = Vector2.Distance(new(k.Position.X, k.Position.Z), k.Home);
            Require(off < 8f + 3.5f, $"uno scheletro si allontana {off:0.0} m da dove e' sorto");
        }
        skeletons.Risen = null;
        skeletons.Clear();
        skeletons.Rising = false; // (from here on only those summoned)
        // Three that see the player keep apart round it (they used to crowd), each at its own pace.
        var at = new Vector3(start.X + 12f, terrain.Height(start.X + 12f, start.Y), start.Y);
        var three = Enumerable.Range(0, 3).Select(i => skeletons.Summon((Skeletons.Kind)i, at + new Vector3(0f, 0f, i * 0.2f), new Vector2(at.X, at.Z))).ToList();
        Run(center, night: true, 8f);
        for (int i = 0; i < 3; i++)
        for (int j = i + 1; j < 3; j++)
            Require(Vector2.Distance(new(three[i].Position.X, three[i].Position.Z), new(three[j].Position.X, three[j].Position.Z)) > 1.3f, "gli scheletri si ammassano");
        Require(three.Select(k => k.Pace).Distinct().Count() == 3, "gli scheletri hanno la stessa velocità");
        skeletons.Clear();
        // Unaware, one notices the player only near and in front of it (or struck).
        Skeletons.Skeleton Unaware(float x, float heading)
        {
            var p = new Vector3(start.X + x, 0f, start.Y);
            p.Y = terrain.Height(p.X, p.Z);
            var k = skeletons.Summon(Skeletons.Kind.Rogue, p, new Vector2(p.X, p.Z));
            (k.Aware, k.State, k.Heading) = (false, Skeletons.State.Idle, heading);
            return k;
        }
        var turned = Unaware(5f, 0f); // (facing away)
        Run(center, night: true, 0.8f);
        Require(!turned.Aware && turned.State == Skeletons.State.Idle, "girato di spalle si accorge del giocatore");
        skeletons.Clear();
        var facing = Unaware(5f, MathF.PI);
        Run(center, night: true, 0.2f);
        Require(facing.Aware && facing.State == Skeletons.State.Chasing, "rivolto verso il giocatore vicino non se ne accorge");
        skeletons.Clear();
        var distant = Unaware(Skeletons.NoticeRange + 3f, MathF.PI);
        Run(center, night: true, 0.2f);
        Require(!distant.Aware, "si accorge del giocatore da lontano");
        skeletons.Clear();
        var struck = Unaware(1.2f, 0f);
        Require(skeletons.Strike(center, 0f, 2.3f) && struck.Aware, "colpito non si accorge del giocatore");
        skeletons.Clear();
        // One that sees the player follows; at contact it swings: five blows take all the health.
        var s = skeletons.Summon(Skeletons.Kind.Warrior, at, new Vector2(at.X, at.Z));
        float hurt = Run(center, night: true, 2f);
        Require(s.State == Skeletons.State.Chasing && Vector2.Distance(new(s.Position.X, s.Position.Z), start) < 11f, $"lo scheletro non insegue ({s.State}, a {Vector2.Distance(new(s.Position.X, s.Position.Z), start)} m)");
        for (float t = 0; t < 25f; t += dt)
        {
            hurt += skeletons.Update(center, true, true, dt);
        }
        Require(hurt >= Vitals.Max, $"in 27 s accanto non toglie tutta la salute ({hurt})");
        // Every valid sword hit hurts; ten hits fell it.
        int landed = 0;
        for (int i = 0; i < 60 && s.Alive; i++)
        {
            s.State = Skeletons.State.Chasing;
            s.Position = center + new Vector3(1.2f, 0f, 0f);
            if (skeletons.Strike(center, MathF.Atan2(s.Position.Z - center.Z, s.Position.X - center.X), 2.3f)) landed++;
            Run(center, night: true, 0.3f);
        }
        Require(!s.Alive && landed == 10, $"cade dopo {landed} colpi andati a segno (vivo: {s.Alive})");
        Run(center, night: true, 6f);
        Require(!skeletons.All.Contains(s), "lo scheletro abbattuto non sparisce");
        // Left behind by more than 50 m it goes back to its wood.
        s = skeletons.Summon(Skeletons.Kind.Minion, at, new Vector2(at.X, at.Z));
        Run(center, night: true, 2.5f); // (it rises from the ground first)
        Require(s.State is Skeletons.State.Chasing or Skeletons.State.Attacking, "il secondo non insegue");
        var far = center + new Vector3(-60f, 0f, 0f);
        Run(far with { Y = terrain.Height(far.X, far.Z) }, night: true, 1f);
        Require(s.State is Skeletons.State.Returning or Skeletons.State.Idle, $"a 60 m non perde il giocatore ({s.State})"); // (back on its wood's edge already, or on its way)
        // At dawn it runs to the middle of its wood and sinks there.
        Run(far, night: false, 20f);
        Require(skeletons.All.Count == 0, "all'alba non spariscono");
    }

    public static void MenuNavigates()
    {
        var menu = new Menu();
        Require(!menu.Open, "il menu parte aperto");
        menu.Show();
        Require(menu.Open && menu.Current == Menu.Page.Main && menu.Index == 0, "il menu non si apre sulla prima voce");
        Require(menu.Press(Key.Up, false) == MenuAction.None && menu.Index == 5, "la freccia su non gira");
        Require(menu.Press(Key.Enter, false) == MenuAction.Quit, "Esci non esce");
        menu.Press(Key.Tab, false);
        menu.Press(Key.Tab, true);
        Require(menu.Index == 5, "Tab e Maiusc+Tab non si annullano");

        // Graphics and settings toggles, and back.
        menu.Show();
        menu.Press(Key.Down, false); menu.Press(Key.Down, false); menu.Press(Key.Down, false);
        menu.Press(Key.Enter, false);
        Require(menu.Current == Menu.Page.Graphics, "Grafica non si apre");
        Require(menu.Press(Key.Enter, false) == MenuAction.ToggleVSync, "la prima voce di Grafica non è il vsync");
        menu.Press(Key.Down, false);
        Require(menu.Press(Key.Enter, false) == MenuAction.ToggleFullscreen, "la seconda voce di Grafica non è lo schermo intero");
        Require(menu.Press(Key.Escape, false) == MenuAction.None && menu.Current == Menu.Page.Main && menu.Index == 3, "Esc non torna sulla voce Grafica");
        menu.Press(Key.Down, false); menu.Press(Key.Enter, false);
        Require(menu.Press(Key.Enter, false) == MenuAction.ToggleSaveWorld, "Settings non cambia il salvataggio del mondo");
        Require(menu.Press(Key.Left, false) == MenuAction.None && menu.Press(Key.Down, false) == MenuAction.None
            && menu.Press(Key.Enter, false) == MenuAction.ToggleSaveWorld, "Settings ha altre voci oltre al salvataggio del mondo");
        menu.Press(Key.Escape, false);

        // A new game with a typed seed.
        menu.Show();
        menu.Press(Key.Enter, false);
        Require(menu.Current == Menu.Page.NewGame && menu.Seed == SaveData.DefaultSeed, "Nuova partita non propone il seme standard");
        for (int i = 0; i < 4; i++) menu.Press(Key.Backspace, false);
        Require(menu.SeedText == "" && menu.Seed == SaveData.DefaultSeed, "un seme vuoto non è quello standard");
        foreach (char c in "-4x2") menu.Char(c);
        Require(menu.SeedText == "-42", $"seme digitato: {menu.SeedText}");
        foreach (char c in "1234567890") menu.Char(c);
        Require(menu.SeedText.Count(char.IsAsciiDigit) == 9, "il seme supera le nove cifre");
        menu.InputActive = false;
        menu.Char('7');
        Require(menu.SeedText.Count(char.IsAsciiDigit) == 9, "si scrive nel menu senza focus");
        menu.InputActive = true;
        for (int i = 0; i < 7; i++) menu.Press(Key.Backspace, false);
        Require(menu.Press(Key.Enter, false) == MenuAction.NewGame && menu.Seed == -42 && !menu.Open, "Invio non avvia la partita col seme digitato");

        menu.Show();
        Require(menu.Press(Key.Escape, false) == MenuAction.Close && !menu.Open, "Esc non chiude il menu");

        // Carica mappa: the maps the game lists; Enter on one loads it, with none nothing happens.
        menu.Show();
        menu.Press(Key.Down, false); menu.Press(Key.Down, false);
        menu.Press(Key.Enter, false);
        Require(menu.Current == Menu.Page.Maps, "Carica mappa non si apre");
        Require(menu.Press(Key.Enter, false) == MenuAction.None && menu.Open, "senza mappe Carica mappa fa qualcosa");
        Require(menu.Press(Key.Escape, false) == MenuAction.None && menu.Current == Menu.Page.Main && menu.Index == 2, "Esc non torna sulla voce Carica mappa");
        menu.Maps = ["isola", "valle", "deserto"];
        menu.Press(Key.Enter, false);
        menu.Press(Key.Down, false); menu.Press(Key.Down, false); menu.Press(Key.Down, false);
        Require(menu.MapIndex == 0, "l'elenco delle mappe non gira");
        menu.Press(Key.Down, false);
        Require(menu.Press(Key.Enter, false) == MenuAction.LoadMap && menu.MapIndex == 1 && !menu.Open, "Invio non carica la mappa scelta");
    }

    public static void EditorMaps()
    {
        var editor = new MapEditor(new MapDocument { Seed = 1337 });
        var original = new TreeInstance(new Vector3(-12, 30, -8), 0.4f, 1.2f, 0);
        var target = MapObject.From(original);
        var untouched = original with { Position = original.Position + Vector3.UnitX * 4f };
        var moved = editor.Replace(target, target with { Position = new Vector3(96, 30, -8), Yaw = 1.5f })!;
        Require(editor.Dirty && moved.Id > 0, "spostamento non registrato");
        var cell = editor.Snapshot.Trees(-1, -1, [original, untouched]);
        Require(cell.SequenceEqual([untouched]), "l'albero originale ricompare o il vicino cambia");
        Require(editor.Snapshot.Trees(3, -1, []).Single() == moved.Tree, "l'albero non passa nella nuova cella");
        Require(editor.Snapshot.Identify(MapObject.From(moved.Tree)).Id == moved.Id, "persa identita' dell'albero spostato");
        var oldSnapshot = editor.Snapshot;
        editor.Replace(moved, null);
        Require(editor.Snapshot.Trees(3, -1, []).Length == 0 && editor.Snapshot.Trees(-1, -1, [original]).Length == 0,
            "eliminando l'albero spostato torna l'originale");
        Require(oldSnapshot.Trees(3, -1, []).Length == 1, "un comando modifica una snapshot gia' letta dai worker");
        Require(editor.Undo() && ReferenceEquals(editor.Snapshot, oldSnapshot), "annulla non ripristina lo spostamento");
        Require(editor.Undo() && !editor.Dirty && editor.Snapshot.Trees(-1, -1, [original]).Single() == original,
            "annulla non torna al procedurale originale");
        Require(editor.Redo() && editor.Redo(), "ripristina non rifà i comandi");
        editor.Undo();
        var copy = editor.Add(moved with { Position = moved.Position + Vector3.UnitZ * 5f });
        Require(copy.Id != moved.Id && !editor.CanRedo, "copia senza identita' nuova o ramo redo non cancellato");
        editor.SetSpawn(new Vector3(-10, 30, -12));
        var rock = new Stones.Stone(2, new Vector3(-0.2f, 25, -0.3f), 1, 0.1f, new(1.5f, 0.8f, 1f), 0.9f);
        editor.Replace(MapObject.From(rock), null);
        Require(editor.Snapshot.StonesIn(0, 0, [rock]).Count == 0, "roccia oltre il bordo della cella non rimossa");
        var placedRock = editor.Add(MapObject.From(rock) with { Position = new Vector3(49, 25, 49) });
        Require(editor.Snapshot.StonesIn(1, 1, []).Single() == placedRock.Stone, "roccia aggiunta non composta");
        string folder = Path.Combine(Path.GetTempPath(), "alone-editor-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(folder, "map.json");
        try
        {
            Require(MapStorage.Write(editor, file) && !editor.Dirty, "salvataggio non riuscito");
            var loaded = MapStorage.Load(1337, file);
            Require(loaded.Snapshot.Document(1337).Objects.SequenceEqual(editor.Snapshot.Document(1337).Objects)
                && loaded.Snapshot.Document(1337).Hidden.SequenceEqual(editor.Snapshot.Document(1337).Hidden)
                && loaded.Snapshot.Spawn == editor.Snapshot.Spawn, "mappa ricaricata diversa (posizioni, rotazioni, scala, rimozioni o partenza)");
            bool rejected = false;
            try { MapStorage.Load(42, file); } catch (InvalidDataException) { rejected = true; }
            Require(rejected, "mappa applicata a un altro seme");
            Require(editor.Undo() && editor.Dirty && editor.Redo() && !editor.Dirty, "stato salvato errato dopo annulla e ripristina");
            var invalid = loaded.Snapshot.Document(1337);
            invalid.Objects.Add(placedRock with { Id = 987, Scale = new Vector3(float.NaN) });
            rejected = false;
            try { _ = new MapEditor(invalid); } catch (InvalidDataException) { rejected = true; }
            Require(rejected, "scala non finita accettata");
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }

        // A pending generation result must be composed with the CURRENT map, and cell eviction
        // must not forget authored additions. These paths share TreeField's composition on arrival.
        var field = new TreeField(new TerrainField(1337), 1337);
        var center = copy.Position;
        field.Update(center);
        field.SetMap(editor.Snapshot); // commands can arrive while the natural cells are being built
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!field.Loaded(center, 1f) && watch.Elapsed.TotalSeconds < 15) { Thread.Sleep(10); field.Update(center); }
        Require(field.All.Contains(copy.Tree), "oggetto perso quando arriva la generazione in background");
        field.Gather(copy.Tree);
        Require(!field.All.Contains(copy.Tree) && editor.Snapshot.Trees(3, -1, []).Contains(copy.Tree), "la prova altera la mappa originale");
        var restored = new TreeField(new TerrainField(1337), 1337);
        restored.SetMap(editor.Snapshot); restored.Update(center);
        watch.Restart();
        while (!restored.Loaded(center, 1f) && watch.Elapsed.TotalSeconds < 15) { Thread.Sleep(10); restored.Update(center); }
        Require(restored.All.Contains(copy.Tree), "albero abbattuto nella prova perso al ripristino della mappa");
    }

    public static void EditorRays()
    {
        var camera = new EditorCamera { Position = new Vector3(-660, 100, -549), Yaw = 0.7f, Pitch = -0.6f };
        Near(Vector3.Distance(camera.Ray(new Vector2(640, 360), new Vector2(1280, 720), 1.2f), camera.Look), 0f, 1e-5f, "raggio centrale");
        Require(Vector3.Dot(camera.Ray(new Vector2(1000, 360), new Vector2(1280, 720), 1.2f), camera.Right) > 0f, "mouse a destra punta a sinistra");
        Require(camera.Ray(new Vector2(640, 100), new Vector2(1280, 720), 1.2f).Y > camera.Look.Y, "mouse in alto punta in basso");
        var terrain = new TerrainField(1337);
        var origin = new Vector3(-660, terrain.Height(-660, -549) + 50, -549);
        var hit = EditorCamera.GroundHit(terrain, origin, -Vector3.UnitY);
        Require(hit is not null, "il raggio non trova il terreno");
        Near(hit!.Value.Y, terrain.Height(-660, -549), 0.002f, "punto sul terreno");
        Require(EditorCamera.GroundHit(terrain, origin, Vector3.UnitY) is null, "raggio verso il cielo trova terreno");
        Near(EditorCamera.BoxHit(new Vector3(0, 2, 0), -Vector3.UnitY, new(-1), new(1)) ?? -1, 1f, 1e-5f, "raggio parallelo a due facce");
        Require(EditorCamera.BoxHit(new Vector3(2, 2, 0), -Vector3.UnitY, new(-1), new(1)) is null, "raggio esterno seleziona oggetto");
    }

    public static void EditorKeyboardTravel()
    {
        // Exercise the editor's actual input handler without constructing a window or GL resources.
        var game = (EditorApp)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(EditorApp));
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        void Set(string name, object value) => typeof(EditorApp).GetField(name, flags)!.SetValue(game, value);
        var keyboard = System.Reflection.DispatchProxy.Create<IKeyboard, EditorCheckKeyboard>();
        var keys = ((EditorCheckKeyboard)keyboard).Held;
        var terrain = new TerrainField(1337);
        var camera = new EditorCamera { Position = new(-660, 500, -549), Pitch = 0f };
        Set("_keyboard", keyboard); Set("_terrainField", terrain); Set("_editorCamera", camera);
        Set("_windowFocused", true);
        var move = typeof(EditorApp).GetMethod("MoveEditorCamera", flags)!;
        Vector3 Step(params Key[] held)
        {
            keys.Clear(); keys.UnionWith(held);
            var before = camera.Position;
            move.Invoke(game, [0.1f]);
            return camera.Position - before;
        }
        Set("_mouseCaptured", true);
        Near(Step(Key.W).X, 2.4f, 0.001f, "W con destro");
        for (int edit = 0; edit < 12; edit++)
        {
            Set("_leftGesture", true);
            Near(Step(Key.W).Length(), 0f, 0.001f, "la camera si muove durante un trascinamento");
            Set("_leftGesture", false); Set("_mouseCaptured", false);
            Near(Step(Key.W).X, 2.4f, 0.001f, "W dopo editing col puntatore libero");
            Near(Step(Key.S).X, -2.4f, 0.001f, "S col puntatore libero");
            Near(Step(Key.A).Z, -2.4f, 0.001f, "A col puntatore libero");
            Near(Step(Key.D).Z, 2.4f, 0.001f, "D col puntatore libero");
        }
        Set("_windowFocused", false);
        Near(Step(Key.W).Length(), 0f, 0.001f, "movimento senza focus");
        Set("_windowFocused", true);
        Near(Step(Key.W).X, 2.4f, 0.001f, "W dopo ritorno del focus");
        Near(Step(Key.ControlLeft, Key.S).Length(), 0f, 0.001f, "Ctrl+S muove la camera");
        Near(Step(Key.SuperLeft, Key.D).Length(), 0f, 0.001f, "Cmd+D muove la camera");
        Near(Step(Key.E).Length(), 0f, 0.001f, "E per ruotare modifica la quota");
        Near(Step(Key.Space).Y, 2.4f, 0.001f, "Spazio non sale col puntatore libero");
        Set("_mouseCaptured", true);
        Near(Step(Key.E).Y, 2.4f, 0.001f, "destro+E non sale");
        Near(Step(Key.Q).Y, -2.4f, 0.001f, "destro+Q non scende");
        Near(Step(Key.W, Key.ShiftLeft).X, 7.2f, 0.001f, "Shift non accelera");
    }

    public static void EditorTravelSpeed()
    {
        var game = (EditorApp)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(EditorApp));
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        void Set(string name, object value) => typeof(EditorApp).GetField(name, flags)!.SetValue(game, value);
        void Call(string name, params object[] args) => typeof(EditorApp).GetMethod(name, flags)!.Invoke(game, args);
        var keyboard = System.Reflection.DispatchProxy.Create<IKeyboard, EditorCheckKeyboard>();
        var held = ((EditorCheckKeyboard)keyboard).Held;
        var camera = new EditorCamera { Position = new(0, 500, 0), Pitch = 0f };
        Set("_keyboard", keyboard); Set("_editorCamera", camera);
        Set("_input", System.Reflection.DispatchProxy.Create<IInputContext, EditorCheckInput>());
        Set("_terrainField", new TerrainField(1337)); Set("_windowFocused", true);
        var tabType = typeof(EditorApp).GetField("_editorTab", flags)!.FieldType;
        var categoryType = typeof(EditorApp).GetField("_editorCategory", flags)!.FieldType;
        Call("ChooseEditorAsset", MapObjectKind.Stone, 0);
        Set("_catalogVisibleRows", 3);
        for (int edit = 0; edit < 200; edit++)
        {
            Set("_editorTab", Enum.ToObject(tabType, edit % 3));
            Set("_editorCategory", Enum.ToObject(categoryType, edit % 5));
            held.Clear();
            if (edit % 3 == 1) held.Add(Key.AltLeft);
            if (edit % 3 == 2) held.Add(Key.ControlLeft);
            Call("ScrollEditor", -1f, true, false);   // terrain or object viewport
            Call("ScrollEditor", -1f, false, true);   // catalog
            Call("ScrollEditor", -1f, false, false);  // sidebar settings and margins
        }
        Near(camera.Speed, 24f, 0.001f, "la rotella durante l'editing rallenta la camera");
        held.Clear(); Set("_mouseCaptured", true);
        Call("ScrollEditor", -1f, true, false);
        Near(camera.Speed, 24f * MathF.Exp(-0.15f), 0.001f, "destro+rotella non regola piu' la velocita'");
        float chosen = camera.Speed; held.Add(Key.AltLeft);
        Call("ScrollEditor", -1f, true, false);
        Near(camera.Speed, chosen, 0.001f, "Alt+rotella durante la cattura modifica la velocita'");
        Set("_mouseCaptured", false); camera.Speed = 24f;
        float Travel(IEnumerable<double> frames, params Key[] keys)
        {
            camera.Position = new(0, 500, 0); held.Clear(); held.UnionWith(keys);
            foreach (double elapsed in frames) Call("UpdateEditorNavigation", elapsed);
            return camera.Position.Z;
        }
        Near(Travel(Enumerable.Repeat(1d / 60d, 60), Key.D), 24f, 0.002f, "spostamento laterale a 60 FPS");
        Near(Travel(Enumerable.Repeat(0.1d, 10), Key.D), 24f, 0.002f, "spostamento laterale rallentato a 10 FPS");
        Near(Travel(Enumerable.Repeat(0.2d, 5), Key.A), -24f, 0.002f, "spostamento laterale rallentato a 5 FPS");
        Near(Travel([0.01d, 0.09d, 0.2d, 0.03d, 0.17d, 0.5d], Key.D), 24f, 0.002f, "fotogrammi irregolari perdono distanza");
        Near(Travel(Enumerable.Repeat(0.1d, 10), Key.D, Key.ShiftLeft), 72f, 0.002f, "Shift rallenta con fotogrammi lunghi");
        Set("_windowFocused", false);
        Near(Travel([0.5d], Key.D), 0f, 0.002f, "tempo reale muove la camera senza focus");
    }

    public static void EditorPlacementPreview()
    {
        var game = (EditorApp)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(EditorApp));
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        void Set(string name, object? value) => typeof(EditorApp).GetField(name, flags)!.SetValue(game, value);
        object? Call(string name, params object[] args) => typeof(EditorApp).GetMethod(name, flags)!.Invoke(game, args);
        MapObject? Preview() => (MapObject?)typeof(EditorApp).GetProperty("EditorPlacementPreview", flags)!.GetValue(game);
        var map = new MapEditor(new MapDocument());
        var before = map.Snapshot;
        var point = new Vector3(-660, 25, -549);
        Set("_map", map); Set("_editing", true); Set("_windowFocused", true);
        Set("_editorTab", Enum.ToObject(typeof(EditorApp).GetField("_editorTab", flags)!.FieldType, 1));
        Set("_brushPoint", point); Set("_groupCount", 5); Set("_groupRoam", 10f);
        Call("ChooseEditorAsset", MapObjectKind.Stone, 2);
        var original = Preview()!;
        Require(original is { Kind: MapObjectKind.Stone, Variant: 2, Id: 0 }, "roccia non compare entrando nel terreno");
        Near(Vector3.Distance(original.Scale, new(1.4f, 0.8f, 1.2f)), 0f, 0.001f, "scala iniziale della roccia");
        Call("EditorObjectScroll", 1f, true, false);
        Call("EditorObjectScroll", 2f, false, true);
        var transformed = Preview()!;
        Near(transformed.Scale.X, original.Scale.X * 1.1f, 0.001f, "Alt+rotella non ingrandisce");
        Near(transformed.Yaw, MathF.PI / 6f, 0.001f, "Ctrl+rotella non ruota");
        Near(Vector3.Distance(transformed.Position, original.Position), 0f, 0.001f, "trasformare sposta l'anteprima");
        Require(ReferenceEquals(before, map.Snapshot) && !map.Dirty && !map.CanUndo, "anteprima modifica mappa o cronologia");
        Require((MapObject)Call("CreateEditorPlacement", point)! == transformed, "posa e anteprima hanno trasformazioni diverse");
        Set("_brushPoint", point + Vector3.UnitX * 8f);
        Near(Preview()!.Position.X, point.X + 8f, 0.001f, "anteprima non segue il mouse");
        Set("_brushPoint", null); Require(Preview() is null, "anteprima fuori dal canvas");
        Set("_brushPoint", point);
        Set("_mouseCaptured", true); Require(Preview() is null, "anteprima mentre si guarda col destro"); Set("_mouseCaptured", false);
        Set("_windowFocused", false); Require(Preview() is null, "anteprima senza focus"); Set("_windowFocused", true);
        Call("EditorObjectScroll", -1f, true, false);
        Near(Preview()!.Scale.X, original.Scale.X, 0.001f, "Alt+rotella non rimpicciolisce");
        Call("ChooseEditorAsset", MapObjectKind.Tree, TreeModels.VariantOf(TreeModels.Decoration.Lotus));
        Near(Preview()!.Position.Y, TerrainField.WaterLevel, 0.001f, "anteprima del loto non segue l'acqua");
        Near(Preview()!.Scale.X, 1f, 0.001f, "cambio categoria non ripristina la scala");
        var plants = new MapEditor(new MapDocument());
        var terrain = new TerrainField(1337);
        var patch = plants.AddPatch(terrain, new(-660, -549), new(20, 0.5f, 1f),
            [new(TreeModels.VariantOf(TreeModels.Decoration.Daisies), 100)], 8, scaleVariation: 0, baseScale: 2f, yaw: 0.5f);
        Require(patch.Count == 8 && patch.All(o => o.Scale == new Vector3(2f) && o.Yaw >= 0.5f), "macchie ignorano la scala/rotazione scelta");
        Set("_patchStrokeCenters", new List<Vector2>());
        Call("ChooseEditorObjectTool", false);
        Require(Preview() is null && ReferenceEquals(before, map.Snapshot), "cursore mantiene l'oggetto in mano o modifica la mappa");
        var categoryType = typeof(EditorApp).GetField("_editorCategory", flags)!.FieldType;
        for (int category = 0; category < 5; category++)
        {
            Call("EditorCategoryChoose", Enum.ToObject(categoryType, category));
            Require(Preview() is null, "cambiare categoria rimette un oggetto in mano al cursore");
        }
        Call("ChooseEditorObjectTool", true);
        Require(Preview() is null, "gomma mantiene un oggetto in mano");
    }

    public static void EditorCategoryErasers()
    {
        var terrain = new TerrainField(1337); var center = new Vector2(-660, -549);
        float y = terrain.Height(center.X, center.Y);
        var source = new MapEditor(new MapDocument());
        MapObject Plant(int variant, float dx = 0) => source.Add(new(0, MapObjectKind.Tree, variant, new(center.X + dx, y, center.Y), Vector3.One));
        var tree = Plant(0); var palm = Plant(TreeModels.VariantOf(TreeModels.Decoration.Palm));
        var flower = Plant(TreeModels.VariantOf(TreeModels.Decoration.Daisies)); var lotus = Plant(TreeModels.VariantOf(TreeModels.Decoration.Lotus));
        var reeds = Plant(TreeModels.VariantOf(TreeModels.Decoration.Reeds)); var outside = Plant(flower.Variant, 12);
        var rock = source.Add(new(0, MapObjectKind.Stone, 0, new(center.X, y, center.Y), Vector3.One));
        var group = source.Add(new(0, MapObjectKind.AnimalGroup, 0, new(center.X, y, center.Y), Vector3.One));
        int[][] expected = [[tree.Id, palm.Id], [flower.Id, lotus.Id], [reeds.Id], [rock.Id], [group.Id]];
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        for (int category = 0; category < 5; category++)
        {
            var editor = new MapEditor(source.Snapshot.Document(1337));
            using var trees = new TreeField(terrain, 1337); trees.SetMap(editor.Snapshot);
            TreeInstance[] naturalPlants = [new(new(center.X + 0.2f, y + 12f, center.Y), 0f, 1f, tree.Variant),
                new(new(center.X + 0.3f, y + 12f, center.Y), 0f, 1f, flower.Variant),
                new(new(center.X + 0.4f, TerrainField.WaterLevel, center.Y), 0f, 1f, lotus.Variant),
                new(new(center.X + 0.5f, y, center.Y), 0f, 1f, reeds.Variant)];
            var cells = (Dictionary<(int X, int Z), TreeInstance[]>)typeof(TreeField).GetField("_cells", flags)!.GetValue(trees)!;
            var cell = ((int)MathF.Floor(center.X / TreeField.CellSize), (int)MathF.Floor(center.Y / TreeField.CellSize));
            cells[cell] = editor.Snapshot.Trees(cell.Item1, cell.Item2, naturalPlants);
            var stones = new Stones(terrain, null, 1337, 10) { Map = editor.Snapshot };
            var ground = new Ground(terrain, new Blocks(terrain));
            var game = (EditorApp)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(EditorApp));
            void Set(string name, object value) => typeof(EditorApp).GetField(name, flags)!.SetValue(game, value);
            Set("_map", editor); Set("_terrainField", terrain); Set("_treeField", trees); Set("_stoneField", stones);
            Set("_pigs", new Pigs(terrain, ground, 1337)); Set("_rabbits", new Pigs(terrain, ground, 1337, Pigs.Rabbit)); Set("_chicks", new Pigs(terrain, ground, 1337, Pigs.Chick));
            Set("_objectEraseRadius", 4f);
            Set("_editorCategory", Enum.ToObject(typeof(EditorApp).GetField("_editorCategory", flags)!.FieldType, category));
            var before = editor.Snapshot;
            editor.BeginGesture();
            typeof(EditorApp).GetMethod("EraseEditorObjects", flags)!.Invoke(game, [center]);
            var remaining = editor.Snapshot.Document(1337).Objects;
            Require(expected[category].All(id => remaining.All(o => o.Id != id)), $"gomma categoria {category} non cancella i propri oggetti");
            Require(source.Snapshot.Document(1337).Objects.Where(o => !expected[category].Contains(o.Id)).All(remaining.Contains), $"gomma categoria {category} tocca un altro tipo o esce dal raggio");
            if (category < 3)
            {
                int[] variants = category == 0 ? [tree.Variant] : category == 1 ? [flower.Variant, lotus.Variant] : [reeds.Variant];
                Require(naturalPlants.All(p => editor.Snapshot.IsHidden(MapObject.From(p).Source) == variants.Contains(p.Variant)), "gomma non rispetta il tipo dei procedurali o ignora le piante alte/galleggianti");
            }
            int hiddenCount = editor.Snapshot.HiddenCount;
            typeof(EditorApp).GetMethod("EraseEditorObjects", flags)!.Invoke(game, [center]);
            Require(editor.Snapshot.HiddenCount == hiddenCount, "un secondo dab scambia un oggetto piazzato per una sorgente procedurale");
            editor.EndGesture();
            Require(editor.Undo() && ReferenceEquals(editor.Snapshot, before), "una passata della gomma non si annulla in un colpo");
            Require(editor.Redo(), "gomma non ripristinabile");
        }
        var map = new MapEditor(new MapDocument()); var initial = map.Snapshot;
        var natural = new MapObject(0, MapObjectKind.Tree, flower.Variant, new(center.X, y, center.Y), Vector3.One);
        map.BeginGesture();
        Require(map.RemoveAll([natural, natural with { Position = natural.Position + Vector3.UnitY }]) == 1, "gomma duplica la rimozione di una sorgente");
        var erased = map.Snapshot;
        Require(map.RemoveAll([natural]) == 0 && ReferenceEquals(map.Snapshot, erased), "ripassare crea modifiche vuote");
        map.CancelGesture(); Require(ReferenceEquals(map.Snapshot, initial), "Esc non annulla la gomma");
        map.RemoveAll([natural]);
        string folder = Path.Combine(Path.GetTempPath(), "alone-eraser-" + Guid.NewGuid().ToString("N"));
        try
        {
            string file = Path.Combine(folder, "map.json"); MapStorage.Write(map, file);
            var loaded = MapStorage.Load(1337, file);
            Require(loaded.Snapshot.Trees((int)MathF.Floor(center.X / 32f), (int)MathF.Floor(center.Y / 32f), [natural.Tree with { Position = natural.Position + Vector3.UnitY * 2f }]).Length == 0,
                "fiore cancellato ricompare al caricamento o cambiando quota");
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    public static void SaveRoundTrips()
    {
        var data = new SaveData
        {
            Seed = 99,
            MapFile = "isola.json",
            Vitals = new VitalsSave(61f),
            World = new WorldSave
            {
                Blocks = [new BlockSave(Resource.Glass, 1, 2, 3), new BlockSave(Resource.Wood, 4, 5, 6, BlockShape.Stair, 3)],
                PickedFruit = [new PickedFruitSave(1.5f, 2f, 3.5f, 123456789)],
            },
        };
        data.Options.SaveWorld = false;
        data.Options.CameraZoom = 1.75f;
        var back = JsonSerializer.Deserialize<SaveData>(JsonSerializer.Serialize(data))!;
        Require(back.Seed == 99 && back.MapFile == "isola.json" && back.Vitals == data.Vitals && !back.Options.SaveWorld && back.Options.CameraZoom == 1.75f, "seme, salute o opzioni persi");
        var previous = JsonSerializer.Deserialize<SaveData>("""{"Vitals":{"Health":61,"Hunger":27}}""")!;
        Require(previous.Vitals?.Health == 61f, "la salute di un salvataggio con fame non si legge");
        // (A save from when there was a bag and cubes on the ground: both are simply ignored.)
        var bagged = JsonSerializer.Deserialize<SaveData>("""{"Seed":7,"Slots":[{"Resource":6,"Count":3},null],"World":{"Drops":[{"Resource":6,"X":1,"Y":2,"Z":3}]}}""")!;
        Require(bagged.Seed == 7 && bagged.World is not null, "un salvataggio con la borsa non si legge");
        Require(back.World!.Blocks.SequenceEqual(data.World.Blocks) && back.World.PickedFruit[0] == data.World.PickedFruit[0], "mondo perso");
        // An old save (before health and fruit) still loads, with the defaults.
        var old = JsonSerializer.Deserialize<SaveData>("""{"Seed":5,"World":{"Blocks":[]}}""")!;
        Require(old.Vitals is null && old.MapFile is null && old.World!.PickedFruit.Count == 0 && old.Options.SaveWorld && old.Options.CameraZoom == 1f, "un salvataggio vecchio non si legge");
        // A block saved before the shapes is a whole cube.
        var cube = JsonSerializer.Deserialize<BlockSave>("""{"Resource":4,"X":1,"Y":2,"Z":3}""");
        Require(cube == new BlockSave(Resource.Glass, 1, 2, 3) && cube.Shape == BlockShape.Cube, "un blocco senza forma non è un cubo");
    }

    public static void SlabsAndStairs()
    {
        var terrain = new TerrainField(1337);
        var blocks = new Blocks(terrain);
        var ground = new Ground(terrain, blocks);
        var (dryX, dryZ) = DryPlace(terrain);
        // A platform of cubes ten metres up (so the terrain's own steps do not matter), 7 rows of 16 columns.
        int x0 = (int)MathF.Floor(dryX), z0 = (int)MathF.Floor(dryZ), y0 = (int)MathF.Round(terrain.Height(dryX, dryZ) / Blocks.Step) + 20;
        for (int x = 0; x < 16; x++)
        for (int z = -1; z <= 5; z++)
            blocks.Add(new BlockPos(x0 + x, y0, z0 + z), Resource.Stone);
        int deck = y0 + Blocks.Tall; // the platform's top, in steps
        float Metres(int steps) => steps * Blocks.Step;
        var slab = new BlockForm(BlockShape.Slab);
        BlockForm Stair(int facing) => new(BlockShape.Stair, facing);

        // Two slabs share a cell; nothing else fits there; a cube goes on top.
        var cell = new BlockPos(x0 + 12, deck, z0);
        Require(blocks.Add(cell, Resource.Wood, slab) && blocks.Add(cell with { Y = deck + 1 }, Resource.Wood, slab), "due lastre in una cella");
        Require(!blocks.Add(cell, Resource.Stone) && !blocks.Add(cell with { Y = deck + 1 }, Resource.Stone, Stair(0))
            && !blocks.Add(cell with { Y = deck - 1 }, Resource.Stone), "un blocco entra in una lastra");
        Require(blocks.Remove(cell with { Y = deck + 1 }) == Resource.Wood && blocks.FormAt(cell with { Y = deck + 1 }).Shape == BlockShape.Cube, "la lastra tolta lascia la forma");
        Require(blocks.Add(cell with { Y = deck + 1 }, Resource.Stone), "un cubo sopra la lastra");
        Require(blocks.Under(cell with { Y = deck + 1 }) == Resource.Wood && blocks.Under(cell) == Resource.Stone, "cosa c'è sotto");
        blocks.Remove(cell with { Y = deck + 1 });

        // What is stood on: half a metre on a slab; on a stair, the low step, and the high one from it.
        float Top(float x, float z, float y) => blocks.GroundBelow(x, z, y, out float top, 0f) ? top : float.NaN;
        Near(Top(cell.X + 0.5f, cell.Z + 0.5f, Metres(deck) + 0.1f), Metres(deck + 1), 1e-4f, "in piedi sulla lastra");
        var stair = new BlockPos(x0 + 14, deck, z0);
        Require(blocks.Add(stair, Resource.Stone, Stair(0)), "una scala");
        Near(Top(stair.X + 0.25f, stair.Z + 0.5f, Metres(deck + 1) + 0.55f), Metres(deck + 1), 1e-4f, "il gradino basso");
        Near(Top(stair.X + 0.75f, stair.Z + 0.5f, Metres(deck) + 0.2f), Metres(deck + 1), 1e-4f, "il gradino alto visto da terra");
        Near(Top(stair.X + 0.75f, stair.Z + 0.5f, Metres(deck + 1) + 0.55f), Metres(deck + 2), 1e-4f, "il gradino alto");
        Require(blocks.Inside(new Vector3(stair.X + 0.75f, Metres(deck) + 0.75f, stair.Z + 0.5f))
            && !blocks.Inside(new Vector3(stair.X + 0.25f, Metres(deck) + 0.75f, stair.Z + 0.5f)), "il vuoto sopra il gradino basso");
        // Which faces of the neighbours it hides: its low step all round, its high one only behind.
        Require(blocks.SideFill(stair.X, deck, stair.Z, -1, 0) == Resource.Stone && blocks.SideFill(stair.X, deck + 1, stair.Z, 1, 0) == Resource.Stone
            && blocks.SideFill(stair.X, deck + 1, stair.Z, -1, 0) is null && blocks.SideFill(stair.X, deck + 1, stair.Z, 0, 1) is null, "le facce coperte dalla scala");
        Require(blocks.SideFill(cell.X, deck, cell.Z, 1, 0) == Resource.Wood && blocks.SideFill(cell.X, deck + 1, cell.Z, 1, 0) is null, "le facce coperte dalla lastra");

        // A flight of stairs is walked up without jumping; a stair met from behind is a wall.
        for (int i = 0; i < 3; i++) blocks.Add(new BlockPos(x0 + 3 + i, deck + i * Blocks.Tall, z0), Resource.Wood, Stair(0));
        for (int x = 6; x < 10; x++) blocks.Add(new BlockPos(x0 + x, deck + 2 * Blocks.Tall, z0), Resource.Wood);
        blocks.Add(new BlockPos(x0 + 3, deck, z0 + 4), Resource.Wood, Stair(2));
        Player Walk(int row)
        {
            var player = new Player { Position = new Vector3(x0 + 0.5f, Metres(deck), z0 + row + 0.5f), Yaw = 0f, HopsSteps = true };
            bool launched = false, airbornePose = false, landingPose = false;
            for (int i = 0; i < 240 && player.Position.X < x0 + 8; i++)
            {
                player.Update(ground, 1f / 60f, new Vector2(0, 1), up: false, down: false, sprint: false);
                blocks.ResolveCollision(ref player.Position, ref player.Velocity, Player.BodyRadius, Player.Height, 0.55f);
                float hop = player.StepHopPhase;
                launched |= hop >= 0f && hop < 0.4f;
                airbornePose |= hop >= 0.4f && hop <= 0.75f;
                landingPose |= hop > 0.75f;
            }
            if (row == 0) Require(launched && airbornePose && landingPose, "il saltello non attraversa spinta, volo e atterraggio");
            return player;
        }
        var climber = Walk(0);
        Require(climber.Position.X > x0 + 7 && MathF.Abs(climber.Position.Y - Metres(deck + 3 * Blocks.Tall)) < 0.01f,
            $"la rampa non si sale: x {climber.Position.X - x0}, y {climber.Position.Y - Metres(deck)}");
        // As the game plays now, without the hop: the same flight is run up with no hop at all, and
        // what is seen rises without a jump of more than a few centimetres a frame.
        var runner = new Player { Position = new Vector3(x0 + 0.5f, Metres(deck), z0 + 0.5f), Yaw = 0f };
        float seenY = runner.VisualPosition.Y;
        bool climbed = false;
        for (int i = 0; i < 240 && runner.Position.X < x0 + 8; i++)
        {
            runner.Update(ground, 1f / 60f, new Vector2(0, 1), up: false, down: false, sprint: true);
            blocks.ResolveCollision(ref runner.Position, ref runner.Velocity, Player.BodyRadius, Player.Height, 0.55f);
            Require(runner.StepHopPhase < 0f && runner.StepDropPhase < 0f, "senza saltello il personaggio saltella sui gradini");
            Require(MathF.Abs(runner.VisualPosition.Y - seenY) < 0.2f, $"la vista scatta sul gradino: {seenY} -> {runner.VisualPosition.Y}");
            // (Before the feet take the first step the body is seen most of the way up it: not inside it.)
            if (!climbed && runner.Position.Y > Metres(deck) + 0.3f)
            {
                climbed = true;
                Require(seenY - Metres(deck) > 0.3f, $"il personaggio entra nel gradino prima di salirlo: visto a {seenY - Metres(deck)} m");
            }
            seenY = runner.VisualPosition.Y;
        }
        Require(runner.Position.X > x0 + 7 && MathF.Abs(runner.Position.Y - Metres(deck + 3 * Blocks.Tall)) < 0.01f,
            $"la rampa non si sale di corsa: x {runner.Position.X - x0}, y {runner.Position.Y - Metres(deck)}");
        var stopped = Walk(4);
        Require(stopped.Position.X < x0 + 3 && MathF.Abs(stopped.Position.Y - Metres(deck)) < 0.01f, $"la scala di spalle si attraversa: x {stopped.Position.X - x0}");

        // A lone half-metre step met at walking pace is cleared in one arc: no stop against its
        // edge, one rise and one descent, and a landing on top.
        for (int x = 6; x < 10; x++) blocks.Add(new BlockPos(x0 + x, deck, z0 + 2), Resource.Wood, slab);
        var hopper = new Player { Position = new Vector3(x0 + 0.5f, Metres(deck), z0 + 2.5f), Yaw = 0f, HopsSteps = true };
        float slowest = float.MaxValue, highest = 0f, lastY = Metres(deck);
        int turns = 0;
        bool ascending = true, hopped = false;
        for (int i = 0; i < 240 && hopper.Position.X < x0 + 8; i++)
        {
            hopper.Update(ground, 1f / 60f, new Vector2(0, 1), up: false, down: false, sprint: false);
            blocks.ResolveCollision(ref hopper.Position, ref hopper.Velocity, Player.BodyRadius, Player.Height, 0.55f);
            if (hopper.StepHopPhase >= 0f && hopper.StepHopPhase <= 0.75f)
            {
                hopped = true;
                slowest = MathF.Min(slowest, hopper.Velocity.X);
                highest = MathF.Max(highest, hopper.Position.Y - Metres(deck));
                bool climbs = hopper.Position.Y > lastY + 1e-4f, sinks = hopper.Position.Y < lastY - 1e-4f;
                if ((ascending && sinks) || (!ascending && climbs)) { turns++; ascending = !ascending; }
            }
            lastY = hopper.Position.Y;
        }
        Require(hopped && slowest > 2.5f && turns <= 1 && highest > 0.5f && highest < 0.7f
            && MathF.Abs(hopper.Position.Y - Metres(deck + 1)) < 0.01f,
            $"il saltello non è un arco solo: velocità minima {slowest}, inversioni {turns}, altezza {highest}, y {hopper.Position.Y - Metres(deck)}");
        for (int x = 6; x < 10; x++) blocks.Remove(new BlockPos(x0 + x, deck, z0 + 2));

        // With the jump key held, three short steps are run on the ground between one jump and the next; a new
        // press jumps at once.
        var jumper = new Player { Position = new Vector3(x0 + 0.5f, Metres(deck), z0 + 0.5f), Yaw = 0f };
        for (int i = 0; i < 30; i++) jumper.Update(ground, 1f / 60f, Vector2.Zero, up: false, down: false, sprint: false);
        jumper.Update(ground, 1f / 60f, Vector2.Zero, up: true, down: false, sprint: false);
        Require(!jumper.OnGround, "premendo il salto non si salta subito");
        int jumps = 1, onGround = 0, shortest = int.MaxValue;
        for (int i = 0; i < 240; i++)
        {
            jumper.Update(ground, 1f / 60f, Vector2.Zero, up: true, down: false, sprint: false);
            if (jumper.OnGround) onGround++;
            else if (onGround > 0) (jumps, shortest, onGround) = (jumps + 1, Math.Min(shortest, onGround), 0);
        }
        Require(jumps >= 4 && shortest >= (int)(Player.JumpRest * 60f) - 1,
            $"il salto tenuto non lascia i tre passi a terra: {jumps} salti, {shortest} fotogrammi a terra");

        // Running at a whole block and jumping a little before it lands on top of it.
        var block = new BlockPos(x0 + 4, deck, z0 + 2);
        blocks.Add(block, Resource.Wood);
        var leaper = new Player { Position = new Vector3(x0 + 0.5f, Metres(deck), z0 + 2.5f), Yaw = 0f };
        bool leapt = false;
        for (int i = 0; i < 240; i++)
        {
            bool press = !leapt && leaper.Position.X > x0 + 3.2f;
            leapt |= press;
            leaper.Update(ground, 1f / 60f, new Vector2(0, 1), up: press, down: false, sprint: true);
            blocks.ResolveCollision(ref leaper.Position, ref leaper.Velocity, Player.BodyRadius, Player.Height, 0.55f);
            if (leapt && leaper.OnGround && leaper.Position.X > x0 + 4.2f) break;
        }
        Require(MathF.Abs(leaper.Position.Y - Metres(deck + Blocks.Tall)) < 0.01f && leaper.Position.X > x0 + 4f && leaper.Position.X < x0 + 5f,
            $"col salto non si sale su un blocco: x {leaper.Position.X - x0}, y {leaper.Position.Y - Metres(deck)}");
        blocks.Remove(block);

        // Leaving a half-metre slab snaps the collision feet to the deck, while the visible cat
        // and camera must descend over several frames without a one-frame drop or rebound.
        var descending = new Player { Position = new Vector3(cell.X + 0.5f, Metres(deck + 1), cell.Z + 0.5f), Yaw = MathF.PI, HopsSteps = true };
        descending.Update(ground, 1f / 60f, Vector2.Zero, up: false, down: false, sprint: false);
        float previousVisualY = descending.VisualPosition.Y;
        bool steppedDown = false, leftEdge = false, inFlight = false, settled = false;
        for (int i = 0; i < 120; i++)
        {
            descending.Update(ground, 1f / 60f, new Vector2(0f, 1f), up: false, down: false, sprint: false);
            blocks.ResolveCollision(ref descending.Position, ref descending.Velocity, Player.BodyRadius, Player.Height, 0.55f);
            Require(descending.MoveDirection.X < -0.99f && MathF.Abs(descending.MoveDirection.Z) < 0.001f,
                "la direzione richiesta cambia sul bordo del gradino");
            float visualY = descending.VisualPosition.Y;
            Require(visualY >= previousVisualY - 0.13f && visualY <= previousVisualY + 0.03f,
                $"il gattino scatta sul gradino: {previousVisualY} -> {visualY}");
            steppedDown |= descending.Position.Y < Metres(deck + 1) - 0.4f;
            float drop = descending.StepDropPhase;
            leftEdge |= drop >= 0f && drop < 0.3f && visualY > Metres(deck + 1);
            inFlight |= drop >= 0.3f && drop <= 0.75f;
            settled |= drop > 0.75f && MathF.Abs(visualY - Metres(deck)) < 0.01f;
            previousVisualY = visualY;
        }
        Require(steppedDown && MathF.Abs(descending.VisualPosition.Y - Metres(deck)) < 0.02f,
            "il gattino non completa la discesa della lastra");
        Require(leftEdge && inFlight && settled && descending.StepDropPhase < 0f, "la discesa non attraversa stacco, volo e atterraggio");

        // Aiming: down at a slab the ray stops on its top; the next block goes right on it.
        var above = new Vector3(cell.X + 0.5f, Metres(deck) + 3f, cell.Z + 0.5f);
        Require(blocks.Raycast(above, -Vector3.UnitY, 6f) is { } hit && hit.Block == cell && MathF.Abs(hit.Point.Y - Metres(deck + 1)) < 1e-3f, "la mira sulla lastra");
        Func<Vector2, Vector2, bool> noTrunk = (_, _) => false;
        var away = new Vector3(x0 + 0.5f, Metres(deck), z0 + 2.5f); // (the player, out of the way)
        BlockPlan Aimed(Vector3 eye, Vector3 look, BlockShape shape) => blocks.Plan(eye, look, 8f, noTrunk, away, Player.BodyRadius, Player.Height, shape)
            ?? throw new Exception("niente da mirare");
        var onSlab = Aimed(above, -Vector3.UnitY, BlockShape.Cube);
        Require(onSlab.Valid && onSlab.Position == cell with { Y = deck + 1 }, "il blocco sopra la lastra");
        // Against the side of a cube, a slab goes in the half aimed at; a stair rises away from the player.
        var wall = new BlockPos(x0 + 10, deck, z0 + 2);
        blocks.Add(wall, Resource.Stone);
        Vector3 Before(float height) => new(wall.X - 2f, Metres(deck) + height, wall.Z + 0.5f);
        var low = Aimed(Before(0.25f), Vector3.UnitX, BlockShape.Slab);
        var high = Aimed(Before(0.75f), Vector3.UnitX, BlockShape.Slab);
        Require(low.Valid && low.Position == new BlockPos(wall.X - 1, deck, wall.Z) && high.Valid && high.Position == low.Position with { Y = deck + 1 },
            $"la lastra contro il muro: {low.Position}, {high.Position}");
        var rising = Aimed(Before(0.75f), Vector3.UnitX, BlockShape.Stair);
        Require(rising.Valid && rising.Position == low.Position && rising.Form == Stair(0), "la scala non sale verso il muro");
        Require(Aimed(Before(0.75f) + new Vector3(4f, 0, 0), -Vector3.UnitX, BlockShape.Stair).Form == Stair(2), "la scala non segue lo sguardo");
        // The riser of a stair is its own: aiming at it builds on top of the stair.
        var riser = Aimed(new Vector3(stair.X - 1f, Metres(deck) + 0.75f, stair.Z + 0.5f), Vector3.UnitX, BlockShape.Cube);
        Require(riser.Valid && riser.Position == stair with { Y = deck + Blocks.Tall }, $"mirando l'alzata: {riser.Position}");

        // A corbel is a stair upside down: stood on all over, hollow under its open side; a post is thin.
        var corbel = new BlockPos(x0 + 14, deck, z0 + 2);
        var post = new BlockPos(x0 + 14, deck, z0 + 4);
        Require(blocks.Add(corbel, Resource.Planks, new BlockForm(BlockShape.Corbel, 0)) && blocks.Add(post, Resource.Planks, new BlockForm(BlockShape.Post)), "mensola e palo");
        Near(Top(corbel.X + 0.25f, corbel.Z + 0.5f, Metres(deck + 2)), Metres(deck + 2), 1e-4f, "in piedi sulla mensola");
        Require(!blocks.Inside(new Vector3(corbel.X + 0.25f, Metres(deck) + 0.25f, corbel.Z + 0.5f))
            && blocks.Inside(new Vector3(corbel.X + 0.75f, Metres(deck) + 0.25f, corbel.Z + 0.5f)), "il vuoto sotto la mensola");
        Require(blocks.Inside(new Vector3(post.X + 0.5f, Metres(deck) + 0.9f, post.Z + 0.5f))
            && !blocks.Inside(new Vector3(post.X + 0.1f, Metres(deck) + 0.5f, post.Z + 0.5f)), "il palo non è sottile");
        Require(blocks.SideFill(corbel.X, deck + 1, corbel.Z, -1, 0) == Resource.Planks && blocks.SideFill(corbel.X, deck, corbel.Z, -1, 0) is null
            && blocks.SideFill(corbel.X, deck, corbel.Z, 1, 0) == Resource.Planks && blocks.SideFill(post.X, deck, post.Z, 1, 0) is null
            && blocks.Above(post.X, deck, post.Z) is null && blocks.Above(stair.X, deck, stair.Z) == Resource.Stone
            && blocks.Under(corbel with { Y = deck + 2 }) == Resource.Planks && blocks.Under(stair with { Y = deck + 2 }) is null, "le facce coperte da mensola e palo");

        // A pane is a thin wall through the middle of its cell, a beam a bar under its top; a wedge is
        // walked up like a stair and hollow under its high side.
        var pane = new BlockPos(x0 + 12, deck, z0 + 4);
        var beam = new BlockPos(x0 + 10, deck, z0 + 4);
        var wedge = new BlockPos(x0 + 8, deck, z0 + 4);
        Require(blocks.Add(pane, Resource.Plaster, new BlockForm(BlockShape.Pane, 0)) && blocks.Add(beam, Resource.Planks, new BlockForm(BlockShape.Beam, 1))
            && blocks.Add(wedge, Resource.Slate, new BlockForm(BlockShape.Wedge, 0)), "parete sottile, trave e falda");
        bool In(BlockPos p, float x, float y, float z) => blocks.Inside(new Vector3(p.X + x, Metres(deck) + y, p.Z + z));
        Require(In(pane, 0.1f, 0.9f, 0.5f) && !In(pane, 0.5f, 0.5f, 0.2f) && !In(pane, 0.5f, 0.5f, 0.8f), "la parete sottile non è sottile");
        Require(In(beam, 0.5f, 0.75f, 0.1f) && !In(beam, 0.5f, 0.25f, 0.5f) && !In(beam, 0.1f, 0.75f, 0.5f), "la trave non sta sotto il soffitto");
        Require(In(wedge, 0.25f, 0.25f, 0.5f) && In(wedge, 0.75f, 0.75f, 0.5f) && !In(wedge, 0.75f, 0.25f, 0.5f) && !In(wedge, 0.25f, 0.75f, 0.5f), "la falda non è una falda");
        Near(Top(wedge.X + 0.75f, wedge.Z + 0.5f, Metres(deck + 1) + 0.55f), Metres(deck + 2), 1e-4f, "in cima alla falda");
        Require(blocks.SideFill(wedge.X, deck + 1, wedge.Z, 1, 0) == Resource.Slate && blocks.SideFill(wedge.X, deck, wedge.Z, 1, 0) is null
            && blocks.SideFill(pane.X, deck, pane.Z, 1, 0) is null && blocks.Above(wedge.X, deck, wedge.Z) is null, "le facce coperte da falda e parete");
        // Looking along x, a pane goes across the view (it runs along z), a wedge rises away.
        Require(Aimed(Before(0.75f), Vector3.UnitX, BlockShape.Pane).Form == new BlockForm(BlockShape.Pane, 1)
            && Aimed(Before(0.75f), Vector3.UnitX, BlockShape.Wedge).Form == new BlockForm(BlockShape.Wedge, 0), "parete e falda non seguono lo sguardo");

        // Saved and loaded with their shapes.
        var again = new Blocks(terrain);
        again.Load(blocks.Save());
        Require(again.Count == blocks.Count && again.FormAt(cell) == slab && again.FormAt(stair) == Stair(0)
            && again.FormAt(new BlockPos(x0 + 3, deck, z0 + 4)) == Stair(2) && again.FormAt(wall).Shape == BlockShape.Cube
            && again.FormAt(corbel) == new BlockForm(BlockShape.Corbel, 0) && again.FormAt(post).Shape == BlockShape.Post, "le forme non tornano dal salvataggio");
    }

    public static void BlockPicturesAreValid()
    {
        foreach (var material in Enum.GetValues<Resource>().Where(r => r.IsPlaceable() && r != Resource.Glass))
        for (int end = 0; end < 2; end++)
        for (int y = 0; y < BlockPatterns.Size; y++)
        for (int x = 0; x < BlockPatterns.Size; x++)
        {
            var (color, glow) = BlockPatterns.Texel(material, end == 1, x, y);
            Require(color == BlockPatterns.Texel(material, end == 1, x, y).Color && color != new Vector3(1f, 0f, 1f)
                && MathF.Min(color.X, MathF.Min(color.Y, color.Z)) >= 0f && MathF.Max(color.X, MathF.Max(color.Y, color.Z)) <= 1.2f && glow is >= 0f and <= 1f,
                $"il disegno di {material} in ({x}, {y}): {color}");
        }
    }

    public static void TreesAndFruitAreDeterministic()
    {
        var terrain = new TerrainField(1337);
        var a = Grown(1337, out var center, terrain);
        var b = Grown(1337, out _);
        var near = new List<TreeInstance>();
        var again = new List<TreeInstance>();
        a.Near(center, 400f, near);
        b.Near(center, 400f, again);
        Require(near.Count > 200, $"pochi alberi intorno alla partenza: {near.Count}");
        Require(near.OrderBy(Key).SequenceEqual(again.OrderBy(Key)), "alberi diversi con lo stesso seme");

        // Fruit: only some bearing trees have it, and its ground positions are stable.
        var bearing = near.Where(t => TreeModels.FruitSpots(t.Variant).Count > 0).ToList();
        var withFruit = bearing.Where(t => Fruits.CountOn(t) > 0).ToList();
        Require(bearing.Count > 30, $"pochi alberi da frutto: {bearing.Count}");
        float share = withFruit.Count / (float)bearing.Count;
        Require(share is > 0.2f and < 0.5f, $"alberi con frutti: {share:P0} invece di circa un terzo");
        Require(near.Where(t => TreeModels.FruitSpots(t.Variant).Count == 0).All(t => Fruits.CountOn(t) == 0), "frutti su piante che non ne fanno");
        foreach (var tree in withFruit)
        {
            int count = Fruits.CountOn(tree);
            Require(count is >= 2 and <= TreeModels.MaxFruit && count == Fruits.CountOn(tree), "numero di frutti instabile");
            for (int i = 0; i < count; i++)
            {
                var spot = Fruits.GroundSpot(tree, i, terrain);
                Near(spot.Y, terrain.Height(spot.X, spot.Z) + Fruits.Rest, 1e-4f, "frutto non a terra");
                Require(Vector3.Distance(spot, tree.Position) < 20f * tree.Scale, $"frutto troppo lontano dall'albero: {spot}");
                for (int j = 0; j < i; j++) Require(Fruits.GroundSpot(tree, j, terrain) != spot, "due frutti nello stesso punto");
            }
        }
        var fruits = new Fruits();
        var picked = withFruit[0];
        var ground = Fruits.GroundSpot(picked, 0, terrain);
        var feet = new Vector3(ground.X, terrain.Height(ground.X, ground.Z), ground.Z);
        Require(fruits.Nearest(a, terrain, feet, 0.3f, out var eaten), "il frutto sotto l'albero non si trova");
        fruits.Eat(eaten);
        var saved = fruits.Save();
        var restored = new Fruits();
        restored.Load(saved);
        Require(!restored.Nearest(a, terrain, feet, 0.3f, out _), "il frutto ricompare dopo il salvataggio");
        restored.Load(saved.Select(p => p with { At = Fruits.Now - (long)(Fruits.RegrowSeconds * 1000) - 1 }));
        Require(restored.Nearest(a, terrain, feet, 0.3f, out _), "il frutto non ricresce");

        static (float, float, int) Key(TreeInstance t) => (t.Position.X, t.Position.Z, t.Variant);
    }

    /// <summary>
    /// Digging as the player does it: facing the spire, the blows land on what is before the
    /// character (Interaction.FacingBlock), and whenever nothing is there it walks on (W held,
    /// pushed out of the blocks, up the steps). Level, looking down and looking up, the way through
    /// must not stall: every column it meets is opened enough to walk on.
    /// </summary>
    public static void PickaxeBreaks()
    {
        var terrain = new TerrainField(1337);
        var blocks = new Blocks(terrain);
        var trees = Grown(1337, out var center, terrain);
        var debris = new Debris();
        var hands = new Interaction(terrain, blocks, debris, new Fruits(), trees, new Vitals());
        var near = new List<TreeInstance>();
        trees.Near(center, 400f, near);
        // A tree that gives wood, struck from two metres away at the height of the chest.
        var tree = near.First(t => TreeModels.YieldOf(t.Variant, t.Scale) is { Amount.Resource: Resource.Wood, PickRadius: < 1f });
        var from = tree.Position + new Vector3(2f, 0.8f, 0f);
        var blow = new Hands(from, true, 0, from, from, from, -Vector3.UnitX);
        Require(!hands.CanStrike(blow with { Look = Vector3.UnitX }, Weapon.Axe), "l'ascia si mena anche a vuoto");
        Require(!hands.Blow(blow with { Look = Vector3.UnitX }, Weapon.Axe), "un colpo a vuoto colpisce qualcosa");
        // The aim is helped: a blow that goes a little to the side of the trunk still lands on it,
        // and the bar over the tree shows what is left of it.
        var askew = Vector3.Normalize(new Vector3(-1f, 0f, 0.45f));

        Require(trees.Pick(from, askew, Interaction.StrikeReach) is null && hands.AimedTree(blow with { Look = askew }) == tree.Position, "la mira non viene aiutata verso l'albero vicino");
        Require(hands.CanStrike(blow with { Look = askew }, Weapon.Axe), "l'ascia non si mena verso l'albero vicino");
        Require(hands.CanStrike(blow, Weapon.Pickaxe) && hands.CanStrike(blow, Weapon.Sword) && !hands.CanStrike(blow, Weapon.Lantern) && !hands.Blow(blow, Weapon.Lantern), "piccone e spada non intaccano un albero, o la lanterna sì");
        Require(hands.AimedBlock(blow) is null, "il mirino dei blocchi compare su un albero");
        Require(hands.Breaking is null && hands.Blow(blow with { Look = askew }, Weapon.Axe) && hands.Breaking is { Left: > 0f and < 1f, Block: false } felling && felling.At.X == tree.Position.X && felling.At.Z == tree.Position.Z && felling.At.Y > tree.Position.Y,
            "il primo colpo non intacca la barra dell'albero");
        int needed = (int)MathF.Ceiling(TreeModels.YieldOf(tree.Variant, tree.Scale)!.Value.Seconds / Interaction.BlowWorth);
        int blowsTaken = 1;
        var gone = new List<TreeInstance>();
        for (; blowsTaken < 40; blowsTaken++)
        {
            // (Once struck the tree is kept: every other blow the view is turned right away, and it still lands.)
            Require(hands.Blow(blow with { Time = blowsTaken * 0.7, Look = blowsTaken % 2 == 1 ? Vector3.UnitX : -Vector3.UnitX }, Weapon.Axe), "girando la vista il colpo non raggiunge più l'albero che si sta abbattendo");
            gone.Clear();
            trees.Near(tree.Position, 0.1f, gone);
            if (gone.Count == 0) break;
        }
        Require(blowsTaken + 1 == needed && needed is >= 2 and <= 16, $"l'albero cade in {blowsTaken + 1} colpi invece di {needed}");
        // A bigger tree takes more blows and gives more wood.
        var small = TreeModels.YieldOf(tree.Variant, 0.6f)!.Value;
        var big = TreeModels.YieldOf(tree.Variant, 1.6f)!.Value;
        Require(big.Seconds > small.Seconds && big.Amount.Count > small.Amount.Count, "un albero più grosso non dura né rende di più");
        Require(hands.TakeChanged(), "l'albero abbattuto non cambia il mondo");

        // With the pickaxe or the sword a tree takes twice as long (the sword's quicker blows count for less).
        foreach (var (tool, worth) in new[] { (Weapon.Pickaxe, 1f), (Weapon.Sword, 0.5f) })
        {
            var other = near.First(t => t != tree && TreeModels.YieldOf(t.Variant, t.Scale) is { Amount.Resource: Resource.Wood, PickRadius: < 1f } && StillThere(t));
            var beside = other.Position + new Vector3(2f, 0.8f, 0f);
            var strike = new Hands(beside, true, 50, beside, beside, beside, -Vector3.UnitX);
            int own = (int)MathF.Ceiling(TreeModels.YieldOf(other.Variant, other.Scale)!.Value.Seconds / Interaction.BlowWorth);
            int taken = 0;
            while (taken < 200 && StillThere(other)) Require(hands.Blow(strike with { Time = 50 + ++taken * 0.5 }, tool, worth), $"{tool} non intacca un albero");
            Near(taken, own * 2 / worth, 0.5f, $"un albero con {tool}: {taken} colpi");
        }
        bool StillThere(TreeInstance t)
        {
            gone.Clear();
            trees.Near(t.Position, 0.1f, gone);
            return gone.Count > 0;
        }
    }

    public static void PlantStems()
    {
        var terrain = new TerrainField(1337);
        var trees = Grown(1337, out var center, terrain);
        var near = new List<TreeInstance>();
        trees.Near(center, 400f, near);
        for (int v = 0; v < TreeModels.VariantCount; v++)
        {
            if (!TreeModels.Bends(v)) continue;
            float[] plain = TreeModels.Build(v, 0), mesh = TreeModels.Jointed(plain), stems = TreeModels.Stems(mesh);
            int count = mesh.Length / TreeModels.FloatsPerVertex;
            // The joints: no edge of the cut mesh rises more than a piece, and it stays a few times the size.
            for (int tri = 0; tri < count; tri += 3)
            for (int e = 0; e < 3; e++)
                Require(MathF.Abs(mesh[(tri + e) * TreeModels.FloatsPerVertex + 1] - mesh[(tri + (e + 1) % 3) * TreeModels.FloatsPerVertex + 1]) <= TreeModels.StemPiece(plain) + 1e-4f,
                    $"variante {v}: uno stelo senza giunti");
            Require(count % 3 == 0 && mesh.Length <= plain.Length * 30, $"variante {v}: i giunti moltiplicano i vertici per {mesh.Length / (float)plain.Length}");
            Require(stems.Length == count * 3, "un giunto per vertice");
            var feet = new HashSet<(float, float)>();
            float most = 0f;
            for (int i = 0; i < count; i++)
            {
                float y = mesh[i * TreeModels.FloatsPerVertex + 1], follows = stems[i * 3 + 2];
                Require(follows >= 0f && follows <= 1.0001f && (y >= 0.1f || follows == 0f), $"variante {v}: un vertice segue lo stelo di {follows} a quota {y}");
                if (follows > 0f) feet.Add((stems[i * 3], stems[i * 3 + 1]));
                most = MathF.Max(most, follows);
            }
            Require(most > 0.05f && feet.Count >= 1, $"variante {v}: nessuno stelo si piega");
            if (Environment.GetEnvironmentVariable("ALONE_STEMS_LOG") == "1")
            {
                var one = near.FirstOrDefault(t => t.Variant == v);
                Console.WriteLine($"STEMS variante {v}: {plain.Length / TreeModels.FloatsPerVertex} -> {count} vertici, {feet.Count} steli, massimo {most:0.00}; esempio a {one.Position} scala {one.Scale}");
            }
        }
    }

    public static void GroundForaging()
    {
        var terrain = new TerrainField(1337);
        var blocks = new Blocks(terrain);
        var trees = Grown(1337, out var center, terrain);
        var fruit = new Fruits();
        var debris = new Debris();
        var vitals = new Vitals();
        var hands = new Interaction(terrain, blocks, debris, fruit, trees, vitals);
        var near = new List<TreeInstance>();
        trees.Near(center, 400f, near);
        var tree = near.First(t => Fruits.CountOn(t) > 0);
        var visible = new List<DebrisCube>();
        fruit.Collect(trees, terrain, center, visible, 0f);
        Require(visible.Any(c => c.Model == Debris.ModelOf(Resource.Fruit) && Vector3.Distance(c.Position, center) < 25f),
            "nessun cibo a terra nei pressi della partenza");
        var spot = Fruits.GroundSpot(tree, 0, terrain);
        var feet = new Vector3(spot.X, terrain.Height(spot.X, spot.Z), spot.Z);
        var model = Debris.ModelOf(Resource.Fruit);
        var inHand = feet + new Vector3(0.6f, 0.5f, 0f);
        float Size()
        {
            visible.Clear();
            fruit.Collect(trees, terrain, spot, visible, 0f);
            // (Where it lies, or in the hand that took it.)
            var here = visible.Where(c => c.Model == model && (Vector3.Distance(c.Position, spot) < 0.1f || Vector3.Distance(c.Position, inHand) < 0.1f)).ToList();
            return here.Count == 0 ? 0f : here[0].Size;
        }
        float whole = Size();
        Require(whole > 0f, "la mela non si vede");
        var beside = new Hands(feet + new Vector3(0.6f, 0f, 0f), true, 0, inHand, feet + new Vector3(0.6f, 0.9f, 0f));

        // At full health the click is refused and the apple stays.
        hands.Interact(beside);
        Require(hands.EatProgress is null && hands.BalkedAt == 0 && Size() == whole, "a salute piena la mela viene mangiata");
        // Out of reach nothing happens.
        vitals.Load(new VitalsSave(50f));
        hands.Interact(beside with { Feet = feet + new Vector3(3f, 0f, 0f), Time = 1 });
        Require(hands.EatProgress is null, "si mangia da lontano");

        // Begun and left half way: the apple is whole again and gives nothing.
        hands.Interact(beside with { Time = 1 });
        Require(hands.EatProgress == 0f && hands.EatingAt == spot, "il clic sulla mela non la fa mangiare");
        hands.Update(beside with { Time = 1.1 });
        Require(Size() == whole, "la mela è in mano prima di essere presa");
        for (int i = 1; i <= 45; i++) hands.Update(beside with { Time = 1 + i / 60.0 });
        visible.Clear();
        fruit.Collect(trees, terrain, spot, visible, 0f);
        Require(visible.Any(c => c.Model == model && Vector3.Distance(c.Position, inHand) < 0.01f) && Size() < whole && Size() > 0.25f, "la mela presa non è in mano");
        hands.Update(beside with { Feet = feet + new Vector3(2f, 0f, 0f), Time = 1.8 });
        Require(hands.EatProgress is null && Size() == whole && vitals.Health == 50f && !hands.TakeChanged(), "la mela lasciata a metà non torna intera");

        // Eaten to the end: smaller at every bite, then gone, and the health is restored once.
        hands.Interact(beside with { Time = 2 });
        float last = whole;
        for (int i = 1; i <= 180; i++)
        {
            hands.Update(beside with { Time = 2 + i / 60.0 });
            float now = Size();
            Require(now <= last, "la mela ricresce mentre viene mangiata");
            last = now;
        }
        Require(last == 0f && hands.EatProgress is null && vitals.Health == 50f + Vitals.FruitHealth && hands.TakeChanged() && hands.AteAt > 2,
            "la mela finita non cura");
        Require(!fruit.Nearest(trees, terrain, feet, Interaction.Reach, out var other) || other.At != spot, "la mela mangiata resta a terra");
        Require(blocks.Count == 0 && Standing(trees, tree), "mangiare cambia il mondo");
    }

    private static bool Standing(TreeField trees, TreeInstance tree)
    {
        var near = new List<TreeInstance>();
        trees.Near(tree.Position, 1f, near);
        return near.Contains(tree);
    }

    // The trees of a world round its first dry prairie, all generated.
    private static TreeField Grown(int seed, out Vector3 center, TerrainField? terrain = null)
    {
        terrain ??= new TerrainField(seed);
        var (x, z) = DryPlace(terrain);
        center = new Vector3(x, terrain.Height(x, z), z);
        var trees = new TreeField(terrain, seed);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        do
        {
            trees.Update(center);
            Thread.Sleep(5);
            Require(watch.Elapsed.TotalSeconds < 120, "gli alberi non finiscono di generarsi");
        } while (!trees.Ready);
        return trees;
    }

    // Dry, gentle ground near the origin, clear of spires and well above the water.
    public static void PigHerdsBelongToPlaces()
    {
        var terrain = new TerrainField(1337);
        var ground = new Ground(terrain, new Blocks(terrain));
        var pigs = new Pigs(terrain, ground, 1337);
        var again = new Pigs(terrain, ground, 1337);
        var other = new Pigs(terrain, ground, 4242);
        // Rabbits and chicks are herds of the same making, in squares of their own.
        var rabbits = new Pigs(terrain, ground, 1337, Pigs.Rabbit);
        var chicks = new Pigs(terrain, ground, 1337, Pigs.Chick);
        int rabbitHerds = 0, chickHerds = 0, shared = 0;
        Vector2? nearRabbits = null, nearChicks = null;
        var spawn = new Vector2(-517f, 128f);
        for (int z = -12; z <= 12; z++)
        for (int x = -12; x <= 12; x++)
        {
            bool pig = pigs.HerdAt(x, z, out var pigHome, out _);
            if (rabbits.HerdAt(x, z, out var rabbitHome, out int rabbitCount))
            {
                rabbitHerds++;
                Require(rabbitCount is >= 2 and <= 5, $"{rabbitCount} conigli insieme");
                if (pig && rabbitHome == pigHome) shared++;
                if (nearRabbits is not { } r || Vector2.DistanceSquared(rabbitHome, spawn) < Vector2.DistanceSquared(r, spawn)) nearRabbits = rabbitHome;
            }
            if (chicks.HerdAt(x, z, out var chickHome, out int chickCount))
            {
                chickHerds++;
                Require(chickCount is >= 4 and <= 8, $"una covata di {chickCount}");
                if (nearChicks is not { } k || Vector2.DistanceSquared(chickHome, spawn) < Vector2.DistanceSquared(k, spawn)) nearChicks = chickHome;
            }
        }
        Require(rabbitHerds is > 60 and < 330 && chickHerds is > 60 and < 380, $"{rabbitHerds} gruppi di conigli e {chickHerds} covate in 625 riquadri");
        Require(shared == 0, "conigli e maiali nello stesso punto");
        if (Environment.GetEnvironmentVariable("ALONE_HERDS_LOG") == "1")
            Console.WriteLine($"HERDS conigli {rabbitHerds}, i più vicini alla partenza a {nearRabbits} ({Vector2.Distance(nearRabbits!.Value, spawn):0} m); pulcini {chickHerds}, i più vicini a {nearChicks} ({Vector2.Distance(nearChicks!.Value, spawn):0} m)");
        // The same seed puts the same herds in the same squares; another seed, others.
        var homes = new List<Vector2>();
        int differing = 0;
        for (int z = -12; z <= 12; z++)
        for (int x = -12; x <= 12; x++)
        {
            bool here = pigs.HerdAt(x, z, out var home, out int count);
            Require(again.HerdAt(x, z, out var home2, out int count2) == here && home2 == home && count2 == count, "i branchi cambiano a parità di seme");
            if (other.HerdAt(x, z, out var home3, out _) != here || home3 != home) differing++;
            if (!here) continue;
            Require(count is >= 3 and <= 6, $"un branco di {count}");
            Require(terrain.Height(home.X, home.Y) > TerrainField.WaterLevel + 1f && GroundMaterials.Snow(home.X, home.Y) < 0.3f, "un branco in acqua o nella neve");
            homes.Add(home);
        }
        Require(homes.Count is > 100 and < 400, $"{homes.Count} branchi in 625 riquadri");
        Require(differing > 100, "i branchi non dipendono dal seme");

        // Standing by a home wakes its herd; a minute later every pig is dry, near home and on the ground.
        var at = homes[0];
        var player = new Vector3(at.X + 12f, terrain.Height(at.X + 12f, at.Y), at.Y);
        for (int i = 0; i < 3600; i++) pigs.Update(player, 1f / 60f);
        var herd = pigs.All.Where(p => Vector2.Distance(new Vector2(p.Position.X, p.Position.Z), at) < 30f).ToList();
        Require(herd.Count >= 1, "il branco non si sveglia");
        bool walked = false;
        foreach (var pig in herd)
        {
            Require(float.IsFinite(pig.Position.X) && pig.Position.Y > TerrainField.WaterLevel, "un maialino in acqua");
            Require(MathF.Abs(pig.Position.Y - ground.Height(pig.Position.X, pig.Position.Z, pig.Position.Y + 0.6f, 0f)) < 0.3f, "un maialino sospeso o sprofondato");
            walked |= Vector2.Distance(new Vector2(pig.Position.X, pig.Position.Z), at) > 0.5f;
        }
        Require(walked, "i maialini non si muovono");
        // Walking away forgets them.
        for (int i = 0; i < 120; i++) pigs.Update(player + new Vector3(400f, 0f, 0f), 1f / 60f);
        Require(!pigs.All.Any(p => Vector2.Distance(new Vector2(p.Position.X, p.Position.Z), at) < 30f), "il branco lontano resta sveglio");
    }

    private static (float X, float Z) DryPlace(TerrainField terrain)
    {
        for (float r = 0; r < 3000f; r += 24f)
        for (float a = 0; a < MathF.Tau; a += 0.2f)
        {
            float x = MathF.Cos(a) * r, z = MathF.Sin(a) * r;
            if (terrain.Height(x, z) > TerrainField.WaterLevel + 3f && terrain.Normal(x, z).Y > 0.95f
                && MathF.Abs(terrain.Height(x + 3f, z) - terrain.Height(x, z)) < 0.1f) return (x, z);
        }
        throw new Exception("nessun terreno asciutto");
    }

    // A grassy, nearly flat place.
    private static Vector3 Meadow(TerrainField terrain, Interaction hands)
    {
        for (float r = 0; r < 3000f; r += 10f)
        for (float a = 0; a < MathF.Tau; a += 0.3f)
        {
            float x = MathF.Cos(a) * r, z = MathF.Sin(a) * r;
            var p = new Vector3(x, terrain.Height(x, z), z);
            if (terrain.Normal(p.X, p.Z).Y > 0.97f
                && Blocks.TileColumns(p.X, p.Z).All(c => hands.GrassAt(new Vector3(c.X + 0.5f, terrain.Height(c.X + 0.5f, c.Z + 0.5f), c.Z + 0.5f))))
                return p;
        }
        throw new Exception("nessun prato");
    }
}

public class EditorCheckKeyboard : System.Reflection.DispatchProxy
{
    public readonly HashSet<Key> Held = [];
    protected override object? Invoke(System.Reflection.MethodInfo? method, object?[]? args) =>
        method?.Name == nameof(IKeyboard.IsKeyPressed) ? Held.Contains((Key)args![0]!) : throw new NotSupportedException(method?.Name);
}

public class EditorCheckInput : System.Reflection.DispatchProxy
{
    protected override object? Invoke(System.Reflection.MethodInfo? method, object?[]? args) =>
        method?.Name == "get_Mice" ? Array.Empty<IMouse>() : throw new NotSupportedException(method?.Name);
}
