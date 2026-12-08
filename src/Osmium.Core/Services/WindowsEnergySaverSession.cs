using System.Runtime.InteropServices;
using System.Text.Json;
using Osmium.Core.Helpers;
using Osmium.Core.Interop;

namespace Osmium.Core.Services;

internal sealed partial class WindowsEnergySaverSession : IDisposable
{
    private static readonly ulong EnergySaverOverride = 0x41C6013DA3BC3075;
    private const int SystemBootEnvironmentInformation = 90;
    private const int PowerStatusIntervalMs = 2_000;
    private const string RestoreFileName = "energy-saver-restore.json";

    private readonly object _lock = new();
    private readonly LoggingService _log;
    private readonly string _restorePath;
    private readonly Guid _bootId;
    private readonly Timer _powerMonitor;
    private OverrideState _lastOverride;
    private RestorePoint? _restorePoint;
    private byte _lastPowerSource;
    private bool _retriedWhileActive;
    private bool _disposed;

    private WindowsEnergySaverSession(string restorePath, Guid bootId, OverrideState current, RestorePoint? restorePoint,
        byte powerSource, LoggingService log)
    {
        _restorePath = restorePath;
        _bootId = bootId;
        _lastOverride = current;
        _restorePoint = restorePoint;
        _lastPowerSource = powerSource;
        _log = log;
        _powerMonitor = new Timer(CheckPowerStatus, null, Timeout.Infinite, Timeout.Infinite);
        _powerMonitor.Change(PowerStatusIntervalMs, PowerStatusIntervalMs);
    }

    public static WindowsEnergySaverSession? TryStart(string dataDirectory, LoggingService log)
    {
        string path = Path.Combine(dataDirectory, RestoreFileName);
        try
        {
            if (!TryRestore(path, log) || !TryReadBootId(log, out var bootId) || !TryReadOverride(log, out var previous))
                return null;

            bool hasPowerStatus = WindowsPowerStatus.TryRead(out var powerStatus);
            byte powerSource = hasPowerStatus ? powerStatus.AcLineStatus : WindowsPowerStatus.Unknown;
            RestorePoint? restorePoint = null;
            var current = previous;
            if (previous.Mode != SaverMode.Off || (hasPowerStatus && powerStatus.EnergySaverActive))
            {
                var previousMode = previous.Mode == SaverMode.Off && UsesModernEnergySaver
                    ? SaverMode.Automatic
                    : previous.Mode;
                restorePoint = TryDisable(path, bootId, previousMode, previous.Stamp, null, log);
                if (restorePoint is null) return null;
                current = new OverrideState(SaverMode.Off, restorePoint.Stamp);
                log.Info("Windows energy saver override applied for the host session");
            }

            return new WindowsEnergySaverSession(path, bootId, current, restorePoint, powerSource, log);
        }
        catch (Exception ex) when (IsPowerStateException(ex))
        {
            log.Warn($"Could not start the Windows energy saver override: {ex.Message}");
            return null;
        }
    }

    public static void RestorePending(string dataDirectory, LoggingService log) =>
        Restore(Path.Combine(dataDirectory, RestoreFileName), log);

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            _powerMonitor.Dispose();
            if (_restorePoint is not null) Restore(_restorePath, _log);
        }
    }

    private void CheckPowerStatus(object? state)
    {
        lock (_lock)
        {
            if (_disposed || !WindowsPowerStatus.TryRead(out var powerStatus)) return;

            bool switchedToBattery = powerStatus.AcLineStatus == WindowsPowerStatus.OnBattery &&
                                     _lastPowerSource == WindowsPowerStatus.PluggedIn;
            if (powerStatus.AcLineStatus != WindowsPowerStatus.Unknown)
                _lastPowerSource = powerStatus.AcLineStatus;

            bool saverActivated = powerStatus.EnergySaverActive && !_retriedWhileActive;
            _retriedWhileActive = powerStatus.EnergySaverActive;
            if (!saverActivated && !(switchedToBattery && UsesModernEnergySaver)) return;

            try
            {
                if (!TryReadOverride(_log, out var current)) return;
                if (current != _lastOverride)
                {
                    _powerMonitor.Change(Timeout.Infinite, Timeout.Infinite);
                    return;
                }

                var previousMode = _restorePoint?.Mode ?? (UsesModernEnergySaver ? SaverMode.Automatic : current.Mode);
                var next = TryDisable(_restorePath, _bootId, previousMode, current.Stamp, _restorePoint, _log);
                if (next is null) return;
                _restorePoint = next;
                _lastOverride = new OverrideState(SaverMode.Off, next.Stamp);
            }
            catch (Exception ex) when (IsPowerStateException(ex))
            {
                _log.Warn($"Could not refresh the Windows energy saver override: {ex.Message}");
            }
        }
    }

    private static RestorePoint? TryDisable(string path, Guid bootId, SaverMode previousMode, uint currentStamp,
        RestorePoint? previousPoint, LoggingService log)
    {
        uint nextStamp = currentStamp == uint.MaxValue ? 1 : currentStamp + 1;
        var next = new RestorePoint(bootId, previousMode, nextStamp, previousPoint?.Stamp);
        SaveRestorePoint(path, next);
        if (TryWriteOverride(SaverMode.Off, currentStamp, log)) return next with { PriorStamp = null };

        if (previousPoint is null) File.Delete(path);
        else SaveRestorePoint(path, previousPoint);
        return null;
    }

    private static void Restore(string path, LoggingService log)
    {
        try
        {
            TryRestore(path, log);
        }
        catch (Exception ex) when (IsPowerStateException(ex))
        {
            log.Warn($"Could not restore the Windows energy saver setting: {ex.Message}");
        }
    }

    private static bool TryRestore(string path, LoggingService log)
    {
        if (!File.Exists(path)) return true;

        var saved = JsonSerializer.Deserialize<RestorePoint>(File.ReadAllBytes(path));
        if (saved is not null && IsKnownMode(saved.Mode))
        {
            if (!TryReadBootId(log, out var bootId)) return false;
            if (saved.BootId == bootId)
            {
                if (!TryReadOverride(log, out var current)) return false;
                if (saved.Owns(current))
                {
                    if (!TryWriteOverride(saved.Mode, current.Stamp, log)) return false;
                    log.Info("Windows energy saver setting restored");
                }
            }
        }

        File.Delete(path);
        return true;
    }

    private static void SaveRestorePoint(string path, RestorePoint restorePoint) =>
        DpapiStorageHelper.WriteBytesAtomic(path, JsonSerializer.SerializeToUtf8Bytes(restorePoint));

    private static bool TryReadOverride(LoggingService log, out OverrideState current)
    {
        uint size = sizeof(uint);
        int status = NtQueryWnfStateData(in EnergySaverOverride, 0, 0, out uint stamp, out var mode, ref size);
        if (status >= 0 && (size == 0 || (size == sizeof(uint) && IsKnownMode(mode))))
        {
            current = new OverrideState(size == 0 ? SaverMode.Automatic : mode, stamp);
            return true;
        }

        current = default;
        log.Warn($"Could not read the Windows energy saver override (status=0x{status:X8}, size={size})");
        return false;
    }

    private static bool TryWriteOverride(SaverMode mode, uint expectedStamp, LoggingService log)
    {
        int status = NtUpdateWnfStateData(in EnergySaverOverride, in mode, sizeof(uint), 0, 0, expectedStamp, 1);
        if (status >= 0) return true;

        log.Warn($"Could not update the Windows energy saver override (status=0x{status:X8})");
        return false;
    }

    private static bool TryReadBootId(LoggingService log, out Guid bootId)
    {
        int status = NtQuerySystemInformation(SystemBootEnvironmentInformation, out var boot,
            (uint)Marshal.SizeOf<BootEnvironmentInformation>(), out _);
        bootId = boot.BootId;
        if (status >= 0 && bootId != Guid.Empty) return true;

        log.Warn($"Could not identify the Windows boot for energy saver restoration (status=0x{status:X8})");
        return false;
    }

    private static bool IsKnownMode(SaverMode mode) => mode is SaverMode.Off or SaverMode.On or SaverMode.Automatic;

    private static bool UsesModernEnergySaver => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 26100);

    private static bool IsPowerStateException(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or JsonException or EntryPointNotFoundException or DllNotFoundException;

    private enum SaverMode : uint
    {
        Off = 0,
        On = 1,
        Automatic = 2
    }

    private readonly record struct OverrideState(SaverMode Mode, uint Stamp);

    private sealed record RestorePoint(Guid BootId, SaverMode Mode, uint Stamp, uint? PriorStamp)
    {
        public bool Owns(OverrideState current) => current.Mode == SaverMode.Off &&
                                                 (current.Stamp == Stamp || current.Stamp == PriorStamp);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BootEnvironmentInformation
    {
        public Guid BootId;
        public uint FirmwareType;
        public ulong BootFlags;
    }

    [LibraryImport("ntdll.dll")]
    private static partial int NtQueryWnfStateData(in ulong stateName, nint typeId, nint scope,
        out uint changeStamp, out SaverMode value, ref uint bufferSize);

    [LibraryImport("ntdll.dll")]
    private static partial int NtUpdateWnfStateData(in ulong stateName, in SaverMode value, uint length,
        nint typeId, nint scope, uint matchingChangeStamp, uint checkStamp);

    [LibraryImport("ntdll.dll")]
    private static partial int NtQuerySystemInformation(int informationClass, out BootEnvironmentInformation information,
        uint informationLength, out uint returnLength);
}
