using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using AsbackDPI.Core.Models;
using Microsoft.Win32;

namespace AsbackDPI.Core.Proxy
{
    public class SystemProxyManager
    {
        private const int INTERNET_OPTION_SETTINGS_CHANGED = 39;
        private const int INTERNET_OPTION_REFRESH = 37;

        [DllImport("wininet.dll", SetLastError = true)]
        private static extern bool InternetSetOption(IntPtr hInternet, int dwOption, IntPtr lpBuffer, int dwBufferLength);

        [DllImport("dnsapi.dll", EntryPoint = "DnsFlushResolverCache")]
        private static extern bool DnsFlushResolverCache();

        private readonly AppConfig _config;

        public SystemProxyManager(AppConfig config)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
        }

        public void EnablePacProxy(string pacUrl)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings", true);
                if (key != null)
                {
                    key.SetValue("ProxyEnable", 0, RegistryValueKind.DWord);
                    key.SetValue("AutoConfigURL", pacUrl, RegistryValueKind.String);
                    key.DeleteValue("ProxyServer", false);
                }
                NotifyWinINet();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"EnablePacProxy hatası: {ex.Message}");
            }
        }

        public void EnableStandardProxy(string proxyServer, string bypassList)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings", true);
                if (key != null)
                {
                    key.SetValue("ProxyEnable", 1, RegistryValueKind.DWord);
                    key.SetValue("ProxyServer", proxyServer, RegistryValueKind.String);
                    key.SetValue("ProxyOverride", bypassList, RegistryValueKind.String);
                    key.DeleteValue("AutoConfigURL", false);
                }
                NotifyWinINet();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"EnableStandardProxy hatası: {ex.Message}");
            }
        }

        public void EnableUserProxyEnvironment(string proxyUrl)
        {
            try
            {
                Environment.SetEnvironmentVariable("HTTP_PROXY", proxyUrl, EnvironmentVariableTarget.User);
                Environment.SetEnvironmentVariable("HTTPS_PROXY", proxyUrl, EnvironmentVariableTarget.User);
                Environment.SetEnvironmentVariable("ALL_PROXY", proxyUrl, EnvironmentVariableTarget.User);
                Environment.SetEnvironmentVariable("NO_PROXY", "localhost,127.0.0.1", EnvironmentVariableTarget.User);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"EnableUserProxyEnvironment hatası: {ex.Message}");
            }
        }

        public static void ClearOwnedUserProxyEnvironment()
        {
            foreach (var name in new[] { "HTTP_PROXY", "HTTPS_PROXY", "ALL_PROXY" })
            {
                string? value = Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User);
                if (!string.IsNullOrWhiteSpace(value) &&
                    value.Contains("127.0.0.1:", StringComparison.OrdinalIgnoreCase))
                {
                    Environment.SetEnvironmentVariable(name, null, EnvironmentVariableTarget.User);
                }
            }

            string? noProxy = Environment.GetEnvironmentVariable("NO_PROXY", EnvironmentVariableTarget.User);
            if (string.Equals(noProxy, "localhost,127.0.0.1", StringComparison.OrdinalIgnoreCase))
            {
                Environment.SetEnvironmentVariable("NO_PROXY", null, EnvironmentVariableTarget.User);
            }
        }

        public static void RestoreDirectAccess()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings", true);
                if (key != null)
                {
                    key.SetValue("ProxyEnable", 0, RegistryValueKind.DWord);
                    key.DeleteValue("ProxyServer", false);
                    key.DeleteValue("ProxyOverride", false);
                    key.DeleteValue("AutoConfigURL", false);
                }
                ClearOwnedUserProxyEnvironment();
                DiscordProxyBridge.Disable();
                NotifyWinINet();
                DnsFlushResolverCache();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"RestoreDirectAccess hatası: {ex.Message}");
            }
        }

        public string BuildProxyOverrideString()
        {
            var sb = new StringBuilder();
            sb.Append("<local>;127.0.0.1;localhost;1.1.1.1;1.0.0.1;8.8.8.8;8.8.4.4;9.9.9.9");

            foreach (var domain in _config.DirectDomains)
            {
                sb.Append(';');
                sb.Append(domain);
            }

            return sb.ToString();
        }

        private static void NotifyWinINet()
        {
            try
            {
                InternetSetOption(IntPtr.Zero, INTERNET_OPTION_SETTINGS_CHANGED, IntPtr.Zero, 0);
                InternetSetOption(IntPtr.Zero, INTERNET_OPTION_REFRESH, IntPtr.Zero, 0);
            }
            catch { }
        }
    }
}

