using Alone.World;

static partial class Checks
{
    // The air's temperature (4 November 2026): 27 or 28 by day, never under 17 at night without rain, lower with it; health lost only out of 17..28, more the farther.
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
        foreach (float ok in (ReadOnlySpan<float>)[17f, 20f, 24f, 28f]) Require(Climate.Harm(ok) == 0f, $"a {ok} gradi si perde salute");
        Require(Climate.Harm(16f) > 0f && Climate.Harm(13f) > Climate.Harm(16f) && Climate.Harm(32f) > Climate.Harm(29f), "la salute non si perde di più lontano dai 17-28 gradi");
        Near(Climate.Harm(14f), 3f * Climate.ColdPerDegree, 1e-6f, "il danno non è proporzionale ai gradi");
        Near(Climate.Harm(14f), 2f * Climate.Harm(31f), 1e-6f, "il freddo non fa il doppio del caldo");
        // The body's temperature (5 November 2026): a minute in the cold without harm, then health goes; out of it, back to well. Running in the day's warmth the same towards the hot end.
        {
            var body = new Vitals();
            float snow = Climate.Harm(Climate.Outside(0.55f, 0, 0f, 0f, 1f));
            for (float t = 0f; t < Vitals.BodyTurnSeconds - 1f; t += 0.1f) body.Expose(0.1f, -1, snow);
            Require(body.Health == Vitals.Max && body.BodyHeat is < 0f and > -1f, $"nella neve si perde salute prima di un minuto ({body.Health:0.0})");
            for (float t = 0f; t < 10f; t += 0.1f) body.Expose(0.1f, -1, snow);
            Require(body.Health < Vitals.Max - 2f && body.BodyHeat == -1f, $"nella neve dopo un minuto non si perde salute ({body.Health:0.0})");
            Require((Vitals.Max - body.Health) % Vitals.ExposureBite == 0f, $"il freddo non toglie la salute a 5 punti per volta ({body.Health:0.0})");
            for (float t = 0f; t < Vitals.BodyTurnSeconds + 1f; t += 0.1f) body.Expose(0.1f, 0, 0f);
            Require(body.BodyHeat == 0f, "al riparo il corpo non torna normale");
            float health = body.Health;
            for (float t = 0f; t < Vitals.BodyTurnSeconds + 15f; t += 0.1f) body.Expose(0.1f, 1, Climate.RunHarm); // (0.4 a second: a bite of 5 in 12.5 s)
            Require(body.BodyHeat == 1f && body.Health < health - 1f && Climate.Outside(0.55f, 0, 0f, 0f, 0f) >= Climate.RunHeatFrom && Climate.Outside(0.1f, 0, 0f, 0f, 0f) < Climate.RunHeatFrom,
                "correndo di giorno non ci si surriscalda, o di notte sì");
        }
        // In a shut room always 21; a door open, going to the air out of doors.
        foreach (float outside in (ReadOnlySpan<float>)[27.5f, 17f, 13f, 2f])
            Require(Climate.Indoors(outside, 0f) == 21f && Climate.Indoors(outside, 1f) == outside && MathF.Abs(Climate.Indoors(outside, 0.5f) - (21f + outside) / 2f) < 1e-4f, $"in casa a {outside} gradi fuori non fa 21 a porta chiusa, o con la porta aperta non va a quella di fuori");
        Require(Climate.Harm(Climate.Indoors(2f, 0f)) == 0f, "in casa chiusa si perde salute");
        Require(Climate.Indoors(2f, 0f, 6f) > Climate.Indoors(2f, 0f) && Climate.Indoors(2f, 1f, 6f) > 2f, "il camino acceso non scalda la stanza");
        // Close to the fire, shut, over 28; farther in the same room a little less, still warmer than with no fire.
        float atFire = Climate.Indoors(2f, 0f, 0.8f), across = Climate.Indoors(2f, 0f, 4f);
        Require(atFire > Climate.ComfortHigh && across < atFire && across > Climate.Indoors(2f, 0f), $"vicino al camino {atFire:0.0} gradi, lontano {across:0.0}: non supera i 28 vicino o non cala allontanandosi");
        // In front of the fire hot whatever the cold, the door open in the snow at night; the snow at night far under the day's 2.
        Require(Climate.Indoors(-10f, 1f, 0.8f) > Climate.ComfortHigh, "davanti al camino con la porta aperta nella neve di notte non fa caldo");
        Require(Climate.Outside(0f, 0, 0f, 0f, 1f) < -9f && MathF.Abs(Climate.Outside(0.5f, 0, 0f, 0f, 1f) - Climate.SnowAir) < 0.01f, $"con la neve di notte {Climate.Outside(0f, 0, 0f, 0f, 1f):0.0} gradi, di giorno {Climate.Outside(0.5f, 0, 0f, 0f, 1f):0.0}");
        // The body goes to the cold end as fast as the cold is deep: at 7 degrees in BodyTurnSeconds, at -3 in half of it.
        {
            var mild = new Vitals(); var deep = new Vitals();
            for (float t = 0f; t < 10f; t += 0.1f) { mild.Expose(0.1f, Climate.Pull(7f, false), 0f); deep.Expose(0.1f, Climate.Pull(-3f, false), 0f); }
            Require(MathF.Abs(deep.BodyHeat - 2f * mild.BodyHeat) < 0.01f && mild.BodyHeat < 0f, $"il corpo non si raffredda in proporzione al freddo ({mild.BodyHeat:0.00} a 7 gradi, {deep.BodyHeat:0.00} a -3)");
            var frozen = new Vitals();
            for (float t = 0f; t < 70f; t += 0.1f) frozen.Expose(0.1f, -1f, 0f);
            for (float t = 0f; t < Vitals.BodyTurnSeconds / Climate.HearthPull + 0.5f; t += 0.1f) frozen.Expose(0.1f, Climate.HearthPull * Climate.Before(0.8f), 0f);
            Require(frozen.BodyHeat >= 0f && Climate.Before(3f) == 0f, $"davanti al camino il corpo congelato non torna normale in 10 s ({frozen.BodyHeat:0.00})");
            Require(Climate.Pull(20f, false) == 0f && Climate.Pull(20f, true) == Climate.RunPull && Climate.Pull(38f, false) == 1f, "la spinta del caldo o della corsa è sbagliata");
        }
        var vitals = new Vitals();
        vitals.Wear(1f);
        Require(vitals.Health == Vitals.Max - 1f && vitals.Hurt == 0f, "il freddo fa lampeggiare il rosso, o non toglie salute");
    }
}
