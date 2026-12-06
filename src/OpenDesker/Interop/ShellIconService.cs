using System;
using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OpenDesker.Interop;

/// <summary>
/// Extracts crisp high-resolution Windows Shell icons and display names with in-memory caching.
/// </summary>
public sealed class ShellIconService
{
    private readonly ConcurrentDictionary<(string Path, int Size), ImageSource> _cache = new();

    public ImageSource? GetIcon(string path, int size = 48)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;

        var key = (path.ToLowerInvariant(), size);
        if (_cache.TryGetValue(key, out var cached))
            return cached;

        ImageSource? icon = TryGetShellItemImage(path, size) ?? TryGetShFileInfoIcon(path, size <= 20);
        if (icon != null)
        {
            if (icon.CanFreeze) icon.Freeze();
            _cache[key] = icon;
        }
        return icon;
    }

    public void Invalidate(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        string lower = path.ToLowerInvariant();
        foreach (var k in _cache.Keys)
        {
            if (k.Path == lower)
            {
                _cache.TryRemove(k, out _);
            }
        }
    }

    public void ClearCache() => _cache.Clear();

    public static string GetDisplayName(string path, bool showExtensions)
    {
        string name = Path.GetFileName(path);
        if (string.IsNullOrEmpty(name)) return path;

        if (Directory.Exists(path)) return name;

        string ext = Path.GetExtension(path);
        if (ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".url", StringComparison.OrdinalIgnoreCase) ||
            !showExtensions)
        {
            return Path.GetFileNameWithoutExtension(path);
        }

        return name;
    }

    private static ImageSource? TryGetShellItemImage(string path, int size)
    {
        try
        {
            int hr = Win32Native.SHCreateItemFromParsingName(
                path,
                IntPtr.Zero,
                Win32Native.IID_IShellItemImageFactory,
                out var factory);

            if (hr != 0 || factory == null) return null;

            try
            {
                var sz = new Win32Native.SIZE { cx = size, cy = size };
                hr = factory.GetImage(
                    sz,
                    Win32Native.SIIGBF.SIIGBF_RESIZETOFIT | Win32Native.SIIGBF.SIIGBF_ICONONLY,
                    out IntPtr hBitmap);

                if (hr != 0 || hBitmap == IntPtr.Zero)
                {
                    hr = factory.GetImage(sz, Win32Native.SIIGBF.SIIGBF_RESIZETOFIT, out hBitmap);
                }

                if (hr == 0 && hBitmap != IntPtr.Zero)
                {
                    try
                    {
                        var bmp = Imaging.CreateBitmapSourceFromHBitmap(
                            hBitmap,
                            IntPtr.Zero,
                            Int32Rect.Empty,
                            BitmapSizeOptions.FromWidthAndHeight(size, size));
                        return bmp;
                    }
                    finally
                    {
                        Win32Native.DeleteObject(hBitmap);
                    }
                }
            }
            finally
            {
                Marshal.ReleaseComObject(factory);
            }
        }
        catch
        {
            // Fall back to SHGetFileInfo
        }
        return null;
    }

    private static ImageSource? TryGetShFileInfoIcon(string path, bool small)
    {
        try
        {
            var shfi = new Win32Native.SHFILEINFO();
            uint flags = Win32Native.SHGFI_ICON | (small ? Win32Native.SHGFI_SMALLICON : Win32Native.SHGFI_LARGEICON);
            if (!File.Exists(path) && !Directory.Exists(path))
                flags |= Win32Native.SHGFI_USEFILEATTRIBUTES;

            IntPtr res = Win32Native.SHGetFileInfo(path, 0, ref shfi, (uint)Marshal.SizeOf(shfi), flags);
            if (res == IntPtr.Zero || shfi.hIcon == IntPtr.Zero) return null;

            try
            {
                return Imaging.CreateBitmapSourceFromHIcon(
                    shfi.hIcon,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
            }
            finally
            {
                Win32Native.DestroyIcon(shfi.hIcon);
            }
        }
        catch
        {
            return null;
        }
    }

    public static void ShowPropertiesDialog(string path)
    {
        var sei = new Win32Native.SHELLEXECUTEINFO
        {
            cbSize = Marshal.SizeOf<Win32Native.SHELLEXECUTEINFO>(),
            fMask = Win32Native.SEE_MASK_INVOKEIDLIST,
            lpVerb = "properties",
            lpFile = path,
            nShow = Win32Native.SW_SHOW
        };
        Win32Native.ShellExecuteEx(ref sei);
    }

    public static void OpenAsAdministrator(string path)
    {
        var sei = new Win32Native.SHELLEXECUTEINFO
        {
            cbSize = Marshal.SizeOf<Win32Native.SHELLEXECUTEINFO>(),
            lpVerb = "runas",
            lpFile = path,
            nShow = Win32Native.SW_SHOW
        };
        Win32Native.ShellExecuteEx(ref sei);
    }
}
