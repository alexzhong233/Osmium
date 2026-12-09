using Osmium.App.Services;
using Osmium.App.Views;

namespace Osmium.App;

public partial class App
{
    private volatile BossHotkey? _bossKey;
    private RemoteSessionWindow[]? _bossHiddenSessions;
    private RemoteSessionWindow? _bossForegroundSession;
    private bool _bossMainVisible;
    private nint[] _bossOtherWindows = [];

    private void InitializeBossKey(MainWindow main)
    {
        var settings = Engine.SettingsService.Settings;
        var hotkey = new BossHotkey(main, ToggleBossKey);
        _bossKey = hotkey;
        if (!hotkey.TryRegister(settings.BossKeyModifiers, settings.BossKeyVirtualKey))
            Engine.Logging.Warn("The boss key could not be registered");
        main.Closed += (_, _) =>
        {
            hotkey.Dispose();
            _bossKey = null;
        };
    }

    internal bool TrySetBossKey(uint modifiers, uint vk) => _bossKey?.TryRegister(modifiers, vk) == true;
    internal bool MatchesBossKey(ushort vk, uint modifiers) => _bossKey?.Matches(vk, modifiers) == true;

    internal void ToggleBossKey()
    {
        if (_bossHiddenSessions is { } hidden)
        {
            _bossHiddenSessions = null;
            if (_bossMainVisible) MainWindowInstance?.AppWindow.Show(false);
            foreach (var window in hidden) window.RestoreAfterBossKey();
            BossHotkey.RestoreOtherWindows(_bossOtherWindows);
            _bossOtherWindows = [];
            if (_bossForegroundSession is { IsClosed: false } foreground) foreground.ActivateAfterBossKey();
            else if (_bossMainVisible) MainWindowInstance?.Activate();
            _bossForegroundSession = null;
            return;
        }

        RemoteSessionWindow[] windows;
        lock (_remoteWindowsLock)
            windows = _remoteWindows.Values.Concat(_connectionWindows).ToArray();
        _bossForegroundSession = windows.FirstOrDefault(window => window.IsBossKeyForeground);
        _bossHiddenSessions = windows;
        _bossMainVisible = MainWindowInstance?.AppWindow.IsVisible == true;
        foreach (var window in windows) window.HideForBossKey();
        if (_bossMainVisible) MainWindowInstance?.AppWindow.Hide();
        _bossOtherWindows = BossHotkey.HideOtherWindows();
    }
}
