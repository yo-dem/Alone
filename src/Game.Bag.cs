using System.Numerics;
using Alone.Rendering;
using Alone.World;
using Silk.NET.Input;

namespace Alone;

// What is held and collected on screen (24 October 2026, the user's design; since 25 October the
// column on the left): the belt of five numbered places, the four tools then the hand's, always shown,
// then the lantern's box, and the bag of twenty opened with TAB in the middle of the screen (the world goes
// on, the character standing still; it paused until 25 October 2026, evening); there a cursor of the game's own (the system's is hidden) moves things between the places
// with clicks (25 October 2026, after an afternoon of dragging: "basti cliccare per selezionare
// l'oggetto, e bisogna ricliccare per posizionarlo"): a click on a place takes up what is there, a
// second click puts it down, joins or swaps it (Belongings.Drop; swapped, what was there stays taken up). What is taken up keeps where it was
// taken under the cursor (_grab), as it was in its place: it jumped to the cursor's tip, the user did
// not like it.
public sealed partial class Game
{
    private bool _bagOpen;
    private Vector2 _cursor; // (in the framebuffer's pixels, as the HUD draws)
    private Vector2 _grab; // (where the middle of what is taken up is from the cursor)
    private float _grabSize; // (and the size of the place it came from)
    private const int BagColumns = 5;
    // The tools lie still across their box, the head up to the right (radians in the screen's plane),
    // and the apple a little turned.
    private const float ProfileRoll = -0.785f, ProfileSize = 0.92f, StillApple = 0.6f;
    // A test view (ALONE_BAG=1): once the opening is over the bag opens with the apples put in the
    // hand's place, and the axe taken up and held over the sword by its box's corner.
    private static readonly bool TestBag = Environment.GetEnvironmentVariable("ALONE_BAG") == "1";
    // A test view (ALONE_STORE=1): once the opening is over the first store about (the wardrobe) opens with the bag; =chest the nearest chest's.
    private static readonly string? TestStoreKind = Environment.GetEnvironmentVariable("ALONE_STORE");
    private static bool TestStore => TestStoreKind is "1" or "chest";
    private static bool TestStoreLid => Environment.GetEnvironmentVariable("ALONE_STORE_LID") == "1";
    private bool _testBagSet;

    // A test view (ALONE_APPLE=1): an apple in the hand once the opening is over.
    private static readonly bool TestApple = Environment.GetEnvironmentVariable("ALONE_APPLE") == "1";
    private bool _testAppleSet;

    private void PlaceTestBag()
    {
        if ((TestApple && !_testAppleSet || TestBag && !_testBagSet) && IntroOver && _carried.Things.Find(Item.Apple) is var apples and > Belongings.HandPlace)
        {
            _carried.Things.Click(apples);
            _carried.Things.Drop(Belongings.HandPlace);
        }
        if (TestApple && !_testAppleSet && IntroOver)
        {
            _testAppleSet = true;
            _carried.Hold(Belongings.HandPlace);
        }
        if (TestStoreKind == "chest" && !_testBagSet && IntroOver
            && _scene.Buildings.SelectMany(b => b.Stores.Where(k => k.Lid >= 0).Select(k => (b, k))).MinBy(c => Vector3.Distance(c.k.Middle, _player.Position)) is ({ } owner, { } chest))
        {
            _testBagSet = true;
            Console.WriteLine($"Baule a {chest.Middle.X:0.0} {chest.Middle.Y:0.0} {chest.Middle.Z:0.0}");
            if (TestStoreLid) owner.OpenStore(chest, true); // (ALONE_STORE_LID=1: only its lid up, to see it)
            else OpenStore(owner, chest);
            return;
        }
        if (TestStore && !_testBagSet && IntroOver && _scene.Buildings.FirstOrDefault(b => b.Stores.Count > 0) is { } keeper)
        {
            _testBagSet = true;
            var wardrobe = keeper.Stores[0];
            Console.WriteLine($"Armadio a {wardrobe.Middle.X:0.0} {wardrobe.Middle.Y:0.0} {wardrobe.Middle.Z:0.0}");
            if (TestStoreLid) keeper.OpenStore(wardrobe, true); // (ALONE_STORE_LID=1: only its doors open, to see in)
            else OpenStore(keeper, wardrobe);
            return;
        }
        if (!TestBag || _testBagSet || !IntroOver) return;
        _testBagSet = true;
        OpenBag();
        var things = _carried.Things;
        var fb = _window.FramebufferSize;
        int axe = things.Find(Item.Axe), sword = things.Find(Item.Sword);
        if (axe < 0 || sword < 0) return;
        _cursor = PlaceCorner(axe, fb.X, fb.Y, _hud.Scale) + new Vector2(6f) * _hud.Scale;
        BagPress(MouseButton.Left);
        _cursor = PlaceCorner(sword, fb.X, fb.Y, _hud.Scale) + new Vector2(30f, 12f) * _hud.Scale;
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

    // The store opened beside the bag (the wardrobe upstairs, 28 October 2026): the action key looking at it opens its
    // doors and the bag with its places beside the bag's, on the right (ARMADIO); shutting the bag shuts them.
    private (Building Building, Building.Store Store)? _openStore;
    private const int StoreColumns = 5;

    // (6 November 2026: "prima di vedere la schermata per i trasferimenti voglio vedere l'animazione di apertura del baule o dell'anta, poi
    // appare la schermata"): the action key starts the doors or the lid opening, and the bag comes up once they stand fully open
    // (Building.StoreOpened: 0.4 s for a wardrobe's doors, 0.6 for a chest's lid). Walking off past StoreLeave shuts them again.
    private (Building Building, Building.Store Store)? _storeOpening;
    private const float StoreLeave = 3f;

    private void OpenStore(Building building, Building.Store store)
    {
        if (_bagOpen || _storeOpening is not null || _menu.Open || !IntroOver || _vitals.Dead) return;
        _storeOpening = (building, store);
        building.OpenStore(store, true);
    }

    /// <summary>A store opening: the bag beside it once it stands open, or shut again if the player went off or something else came first.</summary>
    private void UpdateStoreOpening()
    {
        if (_storeOpening is not { } o) return;
        var gap = new Vector2(_player.Position.X - o.Store.Middle.X, _player.Position.Z - o.Store.Middle.Z);
        if (_bagOpen || _vitals.Dead || Dying || InBed || gap.Length() > StoreLeave && !TestStore) // (the test views open one from afar)
        {
            o.Building.OpenStore(o.Store, false);
            _storeOpening = null;
            return;
        }
        if (_menu.Open || !o.Building.StoreOpened(o.Store)) return;
        _storeOpening = null;
        _openStore = o;
        _carried.Things.Attach(o.Store.Slots);
        OpenBag();
    }

    private void CloseBag()
    {
        if (!_bagOpen) return;
        _carried.Things.PutBack();
        if (_openStore is { } open)
        {
            _carried.Things.Attach(null);
            open.Building.OpenStore(open.Store, false);
            _openStore = null;
        }
        _bagOpen = false;
        _dirty = true;
        SetMouseCaptured(_windowFocused);
    }

    // The window's points to the framebuffer's pixels (twice as many on a Retina screen).
    private Vector2 ToPixels(Vector2 position) =>
        position * new Vector2(_window.FramebufferSize.X / (float)Math.Max(1, _window.Size.X), _window.FramebufferSize.Y / (float)Math.Max(1, _window.Size.Y));

    // A click on a place takes up what it holds (the left button) or half of it (the right); with
    // something taken up, a click of the left puts it down there, the right leaves one there; a click
    // out of the bag's panel and the column throws it to the ground in front (Dropped).
    private void BagPress(MouseButton button)
    {
        if (button is not (MouseButton.Left or MouseButton.Right)) return;
        var things = _carried.Things;
        if (!things.Lifted.Empty)
        {
            if (PlaceAt(_cursor) is { } into)
            {
                var before = things.Lifted;
                if (button == MouseButton.Left) things.Drop(into); else things.PutOne(into);
                // (Swapped: what was there is taken up as it lay in its place.)
                if (!things.Lifted.Empty && things.Lifted.Item != before.Item) Grab(into);
            }
            else if (button == MouseButton.Left && !OverBag(_cursor)) ThrowLifted();
            _dirty = true;
            return;
        }
        if (PlaceAt(_cursor) is not { } place) return;
        Grab(place);
        if (button == MouseButton.Left) things.Click(place); else things.LiftHalf(place);
    }

    /// <summary>What is taken up from a place keeps where it lay under the cursor.</summary>
    private void Grab(int place)
    {
        var fb = _window.FramebufferSize;
        int s = _hud.Scale, size = PlaceSize(place, s);
        _grab = PlaceCorner(place, fb.X, fb.Y, s) + new Vector2(size / 2f) - _cursor;
        _grabSize = size;
    }

    // What is taken up thrown out of the bag: it flies from the hands to the ground in front, beyond the
    // reach that gathers things (a tool is not thrown: it goes back).
    private void ThrowLifted()
    {
        var thrown = _carried.Things.Throw();
        var forward = new Vector3(MathF.Cos(_catHeading), 0f, MathF.Sin(_catHeading));
        var feet = _player.Position;
        _dropped.Throw(thrown, feet, CatFeet + Vector3.UnitY * 0.8f + forward * 0.3f, forward, _terrainField);
    }

    // Whether a point is on the bag's panel or the column on the left (let go elsewhere, a thing is thrown).
    private bool OverBag(Vector2 at)
    {
        var fb = _window.FramebufferSize;
        int s = _hud.Scale;
        var (x, y, w, h) = BagPanel(fb.X, fb.Y, s);
        if (at.X >= x && at.X < x + w && at.Y >= y && at.Y < y + h) return true;
        if (StorePanel(fb.X, fb.Y, s) is { } store && at.X >= store.X && at.X < store.X + store.W && at.Y >= store.Y && at.Y < store.Y + store.H) return true;
        var top = PlaceCorner(0, fb.X, fb.Y, s);
        var lantern = LanternCorner(fb.X, fb.Y, s);
        return at.X >= top.X && at.X < top.X + BarSlot(s) && at.Y >= top.Y && at.Y < lantern.Y + LanternBox(s);
    }

    // The bag's panel round its places, with room above for its name.
    private (float X, float Y, float W, float H) BagPanel(int width, int height, int s)
    {
        int size = SlotSize(s);
        var first = PlaceCorner(Belongings.BeltSize, width, height, s);
        var last = PlaceCorner(_carried.Things.OwnCount - 1, width, height, s);
        float pad = 8 * s;
        return (first.X - pad, first.Y - pad - 12 * s, last.X + size - first.X + 2 * pad, last.Y + size - first.Y + 2 * pad + 12 * s);
    }

    // The open store's panel round its places, right of the bag's (none without a store).
    private (float X, float Y, float W, float H)? StorePanel(int width, int height, int s)
    {
        var things = _carried.Things;
        if (things.Count == things.OwnCount) return null;
        int size = SlotSize(s);
        var first = PlaceCorner(things.OwnCount, width, height, s);
        var last = PlaceCorner(things.Count - 1, width, height, s);
        float pad = 8 * s;
        return (first.X - pad, first.Y - pad - 12 * s, last.X + size - first.X + 2 * pad, last.Y + size - first.Y + 2 * pad + 12 * s);
    }

    // The bag's places, and the belt's: since 25 October 2026 ("cambiamo paradigma", after an afternoon
    // of a bar of eight at the bottom) a column on the left, in the middle of the screen's height: the
    // four tools' places, a parting, the hand's place, a parting, the lantern's box (F), all alike (BarSlot).
    private int SlotSize(int s) => (int)(30 * s); // (26 until "ingrandiamo tutto", 25 October 2026, as BarSlot 31)
    private int SlotGap(int s) => (int)MathF.Max(1, 4 * s);
    private int BarSlot(int s) => (int)(36 * s);
    private int BarGap(int s) => (int)MathF.Max(1, 3 * s);
    private int LanternBox(int s) => BarSlot(s);
    private float BarParting(int s) => 10 * s;
    // (Its middle under the minimap's since 7 November 2026, "allineata al centro con gli slot dei tools": 10 font pixels from the left, 6 until then.)
    private float ColumnLeft(int s) => MinimapCorner * s + MinimapTexels * s / 2f - BarSlot(s) / 2f;

    private const int ColumnBelowMap = 24;
    private float ColumnTop(int height, int s)
    {
        int belt = Belongings.BeltSize;
        float column = belt * BarSlot(s) + (belt - 2) * BarGap(s) + BarParting(s) + BarParting(s) + LanternBox(s);
        // (Lower than the middle, ColumnBelowMap under the minimap, to keep the two apart: 7 November 2026, "metti gli slot dei tool più in basso per
        // isolare meglio la minimappa"; in the middle until then. Never past the screen's foot, nor above the middle.)
        return MathF.Max((height - column) / 2f, MathF.Min((MinimapCorner + MinimapTexels + ColumnBelowMap) * s, height - column - 6 * s));
    }

    private Vector2 LanternCorner(int width, int height, int s)
    {
        var last = PlaceCorner(Belongings.BeltSize - 1, width, height, s);
        return new(ColumnLeft(s), last.Y + BarSlot(s) + BarParting(s));
    }

    // Where a place is on the screen (top left corner): the belt's in the column, the bag's in a grid in the middle.
    private int PlaceSize(int place, int s) => place < Belongings.BeltSize ? BarSlot(s) : SlotSize(s);

    private Vector2 PlaceCorner(int place, int width, int height, int s)
    {
        int size = SlotSize(s), gap = SlotGap(s);
        if (place < Belongings.BeltSize)
            return new(ColumnLeft(s), ColumnTop(height, s) + place * (BarSlot(s) + BarGap(s)) + (place >= Belongings.HandPlace ? BarParting(s) - BarGap(s) : 0f));
        int i = place - Belongings.BeltSize, rows = Belongings.BagSize / BagColumns;
        float gridW = BagColumns * size + (BagColumns - 1) * gap, gridH = rows * size + (rows - 1) * gap;
        float x0 = (width - gridW) / 2f, y0 = (height - gridH) / 2f - 10 * s;
        if (i >= Belongings.BagSize)
        {
            // (An open store's places: a grid of their own right of the bag's panel. Above it, it went off the screen.)
            int k = i - Belongings.BagSize;
            return new(x0 + gridW + 34 * s + k % StoreColumns * (size + gap), y0 + k / StoreColumns * (size + gap));
        }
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

    // A thing's model in its place, on the belt and in the bag, and taken up: still and in full profile,
    // the long tools across the box (25 October 2026: "quando conservo un oggetto deve essere
    // perfettamente di profilo per vedersi interamente e riconoscersi al volo", then "blocca allo stesso
    // modo anche quelli sulla barra"; turning, the sword showed edge on at times, and the bow's model,
    // lying flat with its length toward the eye, a thin line).
    private void DrawItem(Item item, float x, float y, float size)
    {
        if (item == Item.Apple) _icons.Draw(Resource.Fruit, 1, x, y, size * 0.62f, StillApple);
        else if (item == Item.Wood) _icons.Draw(Resource.Wood, 1, x, y, size * 0.62f, StillApple);
        // (A little under the box: the pickaxe's wide head, across it, stood out of it at 1.05.)
        else if (item == Item.Torch) _icons.DrawProfile(_torchModel, x, y, size * ProfileSize, ProfileRoll);
        else if (item == Item.Bow) _icons.DrawProfile(_bowModel, x, y, size * ProfileSize, ProfileRoll, Matrix4x4.CreateRotationX(-MathF.PI / 2f));
        else if (Carried.ToolOf(item) is { } tool && ToolModel(tool) is { } model) _icons.DrawProfile(model, x, y, size * ProfileSize, ProfileRoll);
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
            var (x, y, w, h) = BagPanel(width, height, s);
            _hud.Rect(x, y, w, h, new Vector4(0.1f, 0.05f, 0.16f, 0.85f));
            _hud.Frame(x, y, w, h, s, new Vector4(1f, 0.55f, 0.85f, 0.6f));
            if (StorePanel(width, height, s) is { } store)
            {
                _hud.Rect(store.X, store.Y, store.W, store.H, new Vector4(0.12f, 0.07f, 0.05f, 0.85f));
                _hud.Frame(store.X, store.Y, store.W, store.H, s, new Vector4(1f, 0.75f, 0.5f, 0.6f));
            }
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

    private void DrawPlaceItems(int width, int height, int s)
    {
        int shown = _bagOpen ? _carried.Things.Count : Belongings.BeltSize;
        for (int p = 0; p < shown; p++)
        {
            var slot = _carried.Things[p];
            if (slot.Empty) continue;
            var c = PlaceCorner(p, width, height, s);
            int size = PlaceSize(p, s);
            DrawItem(slot.Item, c.X + size / 2f, c.Y + size / 2f, size);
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
        _hud.Text("BORSA", first.X, first.Y - 13 * s, s, white);
        if (_carried.Things.Count > _carried.Things.OwnCount)
        {
            var store = PlaceCorner(_carried.Things.OwnCount, width, height, s);
            _hud.Text(_openStore?.Store.Lid >= 0 ? "BAULE" : "ARMADIO", store.X, store.Y - 13 * s, s, white);
        }
    }

    // What the cursor has taken up, then the cursor over everything.
    private void DrawLifted(int width, int height, int s)
    {
        if (!_bagOpen || _carried.Things.Lifted.Empty) return;
        _icons.Begin(width, height);
        var at = _cursor + _grab;
        DrawItem(_carried.Things.Lifted.Item, at.X, at.Y, _grabSize);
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
