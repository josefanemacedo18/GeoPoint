using GeoPoint.Core.Calc;
using GeoPoint.Core.Geometry;
using GeoPoint.Core.Memorial;
using GeoPoint.Core.Model;
using GeoPoint.Core.Operations;
using GeoPoint.Core.Urban;

namespace GeoPoint.Core.Processes;

// ============================================================================================ marcos (vértices)

/// <summary>Vértice de um lote com os dados do marco e os tipos de limite das divisas que chegam nele.</summary>
public sealed class MarcoLine
{
    public VertexReport Vertex { get; init; } = null!;
    public string Key { get; init; } = "";
    public MarcoRecord? Marco { get; init; }
    /// <summary>Tipos de limite (LA1…, LN1…) da divisa que chega e da que sai.</summary>
    public List<string> Limites { get; } = new();
    /// <summary>Código para os documentos: o do marco ou, sem código, o nome do vértice.</summary>
    public string Codigo => string.IsNullOrWhiteSpace(Marco?.Codigo) ? Vertex.Name : Marco!.Codigo.Trim();
    public double? SigmaP => Marco is { SigmaE: double e, SigmaN: double n } ? IncraRules.SigmaP(e, n) : null;
}

public static class Marcos
{
    /// <summary>Vértices do lote (na ordem da descrição) com marco e limites.</summary>
    public static List<MarcoLine> Lines(ProjectContext ctx, LotRecord lot)
    {
        var r = ctx.Report(lot);
        var res = new List<MarcoLine>();
        int n = r.Vertices.Count;
        for (int i = 0; i < n; i++)
        {
            var v = r.Vertices[i];
            var line = new MarcoLine { Vertex = v, Key = LotRecord.VertexKey(v.Internal), Marco = ctx.Project.MarcoAt(lot, v.Internal) };
            foreach (var s in r.Segments)
                if (s.From == v || s.To == v)
                {
                    var t = s.Info?.TipoLimite;
                    if (!string.IsNullOrWhiteSpace(t) && !line.Limites.Contains(t)) line.Limites.Add(t);
                }
            res.Add(line);
        }
        return res;
    }

    /// <summary>Problemas do vértice para o INCRA (tipo, código, método, precisão).</summary>
    public static List<string> Check(MarcoLine m, bool requireSigef)
    {
        var res = new List<string>();
        var mk = m.Marco;
        string who = m.Vertex.Name;
        if (mk is null || string.IsNullOrWhiteSpace(mk.Tipo))
        {
            if (requireSigef) res.Add($"{who}: tipo do vértice (M, P ou V) não informado.");
            return res;
        }
        if (!VertexTypes.All.Contains(mk.Tipo)) res.Add($"{who}: tipo de vértice \"{mk.Tipo}\" inválido (use M, P ou V).");
        if (!string.IsNullOrWhiteSpace(mk.Codigo))
        {
            if (!IncraRules.IsValidCode(mk.Codigo)) res.Add($"{who}: código \"{mk.Codigo}\" fora do padrão do INCRA (CCCC-T-NNNN).");
            else if (IncraRules.TipoDoCodigo(mk.Codigo) != mk.Tipo) res.Add($"{who}: o código {mk.Codigo} indica tipo {IncraRules.TipoDoCodigo(mk.Codigo)}, mas o vértice é tipo {mk.Tipo}.");
        }
        else if (requireSigef) res.Add($"{who}: sem código de vértice.");
        if (string.IsNullOrWhiteSpace(mk.Metodo))
        {
            if (requireSigef) res.Add($"{who}: método de posicionamento não informado.");
            return res;
        }
        if (!IncraRules.IsMetodo(mk.Metodo)) { res.Add($"{who}: método \"{mk.Metodo}\" desconhecido."); return res; }
        var grupos = m.Limites.Select(IncraRules.Grupo).Where(g => g.Length > 0).ToList();
        var max = IncraRules.PrecisaoMaxima(mk.Metodo, mk.Tipo, grupos);
        if (max is null)
            res.Add($"{who}: o método {mk.Metodo} não admite vértice tipo {mk.Tipo}" + (grupos.Count > 0 ? $" em limite {string.Join("/", grupos.Distinct())}." : "."));
        else if (max > 0)
        {
            if (m.SigmaP is double sp)
            {
                if (sp > max.Value + 1e-9) res.Add($"{who}: precisão posicional {sp:0.00} m acima do máximo de {max:0.00} m ({mk.Metodo}, tipo {mk.Tipo}).");
            }
            else if (requireSigef) res.Add($"{who}: desvios-padrão (sigmas) não informados.");
        }
        if (requireSigef && mk.SigmaH is null) res.Add($"{who}: sigma da altura não informado.");
        return res;
    }

    /// <summary>
    /// Preenche os códigos que faltam (CCCC-T-NNNN) em todos os vértices com tipo definido, continuando a numeração já usada.
    /// Devolve quantos códigos foram criados.
    /// </summary>
    public static int AssignCodes(ParcelProject p, FaseRecord fase, string credenciado, IEnumerable<string> orderedKeys)
    {
        if (!IncraRules.IsValidCredenciado(credenciado)) throw new InvalidOperationException("Informe o código do credenciado no INCRA (4 caracteres) nas Configurações › Responsável técnico.");
        int made = 0;
        var used = fase.Marcos.Values.Select(m => m.Codigo).Where(c => !string.IsNullOrWhiteSpace(c)).ToList();
        foreach (var key in orderedKeys.Distinct())
        {
            if (!fase.Marcos.TryGetValue(key, out var m) || string.IsNullOrWhiteSpace(m.Tipo) || !string.IsNullOrWhiteSpace(m.Codigo)) continue;
            int seq = IncraRules.NextSequence(used, credenciado, m.Tipo);
            m.Codigo = IncraRules.MakeCode(credenciado, m.Tipo, seq);
            used.Add(m.Codigo);
            made++;
        }
        if (made > 0) p.Log("Códigos de vértice", $"{made} código(s) criados (credenciado {credenciado.ToUpperInvariant()}).");
        return made;
    }

    /// <summary>Códigos repetidos em vértices diferentes da fase.</summary>
    public static List<string> DuplicateCodes(FaseRecord f) =>
        f.Marcos.Values.Select(m => (m.Codigo ?? "").Trim()).Where(c => c.Length > 0)
            .GroupBy(c => c, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
}

// ============================================================================================ retificação

public sealed class ComparativoLinha
{
    public string Medida { get; init; } = "";
    public LadoLote? Lado { get; init; }
    public double? Titulo { get; init; }
    public double Levantado { get; init; }
    public bool IsArea { get; init; }
    /// <summary>Nenhuma divisa marcada com este lado (frente, fundos, laterais): não dá para comparar.</summary>
    public bool SemLevantamento { get; init; }
    public double? Diferenca => Titulo is double t && !SemLevantamento ? Levantado - t : null;
    public double? Percentual => Titulo is double t && t > 0 && !SemLevantamento ? (Levantado - t) / t * 100 : null;
    public string Situacao => SemLevantamento ? "lado não definido" : Titulo is null ? "não consta no título" : Alterada ? "alterada" : "confere";
    /// <summary>Diferença acima da tolerância (ou medida sem valor no título).</summary>
    public bool Alterada { get; set; }
}

public sealed class RetificacaoResult
{
    public LotRecord Lot { get; init; } = null!;
    public List<ComparativoLinha> Linhas { get; } = new();
    public HashSet<LadoLote> LadosAlterados { get; } = new();
    public List<ConfrontanteGroup> Confrontantes { get; } = new();
    /// <summary>Confrontantes que precisam anuir (das divisas alteradas, ou todos).</summary>
    public List<ConfrontanteGroup> Afetados { get; } = new();
    public List<string> Avisos { get; } = new();
    public double ToleranciaPct { get; init; }
}

public static class Retificacao
{
    private static readonly LadoLote[] Lados = { LadoLote.Frente, LadoLote.Fundos, LadoLote.LateralDireita, LadoLote.LateralEsquerda };

    public static double? TituloDo(TitleRecord t, LadoLote l) => l switch
    {
        LadoLote.Frente => t.Frente,
        LadoLote.Fundos => t.Fundos,
        LadoLote.LateralDireita => t.LateralDireita,
        LadoLote.LateralEsquerda => t.LateralEsquerda,
        _ => null,
    };

    /// <summary>Compara o título com o levantamento e separa os confrontantes das divisas alteradas.</summary>
    public static RetificacaoResult Analyze(ProjectContext ctx, LotRecord lot, bool onlyAffected = true)
    {
        var r = ctx.Report(lot);
        var rules = ctx.Rules;
        double tolArea = rules?.ToleranciaAreaTitulo ?? 0;
        double tolMed = rules is { ToleranciaMedidaTitulo: > 0 } ? rules.ToleranciaMedidaTitulo : tolArea;
        var res = new RetificacaoResult { Lot = lot, ToleranciaPct = tolMed };
        var t = lot.Titulo ?? new TitleRecord();
        bool anyTitle = false, semLado = false;
        foreach (var lado in Lados)
        {
            var segs = r.Segments.Where(s => s.Lado == lado).ToList();
            var tv = TituloDo(t, lado);
            if (segs.Count == 0 && tv is null) continue;
            double med = segs.Sum(s => s.Dist);
            if (segs.Count == 0)
            {
                // O título tem a medida, mas nenhuma divisa foi marcada com esse lado: não compara (não é "−100%").
                res.Linhas.Add(new ComparativoLinha { Medida = LadoInfo.Label(lado), Lado = lado, Titulo = tv, SemLevantamento = true });
                semLado = true;
                continue;
            }
            var line = new ComparativoLinha { Medida = LadoInfo.Label(lado), Lado = lado, Titulo = tv, Levantado = med };
            if (tv is double v)
            {
                anyTitle = true;
                line.Alterada = Math.Abs(med - v) > Math.Max(0.01, v * tolMed / 100);
            }
            else line.Alterada = true;   // sem medida no título: a divisa é descrita agora (conservador: pede anuência)
            if (line.Alterada) res.LadosAlterados.Add(lado);
            res.Linhas.Add(line);
        }
        res.Linhas.Add(new ComparativoLinha { Medida = "Perímetro", Titulo = lot.PerimetroTitulo, Levantado = r.PerimeterShown, Alterada = lot.PerimetroTitulo is double pt && Math.Abs(r.PerimeterShown - pt) > Math.Max(0.01, pt * tolMed / 100) });
        var areaLine = new ComparativoLinha { Medida = "Área", Titulo = lot.AreaTitulo, Levantado = r.AreaShown, IsArea = true };
        if (lot.AreaTitulo is double at)
        {
            anyTitle = true;
            areaLine.Alterada = Math.Abs(r.AreaShown - at) > Math.Max(0.01, at * tolArea / 100);
            if (at > 0 && Math.Abs(r.AreaShown - at) / at * 100 > tolArea && tolArea > 0)
                res.Avisos.Add($"Diferença de área de {Math.Abs(r.AreaShown - at) / at * 100:0.00}% (tolerância do perfil: {tolArea:0.##}%).");
        }
        res.Linhas.Add(areaLine);
        if (!anyTitle) res.Avisos.Add("Informe as medidas e a área do título (Processo › Título) para o quadro comparativo.");
        if (semLado) res.Avisos.Add("Há medidas do título sem divisa correspondente: marque a testada e os lados das divisas (frente, fundos, laterais) para compará-las.");

        res.Confrontantes.AddRange(AnuenciaGenerator.Groups(ctx, lot, includeVias: false));
        bool sideUnknown = r.Segments.Any(s => s.Lado is LadoLote.Automatico or LadoLote.Outro);
        foreach (var g in res.Confrontantes)
        {
            bool afetado = !onlyAffected || g.Segments.Any(s => res.LadosAlterados.Contains(s.Lado) || s.Lado is LadoLote.Automatico or LadoLote.Outro);
            if (afetado) res.Afetados.Add(g);
        }
        if (onlyAffected && sideUnknown)
            res.Avisos.Add("Há divisas sem lado definido (frente, fundos, laterais): os confrontantes delas entram na anuência por segurança.");
        return res;
    }
}

// ============================================================================================ condomínio

public sealed class CondoUnitLine
{
    public string Nome { get; init; } = "";
    public string Bloco { get; init; } = "";
    public string Pavimento { get; init; } = "";
    public string Destinacao { get; init; } = "";
    public string? LotId { get; init; }
    public double AreaPrivativa { get; init; }
    public double AreaComum { get; set; }
    public double AreaUsoExclusivo { get; init; }
    public double AreaRealTotal => AreaPrivativa + AreaComum;
    public double Fracao { get; set; }
    public double QuotaTerreno { get; set; }
}

public sealed class CondoResult
{
    public CondominioRecord Record { get; init; } = null!;
    public LotRecord? Terreno { get; init; }
    public double AreaTerreno { get; init; }
    public List<CondoUnitLine> Unidades { get; } = new();
    /// <summary>Áreas comuns desenhadas (condomínio de lotes): nome, uso e área.</summary>
    public List<(LotRecord Lot, double Area)> AreasComuns { get; } = new();
    public double TotalPrivativa => Unidades.Sum(u => u.AreaPrivativa);
    public double TotalComum => Unidades.Sum(u => u.AreaComum);
    public double SomaFracoes => Unidades.Sum(u => u.Fracao);
    public List<string> Problemas { get; } = new();
}

public static class Condominio
{
    public const double FractionTolerance = 1e-6;

    public static CondoResult Compute(ProjectContext ctx, CondominioRecord c)
    {
        var p = ctx.Project;
        var terreno = p.FindLot(c.TerrenoLotId);
        double areaT = 0;
        Region? regT = null;
        if (terreno is null) { var r0 = new CondoResult { Record = c }; r0.Problemas.Add("Escolha o terreno (lote) do condomínio."); return r0; }
        try { areaT = ctx.Report(terreno).AreaShown; regT = terreno.ToRegion(); } catch { }
        var res = new CondoResult { Record = c, Terreno = terreno, AreaTerreno = areaT };

        if (c.Tipo == CondominioTipo.Edilicio)
        {
            var us = c.Unidades ?? new();
            if (us.Count == 0) res.Problemas.Add("Cadastre as unidades autônomas do condomínio.");
            double sumPriv = us.Sum(u => Math.Max(0, u.AreaPrivativa));
            double explicitCom = us.Where(u => u.AreaComum is not null).Sum(u => u.AreaComum!.Value);
            double rest = Math.Max(0, c.AreaComumConstruida - explicitCom);
            double sumPrivRest = us.Where(u => u.AreaComum is null).Sum(u => Math.Max(0, u.AreaPrivativa));
            if (c.AreaComumConstruida > 0 && explicitCom > c.AreaComumConstruida + 0.01)
                res.Problemas.Add($"As áreas comuns informadas nas unidades ({explicitCom:0.00} m²) passam da área comum total ({c.AreaComumConstruida:0.00} m²).");
            foreach (var u in us)
            {
                if (u.AreaPrivativa <= 0) res.Problemas.Add($"{u.Nome}: área privativa não informada.");
                double com = u.AreaComum ?? (sumPrivRest > 0 ? rest * Math.Max(0, u.AreaPrivativa) / sumPrivRest : 0);
                res.Unidades.Add(new CondoUnitLine
                {
                    Nome = u.Nome, Bloco = u.Bloco, Pavimento = u.Pavimento, Destinacao = u.Destinacao, AreaPrivativa = u.AreaPrivativa,
                    AreaComum = com, AreaUsoExclusivo = u.AreaUsoExclusivo, Fracao = u.Fracao ?? 0,
                });
            }
            double ex = us.Sum(u => u.AreaUsoExclusivo);
            if (areaT > 0 && ex > areaT + 0.01) res.Problemas.Add($"As áreas de uso exclusivo ({ex:0.00} m²) passam da área do terreno ({areaT:0.00} m²).");
            _ = sumPriv;
        }
        else
        {
            if (terreno.Uso != LotUse.Gleba)
                res.Problemas.Add($"No condomínio de lotes o terreno ({terreno.DisplayName}) deve ter uso Gleba: as unidades e áreas comuns ficam dentro dele.");
            var inside = new List<(LotRecord lot, double area)>();
            foreach (var l in ProjectContext.SortLots(p.Lots.Where(l => l.FaseId == terreno.FaseId && l.Status == LotStatus.Ativo && l.Id != terreno.Id)))
            {
                if (LotUseInfo.IsDeduction(l.Uso) || l.Uso == LotUse.Gleba) continue;
                Region reg;
                try { reg = l.ToRegion(); } catch { continue; }
                if (regT is null || !regT.Bounds.Intersects(reg.Bounds)) continue;
                double inter = 0;
                try { inter = Overlay.IntersectionArea(reg, regT); } catch { }
                if (inter <= ParcelOperations.AreaTolerance) continue;
                if (reg.Area - inter > ParcelOperations.AreaTolerance)
                    res.Problemas.Add($"{l.DisplayName} sai do terreno do condomínio em {reg.Area - inter:0.00} m².");
                inside.Add((l, ctx.Report(l).AreaShown));
            }
            var units = inside.Where(x => x.lot.Uso == LotUse.UnidadePrivativa).ToList();
            foreach (var x in inside.Where(x => x.lot.Uso != LotUse.UnidadePrivativa)) res.AreasComuns.Add((x.lot, x.area));
            if (units.Count == 0) res.Problemas.Add("Nenhum lote com uso \"Unidade privativa\" dentro do terreno do condomínio.");
            foreach (var (l, a) in units)
                res.Unidades.Add(new CondoUnitLine { Nome = l.DisplayName, LotId = l.Id, Destinacao = "Lote privativo", AreaPrivativa = a, Fracao = l.FracaoIdeal ?? 0 });
            double soma = inside.Sum(x => x.area);
            if (areaT > 0 && inside.Count > 0 && Math.Abs(soma - areaT) > Math.Max(ParcelOperations.AreaTolerance, areaT * 0.0005))
                res.Problemas.Add($"A soma das unidades e áreas comuns ({soma:0.00} m²) difere da área do terreno ({areaT:0.00} m²) em {soma - areaT:0.00} m².");
            double totalComum = res.AreasComuns.Sum(x => x.Area);
            double sp = units.Sum(x => x.area);
            foreach (var u in res.Unidades) u.AreaComum = sp > 0 ? totalComum * u.AreaPrivativa / sp : 0;
        }

        // Frações ideais.
        if (c.Criterio != FracaoCriterio.Manual)
        {
            double basis = res.Unidades.Sum(u => c.Criterio == FracaoCriterio.AreaPrivativa ? u.AreaPrivativa : u.AreaRealTotal);
            foreach (var u in res.Unidades)
                u.Fracao = basis > 0 ? (c.Criterio == FracaoCriterio.AreaPrivativa ? u.AreaPrivativa : u.AreaRealTotal) / basis : 0;
        }
        else
        {
            foreach (var u in res.Unidades)
                if (u.Fracao <= 0 || u.Fracao > 1) res.Problemas.Add($"{u.Nome}: fração ideal manual inválida ({u.Fracao * 100:0.######}%).");
        }
        if (res.Unidades.Count > 0 && Math.Abs(res.SomaFracoes - 1) > FractionTolerance)
            res.Problemas.Add($"As frações ideais somam {res.SomaFracoes * 100:0.######}% (devem somar 100%).");
        foreach (var u in res.Unidades) u.QuotaTerreno = u.Fracao * areaT;
        return res;
    }
}

// ============================================================================================ servidão

public sealed class ServidaoResult
{
    public ServidaoRecord Record { get; init; } = null!;
    public LotRecord? Faixa { get; init; }
    public LotRecord? Serviente { get; init; }
    public LotRecord? Dominante { get; init; }
    public double Area { get; init; }
    public double Largura { get; init; }
    public double Comprimento { get; init; }
    public string DominanteNome { get; init; } = "";
    public List<string> Problemas { get; } = new();
}

public static class Servidao
{
    /// <summary>
    /// Largura e extensão da faixa: com a largura informada, extensão = área ÷ largura; sem ela, as do retângulo de mesma área e
    /// perímetro (boa aproximação para faixas compridas).
    /// </summary>
    public static (double Largura, double Comprimento) Dimensions(double area, double perimeter, double? largura)
    {
        if (area <= 0) return (largura ?? 0, 0);
        if (largura is double w && w > 0) return (w, area / w);
        double half = perimeter / 2, disc = half * half - 4 * area;
        double len = disc > 0 ? (half + Math.Sqrt(disc)) / 2 : Math.Sqrt(area);
        return (len > 0 ? area / len : 0, len);
    }

    public static ServidaoResult Compute(ProjectContext ctx, ServidaoRecord s)
    {
        var p = ctx.Project;
        var faixa = p.FindLot(s.FaixaLotId);
        var serv = p.FindLot(s.ServienteLotId);
        var dom = p.FindLot(s.DominanteLotId);
        double area = 0, per = 0;
        if (faixa is not null) { try { var r = ctx.Report(faixa); area = r.AreaShown; per = r.PerimeterShown; } catch { } }
        var (w, len) = Dimensions(area, per, s.Largura);
        string domName = dom is not null ? $"{dom.DisplayName}{(string.IsNullOrWhiteSpace(dom.Proprietario) ? "" : $" ({dom.Proprietario.Trim()})")}" : (s.DominanteTexto ?? "").Trim();
        var res = new ServidaoResult { Record = s, Faixa = faixa, Serviente = serv, Dominante = dom, Area = area, Largura = w, Comprimento = len, DominanteNome = domName };
        if (faixa is null) res.Problemas.Add("Escolha a faixa da servidão (lote com uso Servidão desenhado sobre o serviente).");
        else if (faixa.Uso != LotUse.Servidao) res.Problemas.Add($"A faixa {faixa.DisplayName} deveria ter uso \"Servidão\" (para não ser contada como lote).");
        if (serv is null) res.Problemas.Add("Escolha o imóvel serviente (o que suporta a servidão).");
        if (domName.Length == 0) res.Problemas.Add("Informe o imóvel dominante (beneficiado pela servidão).");
        if (serv is not null && dom is not null && serv.Id == dom.Id) res.Problemas.Add("O imóvel dominante não pode ser o próprio serviente.");
        if (faixa is not null && serv is not null)
        {
            try
            {
                var fr = faixa.ToRegion();
                double inter = Overlay.IntersectionArea(fr, serv.ToRegion());
                if (fr.Area - inter > ParcelOperations.AreaTolerance)
                    res.Problemas.Add($"A faixa sai do imóvel serviente em {fr.Area - inter:0.00} m² (a servidão só pode recair sobre ele).");
            }
            catch { }
        }
        if (s.Largura is double lw && lw <= 0) res.Problemas.Add("Largura da faixa inválida.");
        return res;
    }
}

// ============================================================================================ contiguidade e proprietários

public static class Contiguity
{
    /// <summary>Os dois lotes dividem uma divisa (não só um ponto)?</summary>
    public static bool Touch(LotRecord a, LotRecord b, double tol = 0.002)
    {
        Region ra, rb;
        try { ra = a.ToRegion(); rb = b.ToRegion(); } catch { return false; }
        if (!ra.Bounds.Expand(tol).Intersects(rb.Bounds)) return false;
        double shared = 0;
        foreach (var e in ra.Outer.Edges)
        {
            if (rb.AllRings().Any(ring => ring.Edges.Any(f => f.DistanceTo(e.Mid) <= tol))) shared += e.Length;
            if (shared > 0.05) return true;
        }
        foreach (var e in rb.Outer.Edges)
        {
            if (ra.AllRings().Any(ring => ring.Edges.Any(f => f.DistanceTo(e.Mid) <= tol))) shared += e.Length;
            if (shared > 0.05) return true;
        }
        return false;
    }

    /// <summary>Grupos de lotes ligados por divisas comuns (um grupo só = contíguos).</summary>
    public static List<List<LotRecord>> Components(IReadOnlyList<LotRecord> lots)
    {
        var groups = new List<List<LotRecord>>();
        var seen = new HashSet<int>();
        for (int i = 0; i < lots.Count; i++)
        {
            if (!seen.Add(i)) continue;
            var g = new List<LotRecord> { lots[i] };
            var q = new Queue<int>(); q.Enqueue(i);
            while (q.Count > 0)
            {
                int k = q.Dequeue();
                for (int j = 0; j < lots.Count; j++)
                    if (!seen.Contains(j) && Touch(lots[k], lots[j])) { seen.Add(j); g.Add(lots[j]); q.Enqueue(j); }
            }
            groups.Add(g);
        }
        return groups;
    }

    /// <summary>Problemas do remembramento: lotes não contíguos ou de proprietários diferentes.</summary>
    public static List<string> CheckMerge(ParcelProject p, IReadOnlyList<LotRecord> lots)
    {
        var res = new List<string>();
        if (lots.Count < 2) return res;
        var comps = Components(lots);
        if (comps.Count > 1)
            res.Add("Os imóveis não são todos contíguos: " + string.Join(" | ", comps.Select(c => string.Join(", ", c.Select(l => l.DisplayName)))) + ".");
        var owners = lots.Select(l => Norm(p.EffectiveOwner(l))).Distinct().ToList();
        if (owners.Count > 1 || owners.Any(o => o.Length == 0))
            res.Add(owners.Any(o => o.Length == 0)
                ? "Há imóvel sem proprietário informado: o remembramento exige o mesmo proprietário em todos."
                : "Os imóveis têm proprietários diferentes: o remembramento exige o mesmo proprietário (art. 234 da Lei 6.015/73).");
        return res;
    }

    private static string Norm(string s) => string.Join(" ", (s ?? "").Trim().ToUpperInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));
}

// ============================================================================================ reloteamento

public sealed class ReloteamentoLinha
{
    public string Situacao { get; init; } = "";
    public LotRecord? Anterior { get; init; }
    public LotRecord? Novo { get; init; }
    public double? AreaAnterior { get; init; }
    public double? AreaNova { get; init; }
}

public static class Reloteamento
{
    public const string Mantido = "Mantido", Cancelado = "Cancelado", Novo = "Novo", Alterado = "Alterado";

    /// <summary>Compara os lotes da fase base (situação anterior) com os lotes ativos da fase ativa.</summary>
    public static List<ReloteamentoLinha> Compare(ParcelProject p, FaseRecord? baseFase = null)
    {
        var cur = p.Fase;
        baseFase ??= p.FindFase(cur.BaseFaseId) ?? p.Fases.Where(f => f.Numero < cur.Numero).OrderByDescending(f => f.Numero).FirstOrDefault();
        var res = new List<ReloteamentoLinha>();
        if (baseFase is null) return res;
        var olds = ProjectContext.SortLots(p.Lots.Where(l => l.FaseId == baseFase.Id && l.Status == LotStatus.Ativo && !LotUseInfo.IsDeduction(l.Uso))).ToList();
        var news = ProjectContext.SortLots(p.Lots.Where(l => l.FaseId == cur.Id && l.Status == LotStatus.Ativo && !LotUseInfo.IsDeduction(l.Uso))).ToList();
        double A(LotRecord l) { try { return l.ToRegion().Area; } catch { return 0; } }
        var used = new HashSet<string>();
        foreach (var o in olds)
        {
            var copy = news.FirstOrDefault(n => n.OrigemId == o.Id && !used.Contains(n.Id));
            if (copy is not null)
            {
                used.Add(copy.Id);
                double ao = A(o), an = A(copy);
                res.Add(new ReloteamentoLinha { Situacao = Math.Abs(ao - an) <= ParcelOperations.AreaTolerance ? Mantido : Alterado, Anterior = o, Novo = copy, AreaAnterior = ao, AreaNova = an });
            }
            else res.Add(new ReloteamentoLinha { Situacao = Cancelado, Anterior = o, AreaAnterior = A(o) });
        }
        foreach (var n in news.Where(n => !used.Contains(n.Id)))
            res.Add(new ReloteamentoLinha { Situacao = Novo, Novo = n, AreaNova = A(n) });
        return res;
    }
}

// ============================================================================================ validade de documentos

public sealed record ValidityAlert(LotRecord Lot, CertidaoRecord Doc, int DaysLeft)
{
    public bool Expired => DaysLeft < 0;
    public string Text => Expired
        ? $"{Lot.DisplayName}: {Doc.Tipo}{(string.IsNullOrWhiteSpace(Doc.Numero) ? "" : " " + Doc.Numero)} vencido em {Doc.Validade:dd/MM/yyyy}."
        : $"{Lot.DisplayName}: {Doc.Tipo}{(string.IsNullOrWhiteSpace(Doc.Numero) ? "" : " " + Doc.Numero)} vence em {DaysLeft} dia(s) ({Doc.Validade:dd/MM/yyyy}).";
}

public static class Validity
{
    public static List<ValidityAlert> Alerts(ParcelProject p, DateTime today, int warnDays)
    {
        var res = new List<ValidityAlert>();
        foreach (var l in p.Lots.Where(l => l.Status == LotStatus.Ativo))
            foreach (var d in l.Certidoes ?? new())
            {
                if (d.Validade is not DateTime v) continue;
                int days = (int)Math.Floor((v.Date - today.Date).TotalDays);
                if (days < 0 || days <= warnDays) res.Add(new ValidityAlert(l, d, days));
            }
        return res.OrderBy(a => a.DaysLeft).ToList();
    }

    /// <summary>Validade sugerida pela tabela de tipos (null = o documento não tem prazo fixo).</summary>
    public static DateTime? Suggest(string tipo, DateTime? emissao)
    {
        if (emissao is null) return null;
        var t = ProcedureCatalog.DocumentTypes.FirstOrDefault(x => string.Equals(x.Tipo, tipo, StringComparison.OrdinalIgnoreCase));
        return t.Dias is int d ? emissao.Value.Date.AddDays(d) : null;
    }
}
