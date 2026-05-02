namespace SecFilings.Core.SecApi;

public static class SecEdgarUrls
{
    /// <summary>URL del documento principal en el archivo EDGAR (HTML, XML, PDF, etc.).</summary>
    public static string BuildPrimaryDocumentUrl(string cik10, string accessionNumber, string primaryFileName)
    {
        if (string.IsNullOrWhiteSpace(primaryFileName))
            throw new ArgumentException("Nombre de archivo vacío.", nameof(primaryFileName));

        var cikNum = CikFormat.ToNumericString(cik10);
        var folder = accessionNumber.Replace("-", "", StringComparison.Ordinal);
        var encodedName = string.Join("/", primaryFileName.Split('/').Select(Uri.EscapeDataString));
        return $"https://www.sec.gov/Archives/edgar/data/{cikNum}/{folder}/{encodedName}";
    }
}
