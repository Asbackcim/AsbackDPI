using System;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using AsbackDPI.Core.Proxy;
using AsbackDPI.Wpf.Themes;
using AsbackDPI.Wpf.ViewModels;

namespace AsbackDPI.Wpf
{
    public partial class MainWindow : Window
    {
        private System.Windows.Forms.NotifyIcon? _notifyIcon;
        private bool _isExplicitExit;
        private readonly bool _startMinimized;
        private readonly bool _isSmokeTest;

        private Storyboard? _haloStoryboard;
        private Storyboard? _orbitStoryboard;
        private Storyboard? _sonarStoryboard;
        private Storyboard? _radarSweepStoryboard;

        public MainWindow() : this(false, false) { }

        public MainWindow(bool startMinimized, bool isSmokeTest = false)
        {
            _startMinimized = startMinimized;
            _isSmokeTest = isSmokeTest;

            var vm = new MainViewModel();
            ThemeManager.ApplyTheme(vm.Config.ThemePreset);

            InitializeComponent();
            DataContext = vm;
            BuildHudTicks();

            vm.OnExpandedStateChanged += AnimateExpandedState;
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

        private void BuildHudTicks()
        {
            HudTicksCanvas.Children.Clear();
            const double cx = 118.0;
            const double cy = 118.0;
            const double outerR = 114.0;

            var majorBrush = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#8B9BB0"));
            var minorBrush = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#384454"));
            majorBrush.Freeze();
            minorBrush.Freeze();

            for (int i = 0; i < 60; i++)
            {
                bool isMajor = i % 5 == 0;
                double innerR = isMajor ? 104.0 : 108.5;
                double rad = (i * 6.0 - 90.0) * Math.PI / 180.0;

                var line = new Line
                {
                    X1 = cx + innerR * Math.Cos(rad),
                    Y1 = cy + innerR * Math.Sin(rad),
                    X2 = cx + outerR * Math.Cos(rad),
                    Y2 = cy + outerR * Math.Sin(rad),
                    Stroke = isMajor ? majorBrush : minorBrush,
                    StrokeThickness = isMajor ? 1.5 : 1.0
                };
                HudTicksCanvas.Children.Add(line);
            }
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
            if (DataContext is not MainViewModel vm) return;

            StopCoreAnimations();

            if (!vm.Config.EnableAnimations || Visibility != Visibility.Visible)
            {
                CoreSonarRing.Opacity = 0;
                return;
            }

            // 1. Halo nefes alma
            double haloDurationSec = vm.IsRunning ? 1.9 : 3.0;
            double haloScaleTo = vm.IsRunning ? 1.08 : 1.04;
            _haloStoryboard = new Storyboard { RepeatBehavior = RepeatBehavior.Forever, AutoReverse = true };

            var hx = new DoubleAnimation(0.96, haloScaleTo, TimeSpan.FromSeconds(haloDurationSec))
            {
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            var hy = new DoubleAnimation(0.96, haloScaleTo, TimeSpan.FromSeconds(haloDurationSec))
            {
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            Storyboard.SetTarget(hx, CoreHaloRing);
            Storyboard.SetTargetProperty(hx, new PropertyPath("(UIElement.RenderTransform).(ScaleTransform.ScaleX)"));
            Storyboard.SetTarget(hy, CoreHaloRing);
            Storyboard.SetTargetProperty(hy, new PropertyPath("(UIElement.RenderTransform).(ScaleTransform.ScaleY)"));
            _haloStoryboard.Children.Add(hx);
            _haloStoryboard.Children.Add(hy);
            _haloStoryboard.Begin();

            // 2. Titanyum Segment Halkaları
            double outerSec = vm.IsConnecting ? 1.5 : (vm.IsRunning ? 9.0 : 24.0);
            double innerSec = vm.IsConnecting ? 2.1 : (vm.IsRunning ? 13.0 : 32.0);

            _orbitStoryboard = new Storyboard { RepeatBehavior = RepeatBehavior.Forever };
            var outerAnim = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(outerSec));
            var innerAnim = new DoubleAnimation(360, 0, TimeSpan.FromSeconds(innerSec));

            Storyboard.SetTarget(outerAnim, CoreOuterOrbit);
            Storyboard.SetTargetProperty(outerAnim, new PropertyPath("(UIElement.RenderTransform).(RotateTransform.Angle)"));
            Storyboard.SetTarget(innerAnim, CoreInnerOrbit);
            Storyboard.SetTargetProperty(innerAnim, new PropertyPath("(UIElement.RenderTransform).(RotateTransform.Angle)"));

            _orbitStoryboard.Children.Add(outerAnim);
            _orbitStoryboard.Children.Add(innerAnim);
            _orbitStoryboard.Begin();

            // 3. Aktifken Radar Tarama Konisi + Sonar Dalgası
            if (vm.IsRunning)
            {
                _radarSweepStoryboard = new Storyboard { RepeatBehavior = RepeatBehavior.Forever };
                var sweepAnim = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(3.4));
                Storyboard.SetTarget(sweepAnim, CoreRadarSweep);
                Storyboard.SetTargetProperty(sweepAnim, new PropertyPath("(UIElement.RenderTransform).(RotateTransform.Angle)"));
                _radarSweepStoryboard.Children.Add(sweepAnim);
                _radarSweepStoryboard.Begin();

                _sonarStoryboard = new Storyboard { RepeatBehavior = RepeatBehavior.Forever };
                var sx = new DoubleAnimation(0.76, 1.32, TimeSpan.FromSeconds(2.2))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                var sy = new DoubleAnimation(0.76, 1.32, TimeSpan.FromSeconds(2.2))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                var sop = new DoubleAnimation(0.55, 0.0, TimeSpan.FromSeconds(2.2))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };

                Storyboard.SetTarget(sx, CoreSonarRing);
                Storyboard.SetTargetProperty(sx, new PropertyPath("(UIElement.RenderTransform).(ScaleTransform.ScaleX)"));
                Storyboard.SetTarget(sy, CoreSonarRing);
                Storyboard.SetTargetProperty(sy, new PropertyPath("(UIElement.RenderTransform).(ScaleTransform.ScaleY)"));
                Storyboard.SetTarget(sop, CoreSonarRing);
                Storyboard.SetTargetProperty(sop, new PropertyPath(OpacityProperty));

                _sonarStoryboard.Children.Add(sx);
                _sonarStoryboard.Children.Add(sy);
                _sonarStoryboard.Children.Add(sop);
                _sonarStoryboard.Begin();
            }
            else
            {
                CoreSonarRing.Opacity = 0;
            }
        }

        private void StopCoreAnimations()
        {
            _haloStoryboard?.Stop();
            _orbitStoryboard?.Stop();
            _sonarStoryboard?.Stop();
            _radarSweepStoryboard?.Stop();
            _haloStoryboard = null;
            _orbitStoryboard = null;
            _sonarStoryboard = null;
            _radarSweepStoryboard = null;
        }

        private void AnimateExpandedState(bool expanded)
        {
            const double compactWidth = 458;
            const double expandedWidth = 980;
            double delta = expandedWidth - compactWidth;
            var workArea = SystemParameters.WorkArea;

            if (expanded)
            {
                HeroColumnDef.Width = new GridLength(430);
                WorkspaceColumnDef.Width = new GridLength(1, GridUnitType.Star);
                WorkspaceSlidePanel.Visibility = Visibility.Visible;

                double targetLeft = Math.Max(workArea.Left + 12, Math.Min(workArea.Right - expandedWidth - 12, Left - delta / 2.0));
                var leftAnim = new DoubleAnimation(Left, targetLeft, TimeSpan.FromMilliseconds(300))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                var widthAnim = new DoubleAnimation(Width, expandedWidth, TimeSpan.FromMilliseconds(300))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260))
                {
                    BeginTime = TimeSpan.FromMilliseconds(70),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                var slideIn = new DoubleAnimation(22, 0, TimeSpan.FromMilliseconds(280))
                {
                    BeginTime = TimeSpan.FromMilliseconds(60),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };

                BeginAnimation(LeftProperty, leftAnim);
                BeginAnimation(WidthProperty, widthAnim);
                WorkspaceSlidePanel.BeginAnimation(OpacityProperty, fadeIn);
                WorkspaceTranslate.BeginAnimation(TranslateTransform.XProperty, slideIn);
            }
            else
            {
                var fadeOut = new DoubleAnimation(WorkspaceSlidePanel.Opacity, 0, TimeSpan.FromMilliseconds(150))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
                };
                WorkspaceSlidePanel.BeginAnimation(OpacityProperty, fadeOut);

                double targetLeft = Math.Max(workArea.Left + 12, Math.Min(workArea.Right - compactWidth - 12, Left + delta / 2.0));
                var leftAnim = new DoubleAnimation(Left, targetLeft, TimeSpan.FromMilliseconds(260))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
                };
                var widthAnim = new DoubleAnimation(Width, compactWidth, TimeSpan.FromMilliseconds(260))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
                };
                widthAnim.Completed += (_, _) =>
                {
                    if (DataContext is MainViewModel vm && !vm.IsExpanded)
                    {
                        WorkspaceSlidePanel.Visibility = Visibility.Collapsed;
                        WorkspaceColumnDef.Width = new GridLength(0);
                        HeroColumnDef.Width = new GridLength(1, GridUnitType.Star);
                    }
                };

                BeginAnimation(LeftProperty, leftAnim);
                BeginAnimation(WidthProperty, widthAnim);
            }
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
                    Text = "ASBACK DPI v3.1 // TAKTİKSEL AĞ KALKANI",
                    Icon = appIcon ?? System.Drawing.SystemIcons.Shield,
                    Visible = true
                };

                _notifyIcon.DoubleClick += (s, e) => RestoreWindow();

                var contextMenu = new System.Windows.Forms.ContextMenuStrip();
                contextMenu.Items.Add("ASBACK DPI — Pencereyi Aç", null, (s, e) => RestoreWindow());
                contextMenu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
                contextMenu.Items.Add("Kalkanı Başlat / Durdur", null, (s, e) =>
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
                    StopCoreAnimations();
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
            vm.StatusText = "Koruma Aktif • Taktiksel Kalkan";
            vm.StatusSubtext = "Bankalar ve Xbox doğrudan, Discord/Roblox DPI bypass ile akıyor";
            vm.PowerButtonText = "AKTİF";
            vm.SessionUptime = "00:14:28";
            vm.LivePing = "18 ms";
            vm.DownloadSpeedText = "4.8 MB/s";
            vm.UploadSpeedText = "330 KB/s";
            vm.DownloadMbpsValue = "38.32";
            vm.UploadMbpsValue = "02.63";
            vm.DownloadGaugeNorm = 0.72;
            vm.UploadGaugeNorm = 0.28;
            vm.DownloadNeedleAngle = -120.0 + 0.72 * 240.0;
            vm.UploadNeedleAngle = -120.0 + 0.28 * 240.0;
            vm.IsDiscordDetected = true;
            vm.IsRobloxDetected = true;
            vm.QuickTrafficFeed.Clear();
            vm.QuickTrafficFeed.Add(new QuickFeedRow { Service = "discord.com", Latency = "18 ms", Status = "DPI BYPASS", BadgeBg = "#082E1E", BadgeFg = "#00E676" });
            vm.QuickTrafficFeed.Add(new QuickFeedRow { Service = "roblox.com", Latency = "24 ms", Status = "DPI BYPASS", BadgeBg = "#082E1E", BadgeFg = "#00E676" });
            vm.QuickTrafficFeed.Add(new QuickFeedRow { Service = "vakifbank.com.tr", Latency = "14 ms", Status = "DOĞRUDAN", BadgeBg = "#14243A", BadgeFg = "#7DD3FC" });
            vm.QuickTrafficFeed.Add(new QuickFeedRow { Service = "steampowered.com", Latency = "31 ms", Status = "DOĞRUDAN", BadgeBg = "#14243A", BadgeFg = "#7DD3FC" });

            vm.CurrentTab = "Dashboard";
            vm.IsToastVisible = false;
            RefreshCoreAnimations();
            await System.Threading.Tasks.Task.Delay(350);
            UpdateLayout();
            CaptureBorderPng(System.IO.Path.Combine(outputDir, "v31_tactical_dashboard.png"));

            vm.CurrentTab = "Rules";
            await System.Threading.Tasks.Task.Delay(150);
            UpdateLayout();
            CaptureBorderPng(System.IO.Path.Combine(outputDir, "v31_tactical_rules.png"));

            vm.CurrentTab = "Settings";
            await System.Threading.Tasks.Task.Delay(150);
            UpdateLayout();
            CaptureBorderPng(System.IO.Path.Combine(outputDir, "v31_tactical_settings.png"));

            vm.IsExpanded = false;
            await System.Threading.Tasks.Task.Delay(350);
            UpdateLayout();
            CaptureBorderPng(System.IO.Path.Combine(outputDir, "v31_tactical_compact.png"));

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
                StopCoreAnimations();
                Hide();
                _notifyIcon?.ShowBalloonTip(1500, "ASBACK DPI v3.1", "Uygulama arka planda simge durumuna küçültüldü.", System.Windows.Forms.ToolTipIcon.Info);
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
                StopCoreAnimations();
                Hide();
                _notifyIcon?.ShowBalloonTip(2000, "ASBACK DPI // KORUMA AKTİF", "AsbackDPI arka planda kesintisiz çalışmaya devam ediyor.\nPencereyi açmak için tepsi simgesine çift tıklayın.", System.Windows.Forms.ToolTipIcon.Info);
            }
            else
            {
                _isExplicitExit = true;
                StopCoreAnimations();
                FailSafeWatchdog.CleanUp();
                _notifyIcon?.Dispose();
                System.Windows.Application.Current.Shutdown();
            }
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (_isSmokeTest)
            {
                StopCoreAnimations();
                base.OnClosing(e);
                return;
            }

            if (!_isExplicitExit && DataContext is MainViewModel vm && vm.Config.CloseToTray)
            {
                e.Cancel = true;
                StopCoreAnimations();
                Hide();
                _notifyIcon?.ShowBalloonTip(2000, "ASBACK DPI // KORUMA AKTİF", "AsbackDPI arka planda kesintisiz çalışmaya devam ediyor.", System.Windows.Forms.ToolTipIcon.Info);
                return;
            }

            StopCoreAnimations();
            FailSafeWatchdog.CleanUp();
            _notifyIcon?.Dispose();
            base.OnClosing(e);
        }
    }
}
