using System.Globalization;
using System.Text.RegularExpressions;

namespace GeoPoint.Core.Geodesy;

/// <summary>Formatos de coordenadas do Google Earth (Ferramentas › Opções › Mostrar lat/long).</summary>
public enum CoordFormat
{
    /// <summary>Graus decimais: -6.455193°</summary>
    GrausDecimais,
    /// <summary>Graus, minutos, segundos: 6°27'18.69"S (padrão).</summary>
    GrausMinutosSegundos,
    /// <summary>Graus, minutos decimais: 6° 27.312'S</summary>
    GrausMinutosDecimais,
    /// <summary>Universal Transversa de Mercator: zona 23 M, 235247.00 m E, 9285855.00 m S.</summary>
    Utm,
    /// <summary>Sistema Militar de Referência da Grade: 23MKN3524785855.</summary>
    Mgrs,
}

/// <summary>
/// Texto das coordenadas exatamente como o Google Earth mostra (e aceita ao colar na busca): ponto como separador decimal, sem
/// separador de milhar, hemisfério com letra. Toda coordenada de prancha, memorial, planilha e KML passa por aqui – o mesmo ponto
/// sai com o mesmo texto em todos os documentos.
/// </summary>
public static class GeoText
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Casas decimais padrão de cada formato (as do Google Earth).</summary>
    public static int DefaultDecimals(CoordFormat f) => f switch
    {
        CoordFormat.GrausDecimais => 6,
        CoordFormat.GrausMinutosSegundos => 2,
        CoordFormat.GrausMinutosDecimais => 3,
        CoordFormat.Utm => 2,
        _ => 0,
    };

    public static string Label(CoordFormat f) => f switch
    {
        CoordFormat.GrausDecimais => "Graus decimais",
        CoordFormat.GrausMinutosSegundos => "Graus, minutos, segundos",
        CoordFormat.GrausMinutosDecimais => "Graus, minutos decimais",
        CoordFormat.Utm => "Universal Transversa de Mercator (UTM)",
        _ => "Sistema Militar de Referência da Grade (MGRS)",
    };

    public static bool IsGeographic(CoordFormat f) => f is CoordFormat.GrausDecimais or CoordFormat.GrausMinutosSegundos or CoordFormat.GrausMinutosDecimais;

    /// <summary>Latitude no formato geográfico (UTM/MGRS caem em graus, minutos, segundos).</summary>
    public static string Lat(double deg, CoordFormat f, int decimals) => Geo(deg, f, decimals, deg < 0 ? "S" : "N");

    /// <summary>Longitude no formato geográfico; oeste como "O" (Google Earth em português) ou "W".</summary>
    public static string Lon(double deg, CoordFormat f, int decimals, bool westAsO = true) => Geo(deg, f, decimals, deg < 0 ? (westAsO ? "O" : "W") : "E");

    private static string Geo(double deg, CoordFormat f, int decimals, string hemi)
    {
        decimals = Math.Clamp(decimals, 0, 10);
        if (!IsGeographic(f)) f = CoordFormat.GrausMinutosSegundos;
        switch (f)
        {
            case CoordFormat.GrausDecimais:
            {
                double r = Math.Round(deg, decimals, MidpointRounding.AwayFromZero);
                if (r == 0) r = 0; // sem "-0"
                return r.ToString("0." + new string('0', decimals), Inv).TrimEnd('.') + "°";
            }
            case CoordFormat.GrausMinutosDecimais:
            {
                double totalMin = Math.Round(Math.Abs(deg) * 60.0, decimals, MidpointRounding.AwayFromZero);
                int d = (int)Math.Floor(totalMin / 60.0 + 1e-12);
                double m = Math.Round(totalMin - d * 60.0, decimals, MidpointRounding.AwayFromZero);
                if (m < 0) m = 0;
                if (m >= 60) { m -= 60; d++; }
                return $"{d}° {m.ToString(Fixed(decimals), Inv)}'{hemi}";
            }
            default:
            {
                var (d, m, s) = AngleText.ToDms(Math.Abs(deg), decimals);
                return $"{d}°{m:00}'{s.ToString("00" + (decimals > 0 ? "." + new string('0', decimals) : ""), Inv)}\"{hemi}";
            }
        }
    }

    private static string Fixed(int decimals) => decimals > 0 ? "0." + new string('0', decimals) : "0";

    /// <summary>Zona UTM com a letra da faixa de latitude: "23 M".</summary>
    public static string UtmZone(int zone, double latDeg) => $"{zone} {Geodesy.UtmZone.LatitudeBand(latDeg)}";

    /// <summary>Este UTM: "235247.00 m E".</summary>
    public static string UtmEast(double e, int decimals) => Math.Round(e, Math.Clamp(decimals, 0, 6), MidpointRounding.AwayFromZero).ToString(Fixed(Math.Clamp(decimals, 0, 6)), Inv) + " m E";

    /// <summary>Norte UTM com o hemisfério: "9285855.00 m S".</summary>
    public static string UtmNorth(double n, bool south, int decimals) => Math.Round(n, Math.Clamp(decimals, 0, 6), MidpointRounding.AwayFromZero).ToString(Fixed(Math.Clamp(decimals, 0, 6)), Inv) + (south ? " m S" : " m N");

    private const string RowLetters = "ABCDEFGHJKLMNPQRSTUV";
    private static readonly string[] ColLetters = { "ABCDEFGH", "JKLMNPQR", "STUVWXYZ" };

    /// <summary>
    /// MGRS com precisão de 1 m (padrão AA, de SIRGAS 2000/WGS 84): zona, faixa, quadrícula de 100 km e 5+5 dígitos truncados,
    /// ex.: "23MKN3524785855". <paramref name="northing"/> é o norte UTM com o falso norte do hemisfério.
    /// </summary>
    public static string Mgrs(int zone, double latDeg, double easting, double northing)
    {
        char band = Geodesy.UtmZone.LatitudeBand(latDeg);
        long e = (long)Math.Floor(easting + 1e-6), n = (long)Math.Floor(northing + 1e-6);
        int col = (int)(e / 100000);
        if (col < 1 || col > 8) throw new ArgumentOutOfRangeException(nameof(easting), "Este fora da zona UTM.");
        char c = ColLetters[(zone - 1) % 3][col - 1];
        int row = (int)(n / 100000 % 20);
        char r = RowLetters[(row + (zone % 2 == 0 ? 5 : 0)) % 20];
        return $"{zone}{band}{c}{r}{e % 100000:00000}{n % 100000:00000}";
    }

    // ---------------------------------------------------------------- leitura (conferência de ida e volta)

    private static readonly Regex DdRx = new(@"^\s*(-?\d{1,3}(?:\.\d+)?)\s*°?\s*([NSEWOL])?\s*$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly Regex DmsRx = new(@"^\s*(\d{1,3})\s*°\s*(\d{1,2})\s*'\s*(\d{1,2}(?:\.\d+)?)\s*""\s*([NSEWOL])\s*$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly Regex DmmRx = new(@"^\s*(\d{1,3})\s*°\s*(\d{1,2}(?:\.\d+)?)\s*'\s*([NSEWOL])\s*$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    /// <summary>Lê uma latitude ou longitude escrita num dos três formatos geográficos do Google Earth (graus com sinal).</summary>
    public static bool TryParseAngle(string text, out double deg)
    {
        deg = double.NaN;
        if (string.IsNullOrWhiteSpace(text)) return false;
        Match m;
        double sign = 1;
        if ((m = DmsRx.Match(text)).Success)
        {
            deg = int.Parse(m.Groups[1].Value, Inv) + int.Parse(m.Groups[2].Value, Inv) / 60.0 + double.Parse(m.Groups[3].Value, Inv) / 3600.0;
            sign = Negative(m.Groups[4].Value) ? -1 : 1;
        }
        else if ((m = DmmRx.Match(text)).Success)
        {
            deg = int.Parse(m.Groups[1].Value, Inv) + double.Parse(m.Groups[2].Value, Inv) / 60.0;
            sign = Negative(m.Groups[3].Value) ? -1 : 1;
        }
        else if ((m = DdRx.Match(text)).Success)
        {
            deg = double.Parse(m.Groups[1].Value, Inv);
            if (m.Groups[2].Success && Negative(m.Groups[2].Value)) sign = -1;
        }
        else return false;
        deg *= sign;
        return true;
    }

    private static bool Negative(string hemi) => hemi.ToUpperInvariant() is "S" or "W" or "O";

    private static readonly Regex UtmValRx = new(@"^\s*(\d+(?:\.\d+)?)\s*m\s*([ENS])\s*$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    /// <summary>Lê "235247.00 m E" ou "9285855.00 m S".</summary>
    public static bool TryParseUtmValue(string text, out double value)
    {
        value = double.NaN;
        var m = UtmValRx.Match(text ?? "");
        if (!m.Success) return false;
        value = double.Parse(m.Groups[1].Value, Inv);
        return true;
    }

    private static readonly Regex MgrsRx = new(@"^\s*(\d{1,2})([C-HJ-NP-X])([A-HJ-NP-Z])([A-HJ-NP-V])(\d{5})(\d{5})\s*$", RegexOptions.CultureInvariant);

    /// <summary>Lê um MGRS de 1 m: zona, faixa, este e norte UTM (o norte resolvido pela faixa de latitude).</summary>
    public static bool TryParseMgrs(string text, out int zone, out char band, out double easting, out double northing)
    {
        zone = 0; band = ' '; easting = northing = double.NaN;
        var m = MgrsRx.Match(text ?? "");
        if (!m.Success) return false;
        zone = int.Parse(m.Groups[1].Value, Inv);
        band = m.Groups[2].Value[0];
        int col = ColLetters[(zone - 1) % 3].IndexOf(m.Groups[3].Value[0]) + 1;
        int rowIdx = RowLetters.IndexOf(m.Groups[4].Value[0]);
        if (col < 1 || rowIdx < 0) return false;
        int row = ((rowIdx - (zone % 2 == 0 ? 5 : 0)) % 20 + 20) % 20;
        easting = col * 100000 + int.Parse(m.Groups[5].Value, Inv);
        // Norte aproximado do meio da faixa de latitude: escolhe o ciclo de 2 000 km que cai nele.
        const string bands = "CDEFGHJKLMNPQRSTUVWX";
        double latMid = -80 + bands.IndexOf(band) * 8 + 4;
        double approx = latMid * 110_900 + (latMid < 0 ? 10_000_000 : 0);
        double baseN = row * 100000 + int.Parse(m.Groups[6].Value, Inv);
        double k = Math.Round((approx - baseN) / 2_000_000);
        northing = baseN + k * 2_000_000;
        return true;
    }
}
