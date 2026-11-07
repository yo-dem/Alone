using System.Numerics;
using Alone.Rendering;
using Alone.World;
using Silk.NET.Input;
using Silk.NET.Maths;
using Silk.NET.OpenGL;
using Silk.NET.Windowing;
using Shader = Alone.Rendering.Shader;

namespace Alone;

// The opening (title, loading bar, fade from black) and the interface over the game.
public sealed partial class Game
{
    // Starting: the black, and in it the title (TitleCard) turning white over TitleInSeconds, with
    // a loading bar under it that creeps on by itself (never past 90%) while the land, the grass
    // and the trees around are built (LoadingMaxSeconds at the latest), and then fills up over
    // BarFillSeconds. Then, and not before WhiteSeconds, the whole screen, black, title and bar
    // together, fades out over FadeOutSeconds and the world is left. So nothing is ever seen being
    // built. It is drawn into the scene before the post-processing, so its letters glow (bloom).
    private const float TitleStart = 0.3f, TitleInSeconds = 0.6f, WhiteSeconds = 2.2f, FadeOutSeconds = 2.4f;
    private const float LoadingMaxSeconds = 12f, BarFillSeconds = 0.5f, BarPace = 1.8f;
    private double _loadedAt = double.NaN; // (seconds into the opening)
    // How far into the opening (a new game plays it again): it moves on at most MaxOpeningStep a
    // frame, so a slow frame (the first ones, compiling and creating buffers) slows the title down
    // instead of making it jump.
    private double _opening;
    private const double MaxOpeningStep = 1.0 / 30;
    private double Opening => _opening;
    private float _blackShown; // how opaque the opening's black is this frame (the grade keeps it black)

    // When the fade out starts (never, until the world around is built).
    private double FadeFrom => double.IsNaN(_loadedAt) ? double.PositiveInfinity : Math.Max(_loadedAt + BarFillSeconds, WhiteSeconds);

    /// <summary>Whether the opening's black still covers the whole screen (the world is not drawn then).</summary>
    private bool OpeningOpaque => Opening < FadeFrom;

    /// <summary>Whether the opening (title and fade from black) is over: until then the game answers no input at all.</summary>
    private bool IntroOver => Opening >= FadeFrom + FadeOutSeconds;

    private void DrawLoadingFade(int width, int height)
    {
        static float Smooth(double t) { float x = (float)Math.Clamp(t, 0.0, 1.0); return x * x * (3f - 2f * x); }
        _blackShown = 0f;
        if (IntroOver) return;
        double t = Opening;
        float shown = 1f - Smooth((t - FadeFrom) / FadeOutSeconds);
        _blackShown = shown;
        float white = Smooth((t - TitleStart) / TitleInSeconds);
        // The loading bar is a show: it creeps toward 90% while the world is built, then fills up.
        static float Creep(double t) => 0.9f * (1f - MathF.Exp(-(float)t / BarPace));
        float progress = double.IsNaN(_loadedAt) ? Creep(t) : float.Lerp(Creep(_loadedAt), 1f, Smooth((t - _loadedAt) / BarFillSeconds));
        // (The letters stay white, under the bloom's threshold, so they stay crisp; the glow
        // round them is drawn brighter, for the bloom to blur.)
        _hud.Begin(width, height);
        TitleCard.Draw(_hud, width, height, shown, new Vector4(white, white, white, shown), progress, white * shown, white * shown, (float)t);
        _hud.End();
    }

    /// <summary>The interface: the health and temperature bars, messages and the menu.</summary>
    private const double SufferBeat = 1.4;
    private const int BarWidth = 70, BarRight = 10, BarHeight = 5; // (70 by 5 since the night of 7 November 2026, "rendi più grandi termometro e mela ingrandendo anche le barre corrispondenti", 54 by 3 before; the health's and the temperature's bars, in the font's pixels: their width, their right end from the screen's; 34 wide until the evening of 7 November 2026, "rendiamo entrambe le barre più lunghe", 24 from the right with the icons right of them, 8 for a few hours with no apple, 70 for the temperature's beside the apple before)
    private const float HealthBarY = 14f, HeatBarY = 44f, CornerIconGap = 19f; // (12, 36 and 14 until the bigger icons and bars, the icons 12 then 18 font pixels while they were models; the bars' tops (28 for the temperature's until "distanziamo di più verticalmente le due barre"), and the apple and the thermometer left of them ("distanziamole anche dalle loro icone che preferisco a sinistra"): their middle that far from the bars' left end, their size)

    // The apple by the health's bar, slowly turning, and the thermometer by the temperature's (left of them since that evening; at first right) (7 November 2026: "mettessi a destra della barra della
    // salute la mela che gira, e accanto a quella della temperatura un piccolo termometro fatto con grafica simile"; the apple was gone for the morning).
    // The apple hops when the percentage shown changes and throbs below a quarter, as it did beside the percentage.
    private const float HealthHopSeconds = 0.55f;
    private float _healthShown = -1f;
    private double _healthHopAt = double.NegativeInfinity;
    private void DrawCornerIcons(int width, int s)
    {
        float shown = MathF.Ceiling(100f * _vitals.Health / Vitals.Max);
        if (_healthShown >= 0f && shown != _healthShown) _healthHopAt = _time;
        _healthShown = shown;
        float t = (float)(_time - _healthHopAt) / HealthHopSeconds, hop = 0f, swell = 1f;
        if (t is >= 0f and < 1f) (hop, swell) = (MathF.Abs(MathF.Sin(MathF.Tau * t)) * (1f - t) * 5 * s, 1f + 0.18f * MathF.Sin(MathF.PI * t));
        float throb = _vitals.Health < Vitals.Max / 4 ? 1f + 0.07f * MathF.Sin((float)_time * 7f) : 1f;
        // (Models of voxels, turning: for a night flat pixel art, "prova a usare icone 2d in pixel art per mela e termometro", then back on the 8th:
        // "la mela non è la mela a cubetti di prima... rimetti la mela 3D e prova a fare un termometro 3d ispirato all'immagine che ti ho mandato".)
        float x = width - (BarRight + BarWidth + CornerIconGap) * s;
        _icons.Draw(Resource.Fruit, 1, x, (HealthBarY + BarHeight / 2f) * s - hop, CornerIconSize * s * swell * throb, (float)_time * 1.2f);
        _icons.DrawThermometer(x, (HeatBarY + BarHeight / 2f) * s, ThermometerIconSize * s, (float)_time * 0.8f);
    }
    private const float CornerIconSize = 18f, ThermometerIconSize = 20f; // (font pixels a unit of the model: the thermometer is some 1.3 units tall, the apple 1)

    private void DrawHud(int width, int height)
    {
        _hud.Begin(width, height);
        int s = _hud.Scale;
        var white = new Vector4(1f, 0.97f, 1f, 0.95f);
        var soft = new Vector4(0.9f, 0.86f, 1f, 0.75f);
        var red = new Vector4(1f, 0.45f, 0.5f, 1f);

        // Dying fades the screen to black, and waking up brings it back; a blow reddens it for a moment.
        float asleep = Math.Max(Math.Max(1f - (float)Math.Clamp((_time - _wokeAt) / WakeSeconds, 0, 1), DeathBlack), DozeBlack);
        if (asleep > 0f) _hud.Rect(0, 0, width, height, new Vector4(0f, 0f, 0f, asleep * asleep * (3f - 2f * asleep)));
        if (_vitals.Hurt > 0f) _hud.Rect(0, 0, width, height, new Vector4(0.7f, 0.05f, 0.15f, 0.3f * _vitals.Hurt));
        // Suffering the cold or the heat, a soft red round the view, beating every SufferBeat seconds (5 November 2026).
        if (_suffering > 0f)
        {
            float beat = MathF.Exp(-3f * (float)(_time / SufferBeat % 1.0));
            _hud.Vignette(new Vector4(0.6f, 0.02f, 0.08f, _suffering * (0.45f + 0.4f * beat)));
        }

        // A small cross where the view meets what a blow would reach (the middle of the screen,
        // through the eyes and from behind: the blow goes along the view).
        if (_strikeMark is { } mark && Vector4.Transform(new Vector4(mark, 1f), _viewProjection) is { W: > 0.1f } at)
        {
            float cx = MathF.Round((at.X / at.W * 0.5f + 0.5f) * width), cy = MathF.Round((0.5f - at.Y / at.W * 0.5f) * height);
            float arm = 5 * s, thick = Math.Max(2, s);
            var shade = new Vector4(0.08f, 0.05f, 0.14f, 0.6f);
            var cross = new Vector4(1f, 1f, 1f, 0.9f);
            _hud.Rect(cx - arm - 1, cy - thick / 2f - 1, 2 * arm + 2, thick + 2, shade);
            _hud.Rect(cx - thick / 2f - 1, cy - arm - 1, thick + 2, 2 * arm + 2, shade);
            _hud.Rect(cx - arm, cy - thick / 2f, 2 * arm, thick, cross);
            _hud.Rect(cx - thick / 2f, cy - arm, thick, 2 * arm, cross);
        }

        DrawSkeletonBars(width, height, s);
        // (The sword's charge, or how far the bow is drawn: the same bar.)
        if ((_swordSwing.Charging || _bow.Drawing) && !_menu.Open)
        {
            float w = 100 * s, h = 6 * s, x = (width - w) / 2f, y = height - 38 * s; // (where it was above the bar at the bottom, before the column on the left)
            float charge = _swordSwing.Charging ? _swordSwing.Charge : _bow.Tension;
            var color = Vector4.Lerp(new Vector4(0.95f, 0.8f, 0.3f, 1f), new Vector4(1f, 0.3f, 0.2f, 1f), charge);
            // (Full: the blow that fells is ready, and the bar beats bright.)
            if (charge >= SwordSwing.HeavyAt) color = Vector4.Lerp(color, new Vector4(1f, 0.95f, 0.85f, 1f), 0.5f + 0.5f * MathF.Sin((float)_time * 18f));
            _hud.Rect(x, y, w, h, new Vector4(0.06f, 0.04f, 0.1f, 0.85f));
            _hud.Rect(x + s, y + s, (w - 2 * s) * charge, h - 2 * s, color);
            // (The bow held on past the full draw: the extra draw fills the bar again, pale blue over the
            // red, and beats once it is all there.)
            if (!_swordSwing.Charging && _bow.Extra > 0f)
            {
                var extra = new Vector4(0.35f, 0.75f, 1f, 1f);
                if (_bow.Extra >= 1f) extra = Vector4.Lerp(extra, new Vector4(1f, 1f, 1f, 1f), 0.5f + 0.5f * MathF.Sin((float)_time * 24f));
                _hud.Rect(x + s, y + s, (w - 2 * s) * _bow.Extra, h - 2 * s, extra);
            }
            _hud.Frame(x, y, w, h, s, white);
        }

        // The tree or the block being broken: a small bar floating by the trunk, or on the block (a little
        // under its middle), emptying blow by blow.
        if (_hands.Breaking is { } felling)
        {
            var clip = Vector4.Transform(new Vector4(felling.At, 1f), _viewProjection);
            if (clip.W > 0.1f)
            {
                float barW = 34 * s, barH = 4 * s;
                float x = (clip.X / clip.W * 0.5f + 0.5f) * width - barW / 2f, y = (0.5f - clip.Y / clip.W * 0.5f) * height + (felling.Block ? 10 * s : 0);
                _hud.Rect(x - s, y - s, barW + 2 * s, barH + 2 * s, new Vector4(0.08f, 0.05f, 0.14f, 0.7f));
                _hud.Rect(x, y, barW * Math.Clamp(felling.Left, 0f, 1f), barH, new Vector4(1f, 0.55f, 0.8f, 0.95f));
            }
        }

        // A column on the left (25 October 2026, "cambiamo paradigma", after a day of a bar at the bottom
        // as in Minecraft): the four tools' places and the hand's, numbered 1 to 5 (Game.Bag), then the
        // lantern's box (F), lit when it is in the left hand; what is held is framed in pink. Each thing
        // lies still in its box, in profile (Game.Bag.DrawItem; they turned until 25 October 2026).
        int lanternSize = LanternBox(s);
        var pink = new Vector4(1f, 0.55f, 0.85f, 0.95f);
        var lanternAt = LanternCorner(width, height, s);
        _hud.Rect(lanternAt.X, lanternAt.Y, lanternSize, lanternSize, _carried.LanternLit ? new Vector4(0.3f, 0.1f, 0.3f, 0.65f) : new Vector4(0.08f, 0.05f, 0.14f, 0.55f));
        _hud.Frame(lanternAt.X, lanternAt.Y, lanternSize, lanternSize, Math.Max(1, _carried.LanternLit ? s : s / 2), _carried.LanternLit ? pink : new Vector4(1f, 1f, 1f, 0.25f));
        // The map's box (M) beside the lantern's, alike, lit while the map is held (8 November 2026: "aggiungi lo spazio per la mappa su un pulsantino con M
        // esattamente come abbiamo fatto per la lanterna"; beside it rather than under, so the column stays clear of the minimap).
        var mapAt = lanternAt + new Vector2(lanternSize + BarGap(s), 0f);
        _hud.Rect(mapAt.X, mapAt.Y, lanternSize, lanternSize, _mapOpen ? new Vector4(0.3f, 0.1f, 0.3f, 0.65f) : new Vector4(0.08f, 0.05f, 0.14f, 0.55f));
        _hud.Frame(mapAt.X, mapAt.Y, lanternSize, lanternSize, Math.Max(1, _mapOpen ? s : s / 2), _mapOpen ? pink : new Vector4(1f, 1f, 1f, 0.25f));
        DrawPlaceBoxes(width, height, s, pink);
        _hud.End();
        if (MinimapShown) DrawMinimap(width, height, s);
        _icons.Begin(width, height);
        if (_carried.Owned.Contains(Weapon.Lantern))
            _icons.Draw(_lantern, lanternAt.X + lanternSize / 2f, lanternAt.Y + lanternSize / 2f, lanternSize * 0.85f, 0f, 0.5f); // (still, as the things)
        DrawPlaceItems(width, height, s);
        DrawCornerIcons(width, s);

        _icons.End();
        _hud.Begin(width, height);
        if (MinimapShown) DrawMinimapFrame(s, white);
        _hud.Text("F", lanternAt.X + 2 * s, lanternAt.Y + 2 * s, s, _carried.LanternLit ? white : soft);
        _hud.Text("M", mapAt.X + 2 * s, mapAt.Y + 2 * s, s, _mapOpen ? white : soft);
        DrawMapIcon(mapAt.X + lanternSize / 2f, mapAt.Y + lanternSize / 2f + 2 * s, s);
        DrawPlaceCounts(width, height, s, white, soft, red);
        // Two bars in the top right corner, one under the other (7 November 2026: "Per test voglio creare una barra che indichi la salute,
        // inizialmente tutta piena poi se perdo salute va sul rosso. Deve sostituire l'attuale percentuale con la mela... una barra con sopra la
        // percentuale di salute, poi sotto la barra con la temperatura ambiente e del corpo"; until then a turning apple with the percentage beside it).
        // First the health: full and green, shorter and redder as it goes, its percentage over it (rounded up: any health left never reads 0%).
        float cornerW = BarWidth * s, cornerH = BarHeight * s, barX = width - BarRight * s - cornerW;
        float healthY = HealthBarY * s, heatY = HeatBarY * s;
        float left = Math.Clamp(_vitals.Health / Vitals.Max, 0f, 1f);
        var healthy = new Vector4(0.45f, 0.9f, 0.5f, 0.95f); var dying = new Vector4(1f, 0.2f, 0.2f, 0.95f);
        _hud.Rect(barX - s, healthY - s, cornerW + 2 * s, cornerH + 2 * s, new Vector4(0.05f, 0.03f, 0.1f, 0.6f));
        _hud.Rect(barX, healthY, cornerW * left, cornerH, Vector4.Lerp(dying, healthy, left));
        _hud.TextCentered($"{(int)MathF.Ceiling(100f * left)}%", barX + cornerW / 2f, healthY - 8.5f * s, s, _vitals.Health < Vitals.Max / 4 ? red : white);
        // Then the body's temperature (5 November 2026: "barra che al centro è normale poi andando a sinistra va sul blu mentre il personaggio inizia
        // a congelare... o verso il rosso a destra quando fa troppo caldo"), over it the air's degrees (7 November 2026: "la temperatura visualizzata
        // deve essere quella dell'ambiente, non del corpo del personaggio"; that morning the body's, 37 at the middle; also in the menu's info):
        // blue under comfort, orange over it. (The comma by hand: InvariantGlobalization.)
        var cold = new Vector4(0.3f, 0.55f, 1f, 0.9f); var well = new Vector4(0.92f, 0.9f, 0.95f, 0.9f); var hot = new Vector4(1f, 0.25f, 0.2f, 0.9f);
        _hud.Rect(barX - s, heatY - s, cornerW + 2 * s, cornerH + 2 * s, new Vector4(0.05f, 0.03f, 0.1f, 0.6f));
        _hud.Gradient(barX, heatY, cornerW / 2, cornerH, cold, well);
        _hud.Gradient(barX + cornerW / 2, heatY, cornerW / 2, cornerH, well, hot);
        float heatAt = barX + cornerW * (0.5f + 0.5f * _vitals.BodyHeat);
        _hud.Rect(heatAt - 2 * s, heatY - 3 * s, 4 * s, cornerH + 6 * s, new Vector4(0.05f, 0.03f, 0.1f, 0.85f));
        _hud.Rect(heatAt - s, heatY - 2 * s, 2 * s, cornerH + 4 * s, white);
        float air = Temperature;
        _hud.TextCentered(air.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',') + "°", barX + cornerW / 2f, heatY - 10.5f * s, s,
            air < Climate.ComfortLow ? new Vector4(0.6f, 0.8f, 1f, 1f) : air > Climate.ComfortHigh ? new Vector4(1f, 0.65f, 0.3f, 1f) : white);

        for (int i = 0; i < _toasts.Count; i++)
        {
            var (message, color, until) = _toasts[i];
            float fade = (float)Math.Clamp((until - _time) / 0.6, 0, 1);
            _hud.TextCentered(message, width / 2f, height / 2f - (14 + 9 * (_toasts.Count - 1 - i)) * s, s, color with { W = color.W * fade });
        }

        if (_bagOpen)
        {
            _hud.End();
            DrawLifted(width, height, s);
            _hud.Begin(width, height);
            DrawCursor(s, white, red);
        }
        if (_menu.Open) _menu.Draw(_hud, width, _info, _clock, _time, _window.VSync, _window.WindowState == WindowState.Fullscreen, _save.Options.SaveWorld);

        _hud.End();
        if (_mapOpen) DrawFullMap(width, height, s, white); // (over the rest, in the middle: the world still seen round it)
    }
}
