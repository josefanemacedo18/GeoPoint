namespace GeoPoint.Core.Memorial;

/// <summary>
/// Números por extenso em português, como nos documentos de cartório ("trezentos e sessenta metros quadrados e cinquenta
/// decímetros quadrados").
/// </summary>
public static class Extenso
{
    private static readonly string[] Units =
    {
        "zero", "um", "dois", "três", "quatro", "cinco", "seis", "sete", "oito", "nove", "dez", "onze", "doze", "treze", "quatorze",
        "quinze", "dezesseis", "dezessete", "dezoito", "dezenove",
    };
    private static readonly string[] Tens = { "", "", "vinte", "trinta", "quarenta", "cinquenta", "sessenta", "setenta", "oitenta", "noventa" };
    private static readonly string[] Hundreds =
    {
        "", "cento", "duzentos", "trezentos", "quatrocentos", "quinhentos", "seiscentos", "setecentos", "oitocentos", "novecentos",
    };

    /// <summary>Número inteiro (masculino) por extenso: 1.250 → "mil duzentos e cinquenta".</summary>
    public static string Integer(long n)
    {
        if (n < 0) return "menos " + Integer(-n);
        if (n == 0) return "zero";
        var groups = new List<(int Value, int Scale)>();
        for (int scale = 0; n > 0; scale++, n /= 1000) groups.Add(((int)(n % 1000), scale));
        groups.Reverse();
        var parts = new List<(string Text, int Value)>();
        foreach (var (v, scale) in groups)
        {
            if (v == 0) continue;
            parts.Add((scale switch
            {
                0 => Below1000(v),
                1 => v == 1 ? "mil" : Below1000(v) + " mil",
                2 => v == 1 ? "um milhão" : Below1000(v) + " milhões",
                3 => v == 1 ? "um bilhão" : Below1000(v) + " bilhões",
                _ => Below1000(v) + " trilhões",
            }, v));
        }
        // O último grupo leva "e" quando é menor que cem ou centena exata (mil e cem; mil e vinte; mil duzentos e cinquenta).
        var sb = new System.Text.StringBuilder(parts[0].Text);
        for (int i = 1; i < parts.Count; i++)
        {
            bool last = i == parts.Count - 1;
            int v = parts[i].Value;
            sb.Append(last && (v < 100 || v % 100 == 0) ? " e " : " ").Append(parts[i].Text);
        }
        return sb.ToString();
    }

    private static string Below1000(int n)
    {
        if (n == 100) return "cem";
        var res = new List<string>();
        if (n >= 100) { res.Add(Hundreds[n / 100]); n %= 100; }
        if (n > 0)
        {
            if (n < 20) res.Add(Units[n]);
            else { res.Add(Tens[n / 10] + (n % 10 > 0 ? " e " + Units[n % 10] : "")); }
        }
        return string.Join(" e ", res);
    }

    /// <summary>
    /// Área em m² por extenso, com o mesmo arredondamento do valor mostrado: 360,50 → "trezentos e sessenta metros quadrados e
    /// cinquenta decímetros quadrados" (os centésimos de m² são decímetros quadrados).
    /// </summary>
    public static string AreaM2(double m2, int decimals)
    {
        double v = Math.Round(Math.Abs(m2), Math.Clamp(decimals, 0, 2), MidpointRounding.AwayFromZero);
        long whole = (long)Math.Floor(v + 1e-9);
        int dm2 = (int)Math.Round((v - whole) * 100);
        if (dm2 >= 100) { whole++; dm2 = 0; }
        string res = whole == 0 && dm2 > 0 ? "" : $"{Integer(whole)} {(whole == 1 ? "metro quadrado" : "metros quadrados")}";
        if (dm2 > 0) res += (res.Length > 0 ? " e " : "") + $"{Integer(dm2)} {(dm2 == 1 ? "decímetro quadrado" : "decímetros quadrados")}";
        return res;
    }
}
