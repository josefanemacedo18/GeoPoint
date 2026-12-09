using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using GeoPoint.Core.Calc;
using GeoPoint.Core.Export;
using GeoPoint.Core.Geometry;
using GeoPoint.Core.Memorial;
using GeoPoint.Core.Model;
using GeoPoint.Core.Office;
using GeoPoint.Core.Processes;
using GeoPoint.Core.Sheets;
using GeoPoint.Core.Urban;
using Xunit;

namespace GeoPoint.Core.Tests;

/// <summary>1.18: processos de lotes e glebas (19 procedimentos), SIGEF, documentos e pranchas de A4 a A0.</summary>
public class V118Tests
{
    // ------------------------------------------------------------------ pranchas A4 a A0

    public static IEnumerable<object[]> AllPapers() =>
        from p in SheetTemplate.Papers
        from o in new[] { SheetOrientation.Retrato, SheetOrientation.Paisagem }
        select new object[] { p, o };

    [Theory]
    [MemberData(nameof(AllPapers))]
    public void DefaultTemplate_EveryPaperAndOrientation_IsValid(string paper, SheetOrientation o)
    {
        var t = SheetTemplate.Default(o, paper);
        Assert.Equal(paper, t.Paper);
        Assert.Empty(t.Validate());
        var (w, h) = t.PaperSize();
        Assert.Equal(o == SheetOrientation.Paisagem, w > h);
        // Blocos dentro da moldura, mapa com a maior parte da folha.
        var f = t.Frame();
        foreach (var b in t.Blocks.Where(b => b.Visible && b.W > 0))
        {
            Assert.True(b.X >= f.X0 - 0.01 && b.Y >= f.Y0 - 0.01 && b.X + b.W <= f.X1 + 0.01 && b.Y + b.H <= f.Y1 + 0.01, $"{paper} {o} {b.Kind}");
        }
        var m = t.MapRect();
        Assert.True(m.Width * m.Height > f.Width * f.Height * 0.5, $"{paper} {o}: mapa pequeno");
    }

    [Fact]
    public void PaperSizes_FollowIso216_IncludingA0()
    {
        Assert.Equal((841.0, 1189.0), SheetTemplate.PaperDims("A0"));
        Assert.Equal((594.0, 841.0), SheetTemplate.PaperDims("a1"));
        Assert.Equal((210.0, 297.0), SheetTemplate.PaperDims("Carta"));
        var t = SheetTemplate.Default(SheetOrientation.Paisagem, "A0");
        Assert.Equal((1189.0, 841.0), t.PaperSize());
        Assert.Equal("A4", SheetTemplate.NormalizePaper(" xx "));
        Assert.Equal("A0", SheetTemplate.NormalizePaper(" a0 "));
    }

    [Fact]
    public void TextsMarginsAndNorth_GrowWithThePaper()
    {
        var a4 = SheetTemplate.Default(); var a0 = SheetTemplate.Default(SheetOrientation.Retrato, "A0");
        Assert.Equal(3.5, a4.Styles.TituloMm);
        Assert.Equal(7.0, a0.Styles.TituloMm);   // raiz de 4 = 2
        Assert.Equal(3.2, a0.Styles.TabelaMm);
        Assert.Equal(7, a4.Margin); Assert.Equal(10, a0.Margin);       // NBR 10068
        Assert.Equal(25, a0.MarginLeft);
        Assert.Equal(28, a0.NorthSizeMm);
        double prev = 0;
        foreach (var p in SheetTemplate.Papers) { var s = SheetTemplate.DefaultStyles(p).TituloMm; Assert.True(s > prev); prev = s; }
    }

    [Fact]
    public void ChangePaper_RebuildsBlocks_KeepsTitlesAndScalesTexts()
    {
        var t = SheetTemplate.Default();
        t.Blocks.First(b => b.Kind == SheetBlockKind.Registro).Title = "MEU REGISTRO";
        t.Blocks.First(b => b.Kind == SheetBlockKind.Observacoes).Visible = false;
        t.Styles.TituloMm = 4.0;
        t.ChangePaper("A2", SheetOrientation.Paisagem);
        Assert.Equal("A2", t.Paper);
        Assert.Equal(SheetOrientation.Paisagem, t.Orientation);
        Assert.Equal("MEU REGISTRO", t.Blocks.First(b => b.Kind == SheetBlockKind.Registro).Title);
        Assert.InRange(t.Styles.TituloMm, 5.6, 5.7);   // 4 × √2
        Assert.Empty(t.Validate());
        Assert.Equal(7, t.Margin);
        t.ChangePaper("A0", SheetOrientation.Retrato);
        Assert.Equal(10, t.Margin);
        Assert.Empty(t.Validate());
        // Margem escolhida pelo usuário não é trocada.
        var u = SheetTemplate.Default(); u.Margin = 12; u.ChangePaper("A1", SheetOrientation.Retrato);
        Assert.Equal(12, u.Margin);
        // Sem reescalar: os textos ficam.
        var v = SheetTemplate.Default(); v.ChangePaper("A0", SheetOrientation.Paisagem, rescaleText: false);
        Assert.Equal(3.5, v.Styles.TituloMm);
    }

    [Fact]
    public void Library_OffersEveryPaperInBothOrientations()
    {
        var dir = Path.Combine(Path.GetTempPath(), "gp-tpl-" + Guid.NewGuid().ToString("N"));
        try
        {
            var all = SheetTemplateLibrary.LoadAll(dir);
            foreach (var p in SheetTemplate.Papers)
                foreach (var o in new[] { SheetOrientation.Retrato, SheetOrientation.Paisagem })
                    Assert.Contains(all, t => t.Paper == p && t.Orientation == o && t.Name == SheetTemplate.DefaultName(o, p));
            Assert.Equal("GeoPoint – Padrão", all[0].Name);   // o A4 retrato continua o primeiro (compatível)
            Assert.Equal(10, all.Select(t => t.Name).Distinct().Count());
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Theory]
    [MemberData(nameof(AllPapers))]
    public void Render_EveryPaper_KeepsEverythingOnThePaper(string paper, SheetOrientation o)
    {
        var t = SheetTemplate.Default(o, paper);
        var map = t.MapRect();
        var table = SheetContent.SampleTable(t.Styles);
        var fit = MapFit.Fit(map, 46, 42, t.DrawingMarginMm, (table.Width, table.Height), SheetRenderer.NorthRect(t), t.TableCorner, t.ScaleList);
        double k = 1000.0 / fit.Scale;
        var prims = SheetRenderer.Render(new SheetRenderInput
        {
            Template = t, Content = SheetContent.Sample(), Scale = fit.Scale,
            CrsAt = q => (235140 + (q.X - map.X0) / k, 9299280 + (q.Y - map.Y0) / k), Table = table, TableRect = fit.Table,
        });
        var (w, h) = t.PaperSize();
        foreach (var l in prims.OfType<PLine>())
            Assert.True(l.A.X >= -0.01 && l.A.Y >= -0.01 && l.A.X <= w + 0.01 && l.A.Y <= h + 0.01, $"{paper} {o}: linha fora do papel");
        foreach (var x in prims.OfType<PText>())
            Assert.True(x.At.X >= 0 && x.At.Y >= 0 && x.At.X <= w && x.At.Y <= h, $"{paper} {o}: texto fora do papel ({x.Text})");
        Assert.Contains(prims.OfType<PText>(), x => x.Text.Contains("SITUAÇÃO", StringComparison.OrdinalIgnoreCase));
    }

    // ------------------------------------------------------------------ catálogo e migração

    [Fact]
    public void Catalog_Has19Procedures_WithUniqueKeysAndChecklists()
    {
        Assert.Equal(19, ProcedureCatalog.All.Count);
        Assert.Equal(19, ProcedureCatalog.All.Select(d => d.Key).Distinct().Count());
        foreach (var d in ProcedureCatalog.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(d.Nome));
            Assert.NotEmpty(d.Documentos);
            Assert.Equal(d.Documentos.Count, d.Documentos.Select(c => c.Key).Distinct().Count());
            Assert.Same(d, ProcedureCatalog.Find(d.Key));
        }
    }

    [Fact]
    public void Migration_CreatesProcessFromSituacao_AndIsIdempotent()
    {
        var a = TestProjects.Rect(0, 0, 10, 30, "01");
        var p = TestProjects.Project(a);
        p.SchemaVersion = 1;
        p.Fase.Situacao = "Desdobro";
        Assert.True(ProcessMigration.NeedsMigration(p));
        Assert.True(ProcessMigration.Migrate(p));
        Assert.False(ProcessMigration.NeedsMigration(p));
        Assert.Equal("desdobro", p.Processo!.ProcedureKey);
        int n = p.Processos.Count;
        Assert.False(ProcessMigration.Migrate(p));
        Assert.Equal(n, p.Processos.Count);
        Assert.NotEmpty(p.Audit);
    }

    [Fact]
    public void Normalize_FixesNullListsFromOldOrHandEditedFiles()
    {
        var p = TestProjects.Project(TestProjects.Rect(0, 0, 10, 30, "01"));
        p.Processos = null!; p.Servidoes = null!; p.Condominios = null!; p.Lots[0].Certidoes = null!; p.Lots[0].Titulo = null!;
        ProcessMigration.Normalize(p);
        Assert.NotNull(p.Processos); Assert.NotNull(p.Servidoes); Assert.NotNull(p.Condominios);
        Assert.NotNull(p.Lots[0].Certidoes); Assert.NotNull(p.Lots[0].Titulo);
    }

    // ------------------------------------------------------------------ INCRA / SIGEF

    [Theory]
    [InlineData("AB12-M-0001", true)]
    [InlineData("ab12-p-12", false)]
    [InlineData("AB12-X-0001", false)]
    [InlineData("AB1-M-0001", false)]
    [InlineData("AB12-V-12345678", false)]
    public void VertexCode_FollowsTheIncraPattern(string code, bool ok) => Assert.Equal(ok, IncraRules.IsValidCode(code));

    [Fact]
    public void Precision_FollowsTheIncraTable()
    {
        Assert.Equal(0.5, IncraRules.PrecisaoMaxima("PG1", "M", new[] { "LA" }));
        Assert.Equal(3.0, IncraRules.PrecisaoMaxima("PG1", "P", new[] { "LN" }));
        Assert.Equal(7.5, IncraRules.PrecisaoMaxima("PS1", "V", new[] { "LN" }));
        // Vértice em limite artificial e natural: vale a mais exigente.
        Assert.Equal(0.5, IncraRules.PrecisaoMaxima("PS1", "V", new[] { "LN", "LA" }));
        Assert.Equal(5.0, IncraRules.SigmaP(3, 4), 9);
        Assert.Equal("AB12-M-0003", IncraRules.MakeCode("ab12", "M", 3).Replace("0003", "0003"));
        Assert.Equal(4, IncraRules.NextSequence(new[] { "AB12-M-0001", "AB12-M-0003", "AB12-P-0009", "ZZ99-M-0050" }, "AB12", "M"));
    }

    [Theory]
    [InlineData(-47.5, true, "47 30 00,000 W")]
    [InlineData(-6.3375, false, "06 20 15,000 S")]
    [InlineData(-47.99999999, true, "48 00 00,000 W")]
    [InlineData(10.25, false, "10 15 00,000 N")]
    public void Dms_UsesSigefFormat(double deg, bool lon, string expected) => Assert.Equal(expected, SigefOds.Dms(deg, lon));

    private static (ParcelProject p, LotRecord a, LotRecord b) TwoLots()
    {
        var a = TestProjects.Rect(0, 0, 12, 30, "01");
        var b = TestProjects.Rect(12, 0, 12, 30, "02");
        var p = TestProjects.Project(a, b);
        p.LotDataVersion = 2;
        a.SetOwners(new[] { new OwnerRecord { Nome = "Proprietária Exemplo", Documento = "000.000.000-00" } });
        b.SetOwners(new[] { new OwnerRecord { Nome = "Vizinho Exemplo", Documento = "111.111.111-11" } });
        a.Matricula = "1001"; b.Matricula = "1002";
        return (p, a, b);
    }

    private static Dictionary<string, string> ReadOds(byte[] ods, out string firstEntry, out CompressionLevel? _)
    {
        _ = null;
        using var zip = new ZipArchive(new MemoryStream(ods));
        firstEntry = zip.Entries[0].FullName;
        var res = new Dictionary<string, string>();
        foreach (var e in zip.Entries) { using var r = new StreamReader(e.Open()); res[e.FullName] = r.ReadToEnd(); }
        return res;
    }

    [Fact]
    public void SigefOds_HasTheTemplateLayout_AndClockwiseVertices()
    {
        var (p, a, _) = TwoLots();
        var ctx = TestProjects.Context(p);
        var res = SigefOds.Build(ctx, new[] { a });
        var files = ReadOds(res.Bytes, out var first, out _);
        Assert.Equal("mimetype", first);
        Assert.Equal(OdsWriter.MimeType, files["mimetype"]);
        Assert.Contains("META-INF/manifest.xml", files.Keys);
        // O mimetype tem de ir sem compressão (exigência do formato OpenDocument).
        using (var zip = new ZipArchive(new MemoryStream(res.Bytes)))
            Assert.Equal(zip.Entries[0].Length, zip.Entries[0].CompressedLength);
        var x = XDocument.Parse(files["content.xml"]);
        XNamespace table = "urn:oasis:names:tc:opendocument:xmlns:table:1.0";
        var sheets = x.Descendants(table + "table").Select(t => (string?)t.Attribute(table + "name")).ToList();
        Assert.Equal(new[] { "identificacao", "perimetro_1" }, sheets);
        string content = files["content.xml"];
        Assert.Contains("Porto Franco-MA", content);
        Assert.Contains("Proprietária Exemplo", content);
        Assert.Contains("Método Posicionamento", content);
        Assert.Contains(" W<", content);   // longitude oeste
        // Sem marcos cadastrados: avisos de pendência (método/tipo), não erro.
        Assert.NotEmpty(res.Warnings);
    }

    [Fact]
    public void SigefOds_WithoutGeoreference_Throws()
    {
        var (p, a, _) = TwoLots();
        p.Reference = new GeoReferenceRecord();
        Assert.Throws<InvalidOperationException>(() => SigefOds.Build(TestProjects.Context(p), new[] { a }));
    }

    // ------------------------------------------------------------------ retificação

    [Fact]
    public void Retificacao_FlagsChangedSidesOnly_AndTheirConfrontantes()
    {
        var (p, a, _) = TwoLots();
        var ctx = TestProjects.Context(p);
        var rep = ctx.Report(a);
        var r0 = Retificacao.Analyze(ctx, a);
        Assert.Contains(r0.Avisos, w => w.Contains("Informe as medidas"));
        a.AreaTitulo = 360;   // confere com 12 × 30
        a.Titulo = new TitleRecord { Frente = 12, Fundos = 12, LateralDireita = 30, LateralEsquerda = 30 };
        var r1 = Retificacao.Analyze(ctx, a);
        Assert.DoesNotContain(r1.Linhas.Where(l => l.Lado is not null && l.Titulo is not null), l => l.Alterada && rep.Segments.Any(s => s.Lado == l.Lado));
        a.AreaTitulo = 300;
        var r2 = Retificacao.Analyze(ctx, a);
        Assert.True(r2.Linhas.Single(l => l.IsArea).Alterada);
        Assert.Equal(60, r2.Linhas.Single(l => l.IsArea).Diferenca!.Value, 6);
    }

    [Fact]
    public void Retificacao_WithoutSides_DoesNotReportMinus100Percent_AndWithTestadaCompares()
    {
        var (p, a, _) = TwoLots();
        a.Titulo = new TitleRecord { Frente = 12, Fundos = 10, LateralDireita = 30, LateralEsquerda = 29 };
        var ctx = TestProjects.Context(p);
        var r = Retificacao.Analyze(ctx, a);
        Assert.All(r.Linhas.Where(l => l.Lado is not null), l => { Assert.True(l.SemLevantamento); Assert.Null(l.Percentual); Assert.Equal("lado não definido", l.Situacao); });
        Assert.Contains(r.Avisos, w => w.Contains("marque a testada"));
        // Com a testada (y = 0) os lados são calculados: frente confere, fundos alterado (12 × 10, acima da tolerância).
        a.EdgeInfos.Add(new EdgeInfo { MX = 6, MY = 0, Confrontante = "Rua E", Testada = true });
        var r2 = Retificacao.Analyze(TestProjects.Context(p), a);
        var frente = r2.Linhas.Single(l => l.Lado == LadoLote.Frente);
        var fundos = r2.Linhas.Single(l => l.Lado == LadoLote.Fundos);
        Assert.False(frente.SemLevantamento);
        Assert.False(frente.Alterada);
        Assert.True(fundos.Alterada);
        Assert.Equal(2, fundos.Diferenca!.Value, 6);
    }

    // ------------------------------------------------------------------ condomínio

    [Fact]
    public void CondominioEdilicio_FractionsSumTo100_AndCommonAreaIsShared()
    {
        var t = TestProjects.Rect(0, 0, 20, 30, "T");
        var p = TestProjects.Project(t);
        var c = new CondominioRecord
        {
            FaseId = p.Fase.Id, TerrenoLotId = t.Id, AreaComumConstruida = 30, Criterio = FracaoCriterio.AreaRealTotal,
            Unidades = { new UnitRecord { Nome = "Apto 101", AreaPrivativa = 60 }, new UnitRecord { Nome = "Apto 102", AreaPrivativa = 90 }, new UnitRecord { Nome = "Apto 201", AreaPrivativa = 150 } },
        };
        var r = Condominio.Compute(TestProjects.Context(p), c);
        Assert.Empty(r.Problemas);
        Assert.Equal(1.0, r.SomaFracoes, 9);
        Assert.Equal(30, r.TotalComum, 6);
        Assert.Equal(6, r.Unidades[0].AreaComum, 6);    // 30 × 60/300
        Assert.Equal(0.2, r.Unidades[0].Fracao, 9);
        Assert.Equal(600 * 0.5, r.Unidades[2].QuotaTerreno, 6);
        // Manual com soma errada: problema.
        c.Criterio = FracaoCriterio.Manual;
        c.Unidades.ForEach(u => u.Fracao = 0.3);
        Assert.Contains(Condominio.Compute(TestProjects.Context(p), c).Problemas, x => x.Contains("somam"));
    }

    [Fact]
    public void CondominioLotes_FindsUnitsInsideTheGleba()
    {
        var g = TestProjects.Rect(0, 0, 30, 30, "G", uso: LotUse.Gleba);
        var u1 = TestProjects.Rect(0, 0, 15, 20, "U1", uso: LotUse.UnidadePrivativa);
        var u2 = TestProjects.Rect(15, 0, 15, 20, "U2", uso: LotUse.UnidadePrivativa);
        var via = TestProjects.Rect(0, 20, 30, 10, "V", uso: LotUse.AreaComum);
        var p = TestProjects.Project(g, u1, u2, via);
        var r = Condominio.Compute(TestProjects.Context(p), new CondominioRecord { Tipo = CondominioTipo.Lotes, TerrenoLotId = g.Id, Criterio = FracaoCriterio.AreaPrivativa });
        Assert.Equal(2, r.Unidades.Count);
        Assert.Single(r.AreasComuns);
        Assert.Equal(0.5, r.Unidades[0].Fracao, 9);
        Assert.Equal(150, r.Unidades[0].AreaComum, 6);
        Assert.Empty(r.Problemas);
    }

    // ------------------------------------------------------------------ remembramento / contiguidade

    [Fact]
    public void Contiguity_DetectsSeparatedLots_AndDifferentOwners()
    {
        var (p, a, b) = TwoLots();
        var far = TestProjects.Rect(100, 0, 10, 10, "03");
        p.Lots.Add(far);
        Assert.True(Contiguity.Touch(a, b));
        Assert.False(Contiguity.Touch(a, far));
        Assert.Equal(2, Contiguity.Components(new[] { a, b, far }).Count);
        var probs = Contiguity.CheckMerge(p, new[] { a, b });
        Assert.Contains(probs, x => x.Contains("propriet", StringComparison.OrdinalIgnoreCase));
    }

    // ------------------------------------------------------------------ servidão

    [Fact]
    public void Servidao_EquivalentRectangle()
    {
        var (l, c) = Servidao.Dimensions(4 * 25, 2 * (4 + 25), null);
        Assert.Equal(4, l, 6); Assert.Equal(25, c, 6);
        var (l2, c2) = Servidao.Dimensions(100, 58, 5);
        Assert.Equal(5, l2); Assert.Equal(20, c2, 6);
    }

    // ------------------------------------------------------------------ validade de certidões

    [Fact]
    public void Validity_WarnsBeforeExpiry()
    {
        var (p, a, _) = TwoLots();
        var today = new DateTime(2026, 12, 9);
        a.Certidoes.Add(new CertidaoRecord { Tipo = "Certidão de inteiro teor", Emissao = today.AddDays(-25), Validade = today.AddDays(5) });
        a.Certidoes.Add(new CertidaoRecord { Tipo = "CND municipal", Validade = today.AddDays(90) });
        a.Certidoes.Add(new CertidaoRecord { Tipo = "Vencida", Validade = today.AddDays(-1) });
        var al = Validity.Alerts(p, today, 15);
        Assert.Equal(2, al.Count);
        Assert.Contains(al, x => x.DaysLeft == 5);
        Assert.Contains(al, x => x.DaysLeft == -1);
    }

    // ------------------------------------------------------------------ REURB

    [Fact]
    public void Reurb_FlagsOccupationAfterTheLegalCutoff()
    {
        var (p, a, _) = TwoLots();
        ProcessMigration.SetProcedure(p, "reurb");
        a.Ocupantes.Add(new OccupantRecord { Nome = "Ocupante Exemplo", InicioPosse = new DateTime(2018, 1, 1) });
        var issues = ProcessValidator.Validate(TestProjects.Context(p), new DateTime(2026, 12, 9));
        Assert.Contains(issues, i => i.Message.Contains("22/12/2016"));
    }

    // ------------------------------------------------------------------ textos editáveis

    [Fact]
    public void ProcessTexts_FillTokens_AndDropEmptyOptionalSections()
    {
        foreach (var e in ProcessTexts.Defaults) Assert.False(string.IsNullOrWhiteSpace(e.Texto), e.Key);
        var s = new GeoPoint.Core.Settings.GeoPointSettings();
        s.ProcessTexts["servidao.abertura"] = "Servidão de {FINALIDADE}[, prazo {PRAZO}].";
        Assert.Equal("Servidão de passagem.", ProcessTexts.Fill(s, "servidao.abertura", new Dictionary<string, string> { ["FINALIDADE"] = "passagem", ["PRAZO"] = "" }));
        Assert.Equal("Servidão de passagem, prazo perpétuo.", ProcessTexts.Fill(s, "servidao.abertura", new Dictionary<string, string> { ["FINALIDADE"] = "passagem", ["PRAZO"] = "perpétuo" }));
        // Texto vazio nas Configurações = volta o padrão.
        s.ProcessTexts["servidao.abertura"] = "  ";
        Assert.Equal(ProcessTexts.Find("servidao.abertura")!.Texto, ProcessTexts.Get(s, "servidao.abertura"));
    }

    // ------------------------------------------------------------------ documentos e pacote

    private static string DocText(byte[] docx)
    {
        using var zip = new ZipArchive(new MemoryStream(docx));
        using var r = new StreamReader(zip.GetEntry("word/document.xml")!.Open());
        var x = XDocument.Parse(r.ReadToEnd());
        XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        return string.Concat(x.Descendants(w + "t").Select(t => t.Value));
    }

    [Fact]
    public void Documents_AreGeneratedForEveryProcedure_WithoutErrors()
    {
        var (p, a, b) = TwoLots();
        a.AreaTitulo = 350; a.Titulo = new TitleRecord { Frente = 12, Fundos = 12 };
        var ctx = TestProjects.Context(p);
        var docs = new ProcessDocs(ctx);
        var gen = new MemorialGenerator(ctx, new MemorialPhrases());
        var date = new DateTime(2026, 12, 9);
        var ret = gen.Generate(docs.Retificacao(a, date));
        string t = DocText(ret);
        Assert.Contains("350", t);
        Assert.Contains("Vizinho Exemplo".ToUpperInvariant(), t.ToUpperInvariant());
        foreach (var def in ProcedureCatalog.All)
        {
            ProcessMigration.SetProcedure(p, def.Key);
            Assert.NotEmpty(gen.Generate(docs.Parcelamento(def, date)));
            Assert.NotEmpty(docs.Relatorio(date, ProcessValidator.Validate(ctx, date)));
        }
        Assert.NotEmpty(gen.Generate(docs.Georref(new[] { a }, date, demarcacao: true)));
        // Sem edificação a averbar: mensagem clara (não gera documento vazio).
        var ex = Assert.Throws<InvalidOperationException>(() => docs.Averbacao(a, date));
        Assert.Contains("edificação", ex.Message);
        var bld = new BuildingRecord { FaseId = p.Fase.Id, LotId = a.Id, Nome = "Casa", Situacao = BuildingStatus.AAverbar, Alvara = "123/2026" };
        var pts = new[] { new Vec2(2, 5), new Vec2(10, 5), new Vec2(10, 15), new Vec2(2, 15) };
        for (int i = 0; i < 4; i++) bld.Outer.Add(EdgeDto.FromCurve(new LineCurve(pts[i], pts[(i + 1) % 4])));
        p.Buildings.Add(bld);
        var av = DocText(docs.Averbacao(a, date));
        Assert.Contains("123/2026", av);
        Assert.Contains("80,00", av);
        Assert.NotEmpty(docs.Descaracterizacao(a, date));
        var each = new AnuenciaGenerator(ctx).GenerateEach(a, AnuenciaGenerator.Groups(ctx, a, includeVias: false), date);
        Assert.Single(each);
    }

    [Fact]
    public void Excel_AndPackage_AreValidZips()
    {
        var (p, a, _) = TwoLots();
        ProcessMigration.SetProcedure(p, "retificacao");
        var ctx = TestProjects.Context(p);
        var xl = ProcessExcel.Build(ctx, new[] { a }, new DateTime(2026, 12, 9));
        using (var z = new ZipArchive(new MemoryStream(xl))) Assert.NotNull(z.GetEntry("xl/workbook.xml"));
        var items = ProcessPackage.Dedup(new[]
        {
            new ProcessPackage.Item("memorial.docx", new byte[] { 1 }),
            new ProcessPackage.Item("memorial.docx", new byte[] { 2 }),
            new ProcessPackage.Item("a/b:c?.docx", new byte[] { 3 }),
        });
        Assert.Equal(3, items.Select(i => i.Path).Distinct().Count());
        var zip = ProcessPackage.Zip(items, ProcessPackage.Readme("Retificação", items, new[] { "pendência X" }, new DateTime(2026, 12, 9)));
        using var zz = new ZipArchive(new MemoryStream(zip));
        Assert.Equal(4, zz.Entries.Count);
        Assert.Contains(zz.Entries, e => e.FullName.StartsWith("LEIA-ME", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void PackageBuilder_EveryProcedure_ProducesFilesOrClearPendencies()
    {
        var (p, a, b) = TwoLots();
        a.EdgeInfos.Add(new EdgeInfo { MX = 6, MY = 0, Confrontante = "Rua E", Testada = true });
        a.AreaTitulo = 340; a.Titulo = new TitleRecord { Frente = 12, Fundos = 12, LateralDireita = 28, LateralEsquerda = 28 };
        var date = new DateTime(2026, 12, 9);
        foreach (var def in ProcedureCatalog.All)
        {
            ProcessMigration.SetProcedure(p, def.Key);
            var ctx = TestProjects.Context(p);
            var r = ProcessPackageBuilder.Build(ctx, new MemorialPhrases(), null, new[] { a }, date);
            Assert.Contains(r.Items, i => i.Path.Contains("Relatório do processo"));
            Assert.Contains(r.Items, i => i.Path.EndsWith(".xlsx"));
            Assert.Equal(r.Items.Count, r.Items.Select(i => i.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.DoesNotContain(r.Pendencias, x => x.Contains("NullReference") || x.Contains("Object reference"));
            Assert.Contains("ASSINATURA DIGITAL", r.Readme);
            if (def.Key == "retificacao")
            {
                Assert.Contains(r.Items, i => i.Path.StartsWith("Memoriais/") && i.Path.Contains("retificação"));
                Assert.Contains(r.Items, i => i.Path.StartsWith("Anuências/"));   // laterais alteradas (28 × 30): carta do vizinho
            }
            if (def.Has(ProcFeature.Sigef)) Assert.Contains(r.Items, i => i.Path.EndsWith(".ods"));
            var zip = ProcessPackage.Zip(r.Items, r.Readme);
            using var z = new ZipArchive(new MemoryStream(zip));
            Assert.Equal(r.Items.Count + 1, z.Entries.Count);
        }
    }
}
