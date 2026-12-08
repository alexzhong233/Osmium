using System.Runtime.InteropServices;

namespace Osmium.Core.Interop;

[StructLayout(LayoutKind.Sequential)]
internal partial struct WindowsPowerStatus
{
    public const byte OnBattery = 0;
    public const byte PluggedIn = 1;
    public const byte Unknown = byte.MaxValue;

    public byte AcLineStatus;
    public byte BatteryFlag;
    public byte BatteryLifePercent;
    public byte SystemStatusFlag;
    public uint BatteryLifeTime;
    public uint BatteryFullLifeTime;

    public readonly bool EnergySaverActive => SystemStatusFlag == 1;

    [LibraryImport("kernel32.dll", EntryPoint = "GetSystemPowerStatus")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool TryRead(out WindowsPowerStatus status);
}
