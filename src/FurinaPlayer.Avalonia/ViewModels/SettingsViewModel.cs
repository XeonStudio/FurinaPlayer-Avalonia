using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using FurinaPlayer.Audio;
using FurinaPlayer.Audio.Output;
using FurinaPlayer.Avalonia.Services;
using FurinaPlayer.Core.Models;
using FurinaPlayer.Core.Services;

namespace FurinaPlayer.Avalonia.ViewModels;

public sealed record OutputModeOption(OutputMode Mode, string DisplayName);

public sealed record PetBubbleThemeOption(string Key, string DisplayName);

public sealed class SettingsViewModel : ViewModelBase, IDisposable
{
    private static readonly string[] PetBubbleThemeKeys =
    {
        "default",
        "angel",
        "crown",
        "ice",
        "umbrella"
    };

    private readonly AudioEngine _engine;
    private readonly LibraryService _library;
    private readonly LyricService? _lyricService;
    private readonly SettingsService? _settings;
    private readonly LibraryIntegrityService _integrityService;
    private readonly List<AudioDeviceInfo> _allDevices = new();

    private CancellationTokenSource? _checkCts;
    private bool _isSyncingLanguage;
    private bool _isSyncingOutputMode;
    private bool _isSyncingPetBubble;
    private bool _disposed;

    private LanguageOption? _selectedLanguage;
    private OutputMode _selectedOutputMode = OutputMode.WasapiShared;
    private OutputModeOption? _selectedOutputModeOption;
    private AudioDeviceInfo? _selectedOutputDevice;
    private int _bufferMilliseconds = 200;
    private string _currentFormatBadgeText = string.Empty;
    private string _audioApplyStatusText = string.Empty;

    private bool _desktopPetEnabled;
    private string _selectedPetBubbleTheme = "default";
    private PetBubbleThemeOption? _selectedPetBubbleThemeOption;
    private bool _minimizeToTray = true;
    private bool _preventSleepDuringPlayback = true;

    private bool _enableOnlineLookup = true;
    private bool _isCheckingLibrary;
    private double _checkProgressPercent;
    private string _checkStatusText = string.Empty;
    private string _checkSummaryText = string.Empty;
    private bool _hasCompletedCheckOnce;

    public event Action<bool>? DesktopPetToggled;
    public event Action<string>? PetBubbleThemeChanged;
    public event Action<bool>? PreventSleepToggled;

    public SettingsViewModel(
        AudioEngine engine,
        LibraryService library,
        LyricService? lyricService,
        SettingsService? settings)
    {
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _library = library ?? throw new ArgumentNullException(nameof(library));
        _lyricService = lyricService;
        _settings = settings;
        _integrityService = new LibraryIntegrityService(_library, _lyricService)
        {
            EnableOnlineLookup = _enableOnlineLookup
        };

        LoadFromSettings();
        RebuildLocalizedOptions();
        _ = RefreshAudioDevicesAsync();
        RefreshCurrentFormatBadge();
        ResetCheckTextsToIdle();

        Loc.LanguageChanged += OnCoreLanguageChanged;
        ThemeService.ThemeChanged += OnThemeChanged;
        _engine.TrackChanged += OnEngineTrackChanged;
        _engine.StateChanged += OnEngineStateChanged;
    }

    // -------------------------------------------------------------------------
    // App Info & Localization & Theme
    // -------------------------------------------------------------------------

    public string VersionSummaryText => Loc.F("软件版本：{0}", "2.1.0-preview");

    public IReadOnlyList<LanguageOption> SupportedLanguages => Loc.SupportedLanguages;

    public LanguageOption? SelectedLanguage
    {
        get => _selectedLanguage;
        set
        {
            if (value == null) return;
            if (SetProperty(ref _selectedLanguage, value) && !_isSyncingLanguage)
            {
                LocProxy.Instance.SetLanguage(value.Code, _settings);
            }
        }
    }

    public bool IsLiquidGlassTheme => !ThemeService.IsLightTheme;

    public bool IsWhiteAcrylicTheme => ThemeService.IsLightTheme;

    public string ActiveThemeBadgeText => IsWhiteAcrylicTheme
        ? $"{Loc.T("亚克力")} · {Loc.T("浅色")}"
        : $"{Loc.T("液态玻璃")} · {Loc.T("深色")}";

    public void SelectTheme(string mode)
    {
        ThemeService.ApplyTheme(mode, _settings, persist: true);
        RaiseThemePropertiesChanged();
    }

    // -------------------------------------------------------------------------
    // Audio Output & Buffer
    // -------------------------------------------------------------------------

    public ObservableCollection<OutputModeOption> OutputModes { get; } = new();

    public OutputMode SelectedOutputMode
    {
        get => _selectedOutputMode;
        set
        {
            if (SetProperty(ref _selectedOutputMode, value))
            {
                SyncSelectedOutputModeOption();
                FilterDevicesForSelectedMode();
                OnPropertyChanged(nameof(NoOutputDevicesHint));
            }
        }
    }

    public OutputModeOption? SelectedOutputModeOption
    {
        get => _selectedOutputModeOption;
        set
        {
            if (value == null) return;
            if (SetProperty(ref _selectedOutputModeOption, value) && !_isSyncingOutputMode)
            {
                SelectedOutputMode = value.Mode;
            }
        }
    }

    public ObservableCollection<AudioDeviceInfo> OutputDevices { get; } = new();

    public AudioDeviceInfo? SelectedOutputDevice
    {
        get => _selectedOutputDevice;
        set => SetProperty(ref _selectedOutputDevice, value);
    }

    public bool HasOutputDevices => OutputDevices.Count > 0;

    public string NoOutputDevicesHint => SelectedOutputMode == OutputMode.Asio
        ? Loc.T("未检测到 ASIO 驱动设备")
        : Loc.T("未检测到音频输出设备，将使用系统默认设备");

    public int BufferMilliseconds
    {
        get => _bufferMilliseconds;
        set
        {
            int clamped = Math.Clamp(value, 50, 500);
            if (SetProperty(ref _bufferMilliseconds, clamped))
            {
                OnPropertyChanged(nameof(BufferDisplayText));
            }
        }
    }

    public string BufferDisplayText => $"{BufferMilliseconds} ms";

    public string CurrentFormatBadgeText
    {
        get => _currentFormatBadgeText;
        private set => SetProperty(ref _currentFormatBadgeText, value);
    }

    public string AudioApplyStatusText
    {
        get => _audioApplyStatusText;
        private set
        {
            if (SetProperty(ref _audioApplyStatusText, value))
            {
                OnPropertyChanged(nameof(HasAudioApplyStatus));
            }
        }
    }

    public bool HasAudioApplyStatus => !string.IsNullOrWhiteSpace(AudioApplyStatusText);

    public async Task RefreshAudioDevicesAsync()
    {
        var list = new List<AudioDeviceInfo>();
        await Task.Run(() =>
        {
            try
            {
                using var dm = new DeviceManager();
                list.AddRange(dm.EnumerateWasapiDevices());
                list.AddRange(dm.EnumerateAsioDevices());
            }
            catch
            {
            }
        }).ConfigureAwait(false);

        Dispatcher.UIThread.Post(() =>
        {
            _allDevices.Clear();
            _allDevices.AddRange(list);
            FilterDevicesForSelectedMode();
        });
    }

    public void RefreshAudioDevices()
    {
        _ = RefreshAudioDevicesAsync();
    }

    public void ApplyAudioOutput()
    {
        OutputMode mode = SelectedOutputMode;
        string? selectedId = string.IsNullOrWhiteSpace(SelectedOutputDevice?.Id) ? null : SelectedOutputDevice.Id;
        string? devId = mode == OutputMode.Asio ? null : selectedId;
        string? asioDriver = mode == OutputMode.Asio ? selectedId : null;

        try
        {
            _engine.ConfigureOutput(mode, devId, asioDriver, BufferMilliseconds);
            _settings?.Update(s =>
            {
                s.OutputMode = mode;
                s.OutputDeviceId = selectedId;
                s.BufferMilliseconds = BufferMilliseconds;
            });

            RefreshCurrentFormatBadge();
            AudioApplyStatusText = $"{GetOutputModeLabel(mode)} · {BufferMilliseconds} ms · {SelectedOutputDevice?.Name ?? Loc.T("系统默认")}";
        }
        catch (Exception ex)
        {
            AudioApplyStatusText = Loc.F("操作异常：{0}", ex.Message);
        }
    }

    // -------------------------------------------------------------------------
    // Desktop Integration & Furina Pet
    // -------------------------------------------------------------------------

    public bool DesktopPetEnabled
    {
        get => _desktopPetEnabled;
        set
        {
            if (SetProperty(ref _desktopPetEnabled, value))
            {
                _settings?.Update(s => s.PetEnabled = value);
                OnPropertyChanged(nameof(DesktopPetStatusText));
                DesktopPetToggled?.Invoke(value);
            }
        }
    }

    public string DesktopPetStatusText => DesktopPetEnabled ? Loc.T("已显示") : Loc.T("已隐藏");

    public ObservableCollection<PetBubbleThemeOption> PetBubbleThemes { get; } = new();

    public string SelectedPetBubbleTheme
    {
        get => _selectedPetBubbleTheme;
        set
        {
            string normalized = NormalizePetBubbleTheme(value);
            if (SetProperty(ref _selectedPetBubbleTheme, normalized))
            {
                SyncSelectedPetBubbleThemeOption();
                _settings?.Update(s => s.PetBubbleStyle = normalized);
                PetBubbleThemeChanged?.Invoke(normalized);
            }
        }
    }

    public PetBubbleThemeOption? SelectedPetBubbleThemeOption
    {
        get => _selectedPetBubbleThemeOption;
        set
        {
            if (value == null) return;
            if (SetProperty(ref _selectedPetBubbleThemeOption, value) && !_isSyncingPetBubble)
            {
                SelectedPetBubbleTheme = value.Key;
            }
        }
    }

    public bool MinimizeToTray
    {
        get => _minimizeToTray;
        set
        {
            if (SetProperty(ref _minimizeToTray, value))
            {
                _settings?.Update(s => s.CloseToTray = value);
            }
        }
    }

    public bool PreventSleepDuringPlayback
    {
        get => _preventSleepDuringPlayback;
        set
        {
            if (SetProperty(ref _preventSleepDuringPlayback, value))
            {
                _settings?.Update(s => s.PreventSystemSleep = value);
                PreventSleepToggled?.Invoke(value);
            }
        }
    }

    // -------------------------------------------------------------------------
    // Library Integrity Check & Repair (CheckRepair)
    // -------------------------------------------------------------------------

    public bool EnableOnlineLookup
    {
        get => _enableOnlineLookup;
        set
        {
            if (SetProperty(ref _enableOnlineLookup, value))
            {
                _integrityService.EnableOnlineLookup = value;
            }
        }
    }

    public bool IsCheckingLibrary
    {
        get => _isCheckingLibrary;
        private set
        {
            if (SetProperty(ref _isCheckingLibrary, value))
            {
                OnPropertyChanged(nameof(CanStartCheck));
            }
        }
    }

    public bool CanStartCheck => !IsCheckingLibrary;

    public double CheckProgressPercent
    {
        get => _checkProgressPercent;
        private set => SetProperty(ref _checkProgressPercent, Math.Clamp(value, 0.0, 100.0));
    }

    public string CheckStatusText
    {
        get => _checkStatusText;
        private set => SetProperty(ref _checkStatusText, value);
    }

    public string CheckSummaryText
    {
        get => _checkSummaryText;
        private set => SetProperty(ref _checkSummaryText, value);
    }

    public async Task StartCheckAndRepairAsync()
    {
        if (IsCheckingLibrary || _disposed) return;

        _checkCts?.Cancel();
        _checkCts?.Dispose();
        _checkCts = new CancellationTokenSource();
        CancellationToken ct = _checkCts.Token;

        IsCheckingLibrary = true;
        _hasCompletedCheckOnce = true;
        CheckProgressPercent = 0.0;
        CheckStatusText = Loc.T("正在多线程检查曲库文件完整性…");
        CheckSummaryText = string.Empty;
        _integrityService.EnableOnlineLookup = EnableOnlineLookup;

        var progress = new Progress<LibraryIntegrityProgress>(p =>
        {
            RunOnUiThread(() =>
            {
                if (_disposed) return;
                CheckProgressPercent = p.Percent;
                CheckStatusText = Loc.F(
                    "进度 {0}/{1} ({2:0}%) · 正在检查：{3} | 补齐 元数据:{4} 歌词:{5} 封面:{6}",
                    p.ProcessedCount,
                    p.TotalCount,
                    p.Percent,
                    p.CurrentTrackTitle,
                    p.RepairedMetadataCount,
                    p.RepairedLyricsCount,
                    p.RepairedCoverCount);
                CheckSummaryText = BuildCheckSummaryStats(
                    p.ProcessedCount,
                    p.TotalCount,
                    p.AlreadyCompleteCount,
                    p.RepairedMetadataCount,
                    p.RepairedCoverCount,
                    p.RepairedLyricsCount,
                    p.FailedCount);
            });
        });

        try
        {
            LibraryIntegrityReport report = await _integrityService.CheckAndRepairLibraryAsync(progress, maxConcurrency: 4, ct);

            RunOnUiThread(() =>
            {
                if (_disposed) return;

                if (report.TotalCount == 0)
                {
                    CheckProgressPercent = 0.0;
                    CheckStatusText = Loc.T("曲库内暂无可检查的音乐文件");
                    CheckSummaryText = BuildCheckSummaryStats(0, 0, 0, 0, 0, 0, 0);
                }
                else if (report.Cancelled)
                {
                    CheckProgressPercent = report.TotalCount > 0
                        ? Math.Clamp((double)report.ProcessedCount / report.TotalCount * 100.0, 0.0, 100.0)
                        : 0.0;
                    CheckStatusText = Loc.F(
                        "完整性检查已取消（已处理 {0}/{1} 首，补齐 元数据 {2} / 歌词 {3} / 封面 {4}）",
                        report.ProcessedCount,
                        report.TotalCount,
                        report.RepairedMetadataCount,
                        report.RepairedLyricsCount,
                        report.RepairedCoverCount);
                    CheckSummaryText = BuildCheckSummaryStats(
                        report.ProcessedCount,
                        report.TotalCount,
                        report.AlreadyCompleteCount,
                        report.RepairedMetadataCount,
                        report.RepairedCoverCount,
                        report.RepairedLyricsCount,
                        report.FailedCount);
                }
                else
                {
                    CheckProgressPercent = 100.0;
                    CheckStatusText = Loc.F(
                        "完整性检查完成（共 {0} 首）：完整 {1} 首，补齐 元数据 {2} / 歌词 {3} / 封面 {4}，失败 {5} 首",
                        report.TotalCount,
                        report.AlreadyCompleteCount,
                        report.RepairedMetadataCount,
                        report.RepairedLyricsCount,
                        report.RepairedCoverCount,
                        report.FailedCount);
                    CheckSummaryText = BuildCheckSummaryStats(
                        report.ProcessedCount,
                        report.TotalCount,
                        report.AlreadyCompleteCount,
                        report.RepairedMetadataCount,
                        report.RepairedCoverCount,
                        report.RepairedLyricsCount,
                        report.FailedCount);
                }
            });
        }
        catch (OperationCanceledException)
        {
            RunOnUiThread(() =>
            {
                if (!_disposed)
                {
                    CheckStatusText = Loc.T("已取消");
                }
            });
        }
        catch (Exception ex)
        {
            RunOnUiThread(() =>
            {
                if (!_disposed)
                {
                    CheckStatusText = Loc.F("操作异常：{0}", ex.Message);
                }
            });
        }
        finally
        {
            RunOnUiThread(() =>
            {
                if (!_disposed)
                {
                    IsCheckingLibrary = false;
                }
            });
        }
    }

    public void CancelCheck()
    {
        try
        {
            _checkCts?.Cancel();
        }
        catch
        {
        }
    }

    // -------------------------------------------------------------------------
    // Internal Helpers
    // -------------------------------------------------------------------------

    private void LoadFromSettings()
    {
        AppSettings? s = _settings?.Load();
        if (s != null)
        {
            _selectedOutputMode = s.OutputMode;
            _bufferMilliseconds = Math.Clamp(s.BufferMilliseconds > 0 ? s.BufferMilliseconds : 200, 50, 500);
            _desktopPetEnabled = s.PetEnabled;
            _selectedPetBubbleTheme = NormalizePetBubbleTheme(s.PetBubbleStyle);
            _minimizeToTray = s.CloseToTray;
            _preventSleepDuringPlayback = s.PreventSystemSleep;
        }

        SyncSelectedLanguageFromCore();
    }

    private void SyncSelectedLanguageFromCore()
    {
        _isSyncingLanguage = true;
        try
        {
            string current = Loc.CurrentLanguage;
            LanguageOption match = SupportedLanguages.FirstOrDefault(
                l => string.Equals(l.Code, current, StringComparison.OrdinalIgnoreCase))
                ?? SupportedLanguages[0];
            SetProperty(ref _selectedLanguage, match, nameof(SelectedLanguage));
        }
        finally
        {
            _isSyncingLanguage = false;
        }
    }

    private void RebuildLocalizedOptions()
    {
        _isSyncingOutputMode = true;
        try
        {
            OutputModes.Clear();
            foreach (OutputMode mode in Enum.GetValues<OutputMode>())
            {
                OutputModes.Add(new OutputModeOption(mode, GetOutputModeLabel(mode)));
            }
            SyncSelectedOutputModeOption();
        }
        finally
        {
            _isSyncingOutputMode = false;
        }

        _isSyncingPetBubble = true;
        try
        {
            PetBubbleThemes.Clear();
            foreach (string key in PetBubbleThemeKeys)
            {
                PetBubbleThemes.Add(new PetBubbleThemeOption(key, GetPetBubbleThemeLabel(key)));
            }
            SyncSelectedPetBubbleThemeOption();
        }
        finally
        {
            _isSyncingPetBubble = false;
        }
    }

    private void SyncSelectedOutputModeOption()
    {
        _isSyncingOutputMode = true;
        try
        {
            OutputModeOption? match = OutputModes.FirstOrDefault(o => o.Mode == SelectedOutputMode) ?? OutputModes.FirstOrDefault();
            SetProperty(ref _selectedOutputModeOption, match, nameof(SelectedOutputModeOption));
        }
        finally
        {
            _isSyncingOutputMode = false;
        }
    }

    private void SyncSelectedPetBubbleThemeOption()
    {
        _isSyncingPetBubble = true;
        try
        {
            PetBubbleThemeOption? match = PetBubbleThemes.FirstOrDefault(
                t => string.Equals(t.Key, _selectedPetBubbleTheme, StringComparison.OrdinalIgnoreCase))
                ?? PetBubbleThemes.FirstOrDefault();
            SetProperty(ref _selectedPetBubbleThemeOption, match, nameof(SelectedPetBubbleThemeOption));
        }
        finally
        {
            _isSyncingPetBubble = false;
        }
    }

    private void FilterDevicesForSelectedMode()
    {
        string? targetKind = SelectedOutputMode == OutputMode.Asio ? "ASIO" : "WASAPI";
        string? preferredId = SelectedOutputDevice?.Id ?? _settings?.Load().OutputDeviceId;

        OutputDevices.Clear();
        foreach (AudioDeviceInfo dev in _allDevices.Where(d => string.Equals(d.Kind, targetKind, StringComparison.OrdinalIgnoreCase)))
        {
            OutputDevices.Add(dev);
        }

        SelectedOutputDevice = OutputDevices.FirstOrDefault(d =>
                !string.IsNullOrWhiteSpace(preferredId) &&
                string.Equals(d.Id, preferredId, StringComparison.OrdinalIgnoreCase))
            ?? OutputDevices.FirstOrDefault(d => d.IsDefault)
            ?? OutputDevices.FirstOrDefault();

        OnPropertyChanged(nameof(HasOutputDevices));
        OnPropertyChanged(nameof(NoOutputDevicesHint));
    }

    private void RefreshCurrentFormatBadge()
    {
        try
        {
            var fmt = _engine.GetAudioFormatDetails();
            CurrentFormatBadgeText = $"{fmt.Codec} · {fmt.SampleRate} Hz · {fmt.BitDepth}-bit · {fmt.Channels}ch · {fmt.OutputEngine}";
        }
        catch
        {
            CurrentFormatBadgeText = $"{GetOutputModeLabel(SelectedOutputMode)} · {BufferMilliseconds} ms";
        }
    }

    private void ResetCheckTextsToIdle()
    {
        if (!_hasCompletedCheckOnce && !IsCheckingLibrary)
        {
            CheckStatusText = Loc.T("尚未扫描（多线程并行检查元数据、内嵌歌词与专辑封面）");
            CheckSummaryText = BuildCheckSummaryStats(0, 0, 0, 0, 0, 0, 0);
        }
    }

    private static string BuildCheckSummaryStats(
        int processed,
        int total,
        int complete,
        int repairedMeta,
        int repairedCover,
        int repairedLyrics,
        int failed)
    {
        int missingOrRepaired = Math.Max(0, processed - complete);
        return $"{Loc.T("进度")}: {processed}/{total} · " +
               $"{Loc.T("完整")}: {complete} · " +
               $"{Loc.T("缺失/待补")}: {missingOrRepaired} · " +
               $"{Loc.T("元数据")}: {repairedMeta} · " +
               $"{Loc.T("封面")}: {repairedCover} · " +
               $"{Loc.T("歌词")}: {repairedLyrics} · " +
               $"{Loc.T("失败")}: {failed}";
    }

    private static string GetOutputModeLabel(OutputMode mode) => mode switch
    {
        OutputMode.SoftwareDecode => Loc.T("软件解码（LibVLC / NAudio）"),
        OutputMode.WasapiShared => Loc.T("WASAPI 共享"),
        OutputMode.WasapiExclusive => Loc.T("WASAPI 独占"),
        OutputMode.Asio => Loc.T("ASIO 设备"),
        _ => mode.ToString()
    };

    private static string GetPetBubbleThemeLabel(string key) => key switch
    {
        "angel" => Loc.T("天使小猫互动（双层蓝框）"),
        "crown" => Loc.T("皇冠小鱼寝（柔蓝圆框）"),
        "ice" => Loc.T("冰雪晶语（漫威晶冰）"),
        "umbrella" => Loc.T("阳伞水母礼帽（圆润蓝边）"),
        _ => Loc.T("经典芙宁娜（深蓝细框）")
    };

    private static string NormalizePetBubbleTheme(string? style)
    {
        if (string.IsNullOrWhiteSpace(style)) return "default";
        string norm = style.Trim().ToLowerInvariant();
        if (norm == "classic") return "default";
        return PetBubbleThemeKeys.Contains(norm) ? norm : "default";
    }

    private void RaiseThemePropertiesChanged()
    {
        OnPropertyChanged(nameof(IsLiquidGlassTheme));
        OnPropertyChanged(nameof(IsWhiteAcrylicTheme));
        OnPropertyChanged(nameof(ActiveThemeBadgeText));
    }

    private void OnCoreLanguageChanged(string _)
    {
        RunOnUiThread(() =>
        {
            if (_disposed) return;
            SyncSelectedLanguageFromCore();
            RebuildLocalizedOptions();
            OnPropertyChanged(nameof(VersionSummaryText));
            OnPropertyChanged(nameof(ActiveThemeBadgeText));
            OnPropertyChanged(nameof(DesktopPetStatusText));
            OnPropertyChanged(nameof(NoOutputDevicesHint));
            RefreshCurrentFormatBadge();
            ResetCheckTextsToIdle();
        });
    }

    private void OnThemeChanged(string _)
    {
        RunOnUiThread(() =>
        {
            if (!_disposed)
            {
                RaiseThemePropertiesChanged();
            }
        });
    }

    private void OnEngineTrackChanged(Track? _)
    {
        RunOnUiThread(() =>
        {
            if (!_disposed)
            {
                RefreshCurrentFormatBadge();
            }
        });
    }

    private void OnEngineStateChanged(PlaybackState _)
    {
        RunOnUiThread(() =>
        {
            if (!_disposed)
            {
                RefreshCurrentFormatBadge();
            }
        });
    }

    private static void RunOnUiThread(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            action();
        }
        else
        {
            Dispatcher.UIThread.Post(action);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        Loc.LanguageChanged -= OnCoreLanguageChanged;
        ThemeService.ThemeChanged -= OnThemeChanged;
        _engine.TrackChanged -= OnEngineTrackChanged;
        _engine.StateChanged -= OnEngineStateChanged;

        try
        {
            _checkCts?.Cancel();
            _checkCts?.Dispose();
        }
        catch
        {
        }
    }
}
