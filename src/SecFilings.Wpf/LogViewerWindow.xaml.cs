using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using SecFilings.Core.Logging;

namespace SecFilings.Wpf;

public partial class LogViewerWindow : Window
{
    private bool _suppressComboEvent;

    public LogViewerWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => LoadFileListAndContent();
    }

    private void LoadFileListAndContent()
    {
        var files = SecFilingsLog.ListLogFilesDescending();
        _suppressComboEvent = true;
        try
        {
            LogFileCombo.Items.Clear();
            foreach (var path in files)
                LogFileCombo.Items.Add(path);

            if (LogFileCombo.Items.Count == 0)
            {
                PathText.Text = SecFilingsLog.GetLogsDirectory();
                LogText.Text = "(Aún no hay ficheros de registro. Reproduce el error o usa la app y pulsa Recargar.)";
                return;
            }

            var today = SecFilingsLog.GetTodayLogPath();
            var pick = files.FirstOrDefault(f => string.Equals(f, today, StringComparison.OrdinalIgnoreCase))
                       ?? files[0];
            var idx = LogFileCombo.Items.IndexOf(pick);
            LogFileCombo.SelectedIndex = idx >= 0 ? idx : 0;
        }
        finally
        {
            _suppressComboEvent = false;
        }

        if (LogFileCombo.Items.Count > 0)
            ReadSelectedFileIntoView();
    }

    private void LogFileCombo_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressComboEvent || LogFileCombo.SelectedItem is not string path)
            return;

        ReadFileIntoView(path);
    }

    private void ReloadButton_OnClick(object sender, RoutedEventArgs e) => ReadSelectedFileIntoView();

    private void ReadSelectedFileIntoView()
    {
        if (LogFileCombo.SelectedItem is string path)
            ReadFileIntoView(path);
    }

    private void ReadFileIntoView(string path)
    {
        PathText.Text = path;
        try
        {
            if (!File.Exists(path))
            {
                LogText.Text = "(El fichero no existe.)";
                return;
            }

            using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite);
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            LogText.Text = reader.ReadToEnd();
            LogText.CaretIndex = LogText.Text.Length;
        }
        catch (Exception ex)
        {
            LogText.Text = ex.ToString();
            SecFilingsLog.Error("LogViewerWindow.ReadFile", ex);
        }
    }
}
