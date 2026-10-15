using System.Numerics;
using Alone.World;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// The path's wear (<see cref="Trail.Wear"/>) over the box round it, as an R8 texture of
/// <see cref="TexelsPerMetre"/> the terrain shader reads to paint the trodden earth. Built once
/// with the world.
/// </summary>
public sealed unsafe class TrailMap : IDisposable
{
    public const int Unit = 14; // (13 is the stone pictures': StructureRenderer.Unit)
    private const int TexelsPerMetre = 4;
    private const int MaxSide = 4096;

    private readonly GL _gl;
    private readonly uint _texture;

    /// <summary>The world xz of the texture's corner, and how much it covers (metres).</summary>
    public Vector2 Origin { get; }
    public Vector2 Size { get; }

    public TrailMap(GL gl, Trail trail)
    {
        _gl = gl;
        Origin = trail.Min;
        Size = trail.Max - trail.Min;
        int w = Math.Clamp((int)MathF.Ceiling(Size.X * TexelsPerMetre), 1, MaxSide);
        int h = Math.Clamp((int)MathF.Ceiling(Size.Y * TexelsPerMetre), 1, MaxSide);
        var data = new byte[w * h];
        Parallel.For(0, h, j =>
        {
            for (int i = 0; i < w; i++)
            {
                float x = Origin.X + (i + 0.5f) * Size.X / w, z = Origin.Y + (j + 0.5f) * Size.Y / h;
                data[j * w + i] = (byte)MathF.Round(255f * trail.Wear(x, z));
            }
        });
        _texture = gl.GenTexture();
        gl.BindTexture(TextureTarget.Texture2D, _texture);
        gl.PixelStore(PixelStoreParameter.UnpackAlignment, 1);
        fixed (byte* p = data)
            gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.R8, (uint)w, (uint)h, 0, PixelFormat.Red, PixelType.UnsignedByte, p);
        gl.PixelStore(PixelStoreParameter.UnpackAlignment, 4);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
    }

    public void Bind()
    {
        _gl.ActiveTexture(TextureUnit.Texture0 + Unit);
        _gl.BindTexture(TextureTarget.Texture2D, _texture);
        _gl.ActiveTexture(TextureUnit.Texture0);
    }

    public void Dispose() => _gl.DeleteTexture(_texture);
}
