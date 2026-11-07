using System.Numerics;
using Alone.Rendering;
using Alone.World;

namespace Alone;

// The map (7 November 2026: "una minimappa in alto a sinistra che fa vedere un triangolino al centro e una versione stilizzata del mondo attorno
// al triangolino. Nella minimappa se ruoto è il mondo stilizzato a ruotare in verso contrario a me. Premendo il tasto M la minimappa diventa una
// mappa che occupa tutto lo schermo. Permette lo zoom in e lo zoom out con la rotellina e mostra in chiaro le zone esplorate e in nero le parti
// da esplorare"): WorldMap the cells and what was explored, MapRenderer the picture. The minimap, top left over the column, turns with the view
// and shows all about (it is what gets explored); the full map has the north up, the black where one has not been, and the wheel's zoom. While
// it is open the player stands still (the world goes on, as with the bag); M or Esc shut it.
public sealed partial class Game
{
    private WorldMap _map = null!;
    private bool _mapOpen;
    private int _mapZoom = MapZoomStart;
    // The full map's metres a texel, by zoom (the wheel up: nearer), and the minimap's.
    private static readonly float[] MapZooms = [2f, 4f, 8f, 16f, 32f, 64f];
    private const int MapZoomStart = 1; // (4 m, the minimap's own, since the minimap grows on M; 8 m for the big chart)
    private const float MinimapMetres = WorldMap.CellSize;
    // The minimap: its texels across, and its top left corner (font pixels); a texel a font pixel. The full map: a texel two font pixels, inset.
    private const int MinimapTexels = 56, MinimapCorner = 6, FullMapPixel = 2; // (44 texels until the night of 7 November 2026: "fai la minimappa un po' più grande")
    // The big map's share of the screen's width and height, in the middle (7 November 2026: "riduci la dimensione della mappa grande in modo da vedere parte del
    // resto della mappa di gioco"; until then the whole screen, inset 10 font pixels, over a dark ground).
    private const float FullMapShare = 0.72f, FullMapTall = 0.7f; // (0.56 and 0.5 until "rendi tutta la mappa più grande", 8 November 2026; its width and height in shares of the screen's: 0.62 of both, in the middle, until 8 November 2026)
    // Low on the screen, as a map held to look at, the view still open above it (8 November 2026: "deve essere messa un po' in basso come se la consultassi
    // senza però limitare troppo la visuale reale"): its foot FullMapFoot font pixels over the screen's.
    // (Its see-through: "la mappa grande deve essere un po' trasparente, in modo che sia più facile vedere dove mi muovo", the same evening.)
    private const float FullMapOpacity = 1f; // (0.72 for an evening; "la mappa grande non deve più essere trasparente", 8 November 2026)
    // (Its near edge under the screen's foot, as the tools' handles are, so no hands are missed holding it: 8 November 2026, "non deve capirsi che mancano
    // le mani... avviciniamo la mappa al bordo come fatto con gli altri tool per nascondere l'assenza della mano"; 8 font pixels over it until then.)
    private const int FullMapFoot = -18;
    private const float FullMapFar = 0.62f, FullMapLean = 0.6f;
    private const float MapSwayReach = 0.4f, MapSwaySkew = 0.8f, MapSwayTilt = 0.7f; // (0.9 and 1.5 at first: "i movimenti della mappa devono essere meno evidenti")
    // (The sway across turned round, as the lantern's in the left hand: "invertire l'inerzia nel movimento destra sinistra un po' come accade con la lanterna".) // (pixels a metre of sway over the screen's height; the far edge's more; its width's change a metre)

    // (Test view: ALONE_MAP=1 opens the full map once the opening is over.)
    private static readonly bool TestMap = Environment.GetEnvironmentVariable("ALONE_MAP") == "1";
    private bool _testMapSet;
    private void PlaceTestMap()
    {
        if (!TestMap || _testMapSet || !IntroOver) return;
        _testMapSet = true;
        OpenMap();
    }

    private void OpenMap()
    {
        if (_mapOpen || _bagOpen || _menu.Open || !IntroOver || _vitals.Dead || InBed) return;
        _mapOpen = true;
        _mapZoom = MapZoomStart;
        _mapFromBehind = !_eyesChosen;
        _eyesChosen = true;
    }

    private void CloseMap()
    {
        _mapOpen = false;
        if (_mapFromBehind) _eyesChosen = false;
        _mapFromBehind = false;
    }

    private void ZoomMap(float wheel)
    {
        if (wheel == 0f) return;
        _mapZoom = Math.Clamp(_mapZoom - Math.Sign(wheel), 0, MapZooms.Length - 1);
    }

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

    // From behind (not through the eyes) the map is a sheet in the hand as the tools are, and nothing of it is on the screen (8 November 2026; the
    // user's choice): held before the chest, the right arm bent as for an apple, the sheet across the body from the hand, tilted up toward the
    // face by MapSheetTilt. Through the eyes the big map as before.
    private bool MapInHand => MapSheetOn && _mapOpen && !ThroughEyes && _shown == default && !_player.Swimming && !_vitals.Dead;
    private const bool MapSheetOn = false; // (off since the view goes to the eyes for the map: the sheet kept)
    private const float MapSheetTilt = 0.85f, MapSheetIn = 0.16f, MapSheetUp = 0.03f, MapSheetAhead = 0.05f;
    private Matrix4x4 MapSheetPlaced(Vector3 feet)
    {
        var hand = _cat.Bone("handslot.r", feet, _catHeading).Translation;
        var ahead = new Vector3(MathF.Cos(_catHeading), 0f, MathF.Sin(_catHeading));
        var right = Vector3.Cross(ahead, Vector3.UnitY);
        var depth = ahead * MathF.Cos(MapSheetTilt) + Vector3.UnitY * MathF.Sin(MapSheetTilt); // (toward the far edge)
        var face = Vector3.Cross(-depth, right);
        var middle = hand - right * MapSheetIn + Vector3.UnitY * MapSheetUp + ahead * MapSheetAhead;
        return new Matrix4x4(right.X, right.Y, right.Z, 0f, face.X, face.Y, face.Z, 0f, -depth.X, -depth.Y, -depth.Z, 0f, middle.X, middle.Y, middle.Z, 1f);
    }

    private static Vector2 Heading(float yaw) => new(MathF.Cos(yaw), MathF.Sin(yaw));
    // (Not over the black of dying or of sleep.)
    private bool MinimapShown => !_vitals.Dead && !Dying && !InBed && !ChartShown;

    // M (8 November 2026, late: "quando si apre la mappa, anche se l'animazione vede aprire la minimappa, in realtà si apre la mappa precedente, quella
    // che abbiamo anche stilato come mappa antica. Se apro la mappa dalla terza persona devo rientrare in prima persona per vederla"): the minimap grows
    // over MapGrowSeconds from its corner to where the chart lies, then the chart is there (DrawFullMap); shut, it shrinks back. Opened from behind,
    // the view goes to the eyes for as long as it is open, and back behind after. (For an hour before, M only showed the minimap bigger, its pixels
    // the same, the unexplored dark: MinimapOpenShare, kept for the record in MinimapPlace\'s history.)
    private const bool ChartMap = true;
    private const float MapGrowSeconds = 0.3f;
    private float _mapGrow;
    private bool _mapFromBehind;
    private bool ChartShown => ChartMap && _mapOpen && _mapGrow >= 1f && ThroughEyes;

    /// <summary>The minimap, drawn between the HUD's batches (its frame and the north's letter in the next one: <see cref="DrawMinimapFrame"/>).</summary>
    private void DrawMinimap(int width, int height, int s)
    {
        var at = new Vector2(_player.Position.X, _player.Position.Z);
        var look = Heading(_player.Yaw);
        var (x, y, pixel) = MinimapPlace(width, height, s);
        _mapPicture.Draw(_map, at, look, MinimapMetres, MinimapTexels, MinimapTexels, false, MapMarks(), look, x, y, pixel, new Vector2(width, height));
    }

    // Where the minimap is: in its corner, or on its way (eased) to the chart's middle, as tall there as the chart is on the screen.
    private (float X, float Y, float Pixel) MinimapPlace(int width, int height, int s)
    {
        float t = _mapGrow * _mapGrow * (3f - 2f * _mapGrow);
        float tall = height * FullMapTall * FullMapLean;
        float midX = width / 2f, midY = height - FullMapFoot * s - tall / 2f;
        float pixel = float.Lerp(s, tall / MinimapTexels, t), size = MinimapTexels * pixel;
        return (float.Lerp(MinimapCorner * s, midX - size / 2f, t), float.Lerp(MinimapCorner * s, midY - size / 2f, t), pixel);
    }

    private void DrawMinimapFrame(int width, int height, int s, Vector4 white)
    {
        var (x, y, pixel) = MinimapPlace(width, height, s);
        float size = MinimapTexels * pixel;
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

    /// <summary>The big map in the middle of the screen, over the rest of the HUD (the minimap hidden): the world goes on round it.</summary>
    private void DrawFullMap(int width, int height, int s, Vector4 white)
    {
        int pixel = FullMapPixel * s;
        int texels = (int)(width * FullMapShare) / pixel, rows = (int)(height * FullMapTall) / pixel;
        // A tray seen in perspective, lying away from the eye (8 November 2026: "la mappa deve essere più a vassoio in prospettiva, e far vedere
        // quindi più il mondo reale"): its far edge FullMapFar of the near one, as tall on the screen as FullMapLean of its picture.
        // It sways with the steps and the turns as what is held in the hand does (the bow: Sway), the far edge more (8 November 2026: "come avviene per
        // l'arco, un movimento del personaggio faccia ondeggiare la mappa in prospettiva"): moved by the sway, its far edge aside and narrower or wider.
        var sway = Sway with { X = 0f } * (height * MapSwayReach); // (up and down only: "elimina il movimento laterale della mappa perché è troppo a ondeggiare", 8 November 2026)
        float tall = rows * pixel * FullMapLean;
        float x = (width - texels * pixel) / 2f + sway.X, y = height - FullMapFoot * s - tall - sway.Y;
        var at = new Vector2(_player.Position.X, _player.Position.Z);
        _mapPicture.Draw(_map, at, -Vector2.UnitY, MapZooms[_mapZoom], texels, rows, true, MapMarks(), Heading(_player.Yaw), x, y, pixel, new Vector2(width, height), FullMapOpacity, FullMapFar + Sway.Y * MapSwayTilt, tall, rim: true, skew: sway.X * MapSwaySkew);
        _hud.Begin(width, height);
        _hud.Rect(width / 2f - 5 * s, y - 5 * s, 10 * s, 10 * s, new Vector4(0.02f, 0.015f, 0.04f, 1f));
        _hud.TextCentered("N", width / 2f + 0.5f * s, y - 3.5f * s, s, white);
        // The scale: a bar of 10 texels, and the metres it spans.
        var ink = new Vector4(74 / 255f, 54 / 255f, 38 / 255f, 1f); // (the chart's ink: white was lost on the beige)
        float bar = 10 * pixel, by = MathF.Min(y + tall, height) - 18 * s, bx = x + 16 * s; // (inside the chart's border, over the screen's foot)
        _hud.Rect(bx, by, bar, s, ink);
        _hud.Rect(bx, by - 2 * s, s, 3 * s, ink);
        _hud.Rect(bx + bar - s, by - 2 * s, s, 3 * s, ink);
        _hud.Text($"{(int)(10 * MapZooms[_mapZoom])} M", bx + bar + 4 * s, by - 3 * s, s, ink);
        _hud.End();
    }

}
