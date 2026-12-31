using System;
using System.Diagnostics;

namespace AsbackDPI.Core.Proxy
{
    public class FailSafeWatchdog
    {
        private static bool _isRegistered = false;
        private static readonly object _lock = new();

        public static void Register()
        {
            lock (_lock)
            {
                if (_isRegistered) return;

                AppDomain.CurrentDomain.ProcessExit += (s, e) => CleanUp();
                AppDomain.CurrentDomain.UnhandledException += (s, e) => CleanUp();
                try { Console.CancelKeyPress += (s, e) => CleanUp(); } catch { }

                _isRegistered = true;
            }
        }

        public static void CleanUp()
        {
            if (OtherAsbackInstanceRunning())
            {
                return;
            }

            try
            {
                SystemProxyManager.RestoreDirectAccess();
            }
            catch { }

            try
            {
                foreach (var p in Process.GetProcessesByName("goodbyedpi"))
                {
                    try { p.Kill(); } catch { }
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
                Process.Start(psi)?.WaitForExit(1000);
            }
            catch { }
        }

        private static bool OtherAsbackInstanceRunning()
        {
            try
            {
                int self = Environment.ProcessId;
                foreach (var process in Process.GetProcessesByName("AsbackDPI.Wpf"))
                {
                    if (process.Id != self)
                    {
                        return true;
                    }
                }
            }
            catch { }

            return false;
        }
    }
}
