using System.Numerics;

namespace Alone.Rendering;

/// <summary>
/// The map as a thing held in the hand, from behind (8 November 2026: in third person "la mappa resta attaccata alla camera ma deve comportarsi
/// esattamente come gli altri attrezzi"; the user chose a sheet in the hand and nothing on the screen): a sheet of old paper, <see cref="Wide"/>
/// by <see cref="Deep"/>, lying in x (across) and z (its near edge at +z), its face up (+y): browned and charred toward its edges on both faces,
/// a band of ink and a grid of faint ink lines on its face. Its back, what the camera behind mostly sees, is the paper alone.
/// </summary>
public static class MapSheetModel
{
    public const float Wide = 0.42f, Deep = 0.3f, Thick = 0.006f;

    public static List<float> Vertices()
    {
        var m = new MeshBuilder();
        var paper = new Vector3(0.83f, 0.74f, 0.55f); var browned = new Vector3(0.62f, 0.46f, 0.28f);
        var charred = new Vector3(0.18f, 0.1f, 0.06f); var ink = new Vector3(0.24f, 0.16f, 0.1f);
        const int across = 14, deep = 10; // (the sheet in tiles, each browned by how near the edge it lies, with a little wander)
        float tw = Wide / across, td = Deep / deep;
        for (int j = 0; j < deep; j++)
        for (int i = 0; i < across; i++)
        {
            int edge = Math.Min(Math.Min(i, across - 1 - i), Math.Min(j, deep - 1 - j));
            float wander = ((i * 7 + j * 13) % 5) / 10f;
            var colour = edge == 0 ? Vector3.Lerp(charred, browned, wander) : edge == 1 ? Vector3.Lerp(browned, paper, 0.3f + wander) : paper * (0.96f + 0.08f * wander);
            var min = new Vector3(-Wide / 2f + i * tw, 0f, -Deep / 2f + j * td);
            m.Box(min, min + new Vector3(tw, Thick, td), colour);
        }
        // On its face: the neat line round the drawing, and the grid inside it.
        const float lift = Thick + 0.0008f, line = 0.004f, inset = 0.045f;
        void Ink(float x0, float z0, float x1, float z1) => m.Box(new(x0, Thick, z0), new(x1, lift, z1), ink);
        float l = -Wide / 2f + inset, r = Wide / 2f - inset, f = -Deep / 2f + inset, n = Deep / 2f - inset;
        Ink(l, f, r, f + line); Ink(l, n - line, r, n); Ink(l, f, l + line, n); Ink(r - line, f, r, n);
        for (int k = 1; k < 4; k++)
        {
            float x = float.Lerp(l, r, k / 4f), z = float.Lerp(f, n, k / 4f);
            m.Box(new(x - line / 4f, Thick, f), new(x + line / 4f, lift, n), Vector3.Lerp(ink, paper, 0.5f));
            m.Box(new(l, Thick, z - line / 4f), new(r, lift, z + line / 4f), Vector3.Lerp(ink, paper, 0.5f));
        }
        return m.Vertices;
    }
}
