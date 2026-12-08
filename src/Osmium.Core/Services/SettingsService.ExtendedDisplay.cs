using System.Text.Json;
using Osmium.Core.Helpers;
using Osmium.Core.Interop;
using Osmium.Core.Models;

namespace Osmium.Core.Services;

public sealed partial class SettingsService
{
    private string ExtendedDisplayPlacementsPath => Path.Combine(_dataDir, "extended-display-positions.json");

    internal OsmiumVirtualDisplayPlacement? GetExtendedDisplayPlacement(string deviceId)
    {
        string id = DeviceIdentity.NormalizeDeviceId(deviceId);
        if (id.Length == 0) return null;
        lock (_lock)
        {
            return ReadExtendedDisplayPlacements().TryGetValue(id, out var placement) &&
                   placement.Width > 0 && placement.Height > 0
                ? placement
                : null;
        }
    }

    internal void SaveExtendedDisplayPlacement(string deviceId, OsmiumVirtualDisplayPlacement placement)
    {
        string id = DeviceIdentity.NormalizeDeviceId(deviceId);
        if (id.Length == 0) return;
        lock (_lock)
        {
            var positions = ReadExtendedDisplayPlacements();
            if (positions.TryGetValue(id, out var saved) && saved == placement) return;
            positions[id] = placement;
            DpapiStorageHelper.WriteBytesAtomic(ExtendedDisplayPlacementsPath,
                JsonSerializer.SerializeToUtf8Bytes(positions, JsonOptions));
        }
    }

    private Dictionary<string, OsmiumVirtualDisplayPlacement> ReadExtendedDisplayPlacements()
    {
        try
        {
            using var file = File.OpenRead(ExtendedDisplayPlacementsPath);
            return JsonSerializer.Deserialize<Dictionary<string, OsmiumVirtualDisplayPlacement>>(file, JsonOptions) ?? [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }
}
