using System.Drawing;
using Microsoft.Win32;

namespace GraphicsDriverAssistant;

public enum AppTheme
{
    System,
    Light,
    Dark,
}

public static class Theme
{
    public static bool IsDark { get; private set; }

    public static event EventHandler? Changed;

    // VS Code light palette
    public static Color LightWindow => Rgb(0xFF, 0xFF, 0xFF);
    public static Color LightSurface => Rgb(0xF1, 0xF1, 0xF1);
    public static Color LightCard => Rgb(0xF6, 0xF6, 0xF6);
    public static Color LightBorder => Rgb(0xDE, 0xDE, 0xDE);
    public static Color LightText => Rgb(0x21, 0x21, 0x21);
    public static Color LightMuted => Rgb(0x78, 0x78, 0x78);
    public static Color LightAccent => Rgb(0x00, 0x7A, 0xCC);
    public static Color LightAccentHover => Rgb(0x1A, 0x8A, 0xD9);
    public static Color LightAccentDown => Rgb(0x00, 0x66, 0xAA);
    public static Color LightLink => Rgb(0x0D, 0x6E, 0xD2);

    // VS Code dark palette
    public static Color DarkWindow => Rgb(0x1E, 0x1E, 0x1E);
    public static Color DarkTitleBar => Rgb(0x32, 0x32, 0x33);
    public static Color DarkSurface => Rgb(0x25, 0x25, 0x26);
    public static Color DarkCard => Rgb(0x2D, 0x2D, 0x30);
    public static Color DarkBorder => Rgb(0x3C, 0x3C, 0x3C);
    public static Color DarkText => Rgb(0xCC, 0xCC, 0xCC);
    public static Color DarkMuted => Rgb(0x9D, 0x9D, 0x9D);
    public static Color DarkAccent => Rgb(0x0E, 0x63, 0x9C);
    public static Color DarkAccentHover => Rgb(0x11, 0x77, 0xBB);
    public static Color DarkAccentDown => Rgb(0x0B, 0x54, 0x85);
    public static Color DarkLink => Rgb(0x37, 0x94, 0xFF);

    public static Color Window => IsDark ? DarkWindow : LightWindow;
    public static Color Surface => IsDark ? DarkSurface : LightSurface;
    public static Color Card => IsDark ? DarkCard : LightCard;
    public static Color Border => IsDark ? DarkBorder : LightBorder;
    public static Color Ink => IsDark ? DarkText : LightText;
    public static Color Muted => IsDark ? DarkMuted : LightMuted;
    public static Color Accent => IsDark ? DarkAccent : LightAccent;
    public static Color AccentHover => IsDark ? DarkAccentHover : LightAccentHover;
    public static Color AccentDown => IsDark ? DarkAccentDown : LightAccentDown;
    public static Color LinkColor => IsDark ? DarkLink : LightLink;
    public static Color TitleBar => IsDark ? DarkTitleBar : LightSurface;
    public static Color SelectionBack => IsDark ? Rgb(0x2A, 0x3D, 0x4E) : Rgb(0xE9, 0xF2, 0xFC);
    public static Color GridLine => IsDark ? Rgb(0x3A, 0x3A, 0x3A) : Rgb(0xE9, 0xE9, 0xE9);
    public static Color HoverBack => IsDark ? Rgb(0x3F, 0x3F, 0x40) : Rgb(0xE8, 0xE8, 0xE8);
    public static Color DownBack => IsDark ? Rgb(0x45, 0x45, 0x45) : Rgb(0xE0, 0xE0, 0xE0);
    public static Color InputBack => IsDark ? Rgb(0x3C, 0x3C, 0x3C) : Rgb(0xFF, 0xFF, 0xFF);
    public static Color InputBorder => IsDark ? Rgb(0x45, 0x45, 0x45) : Rgb(0xD4, 0xD4, 0xD4);
    public static Color QueueTrack => IsDark ? Rgb(0x3C, 0x3C, 0x3C) : Rgb(0xE8, 0xE8, 0xE8);
    public static Color Warn => IsDark ? Rgb(0xE2, 0xB3, 0x6A) : Rgb(0xB0, 0x7A, 0x14);
    public static Color Error => IsDark ? Rgb(0xF1, 0x70, 0x70) : Rgb(0xBE, 0x3C, 0x3C);

    public static string Normalize(string? value) => value switch
    {
        "light" => "light",
        "dark" => "dark",
        _ => "system",
    };

    public static AppTheme Parse(string? value) => Normalize(value) switch
    {
        "light" => AppTheme.Light,
        "dark" => AppTheme.Dark,
        _ => AppTheme.System,
    };

    public static string ToSetting(AppTheme theme) => theme switch
    {
        AppTheme.Light => "light",
        AppTheme.Dark => "dark",
        _ => "system",
    };

    public static bool SystemIsDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var value = key?.GetValue("AppsUseLightTheme");
            if (value is int i) return i == 0;
        }
        catch
        {
        }
        return false;
    }

    public static void Apply(string setting)
    {
        var dark = Parse(setting) switch
        {
            AppTheme.Light => false,
            AppTheme.Dark => true,
            _ => SystemIsDark(),
        };
        IsDark = dark;
        Changed?.Invoke(null, EventArgs.Empty);
    }

    private static Color Rgb(int r, int g, int b) => Color.FromArgb(r, g, b);
}