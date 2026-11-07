using System.Numerics;
using Alone.Rendering;
using Alone.World;

namespace Alone;

// The minimap (7 November 2026: "una minimappa in alto a sinistra che fa vedere un triangolino al centro e una versione stilizzata del mondo attorno
// al triangolino. Nella minimappa se ruoto è il mondo stilizzato a ruotare in verso contrario a me"): WorldMap the cells and what was explored,
// MapRenderer the picture. Top left over the column, it turns with the view and shows all about. (The full map on M, with its zoom, the black or
// beige where one had not been, at last an antique chart in perspective low on the screen, was taken out the night of 7 November 2026: "per adesso elimina la mappa grande e il modo di entrarci. Restiamo solo con la minimappa"; it is in the history, f0182f0.)
public sealed partial class Game
{
    private WorldMap _map = null!;
    private const float MinimapMetres = WorldMap.CellSize;
    // Its texels across, and its top left corner (font pixels); a texel a font pixel.
    private const int MinimapTexels = 56, MinimapCorner = 6; // (44 texels until the night of 7 November 2026: "fai la minimappa un po' più grande")

    // The buildings about (those by the start and the towers of the world worked out so far), their rooms and a wall more each side.
    private List<MapRenderer.Mark> MapMarks()
    {
        var marks = new List<MapRenderer.Mark>();
        foreach (var b in _scene.Buildings.Concat(_scene.Towers?.Known ?? []).Distinct())
        {
            var (min, max) = b.RoomBox;
            marks.Add(new(new Vector2(min.X, min.Z) - new Vector2(MarkWall), new Vector2(max.X, max.Z) + new Vector2(MarkWall)));
        }
        return marks;
    }
    private const float MarkWall = 1.2f;

    private static Vector2 Heading(float yaw) => new(MathF.Cos(yaw), MathF.Sin(yaw));
    // (Not over the black of dying or of sleep.)
    private bool MinimapShown => !_vitals.Dead && !Dying && !InBed;

    /// <summary>The minimap, drawn between the HUD's batches (its frame and the north's letter in the next one: <see cref="DrawMinimapFrame"/>).</summary>
    private void DrawMinimap(int width, int height, int s)
    {
        var at = new Vector2(_player.Position.X, _player.Position.Z);
        var look = Heading(_player.Yaw);
        _mapPicture.Draw(_map, at, look, MinimapMetres, MinimapTexels, MapMarks(), look, MinimapCorner * s, MinimapCorner * s, s, new Vector2(width, height));
    }

    private void DrawMinimapFrame(int width, int height, int s, Vector4 white)
    {
        float x = MinimapCorner * s, y = MinimapCorner * s, size = MinimapTexels * s;
        _hud.Frame(x - s, y - s, size + 2 * s, size + 2 * s, s, new Vector4(0.05f, 0.03f, 0.1f, 0.9f));
        _hud.Frame(x - 2 * s, y - 2 * s, size + 4 * s, size + 4 * s, s, white with { W = 0.6f });
        // The north (−z) where it lies on the turning map: on the frame, the letter N.
        var look = Heading(_player.Yaw);
        var right = new Vector2(-look.Y, look.X);
        var north = new Vector2(Vector2.Dot(-Vector2.UnitY, right), -Vector2.Dot(-Vector2.UnitY, look)); // (screen x right, y down)
        float reach = size / 2f / MathF.Max(MathF.Abs(north.X), MathF.Abs(north.Y));
        float cx = x + size / 2f + north.X * reach, cy = y + size / 2f + north.Y * reach;
        _hud.Rect(cx - 4 * s, cy - 5 * s, 8 * s, 10 * s, new Vector4(0.05f, 0.03f, 0.1f, 0.9f));
        _hud.TextCentered("N", cx + 0.5f * s, cy - 3.5f * s, s, white);
    }
}
