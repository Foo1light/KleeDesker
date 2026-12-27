using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using OpenDesker.Interop;
using OpenDesker.Models;
using OpenDesker.Views;
using WinForms = System.Windows.Forms;

namespace OpenDesker.Services;

/// <summary>
/// Central coordinator managing fence windows, desktop synchronization, hotkeys, tray icon, and dialogs.
/// </summary>
public sealed class FenceManager : IDisposable
{
    private readonly ConfigService _configService;
    private readonly ShellIconService _iconService;
    private readonly DesktopDoubleClickService _doubleClickService;
    private readonly DesktopWatcherService _watcherService;
    private readonly HotkeyService _hotkeyService;
    private readonly TrayService _trayService;
    private readonly List<FenceWindow> _windows = new();

    private SettingsWindow? _settingsWindow;
    private QuickSearchWindow? _quickSearchWindow;
    private AlignmentOverlayWindow? _alignmentOverlay;

    public DesktopHostService DesktopHost { get; }
    public AppConfig Config { get; private set; }

    public FenceManager(Dispatcher dispatcher)
    {
        _configService = new ConfigService();
        _iconService = new ShellIconService();
        DesktopHost = new DesktopHostService();
        _doubleClickService = new DesktopDoubleClickService(dispatcher);
        _watcherService = new DesktopWatcherService(dispatcher);
        _hotkeyService = new HotkeyService();

        Config = _configService.Load();
        LocalizationService.Instance.CurrentLanguage = Config.Language;

        _trayService = new TrayService(this);
    }

    public void Start()
    {
        // First-launch experience: automatically organize current desktop items into tidy boxes
        if (Config.Fences.Count == 0)
        {
            var items = DesktopWatcherService.EnumerateDesktopItems();
            if (items.Count > 0)
            {
                RuleEngine.AutoOrganize(Config, items, GetPrimaryWorkArea());
            }
            else
            {
                Config.Fences.Add(new FenceConfig
                {
                    Title = LocalizationService.Instance["DefaultNewBoxName"],
                    Left = 40,
                    Top = 40,
                    Width = 320,
                    Height = 250,
                    ExpandedHeight = 250
                });
            }
            _configService.Save(Config);
        }

        RebuildAllFenceWindows();
        ApplyRuntimeServices();

        _doubleClickService.DesktopDoubleClicked += ToggleAllBoxesVisibility;
        _hotkeyService.ToggleHotkeyPressed += ToggleAllBoxesVisibility;
        _hotkeyService.SearchHotkeyPressed += ShowQuickSearch;

        _watcherService.ItemCreated += OnDesktopItemCreated;
        _watcherService.ItemDeleted += OnDesktopItemDeleted;
        _watcherService.ItemRenamed += OnDesktopItemRenamed;
        _watcherService.Start();

        LocalizationService.Instance.LanguageChanged += () =>
        {
            _trayService.RebuildMenu();
            foreach (var w in _windows) w.ApplyAppearance();
        };
    }

    public void ApplyRuntimeServices()
    {
        LocalizationService.Instance.CurrentLanguage = Config.Language;
        DesktopHost.SetNativeIconsHidden(Config.HideNativeDesktopIcons && !Config.BoxesHidden);
        _doubleClickService.IsEnabled = Config.DoubleClickDesktopToToggle;
        _hotkeyService.RegisterHotkeys(Config.ToggleHotkey, Config.SearchHotkey);
        _trayService.RebuildMenu();
    }

    public void RebuildAllFenceWindows()
    {
        foreach (var w in _windows)
        {
            w.Close();
        }
        _windows.Clear();

        foreach (var fenceCfg in Config.Fences)
        {
            var win = new FenceWindow(fenceCfg, this, _iconService);
            _windows.Add(win);
            if (!Config.BoxesHidden)
            {
                win.Show();
            }
        }
    }

    public void ApplyAppearanceToAll()
    {
        foreach (var w in _windows)
        {
            w.ApplyAppearance();
        }
    }

    public void ClearSelectionExcept(string excludeFenceId)
    {
        foreach (var w in _windows)
        {
            if (w.Config.Id != excludeFenceId)
            {
                w.ClearSelection();
            }
        }
    }

    public void ShowAlignmentGuides(SnapResult result)
    {
        _alignmentOverlay ??= new AlignmentOverlayWindow();
        _alignmentOverlay.ShowGuides(result);
    }

    public void HideAlignmentGuides()
    {
        _alignmentOverlay?.ClearAndHide();
    }

    public void ApplySizeToAllBoxes(double width, double height)
    {
        foreach (var w in _windows)
        {
            w.ApplyUnifiedSize(width, height);
        }
        SaveConfig();
    }

    public void ApplyBoxAppearanceToAll(
        string? bgColor,
        string? titleBarColor,
        double? titleBarOpacity,
        string? textColor,
        double? bgOpacity,
        double? borderThickness,
        string? borderColor,
        double? borderOpacity,
        BoxTitleAlignment? titleAlign,
        BoxTitleVisibility? titleVis,
        double? titleFontSize,
        BoxSubGroupViewMode? subGroupViewMode = null,
        double? scrollBarWidth = null)
    {
        if (!string.IsNullOrWhiteSpace(bgColor)) Config.DefaultBackgroundColor = bgColor;
        if (!string.IsNullOrWhiteSpace(titleBarColor)) Config.DefaultTitleBarColor = titleBarColor;
        if (titleBarOpacity.HasValue) Config.TitleBarOpacity = titleBarOpacity.Value;
        if (!string.IsNullOrWhiteSpace(textColor)) Config.DefaultTextColor = textColor;
        if (bgOpacity.HasValue)
        {
            Config.HoverBackgroundOpacity = bgOpacity.Value;
            Config.DefaultBackgroundOpacity = bgOpacity.Value;
        }
        if (borderThickness.HasValue) Config.BorderThickness = borderThickness.Value;
        if (!string.IsNullOrWhiteSpace(borderColor)) Config.BorderColor = borderColor;
        if (borderOpacity.HasValue) Config.BorderOpacity = borderOpacity.Value;
        if (titleAlign.HasValue)
        {
            Config.TitleAlignment = titleAlign.Value;
            Config.TitleCentered = titleAlign.Value == BoxTitleAlignment.Center;
        }
        if (titleVis.HasValue) Config.TitleVisibility = titleVis.Value;
        if (titleFontSize.HasValue) Config.TitleFontSize = titleFontSize.Value;
        if (scrollBarWidth.HasValue) Config.ScrollBarWidth = Math.Clamp(scrollBarWidth.Value, 4.0, 18.0);

        foreach (var f in Config.Fences)
        {
            f.BackgroundColor = null;
            f.TitleBarColor = null;
            f.TitleBarOpacity = null;
            f.TextColor = null;
            f.BackgroundOpacity = null;
            f.BorderThickness = null;
            f.BorderColor = null;
            f.BorderOpacity = null;
            f.TitleAlignmentOverride = null;
            f.TitleVisibilityOverride = null;
            f.TitleFontSize = null;
            f.ScrollBarWidth = null;
            if (subGroupViewMode.HasValue && f.Type == FenceType.Normal)
                f.SubGroupViewMode = subGroupViewMode.Value;
        }

        ApplyAppearanceToAll();
        if (subGroupViewMode.HasValue)
        {
            foreach (var w in _windows)
            {
                if (w.Config.Type == FenceType.Normal && w.Config.SubGroups.Count > 0)
                    w.RefreshItems();
            }
        }
        SaveConfig();
    }

    public void ToggleAllBoxesVisibility()
    {
        Config.BoxesHidden = !Config.BoxesHidden;
        foreach (var w in _windows)
        {
            if (Config.BoxesHidden) w.FadeHide();
            else w.FadeShow();
        }

        if (Config.HideNativeDesktopIcons)
        {
            DesktopHost.SetNativeIconsHidden(true);
        }

        _trayService.RebuildMenu();
        SaveConfig();
    }

    public void SetNativeIconsHidden(bool hide)
    {
        Config.HideNativeDesktopIcons = hide;
        DesktopHost.SetNativeIconsHidden(hide);
        _trayService.RebuildMenu();
        SaveConfig();
    }

    public void CreateNewNormalBoxPrompt()
    {
        var loc = LocalizationService.Instance;
        var dlg = new InputDialog(loc["NewBox"], loc["NewBoxTitlePrompt"], loc["DefaultNewBoxName"]);
        if (dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(dlg.ResultText))
        {
            var fence = new FenceConfig
            {
                Title = dlg.ResultText,
                Type = FenceType.Normal,
                Width = 320,
                Height = 250,
                ExpandedHeight = 250
            };
            RuleEngine.LayoutNewFences(new List<FenceConfig> { fence }, Config.Fences.ToList(), GetPrimaryWorkArea());
            Config.Fences.Add(fence);
            AddAndShowWindow(fence);
            SaveConfig();
        }
    }

    public void CreateNewFolderPortalPrompt()
    {
        var loc = LocalizationService.Instance;
        var dlg = new OpenFolderDialog { Title = loc["SelectPortalFolder"] };
        if (dlg.ShowDialog() == true && Directory.Exists(dlg.FolderName))
        {
            string title = Path.GetFileName(dlg.FolderName);
            if (string.IsNullOrEmpty(title)) title = dlg.FolderName;

            var fence = new FenceConfig
            {
                Title = title,
                Type = FenceType.FolderPortal,
                FolderPath = dlg.FolderName,
                Width = 310,
                Height = 260,
                ExpandedHeight = 260
            };
            RuleEngine.LayoutNewFences(new List<FenceConfig> { fence }, Config.Fences.ToList(), GetPrimaryWorkArea());
            Config.Fences.Add(fence);
            AddAndShowWindow(fence);
            SaveConfig();
        }
    }

    private void AddAndShowWindow(FenceConfig fence)
    {
        var win = new FenceWindow(fence, this, _iconService);
        _windows.Add(win);
        if (Config.BoxesHidden)
        {
            Config.BoxesHidden = false;
            foreach (var w in _windows) w.Show();
        }
        else
        {
            win.Show();
        }
    }

    public void DeleteFence(string fenceId)
    {
        var win = _windows.FirstOrDefault(w => w.Config.Id == fenceId);
        if (win != null)
        {
            win.Close();
            _windows.Remove(win);
        }
        Config.Fences.RemoveAll(f => f.Id == fenceId);
        SaveConfig();
    }

    public void MoveItemBetweenFences(
        string sourceFenceId,
        string targetFenceId,
        string filePath,
        string? targetSubGroupId = null,
        int? insertIndex = null)
    {
        var src = _windows.FirstOrDefault(w => w.Config.Id == sourceFenceId);
        var dst = _windows.FirstOrDefault(w => w.Config.Id == targetFenceId);
        if (dst == null || dst.Config.Type != FenceType.Normal) return;

        if (src != null && src.Config.Type == FenceType.Normal)
        {
            src.Config.RemoveItemFromAll(filePath);
            src.RefreshItems();
        }

        dst.Config.MoveItemToSubGroup(filePath, targetSubGroupId, insertIndex);
        dst.RefreshItems();
        SaveConfig();
    }

    public (int ItemsCount, int FencesCount) RunAutoOrganize()
    {
        var desktopItems = DesktopWatcherService.EnumerateDesktopItems();
        var result = RuleEngine.AutoOrganize(Config, desktopItems, GetPrimaryWorkArea());
        Config.BoxesHidden = false;
        RebuildAllFenceWindows();
        SaveConfig();
        return result;
    }

    public void ShowSettings()
    {
        if (_settingsWindow != null && _settingsWindow.IsLoaded)
        {
            _settingsWindow.Activate();
            return;
        }
        _settingsWindow = new SettingsWindow(this, _configService);
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
    }

    public void ShowQuickSearch()
    {
        if (_quickSearchWindow != null && _quickSearchWindow.IsLoaded)
        {
            _quickSearchWindow.Close();
            _quickSearchWindow = null;
            return;
        }
        _quickSearchWindow = new QuickSearchWindow(this, _iconService);
        _quickSearchWindow.Closed += (_, _) => _quickSearchWindow = null;
        _quickSearchWindow.Show();
        _quickSearchWindow.Activate();
    }

    public void ExportSnapshotPrompt()
    {
        var dlg = new SaveFileDialog
        {
            Filter = "KleeDesker Layout (*.json)|*.json",
            FileName = $"kleedesker-layout-{DateTime.Now:yyyyMMdd-HHmm}.json"
        };
        if (dlg.ShowDialog() == true)
        {
            _configService.ExportSnapshot(dlg.FileName, Config);
            ConfirmDialog.Info(LocalizationService.Instance["AppName"], LocalizationService.Instance["ExportSuccess"]);
        }
    }

    public void ImportSnapshotPrompt()
    {
        var dlg = new OpenFileDialog
        {
            Filter = "KleeDesker Layout (*.json)|*.json"
        };
        if (dlg.ShowDialog() == true)
        {
            var imported = _configService.ImportSnapshot(dlg.FileName);
            if (imported != null)
            {
                Config = imported;
                SaveConfig();
                RebuildAllFenceWindows();
                ApplyRuntimeServices();
                ConfirmDialog.Info(LocalizationService.Instance["AppName"], LocalizationService.Instance["ImportSuccess"]);
            }
        }
    }

    public void RestoreConfigInMemory(AppConfig restored)
    {
        Config = restored;
        SaveConfig();
        RebuildAllFenceWindows();
        ApplyRuntimeServices();
    }

    public void ResetDefaultLayout()
    {
        string lang = Config.Language;
        Config = ConfigService.CreateDefaultConfig();
        Config.Language = lang;
        Config.Rules = RuleEngine.CreateDefaultRules(lang);
        RuleEngine.AutoOrganize(Config, DesktopWatcherService.EnumerateDesktopItems(), GetPrimaryWorkArea());
        SaveConfig();
        RebuildAllFenceWindows();
        ApplyRuntimeServices();
    }

    public IEnumerable<RectBox> GetAllWorkAreas()
    {
        foreach (var screen in WinForms.Screen.AllScreens)
        {
            var wa = screen.WorkingArea;
            yield return new RectBox(wa.Left, wa.Top, wa.Width, wa.Height);
        }
    }

    public RectBox GetPrimaryWorkArea()
    {
        var wa = SystemParameters.WorkArea;
        return new RectBox(wa.Left, wa.Top, wa.Width, wa.Height);
    }

    public IEnumerable<RectBox> GetSiblingBoxRects(string excludeFenceId)
    {
        foreach (var w in _windows)
        {
            if (w.Config.Id != excludeFenceId && w.IsVisible)
            {
                yield return new RectBox(w.Left, w.Top, w.Width, w.Height);
            }
        }
    }

    public IEnumerable<(string BoxTitle, string FilePath)> EnumerateAllSearchableItems()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var fence in Config.Fences)
        {
            if (fence.Type == FenceType.Normal)
            {
                foreach (var p in fence.Items)
                {
                    if ((File.Exists(p) || Directory.Exists(p)) && seen.Add(p))
                        yield return (fence.Title, p);
                }
                foreach (var sg in fence.SubGroups)
                {
                    foreach (var p in sg.Items)
                    {
                        if ((File.Exists(p) || Directory.Exists(p)) && seen.Add(p))
                            yield return ($"{fence.Title} · {sg.Name}", p);
                    }
                }
            }
            else if (fence.Type == FenceType.FolderPortal && !string.IsNullOrEmpty(fence.FolderPath) && Directory.Exists(fence.FolderPath))
            {
                IEnumerable<string> entries;
                try { entries = Directory.EnumerateFileSystemEntries(fence.FolderPath); }
                catch { entries = Array.Empty<string>(); }

                foreach (var p in entries)
                {
                    if (!RuleEngine.ShouldIgnoreDesktopEntry(p) && seen.Add(p))
                        yield return (fence.Title, p);
                }
            }
        }

        foreach (var p in DesktopWatcherService.EnumerateDesktopItems())
        {
            if (seen.Add(p))
                yield return ("Desktop", p);
        }
    }

    private void OnDesktopItemCreated(string fullPath)
    {
        if (!Config.AutoRouteNewDesktopFiles) return;
        if (!File.Exists(fullPath) && !Directory.Exists(fullPath)) return;

        // Skip if already present in any normal box (including sub-groups)
        if (Config.Fences.Any(f => f.Type == FenceType.Normal && f.ContainsItem(fullPath)))
            return;

        bool isDir = Directory.Exists(fullPath);
        var matched = RuleEngine.MatchRule(fullPath, Config.Rules, isDir);
        string targetTitle = matched?.TargetFenceTitle ?? Config.InboxFenceTitle;
        if (string.IsNullOrWhiteSpace(targetTitle)) targetTitle = "Other";

        var targetWin = _windows.FirstOrDefault(w =>
            w.Config.Type == FenceType.Normal &&
            w.Config.Title.Equals(targetTitle, StringComparison.OrdinalIgnoreCase));

        if (targetWin == null)
        {
            var newCfg = new FenceConfig
            {
                Title = targetTitle,
                Type = FenceType.Normal,
                TitleBarColor = matched?.TargetTitleBarColor
            };
            RuleEngine.LayoutNewFences(new List<FenceConfig> { newCfg }, Config.Fences.ToList(), GetPrimaryWorkArea());
            Config.Fences.Add(newCfg);
            targetWin = new FenceWindow(newCfg, this, _iconService);
            _windows.Add(targetWin);
            if (!Config.BoxesHidden) targetWin.Show();
        }

        targetWin.Config.Items.Add(fullPath);
        targetWin.RefreshItems();
        SaveConfig();
    }

    private void OnDesktopItemDeleted(string fullPath)
    {
        _iconService.Invalidate(fullPath);
        bool anyChanged = false;
        foreach (var w in _windows.Where(w => w.Config.Type == FenceType.Normal))
        {
            if (w.Config.RemoveItemFromAll(fullPath))
            {
                w.RefreshItems();
                anyChanged = true;
            }
        }
        if (anyChanged) SaveConfig();
    }

    private void OnDesktopItemRenamed(string oldPath, string newPath)
    {
        _iconService.Invalidate(oldPath);
        bool anyChanged = false;
        foreach (var w in _windows.Where(w => w.Config.Type == FenceType.Normal))
        {
            if (w.Config.RenameItemInAll(oldPath, newPath))
            {
                w.RefreshItems();
                anyChanged = true;
            }
        }
        if (anyChanged) SaveConfig();
    }

    public void SaveConfig() => _configService.Save(Config);

    public string ConfigFilePath => _configService.ConfigPath;

    public void Dispose()
    {
        _alignmentOverlay?.Close();
        _trayService.Dispose();
        _hotkeyService.Dispose();
        _watcherService.Dispose();
        _doubleClickService.Dispose();
        DesktopHost.Dispose();
    }
}
