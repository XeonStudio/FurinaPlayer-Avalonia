using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using FurinaPlayer.Avalonia.Services;
using FurinaPlayer.Avalonia.ViewModels;
using FurinaPlayer.Avalonia.Views;
using FurinaPlayer.Audio;
using FurinaPlayer.Core.Models;
using FurinaPlayer.Core.Services;

namespace FurinaPlayer.Avalonia;

public partial class App : Application
{
    public static AudioEngine? AudioEngine { get; private set; }
    public static LibraryService? LibraryService { get; private set; }
    public static SettingsService? SettingsService { get; private set; }
    public static AlbumArtService? AlbumArtService { get; private set; }
    public static LyricService? LyricService { get; private set; }
    public static MainViewModel? MainVm { get; private set; }

    private SystemTrayService? _trayService;
    private FurinaPetWindow? _petWindow;
    private bool _isShuttingDown;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override async void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            bool isSmokeTest = desktop.Args?.Contains("--smoke-test", StringComparer.OrdinalIgnoreCase) == true;
            bool isCapturePages = desktop.Args?.Contains("--capture-pages", StringComparer.OrdinalIgnoreCase) == true;
            bool isAutomatedTest = isSmokeTest || isCapturePages;

            try
            {
                // Initialize core services
                SettingsService = new SettingsService(AppEnvironment.SettingsFile);
                var settings = SettingsService.Load();
                Loc.SetLanguageSilently(settings.Language);
                ThemeService.ApplyTheme(settings.FurinaPlayerThemeMode, SettingsService, persist: false);

                LibraryService = new LibraryService(AppEnvironment.DatabaseFile);
                AlbumArtService = new AlbumArtService(LibraryService, AppEnvironment.CoversFolder);
                LyricService = new LyricService();

                AudioEngine = new AudioEngine();
                AudioEngine.ConfigureOutput(settings.OutputMode, settings.OutputDeviceId, settings.OutputDeviceId, settings.BufferMilliseconds);
                AudioEngine.Volume = isAutomatedTest ? 1 : settings.Volume;
                AudioEngine.Mode = settings.PlaybackMode;

                // Sync volume changes to settings (skip persisting temporary test 1% safety cap)
                AudioEngine.VolumeChanged += v =>
                {
                    if (isAutomatedTest) return;
                    try { SettingsService?.Update(s => s.Volume = v); } catch { }
                };

                MainVm = new MainViewModel(LibraryService, AudioEngine, SettingsService, LyricService);

                var mainWindow = new MainWindow
                {
                    DataContext = MainVm,
                    AllowClose = isAutomatedTest
                };
                desktop.MainWindow = mainWindow;

                // Power Wake (keep system awake during playback when enabled)
                var localMainVm = MainVm;
                var localAudioEngine = AudioEngine;
                var initialPreventSleep = settings.PreventSystemSleep;
                void RefreshPowerWake()
                {
                    bool pref = localMainVm.IsSettingsVmCreated
                        ? localMainVm.SettingsVm.PreventSleepDuringPlayback
                        : initialPreventSleep;
                    bool shouldKeepAwake = !isAutomatedTest
                        && pref
                        && localAudioEngine.State == PlaybackState.Playing;
                    PowerWakeService.SetKeepAwake(shouldKeepAwake);
                }

                localAudioEngine.StateChanged += _ => RefreshPowerWake();
                localMainVm.SettingsVmCreated += svm => svm.PreventSleepToggled += _ => RefreshPowerWake();

                desktop.Exit += (_, _) =>
                {
                    _isShuttingDown = true;
                    mainWindow.AllowClose = true;
                    PowerWakeService.SetKeepAwake(false);
                    try { _petWindow?.Close(); } catch { }
                    _petWindow = null;
                    try { _trayService?.Dispose(); } catch { }
                    _trayService = null;
                };

                if (isCapturePages)
                {
                    await LibraryService.InitializeAsync();
                    await MainVm.HomeVm.RefreshLibraryAsync();
                    string captureDir = ResolveCaptureDirectory(desktop.Args);
                    _ = PageCaptureService.CaptureAllPagesAsync(desktop, mainWindow, MainVm, captureDir);
                }
                else if (isSmokeTest)
                {
                    await LibraryService.InitializeAsync();
                    await MainVm.HomeVm.RefreshLibraryAsync();
                    _ = RunSmokeTestAsync(desktop, mainWindow, MainVm, settings.FurinaPlayerThemeMode, settings.Language);
                }
                else
                {
                    mainWindow.Opened += async (_, _) =>
                    {
                        try
                        {
                            if (LibraryService != null)
                            {
                                await LibraryService.InitializeAsync();
                            }
                            if (MainVm != null)
                            {
                                await MainVm.HomeVm.RefreshLibraryAsync();
                                MainVm.ScheduleDeferredDspRestore();
                            }
                        }
                        catch (Exception initEx)
                        {
                            Console.WriteLine($"[FurinaPlayer.Avalonia Deferred Library Init Error] {initEx}");
                        }

                        InitializeDesktopShell(desktop, mainWindow, MainVm!, AudioEngine!, SettingsService!, settings);
                    };
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[FurinaPlayer.Avalonia Startup Error] {ex}");
                if (isAutomatedTest)
                {
                    desktop.Shutdown(1);
                }
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void InitializeDesktopShell(
        IClassicDesktopStyleApplicationLifetime desktop,
        MainWindow mainWindow,
        MainViewModel mainVm,
        AudioEngine engine,
        SettingsService settingsService,
        AppSettings initialSettings)
    {
        void ShowPetWindow(bool show)
        {
            if (_isShuttingDown) return;
            if (show)
            {
                if (_petWindow == null)
                {
                    _petWindow = new FurinaPetWindow(engine, settingsService);
                    _petWindow.HideRequested += () =>
                    {
                        Dispatcher.UIThread.Post(() =>
                        {
                            mainVm.SettingsVm.DesktopPetEnabled = false;
                        });
                    };
                    _petWindow.Closed += (_, _) => _petWindow = null;
                }
                string bubbleTheme = mainVm.IsSettingsVmCreated
                    ? mainVm.SettingsVm.SelectedPetBubbleTheme
                    : (initialSettings.PetBubbleStyle ?? "default");
                _petWindow.SetBubbleTheme(bubbleTheme);
                _petWindow.Show();
            }
            else
            {
                _petWindow?.Hide();
            }
        }

        void ToggleMainWindow()
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (mainWindow.IsVisible && mainWindow.WindowState != WindowState.Minimized)
                {
                    mainWindow.Hide();
                }
                else
                {
                    mainWindow.Show();
                    if (mainWindow.WindowState == WindowState.Minimized)
                    {
                        mainWindow.WindowState = WindowState.Normal;
                    }
                    mainWindow.Activate();
                }
            });
        }

        void TogglePetWindow()
        {
            Dispatcher.UIThread.Post(() =>
            {
                mainVm.SettingsVm.DesktopPetEnabled = !mainVm.SettingsVm.DesktopPetEnabled;
            });
        }

        void AttachSettingsVm(SettingsViewModel svm)
        {
            svm.DesktopPetToggled += enabled => Dispatcher.UIThread.Post(() => ShowPetWindow(enabled));
            svm.PetBubbleThemeChanged += theme => Dispatcher.UIThread.Post(() => _petWindow?.SetBubbleTheme(theme));
        }

        if (mainVm.IsSettingsVmCreated)
        {
            AttachSettingsVm(mainVm.SettingsVm);
        }
        else
        {
            mainVm.SettingsVmCreated += AttachSettingsVm;
        }

        _trayService = new SystemTrayService(
            desktop,
            engine,
            ToggleMainWindow,
            TogglePetWindow,
            () => _petWindow?.IsVisible == true);

        if (initialSettings.PetEnabled)
        {
            ShowPetWindow(true);
        }
    }

    private static string ResolveCaptureDirectory(string[]? args)
    {
        if (args != null)
        {
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], "--capture-dir", StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrWhiteSpace(args[i + 1]))
                {
                    return args[i + 1];
                }
            }
        }

        string repoCandidate = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "docs", "screenshots", "verify_1980x1080"));
        if (Directory.Exists(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "docs"))))
        {
            return repoCandidate;
        }

        return Path.Combine(AppEnvironment.DataFolder, "screenshots_1980x1080");
    }

    private static async Task RunSmokeTestAsync(
        IClassicDesktopStyleApplicationLifetime desktop,
        MainWindow mainWindow,
        MainViewModel mainVm,
        string? originalTheme,
        string? originalLanguage)
    {
        int errors = 0;
        void Log(string msg) => Console.WriteLine($"[SMOKE] {msg}");

        void OnUnhandled(object? s, UnhandledExceptionEventArgs e)
        {
            errors++;
            Console.WriteLine($"[SMOKE ERROR] Unhandled: {e.ExceptionObject}");
        }

        AppDomain.CurrentDomain.UnhandledException += OnUnhandled;
        try
        {
            await Task.Delay(500);
            mainWindow.Show();
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Render);

            // 1. Traverse all 10 navigation pages
            PageKind[] pages =
            {
                PageKind.Home, PageKind.Albums, PageKind.Songs, PageKind.Favorites,
                PageKind.Streaming, PageKind.NowPlaying, PageKind.AudioEditor,
                PageKind.DspEffects, PageKind.Converter, PageKind.Settings
            };
            foreach (var p in pages)
            {
                await Dispatcher.UIThread.InvokeAsync(() => mainVm.NavigateTo(p), DispatcherPriority.Background);
                await Task.Delay(120);
                Log($"Page={p} Title={mainVm.PageTitle}");
            }

            // 2. Traverse NowPlaying 3 native themes + PPT presets
            await Dispatcher.UIThread.InvokeAsync(() => mainVm.NavigateTo(PageKind.NowPlaying), DispatcherPriority.Background);
            foreach (var theme in new[] { NowPlayingThemeMode.Classic, NowPlayingThemeMode.AuditionDaw, NowPlayingThemeMode.PowerPoint })
            {
                await Dispatcher.UIThread.InvokeAsync(() => mainVm.NowPlayingVm.CurrentTheme = theme, DispatcherPriority.Background);
                await Task.Delay(150);
                Log($"NowPlayingTheme={theme}");
            }
            foreach (var ppt in new[] { "classic", "netease", "applemusic", "cinema", "cassette" })
            {
                await Dispatcher.UIThread.InvokeAsync(() => mainVm.NowPlayingVm.SelectPptStyle(ppt), DispatcherPriority.Background);
                await Task.Delay(60);
            }

            // 3. Traverse key DSP workbenches
            await Dispatcher.UIThread.InvokeAsync(() => mainVm.NavigateTo(PageKind.DspEffects), DispatcherPriority.Background);
            foreach (var mod in new[] { "param_eq", "headphone", "headroom", "level_gain", "compressor", "multiband", "deesser", "limiter", "neoverb", "sound_effects", "crossfeed", "stereo_field", "channel", "channel_matrix", "resampler", "dsd", "device", "vst3" })
            {
                await Dispatcher.UIThread.InvokeAsync(() => mainVm.DspVm.SelectModule(mod), DispatcherPriority.Background);
                await Task.Delay(60);
            }
            Log("DSP 18+ modules traversed");

            // 4. Traverse Converter & Hearing Test tabs
            await Dispatcher.UIThread.InvokeAsync(() => mainVm.NavigateTo(PageKind.Converter), DispatcherPriority.Background);
            await Dispatcher.UIThread.InvokeAsync(() => mainVm.ConverterVm.ActiveModeIndex = 0, DispatcherPriority.Background);
            await Task.Delay(80);
            await Dispatcher.UIThread.InvokeAsync(() => mainVm.ConverterVm.ActiveModeIndex = 1, DispatcherPriority.Background);
            await Task.Delay(80);
            Log("Converter + HearingTest tabs traversed");

            // 5. Switch dual themes and languages (without persisting)
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                ThemeService.ApplyTheme(ThemeService.WhiteAcrylicMode, null, persist: false);
                Loc.SetLanguageSilently("en-US");
                LocProxy.Instance.SetLanguage("en-US", null);
            }, DispatcherPriority.Background);
            await Task.Delay(120);
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                ThemeService.ApplyTheme(originalTheme, null, persist: false);
                LocProxy.Instance.SetLanguage(originalLanguage ?? "zh-CN", null);
            }, DispatcherPriority.Background);
            await Task.Delay(100);

            using var proc = Process.GetCurrentProcess();
            double wsMb = proc.WorkingSet64 / (1024.0 * 1024.0);
            double privMb = proc.PrivateMemorySize64 / (1024.0 * 1024.0);
            Log($"COMPLETE Errors={errors} WorkingSetMB={wsMb:F2} PrivateMB={privMb:F2}");
            desktop.Shutdown(errors == 0 ? 0 : 1);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SMOKE ERROR] {ex}");
            desktop.Shutdown(1);
        }
        finally
        {
            AppDomain.CurrentDomain.UnhandledException -= OnUnhandled;
        }
    }
}
