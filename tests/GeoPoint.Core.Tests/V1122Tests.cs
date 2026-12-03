using GeoPoint.Core.Calc;
using GeoPoint.Core.Geometry;
using GeoPoint.Core.Memorial;
using GeoPoint.Core.Model;
using GeoPoint.Core.Sheets;
using Xunit;

namespace GeoPoint.Core.Tests;

/// <summary>1.12.2: rótulo dos lotes escolhido nas pranchas e lote estreito sem perder informações.</summary>
public class V1122Tests
{
    private static (ParcelProject p, LotRecord a, LotRecord b) Remembramento()
    {
        // Como no remembramento do exemplo: um triângulo grande e um lote estreito ao lado.
        var a = TestProjects.Poly("01", new Vec2(-40, 18), new Vec2(10, -10), new Vec2(17.2, 33.0));
        var b = TestProjects.Poly("02", new Vec2(10, -10), new Vec2(20, -15.5), new Vec2(17.7, 33.6), new Vec2(17.2, 33.0));
        var p = TestProjects.Project(a, b);
        p.LotDataVersion = 2;
        foreach (var l in new[] { a, b }) l.SetOwners(new[] { new OwnerRecord { Nome = "Proprietário Exemplo da Silva" } });
        a.Matricula = "7607"; b.Matricula = "7033";
        return (p, a, b);
    }

    [Fact]
    public void Label_WithoutLotName_StartsWithTheOwner()
    {
        var (p, a, _) = Remembramento();
        var ctx = TestProjects.Context(p);
        var fmt = new ValueFormatter(ctx.Settings.Format);
        var t = LotLabels.Text(ctx.Report(a), p, fmt, owner: true, matricula: true, perimeter: true, name: false);
        Assert.StartsWith("PROPRIETÁRIO EXEMPLO DA SILVA", t);
        Assert.DoesNotContain("Lote 01", t);
        Assert.Contains("MATRÍCULA: 7607", t);
        Assert.Contains("PERÍMETRO", t);
        // Tudo desligado: fica a identificação.
        Assert.Equal(a.DisplayName, LotLabels.Text(ctx.Report(a), p, fmt, false, false, false, false, false));
    }

    [Fact]
    public void SheetLabel_FollowsThePranchasChoice_AndNarrowLotKeepsEveryLine()
    {
        var (p, a, b) = Remembramento();
        var ctx = TestProjects.Context(p, s => { s.Sheets.RotuloLote = false; s.Sheets.Quadro = false; });
        var spec = new SheetSpec { Kind = SheetKind.Atual, Title = "SITUAÇÃO ATUAL", LotIds = { a.Id, b.Id } };
        var comp = SheetPreview.Compose(ctx, new[] { a, b }, spec, SheetTemplate.Default());
        var labels = comp.Plan.Texts.Where(x => x.Kind == AnnoTextKind.LotLabel).ToList();
        Assert.Equal(2, labels.Count);
        foreach (var l in labels)
        {
            string t = l.Text.Replace("\n", " ");
            Assert.DoesNotContain("Lote 0", t);
            Assert.Contains("MATRÍCULA", t);
            Assert.Contains("PERÍMETRO", t);
            Assert.Contains("ÁREA", t);
        }
    }

    [Fact]
    public void GeneralSheet_WithAreasTable_MovesMatriculaAndPerimeterToTheTable_AndOwnerIsNotRepeated()
    {
        var (p, a, b) = Remembramento();
        var ctx = TestProjects.Context(p);   // quadro de áreas ligado (padrão)
        var spec = new SheetSpec { Kind = SheetKind.Atual, Title = "SITUAÇÃO ATUAL", LotIds = { a.Id, b.Id }, QuadroIds = { a.Id, b.Id } };
        var comp = SheetPreview.Compose(ctx, new[] { a, b }, spec, SheetTemplate.Default());
        var labels = comp.Plan.Texts.Where(x => x.Kind == AnnoTextKind.LotLabel).Select(x => x.Text.Replace("\n", " ")).ToList();
        Assert.Equal(2, labels.Count);
        Assert.All(labels, t =>
        {
            Assert.Contains("ÁREA", t);
            Assert.DoesNotContain("MATRÍCULA", t);
            Assert.DoesNotContain("PERÍMETRO", t);
            Assert.DoesNotContain("PROPRIETÁRIO EXEMPLO", t);   // o mesmo dono nos dois: está no carimbo
        });
        var fmt = new ValueFormatter(ctx.Settings.Format);
        var quadro = SheetTable.Lots(new[] { a, b }, ctx, fmt, new SheetTextStyles());
        Assert.Contains("Matrícula", quadro.Header);
        Assert.Contains(quadro.Rows, r => r.Contains("7607"));
        Assert.Contains(quadro.Rows, r => r.Contains("7033"));
        Assert.Equal("TOTAL", quadro.Rows[^1][0]);
    }

    [Fact]
    public void TinySegment_HasNoDistanceLabel_AndIsAPendency()
    {
        // Retângulo 12 × 30 com um vértice a 1 cm do canto (trecho de 0,01 m).
        var lot = TestProjects.Poly("01", new Vec2(0, 0), new Vec2(12, 0), new Vec2(12, 30), new Vec2(11.99, 30), new Vec2(0, 30));
        var p = TestProjects.Project(lot);
        var ctx = TestProjects.Context(p);
        var spec = new SheetSpec { Kind = SheetKind.Atual, Title = "PLANTA", LotIds = { lot.Id }, CoordTable = true };
        var comp = SheetPreview.Compose(ctx, new[] { lot }, spec, SheetTemplate.Default());
        Assert.DoesNotContain(comp.Plan.Texts, x => x.Kind == AnnoTextKind.Distance && x.Text.StartsWith("0,01"));
        var content = SheetContent.Build(ctx, new ValueFormatter(ctx.Settings.Format), spec, new[] { lot }, ctx.Settings.DocumentCrs());
        Assert.Contains(content.Pendencias, x => x.Contains("provável erro de desenho"));
    }
}
