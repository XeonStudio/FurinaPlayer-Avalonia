using System;
using System.ComponentModel;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Threading;
using FurinaPlayer.Audio;
using FurinaPlayer.Avalonia.Services;
using FurinaPlayer.Core.Services;

namespace FurinaPlayer.Avalonia.ViewModels;

public enum PageKind
{
    Home,
    Albums,
    Songs,
    Favorites,
    Streaming,
    NowPlaying,
    AudioEditor,
    DspEffects,
    Converter,
    Settings
}

public sealed class MainViewModel : ViewModelBase
{
    private readonly SettingsService? _settings;
    private readonly Lazy<LibraryBrowseViewModel> _libraryBrowseVm;
    private readonly Lazy<StreamingViewModel> _streamingVm;
    private readonly Lazy<NowPlayingViewModel> _nowPlayingVm;
    private readonly Lazy<DspViewModel> _dspVm;
    private readonly Lazy<EditorViewModel> _editorVm;
    private readonly Lazy<ConverterViewModel> _converterVm;
    private readonly Lazy<SettingsViewModel> _settingsVm;

    private PageKind _currentPage = PageKind.Home;
    private string _pageTitle = string.Empty;
    private string? _backgroundWallpaperPath;
    private double _wallpaperOpacity = 0.34;
    private bool _deferredDspScheduled;

    public HomeViewModel HomeVm { get; }
    public MiniPlayerViewModel MiniPlayerVm { get; }

    public LibraryBrowseViewModel LibraryBrowseVm => _libraryBrowseVm.Value;
    public StreamingViewModel StreamingVm => _streamingVm.Value;
    public NowPlayingViewModel NowPlayingVm => _nowPlayingVm.Value;
    public DspViewModel DspVm => _dspVm.Value;
    public EditorViewModel EditorVm => _editorVm.Value;
    public ConverterViewModel ConverterVm => _converterVm.Value;
    public SettingsViewModel SettingsVm => _settingsVm.Value;

    public bool IsSettingsVmCreated => _settingsVm.IsValueCreated;
    public bool IsDspVmCreated => _dspVm.IsValueCreated;
    public event Action<SettingsViewModel>? SettingsVmCreated;

    public string? BackgroundWallpaperPath
    {
        get => _backgroundWallpaperPath;
        private set
        {
            if (SetProperty(ref _backgroundWallpaperPath, value))
            {
                OnPropertyChanged(nameof(HasBackgroundWallpaper));
            }
        }
    }

    public bool HasBackgroundWallpaper => !string.IsNullOrWhiteSpace(BackgroundWallpaperPath);

    public double WallpaperOpacity
    {
        get => _wallpaperOpacity;
        private set => SetProperty(ref _wallpaperOpacity, value);
    }

    public PageKind CurrentPage
    {
        get => _currentPage;
        set
        {
            if (SetProperty(ref _currentPage, value))
            {
                if (value == PageKind.Home)
                {
                    HomeVm.RefreshDynamicDashboard();
                }
                else if (value == PageKind.Albums && LibraryBrowseVm.BrowseMode != LibraryBrowseMode.Albums)
                {
                    LibraryBrowseVm.BrowseMode = LibraryBrowseMode.Albums;
                }
                else if (value == PageKind.Songs && LibraryBrowseVm.BrowseMode != LibraryBrowseMode.Songs)
                {
                    LibraryBrowseVm.BrowseMode = LibraryBrowseMode.Songs;
                }
                else if (value == PageKind.Favorites && LibraryBrowseVm.BrowseMode != LibraryBrowseMode.Favorites)
                {
                    LibraryBrowseVm.BrowseMode = LibraryBrowseMode.Favorites;
                }
                else if (value == PageKind.NowPlaying)
                {
                    _ = NowPlayingVm;
                }

                RaiseNavigationStateChanged();
                UpdatePageTitle();
            }
        }
    }

    public string PageTitle
    {
        get => _pageTitle;
        private set => SetProperty(ref _pageTitle, value);
    }

    public bool IsHomeActive => CurrentPage == PageKind.Home;
    public bool IsAlbumsActive => CurrentPage == PageKind.Albums;
    public bool IsSongsActive => CurrentPage == PageKind.Songs;
    public bool IsFavoritesActive => CurrentPage == PageKind.Favorites;
    public bool IsLibraryBrowseActive => CurrentPage is PageKind.Albums or PageKind.Songs or PageKind.Favorites;
    public bool IsStreamingActive => CurrentPage == PageKind.Streaming;
    public bool IsNowPlayingActive => CurrentPage == PageKind.NowPlaying;
    public bool IsAudioEditorActive => CurrentPage == PageKind.AudioEditor;
    public bool IsDspActive => CurrentPage == PageKind.DspEffects;
    public bool IsConverterActive => CurrentPage == PageKind.Converter;
    public bool IsSettingsActive => CurrentPage == PageKind.Settings;

    public MainViewModel(LibraryService library, AudioEngine engine, SettingsService? settings, LyricService? lyricService = null)
    {
        _settings = settings;

        HomeVm = new HomeViewModel(library, engine, settings);
        MiniPlayerVm = new MiniPlayerViewModel(engine, settings);

        _libraryBrowseVm = new Lazy<LibraryBrowseViewModel>(() =>
        {
            var vm = new LibraryBrowseViewModel(library, engine, settings);
            vm.PropertyChanged += OnLibraryBrowsePropertyChanged;
            return vm;
        });
        _streamingVm = new Lazy<StreamingViewModel>(() => new StreamingViewModel(engine, settings));
        _nowPlayingVm = new Lazy<NowPlayingViewModel>(() =>
        {
            var vm = new NowPlayingViewModel(engine, settings, MiniPlayerVm, library);
            HomeVm.AttachNowPlaying(vm);
            return vm;
        });
        _dspVm = new Lazy<DspViewModel>(() => new DspViewModel(engine, settings));
        _editorVm = new Lazy<EditorViewModel>(() => new EditorViewModel(engine, settings));
        _converterVm = new Lazy<ConverterViewModel>(() => new ConverterViewModel(engine, settings, library));
        _settingsVm = new Lazy<SettingsViewModel>(() =>
        {
            var vm = new SettingsViewModel(engine, library, lyricService, settings);
            SettingsVmCreated?.Invoke(vm);
            return vm;
        });

        HomeVm.AttachShell(NavigateTo);
        LoadWallpaperFromSettings(settings);

        MiniPlayerVm.RequestOpenNowPlaying += () => NavigateTo(PageKind.NowPlaying);
        engine.TrackChanged += track =>
        {
            if (!_nowPlayingVm.IsValueCreated)
            {
                Dispatcher.UIThread.Post(() => { _ = NowPlayingVm; }, DispatcherPriority.Background);
            }
        };

        Loc.LanguageChanged += OnLanguageChanged;
        ThemeService.ThemeChanged += OnThemeChanged;

        UpdatePageTitle();
    }

    public void ScheduleDeferredDspRestore()
    {
        if (_deferredDspScheduled) return;
        _deferredDspScheduled = true;

        _ = Task.Run(async () =>
        {
            await Task.Delay(1200).ConfigureAwait(false);
            if (!_dspVm.IsValueCreated)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (!_dspVm.IsValueCreated)
                    {
                        _ = DspVm;
                    }
                }, DispatcherPriority.Background);
            }
        });
    }

    private void LoadWallpaperFromSettings(SettingsService? settings)
    {
        try
        {
            string? path = settings?.Load().LocalWallpaperPath;
            BackgroundWallpaperPath = !string.IsNullOrWhiteSpace(path) && File.Exists(path) ? path : null;
        }
        catch
        {
            BackgroundWallpaperPath = null;
        }

        UpdateWallpaperOpacity();
    }

    private void UpdateWallpaperOpacity()
    {
        WallpaperOpacity = ThemeService.IsLightTheme ? 0.16 : 0.34;
    }

    private void OnThemeChanged(string _)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            UpdateWallpaperOpacity();
        }
        else
        {
            Dispatcher.UIThread.Post(UpdateWallpaperOpacity);
        }
    }

    public void NavigateTo(PageKind page)
    {
        CurrentPage = page;
    }

    private void RaiseNavigationStateChanged()
    {
        OnPropertyChanged(nameof(IsHomeActive));
        OnPropertyChanged(nameof(IsAlbumsActive));
        OnPropertyChanged(nameof(IsSongsActive));
        OnPropertyChanged(nameof(IsFavoritesActive));
        OnPropertyChanged(nameof(IsLibraryBrowseActive));
        OnPropertyChanged(nameof(IsStreamingActive));
        OnPropertyChanged(nameof(IsNowPlayingActive));
        OnPropertyChanged(nameof(IsAudioEditorActive));
        OnPropertyChanged(nameof(IsDspActive));
        OnPropertyChanged(nameof(IsConverterActive));
        OnPropertyChanged(nameof(IsSettingsActive));
    }

    private void OnLibraryBrowsePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LibraryBrowseViewModel.BrowseMode) && IsLibraryBrowseActive)
        {
            PageKind target = LibraryBrowseVm.BrowseMode switch
            {
                LibraryBrowseMode.Albums => PageKind.Albums,
                LibraryBrowseMode.Songs => PageKind.Songs,
                LibraryBrowseMode.Favorites => PageKind.Favorites,
                _ => CurrentPage
            };

            if (CurrentPage != target)
            {
                CurrentPage = target;
            }
        }
    }

    private void UpdatePageTitle()
    {
        PageTitle = CurrentPage switch
        {
            PageKind.Home => Loc.T("首页"),
            PageKind.Albums => Loc.T("专辑"),
            PageKind.Songs => Loc.T("全部歌曲"),
            PageKind.Favorites => Loc.T("我的收藏"),
            PageKind.Streaming => Loc.T("流媒体音乐"),
            PageKind.NowPlaying => Loc.T("正在播放"),
            PageKind.AudioEditor => Loc.T("音频编辑器"),
            PageKind.DspEffects => Loc.T("效果器与DSP设置"),
            PageKind.Converter => Loc.T("工具箱"),
            PageKind.Settings => Loc.T("设置"),
            _ => "Furina Player"
        };
    }

    private void OnLanguageChanged(string _)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            UpdatePageTitle();
        }
        else
        {
            Dispatcher.UIThread.Post(UpdatePageTitle);
        }
    }
}
