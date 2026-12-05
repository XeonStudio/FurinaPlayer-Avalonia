using System;
using System.Diagnostics;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using FurinaPlayer.Audio;
using FurinaPlayer.Core.Services;

namespace FurinaPlayer.Avalonia.Services;

/// <summary>
/// Manages the system tray icon, native context menu, and dynamic localization updates.
/// </summary>
public sealed class SystemTrayService : IDisposable
{
    private readonly IClassicDesktopStyleApplicationLifetime _desktop;
    private readonly AudioEngine _engine;
    private readonly Action _toggleMainWindow;
    private readonly Action _togglePetWindow;
    private readonly Func<bool> _isPetVisible;

    private readonly NativeMenu _menu;
    private readonly NativeMenuItem _showMainItem;
    private readonly NativeMenuItem _playPauseItem;
    private readonly NativeMenuItem _prevItem;
    private readonly NativeMenuItem _nextItem;
    private readonly NativeMenuItem _togglePetItem;
    private readonly NativeMenuItem _exitItem;
    private readonly TrayIcon _trayIcon;

    private bool _disposed;

    public SystemTrayService(
        IClassicDesktopStyleApplicationLifetime desktop,
        AudioEngine engine,
        Action toggleMainWindow,
        Action togglePetWindow,
        Func<bool> isPetVisible)
    {
        _desktop = desktop ?? throw new ArgumentNullException(nameof(desktop));
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _toggleMainWindow = toggleMainWindow ?? throw new ArgumentNullException(nameof(toggleMainWindow));
        _togglePetWindow = togglePetWindow ?? throw new ArgumentNullException(nameof(togglePetWindow));
        _isPetVisible = isPetVisible ?? throw new ArgumentNullException(nameof(isPetVisible));

        _showMainItem = new NativeMenuItem();
        _showMainItem.Click += OnShowMainClick;

        _playPauseItem = new NativeMenuItem();
        _playPauseItem.Click += OnPlayPauseClick;

        _prevItem = new NativeMenuItem();
        _prevItem.Click += OnPreviousClick;

        _nextItem = new NativeMenuItem();
        _nextItem.Click += OnNextClick;

        _togglePetItem = new NativeMenuItem();
        _togglePetItem.Click += OnTogglePetClick;

        _exitItem = new NativeMenuItem();
        _exitItem.Click += OnExitClick;

        _menu = new NativeMenu
        {
            Items =
            {
                _showMainItem,
                _togglePetItem,
                new NativeMenuItemSeparator(),
                _playPauseItem,
                _prevItem,
                _nextItem,
                new NativeMenuItemSeparator(),
                _exitItem
            }
        };
        _menu.Opening += OnMenuOpening;

        _trayIcon = new TrayIcon
        {
            Icon = LoadTrayIconSafely(),
            ToolTipText = Loc.T("FurinaPlayer - 高保真音乐播放器"),
            Menu = _menu,
            IsVisible = true
        };
        _trayIcon.Clicked += OnTrayIconClicked;

        RefreshLocalizedText();

        if (Application.Current is Application app)
        {
            TrayIcon.SetIcons(app, new TrayIcons { _trayIcon });
        }

        Loc.LanguageChanged += OnLanguageChanged;
    }

    public void RefreshLocalizedText()
    {
        if (_disposed) return;

        _trayIcon.ToolTipText = Loc.T("FurinaPlayer - 高保真音乐播放器");
        _showMainItem.Header = Loc.T("显示主窗口");
        _playPauseItem.Header = Loc.T("播放 / 暂停");
        _prevItem.Header = Loc.T("上一首");
        _nextItem.Header = Loc.T("下一首");
        _togglePetItem.Header = _isPetVisible() ? Loc.T("隐藏看板娘") : Loc.T("显示看板娘");
        _exitItem.Header = Loc.T("退出 FurinaPlayer");
    }

    private static WindowIcon? LoadTrayIconSafely()
    {
        try
        {
            string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
            if (File.Exists(iconPath))
            {
                return new WindowIcon(iconPath);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[SystemTrayService] Failed to load tray icon: {ex.Message}");
        }

        return null;
    }

    private void OnLanguageChanged(string _)
    {
        if (_disposed) return;

        if (Dispatcher.UIThread.CheckAccess())
        {
            RefreshLocalizedText();
        }
        else
        {
            Dispatcher.UIThread.Post(RefreshLocalizedText);
        }
    }

    private void OnMenuOpening(object? sender, EventArgs e)
    {
        if (_disposed) return;
        _togglePetItem.Header = _isPetVisible() ? Loc.T("隐藏看板娘") : Loc.T("显示看板娘");
    }

    private void OnTrayIconClicked(object? sender, EventArgs e)
    {
        if (_disposed) return;
        _toggleMainWindow();
    }

    private void OnShowMainClick(object? sender, EventArgs e)
    {
        if (_disposed) return;
        _toggleMainWindow();
    }

    private void OnPlayPauseClick(object? sender, EventArgs e)
    {
        if (_disposed) return;
        _engine.TogglePlayPause();
    }

    private void OnPreviousClick(object? sender, EventArgs e)
    {
        if (_disposed) return;
        _engine.Previous();
    }

    private void OnNextClick(object? sender, EventArgs e)
    {
        if (_disposed) return;
        _engine.Next();
    }

    private void OnTogglePetClick(object? sender, EventArgs e)
    {
        if (_disposed) return;
        _togglePetWindow();
        _togglePetItem.Header = _isPetVisible() ? Loc.T("隐藏看板娘") : Loc.T("显示看板娘");
    }

    private void OnExitClick(object? sender, EventArgs e)
    {
        if (_disposed) return;
        _desktop.Shutdown();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        Loc.LanguageChanged -= OnLanguageChanged;
        _trayIcon.Clicked -= OnTrayIconClicked;
        _menu.Opening -= OnMenuOpening;

        _showMainItem.Click -= OnShowMainClick;
        _playPauseItem.Click -= OnPlayPauseClick;
        _prevItem.Click -= OnPreviousClick;
        _nextItem.Click -= OnNextClick;
        _togglePetItem.Click -= OnTogglePetClick;
        _exitItem.Click -= OnExitClick;

        try
        {
            if (Application.Current is Application app)
            {
                TrayIcon.SetIcons(app, new TrayIcons());
            }
            _trayIcon.IsVisible = false;
            _trayIcon.Dispose();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[SystemTrayService] Error disposing tray icon: {ex.Message}");
        }
    }
}
