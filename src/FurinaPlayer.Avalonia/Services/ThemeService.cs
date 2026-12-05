using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;
using FurinaPlayer.Avalonia.Themes;
using FurinaPlayer.Core.Models;
using FurinaPlayer.Core.Services;

namespace FurinaPlayer.Avalonia.Services;

/// <summary>
/// Manages runtime theme dictionary switching between Liquid Glass Dark and White Acrylic Light.
/// </summary>
public static class ThemeService
{
    public const string LiquidGlassMode = "liquid-glass";
    public const string WhiteAcrylicMode = "white-acrylic";

    public static string CurrentThemeMode { get; private set; } = LiquidGlassMode;

    public static bool IsLightTheme => string.Equals(CurrentThemeMode, WhiteAcrylicMode, StringComparison.OrdinalIgnoreCase);

    public static event Action<string>? ThemeChanged;

    public static string NormalizeMode(string? mode)
    {
        if (string.IsNullOrWhiteSpace(mode))
        {
            return LiquidGlassMode;
        }

        string m = mode.Trim().ToLowerInvariant();
        if (m is WhiteAcrylicMode or "light" or "acrylic" or "white")
        {
            return WhiteAcrylicMode;
        }

        return LiquidGlassMode;
    }

    public static void ApplyTheme(string? mode, SettingsService? settings = null, bool persist = false)
    {
        string normalized = NormalizeMode(mode);
        bool isLight = normalized == WhiteAcrylicMode;
        CurrentThemeMode = normalized;

        Application? app = Application.Current;
        if (app != null)
        {
            IList<IResourceProvider> merged = app.Resources.MergedDictionaries;
            for (int i = merged.Count - 1; i >= 0; i--)
            {
                if (merged[i] is LiquidGlassDark || merged[i] is WhiteAcrylicLight)
                {
                    merged.RemoveAt(i);
                }
            }

            merged.Add(isLight ? new WhiteAcrylicLight() : new LiquidGlassDark());
            app.RequestedThemeVariant = isLight ? ThemeVariant.Light : ThemeVariant.Dark;
        }

        if (persist && settings != null)
        {
            settings.Update(s =>
            {
                s.FurinaPlayerThemeMode = normalized;
                s.Theme = isLight ? ThemeMode.Light : ThemeMode.Dark;
            });
        }

        ThemeChanged?.Invoke(normalized);
    }
}
