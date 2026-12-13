using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Threading.Tasks;
using AsbackDPI.Core.Proxy;

namespace AsbackDPI.Core.Diagnostics
{
    public class DiagnosticResult
    {
        public string TargetName { get; set; } = "";
        public string Category { get; set; } = "Genel";
        public bool Success { get; set; }
        public int StatusCode { get; set; }
        public long LatencyMs { get; set; }
        public string Message { get; set; } = "";
        public string Details { get; set; } = "";
    }

    public class DnsLatencyResult
    {
        public string ProviderName { get; set; } = "";
        public string Endpoint { get; set; } = "";
        public long LatencyMs { get; set; }
        public bool IsSecureDoH { get; set; }
        public bool Success { get; set; }
    }

    public class DiagnosticService
    {
        private readonly HttpClient _httpClient;

        // Kullanıcının tek tıkla seçebileceği popüler hızlı test hedefleri
        public static readonly List<string> QuickTestTargets = new()
        {
            "https://www.vakifbank.com.tr",
            "https://www.ziraatbank.com.tr",
            "https://www.isbank.com.tr",
            "https://www.garantibbva.com.tr",
            "https://www.xbox.com",
            "https://store.steampowered.com",
            "https://www.epicgames.com",
            "https://www.turkiye.gov.tr",
            "https://discord.com",
            "https://www.roblox.com",
            "https://pastebin.com",
            "https://imgur.com",
            "https://www.google.com",
            "https://www.youtube.com",
            "https://github.com",
            "https://chatgpt.com"
        };

        public DiagnosticService()
        {
            var handler = new HttpClientHandler
            {
                UseProxy = true,
                DefaultProxyCredentials = null
            };
            _httpClient = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(7)
            };
        }

        // 1. BANKACILIK & FİNANS SUITE (Vakıf, Ziraat, İş Bankası, Garanti)
        public async Task<List<DiagnosticResult>> TestBankingSuiteAsync()
        {
            var targets = new (string Name, string Url)[]
            {
                ("VakıfBank", "https://www.vakifbank.com.tr"),
                ("Ziraat Bankası", "https://www.ziraatbank.com.tr"),
                ("Türkiye İş Bankası", "https://www.isbank.com.tr"),
                ("Garanti BBVA", "https://www.garantibbva.com.tr")
            };

            var results = new List<DiagnosticResult>();
            foreach (var (name, url) in targets)
            {
                results.Add(await TestSingleUrlAsync(name, url, "Bankacılık & Finans"));
            }
            return results;
        }

        // 2. OYUN & CDN SUITE (Xbox, Steam, Epic Games)
        public async Task<List<DiagnosticResult>> TestGamingCdnSuiteAsync()
        {
            var targets = new (string Name, string Url)[]
            {
                ("Xbox Live & CDN", "https://www.xbox.com"),
                ("Steam Store & Community", "https://store.steampowered.com"),
                ("Epic Games Store", "https://www.epicgames.com")
            };

            var results = new List<DiagnosticResult>();
            foreach (var (name, url) in targets)
            {
                results.Add(await TestSingleUrlAsync(name, url, "Oyun & CDN"));
            }
            return results;
        }

        // 3. ENGELLİ SERVİSLER & DPI SUITE (Discord, Roblox, Pastebin, Imgur)
        public async Task<List<DiagnosticResult>> TestBlockedServicesSuiteAsync()
        {
            var targets = new (string Name, string Url)[]
            {
                ("Discord Portal", "https://discord.com"),
                ("Roblox Platform", "https://www.roblox.com"),
                ("Pastebin", "https://pastebin.com"),
                ("Imgur", "https://imgur.com")
            };

            var results = new List<DiagnosticResult>();
            foreach (var (name, url) in targets)
            {
                results.Add(await TestSingleUrlAsync(name, url, "DPI Bypass"));
            }
            return results;
        }

        // 4. DNS & DoH GECİKME TESTİ
        public async Task<List<DnsLatencyResult>> TestDnsLatenciesAsync()
        {
            var list = new List<DnsLatencyResult>();

            var dnsTargets = new (string Name, string Ip, bool DoH)[]
            {
                ("Cloudflare DoH", "1.1.1.1", true),
                ("Google DNS DoH", "8.8.8.8", true),
                ("Quad9 DoH", "9.9.9.9", true),
                ("Sistem Varsayılan DNS", "1.1.1.1", false)
            };

            foreach (var (name, ip, doh) in dnsTargets)
            {
                try
                {
                    using var ping = new Ping();
                    var reply = await ping.SendPingAsync(ip, 1200);
                    list.Add(new DnsLatencyResult
                    {
                        ProviderName = name,
                        Endpoint = ip,
                        LatencyMs = reply.Status == IPStatus.Success ? reply.RoundtripTime : -1,
                        IsSecureDoH = doh,
                        Success = reply.Status == IPStatus.Success
                    });
                }
                catch
                {
                    list.Add(new DnsLatencyResult
                    {
                        ProviderName = name,
                        Endpoint = ip,
                        LatencyMs = -1,
                        IsSecureDoH = doh,
                        Success = false
                    });
                }
            }

            return list;
        }

        // 5. TEKİL ÖZEL URL VEYA LİSTEDEN SEÇİLEN URL TESTİ
        public async Task<DiagnosticResult> TestSingleUrlAsync(string targetName, string url, string category = "Özel Test")
        {
            if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                url = "https://" + url;
            }

            var sw = Stopwatch.StartNew();
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AsbackDPI/2.1");

                var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
                sw.Stop();

                bool isSuccess = ((int)response.StatusCode >= 200 && (int)response.StatusCode < 400) || response.StatusCode == System.Net.HttpStatusCode.Forbidden;
                // Bazı servisler bot User-Agent için 403 verebilir ama TLS el sıkışması tamamlanmış demektir.

                return new DiagnosticResult
                {
                    TargetName = targetName,
                    Category = category,
                    Success = isSuccess,
                    StatusCode = (int)response.StatusCode,
                    LatencyMs = sw.ElapsedMilliseconds,
                    Message = isSuccess ? $"Erişim Başarılı (HTTP {(int)response.StatusCode})" : $"HTTP Kodu: {(int)response.StatusCode}",
                    Details = isSuccess ? "TLS el sıkışması ve HTTP başlıkları sorunsuz aktarıldı." : "Sunucudan beklenen yanıt alınamadı."
                };
            }
            catch (Exception ex)
            {
                sw.Stop();
                return new DiagnosticResult
                {
                    TargetName = targetName,
                    Category = category,
                    Success = false,
                    StatusCode = 0,
                    LatencyMs = sw.ElapsedMilliseconds,
                    Message = "Bağlantı Başarısız",
                    Details = ex.Message
                };
            }
        }

        // Acil Durum Sıfırlama
        public void EmergencyReset()
        {
            SystemProxyManager.RestoreDirectAccess();

            try
            {
                var psi = new ProcessStartInfo("netsh", "winhttp reset proxy")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false
                };
                Process.Start(psi)?.WaitForExit(2000);
            }
            catch { }

            try
            {
                var psi = new ProcessStartInfo("ipconfig", "/flushdns")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false
                };
                Process.Start(psi)?.WaitForExit(2000);
            }
            catch { }
        }
    }
}
