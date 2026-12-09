using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Windows.System;
using WinRT.Interop;

namespace Osmium.App.Services;

internal sealed class BossHotkey : IDisposable
{
    private const int HotkeyMessage = 0x0312;
    private const int FirstId = 0x4111;
    private const int SecondId = 0x4112;
    private const uint NoRepeat = 0x4000;
    private readonly nint _hwnd;
    private readonly WindowSubclass _subclass;
    private readonly Action _toggle;
    private bool _attached;
    private int _registration;
    private volatile uint _shortcut;

    internal BossHotkey(Window main, Action toggle)
    {
        _hwnd = WindowNative.GetWindowHandle(main);
        _toggle = toggle;
        _subclass = Dispatch;
        _attached = _hwnd != 0 && SetWindowSubclass(_hwnd, _subclass, FirstId, 0);
    }

    internal bool TryRegister(uint modifiers, uint vk)
    {
        if (!_attached || !IsValid(modifiers, vk)) return false;
        uint shortcut = (modifiers << 16) | vk;
        if (_shortcut == shortcut && _registration != 0) return true;
        int next = _registration == FirstId ? SecondId : FirstId;
        if (!RegisterHotKey(_hwnd, next, modifiers | NoRepeat, vk)) return false;
        if (_registration != 0) UnregisterHotKey(_hwnd, _registration);
        _registration = next;
        _shortcut = shortcut;
        return true;
    }

    internal bool Matches(ushort vk, uint modifiers) => _shortcut == ((modifiers << 16) | vk);

    internal static bool IsValid(uint modifiers, uint vk) =>
        modifiers is > 0 and <= 15 && (vk is >= 0x30 and <= 0x39 or >= 0x41 and <= 0x5A or >= 0x70 and <= 0x87) &&
        !(modifiers == 7 && (VirtualKey)vk is VirtualKey.M or VirtualKey.Q or VirtualKey.F or VirtualKey.O or VirtualKey.I);

    internal static uint ReadModifiers() =>
        (GetAsyncKeyState(0x12) < 0 ? 1u : 0) |
        (GetAsyncKeyState(0x11) < 0 ? 2u : 0) |
        (GetAsyncKeyState(0x10) < 0 ? 4u : 0) |
        (GetAsyncKeyState(0x5B) < 0 || GetAsyncKeyState(0x5C) < 0 ? 8u : 0);

    internal static string Format(uint modifiers, uint vk)
    {
        var keys = new List<string>(5);
        if ((modifiers & 2) != 0) keys.Add(LocalizationService.GetString("Set_BossKeyCtrl"));
        if ((modifiers & 1) != 0) keys.Add(LocalizationService.GetString("Set_BossKeyAlt"));
        if ((modifiers & 4) != 0) keys.Add(LocalizationService.GetString("Set_BossKeyShift"));
        if ((modifiers & 8) != 0) keys.Add(LocalizationService.GetString("Set_BossKeyWin"));
        keys.Add(vk is >= 0x30 and <= 0x39 ? ((char)vk).ToString() : ((VirtualKey)vk).ToString());
        return string.Join("+", keys);
    }

    internal static nint[] HideOtherWindows()
    {
        var windows = new List<nint>();
        EnumWindows((hwnd, _) =>
        {
            if (IsOwnWindow(hwnd) && IsWindowVisible(hwnd)) windows.Add(hwnd);
            return true;
        }, 0);
        foreach (nint hwnd in windows)
            if (IsOwnWindow(hwnd)) ShowWindow(hwnd, 0);
        return windows.ToArray();
    }

    internal static void RestoreOtherWindows(IEnumerable<nint> windows)
    {
        foreach (nint hwnd in windows)
            if (IsOwnWindow(hwnd)) ShowWindow(hwnd, 8);
    }

    private static bool IsOwnWindow(nint hwnd) =>
        GetWindowThreadProcessId(hwnd, out uint pid) != 0 && pid == (uint)Environment.ProcessId;

    private nint Dispatch(nint hwnd, uint message, nuint wParam, nint lParam, nuint id, nuint data)
    {
        if (message != HotkeyMessage || _registration == 0 || wParam != (nuint)_registration)
            return DefSubclassProc(hwnd, message, wParam, lParam);
        try { _toggle(); }
        catch (Exception ex) { App.Engine.Logging.Warn($"The boss key failed ({ex.GetType().Name})"); }
        return 0;
    }

    public void Dispose()
    {
        if (!_attached) return;
        if (_registration != 0) UnregisterHotKey(_hwnd, _registration);
        _registration = 0;
        _shortcut = 0;
        RemoveWindowSubclass(_hwnd, _subclass, FirstId);
        _attached = false;
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate nint WindowSubclass(nint hwnd, uint message, nuint wParam, nint lParam, nuint id, nuint data);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate bool WindowEnumerator(nint hwnd, nint state);

    [DllImport("comctl32.dll")]
    private static extern bool SetWindowSubclass(nint hwnd, WindowSubclass subclass, nuint id, nuint data);
    [DllImport("comctl32.dll")]
    private static extern bool RemoveWindowSubclass(nint hwnd, WindowSubclass subclass, nuint id);
    [DllImport("comctl32.dll")]
    private static extern nint DefSubclassProc(nint hwnd, uint message, nuint wParam, nint lParam);
    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint vk);
    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(nint hwnd, int id);
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")]
    private static extern bool EnumWindows(WindowEnumerator callback, nint state);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint hwnd, out uint processId);
    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")]
    private static extern bool ShowWindow(nint hwnd, int command);
}
