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
        Run("FenceSubGroups_MoveDissolveSanitizeAndRename", TestFenceSubGroups);
        Run("ConfigService_RoundTripsSubGroupsAndLegacyCompatibility", TestSubGroupConfigRoundTrip);
        Run("RuleEngine_AutoOrganizePreservesExistingSubGroupAssignment", TestAutoOrganizePreservesSubGroups);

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
            cfg.ScrollBarWidth = 14;
            cfg.ShowHeaderSeparator = true;
            cfg.Fences.Add(new FenceConfig
            {
                Title = "Projects",
                Type = FenceType.FolderPortal,
                FolderPath = @"D:\Projects",
                AutoRollup = true,
                BorderThickness = 0.0,
                ScrollBarWidth = 16.0,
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
            Assert(Math.Abs(loaded.ScrollBarWidth - 14) < 0.01, "ScrollBarWidth should persist");
            Assert(loaded.Fences.Count == 1 && loaded.Fences[0].Type == FenceType.FolderPortal, "FolderPortal fence should persist");
            Assert(loaded.Fences[0].BorderThickness == 0.0, "Per-box BorderThickness override should persist");
            Assert(loaded.Fences[0].ScrollBarWidth == 16.0, "Per-box ScrollBarWidth override should persist");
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

    private static void TestFenceSubGroups()
    {
        var fence = new FenceConfig { Title = "Games", Type = FenceType.Normal };
        Assert(fence.SubGroupViewMode == BoxSubGroupViewMode.Tabs, "Default SubGroupViewMode should be Tabs");

        var single = new FenceSubGroup { Name = "Single-Player" };
        var online = new FenceSubGroup { Name = "Online" };
        fence.SubGroups.Add(single);
        fence.SubGroups.Add(online);

        string p1 = @"C:\Games\EldenRing.lnk";
        string p2 = @"C:\Games\LoL.lnk";
        string p3 = @"C:\Games\Temp.lnk";
        fence.Items.Add(p1);
        fence.Items.Add(p2);
        fence.Items.Add(p3);

        // Move into sub-groups (ensures removal from ungrouped Items)
        fence.MoveItemToSubGroup(p1, single.Id);
        fence.MoveItemToSubGroup(p2, online.Id);
        Assert(fence.TotalItemCount() == 3, "TotalItemCount should be 3 after moves");
        Assert(fence.FindItemSubGroupId(p1) == single.Id, "p1 should belong to Single-Player");
        Assert(fence.FindItemSubGroupId(p2) == online.Id, "p2 should belong to Online");
        Assert(fence.FindItemSubGroupId(p3) == null, "p3 should remain ungrouped");
        Assert(fence.Items.Count == 1 && fence.ContainsItem(p1), "Ungrouped Items should only have p3");

        // Duplicate entry in Items + SubGroup -> SanitizeItems prefers SubGroup
        fence.Items.Add(p1);
        fence.Items.Add(p1);
        fence.SanitizeItems(checkDiskExistence: false);
        Assert(fence.TotalItemCount() == 3, "SanitizeItems should deduplicate across sub-groups and Items");
        Assert(fence.FindItemSubGroupId(p1) == single.Id, "SanitizeItems should prefer sub-group over Items");

        // Rename inside sub-group
        string p1Renamed = @"C:\Games\EldenRingDLC.lnk";
        Assert(fence.RenameItemInAll(p1, p1Renamed), "RenameItemInAll should find p1 inside sub-group");
        Assert(fence.FindItemSubGroupId(p1Renamed) == single.Id, "Renamed item should stay in same sub-group");

        // Dissolve active sub-group returns items to ungrouped and resets ActiveSubGroupId
        fence.ActiveSubGroupId = single.Id;
        Assert(fence.DissolveSubGroup(single.Id), "DissolveSubGroup should succeed");
        Assert(fence.SubGroups.Count == 1, "One sub-group should remain after dissolve");
        Assert(fence.ActiveSubGroupId == null, "ActiveSubGroupId should reset when dissolved");
        Assert(fence.Items.Contains(p1Renamed, StringComparer.OrdinalIgnoreCase), "Dissolved item should return to Items");
        Assert(fence.RemoveItemFromAll(p2), "RemoveItemFromAll should remove item from remaining sub-group");
        Assert(!fence.ContainsItem(p2), "Removed item should no longer exist in fence");
    }

    private static void TestSubGroupConfigRoundTrip()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"opendesker_subcfg_{Guid.NewGuid():N}.json");
        try
        {
            var svc = new ConfigService(tempFile);
            var cfg = ConfigService.CreateDefaultConfig();
            var sg1 = new FenceSubGroup { Name = "单机游戏", IsCollapsed = true, Items = new() { @"C:\Games\Sekiro.lnk" } };
            var sg2 = new FenceSubGroup { Name = "网游", IsCollapsed = false, Items = new() { @"C:\Games\Genshin.lnk" } };
            cfg.Fences.Add(new FenceConfig
            {
                Title = "游戏",
                Type = FenceType.Normal,
                SubGroupViewMode = BoxSubGroupViewMode.Sections,
                ActiveSubGroupId = sg1.Id,
                SubGroups = new() { sg1, sg2 },
                Items = new() { @"C:\Games\Sekiro.lnk", @"C:\Games\Other.lnk" } // duplicate to verify sanitize on Load
            });

            svc.Save(cfg);
            var loaded = svc.Load();
            Assert(loaded.Fences.Count == 1, "Should load 1 fence");
            var f = loaded.Fences[0];
            Assert(f.SubGroupViewMode == BoxSubGroupViewMode.Sections, "SubGroupViewMode should round-trip");
            Assert(f.SubGroups.Count == 2 && f.SubGroups[0].IsCollapsed, "SubGroups and IsCollapsed should round-trip");
            Assert(f.ActiveSubGroupId == sg1.Id, "ActiveSubGroupId should round-trip");
            Assert(f.TotalItemCount() == 3, "Load should sanitize duplicate across Items and SubGroup");
            Assert(f.FindItemSubGroupId(@"C:\Games\Sekiro.lnk") == sg1.Id, "Duplicate should remain in sub-group");

            // Legacy JSON without SubGroups fields should default cleanly
            string legacyJson = """
            {
              "Language": "zh-CN",
              "Fences": [
                {
                  "Id": "legacy1",
                  "Title": "LegacyBox",
                  "Type": "Normal",
                  "Items": ["C:\\Legacy\\App.lnk"]
                }
              ]
            }
            """;
            File.WriteAllText(tempFile, legacyJson);
            var legacyLoaded = svc.Load();
            var lf = legacyLoaded.Fences[0];
            Assert(lf.SubGroups != null && lf.SubGroups.Count == 0, "Legacy fence should have empty SubGroups");
            Assert(lf.SubGroupViewMode == BoxSubGroupViewMode.Tabs, "Legacy fence should default to Tabs mode");
            Assert(lf.Items.Count == 1 && lf.Items[0] == @"C:\Legacy\App.lnk", "Legacy items should remain intact");
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    private static void TestAutoOrganizePreservesSubGroups()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "OpenDeskerSubOrg_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            string groupedFile = Path.Combine(tempDir, "GameA.lnk");
            string ungroupedFile = Path.Combine(tempDir, "ToolB.lnk");
            string staleFile = Path.Combine(tempDir, "Deleted.lnk");
            File.WriteAllText(groupedFile, "");
            File.WriteAllText(ungroupedFile, "");

            var sg = new FenceSubGroup { Name = "Single-Player", Items = new() { groupedFile, staleFile } };
            var cfg = ConfigService.CreateDefaultConfig();
            cfg.Language = "en-US";
            cfg.Rules = RuleEngine.CreateDefaultRules("en-US");
            cfg.Fences.Add(new FenceConfig
            {
                Title = "Apps & Tools",
                Type = FenceType.Normal,
                SubGroups = new() { sg },
                Items = new() { ungroupedFile }
            });

            RuleEngine.AutoOrganize(cfg, new[] { groupedFile, ungroupedFile }, new RectBox(0, 0, 1920, 1040));

            var appsBox = cfg.Fences.First(f => f.Title == "Apps & Tools");
            Assert(appsBox.FindItemSubGroupId(groupedFile) == sg.Id, "AutoOrganize should preserve existing sub-group assignment");
            Assert(!appsBox.ContainsItem(staleFile), "AutoOrganize should prune stale file inside sub-group");
            Assert(appsBox.Items.Contains(ungroupedFile, StringComparer.OrdinalIgnoreCase), "Ungrouped file should stay in Items");
            Assert(appsBox.TotalItemCount() == 2, "Total items should remain 2 without duplicates");
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }
}
