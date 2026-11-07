using System.IO.MemoryMappedFiles;
using System.Text;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// Debug aid (ALONE_TRACE=1) to find which pass makes NVIDIA's driver stop the game ("Graphics SM Warp Exception: Out Of Range
/// Register", seven times from 29 October to 7 November 2026, always near buildings). At every mark the GPU is made to finish what was
/// sent so far (glFinish), then the mark's name is written into a small file mapped in memory (%APPDATA%/Alone/traccia.txt), which
/// survives the process being killed. When the driver fails it does so inside the glFinish of the faulty pass, so the file names it.
/// The finishes cost frames (it is for finding the crash, not for playing well); off, a mark costs nothing.
/// </summary>
public static class RenderTrace
{
    public static readonly bool Enabled = Environment.GetEnvironmentVariable("ALONE_TRACE") == "1";
    private const int Size = 512;
    private static GL? _gl;
    private static MemoryMappedViewAccessor? _view;
    private static readonly byte[] _line = new byte[Size];
    private static readonly string[] _recent = new string[8];
    private static long _frame;
    private static int _next;

    public static void Start(GL gl)
    {
        if (!Enabled || _view is not null) return;
        _gl = gl;
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Alone");
        Directory.CreateDirectory(folder);
        var file = MemoryMappedFile.CreateFromFile(Path.Combine(folder, "traccia.txt"), FileMode.Create, null, Size);
        _view = file.CreateViewAccessor(0, Size);
        Console.WriteLine($"traccia: {Path.Combine(folder, "traccia.txt")}");
    }

    public static void Frame() { if (Enabled) _frame++; }

    /// <summary>The pass about to be drawn: what was sent before it is finished first.</summary>
    public static void Mark(string pass, string detail = "")
    {
        if (_view is null || _gl is null) return;
        _gl.Finish(); // (a fault in the pass before stops here, with the file still naming it)
        _recent[_next] = pass;
        _next = (_next + 1) % _recent.Length;
        var text = new StringBuilder($"fotogramma {_frame}, in corso: {pass} {detail}\r\nprima: ");
        for (int i = 1; i < _recent.Length; i++) text.Append(_recent[(_next + i - 1) % _recent.Length]).Append(' ');
        Array.Clear(_line);
        Encoding.UTF8.GetBytes(text.ToString(), 0, Math.Min(text.Length, Size / 2), _line, 0);
        _view.WriteArray(0, _line, 0, Size);
    }
}
