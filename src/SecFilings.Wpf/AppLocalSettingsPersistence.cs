using System.IO;
using System.Text.Json.Nodes;

namespace SecFilings.Wpf;

/// <summary>
/// Escribe opciones en <c>appsettings.local.json</c> junto al ejecutable (mezcla con el contenido existente).
/// </summary>
public static class AppLocalSettingsPersistence
{
    public static string LocalFilePath => Path.Combine(AppContext.BaseDirectory, "appsettings.local.json");

    public static void Save(
        string secFilingsUserAgent,
        string finnhubApiKey,
        string alphaVantageApiKey,
        string anthropicApiKey,
        string anthropicModel,
        int maxEquitySymbols)
    {
        JsonObject root;
        if (File.Exists(LocalFilePath))
        {
            var text = File.ReadAllText(LocalFilePath);
            root = JsonNode.Parse(text)?.AsObject() ?? new JsonObject();
        }
        else
            root = new JsonObject();

        MergeSection(root, "SecFilings", o => o["UserAgent"] = secFilingsUserAgent.Trim());
        MergeSection(root, "Finnhub", o => o["ApiKey"] = finnhubApiKey.Trim());
        MergeSection(root, "AlphaVantage", o => o["ApiKey"] = alphaVantageApiKey.Trim());
        MergeSection(root, "Anthropic", o =>
        {
            o["ApiKey"] = anthropicApiKey.Trim();
            o["Model"] = anthropicModel.Trim();
        });
        MergeSection(root, "MarketQuotes", o => o["MaxEquitySymbols"] = maxEquitySymbols);

        var dir = Path.GetDirectoryName(LocalFilePath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var opts = new System.Text.Json.JsonSerializerOptions { WriteIndented = true };
        File.WriteAllText(LocalFilePath, root.ToJsonString(opts));
    }

    private static void MergeSection(JsonObject root, string name, Action<JsonObject> apply)
    {
        JsonObject section;
        if (root.TryGetPropertyValue(name, out var existing) && existing is JsonObject obj)
            section = obj;
        else
        {
            section = new JsonObject();
            root[name] = section;
        }

        apply(section);
    }
}
