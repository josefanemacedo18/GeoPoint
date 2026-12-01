using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using GeoPoint.Core.Calc;
using GeoPoint.Core.Geometry;
using GeoPoint.Core.Memorial;
using GeoPoint.Core.Model;

namespace GeoPoint.Revit.UI;

public sealed class SegmentRow : Notify
{
    private readonly LotRecord _lot;
    private readonly ParcelProject _project;
    private string _confrontante;
    private bool _testada;
    private ConfrontanteTipo _tipo;
    private string _alvo;
    private LadoLote _lado;

    public static IReadOnlyList<KeyValuePair<ConfrontanteTipo, string>> Tipos { get; } = new[]
    {
        new KeyValuePair<ConfrontanteTipo, string>(ConfrontanteTipo.Texto, "Texto / automático"),
        new KeyValuePair<ConfrontanteTipo, string>(ConfrontanteTipo.Lote, "Lote do projeto"),
        new KeyValuePair<ConfrontanteTipo, string>(ConfrontanteTipo.Via, "Via"),
    };

    public static IReadOnlyList<KeyValuePair<LadoLote, string>> Lados { get; } = new[]
    {
        new KeyValuePair<LadoLote, string>(LadoLote.Automatico, "Automático"),
        new KeyValuePair<LadoLote, string>(LadoLote.Frente, "Frente"),
        new KeyValuePair<LadoLote, string>(LadoLote.Fundos, "Fundos"),
        new KeyValuePair<LadoLote, string>(LadoLote.LateralDireita, "Lateral direita"),
        new KeyValuePair<LadoLote, string>(LadoLote.LateralEsquerda, "Lateral esquerda"),
        new KeyValuePair<LadoLote, string>(LadoLote.Outro, "Sem lado"),
    };

    public SegmentRow(LotRecord lot, ParcelProject project, SegmentReport s, ValueFormatter fmt)
    {
        _lot = lot;
        _project = project;
        Curve = s.Curve;
        Mid = s.Curve.Mid;
        Segmento = $"{s.From.Name} – {s.To.Name}";
        Tipo = s.IsArc ? "Arco" : "Reta";
        Comprimento = fmt.DistanceValue(s.LengthHorizontal);
        Azimute = fmt.Angle(s.AzimuthTrue);
        var info = ProjectContext.FindInfo(lot, Mid);
        _confrontante = info?.Confrontante ?? "";
        _testada = info?.Testada == true;
        _tipo = info?.Tipo ?? ConfrontanteTipo.Texto;
        _alvo = _tipo == ConfrontanteTipo.Lote ? info!.LotId : _tipo == ConfrontanteTipo.Via ? info!.ViaId : "";
        _lado = info?.Lado ?? LadoLote.Automatico;
        Resultado = s.Confrontante + (s.Lado != LadoLote.Automatico ? $" ({LadoInfo.Label(s.Lado)})" : "");
        Sugerido = s.ConfrontanteAutomatico ? s.Confrontante : "";
        FromName = s.From.Name;
    }

    public Curve2 Curve { get; }
    public Vec2 Mid { get; }
    public string FromName { get; }
    public string Segmento { get; }
    public string Tipo { get; }
    public string Comprimento { get; }
    public string Azimute { get; }
    public string Sugerido { get; }
    /// <summary>Como sai no memorial (confrontante e lado calculados).</summary>
    public string Resultado { get; }

    public List<IdText> AlvoOptions => _tipo switch
    {
        ConfrontanteTipo.Lote => ProjectContext.SortLots(_project.PhaseLots.Where(l => l.Id != _lot.Id))
            .Select(l => new IdText(l.Id, l.DisplayName + (l.Status == LotStatus.Arquivado ? " (arquivado)" : ""))).Prepend(new IdText("", "(escolha o lote)")).ToList(),
        ConfrontanteTipo.Via => _project.Vias.Select(v => new IdText(v.Id, v.Nome)).Prepend(new IdText("", "(escolha a via)")).ToList(),
        _ => new List<IdText>(),
    };

    public bool AlvoEnabled => _tipo != ConfrontanteTipo.Texto;
    public bool TextoEnabled => _tipo == ConfrontanteTipo.Texto;

    public string Confrontante
    {
        get => _confrontante;
        set
        {
            if (!Set(ref _confrontante, value ?? "")) return;
            Info().Confrontante = _confrontante.Trim();
            Cleanup();
        }
    }

    public ConfrontanteTipo TipoConfrontante
    {
        get => _tipo;
        set
        {
            if (!Set(ref _tipo, value)) return;
            var i = Info();
            i.Tipo = value;
            if (value != ConfrontanteTipo.Lote) i.LotId = "";
            if (value != ConfrontanteTipo.Via) i.ViaId = "";
            _alvo = "";
            OnChanged(nameof(AlvoOptions)); OnChanged(nameof(Alvo)); OnChanged(nameof(AlvoEnabled)); OnChanged(nameof(TextoEnabled));
            Cleanup();
        }
    }

    public string Alvo
    {
        get => _alvo;
        set
        {
            if (!Set(ref _alvo, value ?? "")) return;
            var i = Info();
            if (_tipo == ConfrontanteTipo.Lote) i.LotId = _alvo;
            else if (_tipo == ConfrontanteTipo.Via) { i.ViaId = _alvo; if (_alvo.Length > 0 && !_testada) Testada = true; }
            Cleanup();
        }
    }

    public LadoLote Lado
    {
        get => _lado;
        set
        {
            if (!Set(ref _lado, value)) return;
            Info().Lado = value;
            Cleanup();
        }
    }

    public bool Testada
    {
        get => _testada;
        set
        {
            if (!Set(ref _testada, value)) return;
            Info().Testada = value;
            Cleanup();
        }
    }

    private EdgeInfo Info()
    {
        var i = ProjectContext.FindInfo(_lot, Mid);
        if (i is null)
        {
            i = new EdgeInfo { MX = Mid.X, MY = Mid.Y };
            _lot.EdgeInfos.Add(i);
        }
        return i;
    }

    private void Cleanup() => _lot.EdgeInfos.RemoveAll(e => e.IsEmpty && e.LotId.Length == 0 && e.ViaId.Length == 0);
}

public sealed class VertexChoice
{
    public VertexChoice(string text, Vec2 p) { Text = text; P = p; }
    public string Text { get; }
    public Vec2 P { get; }
}

public partial class LotManagerWindow : Window
{
    private readonly ParcelProject _project;
    private readonly ProjectContext _ctx;
    private readonly ValueFormatter _fmt;
    private List<LotRow> _rows = new();
    private LotRecord? _current;
    private bool _loading;

    public LotManagerWindow(ParcelProject project, ProjectContext ctx, IEnumerable<string>? focusIds = null)
    {
        InitializeComponent();
        _project = project;
        _ctx = ctx;
        _fmt = new ValueFormatter(ctx.Settings.Format);
        Uso.ItemsSource = UseOptions.All;
        RefreshList(focusIds?.FirstOrDefault());
    }

    public List<LotRecord> DeletedLots { get; } = new();
    public bool ShowInRevit { get; private set; }
    public LotRecord? CurrentLot => _current;

    private void RefreshList(string? selectId = null)
    {
        bool arch = ShowArchived.IsChecked == true;
        _ctx.Invalidate();
        _rows = ProjectContext.SortLots(_project.PhaseLots.Where(l => arch || l.Status == LotStatus.Ativo))
            .Select(l => new LotRow(l, SafeArea(l))).ToList();
        LotsGrid.ItemsSource = _rows;
        var sel = _rows.FirstOrDefault(r => r.Lot.Id == (selectId ?? _current?.Id)) ?? _rows.FirstOrDefault();
        LotsGrid.SelectedItem = sel;
        if (sel is null) ShowLot(null);
        Status.Text = $"{_project.Fase.Label}: {_project.ActiveLots.Count()} lote(s) ativo(s), {_project.PhaseLots.Count(l => l.Status == LotStatus.Arquivado)} arquivado(s).";
    }

    private static double SafeArea(LotRecord l)
    {
        try { return l.ToRegion().Area; } catch { return 0; }
    }

    private void Lots_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        CommitFields();
        ShowLot((LotsGrid.SelectedItem as LotRow)?.Lot);
    }

    private void Filter_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        CommitFields();
        RefreshList();
    }

    private void ShowLot(LotRecord? lot)
    {
        _loading = true;
        try
        {
            _current = lot;
            Detail.IsEnabled = lot is not null;
            if (lot is null)
            {
                LotTitle.Text = "Nenhum lote";
                SegGrid.ItemsSource = null;
                return;
            }
            LotTitle.Text = lot.DisplayName + (lot.Status == LotStatus.Arquivado ? "  (arquivado)" : "");
            Nome.Text = lot.Nome;
            Quadra.Text = lot.Quadra;
            Uso.SelectedValue = lot.Uso;
            AreaTitulo.Text = lot.AreaTitulo is double t ? Fmt.Raw(t, 4) : "";
            Observacoes.Text = lot.Observacoes;
            // Proprietário, matrícula e endereço: os dos Dados do Imóvel (um lugar só) ou, marcando a opção, os próprios do lote.
            Matricula.Text = lot.Matricula;
            Endereco.Text = lot.Endereco;
            _owners.Clear();
            foreach (var o in Owners.ForEdit(lot.Proprietarios, lot.Proprietario, lot.Documento)) _owners.Add(o);
            if (_owners.Count == 0) _owners.Add(new OwnerRecord());
            OwnData.IsChecked = lot.HasOwnData;
            ShowOwnData();
            Sentido.SelectedIndex = lot.Clockwise is null ? 0 : lot.Clockwise == true ? 1 : 2;
            History.Text = string.Join(Environment.NewLine, lot.History.OrderByDescending(h => h.Date).Take(12)
                .Select(h => $"{h.Date:dd/MM/yyyy HH:mm} – {h.Description} (área {Fmt.N(h.Area, 2)} m²)"));
            RefreshReport();
        }
        finally { _loading = false; }
    }

    private void RefreshReport()
    {
        if (_current is null) return;
        _ctx.Invalidate();
        LotReport rep;
        try { rep = _ctx.Report(_current); }
        catch (Exception ex)
        {
            Measures.Text = "Não foi possível calcular este lote: " + ex.Message;
            SegGrid.ItemsSource = null;
            return;
        }
        bool old = _loading;
        _loading = true;
        var choices = rep.Vertices.Select(v => new VertexChoice($"{v.Name}  ({Fmt.Raw(v.Enu.X, 2)}; {Fmt.Raw(v.Enu.Y, 2)})", v.Internal)).ToList();
        StartVertex.ItemsSource = choices;
        StartVertex.SelectedIndex = 0;
        _loading = old;

        var parts = new List<string>
        {
            $"Área: {_fmt.Area(rep.AreaLocal)}",
            $"Perímetro: {_fmt.Distance(rep.PerimeterLocal)}",
        };
        if (rep.AreaUtm is double au) parts.Add($"Área UTM: {_fmt.AreaM2(au)}");
        if (rep.Testada > 0) parts.Add($"Testada: {_fmt.Distance(rep.Testada)}");
        if (rep.AreaDeducoes > 0) parts.Add($"Área líquida: {_fmt.AreaM2(rep.AreaLiquida)}");
        if (_current.AreaEdificavel is double ae) parts.Add($"Área edificável: {_fmt.AreaM2(ae)}");
        if (_current.AreaSuperficial is double asup) parts.Add($"Área superficial: {_fmt.AreaM2(asup)}");
        if (_current.AreaTitulo is double t && t > 0) parts.Add($"Diferença p/ título: {Fmt.N(rep.AreaLocal - t, 2)} m² ({Fmt.N((rep.AreaLocal - t) / t * 100, 2)}%)");
        Measures.Text = string.Join("   •   ", parts);
        SegGrid.ItemsSource = rep.Segments.Select(s => new SegmentRow(_current, _project, s, _fmt)).ToList();
    }

    private void Description_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || _current is null) return;
        if (sender == Sentido)
        {
            _current.Clockwise = Sentido.SelectedIndex switch { 1 => true, 2 => false, _ => null };
        }
        else if (sender == StartVertex && StartVertex.SelectedItem is VertexChoice vc)
        {
            _current.StartX = vc.P.X;
            _current.StartY = vc.P.Y;
        }
        RefreshReport();
    }

    private void AutoStart_Click(object sender, RoutedEventArgs e)
    {
        if (_current is null) return;
        _current.StartX = null;
        _current.StartY = null;
        RefreshReport();
    }

    private void Testada_Click(object sender, RoutedEventArgs e)
    {
        // A testada influencia o vértice inicial automático.
        Dispatcher.BeginInvoke(new Action(RefreshReport), System.Windows.Threading.DispatcherPriority.Background);
    }

    private void SegGrid_CellEditEnding(object? sender, DataGridCellEditEndingEventArgs e) { }

    private void SplitEdge_Click(object sender, RoutedEventArgs e)
    {
        if (_current is null || SegGrid.SelectedItem is not SegmentRow row) { Fmt.Msg("Selecione a divisa na tabela."); return; }
        var text = Prompt.Ask(this, "Dividir divisa",
            $"Divisa {row.Segmento} ({row.Comprimento} m).\n\nInforme os comprimentos dos trechos a partir do vértice {row.FromName}, separados por ponto e vírgula (ex.: 8; 4,5).\nO último trecho é o que sobrar. Use para marcar até onde vai cada confrontante.", "");
        if (string.IsNullOrWhiteSpace(text)) return;
        var lengths = new List<double>();
        foreach (var part in text.Split(new[] { ';', '/', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!Fmt.TryNum(part.Trim(), out double v) || v <= 0) { Fmt.Msg($"Comprimento inválido: \"{part.Trim()}\"."); return; }
            lengths.Add(v);
        }
        if (lengths.Sum() >= row.Curve.Length - 0.002) { Fmt.Msg($"A soma dos trechos ({Fmt.N(lengths.Sum(), 2)} m) deve ser menor que a divisa ({row.Comprimento} m)."); return; }
        var pts = GeoPoint.Core.Topology.EdgeSplitter.SplitEdge(_current, row.Curve, lengths);
        if (pts.Count == 0) { Fmt.Msg("Nenhum ponto foi inserido."); return; }
        _current.History.Add(new HistoryEntry { Description = $"Divisa {row.Segmento} dividida em {pts.Count + 1} trechos", Area = SafeArea(_current) });
        VertexRegistry.Register(_ctx, new[] { _current });
        RefreshReport();
    }

    private void MergeEdge_Click(object sender, RoutedEventArgs e)
    {
        if (_current is null || SegGrid.SelectedItem is not SegmentRow row) { Fmt.Msg("Selecione o trecho na tabela (o vértice inicial do trecho será removido)."); return; }
        if (!GeoPoint.Core.Topology.EdgeSplitter.Merge(_current, row.Curve.Start))
        {
            Fmt.Msg($"O vértice {row.FromName} não foi inserido por 'Dividir divisa' (é um encontro de linhas do desenho). Para removê-lo, edite as linhas no Revit.");
            return;
        }
        RefreshReport();
    }

    private void Refresh_Click(object sender, RoutedEventArgs e)
    {
        SegGrid.CommitEdit(DataGridEditingUnit.Row, true);
        RefreshReport();
    }

    private void UseSuggestions_Click(object sender, RoutedEventArgs e)
    {
        if (SegGrid.ItemsSource is not IEnumerable<SegmentRow> rows) return;
        foreach (var r in rows)
            if (r.TipoConfrontante == ConfrontanteTipo.Texto && string.IsNullOrWhiteSpace(r.Confrontante) && !string.IsNullOrWhiteSpace(r.Sugerido)) r.Confrontante = r.Sugerido;
        RefreshReport();
    }

    // ---- Dados próprios do lote (proprietários, matrícula, endereço)
    private readonly System.Collections.ObjectModel.ObservableCollection<OwnerRecord> _owners = new();

    private void OwnData_Click(object sender, RoutedEventArgs e) => ShowOwnData();

    private void ShowOwnData()
    {
        if (OwnersGrid.ItemsSource is null) OwnersGrid.ItemsSource = _owners;
        bool own = OwnData.IsChecked == true;
        OwnPanel.Visibility = own ? Visibility.Visible : Visibility.Collapsed;
        var info = _project.Info;
        var lot = _current;
        string mat = lot is not null && _project.IsOperationResult(lot) && string.IsNullOrWhiteSpace(lot.Matricula)
            ? "sem matrícula (lote resultante de operação)"
            : string.IsNullOrWhiteSpace(info.Matricula) ? "—" : info.Matricula;
        InheritInfo.Text = own
            ? "Dados só deste lote. Campo vazio = o dos Dados do Imóvel."
            : $"Usa os Dados do Imóvel – proprietário: {(string.IsNullOrWhiteSpace(info.Proprietario) ? "—" : info.Proprietario)}" +
              (string.IsNullOrWhiteSpace(info.Documento) ? "" : $" ({info.Documento})") +
              $"; matrícula: {mat}; endereço: {(string.IsNullOrWhiteSpace(info.Endereco) ? "—" : info.Endereco)}.";
    }

    private void AddOwner_Click(object sender, RoutedEventArgs e)
    {
        OwnersGrid.CommitEdit(); OwnersGrid.CommitEdit();
        var o = new OwnerRecord();
        _owners.Add(o);
        OwnersGrid.SelectedItem = o;
    }

    private void RemoveOwner_Click(object sender, RoutedEventArgs e)
    {
        OwnersGrid.CommitEdit(); OwnersGrid.CommitEdit();
        if (OwnersGrid.SelectedItem is OwnerRecord o) _owners.Remove(o);
        if (_owners.Count == 0) _owners.Add(new OwnerRecord());
    }

    /// <summary>Aplica os campos editados ao lote atual.</summary>
    private bool CommitFields()
    {
        if (_current is null) return true;
        SegGrid.CommitEdit(DataGridEditingUnit.Row, true);
        double? area = null;
        if (!string.IsNullOrWhiteSpace(AreaTitulo.Text))
        {
            if (!Fmt.TryNum(AreaTitulo.Text, out double a) || a <= 0)
            {
                Fmt.Msg("Área do título inválida.", icon: MessageBoxImage.Warning);
                return false;
            }
            area = a;
        }
        var l = _current;
        l.Nome = Nome.Text.Trim();
        l.Numero = l.Nome;
        l.Quadra = Quadra.Text.Trim();
        if (Uso.SelectedValue is LotUse u) l.Uso = u;
        if (OwnData.IsChecked == true)
        {
            OwnersGrid.CommitEdit(); OwnersGrid.CommitEdit();
            // Igual ao dado do imóvel = herda (fica vazio no lote; muda junto se o imóvel mudar).
            string Own(string v, string projectValue) => v.Trim() == (projectValue ?? "").Trim() ? "" : v.Trim();
            // Lote resultante de operação guarda a matrícula como digitada (o remanescente fica com a do original).
            l.Matricula = _project.IsOperationResult(l) ? Matricula.Text.Trim() : Own(Matricula.Text, _project.Info.Matricula);
            var owners = Owners.Clean(_owners);
            if (Owners.Names(owners) == (_project.Info.Proprietario ?? "").Trim() && Owners.Documents(owners) == (_project.Info.Documento ?? "").Trim())
                owners.Clear();
            l.SetOwners(owners);
            l.Endereco = Own(Endereco.Text, _project.Info.Endereco);
        }
        else
        {
            // Sem dados próprios: usa os Dados do Imóvel (lote resultante de operação fica sem matrícula).
            l.Matricula = "";
            l.SetOwners(Array.Empty<OwnerRecord>());
            l.Endereco = "";
        }
        l.AreaTitulo = area;
        l.Observacoes = Observacoes.Text.Trim();
        l.Modified = DateTime.Now;
        var row = _rows.FirstOrDefault(r => r.Lot == l);
        return true;
    }

    private void Archive_Click(object sender, RoutedEventArgs e)
    {
        if (_current is null || !CommitFields()) return;
        _current.Status = _current.Status == LotStatus.Ativo ? LotStatus.Arquivado : LotStatus.Ativo;
        _current.History.Add(new HistoryEntry { Description = _current.Status == LotStatus.Ativo ? "Reativado" : "Arquivado", Area = SafeArea(_current) });
        RefreshList(_current.Id);
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (_current is null) return;
        if (MessageBox.Show($"Excluir {_current.DisplayName} do GeoPoint?\n\nAs linhas do desenho não são apagadas; anotações, tabela, linha de propriedade e regiões criadas pelo GeoPoint para este lote serão removidas.", "GeoPoint",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        DeletedLots.Add(_current);
        _project.Lots.Remove(_current);
        _current = null;
        RefreshList();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!CommitFields()) return;
        DialogResult = true;
    }

    private void Show_Click(object sender, RoutedEventArgs e)
    {
        if (!CommitFields()) return;
        ShowInRevit = true;
        DialogResult = true;
    }
}
