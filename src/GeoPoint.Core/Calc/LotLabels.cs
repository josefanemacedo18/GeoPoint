using GeoPoint.Core.Memorial;
using GeoPoint.Core.Model;

namespace GeoPoint.Core.Calc;

/// <summary>Rótulo do lote (o mesmo na vista do Revit, nas pranchas e nas prévias).</summary>
public static class LotLabels
{
    /// <summary>Trecho mais curto que isto (5 cm) é erro de desenho: fica sem cota e vira pendência na conferência.</summary>
    public const double TinySegmentM = 0.05;

    /// <summary>Lado mais curto que isto (50 cm) gera um aviso na conferência antes de emitir (pode ser real: você decide).</summary>
    public const double ShortSideM = 0.50;

    /// <summary>
    /// Partes do rótulo nas pranchas: as escolhidas na janela de Pranchas; numa prancha de vários lotes do mesmo proprietário, o nome
    /// dele não se repete em cada lote (já está no carimbo).
    /// </summary>
    public static (bool Name, bool Owner, bool Matricula, bool Area, bool Perimeter) SheetParts(Settings.SheetSettings st, ParcelProject p, IReadOnlyList<LotRecord>? lots)
    {
        bool owner = st.RotuloProprietario;
        if (owner && lots is { Count: > 1 })
        {
            var owners = lots.Select(p.EffectiveOwner).ToList();
            if (owners.All(o => o.Length > 0) && owners.Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1) owner = false;
        }
        // Prancha de vários lotes com o quadro de áreas: matrícula e perímetro ficam no quadro (uma linha por lote), e o desenho
        // fica só com a identificação e a área – nada se perde e o mapa não fica carregado.
        bool general = lots is { Count: > 1 } && st.Quadro;
        return (st.RotuloLote, owner, st.RotuloMatricula && !general, st.RotuloArea, st.RotuloPerimetro && !general);
    }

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
        if (area) lines.Add("ÁREA = " + fmt.Area(rep.AreaShown));
        if (perimeter) lines.Add("PERÍMETRO = " + fmt.Distance(rep.PerimeterShown));
        // Tudo desligado: fica a identificação (o lote precisa de algum rótulo).
        if (lines.Count == 0) lines.Add(lot.DisplayName);
        return string.Join("\n", lines);
    }
}
