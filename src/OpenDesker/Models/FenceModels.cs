using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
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

    public FenceSortMode SortMode { get; set; } = FenceSortMode.Custom;
    public List<string> Items { get; set; } = new();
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

public readonly record struct RectBox(double Left, double Top, double Width, double Height)
{
    public double Right => Left + Width;
    public double Bottom => Top + Height;
}
