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

    // Two compact trays in the top corners hold the ten hearts and ten apples. Each icon is
    // worth a tenth; its fill and brief hop still show changes at a glance.
    private const int NeedIcons = 10;
    private const float NeedHopSeconds = 0.55f;
    private readonly float[,] _needShown = new float[2, NeedIcons];
    private readonly double[,] _needHopAt = new double[2, NeedIcons];
    private bool _needsSeen;
    private readonly (float X, float Y, float Size, float Fill, float Tilt)[] _needPlaced = new (float, float, float, float, float)[2 * NeedIcons];

    private void DrawNeedTrays(int width, int s)
    {
        float margin = 10 * s, cell = 17 * s, gap = 2 * s, pad = 4 * s;
        float trayWidth = 5 * cell + 4 * gap + 2 * pad;
        float trayHeight = 2 * cell + gap + 2 * pad;
        for (int row = 0; row < 2; row++)
        {
            float x = row == 0 ? margin : width - margin - trayWidth;
            float y = margin;
            var accent = row == 0 ? new Vector4(1f, 0.45f, 0.85f, 0.65f) : new Vector4(1f, 0.69f, 0.43f, 0.65f);
            _hud.Rect(x, y, trayWidth, trayHeight, new Vector4(0.08f, 0.05f, 0.14f, 0.55f));
            _hud.Frame(x, y, trayWidth, trayHeight, Math.Max(1, s / 2), accent with { W = 0.34f });
            for (int i = 0; i < NeedIcons; i++)
            {
                float cx = x + pad + i % 5 * (cell + gap);
                float cy = y + pad + i / 5 * (cell + gap);
                _hud.Rect(cx, cy, cell, cell, new Vector4(0.04f, 0.03f, 0.09f, 0.38f));
                _hud.Frame(cx, cy, cell, cell, Math.Max(1, s / 2), accent with { W = 0.2f });
            }
        }
    }

    private void DrawNeeds(int width, int s)
    {
        float margin = 10 * s, cell = 17 * s, gap = 2 * s, pad = 4 * s;
        float trayWidth = 5 * cell + 4 * gap + 2 * pad;
        float size = 12 * s;
        float per = Vitals.Max / NeedIcons;
        for (int row = 0; row < 2; row++)
        {
            float value = row == 0 ? _vitals.Health : _vitals.Hunger;
            float throb = value < Vitals.Max / 4 ? 1f + 0.07f * MathF.Sin((float)_time * 7f) : 1f;
            for (int i = 0; i < NeedIcons; i++)
            {
                float fill = Math.Clamp((value - i * per) / per, 0f, 1f), was = _needShown[row, i];
                static int State(float f) => f <= 0f ? 0 : f >= 1f ? 2 : 1;
                if (!_needsSeen) _needHopAt[row, i] = double.NegativeInfinity;
                else if (State(fill) != State(was) || MathF.Abs(fill - was) > 0.2f) _needHopAt[row, i] = _time;
                _needShown[row, i] = fill;

                float t = (float)(_time - _needHopAt[row, i]) / NeedHopSeconds;
                float hop = 0f, swell = 1f, tilt = 0f;
                if (t is >= 0f and < 1f)
                {
                    hop = MathF.Abs(MathF.Sin(MathF.Tau * t)) * (1f - t) * 7 * s;
                    swell = 1f + 0.18f * MathF.Sin(MathF.PI * t);
                    tilt = 0.5f * MathF.Sin(MathF.Tau * t) * (1f - t);
                }
                float trayX = row == 0 ? margin : width - margin - trayWidth;
                float x = trayX + pad + cell / 2 + i % 5 * (cell + gap);
                float y = margin + pad + cell / 2 + i / 5 * (cell + gap);
                _needPlaced[row * NeedIcons + i] = (x, y - hop * 0.55f, size * swell * throb, fill, tilt);
            }
        }
        _needsSeen = true;
        // The black rims first (they write no depth), then the icons over them.
        float rim = MathF.Max(1f, 0.4f * s);
        for (int pass = 0; pass < 2; pass++)
        for (int k = 0; k < _needPlaced.Length; k++)
        {
            var need = k < NeedIcons ? IconRenderer.Need.Heart : IconRenderer.Need.Apple;
            var p = _needPlaced[k];
            if (pass == 0) _icons.DrawNeedOutline(need, p.X, p.Y, p.Size, p.Tilt, rim);
            else _icons.DrawNeed(need, p.X, p.Y, p.Size, p.Fill, p.Tilt);
        }
    }

    /// <summary>The interface: the materials column, the progress of a blow, messages and the menu.</summary>
    private void DrawHud(int width, int height)
    {
        _hud.Begin(width, height);
        int s = _hud.Scale;
        var white = new Vector4(1f, 0.97f, 1f, 0.95f);
        var soft = new Vector4(0.9f, 0.86f, 1f, 0.75f);
        var red = new Vector4(1f, 0.45f, 0.5f, 1f);

        // Waking up after dying, the screen comes back from black; a blow reddens it for a moment.
        float asleep = 1f - (float)Math.Clamp((_time - _wokeAt) / WakeSeconds, 0, 1);
        if (asleep > 0f) _hud.Rect(0, 0, width, height, new Vector4(0f, 0f, 0f, asleep * asleep * (3f - 2f * asleep)));
        if (_vitals.Hurt > 0f) _hud.Rect(0, 0, width, height, new Vector4(0.7f, 0.05f, 0.15f, 0.3f * _vitals.Hurt));
        DrawNeedTrays(width, s);

        // The inventory: a column of slots in the middle of the left edge, each with its material
        // turning in it and the count; the one in hand glows with a pink halo. On the move, it slides
        // out of the screen to the left; standing still or turning the wheel brings it back in place.
        int slotSize = 26 * s, gap = 4 * s;
        // Coming in, a damped spring, 1 - cos(3.5 pi t) e^(-4.5 t): it springs about a quarter of
        // the way past its place to the right, then settles with smaller and smaller bounces (and
        // is exactly in place at t = 1). Going out, 1 - easeInBack(1 - shown): it first draws back
        // a touch to the right, then slides away.
        const float back = 2.6f;
        static float InBack(float t) => (back + 1f) * t * t * t - back * t * t;
        static float Spring(float t) => 1f - MathF.Cos(3.5f * MathF.PI * t) * MathF.Exp(-4.5f * t);
        float slide = _inventoryEntering ? Spring(_inventoryShown) : 1f - InBack(1f - _inventoryShown);
        float barX = float.Lerp(-slotSize - 12 * s, 10 * s, slide);
        float barY = (height - (Inventory.SlotCount * slotSize + (Inventory.SlotCount - 1) * gap)) / 2f;
        float SlotX(int i) => barX;
        float SlotY(int i) => barY + i * (slotSize + gap);
        var pink = new Vector4(1f, 0.45f, 0.85f, 1f);
        float pulse = 0.8f + 0.2f * MathF.Sin((float)_time * 3f);
        for (int ring = 4; ring >= 1; ring--)
        {
            // The halo: soft rings fading outward around the slot in hand.
            float r = ring * 1.5f * s;
            _hud.Rect(SlotX(_slot) - r, SlotY(_slot) - r, slotSize + 2 * r, slotSize + 2 * r, (pink with { W = 0.12f * pulse }));
        }
        for (int i = 0; i < Inventory.SlotCount; i++)
        {
            bool selected = i == _slot;
            _hud.Rect(SlotX(i), SlotY(i), slotSize, slotSize, (selected ? new Vector4(0.30f, 0.10f, 0.28f, 0.8f) : new Vector4(0.08f, 0.05f, 0.14f, 0.55f)));
            _hud.Frame(SlotX(i), SlotY(i), slotSize, slotSize, selected ? 2 * s : Math.Max(1, s / 2), (selected ? pink : new Vector4(1f, 1f, 1f, 0.25f)));
        }
        _hud.End();
        _icons.Begin(width, height);
        for (int i = 0; i < Inventory.SlotCount; i++)
            if (_inventory[i] is { } stack)
            {
                float turn = (float)_time * 1.2f + i * 0.7f;
                _icons.Draw(stack.Resource, stack.Count, SlotX(i) + slotSize / 2f, SlotY(i) + slotSize / 2f - s, slotSize * 0.55f, turn);
            }
        DrawNeeds(width, s);
        _icons.End();
        _hud.Begin(width, height);
        for (int i = 0; i < Inventory.SlotCount; i++)
        {
            if (_inventory[i] is not { } stack) continue;
            // At most three characters, so counts never run into the next slot: 999, then 1K, 12K...
            string number = stack.Count < 1000 ? stack.Count.ToString() : $"{stack.Count / 1000}K";
            _hud.Text(number, SlotX(i) + slotSize - Hud.TextWidth(number, s) - s, SlotY(i) + slotSize - 8 * s, s, (white));
        }

        // How far the blow has got, while breaking something (nothing is named: the world speaks for itself).
        float centerX = width / 2f;
        if (_hands.BreakProgress is { } done)
        {
            float y = height / 2f + 12 * s, barWidth = 50 * s;
            _hud.Rect(centerX - barWidth / 2, y, barWidth, 2 * s, new Vector4(0f, 0f, 0f, 0.5f));
            _hud.Rect(centerX - barWidth / 2, y, barWidth * done, 2 * s, white);
        }

        // Messages, newest at the bottom, fading out.
        for (int i = 0; i < _toasts.Count; i++)
        {
            var (text, color, until) = _toasts[i];
            float fade = (float)Math.Clamp((until - _time) / 0.6, 0, 1);
            _hud.TextCentered(text, centerX, height / 2f - (14 + 9 * (_toasts.Count - 1 - i)) * s, s, color with { W = color.W * fade });
        }

        if (_menu.Open) _menu.Draw(_hud, width, _info, _clock, _time, _window.VSync, _window.WindowState == WindowState.Fullscreen, _save.Options.SaveWorld);

        _hud.End();
    }
}
