using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using AsbackDPI.Core.Dns;
using AsbackDPI.Core.Engine;
using AsbackDPI.Core.Models;
using AsbackDPI.Core.Proxy;
using AsbackDPI.Core.Rules;
using AsbackDPI.Core.Diagnostics;

namespace AsbackDPI.Core
{
    public class AsbackService
    {
        private static readonly string ConfigPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "AsbackDPI",
            "config.json"
        );

        private readonly Task<IspInfo> _ispInitTask;

        public AppConfig Config { get; private set; }
        public RuleEngine RuleEngine { get; }
        public DoHClient DoHClient { get; }
        public DpiProxyServer ProxyServer { get; }
        public PacServer PacServer { get; }
        public SystemProxyManager ProxyManager { get; }
        public DiagnosticService Diagnostics { get; }
        public NativeDpiRunner NativeRunner { get; }
        public IspInfo? DetectedIsp { get; private set; }

        public event Action<bool>? OnEngineStateChanged;

        public bool IsRunning => Config.EngineType == DpiEngineType.WinDivertKernel ? NativeRunner.IsRunning : ProxyServer.IsRunning;

        public AsbackService()
        {
            Config = LoadConfig();
            RuleEngine = new RuleEngine(Config);
            DoHClient = new DoHClient(Config);
            ProxyServer = new DpiProxyServer(Config, RuleEngine, DoHClient);
            PacServer = new PacServer(Config);
            ProxyManager = new SystemProxyManager(Config);
            Diagnostics = new DiagnosticService();
            NativeRunner = new NativeDpiRunner(Config, ResolveEffectivePreset);

            if (Config.EnableWatchdog && !IsEphemeralUiProcess())
            {
                FailSafeWatchdog.Register();
            }

            _ispInitTask = InitializeIspAsync();
        }

        public Task<IspInfo> EnsureIspDetectedAsync() => _ispInitTask;

        public IspPreset ResolveEffectivePreset()
        {
            return Config.Preset == IspPreset.AutoDetect
                ? (DetectedIsp?.RecommendedPreset ?? IspPreset.MobileHotspot_NativeFrag)
                : Config.Preset;
        }

        public async Task<IspInfo> InitializeIspAsync()
        {
            DetectedIsp = await IspDetector.DetectAsync();
            if (Config.Preset == IspPreset.AutoDetect &&
                DetectedIsp != null &&
                Config.EngineType == DpiEngineType.WinDivertKernel &&
                NativeRunner.IsRunning &&
                NativeRunner.ActivePreset.HasValue &&
                NativeRunner.ActivePreset.Value != DetectedIsp.RecommendedPreset)
            {
                NativeRunner.Stop();
                NativeRunner.Start();
            }
            return DetectedIsp ?? new IspInfo();
        }

        public void Start()
        {
            if (IsRunning) return;

            RuleEngine.RebuildRules();

            if (Config.EngineType == DpiEngineType.WinDivertKernel)
            {
                // Onceki UserSpaceProxy oturumundan kalan sistem proxy ayarini temizle
                SystemProxyManager.RestoreDirectAccess();

                // Çekirdek Sürücüsü Modu (Discord masaüstü, ses ve oyunlar için tam destek)
                bool started = NativeRunner.Start();
                if (!started)
                {
                    throw new InvalidOperationException(string.IsNullOrWhiteSpace(NativeRunner.LastError)
                        ? "DPI motoru başlatılamadı. Lütfen uygulamanın yönetici olarak çalıştırıldığından emin olun."
                        : NativeRunner.LastError);
                }
                // Canlı log ve arayüz istatistikleri için dahili vekil sunucu
                ProxyServer.Start();
                PacServer.Start();
            }
            else
            {
                // Sürücüsüz Portatif Proxy Modu
                ProxyServer.Start();
                PacServer.Start();
                ApplyUserSpaceSystemProxy();
                SystemProxyManager.ClearOwnedUserProxyEnvironment();
                DiscordProxyBridge.Enable(Config.ProxyPort);
                PrefetchProtectedHosts();
            }

            OnEngineStateChanged?.Invoke(true);
        }

        private void ApplyUserSpaceSystemProxy()
        {
            if (Config.Mode == RoutingMode.SmartBlacklist)
            {
                // Akilli Paket Modu: Sadece hedef siteler (Discord vb.) proxy uzerinden gecer;
                // diger tum trafik dogrudan (0 gecikme, tam hat hizi) akar.
                ProxyManager.EnablePacProxy(PacServer.PacUrl);
            }
            else
            {
                ProxyManager.EnableStandardProxy($"127.0.0.1:{Config.ProxyPort}", ProxyManager.BuildProxyOverrideString());
            }
        }

        public void Stop()
        {
            NativeRunner.Stop();
            ProxyServer.Stop();
            PacServer.Stop();
            DiscordProxyBridge.Disable();

            // Tüm proxy ve ağ ayarlarını güvenle doğrudan erişime döndür
            SystemProxyManager.RestoreDirectAccess();

            OnEngineStateChanged?.Invoke(false);
        }

        public void Toggle()
        {
            if (IsRunning)
            {
                Stop();
            }
            else
            {
                Start();
            }
        }

        public void SaveConfig()
        {
            try
            {
                var dir = Path.GetDirectoryName(ConfigPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                var json = JsonSerializer.Serialize(Config, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(ConfigPath, json);
                RuleEngine.RebuildRules();

                bool wasAnyRunning = NativeRunner.IsRunning || ProxyServer.IsRunning;
                if (wasAnyRunning)
                {
                    if (Config.EngineType == DpiEngineType.WinDivertKernel)
                    {
                        SystemProxyManager.RestoreDirectAccess();
                        NativeRunner.Stop();
                        NativeRunner.Start();
                    }
                    else
                    {
                        NativeRunner.Stop();
                        ProxyServer.Start();
                        PacServer.Start();
                        ApplyUserSpaceSystemProxy();
                        SystemProxyManager.ClearOwnedUserProxyEnvironment();
                        DiscordProxyBridge.Enable(Config.ProxyPort);
                        PrefetchProtectedHosts();
                    }
                }
            }
            catch { }
        }

        private void PrefetchProtectedHosts()
        {
            foreach (var domain in Config.TargetDomains)
            {
                string host = (domain ?? "").Trim().TrimStart('*').TrimStart('.');
                if (string.IsNullOrWhiteSpace(host) || host.Contains('*')) continue;
                _ = DoHClient.ResolveAsync(host);
            }
        }

        private static bool IsEphemeralUiProcess()
        {
            string commandLine = Environment.CommandLine ?? "";
            return commandLine.Contains("--smoke-test", StringComparison.OrdinalIgnoreCase)
                || commandLine.Contains("--render-previews", StringComparison.OrdinalIgnoreCase);
        }

        private static AppConfig LoadConfig()
        {
            try
            {
                if (File.Exists(ConfigPath))
                {
                    var json = File.ReadAllText(ConfigPath);
                    var cfg = JsonSerializer.Deserialize<AppConfig>(json);
                    if (cfg != null)
                    {
                        cfg.InitializeDefaultPackagesIfNeeded();
                        return cfg;
                    }
                }
            }
            catch { }

            return new AppConfig();
        }
    }
}
