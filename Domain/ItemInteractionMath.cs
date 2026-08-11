namespace CanvasApp.Wpf.Domain;

[Flags]
public enum ResizeEdges
{
    Left = 1,
    Right = 2,
    Top = 4,
    Bottom = 8,
    TopLeft = Top | Left,
    TopRight = Top | Right,
    BottomLeft = Bottom | Left,
    BottomRight = Bottom | Right
}

public readonly record struct ItemResizeResult(WorldPoint Position, WorldSize Size);

public static class ItemInteractionMath
{
    public const double MinimumItemWidth = 80;
    public const double MinimumItemHeight = 56;

    public static WorldSize ResizeMedia(WorldSize original, double deltaWidth, double deltaHeight)
    {
        return ResizeMediaBounds(
            new WorldPoint(0, 0),
            original,
            deltaWidth,
            deltaHeight,
            ResizeEdges.BottomRight).Size;
    }

    public static ItemResizeResult ResizeMediaBounds(
        WorldPoint originalPosition,
        WorldSize originalSize,
        double deltaX,
        double deltaY,
        ResizeEdges edges)
    {
        if (originalSize.Width <= 0 || originalSize.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(originalSize), "Media size must be positive.");
        }

        var left = originalPosition.X;
        var right = originalPosition.X + originalSize.Width;
        var top = originalPosition.Y;
        var bottom = originalPosition.Y + originalSize.Height;
        var aspectRatio = originalSize.Width / originalSize.Height;

        if (edges is ResizeEdges.Left or ResizeEdges.Right)
        {
            var requestedWidth = edges == ResizeEdges.Left
                ? right - (left + deltaX)
                : right + deltaX - left;
            var scale = ClampMediaScale(requestedWidth / originalSize.Width, originalSize);
            var width = originalSize.Width * scale;
            var height = width / aspectRatio;
            var centerY = (top + bottom) / 2;

            if (edges == ResizeEdges.Left)
            {
                left = right - width;
            }
            else
            {
                right = left + width;
            }

            top = centerY - height / 2;
            bottom = centerY + height / 2;
            return new ItemResizeResult(new WorldPoint(left, top), new WorldSize(width, height));
        }

        if (edges is ResizeEdges.Top or ResizeEdges.Bottom)
        {
            var requestedHeight = edges == ResizeEdges.Top
                ? bottom - (top + deltaY)
                : bottom + deltaY - top;
            var scale = ClampMediaScale(requestedHeight / originalSize.Height, originalSize);
            var width = originalSize.Width * scale;
            var height = width / aspectRatio;
            var centerX = (left + right) / 2;

            if (edges == ResizeEdges.Top)
            {
                top = bottom - height;
            }
            else
            {
                bottom = top + height;
            }

            left = centerX - width / 2;
            right = centerX + width / 2;
            return new ItemResizeResult(new WorldPoint(left, top), new WorldSize(width, height));
        }

        var anchorX = edges.HasFlag(ResizeEdges.Left) ? right : left;
        var anchorY = edges.HasFlag(ResizeEdges.Top) ? bottom : top;
        var currentX = edges.HasFlag(ResizeEdges.Left)
            ? left + deltaX
            : right + deltaX;
        var currentY = edges.HasFlag(ResizeEdges.Top)
            ? top + deltaY
            : bottom + deltaY;
        var requestedCornerWidth = edges.HasFlag(ResizeEdges.Left)
            ? anchorX - currentX
            : currentX - anchorX;
        var requestedCornerHeight = edges.HasFlag(ResizeEdges.Top)
            ? anchorY - currentY
            : currentY - anchorY;
        var cornerScale = ClampMediaScale(
            Math.Max(
                requestedCornerWidth / originalSize.Width,
                requestedCornerHeight / originalSize.Height),
            originalSize);
        var cornerWidth = originalSize.Width * cornerScale;
        var cornerHeight = originalSize.Height * cornerScale;

        left = edges.HasFlag(ResizeEdges.Left) ? anchorX - cornerWidth : anchorX;
        top = edges.HasFlag(ResizeEdges.Top) ? anchorY - cornerHeight : anchorY;
        return new ItemResizeResult(
            new WorldPoint(left, top),
            new WorldSize(cornerWidth, cornerHeight));
    }

    public static ItemResizeResult ResizeTextBounds(
        WorldPoint originalPosition,
        WorldSize originalSize,
        double deltaX,
        double deltaY,
        ResizeEdges edges)
    {
        var left = originalPosition.X;
        var right = originalPosition.X + originalSize.Width;
        var top = originalPosition.Y;
        var bottom = originalPosition.Y + originalSize.Height;

        if (edges.HasFlag(ResizeEdges.Left))
        {
            left += deltaX;
        }

        if (edges.HasFlag(ResizeEdges.Right))
        {
            right += deltaX;
        }

        if (edges.HasFlag(ResizeEdges.Top))
        {
            top += deltaY;
        }

        if (edges.HasFlag(ResizeEdges.Bottom))
        {
            bottom += deltaY;
        }

        var width = Math.Max(MinimumItemWidth, right - left);
        if (edges.HasFlag(ResizeEdges.Left))
        {
            left = right - width;
        }
        else
        {
            right = left + width;
        }

        var height = Math.Max(MinimumItemHeight, bottom - top);
        if (edges.HasFlag(ResizeEdges.Top))
        {
            top = bottom - height;
        }
        else
        {
            bottom = top + height;
        }

        return new ItemResizeResult(
            new WorldPoint(left, top),
            new WorldSize(width, height));
    }

    private static double ClampMediaScale(double scale, WorldSize originalSize)
    {
        var minimumScale = Math.Max(
            MinimumItemWidth / originalSize.Width,
            MinimumItemHeight / originalSize.Height);
        return Math.Max(scale, minimumScale);
    }
}
