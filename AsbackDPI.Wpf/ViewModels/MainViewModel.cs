using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using AsbackDPI.Core;
using AsbackDPI.Core.Diagnostics;
using AsbackDPI.Core.Engine;
using AsbackDPI.Core.Models;
using AsbackDPI.Core.Proxy;
using AsbackDPI.Wpf.Themes;

namespace AsbackDPI.Wpf.ViewModels
{
    public sealed class ChoiceOption<T>
    {
        public string Label { get; init; } = "";
        public T Value { get; init; } = default!;
    }

    public class TrafficHistoryBar : INotifyPropertyChanged
    {
        private double _height = 8;
        private bool _isActive;

        public double Height
        {
            get => _height;
            set { _height = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Height))); }
        }

        public bool IsActive
        {
            get => _isActive;
            set { _isActive = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsActive))); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public class TrafficLogItem
    {
        public string Time { get; set; } = "";
        public string Host { get; set; } = "";
        public bool IsDpi { get; set; }
        public string ActionBadge { get; set; } = "";
        public string BadgeBackground { get; set; } = "#27272A";
        public string BadgeForeground { get; set; } = "#A1A1AA";
    }

    public class QuickFeedRow
    {
        public string Service { get; set; } = "";
        public string Latency { get; set; } = "-- ms";
        public string Status { get; set; } = "HAZIR";
        public string BadgeBg { get; set; } = "#082E1E";
        public string BadgeFg { get; set; } = "#00E676";
    }

    public class MainViewModel : INotifyPropertyChanged
    {
        private readonly AsbackService _service;
        private readonly DispatcherTimer _statsTimer;
        private readonly DispatcherTimer _watcherTimer;
        private readonly NetworkTrafficMonitor _netMonitor = new();
        private readonly AppWatcherService _appWatcher = new();

        private DateTime? _connectedSinceUtc;
        private int _pingCounter;
        private int _liveFeedGeneration;
        private bool _isStartupInitialized;

        private string _currentTab = "Dashboard";
        private bool _isExpanded = true;
        private bool _isRunning;
        private bool _isConnecting;

        private string _statusText = "Koruma kapalı";
        private string _statusSubtext = "Başlatmak için korumayı açın. Banka ve e-Devlet trafiği doğrudan kalır.";
        private string _powerButtonText = "Başlat";
        private string _sessionUptime = "00:00:00";

        private long _totalRequests;
        private long _dpiRequests;
        private long _directRequests;
        private string _dataTransferred = "0 B";
        private string _livePing = "-- ms";
        private string _downloadSpeedText = "0 KB/s";
        private string _uploadSpeedText = "0 KB/s";
        private double _smoothedDlMbps;
        private double _smoothedUlMbps;
        private double _downloadGaugeNorm = 0.04;
        private double _uploadGaugeNorm = 0.04;
        private double _downloadNeedleAngle = -112;
        private double _uploadNeedleAngle = -112;
        private string _downloadMbpsValue = "00.00";
        private string _uploadMbpsValue = "00.00";

        private string _ispTitle = "Sağlayıcı Algılanıyor...";
        private string _ispPresetDesc = "En uygun DPI profili taranıyor...";
        private bool _driverLockedWarningVisible;
        private string _driverLockedWarningText = "";

        private string _statusToast = "";
        private bool _isToastVisible;

        private string _searchQuery = "";
        private RulePackage? _selectedPackage;
        private string _newDomainInput = "";

        private bool _isTesting;
        private string _testStatusMessage = "Doğrulama testi başlatılmaya hazır";
        private string _customTestUrl = "https://discord.com";
        private string _selectedQuickUrl = "https://www.vakifbank.com.tr";

        private bool _isDiscordDetected;
        private bool _isRobloxDetected;

        private StartupStatusInfo _startupStatus = new();
        private NetworkInfoResult _networkInfo = new();

        public event Action<string, string>? OnBalloonRequested;
        public event Action<bool>? OnExpandedStateChanged;
        public event Action? OnAnimationsRefreshRequested;

        public ObservableCollection<TrafficLogItem> TrafficLogs { get; } = new();
        public ObservableCollection<QuickFeedRow> QuickTrafficFeed { get; } = new();
        public ObservableCollection<RulePackage> Packages => _service.Config.Packages;
        public ObservableCollection<RulePackage> FilteredPackages { get; } = new();
        public ObservableCollection<DiagnosticResult> DiagnosticResults { get; } = new();
        public ObservableCollection<DnsLatencyResult> DnsResults { get; } = new();
        public ObservableCollection<string> QuickTargets { get; } = new(DiagnosticService.QuickTestTargets);
        public ObservableCollection<TrafficHistoryBar> TrafficHistoryBars { get; } = new();

        public IReadOnlyList<ChoiceOption<DpiEngineType>> EngineTypeOptions { get; } = new[]
        {
            new ChoiceOption<DpiEngineType> { Label = "WinDivert Çekirdek (Discord Ses + Oyun Tam Destek)", Value = DpiEngineType.WinDivertKernel },
            new ChoiceOption<DpiEngineType> { Label = "Sürücüsüz Portatif Proxy (Reboot Gerektirmez)", Value = DpiEngineType.UserSpaceProxy }
        };

        public IReadOnlyList<ChoiceOption<IspPreset>> IspPresetOptions { get; } = new[]
        {
            new ChoiceOption<IspPreset> { Label = "Otomatik ISS Algılama", Value = IspPreset.AutoDetect },
            new ChoiceOption<IspPreset> { Label = "Türk Telekom / TürkNet (-5 --set-ttl 5)", Value = IspPreset.TurkTelekom_Ttl5 },
            new ChoiceOption<IspPreset> { Label = "Turkcell Superonline (-5)", Value = IspPreset.Superonline_NoTtl },
            new ChoiceOption<IspPreset> { Label = "Turkcell Superonline Auto-TTL (-5 --auto-ttl)", Value = IspPreset.Superonline_AutoTtl },
            new ChoiceOption<IspPreset> { Label = "Vodafone / Mobil (-p -r -s -f 2 -e 2 --native-frag)", Value = IspPreset.Vodafone_Aggressive },
            new ChoiceOption<IspPreset> { Label = "Mobil Hotspot / 4G Modem (NAT Uyumlu --native-frag)", Value = IspPreset.MobileHotspot_NativeFrag },
            new ChoiceOption<IspPreset> { Label = "Özel Parametreler", Value = IspPreset.Custom }
        };

        public IReadOnlyList<ChoiceOption<DnsProvider>> DnsProviderOptions { get; } = new[]
        {
            new ChoiceOption<DnsProvider> { Label = "Cloudflare DoH (1.1.1.1)", Value = DnsProvider.Cloudflare },
            new ChoiceOption<DnsProvider> { Label = "Google DoH (8.8.8.8)", Value = DnsProvider.Google },
            new ChoiceOption<DnsProvider> { Label = "Quad9 DoH (9.9.9.9)", Value = DnsProvider.Quad9 },
            new ChoiceOption<DnsProvider> { Label = "Sistem Varsayılan DNS", Value = DnsProvider.System }
        };

        public AppConfig Config => _service.Config;

        public MainViewModel()
        {
            _service = new AsbackService();

            for (int i = 0; i < 22; i++)
            {
                TrafficHistoryBars.Add(new TrafficHistoryBar { Height = 6, IsActive = false });
            }

            RefreshFilteredPackages();
            RefreshStartupStatus();
            RefreshMobileBridge();

            _service.ProxyServer.OnTrafficLogged += OnTrafficLogged;
            _service.OnEngineStateChanged += OnEngineStateChanged;

            _statsTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _statsTimer.Tick += (s, e) => RefreshStats();
            _statsTimer.Start();

            _watcherTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _watcherTimer.Tick += async (s, e) => await PollAppWatcherAsync();
            _watcherTimer.Start();

            ToggleEngineCommand = new RelayCommand(async () => await ToggleEngineAsync());
            NavigateCommand = new RelayCommand(param => NavigateTo(param?.ToString() ?? "Dashboard"));
            ToggleExpandCommand = new RelayCommand(() => SetExpanded(!IsExpanded));

            SetThemeCommand = new RelayCommand(param => ApplyTheme(param?.ToString()));
            CycleThemeCommand = new RelayCommand(() => ApplyTheme(ThemeManager.GetNextTheme(CurrentTheme)));

            TogglePackageCommand = new RelayCommand(param => TogglePackage(param as RulePackage));
            TogglePackageExpandCommand = new RelayCommand(param => TogglePackageExpand(param as RulePackage));
            AddDomainToPackageCommand = new RelayCommand(param => AddDomainToPackage(param as RulePackage));
            RemoveDomainFromPackageCommand = new RelayCommand(param => RemoveDomainFromPackage(param as string));
            SaveAllRulesCommand = new RelayCommand(SaveAllSettings);
            SetSmartModeCommand = new RelayCommand(() => SetRoutingMode(RoutingMode.SmartBlacklist));
            SetGlobalModeCommand = new RelayCommand(() => SetRoutingMode(RoutingMode.GlobalProtected));

            RunAllDiagnosticsCommand = new RelayCommand(async () => await RunAllDiagnosticsAsync());
            RunBankingSuiteCommand = new RelayCommand(async () => await RunBankingSuiteAsync());
            RunGamingSuiteCommand = new RelayCommand(async () => await RunGamingSuiteAsync());
            RunBlockedSuiteCommand = new RelayCommand(async () => await RunBlockedSuiteAsync());
            RunDnsBenchmarkCommand = new RelayCommand(async () => await RunDnsBenchmarkAsync());
            RunCustomTestCommand = new RelayCommand(async () => await RunCustomTestAsync());
            EmergencyResetCommand = new RelayCommand(EmergencyReset);
            ForceResetDriverCommand = new RelayCommand(ForceResetDriver);

            RefreshMobileBridgeCommand = new RelayCommand(RefreshMobileBridge);
            CopyPacUrlCommand = new RelayCommand(() => CopyToClipboard(MobilePacUrl, "PAC URL panoya kopyalandı."));
            CopyProxyAddressCommand = new RelayCommand(() => CopyToClipboard(MobileProxyAddress, "Proxy adresi panoya kopyalandı."));
            ClearLogsCommand = new RelayCommand(() => TrafficLogs.Clear());
            RepairStartupCommand = new RelayCommand(RepairStartupRegistration);

            _ = FetchIspAndHealthAsync();
            _ = RefreshLiveFeedAsync();
        }

        public async Task RefreshLiveFeedAsync()
        {
            int generation = Interlocked.Increment(ref _liveFeedGeneration);
            var probes = new (string Host, string Url, bool IsBypass)[]
            {
                ("discord.com", "https://discord.com", true),
                ("roblox.com", "https://www.roblox.com", true),
                ("vakifbank.com.tr", "https://www.vakifbank.com.tr", false),
                ("steampowered.com", "https://store.steampowered.com", false)
            };

            var results = new List<(string Host, bool IsBypass, bool Success, long LatencyMs)>();
            foreach (var (host, url, isBypass) in probes)
            {
                var res = await _service.Diagnostics.TestSingleUrlAsync(host, url, "Probe");
                results.Add((host, isBypass, res.Success, res.LatencyMs));
            }

            System.Windows.Application.Current?.Dispatcher.Invoke(() =>
            {
                if (generation != _liveFeedGeneration) return;
                bool running = IsRunning;
                QuickTrafficFeed.Clear();
                foreach (var result in results)
                {
                    bool protectedRoute = result.Success && result.IsBypass && running;
                    QuickTrafficFeed.Add(new QuickFeedRow
                    {
                        Service = result.Host,
                        Latency = result.Success ? $"{result.LatencyMs} ms" : "Hata",
                        Status = !result.Success ? "Engel" : (protectedRoute ? "Korumalı" : "Doğrudan"),
                        BadgeBg = result.Success ? "#082E1E" : "#35111E",
                        BadgeFg = result.Success ? "#00E676" : "#EF4444"
                    });
                }
            });
        }

        public async Task InitializeOnLaunchAsync(bool isSmokeTest = false)
        {
            if (_isStartupInitialized || isSmokeTest) return;
            _isStartupInitialized = true;

            if (Config.AutoStartWithWindows && !_startupStatus.IsHealthy)
            {
                _startupStatus = WindowsStartupManager.SetAutoStart(true);
                RefreshStartupBindings();
            }

            if (Config.AutoConnectOnLaunch && !IsRunning && !IsConnecting)
            {
                if (Config.Preset == IspPreset.AutoDetect)
                {
                    await Task.WhenAny(_service.EnsureIspDetectedAsync(), Task.Delay(2500));
                }
                else
                {
                    await Task.Delay(250);
                }
                await StartEngineAsync(silentOnError: true);
            }
        }

        private void NavigateTo(string tab)
        {
            if (string.Equals(tab, "Dashboard", StringComparison.OrdinalIgnoreCase))
            {
                CurrentTab = "Dashboard";
                return;
            }

            if (!IsExpanded)
            {
                SetExpanded(true);
            }
            CurrentTab = tab;
        }

        private void SetExpanded(bool expanded)
        {
            if (_isExpanded == expanded) return;
            _isExpanded = expanded;
            OnPropertyChanged(nameof(IsExpanded));
            OnPropertyChanged(nameof(ExpandToggleLabel));

            if (!expanded)
            {
                CurrentTab = "Dashboard";
            }

            OnExpandedStateChanged?.Invoke(expanded);
        }

        public void ApplyTheme(string? themeKey)
        {
            if (string.IsNullOrWhiteSpace(themeKey)) return;
            ThemeManager.ApplyTheme(themeKey);
            Config.ThemePreset = themeKey;
            _service.SaveConfig();
            OnPropertyChanged(nameof(CurrentTheme));
            OnPropertyChanged(nameof(CurrentThemeDisplay));
            OnAnimationsRefreshRequested?.Invoke();
            ShowToast($"Tema değiştirildi: {CurrentThemeDisplay}");
        }

        private async Task PollAppWatcherAsync()
        {
            var snap = await Task.Run(() => _appWatcher.Poll());
            IsDiscordDetected = snap.IsDiscordRunning;
            IsRobloxDetected = snap.IsRobloxRunning;
            OnPropertyChanged(nameof(AppWatcherSummary));
            RaiseServiceStatus();

            if (Config.AutoProtectOnTargetAppLaunch && snap.NewlyDetectedApps.Length > 0 && !IsRunning && !IsConnecting)
            {
                string appNames = string.Join(" & ", snap.NewlyDetectedApps);
                bool started = await StartEngineAsync(silentOnError: true);
                if (started)
                {
                    string msg = $"{appNames} algılandı — DPI Koruması otomatik başlatıldı!";
                    ShowToast(msg);
                    OnBalloonRequested?.Invoke("ASBACK DPI // AKILLI KORUMA", msg);
                }
            }
        }

        private async Task FetchIspAndHealthAsync()
        {
            var isp = await _service.EnsureIspDetectedAsync();
            if (isp != null)
            {
                IspTitle = $"{isp.IspName}" + (string.IsNullOrWhiteSpace(isp.City) ? "" : $" ({isp.City})");
                IspPresetDesc = isp.PresetDescription;
            }
            CheckDriverLockStatus();
        }

        public void CheckDriverLockStatus()
        {
            _service.NativeRunner.CheckDriverHealth();
            if (_service.NativeRunner.DriverLocked)
            {
                DriverLockedWarningVisible = true;
                DriverLockedWarningText = "WinDivert sürücüsü önceki oturumdan kilitli (STOP_PENDING). Sürücüyü sıfırlayın veya bilgisayarı yeniden başlatın.";
            }
            else
            {
                DriverLockedWarningVisible = false;
                DriverLockedWarningText = "";
            }
        }

        public void RefreshMobileBridge()
        {
            _networkInfo = NetworkDiscovery.GetNetworkInfo(_service.Config.ProxyPort, _service.Config.PacPort);
            OnPropertyChanged(nameof(LocalIpAddress));
            OnPropertyChanged(nameof(MobilePacUrl));
            OnPropertyChanged(nameof(MobileProxyAddress));
            OnPropertyChanged(nameof(QrCodeBytes));
        }

        private void RefreshStartupStatus()
        {
            _startupStatus = WindowsStartupManager.GetStatus();
            RefreshStartupBindings();
        }

        private void RefreshStartupBindings()
        {
            OnPropertyChanged(nameof(StartupMethodText));
            OnPropertyChanged(nameof(StartupSummaryText));
            OnPropertyChanged(nameof(IsStartupHealthy));
            OnPropertyChanged(nameof(AutoStartWithWindows));
        }

        private void RepairStartupRegistration()
        {
            Config.AutoStartWithWindows = true;
            _startupStatus = WindowsStartupManager.SetAutoStart(true);
            _service.SaveConfig();
            RefreshStartupBindings();
            ShowToast("Windows başlangıç görevi (Yönetici / UAC'siz) yenilendi!");
        }

        // Properties
        public string CurrentTab
        {
            get => _currentTab;
            set { _currentTab = value; OnPropertyChanged(); }
        }

        public bool IsExpanded
        {
            get => _isExpanded;
            set => SetExpanded(value);
        }

        public string ExpandToggleLabel => IsExpanded ? "Kompakt" : "Genişlet";

        public string AppVersionText => "v3.1.1";

        public string EngineBadgeText => IsConnecting ? "Bağlanıyor" : (IsRunning ? "Çalışıyor" : "Beklemede");

        public string SidebarMetaText => $"{IspTitle}\n{LivePing} · Motor: {EngineBadgeText}";

        public string DiscordHint => IsDiscordDetected ? "Uygulama açık" : "Uygulama kapalı";
        public string RobloxHint => IsRobloxDetected ? "İstemci açık" : "İstemci bekleniyor";
        public string BankHint => IsBankRuleEnabled ? "Doğrudan rota" : "Muafiyet kapalı";
        public string DiscordChipText => !IsDiscordRuleEnabled ? "Kapalı" : (IsRunning ? "Korumalı" : (IsDiscordDetected ? "Açık" : "Bekliyor"));
        public string RobloxChipText => !IsRobloxRuleEnabled ? "Kapalı" : (IsRunning ? "Korumalı" : (IsRobloxDetected ? "Açık" : "Bekliyor"));
        public string BankChipText => IsBankRuleEnabled ? "Muaf" : "Kapalı";
        public bool DiscordChipOk => IsDiscordRuleEnabled && IsRunning;
        public bool RobloxChipOk => IsRobloxRuleEnabled && IsRunning;
        public bool BankChipOk => IsBankRuleEnabled;

        public string CurrentTheme => Config.ThemePreset;
        public string CurrentThemeDisplay => ThemeManager.GetThemeDisplayName(Config.ThemePreset);

        public void PreviewThemeWithoutSave(string themeKey)
        {
            ThemeManager.ApplyTheme(themeKey);
            Config.ThemePreset = themeKey;
            OnPropertyChanged(nameof(CurrentTheme));
            OnPropertyChanged(nameof(CurrentThemeDisplay));
        }

        public bool IsRunning
        {
            get => _isRunning;
            set { _isRunning = value; OnPropertyChanged(); OnPropertyChanged(nameof(EngineBadgeText)); OnPropertyChanged(nameof(SidebarMetaText)); RaiseServiceStatus(); }
        }

        public bool IsConnecting
        {
            get => _isConnecting;
            set { _isConnecting = value; OnPropertyChanged(); OnPropertyChanged(nameof(EngineBadgeText)); OnPropertyChanged(nameof(SidebarMetaText)); OnAnimationsRefreshRequested?.Invoke(); }
        }

        public string StatusText
        {
            get => _statusText;
            set { _statusText = value; OnPropertyChanged(); }
        }

        public string StatusSubtext
        {
            get => _statusSubtext;
            set { _statusSubtext = value; OnPropertyChanged(); }
        }

        public string PowerButtonText
        {
            get => _powerButtonText;
            set { _powerButtonText = value; OnPropertyChanged(); }
        }

        public string SessionUptime
        {
            get => _sessionUptime;
            set { _sessionUptime = value; OnPropertyChanged(); }
        }

        public long TotalRequests
        {
            get => _totalRequests;
            set { _totalRequests = value; OnPropertyChanged(); }
        }

        public long DpiRequests
        {
            get => _dpiRequests;
            set { _dpiRequests = value; OnPropertyChanged(); }
        }

        public long DirectRequests
        {
            get => _directRequests;
            set { _directRequests = value; OnPropertyChanged(); }
        }

        public string DataTransferred
        {
            get => _dataTransferred;
            set { _dataTransferred = value; OnPropertyChanged(); }
        }

        public string LivePing
        {
            get => _livePing;
            set { _livePing = value; OnPropertyChanged(); OnPropertyChanged(nameof(SidebarMetaText)); }
        }

        public string DownloadSpeedText
        {
            get => _downloadSpeedText;
            set { _downloadSpeedText = value; OnPropertyChanged(); }
        }

        public string UploadSpeedText
        {
            get => _uploadSpeedText;
            set { _uploadSpeedText = value; OnPropertyChanged(); }
        }

        public double DownloadGaugeNorm
        {
            get => _downloadGaugeNorm;
            set { _downloadGaugeNorm = value; OnPropertyChanged(); }
        }

        public double UploadGaugeNorm
        {
            get => _uploadGaugeNorm;
            set { _uploadGaugeNorm = value; OnPropertyChanged(); }
        }

        public double DownloadNeedleAngle
        {
            get => _downloadNeedleAngle;
            set { _downloadNeedleAngle = value; OnPropertyChanged(); }
        }

        public double UploadNeedleAngle
        {
            get => _uploadNeedleAngle;
            set { _uploadNeedleAngle = value; OnPropertyChanged(); }
        }

        public string DownloadMbpsValue
        {
            get => _downloadMbpsValue;
            set { _downloadMbpsValue = value; OnPropertyChanged(); }
        }

        public string UploadMbpsValue
        {
            get => _uploadMbpsValue;
            set { _uploadMbpsValue = value; OnPropertyChanged(); }
        }

        public bool IsDiscordRuleEnabled
        {
            get => Packages.FirstOrDefault(p => p.Id == "discord")?.IsEnabled ?? true;
            set
            {
                var pkg = Packages.FirstOrDefault(p => p.Id == "discord");
                if (pkg != null && pkg.IsEnabled != value)
                {
                    pkg.IsEnabled = value;
                    _service.SaveConfig();
                    OnPropertyChanged();
                    RaiseServiceStatus();
                    ShowToast($"Discord paketi {(value ? "aktif edildi" : "pasifleştirildi")}.");
                }
            }
        }

        public bool IsRobloxRuleEnabled
        {
            get => Packages.FirstOrDefault(p => p.Id == "roblox")?.IsEnabled ?? true;
            set
            {
                var pkg = Packages.FirstOrDefault(p => p.Id == "roblox");
                if (pkg != null && pkg.IsEnabled != value)
                {
                    pkg.IsEnabled = value;
                    _service.SaveConfig();
                    OnPropertyChanged();
                    RaiseServiceStatus();
                    ShowToast($"Roblox & Oyun paketi {(value ? "aktif edildi" : "pasifleştirildi")}.");
                }
            }
        }

        public bool IsBankRuleEnabled
        {
            get => Packages.FirstOrDefault(p => p.Id == "banks")?.IsEnabled ?? true;
            set
            {
                var pkg = Packages.FirstOrDefault(p => p.Id == "banks");
                if (pkg != null && pkg.IsEnabled != value)
                {
                    pkg.IsEnabled = value;
                    _service.SaveConfig();
                    OnPropertyChanged();
                    RaiseServiceStatus();
                    ShowToast($"Türk Bankaları 0-Dokunuş {(value ? "aktif edildi" : "pasifleştirildi")}.");
                }
            }
        }

        public double BypassRatioPercent => TotalRequests > 0 ? Math.Round((double)DpiRequests / TotalRequests * 100.0, 1) : 0;
        public double DirectRatioPercent => TotalRequests > 0 ? Math.Round((double)DirectRequests / TotalRequests * 100.0, 1) : 0;
        public string BypassRatioDisplay => TotalRequests > 0 ? $"{BypassRatioPercent:F1}%" : "0%";
        public string DirectRatioDisplay => TotalRequests > 0 ? $"{DirectRatioPercent:F1}%" : "0%";

        public string IspTitle
        {
            get => _ispTitle;
            set { _ispTitle = value; OnPropertyChanged(); OnPropertyChanged(nameof(SidebarMetaText)); }
        }

        public string IspPresetDesc
        {
            get => _ispPresetDesc;
            set { _ispPresetDesc = value; OnPropertyChanged(); }
        }

        public bool DriverLockedWarningVisible
        {
            get => _driverLockedWarningVisible;
            set { _driverLockedWarningVisible = value; OnPropertyChanged(); }
        }

        public string DriverLockedWarningText
        {
            get => _driverLockedWarningText;
            set { _driverLockedWarningText = value; OnPropertyChanged(); }
        }

        public string StatusToast
        {
            get => _statusToast;
            set { _statusToast = value; OnPropertyChanged(); }
        }

        public bool IsToastVisible
        {
            get => _isToastVisible;
            set { _isToastVisible = value; OnPropertyChanged(); }
        }

        public bool IsDiscordDetected
        {
            get => _isDiscordDetected;
            set { _isDiscordDetected = value; OnPropertyChanged(); RaiseServiceStatus(); }
        }

        public bool IsRobloxDetected
        {
            get => _isRobloxDetected;
            set { _isRobloxDetected = value; OnPropertyChanged(); RaiseServiceStatus(); }
        }

        public string AppWatcherSummary
        {
            get
            {
                if (IsDiscordDetected && IsRobloxDetected) return "Discord + Roblox Algılandı";
                if (IsDiscordDetected) return "Discord Çalışıyor";
                if (IsRobloxDetected) return "Roblox Çalışıyor";
                return "Uygulama İzleme Aktif";
            }
        }

        public bool AutoStartWithWindows
        {
            get => Config.AutoStartWithWindows;
            set
            {
                if (Config.AutoStartWithWindows == value) return;
                Config.AutoStartWithWindows = value;
                _startupStatus = WindowsStartupManager.SetAutoStart(value);
                _service.SaveConfig();
                RefreshStartupBindings();
                ShowToast(value ? "Windows başlangıç görevi aktif edildi." : "Windows başlangıç görevi kaldırıldı.");
            }
        }

        public bool AutoConnectOnLaunch
        {
            get => Config.AutoConnectOnLaunch;
            set { Config.AutoConnectOnLaunch = value; OnPropertyChanged(); _service.SaveConfig(); }
        }

        public bool StartMinimizedToTray
        {
            get => Config.StartMinimizedToTray;
            set { Config.StartMinimizedToTray = value; OnPropertyChanged(); _service.SaveConfig(); }
        }

        public bool MinimizeToTray
        {
            get => Config.MinimizeToTray;
            set { Config.MinimizeToTray = value; OnPropertyChanged(); _service.SaveConfig(); }
        }

        public bool CloseToTray
        {
            get => Config.CloseToTray;
            set { Config.CloseToTray = value; OnPropertyChanged(); _service.SaveConfig(); }
        }

        public bool AutoProtectOnTargetAppLaunch
        {
            get => Config.AutoProtectOnTargetAppLaunch;
            set { Config.AutoProtectOnTargetAppLaunch = value; OnPropertyChanged(); _service.SaveConfig(); }
        }

        public bool EnableAnimations
        {
            get => Config.EnableAnimations;
            set
            {
                Config.EnableAnimations = value;
                OnPropertyChanged();
                _service.SaveConfig();
                OnAnimationsRefreshRequested?.Invoke();
            }
        }

        public DpiEngineType SelectedEngineType
        {
            get => Config.EngineType;
            set
            {
                Config.EngineType = value;
                OnPropertyChanged();
                _service.SaveConfig();
                if (IsRunning)
                {
                    StatusSubtext = RunningEngineStatusSubtext();
                }
                ShowToast("Motor türü güncellendi.");
            }
        }

        public IspPreset SelectedIspPreset
        {
            get => Config.Preset;
            set
            {
                Config.Preset = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsCustomPresetSelected));
                _service.SaveConfig();
                ShowToast("ISS DPI profili güncellendi.");
            }
        }

        public bool IsCustomPresetSelected => Config.Preset == IspPreset.Custom;

        public DnsProvider SelectedDnsProvider
        {
            get => Config.Dns;
            set { Config.Dns = value; OnPropertyChanged(); _service.SaveConfig(); ShowToast("DNS sağlayıcısı güncellendi."); }
        }

        public string CustomArguments
        {
            get => Config.CustomArguments;
            set { Config.CustomArguments = value; OnPropertyChanged(); }
        }

        public string StartupMethodText => _startupStatus.Method;
        public string StartupSummaryText => _startupStatus.SummaryText;
        public bool IsStartupHealthy => _startupStatus.IsHealthy;

        public string LocalIpAddress => _networkInfo.LocalIp;
        public string MobilePacUrl => _networkInfo.PacUrl;
        public string MobileProxyAddress => $"{_networkInfo.LocalIp}:{_networkInfo.ProxyPort}";
        public byte[]? QrCodeBytes => _networkInfo.QrCodePngBytes;

        public string SearchQuery
        {
            get => _searchQuery;
            set
            {
                _searchQuery = value;
                OnPropertyChanged();
                RefreshFilteredPackages();
            }
        }

        public RulePackage? SelectedPackage
        {
            get => _selectedPackage ?? Packages.FirstOrDefault();
            set { _selectedPackage = value; OnPropertyChanged(); }
        }

        public string NewDomainInput
        {
            get => _newDomainInput;
            set { _newDomainInput = value; OnPropertyChanged(); }
        }

        public bool IsSmartMode => _service.Config.Mode == RoutingMode.SmartBlacklist;
        public bool IsGlobalMode => _service.Config.Mode == RoutingMode.GlobalProtected;

        public bool IsTesting
        {
            get => _isTesting;
            set { _isTesting = value; OnPropertyChanged(); }
        }

        public string TestStatusMessage
        {
            get => _testStatusMessage;
            set { _testStatusMessage = value; OnPropertyChanged(); }
        }

        public string CustomTestUrl
        {
            get => _customTestUrl;
            set { _customTestUrl = value; OnPropertyChanged(); }
        }

        public string SelectedQuickUrl
        {
            get => _selectedQuickUrl;
            set
            {
                _selectedQuickUrl = value;
                OnPropertyChanged();
                if (!string.IsNullOrWhiteSpace(value))
                {
                    CustomTestUrl = value;
                }
            }
        }

        // Commands
        public RelayCommand ToggleEngineCommand { get; }
        public RelayCommand NavigateCommand { get; }
        public RelayCommand ToggleExpandCommand { get; }
        public RelayCommand SetThemeCommand { get; }
        public RelayCommand CycleThemeCommand { get; }
        public RelayCommand TogglePackageCommand { get; }
        public RelayCommand TogglePackageExpandCommand { get; }
        public RelayCommand AddDomainToPackageCommand { get; }
        public RelayCommand RemoveDomainFromPackageCommand { get; }
        public RelayCommand SaveAllRulesCommand { get; }
        public RelayCommand SetSmartModeCommand { get; }
        public RelayCommand SetGlobalModeCommand { get; }
        public RelayCommand RunAllDiagnosticsCommand { get; }
        public RelayCommand RunBankingSuiteCommand { get; }
        public RelayCommand RunGamingSuiteCommand { get; }
        public RelayCommand RunBlockedSuiteCommand { get; }
        public RelayCommand RunDnsBenchmarkCommand { get; }
        public RelayCommand RunCustomTestCommand { get; }
        public RelayCommand EmergencyResetCommand { get; }
        public RelayCommand ForceResetDriverCommand { get; }
        public RelayCommand RefreshMobileBridgeCommand { get; }
        public RelayCommand CopyPacUrlCommand { get; }
        public RelayCommand CopyProxyAddressCommand { get; }
        public RelayCommand ClearLogsCommand { get; }
        public RelayCommand RepairStartupCommand { get; }

        public async Task ToggleEngineAsync()
        {
            if (IsConnecting) return;

            if (IsRunning)
            {
                IsConnecting = true;
                StatusText = "Durduruluyor...";
                StatusSubtext = "Ağ ayarları doğrudan bağlantıya alınıyor";
                await Task.Run(() => _service.Stop());
                CheckDriverLockStatus();
                IsConnecting = false;
            }
            else
            {
                await StartEngineAsync(silentOnError: false);
            }
        }

        private async Task<bool> StartEngineAsync(bool silentOnError)
        {
            if (IsRunning || IsConnecting) return IsRunning;

            IsConnecting = true;
            StatusText = "Çekirdek Başlatılıyor...";
            StatusSubtext = "DPI bypass ve TLS koruması hazırlanıyor";
            PowerButtonText = "Bağlanıyor";

            try
            {
                await Task.Run(() => _service.Start());
                CheckDriverLockStatus();
                IsConnecting = false;
                return true;
            }
            catch (Exception ex)
            {
                IsConnecting = false;
                IsRunning = false;
                StatusText = "Bağlantı başarısız";
                StatusSubtext = ex.Message;
                PowerButtonText = "Başlat";
                CheckDriverLockStatus();

                if (!silentOnError)
                {
                    System.Windows.MessageBox.Show(
                        $"Bağlantı başlatılamadı:\n\n{ex.Message}",
                        "AsbackDPI Hatası",
                        System.Windows.MessageBoxButton.OK,
                        System.Windows.MessageBoxImage.Warning);
                }
                return false;
            }
        }

        private void ForceResetDriver()
        {
            NativeDpiRunner.ForceResetDriver();
            CheckDriverLockStatus();
            ShowToast("WinDivert sürücüsü sıfırlandı.");
        }

        private void SetRoutingMode(RoutingMode mode)
        {
            _service.Config.Mode = mode;
            _service.SaveConfig();
            OnPropertyChanged(nameof(IsSmartMode));
            OnPropertyChanged(nameof(IsGlobalMode));
            string modeName = mode == RoutingMode.SmartBlacklist
                ? "Akıllı Paket Modu (Banka ve Xbox doğrudan)"
                : "Global Koruma (Banka ve Xbox hariç tümü)";
            ShowToast($"Mod: {modeName}");
        }

        private void TogglePackage(RulePackage? pkg)
        {
            if (pkg == null) return;
            pkg.IsEnabled = !pkg.IsEnabled;
            _service.SaveConfig();
            OnPropertyChanged(nameof(IsDiscordRuleEnabled));
            OnPropertyChanged(nameof(IsRobloxRuleEnabled));
            OnPropertyChanged(nameof(IsBankRuleEnabled));
            RaiseServiceStatus();
            ShowToast($"'{pkg.Name}' {(pkg.IsEnabled ? "aktif edildi" : "pasifleştirildi")}.");
        }

        private void TogglePackageExpand(RulePackage? pkg)
        {
            if (pkg == null) return;
            bool nextState = !pkg.IsExpanded;
            foreach (var p in Packages)
            {
                if (!ReferenceEquals(p, pkg)) p.IsExpanded = false;
            }
            pkg.IsExpanded = nextState;
            SelectedPackage = pkg;
        }

        private void AddDomainToPackage(RulePackage? package)
        {
            var pkg = package
                ?? Packages.FirstOrDefault(p => p.IsExpanded)
                ?? SelectedPackage;
            if (pkg == null || string.IsNullOrWhiteSpace(NewDomainInput)) return;

            string domain = NewDomainInput.Trim().ToLowerInvariant();
            if (!pkg.Domains.Contains(domain))
            {
                pkg.Domains.Insert(0, domain);
                SelectedPackage = pkg;
                NewDomainInput = "";
                _service.SaveConfig();
                ShowToast($"'{domain}' eklendi.");
            }
        }

        private void RemoveDomainFromPackage(string? domain)
        {
            if (string.IsNullOrEmpty(domain)) return;

            var pkg = Packages.FirstOrDefault(p => p.IsExpanded && p.Domains.Contains(domain))
                ?? (SelectedPackage != null && SelectedPackage.Domains.Contains(domain) ? SelectedPackage : null)
                ?? Packages.FirstOrDefault(p => p.Domains.Contains(domain));
            if (pkg == null) return;

            pkg.Domains.Remove(domain);
            _service.SaveConfig();
            ShowToast($"'{domain}' silindi.");
        }

        private void RaiseServiceStatus()
        {
            OnPropertyChanged(nameof(DiscordHint));
            OnPropertyChanged(nameof(RobloxHint));
            OnPropertyChanged(nameof(BankHint));
            OnPropertyChanged(nameof(DiscordChipText));
            OnPropertyChanged(nameof(RobloxChipText));
            OnPropertyChanged(nameof(BankChipText));
            OnPropertyChanged(nameof(DiscordChipOk));
            OnPropertyChanged(nameof(RobloxChipOk));
            OnPropertyChanged(nameof(BankChipOk));
        }

        private void SaveAllSettings()
        {
            _startupStatus = WindowsStartupManager.SetAutoStart(Config.AutoStartWithWindows);
            _service.SaveConfig();
            RefreshStartupBindings();
            ShowToast("Tüm kurallar ve sistem ayarları kaydedildi.");
        }

        private void RefreshFilteredPackages()
        {
            FilteredPackages.Clear();
            string query = (SearchQuery ?? "").Trim().ToLowerInvariant();

            foreach (var pkg in Packages)
            {
                if (string.IsNullOrEmpty(query))
                {
                    FilteredPackages.Add(pkg);
                }
                else
                {
                    bool matchName = pkg.Name.Contains(query, StringComparison.OrdinalIgnoreCase);
                    bool matchDesc = pkg.Description.Contains(query, StringComparison.OrdinalIgnoreCase);
                    bool matchDomain = pkg.Domains.Any(d => d.Contains(query, StringComparison.OrdinalIgnoreCase));
                    if (matchName || matchDesc || matchDomain)
                    {
                        FilteredPackages.Add(pkg);
                    }
                }
            }
        }

        public async Task RunAllDiagnosticsAsync()
        {
            IsTesting = true;
            DiagnosticResults.Clear();
            TestStatusMessage = "Kapsamlı ağ ve DPI doğrulama testi yürütülüyor...";

            await RunBankingSuiteAsync(false);
            await RunGamingSuiteAsync(false);
            await RunBlockedSuiteAsync(false);
            await RunDnsBenchmarkAsync();

            TestStatusMessage = "Tüm ağ tanı testleri tamamlandı.";
            IsTesting = false;
        }

        public async Task RunBankingSuiteAsync(bool manageState = true)
        {
            if (manageState) { IsTesting = true; TestStatusMessage = "Bankacılık sistemleri test ediliyor..."; }
            var results = await _service.Diagnostics.TestBankingSuiteAsync();
            foreach (var r in results) DiagnosticResults.Insert(0, r);
            if (manageState) { IsTesting = false; TestStatusMessage = "Bankacılık testi tamamlandı."; }
        }

        public async Task RunGamingSuiteAsync(bool manageState = true)
        {
            if (manageState) { IsTesting = true; TestStatusMessage = "Xbox ve Oyun CDN test ediliyor..."; }
            var results = await _service.Diagnostics.TestGamingCdnSuiteAsync();
            foreach (var r in results) DiagnosticResults.Insert(0, r);
            if (manageState) { IsTesting = false; TestStatusMessage = "Oyun CDN testi tamamlandı."; }
        }

        public async Task RunBlockedSuiteAsync(bool manageState = true)
        {
            if (manageState) { IsTesting = true; TestStatusMessage = "Discord & Roblox test ediliyor..."; }
            var results = await _service.Diagnostics.TestBlockedServicesSuiteAsync();
            foreach (var r in results) DiagnosticResults.Insert(0, r);
            if (manageState) { IsTesting = false; TestStatusMessage = "DPI bypass testi tamamlandı."; }
        }

        public async Task RunDnsBenchmarkAsync()
        {
            DnsResults.Clear();
            var results = await _service.Diagnostics.TestDnsLatenciesAsync();
            foreach (var d in results) DnsResults.Add(d);
        }

        public async Task RunCustomTestAsync()
        {
            if (string.IsNullOrWhiteSpace(CustomTestUrl)) return;
            IsTesting = true;
            TestStatusMessage = $"'{CustomTestUrl}' test ediliyor...";

            var res = await _service.Diagnostics.TestSingleUrlAsync(CustomTestUrl, CustomTestUrl, "Özel Hedef");
            DiagnosticResults.Insert(0, res);

            TestStatusMessage = res.Success
                ? $"✓ {res.TargetName} erişilebilir ({res.LatencyMs}ms - HTTP {res.StatusCode})"
                : $"✗ {res.TargetName} bağlantı hatası: {res.Message}";

            IsTesting = false;
        }

        public void EmergencyReset()
        {
            _service.Stop();
            _service.Diagnostics.EmergencyReset();
            CheckDriverLockStatus();
            ShowToast("Tüm ağ ayarları, proxy ve DNS önbelleği sıfırlandı!");
        }

        private void OnEngineStateChanged(bool running)
        {
            System.Windows.Application.Current?.Dispatcher.Invoke(() =>
            {
                IsRunning = running;
                if (running)
                {
                    _connectedSinceUtc = DateTime.UtcNow;
                    StatusText = "Koruma açık";
                    StatusSubtext = RunningEngineStatusSubtext();
                    PowerButtonText = "Durdur";
                    ShowToast("AsbackDPI koruma kalkanı başlatıldı!");
                    RelabelProtectedFeedRows();
                    _ = RefreshLiveFeedAsync();
                }
                else
                {
                    _connectedSinceUtc = null;
                    SessionUptime = "00:00:00";
                    StatusText = "Koruma kapalı";
                    StatusSubtext = "Başlatmak için korumayı açın. Banka ve e-Devlet trafiği doğrudan kalır.";
                    PowerButtonText = "Başlat";
                    RelabelUnprotectedFeedRows();
                    _ = RefreshLiveFeedAsync();
                    ShowToast("AsbackDPI durduruldu.");
                }
                OnAnimationsRefreshRequested?.Invoke();
            });
        }

        private void OnTrafficLogged(string host, bool isDpi, string desc)
        {
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                var item = new TrafficLogItem
                {
                    Time = DateTime.Now.ToString("HH:mm:ss"),
                    Host = host,
                    IsDpi = isDpi,
                    ActionBadge = isDpi ? "DPI BYPASS" : "DOĞRUDAN",
                    BadgeBackground = isDpi ? "#1D2A4A" : "#073427",
                    BadgeForeground = isDpi ? "#7DD3FC" : "#34D399"
                };

                TrafficLogs.Insert(0, item);
                while (TrafficLogs.Count > 120)
                {
                    TrafficLogs.RemoveAt(TrafficLogs.Count - 1);
                }

                // Sağ alt hızlı tabloyu da canlı trafikle güncelle
                var existing = QuickTrafficFeed.FirstOrDefault(r => HostsMatch(r.Service, host));
                string latency = existing != null && existing.Latency.Contains("ms", StringComparison.OrdinalIgnoreCase)
                    ? existing.Latency
                    : "--";
                if (existing != null) QuickTrafficFeed.Remove(existing);
                QuickTrafficFeed.Insert(0, new QuickFeedRow
                {
                    Service = host,
                    Latency = latency,
                    Status = isDpi && IsRunning ? "Korumalı" : "Doğrudan",
                    BadgeBg = item.BadgeBackground,
                    BadgeFg = item.BadgeForeground
                });
                while (QuickTrafficFeed.Count > 5)
                {
                    QuickTrafficFeed.RemoveAt(QuickTrafficFeed.Count - 1);
                }
            });
        }

        private void RefreshStats()
        {
            var stats = _service.ProxyServer.Stats;
            TotalRequests = stats.TotalRequests;
            DpiRequests = stats.DpiBypassedRequests;
            DirectRequests = stats.DirectBypassedRequests;

            long bytes = stats.TotalBytesTransferred;
            if (bytes < 1024) DataTransferred = $"{bytes} B";
            else if (bytes < 1024 * 1024) DataTransferred = $"{bytes / 1024.0:F1} KB";
            else if (bytes < 1024 * 1024 * 1024) DataTransferred = $"{bytes / (1024.0 * 1024):F1} MB";
            else DataTransferred = $"{bytes / (1024.0 * 1024 * 1024):F2} GB";

            OnPropertyChanged(nameof(BypassRatioPercent));
            OnPropertyChanged(nameof(DirectRatioPercent));
            OnPropertyChanged(nameof(BypassRatioDisplay));
            OnPropertyChanged(nameof(DirectRatioDisplay));

            if (IsRunning && _connectedSinceUtc.HasValue)
            {
                var elapsed = DateTime.UtcNow - _connectedSinceUtc.Value;
                SessionUptime = $"{(int)elapsed.TotalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}";
            }

            var netSample = _netMonitor.Sample();
            DownloadSpeedText = netSample.DownloadText;
            UploadSpeedText = netSample.UploadText;

            double dlMbps = (netSample.DownloadBytesPerSec * 8.0) / 1_000_000.0;
            double ulMbps = (netSample.UploadBytesPerSec * 8.0) / 1_000_000.0;
            _smoothedDlMbps = _smoothedDlMbps * 0.55 + dlMbps * 0.45;
            _smoothedUlMbps = _smoothedUlMbps * 0.55 + ulMbps * 0.45;

            DownloadMbpsValue = _smoothedDlMbps.ToString("00.00", System.Globalization.CultureInfo.InvariantCulture);
            UploadMbpsValue = _smoothedUlMbps.ToString("00.00", System.Globalization.CultureInfo.InvariantCulture);

            double dlNorm = Math.Max(0.03, Math.Min(1.0, Math.Log10(_smoothedDlMbps + 1.0) / Math.Log10(121.0)));
            double ulNorm = Math.Max(0.03, Math.Min(1.0, Math.Log10(_smoothedUlMbps + 1.0) / Math.Log10(61.0)));
            DownloadGaugeNorm = dlNorm;
            UploadGaugeNorm = ulNorm;
            DownloadNeedleAngle = -120.0 + dlNorm * 240.0;
            UploadNeedleAngle = -120.0 + ulNorm * 240.0;

            if (TrafficHistoryBars.Count > 0)
            {
                double h = Math.Max(5, Math.Min(42, netSample.NormalizedActivity * 42));
                for (int i = 0; i < TrafficHistoryBars.Count - 1; i++)
                {
                    TrafficHistoryBars[i].Height = TrafficHistoryBars[i + 1].Height;
                    TrafficHistoryBars[i].IsActive = TrafficHistoryBars[i + 1].IsActive;
                }
                var last = TrafficHistoryBars[^1];
                last.Height = h;
                last.IsActive = IsRunning && netSample.NormalizedActivity > 0.14;
            }

            _pingCounter++;
            if (_pingCounter % 6 == 0)
            {
                _ = MeasurePingAsync();
            }
        }

        private async Task MeasurePingAsync()
        {
            try
            {
                using var p = new Ping();
                var reply = await p.SendPingAsync("1.1.1.1", 1200);
                if (reply.Status == IPStatus.Success)
                {
                    LivePing = $"{reply.RoundtripTime} ms";
                }
            }
            catch { }
        }

        private string RunningEngineStatusSubtext() =>
            Config.EngineType == DpiEngineType.UserSpaceProxy
                ? "Portatif proxy çalışıyor. Banka ve e-Devlet trafiği doğrudan kalıyor."
                : "WinDivert motoru çalışıyor. Banka ve e-Devlet trafiği doğrudan kalıyor.";

        private static bool HostsMatch(string left, string right)
        {
            string a = NormalizeHost(left);
            string b = NormalizeHost(right);
            if (a.Length == 0 || b.Length == 0) return false;
            if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return true;
            if (a.EndsWith("." + b, StringComparison.OrdinalIgnoreCase) || b.EndsWith("." + a, StringComparison.OrdinalIgnoreCase)) return true;

            bool leftDiscord = a.Contains("discord", StringComparison.OrdinalIgnoreCase);
            bool rightDiscord = b.Contains("discord", StringComparison.OrdinalIgnoreCase);
            if (leftDiscord && rightDiscord) return true;

            return IsRobloxFeedHost(a) && IsRobloxFeedHost(b);
        }

        private static bool IsRobloxFeedHost(string host) =>
            host.Contains("roblox", StringComparison.OrdinalIgnoreCase)
            || host.Contains("rbxcdn", StringComparison.OrdinalIgnoreCase)
            || host.Contains("rbxtrk", StringComparison.OrdinalIgnoreCase)
            || host.Contains("rbxinfra", StringComparison.OrdinalIgnoreCase)
            || host.Contains("arkoselabs", StringComparison.OrdinalIgnoreCase)
            || host.Contains("funcaptcha", StringComparison.OrdinalIgnoreCase)
            || host.Contains("simulprod", StringComparison.OrdinalIgnoreCase)
            || host.Equals("rbx.com", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".rbx.com", StringComparison.OrdinalIgnoreCase);

        private static bool IsBypassFeedHost(string host)
        {
            string value = NormalizeHost(host);
            return value.Contains("discord", StringComparison.OrdinalIgnoreCase) || IsRobloxFeedHost(value);
        }

        private void RelabelProtectedFeedRows()
        {
            for (int i = 0; i < QuickTrafficFeed.Count; i++)
            {
                var row = QuickTrafficFeed[i];
                if (!IsBypassFeedHost(row.Service)) continue;
                if (!row.Latency.Contains("ms", StringComparison.OrdinalIgnoreCase)) continue;
                if (string.Equals(row.Status, "Korumalı", StringComparison.OrdinalIgnoreCase)) continue;
                QuickTrafficFeed[i] = new QuickFeedRow
                {
                    Service = row.Service,
                    Latency = row.Latency,
                    Status = "Korumalı",
                    BadgeBg = row.BadgeBg,
                    BadgeFg = row.BadgeFg
                };
            }
        }

        private void RelabelUnprotectedFeedRows()
        {
            for (int i = 0; i < QuickTrafficFeed.Count; i++)
            {
                var row = QuickTrafficFeed[i];
                if (!string.Equals(row.Status, "Korumalı", StringComparison.OrdinalIgnoreCase)) continue;
                QuickTrafficFeed[i] = new QuickFeedRow
                {
                    Service = row.Service,
                    Latency = row.Latency,
                    Status = "Doğrudan",
                    BadgeBg = row.BadgeBg,
                    BadgeFg = row.BadgeFg
                };
            }
        }

        private static string NormalizeHost(string host)
        {
            string value = (host ?? "").Trim().TrimEnd('.').ToLowerInvariant();
            if (value.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
            {
                value = value[4..];
            }
            return value;
        }

        private void CopyToClipboard(string text, string toastMsg)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(text))
                {
                    System.Windows.Clipboard.SetText(text);
                    ShowToast(toastMsg);
                }
            }
            catch { }
        }

        private async void ShowToast(string message)
        {
            StatusToast = message;
            IsToastVisible = true;
            await Task.Delay(2800);
            if (StatusToast == message)
            {
                IsToastVisible = false;
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}
