using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace CanvasApp.Wpf.Platform;

internal enum ResizeDirection
{
    Left = 1,
    Right = 2,
    Top = 3,
    TopLeft = 4,
    TopRight = 5,
    Bottom = 6,
    BottomLeft = 7,
    BottomRight = 8
}

internal static class NativeWindow
{
    private const int GwlStyle = -16;
    private const int GwlExStyle = -20;
    private const int WmSysCommand = 0x0112;
    private const int ScSize = 0xF000;
    private const long WsThickFrame = 0x00040000L;
    private const long WsMinimizeBox = 0x00020000L;
    private const long WsMaximizeBox = 0x00010000L;
    private const long WsExTransparent = 0x00000020L;
    private const long WsExNoActivate = 0x08000000L;
    private const long WsExToolWindow = 0x00000080L;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpFrameChanged = 0x0020;

    public static void ConfigureResizableFrame(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        var style = GetWindowLongPtr(handle, GwlStyle).ToInt64();
        style |= WsThickFrame | WsMinimizeBox | WsMaximizeBox;
        SetWindowLongPtr(handle, GwlStyle, new IntPtr(style));
        RefreshFrame(handle);
    }

    public static void BeginResize(Window window, ResizeDirection direction)
    {
        if (window.WindowState == WindowState.Maximized || window.ResizeMode == ResizeMode.NoResize)
        {
            return;
        }

        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        ReleaseCapture();
        SendMessage(handle, WmSysCommand, new IntPtr(ScSize + (int)direction), IntPtr.Zero);
    }

    public static Point GetCursorScreenPoint(Window referenceWindow)
    {
        if (!GetCursorPos(out var cursor))
        {
            var localPoint = Mouse.GetPosition(referenceWindow);
            return new Point(referenceWindow.Left + localPoint.X, referenceWindow.Top + localPoint.Y);
        }

        var localCursor = referenceWindow.PointFromScreen(new Point(cursor.X, cursor.Y));
        return new Point(referenceWindow.Left + localCursor.X, referenceWindow.Top + localCursor.Y);
    }

    public static void ConfigureClickThroughPreview(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        var style = GetWindowLongPtr(handle, GwlExStyle).ToInt64();
        style |= WsExTransparent | WsExNoActivate | WsExToolWindow;
        SetWindowLongPtr(handle, GwlExStyle, new IntPtr(style));
    }

    private static void RefreshFrame(IntPtr handle)
    {
        SetWindowPos(
            handle,
            IntPtr.Zero,
            0,
            0,
            0,
            0,
            SwpNoSize | SwpNoMove | SwpNoZOrder | SwpNoActivate | SwpFrameChanged);
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetCursorPos(out ScreenPoint point);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int x,
        int y,
        int width,
        int height,
        uint flags);

    [StructLayout(LayoutKind.Sequential)]
    private struct ScreenPoint
    {
        public int X;
        public int Y;
    }
}
