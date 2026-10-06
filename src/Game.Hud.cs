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

    // The hearts and apples of health and hunger, in pixels of the HUD's scale: X body, H its
    // glint, S the apple's stalk, L its leaf. Rows from the top; both stand on the same line.
    private const int NeedIcons = 10, NeedIconWidth = 9;
    private static readonly string[] Heart =
    [
        ".XX...XX.",
        "XHHX.XXXX",
        "XHXXXXXXX",
        "XXXXXXXXX",
        ".XXXXXXX.",
        "..XXXXX..",
        "...XXX...",
        "....X....",
    ];
    private static readonly string[] Apple =
    [
        ".....LL..",
        "....SLL..",
        ".XXXSXXX.",
        "XXXXXXXXX",
        "XHHXXXXXX",
        "XHXXXXXXX",
        "XXXXXXXXX",
        ".XXXXXXX.",
        "..XX.XX..",
    ];
    private static readonly Vector4 NeedEmpty = new(0.06f, 0.04f, 0.12f, 0.6f);
    private static readonly Dictionary<char, Vector4> HeartColors = new()
    {
        ['X'] = new(1f, 0.36f, 0.66f, 1f), ['H'] = new(1f, 0.78f, 0.9f, 1f),
    };
    private static readonly Dictionary<char, Vector4> AppleColors = new()
    {
        ['X'] = new(0.96f, 0.36f, 0.30f, 1f), ['H'] = new(1f, 0.74f, 0.62f, 1f),
        ['S'] = new(0.42f, 0.27f, 0.24f, 1f), ['L'] = new(0.25f, 0.78f, 0.68f, 1f),
    };

    /// <summary>
    /// One heart or apple, its bottom left at (x, bottom): the columns left of <paramref name="fill"/>
    /// (0..1 of its width) in its colours, the rest a dark outline of it. Runs of one colour along
    /// a row are a single rectangle.
    /// </summary>
    private void DrawNeedIcon(string[] rows, Dictionary<char, Vector4> colors, float x, float bottom, int s, float fill, float alpha)
    {
        float filled = fill * NeedIconWidth;
        float top = bottom - rows.Length * s;
        for (int r = 0; r < rows.Length; r++)
        {
            string row = rows[r];
            for (int c = 0; c < row.Length;)
            {
                if (row[c] == '.') { c++; continue; }
                // (The stalk and the leaf stay while anything of the apple is left.)
                Vector4 Color(int column) => (row[column] is 'S' or 'L' ? fill > 0f : column + 0.5f < filled)
                    ? colors[row[column]] with { W = alpha } : NeedEmpty;
                var color = Color(c);
                int end = c + 1;
                while (end < row.Length && row[end] != '.' && Color(end) == color) end++;
                _hud.Rect(x + c * s, top + r * s, (end - c) * s, s, color);
                c = end;
            }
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

        // Health and hunger: ten little hearts and ten apples at the bottom, in the middle, each
        // worth a tenth and emptying from its right side to a dark outline (a low row pulses).
        {
            int pitch = (NeedIconWidth + 1) * s;
            float between = 8 * s, bottom = height - 8 * s;
            float pulseLow = 0.6f + 0.4f * MathF.Sin((float)_time * 7f);
            for (int i = 0; i < NeedIcons; i++)
            {
                float per = Vitals.Max / NeedIcons;
                DrawNeedIcon(Heart, HeartColors, width / 2f - between / 2 - (NeedIcons - i) * pitch + s, bottom, s,
                    Math.Clamp((_vitals.Health - i * per) / per, 0f, 1f), _vitals.Health < Vitals.Max / 4 ? pulseLow : 1f);
                DrawNeedIcon(Apple, AppleColors, width / 2f + between / 2 + i * pitch, bottom, s,
                    Math.Clamp((_vitals.Hunger - i * per) / per, 0f, 1f), _vitals.Hunger < Vitals.Max / 4 ? pulseLow : 1f);
            }
        }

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
