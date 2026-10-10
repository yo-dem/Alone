using System.Numerics;
using Alone.World;
using Silk.NET.OpenGL;

namespace Alone.Rendering;

/// <summary>
/// Draws the camp's pieces (<see cref="Camps.All"/>) with the models of the Kenney Mini Dungeon
/// pack, one <see cref="KenneyPetRenderer"/> a model (the same loader as the animals: rigid parts,
/// colours baked from the pack's palette), lit by the object shader and casting shadows.
/// </summary>
public sealed class CampRenderer : IDisposable
{
    private const float DrawDistance = 160f;
    // The pack's palette is made for a dim dungeon: at full strength its wood blew out white in the sun.
    private const float Brightness = 0.7f;
    private readonly Dictionary<CampPiece, KenneyPetRenderer> _models = new();

    public CampRenderer(GL gl, string directory)
    {
        foreach (var (piece, file) in new[]
        {
            (CampPiece.Wall, "wall"), (CampPiece.WallOpening, "wall-opening"), (CampPiece.Gate, "gate"), (CampPiece.Chest, "chest"),
            (CampPiece.Pot, "pot"), (CampPiece.Key, "key"), (CampPiece.Table, "table"), (CampPiece.Chair, "chair"),
            (CampPiece.Barrel, "barrel"), (CampPiece.Banner, "banner"), (CampPiece.Shelter, "wood-structure"),
            (CampPiece.Stones, "stones"), (CampPiece.Rocks, "rocks"),
        })
            _models[piece] = new KenneyPetRenderer(gl, directory, file + ".glb", Brightness);
    }

    public void Draw(Shader shader, IReadOnlyList<CampProp> props, Vector3 eye)
    {
        foreach (var prop in props)
        {
            if (Vector3.DistanceSquared(prop.Position, eye) > DrawDistance * DrawDistance) continue;
            var model = Matrix4x4.CreateScale(prop.Scale) * Matrix4x4.CreateRotationX(prop.Tilt) * Matrix4x4.CreateRotationY(prop.Yaw)
                * Matrix4x4.CreateTranslation(prop.Position);
            // (Gates and chests are the only pieces with a clip: both open with "open".)
            bool opens = prop.Piece is CampPiece.Gate or CampPiece.Chest;
            _models[prop.Piece].DrawProp(shader, model, opens ? "open" : null, prop.Open);
        }
    }

    public void DrawShadow(Matrix4x4 lightViewProjection, IReadOnlyList<CampProp> props, Vector3 center)
    {
        if (props.Count == 0) return;
        Draw(_models[CampPiece.Wall].BeginShadow(lightViewProjection), props, center);
    }

    public void Dispose()
    {
        foreach (var model in _models.Values) model.Dispose();
    }
}
