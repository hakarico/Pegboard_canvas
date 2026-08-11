using System.Windows;
using CanvasApp.Wpf.Domain;

namespace CanvasApp.Wpf.Runtime;

public sealed class WindowManager
{
    private readonly Session _session;
    private readonly Dictionary<Guid, MainWindow> _windows = new();

    public WindowManager(Session session)
    {
        _session = session;
    }

    public MainWindow CreateInitialWindow()
    {
        return CreateWindow(_session.CreateWindowForNewCanvas());
    }

    public MainWindow CreateNewCanvasWindow()
    {
        var window = CreateWindow(_session.CreateWindowForNewCanvas());
        window.Activate();
        return window;
    }

    public MainWindow CreateWindowForCanvas(
        CanvasModel canvas,
        Point? screenPoint = null,
        Point? anchorOffset = null)
    {
        var window = CreateWindow(_session.CreateWindow(canvas), screenPoint, anchorOffset);
        window.Activate();
        return window;
    }

    private MainWindow CreateWindow(
        WindowViewState viewState,
        Point? screenPoint = null,
        Point? anchorOffset = null)
    {
        var window = new MainWindow(_session, viewState, TearOutCanvas);
        _windows.Add(viewState.Id, window);
        window.Closed += Window_OnClosed;
        if (System.Windows.Application.Current.MainWindow is null)
        {
            System.Windows.Application.Current.MainWindow = window;
        }

        if (screenPoint is Point point)
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            var offset = anchorOffset ?? new Point(window.Width / 2, window.Height / 2);
            window.Left = point.X - offset.X;
            window.Top = point.Y - offset.Y;
        }

        window.Show();
        return window;
    }

    private void TearOutCanvas(CanvasModel canvas, Point screenPoint, Point anchorOffset)
    {
        CreateWindowForCanvas(canvas, screenPoint, anchorOffset);
    }

    private void Window_OnClosed(object? sender, EventArgs e)
    {
        if (sender is not MainWindow window)
        {
            return;
        }

        _windows.Remove(window.ViewState.Id);
        _session.CloseWindow(window.ViewState);

        if (_session.Windows.Count == 0)
        {
            System.Windows.Application.Current.Shutdown();
        }
    }
}
