using System.Globalization;
using System.Windows;
using Microsoft.Extensions.Configuration;
using SecFilings.Core.Configuration;
using SecFilings.Core.Services;

namespace SecFilings.Wpf;

public partial class SettingsWindow : Window
{
    private readonly MainWindow _mainWindow;
    private IConfiguration _configSnapshot;

    public SettingsWindow(MainWindow mainWindow, int initialTabIndex = 0)
    {
        InitializeComponent();
        _mainWindow = mainWindow;
        _configSnapshot = mainWindow.Configuration;
        MainTab.SelectedIndex = Math.Clamp(initialTabIndex, 0, 3);
        Loaded += SettingsWindow_OnLoaded;
        Closed += (_, _) => FinnhubDailyUsageStore.PersistedUsageChanged -= OnFinnhubUsageChanged;
    }

    private void SettingsWindow_OnLoaded(object sender, RoutedEventArgs e)
    {
        LocalSettingsPathText.Text = $"Archivo local: {AppLocalSettingsPersistence.LocalFilePath}";
        FinnhubUsageFileText.Text = FinnhubDailyUsageStore.GetFilePath();

        UserAgentBox.Text = _configSnapshot["SecFilings:UserAgent"] ?? "";
        FinnhubKeyBox.Password = _configSnapshot["Finnhub:ApiKey"] ?? "";
        AlphaVantageKeyBox.Password = _configSnapshot["AlphaVantage:ApiKey"] ?? "";
        AnthropicKeyBox.Password = _configSnapshot["Anthropic:ApiKey"] ?? "";
        AnthropicModelBox.Text = _configSnapshot["Anthropic:Model"] ?? "";

        var maxEq = _configSnapshot.GetValue("MarketQuotes:MaxEquitySymbols", 20);
        MaxEquitySymbolsBox.Text = maxEq.ToString(CultureInfo.InvariantCulture);

        ReloadFinnhubQuotaFields();
        ReloadSessionCounters();
        FinnhubDailyUsageStore.PersistedUsageChanged += OnFinnhubUsageChanged;
    }

    private void OnFinnhubUsageChanged(object? sender, EventArgs e)
    {
        Dispatcher.Invoke(ReloadFinnhubQuotaFields);
    }

    private void ReloadFinnhubQuotaFields()
    {
        var store = FinnhubDailyUsageStore.LoadOrCreate();
        store.RollIfNewLocalDay();
        FinnhubDailyLimitBox.Text = store.DailyLimit.ToString(CultureInfo.InvariantCulture);
        FinnhubCountSummaryText.Text =
            $"{store.CountToday} / {store.DailyLimit}  (restantes: {store.RemainingToday})";
        FinnhubDateLabelText.Text = store.LastLocalDate;
    }

    private void ReloadSessionCounters()
    {
        SessionFrankfurterText.Text =
            $"Frankfurter (EUR/USD): {MarketQuotesSessionCounters.FrankfurterSuccessfulCalls} petición(es) correcta(s).";
        SessionCoinGeckoText.Text =
            $"CoinGecko (BTC): {MarketQuotesSessionCounters.CoinGeckoSuccessfulCalls} petición(es) correcta(s).";
        SessionFinnhubEquityText.Text =
            $"Finnhub (solo acciones en franja): {MarketQuotesSessionCounters.FinnhubEquitySuccessfulCalls} petición(es) correcta(s).";
    }

    private void FinnhubLimitSave_OnClick(object sender, RoutedEventArgs e)
    {
        var raw = FinnhubDailyLimitBox.Text.Trim();
        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var limit) ||
            limit < 1 ||
            limit > 999_999)
        {
            MessageBox.Show(this,
                "Indica un límite diario entero entre 1 y 999.999.",
                "Cuotas",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        var store = FinnhubDailyUsageStore.LoadOrCreate();
        store.RollIfNewLocalDay();
        store.DailyLimit = limit;
        store.Save();
        ReloadFinnhubQuotaFields();
        MessageBox.Show(this, "Límite Finnhub guardado.", "Cuotas", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void FinnhubResetToday_OnClick(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this,
                "¿Poner el contador de Finnhub de hoy a cero? (No cambia el límite diario.)",
                "Cuotas",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question,
                MessageBoxResult.No) != MessageBoxResult.Yes)
            return;

        var store = FinnhubDailyUsageStore.LoadOrCreate();
        store.ResetTodayCounter();
        ReloadFinnhubQuotaFields();
    }

    private void Save_OnClick(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(MaxEquitySymbolsBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var maxEq) ||
            maxEq < 1 ||
            maxEq > 500)
        {
            MessageBox.Show(this,
                "MaxEquitySymbols debe ser un entero entre 1 y 500.",
                "Mercado",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        var model = string.IsNullOrWhiteSpace(AnthropicModelBox.Text)
            ? (_configSnapshot["Anthropic:Model"] ?? "")
            : AnthropicModelBox.Text.Trim();

        try
        {
            if (int.TryParse(FinnhubDailyLimitBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var fhLimit) &&
                fhLimit is >= 1 and <= 999_999)
            {
                var st = FinnhubDailyUsageStore.LoadOrCreate();
                st.RollIfNewLocalDay();
                st.DailyLimit = fhLimit;
                st.Save();
            }

            var fhKey = string.IsNullOrWhiteSpace(FinnhubKeyBox.Password)
                ? (_configSnapshot["Finnhub:ApiKey"] ?? "")
                : FinnhubKeyBox.Password;
            var avKey = string.IsNullOrWhiteSpace(AlphaVantageKeyBox.Password)
                ? (_configSnapshot["AlphaVantage:ApiKey"] ?? "")
                : AlphaVantageKeyBox.Password;
            var anthKey = string.IsNullOrWhiteSpace(AnthropicKeyBox.Password)
                ? (_configSnapshot["Anthropic:ApiKey"] ?? "")
                : AnthropicKeyBox.Password;

            AppLocalSettingsPersistence.Save(
                UserAgentBox.Text,
                fhKey,
                avKey,
                anthKey,
                model,
                maxEq);

            _mainWindow.ReloadConfiguration();
            _configSnapshot = _mainWindow.Configuration;
            ReloadSessionCounters();
            MessageBox.Show(this,
                "Configuración guardada en appsettings.local.json. Las claves y el User-Agent se aplican de inmediato en la ventana principal.",
                "Configuración",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Guardar", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Close_OnClick(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
