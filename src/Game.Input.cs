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
    /// <summary>The action key (E): the lamp looked at near by is lit or put out, else the store (a wardrobe) looked at opens with the bag beside it, else the bed looked at is slept in, else the door or gate looked at near by opens or shuts.</summary>
    private void Act()
    {
        if (_vitals.Dead || Dying || InBed || !_mouseCaptured) return;
        var hands = HandsNow(playing: true);
        if (_scene.Buildings.Any(b => b.ToggleLamp(_player.Position, hands.Eye, hands.Look))) return;
        foreach (var b in _scene.Buildings)
            if (b.AimedStore(_player.Position, hands.Eye, hands.Look) is { } store) { OpenStore(b, store); return; }
        if (_scene.Buildings.Any(b => b.AimsBed(_player.Position, hands.Eye, hands.Look))) { Sleep(); return; }
        _scene.Buildings.Any(b => b.Toggle(_player.Position, hands.Eye, hands.Look));
    }

    private void OnKeyDown(IKeyboard keyboard, Key key, int scancode)
    {
        if (!_windowFocused || (_menu.Open && !_menu.InputActive)) return;
        if (!IntroOver) return; // no keys during the opening (not even Esc)
        // The map (M) takes the keys while open: any of them shuts it (7 November 2026: "può essere tolta non solo con esc o M ma anche premendo un
        // qualsiasi altro tasto"; M or Esc only until then).
        // The keys that move (WASD, the jump, sneaking) do not: one walks with the map open (the same evening, "permetti al personaggio di muoversi
        // anche quando c'è la mappa. Quindi lascia che WASD funzionino").
        if (_mapOpen)
        {
            if (key is not (Key.W or Key.A or Key.S or Key.D or Key.Space or Key.ShiftLeft or Key.ShiftRight or Key.ControlLeft or Key.ControlRight)) // (nor Ctrl: with the wheel it changes the view, the map kept, 8 November 2026)
            {
                CloseMap();
                return;
            }
        }
        if (key == Key.M && !_menu.Open && !_bagOpen)
        {
            OpenMap();
            return;
        }
        // The bag (TAB; E too from 25 to 28 October 2026, when E became the action key) takes the keys while open:
        // TAB or Esc close it.
        if (_bagOpen)
        {
            if (key is Key.Tab or Key.Escape || key == Key.E && _openStore is not null) CloseBag(); // (E shuts a wardrobe it opened)
            return;
        }
        if (key == Key.Tab && !_menu.Open)
        {
            OpenBag();
            return;
        }
        // The action key (28 October 2026): a lamp looked at near by is lit or put out, a door opened or shut.
        if (key == Key.E && !_menu.Open)
        {
            Act();
            return;
        }
        if (key == Key.Escape && !_menu.Open)
        {
            OpenMenu();
            return;
        }
        bool altEnter = key == Key.Enter && (keyboard.IsKeyPressed(Key.AltLeft) || keyboard.IsKeyPressed(Key.AltRight));
        if (_menu.Open && !altEnter && key is not (Key.F10 or Key.F11))
        {
            // While the menu is active the keys are its own; the world stays paused.
            MenuDo(_menu.Press(key, keyboard.IsKeyPressed(Key.ShiftLeft) || keyboard.IsKeyPressed(Key.ShiftRight)));
            return;
        }
        switch (key)
        {
            case Key.W when _mouseCaptured:
                if (_time - _lastForwardTap <= DoubleTapWindow) _dashing = true;
                _lastForwardTap = _time;
                break;
            case >= Key.Number1 and <= Key.Number5: // the belt's places (the four tools, then the hand's; 1 to 8 for an afternoon, 25 October 2026)
                if (!_mouseCaptured || _vitals.Dead) break;
                _carried.Hold(key - Key.Number1);
                CarriedChanged();
                break;
            case Key.F5: // debug: a shooting star across the view (on 5 until the belt took the keys 1 to 8, 25 October 2026)
                SkyRenderer.LaunchShootingStar((float)_time, _player.LookDirection);
                break;
            case Key.F6: // rain on / off; pressed twice quickly: a storm with lightning (on 6 until then)
                if (_time - _lastRainTap <= WeatherDoubleTap) _weather.StartStorm(); else _weather.Toggle();
                _lastRainTap = _time;
                break;
            case Key.F7: // snow on / off; pressed twice quickly: a blizzard (on 7 until then)
                if (_time - _lastSnowTap <= WeatherDoubleTap) _weather.StartBlizzard(); else _weather.ToggleSnow();
                _lastSnowTap = _time;
                break;
            case Key.F8: // flying on / off (on F until it took the lantern, then on 8)
                _player.Flying = !_player.Flying;
                _player.Velocity = Vector3.Zero;
                break;
            case Key.N: // debug: straight to midnight
                _dayCycle.TimeOfDay = 0f;
                break;
            case Key.B: // debug: straight to noon (on M until the map took it, 7 November 2026)
                _dayCycle.TimeOfDay = 0.5f;
                break;
            case Key.F10:
                NextMonitor();
                break;
            case Key.F11:
            case Key.Enter when keyboard.IsKeyPressed(Key.AltLeft) || keyboard.IsKeyPressed(Key.AltRight):
                SetFullscreen(_window.WindowState != WindowState.Fullscreen);
                break;
            case Key.S when Ctrl:
                _shots.Wanted = true;
                break;
            case Key.F: // the lantern taken in the left hand, or put away
                if (!_mouseCaptured || _vitals.Dead) break;
                _carried.ToggleLantern();
                _dirty = true;
                break;
        }
    }

    private void OnKeyChar(IKeyboard keyboard, char c)
    {
        if (_windowFocused) _menu.Char(c);
    }

    private void OnMouseMove(IMouse mouse, Vector2 position)
    {
        if (_bagOpen) { _cursor = ToPixels(position); return; }
        if (!_mouseCaptured) return;
        // During the opening the view stays as it is (the position is still followed, so it does not jump after).
        if (_lastMouse is { } last && IntroOver && !_menu.Open && !InBed) // (nor while lying down and getting up; with the map open it turns the view, and the triangle on it, 7 November 2026: "permetti di vedere il movimento del triangolino nella mappa quando muovo il mouse")
        {
            // (In the bow's sight slower, the more the nearer: ScopeSlow / _scopeZoom.)
            var delta = (position - last) * float.Lerp(1f, ScopeSlow / _scopeZoom, ScopeEased);
            if (FreeLook)
            {
                _orbitYaw += delta.X * MouseSensitivity;
                _orbitPitch = Math.Clamp(_orbitPitch - delta.Y * MouseSensitivity, -OrbitPitchLimit - _player.Pitch, OrbitPitchLimit - _player.Pitch);
            }
            else
            {
                float before = _player.Pitch;
                _player.Look(delta.X * MouseSensitivity, -delta.Y * MouseSensitivity);
                if (ThroughEyes && _player.Pitch < LowestEyesPitch) _player.Pitch = MathF.Max(_player.Pitch, MathF.Min(before, LowestEyesPitch));
            }
        }
        _lastMouse = position;
    }

    private void OnMouseDown(IMouse mouse, MouseButton button)
    {
        if (!_windowFocused || !IntroOver) return;
        if (_mapOpen) return; // (the map open: no blows nor clicks)
        if (_bagOpen)
        {
            BagPress(button);
            return;
        }
        if (_menu.Open)
        {
            _menu.InputActive = true; // an explicit click reactivates navigation after leaving the app
            return; // keep the cursor free while the menu is open
        }
        if (!_mouseCaptured)
        {
            SetMouseCaptured(true);
            _swordSwing.Reset(held: true);
            return;
        }
        // (The right button puts out the torch looked at, whatever is in the hand; the torch in the hand lights them pushed out: ReachWithTorch.)
        if (button == MouseButton.Right && !Dying && !_vitals.Dead)
        {
            var hands = HandsNow(playing: true);
            foreach (var b in _scene.Buildings)
                if (b.SetTorch(_player.Position, hands.Eye, hands.Look, false) is not null)
                {
                    _dirty = true;
                    return;
                }
        }
        // (An apple in the hand: eaten, the next in the hand if any is left.)
        if (button == MouseButton.Left && _carried.HoldsApple && !_vitals.Dead && !Stowing)
            _hands.EatHeld(HandsNow(playing: true), () =>
            {
                _carried.AteApple();
                // (The last one eaten: nothing to put away, the hand is simply empty. Others left: the hand,
                // empty a moment, goes back for the next with the gesture of a change, 26 October 2026.)
                _shown = _carried.HoldsApple ? default : Chosen;
                _dirty = true;
            });
        if (button == MouseButton.Left && _carried.Held == Weapon.Sword && _swordSwing.AcceptsPress && !Stowing
            && _shown == Chosen && !_vitals.Dead && _hands.EatProgress is null) _swordPressed = true;
    }


    private void OnScroll(IMouse mouse, ScrollWheel wheel)
    {
        if (_mapOpen && !Ctrl) { ZoomMap(wheel.Y); return; } // (the full map's zoom; with Ctrl the view changes as ever, the map kept: "se ho la mappa e uso ctrl + rotellina per andare in terza persona allora deve restarmi la mappa in mano")
        if (_menu.Open || !_mouseCaptured || !IntroOver || _vitals.Dead) return;
        if (Scoping)
        {
            // In the bow's sight the wheel brings the view nearer (up) or farther.
            _scopeZoom = Math.Clamp(_scopeZoom * MathF.Exp(ScopeZoomStep * wheel.Y), ScopeZoomLeast, ScopeZoomMost);
            return;
        }
        if (Ctrl)
        {
            // With Ctrl the wheel moves the camera nearer (wheel up) or farther, an eighth a notch;
            // nearer still than the nearest, the view goes to the eyes (and farther, back behind).
            if (wheel.Y > 0f && _cameraZoom <= MinCameraZoom + 1e-4f) _eyesChosen = true;
            else if (wheel.Y < 0f && _eyesChosen)
            {
                _eyesChosen = false;
                return;
            }
            _cameraZoom = Math.Clamp(_cameraZoom * MathF.Exp(-CameraZoomStep * wheel.Y), MinCameraZoom, MaxCameraZoom);
            return;
        }
        // The wheel changes what is in the hand: every notch a step, at once.
        if (wheel.Y == 0f) return;
        double now = System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;
        if (now - _lastScroll < ScrollMinInterval) return;
        _lastScroll = now;
        _carried.Scroll(-Math.Sign(wheel.Y)); // (wheel up: up the column, to the one before; "movimento inverso", 31 October 2026; the next one from 11 October)
        CarriedChanged();
    }

    /// <summary>What is held was chosen (wheel or number key).</summary>
    private void CarriedChanged() => _dirty = true;

    private void SetMouseCaptured(bool captured)
    {
        if (!captured)
        {
            _swordSwing.Reset(held: true); _swordPressed = false;
            if (_cat is not null) _cat.CancelStrike();
        }
        _mouseCaptured = captured;
        _lastMouse = null;
        foreach (var mouse in _input.Mice)
            mouse.Cursor.CursorMode = captured ? CursorMode.Raw : _bagOpen ? CursorMode.Hidden : CursorMode.Normal; // (in the bag the game draws its own)
    }

    private void OnFocusChanged(bool focused)
    {
        _windowFocused = focused;
        if (focused) return; // focus alone is insufficient: require a click to reactivate the menu
        _menu.InputActive = false;
        if (_input is not null) SetMouseCaptured(false);
    }
}
