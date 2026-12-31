using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AsbackDPI.Wpf.ViewModels
{
    public class TabVisibilityConverter : IValueConverter
    {
        public static readonly TabVisibilityConverter Instance = new();

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is string currentTab && parameter is string targetTab)
            {
                return string.Equals(currentTab, targetTab, StringComparison.OrdinalIgnoreCase)
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            }
            return Visibility.Collapsed;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotImplementedException();
    }

    public class StringMatchVisibilityConverter : IValueConverter
    {
        public static readonly StringMatchVisibilityConverter Instance = new();

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is string s1 && parameter is string s2)
            {
                return string.Equals(s1, s2, StringComparison.OrdinalIgnoreCase)
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            }
            return Visibility.Collapsed;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotImplementedException();
    }

    public class InverseBoolToVisibilityConverter : IValueConverter
    {
        public static readonly InverseBoolToVisibilityConverter Instance = new();

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            bool b = value is bool val && val;
            return b ? Visibility.Collapsed : Visibility.Visible;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotImplementedException();
    }

    public class StatusDotBrushConverter : IValueConverter
    {
        public static readonly StatusDotBrushConverter Instance = new();
        private static readonly SolidColorBrush ActiveBrush = CreateFrozen("#3DBA8A");
        private static readonly SolidColorBrush IdleBrush = CreateFrozen("#E23B45");

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            bool active = value is bool b && b;
            return active ? ActiveBrush : IdleBrush;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotImplementedException();

        private static SolidColorBrush CreateFrozen(string hex)
        {
            var brush = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }
    }

    public class RunningColorConverter : IValueConverter
    {
        public static readonly RunningColorConverter Instance = new();
        private static readonly SolidColorBrush ActiveBrush = CreateFrozen("#3DBA8A");
        private static readonly SolidColorBrush IdleBrush = CreateFrozen("#E23B45");

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            bool isRunning = value is bool b && b;
            return isRunning ? ActiveBrush : IdleBrush;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotImplementedException();

        private static SolidColorBrush CreateFrozen(string hex)
        {
            var brush = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }
    }

    public class DiagnosticBadgeBgConverter : IValueConverter
    {
        public static readonly DiagnosticBadgeBgConverter Instance = new();
        private static readonly SolidColorBrush OkBg = CreateFrozen("#082E1E");
        private static readonly SolidColorBrush FailBg = CreateFrozen("#35111E");

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return value is bool b && b ? OkBg : FailBg;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotImplementedException();

        private static SolidColorBrush CreateFrozen(string hex)
        {
            var brush = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }
    }

    public class TabButtonBgConverter : IValueConverter
    {
        public static readonly TabButtonBgConverter Instance = new();
        private static readonly SolidColorBrush SelectedBg = CreateFrozen("#1A1416");
        private static readonly SolidColorBrush IdleBg = System.Windows.Media.Brushes.Transparent;

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is string current && parameter is string target &&
                string.Equals(current, target, StringComparison.OrdinalIgnoreCase))
            {
                return SelectedBg;
            }
            return IdleBg;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotImplementedException();

        private static SolidColorBrush CreateFrozen(string hex)
        {
            var brush = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }
    }

    public class ByteArrayToBitmapConverter : IValueConverter
    {
        public static readonly ByteArrayToBitmapConverter Instance = new();

        public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is byte[] bytes && bytes.Length > 0)
            {
                try
                {
                    var image = new BitmapImage();
                    using (var mem = new MemoryStream(bytes))
                    {
                        mem.Position = 0;
                        image.BeginInit();
                        image.CreateOptions = BitmapCreateOptions.PreservePixelFormat;
                        image.CacheOption = BitmapCacheOption.OnLoad;
                        image.UriSource = null;
                        image.StreamSource = mem;
                        image.EndInit();
                    }
                    image.Freeze();
                    return image;
                }
                catch { }
            }
            return null;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotImplementedException();
    }

    public class BooleanToBrushConverter : IValueConverter
    {
        public static readonly BooleanToBrushConverter Instance = new();
        private static readonly SolidColorBrush ActiveBg = CreateFrozen("#E23B45");
        private static readonly SolidColorBrush InactiveBg = CreateFrozen("#18FFFFFF");

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            bool b = value is bool val && val;
            return b ? ActiveBg : InactiveBg;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotImplementedException();

        private static SolidColorBrush CreateFrozen(string hex)
        {
            var brush = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }
    }

    public class GaugeArcGeometryConverter : IValueConverter
    {
        public static readonly GaugeArcGeometryConverter Instance = new();

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            double norm = 0.0;
            if (value is double d && !double.IsNaN(d) && !double.IsInfinity(d))
            {
                norm = Math.Max(0.02, Math.Min(1.0, d));
            }
            else if (parameter is string p && double.TryParse(p, NumberStyles.Any, CultureInfo.InvariantCulture, out double fixedVal))
            {
                norm = Math.Max(0.02, Math.Min(1.0, fixedVal));
            }

            const double cx = 50.0;
            const double cy = 50.0;
            const double r = 40.0;
            const double startDeg = -210.0;
            double sweepDeg = 240.0 * norm;
            double endDeg = startDeg + sweepDeg;

            double startRad = startDeg * Math.PI / 180.0;
            double endRad = endDeg * Math.PI / 180.0;

            var startPt = new System.Windows.Point(cx + r * Math.Cos(startRad), cy + r * Math.Sin(startRad));
            var endPt = new System.Windows.Point(cx + r * Math.Cos(endRad), cy + r * Math.Sin(endRad));

            var fig = new PathFigure { StartPoint = startPt, IsClosed = false };
            fig.Segments.Add(new ArcSegment
            {
                Point = endPt,
                Size = new System.Windows.Size(r, r),
                IsLargeArc = sweepDeg > 180.0,
                SweepDirection = SweepDirection.Clockwise,
                IsStroked = true
            });

            var geom = new PathGeometry();
            geom.Figures.Add(fig);
            geom.Freeze();
            return geom;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotImplementedException();
    }

    public class PackageIconConverter : IValueConverter
    {
        public static readonly PackageIconConverter Instance = new();
        private static readonly Dictionary<string, BitmapImage> Cache = new(StringComparer.OrdinalIgnoreCase);

        public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string id = value?.ToString() ?? "";
            string file = id.ToLowerInvariant() switch
            {
                "discord" => "discord.png",
                "roblox" => "roblox.png",
                "games_cdn" => "icon-games.png",
                "banks" => "bank.png",
                "gov" => "icon-gov.png",
                "xbox" => "icon-games.png",
                "media" => "icon-media.png",
                "ai" => "icon-ai.png",
                _ => "power.png"
            };

            if (Cache.TryGetValue(file, out var cached)) return cached;

            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri($"pack://application:,,,/assets/icons/{file}", UriKind.Absolute);
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                bmp.Freeze();
                Cache[file] = bmp;
                return bmp;
            }
            catch
            {
                return null;
            }
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotImplementedException();
    }
}
