using GeoPoint.Core.Calc;
using GeoPoint.Core.Geometry;

namespace GeoPoint.Core.Sheets;

/// <summary>Estilos de linha. <see cref="Grade"/> fica ATRÁS do desenho (no Revit vai para a vista, antes das hachuras).</summary>
public enum PLineStyle { Moldura, Bloco, Fina, Grade, Tracejada, Vermelha, MeioFio, Limite, Papel, Divisao, Hachura, Preenchimento }
public enum PTextH { Left, Center, Right }
public enum PTextV { Top, Middle, Bottom }

/// <summary>Elemento gráfico da prancha, em mm no papel (origem no canto inferior esquerdo).</summary>
public abstract record SheetPrim;
/// <summary>Linha; <see cref="PLineStyle.Hachura"/> e <see cref="PLineStyle.Preenchimento"/> usam a cor (Cr, Cg, Cb).</summary>
public sealed record PLine(Vec2 A, Vec2 B, PLineStyle Style, byte Cr = 0, byte Cg = 0, byte Cb = 0) : SheetPrim;
public sealed record PFill(IReadOnlyList<Vec2> Pts, byte R, byte G, byte B, bool Hatch = false, bool Cross = false) : SheetPrim;
public sealed record PText(Vec2 At, string Text, double SizeMm, bool Bold = false, PTextH H = PTextH.Left, PTextV V = PTextV.Top, double Rotation = 0, byte R = 0, byte G = 0, byte B = 0) : SheetPrim
{
    public int LineCount => Text.Split('\n').Length;
}
public sealed record PImage(PaperRect Rect, string Key) : SheetPrim;
public sealed record PCircle(Vec2 C, double Radius, bool Filled, byte R = 0, byte G = 0, byte B = 0) : SheetPrim;

/// <summary>Dados para desenhar uma prancha.</summary>
public sealed class SheetRenderInput
{
    public SheetTemplate Template { get; init; } = SheetTemplate.Default();
    public SheetContent Content { get; init; } = new();
    public int Scale { get; init; } = 500;
    public string Folha { get; init; } = "01";
    public string SheetNumber { get; init; } = "";
    public DateTime Date { get; init; } = DateTime.Today;
    /// <summary>Coordenada da grade para um ponto do papel (null = sem grade).</summary>
    public Func<Vec2, (double A, double B)?>? CrsAt { get; init; }
    public bool Geographic { get; init; }
    public bool WestAsO { get; init; } = true;
    public SheetTable? Table { get; init; }
    public PaperRect? TableRect { get; init; }
    /// <summary>Direção do norte no papel (vetor unitário).</summary>
    public Vec2 North { get; init; } = new(0, 1);
    /// <summary>false = carimbo próprio do escritório (família de carimbo): só o conteúdo do mapa.</summary>
    public bool FrameAndBlocks { get; init; } = true;
    /// <summary>Cores das hachuras por índice (convenções).</summary>
    public IReadOnlyList<(byte R, byte G, byte B)> Palette { get; init; } = new[] { ((byte)220, (byte)60, (byte)50) };
    /// <summary>Imagens disponíveis ("croqui", "logo").</summary>
    public ISet<string> Images { get; init; } = new HashSet<string>();
    /// <summary>Largura/altura da logomarca (0 = desconhecida: ocupa o espaço todo).</summary>
    public double LogoAspect { get; init; }
    /// <summary>Prévia: mostra "(logomarca do escritório)" no espaço vazio. Na prancha do Revit o espaço fica em branco.</summary>
    public bool Placeholders { get; init; }
    /// <summary>Áreas (papel, mm) onde a grade não passa: caixas dos textos do desenho (chamadas de coordenada, rótulos, nomes).</summary>
    public IReadOnlyList<PaperRect> GridHoles { get; init; } = Array.Empty<PaperRect>();
    /// <summary>
    /// Formas (papel, mm) onde a grade não passa: área dos lotes, faixas das divisas e dos pontos dos vértices, edificações e vias
    /// (<see cref="SheetRenderer.ShapesOfRing"/>, <see cref="SheetRenderer.ShapeOfLine"/>). A grade é só fundo: não cruza o desenho.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<Vec2>> GridShapes { get; init; } = Array.Empty<IReadOnlyList<Vec2>>();
}

/// <summary>Monta os elementos gráficos da prancha (moldura, blocos, grade, tabela, norte, escala, convenções).</summary>
public static class SheetRenderer
{
    public static PaperRect NorthRect(SheetTemplate t)
    {
        var m = t.MapRect();
        double s = t.NorthSizeMm;
        return MapFit.CornerRect(m, t.NorthCorner, s * 0.75, s * 1.15, 2.5);
    }

    /// <summary>Espaço da imagem de localização na folha (mm): o bloco do croqui sem o cabeçalho e com 1,2 mm de margem; null = sem.</summary>
    public static PaperRect? CroquiRect(SheetTemplate t)
    {
        var b = t.LayoutBlocks().FirstOrDefault(x => x.Kind == SheetBlockKind.Croqui);
        if (b is null || b.W <= 2 || b.H <= 2) return null;
        var r = b.Rect;
        if (b.Title.Length > 0) r = new PaperRect(r.X0, r.Y0, r.X1, r.Y1 - t.Styles.CabecalhoMm * 2.15);
        return r.Inset(1.2);
    }

    /// <summary>Faixas em volta do mapa (obstáculos para as anotações não saírem do mapa).</summary>
    public static List<PaperRect> OutsideMap(PaperRect m, double t = 80) => new()
    {
        new PaperRect(m.X0 - t, m.Y0 - t, m.X1 + t, m.Y0 + 0.5),
        new PaperRect(m.X0 - t, m.Y1 - 0.5, m.X1 + t, m.Y1 + t),
        new PaperRect(m.X0 - t, m.Y0, m.X0 + 0.5, m.Y1),
        new PaperRect(m.X1 - 0.5, m.Y0, m.X1 + t, m.Y1),
    };

    public static List<SheetPrim> Render(SheetRenderInput i)
    {
        var t = i.Template;
        var st = t.Styles;
        var res = new List<SheetPrim>();
        var (pw, ph) = t.PaperSize();
        var map = t.MapRect();
        var north = NorthRect(t);

        if (i.FrameAndBlocks)
        {
            Rect(res, new PaperRect(0, 0, pw, ph), PLineStyle.Fina, paper: true);
            Rect(res, t.Frame(), PLineStyle.Moldura);
        }

        // ---- Grade de coordenadas (atrás do desenho), recortada pela tabela e pelo norte.
        if (t.Grid && i.CrsAt is not null)
        {
            // A grade não corta a tabela, o norte nem os textos do desenho (folga de 1 mm na tabela, para pequenas diferenças
            // entre a posição da vista e a da folha).
            var holes = new List<PaperRect> { north.Inset(-1) };
            if (i.TableRect is PaperRect tr) holes.Add(tr.Inset(-1));
            holes.AddRange(i.GridHoles);
            foreach (var g in MapGrid.Build(map, i.CrsAt, i.Geographic, t.GridSpacingMm, i.WestAsO))
            {
                foreach (var (a0, b0) in Clip(g.P0, g.P1, holes))
                    foreach (var (a, b) in ClipShapes(a0, b0, i.GridShapes)) res.Add(new PLine(a, b, PLineStyle.Grade));
                foreach (var lb in g.Labels)
                {
                    // Valores perto dos cantos se atropelam: ficam de fora.
                    bool nearCorner = lb.Side is MapSide.Inferior or MapSide.Superior
                        ? lb.At.X < map.X0 + 8 || lb.At.X > map.X1 - 8
                        : lb.At.Y < map.Y0 + 10 || lb.At.Y > map.Y1 - 10;
                    if (nearCorner) continue;
                    double gap = 0.8;
                    res.Add(lb.Side switch
                    {
                        MapSide.Inferior => new PText(lb.At - new Vec2(0, gap), lb.Text, st.GradeMm, H: PTextH.Center, V: PTextV.Top),
                        MapSide.Superior => new PText(lb.At + new Vec2(0, gap), lb.Text, st.GradeMm, H: PTextH.Center, V: PTextV.Bottom),
                        // Laterais: texto girado 90° (lido de baixo para cima), como no modelo.
                        MapSide.Esquerda => new PText(lb.At - new Vec2(gap, 0), lb.Text, st.GradeMm, H: PTextH.Center, V: PTextV.Bottom, Rotation: Math.PI / 2),
                        _ => new PText(lb.At + new Vec2(gap, 0), lb.Text, st.GradeMm, H: PTextH.Center, V: PTextV.Top, Rotation: Math.PI / 2),
                    });
                }
            }
        }
        if (i.FrameAndBlocks) Rect(res, map, PLineStyle.Bloco);

        // ---- Norte (fundo branco opaco: no Revit vira máscara e nada do desenho passa por trás).
        res.Add(new PFill(Corners(north), 255, 255, 255));
        NorthArrow(res, north, i.North, st);

        // ---- Tabela dentro do mapa (fundo branco).
        if (i.Table is { } tab && i.TableRect is PaperRect trc) Table(res, tab, trc);

        if (!i.FrameAndBlocks) return res;

        // ---- Blocos do carimbo.
        foreach (var b in t.LayoutBlocks().Where(b => b.W > 2 && b.H > 2))
        {
            var r = b.Rect;
            Rect(res, r, PLineStyle.Bloco);
            var body = r;
            if (b.Title.Length > 0 && b.Kind != SheetBlockKind.Titulo)
            {
                // Cabeçalho: reduz até 1,3 mm para caber; se ainda não couber, quebra em duas linhas.
                double hs = st.CabecalhoMm;
                while (hs > 1.3 && AnnotationPlanner.TextWidth(b.Title, hs, true) > r.Width - 2) hs = Math.Round(hs - 0.1, 2);
                var hl = AnnotationPlanner.TextWidth(b.Title, hs, true) > r.Width - 2 ? Wrap(b.Title, r.Width - 2, hs, true) : new List<string> { b.Title };
                double hh = hs * 1.55 * hl.Count + hs * 0.6;
                res.Add(new PText(new Vec2(r.Center.X, r.Y1 - hh / 2), string.Join("\n", hl), hs, true, PTextH.Center, PTextV.Middle));
                res.Add(new PLine(new Vec2(r.X0, r.Y1 - hh), new Vec2(r.X1, r.Y1 - hh), PLineStyle.Fina));
                body = new PaperRect(r.X0, r.Y0, r.X1, r.Y1 - hh);
            }
            switch (b.Kind)
            {
                case SheetBlockKind.Identificacao: Fields(res, body, i.Content.Identificacao, st); break;
                case SheetBlockKind.Registro: Fields(res, body, i.Content.Registro, st); break;
                case SheetBlockKind.QuadroAreas: Quadro(res, body, i.Content.Quadro, st); break;
                case SheetBlockKind.Assinaturas: Signatures(res, body, i.Content.Assinaturas, st); break;
                case SheetBlockKind.Convencoes: Legend(res, body, i.Content.Legenda, st, i.Palette); break;
                case SheetBlockKind.Orientacao: Orientation(res, body, i, st); break;
                case SheetBlockKind.Croqui:
                {
                    // Espaço da imagem de localização: a imagem escolhida ou em branco (na prévia, um aviso cinza).
                    var ir = body.Inset(1.2);
                    if (i.Images.Contains("croqui")) res.Add(new PImage(ir, "croqui"));
                    else if (i.Placeholders) res.Add(new PText(ir.Center, "(espaço para a imagem de localização)", st.RotuloMm, H: PTextH.Center, V: PTextV.Middle, R: 150, G: 150, B: 150));
                    break;
                }
                case SheetBlockKind.Titulo: Title(res, r, i, st); break;
                case SheetBlockKind.Escritorio:
                {
                    // Espaço da logomarca: sozinha, ocupa o bloco (centralizada, com a proporção da imagem);
                    // com o nome do escritório, fica à esquerda e o nome ao lado.
                    var inner = body.Inset(1.2);
                    bool logo = i.Images.Contains("logo");
                    string name = string.IsNullOrWhiteSpace(t.OfficeName) ? b.Text.Trim() : t.OfficeName.Trim() + (b.Text.Trim().Length > 0 ? "\n" + b.Text.Trim() : "");
                    double x0 = inner.X0;
                    if (logo)
                    {
                        var area = name.Length > 0 ? new PaperRect(inner.X0, inner.Y0, inner.X0 + inner.Width * 0.45, inner.Y1) : inner;
                        var lr = FitAspect(area, i.LogoAspect, center: name.Length == 0);
                        res.Add(new PImage(lr, "logo"));
                        x0 = lr.X1 + 1.5;
                    }
                    if (name.Length > 0) FitText(res, new PaperRect(x0, inner.Y0, inner.X1, inner.Y1), name, st.ValorMm * 1.25, true, logo ? PTextH.Left : PTextH.Center, middle: true);
                    else if (!logo && i.Placeholders)
                        res.Add(new PText(inner.Center, "(logomarca do escritório)", st.RotuloMm, H: PTextH.Center, V: PTextV.Middle, R: 150, G: 150, B: 150));
                    break;
                }
                case SheetBlockKind.Observacoes:
                    if (b.Text.Length > 0) FitText(res, body.Inset(1.2), b.Text, st.ValorMm, false, PTextH.Left);
                    break;
            }
        }
        return res;
    }

    /// <summary>
    /// Formas que tiram a grade de cima de um contorno (lote, edificação): a área do contorno, uma faixa de <paramref name="pad"/> mm em
    /// volta de cada divisa (a grade para antes da linha) e um quadrado em cada vértice (o ponto do vértice).
    /// </summary>
    public static List<IReadOnlyList<Vec2>> ShapesOfRing(IReadOnlyList<Vec2> ring, double pad = 0.6, double vertexPad = 1.5)
    {
        var res = new List<IReadOnlyList<Vec2>>();
        if (ring.Count < 2) return res;
        if (ring.Count >= 3) res.Add(ring);
        for (int k = 0; k < ring.Count; k++)
        {
            var a = ring[k]; var b = ring[(k + 1) % ring.Count];
            if (ring.Count == 2 && k == 1) break;
            if (a.DistanceTo(b) > 1e-6) res.Add(ShapeOfLine(a, b, pad));
        }
        if (vertexPad > 0)
            foreach (var v in RingCorners(ring))
                res.Add(new[] { v + new Vec2(-vertexPad, -vertexPad), v + new Vec2(vertexPad, -vertexPad), v + new Vec2(vertexPad, vertexPad), v + new Vec2(-vertexPad, vertexPad) });
        return res;
    }

    /// <summary>Vértices de um contorno densificado: só os cantos (mudança de direção acima de 8°), não os pontos dos arcos.</summary>
    private static IEnumerable<Vec2> RingCorners(IReadOnlyList<Vec2> ring)
    {
        int n = ring.Count;
        for (int k = 0; k < n; k++)
        {
            var p = ring[(k - 1 + n) % n]; var c = ring[k]; var q = ring[(k + 1) % n];
            var u = c - p; var w = q - c;
            if (u.Length < 1e-9 || w.Length < 1e-9) continue;
            double cos = (u.X * w.X + u.Y * w.Y) / (u.Length * w.Length);
            if (n <= 4 || cos < Math.Cos(8 * Math.PI / 180)) yield return c;
        }
    }

    /// <summary>Faixa de <paramref name="pad"/> mm em volta de uma linha (a grade não passa por ela).</summary>
    public static IReadOnlyList<Vec2> ShapeOfLine(Vec2 a, Vec2 b, double pad = 0.6)
    {
        var d = b - a;
        double len = d.Length;
        var u = len < 1e-9 ? new Vec2(1, 0) : d * (1 / len);
        var nrm = new Vec2(-u.Y, u.X) * pad;
        var a2 = a - u * pad; var b2 = b + u * pad;
        return new[] { a2 + nrm, b2 + nrm, b2 - nrm, a2 - nrm };
    }

    /// <summary>Partes do segmento fora de todas as formas (recorte por polígonos quaisquer, côncavos inclusive).</summary>
    public static List<(Vec2, Vec2)> ClipShapes(Vec2 a, Vec2 b, IReadOnlyList<IReadOnlyList<Vec2>> shapes)
    {
        var d = b - a;
        if (shapes.Count == 0 || d.Length < 1e-9) return new List<(Vec2, Vec2)> { (a, b) };
        var segBox = BBox.Of(new[] { a, b });
        var ts = new List<double> { 0, 1 };
        var relevant = new List<IReadOnlyList<Vec2>>();
        foreach (var sh in shapes)
        {
            if (sh.Count < 3) continue;
            var bb = BBox.Of(sh);
            if (bb.MaxX < segBox.MinX || bb.MinX > segBox.MaxX || bb.MaxY < segBox.MinY || bb.MinY > segBox.MaxY) continue;
            relevant.Add(sh);
            for (int k = 0; k < sh.Count; k++)
            {
                var p = sh[k]; var q = sh[(k + 1) % sh.Count];
                var e = q - p;
                double den = d.X * e.Y - d.Y * e.X;
                if (Math.Abs(den) < 1e-12) continue;
                var ap = p - a;
                double t = (ap.X * e.Y - ap.Y * e.X) / den;
                double s = (ap.X * d.Y - ap.Y * d.X) / den;
                if (t > 0 && t < 1 && s >= 0 && s <= 1) ts.Add(t);
            }
        }
        if (relevant.Count == 0) return new List<(Vec2, Vec2)> { (a, b) };
        ts.Sort();
        var res = new List<(Vec2, Vec2)>();
        double? start = null;
        for (int k = 0; k < ts.Count - 1; k++)
        {
            double t0 = ts[k], t1 = ts[k + 1];
            if (t1 - t0 < 1e-9) continue;
            var mid = a + d * ((t0 + t1) / 2);
            bool covered = relevant.Any(sh => PolygonUtil.PointInPolygon(sh, mid));
            if (!covered) start ??= t0;
            else if (start is double s0) { res.Add((a + d * s0, a + d * t0)); start = null; }
        }
        if (start is double s1) res.Add((a + d * s1, b));
        return res.Where(x => x.Item1.DistanceTo(x.Item2) > 0.3).ToList();
    }

    /// <summary>
    /// Linhas paralelas (ângulo em graus, espaçamento em mm) dentro de um polígono: hachura e preenchimento feitos só com linhas,
    /// que aparecem em qualquer Revit (os símbolos das convenções ficam iguais aos do desenho).
    /// </summary>
    public static List<(Vec2, Vec2)> ScanLines(IReadOnlyList<Vec2> poly, double angleDeg, double spacing)
    {
        var res = new List<(Vec2, Vec2)>();
        if (poly.Count < 3 || spacing <= 0) return res;
        double ang = angleDeg * Math.PI / 180;
        var dir = new Vec2(Math.Cos(ang), Math.Sin(ang));
        var nrm = new Vec2(-dir.Y, dir.X);
        double minN = poly.Min(p => p.X * nrm.X + p.Y * nrm.Y), maxN = poly.Max(p => p.X * nrm.X + p.Y * nrm.Y);
        double minD = poly.Min(p => p.X * dir.X + p.Y * dir.Y) - 1, maxD = poly.Max(p => p.X * dir.X + p.Y * dir.Y) + 1;
        for (double off = minN + spacing / 2; off < maxN; off += spacing)
        {
            var a = dir * minD + nrm * off; var b = dir * maxD + nrm * off;
            // Intersecções da reta com as arestas, em ordem: os trechos alternados ficam dentro.
            var ts = new List<double>();
            var d = b - a;
            for (int k = 0; k < poly.Count; k++)
            {
                var p = poly[k]; var q = poly[(k + 1) % poly.Count];
                var e = q - p;
                double den = d.X * e.Y - d.Y * e.X;
                if (Math.Abs(den) < 1e-12) continue;
                var ap = p - a;
                double t = (ap.X * e.Y - ap.Y * e.X) / den, s = (ap.X * d.Y - ap.Y * d.X) / den;
                if (s >= 0 && s < 1) ts.Add(t);
            }
            ts.Sort();
            for (int k = 0; k + 1 < ts.Count; k += 2)
                if ((ts[k + 1] - ts[k]) * d.Length > 0.05) res.Add((a + d * ts[k], a + d * ts[k + 1]));
        }
        return res;
    }

    /// <summary>Retângulo (papel) em volta de uma caixa de texto já no papel, com folga.</summary>
    public static PaperRect HoleOf(IEnumerable<Vec2> corners, double pad = 0.4)
    {
        var bb = BBox.Of(corners);
        return new PaperRect(bb.MinX - pad, bb.MinY - pad, bb.MaxX + pad, bb.MaxY + pad);
    }

    // ------------------------------------------------------------------ partes

    /// <summary>Maior retângulo com a proporção <paramref name="aspect"/> (largura/altura) dentro de <paramref name="area"/>.</summary>
    public static PaperRect FitAspect(PaperRect area, double aspect, bool center = true)
    {
        if (aspect <= 0 || area.Width <= 0 || area.Height <= 0) return area;
        double w = area.Width, h = w / aspect;
        if (h > area.Height) { h = area.Height; w = h * aspect; }
        double x = center ? area.Center.X - w / 2 : area.X0, y = area.Center.Y - h / 2;
        return new PaperRect(x, y, x + w, y + h);
    }

    private static void Rect(List<SheetPrim> res, PaperRect r, PLineStyle s, bool paper = false)
    {
        var st = paper ? PLineStyle.Papel : s;
        res.Add(new PLine(new Vec2(r.X0, r.Y0), new Vec2(r.X1, r.Y0), st));
        res.Add(new PLine(new Vec2(r.X1, r.Y0), new Vec2(r.X1, r.Y1), st));
        res.Add(new PLine(new Vec2(r.X1, r.Y1), new Vec2(r.X0, r.Y1), st));
        res.Add(new PLine(new Vec2(r.X0, r.Y1), new Vec2(r.X0, r.Y0), st));
    }

    /// <summary>Partes do segmento fora dos retângulos.</summary>
    public static List<(Vec2, Vec2)> Clip(Vec2 a, Vec2 b, IReadOnlyList<PaperRect> holes)
    {
        var spans = new List<(double, double)> { (0, 1) };
        var d = b - a;
        foreach (var h in holes)
        {
            // Liang–Barsky: intervalo [t0, t1] dentro do retângulo.
            double t0 = 0, t1 = 1;
            bool inside = true;
            foreach (var (p, q) in new[] { (-d.X, a.X - h.X0), (d.X, h.X1 - a.X), (-d.Y, a.Y - h.Y0), (d.Y, h.Y1 - a.Y) })
            {
                if (Math.Abs(p) < 1e-12) { if (q < 0) { inside = false; break; } continue; }
                double r = q / p;
                if (p < 0) t0 = Math.Max(t0, r); else t1 = Math.Min(t1, r);
            }
            if (!inside || t0 >= t1) continue;
            var next = new List<(double, double)>();
            foreach (var (s0, s1) in spans)
            {
                if (t1 <= s0 || t0 >= s1) { next.Add((s0, s1)); continue; }
                if (t0 > s0) next.Add((s0, t0));
                if (t1 < s1) next.Add((t1, s1));
            }
            spans = next;
        }
        return spans.Where(s => (s.Item2 - s.Item1) * d.Length > 0.3).Select(s => (a + d * s.Item1, a + d * s.Item2)).ToList();
    }

    /// <summary>Quebra o texto em linhas que cabem na largura.</summary>
    public static List<string> Wrap(string text, double widthMm, double sizeMm, bool bold = false)
    {
        var res = new List<string>();
        foreach (var para in text.Replace("\r", "").Split('\n'))
        {
            var words = para.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var cur = "";
            foreach (var w in words)
            {
                string cand = cur.Length == 0 ? w : cur + " " + w;
                if (AnnotationPlanner.TextWidth(cand, sizeMm, bold) <= widthMm || cur.Length == 0) cur = cand;
                else { res.Add(cur); cur = w; }
            }
            res.Add(cur);
        }
        return res;
    }

    private static double LineH(double sizeMm) => sizeMm * 1.55;

    /// <summary>Texto que cabe no retângulo (quebra linhas e reduz até 1,3 mm).</summary>
    private static void FitText(List<SheetPrim> res, PaperRect r, string text, double size, bool bold, PTextH h, bool middle = false)
    {
        List<string> lines;
        while (true)
        {
            lines = Wrap(text, r.Width, size, bold);
            if (lines.Count * LineH(size) <= r.Height || size <= 1.3) break;
            size = Math.Round(size - 0.1, 2);
        }
        double x = h switch { PTextH.Center => r.Center.X, PTextH.Right => r.X1, _ => r.X0 };
        res.Add(middle
            ? new PText(new Vec2(x, r.Center.Y), string.Join("\n", lines), size, bold, h, PTextV.Middle)
            : new PText(new Vec2(x, r.Y1), string.Join("\n", lines), size, bold, h, PTextV.Top));
    }

    /// <summary>
    /// Campos do carimbo em duas colunas alinhadas: rótulo em negrito à esquerda e valor ao lado (o valor longo quebra dentro da
    /// sua coluna). Reduz a letra até caber; com rótulo muito largo para o bloco, volta a "Rótulo: valor" em texto corrido.
    /// </summary>
    private static void Fields(List<SheetPrim> res, PaperRect body, IReadOnlyList<SheetField> fields, SheetTextStyles st)
    {
        var inner = new PaperRect(body.X0 + 1.2, body.Y0 + 0.8, body.X1 - 1.2, body.Y1 - 0.9);
        if (fields.Count == 0) return;
        double size = st.ValorMm;
        while (true)
        {
            double labelW = fields.Max(f => AnnotationPlanner.TextWidth(f.Label + ":", size, true)) + size * 0.8;
            bool columns = labelW <= inner.Width * 0.42;
            var rows = new List<(string Label, List<string> Value)>();
            int count = 0;
            foreach (var f in fields)
            {
                string v = string.IsNullOrWhiteSpace(f.Value) ? "—" : f.Value;
                var lines = columns ? Wrap(v, inner.Width - labelW, size) : Wrap($"{f.Label}: {v}", inner.Width, size);
                rows.Add((f.Label, lines));
                count += lines.Count;
            }
            if (count * LineH(size) <= inner.Height || size <= 1.3)
            {
                double y = inner.Y1;
                foreach (var (label, lines) in rows)
                {
                    if (columns)
                    {
                        res.Add(new PText(new Vec2(inner.X0, y), label + ":", size, true, PTextH.Left, PTextV.Top));
                        res.Add(new PText(new Vec2(inner.X0 + labelW, y), string.Join("\n", lines), size, false, PTextH.Left, PTextV.Top));
                    }
                    else res.Add(new PText(new Vec2(inner.X0, y), string.Join("\n", lines), size, false, PTextH.Left, PTextV.Top));
                    y -= lines.Count * LineH(size);
                }
                return;
            }
            size = Math.Round(size - 0.1, 2);
        }
    }

    private static void Quadro(List<SheetPrim> res, PaperRect body, IReadOnlyList<SheetField> fields, SheetTextStyles st)
    {
        if (fields.Count == 0) return;
        double h = body.Height / fields.Count;
        for (int k = 0; k < fields.Count; k++)
        {
            var cell = new PaperRect(body.X0, body.Y1 - (k + 1) * h, body.X1, body.Y1 - k * h);
            double size = st.ValorMm;
            while (size > 1.3 && AnnotationPlanner.TextWidth(fields[k].Value, size, true) > cell.Width - 2) size = Math.Round(size - 0.1, 2);
            res.Add(new PText(new Vec2(cell.Center.X, cell.Center.Y + 0.4), fields[k].Label, st.RotuloMm, false, PTextH.Center, PTextV.Bottom));
            res.Add(new PText(new Vec2(cell.Center.X, cell.Center.Y - 0.2), fields[k].Value, size, true, PTextH.Center, PTextV.Top));
            if (k > 0) res.Add(new PLine(new Vec2(cell.X0 + 2, cell.Y1), new Vec2(cell.X1 - 2, cell.Y1), PLineStyle.Tracejada));
        }
    }

    private static void Signatures(List<SheetPrim> res, PaperRect body, IReadOnlyList<string[]> sigs, SheetTextStyles st)
    {
        if (sigs.Count == 0) return;
        double h = body.Height / sigs.Count;
        for (int k = 0; k < sigs.Count; k++)
        {
            var cell = new PaperRect(body.X0, body.Y1 - (k + 1) * h, body.X1, body.Y1 - k * h);
            var lines = sigs[k].Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
            double size = st.RotuloMm;
            double textH = lines.Count * LineH(size);
            double ly = cell.Y0 + Math.Max(textH + 1.2, cell.Height * 0.38);
            res.Add(new PLine(new Vec2(cell.X0 + 3, ly), new Vec2(cell.X1 - 3, ly), PLineStyle.Fina));
            var wrapped = lines.SelectMany(l => Wrap(l, cell.Width - 2, size)).ToList();
            while (size > 1.2 && wrapped.Count * LineH(size) > ly - cell.Y0 - 0.5)
            {
                size = Math.Round(size - 0.1, 2);
                wrapped = lines.SelectMany(l => Wrap(l, cell.Width - 2, size)).ToList();
            }
            res.Add(new PText(new Vec2(cell.Center.X, ly - 0.5), string.Join("\n", wrapped), size, false, PTextH.Center, PTextV.Top));
        }
    }

    private static void Legend(List<SheetPrim> res, PaperRect body, IReadOnlyList<LegendItem> items, SheetTextStyles st, IReadOnlyList<(byte R, byte G, byte B)> palette)
    {
        if (items.Count == 0) return;
        var inner = body.Inset(1.2);
        double rowH = Math.Min(st.RotuloMm * 2.4, inner.Height / items.Count);
        double size = Math.Min(st.RotuloMm, rowH / 1.7);
        double symW = Math.Min(8, inner.Width * 0.28);
        double y = inner.Y1 - rowH / 2;
        foreach (var it in items)
        {
            double sx = inner.X0, cy = y, sh = Math.Min(rowH * 0.6, 2.6);
            var sym = new PaperRect(sx, cy - sh / 2, sx + symW, cy + sh / 2);
            var col = palette.Count == 0 ? ((byte)220, (byte)60, (byte)50) : palette[Math.Abs(it.ColorIndex) % palette.Count];
            // Os símbolos repetem o desenho: hachura a 45° na cor do lote (cruzada no remanescente) com o contorno fino das divisas,
            // a mesma linha das divisas e o ponto cheio dos vértices.
            switch (it.Kind)
            {
                case LegendKind.AreaImovel:
                    Swatch(res, sym, col, cross: false);
                    break;
                case LegendKind.Remanescente:
                    Swatch(res, sym, col, cross: true);
                    break;
                case LegendKind.AreaEdificada:
                    Swatch(res, sym, ((byte)110, (byte)110, (byte)110), cross: true);
                    break;
                case LegendKind.Limite:
                    res.Add(new PLine(new Vec2(sym.X0, cy), new Vec2(sym.X1, cy), PLineStyle.Fina));
                    break;
                case LegendKind.Vertice:
                    res.Add(new PLine(new Vec2(sym.X0, cy), new Vec2(sym.X1, cy), PLineStyle.Fina));
                    res.Add(new PCircle(sym.Center, Math.Min(0.9, sh / 2), true));
                    break;
                case LegendKind.PontoReferencia:
                    res.Add(new PCircle(new Vec2(sym.X0 + 1.2, cy - 0.5), 0.9, true));
                    res.Add(new PLine(new Vec2(sym.X0 + 1.2, cy - 0.5), new Vec2(sym.X0 + 3.4, cy + 0.9), PLineStyle.Fina));
                    res.Add(new PLine(new Vec2(sym.X0 + 3.4, cy + 0.9), new Vec2(sym.X1, cy + 0.9), PLineStyle.Fina));
                    break;
                case LegendKind.MudancaConfrontante:
                    res.Add(new PLine(new Vec2(sym.X0, cy), new Vec2(sym.X1, cy), PLineStyle.Fina));
                    res.Add(new PCircle(new Vec2(sym.Center.X, cy), Math.Min(0.6, sh / 3), true));
                    res.Add(new PLine(new Vec2(sym.Center.X, cy), new Vec2(sym.Center.X, cy + sh * 0.9), PLineStyle.Divisao));
                    break;
                case LegendKind.MeioFio:
                    res.Add(new PLine(new Vec2(sym.X0, cy), new Vec2(sym.X1, cy), PLineStyle.MeioFio));
                    break;
                case LegendKind.Calcada:
                    res.Add(new PLine(new Vec2(sym.X0, cy - sh / 2), new Vec2(sym.X1, cy - sh / 2), PLineStyle.MeioFio));
                    res.Add(new PLine(new Vec2(sym.X0, cy + sh / 2), new Vec2(sym.X1, cy + sh / 2), PLineStyle.Limite));
                    break;
            }
            double tx = sym.X1 + 1.5;
            double s2 = size;
            while (s2 > 1.1 && AnnotationPlanner.TextWidth(it.Text, s2) > inner.X1 - tx) s2 = Math.Round(s2 - 0.1, 2);
            res.Add(new PText(new Vec2(tx, cy), it.Text, s2, false, PTextH.Left, PTextV.Middle));
            y -= rowH;
        }
    }

    /// <summary>Amostra da área: fundo claro + hachura em linhas na cor do lote + contorno fino (como as divisas no desenho).</summary>
    private static void Swatch(List<SheetPrim> res, PaperRect sym, (byte R, byte G, byte B) col, bool cross)
    {
        var pts = Corners(sym);
        res.Add(new PFill(pts, col.R, col.G, col.B, Hatch: true, Cross: cross));
        double sp = 1.1;
        foreach (var (a, b) in ScanLines(pts, 45, sp)) res.Add(new PLine(a, b, PLineStyle.Hachura, col.R, col.G, col.B));
        if (cross) foreach (var (a, b) in ScanLines(pts, -45, sp)) res.Add(new PLine(a, b, PLineStyle.Hachura, col.R, col.G, col.B));
        Rect(res, sym, PLineStyle.Fina);
    }

    private static IReadOnlyList<Vec2> Corners(PaperRect r) => new[] { new Vec2(r.X0, r.Y0), new Vec2(r.X1, r.Y0), new Vec2(r.X1, r.Y1), new Vec2(r.X0, r.Y1) };

    private static void Orientation(List<SheetPrim> res, PaperRect body, SheetRenderInput i, SheetTextStyles st)
    {
        var inner = body.Inset(1.2);
        double size = Math.Min(st.RotuloMm, 1.6);
        var lines = i.Content.Orientacao.SelectMany(l => Wrap(l, inner.Width, size)).ToList();
        double barH = 1.6, scaleH = st.ValorMm * 1.9;
        double avail = inner.Height - scaleH - barH - 3.5;
        while (size > 1.1 && lines.Count * LineH(size) > avail)
        {
            size = Math.Round(size - 0.1, 2);
            lines = i.Content.Orientacao.SelectMany(l => Wrap(l, inner.Width, size)).ToList();
        }
        if (lines.Count > 0) res.Add(new PText(new Vec2(inner.Center.X, inner.Y1), string.Join("\n", lines), size, false, PTextH.Center, PTextV.Top));
        double yScale = inner.Y0 + barH + 3.6;
        res.Add(new PText(new Vec2(inner.Center.X, yScale), $"ESCALA: 1:{i.Scale}", st.ValorMm, true, PTextH.Center, PTextV.Bottom));
        var bar = ScaleBar.Build(i.Scale, inner.Width - 6);
        double bx = inner.Center.X - bar.LengthMm / 2, by = inner.Y0 + 2.2;
        for (int k = 0; k < bar.Segments; k++)
        {
            double x0 = bx + bar.LengthMm * k / bar.Segments, x1 = bx + bar.LengthMm * (k + 1) / bar.Segments;
            var r = new PaperRect(x0, by, x1, by + barH * 0.6);
            if (k % 2 == 0) res.Add(new PFill(Corners(r), 0, 0, 0));
            Rect(res, r, PLineStyle.Fina);
        }
        // Valores só no início, no meio e no fim (legíveis mesmo em barras curtas).
        for (int k = 0; k < bar.Ticks.Count; k++)
        {
            if (k != 0 && k != bar.Ticks.Count - 1 && k != bar.Ticks.Count / 2) continue;
            var (mm, text) = bar.Ticks[k];
            res.Add(new PText(new Vec2(bx + mm, by - 0.3), text, Math.Min(1.4, size), false, PTextH.Center, PTextV.Top));
        }
    }

    private static void Title(List<SheetPrim> res, PaperRect r, SheetRenderInput i, SheetTextStyles st)
    {
        double fw = Math.Min(16, r.Width * 0.24);
        var main = new PaperRect(r.X0, r.Y0, r.X1 - fw, r.Y1);
        var folha = new PaperRect(r.X1 - fw, r.Y0, r.X1, r.Y1);
        res.Add(new PLine(new Vec2(folha.X0, folha.Y0), new Vec2(folha.X0, folha.Y1), PLineStyle.Fina));
        // Coluna da folha: "FOLHA" no alto, o número no meio e a data embaixo (a data saiu da área do título: lá ficam só
        // o título e o procedimento, com espaço).
        var fi = folha.Inset(0.8);
        res.Add(new PText(new Vec2(fi.Center.X, fi.Y1), "FOLHA", st.RotuloMm, false, PTextH.Center, PTextV.Top));
        double dateMm = Math.Min(TitleFootMm, Math.Max(1.0, Math.Round((fi.Width - 0.4) / Math.Max(1e-9, AnnotationPlanner.TextWidth("00/00/0000", 1, false)), 1)));
        res.Add(new PText(new Vec2(fi.Center.X, fi.Y0), $"{i.Date:dd/MM/yyyy}", dateMm, false, PTextH.Center, PTextV.Bottom, R: 90, G: 90, B: 90));
        double numTop = fi.Y1 - st.RotuloMm * TitleLineK, numBottom = fi.Y0 + dateMm * TitleLineK;
        res.Add(new PText(new Vec2(fi.Center.X, (numTop + numBottom) / 2), i.Folha, st.TituloMm, true, PTextH.Center, PTextV.Middle));
        // Título em até três linhas (quebra nas partes "SITUAÇÃO PROPOSTA – LOTE 01 – QUADRA 05") e o procedimento embaixo, menor.
        // As alturas usam uma linha mais alta que a estimada (o Revit desenha o texto um pouco mais alto que o cálculo): título e
        // subtítulo nunca se encostam na prancha de verdade.
        var inner = main.Inset(1.0);
        var tb = TitleLayout(i.Content.Titulo, i.Content.Subtitulo, inner.Width, inner.Height, st);
        double top = Math.Min(inner.Y1, inner.Y0 + (inner.Height + tb.BlockH) / 2);
        res.Add(new PText(new Vec2(inner.Center.X, top), string.Join("\n", tb.Title), tb.TitleMm, true, PTextH.Center, PTextV.Top));
        if (tb.Sub.Count > 0)
            res.Add(new PText(new Vec2(inner.Center.X, top - tb.Title.Count * tb.TitleMm * tb.K - TitleGapMm), string.Join("\n", tb.Sub), tb.SubMm, false, PTextH.Center, PTextV.Top));
    }

    /// <summary>Altura de linha (× tamanho) usada no carimbo do título: maior que a estimativa, com folga para o Revit.</summary>
    public const double TitleLineK = 1.75;
    private const double TitleGapMm = 0.6;
    private const double TitleFootMm = 1.4;

    /// <summary>Disposição do título: linhas e tamanhos (o título com no máximo 3 linhas; 80% do tamanho quando quebra).</summary>
    /// <param name="K">Altura de linha usada (× tamanho): <see cref="TitleLineK"/>, ou a estimativa simples se o texto for longo demais.</param>
    public sealed record TitleBlockLayout(List<string> Title, double TitleMm, List<string> Sub, double SubMm, double K = TitleLineK)
    {
        public double BlockH => Title.Count * TitleMm * K + (Sub.Count > 0 ? TitleGapMm + Sub.Count * SubMm * K : 0);
    }

    public static TitleBlockLayout TitleLayout(string title, string sub, double width, double height, SheetTextStyles st)
    {
        double subMax = st.SubtituloMm > 0 ? st.SubtituloMm : st.RotuloMm;
        TitleBlockLayout? last = null;
        // 1ª tentativa: o subtítulo reduz só um pouco (até 80%) e o título reduz o que precisar; 2ª: o subtítulo pode ir a 1,2 mm;
        // texto longo demais: a altura de linha simples (sem a folga).
        // Antes de quebrar, uma linha só com a letra até 60% do tamanho.
        foreach (var (subFloor, k, oneLine) in new[] { (Math.Max(1.2, subMax * 0.8), TitleLineK, true), (Math.Max(1.2, subMax * 0.8), TitleLineK, false), (1.2, TitleLineK, false), (1.2, 1.55, false) })
            for (double size = st.TituloMm; size >= (oneLine ? st.TituloMm * 0.6 : 1.5) - 1e-9; size = Math.Round(size - 0.1, 2))
            {
                var tl = TitleLines(title, width, size);
                if (oneLine && tl.Count > 1) continue;
                // Quebrou: o título fica menor (no máximo 80%), para não "gritar" no carimbo.
                if (tl.Count > 1 && size > st.TituloMm * 0.8 + 1e-9) continue;
                for (double ss = Math.Min(subMax, Math.Round(size * 0.9, 1)); ss >= subFloor - 1e-9; ss = Math.Round(ss - 0.1, 2))
                {
                    var sl = sub.Length > 0 ? Wrap(sub, width, ss) : new List<string>();
                    last = new TitleBlockLayout(tl, size, sl, ss, k);
                    if (tl.Count <= 3 && last.BlockH <= height) return last;
                }
            }
        return last ?? new TitleBlockLayout(new List<string> { title }, 1.5, new List<string>(), 1.2);
    }

    /// <summary>
    /// Linhas do título: junta as partes separadas por " – " enquanto couberem na largura; parte maior que a largura é quebrada
    /// nas palavras. Nenhuma linha começa ou termina com o travessão.
    /// </summary>
    public static List<string> TitleLines(string title, double width, double size)
    {
        var res = new List<string>();
        string cur = "";
        foreach (var part in title.Split(" – ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string cand = cur.Length == 0 ? part : cur + " – " + part;
            if (AnnotationPlanner.TextWidth(cand, size, true) <= width) { cur = cand; continue; }
            if (cur.Length > 0) res.Add(cur);
            if (AnnotationPlanner.TextWidth(part, size, true) <= width) cur = part;
            else
            {
                var w = Wrap(part, width, size, true);
                res.AddRange(w.Take(w.Count - 1));
                cur = w[^1];
            }
        }
        if (cur.Length > 0) res.Add(cur);
        return res;
    }

    private static void NorthArrow(List<SheetPrim> res, PaperRect box, Vec2 dir, SheetTextStyles st)
    {
        dir = dir.LengthSquared < 1e-9 ? new Vec2(0, 1) : dir.Normalized();
        var side = dir.PerpRight;
        double len = Math.Min(box.Height * 0.62, box.Width * 1.25);
        var c = new Vec2(box.Center.X, box.Y0 + box.Height * 0.42);
        var tip = c + dir * (len / 2);
        var tail = c - dir * (len / 2);
        var notch = c - dir * (len * 0.22);
        var bl = tail - side * (len * 0.32);
        var br = tail + side * (len * 0.32);
        // Metade escura e metade clara (como no modelo).
        res.Add(new PFill(new[] { tip, br, notch }, 0, 0, 0));
        res.Add(new PLine(tip, bl, PLineStyle.Limite));
        res.Add(new PLine(bl, notch, PLineStyle.Limite));
        res.Add(new PLine(notch, br, PLineStyle.Limite));
        res.Add(new PLine(br, tip, PLineStyle.Limite));
        res.Add(new PText(tip + dir * 0.8, "N", Math.Max(2.2, st.ValorMm * 1.4), true, PTextH.Center, PTextV.Bottom));
    }

    /// <summary>
    /// Quadro (coordenadas ou áreas): título em negrito e o sistema numa linha menor; cabeçalho com fundo cinza-claro; linhas finas só
    /// na horizontal (sem a grade de colunas, mais limpo); primeira coluna à esquerda e as demais centralizadas.
    /// </summary>
    private static void Table(List<SheetPrim> res, SheetTable t, PaperRect r)
    {
        res.Add(new PFill(Corners(r), 255, 255, 255));
        Rect(res, r, PLineStyle.Bloco);
        double y = r.Y1 - 0.6;
        for (int k = 0; k < t.TitleLines.Count; k++)
        {
            double sz = k == 0 ? t.TitleMm : t.NoteMm;
            res.Add(new PText(new Vec2(r.Center.X, y - t.TitleLineH / 2), t.TitleLines[k], sz, k == 0, PTextH.Center, PTextV.Middle,
                R: (byte)(k == 0 ? 0 : 70), G: (byte)(k == 0 ? 0 : 70), B: (byte)(k == 0 ? 0 : 70)));
            y -= t.TitleLineH;
        }
        y -= 0.6;
        double x0 = r.X0 + (r.Width - t.Width) / 2;
        var xs = new List<double> { x0 };
        foreach (var w in t.ColWidths) xs.Add(xs[^1] + w);
        int rows = t.Rows.Count + 1;
        double top = y, bottom = y - rows * t.RowH;
        // Cabeçalho com fundo cinza-claro.
        res.Add(new PFill(Corners(new PaperRect(xs[0], top - t.RowH, xs[^1], top)), 225, 225, 225));
        res.Add(new PLine(new Vec2(xs[0], top), new Vec2(xs[^1], top), PLineStyle.Fina));
        for (int k = 1; k <= rows; k++) res.Add(new PLine(new Vec2(xs[0], top - k * t.RowH), new Vec2(xs[^1], top - k * t.RowH), PLineStyle.Fina));
        res.Add(new PLine(new Vec2(xs[0], top), new Vec2(xs[0], bottom), PLineStyle.Fina));
        res.Add(new PLine(new Vec2(xs[^1], top), new Vec2(xs[^1], bottom), PLineStyle.Fina));
        void Row(int k, string[] cells, bool bold)
        {
            double cy = top - k * t.RowH - t.RowH / 2;
            for (int c = 0; c < cells.Length && c < t.ColWidths.Length; c++)
                if (!string.IsNullOrEmpty(cells[c]))
                {
                    bool left = c == 0 && k > 0;
                    res.Add(new PText(new Vec2(left ? xs[c] + 1.2 : (xs[c] + xs[c + 1]) / 2, cy), cells[c], t.TextMm, bold,
                        left ? PTextH.Left : PTextH.Center, PTextV.Middle));
                }
        }
        Row(0, t.Header, true);
        for (int k = 0; k < t.Rows.Count; k++) Row(k + 1, t.Rows[k], t.BoldRows.Contains(k));
    }
}
