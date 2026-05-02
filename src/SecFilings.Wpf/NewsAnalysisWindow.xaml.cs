using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using Microsoft.EntityFrameworkCore;
using SecFilings.Core;
using SecFilings.Core.Analysis;
using SecFilings.Core.Configuration;
using SecFilings.Core.Logging;
using SecFilings.Core.Persistence;

namespace SecFilings.Wpf;

public partial class NewsAnalysisWindow : Window
{
    private const int MaxChatTurnsForApi = 24;

    private readonly FilingRowView _row;
    private readonly string _httpUserAgent;
    private readonly AnthropicOptions _anthropic;
    private readonly ObservableCollection<ChatLineVm> _chatLines = new();

    private bool _suppressHistoryEvent;
    private string _articleUrl = "";

    public NewsAnalysisWindow(
        FilingRowView row,
        AnthropicOptions anthropic,
        string httpUserAgent,
        AnalysisLens? initialLens = null)
    {
        _row = row;
        _anthropic = anthropic;
        _httpUserAgent = httpUserAgent;
        InitializeComponent();

        if (initialLens == AnalysisLens.Risk)
            LensB.IsChecked = true;

        ChatList.ItemsSource = _chatLines;
        HeaderText.Text =
            $"{row.CompanyName} · {row.NewsHeadline} · {row.FilingDate:yyyy-MM-dd}";
        _articleUrl = row.ViewerUrl ?? "";
    }

    private async void NewsAnalysisWindow_OnLoaded(object sender, RoutedEventArgs e)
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

            await RefreshHistoryAsync().ConfigureAwait(true);
            await ShowLatestForCurrentLensAsync().ConfigureAwait(true);
            await ReloadChatAsync().ConfigureAwait(true);

            if (string.IsNullOrWhiteSpace(_anthropic.ApiKey))
            {
                RunButton.IsEnabled = false;
                SendQuestionButton.IsEnabled = false;
                var prev = ArticleHintText.Text?.Trim() ?? "";
                var extra =
                    "Sin Anthropic:ApiKey no se puede analizar ni chatear; puedes descargar el texto del artículo.";
                ArticleHintText.Text = string.IsNullOrEmpty(prev) ? extra : prev + "\n" + extra;
            }
        }
        catch (Exception ex)
        {
            SecFilingsLog.Error("NewsAnalysisWindow.OnLoaded", ex);
            ArticleHintText.Text = $"Error al cargar. Detalle en el registro.\n{ex.Message}";
            MessageBox.Show(this,
                $"{ex.Message}\n\nRegistro: {SecFilingsLog.GetTodayLogPath()}",
                "Análisis noticia",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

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
            ArticleHintText.Text = "Sin texto descargado aún. Pulsa «Actualizar texto» o abre antes la ventana de resumen.";
            return;
        }

        var at = item.ScrapedAtUtc;
        ArticleHintText.Text =
            at is null
                ? $"Texto descargado ({item.ScrapedPlainText.Length:N0} caracteres)."
                : $"Texto descargado el {at:yyyy-MM-dd HH:mm} UTC ({item.ScrapedPlainText.Length:N0} caracteres).";
    }

    private AnalysisLens CurrentLens => LensB.IsChecked == true ? AnalysisLens.Risk : AnalysisLens.Investor;

    private async void Lens_OnChecked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || HistoryCombo is null)
            return;

        try
        {
            await ShowLatestForCurrentLensAsync().ConfigureAwait(true);
            await ReloadChatAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            SecFilingsLog.Error("NewsAnalysisWindow.Lens_OnChecked", ex);
            MessageBox.Show(this,
                $"{ex.Message}\n\nRegistro: {SecFilingsLog.GetTodayLogPath()}",
                "Análisis noticia",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void HistoryCombo_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressHistoryEvent || HistoryCombo.SelectedItem is not AnalysisHistoryOption opt)
            return;

        ResultBox.Text = opt.Body;
        SavedHintText.Text = $"Guardado el {opt.AtLocal:yyyy-MM-dd HH:mm} (UTC {opt.AtUtc:yyyy-MM-dd HH:mm}Z) · modelo {opt.Model ?? "—"}";
    }

    private async Task RefreshHistoryAsync()
    {
        if (HistoryCombo is null)
            return;

        await using var db = OpenDb();
        var rows = await db.NewsAnalyses
            .AsNoTracking()
            .Where(a => a.CompanyNewsItemId == _row.CompanyNewsItemId)
            .OrderByDescending(a => a.CreatedAtUtc)
            .ToListAsync()
            .ConfigureAwait(true);

        _suppressHistoryEvent = true;
        try
        {
            HistoryCombo.Items.Clear();
            foreach (var a in rows)
            {
                var lens = (AnalysisLens)a.Lens;
                var label = $"{a.CreatedAtUtc:yyyy-MM-dd HH:mm} UTC — {LensLabel(lens)}";
                HistoryCombo.Items.Add(new AnalysisHistoryOption(
                    a.Id,
                    a.CreatedAtUtc,
                    TimeZoneInfo.ConvertTimeFromUtc(a.CreatedAtUtc, TimeZoneInfo.Local),
                    a.ResultText,
                    a.Model,
                    label));
            }
        }
        finally
        {
            _suppressHistoryEvent = false;
        }

        if (HistoryCombo.Items.Count > 0)
            HistoryCombo.SelectedIndex = 0;
    }

    private async Task ShowLatestForCurrentLensAsync()
    {
        if (HistoryCombo is null || ResultBox is null)
            return;

        var lens = CurrentLens;
        await using var db = OpenDb();
        var a = await db.NewsAnalyses
            .AsNoTracking()
            .Where(x => x.CompanyNewsItemId == _row.CompanyNewsItemId && x.Lens == (int)lens)
            .OrderByDescending(x => x.CreatedAtUtc)
            .FirstOrDefaultAsync()
            .ConfigureAwait(true);

        if (a is null)
        {
            ResultBox.Text = $"(No hay análisis guardado para {LensLabel(lens)}. Pulsa «Analizar».)";
            SavedHintText.Text = "";
            return;
        }

        _suppressHistoryEvent = true;
        try
        {
            for (var i = 0; i < HistoryCombo.Items.Count; i++)
            {
                if (HistoryCombo.Items[i] is AnalysisHistoryOption o && o.Id == a.Id)
                {
                    HistoryCombo.SelectedIndex = i;
                    break;
                }
            }
        }
        finally
        {
            _suppressHistoryEvent = false;
        }

        ResultBox.Text = a.ResultText;
        SavedHintText.Text =
            $"Último guardado para este enfoque: {a.CreatedAtUtc:yyyy-MM-dd HH:mm} UTC · modelo {a.Model ?? "—"}";
    }

    private async Task ReloadChatAsync()
    {
        if (ChatList is null)
            return;

        await using var db = OpenDb();
        var lens = (int)CurrentLens;
        var msgs = await db.NewsAnalysisChatMessages
            .AsNoTracking()
            .Where(m => m.CompanyNewsItemId == _row.CompanyNewsItemId && m.Lens == lens)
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
            SecFilingsLog.Error("NewsAnalysisWindow.RefreshArticle_OnClick", ex);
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
            SecFilingsLog.Error("NewsAnalysisWindow.OpenBrowser_OnClick", ex);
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
            SecFilingsLog.Error("NewsAnalysisWindow.ScrapeAndPersistAsync", ex);
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private void CopyAnalysis_OnClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(ResultBox.Text))
            return;
        Clipboard.SetText(ResultBox.Text);
        SavedHintText.Text = "Análisis copiado al portapapeles.";
    }

    private void Close_OnClick(object sender, RoutedEventArgs e) => Close();

    private async void RunButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_anthropic.ApiKey))
        {
            MessageBox.Show(this,
                "Configura Anthropic:ApiKey para generar análisis.",
                "Análisis",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var lens = CurrentLens;

        RunButton.IsEnabled = false;
        ResultBox.Text = "Analizando…";

        try
        {
            await using var db = OpenDb();
            var item = await db.CompanyNewsItems.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == _row.CompanyNewsItemId)
                .ConfigureAwait(true);

            var text = item?.ScrapedPlainText ?? "";
            if (string.IsNullOrWhiteSpace(text))
            {
                MessageBox.Show(this,
                    "No hay texto del artículo descargado. Pulsa «Actualizar texto» o genera el resumen en la otra ventana.",
                    "Análisis",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                ResultBox.Text = "(Sin texto para analizar.)";
                return;
            }

            using var claude = new ClaudeAnalysisClient(_anthropic);
            var result = await claude.AnalyzeNewsArticleAsync(lens, text, CancellationToken.None).ConfigureAwait(true);
            ResultBox.Text = result;

            db.NewsAnalyses.Add(new NewsAnalysis
            {
                CompanyNewsItemId = _row.CompanyNewsItemId,
                Lens = (int)lens,
                ResultText = result,
                Model = _anthropic.Model,
                CreatedAtUtc = DateTime.UtcNow,
            });
            await db.SaveChangesAsync().ConfigureAwait(true);

            await RefreshHistoryAsync().ConfigureAwait(true);
            SavedHintText.Text = "Análisis guardado en la base local.";
        }
        catch (Exception ex)
        {
            SecFilingsLog.Error("NewsAnalysisWindow.RunButton_OnClick", ex);
            ResultBox.Text = ex.ToString();
            MessageBox.Show(this,
                $"{ex.Message}\n\nRegistro: {SecFilingsLog.GetTodayLogPath()}",
                "Análisis",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        finally
        {
            RunButton.IsEnabled = true;
        }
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
            var lens = (int)CurrentLens;
            var now = DateTime.UtcNow;

            db.NewsAnalysisChatMessages.Add(new NewsAnalysisChatMessage
            {
                CompanyNewsItemId = _row.CompanyNewsItemId,
                Lens = lens,
                IsUser = true,
                Content = text,
                Model = null,
                CreatedAtUtc = now,
            });
            await db.SaveChangesAsync().ConfigureAwait(true);

            var ordered = await db.NewsAnalysisChatMessages
                .AsNoTracking()
                .Where(m => m.CompanyNewsItemId == _row.CompanyNewsItemId && m.Lens == lens)
                .OrderBy(m => m.CreatedAtUtc)
                .ToListAsync()
                .ConfigureAwait(true);

            var apiMessages = TrimConversationForApi(ordered);
            var system = await BuildFollowUpSystemPromptAsync(db, lens).ConfigureAwait(true);

            using var claude = new ClaudeAnalysisClient(_anthropic);
            var reply = await claude.FollowUpChatAsync(system, apiMessages, CancellationToken.None).ConfigureAwait(true);

            db.NewsAnalysisChatMessages.Add(new NewsAnalysisChatMessage
            {
                CompanyNewsItemId = _row.CompanyNewsItemId,
                Lens = lens,
                IsUser = false,
                Content = reply,
                Model = _anthropic.Model,
                CreatedAtUtc = DateTime.UtcNow,
            });
            await db.SaveChangesAsync().ConfigureAwait(true);

            if (QuestionTextBox is not null)
                QuestionTextBox.Text = "";
            await ReloadChatAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            SecFilingsLog.Error("NewsAnalysisWindow.SendQuestion_OnClick", ex);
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

    private async Task<string> BuildFollowUpSystemPromptAsync(SecFilingsDbContext db, int lensInt)
    {
        var latest = await db.NewsAnalyses
            .AsNoTracking()
            .Where(a => a.CompanyNewsItemId == _row.CompanyNewsItemId && a.Lens == lensInt)
            .OrderByDescending(a => a.CreatedAtUtc)
            .Select(a => a.ResultText)
            .FirstOrDefaultAsync()
            .ConfigureAwait(true);

        var analysis = latest ?? "";
        if (analysis.Length > 14_000)
            analysis = analysis[..14_000] + "\n\n[…truncado…]";

        var article = await db.CompanyNewsItems
            .AsNoTracking()
            .Where(n => n.Id == _row.CompanyNewsItemId)
            .Select(n => new { n.ScrapedPlainText, n.GeneratedSummarySpanish })
            .FirstOrDefaultAsync()
            .ConfigureAwait(true);

        var articleText = article?.ScrapedPlainText ?? "";
        if (articleText.Length > 10_000)
            articleText = articleText[..10_000] + "\n\n[…truncado…]";

        var summary = article?.GeneratedSummarySpanish ?? "";
        if (summary.Length > 6_000)
            summary = summary[..6_000] + "\n\n[…truncado…]";

        var lensName = lensInt == (int)AnalysisLens.Risk ? "B Riesgos" : "A Inversor";
        var sb = new System.Text.StringBuilder();
        sb.Append(
            "Respondes en español. El usuario hace preguntas sobre una noticia de prensa y su análisis (enfoque A/B). " +
            "No inventes cifras ni hechos no respaldados por el contexto.\n\n");
        sb.Append(
            $"Empresa: {_row.CompanyName}. Titular: {_row.NewsHeadline}. Fecha (lista): {_row.FilingDate}. URL: {_articleUrl}\n");
        sb.Append($"Enfoque del análisis principal: {lensName}.\n\n");

        if (!string.IsNullOrWhiteSpace(summary))
            sb.Append("Resumen guardado (Claude):\n").Append(summary).Append("\n\n");

        if (!string.IsNullOrWhiteSpace(articleText))
            sb.Append("Texto del artículo scrapeado (referencia):\n").Append(articleText).Append("\n\n");
        else
            sb.Append("No hay texto de artículo scrapeado.\n\n");

        if (!string.IsNullOrWhiteSpace(analysis))
            sb.Append("Análisis previo guardado:\n").Append(analysis).Append('\n');
        else
            sb.Append("No hay análisis guardado aún en este enfoque.\n");

        return sb.ToString();
    }

    private static List<(string Role, string Content)> TrimConversationForApi(
        IReadOnlyList<NewsAnalysisChatMessage> ordered)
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

    private static string LensLabel(AnalysisLens lens) =>
        lens == AnalysisLens.Risk ? "B Riesgos" : "A Inversor";

    private static SecFilingsDbContext OpenDb()
    {
        SecFilingsPaths.EnsureAppFolder();
        var options = new DbContextOptionsBuilder<SecFilingsDbContext>()
            .UseSqlite($"Data Source={SecFilingsPaths.GetDatabasePath()}")
            .Options;
        return new SecFilingsDbContext(options);
    }

    private sealed record AnalysisHistoryOption(
        int Id,
        DateTime AtUtc,
        DateTime AtLocal,
        string Body,
        string? Model,
        string Caption)
    {
        public override string ToString() => Caption;
    }

    public sealed class ChatLineVm
    {
        public string Prefix { get; init; } = "";

        public string Body { get; init; } = "";
    }
}
