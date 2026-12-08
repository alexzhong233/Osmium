using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Osmium.Core.Interop;

namespace Osmium.Core.Services;

internal sealed partial class WindowsSleepPrevention : IDisposable
{
    private const uint Continuous = 0x80000000;
    private const uint SystemRequired = 0x00000001;
    private const uint NotifyCallback = 2;
    private const uint ResumeFromSleep = 0x0007;
    private const uint AutomaticResume = 0x0012;
    private const uint ReasonContextVersion = 0;
    private const uint SimpleReasonString = 1;
    private const int IdleResetIntervalMs = 10_000;
    private const int RequestRefreshIntervalMs = 60_000;

    private readonly object _stateLock = new();
    private readonly AutoResetEvent _changed = new(false);
    private readonly Thread _worker;
    private readonly string _reason;
    private readonly LoggingService _log;
    private readonly PowerNotificationCallback _powerNotification;
    private volatile bool _enabled;
    private volatile bool _disposed;
    private int _refreshRequested;

    public WindowsSleepPrevention(string reason, LoggingService log)
    {
        _reason = reason;
        _log = log;
        _powerNotification = OnPowerNotification;
        _worker = new Thread(Run)
        {
            IsBackground = true,
            Name = "OsmiumSleepPrevention"
        };
        _worker.Start();
    }

    public void SetEnabled(bool enabled)
    {
        lock (_stateLock)
        {
            if (_disposed || _enabled == enabled) return;
            _enabled = enabled;
            Interlocked.Exchange(ref _refreshRequested, 1);
            _changed.Set();
        }
    }

    private uint OnPowerNotification(nint context, uint type, nint setting)
    {
        if (type is ResumeFromSleep or AutomaticResume)
        {
            lock (_stateLock)
            {
                if (!_disposed && _enabled)
                {
                    Interlocked.Exchange(ref _refreshRequested, 1);
                    _changed.Set();
                }
            }
        }
        return 0;
    }

    private void Run()
    {
        nint registration = 0;
        PowerRequests requests = default;
        bool threadRequestHeld = false;
        bool requestsAvailable = false;
        bool? allLayersAvailable = null;
        long nextRefreshMs = 0;
        byte lastPowerSource = byte.MaxValue;

        try
        {
            var callback = new PowerNotificationSubscription
            {
                Callback = Marshal.GetFunctionPointerForDelegate(_powerNotification)
            };
            uint registrationError = PowerRegisterSuspendResumeNotification(NotifyCallback, in callback, out registration);
            if (registrationError != 0)
            {
                registration = 0;
                _log.Warn($"Sleep prevention could not register for resume events ({registrationError})");
            }

            while (!_disposed)
            {
                if (!_enabled)
                {
                    requests.Dispose();
                    requests = default;
                    if (threadRequestHeld) SetThreadExecutionState(Continuous);
                    threadRequestHeld = false;
                    if (allLayersAvailable.HasValue) _log.Info("Sleep prevention requests released");
                    allLayersAvailable = null;
                    nextRefreshMs = 0;
                    _changed.WaitOne();
                    continue;
                }

                bool threadRequest = SetThreadExecutionState(Continuous | SystemRequired) != 0;
                threadRequestHeld |= threadRequest;
                bool idleReset = SetThreadExecutionState(SystemRequired) != 0;
                bool refresh = Interlocked.Exchange(ref _refreshRequested, 0) != 0;
                byte powerSource = WindowsPowerStatus.TryRead(out var status) ? status.AcLineStatus : WindowsPowerStatus.Unknown;
                long nowMs = Environment.TickCount64;
                if (refresh || powerSource != lastPowerSource || nowMs >= nextRefreshMs)
                {
                    var newRequests = CreateRequests();
                    requestsAvailable = newRequests.HasBoth;
                    if (newRequests.IsActive)
                    {
                        requests.Dispose();
                        requests = newRequests;
                    }
                    lastPowerSource = powerSource;
                    nextRefreshMs = nowMs + (newRequests.HasBoth ? RequestRefreshIntervalMs : IdleResetIntervalMs);
                }

                bool available = requestsAvailable && threadRequest && idleReset;
                if (allLayersAvailable != available)
                {
                    if (!available)
                        _log.Warn($"Sleep prevention partially unavailable (powerRequests={requestsAvailable}, thread={threadRequest}, idle={idleReset})");
                    else
                        _log.Info("Sleep prevention requests active");
                    allLayersAvailable = available;
                }

                _changed.WaitOne(IdleResetIntervalMs);
            }
        }
        catch (Exception ex)
        {
            _log.Warn($"Sleep prevention worker stopped: {ex.Message}");
        }
        finally
        {
            requests.Dispose();
            if (threadRequestHeld) SetThreadExecutionState(Continuous);
            if (registration != 0) PowerUnregisterSuspendResumeNotification(registration);
            GC.KeepAlive(_powerNotification);
        }
    }

    private unsafe PowerRequests CreateRequests()
    {
        SafeFileHandle handle;
        fixed (char* reason = _reason)
        {
            var context = new PowerRequestContext
            {
                Version = ReasonContextVersion,
                Flags = SimpleReasonString,
                Reason = new PowerRequestReason { Simple = (nint)reason }
            };
            handle = PowerCreateRequest(in context);
        }

        if (!handle.IsInvalid)
        {
            bool system = PowerSetRequest(handle, PowerRequestType.System);
            bool execution = PowerSetRequest(handle, PowerRequestType.Execution);
            if (system || execution) return new PowerRequests(handle, system, execution);
        }

        handle.Dispose();
        return default;
    }

    public void Dispose()
    {
        lock (_stateLock)
        {
            if (_disposed) return;
            _disposed = true;
            _changed.Set();
        }
        _worker.Join();
        _changed.Dispose();
    }

    private readonly record struct PowerRequests(SafeFileHandle? Handle, bool System, bool Execution) : IDisposable
    {
        public bool IsActive => System || Execution;
        public bool HasBoth => System && Execution;

        public void Dispose()
        {
            if (Handle is not { } handle) return;
            if (Execution) PowerClearRequest(handle, PowerRequestType.Execution);
            if (System) PowerClearRequest(handle, PowerRequestType.System);
            handle.Dispose();
        }
    }

    private enum PowerRequestType
    {
        System = 1,
        Execution = 3
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerRequestContext
    {
        public uint Version;
        public uint Flags;
        public PowerRequestReason Reason;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct PowerRequestReason
    {
        [FieldOffset(0)] public nint Simple;
        [FieldOffset(0)] public DetailedPowerRequestReason Detailed;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DetailedPowerRequestReason
    {
        public nint ResourceModule;
        public uint ResourceId;
        public uint StringCount;
        public nint ReasonStrings;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerNotificationSubscription
    {
        public nint Callback;
        public nint Context;
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate uint PowerNotificationCallback(nint context, uint type, nint setting);

    [LibraryImport("kernel32.dll")]
    private static partial SafeFileHandle PowerCreateRequest(in PowerRequestContext context);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PowerSetRequest(SafeFileHandle handle, PowerRequestType type);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PowerClearRequest(SafeFileHandle handle, PowerRequestType type);

    [LibraryImport("kernel32.dll")]
    private static partial uint SetThreadExecutionState(uint flags);

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerRegisterSuspendResumeNotification(
        uint flags, in PowerNotificationSubscription recipient, out nint registration);

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerUnregisterSuspendResumeNotification(nint registration);
}
