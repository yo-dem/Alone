using System.Numerics;
using Alone.Rendering;
using Alone.World;
using Silk.NET.Input;

namespace Alone;

// What is collected on screen (24 October 2026, the user's design): the belt of four places at the
// bottom, always shown, and the bag of twenty opened with TAB in the middle of the screen, the game
// paused; there a cursor of the game's own (the system's is hidden) drags things between the places
// with the left button (25 October 2026, "deve essere un drag and drop": pressed on a place it takes
// up what is there, let go on another it puts it down, joins or swaps it; Belongings.Drop).
public sealed partial class Game
{
    private bool _bagOpen;
    private Vector2 _cursor; // (in the framebuffer's pixels, as the HUD draws)
    private const int BagColumns = 5;
    // A test view (ALONE_BAG=1): once the opening is over the bag opens, the apples taken up and the
    // cursor over a place of the bag.
    private static readonly bool TestBag = Environment.GetEnvironmentVariable("ALONE_BAG") == "1";
    private bool _testBagSet;

    private void PlaceTestBag()
    {
        if (!TestBag || _testBagSet || !IntroOver) return;
        _testBagSet = true;
        OpenBag();
        _carried.Things.Click(1);
        var fb = _window.FramebufferSize;
        _cursor = PlaceCorner(Belongings.BeltSize + 6, fb.X, fb.Y, _hud.Scale) + new Vector2(12f, 12f) * _hud.Scale;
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
        _carried.Things.Click(place);
    }

    private void BagRelease(MouseButton button)
    {
        if (button != MouseButton.Left || _carried.Things.Lifted.Empty) return;
        _carried.Things.Drop(PlaceAt(_cursor));
        _dirty = true;
    }

    // The bag's places, and the bar's at the bottom (smaller, low: 24 October 2026, "rendi i quadrati
    // un po' più piccoli, mettili leggermente più in basso"): the tools, a parting, the belt, a parting,
    // the lantern's box, the whole bar in the middle; then a little larger, the lantern as large as the
    // others (24 October 2026, "elementi troppo piccoli e si vedono male"); then larger still, the tools
    // apart from what is held, on the left and larger (ToolSlot) than the belt's places and the lantern's
    // (BarSlot), a wide parting between (ToolParting), all of them standing on the same line.
    private int SlotSize(int s) => (int)(26 * s);
    private int SlotGap(int s) => (int)MathF.Max(1, 4 * s);
    private int ToolSlot(int s) => (int)(36 * s);
    private int BarSlot(int s) => (int)(29 * s);
    private int BarGap(int s) => (int)MathF.Max(1, 3 * s);
    private int LanternBox(int s) => BarSlot(s);
    private float ToolParting(int s) => 24 * s;
    private float BarParting(int s) => 7 * s;
    private float BarBottom(int height, int s) => height - 4 * s;

    private float BarLeft(int width, int s)
    {
        int tools = _carried.Tools.Count, belt = Belongings.BeltSize;
        float bar = tools * ToolSlot(s) + belt * BarSlot(s) + (tools + belt - 2) * BarGap(s) + ToolParting(s) + BarParting(s) + LanternBox(s);
        return (width - bar) / 2f;
    }

    private Vector2 ToolCorner(int tool, int width, int height, int s) =>
        new(BarLeft(width, s) + tool * (ToolSlot(s) + BarGap(s)), BarBottom(height, s) - ToolSlot(s));

    private Vector2 LanternCorner(int width, int height, int s)
    {
        var last = PlaceCorner(Belongings.BeltSize - 1, width, height, s);
        return new(last.X + BarSlot(s) + BarParting(s), BarBottom(height, s) - LanternBox(s));
    }

    // Where a place of what is collected is on the screen (top left corner): the belt in the bar
    // after the tools, the bag's in a grid in the middle.
    private int PlaceSize(int place, int s) => place < Belongings.BeltSize ? BarSlot(s) : SlotSize(s);

    private Vector2 PlaceCorner(int place, int width, int height, int s)
    {
        int size = SlotSize(s), gap = SlotGap(s);
        if (place < Belongings.BeltSize)
        {
            var tool = ToolCorner(_carried.Tools.Count - 1, width, height, s);
            return new(tool.X + ToolSlot(s) + ToolParting(s) + place * (BarSlot(s) + BarGap(s)), BarBottom(height, s) - BarSlot(s));
        }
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

    // A thing's model turning in its place.
    private void DrawItem(Item item, float x, float y, float size, float spin)
    {
        if (item == Item.Apple) _icons.Draw(Resource.Fruit, 1, x, y, size * 0.5f, spin);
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
            bool chosen = p == _carried.BeltHeld;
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
            DrawItem(slot.Item, c.X + size / 2f, c.Y + size / 2f, size, (float)_time * IconSpin + (spinFrom + p) * 0.9f);
        }
    }

    private void DrawPlaceCounts(int width, int height, int s, Vector4 white)
    {
        int shown = _bagOpen ? _carried.Things.Count : Belongings.BeltSize;
        for (int p = 0; p < shown; p++)
        {
            var slot = _carried.Things[p];
            if (slot.Empty) continue;
            var c = PlaceCorner(p, width, height, s);
            int size = PlaceSize(p, s);
            string text = $"{slot.Count}";
            _hud.Text(text, c.X + size - 2 * s - Hud.TextWidth(text, s), c.Y + size - 9 * s, s, white);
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
        DrawItem(_carried.Things.Lifted.Item, _cursor.X + 10 * s, _cursor.Y + 12 * s, SlotSize(s), (float)_time * IconSpin);
        _icons.End();
    }

    private void DrawCursor(int s, Vector4 white)
    {
        if (!_bagOpen) return;
        var lifted = _carried.Things.Lifted;
        if (!lifted.Empty)
        {
            string text = $"{lifted.Count}";
            _hud.Text(text, _cursor.X + 18 * s, _cursor.Y + 18 * s, s, white);
        }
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
