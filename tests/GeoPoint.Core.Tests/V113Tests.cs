using GeoPoint.Core.Geometry;
using GeoPoint.Core.Memorial;
using GeoPoint.Core.Model;
using GeoPoint.Core.Sheets;
using Xunit;

namespace GeoPoint.Core.Tests;

/// <summary>1.13: cor da hachura escolhida, carimbo (só o responsável técnico assina, título só com o procedimento).</summary>
public class V113Tests
{
    [Fact]
    public void ChosenHatchColor_IsUsedByTheSheetPalette()
    {
        var a = TestProjects.Rect(0, 0, 12, 30, "01");
        var b = TestProjects.Rect(12, 0, 12, 30, "02");
        b.HatchColor = "#2E8B57";
        var p = TestProjects.Project(a, b);
        var colors = new Dictionary<string, int> { [a.Id] = 0, [b.Id] = 1 };
        var pal = LotPalette.SheetPalette(p, colors);
        Assert.Equal(LotPalette.Of(0), pal[0]);                       // automática
        Assert.Equal(((byte)0x2E, (byte)0x8B, (byte)0x57), pal[1]);  // escolhida
        Assert.Equal(pal[1], LotPalette.For(b, 1));
        Assert.Equal("#2E8B57", LotPalette.ToHex(LotPalette.Parse("2e8b57")!.Value));
        Assert.Null(LotPalette.Parse("verde"));
        Assert.True(LotPalette.Similar((220, 60, 50), (225, 65, 55)));
        Assert.False(LotPalette.Similar((220, 60, 50), (40, 90, 210)));
        // A paleta curada não tem cores parecidas entre si.
        var named = LotPalette.Named;
        for (int i = 0; i < named.Length; i++)
            for (int j = i + 1; j < named.Length; j++)
                Assert.False(LotPalette.Similar((named[i].R, named[i].G, named[i].B), (named[j].R, named[j].G, named[j].B)), $"{named[i].Name} × {named[j].Name}");
    }

    [Fact]
    public void Sheet_OnlyTheTechnicianSigns()
    {
        var a = TestProjects.Rect(0, 0, 12, 30, "01");
        var p = TestProjects.Project(a);
        var ctx = TestProjects.Context(p);
        var c = SheetContent.Build(ctx, new ValueFormatter(ctx.Settings.Format), new SheetSpec { LotIds = new() { a.Id } }, new[] { a }, ctx.Settings.DocumentCrs());
        var sig = Assert.Single(c.Assinaturas);
        Assert.Contains("Responsável Técnico", sig[1]);
    }

    [Fact]
    public void OperationSheets_SubtitleIsJustTheProcedure()
    {
        var parent = TestProjects.Rect(0, 0, 24, 30, "01");
        parent.Status = LotStatus.Arquivado;
        var a = TestProjects.Rect(0, 0, 12, 30, "01-A");
        var b = TestProjects.Rect(12, 0, 12, 30, "01-B");
        var p = TestProjects.Project(parent, a, b);
        var op = new OperationRecord { Type = OperationType.Desmembramento, ParentIds = { parent.Id }, ChildIds = { a.Id, b.Id } };
        p.Operations.Add(op);
        var specs = SheetPlanner.ForOperation(p, op, new SheetRequest { IndividualProposta = true });
        Assert.All(specs, s => Assert.Equal("DESMEMBRAMENTO", s.Subtitle));
        Assert.Contains(specs, s => s.Title == "SITUAÇÃO PROPOSTA");
    }

    [Fact]
    public void EmptyOfficeBlock_GivesItsSpaceToTheSatelliteImage()
    {
        var t = SheetTemplate.Default();
        Assert.True(t.OfficeBlockEmpty());
        var blocks = t.LayoutBlocks();
        Assert.DoesNotContain(blocks, b => b.Kind == SheetBlockKind.Escritorio);
        var croqui = blocks.Single(b => b.Kind == SheetBlockKind.Croqui);
        var original = t.Block(SheetBlockKind.Croqui)!;
        Assert.True(croqui.H > original.H);
        t.OfficeName = "Escritório Exemplo";
        Assert.Contains(t.LayoutBlocks(), b => b.Kind == SheetBlockKind.Escritorio);
    }

    [Fact]
    public void TitleBlock_TitleSubtitleAndDate_NeverOverlap()
    {
        var t = SheetTemplate.Default();
        var content = SheetContent.Sample();
        content.Titulo = "SITUAÇÃO PROPOSTA – LOTE 01 (REMANESCENTE)";
        content.Subtitulo = "UNIFICAÇÃO DOS LOTES LUCAS ARAUJO MARINHO BRASIL, LUCAS ARAUJO MARINHO BRASIL";   // subtítulo longo antigo
        var prims = SheetRenderer.Render(new SheetRenderInput { Template = t, Content = content, Date = new DateTime(2026, 12, 3), SheetNumber = "GP-05" });
        var title = t.Block(SheetBlockKind.Titulo)!.Rect;
        var texts = prims.OfType<PText>().Where(x => title.Contains(x.At)).ToList();
        var date = texts.Single(x => x.Text.Contains("03/12/2026"));
        double dateTop = date.At.Y + date.SizeMm * 1.2;
        foreach (var x in texts.Where(x => x != date && x.Text != "FOLHA" && x.Text != "01" && x.Text.Length > 2))
        {
            double bottom = x.V == PTextV.Top ? x.At.Y - x.LineCount * x.SizeMm * 1.55 : x.At.Y;
            Assert.True(bottom >= dateTop - 0.05, $"\"{x.Text}\" desce até {bottom:0.00} e a data sobe até {dateTop:0.00}");
        }
    }
}
