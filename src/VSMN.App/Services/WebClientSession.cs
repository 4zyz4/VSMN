using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using VSMN.Core.Audio;
using VSMN.Core.Protocol;

namespace VSMN.App.Services;

public sealed record WebClientInfo(
    string Id,
    string Name,
    int Channels,
    string RemoteAddress,
    bool AudioReady,
    DateTimeOffset ConnectedAt);

/// <summary>One connected browser tab acting as an audio output device. The
/// session owns its WebSocket, a bounded PCM ring fed by the router, and the
/// send/receive loops. Channels and sample rate are fixed for the lifetime of
/// a session; a browser that changes channel layout reconnects.</summary>
internal sealed class WebClientSession : IDisposable
{
    private readonly WebSocket _socket;
    private readonly CancellationTokenSource _cts = new();
    private readonly InterleavedRingBuffer _ring;
    private readonly SemaphoreSlim _dataSignal = new(0, 1);
    private readonly int _channels;
    private readonly int _sampleRate;
    private readonly int _packetFrames;
    private readonly int _trimThresholdFrames;
    private readonly int _trimTargetFrames;
    private float[] _sendScratch = Array.Empty<float>();
    private byte[] _sendPacket = Array.Empty<byte>();
    private uint _sequence;
    private int _audioReady;
    private int _closing;
    private int _signalArmed;
    private long _packetsSent;

    public WebClientSession(WebSocket socket, string id, string name, int channels, int sampleRate, string remoteAddress)
    {
        if (!ChannelLayouts.IsValidWebChannelCount(channels))
            throw new ArgumentOutOfRangeException(nameof(channels));
        _socket = socket;
        Id = id;
        Name = name;
        _channels = channels;
        _sampleRate = sampleRate;
        RemoteAddress = remoteAddress;
        ConnectedAt = DateTimeOffset.Now;
        _ring = new InterleavedRingBuffer(channels, Math.Max(sampleRate * 2, 96000));
        // 10 ms packets keep browser-side jitter and buffering granularity small.
        _packetFrames = Math.Max(1, sampleRate / 100);
        // A stalled socket (TCP backpressure, GC pause) must not build up a
        // long backlog that is then flushed to the browser in one burst.
        _trimThresholdFrames = Math.Max(_packetFrames * 3, (int)(sampleRate * 0.03));
        _trimTargetFrames = _packetFrames;
    }

    public string Id { get; }
    public string Name { get; private set; }
    public int Channels => _channels;
    public int SampleRate => _sampleRate;
    public string RemoteAddress { get; }
    public DateTimeOffset ConnectedAt { get; }
    public bool AudioReady => Volatile.Read(ref _audioReady) != 0;
    public long PacketsSent => Interlocked.Read(ref _packetsSent);

    public event Action<WebClientSession>? StateChanged;

    public WebClientInfo ToInfo() => new(Id, Name, Channels, RemoteAddress, AudioReady, ConnectedAt);

    public static string SanitizeName(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "Web 设备";
        var builder = new StringBuilder(raw.Length);
        foreach (var ch in raw.Trim())
        {
            if (char.IsControl(ch)) continue;
            builder.Append(ch);
            if (builder.Length >= 28) break;
        }
        var result = builder.ToString().Trim();
        return result.Length == 0 ? "Web 设备" : result;
    }

    public async Task SendWelcomeAsync(CancellationToken cancellationToken)
    {
        var json = JsonSerializer.Serialize(new
        {
            type = "welcome",
            id = Id,
            name = Name,
            channels = _channels,
            sampleRate = _sampleRate,
        });
        await SendTextAsync(json, cancellationToken).ConfigureAwait(false);
    }

    public async Task SendTextAsync(string json, CancellationToken cancellationToken)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        await _socket.SendAsync(bytes, WebSocketMessageType.Text, true, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Called by the router from the virtual audio callback thread.</summary>
    public void PushAudio(ReadOnlySpan<float> interleavedFrames, int frameCount)
    {
        if (Volatile.Read(ref _closing) != 0) return;
        if (!AudioReady) return;
        _ring.Write(interleavedFrames, frameCount);
        // On hosts where usbaudio delivers several milliseconds per callback,
        // never trim below the chunk that was just written: that would discard
        // most of the fresh audio instead of just the stale backlog.
        var threshold = Math.Max(_trimThresholdFrames, frameCount + _packetFrames);
        var target = Math.Max(_trimTargetFrames, frameCount);
        _ring.TrimOldest(threshold, target);
        if (_ring.BufferedFrames >= _packetFrames && Interlocked.Exchange(ref _signalArmed, 0) == 1)
        {
            try { _dataSignal.Release(); }
            catch (SemaphoreFullException) { }
            catch (ObjectDisposedException) { }
        }
    }

    public async Task RunAsync()
    {
        var send = SendLoopAsync(_cts.Token);
        var receive = ReceiveLoopAsync(_cts.Token);
        await Task.WhenAny(send, receive).ConfigureAwait(false);
        _cts.Cancel();
        try { await Task.WhenAll(send, receive).ConfigureAwait(false); }
        catch { /* close, abort and cancellation are normal */ }
    }

    private async Task SendLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                if (!AudioReady)
                {
                    await Task.Delay(25, cancellationToken).ConfigureAwait(false);
                    continue;
                }

                // 10 ms of audio per binary packet, paced by the audio clock
                // instead of Task.Delay(4) (which sleeps ~15.6 ms on Windows).
                var channels = _channels;
                var maxFrames = _packetFrames;
                var samplesNeeded = maxFrames * channels;
                if (_sendScratch.Length < samplesNeeded) _sendScratch = new float[samplesNeeded];

                while (_ring.BufferedFrames < maxFrames && AudioReady && !cancellationToken.IsCancellationRequested)
                {
                    Volatile.Write(ref _signalArmed, 1);
                    if (_ring.BufferedFrames >= maxFrames)
                    {
                        Volatile.Write(ref _signalArmed, 0);
                        break;
                    }
                    try
                    {
                        // Periodic timeout only re-checks AudioReady / close.
                        await _dataSignal.WaitAsync(250, cancellationToken).ConfigureAwait(false);
                    }
                    catch (ObjectDisposedException) { return; }
                    finally
                    {
                        Volatile.Write(ref _signalArmed, 0);
                    }
                }
                if (cancellationToken.IsCancellationRequested) break;
                if (!AudioReady) continue;

                var frames = _ring.Read(_sendScratch, maxFrames);
                if (frames == 0) continue;

                var payloadBytes = frames * channels * 2;
                var total = AudioPacket.HeaderSize + payloadBytes;
                if (_sendPacket.Length < total) _sendPacket = new byte[total];

                AudioPacket.WriteHeader(_sendPacket, channels, _sequence++, frames);
                PcmConvert.EncodeInt16(
                    _sendScratch.AsSpan(0, frames * channels),
                    _sendPacket.AsSpan(AudioPacket.HeaderSize, payloadBytes));

                await _socket.SendAsync(
                    _sendPacket.AsMemory(0, total),
                    WebSocketMessageType.Binary,
                    endOfMessage: true,
                    cancellationToken).ConfigureAwait(false);

                Interlocked.Increment(ref _packetsSent);
            }
        }
        catch (OperationCanceledException) { }
        catch (WebSocketException) { }
        catch (ObjectDisposedException) { }
    }

    private async Task ReceiveLoopAsync(CancellationToken cancellationToken)
    {
        var buffer = new byte[4096];
        using var message = new MemoryStream();
        try
        {
            while (!cancellationToken.IsCancellationRequested && _socket.State == WebSocketState.Open)
            {
                var result = await _socket.ReceiveAsync(buffer, cancellationToken).ConfigureAwait(false);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    try
                    {
                        await _socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None)
                            .ConfigureAwait(false);
                    }
                    catch { }
                    break;
                }

                if (result.MessageType != WebSocketMessageType.Text) continue;
                message.Write(buffer, 0, result.Count);
                if (message.Length > 16 * 1024)
                {
                    message.SetLength(0);
                    continue;
                }
                if (!result.EndOfMessage) continue;

                var json = Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length);
                message.SetLength(0);
                HandleMessage(json);
            }
        }
        catch (OperationCanceledException) { }
        catch (WebSocketException) { }
        catch (ObjectDisposedException) { }
    }

    private void HandleMessage(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (!root.TryGetProperty("type", out var typeElement)) return;
            switch (typeElement.GetString())
            {
                case "activate":
                    if (root.TryGetProperty("value", out var valueElement) &&
                        (valueElement.ValueKind == JsonValueKind.True || valueElement.ValueKind == JsonValueKind.False))
                    {
                        SetAudioReady(valueElement.GetBoolean());
                    }
                    break;

                case "rename":
                    if (root.TryGetProperty("name", out var nameElement) && nameElement.ValueKind == JsonValueKind.String)
                    {
                        var sanitized = SanitizeName(nameElement.GetString());
                        if (sanitized != Name)
                        {
                            Name = sanitized;
                            StateChanged?.Invoke(this);
                        }
                    }
                    break;

                case "ping":
                    // Application-level keepalive is intentionally a no-op.
                    break;
            }
        }
        catch (JsonException)
        {
            // Ignore malformed client frames.
        }
    }

    private void SetAudioReady(bool ready)
    {
        var value = ready ? 1 : 0;
        if (Interlocked.Exchange(ref _audioReady, value) == value) return;
        if (ready)
        {
            // Drop anything queued while paused, then start with a fresh prebuffer.
            _ring.Clear();
        }
        StateChanged?.Invoke(this);
    }

    /// <summary>Forcibly close the session (server restart, NIC switch or a
    /// virtual format change). Browsers reconnect automatically.</summary>
    public void Close()
    {
        if (Interlocked.Exchange(ref _closing, 1) != 0) return;
        try { _cts.Cancel(); } catch { }
        try { _socket.Abort(); } catch { }
    }

    public void Dispose()
    {
        Close();
        try { _socket.Dispose(); } catch { }
        try { _cts.Dispose(); } catch { }
        try { _dataSignal.Dispose(); } catch { }
    }
}
