using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using OpenDesker.Interop;
using OpenDesker.Services;

namespace OpenDesker.Views;

/// <summary>
/// Click-through desktop overlay window that renders alignment guide lines, spacing badges,
/// and equal-size indicators while dragging or resizing a desktop box.
/// </summary>
public partial class AlignmentOverlayWindow : Window
{
    private static readonly Brush HaloBrush = FreezeBrush(Color.FromArgb(145, 0, 0, 0));
    private static readonly Brush GuideLineBrush = FreezeBrush(Color.FromRgb(96, 165, 250));
    private static readonly Brush SpacingLineBrush = FreezeBrush(Color.FromRgb(251, 191, 36));
    private static readonly Brush BadgeBgBrush = FreezeBrush(Color.FromArgb(228, 18, 22, 32));
    private static readonly Brush BadgeBorderBrush = FreezeBrush(Color.FromRgb(75, 131, 219));
    private static readonly Brush SizeBadgeBorderBrush = FreezeBrush(Color.FromRgb(245, 158, 11));
    private static readonly DoubleCollection DashedPattern = CreateDash();

    private static Brush FreezeBrush(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private static DoubleCollection CreateDash()
    {
        var dc = new DoubleCollection { 5, 3 };
        dc.Freeze();
        return dc;
    }

    public AlignmentOverlayWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                int ex = Win32Native.GetWindowLongPtr(hwnd, Win32Native.GWL_EXSTYLE).ToInt32();
                ex |= Win32Native.WS_EX_TOOLWINDOW | Win32Native.WS_EX_TRANSPARENT | Win32Native.WS_EX_NOACTIVATE;
                Win32Native.SetWindowLongPtr(hwnd, Win32Native.GWL_EXSTYLE, new IntPtr(ex));
            }
        };
    }

    public void ShowGuides(SnapResult result)
    {
        if (result.Guides.Count == 0 && result.SizeBadges.Count == 0)
        {
            ClearAndHide();
            return;
        }

        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;

        GuideCanvas.Children.Clear();
        double ox = Left;
        double oy = Top;

        foreach (var g in result.Guides)
        {
            bool isSpacing = !string.IsNullOrEmpty(g.BadgeText);
            double x1, y1, x2, y2;

            if (g.Orientation == GuideOrientation.Vertical)
            {
                x1 = x2 = g.Position - ox;
                y1 = g.Start - oy;
                y2 = g.End - oy;
            }
            else
            {
                y1 = y2 = g.Position - oy;
                x1 = g.Start - ox;
                x2 = g.End - ox;
            }

            // Contrast halo so lines stay crisp over both dark and bright wallpapers
            GuideCanvas.Children.Add(new Line
            {
                X1 = x1,
                Y1 = y1,
                X2 = x2,
                Y2 = y2,
                Stroke = HaloBrush,
                StrokeThickness = 3.0,
                StrokeDashArray = isSpacing ? null : DashedPattern
            });

            GuideCanvas.Children.Add(new Line
            {
                X1 = x1,
                Y1 = y1,
                X2 = x2,
                Y2 = y2,
                Stroke = isSpacing ? SpacingLineBrush : GuideLineBrush,
                StrokeThickness = isSpacing ? 1.8 : 1.3,
                StrokeDashArray = isSpacing ? null : DashedPattern
            });

            if (isSpacing)
            {
                double midX = (x1 + x2) / 2.0;
                double midY = (y1 + y2) / 2.0;
                AddBadge(midX, midY, g.BadgeText!, SizeBadgeBorderBrush);
            }
        }

        foreach (var sb in result.SizeBadges)
        {
            double cx = sb.Box.Left + sb.Box.Width / 2.0 - ox;
            double cy = sb.Box.Bottom - 16 - oy;
            bool isMatch = sb.Text.Contains('↔') || sb.Text.Contains('↕');
            AddBadge(cx, cy, sb.Text, isMatch ? SizeBadgeBorderBrush : BadgeBorderBrush);
        }

        if (!IsVisible)
            Show();
    }

    private void AddBadge(double centerX, double centerY, string text, Brush borderBrush)
    {
        var pill = new Border
        {
            Background = BadgeBgBrush,
            BorderBrush = borderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(7, 3, 7, 3),
            Child = new TextBlock
            {
                Text = text,
                Foreground = Brushes.White,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold
            }
        };

        pill.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(pill, centerX - pill.DesiredSize.Width / 2.0);
        Canvas.SetTop(pill, centerY - pill.DesiredSize.Height / 2.0);
        GuideCanvas.Children.Add(pill);
    }

    public void ClearAndHide()
    {
        GuideCanvas.Children.Clear();
        if (IsVisible)
            Hide();
    }
}
