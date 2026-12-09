using WinRT.Interop;

namespace Osmium.App.Views;

public sealed partial class RemoteSessionWindow
{
    private bool _hiddenByBossKey;
    private bool _bossViewerVisible;
    private bool _bossShellVisible;
    private bool _bossShellWasForeground;

    internal bool IsBossKeyForeground =>
        IsSessionWindowForeground(out _) || IsShellWindowForeground();

    private bool IsShellWindowForeground() =>
        _shellAssistance is { } shell && GetForegroundWindow() == WindowNative.GetWindowHandle(shell);

    internal void HideForBossKey()
    {
        if (_isClosed) return;
        _bossViewerVisible = AppWindow.IsVisible;
        _bossShellVisible = _shellAssistance?.AppWindow.IsVisible == true;
        _bossShellWasForeground = IsShellWindowForeground();
        _hiddenByBossKey = true;
        if (HasAttachedSession)
        {
            ApplyOutputVolume();
            ReleaseHeldRemoteInput(includeKeys: true);
            ReleaseCursorCapture(manualPause: false);
            StopSessionKeyboardCapture();
        }
        if (_bossShellVisible) _shellAssistance?.AppWindow.Hide();
        if (_bossViewerVisible) AppWindow.Hide();
    }

    internal void RestoreAfterBossKey()
    {
        if (_isClosed || !_hiddenByBossKey) return;
        _hiddenByBossKey = false;
        if (_bossViewerVisible) AppWindow.Show(false);
        if (_bossShellVisible) _shellAssistance?.AppWindow.Show(false);
        if (HasAttachedSession)
        {
            ApplyOutputVolume();
            if (_firstVideoFrameSeen) ApplyInitialSessionPlacement();
        }
    }

    internal void ActivateAfterBossKey()
    {
        if (_bossShellWasForeground && _shellAssistance is { } shell) shell.Activate();
        else if (_bossViewerVisible) Activate();
    }
}
