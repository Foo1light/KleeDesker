using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace OpenDesker.Views.Controls;

public partial class VisualColorPicker : UserControl
{
    private static readonly string[] CuratedSwatches =
    {
        "#121620", "#182235", "#162C2A", "#261E33",
        "#2B211E", "#1F2937", "#0F172A", "#000000",
        "#F8FAFC", "#E2E8F0", "#93C5FD", "#60A5FA",
        "#34D399", "#FBBF24", "#F472B6", "#FFFFFF"
    };

    private double _hue;       // 0..360
    private double _sat = 0.5; // 0..1
    private double _val = 0.2; // 0..1
    private bool _draggingSv;
    private bool _draggingHue;
    private bool _suppressNotify;

    private Window? _hostWindow;

    public event EventHandler<string>? ColorChanged;

    public static readonly DependencyProperty ColorHexProperty =
        DependencyProperty.Register(
            nameof(ColorHex),
            typeof(string),
            typeof(VisualColorPicker),
            new FrameworkPropertyMetadata("#141822", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnColorHexChanged));

    public string ColorHex
    {
        get => (string)GetValue(ColorHexProperty);
        set => SetValue(ColorHexProperty, value);
    }

    public VisualColorPicker()
    {
        InitializeComponent();
        BuildSwatches();
        SyncFromHex("#141822", notify: false);
    }

    private void BuildSwatches()
    {
        SwatchGrid.Children.Clear();
        foreach (var hex in CuratedSwatches)
        {
            var c = ParseHex(hex, Colors.Black);
            var btn = new Border
            {
                Width = 22,
                Height = 22,
                Margin = new Thickness(2),
                CornerRadius = new CornerRadius(5),
                Background = new SolidColorBrush(c),
                BorderBrush = new SolidColorBrush(Color.FromArgb(80, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                Tag = hex
            };
            btn.MouseLeftButtonDown += (_, e) =>
            {
                SyncFromHex(hex, notify: true);
                e.Handled = true;
            };
            SwatchGrid.Children.Add(btn);
        }
    }

    private static void OnColorHexChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is VisualColorPicker picker && e.NewValue is string hex && !picker._suppressNotify)
        {
            picker.SyncFromHex(hex, notify: false);
        }
    }

    private void TriggerPill_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        PickerPopup.IsOpen = !PickerPopup.IsOpen;
        e.Handled = true;
    }

    private void PickerPopup_Opened(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(UpdateThumbs);
        _hostWindow = Window.GetWindow(this);
        if (_hostWindow != null)
        {
            _hostWindow.PreviewMouseDown += HostWindow_PreviewMouseDown;
            _hostWindow.PreviewKeyDown += HostWindow_PreviewKeyDown;
            _hostWindow.Deactivated += HostWindow_Deactivated;
            _hostWindow.Closed += HostWindow_Closed;
        }
    }

    private void PickerPopup_Closed(object? sender, EventArgs e)
    {
        if (_hostWindow != null)
        {
            _hostWindow.PreviewMouseDown -= HostWindow_PreviewMouseDown;
            _hostWindow.PreviewKeyDown -= HostWindow_PreviewKeyDown;
            _hostWindow.Deactivated -= HostWindow_Deactivated;
            _hostWindow.Closed -= HostWindow_Closed;
            _hostWindow = null;
        }
    }

    private void HostWindow_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!PickerPopup.IsOpen) return;

        // Keep open if clicking inside TriggerPill (TriggerPill toggles it) or inside PopupRootBorder
        if (IsDescendantOf(e.OriginalSource as DependencyObject, TriggerPill) ||
            IsDescendantOf(e.OriginalSource as DependencyObject, PopupRootBorder))
        {
            return;
        }

        // Also check popup-local hit bounds in case the click occurred inside the Popup HWND
        Point ptInPopup = e.GetPosition(PopupRootBorder);
        if (ptInPopup.X >= 0 && ptInPopup.X <= PopupRootBorder.ActualWidth &&
            ptInPopup.Y >= 0 && ptInPopup.Y <= PopupRootBorder.ActualHeight)
        {
            return;
        }

        PickerPopup.IsOpen = false;
    }

    private void HostWindow_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && PickerPopup.IsOpen)
        {
            PickerPopup.IsOpen = false;
            e.Handled = true;
        }
    }

    private void HostWindow_Deactivated(object? sender, EventArgs e)
    {
        // Don't close while dragging spectrum or if mouse is inside popup
        if (!_draggingSv && !_draggingHue && !PopupRootBorder.IsMouseOver)
            PickerPopup.IsOpen = false;
    }

    private void HostWindow_Closed(object? sender, EventArgs e)
    {
        PickerPopup.IsOpen = false;
    }

    private static bool IsDescendantOf(DependencyObject? child, DependencyObject target)
    {
        while (child != null)
        {
            if (ReferenceEquals(child, target)) return true;
            child = VisualTreeHelper.GetParent(child);
        }
        return false;
    }

    private void SvCanvas_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _draggingSv = true;
        SvCanvas.CaptureMouse();
        UpdateSvFromPoint(e.GetPosition(SvCanvas));
    }

    private void SvCanvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (_draggingSv && e.LeftButton == MouseButtonState.Pressed)
            UpdateSvFromPoint(e.GetPosition(SvCanvas));
    }

    private void SvCanvas_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_draggingSv)
        {
            _draggingSv = false;
            SvCanvas.ReleaseMouseCapture();
        }
    }

    private void HueBar_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _draggingHue = true;
        HueBar.CaptureMouse();
        UpdateHueFromPoint(e.GetPosition(HueBar));
    }

    private void HueBar_MouseMove(object sender, MouseEventArgs e)
    {
        if (_draggingHue && e.LeftButton == MouseButtonState.Pressed)
            UpdateHueFromPoint(e.GetPosition(HueBar));
    }

    private void HueBar_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_draggingHue)
        {
            _draggingHue = false;
            HueBar.ReleaseMouseCapture();
        }
    }

    private void UpdateSvFromPoint(Point p)
    {
        double w = Math.Max(1, SvCanvas.ActualWidth);
        double h = Math.Max(1, SvCanvas.ActualHeight);
        _sat = Math.Clamp(p.X / w, 0, 1);
        _val = Math.Clamp(1.0 - p.Y / h, 0, 1);
        CommitHsb(notify: true);
    }

    private void UpdateHueFromPoint(Point p)
    {
        double h = Math.Max(1, HueBar.ActualHeight);
        _hue = Math.Clamp(p.Y / h, 0, 1) * 359.9;
        CommitHsb(notify: true);
    }

    private void CommitHsb(bool notify)
    {
        var c = HsbToRgb(_hue, _sat, _val);
        string hex = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        ApplyVisualColor(c, hex);

        if (notify)
        {
            _suppressNotify = true;
            ColorHex = hex;
            _suppressNotify = false;
            ColorChanged?.Invoke(this, hex);
        }
    }

    private void SyncFromHex(string hex, bool notify)
    {
        var c = ParseHex(hex, Color.FromRgb(20, 24, 34));
        RgbToHsb(c, out _hue, out _sat, out _val);
        string normalized = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        ApplyVisualColor(c, normalized);

        if (notify)
        {
            _suppressNotify = true;
            ColorHex = normalized;
            _suppressNotify = false;
            ColorChanged?.Invoke(this, normalized);
        }
    }

    private void ApplyVisualColor(Color c, string hex)
    {
        var brush = new SolidColorBrush(c);
        SwatchPreview.Background = brush;
        PopupColorBadge.Background = brush;
        PillTitleTxt.Text = hex;
        HexInputBox.Text = hex;
        HueBaseRect.Fill = new SolidColorBrush(HsbToRgb(_hue, 1.0, 1.0));
        UpdateThumbs();
    }

    private void UpdateThumbs()
    {
        double svW = SvCanvas.ActualWidth > 0 ? SvCanvas.ActualWidth : 198;
        double svH = SvCanvas.ActualHeight > 0 ? SvCanvas.ActualHeight : 142;
        Canvas.SetLeft(SvThumb, _sat * svW - 6);
        Canvas.SetTop(SvThumb, (1.0 - _val) * svH - 6);

        double hueH = HueBar.ActualHeight > 0 ? HueBar.ActualHeight : 142;
        Canvas.SetLeft(HueThumb, 0);
        Canvas.SetTop(HueThumb, Math.Clamp((_hue / 360.0) * hueH - 2.5, 0, hueH - 5));
    }

    private void HexInputBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            SyncFromHex(HexInputBox.Text.Trim(), notify: true);
            e.Handled = true;
        }
    }

    private void HexInputBox_LostFocus(object sender, RoutedEventArgs e)
    {
        SyncFromHex(HexInputBox.Text.Trim(), notify: true);
    }

    private static Color ParseHex(string hex, Color fallback)
    {
        try
        {
            if (ColorConverter.ConvertFromString(hex) is Color c)
                return c;
        }
        catch { }
        return fallback;
    }

    private static Color HsbToRgb(double hue, double sat, double val)
    {
        double c = val * sat;
        double x = c * (1 - Math.Abs((hue / 60.0) % 2 - 1));
        double m = val - c;

        double r = 0, g = 0, b = 0;
        if (hue < 60) { r = c; g = x; }
        else if (hue < 120) { r = x; g = c; }
        else if (hue < 180) { g = c; b = x; }
        else if (hue < 240) { g = x; b = c; }
        else if (hue < 300) { r = x; b = c; }
        else { r = c; b = x; }

        return Color.FromRgb(
            (byte)Math.Clamp(Math.Round((r + m) * 255), 0, 255),
            (byte)Math.Clamp(Math.Round((g + m) * 255), 0, 255),
            (byte)Math.Clamp(Math.Round((b + m) * 255), 0, 255));
    }

    private static void RgbToHsb(Color c, out double hue, out double sat, out double val)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double delta = max - min;

        val = max;
        sat = max == 0 ? 0 : delta / max;

        if (delta == 0) hue = 0;
        else if (max == r) hue = 60 * (((g - b) / delta) % 6);
        else if (max == g) hue = 60 * (((b - r) / delta) + 2);
        else hue = 60 * (((r - g) / delta) + 4);

        if (hue < 0) hue += 360;
    }
}
