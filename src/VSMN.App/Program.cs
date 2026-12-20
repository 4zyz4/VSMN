using System.Diagnostics;
using System.Text;
using Avalonia;
using Avalonia.Threading;
using GKMD;
using GKMD.Internal.Usbip;
using VSMN.App.Services;

namespace VSMN.App;

internal static class Program
{
    private const int ExitSuccess = 0;
    private const int ExitFailure = 1;
    private const int ExitNotInstalled = 2;
    private const int ExitRebootRequired = 3010;

    [STAThread]
    public static int Main(string[] args)
    {
        if (TryRunMaintenance(args, out var maintenanceExitCode))
            return maintenanceExitCode;

        var isAdministrator = ElevationService.IsAdministrator();
        var skipElevation = args.Any(a => string.Equals(a, "--no-elevate", StringComparison.OrdinalIgnoreCase))
            || Environment.GetEnvironmentVariable("VSMN_NO_ELEVATE") == "1";
        var isPreview = !isAdministrator && skipElevation;
        // Elevated instances and preview instances use separate single-instance
        // scopes so a preview launch never steals focus from the installed app.
        var instanceScope = isPreview ? SingleInstanceGuard.PreviewScope : SingleInstanceGuard.MainScope;

        if (!isAdministrator && !skipElevation)
        {
            // Release launches run elevated because GKMD needs administrator
            // rights to install its USB/IP transport and attach the virtual
            // audio device. --no-elevate (or VSMN_NO_ELEVATE=1) starts a
            // preview instance for UI development and web-only testing.
            //
            // If an instance is already running in the tray, ask it to show its
            // window first; otherwise relaunch elevated.
            if (SingleInstanceGuard.TrySignalExisting(instanceScope))
                return ExitSuccess;
            return TryRelaunchElevated(args) ? ExitSuccess : ExitFailure;
        }

        using var instance = SingleInstanceGuard.TryAcquire(instanceScope, ShowRunningInstance);
        if (instance == null)
            return ExitSuccess;

        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    private static void ShowRunningInstance()
    {
        Dispatcher.UIThread.Post(() => (Application.Current as App)?.ShowMainWindow());
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();

    private static bool TryRelaunchElevated(string[] args)
    {
        try
        {
            var processPath = Environment.ProcessPath;
            string fileName;
            var arguments = new StringBuilder();

            if (!string.IsNullOrEmpty(processPath) &&
                !string.Equals(Path.GetFileNameWithoutExtension(processPath), "dotnet", StringComparison.OrdinalIgnoreCase))
            {
                fileName = processPath;
            }
            else
            {
                fileName = "dotnet";
                var assemblyPath = Path.Combine(AppContext.BaseDirectory, "VSMN.dll");
                arguments.Append('"').Append(assemblyPath).Append('"').Append(' ');
            }

            foreach (var arg in args)
            {
                if (string.Equals(arg, "--no-elevate", StringComparison.OrdinalIgnoreCase)) continue;
                arguments.Append('"').Append(arg.Replace("\"", "\\\"")).Append('"').Append(' ');
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments.ToString().TrimEnd(),
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = Environment.CurrentDirectory,
            };
            Process.Start(startInfo);
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // The user declined the UAC prompt (or no interactive desktop).
            return false;
        }
    }

    private static bool TryRunMaintenance(string[] args, out int exitCode)
    {
        exitCode = ExitSuccess;
        if (args.Length == 0) return false;

        var command = args[0].Trim().ToLowerInvariant();
        if (command is not ("--install-usbip" or "--uninstall-usbip" or "--usbip-status")) return false;

        if (command == "--usbip-status")
        {
            exitCode = GetUsbipStatusExitCode();
            return true;
        }

        try
        {
            if (command == "--install-usbip")
                GKContext.InstallUsbipBackend(MaintenanceLog);
            else
                GKContext.UninstallUsbipBackend(MaintenanceLog, force: true);
            exitCode = ExitSuccess;
            MaintenanceLog($"{command}: success");
        }
        catch (UsbipRebootRequiredException ex)
        {
            MaintenanceLog($"{command}: reboot required: {ex.Message}");
            exitCode = ExitRebootRequired;
        }
        catch (Exception ex)
        {
            MaintenanceLog($"{command}: failed: {ex}");
            exitCode = NeedsReboot() ? ExitRebootRequired : ExitFailure;
        }

        return true;
    }

    private static bool NeedsReboot()
    {
        try { return GKContext.GetUsbipBackendStatus().NeedsReboot; }
        catch { return false; }
    }

    private static int GetUsbipStatusExitCode()
    {
        try
        {
            var status = GKContext.GetUsbipBackendStatus();
            if (status.IsAvailable) return ExitSuccess;
            return status.NeedsReboot ? ExitRebootRequired : ExitNotInstalled;
        }
        catch
        {
            return ExitFailure;
        }
    }

    private static void MaintenanceLog(string message)
    {
        try
        {
            var path = Path.Combine(AppPaths.LogDirectory, "usbip-maintenance.log");
            File.AppendAllText(path, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}", Encoding.UTF8);
        }
        catch
        {
            // Installer diagnostics must never mask the real result code.
        }
    }
}
