using System.Numerics;
using Alone.World;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>Camera-centred path texture. Recentring is asynchronous; brush dabs update only their rectangle.</summary>
public sealed unsafe class TrailMap : IDisposable
{
    public const int Unit = 14;
    private const int Resolution = 1024;
    private const float Extent = 512f, Recenter = 64f;
    private readonly GL _gl;
    private readonly uint _texture;
    private MapPaths _paths;
    private int _revision;
    private Task<(Vector2 Origin, int Revision, byte[] Data)>? _task;
    public Vector2 Origin { get; private set; } = new(1e9f);
    public Vector2 Size => new(Extent);

    public TrailMap(GL gl, Trail natural, MapGrid? painted = null, AncientWorld? ancient = null)
    {
        _gl = gl; _paths = new(natural, painted ?? new MapGrid(1f), ancient);
        _texture = gl.GenTexture();
        Bind();
        gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.R8, Resolution, Resolution, 0, PixelFormat.Red, PixelType.UnsignedByte, (void*)0);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
    }

    public void SetPaths(MapPaths paths, MapArea changed)
    {
        _paths = paths; _revision++;
        if (Origin.X > 1e8f || changed.IsEmpty) return;
        const float step = Extent / Resolution;
        int x0 = Math.Clamp((int)MathF.Floor((changed.Min.X - Origin.X) / step), 0, Resolution);
        int z0 = Math.Clamp((int)MathF.Floor((changed.Min.Y - Origin.Y) / step), 0, Resolution);
        int x1 = Math.Clamp((int)MathF.Ceiling((changed.Max.X - Origin.X) / step), 0, Resolution);
        int z1 = Math.Clamp((int)MathF.Ceiling((changed.Max.Y - Origin.Y) / step), 0, Resolution);
        if (x1 <= x0 || z1 <= z0) return;
        var data = Fill(paths, Origin + new Vector2(x0, z0) * step, x1 - x0, z1 - z0);
        Bind(); _gl.PixelStore(PixelStoreParameter.UnpackAlignment, 1);
        fixed (byte* p = data) _gl.TexSubImage2D(TextureTarget.Texture2D, 0, x0, z0, (uint)(x1 - x0), (uint)(z1 - z0), PixelFormat.Red, PixelType.UnsignedByte, p);
        _gl.PixelStore(PixelStoreParameter.UnpackAlignment, 4);
    }

    public void Update(Vector3 camera)
    {
        if (_task is { IsCompleted: true } done)
        {
            var result = done.GetAwaiter().GetResult(); _task = null;
            if (result.Revision == _revision)
            {
                Bind(); _gl.PixelStore(PixelStoreParameter.UnpackAlignment, 1);
                fixed (byte* p = result.Data) _gl.TexSubImage2D(TextureTarget.Texture2D, 0, 0, 0, Resolution, Resolution, PixelFormat.Red, PixelType.UnsignedByte, p);
                _gl.PixelStore(PixelStoreParameter.UnpackAlignment, 4);
                Origin = result.Origin;
            }
        }
        if (_task is not null) return;
        var corner = new Vector2(MathF.Round(camera.X / Recenter), MathF.Round(camera.Z / Recenter)) * Recenter - new Vector2(Extent / 2f);
        if (corner == Origin) return;
        int revision = _revision; var paths = _paths;
        _task = Task.Run(() => (corner, revision, Fill(paths, corner, Resolution, Resolution)));
    }

    private static byte[] Fill(MapPaths paths, Vector2 origin, int width, int height)
    {
        var data = new byte[width * height];
        const float step = Extent / Resolution;
        for (int z = 0; z < height; z++)
        for (int x = 0; x < width; x++) data[z * width + x] = (byte)Math.Clamp((int)MathF.Round(255f * paths.Wear(origin.X + (x + 0.5f) * step, origin.Y + (z + 0.5f) * step)), 0, 255);
        return data;
    }

    public void Bind()
    {
        _gl.ActiveTexture(TextureUnit.Texture0 + Unit);
        _gl.BindTexture(TextureTarget.Texture2D, _texture);
    }
    public void Dispose() => _gl.DeleteTexture(_texture);
}
