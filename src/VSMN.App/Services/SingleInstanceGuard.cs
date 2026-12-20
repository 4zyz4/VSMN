using System.Security.AccessControl;
using System.Security.Principal;

namespace VSMN.App.Services;

/// <summary>Single-instance gate and activation channel for the desktop UI.
/// The first process owns a session-local mutex plus a "show" event; later
/// launches set the event so the running instance restores its window from the
/// notification area instead of starting a second server and virtual device.</summary>
public sealed class SingleInstanceGuard : IDisposable
{
    public const string MainScope = "Main";
    public const string PreviewScope = "Preview";

    private readonly Mutex? _mutex;
    private readonly EventWaitHandle? _showEvent;
    private readonly RegisteredWaitHandle? _wait;
    private bool _disposed;

    private SingleInstanceGuard(Mutex? mutex, EventWaitHandle? showEvent, Action onShowRequested)
    {
        _mutex = mutex;
        _showEvent = showEvent;
        if (showEvent != null)
        {
            _wait = ThreadPool.RegisterWaitForSingleObject(
                showEvent,
                (_, _) => onShowRequested(),
                null,
                Timeout.Infinite,
                executeOnlyOnce: false);
        }
    }

    private static string MutexName(string scope) => $@"Local\VSMN.Instance.{scope}.v1";
    private static string ShowEventName(string scope) => $@"Local\VSMN.Instance.{scope}.Show.v1";

    /// <summary>Returns a guard for the first instance; returns null after asking
    /// the running instance to show its window when one already exists.</summary>
    public static SingleInstanceGuard? TryAcquire(string scope, Action onShowRequested)
    {
        Mutex? mutex = null;
        EventWaitHandle? showEvent = null;
        try
        {
            var (mutexSecurity, eventSecurity) = CreateSecurity();

            mutex = MutexAcl.Create(true, MutexName(scope), out var createdNew, mutexSecurity);
            showEvent = EventWaitHandleAcl.Create(
                false, EventResetMode.AutoReset, ShowEventName(scope), out _, eventSecurity);
            if (createdNew)
                return new SingleInstanceGuard(mutex, showEvent, onShowRequested);

            try { showEvent.Set(); } catch { }
            showEvent.Dispose();
            mutex.Dispose();
            return null;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException
            or WaitHandleCannotBeOpenedException or PlatformNotSupportedException or ArgumentException)
        {
            // If the IPC objects cannot be created, let the app start anyway
            // rather than failing without any user-visible error.
            showEvent?.Dispose();
            mutex?.Dispose();
            return new SingleInstanceGuard(null, null, onShowRequested);
        }
    }

    /// <summary>Asks an already running instance in the given scope to show its
    /// main window. Returns false when no instance is listening (or the caller
    /// is not allowed to signal it, e.g. before elevation).</summary>
    public static bool TrySignalExisting(string scope)
    {
        try
        {
            using var mutex = MutexAcl.OpenExisting(MutexName(scope), MutexRights.Synchronize);
            using var showEvent = EventWaitHandleAcl.OpenExisting(
                ShowEventName(scope), EventWaitHandleRights.Synchronize | EventWaitHandleRights.Modify);
            showEvent.Set();
            return true;
        }
        catch (Exception ex) when (ex is WaitHandleCannotBeOpenedException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    private static (MutexSecurity MutexSecurity, EventWaitHandleSecurity EventSecurity) CreateSecurity()
    {
        var mutexSecurity = new MutexSecurity();
        var eventSecurity = new EventWaitHandleSecurity();
        var user = WindowsIdentity.GetCurrent().User;
        if (user != null)
        {
            // FullControl is required because the Mutex / EventWaitHandle
            // constructors open existing objects with full access rights when
            // called by another process of the same user.
            mutexSecurity.AddAccessRule(new MutexAccessRule(
                user, MutexRights.FullControl, AccessControlType.Allow));
            eventSecurity.AddAccessRule(new EventWaitHandleAccessRule(
                user, EventWaitHandleRights.FullControl, AccessControlType.Allow));
        }
        return (mutexSecurity, eventSecurity);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _wait?.Unregister(null); } catch { }
        _showEvent?.Dispose();
        _mutex?.Dispose();
    }
}
