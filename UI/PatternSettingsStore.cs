using System.Globalization;
using System.IO;

namespace CanvasApp.Wpf.UI;

internal readonly record struct PatternSettings(double Spacing, double Opacity);

internal static class PatternSettingsStore
{
    public const double DefaultSpacing = 12;
    public const double DefaultOpacity = 0.64;

    private const double MinSpacing = 1;
    private const double MaxSpacing = 30;
    private const double MinOpacity = 0;
    private const double MaxOpacity = 1;
    private const string FileName = "canvas.config";

    public static PatternSettings Load()
    {
        var defaults = new PatternSettings(DefaultSpacing, DefaultOpacity);

        try
        {
            var path = GetPath();
            if (!File.Exists(path))
            {
                return defaults;
            }

            var values = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            var line = File.ReadAllText(path).Trim();
            foreach (var part in line.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var separator = part.IndexOf('=');
                if (separator <= 0 || separator >= part.Length - 1)
                {
                    continue;
                }

                var key = part[..separator].Trim();
                var value = part[(separator + 1)..].Trim();
                if (double.TryParse(
                        value,
                        NumberStyles.Float,
                        CultureInfo.InvariantCulture,
                        out var parsed))
                {
                    values[key] = parsed;
                }
            }

            return new PatternSettings(
                values.TryGetValue("spacing", out var spacing)
                    ? Math.Clamp(spacing, MinSpacing, MaxSpacing)
                    : defaults.Spacing,
                values.TryGetValue("opacity", out var opacity)
                    ? Math.Clamp(opacity, MinOpacity, MaxOpacity)
                    : defaults.Opacity);
        }
        catch (IOException)
        {
            return defaults;
        }
        catch (UnauthorizedAccessException)
        {
            return defaults;
        }
    }

    public static void Save(double spacing, double opacity)
    {
        try
        {
            var normalizedSpacing = Math.Clamp(spacing, MinSpacing, MaxSpacing);
            var normalizedOpacity = Math.Clamp(opacity, MinOpacity, MaxOpacity);
            var line = string.Create(
                CultureInfo.InvariantCulture,
                $"spacing={normalizedSpacing:0.##};opacity={normalizedOpacity:0.##}");
            File.WriteAllText(GetPath(), line);
        }
        catch (IOException)
        {
            // A read-only publish directory should not prevent the app from starting.
        }
        catch (UnauthorizedAccessException)
        {
            // A read-only publish directory should not prevent the app from starting.
        }
    }

    private static string GetPath() => Path.Combine(AppContext.BaseDirectory, FileName);
}
