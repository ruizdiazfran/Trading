using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using Microsoft.EntityFrameworkCore;
using SecFilings.Core;
using SecFilings.Core.Analysis;
using SecFilings.Core.Configuration;
using SecFilings.Core.Logging;
using SecFilings.Core.Persistence;
using SecFilings.Core.SecApi;

namespace SecFilings.Wpf;

public partial class MultiFilingAnalysisWindow : Window
{
    private const int MaxStoredNotesChars = 199_000;

    private readonly IReadOnlyList<FilingRowView> _rows;
    private readonly string _userAgent;
    private readonly AnthropicOptions _anthropic;

    public MultiFilingAnalysisWindow(IReadOnlyList<FilingRowView> rows, string userAgent, AnthropicOptions anthropic)
    {
        _rows = rows;
        _userAgent = userAgent;
        _anthropic = anthropic;
        InitializeComponent();

        SummaryText.Text =
            $"{rows.Count} envíos SEC · " +
            string.Join(" · ", rows.Select(r => $"{r.CompanyName} ({r.Form}, {r.FilingDate:yyyy-MM-dd})"));
    }

    private AnalysisLens CurrentLens => LensB.IsChecked == true ? AnalysisLens.Risk : AnalysisLens.Investor;

    private async void RunButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_anthropic.ApiKey))
        {
            MessageBox.Show(this,
                "Configura Anthropic:ApiKey en Configuración o appsettings.",
                "Análisis múltiple",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        foreach (var r in _rows)
        {
            if (string.IsNullOrWhiteSpace(r.PrimaryDocument))
            {
                MessageBox.Show(this,
                    $"El envío «{r.CompanyName} · {r.Form}» no tiene documento principal en la base. Sincroniza o exclúyelo.",
                    "Análisis múltiple",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }
        }

        var n = _rows.Count;
        var perDocCap = Math.Max(4_000, _anthropic.MaxDocumentChars / Math.Max(n, 1));

        RunButton.IsEnabled = false;
        StatusText.Text = "Descargando documentos…";
        ResultBox.Text = "";

        try
        {
            using var sec = new SecPrimaryDocumentClient(_userAgent);
            var sb = new StringBuilder();
            sb.AppendLine(
                "A continuación se incluyen varios documentos públicos presentados ante la SEC (EDGAR), en bloques separados. " +
                "Analízalos en conjunto: coherencia entre envíos, línea temporal, riesgos o oportunidades agregadas, y diferencias relevantes entre empresas o formularios cuando aplique.");
            sb.AppendLine();

            for (var i = 0; i < _rows.Count; i++)
            {
                var r = _rows[i];
                StatusText.Text = $"Descargando documento {i + 1} de {n}…";
                var url = SecEdgarUrls.BuildPrimaryDocumentUrl(r.Cik10, r.AccessionNumber, r.PrimaryDocument!);
                var (bytes, _) = await sec.DownloadAsync(url, CancellationToken.None).ConfigureAwait(true);

                await using var ms = new MemoryStream(bytes, writable: false);
                var text = await DocumentTextExtractor
                    .ExtractTextAsync(ms, r.PrimaryDocument!, CancellationToken.None)
                    .ConfigureAwait(true);

                if (text.Length > perDocCap)
                    text = text[..perDocCap] + "\n\n[…truncado por límite de análisis múltiple…]";

                sb.AppendLine("══════════════════════════════════════════════════════════════");
                sb.AppendLine($"DOCUMENTO {i + 1} de {n} — {r.CompanyName} | {r.Form} | {r.FilingDate:yyyy-MM-dd} | {r.AccessionNumber}");
                sb.AppendLine("══════════════════════════════════════════════════════════════");
                sb.AppendLine(text);
                sb.AppendLine();
            }

            StatusText.Text = "Enviando a Claude…";
            using var claude = new ClaudeAnalysisClient(_anthropic);
            var combined = sb.ToString();
            if (combined.Length > _anthropic.MaxDocumentChars)
                combined = combined[.._anthropic.MaxDocumentChars] + "\n\n[…mensaje combinado truncado…]";

            var result = await claude.AnalyzeAsync(CurrentLens, combined, CancellationToken.None).ConfigureAwait(true);
            ResultBox.Text = result;

            var saved = await TrySaveAsCalendarEventAsync(result).ConfigureAwait(true);
            var lensShort = CurrentLens == AnalysisLens.Risk ? "B" : "A";
            StatusText.Text = saved
                ? $"Listo ({n} documentos) · enfoque {lensShort} · guardado en calendario como evento propio."
                : $"Listo ({n} documentos) · enfoque {lensShort}.";
        }
        catch (Exception ex)
        {
            SecFilingsLog.Error("MultiFilingAnalysisWindow.RunButton_OnClick", ex);
            ResultBox.Text = ex.ToString();
            StatusText.Text = "Error.";
            MessageBox.Show(this,
                $"{ex.Message}\n\nRegistro: {SecFilingsLog.GetTodayLogPath()}",
                "Análisis múltiple",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        finally
        {
            RunButton.IsEnabled = true;
        }
    }

    private async Task<bool> TrySaveAsCalendarEventAsync(string result)
    {
        if (_rows.Count == 0)
            return false;

        var companyId = _rows[0].WatchlistCompanyId;
        if (companyId <= 0 || _rows.Any(r => r.WatchlistCompanyId != companyId))
        {
            MessageBox.Show(this,
                "Los envíos seleccionados no son todos de la misma empresa en la lista de vigilancia, así que no se creó un evento en el calendario. El resultado sigue en pantalla y puedes copiarlo.",
                "Análisis múltiple",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return false;
        }

        var lensLabel = CurrentLens == AnalysisLens.Risk ? "B (riesgos)" : "A (inversor)";
        var notesSb = new StringBuilder();
        notesSb.AppendLine("Envíos SEC incluidos en este análisis:");
        foreach (var r in _rows)
        {
            notesSb.Append("- ").Append(r.CompanyName).Append(" · ").Append(r.Form).Append(" · ")
                .Append(r.FilingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append(" · ")
                .Append(r.AccessionNumber);
            if (!string.IsNullOrWhiteSpace(r.ViewerUrl))
                notesSb.Append(" · ").Append(r.ViewerUrl.Trim());
            notesSb.AppendLine();
        }

        notesSb.AppendLine().AppendLine("--- Resultado Claude ---").AppendLine(result);
        var notes = notesSb.ToString();
        if (notes.Length > MaxStoredNotesChars)
            notes = notes[..MaxStoredNotesChars] + "\n\n[…contenido truncado al límite de notas en base de datos…]";

        var companyShort = _rows[0].CompanyName.Trim();
        if (companyShort.Length > 80)
            companyShort = companyShort[..80] + "…";

        var title =
            $"Análisis múltiple ({_rows.Count}) · {companyShort} · {lensLabel} · " +
            $"{DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC";
        if (title.Length > 512)
            title = title[..509] + "…";

        try
        {
            await using var db = OpenDb();
            await db.Database.MigrateAsync(CancellationToken.None).ConfigureAwait(true);
            db.CompanyImportantDates.Add(new CompanyImportantDate
            {
                WatchlistCompanyId = companyId,
                EventDate = DateOnly.FromDateTime(DateTime.Today),
                Category = "Análisis múltiple",
                Title = title,
                Notes = notes,
                Source = "Propio",
                IsUserOwned = true,
                SourceUrl = null,
                FetchedAtUtc = DateTime.UtcNow,
            });
            await db.SaveChangesAsync(CancellationToken.None).ConfigureAwait(true);

            if (Owner is MainWindow mw)
                mw.RefreshFilingsGridAsync();

            MessageBox.Show(this,
                "Se ha creado un evento en el calendario (categoría «Análisis múltiple») con la lista de envíos y el resumen. Aparece en el grid; doble clic para editar título o notas.",
                "Análisis múltiple",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return true;
        }
        catch (DbUpdateException ex)
        {
            SecFilingsLog.Error("MultiFilingAnalysisWindow.TrySaveAsCalendarEventAsync (duplicado)", ex);
            MessageBox.Show(this,
                "No se pudo guardar el evento (posible duplicado mismo día y título). Puedes copiar el resultado desde la ventana.\n\n" + ex.Message,
                "Análisis múltiple",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return false;
        }
        catch (Exception ex)
        {
            SecFilingsLog.Error("MultiFilingAnalysisWindow.TrySaveAsCalendarEventAsync", ex);
            MessageBox.Show(this,
                "No se pudo guardar el evento en el calendario. El análisis sigue en pantalla.\n\n" + ex.Message,
                "Análisis múltiple",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return false;
        }
    }

    private void CopyResult_OnClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(ResultBox.Text))
            return;
        Clipboard.SetText(ResultBox.Text);
        StatusText.Text = "Resultado copiado al portapapeles.";
    }

    private void Close_OnClick(object sender, RoutedEventArgs e) => Close();

    private static SecFilingsDbContext OpenDb()
    {
        SecFilingsPaths.EnsureAppFolder();
        var options = new DbContextOptionsBuilder<SecFilingsDbContext>()
            .UseSqlite($"Data Source={SecFilingsPaths.GetDatabasePath()}")
            .Options;
        return new SecFilingsDbContext(options);
    }
}
