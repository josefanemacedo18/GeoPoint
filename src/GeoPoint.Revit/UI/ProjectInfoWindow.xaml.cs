using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using GeoPoint.Core.Model;
using GeoPoint.Core.Settings;

namespace GeoPoint.Revit.UI;

public partial class ProjectInfoWindow : Window
{
    private readonly ProjectInfo _info;
    private readonly ObservableCollection<OwnerRecord> _owners;

    /// <param name="situacao">Situação da fase atual (só informação: ela é definida no comando Fases).</param>
    public ProjectInfoWindow(ProjectInfo info, GeoPointSettings settings, string situacao = "")
    {
        InitializeComponent();
        _info = info;
        _owners = new ObservableCollection<OwnerRecord>(Owners.ForEdit(info.Proprietarios, info.Proprietario, info.Documento));
        if (_owners.Count == 0) _owners.Add(new OwnerRecord());
        OwnersGrid.ItemsSource = _owners;
        SituacaoInfo.Text = (situacao.Length > 0 ? $"{situacao} (fase atual). " : "") +
                            "A situação é de cada fase: altere no comando Fases. Desmembramento/desdobro e remembramento/unificação são escolhidos ao registrar a operação.";
        Tipo.SelectedIndex = info.TipoImovel == "Rural" ? 1 : 0;
        Denominacao.Text = info.Denominacao;
        Endereco.Text = info.Endereco;
        Bairro.Text = info.Bairro;
        Municipio.Text = info.Municipio;
        UF.Text = info.UF;
        Cep.Text = info.Cep;
        Comarca.Text = info.Comarca;
        Cartorio.Text = info.Cartorio;
        Matricula.Text = info.Matricula;
        Inscricao.Text = info.InscricaoMunicipal;
        Ccir.Text = info.Ccir;
        Car.Text = info.Car;
        Finalidade.Text = info.Finalidade;
        RrtArt.Text = info.RrtArt;
        var names = settings.RuleProfiles.Select(p => p.Name).ToList();
        Profile.ItemsSource = names;
        var current = settings.FindProfile(info.RuleProfileName)?.Name;
        Profile.SelectedItem = current;
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        OwnersGrid.CommitEdit(); OwnersGrid.CommitEdit();
        _info.SetOwners(_owners);
        _info.TipoImovel = Tipo.SelectedIndex == 1 ? "Rural" : "Urbano";
        _info.Denominacao = Denominacao.Text.Trim();
        _info.Endereco = Endereco.Text.Trim();
        _info.Bairro = Bairro.Text.Trim();
        _info.Municipio = Municipio.Text.Trim();
        _info.UF = UF.Text.Trim().ToUpperInvariant();
        _info.Cep = Cep.Text.Trim();
        _info.Comarca = Comarca.Text.Trim();
        _info.Cartorio = Cartorio.Text.Trim();
        _info.Matricula = Matricula.Text.Trim();
        _info.InscricaoMunicipal = Inscricao.Text.Trim();
        _info.Ccir = Ccir.Text.Trim();
        _info.Car = Car.Text.Trim();
        _info.Finalidade = Finalidade.Text.Trim();
        _info.RrtArt = RrtArt.Text.Trim();
        _info.RuleProfileName = Profile.SelectedItem as string ?? "";
        DialogResult = true;
    }

    private void AddOwner_Click(object sender, RoutedEventArgs e)
    {
        OwnersGrid.CommitEdit(); OwnersGrid.CommitEdit();
        var o = new OwnerRecord();
        _owners.Add(o);
        OwnersGrid.SelectedItem = o;
        OwnersGrid.CurrentCell = new System.Windows.Controls.DataGridCellInfo(o, OwnersGrid.Columns[0]);
        OwnersGrid.BeginEdit();
    }

    private void RemoveOwner_Click(object sender, RoutedEventArgs e)
    {
        OwnersGrid.CommitEdit(); OwnersGrid.CommitEdit();
        if (OwnersGrid.SelectedItem is OwnerRecord o) _owners.Remove(o);
        if (_owners.Count == 0) _owners.Add(new OwnerRecord());
    }
}
