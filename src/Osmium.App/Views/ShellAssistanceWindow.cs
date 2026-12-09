using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Osmium.App.Helpers;
using Osmium.App.Services;
using Osmium.Core.Models;
using Osmium.Core.Network;

namespace Osmium.App.Views;

internal sealed partial class ShellAssistanceWindow : Window
{
    private readonly string _deviceId;
    private readonly PortMappingClient _mapping;
    private readonly CancellationTokenSource _stop = new();
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16, 6, 16, 9) };
    private RemoteShellSession? _shell;

    internal ShellAssistanceWindow(PortMappingClient mapping, string deviceId)
    {
        _mapping = mapping;
        _deviceId = DeviceIdentity.FormatDeviceId(deviceId);
        Title = LocalizationService.Format("Shell_WindowTitleFmt", _deviceId);
        _status.Text = LocalizationService.GetString("Shell_WaitingForApproval");

        var caption = new Grid { Height = 38, Padding = new Thickness(16, 0, 140, 0) };
        caption.Children.Add(new TextBlock
        {
            Text = Title,
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.Children.Add(caption);
        Grid.SetRow(_web, 1);
        root.Children.Add(_web);
        Grid.SetRow(_status, 2);
        root.Children.Add(_status);
        root.RequestedTheme = App.Engine.SettingsService.Settings.UiTheme switch
        {
            AppThemePreference.Light => ElementTheme.Light,
            AppThemePreference.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default
        };
        Content = root;

        try { SystemBackdrop = new MicaBackdrop(); }
        catch { root.Background = (Brush)Application.Current.Resources["ApplicationPageBackgroundThemeBrush"]; }
        ImmersiveWindowHelper.SetCustomTitleBar(this, caption);
        if (!ExtendsContentIntoTitleBar) caption.Visibility = Visibility.Collapsed;
        ImmersiveWindowHelper.ApplyImmersiveFrame(this, root.ActualTheme == ElementTheme.Dark);
        root.ActualThemeChanged += (_, _) =>
            ImmersiveWindowHelper.ApplyImmersiveFrame(this, root.ActualTheme == ElementTheme.Dark);
        Activated += (_, _) => ImmersiveWindowHelper.SyncContentBridges(this);
        SizeChanged += (_, _) => ImmersiveWindowHelper.SyncContentBridges(this);
        WindowManagerHelper.ResizeWithDpi(AppWindow, this, 880, 680);
        WindowManagerHelper.CenterWindowOnScreen(AppWindow);

        root.Loaded += StartWhenLoaded;
        Closed += (_, _) =>
        {
            _stop.Cancel();
            StopSession();
            _web.Close();
        };
    }

    private async void StartWhenLoaded(object sender, RoutedEventArgs args)
    {
        if (sender is FrameworkElement element) element.Loaded -= StartWhenLoaded;
        try
        {
            await PrepareTerminalAsync();
            var (shell, error) = await _mapping.StartTerminalAsync(_stop.Token);
            if (shell == null)
            {
                if (!_stop.IsCancellationRequested) _status.Text = PortMappingMessages.GetError(error);
                return;
            }
            if (_stop.IsCancellationRequested)
            {
                shell.Dispose();
                return;
            }
            _shell = shell;
            _status.Text = LocalizationService.Format("Shell_ConnectedFmt", _deviceId);
            Enqueue((null, _columns, _rows));
            _ = Task.Run(() => ReadOutputAsync(shell));
            _ = Task.Run(() => WriteInputAsync(shell));
        }
        catch (Exception) when (_stop.IsCancellationRequested) { }
        catch
        {
            StopSession();
            _status.Text = LocalizationService.GetString("Shell_ConnectionFailed");
        }
    }

    private void StopSession()
    {
        Interlocked.Exchange(ref _shell, null)?.Dispose();
        _input.Writer.TryComplete();
        _rendered?.TrySetCanceled();
    }
}
