using System.Windows;
using BackgroundEraserPro.Core.Models;
using Microsoft.Win32;

namespace BackgroundEraserPro.Helpers;

public static class ThemeManager
{
    private const string DarkUri = "Themes/DarkTheme.xaml";
    private const string LightUri = "Themes/LightTheme.xaml";

    public static void ApplyTheme(AppThemeMode mode)
    {
        var effective = mode switch
        {
            AppThemeMode.Dark => AppThemeMode.Dark,
            AppThemeMode.Light => AppThemeMode.Light,
            _ => DetectWindowsSystemTheme()
        };

        var app = Application.Current;
        if (app is null) return;

        var dicts = app.Resources.MergedDictionaries;
        var existing = dicts.FirstOrDefault(d =>
            d.Source is not null &&
            (d.Source.OriginalString.Contains("DarkTheme.xaml", StringComparison.OrdinalIgnoreCase) ||
             d.Source.OriginalString.Contains("LightTheme.xaml", StringComparison.OrdinalIgnoreCase)));

        var targetUri = new Uri(effective == AppThemeMode.Light ? LightUri : DarkUri, UriKind.Relative);
        var nextDict = new ResourceDictionary { Source = targetUri };

        if (existing is not null)
        {
            int idx = dicts.IndexOf(existing);
            dicts[idx] = nextDict;
        }
        else
        {
            dicts.Insert(0, nextDict);
        }
    }

    private static AppThemeMode DetectWindowsSystemTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int value)
                return value == 1 ? AppThemeMode.Light : AppThemeMode.Dark;
        }
        catch
        {
            // Default cleanly to Dark on inaccessible registry
        }
        return AppThemeMode.Dark;
    }
}
