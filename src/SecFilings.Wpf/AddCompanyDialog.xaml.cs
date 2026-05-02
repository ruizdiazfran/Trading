using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SecFilings.Core.SecApi;

namespace SecFilings.Wpf;

public partial class AddCompanyDialog : Window
{
    private readonly string _userAgent;

    public AddCompanyDialog(string userAgent)
    {
        InitializeComponent();
        _userAgent = userAgent;
    }

    public string? ResultCik10 { get; private set; }

    public string? ResultDisplayName { get; private set; }

    public string? ResultTicker { get; private set; }

    private async void SearchButton_OnClick(object sender, RoutedEventArgs e)
    {
        var q = SearchBox.Text.Trim();
        if (string.IsNullOrEmpty(q))
        {
            MessageBox.Show(this, "Escribe un ticker o parte del nombre.", "Buscar", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        SearchButton.IsEnabled = false;
        try
        {
            using var dir = new SecCompanyTickerDirectory(_userAgent);
            await dir.EnsureLoadedAsync().ConfigureAwait(true);
            var hits = dir.Search(q, 50);
            ResultsList.ItemsSource = hits.ToList();
            if (hits.Count == 0)
                MessageBox.Show(this, "Sin resultados. Prueba otro texto o usa el CIK manual.", "Buscar", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Buscar en SEC", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            SearchButton.IsEnabled = true;
        }
    }

    private void ResultsList_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ResultsList.SelectedItem is not TickerEntry t)
            return;

        ManualCikBox.Text = t.Cik10;
        ManualNameBox.Text = t.Title;
        ManualTickerBox.Text = t.Ticker;
    }

    private void ResultsList_OnMouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ResultsList.SelectedItem is TickerEntry)
            Add_OnClick(sender, e);
    }

    private void Add_OnClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var rawCik = ManualCikBox.Text.Trim();
            if (string.IsNullOrEmpty(rawCik))
            {
                MessageBox.Show(this, "Indica un CIK.", "Añadir", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var cik10 = CikFormat.NormalizeTo10Digits(rawCik);
            var name = ManualNameBox.Text.Trim();
            if (string.IsNullOrEmpty(name))
            {
                MessageBox.Show(this, "Indica un nombre para la empresa.", "Añadir", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            ResultCik10 = cik10;
            ResultDisplayName = name;
            ResultTicker = string.IsNullOrWhiteSpace(ManualTickerBox.Text) ? null : ManualTickerBox.Text.Trim();
            DialogResult = true;
            Close();
        }
        catch (FormatException ex)
        {
            MessageBox.Show(this, ex.Message, "CIK", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Cancel_OnClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
