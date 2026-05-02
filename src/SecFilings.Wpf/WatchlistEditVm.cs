using System.ComponentModel;

namespace SecFilings.Wpf;

public sealed class WatchlistEditVm : INotifyPropertyChanged
{
    public int Id { get; init; }

    public string Cik { get; init; } = "";

    private string _displayName = "";
    private string? _ticker;
    private bool _isEnabled;

    public string DisplayName
    {
        get => _displayName;
        set
        {
            if (_displayName == value)
                return;
            _displayName = value;
            OnPropertyChanged(nameof(DisplayName));
        }
    }

    public string? Ticker
    {
        get => _ticker;
        set
        {
            if (_ticker == value)
                return;
            _ticker = value;
            OnPropertyChanged(nameof(Ticker));
        }
    }

    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (_isEnabled == value)
                return;
            _isEnabled = value;
            OnPropertyChanged(nameof(IsEnabled));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged(string name) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
