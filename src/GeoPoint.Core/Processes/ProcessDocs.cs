using System.Xml.Linq;
using GeoPoint.Core.Calc;
using GeoPoint.Core.Memorial;
using GeoPoint.Core.Model;
using GeoPoint.Core.Office;
using GeoPoint.Core.Settings;
using GeoPoint.Core.Topology;
using GeoPoint.Core.Urban;

namespace GeoPoint.Core.Processes;

/// <summary>
/// Documentos dos procedimentos (1.18), no mesmo visual formal do memorial: memoriais de retificação, georreferenciamento,
/// demarcação, parcelamento, condomínio, servidão e direito de superfície (pelo gerador do memorial, com abertura e quadros próprios)
/// e os documentos avulsos (averbação, termo do serviente, descaracterização, relatório do processo).
/// </summary>
public sealed class ProcessDocs
{
    private readonly ProjectContext _ctx;
    private readonly MemorialPhrases _ph;
    private readonly ValueFormatter _fmt;
    private ParcelProject P => _ctx.Project;
    private GeoPointSettings S => _ctx.Settings;

    public ProcessDocs(ProjectContext ctx, MemorialPhrases? phrases = null)
    {
        _ctx = ctx;
        _ph = phrases ?? new MemorialPhrases();
        _fmt = new ValueFormatter(ctx.Settings.Format);
    }

    // ------------------------------------------------------------------ estilos

    private static readonly ParaSpec Body = new() { Align = ParaAlign.Justify, SpaceAfterPt = 6, LineSpacing = 1.5, FirstLineIndentCm = 1.25 };
    private static readonly ParaSpec H1 = new() { Align = ParaAlign.Left, SpaceBeforePt = 12, SpaceAfterPt = 6, KeepNext = true, LineSpacing = 1.15 };
    private static readonly ParaSpec Caption = new() { Align = ParaAlign.Center, SpaceBeforePt = 10, SpaceAfterPt = 4, KeepNext = true, LineSpacing = 1.0 };
    private static readonly ParaSpec Small = new() { Align = ParaAlign.Justify, SpaceBeforePt = 2, SpaceAfterPt = 6, LineSpacing = 1.0 };

    private static XElement Heading(string t) => Wml.Paragraph(H1, new RunSpec(t.ToUpperInvariant(), true));
    private static XElement Para(string t) => Wml.Paragraph(Body, MemorialGenerator.BoldMarked(t));
    private static XElement Cap(string t) => Wml.Paragraph(Caption, new RunSpec(t.ToUpperInvariant(), true, SizePt: 11));
    private static XElement Note(string t) => Wml.Paragraph(Small, new RunSpec(t, SizePt: 10));
    private static CellSpec H(string t) => new(t, true, ParaAlign.Center);
    private static CellSpec C(string t, ParaAlign a = ParaAlign.Center) => new(t, false, a);
    private static CellSpec B(string t, ParaAlign a = ParaAlign.Center) => new(t, true, a);

    private static List<XElement> TitleBlock(string title, string? subtitle)
    {
        var res = new List<XElement>
        {
            Wml.Paragraph(new ParaSpec { Align = ParaAlign.Center, SpaceAfterPt = 4, LineSpacing = 1.0 }, new RunSpec(title.ToUpperInvariant(), true, SizePt: 14)),
        };
        if (!string.IsNullOrWhiteSpace(subtitle))
            res.Add(Wml.Paragraph(new ParaSpec { Align = ParaAlign.Center, SpaceAfterPt = 18, LineSpacing = 1.0 }, new RunSpec(subtitle.ToUpperInvariant(), true, SizePt: 12)));
        else res.Add(Wml.EmptyParagraph(12));
        return res;
    }

    private string LocalData(DateTime? date)
    {
        var info = P.Info;
        string d = date is DateTime x ? ValueFormatter.DateLong(x) : "____ de ______________ de ______";
        return string.IsNullOrWhiteSpace(info.Municipio) ? d : $"{info.Municipio}{(string.IsNullOrWhiteSpace(info.UF) ? "" : " – " + info.UF)}, {d}";
    }

    private List<XElement> Closing(DateTime? date, IReadOnlyList<(string Name, string Detail)> signers)
    {
        return new List<XElement>
        {
            Wml.Paragraph(new ParaSpec { Align = ParaAlign.Right, SpaceBeforePt = 12, SpaceAfterPt = 0, KeepNext = true }, new RunSpec(LocalData(date))),
            AnuenciaGenerator.SignatureGrid(signers),
        };
    }

    private (string Name, string Detail) TechSigner()
    {
        var t = S.Technician;
        string reg = string.IsNullOrWhiteSpace(t.Registro) ? "" : $"\n{(string.IsNullOrWhiteSpace(t.Conselho) ? "Registro" : t.Conselho)}: {t.Registro}";
        string art = string.IsNullOrWhiteSpace(P.Info.RrtArt) ? "" : $"\n{(t.Conselho.Equals("CREA", StringComparison.OrdinalIgnoreCase) ? "ART" : "RRT")} nº {P.Info.RrtArt}";
        return (First(t.Nome, "Responsável técnico"), $"Responsável técnico{(string.IsNullOrWhiteSpace(t.Profissao) ? "" : " – " + t.Profissao)}{reg}{art}");
    }

    private (string Name, string Detail) OwnerSigner(LotRecord lot, string role = "Proprietário(s)") =>
        (First(P.EffectiveOwner(lot), "______________________________"), $"{role}\nCPF/CNPJ: {First(P.EffectiveDocumento(lot), "____________________")}");

    private static string First(params string?[] s) => s.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))?.Trim() ?? "";

    private Dictionary<string, string> Base(LotRecord lot) => new(StringComparer.OrdinalIgnoreCase)
    {
        ["PROPRIETARIO"] = First(P.EffectiveOwner(lot), "o(s) proprietário(s)"),
        ["DOCUMENTO"] = P.EffectiveDocumento(lot),
        ["MATRICULA"] = P.EffectiveMatricula(lot),
        ["CARTORIO"] = P.Info.Cartorio ?? "",
        ["IMOVEL"] = lot.DisplayName,
        ["MUNICIPIO"] = P.Info.Municipio ?? "",
    };

    private string Fill(string key, IReadOnlyDictionary<string, string> v) => ProcessTexts.Fill(S, key, v);

    private string D(DateTime? d) => d is DateTime x ? x.ToString("dd/MM/yyyy") : "";

    private List<XElement> Ident(LotRecord lot, params (string, string)[] extra)
    {
        var items = new List<(string, string, bool)>
        {
            ("Proprietário(s)", P.EffectiveOwner(lot), true), ("CPF/CNPJ", P.EffectiveDocumento(lot), true),
            ("Imóvel", lot.DisplayName, true), ("Endereço", lot.Endereco ?? "", true), ("Matrícula nº", P.EffectiveMatricula(lot), false),
            ("Cartório", P.Info.Cartorio ?? "", true), ("Inscrição municipal", lot.InscricaoMunicipal ?? "", false),
            ("Município/UF", string.Join(" – ", new[] { P.Info.Municipio, P.Info.UF }.Where(x => !string.IsNullOrWhiteSpace(x))), false),
        };
        items.AddRange(extra.Select(e => (e.Item1, e.Item2, true)));
        var res = new List<XElement> { Heading("Identificação do imóvel") };
        res.AddRange(MemorialGenerator.FieldLines(items));
        return res;
    }

    private string Pct(double v, int dec = 2) => _fmt.Number(v, dec) + "%";

    // ------------------------------------------------------------------ quadro de marcos

    /// <summary>Quadro de marcos do lote: código, tipo, método, limites, desvios-padrão e situação.</summary>
    public static XElement MarcoTable(ProjectContext ctx, LotRecord lot, ValueFormatter fmt)
    {
        var rows = new List<IReadOnlyList<CellSpec>>
        {
            new List<CellSpec> { H("Vértice / código"), H("Tipo"), H("Método"), H("Limites"), H("σ long/E (m)"), H("σ lat/N (m)"), H("σ h (m)"), H("Marco e situação") },
        };
        foreach (var m in Marcos.Lines(ctx, lot))
        {
            var mk = m.Marco;
            string sit = mk is null ? "" : mk.Situacao switch
            {
                MarcoSituacao.Implantado => "implantado", MarcoSituacao.Aviventado => "aviventado", MarcoSituacao.AImplantar => "a implantar", _ => "existente",
            };
            string marco = string.Join(", ", new[] { mk?.Descricao, sit }.Where(x => !string.IsNullOrWhiteSpace(x)));
            string code = m.Codigo == m.Vertex.Name ? m.Vertex.Name : $"{m.Vertex.Name}\n{m.Codigo}";
            string S(double? v) => v is double x ? fmt.Number(x, 2) : "–";
            rows.Add(new List<CellSpec>
            {
                C(code), C(First(mk?.Tipo, "–")), C(First(mk?.Metodo, "–")), C(m.Limites.Count == 0 ? "–" : string.Join(", ", m.Limites)),
                C(S(mk?.SigmaE)), C(S(mk?.SigmaN)), C(S(mk?.SigmaH)), C(First(marco, "–"), ParaAlign.Left),
            });
        }
        return Wml.Table(rows, new List<double> { 2.8, 1.0, 1.6, 1.9, 1.6, 1.6, 1.4, 4.1 }, fontPt: 9);
    }

    // ------------------------------------------------------------------ retificação

    public MemorialRequest Retificacao(LotRecord lot, DateTime date)
    {
        var pr = P.Processo;
        var rr = GeoPoint.Core.Processes.Retificacao.Analyze(_ctx, lot, pr?.AnuenciaSoDivisasAfetadas ?? true);
        var v = Base(lot);
        var extra = new List<XElement>();
        if (!string.IsNullOrWhiteSpace(lot.Titulo?.Descricao))
        {
            extra.Add(Heading("Descrição segundo o título"));
            extra.Add(Wml.Paragraph(new ParaSpec { Align = ParaAlign.Justify, SpaceAfterPt = 6, LineSpacing = 1.3, LeftIndentCm = 1.0 },
                new RunSpec("“" + lot.Titulo!.Descricao.Trim() + "”", SizePt: 11)));
        }
        extra.Add(Heading("Quadro comparativo – título × levantamento"));
        extra.Add(Para(Fill("retificacao.comparativo", v)));
        extra.Add(ComparativoTable(rr));
        if (rr.ToleranciaPct > 0) extra.Add(Note($"Tolerância adotada para considerar a medida alterada: {_fmt.Number(rr.ToleranciaPct, 2)}% (perfil urbanístico do projeto)."));

        if (pr?.AnuenciaNoMemorial ?? true)
        {
            extra.Add(Heading("Anuência dos confrontantes"));
            if (rr.Afetados.Count == 0)
                extra.Add(Para("Nenhuma divisa com confrontante foi alterada em relação ao título; a retificação não atinge os imóveis vizinhos."));
            else
            {
                extra.Add(Para(Fill("retificacao.anuencia", v)));
                var rows = new List<IReadOnlyList<CellSpec>> { new List<CellSpec> { H("Confrontante"), H("Imóvel / matrícula"), H("Divisa"), H("Extensão") } };
                foreach (var g in rr.Afetados)
                {
                    var lados = g.Segments.Select(s => s.Lado is LadoLote.Automatico or LadoLote.Outro ? $"{s.From.Name}–{s.To.Name}" : LadoInfo.Label(s.Lado)).Distinct();
                    rows.Add(new List<CellSpec> { C(ConfName(g), ParaAlign.Left), C(ConfImovel(g), ParaAlign.Left), C(string.Join(", ", lados)), C(_fmt.Distance(g.Length)) });
                }
                extra.Add(Wml.Table(rows, new List<double> { 5.0, 5.0, 3.6, 2.4 }, fontPt: 9.5));
                var signers = rr.Afetados.Select(g => (ConfName(g), $"Confrontante – {ConfImovel(g)}\nCPF/CNPJ: {ConfDoc(g)}")).ToList();
                signers.Add(OwnerSigner(lot, "Proprietário(s) – requerente(s)"));
                extra.Add(Wml.EmptyParagraph(6));
                extra.Add(AnuenciaGenerator.SignatureGrid(signers));
            }
        }
        return new MemorialRequest
        {
            Kind = MemorialKind.Lotes, Lots = new() { lot }, Date = date, Subtitle = "Retificação de área",
            Intro = new() { Fill("retificacao.abertura", v) }, Extra = extra, IncludeMarcos = P.Fase.Marcos.Count > 0,
        };
    }

    public XElement ComparativoTable(RetificacaoResult rr)
    {
        var rows = new List<IReadOnlyList<CellSpec>> { new List<CellSpec> { H("Medida"), H("Título"), H("Levantamento"), H("Diferença"), H("Variação"), H("Situação") } };
        foreach (var l in rr.Linhas)
        {
            string F(double x) => l.IsArea ? _fmt.Area(x) : _fmt.Distance(x);
            string sit = l.Situacao;
            rows.Add(new List<CellSpec>
            {
                B(l.Medida, ParaAlign.Left), C(l.Titulo is double t ? F(t) : "–"), C(l.SemLevantamento ? "–" : F(l.Levantado)),
                C(l.Diferenca is double d ? (d >= 0 ? "+" : "−") + F(Math.Abs(d)) : "–"),
                C(l.Percentual is double pc ? (pc >= 0 ? "+" : "−") + Pct(Math.Abs(pc)) : "–"), C(sit),
            });
        }
        return Wml.Table(rows, new List<double> { 3.0, 2.7, 2.7, 2.6, 2.0, 3.0 }, fontPt: 9.5);
    }

    private string ConfName(ConfrontanteGroup g) =>
        g.Lote is { } l && !string.IsNullOrWhiteSpace(l.Proprietario) ? l.Proprietario.Trim() : g.Nome;

    private string ConfDoc(ConfrontanteGroup g) =>
        g.Lote is { } l && !string.IsNullOrWhiteSpace(l.Documento) ? l.Documento.Trim() : "____________________";

    private string ConfImovel(ConfrontanteGroup g)
    {
        string mat = g.Lote is { } l ? P.EffectiveMatricula(l) : First(g.Segments.Select(s => s.Info?.ConfrontanteMatricula).ToArray());
        string name = g.Lote?.DisplayName ?? "imóvel confrontante";
        return $"{name} – matrícula nº {First(mat, "________")}";
    }

    // ------------------------------------------------------------------ georreferenciamento / demarcação

    public MemorialRequest Georref(IReadOnlyList<LotRecord> lots, DateTime date, bool demarcacao)
    {
        var g = P.Info.Georref ?? new GeorefInfo();
        var v = new Dictionary<string, string>
        {
            ["EQUIPAMENTO"] = g.Equipamento, ["BASE"] = g.BaseReferencia, ["METODO"] = g.Metodologia,
            ["DATA_LEVANTAMENTO"] = g.DataLevantamento is DateTime d ? ValueFormatter.DateLong(d) : "",
        };
        var intro = new List<string>();
        if (demarcacao) intro.Add(Fill("demarcacao.texto", v));
        intro.Add(Fill("georref.bloco", v));
        var extra = new List<XElement>();
        if (!string.IsNullOrWhiteSpace(g.CodigoSncr) || !string.IsNullOrWhiteSpace(g.Cns))
            extra.AddRange(MemorialGenerator.FieldLines(new (string, string, bool)[]
            {
                ("Código do imóvel (SNCR/INCRA)", g.CodigoSncr, false), ("CNS do cartório", g.Cns, false),
                ("Credenciado INCRA", S.Technician.CodigoCredenciado, false),
            }));
        extra.Add(Note("Precisão posicional de cada vértice: σP = √(σlong² + σlat²). Limites do INCRA: 0,50 m em limites artificiais, 3,00 m em naturais e 7,50 m em inacessíveis."));
        return new MemorialRequest
        {
            Kind = MemorialKind.Lotes, Lots = lots.ToList(), Date = date,
            Subtitle = demarcacao ? "Demarcação e aviventação de rumos" : "Georreferenciamento",
            Intro = intro, Extra = extra, IncludeMarcos = true,
        };
    }

    // ------------------------------------------------------------------ parcelamento (loteamento, acesso controlado, condomínio de lotes, reloteamento, REURB, desmembramento)

    public MemorialRequest Parcelamento(ProcedureDef def, DateTime date)
    {
        var pr = P.EnsureProcessView();
        var lots = ProjectContext.SortLots(P.ActiveLots).ToList();
        var intro = new List<string>();
        var extra = new List<XElement>();
        string? subtitle = def.Key switch
        {
            "acesso_controlado" => "Loteamento de acesso controlado",
            "condominio_lotes" => "Condomínio de lotes",
            "reloteamento" => "Reloteamento",
            "reurb" => $"Regularização fundiária urbana – REURB-{(pr.Reurb.Modalidade == ReurbModalidade.Social ? "S" : "E")}",
            "desmembramento" => "Desmembramento de gleba",
            "remembramento_glebas" => "Remembramento de glebas",
            _ => null,
        };
        if (def.Key == "reurb")
            intro.Add(Fill("reurb.abertura", new Dictionary<string, string>
            {
                ["NUCLEO"] = First(pr.Reurb.Nucleo, P.Info.Denominacao), ["MODALIDADE"] = pr.Reurb.Modalidade == ReurbModalidade.Social ? "REURB-S (interesse social)" : "REURB-E (interesse específico)",
                ["PROCESSO"] = pr.Reurb.Processo,
            }));
        if (def.Key == "reloteamento") intro.Add(Fill("reloteamento.texto", new Dictionary<string, string>()));

        if (!pr.Aprovacao.IsEmpty)
        {
            extra.Add(Heading("Aprovação"));
            extra.Add(Para(Fill("loteamento.aprovacao", new Dictionary<string, string>
            {
                ["ORGAO"] = pr.Aprovacao.Orgao, ["ATO"] = First(pr.Aprovacao.Ato, "ato"), ["NUMERO"] = pr.Aprovacao.Numero,
                ["DATA"] = pr.Aprovacao.Data is DateTime ad ? ValueFormatter.DateLong(ad) : "", ["PROCESSO"] = pr.Aprovacao.Processo, ["PRAZO_OBRAS"] = pr.Aprovacao.PrazoObras,
            })));
        }
        if (P.Vias.Count > 0)
        {
            extra.Add(Heading("Sistema viário"));
            var rows = new List<IReadOnlyList<CellSpec>> { new List<CellSpec> { H("Via"), H("Situação"), H("Pista"), H("Calçadas"), H("Largura total"), H("Uso") } };
            foreach (var via in P.Vias.OrderBy(x => x.Nome, StringComparer.CurrentCultureIgnoreCase))
            {
                string sit = via.Situacao switch { ViaSituacao.Projetada => "nova (projetada)", ViaSituacao.Prolongamento => "prolongamento", _ => "existente" };
                string uso = via.Privada ? "privada (condomínio)" : via.AcessoControlado ? "pública – acesso controlado" : "pública";
                rows.Add(new List<CellSpec> { C(via.Nome, ParaAlign.Left), C(sit), C(_fmt.Distance(via.Largura)), C("2 × " + _fmt.Distance(via.Calcada)), C(_fmt.Distance(via.Largura + 2 * via.Calcada)), C(uso) });
            }
            extra.Add(Wml.Table(rows, new List<double> { 4.2, 2.6, 1.9, 2.3, 2.2, 2.8 }, fontPt: 9.5));
        }
        if (def.Has(ProcFeature.AcessoControlado))
        {
            var ac = pr.AcessoControlado;
            extra.Add(Heading("Controle de acesso"));
            extra.Add(Para(Fill("acesso_controlado.texto", new Dictionary<string, string>
            {
                ["ATO_PERMISSAO"] = ac.AtoPermissao + (ac.DataAto is DateTime dd ? $", de {ValueFormatter.DateLong(dd)}" : ""), ["ASSOCIACAO"] = ac.Associacao,
            })));
            if (!string.IsNullOrWhiteSpace(ac.Portarias)) extra.AddRange(MemorialGenerator.FieldLines(new[] { ("Pontos de controle (portarias)", ac.Portarias, true) }));
        }
        if (def.Key == "condominio_lotes")
            foreach (var c in P.Condominios.Where(c => c.FaseId == P.Fase.Id && c.Tipo == CondominioTipo.Lotes))
                extra.AddRange(CondominioQuadro(Condominio.Compute(_ctx, c)));
        if (def.Key == "reloteamento")
        {
            var cmp = Reloteamento.Compare(P);
            if (cmp.Count > 0)
            {
                extra.Add(Heading("Quadro comparativo – situação anterior × nova"));
                extra.Add(ReloteamentoTable(cmp));
            }
        }
        if (def.Key == "reurb") extra.AddRange(OcupantesQuadro(lots));
        return new MemorialRequest { Kind = MemorialKind.Loteamento, Lots = lots, Date = date, Subtitle = subtitle, Intro = intro, Extra = extra };
    }

    public XElement ReloteamentoTable(IReadOnlyList<ReloteamentoLinha> cmp)
    {
        var rows = new List<IReadOnlyList<CellSpec>> { new List<CellSpec> { H("Lote anterior"), H("Área anterior"), H("Situação"), H("Lote novo"), H("Área nova") } };
        foreach (var x in cmp)
            rows.Add(new List<CellSpec>
            {
                C(x.Anterior?.DisplayName ?? "–", ParaAlign.Left), C(x.AreaAnterior is double a ? _fmt.Area(a) : "–"), B(x.Situacao),
                C(x.Novo?.DisplayName ?? "–", ParaAlign.Left), C(x.AreaNova is double n ? _fmt.Area(n) : "–"),
            });
        return Wml.Table(rows, new List<double> { 4.2, 2.8, 2.2, 4.2, 2.6 }, fontPt: 9.5);
    }

    private List<XElement> OcupantesQuadro(IReadOnlyList<LotRecord> lots)
    {
        var res = new List<XElement> { Heading("Unidades e ocupantes") };
        var rows = new List<IReadOnlyList<CellSpec>> { new List<CellSpec> { H("Unidade"), H("Área"), H("Ocupante(s)"), H("CPF"), H("Uso") } };
        foreach (var l in lots.Where(l => LotUseInfo.IsBuildable(l.Uso)))
        {
            var occ = (l.Ocupantes ?? new()).Where(o => !string.IsNullOrWhiteSpace(o.Nome)).ToList();
            string names = occ.Count == 0 ? "(sem ocupante cadastrado)" : string.Join("\n", occ.Select(o => o.Nome.Trim() + (string.IsNullOrWhiteSpace(o.Conjuge) ? "" : " e " + o.Conjuge.Trim())));
            string docs = string.Join("\n", occ.Select(o => string.Join(" / ", new[] { o.Documento, o.ConjugeDocumento }.Where(x => !string.IsNullOrWhiteSpace(x)))));
            rows.Add(new List<CellSpec> { C(l.DisplayName, ParaAlign.Left), C(_fmt.Area(_ctx.Report(l).AreaShown)), C(names, ParaAlign.Left), C(docs), C(string.Join(", ", occ.Select(o => o.Uso).Distinct())) });
        }
        res.Add(Wml.Table(rows, new List<double> { 3.4, 2.4, 5.0, 3.2, 2.0 }, fontPt: 9));
        return res;
    }

    // ------------------------------------------------------------------ condomínio

    public List<XElement> CondominioQuadro(CondoResult r)
    {
        var c = r.Record;
        var res = new List<XElement> { Heading($"Quadro de unidades e frações ideais – {c.Denominacao}") };
        bool lotes = c.Tipo == CondominioTipo.Lotes;
        var rows = new List<IReadOnlyList<CellSpec>>
        {
            lotes
                ? new List<CellSpec> { H("Unidade"), H("Área privativa"), H("Área comum (proporcional)"), H("Área total"), H("Fração ideal") }
                : new List<CellSpec> { H("Unidade"), H("Bloco / pavimento"), H("Área privativa"), H("Área comum"), H("Área real total"), H("Fração ideal"), H("Terreno (quota)") },
        };
        foreach (var u in r.Unidades)
        {
            string fr = _fmt.Number(u.Fracao, 6);
            rows.Add(lotes
                ? new List<CellSpec> { C(u.Nome, ParaAlign.Left), C(_fmt.Area(u.AreaPrivativa)), C(_fmt.Area(u.AreaComum)), C(_fmt.Area(u.AreaRealTotal)), C(fr) }
                : new List<CellSpec>
                {
                    C(u.Nome, ParaAlign.Left), C(string.Join(" / ", new[] { u.Bloco, u.Pavimento }.Where(x => !string.IsNullOrWhiteSpace(x)))),
                    C(_fmt.Area(u.AreaPrivativa)), C(_fmt.Area(u.AreaComum)), C(_fmt.Area(u.AreaRealTotal)), C(fr), C(_fmt.Area(u.QuotaTerreno)),
                });
        }
        rows.Add(lotes
            ? new List<CellSpec> { B("Total", ParaAlign.Left), B(_fmt.Area(r.TotalPrivativa)), B(_fmt.Area(r.TotalComum)), B(_fmt.Area(r.TotalPrivativa + r.TotalComum)), B(_fmt.Number(r.SomaFracoes, 6)) }
            : new List<CellSpec> { B("Total", ParaAlign.Left), B(""), B(_fmt.Area(r.TotalPrivativa)), B(_fmt.Area(r.TotalComum)), B(_fmt.Area(r.TotalPrivativa + r.TotalComum)), B(_fmt.Number(r.SomaFracoes, 6)), B(_fmt.Area(r.Unidades.Sum(u => u.QuotaTerreno))) });
        res.Add(Wml.Table(rows, lotes ? new List<double> { 4.4, 2.9, 3.3, 2.8, 2.6 } : new List<double> { 2.8, 2.6, 2.1, 2.0, 2.2, 2.0, 2.3 }, fontPt: 9));
        string crit = c.Criterio switch
        {
            FracaoCriterio.AreaPrivativa => "proporcional à área privativa de cada unidade",
            FracaoCriterio.AreaRealTotal => "proporcional à área real total de cada unidade (privativa + comum), como nos quadros da NBR 12721",
            _ => "informada para cada unidade no instrumento de instituição",
        };
        res.Add(Note($"Critério das frações ideais: {crit}. Área do terreno: {_fmt.Area(r.AreaTerreno)}."));
        if (lotes && r.AreasComuns.Count > 0)
        {
            res.Add(Cap("Áreas comuns"));
            var cr = new List<IReadOnlyList<CellSpec>> { new List<CellSpec> { H("Área"), H("Uso"), H("Área (m²)") } };
            foreach (var (l, a) in r.AreasComuns) cr.Add(new List<CellSpec> { C(l.DisplayName, ParaAlign.Left), C(LotUseInfo.Label(l.Uso)), C(_fmt.Area(a)) });
            cr.Add(new List<CellSpec> { B("Total", ParaAlign.Left), B(""), B(_fmt.Area(r.AreasComuns.Sum(x => x.Area))) });
            res.Add(Wml.Table(cr, new List<double> { 7.0, 5.0, 4.0 }, fontPt: 9.5));
        }
        return res;
    }

    public MemorialRequest CondominioEdilicio(CondominioRecord c, DateTime date)
    {
        var r = Condominio.Compute(_ctx, c);
        var terreno = r.Terreno ?? throw new InvalidOperationException("Escolha o terreno do condomínio.");
        var v = Base(terreno);
        v["DENOMINACAO"] = First(c.Denominacao, "condomínio");
        v["TIPO"] = c.Tipo == CondominioTipo.Edilicio ? "edilício" : "de lotes";
        var extra = CondominioQuadro(r);
        if (!string.IsNullOrWhiteSpace(c.Observacoes)) extra.Add(Para(c.Observacoes.Trim()));
        return new MemorialRequest
        {
            Kind = MemorialKind.Lotes, Lots = new() { terreno }, Date = date,
            Subtitle = c.Tipo == CondominioTipo.Edilicio ? "Instituição de condomínio edilício" : "Instituição de condomínio de lotes",
            Intro = new() { Fill("condominio.abertura", v) }, Extra = extra,
        };
    }

    // ------------------------------------------------------------------ servidão

    private Dictionary<string, string> ServidaoValues(ServidaoResult r)
    {
        var s = r.Record;
        var v = r.Serviente is { } sv ? Base(sv) : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        v["FINALIDADE"] = First(s.Finalidade, "passagem").ToLowerInvariant();
        v["SERVIENTE"] = r.Serviente is { } x ? x.DisplayName + (string.IsNullOrWhiteSpace(x.Proprietario) ? "" : $" ({x.Proprietario.Trim()})") : "________";
        v["DOMINANTE"] = First(r.DominanteNome, "________");
        v["LARGURA"] = _fmt.Distance(r.Largura);
        v["COMPRIMENTO"] = _fmt.Distance(r.Comprimento);
        v["AREA"] = _fmt.Area(r.Area);
        v["PRAZO"] = string.IsNullOrWhiteSpace(s.Prazo) ? "" : s.Prazo.Trim().ToLowerInvariant().StartsWith("perp") ? "perpétuo" : "de " + s.Prazo.Trim();
        return v;
    }

    public MemorialRequest Servidao(ServidaoRecord s, DateTime date)
    {
        var r = GeoPoint.Core.Processes.Servidao.Compute(_ctx, s);
        var faixa = r.Faixa ?? throw new InvalidOperationException("Escolha a faixa da servidão.");
        var extra = new List<XElement>
        {
            Heading("Dados da servidão"),
        };
        extra.AddRange(MemorialGenerator.FieldLines(new (string, string, bool)[]
        {
            ("Imóvel serviente", ServidaoValues(r)["SERVIENTE"], true), ("Matrícula do serviente", r.Serviente is { } sv ? P.EffectiveMatricula(sv) : "", false),
            ("Imóvel dominante", r.DominanteNome, true), ("Matrícula do dominante", r.Dominante is { } dm ? P.EffectiveMatricula(dm) : "", false),
            ("Finalidade", s.Finalidade, true), ("Largura da faixa", _fmt.Distance(r.Largura), false), ("Extensão", _fmt.Distance(r.Comprimento), false),
            ("Área da faixa", _fmt.Area(r.Area), false), ("Prazo", s.Prazo, false),
            ("Concessão", s.Onerosa ? "onerosa" + (string.IsNullOrWhiteSpace(s.Valor) ? "" : $" – {s.Valor.Trim()}") : "gratuita", false),
            ("Observações", s.Observacoes, true),
        }));
        return new MemorialRequest
        {
            Kind = MemorialKind.Lotes, Lots = new() { faixa }, Date = date, Subtitle = "Faixa de servidão – " + s.Finalidade,
            Intro = new() { Fill("servidao.abertura", ServidaoValues(r)) }, Extra = extra,
        };
    }

    /// <summary>Termo de anuência do proprietário do imóvel serviente.</summary>
    public byte[] ServidaoTermo(ServidaoRecord s, DateTime? date)
    {
        var r = GeoPoint.Core.Processes.Servidao.Compute(_ctx, s);
        var faixa = r.Faixa ?? throw new InvalidOperationException("Escolha a faixa da servidão.");
        var serv = r.Serviente ?? throw new InvalidOperationException("Escolha o imóvel serviente.");
        var v = ServidaoValues(r);
        var body = TitleBlock("Termo de anuência", "Instituição de servidão de " + v["FINALIDADE"]);
        body.Add(Heading("1. Imóvel serviente"));
        body.AddRange(MemorialGenerator.FieldLines(new (string, string, bool)[]
        {
            ("Imóvel", serv.DisplayName, true), ("Matrícula nº", P.EffectiveMatricula(serv), false), ("Proprietário(s)", P.EffectiveOwner(serv), true),
            ("CPF/CNPJ", P.EffectiveDocumento(serv), true),
        }));
        body.Add(Heading("2. Imóvel dominante (beneficiado)"));
        body.AddRange(MemorialGenerator.FieldLines(new (string, string, bool)[]
        {
            ("Imóvel / beneficiário", r.DominanteNome, true), ("Matrícula nº", r.Dominante is { } dm ? P.EffectiveMatricula(dm) : "", false),
        }));
        body.Add(Heading("3. Faixa de servidão"));
        body.AddRange(MemorialGenerator.FieldLines(new (string, string, bool)[]
        {
            ("Finalidade", s.Finalidade, true), ("Largura", _fmt.Distance(r.Largura), false), ("Extensão", _fmt.Distance(r.Comprimento), false),
            ("Área", _fmt.Area(r.Area), false), ("Prazo", s.Prazo, false),
        }));
        var gen = new MemorialGenerator(_ctx, _ph);
        body.Add(Wml.Paragraph(Body, MemorialGenerator.BoldMarked(gen.PerimeterDescription(_ctx.Report(faixa), marked: true))));
        body.Add(Heading("4. Declaração"));
        body.Add(Para(Fill("servidao.anuencia", v)));
        var signers = new List<(string, string)> { OwnerSigner(serv, "Proprietário(s) do imóvel serviente") };
        if (r.Dominante is { } d2) signers.Add(OwnerSigner(d2, "Proprietário(s) do imóvel dominante"));
        else signers.Add((First(r.DominanteNome, "______________________________"), "Beneficiário (dominante)"));
        body.AddRange(Closing(date, signers));
        return DocxPackage.Create(body, title: "Termo de anuência – servidão", footerText: $"Termo de anuência – servidão sobre {serv.DisplayName}");
    }

    // ------------------------------------------------------------------ direito de superfície

    public MemorialRequest Superficie(SuperficieRecord s, DateTime date)
    {
        var terreno = P.FindLot(s.LotId) ?? throw new InvalidOperationException("Escolha o terreno do direito de superfície.");
        var area = P.FindLot(s.AreaLotId) ?? terreno;
        var sup = Owners.Clean(s.Superficiarios);
        var v = Base(terreno);
        v["SUPERFICIARIO"] = sup.Count == 0 ? "________" : string.Join(", ", sup.Select(o => o.Nome + (string.IsNullOrWhiteSpace(o.Documento) ? "" : $" (CPF/CNPJ {o.Documento})")));
        v["FINALIDADE"] = First(s.Finalidade, "construir").ToLowerInvariant();
        v["PRAZO"] = s.TipoPrazo == "Indeterminado" ? "indeterminado" : "determinado" + (string.IsNullOrWhiteSpace(s.Prazo) ? "" : $" de {s.Prazo.Trim()}");
        var extra = new List<XElement> { Heading("Condições da concessão") };
        extra.AddRange(MemorialGenerator.FieldLines(new (string, string, bool)[]
        {
            ("Superficiário(s)", Owners.Names(sup), true), ("CPF/CNPJ", Owners.Documents(sup), true),
            ("Área concedida", area.Id == terreno.Id ? "o terreno inteiro" : area.DisplayName, true),
            ("Finalidade", s.Finalidade, true), ("Prazo", v["PRAZO"], false),
            ("Concessão", s.Onerosa ? "onerosa" + (string.IsNullOrWhiteSpace(s.Valor) ? "" : $" – {s.Valor.Trim()}") : "gratuita", false),
            ("Encargos e obrigações", s.Obrigacoes, true),
        }));
        extra.Add(Note("Minuta técnica: a concessão do direito de superfície se faz por escritura pública registrada no Cartório de Registro de Imóveis (Código Civil, art. 1.369)."));
        return new MemorialRequest
        {
            Kind = MemorialKind.Lotes, Lots = new() { area }, Date = date, TitleOverride = "Direito de superfície",
            Subtitle = "Minuta descritiva para escritura pública", Intro = new() { Fill("superficie.abertura", v) }, Extra = extra,
        };
    }

    // ------------------------------------------------------------------ averbação

    public byte[] Averbacao(LotRecord lot, DateTime? date)
    {
        var bs = BuildingAnalyzer.Of(P, lot);
        var rep = _ctx.Report(lot);
        var cons = bs.Where(b => b.Situacao is BuildingStatus.AAverbar or BuildingStatus.EmConstrucao).ToList();
        var dem = bs.Where(b => b.Situacao is BuildingStatus.Demolida or BuildingStatus.ADemolir).ToList();
        if (cons.Count == 0 && dem.Count == 0) throw new InvalidOperationException($"{lot.DisplayName}: nenhuma edificação a averbar ou demolida (Construção Existente › situação).");
        string title = cons.Count > 0 && dem.Count > 0 ? "Averbação de construção e demolição" : cons.Count > 0 ? "Averbação de construção" : "Averbação de demolição";
        var body = TitleBlock("Quadro para " + title.ToLowerInvariant(), null);
        body.AddRange(Ident(lot, ("Área do terreno", _fmt.Area(rep.AreaShown))));
        var v = Base(lot);
        if (cons.Count > 0)
        {
            body.Add(Heading("Construção"));
            body.Add(Para(Fill("averbacao.construcao", v)));
            var rows = new List<IReadOnlyList<CellSpec>> { new List<CellSpec> { H("Edificação"), H("Uso / tipo"), H("Pav."), H("Projeção"), H("Área construída"), H("Alvará"), H("Habite-se"), H("CND / CNO") } };
            foreach (var b in cons)
            {
                var a = BuildingAnalyzer.Analyze(rep, b);
                rows.Add(new List<CellSpec>
                {
                    C(b.Nome, ParaAlign.Left), C(string.Join(" / ", new[] { b.Uso, b.Construcao }.Where(x => !string.IsNullOrWhiteSpace(x)))), C(b.Pavimentos.ToString()),
                    C(_fmt.Area(a.Area)), C(_fmt.Area(a.AreaConstruida)), C(Join(b.Alvara, D(b.AlvaraData))), C(Join(b.HabiteSe, D(b.HabiteSeData))),
                    C(string.Join(" / ", new[] { b.Cnd, b.Cno }.Where(x => !string.IsNullOrWhiteSpace(x)))),
                });
            }
            var all = cons.Select(b => BuildingAnalyzer.Analyze(rep, b)).ToList();
            rows.Add(new List<CellSpec> { B("Total", ParaAlign.Left), B(""), B(""), B(_fmt.Area(all.Sum(x => x.Area))), B(_fmt.Area(all.Sum(x => x.AreaConstruida))), B(""), B(""), B("") });
            body.Add(Wml.Table(rows, new List<double> { 2.4, 2.4, 0.9, 1.8, 2.0, 2.2, 2.2, 2.1 }, fontPt: 9));
            double to = rep.AreaLocal > 0 ? all.Sum(x => x.Area) / rep.AreaLocal * 100 : 0;
            body.Add(Note($"Taxa de ocupação resultante: {Pct(to)}. Coeficiente de aproveitamento: {_fmt.Number(rep.AreaLocal > 0 ? all.Sum(x => x.AreaConstruida) / rep.AreaLocal : 0, 2)}."));
            if (cons.Any(b => b.Situacao == BuildingStatus.EmConstrucao))
                body.Add(Note("Edificação em construção: a averbação depende do habite-se (certidão de conclusão) e da CND da obra."));
        }
        if (dem.Count > 0)
        {
            body.Add(Heading("Demolição"));
            body.Add(Para(Fill("averbacao.demolicao", v)));
            var rows = new List<IReadOnlyList<CellSpec>> { new List<CellSpec> { H("Edificação"), H("Área construída"), H("Alvará / certidão de demolição"), H("Data") } };
            foreach (var b in dem)
            {
                var a = BuildingAnalyzer.Analyze(rep, b);
                rows.Add(new List<CellSpec> { C(b.Nome, ParaAlign.Left), C(_fmt.Area(a.AreaConstruida)), C(Join(b.Alvara, b.HabiteSe)), C(D(b.DataConclusao)) });
            }
            body.Add(Wml.Table(rows, new List<double> { 4.5, 3.0, 5.5, 3.0 }, fontPt: 9.5));
        }
        body.AddRange(Closing(date, new[] { OwnerSigner(lot), TechSigner() }));
        return DocxPackage.Create(body, title: title, footerText: $"{title} – {lot.DisplayName}");
    }

    private static string Join(params string?[] s) => string.Join(" – ", s.Where(x => !string.IsNullOrWhiteSpace(x)));

    // ------------------------------------------------------------------ descaracterização

    public byte[] Descaracterizacao(LotRecord lot, DateTime? date)
    {
        var pr = P.EnsureProcessView();
        var d = pr.Descaracterizacao;
        var body = TitleBlock("Descaracterização de imóvel rural para urbano", "Dados e histórico do processo");
        body.AddRange(Ident(lot, ("CCIR", lot.Ccir ?? ""), ("CAR", lot.Car ?? "")));
        body.Add(Heading("Fundamento"));
        body.Add(Para(Fill("descaracterizacao.texto", new Dictionary<string, string>
        {
            ["SNCR"] = d.CodigoSncr, ["LEI"] = d.LeiPerimetro, ["DATA_LEI"] = d.DataLeiPerimetro is DateTime dl ? ValueFormatter.DateLong(dl) : "",
        })));
        body.Add(Heading("Dados"));
        body.AddRange(MemorialGenerator.FieldLines(new (string, string, bool)[]
        {
            ("Lei do perímetro urbano", Join(d.LeiPerimetro, D(d.DataLeiPerimetro)), true), ("Código SNCR/INCRA", d.CodigoSncr, false), ("NIRF (ITR)", d.Nirf, false),
            ("Inscrição IPTU", d.InscricaoIptu, false), ("Atualização no INCRA", Join(d.ProtocoloIncra, D(d.DataAtualizacaoIncra)), true),
            ("Averbação na matrícula", Join(d.Averbacao, D(d.DataAverbacao)), true),
        }));
        var hist = (d.Historico ?? new()).OrderBy(h => h.Data ?? DateTime.MaxValue).ToList();
        if (hist.Count > 0)
        {
            body.Add(Heading("Histórico"));
            var rows = new List<IReadOnlyList<CellSpec>> { new List<CellSpec> { H("Data"), H("Evento"), H("Documento") } };
            foreach (var h in hist) rows.Add(new List<CellSpec> { C(D(h.Data)), C(h.Evento, ParaAlign.Left), C(h.Documento, ParaAlign.Left) });
            body.Add(Wml.Table(rows, new List<double> { 2.6, 7.4, 6.0 }, fontPt: 9.5));
        }
        body.Add(Note(d.Concluida ? "Descaracterização averbada: a gleba pode ser parcelada para fins urbanos conforme as normas municipais."
                                  : "Descaracterização ainda não averbada: o parcelamento para fins urbanos depende da sua conclusão (Lei 6.766/79, arts. 3º e 53)."));
        body.AddRange(Closing(date, new[] { OwnerSigner(lot), TechSigner() }));
        return DocxPackage.Create(body, title: "Descaracterização rural – urbano", footerText: $"Descaracterização – {lot.DisplayName}");
    }

    // ------------------------------------------------------------------ relatório do processo

    /// <summary>Relatório do processo: procedimento, documentos, validade, cadeia de titularidade e pendências.</summary>
    public byte[] Relatorio(DateTime date, IReadOnlyList<ValidationIssue> issues)
    {
        var def = ProcessMigration.Current(P);
        var pr = P.Processo;
        var body = TitleBlock("Relatório do processo", def?.Nome ?? P.Situacao);
        body.Add(Heading("1. Procedimento"));
        body.AddRange(MemorialGenerator.FieldLines(new (string, string, bool)[]
        {
            ("Procedimento", def?.Label ?? First(P.Situacao, "não definido"), true), ("Fase", P.Fase.Label, true),
            ("Base legal", def?.BaseLegal ?? "", true), ("Protocolo", Join(pr?.Protocolo, D(pr?.DataProtocolo)), true),
            ("Responsável técnico", S.Technician.Nome, true), ("Data do relatório", ValueFormatter.DateLong(date), false),
        }));
        if (def is not null && def.Descricao.Length > 0) body.Add(Para(def.Descricao));

        if (def is not null && def.Documentos.Count > 0)
        {
            body.Add(Heading("2. Documentos do processo"));
            var rows = new List<IReadOnlyList<CellSpec>> { new List<CellSpec> { H("Nº"), H("Documento"), H("Órgão"), H("Situação"), H("Observação") } };
            int k = 1;
            foreach (var d in def.Documentos)
            {
                ChecklistState? st = null;
                pr?.Checklist.TryGetValue(d.Key, out st);
                string sit = st is { Feito: true } ? "conferido" + (st.Data is DateTime dd ? " em " + dd.ToString("dd/MM/yyyy") : "") : "pendente";
                rows.Add(new List<CellSpec> { C((k++).ToString()), C(d.Texto, ParaAlign.Left), C(d.Onde), C(sit), C(st?.Observacao ?? "", ParaAlign.Left) });
            }
            body.Add(Wml.Table(rows, new List<double> { 0.9, 6.6, 3.0, 2.4, 3.1 }, fontPt: 9));
            body.Add(Note("Lista de conferência: as exigências variam entre cartórios e prefeituras – confirme com o órgão antes de protocolar."));
        }

        var docs = P.ActiveLots.SelectMany(l => (l.Certidoes ?? new()).Select(c => (l, c))).ToList();
        body.Add(Heading("3. Validade dos documentos"));
        if (docs.Count == 0) body.Add(Para("Nenhum documento com validade cadastrado."));
        else
        {
            var rows = new List<IReadOnlyList<CellSpec>> { new List<CellSpec> { H("Imóvel"), H("Documento"), H("Número"), H("Emissão"), H("Validade"), H("Situação") } };
            foreach (var (l, c) in docs.OrderBy(x => x.c.Validade ?? DateTime.MaxValue))
            {
                string sit = c.Validade is not DateTime v ? "sem prazo" : v.Date < date.Date ? "VENCIDO" : (v.Date - date.Date).TotalDays <= S.ValidityWarningDays ? "vence em breve" : "válido";
                rows.Add(new List<CellSpec> { C(l.DisplayName, ParaAlign.Left), C(c.Tipo, ParaAlign.Left), C(c.Numero), C(D(c.Emissao)), C(D(c.Validade)), B(sit) });
            }
            body.Add(Wml.Table(rows, new List<double> { 3.2, 3.6, 2.6, 2.1, 2.1, 2.4 }, fontPt: 9));
        }

        var chains = P.ActiveLots.Where(l => (l.Cadeia ?? new()).Count > 0).ToList();
        body.Add(Heading("4. Cadeia de titularidade"));
        if (chains.Count == 0) body.Add(Para("Nenhum ato de titularidade cadastrado."));
        foreach (var l in ProjectContext.SortLots(chains))
        {
            body.Add(Cap(l.DisplayName));
            var rows = new List<IReadOnlyList<CellSpec>> { new List<CellSpec> { H("Data"), H("Matrícula"), H("Ato"), H("Titular"), H("CPF/CNPJ"), H("Natureza") } };
            foreach (var t in l.Cadeia.OrderBy(t => t.Data ?? DateTime.MinValue))
                rows.Add(new List<CellSpec> { C(D(t.Data)), C(t.Matricula), C(t.Ato), C(t.Titular, ParaAlign.Left), C(t.Documento), C(t.Descricao, ParaAlign.Left) });
            body.Add(Wml.Table(rows, new List<double> { 2.0, 2.0, 1.6, 4.2, 2.8, 3.4 }, fontPt: 9));
        }

        body.Add(Heading("5. Pendências da verificação"));
        var rel = issues.Where(i => i.Severity != DiagnosticSeverity.Info || i.Category == (def?.Nome ?? "") || i.Category == "Validade de documentos").ToList();
        if (rel.Count == 0) body.Add(Para("Nenhuma pendência encontrada."));
        else
        {
            var rows = new List<IReadOnlyList<CellSpec>> { new List<CellSpec> { H("Gravidade"), H("Assunto"), H("Lote"), H("Descrição") } };
            foreach (var i in rel.Take(200))
                rows.Add(new List<CellSpec>
                {
                    C(i.Severity switch { DiagnosticSeverity.Error => "erro", DiagnosticSeverity.Warning => "aviso", _ => "informação" }),
                    C(i.Category, ParaAlign.Left), C(i.LotName, ParaAlign.Left), C(i.Message, ParaAlign.Left),
                });
            body.Add(Wml.Table(rows, new List<double> { 2.0, 3.2, 2.8, 8.0 }, fontPt: 9));
        }
        if (def is not null && def.Saidas.Count > 0)
        {
            body.Add(Heading("6. Documentos gerados pelo GeoPoint"));
            foreach (var x in def.Saidas) body.Add(Wml.Paragraph(new ParaSpec { SpaceAfterPt = 2, LeftIndentCm = 0.6, LineSpacing = 1.2 }, new RunSpec("• " + x)));
        }
        return DocxPackage.Create(body, title: "Relatório do processo", footerText: $"Relatório do processo – {def?.Nome ?? P.Situacao}");
    }
}

internal static class ProcessProjectExtensions
{
    /// <summary>Processo da fase ativa, ou um vazio (sem gravar no projeto) para ler valores padrão.</summary>
    public static ProcessRecord EnsureProcessView(this ParcelProject p) => p.Processo ?? new ProcessRecord { FaseId = p.Fase.Id };
}
