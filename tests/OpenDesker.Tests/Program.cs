using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenDesker.Interop;
using OpenDesker.Models;
using OpenDesker.Services;

namespace OpenDesker.Tests;

internal static class Program
{
    private static int _passed;
    private static int _failed;

    public static int Main()
    {
        Run("RuleEngine_MatchesExtensionsFoldersShortcutsAndWildcards", TestRuleMatching);
        Run("RuleEngine_RespectsPriorityAndEnabledFlag", TestRulePriorityAndDisabled);
        Run("RuleEngine_AutoOrganizeCreatesNonOverlappingFences", TestAutoOrganize);
        Run("RuleEngine_WallpaperFirstLayoutKeepsCenterClear", TestWallpaperFirstLayout);
        Run("SnapService_SmoothDragAndMagneticEdgeSnap", TestSnapService);
        Run("SnapService_GeneratesMoveAndResizeGuidesWithSizeMatch", TestSnapGuidesAndResize);
        Run("ConfigService_RoundTripsJsonAndImmersivePresets", TestConfigRoundTrip);
        Run("WallpaperService_AnalyzesDarkAndLightPalettes", TestWallpaperService);
        Run("HotkeyService_ParsesValidAndRejectsInvalidSpecs", TestHotkeyParsing);
        Run("LocalizationService_SwitchesLanguagesAndRaisesEvent", TestLocalization);
        Run("ShellIconService_DisplayNameHandlesShortcutsAndExtensions", TestDisplayNames);

        Console.WriteLine();
        Console.WriteLine($"Tests completed: {_passed} passed, {_failed} failed.");
        return _failed == 0 ? 0 : 1;
    }

    private static void Run(string name, Action test)
    {
        try
        {
            test();
            _passed++;
            Console.WriteLine($"[PASS] {name}");
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine($"[FAIL] {name}: {ex.Message}");
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static void TestRuleMatching()
    {
        var rules = RuleEngine.CreateDefaultRules("en-US");
        var shortcut = RuleEngine.MatchRule(@"C:\Users\Test\Desktop\Code.lnk", rules, isDirectory: false);
        Assert(shortcut?.TargetFenceTitle == "Apps & Tools", "Expected .lnk to match Apps & Tools");

        var folder = RuleEngine.MatchRule(@"C:\Users\Test\Desktop\MyProject", rules, isDirectory: true);
        Assert(folder?.TargetFenceTitle == "Folders", "Expected folder to match Folders");

        var doc = RuleEngine.MatchRule(@"C:\Users\Test\Desktop\Spec.pdf", rules, isDirectory: false);
        Assert(doc?.TargetFenceTitle == "Documents", "Expected .pdf to match Documents");

        var img = RuleEngine.MatchRule(@"C:\Users\Test\Desktop\Photo.png", rules, isDirectory: false);
        Assert(img?.TargetFenceTitle == "Media", "Expected .png to match Media");

        var zip = RuleEngine.MatchRule(@"C:\Users\Test\Desktop\Backup.7z", rules, isDirectory: false);
        Assert(zip?.TargetFenceTitle == "Archives", "Expected .7z to match Archives");

        Assert(RuleEngine.MatchesWildcard("quarterly_report_2026.csv", "*report*"), "Wildcard contains should match");
        Assert(RuleEngine.MatchesWildcard("setup_v2.exe", "setup*"), "Wildcard prefix should match");
        Assert(RuleEngine.MatchesWildcard("app.log", "*.log"), "Wildcard suffix should match");
    }

    private static void TestRulePriorityAndDisabled()
    {
        var rules = new List<ClassifyRule>
        {
            new() { Name = "Disabled High", Priority = 1, Enabled = false, MatchType = RuleMatchType.Extension, Pattern = ".txt", TargetFenceTitle = "Wrong" },
            new() { Name = "Low", Priority = 50, Enabled = true, MatchType = RuleMatchType.Extension, Pattern = ".txt", TargetFenceTitle = "General" },
            new() { Name = "High", Priority = 10, Enabled = true, MatchType = RuleMatchType.NamePattern, Pattern = "*notes*", TargetFenceTitle = "Notes" }
        };

        var matched = RuleEngine.MatchRule(@"C:\Desktop\dev_notes.txt", rules, isDirectory: false);
        Assert(matched?.TargetFenceTitle == "Notes", $"Expected priority 10 rule 'Notes', got '{matched?.TargetFenceTitle}'");
    }

    private static void TestAutoOrganize()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "OpenDeskerTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            string f1 = Path.Combine(tempDir, "App.lnk");
            string f2 = Path.Combine(tempDir, "Report.pdf");
            string f3 = Path.Combine(tempDir, "Photo.jpg");
            string f4 = Path.Combine(tempDir, "desktop.ini");
            string d1 = Path.Combine(tempDir, "WorkDir");

            File.WriteAllText(f1, "");
            File.WriteAllText(f2, "");
            File.WriteAllText(f3, "");
            File.WriteAllText(f4, "");
            Directory.CreateDirectory(d1);

            var cfg = ConfigService.CreateDefaultConfig();
            cfg.Language = "en-US";
            cfg.Rules = RuleEngine.CreateDefaultRules("en-US");
            cfg.Fences.Add(new FenceConfig { Title = "Stale", Items = new List<string> { Path.Combine(tempDir, "missing.txt") } });

            var (itemsCount, fencesCount) = RuleEngine.AutoOrganize(
                cfg,
                new[] { f1, f2, f3, f4, d1 },
                new RectBox(0, 0, 1920, 1040));

            Assert(itemsCount == 4, $"Expected 4 valid items (ignoring desktop.ini), got {itemsCount}");
            Assert(fencesCount == 4, $"Expected 4 fences updated/created, got {fencesCount}");
            Assert(cfg.Fences.First(f => f.Title == "Stale").Items.Count == 0, "Stale missing path should be pruned");

            var newFences = cfg.Fences.Where(f => f.Title != "Stale").ToList();
            for (int i = 0; i < newFences.Count; i++)
            {
                for (int j = i + 1; j < newFences.Count; j++)
                {
                    var a = new RectBox(newFences[i].Left, newFences[i].Top, newFences[i].Width, newFences[i].Height);
                    var b = new RectBox(newFences[j].Left, newFences[j].Top, newFences[j].Width, newFences[j].Height);
                    bool overlap = a.Left < b.Right && a.Right > b.Left && a.Top < b.Bottom && a.Bottom > b.Top;
                    Assert(!overlap, $"Auto-placed fences '{newFences[i].Title}' and '{newFences[j].Title}' overlapped");
                }
            }
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    private static void TestWallpaperFirstLayout()
    {
        var workArea = new RectBox(0, 0, 1920, 1040);
        var fences = new List<FenceConfig>
        {
            new() { Title = "Apps", Items = new List<string> { "a", "b", "c" } },
            new() { Title = "Docs", Items = new List<string> { "d" } },
            new() { Title = "Media", Items = new List<string> { "e", "f" } },
            new() { Title = "Folders", Items = new List<string> { "g" } }
        };

        RuleEngine.LayoutNewFences(fences, new List<FenceConfig>(), workArea);

        double centerStart = 640;
        double centerEnd = 1280;
        foreach (var f in fences)
        {
            bool touchesCenter = f.Left < centerEnd && (f.Left + f.Width) > centerStart;
            Assert(!touchesCenter, $"Fence '{f.Title}' at Left={f.Left}, Width={f.Width} intruded on center wallpaper area");
        }
    }

    private static void TestSnapService()
    {
        var workAreas = new[] { new RectBox(0, 0, 1920, 1040) };
        var siblings = new[] { new RectBox(100, 100, 300, 200) };

        // Free dragging in open space stays exact 1:1 (no choppy grid quantization)
        var (freeL, freeT) = SnapService.SnapMove(617.4, 343.7, 280, 200, workAreas, siblings, true, 12, true);
        Assert(Math.Abs(freeL - 617.4) < 0.001 && Math.Abs(freeT - 343.7) < 0.001,
            $"Expected smooth 1:1 free drag (617.4,343.7), got ({freeL},{freeT})");

        // Snap near left screen margin (16px)
        var (l1, t1) = SnapService.SnapMove(19, 21, 300, 200, workAreas, siblings, true, 12, true);
        Assert(Math.Abs(l1 - 16) < 0.01 && Math.Abs(t1 - 16) < 0.01, $"Expected snap to (16,16), got ({l1},{t1})");

        // Snap beside sibling right + 14px gap (= 414) and aligned top (= 100)
        var (l2, t2) = SnapService.SnapMove(418, 103, 300, 200, workAreas, siblings, true, 12, true);
        Assert(Math.Abs(l2 - 414) < 0.01 && Math.Abs(t2 - 100) < 0.01, $"Expected snap to sibling (414,100), got ({l2},{t2})");
    }

    private static void TestSnapGuidesAndResize()
    {
        var workAreas = new[] { new RectBox(0, 0, 1920, 1040) };
        var siblings = new[] { new RectBox(100, 100, 280, 220) };

        var moveRes = SnapService.SnapMoveWithGuides(104, 338, 280, 200, workAreas, siblings, true);
        Assert(Math.Abs(moveRes.Left - 100) < 0.01, "Expected flush left snap to 100");
        Assert(Math.Abs(moveRes.Top - 334) < 0.01, "Expected 14px vertical gap snap below sibling (100+220+14=334)");
        Assert(moveRes.Guides.Any(g => g.Orientation == GuideOrientation.Vertical && Math.Abs(g.Position - 100) < 0.1),
            "Expected vertical alignment guide at X=100");
        Assert(moveRes.Guides.Any(g => g.BadgeText == "14 px"),
            "Expected 14 px spacing guide badge");

        // Resize width near 280 and height near 220 -> should snap to exact sibling width & height
        var resizeRes = SnapService.SnapResizeWithGuides(
            500, 100, 284, 216,
            resizeLeft: false, resizeRight: true, resizeTop: false, resizeBottom: true,
            minWidth: 180, minHeight: 96,
            siblings, snapToEdges: true);

        Assert(Math.Abs(resizeRes.Width - 280) < 0.01, $"Expected equal-width snap to 280, got {resizeRes.Width}");
        Assert(Math.Abs(resizeRes.Height - 220) < 0.01, $"Expected equal-height snap to 220, got {resizeRes.Height}");
        Assert(resizeRes.SizeBadges.Any(b => b.Text.Contains("280") && b.Text.Contains("220")),
            "Expected active size-match badge");
    }

    private static void TestConfigRoundTrip()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"opendesker_cfg_{Guid.NewGuid():N}.json");
        try
        {
            var svc = new ConfigService(tempFile);
            var cfg = ConfigService.CreateDefaultConfig();
            ConfigService.ApplyThemePreset(cfg, "ObsidianAcrylic");
            cfg.TitleAlignment = BoxTitleAlignment.Center;
            cfg.TitleVisibility = BoxTitleVisibility.OnHover;
            cfg.TitleFontSize = 16;
            cfg.TitleBarOpacity = 0.35;
            cfg.BorderThickness = 2.5;
            cfg.BorderColor = "#93C5FD";
            cfg.BorderOpacity = 0.65;
            cfg.ShowItemLabels = false;
            cfg.EnableHoverEffect = false;
            cfg.ItemSpacing = 8;
            cfg.ContentPadding = 12;
            cfg.ShowHeaderSeparator = true;
            cfg.Fences.Add(new FenceConfig
            {
                Title = "Projects",
                Type = FenceType.FolderPortal,
                FolderPath = @"D:\Projects",
                AutoRollup = true,
                BorderThickness = 0.0,
                TitleAlignmentOverride = BoxTitleAlignment.Right,
                TitleVisibilityOverride = BoxTitleVisibility.Hidden
            });

            svc.Save(cfg);
            var loaded = svc.Load();

            Assert(loaded.ThemePreset == "ObsidianAcrylic", "ThemePreset should persist");
            Assert(loaded.TitleAlignment == BoxTitleAlignment.Center, "TitleAlignment should persist");
            Assert(loaded.TitleVisibility == BoxTitleVisibility.OnHover, "TitleVisibility should persist");
            Assert(Math.Abs(loaded.TitleFontSize - 16) < 0.01, "TitleFontSize should persist");
            Assert(Math.Abs(loaded.TitleBarOpacity - 0.35) < 0.01, "TitleBarOpacity should persist");
            Assert(Math.Abs(loaded.BorderThickness - 2.5) < 0.01, "BorderThickness should persist");
            Assert(loaded.BorderColor == "#93C5FD", "BorderColor should persist");
            Assert(Math.Abs(loaded.BorderOpacity - 0.65) < 0.01, "BorderOpacity should persist");
            Assert(!loaded.ShowItemLabels, "ShowItemLabels should persist");
            Assert(!loaded.EnableHoverEffect, "EnableHoverEffect should persist");
            Assert(Math.Abs(loaded.ItemSpacing - 8) < 0.01, "ItemSpacing should persist");
            Assert(Math.Abs(loaded.ContentPadding - 12) < 0.01, "ContentPadding should persist");
            Assert(loaded.Fences.Count == 1 && loaded.Fences[0].Type == FenceType.FolderPortal, "FolderPortal fence should persist");
            Assert(loaded.Fences[0].BorderThickness == 0.0, "Per-box BorderThickness override should persist");
            Assert(loaded.Fences[0].TitleAlignmentOverride == BoxTitleAlignment.Right, "Per-box TitleAlignmentOverride should persist");
            Assert(loaded.Fences[0].TitleVisibilityOverride == BoxTitleVisibility.Hidden, "Per-box TitleVisibilityOverride should persist");
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    private static void TestWallpaperService()
    {
        var darkSamples = Enumerable.Repeat(((byte)18, (byte)28, (byte)54), 100).ToList();
        var darkPalette = WallpaperService.AnalyzeRgbSamples(darkSamples);
        Assert(!darkPalette.IsLightWallpaper, "Dark samples should be classified as dark wallpaper");
        Assert(darkPalette.TextColor == "#F8FAFC", "Dark wallpaper should use light text");
        Assert(darkPalette.UseTextShadow, "Dark wallpaper should enable text shadow");

        var lightSamples = Enumerable.Repeat(((byte)235, (byte)242, (byte)248), 100).ToList();
        var lightPalette = WallpaperService.AnalyzeRgbSamples(lightSamples);
        Assert(lightPalette.IsLightWallpaper, "Light samples should be classified as light wallpaper");
        Assert(lightPalette.TextColor == "#0F172A", "Light wallpaper should use dark slate text");
        Assert(!lightPalette.UseTextShadow, "Light wallpaper should disable dark text shadow");
    }

    private static void TestHotkeyParsing()
    {
        Assert(HotkeyService.TryParseHotkey("Ctrl+Alt+H", out uint mod1, out uint vk1) && mod1 == 0x0003 && vk1 != 0,
            "Ctrl+Alt+H should parse");
        Assert(HotkeyService.TryParseHotkey("Alt+Space", out uint mod2, out uint vk2) && mod2 == 0x0001 && vk2 == 0x20,
            "Alt+Space should parse");
        Assert(!HotkeyService.TryParseHotkey("InvalidKeyName123", out _, out _),
            "Invalid hotkey should return false");
    }

    private static void TestLocalization()
    {
        var loc = LocalizationService.Instance;
        bool fired = false;
        void Handler() => fired = true;
        loc.LanguageChanged += Handler;
        try
        {
            loc.CurrentLanguage = "en-US";
            Assert(loc["NewBox"] == "New Box", "English NewBox mismatch");
            loc.CurrentLanguage = "zh-CN";
            Assert(fired, "LanguageChanged should fire");
            Assert(loc["NewBox"] == "新建盒子", "Chinese NewBox mismatch");
        }
        finally
        {
            loc.LanguageChanged -= Handler;
        }
    }

    private static void TestDisplayNames()
    {
        Assert(ShellIconService.GetDisplayName(@"C:\Desktop\Chrome.lnk", showExtensions: true) == "Chrome",
            ".lnk should always hide extension");
        Assert(ShellIconService.GetDisplayName(@"C:\Desktop\Site.url", showExtensions: true) == "Site",
            ".url should always hide extension");
        Assert(ShellIconService.GetDisplayName(@"C:\Desktop\readme.txt", showExtensions: false) == "readme",
            ".txt should hide extension when showExtensions=false");
        Assert(ShellIconService.GetDisplayName(@"C:\Desktop\readme.txt", showExtensions: true) == "readme.txt",
            ".txt should keep extension when showExtensions=true");
    }
}
