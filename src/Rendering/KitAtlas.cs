using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// The pictures of the village's pack (<see cref="BuildingKit"/>: stone, plaster, beams, tiles...)
/// as the layers of one array texture for the block shader, repeating as the pack's are: colour in
/// RGB, nothing glowing (alpha 0). Mipmapped, so the stonework does not shimmer far off.
/// </summary>
public sealed unsafe class KitAtlas : IDisposable
{
    public const int Unit = 15; // (14 is the footpath's: TrailMap.Unit; the last unit GL 3.3 guarantees)
    private const int Size = 1024;
    /// <summary>The pictures, in layer order (their files in <see cref="BuildingKit.Folder"/>).</summary>
    public static readonly string[] Pictures =
        ["T_Brick_BaseColor.png", "T_MetalOrnaments_BaseColor.png", "T_Plaster_BaseColor.png", "T_RockTrim_BaseColor.png",
         "T_RoundTiles_BaseColor.png", "T_UnevenBrick_BaseColor.png", "T_WoodTrim_BaseColor.png"];

    /// <summary>The layer of a picture (-1: not in the atlas, the vertex colour alone).</summary>
    public static int Layer(string picture) => Array.IndexOf(Pictures, picture);

    private readonly GL _gl;
    private readonly uint _texture;

    public KitAtlas(GL gl)
    {
        _gl = gl;
        var data = new byte[Size * Size * 4 * Pictures.Length];
        for (int layer = 0; layer < Pictures.Length; layer++)
        {
            var pixels = PngRgba.Read(Path.Combine(BuildingKit.Folder, Pictures[layer]), out int width, out int height);
            if (width != Size || height != Size) throw new InvalidDataException($"{Pictures[layer]}: {width}x{height}, attesi {Size}x{Size}");
            for (int i = 0; i < Size * Size; i++)
            {
                int to = (layer * Size * Size + i) * 4;
                data[to] = pixels[i * 4];
                data[to + 1] = pixels[i * 4 + 1];
                data[to + 2] = pixels[i * 4 + 2];
                data[to + 3] = 0; // (the block shader reads alpha as glow)
            }
        }
        _texture = gl.GenTexture();
        gl.ActiveTexture(TextureUnit.Texture0 + Unit);
        gl.BindTexture(TextureTarget.Texture2DArray, _texture);
        fixed (byte* p = data)
            gl.TexImage3D(TextureTarget.Texture2DArray, 0, InternalFormat.Rgba8, Size, Size, (uint)Pictures.Length, 0, PixelFormat.Rgba, PixelType.UnsignedByte, p);
        gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.LinearMipmapLinear);
        gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapS, (int)TextureWrapMode.Repeat);
        gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapT, (int)TextureWrapMode.Repeat);
        gl.GenerateMipmap(TextureTarget.Texture2DArray);
        gl.ActiveTexture(TextureUnit.Texture0);
    }

    public void Bind()
    {
        _gl.ActiveTexture(TextureUnit.Texture0 + Unit);
        _gl.BindTexture(TextureTarget.Texture2DArray, _texture);
        _gl.ActiveTexture(TextureUnit.Texture0);
    }

    public void Dispose() => _gl.DeleteTexture(_texture);
}
