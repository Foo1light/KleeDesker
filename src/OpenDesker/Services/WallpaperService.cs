using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;
using OpenDesker.Interop;
using Drawing = System.Drawing;

namespace OpenDesker.Services;

public sealed record WallpaperPalette(
    string BackgroundColor,
    string TitleBarColor,
    string TextColor,
    double IdleOpacity,
    double HoverOpacity,
    bool UseTextShadow,
    bool IsLightWallpaper);

/// <summary>
/// Queries the active Windows desktop wallpaper and derives a harmonious, muted glass palette.
/// </summary>
public static class WallpaperService
{
    public static string? GetCurrentWallpaperPath()
    {
        var sb = new StringBuilder(520);
        if (Win32Native.SystemParametersInfo(Win32Native.SPI_GETDESKWALLPAPER, (uint)sb.Capacity, sb, 0))
        {
            string path = sb.ToString().TrimEnd('\0');
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                return path;
        }

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", false);
            var regPath = key?.GetValue("WallPaper") as string;
            if (!string.IsNullOrWhiteSpace(regPath) && File.Exists(regPath))
                return regPath;
        }
        catch
        {
            // Ignore registry access failures
        }

        // Windows Spotlight / Slideshow often stores the active rendered image in TranscodedWallpaper
        try
        {
            string themesDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Microsoft", "Windows", "Themes");

            string transcoded = Path.Combine(themesDir, "TranscodedWallpaper");
            if (File.Exists(transcoded))
                return transcoded;

            string cachedDir = Path.Combine(themesDir, "CachedFiles");
            if (Directory.Exists(cachedDir))
            {
                string? newest = Directory.EnumerateFiles(cachedDir)
                    .OrderByDescending(File.GetLastWriteTimeUtc)
                    .FirstOrDefault();
                if (!string.IsNullOrEmpty(newest))
                    return newest;
            }
        }
        catch
        {
            // Ignore theme directory access failures
        }

        return null;
    }

    public static WallpaperPalette? AnalyzeCurrentWallpaper()
    {
        string? path = GetCurrentWallpaperPath();
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return null;

        try
        {
            using var src = new Drawing.Bitmap(path);
            using var small = new Drawing.Bitmap(src, new Drawing.Size(48, 48));
            var samples = new List<(byte R, byte G, byte B)>(48 * 48);

            for (int y = 0; y < small.Height; y++)
            {
                for (int x = 0; x < small.Width; x++)
                {
                    var px = small.GetPixel(x, y);
                    samples.Add((px.R, px.G, px.B));
                }
            }

            return AnalyzeRgbSamples(samples);
        }
        catch
        {
            return null;
        }
    }

    public static WallpaperPalette AnalyzeRgbSamples(IReadOnlyList<(byte R, byte G, byte B)> samples)
    {
        if (samples == null || samples.Count == 0)
        {
            return new WallpaperPalette("#141822", "#141822", "#F8FAFC", 0.24, 0.56, true, false);
        }

        double sumR = 0, sumG = 0, sumB = 0, sumLum = 0;
        foreach (var (r, g, b) in samples)
        {
            sumR += r;
            sumG += g;
            sumB += b;
            sumLum += (0.299 * r + 0.587 * g + 0.114 * b) / 255.0;
        }

        double avgR = sumR / samples.Count;
        double avgG = sumG / samples.Count;
        double avgB = sumB / samples.Count;
        double avgLum = sumLum / samples.Count;

        bool isLight = avgLum > 0.64;

        if (isLight)
        {
            // Blend 25% muted wallpaper tint with 75% soft translucent mist white
            byte bgR = ClampByte(avgR * 0.25 + 244 * 0.75);
            byte bgG = ClampByte(avgG * 0.25 + 247 * 0.75);
            byte bgB = ClampByte(avgB * 0.25 + 252 * 0.75);

            byte titleR = ClampByte(bgR + 4);
            byte titleG = ClampByte(bgG + 4);
            byte titleB = ClampByte(bgB + 4);

            return new WallpaperPalette(
                ToHex(bgR, bgG, bgB),
                ToHex(titleR, titleG, titleB),
                "#0F172A",
                0.38,
                0.70,
                UseTextShadow: false,
                IsLightWallpaper: true);
        }
        else
        {
            // Blend 28% wallpaper hue with 72% deep obsidian so glass inherits wallpaper mood without losing contrast
            byte bgR = ClampByte(avgR * 0.28 + 18 * 0.72);
            byte bgG = ClampByte(avgG * 0.28 + 22 * 0.72);
            byte bgB = ClampByte(avgB * 0.28 + 32 * 0.72);

            byte titleR = ClampByte(bgR + 6);
            byte titleG = ClampByte(bgG + 7);
            byte titleB = ClampByte(bgB + 9);

            return new WallpaperPalette(
                ToHex(bgR, bgG, bgB),
                ToHex(titleR, titleG, titleB),
                "#F8FAFC",
                0.24,
                0.56,
                UseTextShadow: true,
                IsLightWallpaper: false);
        }
    }

    private static byte ClampByte(double v) => (byte)Math.Clamp((int)Math.Round(v), 0, 255);
    private static string ToHex(byte r, byte g, byte b) => $"#{r:X2}{g:X2}{b:X2}";
}
