using System.Xml.Linq;
using GeoPoint.Core.Calc;
using GeoPoint.Core.Geodesy;
using GeoPoint.Core.Model;
using GeoPoint.Core.Office;

namespace GeoPoint.Core.Memorial;

/// <summary>Divisa comum com um confrontante (um ou mais segmentos).</summary>
public sealed class ConfrontanteGroup
{
    public string Nome { get; init; } = "";
    public ConfrontanteTipo Tipo { get; init; }
    public LotRecord? Lote { get; init; }
    public ViaRecord? Via { get; init; }
    public List<SegmentReport> Segments { get; } = new();
    public double Length => Segments.Sum(s => s.Dist);
}

/// <summary>Declaração de anuência (concordância de limites) de cada confrontante.</summary>
public sealed class AnuenciaGenerator
{
    private readonly ProjectContext _ctx;
    private readonly ValueFormatter _fmt;

    public AnuenciaGenerator(ProjectContext ctx)
    {
        _ctx = ctx;
        _fmt = new ValueFormatter(ctx.Settings.Format);
    }

    public static List<ConfrontanteGroup> Groups(ProjectContext ctx, LotRecord lot, bool includeVias)
    {
        var rep = ctx.Report(lot);
        var res = new List<ConfrontanteGroup>();
        foreach (var s in rep.Segments)
        {
            if (string.IsNullOrWhiteSpace(s.Confrontante)) continue;
            if (s.ConfrontanteTipo == ConfrontanteTipo.Via && !includeVias) continue;
            // Testada com confrontante em texto é o logradouro (rua): não é pessoa que assina como confrontante.
            if (s.Testada && s.ConfrontanteTipo == ConfrontanteTipo.Texto && !includeVias) continue;
            var key = s.ConfrontanteTipo switch
            {
                ConfrontanteTipo.Lote when !string.IsNullOrWhiteSpace(s.ConfrontanteLotId) => "L:" + s.ConfrontanteLotId,
                ConfrontanteTipo.Via when !string.IsNullOrWhiteSpace(s.ConfrontanteViaId) => "V:" + s.ConfrontanteViaId,
                _ => "T:" + s.Confrontante.Trim().ToUpperInvariant(),
            };
            var g = res.FirstOrDefault(x => GroupKey(x) == key);
            if (g is null)
            {
                g = new ConfrontanteGroup
                {
                    Nome = s.Confrontante.Trim(),
                    Tipo = s.ConfrontanteTipo,
                    Lote = ctx.Project.FindLot(s.ConfrontanteLotId),
                    Via = ctx.Project.FindVia(s.ConfrontanteViaId),
                };
                res.Add(g);
            }
            g.Segments.Add(s);
        }
        return res;

        static string GroupKey(ConfrontanteGroup g) => g.Tipo switch
        {
            ConfrontanteTipo.Lote when g.Lote is not null => "L:" + g.Lote.Id,
            ConfrontanteTipo.Via when g.Via is not null => "V:" + g.Via.Id,
            _ => "T:" + g.Nome.ToUpperInvariant(),
        };
    }

    public byte[] Generate(LotRecord lot, IReadOnlyList<ConfrontanteGroup> groups, DateTime? date)
    {
        if (groups.Count == 0) throw new InvalidOperationException("O lote não tem confrontantes informados.");
        var info = _ctx.Project.Info;
        var tech = _ctx.Settings.Technician;
        var body = new List<XElement>();
        // Visual formal de cartório: Times New Roman 12 em preto, texto justificado com entrelinha 1,5 e recuo na primeira linha.
        var text = new ParaSpec { Align = ParaAlign.Justify, SpaceAfterPt = 6, LineSpacing = 1.5, FirstLineIndentCm = 1.25 };
        const string blank = "______________________________";
        string owner = First(_ctx.Project.EffectiveOwner(lot), blank);
        string ownerDoc = First(_ctx.Project.EffectiveDocumento(lot), "____________________");
        string matricula = First(_ctx.Project.EffectiveMatricula(lot), "________");
        string endereco = First(lot.Endereco, blank);
        string cidade = string.IsNullOrWhiteSpace(info.Municipio) ? "________________" : info.Municipio + (string.IsNullOrWhiteSpace(info.UF) ? "" : " – " + info.UF);
        string dataTxt = date is DateTime d ? ValueFormatter.DateLong(d) : "____ de ______________ de ______";
        string localData = (string.IsNullOrWhiteSpace(info.Municipio) ? "________________" : cidade) + ", " + dataTxt;
        string tecnico = string.IsNullOrWhiteSpace(tech.Nome) ? "responsável técnico" : $"{tech.Nome}{(string.IsNullOrWhiteSpace(tech.Profissao) ? "" : ", " + tech.Profissao)}{(string.IsNullOrWhiteSpace(tech.Registro) ? "" : $", {tech.Conselho} {tech.Registro}")}";
        var def = _ctx.Coords.HasGeoreference ? (_ctx.Settings.Memorial.CoordinateSystems.FirstOrDefault() ?? CrsDef.Utm()) : CrsDef.ProjectLocalDef();
        static XElement Section(string t) => Wml.Paragraph(new ParaSpec { SpaceBeforePt = 10, SpaceAfterPt = 4, KeepNext = true, LineSpacing = 1.15 },
            new RunSpec(t, true));

        for (int gi = 0; gi < groups.Count; gi++)
        {
            var g = groups[gi];
            // Título
            body.Add(Wml.Paragraph(new ParaSpec { Align = ParaAlign.Center, SpaceAfterPt = 4, LineSpacing = 1.0, PageBreakBefore = gi > 0 },
                new RunSpec("DECLARAÇÃO DE ANUÊNCIA DE CONFRONTANTE", true, SizePt: 14)));
            body.Add(Wml.Paragraph(new ParaSpec { Align = ParaAlign.Center, SpaceAfterPt = 18, LineSpacing = 1.0 },
                new RunSpec("(concordância de limites e confrontações)", SizePt: 12)));

            string confName = g.Lote is { } nl && !string.IsNullOrWhiteSpace(nl.Proprietario) ? nl.Proprietario : (g.Tipo == ConfrontanteTipo.Texto ? g.Nome : blank);
            string confDoc = g.Lote is { } dl && !string.IsNullOrWhiteSpace(dl.Documento) ? dl.Documento : "____________________";
            string confImovel = g.Tipo switch
            {
                ConfrontanteTipo.Lote when g.Lote is not null => g.Lote.DisplayName + (_ctx.Project.EffectiveMatricula(g.Lote) is { Length: > 0 } gm ? $" – matrícula nº {gm}" : " – matrícula nº ________"),
                ConfrontanteTipo.Via => $"{g.Nome} (logradouro público)",
                _ => "Imóvel confrontante – matrícula nº ________",
            };

            // Quadros: o imóvel e o confrontante
            body.Add(Section("1. IMÓVEL OBJETO DO LEVANTAMENTO"));
            body.AddRange(MemorialGenerator.FieldLines(new (string, string, bool)[]
            {
                ("Imóvel", lot.DisplayName, true), ("Matrícula nº", matricula, true),
                ("Endereço", $"{endereco}, {cidade}", true),
                ("Proprietário(s)", owner, true), ("CPF/CNPJ", ownerDoc, true),
            }));
            body.Add(Section("2. CONFRONTANTE"));
            body.AddRange(MemorialGenerator.FieldLines(new (string, string, bool)[]
            {
                ("Nome", confName, true), ("CPF/CNPJ", confDoc, true), ("Imóvel", confImovel, true),
            }));

            // Declaração
            body.Add(Section("3. DECLARAÇÃO"));
            body.Add(Wml.Paragraph(text,
                new RunSpec("Eu, "), new RunSpec(confName, true),
                new RunSpec(", acima qualificado(a), na qualidade de proprietário(a) ou possuidor(a) do imóvel confrontante, DECLARO, para os devidos fins de direito, " +
                            "que concordo com os limites e as confrontações apurados no levantamento e no memorial descritivo do imóvel "),
                new RunSpec(lot.DisplayName, true),
                new RunSpec($", elaborados por {tecnico}, especialmente quanto à divisa comum entre os dois imóveis, assim descrita:")));

            // Divisa comum
            body.Add(Wml.Paragraph(new ParaSpec { Align = ParaAlign.Center, SpaceBeforePt = 6, SpaceAfterPt = 4, KeepNext = true, LineSpacing = 1.0 },
                new RunSpec("DIVISA COMUM", true, SizePt: 11)));
            var rows = new List<IReadOnlyList<CellSpec>>
            {
                new List<CellSpec>
                {
                    new("Segmento", true, ParaAlign.Center), new("Lado", true, ParaAlign.Center),
                    new(_fmt.F.AngleStyle == Settings.AngleStyle.Rumo ? "Rumo" : "Azimute", true, ParaAlign.Center),
                    new("Distância", true, ParaAlign.Center), new("Coordenadas do início e do fim", true, ParaAlign.Center),
                },
            };
            foreach (var s in g.Segments)
            {
                string Coord(VertexReport v)
                {
                    var c = _ctx.Coords.ToCrs(v.Internal, def);
                    if (c is null) return "–";
                    var (a, b) = _fmt.Columns(c.Value, def);
                    return b.Length == 0 ? $"{v.Name}: {a}" : $"{v.Name}: {a}  {b}";
                }
                rows.Add(new List<CellSpec>
                {
                    new($"{s.From.Name} – {s.To.Name}", false, ParaAlign.Center),
                    new(s.Lado == LadoLote.Automatico ? "–" : LadoInfo.Label(s.Lado), false, ParaAlign.Center),
                    new(_fmt.Angle(s.Az), false, ParaAlign.Center),
                    new(s.IsArc ? $"D={_fmt.Distance(s.Dist)} R={_fmt.Distance(s.Radius ?? 0)}" : _fmt.Distance(s.Dist), false, ParaAlign.Center),
                    new(Coord(s.From) + "\n" + Coord(s.To), false, ParaAlign.Left),
                });
            }
            body.Add(Wml.Table(rows, new List<double> { 2.2, 2.6, 2.3, 2.5, 6.4 }, fontPt: 9.5, cellPadTopPt: 2));
            body.Add(Wml.Paragraph(new ParaSpec { SpaceBeforePt = 4, SpaceAfterPt = 8, LineSpacing = 1.0 },
                new RunSpec($"Extensão total da divisa comum: {_fmt.Distance(g.Length)}. Coordenadas: {def.ShortName(_ctx.Coords.AutoZone)}.", SizePt: 10)));
            var closing = new ParaSpec { Align = ParaAlign.Justify, SpaceAfterPt = 6, LineSpacing = 1.5, FirstLineIndentCm = 1.25, KeepNext = true };
            body.Add(Wml.Paragraph(closing, new RunSpec("Declaro, ainda, que não existe litígio, contestação ou ação judicial quanto aos limites acima descritos, autorizando a utilização desta declaração perante o Cartório de Registro de Imóveis, a Prefeitura Municipal e demais órgãos competentes.")));
            // Fecho, data e assinaturas juntos na mesma folha.
            body.Add(Wml.Paragraph(closing, new RunSpec("Por ser expressão da verdade, firmo a presente declaração.")));
            body.Add(Wml.Paragraph(new ParaSpec { Align = ParaAlign.Right, SpaceBeforePt = 6, SpaceAfterPt = 0, KeepNext = true }, new RunSpec(localData)));

            // Assinaturas em grade, sem linhas de tabela (confrontante e cônjuge; proprietário; testemunhas).
            body.Add(SignatureGrid(new[]
            {
                (confName, $"Confrontante\nCPF/CNPJ: {confDoc}"),
                ("Cônjuge do confrontante (se houver)", "Nome: ______________________\nCPF: ______________________"),
                (owner, $"Proprietário(s) do imóvel\nCPF/CNPJ: {ownerDoc}"),
                ("Cônjuge do proprietário (se houver)", "Nome: ______________________\nCPF: ______________________"),
                ("1ª Testemunha", "Nome: ______________________\nCPF: ______________________"),
                ("2ª Testemunha", "Nome: ______________________\nCPF: ______________________"),
            }));
            body.Add(Wml.Paragraph(new ParaSpec { Align = ParaAlign.Justify, SpaceBeforePt = 10, LineSpacing = 1.0 },
                new RunSpec("Observação: ", true, SizePt: 10),
                new RunSpec("as assinaturas deverão ter firma reconhecida, quando exigido pelo Cartório de Registro de Imóveis. Anexo: planta do imóvel.", SizePt: 10)));
        }
        return DocxPackage.Create(body, title: "Declaração de anuência de confrontantes", footerText: $"Declaração de anuência de confrontante – {lot.DisplayName}");
    }

    /// <summary>Assinaturas em duas colunas: linha, nome em negrito e as linhas de baixo. Itens vazios deixam o espaço em branco.</summary>
    private static XElement SignatureGrid(IReadOnlyList<(string Name, string Detail)> items)
    {
        var rows = new List<IReadOnlyList<CellSpec>>();
        for (int i = 0; i < items.Count; i += 2)
        {
            var pair = items.Skip(i).Take(2).ToList();
            CellSpec Cell(int k, Func<(string Name, string Detail), (string Text, bool Bold, double Size, string? Color)> f)
            {
                if (k >= pair.Count || pair[k].Name.Length == 0) return new CellSpec("");
                var (t, b, sz, c) = f(pair[k]);
                return new CellSpec(t, b, ParaAlign.Center) { SizePt = sz, Color = c };
            }
            // Espaço para assinar (linha vazia alta), depois a linha.
            rows.Add(new List<CellSpec> { new("") { SizePt = 22 }, new(""), new("") });
            rows.Add(new List<CellSpec> { Cell(0, _ => ("_________________________________", false, 11, null)), new(""), Cell(1, _ => ("_________________________________", false, 11, null)) });
            rows.Add(new List<CellSpec> { Cell(0, x => (x.Name, true, 11, null)), new(""), Cell(1, x => (x.Name, true, 11, null)) });
            rows.Add(new List<CellSpec> { Cell(0, x => (x.Detail, false, 9.5, null)), new(""), Cell(1, x => (x.Detail, false, 9.5, null)) });
        }
        return Wml.Table(rows, new List<double> { 7.7, 0.6, 7.7 }, headerRepeat: false, fontPt: 9, keepTogether: true, borders: false, cellPadTopPt: 0.5);
    }

    private static string First(params string?[] s) => s.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? "";
}
