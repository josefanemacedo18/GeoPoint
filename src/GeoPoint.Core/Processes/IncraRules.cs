using System.Text.RegularExpressions;

namespace GeoPoint.Core.Processes;

/// <summary>
/// Códigos do INCRA para georreferenciamento (Manual Técnico de Limites e Confrontações, 2ª ed., e parâmetros de validação da planilha
/// eletrônica do SIGEF, modelo 1.4): tipos de limite, métodos de posicionamento, tipos de vértice e precisões exigidas.
/// </summary>
public static class IncraRules
{
    public sealed record Code(string Codigo, string Descricao);

    public static IReadOnlyList<Code> LimiteTipos { get; } = new[]
    {
        new Code("LA1", "Cerca"), new Code("LA2", "Muro"), new Code("LA3", "Estrada"), new Code("LA4", "Vala"),
        new Code("LA5", "Canal"), new Code("LA6", "Linha ideal"), new Code("LA7", "Limite artificial não tipificado"),
        new Code("LN1", "Corpo d'água ou curso d'água"), new Code("LN2", "Linha de cumeada"), new Code("LN3", "Grota"),
        new Code("LN4", "Crista de encosta"), new Code("LN5", "Pé de encosta"), new Code("LN6", "Limite natural não tipificado"),
    };

    public static IReadOnlyList<Code> Metodos { get; } = new[]
    {
        new Code("PG1", "GNSS relativo estático"), new Code("PG2", "GNSS relativo estático-rápido"), new Code("PG3", "GNSS relativo semicinemático"),
        new Code("PG4", "GNSS relativo cinemático"), new Code("PG5", "GNSS relativo a partir de códigos"),
        new Code("PG6", "RTK convencional / RTPPP"), new Code("PG7", "RTK em rede"), new Code("PG8", "Differential GPS (DGPS)"), new Code("PG9", "Posicionamento por Ponto Preciso (PPP)"),
        new Code("PT1", "Poligonação"), new Code("PT2", "Triangulação"), new Code("PT3", "Trilateração"),
        new Code("PT4", "Triangulateração"), new Code("PT5", "Irradiação"), new Code("PT6", "Interseção linear"),
        new Code("PT7", "Interseção angular"), new Code("PT8", "Alinhamento"), new Code("PT9", "Estação livre"),
        new Code("PA1", "Paralela"), new Code("PA2", "Interseção de retas"), new Code("PA3", "Projeção técnica"),
        new Code("PS1", "Aerofotogrametria"), new Code("PS2", "Radar aerotransportado"),
        new Code("PS3", "Laser scanner aerotransportado"), new Code("PS4", "Sensores orbitais"),
        new Code("PB1", "Base cartográfica com precisão conhecida"), new Code("PB2", "Base cartográfica sem precisão conhecida"),
    };

    /// <summary>
    /// Combinações aceitas (método, grupo do limite LA/LN, tipo de vértice) e a precisão máxima (m). A ordem é a da planilha do SIGEF:
    /// num vértice entre limites artificial e natural vale a primeira combinação que se aplica. Precisão 0 = sem limite na planilha.
    /// </summary>
    private static readonly (string Met, string Grp, string Tipo, double Max)[] Table = Build();

    private static (string, string, string, double)[] Build()
    {
        var l = new List<(string, string, string, double)>();
        void Std(string m)
        {
            l.Add((m, "LA", "M", 0.5)); l.Add((m, "LN", "M", 0.5)); l.Add((m, "LN", "P", 3.0)); l.Add((m, "LA", "P", 0.5));
        }
        foreach (var m in new[] { "PG1", "PG2", "PG3" }) Std(m);
        l.Add(("PG4", "LN", "P", 3.0)); l.Add(("PG4", "LA", "P", 0.5));
        l.Add(("PG5", "LN", "P", 3.0));
        foreach (var m in new[] { "PG6", "PG7" }) Std(m);
        l.Add(("PG8", "LN", "P", 3.0));
        Std("PG9");
        foreach (var m in new[] { "PT1", "PT2", "PT3", "PT4", "PT5" }) Std(m);
        foreach (var m in new[] { "PT6", "PT7" }) { Std(m); l.Add((m, "LN", "V", 3.0)); l.Add((m, "LA", "V", 0.5)); }
        Std("PT8");
        Std("PT9");   // Manual Técnico 2ª ed. (a planilha modelo 1.4 ainda não lista o PT9)
        foreach (var m in new[] { "PA1", "PA2" }) { l.Add((m, "LN", "V", 3.0)); l.Add((m, "LA", "V", 0.5)); }
        l.Add(("PA3", "LA", "V", 0)); l.Add(("PA3", "LN", "V", 0));
        l.Add(("PB1", "LA", "V", 0.5)); l.Add(("PB1", "LN", "V", 7.5));
        l.Add(("PB2", "LA", "V", 0)); l.Add(("PB2", "LN", "V", 0));
        foreach (var m in new[] { "PS1", "PS2", "PS3", "PS4" }) { l.Add((m, "LN", "V", 7.5)); l.Add((m, "LA", "V", 0.5)); }
        return l.ToArray();
    }

    public static string LimiteLabel(string? c) => LimiteTipos.FirstOrDefault(x => x.Codigo == c) is { } x ? $"{x.Codigo} – {x.Descricao}" : c ?? "";
    public static string MetodoLabel(string? c) => Metodos.FirstOrDefault(x => x.Codigo == c) is { } x ? $"{x.Codigo} – {x.Descricao}" : c ?? "";
    public static bool IsLimite(string? c) => LimiteTipos.Any(x => x.Codigo == c);
    public static bool IsMetodo(string? c) => Metodos.Any(x => x.Codigo == c);

    /// <summary>"LA" ou "LN" (vazio se o código não é de limite).</summary>
    public static string Grupo(string? limite) => IsLimite(limite) ? limite![..2] : "";

    /// <summary>Tipos de vértice que o método admite.</summary>
    public static IReadOnlyList<string> TiposDoMetodo(string metodo) => Table.Where(t => t.Met == metodo).Select(t => t.Tipo).Distinct().ToList();

    /// <summary>
    /// Precisão máxima (m) do vértice pelo método, tipo e grupos dos limites que chegam nele. null = combinação não aceita pelo SIGEF;
    /// 0 = aceita sem limite de precisão.
    /// </summary>
    public static double? PrecisaoMaxima(string metodo, string tipo, IEnumerable<string> grupos)
    {
        var gs = grupos.Where(g => g is "LA" or "LN").Distinct().ToList();
        if (gs.Count == 0) gs = new List<string> { "LA" };
        // Vértice entre limites de grupos diferentes: o método tem de valer para todos, e vale a precisão mais exigente.
        var maxes = new List<double>();
        foreach (var g in gs)
        {
            var row = Table.FirstOrDefault(t => t.Met == metodo && t.Tipo == tipo && t.Grp == g);
            if (row.Met is null) return null;
            maxes.Add(row.Max);
        }
        var limited = maxes.Where(m => m > 0).ToList();
        return limited.Count > 0 ? limited.Min() : 0;
    }

    /// <summary>σP = √(σφ² + σλ²) (precisão posicional horizontal do Manual Técnico).</summary>
    public static double SigmaP(double sigmaE, double sigmaN) => Math.Sqrt(sigmaE * sigmaE + sigmaN * sigmaN);

    private static readonly Regex CodeRx = new(@"^([A-Z0-9]{4})-([MPV])-(\d{1,7})$", RegexOptions.CultureInvariant);

    /// <summary>Código de vértice no padrão do INCRA (CCCC-T-NNNN).</summary>
    public static bool IsValidCode(string? code) => code is not null && CodeRx.IsMatch(code.Trim());

    /// <summary>Tipo do vértice escrito no código (M, P ou V), vazio se o código não segue o padrão.</summary>
    public static string TipoDoCodigo(string? code)
    {
        var m = code is null ? null : CodeRx.Match(code.Trim());
        return m is { Success: true } ? m.Groups[2].Value : "";
    }

    public static string MakeCode(string credenciado, string tipo, int seq) =>
        $"{(credenciado ?? "").Trim().ToUpperInvariant()}-{tipo}-{seq.ToString("0000", System.Globalization.CultureInfo.InvariantCulture)}";

    /// <summary>Código do credenciado válido (4 letras/algarismos).</summary>
    public static bool IsValidCredenciado(string? c) => c is not null && Regex.IsMatch(c.Trim().ToUpperInvariant(), "^[A-Z0-9]{4}$");

    /// <summary>Próximo número livre de cada tipo para o credenciado, pelos códigos já usados.</summary>
    public static int NextSequence(IEnumerable<string> usedCodes, string credenciado, string tipo)
    {
        int max = 0;
        string prefix = $"{(credenciado ?? "").Trim().ToUpperInvariant()}-{tipo}-";
        foreach (var c in usedCodes)
        {
            var s = (c ?? "").Trim();
            if (s.StartsWith(prefix, StringComparison.Ordinal) && int.TryParse(s[prefix.Length..], out int k)) max = Math.Max(max, k);
        }
        return max + 1;
    }

    /// <summary>Precisão máxima por grupo para textos ("0,50 m em limites artificiais").</summary>
    public const double ArtificialMax = 0.5, NaturalMax = 3.0, InacessivelMax = 7.5;
}
