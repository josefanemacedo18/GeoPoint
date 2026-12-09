using System.Globalization;
using System.Text;
using GeoPoint.Core.Geometry;
using GeoPoint.Core.Sheets;
using GeoPoint.Core.Memorial;
using GeoPoint.Core.Model;
using GeoPoint.Core.Processes;
using GeoPoint.Core.Export;
using Xunit;

namespace GeoPoint.Core.Tests;

public class ZzDebugTests
{
    [Fact]
    public void RenderAllPapers()
    {
        string dir = "/tmp/claude-0/s/858953088188/scratchpad/sheets";
        foreach (var paper in SheetTemplate.Papers)
            foreach (var o in new[] { SheetOrientation.Retrato, SheetOrientation.Paisagem })
            {
                var t = SheetTemplate.Default(o, paper);
                var map = t.MapRect();
                var table = SheetContent.SampleTable(t.Styles);
                var fit = MapFit.Fit(map, 46, 42, t.DrawingMarginMm, (table.Width, table.Height), SheetRenderer.NorthRect(t), t.TableCorner, t.ScaleList);
                double k = 1000.0 / fit.Scale;
                var prims = SheetRenderer.Render(new SheetRenderInput
                {
                    Template = t, Content = SheetContent.Sample(), Scale = fit.Scale, Folha = "02", SheetNumber = "GP-02",
                    CrsAt = q => (235140 + (q.X - map.X0) / k, 9299280 + (q.Y - map.Y0) / k), Table = table, TableRect = fit.Table, Placeholders = true,
                });
                var (w, h) = t.PaperSize();
                var sb = new StringBuilder();
                string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
                sb.Append($"<svg xmlns='http://www.w3.org/2000/svg' width='{F(w * 2)}' height='{F(h * 2)}' viewBox='0 0 {F(w)} {F(h)}'><rect width='100%' height='100%' fill='white'/>");
                var tri = new[] { new Vec2(0, -20.8), new Vec2(-23, 0), new Vec2(23, 20.8) }.Select(p => fit.DrawingCenter + p * k).ToList();
                sb.Append("<polygon fill='#f8d7b0' points='" + string.Join(" ", tri.Select(p => F(p.X) + "," + F(h - p.Y))) + "'/>");
                foreach (var p in prims)
                    switch (p)
                    {
                        case PLine l: sb.Append($"<line x1='{F(l.A.X)}' y1='{F(h - l.A.Y)}' x2='{F(l.B.X)}' y2='{F(h - l.B.Y)}' stroke='{(l.Style == PLineStyle.Grade ? "#bbb" : "black")}' stroke-width='{(l.Style == PLineStyle.Moldura ? 0.5 : 0.15)}'/>"); break;
                        case PText x:
                            var lines = x.Text.Split('\n');
                            for (int i = 0; i < lines.Length; i++)
                            {
                                double y = h - x.At.Y + (x.V == PTextV.Top ? x.SizeMm : x.V == PTextV.Middle ? x.SizeMm / 2 : 0) + i * x.SizeMm * 1.4;
                                string anchor = x.H == PTextH.Left ? "start" : x.H == PTextH.Center ? "middle" : "end";
                                sb.Append($"<text x='{F(x.At.X)}' y='{F(y)}' font-family='Arial' font-size='{F(x.SizeMm * 1.4)}' text-anchor='{anchor}' {(x.Bold ? "font-weight='bold'" : "")} transform='rotate({F(-x.Rotation)} {F(x.At.X)} {F(h - x.At.Y)})'>{System.Security.SecurityElement.Escape(lines[i])}</text>");
                            }
                            break;
                        case PCircle c: sb.Append($"<circle cx='{F(c.C.X)}' cy='{F(h - c.C.Y)}' r='{F(c.Radius)}' fill='{(c.Filled ? "black" : "none")}' stroke='black' stroke-width='0.1'/>"); break;
                    }
                sb.Append("</svg>");
                File.WriteAllText(Path.Combine(dir, $"{paper}-{o}.svg"), sb.ToString());
                File.AppendAllText(Path.Combine(dir, "info.txt"), $"{paper} {o}: scale 1:{fit.Scale} map {F(map.Width)}x{F(map.Height)} probs={string.Join("|", t.Validate())}\n");
            }
    }

    [Fact]
    public void Docs()
    {
        string dir = "/tmp/claude-0/s/858953088188/scratchpad/docs";
        Directory.CreateDirectory(dir);
        var a = TestProjects.Rect(0, 0, 12, 30, "01");
        var b = TestProjects.Rect(12, 0, 12, 30, "02");
        var p = TestProjects.Project(a, b);
        p.LotDataVersion = 2;
        a.SetOwners(new[] { new OwnerRecord { Nome = "Proprietária Exemplo", Documento = "000.000.000-00" } });
        b.SetOwners(new[] { new OwnerRecord { Nome = "Vizinho Exemplo", Documento = "111.111.111-11" } });
        a.Matricula = "1001"; b.Matricula = "1002";
        a.AreaTitulo = 350; a.Titulo = new TitleRecord { Frente = 12, Fundos = 11.5, LateralDireita = 30, LateralEsquerda = 29 };
        var ctx = TestProjects.Context(p);
        var docs = new ProcessDocs(ctx);
        var gen = new MemorialGenerator(ctx, new MemorialPhrases());
        var date = new DateTime(2026, 12, 9);
        ProcessMigration.SetProcedure(p, "retificacao");
        File.WriteAllBytes(Path.Combine(dir, "retificacao.docx"), gen.Generate(docs.Retificacao(a, date)));
        var bld = new BuildingRecord { FaseId = p.Fase.Id, LotId = a.Id, Nome = "Casa", Situacao = BuildingStatus.AAverbar, Alvara = "123/2026", HabiteSe = "45/2026" };
        var pts = new[] { new Vec2(2, 5), new Vec2(10, 5), new Vec2(10, 15), new Vec2(2, 15) };
        for (int i = 0; i < 4; i++) bld.Outer.Add(EdgeDto.FromCurve(new LineCurve(pts[i], pts[(i + 1) % 4])));
        p.Buildings.Add(bld);
        File.WriteAllBytes(Path.Combine(dir, "averbacao.docx"), docs.Averbacao(a, date));
        File.WriteAllBytes(Path.Combine(dir, "relatorio.docx"), docs.Relatorio(date, ProcessValidator.Validate(ctx, date)));
        File.WriteAllBytes(Path.Combine(dir, "georref.docx"), gen.Generate(docs.Georref(new[] { a }, date, true)));
        File.WriteAllBytes(Path.Combine(dir, "sigef.ods"), SigefOds.Build(ctx, new[] { a }).Bytes);
        File.WriteAllBytes(Path.Combine(dir, "processo.xlsx"), ProcessExcel.Build(ctx, new[] { a }, date));
    }
}
