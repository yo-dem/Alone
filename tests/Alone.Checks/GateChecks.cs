using System.Numerics;
using Alone;
using Alone.Rendering;
using Alone.World;

static partial class Checks
{
    // La Torre's two skeletons (9 November 2026): the door stays shut until the password is said the right way round;
    // wrong answers leave it shut, the mage heard puts the password among the answers, and said, they step aside.
    public static void GatekeepersKeepTheDoor()
    {
        var terrain = new TerrainField(1337);
        var spawn = WorldScene.FindSpawn(terrain);
        var tower = Tower.PlaceNear(terrain, spawn + new Vector2(34f, 0f), spawn, (_, _) => false, TowerPlan.Bastion, 24f)!;
        terrain.SetSites([tower.Site]);
        var ground = new Ground(terrain, new Blocks(terrain));
        var door = tower.Doors[0];
        var outward = Vector2.Normalize(new Vector2(door.Middle.X - tower.Middle.X, door.Middle.Z - tower.Middle.Z));
        var gate = new Gatekeepers(door.Middle, outward, ground, open: false);
        var feet = new Vector3(door.Middle.X + outward.X * 4f, door.Middle.Y - 1f, door.Middle.Z + outward.Y * 4f);
        var eye = feet + new Vector3(0f, 1.1f, 0f);
        Vector3 At(int who) => Vector3.Normalize(gate.Keepers[who].Position + new Vector3(0f, 1f, 0f) - eye);
        void Hear() { while (gate.Saying is not null) gate.Talk(feet, eye, At(0)); }

        Require(gate.Keepers.All(k => Vector2.Distance(new(k.Position.X, k.Position.Z), new(door.Middle.X, door.Middle.Z)) < 2f), "i guardiani non stanno davanti alla porta");
        Require(gate.Talk(feet, eye, At(Gatekeepers.Warden)) && gate.Saying?.Speaker == Gatekeepers.Warden, "il guardiano non risponde al tasto azione");
        Hear();
        Require(gate.Choices.SequenceEqual(["APRITI SESAMO", "NON LA SO"]), $"prima del mago le risposte sono altre: {string.Join(", ", gate.Choices)}");
        Require(gate.Choose(0) && !gate.Open, "una risposta sbagliata apre");
        Hear();
        Require(gate.Talk(feet, eye, At(Gatekeepers.Mage)) && gate.Saying?.Speaker == Gatekeepers.Mage && gate.HeardMage, "il mago non parla");
        Hear();
        gate.Talk(feet, eye, At(Gatekeepers.Warden));
        Hear();
        Require(gate.Choices.Contains("LANTERNA"), "sentito il mago, la parola non è fra le risposte");
        Require(gate.Choose(gate.Choices.ToList().IndexOf("ANRETNAL")) && !gate.Open, "la parola al contrario apre");
        Hear();
        gate.Talk(feet, eye, At(Gatekeepers.Warden));
        Hear();
        Require(gate.Choose(gate.Choices.ToList().IndexOf("LANTERNA")) && gate.Open, "la parola giusta non apre");
        for (int i = 0; i < 300; i++) gate.Update(0.02f, feet);
        Require(gate.Keepers.All(k => Vector2.Distance(new(k.Position.X, k.Position.Z), new(k.Aside.X, k.Aside.Z)) < 0.05f), "i guardiani non si fanno da parte");
        // The way to the door between them: a body walking straight in is not pushed off.
        var walker = new Vector3(door.Middle.X + outward.X * 2f, feet.Y, door.Middle.Z + outward.Y * 2f);
        var before = walker;
        gate.Push(ref walker, Player.BodyRadius);
        Require(walker == before, "fatti da parte, i guardiani chiudono ancora il passaggio");
        door.Locked = true;
        door.Toggle();
        Require(!door.Open, "la porta chiusa a chiave si apre");
        door.Locked = false;
        tower.Reset();
    }
}
