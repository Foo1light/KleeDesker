using System;
using System.Windows;
using System.Windows.Input;
using OpenDesker.Models;
using OpenDesker.Services;

namespace OpenDesker.Views;

public partial class BoxAppearanceDialog : Window
{
    private readonly bool _hasSubGroups;

    public string? BackgroundColor { get; private set; }
    public string? TitleBarColor { get; private set; }
    public double? TitleBarOpacity { get; private set; }
    public string? TextColor { get; private set; }
    public double? BackgroundOpacity { get; private set; }
    public double? BoxBorderThickness { get; private set; }
    public string? BorderColor { get; private set; }
    public double? BorderOpacity { get; private set; }
    public BoxTitleAlignment? TitleAlignmentOverride { get; private set; }
    public BoxTitleVisibility? TitleVisibilityOverride { get; private set; }
    public double? TitleFontSize { get; private set; }
    public double? ScrollBarWidth { get; private set; }
    public BoxSubGroupViewMode? SubGroupViewMode { get; private set; }
    public bool ResetToGlobal { get; private set; }
    public bool ApplyToAllBoxes { get; private set; }

    public BoxAppearanceDialog(FenceConfig fence, AppConfig globalConfig)
    {
        InitializeComponent();
        var loc = LocalizationService.Instance;
        string cleanTitle = loc["BoxAppearance"].TrimEnd('.');
        Title = cleanTitle;
        DialogTitleTxt.Text = $"{cleanTitle} · {fence.Title}";

        BgColorLbl.Text = loc["BgColorLabel"];
        TitleColorLbl.Text = loc["TitleColorLabel"];
        TextColorLbl.Text = loc["TextColorLabel"];
        BorderColorLbl.Text = loc["BorderColorLabel"];

        OpacityLbl.Text = loc["HoverOpacityLabel"];
        TitleBarOpacityLbl.Text = loc["TitleBarOpacityLabel"];
        BorderThicknessLbl.Text = loc["BorderThicknessLabel"];
        BorderOpacityLbl.Text = loc["BorderOpacityLabel"];

        TitleAlignLbl.Text = loc["TitleAlignLabel"];
        AlignLeftBtn.Content = loc["AlignLeft"];
        AlignCenterBtn.Content = loc["AlignCenter"];
        AlignRightBtn.Content = loc["AlignRight"];

        TitleVisLbl.Text = loc["TitleVisibilityLabel"];
        TitleFontSizeLbl.Text = loc["TitleFontSizeLabel"];
        ScrollBarWidthLbl.Text = loc["ScrollBarWidthLabel"];
        TitleAlwaysBtn.Content = loc["TitleAlways"];
        TitleHoverBtn.Content = loc["TitleOnHover"];
        TitleHiddenBtn.Content = loc["TitleHidden"];

        _hasSubGroups = fence.Type == FenceType.Normal && fence.SubGroups.Count > 0;
        SubGroupModeLbl.Text = loc["SubGroupViewModeLabel"];
        SubGroupTabsBtn.Content = loc["SubGroupModeTabs"];
        SubGroupSectionsBtn.Content = loc["SubGroupModeSections"];
        if (_hasSubGroups)
        {
            SubGroupModePanel.Visibility = Visibility.Visible;
            SubGroupTabsBtn.IsChecked = fence.SubGroupViewMode == BoxSubGroupViewMode.Tabs;
            SubGroupSectionsBtn.IsChecked = fence.SubGroupViewMode == BoxSubGroupViewMode.Sections;
        }

        OkBtn.Content = loc["OK"];
        CancelBtn.Content = loc["Cancel"];
        ApplyAllBtn.Content = loc["ApplyToAllBoxes"];
        ResetBtn.Content = loc.CurrentLanguage == "en-US" ? "Use Global" : "恢复全局默认";

        BgColorPicker.ColorHex = fence.BackgroundColor ?? globalConfig.DefaultBackgroundColor;
        TitleColorPicker.ColorHex = fence.TitleBarColor ?? globalConfig.DefaultTitleBarColor;
        TextColorPicker.ColorHex = fence.TextColor ?? globalConfig.DefaultTextColor;
        BorderColorPicker.ColorHex = fence.BorderColor ?? globalConfig.BorderColor;

        OpacitySlider.Value = fence.BackgroundOpacity ?? globalConfig.HoverBackgroundOpacity;
        TitleBarOpacitySlider.Value = fence.TitleBarOpacity ?? globalConfig.TitleBarOpacity;
        BorderThicknessSlider.Value = fence.BorderThickness ?? globalConfig.BorderThickness;
        BorderOpacitySlider.Value = fence.BorderOpacity ?? globalConfig.BorderOpacity;
        TitleFontSizeSlider.Value = Math.Clamp(fence.TitleFontSize ?? globalConfig.TitleFontSize, 10, 20);
        ScrollBarWidthSlider.Value = Math.Clamp(fence.ScrollBarWidth ?? globalConfig.ScrollBarWidth, 4, 18);

        var align = fence.TitleAlignmentOverride ?? globalConfig.TitleAlignment;
        AlignLeftBtn.IsChecked = align == BoxTitleAlignment.Left;
        AlignCenterBtn.IsChecked = align == BoxTitleAlignment.Center;
        AlignRightBtn.IsChecked = align == BoxTitleAlignment.Right;

        var vis = fence.TitleVisibilityOverride ?? globalConfig.TitleVisibility;
        TitleAlwaysBtn.IsChecked = vis == BoxTitleVisibility.Always;
        TitleHoverBtn.IsChecked = vis == BoxTitleVisibility.OnHover;
        TitleHiddenBtn.IsChecked = vis == BoxTitleVisibility.Hidden;

        UpdateSliderTexts();
        MouseLeftButtonDown += (_, e) =>
        {
            if (e.LeftButton == MouseButtonState.Pressed) DragMove();
        };
    }

    private void Slider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsInitialized) return;
        UpdateSliderTexts();
    }

    private void UpdateSliderTexts()
    {
        if (OpacityValText != null) OpacityValText.Text = $"{Math.Round(OpacitySlider.Value * 100)}%";
        if (TitleBarOpacityValText != null) TitleBarOpacityValText.Text = $"{Math.Round(TitleBarOpacitySlider.Value * 100)}%";
        if (BorderThicknessValText != null) BorderThicknessValText.Text = $"{BorderThicknessSlider.Value:0.#} px";
        if (BorderOpacityValText != null) BorderOpacityValText.Text = $"{Math.Round(BorderOpacitySlider.Value * 100)}%";
        if (TitleFontSizeValText != null) TitleFontSizeValText.Text = $"{Math.Round(TitleFontSizeSlider.Value)} px";
        if (ScrollBarWidthValText != null) ScrollBarWidthValText.Text = $"{Math.Round(ScrollBarWidthSlider.Value)} px";
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        ResetToGlobal = true;
        DialogResult = true;
    }

    private void ApplyAll_Click(object sender, RoutedEventArgs e)
    {
        CaptureValues();
        ApplyToAllBoxes = true;
        DialogResult = true;
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        CaptureValues();
        DialogResult = true;
    }

    private void CaptureValues()
    {
        BackgroundColor = BgColorPicker.ColorHex;
        TitleBarColor = TitleColorPicker.ColorHex;
        TextColor = TextColorPicker.ColorHex;
        BorderColor = BorderColorPicker.ColorHex;

        BackgroundOpacity = Math.Round(OpacitySlider.Value, 2);
        TitleBarOpacity = Math.Round(TitleBarOpacitySlider.Value, 2);
        BoxBorderThickness = Math.Round(BorderThicknessSlider.Value, 1);
        BorderOpacity = Math.Round(BorderOpacitySlider.Value, 2);
        TitleFontSize = Math.Round(TitleFontSizeSlider.Value);
        ScrollBarWidth = Math.Clamp(Math.Round(ScrollBarWidthSlider.Value), 4, 18);

        TitleAlignmentOverride = AlignCenterBtn.IsChecked == true ? BoxTitleAlignment.Center
            : AlignRightBtn.IsChecked == true ? BoxTitleAlignment.Right
            : BoxTitleAlignment.Left;

        TitleVisibilityOverride = TitleHoverBtn.IsChecked == true ? BoxTitleVisibility.OnHover
            : TitleHiddenBtn.IsChecked == true ? BoxTitleVisibility.Hidden
            : BoxTitleVisibility.Always;

        if (_hasSubGroups)
        {
            SubGroupViewMode = SubGroupSectionsBtn.IsChecked == true
                ? BoxSubGroupViewMode.Sections
                : BoxSubGroupViewMode.Tabs;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
