using GeoPoint.Core.Geometry;
using GeoPoint.Core.Model;
using GeoPoint.Core.Operations;
using Xunit;

namespace GeoPoint.Core.Tests;

/// <summary>1.15: transição de fases nos desenhos – cada fase mostra a sua situação.</summary>
public class V115Tests
{
    private static List<Vec2> Line(double x0, double y0, double x1, double y1) =>
        new[] { 0.2, 0.5, 0.8 }.Select(t => new Vec2(x0 + (x1 - x0) * t, y0 + (y1 - y0) * t)).ToList();

    /// <summary>Fase 0: lote 12×30. Fase 1 (parte da 0): o lote dividido em dois (6×30) e um lote novo ao lado, só na fase 1.</summary>
    private static (ParcelProject P, FaseRecord F0, FaseRecord F1) TwoPhases()
    {
        var p = TestProjects.Project(TestProjects.Rect(0, 0, 12, 30, "01"));
        var f0 = p.Fase;
        var f1 = FaseService.Create(p, "Desdobro", "Desmembramento");
        var copy = p.Lots.Single(l => l.FaseId == f1.Id);
        copy.Status = LotStatus.Arquivado;
        foreach (var l in new[] { TestProjects.Rect(0, 0, 6, 30, "01A"), TestProjects.Rect(6, 0, 6, 30, "01B"), TestProjects.Rect(12, 0, 10, 30, "02") })
        {
            l.FaseId = f1.Id;
            p.Lots.Add(l);
        }
        return (p, f0, f1);
    }

    [Fact]
    public void Timeline_KnowsWhatComesBeforeAndAfter()
    {
        var (p, f0, f1) = TwoPhases();
        var f2 = FaseService.Create(p, "Unificação", "Remembramento", f1.Id);
        Assert.Equal(new HashSet<string> { f1.Id, f2.Id }, PhaseVisibility.Descendants(p, f0.Id));
        Assert.Equal(new HashSet<string> { f0.Id, f1.Id, f2.Id }, PhaseVisibility.Lineage(p, f2.Id));
        Assert.Empty(PhaseVisibility.Descendants(p, f2.Id));
    }

    [Fact]
    public void EarlierPhase_DoesNotShowLinesThatOnlyExistLater()
    {
        var (p, f0, f1) = TwoPhases();
        var s0 = PhaseVisibility.Split(p, f0.Id);
        // Divisa nova do desdobro (x = 6) e o lote novo (x = 22): ainda não existem na fase 0.
        Assert.True(PhaseVisibility.OnlyLater(Line(6, 0, 6, 30), s0.Later, s0.Own));
        Assert.True(PhaseVisibility.OnlyLater(Line(22, 0, 22, 30), s0.Later, s0.Own));
        // O contorno do lote original continua (é divisa nas duas fases), inclusive o lado comum com o lote novo.
        Assert.False(PhaseVisibility.OnlyLater(Line(0, 0, 0, 30), s0.Later, s0.Own));
        Assert.False(PhaseVisibility.OnlyLater(Line(12, 0, 12, 30), s0.Later, s0.Own));
        // Na própria fase 1 nada é "posterior".
        var s1 = PhaseVisibility.Split(p, f1.Id);
        Assert.False(PhaseVisibility.OnlyLater(Line(6, 0, 6, 30), s1.Later, s1.Own));
    }

    [Fact]
    public void DeletedPhase_LeavesOnlyItsOwnLinesAsOrphans()
    {
        var (p, f0, f1) = TwoPhases();
        var removed = FaseService.Delete(p, f1.Id);
        var rem = PhaseVisibility.Regions(removed);
        var keep = PhaseVisibility.Regions(p.Lots);
        Assert.True(PhaseVisibility.Orphan(Line(6, 0, 6, 30), rem, keep));
        Assert.True(PhaseVisibility.Orphan(Line(22, 0, 22, 30), rem, keep));
        Assert.False(PhaseVisibility.Orphan(Line(0, 0, 0, 30), rem, keep));
        Assert.False(PhaseVisibility.Orphan(Line(12, 0, 12, 30), rem, keep));
        // Linha que não é divisa de lote nenhum (ex.: calçada) não é tocada.
        Assert.False(PhaseVisibility.Orphan(Line(-5, -5, -5, 40), rem, keep));
        Assert.Equal(f0.Id, p.Fase.Id);
    }
}
