using System.Numerics;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>A neutral, seamless fibre texture for grassy ground and damp bare shores.</summary>
public sealed unsafe class GroundHayTexture : IDisposable
{
    public const int Unit = 11; // (10 is the ripples': RippleSim.Unit)
    private const int Size = 1024;
    public const float Metres = 8f;
    private readonly GL _gl;
    private readonly uint _texture;

    /// <summary>The fibres painted on the thread pool (pure: some half a second), started once and taken by the constructor.</summary>
    public static readonly Lazy<Task<byte[]>> Painting = new(() => Task.Run(Paint));

    public GroundHayTexture(GL gl)
    {
        _gl = gl;
        var data = Painting.Value.Result;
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

    private static byte[] Paint()
    {
        var values = new float[Size * Size];
        Array.Fill(values, 128f);
        var random = new Random(7319);
        // A dense bed of long, tapered ribbons, painted over one another rather than
        // outlined capsules. Bright and dark fibres cover the entire surface; their tips
        // narrow naturally. All drawing wraps so the texture has no border seam.
        for (int i = 0; i < 22000; i++)
        {
            var start = new Vector2(random.NextSingle() * Size, random.NextSingle() * Size);
            float angle = random.NextSingle() * MathF.Tau;
            var direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var normal = new Vector2(-direction.Y, direction.X);
            float length = 55f + random.NextSingle() * 115f;
            float width = 0.65f + random.NextSingle() * 0.85f;
            float bend = (random.NextSingle() - 0.5f) * 12f;
            float shade = 80f + random.NextSingle() * 96f;
            int steps = (int)(length * 1.5f);
            for (int step = 0; step <= steps; step++)
            {
                float t = step / (float)steps;
                var center = start + direction * (length * t) + normal * (bend * 4f * t * (1f - t));
                float taper = Math.Clamp(MathF.Min(t, 1f - t) * 12f, 0f, 1f);
                float radius = width * taper;
                int x0 = (int)MathF.Floor(center.X), y0 = (int)MathF.Floor(center.Y);
                for (int y = y0 - 2; y <= y0 + 2; y++)
                for (int x = x0 - 2; x <= x0 + 2; x++)
                {
                    float distance = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), center);
                    float alpha = Math.Clamp(radius + 0.5f - distance, 0f, 1f) * taper;
                    if (alpha <= 0f) continue;
                    int index = ((y + Size) % Size) * Size + (x + Size) % Size;
                    // A restrained highlight on the fibre itself, without a dark outline.
                    float light = shade + 6f * Math.Clamp(1f - distance / MathF.Max(radius, 0.1f), 0f, 1f);
                    values[index] = float.Lerp(values[index], light, alpha);
                }
            }
        }
        float mean = values.Average();
        var data = new byte[values.Length];
        for (int i = 0; i < data.Length; i++)
            data[i] = (byte)Math.Clamp(MathF.Round(128f + values[i] - mean), 72f, 184f);
        return data;
    }

    public void Bind()
    {
        _gl.ActiveTexture(TextureUnit.Texture0 + Unit);
        _gl.BindTexture(TextureTarget.Texture2D, _texture);
        _gl.ActiveTexture(TextureUnit.Texture0);
    }

    public void Dispose() => _gl.DeleteTexture(_texture);
}
