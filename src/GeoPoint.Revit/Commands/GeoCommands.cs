using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using GeoPoint.Core.Calc;
using GeoPoint.Core.Geodesy;
using GeoPoint.Core.Geometry;
using GeoPoint.Core.Model;
using GeoPoint.Revit.Infrastructure;
using GeoPoint.Revit.UI;

namespace GeoPoint.Revit.Commands;

[Transaction(TransactionMode.Manual)]
public sealed class CmdReferencia : CommandBase
{
    protected override string Title => "Definir referência";
    protected override string? BackupReason => "referencia";

    protected override Result Run(GpSession s)
    {
        var uidoc = s.UiDoc;
        XYZ pick;
        try
        {
            pick = uidoc.Selection.PickPoint(ObjectSnapTypes.Endpoints | ObjectSnapTypes.Intersections,
                "GeoPoint: clique no vértice que tem a coordenada conhecida (use o snap de extremidade/interseção)");
        }
        catch (Autodesk.Revit.Exceptions.InvalidOperationException)
        {
            Ui.Warn("Vista sem plano de trabalho", "Abra uma vista de planta para clicar no ponto de referência.");
            return Result.Cancelled;
        }
        var a = RvtUnits.ToVec(pick);
        var ctx = s.NewContext();
        string label = FindVertexLabel(ctx, a, out string where);
        string north = ProjectNorthText(ctx);
        string viewInfo = ViewNorthText(s, out double viewRotation);
        string warning = NorthGuard.MismatchText(s);
        string info = $"Ponto clicado: X = {Fmt.Raw(a.X, 3)} m, Y = {Fmt.Raw(a.Y, 3)} m (coordenadas do desenho)" + (where.Length > 0 ? $" – {where}" : "");
        // O ponto precisa ser um vértice: é nele que a coordenada digitada aparece, exatamente, na prancha e no memorial.
        if (label.Length == 0 && s.Project.ActiveLots.Any() &&
            !Ui.Confirm("Ponto fora dos vértices",
                $"O ponto clicado (X = {Fmt.Raw(a.X, 3)} m, Y = {Fmt.Raw(a.Y, 3)} m) não é vértice de nenhum lote.\n\n" +
                "A coordenada que você vai digitar vale para ESTE ponto: se ele não for exatamente o canto que você marcou no Google Earth, " +
                "todas as coordenadas do projeto ficam deslocadas.\n\nUse o snap de extremidade/interseção para clicar no vértice.",
                "Continuar com este ponto", "Cancelar e clicar de novo"))
            return Result.Cancelled;
        var w = new ReferenceWindow("Coordenada do ponto de referência", info, true, north, s.Project.Reference, viewInfo, warning);
        if (Ui.ShowDialog(w, s.MainWindow) != true) return Result.Cancelled;

        var r = new GeoReferenceRecord
        {
            IsSet = true,
            AnchorX = a.X, AnchorY = a.Y, AnchorZFeet = pick.Z,
            AnchorLabel = label,
            Lat = w.Sirgas.LatDeg, Lon = w.Sirgas.LonDeg, Height = w.AltitudeValue,
            InputText = w.InputText, InputKind = w.InputKind, InputDatum = w.InputDatum,
            Precision = w.Precision,
            Mode = OrientationMode.ProjectTrueNorth,
            RotationRad = s.Project.Frame.AngleRad,
            SetAt = DateTime.Now,
            NorthConfirmed = true,
        };

        string extra = "";
        if (w.Mode == OrientationMode.ViewUp)
        {
            r.Mode = OrientationMode.ViewUp;
            r.RotationRad = viewRotation;
            double diff = AngleUtil.ToDeg(AngleUtil.NormPi(viewRotation - s.Project.Frame.AngleRad));
            extra = $"\nO norte considerado é o topo da vista \"{s.ActiveView.Name}\" (diferença de {Fmt.N(diff, 4)}° em relação ao norte verdadeiro gravado no projeto).";
        }
        else if (w.Mode == OrientationMode.EdgeAzimuth)
        {
            var reference = uidoc.Selection.PickObject(ObjectType.Element, new LineAndCadFilter(false), "GeoPoint: clique na linha que parte do ponto de referência");
            if (s.Doc.GetElement(reference) is not CurveElement ce) return Result.Cancelled;
            var c = ce.GeometryCurve;
            var p0 = RvtUnits.ToVec(c.GetEndPoint(0));
            var p1 = RvtUnits.ToVec(c.GetEndPoint(1));
            var (from, to) = p0.DistanceTo(a) <= p1.DistanceTo(a) ? (p0, p1) : (p1, p0);
            if (from.DistanceTo(a) > 0.05)
                Ui.Warn("Linha não parte do ponto", $"A linha escolhida começa a {Fmt.N(from.DistanceTo(a), 3)} m do ponto de referência. O azimute será aplicado à direção da linha a partir da extremidade mais próxima.");
            var v = to - from;
            double beta = Math.Atan2(v.Y, v.X);
            double alpha = w.EdgeAzimuth!.Value;
            r.Mode = OrientationMode.EdgeAzimuth;
            r.EdgeAzimuthDeg = alpha;
            r.RotationRad = AngleUtil.NormPi((90 - alpha) * Math.PI / 180 - beta);
            double diff = AngleUtil.ToDeg(AngleUtil.NormPi(r.RotationRad - s.Project.Frame.AngleRad));
            extra = $"\nDiferença em relação ao norte verdadeiro do projeto: {Fmt.N(diff, 4)}°.";
        }
        else if (w.Mode == OrientationMode.TwoPoints)
        {
            XYZ pick2;
            pick2 = uidoc.Selection.PickPoint(ObjectSnapTypes.Endpoints | ObjectSnapTypes.Intersections, "GeoPoint: clique no segundo ponto com coordenada conhecida");
            var b = RvtUnits.ToVec(pick2);
            if (b.DistanceTo(a) < 1)
            {
                Ui.Warn("Pontos muito próximos", "Os dois pontos devem estar a pelo menos 1 m de distância (de preferência dezenas de metros).");
                return Result.Cancelled;
            }
            string label2 = FindVertexLabel(ctx, b, out string where2);
            var w2 = new ReferenceWindow("Coordenada do segundo ponto", $"Segundo ponto: X = {Fmt.Raw(b.X, 3)} m, Y = {Fmt.Raw(b.Y, 3)} m" + (where2.Length > 0 ? $" – {where2}" : ""), false, "", null);
            if (Ui.ShowDialog(w2, s.MainWindow) != true) return Result.Cancelled;
            var origin = new GeodeticCoord(r.Lat, r.Lon, r.Height);
            var (e2, n2, _) = Geocentric.ToEnu(origin, new GeodeticCoord(w2.Sirgas.LatDeg, w2.Sirgas.LonDeg, r.Height), Ellipsoid.GRS80);
            var v = b - a;
            double rot = AngleUtil.NormPi(Math.Atan2(n2, e2) - Math.Atan2(v.Y, v.X));
            double dDraw = v.Length, dCoord = Math.Sqrt(e2 * e2 + n2 * n2);
            double rotDiff = AngleUtil.ToDeg(AngleUtil.NormPi(rot - s.Project.Frame.AngleRad));
            r.P2X = b.X; r.P2Y = b.Y; r.P2Lat = w2.Sirgas.LatDeg; r.P2Lon = w2.Sirgas.LonDeg;
            r.TwoPointDistanceDiff = dCoord - dDraw;
            r.TwoPointRotationDiffDeg = rotDiff;
            string msg = $"Distância no desenho: {Fmt.N(dDraw, 3)} m\nDistância pelas coordenadas: {Fmt.N(dCoord, 3)} m\nDiferença: {Fmt.N(dCoord - dDraw, 3)} m ({Fmt.N((dCoord - dDraw) / dDraw * 100, 3)}%)\n" +
                         $"Rotação calculada x norte verdadeiro do projeto: {Fmt.N(rotDiff, 4)}°\n\n" +
                         "Coordenadas do Google/GPS de navegação costumam ter erro de alguns metros; diferenças grandes indicam ponto trocado ou desenho fora de escala.";
            if (Ui.Confirm("Conferência com dois pontos", msg, "Usar a orientação calculada pelos dois pontos", "Manter o topo da tela como norte"))
            {
                r.Mode = OrientationMode.TwoPoints;
                r.RotationRad = rot;
            }
            else
            {
                r.Mode = OrientationMode.ViewUp;
                r.RotationRad = viewRotation;
            }
            extra = $"\nDiferença de distância entre os dois pontos: {Fmt.N(dCoord - dDraw, 3)} m.";
            _ = label2;
        }

        s.Project.Reference = r;
        using (var tr = new Transaction(s.Doc, "GeoPoint: definir referência"))
        {
            tr.Start();
            ControlPointDrawer.RedrawAll(s);   // pontos importados acompanham a nova referência
            ProjectStore.Save(s.Doc, s.Project);
            tr.Commit();
        }

        var ctx2 = s.NewContext();
        var utm = ctx2.Coords.ToCrs(a, CrsDef.Utm());
        var gfmt = new GeoPoint.Core.Memorial.ValueFormatter(s.Settings.Format);
        string utmText = utm is { } u ? $"UTM {gfmt.UtmZoneLabel(u)}: {gfmt.UtmEast(u)}, {gfmt.UtmNorth(u)}" : "";
        string done = $"Ponto {(string.IsNullOrWhiteSpace(where) ? "" : $"({where}) ")}definido em {gfmt.Lat(r.Lat)}, {gfmt.Lon(r.Lon)}.\n{utmText}{extra}\n\n" +
                      (where.Length > 0 ? "Nas pranchas, a chamada de coordenada desse lote mostra este vértice, com exatamente esta coordenada.\n" : "") +
                      "Todas as coordenadas dos lotes passam a ser calculadas a partir deste ponto.";
        if (s.Project.ActiveLots.Any() && Ui.Confirm("Referência definida", done + "\n\nDeseja abrir os lotes no Google Earth agora para conferir sobre a imagem de satélite?",
                "Conferir no Google Earth (KMZ)", "Não"))
            CmdExportarSig.QuickKmz(s);
        else if (!s.Project.ActiveLots.Any()) Ui.Info("Referência definida", done);
        return Result.Succeeded;
    }

    internal static string FindVertexLabel(ProjectContext ctx, Vec2 p, out string where)
    {
        where = "";
        // Nomes dos vértices como nas pranchas (numeração própria de cada lote: P-01…).
        var st = ctx.Settings.Clone();
        st.Naming.Numbering = GeoPoint.Core.Model.VertexNumbering.Lote;
        ctx = new ProjectContext(ctx.Project, st);
        foreach (var lot in ProjectContext.SortLots(ctx.Project.ActiveLots))
        {
            try
            {
                var rep = ctx.Report(lot);
                var v = rep.Vertices.FirstOrDefault(x => x.Internal.DistanceTo(p) <= GeoPoint.Core.Sheets.RefVertex.AnchorTolerance);
                if (v is not null)
                {
                    where = $"vértice {v.Name} de {lot.DisplayName}";
                    return v.Name;
                }
            }
            catch { }
        }
        return "";
    }

    /// <summary>Para onde o topo da vista atual aponta segundo o norte verdadeiro do projeto.</summary>
    internal static string ViewNorthText(GpSession s, out double viewRotation)
    {
        var v = s.ActiveView;
        var up = v.UpDirection;
        // Rotação que leva a direção "para cima na tela" ao norte (+Y do sistema leste/norte).
        viewRotation = AngleUtil.NormPi(Math.PI / 2 - Math.Atan2(up.Y, up.X));
        if (Math.Abs(up.Z) > 0.5) return "";
        double az = CoordinateService.AzimuthOfEnuVector(new Vec2(up.X, up.Y).Rotate(s.Project.Frame.AngleRad));
        string orient = "";
        try
        {
            var prm = v.get_Parameter(BuiltInParameter.PLAN_VIEW_NORTH);
            if (prm is not null && prm.HasValue) orient = prm.AsInteger() == 1 ? "orientada pelo norte verdadeiro" : "orientada pelo norte do projeto";
        }
        catch { }
        bool same = Math.Min(az, 360 - az) < 0.01;
        string text = $"Vista \"{v.Name}\"{(orient.Length > 0 ? " (" + orient + ")" : "")}: pelo norte verdadeiro gravado no projeto, o topo da tela aponta para o azimute {AngleText.FormatDms(az, 0, AngleKind.Azimuth)}.";
        text += same
            ? " Coincide com o norte – as duas opções dão o mesmo resultado."
            : " Se o seu desenho foi feito com o norte para cima nesta vista, escolha esta opção (ex.: 270° significa que o projeto colocaria o norte do desenho no oeste).";
        return text;
    }

    internal static string ProjectNorthText(ProjectContext ctx)
    {
        double azY = CoordinateService.AzimuthOfEnuVector(new Vec2(0, 1).Rotate(ctx.Project.Frame.AngleRad));
        if (Math.Abs(AngleUtil.NormPi(ctx.Project.Frame.AngleRad)) < 1e-9)
            return "O norte do projeto coincide com o norte verdadeiro (ângulo 0°).";
        return $"Lido do projeto: o norte do projeto (eixo Y) aponta para o azimute verdadeiro {AngleText.FormatDms(azY, 2, AngleKind.Azimuth)}. " +
               "Ajuste em Gerenciar › Localização do projeto, se necessário.";
    }
}

[Transaction(TransactionMode.Manual)]
public sealed class CmdCaminhamento : CommandBase
{
    protected override string Title => "Desenhar perímetro";
    protected override string? BackupReason => "desenhar perimetro";

    protected override Result Run(GpSession s)
    {
        var ctx0 = s.NewContext();
        // Fuso padrão: o da referência do projeto; sem referência, o do primeiro sistema UTM das Configurações (ou 23 S).
        var zone = ctx0.Coords.AutoZone;
        int zn = zone?.Number ?? (s.Settings.Memorial.CoordinateSystems.FirstOrDefault(c => c.Kind == CrsKind.Utm && c.UtmZone > 0)?.UtmZone ?? 23);
        var w = new PerimeterWindow(s.Project.Reference.IsSet, new GeoPoint.Core.Memorial.ValueFormatter(s.Settings.Format), zn, zone?.South ?? true,
            s.Project.Reference.IsSet ? s.Project.Reference.Height : 0)
        {
            Settings = s.Settings,
            // Linhas de detalhe na vista atual são o padrão; fora de uma planta, linhas de modelo.
            DetailAvailable = ElementUtil.SupportsDetails(s.ActiveView) && ElementUtil.IsPlanLike(s.ActiveView),
        };
        bool ok = Ui.ShowDialog(w, s.MainWindow) == true;
        // Correções de confrontantes aprendidas na janela ficam guardadas mesmo se você cancelar.
        if (w.LearnedSomething) { try { s.SaveSettings(); } catch (Exception ex) { Logger.Error("Salvar correções aprendidas", ex); } }
        if (!ok || w.ResultData is null) return Result.Cancelled;
        var d = w.ResultData;
        var view = s.ActiveView;

        Vec2 start;
        double z;
        XYZ? picked = null;
        switch (d.Placement)
        {
            case PerimeterPlacement.ProjectReference:
                start = ctx0.Coords.Anchor;
                z = s.Project.Reference.AnchorZFeet;
                break;
            case PerimeterPlacement.Coordinates:
                start = ctx0.Coords.FromGeodetic(d.FirstGeodetic!.Value) ?? throw new InvalidOperationException("O projeto não tem ponto de referência.");
                z = s.Project.Reference.AnchorZFeet;
                break;
            default:
                try
                {
                    picked = s.UiDoc.Selection.PickPoint(ObjectSnapTypes.Endpoints | ObjectSnapTypes.Intersections | ObjectSnapTypes.Nearest | ObjectSnapTypes.Points,
                        $"GeoPoint: clique onde fica o vértice {d.StartName}");
                }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                {
                    Ui.Warn("Vista sem plano de trabalho", "Abra uma vista de planta para clicar no ponto inicial.");
                    return Result.Cancelled;
                }
                start = RvtUnits.ToVec(picked);
                z = picked.Z;
                break;
        }

        // Base das medidas: a do documento (frase do texto ou conferência) ou, com coordenadas UTM sem nada que diga, a escolha do usuário.
        var basisChoice = ChooseBasis(s, d);
        if (basisChoice.Cancel) return Result.Cancelled;

        using var t = new Transaction(s.Doc, "GeoPoint: desenhar perímetro");
        t.Start();
        bool refChanged = false;
        if (d.SetReference && picked is not null && d.FirstGeodetic is GeodeticCoord g)
        {
            // O ponto clicado passa a ser o ponto de referência, com a coordenada do primeiro vértice (topo da vista = norte).
            var old = s.Project.Reference;
            s.Project.Reference = new GeoReferenceRecord
            {
                IsSet = true, AnchorX = start.X, AnchorY = start.Y, AnchorZFeet = picked.Z, AnchorLabel = d.StartName,
                Lat = g.LatDeg, Lon = g.LonDeg, Height = old.IsSet ? old.Height : 0,
                InputText = "Desenhar perímetro – " + d.StartText, InputKind = d.InputKind, InputDatum = d.InputDatum,
                Precision = PrecisionClass.Desconhecida,
                Mode = OrientationMode.ViewUp, RotationRad = NorthGuard.ViewRotation(view), NorthConfirmed = true, SetAt = DateTime.Now,
            };
            refChanged = true;
        }
        bool basisChanged = false;
        if (basisChoice.Basis is MeasureBasis nb)
        {
            MeasureBases.Apply(s.Project, nb, basisChoice.Why, d.InputZone, d.InputSouth);
            basisChanged = true;
        }
        else if (d.InputZone is >= 1 and <= 60 && s.Project.Medidas.FusoUtm == 0)
        {
            // Fuso do documento fica fixo: as coordenadas UTM de saída saem no mesmo fuso das que você recebeu.
            s.Project.Medidas.FusoUtm = d.InputZone;
            s.Project.Medidas.FusoSul = d.InputSouth;
            basisChanged = true;
        }
        var ctx = s.NewContext();
        // Azimutes e distâncias do plano UTM (desenho por trechos): convertidos para o terreno, que é o plano do desenho.
        string conv = "";
        Vec2 Fix(Vec2 enu) => enu;
        Func<Vec2, Vec2> fix = Fix;
        if (d.FromCourses && (basisChoice.Basis ?? MeasureBases.Of(s.Project.Medidas)) == MeasureBasis.PlanoUtm && s.Project.Medidas.Definida)
        {
            var at = d.FirstGeodetic ?? (ctx.Coords.HasGeoreference ? ctx.Coords.Origin : (GeodeticCoord?)null);
            if (at is GeodeticCoord gat)
            {
                var lf = LocalFactors.At(gat, ctx.Coords.AutoZone ?? UtmZone.FromLonLat(gat.LonDeg, gat.LatDeg));
                double rot = -lf.ConvergenceDeg * Math.PI / 180, k = lf.GroundPerGrid;
                fix = v => v.Rotate(rot) * k;
                conv = $"\n\nAzimutes e distâncias do plano UTM convertidos para o terreno (convergência {AngleText.FormatDms(lf.ConvergenceDeg, 1)}, fator {lf.GroundPerGrid:0.000000}): as cotas voltam a mostrar os valores do documento.";
            }
            else conv = "\n\n⚠ Os azimutes e distâncias são do plano UTM, mas o projeto ainda não tem ponto de referência: o desenho ficou com os valores como estão (sem a convergência e o fator de escala).";
        }
        // Trechos no plano local (leste/norte, primeiro vértice na origem) → desenho (rotação do norte do projeto).
        // Na posição das coordenadas: cada ponto passa pela conversão geodésica (exato mesmo longe do ponto de referência – o plano
        // local do documento e o do projeto não têm a mesma orientação fora do ponto de referência).
        bool exact = d.Placement == PerimeterPlacement.Coordinates && !d.FromCourses && d.FirstGeodetic is GeodeticCoord && ctx.Coords.HasGeoreference;
        var first = d.FirstGeodetic ?? default;
        Vec2 Map(Vec2 enu) => exact
            ? ctx.Coords.FromGeodetic(Geocentric.FromEnu(first, enu.X, enu.Y, 0, Ellipsoid.GRS80)) ?? start + ctx.Coords.VectorFromEnu(enu)
            : start + ctx.Coords.VectorFromEnu(fix(enu));
        var curves = d.Curves.Select(c => c is ArcCurve
            ? CurveFactory.FromThreePoints(Map(c.Start), Map(c.Mid), Map(c.End))
            : (Curve2)new LineCurve(Map(c.Start), Map(c.End))).ToList();
        var target = CurveTarget.ForActiveView(s.Doc, view, w.UseDetailLines, w.UseDetailLines ? null : z);
        // Linhas com o estilo padrão: elas servem de base para o reconhecimento dos lotes.
        var created = target.Create(s.Doc, curves, null);
        // Confrontantes (da certidão ou digitados) guardados com as linhas: o Reconhecer Lotes aplica no lote deste contorno.
        int pending = d.Closed && created.Count == curves.Count
            ? GeoPoint.Core.Operations.PendingConfrontantes.Store(s.Project, curves, created.Select(c => c.UniqueId).ToList(), d.Confrontantes, d.SourceFile, d.Lados)
            : 0;
        if (refChanged) ControlPointDrawer.RedrawAll(s);
        if (refChanged || pending > 0 || basisChanged) ProjectStore.Save(s.Doc, s.Project);
        t.Commit();
        var ids = created.Select(c => c.Id).ToList();
        if (ids.Count > 0)
        {
            s.UiDoc.Selection.SetElementIds(ids);
            try { s.UiDoc.ShowElements(ids); } catch { }
        }
        string where = d.Placement switch
        {
            PerimeterPlacement.Coordinates => "na posição das coordenadas",
            PerimeterPlacement.ProjectReference => "a partir do ponto de referência do projeto",
            _ => $"a partir do ponto clicado ({d.StartName})",
        };
        Ui.Info("Perímetro desenhado",
            $"{ids.Count} linha(s) criada(s) {where} e selecionada(s).\n\n{d.Summary}" +
            (refChanged ? $"\n\nO vértice {d.StartName} passou a ser o ponto de referência do projeto (o topo da vista é o norte)." : "") +
            (basisChoice.Basis is MeasureBasis bb ? $"\n\nBase das medidas do projeto: {MeasureBases.ShortName(bb)} ({basisChoice.Why}). Cotas, pranchas, quadros e memorial saem nela." : "") + conv +
            (pending > 0
                ? $"\n\n{pending} confrontante(s) ficaram guardados com as linhas. Use 'Reconhecer Lotes' neste contorno: o lote já sai com eles (confira em Gerenciar Lotes)."
                : "\n\nUse 'Reconhecer Lotes' para transformar o contorno em lote."));
        return Result.Succeeded;
    }

    /// <summary>
    /// Base das medidas a gravar no projeto. Documento que diz (ou cuja conferência mostra) a base: usa a dele – e pergunta só se o
    /// projeto já estiver noutra. Coordenadas UTM sem nada que diga e projeto sem base: pergunta, mostrando a diferença no local.
    /// </summary>
    private static (MeasureBasis? Basis, string Why, bool Cancel) ChooseBasis(GpSession s, PerimeterDrawingData d)
    {
        var m = s.Project.Medidas;
        var current = m.Definida ? MeasureBases.Of(m) : null;
        if (d.DetectedBasis is MeasureBasis det)
        {
            if (current is null || current == det) return current == det ? (null, "", false) : (det, d.BasisWhy, false);
            bool change = Ui.Confirm("Base das medidas",
                $"O documento usa {MeasureBases.Name(det)} ({d.BasisWhy}).\n\nO projeto está em {MeasureBases.Name(current.Value)}" +
                (m.Origem.Length > 0 ? $" ({m.Origem})" : "") + ".\n\nMudar o projeto para a base do documento? Cotas, pranchas e memorial passam a sair nela.",
                "Usar a base do documento", "Manter a base do projeto");
            return change ? (det, d.BasisWhy, false) : (null, "", false);
        }
        if (current is not null || d.FromCourses || d.InputZone == 0 || d.FirstGeodetic is not GeodeticCoord g) return (null, "", false);
        var lf = LocalFactors.At(g, new UtmZone(d.InputZone, d.InputSouth));
        double per100 = 100 / lf.GroundPerGrid;
        var td = new TaskDialog("GeoPoint")
        {
            MainInstruction = "Em que plano estão as distâncias do documento?",
            MainContent = "As coordenadas são UTM. As mesmas coordenadas dão distâncias e azimutes diferentes conforme o plano:\n" +
                          $"• no plano UTM: 100,000 m;\n• no terreno: {(100 * lf.GroundPerGrid).ToString("0.000", Fmt.Pt)} m " +
                          $"(diferença de {Math.Abs(per100 - 100) * 10:0} mm a cada 100 m), e azimutes {AngleText.FormatDms(Math.Abs(lf.ConvergenceDeg), 0)} diferentes.\n\n" +
                          "O desenho fica sempre no tamanho do terreno; a escolha decide quais números saem nas cotas, pranchas e memorial.",
            CommonButtons = TaskDialogCommonButtons.Cancel,
        };
        td.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Plano UTM",
            "Distâncias calculadas direto das coordenadas UTM (Pitágoras) – o comum em cartório, prefeitura, planilhas e CAD em UTM.");
        td.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, "Terreno / SGL",
            "Distância horizontal no terreno e azimute verdadeiro – memorial do SIGEF (SGL) e levantamento topográfico.");
        td.AddCommandLink(TaskDialogCommandLinkId.CommandLink3, "Decidir depois", "Fica no terreno; mude em Georreferência › Precisão.");
        return td.Show() switch
        {
            TaskDialogResult.CommandLink1 => (MeasureBasis.PlanoUtm, "escolhida ao desenhar pelas coordenadas UTM", false),
            TaskDialogResult.CommandLink2 => (MeasureBasis.Terreno, "escolhida ao desenhar pelas coordenadas UTM", false),
            TaskDialogResult.CommandLink3 => (null, "", false),
            _ => (null, "", true),
        };
    }
}

[Transaction(TransactionMode.Manual)]
public sealed class CmdImportarKml : CommandBase
{
    protected override string Title => "Importar pontos";
    protected override string? BackupReason => "importar pontos";

    protected override Result Run(GpSession s)
    {
        var view = s.ActiveView;
        if (!ElementUtil.SupportsDetails(view) || view is ViewSheet || !ElementUtil.IsPlanLike(view))
        {
            Ui.Warn("Vista inadequada", "Abra a vista de planta onde os pontos devem aparecer.");
            return Result.Cancelled;
        }
        // Origem: KML/KMZ, planilha (CSV/TXT) ou coordenadas copiadas (Excel, SIGEF, memorial).
        var src = new TaskDialog("GeoPoint – Importar pontos")
        {
            MainInstruction = "De onde vêm as coordenadas?",
            MainContent = "Planilhas: uma linha por ponto com nome e as duas coordenadas (UTM E/N ou latitude/longitude, em graus decimais ou graus/minutos/segundos), separadas por ponto e vírgula, tabulação ou vírgula.",
            CommonButtons = TaskDialogCommonButtons.Cancel,
        };
        src.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Arquivo KML/KMZ (Google Earth / QGIS)");
        src.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, "Planilha CSV ou TXT");
        src.AddCommandLink(TaskDialogCommandLinkId.CommandLink3, "Colar as coordenadas copiadas (Excel, SIGEF, memorial)");
        var choice = src.Show();
        if (choice is not (TaskDialogResult.CommandLink1 or TaskDialogResult.CommandLink2 or TaskDialogResult.CommandLink3)) return Result.Cancelled;
        string path;
        List<GeoPoint.Core.Export.KmlPoint> pts;
        if (choice == TaskDialogResult.CommandLink1)
        {
            var p0 = Ui.OpenFile("Importar pontos do Google Earth / QGIS", "KML/KMZ (*.kml;*.kmz)|*.kml;*.kmz", Folders.Default(s, ""));
            if (p0 is null) return Result.Cancelled;
            path = p0;
            try { pts = GeoPoint.Core.Export.KmlReader.ReadPoints(path); }
            catch (Exception ex) { Ui.Error("Arquivo inválido", "Não foi possível ler o arquivo: " + ex.Message, ex); return Result.Failed; }
            if (pts.Count == 0) { Ui.Info("Sem pontos", "O arquivo não tem marcadores (pontos). Linhas e polígonos não são importados."); return Result.Cancelled; }
        }
        else
        {
            string text;
            if (choice == TaskDialogResult.CommandLink2)
            {
                var p0 = Ui.OpenFile("Importar coordenadas de planilha", "Planilha/texto (*.csv;*.txt)|*.csv;*.txt|Todos|*.*", Folders.Default(s, ""));
                if (p0 is null) return Result.Cancelled;
                path = p0;
                text = System.IO.File.ReadAllText(path);
            }
            else
            {
                path = "Coordenadas coladas";
                text = System.Windows.Clipboard.ContainsText() ? System.Windows.Clipboard.GetText() : "";
                if (string.IsNullOrWhiteSpace(text)) { Ui.Info("Área de transferência vazia", "Copie as linhas da planilha (nome, E, N ou latitude, longitude) e use de novo."); return Result.Cancelled; }
            }
            // Fuso UTM: o do projeto; sem referência, o do primeiro sistema UTM das configurações (ou 23).
            var zone = s.NewContext().Coords.AutoZone;
            int zn = zone?.Number ?? (s.Settings.Memorial.CoordinateSystems.FirstOrDefault(c => c.Kind == CrsKind.Utm && c.UtmZone > 0)?.UtmZone ?? 23);
            bool south = zone?.South ?? true;
            GeoPoint.Core.Export.CoordinateTableReader.Result parsed;
            try { parsed = GeoPoint.Core.Export.CoordinateTableReader.Parse(text, zn, south); }
            catch (Exception ex) { Ui.Warn("Coordenadas", ex.Message); return Result.Cancelled; }
            pts = parsed.Points;
            if (pts.Count == 0) { Ui.Info("Sem coordenadas", "Nenhuma linha com nome e duas coordenadas foi encontrada." + (parsed.Warnings.Count > 0 ? "\n\n" + string.Join("\n", parsed.Warnings.Take(8)) : "")); return Result.Cancelled; }
            // Avisa como as coordenadas foram lidas (datum e, para UTM sem referência no projeto, o fuso).
            var info = new List<string> { parsed.DatumText };
            if (parsed.Kind == "UTM" && zone is null)
                info.Add($"Coordenadas lidas como UTM fuso {zn}{(south ? "S" : "N")}. Se o fuso for outro, defina a referência do projeto (ou o fuso em Configurações) e importe de novo.");
            if (!parsed.DatumFromFile || parsed.Datum is DatumId.Sad69 or DatumId.CorregoAlegre || zone is null)
                Ui.Info("Coordenadas importadas", string.Join("\n\n", info));
            if (parsed.Warnings.Count > 0) Logger.Info("Importar coordenadas: " + string.Join(" | ", parsed.Warnings));
        }

        KmlRow.Formatter = new GeoPoint.Core.Memorial.ValueFormatter(s.Settings.Format);
        var w = new ImportKmlWindow(System.IO.Path.GetFileName(path), pts, s.Project.Reference.IsSet);
        if (Ui.ShowDialog(w, s.MainWindow) != true) return Result.Cancelled;
        var chosen = w.Selected;
        string origem = System.IO.Path.GetFileName(path);
        bool refChanged = false;

        if (w.ClickMode)
        {
            var cp = w.ClickPoint!;
            XYZ pick;
            try
            {
                pick = s.UiDoc.Selection.PickPoint(ObjectSnapTypes.Endpoints | ObjectSnapTypes.Intersections | ObjectSnapTypes.Nearest,
                    $"GeoPoint: clique no local do ponto \"{cp.Nome}\"");
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return Result.Cancelled; }
            var a = RvtUnits.ToVec(pick);
            var old = s.Project.Reference;
            s.Project.Reference = new GeoReferenceRecord
            {
                IsSet = true, AnchorX = a.X, AnchorY = a.Y, AnchorZFeet = pick.Z, AnchorLabel = cp.Nome,
                Lat = cp.Point.Lat, Lon = cp.Point.Lon, Height = cp.Point.Alt > 0 ? cp.Point.Alt : old.IsSet ? old.Height : 0,
                InputText = $"KML/KMZ: {origem} – {cp.Nome}", InputKind = CrsKind.Geographic, InputDatum = DatumId.Wgs84,
                Precision = PrecisionClass.GoogleMapsEarth,
                Mode = OrientationMode.ViewUp, RotationRad = NorthGuard.ViewRotation(view), NorthConfirmed = true, SetAt = DateTime.Now,
            };
            refChanged = true;
        }

        var imported = new List<ControlPoint>();
        foreach (var r in chosen)
        {
            var existing = s.Project.ControlPoints.FirstOrDefault(c => c.Origem == origem && c.Nome == r.Nome);
            var cp = existing ?? new ControlPoint { Origem = origem };
            cp.Nome = string.IsNullOrWhiteSpace(r.Nome) ? r.Point.Name : r.Nome.Trim();
            cp.Lat = r.Point.Lat; cp.Lon = r.Point.Lon; cp.Altitude = r.Point.Alt;
            if (existing is null) s.Project.ControlPoints.Add(cp);
            imported.Add(cp);
        }
        int drawn, lines = 0;
        using (var t = new Transaction(s.Doc, "GeoPoint: importar pontos"))
        {
            t.Start();
            drawn = ControlPointDrawer.Draw(s, view, imported);
            if (refChanged) ControlPointDrawer.RedrawAll(s);
            // Polígono ligando os pontos na ordem (linhas de modelo prontas para Reconhecer Lotes).
            if (w.ConnectLines && imported.Count >= 3)
            {
                var ctxL = s.NewContext();
                var pos = imported.Select(cp => ControlPointCheck.Position(ctxL, cp)).Where(p => p is not null).Select(p => p!.Value).ToList();
                var curves = new List<Curve2>();
                for (int i = 0; i < pos.Count; i++)
                    if (pos[i].DistanceTo(pos[(i + 1) % pos.Count]) > 0.001) curves.Add(new LineCurve(pos[i], pos[(i + 1) % pos.Count]));
                var target = CurveTarget.ForActiveView(s.Doc, view, false);
                lines = target.Create(s.Doc, curves, null).Count;
            }
            ProjectStore.Save(s.Doc, s.Project);
            t.Commit();
        }
        string msg = $"{drawn} ponto(s) importado(s) de {origem} na vista \"{view.Name}\"." + (lines > 0 ? $"\n{lines} linha(s) ligando os pontos: use Reconhecer Lotes para criar o lote." : "") +
                     (refChanged ? $"\nO ponto \"{w.ClickPoint!.Nome}\" passou a ser o ponto de referência do projeto (o topo da tela é o norte)." : "") +
                     "\n\nUse o cruzamento das cruzes laranja (snap de interseção) para desenhar as linhas de limite.";
        var cmp = ControlPointCheck.Compare(s.NewContext()).Where(x => imported.Contains(x.Point) && x.Distance is not null).ToList();
        if (cmp.Count > 0)
            msg += "\n\nConferência com os vértices já desenhados:\n" + string.Join("\n", cmp.Take(12).Select(x => $"• {x.Point.Nome}: {x.VertexName} do {x.Lot!.DisplayName} a {Fmt.N(x.Distance!.Value, 2)} m"));
        Ui.Info("Pontos importados", msg);
        return Result.Succeeded;
    }
}

/// <summary>Diagnóstico de precisão e base das medidas do projeto (plano UTM, terreno/SGL ou elipsoide).</summary>
[Transaction(TransactionMode.Manual)]
public sealed class CmdPrecisao : CommandBase
{
    protected override string Title => "Precisão";
    protected override string? BackupReason => null;

    protected override Result Run(GpSession s)
    {
        var ctx = s.NewContext();
        var info = PrecisionReport.Describe(ctx);
        var current = MeasureBases.Of(ctx.AzType, ctx.DistType, ctx.AreaKind);
        var td = new TaskDialog("GeoPoint")
        {
            MainInstruction = "Precisão de coordenadas, distâncias e azimutes",
            MainContent = string.Join("\n\n", info) + "\n\nEscolha a base das medidas (vale em cotas, pranchas, quadros, memorial, anuência e planilha):",
            CommonButtons = TaskDialogCommonButtons.Close,
        };
        string Mark(MeasureBasis b) => current == b ? " (atual)" : "";
        td.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Plano UTM" + Mark(MeasureBasis.PlanoUtm),
            "Distâncias e azimutes calculados das coordenadas UTM – cartório, prefeitura, planilhas e CAD em UTM.");
        td.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, "Terreno / SGL" + Mark(MeasureBasis.Terreno),
            "Distância horizontal no terreno e azimute verdadeiro – SIGEF (SGL) e levantamento topográfico.");
        td.AddCommandLink(TaskDialogCommandLinkId.CommandLink3, "Elipsoide" + Mark(MeasureBasis.Elipsoide),
            "Distâncias e azimutes geodésicos (sobre o elipsoide).");
        if (s.Project.Medidas.FusoUtm > 0)
            td.AddCommandLink(TaskDialogCommandLinkId.CommandLink4, "Fuso UTM pelo ponto de referência",
                $"Hoje o fuso está fixo em {s.Project.Medidas.FusoUtm} (o do documento das coordenadas).");
        var res = td.Show();
        MeasureBasis? pick = res switch
        {
            TaskDialogResult.CommandLink1 => MeasureBasis.PlanoUtm,
            TaskDialogResult.CommandLink2 => MeasureBasis.Terreno,
            TaskDialogResult.CommandLink3 => MeasureBasis.Elipsoide,
            _ => null,
        };
        bool zoneReset = res == TaskDialogResult.CommandLink4;
        if (pick is null && !zoneReset) return Result.Cancelled;
        if (pick == current && !zoneReset && s.Project.Medidas.Definida) return Result.Succeeded;

        int updated = 0;
        using (var t = new Transaction(s.Doc, "GeoPoint: base das medidas"))
        {
            t.Start();
            if (pick is MeasureBasis b) MeasureBases.Apply(s.Project, b, "escolhida em Precisão");
            if (zoneReset) s.Project.Medidas.FusoUtm = 0;
            // As cotas já desenhadas são refeitas na base nova (mesmas vistas).
            var c2 = s.NewContext();
            var fmt = new GeoPoint.Core.Memorial.ValueFormatter(s.Settings.Format);
            foreach (var g in s.Project.ActiveLots.SelectMany(l => l.Annotations.Select(a => (Lot: l, a.ViewId))).Distinct().GroupBy(x => x.ViewId))
            {
                if (ElementUtil.ByUniqueId(s.Doc, g.Key) is not View v || v is ViewSheet) continue;
                if (s.Project.Sheets.Any(x => x.ViewIds.Contains(g.Key))) continue;   // vistas das pranchas: refeitas ao gerar a prancha
                try { Annotator.Annotate(s.Doc, v, g.Select(x => x.Lot).Distinct().ToList(), c2, fmt, Annotator.Options.From(s.Settings.Annotation)); updated++; }
                catch (Exception ex) { Logger.Error("Refazer as cotas na base nova", ex); }
            }
            ProjectStore.Save(s.Doc, s.Project);
            t.Commit();
        }
        Ui.Info("Precisão",
            (pick is MeasureBasis nb ? $"Base das medidas: {MeasureBases.Name(nb)}." : "") +
            (zoneReset ? "\nFuso UTM: pelo ponto de referência." : "") +
            (updated > 0 ? $"\n\nCotas refeitas em {updated} vista(s). Gere de novo as pranchas e os memoriais para saírem na base nova." : "\n\nGere de novo as pranchas e os memoriais para saírem na base nova."));
        return Result.Succeeded;
    }
}
