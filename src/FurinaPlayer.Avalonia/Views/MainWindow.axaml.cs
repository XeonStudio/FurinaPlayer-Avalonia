using System;
using System.Collections.Generic;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using FurinaPlayer.Avalonia.ViewModels;

namespace FurinaPlayer.Avalonia.Views;

public partial class MainWindow : Window
{
    private readonly Dictionary<string, Control> _pageCache = new(StringComparer.Ordinal);
    private MainViewModel? _subscribedVm;
    public bool AllowClose { get; set; }

    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Closing += OnWindowClosing;
        Closed += OnWindowClosed;
    }

    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (!AllowClose && Vm is { } vm)
        {
            bool minimizeToTray = vm.IsSettingsVmCreated
                ? vm.SettingsVm.MinimizeToTray
                : (App.SettingsService?.Load().CloseToTray ?? true);
            if (minimizeToTray)
            {
                e.Cancel = true;
                Hide();
            }
        }
    }

    private MainViewModel? Vm => DataContext as MainViewModel;

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_subscribedVm != null)
        {
            _subscribedVm.PropertyChanged -= OnVmPropertyChanged;
            _subscribedVm = null;
        }

        if (DataContext is MainViewModel vm)
        {
            _subscribedVm = vm;
            _subscribedVm.PropertyChanged += OnVmPropertyChanged;
            SyncNavHighlight(vm.CurrentPage);
            EnsurePageView(vm, vm.CurrentPage);
        }
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        if (_subscribedVm != null)
        {
            _subscribedVm.PropertyChanged -= OnVmPropertyChanged;
            _subscribedVm = null;
        }
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.CurrentPage) && _subscribedVm != null)
        {
            MainViewModel vm = _subscribedVm;
            PageKind page = vm.CurrentPage;
            if (Dispatcher.UIThread.CheckAccess())
            {
                SyncNavHighlight(page);
                EnsurePageView(vm, page);
            }
            else
            {
                Dispatcher.UIThread.Post(() =>
                {
                    SyncNavHighlight(page);
                    EnsurePageView(vm, page);
                });
            }
        }
    }

    private void EnsurePageView(MainViewModel vm, PageKind page)
    {
        string key = page switch
        {
            PageKind.Home => "home",
            PageKind.Albums or PageKind.Songs or PageKind.Favorites => "library",
            PageKind.Streaming => "streaming",
            PageKind.NowPlaying => "nowplaying",
            PageKind.AudioEditor => "editor",
            PageKind.DspEffects => "dsp",
            PageKind.Converter => "converter",
            PageKind.Settings => "settings",
            _ => "home"
        };

        if (!_pageCache.TryGetValue(key, out Control? view))
        {
            view = key switch
            {
                "home" => new HomePageView { DataContext = vm.HomeVm },
                "library" => new LibraryBrowsePageView { DataContext = vm.LibraryBrowseVm },
                "streaming" => new StreamingPageView { DataContext = vm.StreamingVm },
                "nowplaying" => new NowPlayingPageView { DataContext = vm.NowPlayingVm },
                "editor" => new EditorPageView { DataContext = vm.EditorVm },
                "dsp" => new DspPageView { DataContext = vm.DspVm },
                "converter" => new ConverterPageView { DataContext = vm.ConverterVm },
                "settings" => new SettingsPageView { DataContext = vm.SettingsVm },
                _ => new HomePageView { DataContext = vm.HomeVm }
            };
            _pageCache[key] = view;
        }

        if (!ReferenceEquals(PageHost.Content, view))
        {
            PageHost.Content = view;
        }
    }

    private void OnTitleBarPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            BeginMoveDrag(e);
        }
    }

    private void OnMinimizeClick(object? sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void OnMaximizeClick(object? sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    private void SyncNavHighlight(PageKind page)
    {
        Button activeButton = page switch
        {
            PageKind.Home => BtnNavHome,
            PageKind.Albums => BtnNavAlbums,
            PageKind.Songs => BtnNavSongs,
            PageKind.Favorites => BtnNavFavorites,
            PageKind.Streaming => BtnNavStreaming,
            PageKind.NowPlaying => BtnNavNowPlaying,
            PageKind.AudioEditor => BtnNavEditor,
            PageKind.DspEffects => BtnNavDsp,
            PageKind.Converter => BtnNavConverter,
            PageKind.Settings => BtnNavSettings,
            _ => BtnNavHome
        };

        UpdateNavButtons(activeButton);
    }

    private void UpdateNavButtons(Button activeButton)
    {
        Button[] allButtons =
        {
            BtnNavHome,
            BtnNavAlbums,
            BtnNavSongs,
            BtnNavFavorites,
            BtnNavStreaming,
            BtnNavNowPlaying,
            BtnNavEditor,
            BtnNavDsp,
            BtnNavConverter,
            BtnNavSettings
        };

        foreach (Button btn in allButtons)
        {
            btn.Classes.Clear();
            btn.Classes.Add(ReferenceEquals(btn, activeButton) ? "nav-active" : "nav-item");
        }
    }

    private void OnNavHomeClick(object? sender, RoutedEventArgs e) => Vm?.NavigateTo(PageKind.Home);

    private void OnNavAlbumsClick(object? sender, RoutedEventArgs e) => Vm?.NavigateTo(PageKind.Albums);

    private void OnNavSongsClick(object? sender, RoutedEventArgs e) => Vm?.NavigateTo(PageKind.Songs);

    private void OnNavFavoritesClick(object? sender, RoutedEventArgs e) => Vm?.NavigateTo(PageKind.Favorites);

    private void OnNavStreamingClick(object? sender, RoutedEventArgs e) => Vm?.NavigateTo(PageKind.Streaming);

    private void OnNavNowPlayingClick(object? sender, RoutedEventArgs e) => Vm?.NavigateTo(PageKind.NowPlaying);

    private void OnNavEditorClick(object? sender, RoutedEventArgs e) => Vm?.NavigateTo(PageKind.AudioEditor);

    private void OnNavDspClick(object? sender, RoutedEventArgs e) => Vm?.NavigateTo(PageKind.DspEffects);

    private void OnNavConverterClick(object? sender, RoutedEventArgs e) => Vm?.NavigateTo(PageKind.Converter);

    private void OnNavSettingsClick(object? sender, RoutedEventArgs e) => Vm?.NavigateTo(PageKind.Settings);
}
