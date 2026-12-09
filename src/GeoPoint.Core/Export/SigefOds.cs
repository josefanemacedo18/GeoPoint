using System.Globalization;
using GeoPoint.Core.Calc;
using GeoPoint.Core.Model;
using GeoPoint.Core.Office;
using GeoPoint.Core.Processes;

namespace GeoPoint.Core.Export;

public sealed class SigefResult
{
    public byte[] Bytes { get; init; } = Array.Empty<byte>();
    public List<string> Warnings { get; } = new();
}

/// <summary>
/// Planilha eletrônica de dados georreferenciados do SIGEF (.ods), no leiaute da planilha modelo do INCRA (versão 1.4): aba
/// "identificacao" (serviço, detentor e área) e uma aba "perimetro_N" por parcela/anel, com vértice, longitude, σ, latitude, σ,
/// altura, σ, método de posicionamento, tipo de limite, CNS, matrícula e descritivo do confrontante. Coordenadas geodésicas SIRGAS 2000
/// em graus, minutos e segundos (3 casas), sigmas e altura com 2 casas, vértices no sentido horário.
/// </summary>
public static class SigefOds
{
    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>"48 30 12,345 W" / "23 05 01,000 S".</summary>
    public static string Dms(double deg, bool isLon, int secDecimals = 3)
    {
        string hemi = isLon ? (deg < 0 ? "W" : "E") : (deg < 0 ? "S" : "N");
        double v = Math.Abs(deg);
        int d = (int)Math.Floor(v);
        double mf = (v - d) * 60;
        int m = (int)Math.Floor(mf);
        double s = Math.Round((mf - m) * 60, secDecimals, MidpointRounding.AwayFromZero);
        if (s >= 60) { s = 0; m++; }
        if (m >= 60) { m = 0; d++; }
        string sec = s.ToString("00." + new string('0', secDecimals), Pt);
        return $"{d:00} {m:00} {sec} {hemi}";
    }

    private static string N2(double v) => v.ToString("0.00", Pt);

    public static SigefResult Build(ProjectContext ctx, IReadOnlyList<LotRecord> lots)
    {
        if (lots.Count == 0) throw new InvalidOperationException("Escolha pelo menos um lote/gleba.");
        if (!ctx.Coords.HasGeoreference) throw new InvalidOperationException("O projeto não tem ponto de referência: não há coordenadas geodésicas SIRGAS 2000 para o SIGEF.");
        var p = ctx.Project;
        var g = p.Info.Georref ?? new GeorefInfo();
        var warnings = new List<string>();
        var main = lots[0];

        var id = new OdsSheet("identificacao");
        id.ColumnWidthsCm.AddRange(new[] { 6.5, 9.0 });
        id.Set(1, 1, "Identificação do Serviço de Georreferenciamento", true);
        id.Set(2, 1, "Natureza do serviço:"); id.Set(2, 2, string.IsNullOrWhiteSpace(g.NaturezaServico) ? "Particular" : g.NaturezaServico);
        id.Set(4, 1, "Identificação do Detentor", true);
        bool pj = string.Equals(g.TipoPessoa, "Jurídica", StringComparison.OrdinalIgnoreCase);
        id.Set(5, 1, "Tipo pessoa:"); id.Set(5, 2, pj ? "Jurídica" : "Física");
        var owners = Owners.ForEdit(main.Proprietarios, main.Proprietario, main.Documento);
        var first = owners.FirstOrDefault();
        id.Set(6, 1, "Nome:"); id.Set(6, 2, first?.Nome ?? "");
        id.Set(7, 1, pj ? "CNPJ:" : "CPF:"); id.Set(7, 2, first?.Documento ?? "");
        if (owners.Count > 1) warnings.Add($"O imóvel tem {owners.Count} proprietários: a planilha leva o primeiro ({first?.Nome}); os demais são informados no requerimento do SIGEF.");
        if (first is null) warnings.Add("Detentor (proprietário) não informado no lote.");
        id.Set(9, 1, "Identificação da Área", true);
        id.Set(10, 1, "Denominação:"); id.Set(10, 2, string.IsNullOrWhiteSpace(p.Info.Denominacao) ? main.DisplayName : p.Info.Denominacao);
        id.Set(11, 1, "Situação:"); id.Set(11, 2, string.IsNullOrWhiteSpace(g.Situacao) ? "Imóvel Registrado" : g.Situacao);
        id.Set(12, 1, "Natureza da área:"); id.Set(12, 2, string.IsNullOrWhiteSpace(g.NaturezaArea) ? "Particular" : g.NaturezaArea);
        id.Set(13, 1, "Código do Imóvel(SNCR/INCRA):"); id.Set(13, 2, g.CodigoSncr);
        id.Set(14, 1, "Código do cartório (CNS):"); id.Set(14, 2, g.Cns);
        id.Set(15, 1, "Matrícula:"); id.Set(15, 2, string.Join(", ", lots.Select(l => p.EffectiveMatricula(l)).Where(x => x.Length > 0).Distinct()));
        id.Set(16, 1, "Município(s):");
        id.Set(16, 2, string.IsNullOrWhiteSpace(p.Info.Municipio) ? "" : p.Info.Municipio.Trim() + (string.IsNullOrWhiteSpace(p.Info.UF) ? "" : "-" + p.Info.UF.Trim().ToUpperInvariant()));
        if (string.IsNullOrWhiteSpace(p.Info.Municipio) || string.IsNullOrWhiteSpace(p.Info.UF)) warnings.Add("Município/UF não informados (Dados do imóvel).");

        var sheets = new List<OdsSheet> { id };
        int parcela = 0;
        foreach (var lot in lots)
        {
            parcela++;
            var rep = ctx.Report(lot);
            if (rep.Segments.Any(s => s.IsArc))
                warnings.Add($"{lot.DisplayName}: o SIGEF só aceita segmentos retos – os arcos entram pelas cordas; densifique o arco com vértices tipo V se precisar.");
            var sheet = Perimeter(ctx, lot, rep, parcela, "Externo", Marcos.Lines(ctx, lot), g, warnings);
            sheets.Add(sheet);
            if (lot.Holes.Count > 0)
                warnings.Add($"{lot.DisplayName}: os vazios internos (lado Interno) não são exportados automaticamente – cadastre-os como aba separada no SIGEF.");
        }
        foreach (var l in lots)
            foreach (var m in Marcos.Lines(ctx, l))
                foreach (var w in Marcos.Check(m, requireSigef: true)) warnings.Add($"{l.DisplayName} – {w}");
        return Finish(sheets, warnings);
    }

    private static SigefResult Finish(List<OdsSheet> sheets, List<string> warnings)
    {
        var r = new SigefResult { Bytes = OdsWriter.Build(sheets) };
        r.Warnings.AddRange(warnings.Distinct());
        return r;
    }

    private static OdsSheet Perimeter(ProjectContext ctx, LotRecord lot, LotReport rep, int parcela, string lado, List<MarcoLine> marcos, GeorefInfo g, List<string> warnings)
    {
        var p = ctx.Project;
        var sh = new OdsSheet($"perimetro_{parcela}");
        sh.ColumnWidthsCm.AddRange(new[] { 3.2, 3.6, 1.8, 3.6, 1.8, 1.8, 1.8, 2.4, 1.8, 1.8, 2.2, 6.0 });
        sh.Set(1, 1, "Tabela de Perímetro", true);
        sh.Set(3, 1, "Denominação:"); sh.Set(3, 2, lot.DisplayName);
        sh.Set(4, 1, "Parcela número:"); sh.Set(4, 2, parcela.ToString("000"));
        sh.Set(5, 1, "Lado:"); sh.Set(5, 2, lado);
        sh.Set(7, 1, "Sistema de referência SIRGAS2000");
        sh.Set(9, 1, "Tipo de Coordenada:"); sh.Set(9, 2, "Geográfica");
        var zone = rep.Zone ?? ctx.Coords.AutoZone;
        sh.Set(9, 3, "Meridiano Central (°):"); sh.Set(9, 4, zone is { } z ? z.CentralMeridianDeg.ToString("0", Pt) : "");
        sh.Set(9, 5, "Hemisfério:"); sh.Set(9, 6, zone is { } z2 && !z2.South ? "Norte" : "Sul");
        sh.Set(10, 10, "Confrontante", true);
        string[] head = { "Vértice", "E/Long", "Sigma long", "N/Lat", "Sigma lat", "h", "Sigma h", "Método Posicionamento", "Tipo Limite", "CNS", "Matrícula", "Descritivo" };
        for (int c = 0; c < head.Length; c++) sh.Set(11, c + 1, head[c], true);

        // Sentido horário: o SIGEF pede os vértices em ordem horária. Cada linha = vértice + a divisa que sai dele.
        int n = rep.Vertices.Count;
        var order = new List<(VertexReport V, SegmentReport S)>();
        for (int i = 0; i < n; i++) order.Add((rep.Vertices[i], rep.Segments[i]));
        if (!rep.Clockwise)
        {
            order.Clear();
            // Percurso invertido: do vértice i volta pela divisa que chegava nele (i-1).
            for (int i = 0; i < n; i++)
            {
                int k = (n - i) % n;
                order.Add((rep.Vertices[k], rep.Segments[(k - 1 + n) % n]));
            }
        }
        double refH = ctx.Project.Reference.Height;
        int row = 12;
        foreach (var (v, s) in order)
        {
            var m = marcos.FirstOrDefault(x => x.Vertex == v);
            var mk = m?.Marco;
            var geo = v.Geo ?? ctx.Coords.ToGeodetic(v.Internal);
            if (geo is null) { warnings.Add($"{lot.DisplayName}: {v.Name} sem coordenada geodésica."); continue; }
            double h = v.Elevation ?? (g.UsarAltitudeReferencia ? refH : 0);
            if (v.Elevation is null && h == 0) warnings.Add($"{lot.DisplayName}: {v.Name} sem altura (h).");
            var info = s.Info;
            string cns = info?.ConfrontanteCns ?? "", mat = info?.ConfrontanteMatricula ?? "";
            var nb = p.FindLot(s.ConfrontanteLotId);
            if (nb is not null)
            {
                if (mat.Length == 0) mat = p.EffectiveMatricula(nb);
                if (cns.Length == 0 && mat.Length > 0) cns = g.Cns;
            }
            string desc = (s.Confrontante ?? "").Trim();
            if (desc.Length == 0) warnings.Add($"{lot.DisplayName}: divisa {s.From.Name}–{s.To.Name} sem confrontante (descritivo).");
            sh.Set(row, 1, m?.Codigo ?? v.Name);
            sh.Set(row, 2, Dms(geo.Value.LonDeg, true));
            sh.Set(row, 3, mk?.SigmaE is double se ? N2(se) : "");
            sh.Set(row, 4, Dms(geo.Value.LatDeg, false));
            sh.Set(row, 5, mk?.SigmaN is double sn ? N2(sn) : "");
            sh.Set(row, 6, N2(h));
            sh.Set(row, 7, mk?.SigmaH is double sz ? N2(sz) : "");
            sh.Set(row, 8, mk?.Metodo ?? "");
            sh.Set(row, 9, info?.TipoLimite ?? "");
            sh.Set(row, 10, cns);
            sh.Set(row, 11, mat);
            sh.Set(row, 12, desc);
            row++;
        }
        return sh;
    }
}
