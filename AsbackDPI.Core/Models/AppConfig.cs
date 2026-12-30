using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.Json.Serialization;
using System.Threading;

namespace AsbackDPI.Core.Models
{
    public enum RoutingMode
    {
        SmartBlacklist, // Akıllı Paket Modu: Sadece seçili DPI paketlerine bypass uygula (Banka & Xbox %100 doğrudan)
        GlobalProtected // Tam Kapsamlı Global DPI: Tüm internete bypass uygula, Banka & Xbox paketlerini KESİNLİKLE koru
    }

    public enum DpiEngineType
    {
        WinDivertKernel, // Çekirdek Sürücüsü (En kararlı, 0 gecikme, Discord ses dahil)
        UserSpaceProxy   // Sürücüsüz Portatif Proxy (Reboot gerektirmeyen güvenli mod)
    }

    public enum IspPreset
    {
        AutoDetect,              // Otomatik ISS Algılama ve Yapılandırma
        TurkTelekom_Ttl5,        // Türk Telekom & TürkNet (-5 --set-ttl 5)
        Superonline_NoTtl,       // Turkcell Superonline Alternatif 2 (-5)
        Superonline_AutoTtl,     // Turkcell Superonline Alternatif 3 (-5 --auto-ttl)
        Vodafone_Aggressive,     // Vodafone / Mobil NAT Uyumlu (-p -q -r -s -f 2 -e 2 --native-frag)
        Custom,                  // Özel Parametreler
        MobileHotspot_NativeFrag // Mobil Hotspot / 4G Modem (-p -q -r -s -f 2 -e 2 --native-frag)
    }

    public enum DnsProvider
    {
        Cloudflare, // 1.1.1.1 DoH
        Google,     // 8.8.8.8 DoH
        Quad9,      // 9.9.9.9 DoH
        System      // Sistem Varsayılanı
    }

    public class IspInfo
    {
        public string IspName { get; set; } = "Bilinmiyor";
        public string IpAddress { get; set; } = "";
        public string City { get; set; } = "";
        public IspPreset RecommendedPreset { get; set; } = IspPreset.TurkTelekom_Ttl5;
        public string PresetDescription { get; set; } = "Standart TTL 5 Yapılandırması";
    }

    public class AppConfig
    {
        public DpiEngineType EngineType { get; set; } = DpiEngineType.WinDivertKernel;
        public IspPreset Preset { get; set; } = IspPreset.AutoDetect;
        public string CustomArguments { get; set; } = "-p -q -r -s -f 2 -e 2 --native-frag";
        public int ProxyPort { get; set; } = 8085;
        public int PacPort { get; set; } = 8086;
        public RoutingMode Mode { get; set; } = RoutingMode.SmartBlacklist;
        public DnsProvider Dns { get; set; } = DnsProvider.Cloudflare;
        public int SniSplitOffset { get; set; } = 2;
        public int SniSplitDelayMs { get; set; } = 2;
        public bool EnableFakeHeaders { get; set; } = true;
        public bool AutoStartWithWindows { get; set; } = false;
        public bool AutoConnectOnLaunch { get; set; } = true;
        public bool StartMinimizedToTray { get; set; } = false;
        public bool MinimizeToTray { get; set; } = true;
        public bool CloseToTray { get; set; } = true;
        public bool KeepRunningInBackground { get; set; } = true;
        public bool EnableWatchdog { get; set; } = true;
        public bool AutoProtectOnTargetAppLaunch { get; set; } = true;
        public bool EnableAnimations { get; set; } = true;
        public string ThemePreset { get; set; } = "TacticalHud";

        // Kural Paketleri Listesi
        public ObservableCollection<RulePackage> Packages { get; set; } = new();

        // Kullanıcı Tarafından Eklenen Bağımsız Doğrudan Siteler
        public List<string> CustomDirectDomains { get; set; } = new();

        // Kullanıcı Tarafından Eklenen Bağımsız Hedef Siteler
        public List<string> CustomTargetDomains { get; set; } = new();

        public AppConfig()
        {
            InitializeDefaultPackagesIfNeeded();
        }

        public void InitializeDefaultPackagesIfNeeded()
        {
            if (Packages == null || Packages.Count == 0)
            {
                Packages = RulePackage.GetDefaultPackages();
                return;
            }

            // Eksik kritik paket veya yeni eklenen alan adlarını (örn. Roblox/Arkose) otomatik birleştir
            var defaults = RulePackage.GetDefaultPackages();
            foreach (var defPkg in defaults)
            {
                var existing = Packages.FirstOrDefault(p => p.Id == defPkg.Id);
                if (existing == null)
                {
                    Packages.Add(defPkg);
                }
                else
                {
                    if (string.IsNullOrWhiteSpace(existing.TagCode) || existing.TagCode == "CORE")
                    {
                        existing.TagCode = defPkg.TagCode;
                    }
                    foreach (var d in defPkg.Domains)
                    {
                        if (!existing.Domains.Any(x => string.Equals(x, d, StringComparison.OrdinalIgnoreCase)))
                        {
                            existing.Domains.Add(d);
                        }
                    }
                }
            }
        }

        // Aktif Doğrudan (Muaf / Banka & Xbox) Sitelerin Listesi
        [JsonIgnore]
        public List<string> DirectDomains
        {
            get
            {
                var list = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                if (Packages != null)
                {
                    foreach (var pkg in Packages.Where(p => p.IsEnabled && p.IsDirect))
                    {
                        foreach (var d in pkg.Domains)
                        {
                            list.Add(d);
                        }
                    }
                }

                if (CustomDirectDomains != null)
                {
                    foreach (var d in CustomDirectDomains)
                    {
                        list.Add(d);
                    }
                }

                return list.ToList();
            }
        }

        // Aktif DPI Uygulanacak Hedef Sitelerin Listesi
        [JsonIgnore]
        public List<string> TargetDomains
        {
            get
            {
                var list = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                if (Packages != null)
                {
                    foreach (var pkg in Packages.Where(p => p.IsEnabled && !p.IsDirect))
                    {
                        foreach (var d in pkg.Domains)
                        {
                            list.Add(d);
                        }
                    }
                }

                if (CustomTargetDomains != null)
                {
                    foreach (var d in CustomTargetDomains)
                    {
                        list.Add(d);
                    }
                }

                return list.ToList();
            }
        }
    }

    public class EngineStats
    {
        private long _totalRequests;
        private long _dpiBypassedRequests;
        private long _directBypassedRequests;
        private long _totalBytesTransferred;

        public long TotalRequests => Interlocked.Read(ref _totalRequests);
        public long DpiBypassedRequests => Interlocked.Read(ref _dpiBypassedRequests);
        public long DirectBypassedRequests => Interlocked.Read(ref _directBypassedRequests);
        public long TotalBytesTransferred => Interlocked.Read(ref _totalBytesTransferred);

        public void IncrementTotalRequests() => Interlocked.Increment(ref _totalRequests);
        public void IncrementDpiBypassed() => Interlocked.Increment(ref _dpiBypassedRequests);
        public void IncrementDirectBypassed() => Interlocked.Increment(ref _directBypassedRequests);
        public void AddBytes(long bytes) => Interlocked.Add(ref _totalBytesTransferred, bytes);

        public bool IsRunning { get; set; }
        public string ActiveModeString { get; set; } = "Durduruldu";
    }
}
