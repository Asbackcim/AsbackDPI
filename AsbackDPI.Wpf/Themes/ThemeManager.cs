using System;
using System.Linq;
using System.Windows;

namespace AsbackDPI.Wpf.Themes
{
    public static class ThemeManager
    {
        public static readonly string[] AvailableThemes =
        {
            "TacticalHud",
            "CyberShield",
            "AuroraGlass",
            "ObsidianMinimal"
        };

        public static string GetThemeDisplayName(string key) => key switch
        {
            "CyberShield" => "Siber Kalkan",
            "AuroraGlass" => "Kuzey Işığı",
            "ObsidianMinimal" => "Obsidiyen",
            _ => "Asback Kırmızı"
        };

        public static string GetNextTheme(string current)
        {
            int idx = Array.FindIndex(AvailableThemes, t => string.Equals(t, current, StringComparison.OrdinalIgnoreCase));
            int next = (idx + 1) % AvailableThemes.Length;
            return AvailableThemes[next];
        }

        public static void ApplyTheme(string? themeKey)
        {
            var app = System.Windows.Application.Current;
            if (app == null) return;

            string normalized = AvailableThemes.FirstOrDefault(t => string.Equals(t, themeKey, StringComparison.OrdinalIgnoreCase))
                ?? "TacticalHud";

            string uriStr = $"Themes/Theme{normalized}.xaml";
            var newDict = new ResourceDictionary { Source = new Uri(uriStr, UriKind.Relative) };

            var merged = app.Resources.MergedDictionaries;
            var existingTheme = merged.FirstOrDefault(d =>
                d.Source != null && d.Source.OriginalString.Contains("Themes/Theme", StringComparison.OrdinalIgnoreCase));

            if (existingTheme != null)
            {
                int idx = merged.IndexOf(existingTheme);
                merged[idx] = newDict;
            }
            else
            {
                merged.Insert(0, newDict);
            }
        }
    }
}
