using System.IO.Compression;
using System.Xml.Linq;
using GeoPoint.Core.Memorial;
using GeoPoint.Core.Model;
using GeoPoint.Core.Office;
using Xunit;

namespace GeoPoint.Core.Tests;

/// <summary>1.17: memorial descritivo e anuência de confrontantes com layout formal de cartório.</summary>
public class V117Tests
{
    private static (LotRecord A, Calc.ProjectContext Ctx) Project()
    {
        var a = TestProjects.Rect(0, 0, 12, 30, "01");
        a.EdgeInfos.Add(new EdgeInfo { MX = 6, MY = 0, Confrontante = "Rua E", Testada = true });
        a.EdgeInfos.Add(new EdgeInfo { MX = 12, MY = 15, Confrontante = "Beltrano de Tal" });
        var b = TestProjects.Rect(12, 0, 12, 30, "02");
        var pj = TestProjects.Project(a, b);
        pj.LotDataVersion = 2;
        a.SetOwners(new[] { new OwnerRecord { Nome = "Fulano de Tal", Documento = "000.000.000-00" } });
        pj.Info.Municipio = "Cidade Exemplo"; pj.Info.UF = "MA";
        return (a, TestProjects.Context(pj));
    }

    private static List<XDocument> Parts(byte[] docx, string pattern)
    {
        using var z = new ZipArchive(new MemoryStream(docx));
        return z.Entries.Where(e => System.Text.RegularExpressions.Regex.IsMatch(e.FullName, pattern))
            .Select(e => { using var s = e.Open(); return XDocument.Load(s); }).ToList();
    }

    /// <summary>Preto e branco, Times New Roman, margens ABNT, rodapé "Folha X de Y", sem fundos coloridos.</summary>
    private static void AssertFormal(byte[] docx)
    {
        var W = Wml.W;
        var doc = Parts(docx, "^word/document.xml$").Single();
        Assert.Empty(doc.Descendants(W + "shd"));
        Assert.All(doc.Descendants(W + "color"), c => Assert.Equal("000000", (string?)c.Attribute(W + "val")));
        Assert.All(doc.Descendants(W + "pBdr").Descendants(), c => Assert.Equal("000000", (string?)c.Attribute(W + "color")));
        Assert.Empty(doc.Descendants(W + "i"));   // sem itálico
        var mar = doc.Descendants(W + "pgMar").Single();
        Assert.Equal("1701", (string?)mar.Attribute(W + "top"));    // 3 cm
        Assert.Equal("1701", (string?)mar.Attribute(W + "left"));   // 3 cm
        Assert.Equal("1134", (string?)mar.Attribute(W + "right"));  // 2 cm
        Assert.Equal("1134", (string?)mar.Attribute(W + "bottom")); // 2 cm
        var styles = Parts(docx, "^word/styles.xml$").Single();
        Assert.Equal("Times New Roman", (string?)styles.Descendants(W + "rFonts").First().Attribute(W + "ascii"));
        Assert.Equal("24", (string?)styles.Descendants(W + "sz").First().Attribute(W + "val"));   // 12 pt
        var footer = string.Concat(Parts(docx, "^word/footer1.xml$").Single().Descendants(W + "t").Select(t => t.Value));
        Assert.Contains("Folha", footer);
        Assert.DoesNotContain("Página", footer);
        Assert.All(doc.Descendants(W + "tblBorders").Descendants(), b =>
            Assert.True((string?)b.Attribute(W + "val") == "nil" || (string?)b.Attribute(W + "color") == "000000"));
    }

    [Fact]
    public void Memorial_HasFormalLayout()
    {
        var (a, ctx) = Project();
        var bytes = new MemorialGenerator(ctx, new MemorialPhrases()).Generate(new MemorialRequest { Kind = MemorialKind.Lotes, Lots = new() { a }, Date = new DateTime(2026, 12, 7) });
        AssertFormal(bytes);
        var text = ReportAndDocumentTests.DocText(bytes, out _);
        Assert.Contains("IDENTIFICAÇÃO DO IMÓVEL", text);
        Assert.Contains("PROPRIETÁRIO(S): Fulano de Tal", text);
        Assert.Contains("ÁREA: 360,00 m² (trezentos e sessenta metros quadrados)", text);
        Assert.Contains("com área de 360,00 m² (trezentos e sessenta metros quadrados)", text);
        Assert.Contains("É o que se tem a descrever", text);
        // 1.17.1: os confrontantes em negrito na descrição do perímetro (e o resto do texto normal).
        var W = Wml.W;
        var desc = Parts(bytes, "^word/document.xml$").Single().Descendants(W + "p")
            .First(p => string.Concat(p.Descendants(W + "t").Select(t => t.Value)).StartsWith("Inicia-se a descrição"));
        bool IsBold(XElement run) => run.Element(W + "rPr")?.Element(W + "b") is not null;
        var runs = desc.Elements(W + "r").Select(r => (Text: string.Concat(r.Elements(W + "t").Select(t => t.Value)), Bold: IsBold(r))).ToList();
        Assert.Contains(runs, r => r.Text == "Rua E" && r.Bold);
        Assert.Contains(runs, r => r.Text == "Beltrano de Tal" && r.Bold);
        Assert.All(runs.Where(r => r.Bold), r => Assert.True(r.Text is "Rua E" or "Beltrano de Tal"));
        Assert.DoesNotContain('\u0001', text);
        Assert.DoesNotContain('\u0002', text);
        // O quadro de identificação não é mais uma tabela: só restam os quadros de coordenadas e de segmentos.
        var doc = Parts(bytes, "^word/document.xml$").Single();
        Assert.Equal(2, doc.Descendants(Wml.W + "tbl").Count());
    }

    [Fact]
    public void Anuencia_HasFormalLayout()
    {
        var (a, ctx) = Project();
        var groups = AnuenciaGenerator.Groups(ctx, a, includeVias: false);
        var bytes = new AnuenciaGenerator(ctx).Generate(a, groups, new DateTime(2026, 12, 7));
        AssertFormal(bytes);
        var text = ReportAndDocumentTests.DocText(bytes, out _);
        Assert.Contains("1. IMÓVEL OBJETO DO LEVANTAMENTO", text);
        Assert.Contains("2. CONFRONTANTE", text);
        Assert.Contains("3. DECLARAÇÃO", text);
        Assert.Contains("DECLARO, para os devidos fins de direito", text);
        Assert.Contains("Por ser expressão da verdade, firmo a presente declaração.", text);
        // 1.17.1: só assinam o confrontante e o proprietário – sem cônjuges, testemunhas nem a observação sobre firma.
        Assert.DoesNotContain("Observação", text);
        Assert.DoesNotContain("Testemunha", text);
        Assert.DoesNotContain("Cônjuge", text);
        Assert.DoesNotContain("firma reconhecida", text);
        Assert.Contains("Cidade Exemplo – MA, 07 de dezembro de 2026", text);
    }

    [Theory]
    [InlineData(0, "zero")]
    [InlineData(1, "um")]
    [InlineData(16, "dezesseis")]
    [InlineData(21, "vinte e um")]
    [InlineData(100, "cem")]
    [InlineData(101, "cento e um")]
    [InlineData(360, "trezentos e sessenta")]
    [InlineData(1000, "mil")]
    [InlineData(1100, "mil e cem")]
    [InlineData(1250, "mil duzentos e cinquenta")]
    [InlineData(2020, "dois mil e vinte")]
    [InlineData(12500, "doze mil e quinhentos")]
    [InlineData(1000000, "um milhão")]
    [InlineData(2000300, "dois milhões e trezentos")]
    public void Extenso_Integers(long n, string expected) => Assert.Equal(expected, Extenso.Integer(n));

    [Theory]
    [InlineData(360.0, 2, "trezentos e sessenta metros quadrados")]
    [InlineData(360.5, 2, "trezentos e sessenta metros quadrados e cinquenta decímetros quadrados")]
    [InlineData(1.01, 2, "um metro quadrado e um decímetro quadrado")]
    [InlineData(0.25, 2, "vinte e cinco decímetros quadrados")]
    [InlineData(359.996, 2, "trezentos e sessenta metros quadrados")]
    [InlineData(360.4, 0, "trezentos e sessenta metros quadrados")]
    public void Extenso_Area(double m2, int decimals, string expected) => Assert.Equal(expected, Extenso.AreaM2(m2, decimals));
}
