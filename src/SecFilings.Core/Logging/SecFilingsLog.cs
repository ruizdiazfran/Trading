using System.Linq;
using System.Text;

namespace SecFilings.Core.Logging;

/// <summary>Registro en texto bajo %LocalAppData%\SecFilings\logs\</summary>
public static class SecFilingsLog
{
    private static readonly object Gate = new();

    public static string GetLogsDirectory()
    {
        var dir = Path.Combine(SecFilingsPaths.GetAppFolder(), "logs");
        Directory.CreateDirectory(dir);
        return dir;
    }

    /// <summary>Ruta del fichero del día actual (UTC).</summary>
    public static string GetTodayLogPath() =>
        Path.Combine(GetLogsDirectory(), $"secfilings-{DateTime.UtcNow:yyyy-MM-dd}.log");

    /// <summary>Ficheros <c>secfilings-*.log</c> más recientes primero.</summary>
    public static IReadOnlyList<string> ListLogFilesDescending()
    {
        var dir = GetLogsDirectory();
        if (!Directory.Exists(dir))
            return Array.Empty<string>();

        return Directory.GetFiles(dir, "secfilings-*.log")
            .OrderByDescending(static f => f, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public static void Info(string message) => Write("INFO", message, null);

    public static void Warn(string message, Exception? ex = null) => Write("WARN", message, ex);

    public static void Error(string context, Exception ex) => Write("ERROR", context, ex);

    private static void Write(string level, string message, Exception? ex)
    {
        lock (Gate)
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine($"{DateTime.UtcNow:O} [{level}] {message}");
                if (ex is not null)
                {
                    sb.AppendLine(ex.ToString());
                    sb.AppendLine("---");
                }

                File.AppendAllText(GetTodayLogPath(), sb.ToString(), Encoding.UTF8);
            }
            catch
            {
                // No relanzar desde el logger
            }
        }
    }
}
