using System.Numerics;
using Alone.World;

namespace Alone;

/// <summary>Free editor camera and CPU picking. No device or GL state.</summary>
public sealed class EditorCamera
{
    public Vector3 Position { get; set; }
    public float Yaw { get; set; }
    public float Pitch { get; set; } = -0.55f;
    public float Speed { get; set; } = 24f;
    public Vector3 Look => new(MathF.Cos(Pitch) * MathF.Cos(Yaw), MathF.Sin(Pitch), MathF.Cos(Pitch) * MathF.Sin(Yaw));
    public Vector3 Right => new(-MathF.Sin(Yaw), 0f, MathF.Cos(Yaw));

    public void Turn(Vector2 delta)
    {
        Yaw += delta.X;
        Pitch = Math.Clamp(Pitch + delta.Y, -1.5f, 1.5f);
    }

    public void Move(Vector3 axes, float dt, bool fast, TerrainField terrain)
    {
        var direction = Right * axes.X + Vector3.UnitY * axes.Y + Look * axes.Z;
        if (direction.LengthSquared() > 1f) direction = Vector3.Normalize(direction);
        Position += direction * Speed * (fast ? 3f : 1f) * dt;
        Position = Position with { Y = MathF.Max(Position.Y, MathF.Max(terrain.Height(Position.X, Position.Z), TerrainField.WaterLevel) + 0.5f) };
    }

    public Vector3 Ray(Vector2 pixel, Vector2 screen, float fov)
    {
        float y = (1f - 2f * pixel.Y / screen.Y) * MathF.Tan(fov / 2f);
        float x = (2f * pixel.X / screen.X - 1f) * MathF.Tan(fov / 2f) * screen.X / screen.Y;
        return Vector3.Normalize(Look + Right * x + Vector3.Cross(Right, Look) * y);
    }

    public static Vector3? GroundHit(TerrainField terrain, Vector3 origin, Vector3 ray, float reach = 350f)
    {
        float above(Vector3 p) => p.Y - terrain.Height(p.X, p.Z);
        if (above(origin) <= 0f) return null;
        const float step = 0.75f;
        for (float t = step; t <= reach; t += step)
        {
            if (above(origin + ray * t) > 0f) continue;
            float lo = t - step, hi = t;
            for (int i = 0; i < 12; i++)
            {
                float mid = (lo + hi) / 2f;
                if (above(origin + ray * mid) > 0f) lo = mid; else hi = mid;
            }
            return origin + ray * hi;
        }
        return null;
    }

    /// <summary>Ray/box intersection, also with a non-unit direction after inverse transformation.</summary>
    public static float? BoxHit(Vector3 origin, Vector3 ray, Vector3 low, Vector3 high)
    {
        float near = 0f, far = float.PositiveInfinity;
        for (int i = 0; i < 3; i++)
        {
            if (MathF.Abs(ray[i]) < 1e-7f) { if (origin[i] < low[i] || origin[i] > high[i]) return null; continue; }
            float a = (low[i] - origin[i]) / ray[i], b = (high[i] - origin[i]) / ray[i];
            near = MathF.Max(near, MathF.Min(a, b)); far = MathF.Min(far, MathF.Max(a, b));
            if (near > far) return null;
        }
        return near;
    }
}
