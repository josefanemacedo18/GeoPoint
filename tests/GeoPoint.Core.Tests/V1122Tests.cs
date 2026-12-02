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
        var ctx = TestProjects.Context(p, s => { s.Sheets.RotuloLote = false; });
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
}
