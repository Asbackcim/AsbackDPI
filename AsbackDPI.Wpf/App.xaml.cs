using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace AsbackDPI.Wpf
{
    public partial class App : System.Windows.Application
    {
        private const string MutexName = "Local\\AsbackDPI_Wpf_SingleInstance";
        private const string ShowEventName = "Local\\AsbackDPI_Wpf_ShowWindowEvent";

        private Mutex? _instanceMutex;
        private EventWaitHandle? _showWindowEvent;
        private CancellationTokenSource? _ipcCts;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            bool isSmokeTest = e.Args.Any(a => a.Equals("--smoke-test", StringComparison.OrdinalIgnoreCase));
            string? previewDir = null;
            for (int i = 0; i < e.Args.Length - 1; i++)
            {
                if (e.Args[i].Equals("--render-previews", StringComparison.OrdinalIgnoreCase))
                {
                    previewDir = e.Args[i + 1];
                    isSmokeTest = true;
                    break;
                }
            }

            bool startMinimized = e.Args.Any(a =>
                a.Equals("/background", StringComparison.OrdinalIgnoreCase) ||
                a.Equals("/minimized", StringComparison.OrdinalIgnoreCase));

            if (isSmokeTest)
            {
                var testWindow = new MainWindow(startMinimized: false, isSmokeTest: true);
                testWindow.ShowActivated = false;
                testWindow.WindowStartupLocation = WindowStartupLocation.Manual;
                testWindow.Left = -3200;
                testWindow.Top = 100;
                testWindow.Show();
                Dispatcher.BeginInvoke(new Action(async () =>
                {
                    await Task.Delay(700);
                    if (!string.IsNullOrEmpty(previewDir))
                    {
                        await testWindow.RenderThemePreviewsAsync(previewDir);
                    }
                    testWindow.Close();
                    Shutdown(0);
                }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                return;
            }

            _instanceMutex = new Mutex(true, MutexName, out bool isNewInstance);
            _showWindowEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);

            if (!isNewInstance)
            {
                if (!startMinimized)
                {
                    try { _showWindowEvent.Set(); } catch { }
                }
                Shutdown(0);
                return;
            }

            var mainWindow = new MainWindow(startMinimized: startMinimized, isSmokeTest: false);
            MainWindow = mainWindow;
            mainWindow.Show();

            _ipcCts = new CancellationTokenSource();
            var token = _ipcCts.Token;
            Task.Run(() =>
            {
                while (!token.IsCancellationRequested)
                {
                    try
                    {
                        if (_showWindowEvent.WaitOne(500))
                        {
                            Dispatcher.Invoke(() =>
                            {
                                if (MainWindow is MainWindow mw)
                                {
                                    mw.RestoreWindow();
                                }
                            });
                        }
                    }
                    catch
                    {
                        if (token.IsCancellationRequested) break;
                    }
                }
            }, token);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            try { _ipcCts?.Cancel(); } catch { }
            try { _showWindowEvent?.Dispose(); } catch { }
            try { _instanceMutex?.ReleaseMutex(); } catch { }
            try { _instanceMutex?.Dispose(); } catch { }
            base.OnExit(e);
        }
    }
}
