using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using AsbackDPI.Core.Models;

namespace AsbackDPI.Core.Dns
{
    public class DoHClient
    {
        private readonly HttpClient _httpClient;
        private readonly ConcurrentDictionary<string, (IPAddress[] IPs, DateTime Expiry)> _cache = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, Task<IPAddress[]>> _inFlight = new(StringComparer.OrdinalIgnoreCase);
        private readonly AppConfig _config;

        public DoHClient(AppConfig config)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));

            // DoH sorgulari asla yerel sistem proxy'si (127.0.0.1:8085) uzerinden gecmemeli;
            // aksi halde kendi kendine proxy dongusu (self-loop) ve ciddi gecikme olusur.
            var handler = new SocketsHttpHandler
            {
                UseProxy = false,
                Proxy = null,
                PooledConnectionLifetime = TimeSpan.FromMinutes(10),
                ConnectTimeout = TimeSpan.FromSeconds(3)
            };
            _httpClient = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(4)
            };
            _httpClient.DefaultRequestHeaders.Add("Accept", "application/dns-json");
        }

        private static readonly Dictionary<string, IPAddress> KnownFastIps = new(StringComparer.OrdinalIgnoreCase)
        {
            ["discord.com"] = IPAddress.Parse("162.159.135.232"),
            ["gateway.discord.gg"] = IPAddress.Parse("162.159.135.232"),
            ["updates.discord.com"] = IPAddress.Parse("162.159.135.232"),
            ["cdn.discordapp.com"] = IPAddress.Parse("162.159.130.233"),
            ["discordapp.com"] = IPAddress.Parse("162.159.135.232"),
            ["discord.gg"] = IPAddress.Parse("162.159.135.232"),
            ["status.discord.com"] = IPAddress.Parse("162.159.135.232"),
            ["dl-discord.com"] = IPAddress.Parse("162.159.135.232")
        };

        public async Task<IPAddress[]> ResolveAsync(string host)
        {
            if (IPAddress.TryParse(host, out var parsedIp))
            {
                return new[] { parsedIp };
            }

            // TTNet tarafindan engellenmemis bilinen hizli IP'ler
            if (KnownFastIps.TryGetValue(host, out var fastIp))
            {
                return new[] { fastIp, IPAddress.Parse("162.159.137.232") };
            }

            // Önbellek kontrolü
            if (_cache.TryGetValue(host, out var cached) && cached.Expiry > DateTime.UtcNow)
            {
                return cached.IPs;
            }

            // Ayni host icin eszamanli gelen istekleri tek sorguda birlestir (cache stampede onlemi)
            var task = _inFlight.GetOrAdd(host, h => ResolveUncachedAsync(h));
            try
            {
                return await task;
            }
            finally
            {
                _inFlight.TryRemove(host, out _);
            }
        }

        private async Task<IPAddress[]> ResolveUncachedAsync(string host)
        {
            if (_cache.TryGetValue(host, out var cached) && cached.Expiry > DateTime.UtcNow)
            {
                return cached.IPs;
            }

            if (_config.Dns == DnsProvider.System)
            {
                var sysIps = await System.Net.Dns.GetHostAddressesAsync(host);
                if (sysIps.Length > 0)
                {
                    _cache[host] = (sysIps, DateTime.UtcNow.AddSeconds(120));
                }
                return sysIps;
            }

            try
            {
                string endpoint = _config.Dns switch
                {
                    DnsProvider.Google => "https://dns.google/resolve?name=" + Uri.EscapeDataString(host) + "&type=A",
                    DnsProvider.Quad9 => "https://dns.quad9.net:5053/dns-query?name=" + Uri.EscapeDataString(host) + "&type=A",
                    _ => "https://1.1.1.1/dns-query?name=" + Uri.EscapeDataString(host) + "&type=A"
                };

                var response = await _httpClient.GetStringAsync(endpoint);
                using var doc = JsonDocument.Parse(response);
                
                var ips = new List<IPAddress>();
                int minTtl = 300;

                if (doc.RootElement.TryGetProperty("Answer", out var answerArray))
                {
                    foreach (var item in answerArray.EnumerateArray())
                    {
                        if (item.TryGetProperty("type", out var typeProp) && typeProp.GetInt32() == 1) // Type 1 = A Record
                        {
                            if (item.TryGetProperty("data", out var dataProp) &&
                                IPAddress.TryParse(dataProp.GetString(), out var ip))
                            {
                                ips.Add(ip);
                            }

                            if (item.TryGetProperty("TTL", out var ttlProp))
                            {
                                minTtl = Math.Min(minTtl, ttlProp.GetInt32());
                            }
                        }
                    }
                }

                if (ips.Count > 0)
                {
                    var result = ips.ToArray();
                    _cache[host] = (result, DateTime.UtcNow.AddSeconds(Math.Clamp(minTtl, 120, 600)));
                    return result;
                }
            }
            catch
            {
                // DoH başarısız olursa sistem DNS'ine güvenli geri dönüş (fallback)
            }

            var fallbackIps = await System.Net.Dns.GetHostAddressesAsync(host);
            if (fallbackIps.Length > 0)
            {
                _cache[host] = (fallbackIps, DateTime.UtcNow.AddSeconds(60));
            }
            return fallbackIps;
        }
    }
}

