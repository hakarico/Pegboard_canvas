namespace CanvasApp.Wpf.Domain;

public readonly record struct ViewPoint(double X, double Y);

public readonly record struct ViewportState(double PanX, double PanY, double Zoom);

public static class ViewportMath
{
    public const double MinZoom = 0.25;
    public const double MaxZoom = 4.0;
    public const double DefaultZoomStep = 1.1;

    public static WorldPoint ToWorld(ViewPoint viewPoint, ViewportState state)
    {
        var zoom = RequireZoom(state.Zoom);
        return new WorldPoint(
            (viewPoint.X - state.PanX) / zoom,
            (viewPoint.Y - state.PanY) / zoom);
    }

    public static ViewPoint ToView(WorldPoint worldPoint, ViewportState state)
    {
        var zoom = RequireZoom(state.Zoom);
        return new ViewPoint(
            worldPoint.X * zoom + state.PanX,
            worldPoint.Y * zoom + state.PanY);
    }

    public static ViewportState ZoomAround(ViewPoint anchor, ViewportState state, double factor)
    {
        if (factor <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(factor), "Zoom factor must be positive.");
        }

        var worldPoint = ToWorld(anchor, state);
        var zoom = ClampZoom(state.Zoom * factor);

        return new ViewportState(
            anchor.X - worldPoint.X * zoom,
            anchor.Y - worldPoint.Y * zoom,
            zoom);
    }

    public static double ClampZoom(double zoom)
    {
        return Math.Clamp(zoom, MinZoom, MaxZoom);
    }

    private static double RequireZoom(double zoom)
    {
        if (zoom <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(zoom), "Zoom must be positive.");
        }

        return zoom;
    }
}
