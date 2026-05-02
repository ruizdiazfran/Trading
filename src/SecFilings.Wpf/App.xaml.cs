using System.Windows;
using System.Windows.Threading;
using SecFilings.Core;
using SecFilings.Core.Logging;

namespace SecFilings.Wpf;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        SecFilingsPaths.EnsureAppFolder();
        AppTheme.Initialize(this);
        SecFilingsLog.Info("Aplicación iniciada.");

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        base.OnStartup(e);
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        SecFilingsLog.Error("Excepción no capturada en el hilo de interfaz (Dispatcher)", e.Exception);
        e.Handled = true;

        try
        {
            MessageBox.Show(
                $"Se produjo un error y la aplicación puede haber quedado en estado inestable.\n\n" +
                $"{e.Exception.Message}\n\n" +
                $"Registro guardado en:\n{SecFilingsLog.GetTodayLogPath()}",
                "SecFilings — error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        catch
        {
            // ignorar fallos al mostrar el cuadro de diálogo
        }
    }

    private static void OnUnhandledException(object? sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
            SecFilingsLog.Error("UnhandledException (AppDomain)", ex);
    }

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        SecFilingsLog.Error("UnobservedTaskException", e.Exception);
        e.SetObserved();
    }
}
