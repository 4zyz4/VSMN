using NAudio.CoreAudioApi;
using NAudio.Wave;
using VSMN.Core.Audio;

namespace VSMN.App.Services;

/// <summary>Enumerates active local WASAPI render endpoints and opens playback
/// sinks on demand. The GKMD virtual endpoint itself is filtered out so it is
/// never shown as a "physical" destination (which would create a loop).</summary>
public sealed class LocalAudioService
{
    private readonly object _lock = new();
    private List<LocalAudioDevice> _devices = new();
    private string _signature = "";

    public event Action? DevicesChanged;

    public IReadOnlyList<LocalAudioDevice> Devices
    {
        get { lock (_lock) return _devices.ToArray(); }
    }

    public LocalAudioDevice? FindDevice(string id)
    {
        lock (_lock)
            return _devices.FirstOrDefault(d => d.Id == id);
    }

    /// <summary>Rescan active render endpoints. Returns true when the list changed.</summary>
    public bool Refresh()
    {
        List<LocalAudioDevice> scanned;
        try
        {
            scanned = Scan();
        }
        catch
        {
            return false;
        }

        var signature = string.Join("\n", scanned.Select(d => d.Signature));
        lock (_lock)
        {
            if (signature == _signature) return false;
            _devices = scanned;
            _signature = signature;
        }

        try { DevicesChanged?.Invoke(); } catch { }
        return true;
    }

    /// <summary>Open a fresh WASAPI sink for a device. The caller owns the sink.</summary>
    public LocalAudioSink OpenSink(string deviceId, int virtualSampleRate)
    {
        var info = FindDevice(deviceId)
            ?? throw new InvalidOperationException("音频输出设备已离线。");
        var enumerator = new MMDeviceEnumerator();
        MMDevice? device = null;
        try
        {
            device = enumerator.GetDevice(deviceId);
            return new LocalAudioSink(info, device, virtualSampleRate);
        }
        catch
        {
            try { device?.Dispose(); } catch { }
            throw;
        }
        finally
        {
            try { enumerator.Dispose(); } catch { }
        }
    }

    private static List<LocalAudioDevice> Scan()
    {
        var result = new List<LocalAudioDevice>();
        using var enumerator = new MMDeviceEnumerator();
        using var collection = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
        for (var i = 0; i < collection.Count; i++)
        {
            MMDevice? device = null;
            try
            {
                device = collection[i];
                if (device.State != DeviceState.Active) continue;

                var friendly = SafeTrim(device.FriendlyName);
                var adapter = SafeTrim(device.DeviceFriendlyName);
                // Exclude the virtual endpoint created by GKMD; it is shown on
                // the right-hand side, never among physical destinations.
                if (friendly.Contains(VirtualDeviceService.ProductName, StringComparison.OrdinalIgnoreCase) ||
                    adapter.Contains(VirtualDeviceService.ProductName, StringComparison.OrdinalIgnoreCase))
                    continue;

                using var audioClient = device.CreateAudioClient();
                var mix = audioClient.MixFormat;
                var channels = Math.Max(1, mix.Channels);
                var rate = mix.SampleRate;
                var bits = mix.BitsPerSample;
                uint mask = 0;
                if (mix is WaveFormatExtensible extensible) mask = unchecked((uint)extensible.ChannelMask);

                var channelDefinitions = ChannelLayouts.ForEndpoint(channels, mask);
                var shortName = ExtractShortName(friendly);
                var formatLabel = $"共享模式 {rate / 1000.0:0.#} kHz {bits}-bit {channels} 声道";
                result.Add(new LocalAudioDevice(
                    device.ID,
                    friendly,
                    adapter,
                    shortName,
                    channels,
                    rate,
                    bits,
                    formatLabel,
                    channelDefinitions));
            }
            catch
            {
                // A device can disappear between enumeration and property read.
            }
            finally
            {
                try { device?.Dispose(); } catch { }
            }
        }

        return result;
    }

    private static string SafeTrim(string? value) => (value ?? "").Trim();

    private static string ExtractShortName(string friendly)
    {
        // "扬声器 (Realtek(R) Audio)" -> "Realtek(R) Audio"
        var open = friendly.IndexOf('(');
        var close = friendly.LastIndexOf(')');
        if (open >= 0 && close > open + 1)
        {
            var inner = friendly.Substring(open + 1, close - open - 1).Trim();
            if (inner.Length > 0) return inner;
        }
        return friendly;
    }
}
