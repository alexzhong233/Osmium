using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Osmium.App.Services;
using Osmium.Core.Models;

namespace Osmium.App.Views;

public sealed partial class PeerDevicePage
{
    private bool _requestingRemoteUpdate;

    private static bool CanUpdatePeer(AccountDeviceDto? device) =>
        device is { IsOnline: true, SupportsRemoteUpdate: true } &&
        App.Engine.AccountService.IsLoggedIn && !App.Engine.AccountService.IsLocked &&
        device.DeviceId != App.Engine.SettingsService.Identity.DeviceId;

    private void UpdateRemoteUpdateMenu(AccountDeviceDto? device)
    {
        MenuRemoteUpdateItem.Visibility = FlyoutRemoteUpdate.Visibility =
            CanUpdatePeer(device) ? Visibility.Visible : Visibility.Collapsed;
        MenuRemoteUpdateItem.IsEnabled = FlyoutRemoteUpdate.IsEnabled = !_requestingRemoteUpdate;
    }

    private async void RemoteUpdate_Click(object sender, RoutedEventArgs e)
    {
        var account = App.Engine.AccountService;
        var device = account.FindPeerDevice(_targetDeviceId);
        var root = XamlRoot;
        if (_requestingRemoteUpdate || root == null || device == null || !CanUpdatePeer(device)) return;

        string userId = account.CurrentUserId;
        _requestingRemoteUpdate = true;
        UpdateRemoteUpdateMenu(device);
        try
        {
            var confirm = CreateRemoteUpdateDialog(root,
                LocalizationService.Format("Peer_RemoteUpdateConfirm", device.DeviceName));
            confirm.PrimaryButtonText = LocalizationService.GetString("Peer_RemoteUpdate");
            confirm.CloseButtonText = LocalizationService.GetString("Dialog_Cancel");
            if (await confirm.ShowAsync() != ContentDialogResult.Primary || account.CurrentUserId != userId ||
                XamlRoot != root || _targetDeviceId != device.DeviceId) return;

            var reply = await account.RequestDeviceUpdateAsync(device.DeviceId);
            string key = (reply.Ok ? reply.Data?.Status : null) switch
            {
                "started" => "Peer_RemoteUpdateStarted",
                "current" => "Peer_RemoteUpdateCurrent",
                "busy" => "Peer_RemoteUpdateBusy",
                "unavailable" => "Peer_RemoteUpdateUnavailable",
                "unconfirmed" => "Peer_RemoteUpdateUnconfirmed",
                _ => reply.HttpStatusCode == 0 ? "Peer_RemoteUpdateUnconfirmed" : "Peer_RemoteUpdateFailed"
            };
            if (XamlRoot == root && _targetDeviceId == device.DeviceId && account.CurrentUserId == userId)
            {
                await CreateRemoteUpdateDialog(root, LocalizationService.GetString(key)).ShowAsync();
            }
        }
        finally
        {
            _requestingRemoteUpdate = false;
            UpdateRemoteUpdateMenu(account.FindPeerDevice(_targetDeviceId));
        }
    }

    private ContentDialog CreateRemoteUpdateDialog(XamlRoot root, string message) => new()
    {
        XamlRoot = root,
        RequestedTheme = ActualTheme,
        Title = LocalizationService.GetString("Peer_RemoteUpdate"),
        Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, MaxWidth = 400 },
        CloseButtonText = LocalizationService.GetString("Assist_OkBtn"),
        DefaultButton = ContentDialogButton.Close
    };
}
