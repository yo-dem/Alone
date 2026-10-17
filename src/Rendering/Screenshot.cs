using System.IO.Compression;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// Saves the finished frame as a PNG: Ctrl+S in game (<see cref="Folder"/>), and as a debug aid
/// (ALONE_SHOT=file.png, ALONE_SHOT_AT=seconds, default 15): after that long, saves the
/// finished frame as a PNG and closes the game. Reads the game's own framebuffer, so it works even
/// where the screen cannot be captured (locked screen, no screen-recording permission).
/// </summary>
public static unsafe class Screenshot
{
    public static readonly string? Path = Environment.GetEnvironmentVariable("ALONE_SHOT");
    // Capture a bounded sequence while leaving the same instance available for manual play.
    public static readonly bool KeepOpen = Environment.GetEnvironmentVariable("ALONE_SHOT_KEEP_OPEN") == "1";

    /// <summary>Where Ctrl+S saves: the user's Pictures folder, in Alone.</summary>
    public static string Folder => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Alone");
    public static readonly double At = double.TryParse(Environment.GetEnvironmentVariable("ALONE_SHOT_AT"),
        System.Globalization.CultureInfo.InvariantCulture, out double at) ? at : 15;
    // Optional bounded frame sequence for checking animation, using the same framebuffer capture.
    public static readonly int Frames = int.TryParse(Environment.GetEnvironmentVariable("ALONE_SHOT_FRAMES"), out int frames)
        ? Math.Clamp(frames, 1, 300) : 1;
    public static readonly double Step = double.TryParse(Environment.GetEnvironmentVariable("ALONE_SHOT_STEP"),
        System.Globalization.CultureInfo.InvariantCulture, out double step) && double.IsFinite(step)
        ? Math.Clamp(step, 0.02, 60.0) : 1.0 / 12.0;

    /// <summary>Saves the default framebuffer (width × height) as an RGB PNG.</summary>
    public static void Save(GL gl, int width, int height, string path) => Write(Capture(gl, width, height), width, height, path);

    /// <summary>The default framebuffer's pixels (RGBA, bottom row first): quick, on the GL thread.</summary>
    public static byte[] Capture(GL gl, int width, int height)
    {
        var pixels = new byte[width * height * 4];
        gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        gl.PixelStore(PixelStoreParameter.PackAlignment, 1);
        fixed (byte* p = pixels)
            gl.ReadPixels(0, 0, (uint)width, (uint)height, PixelFormat.Rgba, PixelType.UnsignedByte, p);
        return pixels;
    }

    /// <summary>Writes captured pixels as an RGB PNG (any thread: the slow part, compressing).</summary>
    public static void Write(byte[] pixels, int width, int height, string path)
    {
        // PNG rows: a filter byte, then RGB, top row first (GL reads bottom up).
        var raw = new byte[height * (1 + width * 3)];
        for (int y = 0; y < height; y++)
        {
            int row = y * (1 + width * 3), source = (height - 1 - y) * width * 4;
            for (int x = 0; x < width; x++)
            {
                raw[row + 1 + x * 3] = pixels[source + x * 4];
                raw[row + 2 + x * 3] = pixels[source + x * 4 + 1];
                raw[row + 3 + x * 3] = pixels[source + x * 4 + 2];
            }
        }
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true)) zlib.Write(raw);

        using var file = File.Create(path);
        file.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        WriteBigEndian(header, 0, (uint)width);
        WriteBigEndian(header, 4, (uint)height);
        header[8] = 8; // bits per channel
        header[9] = 2; // RGB
        Chunk(file, "IHDR", header);
        Chunk(file, "IDAT", compressed.ToArray());
        Chunk(file, "IEND", []);
    }

    private static void Chunk(Stream stream, string type, byte[] data)
    {
        var length = new byte[4];
        WriteBigEndian(length, 0, (uint)data.Length);
        stream.Write(length);
        var typed = new byte[4 + data.Length];
        System.Text.Encoding.ASCII.GetBytes(type).CopyTo(typed, 0);
        data.CopyTo(typed, 4);
        stream.Write(typed);
        var crc = new byte[4];
        WriteBigEndian(crc, 0, Crc(typed));
        stream.Write(crc);
    }

    private static void WriteBigEndian(byte[] buffer, int offset, uint value)
    {
        buffer[offset] = (byte)(value >> 24);
        buffer[offset + 1] = (byte)(value >> 16);
        buffer[offset + 2] = (byte)(value >> 8);
        buffer[offset + 3] = (byte)value;
    }

    private static uint Crc(byte[] data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte b in data)
        {
            crc ^= b;
            for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? 0xEDB88320 ^ (crc >> 1) : crc >> 1;
        }
        return ~crc;
    }
}

/// <summary>
/// A program's screenshots, frame after frame: the one asked for (Ctrl+S: <see cref="Wanted"/>),
/// written on the thread pool so the program does not stop, and the debug ones (ALONE_SHOT,
/// ALONE_SHOT_AT and the optional sequence of ALONE_SHOT_FRAMES), after which the program closes.
/// </summary>
public sealed class FrameShots(string name)
{
    /// <summary>Set to save the frame being drawn, once finished.</summary>
    public bool Wanted;
    /// <summary>Seconds since the program started, on its own clock (it runs in menus too, so ALONE_SHOT can show them).</summary>
    public double Clock;
    private int _frame;
    private Task _writing = Task.CompletedTask;

    /// <summary>After a frame is finished: what was asked is saved. Returns whether the program should close now, and the file saved for <see cref="Wanted"/> if any.</summary>
    public (bool Close, string? Saved) AfterFrame(GL gl, int width, int height, double time, bool log)
    {
        string? saved = null;
        if (Wanted)
        {
            Wanted = false;
            var pixels = Screenshot.Capture(gl, width, height);
            string folder = Screenshot.Folder, file = Path.Combine(folder, $"{name} {DateTime.Now:yyyy-MM-dd HH.mm.ss}.png");
            Task.Run(() =>
            {
                try
                {
                    Directory.CreateDirectory(folder);
                    Screenshot.Write(pixels, width, height, file);
                }
                catch (Exception e) { Console.Error.WriteLine($"Screenshot non salvato: {e.Message}"); }
            });
            saved = file;
            if (log) Console.WriteLine($"Screenshot: {file}");
        }
        if (Screenshot.Path is not { } shot || Clock <= Screenshot.At + _frame * Screenshot.Step) return (false, saved);
        // A sequence has at most one PNG encoder in flight, so verification does not stall
        // movement or build up an unbounded queue of full-resolution frame buffers.
        if (!_writing.IsCompleted) return (false, saved);
        _writing.GetAwaiter().GetResult();
        if (_frame >= Screenshot.Frames) return (!Screenshot.KeepOpen, saved);
        if (Screenshot.Frames == 1)
        {
            Screenshot.Save(gl, width, height, shot);
            _frame++;
            return (!Screenshot.KeepOpen, saved);
        }
        string next = Path.Combine(Path.GetDirectoryName(shot) ?? "", $"{Path.GetFileNameWithoutExtension(shot)}-{_frame:000}{Path.GetExtension(shot)}");
        var frame = Screenshot.Capture(gl, width, height);
        _writing = Task.Run(() => Screenshot.Write(frame, width, height, next));
        if (log) Console.WriteLine($"Fotogramma {_frame:000} t={time.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)}");
        _frame++;
        return (false, saved);
    }
}
