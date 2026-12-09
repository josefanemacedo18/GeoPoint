using System.IO.Compression;
using System.Text;

namespace GeoPoint.Core.Office;

/// <summary>Célula de planilha ODS: texto (como na planilha do SIGEF, que usa células de texto), negrito opcional.</summary>
public readonly record struct OdsCell(string Text, bool Bold = false)
{
    public static implicit operator OdsCell(string s) => new(s);
}

public sealed class OdsSheet
{
    public OdsSheet(string name) { Name = name; }
    public string Name { get; }
    /// <summary>Linhas (índice 0 = linha 1); células null ficam vazias.</summary>
    public List<List<OdsCell?>> Rows { get; } = new();
    /// <summary>Larguras das colunas (cm); vazio = padrão.</summary>
    public List<double> ColumnWidthsCm { get; } = new();

    /// <summary>Escreve o texto na linha e coluna (base 1, como na planilha: R1C1).</summary>
    public void Set(int row, int col, string? text, bool bold = false)
    {
        if (row < 1 || col < 1) throw new ArgumentOutOfRangeException(nameof(row));
        while (Rows.Count < row) Rows.Add(new List<OdsCell?>());
        var r = Rows[row - 1];
        while (r.Count < col) r.Add(null);
        r[col - 1] = string.IsNullOrEmpty(text) ? (OdsCell?)null : new OdsCell(text!, bold);
    }

    public string? Get(int row, int col) => row <= Rows.Count && col <= Rows[row - 1].Count ? Rows[row - 1][col - 1]?.Text : null;
}

/// <summary>Gerador mínimo de planilhas OpenDocument (.ods), sem dependências.</summary>
public static class OdsWriter
{
    public const string MimeType = "application/vnd.oasis.opendocument.spreadsheet";

    public static byte[] Build(IReadOnlyList<OdsSheet> sheets)
    {
        if (sheets.Count == 0) throw new ArgumentException("Nenhuma aba.");
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            // O "mimetype" vem primeiro e sem compressão (exigência do formato ODF).
            var mt = zip.CreateEntry("mimetype", CompressionLevel.NoCompression);
            using (var s = mt.Open()) { var b = Encoding.ASCII.GetBytes(MimeType); s.Write(b, 0, b.Length); }
            Put(zip, "META-INF/manifest.xml",
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?><manifest:manifest xmlns:manifest=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\" manifest:version=\"1.2\">" +
                $"<manifest:file-entry manifest:full-path=\"/\" manifest:version=\"1.2\" manifest:media-type=\"{MimeType}\"/>" +
                "<manifest:file-entry manifest:full-path=\"content.xml\" manifest:media-type=\"text/xml\"/>" +
                "<manifest:file-entry manifest:full-path=\"styles.xml\" manifest:media-type=\"text/xml\"/>" +
                "<manifest:file-entry manifest:full-path=\"meta.xml\" manifest:media-type=\"text/xml\"/></manifest:manifest>");
            Put(zip, "meta.xml",
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?><office:document-meta xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" xmlns:meta=\"urn:oasis:names:tc:opendocument:xmlns:meta:1.0\" office:version=\"1.2\">" +
                $"<office:meta><meta:generator>GeoPoint</meta:generator><meta:creation-date>{DateTime.Now:yyyy-MM-ddTHH:mm:ss}</meta:creation-date></office:meta></office:document-meta>");
            Put(zip, "styles.xml",
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?><office:document-styles xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\" " +
                "xmlns:fo=\"urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0\" office:version=\"1.2\"><office:styles>" +
                "<style:default-style style:family=\"table-cell\"><style:text-properties style:font-name=\"Arial\" fo:font-size=\"10pt\"/></style:default-style>" +
                "</office:styles></office:document-styles>");
            Put(zip, "content.xml", Content(sheets));
        }
        return ms.ToArray();
    }

    private static void Put(ZipArchive zip, string name, string text)
    {
        var e = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var s = e.Open();
        var b = new UTF8Encoding(false).GetBytes(text);
        s.Write(b, 0, b.Length);
    }

    private static string Esc(string s) => System.Security.SecurityElement.Escape(s) ?? "";

    private static string Content(IReadOnlyList<OdsSheet> sheets)
    {
        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?><office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" ")
          .Append("xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\" xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\" ")
          .Append("xmlns:table=\"urn:oasis:names:tc:opendocument:xmlns:table:1.0\" xmlns:fo=\"urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0\" office:version=\"1.2\">")
          .Append("<office:automatic-styles>")
          .Append("<style:style style:name=\"ceB\" style:family=\"table-cell\"><style:text-properties fo:font-weight=\"bold\"/></style:style>");
        // Estilos das colunas (um por largura usada).
        var widths = sheets.SelectMany(s => s.ColumnWidthsCm).Distinct().ToList();
        for (int i = 0; i < widths.Count; i++)
            sb.Append($"<style:style style:name=\"co{i}\" style:family=\"table-column\"><style:table-column-properties style:column-width=\"{widths[i].ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}cm\"/></style:style>");
        sb.Append("</office:automatic-styles><office:body><office:spreadsheet>");
        foreach (var sh in sheets)
        {
            sb.Append($"<table:table table:name=\"{Esc(sh.Name)}\">");
            int ncol = Math.Max(1, sh.Rows.Count == 0 ? 1 : sh.Rows.Max(r => r.Count));
            for (int c = 0; c < ncol; c++)
            {
                if (c < sh.ColumnWidthsCm.Count) sb.Append($"<table:table-column table:style-name=\"co{widths.IndexOf(sh.ColumnWidthsCm[c])}\"/>");
                else sb.Append("<table:table-column/>");
            }
            if (sh.Rows.Count == 0) sb.Append("<table:table-row><table:table-cell/></table:table-row>");
            foreach (var row in sh.Rows)
            {
                sb.Append("<table:table-row>");
                if (row.Count == 0) sb.Append("<table:table-cell/>");
                foreach (var cell in row)
                {
                    if (cell is not OdsCell c) { sb.Append("<table:table-cell/>"); continue; }
                    sb.Append("<table:table-cell office:value-type=\"string\"").Append(c.Bold ? " table:style-name=\"ceB\"" : "").Append('>');
                    foreach (var line in c.Text.Replace("\r", "").Split('\n')) sb.Append("<text:p>").Append(Esc(line)).Append("</text:p>");
                    sb.Append("</table:table-cell>");
                }
                sb.Append("</table:table-row>");
            }
            sb.Append("</table:table>");
        }
        sb.Append("</office:spreadsheet></office:body></office:document-content>");
        return sb.ToString();
    }
}
