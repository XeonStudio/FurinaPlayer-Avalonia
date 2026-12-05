using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using FurinaPlayer.Audio;
using FurinaPlayer.Audio.Dsp;
using FurinaPlayer.Audio.Renderers;
using FurinaPlayer.Audio.Vst3;
using FurinaPlayer.Core.Models;
using FurinaPlayer.Core.Services;

namespace FurinaPlayer.Avalonia.ViewModels;

public sealed class WaveformOverviewBar : ViewModelBase
{
    private bool _isInSelection;

    public int Index { get; }
    public double TimeSeconds { get; }
    public double PeakHeight { get; }
    public double RmsHeight { get; }
    public string TooltipText { get; }

    public bool IsInSelection
    {
        get => _isInSelection;
        set => SetProperty(ref _isInSelection, value);
    }

    public WaveformOverviewBar(int index, double timeSeconds, double peakHeight, double rmsHeight, string tooltipText)
    {
        Index = index;
        TimeSeconds = timeSeconds;
        PeakHeight = peakHeight;
        RmsHeight = rmsHeight;
        TooltipText = tooltipText;
    }
}

public sealed class EditorVst3Item : ViewModelBase
{
    private bool _enabled;
    private bool _bypass;
    private double _drive = 0.25;
    private double _tone = 0.10;
    private double _mix = 0.35;
    private bool _suppressNotify;
    private readonly Action<EditorVst3Item>? _onChanged;

    public string Name { get; }
    public string FilePath { get; }
    public string Vendor { get; }
    public string Version { get; }

    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (SetProperty(ref _enabled, value))
            {
                if (value && _bypass)
                {
                    _bypass = false;
                    OnPropertyChanged(nameof(Bypass));
                }
                OnPropertyChanged(nameof(IsActive));
                if (!_suppressNotify)
                {
                    _onChanged?.Invoke(this);
                }
            }
        }
    }

    public bool Bypass
    {
        get => _bypass;
        set
        {
            if (SetProperty(ref _bypass, value))
            {
                OnPropertyChanged(nameof(IsActive));
                if (!_suppressNotify)
                {
                    _onChanged?.Invoke(this);
                }
            }
        }
    }

    public bool IsActive => Enabled && !Bypass;

    public double Drive
    {
        get => _drive;
        set
        {
            double c = Math.Clamp(Math.Round(value, 2), 0.0, 1.0);
            if (SetProperty(ref _drive, c))
            {
                OnPropertyChanged(nameof(DriveText));
                if (!_suppressNotify)
                {
                    _onChanged?.Invoke(this);
                }
            }
        }
    }

    public double Tone
    {
        get => _tone;
        set
        {
            double c = Math.Clamp(Math.Round(value, 2), -1.0, 1.0);
            if (SetProperty(ref _tone, c))
            {
                OnPropertyChanged(nameof(ToneText));
                if (!_suppressNotify)
                {
                    _onChanged?.Invoke(this);
                }
            }
        }
    }

    public double Mix
    {
        get => _mix;
        set
        {
            double c = Math.Clamp(Math.Round(value, 2), 0.0, 1.0);
            if (SetProperty(ref _mix, c))
            {
                OnPropertyChanged(nameof(MixText));
                if (!_suppressNotify)
                {
                    _onChanged?.Invoke(this);
                }
            }
        }
    }

    public string DriveText => $"{Drive * 100:0}%";
    public string ToneText => $"{Tone:+0.00;-0.00;0.00}";
    public string MixText => $"{Mix * 100:0}%";

    public EditorVst3Item(Vst3PluginState state, Action<EditorVst3Item>? onChanged)
    {
        Name = string.IsNullOrWhiteSpace(state.Name) ? Path.GetFileNameWithoutExtension(state.Path) : state.Name;
        FilePath = state.Path;
        Vendor = string.IsNullOrWhiteSpace(state.Vendor) ? "VST3 Native Plugin" : state.Vendor;
        Version = string.IsNullOrWhiteSpace(state.Version) ? "1.0.0" : state.Version;
        _enabled = state.Enabled;
        _bypass = state.Bypass;
        _drive = state.Drive;
        _tone = state.Tone;
        _mix = state.Mix;
        _onChanged = onChanged;
    }

    public void SetStateSilently(bool enabled, bool bypass)
    {
        _suppressNotify = true;
        try
        {
            Enabled = enabled;
            Bypass = bypass;
        }
        finally
        {
            _suppressNotify = false;
        }
    }

    public Vst3PluginState ToState() => new()
    {
        Path = FilePath,
        Name = Name,
        Vendor = Vendor,
        Version = Version,
        Enabled = Enabled,
        Bypass = Bypass,
        Drive = Drive,
        Tone = Tone,
        Mix = Mix
    };
}

public sealed class EditorViewModel : ViewModelBase, IDisposable
{
    public const float SafePreviewVolumeCap = 0.01f;
    private const int OverviewBucketCount = 160;
    private const int StereoWaveformBuckets = 2048;
    private const int MaxUndoSteps = 15;

    private sealed record EditSnapshot(float[] Samples, int SampleRate, int Channels, TimeSpan? MarkerA, TimeSpan? MarkerB);

    private readonly AudioEngine _engine;
    private readonly SettingsService? _settings;
    private readonly PreviewPlayer _previewPlayer = new();
    private readonly DispatcherTimer _meterTimer;
    private readonly List<EditSnapshot> _undoStack = new();
    private readonly List<EditSnapshot> _redoStack = new();

    private readonly float[] _bufferL = new float[256];
    private readonly float[] _bufferR = new float[256];
    private readonly float[] _previewFeedScratch = new float[1024];

    private float[] _loadedSamples = Array.Empty<float>();
    private float[] _previewSamples = Array.Empty<float>();
    private int _sampleRate = 44100;
    private int _channels = 2;
    private int _previewSampleRate = 44100;
    private int _previewChannels = 2;
    private long _lastPreviewFeedFrame = -1;
    private TimeSpan _previewOffset = TimeSpan.Zero;

    private string _activeCategory = "waveform";
    private string? _loadedFilePath;
    private string _loadedTrackTitle = Loc.T("未加载音频文件，请先打开文件");
    private string _loadedFormatInfo = "--";
    private TimeSpan _loadedDuration = TimeSpan.Zero;
    private bool _hasLoadedAudio;
    private bool _isBusy;
    private bool _isPreviewPlaying;

    private TimeSpan? _markerA;
    private TimeSpan? _markerB;
    private double _fadeInSeconds;
    private double _fadeOutSeconds;
    private int _fadeCurveIndex;
    private double _normalizeTargetDbfs = -1.0;
    private bool _applyDspOnExport;
    private string _exportFormat = "WAV";
    private double _exportProgress;

    private double _playbackSpeed = 1.0;
    private double _pitchSemitones;
    private double _peakLevelLeft = -60.0;
    private double _peakLevelRight = -60.0;
    private double _rmsLevel = -60.0;
    private string _exportStatus = "就绪：等待载入音频或选定片段";
    private string _previewPositionText = "0:00.000";
    private double _previewPositionSeconds;
    private double _previewProgressRatio;

    private IReadOnlyList<float> _waveformPeaks = Array.Empty<float>();
    private IReadOnlyList<float> _waveformRms = Array.Empty<float>();
    private IReadOnlyList<WaveformRenderer.PeakPair> _leftWaveformPeaks = Array.Empty<WaveformRenderer.PeakPair>();
    private IReadOnlyList<WaveformRenderer.PeakPair> _rightWaveformPeaks = Array.Empty<WaveformRenderer.PeakPair>();
    private IReadOnlyList<float> _leftWaveformRms = Array.Empty<float>();
    private IReadOnlyList<float> _rightWaveformRms = Array.Empty<float>();
    private ObservableCollection<WaveformOverviewBar> _overviewBars = new();

    private int _selectedInsightPresetIndex;
    private string _insightMomentaryText = "-- LUFS";
    private string _insightShortTermText = "-- LUFS";
    private string _insightIntegratedText = "-- LUFS";
    private string _insightLraText = "-- LU";
    private string _insightTruePeakText = "-- dBTP";
    private string _insightCorrelationText = "--";
    private string _insightStereoWidthText = "--";

    private bool _editorEqEnabled = true;
    private bool _isEqGraphicMode;
    private double _editorEqPreampDb;
    private int _selectedEqPresetIndex;
    private double[] _editorEqBandGains = new double[10];
    private readonly List<FurinaPlayerBiquadFilter> _parametricEqBands = new();

    private bool _reverbEnabled;
    private double _reverbMix = 0.2;
    private string _selectedReverbPreset = "大厅";
    private double _spatialWidth = 0.6;
    private double _spatialModulation = 0.25;
    private double _spatialPredelayMs = 25.0;

    private bool _vst3CatalogScanned;
    private bool _isScanningVst3;
    private string _vst3StatusText = "效果组：启用插件后其效果应用到预览播放与导出（与 DSP 页共用同一份插件配置）";

    public IReadOnlyList<string> AvailableExportFormats { get; } = new[] { "WAV", "FLAC" };
    public IReadOnlyList<string> FadeCurveOptions { get; } = new[] { "线性", "正弦 S 曲线", "指数曲线" };
    public IReadOnlyList<string> InsightPresetOptions { get; } = new[]
    {
        "Streaming (-14 LUFS)",
        "Apple Sound Check (-16 LUFS)",
        "EBU R128 (-23 LUFS)",
        "ATSC A/85 (-24 LUFS)",
        "CD Mastering (-9 LUFS)"
    };
    public IReadOnlyList<string> EqPresetOptions { get; } = new[]
    {
        "平坦 (Flat)",
        "人声清澈 (Vocal)",
        "低频增强 (Bass Boost)",
        "母带空气感 (Air)",
        "影院低音 (Cinema)"
    };
    public IReadOnlyList<string> ReverbPresetOptions { get; } = new[] { "大厅", "教堂", "录音室", "俱乐部", "舞台" };
    public ObservableCollection<EditorVst3Item> Vst3Plugins { get; } = new();
    public bool HasVst3Plugins => Vst3Plugins.Count > 0;
    public bool HasNoVst3Plugins => Vst3Plugins.Count == 0;
    public string Vst3CountText => Vst3Plugins.Count > 0 ? $"{Vst3Plugins.Count} 个插件" : "未发现插件";
    public int ActiveVst3Count => Vst3Plugins.Count(v => v.IsActive);
    public int LoadedSampleRate => _sampleRate;

    public bool IsScanningVst3
    {
        get => _isScanningVst3;
        private set => SetProperty(ref _isScanningVst3, value);
    }

    public string Vst3StatusText
    {
        get => _vst3StatusText;
        set => SetProperty(ref _vst3StatusText, value);
    }

    public string? LoadedFilePath
    {
        get => _loadedFilePath;
        private set
        {
            if (SetProperty(ref _loadedFilePath, value))
            {
                OnPropertyChanged(nameof(LoadedFileName));
                OnPropertyChanged(nameof(LoadedHeaderSummary));
            }
        }
    }

    public string ActiveCategory
    {
        get => _activeCategory;
        set
        {
            string normalized = string.IsNullOrWhiteSpace(value) ? "waveform" : value.Trim().ToLowerInvariant();
            if (SetProperty(ref _activeCategory, normalized))
            {
                OnPropertyChanged(nameof(IsWaveformTab));
                OnPropertyChanged(nameof(IsInsightTab));
                OnPropertyChanged(nameof(IsNonInsightTab));
                OnPropertyChanged(nameof(IsScrollHostTab));
                OnPropertyChanged(nameof(IsEqTab));
                OnPropertyChanged(nameof(IsEffectsTab));
                OnPropertyChanged(nameof(IsVstTab));
            }
        }
    }

    public bool IsWaveformTab => ActiveCategory == "waveform";
    public bool IsInsightTab => ActiveCategory == "insight";
    public bool IsNonInsightTab => !IsInsightTab;
    public bool IsScrollHostTab => !IsInsightTab && !IsEqTab;
    public bool IsEqTab => ActiveCategory == "eq";
    public bool IsEffectsTab => ActiveCategory == "effects";
    public bool IsVstTab => ActiveCategory == "vst";

    public bool IsEqGraphicMode
    {
        get => _isEqGraphicMode;
        set => SetProperty(ref _isEqGraphicMode, value);
    }

    public IReadOnlyList<FurinaPlayerBiquadFilter> ParametricEqBands => _parametricEqBands;

    public event Action<InsightProSnapshot>? InsightSnapshotUpdated;
    public event Action<float[]?>? EqSpectrumUpdated;

    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;

    public string LoadedFileName => !string.IsNullOrWhiteSpace(LoadedFilePath)
        ? Path.GetFileName(LoadedFilePath)
        : Loc.T("未载入音频");

    public string LoadedHeaderSummary => HasLoadedAudio
        ? $"{LoadedFileName} · {_sampleRate}Hz · {_channels}声道 · {LoadedDuration.TotalSeconds:F1}s"
        : Loc.T("未载入音频 · 可打开文件或载入当前曲目");

    public string DurationLabel => HasLoadedAudio
        ? $"时长: {LoadedDuration.TotalSeconds:F1} 秒"
        : "时长: --";

    public string SampleRateChannelsLabel => HasLoadedAudio
        ? $"采样率 {_sampleRate} · 声道: {_channels}"
        : "采样率 -- · 声道: --";

    public string LoadedTrackTitle
    {
        get => _loadedTrackTitle;
        private set => SetProperty(ref _loadedTrackTitle, value);
    }

    public string LoadedFormatInfo
    {
        get => _loadedFormatInfo;
        private set => SetProperty(ref _loadedFormatInfo, value);
    }

    public TimeSpan LoadedDuration
    {
        get => _loadedDuration;
        private set
        {
            if (SetProperty(ref _loadedDuration, value))
            {
                OnPropertyChanged(nameof(LoadedDurationSeconds));
                OnPropertyChanged(nameof(EffectiveMaxDuration));
                OnPropertyChanged(nameof(LoadedDurationText));
                OnPropertyChanged(nameof(DurationLabel));
                OnPropertyChanged(nameof(LoadedHeaderSummary));
                OnPropertyChanged(nameof(SelectionRangeSummary));
                OnPropertyChanged(nameof(LoopDurationText));
                OnPropertyChanged(nameof(SelectionStartSeconds));
                OnPropertyChanged(nameof(SelectionEndSeconds));
                OnPropertyChanged(nameof(SelectionStartText));
                OnPropertyChanged(nameof(SelectionEndText));
            }
        }
    }

    public double LoadedDurationSeconds => Math.Max(0.0, LoadedDuration.TotalSeconds);
    public double EffectiveMaxDuration => Math.Max(0.1, LoadedDuration.TotalSeconds);
    public string LoadedDurationText => FormatTime(LoadedDuration);

    public bool HasLoadedAudio
    {
        get => _hasLoadedAudio;
        private set
        {
            if (SetProperty(ref _hasLoadedAudio, value))
            {
                OnPropertyChanged(nameof(LoadedHeaderSummary));
                OnPropertyChanged(nameof(DurationLabel));
                OnPropertyChanged(nameof(SampleRateChannelsLabel));
                OnPropertyChanged(nameof(IsSelectionValid));
            }
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value);
    }

    public bool IsPreviewPlaying
    {
        get => _isPreviewPlaying;
        private set
        {
            if (SetProperty(ref _isPreviewPlaying, value))
            {
                OnPropertyChanged(nameof(PreviewButtonText));
            }
        }
    }

    public string PreviewButtonText => IsPreviewPlaying ? "停止试听" : "安全试听 (1%)";

    public string SafePreviewStatusText => $"安全音量上限: 1% (内部限幅 {SafePreviewVolumeCap:P0} · 不修改系统音量)";

    public string PreviewPositionText
    {
        get => _previewPositionText;
        private set => SetProperty(ref _previewPositionText, value);
    }

    public IReadOnlyList<float> WaveformPeaks
    {
        get => _waveformPeaks;
        private set => SetProperty(ref _waveformPeaks, value);
    }

    public IReadOnlyList<float> WaveformRms
    {
        get => _waveformRms;
        private set => SetProperty(ref _waveformRms, value);
    }

    public IReadOnlyList<WaveformRenderer.PeakPair> LeftWaveformPeaks
    {
        get => _leftWaveformPeaks;
        private set => SetProperty(ref _leftWaveformPeaks, value);
    }

    public IReadOnlyList<WaveformRenderer.PeakPair> RightWaveformPeaks
    {
        get => _rightWaveformPeaks;
        private set => SetProperty(ref _rightWaveformPeaks, value);
    }

    public IReadOnlyList<float> LeftWaveformRms
    {
        get => _leftWaveformRms;
        private set => SetProperty(ref _leftWaveformRms, value);
    }

    public IReadOnlyList<float> RightWaveformRms
    {
        get => _rightWaveformRms;
        private set => SetProperty(ref _rightWaveformRms, value);
    }

    public ObservableCollection<WaveformOverviewBar> OverviewBars
    {
        get => _overviewBars;
        private set => SetProperty(ref _overviewBars, value);
    }

    public double PreviewPositionSeconds
    {
        get => _previewPositionSeconds;
        set => SetProperty(ref _previewPositionSeconds, Math.Max(0.0, value));
    }

    public double PreviewProgressRatio
    {
        get => _previewProgressRatio;
        private set => SetProperty(ref _previewProgressRatio, Math.Clamp(value, 0.0, 1.0));
    }

    public TimeSpan? MarkerA
    {
        get => _markerA;
        set
        {
            TimeSpan? normalized = NormalizeMarker(value);
            if (SetProperty(ref _markerA, normalized))
            {
                OnPropertyChanged(nameof(MarkerAText));
                OnPropertyChanged(nameof(SelectionStartSeconds));
                OnPropertyChanged(nameof(SelectionStartText));
                OnPropertyChanged(nameof(LoopDurationText));
                OnPropertyChanged(nameof(SelectionRangeSummary));
                OnPropertyChanged(nameof(IsSelectionValid));
                UpdateOverviewSelectionHighlight();
            }
        }
    }

    public TimeSpan? MarkerB
    {
        get => _markerB;
        set
        {
            TimeSpan? normalized = NormalizeMarker(value);
            if (SetProperty(ref _markerB, normalized))
            {
                OnPropertyChanged(nameof(MarkerBText));
                OnPropertyChanged(nameof(SelectionEndSeconds));
                OnPropertyChanged(nameof(SelectionEndText));
                OnPropertyChanged(nameof(LoopDurationText));
                OnPropertyChanged(nameof(SelectionRangeSummary));
                OnPropertyChanged(nameof(IsSelectionValid));
                UpdateOverviewSelectionHighlight();
            }
        }
    }

    public double SelectionStartSeconds
    {
        get => (MarkerA ?? TimeSpan.Zero).TotalSeconds;
        set => MarkerA = TimeSpan.FromSeconds(Math.Clamp(value, 0.0, LoadedDurationSeconds));
    }

    public double SelectionEndSeconds
    {
        get => (MarkerB ?? LoadedDuration).TotalSeconds;
        set => MarkerB = TimeSpan.FromSeconds(Math.Clamp(value, 0.0, LoadedDurationSeconds));
    }

    public string SelectionStartText => $"{SelectionStartSeconds:0.0}s";
    public string SelectionEndText => HasLoadedAudio ? $"{SelectionEndSeconds:0.0}s" : "0.0s";

    public string MarkerAText => MarkerA.HasValue ? FormatTime(MarkerA.Value) : "--:--.---";
    public string MarkerBText => MarkerB.HasValue ? FormatTime(MarkerB.Value) : "--:--.---";

    public bool IsSelectionValid =>
        HasLoadedAudio &&
        (!MarkerA.HasValue || !MarkerB.HasValue || MarkerB.Value > MarkerA.Value);

    public string SelectionRangeSummary
    {
        get
        {
            if (!HasLoadedAudio)
            {
                return "未加载音频";
            }
            if (MarkerA.HasValue && MarkerB.HasValue)
            {
                TimeSpan diff = MarkerB.Value - MarkerA.Value;
                if (diff.TotalMilliseconds > 0)
                {
                    return $"已选区间: {MarkerAText} → {MarkerBText} ({diff.TotalSeconds:0.00} s)";
                }
                return "选区无效 (终点 B 需大于起点 A)";
            }
            if (MarkerA.HasValue)
            {
                TimeSpan diff = LoadedDuration - MarkerA.Value;
                return $"起点 {MarkerAText} → 曲尾 ({Math.Max(0, diff.TotalSeconds):0.00} s)";
            }
            if (MarkerB.HasValue)
            {
                return $"曲首 → 终点 {MarkerBText} ({MarkerB.Value.TotalSeconds:0.00} s)";
            }
            return $"完整曲目 ({LoadedDuration.TotalSeconds:0.00} s)";
        }
    }

    public string LoopDurationText
    {
        get
        {
            if (MarkerA.HasValue && MarkerB.HasValue)
            {
                TimeSpan diff = MarkerB.Value - MarkerA.Value;
                if (diff.TotalMilliseconds > 0)
                {
                    return $"片段长度: {diff.TotalSeconds:0.00} 秒";
                }
                return "起点 A 需早于终点 B";
            }
            return HasLoadedAudio ? $"全曲时长: {LoadedDuration.TotalSeconds:0.00} 秒" : "未设定有效循环区间";
        }
    }

    public double FadeInSeconds
    {
        get => _fadeInSeconds;
        set
        {
            double clamped = Math.Clamp(Math.Round(value, 1), 0.0, 15.0);
            if (SetProperty(ref _fadeInSeconds, clamped))
            {
                OnPropertyChanged(nameof(FadeInText));
            }
        }
    }

    public string FadeInText => $"{FadeInSeconds:0.0} s";

    public double FadeOutSeconds
    {
        get => _fadeOutSeconds;
        set
        {
            double clamped = Math.Clamp(Math.Round(value, 1), 0.0, 15.0);
            if (SetProperty(ref _fadeOutSeconds, clamped))
            {
                OnPropertyChanged(nameof(FadeOutText));
            }
        }
    }

    public string FadeOutText => $"{FadeOutSeconds:0.0} s";

    public int FadeCurveIndex
    {
        get => _fadeCurveIndex;
        set => SetProperty(ref _fadeCurveIndex, Math.Clamp(value, 0, FadeCurveOptions.Count - 1));
    }

    public string FadeCurveKey => _fadeCurveIndex switch
    {
        1 => "scurve",
        2 => "exponential",
        _ => "linear"
    };

    public double NormalizeTargetDbfs
    {
        get => _normalizeTargetDbfs;
        set
        {
            double clamped = Math.Clamp(Math.Round(value, 1), -24.0, 0.0);
            if (SetProperty(ref _normalizeTargetDbfs, clamped))
            {
                OnPropertyChanged(nameof(NormalizeTargetText));
            }
        }
    }

    public string NormalizeTargetText => $"{NormalizeTargetDbfs:0.0} dBFS";

    public bool ApplyDspOnExport
    {
        get => _applyDspOnExport;
        set => SetProperty(ref _applyDspOnExport, value);
    }

    public string ExportFormat
    {
        get => _exportFormat;
        set
        {
            string normalized = string.Equals(value, "FLAC", StringComparison.OrdinalIgnoreCase) ? "FLAC" : "WAV";
            if (SetProperty(ref _exportFormat, normalized))
            {
                OnPropertyChanged(nameof(IsFlacExport));
                OnPropertyChanged(nameof(ExportButtonText));
            }
        }
    }

    public bool IsFlacExport => string.Equals(ExportFormat, "FLAC", StringComparison.OrdinalIgnoreCase);
    public string ExportButtonText => IsFlacExport ? "导出 FLAC" : "导出 WAV";

    public double ExportProgress
    {
        get => _exportProgress;
        private set => SetProperty(ref _exportProgress, value);
    }

    public double PlaybackSpeed
    {
        get => _playbackSpeed;
        set
        {
            double clamped = Math.Clamp(Math.Round(value, 2), 0.5, 2.0);
            if (SetProperty(ref _playbackSpeed, clamped))
            {
                _engine.SetPlaybackSpeed(clamped);
                _previewPlayer.LiveRadius.Speed = clamped;
                OnPropertyChanged(nameof(PlaybackSpeedText));
            }
        }
    }

    public string PlaybackSpeedText => $"{PlaybackSpeed:0.00}x";

    public double PitchSemitones
    {
        get => _pitchSemitones;
        set
        {
            double clamped = Math.Clamp(Math.Round(value * 2.0) / 2.0, -12.0, 12.0);
            if (SetProperty(ref _pitchSemitones, clamped))
            {
                _engine.SetPitchShiftSemitones(clamped);
                _previewPlayer.LiveRadius.PitchSemitones = clamped;
                OnPropertyChanged(nameof(PitchSemitonesText));
            }
        }
    }

    public string PitchSemitonesText => $"{PitchSemitones:+0.0;-0.0;0.0} st";

    public int SelectedInsightPresetIndex
    {
        get => _selectedInsightPresetIndex;
        set
        {
            int idx = Math.Clamp(value, 0, InsightPresetOptions.Count - 1);
            if (SetProperty(ref _selectedInsightPresetIndex, idx))
            {
                InsightProAnalyzer.Shared.TargetPreset = idx switch
                {
                    1 => InsightTargetPreset.AppleMinus16,
                    2 => InsightTargetPreset.EbuR128Minus23,
                    3 => InsightTargetPreset.AtscA85Minus24,
                    4 => InsightTargetPreset.CdLoudMinus9,
                    _ => InsightTargetPreset.StreamingMinus14
                };
                OnPropertyChanged(nameof(InsightTargetLufs));
                RefreshInsightMetrics();
            }
        }
    }

    public double InsightTargetLufs => SelectedInsightPresetIndex switch
    {
        1 => -16.0,
        2 => -23.0,
        3 => -24.0,
        4 => -9.0,
        _ => -14.0
    };

    public string InsightMomentaryText
    {
        get => _insightMomentaryText;
        private set => SetProperty(ref _insightMomentaryText, value);
    }

    public string InsightShortTermText
    {
        get => _insightShortTermText;
        private set => SetProperty(ref _insightShortTermText, value);
    }

    public string InsightIntegratedText
    {
        get => _insightIntegratedText;
        private set => SetProperty(ref _insightIntegratedText, value);
    }

    public string InsightLraText
    {
        get => _insightLraText;
        private set => SetProperty(ref _insightLraText, value);
    }

    public string InsightTruePeakText
    {
        get => _insightTruePeakText;
        private set => SetProperty(ref _insightTruePeakText, value);
    }

    public string InsightCorrelationText
    {
        get => _insightCorrelationText;
        private set => SetProperty(ref _insightCorrelationText, value);
    }

    public string InsightStereoWidthText
    {
        get => _insightStereoWidthText;
        private set => SetProperty(ref _insightStereoWidthText, value);
    }

    public bool EditorEqEnabled
    {
        get => _editorEqEnabled;
        set
        {
            if (SetProperty(ref _editorEqEnabled, value))
            {
                SyncEqToEngineAndPreview();
            }
        }
    }

    public double EditorEqPreampDb
    {
        get => _editorEqPreampDb;
        set
        {
            double c = Math.Clamp(Math.Round(value, 1), -12.0, 12.0);
            if (SetProperty(ref _editorEqPreampDb, c))
            {
                OnPropertyChanged(nameof(EditorEqPreampText));
                SyncEqToEngineAndPreview();
            }
        }
    }

    public string EditorEqPreampText => $"{EditorEqPreampDb:+0.0;-0.0;0.0} dB";
    public IReadOnlyList<double> EditorEqBandGains => _editorEqBandGains;

    public int SelectedEqPresetIndex
    {
        get => _selectedEqPresetIndex;
        set
        {
            int idx = Math.Clamp(value, 0, EqPresetOptions.Count - 1);
            if (SetProperty(ref _selectedEqPresetIndex, idx))
            {
                ApplyEqPreset(idx);
            }
        }
    }

    public double EqBand0 { get => _editorEqBandGains[0]; set => SetEqBandGain(0, value); }
    public double EqBand1 { get => _editorEqBandGains[1]; set => SetEqBandGain(1, value); }
    public double EqBand2 { get => _editorEqBandGains[2]; set => SetEqBandGain(2, value); }
    public double EqBand3 { get => _editorEqBandGains[3]; set => SetEqBandGain(3, value); }
    public double EqBand4 { get => _editorEqBandGains[4]; set => SetEqBandGain(4, value); }
    public double EqBand5 { get => _editorEqBandGains[5]; set => SetEqBandGain(5, value); }
    public double EqBand6 { get => _editorEqBandGains[6]; set => SetEqBandGain(6, value); }
    public double EqBand7 { get => _editorEqBandGains[7]; set => SetEqBandGain(7, value); }
    public double EqBand8 { get => _editorEqBandGains[8]; set => SetEqBandGain(8, value); }
    public double EqBand9 { get => _editorEqBandGains[9]; set => SetEqBandGain(9, value); }

    public bool ReverbEnabled
    {
        get => _reverbEnabled;
        set
        {
            if (SetProperty(ref _reverbEnabled, value))
            {
                SyncEffectsToEngineAndPreview();
            }
        }
    }

    public double ReverbMix
    {
        get => _reverbMix;
        set
        {
            double c = Math.Clamp(Math.Round(value, 2), 0.0, 1.0);
            if (SetProperty(ref _reverbMix, c))
            {
                OnPropertyChanged(nameof(ReverbMixText));
                SyncEffectsToEngineAndPreview();
            }
        }
    }

    public string ReverbMixText => $"{ReverbMix * 100:0}%";

    public string SelectedReverbPreset
    {
        get => _selectedReverbPreset;
        set
        {
            if (SetProperty(ref _selectedReverbPreset, string.IsNullOrWhiteSpace(value) ? "大厅" : value))
            {
                SyncEffectsToEngineAndPreview();
            }
        }
    }

    public double SpatialWidth
    {
        get => _spatialWidth;
        set
        {
            double c = Math.Clamp(Math.Round(value, 2), 0.0, 1.5);
            if (SetProperty(ref _spatialWidth, c))
            {
                OnPropertyChanged(nameof(SpatialWidthText));
                SyncEffectsToEngineAndPreview();
            }
        }
    }

    public string SpatialWidthText => $"{SpatialWidth * 100:0}%";

    public double SpatialModulation
    {
        get => _spatialModulation;
        set
        {
            double c = Math.Clamp(Math.Round(value, 2), 0.0, 1.0);
            if (SetProperty(ref _spatialModulation, c))
            {
                OnPropertyChanged(nameof(SpatialModulationText));
                SyncEffectsToEngineAndPreview();
            }
        }
    }

    public string SpatialModulationText => $"{SpatialModulation * 100:0}%";

    public double SpatialPredelayMs
    {
        get => _spatialPredelayMs;
        set
        {
            double c = Math.Clamp(Math.Round(value, 1), 0.0, 120.0);
            if (SetProperty(ref _spatialPredelayMs, c))
            {
                OnPropertyChanged(nameof(SpatialPredelayText));
                SyncEffectsToEngineAndPreview();
            }
        }
    }

    public string SpatialPredelayText => $"{SpatialPredelayMs:0.0} ms";

    public double PeakLevelLeft
    {
        get => _peakLevelLeft;
        private set => SetProperty(ref _peakLevelLeft, value);
    }

    public double PeakLevelRight
    {
        get => _peakLevelRight;
        private set => SetProperty(ref _peakLevelRight, value);
    }

    public double RmsLevel
    {
        get => _rmsLevel;
        private set => SetProperty(ref _rmsLevel, value);
    }

    public string ExportStatus
    {
        get => _exportStatus;
        private set => SetProperty(ref _exportStatus, value);
    }

    public EditorViewModel(AudioEngine engine, SettingsService? settings)
    {
        _engine = engine;
        _settings = settings;
        _previewPlayer.Volume = SafePreviewVolumeCap;
        _previewPlayer.PlaybackStopped += OnPreviewPlaybackStopped;

        AppSettings? saved = _settings?.Load();
        if (saved != null)
        {
            if (saved.EqGains != null && saved.EqGains.Length >= 10)
            {
                Array.Copy(saved.EqGains, _editorEqBandGains, 10);
            }
            _reverbEnabled = saved.ReverbEnabled;
            _reverbMix = saved.ReverbMix;
            _selectedReverbPreset = string.IsNullOrWhiteSpace(saved.ReverbPreset) ? "大厅" : saved.ReverbPreset;
            _spatialWidth = saved.SpatialWidth;
            _spatialModulation = saved.SpatialModulation;
            _spatialPredelayMs = saved.SpatialPredelayMs;
            _playbackSpeed = Math.Clamp(saved.PlaybackSpeed, 0.5, 2.0);
            _pitchSemitones = Math.Clamp(saved.PitchShiftSemitones, -12.0, 12.0);

            if (saved.Vst3Plugins != null)
            {
                foreach (Vst3PluginState vst in saved.Vst3Plugins)
                {
                    Vst3Plugins.Add(new EditorVst3Item(vst, OnVst3ItemChanged));
                }
            }
        }
        Vst3Plugins.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasVst3Plugins));
            OnPropertyChanged(nameof(HasNoVst3Plugins));
            OnPropertyChanged(nameof(Vst3CountText));
            OnPropertyChanged(nameof(ActiveVst3Count));
        };
        InitializeParametricEqBands();

        // Populate system VST3 catalog via lightweight filesystem/metadata scan without loading native binaries.
        _ = EnsureVst3CatalogLoadedAsync(forceRescan: false);

        _meterTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(50)
        };
        _meterTimer.Tick += OnMeterTick;
        _meterTimer.Start();
    }

    public void LoadCurrentTrack()
    {
        _ = LoadCurrentTrackAsync();
    }

    public async Task LoadCurrentTrackAsync()
    {
        Track? track = _engine.CurrentTrack;
        if (track == null || string.IsNullOrWhiteSpace(track.FilePath))
        {
            ExportStatus = Loc.T("当前没有正在播放的曲目");
            return;
        }

        await LoadFileAsync(track.FilePath, track.DisplayTitle);
    }

    public void LoadFile(string path)
    {
        _ = LoadFileAsync(path);
    }

    public async Task LoadFileAsync(string path, string? displayTitle = null)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        StopPreview();
        IsBusy = true;
        ExportStatus = Loc.T("正在读取…");

        try
        {
            var result = await Task.Run(() =>
            {
                var (samples, format) = AudioEditService.LoadWav(path);
                int ch = Math.Max(1, format.Channels);
                int sr = Math.Max(8000, format.SampleRate);
                var (left, right, leftRms, rightRms) = WaveformRenderer.ComputeStereoPeaksAndRms(samples, ch, OverviewBucketCount);

                float[] peaks = new float[left.Count];
                float[] rms = new float[left.Count];
                for (int i = 0; i < left.Count; i++)
                {
                    float pL = Math.Max(Math.Abs(left[i].Min), Math.Abs(left[i].Max));
                    float pR = i < right.Count ? Math.Max(Math.Abs(right[i].Min), Math.Abs(right[i].Max)) : pL;
                    peaks[i] = Math.Clamp(Math.Max(pL, pR), 0f, 1f);

                    float rL = i < leftRms.Count ? leftRms[i] : 0f;
                    float rR = i < rightRms.Count ? rightRms[i] : rL;
                    rms[i] = Math.Clamp((rL + rR) * 0.5f, 0f, 1f);
                }

                return (samples, sr, ch, peaks, rms);
            });

            if (result.samples.Length == 0)
            {
                ExportStatus = Loc.F("无法读取该音频文件：{0}", Path.GetFileName(path));
                return;
            }

            _loadedSamples = result.samples;
            _sampleRate = result.sr;
            _channels = result.ch;
            LoadedFilePath = path;
            LoadedTrackTitle = string.IsNullOrWhiteSpace(displayTitle) ? Path.GetFileNameWithoutExtension(path) : displayTitle;
            TimeSpan duration = TimeSpan.FromSeconds((double)_loadedSamples.Length / _channels / _sampleRate);
            LoadedDuration = duration;
            HasLoadedAudio = true;

            string ext = Path.GetExtension(path).TrimStart('.').ToUpperInvariant();
            if (string.IsNullOrEmpty(ext)) ext = "PCM";
            LoadedFormatInfo = Loc.F("{0} · {1}Hz · {2}声道 · {3:F1}s", ext, _sampleRate, _channels, duration.TotalSeconds);

            _undoStack.Clear();
            _redoStack.Clear();
            RaiseUndoRedoChanged();

            RefreshWaveformVisuals(_loadedSamples, _channels, duration);
            UpdateInsightFromLoadedSamples();

            MarkerA = null;
            MarkerB = null;
            PreviewPositionSeconds = 0;
            PreviewProgressRatio = 0;
            PreviewPositionText = "0:00.000";
            ExportProgress = 0;
            ExportStatus = $"已载入: {LoadedTrackTitle} ({LoadedFormatInfo})";
        }
        catch (Exception ex)
        {
            ExportStatus = Loc.F("打开文件失败：{0}", ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void SetMarkerAAtCurrentPosition()
    {
        MarkerA = GetCurrentContextPosition();
        ApplyLoop();
    }

    public void SetMarkerBAtCurrentPosition()
    {
        MarkerB = GetCurrentContextPosition();
        ApplyLoop();
    }

    public void SetMarkerA(TimeSpan time)
    {
        MarkerA = time;
        ApplyLoop();
    }

    public void SetMarkerB(TimeSpan time)
    {
        MarkerB = time;
        ApplyLoop();
    }

    public void NudgeMarkerA(double deltaSeconds)
    {
        TimeSpan basePos = MarkerA ?? TimeSpan.Zero;
        MarkerA = basePos + TimeSpan.FromSeconds(deltaSeconds);
        ApplyLoop();
    }

    public void NudgeMarkerB(double deltaSeconds)
    {
        TimeSpan basePos = MarkerB ?? (HasLoadedAudio ? LoadedDuration : _engine.Duration);
        MarkerB = basePos + TimeSpan.FromSeconds(deltaSeconds);
        ApplyLoop();
    }

    public void ClearLoop()
    {
        MarkerA = null;
        MarkerB = null;
        _engine.SetAbLoop(null, null);
        ExportStatus = "已清除 A-B 片段区间";
    }

    public void ApplyLoop()
    {
        if (MarkerA.HasValue && MarkerB.HasValue && MarkerB.Value > MarkerA.Value)
        {
            if (_engine.CurrentTrack != null &&
                (string.IsNullOrEmpty(LoadedFilePath) ||
                 string.Equals(_engine.CurrentTrack.FilePath, LoadedFilePath, StringComparison.OrdinalIgnoreCase)))
            {
                _engine.SetAbLoop(MarkerA.Value, MarkerB.Value);
            }
            ExportStatus = $"已锁定 A-B 区间: {MarkerAText} → {MarkerBText}";
        }
    }

    public void TogglePreview()
    {
        if (IsPreviewPlaying)
        {
            StopPreview();
        }
        else
        {
            PreviewSelection();
        }
    }

    public void PreviewSelection()
    {
        if (!HasLoadedAudio || _loadedSamples.Length == 0)
        {
            if (_engine.CurrentTrack != null)
            {
                _ = PreviewAfterLoadCurrentAsync();
                return;
            }
            ExportStatus = Loc.T("未加载音频文件，请先打开文件");
            return;
        }

        if (!TryGetEffectiveSelection(out TimeSpan start, out TimeSpan end, out string error))
        {
            ExportStatus = error;
            return;
        }

        try
        {
            StopPreview();

            long totalFrames = _loadedSamples.Length / Math.Max(1, _channels);
            long startFrame = Math.Clamp((long)(start.TotalSeconds * _sampleRate), 0L, totalFrames);
            long endFrame = Math.Clamp((long)(end.TotalSeconds * _sampleRate), 0L, totalFrames);
            if (endFrame <= startFrame)
            {
                ExportStatus = "预览失败: 有效采样区间为空";
                return;
            }

            float[] region = AudioEditService.Trim(_loadedSamples, _channels, startFrame, endFrame);
            if (FadeInSeconds > 0.0 || FadeOutSeconds > 0.0)
            {
                AudioEditService.ApplyFade(region, _channels, FadeInSeconds, FadeOutSeconds, _sampleRate, FadeCurveKey);
            }

            _previewSamples = region;
            _previewSampleRate = _sampleRate;
            _previewChannels = _channels;
            _previewOffset = start;
            _lastPreviewFeedFrame = -1;

            // Strict safety rule: enforce 1% internal volume cap, never touch Windows system volume
            _previewPlayer.Volume = SafePreviewVolumeCap;
            _previewPlayer.Load(_previewSamples, _previewSampleRate, _previewChannels);
            SyncPreviewDspChain();
            _previewPlayer.Volume = SafePreviewVolumeCap;
            _previewPlayer.Play();

            IsPreviewPlaying = true;
            ExportStatus = $"正在以 1% 安全音量试听: {FormatTime(start)} → {FormatTime(end)}";
        }
        catch (Exception ex)
        {
            IsPreviewPlaying = false;
            ExportStatus = $"试听失败: {ex.Message}";
        }
    }

    private async Task PreviewAfterLoadCurrentAsync()
    {
        await LoadCurrentTrackAsync();
        if (HasLoadedAudio)
        {
            PreviewSelection();
        }
    }

    public void StopPreview()
    {
        if (_previewPlayer.IsPlaying || IsPreviewPlaying)
        {
            _previewPlayer.Stop();
        }
        IsPreviewPlaying = false;
        _lastPreviewFeedFrame = -1;
        PreviewPositionSeconds = 0;
        PreviewProgressRatio = 0;
        PreviewPositionText = "0:00.000";
    }

    public string GetSuggestedExportFileName()
    {
        string baseTitle = HasLoadedAudio && !string.IsNullOrWhiteSpace(LoadedTrackTitle)
            ? LoadedTrackTitle
            : (_engine.CurrentTrack?.DisplayTitle ?? "FurinaAudio");

        foreach (char invalid in Path.GetInvalidFileNameChars())
        {
            baseTitle = baseTitle.Replace(invalid, '_');
        }

        return $"{baseTitle}_Cut_{DateTime.Now:yyyyMMdd_HHmmss}";
    }

    public async Task ExportSelectionAsync(string outputPath)
    {
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            return;
        }

        if (!HasLoadedAudio || _loadedSamples.Length == 0)
        {
            ExportStatus = Loc.T("未加载音频文件，请先打开文件");
            return;
        }

        if (!TryGetEffectiveSelection(out TimeSpan start, out TimeSpan end, out string error))
        {
            ExportStatus = error;
            return;
        }

        IsBusy = true;
        ExportProgress = 0;
        ExportStatus = "正在处理并导出音频片段…";

        try
        {
            long totalFrames = _loadedSamples.Length / Math.Max(1, _channels);
            long startFrame = Math.Clamp((long)(start.TotalSeconds * _sampleRate), 0L, totalFrames);
            long endFrame = Math.Clamp((long)(end.TotalSeconds * _sampleRate), 0L, totalFrames);

            float[] trimmed = await Task.Run(() => AudioEditService.Trim(_loadedSamples, _channels, startFrame, endFrame));
            if (trimmed.Length == 0)
            {
                ExportStatus = Loc.F("导出失败：{0}", "选区样本为空");
                return;
            }

            float[] processed = trimmed;
            if (ApplyDspOnExport)
            {
                RenderSettings renderSettings = BuildRenderSettings();
                IReadOnlyList<FurinaPlayerBiquadFilter>? bands = EditorEqEnabled && _parametricEqBands.Count > 0
                    ? _parametricEqBands
                    : (_engine.DspChain?.Eq is { Enabled: true } eq ? eq.UserBands : null);
                double preampDb = EditorEqEnabled ? EditorEqPreampDb : 0.0;

                var progress = new Progress<RenderProgress>(p =>
                {
                    ExportProgress = Math.Clamp(p.Fraction * 85.0, 0.0, 85.0);
                });

                RenderResult rendered = await Task.Run(() =>
                    OfflineEffectRenderer.RenderSamplesWithParametricEqAsync(
                        trimmed,
                        _sampleRate,
                        _channels,
                        renderSettings,
                        bands,
                        preampDb,
                        progress,
                        CancellationToken.None));
                processed = rendered.Samples;
            }

            if (FadeInSeconds > 0.0 || FadeOutSeconds > 0.0)
            {
                await Task.Run(() => AudioEditService.ApplyFade(processed, _channels, FadeInSeconds, FadeOutSeconds, _sampleRate, FadeCurveKey));
            }

            ExportProgress = 90;

            bool writeFlac = outputPath.EndsWith(".flac", StringComparison.OrdinalIgnoreCase) ||
                             (IsFlacExport && !outputPath.EndsWith(".wav", StringComparison.OrdinalIgnoreCase));

            if (writeFlac)
            {
                await Task.Run(() => ExportFlac16Bit(outputPath, processed, _sampleRate, _channels));
            }
            else
            {
                await Task.Run(() => AudioEditService.ExportWav(outputPath, processed, _sampleRate, _channels));
            }

            ExportProgress = 100;
            ExportStatus = Loc.F("已导出: {0}", Path.GetFileName(outputPath));
        }
        catch (Exception ex)
        {
            ExportStatus = Loc.F("导出失败：{0}", ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private RenderSettings BuildRenderSettings()
    {
        AppSettings? s = _settings?.Load();
        var timbre = s == null
            ? new TimbreSettings()
            : new TimbreSettings
            {
                Bass = s.TimbreBass,
                Midrange = s.TimbreMidrange,
                Treble = s.TimbreTreble,
                Thickness = s.TimbreThickness,
                Clarity = s.TimbreClarity,
                Soundstage = s.TimbreSoundstage
            };

        double[] eqGains = EditorEqEnabled ? (double[])_editorEqBandGains.Clone() : new double[10];
        var spatial = new SpatialParameters(SpatialWidth, SpatialModulation, SpatialPredelayMs);
        var vstList = Vst3Plugins.Select(v => v.ToState()).ToList();

        return new RenderSettings(
            eqGains,
            ReverbEnabled,
            ReverbMix,
            SelectedReverbPreset,
            timbre,
            spatial,
            vstList);
    }

    private bool TryGetEffectiveSelection(out TimeSpan start, out TimeSpan end, out string error)
    {
        start = MarkerA ?? TimeSpan.Zero;
        end = MarkerB ?? LoadedDuration;

        if (end <= start)
        {
            error = "导出失败: 终点 B 必须大于起点 A";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private TimeSpan GetCurrentContextPosition()
    {
        if (IsPreviewPlaying && _previewPlayer.IsPlaying)
        {
            return _previewOffset + _previewPlayer.Position;
        }

        if (_engine.CurrentTrack != null)
        {
            return _engine.Position;
        }

        return TimeSpan.Zero;
    }

    private TimeSpan? NormalizeMarker(TimeSpan? marker)
    {
        if (!marker.HasValue) return null;
        TimeSpan val = marker.Value;
        if (val < TimeSpan.Zero) val = TimeSpan.Zero;
        if (HasLoadedAudio && LoadedDuration > TimeSpan.Zero && val > LoadedDuration)
        {
            val = LoadedDuration;
        }
        return val;
    }

    private void UpdateOverviewSelectionHighlight()
    {
        if (OverviewBars.Count == 0 || !HasLoadedAudio) return;

        bool hasExplicitRange = MarkerA.HasValue || MarkerB.HasValue;
        double startSec = (MarkerA ?? TimeSpan.Zero).TotalSeconds;
        double endSec = (MarkerB ?? LoadedDuration).TotalSeconds;

        for (int i = 0; i < OverviewBars.Count; i++)
        {
            WaveformOverviewBar bar = OverviewBars[i];
            bar.IsInSelection = hasExplicitRange && endSec > startSec &&
                                bar.TimeSeconds >= startSec && bar.TimeSeconds <= endSec;
        }
    }

    public void SelectCategory(string? key)
    {
        ActiveCategory = string.IsNullOrWhiteSpace(key) ? "waveform" : key;
        if (IsVstTab && !_vst3CatalogScanned)
        {
            _ = EnsureVst3CatalogLoadedAsync(forceRescan: false);
        }
    }

    public void SetSelectionRange(double startSeconds, double endSeconds)
    {
        if (!HasLoadedAudio) return;
        double maxSec = LoadedDurationSeconds;
        double s = Math.Clamp(Math.Min(startSeconds, endSeconds), 0.0, maxSec);
        double e = Math.Clamp(Math.Max(startSeconds, endSeconds), 0.0, maxSec);
        MarkerA = TimeSpan.FromSeconds(s);
        MarkerB = TimeSpan.FromSeconds(e);
        ApplyLoop();
    }

    public void ClearSelection()
    {
        ClearLoop();
    }

    public void SeekPreview(double targetSeconds)
    {
        if (!HasLoadedAudio || _loadedSamples.Length == 0) return;
        double clamped = Math.Clamp(targetSeconds, 0.0, LoadedDurationSeconds);
        PreviewPositionSeconds = clamped;
        PreviewProgressRatio = LoadedDurationSeconds > 0 ? clamped / LoadedDurationSeconds : 0.0;
        PreviewPositionText = FormatTime(TimeSpan.FromSeconds(clamped));

        if (IsPreviewPlaying)
        {
            long totalFrames = _loadedSamples.Length / Math.Max(1, _channels);
            long startFrame = Math.Clamp((long)(clamped * _sampleRate), 0L, Math.Max(0, totalFrames - 1));
            long endFrame = Math.Clamp((long)((MarkerB ?? LoadedDuration).TotalSeconds * _sampleRate), startFrame + 1, totalFrames);
            if (endFrame > startFrame)
            {
                float[] region = AudioEditService.Trim(_loadedSamples, _channels, startFrame, endFrame);
                _previewPlayer.Stop();
                _previewSamples = region;
                _previewSampleRate = _sampleRate;
                _previewChannels = _channels;
                _previewOffset = TimeSpan.FromSeconds(clamped);
                _lastPreviewFeedFrame = -1;
                _previewPlayer.Volume = SafePreviewVolumeCap;
                _previewPlayer.Load(_previewSamples, _previewSampleRate, _previewChannels);
                SyncPreviewDspChain();
                _previewPlayer.Volume = SafePreviewVolumeCap;
                _previewPlayer.Play();
                IsPreviewPlaying = true;
            }
        }
    }

    private void RaiseUndoRedoChanged()
    {
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
    }

    private void PushUndoSnapshot()
    {
        if (_loadedSamples.Length == 0) return;
        float[] copy = new float[_loadedSamples.Length];
        Array.Copy(_loadedSamples, copy, _loadedSamples.Length);
        _undoStack.Add(new EditSnapshot(copy, _sampleRate, _channels, MarkerA, MarkerB));
        if (_undoStack.Count > MaxUndoSteps)
        {
            _undoStack.RemoveAt(0);
        }
        _redoStack.Clear();
        RaiseUndoRedoChanged();
    }

    private void ApplySamplesState(float[] samples, int sampleRate, int channels, TimeSpan? markerA, TimeSpan? markerB, string statusMessage)
    {
        StopPreview();
        _loadedSamples = samples;
        _sampleRate = sampleRate;
        _channels = channels;
        TimeSpan duration = TimeSpan.FromSeconds((double)_loadedSamples.Length / Math.Max(1, _channels) / Math.Max(1, _sampleRate));
        LoadedDuration = duration;
        HasLoadedAudio = _loadedSamples.Length > 0;
        LoadedFormatInfo = HasLoadedAudio
            ? Loc.F("{0} · {1}Hz · {2}声道 · {3:F1}s",
                Path.GetExtension(LoadedFilePath ?? ".pcm").TrimStart('.').ToUpperInvariant(),
                _sampleRate, _channels, duration.TotalSeconds)
            : "--";

        RefreshWaveformVisuals(_loadedSamples, _channels, duration);
        UpdateInsightFromLoadedSamples();

        MarkerA = markerA;
        MarkerB = markerB;
        PreviewPositionSeconds = 0;
        PreviewProgressRatio = 0;
        PreviewPositionText = "0:00.000";
        ExportStatus = statusMessage;
    }

    private void RefreshWaveformVisuals(float[] samples, int channels, TimeSpan duration)
    {
        if (samples.Length == 0 || channels <= 0)
        {
            WaveformPeaks = Array.Empty<float>();
            WaveformRms = Array.Empty<float>();
            LeftWaveformPeaks = Array.Empty<WaveformRenderer.PeakPair>();
            RightWaveformPeaks = Array.Empty<WaveformRenderer.PeakPair>();
            LeftWaveformRms = Array.Empty<float>();
            RightWaveformRms = Array.Empty<float>();
            OverviewBars = new ObservableCollection<WaveformOverviewBar>();
            return;
        }

        var (leftPeaks, rightPeaks, leftRms, rightRms) = WaveformRenderer.ComputeStereoPeaksAndRms(samples, channels, StereoWaveformBuckets);
        LeftWaveformPeaks = leftPeaks;
        RightWaveformPeaks = rightPeaks;
        LeftWaveformRms = leftRms;
        RightWaveformRms = rightRms;

        var overview = WaveformRenderer.ComputeStereoPeaksAndRms(samples, channels, OverviewBucketCount);
        int count = Math.Min(overview.left.Count, overview.leftRms.Count);
        var peaks = new float[count];
        var rms = new float[count];
        var bars = new ObservableCollection<WaveformOverviewBar>();
        for (int i = 0; i < count; i++)
        {
            float pL = Math.Max(Math.Abs(overview.left[i].Min), Math.Abs(overview.left[i].Max));
            float pR = i < overview.right.Count ? Math.Max(Math.Abs(overview.right[i].Min), Math.Abs(overview.right[i].Max)) : pL;
            peaks[i] = Math.Max(pL, pR);
            float rL = overview.leftRms[i];
            float rR = i < overview.rightRms.Count ? overview.rightRms[i] : rL;
            rms[i] = (rL + rR) * 0.5f;

            double sec = count > 0 ? duration.TotalSeconds * i / count : 0.0;
            double peakH = 4.0 + peaks[i] * 68.0;
            double rmsH = 2.0 + rms[i] * 64.0;
            bars.Add(new WaveformOverviewBar(i, sec, peakH, rmsH, FormatTime(TimeSpan.FromSeconds(sec))));
        }
        WaveformPeaks = peaks;
        WaveformRms = rms;
        OverviewBars = bars;
    }

    public void Undo()
    {
        if (_undoStack.Count == 0)
        {
            ExportStatus = "没有可撤销的编辑步骤";
            return;
        }
        EditSnapshot snap = _undoStack[^1];
        _undoStack.RemoveAt(_undoStack.Count - 1);

        if (_loadedSamples.Length > 0)
        {
            float[] cur = new float[_loadedSamples.Length];
            Array.Copy(_loadedSamples, cur, _loadedSamples.Length);
            _redoStack.Add(new EditSnapshot(cur, _sampleRate, _channels, MarkerA, MarkerB));
        }

        ApplySamplesState(snap.Samples, snap.SampleRate, snap.Channels, snap.MarkerA, snap.MarkerB, "已撤销上一步编辑");
        RaiseUndoRedoChanged();
    }

    public void Redo()
    {
        if (_redoStack.Count == 0)
        {
            ExportStatus = "没有可重做的编辑步骤";
            return;
        }
        EditSnapshot snap = _redoStack[^1];
        _redoStack.RemoveAt(_redoStack.Count - 1);

        if (_loadedSamples.Length > 0)
        {
            float[] cur = new float[_loadedSamples.Length];
            Array.Copy(_loadedSamples, cur, _loadedSamples.Length);
            _undoStack.Add(new EditSnapshot(cur, _sampleRate, _channels, MarkerA, MarkerB));
        }

        ApplySamplesState(snap.Samples, snap.SampleRate, snap.Channels, snap.MarkerA, snap.MarkerB, "已重做编辑步骤");
        RaiseUndoRedoChanged();
    }

    public void TrimSelection()
    {
        if (!HasLoadedAudio || _loadedSamples.Length == 0)
        {
            ExportStatus = Loc.T("未加载音频文件，请先打开文件");
            return;
        }
        if (!TryGetEffectiveSelection(out TimeSpan start, out TimeSpan end, out string error))
        {
            ExportStatus = error;
            return;
        }

        long totalFrames = _loadedSamples.Length / Math.Max(1, _channels);
        long startFrame = Math.Clamp((long)(start.TotalSeconds * _sampleRate), 0L, totalFrames);
        long endFrame = Math.Clamp((long)(end.TotalSeconds * _sampleRate), 0L, totalFrames);
        if (endFrame <= startFrame)
        {
            ExportStatus = "裁剪失败: 选区不能为空";
            return;
        }

        float[] trimmed = AudioEditService.Trim(_loadedSamples, _channels, startFrame, endFrame);
        if (trimmed.Length == 0)
        {
            ExportStatus = "裁剪失败: 有效样本为空";
            return;
        }

        PushUndoSnapshot();
        ApplySamplesState(trimmed, _sampleRate, _channels, null, null,
            $"已裁剪选区 ({FormatTime(start)} → {FormatTime(end)})");
    }

    public void CutSelection()
    {
        if (!HasLoadedAudio || _loadedSamples.Length == 0)
        {
            ExportStatus = Loc.T("未加载音频文件，请先打开文件");
            return;
        }
        if (!TryGetEffectiveSelection(out TimeSpan start, out TimeSpan end, out string error))
        {
            ExportStatus = error;
            return;
        }

        long totalFrames = _loadedSamples.Length / Math.Max(1, _channels);
        long startFrame = Math.Clamp((long)(start.TotalSeconds * _sampleRate), 0L, totalFrames);
        long endFrame = Math.Clamp((long)(end.TotalSeconds * _sampleRate), 0L, totalFrames);
        if (startFrame == 0 && endFrame >= totalFrames)
        {
            ExportStatus = "删除失败: 不能删除整首曲目，请缩小选区";
            return;
        }

        float[] cut = AudioEditService.CutSelection(_loadedSamples, _channels, startFrame, endFrame);
        if (cut.Length == 0)
        {
            ExportStatus = "删除失败: 剩余音频为空";
            return;
        }

        PushUndoSnapshot();
        ApplySamplesState(cut, _sampleRate, _channels, null, null,
            $"已删除选区 ({FormatTime(start)} → {FormatTime(end)})");
    }

    public void ApplyFadeToLoaded()
    {
        if (!HasLoadedAudio || _loadedSamples.Length == 0)
        {
            ExportStatus = Loc.T("未加载音频文件，请先打开文件");
            return;
        }
        if (FadeInSeconds <= 0.0 && FadeOutSeconds <= 0.0)
        {
            ExportStatus = "请先设置淡入或淡出时长 (> 0s)";
            return;
        }

        PushUndoSnapshot();
        float[] updated = new float[_loadedSamples.Length];
        Array.Copy(_loadedSamples, updated, _loadedSamples.Length);
        AudioEditService.ApplyFade(updated, _channels, FadeInSeconds, FadeOutSeconds, _sampleRate, FadeCurveKey);
        ApplySamplesState(updated, _sampleRate, _channels, MarkerA, MarkerB,
            $"已应用{FadeCurveOptions[FadeCurveIndex]}淡入 {FadeInSeconds:0.1}s / 淡出 {FadeOutSeconds:0.1}s");
    }

    public void NormalizeLoadedPeak()
    {
        if (!HasLoadedAudio || _loadedSamples.Length == 0)
        {
            ExportStatus = Loc.T("未加载音频文件，请先打开文件");
            return;
        }

        PushUndoSnapshot();
        float[] updated = new float[_loadedSamples.Length];
        Array.Copy(_loadedSamples, updated, _loadedSamples.Length);
        AudioEditService.NormalizePeak(updated, NormalizeTargetDbfs);
        ApplySamplesState(updated, _sampleRate, _channels, MarkerA, MarkerB,
            $"已完成峰值标准化 → {NormalizeTargetDbfs:0.0} dBFS");
    }

    public void NormalizeLoadedRms()
    {
        if (!HasLoadedAudio || _loadedSamples.Length == 0)
        {
            ExportStatus = Loc.T("未加载音频文件，请先打开文件");
            return;
        }

        PushUndoSnapshot();
        float[] updated = new float[_loadedSamples.Length];
        Array.Copy(_loadedSamples, updated, _loadedSamples.Length);
        AudioEditService.NormalizeRms(updated, NormalizeTargetDbfs);
        ApplySamplesState(updated, _sampleRate, _channels, MarkerA, MarkerB,
            $"已完成 RMS 响度标准化 → {NormalizeTargetDbfs:0.0} LUFS");
    }

    public async Task ApplyDspToLoadedAsync()
    {
        if (!HasLoadedAudio || _loadedSamples.Length == 0)
        {
            ExportStatus = Loc.T("未加载音频文件，请先打开文件");
            return;
        }

        IsBusy = true;
        ExportProgress = 0;
        ExportStatus = "正在离线渲染均衡器与空间 DSP 效果到音轨…";

        try
        {
            PushUndoSnapshot();
            RenderSettings settings = BuildRenderSettings();
            IReadOnlyList<FurinaPlayerBiquadFilter>? bands = EditorEqEnabled && _parametricEqBands.Count > 0 ? _parametricEqBands : null;
            double preampDb = EditorEqEnabled ? EditorEqPreampDb : 0.0;

            float[] src = new float[_loadedSamples.Length];
            Array.Copy(_loadedSamples, src, _loadedSamples.Length);

            var progress = new Progress<RenderProgress>(p =>
            {
                ExportProgress = Math.Clamp(p.Fraction * 100.0, 0.0, 100.0);
            });

            RenderResult result = await Task.Run(() =>
                OfflineEffectRenderer.RenderSamplesWithParametricEqAsync(
                    src,
                    _sampleRate,
                    _channels,
                    settings,
                    bands,
                    preampDb,
                    progress,
                    CancellationToken.None));

            ApplySamplesState(result.Samples, _sampleRate, _channels, MarkerA, MarkerB,
                "已将当前 EQ / 空间 / VST3 DSP 效果链渲染到音频样本");
        }
        catch (Exception ex)
        {
            ExportStatus = $"应用 DSP 失败: {ex.Message}";
        }
        finally
        {
            ExportProgress = 0;
            IsBusy = false;
        }
    }

    public InsightProSnapshot GetCurrentInsightSnapshot() => InsightProAnalyzer.Shared.GetSnapshot();

    public void SetInsightTargetPreset(InsightTargetPreset preset)
    {
        InsightProAnalyzer.Shared.TargetPreset = preset;
        int idx = preset switch
        {
            InsightTargetPreset.AppleMinus16 => 1,
            InsightTargetPreset.EbuR128Minus23 => 2,
            InsightTargetPreset.AtscA85Minus24 => 3,
            InsightTargetPreset.CdLoudMinus9 => 4,
            InsightTargetPreset.Custom => 5,
            _ => 0
        };
        if (_selectedInsightPresetIndex != idx && idx < InsightPresetOptions.Count)
        {
            _selectedInsightPresetIndex = idx;
            OnPropertyChanged(nameof(SelectedInsightPresetIndex));
            OnPropertyChanged(nameof(InsightTargetLufs));
        }
        InsightProSnapshot snap = InsightProAnalyzer.Shared.GetSnapshot();
        ApplyInsightSnapshot(snap);
    }

    public void ResetEditorInsight()
    {
        InsightProAnalyzer.Shared.ResetIntegrated();
        if (HasLoadedAudio && _loadedSamples.Length > 0)
        {
            UpdateInsightFromLoadedSamples();
        }
        else
        {
            InsightMomentaryText = "-- LUFS";
            InsightShortTermText = "-- LUFS";
            InsightIntegratedText = "-- LUFS";
            InsightLraText = "-- LU";
            InsightTruePeakText = "-- dBTP";
            InsightCorrelationText = "--";
            InsightStereoWidthText = "--";
            InsightSnapshotUpdated?.Invoke(InsightProAnalyzer.Shared.GetSnapshot());
        }
        ExportStatus = "已重置 Insight Pro 响度积分与峰值保持";
    }

    public void UpdateInsightFromLoadedSamples()
    {
        if (!HasLoadedAudio || _loadedSamples.Length == 0)
        {
            InsightMomentaryText = "-- LUFS";
            InsightShortTermText = "-- LUFS";
            InsightIntegratedText = "-- LUFS";
            InsightLraText = "-- LU";
            InsightTruePeakText = "-- dBTP";
            InsightCorrelationText = "--";
            InsightStereoWidthText = "--";
            InsightSnapshotUpdated?.Invoke(InsightProAnalyzer.Shared.GetSnapshot());
            return;
        }

        int totalFrames = _loadedSamples.Length / Math.Max(1, _channels);
        int windowFrames = Math.Min(totalFrames, _sampleRate * 3);
        int startFrame = Math.Clamp((int)((MarkerA ?? TimeSpan.Zero).TotalSeconds * _sampleRate), 0, Math.Max(0, totalFrames - windowFrames));
        InsightProSnapshot snap = InsightProAnalyzer.Shared.AnalyzeWindow(_loadedSamples, _channels, _sampleRate, startFrame, windowFrames);
        ApplyInsightSnapshot(snap);
    }

    private void RefreshInsightMetrics()
    {
        InsightProSnapshot snap = InsightProAnalyzer.Shared.GetSnapshot();
        ApplyInsightSnapshot(snap);
    }

    private void ApplyInsightSnapshot(InsightProSnapshot snap)
    {
        InsightMomentaryText = snap.MomentaryLufs > -69.5f ? $"{snap.MomentaryLufs:0.0} LUFS" : "-∞ LUFS";
        InsightShortTermText = snap.ShortTermLufs > -69.5f ? $"{snap.ShortTermLufs:0.0} LUFS" : "-∞ LUFS";
        InsightIntegratedText = snap.IntegratedLufs > -69.5f ? $"{snap.IntegratedLufs:0.0} LUFS" : "-∞ LUFS";
        InsightLraText = $"{snap.LraLu:0.0} LU";
        InsightTruePeakText = $"{snap.TruePeakDbTp:0.0} dBTP";
        InsightCorrelationText = $"{snap.StereoCorrelation:+0.00;-0.00;0.00}";
        double widthPct = Math.Clamp((1.0 - snap.StereoCorrelation) * 50.0, 0.0, 100.0);
        InsightStereoWidthText = $"{widthPct:0}%";
        InsightSnapshotUpdated?.Invoke(snap);
    }

    public void SetEqBandGain(int index, double gainDb)
    {
        if (index < 0 || index >= 10) return;
        double clamped = Math.Clamp(Math.Round(gainDb, 1), -12.0, 12.0);
        if (Math.Abs(_editorEqBandGains[index] - clamped) < 0.05) return;

        double[] updated = (double[])_editorEqBandGains.Clone();
        updated[index] = clamped;
        _editorEqBandGains = updated;
        NotifyAllEqBandProperties();
        SyncEqToEngineAndPreview();
    }

    public void ApplyEqPreset(int presetIndex)
    {
        double[] gains = presetIndex switch
        {
            1 => new[] { -2.0, -1.0, 0.0, 1.5, 3.0, 3.5, 2.5, 1.5, 0.5, 0.0 },
            2 => new[] { 5.5, 4.5, 3.0, 1.0, 0.0, 0.0, 0.0, 0.5, 1.0, 1.5 },
            3 => new[] { 1.0, 0.5, 0.0, 0.0, 0.5, 1.0, 2.0, 3.5, 4.5, 5.0 },
            4 => new[] { 6.0, 5.0, 2.5, -1.0, -1.5, 0.0, 1.5, 2.5, 3.0, 2.5 },
            _ => new double[10]
        };
        _editorEqBandGains = gains;
        NotifyAllEqBandProperties();
        SyncEqToEngineAndPreview();
    }

    public void ResetEq()
    {
        _editorEqBandGains = new double[10];
        EditorEqPreampDb = 0.0;
        SelectedEqPresetIndex = 0;
        NotifyAllEqBandProperties();
        SyncEqToEngineAndPreview();
        ExportStatus = "已重置 10 段参数均衡器为平坦响应";
    }

    public void AutoMixAnalyzeTrack()
    {
        if (!HasLoadedAudio || _loadedSamples.Length == 0)
        {
            ExportStatus = "Mix Assistant 需要先载入音频才能分析频谱平衡";
            return;
        }

        InsightProSnapshot snap = InsightProAnalyzer.Shared.AnalyzeWindow(
            _loadedSamples, _channels, _sampleRate, 0, Math.Min(_loadedSamples.Length / Math.Max(1, _channels), _sampleRate * 4));
        float[] spec = snap.SpectrumDb;
        if (spec.Length >= 10)
        {
            double lowAvg = spec.Take(spec.Length / 4).Average();
            double midAvg = spec.Skip(spec.Length / 4).Take(spec.Length / 2).Average();
            double highAvg = spec.Skip(spec.Length * 3 / 4).Average();
            double target = (lowAvg + midAvg + highAvg) / 3.0;

            double lowAdj = Math.Clamp((target - lowAvg) * 0.25, -4.5, 4.5);
            double midAdj = Math.Clamp((target - midAvg) * 0.20, -3.5, 3.5);
            double highAdj = Math.Clamp((target - highAvg) * 0.25, -4.5, 4.5);

            _editorEqBandGains = new[]
            {
                Math.Round(lowAdj, 1),
                Math.Round(lowAdj * 0.8, 1),
                Math.Round(lowAdj * 0.5, 1),
                Math.Round(midAdj * 0.6, 1),
                Math.Round(midAdj, 1),
                Math.Round(midAdj * 0.8, 1),
                Math.Round(highAdj * 0.5, 1),
                Math.Round(highAdj * 0.8, 1),
                Math.Round(highAdj, 1),
                Math.Round(highAdj * 0.9, 1)
            };
            NotifyAllEqBandProperties();
            SyncEqToEngineAndPreview();
            ExportStatus = "Mix Assistant 已完成音轨频谱分析并生成平滑 AutoEQ 补偿曲线";
        }
    }

    private void NotifyAllEqBandProperties()
    {
        OnPropertyChanged(nameof(EditorEqBandGains));
        OnPropertyChanged(nameof(EqBand0));
        OnPropertyChanged(nameof(EqBand1));
        OnPropertyChanged(nameof(EqBand2));
        OnPropertyChanged(nameof(EqBand3));
        OnPropertyChanged(nameof(EqBand4));
        OnPropertyChanged(nameof(EqBand5));
        OnPropertyChanged(nameof(EqBand6));
        OnPropertyChanged(nameof(EqBand7));
        OnPropertyChanged(nameof(EqBand8));
        OnPropertyChanged(nameof(EqBand9));
    }

    public void InitializeParametricEqBands()
    {
        _parametricEqBands.Clear();
        double[] freqs = MixAssistantEngine.GraphicFrequencies;
        for (int i = 0; i < freqs.Length; i++)
        {
            var band = new FurinaPlayerBiquadFilter
            {
                FilterType = i == 0
                    ? FurinaPlayerFilterType.LowShelf
                    : (i == freqs.Length - 1 ? FurinaPlayerFilterType.HighShelf : FurinaPlayerFilterType.Peaking),
                FrequencyHz = freqs[i],
                GainDb = i < _editorEqBandGains.Length ? _editorEqBandGains[i] : 0.0,
                Q = 1.414,
                Enabled = true
            };
            band.UpdateCoefficients(48000.0);
            _parametricEqBands.Add(band);
        }
    }

    public void ApplyPreviewParametricEq(IReadOnlyList<FurinaPlayerBiquadFilter> bands, double preampDb, bool enabled)
    {
        _parametricEqBands.Clear();
        double[] graphicGains = new double[10];
        for (int i = 0; i < bands.Count; i++)
        {
            var src = bands[i];
            var clone = new FurinaPlayerBiquadFilter
            {
                FilterType = src.FilterType,
                FrequencyHz = src.FrequencyHz,
                GainDb = src.GainDb,
                Q = src.Q,
                Enabled = src.Enabled
            };
            clone.UpdateCoefficients(48000.0);
            _parametricEqBands.Add(clone);
            if (i < 10)
            {
                graphicGains[i] = clone.Enabled ? Math.Clamp(clone.GainDb, -12.0, 12.0) : 0.0;
                _engine.SetFurinaPlayerEqBand(i, clone.FilterType, clone.FrequencyHz, enabled ? clone.GainDb : 0.0, clone.Q, enabled && clone.Enabled);
            }
        }

        _editorEqBandGains = graphicGains;
        _editorEqPreampDb = Math.Clamp(preampDb, -18.0, 18.0);
        _editorEqEnabled = enabled;
        NotifyAllEqBandProperties();
        OnPropertyChanged(nameof(EditorEqPreampDb));
        OnPropertyChanged(nameof(EditorEqPreampText));
        OnPropertyChanged(nameof(EditorEqEnabled));

        _previewPlayer.SetParametricEq(enabled ? _parametricEqBands : null, enabled ? _editorEqPreampDb : 0.0);
        _engine.SetEqGains(enabled ? graphicGains : new double[10]);
    }

    public bool ImportAutoEqToParametricBands(string content)
    {
        if (string.IsNullOrWhiteSpace(content)) return false;
        AutoEqPreset parsed = AutoEqParser.Parse(content, "Imported AutoEQ");
        if (parsed.Bands.Count == 0) return false;

        ApplyPreviewParametricEq(parsed.Bands, parsed.PreampDb, true);
        ExportStatus = $"已导入 AutoEQ / APO 曲线 ({parsed.Bands.Count} 段 · 前级 {parsed.PreampDb:+0.0;-0.0;0.0} dB)";
        return true;
    }

    public Task<MixAssistantProfile> AnalyzeMixAssistantOnLoadedSamplesAsync()
    {
        if (!HasLoadedAudio || _loadedSamples.Length == 0)
        {
            return Task.FromResult(new MixAssistantProfile(
                Bins32Db: new double[MixAssistantEngine.AnalysisBinCount],
                Bands10Db: new double[MixAssistantEngine.GraphicBandCount],
                MidbandRefDb: -24.0,
                CrestFactorDb: 12.0,
                SpectralTiltDbPerOct: 0.0,
                AnalyzedFrames: 0,
                Confidence01: 0.0));
        }

        float[] src = _loadedSamples;
        int sr = _sampleRate;
        int ch = _channels;
        return Task.Run(() => new MixAssistantEngine().AnalyzeSamples(src, ch, sr));
    }

    public bool TryGetCurrentSpectrum64(float[] spectrumOut64)
    {
        if (spectrumOut64 == null || spectrumOut64.Length == 0) return false;
        bool enginePlaying = _engine.CurrentTrack != null && _engine.State == PlaybackState.Playing;
        if (!enginePlaying && !_previewPlayer.IsPlaying)
        {
            Array.Clear(spectrumOut64, 0, spectrumOut64.Length);
            return false;
        }

        InsightProSnapshot snap = InsightProAnalyzer.Shared.GetSnapshot();
        float[] src = snap.SpectrumDb;
        if (src.Length == 0)
        {
            Array.Clear(spectrumOut64, 0, spectrumOut64.Length);
            return false;
        }

        bool hasSignal = false;
        int outLen = spectrumOut64.Length;
        int srcLen = src.Length;
        for (int i = 0; i < outLen; i++)
        {
            int idx = Math.Clamp((int)((double)i / outLen * srcLen), 0, srcLen - 1);
            float db = src[idx];
            if (db > -109.5f) hasSignal = true;
            spectrumOut64[i] = Math.Clamp((db + 100f) / 100f, 0f, 1f);
        }
        return hasSignal;
    }

    private void SyncEqToEngineAndPreview()
    {
        double[] active = EditorEqEnabled ? (double[])_editorEqBandGains.Clone() : new double[10];
        _engine.SetEqGains(active);
        _previewPlayer.SetParametricEq(EditorEqEnabled && _parametricEqBands.Count > 0 ? _parametricEqBands : null, EditorEqEnabled ? _editorEqPreampDb : 0.0);
    }

    public FurinaNeoverbProcessor LiveNeoverb => _previewPlayer.LiveNeoverb;

    public void SyncFromLiveNeoverb()
    {
        var nv = _previewPlayer.LiveNeoverb;
        ReverbEnabled = nv.Enabled;
        ReverbMix = nv.DryWetPct / 100.0;
        SpatialPredelayMs = nv.PreDelayMs;
        SyncEffectsToEngineAndPreview();
    }

    public void ResetRadiusSpeedPitch()
    {
        PlaybackSpeed = 1.0;
        PitchSemitones = 0.0;
        ExportStatus = "已归位原速原调 (1.00x / 0.0 st)";
    }

    private void SyncEffectsToEngineAndPreview()
    {
        _engine.SetSpatialAudio(ReverbEnabled, ReverbMix, SelectedReverbPreset, SpatialWidth, SpatialModulation, SpatialPredelayMs);
        _previewPlayer.SetSpatialAudio(ReverbEnabled, ReverbMix, SelectedReverbPreset, SpatialWidth, SpatialModulation, SpatialPredelayMs);
    }

    public async Task EnsureVst3CatalogLoadedAsync(bool forceRescan = false)
    {
        if ((!forceRescan && _vst3CatalogScanned) || IsScanningVst3)
        {
            return;
        }

        IsScanningVst3 = true;
        if (forceRescan)
        {
            Vst3StatusText = "正在扫描系统 VST3 插件目录...";
        }

        try
        {
            var existingStates = Vst3Plugins.Select(v => v.ToState()).ToList();
            var customDirs = _settings?.Load().Vst3ScanFolders;

            List<Vst3PluginState> merged = await Task.Run(() =>
            {
                var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var discovered = new List<string>();

                void AddDiscovered(string candidate)
                {
                    if (!string.IsNullOrWhiteSpace(candidate) && seenPaths.Add(candidate))
                    {
                        discovered.Add(candidate);
                    }
                }

                var scanFolders = new List<string>(Vst3Manager.DefaultScanFolders);
                if (customDirs != null)
                {
                    foreach (string dir in customDirs)
                    {
                        if (string.IsNullOrWhiteSpace(dir)) continue;
                        if (Vst3Manager.IsValidVst3Path(dir))
                        {
                            AddDiscovered(dir);
                        }
                        else if (Directory.Exists(dir) && !scanFolders.Contains(dir, StringComparer.OrdinalIgnoreCase))
                        {
                            scanFolders.Add(dir);
                        }
                    }
                }

                foreach (string folder in scanFolders)
                {
                    foreach (string found in Vst3Manager.ScanFolder(folder))
                    {
                        AddDiscovered(found);
                    }
                }

                return Vst3Manager.Merge(existingStates, discovered);
            });

            Vst3Plugins.Clear();
            foreach (Vst3PluginState state in merged)
            {
                Vst3Plugins.Add(new EditorVst3Item(state, OnVst3ItemChanged));
            }

            _vst3CatalogScanned = true;
            OnPropertyChanged(nameof(HasVst3Plugins));
            OnPropertyChanged(nameof(HasNoVst3Plugins));
            OnPropertyChanged(nameof(Vst3CountText));
            OnPropertyChanged(nameof(ActiveVst3Count));

            if (forceRescan)
            {
                SyncVst3ToPreviewAndEngine(persistSettings: true);
            }
            else
            {
                Vst3StatusText = Vst3Plugins.Count > 0
                    ? $"效果组就绪：已加载 {Vst3Plugins.Count} 个 VST3 插件（点击“界面”可打开原生插件窗口）"
                    : "未在系统默认目录发现 .vst3 插件，可点击右上角添加";
            }
        }
        catch (Exception ex)
        {
            Vst3StatusText = $"VST3 插件扫描异常：{ex.Message}";
        }
        finally
        {
            IsScanningVst3 = false;
        }
    }

    public void AddVst3Plugin(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath)) return;

        EditorVst3Item? existing = Vst3Plugins.FirstOrDefault(
            v => string.Equals(v.FilePath, filePath, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            existing.Enabled = true;
            ExportStatus = $"已激活 VST3 插件: {existing.Name}";
            return;
        }

        Vst3PluginState state = Vst3Manager.CreateState(filePath);
        state.Enabled = true;
        state.Bypass = false;

        var item = new EditorVst3Item(state, OnVst3ItemChanged);
        Vst3Plugins.Add(item);
        OnVst3ItemChanged(item);
        ExportStatus = $"已挂载 VST3 插件到效果架: {state.Name}";
    }

    public void RemoveVst3Plugin(EditorVst3Item? item)
    {
        if (item == null) return;
        Vst3Plugins.Remove(item);
        SyncVst3ToPreviewAndEngine(persistSettings: true);
        ExportStatus = $"已移除 VST3 插件: {item.Name}";
    }

    private void OnVst3ItemChanged(EditorVst3Item changedItem)
    {
        // Keep a single enabled slot active at a time so Vst3NativeHost matches WinUI 3 single-slot rack semantics.
        if (changedItem.Enabled)
        {
            foreach (EditorVst3Item other in Vst3Plugins)
            {
                if (!ReferenceEquals(other, changedItem) && (other.Enabled || other.Bypass))
                {
                    other.SetStateSilently(enabled: false, bypass: false);
                }
            }
        }

        SyncVst3ToPreviewAndEngine(persistSettings: true);
    }

    public void NotifyVst3EditorOpened(EditorVst3Item item)
    {
        if (!item.Enabled || item.Bypass)
        {
            item.Enabled = true;
        }
        Vst3StatusText = $"已打开插件原生界面：{item.Name}（效果组，参数实时生效）";
    }

    public void NotifyVst3EditorClosed(string pluginPath)
    {
        EditorVst3Item? item = Vst3Plugins.FirstOrDefault(
            v => string.Equals(v.FilePath, pluginPath, StringComparison.OrdinalIgnoreCase));
        if (item != null)
        {
            Vst3StatusText = item.IsActive
                ? $"已关闭《{item.Name}》插件界面（插件保持启用，预览与导出继续生效）"
                : $"已关闭《{item.Name}》插件界面";
        }
    }

    private void SyncVst3ToPreviewAndEngine(bool persistSettings)
    {
        List<Vst3PluginState> states = Vst3Plugins.Select(v => v.ToState()).ToList();
        bool wasPlaying = _previewPlayer.IsPlaying;
        TimeSpan resumePos = wasPlaying ? _previewPlayer.Position : TimeSpan.Zero;

        _previewPlayer.SetVst3(states);
        _engine.SetVst3(states);

        bool hasActiveVst3 = states.Any(s => s.IsActive);
        if (wasPlaying && !hasActiveVst3 && !ReverbEnabled && !EditorEqEnabled)
        {
            _previewPlayer.Stop();
            _previewPlayer.Play();
            _previewPlayer.Position = resumePos;
        }

        if (persistSettings)
        {
            _settings?.Update(s => s.Vst3Plugins = states);
        }

        OnPropertyChanged(nameof(ActiveVst3Count));
        EditorVst3Item? active = Vst3Plugins.FirstOrDefault(v => v.IsActive);
        Vst3StatusText = active != null
            ? $"效果组已更新：启用 {active.Name}（预览与主播放引擎同步生效）"
            : "效果组已更新：当前未启用 VST3 插件（直通）";
    }

    private void SyncVst3ToPreview()
    {
        _previewPlayer.SetVst3(Vst3Plugins.Select(v => v.ToState()).ToList());
    }

    private void SyncPreviewDspChain()
    {
        SyncEqToEngineAndPreview();
        SyncEffectsToEngineAndPreview();
        SyncVst3ToPreview();
        _previewPlayer.LiveRadius.Speed = PlaybackSpeed;
        _previewPlayer.LiveRadius.PitchSemitones = PitchSemitones;
    }

    private void OnPreviewPlaybackStopped()
    {
        Dispatcher.UIThread.Post(() =>
        {
            IsPreviewPlaying = false;
            _lastPreviewFeedFrame = -1;
        });
    }

    private void OnMeterTick(object? sender, EventArgs e)
    {
        bool enginePlaying = _engine.CurrentTrack != null && _engine.State == PlaybackState.Playing;
        bool previewPlaying = _previewPlayer.IsPlaying;

        if (previewPlaying)
        {
            TimeSpan cur = _previewOffset + _previewPlayer.Position;
            PreviewPositionText = FormatTime(cur);
            PreviewPositionSeconds = cur.TotalSeconds;
            PreviewProgressRatio = LoadedDurationSeconds > 0 ? cur.TotalSeconds / LoadedDurationSeconds : 0.0;

            if (!enginePlaying && _previewSamples.Length > 0 && _previewChannels > 0)
            {
                FeedPreviewToVisualBuffer();
            }
        }

        if (!enginePlaying && !previewPlaying)
        {
            return;
        }

        RefreshInsightMetrics();
        if (IsEqTab)
        {
            float[] spec64 = new float[64];
            if (TryGetCurrentSpectrum64(spec64))
            {
                EqSpectrumUpdated?.Invoke(spec64);
            }
        }
        if (IsEqTab)
        {
            float[] spec64 = new float[64];
            if (TryGetCurrentSpectrum64(spec64))
            {
                EqSpectrumUpdated?.Invoke(spec64);
            }
        }

        var buf = LockFreeAudioVisualBuffer.Instance;
        buf.GetLoudnessInfo(out float momentaryLufs, out _, out float truePeakDb, out _);
        buf.ReadWaveform(_bufferL, _bufferR, 256);

        float maxL = 0f;
        float maxR = 0f;
        for (int i = 0; i < 256; i++)
        {
            float absL = Math.Abs(_bufferL[i]);
            float absR = Math.Abs(_bufferR[i]);
            if (absL > maxL) maxL = absL;
            if (absR > maxR) maxR = absR;
        }

        double peakLDb = maxL > 1e-6f ? 20.0 * Math.Log10(maxL) : truePeakDb;
        double peakRDb = maxR > 1e-6f ? 20.0 * Math.Log10(maxR) : truePeakDb;

        PeakLevelLeft = Math.Clamp(peakLDb, -60.0, 3.0);
        PeakLevelRight = Math.Clamp(peakRDb, -60.0, 3.0);
        RmsLevel = Math.Clamp(momentaryLufs, -60.0, 0.0);
    }

    private void FeedPreviewToVisualBuffer()
    {
        long totalFrames = _previewSamples.Length / _previewChannels;
        long currentFrame = Math.Clamp((long)(_previewPlayer.Position.TotalSeconds * _previewSampleRate), 0L, totalFrames);
        if (currentFrame == _lastPreviewFeedFrame || currentFrame >= totalFrames)
        {
            return;
        }

        _lastPreviewFeedFrame = currentFrame;
        int framesToFeed = (int)Math.Min(512, totalFrames - currentFrame);
        int sampleCount = framesToFeed * _previewChannels;
        if (sampleCount <= 0) return;

        if (sampleCount > _previewFeedScratch.Length)
        {
            sampleCount = (_previewFeedScratch.Length / _previewChannels) * _previewChannels;
        }

        Array.Copy(_previewSamples, currentFrame * _previewChannels, _previewFeedScratch, 0, sampleCount);
        LockFreeAudioVisualBuffer.Instance.PushSamples(_previewFeedScratch, 0, sampleCount, _previewChannels);
        InsightProAnalyzer.Shared.PushSamples(_previewFeedScratch.AsSpan(0, sampleCount), _previewChannels, _previewSampleRate);
    }

    /// <summary>
    /// Writes a spec-compliant lossless 16-bit PCM FLAC file using RFC 9639 VERBATIM subframes.
    /// </summary>
    private static void ExportFlac16Bit(string filePath, float[] samples, int sampleRate, int channels)
    {
        string? dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        int ch = Math.Clamp(channels, 1, 8);
        int sr = Math.Clamp(sampleRate, 1, 1048575);
        long totalFrames = samples.Length / ch;
        const int maxBlockSize = 4096;
        int minBlockSize = (int)Math.Min(maxBlockSize, Math.Max(16L, totalFrames));

        using var fs = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None);

        // 1. "fLaC" stream marker
        fs.Write("fLaC"u8);

        // 2. STREAMINFO metadata block (isLast = true, type = 0, length = 34)
        Span<byte> streamInfo = stackalloc byte[38];
        streamInfo.Clear();
        streamInfo[0] = 0x80; // Last metadata block + type 0 (STREAMINFO)
        streamInfo[1] = 0x00;
        streamInfo[2] = 0x00;
        streamInfo[3] = 34;

        BinaryPrimitives.WriteUInt16BigEndian(streamInfo.Slice(4, 2), (ushort)minBlockSize);
        BinaryPrimitives.WriteUInt16BigEndian(streamInfo.Slice(6, 2), maxBlockSize);
        // minFrameSize (3 bytes) = 0, maxFrameSize (3 bytes) = 0 -> left 0

        // 20-bit sampleRate | 3-bit (channels - 1) | 5-bit (bps - 1) | 36-bit totalSamples = 64 bits
        ulong packed = ((ulong)(uint)sr << 44)
                     | ((ulong)(uint)(ch - 1) << 41)
                     | ((ulong)15 << 36) // 16 - 1 = 15
                     | ((ulong)totalFrames & 0xFFFFFFFFFUL);
        BinaryPrimitives.WriteUInt64BigEndian(streamInfo.Slice(14, 8), packed);
        // Bytes 22..37: 16-byte MD5 signature (0 = uncomputed)
        fs.Write(streamInfo);

        // 3. FLAC Frames
        byte[] frameBuffer = new byte[64 + maxBlockSize * ch * 3];
        long frameOffset = 0;
        uint frameNumber = 0;

        while (frameOffset < totalFrames)
        {
            int blockSize = (int)Math.Min(maxBlockSize, totalFrames - frameOffset);
            int pos = 0;

            // Sync code (14 bits: 0x3FFE) + reserved (0) + blocking strategy (0 = fixed) -> 0xFFF8
            frameBuffer[pos++] = 0xFF;
            frameBuffer[pos++] = 0xF8;

            // Block size code (4 bits) | sample rate code (0 = from STREAMINFO)
            byte bsCode = blockSize == 4096 ? (byte)0x0C : (byte)0x07; // 0x0C = 4096, 0x07 = 16-bit (n-1)
            frameBuffer[pos++] = (byte)(bsCode << 4);

            // Channel assignment (0..7 independent) << 4 | sample size (0b100 = 16-bit) << 1 | reserved 0
            frameBuffer[pos++] = (byte)(((ch - 1) << 4) | (0b100 << 1));

            // UTF-8 coded frame number
            pos += WriteUtf8UInt32(frameNumber, frameBuffer.AsSpan(pos));

            if (bsCode == 0x07)
            {
                BinaryPrimitives.WriteUInt16BigEndian(frameBuffer.AsSpan(pos, 2), (ushort)(blockSize - 1));
                pos += 2;
            }

            // Header CRC-8
            frameBuffer[pos++] = ComputeCrc8(frameBuffer.AsSpan(0, pos));

            // Subframes: VERBATIM 16-bit per channel
            for (int c = 0; c < ch; c++)
            {
                frameBuffer[pos++] = 0x02; // 0 | 000001 (VERBATIM) | 0 (no wasted bits)
                for (int i = 0; i < blockSize; i++)
                {
                    long sampleIdx = (frameOffset + i) * ch + c;
                    short pcm = (short)Math.Clamp((int)Math.Round(samples[sampleIdx] * 32767.0f), -32768, 32767);
                    BinaryPrimitives.WriteInt16BigEndian(frameBuffer.AsSpan(pos, 2), pcm);
                    pos += 2;
                }
            }

            // Footer CRC-16 over entire frame
            ushort crc16 = ComputeCrc16(frameBuffer.AsSpan(0, pos));
            BinaryPrimitives.WriteUInt16BigEndian(frameBuffer.AsSpan(pos, 2), crc16);
            pos += 2;

            fs.Write(frameBuffer, 0, pos);
            frameOffset += blockSize;
            frameNumber++;
        }
    }

    private static int WriteUtf8UInt32(uint value, Span<byte> dest)
    {
        if (value < 0x80)
        {
            dest[0] = (byte)value;
            return 1;
        }
        if (value < 0x800)
        {
            dest[0] = (byte)(0xC0 | (value >> 6));
            dest[1] = (byte)(0x80 | (value & 0x3F));
            return 2;
        }
        if (value < 0x10000)
        {
            dest[0] = (byte)(0xE0 | (value >> 12));
            dest[1] = (byte)(0x80 | ((value >> 6) & 0x3F));
            dest[2] = (byte)(0x80 | (value & 0x3F));
            return 3;
        }
        if (value < 0x200000)
        {
            dest[0] = (byte)(0xF0 | (value >> 18));
            dest[1] = (byte)(0x80 | ((value >> 12) & 0x3F));
            dest[2] = (byte)(0x80 | ((value >> 6) & 0x3F));
            dest[3] = (byte)(0x80 | (value & 0x3F));
            return 4;
        }
        dest[0] = (byte)(0xF8 | (value >> 24));
        dest[1] = (byte)(0x80 | ((value >> 18) & 0x3F));
        dest[2] = (byte)(0x80 | ((value >> 12) & 0x3F));
        dest[3] = (byte)(0x80 | ((value >> 6) & 0x3F));
        dest[4] = (byte)(0x80 | (value & 0x3F));
        return 5;
    }

    private static byte ComputeCrc8(ReadOnlySpan<byte> data)
    {
        byte crc = 0;
        for (int i = 0; i < data.Length; i++)
        {
            crc ^= data[i];
            for (int b = 0; b < 8; b++)
            {
                crc = (crc & 0x80) != 0 ? (byte)((crc << 1) ^ 0x07) : (byte)(crc << 1);
            }
        }
        return crc;
    }

    private static ushort ComputeCrc16(ReadOnlySpan<byte> data)
    {
        ushort crc = 0;
        for (int i = 0; i < data.Length; i++)
        {
            crc ^= (ushort)(data[i] << 8);
            for (int b = 0; b < 8; b++)
            {
                crc = (crc & 0x8000) != 0 ? (ushort)((crc << 1) ^ 0x8005) : (ushort)(crc << 1);
            }
        }
        return crc;
    }

    private static string FormatTime(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        return t.TotalHours >= 1.0 ? t.ToString(@"h\:mm\:ss\.fff") : t.ToString(@"m\:ss\.fff");
    }

    public void Dispose()
    {
        _meterTimer.Stop();
        _previewPlayer.PlaybackStopped -= OnPreviewPlaybackStopped;
        _previewPlayer.Dispose();
    }
}
