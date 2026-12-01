using GeoPoint.Core.Calc;
using GeoPoint.Core.Geodesy;
using GeoPoint.Core.Memorial;
using GeoPoint.Core.Model;
using GeoPoint.Core.Settings;
using GeoPoint.Core.Sheets;
using Xunit;

namespace GeoPoint.Core.Tests;

/// <summary>1.11: formatos do Google Earth, coordenadas idênticas na prancha e no memorial.</summary>
public class V111Tests
{
    // O ponto do exemplo (Google Earth, SIRGAS 2000 ≈ WGS 84).
    private const double Lat = -6.455193, Lon = -47.393664;

    [Fact]
    public void GoogleEarth_GeographicFormats_MatchTheExample()
    {
        Assert.Equal("-6.455193°", GeoText.Lat(Lat, CoordFormat.GrausDecimais, 6));
        Assert.Equal("-47.393664°", GeoText.Lon(Lon, CoordFormat.GrausDecimais, 6));
        Assert.Equal("6°27'18.69\"S", GeoText.Lat(Lat, CoordFormat.GrausMinutosSegundos, 2));
        Assert.Equal("47°23'37.19\"O", GeoText.Lon(Lon, CoordFormat.GrausMinutosSegundos, 2));
        Assert.Equal("47°23'37.19\"W", GeoText.Lon(Lon, CoordFormat.GrausMinutosSegundos, 2, westAsO: false));
        Assert.Equal("6° 27.312'S", GeoText.Lat(Lat, CoordFormat.GrausMinutosDecimais, 3));
        Assert.Equal("47° 23.620'O", GeoText.Lon(Lon, CoordFormat.GrausMinutosDecimais, 3));
        // Norte/leste.
        Assert.Equal("6°27'18.69\"N", GeoText.Lat(-Lat, CoordFormat.GrausMinutosSegundos, 2));
        Assert.Equal("47°23'37.19\"E", GeoText.Lon(-Lon, CoordFormat.GrausMinutosSegundos, 2));
        // Arredondamento que vira o minuto: 59.999" → 1' a mais.
        Assert.Equal("10°01'00.00\"S", GeoText.Lat(-(10 + 0.999999 / 60), CoordFormat.GrausMinutosSegundos, 2));
    }

    [Fact]
    public void GoogleEarth_UtmAndMgrs_MatchTheExample()
    {
        var tm = UtmZone.FromLonLat(Lon, Lat).Projection(Ellipsoid.GRS80);
        var p = tm.Forward(Lat, Lon);
        Assert.Equal("23 M", GeoText.UtmZone(23, Lat));
        // O Google Earth mostra 235247.00 m E / 9285855.00 m S (arredondado ao metro).
        Assert.InRange(p.E, 235246.5, 235247.5);
        Assert.InRange(p.N, 9285854.5, 9285855.5);
        Assert.Matches(@"^23524[67]\.\d\d m E$", GeoText.UtmEast(p.E, 2));
        Assert.EndsWith(" m S", GeoText.UtmNorth(p.N, true, 2));
        Assert.Equal("235247.00 m E", GeoText.UtmEast(235247, 2));
        Assert.Equal("9285855.00 m S", GeoText.UtmNorth(9285855, true, 2));
        Assert.Equal("23MKN3524785855", GeoText.Mgrs(23, Lat, 235247.0, 9285855.0));
        Assert.True(GeoText.TryParseMgrs("23MKN3524785855", out int z, out char band, out double e, out double n));
        Assert.Equal(23, z);
        Assert.Equal('M', band);
        Assert.Equal(235247, e, 6);
        Assert.Equal(9285855, n, 6);
    }

    [Fact]
    public void Mgrs_RoundTrip_OverBrazil()
    {
        // Zonas pares e ímpares, norte e sul do equador.
        foreach (var (lat, lon) in new[] { (-6.4, -47.4), (-23.55, -46.63), (-15.78, -47.93), (2.82, -60.67), (-30.03, -51.23), (-3.1, -60.02), (-8.05, -34.9) })
        {
            var zone = UtmZone.FromLonLat(lon, lat);
            var p = zone.Projection(Ellipsoid.GRS80).Forward(lat, lon);
            string m = GeoText.Mgrs(zone.Number, lat, p.E, p.N);
            Assert.True(GeoText.TryParseMgrs(m, out int z, out _, out double e, out double n), m);
            Assert.Equal(zone.Number, z);
            Assert.InRange(p.E - e, 0, 1);
            Assert.InRange(p.N - n, 0, 1);
        }
    }

    [Fact]
    public void GoogleEarthTexts_AreReadBack_ByTheReferenceWindowParser()
    {
        // O que a prancha escreve é aceito de volta (o mesmo texto que o cartório cola no Google Earth).
        foreach (var f in new[] { CoordFormat.GrausDecimais, CoordFormat.GrausMinutosSegundos, CoordFormat.GrausMinutosDecimais })
        {
            string a = GeoText.Lat(Lat, f, GeoText.DefaultDecimals(f)), b = GeoText.Lon(Lon, f, GeoText.DefaultDecimals(f));
            Assert.True(GeoText.TryParseAngle(a, out double la), a);
            Assert.True(GeoText.TryParseAngle(b, out double lo), b);
            Assert.Equal(Lat, la, 4);
            Assert.Equal(Lon, lo, 4);
            Assert.True(AngleText.TryParseLatLon($"{a} {b}", out double la2, out double lo2), $"{a} {b}");
            Assert.Equal(Lat, la2, 4);
            Assert.Equal(Lon, lo2, 4);
        }
    }

    [Fact]
    public void Settings_DefaultAndMigration_AreDmsWithGeographicPrimary()
    {
        var s = new GeoPointSettings();
        Assert.Equal(CoordFormat.GrausMinutosSegundos, s.Format.CoordFormat);
        Assert.Equal(CrsKind.Geographic, s.DocumentCrs().Kind);
        Assert.Equal(CrsKind.Geographic, s.SheetCrs().Kind);

        // Configurações da 1.10 (versão 4, memorial em UTM primeiro, 4 casas nos segundos).
        var old = new GeoPointSettings { Version = 4 };
        old.Memorial.CoordinateSystems = new() { CrsDef.Utm(), CrsDef.Geographic() };
        old.Format.GeoSecondsDecimals = 4;
        old.Format.GmsDecimals = 4;
        var dir = Path.Combine(Path.GetTempPath(), "gp-v111-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string path = Path.Combine(dir, "s.json");
            File.WriteAllText(path, SettingsStore.Serialize(old).Replace("\"CoordFormat\"", "\"CoordFormatX\""));
            var m = SettingsStore.Load(path);
            Assert.Equal(5, m.Version);
            Assert.Equal(CoordFormat.GrausMinutosSegundos, m.Format.CoordFormat);
            Assert.Equal(2, m.Format.GmsDecimals);
            Assert.Equal(CrsKind.Geographic, m.Memorial.CoordinateSystems[0].Kind);
            Assert.Equal(CrsKind.Utm, m.Memorial.CoordinateSystems[1].Kind);
            Assert.Equal(2, m.Memorial.CoordinateSystems.Count);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void FormatChange_MovesThePrimarySystem_ForSheetAndMemorial()
    {
        var s = new GeoPointSettings();
        s.Format.CoordFormat = CoordFormat.Utm;
        s.SyncPrimaryWithFormat();
        Assert.Equal(CrsKind.Utm, s.DocumentCrs().Kind);
        Assert.Equal(CrsKind.Geographic, s.Memorial.CoordinateSystems[1].Kind);
        s.Format.CoordFormat = CoordFormat.GrausMinutosDecimais;
        s.SyncPrimaryWithFormat();
        Assert.Equal(CrsKind.Geographic, s.SheetCrs().Kind);
        // Sistema principal escolhido no memorial → o formato acompanha.
        s.Memorial.CoordinateSystems = new() { CrsDef.Utm() };
        s.SyncFormatWithPrimary();
        Assert.Equal(CoordFormat.Utm, s.Format.CoordFormat);
    }

    public static IEnumerable<object[]> AllFormats() => Enum.GetValues<CoordFormat>().Select(f => new object[] { f });

    [Theory]
    [MemberData(nameof(AllFormats))]
    public void SheetAndMemorial_WriteTheSameText_AndItReadsBackToTheVertex(CoordFormat f)
    {
        var a = TestProjects.Poly("01", new(0, 0), new(12.37, 0.41), new(13.02, 30.55), new(-0.66, 29.87));
        var p = TestProjects.Project(a);
        var ctx = TestProjects.Context(p, s => { s.Format.CoordFormat = f; s.SyncPrimaryWithFormat(); });
        var fmt = new ValueFormatter(ctx.Settings.Format);
        var def = ctx.Settings.DocumentCrs();
        var rep = ctx.Report(a);

        // Prancha: tabela de coordenadas.
        var table = SheetTable.Coordinates(rep, ctx, fmt, def, new SheetTextStyles());
        // Memorial: o mesmo vértice tem o mesmo texto.
        var gen = new MemorialGenerator(ctx, new MemorialPhrases());
        var text = ReportAndDocumentTests.DocText(gen.Generate(new MemorialRequest { Kind = MemorialKind.Lotes, Lots = new() { a } }), out _);
        foreach (var row in table.Rows)
        {
            string coord = row[3];
            Assert.Contains(coord, text);
            if (f != CoordFormat.Mgrs) Assert.Contains(row[4], text);
            Assert.DoesNotContain(",", coord);   // ponto decimal, como o Google Earth
        }
        if (f == CoordFormat.Mgrs) Assert.Equal(4, table.Header.Length);
        else Assert.Equal(5, table.Header.Length);
        Assert.Empty(CoordRoundTrip.Check(ctx, fmt, def, new[] { rep }));
        // A conferência antes de emitir não acusa nada das coordenadas.
        var content = SheetContent.Build(ctx, fmt, new SheetSpec { LotIds = new() { a.Id } }, new[] { a }, def);
        Assert.DoesNotContain(content.Pendencias, x => x.StartsWith("Coordenada:"));
    }

    [Fact]
    public void Callout_UsesTheSameText_AsTheTable()
    {
        var a = TestProjects.Rect(0, 0, 12, 30, "01");
        var ctx = TestProjects.Context(TestProjects.Project(a));
        var fmt = new ValueFormatter(ctx.Settings.Format);
        var def = ctx.Settings.DocumentCrs();
        var rep = ctx.Report(a);
        var table = SheetTable.Coordinates(rep, ctx, fmt, def, new SheetTextStyles());
        var lines = SheetTexts.CalloutLines(ctx.Coords, fmt, def, rep.Vertices[0].Internal);
        Assert.Equal("Lat: " + table.Rows[0][3], lines[0]);
        Assert.Equal("Lon: " + table.Rows[0][4], lines[1]);
    }

    // ---------------------------------------------------------------- procedimento da operação

    [Fact]
    public void ProcedureNames_AreResolvedAndConjugated()
    {
        Assert.Equal("Desdobro", ProcedureNames.Resolve(OperationType.Desmembramento, "desdobro"));
        Assert.Equal("Desmembramento", ProcedureNames.Resolve(OperationType.Desmembramento, "Unificação"));
        Assert.Equal("Unificação", ProcedureNames.Resolve(OperationType.Remembramento, "UNIFICACAO"));
        Assert.Equal(OperationType.Remembramento, ProcedureNames.TypeOf("Unificação"));
        Assert.Null(ProcedureNames.TypeOf("Regularização"));
        Assert.Equal("desdobrar", ProcedureNames.Infinitive("Desdobro"));
        Assert.Equal("unificada", ProcedureNames.Participle("Unificação"));
        Assert.Equal("Remembrado", ProcedureNames.ParticipleMasculine("Remembramento"));
        Assert.Equal("da unificação", ProcedureNames.WithArticle("Unificação"));
        Assert.Equal("do desdobro", ProcedureNames.WithArticle("Desdobro"));
        Assert.Equal("Unificação registrada", ProcedureNames.Registered("Unificação"));
        Assert.Equal("Desdobro registrado", ProcedureNames.Registered("Desdobro"));
        Assert.Equal("Desmembramento", new OperationRecord { Type = OperationType.Desmembramento }.Nome);
    }

    [Fact]
    public void Desdobro_AppearsAsDesdobro_InSheetsAndMemorial()
    {
        var parent = TestProjects.Rect(0, 0, 24, 30, "01");
        parent.Status = LotStatus.Arquivado;
        var a = TestProjects.Rect(0, 0, 12, 30, "01-A");
        var b = TestProjects.Rect(12, 0, 12, 30, "01-B");
        var p = TestProjects.Project(parent, a, b);
        var op = new OperationRecord { Type = OperationType.Desmembramento, Procedimento = "Desdobro", ParentIds = { parent.Id }, ChildIds = { a.Id, b.Id } };
        p.Operations.Add(op);
        var ctx = TestProjects.Context(p);
        var fmt = new ValueFormatter(ctx.Settings.Format);
        var specs = SheetPlanner.ForOperation(p, op, new SheetRequest());
        Assert.All(specs, sp => Assert.StartsWith("DESDOBRO DO", sp.Subtitle));
        var content = SheetContent.Build(ctx, fmt, specs[0], new[] { parent }, ctx.Settings.DocumentCrs());
        Assert.Contains(content.Registro, x => x.Label == "Procedimento" && x.Value == "Desdobro");
        Assert.Contains(content.Registro, x => x.Label == "Transcrição" && x.Value.StartsWith("DESDOBRO DO LOTE URBANO"));
        Assert.DoesNotContain(content.Registro, x => x.Value.Contains("DESMEMBRAMENTO", StringComparison.OrdinalIgnoreCase));
        var gen = new MemorialGenerator(ctx, new MemorialPhrases());
        var text = ReportAndDocumentTests.DocText(gen.Generate(new MemorialRequest { Kind = MemorialKind.Desmembramento, Lots = new() { parent, a, b }, Operation = op }), out _);
        Assert.Contains("DESDOBRO", text);
        Assert.Contains("ÁREA A DESDOBRAR", text);
        Assert.DoesNotContain("DESMEMBRA", text);
        // Memorial de um lote resultante: o subtítulo traz o procedimento.
        var t1 = ReportAndDocumentTests.DocText(gen.Generate(new MemorialRequest { Kind = MemorialKind.Lotes, Lots = new() { a }, Operation = op }), out _);
        Assert.Contains("DESDOBRO", t1);
        Assert.DoesNotContain("DESMEMBRA", t1);
    }

    [Fact]
    public void Unificacao_AppearsAsUnificacao_InSheetsAndMemorial()
    {
        var a = TestProjects.Rect(0, 0, 12, 30, "01");
        var b = TestProjects.Rect(12, 0, 12, 30, "02");
        var merged = TestProjects.Rect(0, 0, 24, 30, "01-02");
        a.Status = b.Status = LotStatus.Arquivado;
        var p = TestProjects.Project(a, b, merged);
        var op = new OperationRecord { Type = OperationType.Remembramento, Procedimento = "Unificação", ParentIds = { a.Id, b.Id }, ChildIds = { merged.Id } };
        p.Operations.Add(op);
        var ctx = TestProjects.Context(p);
        var fmt = new ValueFormatter(ctx.Settings.Format);
        var specs = SheetPlanner.ForOperation(p, op, new SheetRequest());
        Assert.All(specs, sp => Assert.StartsWith("UNIFICAÇÃO DOS LOTES", sp.Subtitle));
        var content = SheetContent.Build(ctx, fmt, specs[0], new[] { a, b }, ctx.Settings.DocumentCrs());
        Assert.Contains(content.Registro, x => x.Label == "Procedimento" && x.Value == "Unificação");
        Assert.Contains(content.Registro, x => x.Label == "Transcrição" && x.Value.EndsWith("RESULTANTE DA UNIFICAÇÃO."));
        var gen = new MemorialGenerator(ctx, new MemorialPhrases());
        var text = ReportAndDocumentTests.DocText(gen.Generate(new MemorialRequest { Kind = MemorialKind.Remembramento, Lots = new() { merged, a, b }, Operation = op }), out _);
        Assert.Contains("ÁREA UNIFICADA", text);
        Assert.Contains("ÁREAS A UNIFICAR", text);
        Assert.DoesNotContain("REMEMBRA", text);
    }

    // ---------------------------------------------------------------- dados do imóvel × lotes

    [Fact]
    public void Owners_SeveralOwners_BecomeTheDocumentText()
    {
        var info = new ProjectInfo();
        info.SetOwners(new[]
        {
            new OwnerRecord { Nome = " Maria da Silva ", Documento = "000.000.000-00" },
            new OwnerRecord { Nome = "", Documento = "ignorado" },
            new OwnerRecord { Nome = "José da Silva", Documento = "111.111.111-11" },
        });
        Assert.Equal(2, info.Proprietarios.Count);
        Assert.Equal("Maria da Silva e José da Silva", info.Proprietario);
        Assert.Equal("000.000.000-00 e 111.111.111-11", info.Documento);
        info.SetOwners(new[] { new OwnerRecord { Nome = "A" }, new OwnerRecord { Nome = "B" }, new OwnerRecord { Nome = "C", Documento = "1" } });
        Assert.Equal("A, B e C", info.Proprietario);
        Assert.Equal("1", info.Documento);
        // Projeto antigo (só o texto): vira um proprietário para editar.
        var old = Owners.ForEdit(new List<OwnerRecord>(), "Fulano de Tal", "000");
        Assert.Single(old);
        Assert.Equal("Fulano de Tal", old[0].Nome);
        // Lista desatualizada (o texto foi mudado por uma operação): vale o texto.
        var stale = Owners.ForEdit(new List<OwnerRecord> { new() { Nome = "Antigo" } }, "Novo", "");
        Assert.Equal("Novo", stale.Single().Nome);
    }

    [Fact]
    public void Lot_WithoutOwnData_UsesThePropertyData()
    {
        var a = TestProjects.Rect(0, 0, 12, 30, "01");
        var p = TestProjects.Project(a);
        Assert.False(a.HasOwnData);
        Assert.Equal("Fulano de Tal", p.EffectiveOwner(a));
        a.SetOwners(new[] { new OwnerRecord { Nome = "Beltrano", Documento = "222" }, new OwnerRecord { Nome = "Ciclana" } });
        Assert.True(a.HasOwnData);
        Assert.Equal("Beltrano e Ciclana", p.EffectiveOwner(a));
        Assert.Equal("222", p.EffectiveDocumento(a));
        a.SetOwners(Array.Empty<OwnerRecord>());
        Assert.False(a.HasOwnData);
        Assert.Equal("Fulano de Tal", p.EffectiveOwner(a));
    }

    [Fact]
    public void Situacao_MovesFromPropertyData_IntoThePhases()
    {
        var p = new ParcelProject();
        p.Info.Situacao = "Desdobro";
        p.Fases.Add(new FaseRecord { Numero = 0, Situacao = "" });
        p.Fases.Add(new FaseRecord { Numero = 1, Situacao = "Unificação" });
        p.ActiveFaseId = p.Fases[0].Id;
        _ = p.Fase;
        Assert.Equal("Desdobro", p.Fases[0].Situacao);
        Assert.Equal("Unificação", p.Fases[1].Situacao);
        Assert.Equal("Desdobro", p.Situacao);
    }

    // ---------------------------------------------------------------- 1.11.1: coordenada de referência exata

    public static IEnumerable<object[]> ReferenceCases()
    {
        foreach (var mode in new[] { OrientationMode.ProjectTrueNorth, OrientationMode.ViewUp, OrientationMode.EdgeAzimuth })
            foreach (double rot in new[] { 0.0, 0.3, -1.1 })
                yield return new object[] { mode, rot };
    }

    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void ReferenceTypedFromGoogleEarth_AppearsExactly_OnTheSheetCallout(OrientationMode mode, double rot)
    {
        // Lote 12 × 30 (desenho); a coordenada copiada do Google Earth foi digitada no vértice (12, 0) – que não é o P-01 do lote.
        Assert.True(AngleText.TryParseLatLon("6°27'18.69\"S 47°23'37.19\"O", out double lat, out double lon));
        var a = TestProjects.Rect(0, 0, 12, 30, "01");
        var p = TestProjects.Project(a);
        p.Reference.AnchorX = 12; p.Reference.AnchorY = 0;
        p.Reference.Lat = lat; p.Reference.Lon = lon;
        p.Reference.Mode = mode; p.Reference.RotationRad = rot;
        p.Frame = new SharedFrame { AngleRad = rot };
        foreach (var f in new[] { CoordFormat.GrausMinutosSegundos, CoordFormat.GrausDecimais, CoordFormat.GrausMinutosDecimais })
        {
            var ctx = TestProjects.Context(p, s => { s.Format.CoordFormat = f; s.SyncPrimaryWithFormat(); });
            var fmt = new ValueFormatter(ctx.Settings.Format);
            var rep = ctx.Report(a);
            var v = RefVertex.Pick(rep, ctx)!;
            Assert.Equal(0, v.Internal.DistanceTo(new GeoPoint.Core.Geometry.Vec2(12, 0)), 9);
            var lines = SheetTexts.CalloutLines(ctx.Coords, fmt, ctx.Settings.DocumentCrs(), v.Internal);
            int d = GeoText.DefaultDecimals(f);
            Assert.Equal("Lat: " + GeoText.Lat(lat, f, d), lines[0]);
            Assert.Equal("Lon: " + GeoText.Lon(lon, f, d), lines[1]);
            if (f == CoordFormat.GrausMinutosSegundos)
            {
                Assert.Equal("Lat: 6°27'18.69\"S", lines[0]);
                Assert.Equal("Lon: 47°23'37.19\"O", lines[1]);
            }
            // A tabela de coordenadas traz o mesmo texto nesse vértice.
            var table = SheetTable.Coordinates(rep, ctx, fmt, ctx.Settings.DocumentCrs(), new SheetTextStyles());
            var row = table.Rows.Single(r => r[0] == v.Name);
            Assert.Equal(lines[0], "Lat: " + row[3]);
            Assert.Equal(lines[1], "Lon: " + row[4]);
            Assert.Null(RefVertex.CheckAnchor(ctx));
        }
    }

    [Fact]
    public void ChosenReferenceVertex_StillWins_OverTheAnchor()
    {
        var a = TestProjects.Rect(0, 0, 12, 30, "01");
        var p = TestProjects.Project(a);
        p.Reference.AnchorX = 12; p.Reference.AnchorY = 0;
        a.RefX = 12; a.RefY = 30;
        var ctx = TestProjects.Context(p);
        var v = RefVertex.Pick(ctx.Report(a), ctx)!;
        Assert.Equal(0, v.Internal.DistanceTo(new GeoPoint.Core.Geometry.Vec2(12, 30)), 9);
    }

    [Fact]
    public void ReferenceOffTheVertices_IsFlaggedBeforeIssuing()
    {
        // As linhas foram movidas ~20 m depois de definir a referência (o caso de 0,65" de longitude).
        var a = TestProjects.Rect(0, 0, 12, 30, "01");
        var p = TestProjects.Project(a);
        p.Reference.AnchorX = -19.97; p.Reference.AnchorY = 0;
        p.Reference.InputText = "6°27'18.69\"S 47°23'37.19\"O";
        var ctx = TestProjects.Context(p);
        var msg = RefVertex.CheckAnchor(ctx);
        Assert.NotNull(msg);
        Assert.Contains("19.97 m", msg!.Replace(",", "."));
        var fmt = new ValueFormatter(ctx.Settings.Format);
        var content = SheetContent.Build(ctx, fmt, new SheetSpec { LotIds = new() { a.Id } }, new[] { a }, ctx.Settings.DocumentCrs());
        Assert.Contains(content.Pendencias, x => x.StartsWith("Referência:"));
    }

    [Fact]
    public void GoogleEarthPlacemarkText_WithLabels_IsAccepted()
    {
        Assert.True(AngleText.TryParseLatLon("Latitude: 6°27'18.69\"S\nLongitude: 47°23'37.19\"O", out double la, out double lo));
        Assert.Equal("6°27'18.69\"S", GeoText.Lat(la, CoordFormat.GrausMinutosSegundos, 2));
        Assert.Equal("47°23'37.19\"O", GeoText.Lon(lo, CoordFormat.GrausMinutosSegundos, 2));
        Assert.True(AngleText.TryParseLatLon("Lat: -6.455193 Lon: -47.393664", out la, out lo));
        Assert.Equal(-6.455193, la, 9);
        Assert.Equal(-47.393664, lo, 9);
    }
}
