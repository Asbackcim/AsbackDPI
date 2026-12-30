using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using AsbackDPI.Core.Models;

namespace AsbackDPI.Core.Engine
{
    public class NativeDpiRunner
    {
        private const string NativeFragArgs = "-p -q -r -s -f 2 -e 2 --native-frag";

        private readonly AppConfig _config;
        private readonly Func<IspPreset>? _presetResolver;
        private Process? _process;
        private static readonly object _lock = new();

        public bool IsRunning => _process != null && !_process.HasExited;
        public bool DriverLocked { get; private set; }
        public string LastError { get; private set; } = "";
        public IspPreset? ActivePreset { get; private set; }

        public NativeDpiRunner(AppConfig config) : this(config, null) { }

        public NativeDpiRunner(AppConfig config, Func<IspPreset>? presetResolver)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _presetResolver = presetResolver;
            CheckDriverHealth();
        }

        public void CheckDriverHealth()
        {
            try
            {
                var psi = new ProcessStartInfo("sc", "query WinDivert")
                {
                    RedirectStandardOutput = true,
                    CreateNoWindow = true,
                    UseShellExecute = false
                };
                var proc = Process.Start(psi);
                if (proc != null)
                {
                    string output = proc.StandardOutput.ReadToEnd();
                    proc.WaitForExit(1000);
                    if (output.Contains("STOP_PENDING"))
                    {
                        DriverLocked = true;
                        LastError = "WinDivert sürücüsü STOP_PENDING durumunda kilitli. Bilgisayarın bir kez yeniden başlatılması gerekiyor.";
                        return;
                    }
                }
                DriverLocked = false;
                LastError = "";
            }
            catch
            {
                DriverLocked = false;
            }
        }

        public bool Start()
        {
            lock (_lock)
            {
                if (IsRunning) return true;

                CheckDriverHealth();
                if (DriverLocked)
                {
                    return false;
                }

                try
                {
                    // Eski takılı süreçleri ve sürücüleri temizle
                    KillExisting();

                    string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                    string engineExe = Path.Combine(baseDir, "engine", "goodbyedpi.exe");

                    if (!File.Exists(engineExe))
                    {
                        engineExe = Path.Combine(baseDir, "goodbyedpi.exe");
                        if (!File.Exists(engineExe))
                        {
                            LastError = "goodbyedpi.exe bulunamadı.";
                            return false;
                        }
                    }

                    // Kara liste (Blacklist) dosyasını AppData altında oluştur (Program Files izin sorunlarını önler)
                    string appDataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AsbackDPI");
                    if (!Directory.Exists(appDataDir))
                    {
                        Directory.CreateDirectory(appDataDir);
                    }
                    string blacklistPath = Path.Combine(appDataDir, "blacklist.txt");
                    var sb = new StringBuilder();
                    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var domain in _config.TargetDomains)
                    {
                        string clean = domain.Trim().ToLowerInvariant();
                        if (clean.StartsWith("*.")) clean = clean.Substring(2);
                        else if (clean.StartsWith("*")) clean = clean.Substring(1);
                        if (!string.IsNullOrWhiteSpace(clean) && seen.Add(clean))
                        {
                            sb.AppendLine(clean);
                        }
                    }
                    File.WriteAllText(blacklistPath, sb.ToString(), Encoding.ASCII);

                    IspPreset effectivePreset = _presetResolver != null ? _presetResolver() : _config.Preset;
                    string profileArgs = effectivePreset switch
                    {
                        IspPreset.Superonline_NoTtl => "-5",
                        IspPreset.Superonline_AutoTtl => "-5 --auto-ttl",
                        IspPreset.Vodafone_Aggressive => NativeFragArgs,
                        IspPreset.MobileHotspot_NativeFrag => NativeFragArgs,
                        IspPreset.Custom => string.IsNullOrWhiteSpace(_config.CustomArguments) ? NativeFragArgs : _config.CustomArguments,
                        _ => "-5 --set-ttl 5" // Varsayılan Türk Telekom / TürkNet
                    };

                    string blacklistParam = _config.Mode == RoutingMode.SmartBlacklist ? $"--blacklist \"{blacklistPath}\" " : "";

                    // DNS yapılandırması: Turk Telekom UDP:53 DNS mudahalesini atlatmak icin
                    // standart 53 yerine engellenmeyen yuksek hizli UDP:443 / UDP:1253 portu kullanilir
                    string dnsParam;
                    if (_config.Dns == DnsProvider.System)
                    {
                        dnsParam = "";
                    }
                    else if (_config.Dns == DnsProvider.Quad9)
                    {
                        dnsParam = "--dns-addr 77.88.8.8 --dns-port 1253 ";
                        if (HasActiveIPv6())
                        {
                            dnsParam += "--dnsv6-addr 2a02:6b8::feed:0ff --dnsv6-port 1253 ";
                        }
                    }
                    else
                    {
                        // Cloudflare / Google seciliyken de WinDivert icinde UDP:53 yerine
                        // ISS mudahalesinden etkilenmeyen OpenDNS UDP:443 (~64ms) kullanilir
                        dnsParam = "--dns-addr 208.67.222.222 --dns-port 443 ";
                    }

                    string arguments = $"{profileArgs} {blacklistParam}{dnsParam}".Trim();

                    for (int attempt = 0; attempt < 2; attempt++)
                    {
                        var psi = new ProcessStartInfo
                        {
                            FileName = engineExe,
                            Arguments = arguments,
                            WorkingDirectory = Path.GetDirectoryName(engineExe)!,
                            UseShellExecute = true,
                            Verb = "runas",
                            WindowStyle = ProcessWindowStyle.Hidden
                        };

                        _process = Process.Start(psi);
                        if (_process == null)
                        {
                            LastError = "goodbyedpi.exe süreci başlatılamadı.";
                            return false;
                        }

                        // Sürücü çökmesi / izin hatası kontrolü (400ms bekle)
                        System.Threading.Thread.Sleep(400);
                        if (!_process.HasExited)
                        {
                            ActivePreset = effectivePreset;
                            return true;
                        }

                        if (attempt == 0)
                        {
                            KillExisting();
                            System.Threading.Thread.Sleep(700);
                        }
                    }

                    LastError = $"goodbyedpi.exe başlatıldıktan hemen sonra kapandı (Çıkış kodu: {_process?.ExitCode}). Antivirüs yazılımı WinDivert sürücüsünü engelliyor olabilir veya sürücü kilitli kalmış olabilir.";
                    return false;
                }
                catch (Exception ex)
                {
                    LastError = ex.Message;
                    Debug.WriteLine($"NativeDpiRunner başlatma hatası: {ex.Message}");
                    return false;
                }
            }
        }

        public void Stop()
        {
            lock (_lock)
            {
                KillExisting();
                _process = null;
                ActivePreset = null;
            }
        }

        public static void ForceResetDriver()
        {
            KillExisting();
        }

        private static void KillExisting()
        {
            try
            {
                foreach (var p in Process.GetProcessesByName("goodbyedpi"))
                {
                    try { p.Kill(); p.WaitForExit(1000); } catch { }
                }
            }
            catch { }

            try
            {
                var psi = new ProcessStartInfo("sc", "stop WinDivert")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false
                };
                Process.Start(psi)?.WaitForExit(1500);
            }
            catch { }

            try
            {
                var psi = new ProcessStartInfo("sc", "delete WinDivert")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false
                };
                Process.Start(psi)?.WaitForExit(1500);
            }
            catch { }
        }

        private static bool HasActiveIPv6()
        {
            try
            {
                if (!Socket.OSSupportsIPv6) return false;
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    var ipProps = ni.GetIPProperties();
                    bool hasIpv6Gateway = ipProps.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetworkV6);
                    if (!hasIpv6Gateway) continue;

                    foreach (var addr in ipProps.UnicastAddresses)
                    {
                        if (addr.Address.AddressFamily == AddressFamily.InterNetworkV6 &&
                            !addr.Address.IsIPv6LinkLocal &&
                            !addr.Address.IsIPv6SiteLocal &&
                            !addr.Address.IsIPv6Multicast &&
                            !IsIPv6UniqueLocal(addr.Address))
                        {
                            return true;
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        private static bool IsIPv6UniqueLocal(IPAddress address)
        {
            byte[] bytes = address.GetAddressBytes();
            return bytes.Length == 16 && (bytes[0] & 0xFE) == 0xFC;
        }
    }
}
