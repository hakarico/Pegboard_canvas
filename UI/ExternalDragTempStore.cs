using System.IO;
using System.Windows.Media.Imaging;

namespace CanvasApp.Wpf.UI;

/// <summary>
/// Materializes session-only bitmap content when Windows external drag/drop
/// requires a real file path (for example, when dropping onto a script).
/// </summary>
internal static class ExternalDragTempStore
{
    private const string FolderName = "temp";

    public static void PrepareForSession()
    {
        var directory = GetDirectoryPath();
        try
        {
            Directory.CreateDirectory(directory);
            foreach (var path in Directory.EnumerateFiles(
                         directory,
                         "canvas-drag-*.png",
                         SearchOption.TopDirectoryOnly))
            {
                try
                {
                    File.Delete(path);
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
        catch (ArgumentException)
        {
        }
    }

    public static void EnsureDirectory()
    {
        try
        {
            Directory.CreateDirectory(GetDirectoryPath());
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    public static string? TryCreatePng(BitmapSource bitmap)
    {
        try
        {
            var directory = GetDirectoryPath();
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, $"canvas-drag-{Guid.NewGuid():N}.png");
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            encoder.Save(stream);
            return path;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static string GetDirectoryPath() => Path.Combine(AppContext.BaseDirectory, FolderName);
}
