using System.Linq;
using System.Windows;
using GeoPoint.Core.Model;
using GeoPoint.Core.Settings;

namespace GeoPoint.Revit.UI;

/// <summary>
/// Dados comuns do processo e da localização. Proprietários, matrícula, inscrição municipal, endereço, CCIR e CAR são de cada lote
/// (Gerenciar Lotes) – nenhum dado aparece nas duas janelas.
/// </summary>
public partial class ProjectInfoWindow : Window
{
    private readonly ProjectInfo _info;

    /// <param name="situacao">Situação da fase atual (só informação: ela é definida no comando Fases).</param>
    public ProjectInfoWindow(ProjectInfo info, GeoPointSettings settings, string situacao = "")
    {
        InitializeComponent();
        _info = info;
        SituacaoInfo.Text = (situacao.Length > 0 ? $"{situacao} (fase atual). " : "") +
                            "A situação é de cada fase: altere no comando Fases. Desmembramento/desdobro e remembramento/unificação são escolhidos ao registrar a operação.";
        Tipo.SelectedIndex = info.TipoImovel == "Rural" ? 1 : 0;
        Denominacao.Text = info.Denominacao;
        Bairro.Text = info.Bairro;
        Municipio.Text = info.Municipio;
        UF.Text = info.UF;
        Cep.Text = info.Cep;
        Comarca.Text = info.Comarca;
        Cartorio.Text = info.Cartorio;
        Finalidade.Text = info.Finalidade;
        RrtArt.Text = info.RrtArt;
        var names = settings.RuleProfiles.Select(p => p.Name).ToList();
        Profile.ItemsSource = names;
        Profile.SelectedItem = settings.FindProfile(info.RuleProfileName)?.Name;
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        _info.TipoImovel = Tipo.SelectedIndex == 1 ? "Rural" : "Urbano";
        _info.Denominacao = Denominacao.Text.Trim();
        _info.Bairro = Bairro.Text.Trim();
        _info.Municipio = Municipio.Text.Trim();
        _info.UF = UF.Text.Trim().ToUpperInvariant();
        _info.Cep = Cep.Text.Trim();
        _info.Comarca = Comarca.Text.Trim();
        _info.Cartorio = Cartorio.Text.Trim();
        _info.Finalidade = Finalidade.Text.Trim();
        _info.RrtArt = RrtArt.Text.Trim();
        _info.RuleProfileName = Profile.SelectedItem as string ?? "";
        DialogResult = true;
    }
}
