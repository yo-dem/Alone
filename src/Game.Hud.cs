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

    // Health: one apple in the top right corner, slowly turning, with the
    // percentage beside it. The apple hops briefly when health changes and throbs below a quarter.
    private const float HealthHopSeconds = 0.55f;
    private const float IconSpin = 0.5f; // (radians a second: the tools turning in their boxes, a full turn in about 13 s)
    // The column of the tools shows only when what is held or the lantern changes (24 October 2026:
    // "non si tratta di inventario", the tool is seen in the hand): ToolsShown seconds, then it slides
    // out past the left edge in ToolsHide (the turning models cannot fade: they slide, the boxes fade too).
    private const float ToolsShown = 1.6f, ToolsHide = 0.4f;
    private double _toolsSeenAt = double.MinValue;
    private (int Held, bool Lit, int Owned) _toolsWere = (int.MinValue, false, 0);
    private float _healthShown = -1f;
    private double _healthHopAt = double.NegativeInfinity;

    private void DrawHealthApple(int width, int height, int s)
    {
        if (_healthShown >= 0f && _vitals.Health != _healthShown) _healthHopAt = _time;
        _healthShown = _vitals.Health;
        float t = (float)(_time - _healthHopAt) / HealthHopSeconds;
        float hop = 0f, swell = 1f;
        if (t is >= 0f and < 1f)
        {
            hop = MathF.Abs(MathF.Sin(MathF.Tau * t)) * (1f - t) * 5 * s;
            swell = 1f + 0.18f * MathF.Sin(MathF.PI * t);
        }
        float throb = _vitals.Health < Vitals.Max / 4 ? 1f + 0.07f * MathF.Sin((float)_time * 7f) : 1f;
        _icons.Draw(Resource.Fruit, 1, width - 43 * s, 14 * s - hop, 14 * s * swell * throb, (float)_time * 1.2f);
    }

    /// <summary>The interface: the health apple, messages and the menu (the kitten carries nothing, so there is no inventory).</summary>
    private void DrawHud(int width, int height)
    {
        _hud.Begin(width, height);
        int s = _hud.Scale;
        var white = new Vector4(1f, 0.97f, 1f, 0.95f);
        var soft = new Vector4(0.9f, 0.86f, 1f, 0.75f);
        var red = new Vector4(1f, 0.45f, 0.5f, 1f);

        // Dying fades the screen to black, and waking up brings it back; a blow reddens it for a moment.
        float asleep = Math.Max(1f - (float)Math.Clamp((_time - _wokeAt) / WakeSeconds, 0, 1), DeathBlack);
        if (asleep > 0f) _hud.Rect(0, 0, width, height, new Vector4(0f, 0f, 0f, asleep * asleep * (3f - 2f * asleep)));
        if (_vitals.Hurt > 0f) _hud.Rect(0, 0, width, height, new Vector4(0.7f, 0.05f, 0.15f, 0.3f * _vitals.Hurt));

        // Where the blow lands: a small cross where the view meets what a blow would reach (the
        // middle of the screen, through the eyes and from behind: the blow goes along the view).
        if (_strikeMark is { } mark && Vector4.Transform(new Vector4(mark, 1f), _viewProjection) is { W: > 0.1f } at)
        {
            float cx = MathF.Round((at.X / at.W * 0.5f + 0.5f) * width), cy = MathF.Round((0.5f - at.Y / at.W * 0.5f) * height);
            float arm = 5 * s, thick = Math.Max(2, s);
            float strength = _strikeReaches ? 1f : 0.35f;
            var shade = new Vector4(0.08f, 0.05f, 0.14f, 0.6f * strength);
            var cross = new Vector4(1f, 1f, 1f, 0.9f * strength);
            _hud.Rect(cx - arm - 1, cy - thick / 2f - 1, 2 * arm + 2, thick + 2, shade);
            _hud.Rect(cx - thick / 2f - 1, cy - arm - 1, thick + 2, 2 * arm + 2, shade);
            _hud.Rect(cx - arm, cy - thick / 2f, 2 * arm, thick, cross);
            _hud.Rect(cx - thick / 2f, cy - arm, thick, 2 * arm, cross);
            // With the bow, the arrows left in the quiver by the cross, below to its right (red when none is left).
            if (_carried.Held == Weapon.Bow)
                _hud.Text($"{_arrows.Quiver}", cx + arm + 3 * s, cy + 3 * s, s, _arrows.Quiver == 0 ? red : soft);
        }

        DrawSkeletonBars(width, height, s);
        // (The sword's charge, or how far the bow is drawn: the same bar.)
        if ((_swordSwing.Charging || _bow.Drawing) && !_menu.Open)
        {
            float w = 100 * s, h = 6 * s, x = (width - w) / 2f, y = height - 38 * s;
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

        // The column on the left edge, as before (the user's wish, 15 October 2026, after a day
        // with a row at the bottom): the tools, each with its key (1, 2, 3), and after a parting the
        // lantern (F), lit when it is in the left hand; what is held is framed in pink. Each turns
        // slowly in its box (IconSpin radians a second, each a little ahead of the one before).
        // Shown only for a while after a change (ToolsShown), then slid out.
        var toolsNow = (_carried.HeldIndex, _carried.LanternLit, _carried.Owned.Count);
        if (toolsNow != _toolsWere) (_toolsWere, _toolsSeenAt) = (toolsNow, _time);
        float hide = (float)Math.Clamp((_time - _toolsSeenAt - ToolsShown) / ToolsHide, 0, 1);
        hide = hide * hide * (3f - 2f * hide);
        int tools = _carried.Tools.Count, places = tools + 1, lanternPlace = tools;
        int slotSize = (int)(26 * s), gap = (int)MathF.Max(1, 4 * s), part = (int)(8 * s);
        float shown = 1f - hide;
        float barX = 10 * s - hide * (slotSize + 12 * s), barY = (height - (places * slotSize + (places - 1) * gap + part)) / 2f;
        float PlaceY(int p) => barY + p * (slotSize + gap) + (p >= lanternPlace ? part : 0);
        float Spin(int p) => (float)_time * IconSpin + p * 0.9f;
        var pink = new Vector4(1f, 0.55f, 0.85f, 0.95f);
        for (int p = 0; p < places; p++)
        {
            bool chosen = p < lanternPlace ? p == _carried.HeldIndex : _carried.LanternLit;
            if (shown <= 0f) break;
            _hud.Rect(barX, PlaceY(p), slotSize, slotSize, (chosen ? new Vector4(0.3f, 0.1f, 0.3f, 0.65f) : new Vector4(0.08f, 0.05f, 0.14f, 0.55f)) * new Vector4(1f, 1f, 1f, shown));
            _hud.Frame(barX, PlaceY(p), slotSize, slotSize, Math.Max(1, chosen ? s : s / 2), (chosen ? pink : new Vector4(1f, 1f, 1f, 0.25f)) * new Vector4(1f, 1f, 1f, shown));
        }
        _hud.End();
        _icons.Begin(width, height);
        for (int t = 0; t < tools && shown > 0f; t++)
            if (ToolModel(_carried.Tools[t]) is { } model)
                _icons.Draw(model, barX + slotSize / 2f, PlaceY(t) + slotSize / 2f, slotSize * 0.8f, 0.6f, Spin(t));
        if (_carried.Owned.Contains(Weapon.Lantern) && shown > 0f)
            _icons.Draw(_lantern, barX + slotSize / 2f, PlaceY(lanternPlace) + slotSize / 2f, slotSize * 0.72f, 0f, Spin(lanternPlace));
        DrawHealthApple(width, height, s);
        _icons.End();
        _hud.Begin(width, height);
        var toolsFade = new Vector4(1f, 1f, 1f, shown);
        for (int t = 0; t < tools && shown > 0f; t++) _hud.Text($"{t + 1}", barX + 2 * s, PlaceY(t) + 2 * s, s, soft * toolsFade);
        if (shown > 0f) _hud.Text("F", barX + 2 * s, PlaceY(lanternPlace) + 2 * s, s, (_carried.LanternLit ? white : soft) * toolsFade);
        // The arrows in the quiver, at the bow's box's bottom right (red when none is left), while the column shows.
        for (int t = 0; t < tools && shown > 0f; t++)
            if (_carried.Tools[t] == Weapon.Bow)
            {
                string quiver = $"{_arrows.Quiver}";
                _hud.Text(quiver, barX + slotSize - 2 * s - Hud.TextWidth(quiver, s), PlaceY(t) + slotSize - 9 * s, s, (_arrows.Quiver == 0 ? red : white) * toolsFade);
            }
        // (Rounded up: any health left never reads 0%.)
        string health = $"{(int)MathF.Ceiling(100f * _vitals.Health / Vitals.Max)}%";
        _hud.Text(health, width - 33 * s, 10.5f * s, s, _vitals.Health < Vitals.Max / 4 ? red : white);

        for (int i = 0; i < _toasts.Count; i++)
        {
            var (message, color, until) = _toasts[i];
            float fade = (float)Math.Clamp((until - _time) / 0.6, 0, 1);
            _hud.TextCentered(message, width / 2f, height / 2f - (14 + 9 * (_toasts.Count - 1 - i)) * s, s, color with { W = color.W * fade });
        }

        if (_menu.Open) _menu.Draw(_hud, width, _info, _clock, _time, _window.VSync, _window.WindowState == WindowState.Fullscreen, _save.Options.SaveWorld);

        _hud.End();
    }
}
