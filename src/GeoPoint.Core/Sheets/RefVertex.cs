using GeoPoint.Core.Calc;
using GeoPoint.Core.Geometry;
using GeoPoint.Core.Model;

namespace GeoPoint.Core.Sheets;

/// <summary>
/// Vértice cuja coordenada aparece na chamada da prancha (e nas anotações): o escolhido para o lote; senão o vértice onde a
/// coordenada foi digitada no Definir Referência (assim o texto da prancha é exatamente o digitado/copiado do Google Earth);
/// senão o primeiro vértice (P-01).
/// </summary>
public static class RefVertex
{
    /// <summary>Distância máxima para o ponto de referência ser "o vértice" (o clique usa o snap do Revit).</summary>
    public const double AnchorTolerance = 0.01;

    public static VertexReport? Pick(LotReport rep, ProjectContext ctx)
    {
        if (rep.Vertices.Count == 0) return null;
        var lot = rep.Lot;
        if (lot.RefX is double rx && lot.RefY is double ry)
        {
            var want = new Vec2(rx, ry);
            var near = rep.Vertices.OrderBy(x => x.Internal.DistanceTo(want)).First();
            if (near.Internal.DistanceTo(want) <= 0.05) return near;
        }
        return AnchorVertex(rep, ctx) ?? rep.Vertices[0];
    }

    /// <summary>O vértice do lote onde está o ponto de referência (a coordenada digitada), ou null.</summary>
    public static VertexReport? AnchorVertex(LotReport rep, ProjectContext ctx)
    {
        if (!ctx.Coords.HasGeoreference) return null;
        var a = ctx.Coords.Anchor;
        var v = rep.Vertices.OrderBy(x => x.Internal.DistanceTo(a)).FirstOrDefault();
        return v is not null && v.Internal.DistanceTo(a) <= AnchorTolerance ? v : null;
    }

    /// <summary>
    /// Conferência do ponto de referência: ele precisa estar num vértice de algum lote. Se não estiver (clique fora do vértice, ou as
    /// linhas foram movidas depois de Definir Referência), todas as coordenadas ficam deslocadas: volta a mensagem para a pendência.
    /// </summary>
    public static string? CheckAnchor(ProjectContext ctx)
    {
        if (!ctx.Coords.HasGeoreference) return null;
        var a = ctx.Coords.Anchor;
        double best = double.MaxValue;
        string bestName = "";
        foreach (var lot in ctx.Project.PhaseLots.Where(l => l.Status == LotStatus.Ativo))
        {
            LotReport r;
            try { r = ctx.Report(lot); } catch { continue; }
            foreach (var v in r.Vertices)
            {
                double d = v.Internal.DistanceTo(a);
                if (d < best) { best = d; bestName = $"{v.Name} de {lot.DisplayName}"; }
            }
        }
        if (best <= AnchorTolerance || best == double.MaxValue) return null;
        string input = string.IsNullOrWhiteSpace(ctx.Project.Reference.InputText) ? "" : $" ({ctx.Project.Reference.InputText.Trim()})";
        return $"O ponto da coordenada de referência{input} não está em nenhum vértice: o mais próximo é o {bestName}, a {best:0.00} m. " +
               "As linhas foram movidas depois de 'Definir Referência', ou o clique não pegou o vértice? Todas as coordenadas ficam deslocadas: " +
               "use 'Definir Referência' de novo, clicando no vértice (com o snap) cuja coordenada você copiou.";
    }
}
