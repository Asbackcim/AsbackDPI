using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AsbackDPI.Core.Models;

namespace AsbackDPI.Core.Proxy
{
    public class PacServer
    {
        private readonly AppConfig _config;
        private TcpListener? _listener;
        private CancellationTokenSource? _cts;

        public PacServer(AppConfig config)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
        }

        public string PacUrl => $"http://127.0.0.1:{_config.PacPort}/proxy.pac";
        public string MobilePacUrl => $"http://{NetworkDiscovery.GetLocalIpAddress()}:{_config.PacPort}/proxy.pac";

        public void Start()
        {
            if (_listener != null) return;

            try
            {
                _cts = new CancellationTokenSource();
                _listener = new TcpListener(IPAddress.Any, _config.PacPort);
                _listener.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                _listener.Start(64);
                Task.Run(() => AcceptLoopAsync(_cts.Token));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"PacServer başlatılamadı: {ex.Message}");
                _listener = null;
            }
        }

        public void Stop()
        {
            _cts?.Cancel();
            try { _listener?.Stop(); } catch { }
            _listener = null;
        }

        private async Task AcceptLoopAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested && _listener != null)
            {
                try
                {
                    var client = await _listener.AcceptTcpClientAsync(token);
                    _ = ProcessClientAsync(client, token);
                }
                catch (OperationCanceledException) { break; }
                catch { if (token.IsCancellationRequested) break; }
            }
        }

        private async Task ProcessClientAsync(TcpClient client, CancellationToken token)
        {
            try
            {
                using (client)
                {
                    using var stream = client.GetStream();
                    using var readCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                    readCts.CancelAfter(TimeSpan.FromSeconds(5));

                    var reqBuf = new byte[1024];
                    _ = await stream.ReadAsync(reqBuf.AsMemory(0, reqBuf.Length), readCts.Token);

                    string pacContent = GeneratePacScript();
                    byte[] body = Encoding.UTF8.GetBytes(pacContent);
                    string header =
                        "HTTP/1.1 200 OK\r\n" +
                        "Content-Type: application/x-ns-proxy-autoconfig\r\n" +
                        $"Content-Length: {body.Length}\r\n" +
                        "Cache-Control: no-cache, no-store, must-revalidate\r\n" +
                        "Connection: close\r\n\r\n";
                    byte[] headerBytes = Encoding.ASCII.GetBytes(header);

                    await stream.WriteAsync(headerBytes.AsMemory(0, headerBytes.Length), readCts.Token);
                    await stream.WriteAsync(body.AsMemory(0, body.Length), readCts.Token);
                }
            }
            catch { }
        }

        public string GeneratePacScript()
        {
            var sb = new StringBuilder();
            sb.AppendLine("function FindProxyForURL(url, host) {");
            sb.AppendLine("    // Yerel ag ve localhost");
            sb.AppendLine("    if (isPlainHostName(host) || shExpMatch(host, \"127.0.0.1\") || shExpMatch(host, \"192.168.*\") || shExpMatch(host, \"10.*\") || shExpMatch(host, \"172.16.*\")) return \"DIRECT\";");
            sb.AppendLine();
            sb.AppendLine("    // KESINLIKLE DOGRUDAN: Turk Bankalari, Xbox ve Oyun CDN (0 Mudahale)");

            foreach (var domain in _config.DirectDomains)
            {
                sb.AppendLine($"    if ({BuildPacHostCondition(domain)}) return \"DIRECT\";");
            }

            sb.AppendLine();

            if (_config.Mode == RoutingMode.SmartBlacklist)
            {
                sb.AppendLine("    // AKILLI PAKET MODU: Sadece secili DPI paketleri uzerinden gecer");
                foreach (var domain in _config.TargetDomains)
                {
                    sb.AppendLine($"    if ({BuildPacHostCondition(domain)}) return \"PROXY 127.0.0.1:{_config.ProxyPort}; DIRECT\";");
                }
                sb.AppendLine("    return \"DIRECT\";");
            }
            else
            {
                sb.AppendLine("    // GLOBAL DPI MODU: Korumali siteler haric TUM siteler");
                sb.AppendLine($"    return \"PROXY 127.0.0.1:{_config.ProxyPort}; DIRECT\";");
            }

            sb.AppendLine("}");
            return sb.ToString();
        }

        private static string BuildPacHostCondition(string pattern)
        {
            string clean = (pattern ?? "").Trim().ToLowerInvariant();
            if (clean.StartsWith("*."))
            {
                string root = clean.Substring(2);
                return $"shExpMatch(host, \"{root}\") || shExpMatch(host, \"{clean}\")";
            }
            return $"shExpMatch(host, \"{clean}\")";
        }
    }
}
