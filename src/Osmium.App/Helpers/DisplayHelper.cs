using System.Text.RegularExpressions;
using Osmium.App.Services;
using Osmium.Core.Interop;
using Windows.Win32;
using Windows.Win32.Devices.Display;
using Windows.Win32.Foundation;

namespace Osmium.App.Helpers;

public static partial class DisplayHelper
{

    [GeneratedRegex(@"(\\\\\.\\DISPLAY\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex GdiDeviceRegex();

    public static unsafe IReadOnlyDictionary<string, string> GetFriendlyMonitorNamesByGdiDevice()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            if (PInvoke.GetDisplayConfigBufferSizes(QUERY_DISPLAY_CONFIG_FLAGS.QDC_ONLY_ACTIVE_PATHS,
                    out uint pathCount, out uint modeCount) != WIN32_ERROR.ERROR_SUCCESS ||
                pathCount == 0 || modeCount == 0)
            {
                return map;
            }

            var paths = new DISPLAYCONFIG_PATH_INFO[pathCount];
            var modes = new DISPLAYCONFIG_MODE_INFO[modeCount];
            fixed (DISPLAYCONFIG_PATH_INFO* pathBuffer = paths)
            fixed (DISPLAYCONFIG_MODE_INFO* modeBuffer = modes)
            {
                if (PInvoke.QueryDisplayConfig(QUERY_DISPLAY_CONFIG_FLAGS.QDC_ONLY_ACTIVE_PATHS,
                        &pathCount, pathBuffer, &modeCount, modeBuffer, null) != WIN32_ERROR.ERROR_SUCCESS)
                {
                    return map;
                }
            }

            for (int i = 0; i < pathCount; i++)
            {
                var path = paths[i];
                var source = new DISPLAYCONFIG_SOURCE_DEVICE_NAME
                {
                    header = new DISPLAYCONFIG_DEVICE_INFO_HEADER
                    {
                        type = DISPLAYCONFIG_DEVICE_INFO_TYPE.DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME,
                        size = (uint)sizeof(DISPLAYCONFIG_SOURCE_DEVICE_NAME),
                        adapterId = path.sourceInfo.adapterId,
                        id = path.sourceInfo.id
                    }
                };
                if (PInvoke.DisplayConfigGetDeviceInfo(&source.header) != 0)
                {
                    continue;
                }

                string deviceName = source.viewGdiDeviceName.ToString();
                if (string.IsNullOrWhiteSpace(deviceName))
                {
                    continue;
                }

                var target = new DISPLAYCONFIG_TARGET_DEVICE_NAME
                {
                    header = new DISPLAYCONFIG_DEVICE_INFO_HEADER
                    {
                        type = DISPLAYCONFIG_DEVICE_INFO_TYPE.DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME,
                        size = (uint)sizeof(DISPLAYCONFIG_TARGET_DEVICE_NAME),
                        adapterId = path.targetInfo.adapterId,
                        id = path.targetInfo.id
                    }
                };
                if (PInvoke.DisplayConfigGetDeviceInfo(&target.header) != 0)
                {
                    continue;
                }

                string friendly = target.monitorFriendlyDeviceName.ToString().Trim();
                if (friendly.Length == 0)
                {
                    continue;
                }

                if (friendly.Contains("Generic", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                map[deviceName.Trim()] = friendly;
            }
        }
        catch
        {
        }

        return map;
    }

    public static string FormatDisplayOption(
        OsmiumDisplayInfo display,
        IReadOnlyDictionary<string, string> friendlyMap)
    {
        string? friendlyName = null;
        if (!string.IsNullOrWhiteSpace(display.Name))
        {
            var m = GdiDeviceRegex().Match(display.Name);
            if (m.Success)
            {
                friendlyMap.TryGetValue(m.Groups[1].Value, out friendlyName);
            }
            else if (friendlyMap.TryGetValue(display.Name.Trim(), out var direct))
            {
                friendlyName = direct;
            }
        }

        string primarySuffix = display.IsPrimary != 0
            ? LocalizationService.GetString("Host_PrimaryTag")
            : string.Empty;

        int number = display.Index + 1;
        if (!string.IsNullOrWhiteSpace(friendlyName))
        {
            return LocalizationService.Format(
                "Host_DisplayItemNamedFmt",
                number,
                friendlyName,
                display.Width,
                display.Height,
                display.RefreshRate,
                primarySuffix);
        }

        return LocalizationService.Format(
            "Host_DisplayItemSimpleFmt",
            number,
            display.Width,
            display.Height,
            display.RefreshRate,
            primarySuffix);
    }
}