using System.Configuration;
using System.Data;
using System.Windows;
using CanvasApp.Wpf.Runtime;
using CanvasApp.Wpf.Domain;
using CanvasApp.Wpf.UI;

namespace CanvasApp.Wpf;

public partial class App : Application
{
    private AppLifecycle? _lifecycle;

    public Session Session { get; } = new();

    public WindowManager? WindowManager { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            _lifecycle = new AppLifecycle();
            if (!_lifecycle.TryBecomePrimary(Dispatcher))
            {
                Shutdown();
                return;
            }

            ExternalDragTempStore.PrepareForSession();
            WindowManager = new WindowManager(Session);
            _lifecycle.ActivationRequested += OnSecondLaunchRequested;
            WindowManager.CreateInitialWindow();
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Canvas failed to start.\\n\\n{exception}",
                "Canvas startup error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(-1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _lifecycle?.Dispose();
        base.OnExit(e);
    }

    private void OnSecondLaunchRequested(object? sender, EventArgs e)
    {
        WindowManager?.CreateNewCanvasWindow();
    }
}

