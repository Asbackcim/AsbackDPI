using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace AsbackDPI.Core.Diagnostics
{
    public sealed class WatchedAppsSnapshot
    {
        public bool IsDiscordRunning { get; init; }
        public bool IsRobloxRunning { get; init; }
        public string[] NewlyDetectedApps { get; init; } = Array.Empty<string>();
    }

    public class AppWatcherService
    {
        private static readonly string[] DiscordProcessNames = { "Discord", "DiscordPTB", "DiscordCanary" };
        private static readonly string[] RobloxProcessNames = { "RobloxPlayerBeta", "RobloxPlayerLauncher", "RobloxStudioBeta" };

        private bool _wasDiscordRunning;
        private bool _wasRobloxRunning;

        public WatchedAppsSnapshot Poll()
        {
            bool discordNow = false;
            bool robloxNow = false;

            try
            {
                var names = Process.GetProcesses()
                    .Select(p =>
                    {
                        try { return p.ProcessName; }
                        catch { return string.Empty; }
                    })
                    .Where(n => !string.IsNullOrEmpty(n))
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

                discordNow = DiscordProcessNames.Any(names.Contains);
                robloxNow = RobloxProcessNames.Any(names.Contains);
            }
            catch { }

            var newlyDetected = new List<string>();
            if (discordNow && !_wasDiscordRunning) newlyDetected.Add("Discord");
            if (robloxNow && !_wasRobloxRunning) newlyDetected.Add("Roblox");

            _wasDiscordRunning = discordNow;
            _wasRobloxRunning = robloxNow;

            return new WatchedAppsSnapshot
            {
                IsDiscordRunning = discordNow,
                IsRobloxRunning = robloxNow,
                NewlyDetectedApps = newlyDetected.ToArray()
            };
        }
    }
}
