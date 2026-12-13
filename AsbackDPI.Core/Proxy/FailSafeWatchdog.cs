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
    }
}
