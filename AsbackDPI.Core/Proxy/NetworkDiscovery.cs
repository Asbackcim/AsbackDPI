using System;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using QRCoder;

namespace AsbackDPI.Core.Proxy
{
    public class NetworkInfoResult
    {
        public string LocalIp { get; set; } = "127.0.0.1";
        public int ProxyPort { get; set; } = 8085;
        public int PacPort { get; set; } = 8086;
        public string PacUrl { get; set; } = "";
        public string MobileConfigPayload { get; set; } = "";
        public byte[]? QrCodePngBytes { get; set; }
    }

    public static class NetworkDiscovery
    {
        public static string GetLocalIpAddress()
        {
            try
            {
                // En uygun aktif yerel ağ adaptörünü bul
                using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, 0);
                socket.Connect("8.8.8.8", 65530);
                if (socket.LocalEndPoint is IPEndPoint endPoint)
                {
                    return endPoint.Address.ToString();
                }
            }
            catch
            {
                // Fallback: Ağ arayüzlerini tara
                foreach (var netInterface in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (netInterface.OperationalStatus == OperationalStatus.Up &&
                        netInterface.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                    {
                        var props = netInterface.GetIPProperties();
                        foreach (var addr in props.UnicastAddresses)
                        {
                            if (addr.Address.AddressFamily == AddressFamily.InterNetwork)
                            {
                                string ip = addr.Address.ToString();
                                if (!ip.StartsWith("169.254.")) // Otomatik özel IP değilse
                                {
                                    return ip;
                                }
                            }
                        }
                    }
                }
            }
            return "127.0.0.1";
        }

        public static NetworkInfoResult GetNetworkInfo(int proxyPort, int pacPort)
        {
            string ip = GetLocalIpAddress();
            string pacUrl = $"http://{ip}:{pacPort}/proxy.pac";
            string payload = $"asback://bridge?ip={ip}&port={proxyPort}&pac={pacUrl}";

            byte[]? qrBytes = null;
            try
            {
                using var qrGenerator = new QRCodeGenerator();
                using var qrCodeData = qrGenerator.CreateQrCode(pacUrl, QRCodeGenerator.ECCLevel.M);
                using var qrCode = new PngByteQRCode(qrCodeData);
                qrBytes = qrCode.GetGraphic(8);
            }
            catch { }

            return new NetworkInfoResult
            {
                LocalIp = ip,
                ProxyPort = proxyPort,
                PacPort = pacPort,
                PacUrl = pacUrl,
                MobileConfigPayload = payload,
                QrCodePngBytes = qrBytes
            };
        }
    }
}
