using Alone;

// The map editor (Alone.Editor [--seed N | --map file.json]): prefer the discrete GPU (Windows), as the game does.
if (GpuPreference.EnsureHighPerformance(args)) return;

using var editor = new EditorApp(args);
editor.Run();
