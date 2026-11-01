using System.Numerics;

namespace Alone.World;

/// <summary>A point light for the shaders, with its flicker already applied.</summary>
public readonly record struct PointLight(Vector3 Position, Vector3 Color, float Radius, Vector3 Min = default, Vector3 Max = default);
