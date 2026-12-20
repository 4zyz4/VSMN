using VSMN.Core.Routing;

namespace VSMN.Core.Models;

/// <summary>Persisted user configuration (%LOCALAPPDATA%\VSMN\settings.json).</summary>
public sealed class VsmnSettings
{
    public const int CurrentVersion = 1;
    public const int DefaultPort = 5178;

    public int Version { get; set; } = CurrentVersion;
    public string LayoutId { get; set; } = "4.0";
    public int SampleRate { get; set; } = 48000;
    public int Port { get; set; } = DefaultPort;
    public string? PreferredNicId { get; set; }
    public List<AudioRoute> Routes { get; set; } = new();
    public List<ChannelVolume> Volumes { get; set; } = new();

    public static VsmnSettings CreateDefault() => new();
}
