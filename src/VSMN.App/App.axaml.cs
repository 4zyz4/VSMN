using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using VSMN.App.Services;
using VSMN.App.ViewModels;
using VSMN.App.Views;

namespace VSMN.App;

public partial class App : Application
{
    private MainViewModel? _viewModel;
    private MainWindow? _window;
    private IClassicDesktopStyleApplicationLifetime? _desktop;
    private TrayIcon? _trayIcon;
    private bool _exiting;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _desktop = desktop;
            _viewModel = new MainViewModel(isElevated: ElevationService.IsAdministrator());
            var window = new MainWindow
            {
                DataContext = _viewModel,
            };
            _window = window;
            desktop.MainWindow = window;
            desktop.Exit += (_, _) => OnExit();
            window.Opened += (_, _) => { _ = _viewModel?.InitializeAsync()!; };
            InitializeTray(_viewModel);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void InitializeTray(MainViewModel viewModel)
    {
        _trayIcon = TrayIcon.GetIcons(this)?.FirstOrDefault();
        if (_trayIcon == null) return;
        _trayIcon.ToolTipText = viewModel.TrayToolTip;
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.TrayToolTip) &&
            _trayIcon != null && _viewModel != null)
        {
            _trayIcon.ToolTipText = _viewModel.TrayToolTip;
        }
    }

    private void OnTrayIconClicked(object? sender, EventArgs e) => ShowMainWindow();

    private void OnTrayShowClick(object? sender, EventArgs e) => ShowMainWindow();

    private void OnTrayExitClick(object? sender, EventArgs e) => ExitApplication();

    /// <summary>Restores the main window from the notification area. Safe to call
    /// from any thread (tray click, second launch signal).</summary>
    public void ShowMainWindow()
    {
        if (_exiting) return;
        Dispatcher.UIThread.Post(() =>
        {
            if (!_exiting) _window?.ShowFromTray();
        });
    }

    private void ExitApplication()
    {
        if (_exiting) return;
        _exiting = true;
        _window?.PrepareForExit();
        _desktop?.Shutdown();
    }

    private void OnExit()
    {
        _exiting = true;
        if (_viewModel != null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            var vm = _viewModel;
            _viewModel = null;
            vm.Dispose();
        }

        _window = null;
        _desktop = null;
        // The tray icon itself is disposed by Avalonia when the UI thread
        // dispatcher shuts down, which removes it from the notification area.
        _trayIcon = null;
    }
}
