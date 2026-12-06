using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace OpenDesker.Interop;

/// <summary>
/// Manages integration with the Windows desktop window hierarchy (Progman / WorkerW / SysListView32),
/// native desktop icon visibility, Z-order pinning, and DWM blur/acrylic composition effects.
/// </summary>
public sealed class DesktopHostService : IDisposable
{
    private bool _weHidNativeIcons;

    public IntPtr FindProgman() => Win32Native.FindWindow("Progman", null);

    public (IntPtr ShellView, IntPtr DesktopListView, IntPtr DesktopHost) FindDesktopWindows()
    {
        IntPtr progman = FindProgman();
        IntPtr shellView = IntPtr.Zero;
        IntPtr desktopHost = progman;

        if (progman != IntPtr.Zero)
        {
            shellView = Win32Native.FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
        }

        if (shellView == IntPtr.Zero)
        {
            Win32Native.EnumWindows((topHandle, _) =>
            {
                var sb = new StringBuilder(64);
                Win32Native.GetClassName(topHandle, sb, sb.Capacity);
                if (sb.ToString() == "WorkerW")
                {
                    IntPtr view = Win32Native.FindWindowEx(topHandle, IntPtr.Zero, "SHELLDLL_DefView", null);
                    if (view != IntPtr.Zero)
                    {
                        shellView = view;
                        desktopHost = topHandle;
                        return false;
                    }
                }
                return true;
            }, IntPtr.Zero);
        }

        IntPtr listView = shellView != IntPtr.Zero
            ? Win32Native.FindWindowEx(shellView, IntPtr.Zero, "SysListView32", "FolderView")
            : IntPtr.Zero;

        return (shellView, listView, desktopHost);
    }

    public bool AreNativeIconsVisible()
    {
        var (_, listView, _) = FindDesktopWindows();
        return listView != IntPtr.Zero && Win32Native.IsWindowVisible(listView);
    }

    public void SetNativeIconsHidden(bool hide)
    {
        var (_, listView, _) = FindDesktopWindows();
        if (listView == IntPtr.Zero) return;

        bool currentlyVisible = Win32Native.IsWindowVisible(listView);
        if (hide && currentlyVisible)
        {
            Win32Native.ShowWindow(listView, Win32Native.SW_HIDE);
            _weHidNativeIcons = true;
        }
        else if (!hide && !currentlyVisible)
        {
            Win32Native.ShowWindow(listView, Win32Native.SW_SHOW);
            _weHidNativeIcons = false;
        }
    }

    public void RestoreNativeIconsIfHiddenByUs()
    {
        if (!_weHidNativeIcons) return;
        var (_, listView, _) = FindDesktopWindows();
        if (listView != IntPtr.Zero && !Win32Native.IsWindowVisible(listView))
        {
            Win32Native.ShowWindow(listView, Win32Native.SW_SHOW);
        }
        _weHidNativeIcons = false;
    }

    /// <summary>
    /// Configures a WPF window as a desktop-pinned tool window:
    /// - Hidden from Alt+Tab and Taskbar (WS_EX_TOOLWINDOW)
    /// - Owned by Progman/DesktopHost so Win+D does not minimize it
    /// - Pinned to HWND_BOTTOM via WM_WINDOWPOSCHANGING so normal windows stay above it
    /// </summary>
    public void AttachToDesktopLayer(Window window, Func<bool>? shouldPinToBottom = null)
    {
        var helper = new WindowInteropHelper(window);
        IntPtr hwnd = helper.Handle;
        if (hwnd == IntPtr.Zero) return;

        int exStyle = Win32Native.GetWindowLongPtr(hwnd, Win32Native.GWL_EXSTYLE).ToInt32();
        exStyle |= Win32Native.WS_EX_TOOLWINDOW;
        exStyle &= ~Win32Native.WS_EX_APPWINDOW;
        Win32Native.SetWindowLongPtr(hwnd, Win32Native.GWL_EXSTYLE, new IntPtr(exStyle));

        IntPtr progman = FindProgman();
        if (progman != IntPtr.Zero)
        {
            Win32Native.SetWindowLongPtr(hwnd, Win32Native.GWLP_HWNDPARENT, progman);
        }

        // Round corners on Windows 11 if supported
        int roundPref = Win32Native.DWMWCP_ROUND;
        _ = Win32Native.DwmSetWindowAttribute(hwnd, Win32Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref roundPref, sizeof(int));

        SendToDesktopBottom(hwnd);

        var source = HwndSource.FromHwnd(hwnd);
        source?.AddHook((IntPtr h, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
        {
            if (msg == Win32Native.WM_WINDOWPOSCHANGING && lParam != IntPtr.Zero)
            {
                bool pin = shouldPinToBottom?.Invoke() ?? true;
                if (pin)
                {
                    var pos = Marshal.PtrToStructure<Win32Native.WINDOWPOS>(lParam);
                    if ((pos.flags & Win32Native.SWP_NOZORDER) == 0)
                    {
                        pos.hwndInsertAfter = Win32Native.HWND_BOTTOM;
                        Marshal.StructureToPtr(pos, lParam, false);
                    }
                }
            }
            return IntPtr.Zero;
        });
    }

    public void SendToDesktopBottom(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd != IntPtr.Zero)
        {
            SendToDesktopBottom(hwnd);
        }
    }

    private static void SendToDesktopBottom(IntPtr hwnd)
    {
        Win32Native.SetWindowPos(
            hwnd,
            Win32Native.HWND_BOTTOM,
            0, 0, 0, 0,
            Win32Native.SWP_NOMOVE | Win32Native.SWP_NOSIZE | Win32Native.SWP_NOACTIVATE);
    }

    public static void SetBlurBehind(Window window, bool enable, Color? tintColor = null, byte alpha = 120)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        var accent = new Win32Native.AccentPolicy();
        if (enable)
        {
            accent.AccentState = Win32Native.AccentState.ACCENT_ENABLE_BLURBEHIND;
            if (tintColor.HasValue)
            {
                var c = tintColor.Value;
                accent.GradientColor = (alpha << 24) | (c.B << 16) | (c.G << 8) | c.R;
            }
        }
        else
        {
            accent.AccentState = Win32Native.AccentState.ACCENT_DISABLED;
        }

        int size = Marshal.SizeOf(accent);
        IntPtr ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(accent, ptr, false);
            var data = new Win32Native.WindowCompositionAttributeData
            {
                Attribute = Win32Native.WCA_ACCENT_POLICY,
                SizeOfData = size,
                Data = ptr
            };
            Win32Native.SetWindowCompositionAttribute(hwnd, ref data);
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    /// <summary>
    /// Clips the window's DWM blur region to rounded corners on Windows 10 so blur-behind
    /// never bleeds out as square corners around a rounded WPF border.
    /// </summary>
    public static void UpdateRoundedBlurRegion(Window window, double cornerRadiusDip, bool enableBlur)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        // Windows 11 (22000+) natively clips DWM blur with DWMWA_WINDOW_CORNER_PREFERENCE
        if (Environment.OSVersion.Version.Build >= 22000 || !enableBlur || cornerRadiusDip <= 0 ||
            window.ActualWidth <= 2 || window.ActualHeight <= 2)
        {
            Win32Native.SetWindowRgn(hwnd, IntPtr.Zero, true);
            return;
        }

        double scaleX = 1.0, scaleY = 1.0;
        var source = PresentationSource.FromVisual(window);
        if (source?.CompositionTarget != null)
        {
            scaleX = source.CompositionTarget.TransformToDevice.M11;
            scaleY = source.CompositionTarget.TransformToDevice.M22;
        }

        int pxW = Math.Max(4, (int)Math.Round(window.ActualWidth * scaleX));
        int pxH = Math.Max(4, (int)Math.Round(window.ActualHeight * scaleY));
        int rx = Math.Max(2, (int)Math.Round(cornerRadiusDip * scaleX));
        int ry = Math.Max(2, (int)Math.Round(cornerRadiusDip * scaleY));

        IntPtr hRgn = Win32Native.CreateRoundRectRgn(1, 1, pxW, pxH, rx * 2, ry * 2);
        if (hRgn == IntPtr.Zero) return;

        if (Win32Native.SetWindowRgn(hwnd, hRgn, true) == 0)
        {
            Win32Native.DeleteObject(hRgn);
        }
    }

    public static bool IsDesktopBackgroundWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return false;

        var cls = GetWindowClass(hwnd);
        if (cls is "WorkerW" or "Progman" or "SHELLDLL_DefView")
            return true;

        if (cls == "SysListView32")
        {
            IntPtr root = Win32Native.GetAncestor(hwnd, Win32Native.GA_ROOT);
            var rootCls = GetWindowClass(root);
            return rootCls is "Progman" or "WorkerW";
        }

        return false;
    }

    private static string GetWindowClass(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return string.Empty;
        var sb = new StringBuilder(64);
        Win32Native.GetClassName(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    public void Dispose()
    {
        RestoreNativeIconsIfHiddenByUs();
    }
}
