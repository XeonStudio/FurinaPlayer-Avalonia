using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using FurinaPlayer.Audio;
using FurinaPlayer.Audio.Dsp;
using FurinaPlayer.Audio.Output;
using FurinaPlayer.Core.Models;
using FurinaPlayer.Core.Services;
using SkiaSharp;

namespace FurinaPlayer.Avalonia.ViewModels;

public enum NowPlayingThemeMode
{
    Classic,
    AuditionDaw,
    PowerPoint
}

public enum DawSecondaryDialog
{
    None,
    InsightSettings,
    SignalChainDetails,
    AboutDaw
}

public enum PptSecondaryDialog
{
    None,
    Backstage,
    Comments,
    Shortcuts
}

public enum AmSecondaryDialog
{
    None,
    MoreMenu,
    QueueDrawer,
    AudioSpec
}

public sealed class DawTrackRowItem
{
    public string IndexText { get; init; } = "01";
    public Track Track { get; init; } = null!;
    public string Title { get; init; } = string.Empty;
    public string DurationText { get; init; } = "00:00";
    public bool IsCurrent { get; init; }
}

public class LyricDisplayItem : ViewModelBase
{
    private bool _isActive;
    public TimeSpan Time { get; set; }
    public string TimeText => Time.ToString(@"mm\:ss\.ff");
    public string Text { get; set; } = string.Empty;
    public string Subtitle { get; set; } = string.Empty;

    public bool IsActive
    {
        get => _isActive;
        set => SetProperty(ref _isActive, value);
    }
}

public sealed class PptStylePreset : ViewModelBase
{
    private bool _isSelected;

    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string SubtitleHint { get; init; } = string.Empty;
    public string BadgeText { get; init; } = string.Empty;
    public string LayoutHint { get; init; } = string.Empty;
    public IBrush MiniPreviewBrush { get; init; } = Brushes.Black;
    public IBrush SlideBgBrush { get; init; } = Brushes.White;
    public IBrush SlideBorderBrush { get; init; } = Brushes.LightGray;
    public IBrush SlideTitleBrush { get; init; } = Brushes.Black;
    public IBrush SlideSubtitleBrush { get; init; } = Brushes.Gray;
    public IBrush SlideAccentBrush { get; init; } = Brushes.OrangeRed;
    public IBrush SlideLyricBoxBgBrush { get; init; } = Brushes.WhiteSmoke;
    public IBrush SlideBadgeBgBrush { get; init; } = Brushes.MistyRose;
    public IBrush SlideBadgeFgBrush { get; init; } = Brushes.DarkRed;
    public IBrush ArtworkBgBrush { get; init; } = Brushes.AliceBlue;

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

public sealed class PptSlideItem : ViewModelBase
{
    private bool _isCurrent;

    public int SlideNumber { get; init; }
    public Track Track { get; init; } = null!;
    public string Title { get; init; } = string.Empty;
    public string Artist { get; init; } = string.Empty;
    public string DurationText { get; init; } = "00:00";
    public string? CoverPath { get; init; }

    public bool IsCurrent
    {
        get => _isCurrent;
        set => SetProperty(ref _isCurrent, value);
    }
}

public sealed class NowPlayingViewModel : ViewModelBase
{
    private readonly AudioEngine _engine;
    private readonly SettingsService? _settings;
    private readonly LibraryService? _library;
    private readonly LyricService _lyricService = new();
    private readonly DispatcherTimer _updateTimer;
    private CancellationTokenSource? _lyricLoadCts;

    private NowPlayingThemeMode _currentTheme = NowPlayingThemeMode.Classic;
    private ObservableCollection<LyricDisplayItem> _lyrics = new();
    private bool _hasLyrics;
    private int _activeLyricIndex = -1;
    private string _activeLyricText = "纯音乐，请欣赏";
    private string _activeLyricSubtitle = string.Empty;
    private int _totalLyricChars;
    private string _lyricSourceLabel = "LRC · 逐行同步";
    private string _speedLabel = "1.0x";

    // Audition DAW & Insight 2 Metrics
    private string _dawTimecode = "00:00.000";
    private float _momentaryLufs = -70.0f;
    private float _shortTermLufs = -70.0f;
    private float _integratedLufs = -70.0f;
    private float _loudnessRange = 0.0f;
    private float _correlation = 1.0f;
    private float _truePeakDb = -70.0f;
    private string _codecInfo = "READY / 24bit / 2ch";
    private string _sampleRateInfo = "48.0 kHz (Native)";
    private string _outputDeviceInfo = "NAudio WASAPI · Default";
    private string _dspActiveSummary = "直通模式 (Bit-Perfect Bypass)";

    private Track? _lastTelemetryTrack;
    private int _lastQueueCount = -1;
    private int _lastQueueIndex = -1;

    // PowerPoint Theme Metrics & Office Ribbon State
    private string _pptSlideInfo = "幻灯片 0 共 0 张";
    private string _pptWordInfo = "歌词: 纯音乐 / 无歌词";
    private string _pptMemoNote = "单击此处添加演示文档备注 (当前曲目信息与备忘录)";
    private PptStylePreset _selectedPptStyle;
    private string _pptRibbonTab = "home";
    private string _pptSearchQuery = string.Empty;
    private bool _pptAutoSaveEnabled = true;
    private bool _pptIsDarkWorkspace;
    private double _pptCoverOpacityPercent = 20.0;
    private double _pptBgBlurPx = 16.0;
    private bool _pptStageModeEnabled = true;
    private double _pptZoomPercent = 90.0;
    private double _pptLyricFontSize = 24.0;
    private string _selectedPptFontFamilyName = "Microsoft YaHei UI";
    private bool _pptLyricBold;
    private bool _pptLyricItalic;
    private bool _pptLyricUnderline;
    private bool _pptLyricShadowEnabled = true;
    private string _pptLyricAlign = "center";
    private string _selectedPptLineHeightOption = "1.5 倍行距";
    private bool _pptShowTranslation = true;
    private string _pptLyricActiveColorHex = "#FFFFFF";
    private string _pptLyricTextColorHex = "#99FFFFFF";
    private string _selectedPptVinylSpeed = "45 RPM (标准)";
    private bool _pptSlideshowActive;
    private bool _showPptSidebar = true;
    private bool _showPptNotes = true;
    private string _pptCommentText = "PowerPoint 演示批注：可在播放过程中记录舞台灯光、混音或歌词提示。";
    private string _pptRemainingText = "-00:00";
    private PptSecondaryDialog _activePptDialog = PptSecondaryDialog.None;
    private string _pptBackstageTab = "info";

    // Apple Music Classic Mode State
    private bool _currentTrackIsFavorite;
    private bool _isShuffleActive;
    private bool _isRepeatActive;
    private string _repeatModeBadgeText = string.Empty;
    private double _amLyricFontSize = 24.0;
    private bool _amCenterAlignLyrics = true;
    private bool _amShowTranslation = true;
    private bool _amFluidMotionEnabled = true;
    private double _amFluidDimPercent = 18.0;
    private AmSecondaryDialog _activeAmDialog = AmSecondaryDialog.None;

    // Audition DAW Extended State & Telemetry
    private string _dawListTab = "tracks";
    private string _dawTrackCountText = "0 首";
    private string _dawConnectionStatusText = "实时连接 · 协议 v1 · 就绪";
    private string _dawDurationSummaryText = "总时长 00:00.000 · -00:00.000";
    private double _dawTrackProgress;
    private double _dawTrackDurationSeconds = 120.0;
    private string? _dawActiveFilePath;
    private string _dawActiveTitle = "暂无正在播放曲目";
    private string _dawActiveArtist = "Furina Player";
    private string _dawActiveAlbum = "等待播放音频";
    private string? _dawActiveCoverPath;
    private string _dawActiveDurationText = "00:00";
    private string _dawFormatShortText = "FLAC / 44 kHz / 16bit";

    private string _dawChainBadgeTitle = "就绪";
    private string _dawChainBadgeDetail = "FLAC / 1411 kbps -> 44 kHz -> 44 kHz";
    private string _dawPropOutput = "系统默认音频设备";
    private string _dawPropMode = "WasapiShared";
    private string _dawPropSampleRate = "44 kHz";
    private string _dawPropQuality = "FLAC / 16 bit / 44 kHz / Stereo";
    private string _dawPropChain = "直通模式 -> 真实直出";
    private string _dawPropEq = "未启用";
    private string _dawPropResampler = "未重采样";
    private string _dawPropBypass = "标准混合";
    private string _dawPropDirectRead = "直读模式";
    private string _dawPropBuffer = "balanced / req 200ms / open 200ms";

    private double _dawZoomFactor = 1.0;
    private bool _dawEnvelopeFineMode;
    private bool _dawUseDbScale;
    private bool _showDawLeftSidebar = true;
    private bool _showDawWaveform = true;
    private bool _showDawSpectrogram = true;
    private bool _showDawInsight = true;
    private bool _showDawLyrics = true;

    private float _insightPeakDb = -70.0f;
    private float _insightRmsDb = -70.0f;
    private double _insightPeakPercent;
    private double _insightRmsPercent;
    private float _leftPeakDb = -90.0f;
    private float _rightPeakDb = -90.0f;
    private float _leftRmsDb = -90.0f;
    private float _rightRmsDb = -90.0f;
    private float _leftPeakHoldDb = -90.0f;
    private float _rightPeakHoldDb = -90.0f;
    private double _leftPeakPercent;
    private double _rightPeakPercent;
    private double _leftRmsPercent;
    private double _rightRmsPercent;
    private bool _leftClipped;
    private bool _rightClipped;
    private bool _isIntegratedOverTarget;
    private bool _isShortTermOverTarget;
    private bool _isMomentaryOverTarget;
    private bool _isTruePeakOverTarget;
    private string _insightSoundFieldMode = "PolarSample";
    private string _insightSpectrumMode = "Curve";
    private bool _insightSpectrumPeakHold = true;
    private bool _insightSpectrumTiltEnabled = true;
    private double _insightTargetLufs = -14.0;
    private string _insightTargetLabel = "Streaming (-14 LUFS)";
    private DawSecondaryDialog _activeDawDialog = DawSecondaryDialog.None;

    public MiniPlayerViewModel MiniPlayerVm { get; }

    public ObservableCollection<PptStylePreset> PptStylePresets { get; } = new();
    public ObservableCollection<PptSlideItem> QueueTracks { get; } = new();
    public ObservableCollection<PptSlideItem> PptVisibleSlides { get; } = new();
    public ObservableCollection<DawTrackRowItem> DawVisibleTracks { get; } = new();
    public ObservableCollection<string> PptAvailableFonts { get; } = new();
    public double[] PptFontSizeOptions { get; } = new double[] { 14, 16, 18, 20, 22, 24, 28, 32, 36 };
    public string[] PptLineHeightOptions { get; } = new[] { "1.2 倍行距", "1.4 倍行距", "1.5 倍行距", "1.8 倍行距", "2.0 双倍行距" };
    public string[] PptVinylSpeedOptions { get; } = new[] { "33 RPM (沉浸)", "45 RPM (标准)", "78 RPM (轻快)", "暂停旋转" };

    public NowPlayingThemeMode CurrentTheme
    {
        get => _currentTheme;
        set
        {
            if (SetProperty(ref _currentTheme, value))
            {
                OnPropertyChanged(nameof(IsClassicActive));
                OnPropertyChanged(nameof(IsAuditionActive));
                OnPropertyChanged(nameof(IsPowerPointActive));
                OnPropertyChanged(nameof(ThemeButtonLabel));
            }
        }
    }

    public bool IsClassicActive => CurrentTheme == NowPlayingThemeMode.Classic;
    public bool IsAuditionActive => CurrentTheme == NowPlayingThemeMode.AuditionDaw;
    public bool IsPowerPointActive => CurrentTheme == NowPlayingThemeMode.PowerPoint;

    public string ThemeButtonLabel => CurrentTheme switch
    {
        NowPlayingThemeMode.Classic => "Apple Music 歌词",
        NowPlayingThemeMode.AuditionDaw => "Audition DAW 模式",
        NowPlayingThemeMode.PowerPoint => "PowerPoint 主题",
        _ => "切换主题"
    };

    public ObservableCollection<LyricDisplayItem> Lyrics
    {
        get => _lyrics;
        private set => SetProperty(ref _lyrics, value);
    }

    public bool HasLyrics
    {
        get => _hasLyrics;
        private set => SetProperty(ref _hasLyrics, value);
    }

    public int ActiveLyricIndex
    {
        get => _activeLyricIndex;
        private set => SetProperty(ref _activeLyricIndex, value);
    }

    public string ActiveLyricText
    {
        get => _activeLyricText;
        private set => SetProperty(ref _activeLyricText, value);
    }

    public string ActiveLyricSubtitle
    {
        get => _activeLyricSubtitle;
        private set => SetProperty(ref _activeLyricSubtitle, value);
    }

    public string LyricSourceLabel
    {
        get => _lyricSourceLabel;
        private set => SetProperty(ref _lyricSourceLabel, value);
    }

    public string SpeedLabel
    {
        get => _speedLabel;
        private set => SetProperty(ref _speedLabel, value);
    }

    // DAW Insight 2 Pro properties
    public string DawTimecode
    {
        get => _dawTimecode;
        private set => SetProperty(ref _dawTimecode, value);
    }

    public float MomentaryLufs
    {
        get => _momentaryLufs;
        private set => SetProperty(ref _momentaryLufs, value);
    }

    public float ShortTermLufs
    {
        get => _shortTermLufs;
        private set => SetProperty(ref _shortTermLufs, value);
    }

    public float IntegratedLufs
    {
        get => _integratedLufs;
        private set => SetProperty(ref _integratedLufs, value);
    }

    public float LoudnessRange
    {
        get => _loudnessRange;
        private set => SetProperty(ref _loudnessRange, value);
    }

    public float Correlation
    {
        get => _correlation;
        private set => SetProperty(ref _correlation, value);
    }

    public float TruePeakDb
    {
        get => _truePeakDb;
        private set => SetProperty(ref _truePeakDb, value);
    }

    public string CodecInfo
    {
        get => _codecInfo;
        private set => SetProperty(ref _codecInfo, value);
    }

    public string SampleRateInfo
    {
        get => _sampleRateInfo;
        private set => SetProperty(ref _sampleRateInfo, value);
    }

    public string OutputDeviceInfo
    {
        get => _outputDeviceInfo;
        private set => SetProperty(ref _outputDeviceInfo, value);
    }

    public string DspActiveSummary
    {
        get => _dspActiveSummary;
        private set => SetProperty(ref _dspActiveSummary, value);
    }

    public string PptSlideInfo
    {
        get => _pptSlideInfo;
        private set => SetProperty(ref _pptSlideInfo, value);
    }

    public string PptWordInfo
    {
        get => _pptWordInfo;
        private set => SetProperty(ref _pptWordInfo, value);
    }

    public string PptMemoNote
    {
        get => _pptMemoNote;
        set => SetProperty(ref _pptMemoNote, value);
    }

    public PptStylePreset SelectedPptStyle
    {
        get => _selectedPptStyle;
        set
        {
            if (value != null && SetProperty(ref _selectedPptStyle, value))
            {
                foreach (var preset in PptStylePresets)
                {
                    preset.IsSelected = ReferenceEquals(preset, value);
                }
                OnPropertyChanged(nameof(IsPptAppleMusicSelected));
            }
        }
    }

    public bool IsPptAppleMusicSelected => string.Equals(SelectedPptStyle?.Id, "applemusic", StringComparison.Ordinal);

    public string PptRibbonTab
    {
        get => _pptRibbonTab;
        set
        {
            if (SetProperty(ref _pptRibbonTab, value))
            {
                OnPropertyChanged(nameof(IsPptTabHome));
                OnPropertyChanged(nameof(IsPptTabDesign));
                OnPropertyChanged(nameof(IsPptTabEdit));
                OnPropertyChanged(nameof(IsPptTabMultitrack));
                OnPropertyChanged(nameof(IsPptTabClip));
                OnPropertyChanged(nameof(IsPptTabEffects));
                OnPropertyChanged(nameof(IsPptTabZoom));
                OnPropertyChanged(nameof(IsPptTabTransport));
                OnPropertyChanged(nameof(IsPptTabWindow));
                OnPropertyChanged(nameof(IsPptTabHelp));
            }
        }
    }

    public bool IsPptTabHome => string.Equals(PptRibbonTab, "home", StringComparison.Ordinal);
    public bool IsPptTabDesign => string.Equals(PptRibbonTab, "design", StringComparison.Ordinal);
    public bool IsPptTabEdit => string.Equals(PptRibbonTab, "edit", StringComparison.Ordinal);
    public bool IsPptTabMultitrack => string.Equals(PptRibbonTab, "multitrack", StringComparison.Ordinal);
    public bool IsPptTabClip => string.Equals(PptRibbonTab, "clip", StringComparison.Ordinal);
    public bool IsPptTabEffects => string.Equals(PptRibbonTab, "effects", StringComparison.Ordinal);
    public bool IsPptTabZoom => string.Equals(PptRibbonTab, "zoom", StringComparison.Ordinal);
    public bool IsPptTabTransport => string.Equals(PptRibbonTab, "transport", StringComparison.Ordinal);
    public bool IsPptTabWindow => string.Equals(PptRibbonTab, "window", StringComparison.Ordinal);
    public bool IsPptTabHelp => string.Equals(PptRibbonTab, "help", StringComparison.Ordinal);

    public string PptSearchQuery
    {
        get => _pptSearchQuery;
        set
        {
            if (SetProperty(ref _pptSearchQuery, value))
            {
                RebuildPptVisibleSlides();
            }
        }
    }

    public bool PptAutoSaveEnabled
    {
        get => _pptAutoSaveEnabled;
        set => SetProperty(ref _pptAutoSaveEnabled, value);
    }

    public bool PptIsDarkWorkspace
    {
        get => _pptIsDarkWorkspace;
        set
        {
            if (SetProperty(ref _pptIsDarkWorkspace, value))
            {
                OnPropertyChanged(nameof(PptThemeToggleLabel));
                OnPropertyChanged(nameof(PptTitleBarBg));
                OnPropertyChanged(nameof(PptRibbonTabBarBg));
                OnPropertyChanged(nameof(PptRibbonPanelBg));
                OnPropertyChanged(nameof(PptRibbonBorderBrush));
                OnPropertyChanged(nameof(PptSidebarBg));
                OnPropertyChanged(nameof(PptWorkspaceBg));
                OnPropertyChanged(nameof(PptSurfaceFg));
                OnPropertyChanged(nameof(PptMutedFg));
                OnPropertyChanged(nameof(PptFooterBg));
                OnPropertyChanged(nameof(PptStatusBarBg));
            }
        }
    }

    public string PptThemeToggleLabel => PptIsDarkWorkspace ? "暗黑模式" : "明亮模式";
    public IBrush PptTitleBarBg => new SolidColorBrush(Color.Parse(PptIsDarkWorkspace ? "#1F1F1F" : "#B7472A"));
    public IBrush PptRibbonTabBarBg => new SolidColorBrush(Color.Parse(PptIsDarkWorkspace ? "#252526" : "#F3F2F1"));
    public IBrush PptRibbonPanelBg => new SolidColorBrush(Color.Parse(PptIsDarkWorkspace ? "#2D2D30" : "#FFFFFF"));
    public IBrush PptRibbonBorderBrush => new SolidColorBrush(Color.Parse(PptIsDarkWorkspace ? "#3E3E42" : "#E1DFDD"));
    public IBrush PptSidebarBg => new SolidColorBrush(Color.Parse(PptIsDarkWorkspace ? "#202022" : "#F3F2F1"));
    public IBrush PptWorkspaceBg => new SolidColorBrush(Color.Parse(PptIsDarkWorkspace ? "#18181B" : "#E6E6E6"));
    public IBrush PptSurfaceFg => new SolidColorBrush(Color.Parse(PptIsDarkWorkspace ? "#F3F2F1" : "#242424"));
    public IBrush PptMutedFg => new SolidColorBrush(Color.Parse(PptIsDarkWorkspace ? "#A1A1AA" : "#605E5C"));
    public IBrush PptFooterBg => new SolidColorBrush(Color.Parse(PptIsDarkWorkspace ? "#252526" : "#FFFFFF"));
    public IBrush PptStatusBarBg => new SolidColorBrush(Color.Parse(PptIsDarkWorkspace ? "#1E1E1E" : "#F3F2F1"));

    public double PptCoverOpacityPercent
    {
        get => _pptCoverOpacityPercent;
        set
        {
            double clamped = Math.Clamp(value, 0.0, 100.0);
            if (SetProperty(ref _pptCoverOpacityPercent, clamped))
            {
                OnPropertyChanged(nameof(PptCoverOpacity));
                OnPropertyChanged(nameof(PptCoverOpacityText));
            }
        }
    }

    public double PptCoverOpacity => Math.Clamp(PptCoverOpacityPercent / 100.0, 0.0, 1.0);
    public string PptCoverOpacityText => $"{(int)Math.Round(PptCoverOpacityPercent)}%";

    public double PptBgBlurPx
    {
        get => _pptBgBlurPx;
        set
        {
            double clamped = Math.Clamp(value, 0.0, 32.0);
            if (SetProperty(ref _pptBgBlurPx, clamped))
            {
                OnPropertyChanged(nameof(PptBgBlurText));
            }
        }
    }

    public string PptBgBlurText => $"{(int)Math.Round(PptBgBlurPx)}px";

    public bool PptStageModeEnabled
    {
        get => _pptStageModeEnabled;
        set => SetProperty(ref _pptStageModeEnabled, value);
    }

    public double PptZoomPercent
    {
        get => _pptZoomPercent;
        set
        {
            double clamped = Math.Clamp(value, 50.0, 150.0);
            if (SetProperty(ref _pptZoomPercent, clamped))
            {
                OnPropertyChanged(nameof(PptZoomText));
                OnPropertyChanged(nameof(PptSlideWidth));
                OnPropertyChanged(nameof(PptSlideHeight));
            }
        }
    }

    public string PptZoomText => $"{(int)Math.Round(PptZoomPercent)}%";
    public double PptSlideWidth => Math.Round(960.0 * PptZoomPercent / 100.0);
    public double PptSlideHeight => Math.Round(540.0 * PptZoomPercent / 100.0);

    public double PptLyricFontSize
    {
        get => _pptLyricFontSize;
        set
        {
            double clamped = Math.Clamp(value, 14.0, 36.0);
            if (SetProperty(ref _pptLyricFontSize, clamped))
            {
                OnPropertyChanged(nameof(PptLyricFontSizeText));
                OnPropertyChanged(nameof(PptLyricLineHeight));
            }
        }
    }

    public string PptLyricFontSizeText => $"{(int)Math.Round(PptLyricFontSize)} pt";

    public string SelectedPptFontFamilyName
    {
        get => _selectedPptFontFamilyName;
        set
        {
            if (!string.IsNullOrWhiteSpace(value) && SetProperty(ref _selectedPptFontFamilyName, value))
            {
                OnPropertyChanged(nameof(PptLyricFontFamily));
            }
        }
    }

    public FontFamily PptLyricFontFamily => new(SelectedPptFontFamilyName);

    public bool PptLyricBold
    {
        get => _pptLyricBold;
        set
        {
            if (SetProperty(ref _pptLyricBold, value))
            {
                OnPropertyChanged(nameof(PptLyricFontWeight));
            }
        }
    }

    public FontWeight PptLyricFontWeight => PptLyricBold ? FontWeight.Bold : FontWeight.SemiBold;

    public bool PptLyricItalic
    {
        get => _pptLyricItalic;
        set
        {
            if (SetProperty(ref _pptLyricItalic, value))
            {
                OnPropertyChanged(nameof(PptLyricFontStyle));
            }
        }
    }

    public FontStyle PptLyricFontStyle => PptLyricItalic ? FontStyle.Italic : FontStyle.Normal;

    public bool PptLyricUnderline
    {
        get => _pptLyricUnderline;
        set
        {
            if (SetProperty(ref _pptLyricUnderline, value))
            {
                OnPropertyChanged(nameof(PptLyricDecorations));
            }
        }
    }

    public TextDecorationCollection? PptLyricDecorations => PptLyricUnderline ? TextDecorations.Underline : null;

    public bool PptLyricShadowEnabled
    {
        get => _pptLyricShadowEnabled;
        set => SetProperty(ref _pptLyricShadowEnabled, value);
    }

    public string PptLyricAlign
    {
        get => _pptLyricAlign;
        set
        {
            if (SetProperty(ref _pptLyricAlign, value))
            {
                OnPropertyChanged(nameof(IsPptAlignLeft));
                OnPropertyChanged(nameof(IsPptAlignCenter));
                OnPropertyChanged(nameof(IsPptAlignRight));
                OnPropertyChanged(nameof(PptLyricTextAlignment));
            }
        }
    }

    public bool IsPptAlignLeft => string.Equals(PptLyricAlign, "left", StringComparison.Ordinal);
    public bool IsPptAlignCenter => string.Equals(PptLyricAlign, "center", StringComparison.Ordinal);
    public bool IsPptAlignRight => string.Equals(PptLyricAlign, "right", StringComparison.Ordinal);

    public TextAlignment PptLyricTextAlignment => PptLyricAlign switch
    {
        "left" => TextAlignment.Left,
        "right" => TextAlignment.Right,
        _ => TextAlignment.Center
    };

    public string SelectedPptLineHeightOption
    {
        get => _selectedPptLineHeightOption;
        set
        {
            if (!string.IsNullOrWhiteSpace(value) && SetProperty(ref _selectedPptLineHeightOption, value))
            {
                OnPropertyChanged(nameof(PptLyricLineHeight));
            }
        }
    }

    public double PptLyricLineHeight
    {
        get
        {
            double mult = SelectedPptLineHeightOption switch
            {
                string s when s.StartsWith("1.2", StringComparison.Ordinal) => 1.2,
                string s when s.StartsWith("1.4", StringComparison.Ordinal) => 1.4,
                string s when s.StartsWith("1.8", StringComparison.Ordinal) => 1.8,
                string s when s.StartsWith("2.0", StringComparison.Ordinal) => 2.0,
                _ => 1.5
            };
            return Math.Round(PptLyricFontSize * mult, 1);
        }
    }

    public bool PptShowTranslation { get => _pptShowTranslation; set => SetProperty(ref _pptShowTranslation, value); }

    public string PptLyricActiveColorHex
    {
        get => _pptLyricActiveColorHex;
        set
        {
            if (!string.IsNullOrWhiteSpace(value) && SetProperty(ref _pptLyricActiveColorHex, value))
            {
                OnPropertyChanged(nameof(PptLyricActiveBrush));
            }
        }
    }

    public IBrush PptLyricActiveBrush => new SolidColorBrush(Color.Parse(PptLyricActiveColorHex));

    public string PptLyricTextColorHex
    {
        get => _pptLyricTextColorHex;
        set
        {
            if (!string.IsNullOrWhiteSpace(value) && SetProperty(ref _pptLyricTextColorHex, value))
            {
                OnPropertyChanged(nameof(PptLyricTextBrush));
            }
        }
    }

    public IBrush PptLyricTextBrush => new SolidColorBrush(Color.Parse(PptLyricTextColorHex));

    public string SelectedPptVinylSpeed { get => _selectedPptVinylSpeed; set => SetProperty(ref _selectedPptVinylSpeed, value); }

    public bool PptSlideshowActive
    {
        get => _pptSlideshowActive;
        set
        {
            if (SetProperty(ref _pptSlideshowActive, value))
            {
                OnPropertyChanged(nameof(ShowPptSidebarEffective));
                OnPropertyChanged(nameof(ShowPptNotesEffective));
            }
        }
    }

    public bool ShowPptSidebar
    {
        get => _showPptSidebar;
        set
        {
            if (SetProperty(ref _showPptSidebar, value))
            {
                OnPropertyChanged(nameof(ShowPptSidebarEffective));
            }
        }
    }

    public bool ShowPptNotes
    {
        get => _showPptNotes;
        set
        {
            if (SetProperty(ref _showPptNotes, value))
            {
                OnPropertyChanged(nameof(ShowPptNotesEffective));
            }
        }
    }

    public bool ShowPptSidebarEffective => ShowPptSidebar && !PptSlideshowActive;
    public bool ShowPptNotesEffective => ShowPptNotes && !PptSlideshowActive;

    public string PptWindowTitle => $"{DawActiveTitle} - PowerPoint";
    public string PptSlideCountBadge => $"{PptVisibleSlides.Count} 张";
    public string PptTrackMemoSummary => $"{DawActiveTitle} · {DawActiveArtist} ({DawActiveAlbum})";
    public string PptCommentText { get => _pptCommentText; set => SetProperty(ref _pptCommentText, value); }
    public string PptRemainingText { get => _pptRemainingText; private set => SetProperty(ref _pptRemainingText, value); }

    public PptSecondaryDialog ActivePptDialog
    {
        get => _activePptDialog;
        private set
        {
            if (SetProperty(ref _activePptDialog, value))
            {
                OnPropertyChanged(nameof(IsPptDialogOpen));
                OnPropertyChanged(nameof(IsPptBackstageOpen));
                OnPropertyChanged(nameof(IsPptCommentsOpen));
                OnPropertyChanged(nameof(IsPptShortcutsOpen));
            }
        }
    }

    public string PptBackstageTab
    {
        get => _pptBackstageTab;
        private set
        {
            if (SetProperty(ref _pptBackstageTab, value))
            {
                OnPropertyChanged(nameof(IsPptBackstageInfo));
                OnPropertyChanged(nameof(IsPptBackstagePlaylists));
                OnPropertyChanged(nameof(IsPptBackstageOptions));
                OnPropertyChanged(nameof(IsPptBackstageAbout));
            }
        }
    }

    public bool IsPptDialogOpen => ActivePptDialog != PptSecondaryDialog.None;
    public bool IsPptBackstageOpen => ActivePptDialog == PptSecondaryDialog.Backstage;
    public bool IsPptCommentsOpen => ActivePptDialog == PptSecondaryDialog.Comments;
    public bool IsPptShortcutsOpen => ActivePptDialog == PptSecondaryDialog.Shortcuts;
    public bool IsPptBackstageInfo => string.Equals(PptBackstageTab, "info", StringComparison.Ordinal);
    public bool IsPptBackstagePlaylists => string.Equals(PptBackstageTab, "playlists", StringComparison.Ordinal);
    public bool IsPptBackstageOptions => string.Equals(PptBackstageTab, "options", StringComparison.Ordinal);
    public bool IsPptBackstageAbout => string.Equals(PptBackstageTab, "about", StringComparison.Ordinal);

    // Apple Music Classic Mode Properties
    public bool CurrentTrackIsFavorite
    {
        get => _currentTrackIsFavorite;
        private set => SetProperty(ref _currentTrackIsFavorite, value);
    }

    public bool IsShuffleActive
    {
        get => _isShuffleActive;
        private set => SetProperty(ref _isShuffleActive, value);
    }

    public bool IsRepeatActive
    {
        get => _isRepeatActive;
        private set => SetProperty(ref _isRepeatActive, value);
    }

    public string RepeatModeBadgeText
    {
        get => _repeatModeBadgeText;
        private set => SetProperty(ref _repeatModeBadgeText, value);
    }

    public double AmLyricFontSize
    {
        get => _amLyricFontSize;
        set
        {
            double clamped = Math.Clamp(value, 16.0, 34.0);
            if (SetProperty(ref _amLyricFontSize, clamped))
            {
                OnPropertyChanged(nameof(AmActiveLyricFontSize));
                OnPropertyChanged(nameof(AmLyricFontSizeText));
            }
        }
    }

    public double AmActiveLyricFontSize => AmLyricFontSize + 6.0;
    public string AmLyricFontSizeText => $"{(int)Math.Round(AmLyricFontSize)}pt";

    public bool AmCenterAlignLyrics
    {
        get => _amCenterAlignLyrics;
        set
        {
            if (SetProperty(ref _amCenterAlignLyrics, value))
            {
                OnPropertyChanged(nameof(AmLyricTextAlignment));
                OnPropertyChanged(nameof(AmLyricHorizontalAlignment));
                OnPropertyChanged(nameof(AmAlignLabel));
            }
        }
    }

    public TextAlignment AmLyricTextAlignment => AmCenterAlignLyrics ? TextAlignment.Center : TextAlignment.Left;
    public HorizontalAlignment AmLyricHorizontalAlignment => AmCenterAlignLyrics ? HorizontalAlignment.Center : HorizontalAlignment.Left;
    public string AmAlignLabel => AmCenterAlignLyrics ? "居中对齐" : "左对齐";

    public bool AmShowTranslation
    {
        get => _amShowTranslation;
        set => SetProperty(ref _amShowTranslation, value);
    }

    public bool AmFluidMotionEnabled
    {
        get => _amFluidMotionEnabled;
        set => SetProperty(ref _amFluidMotionEnabled, value);
    }

    public double AmFluidDimPercent
    {
        get => _amFluidDimPercent;
        set
        {
            double clamped = Math.Clamp(value, 0.0, 60.0);
            if (SetProperty(ref _amFluidDimPercent, clamped))
            {
                OnPropertyChanged(nameof(AmFluidDimOpacity));
                OnPropertyChanged(nameof(AmFluidDimText));
            }
        }
    }

    public double AmFluidDimOpacity => Math.Clamp(AmFluidDimPercent / 100.0, 0.0, 0.65);
    public string AmFluidDimText => $"{(int)Math.Round(AmFluidDimPercent)}%";

    public AmSecondaryDialog ActiveAmDialog
    {
        get => _activeAmDialog;
        private set
        {
            if (SetProperty(ref _activeAmDialog, value))
            {
                OnPropertyChanged(nameof(IsAmDialogOpen));
                OnPropertyChanged(nameof(IsAmMoreMenuOpen));
                OnPropertyChanged(nameof(IsAmQueueDrawerOpen));
                OnPropertyChanged(nameof(IsAmAudioSpecOpen));
            }
        }
    }

    public bool IsAmDialogOpen => ActiveAmDialog != AmSecondaryDialog.None;
    public bool IsAmMoreMenuOpen => ActiveAmDialog == AmSecondaryDialog.MoreMenu;
    public bool IsAmQueueDrawerOpen => ActiveAmDialog == AmSecondaryDialog.QueueDrawer;
    public bool IsAmAudioSpecOpen => ActiveAmDialog == AmSecondaryDialog.AudioSpec;

    public string AmArtistAlbumLine => string.IsNullOrWhiteSpace(DawActiveAlbum) || DawActiveAlbum == "等待播放音频"
        ? DawActiveArtist
        : $"{DawActiveArtist} — {DawActiveAlbum}";

    public NowPlayingViewModel(AudioEngine engine, SettingsService? settings, MiniPlayerViewModel miniPlayerVm, LibraryService? library = null)
    {
        _engine = engine;
        _settings = settings;
        _library = library;
        MiniPlayerVm = miniPlayerVm;

        InitPptStylePresets();
        InitPptAvailableFonts();
        _selectedPptStyle = PptStylePresets.FirstOrDefault(p => p.Id == "applemusic") ?? PptStylePresets[0];
        _selectedPptStyle.IsSelected = true;

        _speedLabel = FormatSpeed(_engine.Speed);

        _engine.TrackChanged += OnTrackChanged;

        SyncQueueTracks();
        RefreshAudioChainDetails();
        _ = LoadTrackLyricsAsync(_engine.CurrentTrack);
        _ = LoadDawTracksAsync();

        _updateTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(50)
        };
        _updateTimer.Tick += OnUpdateTick;
        _updateTimer.Start();
    }

    public string DawListTab
    {
        get => _dawListTab;
        private set
        {
            if (SetProperty(ref _dawListTab, value))
            {
                OnPropertyChanged(nameof(IsDawTracksTabActive));
                OnPropertyChanged(nameof(IsDawHistoryTabActive));
            }
        }
    }

    public bool IsDawTracksTabActive => string.Equals(DawListTab, "tracks", StringComparison.Ordinal);
    public bool IsDawHistoryTabActive => string.Equals(DawListTab, "history", StringComparison.Ordinal);

    public string DawTrackCountText { get => _dawTrackCountText; private set => SetProperty(ref _dawTrackCountText, value); }
    public string DawConnectionStatusText { get => _dawConnectionStatusText; private set => SetProperty(ref _dawConnectionStatusText, value); }
    public string DawDurationSummaryText { get => _dawDurationSummaryText; private set => SetProperty(ref _dawDurationSummaryText, value); }
    public double DawTrackProgress { get => _dawTrackProgress; private set => SetProperty(ref _dawTrackProgress, value); }
    public double DawTrackDurationSeconds { get => _dawTrackDurationSeconds; private set => SetProperty(ref _dawTrackDurationSeconds, value); }
    public string? DawActiveFilePath { get => _dawActiveFilePath; private set => SetProperty(ref _dawActiveFilePath, value); }
    public string DawActiveTitle { get => _dawActiveTitle; private set => SetProperty(ref _dawActiveTitle, value); }
    public string DawActiveArtist { get => _dawActiveArtist; private set => SetProperty(ref _dawActiveArtist, value); }
    public string DawActiveAlbum { get => _dawActiveAlbum; private set => SetProperty(ref _dawActiveAlbum, value); }
    public string? DawActiveCoverPath { get => _dawActiveCoverPath; private set => SetProperty(ref _dawActiveCoverPath, value); }
    public string DawActiveDurationText { get => _dawActiveDurationText; private set => SetProperty(ref _dawActiveDurationText, value); }
    public string DawFormatShortText { get => _dawFormatShortText; private set => SetProperty(ref _dawFormatShortText, value); }

    public string DawChainBadgeTitle { get => _dawChainBadgeTitle; private set => SetProperty(ref _dawChainBadgeTitle, value); }
    public string DawChainBadgeDetail { get => _dawChainBadgeDetail; private set => SetProperty(ref _dawChainBadgeDetail, value); }
    public string DawPropOutput { get => _dawPropOutput; private set => SetProperty(ref _dawPropOutput, value); }
    public string DawPropMode { get => _dawPropMode; private set => SetProperty(ref _dawPropMode, value); }
    public string DawPropSampleRate { get => _dawPropSampleRate; private set => SetProperty(ref _dawPropSampleRate, value); }
    public string DawPropQuality { get => _dawPropQuality; private set => SetProperty(ref _dawPropQuality, value); }
    public string DawPropChain { get => _dawPropChain; private set => SetProperty(ref _dawPropChain, value); }
    public string DawPropEq { get => _dawPropEq; private set => SetProperty(ref _dawPropEq, value); }
    public string DawPropResampler { get => _dawPropResampler; private set => SetProperty(ref _dawPropResampler, value); }
    public string DawPropBypass { get => _dawPropBypass; private set => SetProperty(ref _dawPropBypass, value); }
    public string DawPropDirectRead { get => _dawPropDirectRead; private set => SetProperty(ref _dawPropDirectRead, value); }
    public string DawPropBuffer { get => _dawPropBuffer; private set => SetProperty(ref _dawPropBuffer, value); }

    public double DawZoomFactor
    {
        get => _dawZoomFactor;
        private set
        {
            if (SetProperty(ref _dawZoomFactor, value))
            {
                OnPropertyChanged(nameof(DawZoomLabel));
            }
        }
    }

    public string DawZoomLabel => $"包络 {(int)Math.Round(DawZoomFactor * 100)}%";
    public bool DawEnvelopeFineMode { get => _dawEnvelopeFineMode; set => SetProperty(ref _dawEnvelopeFineMode, value); }
    public bool DawUseDbScale
    {
        get => _dawUseDbScale;
        set
        {
            if (SetProperty(ref _dawUseDbScale, value))
            {
                OnPropertyChanged(nameof(DawWaveScaleLabel));
            }
        }
    }
    public string DawWaveScaleLabel => DawUseDbScale ? "dB" : "线性";
    public bool ShowDawLeftSidebar { get => _showDawLeftSidebar; set => SetProperty(ref _showDawLeftSidebar, value); }
    public bool ShowDawWaveform { get => _showDawWaveform; set => SetProperty(ref _showDawWaveform, value); }
    public bool ShowDawSpectrogram { get => _showDawSpectrogram; set => SetProperty(ref _showDawSpectrogram, value); }
    public bool ShowDawInsight { get => _showDawInsight; set => SetProperty(ref _showDawInsight, value); }
    public bool ShowDawLyrics { get => _showDawLyrics; set => SetProperty(ref _showDawLyrics, value); }

    public float InsightPeakDb { get => _insightPeakDb; private set => SetProperty(ref _insightPeakDb, value); }
    public float InsightRmsDb { get => _insightRmsDb; private set => SetProperty(ref _insightRmsDb, value); }
    public double InsightPeakPercent { get => _insightPeakPercent; private set => SetProperty(ref _insightPeakPercent, value); }
    public double InsightRmsPercent { get => _insightRmsPercent; private set => SetProperty(ref _insightRmsPercent, value); }

    public float LeftPeakDb { get => _leftPeakDb; private set => SetProperty(ref _leftPeakDb, value); }
    public float RightPeakDb { get => _rightPeakDb; private set => SetProperty(ref _rightPeakDb, value); }
    public float LeftRmsDb { get => _leftRmsDb; private set => SetProperty(ref _leftRmsDb, value); }
    public float RightRmsDb { get => _rightRmsDb; private set => SetProperty(ref _rightRmsDb, value); }
    public float LeftPeakHoldDb { get => _leftPeakHoldDb; private set => SetProperty(ref _leftPeakHoldDb, value); }
    public float RightPeakHoldDb { get => _rightPeakHoldDb; private set => SetProperty(ref _rightPeakHoldDb, value); }
    public double LeftPeakPercent { get => _leftPeakPercent; private set => SetProperty(ref _leftPeakPercent, value); }
    public double RightPeakPercent { get => _rightPeakPercent; private set => SetProperty(ref _rightPeakPercent, value); }
    public double LeftRmsPercent { get => _leftRmsPercent; private set => SetProperty(ref _leftRmsPercent, value); }
    public double RightRmsPercent { get => _rightRmsPercent; private set => SetProperty(ref _rightRmsPercent, value); }
    public bool LeftClipped { get => _leftClipped; private set => SetProperty(ref _leftClipped, value); }
    public bool RightClipped { get => _rightClipped; private set => SetProperty(ref _rightClipped, value); }
    public bool IsIntegratedOverTarget { get => _isIntegratedOverTarget; private set => SetProperty(ref _isIntegratedOverTarget, value); }
    public bool IsShortTermOverTarget { get => _isShortTermOverTarget; private set => SetProperty(ref _isShortTermOverTarget, value); }
    public bool IsMomentaryOverTarget { get => _isMomentaryOverTarget; private set => SetProperty(ref _isMomentaryOverTarget, value); }
    public bool IsTruePeakOverTarget { get => _isTruePeakOverTarget; private set => SetProperty(ref _isTruePeakOverTarget, value); }

    public string InsightSoundFieldMode
    {
        get => _insightSoundFieldMode;
        private set
        {
            if (SetProperty(ref _insightSoundFieldMode, value))
            {
                OnPropertyChanged(nameof(IsPolarSampleMode));
                OnPropertyChanged(nameof(IsPolarLevelMode));
                OnPropertyChanged(nameof(IsLissajousMode));
            }
        }
    }

    public bool IsPolarSampleMode => string.Equals(InsightSoundFieldMode, "PolarSample", StringComparison.Ordinal);
    public bool IsPolarLevelMode => string.Equals(InsightSoundFieldMode, "PolarLevel", StringComparison.Ordinal);
    public bool IsLissajousMode => string.Equals(InsightSoundFieldMode, "Lissajous", StringComparison.Ordinal);

    public string InsightSpectrumMode
    {
        get => _insightSpectrumMode;
        private set
        {
            if (SetProperty(ref _insightSpectrumMode, value))
            {
                OnPropertyChanged(nameof(IsSpectrumCurveMode));
                OnPropertyChanged(nameof(IsSpectrumOctaveMode));
                OnPropertyChanged(nameof(IsSpectrumAverageMode));
            }
        }
    }

    public bool IsSpectrumCurveMode => string.Equals(InsightSpectrumMode, "Curve", StringComparison.Ordinal);
    public bool IsSpectrumOctaveMode => string.Equals(InsightSpectrumMode, "Octave", StringComparison.Ordinal);
    public bool IsSpectrumAverageMode => string.Equals(InsightSpectrumMode, "Average", StringComparison.Ordinal);

    public bool InsightSpectrumPeakHold
    {
        get => _insightSpectrumPeakHold;
        set => SetProperty(ref _insightSpectrumPeakHold, value);
    }

    public bool InsightSpectrumTiltEnabled
    {
        get => _insightSpectrumTiltEnabled;
        set
        {
            if (SetProperty(ref _insightSpectrumTiltEnabled, value))
            {
                OnPropertyChanged(nameof(InsightSpectrumTiltDb));
                OnPropertyChanged(nameof(InsightSpectrumTiltLabel));
            }
        }
    }

    public double InsightSpectrumTiltDb => InsightSpectrumTiltEnabled ? 3.0 : 0.0;
    public string InsightSpectrumTiltLabel => InsightSpectrumTiltEnabled ? "+3dB/Oct" : "Flat";

    public double InsightTargetLufs { get => _insightTargetLufs; private set => SetProperty(ref _insightTargetLufs, value); }
    public string InsightTargetLabel { get => _insightTargetLabel; private set => SetProperty(ref _insightTargetLabel, value); }

    public DawSecondaryDialog ActiveDawDialog
    {
        get => _activeDawDialog;
        private set
        {
            if (SetProperty(ref _activeDawDialog, value))
            {
                OnPropertyChanged(nameof(IsDawDialogOpen));
                OnPropertyChanged(nameof(IsInsightSettingsOpen));
                OnPropertyChanged(nameof(IsSignalChainDetailsOpen));
                OnPropertyChanged(nameof(IsAboutDawOpen));
            }
        }
    }

    public bool IsDawDialogOpen => ActiveDawDialog != DawSecondaryDialog.None;
    public bool IsInsightSettingsOpen => ActiveDawDialog == DawSecondaryDialog.InsightSettings;
    public bool IsSignalChainDetailsOpen => ActiveDawDialog == DawSecondaryDialog.SignalChainDetails;
    public bool IsAboutDawOpen => ActiveDawDialog == DawSecondaryDialog.AboutDaw;

    private void InitPptStylePresets()
    {
        PptStylePresets.Add(new PptStylePreset
        {
            Id = "classic",
            Name = "经典黑胶",
            SubtitleHint = "唱针+立体声",
            BadgeText = "CLASSIC PPT VINYL · 经典黑胶演示",
            LayoutHint = "黑胶唱片棚视觉框架 · 高对比度立体声排版",
            MiniPreviewBrush = new LinearGradientBrush
            {
                StartPoint = new global::Avalonia.RelativePoint(0, 0, global::Avalonia.RelativeUnit.Relative),
                EndPoint = new global::Avalonia.RelativePoint(1, 1, global::Avalonia.RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.Parse("#1F232A"), 0), new GradientStop(Color.Parse("#111317"), 1) }
            },
            SlideBgBrush = new LinearGradientBrush
            {
                StartPoint = new global::Avalonia.RelativePoint(0, 0, global::Avalonia.RelativeUnit.Relative),
                EndPoint = new global::Avalonia.RelativePoint(1, 1, global::Avalonia.RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.Parse("#1E222B"), 0), new GradientStop(Color.Parse("#111318"), 1) }
            },
            SlideBorderBrush = new SolidColorBrush(Color.Parse("#334155")),
            SlideTitleBrush = new SolidColorBrush(Color.Parse("#F8FAFC")),
            SlideSubtitleBrush = new SolidColorBrush(Color.Parse("#CBD5E1")),
            SlideAccentBrush = new SolidColorBrush(Color.Parse("#38BDF8")),
            SlideLyricBoxBgBrush = new SolidColorBrush(Color.Parse("#20FFFFFF")),
            SlideBadgeBgBrush = new SolidColorBrush(Color.Parse("#3338BDF8")),
            SlideBadgeFgBrush = new SolidColorBrush(Color.Parse("#E0F2FE")),
            ArtworkBgBrush = new SolidColorBrush(Color.Parse("#0F172A"))
        });

        PptStylePresets.Add(new PptStylePreset
        {
            Id = "netease",
            Name = "网易云样式",
            SubtitleHint = "大封面+居中歌词",
            BadgeText = "NETEASE CLOUD VINYL · 网易云样式",
            LayoutHint = "黑胶暗红唱片棚 · 沉浸式大封面歌词聚焦",
            MiniPreviewBrush = new LinearGradientBrush
            {
                StartPoint = new global::Avalonia.RelativePoint(0, 0, global::Avalonia.RelativeUnit.Relative),
                EndPoint = new global::Avalonia.RelativePoint(1, 1, global::Avalonia.RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.Parse("#3A1518"), 0), new GradientStop(Color.Parse("#18181B"), 1) }
            },
            SlideBgBrush = new LinearGradientBrush
            {
                StartPoint = new global::Avalonia.RelativePoint(0, 0, global::Avalonia.RelativeUnit.Relative),
                EndPoint = new global::Avalonia.RelativePoint(1, 1, global::Avalonia.RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.Parse("#3A171C"), 0), new GradientStop(Color.Parse("#1D1418"), 0.55), new GradientStop(Color.Parse("#121215"), 1) }
            },
            SlideBorderBrush = new SolidColorBrush(Color.Parse("#52242A")),
            SlideTitleBrush = new SolidColorBrush(Color.Parse("#FAFAFA")),
            SlideSubtitleBrush = new SolidColorBrush(Color.Parse("#FCA5A5")),
            SlideAccentBrush = new SolidColorBrush(Color.Parse("#F87171")),
            SlideLyricBoxBgBrush = new SolidColorBrush(Color.Parse("#22FFFFFF")),
            SlideBadgeBgBrush = new SolidColorBrush(Color.Parse("#7F1D1D")),
            SlideBadgeFgBrush = new SolidColorBrush(Color.Parse("#FECACA")),
            ArtworkBgBrush = new SolidColorBrush(Color.Parse("#271A1D"))
        });

        PptStylePresets.Add(new PptStylePreset
        {
            Id = "applemusic",
            Name = "Apple Music",
            SubtitleHint = "动感流体全屏",
            BadgeText = "APPLE MUSIC FLUID · 空间流体歌词",
            LayoutHint = "灵动渐变舞台 · Apple Music 双栏流体演示板",
            MiniPreviewBrush = new LinearGradientBrush
            {
                StartPoint = new global::Avalonia.RelativePoint(0, 0, global::Avalonia.RelativeUnit.Relative),
                EndPoint = new global::Avalonia.RelativePoint(1, 1, global::Avalonia.RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.Parse("#1D4E89"), 0),
                    new GradientStop(Color.Parse("#2B3A4E"), 0.52),
                    new GradientStop(Color.Parse("#6B4C1E"), 1)
                }
            },
            SlideBgBrush = new LinearGradientBrush
            {
                StartPoint = new global::Avalonia.RelativePoint(0, 0, global::Avalonia.RelativeUnit.Relative),
                EndPoint = new global::Avalonia.RelativePoint(1, 1, global::Avalonia.RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.Parse("#144D8A"), 0.0),
                    new GradientStop(Color.Parse("#253D5B"), 0.44),
                    new GradientStop(Color.Parse("#634922"), 0.78),
                    new GradientStop(Color.Parse("#1F385E"), 1.0)
                }
            },
            SlideBorderBrush = new SolidColorBrush(Color.Parse("#3B5978")),
            SlideTitleBrush = new SolidColorBrush(Color.Parse("#FFFFFF")),
            SlideSubtitleBrush = new SolidColorBrush(Color.Parse("#D0FFFFFF")),
            SlideAccentBrush = new SolidColorBrush(Color.Parse("#FFFFFF")),
            SlideLyricBoxBgBrush = new SolidColorBrush(Color.Parse("#22FFFFFF")),
            SlideBadgeBgBrush = new SolidColorBrush(Color.Parse("#30FFFFFF")),
            SlideBadgeFgBrush = new SolidColorBrush(Color.Parse("#FFFFFF")),
            ArtworkBgBrush = new SolidColorBrush(Color.Parse("#1E3A5F"))
        });

        PptStylePresets.Add(new PptStylePreset
        {
            Id = "cinema",
            Name = "经典剧场",
            SubtitleHint = "21:9 巨幕原声",
            BadgeText = "CINEMA STAGE · 巨幕原声剧场",
            LayoutHint = "21:9 剧院暗场 · 鎏金字幕视觉焦点",
            MiniPreviewBrush = new LinearGradientBrush
            {
                StartPoint = new global::Avalonia.RelativePoint(0, 0, global::Avalonia.RelativeUnit.Relative),
                EndPoint = new global::Avalonia.RelativePoint(1, 1, global::Avalonia.RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.Parse("#0F172A"), 0), new GradientStop(Color.Parse("#1E293B"), 1) }
            },
            SlideBgBrush = new LinearGradientBrush
            {
                StartPoint = new global::Avalonia.RelativePoint(0, 0, global::Avalonia.RelativeUnit.Relative),
                EndPoint = new global::Avalonia.RelativePoint(1, 1, global::Avalonia.RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.Parse("#0B1120"), 0), new GradientStop(Color.Parse("#1E293B"), 0.65), new GradientStop(Color.Parse("#2E2414"), 1) }
            },
            SlideBorderBrush = new SolidColorBrush(Color.Parse("#334155")),
            SlideTitleBrush = new SolidColorBrush(Color.Parse("#F8FAFC")),
            SlideSubtitleBrush = new SolidColorBrush(Color.Parse("#94A3B8")),
            SlideAccentBrush = new SolidColorBrush(Color.Parse("#FBBF24")),
            SlideLyricBoxBgBrush = new SolidColorBrush(Color.Parse("#22FFFFFF")),
            SlideBadgeBgBrush = new SolidColorBrush(Color.Parse("#78350F")),
            SlideBadgeFgBrush = new SolidColorBrush(Color.Parse("#FDE68A")),
            ArtworkBgBrush = new SolidColorBrush(Color.Parse("#1E293B"))
        });

        PptStylePresets.Add(new PptStylePreset
        {
            Id = "cassette",
            Name = "复古磁带",
            SubtitleHint = "温暖模拟质感",
            BadgeText = "RETRO CASSETTE · 模拟磁带手账",
            LayoutHint = "暖铜复古质感 · 温暖模拟录音风格",
            MiniPreviewBrush = new LinearGradientBrush
            {
                StartPoint = new global::Avalonia.RelativePoint(0, 0, global::Avalonia.RelativeUnit.Relative),
                EndPoint = new global::Avalonia.RelativePoint(1, 1, global::Avalonia.RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.Parse("#452613"), 0), new GradientStop(Color.Parse("#21140B"), 1) }
            },
            SlideBgBrush = new LinearGradientBrush
            {
                StartPoint = new global::Avalonia.RelativePoint(0, 0, global::Avalonia.RelativeUnit.Relative),
                EndPoint = new global::Avalonia.RelativePoint(1, 1, global::Avalonia.RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.Parse("#4A2B16"), 0), new GradientStop(Color.Parse("#2A1A10"), 0.6), new GradientStop(Color.Parse("#1B120C"), 1) }
            },
            SlideBorderBrush = new SolidColorBrush(Color.Parse("#78350F")),
            SlideTitleBrush = new SolidColorBrush(Color.Parse("#FEF3C7")),
            SlideSubtitleBrush = new SolidColorBrush(Color.Parse("#FCD34D")),
            SlideAccentBrush = new SolidColorBrush(Color.Parse("#F59E0B")),
            SlideLyricBoxBgBrush = new SolidColorBrush(Color.Parse("#22FFFFFF")),
            SlideBadgeBgBrush = new SolidColorBrush(Color.Parse("#B45309")),
            SlideBadgeFgBrush = new SolidColorBrush(Color.Parse("#FFFFFF")),
            ArtworkBgBrush = new SolidColorBrush(Color.Parse("#3B2111"))
        });
    }

    public void SelectPptStyle(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        var match = PptStylePresets.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
        if (match != null)
        {
            SelectedPptStyle = match;
        }
    }

    private void OnTrackChanged(Track? track)
    {
        Dispatcher.UIThread.Post(() =>
        {
            SyncQueueTracks();
            RefreshAudioChainDetails();
            _ = LoadTrackLyricsAsync(track);
        });
    }

    private void OnUpdateTick(object? sender, EventArgs e)
    {
        var pos = _engine.Position;
        DawTimecode = $"{(int)pos.TotalMinutes:00}:{pos.Seconds:00}.{pos.Milliseconds:000}";
        TimeSpan dur = _engine.Duration;
        TimeSpan remaining = dur > pos ? dur - pos : TimeSpan.Zero;
        PptRemainingText = $"-{(int)remaining.TotalMinutes:D2}:{remaining.Seconds:D2}";
        DawDurationSummaryText = $"总时长 {(int)dur.TotalMinutes:D2}:{dur.Seconds:D2}.{dur.Milliseconds:D3} · -{(int)remaining.TotalMinutes:D2}:{remaining.Seconds:D2}.{remaining.Milliseconds:D3}";
        DawTrackDurationSeconds = dur.TotalSeconds > 1.0 ? dur.TotalSeconds : Math.Max(1.0, (_engine.CurrentTrack?.DurationMilliseconds ?? 120000) / 1000.0);
        DawTrackProgress = dur.TotalSeconds > 0.1 ? Math.Clamp(pos.TotalSeconds / dur.TotalSeconds, 0.0, 1.0) : 0.0;

        PlaybackMode mode = _engine.Mode;
        IsShuffleActive = mode == PlaybackMode.Shuffle;
        IsRepeatActive = mode == PlaybackMode.RepeatAll || mode == PlaybackMode.RepeatOne;
        RepeatModeBadgeText = mode switch
        {
            PlaybackMode.RepeatOne => "1",
            PlaybackMode.RepeatAll => "∞",
            _ => string.Empty
        };

        string playStateLabel = _engine.State switch
        {
            PlaybackState.Playing => "播放中",
            PlaybackState.Paused => "已暂停",
            _ => "就绪"
        };
        DawConnectionStatusText = $"实时连接 · 协议 v1 · {playStateLabel}";

        if (!ReferenceEquals(_lastTelemetryTrack, _engine.CurrentTrack)
            || _lastQueueCount != _engine.Queue.Count
            || _lastQueueIndex != _engine.QueueIndex)
        {
            _lastTelemetryTrack = _engine.CurrentTrack;
            SyncQueueTracks();
            _ = LoadDawTracksAsync();
        }

        RefreshAudioChainDetails();

        bool isPlaying = _engine.State == PlaybackState.Playing;
        InsightProSnapshot snap = _engine.GetInsightSnapshot();
        if (isPlaying)
        {
            var meters = _engine.GetLiveAudioMeters();
            MomentaryLufs = Math.Clamp(snap.MomentaryLufs, -70.0f, 6.0f);
            ShortTermLufs = Math.Clamp(snap.ShortTermLufs, -70.0f, 6.0f);
            IntegratedLufs = Math.Clamp(snap.IntegratedLufs, -70.0f, 6.0f);
            LoudnessRange = Math.Clamp(snap.LraLu, 0.0f, 30.0f);

            float fallbackTp = (float)Math.Max(_engine.LatestTruePeakDb, meters.PeakDb);
            float effectiveTp = snap.TruePeakDbTp > -90.0f ? snap.TruePeakDbTp : fallbackTp;
            TruePeakDb = Math.Clamp(effectiveTp, -90.0f, 6.0f);
            Correlation = Math.Clamp(snap.StereoCorrelation, -1.0f, 1.0f);

            IsIntegratedOverTarget = snap.IntegratedExceedsTarget;
            IsShortTermOverTarget = snap.ShortTermExceedsTarget;
            IsMomentaryOverTarget = snap.MomentaryExceedsTarget;
            IsTruePeakOverTarget = snap.TruePeakExceedsTarget;

            LeftPeakDb = Math.Clamp(snap.LeftPeakDb > -100f ? snap.LeftPeakDb : TruePeakDb, -90.0f, 6.0f);
            RightPeakDb = Math.Clamp(snap.RightPeakDb > -100f ? snap.RightPeakDb : TruePeakDb, -90.0f, 6.0f);
            LeftRmsDb = Math.Clamp(snap.LeftRmsDb > -100f ? snap.LeftRmsDb : (float)meters.RmsDb, -90.0f, 6.0f);
            RightRmsDb = Math.Clamp(snap.RightRmsDb > -100f ? snap.RightRmsDb : (float)meters.RmsDb, -90.0f, 6.0f);
            LeftPeakHoldDb = Math.Clamp(snap.LeftPeakHoldDb, -90.0f, 6.0f);
            RightPeakHoldDb = Math.Clamp(snap.RightPeakHoldDb, -90.0f, 6.0f);
            LeftClipped = snap.LeftClipped;
            RightClipped = snap.RightClipped;

            LeftPeakPercent = Math.Clamp((LeftPeakDb + 60.0) / 60.0 * 100.0, 0.0, 100.0);
            RightPeakPercent = Math.Clamp((RightPeakDb + 60.0) / 60.0 * 100.0, 0.0, 100.0);
            LeftRmsPercent = Math.Clamp((LeftRmsDb + 60.0) / 60.0 * 100.0, 0.0, 100.0);
            RightRmsPercent = Math.Clamp((RightRmsDb + 60.0) / 60.0 * 100.0, 0.0, 100.0);

            InsightPeakDb = Math.Max(LeftPeakDb, RightPeakDb);
            InsightRmsDb = (LeftRmsDb + RightRmsDb) * 0.5f;
            InsightPeakPercent = Math.Max(LeftPeakPercent, RightPeakPercent);
            InsightRmsPercent = (LeftRmsPercent + RightRmsPercent) * 0.5;
        }
        else if (_engine.CurrentTrack == null)
        {
            MomentaryLufs = -70.0f;
            ShortTermLufs = -70.0f;
            IntegratedLufs = -70.0f;
            LoudnessRange = 0.0f;
            TruePeakDb = -90.0f;
            Correlation = 1.0f;
            IsIntegratedOverTarget = false;
            IsShortTermOverTarget = false;
            IsMomentaryOverTarget = false;
            IsTruePeakOverTarget = false;
            LeftPeakDb = -90.0f;
            RightPeakDb = -90.0f;
            LeftRmsDb = -90.0f;
            RightRmsDb = -90.0f;
            LeftPeakHoldDb = -90.0f;
            RightPeakHoldDb = -90.0f;
            LeftPeakPercent = 0.0;
            RightPeakPercent = 0.0;
            LeftRmsPercent = 0.0;
            RightRmsPercent = 0.0;
            LeftClipped = false;
            RightClipped = false;
            InsightPeakDb = -90.0f;
            InsightRmsDb = -90.0f;
            InsightPeakPercent = 0.0;
            InsightRmsPercent = 0.0;
        }

        UpdateActiveLyric(pos);
    }

    private void RefreshAudioChainDetails()
    {
        var track = _engine.CurrentTrack;
        var fmt = _engine.GetAudioFormatDetails();

        string friendlyDevice = ResolveFriendlyDeviceName(fmt.OutputDevice);
        if (track == null)
        {
            CodecInfo = "待机 / READY";
            SampleRateInfo = $"{fmt.SampleRate / 1000.0:0.#} kHz · {fmt.BitDepth}bit";
            OutputDeviceInfo = $"{fmt.OutputEngine} · {fmt.OutputMode} · {friendlyDevice}";
        }
        else
        {
            string bitratePart = track.Bitrate > 0 ? $" / {track.Bitrate} kbps" : string.Empty;
            CodecInfo = $"{fmt.Codec} / {fmt.BitDepth}bit / {fmt.Channels}ch{bitratePart}";

            var srcTel = _engine.GetFurinaSrcTelemetry();
            if (srcTel != null && srcTel.Active && !srcTel.AbCompareBypassed && srcTel.TargetSampleRate > 0)
            {
                SampleRateInfo = $"{srcTel.SourceSampleRate / 1000.0:0.#} -> {srcTel.TargetSampleRate / 1000.0:0.#} kHz ({srcTel.ActiveProfileName})";
            }
            else
            {
                SampleRateInfo = $"{fmt.SampleRate / 1000.0:0.#} kHz Native ({fmt.BitDepth}bit)";
            }

            OutputDeviceInfo = $"{fmt.OutputEngine} · {fmt.OutputMode} · {friendlyDevice}";
        }

        DspActiveSummary = BuildDspSummary(_engine.DspChain);

        // Populate 10-row DAW Hardware & Signal Chain properties
        DawActiveFilePath = track?.FilePath;
        DawActiveTitle = track?.DisplayTitle ?? "暂无正在播放曲目";
        DawActiveArtist = string.IsNullOrWhiteSpace(track?.Artist) ? "Furina Player" : track!.Artist;
        DawActiveAlbum = string.IsNullOrWhiteSpace(track?.Album) ? "等待播放音频" : track!.Album;
        DawActiveCoverPath = track?.CoverPath;
        DawActiveDurationText = track?.DurationText ?? "00:00";

        int srKhz = Math.Max(44, fmt.SampleRate / 1000);
        DawFormatShortText = $"{fmt.Codec} / {srKhz} kHz / {fmt.BitDepth}bit";
        DawChainBadgeTitle = _engine.State == PlaybackState.Playing ? "播放" : "就绪";
        string brText = track != null && track.Bitrate > 0 ? $"{track.Bitrate} kbps" : "1411 kbps";
        DawChainBadgeDetail = $"{fmt.Codec} / {brText} -> {srKhz} kHz -> {srKhz} kHz";

        DawPropOutput = friendlyDevice;
        DawPropMode = fmt.OutputMode;
        DawPropSampleRate = $"{fmt.SampleRate / 1000.0:0.#} kHz";
        DawPropQuality = $"{fmt.Codec} / {fmt.BitDepth} bit / {fmt.SampleRate / 1000.0:0.#} kHz / Stereo";
        var chain = _engine.DspChain;
        bool bypass = chain == null || (!chain.Eq.Enabled && !chain.Compressor.Enabled && !chain.Spatial.StereoFieldEnabled && !chain.Resampler.Enabled);
        DawPropChain = bypass ? "直通模式 -> 真实直出" : "DSP 效果链 -> 高精度浮点";
        DawPropEq = chain?.Eq.Enabled == true ? "已启用 (10段EQ)" : "未启用";
        var src = _engine.GetFurinaSrcTelemetry();
        DawPropResampler = src != null && src.Active ? $"{src.ActiveProfileName} ({src.TargetSampleRate / 1000.0:0.#} kHz)" : "未重采样";
        DawPropBypass = chain?.Spatial.StereoFieldEnabled == true ? "立体声扩展" : "标准混合";
        DawPropDirectRead = "直读模式";
        int bufMs = _settings?.Load().BufferMilliseconds ?? 200;
        DawPropBuffer = $"balanced / req {bufMs}ms / open {bufMs}ms";

        CurrentTrackIsFavorite = track?.IsFavorite ?? false;

        OnPropertyChanged(nameof(PptWindowTitle));
        OnPropertyChanged(nameof(PptTrackMemoSummary));
        OnPropertyChanged(nameof(AmArtistAlbumLine));
    }

    public async Task LoadDawTracksAsync()
    {
        if (_library == null) return;
        try
        {
            List<Track> all = await _library.GetAllTracksAsync().ConfigureAwait(false);
            IEnumerable<Track> source = string.Equals(DawListTab, "history", StringComparison.Ordinal)
                ? all.Where(t => t.PlayCount > 0 || t.LastPlayedAt > DateTime.MinValue).OrderByDescending(t => t.LastPlayedAt)
                : all;

            var rows = source.Select((t, idx) => new DawTrackRowItem
            {
                IndexText = $"{idx + 1:D2}",
                Track = t,
                Title = t.DisplayTitle,
                DurationText = t.DurationText,
                IsCurrent = _engine.CurrentTrack != null && string.Equals(_engine.CurrentTrack.FilePath, t.FilePath, StringComparison.OrdinalIgnoreCase)
            }).ToList();

            Dispatcher.UIThread.Post(() =>
            {
                DawVisibleTracks.Clear();
                foreach (var r in rows)
                {
                    DawVisibleTracks.Add(r);
                }
                DawTrackCountText = $"{DawVisibleTracks.Count} 首";
                RebuildPptVisibleSlides();
            });
        }
        catch
        {
        }
    }

    public void SelectDawListTab(string tab)
    {
        string normalized = string.Equals(tab, "history", StringComparison.OrdinalIgnoreCase) ? "history" : "tracks";
        if (!string.Equals(DawListTab, normalized, StringComparison.Ordinal))
        {
            DawListTab = normalized;
            _ = LoadDawTracksAsync();
        }
    }

    public void PlayDawTrack(Track? track)
    {
        if (track == null) return;
        var list = DawVisibleTracks.Select(r => r.Track).ToList();
        int idx = list.FindIndex(t => string.Equals(t.FilePath, track.FilePath, StringComparison.OrdinalIgnoreCase));
        if (idx < 0)
        {
            list.Add(track);
            idx = list.Count - 1;
        }
        _engine.SetQueue(list, idx);
        _engine.Play();
    }

    public void DawZoomIn() => DawZoomFactor = Math.Min(8.0, Math.Round(DawZoomFactor * 1.5, 2));
    public void DawZoomOut() => DawZoomFactor = Math.Max(1.0, Math.Round(DawZoomFactor / 1.5, 2));
    public void DawZoomReset() => DawZoomFactor = 1.0;

    public void SeekByRatio(double ratio)
    {
        double clamped = Math.Clamp(ratio, 0.0, 1.0);
        TimeSpan dur = _engine.Duration;
        if (dur.TotalSeconds > 0.1)
        {
            _engine.Seek(TimeSpan.FromSeconds(dur.TotalSeconds * clamped));
        }
    }

    public void SeekRelativeSeconds(double deltaSec)
    {
        TimeSpan dur = _engine.Duration;
        if (dur.TotalSeconds <= 0.1) return;
        double target = Math.Clamp(_engine.Position.TotalSeconds + deltaSec, 0.0, dur.TotalSeconds);
        _engine.Seek(TimeSpan.FromSeconds(target));
    }

    public void SelectSoundFieldMode(string mode)
    {
        if (!string.IsNullOrWhiteSpace(mode))
        {
            InsightSoundFieldMode = mode;
        }
    }

    public void SelectSpectrumMode(string mode)
    {
        if (!string.IsNullOrWhiteSpace(mode))
        {
            InsightSpectrumMode = mode;
        }
    }

    public void SetInsightTargetPreset(InsightTargetPreset preset)
    {
        _engine.SetInsightTargetPreset(preset);
        var spec = InsightProAnalyzer.GetPresetSpec(preset);
        InsightTargetLufs = spec.TargetLufs;
        InsightTargetLabel = spec.DisplayName;
    }

    public void SetInsightTarget(double lufs, string label)
    {
        InsightTargetLufs = lufs;
        InsightTargetLabel = label;
    }

    public void ResetInsightLoudness()
    {
        _engine.ResetInsightAnalyzer();
        IntegratedLufs = -70.0f;
        LoudnessRange = 0.0f;
    }

    public void OpenDawDialog(DawSecondaryDialog dialog) => ActiveDawDialog = dialog;
    public void CloseDawDialog() => ActiveDawDialog = DawSecondaryDialog.None;

    private readonly Dictionary<string, string> _deviceNameCache = new(StringComparer.OrdinalIgnoreCase);
    private int _deviceCachePopulating;

    private string ResolveFriendlyDeviceName(string? rawDevice)
    {
        if (string.IsNullOrWhiteSpace(rawDevice))
        {
            return "默认音频输出设备";
        }

        if (_deviceNameCache.TryGetValue(rawDevice, out string? cached))
        {
            return cached;
        }

        if (Interlocked.CompareExchange(ref _deviceCachePopulating, 1, 0) == 0)
        {
            _ = Task.Run(() =>
            {
                var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    using var dm = new DeviceManager();
                    foreach (var d in dm.EnumerateWasapiDevices())
                    {
                        if (!string.IsNullOrWhiteSpace(d.Id) && !string.IsNullOrWhiteSpace(d.Name))
                        {
                            found[d.Id] = d.Name;
                        }
                    }
                    foreach (var d in dm.EnumerateAsioDevices())
                    {
                        if (!string.IsNullOrWhiteSpace(d.Id) && !string.IsNullOrWhiteSpace(d.Name))
                        {
                            found[d.Id] = d.Name;
                        }
                    }
                }
                catch
                {
                }

                if (found.Count > 0)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        foreach (var kv in found)
                        {
                            _deviceNameCache[kv.Key] = kv.Value;
                        }
                        if (_deviceNameCache.TryGetValue(rawDevice, out string? resolved))
                        {
                            OutputDeviceInfo = resolved;
                        }
                    });
                }
            });
        }

        // If still a raw WASAPI GUID like {0.0.0.00000000}.{...}, present cleanly until cache resolves
        return rawDevice.StartsWith("{0.", StringComparison.Ordinal) ? "系统默认音频设备" : rawDevice;
    }

    private static string BuildDspSummary(FurinaPlayerDspChain? chain)
    {
        if (chain == null)
        {
            return "直通模式 (Bit-Perfect Bypass)";
        }

        var active = new List<string>();
        if (chain.Eq.Enabled) active.Add("10段EQ");
        if (chain.Eq.CalibrationEnabled && chain.Eq.CalibrationBands.Count > 0) active.Add("Harman声学校准");
        if (chain.ReplayGain.Enabled) active.Add("ReplayGain");
        if (chain.Compressor.Enabled) active.Add("压缩器");
        if (chain.Multiband.Enabled) active.Add("多段动态");
        if (chain.DeEsser.Enabled) active.Add("齿音消除");
        if (chain.Spatial.CrossfeedEnabled) active.Add("Crossfeed");
        if (chain.Spatial.StereoFieldEnabled) active.Add("立体声扩展");
        if (chain.Neoverb.Enabled) active.Add("混响");
        if (chain.Convolution.Enabled) active.Add("卷积脉冲");
        if (chain.SoundEffects.IsActive) active.Add("音效预设");
        if (chain.Headroom.Enabled) active.Add("余量保护");
        if (chain.Resampler.Enabled) active.Add("SRC升频");
        if (chain.SdmModulator.Enabled) active.Add("DSD SDM");
        if (chain.Limiter.Enabled) active.Add("真峰值限幅");

        return active.Count > 0
            ? $"已激活: {string.Join(" · ", active)}"
            : "直通模式 (Bit-Perfect Bypass)";
    }

    private void SyncQueueTracks()
    {
        var queue = _engine.Queue;
        var current = _engine.CurrentTrack;
        int queueIndex = _engine.QueueIndex;

        _lastQueueCount = queue.Count;
        _lastQueueIndex = queueIndex;

        QueueTracks.Clear();
        if (queue.Count > 0)
        {
            for (int i = 0; i < queue.Count; i++)
            {
                var t = queue[i];
                bool isCurrent = current != null
                    ? string.Equals(t.FilePath, current.FilePath, StringComparison.OrdinalIgnoreCase)
                    : i == queueIndex;
                QueueTracks.Add(new PptSlideItem
                {
                    SlideNumber = i + 1,
                    Track = t,
                    Title = t.DisplayTitle,
                    Artist = string.IsNullOrWhiteSpace(t.Artist) ? "未知艺术家" : t.Artist,
                    DurationText = t.DurationText,
                    CoverPath = t.CoverPath,
                    IsCurrent = isCurrent
                });
            }
        }
        else if (current != null)
        {
            QueueTracks.Add(new PptSlideItem
            {
                SlideNumber = 1,
                Track = current,
                Title = current.DisplayTitle,
                Artist = string.IsNullOrWhiteSpace(current.Artist) ? "未知艺术家" : current.Artist,
                DurationText = current.DurationText,
                CoverPath = current.CoverPath,
                IsCurrent = true
            });
        }

        RebuildPptVisibleSlides();
        UpdatePptStatusInfo();
        OnPropertyChanged(nameof(HasQueueTracks));
    }

    private void RebuildPptVisibleSlides()
    {
        IReadOnlyList<PptSlideItem> source;
        if (QueueTracks.Count > 0)
        {
            source = QueueTracks;
        }
        else if (DawVisibleTracks.Count > 0)
        {
            var current = _engine.CurrentTrack;
            var fallback = new List<PptSlideItem>(DawVisibleTracks.Count);
            for (int i = 0; i < DawVisibleTracks.Count; i++)
            {
                var t = DawVisibleTracks[i].Track;
                fallback.Add(new PptSlideItem
                {
                    SlideNumber = i + 1,
                    Track = t,
                    Title = t.DisplayTitle,
                    Artist = string.IsNullOrWhiteSpace(t.Artist) ? "未知艺术家" : t.Artist,
                    DurationText = t.DurationText,
                    CoverPath = t.CoverPath,
                    IsCurrent = current != null && string.Equals(t.FilePath, current.FilePath, StringComparison.OrdinalIgnoreCase)
                });
            }
            source = fallback;
        }
        else
        {
            source = Array.Empty<PptSlideItem>();
        }

        string q = PptSearchQuery?.Trim() ?? string.Empty;
        IEnumerable<PptSlideItem> filtered = string.IsNullOrEmpty(q)
            ? source
            : source.Where(s =>
                s.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                s.Artist.Contains(q, StringComparison.OrdinalIgnoreCase));

        PptVisibleSlides.Clear();
        foreach (var item in filtered)
        {
            PptVisibleSlides.Add(item);
        }

        OnPropertyChanged(nameof(PptSlideCountBadge));
        OnPropertyChanged(nameof(HasPptVisibleSlides));
        UpdatePptStatusInfo();
    }

    public bool HasQueueTracks => QueueTracks.Count > 0;
    public bool HasPptVisibleSlides => PptVisibleSlides.Count > 0;

    public void SelectPptRibbonTab(string? tab)
    {
        if (!string.IsNullOrWhiteSpace(tab))
        {
            PptRibbonTab = tab.Trim().ToLowerInvariant();
        }
    }

    public void ResetPptBackground()
    {
        PptCoverOpacityPercent = 20.0;
        PptBgBlurPx = 16.0;
        PptStageModeEnabled = true;
        SelectPptStyle("applemusic");
    }

    public void PptZoomIn() => PptZoomPercent = Math.Min(150.0, PptZoomPercent + 10.0);
    public void PptZoomOut() => PptZoomPercent = Math.Max(50.0, PptZoomPercent - 10.0);
    public void PptZoomFit() => PptZoomPercent = 90.0;

    public void IncreasePptLyricFont() => PptLyricFontSize = Math.Min(36.0, PptLyricFontSize + 2.0);
    public void DecreasePptLyricFont() => PptLyricFontSize = Math.Max(14.0, PptLyricFontSize - 2.0);

    private void InitPptAvailableFonts()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string baseFont in new[]
        {
            "Microsoft YaHei UI", "Segoe UI", "SimSun", "KaiTi", "FangSong", "Georgia", "Consolas"
        })
        {
            if (seen.Add(baseFont))
            {
                PptAvailableFonts.Add(baseFont);
            }
        }

        try
        {
            foreach (string family in SKFontManager.Default.FontFamilies.Take(40))
            {
                if (!string.IsNullOrWhiteSpace(family) && seen.Add(family))
                {
                    PptAvailableFonts.Add(family);
                }
            }
        }
        catch
        {
        }
    }

    public void ResetPptLayout()
    {
        SelectedPptFontFamilyName = "Microsoft YaHei UI";
        PptLyricFontSize = 24.0;
        PptLyricBold = false;
        PptLyricItalic = false;
        PptLyricUnderline = false;
        PptLyricShadowEnabled = true;
        PptLyricAlign = "center";
        SelectedPptLineHeightOption = "1.5 倍行距";
        PptShowTranslation = true;
        PptLyricActiveColorHex = "#FFFFFF";
        PptLyricTextColorHex = "#99FFFFFF";
        SelectedPptVinylSpeed = "45 RPM (标准)";
        PptZoomPercent = 90.0;
        ResetPptBackground();
    }

    public void SetPptLyricAlign(string align)
    {
        if (align is "left" or "center" or "right")
        {
            PptLyricAlign = align;
        }
    }

    public void SetPptLyricActiveColor(string hex) => PptLyricActiveColorHex = hex;
    public void SetPptLyricTextColor(string hex) => PptLyricTextColorHex = hex;
    public void TogglePptSlideshow() => PptSlideshowActive = !PptSlideshowActive;
    public void OpenPptShortcuts() => ActivePptDialog = PptSecondaryDialog.Shortcuts;

    public string BuildFullLyricsCopyText()
    {
        if (Lyrics.Count == 0)
        {
            return $"{DawActiveTitle} - {DawActiveArtist}\n(暂无同步歌词)";
        }

        var sb = new StringBuilder();
        sb.AppendLine($"{DawActiveTitle} - {DawActiveArtist}");
        sb.AppendLine();
        foreach (LyricDisplayItem item in Lyrics)
        {
            sb.AppendLine(item.Text);
            if (!string.IsNullOrWhiteSpace(item.Subtitle))
            {
                sb.AppendLine(item.Subtitle);
            }
        }
        return sb.ToString();
    }

    public string BuildTrackMetaJson()
    {
        return $$"""
        {
          "title": "{{DawActiveTitle.Replace("\"", "\\\"")}}",
          "artist": "{{DawActiveArtist.Replace("\"", "\\\"")}}",
          "album": "{{DawActiveAlbum.Replace("\"", "\\\"")}}",
          "codec": "{{CodecInfo.Replace("\"", "\\\"")}}",
          "sampleRate": "{{SampleRateInfo.Replace("\"", "\\\"")}}",
          "outputDevice": "{{OutputDeviceInfo.Replace("\"", "\\\"")}}"
        }
        """;
    }

    public void RefreshCurrentLyrics() => _ = LoadTrackLyricsAsync(_engine.CurrentTrack);

    public void SeekToEndNear()
    {
        TimeSpan dur = _engine.Duration;
        if (dur.TotalSeconds > 3.0)
        {
            _engine.Seek(TimeSpan.FromSeconds(Math.Max(0.0, dur.TotalSeconds - 3.0)));
        }
    }

    public void OpenPptBackstage(string tab = "info")
    {
        PptBackstageTab = string.IsNullOrWhiteSpace(tab) ? "info" : tab;
        ActivePptDialog = PptSecondaryDialog.Backstage;
    }

    public void OpenPptComments() => ActivePptDialog = PptSecondaryDialog.Comments;
    public void ClosePptDialog() => ActivePptDialog = PptSecondaryDialog.None;

    public void SelectPptBackstageTab(string tab)
    {
        if (!string.IsNullOrWhiteSpace(tab))
        {
            PptBackstageTab = tab;
        }
    }

    public void OpenAmDialog(AmSecondaryDialog dialog) => ActiveAmDialog = dialog;
    public void CloseAmDialog() => ActiveAmDialog = AmSecondaryDialog.None;

    public async Task ToggleCurrentTrackFavoriteAsync()
    {
        Track? track = _engine.CurrentTrack;
        if (track == null) return;

        bool nextState = !track.IsFavorite;
        if (_library != null)
        {
            try
            {
                await _library.ToggleFavoriteAsync(track.Id);
            }
            catch
            {
            }
        }

        track.IsFavorite = nextState;
        CurrentTrackIsFavorite = nextState;
    }

    public void ToggleShuffleMode()
    {
        PlaybackMode next = _engine.Mode == PlaybackMode.Shuffle
            ? PlaybackMode.Sequential
            : PlaybackMode.Shuffle;
        ApplyPlaybackMode(next);
    }

    public void CycleRepeatMode()
    {
        PlaybackMode next = _engine.Mode switch
        {
            PlaybackMode.RepeatAll => PlaybackMode.RepeatOne,
            PlaybackMode.RepeatOne => PlaybackMode.Sequential,
            _ => PlaybackMode.RepeatAll
        };
        ApplyPlaybackMode(next);
    }

    private void ApplyPlaybackMode(PlaybackMode mode)
    {
        _engine.Mode = mode;
        MiniPlayerVm.Mode = mode;
        _settings?.Update(s => s.PlaybackMode = mode);
        IsShuffleActive = mode == PlaybackMode.Shuffle;
        IsRepeatActive = mode == PlaybackMode.RepeatAll || mode == PlaybackMode.RepeatOne;
        RepeatModeBadgeText = mode switch
        {
            PlaybackMode.RepeatOne => "1",
            PlaybackMode.RepeatAll => "∞",
            _ => string.Empty
        };
    }

    public void SetPlaybackSpeed(double speed)
    {
        double clamped = Math.Clamp(speed, 0.5, 2.0);
        _engine.SetPlaybackSpeed(clamped);
        SpeedLabel = FormatSpeed(clamped);
    }

    public void IncreaseAmLyricFont() => AmLyricFontSize = Math.Min(34.0, AmLyricFontSize + 2.0);
    public void DecreaseAmLyricFont() => AmLyricFontSize = Math.Max(16.0, AmLyricFontSize - 2.0);
    public void ToggleAmAlignLyrics() => AmCenterAlignLyrics = !AmCenterAlignLyrics;

    public void PlaySlideTrack(PptSlideItem? item)
    {
        if (item?.Track == null) return;
        if (QueueTracks.Count == 0 && DawVisibleTracks.Count > 0)
        {
            PlayDawTrack(item.Track);
            return;
        }
        _engine.PlayTrack(item.Track);
    }

    public void SeekToLyric(LyricDisplayItem? item)
    {
        if (item == null) return;
        _engine.Seek(item.Time);
        UpdateActiveLyric(item.Time);
    }

    public void CyclePlaybackSpeed()
    {
        double current = _engine.Speed;
        double next = current switch
        {
            < 0.9 => 1.0,
            < 1.15 => 1.25,
            < 1.4 => 1.5,
            < 1.75 => 2.0,
            _ => 0.75
        };
        _engine.SetPlaybackSpeed(next);
        SpeedLabel = FormatSpeed(next);
    }

    private static string FormatSpeed(double speed) =>
        Math.Abs(speed - Math.Round(speed)) < 0.01 ? $"{speed:0.0}x" : $"{speed:0.##}x";

    public async Task ImportLocalLyricsAsync(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return;
        try
        {
            string content = await File.ReadAllTextAsync(filePath, Encoding.UTF8);
            string ext = Path.GetExtension(filePath).ToLowerInvariant();
            ImportLyricsContent(content, ext == ".yrc" ? "yrc" : "local-lrc");
        }
        catch
        {
        }
    }

    public void ImportLyricsContent(string content, string sourceHint = "local-lrc")
    {
        if (string.IsNullOrWhiteSpace(content)) return;

        LyricDocument doc = string.Equals(sourceHint, "yrc", StringComparison.OrdinalIgnoreCase)
            ? _lyricService.ParseYrc(content)
            : _lyricService.ParseLrc(content);

        if (doc.Lines.Count == 0 && !string.Equals(sourceHint, "yrc", StringComparison.OrdinalIgnoreCase))
        {
            // Fallback for plain text lyrics without timestamps
            var rawLines = content.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < rawLines.Length; i++)
            {
                string lineText = rawLines[i].Trim();
                if (!string.IsNullOrWhiteSpace(lineText))
                {
                    doc.Lines.Add(new LyricLine
                    {
                        Time = TimeSpan.FromSeconds(i * 4),
                        Text = lineText,
                        OriginalText = lineText
                    });
                }
            }
        }

        doc.Source = sourceHint;
        ApplyLyricDocument(doc);
    }

    private async Task LoadTrackLyricsAsync(Track? track)
    {
        _lyricLoadCts?.Cancel();
        _lyricLoadCts?.Dispose();
        var cts = new CancellationTokenSource();
        _lyricLoadCts = cts;
        var ct = cts.Token;

        if (track == null)
        {
            ApplyLyricDocument(null);
            return;
        }

        PptMemoNote = $"正在演示: {track.DisplayTitle} — {(string.IsNullOrWhiteSpace(track.Artist) ? "未知艺术家" : track.Artist)}";

        LyricDocument? doc = null;
        try
        {
            doc = await Task.Run(() => _lyricService.LoadLocalLyrics(
                track.FilePath,
                track.EmbeddedLyrics,
                track.Title,
                track.Artist), ct);

            if (ct.IsCancellationRequested) return;

            if ((doc == null || doc.IsEmpty) && !string.IsNullOrWhiteSpace(track.DisplayTitle))
            {
                doc = await _lyricService.SearchOnlineWithFallbackAsync(track.DisplayTitle, track.Artist, ct);
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch
        {
        }

        if (ct.IsCancellationRequested) return;

        Dispatcher.UIThread.Post(() =>
        {
            if (!ct.IsCancellationRequested)
            {
                ApplyLyricDocument(doc);
            }
        });
    }

    private void ApplyLyricDocument(LyricDocument? doc)
    {
        Lyrics.Clear();
        _totalLyricChars = 0;
        ActiveLyricIndex = -1;

        if (doc != null && doc.Lines.Count > 0)
        {
            foreach (var line in doc.Lines)
            {
                string mainText = line.DisplayOriginal.Trim();
                string subText = line.Translation?.Trim() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(mainText) && string.IsNullOrWhiteSpace(subText))
                {
                    continue;
                }

                Lyrics.Add(new LyricDisplayItem
                {
                    Time = line.Time,
                    Text = mainText,
                    Subtitle = subText
                });
                _totalLyricChars += mainText.Length;
            }
        }

        HasLyrics = Lyrics.Count > 0;
        if (HasLyrics)
        {
            LyricSourceLabel = doc?.Source switch
            {
                "netease" => "网易云 · 双语实时对齐",
                "lrclib" => "LRCLIB · 在线同步歌词",
                "embedded" => "内嵌标签 · LRC 同步",
                "yrc" => "逐字 YRC · 实时同步",
                "local-lrc" => "手动导入 · 本地 LRC",
                _ => "本地 LRC · 逐行同步"
            };
            ActiveLyricText = Lyrics[0].Text;
            ActiveLyricSubtitle = Lyrics[0].Subtitle;
            UpdateActiveLyric(_engine.Position);
        }
        else
        {
            LyricSourceLabel = "纯音乐 / 无匹配歌词";
            ActiveLyricText = _engine.CurrentTrack != null ? $"{_engine.CurrentTrack.DisplayTitle} · 纯音乐欣赏" : "等待播放歌曲";
            ActiveLyricSubtitle = "可点击左侧或经典视图中的按钮导入本地 .lrc 歌词文件";
        }

        UpdatePptStatusInfo();
    }

    private void UpdateActiveLyric(TimeSpan pos)
    {
        if (Lyrics.Count == 0) return;

        int newIdx = -1;
        for (int i = 0; i < Lyrics.Count; i++)
        {
            if (Lyrics[i].Time <= pos)
            {
                newIdx = i;
            }
            else
            {
                break;
            }
        }

        if (newIdx != ActiveLyricIndex)
        {
            ActiveLyricIndex = newIdx;
            for (int i = 0; i < Lyrics.Count; i++)
            {
                Lyrics[i].IsActive = (i == newIdx);
            }

            if (newIdx >= 0 && newIdx < Lyrics.Count)
            {
                ActiveLyricText = Lyrics[newIdx].Text;
                ActiveLyricSubtitle = Lyrics[newIdx].Subtitle;
            }

            UpdatePptStatusInfo();
        }
    }

    private void UpdatePptStatusInfo()
    {
        var slides = QueueTracks.Count > 0 ? QueueTracks : PptVisibleSlides;
        int slideTotal = slides.Count;
        int currentSlide = 0;
        for (int i = 0; i < slides.Count; i++)
        {
            if (slides[i].IsCurrent)
            {
                currentSlide = slides[i].SlideNumber;
                break;
            }
        }
        if (currentSlide == 0 && slideTotal > 0)
        {
            currentSlide = 1;
        }

        PptSlideInfo = slideTotal > 0
            ? $"幻灯片 {currentSlide} 共 {slideTotal} 张"
            : "幻灯片 0 共 0 张";

        if (HasLyrics && Lyrics.Count > 0)
        {
            int playedChars = 0;
            int idx = Math.Max(0, ActiveLyricIndex);
            for (int i = 0; i <= idx && i < Lyrics.Count; i++)
            {
                playedChars += Lyrics[i].Text.Length;
            }
            PptWordInfo = $"歌词: 已播 {playedChars} 字 / 共 {_totalLyricChars} 字";
        }
        else
        {
            PptWordInfo = "歌词: 纯音乐 / 无歌词";
        }
    }

    public void CycleTheme()
    {
        CurrentTheme = CurrentTheme switch
        {
            NowPlayingThemeMode.Classic => NowPlayingThemeMode.AuditionDaw,
            NowPlayingThemeMode.AuditionDaw => NowPlayingThemeMode.PowerPoint,
            NowPlayingThemeMode.PowerPoint => NowPlayingThemeMode.Classic,
            _ => NowPlayingThemeMode.Classic
        };
    }

    public void SetTheme(NowPlayingThemeMode mode)
    {
        CurrentTheme = mode;
    }
}
