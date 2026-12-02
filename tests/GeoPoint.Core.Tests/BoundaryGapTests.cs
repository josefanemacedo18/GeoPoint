using GeoPoint.Core.Geometry;
using GeoPoint.Core.Operations;
using Xunit;

namespace GeoPoint.Core.Tests;

/// <summary>Remembramento de lotes desenhados com milímetros de diferença na divisa comum.</summary>
public class BoundaryGapTests
{
    // Lote 02: triângulo estreito entre a diagonal (5,0)–(10,30) e a vertical x = 10. Lote 01: à esquerda da diagonal, com o
    // vértice de cima a 3 mm da diagonal (para fora = folga; para dentro = sobreposição).
    private static (Model.LotRecord a, Model.LotRecord b) Lots(double offsetMm)
    {
        var dir = new Vec2(5, 30).Normalized();
        var normalLeft = new Vec2(-dir.Y, dir.X);
        var onDiagonal = new Vec2(5, 0) + new Vec2(5, 30) * 0.93;
        var top = onDiagonal + normalLeft * (offsetMm / 1000.0);
        var a = TestProjects.Poly("01", new Vec2(-20, 15), new Vec2(5, 0), top);
        var b = TestProjects.Poly("02", new Vec2(5, 0), new Vec2(10, 0), new Vec2(10, 30));
        return (a, b);
    }

    [Theory]
    [InlineData(3.0)]    // folga de 3 mm
    [InlineData(-3.0)]   // sobreposição de 3 mm
    [InlineData(12.0)]   // 1,2 cm
    public void MillimetreGap_IsMeasured_AndClosedOnlyWhenAccepted(double offsetMm)
    {
        var (a, b) = Lots(offsetMm);
        var lots = new[] { a, b };
        var sum = a.ToRegion().Area + b.ToRegion().Area;
        // Sem aceitar: não une, mas mede a folga.
        var chk = ParcelOperations.CheckMerge(lots, out var u0);
        Assert.False(chk.Ok);
        Assert.InRange(chk.Gap * 1000, Math.Abs(offsetMm) - 0.2, Math.Abs(offsetMm) + 0.2);
        // Aceitando: une num lote só, com a área da soma (a diferença é só a lasca de milímetros).
        var chk2 = ParcelOperations.CheckMerge(lots, out var u, chk.Gap * 1.05 + 0.0005);
        Assert.True(chk2.Ok, string.Join(" | ", chk2.Errors));
        Assert.True(chk2.GapClosed);
        Assert.Equal(1, u.OuterRingCount);
        Assert.InRange(Math.Abs(u.Area - sum), 0, 0.2);
        Assert.Contains(chk2.Warnings, w => w.StartsWith("Folga de desenho fechada"));
        // Os lotes originais não mudaram.
        Assert.Equal(sum, a.ToRegion().Area + b.ToRegion().Area, 9);
    }

    [Fact]
    public void ExactNeighbours_HaveNoGap()
    {
        var a = TestProjects.Rect(0, 0, 12, 30, "01");
        var b = TestProjects.Rect(12, 0, 12, 30, "02");
        var chk = ParcelOperations.CheckMerge(new[] { a, b }, out var u);
        Assert.True(chk.Ok);
        Assert.Equal(0, chk.Gap);
        Assert.Equal(720, u.Area, 6);
    }

    [Fact]
    public void FarApartLots_AreNotTreatedAsAGap()
    {
        var a = TestProjects.Rect(0, 0, 12, 30, "01");
        var b = TestProjects.Rect(13, 0, 12, 30, "02");   // 1 m de distância: não é erro de milímetros
        var chk = ParcelOperations.CheckMerge(new[] { a, b }, out _);
        Assert.False(chk.Ok);
        Assert.Equal(0, chk.Gap);
    }
}
