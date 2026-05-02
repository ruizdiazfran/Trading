using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.EntityFrameworkCore;
using SecFilings.Core;
using SecFilings.Core.Analysis;
using SecFilings.Core.Configuration;
using SecFilings.Core.Logging;
using SecFilings.Core.Persistence;
using SecFilings.Core.SecApi;

namespace SecFilings.Wpf;

public partial class AnalysisWindow : Window
{
    private const int MaxChatTurnsForApi = 24;

    private readonly FilingRowView _row;
    private readonly string _userAgent;
    private readonly AnthropicOptions _anthropic;
    private readonly ObservableCollection<ChatLineVm> _chatLines = new();

    private bool _suppressHistoryEvent;

    public AnalysisWindow(FilingRowView row, string userAgent, AnthropicOptions anthropic, AnalysisLens? initialLens = null)
    {
        _row = row;
        _userAgent = userAgent;
        _anthropic = anthropic;
        InitializeComponent();
        if (initialLens == AnalysisLens.Risk)
            LensB.IsChecked = true;

        ChatList.ItemsSource = _chatLines;
        HeaderText.Text =
            $"{row.CompanyName} · {row.Form} · {row.FilingDate:yyyy-MM-dd} · {row.PrimaryDocument}";
    }

    private async void AnalysisWindow_OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await using var db = OpenDb();
            await db.Database.MigrateAsync().ConfigureAwait(true);
            await RefreshHistoryAsync().ConfigureAwait(true);
            await ShowLatestForCurrentLensAsync().ConfigureAwait(true);
            await ReloadChatAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            SecFilingsLog.Error("AnalysisWindow.OnLoaded (historial / migración)", ex);
            ResultBox.Text = $"Error al cargar el historial. Detalle en el registro.\n\n{ex.Message}";
            MessageBox.Show(this,
                $"{ex.Message}\n\nRegistro: {SecFilingsLog.GetTodayLogPath()}",
                "Análisis",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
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
            SecFilingsLog.Error("AnalysisWindow.Lens_OnChecked", ex);
            MessageBox.Show(this,
                $"{ex.Message}\n\nRegistro: {SecFilingsLog.GetTodayLogPath()}",
                "Análisis",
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
        var rows = await db.FilingAnalyses
            .AsNoTracking()
            .Where(a => a.FilingRecordId == _row.Id)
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
        var a = await db.FilingAnalyses
            .AsNoTracking()
            .Where(x => x.FilingRecordId == _row.Id && x.Lens == (int)lens)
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
        var msgs = await db.FilingAnalysisChatMessages
            .AsNoTracking()
            .Where(m => m.FilingRecordId == _row.Id && m.Lens == lens)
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

    private async void SendQuestion_OnClick(object sender, RoutedEventArgs e)
    {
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

            db.FilingAnalysisChatMessages.Add(new FilingAnalysisChatMessage
            {
                FilingRecordId = _row.Id,
                Lens = lens,
                IsUser = true,
                Content = text,
                Model = null,
                CreatedAtUtc = now,
            });
            await db.SaveChangesAsync().ConfigureAwait(true);

            var ordered = await db.FilingAnalysisChatMessages
                .AsNoTracking()
                .Where(m => m.FilingRecordId == _row.Id && m.Lens == lens)
                .OrderBy(m => m.CreatedAtUtc)
                .ToListAsync()
                .ConfigureAwait(true);

            var apiMessages = TrimConversationForApi(ordered);
            var system = await BuildFollowUpSystemPromptAsync(db, lens).ConfigureAwait(true);

            using var claude = new ClaudeAnalysisClient(_anthropic);
            var reply = await claude.FollowUpChatAsync(system, apiMessages, CancellationToken.None).ConfigureAwait(true);

            db.FilingAnalysisChatMessages.Add(new FilingAnalysisChatMessage
            {
                FilingRecordId = _row.Id,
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
            SecFilingsLog.Error("AnalysisWindow.SendQuestion_OnClick", ex);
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
        var latest = await db.FilingAnalyses
            .AsNoTracking()
            .Where(a => a.FilingRecordId == _row.Id && a.Lens == lensInt)
            .OrderByDescending(a => a.CreatedAtUtc)
            .Select(a => a.ResultText)
            .FirstOrDefaultAsync()
            .ConfigureAwait(true);

        var analysis = latest ?? "";
        if (analysis.Length > 14_000)
            analysis = analysis[..14_000] + "\n\n[…truncado…]";

        var lensName = lensInt == (int)AnalysisLens.Risk ? "B Riesgos" : "A Inversor";
        return
            "Respondes en español. El usuario hace preguntas sobre un envío público ante la SEC (EDGAR). " +
            "No inventes cifras ni hechos no respaldados por el contexto que recibes.\n\n" +
            $"Empresa: {_row.CompanyName}. Formulario: {_row.Form}. Fecha de presentación: {_row.FilingDate}. Accession: {_row.AccessionNumber}.\n" +
            $"Enfoque del análisis principal: {lensName}.\n\n" +
            (string.IsNullOrWhiteSpace(analysis)
                ? "No hay análisis guardado aún en este enfoque; responde con prudencia y deja claro cuando falte contexto.\n"
                : "Análisis previo guardado (referencia, puede estar incompleto):\n" + analysis + "\n");
    }

    private static List<(string Role, string Content)> TrimConversationForApi(
        IReadOnlyList<FilingAnalysisChatMessage> ordered)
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

    private async void RunButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_row.PrimaryDocument))
        {
            MessageBox.Show(this,
                "No hay nombre de documento principal. Vuelve a sincronizar o abre el envío en sec.gov.",
                "Análisis",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var lens = CurrentLens;

        RunButton.IsEnabled = false;
        ResultBox.Text = "Descargando y analizando…";

        try
        {
            var url = SecEdgarUrls.BuildPrimaryDocumentUrl(_row.Cik10, _row.AccessionNumber, _row.PrimaryDocument);

            using var sec = new SecPrimaryDocumentClient(_userAgent);
            var (bytes, _) = await sec.DownloadAsync(url, CancellationToken.None).ConfigureAwait(true);

            await using var ms = new MemoryStream(bytes, writable: false);
            var text = await DocumentTextExtractor
                .ExtractTextAsync(ms, _row.PrimaryDocument, CancellationToken.None)
                .ConfigureAwait(true);

            using var claude = new ClaudeAnalysisClient(_anthropic);
            var result = await claude.AnalyzeAsync(lens, text, CancellationToken.None).ConfigureAwait(true);
            ResultBox.Text = result;

            await using var db = OpenDb();
            db.FilingAnalyses.Add(new FilingAnalysis
            {
                FilingRecordId = _row.Id,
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
            SecFilingsLog.Error("AnalysisWindow.RunButton_OnClick (descarga / Claude / guardado)", ex);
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
