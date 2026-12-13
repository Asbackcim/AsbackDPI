using System;
using System.Buffers;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using AsbackDPI.Core.Dns;
using AsbackDPI.Core.Models;
using AsbackDPI.Core.Rules;

namespace AsbackDPI.Core.Engine
{
    public class DpiProxyServer
    {
        private readonly AppConfig _config;
        private readonly RuleEngine _ruleEngine;
        private readonly DoHClient _dohClient;
        private TcpListener? _listener;
        private CancellationTokenSource? _cts;
        private readonly EngineStats _stats = new();

        public event Action<string, bool, string>? OnTrafficLogged;
        public EngineStats Stats => _stats;
        public bool IsRunning => _listener != null;

        public DpiProxyServer(AppConfig config, RuleEngine ruleEngine, DoHClient dohClient)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _ruleEngine = ruleEngine ?? throw new ArgumentNullException(nameof(ruleEngine));
            _dohClient = dohClient ?? throw new ArgumentNullException(nameof(dohClient));
        }

        public void Start()
        {
            if (_listener != null) return;

            _cts = new CancellationTokenSource();

            try
            {
                _listener = new TcpListener(IPAddress.Any, _config.ProxyPort);
                _listener.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                _listener.Start(256);
            }
            catch (SocketException ex) when (ex.SocketErrorCode == SocketError.AddressAlreadyInUse)
            {
                // Port başka bir artık süreç tarafından tutuluyorsa temizle ve yeniden dene
                KillProcessHoldingPort(_config.ProxyPort);
                Thread.Sleep(300);
                _listener = new TcpListener(IPAddress.Any, _config.ProxyPort);
                _listener.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                _listener.Start(256);
            }

            _stats.IsRunning = true;
            _stats.ActiveModeString = _config.Mode == RoutingMode.SmartBlacklist ? "Akıllı İzin Modu" : "Tam Koruma Modu";

            Task.Run(() => AcceptLoopAsync(_cts.Token));
        }

        private static void KillProcessHoldingPort(int port)
        {
            try
            {
                int currentPid = Environment.ProcessId;
                var psi = new ProcessStartInfo("netstat", "-ano -p tcp")
                {
                    RedirectStandardOutput = true,
                    CreateNoWindow = true,
                    UseShellExecute = false
                };
                using var proc = Process.Start(psi);
                if (proc != null)
                {
                    string output = proc.StandardOutput.ReadToEnd();
                    proc.WaitForExit(1500);
                    foreach (var line in output.Split('\n'))
                    {
                        if (line.Contains($":{port}") && line.Contains("LISTENING"))
                        {
                            var parts = line.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                            if (parts.Length >= 5 && int.TryParse(parts[parts.Length - 1], out int pid) && pid != currentPid && pid > 4)
                            {
                                try { Process.GetProcessById(pid).Kill(); } catch { }
                            }
                        }
                    }
                }
            }
            catch { }
        }

        public void Stop()
        {
            _stats.IsRunning = false;
            _stats.ActiveModeString = "Durduruldu";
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
                    _ = Task.Run(() => HandleClientAsync(client, token), token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch
                {
                    if (token.IsCancellationRequested) break;
                }
            }
        }

        private const int RelayBufferSize = 131072; // 128 KB havuzlu tampon (yüksek aktarım hızı)
        private const int SocketBufferSize = 262144; // 256 KB çekirdek soket tamponu
        private static readonly TimeSpan TunnelIdleTimeout = TimeSpan.FromMinutes(3);
        private static readonly TimeSpan HalfCloseDrainTimeout = TimeSpan.FromSeconds(15);

        private async Task HandleClientAsync(TcpClient client, CancellationToken token)
        {
            using (client)
            {
                client.NoDelay = true;
                client.ReceiveBufferSize = SocketBufferSize;
                client.SendBufferSize = SocketBufferSize;
                using var clientStream = client.GetStream();

                try
                {
                    using var headerCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                    headerCts.CancelAfter(TimeSpan.FromSeconds(15));

                    // İlk HTTP istek başlığını oku
                    var headerBuffer = ArrayPool<byte>.Shared.Rent(8192);
                    int readBytes;
                    string method;
                    string target;
                    string[] lines;
                    try
                    {
                        readBytes = await clientStream.ReadAsync(headerBuffer.AsMemory(0, 8192), headerCts.Token);
                        if (readBytes <= 0) return;

                        string headerText = Encoding.ASCII.GetString(headerBuffer, 0, readBytes);
                        lines = headerText.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
                        if (lines.Length == 0) return;

                        var requestLineParts = lines[0].Split(' ');
                        if (requestLineParts.Length < 2) return;

                        method = requestLineParts[0].ToUpperInvariant();
                        target = requestLineParts[1];
                    }
                    catch
                    {
                        ArrayPool<byte>.Shared.Return(headerBuffer);
                        throw;
                    }

                    _stats.IncrementTotalRequests();

                    if (method == "CONNECT")
                    {
                        ArrayPool<byte>.Shared.Return(headerBuffer);
                        await HandleConnectTunnelAsync(client, clientStream, target, token);
                    }
                    else
                    {
                        try
                        {
                            await HandlePlainHttpAsync(client, clientStream, headerBuffer, readBytes, target, lines, token);
                        }
                        finally
                        {
                            ArrayPool<byte>.Shared.Return(headerBuffer);
                        }
                    }
                }
                catch
                {
                    // Bağlantı hataları sessizce yutulur
                }
            }
        }

        private static void TunnelLog(string msg)
        {
            // Disk I/O darboğazını ve gecikmeyi önlemek için loglama pasif
        }

        private async Task HandleConnectTunnelAsync(TcpClient client, NetworkStream clientStream, string target, CancellationToken token)
        {
            var parts = target.Split(':');
            string host = parts[0];
            int port = parts.Length > 1 && int.TryParse(parts[1], out int p) ? p : 443;

            TunnelLog($"CONNECT start for {host}:{port}");
            bool applyDpi = _ruleEngine.ShouldApplyDpi(host, _config.Mode);
            TunnelLog($"applyDpi = {applyDpi}");

            var ips = await _dohClient.ResolveAsync(host);
            if (ips == null || ips.Length == 0)
            {
                TunnelLog($"DNS resolve FAILED for {host}");
                return;
            }
            TunnelLog($"Resolved {host} to {ips[0]}");

            TcpClient? remoteClient = null;
            NetworkStream? remoteStream = null;

            foreach (var ip in ips)
            {
                try
                {
                    var rc = new TcpClient
                    {
                        NoDelay = true,
                        ReceiveBufferSize = SocketBufferSize,
                        SendBufferSize = SocketBufferSize
                    };
                    using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                    connectCts.CancelAfter(TimeSpan.FromSeconds(3));
                    await rc.ConnectAsync(ip, port, connectCts.Token);
                    remoteClient = rc;
                    remoteStream = rc.GetStream();
                    TunnelLog($"Connected to remote {ip}:{port}");
                    break;
                }
                catch (Exception ex)
                {
                    TunnelLog($"Connect to {ip}:{port} failed: {ex.Message}");
                }
            }

            if (remoteClient == null || remoteStream == null)
            {
                TunnelLog($"All remote connects failed for {host}");
                return;
            }

            using (remoteClient)
            using (remoteStream)
            {
                byte[] established = Encoding.ASCII.GetBytes("HTTP/1.1 200 Connection Established\r\n\r\n");
                await clientStream.WriteAsync(established.AsMemory(0, established.Length), token);
                TunnelLog("Sent 200 Connection Established to client");

                using var helloCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                helloCts.CancelAfter(TimeSpan.FromSeconds(15));

                var helloBuffer = ArrayPool<byte>.Shared.Rent(16384);
                int helloRead;
                try
                {
                    helloRead = await clientStream.ReadAsync(helloBuffer.AsMemory(0, 16384), helloCts.Token);
                    TunnelLog($"Read from client: {helloRead} bytes");
                    if (helloRead <= 0) return;

                    if (applyDpi)
                    {
                        var sniResult = TlsSniParser.Parse(helloBuffer, helloRead);
                        int splitOffset = _config.SniSplitOffset > 0 ? _config.SniSplitOffset : 2;
                        int split = sniResult.IsTlsHandshake ? splitOffset : Math.Min(splitOffset, helloRead);
                        int delay = Math.Clamp(_config.SniSplitDelayMs, 10, 50);

                        await remoteStream.WriteAsync(helloBuffer.AsMemory(0, split), token);
                        await remoteStream.FlushAsync(token);
                        await Task.Delay(delay, token);
                        await remoteStream.WriteAsync(helloBuffer.AsMemory(split, helloRead - split), token);

                        _stats.IncrementDpiBypassed();
                        OnTrafficLogged?.Invoke(host, true, "TLS SNI Parçalama");
                    }
                    else
                    {
                        await remoteStream.WriteAsync(helloBuffer.AsMemory(0, helloRead), token);

                        _stats.IncrementDirectBypassed();
                        OnTrafficLogged?.Invoke(host, false, "Doğrudan Akış");
                    }
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(helloBuffer);
                }

                await RunBidirectionalRelayAsync(client, clientStream, remoteClient, remoteStream, token);
            }
        }

        private async Task HandlePlainHttpAsync(TcpClient client, NetworkStream clientStream, byte[] initialBuffer, int initialLen, string target, string[] lines, CancellationToken token)
        {
            string host = "";
            int port = 80;

            foreach (var line in lines)
            {
                if (line.StartsWith("Host:", StringComparison.OrdinalIgnoreCase))
                {
                    var hostParts = line.Substring(5).Trim().Split(':');
                    host = hostParts[0];
                    if (hostParts.Length > 1 && int.TryParse(hostParts[1], out int p)) port = p;
                    break;
                }
            }

            if (string.IsNullOrEmpty(host)) return;

            bool applyDpi = _ruleEngine.ShouldApplyDpi(host, _config.Mode);
            var ips = await _dohClient.ResolveAsync(host);
            if (ips == null || ips.Length == 0) return;

            using var remoteClient = new TcpClient
            {
                NoDelay = true,
                ReceiveBufferSize = SocketBufferSize,
                SendBufferSize = SocketBufferSize
            };
            using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(token);
            connectCts.CancelAfter(TimeSpan.FromSeconds(3));
            await remoteClient.ConnectAsync(ips[0], port, connectCts.Token);
            using var remoteStream = remoteClient.GetStream();

            if (applyDpi && _config.EnableFakeHeaders)
            {
                // Düz HTTP için başlık boşluk modifikasyonu ile DPI atlatma
                string modified = Encoding.ASCII.GetString(initialBuffer, 0, initialLen);
                modified = modified.Replace("Host:", "hoSt: ");
                byte[] modBytes = Encoding.ASCII.GetBytes(modified);

                int split = Math.Min(10, modBytes.Length);
                await remoteStream.WriteAsync(modBytes.AsMemory(0, split), token);
                await Task.Delay(2, token);
                await remoteStream.WriteAsync(modBytes.AsMemory(split, modBytes.Length - split), token);
                _stats.IncrementDpiBypassed();
                OnTrafficLogged?.Invoke(host, true, "HTTP Başlık Bölündü");
            }
            else
            {
                await remoteStream.WriteAsync(initialBuffer.AsMemory(0, initialLen), token);
                _stats.IncrementDirectBypassed();
                OnTrafficLogged?.Invoke(host, false, "Doğrudan Akış");
            }

            await RunBidirectionalRelayAsync(client, clientStream, remoteClient, remoteStream, token);
        }

        private async Task RunBidirectionalRelayAsync(TcpClient client, NetworkStream clientStream, TcpClient remoteClient, NetworkStream remoteStream, CancellationToken token)
        {
            using var tunnelCts = CancellationTokenSource.CreateLinkedTokenSource(token);
            var c2r = RelayStreamAsync(clientStream, remoteStream, remoteClient, tunnelCts.Token);
            var r2c = RelayStreamAsync(remoteStream, clientStream, client, tunnelCts.Token);

            var first = await Task.WhenAny(c2r, r2c);
            var second = first == c2r ? r2c : c2r;

            // Bir yön temiz kapandıysa diğer yöne yanıtı tamamlaması için kısa süre tanı, takılırsa kapat
            tunnelCts.CancelAfter(HalfCloseDrainTimeout);
            try
            {
                await second;
            }
            catch { }
        }

        private async Task RelayStreamAsync(NetworkStream source, NetworkStream destination, TcpClient destinationClient, CancellationToken token)
        {
            var buffer = ArrayPool<byte>.Shared.Rent(RelayBufferSize);
            using var idleCts = CancellationTokenSource.CreateLinkedTokenSource(token);
            try
            {
                while (!token.IsCancellationRequested)
                {
                    idleCts.CancelAfter(TunnelIdleTimeout);
                    int bytesRead = await source.ReadAsync(buffer.AsMemory(0, RelayBufferSize), idleCts.Token);
                    if (bytesRead <= 0)
                    {
                        try { destinationClient.Client.Shutdown(SocketShutdown.Send); } catch { }
                        break;
                    }

                    await destination.WriteAsync(buffer.AsMemory(0, bytesRead), token);
                    _stats.AddBytes(bytesRead);
                }
            }
            catch (Exception ex)
            {
                TunnelLog($"Relay Exception: {ex.Message}");
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }
    }
}

