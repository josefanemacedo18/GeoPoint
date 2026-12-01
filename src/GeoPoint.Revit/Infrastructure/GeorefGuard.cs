namespace GeoPoint.Revit.Infrastructure;

/// <summary>
/// Pergunta antes de emitir um documento com coordenadas num projeto sem georreferência: as coordenadas saem locais e o cartório não
/// consegue localizá-las no Google Earth.
/// </summary>
internal static class GeorefGuard
{
    /// <param name="document">O que vai ser gerado ("O memorial", "As pranchas"...).</param>
    /// <returns>true para gerar (projeto georreferenciado, ou o usuário confirmou).</returns>
    public static bool Confirm(GpSession s, string document)
    {
        if (s.Project.Reference.IsSet) return true;
        return Ui.Confirm("Projeto sem georreferência",
            $"Este projeto ainda não tem o ponto de referência (comando 'Definir Referência').\n\n{document} sairá com as coordenadas LOCAIS do projeto, " +
            "e não em SIRGAS 2000: o cartório não consegue localizar essas coordenadas no Google Earth.\n\nDeseja gerar mesmo assim?",
            "Gerar com coordenadas locais", "Cancelar (definir a referência antes)");
    }
}
