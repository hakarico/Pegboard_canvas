using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace CanvasApp.Wpf.Platform;

/// <summary>
/// Obtains the native Windows Explorer icon for a referenced path without
/// copying or loading the file contents into the Session.
/// </summary>
internal static class ShellIconProvider
{
    private const uint ShgfiIcon = 0x000000100;
    private const uint ShgfiLargeIcon = 0x000000000;
    private const uint ShgfiUseFileAttributes = 0x000000010;
    private const uint FileAttributeNormal = 0x000000080;
    private const uint FileAttributeDirectory = 0x000000010;

    public static BitmapSource? TryGetIcon(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var exists = File.Exists(path) || Directory.Exists(path);
        var flags = ShgfiIcon | ShgfiLargeIcon;
        var attributes = 0u;
        if (!exists)
        {
            flags |= ShgfiUseFileAttributes;
            attributes = path.EndsWith(Path.DirectorySeparatorChar) ||
                         path.EndsWith(Path.AltDirectorySeparatorChar)
                ? FileAttributeDirectory
                : FileAttributeNormal;
        }

        var result = SHGetFileInfo(
            path,
            attributes,
            out var fileInfo,
            (uint)Marshal.SizeOf<ShFileInfo>(),
            flags);
        if (result == IntPtr.Zero || fileInfo.IconHandle == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            var bitmap = Imaging.CreateBitmapSourceFromHIcon(
                fileInfo.IconHandle,
                Int32Rect.Empty,
                BitmapSizeOptions.FromWidthAndHeight(64, 64));
            bitmap.Freeze();
            return bitmap;
        }
        catch (ArgumentException)
        {
            return null;
        }
        finally
        {
            DestroyIcon(fileInfo.IconHandle);
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(
        string path,
        uint fileAttributes,
        out ShFileInfo fileInfo,
        uint fileInfoSize,
        uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr iconHandle);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShFileInfo
    {
        public IntPtr IconHandle;
        public int IconIndex;
        public uint Attributes;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string DisplayName;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string TypeName;
    }
}
