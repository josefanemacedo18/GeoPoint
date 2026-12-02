using System.Text.Json;
using GeoPoint.Core.Geometry;
using GeoPoint.Core.Model;
using GeoPoint.Core.Settings;

namespace GeoPoint.Core.Operations;

/// <summary>
/// Folgas de desenho entre lotes vizinhos: divisas que deveriam coincidir, mas ficaram a milímetros uma da outra (vértice que não
/// pegou o snap, linha desenhada à mão). Mede a folga e, se o usuário aceitar, encosta os pontos para os lotes se unirem.
/// </summary>
public static class BoundaryGaps
{
    /// <summary>Maior folga que o GeoPoint oferece fechar (acima disso é desenho de outra coisa, não erro de milímetros).</summary>
    public const double MaxGap = 0.20;
    /// <summary>Abaixo disto os pontos já coincidem (tolerância da rede).</summary>
    public const double Touch = 0.001;

    private static IEnumerable<List<EdgeDto>> Rings(LotRecord l) => new[] { l.Outer }.Concat(l.Holes);

    /// <summary>
    /// Maior distância entre um vértice de um lote e a divisa do vizinho mais próximo, entre os vértices que estão perto
    /// (até <paramref name="search"/>) mas não encostam. 0 = os lotes já se encostam (ou estão longe demais para ser folga).
    /// </summary>
    public static double Measure(IReadOnlyList<LotRecord> lots, double search = MaxGap)
    {
        double gap = 0;
        for (int i = 0; i < lots.Count; i++)
            foreach (var ring in Rings(lots[i]))
                foreach (var e in ring)
                {
                    var p = new Vec2(e.X1, e.Y1);
                    double d = NearestOnOthers(lots, i, p, out _, out _);
                    if (d > Touch && d <= search) gap = Math.Max(gap, d);
                }
        return gap;
    }

    /// <summary>
    /// Cópias dos lotes com os vértices encostados na divisa do vizinho (no vértice dele, se estiver dentro da folga; senão no
    /// ponto mais próximo da divisa). Os lotes originais não mudam. <paramref name="moved"/> = maior deslocamento feito.
    /// </summary>
    public static List<LotRecord> Close(IReadOnlyList<LotRecord> lots, double maxGap, out double moved)
    {
        var copies = lots.Select(Clone).ToList();
        moved = 0;
        for (int pass = 0; pass < 4; pass++)
        {
            bool changed = false;
            for (int i = 0; i < copies.Count; i++)
                foreach (var ring in Rings(copies[i]))
                    for (int k = 0; k < ring.Count; k++)
                    {
                        var e = ring[k];
                        var prev = ring[(k - 1 + ring.Count) % ring.Count];
                        if (e.K != "L" || prev.K != "L") continue;   // arcos ficam como estão
                        var p = new Vec2(e.X1, e.Y1);
                        double d = NearestOnOthers(copies, i, p, out var target, out _);
                        if (d <= 1e-7 || d > maxGap) continue;
                        e.X1 = target.X; e.Y1 = target.Y;
                        prev.X2 = target.X; prev.Y2 = target.Y;
                        moved = Math.Max(moved, d);
                        changed = true;
                    }
            if (!changed) break;
        }
        // Remove trechos que ficaram com comprimento zero.
        foreach (var c in copies)
            foreach (var ring in Rings(c)) ring.RemoveAll(x => x.K == "L" && Math.Abs(x.X1 - x.X2) < 1e-9 && Math.Abs(x.Y1 - x.Y2) < 1e-9);
        return copies;
    }

    /// <summary>Distância de p à divisa dos outros lotes; o alvo é o vértice do vizinho (se estiver dentro de 1,5× a distância à reta) ou o ponto da divisa.</summary>
    private static double NearestOnOthers(IReadOnlyList<LotRecord> lots, int self, Vec2 p, out Vec2 target, out int lotIndex)
    {
        double best = double.MaxValue;
        target = p; lotIndex = -1;
        double bestVertex = double.MaxValue; Vec2 vtx = p;
        for (int j = 0; j < lots.Count; j++)
        {
            if (j == self) continue;
            foreach (var ring in Rings(lots[j]))
                foreach (var e in ring)
                {
                    var c = e.ToCurve();
                    var q = c.ClosestPoint(p, out _);
                    double d = q.DistanceTo(p);
                    if (d < best) { best = d; target = q; lotIndex = j; }
                    double dv = p.DistanceTo(c.Start);
                    if (dv < bestVertex) { bestVertex = dv; vtx = c.Start; }
                }
        }
        // Prefere o vértice do vizinho quando ele está praticamente tão perto quanto a divisa (canto com canto).
        if (bestVertex <= Math.Max(best * 1.5, Touch) && bestVertex <= MaxGap) { target = vtx; return bestVertex; }
        return best;
    }

    private static LotRecord Clone(LotRecord l) =>
        JsonSerializer.Deserialize<LotRecord>(JsonSerializer.Serialize(l, JsonOptions.Default), JsonOptions.Default)!;
}
