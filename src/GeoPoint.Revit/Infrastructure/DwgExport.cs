using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;

namespace GeoPoint.Revit.Infrastructure;

/// <summary>
/// Exportação das pranchas para DWG pelo exportador do próprio Revit. O Revit não junta várias pranchas num DWG só (cada prancha vira
/// um arquivo); para isso o GeoPoint monta uma folha temporária com cópias das pranchas lado a lado (elementos da folha copiados e
/// vistas duplicadas com o detalhamento), exporta essa folha e desfaz tudo – o projeto não muda.
/// </summary>
internal static class DwgExport
{
    private const double Ft = 304.8;

    /// <summary>Opções: tudo num arquivo (vistas e vínculos sem referência externa), milímetros, cores verdadeiras.</summary>
    public static DWGExportOptions Options() => new()
    {
        MergedViews = true,
        FileVersion = ACADVersion.R2018,
        TargetUnit = ExportUnit.Millimeter,
        Colors = ExportColorMode.TrueColorPerView,
        HideScopeBox = true,
        HideReferencePlane = true,
        HideUnreferenceViewTags = true,
        SharedCoords = false,
    };

    /// <summary>Um DWG por prancha. Devolve quantas foram exportadas.</summary>
    public static int Separate(Document doc, IReadOnlyList<ViewSheet> sheets, string folder, string name, List<string> warnings)
    {
        int ok = 0;
        foreach (var sh in sheets)
        {
            try
            {
                string file = Ui.SafeFileName($"{name} - {sh.SheetNumber} - {sh.Name}");
                if (doc.Export(folder, file, new List<ElementId> { sh.Id }, Options())) ok++;
                else warnings.Add($"{sh.SheetNumber}: o Revit não conseguiu exportar.");
            }
            catch (Exception ex) { warnings.Add($"{sh.SheetNumber}: {ex.Message}"); Logger.Error("Exportar DWG", ex); }
        }
        return ok;
    }

    /// <summary>
    /// Todas as pranchas num DWG só, lado a lado (da esquerda para a direita, na ordem dada), com 3 cm entre elas. Devolve o arquivo
    /// gravado ou null.
    /// </summary>
    public static string? Combined(Document doc, IReadOnlyList<ViewSheet> sheets, string folder, string name, List<string> warnings)
    {
        if (sheets.Count == 0) return null;
        using var tg = new TransactionGroup(doc, "GeoPoint: DWG com todas as pranchas (temporário)");
        tg.Start();
        try
        {
            ViewSheet big;
            using (var t = new Transaction(doc, "GeoPoint: montar a folha do DWG"))
            {
                t.Start();
                big = ViewSheet.Create(doc, ElementId.InvalidElementId);
                try { big.Name = "GeoPoint - DWG (temporária)"; } catch { }
                double x = 0, gap = 30 / Ft;
                var copyOpts = new CopyPasteOptions();
                copyOpts.SetDuplicateTypeNamesHandler(new UseDestinationTypes());
                foreach (var sh in sheets)
                {
                    var ids = new FilteredElementCollector(doc, sh.Id).WhereElementIsNotElementType()
                        .Where(e => e.OwnerViewId == sh.Id && e is not Viewport && e.Id != sh.Id && e.Category is not null)
                        .Select(e => e.Id).ToList();
                    var vps = sh.GetAllViewports().Select(id => doc.GetElement(id)).OfType<Viewport>().ToList();
                    var (min, max) = Extents(doc, sh, ids, vps);
                    var offset = new XYZ(x - min.X, -min.Y, 0);
                    var move = Transform.CreateTranslation(offset);

                    // Elementos da folha (carimbo, textos, linhas, regiões, imagens): em bloco; se falhar, um a um.
                    try { if (ids.Count > 0) ElementTransformUtils.CopyElements(sh, ids, big, move, copyOpts); }
                    catch
                    {
                        int fails = 0;
                        foreach (var id in ids)
                            try { ElementTransformUtils.CopyElements(sh, new List<ElementId> { id }, big, move, copyOpts); } catch { fails++; }
                        if (fails > 0) warnings.Add($"{sh.SheetNumber}: {fails} elemento(s) da folha não puderam ser copiados.");
                    }

                    // Vistas: cada vista só pode estar numa folha, então entra uma cópia com o detalhamento, no mesmo lugar.
                    foreach (var vp in vps)
                    {
                        if (doc.GetElement(vp.ViewId) is not View v) continue;
                        try
                        {
                            if (!v.CanViewBeDuplicated(ViewDuplicateOption.WithDetailing)) { warnings.Add($"{sh.SheetNumber}: a vista \"{v.Name}\" não pôde ser copiada."); continue; }
                            var dup = v.Duplicate(ViewDuplicateOption.WithDetailing);
                            var center = vp.GetBoxCenter() + offset;
                            var nv = Viewport.Create(doc, big.Id, dup, center);
                            try { nv.ChangeTypeId(vp.GetTypeId()); } catch { }
                            doc.Regenerate();
                            nv.SetBoxCenter(center);
                        }
                        catch (Exception ex) { warnings.Add($"{sh.SheetNumber}: vista \"{v.Name}\" – {ex.Message}"); Logger.Error("DWG: vista", ex); }
                    }
                    x += (max.X - min.X) + gap;
                }
                t.Commit();
            }
            string file = Ui.SafeFileName(name);
            bool ok = doc.Export(folder, file, new List<ElementId> { big.Id }, Options());
            if (!ok) { warnings.Add("O Revit não conseguiu exportar o DWG."); return null; }
            var path = Path.Combine(folder, file + ".dwg");
            return File.Exists(path) ? path : Directory.GetFiles(folder, file + "*.dwg").OrderByDescending(File.GetLastWriteTime).FirstOrDefault();
        }
        finally
        {
            // A folha temporária e as cópias das vistas saem: o projeto fica como estava.
            try { tg.RollBack(); } catch (Exception ex) { Logger.Error("DWG: desfazer a folha temporária", ex); }
        }
    }

    /// <summary>Retângulo ocupado pela prancha (elementos da folha e vistas), em pés.</summary>
    private static (XYZ Min, XYZ Max) Extents(Document doc, ViewSheet sh, List<ElementId> ids, List<Viewport> vps)
    {
        double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
        void Add(XYZ a, XYZ b) { x0 = Math.Min(x0, Math.Min(a.X, b.X)); y0 = Math.Min(y0, Math.Min(a.Y, b.Y)); x1 = Math.Max(x1, Math.Max(a.X, b.X)); y1 = Math.Max(y1, Math.Max(a.Y, b.Y)); }
        foreach (var id in ids)
            if (doc.GetElement(id)?.get_BoundingBox(sh) is { } bb) Add(bb.Min, bb.Max);
        foreach (var vp in vps)
            try { var o = vp.GetBoxOutline(); Add(o.MinimumPoint, o.MaximumPoint); } catch { }
        if (x0 > x1)
        {
            var o = sh.Outline;
            return (new XYZ(o.Min.U, o.Min.V, 0), new XYZ(o.Max.U, o.Max.V, 0));
        }
        return (new XYZ(x0, y0, 0), new XYZ(x1, y1, 0));
    }

    private sealed class UseDestinationTypes : IDuplicateTypeNamesHandler
    {
        public DuplicateTypeAction OnDuplicateTypeNamesFound(DuplicateTypeNamesHandlerArgs args) => DuplicateTypeAction.UseDestinationTypes;
    }
}
