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
    private bool _isContextMenuOpen;

    public FenceConfig Config { get; }
    public ObservableCollection<DesktopItemViewModel> Items { get; } = new();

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

        // Scrollbar only appears when hovering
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
        }

        TitleTextBlock.Text = GetEffectiveTitle();
        EmptyHintText.Text = LocalizationService.Instance["EmptyBoxHint"];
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

    public void RefreshItems()
    {
        Items.Clear();
        bool showExt = _manager.Config.ShowFileExtensions;
        int iconSize = EffectiveIconSize;

        IEnumerable<string> rawPaths;
        if (Config.Type == FenceType.FolderPortal)
        {
            string? dir = _currentPortalDirectory ?? Config.FolderPath;
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            {
                UpdateCountsAndEmptyHint();
                UpdatePortalUpButton();
                return;
            }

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
        }
        else
        {
            Config.Items.RemoveAll(p => !File.Exists(p) && !Directory.Exists(p));
            rawPaths = Config.Items;
        }

        var sorted = ApplySorting(rawPaths);

        foreach (var path in sorted)
        {
            bool isDir = Directory.Exists(path);
            string ext = Path.GetExtension(path);
            bool isShortcut = !isDir && (ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase) || ext.Equals(".url", StringComparison.OrdinalIgnoreCase));
            Items.Add(new DesktopItemViewModel
            {
                FullPath = path,
                IsDirectory = isDir,
                IsShortcut = isShortcut,
                DisplayName = ShellIconService.GetDisplayName(path, showExt),
                TooltipText = path,
                Icon = _iconService.GetIcon(path, iconSize)
            });
        }

        UpdateCountsAndEmptyHint();
        UpdatePortalUpButton();
        Dispatcher.BeginInvoke(UpdateCenteredTitlePosition, DispatcherPriority.Loaded);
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

        if (Items.Count > 0 && ItemsList.ActualWidth > 0)
        {
            double minLeft = double.MaxValue;
            double maxRight = double.MinValue;
            int checkedCount = Math.Min(Items.Count, 24);
            for (int i = 0; i < checkedCount; i++)
            {
                if (ItemsList.ItemContainerGenerator.ContainerFromIndex(i) is FrameworkElement container && container.ActualWidth > 0)
                {
                    try
                    {
                        var topLeft = container.TransformToAncestor(HeaderInnerGrid).Transform(new Point(0, 0));
                        minLeft = Math.Min(minLeft, topLeft.X);
                        maxRight = Math.Max(maxRight, topLeft.X + container.ActualWidth);
                    }
                    catch { }
                }
            }

            if (minLeft < maxRight)
            {
                targetCenterInGrid = (minLeft + maxRight) / 2.0;
            }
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
        CountTextBlock.Text = $"({Items.Count})";
        EmptyHintText.Visibility = Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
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
        var loc = LocalizationService.Instance;
        var menu = new ContextMenu();

        var renameItem = new MenuItem { Header = loc["RenameBox"] };
        renameItem.Click += (_, _) => BeginInlineTitleRename();
        menu.Items.Add(renameItem);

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
                        dlg.TitleFontSize);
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

    private void ItemsScroller_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource == ItemsScroller || e.OriginalSource == ItemsList)
        {
            SelectItem(null);
        }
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

    private void SelectItem(DesktopItemViewModel? target)
    {
        if (_selectedItem != null) _selectedItem.IsSelected = false;
        _selectedItem = target;
        if (_selectedItem != null) _selectedItem.IsSelected = true;

        for (int i = 0; i < ItemsList.Items.Count; i++)
        {
            if (ItemsList.ItemContainerGenerator.ContainerFromIndex(i) is ContentPresenter cp &&
                VisualTreeHelper.GetChildrenCount(cp) > 0 &&
                VisualTreeHelper.GetChild(cp, 0) is Border border &&
                border.DataContext is DesktopItemViewModel vm)
            {
                border.Background = vm.IsSelected
                    ? new SolidColorBrush(Color.FromArgb(80, 38, 96, 200))
                    : Brushes.Transparent;
            }
        }
    }

    private void LaunchItem(DesktopItemViewModel vm)
    {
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
            var removeMi = new MenuItem { Header = loc["RemoveFromBox"] };
            removeMi.Click += (_, _) =>
            {
                Config.Items.RemoveAll(p => p.Equals(vm.FullPath, StringComparison.OrdinalIgnoreCase));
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
                    int idx = Config.Items.FindIndex(p => p.Equals(vm.FullPath, StringComparison.OrdinalIgnoreCase));
                    if (idx >= 0) Config.Items[idx] = newPath;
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
                Config.Items.RemoveAll(p => p.Equals(vm.FullPath, StringComparison.OrdinalIgnoreCase));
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
            if (internalDrag != null)
            {
                if (internalDrag.SourceFenceId == Config.Id)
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
                    return;
                }
                else
                {
                    _manager.MoveItemBetweenFences(internalDrag.SourceFenceId, Config.Id, internalDrag.FilePath);
                    return;
                }
            }

            if (droppedFiles != null)
            {
                bool changed = false;
                foreach (var path in droppedFiles)
                {
                    if ((File.Exists(path) || Directory.Exists(path)) &&
                        !Config.Items.Contains(path, StringComparer.OrdinalIgnoreCase))
                    {
                        Config.Items.Add(path);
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

    private int ComputeDropInsertIndex(Point posInItems)
    {
        if (Items.Count == 0) return 0;
        int cols = Math.Max(1, (int)Math.Floor((ItemsScroller.ActualWidth - 16) / (TileWidth + 4)));
        int col = Math.Max(0, Math.Min(cols - 1, (int)(posInItems.X / (TileWidth + 4))));
        int row = Math.Max(0, (int)(posInItems.Y / (EffectiveIconSize + 48)));
        return Math.Min(Items.Count, row * cols + col);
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
