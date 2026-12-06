using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace OpenDesker.Interop;

/// <summary>
/// Detects double-clicks on empty Windows desktop space using a low-level mouse hook (WH_MOUSE_LL)
/// without interfering with normal application windows or OpenDesker fence windows.
/// </summary>
public sealed class DesktopDoubleClickService : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private Win32Native.LowLevelMouseProc? _hookProc;
    private IntPtr _hookHandle;
    private long _lastClickTick;
    private Win32Native.POINT _lastClickPoint;
    private bool _enabled;

    public event Action? DesktopDoubleClicked;

    public DesktopDoubleClickService(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
    }

    public bool IsEnabled
    {
        get => _enabled;
        set
        {
            if (_enabled == value) return;
            _enabled = value;
            if (_enabled) StartHook();
            else StopHook();
        }
    }

    private void StartHook()
    {
        if (_hookHandle != IntPtr.Zero) return;
        _hookProc = HookCallback;
        using var process = Process.GetCurrentProcess();
        using var module = process.MainModule;
        IntPtr hMod = module != null ? Win32Native.GetModuleHandle(module.ModuleName) : IntPtr.Zero;
        _hookHandle = Win32Native.SetWindowsHookEx(Win32Native.WH_MOUSE_LL, _hookProc, hMod, 0);
    }

    private void StopHook()
    {
        if (_hookHandle != IntPtr.Zero)
        {
            Win32Native.UnhookWindowsHookEx(_hookHandle);
            _hookHandle = IntPtr.Zero;
        }
        _hookProc = null;
        _lastClickTick = 0;
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && wParam.ToInt32() == Win32Native.WM_LBUTTONUP && _enabled)
        {
            var hookStruct = Marshal.PtrToStructure<Win32Native.MSLLHOOKSTRUCT>(lParam);
            var pt = hookStruct.pt;

            IntPtr hwndUnderCursor = Win32Native.WindowFromPoint(pt);
            if (DesktopHostService.IsDesktopBackgroundWindow(hwndUnderCursor))
            {
                long now = Environment.TickCount64;
                uint dblTime = Win32Native.GetDoubleClickTime();
                int maxDx = Math.Max(4, Win32Native.GetSystemMetrics(Win32Native.SM_CXDOUBLECLK));
                int maxDy = Math.Max(4, Win32Native.GetSystemMetrics(Win32Native.SM_CYDOUBLECLK));

                if (_lastClickTick > 0 &&
                    now - _lastClickTick <= dblTime &&
                    Math.Abs(pt.X - _lastClickPoint.X) <= maxDx &&
                    Math.Abs(pt.Y - _lastClickPoint.Y) <= maxDy)
                {
                    _lastClickTick = 0;
                    _dispatcher.BeginInvoke(() => DesktopDoubleClicked?.Invoke());
                }
                else
                {
                    _lastClickTick = now;
                    _lastClickPoint = pt;
                }
            }
            else
            {
                _lastClickTick = 0;
            }
        }

        return Win32Native.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        StopHook();
    }
}
