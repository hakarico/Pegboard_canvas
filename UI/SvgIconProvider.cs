using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Xml.Linq;
using VectorPath = System.Windows.Shapes.Path;

namespace CanvasApp.Wpf.UI;

/// <summary>
/// Loads the small, user-supplied SVG icon set into native WPF Path visuals.
/// The files contain simple SVG path geometry, so a web runtime or an SVG
/// rendering dependency is unnecessary.
/// </summary>
internal static class SvgIconProvider
{
    private static readonly ConcurrentDictionary<string, SvgIconDefinition> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static VectorPath CreateIcon(string fileName, double size)
    {
        var icon = new VectorPath
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        Apply(icon, fileName, size);
        return icon;
    }

    public static void Apply(Button button, string fileName, double size)
    {
        button.Content = CreateButtonIcon(fileName, size);
    }

    public static void Apply(
        Button button,
        string fileName,
        double size,
        Color mainColor)
    {
        button.Content = CreateButtonIcon(fileName, size, mainColor);
    }

    public static void Preload(params string[] fileNames)
    {
        foreach (var fileName in fileNames)
        {
            Cache.GetOrAdd(fileName, Load);
        }
    }

    public static void Apply(VectorPath target, string fileName, double size)
    {
        var definition = Cache.GetOrAdd(fileName, Load);
        target.Data = definition.Geometry;
        target.Width = size;
        target.Height = size;
        target.Stretch = Stretch.Uniform;
        target.Fill = Brushes.Transparent;
        target.Stroke = new SolidColorBrush(Color.FromArgb(214, 224, 231, 234));
        target.StrokeThickness = definition.StrokeWidth;
        target.StrokeLineJoin = definition.LineJoin;
        target.StrokeStartLineCap = definition.LineCap;
        target.StrokeEndLineCap = definition.LineCap;
    }

    private static FrameworkElement CreateButtonIcon(
        string fileName,
        double size,
        Color? mainColor = null)
    {
        var definition = Cache.GetOrAdd(fileName, Load);
        return CreatePath(
            definition.Geometry,
            size,
            new SolidColorBrush(mainColor ?? Color.FromArgb(214, 224, 231, 234)),
            definition.StrokeWidth,
            definition);
    }

    private static VectorPath CreatePath(
        Geometry geometry,
        double size,
        Brush stroke,
        double strokeThickness,
        SvgIconDefinition definition)
    {
        return new VectorPath
        {
            Data = geometry,
            Width = size,
            Height = size,
            Stretch = Stretch.Uniform,
            Fill = Brushes.Transparent,
            Stroke = stroke,
            StrokeThickness = strokeThickness,
            StrokeLineJoin = definition.LineJoin,
            StrokeStartLineCap = definition.LineCap,
            StrokeEndLineCap = definition.LineCap,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
    }

    private static SvgIconDefinition Load(string fileName)
    {
        var path = System.IO.Path.Combine(AppContext.BaseDirectory, "icon", fileName);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"SVG icon was not copied to the application output: {path}", path);
        }

        var document = XDocument.Load(path, LoadOptions.PreserveWhitespace);
        var root = document.Root ?? throw new InvalidDataException($"SVG icon has no root element: {path}");
        var geometryGroup = new GeometryGroup
        {
            FillRule = FillRule.EvenOdd
        };
        foreach (var pathElement in root.Descendants().Where(element => element.Name.LocalName == "path"))
        {
            var data = pathElement.Attribute("d")?.Value;
            if (string.IsNullOrWhiteSpace(data))
            {
                continue;
            }

            var stroke = pathElement.Attribute("stroke")?.Value;
            var fill = pathElement.Attribute("fill")?.Value;
            if (string.Equals(stroke, "none", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(fill, "none", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                var geometry = Geometry.Parse(data);
                geometryGroup.Children.Add(geometry);
            }
            catch (FormatException exception)
            {
                throw new InvalidDataException($"Unsupported SVG path geometry in {path}", exception);
            }
        }

        if (geometryGroup.Children.Count == 0)
        {
            throw new InvalidDataException($"SVG icon contains no drawable paths: {path}");
        }

        geometryGroup.Freeze();
        return new SvgIconDefinition(
            geometryGroup,
            ParseStrokeWidth(root.Attribute("stroke-width")?.Value),
            ParseLineJoin(root.Attribute("stroke-linejoin")?.Value),
            ParseLineCap(root.Attribute("stroke-linecap")?.Value));
    }

    private static double ParseStrokeWidth(string? value)
    {
        return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result) && result > 0
            ? result
            : 1.5;
    }

    private static PenLineJoin ParseLineJoin(string? value)
    {
        return value?.ToLowerInvariant() switch
        {
            "bevel" => PenLineJoin.Bevel,
            "miter" => PenLineJoin.Miter,
            _ => PenLineJoin.Round
        };
    }

    private static PenLineCap ParseLineCap(string? value)
    {
        return value?.ToLowerInvariant() switch
        {
            "flat" => PenLineCap.Flat,
            "square" => PenLineCap.Square,
            _ => PenLineCap.Round
        };
    }

    private sealed record SvgIconDefinition(
        Geometry Geometry,
        double StrokeWidth,
        PenLineJoin LineJoin,
        PenLineCap LineCap);
}
