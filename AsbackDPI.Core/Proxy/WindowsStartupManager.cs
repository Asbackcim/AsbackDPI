using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security;
using System.Security.Principal;
using Microsoft.Win32;

namespace AsbackDPI.Core.Proxy
{
    public sealed class StartupStatusInfo
    {
        public bool IsEnabled { get; set; }
        public bool IsHealthy { get; set; }
        public string Method { get; set; } = "Kapalı";
        public string TargetPath { get; set; } = "";
        public string SummaryText { get; set; } = "Başlangıçta otomatik açılma kapalı";
    }

    public static class WindowsStartupManager
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AppName = "AsbackDPI";
        private const string TaskName = "AsbackDPI_AutoStart";

        public static string? ResolveExecutablePath()
        {
            string? processPath = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(processPath) &&
                !Path.GetFileNameWithoutExtension(processPath).Equals("dotnet", StringComparison.OrdinalIgnoreCase) &&
                File.Exists(processPath))
            {
                return processPath;
            }

            string? entryLoc = Assembly.GetEntryAssembly()?.Location;
            if (!string.IsNullOrWhiteSpace(entryLoc))
            {
                string candidate = Path.ChangeExtension(entryLoc, ".exe");
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }

            string baseCandidate = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "AsbackDPI.Wpf.exe");
            if (File.Exists(baseCandidate))
            {
                return baseCandidate;
            }

            return null;
        }

        public static bool IsAutoStartEnabled()
        {
            return GetStatus().IsEnabled;
        }

        public static StartupStatusInfo GetStatus()
        {
            string? currentExe = ResolveExecutablePath();

            if (TryQueryScheduledTask(out string taskTarget))
            {
                bool pointsToDotnet = taskTarget.Contains("dotnet.exe", StringComparison.OrdinalIgnoreCase);
                bool matchesCurrent = string.IsNullOrEmpty(currentExe) ||
                    taskTarget.Equals(currentExe, StringComparison.OrdinalIgnoreCase);
                bool validExe = !string.IsNullOrEmpty(taskTarget) && !pointsToDotnet && matchesCurrent;
                return new StartupStatusInfo
                {
                    IsEnabled = true,
                    IsHealthy = validExe,
                    Method = "Görev Zamanlayıcı (Yönetici)",
                    TargetPath = taskTarget,
                    SummaryText = validExe
                        ? "Aktif • Windows açılışında UAC onayı beklemeden arka planda başlar"
                        : "Uyarı • Başlangıç görevi geçerli bir exe yoluna işaret etmiyor"
                };
            }

            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false);
                var val = key?.GetValue(AppName)?.ToString();
                if (!string.IsNullOrWhiteSpace(val))
                {
                    bool pointsToDotnet = val.Contains("dotnet.exe", StringComparison.OrdinalIgnoreCase);
                    return new StartupStatusInfo
                    {
                        IsEnabled = true,
                        IsHealthy = !pointsToDotnet && !string.IsNullOrEmpty(currentExe),
                        Method = "Kayıt Defteri (Run)",
                        TargetPath = val,
                        SummaryText = pointsToDotnet
                            ? "Hatalı Kayıt (dotnet.exe) • Yeniden kaydederek onarın"
                            : "Kayıt Defteri aktif • Yönetici görevi önerilir"
                    };
                }
            }
            catch { }

            return new StartupStatusInfo
            {
                IsEnabled = false,
                IsHealthy = true,
                Method = "Kapalı",
                TargetPath = currentExe ?? "",
                SummaryText = "Kapalı • Bilgisayar açıldığında otomatik başlamaz"
            };
        }

        public static StartupStatusInfo SetAutoStart(bool enable)
        {
            string? exePath = ResolveExecutablePath();

            if (!enable)
            {
                DeleteScheduledTask();
                DeleteRegistryRun();
                return GetStatus();
            }

            if (string.IsNullOrWhiteSpace(exePath))
            {
                return new StartupStatusInfo
                {
                    IsEnabled = false,
                    IsHealthy = false,
                    Method = "Hata",
                    SummaryText = "Uygulama exe yolu çözümlenemedi."
                };
            }

            // 1. Önce en güvenilir yöntem: Task Scheduler (HighestAvailable -> UAC bloklaması olmadan başlar)
            if (TryCreateElevatedScheduledTask(exePath))
            {
                // Eski veya bozuk HKCU\Run kaydını temizle (çift açılış olmasın)
                DeleteRegistryRun();
                return GetStatus();
            }

            // 2. Fallback: Standart kullanıcı için HKCU Run
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true);
                key?.SetValue(AppName, $"\"{exePath}\" /background");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"AutoStart ayarlanamadı: {ex.Message}");
            }

            return GetStatus();
        }

        private static bool TryCreateElevatedScheduledTask(string exePath)
        {
            string tempXml = Path.Combine(Path.GetTempPath(), $"asback_task_{Guid.NewGuid():N}.xml");
            try
            {
                string userId = WindowsIdentity.GetCurrent().Name;
                string workDir = Path.GetDirectoryName(exePath) ?? AppDomain.CurrentDomain.BaseDirectory;

                string escapedUser = SecurityElement.Escape(userId) ?? "";
                string escapedExe = SecurityElement.Escape(exePath) ?? "";
                string escapedWorkDir = SecurityElement.Escape(workDir) ?? "";

                string xml = $@"<?xml version=""1.0"" encoding=""UTF-16""?>
<Task version=""1.4"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
  <RegistrationInfo>
    <Author>AsbackDev</Author>
    <Description>AsbackDPI otomatik koruma ve arka plan başlatıcı</Description>
  </RegistrationInfo>
  <Triggers>
    <LogonTrigger>
      <Enabled>true</Enabled>
      <UserId>{escapedUser}</UserId>
      <Delay>PT3S</Delay>
    </LogonTrigger>
  </Triggers>
  <Principals>
    <Principal id=""Author"">
      <UserId>{escapedUser}</UserId>
      <LogonType>InteractiveToken</LogonType>
      <RunLevel>HighestAvailable</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <AllowHardTerminate>false</AllowHardTerminate>
    <StartWhenAvailable>true</StartWhenAvailable>
    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
    <IdleSettings>
      <StopOnIdleEnd>false</StopOnIdleEnd>
      <RestartOnIdle>false</RestartOnIdle>
    </IdleSettings>
    <AllowStartOnDemand>true</AllowStartOnDemand>
    <Enabled>true</Enabled>
    <Hidden>false</Hidden>
    <RunOnlyIfIdle>false</RunOnlyIfIdle>
    <DisallowStartOnRemoteAppSession>false</DisallowStartOnRemoteAppSession>
    <UseUnifiedSchedulingEngine>true</UseUnifiedSchedulingEngine>
    <WakeToRun>false</WakeToRun>
    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
    <Priority>7</Priority>
  </Settings>
  <Actions Context=""Author"">
    <Exec>
      <Command>{escapedExe}</Command>
      <Arguments>/background</Arguments>
      <WorkingDirectory>{escapedWorkDir}</WorkingDirectory>
    </Exec>
  </Actions>
</Task>";

                File.WriteAllText(tempXml, xml, System.Text.Encoding.Unicode);

                var psi = new ProcessStartInfo("schtasks.exe", $"/Create /TN \"{TaskName}\" /XML \"{tempXml}\" /F")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };

                using var proc = Process.Start(psi);
                if (proc == null) return false;
                proc.WaitForExit(5000);
                return proc.ExitCode == 0;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Task Scheduler oluşturulamadı: {ex.Message}");
                return false;
            }
            finally
            {
                try { if (File.Exists(tempXml)) File.Delete(tempXml); } catch { }
            }
        }

        private static bool TryQueryScheduledTask(out string targetPath)
        {
            targetPath = "";
            try
            {
                var psi = new ProcessStartInfo("schtasks.exe", $"/Query /TN \"{TaskName}\" /XML")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using var proc = Process.Start(psi);
                if (proc == null) return false;
                string xml = proc.StandardOutput.ReadToEnd();
                proc.WaitForExit(3000);
                if (proc.ExitCode != 0 || string.IsNullOrWhiteSpace(xml)) return false;

                int start = xml.IndexOf("<Command>", StringComparison.OrdinalIgnoreCase);
                int end = xml.IndexOf("</Command>", StringComparison.OrdinalIgnoreCase);
                if (start >= 0 && end > start)
                {
                    start += "<Command>".Length;
                    targetPath = xml.Substring(start, end - start).Trim();
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void DeleteScheduledTask()
        {
            try
            {
                var psi = new ProcessStartInfo("schtasks.exe", $"/Delete /TN \"{TaskName}\" /F")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                Process.Start(psi)?.WaitForExit(3000);
            }
            catch { }
        }

        private static void DeleteRegistryRun()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true);
                key?.DeleteValue(AppName, false);
            }
            catch { }
        }
    }
}
