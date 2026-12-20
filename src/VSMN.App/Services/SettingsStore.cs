using System.Text.Json;
using System.Text.Json.Serialization;
using VSMN.Core.Audio;
using VSMN.Core.Models;
using VSMN.Core.Routing;

namespace VSMN.App.Services;

/// <summary>Loads and saves %LOCALAPPDATA%\VSMN\settings.json. Invalid or
/// partially corrupt files are sanitised back to known-good values.</summary>
public sealed class SettingsStore
{
    private readonly object _lock = new();
    private readonly string _path;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public SettingsStore(string? path = null)
    {
        _path = path ?? AppPaths.SettingsFile;
    }

    public VsmnSettings Load()
    {
        lock (_lock)
        {
            try
            {
                if (!File.Exists(_path)) return VsmnSettings.CreateDefault();
                var json = File.ReadAllText(_path);
                var loaded = JsonSerializer.Deserialize<VsmnSettings>(json, JsonOptions);
                return Sanitize(loaded ?? VsmnSettings.CreateDefault());
            }
            catch
            {
                return VsmnSettings.CreateDefault();
            }
        }
    }

    public void Save(VsmnSettings settings)
    {
        lock (_lock)
        {
            try
            {
                var dir = Path.GetDirectoryName(_path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                var json = JsonSerializer.Serialize(Sanitize(settings), JsonOptions);
                var tmp = _path + ".tmp";
                File.WriteAllText(tmp, json);
                File.Move(tmp, _path, overwrite: true);
            }
            catch
            {
                // Settings persistence must never take the audio engine down.
            }
        }
    }

    public static VsmnSettings Sanitize(VsmnSettings settings)
    {
        var layout = ChannelLayouts.Get(settings.LayoutId);
        var rate = settings.SampleRate;
        if (!ChannelLayouts.IsSupported(layout, rate))
        {
            // Keep the layout if possible and move to the nearest known rate it fits.
            if (ChannelLayouts.IsSupported(layout, 48000)) rate = 48000;
            else
            {
                layout = ChannelLayouts.Quad;
                rate = 48000;
            }
        }

        var port = settings.Port is >= 1024 and <= 65535 ? settings.Port : VsmnSettings.DefaultPort;
        var routes = new List<Core.Routing.AudioRoute>();
        var seen = new HashSet<int>();
        if (settings.Routes != null)
        {
            foreach (var route in settings.Routes)
            {
                if (route == null) continue;
                if (route.VirtualChannel < 0 || route.VirtualChannel >= layout.ChannelCount) continue;
                if (route.DestinationChannel < 0) continue;
                if (string.IsNullOrWhiteSpace(route.DeviceId)) continue;
                if (!seen.Add(route.VirtualChannel)) continue;
                routes.Add(route);
            }
        }

        var volumes = new List<ChannelVolume>();
        var seenVolumes = new HashSet<string>(StringComparer.Ordinal);
        if (settings.Volumes != null)
        {
            foreach (var volume in settings.Volumes)
            {
                if (volume == null) continue;
                // Local cards drive the Windows endpoint volume directly; only
                // web device gains belong in the persisted table.
                if (volume.Kind != DestinationKind.Web) continue;
                if (string.IsNullOrWhiteSpace(volume.DeviceId)) continue;
                if (volume.Channel < 0 || volume.Channel >= ChannelVolumeTable.MaxChannels) continue;
                if (!float.IsFinite(volume.Volume)) continue;
                if (!seenVolumes.Add($"{volume.Kind}|{volume.DeviceId}|{volume.Channel}")) continue;
                volumes.Add(new ChannelVolume
                {
                    Kind = volume.Kind,
                    DeviceId = volume.DeviceId,
                    Channel = volume.Channel,
                    Volume = Math.Clamp(volume.Volume, 0f, 1f),
                });
            }
        }

        return new VsmnSettings
        {
            Version = VsmnSettings.CurrentVersion,
            LayoutId = layout.Id,
            SampleRate = rate,
            Port = port,
            PreferredNicId = settings.PreferredNicId,
            Routes = routes,
            Volumes = volumes,
        };
    }
}
