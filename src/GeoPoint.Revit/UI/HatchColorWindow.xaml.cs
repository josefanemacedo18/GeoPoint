using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GeoPoint.Core.Model;

namespace GeoPoint.Revit.UI;

/// <summary>Uma linha da janela de cores: o lote, a cor da paleta escolhida ou a cor personalizada.</summary>
public sealed class HatchColorRow : Notify
{
    public const string Auto = "Automática";
    public const string Custom = "Personalizada";
    private readonly (byte R, byte G, byte B) _auto;
    private string _choice;
    private string _hex;
    private readonly Action _changed;

    public HatchColorRow(LotRecord lot, (byte R, byte G, byte B) auto, Action changed)
    {
        Lot = lot;
        _auto = auto;
        _changed = changed;
        var c = LotPalette.Parse(lot.HatchColor);
        _hex = c is null ? "" : LotPalette.ToHex(c.Value);
        _choice = c is null ? Auto : LotPalette.Named.FirstOrDefault(n => (n.R, n.G, n.B) == c.Value).Name ?? Custom;
    }

    public LotRecord Lot { get; }
    public string Name => Lot.DisplayName;
    public IReadOnlyList<string> Choices { get; } = new[] { Auto }.Concat(LotPalette.Named.Select(n => n.Name)).Concat(new[] { Custom }).ToList();

    public string Choice
    {
        get => _choice;
        set
        {
            if (!Set(ref _choice, value)) return;
            // Cor da paleta: preenche o código; automática: limpa.
            var named = LotPalette.Named.FirstOrDefault(n => n.Name == value);
            if (named.Name is not null) _hex = LotPalette.ToHex((named.R, named.G, named.B));
            else if (value == Auto) _hex = "";
            OnChanged(nameof(Hex));
            OnChanged(nameof(Swatch));
            _changed();
        }
    }

    public string Hex
    {
        get => _hex;
        set
        {
            if (!Set(ref _hex, value)) return;
            if (LotPalette.Parse(value) is { } c)
            {
                var named = LotPalette.Named.FirstOrDefault(n => (n.R, n.G, n.B) == c);
                _choice = named.Name ?? Custom;
                OnChanged(nameof(Choice));
            }
            OnChanged(nameof(Swatch));
            _changed();
        }
    }

    /// <summary>A cor que vai valer (a escolhida, ou a automática).</summary>
    public (byte R, byte G, byte B) Color => _choice == Auto ? _auto : LotPalette.Parse(_hex) ?? _auto;
    public bool Valid => _choice == Auto || LotPalette.Parse(_hex) is not null;
    public Brush Swatch => new SolidColorBrush(System.Windows.Media.Color.FromRgb(Color.R, Color.G, Color.B));
    /// <summary>Valor gravado no lote ("" = automática).</summary>
    public string Stored => _choice == Auto ? "" : LotPalette.Parse(_hex) is { } c ? LotPalette.ToHex(c) : "";
}

public partial class HatchColorWindow : Window
{
    private readonly List<HatchColorRow> _rows;

    /// <param name="lots">Lotes na ordem do comando (a posição define a cor automática).</param>
    public HatchColorWindow(IReadOnlyList<LotRecord> lots)
    {
        InitializeComponent();
        _rows = lots.Select((l, i) => new HatchColorRow(l, LotPalette.Of(i), UpdateWarning)).ToList();
        Grid.ItemsSource = _rows;
        UpdateWarning();
    }

    private void Grid_CellEditEnding(object? sender, DataGridCellEditEndingEventArgs e) => UpdateWarning();

    /// <summary>Avisa de código inválido e de lotes com cores parecidas demais (difíceis de distinguir na prancha).</summary>
    private void UpdateWarning()
    {
        if (Warning is null || _rows is null) return;
        var msgs = new List<string>();
        foreach (var r in _rows.Where(r => !r.Valid)) msgs.Add($"{r.Name}: \"{r.Hex}\" não é uma cor (use #RRGGBB, ex.: #2E8B57).");
        for (int i = 0; i < _rows.Count; i++)
            for (int j = i + 1; j < _rows.Count; j++)
                if (LotPalette.Similar(_rows[i].Color, _rows[j].Color))
                    msgs.Add($"{_rows[i].Name} e {_rows[j].Name} estão com cores muito parecidas.");
        Warning.Text = msgs.Count == 0 ? "" : "⚠ " + string.Join("\n⚠ ", msgs.Take(8)) + (msgs.Count > 8 ? $"\n… e mais {msgs.Count - 8}." : "");
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        var bad = _rows.FirstOrDefault(r => !r.Valid);
        if (bad is not null) { Fmt.Msg($"{bad.Name}: \"{bad.Hex}\" não é uma cor. Use #RRGGBB (ex.: #2E8B57) ou escolha da paleta."); return; }
        foreach (var r in _rows) r.Lot.HatchColor = r.Stored;
        DialogResult = true;
    }
}
