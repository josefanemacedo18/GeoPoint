using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Media;
using GeoPoint.Core.Calc;
using GeoPoint.Core.Model;
using GeoPoint.Core.Processes;
using GeoPoint.Core.Settings;
using GeoPoint.Core.Topology;
using GeoPoint.Core.Urban;

namespace GeoPoint.Revit.UI;

/// <summary>O que fazer depois de fechar a janela do processo (os dados são gravados em todos os casos).</summary>
public enum ProcessAction { Save, Package, Sigef, Excel }

/// <summary>
/// Janela "Processo": procedimento da fase (19 procedimentos de lotes e glebas), lista de documentos, título e certidões,
/// vértices (marcos do INCRA) e tipos de limite, georreferenciamento, dados do parcelamento, condomínio, servidão e superfície,
/// verificação e geração do pacote. Edita o projeto da sessão; nada vai para o modelo do Revit até o comando gravar.
/// </summary>
public sealed class ProcessWindow : Window
{
    private readonly ParcelProject _p;
    private readonly GeoPointSettings _s;
    private readonly TabControl _tabs = new();
    private readonly ComboBox _proc = new() { MinWidth = 380 };
    private readonly ComboBox _lot = new() { MinWidth = 260, DisplayMemberPath = nameof(LotRecord.DisplayName) };
    private readonly TextBlock _procInfo = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 6) };
    private bool _loading;

    public ProcessAction Action { get; private set; } = ProcessAction.Save;
    /// <summary>Lotes escolhidos para os documentos (todos os ativos da fase, ou o lote da janela).</summary>
    public List<LotRecord> Lots { get; private set; } = new();

    private ProcessRecord Pr => _p.EnsureProcess();
    private ProcedureDef? Def => ProcedureCatalog.Find(Pr.ProcedureKey);
    private LotRecord? Lot => _lot.SelectedItem as LotRecord;
    private ProjectContext Ctx() => new(_p, _s);

    public ProcessWindow(ParcelProject p, GeoPointSettings s, LotRecord? preselect)
    {
        _p = p; _s = s;
        Title = "GeoPoint – Processo";
        Width = 1080; Height = 760; MinWidth = 820; MinHeight = 560;
        FontFamily = new FontFamily("Segoe UI"); FontSize = 12;
        ResizeMode = ResizeMode.CanResizeWithGrip;
        Language = XmlLanguage.GetLanguage("pt-BR");   // números com vírgula e datas dd/mm/aaaa nas grades
        try { Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/GeoPoint.Revit;component/UI/Theme.xaml", UriKind.Relative) }); } catch { }

        var lots = ProjectContext.SortLots(_p.ActiveLots).ToList();
        _lot.ItemsSource = lots;
        _lot.SelectedItem = preselect is not null && lots.Contains(preselect) ? preselect : lots.FirstOrDefault();

        var root = new DockPanel { Margin = new Thickness(12) };
        var top = new StackPanel();
        top.Children.Add(new TextBlock { Text = $"Processo da {_p.Fase.Label}", FontSize = 16, FontWeight = FontWeights.SemiBold });
        var row = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        row.Children.Add(new Label { Content = "Procedimento:" });
        row.Children.Add(_proc);
        row.Children.Add(new Label { Content = "   Lote/gleba:" });
        row.Children.Add(_lot);
        top.Children.Add(row);
        top.Children.Add(_procInfo);
        DockPanel.SetDock(top, Dock.Top);
        root.Children.Add(top);

        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
        buttons.Children.Add(Btn("Gerar pacote do processo…", () => Close(ProcessAction.Package), "Todos os documentos do procedimento (memoriais, anuências, quadros, planilhas, relatório) num .zip com o LEIA-ME."));
        buttons.Children.Add(Btn("Planilha SIGEF (.ods)…", () => Close(ProcessAction.Sigef), "Planilha de dados georreferenciados no leiaute da planilha modelo do INCRA."));
        buttons.Children.Add(Btn("Planilha do processo (Excel)…", () => Close(ProcessAction.Excel)));
        var ok = Btn("Salvar", () => Close(ProcessAction.Save)); ok.IsDefault = true; ok.FontWeight = FontWeights.SemiBold;
        buttons.Children.Add(ok);
        var cancel = Btn("Cancelar", () => { DialogResult = false; }); cancel.IsCancel = true;
        buttons.Children.Add(cancel);
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(buttons);
        root.Children.Add(_tabs);
        Content = root;

        var items = ProcedureCatalog.All.Select(d => new ProcItem(d)).ToList();
        _proc.ItemsSource = items;
        _proc.DisplayMemberPath = nameof(ProcItem.Text);
        _loading = true;
        _proc.SelectedItem = items.FirstOrDefault(i => i.Def.Key == Pr.ProcedureKey);
        _loading = false;
        _proc.SelectionChanged += (_, _) => { if (!_loading && _proc.SelectedItem is ProcItem it) { ProcessMigration.SetProcedure(_p, it.Def.Key); Rebuild(); } };
        _lot.SelectionChanged += (_, _) => { if (!_loading) Rebuild(keepTab: true); };
        Rebuild();
    }

    private void Close(ProcessAction a)
    {
        CommitGrids(this);
        Action = a;
        Lots = ProjectContext.SortLots(_p.ActiveLots).ToList();
        DialogResult = true;
    }

    private sealed class ProcItem
    {
        public ProcItem(ProcedureDef d) { Def = d; }
        public ProcedureDef Def { get; }
        public string Text => $"{Def.Escala} – {Def.Nome}";
    }

    // ------------------------------------------------------------------ montagem

    private void Rebuild(bool keepTab = false)
    {
        CommitGrids(this);
        int sel = keepTab ? _tabs.SelectedIndex : 0;
        var def = Def;
        _procInfo.Text = def is null
            ? "Escolha o procedimento: ele define a lista de documentos, os quadros dos memoriais e as verificações."
            : $"{def.Descricao}\nBase legal: {def.BaseLegal}";
        _tabs.Items.Clear();
        _tabs.Items.Add(Tab("Documentos", ChecklistTab(def)));
        _tabs.Items.Add(Tab("Título e certidões", TitleTab()));
        _tabs.Items.Add(Tab("Vértices e limites", VerticesTab(def)));
        if (def is null || def.Has(ProcFeature.Georref) || def.Has(ProcFeature.Sigef) || def.Has(ProcFeature.Marcos))
            _tabs.Items.Add(Tab("Georreferenciamento", GeorefTab()));
        if (def is not null && (def.Has(ProcFeature.Aprovacao) || def.Has(ProcFeature.AcessoControlado) || def.Has(ProcFeature.Descaracterizacao) || def.Has(ProcFeature.Reurb)))
            _tabs.Items.Add(Tab("Parcelamento", ParcelamentoTab(def)));
        if (def is not null && def.Has(ProcFeature.Condominio))
            _tabs.Items.Add(Tab("Condomínio", CondominioTab()));
        if (def is not null && (def.Has(ProcFeature.Servidao) || def.Has(ProcFeature.Superficie)))
            _tabs.Items.Add(Tab("Servidão e superfície", ServidaoTab(def)));
        _tabs.Items.Add(Tab("Verificação", VerificacaoTab()));
        _tabs.SelectedIndex = Math.Min(Math.Max(0, sel), _tabs.Items.Count - 1);
    }

    private static TabItem Tab(string header, UIElement content) => new() { Header = header, Content = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(6) } };

    private static Button Btn(string text, Action click, string? tip = null)
    {
        var b = new Button { Content = text, Margin = new Thickness(0, 0, 6, 0), Padding = new Thickness(10, 3, 10, 3), MinWidth = 80 };
        if (tip is not null) b.ToolTip = tip;
        b.Click += (_, _) =>
        {
            try { click(); }
            catch (Exception ex) { Fmt.Msg(ex.Message, icon: MessageBoxImage.Warning); }
        };
        return b;
    }

    private static TextBlock Hint(string t) => new() { Text = t, TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(0x5F, 0x6B, 0x7A)), Margin = new Thickness(0, 2, 0, 6) };
    private static TextBlock H(string t) => new() { Text = t, FontWeight = FontWeights.SemiBold, FontSize = 13, Margin = new Thickness(0, 10, 0, 4) };

    /// <summary>Formulário de duas colunas (rótulo, campo) ligado às propriedades do objeto.</summary>
    private static Grid Form(object source, params (string Label, string Path, FieldKind Kind, string? Tip)[] fields)
    {
        var g = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        int r = 0;
        foreach (var (label, path, kind, tip) in fields)
        {
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var l = new Label { Content = label + ":", VerticalAlignment = VerticalAlignment.Top };
            Grid.SetRow(l, r); g.Children.Add(l);
            FrameworkElement el;
            var b = new Binding(path) { Source = source, Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.LostFocus, TargetNullValue = "" };
            switch (kind)
            {
                case FieldKind.Check:
                    var cb = new CheckBox { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 0, 4) };
                    b.TargetNullValue = null;
                    cb.SetBinding(CheckBox.IsCheckedProperty, b);
                    el = cb; break;
                case FieldKind.Multi:
                    var tm = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 60, MaxHeight = 160, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 2, 0, 2) };
                    tm.SetBinding(TextBox.TextProperty, b);
                    el = tm; break;
                case FieldKind.Date:
                    b.StringFormat = "dd/MM/yyyy";
                    var td = new TextBox { Width = 110, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 2) };
                    td.SetBinding(TextBox.TextProperty, b);
                    el = td; break;
                case FieldKind.Number:
                    var tn = new TextBox { Width = 110, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 2) };
                    tn.SetBinding(TextBox.TextProperty, b);
                    el = tn; break;
                default:
                    var tx = new TextBox { Margin = new Thickness(0, 2, 0, 2) };
                    tx.SetBinding(TextBox.TextProperty, b);
                    el = tx; break;
            }
            if (tip is not null) el.ToolTip = tip;
            Grid.SetRow(el, r); Grid.SetColumn(el, 1); g.Children.Add(el);
            r++;
        }
        return g;
    }

    private enum FieldKind { Text, Multi, Date, Number, Check }
    private static (string, string, FieldKind, string?) F(string label, string path, FieldKind k = FieldKind.Text, string? tip = null) => (label, path, k, tip);

    private static DataGrid Table<T>(IList<T> items, bool canAdd, params DataGridColumn[] cols)
    {
        var g = new DataGrid
        {
            AutoGenerateColumns = false, CanUserAddRows = canAdd, CanUserDeleteRows = canAdd, HeadersVisibility = DataGridHeadersVisibility.Column,
            ItemsSource = items is System.Collections.IList ? items : items.ToList(), MinHeight = 90, MaxHeight = 320, Margin = new Thickness(0, 2, 0, 6),
            SelectionUnit = DataGridSelectionUnit.CellOrRowHeader,
        };
        foreach (var c in cols) g.Columns.Add(c);
        return g;
    }

    private static DataGridTextColumn TextCol(string header, string path, double width = 120, bool ro = false, string? fmt = null)
    {
        var b = new Binding(path) { Mode = ro ? BindingMode.OneWay : BindingMode.TwoWay, TargetNullValue = "" };
        if (fmt is not null) b.StringFormat = fmt;
        return new DataGridTextColumn { Header = header, Binding = b, Width = new DataGridLength(width), IsReadOnly = ro };
    }

    private static DataGridTextColumn StarCol(string header, string path, bool ro = false)
    {
        var c = TextCol(header, path, 100, ro);
        c.Width = new DataGridLength(1, DataGridLengthUnitType.Star);
        c.ElementStyle = new Style(typeof(TextBlock)) { Setters = { new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap) } };
        return c;
    }

    private static DataGridCheckBoxColumn CheckCol(string header, string path, double width = 60) =>
        new() { Header = header, Binding = new Binding(path) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged }, Width = new DataGridLength(width) };

    private static DataGridComboBoxColumn ComboCol(string header, string path, System.Collections.IEnumerable items, double width = 110, string? display = null, string? value = null)
    {
        var c = new DataGridComboBoxColumn { Header = header, ItemsSource = items, Width = new DataGridLength(width) };
        if (display is not null) c.DisplayMemberPath = display;
        if (value is not null) { c.SelectedValuePath = value; c.SelectedValueBinding = new Binding(path) { Mode = BindingMode.TwoWay }; }
        else c.SelectedItemBinding = new Binding(path) { Mode = BindingMode.TwoWay };
        return c;
    }

    /// <summary>Confirma as edições pendentes das grades (antes de trocar de aba/lote e ao fechar).</summary>
    private static void CommitGrids(DependencyObject root)
    {
        foreach (var g in FindAll<DataGrid>(root))
        {
            try { g.CommitEdit(DataGridEditingUnit.Cell, true); g.CommitEdit(DataGridEditingUnit.Row, true); } catch { }
        }
        if (System.Windows.Input.Keyboard.FocusedElement is TextBox tb) tb.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
    }

    private static IEnumerable<T> FindAll<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is null) yield break;
        var stack = new Stack<DependencyObject>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var d = stack.Pop();
            if (d is T t) yield return t;
            foreach (var c in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>()) stack.Push(c);
        }
    }

    // ------------------------------------------------------------------ aba: documentos

    public sealed class ChecklistRow
    {
        public ChecklistRow(ChecklistItem item, ChecklistState st) { Item = item; State = st; }
        public ChecklistItem Item { get; }
        public ChecklistState State { get; }
        public string Texto => Item.Texto;
        public string Onde => Item.Onde;
        public bool Feito { get => State.Feito; set { State.Feito = value; if (value && State.Data is null) State.Data = DateTime.Today; } }
        public DateTime? Data { get => State.Data; set => State.Data = value; }
        public string Observacao { get => State.Observacao; set => State.Observacao = value ?? ""; }
    }

    private UIElement ChecklistTab(ProcedureDef? def)
    {
        var sp = new StackPanel();
        sp.Children.Add(Form(Pr,
            F("Protocolo nº", nameof(ProcessRecord.Protocolo), tip: "Número do protocolo no cartório, prefeitura ou INCRA."),
            F("Data do protocolo", nameof(ProcessRecord.DataProtocolo), FieldKind.Date),
            F("Observações do processo", nameof(ProcessRecord.Observacoes), FieldKind.Multi)));
        if (def is null) { sp.Children.Add(Hint("Escolha o procedimento para ver a lista de documentos.")); return sp; }
        sp.Children.Add(H("Lista de documentos"));
        sp.Children.Add(Hint("Marque o que já foi providenciado. A lista é de conferência: as exigências variam entre cartórios, prefeituras e o INCRA – confirme com o órgão. A data entra sozinha ao marcar."));
        var rows = def.Documentos.Select(i =>
        {
            if (!Pr.Checklist.TryGetValue(i.Key, out var st)) { st = new ChecklistState(); Pr.Checklist[i.Key] = st; }
            return new ChecklistRow(i, st);
        }).ToList();
        sp.Children.Add(Table(rows, false,
            StarCol("Documento", nameof(ChecklistRow.Texto), ro: true), TextCol("Onde", nameof(ChecklistRow.Onde), 150, ro: true),
            CheckCol("Feito", nameof(ChecklistRow.Feito)), TextCol("Data", nameof(ChecklistRow.Data), 90, fmt: "dd/MM/yyyy"),
            TextCol("Observação", nameof(ChecklistRow.Observacao), 200)));
        int done = rows.Count(r => r.Feito);
        sp.Children.Add(Hint($"{done} de {rows.Count} documento(s) marcados."));
        if (def.Has(ProcFeature.Anuencia) || def.Has(ProcFeature.Titulo))
        {
            sp.Children.Add(H("Anuência dos confrontantes"));
            sp.Children.Add(Form(Pr,
                F("Só das divisas alteradas", nameof(ProcessRecord.AnuenciaSoDivisasAfetadas), FieldKind.Check,
                  "Retificação: pede anuência só dos confrontantes das divisas cuja medida mudou (divisas sem lado definido entram por segurança)."),
                F("Anuência no próprio memorial", nameof(ProcessRecord.AnuenciaNoMemorial), FieldKind.Check,
                  "Acrescenta o quadro de anuência com assinaturas ao memorial (além das cartas individuais).")));
        }
        return sp;
    }

    // ------------------------------------------------------------------ aba: título e certidões

    private UIElement TitleTab()
    {
        var sp = new StackPanel();
        var l = Lot;
        if (l is null) { sp.Children.Add(Hint("Nenhum lote ativo nesta fase.")); return sp; }
        l.Titulo ??= new TitleRecord();
        sp.Children.Add(H($"Medidas do título – {l.DisplayName}"));
        sp.Children.Add(Hint("Como constam na matrícula/transcrição. Usadas no quadro comparativo da retificação (diferença acima da tolerância do perfil urbanístico = divisa alterada)."));
        sp.Children.Add(Form(l.Titulo,
            F("Frente (m)", nameof(TitleRecord.Frente), FieldKind.Number), F("Fundos (m)", nameof(TitleRecord.Fundos), FieldKind.Number),
            F("Lateral direita (m)", nameof(TitleRecord.LateralDireita), FieldKind.Number), F("Lateral esquerda (m)", nameof(TitleRecord.LateralEsquerda), FieldKind.Number)));
        sp.Children.Add(Form(l,
            F("Área do título (m²)", nameof(LotRecord.AreaTitulo), FieldKind.Number), F("Perímetro do título (m)", nameof(LotRecord.PerimetroTitulo), FieldKind.Number),
            F("Fração ideal (0 a 1)", nameof(LotRecord.FracaoIdeal), FieldKind.Number, "Só no condomínio com critério manual.")));
        sp.Children.Add(Form(l.Titulo,
            F("Descrição do título", nameof(TitleRecord.Descricao), FieldKind.Multi, "Texto da descrição na matrícula (vai entre aspas no memorial de retificação)."),
            F("Confrontações do título", nameof(TitleRecord.Confrontacoes), FieldKind.Multi)));

        sp.Children.Add(H("Certidões e documentos com validade"));
        sp.Children.Add(Hint($"A verificação avisa {_s.ValidityWarningDays} dias antes de vencer. \"Sugerir validades\" preenche as vazias pelo tipo (prazos usuais – confira com o órgão)."));
        var cert = Table(l.Certidoes, true,
            ComboEditable("Tipo", nameof(CertidaoRecord.Tipo), ProcedureCatalog.DocumentTypes.Select(d => d.Tipo).ToList(), 230),
            TextCol("Número", nameof(CertidaoRecord.Numero), 110), TextCol("Emissão", nameof(CertidaoRecord.Emissao), 90, fmt: "dd/MM/yyyy"),
            TextCol("Validade", nameof(CertidaoRecord.Validade), 90, fmt: "dd/MM/yyyy"), StarCol("Observação", nameof(CertidaoRecord.Observacao)));
        sp.Children.Add(cert);
        sp.Children.Add(Btn("Sugerir validades", () =>
        {
            CommitGrids(cert);
            int k = 0;
            foreach (var c in l.Certidoes.Where(c => c.Validade is null))
                if (Validity.Suggest(c.Tipo, c.Emissao) is DateTime v) { c.Validade = v; k++; }
            cert.Items.Refresh();
            Fmt.Msg(k == 0 ? "Nenhuma validade sugerida (informe tipo e emissão)." : $"{k} validade(s) preenchida(s).");
        }));

        sp.Children.Add(H("Cadeia de titularidade (atos da matrícula)"));
        sp.Children.Add(Table(l.Cadeia, true,
            TextCol("Data", nameof(TitularidadeEntry.Data), 90, fmt: "dd/MM/yyyy"), TextCol("Matrícula", nameof(TitularidadeEntry.Matricula), 90),
            TextCol("Ato (R-1, AV-2…)", nameof(TitularidadeEntry.Ato), 110), TextCol("Titular", nameof(TitularidadeEntry.Titular), 200),
            TextCol("CPF/CNPJ", nameof(TitularidadeEntry.Documento), 120), StarCol("Descrição", nameof(TitularidadeEntry.Descricao))));
        return sp;
    }

    private static DataGridTemplateColumn ComboEditable(string header, string path, IList<string> items, double width)
    {
        // Combo editável: escolhe da lista ou digita outro tipo.
        var cell = new FrameworkElementFactory(typeof(TextBlock));
        cell.SetBinding(TextBlock.TextProperty, new Binding(path));
        var edit = new FrameworkElementFactory(typeof(ComboBox));
        edit.SetValue(ComboBox.IsEditableProperty, true);
        edit.SetValue(ItemsControl.ItemsSourceProperty, items);
        edit.SetBinding(ComboBox.TextProperty, new Binding(path) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.LostFocus });
        return new DataGridTemplateColumn
        {
            Header = header, Width = new DataGridLength(width),
            CellTemplate = new DataTemplate { VisualTree = cell }, CellEditingTemplate = new DataTemplate { VisualTree = edit },
        };
    }

    // ------------------------------------------------------------------ aba: vértices e limites

    public sealed class MarcoRow
    {
        private readonly FaseRecord _f;
        private readonly string _key;
        public MarcoRow(MarcoLine line, FaseRecord f, string problems) { Line = line; _f = f; _key = line.Key; Problemas = problems; }
        public MarcoLine Line { get; }
        public string Vertice => Line.Vertex.Name;
        public string Limites => string.Join(", ", Line.Limites);
        public string Problemas { get; }
        private MarcoRecord? Get() => _f.Marcos.TryGetValue(_key, out var m) ? m : null;
        private MarcoRecord Ensure() { if (!_f.Marcos.TryGetValue(_key, out var m)) { m = new MarcoRecord(); _f.Marcos[_key] = m; } return m; }
        public string Tipo { get => Get()?.Tipo ?? ""; set => Ensure().Tipo = (value ?? "").Trim().ToUpperInvariant(); }
        public string Codigo { get => Get()?.Codigo ?? ""; set => Ensure().Codigo = (value ?? "").Trim().ToUpperInvariant(); }
        public string Metodo { get => Get()?.Metodo ?? ""; set => Ensure().Metodo = (value ?? "").Trim().ToUpperInvariant(); }
        public double? SigmaE { get => Get()?.SigmaE; set => Ensure().SigmaE = value; }
        public double? SigmaN { get => Get()?.SigmaN; set => Ensure().SigmaN = value; }
        public double? SigmaH { get => Get()?.SigmaH; set => Ensure().SigmaH = value; }
        public MarcoSituacao Situacao { get => Get()?.Situacao ?? MarcoSituacao.Existente; set => Ensure().Situacao = value; }
        public string Descricao { get => Get()?.Descricao ?? ""; set => Ensure().Descricao = value ?? ""; }
    }

    public sealed class EdgeRow
    {
        private readonly LotRecord _lot;
        private readonly SegmentReport _seg;
        public EdgeRow(LotRecord lot, SegmentReport seg) { _lot = lot; _seg = seg; }
        public string Divisa => $"{_seg.From.Name} – {_seg.To.Name}";
        public string Confrontante => _seg.Confrontante;
        public string Medida => Fmt.N(_seg.Dist, 2) + " m";
        private EdgeInfo? Get() => ProjectContext.FindInfo(_lot, _seg.Curve.Mid);
        private EdgeInfo Ensure()
        {
            var i = Get();
            if (i is null) { var m = _seg.Curve.Mid; i = new EdgeInfo { MX = m.X, MY = m.Y }; _lot.EdgeInfos.Add(i); }
            return i;
        }
        public string TipoLimite { get => Get()?.TipoLimite ?? ""; set => Ensure().TipoLimite = value ?? ""; }
        public string Cns { get => Get()?.ConfrontanteCns ?? ""; set => Ensure().ConfrontanteCns = (value ?? "").Trim(); }
        public string Matricula { get => Get()?.ConfrontanteMatricula ?? ""; set => Ensure().ConfrontanteMatricula = (value ?? "").Trim(); }
    }

    private UIElement VerticesTab(ProcedureDef? def)
    {
        var sp = new StackPanel();
        var l = Lot;
        if (l is null) { sp.Children.Add(Hint("Nenhum lote ativo nesta fase.")); return sp; }
        var ctx = Ctx();
        LotReport rep;
        try { rep = ctx.Report(l); }
        catch (Exception ex) { sp.Children.Add(Hint("Não foi possível calcular o lote: " + ex.Message)); return sp; }
        bool sigef = def?.Has(ProcFeature.Sigef) == true;
        var fase = _p.FindFase(l.FaseId) ?? _p.Fase;

        sp.Children.Add(H($"Vértices – {l.DisplayName}"));
        sp.Children.Add(Hint("Tipo M (marco), P (ponto) ou V (virtual); código CCCC-T-NNNN do credenciado no INCRA; método de posicionamento (PG1…PS4) e desvios-padrão em metros. " +
                             "Os dados ficam no vértice da fase: valem para todos os lotes que usam o vértice. Situação: existente, implantado, aviventado ou a implantar (demarcação)."));
        var lines = Marcos.Lines(ctx, l);
        var rows = lines.Select(m => new MarcoRow(m, fase, string.Join(" ", Marcos.Check(m, sigef)))).ToList();
        var metodos = new[] { "" }.Concat(IncraRules.Metodos.Select(m => m.Codigo)).ToList();
        var grid = Table(rows, false,
            TextCol("Vértice", nameof(MarcoRow.Vertice), 60, ro: true),
            ComboCol("Tipo", nameof(MarcoRow.Tipo), new[] { "", "M", "P", "V" }, 50),
            TextCol("Código", nameof(MarcoRow.Codigo), 110),
            ComboCol("Método", nameof(MarcoRow.Metodo), metodos, 70),
            TextCol("σ long/E (m)", nameof(MarcoRow.SigmaE), 80), TextCol("σ lat/N (m)", nameof(MarcoRow.SigmaN), 80), TextCol("σ h (m)", nameof(MarcoRow.SigmaH), 65),
            ComboCol("Situação", nameof(MarcoRow.Situacao), Enum.GetValues(typeof(MarcoSituacao)), 95),
            TextCol("Descrição do marco", nameof(MarcoRow.Descricao), 150),
            TextCol("Limites", nameof(MarcoRow.Limites), 70, ro: true),
            StarCol("Conferência", nameof(MarcoRow.Problemas), ro: true));
        sp.Children.Add(grid);
        var bar = new WrapPanel();
        bar.Children.Add(Btn("Gerar códigos que faltam", () =>
        {
            CommitGrids(grid);
            string cred = _s.Technician.CodigoCredenciado ?? "";
            var keys = ProjectContext.SortLots(_p.ActiveLots).SelectMany(x => { try { return Marcos.Lines(Ctx(), x).Select(m => m.Key); } catch { return Enumerable.Empty<string>(); } });
            int k = Marcos.AssignCodes(_p, fase, cred, keys);
            Fmt.Msg(k == 0 ? "Nenhum código a criar (defina o tipo M/P/V dos vértices sem código)." : $"{k} código(s) criado(s) com o credenciado {cred.ToUpperInvariant()}.");
            Rebuild(keepTab: true);
        }, "Numera os vértices com tipo e sem código (CCCC-T-NNNN), continuando a numeração já usada na fase. O código do credenciado fica em Configurações › Responsável técnico."));
        bar.Children.Add(Btn("Conferir", () => { CommitGrids(grid); Rebuild(keepTab: true); }));
        sp.Children.Add(bar);
        var dup = Marcos.DuplicateCodes(fase);
        if (dup.Count > 0) sp.Children.Add(Hint("⚠ Códigos repetidos em vértices diferentes: " + string.Join(", ", dup)));
        sp.Children.Add(Hint("Métodos: " + string.Join("  ", IncraRules.Metodos.Select(m => $"{m.Codigo} = {m.Descricao}"))));

        sp.Children.Add(H("Divisas – tipo de limite e confrontante"));
        sp.Children.Add(Hint("Tipo de limite do INCRA (LA = artificial, LN = natural) e, para o SIGEF e as anuências, o CNS do cartório e a matrícula do confrontante. Confrontantes que são lotes do projeto usam a matrícula do lote."));
        var limites = new[] { "" }.Concat(IncraRules.LimiteTipos.Select(t => t.Codigo)).ToList();
        sp.Children.Add(Table(rep.Segments.Select(sg => new EdgeRow(l, sg)).ToList(), false,
            TextCol("Divisa", nameof(EdgeRow.Divisa), 100, ro: true), TextCol("Medida", nameof(EdgeRow.Medida), 80, ro: true),
            StarCol("Confrontante", nameof(EdgeRow.Confrontante), ro: true),
            ComboCol("Tipo de limite", nameof(EdgeRow.TipoLimite), limites, 95),
            TextCol("CNS", nameof(EdgeRow.Cns), 90), TextCol("Matrícula", nameof(EdgeRow.Matricula), 100)));
        sp.Children.Add(Hint("Limites: " + string.Join("  ", IncraRules.LimiteTipos.Select(t => $"{t.Codigo} = {t.Descricao}"))));
        return sp;
    }

    // ------------------------------------------------------------------ aba: georreferenciamento

    private UIElement GeorefTab()
    {
        var g = _p.Info.Georref ??= new GeorefInfo();
        var sp = new StackPanel();
        sp.Children.Add(H("Identificação para o SIGEF"));
        sp.Children.Add(Form(g,
            F("Natureza do serviço", nameof(GeorefInfo.NaturezaServico), tip: "Particular, Contrato com Administração Pública…"),
            F("Tipo de pessoa do detentor", nameof(GeorefInfo.TipoPessoa), tip: "Física ou Jurídica"),
            F("Situação", nameof(GeorefInfo.Situacao), tip: "Imóvel Registrado, Área Titulada não Registrada, Área não Titulada"),
            F("Natureza da área", nameof(GeorefInfo.NaturezaArea), tip: "Particular, Assentamento, Território Quilombola…"),
            F("Código do imóvel (SNCR/INCRA)", nameof(GeorefInfo.CodigoSncr)),
            F("CNS do cartório", nameof(GeorefInfo.Cns), tip: "Código Nacional de Serventia do cartório da matrícula.")));
        sp.Children.Add(H("Levantamento"));
        sp.Children.Add(Form(g,
            F("Equipamento", nameof(GeorefInfo.Equipamento)), F("Base de referência", nameof(GeorefInfo.BaseReferencia)),
            F("Metodologia", nameof(GeorefInfo.Metodologia), FieldKind.Multi), F("Data do levantamento", nameof(GeorefInfo.DataLevantamento), FieldKind.Date),
            F("Altura da referência nos vértices sem altura", nameof(GeorefInfo.UsarAltitudeReferencia), FieldKind.Check,
              "Vértices sem altura medida recebem a altitude do ponto de referência do projeto (o SIGEF exige h).")));
        sp.Children.Add(Hint("Código do credenciado no INCRA: Configurações › Responsável técnico. Os vértices (tipo, código, método, sigmas) ficam na aba Vértices e limites."));
        return sp;
    }

    // ------------------------------------------------------------------ aba: parcelamento

    private UIElement ParcelamentoTab(ProcedureDef def)
    {
        var sp = new StackPanel();
        if (def.Has(ProcFeature.Aprovacao))
        {
            sp.Children.Add(H("Aprovação municipal"));
            sp.Children.Add(Form(Pr.Aprovacao,
                F("Órgão", nameof(AprovacaoRecord.Orgao)), F("Ato (decreto, alvará…)", nameof(AprovacaoRecord.Ato)), F("Número", nameof(AprovacaoRecord.Numero)),
                F("Data", nameof(AprovacaoRecord.Data), FieldKind.Date), F("Processo administrativo", nameof(AprovacaoRecord.Processo)),
                F("Prazo das obras", nameof(AprovacaoRecord.PrazoObras), tip: "Cronograma de execução das obras de infraestrutura (Lei 6.766/79, art. 18, V).")));
        }
        if (def.Has(ProcFeature.AcessoControlado))
        {
            sp.Children.Add(H("Loteamento de acesso controlado"));
            sp.Children.Add(Form(Pr.AcessoControlado,
                F("Associação", nameof(AcessoControladoRecord.Associacao)), F("CNPJ da associação", nameof(AcessoControladoRecord.AssociacaoDocumento)),
                F("Ato de permissão", nameof(AcessoControladoRecord.AtoPermissao)), F("Data do ato", nameof(AcessoControladoRecord.DataAto), FieldKind.Date),
                F("Portarias / pontos de controle", nameof(AcessoControladoRecord.Portarias), FieldKind.Multi)));
            sp.Children.Add(Hint("Marque as vias internas como \"acesso controlado\" em Vias. O acesso de pedestres e condutores identificados não pode ser impedido (Lei 6.766/79, art. 2º, § 8º)."));
        }
        if (def.Has(ProcFeature.Descaracterizacao))
        {
            sp.Children.Add(H("Descaracterização (rural → urbano)"));
            var d = Pr.Descaracterizacao;
            sp.Children.Add(Form(d,
                F("Lei do perímetro urbano", nameof(DescaracterizacaoRecord.LeiPerimetro)), F("Data da lei", nameof(DescaracterizacaoRecord.DataLeiPerimetro), FieldKind.Date),
                F("Código SNCR", nameof(DescaracterizacaoRecord.CodigoSncr)), F("NIRF (Receita)", nameof(DescaracterizacaoRecord.Nirf)),
                F("Inscrição no IPTU", nameof(DescaracterizacaoRecord.InscricaoIptu)), F("Protocolo no INCRA", nameof(DescaracterizacaoRecord.ProtocoloIncra)),
                F("Atualização no INCRA (data)", nameof(DescaracterizacaoRecord.DataAtualizacaoIncra), FieldKind.Date),
                F("Averbação na matrícula", nameof(DescaracterizacaoRecord.Averbacao)), F("Data da averbação", nameof(DescaracterizacaoRecord.DataAverbacao), FieldKind.Date)));
            sp.Children.Add(Table(d.Historico, true,
                TextCol("Data", nameof(HistoricoEntry.Data), 90, fmt: "dd/MM/yyyy"), StarCol("Evento", nameof(HistoricoEntry.Evento)), TextCol("Documento", nameof(HistoricoEntry.Documento), 160)));
        }
        if (def.Has(ProcFeature.Reurb))
        {
            sp.Children.Add(H("REURB"));
            var r = Pr.Reurb;
            sp.Children.Add(Form(r,
                F("Núcleo urbano informal", nameof(ReurbRecord.Nucleo)), F("Legitimado / requerente", nameof(ReurbRecord.Legitimado)),
                F("Instrumento", nameof(ReurbRecord.Instrumento), tip: "Legitimação fundiária, legitimação de posse, usucapião…"),
                F("Processo administrativo", nameof(ReurbRecord.Processo)), F("Instauração", nameof(ReurbRecord.DataInstauracao), FieldKind.Date),
                F("CRF nº", nameof(ReurbRecord.Crf)), F("Data da CRF", nameof(ReurbRecord.DataCrf), FieldKind.Date)));
            var mod = new ComboBox { ItemsSource = Enum.GetValues(typeof(ReurbModalidade)), Width = 200, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(210, 0, 0, 6) };
            mod.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, new Binding(nameof(ReurbRecord.Modalidade)) { Source = r, Mode = BindingMode.TwoWay });
            sp.Children.Add(mod);
            var l = Lot;
            if (l is not null)
            {
                sp.Children.Add(H($"Ocupantes – {l.DisplayName}"));
                sp.Children.Add(Hint("A legitimação fundiária alcança núcleos existentes até 22/12/2016 (Lei 13.465/2017, art. 9º, § 2º)."));
                sp.Children.Add(Table(l.Ocupantes, true,
                    TextCol("Nome", nameof(OccupantRecord.Nome), 180), TextCol("CPF", nameof(OccupantRecord.Documento), 110),
                    TextCol("Estado civil", nameof(OccupantRecord.EstadoCivil), 90), TextCol("Profissão", nameof(OccupantRecord.Profissao), 100),
                    TextCol("Cônjuge", nameof(OccupantRecord.Conjuge), 150), TextCol("CPF cônjuge", nameof(OccupantRecord.ConjugeDocumento), 110),
                    TextCol("Início da posse", nameof(OccupantRecord.InicioPosse), 95, fmt: "dd/MM/yyyy"), TextCol("Uso", nameof(OccupantRecord.Uso), 90)));
            }
        }
        return sp;
    }

    // ------------------------------------------------------------------ aba: condomínio

    private UIElement CondominioTab()
    {
        var sp = new StackPanel();
        var list = _p.Condominios.Where(c => c.FaseId == _p.Fase.Id).ToList();
        var lots = ProjectContext.SortLots(_p.ActiveLots).ToList();
        sp.Children.Add(Hint("Edilício: cadastre as unidades (área privativa, uso exclusivo) e a área comum construída – a área comum é rateada pela área privativa. " +
                             "De lotes: o terreno é a gleba; os lotes com uso \"Unidade privativa\" e \"Área comum\" dentro dela entram no quadro automaticamente."));
        var bar = new WrapPanel();
        bar.Children.Add(Btn("Novo condomínio", () =>
        {
            _p.Condominios.Add(new CondominioRecord { FaseId = _p.Fase.Id, TerrenoLotId = Lot?.Id ?? "", Tipo = Pr.ProcedureKey == "condominio_lotes" ? CondominioTipo.Lotes : CondominioTipo.Edilicio });
            Rebuild(keepTab: true);
        }));
        sp.Children.Add(bar);
        foreach (var c in list)
        {
            var box = new GroupBox { Header = c.Denominacao, Margin = new Thickness(0, 6, 0, 6), Padding = new Thickness(6) };
            var inner = new StackPanel();
            inner.Children.Add(Form(c, F("Denominação", nameof(CondominioRecord.Denominacao)), F("Área comum construída (m²)", nameof(CondominioRecord.AreaComumConstruida), FieldKind.Number)));
            var line = new WrapPanel();
            line.Children.Add(new Label { Content = "Tipo:" });
            var tipo = new ComboBox { ItemsSource = Enum.GetValues(typeof(CondominioTipo)), Width = 110 };
            tipo.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, new Binding(nameof(CondominioRecord.Tipo)) { Source = c, Mode = BindingMode.TwoWay });
            line.Children.Add(tipo);
            line.Children.Add(new Label { Content = "  Terreno:" });
            var terr = new ComboBox { ItemsSource = lots, DisplayMemberPath = nameof(LotRecord.DisplayName), SelectedValuePath = nameof(LotRecord.Id), Width = 220 };
            terr.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedValueProperty, new Binding(nameof(CondominioRecord.TerrenoLotId)) { Source = c, Mode = BindingMode.TwoWay });
            line.Children.Add(terr);
            line.Children.Add(new Label { Content = "  Fração ideal por:" });
            var crit = new ComboBox { ItemsSource = Enum.GetValues(typeof(FracaoCriterio)), Width = 120 };
            crit.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, new Binding(nameof(CondominioRecord.Criterio)) { Source = c, Mode = BindingMode.TwoWay });
            line.Children.Add(crit);
            inner.Children.Add(line);
            var units = Table(c.Unidades, true,
                TextCol("Unidade", nameof(UnitRecord.Nome), 110), TextCol("Bloco", nameof(UnitRecord.Bloco), 60), TextCol("Pavimento", nameof(UnitRecord.Pavimento), 80),
                TextCol("Destinação", nameof(UnitRecord.Destinacao), 100), TextCol("Privativa (m²)", nameof(UnitRecord.AreaPrivativa), 90),
                TextCol("Uso exclusivo (m²)", nameof(UnitRecord.AreaUsoExclusivo), 100), TextCol("Comum (m²)", nameof(UnitRecord.AreaComum), 85),
                TextCol("Fração (manual)", nameof(UnitRecord.Fracao), 95));
            inner.Children.Add(new TextBlock { Text = "Unidades (edilício):", Margin = new Thickness(0, 6, 0, 0) });
            inner.Children.Add(units);
            var result = new TextBlock { TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Consolas"), Margin = new Thickness(0, 4, 0, 0) };
            void Calc()
            {
                CommitGrids(box);
                var r = Condominio.Compute(Ctx(), c);
                var sb = new System.Text.StringBuilder();
                sb.AppendLine($"Terreno: {Fmt.N(r.AreaTerreno, 2)} m²   privativa: {Fmt.N(r.TotalPrivativa, 2)} m²   comum: {Fmt.N(r.TotalComum, 2)} m²   soma das frações: {Fmt.N(r.SomaFracoes * 100, 6)}%");
                foreach (var u in r.Unidades)
                    sb.AppendLine($"  {u.Nome,-22} privativa {Fmt.N(u.AreaPrivativa, 2),10}  comum {Fmt.N(u.AreaComum, 2),10}  fração {Fmt.N(u.Fracao, 6),10}  terreno {Fmt.N(u.QuotaTerreno, 2),10} m²");
                foreach (var x in r.Problemas) sb.AppendLine("⚠ " + x);
                result.Text = sb.ToString();
            }
            var bb = new WrapPanel();
            bb.Children.Add(Btn("Calcular frações", Calc));
            bb.Children.Add(Btn("Excluir condomínio", () => { if (MessageBox.Show(this, $"Excluir \"{c.Denominacao}\"?", "GeoPoint", MessageBoxButton.YesNo) == MessageBoxResult.Yes) { _p.Condominios.Remove(c); Rebuild(keepTab: true); } }));
            inner.Children.Add(bb);
            inner.Children.Add(result);
            box.Content = inner;
            sp.Children.Add(box);
        }
        if (list.Count == 0) sp.Children.Add(Hint("Nenhum condomínio nesta fase."));
        return sp;
    }

    // ------------------------------------------------------------------ aba: servidão e superfície

    public sealed class SuperficieRow
    {
        public SuperficieRow(SuperficieRecord r) { R = r; }
        public SuperficieRecord R { get; }
        public string LotId { get => R.LotId; set => R.LotId = value ?? ""; }
        public string AreaLotId { get => R.AreaLotId; set => R.AreaLotId = value ?? ""; }
        public string Superficiarios
        {
            get => string.Join("; ", R.Superficiarios.Select(o => string.IsNullOrWhiteSpace(o.Documento) ? o.Nome : $"{o.Nome} – {o.Documento}"));
            set => R.Superficiarios = (value ?? "").Split(';').Select(x => x.Trim()).Where(x => x.Length > 0).Select(x =>
            {
                int k = x.LastIndexOf(" – ", StringComparison.Ordinal);
                return k > 0 ? new OwnerRecord { Nome = x[..k].Trim(), Documento = x[(k + 3)..].Trim() } : new OwnerRecord { Nome = x };
            }).ToList();
        }
        public string TipoPrazo { get => R.TipoPrazo; set => R.TipoPrazo = value ?? ""; }
        public string Prazo { get => R.Prazo; set => R.Prazo = value ?? ""; }
        public bool Onerosa { get => R.Onerosa; set => R.Onerosa = value; }
        public string Valor { get => R.Valor; set => R.Valor = value ?? ""; }
        public string Finalidade { get => R.Finalidade; set => R.Finalidade = value ?? ""; }
        public string Obrigacoes { get => R.Obrigacoes; set => R.Obrigacoes = value ?? ""; }
    }

    private UIElement ServidaoTab(ProcedureDef def)
    {
        var sp = new StackPanel();
        var lots = ProjectContext.SortLots(_p.ActiveLots).ToList();
        if (def.Has(ProcFeature.Servidao))
        {
            sp.Children.Add(H("Servidões"));
            sp.Children.Add(Hint("Desenhe a faixa como um lote (uso: o que for mais adequado) e escolha aqui a faixa, o imóvel serviente (que cede) e o dominante (que se beneficia). Sem largura, usa a do retângulo equivalente."));
            var list = _p.Servidoes.Where(x => x.FaseId == _p.Fase.Id).ToList();
            var g = Table(list, false,
                ComboCol("Faixa", nameof(ServidaoRecord.FaixaLotId), lots, 150, nameof(LotRecord.DisplayName), nameof(LotRecord.Id)),
                ComboCol("Serviente", nameof(ServidaoRecord.ServienteLotId), lots, 150, nameof(LotRecord.DisplayName), nameof(LotRecord.Id)),
                ComboCol("Dominante", nameof(ServidaoRecord.DominanteLotId), lots, 150, nameof(LotRecord.DisplayName), nameof(LotRecord.Id)),
                TextCol("Dominante (fora do projeto)", nameof(ServidaoRecord.DominanteTexto), 160),
                ComboEditable("Finalidade", nameof(ServidaoRecord.Finalidade), ServidaoFinalidades.All.ToList(), 200),
                TextCol("Largura (m)", nameof(ServidaoRecord.Largura), 80), TextCol("Prazo", nameof(ServidaoRecord.Prazo), 80),
                CheckCol("Onerosa", nameof(ServidaoRecord.Onerosa)), TextCol("Valor", nameof(ServidaoRecord.Valor), 90));
            sp.Children.Add(g);
            var bar = new WrapPanel();
            bar.Children.Add(Btn("Nova servidão", () => { CommitGrids(g); _p.Servidoes.Add(new ServidaoRecord { FaseId = _p.Fase.Id, ServienteLotId = Lot?.Id ?? "" }); Rebuild(keepTab: true); }));
            bar.Children.Add(Btn("Excluir a selecionada", () => { if (g.SelectedItem is ServidaoRecord s) { _p.Servidoes.Remove(s); Rebuild(keepTab: true); } }));
            sp.Children.Add(bar);
        }
        if (def.Has(ProcFeature.Superficie))
        {
            sp.Children.Add(H("Direito de superfície"));
            sp.Children.Add(Hint("Terreno = imóvel do proprietário (concedente). Área = parte do terreno objeto da concessão (vazio = o terreno todo). Superficiários: \"Nome – CPF; Nome – CPF\"."));
            var rows = _p.Superficies.Where(x => x.FaseId == _p.Fase.Id).Select(x => new SuperficieRow(x)).ToList();
            var g = Table(rows, false,
                ComboCol("Terreno", nameof(SuperficieRow.LotId), lots, 150, nameof(LotRecord.DisplayName), nameof(LotRecord.Id)),
                ComboCol("Área", nameof(SuperficieRow.AreaLotId), lots, 150, nameof(LotRecord.DisplayName), nameof(LotRecord.Id)),
                TextCol("Superficiários", nameof(SuperficieRow.Superficiarios), 220),
                ComboCol("Prazo", nameof(SuperficieRow.TipoPrazo), new[] { "Determinado", "Indeterminado" }, 100),
                TextCol("Duração", nameof(SuperficieRow.Prazo), 80), CheckCol("Onerosa", nameof(SuperficieRow.Onerosa)),
                TextCol("Valor", nameof(SuperficieRow.Valor), 90), TextCol("Finalidade", nameof(SuperficieRow.Finalidade), 110),
                StarCol("Obrigações", nameof(SuperficieRow.Obrigacoes)));
            sp.Children.Add(g);
            var bar = new WrapPanel();
            bar.Children.Add(Btn("Novo direito de superfície", () => { CommitGrids(g); _p.Superficies.Add(new SuperficieRecord { FaseId = _p.Fase.Id, LotId = Lot?.Id ?? "" }); Rebuild(keepTab: true); }));
            bar.Children.Add(Btn("Excluir o selecionado", () => { if (g.SelectedItem is SuperficieRow r) { _p.Superficies.Remove(r.R); Rebuild(keepTab: true); } }));
            sp.Children.Add(bar);
        }
        return sp;
    }

    // ------------------------------------------------------------------ aba: verificação

    public sealed class IssueRow
    {
        public string Gravidade { get; init; } = "";
        public string Lote { get; init; } = "";
        public string Mensagem { get; init; } = "";
    }

    private UIElement VerificacaoTab()
    {
        var sp = new StackPanel();
        sp.Children.Add(Hint("Conferência do procedimento (documentos, validades, contiguidade, título, vértices do INCRA, condomínio, servidão, aprovação, REURB…) somada à verificação geral do projeto."));
        var grid = Table(new List<IssueRow>(), false, TextCol("Gravidade", nameof(IssueRow.Gravidade), 80, ro: true), TextCol("Lote", nameof(IssueRow.Lote), 150, ro: true), StarCol("Mensagem", nameof(IssueRow.Mensagem), ro: true));
        grid.MaxHeight = 480;
        var summary = new TextBlock { Margin = new Thickness(0, 4, 0, 4) };
        void Run()
        {
            CommitGrids(this);
            List<ValidationIssue> issues;
            try { issues = ProjectValidator.Validate(Ctx()); }
            catch (Exception ex) { summary.Text = "Não foi possível verificar: " + ex.Message; return; }
            grid.ItemsSource = issues.OrderByDescending(i => i.Severity).Select(i => new IssueRow
            {
                Gravidade = i.Severity switch { DiagnosticSeverity.Error => "Erro", DiagnosticSeverity.Warning => "Atenção", _ => "Info" },
                Lote = i.LotName, Mensagem = i.Message,
            }).ToList();
            summary.Text = $"{issues.Count(i => i.Severity == DiagnosticSeverity.Error)} erro(s), {issues.Count(i => i.Severity == DiagnosticSeverity.Warning)} atenção, {issues.Count(i => i.Severity == DiagnosticSeverity.Info)} informação(ões).";
        }
        sp.Children.Add(Btn("Verificar agora", Run));
        sp.Children.Add(summary);
        sp.Children.Add(grid);
        Run();
        return sp;
    }
}
