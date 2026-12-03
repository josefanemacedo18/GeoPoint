using GeoPoint.Core.Calc;
using GeoPoint.Core.Geometry;
using GeoPoint.Core.Memorial;
using GeoPoint.Core.Model;
using GeoPoint.Core.Sheets;
using Xunit;

namespace GeoPoint.Core.Tests;

/// <summary>1.14: toda divisa com distância e azimute (chamada para espaço vazio), quadros opacos, título limpo, quadro com vante.</summary>
public class V114Tests
{
    /// <summary>Desdobro em "L" girado 34° (frente de 5 m, recorte de 2,50 m), como na prancha do usuário.</summary>
    private static (ParcelProject P, LotRecord A, LotRecord B) Desdobro()
    {
        double ang = 34 * Math.PI / 180;
        Vec2 R(double x, double y) => new(x * Math.Cos(ang) - y * Math.Sin(ang), x * Math.Sin(ang) + y * Math.Cos(ang));
        var a = TestProjects.Poly("01", R(0, 0), R(5, 0), R(5, 15), R(7.5, 15), R(7.5, 30), R(0, 30));
        var b = TestProjects.Poly("02", R(5, 0), R(12, 0), R(12, 30), R(7.5, 30), R(7.5, 15), R(5, 15));
        return (TestProjects.Project(a, b), a, b);
    }

    private static SheetComposition Sheet(ProjectContext ctx, params LotRecord[] lots) =>
        SheetPreview.Compose(ctx, lots, new SheetSpec
        {
            Kind = lots.Length == 1 ? SheetKind.IndividualProposta : SheetKind.Proposta, Title = "SITUAÇÃO PROPOSTA", Subtitle = "DESDOBRO",
            LotIds = lots.Select(l => l.Id).ToList(), CoordTable = true, QuadroIds = lots.Length > 1 ? lots.Select(l => l.Id).ToList() : new(),
        }, SheetTemplate.Default());

    [Fact]
    public void EveryEdge_HasDistanceAndAzimuth_NoMatterHowShort()
    {
        var (p, a, b) = Desdobro();
        var ctx = TestProjects.Context(p);
        foreach (var comp in new[] { Sheet(ctx, a), Sheet(ctx, b), Sheet(ctx, a, b) })
        {
            var edges = comp.Plan.Texts.Where(t => t.Kind == AnnoTextKind.Distance).ToList();
            // Cada divisa distinta tem uma cota, e toda cota tem o azimute (inclusive a de 2,50 m e a de 5,00 m).
            int distinct = comp.Plan.Texts.Count(t => t.Kind == AnnoTextKind.Distance);
            Assert.True(distinct >= 6);
            Assert.All(edges, t => Assert.Contains("AZ= ", t.Text));
            Assert.Contains(edges, t => t.Text.StartsWith("2,50 m"));
        }
    }

    [Fact]
    public void LeaderLabels_GoToEmptySpace_WithoutCoveringTexts()
    {
        var (p, a, _) = Desdobro();
        var ctx = TestProjects.Context(p);
        var comp = Sheet(ctx, a);
        var texts = comp.Plan.Texts;
        Assert.Contains(comp.Plan.Lines, l => l.Kind == AnnoLineKind.Leader);
        Assert.Empty(comp.Plan.Crowded);
        // Nenhuma cota encosta em outro texto.
        var edges = texts.Where(t => t.Kind == AnnoTextKind.Distance).ToList();
        foreach (var e in edges)
            foreach (var t in texts.Where(t => !ReferenceEquals(t, e)))
                Assert.False(e.Box.Intersects(t.Box), $"\"{e.Text}\" encosta em \"{t.Text}\"");
        // Nenhuma linha de chamada passa por cima de um texto que não seja o dela.
        foreach (var l in comp.Plan.Lines.Where(l => l.Kind == AnnoLineKind.Leader))
        {
            string key = l.Key[..^3];
            foreach (var t in texts.Where(t => t.Key != key))
                Assert.False(t.Box.Intersects(l.A, l.B), $"a chamada de {key} passa por cima de \"{t.Text}\"");
        }
    }

    [Fact]
    public void ConfrontanteName_NeverCrossesALineOfTheDrawing()
    {
        // O nome do confrontante do recuo de 2,50 m não cabe junto da linha: vai para um espaço vazio com linha de chamada.
        var (p, a, b) = Desdobro();
        var ctx = TestProjects.Context(p);
        foreach (var lot in new[] { a, b })
        {
            var comp = Sheet(ctx, lot);
            var rep = ctx.Report(lot);
            var segs = rep.Region.AllRings().SelectMany(r => r.Edges).SelectMany(e =>
            {
                var pts = e.Densify(0.05);
                return pts.Zip(pts.Skip(1));
            }).ToList();
            foreach (var t in comp.Plan.Texts.Where(t => t.Kind is AnnoTextKind.Confrontante or AnnoTextKind.Distance or AnnoTextKind.LotLabel))
                Assert.DoesNotContain(segs, sg => t.Box.Intersects(sg.First, sg.Second));
        }
    }

    [Fact]
    public void DistanceAndAzimuth_NeverOnTheHatchedArea()
    {
        // Nem a cota junto da linha nem a cota com chamada ficam sobre a área hachurada (dentro dos lotes da prancha) –
        // inclusive as divisas entre os dois lotes do desdobro.
        var (p, a, b) = Desdobro();
        var ctx = TestProjects.Context(p);
        foreach (var lots in new[] { new[] { a }, new[] { b }, new[] { a, b } })
        {
            var comp = Sheet(ctx, lots);
            var regions = lots.Select(l => ctx.Report(l).Region).ToList();
            foreach (var t in comp.Plan.Texts.Where(t => t.Kind == AnnoTextKind.Distance))
            {
                var box = Obb.Of(t.At, t.Rotation, t.HalfW, t.HalfH);
                var pts = new[] { box.C, box.C + box.U * box.Hw + box.V * box.Hh, box.C - box.U * box.Hw + box.V * box.Hh,
                    box.C - box.U * box.Hw - box.V * box.Hh, box.C + box.U * box.Hw - box.V * box.Hh };
                Assert.False(pts.Any(q => regions.Any(r => r.Contains(q))), $"\"{t.Text}\" está sobre a área hachurada");
            }
            Assert.DoesNotContain(comp.Plan.Crowded, c => c.Contains("hachurada"));
        }
    }

    [Fact]
    public void CompactMode_KeepsTheOldBehaviour()
    {
        var (p, a, _) = Desdobro();
        var ctx = TestProjects.Context(p, s => s.Annotation.CotasCompletas = false);
        var comp = Sheet(ctx, a);
        Assert.Contains(comp.Plan.Texts, t => t.Kind == AnnoTextKind.Distance && t.Text == "2,50 m");
    }

    [Fact]
    public void Title_SplitsInItsParts_AndNeverReachesTheDate()
    {
        var st = new SheetTextStyles();
        var lines = SheetRenderer.TitleLines("SITUAÇÃO PROPOSTA – LOTE 01 (REMANESCENTE) – QUADRA 05", 62, 2.8);
        Assert.Equal(new[] { "SITUAÇÃO PROPOSTA", "LOTE 01 (REMANESCENTE)", "QUADRA 05" }, lines);
        Assert.All(lines, l => Assert.False(l.StartsWith("–") || l.EndsWith("–")));

        var t = SheetTemplate.Default();
        var content = SheetContent.Sample();
        content.Titulo = "SITUAÇÃO PROPOSTA – LOTE 01 (REMANESCENTE) – QUADRA 05";
        content.Subtitulo = "DESDOBRO";
        var prims = SheetRenderer.Render(new SheetRenderInput { Template = t, Content = content, Date = new DateTime(2026, 12, 3) });
        var block = t.Block(SheetBlockKind.Titulo)!.Rect;
        var inBlock = prims.OfType<PText>().Where(x => block.Contains(x.At)).ToList();
        var date = inBlock.Single(x => x.Text.Contains("03/12/2026"));
        var title = inBlock.Single(x => x.Text.StartsWith("SITUAÇÃO PROPOSTA"));
        var sub = inBlock.Single(x => x.Text == "DESDOBRO");
        // Com a altura de linha folgada (a do Revit é maior que a estimativa): o subtítulo abaixo do título e dentro do bloco;
        // a data na coluna da folha.
        Assert.True(date.At.X > block.X1 - 16.1);
        Assert.True(sub.At.Y <= title.At.Y - title.LineCount * title.SizeMm * SheetRenderer.TitleLineK + 1e-6);
        Assert.True(sub.At.Y - sub.SizeMm * SheetRenderer.TitleLineK >= block.Y0 + 1 - 1e-6);
        Assert.True(sub.SizeMm < title.SizeMm);
        // Quebrou em três linhas: o título fica menor que o tamanho de uma linha só.
        Assert.Equal(3, title.LineCount);
        Assert.True(title.SizeMm <= st.TituloMm * 0.8 + 1e-9);
        Assert.True(title.At.Y <= block.Y1);
    }

    [Fact]
    public void TableAndNorth_HaveAnOpaqueBackground()
    {
        var (p, a, _) = Desdobro();
        var ctx = TestProjects.Context(p);
        var comp = Sheet(ctx, a);
        var whites = comp.Sheet.OfType<PFill>().Where(f => !f.Hatch && f.R == 255 && f.G == 255 && f.B == 255).ToList();
        var north = SheetRenderer.NorthRect(comp.Input.Template);
        Assert.Contains(whites, f => f.Pts.All(q => Math.Abs(q.X - north.X0) < 1e-6 || Math.Abs(q.X - north.X1) < 1e-6));
        Assert.NotNull(comp.Input.TableRect);
        var tr = comp.Input.TableRect!.Value;
        Assert.Contains(whites, f => f.Pts.All(q => Math.Abs(q.Y - tr.Y0) < 1e-6 || Math.Abs(q.Y - tr.Y1) < 1e-6));
    }

    [Fact]
    public void CoordinatesTable_ShowsTheForwardVertex()
    {
        var (p, a, _) = Desdobro();
        var ctx = TestProjects.Context(p);
        var rep = ctx.Report(a);
        var table = SheetTable.Coordinates(rep, ctx, new ValueFormatter(ctx.Settings.Format), ctx.Settings.DocumentCrs(), new SheetTextStyles());
        Assert.Equal("Vante", table.Header[1]);
        for (int i = 0; i < table.Rows.Count; i++)
            Assert.Equal(table.Rows[(i + 1) % table.Rows.Count][0], table.Rows[i][1]);
    }

    [Fact]
    public void ShortSide_IsAWarning_YouDecide()
    {
        // Recuo de 30 cm na frente: pode ser real – vira aviso na conferência (não some da prancha).
        var lot = TestProjects.Poly("01", new Vec2(0, 0), new Vec2(6, 0), new Vec2(6, 0.3), new Vec2(12, 0.3), new Vec2(12, 30), new Vec2(0, 30));
        var p = TestProjects.Project(lot);
        var ctx = TestProjects.Context(p);
        var fmt = new ValueFormatter(ctx.Settings.Format);
        var content = SheetContent.Build(ctx, fmt, new SheetSpec { LotIds = { lot.Id } }, new[] { lot }, ctx.Settings.DocumentCrs());
        Assert.Contains(content.Pendencias, x => x.Contains("lado curto de 0,30 m"));
        var comp = Sheet(ctx, lot);
        Assert.Contains(comp.Plan.Texts, t => t.Kind == AnnoTextKind.Distance && t.Text.StartsWith("0,30 m") && t.Text.Contains("AZ= "));
    }

    [Fact]
    public void Review_WarnsWhenADrawingTextIsUnderTheTable()
    {
        var t = SheetTemplate.Default();
        var map = t.MapRect();
        var table = new PaperRect(map.X0 + 2, map.Y0 + 2, map.X0 + 60, map.Y0 + 30);
        var input = new SheetRenderInput
        {
            Template = t, Content = SheetContent.Sample(), TableRect = table,
            GridHoles = new[] { new PaperRect(table.X0 + 5, table.Y0 + 5, table.X0 + 20, table.Y0 + 8) },
        };
        var warns = SheetReview.Check(input, SheetRenderer.Render(input), Array.Empty<SheetPrim>(), null, false, false);
        Assert.Contains(warns, w => w.Contains("por baixo do quadro"));
    }
}
