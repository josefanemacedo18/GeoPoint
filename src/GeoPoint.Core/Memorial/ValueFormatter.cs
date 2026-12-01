using GeoPoint.Core.Calc;
using GeoPoint.Core.Geodesy;
using GeoPoint.Core.Settings;

namespace GeoPoint.Core.Memorial;

/// <summary>Formatação de valores para memorial, tabelas e anotações.</summary>
public sealed class ValueFormatter
{
    public ValueFormatter(FormatSettings f) { F = f; }

    public FormatSettings F { get; }

    public string Number(double v, int decimals) => AngleText.FormatNumber(v, decimals, F.ThousandsSeparator);

    public string Distance(double m) => AngleText.FormatNumber(m, F.DistanceDecimals, F.ThousandsSeparator) + " m";
    public string DistanceValue(double m) => AngleText.FormatNumber(m, F.DistanceDecimals, F.ThousandsSeparator);

    public string Area(double m2)
    {
        string sq = AngleText.FormatNumber(m2, F.AreaDecimals, true) + " m²";
        string ha = AngleText.FormatNumber(m2 / 10000.0, F.HectareDecimals, true) + " ha";
        return F.AreaUnit switch
        {
            AreaUnit.Hectares => ha,
            AreaUnit.Both => $"{sq} ({ha})",
            _ => sq,
        };
    }

    public string AreaM2(double m2) => AngleText.FormatNumber(m2, F.AreaDecimals, true) + " m²";
    public string AreaHa(double m2) => AngleText.FormatNumber(m2 / 10000.0, F.HectareDecimals, true) + " ha";

    public string Angle(double azDeg) => F.AngleStyle == AngleStyle.Rumo
        ? AngleText.FormatBearing(azDeg, F.AzimuthSecondsDecimals, F.WestAsO)
        : AngleText.FormatDms(azDeg, F.AzimuthSecondsDecimals, AngleKind.Azimuth);

    public string AngleWord => F.AngleStyle == AngleStyle.Rumo ? "rumo" : "azimute";

    public string DirectionPhrase(double azDeg) => $"{AngleWord} de {Angle(azDeg)}";

    /// <summary>Formato das coordenadas geográficas: o escolhido, ou graus/minutos/segundos quando o escolhido é UTM/MGRS.</summary>
    public CoordFormat GeoFormat => GeoText.IsGeographic(F.CoordFormat) ? F.CoordFormat : CoordFormat.GrausMinutosSegundos;

    /// <summary>Latitude como o Google Earth mostra (ex.: 6°27'18.69"S).</summary>
    public string Lat(double deg) => GeoText.Lat(deg, GeoFormat, F.DecimalsOf(GeoFormat));

    /// <summary>Longitude como o Google Earth mostra (ex.: 47°23'37.19"O).</summary>
    public string Lon(double deg) => GeoText.Lon(deg, GeoFormat, F.DecimalsOf(GeoFormat), F.WestAsO);

    /// <summary>Coordenada plana dos sistemas locais (PTL, TM, local do projeto), no padrão brasileiro.</summary>
    public string Plane(double v) => AngleText.FormatNumber(v, F.PlaneCoordDecimals, F.ThousandsSeparator);

    /// <summary>MGRS em vez de este/norte nas coordenadas UTM.</summary>
    public bool UseMgrs => F.CoordFormat == CoordFormat.Mgrs;

    /// <summary>Este UTM como o Google Earth mostra: "235247.00 m E".</summary>
    public string UtmEast(CrsCoord c) => GeoText.UtmEast(c.East, F.UtmDecimals);

    /// <summary>Norte UTM com o hemisfério: "9285855.00 m S".</summary>
    public string UtmNorth(CrsCoord c) => GeoText.UtmNorth(c.North, c.UtmSouth, F.UtmDecimals);

    /// <summary>MGRS (1 m) do ponto, ou "" se faltar a zona.</summary>
    public string Mgrs(CrsCoord c) => c.UtmZoneNumber > 0 && !double.IsNaN(c.GeoLat) ? GeoText.Mgrs(c.UtmZoneNumber, c.GeoLat, c.East, c.North) : "";

    /// <summary>Zona UTM com a letra da faixa: "23 M".</summary>
    public string UtmZoneLabel(CrsCoord c) => c.UtmZoneNumber > 0 && !double.IsNaN(c.GeoLat) ? GeoText.UtmZone(c.UtmZoneNumber, c.GeoLat) : c.ZoneLabel;

    /// <summary>Títulos das duas colunas de coordenadas ("" na segunda: uma coluna só, o MGRS).</summary>
    public (string A, string B) ColumnTitles(CrsDef def) => def.Kind switch
    {
        CrsKind.Geographic => ("Latitude", "Longitude"),
        CrsKind.LocalTopographic => ("X (m)", "Y (m)"),
        CrsKind.Utm when UseMgrs => ("MGRS", ""),
        CrsKind.Utm => ("Este (E)", "Norte (N)"),
        _ => ("E (m)", "N (m)"),
    };

    public (string A, string B) Columns(CrsCoord c, CrsDef def) => def.Kind switch
    {
        CrsKind.Geographic => (Lat(c.Lat), Lon(c.Lon)),
        CrsKind.Utm when UseMgrs => (Mgrs(c), ""),
        CrsKind.Utm => (UtmEast(c), UtmNorth(c)),
        _ => (Plane(c.East), Plane(c.North)),
    };

    /// <summary>Texto da coordenada para a descrição perimétrica.</summary>
    public string CoordText(CrsCoord c, CrsDef def) => def.Kind switch
    {
        CrsKind.Geographic => $"latitude {Lat(c.Lat)} e longitude {Lon(c.Lon)}",
        CrsKind.LocalTopographic => $"X {Plane(c.East)} m e Y {Plane(c.North)} m",
        CrsKind.Utm when UseMgrs => $"MGRS {Mgrs(c)}",
        CrsKind.Utm => $"{UtmEast(c)} e {UtmNorth(c)}",
        _ => $"E {Plane(c.East)} m e N {Plane(c.North)} m",
    };

    public string ZoneText(UtmZone z, double latDeg) => F.ZoneStyle == ZoneLabelStyle.ZonaLetra
        ? $"zona {z.Number}{UtmZone.LatitudeBand(latDeg)}"
        : $"fuso {z.Number}, hemisfério {(z.South ? "Sul" : "Norte")}";

    public static string CentralMeridianText(double cmDeg) =>
        $"{Math.Abs(cmDeg).ToString("0.##", AngleText.PtBr)}° {(cmDeg < 0 ? "WGr" : "EGr")}";

    public static string DateLong(DateTime d) =>
        $"{d.Day:00} de {AngleText.PtBr.DateTimeFormat.GetMonthName(d.Month).ToLowerInvariant()} de {d.Year}";
}
