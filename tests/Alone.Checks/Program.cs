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
    ("montagne: catene dal seme, creste alte, pendici ripide ma senza pareti, niente laghi, cime oltre la neve", Checks.MountainRanges),
    ("biomi: quote che sommano a 1, deserto e neve mai insieme", Checks.BiomesBlend),
    ("prato: fieno per circa il 60%, verde il resto, nessuna macchia cosmica per ora", Checks.MeadowPalette),
    ("giorno: alba alle 5, tramonto alle 19, zenit a mezzogiorno", Checks.SunFollowsTheClock),
    ("camminatori: solo di notte, fermati dalla luce e dai muri, colpiscono senza ritirarsi", Checks.WalkersFearTheLight),
    ("salute: danni, cure, tempo, cadute, risveglio", Checks.VitalsRules),
    ("giocatore: una caduta alta fa male, un gradino no", Checks.FallsHurt),
    ("pendii: correndo e saltando in salita e in discesa si resta sul terreno, senza fermarsi", Checks.SlopesAreRunSmoothly),
    ("acqua: Shift scende verso il fondale, si resta dove si è, Spazio riporta a galla", Checks.DivingDown),
    ("sentiero: dal seme, vicino alla partenza, lungo, all'asciutto, consumato al centro e non fuori; irregolare, con biforcazioni che si riuniscono, il bordo sfuma con sassi; sassi sparsi ovunque", Checks.FootpathIsLaid),
    ("supporto case inattivo: moduli, texture e collisioni conservati", Checks.VillageTest),
    ("radure: sentieri dal seme, nessuna rovina o piattaforma residua, regioni lontane", Checks.AncientDestinations),
    ("spada: carica e rilascio, laterale al clic e dall'alto a carica piena", Checks.SwordSwingRules),
    ("ritmo spada: secondo colpo piu' rapido dopo un impatto, bonus che scade", Checks.SwordHitRhythm),
    ("clic rapido: il clic durante il colpo parte all'80%, raffica continua", Checks.SwordQuickRestart),
    ("colpi assortiti: orizzontale, rovescio, affondo, diagonale", Checks.SwordChain),
    ("parata: davanti nessun danno, troppo a lungo uno arriva da dietro", Checks.GuardAndFlank),
    ("scheletri: parano (meta' danno), schivano, prendono di fianco o alle spalle", Checks.SkeletonTricks),
    ("arco: tendere, scoccare, la freccia vola, colpisce e si pianta", Checks.BowAndArrows),
    ("scheletri in difficolta': fuggono, si nascondono dietro un albero, guariscono e tornano", Checks.SkeletonsHideAndMend),
    ("scintille dei colpi: volano, rimbalzano a terra e si spengono", Checks.StrikeSparks),
    ("combattimento: contatto avvia fendente, danno sincronizzato, uno alla volta, cambi di turno", Checks.ContactCombatRules),
    ("aiuto e contraccolpo: nessun aggancio persistente, colpi forti, caduta e rialzata", Checks.SkeletonLockAndRecoil),
    ("carica nel combattimento: pressione, impatto potente, caduta, rialzata e inseguimento", Checks.ChargedCombatSequence),
    ("scheletri: sorgono attorno di notte, si accorgono solo vicini e di fronte, separazione, velocità diverse, contatto, 5 danni loro e 10 colpi di spada, perdita a 50 m e alba", Checks.SkeletonsOfTheNight),
    ("menu: pagine, seme, azioni", Checks.MenuNavigates),
    ("attrezzi: colonna di cinque posti con spada, arco, ascia, piccone e la mano libera, mele nella sacca, ogni cosa in ogni posto con due clic, pile da 100, metà col destro, una alla volta, oggetti gettati a terra davanti e ripresi, le mele mangiate dalla mano, la lanterna nella mano sinistra", Checks.CarriedWeapons),
    ("farfalle: poche di giorno, nessuna con pioggia o neve, nascono e spariscono solo fuori dalla visuale", Checks.ButterfliesOutOfSight),
    ("salvataggio: andata e ritorno", Checks.SaveRoundTrips),
    ("forme: lastre e scale si posano, si salgono, si mirano e si salvano", Checks.SlabsAndStairs),
    ("blocchi del mondo: disegni dei materiali", Checks.BlockPicturesAreValid),
    ("alberi: stesso seme, stessi alberi; frutti stabili", Checks.TreesAndFruitAreDeterministic),
    ("mele: mangiate da terra a morsi, intere se lasciate, rifiutate a salute piena", Checks.GroundForaging),
    ("ascia e piccone: i colpi abbattono un albero", Checks.PickaxeBreaks),
    ("piante: steli di fiori e canne con il loro piede, per piegarsi al passaggio", Checks.PlantStems),
    ("impronte: dove si posa un piede (nessuna da fermi), un passo a ogni falcata per i branchi, solo sulla neve e a terra, poi svaniscono", Checks.FootprintsInTheSnow),
    ("maialini: branchi dal seme, sempre all'asciutto e vicino a casa", Checks.PigHerdsBelongToPlaces),
    ("clima: le salite rallentano e le discese accelerano; salendo sui monti niente palme, fiori vivaci e maiali (alberi con la chioma, margherite, conigli)", Checks.ClimateOfTheHeights),
    ("torri del mondo: dal seme, una per quadrato al massimo accanto ai sentieri, distanti fra loro e dalla partenza, il terreno spianato sotto, uguali da ogni filo", Checks.TowersOfTheWorld),
    ("varianti della torre: dai quattro modelli, uguali dallo stesso seme, misure nei limiti, ognuna con le sue pietre", Checks.TowerVariants),
    ("torre: vicino alla partenza dal seme, sul terreno spianato, la porta verso la partenza; il tasto azione la apre solo vicino e puntandola, chiusa ferma, aperta si entra (la porta aperta non si attraversa) e si sta sulle assi; la lanterna sulla mensola si accende e spegne col tasto azione", Checks.TowerNearTheStart),
    ("scala della torre: dal piede, pianerottolo dopo pianerottolo senza battere la testa, fino in cima dal varco nel parapetto (sotto un tetto, all'ultimo piano); una porta e una lanterna per piano; scale e piani diversi fra le torri", Checks.TowerStairs),
    ("armi: spada, ascia, piccone e oggetti in mano contro gli scheletri, in ordine decrescente", Checks.HarmOfThings),
    ("pezzi di ciò che si spacca: nel posto libero della colonna, poi nella borsa; le mele no", Checks.PiecesGoToTheBelt),
    ("frecce a bruciapelo: seguono la vista, non salgono lungo il muro", Checks.ArrowAtCloseQuarters),
    ("cime delle torri: pilastri e staccionate lasciano vedere attorno, non si cade, i legni poggiano sul pavimento e non interrompono il passaggio", Checks.TowerTops),
    ("buchi nelle torri: nessuna fessura di muri, porte, pavimenti e soffitti lascia vedere fuori", Checks.TowerHoles),
    ("recinto della torre: terra nuda, la staccionata ferma, due o tre maialini di cui uno piccolo che non ne escono", Checks.TowerPen),
    ("pavimenti: in ogni stanza di sopra le assi arrivano sotto il piede dei muri", Checks.FloorsReachTheWalls),
    ("recinto: il cancelletto si apre col tasto azione, chiuso ferma, aperto si entra", Checks.PenGateOpens),
    ("guardiani della torre: la porta resta chiusa finché non si dice la parola giusta, poi si fanno da parte", Checks.GatekeepersKeepTheDoor),
    ("tavoli: al massimo due sedie, tutte rivolte al tavolo", Checks.ChairsFaceTheirTable),
    ("mobili: dalla porta si arriva a tutta la stanza, su ogni piano di ogni tipo di torre", Checks.FurnitureLeavesTheWayFree),
    ("porte: saltando davanti gli occhi restano fuori dal muro, la freccia piantata gira con la porta", Checks.DoorKeepsEyesAndArrows),
    ("legna: alberi abbattuti e mobili spaccati lasciano cubetti di legno da raccogliere; mai attraverso i muri", Checks.TreesAndFurnitureGiveWood),
    ("cose appese: drappi, spade e scudi fuori dai muri", Checks.HungThingsClearTheWalls),
    ("animali e farfalle fuori da torri, scale, recinti e fienili", Checks.AnimalsKeepOutOfBuildings),
    ("drappi senza pietre attraverso, luce delle lampade dentro la propria stanza", Checks.HangingsAndLamps),
    ("case accanto a ogni torre del mondo", Checks.TowersHaveHouses),
    ("torce su torri, case e paletti, raggiungibili; torcia nella borsa", Checks.TorchesAndTheTorchHeld),
    ("abitazioni intere: pavimenti fino ai muri, niente fessure nei soffitti", Checks.DwellingsWhole),
    ("borgo: nessun palo né muretto davanti a una porta; muretti attorno, il viale esce dal varco", Checks.HamletDoorsAndWalls),
    ("temperatura: 27-28 di giorno, 17 di notte senza pioggia, salute persa fuori da 17-28 in proporzione, dopo un minuto di freddo o di corsa al caldo", Checks.TemperatureAndHealth),
    ("mappa: celle calcolate in sottofondo, acqua dove il terreno è sott'acqua, zone esplorate attorno al giocatore e salvate", Checks.WorldMapCells),
    ("superfici: in nessun edificio due facce si contendono lo stesso posto (niente sfarfallii né compenetrazioni a filo)", Checks.NoFightingFaces),
    ("abitazioni: accanto alla torre, vialetto di ciottoli fra le porte, si entra, si sale la scala, letto, tavolo con due sedie, una lampada per piano", Checks.DwellingsByTheTower),
    ("casa: accanto alla torre alla stessa quota, la porta verso la torre, senza toccarla; chiusa ferma, aperta si entra nella stanza", Checks.HouseByTheTower),
    ("casetta: accanto alla torre e lontana dalla casa, alla stessa quota, la porta verso la torre; chiusa ferma, aperta si entra", Checks.CottageByTheTower),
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
            // (above the water: under it the land drops three times faster; in the mountains the slopes
            // are steeper, rock, but never a wall).
            if (a.Height(x, z) < TerrainField.WaterLevel) continue;
            float rise = MathF.Max(MathF.Abs(a.Height(x + 0.1f, z) - a.Height(x, z)), MathF.Abs(a.Height(x, z + 0.1f) - a.Height(x, z)));
            Require(rise < (a.MountainShare(x, z) > 0f ? 0.25f : 0.1f), $"il terreno fa un gradino in {x},{z}: {rise} m in 10 cm, a {a.Height(x, z)} m");
        }
        Require(different > 100, "un altro seme dà lo stesso mondo");
    }

    public static void MountainRanges()
    {
        var terrain = new TerrainField(1337);
        var spawn = WorldScene.FindSpawn(terrain);
        var slopes = new List<float>();
        int points = 0, ranges = 0, snowy = 0, wet = 0;
        float top = 0f, nearest = float.MaxValue;
        (float Slope, float X, float Z, float H) steepest = default;
        foreach (var (x, z) in Grid(6000f, 23.7f))
        {
            points++;
            float share = terrain.MountainShare(x, z), h = terrain.Height(x, z);
            if (share > 0.3f) ranges++;
            if (share <= 0.1f) continue;
            if (share > 0.5f && h < TerrainField.WaterLevel && GroundMaterials.Biomes(x, z).Islands < 0.5f) wet++; // (out of the sea they are islands)
            top = MathF.Max(top, h);
            if (h > 150f) { snowy++; nearest = MathF.Min(nearest, Vector2.Distance(new(x, z), spawn)); }
            if (h < 25f) continue;
            float gx = (terrain.Height(x + 0.1f, z) - terrain.Height(x - 0.1f, z)) / 0.2f, gz = (terrain.Height(x, z + 0.1f) - terrain.Height(x, z - 0.1f)) / 0.2f;
            slopes.Add(MathF.Sqrt(gx * gx + gz * gz));
            if (slopes[^1] > steepest.Slope) steepest = (slopes[^1], x, z, h);
        }
        slopes.Sort();
        float Part(float q) => slopes[(int)(q * (slopes.Count - 1))];
        float covered = 100f * ranges / points, high = 100f * snowy / points;
        Console.WriteLine($"        montagne sul {covered:0.0}% della terra, cima {top:0} m, sopra 150 m il {high:0.00}% (il piu' vicino alla partenza a {nearest:0} m); pendenza mediana {Part(0.5f):0.00}, 90% {Part(0.9f):0.00}, 99% {Part(0.99f):0.00}, massima {slopes[^1]:0.00} in {steepest.X:0},{steepest.Z:0} a {steepest.H:0} m");
        Require(covered is > 8f and < 30f, $"montagne sul {covered:0.0}% della terra");
        Require(top > 220f && high > 0.5f, $"cime troppo basse per la neve: {top:0} m, {high:0.00}% sopra 150 m");
        Require(nearest < 2500f, $"nessuna cima innevata entro 2,5 km dalla partenza: {nearest:0} m");
        Require(Part(0.99f) < 1.2f && slopes[^1] < 2.5f, $"pendici a parete: 99% {Part(0.99f):0.00}, massima {slopes[^1]:0.00}");
        Require(wet == 0, $"{wet} punti sott'acqua dentro le montagne (un lago le scava)");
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
        // (Up the slope slower, down it faster than on the flat, since 25 October 2026: Player.SlopePace.)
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
            Require(travelled > (name == "in salita" ? 2f * 2f : 2f * 5f), $"{name}{(jumping ? " saltando" : "")} si avanza solo di {travelled} m in due secondi");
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

    public static void ButterfliesOutOfSight()
    {
        var terrain = new TerrainField(1337);
        var start = WorldScene.FindSpawn(terrain);
        var player = new Vector3(start.X, terrain.Height(start.X, start.Y), start.Y);
        var creatures = new Creatures(terrain);
        var clock = new DayCycle();
        const float dt = 1f / 15f;
        int bornInSight = 0, goneInSight = 0, born = 0, gone = 0, dayMost = 0;
        var before = new (bool Active, Vector3 At)[64];
        float turn = 0f;
        void Run(float seconds, float hour, bool wet)
        {
            clock.TimeOfDay = hour / 24f;
            creatures.Wet = wet;
            var atmosphere = clock.Sample();
            for (float t = 0f; t < seconds; t += dt)
            {
                // The view turns slowly round the player (a full turn in 40 s), from 3 m behind it.
                turn += MathF.Tau / 40f * dt;
                var look = new Vector3(MathF.Cos(turn), -0.2f, MathF.Sin(turn));
                creatures.View = (player - look * 3f + Vector3.UnitY * 1.8f, look);
                var all = creatures.Of(CreatureKind.Butterfly);
                for (int i = 0; i < all.Length; i++) before[i] = (all[i].Active, all[i].Position);
                creatures.Update(player, atmosphere, dt);
                all = creatures.Of(CreatureKind.Butterfly);
                int active = 0;
                for (int i = 0; i < all.Length; i++)
                {
                    bool jumped = before[i].Active && all[i].Active && Vector3.Distance(before[i].At, all[i].Position) > 2f;
                    if (before[i].Active && (!all[i].Active || jumped)) { gone++; if (!creatures.OutOfSight(before[i].At)) goneInSight++; }
                    if (all[i].Active && (!before[i].Active || jumped)) { born++; if (!creatures.OutOfSight(all[i].Position)) bornInSight++; }
                    if (all[i].Active) active++;
                }
                if (hour == 12f && t > 20f) dayMost = Math.Max(dayMost, active);
            }
        }
        Run(40f, 0f, wet: false);
        int night = creatures.Of(CreatureKind.Butterfly).ToArray().Count(b => b.Active);
        Run(45f, 12f, wet: false);
        Run(80f, 12f, wet: true);
        int wet = creatures.Of(CreatureKind.Butterfly).ToArray().Count(b => b.Active);
        Require(born > 20 && gone > 10 && bornInSight == 0 && goneInSight == 0, $"farfalle: {bornInSight} nate su {born} e {goneInSight} sparite su {gone} nella visuale");
        Require(night > 25 && dayMost < 10 && wet == 0, $"farfalle: {night} di notte, fino a {dayMost} di giorno, {wet} con la pioggia");
        Console.WriteLine($"        farfalle: {night} di notte, fino a {dayMost} di giorno, {wet} con la pioggia dopo 80 s; {born} nate e {gone} sparite, tutte fuori dalla visuale");
    }

    public static void CarriedWeapons()
    {
        // The belt's five places in the column on the left (25 October 2026, "cambiamo paradigma"): the
        // sword, the bow, the axe, the pickaxe, then the hand's place, empty at the start, the apples in
        // the bag; the wheel goes through all five; the number keys take a place; the lantern is not
        // among them but in the left hand (F), whatever the right one holds.
        var carried = new Carried();
        Require(carried.Held == Weapon.Bow && Enumerable.Range(1, carried.Things.Count - 1).All(p => carried.Things[p].Empty || carried.Things[p].Item == Item.Torch) && carried.Arrows == Carried.StartArrows,
            "non si parte col solo arco in mano e le sue frecce");
        var wardrobe = new Slot[Building.StoreSize];
        carried.Things.Stock(wardrobe);
        Require(wardrobe.Count(s => !s.Empty) == 4 && Belongings.Tools.All(t => t is Item.Bow or Item.Torch || wardrobe.Contains(new Slot(t, 1))) && wardrobe.Contains(new Slot(Item.Apple, 1)),
            "nell'armadio della prima torre non ci sono gli attrezzi e una mela");
        carried.Things.AllAtHand();
        carried.Hold(0);
        Item[] start = [Item.Sword, Item.Bow, Item.Axe, Item.Pickaxe, Item.None];
        int bag = Belongings.BeltSize, hand = Belongings.HandPlace;
        Require(carried.Held == Weapon.Sword && carried.Owned.Contains(Weapon.Lantern) && !carried.LanternLit
            && Enumerable.Range(0, start.Length).All(p => carried.Things[p].Item == start[p]) && carried.Things[bag] == new Slot(Item.Apple, Belongings.StartApples)
            && Enumerable.Range(bag + 1, carried.Things.Count - bag - 1).All(p => carried.Things[p].Empty || carried.Things[p].Item == Item.Torch) && carried.Arrows == Carried.StartArrows,
            "non si parte con spada in mano, arco, ascia, piccone, la mano libera, 5 mele nella sacca, 10 frecce e la lanterna spenta");
        Weapon?[] wheel = [Weapon.Bow, Weapon.Axe, Weapon.Pickaxe];
        foreach (var next in wheel)
        {
            carried.Scroll(1);
            Require(carried.Held == next, $"la rotellina non passa a {next}");
        }
        carried.Scroll(1);
        Require(carried.HeldIndex == hand && carried.EmptyHand, "la rotellina non passa alla mano libera dopo il piccone");
        carried.Scroll(1);
        Require(carried.Held == Weapon.Sword, "la rotellina non rimette la spada");
        carried.Scroll(-1);
        Require(carried.HeldIndex == hand, "la rotellina al contrario non torna alla mano libera");
        for (int k = 0; k < start.Length; k++)
        {
            carried.Hold(k);
            Require(carried.HeldItem == start[k], $"il tasto {k + 1} non prende {start[k]}");
        }
        carried.Hold(5);
        Require(carried.HeldIndex == hand, "un tasto oltre il quinto cambia la mano");
        carried.Hold(0);
        carried.ToggleLantern();
        Require(carried.LanternLit && carried.Held == Weapon.Sword, "la lanterna non si prende nella mano sinistra, o toglie la spada");
        // The apples dragged from the bag to the hand's place; one in the hand eaten: the next stays in the hand; the last leaves it empty.
        carried.Things.Click(bag);
        carried.Things.Drop(hand);
        carried.Hold(hand);
        Require(carried.HoldsApple && carried.Things[bag].Empty, "le mele non vanno dalla sacca alla mano");
        for (int k = 0; k < Belongings.StartApples - 1; k++) carried.AteApple();
        Require(carried.HoldsApple && carried.Things.Total(Item.Apple) == 1, "mangiata una mela, l'altra non resta in mano");
        carried.AteApple();
        Require(!carried.HoldsApple && carried.EmptyHand && carried.Things.Total(Item.Apple) == 0, "mangiata l'ultima, la mano non resta vuota");
        // Collected: on the same thing first (the hand before the bag), then an empty place in the bag, never the empty hand.
        var things = AtHand();
        things.Add(Item.Apple, 3);
        Require(things[bag].Count == Belongings.StartApples + 3 && things[hand].Empty, "una mela raccolta non va con le altre nella sacca");
        things.Click(bag); // (the apples taken up)
        Require(things.Lifted.Item == Item.Apple && things[bag].Empty, "il clic non prende le mele");
        things.Drop(hand);
        things.Add(Item.Apple);
        Require(things[hand].Count == 9 && things.Lifted.Empty, "una mela raccolta non va con quelle in mano");
        things.Click(hand);
        things.Drop(bag + 7);
        Require(things[bag + 7].Count == 9 && things[hand].Empty, "le mele non si posano nella sacca");
        things.Add(Item.Apple);
        Require(things[bag + 7].Count == 10 && things[hand].Empty, "una mela raccolta va nella mano libera");
        things.Click(bag + 7); things.PutBack();
        Require(things[bag + 7].Item == Item.Apple && things.Lifted.Empty, "chiudendo la sacca, quanto preso non torna al suo posto");
        things.Click(bag + 7);
        things.Drop(null);
        Require(things[bag + 7].Item == Item.Apple && things.Lifted.Empty, "lasciate fuori dai posti, le mele non tornano al loro posto");
        // Any thing on any place: the tools go into the bag and come back; apples on a tool's place swap with the tool;
        // two tools swap places; a tool on the hand's place. Collected things never fill an empty place of the column.
        things.Click(2);
        things.Drop(bag);
        Require(things[bag].Item == Item.Axe && things[2].Empty, "l'ascia non va nella sacca");
        things.Click(bag);
        things.Drop(2);
        Require(things[2].Item == Item.Axe && things[bag].Empty, "l'ascia non torna dalla sacca");
        things.Click(bag + 7);
        things.Drop(1);
        Require(things[1] == new Slot(Item.Apple, 10) && things.Lifted.Item == Item.Bow, "le mele non vanno al posto dell'arco, o l'arco non resta preso");
        things.Drop(bag + 7);
        things.Click(0);
        things.Drop(3);
        things.Drop(0);
        Require(things[3].Item == Item.Sword && things[0].Item == Item.Pickaxe, "spada e piccone non si scambiano di posto");
        things.Click(bag + 7);
        things.Drop(1);
        things.Drop(bag + 7);
        Require(things[1].Item == Item.Bow && things[bag + 7] == new Slot(Item.Apple, 10), "l'arco sulle mele non si scambia");
        things.Click(2);
        things.Drop(hand);
        Require(things[hand].Item == Item.Axe && things[2].Empty, "l'ascia non va al posto della mano");
        things.Add(Item.Apple, 96);
        Require(things[bag + 7].Count == Belongings.StackMost && things[bag] == new Slot(Item.Apple, 6) && things[2].Empty, "le mele raccolte riempiono un posto vuoto della colonna");
        // Heaps up to 100; the right button takes half (the larger), and with something taken up leaves one on a place.
        var heap = AtHand();
        Require(heap.Add(Item.Apple, 150) == 0 && heap[bag].Count == Belongings.StackMost && heap[bag + 1].Count == 55, "le mele non si ammucchiano fino a 100");
        heap.LiftHalf(bag + 1);
        Require(heap.Lifted.Count == 28 && heap[bag + 1].Count == 27, "il destro non prende metà");
        heap.PutOne(bag + 5);
        heap.PutOne(bag + 5);
        heap.PutOne(1); // (on the bow: nothing)
        Require(heap[bag + 5].Count == 2 && heap.Lifted.Count == 26 && heap[1].Item == Item.Bow, "il destro trascinando non lascia una mela per volta");
        heap.Drop(bag);
        Require(heap[bag].Count == Belongings.StackMost && heap.Lifted.Count == 26, "su una pila piena quanto non ci sta non resta preso");
        heap.Drop(bag + 1);
        Require(heap[bag + 1].Count == 53 && heap.Lifted.Empty, "le mele prese non si riuniscono alla loro pila");
        heap.LiftHalf(bag + 5);
        heap.LiftHalf(bag + 5); // (already lifting: nothing)
        Require(heap.Lifted.Count == 1 && heap[bag + 5].Count == 1, "metà di due non è una");
        heap.Drop(bag + 5);
        Require(heap[bag + 5].Count == 2, "rimessa sul suo posto, la metà non si riunisce");
        // Thrown out of the bag: off the places; a tool never.
        heap.Click(bag + 5);
        Require(heap.Throw() == new Slot(Item.Apple, 2) && heap.Total(Item.Apple) == 153, "le mele gettate restano nella sacca");
        heap.Click(0);
        Require(heap.Throw().Empty && heap[0].Item == Item.Sword, "la spada si getta via");
        // What is thrown falls to the ground in front, beyond the reach that gathers (not back in the bag at once),
        // and comes back walked over, once it has lain.
        var land = new TerrainField(1337);
        var ground = new Ground(land, new Blocks(land));
        var dropped = new Dropped();
        var feet = new Vector3(0f, land.Height(0f, 0f), 0f);
        heap.Click(bag + 1);
        dropped.Throw(heap.Throw(), feet, feet + new Vector3(0.3f, 0.8f, 0f), Vector3.UnitX, land);
        for (int i = 0; i < 30; i++)
        {
            dropped.Update(1f / 30, ground);
            Require(!dropped.Gather(feet, 0.9f, heap), "le mele gettate rientrano al volo nella sacca");
        }
        var lies = dropped.Save()[0];
        Require(dropped.Count == 1 && lies.Count == 53 && lies.X is > 1.6f and < 3.2f && MathF.Abs(lies.Z) < 0.3f, $"le mele gettate non cadono davanti ({lies.X:0.00}, {lies.Z:0.00})");
        for (int i = 0; i < 30; i++) dropped.Update(1f / 30, ground);
        Require(dropped.Gather(new Vector3(lies.X, lies.Y, lies.Z), 0.9f, heap) && dropped.Count == 0 && heap.Total(Item.Apple) == 153, "le mele gettate non si riprendono passandoci sopra");
        // The arrows are only the bow's count: shot, they leave it; about, they come back to it; never a thing.
        var archer = new Carried();
        var arrows = new Arrows { Store = archer };
        Require(arrows.Quiver == Carried.StartArrows, "l'arco non conta le frecce");
        arrows.Loose(Vector3.Zero, Vector3.UnitX * 30f, 1f, 1f);
        Require(archer.Arrows == Carried.StartArrows - 1 && Enumerable.Range(0, archer.Things.Count).All(p => archer.Things[p].Item != (Item)1), "la freccia scoccata non si toglie dal conto, o le frecce sono nella sacca");
        arrows.Clear();
        Require(archer.Arrows == Carried.StartArrows, "le frecce in giro non tornano");
        // (A save from when the arrows were on the belt and the tools apart: the arrows left out, the apples where they
        // lay, the missing tools back.)
        var older = new Belongings();
        older.Load([new Slot((Item)1, 7), new Slot(Item.Apple, 3)]);
        Require(older.Total((Item)1) == 0 && older[1] == new Slot(Item.Apple, 3) && Belongings.Tools.All(t => older.Find(t) >= 0),
            "un vecchio salvataggio tiene le frecce fra gli oggetti, perde gli attrezzi o sposta le mele");
        // (One from the afternoon of the eight places: things stay where they lay, missing tools come back.)
        older.Load([new Slot(Item.Apple, 2), new Slot(Item.Bow, 1), .. Enumerable.Repeat(default(Slot), 6), new Slot(Item.Sword, 1)]);
        Require(Belongings.Tools.All(t => older.Find(t) >= 0) && older[1].Item == Item.Bow && older[8].Item == Item.Sword && older[0] == new Slot(Item.Apple, 2) && older[hand].Empty,
            "un salvataggio a otto posti perde gli attrezzi o sposta le mele");
        // What is held, the lantern and what is collected are saved; a save without weapons is a fresh start.
        carried.Hold(2);
        carried.Things.Add(Item.Apple, 2);
        var again = new Carried();
        again.Load(JsonSerializer.Deserialize<CarriedSave>(JsonSerializer.Serialize(carried.Save())));
        Require(again.Held == Weapon.Axe && again.LanternLit && again.Things.Total(Item.Apple) == 2 && again.Arrows == Carried.StartArrows,
            "l'attrezzo in mano, la lanterna o quanto raccolto non si salvano");
        again.Load(new CarriedSave { Owned = [Weapon.Sword], Held = 17 });
        Require(again.HeldIndex == -1, "un posto che non c'è resta in mano");
        carried.Empty();
        again.Load(JsonSerializer.Deserialize<CarriedSave>(JsonSerializer.Serialize(carried.Save())));
        Require(again.HeldIndex == -1, "la mano vuota non si salva");
        again.Load(null);
        Require(again.Held == Weapon.Bow && !again.LanternLit && again.Things.Total(Item.Apple) == 0, "un salvataggio senza armi non riparte dal solo arco");
        again.Load(JsonSerializer.Deserialize<SaveData>("{}")!.Carried);
        Require(again.Held == Weapon.Bow, "un salvataggio vecchio non riparte dall'arco");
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
        var paths = new AncientWorld(terrain, start, 1337);
        var skeletons = new Skeletons(terrain, ground, trees, 1337) { Paths = paths, PackWait = (0f, 0f) }; // (rare in the game: here one after the other)
        const float dt = 0.05f;
        float Run(Vector3 player, bool night, float seconds, bool here = true)
        {
            float hurt = 0f;
            for (float t = 0; t < seconds; t += dt) hurt += skeletons.Update(player, here, night, dt);
            return hurt;
        }
        // At night packs of one to four, assorted, come onto the old paths round the player, out of
        // sight 50-80 m away, already walking, unaware of it (none rises from the ground).
        var risen = new List<(Vector2 Home, int Count)>();
        skeletons.Risen = (home, count) => risen.Add((home, count));
        var feet = new Vector2(center.X, center.Z);
        static float OffPath(Skeletons.Skeleton k)
        {
            var at = new Vector2(k.Position.X, k.Position.Z);
            return k.Path!.Points.Min(p => Vector2.Distance(p, at));
        }
        Run(center + new Vector3(0f, 200f, 0f), night: true, 40f, here: false);
        Require(risen.Count >= 2 && skeletons.All.Count <= 7, $"di notte {risen.Count} gruppi, {skeletons.All.Count} scheletri");
        foreach (var (home, count) in risen)
        {
            float away = Vector2.Distance(home, feet);
            Require(away is >= Skeletons.MarchNear - 0.1f and <= Skeletons.MarchFar + 0.1f && count is >= 1 and <= Skeletons.PackMost,
                $"un gruppo di {count} arriva a {away:0.0} m");
        }
        foreach (var g in skeletons.All.GroupBy(k => k.Home))
            Require(g.Select(k => k.Kind).Distinct().Count() == g.Count(), $"un gruppo di {g.Count()} non assortito");
        Require(skeletons.All.All(k => !k.Aware && k.Path is not null && k.State is Skeletons.State.Marching or Skeletons.State.Vanishing),
            "arrivano sapendo del giocatore, fuori dai sentieri o sorgendo da terra");
        // Unaware, they walk their paths slowly, keeping to them, the packs together.
        var was = skeletons.All.ToDictionary(k => k, k => 0f);
        skeletons.Rising = false;
        for (float t = 0; t < 30f; t += dt)
        {
            skeletons.Update(center + new Vector3(0f, 200f, 0f), false, true, dt);
            foreach (var k in skeletons.All) if (was.ContainsKey(k)) was[k] += k.Speed * dt;
        }
        skeletons.Rising = true;
        float walked = 0f, worst = 0f, slowest = float.MaxValue;
        int walkers = 0;
        foreach (var k in skeletons.All.Where(k => k.State == Skeletons.State.Marching && was.ContainsKey(k)))
        {
            walked += was[k];
            slowest = MathF.Min(slowest, was[k]);
            walkers++;
            worst = MathF.Max(worst, OffPath(k));
        }
        Require(walkers > 0 && slowest > 15f && worst < 4f, $"in 30 s camminano {walked / MathF.Max(1, walkers):0.0} m (il piu' lento {slowest:0.0}), fino a {worst:0.0} m dal sentiero");
        foreach (var g in skeletons.All.Where(k => k.State == Skeletons.State.Marching).GroupBy(k => k.Group))
            foreach (var a in g)
                Require(g.All(b => Vector2.Distance(new(a.Position.X, a.Position.Z), new(b.Position.X, b.Position.Z)) < 9f), "un gruppo si sparpaglia lungo il sentiero");
        float pace = walked / MathF.Max(1, walkers) / 30f;
        // How much of the land is within their reach of a path (where nights have them at all).
        int covered = 0, land = 0;
        var trailsNear = new List<Trail>();
        for (int i = 0; i < 400; i++)
        {
            var q = feet + new Vector2((i % 20 - 10) * 100f + 37f, (i / 20 - 10) * 100f + 11f);
            if (terrain.Height(q.X, q.Y) < TerrainField.WaterLevel + 0.3f) continue;
            land++;
            paths.TrailsNear(q, Skeletons.MarchFar, trailsNear);
            if (trailsNear.Any(t => t.Points.Any(p => Vector2.Distance(p, q) < Skeletons.MarchFar))) covered++;
        }
        // In the game a round now and then: over a whole night (15 minutes) several packs, the first within seconds of nightfall.
        var rare = new Skeletons(terrain, ground, trees, 1337) { Paths = paths };
        var rareRisen = new List<float>();
        float clock = 0f;
        rare.Risen = (_, _) => rareRisen.Add(clock);
        for (; clock < 900f; clock += dt) rare.Update(center + new Vector3(0f, 200f, 0f), false, true, dt);
        Require(rareRisen.Count is >= 4 and <= 14 && rareRisen[0] is > 0f and < 10f, $"in una notte {rareRisen.Count} gruppi, il primo dopo {(rareRisen.Count > 0 ? rareRisen[0] : 0f):0} s");
        // And met: a player running the paths all night (6 m/s, looking ahead, on along another path at
        // each end) sees some in front of it (the user ran many paths and met none: they came behind).
        var roam = new Skeletons(terrain, ground, trees, 1337) { Paths = paths };
        var seenOnes = new HashSet<Skeletons.Skeleton>();
        var onPath = paths.FirstTrail;
        float roamAlong = 0f;
        int roamDir = 1;
        var ends = new List<Trail>();
        for (float t = 0f; t < 900f; t += dt)
        {
            var pts = onPath.Points;
            roamAlong += roamDir * 6f * dt / Trail.Step;
            if (roamAlong <= 0f || roamAlong >= pts.Count - 1)
            {
                var end = pts[roamAlong <= 0f ? 0 : pts.Count - 1];
                paths.TrailsNear(end, 10f, ends);
                var next = ends.FirstOrDefault(x => x != onPath && (Vector2.Distance(x.Points[0], end) < 10f || Vector2.Distance(x.Points[^1], end) < 10f));
                if (next is null) roamDir = -roamDir;
                else
                {
                    bool fromStart = Vector2.Distance(next.Points[0], end) <= Vector2.Distance(next.Points[^1], end);
                    (onPath, roamDir, roamAlong) = (next, fromStart ? 1 : -1, fromStart ? 0f : next.Points.Count - 1);
                }
                roamAlong = Math.Clamp(roamAlong, 0f, onPath.Points.Count - 1);
                pts = onPath.Points;
            }
            int i0 = Math.Clamp((int)roamAlong, 0, pts.Count - 2);
            var here2 = Vector2.Lerp(pts[i0], pts[i0 + 1], roamAlong - i0);
            var ahead = Vector2.Normalize((pts[i0 + 1] - pts[i0]) * roamDir + new Vector2(1e-4f, 0f));
            roam.ViewFacing = MathF.Atan2(ahead.Y, ahead.X);
            var me = new Vector3(here2.X, terrain.Height(here2.X, here2.Y), here2.Y);
            roam.Update(me, false, true, dt); // (unseen by them: they keep to their paths, as when one goes by)
            foreach (var k in roam.All)
            {
                var d = new Vector2(k.Position.X, k.Position.Z) - here2;
                if (d.Length() < 40f && Vector2.Dot(Vector2.Normalize(d), ahead) > 0.5f) seenOnes.Add(k);
            }
        }
        int packsMet = seenOnes.Select(k => k.Group).Distinct().Count();
        Require(packsMet >= 3, $"correndo per i sentieri tutta la notte se ne vedono {seenOnes.Count} davanti, di {packsMet} gruppi");
        // None comes by a light, nor by day (not even in the shade).
        skeletons.Clear(); risen.Clear();
        skeletons.Lights.Add((feet, Skeletons.MarchFar + 10f));
        Run(center + new Vector3(0f, 200f, 0f), night: true, 20f, here: false);
        Require(risen.Count == 0, $"{risen.Count} gruppi arrivano nella luce");
        skeletons.Lights.Clear();
        Run(center + new Vector3(0f, 200f, 0f), night: false, 60f, here: false);
        Require(risen.Count == 0, $"di giorno arrivano {risen.Count} gruppi");
        Console.WriteLine($"        sui sentieri: correndo tutta la notte {seenOnes.Count} visti davanti, di {packsMet} gruppi; fermo in una notte {rareRisen.Count} gruppi (a {string.Join(", ", rareRisen.Select(t => $"{t:0}"))} s); {skeletons.All.Count} di giorno, passo {pace:0.00} m/s; terra entro {Skeletons.MarchFar} m da un sentiero {100f * covered / MathF.Max(1, land):0}%");
        // Gone as Minecraft's: past SpawnFar at once; far off and alone for long, by chance.
        skeletons.Clear(); risen.Clear();
        skeletons.Lights.Add((feet, Skeletons.MarchFar + 10f)); // (no new ones meanwhile)
        Skeletons.Skeleton Placed(float x)
        {
            var p = new Vector3(feet.X + x, terrain.Height(feet.X + x, feet.Y), feet.Y);
            var k = skeletons.Summon(Skeletons.Kind.Minion, p, new Vector2(p.X, p.Z));
            k.State = Skeletons.State.Idle; k.Aware = false;
            return k;
        }
        var farOff = Placed(Skeletons.SpawnFar + 6f);
        var alone = Placed(40f);
        var near = Placed(-20f);
        Run(center, night: true, 0.2f, here: false);
        Require(farOff.State is Skeletons.State.Vanishing or Skeletons.State.Gone && alone.Alive && alone.State != Skeletons.State.Vanishing,
            "oltre la distanza massima non sparisce subito (o sparisce chi e' piu' vicino)");
        float lonelyFor = 0f;
        for (; lonelyFor < 300f && alone.State is not (Skeletons.State.Vanishing or Skeletons.State.Gone); lonelyFor += dt)
            skeletons.Update(center, false, true, dt);
        Require(lonelyFor > 30f && lonelyFor < 300f && near.State is not (Skeletons.State.Vanishing or Skeletons.State.Gone),
            $"lontano e solo sparisce dopo {lonelyFor:0} s (o sparisce anche quello vicino)");
        skeletons.Lights.Clear();
        Console.WriteLine($"        come in Minecraft: via oltre {Skeletons.SpawnFar} m; solo e lontano sparito dopo {lonelyFor:0} s");
        // Out of sight: none rises or goes where the view looks (they were seen coming and going all night).
        skeletons.Clear(); risen.Clear();
        skeletons.ViewFacing = 0f;
        Run(center + new Vector3(0f, 200f, 0f), night: true, 30f, here: false);
        Require(risen.Count > 0 && risen.All(r => skeletons.Unseen(r.Home, feet)),
            $"sorgono davanti alla visuale ({risen.Count} gruppi)");
        skeletons.Clear();
        skeletons.Lights.Add((feet, Skeletons.MarchFar + 10f));
        var seen = Placed(40f);
        Run(center, night: true, 150f, here: false);
        Require(seen.State is not (Skeletons.State.Vanishing or Skeletons.State.Gone), "sparisce sotto gli occhi");
        skeletons.ViewFacing = MathF.PI;
        Run(center, night: true, 200f, here: false); // (by chance, 2.5% a second: 99.9% within 200 s)
        Require(seen.State is Skeletons.State.Vanishing or Skeletons.State.Gone, "fuori dalla visuale non sparisce piu'");
        skeletons.ViewFacing = float.NaN;
        skeletons.Lights.Clear();
        skeletons.Rising = false;
        // By day, one in the shade chasing a player in the sun stands at the shade's edge: it never
        // steps out and flees back (it trembled there).
        Vector2? shade = null, sun = null;
        for (int i = 0; i < 4000 && sun is null; i++)
        {
            var q = feet + new Vector2((i % 80 - 40) * 4f, (i / 80 - 25) * 4f);
            if (terrain.Height(q.X, q.Y) < TerrainField.WaterLevel + 0.5f || !skeletons.Shaded(q)) continue;
            for (int a = 0; a < 16 && sun is null; a++)
            {
                var o = q + new Vector2(MathF.Cos(a * 0.39f), MathF.Sin(a * 0.39f)) * 12f;
                if (terrain.Height(o.X, o.Y) > TerrainField.WaterLevel + 0.5f && !skeletons.Shaded(o)) (shade, sun) = (q, o);
            }
        }
        Require(shade is not null, "nessuna ombra fitta con un prato accanto");
        var lurker = skeletons.Summon(Skeletons.Kind.Rogue, new Vector3(shade!.Value.X, terrain.Height(shade.Value.X, shade.Value.Y), shade.Value.Y), shade.Value);
        lurker.State = Skeletons.State.Chasing;
        var sunAt = new Vector3(sun!.Value.X, terrain.Height(sun.Value.X, sun.Value.Y), sun.Value.Y);
        for (float t = 0f; t < 15f; t += dt) skeletons.Update(sunAt, true, false, dt);
        float edgeGap = Vector2.Distance(new(lurker.Position.X, lurker.Position.Z), sun.Value);
        Require(lurker.Alive && lurker.Burn == 0f && skeletons.Shaded(new(lurker.Position.X, lurker.Position.Z)) && lurker.State == Skeletons.State.Chasing,
            $"di giorno al limite dell'ombra: brucia {lurker.Burn:0.00}, a {edgeGap:0.0} m dal giocatore al sole");
        skeletons.Clear();
        // In the sun they catch fire: they forget the player and run about wildly (bolting, running
        // round, lurching right and left), the health going down slowly; burnt out, they stop and burst.
        var modes = new HashSet<int>();
        var burner = skeletons.Summon(Skeletons.Kind.Warrior, sunAt + new Vector3(1.5f, 0f, 0f), sun.Value);
        burner.State = Skeletons.State.Chasing;
        var crumbled = new List<Vector3>();
        var lit = new Vector2(burner.Position.X, burner.Position.Z);
        float halfway = 0f, ran = 0f, farthest = 0f, burnHurt = 0f, burnFor = 0f;
        bool panicked = true;
        int ways = 0;
        float lastTurn = 0f;
        for (; burnFor < 30f && burner.State != Skeletons.State.Gone; burnFor += dt)
        {
            float heading = burner.Heading;
            burnHurt += skeletons.Update(sunAt, true, false, dt);
            crumbled.AddRange(skeletons.Crumbled);
            if (halfway == 0f && burner.Health <= Skeletons.Health / 2f) halfway = burnFor;
            if (burner.State == Skeletons.State.Burning)
            {
                ran += burner.Speed * dt;
                modes.Add(burner.PanicMode);
                farthest = MathF.Max(farthest, Vector2.Distance(new(burner.Position.X, burner.Position.Z), lit));
                float turn = MathF.IEEERemainder(burner.Heading - heading, MathF.Tau);
                if (MathF.Abs(turn) > 1e-4f && MathF.Sign(turn) != MathF.Sign(lastTurn)) { ways++; lastTurn = turn; }
            }
            if (burnFor > 0.1f && burner.State is not (Skeletons.State.Burning or Skeletons.State.Burnt or Skeletons.State.Gone) || burner.Aware) panicked = false;
        }
        Require(burner.State == Skeletons.State.Gone && crumbled.Count == 1 && panicked && burnHurt == 0f && halfway is > 2f and < 4f && burnFor is > 6f and < 9f
            && ran > 22f && ways >= 3 && modes.Count >= 2, // (6 s of agony: two or three of its spells)
            $"al sole: meta' salute dopo {halfway:0.0} s, scoppia dopo {burnFor:0.0} s ({crumbled.Count}); in preda al fuoco {panicked}, danno {burnHurt}, corre {ran:0} m fino a {farthest:0.0} m, {ways} versi, {modes.Count} modi");
        skeletons.Clear();
        // Round a trunk in its way, and through a thick wood (they stuck among the trunks).
        var wood = new List<TreeInstance>();
        trees.Near(new Vector3(shade.Value.X, terrain.Height(shade.Value.X, shade.Value.Y), shade.Value.Y), 12f, wood);
        var trunk = wood.Where(tr => TreeModels.TrunkRadius(tr.Variant) * tr.Scale > 0.15f).OrderByDescending(tr => TreeModels.TrunkRadius(tr.Variant) * tr.Scale).First();
        var trunkAt = new Vector2(trunk.Position.X, trunk.Position.Z);
        float thick = TreeModels.TrunkRadius(trunk.Variant) * trunk.Scale;
        int through = 0;
        for (int a = 0; a < 8; a++)
        {
            var w = new Vector2(MathF.Cos(a * 0.785f), MathF.Sin(a * 0.785f));
            var from = trunkAt - w * (thick + 1f);
            var walker = skeletons.Summon(Skeletons.Kind.Minion, new Vector3(from.X, terrain.Height(from.X, from.Y), from.Y), trunkAt + w * 10f);
            walker.State = Skeletons.State.Returning; walker.Aware = false;
            Run(center + new Vector3(0f, 200f, 0f), night: true, 12f, here: false);
            if (walker.State == Skeletons.State.Idle) through++;
            skeletons.Clear();
        }
        Require(through == 8, $"bloccati da un tronco: passano {through} su 8");
        Console.WriteLine($"        fuori dalla visuale nascono e spariscono; di giorno fermi al limite dell'ombra a {edgeGap:0.0} m; al sole corre {ran:0} m in {ran / MathF.Max(burnFor - Skeletons.CharSeconds, 1f):0.0} m/s (fino a {farthest:0.0} m, {ways} versi, {modes.Count} modi), meta' salute in {halfway:0.0} s, scoppio dopo {burnFor:0.0} s; attorno ai tronchi {through}/8");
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
        // At dawn, in the sun, it burns out.
        Run(far, night: false, 20f);
        Require(skeletons.All.Count == 0, "all'alba non bruciano");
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
                Bed = new BedSave(-750.5f, 31.2f, -340f),
            },
        };
        data.Options.SaveWorld = false;
        var back = JsonSerializer.Deserialize<SaveData>(JsonSerializer.Serialize(data))!;
        Require(back.Seed == 99 && back.Vitals == data.Vitals && !back.Options.SaveWorld, "seme, salute o opzioni persi");
        var previous = JsonSerializer.Deserialize<SaveData>("""{"Vitals":{"Health":61,"Hunger":27}}""")!;
        Require(previous.Vitals?.Health == 61f, "la salute di un salvataggio con fame non si legge");
        // (A save from when there was a bag and cubes on the ground: both are simply ignored.)
        var bagged = JsonSerializer.Deserialize<SaveData>("""{"Seed":7,"Slots":[{"Resource":6,"Count":3},null],"World":{"Drops":[{"Resource":6,"X":1,"Y":2,"Z":3}]}}""")!;
        Require(bagged.Seed == 7 && bagged.World is not null, "un salvataggio con la borsa non si legge");
        Require(back.World!.Blocks.SequenceEqual(data.World.Blocks) && back.World.PickedFruit[0] == data.World.PickedFruit[0], "mondo perso");
        // An old save (before health and fruit) still loads, with the defaults.
        var old = JsonSerializer.Deserialize<SaveData>("""{"Seed":5,"World":{"Blocks":[]}}""")!;
        Require(old.Vitals is null && old.World!.PickedFruit.Count == 0 && old.Options.SaveWorld, "un salvataggio vecchio non si legge");
        Require(back.World.Bed == data.World.Bed && old.World.Bed is null, "il letto dove si è dormito perso, o c'è in un salvataggio vecchio");
        // (The camera's distance is no longer kept: every game starts with the usual view.)
        Require(JsonSerializer.Deserialize<SaveData>("""{"Seed":3,"Options":{"CameraZoom":2.2}}""")!.Seed == 3, "un salvataggio con la distanza della telecamera non si legge");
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
            // (Down and landed: walking on, at 5.5 m/s since 6 November 2026, it reached the next step 7 m on, out of this check.)
            if (settled && descending.StepDropPhase < 0f) break;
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

    public static void ClimateOfTheHeights()
    {
        var terrain = new TerrainField(1337);
        var ground = new Ground(terrain, new Blocks(terrain));
        // Slopes: a mountain's flank as steep as one in ten of theirs, run up and down it.
        (float X, float Z, Vector3 Up) flank = default;
        foreach (var (x, z) in Grid(3000f, 17.3f))
        {
            float h = terrain.Height(x, z);
            if (h < 60f) continue;
            float gx = (terrain.Height(x + 0.6f, z) - terrain.Height(x - 0.6f, z)) / 1.2f, gz = (terrain.Height(x, z + 0.6f) - terrain.Height(x, z - 0.6f)) / 1.2f;
            float grade = MathF.Sqrt(gx * gx + gz * gz);
            if (grade is > 0.5f and < 0.65f) { flank = (x, z, new Vector3(gx, 0f, gz) / grade); break; }
        }
        Require(flank.Up != Vector3.Zero, "nessuna pendice ripida trovata");
        var feet = new Vector3(flank.X, terrain.Height(flank.X, flank.Z), flank.Z);
        float up = Player.SlopePace(ground, feet, flank.Up), down = Player.SlopePace(ground, feet, -flank.Up);
        float across = Player.SlopePace(ground, feet, new Vector3(-flank.Up.Z, 0f, flank.Up.X));
        Console.WriteLine($"        pendenza circa 0,57: in salita {up:0.00}, in discesa {down:0.00}, di traverso {across:0.00} della velocità");
        Require(up < 0.6f && down > 1.25f && across is > 0.85f and < 1.2f, $"la pendenza non pesa: salita {up:0.00}, discesa {down:0.00}, traverso {across:0.00}");

        // The climate: up a mountain the life of the warm lands gives way. Trees grown round a high flank.
        (float X, float Z) high = default;
        foreach (var (x, z) in Grid(3000f, 23.7f))
            if (terrain.Height(x, z) is > 130f and < 170f) { high = (x, z); break; }
        Require(high != default, "nessun monte trovato");
        var trees = new TreeField(terrain, 1337);
        var center = new Vector3(high.X, terrain.Height(high.X, high.Z), high.Z);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        do
        {
            trees.Update(center);
            Thread.Sleep(5);
            Require(watch.Elapsed.TotalSeconds < 120, "gli alberi non finiscono di generarsi");
        } while (!trees.Ready);
        var near = new List<TreeInstance>();
        trees.Near(center, 900f, near);
        bool Palm(TreeInstance t) => t.Variant >= TreeModels.VariantOf(TreeModels.Decoration.TallPalm) || t.Variant == TreeModels.VariantOf(TreeModels.Decoration.Palm) || t.Variant == TreeModels.VariantOf(TreeModels.Decoration.ShortPalm);
        bool Bright(TreeInstance t) => t.Variant == TreeModels.VariantOf(TreeModels.Decoration.Tulips) || t.Variant == TreeModels.VariantOf(TreeModels.Decoration.Lupins) || t.Variant == TreeModels.VariantOf(TreeModels.Decoration.GlowBells);
        float CoolAt(TreeInstance t) => terrain.Cool(t.Position.X, t.Position.Z, terrain.Height(t.Position.X, t.Position.Z));
        var cold = near.Where(t => CoolAt(t) >= 1f).ToList();
        var warm = near.Where(t => CoolAt(t) <= 0f).ToList();
        int daisies = cold.Count(t => t.Variant == TreeModels.VariantOf(TreeModels.Decoration.Daisies));
        Console.WriteLine($"        attorno a un monte ({high.X:0},{high.Z:0}, {center.Y:0} m): in alto {cold.Count} piante, {cold.Count(Palm)} palme, {cold.Count(Bright)} fiori vivaci, {daisies} margherite; in basso {warm.Count(Palm)} palme e {warm.Count(Bright)} fiori vivaci su {warm.Count}");
        Require(cold.Count > 50 && cold.Count(Palm) == 0 && cold.Count(Bright) == 0, $"in alto sui monti {cold.Count(Palm)} palme e {cold.Count(Bright)} fiori vivaci");
        Require(warm.Count(Bright) > 0, "in basso nessun fiore vivace");
        // (By the mountains too, whatever the height: no palm where a range's hills grow into mountains.)
        int palmsByRanges = near.Count(t => Palm(t) && terrain.MountainShare(t.Position.X, t.Position.Z) > 0.25f);
        Console.WriteLine($"        palme dove comincia un monte: {palmsByRanges}");
        Require(palmsByRanges == 0, $"{palmsByRanges} palme dove comincia un monte");

        // (The lowlands are left as they were: the cool there is only the cool lands' own, by the snowy ones.)
        int land = 0, plainCool = 0;
        foreach (var (x, z) in Grid(6000f, 41.3f))
        {
            float h = terrain.Height(x, z);
            if (h < TerrainField.WaterLevel) continue;
            land++;
            if (terrain.Cool(x, z, h) > 0.5f) plainCool++;
        }
        Console.WriteLine($"        fresco (palme e maiali che lasciano il posto: monti, i loro piedi e terre innevate) sul {100f * plainCool / land:0.0}% della terra");
        // Herds: no pigs up a mountain; rabbits there.
        var pigs = new Pigs(terrain, ground, 1337);
        var rabbits = new Pigs(terrain, ground, 1337, Pigs.Rabbit);
        int pigsHigh = 0, rabbitsHigh = 0, rabbitsInRanges = 0, rangeSquares = 0;
        var spawn = WorldScene.FindSpawn(terrain);
        var nearestRabbits = new Vector2(1e6f);
        for (int cz = -60; cz < 60; cz++)
            for (int cx = -60; cx < 60; cx++)
            {
                if (pigs.HerdAt(cx, cz, out var home, out _) && terrain.Cool(home.X, home.Y, terrain.Height(home.X, home.Y)) > Pigs.Pig.Cool) pigsHigh++;
                if (rabbits.HerdAt(cx, cz, out home, out _) && terrain.Cool(home.X, home.Y, terrain.Height(home.X, home.Y)) > 0.9f)
                {
                    rabbitsHigh++;
                    if (terrain.MountainShare(home.X, home.Y) > 0.3f && Vector2.Distance(home, spawn) < Vector2.Distance(nearestRabbits, spawn)) nearestRabbits = home;
                    if (terrain.MountainShare(home.X, home.Y) > 0.3f) rabbitsInRanges++;
                }
                if (terrain.MountainShare((cx + 0.5f) * Pigs.Cell, (cz + 0.5f) * Pigs.Cell) > 0.3f) rangeSquares++;
            }
        Console.WriteLine($"        branchi al fresco: {pigsHigh} di maialini, {rabbitsHigh} di conigli; tra i monti conigli in {100f * rabbitsInRanges / MathF.Max(1, rangeSquares):0}% dei quadrati di {Pigs.Cell} m, il piu' vicino alla partenza a {nearestRabbits.X:0},{nearestRabbits.Y:0}");
        Require(pigsHigh == 0 && rabbitsHigh > 0 && rabbitsInRanges > rangeSquares / 3, $"in alto {pigsHigh} branchi di maialini e {rabbitsHigh} di conigli");
    }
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

    public static void FootprintsInTheSnow()
    {
        var prints = new Footprints { SnowyAt = p => p.X < 50f };
        // Ten metres on the snow at 0.5 m a stride: about twenty prints, left and right in turn.
        for (float x = 0f; x <= 10f; x += 0.05f) prints.Walk(1, new Vector3(x, 0f, 0f), 0f, 0.5f, 0.09f, Footprints.Kind.Boot, 0.3f, 0.14f, true);
        Require(prints.All.Count is >= 19 and <= 21, $"{prints.All.Count} impronte in 10 m a 0,5 m per passo");
        Require(prints.All.Zip(prints.All.Skip(1)).All(pair => MathF.Sign(pair.First.Position.Z) == -MathF.Sign(pair.Second.Position.Z) && MathF.Abs(pair.First.Position.Z) > 0.08f),
            "le impronte non si alternano a destra e a sinistra");
        int before = prints.All.Count;
        // Off the snow, and in the air, none.
        for (float x = 50f; x <= 60f; x += 0.05f) prints.Walk(1, new Vector3(x, 0f, 0f), 0f, 0.5f, 0.09f, Footprints.Kind.Boot, 0.3f, 0.14f, true);
        for (float x = 0f; x <= 10f; x += 0.05f) prints.Walk(2, new Vector3(x, 0f, 5f), 0f, 0.5f, 0.09f, Footprints.Kind.Hoof, 0.2f, 0.2f, false);
        Require(prints.All.Count == before, $"impronte fuori dalla neve o in aria: {prints.All.Count - before}");
        // They stay a while, fade at the end, and are gone after their life.
        prints.Update(Footprints.Lifetime - Footprints.Fading / 2f);
        Require(prints.All.Count == before && Footprints.Fresh(prints.All[0]) is > 0.4f and < 0.6f, $"a meta' dello svanire: {Footprints.Fresh(prints.All[0]):0.00}");
        prints.Update(Footprints.Fading);
        Require(prints.All.Count == 0, $"{prints.All.Count} impronte restano oltre la loro vita");
        // Feet: a print where the foot coming down is, each time the lower one changes on the move;
        // none standing (both down, or one lifted and put back in place), none for the first.
        var feet = new Footprints { SnowyAt = _ => true };
        Vector3 Left(float x) => new(x, 0f, -0.1f);
        Vector3 Right(float x) => new(x + 0.3f, 0f, 0.1f);
        for (int step = 0; step < 6; step++)
        {
            float x = step * 0.6f;
            feet.Feet(7, Left(x), step % 2 == 0 ? 0f : 0.1f, Right(x), step % 2 == 0 ? 0.1f : 0f, 0.17f, Footprints.Kind.Boot, true);
        }
        Require(feet.All.Count == 5 && feet.All.Select((p, i) => p.Position.Z == (i % 2 == 0 ? 0.1f : -0.1f)).All(on => on),
            $"impronte dei piedi: {feet.All.Count} su 5 appoggi, o non dove il piede si posa");
        Require(feet.All.All(p => p.Length == 0.17f && p.Width == 0.17f), "impronte dei piedi non tonde");
        int walked = feet.All.Count;
        for (int k = 0; k < 20; k++) feet.Feet(7, Left(10f), k % 2 == 0 ? 0f : 0.1f, Right(10f), k % 2 == 0 ? 0.1f : 0f, 0.17f, Footprints.Kind.Boot, false);
        for (int k = 0; k < 20; k++) feet.Feet(7, Left(10f), 0f, Right(10f), 0.005f * (k % 2), 0.17f, Footprints.Kind.Boot, true);
        Require(feet.All.Count == walked, $"impronte da fermi: {feet.All.Count - walked}");

        // Never more than the most that are kept.
        for (float x = 0f; x <= 2000f; x += 0.1f) prints.Walk(3, new Vector3(x % 40f, 0f, MathF.Floor(x / 40f)), 0f, 0.5f, 0.09f, Footprints.Kind.Paw, 0.2f, 0.2f, true);
        Require(prints.All.Count <= Footprints.Most, $"{prints.All.Count} impronte, oltre {Footprints.Most}");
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
