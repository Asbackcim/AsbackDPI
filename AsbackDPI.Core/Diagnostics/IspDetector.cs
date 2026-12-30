using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using AsbackDPI.Core.Models;

namespace AsbackDPI.Core.Diagnostics
{
    public class IspDetector
    {
        private static readonly HttpClient HttpClient = new() { Timeout = TimeSpan.FromSeconds(5) };

        public static async Task<IspInfo> DetectAsync()
        {
            var info = new IspInfo();

            try
            {
                var response = await HttpClient.GetStringAsync("http://ip-api.com/json/");
                using var doc = JsonDocument.Parse(response);
                var root = doc.RootElement;

                if (root.TryGetProperty("isp", out var ispProp)) info.IspName = ispProp.GetString() ?? "Bilinmiyor";
                if (root.TryGetProperty("query", out var ipProp)) info.IpAddress = ipProp.GetString() ?? "";
                if (root.TryGetProperty("city", out var cityProp)) info.City = cityProp.GetString() ?? "";

                string lowerIsp = info.IspName.ToLowerInvariant();
                string org = root.TryGetProperty("org", out var orgProp) ? orgProp.GetString()?.ToLowerInvariant() ?? "" : "";
                string asn = root.TryGetProperty("as", out var asProp) ? asProp.GetString()?.ToLowerInvariant() ?? "" : "";

                if (lowerIsp.Contains("superonline") || lowerIsp.Contains("turkcell") || org.Contains("superonline") || asn.Contains("superonline"))
                {
                    info.RecommendedPreset = IspPreset.Superonline_NoTtl;
                    info.PresetDescription = "Turkcell Superonline (TTL-Free Alternatif 2)";
                }
                else if (lowerIsp.Contains("vodafone") || org.Contains("vodafone") || asn.Contains("vodafone"))
                {
                    info.RecommendedPreset = IspPreset.Vodafone_Aggressive;
                    info.PresetDescription = "Vodafone / Mobil (NAT Uyumlu --native-frag)";
                }
                else // Türk Telekom, TürkNet, Millenicom vb.
                {
                    info.RecommendedPreset = IspPreset.TurkTelekom_Ttl5;
                    info.PresetDescription = "Türk Telekom Altyapısı (Agresif TTL 5 Modu)";
                }
            }
            catch
            {
                info.IspName = "Algılanamadı (Çevrimdışı)";
                info.RecommendedPreset = IspPreset.TurkTelekom_Ttl5;
                info.PresetDescription = "Varsayılan: Türk Telekom (TTL 5)";
            }

            return info;
        }
    }
}
