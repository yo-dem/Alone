using System.Numerics;
using Alone.Rendering;
using Alone.World;
using Silk.NET.Input;

namespace Alone;

/// <summary>What the game must do after a key in the menu (the menu itself touches nothing of the game).</summary>
public enum MenuAction { None, Close, Quit, ToggleVSync, ToggleFullscreen, ToggleSaveWorld, NewGame, LoadMap }

/// <summary>
/// The menu (Esc): the game's state (what the window title shows) over pages of entries, chosen
/// with the arrows or Tab and Enter; Esc goes back a page, and from the first closes the menu.
/// It only keeps its own state: what a choice does is told to the game as a <see cref="MenuAction"/>.
/// </summary>
public sealed class Menu
{
    public enum Page { Main, NewGame, Graphics, Settings, Maps }

    private static readonly string[] MainEntries = ["Nuova partita", "Carica partita", "Carica mappa", "Grafica", "Settings", "Esci dal gioco"];
    private const int NewGameEntry = 0, LoadEntry = 1, MapsEntry = 2, GraphicsEntry = 3, SettingsEntry = 4, QuitEntry = 5;
    private static readonly string[] GraphicsEntries = ["Sincronizzazione verticale", "Schermo intero"];
    private static readonly string[] SettingsEntries = ["Salvataggio del mondo"];
    private const int SeedDigits = 9; // (any nine digits fit an int)

    public bool Open { get; private set; }
    /// <summary>Off after the window lost focus, until a click in it: the keys are not the menu's meanwhile.</summary>
    public bool InputActive { get; set; } = true;
    public Page Current { get; private set; }
    /// <summary>The entry chosen on the page (on Nuova partita: 0 the seed, 1 Vai).</summary>
    public int Index { get; private set; }
    public string SeedText { get; private set; } = "";
    /// <summary>The seed typed (an empty or unreadable one is the standard seed).</summary>
    public int Seed => int.TryParse(SeedText, out int seed) ? seed : SaveData.DefaultSeed;

    /// <summary>The maps that can be loaded (Carica mappa: made with the map editor, in Alone/maps), by name; the game gives them.</summary>
    public IReadOnlyList<string> Maps { get; set; } = [];
    /// <summary>The map chosen on Carica mappa (an index into <see cref="Maps"/>).</summary>
    public int MapIndex => Index;

    public Menu(bool open = false) => Open = open;

    public void Show()
    {
        Open = true;
        InputActive = true;
        Current = Page.Main;
        Index = 0;
    }

    public void Close() => Open = false;

    private int EntryCount => Current switch
    {
        Page.Main => MainEntries.Length,
        Page.Graphics => GraphicsEntries.Length,
        Page.Settings => SettingsEntries.Length,
        Page.Maps => Math.Max(1, Maps.Count),
        _ => 2, // the seed and Vai
    };

    /// <summary>A key while the menu is open: arrows and Tab choose, Enter acts, Esc goes back a page.</summary>
    public MenuAction Press(Key key, bool shift)
    {
        int count = EntryCount;
        switch (key)
        {
            case Key.Escape when Current == Page.Main:
                Open = false;
                return MenuAction.Close;
            case Key.Escape:
                // Back to the first page, on the entry that led here.
                Index = Current switch { Page.NewGame => NewGameEntry, Page.Graphics => GraphicsEntry, Page.Maps => MapsEntry, _ => SettingsEntry };
                Current = Page.Main;
                break;
            case Key.Up:
            case Key.Tab when shift:
                Index = (Index + count - 1) % count;
                break;
            case Key.Down:
            case Key.Tab:
                Index = (Index + 1) % count;
                break;
            case Key.Backspace when Current == Page.NewGame && Index == 0 && SeedText.Length > 0:
                SeedText = SeedText[..^1];
                break;
            case Key.Enter:
            case Key.KeypadEnter:
                return Enter();
        }
        return MenuAction.None;
    }

    private MenuAction Enter()
    {
        switch (Current)
        {
            case Page.Main:
                switch (Index)
                {
                    case NewGameEntry:
                        // The seed starts as the standard one, ready to be changed.
                        SeedText = SaveData.DefaultSeed.ToString();
                        (Current, Index) = (Page.NewGame, 0);
                        break;
                    case LoadEntry:
                        break; // (not yet)
                    case MapsEntry:
                        (Current, Index) = (Page.Maps, 0);
                        break;
                    case GraphicsEntry:
                        (Current, Index) = (Page.Graphics, 0);
                        break;
                    case SettingsEntry:
                        (Current, Index) = (Page.Settings, 0);
                        break;
                    case QuitEntry:
                        return MenuAction.Quit;
                }
                return MenuAction.None;
            case Page.Graphics:
                return Index == 0 ? MenuAction.ToggleVSync : MenuAction.ToggleFullscreen;
            case Page.Settings:
                return MenuAction.ToggleSaveWorld;
            case Page.Maps:
                if (Maps.Count == 0) return MenuAction.None;
                Open = false;
                return MenuAction.LoadMap;
            default:
                // Enter on the seed or on Vai starts the game.
                Open = false;
                return MenuAction.NewGame;
        }
    }

    /// <summary>The seed being typed (Nuova partita): digits, and a minus in front.</summary>
    public void Char(char c)
    {
        if (!InputActive || !Open || Current != Page.NewGame || Index != 0) return;
        int digits = SeedText.Count(char.IsAsciiDigit);
        if (char.IsAsciiDigit(c) && digits < SeedDigits) SeedText += c;
        else if (c == '-' && SeedText.Length == 0) SeedText = "-";
    }

    /// <summary>
    /// The menu, at the top in the middle of the screen: the game's state (the position first, the
    /// time of day on the right), and under it the entries of the page open.
    /// </summary>
    public void Draw(Hud hud, int screenWidth, string[] info, string clock, double time, bool vsync, bool fullscreen, bool saveWorld)
    {
        int s = hud.Scale;
        var white = new Vector4(1f, 0.97f, 1f, 0.95f);
        var soft = new Vector4(0.9f, 0.86f, 1f, 0.75f);
        var pink = new Vector4(1f, 0.45f, 0.85f, 1f);
        var on = new Vector4(0.55f, 1f, 0.8f, 1f);
        var off = new Vector4(1f, 0.55f, 0.6f, 1f);
        float line = 10 * s, row = 13 * s, pad = 8 * s;
        float width = 210 * s;
        // As tall as the longest page, so it keeps its size from page to page.
        float height = (1 + info.Length) * line + 9 * s + (1 + MainEntries.Length) * row;
        float x = MathF.Round((screenWidth - width) / 2f), y = 8 * s + pad, right = x + width;
        hud.Rect(x - pad, y - pad, width + 2 * pad, height + 2 * pad, new Vector4(0.05f, 0.03f, 0.1f, 0.7f));

        hud.Text("Info", x, y, s, white);
        hud.Text(clock, right - Hud.TextWidth(clock, s), y, s, white);
        for (int i = 0; i < info.Length; i++)
            hud.Text(info[i], x, y + (i + 1) * line, s, soft);
        y += (1 + info.Length) * line + 2 * s;
        hud.Rect(x, y, width, Math.Max(1, s / 2), new Vector4(1f, 1f, 1f, 0.2f));
        y += 7 * s;

        // A chosen entry stands on a pink band.
        void Entry(string text, int index, float ey, string? state = null, bool enabled = false)
        {
            bool chosen = index == Index;
            if (chosen) hud.Rect(x - 3 * s, ey - 3 * s, width + 6 * s, row - s, new Vector4(0.45f, 0.12f, 0.4f, 0.55f));
            hud.Text(text, x, ey, s, chosen ? white : soft);
            if (state is not null) hud.Text(state, right - Hud.TextWidth(state, s), ey, s, enabled ? on : off);
        }
        void Toggles(string title, string[] entries, Func<int, bool> state)
        {
            hud.Text(title, x, y, s, pink);
            for (int i = 0; i < entries.Length; i++)
            {
                bool enabled = state(i);
                Entry(entries[i], i, y + (i + 1) * row, enabled ? "SI" : "NO", enabled);
            }
        }

        switch (Current)
        {
            case Page.Main:
                for (int i = 0; i < MainEntries.Length; i++) Entry(MainEntries[i], i, y + i * row);
                break;
            case Page.Graphics:
                Toggles("Grafica", GraphicsEntries, i => i == 0 ? vsync : fullscreen);
                break;
            case Page.Settings:
                hud.Text("Settings", x, y, s, pink);
                Entry(SettingsEntries[0], 0, y + row, saveWorld ? "SI" : "NO", saveWorld);
                break;
            case Page.Maps:
            {
                hud.Text("Carica mappa", x, y, s, pink);
                if (Maps.Count == 0) { hud.Text("Nessuna mappa in Alone/maps", x, y + row, s, soft); break; }
                // As many as the page holds, scrolling with the one chosen.
                int shown = MainEntries.Length - 1, first = Math.Clamp(Index - shown / 2, 0, Math.Max(0, Maps.Count - shown));
                for (int i = first; i < Math.Min(Maps.Count, first + shown); i++) Entry(Maps[i], i, y + (i - first + 1) * row);
                break;
            }
            case Page.NewGame:
            {
                hud.Text("Nuova partita", x, y, s, pink);
                // The seed, in a box (a blinking caret while it is being typed), and the Vai button.
                float ey = y + row, labelWidth = Hud.TextWidth("Seed", s) + 8 * s;
                hud.Text("Seed", x, ey, s, soft);
                float boxX = x + labelWidth, boxW = width - labelWidth, boxH = 11 * s;
                bool typing = Index == 0;
                hud.Rect(boxX, ey - 2 * s, boxW, boxH, new Vector4(0f, 0f, 0f, 0.45f));
                hud.Frame(boxX, ey - 2 * s, boxW, boxH, Math.Max(1, s / 2), typing ? pink : new Vector4(1f, 1f, 1f, 0.3f));
                float textEnd = boxX + 3 * s + hud.Text(SeedText, boxX + 3 * s, ey, s, white);
                if (typing && time % 1.0 < 0.55) hud.Rect(textEnd + s, ey, s, 7 * s, white);
                float goY = ey + row + 2 * s, goW = Hud.TextWidth("Vai", s) + 12 * s;
                bool go = Index == 1;
                hud.Rect(boxX, goY - 2 * s, goW, boxH, go ? new Vector4(0.45f, 0.12f, 0.4f, 0.8f) : new Vector4(0f, 0f, 0f, 0.45f));
                hud.Frame(boxX, goY - 2 * s, goW, boxH, Math.Max(1, s / 2), go ? pink : new Vector4(1f, 1f, 1f, 0.3f));
                hud.Text("Vai", boxX + 6 * s, goY, s, go ? white : soft);
                break;
            }
        }
    }
}
