using Alone.World;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// The pictures of the building materials (<see cref="BlockPatterns"/>) as the layers of one array
/// texture, for the block shader: colour in RGB, glow in alpha. Texels stay crisp up close
/// (nearest) and blend away in the distance (mipmaps, per layer: no picture bleeds into another).
/// </summary>
public sealed unsafe class BlockAtlas : IDisposable
{
    public const int Unit = 12; // (11 is the ground hay's: GroundHayTexture.Unit)
    private readonly GL _gl;
    private readonly uint _texture;

    public BlockAtlas(GL gl)
    {
        _gl = gl;
        const int size = BlockPatterns.Size;
        var data = new byte[size * size * 4 * BlockPatterns.Layers];
        foreach (var resource in Enum.GetValues<Resource>())
        {
            if (!resource.IsPlaceable() || resource == Resource.Glass) continue; // (glass is drawn as panes: BlockRenderer)
            for (int end = 0; end < 2; end++)
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var (color, emissive) = BlockPatterns.Texel(resource, end == 1, x, y);
                int i = ((BlockPatterns.Layer(resource, end == 1) * size + y) * size + x) * 4;
                data[i] = Byte(color.X);
                data[i + 1] = Byte(color.Y);
                data[i + 2] = Byte(color.Z);
                data[i + 3] = Byte(emissive);
            }
        }

        _texture = gl.GenTexture();
        gl.ActiveTexture(TextureUnit.Texture0 + Unit);
        gl.BindTexture(TextureTarget.Texture2DArray, _texture);
        fixed (byte* p = data)
            gl.TexImage3D(TextureTarget.Texture2DArray, 0, InternalFormat.Rgba8, size, size, (uint)BlockPatterns.Layers, 0, PixelFormat.Rgba, PixelType.UnsignedByte, p);
        gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.LinearMipmapLinear);
        gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Nearest);
        gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapS, (int)TextureWrapMode.ClampToEdge);
        gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapT, (int)TextureWrapMode.ClampToEdge);
        gl.GenerateMipmap(TextureTarget.Texture2DArray);
        gl.ActiveTexture(TextureUnit.Texture0);
    }

    private static byte Byte(float value) => (byte)Math.Clamp(MathF.Round(value * 255f), 0f, 255f);

    public void Bind()
    {
        _gl.ActiveTexture(TextureUnit.Texture0 + Unit);
        _gl.BindTexture(TextureTarget.Texture2DArray, _texture);
        _gl.ActiveTexture(TextureUnit.Texture0);
    }

    public void Dispose() => _gl.DeleteTexture(_texture);
}
