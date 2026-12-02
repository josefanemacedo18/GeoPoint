using GeoPoint.Core.Memorial;
using GeoPoint.Core.Model;
using GeoPoint.Core.Operations;
using GeoPoint.Core.Sheets;
using Xunit;

namespace GeoPoint.Core.Tests;

/// <summary>1.12: proprietários, matrícula, inscrição, endereço, CCIR e CAR são de cada lote (nenhum dado repetido nos Dados do Imóvel).</summary>
public class V112Tests
{
    [Fact]
    public void OldProject_PropertyData_MovesIntoTheLots_AsItWasUsed()
    {
        var a = TestProjects.Rect(0, 0, 12, 30, "01");
        var b = TestProjects.Rect(12, 0, 12, 30, "02");
        var c = TestProjects.Rect(24, 0, 12, 30, "03");
        var p = TestProjects.Project(a, b, c);
        p.Info.Matricula = "7607"; p.Info.InscricaoMunicipal = "01.02.003"; p.Info.Endereco = "Rua E, s/n";
        b.Matricula = "7033";   // já tinha matrícula própria: fica
        // c é resultante de operação: sem matrícula (como antes), mas com proprietário e endereço.
        p.Operations.Add(new OperationRecord { Type = OperationType.Desmembramento, ParentIds = { b.Id }, ChildIds = { c.Id } });
        _ = p.Fase;   // abre o projeto (migra)
        Assert.Equal(2, p.LotDataVersion);
        Assert.Equal("Fulano de Tal", a.Proprietario);
        Assert.Equal("000.000.000-00", a.Documento);
        Assert.Equal("7607", a.Matricula);
        Assert.Equal("01.02.003", a.InscricaoMunicipal);
        Assert.Equal("Rua E, s/n", a.Endereco);
        Assert.Equal("7033", b.Matricula);
        Assert.Equal("", c.Matricula);
        Assert.Equal("", c.InscricaoMunicipal);
        Assert.Equal("Fulano de Tal", c.Proprietario);
        // A migração roda uma vez só: mudar o imóvel depois não mexe nos lotes.
        p.Info.Matricula = "9999";
        _ = p.Fase;
        Assert.Equal("7607", a.Matricula);
    }

    [Fact]
    public void Remembramento_EachLotKeepsItsOwnMatricula_InSheetAndMemorial()
    {
        var a = TestProjects.Rect(0, 0, 12, 30, "01");
        var b = TestProjects.Rect(12, 0, 12, 30, "02");
        var merged = TestProjects.Rect(0, 0, 24, 30, "01-02");
        a.Status = b.Status = LotStatus.Arquivado;
        var p = TestProjects.Project(a, b, merged);
        p.LotDataVersion = 2;
        foreach (var l in new[] { a, b, merged }) l.SetOwners(new[] { new OwnerRecord { Nome = "Fulano de Tal", Documento = "000.000.000-00" } });
        a.Matricula = "7607"; a.InscricaoMunicipal = "01.001";
        b.Matricula = "7033"; b.InscricaoMunicipal = "01.002";
        var op = new OperationRecord { Type = OperationType.Remembramento, Procedimento = "Unificação", ParentIds = { a.Id, b.Id }, ChildIds = { merged.Id } };
        p.Operations.Add(op);
        var ctx = TestProjects.Context(p);
        var fmt = new ValueFormatter(ctx.Settings.Format);
        var content = SheetContent.Build(ctx, fmt, new SheetSpec { LotIds = new() { a.Id, b.Id }, OperationId = op.Id }, new[] { a, b }, ctx.Settings.DocumentCrs());
        var mat = content.Identificacao.Single(x => x.Label == "Matrícula").Value;
        Assert.Contains("7607", mat);
        Assert.Contains("7033", mat);
        var insc = content.Identificacao.Single(x => x.Label == "Inscrição municipal").Value;
        Assert.Contains("01.001", insc);
        Assert.Contains("01.002", insc);
        Assert.Contains(content.Registro, x => x.Label == "Transcrição" && x.Value.Contains("Nº 7607") && x.Value.Contains("Nº 7033"));
        var gen = new MemorialGenerator(ctx, new MemorialPhrases());
        var text = ReportAndDocumentTests.DocText(gen.Generate(new MemorialRequest { Kind = MemorialKind.Remembramento, Lots = new() { merged, a, b }, Operation = op }), out _);
        Assert.Contains("7607", text);
        Assert.Contains("7033", text);
    }

    [Fact]
    public void Desmembramento_Remanescente_KeepsMatriculaAndInscricao_OthersStartEmpty()
    {
        var parent = TestProjects.Rect(0, 0, 24, 30, "01");
        var p = TestProjects.Project(parent);
        p.LotDataVersion = 2;
        parent.Matricula = "7607"; parent.InscricaoMunicipal = "01.001"; parent.Ccir = "950.123";
        var rem = new LotRecord { Nome = "01", IsRemanescente = true };
        var other = new LotRecord { Nome = "02" };
        ParcelOperations.AssignDesmembramentoMatriculas(p, parent, new[] { rem, other });
        Assert.Equal("7607", rem.Matricula);
        Assert.Equal("01.001", rem.InscricaoMunicipal);
        Assert.Equal("950.123", rem.Ccir);
        Assert.Equal("", other.Matricula);
        Assert.Equal("", other.InscricaoMunicipal);
    }

    [Fact]
    public void LotWithoutOwner_IsAPendency_AndNoPropertyFallbackExists()
    {
        var a = TestProjects.Rect(0, 0, 12, 30, "01");
        var p = TestProjects.Project(a);
        p.LotDataVersion = 2;   // dados só no lote: o proprietário dos "Dados do Imóvel" antigos não vale mais
        var ctx = TestProjects.Context(p);
        Assert.Equal("", p.EffectiveOwner(a));
        Assert.Equal("", p.EffectiveMatricula(a));
        var content = SheetContent.Build(ctx, new ValueFormatter(ctx.Settings.Format), new SheetSpec { LotIds = new() { a.Id } }, new[] { a }, ctx.Settings.DocumentCrs());
        Assert.Contains(content.Pendencias, x => x.StartsWith("Proprietário não informado (Gerenciar Lotes)"));
    }
}
