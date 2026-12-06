using System;
using System.Collections.Generic;
using System.Windows.Input;
using System.Windows.Interop;
using OpenDesker.Interop;

namespace OpenDesker.Services;

/// <summary>
/// Registers global system hotkeys using a hidden message-only HwndSource.
/// </summary>
public sealed class HotkeyService : IDisposable
{
    private const int ToggleId = 9001;
    private const int SearchId = 9002;

    private HwndSource? _source;
    private readonly List<int> _registeredIds = new();

    public event Action? ToggleHotkeyPressed;
    public event Action? SearchHotkeyPressed;

    public void Initialize()
    {
        if (_source != null) return;
        var parameters = new HwndSourceParameters("OpenDeskerHotkeySink")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0
        };
        _source = new HwndSource(parameters);
        _source.AddHook(WndProc);
    }

    public void RegisterHotkeys(string toggleSpec, string searchSpec)
    {
        Initialize();
        UnregisterAll();

        TryRegister(ToggleId, toggleSpec);
        TryRegister(SearchId, searchSpec);
    }

    private void TryRegister(int id, string spec)
    {
        if (_source == null || string.IsNullOrWhiteSpace(spec)) return;
        if (TryParseHotkey(spec, out uint modifiers, out uint vk))
        {
            if (Win32Native.RegisterHotKey(_source.Handle, id, modifiers, vk))
            {
                _registeredIds.Add(id);
            }
        }
    }

    public static bool TryParseHotkey(string spec, out uint modifiers, out uint vk)
    {
        modifiers = 0;
        vk = 0;
        var parts = spec.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) return false;

        Key mainKey = Key.None;
        foreach (var p in parts)
        {
            if (p.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || p.Equals("Control", StringComparison.OrdinalIgnoreCase))
                modifiers |= 0x0002; // MOD_CONTROL
            else if (p.Equals("Alt", StringComparison.OrdinalIgnoreCase))
                modifiers |= 0x0001; // MOD_ALT
            else if (p.Equals("Shift", StringComparison.OrdinalIgnoreCase))
                modifiers |= 0x0004; // MOD_SHIFT
            else if (p.Equals("Win", StringComparison.OrdinalIgnoreCase))
                modifiers |= 0x0008; // MOD_WIN
            else if (Enum.TryParse<Key>(p, true, out var parsed))
                mainKey = parsed;
        }

        if (mainKey == Key.None) return false;
        vk = (uint)KeyInterop.VirtualKeyFromKey(mainKey);
        return vk != 0;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32Native.WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            if (id == ToggleId)
            {
                ToggleHotkeyPressed?.Invoke();
                handled = true;
            }
            else if (id == SearchId)
            {
                SearchHotkeyPressed?.Invoke();
                handled = true;
            }
        }
        return IntPtr.Zero;
    }

    private void UnregisterAll()
    {
        if (_source == null) return;
        foreach (int id in _registeredIds)
        {
            Win32Native.UnregisterHotKey(_source.Handle, id);
        }
        _registeredIds.Clear();
    }

    public void Dispose()
    {
        UnregisterAll();
        _source?.Dispose();
        _source = null;
    }
}
