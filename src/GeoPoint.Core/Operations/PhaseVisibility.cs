using GeoPoint.Core.Geometry;
using GeoPoint.Core.Model;

namespace GeoPoint.Core.Operations;

/// <summary>
/// O que cada fase mostra no desenho. Uma vista (ou prancha) da fase F mostra a situação de F: as divisas de F e o contexto das
/// fases anteriores. Divisas que só existem em fases POSTERIORES a F (lotes que ainda não existiam) ficam ocultas, e as linhas
/// desenhadas só para uma fase excluída podem ser apagadas.
/// </summary>
public static class PhaseVisibility
{
    /// <summary>Tolerância (m) para uma linha estar sobre uma divisa.</summary>
    public const double Tol = 0.01;

    /// <summary>Fases que partem de <paramref name="faseId"/>, direta ou indiretamente (as posteriores na mesma linha do tempo).</summary>
    public static HashSet<string> Descendants(ParcelProject p, string faseId)
    {
        var res = new HashSet<string>();
        var queue = new Queue<string>();
        queue.Enqueue(faseId);
        while (queue.Count > 0)
        {
            var id = queue.Dequeue();
            foreach (var f in p.Fases.Where(x => x.BaseFaseId == id && x.Id != faseId))
                if (res.Add(f.Id)) queue.Enqueue(f.Id);
        }
        return res;
    }

    /// <summary>A fase e as fases de onde ela parte (a sua linha do tempo até aqui).</summary>
    public static HashSet<string> Lineage(ParcelProject p, string faseId)
    {
        var res = new HashSet<string>();
        var f = p.FindFase(faseId);
        while (f is not null && res.Add(f.Id)) f = f.BaseFaseId.Length > 0 ? p.FindFase(f.BaseFaseId) : null;
        if (res.Count == 0) res.Add(faseId);
        return res;
    }

    /// <summary>Contornos dos lotes que só existem depois da fase (fases posteriores), e os da fase e das anteriores.</summary>
    public static (List<Region> Later, List<Region> Own) Split(ParcelProject p, string faseId)
    {
        var later = Descendants(p, faseId);
        var own = Lineage(p, faseId);
        return (Regions(p.Lots.Where(l => later.Contains(l.FaseId))), Regions(p.Lots.Where(l => own.Contains(l.FaseId))));
    }

    /// <summary>
    /// Linha (pontos de amostra) que é divisa só de lotes de fases posteriores: ainda não existe na fase – fica oculta.
    /// Linhas comuns (a divisa da fase que continua nas posteriores) ficam.
    /// </summary>
    public static bool OnlyLater(IReadOnlyList<Vec2> samples, IReadOnlyList<Region> later, IReadOnlyList<Region> own) =>
        later.Count > 0 && OnBoundary(samples, later) && !OnBoundary(samples, own);

    /// <summary>Linha que era divisa só dos lotes removidos (fase excluída) e de nenhum lote que continua no projeto.</summary>
    public static bool Orphan(IReadOnlyList<Vec2> samples, IReadOnlyList<Region> removed, IReadOnlyList<Region> remaining) =>
        removed.Count > 0 && OnBoundary(samples, removed) && !OnBoundary(samples, remaining);

    /// <summary>Todos os pontos da linha estão sobre a divisa de algum dos lotes?</summary>
    public static bool OnBoundary(IReadOnlyList<Vec2> samples, IReadOnlyList<Region> regions) =>
        samples.All(p => regions.Any(r => r.AllRings().Any(ring => ring.Edges.Any(e => e.Bounds.Expand(Tol).Contains(p) && e.DistanceTo(p) <= Tol))));

    public static List<Region> Regions(IEnumerable<LotRecord> lots)
    {
        var res = new List<Region>();
        foreach (var l in lots) { try { res.Add(l.ToRegion()); } catch { } }
        return res;
    }
}
