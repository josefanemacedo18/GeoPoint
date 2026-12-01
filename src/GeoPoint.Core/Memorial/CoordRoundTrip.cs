using GeoPoint.Core.Calc;
using GeoPoint.Core.Geodesy;

namespace GeoPoint.Core.Memorial;

/// <summary>
/// Conferência de ida e volta do texto das coordenadas: cada coordenada escrita (como sai na prancha e no memorial) é lida de volta
/// e tem de cair no mesmo ponto, dentro da metade da última casa escrita. Garante que o texto colado no Google Earth é o vértice.
/// </summary>
public static class CoordRoundTrip
{
    /// <summary>Problemas encontrados (vazio = todos os textos voltam ao ponto).</summary>
    public static List<string> Check(ProjectContext ctx, ValueFormatter fmt, CrsDef def, IEnumerable<LotReport> reports)
    {
        var res = new List<string>();
        if (!ctx.Coords.HasGeoreference || def.Kind is not (CrsKind.Geographic or CrsKind.Utm)) return res;
        foreach (var r in reports)
            foreach (var v in r.Vertices)
            {
                var c = ctx.Coords.ToCrs(v.Internal, def);
                if (c is not { } cc) continue;
                string? err = CheckOne(fmt, def, cc);
                if (err is not null) res.Add($"{r.Lot.DisplayName}, vértice {v.Name}: {err}");
            }
        return res;
    }

    /// <summary>Confere um ponto; null = o texto volta ao ponto.</summary>
    public static string? CheckOne(ValueFormatter fmt, CrsDef def, CrsCoord c)
    {
        var (a, b) = fmt.Columns(c, def);
        if (def.Kind == CrsKind.Geographic)
        {
            var f = fmt.GeoFormat;
            int dec = fmt.F.DecimalsOf(f);
            double unit = Math.Pow(10, -dec) * (f == CoordFormat.GrausMinutosSegundos ? 1 / 3600.0 : f == CoordFormat.GrausMinutosDecimais ? 1 / 60.0 : 1);
            double tol = unit / 2 + 1e-11;
            if (!GeoText.TryParseAngle(a, out double lat) || !GeoText.TryParseAngle(b, out double lon))
                return $"o texto \"{a}\" / \"{b}\" não pôde ser lido de volta.";
            if (Math.Abs(lat - c.Lat) > tol || Math.Abs(lon - c.Lon) > tol)
                return $"o texto \"{a}\" / \"{b}\" não volta ao ponto calculado.";
            return null;
        }
        if (fmt.UseMgrs)
        {
            if (!GeoText.TryParseMgrs(a, out int zone, out _, out double e, out double n))
                return $"o MGRS \"{a}\" não pôde ser lido de volta.";
            double de = c.East - e, dn = c.North - n;
            if (zone != c.UtmZoneNumber || de < -1e-6 || de >= 1 || dn < -1e-6 || dn >= 1)
                return $"o MGRS \"{a}\" não volta ao ponto calculado.";
            return null;
        }
        {
            double tol = Math.Pow(10, -fmt.F.UtmDecimals) / 2 + 1e-6;
            if (!GeoText.TryParseUtmValue(a, out double e) || !GeoText.TryParseUtmValue(b, out double n))
                return $"o texto \"{a}\" / \"{b}\" não pôde ser lido de volta.";
            if (Math.Abs(e - c.East) > tol || Math.Abs(n - c.North) > tol || !b.EndsWith(c.UtmSouth ? "S" : "N", StringComparison.Ordinal))
                return $"o texto \"{a}\" / \"{b}\" não volta ao ponto calculado.";
            return null;
        }
    }
}
