using System.Numerics;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>A neutral, seamless litter texture for the temporary grassy-ground experiment.</summary>
public sealed unsafe class GroundHayTexture : IDisposable
{
    public const int Unit = 10;
    private const int Size = 512;
    public const float Metres = 8f;
    private readonly GL _gl;
    private readonly uint _texture;

    public GroundHayTexture(GL gl)
    {
        _gl = gl;
        var values = new float[Size * Size];
        var random = new Random(7319);
        // Short irregular fibres, each with a dark edge and a lighter centre. Wrap drawing
        // across the image boundary, rather than clipping straws into a visible repeat seam.
        for (int i = 0; i < 4200; i++)
        {
            var center = new Vector2(random.NextSingle() * Size, random.NextSingle() * Size);
            float angle = random.NextSingle() * MathF.Tau;
            var direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            float halfLength = 3f + random.NextSingle() * 13f;
            float width = 0.45f + random.NextSingle() * 0.6f;
            float strength = 0.6f + random.NextSingle() * 0.4f;
            var extent = Vector2.Abs(direction) * halfLength + new Vector2(width + 1f);
            for (int y = (int)MathF.Floor(center.Y - extent.Y); y <= (int)MathF.Ceiling(center.Y + extent.Y); y++)
            for (int x = (int)MathF.Floor(center.X - extent.X); x <= (int)MathF.Ceiling(center.X + extent.X); x++)
            {
                var delta = new Vector2(x + 0.5f, y + 0.5f) - center;
                float along = Math.Clamp(Vector2.Dot(delta, direction), -halfLength, halfLength);
                float distance = (delta - direction * along).Length();
                float edge = Math.Clamp(width + 0.9f - distance, 0f, 1f);
                float core = Math.Clamp(width + 0.25f - distance, 0f, 1f);
                values[((y + Size) % Size) * Size + (x + Size) % Size] += (core * 26f - edge * 18f) * strength;
            }
        }
        float mean = values.Average();
        var data = new byte[values.Length];
        for (int i = 0; i < data.Length; i++)
            data[i] = (byte)Math.Clamp(128f + values[i] - mean, 96f, 160f);

        _texture = gl.GenTexture();
        Bind();
        gl.ActiveTexture(TextureUnit.Texture0 + Unit);
        fixed (byte* p = data)
            gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.R8, Size, Size, 0, PixelFormat.Red, PixelType.UnsignedByte, p);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.LinearMipmapLinear);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (int)TextureWrapMode.Repeat);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (int)TextureWrapMode.Repeat);
        gl.GenerateMipmap(TextureTarget.Texture2D);
        gl.ActiveTexture(TextureUnit.Texture0);
    }

    public void Bind()
    {
        _gl.ActiveTexture(TextureUnit.Texture0 + Unit);
        _gl.BindTexture(TextureTarget.Texture2D, _texture);
        _gl.ActiveTexture(TextureUnit.Texture0);
    }

    public void Dispose() => _gl.DeleteTexture(_texture);
}
