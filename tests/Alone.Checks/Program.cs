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
    ("terreno: stesso seme, stesso mondo", Checks.TerrainIsDeterministic),
    ("biomi: quote che sommano a 1, deserto e neve mai insieme", Checks.BiomesBlend),
    ("prato: fieno, poi verde, poi macchie cosmiche", Checks.MeadowPalette),
    ("giorno: alba alle 5, tramonto alle 19, zenit a mezzogiorno", Checks.SunFollowsTheClock),
    ("camminatori: solo di notte, fermati dalla luce e dai muri, colpiscono senza ritirarsi", Checks.WalkersFearTheLight),
    ("inventario: pile, barattoli da 100, prelievi", Checks.InventoryStacks),
    ("salute: danni, cure, tempo, cadute, risveglio", Checks.VitalsRules),
    ("giocatore: una caduta alta fa male, un gradino no", Checks.FallsHurt),
    ("menu: pagine, seme, azioni", Checks.MenuNavigates),
    ("salvataggio: andata e ritorno", Checks.SaveRoundTrips),
    ("forme: lastre e scale si posano, si salgono, si mirano e si salvano", Checks.SlabsAndStairs),
    ("rovine: stesso seme stesse rovine, suolo spianato, ogni edificio si percorre a piedi", Checks.RuinStands),
    ("alberi: stesso seme, stessi alberi; frutti stabili", Checks.TreesAndFruitAreDeterministic),
    ("mani: scuotere i frutti, mangiare, posare, strappare e seminare", Checks.HandsChangeTheWorld),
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

static class Checks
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
            float layers = a.Height(x, z) / TerrainField.LayerHeight;
            Near(layers, MathF.Round(layers), 1e-3f, "altezza non a strati di mezzo metro");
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
        Require(hay > green && green > accent, $"proporzioni del prato: fieno {hay}, verde {green}, altro {accent} su {total}");
        Require(accent * 100 / total < 15, $"troppe macchie cosmiche: {accent * 100 / total}%");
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

    public static void InventoryStacks()
    {
        var bag = new Inventory();
        Require(bag.Add(Resource.Wood, 1500) && bag.Count(Resource.Wood) == 1500 && bag[0]?.Count == 1500, "il legno non sta in una pila sola");
        Require(bag.Add(Resource.Seeds, 250), "i semi non entrano");
        Require(bag[1]?.Count == Resources.JarSize && bag[2]?.Count == Resources.JarSize && bag[3]?.Count == 50, "barattoli non da 100");
        Require(bag.Take(Resource.Seeds, 60) && bag.Count(Resource.Seeds) == 190 && bag[3] is null, "i semi non si tolgono dall'ultimo barattolo");
        Require(!bag.Take(Resource.Stone, 1), "si toglie pietra che non c'è");
        for (int i = 0; i < Inventory.SlotCount; i++) bag.Add(Resource.ReedSeeds, Resources.JarSize);
        Require(!bag.HasRoomFor(Resource.Fruit) && bag.HasRoomFor(Resource.Wood), "posto libero calcolato male a borsa piena");
        var copy = new Inventory();
        copy.Load(bag.Save());
        Require(Enumerable.Range(0, Inventory.SlotCount).All(i => copy[i] == bag[i]), "la borsa salvata non torna uguale");
        Require(!Resource.Fruit.IsPlaceable() && !Resource.Seeds.IsPlaceable() && Resource.Glass.IsPlaceable(), "cosa si posa come blocco");
        Require(Inventory.Names.Length == Enum.GetValues<Resource>().Length, "nomi dei materiali non allineati");
    }

    public static void VitalsRules()
    {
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

    public static void MenuNavigates()
    {
        var menu = new Menu();
        Require(!menu.Open, "il menu parte aperto");
        menu.Show();
        Require(menu.Open && menu.Current == Menu.Page.Main && menu.Index == 0, "il menu non si apre sulla prima voce");
        Require(menu.Press(Key.Up, false) == MenuAction.None && menu.Index == 4, "la freccia su non gira");
        Require(menu.Press(Key.Enter, false) == MenuAction.Quit, "Esci non esce");
        menu.Press(Key.Tab, false);
        menu.Press(Key.Tab, true);
        Require(menu.Index == 4, "Tab e Maiusc+Tab non si annullano");

        // Graphics and settings toggles, and back.
        menu.Show();
        menu.Press(Key.Down, false); menu.Press(Key.Down, false);
        menu.Press(Key.Enter, false);
        Require(menu.Current == Menu.Page.Graphics, "Grafica non si apre");
        Require(menu.Press(Key.Enter, false) == MenuAction.ToggleVSync, "la prima voce di Grafica non è il vsync");
        menu.Press(Key.Down, false);
        Require(menu.Press(Key.Enter, false) == MenuAction.ToggleFullscreen, "la seconda voce di Grafica non è lo schermo intero");
        Require(menu.Press(Key.Escape, false) == MenuAction.None && menu.Current == Menu.Page.Main && menu.Index == 2, "Esc non torna sulla voce Grafica");
        menu.Press(Key.Down, false); menu.Press(Key.Enter, false);
        Require(menu.Press(Key.Enter, false) == MenuAction.ToggleSaveWorld, "Settings non cambia il salvataggio del mondo");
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
    }

    public static void SaveRoundTrips()
    {
        var data = new SaveData
        {
            Seed = 99,
            Slots = [new SlotSave(Resource.Fruit, 3), null],
            Vitals = new VitalsSave(61f),
            World = new WorldSave
            {
                Blocks = [new BlockSave(Resource.Glass, 1, 2, 3), new BlockSave(Resource.Wood, 4, 5, 6, BlockShape.Stair, 3)],
                PickedFruit = [new PickedFruitSave(1.5f, 2f, 3.5f, 123456789)],
                Drops = [new DropSave(Resource.Fruit, 1, 2, 3)],
            },
        };
        data.Options.SaveWorld = false;
        var back = JsonSerializer.Deserialize<SaveData>(JsonSerializer.Serialize(data))!;
        Require(back.Seed == 99 && back.Vitals == data.Vitals && !back.Options.SaveWorld, "seme, salute o opzioni persi");
        var previous = JsonSerializer.Deserialize<SaveData>("""{"Vitals":{"Health":61,"Hunger":27}}""")!;
        Require(previous.Vitals?.Health == 61f, "la salute di un salvataggio con fame non si legge");
        Require(back.Slots![0] == data.Slots[0] && back.Slots[1] is null, "borsa persa");
        Require(back.World!.Blocks.SequenceEqual(data.World.Blocks) && back.World.PickedFruit[0] == data.World.PickedFruit[0]
            && back.World.Drops[0] == data.World.Drops[0], "mondo perso");
        // An old save (before health and fruit) still loads, with the defaults.
        var old = JsonSerializer.Deserialize<SaveData>("""{"Seed":5,"World":{"Blocks":[]}}""")!;
        Require(old.Vitals is null && old.World!.PickedFruit.Count == 0 && old.Options.SaveWorld, "un salvataggio vecchio non si legge");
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
            var player = new Player { Position = new Vector3(x0 + 0.5f, Metres(deck), z0 + row + 0.5f), Yaw = 0f };
            for (int i = 0; i < 240 && player.Position.X < x0 + 8; i++)
            {
                player.Update(ground, 1f / 60f, new Vector2(0, 1), up: false, down: false, sprint: false);
                blocks.ResolveCollision(ref player.Position, ref player.Velocity, Player.BodyRadius, Player.Height, 0.55f);
            }
            return player;
        }
        var climber = Walk(0);
        Require(climber.Position.X > x0 + 7 && MathF.Abs(climber.Position.Y - Metres(deck + 3 * Blocks.Tall)) < 0.01f,
            $"la rampa non si sale: x {climber.Position.X - x0}, y {climber.Position.Y - Metres(deck)}");
        var stopped = Walk(4);
        Require(stopped.Position.X < x0 + 3 && MathF.Abs(stopped.Position.Y - Metres(deck)) < 0.01f, $"la scala di spalle si attraversa: x {stopped.Position.X - x0}");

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

    public static void RuinStands()
    {
        var terrain = new TerrainField(1337);
        var start = new Vector2(-768f, -339f); // (where seed 1337 starts)
        var ruin = Ruin.Near(terrain, start) ?? throw new Exception("nessuna rovina vicino alla partenza");
        Require(ruin.Pieces.Count > 400 && ruin.Lights.Count >= 10 && Vector2.Distance(ruin.Center, start) is > 120f and < 420f, $"rovine di {ruin.Pieces.Count} pezzi");
        Require(Ruin.Near(terrain, start)!.Pieces.SequenceEqual(ruin.Pieces), "lo stesso seme dà altre rovine");
        Require(ruin.Pieces.Select(p => p.Kind).Distinct().Count() == Enum.GetValues<PieceKind>().Length, "le rovine non usano tutti i pezzi");
        // Monumental, on dry ground, the gate toward the start.
        var corners = ruin.Pieces.Where(p => p.Kind == PieceKind.Box).SelectMany(p => new[] { p.A, p.B }).ToList();
        float tall = corners.Max(c => c.Y) - ruin.Ground, wide = MathF.Max(corners.Max(c => c.X) - corners.Min(c => c.X), corners.Max(c => c.Z) - corners.Min(c => c.Z));
        Require(tall > 30f && wide > 100f && ruin.Ground > TerrainField.WaterLevel + 1.5f, $"rovine alte {tall} m e larghe {wide} m");
        Require(Vector2.Distance(ruin.Approach, start) < Vector2.Distance(ruin.Center, start) && ruin.Contains(ruin.Center.X, ruin.Center.Y)
            && !ruin.Contains(ruin.Approach.X, ruin.Approach.Y), "le rovine non guardano verso la partenza");

        // The ground under them is levelled: flat at their height all over the precinct, the land's own beyond.
        float before = terrain.Height(ruin.Center.X + 300f, ruin.Center.Y);
        terrain.Level(ruin.Pads);
        var pad = ruin.Pads[0];
        for (float dz = -pad.Half.Y; dz <= pad.Half.Y; dz += 7f)
        for (float dx = -pad.Half.X; dx <= pad.Half.X; dx += 7f)
            Require(terrain.Height(pad.Center.X + dx, pad.Center.Y + dz) == ruin.Ground, "il suolo sotto le rovine non è piano");
        Require(terrain.Height(ruin.Center.X + 300f, ruin.Center.Y) == before, "il terreno cambia lontano dalle rovine");
        // No stone lies in the plane of the ground (it would flicker against it), bar what is sunk in it.
        Require(!ruin.Pieces.Any(p => p.Kind == PieceKind.Box && MathF.Abs(p.B.Y - ruin.Ground) < 0.01f), "una pietra a filo del terreno");

        // No two faces of its boxes lie one over the other in the same plane looking the same way
        // (they would flicker: a ceiling against a moulding, a floor against a lid), and nothing
        // that is only seen closes an opening one walks through (each walk is clear of it, below).
        var boxes = ruin.Pieces.Where(p => p.Kind == PieceKind.Box).ToList();
        var flicker = new List<string>();
        var origin = new Vector3(ruin.Center.X, ruin.Ground, ruin.Center.Y); // (told from the temple's middle, on the ground)
        for (int axis = 0; axis < 3; axis++)
        for (int side = 0; side < 2; side++)
        {
            int u = (axis + 1) % 3, v = (axis + 2) % 3;
            float Plane(Piece p) => side == 0 ? p.A[axis] : p.B[axis];
            foreach (var plane in boxes.GroupBy(p => MathF.Round(Plane(p) * 500f)))
            {
                var faces = plane.ToList();
                for (int i = 0; i < faces.Count; i++)
                for (int j = i + 1; j < faces.Count; j++)
                {
                    float du = MathF.Min(faces[i].B[u], faces[j].B[u]) - MathF.Max(faces[i].A[u], faces[j].A[u]);
                    float dv = MathF.Min(faces[i].B[v], faces[j].B[v]) - MathF.Max(faces[i].A[v], faces[j].A[v]);
                    // (Bottoms sunk under the ground are never seen.)
                    bool buried = axis == 1 && side == 0 && Plane(faces[i]) < ruin.Ground;
                    if (du >= 0.02f && dv >= 0.02f && !buried)
                        flicker.Add($"{faces[i].A - origin} {faces[i].B - origin} e {faces[j].A - origin} {faces[j].B - origin} (asse {axis}, lato {side})");
                }
            }
        }

        Require(flicker.Count == 0, $"{flicker.Count} coppie di facce nello stesso piano: {string.Join("; ", flicker.Take(40))}");

        // Every way through the buildings is open on foot: the temple to its crystal, the keep to
        // its roof, the archive to its gallery, the wall to over the gate.
        var structures = new Structures();
        structures.Add(ruin.Pieces);
        var blocks = new Blocks(terrain);
        var ground = new Ground(terrain, blocks, structures);
        Require(ruin.Walks.Count >= 4, "mancano i percorsi");
        foreach (var (name, points) in ruin.Walks)
        {
            var player = new Player { Position = points[0] with { Y = ground.Height(points[0].X, points[0].Z, points[0].Y + 0.5f) } };
            int next = 1;
            for (int i = 0; i < 60 * 90 && next < points.Length; i++)
            {
                var to = new Vector2(points[next].X - player.Position.X, points[next].Z - player.Position.Z);
                if (to.Length() < 0.25f) { next++; continue; }
                player.Yaw = MathF.Atan2(to.Y, to.X);
                player.Update(ground, 1f / 60f, new Vector2(0, 1), up: false, down: false, sprint: false);
                structures.ResolveCollision(ref player.Position, ref player.Velocity, Player.BodyRadius, Player.Height, 0.55f);
                // (What is only seen must not be where the walker is: a lid over a stairwell one passes through.)
                var body = player.Position + new Vector3(0, 1f, 0);
                var ghost = ruin.Pieces.FirstOrDefault(p => p.Kind == PieceKind.Box && !p.Solid && p.Side.Stone != Stone.Glow
                    && body.X > p.A.X && body.X < p.B.X && body.Y > p.A.Y && body.Y < p.B.Y && body.Z > p.A.Z && body.Z < p.B.Z);
                Require(ghost.Kind != PieceKind.Box || ghost.B == default, $"{name}: si attraversa una pietra che si vede soltanto, {ghost.A} {ghost.B}");
            }
            Require(next == points.Length && MathF.Abs(player.Position.Y - points[^1].Y) < 0.05f,
                $"{name}: fermo al punto {next} di {points.Length}, in {player.Position.X:0.0} {player.Position.Y - ruin.Ground:0.00} {player.Position.Z:0.0} (quota sul suolo)");
        }
        Require(structures.Inside(new Vector3(ruin.Center.X, ruin.Floor - 1f, ruin.Center.Y)) && !structures.Inside(new Vector3(ruin.Center.X, ruin.Floor + 1f, ruin.Center.Y)),
            "il podio non è pieno sotto e vuoto sopra");

        // Every picture it is covered with is there, the same every time; the materials of the blocks too.
        foreach (var stone in Enum.GetValues<Stone>())
        for (int y = 0; y < StonePictures.Size; y++)
        for (int x = 0; x < StonePictures.Size; x++)
        {
            var (color, glow) = StonePictures.Texel(stone, x, y);
            Require(color == StonePictures.Texel(stone, x, y).Color && MathF.Min(color.X, MathF.Min(color.Y, color.Z)) >= 0f
                && MathF.Max(color.X, MathF.Max(color.Y, color.Z)) <= 1.3f && glow is >= 0f and <= 1f, $"il disegno di {stone} in ({x}, {y}): {color}");
        }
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
        Require(Inventory.Names.Length == Enum.GetValues<Resource>().Length, "un materiale senza nome");
    }

    public static void TreesAndFruitAreDeterministic()
    {
        var a = Grown(1337, out var center);
        var b = Grown(1337, out _);
        var near = new List<TreeInstance>();
        var again = new List<TreeInstance>();
        a.Near(center, 400f, near);
        b.Near(center, 400f, again);
        Require(near.Count > 200, $"pochi alberi intorno alla partenza: {near.Count}");
        Require(near.OrderBy(Key).SequenceEqual(again.OrderBy(Key)), "alberi diversi con lo stesso seme");

        // Fruit: only on some trees of the styles that bear it, always the same, within the model's spots.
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
                var spot = Fruits.Spot(tree, i);
                Require(spot.Y > tree.Position.Y + 0.3f && Vector3.Distance(spot, tree.Position) < 20f * tree.Scale, $"frutto fuori dall'albero: {spot}");
                for (int j = 0; j < i; j++) Require(Fruits.Spot(tree, j) != spot, "due frutti nello stesso punto");
            }
        }

        // Picking and growing back.
        var fruits = new Fruits();
        long now = 1_000_000_000_000;
        // No fruit grows where a neighbouring tree is in the way; most have room.
        var all = withFruit.SelectMany(t => Enumerable.Range(0, Fruits.CountOn(t)).Select(i => (Tree: t, Index: i))).ToList();
        var crowded = all.Where(f => fruits.Crowded(a, f.Tree, f.Index)).ToList();
        Require(crowded.Count < all.Count / 2, $"troppi frutti tolti dagli alberi vicini: {crowded.Count} su {all.Count}");
        Require(crowded.All(f => !fruits.Ripe(a, f.Tree, f.Index, now) && !fruits.PickOne(a, f.Tree, f.Index, now)), "un frutto cresce dentro un albero vicino");
        withFruit = withFruit.Where(t => fruits.RipeOn(a, t, now) == Fruits.CountOn(t)).ToList();
        var picked = withFruit[0];
        Require(fruits.Pick(a, picked, now) == Fruits.CountOn(picked) && fruits.RipeOn(a, picked, now + 1000) == 0 && fruits.Pick(a, picked, now + 1000) == 0, "i frutti colti restano");
        Require(fruits.RipeOn(a, withFruit[1], now) > 0, "cogliere un albero spoglia gli altri");
        Require(fruits.RipeOn(a, picked, now + (long)(Fruits.RegrowSeconds * 1000) + 1) == Fruits.CountOn(picked), "i frutti non ricrescono");
        // One fruit at a time, each with its own clock; and found along a ray through it.
        var single = withFruit[1];
        Require(fruits.PickOne(a, single, 0, now) && !fruits.PickOne(a, single, 0, now + 1) && fruits.RipeOn(a, single, now + 1) == Fruits.CountOn(single) - 1, "un frutto colto da solo");
        var hanging = Fruits.Spot(single, 1);
        var from = hanging + new Vector3(2f, -1f, 1f);
        var aimed = fruits.Aim(a, from, Vector3.Normalize(hanging - from), 6f, now + 1);
        Require(aimed is { Index: 1 } && aimed.Value.Tree == single, "il frutto mirato non si trova");
        Require(fruits.Aim(a, from, Vector3.Normalize(Fruits.Spot(single, 0) - from), 6f, now + 1) is not { Index: 0 }, "si mira un frutto già colto");
        Require(Fruits.Wind(single.Position, single.Scale, hanging, 3f).Length() < 0.25f * single.Scale + 0.05f && Fruits.Wind(single.Position, single.Scale, hanging, 3f).Y == 0f, "il vento sposta troppo i frutti");

        static (float, float, int) Key(TreeInstance t) => (t.Position.X, t.Position.Z, t.Variant);
    }

    public static void HandsChangeTheWorld()
    {
        var terrain = new TerrainField(1337);
        var blocks = new Blocks(terrain);
        var trees = Grown(1337, out var center, terrain);
        var debris = new Debris();
        var bag = new Inventory();
        var fruits = new Fruits();
        var vitals = new Vitals();
        var hands = new Interaction(terrain, blocks, trees, debris, bag, fruits, vitals, (_, _) => null);
        double time = 0;
        Hands At(Vector3 eye, Vector3 target, Resource? held, bool left = false, bool right = false) =>
            new(eye, Vector3.Normalize(target - eye), eye - new Vector3(0, Player.EyeHeight, 0), held, true, left, right, time, 1f / 60f);
        void Hold(Func<Hands> frame, float seconds)
        {
            for (int i = 0; i < seconds * 60; i++)
            {
                time += 1.0 / 60;
                hands.Update(frame());
            }
        }

        // A couple of blows on a hanging fruit pick that one alone. A short blow on the tree shakes
        // the rest down; the tree stands. A long one fells it.
        var near = new List<TreeInstance>();
        trees.Near(center, 400f, near);
        var tree = near.Where(t => Fruits.CountOn(t) > 0 && TreeModels.FruitSpots(t.Variant)[0].Y > 3f && fruits.RipeOn(trees, t, Fruits.Now) == Fruits.CountOn(t)).OrderBy(t => Vector3.Distance(t.Position, center)).First();
        var fruit = Fruits.Spot(tree, 0);
        var under = fruit + new Vector3(0.4f, -3f, 0.3f);
        Hold(() => At(under, fruit, Resource.Wood, left: true), 0.2f);
        Require(hands.Hitting && hands.BreakProgress is > 0f and < 1f && fruits.RipeOn(trees, tree, Fruits.Now) == Fruits.CountOn(tree), "il colpo sul frutto non parte");
        Hold(() => At(under, fruit, Resource.Wood, left: true), 0.6f);
        Require(debris.Save().Count(d => d.Resource == Resource.Fruit) == 1 && fruits.RipeOn(trees, tree, Fruits.Now) == Fruits.CountOn(tree) - 1 && Standing(trees, tree) && hands.TakeChanged(), "il frutto non si stacca da solo");
        hands.Update(At(under, fruit, Resource.Wood));
        var eye = tree.Position + new Vector3(3f, Player.EyeHeight, 0f);
        var trunk = tree.Position + new Vector3(0, 1.2f, 0);
        Hold(() => At(eye, trunk, Resource.Wood, left: true), 0.4f);
        Require(hands.Hitting && hands.BreakProgress is > 0f and < 1f, "il colpo sull'albero non parte");
        int fallen = debris.Save().Count(d => d.Resource == Resource.Fruit);
        Require(fallen == Fruits.CountOn(tree), $"frutti caduti: {fallen} invece di {Fruits.CountOn(tree)}");
        Require(fruits.RipeOn(trees, tree, Fruits.Now) == 0 && hands.TakeChanged(), "i frutti restano sull'albero");
        hands.Update(At(eye, trunk, Resource.Wood));
        Require(!hands.Hitting && Standing(trees, tree), "l'albero cade al primo colpo");
        Hold(() => At(eye, trunk, Resource.Wood, left: true), 3f);
        Require(!Standing(trees, tree) && debris.Save().Any(d => d.Resource == Resource.Wood), "l'albero non si abbatte");
        Require(debris.Save().Count(d => d.Resource == Resource.Fruit) == fallen, "l'albero spoglio dà altri frutti");

        // Eating the fruit in hand (not when full).
        bag.Add(Resource.Fruit, 2);
        Require(hands.RightClick(At(eye, trunk, Resource.Fruit)) is null && bag.Count(Resource.Fruit) == 2 && hands.BalkedAt == time, "si mangia da sazi");
        vitals.Load(new VitalsSave(50f));
        // Eating takes a moment: nothing is gone until it is finished, and putting the fruit away leaves it whole.
        hands.RightClick(At(eye, trunk, Resource.Fruit));
        Hold(() => At(eye, trunk, Resource.Fruit), Interaction.EatSeconds * 0.5f);
        Require(hands.EatProgress is > 0.3f and < 0.7f && bag.Count(Resource.Fruit) == 2 && vitals.Health == 50f, "il frutto sparisce al primo morso");
        hands.Update(At(eye, trunk, Resource.Wood));
        Require(hands.EatProgress is null && bag.Count(Resource.Fruit) == 2 && vitals.Health == 50f, "il frutto messo via viene mangiato");
        hands.RightClick(At(eye, trunk, Resource.Fruit));
        Hold(() => At(eye, trunk, Resource.Fruit), Interaction.EatSeconds + 0.1f);
        Require(hands.EatProgress is null && bag.Count(Resource.Fruit) == 1 && vitals.Health == 50f + Vitals.FruitHealth && hands.AteAt > 0 && hands.TakeChanged(), "il frutto non cura");
        Require(blocks.Count == 0, "un frutto è stato posato come blocco");

        // Placing a block on the ground aimed at, and breaking it again.
        var (x, z) = DryPlace(terrain);
        var feet = new Vector3(x, terrain.Height(x, z), z);
        var head = feet + new Vector3(0, Player.EyeHeight, 0);
        var ahead = new Vector3(x + 3f, terrain.Height(x + 3f, z), z);
        bag.Add(Resource.Stone, 1);
        hands.Update(At(head, ahead, Resource.Stone));
        Require(hands.RightClick(At(head, ahead, Resource.Stone)) is null && blocks.Count == 1 && bag.Count(Resource.Stone) == 0, "il blocco non si posa");
        hands.Update(At(head, ahead, Resource.Stone));
        Require(hands.RightClick(At(head, ahead, Resource.Stone)) == "Mancano materiali" || blocks.Count == 1, "si posa senza materiali");
        var placed = blocks.All.First().Key;
        Hold(() => At(head, placed.Center, null, left: true), 1f);
        Require(blocks.Count == 0 && debris.Save().Any(d => d.Resource == Resource.Stone), "il blocco non si rompe");

        // Tearing up grass gives a seed; sown elsewhere, the seed plants grass.
        var meadow = Meadow(terrain, hands);
        var over = meadow + new Vector3(0.3f, Player.EyeHeight, 0.3f);
        Require(hands.GrassAt(meadow), "il prato trovato non ha erba");
        Hold(() => At(over, meadow, null, left: true), 0.5f);
        Require(blocks.GrassGrowth(meadow.X, meadow.Z) == 0f && debris.Save().Any(d => d.Resource == Resource.Seeds), "l'erba non si strappa");
        bag.Add(Resource.Seeds, 1);
        hands.Update(At(over, meadow, Resource.Seeds));
        hands.RightClick(At(over, meadow, Resource.Seeds));
        Require(bag.Count(Resource.Seeds) == 0, "il seme non parte");
        Hold(() => At(over, meadow, Resource.Seeds), 1f);
        Require(blocks.Planted(meadow.X, meadow.Z), "il seme non attecchisce");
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
    private static (float X, float Z) DryPlace(TerrainField terrain)
    {
        for (float r = 0; r < 3000f; r += 24f)
        for (float a = 0; a < MathF.Tau; a += 0.2f)
        {
            float x = MathF.Cos(a) * r, z = MathF.Sin(a) * r;
            if (terrain.Height(x, z) > TerrainField.WaterLevel + 3f && terrain.Normal(x, z).Y > 0.95f && terrain.SpireHeight(x, z) <= 0f
                && terrain.Height(x + 3f, z) == terrain.Height(x, z)) return (x, z);
        }
        throw new Exception("nessun terreno asciutto");
    }

    // The centre of a grassy tile.
    private static Vector3 Meadow(TerrainField terrain, Interaction hands)
    {
        for (float r = 0; r < 3000f; r += 10f)
        for (float a = 0; a < MathF.Tau; a += 0.3f)
        {
            var p = terrain.TileCenter(MathF.Cos(a) * r, MathF.Sin(a) * r);
            if (terrain.SpireHeight(p.X, p.Z) <= 0f && terrain.Normal(p.X, p.Z).Y > 0.97f
                && Blocks.TileColumns(p.X, p.Z).All(c => hands.GrassAt(new Vector3(c.X + 0.5f, terrain.Height(c.X + 0.5f, c.Z + 0.5f), c.Z + 0.5f))))
                return p;
        }
        throw new Exception("nessun prato");
    }
}
