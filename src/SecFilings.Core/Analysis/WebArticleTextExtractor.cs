using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Html.Parser;

namespace SecFilings.Core.Analysis;

/// <summary>Descarga HTML y extrae texto legible del cuerpo del artículo (heurística).</summary>
public static class WebArticleTextExtractor
{
    public const int MaxStoredChars = 450_000;

    public static async Task<string> FetchPlainTextAsync(
        string url,
        string userAgent,
        CancellationToken cancellationToken = default)
    {
        url = (url ?? "").Trim();
        if (url.Length == 0)
            throw new ArgumentException("La URL está vacía.", nameof(url));

        using var http = new HttpClient();
        http.Timeout = TimeSpan.FromSeconds(45);
        // No usar UserAgent.ParseAdd: exige formato ProductInfoHeaderValue y falla con valores tipo "solo@correo.com".
        if (!string.IsNullOrWhiteSpace(userAgent))
            http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", userAgent.Trim());
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("*/*"));

        using var response = await http
            .GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        var encoding = TryParseCharset(response.Content.Headers.ContentType?.CharSet) ?? Encoding.UTF8;
        using var reader = new StreamReader(stream, encoding, detectEncodingFromByteOrderMarks: true, leaveOpen: false);
        var html = await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);

        return ExtractFromHtml(html);
    }

    private static Encoding? TryParseCharset(string? charsetHeader)
    {
        if (string.IsNullOrWhiteSpace(charsetHeader))
            return null;
        try
        {
            var c = charsetHeader.Trim().Trim('"');
            return Encoding.GetEncoding(c);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    public static string ExtractFromHtml(string html)
    {
        html = html ?? "";
        if (html.Length == 0)
            return "";

        var parser = new HtmlParser();
        using var document = parser.ParseDocument(html);

        var root =
            document.QuerySelector("article")
            ?? document.QuerySelector("[role='main']")
            ?? document.QuerySelector("main")
            ?? document.QuerySelector(".article-body")
            ?? document.QuerySelector("#article-body")
            ?? document.QuerySelector(".post-content")
            ?? document.Body;

        var text = root?.TextContent ?? "";
        return NormalizePlainText(text);
    }

    private static string NormalizePlainText(string text)
    {
        text = Regex.Replace(text ?? "", @"\s+", " ").Trim();
        if (text.Length > MaxStoredChars)
            text = text[..MaxStoredChars] + "\n\n[…truncado por tamaño…]";
        return text;
    }
}
