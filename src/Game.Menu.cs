using System.Numerics;
using Alone.Rendering;
using Alone.World;
using Silk.NET.Input;
using Silk.NET.Maths;
using Silk.NET.OpenGL;
using Silk.NET.Windowing;
using Shader = Alone.Rendering.Shader;

namespace Alone;

public sealed partial class Game
{
    /// <summary>
    /// Full screen at the monitor's own resolution (so the display mode does not change and
    /// switching away is quick), or back to a centred window.
    /// </summary>
    private void SetFullscreen(bool fullscreen)
    {
        if (fullscreen)
        {
            // Going full screen lands on the primary monitor whatever the window is on, so move it
            // back to the window's monitor afterwards.
            var monitor = _window.Monitor;
            if (monitor?.VideoMode.Resolution is { } resolution) _window.Size = resolution;
            _window.WindowState = WindowState.Fullscreen;
            if (monitor is not null && _window.Monitor?.Index != monitor.Index) _window.Monitor = monitor;
        }
        else
        {
            _window.WindowState = WindowState.Normal;
            _window.Size = WindowedSize;
            if (_window.Monitor is { } monitor)
                _window.Position = monitor.Bounds.Origin + (monitor.Bounds.Size - WindowedSize) / 2;
        }
    }

    /// <summary>
    /// Moves the game to the next monitor, staying full screen (at that monitor's resolution) or
    /// windowed as it was: the window is centred on the next monitor, then made full screen there.
    /// </summary>
    private void NextMonitor()
    {
        var monitors = Silk.NET.Windowing.Monitor.GetMonitors(_window).ToList();
        if (monitors.Count < 2) return;
        int current = monitors.FindIndex(m => m.Index == _window.Monitor?.Index);
        var next = monitors[(current + 1) % monitors.Count];
        bool fullscreen = _window.WindowState == WindowState.Fullscreen;
        _window.WindowState = WindowState.Normal;
        _window.Size = WindowedSize;
        _window.Position = next.Bounds.Origin + (next.Bounds.Size - WindowedSize) / 2;
        if (fullscreen) SetFullscreen(true);
    }

    private void OpenMenu()
    {
        _menu.Show();
        SetMouseCaptured(false);
    }

    /// <summary>What a choice in the menu does to the game.</summary>
    private void MenuDo(MenuAction action)
    {
        switch (action)
        {
            case MenuAction.Close:
                SetMouseCaptured(true);
                break;
            case MenuAction.Quit:
                _window.Close(); // the game is saved on closing
                break;
            case MenuAction.ToggleVSync:
                _window.VSync = !_window.VSync;
                _save.Options.VSync = _window.VSync;
                SaveGame.Write(_save);
                break;
            case MenuAction.ToggleFullscreen:
                SetFullscreen(_window.WindowState != WindowState.Fullscreen); // not saved: the game starts windowed (for now, debugging)
                break;
            case MenuAction.ToggleSaveWorld:
                // Saving the world back on writes this world at once; off, the file forgets every world.
                _save.Options.SaveWorld = !_save.Options.SaveWorld;
                SaveState();
                break;
            case MenuAction.NewGame:
                StartNewGame(_menu.Seed);
                break;
        }
    }
}
