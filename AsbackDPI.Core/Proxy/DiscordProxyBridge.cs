using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Win32;

namespace AsbackDPI.Core.Proxy
{
    /// <summary>
    /// Discord güncelleyicisi sistem PAC dosyasını kullanmaz. Bu köprü yalnızca Discord
    /// süreçlerine yerel proxy uygular; diğer uygulamalar doğrudan hatta kalır.
    /// </summary>
    public static class DiscordProxyBridge
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string DiscordRunValue = "Discord";
        private static readonly string StateDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "AsbackDPI");
        private static readonly string BackupPath = Path.Combine(StateDir, "discord-bridge.json");
        private static readonly string LauncherPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AsbackDPI",
            "launch-discord.cmd");

        public static void Enable(int proxyPort)
        {
            try
            {
                Directory.CreateDirectory(StateDir);
                Directory.CreateDirectory(Path.GetDirectoryName(LauncherPath)!);
                WriteLauncher(proxyPort);
                RedirectDiscordAutoStart();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"DiscordProxyBridge.Enable hatası: {ex.Message}");
            }
        }

        public static void Disable()
        {
            try
            {
                RestoreDiscordAutoStart();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"DiscordProxyBridge.Disable hatası: {ex.Message}");
            }
        }

        private static void WriteLauncher(int proxyPort)
        {
            string discordExe = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Discord",
                "Discord.exe");

            var sb = new StringBuilder();
            sb.AppendLine("@echo off");
            sb.AppendLine("setlocal");
            sb.AppendLine($"set \"PROXY=http://127.0.0.1:{proxyPort}\"");
            sb.AppendLine($"set \"DISCORD={discordExe}\"");
            sb.AppendLine("netstat -ano | findstr \"LISTENING\" | findstr \":" + proxyPort + "\" >nul");
            sb.AppendLine("if errorlevel 1 (");
            sb.AppendLine("  start \"\" \"%DISCORD%\" --processStart Discord.exe --process-start-args \"--start-inactive\"");
            sb.AppendLine("  exit /b 0");
            sb.AppendLine(")");
            sb.AppendLine("set \"HTTP_PROXY=%PROXY%\"");
            sb.AppendLine("set \"HTTPS_PROXY=%PROXY%\"");
            sb.AppendLine("set \"ALL_PROXY=%PROXY%\"");
            sb.AppendLine("set \"NO_PROXY=localhost,127.0.0.1\"");
            sb.AppendLine("start \"\" \"%DISCORD%\" --processStart Discord.exe --process-start-args \"--start-inactive\"");
            File.WriteAllText(LauncherPath, sb.ToString(), Encoding.ASCII);
        }

        private static void RedirectDiscordAutoStart()
        {
            if (!File.Exists(LauncherPath)) return;

            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true);
            if (key == null) return;

            string? current = key.GetValue(DiscordRunValue)?.ToString();
            if (string.IsNullOrWhiteSpace(current)) return;
            if (current.Contains("launch-discord.cmd", StringComparison.OrdinalIgnoreCase)) return;

            SaveRunBackupIfNeeded(current);
            key.SetValue(DiscordRunValue, $"\"{LauncherPath}\"");
        }

        private static void RestoreDiscordAutoStart()
        {
            if (!File.Exists(BackupPath)) return;

            var backup = JsonNode.Parse(File.ReadAllText(BackupPath)) as JsonObject;
            string? original = backup?["discordRun"]?.GetValue<string>();
            if (string.IsNullOrWhiteSpace(original)) return;

            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true);
            key?.SetValue(DiscordRunValue, original);
        }

        private static void SaveRunBackupIfNeeded(string current)
        {
            if (File.Exists(BackupPath))
            {
                var existing = JsonNode.Parse(File.ReadAllText(BackupPath)) as JsonObject;
                if (existing?["discordRun"] != null) return;
            }

            var backup = new JsonObject { ["discordRun"] = current };
            Directory.CreateDirectory(StateDir);
            File.WriteAllText(BackupPath, backup.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }
    }
}
