using System.Numerics;
using Alone.Rendering;
using Alone.World;
using Silk.NET.Input;

namespace Alone;

// What is held and collected on screen (24 October 2026, the user's design; the tools among the
// things since 25 October): the belt of eight numbered places at the bottom, always shown, then the
// lantern's box, and the bag of twenty opened with TAB in the middle of the screen, the game
// paused; there a cursor of the game's own (the system's is hidden) drags things between the places
// with the left button (25 October 2026, "deve essere un drag and drop": pressed on a place it takes
// up what is there, let go on another it puts it down, joins or swaps it; Belongings.Drop). What is
// dragged keeps where it was taken under the cursor (_grab), as it was in its place: it jumped to
// the cursor's tip, the user did not like it.
public sealed partial class Game
{
    private bool _bagOpen;
    private Vector2 _cursor; // (in the framebuffer's pixels, as the HUD draws)
    private Vector2 _grab; // (where the middle of what is dragged is from the cursor)
    private float _grabSize; // (and the size of the place it came from)
    private const int BagColumns = 5;
    private const float BowRock = 0.6f; // (radians either way: the bow's icon rocks, never edge on)
    // In the bag the tools lie still across their box, the head up to the right (radians in the
    // screen's plane), and the apple a little turned.
    private const float ProfileRoll = -0.785f, ProfileSize = 0.92f, StillApple = 0.6f;
    // A test view (ALONE_BAG=1): once the opening is over the bag opens with the sword, the bow and the
    // pickaxe put in it, and the axe dragged over it by its box's corner.
    private static readonly bool TestBag = Environment.GetEnvironmentVariable("ALONE_BAG") == "1";
    private bool _testBagSet;

    private void PlaceTestBag()
    {
        if (!TestBag || _testBagSet || !IntroOver) return;
        _testBagSet = true;
        OpenBag();
        var things = _carried.Things;
        int into = Belongings.BeltSize;
        foreach (var tool in new[] { Item.Sword, Item.Bow, Item.Pickaxe })
            if (things.Find(tool) is var at and >= 0) { things.Click(at); things.Drop(into++); }
        var fb = _window.FramebufferSize;
        int axe = things.Find(Item.Axe);
        if (axe < 0) return;
        _cursor = PlaceCorner(axe, fb.X, fb.Y, _hud.Scale) + new Vector2(6f) * _hud.Scale;
        BagPress(MouseButton.Left);
        _cursor = PlaceCorner(Belongings.BeltSize + 7, fb.X, fb.Y, _hud.Scale) + new Vector2(12f, 12f) * _hud.Scale;
    }

    // The cursor, a pixel arrow: '#' its outline, 'o' its body (in HUD pixels, Scale each).
    private static readonly string[] CursorShape =
    [
        "#",
        "##",
        "#o#",
        "#oo#",
        "#ooo#",
        "#oooo#",
        "#ooooo#",
        "#oooooo#",
        "#oooo####",
        "#o##o#",
        "##  #o#",
        "    #o#",
        "     ##",
    ];

    private void OpenBag()
    {
        if (_bagOpen || _menu.Open || !IntroOver || _vitals.Dead) return;
        _bagOpen = true;
        SetMouseCaptured(false);
        // (The cursor starts in the middle of the screen.)
        var fb = _window.FramebufferSize;
        _cursor = new Vector2(fb.X / 2f, fb.Y / 2f);
        foreach (var mouse in _input.Mice) mouse.Position = new Vector2(_window.Size.X / 2f, _window.Size.Y / 2f);
    }

    private void CloseBag()
    {
        if (!_bagOpen) return;
        _carried.Things.PutBack();
        _bagOpen = false;
        _dirty = true;
        SetMouseCaptured(_windowFocused);
    }

    // The window's points to the framebuffer's pixels (twice as many on a Retina screen).
    private Vector2 ToPixels(Vector2 position) =>
        position * new Vector2(_window.FramebufferSize.X / (float)Math.Max(1, _window.Size.X), _window.FramebufferSize.Y / (float)Math.Max(1, _window.Size.Y));

    private void BagPress(MouseButton button)
    {
        if (button != MouseButton.Left || !_carried.Things.Lifted.Empty || PlaceAt(_cursor) is not { } place) return;
        var fb = _window.FramebufferSize;
        int s = _hud.Scale, size = PlaceSize(place, s);
        _grab = PlaceCorner(place, fb.X, fb.Y, s) + new Vector2(size / 2f) - _cursor;
        _grabSize = size;
        _carried.Things.Click(place);
    }

    private void BagRelease(MouseButton button)
    {
        if (button != MouseButton.Left || _carried.Things.Lifted.Empty) return;
        _carried.Things.Drop(PlaceAt(_cursor));
        _dirty = true;
    }

    // The bag's places, and the bar's at the bottom (smaller, low: 24 October 2026, "rendi i quadrati
    // un po' più piccoli, mettili leggermente più in basso"; then larger: "si vedono male"): since 25
    // October 2026 the belt's eight places all alike (BarSlot), numbered, then after a parting the
    // lantern's box, the whole bar in the middle on the bottom line.
    private int SlotSize(int s) => (int)(30 * s); // (26 until "ingrandiamo tutto", 25 October 2026, as BarSlot 31)
    private int SlotGap(int s) => (int)MathF.Max(1, 4 * s);
    private int BarSlot(int s) => (int)(36 * s);
    private int BarGap(int s) => (int)MathF.Max(1, 3 * s);
    private int LanternBox(int s) => BarSlot(s);
    private float BarParting(int s) => 10 * s;
    private float BarBottom(int height, int s) => height - 4 * s;

    private float BarLeft(int width, int s)
    {
        int belt = Belongings.BeltSize;
        float bar = belt * BarSlot(s) + (belt - 1) * BarGap(s) + BarParting(s) + LanternBox(s);
        return (width - bar) / 2f;
    }

    private Vector2 LanternCorner(int width, int height, int s)
    {
        var last = PlaceCorner(Belongings.BeltSize - 1, width, height, s);
        return new(last.X + BarSlot(s) + BarParting(s), BarBottom(height, s) - LanternBox(s));
    }

    // Where a place is on the screen (top left corner): the belt's in the bar, the bag's in a grid in the middle.
    private int PlaceSize(int place, int s) => place < Belongings.BeltSize ? BarSlot(s) : SlotSize(s);

    private Vector2 PlaceCorner(int place, int width, int height, int s)
    {
        int size = SlotSize(s), gap = SlotGap(s);
        if (place < Belongings.BeltSize)
            return new(BarLeft(width, s) + place * (BarSlot(s) + BarGap(s)), BarBottom(height, s) - BarSlot(s));
        int i = place - Belongings.BeltSize, rows = Belongings.BagSize / BagColumns;
        float gridW = BagColumns * size + (BagColumns - 1) * gap, gridH = rows * size + (rows - 1) * gap;
        float x0 = (width - gridW) / 2f, y0 = (height - gridH) / 2f - 10 * s;
        return new(x0 + i % BagColumns * (size + gap), y0 + i / BagColumns * (size + gap));
    }

    private int? PlaceAt(Vector2 at)
    {
        var fb = _window.FramebufferSize;
        int s = _hud.Scale;
        for (int p = 0; p < _carried.Things.Count; p++)
        {
            var c = PlaceCorner(p, fb.X, fb.Y, s);
            int size = PlaceSize(p, s);
            if (at.X >= c.X && at.X < c.X + size && at.Y >= c.Y && at.Y < c.Y + size) return p;
        }
        return null;
    }

    // A thing's model turning in its place on the belt; in the bag, and dragged, still and in full
    // profile, the long tools across the box (25 October 2026: "quando conservo un oggetto deve essere
    // perfettamente di profilo per vedersi interamente e riconoscersi al volo"; turning, the sword
    // showed edge on at times).
    private void DrawItem(Item item, float x, float y, float size, float spin, bool still = false)
    {
        // (Larger in their boxes since 25 October 2026, "se alcune icone non sono assolutamente ben visibili
        // ingrandiamo tutto": the apple 0.5 of its box and the tools 0.85 until then; the thin bow read badly.)
        if (item == Item.Apple) { _icons.Draw(Resource.Fruit, 1, x, y, size * 0.62f, still ? StillApple : spin); return; }
        // (The bow's model lies flat, its length toward the eye: stood up to face the screen, and rocking
        // a little instead of turning round, as turned it showed edge on, a thin line, half the time.)
        var bowUp = Matrix4x4.CreateRotationX(-MathF.PI / 2f);
        if (still)
        {
            // (A little under the box: the pickaxe's wide head, across it, stood out of it at 1.05.)
            if (item == Item.Bow) _icons.DrawProfile(_bowModel, x, y, size * ProfileSize, ProfileRoll, bowUp);
            else if (Carried.ToolOf(item) is { } t && ToolModel(t) is { } m) _icons.DrawProfile(m, x, y, size * ProfileSize, ProfileRoll);
            return;
        }
        if (item == Item.Bow) _icons.Draw(_bowModel, x, y, size * 1.05f, 0f, BowRock * MathF.Sin(spin), bowUp);
        else if (Carried.ToolOf(item) is { } tool && ToolModel(tool) is { } model) _icons.Draw(model, x, y, size, 0.6f, spin);
    }

    // How many a place shows at its bottom right: a heap's count; the bow, its arrows (red when none is left); a tool alone, nothing.
    private void DrawCount(Slot slot, float x, float y, float size, int s, Vector4 white, Vector4 red)
    {
        if (slot.Empty) return;
        int n = slot.Item == Item.Bow ? _arrows.Quiver : slot.Count;
        if (slot.Item != Item.Bow && Belongings.StackOf(slot.Item) == 1) return;
        string text = $"{n}";
        _hud.Text(text, x + size - 2 * s - Hud.TextWidth(text, s), y + size - 9 * s, s, slot.Item == Item.Bow && n == 0 ? red : white);
    }

    // The boxes of the places shown (the belt; the bag too when open), with the bag's veil and panel under them.
    private void DrawPlaceBoxes(int width, int height, int s, Vector4 pink)
    {
        int size = SlotSize(s);
        int shown = _bagOpen ? _carried.Things.Count : Belongings.BeltSize;
        if (_bagOpen)
        {
            _hud.Rect(0, 0, width, height, new Vector4(0.02f, 0.01f, 0.05f, 0.5f));
            var first = PlaceCorner(Belongings.BeltSize, width, height, s);
            var last = PlaceCorner(_carried.Things.Count - 1, width, height, s);
            float pad = 8 * s;
            _hud.Rect(first.X - pad, first.Y - pad - 12 * s, last.X + size - first.X + 2 * pad, last.Y + size - first.Y + 2 * pad + 12 * s, new Vector4(0.1f, 0.05f, 0.16f, 0.85f));
            _hud.Frame(first.X - pad, first.Y - pad - 12 * s, last.X + size - first.X + 2 * pad, last.Y + size - first.Y + 2 * pad + 12 * s, s, new Vector4(1f, 0.55f, 0.85f, 0.6f));
        }
        for (int p = 0; p < shown; p++)
        {
            var c = PlaceCorner(p, width, height, s);
            size = PlaceSize(p, s);
            bool chosen = p == _carried.HeldIndex;
            bool under = _bagOpen && PlaceAt(_cursor) == p;
            _hud.Rect(c.X, c.Y, size, size, chosen ? new Vector4(0.3f, 0.1f, 0.3f, 0.65f) : under ? new Vector4(0.2f, 0.12f, 0.3f, 0.7f) : new Vector4(0.08f, 0.05f, 0.14f, 0.55f));
            _hud.Frame(c.X, c.Y, size, size, Math.Max(1, chosen ? s : s / 2), chosen ? pink : new Vector4(1f, 1f, 1f, under ? 0.6f : 0.25f));
        }
    }

    private void DrawPlaceItems(int width, int height, int s, float spinFrom)
    {
        int shown = _bagOpen ? _carried.Things.Count : Belongings.BeltSize;
        for (int p = 0; p < shown; p++)
        {
            var slot = _carried.Things[p];
            if (slot.Empty) continue;
            var c = PlaceCorner(p, width, height, s);
            int size = PlaceSize(p, s);
            DrawItem(slot.Item, c.X + size / 2f, c.Y + size / 2f, size, (float)_time * IconSpin + (spinFrom + p) * 0.9f, still: p >= Belongings.BeltSize);
        }
    }

    private void DrawPlaceCounts(int width, int height, int s, Vector4 white, Vector4 soft, Vector4 red)
    {
        int shown = _bagOpen ? _carried.Things.Count : Belongings.BeltSize;
        for (int p = 0; p < shown; p++)
        {
            var c = PlaceCorner(p, width, height, s);
            int size = PlaceSize(p, s);
            // (The belt's places numbered, all of them: the number keys take them.)
            if (p < Belongings.BeltSize) _hud.Text($"{p + 1}", c.X + 2 * s, c.Y + 2 * s, s, soft);
            DrawCount(_carried.Things[p], c.X, c.Y, size, s, white, red);
        }
        if (!_bagOpen) return;
        var first = PlaceCorner(Belongings.BeltSize, width, height, s);
        _hud.Text("SACCA", first.X, first.Y - 13 * s, s, white);
    }

    // What the cursor has taken up, then the cursor over everything.
    private void DrawLifted(int width, int height, int s)
    {
        if (!_bagOpen || _carried.Things.Lifted.Empty) return;
        _icons.Begin(width, height);
        var at = _cursor + _grab;
        DrawItem(_carried.Things.Lifted.Item, at.X, at.Y, _grabSize, 0f, still: true);
        _icons.End();
    }

    private void DrawCursor(int s, Vector4 white, Vector4 red)
    {
        if (!_bagOpen) return;
        var at = _cursor + _grab - new Vector2(_grabSize / 2f);
        DrawCount(_carried.Things.Lifted, at.X, at.Y, _grabSize, s, white, red);
        var outline = new Vector4(0.12f, 0.04f, 0.18f, 1f);
        var body = new Vector4(1f, 0.85f, 0.95f, 1f);
        for (int row = 0; row < CursorShape.Length; row++)
            for (int col = 0; col < CursorShape[row].Length; col++)
            {
                char c = CursorShape[row][col];
                if (c == ' ') continue;
                _hud.Rect(_cursor.X + col * s, _cursor.Y + row * s, s, s, c == '#' ? outline : body);
            }
    }
}
