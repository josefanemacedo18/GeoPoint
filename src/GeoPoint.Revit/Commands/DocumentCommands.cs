using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using GeoPoint.Core.Calc;
using GeoPoint.Core.Export;
using GeoPoint.Core.Geodesy;
using GeoPoint.Core.Memorial;
using GeoPoint.Core.Model;
using GeoPoint.Revit.Infrastructure;
using GeoPoint.Revit.UI;

namespace GeoPoint.Revit.Commands;

internal static class Folders
{
    public static string Default(GpSession s, string? preferred)
    {
        if (!string.IsNullOrWhiteSpace(preferred) && Directory.Exists(preferred)) return preferred;
        if (!string.IsNullOrWhiteSpace(s.Settings.LastExportFolder) && Directory.Exists(s.Settings.LastExportFolder)) return s.Settings.LastExportFolder;
        try
        {
            if (!string.IsNullOrWhiteSpace(s.Doc.PathName))
            {
                var d = Path.GetDirectoryName(s.Doc.PathName);
                if (!string.IsNullOrWhiteSpace(d) && Directory.Exists(d)) return d;
            }
        }
        catch { }
        return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
    }

    public static void Remember(GpSession s, string file)
    {
        try
        {
            s.Settings.LastExportFolder = Path.GetDirectoryName(file) ?? "";
            s.SaveSettings();
        }
        catch { }
    }

    public static string ProjectName(GpSession s)
    {
        string t = s.Doc.Title ?? "Projeto";
        if (t.EndsWith(".rvt", StringComparison.OrdinalIgnoreCase)) t = t[..^4];
        return Ui.SafeFileName(t);
    }
}

[Transaction(TransactionMode.Manual)]
public sealed class CmdMemorial : CommandBase
{
    protected override string Title => "Memorial descritivo";
    protected override string? BackupReason => "memorial";

    protected override Result Run(GpSession s) => Open(s, null, null);

    internal static Result Open(GpSession s, MemorialKind? kind, OperationRecord? operation)
    {
        if (!s.Project.Lots.Any()) { Ui.Info("Nenhum lote cadastrado", "Use 'Reconhecer Lotes' primeiro."); return Result.Cancelled; }
        if (!NorthGuard.Ensure(s)) return Result.Cancelled;
        var ctx = s.NewContext();
        var pre = LotServices.LotsFromSelection(s);
        var w = new MemorialWindow(s.Project, s.Settings, ctx, pre, s.MainWindow, kind, operation);
        if (Ui.ShowDialog(w, s.MainWindow) != true) return Result.Cancelled;
        try { s.SaveSettings(); } catch (Exception ex) { Logger.Error("Configurações", ex); }
        if (w.InfoChanged || w.MeasuresChanged) s.SaveProject(w.InfoChanged ? "GeoPoint: dados do imóvel" : "GeoPoint: base das medidas");

        var m = s.Settings.Memorial;
        if (m.CoordinateSystems.Any(c => c.Kind != CrsKind.ProjectLocal) && !GeorefGuard.Confirm(s, "O memorial"))
            return Result.Cancelled;
        if ((w.Kind is MemorialKind.Desmembramento or MemorialKind.Remembramento) && !ProcedureGuard.Check(s, w.Operation))
            return Result.Cancelled;
        // Conferência antes de emitir (mesma das pranchas): dados que faltam e diferenças com a matrícula.
        {
            var conf = GeoPoint.Core.Sheets.SheetContent.Build(s.NewContext(), new ValueFormatter(s.Settings.Format),
                new GeoPoint.Core.Sheets.SheetSpec { LotIds = w.Lots.Select(l => l.Id).ToList(), OperationId = operation?.Id ?? "" }, w.Lots,
                m.CoordinateSystems.FirstOrDefault() ?? CrsDef.Utm());
            var pend = conf.Pendencias.Where(p => !p.StartsWith("Projeto sem georreferência")).Distinct().ToList();
            if (pend.Count > 0)
            {
                var td = new TaskDialog("GeoPoint – Conferência antes de emitir")
                {
                    MainInstruction = $"{pend.Count} pendência(s) no memorial",
                    MainContent = "• " + string.Join("\n• ", pend.Take(15)),
                    CommonButtons = TaskDialogCommonButtons.Cancel,
                };
                td.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Gerar o memorial mesmo assim");
                td.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, "Voltar e corrigir");
                if (conf.PendenciaLotIds.Count > 0)
                    td.AddCommandLink(TaskDialogCommandLinkId.CommandLink3, "Selecionar no desenho os lotes com pendência");
                var res = td.Show();
                if (res == TaskDialogResult.CommandLink3)
                    LotServices.SelectSources(s, conf.PendenciaLotIds.Select(s.Project.FindLot).Where(l => l is not null).Select(l => l!));
                if (res != TaskDialogResult.CommandLink1) return Result.Cancelled;
            }
        }

        byte[]? template = null;
        if (!string.IsNullOrWhiteSpace(m.TemplatePath))
        {
            if (File.Exists(m.TemplatePath))
            {
                try { template = File.ReadAllBytes(m.TemplatePath); }
                catch (Exception ex) { Ui.Warn("Modelo indisponível", $"Não foi possível ler o modelo ({ex.Message}). Será usado o modelo padrão."); }
            }
            else Ui.Warn("Modelo não encontrado", $"O modelo configurado não existe mais:\n{m.TemplatePath}\nSerá usado o modelo padrão.");
        }
        var phrases = MemorialPhrases.Load(m.PhrasesPath);
        ctx = s.NewContext();
        var gen = new MemorialGenerator(ctx, phrases);
        // Memoriais individuais: numeração própria de cada lote (P-01…), como nas pranchas individuais.
        var localSettings = s.Settings.Clone();
        localSettings.Naming.Numbering = VertexNumbering.Lote;
        var genLocal = new MemorialGenerator(new ProjectContext(s.Project, localSettings), phrases);

        var jobs = new List<(MemorialRequest req, string name, bool local)>();
        if (w.Kind == MemorialKind.Lotes && m.OneFilePerLot && w.Lots.Count > 1)
            foreach (var l in w.Lots) jobs.Add((new MemorialRequest { Kind = MemorialKind.Lotes, Lots = new() { l }, Date = w.MemorialDate }, $"Memorial descritivo - {l.DisplayName}", false));
        else if (w.Kind == MemorialKind.Desmembramento && w.Operation is { } op)
        {
            if (w.SplitIndividual)
                foreach (var c in ProjectContext.SortLots(op.ChildIds.Select(s.Project.FindLot).Where(l => l is not null).Select(l => l!)))
                    jobs.Add((new MemorialRequest { Kind = MemorialKind.Lotes, Lots = new() { c }, Operation = op, Date = w.MemorialDate },
                        $"Memorial descritivo - {c.DisplayName} ({op.Nome.ToLowerInvariant()})", true));
            if (w.SplitGeneral)
                jobs.Add((new MemorialRequest { Kind = MemorialKind.Desmembramento, Lots = w.Lots, Operation = op, Date = w.MemorialDate }, $"Memorial descritivo - {op.Nome} (geral)", false));
        }
        else if (w.Kind == MemorialKind.Remembramento && w.Operation is { } rop)
        {
            // Remembramento: só o memorial do lote unido (sem histórico nem matrícula).
            foreach (var c in rop.ChildIds.Select(s.Project.FindLot).Where(l => l is not null).Select(l => l!))
                jobs.Add((new MemorialRequest { Kind = MemorialKind.Lotes, Lots = new() { c }, Operation = rop, Date = w.MemorialDate },
                    $"Memorial descritivo - {c.DisplayName} (remembramento)", true));
        }
        else
        {
            string name = w.Kind switch
            {
                MemorialKind.Desmembramento => "Memorial descritivo - " + (w.Operation?.Nome ?? "Desmembramento"),
                MemorialKind.Remembramento => "Memorial descritivo - " + (w.Operation?.Nome ?? "Remembramento"),
                MemorialKind.Loteamento => "Memorial descritivo - Loteamento",
                _ => w.Lots.Count == 1 ? $"Memorial descritivo - {w.Lots[0].DisplayName}" : "Memorial descritivo - Lotes",
            };
            jobs.Add((new MemorialRequest { Kind = w.Kind, Lots = w.Lots, Operation = w.Operation, Date = w.MemorialDate }, name, false));
        }
        if (jobs.Count == 0) { Ui.Info("Memorial", "Nada a gerar: a operação não tem lotes resultantes."); return Result.Cancelled; }
        if (s.Project.Fases.Count > 1)
            jobs = jobs.Select(j => (j.req, $"{j.name} - Fase {s.Project.Fase.Numero}", j.local)).ToList();

        string folder = Folders.Default(s, m.OutputFolder);
        var files = new List<string>();
        if (jobs.Count == 1)
        {
            var path = Ui.SaveFile("Salvar memorial descritivo", "Documento do Word (*.docx)|*.docx", jobs[0].name + ".docx", folder);
            if (path is null) return Result.Cancelled;
            var bytes = (jobs[0].local ? genLocal : gen).Generate(jobs[0].req, template);
            if (!Ui.TryWrite(path, bytes)) return Result.Failed;
            files.Add(path);
        }
        else
        {
            var dir = Ui.PickFolder($"Pasta para os memoriais ({jobs.Count} arquivos)", folder);
            if (dir is null) return Result.Cancelled;
            foreach (var (req, name, local) in jobs)
            {
                var path = Path.Combine(dir, Ui.SafeFileName(name) + ".docx");
                if (!Ui.TryWrite(path, (local ? genLocal : gen).Generate(req, template))) return Result.Failed;
                files.Add(path);
            }
        }
        Folders.Remember(s, files[0]);

        var warnings = gen.Warnings.Concat(genLocal.Warnings).Distinct().ToList();
        foreach (var l in w.Lots.Where(l => l.Status == LotStatus.Ativo))
        {
            try
            {
                int missing = ctx.Report(l).Segments.Count(x => string.IsNullOrWhiteSpace(x.Confrontante));
                if (missing > 0) warnings.Add($"{l.DisplayName}: {missing} divisa(s) sem confrontante.");
            }
            catch { }
        }
        if (m.OpenAfterGenerate) foreach (var f in files.Take(5)) Ui.OpenFile(f);
        string msg = files.Count == 1 ? files[0] : $"{files.Count} arquivos em {Path.GetDirectoryName(files[0])}";
        if (warnings.Count > 0) Ui.Warn("Memorial gerado com avisos", msg + "\n\n• " + string.Join("\n• ", warnings.Take(15)));
        else if (!m.OpenAfterGenerate) Ui.Info("Memorial gerado", msg);
        return Result.Succeeded;
    }
}

[Transaction(TransactionMode.Manual)]
public sealed class CmdExportarSig : CommandBase
{
    protected override string Title => "Exportar para Google Earth / QGIS";

    protected override Result Run(GpSession s)
    {
        if (!s.Project.Reference.IsSet)
        {
            Ui.Warn("Ponto de referência não definido", "Para exportar para o Google Earth ou QGIS é preciso informar a coordenada de um vértice uma vez (Georreferência › Definir Referência). Depois disso este botão usa a referência salva no projeto.");
            return Result.Cancelled;
        }
        if (!NorthGuard.Ensure(s)) return Result.Cancelled;
        if (!s.Project.Lots.Any()) { Ui.Info("Nenhum lote cadastrado", "Use 'Reconhecer Lotes' primeiro."); return Result.Cancelled; }
        // A referência salva no projeto vale sempre: não é preciso informar de novo. Abrir no Google Earth é o caminho direto.
        var rf = s.Project.Reference;
        var fm = new ValueFormatter(s.Settings.Format);
        var choose = new TaskDialog("GeoPoint – Google Earth / QGIS")
        {
            MainInstruction = "Enviar os lotes para o Google Earth",
            MainContent = $"Usando a referência salva no projeto{(string.IsNullOrWhiteSpace(rf.AnchorLabel) ? "" : $" ({rf.AnchorLabel})")}: {fm.Lat(rf.Lat)}, {fm.Lon(rf.Lon)}" +
                          (rf.SetAt > DateTime.MinValue ? $", definida em {rf.SetAt:dd/MM/yyyy}." : "."),
            CommonButtons = TaskDialogCommonButtons.Cancel,
        };
        choose.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Abrir no Google Earth", "Um arquivo por lote, na cor da hachura, com os vértices e as coordenadas. Os arquivos ficam na pasta \"<projeto> - Google Earth\".");
        choose.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, "Exportar arquivos…", "KMZ, KML ou GeoJSON (QGIS), escolhendo a pasta e as opções.");
        var how = choose.Show();
        if (how == TaskDialogResult.CommandLink1) { QuickKmz(s, persistent: true); return Result.Succeeded; }
        if (how != TaskDialogResult.CommandLink2) return Result.Cancelled;
        var ctx = s.NewContext();
        var pre = LotServices.LotsFromSelection(s);
        var rows = ProjectContext.SortLots(s.Project.PhaseLots).Select(l => new LotRow(l, SafeArea(l)) { Selected = pre.Count == 0 ? l.Status == LotStatus.Ativo : pre.Contains(l.Id) }).ToList();
        var k = s.Settings.Kml;
        var opts = new List<OptionItem>
        {
            new("kmz", "KMZ – Google Earth (recomendado)", true),
            new("kml", "KML – Google Earth / QGIS", false),
            new("geojson", "GeoJSON – QGIS", true),
            new("vert", "Incluir cada vértice como ponto (nome e coordenadas) – recomendado para conferir no Earth", true),
            new("edges", "Incluir as divisas como linhas (com azimute e distância)", k.IncludeEdges),
            new("sep", "Um arquivo para cada lote (no Google Earth, cada lote entra separado)", k.OneFilePerLot),
            new("open", "Abrir no Google Earth ao terminar", true),
            new("opacity", "Cor do preenchimento (0 a 1; 0,45 = 45% de cor)", k.FillOpacity),
        };
        var w = new LotPickerWindow("Exportar para Google Earth / QGIS",
            "Os lotes são exportados em latitude/longitude (SIRGAS 2000 ≈ WGS 84) para conferência sobre imagem de satélite: polígono na cor da hachura de cada lote no projeto, com o contorno, as divisas e os vértices com as coordenadas.",
            rows, opts, "Exportar");
        if (Ui.ShowDialog(w, s.MainWindow) != true) return Result.Cancelled;
        bool kmz = w.Option("kmz"), kml = w.Option("kml"), gj = w.Option("geojson");
        if (!kmz && !kml && !gj) { Ui.Warn("Nenhum formato", "Marque pelo menos um formato."); return Result.Cancelled; }
        k.IncludeVertices = w.Option("vert");
        k.IncludeEdges = w.Option("edges");
        k.FillOpacity = Math.Clamp(w.Number("opacity"), 0, 1);
        k.OneFilePerLot = w.Option("sep");
        try { s.SaveSettings(); } catch { }

        string baseName = Folders.ProjectName(s) + " - GeoPoint";
        var path = Ui.SaveFile("Salvar exportação (o nome é usado para todos os formatos)", kmz ? "Google Earth (*.kmz)|*.kmz" : kml ? "KML (*.kml)|*.kml" : "GeoJSON (*.geojson)|*.geojson",
            baseName + (kmz ? ".kmz" : kml ? ".kml" : ".geojson"), Folders.Default(s, null));
        if (path is null) return Result.Cancelled;
        string stem = Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path));
        var lots = w.SelectedLots;
        if (lots.Count == 0) { Ui.Warn("Nenhum lote marcado", "Marque pelo menos um lote."); return Result.Cancelled; }
        var written = new List<string>();
        if (k.OneFilePerLot && (kmz || kml))
        {
            // Um arquivo por lote, na pasta escolhida: "<nome> - Lote 01.kmz", "<nome> - Lote 02.kmz"...
            string dir = Path.GetDirectoryName(path)!, prefix = Path.GetFileNameWithoutExtension(path);
            if (kmz) written.AddRange(EarthExport.WritePerLot(s, ctx, lots, dir, prefix, kmz: true));
            if (kml) written.AddRange(EarthExport.WritePerLot(s, ctx, lots, dir, prefix, kmz: false));
        }
        else
        {
            var kmlText = GisExport.BuildKml(ctx, lots, Folders.ProjectName(s), EarthExport.HatchColors(s, lots));
            if (kmz && Ui.TryWrite(stem + ".kmz", GisExport.BuildKmz(kmlText))) written.Add(stem + ".kmz");
            if (kml && Ui.TryWrite(stem + ".kml", new System.Text.UTF8Encoding(false).GetBytes(kmlText))) written.Add(stem + ".kml");
        }
        if (gj && Ui.TryWrite(stem + ".geojson", new System.Text.UTF8Encoding(false).GetBytes(GisExport.BuildGeoJson(ctx, lots, k.IncludeVertices)))) written.Add(stem + ".geojson");
        if (written.Count == 0) return Result.Failed;
        Folders.Remember(s, written[0]);
        var earth = written.Where(f => f.EndsWith(".kmz", StringComparison.OrdinalIgnoreCase)).ToList();
        if (earth.Count == 0) earth = written.Where(f => f.EndsWith(".kml", StringComparison.OrdinalIgnoreCase)).ToList();
        if (w.Option("open") && earth.Count > 0)
        {
            EarthExport.OpenInEarth(earth);
            if (earth.Count > 1)
                Ui.Info("Exportação concluída", $"{earth.Count} arquivos (um por lote) abrindo no Google Earth, um de cada vez.\n\n" +
                    string.Join("\n", written.Select(Path.GetFileName).Take(20)) + (written.Count > 20 ? $"\n… e mais {written.Count - 20}." : ""));
        }
        else Ui.Info("Exportação concluída", string.Join("\n", written.Take(20)) + (written.Count > 20 ? $"\n… e mais {written.Count - 20}." : "") +
                     "\n\nNo QGIS: Camada › Adicionar camada vetorial e escolha o arquivo .geojson ou .kml.");
        return Result.Succeeded;
    }

    private static double SafeArea(LotRecord l) { try { return l.ToRegion().Area; } catch { return 0; } }

    /// <summary>
    /// Conferência no Google Earth logo depois de definir a referência: um KMZ por lote (cada lote entra separado), na cor da
    /// hachura do lote, com os vértices e as coordenadas. Com mais de um lote, você escolhe quais abrir.
    /// </summary>
    /// <param name="persistent">true = grava na pasta "&lt;projeto&gt; - Google Earth" (ao lado do .rvt); false = pasta temporária.</param>
    internal static void QuickKmz(GpSession s, bool persistent = false)
    {
        if (!NorthGuard.Ensure(s)) return;
        try
        {
            var ctx = s.NewContext();
            // Todos os lotes da fase (os arquivados também, para a situação anterior); os ativos já vêm marcados.
            var lots = ProjectContext.SortLots(s.Project.PhaseLots).ToList();
            if (lots.Count == 0) return;
            if (lots.Count > 1)
            {
                var rows = lots.Select(l => new LotRow(l, SafeArea(l)) { Selected = l.Status == LotStatus.Ativo }).ToList();
                var pick = new LotPickerWindow("Conferir no Google Earth",
                    "Cada lote marcado vai como um arquivo separado para o Google Earth (polígono na cor da hachura do lote, com os vértices e as coordenadas).",
                    rows, null, "Abrir no Google Earth");
                if (Ui.ShowDialog(pick, s.MainWindow) != true) return;
                lots = pick.SelectedLots;
                if (lots.Count == 0) return;
            }
            ctx.Settings.Kml.IncludeVertices = true; // conferência: sempre com todos os pontos
            var dir = persistent ? EarthExport.ProjectFolder(s) : Path.Combine(Path.GetTempPath(), "GeoPoint", GisExport.SafeFileName(Folders.ProjectName(s)));
            var files = EarthExport.WritePerLot(s, ctx, lots, dir, "Conferência", kmz: true);
            EarthExport.OpenInEarth(files);
        }
        catch (Exception ex)
        {
            Logger.Error("KMZ rápido", ex);
            Ui.Warn("Não foi possível abrir no Google Earth", ex.Message);
        }
    }
}

[Transaction(TransactionMode.Manual)]
public sealed class CmdExportarExcel : CommandBase
{
    protected override string Title => "Exportar planilha";

    protected override Result Run(GpSession s)
    {
        if (!s.Project.Lots.Any()) { Ui.Info("Nenhum lote cadastrado", "Use 'Reconhecer Lotes' primeiro."); return Result.Cancelled; }
        if (!NorthGuard.Ensure(s)) return Result.Cancelled;
        var ctx = s.NewContext();
        var pre = LotServices.LotsFromSelection(s);
        var rows = ProjectContext.SortLots(s.Project.PhaseLots).Select(l =>
        {
            double a = 0; try { a = l.ToRegion().Area; } catch { }
            return new LotRow(l, a) { Selected = pre.Count == 0 ? l.Status == LotStatus.Ativo : pre.Contains(l.Id) };
        }).ToList();
        var w = new LotPickerWindow("Planilha Excel", "Gera abas com: lotes (áreas, testadas, títulos), quadro de áreas, vértices (coordenadas em todos os sistemas) e segmentos.", rows, null, "Exportar");
        if (Ui.ShowDialog(w, s.MainWindow) != true) return Result.Cancelled;
        if (!GeorefGuard.Confirm(s, "A planilha")) return Result.Cancelled;
        var path = Ui.SaveFile("Salvar planilha", "Excel (*.xlsx)|*.xlsx", Folders.ProjectName(s) + " - GeoPoint.xlsx", Folders.Default(s, null));
        if (path is null) return Result.Cancelled;
        if (!Ui.TryWrite(path, ExcelReport.Build(ctx, w.SelectedLots))) return Result.Failed;
        Folders.Remember(s, path);
        Ui.OpenFile(path);
        return Result.Succeeded;
    }
}


/// <summary>Exporta as pranchas em DWG: todas num arquivo (lado a lado) ou um arquivo por prancha.</summary>
[Transaction(TransactionMode.Manual)]
public sealed class CmdExportarDwg : CommandBase
{
    protected override string Title => "Exportar DWG";

    protected override Result Run(GpSession s)
    {
        var gp = new HashSet<string>(s.Project.Sheets.Select(g => g.SheetId));
        var sheets = new FilteredElementCollector(s.Doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>()
            .Where(v => !v.IsPlaceholder).OrderBy(v => v.SheetNumber, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (sheets.Count == 0) { Ui.Info("Nenhuma prancha", "Gere as pranchas primeiro (Pranchas)."); return Result.Cancelled; }
        var faseSheets = new HashSet<string>(s.Project.Sheets.Where(g => g.FaseId == s.Project.Fase.Id).Select(g => g.SheetId));
        var rows = sheets.Select(v => new SheetPickRow
        {
            Number = v.SheetNumber, Name = v.Name, PaperText = "", IsGeoPoint = gp.Contains(v.UniqueId), Selected = faseSheets.Contains(v.UniqueId), Tag = v,
        }).ToList();
        if (!rows.Any(r => r.Selected)) foreach (var r in rows.Where(r => r.IsGeoPoint)) r.Selected = true;
        var w = new SheetExportWindow(rows, Folders.Default(s, s.Settings.Memorial.OutputFolder), Folders.ProjectName(s) + " - Pranchas");
        w.ConfigureForDwg();
        if (Ui.ShowDialog(w, s.MainWindow) != true) return Result.Cancelled;
        var chosen = w.Selected.Select(r => (ViewSheet)r.Tag!).ToList();
        if (chosen.Count == 0) { Ui.Warn("Exportar DWG", "Marque pelo menos uma prancha."); return Result.Cancelled; }
        Directory.CreateDirectory(w.OutFolder);
        var warnings = new List<string>();
        string msg;
        if (w.CombineAll)
        {
            string? file = null;
            try { file = DwgExport.Combined(s.Doc, chosen, w.OutFolder, w.OutName, warnings); }
            catch (Exception ex) { Logger.Error("DWG com todas as pranchas", ex); warnings.Add("Não foi possível montar o DWG único: " + ex.Message); }
            if (file is not null) msg = $"{chosen.Count} prancha(s) num DWG só, lado a lado:\n{file}";
            else
            {
                // Sem o arquivo único: um DWG por prancha, para você não ficar sem os arquivos.
                int ok = DwgExport.Separate(s.Doc, chosen, w.OutFolder, w.OutName, warnings);
                msg = $"O DWG único não pôde ser montado; foram gerados {ok} DWG(s), um por prancha, em {w.OutFolder}.";
            }
        }
        else
        {
            int ok = DwgExport.Separate(s.Doc, chosen, w.OutFolder, w.OutName, warnings);
            msg = $"{ok} prancha(s) exportada(s), um DWG cada, em {w.OutFolder}.";
        }
        Folders.Remember(s, Path.Combine(w.OutFolder, "x.dwg"));
        if (w.OpenFolder) Ui.OpenFile(w.OutFolder);
        if (warnings.Count > 0) Ui.Warn("Exportar DWG", msg + "\n\n" + string.Join("\n", warnings.Distinct().Take(15)));
        else Ui.Info("Exportar DWG", msg + "\n\nImagens (satélite, logomarca) vão como arquivos ao lado do DWG: mantenha-os juntos.");
        return Result.Succeeded;
    }
}

/// <summary>Exporta as pranchas em PDF pelo recurso nativo do Revit (escala real, papel de cada prancha).</summary>
[Transaction(TransactionMode.Manual)]
public sealed class CmdExportarPdf : CommandBase
{
    protected override string Title => "Exportar PDF";

    protected override Result Run(GpSession s)
    {
        var gp = new HashSet<string>(s.Project.Sheets.Select(g => g.SheetId));
        var sheets = new FilteredElementCollector(s.Doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>()
            .Where(v => !v.IsPlaceholder).OrderBy(v => v.SheetNumber, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (sheets.Count == 0) { Ui.Info("Nenhuma prancha", "Gere as pranchas primeiro (Pranchas)."); return Result.Cancelled; }
        var faseSheets = new HashSet<string>(s.Project.Sheets.Where(g => g.FaseId == s.Project.Fase.Id).Select(g => g.SheetId));
        var rows = sheets.Select(v =>
        {
            var (fmt, orient, text) = Paper(v);
            return new SheetPickRow
            {
                Number = v.SheetNumber, Name = v.Name, PaperText = text, IsGeoPoint = gp.Contains(v.UniqueId),
                Selected = faseSheets.Contains(v.UniqueId), Tag = (v, fmt, orient, text),
            };
        }).ToList();
        if (!rows.Any(r => r.Selected)) foreach (var r in rows.Where(r => r.IsGeoPoint)) r.Selected = true;
        var w = new SheetExportWindow(rows, Folders.Default(s, s.Settings.Memorial.OutputFolder), Folders.ProjectName(s) + " - Pranchas");
        if (Ui.ShowDialog(w, s.MainWindow) != true) return Result.Cancelled;
        Directory.CreateDirectory(w.OutFolder);
        var chosen = w.Selected.Select(r => ((ViewSheet v, ExportPaperFormat f, PageOrientationType o, string t))r.Tag!).ToList();
        var groups = chosen.GroupBy(x => (x.f, x.o)).ToList();
        int ok = 0;
        var errors = new List<string>();
        foreach (var g in groups)
        {
            var opt = new PDFExportOptions
            {
                PaperFormat = g.Key.f, PaperOrientation = g.Key.o,
                ZoomType = g.Key.f == ExportPaperFormat.Default ? ZoomType.FitToPage : ZoomType.Zoom, ZoomPercentage = 100,
                PaperPlacement = PaperPlacementType.LowerLeft, OriginOffsetX = 0, OriginOffsetY = 0,
                HideCropBoundaries = true, HideScopeBoxes = true, HideReferencePlane = true, HideUnreferencedViewTags = true,
                ColorDepth = ColorDepthType.Color, RasterQuality = RasterQualityType.High, MaskCoincidentLines = true,
                Combine = w.CombineAll,
            };
            if (w.CombineAll) opt.FileName = groups.Count == 1 ? w.OutName : $"{w.OutName} ({g.First().t})";
            try
            {
                if (s.Doc.Export(w.OutFolder, g.Select(x => x.v.Id).ToList(), opt)) ok += g.Count();
                else errors.Add($"{g.First().t}: o Revit não conseguiu exportar.");
            }
            catch (Exception ex) { errors.Add($"{g.First().t}: {ex.Message}"); Logger.Error("Exportar PDF", ex); }
        }
        Folders.Remember(s, Path.Combine(w.OutFolder, "x.pdf"));
        if (w.OpenFolder && ok > 0) Ui.OpenFile(w.OutFolder);
        if (errors.Count > 0) Ui.Warn("Exportar PDF", $"{ok} prancha(s) exportada(s).\n\n" + string.Join("\n", errors));
        else Ui.Info("Exportar PDF", $"{ok} prancha(s) exportada(s) em {w.OutFolder}.");
        return Result.Succeeded;
    }

    /// <summary>Papel da prancha pelo contorno (A4…A0, retrato/paisagem); "Padrão" quando não bate com um tamanho ISO.</summary>
    private static (ExportPaperFormat, PageOrientationType, string) Paper(ViewSheet v)
    {
        try
        {
            var o = v.Outline;
            double w = (o.Max.U - o.Min.U) * 304.8, h = (o.Max.V - o.Min.V) * 304.8;
            var sizes = new[] { (ExportPaperFormat.ISO_A4, 210.0, 297.0, "A4"), (ExportPaperFormat.ISO_A3, 297.0, 420.0, "A3"), (ExportPaperFormat.ISO_A2, 420.0, 594.0, "A2"), (ExportPaperFormat.ISO_A1, 594.0, 841.0, "A1"), (ExportPaperFormat.ISO_A0, 841.0, 1189.0, "A0") };
            foreach (var (f, a, b, name) in sizes)
            {
                if (Math.Abs(w - a) < 4 && Math.Abs(h - b) < 4) return (f, PageOrientationType.Portrait, name + " retrato");
                if (Math.Abs(w - b) < 4 && Math.Abs(h - a) < 4) return (f, PageOrientationType.Landscape, name + " paisagem");
            }
            return (ExportPaperFormat.Default, PageOrientationType.Auto, $"{w:0}×{h:0} mm");
        }
        catch { return (ExportPaperFormat.Default, PageOrientationType.Auto, "padrão"); }
    }
}
