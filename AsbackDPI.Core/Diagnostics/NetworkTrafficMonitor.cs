using System;
using System.Net.NetworkInformation;

namespace AsbackDPI.Core.Diagnostics
{
    public sealed class NetworkThroughputSample
    {
        public double DownloadBytesPerSec { get; init; }
        public double UploadBytesPerSec { get; init; }
        public string DownloadText { get; init; } = "0 KB/s";
        public string UploadText { get; init; } = "0 KB/s";
        public double NormalizedActivity { get; init; }
    }

    public class NetworkTrafficMonitor
    {
        private long _lastBytesReceived = -1;
        private long _lastBytesSent = -1;
        private DateTime _lastSampleTime = DateTime.MinValue;

        public NetworkThroughputSample Sample()
        {
            long totalRx = 0;
            long totalTx = 0;

            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;

                    var stats = ni.GetIPv4Statistics();
                    totalRx += stats.BytesReceived;
                    totalTx += stats.BytesSent;
                }
            }
            catch { }

            var now = DateTime.UtcNow;
            if (_lastSampleTime == DateTime.MinValue || _lastBytesReceived < 0)
            {
                _lastBytesReceived = totalRx;
                _lastBytesSent = totalTx;
                _lastSampleTime = now;
                return new NetworkThroughputSample();
            }

            double elapsed = Math.Max(0.2, (now - _lastSampleTime).TotalSeconds);
            long deltaRx = Math.Max(0, totalRx - _lastBytesReceived);
            long deltaTx = Math.Max(0, totalTx - _lastBytesSent);

            _lastBytesReceived = totalRx;
            _lastBytesSent = totalTx;
            _lastSampleTime = now;

            double rxRate = deltaRx / elapsed;
            double txRate = deltaTx / elapsed;

            // Logaritmik ölçeklendirme: 1 KB/s -> ~0.2, 100 KB/s -> ~0.55, 5+ MB/s -> ~0.98
            double totalKb = (rxRate + txRate) / 1024.0;
            double normalized = totalKb <= 0.1
                ? 0.08
                : Math.Min(1.0, Math.Max(0.12, Math.Log10(totalKb + 1.0) / 3.8));

            return new NetworkThroughputSample
            {
                DownloadBytesPerSec = rxRate,
                UploadBytesPerSec = txRate,
                DownloadText = FormatRate(rxRate),
                UploadText = FormatRate(txRate),
                NormalizedActivity = normalized
            };
        }

        private static string FormatRate(double bytesPerSec)
        {
            if (bytesPerSec < 1024) return $"{bytesPerSec:F0} B/s";
            if (bytesPerSec < 1024 * 1024) return $"{bytesPerSec / 1024.0:F1} KB/s";
            return $"{bytesPerSec / (1024.0 * 1024.0):F2} MB/s";
        }
    }
}
