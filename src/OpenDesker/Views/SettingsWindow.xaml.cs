using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using OpenDesker.Models;
using OpenDesker.Services;

namespace OpenDesker.Views;

public partial class SettingsWindow : Window
{
    private static readonly DropShadowEffect PreviewShadow = CreatePreviewShadow();

    private readonly FenceManager _manager;
    private readonly ConfigService _configService;
    private readonly ObservableCollection<ClassifyRule> _rules;
    private readonly AppConfig _initialSnapshot;
    private bool _loading = true;
    private bool _previewMouseHover;

    private static DropShadowEffect CreatePreviewShadow()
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

    public SettingsWindow(FenceManager manager, ConfigService configService)
    {
        InitializeComponent();
        _manager = manager;
        _configService = configService;
        _initialSnapshot = ConfigService.Clone(manager.Config);

        _rules = new ObservableCollection<ClassifyRule>(
            manager.Config.Rules.Select(r => new ClassifyRule
            {
                Id = r.Id,
                Name = r.Name,
                TargetFenceTitle = r.TargetFenceTitle,
                Enabled = r.Enabled,
                Priority = r.Priority,
                MatchType = r.MatchType,
                Pattern = r.Pattern,
                TargetTitleBarColor = r.TargetTitleBarColor
            }));

        RulesItemsControl.ItemsSource = _rules;

        LoadPreviewWallpaper();
        ApplyLocalizedLabels();
        LoadValuesFromConfig();
        SelectNav("Appearance");
    }

    private void LoadPreviewWallpaper()
    {
        try
        {
            string? path = WallpaperService.GetCurrentWallpaperPath();
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.StreamSource = fs;
                bmp.DecodePixelWidth = 640;
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                bmp.Freeze();

                PreviewWallpaperImg.Source = bmp;
                PreviewBlurWallpaperImg.Source = bmp;
            }
        }
        catch { }
    }

    private void ApplyLocalizedLabels()
    {
        var loc = LocalizationService.Instance;
        Title = loc["SettingsTitle"];
        NavAppearanceTxt.Text = loc["TabAppearance"];
        NavBehaviorTxt.Text = loc["TabGeneral"];
        NavRulesTxt.Text = loc["TabRules"];
        NavBackupTxt.Text = loc["TabBackup"];
        NavAboutTxt.Text = loc["TabAbout"];

        LivePreviewTitleTxt.Text = loc["LivePreviewTitle"];
        PreviewIdleBtn.Content = loc["PreviewIdleMode"];
        PreviewHoverBtn.Content = loc["PreviewHoverMode"];

        ThemePresetLbl.Text = loc["ThemePresetLabel"];
        MatchWallpaperTxt.Text = loc["MatchWallpaper"];
        CardSeamlessTitle.Text = loc["PresetSeamlessGlass"];
        CardSeamlessDesc.Text = loc["PresetSeamlessGlassDesc"];
        CardZenTitle.Text = loc["PresetBorderlessZen"];
        CardZenDesc.Text = loc["PresetBorderlessZenDesc"];
        CardObsidianTitle.Text = loc["PresetObsidianAcrylic"];
        CardObsidianDesc.Text = loc["PresetObsidianAcrylicDesc"];
        CardMistTitle.Text = loc["PresetFrostedMist"];
        CardMistDesc.Text = loc["PresetFrostedMistDesc"];

        SectionColorsTxt.Text = loc["SectionColors"];
        SectionEdgesTxt.Text = loc["SectionEdges"];
        SectionTypographyTxt.Text = loc["SectionTypography"];
        SectionEffectsTxt.Text = loc["SectionEffects"];

        BgColorLbl.Text = loc["BgColorLabel"];
        TitleColorLbl.Text = loc["TitleColorLabel"];
        TitleBarOpacityLbl.Text = loc["TitleBarOpacityLabel"];
        TextColorLbl.Text = loc["TextColorLabel"];
        IdleOpacityLbl.Text = loc["IdleOpacityLabel"];
        HoverOpacityLbl.Text = loc["HoverOpacityLabel"];

        BorderColorLbl.Text = loc["BorderColorLabel"];
        BorderThicknessLbl.Text = loc["BorderThicknessLabel"];
        BorderOpacityLbl.Text = loc["BorderOpacityLabel"];
        CornerRadiusLbl.Text = loc["CornerRadiusLabel"];
        ItemSpacingLbl.Text = loc["ItemSpacingLabel"];
        ContentPaddingLbl.Text = loc["ContentPaddingLabel"];
        ScrollBarWidthLbl.Text = loc["ScrollBarWidthLabel"];

        TitleAlignLbl.Text = loc["TitleAlignLabel"];
        AlignLeftBtn.Content = loc["AlignLeft"];
        AlignCenterBtn.Content = loc["AlignCenter"];
        AlignRightBtn.Content = loc["AlignRight"];

        TitleVisibilityLbl.Text = loc["TitleVisibilityLabel"];
        TitleFontSizeLbl.Text = loc["TitleFontSizeLabel"];
        TitleAlwaysBtn.Content = loc["TitleAlways"];
        TitleHoverBtn.Content = loc["TitleOnHover"];
        TitleHiddenBtn.Content = loc["TitleHidden"];
        IconSizeLbl.Text = loc["DefaultIconSizeLabel"];

        EnableHoverEffectCheck.Content = loc["EnableHoverEffectLabel"];
        BorderlessZenCheck.Content = loc["BorderlessZenLabel"];
        HideControlsHoverCheck.Content = loc["HideControlsHoverLabel"];
        ShowItemLabelsCheck.Content = loc["ShowItemLabelsLabel"];
        EnableBlurCheck.Content = loc["EnableBlurLabel"];
        TextShadowCheck.Content = loc["TextShadowLabel"];
        HeaderSeparatorCheck.Content = loc["HeaderSeparatorLabel"];
        ShowItemCountCheck.Content = loc["ShowItemCountLabel"];
        SmoothAnimCheck.Content = loc["SmoothAnimLabel"];
        ShowExtCheck.Content = loc["ShowExtLabel"];

        LangLbl.Text = loc["LanguageLabel"];
        AutoStartCheck.Content = loc["AutoStartLabel"];
        HideNativeIconsCheck.Content = loc["HideNativeIconsLabel"];
        DoubleClickToggleCheck.Content = loc["DoubleClickToggleLabel"];
        AutoRouteCheck.Content = loc["AutoRouteLabel"];
        SnapGridCheck.Content = loc["SnapGridLabel"];
        ToggleHotkeyLbl.Text = loc["ToggleHotkeyLabel"];
        SearchHotkeyLbl.Text = loc["SearchHotkeyLabel"];
        ConfigPathLbl.Text = loc["ConfigPathLabel"];

        RulesHintLbl.Text = loc["RulesHint"];
        AddRuleBtn.Content = loc["AddRule"];
        RunAutoOrganizeBtn.Content = loc["RunAutoOrganizeNow"];

        BackupHintLbl.Text = loc["BackupHint"];
        ExportBtn.Content = loc["ExportSnapshot"];
        ImportBtn.Content = loc["ImportSnapshot"];
        ResetBtn.Content = loc["ResetDefaultLayout"];

        AboutDescLbl.Text = loc["AboutDesc"];
        RevertBtn.Content = loc["Revert"];
        DoneBtn.Content = loc["Done"];

        UpdatePageHeader();
    }

    private void LoadValuesFromConfig()
    {
        _loading = true;
        var cfg = _manager.Config;

        SelectComboByTag(LangCombo, cfg.Language);
        AutoStartCheck.IsChecked = AutoStartService.IsEnabled() || cfg.AutoStart;
        HideNativeIconsCheck.IsChecked = cfg.HideNativeDesktopIcons;
        DoubleClickToggleCheck.IsChecked = cfg.DoubleClickDesktopToToggle;
        AutoRouteCheck.IsChecked = cfg.AutoRouteNewDesktopFiles;
        SnapGridCheck.IsChecked = cfg.SnapToEdges;
        ToggleHotkeyBox.Text = cfg.ToggleHotkey;
        SearchHotkeyBox.Text = cfg.SearchHotkey;
        ConfigPathValue.Text = _configService.ConfigPath;

        BgColorPicker.ColorHex = cfg.DefaultBackgroundColor;
        TitleColorPicker.ColorHex = cfg.DefaultTitleBarColor;
        TextColorPicker.ColorHex = cfg.DefaultTextColor;
        BorderColorPicker.ColorHex = cfg.BorderColor;

        IdleOpacitySlider.Value = cfg.IdleBackgroundOpacity;
        HoverOpacitySlider.Value = cfg.HoverBackgroundOpacity;
        TitleBarOpacitySlider.Value = cfg.TitleBarOpacity;
        BorderThicknessSlider.Value = cfg.BorderThickness;
        BorderOpacitySlider.Value = cfg.BorderOpacity;
        CornerRadiusSlider.Value = cfg.CornerRadius;
        TitleFontSizeSlider.Value = Math.Clamp(cfg.TitleFontSize, 10, 20);
        ItemSpacingSlider.Value = cfg.ItemSpacing;
        ContentPaddingSlider.Value = cfg.ContentPadding;
        ScrollBarWidthSlider.Value = Math.Clamp(cfg.ScrollBarWidth, 4, 18);

        AlignLeftBtn.IsChecked = cfg.TitleAlignment == BoxTitleAlignment.Left;
        AlignCenterBtn.IsChecked = cfg.TitleAlignment == BoxTitleAlignment.Center;
        AlignRightBtn.IsChecked = cfg.TitleAlignment == BoxTitleAlignment.Right;

        TitleAlwaysBtn.IsChecked = cfg.TitleVisibility == BoxTitleVisibility.Always;
        TitleHoverBtn.IsChecked = cfg.TitleVisibility == BoxTitleVisibility.OnHover;
        TitleHiddenBtn.IsChecked = cfg.TitleVisibility == BoxTitleVisibility.Hidden;

        Icon32Btn.IsChecked = cfg.DefaultIconSize == 32;
        Icon48Btn.IsChecked = cfg.DefaultIconSize == 48;
        Icon64Btn.IsChecked = cfg.DefaultIconSize == 64;

        EnableHoverEffectCheck.IsChecked = cfg.EnableHoverEffect;
        BorderlessZenCheck.IsChecked = cfg.BorderlessWhenIdle;
        HideControlsHoverCheck.IsChecked = cfg.HideControlsUntilHover;
        ShowItemLabelsCheck.IsChecked = cfg.ShowItemLabels;
        EnableBlurCheck.IsChecked = cfg.EnableBlur;
        TextShadowCheck.IsChecked = cfg.UseTextShadow;
        HeaderSeparatorCheck.IsChecked = cfg.ShowHeaderSeparator;
        ShowItemCountCheck.IsChecked = cfg.ShowItemCount;
        SmoothAnimCheck.IsChecked = cfg.EnableSmoothAnimations;
        ShowExtCheck.IsChecked = cfg.ShowFileExtensions;

        UpdateSliderLabels();
        HighlightActivePresetCard(cfg.ThemePreset);
        RenderLivePreviewBox();
        _loading = false;
    }

    private void UpdateSliderLabels()
    {
        if (IdleOpacityTxt == null || HoverOpacityTxt == null || TitleBarOpacityTxt == null ||
            BorderThicknessTxt == null || BorderOpacityTxt == null || CornerRadiusTxt == null ||
            ItemSpacingTxt == null || ContentPaddingTxt == null || TitleFontSizeTxt == null ||
            ScrollBarWidthTxt == null)
        {
            return;
        }
        IdleOpacityTxt.Text = $"{Math.Round(IdleOpacitySlider.Value * 100)}%";
        HoverOpacityTxt.Text = $"{Math.Round(HoverOpacitySlider.Value * 100)}%";
        TitleBarOpacityTxt.Text = $"{Math.Round(TitleBarOpacitySlider.Value * 100)}%";
        BorderThicknessTxt.Text = $"{BorderThicknessSlider.Value:0.#} px";
        BorderOpacityTxt.Text = $"{Math.Round(BorderOpacitySlider.Value * 100)}%";
        CornerRadiusTxt.Text = $"{Math.Round(CornerRadiusSlider.Value)} px";
        TitleFontSizeTxt.Text = $"{Math.Round(TitleFontSizeSlider.Value)} px";
        ItemSpacingTxt.Text = $"{Math.Round(ItemSpacingSlider.Value)} px";
        ContentPaddingTxt.Text = $"{Math.Round(ContentPaddingSlider.Value)} px";
        ScrollBarWidthTxt.Text = $"{Math.Round(ScrollBarWidthSlider.Value)} px";
    }

    private void RenderLivePreviewBox()
    {
        if (PreviewBoxBorder == null) return;
        var cfg = _manager.Config;
        bool rawHover = _previewMouseHover || PreviewHoverBtn.IsChecked == true;
        bool isHover = cfg.EnableHoverEffect && rawHover;
        bool isZenIdle = cfg.BorderlessWhenIdle && !rawHover;

        Color bgColor = ParseColor(cfg.DefaultBackgroundColor, Color.FromRgb(20, 24, 34));
        Color titleColor = ParseColor(cfg.DefaultTitleBarColor, bgColor);
        Color textColor = ParseColor(cfg.DefaultTextColor, Color.FromRgb(248, 250, 252));
        Color borderColor = ParseColor(cfg.BorderColor, Colors.White);

        double radius = Math.Clamp(cfg.CornerRadius, 0, 24);
        double bodyOpacity = isZenIdle ? 0.0 : (isHover ? cfg.HoverBackgroundOpacity : cfg.IdleBackgroundOpacity);
        byte bodyAlpha = isZenIdle ? (byte)0 : (byte)Math.Clamp((int)(bodyOpacity * 255), 4, 245);

        PreviewBoxBorder.CornerRadius = new CornerRadius(radius);
        PreviewBlurClip.CornerRadius = new CornerRadius(radius);
        PreviewBlurClip.Visibility = (cfg.EnableBlur && !isZenIdle) ? Visibility.Visible : Visibility.Collapsed;

        PreviewBoxBorder.Background = new SolidColorBrush(Color.FromArgb(bodyAlpha, bgColor.R, bgColor.G, bgColor.B));

        double tbOpacity = isZenIdle ? 0.0 : Math.Clamp(cfg.TitleBarOpacity, 0, 0.95);
        byte tbAlpha = (byte)Math.Clamp((int)(tbOpacity * 255), 0, 245);
        PreviewTitleBar.Background = new SolidColorBrush(Color.FromArgb(tbAlpha, titleColor.R, titleColor.G, titleColor.B));

        double bt = isZenIdle ? 0.0 : Math.Clamp(cfg.BorderThickness, 0, 4);
        double bo = isZenIdle ? 0.0 : Math.Clamp(cfg.BorderOpacity, 0, 1);
        PreviewBoxBorder.BorderThickness = new Thickness(bt);
        PreviewBoxBorder.BorderBrush = (bt <= 0.01 || bo <= 0.01)
            ? Brushes.Transparent
            : new SolidColorBrush(Color.FromArgb((byte)(bo * 255), borderColor.R, borderColor.G, borderColor.B));

        bool isLight = (bgColor.R * 0.299 + bgColor.G * 0.587 + bgColor.B * 0.114) > 155;
        PreviewSeparator.Visibility = (cfg.ShowHeaderSeparator && !isZenIdle) ? Visibility.Visible : Visibility.Collapsed;
        PreviewSeparator.Background = new SolidColorBrush(isLight ? Color.FromArgb(28, 15, 23, 42) : Color.FromArgb(26, 255, 255, 255));

        var textBrush = new SolidColorBrush(textColor);
        bool isEn = LocalizationService.Instance.CurrentLanguage == "en-US";
        double titleFontSize = Math.Clamp(cfg.TitleFontSize, 10, 20);
        PreviewTitleText.Text = isEn ? "Apps & Tools" : "常用软件";
        PreviewTitleText.FontSize = titleFontSize;
        PreviewCountText.FontSize = Math.Max(10, titleFontSize - 2);
        PreviewHeaderRow.Height = new GridLength(Math.Max(34, titleFontSize + 20));
        PreviewTitleText.Foreground = textBrush;
        PreviewCountText.Foreground = textBrush;
        PreviewCtrl1.Stroke = textBrush;
        PreviewCtrl2.Stroke = textBrush;
        PreviewCtrl3.Stroke = textBrush;

        PreviewTitleText.Effect = cfg.UseTextShadow ? PreviewShadow : null;
        PreviewCountText.Effect = cfg.UseTextShadow ? PreviewShadow : null;
        PreviewCountText.Visibility = cfg.ShowItemCount ? Visibility.Visible : Visibility.Collapsed;

        switch (cfg.TitleAlignment)
        {
            case BoxTitleAlignment.Center:
                PreviewTitlePanel.HorizontalAlignment = HorizontalAlignment.Center;
                PreviewTitlePanel.Margin = new Thickness(0);
                break;
            case BoxTitleAlignment.Right:
                PreviewTitlePanel.HorizontalAlignment = HorizontalAlignment.Right;
                PreviewTitlePanel.Margin = new Thickness(0, 0, (!cfg.HideControlsUntilHover || rawHover) ? 68 : 2, 0);
                break;
            default:
                PreviewTitlePanel.HorizontalAlignment = HorizontalAlignment.Left;
                PreviewTitlePanel.Margin = new Thickness(0);
                break;
        }

        PreviewTitlePanel.Opacity = cfg.TitleVisibility switch
        {
            BoxTitleVisibility.Hidden => 0.0,
            BoxTitleVisibility.OnHover => rawHover ? 1.0 : 0.0,
            _ => 1.0
        };

        PreviewControlsPanel.Opacity = (!cfg.HideControlsUntilHover || rawHover) ? 0.9 : 0.0;

        double sbW = Math.Clamp(cfg.ScrollBarWidth, 4, 18);
        PreviewScrollBarThumb.Width = Math.Max(2, sbW - 2);
        PreviewScrollBarThumb.CornerRadius = new CornerRadius(Math.Max(1.5, (sbW - 2) / 2.0));
        PreviewScrollBarThumb.Background = new SolidColorBrush(isLight
            ? Color.FromArgb(110, 15, 23, 42)
            : Color.FromArgb(120, 255, 255, 255));
        PreviewScrollBarThumb.Visibility = rawHover ? Visibility.Visible : Visibility.Collapsed;

        // Populate localized sample tiles centered symmetrically
        PreviewIconsWrap.Children.Clear();
        double pad = Math.Clamp(cfg.ContentPadding, 2, 20);
        PreviewIconsWrap.Margin = new Thickness(pad, 4, pad, pad);
        double iconSz = Math.Min(42, Math.Max(24, cfg.DefaultIconSize * 0.72));
        double spacing = Math.Clamp(cfg.ItemSpacing, 0, 14) / 2.0;

        var samples = isEn
            ? new (string Label, Color Accent)[]
            {
                ("Tools", Color.FromRgb(38, 96, 200)),
                ("Notes", Color.FromRgb(16, 165, 118)),
                ("Photos", Color.FromRgb(210, 68, 138)),
                ("Projects", Color.FromRgb(218, 142, 14)),
                ("Music", Color.FromRgb(124, 82, 218)),
                ("Archive", Color.FromRgb(92, 108, 128))
            }
            : new (string Label, Color Accent)[]
            {
                ("常用工具", Color.FromRgb(38, 96, 200)),
                ("笔记备忘", Color.FromRgb(16, 165, 118)),
                ("相册图片", Color.FromRgb(210, 68, 138)),
                ("工作项目", Color.FromRgb(218, 142, 14)),
                ("音乐影音", Color.FromRgb(124, 82, 218)),
                ("归档备份", Color.FromRgb(92, 108, 128))
            };

        foreach (var (label, accent) in samples)
        {
            var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            var iconBadge = new Border
            {
                Width = iconSz,
                Height = iconSz,
                CornerRadius = new CornerRadius(Math.Max(6, iconSz * 0.22)),
                Background = new SolidColorBrush(Color.FromArgb(225, accent.R, accent.G, accent.B)),
                HorizontalAlignment = HorizontalAlignment.Center,
                Child = new Ellipse
                {
                    Width = iconSz * 0.36,
                    Height = iconSz * 0.36,
                    Fill = new SolidColorBrush(Color.FromArgb(215, 255, 255, 255))
                }
            };
            sp.Children.Add(iconBadge);

            if (cfg.ShowItemLabels)
            {
                sp.Children.Add(new TextBlock
                {
                    Text = label,
                    Foreground = textBrush,
                    Effect = cfg.UseTextShadow ? PreviewShadow : null,
                    FontSize = 10.5,
                    Margin = new Thickness(0, 4, 0, 0),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    TextAlignment = TextAlignment.Center
                });
            }

            PreviewIconsWrap.Children.Add(new Border
            {
                Width = iconSz + 28,
                Margin = new Thickness(spacing),
                Padding = new Thickness(3, 5, 3, 5),
                Child = sp
            });
        }
    }

    private void PreviewMode_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || !IsInitialized) return;
        RenderLivePreviewBox();
    }

    private void PreviewStage_MouseEnter(object sender, MouseEventArgs e)
    {
        _previewMouseHover = true;
        RenderLivePreviewBox();
    }

    private void PreviewStage_MouseLeave(object sender, MouseEventArgs e)
    {
        _previewMouseHover = false;
        RenderLivePreviewBox();
    }

    private void HighlightActivePresetCard(string activePreset)
    {
        var activeBrush = new SolidColorBrush(Color.FromRgb(38, 96, 200));
        var normalBrush = new SolidColorBrush(Color.FromRgb(53, 65, 87));

        foreach (var card in new[] { CardSeamless, CardZen, CardObsidian, CardMist })
        {
            bool isMatch = card.Tag?.ToString()?.Equals(activePreset, StringComparison.OrdinalIgnoreCase) == true;
            card.BorderBrush = isMatch ? activeBrush : normalBrush;
        }
    }

    private void SelectNav(string pageTag)
    {
        PageAppearance.Visibility = pageTag == "Appearance" ? Visibility.Visible : Visibility.Collapsed;
        PageBehavior.Visibility = pageTag == "Behavior" ? Visibility.Visible : Visibility.Collapsed;
        PageRules.Visibility = pageTag == "Rules" ? Visibility.Visible : Visibility.Collapsed;
        PageBackup.Visibility = pageTag == "Backup" ? Visibility.Visible : Visibility.Collapsed;
        PageAbout.Visibility = pageTag == "About" ? Visibility.Visible : Visibility.Collapsed;

        var navBtns = new[] { NavAppearanceBtn, NavBehaviorBtn, NavRulesBtn, NavBackupBtn, NavAboutBtn };
        foreach (var btn in navBtns)
        {
            bool active = btn.Tag?.ToString() == pageTag;
            btn.Background = active ? new SolidColorBrush(Color.FromRgb(30, 41, 59)) : Brushes.Transparent;
            btn.Foreground = active ? new SolidColorBrush(Color.FromRgb(248, 250, 252)) : new SolidColorBrush(Color.FromRgb(148, 163, 184));
        }

        UpdatePageHeader();
    }

    private void UpdatePageHeader()
    {
        var loc = LocalizationService.Instance;
        if (PageAppearance.Visibility == Visibility.Visible) PageHeaderTxt.Text = loc["TabAppearance"];
        else if (PageBehavior.Visibility == Visibility.Visible) PageHeaderTxt.Text = loc["TabGeneral"];
        else if (PageRules.Visibility == Visibility.Visible) PageHeaderTxt.Text = loc["TabRules"];
        else if (PageBackup.Visibility == Visibility.Visible) PageHeaderTxt.Text = loc["TabBackup"];
        else PageHeaderTxt.Text = loc["TabAbout"];
    }

    private void Nav_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tag)
            SelectNav(tag);
    }

    private void DragHeader_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private void PresetCard_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is Border card && card.Tag is string preset)
        {
            ConfigService.ApplyThemePreset(_manager.Config, preset);
            LoadValuesFromConfig();
            _manager.ApplyAppearanceToAll();
        }
    }

    private void MatchWallpaper_Click(object sender, RoutedEventArgs e)
    {
        var palette = WallpaperService.AnalyzeCurrentWallpaper();
        if (palette == null)
        {
            var loc = LocalizationService.Instance;
            ConfirmDialog.Info(loc["AppName"], loc["MatchWallpaperFailed"]);
            return;
        }

        var cfg = _manager.Config;
        cfg.ThemePreset = "WallpaperMatch";
        cfg.DefaultBackgroundColor = palette.BackgroundColor;
        cfg.DefaultTitleBarColor = palette.TitleBarColor;
        cfg.TitleBarOpacity = 0.0;
        cfg.DefaultTextColor = palette.TextColor;
        cfg.BorderColor = palette.IsLightWallpaper ? "#0F172A" : "#FFFFFF";
        cfg.BorderOpacity = 0.20;
        cfg.BorderThickness = 1.0;
        cfg.IdleBackgroundOpacity = palette.IdleOpacity;
        cfg.HoverBackgroundOpacity = palette.HoverOpacity;
        cfg.DefaultBackgroundOpacity = palette.HoverOpacity;
        cfg.UseTextShadow = palette.UseTextShadow;
        cfg.BorderlessWhenIdle = false;

        LoadValuesFromConfig();
        _manager.ApplyAppearanceToAll();
    }

    private void VisualPicker_ColorChanged(object? sender, string hex)
    {
        if (_loading || !IsInitialized) return;
        PushLiveAppearance();
    }

    private void LiveAppearance_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || !IsInitialized) return;
        UpdateSliderLabels();
        PushLiveAppearance();
    }

    private void LiveAppearance_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading || !IsInitialized) return;
        PushLiveAppearance();
    }

    private void TitleAlign_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || !IsInitialized) return;
        if (sender is RadioButton rb && Enum.TryParse<BoxTitleAlignment>(rb.Tag?.ToString(), out var align))
        {
            _manager.Config.TitleAlignment = align;
            _manager.Config.TitleCentered = align == BoxTitleAlignment.Center;
            RenderLivePreviewBox();
            _manager.ApplyAppearanceToAll();
        }
    }

    private void TitleVis_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || !IsInitialized) return;
        if (sender is RadioButton rb && Enum.TryParse<BoxTitleVisibility>(rb.Tag?.ToString(), out var vis))
        {
            _manager.Config.TitleVisibility = vis;
            RenderLivePreviewBox();
            _manager.ApplyAppearanceToAll();
        }
    }

    private void IconSize_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || !IsInitialized) return;
        if (sender is RadioButton rb && int.TryParse(rb.Tag?.ToString(), out int sz))
        {
            _manager.Config.DefaultIconSize = sz;
            RenderLivePreviewBox();
            _manager.ApplyAppearanceToAll();
        }
    }

    private void PushLiveAppearance()
    {
        var cfg = _manager.Config;
        cfg.DefaultBackgroundColor = BgColorPicker.ColorHex;
        cfg.DefaultTitleBarColor = TitleColorPicker.ColorHex;
        cfg.DefaultTextColor = TextColorPicker.ColorHex;
        cfg.BorderColor = BorderColorPicker.ColorHex;

        cfg.IdleBackgroundOpacity = Math.Round(IdleOpacitySlider.Value, 2);
        cfg.HoverBackgroundOpacity = Math.Round(HoverOpacitySlider.Value, 2);
        cfg.DefaultBackgroundOpacity = cfg.HoverBackgroundOpacity;
        cfg.TitleBarOpacity = Math.Round(TitleBarOpacitySlider.Value, 2);
        cfg.BorderThickness = Math.Round(BorderThicknessSlider.Value, 1);
        cfg.BorderOpacity = Math.Round(BorderOpacitySlider.Value, 2);
        cfg.CornerRadius = Math.Round(CornerRadiusSlider.Value);
        cfg.TitleFontSize = Math.Round(TitleFontSizeSlider.Value);
        cfg.ItemSpacing = Math.Round(ItemSpacingSlider.Value);
        cfg.ContentPadding = Math.Round(ContentPaddingSlider.Value);
        cfg.ScrollBarWidth = Math.Clamp(Math.Round(ScrollBarWidthSlider.Value), 4, 18);

        cfg.EnableHoverEffect = EnableHoverEffectCheck.IsChecked == true;
        cfg.BorderlessWhenIdle = BorderlessZenCheck.IsChecked == true;
        cfg.HideControlsUntilHover = HideControlsHoverCheck.IsChecked == true;
        cfg.ShowItemLabels = ShowItemLabelsCheck.IsChecked == true;
        cfg.EnableBlur = EnableBlurCheck.IsChecked == true;
        cfg.UseTextShadow = TextShadowCheck.IsChecked == true;
        cfg.ShowHeaderSeparator = HeaderSeparatorCheck.IsChecked == true;
        cfg.ShowItemCount = ShowItemCountCheck.IsChecked == true;
        cfg.EnableSmoothAnimations = SmoothAnimCheck.IsChecked == true;
        cfg.ShowFileExtensions = ShowExtCheck.IsChecked == true;

        RenderLivePreviewBox();
        _manager.ApplyAppearanceToAll();
    }

    private void LangCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (LangCombo.SelectedItem is ComboBoxItem item && item.Tag is string lang)
        {
            _manager.Config.Language = lang;
            LocalizationService.Instance.CurrentLanguage = lang;
            ApplyLocalizedLabels();
            RenderLivePreviewBox();
        }
    }

    private void LiveBehavior_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var cfg = _manager.Config;
        cfg.AutoStart = AutoStartCheck.IsChecked == true;
        AutoStartService.SetEnabled(cfg.AutoStart);
        cfg.HideNativeDesktopIcons = HideNativeIconsCheck.IsChecked == true;
        cfg.DoubleClickDesktopToToggle = DoubleClickToggleCheck.IsChecked == true;
        cfg.AutoRouteNewDesktopFiles = AutoRouteCheck.IsChecked == true;
        cfg.SnapToEdges = SnapGridCheck.IsChecked == true;
        cfg.SnapToGrid = cfg.SnapToEdges;
        _manager.ApplyRuntimeServices();
    }

    private void AddRule_Click(object sender, RoutedEventArgs e)
    {
        _rules.Add(new ClassifyRule
        {
            Name = "New Rule",
            Priority = (_rules.Count + 1) * 10,
            MatchType = RuleMatchType.Extension,
            Pattern = ".txt;.log",
            TargetFenceTitle = "Documents"
        });
    }

    private void DeleteRuleRow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ClassifyRule rule)
            _rules.Remove(rule);
    }

    private void RunAutoOrganize_Click(object sender, RoutedEventArgs e)
    {
        _manager.Config.Rules = _rules.ToList();
        var (items, boxes) = _manager.RunAutoOrganize();
        var loc = LocalizationService.Instance;
        ConfirmDialog.Info(loc["AppName"], string.Format(loc["AutoOrganizeDone"], items, boxes));
    }

    private void Export_Click(object sender, RoutedEventArgs e) => _manager.ExportSnapshotPrompt();

    private void Import_Click(object sender, RoutedEventArgs e)
    {
        _manager.ImportSnapshotPrompt();
        LoadValuesFromConfig();
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        var loc = LocalizationService.Instance;
        if (ConfirmDialog.Ask(loc["AppName"], loc["ResetConfirm"]))
        {
            _manager.ResetDefaultLayout();
            LoadValuesFromConfig();
        }
    }

    private void Revert_Click(object sender, RoutedEventArgs e)
    {
        _manager.RestoreConfigInMemory(_initialSnapshot);
        Close();
    }

    private void Done_Click(object sender, RoutedEventArgs e)
    {
        var cfg = _manager.Config;
        cfg.ToggleHotkey = ToggleHotkeyBox.Text.Trim();
        cfg.SearchHotkey = SearchHotkeyBox.Text.Trim();
        cfg.Rules = _rules.ToList();
        _manager.SaveConfig();
        _manager.ApplyRuntimeServices();
        _manager.ApplyAppearanceToAll();
        Close();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Done_Click(sender, e);

    private static void SelectComboByTag(ComboBox combo, string tag)
    {
        foreach (ComboBoxItem item in combo.Items)
        {
            if (item.Tag?.ToString()?.Equals(tag, StringComparison.OrdinalIgnoreCase) == true)
            {
                combo.SelectedItem = item;
                return;
            }
        }
        if (combo.Items.Count > 0) combo.SelectedIndex = 0;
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
