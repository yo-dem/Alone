using System.Numerics;

namespace Alone.Rendering;

/// <summary>The four side planes of a view frustum, to skip boxes wholly out of view.</summary>
public readonly struct Frustum
{
    private readonly Vector4 _left, _right, _bottom, _top;

    /// <summary>
    /// The side planes of <paramref name="viewProj"/>, each as (normal, distance). Row-vector
    /// matrices: clip = v * M, so plane j of the clip volume is column 3 plus or minus column j.
    /// </summary>
    public Frustum(Matrix4x4 viewProj)
    {
        var c0 = new Vector4(viewProj.M11, viewProj.M21, viewProj.M31, viewProj.M41);
        var c1 = new Vector4(viewProj.M12, viewProj.M22, viewProj.M32, viewProj.M42);
        var c3 = new Vector4(viewProj.M14, viewProj.M24, viewProj.M34, viewProj.M44);
        (_left, _right, _bottom, _top) = (c3 + c0, c3 - c0, c3 + c1, c3 - c1);
    }

    /// <summary>Whether the box lies wholly outside one of the planes (its corner farthest along the plane's normal is behind it).</summary>
    public bool Outside(Vector3 min, Vector3 max) =>
        Behind(_left, min, max) || Behind(_right, min, max) || Behind(_bottom, min, max) || Behind(_top, min, max);

    private static bool Behind(Vector4 p, Vector3 min, Vector3 max)
    {
        var corner = new Vector3(p.X > 0 ? max.X : min.X, p.Y > 0 ? max.Y : min.Y, p.Z > 0 ? max.Z : min.Z);
        return p.X * corner.X + p.Y * corner.Y + p.Z * corner.Z + p.W < 0;
    }
}
