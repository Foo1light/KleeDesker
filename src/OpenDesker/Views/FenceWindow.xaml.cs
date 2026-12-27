using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Win32;
using OpenDesker.Interop;
using OpenDesker.Models;
using OpenDesker.Services;

namespace OpenDesker.Views;

internal sealed class FenceDragPayload
{
    public string SourceFenceId { get; init; } = string.Empty;
    public FenceType SourceFenceType { get; init; }
    public string? SourceSubGroupId { get; init; }
    public string FilePath { get; init; } = string.Empty;
}

internal static class DragContext
{
    public static FenceDragPayload? ActivePayload { get; set; }
}

public partial class FenceWindow : Window, INotifyPropertyChanged
{
    private const double TitleBarHeight = 34;
    private const double MinBoxWidth = 180;
    private const double MinBoxHeight = 96;
    private const string UngroupedTabSentinel = "__ungrouped__";

    private static readonly DropShadowEffect SharedTextShadow = CreateFrozenShadow();

    private readonly FenceManager _manager;
    private readonly ShellIconService _iconService;
    private readonly DispatcherTimer _rollupCollapseTimer;

    private string? _currentPortalDirectory;
    private FileSystemWatcher? _portalWatcher;

    private bool _isHovered;
    private bool _isDraggingWindow;
    private Point _dragStartScreen;
    private double _dragStartLeft;
    private double _dragStartTop;
    private Win32Native.POINT _resizeStartCursor;
    private double _resizeStartLeft;
    private double _resizeStartTop;
    private double _resizeStartWidth;
    private double _resizeStartHeight;
    private DateTime _lastTitleClickTime = DateTime.MinValue;

    private Point _itemDragStartPoint;
    private DesktopItemViewModel? _potentialDragItem;
    private DesktopItemViewModel? _selectedItem;
    private DateTime _lastItemClickTime = DateTime.MinValue;
    private string? _lastClickedPath;
    private DateTime _lastTabClickTime = DateTime.MinValue;
    private string? _lastClickedTabId;
    private bool _isUngroupedSectionCollapsed;
    private bool _lastAppearanceIsLight;
    private bool _isContextMenuOpen;

    public FenceConfig Config { get; }
    public ObservableCollection<DesktopItemViewModel> Items { get; } = new();
    public ObservableCollection<FenceSectionViewModel> Sections { get; } = new();
    public string EmptySectionDropHintText => LocalizationService.Instance["EmptySectionDropHint"];
    private bool HasSubGroups => Config.Type == FenceType.Normal && Config.SubGroups.Count > 0;

    private int _effectiveIconSize = 48;
    public int EffectiveIconSize
    {
        get => _effectiveIconSize;
        private set
        {
            if (_effectiveIconSize != value)
            {
                _effectiveIconSize = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(TileWidth));
            }
        }
    }

    public double TileWidth => EffectiveIconSize + 36;

    private Brush _effectiveTextBrush = Brushes.White;
    public Brush EffectiveTextBrush
    {
        get => _effectiveTextBrush;
        private set { _effectiveTextBrush = value; OnPropertyChanged(); }
    }

    private Effect? _labelShadowEffect;
    public Effect? LabelShadowEffect
    {
        get => _labelShadowEffect;
        private set { _labelShadowEffect = value; OnPropertyChanged(); }
    }

    private Visibility _labelVisibility = Visibility.Visible;
    public Visibility LabelVisibility
    {
        get => _labelVisibility;
        private set { _labelVisibility = value; OnPropertyChanged(); }
    }

    private Thickness _itemMargin = new(2);
    public Thickness ItemMargin
    {
        get => _itemMargin;
        private set { _itemMargin = value; OnPropertyChanged(); }
    }

    private double _effectiveScrollBarWidth = 10.0;
    public double EffectiveScrollBarWidth
    {
        get => _effectiveScrollBarWidth;
        private set
        {
            if (Math.Abs(_effectiveScrollBarWidth - value) > 0.01)
            {
                _effectiveScrollBarWidth = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(EffectiveScrollBarCornerRadius));
            }
        }
    }

    public CornerRadius EffectiveScrollBarCornerRadius => new(Math.Max(2.0, EffectiveScrollBarWidth / 2.0));

    private Brush _effectiveScrollBarTrackBrush = new SolidColorBrush(Color.FromArgb(20, 255, 255, 255));
    public Brush EffectiveScrollBarTrackBrush
    {
        get => _effectiveScrollBarTrackBrush;
        private set { _effectiveScrollBarTrackBrush = value; OnPropertyChanged(); }
    }

    private Brush _effectiveScrollBarThumbBrush = new SolidColorBrush(Color.FromArgb(95, 255, 255, 255));
    public Brush EffectiveScrollBarThumbBrush
    {
        get => _effectiveScrollBarThumbBrush;
        private set { _effectiveScrollBarThumbBrush = value; OnPropertyChanged(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private static DropShadowEffect CreateFrozenShadow()
    {
        var eff = new DropShadowEffect
        {
            Color = Colors.Black,
            BlurRadius = 4,
            ShadowDepth = 1,
            Opacity = 0.72
        };
        eff.Freeze();
        return eff;
    }

    public FenceWindow(FenceConfig config, FenceManager manager, ShellIconService iconService)
    {
        InitializeComponent();
        DataContext = this;
        Config = config;
        _manager = manager;
        _iconService = iconService;
        ItemsList.ItemsSource = Items;
        SectionsList.ItemsSource = Sections;

        _rollupCollapseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        _rollupCollapseTimer.Tick += (_, _) =>
        {
            _rollupCollapseTimer.Stop();
            if (Config.AutoRollup && !Config.IsCollapsed && !_isContextMenuOpen && !IsMouseOver && TitleEditBox.Visibility != Visibility.Visible)
            {
                SetCollapsed(true, persistExpandedHeight: false);
            }
        };

        Left = Config.Left;
        Top = Config.Top;
        Width = Math.Max(MinBoxWidth, Config.Width);
        if (Config.ExpandedHeight < MinBoxHeight)
            Config.ExpandedHeight = Math.Max(MinBoxHeight, Config.Height);

        Height = Config.IsCollapsed ? TitleBarHeight : Math.Max(MinBoxHeight, Config.ExpandedHeight);

        if (Config.Type == FenceType.FolderPortal)
            _currentPortalDirectory = Config.FolderPath;

        Loaded += FenceWindow_Loaded;
        SizeChanged += FenceWindow_SizeChanged;
        PreviewMouseLeftButtonDown += FenceWindow_PreviewMouseLeftButtonDown;
        Deactivated += (_, _) =>
        {
            if (!_isContextMenuOpen)
            {
                SelectItem(null);
            }
        };
        Closed += (_, _) => StopPortalWatcher();
    }

    private void FenceWindow_Loaded(object sender, RoutedEventArgs e)
    {
        _manager.DesktopHost.AttachToDesktopLayer(this, () => !_isDraggingWindow);
        ApplyAppearance();
        RefreshItems();
        UpdateCollapseVisuals(animate: false);
        UpdateLockVisuals();
        UpdateRollupVisuals();
        SetupPortalWatcher();
    }

    private void FenceWindow_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!_isDraggingWindow)
        {
            UpdateBackdropRegion();
        }
        Dispatcher.BeginInvoke(UpdateCenteredTitlePosition, DispatcherPriority.Loaded);
    }

    private void UpdateBackdropRegion()
    {
        var global = _manager.Config;
        double radius = Math.Max(0, Math.Min(20, global.CornerRadius));
        bool isZenIdle = global.BorderlessWhenIdle && !_isHovered && !_isContextMenuOpen;
        bool useBlur = global.EnableBlur && !isZenIdle;
        DesktopHostService.UpdateRoundedBlurRegion(this, radius, useBlur);
    }

    public void ApplyAppearance()
    {
        var global = _manager.Config;
        string bgHex = Config.BackgroundColor ?? global.DefaultBackgroundColor;
        string titleBarHex = Config.TitleBarColor ?? global.DefaultTitleBarColor;
        string textHex = Config.TextColor ?? global.DefaultTextColor;
        string borderHex = Config.BorderColor ?? global.BorderColor;
        double radius = Math.Max(0, Math.Min(24, global.CornerRadius));

        bool rawHover = _isHovered || _isContextMenuOpen;
        bool hoverEffectActive = global.EnableHoverEffect && rawHover;
        bool isZenIdle = global.BorderlessWhenIdle && !rawHover;

        double targetOpacity = Config.BackgroundOpacity ??
                               (hoverEffectActive ? global.HoverBackgroundOpacity : global.IdleBackgroundOpacity);
        if (isZenIdle) targetOpacity = 0.0;

        Color bgColor = ParseColor(bgHex, Color.FromRgb(20, 24, 34));
        Color titleBarColor = ParseColor(titleBarHex, bgColor);
        Color textColor = ParseColor(textHex, Color.FromRgb(248, 250, 252));
        Color borderColor = ParseColor(borderHex, Colors.White);

        byte bodyAlpha = isZenIdle ? (byte)0 : (byte)Math.Clamp((int)(targetOpacity * 255), 4, 245);
        Color targetGlassColor = Color.FromArgb(bodyAlpha, bgColor.R, bgColor.G, bgColor.B);

        if (RootBorder.Background is SolidColorBrush currentBrush && !currentBrush.IsFrozen && global.EnableSmoothAnimations && IsLoaded)
        {
            currentBrush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(targetGlassColor, TimeSpan.FromMilliseconds(180)));
        }
        else
        {
            RootBorder.Background = new SolidColorBrush(targetGlassColor);
        }

        // Top Header Bar Color & Opacity (independent immersive tint)
        double titleBarOpacity = isZenIdle ? 0.0 : Math.Clamp(Config.TitleBarOpacity ?? global.TitleBarOpacity, 0.0, 0.95);
        byte titleBarAlpha = (byte)Math.Clamp((int)(titleBarOpacity * 255), 0, 245);
        Color targetTitleBarColor = Color.FromArgb(titleBarAlpha, titleBarColor.R, titleBarColor.G, titleBarColor.B);

        if (TitleBarBorder.Background is SolidColorBrush tbBrush && !tbBrush.IsFrozen && global.EnableSmoothAnimations && IsLoaded)
        {
            tbBrush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(targetTitleBarColor, TimeSpan.FromMilliseconds(180)));
        }
        else
        {
            TitleBarBorder.Background = new SolidColorBrush(targetTitleBarColor);
        }

        RootBorder.CornerRadius = new CornerRadius(radius);

        // Configurable Border Thickness (0 = borderless .. 4px) + Color + Opacity
        double borderThick = isZenIdle ? 0.0 : Math.Clamp(Config.BorderThickness ?? global.BorderThickness, 0.0, 4.0);
        double borderOpacity = isZenIdle ? 0.0 : Math.Clamp(Config.BorderOpacity ?? global.BorderOpacity, 0.0, 1.0);
        RootBorder.BorderThickness = new Thickness(borderThick);

        if (borderThick <= 0.01 || borderOpacity <= 0.01)
        {
            RootBorder.BorderBrush = Brushes.Transparent;
        }
        else
        {
            byte bAlpha = (byte)Math.Clamp((int)(borderOpacity * 255), 0, 255);
            RootBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(bAlpha, borderColor.R, borderColor.G, borderColor.B));
        }

        bool isLight = (bgColor.R * 0.299 + bgColor.G * 0.587 + bgColor.B * 0.114) > 155;
        _lastAppearanceIsLight = isLight;
        OnPropertyChanged(nameof(EmptySectionDropHintText));

        // Title Font Size, Alignment (Left / Center / Right) & Visibility (Always / OnHover / Hidden)
        double titleFontSize = Math.Clamp(Config.TitleFontSize ?? global.TitleFontSize, 10, 20);
        TitleTextBlock.FontSize = titleFontSize;
        CountTextBlock.FontSize = Math.Max(10, titleFontSize - 2);
        HeaderRow.Height = new GridLength(Math.Max(34, titleFontSize + 20));

        var align = Config.TitleAlignmentOverride ?? global.TitleAlignment;
        var vis = Config.TitleVisibilityOverride ?? global.TitleVisibility;

        bool hasPortalBadge = Config.Type == FenceType.FolderPortal;
        bool hasUpBtn = PortalUpBtn.Visibility == Visibility.Visible;
        double leftOffset = (hasPortalBadge ? 22 : 0) + (hasUpBtn ? 28 : 0);

        switch (align)
        {
            case BoxTitleAlignment.Center:
                TitleDisplayPanel.HorizontalAlignment = HorizontalAlignment.Left;
                Dispatcher.BeginInvoke(UpdateCenteredTitlePosition, DispatcherPriority.Loaded);
                break;
            case BoxTitleAlignment.Right:
                TitleDisplayPanel.HorizontalAlignment = HorizontalAlignment.Right;
                double rightOffset = (!global.HideControlsUntilHover || rawHover) ? 84 : 2;
                TitleDisplayPanel.Margin = new Thickness(0, 0, rightOffset, 0);
                break;
            default:
                TitleDisplayPanel.HorizontalAlignment = HorizontalAlignment.Left;
                TitleDisplayPanel.Margin = new Thickness(leftOffset, 0, 0, 0);
                break;
        }

        double targetTitleOpacity = vis switch
        {
            BoxTitleVisibility.Hidden => 0.0,
            BoxTitleVisibility.OnHover => rawHover ? 1.0 : 0.0,
            _ => 1.0
        };
        if (global.EnableSmoothAnimations && IsLoaded)
        {
            TitleDisplayPanel.BeginAnimation(OpacityProperty, new DoubleAnimation(targetTitleOpacity, TimeSpan.FromMilliseconds(160)));
        }
        else
        {
            TitleDisplayPanel.BeginAnimation(OpacityProperty, null);
            TitleDisplayPanel.Opacity = targetTitleOpacity;
        }

        HeaderSeparator.Visibility = (global.ShowHeaderSeparator && !Config.IsCollapsed && !isZenIdle)
            ? Visibility.Visible
            : Visibility.Collapsed;
        HeaderSeparator.Background = new SolidColorBrush(isLight
            ? Color.FromArgb(28, 15, 23, 42)
            : Color.FromArgb(26, 255, 255, 255));

        CountTextBlock.Visibility = global.ShowItemCount ? Visibility.Visible : Visibility.Collapsed;

        // Text & vector stroke colors
        var textBrush = new SolidColorBrush(textColor);
        EffectiveTextBrush = textBrush;
        TitleTextBlock.Foreground = textBrush;
        CountTextBlock.Foreground = textBrush;
        EmptyHintText.Foreground = textBrush;
        PortalUpPath.Stroke = textBrush;
        PortalBadgePath.Stroke = textBrush;
        LockIconPath.Stroke = textBrush;
        RollupIconPath.Stroke = textBrush;
        CollapseIconPath.Stroke = textBrush;
        MenuIconPath.Stroke = textBrush;

        // Labels visibility, spacing & padding
        LabelVisibility = global.ShowItemLabels ? Visibility.Visible : Visibility.Collapsed;
        double pad = Math.Clamp(global.ContentPadding, 2, 20);
        ItemsScroller.Padding = new Thickness(pad, 4, pad, pad);
        SubGroupTabBar.Padding = new Thickness(pad, 2, pad, 4);
        double spacing = Math.Clamp(global.ItemSpacing, 0, 14);
        ItemMargin = new Thickness(spacing / 2.0);

        // Text shadow for readability directly over bright/detailed wallpapers
        Effect? shadow = global.UseTextShadow ? SharedTextShadow : null;
        LabelShadowEffect = shadow;
        TitleTextBlock.Effect = shadow;
        CountTextBlock.Effect = shadow;

        // Header controls visibility (hover-reveal vs always visible)
        double targetControlsOpacity = (!global.HideControlsUntilHover || rawHover) ? 0.92 : 0.0;
        if (global.EnableSmoothAnimations && IsLoaded)
        {
            HeaderControlsPanel.BeginAnimation(OpacityProperty, new DoubleAnimation(targetControlsOpacity, TimeSpan.FromMilliseconds(160)));
        }
        else
        {
            HeaderControlsPanel.BeginAnimation(OpacityProperty, null);
            HeaderControlsPanel.Opacity = targetControlsOpacity;
        }
        HeaderControlsPanel.IsHitTestVisible = targetControlsOpacity > 0.05;

        // Scrollbar only appears when hovering, with configurable width & clear contrast
        EffectiveScrollBarWidth = Math.Clamp(Config.ScrollBarWidth ?? global.ScrollBarWidth, 4.0, 18.0);
        EffectiveScrollBarTrackBrush = new SolidColorBrush(isLight
            ? Color.FromArgb(18, 15, 23, 42)
            : Color.FromArgb(22, 255, 255, 255));
        EffectiveScrollBarThumbBrush = new SolidColorBrush(isLight
            ? Color.FromArgb(88, 15, 23, 42)
            : Color.FromArgb(100, 255, 255, 255));
        ItemsScroller.VerticalScrollBarVisibility = rawHover
            ? ScrollBarVisibility.Auto
            : ScrollBarVisibility.Hidden;

        int newIconSize = Config.IconSize ?? global.DefaultIconSize;
        if (EffectiveIconSize != newIconSize)
        {
            EffectiveIconSize = newIconSize;
            RefreshItems();
        }
        else
        {
            foreach (var item in Items)
                item.DisplayName = ShellIconService.GetDisplayName(item.FullPath, global.ShowFileExtensions);
            foreach (var sec in Sections)
            {
                foreach (var item in sec.Items)
                    item.DisplayName = ShellIconService.GetDisplayName(item.FullPath, global.ShowFileExtensions);
            }
        }

        if (HasSubGroups && Config.SubGroupViewMode == BoxSubGroupViewMode.Tabs)
        {
            RebuildSubGroupTabBar();
        }

        TitleTextBlock.Text = GetEffectiveTitle();
        EmptyHintText.Text = (HasSubGroups && Config.SubGroupViewMode == BoxSubGroupViewMode.Tabs && Config.ActiveSubGroupId != null)
            ? LocalizationService.Instance["EmptySubGroupHint"]
            : LocalizationService.Instance["EmptyBoxHint"];
        PortalBadgePath.Visibility = Config.Type == FenceType.FolderPortal ? Visibility.Visible : Visibility.Collapsed;

        bool useBlur = global.EnableBlur && !_isDraggingWindow && !isZenIdle;
        DesktopHostService.SetBlurBehind(this, useBlur, bgColor, bodyAlpha);
        UpdateBackdropRegion();
    }

    public void FadeShow()
    {
        if (IsVisible && Opacity >= 0.99) return;
        BeginAnimation(OpacityProperty, null);
        if (_manager.Config.EnableSmoothAnimations)
        {
            Opacity = 0;
            Show();
            DesktopHostService.SetBlurBehind(this, false);
            var anim = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180))
            {
                FillBehavior = FillBehavior.Stop,
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            anim.Completed += (_, _) =>
            {
                Opacity = 1;
                ApplyAppearance();
                _manager.DesktopHost.SendToDesktopBottom(this);
            };
            BeginAnimation(OpacityProperty, anim);
        }
        else
        {
            Opacity = 1;
            Show();
            ApplyAppearance();
            _manager.DesktopHost.SendToDesktopBottom(this);
        }
    }

    public void FadeHide()
    {
        if (!IsVisible) return;
        BeginAnimation(OpacityProperty, null);
        if (_manager.Config.EnableSmoothAnimations)
        {
            var anim = new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(160))
            {
                FillBehavior = FillBehavior.Stop,
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
            };
            anim.Completed += (_, _) =>
            {
                Hide();
                Opacity = 1;
            };
            BeginAnimation(OpacityProperty, anim);
        }
        else
        {
            Hide();
            Opacity = 1;
        }
    }

    private string GetEffectiveTitle()
    {
        if (Config.Type == FenceType.FolderPortal &&
            !string.IsNullOrEmpty(_currentPortalDirectory) &&
            !string.IsNullOrEmpty(Config.FolderPath) &&
            !_currentPortalDirectory.Equals(Config.FolderPath, StringComparison.OrdinalIgnoreCase))
        {
            return $"{Config.Title} / {Path.GetFileName(_currentPortalDirectory)}";
        }
        return Config.Title;
    }

    private DesktopItemViewModel CreateItemViewModel(string path, string? subGroupId, bool showExt, int iconSize)
    {
        bool isDir = Directory.Exists(path);
        string ext = Path.GetExtension(path);
        bool isShortcut = !isDir && (ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase) || ext.Equals(".url", StringComparison.OrdinalIgnoreCase));
        return new DesktopItemViewModel
        {
            FullPath = path,
            SubGroupId = subGroupId,
            IsDirectory = isDir,
            IsShortcut = isShortcut,
            DisplayName = ShellIconService.GetDisplayName(path, showExt),
            TooltipText = path,
            Icon = _iconService.GetIcon(path, iconSize)
        };
    }

    public void RefreshItems()
    {
        Items.Clear();
        Sections.Clear();
        _selectedItem = null;

        bool showExt = _manager.Config.ShowFileExtensions;
        int iconSize = EffectiveIconSize;

        if (Config.Type == FenceType.FolderPortal)
        {
            SubGroupTabBar.Visibility = Visibility.Collapsed;
            ItemsList.Visibility = Visibility.Visible;
            SectionsList.Visibility = Visibility.Collapsed;

            string? dir = _currentPortalDirectory ?? Config.FolderPath;
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            {
                UpdateCountsAndEmptyHint();
                UpdatePortalUpButton();
                return;
            }

            IEnumerable<string> rawPaths;
            try
            {
                rawPaths = Directory.EnumerateFileSystemEntries(dir)
                    .Where(p => !RuleEngine.ShouldIgnoreDesktopEntry(p))
                    .ToList();
            }
            catch
            {
                rawPaths = Array.Empty<string>();
            }

            foreach (var path in ApplySorting(rawPaths))
            {
                Items.Add(CreateItemViewModel(path, null, showExt, iconSize));
            }
        }
        else
        {
            Config.SanitizeItems(checkDiskExistence: true);

            if (!HasSubGroups)
            {
                SubGroupTabBar.Visibility = Visibility.Collapsed;
                ItemsList.Visibility = Visibility.Visible;
                SectionsList.Visibility = Visibility.Collapsed;

                foreach (var path in ApplySorting(Config.Items))
                {
                    Items.Add(CreateItemViewModel(path, null, showExt, iconSize));
                }
            }
            else if (Config.SubGroupViewMode == BoxSubGroupViewMode.Tabs)
            {
                SubGroupTabBar.Visibility = Visibility.Visible;
                ItemsList.Visibility = Visibility.Visible;
                SectionsList.Visibility = Visibility.Collapsed;

                if (string.IsNullOrEmpty(Config.ActiveSubGroupId))
                {
                    var allPaths = Config.GetAllItems().ToList();
                    foreach (var path in ApplySorting(allPaths))
                    {
                        Items.Add(CreateItemViewModel(path, Config.FindItemSubGroupId(path), showExt, iconSize));
                    }
                }
                else if (Config.ActiveSubGroupId == UngroupedTabSentinel)
                {
                    foreach (var path in ApplySorting(Config.Items))
                    {
                        Items.Add(CreateItemViewModel(path, null, showExt, iconSize));
                    }
                }
                else
                {
                    var activeGroup = Config.SubGroups.FirstOrDefault(g => g.Id == Config.ActiveSubGroupId);
                    if (activeGroup != null)
                    {
                        foreach (var path in ApplySorting(activeGroup.Items))
                        {
                            Items.Add(CreateItemViewModel(path, activeGroup.Id, showExt, iconSize));
                        }
                    }
                }

                RebuildSubGroupTabBar();
            }
            else
            {
                SubGroupTabBar.Visibility = Visibility.Collapsed;
                ItemsList.Visibility = Visibility.Collapsed;
                SectionsList.Visibility = Visibility.Visible;

                foreach (var sg in Config.SubGroups)
                {
                    var section = new FenceSectionViewModel
                    {
                        SubGroupId = sg.Id,
                        Title = sg.Name,
                        IsCollapsed = sg.IsCollapsed
                    };
                    foreach (var path in ApplySorting(sg.Items))
                    {
                        section.Items.Add(CreateItemViewModel(path, sg.Id, showExt, iconSize));
                    }
                    section.NotifyItemsChanged();
                    Sections.Add(section);
                }

                if (Config.Items.Count > 0)
                {
                    var ungrouped = new FenceSectionViewModel
                    {
                        SubGroupId = null,
                        Title = LocalizationService.Instance["TabUngrouped"],
                        IsCollapsed = _isUngroupedSectionCollapsed
                    };
                    foreach (var path in ApplySorting(Config.Items))
                    {
                        ungrouped.Items.Add(CreateItemViewModel(path, null, showExt, iconSize));
                    }
                    ungrouped.NotifyItemsChanged();
                    Sections.Add(ungrouped);
                }
            }
        }

        UpdateCountsAndEmptyHint();
        UpdatePortalUpButton();
        Dispatcher.BeginInvoke(UpdateCenteredTitlePosition, DispatcherPriority.Loaded);
    }

    private void RebuildSubGroupTabBar()
    {
        SubGroupTabsPanel.Children.Clear();
        if (!HasSubGroups || Config.SubGroupViewMode != BoxSubGroupViewMode.Tabs)
            return;

        var loc = LocalizationService.Instance;
        var global = _manager.Config;
        bool isLight = _lastAppearanceIsLight;
        bool rawHover = _isHovered || _isContextMenuOpen;

        Brush GetIdleBg() => new SolidColorBrush(isLight
            ? Color.FromArgb(24, 15, 23, 42)
            : Color.FromArgb(26, 255, 255, 255));
        Brush GetIdleBorder() => new SolidColorBrush(isLight
            ? Color.FromArgb(30, 15, 23, 42)
            : Color.FromArgb(28, 255, 255, 255));
        Brush GetHoverBg() => new SolidColorBrush(isLight
            ? Color.FromArgb(44, 15, 23, 42)
            : Color.FromArgb(52, 255, 255, 255));
        Brush GetActiveBg() => new SolidColorBrush(isLight
            ? Color.FromArgb(46, 38, 96, 200)
            : Color.FromArgb(195, 38, 96, 200));
        Brush GetActiveBorder() => new SolidColorBrush(isLight
            ? Color.FromArgb(145, 38, 96, 200)
            : Color.FromArgb(180, 96, 165, 250));
        Brush GetDropBg() => new SolidColorBrush(Color.FromArgb(120, 38, 96, 200));
        Brush GetDropBorder() => new SolidColorBrush(Color.FromArgb(230, 96, 165, 250));

        Border CreateTabPill(string label, string? tabId, FenceSubGroup? subGroup, string? tooltip)
        {
            bool isActive = Config.ActiveSubGroupId == tabId;
            var txt = new TextBlock
            {
                Text = label,
                FontSize = 11.5,
                FontWeight = isActive ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = EffectiveTextBrush,
                Effect = LabelShadowEffect,
                VerticalAlignment = VerticalAlignment.Center
            };

            var pill = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(9, 2.5, 9, 2.5),
                Margin = new Thickness(0, 0, 5, 3),
                BorderThickness = new Thickness(1),
                Background = isActive ? GetActiveBg() : GetIdleBg(),
                BorderBrush = isActive ? GetActiveBorder() : GetIdleBorder(),
                Cursor = Cursors.Hand,
                ToolTip = tooltip,
                AllowDrop = true,
                Child = txt
            };

            pill.MouseEnter += (_, _) =>
            {
                if (!isActive) pill.Background = GetHoverBg();
            };
            pill.MouseLeave += (_, _) =>
            {
                pill.Background = isActive ? GetActiveBg() : GetIdleBg();
                pill.BorderBrush = isActive ? GetActiveBorder() : GetIdleBorder();
            };

            pill.MouseLeftButtonUp += (_, e) =>
            {
                if (subGroup != null)
                {
                    var now = DateTime.UtcNow;
                    if (_lastClickedTabId == subGroup.Id &&
                        (now - _lastTabClickTime).TotalMilliseconds <= Win32Native.GetDoubleClickTime())
                    {
                        _lastTabClickTime = DateTime.MinValue;
                        _lastClickedTabId = null;
                        RenameSubGroupPrompt(subGroup);
                        e.Handled = true;
                        return;
                    }
                    _lastTabClickTime = now;
                    _lastClickedTabId = subGroup.Id;
                }
                else
                {
                    _lastTabClickTime = DateTime.MinValue;
                    _lastClickedTabId = null;
                }

                if (Config.ActiveSubGroupId != tabId)
                {
                    Config.ActiveSubGroupId = tabId;
                    RefreshItems();
                    _manager.SaveConfig();
                }
                e.Handled = true;
            };

            pill.MouseRightButtonUp += (_, e) =>
            {
                if (subGroup != null)
                {
                    OpenSubGroupContextMenu(subGroup);
                    e.Handled = true;
                }
            };

            bool CanAcceptDrop(DragEventArgs args)
            {
                var internalDrag = DragContext.ActivePayload;
                bool hasFiles = args.Data.GetDataPresent(DataFormats.FileDrop);
                if (internalDrag == null && !hasFiles) return false;
                if (internalDrag != null && internalDrag.SourceFenceId == Config.Id && tabId == null)
                    return false;
                return true;
            }

            pill.DragOver += (_, e) =>
            {
                if (!CanAcceptDrop(e))
                {
                    e.Effects = DragDropEffects.None;
                    return;
                }
                pill.Background = GetDropBg();
                pill.BorderBrush = GetDropBorder();
                e.Effects = e.KeyStates.HasFlag(DragDropKeyStates.ControlKey)
                    ? DragDropEffects.Copy
                    : DragDropEffects.Move;
                e.Handled = true;
            };

            pill.DragLeave += (_, _) =>
            {
                pill.Background = isActive ? GetActiveBg() : GetIdleBg();
                pill.BorderBrush = isActive ? GetActiveBorder() : GetIdleBorder();
            };

            pill.Drop += (_, e) =>
            {
                pill.Background = isActive ? GetActiveBg() : GetIdleBg();
                pill.BorderBrush = isActive ? GetActiveBorder() : GetIdleBorder();
                if (!CanAcceptDrop(e)) return;

                e.Handled = true;
                string? targetSubGroupId = tabId == UngroupedTabSentinel ? null : tabId;
                var internalDrag = DragContext.ActivePayload;
                if (internalDrag != null)
                {
                    if (internalDrag.SourceFenceId == Config.Id)
                    {
                        if (tabId != null)
                        {
                            Config.MoveItemToSubGroup(internalDrag.FilePath, targetSubGroupId);
                            RefreshItems();
                            _manager.SaveConfig();
                        }
                    }
                    else
                    {
                        _manager.MoveItemBetweenFences(internalDrag.SourceFenceId, Config.Id, internalDrag.FilePath, targetSubGroupId);
                    }
                    return;
                }

                if (e.Data.GetDataPresent(DataFormats.FileDrop) &&
                    e.Data.GetData(DataFormats.FileDrop) is string[] files)
                {
                    bool changed = false;
                    foreach (var p in files)
                    {
                        if (File.Exists(p) || Directory.Exists(p))
                        {
                            Config.MoveItemToSubGroup(p, targetSubGroupId);
                            changed = true;
                        }
                    }
                    if (changed)
                    {
                        RefreshItems();
                        _manager.SaveConfig();
                    }
                }
            };

            return pill;
        }

        SubGroupTabsPanel.Children.Add(CreateTabPill(
            loc["TabAll"],
            null,
            null,
            $"{loc["TabAll"]} ({Config.TotalItemCount()})"));

        if (Config.Items.Count > 0)
        {
            SubGroupTabsPanel.Children.Add(CreateTabPill(
                loc["TabUngrouped"],
                UngroupedTabSentinel,
                null,
                $"{loc["TabUngrouped"]} ({Config.Items.Count})"));
        }

        foreach (var sg in Config.SubGroups)
        {
            SubGroupTabsPanel.Children.Add(CreateTabPill(
                sg.Name,
                sg.Id,
                sg,
                $"{sg.Name} ({sg.Items.Count})"));
        }

        var addTxt = new TextBlock
        {
            Text = "+",
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = EffectiveTextBrush,
            Effect = LabelShadowEffect,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        var addPill = new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 2, 8, 2),
            Margin = new Thickness(0, 0, 0, 3),
            BorderThickness = new Thickness(1),
            Background = GetIdleBg(),
            BorderBrush = GetIdleBorder(),
            Opacity = (global.HideControlsUntilHover && !rawHover) ? 0.42 : 0.92,
            Cursor = Cursors.Hand,
            ToolTip = loc["NewSubGroup"],
            Child = addTxt
        };
        addPill.MouseEnter += (_, _) =>
        {
            addPill.Background = GetHoverBg();
            addPill.Opacity = 0.95;
        };
        addPill.MouseLeave += (_, _) =>
        {
            addPill.Background = GetIdleBg();
            addPill.Opacity = (global.HideControlsUntilHover && !(_isHovered || _isContextMenuOpen)) ? 0.42 : 0.92;
        };
        addPill.MouseLeftButtonUp += (_, e) =>
        {
            CreateSubGroupPrompt();
            e.Handled = true;
        };
        SubGroupTabsPanel.Children.Add(addPill);
    }

    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject? root) where T : DependencyObject
    {
        if (root == null) yield break;
        if (root is not Visual && root is not System.Windows.Media.Media3D.Visual3D) yield break;

        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
                yield return match;

            foreach (var nested in FindVisualChildren<T>(child))
                yield return nested;
        }
    }

    private void UpdateCenteredTitlePosition()
    {
        var global = _manager.Config;
        var align = Config.TitleAlignmentOverride ?? global.TitleAlignment;
        if (align != BoxTitleAlignment.Center || HeaderInnerGrid.ActualWidth <= 0) return;

        TitleDisplayPanel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double titleW = TitleDisplayPanel.ActualWidth > 0
            ? TitleDisplayPanel.ActualWidth
            : TitleDisplayPanel.DesiredSize.Width;

        double targetCenterInGrid = HeaderInnerGrid.ActualWidth / 2.0;

        double minLeft = double.MaxValue;
        double maxRight = double.MinValue;
        int checkedCount = 0;
        foreach (var card in FindVisualChildren<Border>(ItemsScroller))
        {
            if (card.Name != "ItemCard" || !card.IsVisible || card.ActualWidth <= 0) continue;
            try
            {
                var topLeft = card.TransformToAncestor(HeaderInnerGrid).Transform(new Point(0, 0));
                minLeft = Math.Min(minLeft, topLeft.X);
                maxRight = Math.Max(maxRight, topLeft.X + card.ActualWidth);
                if (++checkedCount >= 24) break;
            }
            catch { }
        }

        if (minLeft < maxRight)
        {
            targetCenterInGrid = (minLeft + maxRight) / 2.0;
        }

        double leftMargin = Math.Clamp(targetCenterInGrid - titleW / 2.0, 0, Math.Max(0, HeaderInnerGrid.ActualWidth - titleW));
        TitleDisplayPanel.HorizontalAlignment = HorizontalAlignment.Left;
        TitleDisplayPanel.Margin = new Thickness(leftMargin, 0, 0, 0);
    }

    private IEnumerable<string> ApplySorting(IEnumerable<string> paths)
    {
        return Config.SortMode switch
        {
            FenceSortMode.NameAsc => paths.OrderByDescending(Directory.Exists).ThenBy(Path.GetFileName, StringComparer.CurrentCultureIgnoreCase),
            FenceSortMode.NameDesc => paths.OrderByDescending(Directory.Exists).ThenByDescending(Path.GetFileName, StringComparer.CurrentCultureIgnoreCase),
            FenceSortMode.ModifiedDesc => paths.OrderByDescending(p =>
            {
                try { return Directory.Exists(p) ? Directory.GetLastWriteTimeUtc(p) : File.GetLastWriteTimeUtc(p); }
                catch { return DateTime.MinValue; }
            }),
            FenceSortMode.TypeAsc => paths.OrderByDescending(Directory.Exists).ThenBy(Path.GetExtension, StringComparer.OrdinalIgnoreCase).ThenBy(Path.GetFileName, StringComparer.CurrentCultureIgnoreCase),
            _ => Config.Type == FenceType.FolderPortal
                ? paths.OrderByDescending(Directory.Exists).ThenBy(Path.GetFileName, StringComparer.CurrentCultureIgnoreCase)
                : paths
        };
    }

    private void UpdateCountsAndEmptyHint()
    {
        TitleTextBlock.Text = GetEffectiveTitle();
        int totalCount = Config.Type == FenceType.FolderPortal ? Items.Count : Config.TotalItemCount();
        CountTextBlock.Text = $"({totalCount})";
        bool isEmpty = (HasSubGroups && Config.SubGroupViewMode == BoxSubGroupViewMode.Sections)
            ? Sections.Count == 0
            : Items.Count == 0;
        EmptyHintText.Text = (HasSubGroups && Config.SubGroupViewMode == BoxSubGroupViewMode.Tabs && Config.ActiveSubGroupId != null)
            ? LocalizationService.Instance["EmptySubGroupHint"]
            : LocalizationService.Instance["EmptyBoxHint"];
        EmptyHintText.Visibility = isEmpty ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdatePortalUpButton()
    {
        bool canGoUp = Config.Type == FenceType.FolderPortal &&
                       !string.IsNullOrEmpty(_currentPortalDirectory) &&
                       !string.IsNullOrEmpty(Config.FolderPath) &&
                       !_currentPortalDirectory.Equals(Config.FolderPath, StringComparison.OrdinalIgnoreCase);

        PortalUpBtn.Visibility = canGoUp ? Visibility.Visible : Visibility.Collapsed;
        PortalUpBtn.ToolTip = LocalizationService.Instance["ParentFolder"];
    }

    private void SetupPortalWatcher()
    {
        StopPortalWatcher();
        if (Config.Type != FenceType.FolderPortal) return;
        string? dir = _currentPortalDirectory ?? Config.FolderPath;
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;

        try
        {
            _portalWatcher = new FileSystemWatcher(dir)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite,
                EnableRaisingEvents = true
            };
            void QueueRefresh() => Dispatcher.BeginInvoke(RefreshItems);
            _portalWatcher.Created += (_, _) => QueueRefresh();
            _portalWatcher.Deleted += (_, _) => QueueRefresh();
            _portalWatcher.Renamed += (_, _) => QueueRefresh();
        }
        catch { }
    }

    private void StopPortalWatcher()
    {
        if (_portalWatcher != null)
        {
            _portalWatcher.EnableRaisingEvents = false;
            _portalWatcher.Dispose();
            _portalWatcher = null;
        }
    }

    #region Title Bar Drag, Rename, Collapse, Rollup, Lock

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is FrameworkElement fe && IsInsideInteractiveButton(fe))
            return;

        var now = DateTime.UtcNow;
        if ((now - _lastTitleClickTime).TotalMilliseconds <= Win32Native.GetDoubleClickTime())
        {
            _lastTitleClickTime = DateTime.MinValue;
            BeginInlineTitleRename();
            e.Handled = true;
            return;
        }
        _lastTitleClickTime = now;

        if (Config.IsLocked) return;

        _isDraggingWindow = true;
        _dragStartScreen = PointToScreen(e.GetPosition(this));
        _dragStartLeft = Left;
        _dragStartTop = Top;
        TitleBarBorder.CaptureMouse();
    }

    private void TitleBar_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDraggingWindow || e.LeftButton != MouseButtonState.Pressed) return;

        Point current = PointToScreen(e.GetPosition(this));
        var source = PresentationSource.FromVisual(this);
        double dpiX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

        double rawLeft = _dragStartLeft + (current.X - _dragStartScreen.X) * dpiX;
        double rawTop = _dragStartTop + (current.Y - _dragStartScreen.Y) * dpiY;

        var cfg = _manager.Config;
        var snap = SnapService.SnapMoveWithGuides(
            rawLeft, rawTop, Width, Height,
            _manager.GetAllWorkAreas(),
            _manager.GetSiblingBoxRects(Config.Id),
            cfg.SnapToEdges);

        Left = snap.Left;
        Top = snap.Top;
        if (cfg.SnapToEdges)
            _manager.ShowAlignmentGuides(snap);
    }

    private void TitleBar_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDraggingWindow) return;
        _isDraggingWindow = false;
        TitleBarBorder.ReleaseMouseCapture();
        _manager.HideAlignmentGuides();

        Config.Left = Left;
        Config.Top = Top;
        _manager.SaveConfig();
        _manager.DesktopHost.SendToDesktopBottom(this);
        UpdateBackdropRegion();
    }

    private void TitleBar_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        OpenBoxContextMenu();
        e.Handled = true;
    }

    private void BodyGrid_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        OpenBoxContextMenu();
        e.Handled = true;
    }

    private void BeginInlineTitleRename()
    {
        TitleDisplayPanel.Visibility = Visibility.Collapsed;
        TitleEditBox.Text = Config.Title;
        TitleEditBox.Visibility = Visibility.Visible;
        TitleEditBox.Focus();
        TitleEditBox.SelectAll();
    }

    private void CommitInlineTitleRename()
    {
        if (TitleEditBox.Visibility != Visibility.Visible) return;
        string newTitle = TitleEditBox.Text.Trim();
        TitleEditBox.Visibility = Visibility.Collapsed;
        TitleDisplayPanel.Visibility = Visibility.Visible;

        if (!string.IsNullOrEmpty(newTitle) && newTitle != Config.Title)
        {
            Config.Title = newTitle;
            TitleTextBlock.Text = GetEffectiveTitle();
            _manager.SaveConfig();
        }
    }

    private void TitleEditBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitInlineTitleRename();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            TitleEditBox.Visibility = Visibility.Collapsed;
            TitleDisplayPanel.Visibility = Visibility.Visible;
            e.Handled = true;
        }
    }

    private void TitleEditBox_LostFocus(object sender, RoutedEventArgs e) => CommitInlineTitleRename();

    private void ToggleCollapse_Click(object sender, RoutedEventArgs e)
    {
        SetCollapsed(!Config.IsCollapsed, persistExpandedHeight: true);
        _manager.SaveConfig();
    }

    private void SetCollapsed(bool collapse, bool persistExpandedHeight)
    {
        if (collapse && !Config.IsCollapsed && Height >= MinBoxHeight)
        {
            Config.ExpandedHeight = Height;
            if (persistExpandedHeight) Config.Height = Height;
        }

        Config.IsCollapsed = collapse;
        double targetHeight = collapse ? TitleBarHeight : Math.Max(MinBoxHeight, Config.ExpandedHeight);
        UpdateCollapseVisuals(animate: _manager.Config.EnableSmoothAnimations && IsLoaded);

        if (_manager.Config.EnableSmoothAnimations && IsLoaded)
        {
            if (!collapse) BodyGrid.Visibility = Visibility.Visible;
            var anim = new DoubleAnimation(ActualHeight, targetHeight, TimeSpan.FromMilliseconds(200))
            {
                FillBehavior = FillBehavior.Stop,
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            anim.Completed += (_, _) =>
            {
                BeginAnimation(HeightProperty, null);
                Height = targetHeight;
                if (collapse) BodyGrid.Visibility = Visibility.Collapsed;
                UpdateBackdropRegion();
            };
            BeginAnimation(HeightProperty, anim);
        }
        else
        {
            BeginAnimation(HeightProperty, null);
            Height = targetHeight;
            BodyGrid.Visibility = collapse ? Visibility.Collapsed : Visibility.Visible;
            UpdateBackdropRegion();
        }
    }

    private void UpdateCollapseVisuals(bool animate)
    {
        if (!animate)
            BodyGrid.Visibility = Config.IsCollapsed ? Visibility.Collapsed : Visibility.Visible;

        double targetAngle = Config.IsCollapsed ? -90 : 0;
        if (animate)
        {
            CollapseRotate.BeginAnimation(RotateTransform.AngleProperty,
                new DoubleAnimation(targetAngle, TimeSpan.FromMilliseconds(180)));
        }
        else
        {
            CollapseRotate.BeginAnimation(RotateTransform.AngleProperty, null);
            CollapseRotate.Angle = targetAngle;
        }

        HeaderSeparator.Visibility = (_manager.Config.ShowHeaderSeparator && !Config.IsCollapsed)
            ? Visibility.Visible
            : Visibility.Collapsed;

        bool canResize = !Config.IsCollapsed && !Config.IsLocked;
        ResizeBottom.IsEnabled = canResize;
        ResizeTop.IsEnabled = canResize;
        ResizeTL.IsEnabled = canResize;
        ResizeTR.IsEnabled = canResize;
        ResizeBL.IsEnabled = canResize;
        ResizeBR.IsEnabled = canResize;
    }

    private void ToggleRollup_Click(object sender, RoutedEventArgs e)
    {
        Config.AutoRollup = !Config.AutoRollup;
        UpdateRollupVisuals();
        _manager.SaveConfig();
    }

    private void UpdateRollupVisuals()
    {
        RollupIconPath.Opacity = Config.AutoRollup ? 1.0 : 0.45;
        RollupBtn.ToolTip = LocalizationService.Instance["AutoRollup"];
    }

    private void ToggleLock_Click(object sender, RoutedEventArgs e)
    {
        Config.IsLocked = !Config.IsLocked;
        UpdateLockVisuals();
        UpdateCollapseVisuals(animate: false);
        _manager.SaveConfig();
    }

    private void UpdateLockVisuals()
    {
        LockIndicatorBtn.Visibility = Config.IsLocked ? Visibility.Visible : Visibility.Collapsed;
        bool canResizeH = !Config.IsLocked;
        ResizeLeft.IsEnabled = canResizeH;
        ResizeRight.IsEnabled = canResizeH;
    }

    private void Window_MouseEnter(object sender, MouseEventArgs e)
    {
        _isHovered = true;
        _rollupCollapseTimer.Stop();
        if (Config.AutoRollup && Config.IsCollapsed)
        {
            SetCollapsed(false, persistExpandedHeight: false);
        }
        ApplyAppearance();
    }

    private void Window_MouseLeave(object sender, MouseEventArgs e)
    {
        _isHovered = false;
        if (Config.AutoRollup && !Config.IsCollapsed && !_isContextMenuOpen)
        {
            _rollupCollapseTimer.Start();
        }
        ApplyAppearance();
    }

    private void PortalUp_Click(object sender, RoutedEventArgs e)
    {
        if (Config.Type != FenceType.FolderPortal || string.IsNullOrEmpty(_currentPortalDirectory) || string.IsNullOrEmpty(Config.FolderPath))
            return;

        var parent = Directory.GetParent(_currentPortalDirectory)?.FullName;
        if (!string.IsNullOrEmpty(parent) && parent.Length >= Config.FolderPath.Length)
        {
            _currentPortalDirectory = parent;
        }
        else
        {
            _currentPortalDirectory = Config.FolderPath;
        }
        SetupPortalWatcher();
        RefreshItems();
    }

    #endregion

    #region Box Context Menu

    private void MenuBtn_Click(object sender, RoutedEventArgs e) => OpenBoxContextMenu();

    private void OpenBoxContextMenu()
    {
        SelectItem(null);
        var loc = LocalizationService.Instance;
        var menu = new ContextMenu();

        var renameItem = new MenuItem { Header = loc["RenameBox"] };
        renameItem.Click += (_, _) => BeginInlineTitleRename();
        menu.Items.Add(renameItem);

        if (Config.Type == FenceType.Normal)
        {
            var newSubMi = new MenuItem { Header = loc["NewSubGroup"] };
            newSubMi.Click += (_, _) => CreateSubGroupPrompt();
            menu.Items.Add(newSubMi);

            if (HasSubGroups)
            {
                var viewModeMenu = new MenuItem { Header = loc["SubGroupViewModeLabel"] };
                void AddViewModeOption(string labelKey, BoxSubGroupViewMode mode)
                {
                    var mi = new MenuItem
                    {
                        Header = loc[labelKey],
                        IsCheckable = true,
                        IsChecked = Config.SubGroupViewMode == mode
                    };
                    mi.Click += (_, _) =>
                    {
                        Config.SubGroupViewMode = mode;
                        RefreshItems();
                        ApplyAppearance();
                        _manager.SaveConfig();
                    };
                    viewModeMenu.Items.Add(mi);
                }
                AddViewModeOption("SubGroupModeTabs", BoxSubGroupViewMode.Tabs);
                AddViewModeOption("SubGroupModeSections", BoxSubGroupViewMode.Sections);
                menu.Items.Add(viewModeMenu);
            }
        }

        var sortMenu = new MenuItem { Header = loc["SortBy"] };
        void AddSortOption(string labelKey, FenceSortMode mode)
        {
            var mi = new MenuItem
            {
                Header = loc[labelKey],
                IsCheckable = true,
                IsChecked = Config.SortMode == mode
            };
            mi.Click += (_, _) =>
            {
                Config.SortMode = mode;
                RefreshItems();
                _manager.SaveConfig();
            };
            sortMenu.Items.Add(mi);
        }
        if (Config.Type == FenceType.Normal) AddSortOption("SortCustom", FenceSortMode.Custom);
        AddSortOption("SortNameAsc", FenceSortMode.NameAsc);
        AddSortOption("SortNameDesc", FenceSortMode.NameDesc);
        AddSortOption("SortModifiedDesc", FenceSortMode.ModifiedDesc);
        AddSortOption("SortTypeAsc", FenceSortMode.TypeAsc);
        menu.Items.Add(sortMenu);

        var sizeMenu = new MenuItem { Header = loc["IconSize"] };
        void AddSizeOption(string labelKey, int size)
        {
            var mi = new MenuItem
            {
                Header = loc[labelKey],
                IsCheckable = true,
                IsChecked = EffectiveIconSize == size
            };
            mi.Click += (_, _) =>
            {
                Config.IconSize = size;
                ApplyAppearance();
                _manager.SaveConfig();
            };
            sizeMenu.Items.Add(mi);
        }
        AddSizeOption("IconSmall", 32);
        AddSizeOption("IconMedium", 48);
        AddSizeOption("IconLarge", 64);
        menu.Items.Add(sizeMenu);

        var rollupMi = new MenuItem { Header = loc["AutoRollup"], IsCheckable = true, IsChecked = Config.AutoRollup };
        rollupMi.Click += (_, _) =>
        {
            Config.AutoRollup = !Config.AutoRollup;
            UpdateRollupVisuals();
            _manager.SaveConfig();
        };
        menu.Items.Add(rollupMi);

        var lockMi = new MenuItem { Header = loc["LockBox"], IsCheckable = true, IsChecked = Config.IsLocked };
        lockMi.Click += (_, _) =>
        {
            Config.IsLocked = !Config.IsLocked;
            UpdateLockVisuals();
            UpdateCollapseVisuals(animate: false);
            _manager.SaveConfig();
        };
        menu.Items.Add(lockMi);

        var appearanceMi = new MenuItem { Header = loc["BoxAppearance"] };
        appearanceMi.Click += (_, _) =>
        {
            var dlg = new BoxAppearanceDialog(Config, _manager.Config);
            if (dlg.ShowDialog() == true)
            {
                if (dlg.ResetToGlobal)
                {
                    Config.BackgroundColor = null;
                    Config.TitleBarColor = null;
                    Config.TitleBarOpacity = null;
                    Config.TextColor = null;
                    Config.BackgroundOpacity = null;
                    Config.BorderThickness = null;
                    Config.BorderColor = null;
                    Config.BorderOpacity = null;
                    Config.TitleAlignmentOverride = null;
                    Config.TitleVisibilityOverride = null;
                    Config.TitleFontSize = null;
                    Config.ScrollBarWidth = null;
                    Config.SubGroupViewMode = BoxSubGroupViewMode.Tabs;
                    RefreshItems();
                    ApplyAppearance();
                    _manager.SaveConfig();
                }
                else if (dlg.ApplyToAllBoxes)
                {
                    _manager.ApplyBoxAppearanceToAll(
                        dlg.BackgroundColor,
                        dlg.TitleBarColor,
                        dlg.TitleBarOpacity,
                        dlg.TextColor,
                        dlg.BackgroundOpacity,
                        dlg.BoxBorderThickness,
                        dlg.BorderColor,
                        dlg.BorderOpacity,
                        dlg.TitleAlignmentOverride,
                        dlg.TitleVisibilityOverride,
                        dlg.TitleFontSize,
                        dlg.SubGroupViewMode,
                        dlg.ScrollBarWidth);
                }
                else
                {
                    Config.BackgroundColor = dlg.BackgroundColor;
                    Config.TitleBarColor = dlg.TitleBarColor;
                    Config.TitleBarOpacity = dlg.TitleBarOpacity;
                    Config.TextColor = dlg.TextColor;
                    Config.BackgroundOpacity = dlg.BackgroundOpacity;
                    Config.BorderThickness = dlg.BoxBorderThickness;
                    Config.BorderColor = dlg.BorderColor;
                    Config.BorderOpacity = dlg.BorderOpacity;
                    Config.TitleAlignmentOverride = dlg.TitleAlignmentOverride;
                    Config.TitleVisibilityOverride = dlg.TitleVisibilityOverride;
                    Config.TitleFontSize = dlg.TitleFontSize;
                    Config.ScrollBarWidth = dlg.ScrollBarWidth;
                    if (dlg.SubGroupViewMode.HasValue && Config.SubGroupViewMode != dlg.SubGroupViewMode.Value)
                    {
                        Config.SubGroupViewMode = dlg.SubGroupViewMode.Value;
                        RefreshItems();
                    }
                    ApplyAppearance();
                    _manager.SaveConfig();
                }
            }
        };
        menu.Items.Add(appearanceMi);

        var applySizeMi = new MenuItem { Header = loc["ApplySizeToAll"] };
        applySizeMi.Click += (_, _) =>
        {
            double targetW = Width;
            double targetH = Config.IsCollapsed ? Config.ExpandedHeight : Height;
            _manager.ApplySizeToAllBoxes(targetW, targetH);
        };
        menu.Items.Add(applySizeMi);

        if (Config.Type == FenceType.FolderPortal)
        {
            menu.Items.Add(new Separator());
            var openExp = new MenuItem { Header = loc["OpenFolderInExplorer"] };
            openExp.Click += (_, _) =>
            {
                string? dir = _currentPortalDirectory ?? Config.FolderPath;
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                    Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
            };
            menu.Items.Add(openExp);

            var changeFolder = new MenuItem { Header = loc["ChangePortalFolder"] };
            changeFolder.Click += (_, _) =>
            {
                var dlg = new OpenFolderDialog { Title = loc["SelectPortalFolder"] };
                if (dlg.ShowDialog() == true && Directory.Exists(dlg.FolderName))
                {
                    Config.FolderPath = dlg.FolderName;
                    Config.Title = Path.GetFileName(dlg.FolderName);
                    if (string.IsNullOrEmpty(Config.Title)) Config.Title = dlg.FolderName;
                    _currentPortalDirectory = dlg.FolderName;
                    SetupPortalWatcher();
                    RefreshItems();
                    _manager.SaveConfig();
                }
            };
            menu.Items.Add(changeFolder);

            var refreshMi = new MenuItem { Header = loc["RefreshPortal"] };
            refreshMi.Click += (_, _) => RefreshItems();
            menu.Items.Add(refreshMi);
        }

        menu.Items.Add(new Separator());

        var newBox = new MenuItem { Header = loc["NewBox"] };
        newBox.Click += (_, _) => _manager.CreateNewNormalBoxPrompt();
        menu.Items.Add(newBox);

        var newPortal = new MenuItem { Header = loc["NewFolderPortal"] };
        newPortal.Click += (_, _) => _manager.CreateNewFolderPortalPrompt();
        menu.Items.Add(newPortal);

        var settingsMi = new MenuItem { Header = loc["Settings"] };
        settingsMi.Click += (_, _) => _manager.ShowSettings();
        menu.Items.Add(settingsMi);

        var deleteBox = new MenuItem { Header = loc["DeleteBox"] };
        deleteBox.Click += (_, _) =>
        {
            if (ConfirmDialog.Ask(loc["AppName"], string.Format(loc["DeleteBoxConfirm"], Config.Title)))
                _manager.DeleteFence(Config.Id);
        };
        menu.Items.Add(deleteBox);

        menu.Closed += (_, _) =>
        {
            _isContextMenuOpen = false;
            ApplyAppearance();
            if (!IsActive)
            {
                SelectItem(null);
            }
        };
        _isContextMenuOpen = true;
        ApplyAppearance();
        menu.IsOpen = true;
    }

    #endregion

    #region Item Interactions & Context Menu

    private void ItemCard_MouseEnter(object sender, MouseEventArgs e)
    {
        if (sender is Border b && b.DataContext is DesktopItemViewModel vm)
        {
            if (!_manager.Config.EnableHoverEffect) return;

            if (!vm.IsSelected)
                b.Background = new SolidColorBrush(Color.FromArgb(46, 255, 255, 255));

            if (_manager.Config.EnableSmoothAnimations)
            {
                if (b.RenderTransform is not TranslateTransform tt || tt.IsFrozen)
                {
                    tt = new TranslateTransform();
                    b.RenderTransform = tt;
                }
                tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-2, TimeSpan.FromMilliseconds(120)));
            }
        }
    }

    private void ItemCard_MouseLeave(object sender, MouseEventArgs e)
    {
        if (sender is Border b && b.DataContext is DesktopItemViewModel vm)
        {
            b.Background = vm.IsSelected
                ? new SolidColorBrush(Color.FromArgb(80, 38, 96, 200))
                : Brushes.Transparent;

            if (b.RenderTransform is TranslateTransform tt && !tt.IsFrozen)
            {
                tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(140)));
            }
        }
    }

    private void FenceWindow_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!IsInsideItemCard(e.OriginalSource as DependencyObject))
        {
            SelectItem(null);
        }
    }

    private static bool IsInsideItemCard(DependencyObject? source)
    {
        DependencyObject? current = source;
        while (current != null)
        {
            if (current is Border border &&
                border.Name == "ItemCard" &&
                border.DataContext is DesktopItemViewModel)
            {
                return true;
            }

            current = current is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }
        return false;
    }

    private void ItemCard_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Border b || b.DataContext is not DesktopItemViewModel vm) return;

        SelectItem(vm);
        _itemDragStartPoint = e.GetPosition(this);
        _potentialDragItem = vm;

        var now = DateTime.UtcNow;
        if (_lastClickedPath == vm.FullPath &&
            (now - _lastItemClickTime).TotalMilliseconds <= Win32Native.GetDoubleClickTime())
        {
            _lastItemClickTime = DateTime.MinValue;
            _lastClickedPath = null;
            _potentialDragItem = null;
            LaunchItem(vm);
            e.Handled = true;
        }
        else
        {
            _lastItemClickTime = now;
            _lastClickedPath = vm.FullPath;
        }
    }

    private void ItemCard_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _potentialDragItem == null) return;

        Point pos = e.GetPosition(this);
        if (Math.Abs(pos.X - _itemDragStartPoint.X) > SystemParameters.MinimumHorizontalDragDistance ||
            Math.Abs(pos.Y - _itemDragStartPoint.Y) > SystemParameters.MinimumVerticalDragDistance)
        {
            var item = _potentialDragItem;
            _potentialDragItem = null;

            try
            {
                DragContext.ActivePayload = new FenceDragPayload
                {
                    SourceFenceId = Config.Id,
                    SourceFenceType = Config.Type,
                    SourceSubGroupId = item.SubGroupId,
                    FilePath = item.FullPath
                };

                var dataObj = new DataObject();
                dataObj.SetData(DataFormats.FileDrop, new[] { item.FullPath });
                DragDrop.DoDragDrop(this, dataObj, DragDropEffects.Copy | DragDropEffects.Move);
            }
            finally
            {
                DragContext.ActivePayload = null;
            }
        }
    }

    public void ClearSelection() => SelectItem(null);

    private void SelectItem(DesktopItemViewModel? target)
    {
        if (_selectedItem == null && target == null) return;

        if (_selectedItem != null) _selectedItem.IsSelected = false;
        _selectedItem = target;
        if (_selectedItem != null)
        {
            _selectedItem.IsSelected = true;
            _manager.ClearSelectionExcept(Config.Id);
        }

        UpdateAllItemCardSelectionVisuals(ItemsScroller);
    }

    private static void UpdateAllItemCardSelectionVisuals(DependencyObject root)
    {
        foreach (var border in FindVisualChildren<Border>(root))
        {
            if (border.Name == "ItemCard" && border.DataContext is DesktopItemViewModel vm)
            {
                border.Background = vm.IsSelected
                    ? new SolidColorBrush(Color.FromArgb(80, 38, 96, 200))
                    : Brushes.Transparent;
            }
        }
    }

    private void LaunchItem(DesktopItemViewModel vm)
    {
        SelectItem(null);
        try
        {
            if (Config.Type == FenceType.FolderPortal && vm.IsDirectory && Directory.Exists(vm.FullPath))
            {
                _currentPortalDirectory = vm.FullPath;
                SetupPortalWatcher();
                RefreshItems();
                return;
            }

            if (File.Exists(vm.FullPath) || Directory.Exists(vm.FullPath))
            {
                Process.Start(new ProcessStartInfo(vm.FullPath) { UseShellExecute = true });
            }
        }
        catch (Exception ex)
        {
            ConfirmDialog.Info(LocalizationService.Instance["AppName"], ex.Message);
        }
    }

    private void ItemCard_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Border b || b.DataContext is not DesktopItemViewModel vm) return;
        SelectItem(vm);
        OpenItemContextMenu(vm);
        e.Handled = true;
    }

    private void OpenItemContextMenu(DesktopItemViewModel vm)
    {
        var loc = LocalizationService.Instance;
        var menu = new ContextMenu();

        var openMi = new MenuItem { Header = loc["Open"], FontWeight = FontWeights.SemiBold };
        openMi.Click += (_, _) => LaunchItem(vm);
        menu.Items.Add(openMi);

        string ext = Path.GetExtension(vm.FullPath).ToLowerInvariant();
        if (!vm.IsDirectory && ext is ".exe" or ".lnk" or ".bat" or ".cmd" or ".msi")
        {
            var adminMi = new MenuItem { Header = loc["OpenAsAdmin"] };
            adminMi.Click += (_, _) => ShellIconService.OpenAsAdministrator(vm.FullPath);
            menu.Items.Add(adminMi);
        }

        var locMi = new MenuItem { Header = loc["OpenFileLocation"] };
        locMi.Click += (_, _) =>
        {
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{vm.FullPath}\"") { UseShellExecute = true });
            }
            catch { }
        };
        menu.Items.Add(locMi);

        menu.Items.Add(new Separator());

        var renameMi = new MenuItem { Header = loc["RenameItem"] };
        renameMi.Click += (_, _) => RenameFileItem(vm);
        menu.Items.Add(renameMi);

        var copyPathMi = new MenuItem { Header = loc["CopyPath"] };
        copyPathMi.Click += (_, _) => Clipboard.SetText(vm.FullPath);
        menu.Items.Add(copyPathMi);

        if (Config.Type == FenceType.Normal)
        {
            var moveSubMenu = new MenuItem { Header = loc["MoveToSubGroup"] };
            foreach (var sg in Config.SubGroups)
            {
                var targetSg = sg;
                var mi = new MenuItem
                {
                    Header = targetSg.Name,
                    IsCheckable = true,
                    IsChecked = vm.SubGroupId == targetSg.Id
                };
                mi.Click += (_, _) =>
                {
                    Config.MoveItemToSubGroup(vm.FullPath, targetSg.Id);
                    RefreshItems();
                    _manager.SaveConfig();
                };
                moveSubMenu.Items.Add(mi);
            }
            if (vm.SubGroupId != null)
            {
                var ungroupedMi = new MenuItem { Header = loc["MoveToUngrouped"] };
                ungroupedMi.Click += (_, _) =>
                {
                    Config.MoveItemToSubGroup(vm.FullPath, null);
                    RefreshItems();
                    _manager.SaveConfig();
                };
                moveSubMenu.Items.Add(ungroupedMi);
            }
            if (moveSubMenu.Items.Count > 0)
                moveSubMenu.Items.Add(new Separator());
            var newAndMoveMi = new MenuItem { Header = loc["NewSubGroupAndMove"] };
            newAndMoveMi.Click += (_, _) => CreateSubGroupPrompt(vm.FullPath);
            moveSubMenu.Items.Add(newAndMoveMi);
            menu.Items.Add(moveSubMenu);

            var removeMi = new MenuItem { Header = loc["RemoveFromBox"] };
            removeMi.Click += (_, _) =>
            {
                Config.RemoveItemFromAll(vm.FullPath);
                RefreshItems();
                _manager.SaveConfig();
            };
            menu.Items.Add(removeMi);
        }

        var deleteMi = new MenuItem { Header = loc["DeleteToRecycleBin"] };
        deleteMi.Click += (_, _) => DeleteFileToRecycleBin(vm);
        menu.Items.Add(deleteMi);

        menu.Items.Add(new Separator());

        var propMi = new MenuItem { Header = loc["Properties"] };
        propMi.Click += (_, _) => ShellIconService.ShowPropertiesDialog(vm.FullPath);
        menu.Items.Add(propMi);

        menu.Closed += (_, _) =>
        {
            _isContextMenuOpen = false;
            ApplyAppearance();
            if (!IsActive)
            {
                SelectItem(null);
            }
        };
        _isContextMenuOpen = true;
        ApplyAppearance();
        menu.IsOpen = true;
    }

    private void RenameFileItem(DesktopItemViewModel vm)
    {
        var loc = LocalizationService.Instance;
        string currentName = Path.GetFileName(vm.FullPath);
        var dlg = new InputDialog(loc["RenameItem"], loc["RenameItemPrompt"], currentName);
        if (dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(dlg.ResultText) && dlg.ResultText != currentName)
        {
            string? dir = Path.GetDirectoryName(vm.FullPath);
            if (string.IsNullOrEmpty(dir)) return;
            string newPath = Path.Combine(dir, dlg.ResultText);

            try
            {
                if (vm.IsDirectory)
                    Directory.Move(vm.FullPath, newPath);
                else
                    File.Move(vm.FullPath, newPath);

                _iconService.Invalidate(vm.FullPath);
                if (Config.Type == FenceType.Normal)
                {
                    Config.RenameItemInAll(vm.FullPath, newPath);
                    _manager.SaveConfig();
                }
                RefreshItems();
            }
            catch (Exception ex)
            {
                ConfirmDialog.Info(loc["AppName"], ex.Message);
            }
        }
    }

    private void DeleteFileToRecycleBin(DesktopItemViewModel vm)
    {
        var loc = LocalizationService.Instance;
        if (!ConfirmDialog.Ask(loc["AppName"], string.Format(loc["DeleteFileConfirm"], Path.GetFileName(vm.FullPath))))
            return;

        try
        {
            if (vm.IsDirectory)
                FileSystem.DeleteDirectory(vm.FullPath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
            else
                FileSystem.DeleteFile(vm.FullPath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);

            _iconService.Invalidate(vm.FullPath);
            if (Config.Type == FenceType.Normal)
            {
                Config.RemoveItemFromAll(vm.FullPath);
                _manager.SaveConfig();
            }
            RefreshItems();
        }
        catch (Exception ex)
        {
            ConfirmDialog.Info(loc["AppName"], ex.Message);
        }
    }

    #endregion

    #region Drag and Drop Handling

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) || DragContext.ActivePayload != null)
        {
            e.Effects = e.KeyStates.HasFlag(DragDropKeyStates.ControlKey)
                ? DragDropEffects.Copy
                : DragDropEffects.Move;
            e.Handled = true;
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        var internalDrag = DragContext.ActivePayload;
        string[]? droppedFiles = e.Data.GetDataPresent(DataFormats.FileDrop)
            ? e.Data.GetData(DataFormats.FileDrop) as string[]
            : null;

        if (Config.Type == FenceType.Normal)
        {
            string? activeTargetSubGroupId =
                (HasSubGroups &&
                 Config.SubGroupViewMode == BoxSubGroupViewMode.Tabs &&
                 !string.IsNullOrEmpty(Config.ActiveSubGroupId) &&
                 Config.ActiveSubGroupId != UngroupedTabSentinel)
                    ? Config.ActiveSubGroupId
                    : null;

            if (internalDrag != null)
            {
                if (internalDrag.SourceFenceId == Config.Id)
                {
                    if (!HasSubGroups)
                    {
                        Config.SortMode = FenceSortMode.Custom;
                        int oldIdx = Config.Items.FindIndex(p => p.Equals(internalDrag.FilePath, StringComparison.OrdinalIgnoreCase));
                        if (oldIdx >= 0)
                        {
                            Config.Items.RemoveAt(oldIdx);
                            int insertIdx = ComputeDropInsertIndex(e.GetPosition(ItemsList));
                            Config.Items.Insert(Math.Clamp(insertIdx, 0, Config.Items.Count), internalDrag.FilePath);
                            RefreshItems();
                            _manager.SaveConfig();
                        }
                    }
                    else if (Config.SubGroupViewMode == BoxSubGroupViewMode.Tabs)
                    {
                        // On "All" tab keep the item in its existing sub-group; on a specific/ungrouped tab reorder within it.
                        if (Config.ActiveSubGroupId != null)
                        {
                            Config.SortMode = FenceSortMode.Custom;
                            int insertIdx = ComputeDropInsertIndex(e.GetPosition(ItemsList));
                            Config.MoveItemToSubGroup(internalDrag.FilePath, activeTargetSubGroupId, insertIdx);
                            RefreshItems();
                            _manager.SaveConfig();
                        }
                    }
                    else
                    {
                        // Dropped on empty space below sections -> move to ungrouped if currently inside a sub-group.
                        if (internalDrag.SourceSubGroupId != null)
                        {
                            Config.MoveItemToSubGroup(internalDrag.FilePath, null);
                            RefreshItems();
                            _manager.SaveConfig();
                        }
                    }
                    return;
                }
                else
                {
                    _manager.MoveItemBetweenFences(internalDrag.SourceFenceId, Config.Id, internalDrag.FilePath, activeTargetSubGroupId);
                    return;
                }
            }

            if (droppedFiles != null)
            {
                bool changed = false;
                foreach (var path in droppedFiles)
                {
                    if ((File.Exists(path) || Directory.Exists(path)) && !Config.ContainsItem(path))
                    {
                        Config.MoveItemToSubGroup(path, activeTargetSubGroupId);
                        changed = true;
                    }
                }
                if (changed)
                {
                    RefreshItems();
                    _manager.SaveConfig();
                }
            }
        }
        else if (Config.Type == FenceType.FolderPortal)
        {
            string? targetDir = _currentPortalDirectory ?? Config.FolderPath;
            if (string.IsNullOrEmpty(targetDir) || !Directory.Exists(targetDir) || droppedFiles == null) return;

            bool copy = e.KeyStates.HasFlag(DragDropKeyStates.ControlKey);
            foreach (var src in droppedFiles)
            {
                try
                {
                    string name = Path.GetFileName(src);
                    string dest = Path.Combine(targetDir, name);
                    if (src.Equals(dest, StringComparison.OrdinalIgnoreCase)) continue;

                    if (Directory.Exists(src))
                    {
                        if (copy) FileSystem.CopyDirectory(src, dest, UIOption.AllDialogs);
                        else FileSystem.MoveDirectory(src, dest, UIOption.AllDialogs);
                    }
                    else if (File.Exists(src))
                    {
                        if (copy) FileSystem.CopyFile(src, dest, UIOption.AllDialogs);
                        else FileSystem.MoveFile(src, dest, UIOption.AllDialogs);
                    }
                }
                catch (Exception ex)
                {
                    ConfirmDialog.Info(LocalizationService.Instance["AppName"], ex.Message);
                }
            }
            RefreshItems();
        }
    }

    private int ComputeDropInsertIndex(Point posInItems, int itemCount = -1)
    {
        int count = itemCount >= 0 ? itemCount : Items.Count;
        if (count == 0) return 0;
        int cols = Math.Max(1, (int)Math.Floor((ItemsScroller.ActualWidth - 16) / (TileWidth + 4)));
        int col = Math.Max(0, Math.Min(cols - 1, (int)(posInItems.X / (TileWidth + 4))));
        int row = Math.Max(0, (int)(posInItems.Y / (EffectiveIconSize + 48)));
        return Math.Min(count, row * cols + col);
    }

    #endregion

    #region Sub-Group Management & Section Handlers

    private void CreateSubGroupPrompt(string? itemToMovePath = null)
    {
        if (Config.Type != FenceType.Normal) return;
        var loc = LocalizationService.Instance;
        var dlg = new InputDialog(loc["NewSubGroup"].TrimEnd('.'), loc["NewSubGroupPrompt"], string.Empty);
        if (dlg.ShowDialog() != true) return;

        string name = dlg.ResultText.Trim();
        if (string.IsNullOrEmpty(name)) return;
        if (Config.SubGroups.Any(g => g.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            ConfirmDialog.Info(loc["AppName"], loc["SubGroupDuplicateError"]);
            return;
        }

        bool wasEmpty = Config.SubGroups.Count == 0;
        var sg = new FenceSubGroup { Name = name };
        Config.SubGroups.Add(sg);
        if (wasEmpty)
        {
            // Keep "All" active so existing ungrouped items remain visible for drag/organize.
            Config.ActiveSubGroupId = null;
        }
        if (!string.IsNullOrEmpty(itemToMovePath))
        {
            Config.MoveItemToSubGroup(itemToMovePath, sg.Id);
        }

        RefreshItems();
        ApplyAppearance();
        _manager.SaveConfig();
    }

    private void RenameSubGroupPrompt(FenceSubGroup group)
    {
        var loc = LocalizationService.Instance;
        var dlg = new InputDialog(loc["RenameSubGroup"], loc["RenameSubGroupPrompt"], group.Name);
        if (dlg.ShowDialog() != true) return;

        string newName = dlg.ResultText.Trim();
        if (string.IsNullOrEmpty(newName) || newName == group.Name) return;
        if (Config.SubGroups.Any(g => g.Id != group.Id && g.Name.Equals(newName, StringComparison.OrdinalIgnoreCase)))
        {
            ConfirmDialog.Info(loc["AppName"], loc["SubGroupDuplicateError"]);
            return;
        }

        group.Name = newName;
        RefreshItems();
        _manager.SaveConfig();
    }

    private void MoveSubGroupOrder(FenceSubGroup group, int delta)
    {
        int idx = Config.SubGroups.IndexOf(group);
        int targetIdx = idx + delta;
        if (idx < 0 || targetIdx < 0 || targetIdx >= Config.SubGroups.Count) return;

        Config.SubGroups.RemoveAt(idx);
        Config.SubGroups.Insert(targetIdx, group);
        RefreshItems();
        _manager.SaveConfig();
    }

    private void DissolveSubGroupPrompt(FenceSubGroup group)
    {
        var loc = LocalizationService.Instance;
        if (!ConfirmDialog.Ask(loc["AppName"], string.Format(loc["DissolveSubGroupConfirm"], group.Name)))
            return;

        Config.DissolveSubGroup(group.Id);
        RefreshItems();
        ApplyAppearance();
        _manager.SaveConfig();
    }

    private void OpenSubGroupContextMenu(FenceSubGroup group)
    {
        SelectItem(null);
        var loc = LocalizationService.Instance;
        var menu = new ContextMenu();

        var renameMi = new MenuItem { Header = loc["RenameSubGroup"] };
        renameMi.Click += (_, _) => RenameSubGroupPrompt(group);
        menu.Items.Add(renameMi);

        var newMi = new MenuItem { Header = loc["NewSubGroup"] };
        newMi.Click += (_, _) => CreateSubGroupPrompt();
        menu.Items.Add(newMi);

        menu.Items.Add(new Separator());

        int idx = Config.SubGroups.IndexOf(group);
        var prevMi = new MenuItem { Header = loc["MoveSubGroupPrev"], IsEnabled = idx > 0 };
        prevMi.Click += (_, _) => MoveSubGroupOrder(group, -1);
        menu.Items.Add(prevMi);

        var nextMi = new MenuItem { Header = loc["MoveSubGroupNext"], IsEnabled = idx >= 0 && idx < Config.SubGroups.Count - 1 };
        nextMi.Click += (_, _) => MoveSubGroupOrder(group, 1);
        menu.Items.Add(nextMi);

        if (Config.SubGroupViewMode == BoxSubGroupViewMode.Sections)
        {
            var collapseMi = new MenuItem { Header = loc["ToggleCollapseSubGroup"] };
            collapseMi.Click += (_, _) =>
            {
                group.IsCollapsed = !group.IsCollapsed;
                RefreshItems();
                _manager.SaveConfig();
            };
            menu.Items.Add(collapseMi);
        }

        menu.Items.Add(new Separator());

        var dissolveMi = new MenuItem { Header = loc["DissolveSubGroup"] };
        dissolveMi.Click += (_, _) => DissolveSubGroupPrompt(group);
        menu.Items.Add(dissolveMi);

        menu.Closed += (_, _) =>
        {
            _isContextMenuOpen = false;
            ApplyAppearance();
            if (!IsActive)
                SelectItem(null);
        };
        _isContextMenuOpen = true;
        ApplyAppearance();
        menu.IsOpen = true;
    }

    private void SectionHeader_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not FenceSectionViewModel sec) return;
        sec.IsCollapsed = !sec.IsCollapsed;
        if (sec.SubGroupId != null)
        {
            var sg = Config.SubGroups.FirstOrDefault(g => g.Id == sec.SubGroupId);
            if (sg != null) sg.IsCollapsed = sec.IsCollapsed;
            _manager.SaveConfig();
        }
        else
        {
            _isUngroupedSectionCollapsed = sec.IsCollapsed;
        }
        Dispatcher.BeginInvoke(UpdateCenteredTitlePosition, DispatcherPriority.Loaded);
        e.Handled = true;
    }

    private void SectionHeader_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not FenceSectionViewModel sec) return;
        if (sec.SubGroupId != null)
        {
            var sg = Config.SubGroups.FirstOrDefault(g => g.Id == sec.SubGroupId);
            if (sg != null)
            {
                OpenSubGroupContextMenu(sg);
                e.Handled = true;
            }
        }
    }

    private void SectionContainer_DragOver(object sender, DragEventArgs e)
    {
        if (sender is not Border container) return;
        if (e.Data.GetDataPresent(DataFormats.FileDrop) || DragContext.ActivePayload != null)
        {
            container.Background = new SolidColorBrush(Color.FromArgb(34, 38, 96, 200));
            container.BorderBrush = new SolidColorBrush(Color.FromArgb(180, 75, 131, 219));
            e.Effects = e.KeyStates.HasFlag(DragDropKeyStates.ControlKey)
                ? DragDropEffects.Copy
                : DragDropEffects.Move;
            e.Handled = true;
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
    }

    private void SectionContainer_DragLeave(object sender, DragEventArgs e)
    {
        if (sender is Border container)
        {
            container.Background = Brushes.Transparent;
            container.BorderBrush = Brushes.Transparent;
        }
    }

    private void SectionContainer_Drop(object sender, DragEventArgs e)
    {
        if (sender is not Border container || container.DataContext is not FenceSectionViewModel sec) return;
        container.Background = Brushes.Transparent;
        container.BorderBrush = Brushes.Transparent;

        string? targetSubGroupId = sec.SubGroupId;
        var internalDrag = DragContext.ActivePayload;
        string[]? droppedFiles = e.Data.GetDataPresent(DataFormats.FileDrop)
            ? e.Data.GetData(DataFormats.FileDrop) as string[]
            : null;

        if (internalDrag == null && droppedFiles == null) return;
        e.Handled = true;

        var itemsControl = FindVisualChildren<ItemsControl>(container)
            .FirstOrDefault(ic => ic.Name == "SectionItemsControl");
        int insertIdx = itemsControl != null
            ? ComputeDropInsertIndex(e.GetPosition(itemsControl), sec.Items.Count)
            : sec.Items.Count;

        if (internalDrag != null)
        {
            if (internalDrag.SourceFenceId == Config.Id)
            {
                if (internalDrag.SourceSubGroupId == targetSubGroupId)
                {
                    Config.SortMode = FenceSortMode.Custom;
                    Config.MoveItemToSubGroup(internalDrag.FilePath, targetSubGroupId, insertIdx);
                }
                else
                {
                    Config.MoveItemToSubGroup(
                        internalDrag.FilePath,
                        targetSubGroupId,
                        Config.SortMode == FenceSortMode.Custom ? insertIdx : null);
                }
                RefreshItems();
                _manager.SaveConfig();
            }
            else
            {
                _manager.MoveItemBetweenFences(
                    internalDrag.SourceFenceId,
                    Config.Id,
                    internalDrag.FilePath,
                    targetSubGroupId,
                    Config.SortMode == FenceSortMode.Custom ? insertIdx : null);
            }
            return;
        }

        if (droppedFiles != null)
        {
            bool changed = false;
            foreach (var path in droppedFiles)
            {
                if (File.Exists(path) || Directory.Exists(path))
                {
                    Config.MoveItemToSubGroup(path, targetSubGroupId);
                    changed = true;
                }
            }
            if (changed)
            {
                RefreshItems();
                _manager.SaveConfig();
            }
        }
    }

    #endregion

    public void ApplyUnifiedSize(double width, double height)
    {
        double w = Math.Max(MinBoxWidth, width);
        double h = Math.Max(MinBoxHeight, height);
        Width = w;
        Config.Width = w;
        Config.ExpandedHeight = h;
        if (!Config.IsCollapsed)
        {
            Height = h;
            Config.Height = h;
        }
        UpdateBackdropRegion();
    }

    #region 8-Direction Resizing with Smart Guides

    private void Resize_DragStarted(object sender, DragStartedEventArgs e)
    {
        Win32Native.GetCursorPos(out _resizeStartCursor);
        _resizeStartLeft = Left;
        _resizeStartTop = Top;
        _resizeStartWidth = Width;
        _resizeStartHeight = Height;
    }

    private void ApplyResize(bool rLeft, bool rRight, bool rTop, bool rBottom)
    {
        if (Config.IsLocked) return;
        if ((rTop || rBottom) && Config.IsCollapsed) return;

        Win32Native.GetCursorPos(out var cur);
        var source = PresentationSource.FromVisual(this);
        double dpiX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

        double dx = (cur.X - _resizeStartCursor.X) * dpiX;
        double dy = (cur.Y - _resizeStartCursor.Y) * dpiY;

        double rawL = _resizeStartLeft;
        double rawT = _resizeStartTop;
        double rawW = _resizeStartWidth;
        double rawH = _resizeStartHeight;

        if (rRight)
        {
            rawW = Math.Max(MinBoxWidth, _resizeStartWidth + dx);
        }
        else if (rLeft)
        {
            double rightEdge = _resizeStartLeft + _resizeStartWidth;
            rawW = Math.Max(MinBoxWidth, _resizeStartWidth - dx);
            rawL = rightEdge - rawW;
        }

        if (rBottom)
        {
            rawH = Math.Max(MinBoxHeight, _resizeStartHeight + dy);
        }
        else if (rTop)
        {
            double bottomEdge = _resizeStartTop + _resizeStartHeight;
            rawH = Math.Max(MinBoxHeight, _resizeStartHeight - dy);
            rawT = bottomEdge - rawH;
        }

        var snap = SnapService.SnapResizeWithGuides(
            rawL, rawT, rawW, rawH,
            rLeft, rRight, rTop, rBottom,
            MinBoxWidth, MinBoxHeight,
            _manager.GetSiblingBoxRects(Config.Id),
            _manager.Config.SnapToEdges);

        Left = snap.Left;
        Top = snap.Top;
        Width = snap.Width;
        if (!Config.IsCollapsed)
            Height = snap.Height;

        if (_manager.Config.SnapToEdges)
            _manager.ShowAlignmentGuides(snap);
    }

    private void ResizeLeft_DragDelta(object sender, DragDeltaEventArgs e) => ApplyResize(true, false, false, false);
    private void ResizeRight_DragDelta(object sender, DragDeltaEventArgs e) => ApplyResize(false, true, false, false);
    private void ResizeTop_DragDelta(object sender, DragDeltaEventArgs e) => ApplyResize(false, false, true, false);
    private void ResizeBottom_DragDelta(object sender, DragDeltaEventArgs e) => ApplyResize(false, false, false, true);
    private void ResizeTL_DragDelta(object sender, DragDeltaEventArgs e) => ApplyResize(true, false, true, false);
    private void ResizeTR_DragDelta(object sender, DragDeltaEventArgs e) => ApplyResize(false, true, true, false);
    private void ResizeBL_DragDelta(object sender, DragDeltaEventArgs e) => ApplyResize(true, false, false, true);
    private void ResizeBR_DragDelta(object sender, DragDeltaEventArgs e) => ApplyResize(false, true, false, true);

    private void Resize_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        _manager.HideAlignmentGuides();
        Config.Left = Left;
        Config.Top = Top;
        Config.Width = Width;
        if (!Config.IsCollapsed)
        {
            Config.Height = Height;
            Config.ExpandedHeight = Height;
        }
        _manager.SaveConfig();
        UpdateBackdropRegion();
    }

    #endregion

    private static bool IsInsideInteractiveButton(DependencyObject obj)
    {
        while (obj != null)
        {
            if (obj is Button || obj is TextBox) return true;
            obj = VisualTreeHelper.GetParent(obj);
        }
        return false;
    }

    private static Color ParseColor(string hex, Color fallback)
    {
        try
        {
            if (ColorConverter.ConvertFromString(hex) is Color c)
                return c;
        }
        catch { }
        return fallback;
    }
}
