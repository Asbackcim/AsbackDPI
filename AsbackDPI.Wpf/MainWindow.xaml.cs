using System;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using AsbackDPI.Core.Proxy;
using AsbackDPI.Wpf.Themes;
using AsbackDPI.Wpf.ViewModels;

namespace AsbackDPI.Wpf
{
    public partial class MainWindow : Window
    {
        private const double ExpandedWidth = 1180;
        private const double ExpandedHeight = 800;
        private const double CompactWidth = 392;
        private const double CompactHeight = 348;

        private System.Windows.Forms.NotifyIcon? _notifyIcon;
        private bool _isExplicitExit;
        private readonly bool _startMinimized;
        private readonly bool _isSmokeTest;

        public MainWindow() : this(false, false) { }

        public MainWindow(bool startMinimized, bool isSmokeTest = false)
        {
            _startMinimized = startMinimized;
            _isSmokeTest = isSmokeTest;

            var vm = new MainViewModel();
            ThemeManager.ApplyTheme(vm.Config.ThemePreset);

            InitializeComponent();
            DataContext = vm;
            ApplyWindowSize(vm.IsExpanded, animate: false);

            vm.OnExpandedStateChanged += expanded => ApplyWindowSize(expanded, animate: vm.Config.EnableAnimations);
            vm.OnAnimationsRefreshRequested += RefreshCoreAnimations;
            vm.OnBalloonRequested += (title, msg) =>
            {
                Dispatcher.Invoke(() =>
                    _notifyIcon?.ShowBalloonTip(2500, title, msg, System.Windows.Forms.ToolTipIcon.Info));
            };

            if (!_isSmokeTest)
            {
                SetupSystemTray();
                if (_startMinimized || vm.Config.StartMinimizedToTray)
                {
                    ShowActivated = false;
                    ShowInTaskbar = false;
                    Opacity = 0;
                    WindowState = WindowState.Minimized;
                }
            }

            Loaded += async (s, e) =>
            {
                if (!_isSmokeTest && (_startMinimized || vm.Config.StartMinimizedToTray))
                {
                    SplashOverlay.Visibility = Visibility.Collapsed;
                    Hide();
                }
                else
                {
                    PlaySplashIntro(vm.Config.EnableAnimations);
                    RefreshCoreAnimations();
                }

                await vm.InitializeOnLaunchAsync(_isSmokeTest);
            };
        }

        private void PlaySplashIntro(bool animationsEnabled)
        {
            if (!animationsEnabled)
            {
                SplashOverlay.Visibility = Visibility.Collapsed;
                return;
            }

            var barAnim = new DoubleAnimation(0, 96, TimeSpan.FromMilliseconds(520))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
            };
            SplashBarSlide.BeginAnimation(TranslateTransform.XProperty, barAnim);

            var scaleAnim = new DoubleAnimation(0.92, 1.0, TimeSpan.FromMilliseconds(360))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            SplashScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
            SplashScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);

            var fadeOut = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(320))
            {
                BeginTime = TimeSpan.FromMilliseconds(480),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            fadeOut.Completed += (_, _) => SplashOverlay.Visibility = Visibility.Collapsed;
            SplashOverlay.BeginAnimation(OpacityProperty, fadeOut);
        }

        private void RefreshCoreAnimations()
        {
            // New layout uses live bindings; no radar canvas to refresh.
        }

        private void ApplyWindowSize(bool expanded, bool animate)
        {
            double targetWidth = expanded ? ExpandedWidth : CompactWidth;
            double targetHeight = expanded ? ExpandedHeight : CompactHeight;
            double targetLeft = Left + (Width - targetWidth) / 2.0;
            double targetTop = Top + (Height - targetHeight) / 2.0;

            if (!_isSmokeTest)
            {
                var workArea = SystemParameters.WorkArea;
                targetLeft = Math.Max(workArea.Left + 12, Math.Min(workArea.Right - targetWidth - 12, targetLeft));
                targetTop = Math.Max(workArea.Top + 12, Math.Min(workArea.Bottom - targetHeight - 12, targetTop));
            }

            void CommitSize()
            {
                BeginAnimation(LeftProperty, null);
                BeginAnimation(TopProperty, null);
                BeginAnimation(WidthProperty, null);
                BeginAnimation(HeightProperty, null);
                Width = targetWidth;
                Height = targetHeight;
                Left = targetLeft;
                Top = targetTop;
            }

            if (!animate || !IsLoaded)
            {
                CommitSize();
                return;
            }

            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var duration = TimeSpan.FromMilliseconds(240);
            var widthAnim = new DoubleAnimation(Width, targetWidth, duration) { EasingFunction = ease };
            widthAnim.Completed += (_, _) => CommitSize();
            BeginAnimation(WidthProperty, widthAnim);
            BeginAnimation(HeightProperty, new DoubleAnimation(Height, targetHeight, duration) { EasingFunction = ease });
            BeginAnimation(LeftProperty, new DoubleAnimation(Left, targetLeft, duration) { EasingFunction = ease });
            BeginAnimation(TopProperty, new DoubleAnimation(Top, targetTop, duration) { EasingFunction = ease });
        }

        private void SetupSystemTray()
        {
            try
            {
                System.Drawing.Icon? appIcon = null;
                string icoPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", "app.ico");
                string pngPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", "tactical_icon.png");

                if (File.Exists(icoPath))
                {
                    try { appIcon = new System.Drawing.Icon(icoPath); } catch { }
                }
                else if (File.Exists(pngPath))
                {
                    try
                    {
                        using var bmp = new System.Drawing.Bitmap(pngPath);
                        appIcon = System.Drawing.Icon.FromHandle(bmp.GetHicon());
                    }
                    catch { }
                }

                _notifyIcon = new System.Windows.Forms.NotifyIcon
                {
                    Text = "ASBACK DPI v3.1.1",
                    Icon = appIcon ?? System.Drawing.SystemIcons.Shield,
                    Visible = true
                };

                _notifyIcon.DoubleClick += (s, e) => RestoreWindow();

                var contextMenu = new System.Windows.Forms.ContextMenuStrip();
                contextMenu.Items.Add("ASBACK DPI — Pencereyi Aç", null, (s, e) => RestoreWindow());
                contextMenu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
                contextMenu.Items.Add("Korumayı Başlat / Durdur", null, (s, e) =>
                {
                    if (DataContext is MainViewModel vm)
                    {
                        _ = vm.ToggleEngineAsync();
                    }
                });
                contextMenu.Items.Add("Ağ Ayarlarını Sıfırla (Acil)", null, (s, e) =>
                {
                    if (DataContext is MainViewModel vm)
                    {
                        vm.EmergencyReset();
                    }
                });
                contextMenu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
                contextMenu.Items.Add("Tamamen Kapat ve Çık", null, (s, e) =>
                {
                    _isExplicitExit = true;
                    FailSafeWatchdog.CleanUp();
                    if (_notifyIcon != null)
                    {
                        _notifyIcon.Visible = false;
                        _notifyIcon.Dispose();
                    }
                    System.Windows.Application.Current.Shutdown();
                });

                _notifyIcon.ContextMenuStrip = contextMenu;
            }
            catch { }
        }

        public void RestoreWindow()
        {
            ShowInTaskbar = true;
            Opacity = 1;
            Show();
            WindowState = WindowState.Normal;
            Activate();
            Topmost = true;
            Topmost = false;
            Focus();
            RefreshCoreAnimations();
        }

        public async System.Threading.Tasks.Task RenderThemePreviewsAsync(string outputDir)
        {
            Directory.CreateDirectory(outputDir);
            if (DataContext is not MainViewModel vm) return;

            SplashOverlay.Visibility = Visibility.Collapsed;
            string originalTheme = vm.Config.ThemePreset;

            vm.PreviewThemeWithoutSave("TacticalHud");
            vm.IsRunning = true;
            vm.StatusText = "Koruma açık";
            vm.StatusSubtext = vm.Config.EngineType == AsbackDPI.Core.Models.DpiEngineType.UserSpaceProxy
                ? "Portatif proxy çalışıyor. Banka ve e-Devlet trafiği doğrudan kalıyor."
                : "WinDivert motoru çalışıyor. Banka ve e-Devlet trafiği doğrudan kalıyor.";
            vm.PowerButtonText = "Durdur";
            vm.SessionUptime = "00:14:28";
            vm.LivePing = "18 ms";
            vm.DownloadSpeedText = "4.8 MB/s";
            vm.UploadSpeedText = "330 KB/s";
            vm.IsDiscordDetected = true;
            vm.IsRobloxDetected = true;
            vm.QuickTrafficFeed.Clear();
            vm.QuickTrafficFeed.Add(new QuickFeedRow { Service = "discord.com", Latency = "18 ms", Status = "Korumalı", BadgeBg = "#173328", BadgeFg = "#B7F0D6" });
            vm.QuickTrafficFeed.Add(new QuickFeedRow { Service = "roblox.com", Latency = "24 ms", Status = "Korumalı", BadgeBg = "#173328", BadgeFg = "#B7F0D6" });
            vm.QuickTrafficFeed.Add(new QuickFeedRow { Service = "vakifbank.com.tr", Latency = "14 ms", Status = "Doğrudan", BadgeBg = "#222933", BadgeFg = "#C5CCD6" });
            vm.QuickTrafficFeed.Add(new QuickFeedRow { Service = "steampowered.com", Latency = "31 ms", Status = "Doğrudan", BadgeBg = "#222933", BadgeFg = "#C5CCD6" });

            vm.IsExpanded = true;
            vm.CurrentTab = "Dashboard";
            vm.IsToastVisible = false;
            ApplyWindowSize(true, animate: false);
            await System.Threading.Tasks.Task.Delay(350);
            UpdateLayout();
            CaptureBorderPng(System.IO.Path.Combine(outputDir, "v311_dashboard.png"));

            vm.CurrentTab = "Rules";
            await System.Threading.Tasks.Task.Delay(150);
            UpdateLayout();
            CaptureBorderPng(System.IO.Path.Combine(outputDir, "v311_rules.png"));

            vm.CurrentTab = "Analytics";
            await System.Threading.Tasks.Task.Delay(150);
            UpdateLayout();
            CaptureBorderPng(System.IO.Path.Combine(outputDir, "v311_flow.png"));

            vm.CurrentTab = "Diagnostics";
            await System.Threading.Tasks.Task.Delay(150);
            UpdateLayout();
            CaptureBorderPng(System.IO.Path.Combine(outputDir, "v311_diag.png"));

            vm.CurrentTab = "Settings";
            await System.Threading.Tasks.Task.Delay(150);
            UpdateLayout();
            CaptureBorderPng(System.IO.Path.Combine(outputDir, "v311_settings.png"));

            vm.IsExpanded = false;
            ApplyWindowSize(false, animate: false);
            await System.Threading.Tasks.Task.Delay(250);
            UpdateLayout();
            CaptureBorderPng(System.IO.Path.Combine(outputDir, "v311_compact.png"));

            vm.IsExpanded = true;
            vm.CurrentTab = "Dashboard";
            vm.PreviewThemeWithoutSave(originalTheme);
        }

        private void CaptureBorderPng(string filePath)
        {
            int w = Math.Max(1, (int)Math.Ceiling(MainShellBorder.ActualWidth));
            int h = Math.Max(1, (int)Math.Ceiling(MainShellBorder.ActualHeight));
            var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(MainShellBorder);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
            using var fs = File.Create(filePath);
            encoder.Save(fs);
        }

        private void TitleBar_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left && e.LeftButton == MouseButtonState.Pressed)
            {
                DragMove();
            }
        }

        private void BtnMinimize_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is MainViewModel vm && vm.Config.MinimizeToTray)
            {
                Hide();
                _notifyIcon?.ShowBalloonTip(1500, "ASBACK DPI v3.1.1", "Uygulama arka planda simge durumuna küçültüldü.", System.Windows.Forms.ToolTipIcon.Info);
            }
            else
            {
                WindowState = WindowState.Minimized;
            }
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is MainViewModel vm && vm.Config.CloseToTray)
            {
                Hide();
                _notifyIcon?.ShowBalloonTip(2000, "ASBACK DPI", "AsbackDPI arka planda kesintisiz çalışmaya devam ediyor.\nPencereyi açmak için tepsi simgesine çift tıklayın.", System.Windows.Forms.ToolTipIcon.Info);
            }
            else
            {
                _isExplicitExit = true;
                FailSafeWatchdog.CleanUp();
                _notifyIcon?.Dispose();
                System.Windows.Application.Current.Shutdown();
            }
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (_isSmokeTest)
            {
                base.OnClosing(e);
                return;
            }

            if (!_isExplicitExit && DataContext is MainViewModel vm && vm.Config.CloseToTray)
            {
                e.Cancel = true;
                Hide();
                _notifyIcon?.ShowBalloonTip(2000, "ASBACK DPI", "AsbackDPI arka planda kesintisiz çalışmaya devam ediyor.", System.Windows.Forms.ToolTipIcon.Info);
                return;
            }

            FailSafeWatchdog.CleanUp();
            _notifyIcon?.Dispose();
            base.OnClosing(e);
        }
    }
}
