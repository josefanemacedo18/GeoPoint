using GeoPoint.Core.Geodesy;
using GeoPoint.Core.Geometry;
using GeoPoint.Core.Memorial;
using GeoPoint.Core.Model;

namespace GeoPoint.Core.Calc;

public enum AnnoTextKind { Distance, Azimuth, Vertex, LotLabel, Confrontante, Measure, RefName, RefCoord }

/// <summary>Caixa orientada (retângulo girado) usada para evitar sobreposição de textos.</summary>
public readonly record struct Obb(Vec2 C, Vec2 U, double Hw, double Hh)
{
    public Vec2 V => U.PerpLeft;

    public static Obb Of(Vec2 center, double angle, double hw, double hh) => new(center, Vec2.FromAngle(angle), hw, hh);

    private double Radius(Vec2 n) => Hw * Math.Abs(U.Dot(n)) + Hh * Math.Abs(V.Dot(n));

    public bool Intersects(Obb o, double margin = 0)
    {
        var d = o.C - C;
        foreach (var n in new[] { U, V, o.U, o.V })
            if (Math.Abs(d.Dot(n)) > Radius(n) + o.Radius(n) + margin) return false;
        return true;
    }

    /// <summary>Profundidade aproximada da sobreposição (0 se não sobrepõe).</summary>
    public double Penetration(Obb o)
    {
        var d = o.C - C;
        double min = double.MaxValue;
        foreach (var n in new[] { U, V, o.U, o.V })
        {
            double p = Radius(n) + o.Radius(n) - Math.Abs(d.Dot(n));
            if (p <= 0) return 0;
            min = Math.Min(min, p);
        }
        return min;
    }

    public bool Contains(Vec2 p)
    {
        var d = p - C;
        return Math.Abs(d.Dot(U)) <= Hw && Math.Abs(d.Dot(V)) <= Hh;
    }

    /// <summary>O segmento atravessa (ou toca) a caixa?</summary>
    public bool Intersects(Vec2 a, Vec2 b)
    {
        double ax = (a - C).Dot(U), ay = (a - C).Dot(V), bx = (b - C).Dot(U), by = (b - C).Dot(V);
        double t0 = 0, t1 = 1, dx = bx - ax, dy = by - ay;
        bool Clip(double p, double q)
        {
            if (Math.Abs(p) < 1e-15) return q >= 0;
            double r = q / p;
            if (p < 0) { if (r > t1) return false; if (r > t0) t0 = r; }
            else { if (r < t0) return false; if (r < t1) t1 = r; }
            return true;
        }
        return Clip(-dx, ax + Hw) && Clip(dx, Hw - ax) && Clip(-dy, ay + Hh) && Clip(dy, Hh - ay) && t0 <= t1;
    }
}

public sealed class AnnoText
{
    public string Owner { get; init; } = "";
    public string Key { get; init; } = "";
    public AnnoTextKind Kind { get; init; }
    /// <summary>Centro da caixa do texto.</summary>
    public Vec2 At { get; init; }
    public string Text { get; init; } = "";
    /// <summary>Rotação (rad) já no sentido de leitura (entre -90° e +90°).</summary>
    public double Rotation { get; init; }
    public double HalfW { get; init; }
    public double HalfH { get; init; }
    public int Lines { get; init; } = 1;
    /// <summary>Primeira linha em negrito (rótulo do lote).</summary>
    public bool BoldFirstLine { get; init; }
    /// <summary>Quantas linhas do início ficam em negrito (nome do lote quebrado em duas linhas).</summary>
    public int BoldLines { get; init; } = 1;
    /// <summary>Fator do tamanho do texto (rótulo reduzido para caber no lote).</summary>
    public double SizeFactor { get; init; } = 1;
    public Obb Box => Obb.Of(At, Rotation, HalfW, HalfH);
    /// <summary>Ponto de inserção do Revit para texto centralizado: meio da borda superior da caixa.</summary>
    public Vec2 TopCenter => At + Vec2.FromAngle(Rotation).PerpLeft * HalfH;
}

public sealed class AnnoDot
{
    public string Owner { get; init; } = "";
    public string Key { get; init; } = "";
    public Vec2 At { get; init; }
    public double Radius { get; init; }
}

public enum AnnoLineKind { ConfrontanteTick, ConfrontanteDimension, Leader, RefLeader }

public sealed class AnnoLine
{
    public string Owner { get; init; } = "";
    public string Key { get; init; } = "";
    public AnnoLineKind Kind { get; init; }
    public Vec2 A { get; init; }
    public Vec2 B { get; init; }
}

public sealed class AnnotationPlan
{
    public List<AnnoText> Texts { get; } = new();
    public List<AnnoDot> Dots { get; } = new();
    public List<AnnoLine> Lines { get; } = new();
    /// <summary>Textos que não couberam sem sobreposição (posição de menor conflito).</summary>
    public int Conflicts { get; set; }
    /// <summary>Divisas cuja cota (distância e azimute) não achou espaço vazio: ficaram na posição de menor conflito (pendência).</summary>
    public List<string> Crowded { get; } = new();
    /// <summary>Divisas cuja cota saiu com linha de chamada (não cabia junto da linha).</summary>
    public int Leadered { get; set; }
    public IEnumerable<string> KeysOf(string owner) =>
        Texts.Where(t => t.Owner == owner).Select(t => t.Key)
            .Concat(Dots.Where(d => d.Owner == owner).Select(d => d.Key))
            .Concat(Lines.Where(l => l.Owner == owner).Select(l => l.Key))
            .Where(k => k.Length > 0).Distinct();
}

public sealed class AnnotationPlanOptions
{
    public bool Edges { get; set; } = true;
    public bool EdgeAngle { get; set; } = true;
    public bool Vertices { get; set; } = true;
    public bool Area { get; set; } = true;
    public bool Dots { get; set; } = true;
    /// <summary>Textos das divisas do lado de fora do lote.</summary>
    public bool Outside { get; set; } = true;
    /// <summary>Nome do confrontante e marcação da extensão de cada confrontante.</summary>
    public bool Confrontantes { get; set; } = true;
    /// <summary>Altura do texto no modelo (m) = altura no papel × escala.</summary>
    public double TextM { get; set; } = 1.0;
    /// <summary>Afastamento entre linha e texto no modelo (m).</summary>
    public double OffsetM { get; set; } = 0.75;
    /// <summary>Raio do ponto do vértice no modelo (m).</summary>
    public double DotRadiusM { get; set; } = 0.3;
    /// <summary>Margem interna da caixa do texto no modelo (m) (deslocamento de borda do tipo de texto).</summary>
    public double PadM { get; set; } = 0.1;
    /// <summary>Altura de uma linha de texto em relação à altura do texto.</summary>
    public double LineFactor { get; set; } = 1.5;
    /// <summary>Proprietário mostrado no rótulo do lote (null = não mostrar).</summary>
    public Func<LotRecord, string>? OwnerOf { get; set; }
    /// <summary>Áreas já ocupadas (ex.: marcador do ponto de referência) que os textos devem evitar.</summary>
    public List<Obb> Obstacles { get; set; } = new();
    /// <summary>Ângulo (rad) da horizontal da vista no desenho: textos "retos" e legíveis em relação à tela.</summary>
    public double ViewAngle { get; set; }
    /// <summary>Texto completo do rótulo do lote (1ª linha em negrito). Null = nome e área.</summary>
    public Func<LotReport, string>? LabelOf { get; set; }
    /// <summary>Numeração própria de cada lote: o nome do vértice fica dentro de cada lote (vértices comuns têm um nome em cada lote).</summary>
    public bool PerLotVertexNames { get; set; }
    /// <summary>Não escreve o nome da via nas divisas de frente (a rua já está desenhada com o nome).</summary>
    public bool SkipViaNames { get; set; }
    /// <summary>Chamada da coordenada do ponto de referência de cada lote (null = sem chamada).</summary>
    public Func<LotReport, RefCallout?>? RefCallout { get; set; }
    /// <summary>
    /// Cotas completas: toda divisa sai com distância E azimute, por menor que seja. O que não cabe junto da linha vai para um espaço
    /// vazio com linha de chamada. false = compacto (divisa curta só com a distância; o azimute fica no quadro e no memorial).
    /// </summary>
    public bool CompleteEdges { get; set; } = true;
}

/// <summary>
/// Posiciona as anotações de um conjunto de lotes numa vista sem sobreposição: distância e azimute do lado de fora de cada
/// divisa (alinhados à divisa e legíveis), nomes dos vértices fora dos lotes, ponto nos vértices, nome e área no interior e a
/// extensão de cada confrontante. Divisas e vértices compartilhados são anotados uma vez só.
/// </summary>
/// <summary>Ponto de referência de um lote: ponto preenchido, linha de chamada, nome e coordenadas.</summary>
public sealed record RefCallout(Vec2 Point, string Name, IReadOnlyList<string> Lines);

public static class AnnotationPlanner
{
    public const double KeyTol = 0.001;

    public static string VertexKey(Vec2 p) => $"v:{Math.Round(p.X / KeyTol)}:{Math.Round(p.Y / KeyTol)}";

    public static string EdgeKey(Curve2 c)
    {
        string a = VertexKey(c.Start), b = VertexKey(c.End), m = VertexKey(c.Mid);
        return string.CompareOrdinal(a, b) <= 0 ? $"e:{a}|{b}|{m}" : $"e:{b}|{a}|{m}";
    }

    /// <summary>Ângulo de leitura em relação à vista (texto nunca de cabeça para baixo na tela).</summary>
    private static double RV(AnnotationPlanOptions o, double a) => o.ViewAngle + Readable(a - o.ViewAngle);

    /// <summary>Ângulo de leitura (texto nunca de cabeça para baixo): resultado em (-90°, +90°].</summary>
    public static double Readable(double a)
    {
        a = AngleUtil.NormPi(a);
        if (a > Math.PI / 2 + 1e-9) a -= Math.PI;
        else if (a <= -Math.PI / 2 + 1e-9) a += Math.PI;
        return a;
    }

    /// <summary>Larguras do Arial (unidades de 1/1000 do corpo) – letras acentuadas usam a letra base.</summary>
    private static readonly Dictionary<char, int> ArialW = BuildArial();

    private static Dictionary<char, int> BuildArial()
    {
        var d = new Dictionary<char, int>();
        void Set(string chars, int w) { foreach (var c in chars) d[c] = w; }
        Set(" !,./:;I[]\\fijlt'|", 278);
        Set("ijl", 222);
        Set("\"", 355);
        Set("#$0123456789?L_abdeghnopqu~–", 556);
        Set("%", 889); Set("&ABEKPSVXY", 667); Set("()-`r", 333); Set("*", 389); Set("+<=>", 584); Set("@", 1015);
        Set("CDHNRUw", 722); Set("FTZ", 611); Set("GOQ", 778); Set("J", 500); Set("M", 833); Set("W", 944);
        Set("ckvxyz", 500); Set("m", 833); Set("s", 500); Set("t", 278); Set("f", 278);
        Set("°", 400); Set("²³", 333); Set("—…", 1000); Set("•", 350); Set("ºª", 365);
        return d;
    }

    private static char Base(char c) => c switch
    {
        'á' or 'à' or 'â' or 'ã' or 'ä' => 'a', 'é' or 'ê' or 'è' => 'e', 'í' or 'ì' or 'î' => 'i', 'ó' or 'ô' or 'õ' or 'ò' or 'ö' => 'o', 'ú' or 'ù' or 'û' or 'ü' => 'u', 'ç' => 'c',
        'Á' or 'À' or 'Â' or 'Ã' or 'Ä' => 'A', 'É' or 'Ê' or 'È' => 'E', 'Í' or 'Ì' or 'Î' => 'I', 'Ó' or 'Ô' or 'Õ' or 'Ò' or 'Ö' => 'O', 'Ú' or 'Ù' or 'Û' or 'Ü' => 'U', 'Ç' => 'C',
        _ => c,
    };

    /// <summary>Altura das maiúsculas do Arial em relação ao corpo (o tamanho do texto no Revit é a altura das maiúsculas).</summary>
    public const double ArialCapHeight = 0.716;

    /// <summary>Largura estimada (m) de um texto Arial com altura <paramref name="h"/> (altura das maiúsculas, como no Revit).</summary>
    public static double TextWidth(string s, double h, bool bold = false)
    {
        double w = 0;
        foreach (char c0 in s)
        {
            char c = Base(c0);
            w += ArialW.TryGetValue(c, out int v) ? v : char.IsUpper(c) ? 700 : 556;
        }
        // Negrito do Arial é ~6% mais largo; folga de 3% para variações de renderização.
        return w / 1000.0 / ArialCapHeight * h * (bold ? 1.06 : 1.0) * 1.03;
    }

    private sealed class Ctx
    {
        public readonly List<Obb> Placed = new();
        public readonly List<(Vec2 A, Vec2 B)> Segs = new();
        public readonly List<Region> Regions = new();
        /// <summary>Linhas de chamada já colocadas (outra chamada não cruza; textos não ficam em cima).</summary>
        public readonly List<(Vec2 A, Vec2 B)> Leaders = new();
        public double Margin;

        public void AddLeader(Vec2 a, Vec2 b) { Leaders.Add((a, b)); Segs.Add((a, b)); }

        public bool Free(Obb b, int ignoreSeg = -1)
        {
            foreach (var p in Placed) if (p.Intersects(b, Margin)) return false;
            for (int i = 0; i < Segs.Count; i++)
            {
                if (i == ignoreSeg) continue;
                var (a, c) = Segs[i];
                if (b.Intersects(a, c)) return false;
            }
            return true;
        }

        public double Cost(Obb b)
        {
            double c = 0;
            foreach (var p in Placed) { double pen = p.Penetration(b); if (pen > 0) c += 10 + pen * 100; }
            foreach (var (a, d) in Segs) if (b.Intersects(a, d)) c += 6;
            return c;
        }

        public bool InsideAny(Vec2 p) => Regions.Any(r => r.Bounds.Contains(p) && r.Contains(p));

        /// <summary>A caixa inteira fica fora dos lotes anotados (fora da área hachurada): cantos, meio e pontos das bordas.</summary>
        public bool OutsideAll(Obb b)
        {
            for (int i = -2; i <= 2; i++)
                for (int j = -2; j <= 2; j++)
                    if ((Math.Abs(i) == 2 || Math.Abs(j) == 2 || (i == 0 && j == 0)) && InsideAny(b.C + b.U * (b.Hw * i / 2) + b.V * (b.Hh * j / 2)))
                        return false;
            return true;
        }
    }

    /// <param name="existingKeys">Chaves já anotadas na vista por outros lotes (não serão repetidas).</param>
    public static AnnotationPlan Plan(IReadOnlyList<LotReport> reports, ValueFormatter fmt, AnnotationPlanOptions o, ISet<string>? existingKeys = null)
    {
        var plan = new AnnotationPlan();
        var used = new HashSet<string>(existingKeys ?? new HashSet<string>());
        var cx = new Ctx { Margin = o.TextM * 0.12 };
        cx.Placed.AddRange(o.Obstacles);
        foreach (var r in reports)
        {
            cx.Regions.Add(r.Region);
            foreach (var ring in r.Region.AllRings())
                foreach (var e in ring.Edges)
                {
                    var pts = e.Densify(Math.Max(o.TextM * 0.05, 0.005));
                    for (int i = 0; i + 1 < pts.Count; i++) cx.Segs.Add((pts[i], pts[i + 1]));
                }
        }
        var edgeCount = new Dictionary<string, int>();
        foreach (var c in reports.SelectMany(r => r.Segments.Select(s => s.Curve)))
        {
            var k = EdgeKey(c);
            edgeCount[k] = edgeCount.TryGetValue(k, out int n) ? n + 1 : 1;
        }
        double hh = o.TextM * o.LineFactor / 2 + o.PadM;   // meia altura de uma linha
        double gap = o.TextM * 0.25;

        // 1) Pontos dos vértices (também são obstáculos para os textos).
        foreach (var rep in reports)
            foreach (var v in rep.Vertices)
            {
                string vk = VertexKey(v.Internal);
                if (o.Dots && used.Add("d" + vk))
                    plan.Dots.Add(new AnnoDot { Owner = rep.Lot.Id, Key = "d" + vk, At = v.Internal, Radius = o.DotRadiusM });
                cx.Placed.Add(Obb.Of(v.Internal, o.ViewAngle, o.DotRadiusM * 1.3, o.DotRadiusM * 1.3));
            }

        // 2) Nome e área no interior (ponto com mais folga). Todos os rótulos com o mesmo tamanho: o do lote que pede o menor.
        double labelMaxF = 1.0;
        if (o.Area)
            foreach (var rep in reports)
            {
                string lbl = o.LabelOf is not null ? o.LabelOf(rep).Trim() : rep.Lot.DisplayName;
                if (FitLabel(lbl, rep, cx, o, 1.0) is { } pre) labelMaxF = Math.Min(labelMaxF, pre.F);
            }
        if (o.Area)
            foreach (var rep in reports)
            {
                string label;
                if (o.LabelOf is not null) label = o.LabelOf(rep).Trim();
                else
                {
                    label = $"{(rep.Lot.IsRemanescente ? rep.Lot.DisplayName.ToUpperInvariant() : rep.Lot.DisplayName)}\n{fmt.Area(rep.AreaLocal)}";
                    string owner = o.OwnerOf?.Invoke(rep.Lot)?.Trim() ?? "";
                    if (owner.Length > 0) label += "\nProp.: " + (owner.Length > 42 ? owner[..41] + "…" : owner);
                }
                // O rótulo nunca passa dos limites do lote: quebra as linhas pela largura do lote e reduz o texto (até 60%);
                // se ainda não couber, fica só nome e área.
                var chosen = FitLabel(label, rep, cx, o, labelMaxF);
                if (chosen is null) continue;
                var (ct, cf, cb, cat, chw, clh) = chosen.Value;
                var box = Obb.Of(cat, o.ViewAngle, chw, clh);
                cx.Placed.Add(box);
                plan.Texts.Add(new AnnoText
                {
                    Owner = rep.Lot.Id, Key = "a:" + rep.Lot.Id, Kind = AnnoTextKind.LotLabel, At = cat, Text = ct, Rotation = o.ViewAngle,
                    HalfW = chw, HalfH = clh, Lines = ct.Split('\n').Length, BoldFirstLine = true, BoldLines = cb, SizeFactor = cf,
                });
            }

        // 3) Divisas: distância (junto da linha) e azimute (logo depois), do lado de fora.
        var blockSide = new Dictionary<string, double>(); // chave da divisa → +1 fora, -1 dentro
        // Cotas que precisam de chamada: ficam para o fim (depois dos nomes dos vértices), no espaço vazio que sobrou.
        var later = new List<(LotReport Rep, SegmentReport S, string Key)>();
        if (o.Edges)
        {
            foreach (var rep in reports)
                foreach (var s in rep.Segments)
                {
                    string key = EdgeKey(s.Curve);
                    if (!used.Add(key)) continue;
                    // Trecho de milímetros (vértice fora do snap): não ganha cota – só polui o desenho; a conferência avisa.
                    if (s.LengthHorizontal < LotLabels.TinySegmentM) continue;
                    if (!PlaceEdge(plan, cx, rep, s, key, fmt, o, hh, gap, blockSide)) later.Add((rep, s, key));
                }
        }

        // 4) Confrontantes (nome e extensão).
        if (o.Confrontantes)
            PlanConfrontantes(plan, cx, reports, o, used, edgeCount, hh, gap);

        // 4b) Coordenada do ponto de referência de cada lote (o nome do vértice vai na chamada).
        if (o.RefCallout is not null)
            foreach (var rep in reports)
            {
                RefCallout? rc;
                try { rc = o.RefCallout(rep); } catch { rc = null; }
                if (rc is null || !used.Add("ref:" + rep.Lot.Id)) continue;
                PlaceRefCallout(plan, cx, rep, rc, o, hh, gap);
                used.Add("n" + (o.PerLotVertexNames ? rep.Lot.Id + ":" : "") + VertexKey(rc.Point));
            }

        // 5) Nomes dos vértices: fora dos lotes, sem cruzar linhas nem outros textos.
        if (o.Vertices)
            foreach (var rep in reports)
            {
                int n = rep.Segments.Count;
                for (int i = 0; i < n; i++)
                {
                    var v = rep.Vertices[i];
                    string vk = "n" + (o.PerLotVertexNames ? rep.Lot.Id + ":" : "") + VertexKey(v.Internal);
                    if (!used.Add(vk)) continue;
                    var tIn = rep.Segments[(i - 1 + n) % n].Curve.TangentAt(1);
                    var tOut = rep.Segments[i].Curve.TangentAt(0);
                    var bis = tOut - tIn;
                    // Ponto no meio de uma linha reta (mudança de confrontante): o nome vai para dentro do lote,
                    // longe da divisória e das distâncias.
                    bool straight = tIn.Normalized().Dot(tOut.Normalized()) > Math.Cos(Math.PI / 90);
                    if (bis.LengthSquared < 1e-12 || straight) bis = rep.Clockwise ? tOut.PerpLeft : tOut.PerpRight;
                    bis = bis.Normalized();
                    bool inside = rep.Region.Contains(v.Internal + bis * o.TextM);
                    // Numeração por lote: o nome fica dentro do próprio lote; numeração única: fora dos lotes.
                    if (straight ? !inside : o.PerLotVertexNames ? !inside : cx.InsideAny(v.Internal + bis * o.TextM)) bis = -bis;
                    double hw = TextWidth(v.Name, o.TextM) / 2 + o.PadM;
                    var (box, ok) = PlaceVertex(cx, v.Internal, bis, hw, hh, o.DotRadiusM + gap, o.ViewAngle, o.PerLotVertexNames || straight ? rep.Region : null);
                    if (!ok) plan.Conflicts++;
                    cx.Placed.Add(box);
                    plan.Texts.Add(new AnnoText { Owner = rep.Lot.Id, Key = vk, Kind = AnnoTextKind.Vertex, At = box.C, Text = v.Name, Rotation = o.ViewAngle, HalfW = hw, HalfH = hh });
                }
            }

        // 6) Cotas com linha de chamada (divisas curtas): no espaço vazio que sobrou, sem cobrir nenhum texto.
        foreach (var (rep, s, key) in later) PlaceEdgeLeader(plan, cx, rep, s, key, fmt, o, blockSide);
        return plan;
    }

    /// <summary>
    /// Chamada do ponto de referência: ponto maior no vértice, linha inclinada até um "ombro" horizontal,
    /// nome em negrito acima do ombro e as coordenadas abaixo. Procura a direção (de preferência para fora do lote) com menos conflito.
    /// </summary>
    private static void PlaceRefCallout(AnnotationPlan plan, Ctx cx, LotReport rep, RefCallout rc, AnnotationPlanOptions o, double hh, double gap)
    {
        string owner = rep.Lot.Id;
        var p = rc.Point;
        var u = Vec2.FromAngle(o.ViewAngle);     // horizontal da vista
        var v = u.PerpLeft;                       // vertical da vista
        double hName = o.TextM;
        double nameHw = TextWidth(rc.Name, hName, true) / 2 + o.PadM;
        double coordHw = (rc.Lines.Count == 0 ? 0 : rc.Lines.Max(l => TextWidth(l, o.TextM))) / 2 + o.PadM;
        double halfW = Math.Max(nameHw, coordHw);
        double nameHh = hName * o.LineFactor / 2 + o.PadM;
        double coordHh = Math.Max(1, rc.Lines.Count) * o.TextM * o.LineFactor / 2 + o.PadM;
        double dotR = o.DotRadiusM * 1.6;
        // Direção preferida: para fora do lote (bissetriz no vértice).
        Vec2 outward = new(0, 0);
        int idx = rep.Vertices.FindIndex(x => x.Internal.DistanceTo(p) < 1e-6);
        if (idx >= 0)
        {
            int n = rep.Segments.Count;
            var tIn = rep.Segments[(idx - 1 + n) % n].Curve.TangentAt(1);
            var tOut = rep.Segments[idx].Curve.TangentAt(0);
            var bis = tOut - tIn;
            if (bis.LengthSquared > 1e-12)
            {
                bis = bis.Normalized();
                outward = rep.Region.Contains(p + bis * o.TextM) ? -bis : bis;
            }
        }
        double best = double.MaxValue;
        (Obb name, Obb coord, Vec2 elbow, Vec2 far)? pick = null;
        foreach (double dist in new[] { 3.0, 4.5, 6.5, 9.0 })
            for (int k = 0; k < 16; k++)
            {
                double a = o.ViewAngle + k * Math.PI / 8;
                var dir = Vec2.FromAngle(a);
                // Evita a linha quase vertical ou quase horizontal (fica confusa com o ombro).
                double cosv = Math.Abs(dir.Dot(u));
                if (cosv < 0.25 || cosv > 0.97) continue;
                var elbow = p + dir * (dist * o.TextM);
                double natural = dir.Dot(u) >= 0 ? 1 : -1;
                foreach (double sx in new[] { natural, -natural })
                {
                var far = elbow + u * (sx * 2 * halfW);
                var mid = (elbow + far) * 0.5;
                var nameBox = Obb.Of(mid + v * (nameHh + o.TextM * 0.08), o.ViewAngle, halfW, nameHh);
                var coordBox = Obb.Of(mid - v * (coordHh + o.TextM * 0.08), o.ViewAngle, halfW, coordHh);
                var leaderStart = p + dir * (dotR * 1.4);
                var leaderBox = Obb.Of((leaderStart + elbow) * 0.5, a, Math.Max(1e-6, leaderStart.DistanceTo(elbow) / 2), o.TextM * 0.05);
                double cost = cx.Cost(nameBox) + cx.Cost(coordBox) + cx.Cost(leaderBox) * 0.6;
                if (cx.InsideAny(mid)) cost += 3;
                if (outward.LengthSquared > 0) cost += (1 - dir.Dot(outward)) * 0.8;
                cost += dist * 0.15 + (sx == natural ? 0 : 0.5);
                if (cost < best) { best = cost; pick = (nameBox, coordBox, elbow, far); }
                }
            }
            
        if (pick is null) return;
        var (nb, cb, el, fr) = pick.Value;
        if (best >= 6) plan.Conflicts++;
        cx.Placed.Add(nb);
        cx.Placed.Add(cb);
        cx.Placed.Add(Obb.Of(p, o.ViewAngle, dotR * 1.3, dotR * 1.3));
        plan.Dots.Add(new AnnoDot { Owner = owner, Key = "ref:" + owner + ":dot", At = p, Radius = dotR });
        plan.Lines.Add(new AnnoLine { Owner = owner, Key = "ref:" + owner + ":l1", Kind = AnnoLineKind.RefLeader, A = p, B = el });
        plan.Lines.Add(new AnnoLine { Owner = owner, Key = "ref:" + owner + ":l2", Kind = AnnoLineKind.RefLeader, A = el, B = fr });
        cx.AddLeader(p + (el - p).Normalized() * dotR * 1.4, el);
        plan.Texts.Add(new AnnoText { Owner = owner, Key = "ref:" + owner, Kind = AnnoTextKind.RefName, At = nb.C, Text = rc.Name, Rotation = o.ViewAngle, HalfW = nb.Hw, HalfH = nb.Hh, BoldFirstLine = true });
        if (rc.Lines.Count > 0)
            plan.Texts.Add(new AnnoText { Owner = owner, Key = "ref:" + owner + ":c", Kind = AnnoTextKind.RefCoord, At = cb.C, Text = string.Join("\n", rc.Lines), Rotation = o.ViewAngle, HalfW = cb.Hw, HalfH = cb.Hh, Lines = rc.Lines.Count });
    }

    private static IEnumerable<Vec2> Corners(Obb b)
    {
        yield return b.C + b.U * b.Hw + b.V * b.Hh;
        yield return b.C - b.U * b.Hw + b.V * b.Hh;
        yield return b.C - b.U * b.Hw - b.V * b.Hh;
        yield return b.C + b.U * b.Hw - b.V * b.Hh;
    }

    /// <summary>
    /// Encaixa o rótulo do lote dentro do próprio lote. Tenta, nesta ordem: como veio; quebrando as linhas na largura do lote;
    /// com o texto menor (90% … 60%); e por fim só nome e área. Fica com a primeira forma que cabe inteira no lote sem
    /// encostar em outros textos; senão, a primeira que cabe no lote; senão, a mais compacta.
    /// </summary>
    private static (string Text, double F, int Bold, Vec2 At, double Hw, double Lh)? FitLabel(string label, LotReport rep, Ctx cx, AnnotationPlanOptions o, double maxF = 1.0)
    {
        var src = label.Split('\n').ToList();
        var lines = new List<(string Text, bool Bold)>();
        // Nome em negrito; "Lote 04 (Remanescente) – Quadra A" pode virar duas linhas.
        if (src.Count > 0)
        {
            var parts = src[0].Split(" – ");
            foreach (var part in parts) lines.Add((part, true));
        }
        foreach (var l in src.Skip(1)) lines.Add((l, false));
        var full = new List<(string, bool)> { (src[0], true) };
        full.AddRange(src.Skip(1).Select(l => (l, false)));
        // Só nome e área (último recurso).
        var minimal = lines.Where(x => x.Bold || x.Text.StartsWith("ÁREA", StringComparison.OrdinalIgnoreCase) || x.Text.Contains("m²")).ToList();

        // Largura útil do lote na horizontal da vista.
        var u = Vec2.FromAngle(o.ViewAngle);
        var poly = rep.Region.Outer.ToPolygon(0.05);
        double regionW = poly.Max(p => p.Dot(u)) - poly.Min(p => p.Dot(u));

        (string, double, int, Vec2, double, double)? free = null, inside = null, any = null, lastTry = null;
        bool Try(List<(string Text, bool Bold)> ls, double f, double maxW)
        {
            double h = o.TextM * 1.1 * f;
            var wrapped = new List<(string Text, bool Bold)>();
            foreach (var (t, b) in ls) foreach (var w in WrapWords(t, h, b, maxW)) wrapped.Add((w, b));
            double hw = wrapped.Max(x => TextWidth(x.Text, h, x.Bold)) / 2 + o.PadM;
            double lh = wrapped.Count * h * o.LineFactor / 2 + o.PadM;
            var at = BestInterior(rep.Region, hw, lh, cx, o.ViewAngle);
            var box = Obb.Of(at, o.ViewAngle, hw, lh);
            int bold = wrapped.TakeWhile(x => x.Bold).Count();
            var cand = (string.Join("\n", wrapped.Select(x => x.Text)), f, Math.Max(1, bold), at, hw, lh);
            any ??= cand;
            lastTry = cand;
            bool isInside = Corners(box).All(rep.Region.Contains) && !cx.Segs.Any(sg => box.Intersects(sg.A, sg.B));
            if (!isInside) return false;
            inside ??= cand;
            if (cx.Free(box)) { free = cand; return true; }
            return false;
        }
        double w0 = Math.Max(regionW - 2 * o.PadM, o.TextM);
        var fracs = new[] { double.PositiveInfinity, 0.86, 0.72 };
        var factors = new[] { 1.0, 0.9, 0.8, 0.7, 0.6 }.Where(f => f <= maxF + 1e-9).DefaultIfEmpty(0.6).ToArray();
        foreach (double f in factors)
        {
            if (Try(full, f, double.PositiveInfinity)) return free;
            foreach (double frac in fracs) if (Try(lines, f, frac * w0)) return free;
        }
        if (inside is not null) return inside;   // cabe no lote (encostando em outro texto) antes de cortar informação
        // Lote estreito: todas as informações, com a letra um pouco menor, antes de pensar em cortar linhas.
        (string, double, int, Vec2, double, double)? last = null;
        foreach (double f in new[] { 0.55, 0.5 })
            foreach (double frac in fracs)
            {
                if (Try(lines, f, frac * w0)) return free;
                last = inside ?? last;
            }
        if (inside is not null) return inside;
        // Nunca some informação do rótulo (matrícula, perímetro…): no pior caso fica completo, no ponto de maior folga do lote.
        _ = minimal;
        free = null;
        Try(lines, Math.Max(0.5, factors.Min()), 0.72 * w0);
        return inside ?? last ?? lastTry ?? any;
    }

    /// <summary>Quebra o texto em palavras para caber na largura (uma palavra maior que a largura fica sozinha).</summary>
    private static List<string> WrapWords(string text, double h, bool bold, double maxW)
    {
        // "ÁREA = 320,00 m²", "MATRÍCULA: 7607": valor e unidade nunca ficam separados.
        if (double.IsInfinity(maxW) || TextWidth(text, h, bold) <= maxW || text.Contains('=') || text.Contains(':')) return new List<string> { text };
        var res = new List<string>();
        var cur = "";
        foreach (var w in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string cand = cur.Length == 0 ? w : cur + " " + w;
            if (cur.Length > 0 && TextWidth(cand, h, bold) > maxW) { res.Add(cur); cur = w; }
            else cur = cand;
        }
        if (cur.Length > 0) res.Add(cur);
        return res;
    }

    private static Vec2 BestInterior(Region r, double hw, double hh, Ctx cx, double angle)
    {
        var bb = r.Bounds;
        var cands = new List<Vec2> { r.InteriorPoint() };
        const int N = 14;
        for (int i = 1; i < N; i++)
            for (int j = 1; j < N; j++)
                cands.Add(new Vec2(bb.MinX + bb.Width * i / N, bb.MinY + bb.Height * j / N));
        var edges = r.AllRings().SelectMany(x => x.Edges).ToList();
        Vec2 best = cands[0];
        double bestScore = double.NegativeInfinity;
        var centroid = bb.Center;
        foreach (var p in cands)
        {
            if (!r.Contains(p)) continue;
            var box = Obb.Of(p, angle, hw, hh);
            double clear = edges.Min(e => e.DistanceTo(p));
            bool fits = cx.Free(box);
            double score = (fits ? 1000 : 0) + Math.Min(clear, Math.Max(hw, hh) * 3) - 0.05 * p.DistanceTo(centroid);
            if (score > bestScore) { bestScore = score; best = p; }
        }
        return best;
    }

    /// <summary>
    /// Cota junto da divisa (distância / AZ= azimute, alinhada à linha). Com cotas completas, devolve false quando o texto inteiro não
    /// cabe junto da linha sem encostar em nada: a divisa recebe depois uma cota com linha de chamada (<see cref="PlaceEdgeLeader"/>).
    /// </summary>
    private static bool PlaceEdge(AnnotationPlan plan, Ctx cx, LotReport rep, SegmentReport s, string key, ValueFormatter fmt,
        AnnotationPlanOptions o, double hh, double gap, Dictionary<string, double> blockSide)
    {
        string owner = rep.Lot.Id;
        string dist = EdgeDistance(s, fmt);
        string full = o.EdgeAngle ? $"{dist} / AZ= {fmt.Angle(s.AzimuthTrue)}" : dist;
        double len = s.Curve.Length;
        bool fits = TextWidth(full, o.TextM) + 2 * o.PadM <= len * 0.95;
        // Cotas completas: não cabe numa linha → tenta em duas linhas junto da divisa (distância em cima, azimute embaixo);
        // não cabe nem assim → chamada para um espaço vazio (nunca perde o azimute).
        if (o.CompleteEdges && !fits)
            return o.EdgeAngle && PlaceEdgeTwoLines(plan, cx, rep, s, key, dist, $"AZ= {fmt.Angle(s.AzimuthTrue)}", o, blockSide);
        // Compacto: divisa curta só com a distância (o azimute continua no memorial e no quadro de coordenadas).
        string text = fits ? full : dist;
        double w = TextWidth(text, o.TextM) / 2 + o.PadM;
        bool shortEdge = 2 * w > len * 0.95;
        var outward = Normal(s, rep);
        var sides = o.Outside ? new[] { 1.0, -1.0 } : new[] { -1.0, 1.0 };
        var ts = new[] { 0.5, 0.42, 0.58, 0.34, 0.66, 0.26, 0.74 };
        var extras = shortEdge ? new[] { 0.0, 2.0, 4.0, 6.5 } : new[] { 0.0, 0.8, 2.0 };

        (Obb d, double side, Vec2 p, double extra)? best = null;
        double bestCost = double.MaxValue;
        foreach (double extra in extras)
        {
            foreach (double side in sides)
            {
                foreach (double t in shortEdge ? new[] { 0.5 } : ts)
                {
                    var p = s.Curve.PointAt(t);
                    var tan = s.Curve.TangentAt(t);
                    var n = s.IsArc ? NormalAt(s.Curve, t, outward) : outward;
                    n *= side;
                    double ang = RV(o, Math.Atan2(tan.Y, tan.X));
                    double off = o.OffsetM + extra * hh;
                    var dBox = Obb.Of(p + n * (off + hh), ang, w, hh);
                    double cost = cx.Cost(dBox);
                    // Cota sobre a área hachurada (dentro de um lote): só em último caso (divisa entre dois lotes da prancha).
                    if (o.Outside && !cx.OutsideAll(dBox)) cost += 8;
                    // Preferências: lado de fora, centro da divisa, perto da linha.
                    cost += (side < 0 ? 0.6 : 0) + Math.Abs(t - 0.5) * 0.8 + extra * 0.3;
                    if (cost < bestCost) { bestCost = cost; best = (dBox, side, p, extra); }
                }
                if (bestCost < 1) break;
            }
            if (bestCost < 1) break;
        }
        var (db, sd, pt, ex) = best!.Value;
        // Junto da linha só encostaria em outro texto: tenta a chamada (espaço vazio); fica aqui se nem a chamada achar espaço.
        if (o.CompleteEdges && bestCost >= 1 && PlaceEdgeLeader(plan, cx, rep, s, key, fmt, o, blockSide, onlyIfFree: true)) return true;
        if (bestCost >= 6) plan.Conflicts++;
        if (o.Outside && !cx.OutsideAll(db))
            plan.Crowded.Add($"{rep.Lot.DisplayName}: divisa {s.From.Name}–{s.To.Name} ({dist}) – cota sobre a área hachurada");
        blockSide[key] = sd;
        cx.Placed.Add(db);
        plan.Texts.Add(new AnnoText { Owner = owner, Key = key, Kind = AnnoTextKind.Distance, At = db.C, Text = text, Rotation = Math.Atan2(db.U.Y, db.U.X), HalfW = db.Hw, HalfH = db.Hh });
        // Texto afastado da linha: linha de chamada até a divisa.
        if (ex > 1.5)
        {
            var near = db.C - (db.C - pt).Normalized() * Math.Min(db.Hh, (db.C - pt).Length);
            plan.Lines.Add(new AnnoLine { Owner = owner, Key = key + ":ld", Kind = AnnoLineKind.Leader, A = pt, B = near });
            cx.AddLeader(pt, near);
        }
        return true;
    }

    /// <summary>Cota em duas linhas alinhada à divisa (divisa média: não cabe numa linha, cabe em duas). Só se ficar livre.</summary>
    private static bool PlaceEdgeTwoLines(AnnotationPlan plan, Ctx cx, LotReport rep, SegmentReport s, string key, string dist, string az,
        AnnotationPlanOptions o, Dictionary<string, double> blockSide)
    {
        double len = s.Curve.Length;
        double w = Math.Max(TextWidth(dist, o.TextM), TextWidth(az, o.TextM)) / 2 + o.PadM;
        if (2 * w > len * 0.95) return false;
        double hh2 = 2 * o.TextM * o.LineFactor / 2 + o.PadM;
        var outward = Normal(s, rep);
        var sides = o.Outside ? new[] { 1.0, -1.0 } : new[] { -1.0, 1.0 };
        double tMax = Math.Max(0.5, 1 - w / Math.Max(len, 1e-9));
        foreach (double extra in new[] { 0.0, 0.5 })
            foreach (double side in sides)
                foreach (double t in new[] { 0.5, 0.42, 0.58, 0.34, 0.66 }.Where(t => t <= tMax + 1e-9 && t >= 1 - tMax - 1e-9))
                {
                    var p = s.Curve.PointAt(t);
                    var tan = s.Curve.TangentAt(t);
                    var n = (s.IsArc ? NormalAt(s.Curve, t, outward) : outward) * side;
                    double ang = RV(o, Math.Atan2(tan.Y, tan.X));
                    var box = Obb.Of(p + n * (o.OffsetM + extra * hh2 + hh2), ang, w, hh2);
                    if (!cx.Free(box) || (o.Outside && !cx.OutsideAll(box))) continue;
                    blockSide[key] = side;
                    cx.Placed.Add(box);
                    plan.Texts.Add(new AnnoText { Owner = rep.Lot.Id, Key = key, Kind = AnnoTextKind.Distance, At = box.C, Text = dist + "\n" + az,
                        Rotation = ang, HalfW = w, HalfH = hh2, Lines = 2 });
                    return true;
                }
        return false;
    }

    private static string EdgeDistance(SegmentReport s, ValueFormatter fmt) =>
        s.IsArc ? $"D={fmt.Distance(s.LengthHorizontal)} R={fmt.Distance(s.Radius ?? 0)}" : fmt.Distance(s.LengthHorizontal);

    /// <summary>
    /// Cota com linha de chamada: distância e azimute em duas linhas, na horizontal da vista, num espaço VAZIO perto da divisa
    /// (sem texto, sem linha do desenho e sem outra chamada por baixo). A linha de chamada pode atravessar divisas e a rua, mas
    /// nunca passa por cima de um texto nem cruza outra chamada. Prefere: perto, para fora do lote, sem cruzar linhas.
    /// Sem nenhum espaço vazio, fica na posição de menor conflito e a divisa entra nas pendências (a informação nunca some).
    /// </summary>
    /// <param name="onlyIfFree">Só coloca se achar espaço vazio (senão devolve false e não faz nada).</param>
    private static bool PlaceEdgeLeader(AnnotationPlan plan, Ctx cx, LotReport rep, SegmentReport s, string key, ValueFormatter fmt,
        AnnotationPlanOptions o, Dictionary<string, double> blockSide, bool onlyIfFree = false)
    {
        string owner = rep.Lot.Id;
        string dist = EdgeDistance(s, fmt);
        var lines = o.EdgeAngle ? new[] { dist, $"AZ= {fmt.Angle(s.AzimuthTrue)}" } : new[] { dist };
        double hw = lines.Max(l => TextWidth(l, o.TextM)) / 2 + o.PadM;
        double hh = lines.Length * o.TextM * o.LineFactor / 2 + o.PadM;
        // Distância e azimute nunca sobre a área hachurada: o bloco vai para um espaço vazio FORA dos lotes.
        var (bestFree, bestAny) = LeaderSpot(cx, new[] { s }, rep, hw, hh, o, insideCost: o.Outside ? 50 : 1.2, requireOutside: o.Outside);
        if (bestFree is null && onlyIfFree) return false;
        if (bestFree is null && o.Outside)
        {
            // Nenhum espaço vazio fora dos lotes ao alcance: um espaço vazio dentro (avisado) antes de encostar em outro texto.
            var (inFree, _) = LeaderSpot(cx, new[] { s }, rep, hw, hh, o);
            if (inFree is not null)
            {
                bestFree = inFree;
                plan.Crowded.Add($"{rep.Lot.DisplayName}: divisa {s.From.Name}–{s.To.Name} ({dist}) – cota sobre a área hachurada");
            }
        }
        var (bx, la, lb) = bestFree ?? bestAny;
        if (bestFree is null)
        {
            plan.Conflicts++;
            plan.Crowded.Add($"{rep.Lot.DisplayName}: divisa {s.From.Name}–{s.To.Name} ({dist})");
        }
        blockSide[key] = 1;
        cx.Placed.Add(bx);
        cx.AddLeader(la, lb);
        plan.Leadered++;
        plan.Texts.Add(new AnnoText { Owner = owner, Key = key, Kind = AnnoTextKind.Distance, At = bx.C, Text = string.Join("\n", lines), Rotation = o.ViewAngle,
            HalfW = hw, HalfH = hh, Lines = lines.Length });
        plan.Lines.Add(new AnnoLine { Owner = owner, Key = key + ":ld", Kind = AnnoLineKind.Leader, A = la, B = lb });
        return true;
    }

    /// <summary>
    /// Procura um espaço vazio para um bloco de texto (na horizontal da vista) ligado por uma linha de chamada a um ponto das
    /// divisas dadas: o bloco não encosta em texto nem em linha do desenho; a chamada não passa por cima de texto nem cruza outra
    /// chamada (pode atravessar divisas, com custo). Devolve o melhor espaço livre (null se não houver) e o de menor conflito.
    /// </summary>
    /// <param name="insideCost">Custo de o bloco ficar dentro de um lote (nome de confrontante: alto – o nome é do vizinho).</param>
    private static ((Obb Box, Vec2 A, Vec2 B)? Free, (Obb Box, Vec2 A, Vec2 B) Any) LeaderSpot(Ctx cx, IReadOnlyList<SegmentReport> run, LotReport rep,
        double hw, double hh, AnnotationPlanOptions o, double insideCost = 1.2, bool requireOutside = false)
    {
        var u = Vec2.FromAngle(o.ViewAngle); var v = u.PerpLeft;
        double startOff = Math.Min(o.OffsetM * 0.5, o.TextM * 0.4);
        (Obb Box, Vec2 A, Vec2 B)? bestFree = null, bestAny = null;
        double costFree = double.MaxValue, costAny = double.MaxValue;
        double total = run.Sum(x => x.Curve.Length);
        // Fora da hachura obrigatório (divisa entre dois lotes da prancha): a chamada pode ir mais longe até sair dos lotes.
        var reaches = requireOutside ? new[] { 1.2, 2.0, 3.0, 4.2, 5.8, 8.0, 11.0, 15.0, 20.0, 26.0, 34.0 } : new[] { 1.2, 2.0, 3.0, 4.2, 5.8, 8.0, 11.0, 15.0 };
        foreach (double reach in reaches)
        {
            // A chamada sai do meio do trecho ou de outro ponto dele (trecho longo com o meio ocupado).
            foreach (double at in new[] { 0.5, 0.35, 0.65, 0.2, 0.8 })
            {
                var (anchor, _, outward) = PointAlongRun(run.ToList(), total * at, rep);
                for (int k = 0; k < 24; k++)
                {
                    var dir = Vec2.FromAngle(Math.Atan2(outward.Y, outward.X) + (k % 2 == 0 ? 1 : -1) * ((k + 1) / 2) * Math.PI / 12);
                    double support = Math.Abs(dir.Dot(u)) * hw + Math.Abs(dir.Dot(v)) * hh;
                    var c = anchor + dir * (reach * o.TextM + support);
                    var box = Obb.Of(c, o.ViewAngle, hw, hh);
                    var a = anchor + dir * startOff;
                    var b = c - dir * support;
                    double dev = 1 - dir.Dot(outward);
                    bool outside = cx.OutsideAll(box);
                    double cost = reach * 0.25 + dev * 0.6 + (outside ? 0 : insideCost) + Math.Abs(at - 0.5) * 0.8;
                    int crossLines = 0;
                    foreach (var (p, q) in cx.Segs)
                        if (SegsCross(a, b, p, q)) crossLines++;
                    cost += crossLines * 0.35;
                    bool leaderHitsText = cx.Placed.Any(pb => pb.Intersects(a, b));
                    bool leaderHitsLeader = cx.Leaders.Any(l => SegsCross(a, b, l.A, l.B));
                    bool free = !leaderHitsText && !leaderHitsLeader && cx.Free(box) && (outside || !requireOutside);
                    if (free && cost < costFree) { costFree = cost; bestFree = (box, a, b); }
                    double any = cost + cx.Cost(box) + (leaderHitsText ? 8 : 0) + (leaderHitsLeader ? 5 : 0);
                    if (any < costAny) { costAny = any; bestAny = (box, a, b); }
                }
            }
            // Já achou um espaço vazio perto: não precisa ir mais longe.
            if (bestFree is not null && reach >= 2.0 && costFree < insideCost) break;
        }
        return (bestFree, bestAny!.Value);
    }

    /// <summary>Os segmentos se cruzam (sem contar encostar na ponta)?</summary>
    private static bool SegsCross(Vec2 a, Vec2 b, Vec2 c, Vec2 d)
    {
        double d1 = (b - a).Cross(c - a), d2 = (b - a).Cross(d - a), d3 = (d - c).Cross(a - c), d4 = (d - c).Cross(b - c);
        return ((d1 > 1e-12 && d2 < -1e-12) || (d1 < -1e-12 && d2 > 1e-12)) && ((d3 > 1e-12 && d4 < -1e-12) || (d3 < -1e-12 && d4 > 1e-12));
    }

    private static (Obb box, bool ok) PlaceVertex(Ctx cx, Vec2 v, Vec2 preferred, double hw, double hh, double clearance, double angle, Region? own)
    {
        Obb best = default;
        double bestCost = double.MaxValue;
        var u = Vec2.FromAngle(angle); var w = u.PerpLeft;
        foreach (double mult in new[] { 1.0, 1.8, 2.8 })
            for (int k = 0; k < 24; k++)
            {
                var d = k == 0 ? preferred : Vec2.FromAngle(k * Math.PI / 12);
                double support = Math.Abs(d.Dot(u)) * hw + Math.Abs(d.Dot(w)) * hh;
                var c = v + d * (clearance * mult + support);
                var box = Obb.Of(c, angle, hw, hh);
                double place = own is null
                    ? (cx.InsideAny(c) ? 4 : 0)
                    : (own.Contains(c) ? 0 : cx.InsideAny(c) ? 6 : 1.5);   // por lote: dentro do próprio lote
                double cost = cx.Cost(box) + place + (1 - d.Dot(preferred)) * 0.4 + (mult - 1) * 0.8;
                if (cost < bestCost) { bestCost = cost; best = box; }
            }
        return (best, bestCost < 4);
    }

    /// <summary>Trecho de divisas seguidas, alinhadas e com o mesmo confrontante (num lote).</summary>
    private sealed class ConfRun
    {
        public LotReport Rep = null!;
        public List<SegmentReport> Segs = new();
        public string Name = "";
        public Vec2 A => Segs[0].Curve.Start;
        public Vec2 B => Segs[^1].Curve.End;
        public bool Straight => Segs.All(s => !s.IsArc);
    }

    /// <summary>
    /// Nome de cada confrontante uma vez, acima da linha "distância / AZ= azimute". Trechos alinhados e encostados de lotes
    /// diferentes com o mesmo confrontante (ex.: fundos de três lotes com o mesmo vizinho) recebem um único nome, no meio do conjunto.
    /// Onde o confrontante muda numa mesma linha fica uma marca no ponto (cada trecho já tem a sua distância e azimute).
    /// </summary>
    private static void PlanConfrontantes(AnnotationPlan plan, Ctx cx, IReadOnlyList<LotReport> reports, AnnotationPlanOptions o, HashSet<string> used,
        Dictionary<string, int> edgeCount, double hh, double gap)
    {
        double block = o.OffsetM + (o.Edges ? 2 * hh : 0) + gap * 0.4;
        bool Shared(SegmentReport s) => edgeCount.TryGetValue(EdgeKey(s.Curve), out int c) && c > 1;
        var runs = new List<ConfRun>();
        foreach (var rep in reports)
        {
            int n = rep.Segments.Count;
            if (n == 0) continue;
            bool Collinear(int i)
            {
                var a = rep.Segments[(i - 1 + n) % n].Curve.TangentAt(1);
                var b = rep.Segments[i].Curve.TangentAt(0);
                return a.Dot(b) > Math.Cos(Math.PI / 90); // < 2°
            }
            int start = Enumerable.Range(0, n).FirstOrDefault(i => !Collinear(i));
            var groups = new List<List<SegmentReport>>();
            for (int k = 0; k < n; k++)
            {
                int i = (start + k) % n;
                if (k == 0 || !Collinear(i)) groups.Add(new List<SegmentReport>());
                groups[^1].Add(rep.Segments[i]);
            }
            foreach (var g in groups)
            {
                if (g.All(Shared)) continue;
                var rs = new List<List<SegmentReport>>();
                foreach (var sg in g)
                {
                    if (rs.Count == 0 || !SameConfrontante(rs[^1][^1], sg)) rs.Add(new List<SegmentReport>());
                    rs[^1].Add(sg);
                }
                // Mudança de confrontante na mesma linha: divisória bem visível no ponto, atravessando a faixa
                // da distância e do nome (separa um trecho do outro).
                for (int k = 1; k < rs.Count; k++)
                {
                    var pt = rs[k][0].Curve.Start;
                    var nrm = Normal(rs[k][0], rep);
                    string tk = "t" + VertexKey(pt);
                    if (!used.Add(tk)) continue;
                    var a0 = pt + nrm * (o.DotRadiusM * 1.2);
                    var b0 = pt + nrm * (block + 2 * hh + gap * 0.5);
                    plan.Lines.Add(new AnnoLine { Owner = rep.Lot.Id, Key = tk, Kind = AnnoLineKind.ConfrontanteTick, A = a0, B = b0 });
                    // Os textos (nomes dos confrontantes e dos vértices) não passam por cima da divisória.
                    cx.Placed.Add(Obb.Of((a0 + b0) * 0.5, Math.Atan2(nrm.Y, nrm.X), a0.DistanceTo(b0) / 2, o.TextM * 0.12));
                }
                foreach (var r in rs)
                {
                    if (r.All(Shared)) continue;
                    string name = (r[0].Confrontante ?? "").Trim();
                    if (name.Length == 0) continue;
                    if (o.SkipViaNames && r.All(x => x.ConfrontanteViaId.Length > 0)) continue;
                    runs.Add(new ConfRun { Rep = rep, Segs = r, Name = name.ToUpperInvariant() });
                }
            }
        }

        // Agrupa trechos de lotes diferentes: retos, alinhados, encostados, do mesmo lado e com o mesmo nome.
        int m = runs.Count;
        var parent = Enumerable.Range(0, m).ToArray();
        int Find(int x) { while (parent[x] != x) x = parent[x] = parent[parent[x]]; return x; }
        const double tol = 0.02;
        for (int i = 0; i < m; i++)
            for (int j = i + 1; j < m; j++)
            {
                var a = runs[i]; var b = runs[j];
                if (a.Rep == b.Rep || a.Name != b.Name || !a.Straight || !b.Straight) continue;
                var da = (a.B - a.A); var db = (b.B - b.A);
                if (da.Length < 1e-6 || db.Length < 1e-6) continue;
                da = da.Normalized(); db = db.Normalized();
                if (Math.Abs(da.Cross(db)) > 0.02) continue;
                if (Normal(a.Segs[0], a.Rep).Dot(Normal(b.Segs[0], b.Rep)) < 0.9) continue;
                if (Math.Abs(da.Cross(b.A - a.A)) > tol) continue;           // na mesma reta
                bool touch = new[] { a.A, a.B }.Any(p => new[] { b.A, b.B }.Any(q => p.DistanceTo(q) < tol));
                if (touch) parent[Find(i)] = Find(j);
            }
        var clusters = Enumerable.Range(0, m).GroupBy(Find).Select(g => g.Select(k => runs[k]).ToList()).ToList();

        foreach (var cl in clusters)
        {
            string key = "c:" + string.Join("+", cl.SelectMany(r => r.Segs).Select(sg => EdgeKey(sg.Curve)).OrderBy(x => x, StringComparer.Ordinal));
            if (!used.Add(key)) continue;
            var first = cl[0];
            string owner = first.Rep.Lot.Id;
            string name = first.Name;
            double w = TextWidth(name, o.TextM) / 2 + o.PadM;
            Obb best = default;
            double bestCost = double.MaxValue;
            if (cl.Count == 1)
            {
                var run = first.Segs;
                double runLen = run.Sum(sg => sg.LengthHorizontal);
                foreach (double extra in new[] { 0.0, 1.2, 2.6, 4.5 })
                    foreach (double frac in new[] { 0.5, 0.35, 0.65, 0.2, 0.8 })
                    {
                        var (p, t, nm) = PointAlongRun(run, runLen * frac, first.Rep);
                        double an = RV(o, Math.Atan2(t.Y, t.X));
                        var box = Obb.Of(p + nm * (block + hh + extra * hh), an, w, hh);
                        double cost = cx.Cost(box) + extra * 0.4 + Math.Abs(frac - 0.5);
                        if (cost < bestCost) { bestCost = cost; best = box; }
                    }
            }
            else
            {
                // Conjunto de lotes: o nome fica no meio do trecho todo.
                var d = (first.B - first.A).Normalized();
                var o0 = first.A;
                var ts = cl.SelectMany(r => new[] { r.A, r.B }).Select(p => d.Dot(p - o0)).ToList();
                double t0 = ts.Min(), t1 = ts.Max();
                var nm = Normal(first.Segs[0], first.Rep);
                double an = RV(o, Math.Atan2(d.Y, d.X));
                foreach (double extra in new[] { 0.0, 1.2, 2.6, 4.5 })
                    foreach (double frac in new[] { 0.5, 0.4, 0.6, 0.3, 0.7 })
                    {
                        var p = o0 + d * (t0 + (t1 - t0) * frac);
                        var box = Obb.Of(p + nm * (block + hh + extra * hh), an, w, hh);
                        double cost = cx.Cost(box) + extra * 0.4 + Math.Abs(frac - 0.5);
                        if (cost < bestCost) { bestCost = cost; best = box; }
                    }
            }
            // Junto da linha encostaria em texto ou passaria por cima de uma linha do desenho: o nome vai para um espaço vazio,
            // com linha de chamada até o trecho (nunca por cima da linha).
            if (bestCost >= 1)
            {
                var runSegs = cl.Count == 1 ? first.Segs : cl.OrderByDescending(r => r.Segs.Sum(x => x.LengthHorizontal)).First().Segs;
                var runRep = cl.Count == 1 ? first.Rep : cl.OrderByDescending(r => r.Segs.Sum(x => x.LengthHorizontal)).First().Rep;
                var (free, any) = LeaderSpot(cx, runSegs, runRep, w, hh, o, insideCost: 6);
                if (free is { } f || bestCost >= 6)
                {
                    var (bx, la, lb) = free ?? any;
                    if (free is null) { plan.Conflicts++; plan.Crowded.Add($"{runRep.Lot.DisplayName}: nome do confrontante {name}"); }
                    cx.Placed.Add(bx);
                    cx.AddLeader(la, lb);
                    plan.Texts.Add(new AnnoText { Owner = owner, Key = key, Kind = AnnoTextKind.Confrontante, At = bx.C, Text = name, Rotation = o.ViewAngle, HalfW = w, HalfH = hh });
                    plan.Lines.Add(new AnnoLine { Owner = owner, Key = key + ":ld", Kind = AnnoLineKind.Leader, A = la, B = lb });
                    continue;
                }
            }
            if (bestCost >= 6) plan.Conflicts++;
            cx.Placed.Add(best);
            plan.Texts.Add(new AnnoText { Owner = owner, Key = key, Kind = AnnoTextKind.Confrontante, At = best.C, Text = name, Rotation = Math.Atan2(best.U.Y, best.U.X), HalfW = w, HalfH = hh });
        }
    }

    private static (Vec2 p, Vec2 tan, Vec2 normal) PointAlongRun(List<SegmentReport> run, double dist, LotReport rep)
    {
        double acc = 0;
        foreach (var s in run)
        {
            double l = s.Curve.Length;
            if (acc + l >= dist - 1e-9 || s == run[^1])
            {
                double t = l > 0 ? Math.Clamp((dist - acc) / l, 0, 1) : 0.5;
                var nrm = s.IsArc ? NormalAt(s.Curve, t, Normal(s, rep)) : Normal(s, rep);
                return (s.Curve.PointAt(t), s.Curve.TangentAt(t), nrm);
            }
            acc += l;
        }
        var last = run[^1];
        return (last.Curve.Mid, last.Curve.TangentAt(0.5), Normal(last, rep));
    }

    private static Vec2 NormalAt(Curve2 c, double t, Vec2 outwardHint)
    {
        var tan = c.TangentAt(t);
        var n = tan.PerpLeft;
        return n.Dot(outwardHint) >= 0 ? n : -n;
    }

    private static Vec2 Normal(SegmentReport s, LotReport rep)
    {
        if (s.OutwardNormal.LengthSquared > 1e-12) return s.OutwardNormal.Normalized();
        var t = s.Curve.TangentAt(0.5);
        return rep.Clockwise ? t.PerpLeft : t.PerpRight;
    }

    private static bool SameConfrontante(SegmentReport a, SegmentReport b)
    {
        if (a.ConfrontanteTipo != b.ConfrontanteTipo) return false;
        if (a.ConfrontanteLotId.Length > 0 || b.ConfrontanteLotId.Length > 0) return a.ConfrontanteLotId == b.ConfrontanteLotId;
        if (a.ConfrontanteViaId.Length > 0 || b.ConfrontanteViaId.Length > 0) return a.ConfrontanteViaId == b.ConfrontanteViaId;
        return string.Equals(a.Confrontante.Trim(), b.Confrontante.Trim(), StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>
/// Conferência de um texto já criado no Revit: a caixa real (retângulo alinhado aos eixos do desenho, em metros)
/// comparada com a caixa planejada. Texto bem maior que o previsto pode encostar em outro (ex.: fonte mais larga que o Arial).
/// </summary>
public static class TextFitCheck
{
    /// <summary>Retângulo alinhado aos eixos que contém a caixa planejada.</summary>
    public static BBox Bounds(Obb b)
    {
        var u = b.U * b.Hw; var v = b.V * b.Hh;
        return BBox.Of(new[] { b.C + u + v, b.C + u - v, b.C - u + v, b.C - u - v });
    }

    /// <param name="real">Caixa real do texto no Revit (metros, eixos do desenho).</param>
    /// <returns>
    /// Bigger: a caixa real passa da planejada mais que meia altura de linha em algum lado.
    /// WidthRatio: largura real / largura planejada (só para textos na horizontal ou na vertical do desenho).
    /// </returns>
    public static (bool Bigger, double? WidthRatio) Compare(Obb planned, BBox real)
    {
        var p = Bounds(planned);
        double tol = planned.Hh * 0.5;
        bool bigger = real.MinX < p.MinX - tol || real.MaxX > p.MaxX + tol || real.MinY < p.MinY - tol || real.MaxY > p.MaxY + tol;
        double? ratio = null;
        double c = Math.Abs(planned.U.X), s = Math.Abs(planned.U.Y);
        if (s < 0.02 && planned.Hw > 1e-9) ratio = real.Width / (2 * planned.Hw);
        else if (c < 0.02 && planned.Hw > 1e-9) ratio = real.Height / (2 * planned.Hw);
        return (bigger, ratio);
    }
}
