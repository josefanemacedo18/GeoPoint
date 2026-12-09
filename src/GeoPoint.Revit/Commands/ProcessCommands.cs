using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using GeoPoint.Core.Calc;
using GeoPoint.Core.Export;
using GeoPoint.Core.Memorial;
using GeoPoint.Core.Model;
using GeoPoint.Core.Processes;
using GeoPoint.Revit.Infrastructure;
using GeoPoint.Revit.UI;

namespace GeoPoint.Revit.Commands;

/// <summary>
/// Processo (1.18): procedimento da fase, documentos exigidos, título e certidões, vértices do INCRA, georreferenciamento,
/// parcelamento, condomínio, servidão e superfície; gera o pacote do processo, a planilha do SIGEF e a planilha do processo.
/// </summary>
[Transaction(TransactionMode.Manual)]
public sealed class CmdProcesso : CommandBase
{
    protected override string Title => "Processo";
    protected override string? BackupReason => "processo";

    protected override Result Run(GpSession s)
    {
        if (!s.Project.ActiveLots.Any()) { Ui.Info("Nenhum lote nesta fase", "Use 'Reconhecer Lotes' (ou crie a fase) primeiro."); return Result.Cancelled; }
        var sel = LotServices.LotsFromSelection(s);
        var pre = s.Project.ActiveLots.FirstOrDefault(l => sel.Contains(l.Id));
        var w = new ProcessWindow(s.Project, s.Settings, pre);
        if (Ui.ShowDialog(w, s.MainWindow) != true) return Result.Cancelled;
        s.SaveProject("GeoPoint: processo");
        try
        {
            return w.Action switch
            {
                ProcessAction.Package => Package(s, w.Lots),
                ProcessAction.Sigef => Sigef(s, w.Lots),
                ProcessAction.Excel => Excel(s, w.Lots),
                _ => Result.Succeeded,
            };
        }
        catch (InvalidOperationException ex)
        {
            // Os dados já foram gravados; só o arquivo não saiu.
            Ui.Warn("Processo", ex.Message);
            return Result.Succeeded;
        }
    }

    private static string ProcName(GpSession s) => ProcessMigration.Current(s.Project)?.Nome ?? (string.IsNullOrWhiteSpace(s.Project.Situacao) ? "Processo" : s.Project.Situacao);

    private static Result Package(GpSession s, List<LotRecord> lots)
    {
        var def = ProcessMigration.Current(s.Project);
        if (def is null) { Ui.Warn("Procedimento", "Escolha o procedimento da fase (Processo › Procedimento) antes de gerar o pacote."); return Result.Cancelled; }
        if ((def.Has(ProcFeature.Georref) || def.Has(ProcFeature.Sigef)) && !GeorefGuard.Confirm(s, "O pacote do processo")) return Result.Cancelled;

        var m = s.Settings.Memorial;
        byte[]? template = null;
        if (!string.IsNullOrWhiteSpace(m.TemplatePath) && File.Exists(m.TemplatePath))
        {
            try { template = File.ReadAllBytes(m.TemplatePath); }
            catch (Exception ex) { Ui.Warn("Modelo indisponível", $"Não foi possível ler o modelo ({ex.Message}). Será usado o modelo padrão."); }
        }
        var phrases = MemorialPhrases.Load(m.PhrasesPath);
        var res = ProcessPackageBuilder.Build(s.NewContext(), phrases, template, lots, DateTime.Today);
        if (res.Items.Count == 0) { Ui.Warn("Pacote do processo", "Nenhum documento foi gerado.\n\n• " + string.Join("\n• ", res.Pendencias.Take(15))); return Result.Failed; }

        var td = new TaskDialog("GeoPoint – Pacote do processo")
        {
            MainInstruction = $"{res.Items.Count} arquivo(s) – {def.Nome}",
            MainContent = res.Pendencias.Count == 0 ? "Nenhuma pendência encontrada." :
                $"{res.Pendencias.Count} pendência(s) (vão também no LEIA-ME):\n• " + string.Join("\n• ", res.Pendencias.Take(12)) + (res.Pendencias.Count > 12 ? "\n…" : ""),
            CommonButtons = TaskDialogCommonButtons.Cancel,
        };
        td.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Salvar num arquivo .zip");
        td.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, "Salvar numa pasta (arquivos soltos)");
        var choice = td.Show();
        string baseName = Ui.SafeFileName($"Processo - {def.Nome} - {Folders.ProjectName(s)}" + (s.Project.Fases.Count > 1 ? $" - Fase {s.Project.Fase.Numero}" : ""));
        string folder = Folders.Default(s, m.OutputFolder);
        if (choice == TaskDialogResult.CommandLink1)
        {
            var path = Ui.SaveFile("Salvar pacote do processo", "Arquivo compactado (*.zip)|*.zip", baseName + ".zip", folder);
            if (path is null) return Result.Cancelled;
            if (!Ui.TryWrite(path, ProcessPackage.Zip(res.Items, res.Readme))) return Result.Failed;
            Folders.Remember(s, path);
            if (Ui.Confirm("Pacote gerado", $"{path}\n\nAbrir a pasta?")) Ui.OpenFolder(Path.GetDirectoryName(path)!);
            return Result.Succeeded;
        }
        if (choice == TaskDialogResult.CommandLink2)
        {
            var dir = Ui.PickFolder("Pasta para o pacote do processo", folder);
            if (dir is null) return Result.Cancelled;
            string root = Path.Combine(dir, baseName);
            foreach (var it in res.Items)
            {
                var path = Path.Combine(root, it.Path.Replace('/', Path.DirectorySeparatorChar));
                try { Directory.CreateDirectory(Path.GetDirectoryName(path)!); }
                catch (Exception ex) { Ui.Error("Pacote do processo", $"Não foi possível criar a pasta: {ex.Message}"); return Result.Failed; }
                if (!Ui.TryWrite(path, it.Bytes)) return Result.Failed;
            }
            Ui.TryWrite(Path.Combine(root, "LEIA-ME.txt"), new System.Text.UTF8Encoding(true).GetBytes(res.Readme.Replace("\r\n", "\n").Replace("\n", "\r\n")));
            Folders.Remember(s, Path.Combine(dir, "x"));
            Ui.OpenFolder(root);
            return Result.Succeeded;
        }
        return Result.Cancelled;
    }

    private static Result Sigef(GpSession s, List<LotRecord> lots)
    {
        if (!GeorefGuard.Confirm(s, "A planilha do SIGEF")) return Result.Cancelled;
        if (lots.Count > 1 && !Ui.Confirm("Planilha SIGEF", $"{lots.Count} lotes/glebas ativos na fase: cada um vira uma parcela (aba perimetro_N) da mesma planilha.\n\nContinuar?")) return Result.Cancelled;
        var r = SigefOds.Build(s.NewContext(), lots);
        var path = Ui.SaveFile("Salvar planilha do SIGEF", "Planilha OpenDocument (*.ods)|*.ods", Ui.SafeFileName($"SIGEF - {Folders.ProjectName(s)}") + ".ods", Folders.Default(s, null));
        if (path is null) return Result.Cancelled;
        if (!Ui.TryWrite(path, r.Bytes)) return Result.Failed;
        Folders.Remember(s, path);
        string msg = r.Warnings.Count == 0 ? "Sem pendências." : $"{r.Warnings.Count} pendência(s):\n• " + string.Join("\n• ", r.Warnings.Take(15)) + (r.Warnings.Count > 15 ? "\n…" : "");
        Ui.Info("Planilha do SIGEF gerada", path + "\n\n" + msg + "\n\nConfira a planilha no LibreOffice/Excel antes de enviar ao SIGEF.");
        return Result.Succeeded;
    }

    private static Result Excel(GpSession s, List<LotRecord> lots)
    {
        var bytes = ProcessExcel.Build(s.NewContext(), lots, DateTime.Today);
        var path = Ui.SaveFile("Salvar planilha do processo", "Pasta de trabalho do Excel (*.xlsx)|*.xlsx", Ui.SafeFileName($"Processo - {ProcName(s)} - {Folders.ProjectName(s)}") + ".xlsx", Folders.Default(s, null));
        if (path is null) return Result.Cancelled;
        if (!Ui.TryWrite(path, bytes)) return Result.Failed;
        Folders.Remember(s, path);
        if (Ui.Confirm("Planilha gerada", $"{path}\n\nAbrir agora?")) Ui.OpenFile(path);
        return Result.Succeeded;
    }
}
