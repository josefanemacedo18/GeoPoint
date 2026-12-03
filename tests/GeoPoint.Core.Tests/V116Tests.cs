using GeoPoint.Core.Calc;
using GeoPoint.Core.Geodesy;
using GeoPoint.Core.Geometry;
using GeoPoint.Core.Memorial;
using GeoPoint.Core.Model;
using GeoPoint.Core.Settings;
using Xunit;

namespace GeoPoint.Core.Tests;

/// <summary>1.16: precisão de coordenadas, distâncias e azimutes – a base das medidas (plano UTM × terreno) em todo o plugin.</summary>
public class V116Tests
{
    // Lote 30 × 100 m em UTM 23 Sul, perto de Porto Franco (fator de escala ≈ 1,0005: 5 cm a cada 100 m; convergência ≈ 0°16').
    private static readonly (double E, double N)[] Utm =
        { (230000.00, 9298000.00), (230030.00, 9298000.00), (230030.00, 9298100.00), (230000.00, 9298100.00) };

    private static List<PerimeterVertex> Vertices() =>
        Utm.Select((p, i) => new PerimeterVertex { Name = $"P-0{i + 1}", A = p.E, B = p.N }).ToList();

    /// <summary>Projeto com referência no primeiro vértice e o lote desenhado pelas coordenadas (como o Desenhar Perímetro faz).</summary>
    private static (ParcelProject P, LotRecord Lot) FromUtm(MeasureBasis? basis = null)
    {
        var per = PerimeterText.Build(Vertices(), PerimeterCoordKind.Utm, DatumId.Sirgas2000, 23, true, true, null, 150);
        var g0 = per.Geodetic[0];
        var p = TestProjects.Project();
        p.Reference.Lat = g0.LatDeg; p.Reference.Lon = g0.LonDeg; p.Reference.Height = 150;
        var ctx = new ProjectContext(p, new GeoPointSettings());
        var pts = per.Geodetic.Select(g => ctx.Coords.FromGeodetic(g)!.Value).ToArray();
        var lot = TestProjects.Poly("01", pts);
        p.Lots.Add(lot);
        if (basis is MeasureBasis b) MeasureBases.Apply(p, b, "teste", 23, true);
        return (p, lot);
    }

    [Fact]
    public void UtmCoordinates_GiveTheirOwnDistances_InThePlanoUtmBasis()
    {
        var (p, lot) = FromUtm(MeasureBasis.PlanoUtm);
        var ctx = TestProjects.Context(p);
        var rep = ctx.Report(lot);
        // As distâncias saem como as das coordenadas (100,000 e 30,000 m) – ao milímetro – e os azimutes de quadrícula.
        Assert.All(rep.Segments, s => Assert.True(Math.Abs(s.Dist - Math.Round(s.Dist / 10) * 10) < 0.001, $"{s.Dist}"));
        Assert.Contains(rep.Segments, s => Math.Abs(s.Dist - 100) < 0.001);
        Assert.All(rep.Segments, s => Assert.True(PerimeterText.AngleDiff(s.Az, Math.Round(s.Az / 90) * 90) < 1.0 / 3600, $"{s.Az}"));
        Assert.True(Math.Abs(rep.AreaShown - 3000) < 0.01, $"{rep.AreaShown}");
        // O desenho continua no terreno (5 cm a menos em 100 m).
        Assert.Contains(rep.Segments, s => Math.Abs(s.LengthHorizontal - 99.953) < 0.002);
    }

    [Fact]
    public void TheSameBasis_GoesToTheDrawingTheSheetAndTheMemorial()
    {
        var (p, lot) = FromUtm(MeasureBasis.PlanoUtm);
        var ctx = TestProjects.Context(p);
        Assert.Equal(AzimuthType.GridUtm, ctx.Settings.Memorial.AzimuthType);
        Assert.Equal(DistanceType.GridUtm, ctx.Settings.Memorial.DistanceType);
        var fmt = new ValueFormatter(ctx.Settings.Format);
        var plan = AnnotationPlanner.Plan(new[] { ctx.Report(lot) }, fmt, new AnnotationPlanOptions { TextM = 0.5, OffsetM = 0.3, PadM = 0.05 });
        Assert.Contains(plan.Texts, t => t.Kind == AnnoTextKind.Distance && t.Text.StartsWith("100,00 m"));
        Assert.DoesNotContain(plan.Texts, t => t.Text.Contains("99,95"));
        var table = GeoPoint.Core.Sheets.SheetTable.Coordinates(ctx.Report(lot), ctx, fmt, ctx.Settings.DocumentCrs(), new GeoPoint.Core.Sheets.SheetTextStyles());
        Assert.Contains(table.Rows, r => r[3] == "100,00");
    }

    [Fact]
    public void TerrenoBasis_KeepsTheGroundValues()
    {
        var (p, lot) = FromUtm(MeasureBasis.Terreno);
        var rep = TestProjects.Context(p).Report(lot);
        Assert.Contains(rep.Segments, s => Math.Abs(s.Dist - 99.953) < 0.002);
    }

    [Fact]
    public void CoordinatesRoundTrip_UnderOneMillimetre_EvenFarFromTheReference()
    {
        var (p, lot) = FromUtm(MeasureBasis.PlanoUtm);
        var ctx = TestProjects.Context(p);
        var rep = ctx.Report(lot);
        foreach (var v in rep.Vertices)
            Assert.Contains(Utm, u => Math.Abs(u.E - v.Utm!.Value.East) < 0.001 && Math.Abs(u.N - v.Utm!.Value.North) < 0.001);
        // 3 km longe da referência: ida e volta pelo desenho continua abaixo de 1 mm.
        var far = new GeodeticCoord(ctx.Coords.Origin.LatDeg + 0.02, ctx.Coords.Origin.LonDeg + 0.02, 150);
        var back = ctx.Coords.ToGeodetic(ctx.Coords.FromGeodetic(far)!.Value)!.Value;
        var d = Geodesic.Inverse(far, back, Ellipsoid.GRS80).Distance;
        Assert.True(d < 0.001, $"{d}");
    }

    [Fact]
    public void ProjectZone_IsTheDocumentZone()
    {
        var (p, lot) = FromUtm(MeasureBasis.PlanoUtm);
        p.Medidas.FusoUtm = 22;
        var rep = TestProjects.Context(p).Report(lot);
        Assert.All(rep.Vertices, v => Assert.Equal(22, v.Utm!.Value.UtmZoneNumber));
        Assert.Equal(22, rep.Zone!.Value.Number);
    }

    [Theory]
    [InlineData("Todos os azimutes e distâncias, área e perímetro foram calculados no plano de projeção UTM.", MeasureBasis.PlanoUtm)]
    [InlineData("Todas as coordenadas aqui descritas estão georreferenciadas ao SGB. Todos os azimutes e distâncias, área e perímetro foram calculados no SGL (Sistema Geodésico Local).", MeasureBasis.Terreno)]
    [InlineData("As distâncias foram calculadas no Plano Topográfico Local.", MeasureBasis.Terreno)]
    [InlineData("Os azimutes são planos, referidos ao meridiano central 45° WGr.", MeasureBasis.PlanoUtm)]
    public void DocumentText_SaysTheBasis(string text, MeasureBasis expected)
    {
        Assert.Equal(expected, MeasureBases.FromText(text)!.Value.Basis);
    }

    [Fact]
    public void DocumentText_WithoutThePhrase_SaysNothing() =>
        Assert.Null(MeasureBases.FromText("Coordenadas UTM SIRGAS 2000, fuso 23 S. Vértice P-01 de coordenadas N 9.298.000,00 m e E 230.000,00 m."));

    [Fact]
    public void Conference_FindsTheBasisOfTheWrittenDistances()
    {
        var grid = new List<Course>
        {
            new() { AzimuthDeg = 90, Distance = 30.00 }, new() { AzimuthDeg = 0, Distance = 100.00 },
            new() { AzimuthDeg = 270, Distance = 30.00 }, new() { AzimuthDeg = 180, Distance = 100.00 },
        };
        var r1 = PerimeterText.Build(Vertices(), PerimeterCoordKind.Utm, DatumId.Sirgas2000, 23, true, true, grid, 150);
        Assert.Equal(MeasureBasis.PlanoUtm, MeasureBases.FromCheck(r1)!.Value.Basis);
        var ground = r1.Segments.Select(s => new Course { AzimuthDeg = Math.Round(s.Azimuth * 3600) / 3600, Distance = Math.Round(s.Distance, 2) }).ToList();
        var r2 = PerimeterText.Build(Vertices(), PerimeterCoordKind.Utm, DatumId.Sirgas2000, 23, true, true, ground, 150);
        Assert.Equal(MeasureBasis.Terreno, MeasureBases.FromCheck(r2)!.Value.Basis);
    }

    [Fact]
    public void GridCourses_ConvertedToGround_LandOnTheDocumentCoordinates()
    {
        // Memorial só com azimutes e distâncias do plano UTM: convertidos, o desenho cai nas coordenadas UTM do documento.
        var (p, _) = FromUtm();
        var ctx = TestProjects.Context(p);
        var f = LocalFactors.At(ctx.Coords.Origin, new UtmZone(23, true));
        var grid = new List<Course>
        {
            new() { AzimuthDeg = 90, Distance = 30 }, new() { AzimuthDeg = 0, Distance = 100 }, new() { AzimuthDeg = 270, Distance = 30 },
        };
        var tr = Traverse.Compute(f.GridToGround(grid), adjust: false);
        var start = ctx.Coords.Anchor;
        for (int i = 0; i < 3; i++)
        {
            var pt = start + ctx.Coords.VectorFromEnu(tr.Curves[i].End);
            var u = ctx.Coords.ToCrs(pt, CrsDef.Utm())!.Value;
            Assert.True(Math.Abs(u.East - Utm[i + 1].E) < 0.003 && Math.Abs(u.North - Utm[i + 1].N) < 0.003, $"{u.East} {u.North}");
        }
    }

    [Fact]
    public void PrecisionReport_ExplainsTheDifference()
    {
        var (p, _) = FromUtm(MeasureBasis.PlanoUtm);
        var lines = PrecisionReport.Describe(TestProjects.Context(p));
        Assert.Contains(lines, l => l.Contains("plano UTM") && l.StartsWith("Base das medidas"));
        Assert.Contains(lines, l => l.StartsWith("100,000 m no terreno = 100,04"));
        Assert.Contains(lines, l => l.Contains("Fuso UTM: 23 Sul"));
    }
}
