using System.Text.RegularExpressions;
using GeoPoint.Core.Geodesy;
using GeoPoint.Core.Model;
using GeoPoint.Core.Settings;

namespace GeoPoint.Core.Calc;

/// <summary>
/// Em que plano saem as distâncias, os azimutes e a área. As mesmas coordenadas dão números diferentes em cada plano: no plano UTM
/// a distância inclui o fator de escala da projeção (até ±0,1% no Brasil) e o azimute é de quadrícula (difere do verdadeiro pela
/// convergência dos meridianos).
/// </summary>
public enum MeasureBasis
{
    /// <summary>Terreno: plano topográfico local / SGL (SIGEF, levantamento topográfico) – distância horizontal e azimute verdadeiro.</summary>
    Terreno = 0,
    /// <summary>Plano UTM: distância e azimute calculados direto das coordenadas UTM (cartório, prefeitura, planilhas, CAD em UTM).</summary>
    PlanoUtm = 1,
    /// <summary>Elipsoide: distância e azimute geodésicos (problema geodésico inverso).</summary>
    Elipsoide = 2,
}

/// <summary>Base das medidas: tipos, nomes, detecção no documento e aplicação no projeto.</summary>
public static class MeasureBases
{
    public static (AzimuthType Az, DistanceType Dist, AreaType Area) Types(MeasureBasis b) => b switch
    {
        MeasureBasis.PlanoUtm => (AzimuthType.GridUtm, DistanceType.GridUtm, AreaType.Utm),
        MeasureBasis.Elipsoide => (AzimuthType.Geodesic, DistanceType.Geodesic, AreaType.Local),
        _ => (AzimuthType.TrueLocal, DistanceType.Horizontal, AreaType.Local),
    };

    /// <summary>A base que corresponde aos tipos (null = combinação própria).</summary>
    public static MeasureBasis? Of(AzimuthType az, DistanceType d, AreaType a)
    {
        foreach (var b in Enum.GetValues<MeasureBasis>())
        {
            var t = Types(b);
            if (t.Az == az && t.Dist == d && (t.Area == a || a == AreaType.Both)) return b;
        }
        return null;
    }

    public static MeasureBasis? Of(MeasureRecord m) => Of(m.Azimute, m.Distancia, m.Area);

    public static string Name(MeasureBasis b) => b switch
    {
        MeasureBasis.PlanoUtm => "plano UTM (distâncias e azimutes calculados das coordenadas UTM)",
        MeasureBasis.Elipsoide => "elipsoide (distâncias e azimutes geodésicos)",
        _ => "terreno (plano topográfico local / SGL – distância horizontal e azimute verdadeiro)",
    };

    public static string ShortName(MeasureBasis b) => b switch
    {
        MeasureBasis.PlanoUtm => "Plano UTM",
        MeasureBasis.Elipsoide => "Elipsoide",
        _ => "Terreno / SGL",
    };

    /// <summary>Grava a base no projeto (e o fuso UTM, quando informado).</summary>
    public static void Apply(ParcelProject p, MeasureBasis b, string origem, int zone = 0, bool south = true)
    {
        var (az, d, a) = Types(b);
        p.Medidas ??= new MeasureRecord();
        p.Medidas.Definida = true;
        p.Medidas.Azimute = az;
        p.Medidas.Distancia = d;
        p.Medidas.Area = a;
        p.Medidas.Origem = origem;
        p.Medidas.DefinidaEm = DateTime.Now;
        if (zone is >= 1 and <= 60) { p.Medidas.FusoUtm = zone; p.Medidas.FusoSul = south; }
    }

    private static readonly Regex UtmCalc = new(
        @"(azimutes?|dist[âa]ncias?|[áa]reas?|per[íi]metros?)[^.;]{0,160}?(calculad|obtid|determinad|referenciad)[^.;]{0,80}?(plano\s+(de\s+proje[çc][ãa]o\s+)?(cartogr[áa]fic[oa]\s+)?U\.?T\.?M|proje[çc][ãa]o\s+U\.?T\.?M)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex GridAz = new(@"azimutes?\s+(s[ãa]o\s+)?(planos?|de\s+quadr[íi]cula)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex SglCalc = new(
        @"(calculad|obtid|determinad)[^.;]{0,100}?(\bSGL\b|sistema\s+geod[ée]sico\s+local|plano\s+topogr[áa]fico\s+local|\bPTL\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex GeoCalc = new(
        @"(dist[âa]ncias?|azimutes?)\s+(s[ãa]o\s+)?geod[ée]sic[oa]s?[^.;]{0,60}?elips[óo]ide|calculad[oa]s?\s+sobre\s+o\s+elips[óo]ide",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Base declarada no texto do documento ("…calculados no plano de projeção UTM", "…calculados no SGL", "azimutes planos").
    /// Null = o texto não diz.
    /// </summary>
    public static (MeasureBasis Basis, string Phrase)? FromText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        string t = Regex.Replace(text, @"\s+", " ");
        if (SglCalc.Match(t) is { Success: true } m1) return (MeasureBasis.Terreno, m1.Value.Trim());
        if (UtmCalc.Match(t) is { Success: true } m2) return (MeasureBasis.PlanoUtm, m2.Value.Trim());
        if (GeoCalc.Match(t) is { Success: true } m3) return (MeasureBasis.Elipsoide, m3.Value.Trim());
        if (GridAz.Match(t) is { Success: true } m4) return (MeasureBasis.PlanoUtm, m4.Value.Trim());
        return null;
    }

    /// <summary>
    /// Base das distâncias (e azimutes) escritas no documento, pela conferência trecho a trecho com as coordenadas: em cada trecho
    /// vota a base cuja distância (ou azimute) fica mais perto do valor escrito, quando a diferença entre as bases é maior que o
    /// arredondamento. Precisa de maioria clara. Null = o documento não permite saber (lote pequeno, perto do meridiano central…).
    /// </summary>
    public static (MeasureBasis Basis, int Votes, int Total)? FromCheck(PerimeterResult res)
    {
        int utm = 0, ground = 0;
        foreach (var s in res.Segments)
        {
            if (s.Stated is not { } st || s.GridDistance is not double gd) continue;
            if (!double.IsNaN(st.Distance) && st.Distance > 0)
            {
                double gap = Math.Abs(gd - s.Distance);
                double step = Math.Max(Documents.WrittenPrecision.DistanceStepOf(st), 0.01);
                if (gap > step * 0.75)
                {
                    double dU = Math.Abs(st.Distance - gd), dT = Math.Abs(st.Distance - s.Distance);
                    if (dU < dT && dU <= gap / 2) utm++;
                    else if (dT < dU && dT <= gap / 2) ground++;
                }
            }
            if (!double.IsNaN(st.AzimuthDeg) && s.GridAzimuth is double ga)
            {
                double gap = PerimeterText.AngleDiff(ga, s.Azimuth);
                double step = Math.Max(Documents.WrittenPrecision.AzimuthStepOf(st), 1.0 / 3600);
                if (gap > step * 0.75)
                {
                    double dU = PerimeterText.AngleDiff(st.AzimuthDeg, ga), dT = PerimeterText.AngleDiff(st.AzimuthDeg, s.Azimuth);
                    if (dU < dT && dU <= gap / 2) utm++;
                    else if (dT < dU && dT <= gap / 2) ground++;
                }
            }
        }
        int total = utm + ground;
        if (total == 0) return null;
        if (utm >= 2 * Math.Max(1, ground) && utm >= Math.Min(2, total)) return (MeasureBasis.PlanoUtm, utm, total);
        if (ground >= 2 * Math.Max(1, utm) && ground >= Math.Min(2, total)) return (MeasureBasis.Terreno, ground, total);
        return null;
    }
}

/// <summary>Fatores do lugar: escala da projeção UTM, convergência dos meridianos e redução da altitude ao elipsoide.</summary>
public readonly record struct LocalFactors(double K, double ConvergenceDeg, double HeightFactor, UtmZone Zone)
{
    /// <summary>Quanto vale 1 m do plano UTM no terreno (terreno = UTM × este fator).</summary>
    public double GroundPerGrid => 1 / (K * HeightFactor);

    /// <summary>Fatores num ponto (coordenada SIRGAS 2000; a altura é a do plano do terreno).</summary>
    public static LocalFactors At(GeodeticCoord g, UtmZone zone)
    {
        var tm = zone.Projection(Ellipsoid.GRS80);
        var p = tm.Forward(g.LatDeg, g.LonDeg);
        double r = Ellipsoid.GRS80.GaussianRadius(g.LatRad);
        return new LocalFactors(p.Scale, p.ConvergenceDeg, r / (r + g.Height), zone);
    }

    /// <summary>
    /// Azimutes e distâncias do plano UTM → os do terreno (os do desenho): azimute verdadeiro = azimute de quadrícula + convergência;
    /// distância do terreno = distância UTM ÷ (fator de escala × fator de altitude).
    /// </summary>
    public List<Course> GridToGround(IEnumerable<Course> grid)
    {
        double f = GroundPerGrid, c = ConvergenceDeg;
        return grid.Select(x => new Course
        {
            AzimuthDeg = double.IsNaN(x.AzimuthDeg) ? x.AzimuthDeg : ((x.AzimuthDeg + c) % 360 + 360) % 360,
            Distance = x.Distance * f, Radius = x.Radius * f, ArcToRight = x.ArcToRight, Source = x.Source,
            AzimuthStep = x.AzimuthStep, DistanceStep = x.DistanceStep,
        }).ToList();
    }
}

/// <summary>Resumo de precisão do projeto: fuso, fatores do lugar e quanto as bases diferem.</summary>
public static class PrecisionReport
{
    public static List<string> Describe(ProjectContext ctx)
    {
        var res = new List<string>();
        var p = ctx.Project;
        var m = p.Medidas ?? new MeasureRecord();
        var basis = MeasureBases.Of(ctx.AzType, ctx.DistType, ctx.AreaKind);
        res.Add("Base das medidas do projeto: " + (basis is { } b ? MeasureBases.Name(b) : "combinação própria (Configurações do memorial)") +
                (m.Definida && m.Origem.Length > 0 ? $" – {m.Origem}." : m.Definida ? "." : " – ainda não definida pelo documento (padrão: terreno)."));
        if (!ctx.Coords.HasGeoreference)
        {
            res.Add("O projeto não tem ponto de referência: sem ele não há coordenadas, fator de escala nem convergência.");
            return res;
        }
        var zone = ctx.Coords.AutoZone!.Value;
        var f = LocalFactors.At(ctx.Coords.Origin, zone);
        res.Add($"Fuso UTM: {zone.Number} {(zone.South ? "Sul" : "Norte")}" + (m.FusoUtm > 0 ? " (fixado pelo documento das coordenadas)." : " (pelo ponto de referência)."));
        res.Add($"Fator de escala UTM no local: {f.K:0.000000}; convergência dos meridianos: {AngleText.FormatDms(Math.Abs(f.ConvergenceDeg), 1)} " +
                $"({(f.ConvergenceDeg >= 0 ? "azimute verdadeiro = azimute de quadrícula + convergência" : "azimute verdadeiro = azimute de quadrícula − convergência")}).");
        double per100 = 100 / f.GroundPerGrid;
        res.Add($"100,000 m no terreno = {per100.ToString("0.000", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"))} m no plano UTM " +
                $"(diferença de {Math.Abs(per100 - 100) * 10:0.0} mm a cada 100 m). Altitude do plano: {ctx.Coords.Origin.Height:0} m.");
        if (Math.Abs(ctx.Coords.Origin.Height) < 1e-9)
            res.Add("A altitude do ponto de referência está 0: no terreno as distâncias ficam reduzidas ao nível do elipsoide (cerca de 1,6 mm a menos a cada 100 m para cada 100 m de altitude). Informe a altitude em Definir Referência.");
        if (UtmZone.FromLonLat(ctx.Coords.Origin.LonDeg, ctx.Coords.Origin.LatDeg).Number != zone.Number)
            res.Add($"O imóvel fica fora do fuso {zone.Number} (fuso estendido do documento): o fator de escala é maior que o normal – é por isso que confirmar a base das medidas importa.");
        return res;
    }
}
