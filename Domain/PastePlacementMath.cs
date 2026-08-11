namespace CanvasApp.Wpf.Domain;

public static class PastePlacementMath
{
    public const double AnchorOffset = -16;
    public const double RepeatOffset = 18;
    public const double CellSpacing = 24;

    public static IReadOnlyList<WorldPoint> ArrangeBatch(
        WorldPoint anchor,
        IReadOnlyList<WorldSize> sizes,
        int repeatIndex = 0)
    {
        if (sizes.Count == 0)
        {
            return Array.Empty<WorldPoint>();
        }

        if (sizes.Any(size => size.Width <= 0 || size.Height <= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(sizes), "Pasted item sizes must be positive.");
        }

        var columns = Math.Min(4, Math.Max(1, (int)Math.Ceiling(Math.Sqrt(sizes.Count))));
        var cellWidth = sizes.Max(size => size.Width) + CellSpacing;
        var cellHeight = sizes.Max(size => size.Height) + CellSpacing;
        var repeatedOffset = Math.Max(0, repeatIndex) * RepeatOffset;
        var origin = new WorldPoint(
            anchor.X + AnchorOffset + repeatedOffset,
            anchor.Y + AnchorOffset + repeatedOffset);

        return sizes
            .Select((_, index) => new WorldPoint(
                origin.X + (index % columns) * cellWidth,
                origin.Y + (index / columns) * cellHeight))
            .ToArray();
    }
}
