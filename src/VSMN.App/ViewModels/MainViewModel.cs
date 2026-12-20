using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Net;
using System.Reflection;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VSMN.App.Services;
using VSMN.Core.Audio;
using VSMN.Core.Models;
using VSMN.Core.Routing;

namespace VSMN.App.ViewModels;

public sealed partial class MainViewModel : ViewModelBase
{
    private readonly SettingsStore _store;
    private readonly VsmnSettings _settings;
    private readonly RouteTable _routes;
    private readonly ChannelVolumeTable _volumes;
    private readonly LocalAudioService _localAudio;
    private readonly VirtualDeviceService _virtualDevice;
    private readonly WebServerService _webServer;
    private readonly AudioEngine _audioEngine;
    private readonly SemaphoreSlim _serverGate = new(1, 1);
    private readonly DispatcherTimer _timer;

    private ChannelLayout _activeLayout;
    private int _activeRate;
    private ChannelLayout _selectedLayout;
    private int _selectedRate;

    private bool _initialized;
    private bool _disposed;
    private bool _suppressNicChange;
    private bool _refreshingLocal;
    private bool _virtualOperationRunning;
    private bool _pollRunning;
    private bool _volumesDirty;
    private string _lastLocalUiSignature = "";
    private string _lastWebUiSignature = "";

    public MainViewModel(bool isElevated)
    {
        IsElevated = isElevated;
        _store = new SettingsStore();
        _settings = _store.Load();

        _activeLayout = ChannelLayouts.Get(_settings.LayoutId);
        _activeRate = _settings.SampleRate;
        _selectedLayout = _activeLayout;
        _selectedRate = _activeRate;

        _routes = new RouteTable();
        _routes.ReplaceAll(_settings.Routes);
        _volumes = new ChannelVolumeTable();
        _volumes.ReplaceAll(_settings.Volumes.Where(v => v.Kind == DestinationKind.Web));

        _localAudio = new LocalAudioService();
        _virtualDevice = new VirtualDeviceService();
        _webServer = new WebServerService(_routes, () => _audioEngine != null ? _audioEngine.ActiveSampleRate : _activeRate);
        _audioEngine = new AudioEngine(
            _routes, _volumes, _virtualDevice, _localAudio, _webServer,
            _activeLayout.ChannelCount, _activeRate);

        BuildOptions();
        UpdateVirtualSelectionUi();
        RebuildVirtualChannels();
        UpdateVirtualSummary();
        UpdateVirtualStateUi();
        UpdateServerStatusUi();

        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";
        VersionText = $"VSMN {version} GKMD 4.13 .NET 10";

        _routes.Changed += OnRoutesChanged;
        _virtualDevice.StateChanged += OnVirtualDeviceStateChanged;
        _virtualDevice.StreamingChanged += OnVirtualStreamingChanged;
        _virtualDevice.FormatApplied += OnVirtualFormatApplied;
        _webServer.StateChanged += OnWebServerStateChanged;
        _webServer.ClientsChanged += OnWebClientsChanged;
        _localAudio.DevicesChanged += OnLocalDevicesChanged;
        _audioEngine.SinkFaulted += OnSinkFaulted;

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _timer.Tick += OnTimerTick;
    }

    // ── Header / access bar ─────────────────────────────────────────────────

    public bool IsElevated { get; }
    public string RoleLabel => IsElevated ? "管理员" : "预览模式";
    public bool ShowElevationBanner => !IsElevated;
    public string ElevationBannerText =>
        "预览模式：当前不是管理员，无法创建 GKMD 虚拟声卡或安装 USB/IP 驱动；网页服务、本机声卡和路由界面仍可使用。";

    public string VersionText { get; }
    public string TrayToolTip => $"VSMN 环绕声组网 {ServerStatusText} {WebDevices.Count} 台设备 {ActiveRoutes.Count} 条路由";
    public ObservableCollection<NicOption> NicOptions { get; } = new();

    [ObservableProperty] public partial NicOption? SelectedNic { get; set; }
    [ObservableProperty] public partial bool IsServerOnline { get; set; }
    [ObservableProperty] public partial bool IsServerSwitching { get; set; }
    [ObservableProperty] public partial bool IsServerError { get; set; }
    [ObservableProperty] public partial string ServerStatusText { get; set; } = "启动中";
    [ObservableProperty] public partial string ServerStatusDetail { get; set; } = "正在初始化网页服务…";
    [ObservableProperty] public partial string Url { get; set; } = "";
    [ObservableProperty] public partial Bitmap? QrImage { get; set; }
    [ObservableProperty] public partial bool HasQrCode { get; set; }
    [ObservableProperty] public partial bool IsSwitchingNic { get; set; }
    [ObservableProperty] public partial string CopyButtonText { get; set; } = "复制链接";

    // ── Virtual device configuration ────────────────────────────────────────

    public ObservableCollection<SelectableOption> LayoutOptions { get; } = new();
    public ObservableCollection<SelectableOption> SampleRateOptions { get; } = new();

    [ObservableProperty] public partial bool HasPendingVirtualConfig { get; set; }
    [ObservableProperty] public partial bool IsVirtualBusy { get; set; }
    [ObservableProperty] public partial bool CanApplyVirtualConfig { get; set; }
    [ObservableProperty] public partial string ApplyButtonText { get; set; } = "已应用";
    [ObservableProperty] public partial bool IsVirtualOnline { get; set; }
    [ObservableProperty] public partial bool IsVirtualWarning { get; set; }
    [ObservableProperty] public partial bool IsVirtualError { get; set; }
    [ObservableProperty] public partial bool CanRetryVirtual { get; set; }
    [ObservableProperty] public partial string VirtualStatusTitle { get; set; } = "准备中";
    [ObservableProperty] public partial string VirtualStatusDetail { get; set; } = "";
    [ObservableProperty] public partial bool ShowVirtualStatusDetail { get; set; }
    [ObservableProperty] public partial string VirtualFormatSummary { get; set; } = "";
    [ObservableProperty] public partial string FormatDetail { get; set; } = "";
    [ObservableProperty] public partial string VirtualStageTitle { get; set; } = "";
    [ObservableProperty] public partial string RoutedSummary { get; set; } = "0 / 4 已连接";

    // ── Device lists ────────────────────────────────────────────────────────

    public ObservableCollection<DeviceGroupViewModel> WebDevices { get; } = new();
    public ObservableCollection<DeviceGroupViewModel> LocalDevices { get; } = new();

    [ObservableProperty] public partial bool HasWebDevices { get; set; }
    [ObservableProperty] public partial bool HasLocalDevices { get; set; }
    [ObservableProperty] public partial string WebDeviceSummary { get; set; } = "0 台设备 0 声道";
    [ObservableProperty] public partial string LocalDeviceSummary { get; set; } = "0 台设备 0 声道";
    [ObservableProperty] public partial string LocalEmptyHint { get; set; } = "正在扫描本机音频输出设备…";
    [ObservableProperty] public partial bool IsRefreshingLocal { get; set; }

    // ── Virtual stage / routing table ───────────────────────────────────────

    public ObservableCollection<VirtualChannelViewModel> VirtualChannels { get; } = new();
    public ObservableCollection<RouteRowViewModel> ActiveRoutes { get; } = new();

    [ObservableProperty] public partial bool HasActiveRoutes { get; set; }
    [ObservableProperty] public partial bool CanClearRoutes { get; set; }

    // ── Status bar ──────────────────────────────────────────────────────────

    [ObservableProperty] public partial string StatusMessage { get; set; } = "就绪";
    [ObservableProperty] public partial string StatusTime { get; set; } = "--:--:--";

    // ── Initialization ──────────────────────────────────────────────────────

    public async Task InitializeAsync()
    {
        if (_initialized) return;
        _initialized = true;

        try
        {
            ReloadNicOptions(triggerRestart: false);
            _timer.Start();
            await RestartServerAsync();
            await RefreshLocalCoreAsync(showStatus: false);
            if (IsElevated)
                await _virtualDevice.ApplyAsync(_activeLayout, _activeRate, elevated: true);
            else
                UpdateVirtualStateUi();

            if (IsElevated)
            {
                // Let usbaudio settle after the virtual endpoint appears.
                await Task.Delay(700);
                await RefreshLocalCoreAsync(showStatus: false);
            }
#if DEBUG
            if (!IsElevated && Environment.GetCommandLineArgs().Any(a => a == "--demo-audio"))
            {
                _audioEngine.StartDebugTone();
                Status("调试模式：正在合成多声道测试音（--demo-audio）。");
            }
#endif
        }
        catch (Exception ex)
        {
            Status("初始化遇到错误：" + ex.Message);
        }
    }

    // ── Options / virtual configuration ─────────────────────────────────────

    private void BuildOptions()
    {
        foreach (var layout in ChannelLayouts.VirtualLayouts)
            LayoutOptions.Add(new SelectableOption(layout.Id, layout.Name, layout.Description, SelectLayout));
        foreach (var rate in ChannelLayouts.SampleRates)
            SampleRateOptions.Add(new SelectableOption(
                rate.ToString(), ChannelLayouts.SampleRateLabel(rate), ChannelLayouts.SampleRateLongLabel(rate), SelectRate));
    }

    private void SelectLayout(SelectableOption option)
    {
        _selectedLayout = ChannelLayouts.Get(option.Key);
        UpdateVirtualSelectionUi();
    }

    private void SelectRate(SelectableOption option)
    {
        if (!int.TryParse(option.Key, out var rate)) return;
        if (!ChannelLayouts.IsKnownSampleRate(rate)) return;
        _selectedRate = rate;
        UpdateVirtualSelectionUi();
    }

    private void UpdateVirtualSelectionUi()
    {
        foreach (var option in LayoutOptions)
        {
            var layout = ChannelLayouts.Get(option.Key);
            option.IsSelected = layout.Id == _selectedLayout.Id;
            option.IsEnabled = ChannelLayouts.IsSupported(layout, _selectedRate);
        }
        foreach (var option in SampleRateOptions)
        {
            if (!int.TryParse(option.Key, out var rate)) continue;
            option.IsSelected = rate == _selectedRate;
            option.IsEnabled = ChannelLayouts.IsSupported(_selectedLayout, rate);
        }

        HasPendingVirtualConfig = _selectedLayout.Id != _activeLayout.Id || _selectedRate != _activeRate;
        UpdateApplyButton();
    }

    private void UpdateApplyButton()
    {
        var busy = _virtualOperationRunning || IsVirtualBusy;
        ApplyButtonText = HasPendingVirtualConfig ? (busy ? "正在重建…" : "应用并重建") : "已应用";
        CanApplyVirtualConfig = HasPendingVirtualConfig && !busy;
    }

    private void UpdateVirtualSummary()
    {
        VirtualStageTitle = _activeLayout.Name;
        VirtualFormatSummary = $"{_activeLayout.Name} {ChannelLayouts.SampleRateLabel(_activeRate)} 16-bit PCM";
        FormatDetail = $"{_activeLayout.ChannelCount} 声道 {ChannelLayouts.SampleRateLongLabel(_activeRate)} USB UAC1";
    }

    [RelayCommand]
    private async Task ApplyVirtualAsync()
    {
        if (_virtualOperationRunning || IsVirtualBusy) return;
        if (!ChannelLayouts.IsSupported(_selectedLayout, _selectedRate))
        {
            Status("当前声道布局与采样率组合超出 USB 等时包限制。");
            return;
        }

        var oldLayout = _activeLayout;
        var newLayout = _selectedLayout;
        var newRate = _selectedRate;
        if (oldLayout.Id == newLayout.Id && _activeRate == newRate)
        {
            UpdateVirtualSelectionUi();
            return;
        }

        var label = $"{newLayout.Name} {ChannelLayouts.SampleRateLabel(newRate)}";
        var layoutChanged = oldLayout.Id != newLayout.Id;

        // Persist first, then remap routes by speaker role so 4.0 -> 5.1 keeps
        // the rear speakers wired to the rear virtual channels.
        _settings.LayoutId = newLayout.Id;
        _settings.SampleRate = newRate;
        _store.Save(_settings);

        if (layoutChanged)
        {
            var remapped = RouteRemapper.Remap(oldLayout, newLayout, _routes.Snapshot());
            _activeLayout = newLayout;
            _activeRate = newRate;
            _routes.ReplaceAll(remapped);
        }
        else
        {
            _activeLayout = newLayout;
            _activeRate = newRate;
        }

        RebuildVirtualChannels();
        UpdateVirtualSummary();
        UpdateVirtualSelectionUi();
        ApplyRoutesToUi();
        PersistRoutes();

        if (!IsElevated)
        {
            _audioEngine.ApplyExternalFormat(newLayout.ChannelCount, newRate);
            _lastWebUiSignature = "";
            RebuildWebDeviceVms();
            Status($"预览模式：已应用 {label}（未创建虚拟声卡）");
            UpdateVirtualStateUi();
            return;
        }

        _virtualOperationRunning = true;
        UpdateApplyButton();
        Status($"正在重建虚拟声卡：{label}…");

        bool ok;
        try
        {
            ok = await _virtualDevice.ApplyAsync(newLayout, newRate, elevated: true);
        }
        finally
        {
            _virtualOperationRunning = false;
        }

        UpdateVirtualStateUi();
        Status(ok ? $"虚拟声卡已就绪：{label}" : "虚拟声卡重建失败，请查看右侧状态说明。");
    }

    [RelayCommand]
    private async Task RetryVirtualAsync()
    {
        if (_virtualOperationRunning || !IsElevated) return;
        _virtualOperationRunning = true;
        UpdateVirtualStateUi();
        UpdateApplyButton();
        Status("正在重试创建虚拟声卡…");
        bool ok;
        try
        {
            ok = await _virtualDevice.ApplyAsync(_activeLayout, _activeRate, elevated: true);
        }
        finally
        {
            _virtualOperationRunning = false;
        }
        UpdateVirtualStateUi();
        Status(ok ? "虚拟声卡已就绪。" : "重试失败，请查看右侧状态说明。");
    }

    private void RebuildVirtualChannels()
    {
        VirtualChannels.Clear();
        foreach (var channel in _activeLayout.Channels)
        {
            VirtualChannels.Add(new VirtualChannelViewModel(
                channel.Index, channel.Code, channel.Name, channel.EnglishName,
                channel.IsLfe, channel.StageX, channel.StageY, RemoveRoute));
        }
    }

    // ── Local devices ───────────────────────────────────────────────────────

    [RelayCommand]
    private async Task RefreshLocalDevicesAsync()
    {
        await RefreshLocalCoreAsync(showStatus: true);
    }

    private async Task RefreshLocalCoreAsync(bool showStatus)
    {
        if (_refreshingLocal) return;
        _refreshingLocal = true;
        IsRefreshingLocal = true;
        try
        {
            var changed = await Task.Run(() => _localAudio.Refresh());
            if (!_disposed) SyncLocalVolumesFromDevices();
            if (showStatus)
                Status(changed ? "已刷新本机音频输出设备。" : "本机音频输出设备没有变化。");
        }
        finally
        {
            _refreshingLocal = false;
            IsRefreshingLocal = false;
        }
    }

    private async void OnTimerTick(object? sender, EventArgs e)
    {
        if (_disposed) return;
        if (_volumesDirty) PersistVolumes();
        if (_pollRunning || _refreshingLocal) return;
        _pollRunning = true;
        try
        {
            await Task.Run(() => _localAudio.Refresh());
            if (!_disposed) SyncLocalVolumesFromDevices();
        }
        catch { }
        finally
        {
            _pollRunning = false;
        }
    }

    private void SyncLocalVolumesFromDevices()
    {
        foreach (var group in LocalDevices)
        {
            foreach (var card in group.Channels)
            {
                if (card.Kind != DestinationKind.Local) continue;
                var volume = _localAudio.GetChannelVolume(card.DeviceId, card.ChannelIndex);
                card.UpdateVolumeFromDevice(volume * 100.0);
            }
        }
    }

    private void OnLocalDevicesChanged()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (!_disposed) RebuildLocalDeviceVms();
        });
    }

    private void RebuildLocalDeviceVms()
    {
        var devices = _localAudio.Devices;
        var signature = string.Join("\n", devices.Select(d => d.Signature));
        if (signature == _lastLocalUiSignature) return;
        _lastLocalUiSignature = signature;

        LocalDevices.Clear();
        var totalChannels = 0;
        foreach (var device in devices)
        {
            var cards = device.ChannelDefinitions.Select(ch => new ChannelCardViewModel(
                DestinationKind.Local, device.Id, device.ShortName,
                ch.Index, ch.Code, ch.Name, ch.EnglishName,
                Math.Round(_localAudio.GetChannelVolume(device.Id, ch.Index) * 100.0),
                OnChannelVolumeChanged)).ToList();

            LocalDevices.Add(new DeviceGroupViewModel(
                "本机输出",
                isWeb: false,
                isAudioReady: true,
                device.Id,
                glyph: "本机",
                title: device.Name,
                routeName: device.ShortName,
                subtitle: device.FormatLabel,
                tag: "本机输出",
                channels: cards));
            totalChannels += cards.Count;
        }

        HasLocalDevices = LocalDevices.Count > 0;
        LocalDeviceSummary = $"{LocalDevices.Count} 台设备 {totalChannels} 声道";
        LocalEmptyHint = "未检测到活动的本机音频输出设备。请确认扬声器或耳机已连接后点击刷新。";
        ApplyRoutesToUi();
    }

    // ── Web clients ─────────────────────────────────────────────────────────

    private void OnWebClientsChanged()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (!_disposed) RebuildWebDeviceVms();
        });
    }

    private void RebuildWebDeviceVms()
    {
        var clients = _webServer.GetClients();
        var signature = _activeRate + "|" + string.Join("|", clients.Select(c =>
            $"{c.Id}:{c.Name}:{c.Channels}:{c.RemoteAddress}:{c.AudioReady}"));
        if (signature == _lastWebUiSignature) return;
        _lastWebUiSignature = signature;

        WebDevices.Clear();
        var totalChannels = 0;
        foreach (var client in clients)
        {
            var definitions = ChannelLayouts.ForWebChannels(client.Channels);
            var cards = definitions.Select(ch => new ChannelCardViewModel(
                DestinationKind.Web, client.Id, client.Name,
                ch.Index, ch.Code, ch.Name, ch.EnglishName,
                _volumes.Get(DestinationKind.Web, client.Id, ch.Index) * 100.0,
                OnChannelVolumeChanged)).ToList();

            WebDevices.Add(new DeviceGroupViewModel(
                "网页设备",
                isWeb: true,
                isAudioReady: client.AudioReady,
                client.Id,
                glyph: "网页",
                title: client.Name,
                routeName: client.Name,
                subtitle: $"{client.RemoteAddress} {client.Channels} 声道 {ChannelLayouts.SampleRateLabel(_activeRate)} PCM 流",
                tag: client.AudioReady ? "音频已启用" : "待启用音频",
                channels: cards));
            totalChannels += cards.Count;
        }

        HasWebDevices = WebDevices.Count > 0;
        WebDeviceSummary = $"{WebDevices.Count} 台设备 {totalChannels} 声道";
        ApplyRoutesToUi();
    }

    // ── Routing ─────────────────────────────────────────────────────────────

    /// <summary>Called by the drag-drop handler on the window. Returns false if
    /// the dragged source no longer exists.</summary>
    public bool AssignRoute(int virtualChannelIndex, ChannelDragPayload payload)
    {
        if (virtualChannelIndex < 0 || virtualChannelIndex >= _activeLayout.ChannelCount) return false;
        var virtualChannel = _activeLayout.FindChannel(virtualChannelIndex);
        if (virtualChannel == null) return false;

        var groups = payload.Kind == DestinationKind.Local ? LocalDevices : WebDevices;
        var group = groups.FirstOrDefault(g => g.DeviceId == payload.DeviceId);
        var card = group?.Channels.FirstOrDefault(c => c.ChannelIndex == payload.ChannelIndex);
        if (group == null || card == null)
        {
            Status("无法映射：源声道已离线，请重新拖动。");
            return false;
        }

        var route = new AudioRoute
        {
            VirtualChannel = virtualChannelIndex,
            Kind = payload.Kind,
            DeviceId = payload.DeviceId,
            DestinationChannel = payload.ChannelIndex,
        };
        var changed = _routes.Assign(route);
        Status(changed
            ? $"已映射 {group.RouteName} {card.Code} {card.Name} → {virtualChannel.Code} {virtualChannel.Name}"
            : $"映射已存在：{virtualChannel.Code} {virtualChannel.Name}");
        return true;
    }

    private void RemoveRoute(int virtualChannelIndex)
    {
        var channel = _activeLayout.FindChannel(virtualChannelIndex);
        if (_routes.RemoveVirtualChannel(virtualChannelIndex))
            Status($"已断开 {channel?.Code} {channel?.Name} 的路由。".Replace("  ", " "));
    }

    [RelayCommand]
    private void ClearRoutes()
    {
        if (_routes.Count == 0) return;
        _routes.Clear();
        Status("已清空全部路由。");
    }

    private void OnRoutesChanged()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_disposed) return;
            ApplyRoutesToUi();
            PersistRoutes();
        });
    }

    private void PersistRoutes()
    {
        _settings.Routes = _routes.Snapshot().ToList();
        _store.Save(_settings);
    }

    private void OnChannelVolumeChanged(ChannelCardViewModel card, double percent)
    {
        if (_disposed) return;
        var volume = (float)Math.Clamp(percent / 100.0, 0.0, 1.0);
        if (card.Kind == DestinationKind.Local)
        {
            // Local cards drive the real Windows endpoint volume instead of
            // applying a software gain in the mixer.
            _localAudio.SetChannelVolume(card.DeviceId, card.ChannelIndex, volume);
            return;
        }
        if (_volumes.Set(card.Kind, card.DeviceId, card.ChannelIndex, volume))
            _volumesDirty = true;
    }

    private void PersistVolumes()
    {
        _settings.Volumes = _volumes.Snapshot()
            .Where(v => v.Kind == DestinationKind.Web)
            .ToList();
        _store.Save(_settings);
        _volumesDirty = false;
    }

    private sealed record DestinationInfo(string RouteName, string FullTitle, string ChannelCode, string ChannelName);

    private bool TryResolveDestination(AudioRoute route, out DestinationInfo? info)
    {
        info = null;
        if (route.Kind == DestinationKind.Local)
        {
            var group = LocalDevices.FirstOrDefault(g => !g.IsWeb && g.DeviceId == route.DeviceId);
            if (group == null || route.DestinationChannel < 0 || route.DestinationChannel >= group.Channels.Count) return false;
            var channel = group.Channels[route.DestinationChannel];
            info = new DestinationInfo(group.RouteName, group.Title, channel.Code, channel.Name);
            return true;
        }
        else
        {
            var group = WebDevices.FirstOrDefault(g => g.IsWeb && g.DeviceId == route.DeviceId);
            if (group == null || route.DestinationChannel < 0 || route.DestinationChannel >= group.Channels.Count) return false;
            var channel = group.Channels[route.DestinationChannel];
            info = new DestinationInfo(group.RouteName, group.Title, channel.Code, channel.Name);
            return true;
        }
    }

    /// <summary>Rebuilds route badges, stage nodes and the routing table from
    /// the RouteTable and the current device lists.</summary>
    private void ApplyRoutesToUi()
    {
        var routes = _routes.Snapshot();
        var valid = new Dictionary<int, AudioRoute>();
        foreach (var route in routes)
            if (route.VirtualChannel >= 0 && route.VirtualChannel < _activeLayout.ChannelCount)
                valid[route.VirtualChannel] = route;

        // Badges on every physical channel card: which virtual channel(s) feed it?
        foreach (var group in WebDevices.Concat(LocalDevices))
        {
            foreach (var card in group.Channels)
            {
                var sources = new List<string>();
                foreach (var route in valid.Values)
                {
                    if (route.Kind != card.Kind || route.DeviceId != card.DeviceId || route.DestinationChannel != card.ChannelIndex)
                        continue;
                    var virtualChannel = _activeLayout.FindChannel(route.VirtualChannel);
                    if (virtualChannel != null) sources.Add(virtualChannel.Code);
                }
                sources.Sort(StringComparer.Ordinal);
                card.IsMapped = sources.Count > 0;
                card.UsageText = sources.Count == 0 ? "未映射" : "← " + string.Join(" ", sources);
            }
        }

        ActiveRoutes.Clear();
        foreach (var node in VirtualChannels)
        {
            if (!valid.TryGetValue(node.Index, out var route) || !TryResolveDestination(route, out var info) || info == null)
            {
                node.ClearRoute();
                continue;
            }

            var full = $"{node.Code} {node.Name} → {info.FullTitle} {info.ChannelCode} {info.ChannelName}";
            node.SetRoute($"{info.RouteName} {info.ChannelCode} {info.ChannelName}", full);
            var virtualChannelIndex = node.Index;
            ActiveRoutes.Add(new RouteRowViewModel(
                virtualChannelIndex,
                node.Code,
                node.Name,
                info.RouteName,
                $"{info.ChannelCode} {info.ChannelName}",
                full,
                RemoveRoute));
        }

        HasActiveRoutes = ActiveRoutes.Count > 0;
        CanClearRoutes = ActiveRoutes.Count > 0;
        RoutedSummary = $"{ActiveRoutes.Count} / {_activeLayout.ChannelCount} 已连接";
        OnPropertyChanged(nameof(TrayToolTip));
    }

    // ── Access bar / NIC ────────────────────────────────────────────────────

    partial void OnSelectedNicChanged(NicOption? value)
    {
        if (_suppressNicChange || value == null || !_initialized || _disposed) return;
        _settings.PreferredNicId = value.Id;
        _store.Save(_settings);
        _ = RestartServerAsync();
    }

    [RelayCommand]
    private void RefreshNics() => ReloadNicOptions(triggerRestart: true);

    private void ReloadNicOptions(bool triggerRestart)
    {
        var previous = SelectedNic;
        var options = NetworkService.GetOptions();
        var pick = previous != null
            ? options.FirstOrDefault(o => o.Id == previous.Id && o.Address == previous.Address)
            : null;
        pick ??= NetworkService.FindPreferred(options, _settings.PreferredNicId) ?? options.FirstOrDefault();

        _suppressNicChange = true;
        try
        {
            NicOptions.Clear();
            foreach (var option in options) NicOptions.Add(option);
            SelectedNic = pick;
            if (pick != null)
            {
                _settings.PreferredNicId = pick.Id;
                _store.Save(_settings);
            }
        }
        finally
        {
            _suppressNicChange = false;
        }

        var changed = previous == null || pick == null || previous.Id != pick.Id || previous.Address != pick.Address;
        if (triggerRestart)
        {
            if (changed) _ = RestartServerAsync();
            else Status("网卡列表已刷新。");
        }
    }

    private async Task RestartServerAsync()
    {
        await _serverGate.WaitAsync();
        try
        {
            if (_disposed) return;
            var nic = SelectedNic;
            if (nic == null || !IPAddress.TryParse(nic.Address, out var address))
            {
                IsServerOnline = false;
                IsServerError = true;
                ServerStatusText = "离线";
                ServerStatusDetail = "没有可用的网卡地址";
                return;
            }

            IsSwitchingNic = true;
            UpdateServerStatusUi();
            Status($"正在 {nic.Name} ({nic.Address}) 上启动网页服务…");
            WebServerStartResult result;
            try
            {
                result = await _webServer.RestartAsync(address, _settings.Port, portAttempts: 20);
            }
            catch (Exception ex)
            {
                result = new WebServerStartResult(false, _settings.Port, ex.Message);
            }

            if (result.Success)
            {
                if (_settings.Port != result.Port)
                {
                    _settings.Port = result.Port;
                    _store.Save(_settings);
                }
                Status($"网页服务已启动：{_webServer.Url}");
            }
            else
            {
                Status("网页服务启动失败：" + (result.Error ?? "未知错误"));
            }

            IsSwitchingNic = false;
            UpdateServerStatusUi();
            if (_webServer.IsRunning) UpdateUrlAndQr(force: true);
            else
            {
                Url = "";
                QrImage = null;
                HasQrCode = false;
            }
        }
        finally
        {
            IsSwitchingNic = false;
            _serverGate.Release();
            UpdateServerStatusUi();
        }
    }

    private void UpdateUrlAndQr(bool force)
    {
        var url = _webServer.Url ?? "";
        if (!force && url == Url) return;
        Url = url;
        QrImage = QrCodeService.Create(url);
        HasQrCode = QrImage != null;
    }

    private void OnWebServerStateChanged()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_disposed) return;
            UpdateServerStatusUi();
            if (!IsSwitchingNic && _webServer.IsRunning) UpdateUrlAndQr(force: false);
        });
    }

    private void UpdateServerStatusUi()
    {
        if (IsSwitchingNic)
        {
            IsServerOnline = false;
            IsServerError = false;
            IsServerSwitching = true;
            ServerStatusText = "切换中";
            ServerStatusDetail = "正在重新绑定网页服务…";
        }
        else if (_webServer.IsRunning)
        {
            IsServerOnline = true;
            IsServerError = false;
            IsServerSwitching = false;
            ServerStatusText = "在线";
            ServerStatusDetail = $"正在监听 {_webServer.BoundAddress}:{_webServer.Port}";
        }
        else
        {
            IsServerOnline = false;
            IsServerSwitching = false;
            IsServerError = true;
            ServerStatusText = "离线";
            ServerStatusDetail = _webServer.LastError ?? "网页服务尚未启动";
        }

        OnPropertyChanged(nameof(TrayToolTip));
    }

    [RelayCommand]
    private void OpenInBrowser()
    {
        // Prefer the loopback origin: browsers treat http://127.0.0.1 as a
        // secure context, which enables the Screen Wake Lock API on this PC.
        var target = _webServer.LocalUrl ?? Url;
        if (string.IsNullOrEmpty(target)) return;
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Status("无法打开浏览器：" + ex.Message);
        }
    }

    /// <summary>Called by the main window right before it hides into the tray.</summary>
    public void NotifyHiddenToTray()
    {
        Status("窗口已隐藏到托盘 VSMN 仍在后台运行 点击托盘图标恢复界面");
    }

    /// <summary>Called by the window after it has put the URL on the clipboard.</summary>
    public void NotifyUrlCopied()
    {
        CopyButtonText = "已复制";
        Status($"已复制链接：{Url}");
        _ = ResetCopyLabelAsync();
    }

    private async Task ResetCopyLabelAsync()
    {
        await Task.Delay(1500);
        if (!_disposed) CopyButtonText = "复制链接";
    }

    // ── Virtual device state ────────────────────────────────────────────────

    private void OnVirtualDeviceStateChanged()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (!_disposed) UpdateVirtualStateUi();
        });
    }

    private void OnVirtualStreamingChanged()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (!_disposed) UpdateVirtualStateUi();
        });
    }

    private void OnVirtualFormatApplied(int channels, int rate)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_disposed) return;
            UpdateVirtualStateUi();
            _lastWebUiSignature = "";
            RebuildWebDeviceVms();
        });
    }

    private void UpdateVirtualStateUi()
    {
        var state = _virtualDevice.State;
        var detail = _virtualDevice.StatusDetail;
        if (!IsElevated && state == VirtualDeviceState.Idle)
        {
            state = VirtualDeviceState.NotElevated;
            detail = "未以管理员身份运行：不创建 GKMD 虚拟声卡。可在预览模式中测试声道布局、网页设备和路由界面。";
        }

        IsVirtualBusy = state is VirtualDeviceState.CheckingDriver
            or VirtualDeviceState.InstallingDriver
            or VirtualDeviceState.Creating
            or VirtualDeviceState.Rebuilding;
        IsVirtualOnline = state == VirtualDeviceState.Running;
        IsVirtualWarning = state is VirtualDeviceState.CheckingDriver
            or VirtualDeviceState.InstallingDriver
            or VirtualDeviceState.Creating
            or VirtualDeviceState.Rebuilding
            or VirtualDeviceState.RebootRequired
            or VirtualDeviceState.NotElevated;
        IsVirtualError = state == VirtualDeviceState.Failed;
        CanRetryVirtual = state == VirtualDeviceState.Failed && IsElevated && !_virtualOperationRunning;

        VirtualStatusTitle = state switch
        {
            VirtualDeviceState.Idle => "准备中",
            VirtualDeviceState.CheckingDriver => "检查驱动",
            VirtualDeviceState.InstallingDriver => "安装驱动",
            VirtualDeviceState.Creating => "正在创建",
            VirtualDeviceState.Rebuilding => "正在重建",
            VirtualDeviceState.Running => _virtualDevice.IsStreaming ? "正在输出" : "运行中",
            VirtualDeviceState.RebootRequired => "需要重启",
            VirtualDeviceState.NotElevated => "预览模式",
            VirtualDeviceState.Failed => "不可用",
            _ => "未知",
        };
        VirtualStatusDetail = detail;
        ShowVirtualStatusDetail = state is not (VirtualDeviceState.Running or VirtualDeviceState.Idle);
        UpdateApplyButton();
    }

    private void OnSinkFaulted(string deviceId, string message)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_disposed) return;
            var device = _localAudio.FindDevice(deviceId);
            Status($"本地输出失败：{device?.ShortName ?? deviceId} — {message}");
        });
    }

    // ── Misc ────────────────────────────────────────────────────────────────

    private void Status(string message)
    {
        StatusMessage = message;
        StatusTime = DateTime.Now.ToString("HH:mm:ss");
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        try { PersistRoutes(); } catch { }
        try { if (_volumesDirty) PersistVolumes(); } catch { }

        _timer.Stop();
        _timer.Tick -= OnTimerTick;
        _routes.Changed -= OnRoutesChanged;
        _virtualDevice.StateChanged -= OnVirtualDeviceStateChanged;
        _virtualDevice.StreamingChanged -= OnVirtualStreamingChanged;
        _virtualDevice.FormatApplied -= OnVirtualFormatApplied;
        _webServer.StateChanged -= OnWebServerStateChanged;
        _webServer.ClientsChanged -= OnWebClientsChanged;
        _localAudio.DevicesChanged -= OnLocalDevicesChanged;
        _audioEngine.SinkFaulted -= OnSinkFaulted;

        try { _audioEngine.Dispose(); } catch { }
        try { _virtualDevice.Dispose(); } catch { }
        try { _webServer.DisposeAsync().AsTask().Wait(2000); } catch { }
    }
}
