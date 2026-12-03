using GeoPoint.Core.Calc;
using GeoPoint.Core.Geodesy;
using GeoPoint.Core.Memorial;
using GeoPoint.Core.Model;
using GeoPoint.Core.Settings;

namespace GeoPoint.Core.Sheets;

/// <summary>Tabela desenhada na prancha (coordenadas dos vértices ou quadro de lotes), com medidas no papel (mm).</summary>
public sealed class SheetTable
{
    public List<string> TitleLines { get; } = new();
    public string[] Header { get; set; } = Array.Empty<string>();
    public List<string[]> Rows { get; } = new();
    public HashSet<int> BoldRows { get; } = new();
    public double TextMm { get; set; }
    public double TitleMm { get; set; }
    public double[] ColWidths { get; set; } = Array.Empty<double>();
    public double RowH => TextMm * 2.3;
    public double TitleLineH => TitleMm * 1.7;
    /// <summary>Letra das linhas do título depois da primeira (sistema de coordenadas).</summary>
    public double NoteMm => Math.Max(1.2, TextMm * 0.92);
    public double Width => ColWidths.Sum();
    public double Height => TitleLines.Count * TitleLineH + 1.2 + RowH * (Rows.Count + 1);

    /// <summary>Calcula as larguras das colunas pelo texto mais largo de cada uma.</summary>
    public SheetTable Measure()
    {
        int n = Header.Length;
        var w = new double[n];
        for (int c = 0; c < n; c++)
        {
            double m = AnnotationPlanner.TextWidth(Header[c], TextMm, true);
            foreach (var r in Rows) if (c < r.Length) m = Math.Max(m, AnnotationPlanner.TextWidth(r[c], TextMm));
            w[c] = m + 3.2;
        }
        double titleW = TitleLines.Select((t, i) => AnnotationPlanner.TextWidth(t, i == 0 ? TitleMm : NoteMm, i == 0)).DefaultIfEmpty(0).Max() + 4;
        double sum = w.Sum();
        if (titleW > sum) for (int c = 0; c < n; c++) w[c] += (titleW - sum) / n;
        ColWidths = w;
        return this;
    }

    /// <summary>Reduz o texto (até <paramref name="minMm"/>) para caber no espaço; devolve false se não couber.</summary>
    public bool FitInto(double maxW, double maxH, double minMm = 1.3)
    {
        Measure();
        while ((Width > maxW || Height > maxH) && TextMm > minMm + 1e-9)
        {
            TextMm = Math.Round(TextMm - 0.1, 2);
            TitleMm = Math.Max(minMm, Math.Round(TitleMm - 0.1, 2));
            Measure();
        }
        return Width <= maxW + 1e-9 && Height <= maxH + 1e-9;
    }

    /// <summary>
    /// Tabela de coordenadas dos vértices: vértice (estação), vante (o próximo vértice: o lado que o azimute e a distância medem),
    /// azimute, distância e as duas coordenadas do vértice. Os nomes são os mesmos da planta (P-01, P-02…).
    /// </summary>
    public static SheetTable Coordinates(LotReport rep, ProjectContext ctx, ValueFormatter fmt, CrsDef def, SheetTextStyles st)
    {
        var (ta, tb) = fmt.ColumnTitles(def);
        bool geo = def.Kind == CrsKind.Geographic;
        var t = new SheetTable
        {
            Header = new[] { "Vértice", "Vante", fmt.F.AngleStyle == AngleStyle.Rumo ? "Rumo" : "Azimute", "Dist. (m)", geo ? "Latitude" : ta, geo ? "Longitude" : tb },
            TextMm = st.TabelaMm, TitleMm = st.TabelaMm,
        };
        // Título numa linha e o sistema numa linha só, menor (antes eram três linhas de título).
        t.TitleLines.Add("QUADRO DE COORDENADAS" + (rep.Lot.DisplayName.Length > 0 ? " – " + rep.Lot.DisplayName.ToUpperInvariant() : ""));
        if (ctx.Coords.HasGeoreference)
        {
            var z = ctx.Coords.ResolveZone(def);
            string proj = def.Kind switch
            {
                CrsKind.Utm => $"UTM zona {z.Number} {UtmZone.LatitudeBand(ctx.Coords.Origin.LatDeg)} ({(z.South ? "sul" : "norte")})",
                CrsKind.Geographic => "coordenadas geográficas",
                CrsKind.LocalTopographic => "plano topográfico local",
                CrsKind.CustomTm => def.CustomName,
                _ => "",
            };
            string epsg = SheetTexts.Epsg(def, z);
            t.TitleLines.Add(string.Join("  •  ", new[] { Datum.Get(def.Datum).Name, proj, epsg }.Where(x => x.Length > 0)));
        }
        else t.TitleLines.Add("coordenadas locais do projeto (sem georreferência)");
        for (int i = 0; i < rep.Vertices.Count; i++)
        {
            var v = rep.Vertices[i];
            var s = rep.Segments[i];
            var c = ctx.Coords.ToCrs(v.Internal, ctx.Coords.HasGeoreference ? def : CrsDef.ProjectLocalDef());
            var (a, b) = c is { } cc ? fmt.Columns(cc, ctx.Coords.HasGeoreference ? def : CrsDef.ProjectLocalDef()) : ("–", "–");
            string dist = s.IsArc ? $"{fmt.DistanceValue(s.LengthHorizontal)} (R={fmt.DistanceValue(s.Radius ?? 0)})" : fmt.DistanceValue(s.LengthHorizontal);
            t.Rows.Add(new[] { v.Name, s.To.Name, fmt.Angle(s.AzimuthTrue), dist, a, b });
        }
        // MGRS: uma coluna de coordenada só.
        if (tb.Length == 0 && def.Kind == CrsKind.Utm && ctx.Coords.HasGeoreference)
        {
            t.Header = t.Header.Take(5).ToArray();
            for (int i = 0; i < t.Rows.Count; i++) t.Rows[i] = t.Rows[i].Take(5).ToArray();
        }
        return t.Measure();
    }

    /// <summary>Quadro de lotes (pranchas com vários lotes).</summary>
    public static SheetTable Lots(IReadOnlyList<LotRecord> lots, ProjectContext ctx, ValueFormatter fmt, SheetTextStyles st)
    {
        // Matrícula no quadro quando algum lote tem (nas pranchas de vários lotes ela sai do rótulo do desenho e fica aqui).
        bool mat = lots.Any(l => ctx.Project.EffectiveMatricula(l).Length > 0);
        var t = new SheetTable
        {
            Header = mat ? new[] { "Lote", "Matrícula", "Área (m²)", "Perímetro (m)", "Proprietário" } : new[] { "Lote", "Área (m²)", "Perímetro (m)", "Proprietário" },
            TextMm = st.TabelaMm, TitleMm = st.TabelaMm,
        };
        t.TitleLines.Add("QUADRO DE ÁREAS");
        double total = 0;
        foreach (var l in ProjectContext.SortLots(lots))
        {
            LotReport? r = null;
            try { r = ctx.Report(l); } catch { }
            total += r?.AreaLocal ?? 0;
            string owner = ctx.Project.EffectiveOwner(l);
            if (owner.Length > 40) owner = owner[..39] + "…";
            if (l.IsRemanescente) t.BoldRows.Add(t.Rows.Count);
            string area = r is null ? "–" : fmt.Number(r.AreaLocal, fmt.F.AreaDecimals), per = r is null ? "–" : fmt.DistanceValue(r.PerimeterLocal);
            string m = ctx.Project.EffectiveMatricula(l);
            t.Rows.Add(mat ? new[] { l.DisplayName, m.Length > 0 ? m : "–", area, per, owner } : new[] { l.DisplayName, area, per, owner });
        }
        t.BoldRows.Add(t.Rows.Count);
        string tot = fmt.Number(total, fmt.F.AreaDecimals);
        t.Rows.Add(mat ? new[] { "TOTAL", "", tot, "", "" } : new[] { "TOTAL", tot, "", "" });
        return t.Measure();
    }
}
