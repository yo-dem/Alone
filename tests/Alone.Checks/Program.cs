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
    ("salute: danni, cure, tempo, cadute, risveglio", Checks.VitalsRules),
    ("giocatore: una caduta alta fa male, un gradino no", Checks.FallsHurt),
    ("menu: pagine, seme, azioni", Checks.MenuNavigates),
    ("attrezzi: una colonna sola, attrezzi e caselle, la lanterna nella mano sinistra", Checks.CarriedWeapons),
    ("salvataggio: andata e ritorno", Checks.SaveRoundTrips),
    ("forme: lastre e scale si posano, si salgono, si mirano e si salvano", Checks.SlabsAndStairs),
    ("blocchi del mondo: disegni dei materiali", Checks.BlockPicturesAreValid),
    ("alberi: stesso seme, stessi alberi; frutti stabili", Checks.TreesAndFruitAreDeterministic),
    ("mele: mangiate da terra a morsi, intere se lasciate, rifiutate a salute piena", Checks.GroundForaging),
    ("ascia e piccone: i colpi dell'una abbattono un albero, dell'altro rompono un blocco, i cubetti finiscono nelle caselle", Checks.PickaxeBreaks),
    ("scavo: tenendo premuto e camminando si attraversa un pinnacolo, in piano, in discesa e in salita", Checks.DiggingThroughASpire),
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

    public static void CarriedWeapons()
    {
        // One column: the tools (1, 2, 3), then the slots with something in them, then the empty
        // hand; the lantern is not in it but in the left hand (F), whatever the right one holds.
        var carried = new Carried();
        Require(carried.Held == Weapon.Sword && carried.Owned.Count == 4 && carried.Tools.SequenceEqual([Weapon.Sword, Weapon.Pickaxe, Weapon.Axe]) && !carried.LanternLit,
            "non si parte con la spada in mano, il piccone, l'ascia e la lanterna spenta");
        bool Filled(int slot) => slot is 1 or 4;
        carried.Scroll(1, 8, Filled);
        Require(carried.Held == Weapon.Pickaxe, "la rotellina non passa dalla spada al piccone");
        carried.Scroll(1, 8, Filled);
        Require(carried.Held == Weapon.Axe, "la rotellina non passa dal piccone all'ascia");
        carried.Scroll(1, 8, Filled);
        Require(carried.Held is null && carried.HeldSlot == 1, "la rotellina non passa dall'ascia alla prima casella piena");
        carried.Scroll(1, 8, Filled);
        Require(carried.HeldSlot == 4, "la rotellina non salta le caselle vuote");
        carried.Scroll(1, 8, Filled);
        Require(carried.HeldIndex == -1 && carried.HeldSlot is null, "la rotellina non svuota la mano dopo l'ultima casella");
        carried.Scroll(1, 8, Filled);
        Require(carried.Held == Weapon.Sword, "la rotellina non rimette la spada");
        carried.Scroll(-1, 8, Filled);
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
        // A slot held and the lantern are saved; a save without weapons is a fresh start.
        carried.HoldSlot(4);
        var again = new Carried();
        again.Load(JsonSerializer.Deserialize<CarriedSave>(JsonSerializer.Serialize(carried.Save())));
        Require(again.HeldSlot == 4 && again.LanternLit && again.Owned.Count == 4, "la casella in mano o la lanterna non si salvano");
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
    }

    public static void SaveRoundTrips()
    {
        var data = new SaveData
        {
            Seed = 99,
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
        Require(back.Seed == 99 && back.Vitals == data.Vitals && !back.Options.SaveWorld && back.Options.CameraZoom == 1.75f, "seme, salute o opzioni persi");
        var previous = JsonSerializer.Deserialize<SaveData>("""{"Vitals":{"Health":61,"Hunger":27}}""")!;
        Require(previous.Vitals?.Health == 61f, "la salute di un salvataggio con fame non si legge");
        // (A save from when there was a bag and cubes on the ground: both are simply ignored.)
        var bagged = JsonSerializer.Deserialize<SaveData>("""{"Seed":7,"Slots":[{"Resource":6,"Count":3},null],"World":{"Drops":[{"Resource":6,"X":1,"Y":2,"Z":3}]}}""")!;
        Require(bagged.Seed == 7 && bagged.World is not null, "un salvataggio con la borsa non si legge");
        Require(back.World!.Blocks.SequenceEqual(data.World.Blocks) && back.World.PickedFruit[0] == data.World.PickedFruit[0], "mondo perso");
        // An old save (before health and fruit) still loads, with the defaults.
        var old = JsonSerializer.Deserialize<SaveData>("""{"Seed":5,"World":{"Blocks":[]}}""")!;
        Require(old.Vitals is null && old.World!.PickedFruit.Count == 0 && old.Options.SaveWorld && old.Options.CameraZoom == 1f, "un salvataggio vecchio non si legge");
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
    public static void DiggingThroughASpire()
    {
        var terrain = new TerrainField(1337);
        terrain.PlaceSpire(-756f, -324f, 0x04_00_00_5Au); // (the test spire of the game's start)
        foreach (var (pitch, name) in new[] { (-0.9f, "guardando giù"), (-0.2f, "guardando dritto"), (0.8f, "guardando su") })
        {
            var blocks = new Blocks(terrain);
            blocks.UpdateSpires(new Vector3(-756f, 0f, -324f));
            var ground = new Ground(terrain, blocks);
            var hands = new Interaction(terrain, blocks, new Debris(), new Fruits(), new TreeField(terrain, 1337), new Vitals());
            var feet = new Vector3(-776.5f, 0f, -324.3f);
            feet.Y = terrain.Height(feet.X, feet.Z);
            float startY = feet.Y;
            int dug = 0, stalled = 0;
            float bestX = feet.X;
            for (int step = 0; step < 4000 && feet.X < -754f && stalled < 60; step++)
            {
                var now = new Hands(feet, true, step * 0.7, feet, feet, feet + new Vector3(0f, 0.8f, 0f), Vector3.UnitX, pitch);
                if (hands.Blow(now, Weapon.Pickaxe))
                {
                    dug++;
                    continue;
                }
                var velocity = Vector3.Zero;
                feet.X += 0.1f;
                feet.Y = ground.Height(feet.X, feet.Z, feet.Y + 0.55f, Player.BodyRadius);
                blocks.ResolveCollision(ref feet, ref velocity, Player.BodyRadius, Player.Height, 0.55f);
                if (feet.X > bestX + 0.01f) (bestX, stalled) = (feet.X, 0);
                else stalled++;
            }
            Require(feet.X >= -754f, $"scavo {name}: fermo a x {feet.X:0.0} (y {feet.Y:0.0}) dopo {dug} colpi");
            // (Where the passage was dug at ground level, it is paved.)
            int paved = Enumerable.Range(-764, 8).Count(x => blocks.Column(x, -325) is { } column && column.Any(y => blocks.At(new BlockPos(x, y, -325)) == Resource.Flagstone));
            Require(paved == 8, $"scavo {name}: pavimentate {paved} colonne della galleria su 8");
            Require(MathF.Abs(feet.Y - startY) < 2f, $"scavo {name}: la galleria sale o scende ({startY:0.0} -> {feet.Y:0.0})");
        }
        // Looking straight down from the top of the spire, a shaft down to the ground.
        {
            var blocks = new Blocks(terrain);
            blocks.UpdateSpires(new Vector3(-756f, 0f, -324f));
            var ground = new Ground(terrain, blocks);
            var hands = new Interaction(terrain, blocks, new Debris(), new Fruits(), new TreeField(terrain, 1337), new Vitals());
            var feet = new Vector3(-755.5f, 0f, -323.5f);
            feet.Y = ground.Height(feet.X, feet.Z, 500f);
            float top = feet.Y;
            for (int i = 0; i < 400 && hands.Blow(new Hands(feet, true, i * 0.7, feet, feet, feet, Vector3.UnitX, -1.4f), Weapon.Pickaxe); i++)
                feet.Y = ground.Height(feet.X, feet.Z, feet.Y + 0.1f, Player.BodyRadius);
            Require(top - feet.Y > 10f && feet.Y - terrain.Height(feet.X, feet.Z) < 0.6f, $"scavo in giù: da {top:0.0} fermo a {feet.Y:0.0}");
        }
    }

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
        Require(hands.TakeChanged() && debris.Save().Any(d => d.Resource == Resource.Wood), "l'albero abbattuto non lascia legno");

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

        // A block: one blow for stone, and it gives itself back. It is not aimed at: the blow lands
        // on the block next to the character the way it faces, in the row the height of the view picks.
        var feet = new Vector3(MathF.Floor(from.X) + 0.5f, 0f, MathF.Floor(from.Z) + 0.5f);
        feet.Y = terrain.Height(feet.X, feet.Z);
        int row = (int)MathF.Floor(feet.Y / Blocks.Step);
        var at = new BlockPos((int)MathF.Floor(feet.X) + 1, row, (int)MathF.Floor(feet.Z));
        blocks.Add(at, Resource.Stone);
        var facing = new Hands(feet, true, 100, feet, feet, feet + new Vector3(0f, 0.8f, 0f), Vector3.UnitX);
        Require(hands.CanStrike(facing, Weapon.Pickaxe), "il piccone non si mena verso un blocco");
        Require(hands.AimedBlock(facing) is { } sight && sight.Block == at && sight.Normal == -Vector3.UnitX && sight.Box.Min == new Vector3(at.X, at.Bottom, at.Z) && sight.Box.Max == new Vector3(at.X + 1, at.Top, at.Z + 1), "il blocco davanti non viene segnato");
        Span<Box> pieces = stackalloc Box[2];
        Require(blocks.BoxesOf(at, pieces) == 1 && pieces[0] == hands.AimedBlock(facing)!.Value.Box, "il blocco segnato non è il suo cubo intero");
        // Turned the other way, nothing; however high the view, the lowest block before the body
        // first, then the one over it; nearly straight down or up, the block under the feet or over the head.
        Require(hands.AimedBlock(facing with { Look = Vector3.UnitZ }) is null, "girati da un'altra parte si trova ancora il blocco");
        var head = at with { Y = at.Y + Blocks.Tall };
        var under = new BlockPos((int)MathF.Floor(feet.X), row - Blocks.Tall, (int)MathF.Floor(feet.Z));
        var over = new BlockPos((int)MathF.Floor(feet.X), row + 2 * Blocks.Tall, (int)MathF.Floor(feet.Z));
        blocks.Add(head, Resource.Stone);
        blocks.Add(under, Resource.Stone);
        blocks.Add(over, Resource.Stone);
        foreach (float pitch in new[] { -0.9f, -0.4f, 0f, 0.5f, 0.9f })
            Require(hands.AimedBlock(facing with { Pitch = pitch })?.Block == at, $"guardando a {pitch} non si prende il blocco più basso davanti");
        blocks.Remove(at);
        Require(hands.AimedBlock(facing)?.Block == head, "tolto il blocco ai piedi non si prende quello sopra");
        Require(hands.AimedBlock(facing with { Pitch = -1.3f })?.Block == under && hands.AimedBlock(facing with { Pitch = 1.3f })?.Block == over, "guardando giù o su non si prende il blocco sotto i piedi o sopra la testa");
        blocks.Remove(head);
        blocks.Remove(under);
        blocks.Remove(over);
        blocks.Add(at, Resource.Stone);
        Require(hands.Blow(facing with { Time = 100.7 }, Weapon.Pickaxe) && blocks.At(at) != Resource.Stone, "la pietra non cede al primo colpo di piccone");
        // It stood on the ground: a paving slab is laid in its place.
        Require(blocks.At(at) == Resource.Flagstone && blocks.FormAt(at).Shape == BlockShape.Floor, "dove c'era il blocco non resta il pavimento");
        Require(hands.Breaking is null && hands.AimedBlock(facing) is null, "barra o mirino restano dopo il blocco rotto");
        // With the axe or the sword a block takes three times as long: three blows for stone, the bar emptying.
        foreach (var tool in new[] { Weapon.Axe, Weapon.Sword })
        {
            blocks.Add(at, Resource.Stone);
            Require(hands.CanStrike(facing, tool), $"{tool} non si mena verso un blocco");
            for (int i = 1; i <= 3; i++)
            {
                Require(hands.Blow(facing with { Time = 200 + i * 0.7 }, tool) && (blocks.At(at) != Resource.Stone) == (i == 3), $"la pietra con {tool} al colpo {i}");
                if (i == 1) Require(hands.Breaking is { Left: > 0.6f and < 0.7f } bar && bar.Block && bar.At == at.Center, "il blocco colpito non ha la sua barra");
            }
        }
        Require(debris.Save().Any(d => d.Resource == Resource.Stone), "il blocco rotto non lascia un cubetto");
        // The paving slab: one blow of the pickaxe looking down from on it, and nothing given back.
        var onSlab = facing with { Feet = new Vector3(at.X + 0.5f, at.Bottom + Blocks.FloorThickness, at.Z + 0.5f), Pitch = -1.3f };
        int stones = debris.Save().Count;
        Require(blocks.At(at) == Resource.Flagstone && hands.Blow(onSlab with { Time = 300.7 }, Weapon.Pickaxe) && blocks.At(at) is null && debris.Save().Count == stones,
            "il pavimento non cede al colpo o restituisce qualcosa");
        // One block at a time: with two stacked before the body the lower goes first, leaving a slab;
        // the upper then goes alone and leaves none (it would hang in the air).
        var upper = at with { Y = at.Y + Blocks.Tall };
        blocks.Add(at, Resource.Stone);
        blocks.Add(upper, Resource.Stone);
        Require(hands.AimedBlock(facing)?.Block == at, "dei due blocchi davanti non si prende quello in basso");
        Require(hands.Blow(facing with { Time = 400.7 }, Weapon.Pickaxe) && blocks.At(at) != Resource.Stone && blocks.At(upper) == Resource.Stone, "il blocco in basso non cede da solo");
        Require(blocks.At(at) == Resource.Flagstone, "sotto il blocco in basso non resta il pavimento");
        Require(hands.AimedBlock(facing)?.Block == upper, "tolto quello in basso non si prende quello sopra");
        hands.Blow(facing with { Time = 410.7 }, Weapon.Pickaxe);
        Require(blocks.At(upper) is null, "il blocco sopra non cede, o vi resta una lastra");
        // A block set where a slab lies takes its place.
        Require(blocks.Add(at, Resource.Stone) && blocks.At(at) == Resource.Stone && blocks.FormAt(at).Shape == BlockShape.Cube, "un blocco non prende il posto del pavimento");
        blocks.Remove(at);
        // Along the view (the cross): level at a wall, the block looked at; down at the floor ahead, that one.
        blocks.Add(at, Resource.Stone);
        blocks.Add(upper, Resource.Stone);
        var eyes = feet + new Vector3(0f, 1.02f, 0f);
        var sighted = facing with { Eye = eyes, Sighted = true };
        Require(hands.AimedBlock(sighted with { Look = Vector3.UnitX })?.Block == upper, "guardando la parete non si prende il blocco guardato");
        blocks.Remove(upper);
        var down = Vector3.Normalize(new Vector3(at.X + 0.5f, at.Top, at.Z + 0.5f) - eyes);
        Require(hands.AimedBlock(sighted with { Look = down, Pitch = MathF.Asin(down.Y) })?.Block == at, "guardando il pavimento davanti non si prende quel blocco");
        Require(hands.AimedBlock(sighted with { Look = Vector3.Normalize(new Vector3(0f, -1f, 1f)) }) is null, "si colpisce un blocco che non si guarda");
        blocks.Remove(at);

        // The cubes lying about fly into the bag of who stands by them.
        var bag = new Inventory();
        var ground = new Ground(terrain, blocks);
        for (int i = 0; i < 240; i++) debris.Update(1f / 60f, ground, from + new Vector3(0f, 0f, 500f), bag); // (they settle first)
        var lying = debris.Save()[0];
        int picked = 0;
        for (int i = 0; i < 600 && picked == 0; i++) picked += debris.Update(1f / 60f, ground, new Vector3(lying.X, lying.Y - 1f, lying.Z), bag);
        Require(picked > 0 && bag[0] is { Count: > 0 }, "i cubetti non entrano nelle caselle");
        var copy = new Inventory();
        copy.Load(bag.Save());
        Require(Enumerable.Range(0, Inventory.SlotCount).All(i => copy[i] == bag[i]), "la borsa salvata non torna uguale");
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
