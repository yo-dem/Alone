using Alone.World;

static partial class Checks
{
    // The air's temperature (4 November 2026): 27 or 28 by day, never under 17 at night without rain, lower with it; health lost only out of 20..28, more the farther.
    public static void TemperatureAndHealth()
    {
        for (double days = 0; days < 20; days += 0.37)
        {
            float noon = Climate.Outside(0.55f, days, 0f, 0f, 0f);
            Require(noon is >= 27f and <= 28f, $"di giorno {noon:0.0} gradi invece di 27-28");
            for (float hour = 0f; hour < 24f; hour += 0.25f)
            {
                float air = Climate.Outside(hour / 24f, days, 0f, 0f, 0f);
                Require(air is >= Climate.Night and <= 28f, $"alle {hour:0.00} {air:0.0} gradi senza pioggia");
            }
        }
        Near(Climate.Outside(3f / 24f, 0, 0f, 0f, 0f), 17f, 0.01f, "di notte senza pioggia non 17 gradi");
        Require(Climate.Outside(3f / 24f, 0, 1f, 0f, 0f) < 17f && Climate.Outside(0.55f, 0, 1f, 0f, 0f) < 27f, "la pioggia non rinfresca");
        Require(Climate.Outside(0.55f, 0, 0f, 0f, 1f) < 10f, "con la neve fa caldo");
        foreach (float ok in (ReadOnlySpan<float>)[20f, 24f, 28f]) Require(Climate.Harm(ok) == 0f, $"a {ok} gradi si perde salute");
        Require(Climate.Harm(17f) > 0f && Climate.Harm(14f) > Climate.Harm(17f) && Climate.Harm(32f) > Climate.Harm(29f), "la salute non si perde di più lontano dai 20-28 gradi");
        Near(Climate.Harm(17f), 3f * Climate.ColdPerDegree, 1e-6f, "il danno non è proporzionale ai gradi");
        Near(Climate.Harm(17f), 2f * Climate.Harm(31f), 1e-6f, "il freddo non fa il doppio del caldo");
        // In a shut room warmer than out of doors when colder there (at night, in rain or snow), as warm by day; a door open, as out of doors.
        foreach (float outside in (ReadOnlySpan<float>)[17f, 13f, 2f])
            Require(Climate.Indoors(outside, 0f) > outside + 2f && Climate.Indoors(outside, 1f) == outside && Climate.Indoors(outside, 0.5f) < Climate.Indoors(outside, 0f), $"in casa a {outside} gradi fuori non fa più caldo, o con la porta aperta non scende");
        Require(Climate.Harm(Climate.Indoors(17f, 0f)) == 0f, "in casa, di notte, si perde salute");
        Require(Climate.Indoors(27.5f, 0f) == 27.5f, "in casa di giorno la temperatura cambia");
        var vitals = new Vitals();
        vitals.Wear(1f);
        Require(vitals.Health == Vitals.Max - 1f && vitals.Hurt == 0f, "il freddo fa lampeggiare il rosso, o non toglie salute");
    }
}
