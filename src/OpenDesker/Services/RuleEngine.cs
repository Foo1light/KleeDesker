using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenDesker.Models;

namespace OpenDesker.Services;

/// <summary>
/// Pure classification and auto-layout engine for desktop items.
/// </summary>
public static class RuleEngine
{
    public static List<ClassifyRule> CreateDefaultRules(string language = "zh-CN")
    {
        bool isEn = language.StartsWith("en", StringComparison.OrdinalIgnoreCase);
        return new List<ClassifyRule>
        {
            new()
            {
                Name = isEn ? "Apps & Shortcuts" : "应用与快捷方式",
                TargetFenceTitle = isEn ? "Apps & Tools" : "常用软件",
                Priority = 10,
                MatchType = RuleMatchType.Shortcut,
                Pattern = ".lnk;.url;.exe;.bat;.cmd",
                TargetTitleBarColor = "#25334A"
            },
            new()
            {
                Name = isEn ? "Folders" : "文件夹",
                TargetFenceTitle = isEn ? "Folders" : "文件夹",
                Priority = 20,
                MatchType = RuleMatchType.Folder,
                Pattern = "*",
                TargetTitleBarColor = "#3A3122"
            },
            new()
            {
                Name = isEn ? "Documents" : "文档资料",
                TargetFenceTitle = isEn ? "Documents" : "文档资料",
                Priority = 30,
                MatchType = RuleMatchType.Extension,
                Pattern = ".pdf;.doc;.docx;.xls;.xlsx;.ppt;.pptx;.txt;.md;.csv;.rtf;.odt",
                TargetTitleBarColor = "#1F3A33"
            },
            new()
            {
                Name = isEn ? "Images & Media" : "图片与影音",
                TargetFenceTitle = isEn ? "Media" : "图片影音",
                Priority = 40,
                MatchType = RuleMatchType.Extension,
                Pattern = ".png;.jpg;.jpeg;.gif;.bmp;.webp;.svg;.ico;.mp4;.mkv;.mov;.mp3;.flac;.wav",
                TargetTitleBarColor = "#39243B"
            },
            new()
            {
                Name = isEn ? "Archives & Packages" : "压缩包与安装包",
                TargetFenceTitle = isEn ? "Archives" : "压缩与安装",
                Priority = 50,
                MatchType = RuleMatchType.Extension,
                Pattern = ".zip;.7z;.rar;.tar;.gz;.iso;.msi;.msix",
                TargetTitleBarColor = "#3B2823"
            }
        };
    }

    public static ClassifyRule? MatchRule(string path, IEnumerable<ClassifyRule> rules, bool isDirectory)
    {
        string ext = Path.GetExtension(path);
        string fileName = Path.GetFileName(path);

        foreach (var rule in rules.Where(r => r.Enabled).OrderBy(r => r.Priority))
        {
            switch (rule.MatchType)
            {
                case RuleMatchType.Folder:
                    if (isDirectory) return rule;
                    break;

                case RuleMatchType.Shortcut:
                    if (!isDirectory && MatchesExtensionList(ext, rule.Pattern))
                        return rule;
                    break;

                case RuleMatchType.Extension:
                    if (!isDirectory && MatchesExtensionList(ext, rule.Pattern))
                        return rule;
                    break;

                case RuleMatchType.NamePattern:
                    if (MatchesWildcard(fileName, rule.Pattern))
                        return rule;
                    break;
            }
        }

        return null;
    }

    public static bool MatchesExtensionList(string ext, string pattern)
    {
        if (string.IsNullOrWhiteSpace(ext) || string.IsNullOrWhiteSpace(pattern))
            return false;

        var tokens = pattern.Split(new[] { ';', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (var raw in tokens)
        {
            string normalized = raw.StartsWith('.') ? raw : "." + raw;
            if (ext.Equals(normalized, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    public static bool MatchesWildcard(string fileName, string pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern)) return false;
        var tokens = pattern.Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (var token in tokens)
        {
            string t = token.Trim();
            if (t == "*") return true;
            if (t.StartsWith('*') && t.EndsWith('*') && t.Length > 2)
            {
                if (fileName.Contains(t[1..^1], StringComparison.OrdinalIgnoreCase)) return true;
            }
            else if (t.StartsWith('*'))
            {
                if (fileName.EndsWith(t[1..], StringComparison.OrdinalIgnoreCase)) return true;
            }
            else if (t.EndsWith('*'))
            {
                if (fileName.StartsWith(t[..^1], StringComparison.OrdinalIgnoreCase)) return true;
            }
            else if (fileName.Equals(t, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    public static bool ShouldIgnoreDesktopEntry(string path)
    {
        string name = Path.GetFileName(path);
        if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) return true;
        if (name.Equals("thumbs.db", StringComparison.OrdinalIgnoreCase)) return true;

        try
        {
            var attrs = File.GetAttributes(path);
            if ((attrs & FileAttributes.Hidden) != 0 && (attrs & FileAttributes.System) != 0)
                return true;
        }
        catch
        {
            // Ignore attribute read failure
        }

        return false;
    }

    /// <summary>
    /// Organizes desktop paths into existing or newly generated non-overlapping boxes inside workArea.
    /// Returns (itemsOrganized, fencesCount).
    /// </summary>
    public static (int ItemsCount, int FencesCount) AutoOrganize(
        AppConfig config,
        IEnumerable<string> desktopPaths,
        RectBox workArea)
    {
        var validPaths = desktopPaths
            .Where(p => !string.IsNullOrWhiteSpace(p) && !ShouldIgnoreDesktopEntry(p) && (File.Exists(p) || Directory.Exists(p)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Remove stale entries and deduplicate across normal fences & sub-groups
        var normalFences = config.Fences.Where(f => f.Type == FenceType.Normal).ToList();
        foreach (var fence in normalFences)
        {
            fence.SanitizeItems(checkDiskExistence: true);
        }

        var grouped = new Dictionary<string, (List<string> Items, string? Color)>(StringComparer.OrdinalIgnoreCase);

        foreach (var path in validPaths)
        {
            bool isDir = Directory.Exists(path);
            var matched = MatchRule(path, config.Rules, isDir);
            string targetTitle = matched?.TargetFenceTitle ?? config.InboxFenceTitle;
            if (string.IsNullOrWhiteSpace(targetTitle))
                targetTitle = "Other";

            if (!grouped.TryGetValue(targetTitle, out var bucket))
            {
                bucket = (new List<string>(), matched?.TargetTitleBarColor);
                grouped[targetTitle] = bucket;
            }
            bucket.Items.Add(path);
        }

        // Remember existing sub-group assignments so re-running AutoOrganize preserves user organization
        var existingSubGroupByPath = new Dictionary<string, (string FenceTitle, string SubGroupId)>(StringComparer.OrdinalIgnoreCase);
        foreach (var fence in normalFences)
        {
            foreach (var sg in fence.SubGroups)
            {
                foreach (var p in sg.Items)
                    existingSubGroupByPath.TryAdd(p, (fence.Title, sg.Id));
            }
        }

        // Remove paths from other normal fences before reassigning
        var pathSet = new HashSet<string>(validPaths, StringComparer.OrdinalIgnoreCase);
        foreach (var fence in normalFences)
        {
            fence.Items.RemoveAll(p => pathSet.Contains(p));
            foreach (var sg in fence.SubGroups)
                sg.Items.RemoveAll(p => pathSet.Contains(p));
        }

        int createdOrUpdated = 0;
        var newlyCreated = new List<FenceConfig>();

        foreach (var kvp in grouped)
        {
            var existing = normalFences.FirstOrDefault(f =>
                f.Title.Equals(kvp.Key, StringComparison.OrdinalIgnoreCase));

            if (existing == null)
            {
                existing = new FenceConfig
                {
                    Title = kvp.Key,
                    Type = FenceType.Normal,
                    TitleBarColor = kvp.Value.Color,
                    Width = 320,
                    Height = 250,
                    ExpandedHeight = 250
                };
                config.Fences.Add(existing);
                normalFences.Add(existing);
                newlyCreated.Add(existing);
            }

            foreach (var p in kvp.Value.Items)
            {
                if (existingSubGroupByPath.TryGetValue(p, out var prev) &&
                    prev.FenceTitle.Equals(existing.Title, StringComparison.OrdinalIgnoreCase) &&
                    existing.SubGroups.FirstOrDefault(g => g.Id == prev.SubGroupId) is { } targetSg)
                {
                    if (!targetSg.Items.Contains(p, StringComparer.OrdinalIgnoreCase))
                        targetSg.Items.Add(p);
                }
                else if (!existing.ContainsItem(p))
                {
                    existing.Items.Add(p);
                }
            }
            createdOrUpdated++;
        }

        // Auto-place newly created fences in a tidy grid on workArea
        if (newlyCreated.Count > 0)
        {
            LayoutNewFences(newlyCreated, config.Fences.Except(newlyCreated).ToList(), workArea);
        }

        return (validPaths.Count, createdOrUpdated);
    }

    public static void LayoutNewFences(
        List<FenceConfig> newFences,
        List<FenceConfig> existingFences,
        RectBox workArea)
    {
        const double margin = 20;
        const double gap = 14;
        double boxW = Math.Min(284, Math.Max(230, (workArea.Width - margin * 2 - gap * 2) / 3.4));

        var placed = new List<FenceConfig>(existingFences);

        foreach (var fence in newFences)
        {
            int itemCount = Math.Max(1, fence.Items.Count);
            int rows = Math.Max(1, (int)Math.Ceiling(itemCount / 3.0));
            double boxH = Math.Clamp(38 + 16 + rows * 84, 148, 280);

            fence.Width = Math.Round(boxW);
            fence.Height = Math.Round(boxH);
            fence.ExpandedHeight = fence.Height;

            if (TryPlaceInColumn(fence, workArea.Left + margin, workArea, gap, margin, placed))
                continue;

            if (TryPlaceInColumn(fence, workArea.Right - boxW - margin, workArea, gap, margin, placed))
                continue;

            // Fallback inner columns if both left and right edges are full
            bool found = false;
            double innerX = workArea.Left + margin + boxW + gap;
            while (innerX + boxW <= workArea.Right - margin && !found)
            {
                found = TryPlaceInColumn(fence, innerX, workArea, gap, margin, placed);
                innerX += boxW + gap;
            }

            if (!found)
            {
                int idx = placed.Count % 5;
                fence.Left = Math.Round(workArea.Left + margin + idx * 28);
                fence.Top = Math.Round(workArea.Top + margin + idx * 28);
                placed.Add(fence);
            }
        }
    }

    private static bool TryPlaceInColumn(
        FenceConfig fence,
        double colLeft,
        RectBox workArea,
        double gap,
        double margin,
        List<FenceConfig> placed)
    {
        double y = workArea.Top + margin;
        while (y + fence.Height <= workArea.Bottom - margin)
        {
            var candidate = new RectBox(colLeft, y, fence.Width, fence.Height);
            var blocker = placed.FirstOrDefault(e =>
                RectsOverlap(candidate, new RectBox(e.Left, e.Top, e.Width, e.Height)));

            if (blocker == null)
            {
                fence.Left = Math.Round(colLeft);
                fence.Top = Math.Round(y);
                placed.Add(fence);
                return true;
            }

            y = Math.Max(y + 24, blocker.Top + blocker.Height + gap);
        }
        return false;
    }

    private static bool RectsOverlap(RectBox a, RectBox b)
    {
        return a.Left < b.Right && a.Right > b.Left && a.Top < b.Bottom && a.Bottom > b.Top;
    }
}
