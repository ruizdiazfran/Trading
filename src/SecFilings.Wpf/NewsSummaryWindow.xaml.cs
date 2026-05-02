using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using Microsoft.EntityFrameworkCore;
using SecFilings.Core;
using SecFilings.Core.Analysis;
using SecFilings.Core.Configuration;
using SecFilings.Core.Logging;
using SecFilings.Core.Persistence;

namespace SecFilings.Wpf;

public partial class NewsSummaryWindow : Window
{
    private const int MaxChatTurnsForApi = 24;

    private readonly FilingRowView _row;
    private readonly string _httpUserAgent;
    private readonly AnthropicOptions _anthropic;
    private readonly ObservableCollection<ChatLineVm> _chatLines = new();

    private string _articleUrl = "";
    private int _watchlistCompanyId;

    public NewsSummaryWindow(FilingRowView row, AnthropicOptions anthropic, string httpUserAgent)
    {
        _row = row;
        _anthropic = anthropic;
        _httpUserAgent = httpUserAgent;
        InitializeComponent();

        ChatList.ItemsSource = _chatLines;
        HeaderText.Text =
            $"{row.CompanyName} · {row.NewsHeadline} · {row.FilingDate:yyyy-MM-dd}";
        _articleUrl = row.ViewerUrl ?? "";
    }

    private async void NewsSummaryWindow_OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await using var db = OpenDb();
            await db.Database.MigrateAsync().ConfigureAwait(true);

            var item = await db.CompanyNewsItems.FirstOrDefaultAsync(x => x.Id == _row.CompanyNewsItemId)
                .ConfigureAwait(true);
            if (item is null)
            {
                ArticleHintText.Text = "No se encontró la noticia en la base de datos.";
                return;
            }

            _watchlistCompanyId = item.WatchlistCompanyId;
            _articleUrl = item.Url;
            ArticleBox.Text = item.ScrapedPlainText ?? "";
            ApplyArticleHint(item);

            if (string.IsNullOrWhiteSpace(item.ScrapedPlainText) &&
                Uri.TryCreate(item.Url, UriKind.Absolute, out _))
            {
                await ScrapeAndPersistAsync(db, item, CancellationToken.None).ConfigureAwait(true);
                ArticleBox.Text = item.ScrapedPlainText ?? "";
                ApplyArticleHint(item);
            }

            await LoadOrShowSummaryAsync(db, item).ConfigureAwait(true);
            await ReloadSummaryChatAsync().ConfigureAwait(true);

            item.SummaryViewedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync().ConfigureAwait(true);

            if (string.IsNullOrWhiteSpace(_anthropic.ApiKey))
            {
                SendQuestionButton.IsEnabled = false;
                ToggleAskPanelButton.IsEnabled = false;
                RegenerateSummaryButton.IsEnabled = false;
                var prev = ArticleHintText.Text?.Trim() ?? "";
                var extra =
                    "Sin Anthropic:ApiKey no se puede resumir de nuevo ni chatear; el texto descargado y los eventos propios siguen disponibles.";
                ArticleHintText.Text = string.IsNullOrEmpty(prev) ? extra : prev + "\n" + extra;
            }
        }
        catch (Exception ex)
        {
            SecFilingsLog.Error("NewsSummaryWindow.OnLoaded", ex);
            ArticleHintText.Text = $"Error al cargar. Detalle en el registro.\n{ex.Message}";
            MessageBox.Show(this,
                $"{ex.Message}\n\nRegistro: {SecFilingsLog.GetTodayLogPath()}",
                "Noticia",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private async Task LoadOrShowSummaryAsync(SecFilingsDbContext db, CompanyNewsItem item)
    {
        if (!string.IsNullOrWhiteSpace(item.GeneratedSummarySpanish))
        {
            SummaryBox.Text = item.GeneratedSummarySpanish;
            SummaryStatusText.Text =
                item.GeneratedSummaryAtUtc is { } u
                    ? $"Guardado {u:yyyy-MM-dd HH:mm} UTC"
                    : "Guardado";
            return;
        }

        if (string.IsNullOrWhiteSpace(_anthropic.ApiKey))
        {
            SummaryBox.Text =
                "(Configura Anthropic:ApiKey para generar el resumen automático a partir del titular y el extracto de la API.)";
            SummaryStatusText.Text = "";
            return;
        }

        SummaryStatusText.Text = "Generando resumen…";
        try
        {
            using var client = new ClaudeAnalysisClient(_anthropic);
            var text = await client
                .SummarizeNewsInSpanishAsync(
                    _row.NewsHeadline,
                    string.IsNullOrWhiteSpace(_row.NewsSummaryRaw) ? null : _row.NewsSummaryRaw,
                    _row.ViewerUrl,
                    CancellationToken.None)
                .ConfigureAwait(true);

            item.GeneratedSummarySpanish = text;
            item.GeneratedSummaryAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(CancellationToken.None).ConfigureAwait(true);

            SummaryBox.Text = text;
            SummaryStatusText.Text = $"Generado {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC";
        }
        catch (Exception ex)
        {
            SecFilingsLog.Error("NewsSummaryWindow.LoadOrShowSummaryAsync", ex);
            SummaryBox.Text = $"Error al generar resumen: {ex.Message}";
            SummaryStatusText.Text = "";
        }
    }

    private async void RegenerateSummary_OnClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_anthropic.ApiKey))
        {
            MessageBox.Show(this,
                "Configura Anthropic:ApiKey para regenerar el resumen.",
                "Resumen",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        RegenerateSummaryButton.IsEnabled = false;
        SummaryStatusText.Text = "Regenerando…";
        try
        {
            await using var db = OpenDb();
            var item = await db.CompanyNewsItems.FirstOrDefaultAsync(x => x.Id == _row.CompanyNewsItemId)
                .ConfigureAwait(true);
            if (item is null)
                return;

            item.GeneratedSummarySpanish = null;
            item.GeneratedSummaryAtUtc = null;
            await db.SaveChangesAsync().ConfigureAwait(true);

            await LoadOrShowSummaryAsync(db, item).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            SecFilingsLog.Error("NewsSummaryWindow.RegenerateSummary_OnClick", ex);
            MessageBox.Show(this, ex.Message, "Resumen", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            RegenerateSummaryButton.IsEnabled = true;
        }
    }

    private void AddOwnEvent_OnClick(object sender, RoutedEventArgs e)
    {
        if (_watchlistCompanyId <= 0)
        {
            MessageBox.Show(this,
                "No se pudo determinar la empresa de la noticia.",
                "Calendario",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var defaultNotes = string.IsNullOrWhiteSpace(_row.NewsHeadline)
            ? ""
            : _row.NewsHeadline.Trim();

        var dlg = new UserOwnEventDialog(
            _watchlistCompanyId,
            _row.CompanyName,
            _row.FilingDate,
            defaultTitle: "",
            defaultNotes: defaultNotes,
            sourceUrl: _articleUrl)
        {
            Owner = this,
        };

        if (dlg.ShowDialog() == true && Owner is MainWindow mw)
            mw.RefreshFilingsGridAsync();
    }

    private void ToggleAskPanel_OnClick(object sender, RoutedEventArgs e)
    {
        var show = AskQuestionPanel.Visibility != Visibility.Visible;
        AskQuestionPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        ToggleAskPanelButton.Content = show ? "Ocultar caja de pregunta" : "Preguntar al modelo…";
        if (show)
            QuestionTextBox?.Focus();
    }

    private void CopySummary_OnClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(SummaryBox.Text))
            return;
        Clipboard.SetText(SummaryBox.Text);
        SummaryStatusText.Text = "Resumen copiado.";
    }

    private void Close_OnClick(object sender, RoutedEventArgs e) => Close();

    private void ApplyArticleHint(CompanyNewsItem item)
    {
        if (!string.IsNullOrWhiteSpace(item.ScrapeLastError))
        {
            ArticleHintText.Text =
                $"Último error al descargar: {item.ScrapeLastError} · Pulsa «Actualizar texto» para reintentar.";
            return;
        }

        if (string.IsNullOrWhiteSpace(item.ScrapedPlainText))
        {
            ArticleHintText.Text = "Sin texto descargado aún. Pulsa «Actualizar texto» o comprueba la URL.";
            return;
        }

        var at = item.ScrapedAtUtc;
        ArticleHintText.Text =
            at is null
                ? $"Texto descargado ({item.ScrapedPlainText.Length:N0} caracteres)."
                : $"Texto descargado el {at:yyyy-MM-dd HH:mm} UTC ({item.ScrapedPlainText.Length:N0} caracteres).";
    }

    private async Task ReloadSummaryChatAsync()
    {
        if (ChatList is null)
            return;

        await using var db = OpenDb();
        var msgs = await db.NewsSummaryChatMessages
            .AsNoTracking()
            .Where(m => m.CompanyNewsItemId == _row.CompanyNewsItemId)
            .OrderBy(m => m.CreatedAtUtc)
            .ToListAsync()
            .ConfigureAwait(true);

        _chatLines.Clear();
        foreach (var m in msgs)
        {
            var local = TimeZoneInfo.ConvertTimeFromUtc(m.CreatedAtUtc, TimeZoneInfo.Local);
            _chatLines.Add(new ChatLineVm
            {
                Prefix = (m.IsUser ? "Tú" : "Claude") + $" · {local:yyyy-MM-dd HH:mm}",
                Body = m.Content,
            });
        }

        if (_chatLines.Count > 0)
            ChatList.ScrollIntoView(_chatLines[^1]);
    }

    private async void RefreshArticle_OnClick(object sender, RoutedEventArgs e)
    {
        RefreshArticleButton.IsEnabled = false;
        try
        {
            await using var db = OpenDb();
            var item = await db.CompanyNewsItems.FirstOrDefaultAsync(x => x.Id == _row.CompanyNewsItemId)
                .ConfigureAwait(true);
            if (item is null)
            {
                MessageBox.Show(this, "Noticia no encontrada.", "Noticia", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (!Uri.TryCreate(item.Url, UriKind.Absolute, out _))
            {
                MessageBox.Show(this, "URL de la noticia no válida.", "Noticia", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            await ScrapeAndPersistAsync(db, item, CancellationToken.None).ConfigureAwait(true);
            ArticleBox.Text = item.ScrapedPlainText ?? "";
            ApplyArticleHint(item);
        }
        catch (Exception ex)
        {
            SecFilingsLog.Error("NewsSummaryWindow.RefreshArticle_OnClick", ex);
            MessageBox.Show(this,
                $"{ex.Message}\n\nRegistro: {SecFilingsLog.GetTodayLogPath()}",
                "Descarga",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        finally
        {
            RefreshArticleButton.IsEnabled = true;
        }
    }

    private void OpenBrowser_OnClick(object sender, RoutedEventArgs e)
    {
        var url = _articleUrl.Trim();
        if (string.IsNullOrEmpty(url))
            return;

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            SecFilingsLog.Error("NewsSummaryWindow.OpenBrowser_OnClick", ex);
            MessageBox.Show(this, ex.Message, "Navegador", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async Task ScrapeAndPersistAsync(
        SecFilingsDbContext db,
        CompanyNewsItem item,
        CancellationToken cancellationToken)
    {
        try
        {
            var text = await WebArticleTextExtractor.FetchPlainTextAsync(
                    item.Url,
                    _httpUserAgent,
                    cancellationToken)
                .ConfigureAwait(false);

            item.ScrapedPlainText = string.IsNullOrWhiteSpace(text) ? null : text;
            item.ScrapedAtUtc = DateTime.UtcNow;
            item.ScrapeLastError = string.IsNullOrWhiteSpace(text) ? "No se extrajo texto (página vacía o bloqueada)." : null;
        }
        catch (Exception ex)
        {
            item.ScrapeLastError = ex.Message.Length > 512 ? ex.Message[..512] : ex.Message;
            SecFilingsLog.Error("NewsSummaryWindow.ScrapeAndPersistAsync", ex);
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private async void SendQuestion_OnClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_anthropic.ApiKey))
        {
            MessageBox.Show(this,
                "Configura Anthropic:ApiKey para usar el chat.",
                "Chat",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var text = QuestionTextBox?.Text?.Trim() ?? "";
        if (string.IsNullOrEmpty(text))
        {
            MessageBox.Show(this, "Escribe una pregunta.", "Chat", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        SendQuestionButton.IsEnabled = false;
        try
        {
            await using var db = OpenDb();
            var now = DateTime.UtcNow;

            db.NewsSummaryChatMessages.Add(new NewsSummaryChatMessage
            {
                CompanyNewsItemId = _row.CompanyNewsItemId,
                IsUser = true,
                Content = text,
                Model = null,
                CreatedAtUtc = now,
            });
            await db.SaveChangesAsync().ConfigureAwait(true);

            var ordered = await db.NewsSummaryChatMessages
                .AsNoTracking()
                .Where(m => m.CompanyNewsItemId == _row.CompanyNewsItemId)
                .OrderBy(m => m.CreatedAtUtc)
                .ToListAsync()
                .ConfigureAwait(true);

            var apiMessages = TrimSummaryConversationForApi(ordered);
            var system = await BuildSummaryChatSystemPromptAsync(db).ConfigureAwait(true);

            using var claude = new ClaudeAnalysisClient(_anthropic);
            var reply = await claude.FollowUpChatAsync(system, apiMessages, CancellationToken.None).ConfigureAwait(true);

            db.NewsSummaryChatMessages.Add(new NewsSummaryChatMessage
            {
                CompanyNewsItemId = _row.CompanyNewsItemId,
                IsUser = false,
                Content = reply,
                Model = _anthropic.Model,
                CreatedAtUtc = DateTime.UtcNow,
            });
            await db.SaveChangesAsync().ConfigureAwait(true);

            if (QuestionTextBox is not null)
                QuestionTextBox.Text = "";
            await ReloadSummaryChatAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            SecFilingsLog.Error("NewsSummaryWindow.SendQuestion_OnClick", ex);
            MessageBox.Show(this,
                $"{ex.Message}\n\nRegistro: {SecFilingsLog.GetTodayLogPath()}",
                "Chat",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        finally
        {
            SendQuestionButton.IsEnabled = true;
        }
    }

    private async Task<string> BuildSummaryChatSystemPromptAsync(SecFilingsDbContext db)
    {
        var row = await db.CompanyNewsItems
            .AsNoTracking()
            .Where(n => n.Id == _row.CompanyNewsItemId)
            .Select(n => new { n.ScrapedPlainText, n.GeneratedSummarySpanish })
            .FirstOrDefaultAsync()
            .ConfigureAwait(true);

        var summary = row?.GeneratedSummarySpanish ?? "";
        if (summary.Length > 8_000)
            summary = summary[..8_000] + "\n\n[…truncado…]";

        var articleText = row?.ScrapedPlainText ?? "";
        if (articleText.Length > 12_000)
            articleText = articleText[..12_000] + "\n\n[…truncado…]";

        var sb = new System.Text.StringBuilder();
        sb.Append(
            "Respondes en español. El usuario hace preguntas sobre una noticia de prensa a partir del resumen y, si existe, del texto scrapeado. " +
            "No inventes cifras ni hechos no respaldados por el contexto. Si falta información, dilo con claridad.\n\n");
        sb.Append(
            $"Empresa: {_row.CompanyName}. Titular: {_row.NewsHeadline}. Fecha (lista): {_row.FilingDate}. URL: {_articleUrl}\n\n");

        if (!string.IsNullOrWhiteSpace(summary))
            sb.Append("Resumen guardado:\n").Append(summary).Append("\n\n");
        else
            sb.Append("No hay resumen guardado aún.\n\n");

        if (!string.IsNullOrWhiteSpace(articleText))
            sb.Append("Texto del artículo (scrapeado):\n").Append(articleText).Append('\n');

        return sb.ToString();
    }

    private static List<(string Role, string Content)> TrimSummaryConversationForApi(
        IReadOnlyList<NewsSummaryChatMessage> ordered)
    {
        var list = ordered
            .Select(m => (Role: m.IsUser ? "user" : "assistant", Content: m.Content))
            .ToList();

        while (list.Count > MaxChatTurnsForApi)
            list.RemoveAt(0);

        while (list.Count > 0 && list[0].Role != "user")
            list.RemoveAt(0);

        return list;
    }

    private static SecFilingsDbContext OpenDb()
    {
        SecFilingsPaths.EnsureAppFolder();
        var options = new DbContextOptionsBuilder<SecFilingsDbContext>()
            .UseSqlite($"Data Source={SecFilingsPaths.GetDatabasePath()}")
            .Options;
        return new SecFilingsDbContext(options);
    }

    public sealed class ChatLineVm
    {
        public string Prefix { get; init; } = "";

        public string Body { get; init; } = "";
    }
}
