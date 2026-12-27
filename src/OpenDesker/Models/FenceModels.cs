using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;

namespace OpenDesker.Models;

public enum FenceType
{
    Normal,
    FolderPortal
}

public enum FenceSortMode
{
    Custom,
    NameAsc,
    NameDesc,
    ModifiedDesc,
    TypeAsc
}

public enum RuleMatchType
{
    Shortcut,
    Folder,
    Extension,
    NamePattern
}

public enum BoxTitleAlignment
{
    Left,
    Center,
    Right
}

public enum BoxTitleVisibility
{
    Always,
    OnHover,
    Hidden
}

public enum BoxSubGroupViewMode
{
    Tabs,
    Sections
}

public sealed class FenceSubGroup
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public bool IsCollapsed { get; set; }
    public List<string> Items { get; set; } = new();
}

public sealed class FenceConfig
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = "New Box";
    public FenceType Type { get; set; } = FenceType.Normal;
    public string? FolderPath { get; set; }

    public double Left { get; set; } = 40;
    public double Top { get; set; } = 40;
    public double Width { get; set; } = 320;
    public double Height { get; set; } = 260;
    public double ExpandedHeight { get; set; } = 260;

    public bool IsCollapsed { get; set; }
    public bool IsLocked { get; set; }
    public bool AutoRollup { get; set; }

    public string? BackgroundColor { get; set; }
    public double? BackgroundOpacity { get; set; }
    public string? TitleBarColor { get; set; }
    public double? TitleBarOpacity { get; set; }
    public string? TextColor { get; set; }
    public double? BorderThickness { get; set; }
    public string? BorderColor { get; set; }
    public double? BorderOpacity { get; set; }
    public BoxTitleAlignment? TitleAlignmentOverride { get; set; }
    public BoxTitleVisibility? TitleVisibilityOverride { get; set; }
    public double? TitleFontSize { get; set; }
    public int? IconSize { get; set; }
    public double? ScrollBarWidth { get; set; }

    public FenceSortMode SortMode { get; set; } = FenceSortMode.Custom;
    public List<string> Items { get; set; } = new();
    public List<FenceSubGroup> SubGroups { get; set; } = new();
    public BoxSubGroupViewMode SubGroupViewMode { get; set; } = BoxSubGroupViewMode.Tabs;
    public string? ActiveSubGroupId { get; set; }

    public IEnumerable<string> GetAllItems()
    {
        Items ??= new();
        SubGroups ??= new();
        foreach (var item in Items)
            yield return item;
        foreach (var sg in SubGroups)
        {
            sg.Items ??= new();
            foreach (var item in sg.Items)
                yield return item;
        }
    }

    public bool ContainsItem(string path)
    {
        return GetAllItems().Any(p => p.Equals(path, StringComparison.OrdinalIgnoreCase));
    }

    public int TotalItemCount()
    {
        Items ??= new();
        SubGroups ??= new();
        int count = Items.Count;
        foreach (var sg in SubGroups)
        {
            sg.Items ??= new();
            count += sg.Items.Count;
        }
        return count;
    }

    public string? FindItemSubGroupId(string path)
    {
        SubGroups ??= new();
        foreach (var sg in SubGroups)
        {
            sg.Items ??= new();
            if (sg.Items.Any(p => p.Equals(path, StringComparison.OrdinalIgnoreCase)))
                return sg.Id;
        }
        return null;
    }

    public bool RemoveItemFromAll(string path)
    {
        Items ??= new();
        SubGroups ??= new();
        int removed = Items.RemoveAll(p => p.Equals(path, StringComparison.OrdinalIgnoreCase));
        foreach (var sg in SubGroups)
        {
            sg.Items ??= new();
            removed += sg.Items.RemoveAll(p => p.Equals(path, StringComparison.OrdinalIgnoreCase));
        }
        return removed > 0;
    }

    public bool RenameItemInAll(string oldPath, string newPath)
    {
        Items ??= new();
        SubGroups ??= new();
        bool changed = false;

        int idx = Items.FindIndex(p => p.Equals(oldPath, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0)
        {
            Items[idx] = newPath;
            changed = true;
        }

        foreach (var sg in SubGroups)
        {
            sg.Items ??= new();
            int sgIdx = sg.Items.FindIndex(p => p.Equals(oldPath, StringComparison.OrdinalIgnoreCase));
            if (sgIdx >= 0)
            {
                sg.Items[sgIdx] = newPath;
                changed = true;
            }
        }

        return changed;
    }

    public bool MoveItemToSubGroup(string path, string? targetSubGroupId, int? insertIndex = null)
    {
        RemoveItemFromAll(path);

        List<string> destination = Items;
        if (!string.IsNullOrEmpty(targetSubGroupId))
        {
            var targetGroup = SubGroups.FirstOrDefault(g => g.Id == targetSubGroupId);
            if (targetGroup != null)
            {
                targetGroup.Items ??= new();
                destination = targetGroup.Items;
            }
        }

        if (insertIndex.HasValue)
            destination.Insert(Math.Clamp(insertIndex.Value, 0, destination.Count), path);
        else
            destination.Add(path);

        return true;
    }

    public bool DissolveSubGroup(string subGroupId)
    {
        Items ??= new();
        SubGroups ??= new();
        var group = SubGroups.FirstOrDefault(g => g.Id == subGroupId);
        if (group == null) return false;

        group.Items ??= new();
        foreach (var p in group.Items)
        {
            if (!Items.Contains(p, StringComparer.OrdinalIgnoreCase))
                Items.Add(p);
        }

        SubGroups.Remove(group);
        if (ActiveSubGroupId == subGroupId)
            ActiveSubGroupId = null;

        return true;
    }

    public void SanitizeItems(bool checkDiskExistence = false)
    {
        Items ??= new();
        SubGroups ??= new();

        SubGroups.RemoveAll(g => g == null || string.IsNullOrWhiteSpace(g.Name));
        foreach (var sg in SubGroups)
        {
            if (string.IsNullOrWhiteSpace(sg.Id))
                sg.Id = Guid.NewGuid().ToString("N");
            sg.Name = sg.Name.Trim();
            sg.Items ??= new();
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Sub-group priority: if a path appears in both a sub-group and ungrouped Items, keep it in the sub-group.
        foreach (var sg in SubGroups)
        {
            sg.Items = sg.Items
                .Where(p => !string.IsNullOrWhiteSpace(p) &&
                            (!checkDiskExistence || File.Exists(p) || Directory.Exists(p)) &&
                            seen.Add(p))
                .ToList();
        }

        Items = Items
            .Where(p => !string.IsNullOrWhiteSpace(p) &&
                        (!checkDiskExistence || File.Exists(p) || Directory.Exists(p)) &&
                        seen.Add(p))
            .ToList();

        if (SubGroups.Count == 0)
        {
            ActiveSubGroupId = null;
        }
        else if (ActiveSubGroupId == "__ungrouped__")
        {
            if (Items.Count == 0)
                ActiveSubGroupId = null;
        }
        else if (!string.IsNullOrEmpty(ActiveSubGroupId) &&
                 !SubGroups.Any(g => g.Id == ActiveSubGroupId))
        {
            ActiveSubGroupId = null;
        }
    }
}

public sealed class ClassifyRule
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public string TargetFenceTitle { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
    public int Priority { get; set; } = 100;
    public RuleMatchType MatchType { get; set; } = RuleMatchType.Extension;
    public string Pattern { get; set; } = string.Empty;
    public string? TargetTitleBarColor { get; set; }
}

public sealed class AppConfig
{
    public string Language { get; set; } = "zh-CN";
    public bool AutoStart { get; set; }
    public bool HideNativeDesktopIcons { get; set; } = true;
    public bool DoubleClickDesktopToToggle { get; set; } = true;
    public bool BoxesHidden { get; set; }
    public bool AutoRouteNewDesktopFiles { get; set; } = true;

    public string ToggleHotkey { get; set; } = "Ctrl+Alt+H";
    public string SearchHotkey { get; set; } = "Alt+Space";

    public string ThemePreset { get; set; } = "SeamlessGlass";
    public string DefaultBackgroundColor { get; set; } = "#141822";
    public double DefaultBackgroundOpacity { get; set; } = 0.56;
    public double IdleBackgroundOpacity { get; set; } = 0.24;
    public double HoverBackgroundOpacity { get; set; } = 0.56;
    public string DefaultTitleBarColor { get; set; } = "#141822";
    public double TitleBarOpacity { get; set; } = 0.0;
    public string DefaultTextColor { get; set; } = "#F8FAFC";
    public string BorderColor { get; set; } = "#FFFFFF";
    public double BorderOpacity { get; set; } = 0.22;
    public double BorderThickness { get; set; } = 1.0;
    public double CornerRadius { get; set; } = 14;
    public bool EnableBlur { get; set; } = true;
    public bool BorderlessWhenIdle { get; set; } = false;
    public bool ShowHeaderSeparator { get; set; } = false;
    public bool ShowItemCount { get; set; } = false;
    public bool TitleCentered { get; set; } = false;
    public BoxTitleAlignment TitleAlignment { get; set; } = BoxTitleAlignment.Left;
    public BoxTitleVisibility TitleVisibility { get; set; } = BoxTitleVisibility.Always;
    public double TitleFontSize { get; set; } = 13.0;
    public bool ShowItemLabels { get; set; } = true;
    public double ItemSpacing { get; set; } = 4.0;
    public double ContentPadding { get; set; } = 8.0;
    public double ScrollBarWidth { get; set; } = 10.0;
    public bool HideControlsUntilHover { get; set; } = true;
    public bool EnableHoverEffect { get; set; } = true;
    public bool EnableSmoothAnimations { get; set; } = true;
    public bool UseTextShadow { get; set; } = true;
    public int DefaultIconSize { get; set; } = 48;
    public bool ShowFileExtensions { get; set; }
    public bool SnapToGrid { get; set; } = true;
    public double GridSnapSize { get; set; } = 12;
    public bool SnapToEdges { get; set; } = true;

    public string InboxFenceTitle { get; set; } = "其他文件";

    public List<FenceConfig> Fences { get; set; } = new();
    public List<ClassifyRule> Rules { get; set; } = new();
}

public sealed class DesktopItemViewModel : INotifyPropertyChanged
{
    private string _displayName = string.Empty;
    private ImageSource? _icon;
    private bool _isSelected;
    private bool _isRenaming;

    public string FullPath { get; set; } = string.Empty;
    public string? SubGroupId { get; set; }
    public bool IsDirectory { get; set; }
    public bool IsShortcut { get; set; }
    public string TooltipText { get; set; } = string.Empty;

    public string DisplayName
    {
        get => _displayName;
        set { if (_displayName != value) { _displayName = value; OnPropertyChanged(); } }
    }

    public ImageSource? Icon
    {
        get => _icon;
        set { if (_icon != value) { _icon = value; OnPropertyChanged(); } }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set { if (_isSelected != value) { _isSelected = value; OnPropertyChanged(); } }
    }

    public bool IsRenaming
    {
        get => _isRenaming;
        set { if (_isRenaming != value) { _isRenaming = value; OnPropertyChanged(); } }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class FenceSectionViewModel : INotifyPropertyChanged
{
    private string _title = string.Empty;
    private bool _isCollapsed;

    public string? SubGroupId { get; init; }
    public bool IsUngrouped => SubGroupId == null;

    public string Title
    {
        get => _title;
        set { if (_title != value) { _title = value; OnPropertyChanged(); } }
    }

    public bool IsCollapsed
    {
        get => _isCollapsed;
        set
        {
            if (_isCollapsed != value)
            {
                _isCollapsed = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ChevronGlyph));
                OnPropertyChanged(nameof(ItemsVisibility));
                OnPropertyChanged(nameof(EmptyDropHintVisibility));
            }
        }
    }

    public string CountDisplay => $"({Items.Count})";
    public string ChevronGlyph => IsCollapsed ? "▸" : "▾";
    public Visibility ItemsVisibility => IsCollapsed ? Visibility.Collapsed : Visibility.Visible;
    public Visibility EmptyDropHintVisibility => (!IsCollapsed && Items.Count == 0) ? Visibility.Visible : Visibility.Collapsed;
    public ObservableCollection<DesktopItemViewModel> Items { get; } = new();

    public void NotifyItemsChanged()
    {
        OnPropertyChanged(nameof(CountDisplay));
        OnPropertyChanged(nameof(EmptyDropHintVisibility));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public readonly record struct RectBox(double Left, double Top, double Width, double Height)
{
    public double Right => Left + Width;
    public double Bottom => Top + Height;
}
