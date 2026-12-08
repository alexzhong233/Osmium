using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Osmium.App.Services;
using Osmium.Core.Models;
using Windows.System;

namespace Osmium.App.Views;

public sealed partial class RemoteConnectPage : Page
{
    private void RecentSessionsGrid_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (!CanInitiateRemote) return;
        if (e.ClickedItem is RecentSessionRecord rec)
        {
            TargetDeviceIdBox.Text = rec.FormattedId;
            TargetAccessCodeBox.Focus(FocusState.Programmatic);
        }
    }

    private void RecentSessionMenu_Opening(object sender, object e)
    {
        if (sender is MenuFlyout flyout && flyout.Items[0] is MenuFlyoutItem item)
            item.Text = LocalizationService.GetString("Assist_RecentRemark");
    }

    private async void EditRecentRemark_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem { Tag: RecentSessionRecord entry }) return;
        var nameBox = new TextBox
        {
            PlaceholderText = string.IsNullOrWhiteSpace(entry.Alias) ? entry.FormattedId : entry.Alias,
            Text = entry.Remark ?? string.Empty,
            MaxLength = Osmium.App.Helpers.DeviceRenameDialogHelper.MaxCustomNameLength
        };
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
            Title = LocalizationService.GetString("Assist_RecentRemark"),
            Content = nameBox,
            PrimaryButtonText = LocalizationService.GetString("Acc_SaveBtn"),
            CloseButtonText = LocalizationService.GetString("Dialog_Cancel"),
            DefaultButton = ContentDialogButton.Primary
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        string remark = nameBox.Text.Trim();
        App.Engine.SettingsService.SetRecentSessionRemark(entry.DeviceId, remark.Length > 0 ? remark : null);
        RefreshRecentSessions();
    }

    private void RemoveRecentItem_Click(object sender, RoutedEventArgs e)
    {
        if (App.Engine.Coordinator.IsHostStreaming) return;
        if (sender is Button btn && btn.Tag is string deviceId)
        {
            App.Engine.SettingsService.RemoveRecentSession(deviceId);
            RefreshRecentSessions();
        }
    }

    private void ClearHistory_Click(object sender, RoutedEventArgs e)
    {
        if (App.Engine.Coordinator.IsHostStreaming) return;
        App.Engine.SettingsService.ClearRecentSessions();
        RefreshRecentSessions();
    }

    private void ConnectInput_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter &&
            CanInitiateRemote &&
            App.Engine.Coordinator.RemainingConnectCooldownMs <= 0)
        {
            _ = StartConnectAsync();
        }
    }

    private void ConnectButton_Click(object sender, RoutedEventArgs e)
        => _ = StartConnectAsync();

    private async Task StartConnectAsync()
    {
        if (_isConnecting || App.Engine.Coordinator.RemainingConnectCooldownMs > 0)
        {
            UpdateConnectButtonState();
            return;
        }

        if (!CanInitiateRemote || App.Engine.AccountService.IsLocked)
        {
            if (XamlRoot != null)
            {
                var authDlg = new ContentDialog
                {
                    XamlRoot = XamlRoot,
                    RequestedTheme = ActualTheme,
                    Title = LocalizationService.GetString("Assist_ErrorTitle"),
                    Content = new TextBlock
                    {
                        Text = LocalizationService.GetString("Conn_AccountRequired"),
                        FontSize = 13,
                        TextWrapping = TextWrapping.Wrap,
                        MaxWidth = 420
                    },
                    PrimaryButtonText = LocalizationService.GetString("Nav_Account"),
                    CloseButtonText = LocalizationService.GetString("Dialog_Cancel"),
                    DefaultButton = ContentDialogButton.Primary
                };
                if (await authDlg.ShowAsync() == ContentDialogResult.Primary)
                {
                    App.MainWindowInstance?.NavigateToAccount();
                }
            }

            return;
        }

        _isConnecting = true;
        ConnectButton.IsEnabled = false;

        try
        {
            if (App.CurrentApp is not { } app) return;

            string targetId = TargetDeviceIdBox.Text;
            string code = TargetAccessCodeBox.Password;
            string targetLabel = DeviceIdentity.FormatDeviceId(DeviceIdentity.NormalizeDeviceId(targetId));
            await app.RunRemoteConnectionAsync(
                string.IsNullOrEmpty(targetLabel) ? targetId.Trim() : targetLabel,
                (ui, token) => App.Engine.Coordinator.ConnectToRemoteAsync(targetId, code, token, uiSink: ui));
            RefreshRecentSessions();
        }
        catch (Exception ex)
        {
            await ShowErrorDialogAsync(ex.Message);
        }
        finally
        {
            _isConnecting = false;
            UpdateConnectButtonState();
            ClientLiveStatsCard.Visibility = Visibility.Collapsed;
        }
    }

    private async Task ShowErrorDialogAsync(string message)
    {
        if (XamlRoot == null) return;
        var errorText = new TextBlock
        {
            Text = message,
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true,
            MinWidth = 300,
            MaxWidth = 420
        };
        var errDlg = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
            Title = LocalizationService.GetString("Assist_ErrorTitle"),
            Content = new ScrollViewer
            {
                MaxHeight = 260,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = errorText
            },
            CloseButtonText = LocalizationService.GetString("Assist_OkBtn"),
            DefaultButton = ContentDialogButton.Close
        };
        await errDlg.ShowAsync();
    }
}
