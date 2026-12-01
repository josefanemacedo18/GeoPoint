using System.Linq;
using Autodesk.Revit.UI;
using GeoPoint.Core.Model;

namespace GeoPoint.Revit.Infrastructure;

/// <summary>
/// Antes de emitir pranchas ou memorial de uma operação: se a situação da fase (ex.: Desdobro) diz outro procedimento que o registrado
/// na operação (ex.: Desmembramento), avisa e pergunta qual nome usar. Os documentos saem com o nome da operação.
/// </summary>
internal static class ProcedureGuard
{
    /// <returns>false = cancelar.</returns>
    public static bool Check(GpSession s, OperationRecord? op)
    {
        if (op is null) return true;
        var fase = s.Project.Fases.FirstOrDefault(f => f.Id == op.FaseId) ?? s.Project.Fase;
        string sit = (fase?.Situacao ?? "").Trim();
        if (sit.Length == 0 || ProcedureNames.TypeOf(sit) is null || ProcedureNames.Same(sit, op.Nome)) return true;
        bool canRename = ProcedureNames.TypeOf(sit) == op.Type;
        var td = new TaskDialog("GeoPoint – Procedimento")
        {
            MainInstruction = "A fase e a operação têm procedimentos diferentes",
            MainContent = $"A fase \"{fase!.Label}\" está como {sit}, mas a operação foi registrada como {op.Nome}.\n\n" +
                          $"Os documentos (título, carimbo, transcrição e memorial) saem com o nome da operação: {op.Nome.ToUpperInvariant()}.",
            CommonButtons = TaskDialogCommonButtons.Cancel,
        };
        td.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, $"Gerar como {op.Nome}", "Como a operação foi registrada.");
        if (canRename)
            td.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, $"Mudar a operação para {ProcedureNames.Resolve(op.Type, sit)} e gerar",
                "O cálculo é o mesmo; só muda o nome do procedimento nos documentos.");
        else
            td.AddCommandLink(TaskDialogCommandLinkId.CommandLink3, "Cancelar e corrigir a fase",
                $"{sit} não é o mesmo tipo de operação ({op.Nome} {(op.Type == OperationType.Desmembramento ? "divide" : "junta")} lotes). Corrija a situação no comando Fases.");
        var res = td.Show();
        if (res == TaskDialogResult.CommandLink1) return true;
        if (res == TaskDialogResult.CommandLink2 && canRename)
        {
            op.Procedimento = ProcedureNames.Resolve(op.Type, sit);
            s.SaveProject("GeoPoint: procedimento da operação");
            return true;
        }
        return false;
    }
}
