using GeoPoint.Core.Memorial;
using GeoPoint.Core.Model;

namespace GeoPoint.Core.Calc;

/// <summary>Rótulo do lote (o mesmo na vista do Revit, nas pranchas e nas prévias).</summary>
public static class LotLabels
{
    /// <summary>
    /// Identificação (Lote X – Quadra Y); proprietário; matrícula; área; perímetro (sem CPF). Cada parte pode ser desligada
    /// (ex.: só o proprietário, sem o número do lote). A primeira linha sai em negrito.
    /// </summary>
    public static string Text(LotReport rep, ParcelProject project, ValueFormatter fmt, bool owner = true, bool matricula = true, bool perimeter = true,
        bool name = true, bool area = true)
    {
        var lot = rep.Lot;
        var lines = new List<string>();
        if (name) lines.Add(lot.IsRemanescente ? lot.DisplayName.ToUpperInvariant() : lot.DisplayName);
        if (owner)
        {
            string o = project.EffectiveOwner(lot);
            if (!string.IsNullOrWhiteSpace(o)) lines.Add(o.Trim().ToUpperInvariant());
        }
        if (matricula)
        {
            string m = project.EffectiveMatricula(lot);
            if (!string.IsNullOrWhiteSpace(m)) lines.Add("MATRÍCULA: " + m.Trim());
        }
        if (area) lines.Add("ÁREA = " + fmt.Area(rep.AreaLocal));
        if (perimeter) lines.Add("PERÍMETRO = " + fmt.Distance(rep.PerimeterLocal));
        // Tudo desligado: fica a identificação (o lote precisa de algum rótulo).
        if (lines.Count == 0) lines.Add(lot.DisplayName);
        return string.Join("\n", lines);
    }
}
