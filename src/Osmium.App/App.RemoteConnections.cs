using Microsoft.UI.Xaml;
using Osmium.App.Services;
using Osmium.App.Views;
using Osmium.Core.Network;

namespace Osmium.App;

public partial class App
{
    internal async Task RunRemoteConnectionAsync(string targetName,
        Func<ClientConnectUiSink, CancellationToken, Task<(bool Success, string Message)>> connect,
        string? heading = null, string? initialStage = null, CancellationToken cancellation = default)
    {
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        var token = lifetime.Token;
        if (token.IsCancellationRequested) return;

        var window = new RemoteSessionWindow(targetName, heading, initialStage);
        lock (_remoteWindowsLock) _connectionWindows.Add(window);

        void CancelPendingConnection(object sender, WindowEventArgs args)
        {
            if (!window.HasAttachedSession && !token.IsCancellationRequested) lifetime.Cancel();
        }

        window.Closed += CancelPendingConnection;
        window.Closed += (_, _) =>
        {
            lock (_remoteWindowsLock)
            {
                if (!_connectionWindows.Remove(window)) return;
            }
            TryExecutePendingRestartIfIdle();
            TryShowUpdateAnnouncement();
        };

        using var cancelRegistration = token.Register(() => window.DispatcherQueue.TryEnqueue(() =>
        {
            if (!window.IsClosed && !window.HasAttachedSession) window.Close();
        }));

        bool shown = false;
        try
        {
            window.Activate();
            shown = true;
            var sink = new ClientConnectUiSink
            {
                Stage = window.ReportConnectionStage,
                LaunchSessionAsync = args => LaunchRemoteSessionWindowAsync(args, window, token)
            };
            var (success, message) = await connect(sink, token);
            if (token.IsCancellationRequested || window.IsClosed) return;
            if (success && window.HasAttachedSession) window.Close();
            else window.ShowConnectionFailure(string.IsNullOrWhiteSpace(message)
                ? LocalizationService.GetString("Conn_SessionEnded")
                : message);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            if (!shown)
            {
                TryCloseRemoteWindow(window);
                throw;
            }

            Engine.Logging.Error($"Remote connection window failed: {ex}");
            if (!token.IsCancellationRequested)
                window.ShowConnectionFailure(LocalizationService.GetString("Session_PipelineInitFailed"));
        }
        finally
        {
            window.Closed -= CancelPendingConnection;
            if (token.IsCancellationRequested && !window.IsClosed && !window.HasAttachedSession)
                TryCloseRemoteWindow(window);
        }
    }

    private Task LaunchRemoteSessionWindowAsync(RemoteSessionLaunchArgs launchArgs) =>
        LaunchRemoteSessionWindowAsync(launchArgs, null, CancellationToken.None);

    private Task LaunchRemoteSessionWindowAsync(RemoteSessionLaunchArgs launchArgs,
        RemoteSessionWindow? connectingWindow, CancellationToken cancellation)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var queue = connectingWindow?.DispatcherQueue ?? MainWindowInstance?.DispatcherQueue;
        if (queue == null || !queue.TryEnqueue(() =>
        {
            RemoteSessionWindow? window = connectingWindow;
            try
            {
                if (cancellation.IsCancellationRequested || window?.IsClosed == true)
                {
                    completion.TrySetCanceled();
                    return;
                }
                if (!Engine.Coordinator.CanLaunchClientSession(launchArgs.SessionId))
                {
                    completion.TrySetResult();
                    return;
                }

                RemoteSessionWindow? replaced;
                lock (_remoteWindowsLock) _remoteWindows.Remove(launchArgs.SessionId, out replaced);
                if (replaced != null) TryCloseRemoteWindow(replaced);

                if (window == null)
                    window = new RemoteSessionWindow(launchArgs);
                else
                    window.AttachSession(launchArgs);
                if (window.IsClosed)
                {
                    completion.TrySetResult();
                    return;
                }

                var attachedWindow = window;
                lock (_remoteWindowsLock)
                {
                    _connectionWindows.Remove(attachedWindow);
                    _remoteWindows[launchArgs.SessionId] = attachedWindow;
                }
                attachedWindow.Closed += (_, _) =>
                {
                    lock (_remoteWindowsLock)
                    {
                        if (_remoteWindows.TryGetValue(launchArgs.SessionId, out var current) &&
                            ReferenceEquals(current, attachedWindow))
                            _remoteWindows.Remove(launchArgs.SessionId);
                    }

                    completion.TrySetResult();
                    TryExecutePendingRestartIfIdle();
                    TryShowUpdateAnnouncement();
                };

                if (!Engine.Coordinator.CanLaunchClientSession(launchArgs.SessionId) || cancellation.IsCancellationRequested)
                    attachedWindow.Close();
                else if (connectingWindow == null)
                    attachedWindow.Activate();
            }
            catch (Exception ex)
            {
                completion.TrySetException(ex);
                if (window is { HasAttachedSession: true, IsClosed: false }) TryCloseRemoteWindow(window);
            }
        }))
        {
            completion.TrySetException(new InvalidOperationException("Remote UI DispatcherQueue unavailable"));
        }

        return completion.Task;
    }

    private static void TryCloseRemoteWindow(RemoteSessionWindow window)
    {
        try
        {
            window.Close();
        }
        catch (Exception ex)
        {
            Engine.Logging.Warn($"Failed to close remote window: {ex.Message}");
        }
    }
}
