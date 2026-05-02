using System.Text;
using AngleSharp.Html.Parser;

namespace SecFilings.Core.Analysis;

public static class DocumentTextExtractor
{
    public static async Task<string> ExtractTextAsync(
        Stream stream,
        string fileName,
        CancellationToken cancellationToken)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        if (ext is ".pdf")
            throw new NotSupportedException("Los PDF aún no se analizan en la app; abre el enlace en sec.gov.");

        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        var raw = await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);

        if (ext is ".htm" or ".html" or ".xhtml" or "" or ".xml")
        {
            var parser = new HtmlParser();
            var doc = parser.ParseDocument(raw);
            var text = doc.Body?.TextContent ?? doc.DocumentElement.TextContent;
            return CollapseWhitespace(text);
        }

        return CollapseWhitespace(raw);
    }

    private static string CollapseWhitespace(string s)
    {
        if (string.IsNullOrEmpty(s))
            return "";

        var sb = new StringBuilder(s.Length);
        var prevSpace = false;
        foreach (var c in s.Trim())
        {
            var ws = char.IsWhiteSpace(c);
            if (ws)
            {
                if (!prevSpace)
                    sb.Append(' ');
                prevSpace = true;
            }
            else
            {
                sb.Append(c);
                prevSpace = false;
            }
        }

        return sb.ToString();
    }
}
