using GKMD;
using VSMN.Core.Audio;

namespace VSMN.App.Services;

public enum VirtualDeviceState
{
    Idle,
    CheckingDriver,
    InstallingDriver,
    Creating,
    Running,
    Rebuilding,
    RebootRequired,
    NotElevated,
    Failed,
}

public sealed class VirtualDeviceException : Exception
{
    public VirtualDeviceException(string message, bool rebootRequired = false, Exception? inner = null)
        : base(message, inner)
    {
        RebootRequired = rebootRequired;
    }

    public bool RebootRequired { get; }
}

/// <summary>Owns the GKMD context and the single pure-audio UAC1 USB device
/// that Windows sees as "VSMN Virtual Surround". GKMD hands us interleaved
/// 16-bit PCM as the host renders to that endpoint.</summary>
public sealed class VirtualDeviceService : IDisposable
{
    public const string ProductName = "VSMN Virtual Surround";
    private const string SerialNumber = "VSMN-VIRTUAL-0001";
    private const ushort VendorId = 0x5653;   // "VS"
    private const ushort ProductId = 0x4D4E;  // "MN"

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly object _stateLock = new();

    private GKContext? _context;
    private GKController? _controller;
    private float[] _decodeBuffer = Array.Empty<float>();
    private bool _disposed;

    private VirtualDeviceState _state = VirtualDeviceState.Idle;
    private string _statusDetail = "尚未创建";
    private int _currentChannels = ChannelLayouts.Quad.ChannelCount;
    private int _currentSampleRate = 48000;
    private volatile bool _isStreaming;

    public VirtualDeviceState State { get { lock (_stateLock) return _state; } }
    public string StatusDetail { get { lock (_stateLock) return _statusDetail; } }
    public int CurrentChannels => Volatile.Read(ref _currentChannels);
    public int CurrentSampleRate => Volatile.Read(ref _currentSampleRate);
    public bool IsStreaming => _isStreaming;
    public bool HasController => _controller != null;

    public event Action? StateChanged;
    public event Action? StreamingChanged;

    /// <summary>Raised before a rebuild replaces the device, carrying the new
    /// planned format. Sinks built for the old virtual clock must be dropped.</summary>
    public event Action<int, int>? FormatChanging;

    /// <summary>Raised after a controller has been created and its audio
    /// surface is live (channels, sample rate).</summary>
    public event Action<int, int>? FormatApplied;

    /// <summary>Decoded interleaved float frames at the virtual device's rate.
    /// The buffer is reused after the handler returns; consume it synchronously.</summary>
    public event Action<float[], int, int, int>? FramesReceived;

    /// <summary>Install the USB/IP transport if necessary and create the
    /// virtual audio device. Also used for retry and for applying a new format.</summary>
    public async Task<bool> ApplyAsync(ChannelLayout layout, int sampleRate, bool elevated, CancellationToken cancellationToken = default)
    {
        if (!elevated)
        {
            SetState(VirtualDeviceState.NotElevated, "普通权限预览模式：虚拟声卡不可用");
            return false;
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_disposed) return false;

            if (_context == null)
            {
                SetState(VirtualDeviceState.CheckingDriver, "正在检查 USB/IP 传输驱动…");
                await Task.Run(() => EnsureDriverInstalled(cancellationToken), cancellationToken).ConfigureAwait(false);
                _context = new GKContext();
            }

            await CreateControllerCoreAsync(layout, sampleRate, cancellationToken).ConfigureAwait(false);
            return State == VirtualDeviceState.Running;
        }
        catch (VirtualDeviceException ex)
        {
            SetState(ex.RebootRequired ? VirtualDeviceState.RebootRequired : VirtualDeviceState.Failed, ex.Message);
            return false;
        }
        catch (OperationCanceledException)
        {
            SetState(VirtualDeviceState.Failed, "操作已取消。");
            return false;
        }
        catch (Exception ex)
        {
            SetState(VirtualDeviceState.Failed, "虚拟声卡创建失败：" + ex.Message);
            return false;
        }
        finally
        {
            _gate.Release();
        }
    }

    private void EnsureDriverInstalled(CancellationToken cancellationToken)
    {
        var status = GKContext.GetUsbipBackendStatus();
        if (status.IsAvailable) return;
        if (status.NeedsReboot)
            throw new VirtualDeviceException("USB/IP 传输驱动已安装，需要重启 Windows 后生效。", rebootRequired: true);

        SetState(VirtualDeviceState.InstallingDriver, "首次使用：正在安装 USB/IP 传输驱动，请稍候…");
        try
        {
            GKContext.InstallUsbipBackend(message =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!string.IsNullOrWhiteSpace(message))
                    SetState(VirtualDeviceState.InstallingDriver, Shorten(message.Trim(), 110));
            });
        }
        catch (Exception ex)
        {
            GKUsbipBackendStatus after;
            try { after = GKContext.GetUsbipBackendStatus(); }
            catch { after = null!; }

            if (after != null && after.NeedsReboot)
                throw new VirtualDeviceException("USB/IP 传输驱动已安装，需要重启 Windows 后生效。", rebootRequired: true, ex);
            if (after == null || !after.IsAvailable)
                throw new VirtualDeviceException("USB/IP 传输驱动安装失败：" + ex.Message, false, ex);
        }

        var check = GKContext.GetUsbipBackendStatus();
        if (check.IsAvailable) return;
        if (check.NeedsReboot)
            throw new VirtualDeviceException("USB/IP 传输驱动已安装，需要重启 Windows 后生效。", rebootRequired: true);
        throw new VirtualDeviceException("USB/IP 传输驱动安装后仍不可用，请查看日志或重启 Windows 后重试。");
    }

    private async Task CreateControllerCoreAsync(ChannelLayout layout, int sampleRate, CancellationToken cancellationToken)
    {
        if (_context == null) throw new VirtualDeviceException("GKMD 上下文尚未初始化。");
        if (!ChannelLayouts.IsSupported(layout, sampleRate))
            throw new VirtualDeviceException($"{layout.Name} 在 {ChannelLayouts.SampleRateLabel(sampleRate)} 下超出 USB 等时包限制。");

        var rebuilding = _controller != null;
        if (rebuilding)
        {
            SetState(VirtualDeviceState.Rebuilding, $"正在重建 {layout.Name} {ChannelLayouts.SampleRateLabel(sampleRate)}…");
            // Tell the router about the new clock before we detach the old
            // controller, then tear down the old audio surface.
            FormatChanging?.Invoke(layout.ChannelCount, sampleRate);

            var old = _controller!;
            DetachOwnedHandlers(old);
            _controller = null;
            await Task.Run(() =>
            {
                try { old.Dispose(); } catch { /* USB/IP detach best effort */ }
            }, cancellationToken).ConfigureAwait(false);

            // Give usbip-win2 / usbaudio a moment to release the old interface.
            await Task.Delay(180, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            SetState(VirtualDeviceState.Creating, $"正在创建虚拟声卡 {layout.Name} {ChannelLayouts.SampleRateLabel(sampleRate)}…");
        }

        var profile = BuildProfile(layout, sampleRate);
        var context = _context;
        GKController controller;
        try
        {
            controller = await Task.Run(() => context.CreateController(profile), cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new VirtualDeviceException("GKMD 创建虚拟音频设备失败：" + ex.Message, false, ex);
        }

        var output = controller.UsbAudio?.Output;
        if (output == null)
        {
            try { controller.Dispose(); } catch { }
            throw new VirtualDeviceException("GKMD 返回的设备没有音频输出接口。");
        }

        Volatile.Write(ref _currentChannels, layout.ChannelCount);
        Volatile.Write(ref _currentSampleRate, sampleRate);
        _controller = controller;
        _isStreaming = false;
        output.FramesReceived += OnFramesReceived;
        output.StreamingChanged += OnStreamingChanged;

        SetState(VirtualDeviceState.Running, $"{layout.Name} {ChannelLayouts.SampleRateLabel(sampleRate)} 16-bit PCM");
        FormatApplied?.Invoke(layout.ChannelCount, sampleRate);
    }

    private static GKProfile BuildProfile(ChannelLayout layout, int sampleRate)
    {
        // Pure-audio UAC1 device; no HID descriptor. 16-bit PCM keeps every
        // supported layout inside the 1023-byte isochronous packet budget.
        return new GKProfileBuilder()
            .Id("vsmn-virtual-surround")
            .Name(ProductName)
            .Vendor("VSMN")
            .Vid(VendorId)
            .Pid(ProductId)
            .ProductString(ProductName)
            .ManufacturerString("VSMN")
            .SerialNumberString(SerialNumber)
            .DeviceDescription(ProductName)
            .AudioOutput(o => o
                .Channels(layout.ChannelCount)
                .SampleRate(sampleRate)
                .Bits(ChannelLayouts.BitsPerSample)
                .ChannelConfig(layout.UsbChannelConfig)
                .Roles(layout.GkmdRoles.ToArray())
                .Controls(true))
            .AudioBusSpeed("high")
            .AudioPower(100)
            .Build();
    }

    private void OnFramesReceived(GKAudioOutput _, ReadOnlyMemory<byte> pcm)
    {
        var channels = _currentChannels;
        var rate = _currentSampleRate;
        if (channels <= 0) return;

        var sampleCount = pcm.Length / 2;
        var frames = sampleCount / channels;
        if (frames <= 0) return;
        sampleCount = frames * channels;

        if (_decodeBuffer.Length < sampleCount)
            _decodeBuffer = new float[sampleCount];

        PcmConvert.DecodeInt16(pcm.Span[..(sampleCount * 2)], _decodeBuffer.AsSpan(0, sampleCount));
        FramesReceived?.Invoke(_decodeBuffer, frames, channels, rate);
    }

    private void OnStreamingChanged(GKAudioOutput _, bool streaming)
    {
        _isStreaming = streaming;
        StreamingChanged?.Invoke();
    }

    private void DetachOwnedHandlers(GKController controller)
    {
        var output = controller.UsbAudio?.Output;
        if (output == null) return;
        output.FramesReceived -= OnFramesReceived;
        output.StreamingChanged -= OnStreamingChanged;
    }

    private void SetState(VirtualDeviceState state, string detail)
    {
        lock (_stateLock)
        {
            if (_state == state && _statusDetail == detail) return;
            _state = state;
            _statusDetail = detail;
        }
        try { StateChanged?.Invoke(); } catch { }
    }

    private static string Shorten(string text, int max)
    {
        text = text.Replace('\r', ' ').Replace('\n', ' ');
        return text.Length <= max ? text : text[..(max - 1)] + "…";
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _gate.Wait();
        try
        {
            var controller = _controller;
            _controller = null;
            if (controller != null)
            {
                DetachOwnedHandlers(controller);
                try { controller.Dispose(); } catch { }
            }
            var context = _context;
            _context = null;
            if (context != null)
            {
                try { context.Dispose(); } catch { }
            }
        }
        finally
        {
            _gate.Release();
        }
    }
}
