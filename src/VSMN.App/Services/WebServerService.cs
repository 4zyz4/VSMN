using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using VSMN.Core.Routing;

namespace VSMN.App.Services;

public readonly record struct WebServerStartResult(bool Success, int Port, string? Error);

/// <summary>Kestrel-based intranet server: serves the embedded browser client
/// and hosts the /ws endpoint that turns phones and other computers into
/// audio output devices. Also owns the connected-client registry.</summary>
public sealed class WebServerService : IAsyncDisposable
{
    private static readonly Regex ClientIdPattern = new("^[A-Za-z0-9_-]{8,48}$", RegexOptions.Compiled);

    private readonly object _lock = new();
    private readonly Dictionary<string, WebClientSession> _sessions = new();
    private readonly RouteTable _routes;
    private readonly Func<int> _getSampleRate;

    private WebApplication? _app;
    private IPAddress? _boundAddress;
    private int _port;
    private string? _url;
    private string? _localUrl;
    private string? _lastError;
    private bool _isRunning;

    public WebServerService(RouteTable routes, Func<int> getSampleRate)
    {
        _routes = routes;
        _getSampleRate = getSampleRate;
    }

    public event Action? StateChanged;

    /// <summary>Raised whenever a client connects, disconnects, renames, changes
    /// channel count or enables/pauses its audio output.</summary>
    public event Action? ClientsChanged;

    public bool IsRunning { get { lock (_lock) return _isRunning; } }
    public string? Url { get { lock (_lock) return _url; } }

    /// <summary>Loopback origin for browsers on this PC. Browsers treat
    /// http://127.0.0.1 as a secure context, so the Screen Wake Lock API works
    /// there (a LAN IP over plain HTTP is not a secure context).</summary>
    public string? LocalUrl { get { lock (_lock) return _localUrl; } }
    public int Port { get { lock (_lock) return _port; } }
    public IPAddress? BoundAddress { get { lock (_lock) return _boundAddress; } }
    public string? LastError { get { lock (_lock) return _lastError; } }

    public IReadOnlyList<WebClientInfo> GetClients()
    {
        lock (_lock)
            return _sessions.Values
                .OrderBy(s => s.ConnectedAt)
                .Select(s => s.ToInfo())
                .ToArray();
    }

    internal WebClientSession? GetSession(string id)
    {
        lock (_lock)
            return _sessions.TryGetValue(id, out var session) ? session : null;
    }

    /// <summary>Bind to the selected NIC address, walking forward through
    /// consecutive ports when the preferred one is already in use.</summary>
    public async Task<WebServerStartResult> RestartAsync(IPAddress address, int preferredPort, int portAttempts = 20)
    {
        await StopAsync().ConfigureAwait(false);

        Exception? lastError = null;
        var startPort = Math.Clamp(preferredPort, 1024, 65535);
        for (var attempt = 0; attempt < Math.Max(1, portAttempts); attempt++)
        {
            var port = startPort + attempt;
            if (port > 65535) break;

            WebApplication? app = null;
            try
            {
                app = BuildApplication(address, port);
                await app.StartAsync().ConfigureAwait(false);

                lock (_lock)
                {
                    _app = app;
                    _boundAddress = address;
                    _port = port;
                    _url = $"http://{address}:{port}";
                    _localUrl = $"http://127.0.0.1:{port}";
                    _lastError = null;
                    _isRunning = true;
                }
                app = null; // ownership transferred
                StateChanged?.Invoke();
                return new WebServerStartResult(true, port, null);
            }
            catch (Exception ex)
            {
                lastError = ex;
                if (app != null)
                {
                    try { await app.StopAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(false); } catch { }
                    try { await app.DisposeAsync().ConfigureAwait(false); } catch { }
                }
                if (!IsAddressInUse(ex)) break;
            }
        }

        var message = DescribeError(lastError, preferredPort);
        lock (_lock)
        {
            _app = null;
            _boundAddress = null;
            _port = preferredPort;
            _url = null;
            _localUrl = null;
            _lastError = message;
            _isRunning = false;
        }
        StateChanged?.Invoke();
        return new WebServerStartResult(false, preferredPort, message);
    }

    public async Task StopAsync()
    {
        WebApplication? app;
        bool wasRunning;
        lock (_lock)
        {
            app = _app;
            _app = null;
            wasRunning = _isRunning;
            _isRunning = false;
            _url = null;
            _localUrl = null;
        }

        DropAllClients();

        if (app != null)
        {
            try { await app.StopAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false); } catch { }
            try { await app.DisposeAsync().ConfigureAwait(false); } catch { }
        }

        if (wasRunning) StateChanged?.Invoke();
    }

    public void DropAllClients()
    {
        WebClientSession[] sessions;
        lock (_lock) sessions = _sessions.Values.ToArray();
        foreach (var session in sessions)
        {
            try { session.Close(); } catch { }
        }
    }

    private WebApplication BuildApplication(IPAddress address, int port)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
        {
            Args = Array.Empty<string>(),
            ApplicationName = "VSMN",
            ContentRootPath = AppContext.BaseDirectory,
        });
        builder.Logging.ClearProviders();
        var bindLoopback = !IPAddress.IsLoopback(address);
        var loopbackUrl = $"http://127.0.0.1:{port}";
        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            kestrel.AddServerHeader = false;
            kestrel.Listen(address, port);
            // Also listen on loopback so browsers on this PC can use
            // http://127.0.0.1 (a secure context) for the Screen Wake Lock API.
            if (bindLoopback) kestrel.Listen(IPAddress.Loopback, port);
        });

        var app = builder.Build();

        // A browser on this PC opening the LAN address would get an insecure
        // origin and lose the Wake Lock API. Redirect page requests coming from
        // this machine to the loopback origin; other LAN devices are untouched.
        app.Use(async (context, next) =>
        {
            if (bindLoopback && HttpMethods.IsGet(context.Request.Method) &&
                (context.Request.Path == "/" || context.Request.Path == "/index.html") &&
                IsRequestFromThisMachine(context, address))
            {
                context.Response.StatusCode = StatusCodes.Status302Found;
                context.Response.Headers.Location = loopbackUrl + "/";
                return;
            }
            await next();
        });

        app.UseWebSockets(new WebSocketOptions
        {
            KeepAliveInterval = TimeSpan.FromSeconds(20),
        });

        app.MapGet("/", ctx => ServeAsset(ctx, WebAssets.IndexHtml, "text/html; charset=utf-8"));
        app.MapGet("/index.html", ctx => ServeAsset(ctx, WebAssets.IndexHtml, "text/html; charset=utf-8"));
        app.MapGet("/app.js", ctx => ServeAsset(ctx, WebAssets.AppJs, "text/javascript; charset=utf-8"));
        app.MapGet("/style.css", ctx => ServeAsset(ctx, WebAssets.StyleCss, "text/css; charset=utf-8"));
        app.MapGet("/icon.svg", ctx => ServeAsset(ctx, WebAssets.IconSvg, "image/svg+xml"));
        app.MapGet("/manifest.webmanifest", ctx => ServeAsset(ctx, WebAssets.Manifest, "application/manifest+json; charset=utf-8"));
        app.MapGet("/favicon.ico", ctx => ServeAsset(ctx, WebAssets.IconSvg, "image/svg+xml"));
        app.MapGet("/healthz", ctx => ServeJson(ctx, "{\"ok\":true,\"app\":\"VSMN\"}"));
        app.Map("/ws", HandleSocketAsync);
        return app;
    }

    private static bool IsRequestFromThisMachine(HttpContext context, IPAddress boundAddress)
    {
        var remote = context.Connection.RemoteIpAddress;
        if (remote == null) return false;
        if (remote.IsIPv4MappedToIPv6) remote = remote.MapToIPv4();
        return remote.Equals(boundAddress);
    }

    private static async Task ServeAsset(HttpContext context, byte[] content, string contentType)
    {
        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = contentType;
        context.Response.Headers.CacheControl = "no-store, max-age=0";
        context.Response.ContentLength = content.Length;
        try
        {
            await context.Response.Body.WriteAsync(content, context.RequestAborted).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { }
    }

    private static async Task ServeJson(HttpContext context, string json)
    {
        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = "application/json; charset=utf-8";
        context.Response.Headers.CacheControl = "no-store, max-age=0";
        await context.Response.WriteAsync(json, context.RequestAborted).ConfigureAwait(false);
    }

    private async Task HandleSocketAsync(HttpContext context)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsync("WebSocket upgrade required.").ConfigureAwait(false);
            return;
        }

        WebSocket? socket = null;
        WebClientSession? session = null;
        try
        {
            socket = await context.WebSockets.AcceptWebSocketAsync().ConfigureAwait(false);

            var helloJson = await ReceiveHandshakeAsync(socket, TimeSpan.FromSeconds(8), context.RequestAborted).ConfigureAwait(false);
            if (helloJson == null)
            {
                try { await socket.CloseAsync(WebSocketCloseStatus.PolicyViolation, "hello required", CancellationToken.None).ConfigureAwait(false); } catch { }
                return;
            }

            var hello = ParseHello(helloJson);
            var clientId = IsValidClientId(hello.Id) ? hello.Id! : Guid.NewGuid().ToString("N")[..12];
            var channels = Core.Audio.ChannelLayouts.IsValidWebChannelCount(hello.Channels) ? hello.Channels : 2;
            var name = WebClientSession.SanitizeName(hello.Name);
            var remote = context.Connection.RemoteIpAddress?.MapToIPv4().ToString() ?? "unknown";

            session = new WebClientSession(socket, clientId, name, channels, Math.Max(8000, _getSampleRate()), remote);
            if (!RegisterSession(session))
            {
                session.Dispose();
                session = null;
                return;
            }

            session.StateChanged += OnSessionStateChanged;
            await session.SendWelcomeAsync(context.RequestAborted).ConfigureAwait(false);
            await session.RunAsync().ConfigureAwait(false);
        }
        catch (OperationCanceledException) { }
        catch (WebSocketException) { }
        catch (ObjectDisposedException) { }
        finally
        {
            if (session != null)
            {
                session.StateChanged -= OnSessionStateChanged;
                UnregisterSession(session);
                session.Dispose();
            }
            else
            {
                try { socket?.Dispose(); } catch { }
            }
        }
    }

    private bool RegisterSession(WebClientSession session)
    {
        WebClientSession? replaced = null;
        lock (_lock)
        {
            if (_sessions.TryGetValue(session.Id, out var existing))
            {
                replaced = existing;
                _sessions.Remove(session.Id);
            }
            _sessions[session.Id] = session;
        }

        if (replaced != null)
        {
            replaced.StateChanged -= OnSessionStateChanged;
            replaced.Close();
        }

        // A browser that switched from 4 channels to stereo must not keep
        // routes that point at channels it no longer has.
        _routes.PruneDestination(DestinationKind.Web, session.Id, session.Channels);
        ClientsChanged?.Invoke();
        return true;
    }

    private void UnregisterSession(WebClientSession session)
    {
        bool removed;
        lock (_lock)
        {
            if (_sessions.TryGetValue(session.Id, out var current) && ReferenceEquals(current, session))
                removed = _sessions.Remove(session.Id);
            else
                removed = false;
        }
        if (removed) ClientsChanged?.Invoke();
    }

    private void OnSessionStateChanged(WebClientSession session)
    {
        // Session events fire on its receive loop; the view model marshals to the UI thread.
        ClientsChanged?.Invoke();
    }

    private sealed record HelloMessage(string? Id, string? Name, int Channels);

    private static HelloMessage ParseHello(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            string? id = null, name = null;
            var channels = 2;
            if (root.TryGetProperty("id", out var idElement) && idElement.ValueKind == JsonValueKind.String)
                id = idElement.GetString();
            if (root.TryGetProperty("name", out var nameElement) && nameElement.ValueKind == JsonValueKind.String)
                name = nameElement.GetString();
            if (root.TryGetProperty("channels", out var channelsElement) && channelsElement.TryGetInt32(out var value))
                channels = value;
            return new HelloMessage(id, name, channels);
        }
        catch (JsonException)
        {
            return new HelloMessage(null, null, 2);
        }
    }

    private static bool IsValidClientId(string? id) => !string.IsNullOrEmpty(id) && ClientIdPattern.IsMatch(id);

    private static async Task<string?> ReceiveHandshakeAsync(WebSocket socket, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        linked.CancelAfter(timeout);
        var buffer = new byte[4096];
        using var message = new MemoryStream();
        try
        {
            while (true)
            {
                var result = await socket.ReceiveAsync(buffer, linked.Token).ConfigureAwait(false);
                if (result.MessageType != WebSocketMessageType.Text) return null;
                message.Write(buffer, 0, result.Count);
                if (message.Length > 16 * 1024) return null;
                if (result.EndOfMessage)
                    return Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length);
            }
        }
        catch (OperationCanceledException) { return null; }
        catch (WebSocketException) { return null; }
    }

    private static bool IsAddressInUse(Exception? exception)
    {
        for (var current = exception; current != null; current = current.InnerException)
        {
            if (current is SocketException socket && socket.SocketErrorCode == SocketError.AddressAlreadyInUse)
                return true;
        }
        return false;
    }

    private static string DescribeError(Exception? exception, int preferredPort)
    {
        if (exception == null) return "网页服务启动失败。";
        if (IsAddressInUse(exception)) return $"端口 {preferredPort} 起连续 20 个端口均被占用。";
        for (var current = exception; current != null; current = current.InnerException)
        {
            if (current is SocketException socket)
            {
                return socket.SocketErrorCode switch
                {
                    SocketError.AccessDenied => "无权限监听所选端口（可能被防火墙或系统保留）。",
                    SocketError.AddressNotAvailable => "所选网卡的 IP 地址当前不可用，请刷新网卡后重试。",
                    _ => $"无法绑定 {preferredPort} 端口：{socket.Message}",
                };
            }
        }
        return "网页服务启动失败：" + exception.GetBaseException().Message;
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        DropAllClients();
        await Task.Delay(50).ConfigureAwait(false);
    }
}
