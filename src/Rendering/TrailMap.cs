using System.Numerics;
using Alone.World;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>Camera-centred path texture: the wear of the paths (<see cref="Footpaths"/>) over a window that follows the camera, rebuilt in the background as it moves.</summary>
public sealed unsafe class TrailMap : IDisposable
{
    public const int Unit = 14;
    private const int Resolution = 1024;
    private const float Extent = 512f, Recenter = 64f;
    private readonly GL _gl;
    private readonly uint _texture;
    private readonly Footpaths _paths;
    private Task<(Vector2 Origin, byte[] Data)>? _task;
    public Vector2 Origin { get; private set; } = new(1e9f);
    public Vector2 Size => new(Extent);

    public TrailMap(GL gl, Footpaths paths)
    {
        _gl = gl; _paths = paths;
        _texture = gl.GenTexture();
        Bind();
        gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.Rgba8, Resolution, Resolution, 0, PixelFormat.Rgba, PixelType.UnsignedByte, (void*)0);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
    }

    public void Update(Vector3 camera)
    {
        if (_task is { IsCompleted: true } done)
        {
            var result = done.GetAwaiter().GetResult(); _task = null;
            Bind(); _gl.PixelStore(PixelStoreParameter.UnpackAlignment, 1);
            fixed (byte* p = result.Data) _gl.TexSubImage2D(TextureTarget.Texture2D, 0, 0, 0, Resolution, Resolution, PixelFormat.Rgba, PixelType.UnsignedByte, p);
            _gl.PixelStore(PixelStoreParameter.UnpackAlignment, 4);
            Origin = result.Origin;
        }
        if (_task is not null) return;
        var corner = new Vector2(MathF.Round(camera.X / Recenter), MathF.Round(camera.Z / Recenter)) * Recenter - new Vector2(Extent / 2f);
        if (corner == Origin) return;
        var paths = _paths;
        _task = Task.Run(() => (corner, Fill(paths, corner, Resolution, Resolution)));
    }

    private static byte[] Fill(Footpaths paths, Vector2 origin, int width, int height)
    {
        // (Red the wear, green the darker inner yards round the buildings, blue the paving inside the hamlet's walls, alpha the brown earth round it.)
        var data = new byte[width * height * 4];
        const float step = Extent / Resolution;
        static byte Byte(float v) => (byte)Math.Clamp((int)MathF.Round(255f * v), 0, 255);
        for (int z = 0; z < height; z++)
        for (int x = 0; x < width; x++)
        {
            float wx = origin.X + (x + 0.5f) * step, wz = origin.Y + (z + 0.5f) * step;
            int at = (z * width + x) * 4;
            data[at] = Byte(paths.Wear(wx, wz));
            data[at + 1] = Byte(paths.Dark(wx, wz));
            data[at + 2] = Byte(paths.Paved(wx, wz));
            data[at + 3] = Byte(paths.Earth(wx, wz));
        }
        return data;
    }

    public void Bind()
    {
        _gl.ActiveTexture(TextureUnit.Texture0 + Unit);
        _gl.BindTexture(TextureTarget.Texture2D, _texture);
    }
    public void Dispose() => _gl.DeleteTexture(_texture);
}
