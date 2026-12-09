using System.IO.Compression;
using System.Text;
using GeoPoint.Core.Calc;
using GeoPoint.Core.Model;
using GeoPoint.Core.Office;
using GeoPoint.Core.Topology;
using GeoPoint.Core.Urban;
using GeoPoint.Core.Memorial;
using GeoPoint.Core.Export;

namespace GeoPoint.Core.Processes;

/// <summary>Planilha do processo: marcos, comparativo, frações ideais, ocupantes (CRF), documentos, cadeia, reloteamento e registro.</summary>
public static class ProcessExcel
{
    private static string D(DateTime? d) => d is DateTime x ? x.ToString("dd/MM/yyyy") : "";

    public static byte[] Build(ProjectContext ctx, IReadOnlyList<LotRecord> lots, DateTime today)
    {
        var p = ctx.Project;
        var sheets = new List<XlSheet>();
        var def = ProcessMigration.Current(p);
        var pr = p.Processo;

        // Documentos (lista de conferência).
        if (def is not null)
        {
            var d = new XlSheet("Documentos") { AutoFilter = false };
            d.AddHeader("Nº", "Documento", "Órgão", "Conferido", "Data", "Observação");
            int k = 1;
            foreach (var it in def.Documentos)
            {
                ChecklistState? st = null;
                pr?.Checklist.TryGetValue(it.Key, out st);
                d.AddRow(new XlCell(k++, XlStyle.Int), it.Texto, it.Onde, st is { Feito: true } ? "sim" : "não", D(st?.Data), st?.Observacao ?? "");
            }
            d.ColumnWidths.AddRange(new double[] { 5, 70, 28, 11, 12, 40 });
            sheets.Add(d);
        }

        // Marcos.
        var m = new XlSheet("Marcos");
        m.AddHeader("Lote", "Vértice", "Código", "Tipo", "Método", "Limites", "Latitude", "Longitude", "h (m)", "σ long (m)", "σ lat (m)", "σP (m)", "σ h (m)", "Marco", "Situação", "Verificação");
        foreach (var l in lots)
            foreach (var ml in Marcos.Lines(ctx, l))
            {
                var mk = ml.Marco;
                var g = ml.Vertex.Geo;
                m.AddRow(l.DisplayName, ml.Vertex.Name, mk?.Codigo ?? "", mk?.Tipo ?? "", mk?.Metodo ?? "", string.Join(", ", ml.Limites),
                    g is { } a ? Export.SigefOds.Dms(a.LatDeg, false) : "", g is { } b ? Export.SigefOds.Dms(b.LonDeg, true) : "",
                    ml.Vertex.Elevation is double h ? new XlCell(h) : null, mk?.SigmaE is double se ? new XlCell(se) : null, mk?.SigmaN is double sn ? new XlCell(sn) : null,
                    ml.SigmaP is double sp ? new XlCell(sp, XlStyle.Num3) : null, mk?.SigmaH is double sh ? new XlCell(sh) : null, mk?.Descricao ?? "",
                    mk?.Situacao.ToString() ?? "", string.Join(" | ", Marcos.Check(ml, def?.Has(ProcFeature.Sigef) == true)));
            }
        m.ColumnWidths.AddRange(new double[] { 18, 9, 16, 6, 8, 12, 18, 18, 9, 10, 10, 9, 9, 22, 12, 60 });
        sheets.Add(m);

        // Comparativo (retificação).
        if (def?.Has(ProcFeature.Titulo) == true)
        {
            var c = new XlSheet("Comparativo título");
            c.AddHeader("Lote", "Medida", "Título", "Levantamento", "Diferença", "Variação (%)", "Situação");
            foreach (var l in lots)
            {
                var rr = Retificacao.Analyze(ctx, l, pr?.AnuenciaSoDivisasAfetadas ?? true);
                foreach (var x in rr.Linhas)
                    c.AddRow(l.DisplayName, x.Medida, x.Titulo is double tv ? new XlCell(tv) : null, x.SemLevantamento ? null : new XlCell(x.Levantado),
                        x.Diferenca is double df ? new XlCell(df) : null, x.Percentual is double pc ? new XlCell(pc) : null,
                        x.Situacao);
                c.AddRow(l.DisplayName, "Anuência de", string.Join("; ", rr.Afetados.Select(g => g.Nome)));
            }
            c.ColumnWidths.AddRange(new double[] { 18, 18, 14, 14, 12, 12, 16 });
            sheets.Add(c);
        }

        // Frações ideais.
        foreach (var cd in p.Condominios.Where(x => x.FaseId == p.Fase.Id))
        {
            var r = Condominio.Compute(ctx, cd);
            var f = new XlSheet("Frações " + cd.Denominacao);
            f.AddHeader("Unidade", "Bloco", "Pavimento", "Destinação", "Área privativa (m²)", "Área comum (m²)", "Área real total (m²)", "Uso exclusivo (m²)", "Fração ideal", "Quota de terreno (m²)");
            foreach (var u in r.Unidades)
                f.AddRow(u.Nome, u.Bloco, u.Pavimento, u.Destinacao, new XlCell(u.AreaPrivativa), new XlCell(u.AreaComum), new XlCell(u.AreaRealTotal),
                    new XlCell(u.AreaUsoExclusivo), new XlCell(u.Fracao, XlStyle.Num8), new XlCell(u.QuotaTerreno));
            f.AddRow(new XlCell("Total", XlStyle.Bold), "", "", "", new XlCell(r.TotalPrivativa), new XlCell(r.TotalComum), new XlCell(r.TotalPrivativa + r.TotalComum), null,
                new XlCell(r.SomaFracoes, XlStyle.Num8), new XlCell(r.Unidades.Sum(u => u.QuotaTerreno)));
            foreach (var pb in r.Problemas) f.AddRow(new XlCell("Verificar: " + pb, XlStyle.Bold));
            f.ColumnWidths.AddRange(new double[] { 16, 10, 12, 16, 16, 14, 16, 14, 14, 16 });
            sheets.Add(f);
        }

        // Ocupantes (REURB / CRF).
        if (def?.Has(ProcFeature.Reurb) == true || lots.Any(l => (l.Ocupantes?.Count ?? 0) > 0))
        {
            var o = new XlSheet("Ocupantes (CRF)");
            o.AddHeader("Unidade", "Quadra", "Área (m²)", "Ocupante", "CPF", "Nacionalidade", "Estado civil", "Profissão", "Cônjuge/companheiro(a)", "CPF do cônjuge", "Início da posse", "Uso", "Matrícula");
            foreach (var l in lots.Where(l => LotUseInfo.IsBuildable(l.Uso)))
            {
                double area = ctx.Report(l).AreaShown;
                var occ = (l.Ocupantes ?? new()).Where(x => !string.IsNullOrWhiteSpace(x.Nome)).ToList();
                if (occ.Count == 0) o.AddRow(l.DisplayName, l.Quadra, new XlCell(area), "(sem ocupante)");
                foreach (var x in occ)
                    o.AddRow(l.DisplayName, l.Quadra, new XlCell(area), x.Nome, x.Documento, x.Nacionalidade, x.EstadoCivil, x.Profissao, x.Conjuge, x.ConjugeDocumento, D(x.InicioPosse), x.Uso, p.EffectiveMatricula(l));
            }
            o.ColumnWidths.AddRange(new double[] { 18, 8, 11, 30, 16, 14, 14, 16, 30, 16, 14, 12, 12 });
            sheets.Add(o);
        }

        // Validade de documentos.
        var v = new XlSheet("Validade");
        v.AddHeader("Lote", "Documento", "Número", "Emissão", "Validade", "Dias restantes", "Situação");
        foreach (var l in lots)
            foreach (var c in l.Certidoes ?? new())
            {
                int? days = c.Validade is DateTime vv ? (int)Math.Floor((vv.Date - today.Date).TotalDays) : null;
                v.AddRow(l.DisplayName, c.Tipo, c.Numero, D(c.Emissao), D(c.Validade), days is int dd ? new XlCell(dd, XlStyle.Int) : null,
                    days is null ? "sem prazo" : days < 0 ? "VENCIDO" : days <= ctx.Settings.ValidityWarningDays ? "vence em breve" : "válido");
            }
        v.ColumnWidths.AddRange(new double[] { 18, 26, 16, 12, 12, 14, 14 });
        sheets.Add(v);

        // Cadeia de titularidade.
        var t = new XlSheet("Cadeia de titularidade");
        t.AddHeader("Lote", "Data", "Matrícula", "Ato", "Titular", "CPF/CNPJ", "Natureza");
        foreach (var l in lots)
            foreach (var e in (l.Cadeia ?? new()).OrderBy(e => e.Data ?? DateTime.MinValue))
                t.AddRow(l.DisplayName, D(e.Data), e.Matricula, e.Ato, e.Titular, e.Documento, e.Descricao);
        t.ColumnWidths.AddRange(new double[] { 18, 12, 12, 10, 30, 18, 30 });
        sheets.Add(t);

        // Reloteamento.
        if (def?.Has(ProcFeature.Fases) == true)
        {
            var rl = new XlSheet("Reloteamento");
            rl.AddHeader("Lote anterior", "Área anterior (m²)", "Situação", "Lote novo", "Área nova (m²)");
            foreach (var x in Reloteamento.Compare(p))
                rl.AddRow(x.Anterior?.DisplayName ?? "", x.AreaAnterior is double a ? new XlCell(a) : null, x.Situacao, x.Novo?.DisplayName ?? "", x.AreaNova is double b ? new XlCell(b) : null);
            rl.ColumnWidths.AddRange(new double[] { 22, 16, 12, 22, 16 });
            sheets.Add(rl);
        }

        // Registro de alterações (as 500 mais recentes).
        var au = new XlSheet("Registro de alterações");
        au.AddHeader("Data", "Usuário", "Ação", "Detalhes");
        foreach (var e in (p.Audit ?? new()).AsEnumerable().Reverse().Take(500))
            au.AddRow(e.Date.ToString("dd/MM/yyyy HH:mm"), e.User, e.Action, e.Details);
        au.ColumnWidths.AddRange(new double[] { 17, 16, 34, 70 });
        sheets.Add(au);

        return XlsxWriter.Build(sheets);
    }
}

/// <summary>Pacote do processo: todos os arquivos gerados numa pasta compactada (.zip) com um índice.</summary>
public static class ProcessPackage
{
    public sealed record Item(string Path, byte[] Bytes);

    /// <summary>Nome de arquivo seguro (sem caracteres proibidos no Windows).</summary>
    public static string SafeName(string name)
    {
        var bad = new HashSet<char>(Path.GetInvalidFileNameChars().Concat(new[] { '<', '>', ':', '"', '/', '\\', '|', '?', '*' }));
        var s = new string((name ?? "").Select(c => bad.Contains(c) || char.IsControl(c) ? '_' : c).ToArray()).Trim().TrimEnd('.');
        return s.Length == 0 ? "arquivo" : s.Length > 120 ? s[..120] : s;
    }

    /// <summary>Arquivos com nomes repetidos recebem (2), (3)…</summary>
    public static List<Item> Dedup(IEnumerable<Item> items)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var res = new List<Item>();
        foreach (var it in items)
        {
            string path = it.Path.Replace('\\', '/');
            string dir = path.Contains('/') ? path[..(path.LastIndexOf('/') + 1)] : "";
            string file = path[dir.Length..];
            string stem = Path.GetFileNameWithoutExtension(file), ext = Path.GetExtension(file);
            string cand = dir + SafeName(stem) + ext;
            for (int k = 2; !used.Add(cand); k++) cand = $"{dir}{SafeName(stem)} ({k}){ext}";
            res.Add(it with { Path = cand });
        }
        return res;
    }

    /// <summary>Texto do índice do pacote (LEIA-ME), com a orientação de assinatura digital.</summary>
    public static string Readme(string procedimento, IReadOnlyList<Item> items, IReadOnlyList<string> pendencias, DateTime when)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"PACOTE DO PROCESSO – {procedimento}");
        sb.AppendLine($"Gerado pelo GeoPoint em {when:dd/MM/yyyy HH:mm}.");
        sb.AppendLine();
        sb.AppendLine("ARQUIVOS");
        foreach (var it in items) sb.AppendLine("  • " + it.Path);
        sb.AppendLine();
        if (pendencias.Count > 0)
        {
            sb.AppendLine("PENDÊNCIAS ENCONTRADAS NA VERIFICAÇÃO");
            foreach (var x in pendencias.Take(100)) sb.AppendLine("  • " + x);
            sb.AppendLine();
        }
        sb.AppendLine("ASSINATURA DIGITAL");
        sb.AppendLine("  1. Abra cada .docx no Word, confira e salve como PDF (de preferência PDF/A).");
        sb.AppendLine("  2. Assine o PDF com certificado ICP-Brasil (A1 ou A3/token) no assinador de sua preferência,");
        sb.AppendLine("     ou com a assinatura gov.br (assinatura eletrônica avançada) quando o órgão aceitar.");
        sb.AppendLine("  3. Cartórios de registro de imóveis podem exigir assinatura qualificada (ICP-Brasil): confirme antes.");
        sb.AppendLine("  4. Confira a assinatura no validador oficial do ITI (validar.iti.gov.br).");
        sb.AppendLine();
        sb.AppendLine("As listas de documentos são de conferência: as exigências variam entre cartórios, prefeituras e o INCRA.");
        return sb.ToString();
    }

    public static byte[] Zip(IReadOnlyList<Item> items, string? readme = null)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            foreach (var it in Dedup(items))
            {
                var e = zip.CreateEntry(it.Path, CompressionLevel.Optimal);
                using var s = e.Open();
                s.Write(it.Bytes, 0, it.Bytes.Length);
            }
            if (readme is not null)
            {
                var e = zip.CreateEntry("LEIA-ME.txt", CompressionLevel.Optimal);
                using var s = e.Open();
                var b = new UTF8Encoding(true).GetBytes(readme.Replace("\n", "\r\n").Replace("\r\r\n", "\r\n"));
                s.Write(b, 0, b.Length);
            }
        }
        return ms.ToArray();
    }
}

/// <summary>Resultado da montagem do pacote do processo.</summary>
public sealed class PackageResult
{
    public List<ProcessPackage.Item> Items { get; } = new();
    /// <summary>Pendências da verificação e documentos que não puderam ser gerados (com o motivo).</summary>
    public List<string> Pendencias { get; } = new();
    public string Procedimento { get; init; } = "";
    public string Readme { get; set; } = "";
}

/// <summary>
/// Monta todos os documentos do procedimento da fase ativa: memoriais (com os quadros do procedimento), anuências (uma por
/// confrontante), documentos próprios (averbação, servidão, superfície, condomínio, descaracterização), planilhas (SIGEF e Excel)
/// e o relatório do processo. Cada documento que falhar vira pendência – o pacote sai com o resto.
/// </summary>
public static class ProcessPackageBuilder
{
    public static PackageResult Build(ProjectContext ctx, MemorialPhrases phrases, byte[]? template, IReadOnlyList<LotRecord> lots, DateTime date)
    {
        var p = ctx.Project;
        var def = ProcessMigration.Current(p);
        string nome = def?.Nome ?? (string.IsNullOrWhiteSpace(p.Situacao) ? "Processo" : p.Situacao);
        var res = new PackageResult { Procedimento = nome };
        if (lots.Count == 0) { res.Pendencias.Add("Nenhum lote escolhido."); return Finish(res, date); }
        var docs = new ProcessDocs(ctx, phrases);
        var gen = new MemorialGenerator(ctx, phrases);
        var pr = p.Processo;
        int n = 0;
        string Num(string name) => $"{++n:00} - {name}";
        void Try(string what, Action a)
        {
            try { a(); }
            catch (Exception ex) { res.Pendencias.Add($"{what}: não gerado – {ex.Message}"); }
        }
        void Add(string path, byte[] bytes) => res.Items.Add(new ProcessPackage.Item(path, bytes));
        bool has(ProcFeature f) => def?.Has(f) == true;

        // Memoriais.
        if (has(ProcFeature.Titulo))
        {
            foreach (var l in lots)
                Try($"Memorial de retificação – {l.DisplayName}", () => Add($"Memoriais/{Num("Memorial de retificação - " + l.DisplayName)}.docx", gen.Generate(docs.Retificacao(l, date), template)));
        }
        else if (has(ProcFeature.Georref))
        {
            Try("Memorial georreferenciado", () => Add($"Memoriais/{Num("Memorial descritivo georreferenciado")}.docx",
                gen.Generate(docs.Georref(lots, date, def!.Key == "demarcacao"), template)));
        }
        else if (has(ProcFeature.Aprovacao) || has(ProcFeature.ViasNovas) || has(ProcFeature.Reurb) || has(ProcFeature.AcessoControlado))
        {
            Try("Memorial do parcelamento", () => Add($"Memoriais/{Num("Memorial descritivo - " + nome)}.docx", gen.Generate(docs.Parcelamento(def!, date), template)));
        }
        else if (!has(ProcFeature.Condominio) && !has(ProcFeature.Servidao) && !has(ProcFeature.Superficie) && !has(ProcFeature.Averbacao) && !has(ProcFeature.Descaracterizacao))
        {
            foreach (var l in lots)
                Try($"Memorial – {l.DisplayName}", () => Add($"Memoriais/{Num("Memorial descritivo - " + l.DisplayName)}.docx",
                    gen.Generate(new MemorialRequest { Kind = MemorialKind.Lotes, Lots = new() { l }, Date = date, Subtitle = def?.Nome, IncludeMarcos = has(ProcFeature.Marcos) }, template)));
        }

        // Condomínio, servidão, superfície.
        if (has(ProcFeature.Condominio))
            foreach (var c in p.Condominios.Where(c => c.FaseId == p.Fase.Id))
            {
                if (c.Tipo == CondominioTipo.Edilicio)
                    Try($"Memorial do condomínio {c.Denominacao}", () => Add($"Memoriais/{Num("Memorial de incorporação - " + c.Denominacao)}.docx", gen.Generate(docs.CondominioEdilicio(c, date), template)));
                else
                    Try($"Memorial do condomínio {c.Denominacao}", () => Add($"Memoriais/{Num("Memorial do condomínio de lotes - " + c.Denominacao)}.docx", gen.Generate(docs.Parcelamento(def!, date), template)));
            }
        if (has(ProcFeature.Servidao))
        {
            var ss = p.Servidoes.Where(s => s.FaseId == p.Fase.Id).ToList();
            if (ss.Count == 0) res.Pendencias.Add("Servidão: cadastre a faixa (Processo › Servidão e superfície).");
            foreach (var s in ss)
            {
                string fx = p.FindLot(s.FaixaLotId)?.DisplayName ?? "faixa";
                Try($"Memorial da servidão {fx}", () => Add($"Memoriais/{Num("Memorial da servidão - " + fx)}.docx", gen.Generate(docs.Servidao(s, date), template)));
                Try($"Termo de servidão {fx}", () => Add($"Documentos/{Num("Escritura - minuta de servidão - " + fx)}.docx", docs.ServidaoTermo(s, date)));
            }
        }
        if (has(ProcFeature.Superficie))
        {
            var ss = p.Superficies.Where(s => s.FaseId == p.Fase.Id).ToList();
            if (ss.Count == 0) res.Pendencias.Add("Direito de superfície: cadastre o terreno (Processo › Servidão e superfície).");
            foreach (var s in ss)
            {
                string t = p.FindLot(s.LotId)?.DisplayName ?? "terreno";
                Try($"Direito de superfície {t}", () => Add($"Memoriais/{Num("Memorial do direito de superfície - " + t)}.docx", gen.Generate(docs.Superficie(s, date), template)));
            }
        }

        // Averbação e descaracterização (por lote).
        if (has(ProcFeature.Averbacao))
            foreach (var l in lots)
                Try($"Averbação – {l.DisplayName}", () => Add($"Documentos/{Num("Quadro de averbação - " + l.DisplayName)}.docx", docs.Averbacao(l, date)));
        if (has(ProcFeature.Descaracterizacao))
            foreach (var l in lots)
                Try($"Descaracterização – {l.DisplayName}", () => Add($"Documentos/{Num("Descaracterização - " + l.DisplayName)}.docx", docs.Descaracterizacao(l, date)));

        // Anuências: uma carta por confrontante (na retificação, só os das divisas alteradas, se assim escolhido).
        if (has(ProcFeature.Anuencia) || has(ProcFeature.Titulo))
        {
            var an = new AnuenciaGenerator(ctx);
            foreach (var l in lots)
                Try($"Anuências – {l.DisplayName}", () =>
                {
                    var groups = has(ProcFeature.Titulo)
                        ? Retificacao.Analyze(ctx, l, pr?.AnuenciaSoDivisasAfetadas ?? true).Afetados
                        : AnuenciaGenerator.Groups(ctx, l, includeVias: false);
                    foreach (var (gname, bytes) in an.GenerateEach(l, groups, date))
                        Add($"Anuências/{Num($"Anuência - {l.DisplayName} - {gname}")}.docx", bytes);
                });
        }

        // Planilhas.
        if (has(ProcFeature.Sigef))
            Try("Planilha do SIGEF", () =>
            {
                var sg = SigefOds.Build(ctx, lots);
                Add($"Planilhas/{Num("Planilha SIGEF")}.ods", sg.Bytes);
                res.Pendencias.AddRange(sg.Warnings.Select(w => "SIGEF: " + w));
            });
        Try("Planilha do processo", () => Add($"Planilhas/{Num("Planilha do processo")}.xlsx", ProcessExcel.Build(ctx, lots, date)));

        // Relatório (com a verificação).
        List<ValidationIssue> issues;
        try { issues = ProjectValidator.Validate(ctx); }
        catch (Exception ex) { issues = new(); res.Pendencias.Add("Verificação: " + ex.Message); }
        res.Pendencias.InsertRange(0, issues.Where(i => i.Severity >= DiagnosticSeverity.Warning).Select(i => (i.LotName.Length > 0 ? i.LotName + ": " : "") + i.Message));
        Try("Relatório do processo", () => Add($"{Num("Relatório do processo")}.docx", docs.Relatorio(date, issues)));
        return Finish(res, date);
    }

    private static PackageResult Finish(PackageResult res, DateTime date)
    {
        var dedup = ProcessPackage.Dedup(res.Items);
        res.Items.Clear();
        res.Items.AddRange(dedup);
        var pend = res.Pendencias.Distinct().ToList();
        res.Pendencias.Clear();
        res.Pendencias.AddRange(pend);
        res.Readme = ProcessPackage.Readme(res.Procedimento, res.Items, res.Pendencias, date.Date == DateTime.Today ? DateTime.Now : date);
        return res;
    }
}
