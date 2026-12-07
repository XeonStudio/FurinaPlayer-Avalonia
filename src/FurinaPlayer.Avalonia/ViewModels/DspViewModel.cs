using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Threading;
using FurinaPlayer.Audio;
using FurinaPlayer.Audio.Dsp;
using FurinaPlayer.Audio.Output;
using FurinaPlayer.Audio.Vst3;
using FurinaPlayer.Avalonia.Services;
using FurinaPlayer.Core.Models;
using FurinaPlayer.Core.Services;

namespace FurinaPlayer.Avalonia.ViewModels;

public sealed class EqBandViewModel : ViewModelBase
{
    private readonly int _index;
    private readonly Action<int, double> _onChanged;
    private double _gainDb;

    public int Index => _index;
    public string FrequencyLabel { get; }

    public double GainDb
    {
        get => _gainDb;
        set
        {
            double clamped = Math.Clamp(Math.Round(value, 1), -12.0, 12.0);
            if (SetProperty(ref _gainDb, clamped))
            {
                OnPropertyChanged(nameof(GainLabel));
                _onChanged(_index, clamped);
            }
        }
    }

    public string GainLabel => GainDb > 0 ? $"+{GainDb:0.0} dB" : $"{GainDb:0.0} dB";

    public EqBandViewModel(int index, string label, double initialGain, Action<int, double> onChanged)
    {
        _index = index;
        FrequencyLabel = label;
        _gainDb = Math.Clamp(Math.Round(initialGain, 1), -12.0, 12.0);
        _onChanged = onChanged;
    }

    public void SetQuiet(double gainDb)
    {
        double clamped = Math.Clamp(Math.Round(gainDb, 1), -12.0, 12.0);
        if (SetProperty(ref _gainDb, clamped))
        {
            OnPropertyChanged(nameof(GainLabel));
        }
    }

    public void Reset() => GainDb = 0.0;
}

public sealed class MultibandBandViewModel : ViewModelBase
{
    private readonly int _index;
    private readonly Action _onChanged;
    private bool _enabled = true;
    private double _thresholdDb = -18.0;
    private double _ratio = 2.0;
    private double _attackMs = 10.0;
    private double _releaseMs = 120.0;
    private double _kneeDb = 6.0;
    private double _makeupDb = 0.0;
    private double _gainReductionDb = 0.0;

    public int Index => _index;
    public string Title { get; }
    public string RangeHint { get; }

    public bool Enabled
    {
        get => _enabled;
        set { if (SetProperty(ref _enabled, value)) _onChanged(); }
    }

    public double ThresholdDb
    {
        get => _thresholdDb;
        set
        {
            if (SetProperty(ref _thresholdDb, Math.Clamp(Math.Round(value, 1), -60.0, 0.0)))
            {
                OnPropertyChanged(nameof(ThresholdLabel));
                _onChanged();
            }
        }
    }

    public double Ratio
    {
        get => _ratio;
        set
        {
            if (SetProperty(ref _ratio, Math.Clamp(Math.Round(value, 1), 1.0, 20.0)))
            {
                OnPropertyChanged(nameof(RatioLabel));
                _onChanged();
            }
        }
    }

    public double AttackMs
    {
        get => _attackMs;
        set
        {
            if (SetProperty(ref _attackMs, Math.Clamp(Math.Round(value, 1), 0.1, 200.0)))
            {
                OnPropertyChanged(nameof(AttackLabel));
                _onChanged();
            }
        }
    }

    public double ReleaseMs
    {
        get => _releaseMs;
        set
        {
            if (SetProperty(ref _releaseMs, Math.Clamp(Math.Round(value, 0), 5.0, 2000.0)))
            {
                OnPropertyChanged(nameof(ReleaseLabel));
                _onChanged();
            }
        }
    }

    public double KneeDb
    {
        get => _kneeDb;
        set
        {
            if (SetProperty(ref _kneeDb, Math.Clamp(Math.Round(value, 1), 0.0, 18.0)))
            {
                OnPropertyChanged(nameof(KneeLabel));
                _onChanged();
            }
        }
    }

    public double MakeupDb
    {
        get => _makeupDb;
        set
        {
            if (SetProperty(ref _makeupDb, Math.Clamp(Math.Round(value, 1), -12.0, 12.0)))
            {
                OnPropertyChanged(nameof(MakeupLabel));
                _onChanged();
            }
        }
    }

    public double GainReductionDb
    {
        get => _gainReductionDb;
        internal set
        {
            double rounded = Math.Round(Math.Max(0.0, value), 1);
            if (SetProperty(ref _gainReductionDb, rounded))
            {
                OnPropertyChanged(nameof(GainReductionLabel));
            }
        }
    }

    public string ThresholdLabel => $"{ThresholdDb:0.0} dB";
    public string RatioLabel => $"{Ratio:0.0}:1";
    public string AttackLabel => $"{AttackMs:0.0} ms";
    public string ReleaseLabel => $"{ReleaseMs:0} ms";
    public string KneeLabel => $"{KneeDb:0.0} dB";
    public string MakeupLabel => $"{MakeupDb:+0.0;-0.0;0.0} dB";
    public string GainReductionLabel => $"-{GainReductionDb:0.0} dB";

    public MultibandBandViewModel(int index, string title, string rangeHint, Action onChanged)
    {
        _index = index;
        Title = title;
        RangeHint = rangeHint;
        _onChanged = onChanged;
    }

    public void LoadFrom(bool enabled, double threshold, double ratio, double attack, double release, double knee, double makeup)
    {
        _enabled = enabled;
        _thresholdDb = threshold;
        _ratio = ratio;
        _attackMs = attack;
        _releaseMs = release;
        _kneeDb = knee;
        _makeupDb = makeup;
        OnPropertyChanged(nameof(Enabled));
        OnPropertyChanged(nameof(ThresholdDb));
        OnPropertyChanged(nameof(ThresholdLabel));
        OnPropertyChanged(nameof(Ratio));
        OnPropertyChanged(nameof(RatioLabel));
        OnPropertyChanged(nameof(AttackMs));
        OnPropertyChanged(nameof(AttackLabel));
        OnPropertyChanged(nameof(ReleaseMs));
        OnPropertyChanged(nameof(ReleaseLabel));
        OnPropertyChanged(nameof(KneeDb));
        OnPropertyChanged(nameof(KneeLabel));
        OnPropertyChanged(nameof(MakeupDb));
        OnPropertyChanged(nameof(MakeupLabel));
    }
}

public sealed class Vst3PluginItemViewModel : ViewModelBase
{
    private readonly Action _onChanged;

    public Vst3PluginState Model { get; }

    public string Name => Model.Name;
    public string Vendor => Model.Vendor;
    public string Version => Model.Version;
    public string Path => Model.Path;

    public bool Enabled
    {
        get => Model.Enabled;
        set
        {
            if (Model.Enabled != value)
            {
                Model.Enabled = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsActive));
                OnPropertyChanged(nameof(StatusBadge));
                _onChanged();
            }
        }
    }

    public bool Bypass
    {
        get => Model.Bypass;
        set
        {
            if (Model.Bypass != value)
            {
                Model.Bypass = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsActive));
                OnPropertyChanged(nameof(StatusBadge));
                _onChanged();
            }
        }
    }

    public bool IsActive => Model.IsActive;
    public string StatusBadge => !Enabled ? "未启用" : (Bypass ? "已旁路" : "运行中");

    public Vst3PluginItemViewModel(Vst3PluginState model, Action onChanged)
    {
        Model = model;
        _onChanged = onChanged;
    }

    public void SetFlagsSilent(bool enabled, bool bypass)
    {
        bool changed = Model.Enabled != enabled || Model.Bypass != bypass;
        Model.Enabled = enabled;
        Model.Bypass = bypass;
        if (changed)
        {
            OnPropertyChanged(nameof(Enabled));
            OnPropertyChanged(nameof(Bypass));
            OnPropertyChanged(nameof(IsActive));
            OnPropertyChanged(nameof(StatusBadge));
        }
    }
}

public sealed class DspViewModel : ViewModelBase
{
    private readonly AudioEngine _engine;
    private readonly SettingsService? _settings;
    private readonly DispatcherTimer _meterTimer;
    private bool _isInitializing;
    private bool _isViewActive;

    // Navigation
    private string _selectedModuleKey = "param_eq";

    // Level & Dynamics: ReplayGain
    private bool _replayGainEnabled;
    private int _replayGainModeIndex = 1; // 0=Auto, 1=Track, 2=Album
    private double _replayGainTargetLufs = -14.0;
    private double _replayGainPreampDb;
    private double _replayGainUnknownDb = -5.0;
    private bool _replayGainPreventClipping = true;
    private bool _replayGainTruePeak = true;
    private bool _replayGainAnalyzeOnScan;
    private string _replayGainAppliedGainLabel = "--";
    private string _replayGainDataSourceLabel = "未开启";
    private string _replayGainClippingStatusLabel = "未限幅";
    private string _replayGainScanStatus = "就绪 · 可采样当前音频或切换均衡模式";
    private double? _replayGainIntegratedLufs;
    private double? _replayGainCurrentAppliedDb;
    private double? _replayGainPeakDb;
    private double? _replayGainTrackGainDb;
    private double? _replayGainAlbumGainDb;
    private bool _replayGainPreventedClipping;

    // Level & Dynamics: Headroom
    private bool _headroomEnabled = true;
    private double _headroomDb = -1.0;
    private bool _dynamicLoudnessCompensation;
    private bool _isHoldingHeadroomBypass;
    private double _liveInputPeakDb = -60.0;
    private double _liveOutputPeakDb = -60.0;
    private double _liveTruePeakDb = -60.0;

    // Level & Dynamics: Compressor
    private bool _compressorEnabled;
    private double _compressorThresholdDb = -18.0;
    private double _compressorRatio = 4.0;
    private double _compressorAttackMs = 10.0;
    private double _compressorReleaseMs = 120.0;
    private double _compressorKneeDb = 6.0;
    private double _compressorMakeupDb;
    private double _compressorMix = 1.0;
    private int _compressorDetectorModeIndex; // 0=Peak, 1=Rms
    private bool _compressorSidechainHpEnabled;
    private double _compressorSidechainHpHz = 80.0;
    private bool _compressorAutoRelease;
    private double _compressorRangeDb = 60.0;
    private double _compressorStereoLink = 1.0;
    private double _compressorGainReductionDb;
    private bool _isCompressorAdvancedMode;

    // Level & Dynamics: Multiband Compressor
    private bool _multibandEnabled;
    private double _multibandLowCrossoverHz = 150.0;
    private double _multibandHighCrossoverHz = 2500.0;
    private double _multibandMix = 1.0;
    private double _multibandStereoLink = 1.0;
    private int _selectedMultibandBandIndex = 1;

    // Level & Dynamics: De-Esser
    private bool _deEsserEnabled;
    private double _deEsserFrequencyHz = 6500.0;
    private double _deEsserQ = 4.0;
    private double _deEsserThresholdDb = -20.0;
    private double _deEsserRatio = 4.0;
    private double _deEsserKneeDb = 6.0;
    private double _deEsserMaxReductionDb = 24.0;
    private double _deEsserAttackMs = 1.0;
    private double _deEsserReleaseMs = 40.0;
    private double _deEsserMix = 1.0;
    private bool _deEsserAuditionBand;
    private double _deEsserGainReductionDb;

    // Level & Dynamics: Limiter & Safety
    private bool _truePeakLimiterEnabled = true;
    private bool _limiterAutoCeiling = true;
    private double _limiterManualCeilingDb;
    private double _limiterReleaseMs = 80.0;
    private double _limiterGainReductionDb;
    private double _limiterInputPeakDb = -96.0;
    private double _limiterOutputPeakDb = -96.0;
    private int _limiterHistoryOvers;
    private bool _safetyLimiterEnabled = true;
    private bool _dcHighpassEnabled = true;
    private double _dcHighpassCutoffHz = 5.0;
    private double _safeVolumeCapDb = -0.5;
    private bool _antiPopFadeEnabled = true;
    private double _antiPopFadeMs = 45.0;

    // Tone & Correction: Parametric EQ
    private bool _eqEnabled = true;
    private bool _isEqGraphicMode;
    private double _eqPreampDb;
    private readonly double[] _eqGainsSnapshot = new double[10];
    private readonly List<FurinaPlayerBiquadFilter> _parametricEqBands = new();

    // Tone & Correction: Headphone OPRA / AutoEq
    private bool _calibrationEnabled;
    private double _calibrationPreampDb;
    private bool _calibrationListeningMode;
    private OpraHeadphonePreset? _selectedHeadphone;
    private string _headphoneSearchQuery = string.Empty;
    private string _calibrationStatus = "未加载耳机校准";
    private AutoEqPreset? _pendingAutoEqPreset;

    // Tone & Correction: Room FIR Convolution
    private bool _convolutionEnabled;
    private string _convolutionFilePath = string.Empty;
    private double _convolutionTrimDb;
    private string _convolutionInfoText = "未载入脉冲响应文件 (支持 WAV / FLAC / AIFF / ZIP)";
    private bool _convolutionClippingRisk;

    // Tone & Correction: Sound Effects & Timbre
    private SoundEffectPresetInfo? _selectedSoundEffect;
    private string _selectedSoundEffectCategory = "全部";
    private double _soundEffectIntensity = 1.0;
    private double _timbreBass;
    private double _timbreMidrange;
    private double _timbreTreble;
    private double _timbreThickness;
    private double _timbreClarity;
    private double _timbreSoundstage;

    // Tone & Correction: Neoverb
    private readonly FurinaNeoverbProcessor _neoverbMirror = new();
    private int _neoverbActiveEqTab;
    private bool _neoverbAdvancedExpanded;
    private bool _neoverbAssistantOpen;
    private bool _neoverbEnabled;
    private double _neoverbBlendX = 0.50;
    private double _neoverbBlendY = 0.45;
    private double _neoverbReflectionsSpace = 31.0;
    private double _neoverbPlateSpace = 1.10;
    private double _neoverbHallSpace = 2.50;
    private int _neoverbHallFlavorIndex;
    private double _neoverbPreDelayMs = 20.0;
    private double _neoverbSmoothPct = 100.0;
    private double _neoverbDryWetPct = 32.0;
    private double _neoverbLevelDb;
    private double _neoverbModRateHz = 0.48;
    private double _neoverbModDepthPct = 25.0;
    private bool _neoverbAutoCutEnabled = true;
    private NeoverbPreset? _selectedNeoverbPreset;

    // Spatial & Routing: Crossfeed
    private bool _crossfeedEnabled;
    private double _crossfeedAmount = 0.45;
    private double _crossfeedCutoffHz = 700.0;
    private string _crossfeedModel = "mid_side";

    // Spatial & Routing: Stereo Field
    private bool _stereoFieldEnabled;
    private double _stereoWidth = 1.0;
    private double _stereoCenterGainDb;
    private double _stereoSideGainDb;
    private double _stereoMonoBassHz = 80.0;

    // Spatial & Routing: Channel Tool
    private bool _channelToolEnabled;
    private double _channelBalance;
    private double _channelLeftGainDb;
    private double _channelRightGainDb;
    private bool _channelConstantPower;
    private double _channelLeftDelayMs;
    private double _channelRightDelayMs;
    private int _channelMonoModeIndex;
    private bool _channelSwapLr;
    private bool _channelInvertLeft;
    private bool _channelInvertRight;

    // Spatial & Routing: Channel Matrix
    private int _channelMatrixPresetIndex;
    private bool _channelMatrixCustomEnabled;
    private double _matrixL2L = 1.0;
    private double _matrixR2L;
    private double _matrixL2R;
    private double _matrixR2R = 1.0;

    // Hi-Res & Rack: Resampler (SRC)
    private string _srcMode = "off";
    private int _srcModeIndex; // 0=off, 1=compatibility48, 2=family2x, 3=family4x, 4=family8x, 5=custom
    private int _srcCustomRateIndex = 2; // 48k, 96k, 192k, 384k
    private int _srcQualityIndex; // 0=transparent, 1=balanced, 2=lowlatency
    private FurinaSrcFilterProfileSpec? _selectedFilter1x;
    private FurinaSrcFilterProfileSpec? _selectedFilterNx;
    private int _srcDitherIndex; // 0=off, 1=tpdf, 2=highpass, 3=ns5, 4=ns9, 5=ultrashaped
    private bool _srcMultiThread;
    private bool _srcAbCompare;
    private bool _srcAdvancedExpanded;
    private string _srcTelemetrySummary = "原生直通 (Standby)";

    // Hi-Res & Rack: SDM / DSD
    private bool _sdmEnabled;
    private int _sdmModeIndex; // 0=Off, 1=DsdPassthrough, 2=PcmToSdm
    private int _sdmOrder = 3;
    private int _sdmQualityProfileIndex; // 0=Safe..7=ReferenceEc
    private int _sdmExtraLoopIndex; // 0=Off, 1=Extra, 2=Horizon
    private int _sdmOsr = 128;
    private int _sdmOsrIndex = 1; // 0=64, 1=128, 2=256, 3=512
    private bool _sdmDopPassthrough = true;
    private int _sdmQuantizerIndex; // 0=Off, 1=Extra, 2=Horizon, 3=Dither, 4=Adaptive
    private int _sdmSoundProfileIndex; // 0..19 ECHO SDM sound profiles
    private int _sdmFirTierIndex; // 0=Standard, 1=BalancedHeavy, 2=Heavy
    private int _sdmComputeEngineIndex; // 0=CpuSdm, 1=CpuAvx2, 2=GpuAccelerated
    private bool _sdmDsd512PreModulation;
    private bool _sdmAdvancedExpanded;
    private int _sdmAdvFilter1xIndex; // 0=Standard Sinc, 1=Minimum Phase, 2=Apodizing
    private int _sdmAdvFilterNxIndex; // 0=Half-Band FIR, 1=Steep Hi-Res, 2=Gauss Low-Pass
    private readonly FurinaPlayerSdmModulator _fallbackSdmModulator = new();
    private string _sdmTelemetryText = "极点半径 0.8692 · 建议余量 3.0 dB · 峰值增益 1.50";

    // Hi-Res & Rack: Device & Diagnostics
    private int _outputModeIndex; // 0=WasapiShared, 1=WasapiExclusive, 2=Asio
    private int _bufferMs = 200;
    private AudioDeviceInfo? _selectedAudioDevice;
    private string _diagHealthBadge = "就绪";
    private string _diagOutputSummary = "WASAPI 共享模式";
    private string _diagFormatSummary = "--";
    private string _diagPipelineSummary = "--";
    private string _diagAnomaliesText = "暂无异常";
    private string _diagTraceText = string.Empty;
    private int _deviceRefreshRunning;
    private readonly object _deviceCacheLock = new();
    private List<AudioDeviceInfo> _cachedDeviceList = new();
    private DateTime _lastDeviceEnumUtc = DateTime.MinValue;

    // Hi-Res & Rack: VST3
    private Vst3PluginItemViewModel? _selectedVst3Plugin;
    private string _vst3StatusText = "Steinberg VST3 64位原生宿主就绪 · 扫描目录或加载 .vst3 插件即可实时渲染与交互";
    private IntPtr _vst3OwnerHwnd;
    private Vst3EditorWindow? _vst3EditorWindow;
    private bool _isScanningVst3;

    // Collections
    public ObservableCollection<EqBandViewModel> EqBands { get; } = new();
    public ObservableCollection<MultibandBandViewModel> MultibandBands { get; } = new();
    public ObservableCollection<OpraHeadphonePreset> FilteredHeadphonePresets { get; } = new();
    public ObservableCollection<SoundEffectPresetInfo> SoundEffectCatalog { get; } = new();
    public ObservableCollection<NeoverbPreset> NeoverbPresets { get; } = new();
    public ObservableCollection<FurinaSrcFilterProfileSpec> SrcProfiles { get; } = new();
    public ObservableCollection<AudioDeviceInfo> AudioDevices { get; } = new();
    public ObservableCollection<Vst3PluginItemViewModel> Vst3Plugins { get; } = new();
    public ObservableCollection<string> Vst3Folders { get; } = new();

    public event Action? Vst3RackStateSynced;

    private static readonly string[] ModuleSelectionPropertyNames =
    {
        nameof(IsLevelGainSelected),
        nameof(IsHeadroomSelected),
        nameof(IsCompressorSelected),
        nameof(IsMultibandSelected),
        nameof(IsDeEsserSelected),
        nameof(IsLimiterSelected),
        nameof(IsSafetySelected),
        nameof(IsParamEqSelected),
        nameof(IsHeadphoneSelected),
        nameof(IsRoomSelected),
        nameof(IsSoundEffectsSelected),
        nameof(IsNeoverbSelected),
        nameof(IsCrossfeedSelected),
        nameof(IsStereoFieldSelected),
        nameof(IsChannelSelected),
        nameof(IsChannelMatrixSelected),
        nameof(IsResamplerSelected),
        nameof(IsDsdSelected),
        nameof(IsDeviceSelected),
        nameof(IsVst3Selected)
    };

    public string SelectedModuleKey
    {
        get => _selectedModuleKey;
        set
        {
            if (SetProperty(ref _selectedModuleKey, value))
            {
                foreach (var prop in ModuleSelectionPropertyNames)
                {
                    OnPropertyChanged(prop);
                }

                if (value == "device")
                {
                    RefreshFastRuntimeDiagnosticsSnapshot();
                    _ = RefreshDevicesAndDiagnosticsAsync(forceDeviceEnum: false);
                }
                else if (value == "resampler")
                {
                    RefreshSrcTelemetry();
                }
                else if (value == "level_gain")
                {
                    RefreshReplayGainStatus();
                }
            }
        }
    }

    public bool IsLevelGainSelected => SelectedModuleKey == "level_gain";
    public bool IsHeadroomSelected => SelectedModuleKey == "headroom";
    public bool IsCompressorSelected => SelectedModuleKey == "compressor";
    public bool IsMultibandSelected => SelectedModuleKey == "multiband";
    public bool IsDeEsserSelected => SelectedModuleKey == "deesser";
    public bool IsLimiterSelected => SelectedModuleKey == "limiter";
    public bool IsSafetySelected => SelectedModuleKey == "safety";
    public bool IsParamEqSelected => SelectedModuleKey == "param_eq";
    public bool IsHeadphoneSelected => SelectedModuleKey == "headphone";
    public bool IsRoomSelected => SelectedModuleKey == "room";
    public bool IsSoundEffectsSelected => SelectedModuleKey == "sound_effects";
    public bool IsNeoverbSelected => SelectedModuleKey == "neoverb";
    public bool IsCrossfeedSelected => SelectedModuleKey == "crossfeed";
    public bool IsStereoFieldSelected => SelectedModuleKey == "stereo_field";
    public bool IsChannelSelected => SelectedModuleKey == "channel";
    public bool IsChannelMatrixSelected => SelectedModuleKey == "channel_matrix";
    public bool IsResamplerSelected => SelectedModuleKey == "resampler";
    public bool IsDsdSelected => SelectedModuleKey == "dsd";
    public bool IsDeviceSelected => SelectedModuleKey == "device";
    public bool IsVst3Selected => SelectedModuleKey == "vst3";

    public void SelectModule(string moduleKey)
    {
        if (!string.IsNullOrWhiteSpace(moduleKey))
        {
            SelectedModuleKey = string.Equals(moduleKey, "virtual_stage", StringComparison.OrdinalIgnoreCase)
                ? "crossfeed"
                : moduleKey;
        }
    }

    #region Level & Dynamics Properties

    public bool ReplayGainEnabled
    {
        get => _replayGainEnabled;
        set { if (SetProperty(ref _replayGainEnabled, value)) SyncReplayGain(); }
    }

    public int ReplayGainModeIndex
    {
        get => _replayGainModeIndex;
        set { if (SetProperty(ref _replayGainModeIndex, Math.Clamp(value, 0, 2))) SyncReplayGain(); }
    }

    public double ReplayGainTargetLufs
    {
        get => _replayGainTargetLufs;
        set
        {
            if (SetProperty(ref _replayGainTargetLufs, Math.Clamp(Math.Round(value, 1), -36.0, 0.0)))
            {
                OnPropertyChanged(nameof(ReplayGainTargetLufsLabel));
                SyncReplayGain();
            }
        }
    }

    public string ReplayGainTargetLufsLabel => $"{ReplayGainTargetLufs:0.0} LUFS";

    public double ReplayGainPreampDb
    {
        get => _replayGainPreampDb;
        set
        {
            if (SetProperty(ref _replayGainPreampDb, Math.Clamp(Math.Round(value, 1), -12.0, 12.0)))
            {
                OnPropertyChanged(nameof(ReplayGainPreampLabel));
                SyncReplayGain();
            }
        }
    }

    public string ReplayGainPreampLabel => $"{ReplayGainPreampDb:+0.0;-0.0;0.0} dB";

    public double ReplayGainUnknownDb
    {
        get => _replayGainUnknownDb;
        set
        {
            if (SetProperty(ref _replayGainUnknownDb, Math.Clamp(Math.Round(value, 1), -24.0, 0.0)))
            {
                OnPropertyChanged(nameof(ReplayGainUnknownLabel));
                SyncReplayGain();
            }
        }
    }

    public string ReplayGainUnknownLabel => $"{ReplayGainUnknownDb:0.0} dB";

    public bool ReplayGainPreventClipping
    {
        get => _replayGainPreventClipping;
        set { if (SetProperty(ref _replayGainPreventClipping, value)) SyncReplayGain(); }
    }

    public bool ReplayGainTruePeak
    {
        get => _replayGainTruePeak;
        set
        {
            if (SetProperty(ref _replayGainTruePeak, value))
            {
                SaveSetting(s => s.FurinaReplayGainTruePeak = value);
            }
        }
    }

    public bool ReplayGainAnalyzeOnScan
    {
        get => _replayGainAnalyzeOnScan;
        set
        {
            if (SetProperty(ref _replayGainAnalyzeOnScan, value))
            {
                SaveSetting(s => s.FurinaReplayGainAnalyzeOnScan = value);
            }
        }
    }

    public string ReplayGainAppliedGainLabel
    {
        get => _replayGainAppliedGainLabel;
        private set => SetProperty(ref _replayGainAppliedGainLabel, value);
    }

    public string ReplayGainDataSourceLabel
    {
        get => _replayGainDataSourceLabel;
        private set => SetProperty(ref _replayGainDataSourceLabel, value);
    }

    public string ReplayGainClippingStatusLabel
    {
        get => _replayGainClippingStatusLabel;
        private set => SetProperty(ref _replayGainClippingStatusLabel, value);
    }

    public string ReplayGainScanStatus
    {
        get => _replayGainScanStatus;
        private set
        {
            if (SetProperty(ref _replayGainScanStatus, value))
            {
                ReplayGainStateSynced?.Invoke();
            }
        }
    }

    public event Action? ReplayGainStateSynced;

    public double? ReplayGainIntegratedLufs => _replayGainIntegratedLufs;
    public double? ReplayGainCurrentAppliedDb => _replayGainCurrentAppliedDb;
    public double? ReplayGainPeakDb => _replayGainPeakDb;
    public double? ReplayGainTrackGainDb => _replayGainTrackGainDb;
    public double? ReplayGainAlbumGainDb => _replayGainAlbumGainDb;
    public bool ReplayGainPreventedClipping => _replayGainPreventedClipping;

    public bool HeadroomEnabled
    {
        get => _headroomEnabled;
        set
        {
            if (SetProperty(ref _headroomEnabled, value))
            {
                SyncHeadroom();
                OnPropertyChanged(nameof(HeadroomLinearLabel));
            }
        }
    }

    public double HeadroomDb
    {
        get => _headroomDb;
        set
        {
            double clamped = Math.Clamp(Math.Round(value, 1), -12.0, 12.0);
            if (SetProperty(ref _headroomDb, clamped))
            {
                SyncHeadroom();
                OnPropertyChanged(nameof(HeadroomLabel));
                OnPropertyChanged(nameof(HeadroomLinearLabel));
            }
        }
    }

    public string HeadroomLabel => $"{HeadroomDb:+0.0;-0.0;0.0} dB";

    public string HeadroomLinearLabel
    {
        get
        {
            if (IsHoldingHeadroomBypass || !HeadroomEnabled)
            {
                return "×1.000 (100.0% · 直通)";
            }
            double lin = Math.Pow(10.0, HeadroomDb / 20.0);
            return $"×{lin:0.000} ({lin * 100.0:0.0}%)";
        }
    }

    public bool DynamicLoudnessCompensation
    {
        get => _dynamicLoudnessCompensation;
        set
        {
            if (SetProperty(ref _dynamicLoudnessCompensation, value))
            {
                SaveSetting(s => s.FurinaPlayerDynamicLoudnessCompensation = value);
            }
        }
    }

    public bool IsHoldingHeadroomBypass
    {
        get => _isHoldingHeadroomBypass;
        private set
        {
            if (SetProperty(ref _isHoldingHeadroomBypass, value))
            {
                OnPropertyChanged(nameof(HeadroomLinearLabel));
            }
        }
    }

    public double LiveInputPeakDb
    {
        get => _liveInputPeakDb;
        private set
        {
            if (SetProperty(ref _liveInputPeakDb, value))
            {
                OnPropertyChanged(nameof(LiveInputPeakLabel));
                OnPropertyChanged(nameof(LiveInputMeter01));
            }
        }
    }

    public double LiveOutputPeakDb
    {
        get => _liveOutputPeakDb;
        private set
        {
            if (SetProperty(ref _liveOutputPeakDb, value))
            {
                OnPropertyChanged(nameof(LiveOutputPeakLabel));
                OnPropertyChanged(nameof(LiveOutputMeter01));
            }
        }
    }

    public double LiveTruePeakDb
    {
        get => _liveTruePeakDb;
        private set
        {
            if (SetProperty(ref _liveTruePeakDb, value))
            {
                OnPropertyChanged(nameof(LiveTruePeakLabel));
            }
        }
    }

    public string LiveInputPeakLabel => $"{LiveInputPeakDb:0.0} dBFS";
    public string LiveOutputPeakLabel => $"{LiveOutputPeakDb:0.0} dBFS";
    public string LiveTruePeakLabel => $"{LiveTruePeakDb:0.0} dBTP";
    public double LiveInputMeter01 => Math.Clamp((LiveInputPeakDb + 60.0) / 60.0, 0.0, 1.0);
    public double LiveOutputMeter01 => Math.Clamp((LiveOutputPeakDb + 60.0) / 60.0, 0.0, 1.0);

    public bool CompressorEnabled
    {
        get => _compressorEnabled;
        set { if (SetProperty(ref _compressorEnabled, value)) SyncCompressor(); }
    }

    public double CompressorThresholdDb
    {
        get => _compressorThresholdDb;
        set
        {
            if (SetProperty(ref _compressorThresholdDb, Math.Clamp(Math.Round(value, 1), -60.0, 0.0)))
            {
                OnPropertyChanged(nameof(CompressorThresholdLabel));
                SyncCompressor();
            }
        }
    }

    public string CompressorThresholdLabel => $"{CompressorThresholdDb:0.0} dB";

    public double CompressorRatio
    {
        get => _compressorRatio;
        set
        {
            if (SetProperty(ref _compressorRatio, Math.Clamp(Math.Round(value, 1), 1.0, 20.0)))
            {
                OnPropertyChanged(nameof(CompressorRatioLabel));
                SyncCompressor();
            }
        }
    }

    public string CompressorRatioLabel => $"{CompressorRatio:0.0}:1";

    public double CompressorAttackMs
    {
        get => _compressorAttackMs;
        set
        {
            if (SetProperty(ref _compressorAttackMs, Math.Clamp(Math.Round(value, 1), 0.1, 200.0)))
            {
                OnPropertyChanged(nameof(CompressorAttackLabel));
                SyncCompressor();
            }
        }
    }

    public string CompressorAttackLabel => $"{CompressorAttackMs:0.0} ms";

    public double CompressorReleaseMs
    {
        get => _compressorReleaseMs;
        set
        {
            if (SetProperty(ref _compressorReleaseMs, Math.Clamp(Math.Round(value, 0), 5.0, 2000.0)))
            {
                OnPropertyChanged(nameof(CompressorReleaseLabel));
                SyncCompressor();
            }
        }
    }

    public string CompressorReleaseLabel => $"{CompressorReleaseMs:0} ms";

    public double CompressorKneeDb
    {
        get => _compressorKneeDb;
        set
        {
            if (SetProperty(ref _compressorKneeDb, Math.Clamp(Math.Round(value, 1), 0.0, 24.0)))
            {
                OnPropertyChanged(nameof(CompressorKneeLabel));
                SyncCompressor();
            }
        }
    }

    public string CompressorKneeLabel => $"{CompressorKneeDb:0.0} dB";

    public double CompressorMakeupDb
    {
        get => _compressorMakeupDb;
        set
        {
            if (SetProperty(ref _compressorMakeupDb, Math.Clamp(Math.Round(value, 1), -24.0, 24.0)))
            {
                OnPropertyChanged(nameof(CompressorMakeupLabel));
                SyncCompressor();
            }
        }
    }

    public string CompressorMakeupLabel => $"{CompressorMakeupDb:+0.0;-0.0;0.0} dB";

    public double CompressorMix
    {
        get => _compressorMix;
        set
        {
            if (SetProperty(ref _compressorMix, Math.Clamp(value, 0.0, 1.0)))
            {
                OnPropertyChanged(nameof(CompressorMixLabel));
                SyncCompressor();
            }
        }
    }

    public string CompressorMixLabel => $"{CompressorMix * 100.0:0}%";

    public int CompressorDetectorModeIndex
    {
        get => _compressorDetectorModeIndex;
        set { if (SetProperty(ref _compressorDetectorModeIndex, Math.Clamp(value, 0, 1))) SyncCompressor(); }
    }

    public bool CompressorSidechainHpEnabled
    {
        get => _compressorSidechainHpEnabled;
        set { if (SetProperty(ref _compressorSidechainHpEnabled, value)) SyncCompressor(); }
    }

    public double CompressorSidechainHpHz
    {
        get => _compressorSidechainHpHz;
        set
        {
            if (SetProperty(ref _compressorSidechainHpHz, Math.Clamp(Math.Round(value, 0), 20.0, 400.0)))
            {
                OnPropertyChanged(nameof(CompressorSidechainHpLabel));
                SyncCompressor();
            }
        }
    }

    public string CompressorSidechainHpLabel => $"{CompressorSidechainHpHz:0} Hz";

    public bool CompressorAutoRelease
    {
        get => _compressorAutoRelease;
        set { if (SetProperty(ref _compressorAutoRelease, value)) SyncCompressor(); }
    }

    public double CompressorRangeDb
    {
        get => _compressorRangeDb;
        set
        {
            if (SetProperty(ref _compressorRangeDb, Math.Clamp(Math.Round(value, 1), 0.0, 72.0)))
            {
                OnPropertyChanged(nameof(CompressorRangeLabel));
                SyncCompressor();
            }
        }
    }

    public string CompressorRangeLabel => $"{CompressorRangeDb:0.0} dB";

    public double CompressorStereoLink
    {
        get => _compressorStereoLink;
        set
        {
            if (SetProperty(ref _compressorStereoLink, Math.Clamp(value, 0.0, 1.0)))
            {
                OnPropertyChanged(nameof(CompressorStereoLinkLabel));
                SyncCompressor();
            }
        }
    }

    public string CompressorStereoLinkLabel => $"{CompressorStereoLink * 100.0:0}%";

    public double CompressorGainReductionDb
    {
        get => _compressorGainReductionDb;
        private set
        {
            if (SetProperty(ref _compressorGainReductionDb, Math.Round(Math.Max(0.0, value), 1)))
            {
                OnPropertyChanged(nameof(CompressorGainReductionLabel));
            }
        }
    }

    public string CompressorGainReductionLabel => $"-{CompressorGainReductionDb:0.0} dB";

    public bool IsCompressorAdvancedMode
    {
        get => _isCompressorAdvancedMode;
        set => SetProperty(ref _isCompressorAdvancedMode, value);
    }

    public FurinaPlayerCompressorProcessor? LiveCompressor => _engine.DspChain?.Compressor;

    public event Action? CompressorTelemetryTicked;
    public event Action? CompressorStateSynced;

    public bool MultibandEnabled
    {
        get => _multibandEnabled;
        set { if (SetProperty(ref _multibandEnabled, value)) SyncMultiband(); }
    }

    public double MultibandLowCrossoverHz
    {
        get => _multibandLowCrossoverHz;
        set
        {
            if (SetProperty(ref _multibandLowCrossoverHz, Math.Clamp(Math.Round(value, 0), 40.0, 500.0)))
            {
                OnPropertyChanged(nameof(MultibandLowCrossoverLabel));
                SyncMultiband();
            }
        }
    }

    public string MultibandLowCrossoverLabel => $"{MultibandLowCrossoverHz:0} Hz";

    public double MultibandHighCrossoverHz
    {
        get => _multibandHighCrossoverHz;
        set
        {
            if (SetProperty(ref _multibandHighCrossoverHz, Math.Clamp(Math.Round(value, 0), 800.0, 8000.0)))
            {
                OnPropertyChanged(nameof(MultibandHighCrossoverLabel));
                SyncMultiband();
            }
        }
    }

    public string MultibandHighCrossoverLabel => $"{MultibandHighCrossoverHz:0} Hz";

    public double MultibandMix
    {
        get => _multibandMix;
        set
        {
            if (SetProperty(ref _multibandMix, Math.Clamp(value, 0.0, 1.0)))
            {
                OnPropertyChanged(nameof(MultibandMixLabel));
                SyncMultiband();
            }
        }
    }

    public string MultibandMixLabel => $"{MultibandMix * 100.0:0}%";

    public double MultibandStereoLink
    {
        get => _multibandStereoLink;
        set
        {
            if (SetProperty(ref _multibandStereoLink, Math.Clamp(value, 0.0, 1.0)))
            {
                OnPropertyChanged(nameof(MultibandStereoLinkLabel));
                SyncMultiband();
            }
        }
    }

    public string MultibandStereoLinkLabel => $"{MultibandStereoLink * 100.0:0}%";

    public int SelectedMultibandBandIndex
    {
        get => _selectedMultibandBandIndex;
        set
        {
            if (SetProperty(ref _selectedMultibandBandIndex, Math.Clamp(value, 0, 2)))
            {
                OnPropertyChanged(nameof(SelectedMultibandBand));
            }
        }
    }

    public MultibandBandViewModel? SelectedMultibandBand =>
        SelectedMultibandBandIndex >= 0 && SelectedMultibandBandIndex < MultibandBands.Count
            ? MultibandBands[SelectedMultibandBandIndex]
            : null;

    public FurinaPlayerMultibandProcessor? LiveMultiband => _engine.DspChain?.Multiband;

    public event Action? MultibandTelemetryTicked;
    public event Action? MultibandStateSynced;

    public bool DeEsserEnabled
    {
        get => _deEsserEnabled;
        set { if (SetProperty(ref _deEsserEnabled, value)) SyncDeEsser(); }
    }

    public double DeEsserFrequencyHz
    {
        get => _deEsserFrequencyHz;
        set
        {
            if (SetProperty(ref _deEsserFrequencyHz, Math.Clamp(Math.Round(value, 0), 2000.0, 12000.0)))
            {
                OnPropertyChanged(nameof(DeEsserFrequencyLabel));
                SyncDeEsser();
            }
        }
    }

    public string DeEsserFrequencyLabel => $"{DeEsserFrequencyHz:0} Hz";

    public double DeEsserQ
    {
        get => _deEsserQ;
        set
        {
            if (SetProperty(ref _deEsserQ, Math.Clamp(Math.Round(value, 2), 0.5, 10.0)))
            {
                OnPropertyChanged(nameof(DeEsserQLabel));
                SyncDeEsser();
            }
        }
    }

    public string DeEsserQLabel => $"Q {DeEsserQ:0.00}";

    public double DeEsserThresholdDb
    {
        get => _deEsserThresholdDb;
        set
        {
            if (SetProperty(ref _deEsserThresholdDb, Math.Clamp(Math.Round(value, 1), -40.0, 0.0)))
            {
                OnPropertyChanged(nameof(DeEsserThresholdLabel));
                SyncDeEsser();
            }
        }
    }

    public string DeEsserThresholdLabel => $"{DeEsserThresholdDb:0.0} dB";

    public double DeEsserRatio
    {
        get => _deEsserRatio;
        set
        {
            if (SetProperty(ref _deEsserRatio, Math.Clamp(Math.Round(value, 1), 1.0, 20.0)))
            {
                OnPropertyChanged(nameof(DeEsserRatioLabel));
                SyncDeEsser();
            }
        }
    }

    public string DeEsserRatioLabel => $"{DeEsserRatio:0.0}:1";

    public double DeEsserKneeDb
    {
        get => _deEsserKneeDb;
        set
        {
            if (SetProperty(ref _deEsserKneeDb, Math.Clamp(Math.Round(value, 1), 0.0, 12.0)))
            {
                OnPropertyChanged(nameof(DeEsserKneeLabel));
                SyncDeEsser();
            }
        }
    }

    public string DeEsserKneeLabel => $"{DeEsserKneeDb:0.0} dB";

    public double DeEsserMaxReductionDb
    {
        get => _deEsserMaxReductionDb;
        set
        {
            if (SetProperty(ref _deEsserMaxReductionDb, Math.Clamp(Math.Round(value, 1), 0.0, 36.0)))
            {
                OnPropertyChanged(nameof(DeEsserMaxReductionLabel));
                SyncDeEsser();
            }
        }
    }

    public string DeEsserMaxReductionLabel => $"{DeEsserMaxReductionDb:0.0} dB";

    public double DeEsserAttackMs
    {
        get => _deEsserAttackMs;
        set
        {
            if (SetProperty(ref _deEsserAttackMs, Math.Clamp(Math.Round(value, 1), 0.1, 20.0)))
            {
                OnPropertyChanged(nameof(DeEsserAttackLabel));
                SyncDeEsser();
            }
        }
    }

    public string DeEsserAttackLabel => $"{DeEsserAttackMs:0.0} ms";

    public double DeEsserReleaseMs
    {
        get => _deEsserReleaseMs;
        set
        {
            if (SetProperty(ref _deEsserReleaseMs, Math.Clamp(Math.Round(value, 0), 5.0, 200.0)))
            {
                OnPropertyChanged(nameof(DeEsserReleaseLabel));
                SyncDeEsser();
            }
        }
    }

    public string DeEsserReleaseLabel => $"{DeEsserReleaseMs:0} ms";

    public double DeEsserMix
    {
        get => _deEsserMix;
        set
        {
            if (SetProperty(ref _deEsserMix, Math.Clamp(value, 0.0, 1.0)))
            {
                OnPropertyChanged(nameof(DeEsserMixLabel));
                SyncDeEsser();
            }
        }
    }

    public string DeEsserMixLabel => $"{DeEsserMix * 100.0:0}%";

    public bool DeEsserAuditionBand
    {
        get => _deEsserAuditionBand;
        set { if (SetProperty(ref _deEsserAuditionBand, value)) SyncDeEsser(); }
    }

    public double DeEsserGainReductionDb
    {
        get => _deEsserGainReductionDb;
        private set
        {
            if (SetProperty(ref _deEsserGainReductionDb, Math.Round(Math.Max(0.0, value), 1)))
            {
                OnPropertyChanged(nameof(DeEsserGainReductionLabel));
            }
        }
    }

    public string DeEsserGainReductionLabel => $"-{DeEsserGainReductionDb:0.0} dB";

    public bool IsAudioPlaying => _engine.State == PlaybackState.Playing;

    public event Action? DeEsserTelemetryTicked;
    public event Action? DeEsserStateSynced;

    public bool TruePeakLimiterEnabled
    {
        get => _truePeakLimiterEnabled;
        set { if (SetProperty(ref _truePeakLimiterEnabled, value)) SyncLimiter(); }
    }

    public bool LimiterAutoCeiling
    {
        get => _limiterAutoCeiling;
        set
        {
            if (SetProperty(ref _limiterAutoCeiling, value))
            {
                OnPropertyChanged(nameof(IsLimiterManualCeiling));
                OnPropertyChanged(nameof(LimiterEffectiveCeilingLabel));
                SyncLimiter();
            SyncOutputSafety();
            }
        }
    }

    public bool IsLimiterManualCeiling => !LimiterAutoCeiling;

    public double LimiterManualCeilingDb
    {
        get => _limiterManualCeilingDb;
        set
        {
            if (SetProperty(ref _limiterManualCeilingDb, Math.Clamp(Math.Round(value, 1), -12.0, 0.0)))
            {
                OnPropertyChanged(nameof(LimiterManualCeilingLabel));
                OnPropertyChanged(nameof(LimiterEffectiveCeilingLabel));
                SyncLimiter();
            SyncOutputSafety();
            }
        }
    }

    public string LimiterManualCeilingLabel => $"{LimiterManualCeilingDb:0.0} dBTP";

    public string LimiterEffectiveCeilingLabel => LimiterAutoCeiling
        ? (_engine.DspChain?.Limiter.SrcActive == true ? "-1.0 dBTP (自动·SRC)" : "0.0 dBTP (自动)")
        : $"{LimiterManualCeilingDb:0.0} dBTP (手动)";

    public double LimiterReleaseMs
    {
        get => _limiterReleaseMs;
        set
        {
            if (SetProperty(ref _limiterReleaseMs, Math.Clamp(Math.Round(value, 0), 10.0, 1000.0)))
            {
                OnPropertyChanged(nameof(LimiterReleaseLabel));
                SyncLimiter();
            SyncOutputSafety();
            }
        }
    }

    public string LimiterReleaseLabel => $"{LimiterReleaseMs:0} ms";

    public double LimiterGainReductionDb
    {
        get => _limiterGainReductionDb;
        private set
        {
            if (SetProperty(ref _limiterGainReductionDb, Math.Round(Math.Max(0.0, value), 1)))
            {
                OnPropertyChanged(nameof(LimiterGainReductionLabel));
            }
        }
    }

    public string LimiterGainReductionLabel => $"-{LimiterGainReductionDb:0.0} dB";

    public double LimiterInputPeakDb
    {
        get => _limiterInputPeakDb;
        private set { if (SetProperty(ref _limiterInputPeakDb, value)) OnPropertyChanged(nameof(LimiterInputPeakLabel)); }
    }

    public double LimiterOutputPeakDb
    {
        get => _limiterOutputPeakDb;
        private set { if (SetProperty(ref _limiterOutputPeakDb, value)) OnPropertyChanged(nameof(LimiterOutputPeakLabel)); }
    }

    public int LimiterHistoryOvers
    {
        get => _limiterHistoryOvers;
        private set => SetProperty(ref _limiterHistoryOvers, value);
    }

    public string LimiterInputPeakLabel => LimiterInputPeakDb <= -90.0 ? "--" : $"{LimiterInputPeakDb:0.0} dBTP";
    public string LimiterOutputPeakLabel => LimiterOutputPeakDb <= -90.0 ? "--" : $"{LimiterOutputPeakDb:0.0} dBTP";

    public bool LimiterEnabled
    {
        get => _safetyLimiterEnabled;
        set
        {
            if (SetProperty(ref _safetyLimiterEnabled, value))
            {
                SyncOutputSafety();
            }
        }
    }

    public event Action? OutputSafetyStateSynced;

    public bool IsSrcActiveForSafety =>
        _engine.DspChain?.Limiter.SrcActive == true ||
        !string.Equals(_srcMode, "off", StringComparison.OrdinalIgnoreCase);

    public bool DcHighpassEnabled
    {
        get => _dcHighpassEnabled;
        set { if (SetProperty(ref _dcHighpassEnabled, value)) SyncOutputSafety(); }
    }

    public double DcHighpassCutoffHz
    {
        get => _dcHighpassCutoffHz;
        set
        {
            double clamped = Math.Clamp(Math.Round(value, 1), 2.0, 20.0);
            if (SetProperty(ref _dcHighpassCutoffHz, clamped)) SyncOutputSafety();
        }
    }

    public double SafeVolumeCapDb
    {
        get => _safeVolumeCapDb;
        set
        {
            double clamped = Math.Clamp(Math.Round(value, 1), -12.0, -0.1);
            if (SetProperty(ref _safeVolumeCapDb, clamped)) SyncOutputSafety();
        }
    }

    public bool AntiPopFadeEnabled
    {
        get => _antiPopFadeEnabled;
        set { if (SetProperty(ref _antiPopFadeEnabled, value)) SyncOutputSafety(); }
    }

    public double AntiPopFadeMs
    {
        get => _antiPopFadeMs;
        set
        {
            double clamped = Math.Clamp(Math.Round(value, 0), 0.0, 200.0);
            if (SetProperty(ref _antiPopFadeMs, clamped)) SyncOutputSafety();
        }
    }

    public void TriggerAntiPopFade() => _engine.DspChain?.TriggerAntiPopFade();

    private void SyncOutputSafety()
    {
        var chain = _engine.DspChain;
        if (chain != null)
        {
            chain.SafetyLimiterEnabled = _safetyLimiterEnabled;
            chain.DcHighpassEnabled = _dcHighpassEnabled;
            chain.DcHighpassCutoffHz = (float)_dcHighpassCutoffHz;
            chain.SafeVolumeCapDb = (float)_safeVolumeCapDb;
            chain.AntiPopFadeEnabled = _antiPopFadeEnabled;
            chain.AntiPopFadeMs = (float)_antiPopFadeMs;
        }
        OutputSafetyStateSynced?.Invoke();
    }

    #endregion

    #region Tone & Correction Properties

    public bool EqEnabled
    {
        get => _eqEnabled;
        set
        {
            if (SetProperty(ref _eqEnabled, value))
            {
                var eq = _engine.DspChain?.Eq;
                if (eq != null) eq.Enabled = value;
            }
        }
    }

    public double EqPreampDb
    {
        get => _eqPreampDb;
        set
        {
            double clamped = Math.Clamp(Math.Round(value, 1), -15.0, 15.0);
            if (SetProperty(ref _eqPreampDb, clamped))
            {
                var eq = _engine.DspChain?.Eq;
                if (eq != null) eq.PreampDb = clamped;
                OnPropertyChanged(nameof(EqPreampLabel));
            }
        }
    }

    public bool IsEqGraphicMode
    {
        get => _isEqGraphicMode;
        set => SetProperty(ref _isEqGraphicMode, value);
    }

    public IReadOnlyList<FurinaPlayerBiquadFilter> ParametricEqBands => _parametricEqBands;

    public event Action<float[]?>? EqSpectrumTicked;
    public event Action? ParametricEqStateSynced;

    public string EqPreampLabel => EqPreampDb > 0 ? $"+{EqPreampDb:0.0} dB" : $"{EqPreampDb:0.0} dB";

    public IReadOnlyList<double> EqBandGainsSnapshot => (double[])_eqGainsSnapshot.Clone();

    public event Action? HeadphoneStateSynced;
    public event Action<string?, string?>? HeadphoneViewNavigationRequested;

    public void RequestHeadphoneViewNavigation(string? vendorName, string? modelName = null)
        => HeadphoneViewNavigationRequested?.Invoke(vendorName, modelName);

    public AutoEqPreset? ImportedAutoEqPreset => _pendingAutoEqPreset;

    public bool CalibrationEnabled
    {
        get => _calibrationEnabled;
        set
        {
            if (SetProperty(ref _calibrationEnabled, value))
            {
                var eq = _engine.DspChain?.Eq;
                if (eq != null) eq.CalibrationEnabled = value;
                CalibrationStatus = value
                    ? $"已启用: {SelectedHeadphone?.DisplayName ?? _pendingAutoEqPreset?.Name ?? "校准预设"}"
                    : "校准已旁路";
            }
        }
    }

    public double CalibrationPreampDb
    {
        get => _calibrationPreampDb;
        set
        {
            double clamped = Math.Clamp(Math.Round(value, 1), -15.0, 6.0);
            if (SetProperty(ref _calibrationPreampDb, clamped))
            {
                var eq = _engine.DspChain?.Eq;
                if (eq != null) eq.CalibrationPreampDb = clamped;
                OnPropertyChanged(nameof(CalibrationPreampLabel));
            }
        }
    }

    public string CalibrationPreampLabel => $"{CalibrationPreampDb:+0.0;-0.0;0.0} dB";

    public OpraHeadphonePreset? SelectedHeadphone
    {
        get => _selectedHeadphone;
        set
        {
            if (SetProperty(ref _selectedHeadphone, value) && value != null)
            {
                ApplyHeadphoneCalibration(value);
            }
        }
    }

    public string HeadphoneSearchQuery
    {
        get => _headphoneSearchQuery;
        set
        {
            if (SetProperty(ref _headphoneSearchQuery, value))
            {
                RefreshHeadphonePresets();
            }
        }
    }

    public string CalibrationStatus
    {
        get => _calibrationStatus;
        private set => SetProperty(ref _calibrationStatus, value);
    }

    public event Action? ConvolutionStateSynced;

    public FurinaPlayerConvolutionProcessor? LiveConvolution => _engine.DspChain?.Convolution;

    public bool HasLoadedConvolutionIr =>
        !string.IsNullOrWhiteSpace(_convolutionFilePath) || (_engine.DspChain?.Convolution.TapCount ?? 0) > 0;

    public bool IsAudioHostActive => _engine.DspChain != null && _engine.CurrentSampleRate > 0;

    public int EngineSampleRate => _engine.CurrentSampleRate > 0 ? _engine.CurrentSampleRate : 48000;

    public bool ConvolutionEnabled
    {
        get => _convolutionEnabled;
        set
        {
            if (SetProperty(ref _convolutionEnabled, value))
            {
                var conv = _engine.DspChain?.Convolution;
                if (conv != null) conv.Enabled = value;
                SaveSetting(s => s.FurinaPlayerConvolutionEnabled = value);
                ConvolutionStateSynced?.Invoke();
            }
        }
    }

    public string ConvolutionFilePath
    {
        get => _convolutionFilePath;
        private set
        {
            if (SetProperty(ref _convolutionFilePath, value))
            {
                OnPropertyChanged(nameof(HasLoadedConvolutionIr));
                ConvolutionStateSynced?.Invoke();
            }
        }
    }

    public double ConvolutionTrimDb
    {
        get => _convolutionTrimDb;
        set
        {
            double clamped = Math.Clamp(Math.Round(value, 1), -24.0, 12.0);
            if (SetProperty(ref _convolutionTrimDb, clamped))
            {
                var conv = _engine.DspChain?.Convolution;
                if (conv != null) conv.TrimDb = (float)clamped;
                OnPropertyChanged(nameof(ConvolutionTrimLabel));
                SaveSetting(s => s.FurinaPlayerConvolutionTrimDb = clamped);
                ConvolutionStateSynced?.Invoke();
            }
        }
    }

    public string ConvolutionTrimLabel => $"{ConvolutionTrimDb:+0.0;-0.0;0.0} dB";

    public string ConvolutionInfoText
    {
        get => _convolutionInfoText;
        private set
        {
            if (SetProperty(ref _convolutionInfoText, value))
            {
                ConvolutionStateSynced?.Invoke();
            }
        }
    }

    public bool ConvolutionClippingRisk
    {
        get => _convolutionClippingRisk;
        private set
        {
            if (SetProperty(ref _convolutionClippingRisk, value))
            {
                ConvolutionStateSynced?.Invoke();
            }
        }
    }

    public event Action? SoundEffectStateSynced;

    public string SelectedSoundEffectCategory
    {
        get => _selectedSoundEffectCategory;
        set => SetProperty(ref _selectedSoundEffectCategory, string.IsNullOrWhiteSpace(value) ? "全部" : value);
    }

    public bool IsSoundEffectActive =>
        _selectedSoundEffect != null && !string.Equals(_selectedSoundEffect.Id, "off", StringComparison.OrdinalIgnoreCase);

    public SoundEffectPresetInfo? SelectedSoundEffect
    {
        get => _selectedSoundEffect;
        set
        {
            if (SetProperty(ref _selectedSoundEffect, value) && value != null)
            {
                _engine.SetSoundEffect(value.Id, _soundEffectIntensity);
                SaveSetting(s => s.FurinaSoundEffectPreset = value.Id);
                OnPropertyChanged(nameof(IsSoundEffectActive));
                SoundEffectStateSynced?.Invoke();
            }
        }
    }

    public void SelectSoundEffectById(string presetId)
    {
        var match = SoundEffectCatalog.FirstOrDefault(x => string.Equals(x.Id, presetId, StringComparison.OrdinalIgnoreCase))
            ?? SoundEffectCatalog[0];
        SelectedSoundEffect = match;
        SoundEffectStateSynced?.Invoke();
    }

    public double SoundEffectIntensity
    {
        get => _soundEffectIntensity;
        set
        {
            double clamped = Math.Clamp(Math.Round(value, 2), 0.0, 1.5);
            if (SetProperty(ref _soundEffectIntensity, clamped))
            {
                OnPropertyChanged(nameof(SoundEffectIntensityLabel));
                _engine.SetSoundEffect(SelectedSoundEffect?.Id ?? "off", clamped);
                SaveSetting(s => s.FurinaSoundEffectIntensity = clamped);
                SoundEffectStateSynced?.Invoke();
            }
        }
    }

    public string SoundEffectIntensityLabel => $"{SoundEffectIntensity * 100.0:0}%";

    public double TimbreBass
    {
        get => _timbreBass;
        set { if (SetProperty(ref _timbreBass, Math.Clamp(Math.Round(value, 1), -10.0, 10.0))) { OnPropertyChanged(nameof(TimbreBassLabel)); SyncTimbre(); } }
    }
    public string TimbreBassLabel => $"{TimbreBass:+0.0;-0.0;0.0}";

    public double TimbreMidrange
    {
        get => _timbreMidrange;
        set { if (SetProperty(ref _timbreMidrange, Math.Clamp(Math.Round(value, 1), -10.0, 10.0))) { OnPropertyChanged(nameof(TimbreMidrangeLabel)); SyncTimbre(); } }
    }
    public string TimbreMidrangeLabel => $"{TimbreMidrange:+0.0;-0.0;0.0}";

    public double TimbreTreble
    {
        get => _timbreTreble;
        set { if (SetProperty(ref _timbreTreble, Math.Clamp(Math.Round(value, 1), -10.0, 10.0))) { OnPropertyChanged(nameof(TimbreTrebleLabel)); SyncTimbre(); } }
    }
    public string TimbreTrebleLabel => $"{TimbreTreble:+0.0;-0.0;0.0}";

    public double TimbreThickness
    {
        get => _timbreThickness;
        set { if (SetProperty(ref _timbreThickness, Math.Clamp(Math.Round(value, 1), -10.0, 10.0))) { OnPropertyChanged(nameof(TimbreThicknessLabel)); SyncTimbre(); } }
    }
    public string TimbreThicknessLabel => $"{TimbreThickness:+0.0;-0.0;0.0}";

    public double TimbreClarity
    {
        get => _timbreClarity;
        set { if (SetProperty(ref _timbreClarity, Math.Clamp(Math.Round(value, 1), -10.0, 10.0))) { OnPropertyChanged(nameof(TimbreClarityLabel)); SyncTimbre(); } }
    }
    public string TimbreClarityLabel => $"{TimbreClarity:+0.0;-0.0;0.0}";

    public double TimbreSoundstage
    {
        get => _timbreSoundstage;
        set { if (SetProperty(ref _timbreSoundstage, Math.Clamp(Math.Round(value, 1), -10.0, 10.0))) { OnPropertyChanged(nameof(TimbreSoundstageLabel)); SyncTimbre(); } }
    }
    public string TimbreSoundstageLabel => $"{TimbreSoundstage:+0.0;-0.0;0.0}";

    public FurinaNeoverbProcessor ActiveNeoverbProcessor => _engine.DspChain?.Neoverb ?? _neoverbMirror;

    public event Action? NeoverbStateSynced;

    public int NeoverbActiveEqTab
    {
        get => _neoverbActiveEqTab;
        set => SetProperty(ref _neoverbActiveEqTab, Math.Clamp(value, 0, 1));
    }

    public bool NeoverbAdvancedExpanded
    {
        get => _neoverbAdvancedExpanded;
        set => SetProperty(ref _neoverbAdvancedExpanded, value);
    }

    public bool NeoverbAssistantOpen
    {
        get => _neoverbAssistantOpen;
        set => SetProperty(ref _neoverbAssistantOpen, value);
    }

    public bool NeoverbEnabled
    {
        get => _neoverbEnabled;
        set { if (SetProperty(ref _neoverbEnabled, value)) SyncNeoverb(); }
    }

    public double NeoverbBlendX
    {
        get => _neoverbBlendX;
        set { if (SetProperty(ref _neoverbBlendX, Math.Clamp(value, 0.0, 1.0))) { OnPropertyChanged(nameof(NeoverbBlendWeightsLabel)); SyncNeoverb(); } }
    }

    public double NeoverbBlendY
    {
        get => _neoverbBlendY;
        set { if (SetProperty(ref _neoverbBlendY, Math.Clamp(value, 0.0, 1.0))) { OnPropertyChanged(nameof(NeoverbBlendWeightsLabel)); SyncNeoverb(); } }
    }

    public string NeoverbBlendWeightsLabel
    {
        get
        {
            double y = Math.Clamp(NeoverbBlendY, 0.0, 1.0);
            double x = Math.Clamp(NeoverbBlendX, 0.0, 1.0);
            double wRefl = 1.0 - y;
            double wHall = y * x;
            double wPlate = y * (1.0 - x);
            return $"早期反射 {wRefl * 100:0}% · Plate {wPlate * 100:0}% · Hall {wHall * 100:0}%";
        }
    }

    public double NeoverbReflectionsSpace
    {
        get => _neoverbReflectionsSpace;
        set { if (SetProperty(ref _neoverbReflectionsSpace, Math.Clamp(Math.Round(value, 0), 0.0, 100.0))) { OnPropertyChanged(nameof(NeoverbReflectionsLabel)); SyncNeoverb(); } }
    }
    public string NeoverbReflectionsLabel => $"{NeoverbReflectionsSpace:0}%";

    public double NeoverbPlateSpace
    {
        get => _neoverbPlateSpace;
        set { if (SetProperty(ref _neoverbPlateSpace, Math.Clamp(Math.Round(value, 2), 0.2, 6.0))) { OnPropertyChanged(nameof(NeoverbPlateLabel)); SyncNeoverb(); } }
    }
    public string NeoverbPlateLabel => $"{NeoverbPlateSpace:0.00} s";

    public double NeoverbHallSpace
    {
        get => _neoverbHallSpace;
        set { if (SetProperty(ref _neoverbHallSpace, Math.Clamp(Math.Round(value, 2), 0.4, 12.0))) { OnPropertyChanged(nameof(NeoverbHallLabel)); SyncNeoverb(); } }
    }
    public string NeoverbHallLabel => $"{NeoverbHallSpace:0.00} s";

    public int NeoverbHallFlavorIndex
    {
        get => _neoverbHallFlavorIndex;
        set { if (SetProperty(ref _neoverbHallFlavorIndex, Math.Clamp(value, 0, 2))) SyncNeoverb(); }
    }

    public double NeoverbPreDelayMs
    {
        get => _neoverbPreDelayMs;
        set { if (SetProperty(ref _neoverbPreDelayMs, Math.Clamp(Math.Round(value, 0), 0.0, 1000.0))) { OnPropertyChanged(nameof(NeoverbPreDelayLabel)); SyncNeoverb(); } }
    }
    public string NeoverbPreDelayLabel => $"{NeoverbPreDelayMs:0} ms";

    public double NeoverbSmoothPct
    {
        get => _neoverbSmoothPct;
        set { if (SetProperty(ref _neoverbSmoothPct, Math.Clamp(Math.Round(value, 0), 0.0, 100.0))) { OnPropertyChanged(nameof(NeoverbSmoothLabel)); SyncNeoverb(); } }
    }
    public string NeoverbSmoothLabel => $"{NeoverbSmoothPct:0}%";

    public double NeoverbDryWetPct
    {
        get => _neoverbDryWetPct;
        set { if (SetProperty(ref _neoverbDryWetPct, Math.Clamp(Math.Round(value, 0), 0.0, 100.0))) { OnPropertyChanged(nameof(NeoverbDryWetLabel)); SyncNeoverb(); } }
    }
    public string NeoverbDryWetLabel => $"{NeoverbDryWetPct:0}%";

    public double NeoverbLevelDb
    {
        get => _neoverbLevelDb;
        set { if (SetProperty(ref _neoverbLevelDb, Math.Clamp(Math.Round(value, 1), -24.0, 6.0))) { OnPropertyChanged(nameof(NeoverbLevelLabel)); SyncNeoverb(); } }
    }
    public string NeoverbLevelLabel => $"{NeoverbLevelDb:+0.0;-0.0;0.0} dB";

    public double NeoverbModRateHz
    {
        get => _neoverbModRateHz;
        set { if (SetProperty(ref _neoverbModRateHz, Math.Clamp(Math.Round(value, 2), 0.05, 5.0))) { OnPropertyChanged(nameof(NeoverbModRateLabel)); SyncNeoverb(); } }
    }
    public string NeoverbModRateLabel => $"{NeoverbModRateHz:0.00} Hz";

    public double NeoverbModDepthPct
    {
        get => _neoverbModDepthPct;
        set { if (SetProperty(ref _neoverbModDepthPct, Math.Clamp(Math.Round(value, 0), 0.0, 125.0))) { OnPropertyChanged(nameof(NeoverbModDepthLabel)); SyncNeoverb(); } }
    }
    public string NeoverbModDepthLabel => $"{NeoverbModDepthPct:0}%";

    public bool NeoverbAutoCutEnabled
    {
        get => _neoverbAutoCutEnabled;
        set { if (SetProperty(ref _neoverbAutoCutEnabled, value)) SyncNeoverb(); }
    }

    public NeoverbPreset? SelectedNeoverbPreset
    {
        get => _selectedNeoverbPreset;
        set
        {
            if (SetProperty(ref _selectedNeoverbPreset, value) && value != null)
            {
                ApplyNeoverbPreset(value);
            }
        }
    }

    #endregion

    #region Spatial & Routing Properties

    public bool CrossfeedEnabled
    {
        get => _crossfeedEnabled;
        set
        {
            if (SetProperty(ref _crossfeedEnabled, value))
            {
                SyncCrossfeed();
            }
        }
    }

    public double CrossfeedAmount
    {
        get => _crossfeedAmount;
        set
        {
            if (SetProperty(ref _crossfeedAmount, Math.Clamp(value, 0.0, 1.0)))
            {
                OnPropertyChanged(nameof(CrossfeedAmountLabel));
                SyncCrossfeed();
            }
        }
    }

    public string CrossfeedAmountLabel => $"{(int)Math.Round(CrossfeedAmount * 100)}%";

    public double CrossfeedCutoffHz
    {
        get => _crossfeedCutoffHz;
        set
        {
            if (SetProperty(ref _crossfeedCutoffHz, Math.Clamp(Math.Round(value, 0), 200.0, 2000.0)))
            {
                OnPropertyChanged(nameof(CrossfeedCutoffLabel));
                SyncCrossfeed();
            }
        }
    }

    public string CrossfeedCutoffLabel => $"{CrossfeedCutoffHz:0} Hz";

    public event Action? CrossfeedStateSynced;

    public string CrossfeedModel
    {
        get => _crossfeedModel;
        set
        {
            string normalized = string.IsNullOrWhiteSpace(value) ? "mid_side" : value;
            if (SetProperty(ref _crossfeedModel, normalized))
            {
                if (_engine.DspChain?.Spatial != null)
                {
                    _engine.DspChain.Spatial.CrossfeedModel = normalized;
                }
                CrossfeedStateSynced?.Invoke();
            }
        }
    }

    public bool StereoFieldEnabled
    {
        get => _stereoFieldEnabled;
        set { if (SetProperty(ref _stereoFieldEnabled, value)) SyncStereoField(); }
    }

    public double StereoWidth
    {
        get => _stereoWidth;
        set
        {
            if (SetProperty(ref _stereoWidth, Math.Clamp(Math.Round(value, 2), 0.0, 2.0)))
            {
                OnPropertyChanged(nameof(StereoWidthLabel));
                SyncStereoField();
            }
        }
    }

    public string StereoWidthLabel => $"{StereoWidth * 100.0:0}% ({StereoWidth:0.00}x)";

    public double StereoCenterGainDb
    {
        get => _stereoCenterGainDb;
        set
        {
            if (SetProperty(ref _stereoCenterGainDb, Math.Clamp(Math.Round(value, 1), -12.0, 12.0)))
            {
                OnPropertyChanged(nameof(StereoCenterGainLabel));
                SyncStereoField();
            }
        }
    }

    public string StereoCenterGainLabel => $"{StereoCenterGainDb:+0.0;-0.0;0.0} dB";

    public double StereoSideGainDb
    {
        get => _stereoSideGainDb;
        set
        {
            if (SetProperty(ref _stereoSideGainDb, Math.Clamp(Math.Round(value, 1), -12.0, 12.0)))
            {
                OnPropertyChanged(nameof(StereoSideGainLabel));
                SyncStereoField();
            }
        }
    }

    public string StereoSideGainLabel => $"{StereoSideGainDb:+0.0;-0.0;0.0} dB";

    public event Action? StereoFieldStateSynced;

    public double StereoMonoBassHz
    {
        get => _stereoMonoBassHz;
        set
        {
            double clamped = Math.Clamp(Math.Round(value, 0), 20.0, 300.0);
            if (SetProperty(ref _stereoMonoBassHz, clamped))
            {
                SyncStereoField();
            }
        }
    }

    public bool ChannelToolEnabled
    {
        get => _channelToolEnabled;
        set { if (SetProperty(ref _channelToolEnabled, value)) SyncChannelTool(); }
    }

    public double ChannelBalance
    {
        get => _channelBalance;
        set
        {
            if (SetProperty(ref _channelBalance, Math.Clamp(Math.Round(value, 2), -1.0, 1.0)))
            {
                OnPropertyChanged(nameof(ChannelBalanceLabel));
                SyncChannelTool();
            }
        }
    }

    public string ChannelBalanceLabel => Math.Abs(ChannelBalance) < 0.01
        ? "居中 (0%)"
        : (ChannelBalance < 0 ? $"偏左 {Math.Abs(ChannelBalance) * 100:0}%" : $"偏右 {ChannelBalance * 100:0}%");

    public double ChannelLeftGainDb
    {
        get => _channelLeftGainDb;
        set
        {
            if (SetProperty(ref _channelLeftGainDb, Math.Clamp(Math.Round(value, 2), -12.0, 6.0)))
            {
                OnPropertyChanged(nameof(ChannelLeftGainLabel));
                SyncChannelTool();
            }
        }
    }

    public string ChannelLeftGainLabel => $"{ChannelLeftGainDb:+0.00;-0.00;0.00} dB";

    public double ChannelRightGainDb
    {
        get => _channelRightGainDb;
        set
        {
            if (SetProperty(ref _channelRightGainDb, Math.Clamp(Math.Round(value, 2), -12.0, 6.0)))
            {
                OnPropertyChanged(nameof(ChannelRightGainLabel));
                SyncChannelTool();
            }
        }
    }

    public string ChannelRightGainLabel => $"{ChannelRightGainDb:+0.00;-0.00;0.00} dB";

    public bool ChannelConstantPower
    {
        get => _channelConstantPower;
        set { if (SetProperty(ref _channelConstantPower, value)) SyncChannelTool(); }
    }

    public double ChannelLeftDelayMs
    {
        get => _channelLeftDelayMs;
        set
        {
            if (SetProperty(ref _channelLeftDelayMs, Math.Clamp(Math.Round(value, 2), 0.0, 10.0)))
            {
                OnPropertyChanged(nameof(ChannelLeftDelayLabel));
                SyncChannelTool();
            }
        }
    }

    public string ChannelLeftDelayLabel => $"{ChannelLeftDelayMs:0.00} ms";

    public double ChannelRightDelayMs
    {
        get => _channelRightDelayMs;
        set
        {
            if (SetProperty(ref _channelRightDelayMs, Math.Clamp(Math.Round(value, 2), 0.0, 10.0)))
            {
                OnPropertyChanged(nameof(ChannelRightDelayLabel));
                SyncChannelTool();
            }
        }
    }

    public string ChannelRightDelayLabel => $"{ChannelRightDelayMs:0.00} ms";

    public int ChannelMonoModeIndex
    {
        get => _channelMonoModeIndex;
        set { if (SetProperty(ref _channelMonoModeIndex, Math.Clamp(value, 0, 3))) SyncChannelTool(); }
    }

    public bool ChannelSwapLr
    {
        get => _channelSwapLr;
        set { if (SetProperty(ref _channelSwapLr, value)) SyncChannelTool(); }
    }

    public bool ChannelInvertLeft
    {
        get => _channelInvertLeft;
        set { if (SetProperty(ref _channelInvertLeft, value)) SyncChannelTool(); }
    }

    public bool ChannelInvertRight
    {
        get => _channelInvertRight;
        set { if (SetProperty(ref _channelInvertRight, value)) SyncChannelTool(); }
    }

    public event Action? ChannelMatrixStateSynced;

    public int ChannelMatrixPresetIndex
    {
        get => _channelMatrixPresetIndex;
        set
        {
            if (SetProperty(ref _channelMatrixPresetIndex, Math.Clamp(value, 0, 5)))
            {
                ApplyChannelMatrixPreset((ChannelMatrixPreset)value);
            }
        }
    }

    public bool ChannelMatrixCustomEnabled
    {
        get => _channelMatrixCustomEnabled;
        set
        {
            if (SetProperty(ref _channelMatrixCustomEnabled, value))
            {
                SyncChannelMatrixDirect(persist: true);
                ChannelMatrixStateSynced?.Invoke();
            }
        }
    }

    public double MatrixL2L
    {
        get => _matrixL2L;
        set
        {
            if (SetProperty(ref _matrixL2L, Math.Clamp(Math.Round(value, 2), -2.0, 2.0)))
            {
                OnPropertyChanged(nameof(MatrixL2LLabel));
                SyncChannelMatrixDirect(persist: false);
                ChannelMatrixStateSynced?.Invoke();
            }
        }
    }
    public string MatrixL2LLabel => $"{MatrixL2L:0.00}";

    public double MatrixR2L
    {
        get => _matrixR2L;
        set
        {
            if (SetProperty(ref _matrixR2L, Math.Clamp(Math.Round(value, 2), -2.0, 2.0)))
            {
                OnPropertyChanged(nameof(MatrixR2LLabel));
                SyncChannelMatrixDirect(persist: false);
                ChannelMatrixStateSynced?.Invoke();
            }
        }
    }
    public string MatrixR2LLabel => $"{MatrixR2L:0.00}";

    public double MatrixL2R
    {
        get => _matrixL2R;
        set
        {
            if (SetProperty(ref _matrixL2R, Math.Clamp(Math.Round(value, 2), -2.0, 2.0)))
            {
                OnPropertyChanged(nameof(MatrixL2RLabel));
                SyncChannelMatrixDirect(persist: false);
                ChannelMatrixStateSynced?.Invoke();
            }
        }
    }
    public string MatrixL2RLabel => $"{MatrixL2R:0.00}";

    public double MatrixR2R
    {
        get => _matrixR2R;
        set
        {
            if (SetProperty(ref _matrixR2R, Math.Clamp(Math.Round(value, 2), -2.0, 2.0)))
            {
                OnPropertyChanged(nameof(MatrixR2RLabel));
                SyncChannelMatrixDirect(persist: false);
                ChannelMatrixStateSynced?.Invoke();
            }
        }
    }
    public string MatrixR2RLabel => $"{MatrixR2R:0.00}";

    #endregion

    #region Hi-Res & Rack Properties

    public bool ResamplerEnabled => SrcModeIndex != 0;

    public int SrcModeIndex
    {
        get => _srcModeIndex;
        set
        {
            if (SetProperty(ref _srcModeIndex, Math.Clamp(value, 0, 5)))
            {
                _srcMode = value switch
                {
                    1 => "compatibility48",
                    2 => "family2x",
                    3 => "family4x",
                    4 => "family8x",
                    5 => "custom",
                    _ => "off"
                };
                OnPropertyChanged(nameof(ResamplerEnabled));
                OnPropertyChanged(nameof(IsSrcCustomRateVisible));
                SyncSrcConfig(reopenIfRateChanged: true);
            }
        }
    }

    public bool IsSrcCustomRateVisible => SrcModeIndex == 5;

    public int SrcCustomRateIndex
    {
        get => _srcCustomRateIndex;
        set
        {
            if (SetProperty(ref _srcCustomRateIndex, Math.Clamp(value, 0, 3)))
            {
                SyncSrcConfig(reopenIfRateChanged: true);
            }
        }
    }

    public int SrcQualityIndex
    {
        get => _srcQualityIndex;
        set
        {
            if (SetProperty(ref _srcQualityIndex, Math.Clamp(value, 0, 2)))
            {
                SyncSrcConfig(reopenIfRateChanged: false);
            }
        }
    }

    public FurinaSrcFilterProfileSpec? SelectedFilter1x
    {
        get => _selectedFilter1x;
        set
        {
            if (SetProperty(ref _selectedFilter1x, value) && value != null)
            {
                SyncSrcConfig(reopenIfRateChanged: false);
            }
        }
    }

    public FurinaSrcFilterProfileSpec? SelectedFilterNx
    {
        get => _selectedFilterNx;
        set
        {
            if (SetProperty(ref _selectedFilterNx, value) && value != null)
            {
                SyncSrcConfig(reopenIfRateChanged: false);
            }
        }
    }

    public int SrcDitherIndex
    {
        get => _srcDitherIndex;
        set
        {
            if (SetProperty(ref _srcDitherIndex, Math.Clamp(value, 0, 5)))
            {
                SyncSrcConfig(reopenIfRateChanged: false);
            }
        }
    }

    public bool SrcMultiThread
    {
        get => _srcMultiThread;
        set
        {
            if (SetProperty(ref _srcMultiThread, value))
            {
                SyncSrcConfig(reopenIfRateChanged: false);
            }
        }
    }

    public bool SrcAbCompare
    {
        get => _srcAbCompare;
        set
        {
            if (SetProperty(ref _srcAbCompare, value))
            {
                SyncSrcConfig(reopenIfRateChanged: false);
            }
        }
    }

    public event Action? SrcStateSynced;

    public bool SrcAdvancedExpanded
    {
        get => _srcAdvancedExpanded;
        set
        {
            if (SetProperty(ref _srcAdvancedExpanded, value))
            {
                SaveSetting(s => s.FurinaSrcAdvanced = value);
                SrcStateSynced?.Invoke();
            }
        }
    }

    public string SrcModeKey => _srcMode;
    public string SrcQualityKey => _srcQualityIndex switch
    {
        1 => "balanced",
        2 => "lowLatency",
        _ => "transparent"
    };
    public string SrcDitherKey => _srcDitherIndex switch
    {
        1 => "tpdf",
        2 => "highpass-tpdf",
        3 => "ns-5",
        4 => "ns-9",
        5 => "ultra-shaped",
        _ => "off"
    };
    public string SrcComputeKey => _srcMultiThread ? "simd-mt" : "simd";

    public int SrcDisplaySourceSampleRate
    {
        get
        {
            var tel = _engine.GetFurinaSrcTelemetry();
            if (tel != null && tel.SourceSampleRate > 0) return tel.SourceSampleRate;
            return _engine.CurrentSampleRate > 0 ? _engine.CurrentSampleRate : 44100;
        }
    }

    public FurinaSrcRuntimeTelemetry? GetSrcTelemetry() => _engine.GetFurinaSrcTelemetry();

    public string SrcTelemetrySummary
    {
        get => _srcTelemetrySummary;
        private set => SetProperty(ref _srcTelemetrySummary, value);
    }

    public bool SdmEnabled
    {
        get => _sdmEnabled;
        set
        {
            if (SetProperty(ref _sdmEnabled, value))
            {
                if (value && _sdmModeIndex == 0)
                {
                    _sdmModeIndex = 2; // PcmToSdm
                    OnPropertyChanged(nameof(SdmModeIndex));
                }
                else if (!value && _sdmModeIndex != 0)
                {
                    _sdmModeIndex = 0;
                    OnPropertyChanged(nameof(SdmModeIndex));
                }
                SyncSdm();
            }
        }
    }

    public int SdmModeIndex
    {
        get => _sdmModeIndex;
        set
        {
            if (SetProperty(ref _sdmModeIndex, Math.Clamp(value, 0, 2)))
            {
                bool active = value != 0;
                if (_sdmEnabled != active)
                {
                    _sdmEnabled = active;
                    OnPropertyChanged(nameof(SdmEnabled));
                }
                SyncSdm();
            }
        }
    }

    public int SdmOrder
    {
        get => _sdmOrder;
        set
        {
            int clamped = Math.Clamp(value, 3, 8);
            if (SetProperty(ref _sdmOrder, clamped))
            {
                OnPropertyChanged(nameof(SdmOrderLabel));
                SyncSdm();
            }
        }
    }

    public string SdmOrderLabel => $"{SdmOrder} 阶 Δ-Σ";

    public int SdmOsr
    {
        get => _sdmOsr;
        private set
        {
            if (SetProperty(ref _sdmOsr, value))
            {
                OnPropertyChanged(nameof(SdmOsrLabel));
            }
        }
    }

    public string SdmOsrLabel => SdmOsr switch
    {
        64 => "DSD64 (2.82 MHz · 64×)",
        128 => "DSD128 (5.64 MHz · 128×)",
        256 => "DSD256 (11.29 MHz · 256×)",
        512 => "DSD512 (22.58 MHz · 512×)",
        _ => $"DSD{SdmOsr}"
    };

    public int SdmOsrIndex
    {
        get => _sdmOsrIndex;
        set
        {
            if (SetProperty(ref _sdmOsrIndex, Math.Clamp(value, 0, 3)))
            {
                SdmOsr = value switch
                {
                    0 => 64,
                    1 => 128,
                    2 => 256,
                    _ => 512
                };
                SyncSdm();
            }
        }
    }

    public bool SdmDopPassthrough
    {
        get => _sdmDopPassthrough;
        set { if (SetProperty(ref _sdmDopPassthrough, value)) SyncSdm(); }
    }

    public int SdmQuantizerIndex
    {
        get => _sdmQuantizerIndex;
        set
        {
            int clamped = Math.Clamp(value, 0, 4);
            if (SetProperty(ref _sdmQuantizerIndex, clamped))
            {
                _sdmExtraLoopIndex = clamped switch
                {
                    1 => 1,
                    2 => 2,
                    _ => 0
                };
                OnPropertyChanged(nameof(SdmExtraLoopIndex));
                SyncSdm();
            }
        }
    }

    public int SdmQualityProfileIndex
    {
        get => _sdmQualityProfileIndex;
        set
        {
            int clamped = Math.Clamp(value, 0, 7);
            if (SetProperty(ref _sdmQualityProfileIndex, clamped))
            {
                _sdmOrder = clamped switch
                {
                    0 => 3,
                    1 => 6,
                    3 => 8,
                    _ => 7
                };
                OnPropertyChanged(nameof(SdmOrder));
                OnPropertyChanged(nameof(SdmOrderLabel));
                SyncSdm();
            }
        }
    }

    public int SdmExtraLoopIndex
    {
        get => _sdmExtraLoopIndex;
        set
        {
            int clamped = Math.Clamp(value, 0, 2);
            if (SetProperty(ref _sdmExtraLoopIndex, clamped))
            {
                _sdmQuantizerIndex = clamped;
                OnPropertyChanged(nameof(SdmQuantizerIndex));
                SyncSdm();
            }
        }
    }

    public int SdmSoundProfileIndex
    {
        get => _sdmSoundProfileIndex;
        set { if (SetProperty(ref _sdmSoundProfileIndex, Math.Clamp(value, 0, FurinaPlayerSdmModulator.GetSoundProfileCatalog().Count - 1))) SyncSdm(); }
    }

    public int SdmFirTierIndex
    {
        get => _sdmFirTierIndex;
        set { if (SetProperty(ref _sdmFirTierIndex, Math.Clamp(value, 0, 2))) SyncSdm(); }
    }

    public int SdmComputeEngineIndex
    {
        get => _sdmComputeEngineIndex;
        set { if (SetProperty(ref _sdmComputeEngineIndex, Math.Clamp(value, 0, 2))) SyncSdm(); }
    }

    public bool SdmDsd512PreModulation
    {
        get => _sdmDsd512PreModulation;
        set { if (SetProperty(ref _sdmDsd512PreModulation, value)) SyncSdm(); }
    }

    public bool SdmAdvancedExpanded
    {
        get => _sdmAdvancedExpanded;
        set
        {
            if (SetProperty(ref _sdmAdvancedExpanded, value))
            {
                SdmStateSynced?.Invoke();
            }
        }
    }

    public int SdmAdvFilter1xIndex
    {
        get => _sdmAdvFilter1xIndex;
        set { if (SetProperty(ref _sdmAdvFilter1xIndex, Math.Clamp(value, 0, 2))) SdmStateSynced?.Invoke(); }
    }

    public int SdmAdvFilterNxIndex
    {
        get => _sdmAdvFilterNxIndex;
        set { if (SetProperty(ref _sdmAdvFilterNxIndex, Math.Clamp(value, 0, 2))) SdmStateSynced?.Invoke(); }
    }

    public event Action? SdmStateSynced;

    public FurinaPlayerSdmModulator ActiveSdmModulator => _engine.DspChain?.SdmModulator ?? _fallbackSdmModulator;

    public string SdmCurrentSourceCodec
    {
        get
        {
            string? path = _engine.CurrentTrack?.FilePath;
            if (!string.IsNullOrWhiteSpace(path))
            {
                string ext = Path.GetExtension(path).TrimStart('.').ToUpperInvariant();
                if (!string.IsNullOrWhiteSpace(ext)) return ext;
            }
            return "FLAC";
        }
    }

    public string SdmTelemetryText
    {
        get => _sdmTelemetryText;
        private set => SetProperty(ref _sdmTelemetryText, value);
    }

    public int ActiveDspModuleCount =>
        (ReplayGainEnabled ? 1 : 0) +
        (HeadroomEnabled ? 1 : 0) +
        (CompressorEnabled ? 1 : 0) +
        (MultibandEnabled ? 1 : 0) +
        (DeEsserEnabled ? 1 : 0) +
        (TruePeakLimiterEnabled ? 1 : 0) +
        (LimiterEnabled ? 1 : 0) +
        (EqEnabled ? 1 : 0) +
        (CalibrationEnabled ? 1 : 0) +
        (ConvolutionEnabled ? 1 : 0) +
        (NeoverbEnabled ? 1 : 0) +
        (CrossfeedEnabled ? 1 : 0) +
        (StereoFieldEnabled ? 1 : 0) +
        (ChannelToolEnabled ? 1 : 0) +
        (ChannelMatrixCustomEnabled ? 1 : 0) +
        (ResamplerEnabled ? 1 : 0) +
        (SdmEnabled ? 1 : 0);

    public int OutputModeIndex
    {
        get => _outputModeIndex;
        set => SetProperty(ref _outputModeIndex, Math.Clamp(value, 0, 2));
    }

    public int BufferMs
    {
        get => _bufferMs;
        set
        {
            if (SetProperty(ref _bufferMs, Math.Clamp(value, 40, 500)))
            {
                OnPropertyChanged(nameof(BufferMsLabel));
            }
        }
    }

    public string BufferMsLabel => $"{BufferMs} ms";

    public AudioDeviceInfo? SelectedAudioDevice
    {
        get => _selectedAudioDevice;
        set => SetProperty(ref _selectedAudioDevice, value);
    }

    public string DiagHealthBadge
    {
        get => _diagHealthBadge;
        private set => SetProperty(ref _diagHealthBadge, value);
    }

    public string DiagOutputSummary
    {
        get => _diagOutputSummary;
        private set => SetProperty(ref _diagOutputSummary, value);
    }

    public string DiagFormatSummary
    {
        get => _diagFormatSummary;
        private set => SetProperty(ref _diagFormatSummary, value);
    }

    public string DiagPipelineSummary
    {
        get => _diagPipelineSummary;
        private set => SetProperty(ref _diagPipelineSummary, value);
    }

    public string DiagAnomaliesText
    {
        get => _diagAnomaliesText;
        private set => SetProperty(ref _diagAnomaliesText, value);
    }

    public string DiagTraceText
    {
        get => _diagTraceText;
        private set => SetProperty(ref _diagTraceText, value);
    }

    public Vst3PluginItemViewModel? SelectedVst3Plugin
    {
        get => _selectedVst3Plugin;
        set => SetProperty(ref _selectedVst3Plugin, value);
    }

    public string Vst3StatusText
    {
        get => _vst3StatusText;
        private set => SetProperty(ref _vst3StatusText, value);
    }

    public bool IsScanningVst3
    {
        get => _isScanningVst3;
        private set => SetProperty(ref _isScanningVst3, value);
    }

    public string? ActiveVst3EditorPluginPath => Vst3EditorWindow.ActivePluginPath;

    #endregion

    public DspViewModel(AudioEngine engine, SettingsService? settings)
    {
        _engine = engine;
        _settings = settings;
        _isInitializing = true;

        try
        {
            InitializeCollections();
            LoadFromSettings();
        }
        finally
        {
            _isInitializing = false;
        }

        _meterTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(80)
        };
        _meterTimer.Tick += OnMeterTimerTick;

        _engine.TrackChanged += OnEngineTrackChanged;
        _engine.StateChanged += OnEngineStateChanged;

        // Sync initial state off UI thread for heavy VST3 / COM device enumeration
        SyncAllToEngine(includeVst3: false);
        _ = Task.Run(() =>
        {
            if (Vst3Plugins.Any(v => v.Model.Enabled))
            {
                SyncVst3Chain();
            }
        });
        _ = RefreshDevicesAndDiagnosticsAsync();
    }

    private void InitializeCollections()
    {
        string[] labels = { "31Hz", "62Hz", "125Hz", "250Hz", "500Hz", "1kHz", "2kHz", "4kHz", "8kHz", "16kHz" };
        for (int i = 0; i < labels.Length; i++)
        {
            EqBands.Add(new EqBandViewModel(i, labels[i], 0.0, OnEqBandChanged));
        }

        MultibandBands.Add(new MultibandBandViewModel(0, "低频 (Low)", "< 低频分频点", SyncMultiband));
        MultibandBands.Add(new MultibandBandViewModel(1, "中频 (Mid)", "低频 ~ 高频分频点", SyncMultiband));
        MultibandBands.Add(new MultibandBandViewModel(2, "高频 (High)", "> 高频分频点", SyncMultiband));

        foreach (var fx in FurinaSoundEffectsProcessor.Catalog)
        {
            SoundEffectCatalog.Add(fx);
        }

        foreach (var np in FurinaNeoverbProcessor.Presets)
        {
            NeoverbPresets.Add(np);
        }
        _selectedNeoverbPreset = NeoverbPresets.FirstOrDefault();

        foreach (var sp in FurinaSrcCatalog.Profiles)
        {
            SrcProfiles.Add(sp);
        }
        _selectedFilter1x = SrcProfiles.FirstOrDefault(p => p.Id == "furina-gauss-long") ?? SrcProfiles.FirstOrDefault();
        _selectedFilterNx = SrcProfiles.FirstOrDefault(p => p.Id == "furina-hb") ?? SrcProfiles.FirstOrDefault();

        RefreshHeadphonePresets();
    }

    private void LoadFromSettings()
    {
        var s = _settings?.Load();
        if (s == null) return;

        // EQ
        if (s.EqGains != null && s.EqGains.Length >= 10)
        {
            for (int i = 0; i < 10; i++)
            {
                double g = Math.Clamp(Math.Round(s.EqGains[i], 1), -12.0, 12.0);
                EqBands[i].SetQuiet(g);
                _eqGainsSnapshot[i] = g;
            }
            OnPropertyChanged(nameof(EqBandGainsSnapshot));
        }
        InitializeParametricEqBands();

        // ReplayGain
        _replayGainEnabled = s.FurinaReplayGainEnabled;
        _replayGainModeIndex = s.FurinaReplayGainMode switch
        {
            3 => 0, // Auto
            2 => 2, // Album
            _ => 1  // Track
        };
        _replayGainTargetLufs = Math.Clamp(s.FurinaReplayGainTargetLufs, -24.0, -8.0);
        _replayGainPreampDb = Math.Clamp(s.FurinaReplayGainPreampDb, -12.0, 12.0);
        _replayGainUnknownDb = Math.Clamp(s.FurinaReplayGainUnknownDb, -12.0, 0.0);
        _replayGainPreventClipping = s.FurinaReplayGainPreventClipping;
        _replayGainTruePeak = s.FurinaReplayGainTruePeak;
        _replayGainAnalyzeOnScan = s.FurinaReplayGainAnalyzeOnScan;

        // Headroom
        _headroomEnabled = s.FurinaPlayerHeadroomEnabled;
        _headroomDb = Math.Clamp(s.FurinaPlayerHeadroomDb, -12.0, 12.0);
        _dynamicLoudnessCompensation = s.FurinaPlayerDynamicLoudnessCompensation;

        // Compressor
        _compressorEnabled = s.FurinaPlayerCompressorEnabled;
        _compressorThresholdDb = Math.Clamp(s.FurinaPlayerCompressorThresholdDb, -60.0, 0.0);
        _compressorRatio = Math.Clamp(s.FurinaPlayerCompressorRatio, 1.0, 20.0);
        _compressorAttackMs = Math.Clamp(s.FurinaPlayerCompressorAttackMs, 0.1, 200.0);
        _compressorReleaseMs = Math.Clamp(s.FurinaPlayerCompressorReleaseMs, 5.0, 2000.0);
        _compressorKneeDb = Math.Clamp(s.FurinaPlayerCompressorKneeDb, 0.0, 24.0);
        _compressorMakeupDb = Math.Clamp(s.FurinaPlayerCompressorMakeupDb, -24.0, 24.0);
        _compressorMix = Math.Clamp(s.FurinaPlayerCompressorMix, 0.0, 1.0);
        _compressorDetectorModeIndex = string.Equals(s.FurinaPlayerCompressorDetectorMode, "Rms", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        _compressorSidechainHpEnabled = s.FurinaPlayerCompressorSidechainHighpassEnabled;
        _compressorSidechainHpHz = Math.Clamp(s.FurinaPlayerCompressorSidechainHighpassHz, 20.0, 400.0);
        _compressorAutoRelease = s.FurinaPlayerCompressorAutoRelease;
        _compressorRangeDb = Math.Clamp(s.FurinaPlayerCompressorRangeDb, 0.0, 72.0);
        _compressorStereoLink = Math.Clamp(s.FurinaPlayerCompressorStereoLink, 0.0, 1.0);

        // Multiband
        _multibandEnabled = s.FurinaMultibandEnabled;
        _multibandLowCrossoverHz = Math.Clamp(s.FurinaMultibandLowCrossoverHz, 40.0, 500.0);
        _multibandHighCrossoverHz = Math.Clamp(s.FurinaMultibandHighCrossoverHz, 800.0, 8000.0);
        _multibandMix = Math.Clamp(s.FurinaMultibandMix, 0.0, 1.0);
        _multibandStereoLink = Math.Clamp(s.FurinaMultibandStereoLink, 0.0, 1.0);
        MultibandBands[0].LoadFrom(s.FurinaMultibandLowEnabled, s.FurinaMultibandLowThresholdDb, s.FurinaMultibandLowRatio, s.FurinaMultibandLowAttackMs, s.FurinaMultibandLowReleaseMs, s.FurinaMultibandLowKneeDb, s.FurinaMultibandLowMakeupDb);
        MultibandBands[1].LoadFrom(s.FurinaMultibandMidEnabled, s.FurinaMultibandMidThresholdDb, s.FurinaMultibandMidRatio, s.FurinaMultibandMidAttackMs, s.FurinaMultibandMidReleaseMs, s.FurinaMultibandMidKneeDb, s.FurinaMultibandMidMakeupDb);
        MultibandBands[2].LoadFrom(s.FurinaMultibandHighEnabled, s.FurinaMultibandHighThresholdDb, s.FurinaMultibandHighRatio, s.FurinaMultibandHighAttackMs, s.FurinaMultibandHighReleaseMs, s.FurinaMultibandHighKneeDb, s.FurinaMultibandHighMakeupDb);

        // Convolution
        _convolutionEnabled = s.FurinaPlayerConvolutionEnabled;
        _convolutionFilePath = s.FurinaPlayerConvolutionFilePath ?? string.Empty;
        _convolutionTrimDb = Math.Clamp(s.FurinaPlayerConvolutionTrimDb, -24.0, 12.0);

        // Sound Effects & Timbre
        _soundEffectIntensity = Math.Clamp(s.FurinaSoundEffectIntensity, 0.0, 1.5);
        _selectedSoundEffect = SoundEffectCatalog.FirstOrDefault(x => string.Equals(x.Id, s.FurinaSoundEffectPreset, StringComparison.OrdinalIgnoreCase))
            ?? SoundEffectCatalog.FirstOrDefault();
        _timbreBass = s.TimbreBass;
        _timbreMidrange = s.TimbreMidrange;
        _timbreTreble = s.TimbreTreble;
        _timbreThickness = s.TimbreThickness;
        _timbreClarity = s.TimbreClarity;
        _timbreSoundstage = s.TimbreSoundstage;

        // Crossfeed & Stereo Field & Matrix & Channel Tool
        _crossfeedEnabled = s.FurinaPlayerCrossfeedEnabled;
        _crossfeedAmount = Math.Clamp(s.FurinaPlayerCrossfeedAmount, 0.0, 1.0);
        _crossfeedCutoffHz = Math.Clamp(s.FurinaPlayerCrossfeedCutoffHz, 200.0, 2000.0);
        _stereoFieldEnabled = s.FurinaPlayerStereoFieldEnabled;
        _stereoWidth = Math.Clamp(s.FurinaPlayerStereoWidth, 0.0, 2.0);
        _stereoCenterGainDb = Math.Clamp(s.FurinaPlayerStereoCenterGainDb, -12.0, 12.0);
        _stereoSideGainDb = Math.Clamp(s.FurinaPlayerStereoSideGainDb, -12.0, 12.0);
        _channelMatrixPresetIndex = Math.Clamp(s.FurinaPlayerChannelMatrixPreset, 0, 5);
        _channelMatrixCustomEnabled = s.FurinaPlayerChannelMatrixEnabled;
        _matrixL2L = Math.Clamp(Math.Round(s.FurinaPlayerChannelMatrixL2L, 2), -2.0, 2.0);
        _matrixR2L = Math.Clamp(Math.Round(s.FurinaPlayerChannelMatrixR2L, 2), -2.0, 2.0);
        _matrixL2R = Math.Clamp(Math.Round(s.FurinaPlayerChannelMatrixL2R, 2), -2.0, 2.0);
        _matrixR2R = Math.Clamp(Math.Round(s.FurinaPlayerChannelMatrixR2R, 2), -2.0, 2.0);

        _channelToolEnabled = s.FurinaChannelToolEnabled;
        _channelBalance = Math.Clamp(s.FurinaChannelBalance, -1.0, 1.0);
        _channelLeftGainDb = Math.Clamp(s.FurinaChannelLeftGainDb, -12.0, 6.0);
        _channelRightGainDb = Math.Clamp(s.FurinaChannelRightGainDb, -12.0, 6.0);
        _channelConstantPower = s.FurinaChannelConstantPower;
        _channelLeftDelayMs = Math.Clamp(s.FurinaChannelLeftDelayMs, 0.0, 10.0);
        _channelRightDelayMs = Math.Clamp(s.FurinaChannelRightDelayMs, 0.0, 10.0);
        _channelMonoModeIndex = (s.FurinaChannelMonoMode ?? "off").ToLowerInvariant() switch
        {
            "sum" => 1,
            "left" or "leftonly" => 2,
            "right" or "rightonly" => 3,
            _ => 0
        };
        _channelSwapLr = s.FurinaChannelSwapLeftRight;
        _channelInvertLeft = s.FurinaChannelInvertLeft;
        _channelInvertRight = s.FurinaChannelInvertRight;

        // Resampler (SRC)
        _srcMode = s.FurinaSrcMode ?? "off";
        _srcModeIndex = _srcMode.ToLowerInvariant() switch
        {
            "compatibility48" => 1,
            "family2x" => 2,
            "family4x" => 3,
            "family8x" => 4,
            "custom" => 5,
            _ => 0
        };
        _srcCustomRateIndex = s.FurinaPlayerResamplerTargetRate switch
        {
            48000 => 0,
            96000 => 1,
            384000 => 3,
            _ => 2
        };
        _srcQualityIndex = FurinaSrcCatalog.ParseQuality(s.FurinaSrcQuality) switch
        {
            FurinaSrcQualityProfile.Balanced => 1,
            FurinaSrcQualityProfile.LowLatency => 2,
            _ => 0
        };
        string f1x = FurinaSrcCatalog.NormalizeProfileId(s.FurinaSrcFilter1x, "furina-gauss-long");
        string fnx = FurinaSrcCatalog.NormalizeProfileId(s.FurinaSrcFilterNx, "furina-hb");
        _selectedFilter1x = SrcProfiles.FirstOrDefault(p => p.Id == f1x) ?? _selectedFilter1x;
        _selectedFilterNx = SrcProfiles.FirstOrDefault(p => p.Id == fnx) ?? _selectedFilterNx;
        _srcDitherIndex = FurinaSrcCatalog.ParseDitherMode(s.FurinaSrcDither) switch
        {
            FurinaDitherMode.Tpdf => 1,
            FurinaDitherMode.HighPass => 2,
            FurinaDitherMode.Ns5 => 3,
            FurinaDitherMode.Ns9 => 4,
            FurinaDitherMode.UltraShaped => 5,
            _ => 0
        };
        _srcMultiThread = FurinaSrcCatalog.ParseComputeBackend(s.FurinaSrcCompute) == FurinaComputeBackend.CpuMultiThread;
        _srcAbCompare = s.FurinaSrcAbBenchmark;
        _srcAdvancedExpanded = s.FurinaSrcAdvanced;

        // SDM / DSD
        _sdmEnabled = s.FurinaPlayerSdmEnabled;
        _sdmModeIndex = _sdmEnabled ? 2 : 0;
        _sdmQualityProfileIndex = s.FurinaPlayerSdmQualityProfile switch
        {
            "hifi" => 1,
            "reference" => 2,
            "insane" => 3,
            "adaptive" => 4,
            "adaptive-light" => 5,
            "adaptive-super" => 6,
            "reference-ec" => 7,
            _ => s.FurinaPlayerSdmOrder >= 8 ? 3 : (s.FurinaPlayerSdmOrder == 7 ? 2 : (s.FurinaPlayerSdmOrder == 6 ? 1 : 0))
        };
        _sdmOrder = _sdmQualityProfileIndex switch { 0 => 3, 1 => 6, 3 => 8, _ => 7 };
        _sdmExtraLoopIndex = s.FurinaPlayerSdmExtraLoop switch
        {
            "extra" => 1,
            "horizon" => 2,
            _ => 0
        };
        _sdmQuantizerIndex = _sdmExtraLoopIndex;
        _sdmOsr = s.FurinaPlayerSdmRate is 64 or 128 or 256 or 512 ? s.FurinaPlayerSdmRate : 128;
        _sdmOsrIndex = _sdmOsr switch
        {
            64 => 0,
            256 => 2,
            512 => 3,
            _ => 1
        };
        _sdmSoundProfileIndex = Math.Clamp(s.FurinaPlayerSdmSoundProfile, 0, FurinaPlayerSdmModulator.GetSoundProfileCatalog().Count - 1);
        _sdmFirTierIndex = Math.Clamp(s.FurinaPlayerSdmFirTier, 0, 2);
        _sdmComputeEngineIndex = Math.Clamp(s.FurinaPlayerSdmCompute, 0, 2);
        _sdmDopPassthrough = s.FurinaPlayerSdmDopPassthrough;
        _sdmDsd512PreModulation = s.FurinaPlayerSdmDsd512PreModulation;

        // Output
        _outputModeIndex = s.OutputMode switch
        {
            OutputMode.WasapiExclusive => 1,
            OutputMode.Asio => 2,
            _ => 0
        };
        _bufferMs = s.BufferMilliseconds > 0 ? Math.Clamp(s.BufferMilliseconds, 40, 500) : 200;

        // VST3
        Vst3Folders.Clear();
        if (s.Vst3ScanFolders != null && s.Vst3ScanFolders.Count > 0)
        {
            foreach (var dir in s.Vst3ScanFolders)
            {
                if (!string.IsNullOrWhiteSpace(dir) &&
                    !Vst3Folders.Any(x => string.Equals(x, dir, StringComparison.OrdinalIgnoreCase)))
                {
                    Vst3Folders.Add(dir.Trim());
                }
            }
        }
        if (Vst3Folders.Count == 0)
        {
            foreach (var dir in Vst3Scanner.GetDefaultScanDirectories())
            {
                Vst3Folders.Add(dir);
            }
        }

        Vst3Plugins.Clear();
        if (s.Vst3Plugins != null)
        {
            foreach (var p in s.Vst3Plugins)
            {
                Vst3Plugins.Add(new Vst3PluginItemViewModel(p, SyncVst3Chain));
            }
        }
        SelectedVst3Plugin ??= Vst3Plugins.FirstOrDefault();
    }

    public void SetViewActive(bool active)
    {
        _isViewActive = active;
        UpdateMeterTimerState();
        if (active)
        {
            RefreshMetersOnce();
        }
    }

    private void OnEngineTrackChanged(Track? _)
    {
        Dispatcher.UIThread.Post(() =>
        {
            SyncAllToEngine();
            RefreshMetersOnce();
        });
    }

    private void OnEngineStateChanged(PlaybackState state)
    {
        Dispatcher.UIThread.Post(() =>
        {
            UpdateMeterTimerState();
            if (state == PlaybackState.Playing)
            {
                SyncAllToEngine();
            }
        });
    }

    private void UpdateMeterTimerState()
    {
        bool shouldRun = _isViewActive && _engine.State == PlaybackState.Playing;
        if (shouldRun && !_meterTimer.IsEnabled)
        {
            _meterTimer.Start();
        }
        else if (!shouldRun && _meterTimer.IsEnabled)
        {
            _meterTimer.Stop();
        }
    }

    private void OnMeterTimerTick(object? sender, EventArgs e)
    {
        RefreshMetersOnce();
    }

    private void RefreshMetersOnce()
    {
        LiveInputPeakDb = _engine.LatestInputPeakDb;
        LiveOutputPeakDb = _engine.LatestOutputPeakDb;
        LiveTruePeakDb = _engine.LatestTruePeakDb;

        var chain = _engine.DspChain;
        if (chain != null)
        {
            CompressorGainReductionDb = chain.Compressor.GainReductionDb;
            DeEsserGainReductionDb = chain.DeEsser.CurrentGainReductionDb;

            for (int i = 0; i < 3 && i < MultibandBands.Count; i++)
            {
                MultibandBands[i].GainReductionDb = chain.Multiband.Bands[i].GainReductionDb;
            }

            LimiterGainReductionDb = chain.Limiter.CurrentGainReductionDb;
            LimiterInputPeakDb = chain.Limiter.InputPeakDb;
            LimiterOutputPeakDb = chain.Limiter.DspAfterPeakDb;
            LimiterHistoryOvers = chain.Limiter.HistoryOverCeilingCount;

            ConvolutionClippingRisk = chain.Convolution.ClippingRisk;
        }

        if (SelectedModuleKey == "level_gain")
        {
            RefreshReplayGainStatus();
        }
        else if (SelectedModuleKey == "resampler")
        {
            RefreshSrcTelemetry();
        }
        else if (SelectedModuleKey == "dsd")
        {
            RefreshSdmTelemetry();
        }
        else if (SelectedModuleKey == "compressor")
        {
            CompressorTelemetryTicked?.Invoke();
        }
        else if (SelectedModuleKey == "multiband")
        {
            MultibandTelemetryTicked?.Invoke();
        }
        else if (SelectedModuleKey == "deesser")
        {
            DeEsserTelemetryTicked?.Invoke();
        }
        else if (SelectedModuleKey == "param_eq")
        {
            float[] spec64 = new float[64];
            EqSpectrumTicked?.Invoke(TryGetCurrentSpectrum64(spec64) ? spec64 : null);
        }
    }

    private void SyncAllToEngine(bool includeVst3 = true)
    {
        bool prevInit = _isInitializing;
        _isInitializing = true;
        try
        {
            SyncEqToChain();
            SyncCalibrationToChain();
            SyncReplayGain();
            SyncHeadroom();
            SyncCompressor();
            SyncMultiband();
            SyncDeEsser();
            SyncLimiter();
            SyncOutputSafety();
            SyncConvolutionToChain();
            SyncTimbre();
            SyncNeoverb();
            SyncCrossfeed();
            _engine.SetFurinaVirtualStage(false, 0f, 30f, 0f, false, string.Empty);
            SyncStereoField();
            SyncChannelTool();
            if (ChannelMatrixPresetIndex == (int)ChannelMatrixPreset.Custom)
            {
                SyncChannelMatrixDirect(persist: false);
            }
            else
            {
                ApplyChannelMatrixPreset((ChannelMatrixPreset)ChannelMatrixPresetIndex);
            }
            SyncSrcConfig(reopenIfRateChanged: false);
            SyncSdm();

            if (_engine.DspChain != null)
            {
                _engine.DspChain.SafetyLimiterEnabled = _safetyLimiterEnabled;
            }
            _engine.SetSoundEffect(SelectedSoundEffect?.Id ?? "off", _soundEffectIntensity);
            if (includeVst3)
            {
                _engine.SetVst3(Vst3Plugins.Select(v => v.Model).ToList());
            }
        }
        finally
        {
            _isInitializing = prevInit;
        }
    }

    #region EQ & Calibration Actions

    private void OnEqBandChanged(int index, double gainDb)
    {
        if (index >= 0 && index < 10)
        {
            _eqGainsSnapshot[index] = gainDb;
            OnPropertyChanged(nameof(EqBandGainsSnapshot));
        }

        var eq = _engine.DspChain?.Eq;
        if (eq != null)
        {
            eq.SetBandGain(index, gainDb);
        }

        SaveSetting(s =>
        {
            s.EqGains ??= new double[10];
            if (index >= 0 && index < s.EqGains.Length)
            {
                s.EqGains[index] = gainDb;
            }
        });
    }

    public void SetBandGainFromCurve(int index, double gainDb)
    {
        if (index >= 0 && index < EqBands.Count)
        {
            EqBands[index].GainDb = gainDb;
        }
    }

    private void InitializeParametricEqBands()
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
                GainDb = i < _eqGainsSnapshot.Length ? _eqGainsSnapshot[i] : 0.0,
                Q = 1.414,
                Enabled = true
            };
            band.UpdateCoefficients(48000.0);
            _parametricEqBands.Add(band);
        }
    }

    public void ApplyParametricEq(IReadOnlyList<FurinaPlayerBiquadFilter> bands, double preampDb, bool enabled)
    {
        _parametricEqBands.Clear();
        for (int i = 0; i < bands.Count; i++)
        {
            FurinaPlayerBiquadFilter src = bands[i];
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
                double g = clone.Enabled ? Math.Clamp(Math.Round(clone.GainDb, 1), -12.0, 12.0) : 0.0;
                _eqGainsSnapshot[i] = g;
                EqBands[i].SetQuiet(g);
            }
        }

        _eqPreampDb = Math.Clamp(Math.Round(preampDb, 1), -18.0, 18.0);
        _eqEnabled = enabled;
        OnPropertyChanged(nameof(EqEnabled));
        OnPropertyChanged(nameof(EqPreampDb));
        OnPropertyChanged(nameof(EqPreampLabel));
        OnPropertyChanged(nameof(EqBandGainsSnapshot));

        var eq = _engine.DspChain?.Eq;
        if (eq != null)
        {
            eq.SetBands(_parametricEqBands);
            eq.PreampDb = _eqPreampDb;
            eq.Enabled = _eqEnabled;
        }

        SaveSetting(s =>
        {
            s.EqGains = (double[])_eqGainsSnapshot.Clone();
        });
    }

    public void SetEqAbBypass(bool bypassOriginal)
    {
        var eq = _engine.DspChain?.Eq;
        if (eq != null)
        {
            eq.Enabled = !bypassOriginal && _eqEnabled;
        }
    }

    public bool ImportAutoEqToParametricBands(string content)
    {
        if (string.IsNullOrWhiteSpace(content)) return false;
        AutoEqPreset parsed = AutoEqParser.Parse(content, "Imported AutoEQ");
        if (parsed.Bands.Count == 0) return false;

        ApplyParametricEq(parsed.Bands, parsed.PreampDb, true);
        ParametricEqStateSynced?.Invoke();
        return true;
    }

    public (OpraHeadphonePreset? Preset, bool Enabled, double PreampDb, double PeakBoostDb) GetCalibrationContext()
    {
        double peakBoost = 0.0;
        if (_selectedHeadphone?.Filters != null)
        {
            foreach (var f in _selectedHeadphone.Filters)
            {
                if (f.GainDb > peakBoost) peakBoost = f.GainDb;
            }
        }
        return (_selectedHeadphone, _calibrationEnabled, _calibrationPreampDb, peakBoost);
    }

    public MixAssistantProfile AnalyzeMixAssistantLiveAudio()
    {
        if (_engine.CurrentTrack == null || _engine.State != PlaybackState.Playing)
        {
            return new MixAssistantProfile(
                Bins32Db: new double[MixAssistantEngine.AnalysisBinCount],
                Bands10Db: new double[MixAssistantEngine.GraphicBandCount],
                MidbandRefDb: -24.0,
                CrestFactorDb: 12.0,
                SpectralTiltDbPerOct: 0.0,
                AnalyzedFrames: 0,
                Confidence01: 0.0);
        }

        const int frames = 8192;
        var bufL = new float[frames];
        var bufR = new float[frames];
        LockFreeAudioVisualBuffer.Instance.ReadWaveform(bufL, bufR, frames);

        var interleaved = new float[frames * 2];
        float peak = 0f;
        for (int i = 0; i < frames; i++)
        {
            float l = bufL[i];
            float r = bufR[i];
            interleaved[i * 2] = l;
            interleaved[i * 2 + 1] = r;
            float a = Math.Max(Math.Abs(l), Math.Abs(r));
            if (a > peak) peak = a;
        }

        if (peak < 1e-5f)
        {
            return new MixAssistantProfile(
                Bins32Db: new double[MixAssistantEngine.AnalysisBinCount],
                Bands10Db: new double[MixAssistantEngine.GraphicBandCount],
                MidbandRefDb: -24.0,
                CrestFactorDb: 12.0,
                SpectralTiltDbPerOct: 0.0,
                AnalyzedFrames: 0,
                Confidence01: 0.0);
        }

        int sr = _engine.CurrentSampleRate > 0 ? _engine.CurrentSampleRate : 48000;
        return new MixAssistantEngine().AnalyzeSamples(interleaved, 2, sr);
    }

    public bool TryGetCurrentSpectrum64(float[] spectrumOut64)
    {
        if (spectrumOut64 == null || spectrumOut64.Length == 0) return false;
        if (_engine.CurrentTrack == null || _engine.State != PlaybackState.Playing)
        {
            Array.Clear(spectrumOut64, 0, spectrumOut64.Length);
            return false;
        }

        InsightProSnapshot snap = InsightProAnalyzer.Shared.GetSnapshot();
        float[] src = snap.SpectrumDb;
        if (src.Length > 0)
        {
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
            if (hasSignal) return true;
        }

        var fftBins = new float[512];
        LockFreeAudioVisualBuffer.Instance.ComputeSpectrum(fftBins);
        double logMin = Math.Log10(20.0);
        double logMax = Math.Log10(20000.0);
        double sr = _engine.CurrentSampleRate > 0 ? _engine.CurrentSampleRate : 48000.0;
        for (int i = 0; i < spectrumOut64.Length; i++)
        {
            double freq = Math.Pow(10.0, logMin + (double)i / Math.Max(1, spectrumOut64.Length - 1) * (logMax - logMin));
            int bin = Math.Clamp((int)Math.Round(freq / (sr * 0.5) * fftBins.Length), 0, fftBins.Length - 1);
            spectrumOut64[i] = fftBins[bin];
        }
        return true;
    }

    private void SyncEqToChain()
    {
        var eq = _engine.DspChain?.Eq;
        if (eq == null) return;
        eq.Enabled = _eqEnabled;
        eq.PreampDb = _eqPreampDb;
        if (_parametricEqBands.Count > 0)
        {
            eq.SetBands(_parametricEqBands);
        }
        else
        {
            eq.SetAllBandGains(_eqGainsSnapshot);
        }
    }

    private void SyncCalibrationToChain()
    {
        var eq = _engine.DspChain?.Eq;
        if (eq == null) return;
        if (_selectedHeadphone != null)
        {
            ApplyCalibrationFiltersToProcessor(eq, _selectedHeadphone, _calibrationPreampDb, _calibrationListeningMode);
        }
        else if (_pendingAutoEqPreset != null)
        {
            AutoEqParser.ApplyTo(_pendingAutoEqPreset, eq);
            eq.CalibrationPreampDb = _calibrationPreampDb;
        }
        eq.CalibrationEnabled = _calibrationEnabled;
    }

    private static void ApplyCalibrationFiltersToProcessor(
        FurinaPlayerEqProcessor eq,
        OpraHeadphonePreset preset,
        double preampDb,
        bool listeningMode)
    {
        var bands = new List<FurinaPlayerBiquadFilter>(preset.Filters.Count);
        foreach (var f in preset.Filters)
        {
            double gain = f.GainDb;
            if (listeningMode && gain < -2.0 && f.FrequencyHz >= 500.0 && f.FrequencyHz <= 4000.0)
            {
                gain *= 0.65;
            }
            bands.Add(new FurinaPlayerBiquadFilter
            {
                FilterType = f.Type,
                FrequencyHz = f.FrequencyHz,
                GainDb = gain,
                Q = f.Q,
                Enabled = true
            });
        }
        eq.SetCalibrationBands(bands, preampDb);
    }

    public void ResetEq()
    {
        foreach (var band in EqBands)
        {
            band.Reset();
        }
        foreach (var band in _parametricEqBands)
        {
            band.GainDb = 0.0;
        }
        EqPreampDb = 0.0;
        ParametricEqStateSynced?.Invoke();
    }

    public void ApplyBassBoost()
    {
        ApplyEqPreset(new[] { 5.5, 4.0, 2.0, 0.5, 0.0, 0.0, 0.0, 0.0, 0.5, 0.5 });
    }

    public void ApplyVocalBoost()
    {
        ApplyEqPreset(new[] { -1.5, -1.0, 0.0, 0.5, 2.5, 4.0, 3.0, 1.5, 0.5, 0.0 });
    }

    public void ApplyPopEqPreset()
    {
        ApplyEqPreset(new[] { 2.0, 3.0, 1.5, 0.0, -1.0, 0.5, 2.0, 3.0, 2.5, 1.5 });
    }

    public void ApplyRockEqPreset()
    {
        ApplyEqPreset(new[] { 4.0, 3.0, 1.5, -0.5, -1.5, 0.5, 2.0, 3.5, 4.0, 3.0 });
    }

    private void ApplyEqPreset(double[] gains)
    {
        for (int i = 0; i < EqBands.Count && i < gains.Length; i++)
        {
            EqBands[i].GainDb = gains[i];
        }
        EqPreampDb = 0.0;
    }

    public void RefreshHeadphonePresets()
    {
        FilteredHeadphonePresets.Clear();
        var builtinMatches = OpraDatabaseService.Search(_headphoneSearchQuery).ToList();
        foreach (var p in builtinMatches)
        {
            FilteredHeadphonePresets.Add(p);
        }

        if (!string.IsNullOrWhiteSpace(_headphoneSearchQuery))
        {
            var prods = OpraDatabaseService.SearchProducts(_headphoneSearchQuery, limit: 30);
            var seenIds = new HashSet<string>(FilteredHeadphonePresets.Select(x => x.Id), StringComparer.OrdinalIgnoreCase);
            foreach (var prod in prods)
            {
                foreach (var eq in prod.Eqs)
                {
                    if (seenIds.Add(eq.Id))
                    {
                        FilteredHeadphonePresets.Add(eq);
                    }
                }
            }
        }
    }

    public void ApplyHeadphoneCalibration(OpraHeadphonePreset preset)
        => ApplyHeadphoneCalibration(preset, preampOverrideDb: null, enabled: true, listeningMode: _calibrationListeningMode);

    public void ApplyHeadphoneCalibration(OpraHeadphonePreset preset, double? preampOverrideDb, bool enabled, bool listeningMode)
    {
        if (preset == null) return;
        _pendingAutoEqPreset = null;
        _calibrationListeningMode = listeningMode;
        double effPreamp = Math.Clamp(Math.Round(preampOverrideDb ?? preset.PreampDb, 1), -15.0, 6.0);

        var eq = _engine.DspChain?.Eq;
        if (eq != null)
        {
            ApplyCalibrationFiltersToProcessor(eq, preset, effPreamp, listeningMode);
            eq.CalibrationEnabled = enabled;
        }

        _selectedHeadphone = preset;
        _calibrationEnabled = enabled;
        _calibrationPreampDb = effPreamp;
        OnPropertyChanged(nameof(SelectedHeadphone));
        OnPropertyChanged(nameof(CalibrationEnabled));
        OnPropertyChanged(nameof(CalibrationPreampDb));
        OnPropertyChanged(nameof(CalibrationPreampLabel));
        CalibrationStatus = enabled
            ? $"已加载 {preset.Brand} {preset.Model} ({preset.TargetCurve}, {preset.Filters.Count} 段)"
            : $"校正已就绪 (已旁路): {preset.Brand} {preset.Model}";
    }

    public bool ImportAutoEqFile(string filePath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                CalibrationStatus = "AutoEq 文件不存在";
                return false;
            }
            string content = File.ReadAllText(filePath);
            string name = Path.GetFileNameWithoutExtension(filePath);
            var preset = AutoEqParser.Parse(content, name);
            if (preset.Bands.Count == 0)
            {
                CalibrationStatus = "未识别到有效的 AutoEq Filter 行";
                return false;
            }

            _pendingAutoEqPreset = preset;
            _selectedHeadphone = null;
            OnPropertyChanged(nameof(SelectedHeadphone));

            var eq = _engine.DspChain?.Eq;
            if (eq != null)
            {
                AutoEqParser.ApplyTo(preset, eq);
                eq.CalibrationEnabled = true;
            }

            _calibrationEnabled = true;
            _calibrationPreampDb = preset.PreampDb;
            OnPropertyChanged(nameof(CalibrationEnabled));
            OnPropertyChanged(nameof(CalibrationPreampDb));
            OnPropertyChanged(nameof(CalibrationPreampLabel));
            CalibrationStatus = $"已导入 AutoEq: {name} ({preset.Bands.Count} 段, {preset.PreampDb:+0.0;-0.0;0.0} dB)";
            HeadphoneStateSynced?.Invoke();
            return true;
        }
        catch (Exception ex)
        {
            CalibrationStatus = $"导入 AutoEq 失败: {ex.Message}";
            return false;
        }
    }

    #endregion

    #region Headroom & Hold-to-Listen Bypass

    public void SetHeadroomPreset(double db)
    {
        HeadroomEnabled = true;
        HeadroomDb = db;
    }

    public void BeginHoldBypass()
    {
        if (IsHoldingHeadroomBypass) return;
        IsHoldingHeadroomBypass = true;
        _engine.SetFurinaPlayerHeadroom(false, 0.0);
    }

    public void EndHoldBypass()
    {
        if (!IsHoldingHeadroomBypass) return;
        IsHoldingHeadroomBypass = false;
        _engine.SetFurinaPlayerHeadroom(_headroomEnabled, _headroomDb);
    }

    private void SyncHeadroom()
    {
        if (!IsHoldingHeadroomBypass)
        {
            _engine.SetFurinaPlayerHeadroom(_headroomEnabled, _headroomDb);
        }
        SaveSetting(s =>
        {
            s.FurinaPlayerHeadroomEnabled = _headroomEnabled;
            s.FurinaPlayerHeadroomDb = _headroomDb;
        });
    }

    #endregion

    #region ReplayGain, Compressor, Multiband, De-Esser, Limiter

    public void SetReplayGainTargetPreset(double lufs)
    {
        ReplayGainEnabled = true;
        ReplayGainTargetLufs = lufs;
    }

    public void ScanCurrentBufferLoudness()
    {
        try
        {
            var bufL = new float[4096];
            var bufR = new float[4096];
            LockFreeAudioVisualBuffer.Instance.ReadWaveform(bufL, bufR, 4096);
            float[] interleaved = new float[4096 * 2];
            for (int i = 0; i < 4096; i++)
            {
                interleaved[i * 2] = bufL[i];
                interleaved[i * 2 + 1] = bufR[i];
            }
            int sr = _engine.CurrentSampleRate > 0 ? _engine.CurrentSampleRate : 48000;
            var result = ReplayGainScannerService.AnalyzePcmBuffer(interleaved, interleaved.Length, 2, sr);
            if (result.IntegratedLufs <= -65.0f)
            {
                ReplayGainScanStatus = "当前音频缓冲无有效信号，请正在播放时再测";
            }
            else
            {
                _replayGainIntegratedLufs = result.IntegratedLufs;
                _replayGainPeakDb = result.TruePeakDb;
                _replayGainTrackGainDb = result.SuggestedGainDb;
                _replayGainCurrentAppliedDb = result.SuggestedGainDb;
                ReplayGainScanStatus = $"实时测算: {result.IntegratedLufs:0.0} LUFS · 真峰值 {result.TruePeakDb:0.0} dBTP · 建议 {result.SuggestedGainDb:+0.0;-0.0;0.0} dB";
            }
        }
        catch (Exception ex)
        {
            ReplayGainScanStatus = $"扫描失败: {ex.Message}";
        }
    }

    public void ApplyLibraryLoudnessScanResult(
        double integratedLufs,
        double trackGainDb,
        double albumGainDb,
        double appliedDb,
        double peakDb,
        string source)
    {
        _replayGainIntegratedLufs = integratedLufs;
        _replayGainTrackGainDb = trackGainDb;
        _replayGainAlbumGainDb = albumGainDb;
        _replayGainCurrentAppliedDb = appliedDb;
        _replayGainPeakDb = peakDb;
        ReplayGainDataSourceLabel = source;
        ReplayGainScanStatus = $"曲库扫描完成 · {integratedLufs:0.0} LUFS · 峰值 {peakDb:0.0} dBFS";
        ReplayGainStateSynced?.Invoke();
    }

    public void RestoreReplayGainRecommendedSettings()
    {
        _isInitializing = true;
        try
        {
            _replayGainTargetLufs = -14.0;
            _replayGainModeIndex = 1;
            _replayGainPreampDb = 0.0;
            _replayGainUnknownDb = -5.0;
            _replayGainPreventClipping = true;
            _replayGainAnalyzeOnScan = false;
            _replayGainTruePeak = true;
            OnPropertyChanged(nameof(ReplayGainTargetLufs));
            OnPropertyChanged(nameof(ReplayGainTargetLufsLabel));
            OnPropertyChanged(nameof(ReplayGainModeIndex));
            OnPropertyChanged(nameof(ReplayGainPreampDb));
            OnPropertyChanged(nameof(ReplayGainPreampLabel));
            OnPropertyChanged(nameof(ReplayGainUnknownDb));
            OnPropertyChanged(nameof(ReplayGainUnknownLabel));
            OnPropertyChanged(nameof(ReplayGainPreventClipping));
            OnPropertyChanged(nameof(ReplayGainAnalyzeOnScan));
            OnPropertyChanged(nameof(ReplayGainTruePeak));
        }
        finally
        {
            _isInitializing = false;
        }
        SyncReplayGain();
    }

    public void RefreshReplayGainStatus()
    {
        var rg = _engine.DspChain?.ReplayGain;
        if (rg == null)
        {
            ReplayGainAppliedGainLabel = ReplayGainEnabled ? "待播放生效" : "0.0 dB";
            ReplayGainDataSourceLabel = ReplayGainEnabled ? "待机" : "未开启";
            ReplayGainClippingStatusLabel = "未限幅";
            _replayGainPreventedClipping = false;
            ReplayGainStateSynced?.Invoke();
            return;
        }
        _replayGainCurrentAppliedDb = rg.CurrentAppliedGainDb;
        _replayGainPreventedClipping = rg.PreventedClippingActive;
        ReplayGainAppliedGainLabel = $"{rg.CurrentAppliedGainDb:+0.0;-0.0;0.0} dB";
        ReplayGainDataSourceLabel = rg.DataSource;
        ReplayGainClippingStatusLabel = rg.PreventedClippingActive ? "已限幅保护" : "未限幅";
        ReplayGainStateSynced?.Invoke();
    }

    private void SyncReplayGain()
    {
        ReplayGainMode mode = !ReplayGainEnabled
            ? ReplayGainMode.Off
            : _replayGainModeIndex switch
            {
                0 => ReplayGainMode.Auto,
                2 => ReplayGainMode.Album,
                _ => ReplayGainMode.Track
            };

        _engine.SetFurinaReplayGain(
            mode,
            (float)_replayGainTargetLufs,
            (float)_replayGainPreampDb,
            (float)_replayGainUnknownDb,
            _replayGainPreventClipping);

        SaveSetting(s =>
        {
            s.FurinaReplayGainEnabled = _replayGainEnabled;
            s.FurinaReplayGainMode = mode == ReplayGainMode.Off
                ? (_replayGainModeIndex == 0 ? 3 : (_replayGainModeIndex == 2 ? 2 : 1))
                : (int)mode;
            s.FurinaReplayGainTargetLufs = _replayGainTargetLufs;
            s.FurinaReplayGainPreampDb = _replayGainPreampDb;
            s.FurinaReplayGainUnknownDb = _replayGainUnknownDb;
            s.FurinaReplayGainPreventClipping = _replayGainPreventClipping;
        });

        RefreshReplayGainStatus();
    }

    public void ResetCompressor()
    {
        _isInitializing = true;
        try
        {
            CompressorEnabled = false;
            CompressorThresholdDb = -18.0;
            CompressorRatio = 4.0;
            CompressorAttackMs = 10.0;
            CompressorReleaseMs = 120.0;
            CompressorKneeDb = 6.0;
            CompressorMakeupDb = 0.0;
            CompressorMix = 1.0;
            CompressorDetectorModeIndex = 0;
            CompressorSidechainHpEnabled = false;
            CompressorSidechainHpHz = 80.0;
            CompressorAutoRelease = false;
            CompressorRangeDb = 60.0;
            CompressorStereoLink = 1.0;
        }
        finally
        {
            _isInitializing = false;
        }
        SyncCompressor();
        CompressorStateSynced?.Invoke();
    }

    public void ApplyCompressorDraft(
        bool enabled,
        double thresholdDb,
        double ratio,
        double attackMs,
        double releaseMs,
        double kneeDb,
        double makeupDb,
        double mix,
        string detectorMode,
        bool sidechainHpEnabled,
        double sidechainHpHz,
        bool autoRelease,
        double rangeDb,
        double stereoLink)
    {
        _isInitializing = true;
        try
        {
            CompressorEnabled = enabled;
            CompressorThresholdDb = thresholdDb;
            CompressorRatio = ratio;
            CompressorAttackMs = attackMs;
            CompressorReleaseMs = releaseMs;
            CompressorKneeDb = kneeDb;
            CompressorMakeupDb = makeupDb;
            CompressorMix = mix;
            CompressorDetectorModeIndex = string.Equals(detectorMode, "Rms", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            CompressorSidechainHpEnabled = sidechainHpEnabled;
            CompressorSidechainHpHz = sidechainHpHz;
            CompressorAutoRelease = autoRelease;
            CompressorRangeDb = rangeDb;
            CompressorStereoLink = stereoLink;
        }
        finally
        {
            _isInitializing = false;
        }
        SyncCompressor();
        CompressorStateSynced?.Invoke();
    }

    private void SyncCompressor()
    {
        var det = _compressorDetectorModeIndex == 1 ? CompressorDetectorMode.Rms : CompressorDetectorMode.Peak;
        _engine.SetCompressor(
            _compressorEnabled,
            (float)_compressorThresholdDb,
            (float)_compressorRatio,
            (float)_compressorAttackMs,
            (float)_compressorReleaseMs,
            (float)_compressorKneeDb,
            (float)_compressorMakeupDb,
            (float)_compressorMix,
            det,
            _compressorSidechainHpEnabled,
            (float)_compressorSidechainHpHz,
            _compressorAutoRelease,
            (float)_compressorRangeDb,
            (float)_compressorStereoLink);

        SaveSetting(s =>
        {
            s.FurinaPlayerCompressorEnabled = _compressorEnabled;
            s.FurinaPlayerCompressorThresholdDb = _compressorThresholdDb;
            s.FurinaPlayerCompressorRatio = _compressorRatio;
            s.FurinaPlayerCompressorAttackMs = _compressorAttackMs;
            s.FurinaPlayerCompressorReleaseMs = _compressorReleaseMs;
            s.FurinaPlayerCompressorKneeDb = _compressorKneeDb;
            s.FurinaPlayerCompressorMakeupDb = _compressorMakeupDb;
            s.FurinaPlayerCompressorMix = _compressorMix;
            s.FurinaPlayerCompressorDetectorMode = det.ToString();
            s.FurinaPlayerCompressorSidechainHighpassEnabled = _compressorSidechainHpEnabled;
            s.FurinaPlayerCompressorSidechainHighpassHz = _compressorSidechainHpHz;
            s.FurinaPlayerCompressorAutoRelease = _compressorAutoRelease;
            s.FurinaPlayerCompressorRangeDb = _compressorRangeDb;
            s.FurinaPlayerCompressorStereoLink = _compressorStereoLink;
        });
    }

    public void ApplyMultibandPreset(string presetId)
    {
        var mb = _engine.DspChain?.Multiband ?? new FurinaPlayerMultibandProcessor();
        mb.ApplyPreset(presetId);

        _isInitializing = true;
        try
        {
            _multibandEnabled = mb.Enabled;
            _multibandLowCrossoverHz = mb.LowCrossoverHz;
            _multibandHighCrossoverHz = mb.HighCrossoverHz;
            _multibandMix = mb.Mix;
            _multibandStereoLink = mb.StereoLink;
            OnPropertyChanged(nameof(MultibandEnabled));
            OnPropertyChanged(nameof(MultibandLowCrossoverHz));
            OnPropertyChanged(nameof(MultibandLowCrossoverLabel));
            OnPropertyChanged(nameof(MultibandHighCrossoverHz));
            OnPropertyChanged(nameof(MultibandHighCrossoverLabel));
            OnPropertyChanged(nameof(MultibandMix));
            OnPropertyChanged(nameof(MultibandMixLabel));
            OnPropertyChanged(nameof(MultibandStereoLink));
            OnPropertyChanged(nameof(MultibandStereoLinkLabel));

            for (int i = 0; i < 3 && i < MultibandBands.Count; i++)
            {
                var b = mb.Bands[i];
                MultibandBands[i].LoadFrom(b.Enabled, b.ThresholdDb, b.Ratio, b.AttackMs, b.ReleaseMs, b.KneeDb, b.MakeupDb);
            }
        }
        finally
        {
            _isInitializing = false;
        }
        SyncMultiband();
        MultibandStateSynced?.Invoke();
    }

    private void SyncMultiband()
    {
        _engine.SetFurinaMultiband(
            _multibandEnabled,
            (float)_multibandLowCrossoverHz,
            (float)_multibandHighCrossoverHz,
            (float)_multibandMix,
            (float)_multibandStereoLink);

        for (int i = 0; i < MultibandBands.Count; i++)
        {
            var b = MultibandBands[i];
            _engine.SetFurinaMultibandBand(i, b.Enabled, (float)b.ThresholdDb, (float)b.Ratio, (float)b.AttackMs, (float)b.ReleaseMs, (float)b.KneeDb, (float)b.MakeupDb);
        }

        SaveSetting(s =>
        {
            s.FurinaMultibandEnabled = _multibandEnabled;
            s.FurinaMultibandLowCrossoverHz = _multibandLowCrossoverHz;
            s.FurinaMultibandHighCrossoverHz = _multibandHighCrossoverHz;
            s.FurinaMultibandMix = _multibandMix;
            s.FurinaMultibandStereoLink = _multibandStereoLink;
            if (MultibandBands.Count >= 3)
            {
                s.FurinaMultibandLowEnabled = MultibandBands[0].Enabled;
                s.FurinaMultibandLowThresholdDb = MultibandBands[0].ThresholdDb;
                s.FurinaMultibandLowRatio = MultibandBands[0].Ratio;
                s.FurinaMultibandLowAttackMs = MultibandBands[0].AttackMs;
                s.FurinaMultibandLowReleaseMs = MultibandBands[0].ReleaseMs;
                s.FurinaMultibandLowKneeDb = MultibandBands[0].KneeDb;
                s.FurinaMultibandLowMakeupDb = MultibandBands[0].MakeupDb;

                s.FurinaMultibandMidEnabled = MultibandBands[1].Enabled;
                s.FurinaMultibandMidThresholdDb = MultibandBands[1].ThresholdDb;
                s.FurinaMultibandMidRatio = MultibandBands[1].Ratio;
                s.FurinaMultibandMidAttackMs = MultibandBands[1].AttackMs;
                s.FurinaMultibandMidReleaseMs = MultibandBands[1].ReleaseMs;
                s.FurinaMultibandMidKneeDb = MultibandBands[1].KneeDb;
                s.FurinaMultibandMidMakeupDb = MultibandBands[1].MakeupDb;

                s.FurinaMultibandHighEnabled = MultibandBands[2].Enabled;
                s.FurinaMultibandHighThresholdDb = MultibandBands[2].ThresholdDb;
                s.FurinaMultibandHighRatio = MultibandBands[2].Ratio;
                s.FurinaMultibandHighAttackMs = MultibandBands[2].AttackMs;
                s.FurinaMultibandHighReleaseMs = MultibandBands[2].ReleaseMs;
                s.FurinaMultibandHighKneeDb = MultibandBands[2].KneeDb;
                s.FurinaMultibandHighMakeupDb = MultibandBands[2].MakeupDb;
            }
        });
    }

    public void BeginDeEsserAudition()
    {
        if (_deEsserAuditionBand) return;
        _deEsserAuditionBand = true;
        OnPropertyChanged(nameof(DeEsserAuditionBand));
        SyncDeEsser();
    }

    public void EndDeEsserAudition()
    {
        if (!_deEsserAuditionBand) return;
        _deEsserAuditionBand = false;
        OnPropertyChanged(nameof(DeEsserAuditionBand));
        SyncDeEsser();
    }

    public void ResetDeEsser()
    {
        _isInitializing = true;
        try
        {
            DeEsserFrequencyHz = 6500.0;
            DeEsserQ = 4.0;
            DeEsserThresholdDb = -20.0;
            DeEsserRatio = 4.0;
            DeEsserKneeDb = 6.0;
            DeEsserMaxReductionDb = 24.0;
            DeEsserMix = 1.0;
            DeEsserAttackMs = 1.0;
            DeEsserReleaseMs = 40.0;
            DeEsserAuditionBand = false;
        }
        finally
        {
            _isInitializing = false;
        }
        SyncDeEsser();
        DeEsserStateSynced?.Invoke();
    }

    private void SyncDeEsser()
    {
        _engine.SetFurinaDeEsser(
            _deEsserEnabled || _deEsserAuditionBand,
            (float)_deEsserFrequencyHz,
            (float)_deEsserQ,
            (float)_deEsserThresholdDb,
            (float)_deEsserRatio,
            (float)_deEsserKneeDb,
            (float)_deEsserMaxReductionDb,
            (float)_deEsserAttackMs,
            (float)_deEsserReleaseMs,
            (float)_deEsserMix,
            _deEsserAuditionBand);
    }

    public void ResetLimiterHistory()
    {
        _engine.DspChain?.Limiter.ResetHistory();
        LimiterHistoryOvers = 0;
    }

    private void SyncLimiter()
    {
        _engine.SetFurinaLimiter(
            _truePeakLimiterEnabled,
            _limiterAutoCeiling,
            (float)_limiterManualCeilingDb,
            (float)_limiterReleaseMs);
        OutputSafetyStateSynced?.Invoke();
    }

    public async Task SoftResetEngineAsync()
    {
        await _engine.SoftResetAudioEngineAsync(preserveCurrentTrackAndSeek: true);
        SyncAllToEngine();
        RefreshFastRuntimeDiagnosticsSnapshot();
        _ = RefreshDevicesAndDiagnosticsAsync(forceDeviceEnum: true);
    }

    #endregion

    #region Convolution, Sound Effects, Timbre & Neoverb

    public bool LoadConvolutionFile(string filePath, bool autoEnable = false)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            ConvolutionInfoText = "脉冲响应文件不存在";
            return false;
        }

        ConvolutionFilePath = filePath;
        bool ok = _engine.LoadFurinaPlayerConvolution(filePath, (float)_convolutionTrimDb);
        if (ok)
        {
            _convolutionEnabled = autoEnable;
            var conv = _engine.DspChain?.Convolution;
            if (conv != null) conv.Enabled = autoEnable;
            OnPropertyChanged(nameof(ConvolutionEnabled));
            OnPropertyChanged(nameof(HasLoadedConvolutionIr));
            ConvolutionInfoText = conv != null
                ? $"{conv.IrName} · {conv.FilterSampleRate} Hz · {conv.TapCount:N0} Taps ({conv.ChannelMode})"
                : Path.GetFileName(filePath);
        }
        else if (_engine.DspChain == null)
        {
            // Engine not opened yet; remember path and apply when track starts
            _convolutionEnabled = autoEnable;
            OnPropertyChanged(nameof(ConvolutionEnabled));
            OnPropertyChanged(nameof(HasLoadedConvolutionIr));
            ConvolutionInfoText = $"已预设 IR: {Path.GetFileName(filePath)} (播放时自动载入)";
            ok = true;
        }
        else
        {
            ConvolutionInfoText = $"加载脉冲响应失败: {_engine.DspChain?.Convolution.LastError}";
        }

        SaveSetting(s =>
        {
            s.FurinaPlayerConvolutionFilePath = filePath;
            s.FurinaPlayerConvolutionEnabled = _convolutionEnabled;
        });

        ConvolutionStateSynced?.Invoke();
        return ok;
    }

    public void SafeEnableConvolution()
    {
        ConvolutionTrimDb = Math.Min(ConvolutionTrimDb, -6.0);
        ConvolutionEnabled = true;
        ConvolutionStateSynced?.Invoke();
    }

    public void ClearConvolution()
    {
        _engine.ClearFurinaPlayerConvolution();
        _convolutionEnabled = false;
        ConvolutionFilePath = string.Empty;
        ConvolutionInfoText = "未载入脉冲响应文件 (支持 WAV / FLAC / AIFF / ZIP)";
        ConvolutionClippingRisk = false;
        OnPropertyChanged(nameof(ConvolutionEnabled));
        OnPropertyChanged(nameof(HasLoadedConvolutionIr));
        SaveSetting(s =>
        {
            s.FurinaPlayerConvolutionFilePath = null;
            s.FurinaPlayerConvolutionEnabled = false;
        });
        ConvolutionStateSynced?.Invoke();
    }

    private void SyncConvolutionToChain()
    {
        if (!string.IsNullOrWhiteSpace(_convolutionFilePath) && File.Exists(_convolutionFilePath))
        {
            var conv = _engine.DspChain?.Convolution;
            if (conv != null)
            {
                if (!string.Equals(conv.IrPath, _convolutionFilePath, StringComparison.OrdinalIgnoreCase))
                {
                    _engine.LoadFurinaPlayerConvolution(_convolutionFilePath, (float)_convolutionTrimDb);
                }
                conv.TrimDb = (float)_convolutionTrimDb;
                conv.Enabled = _convolutionEnabled;
                if (conv.TapCount > 0)
                {
                    ConvolutionInfoText = $"{conv.IrName} · {conv.FilterSampleRate} Hz · {conv.TapCount:N0} Taps ({conv.ChannelMode})";
                }
            }
        }
        OnPropertyChanged(nameof(HasLoadedConvolutionIr));
        ConvolutionStateSynced?.Invoke();
    }

    public void ApplyQuickTimbrePreset(string preset)
    {
        switch (preset)
        {
            case "bass":
                TimbreBass = 4.5; TimbreMidrange = 0.0; TimbreTreble = 0.5;
                TimbreThickness = 2.5; TimbreClarity = 0.0; TimbreSoundstage = 0.0;
                SelectedSoundEffect = SoundEffectCatalog.FirstOrDefault(x => x.Id == "bass") ?? SelectedSoundEffect;
                break;
            case "clarity":
                TimbreBass = -0.5; TimbreMidrange = 1.5; TimbreTreble = 3.0;
                TimbreThickness = -1.0; TimbreClarity = 4.5; TimbreSoundstage = 1.5;
                SelectedSoundEffect = SoundEffectCatalog.FirstOrDefault(x => x.Id == "vocal") ?? SelectedSoundEffect;
                break;
            case "exciter":
                TimbreBass = 1.0; TimbreMidrange = 0.5; TimbreTreble = 3.5;
                TimbreThickness = 0.0; TimbreClarity = 4.0; TimbreSoundstage = 2.0;
                SelectedSoundEffect = SoundEffectCatalog.FirstOrDefault(x => x.Id == "exciter_air") ?? SelectedSoundEffect;
                break;
            case "tube":
                TimbreBass = 2.0; TimbreMidrange = 1.5; TimbreTreble = -1.5;
                TimbreThickness = 3.5; TimbreClarity = 0.5; TimbreSoundstage = 1.0;
                SelectedSoundEffect = SoundEffectCatalog.FirstOrDefault(x => x.Id == "tube") ?? SelectedSoundEffect;
                break;
            default:
                TimbreBass = 0; TimbreMidrange = 0; TimbreTreble = 0;
                TimbreThickness = 0; TimbreClarity = 0; TimbreSoundstage = 0;
                SelectedSoundEffect = SoundEffectCatalog.FirstOrDefault(x => x.Id == "off") ?? SelectedSoundEffect;
                break;
        }
        SoundEffectStateSynced?.Invoke();
    }

    private void SyncTimbre()
    {
        var timbre = new TimbreSettings
        {
            Bass = _timbreBass,
            Midrange = _timbreMidrange,
            Treble = _timbreTreble,
            Thickness = _timbreThickness,
            Clarity = _timbreClarity,
            Soundstage = _timbreSoundstage
        };
        _engine.SetTimbre(timbre);

        SaveSetting(s =>
        {
            s.TimbreBass = _timbreBass;
            s.TimbreMidrange = _timbreMidrange;
            s.TimbreTreble = _timbreTreble;
            s.TimbreThickness = _timbreThickness;
            s.TimbreClarity = _timbreClarity;
            s.TimbreSoundstage = _timbreSoundstage;
        });
    }

    public void ApplyNeoverbPreset(NeoverbPreset preset)
    {
        _isInitializing = true;
        try
        {
            NeoverbEnabled = true;
            NeoverbBlendX = preset.BlendX;
            NeoverbBlendY = preset.BlendY;
            NeoverbReflectionsSpace = preset.ReflectionsSpace;
            NeoverbPlateSpace = preset.PlateSpace;
            NeoverbHallSpace = preset.HallSpace;
            NeoverbHallFlavorIndex = (int)preset.HallFlavor;
            NeoverbModRateHz = preset.ModRateHz;
            NeoverbModDepthPct = preset.ModDepthPct;
            NeoverbPreDelayMs = preset.PreDelayMs;
            NeoverbSmoothPct = preset.SmoothPct;
            NeoverbDryWetPct = preset.DryWetPct;
            NeoverbLevelDb = preset.LevelDb;
            NeoverbAutoCutEnabled = preset.AutoCutEnabled;
        }
        finally
        {
            _isInitializing = false;
        }
        SyncNeoverb();
        NeoverbStateSynced?.Invoke();
    }

    public void ApplyNeoverbAssistant(string style)
    {
        var nv = ActiveNeoverbProcessor;
        nv.ApplyReverbAssistant(style);
        SyncFromNeoverbProcessor(nv);
        NeoverbStateSynced?.Invoke();
    }

    public void SyncFromNeoverbProcessor(FurinaNeoverbProcessor proc)
    {
        if (proc == null) return;
        _isInitializing = true;
        try
        {
            _neoverbEnabled = proc.Enabled;
            _neoverbBlendX = proc.BlendX;
            _neoverbBlendY = proc.BlendY;
            _neoverbReflectionsSpace = proc.ReflectionsSpace;
            _neoverbPlateSpace = proc.PlateSpace;
            _neoverbHallSpace = proc.HallSpace;
            _neoverbHallFlavorIndex = Math.Clamp((int)proc.HallFlavor, 0, 2);
            _neoverbPreDelayMs = proc.PreDelayMs;
            _neoverbSmoothPct = proc.SmoothPct;
            _neoverbDryWetPct = proc.DryWetPct;
            _neoverbLevelDb = proc.LevelDb;
            _neoverbModRateHz = proc.ModRateHz;
            _neoverbModDepthPct = proc.ModDepthPct;
            _neoverbAutoCutEnabled = proc.AutoCutEnabled;

            if (!ReferenceEquals(proc, _neoverbMirror))
            {
                CopyNeoverbState(proc, _neoverbMirror);
            }
            var live = _engine.DspChain?.Neoverb;
            if (live != null && !ReferenceEquals(proc, live))
            {
                CopyNeoverbState(proc, live);
            }

            OnPropertyChanged(nameof(NeoverbEnabled));
            OnPropertyChanged(nameof(NeoverbBlendX));
            OnPropertyChanged(nameof(NeoverbBlendY));
            OnPropertyChanged(nameof(NeoverbBlendWeightsLabel));
            OnPropertyChanged(nameof(NeoverbReflectionsSpace));
            OnPropertyChanged(nameof(NeoverbReflectionsLabel));
            OnPropertyChanged(nameof(NeoverbPlateSpace));
            OnPropertyChanged(nameof(NeoverbPlateLabel));
            OnPropertyChanged(nameof(NeoverbHallSpace));
            OnPropertyChanged(nameof(NeoverbHallLabel));
            OnPropertyChanged(nameof(NeoverbHallFlavorIndex));
            OnPropertyChanged(nameof(NeoverbPreDelayMs));
            OnPropertyChanged(nameof(NeoverbPreDelayLabel));
            OnPropertyChanged(nameof(NeoverbSmoothPct));
            OnPropertyChanged(nameof(NeoverbSmoothLabel));
            OnPropertyChanged(nameof(NeoverbDryWetPct));
            OnPropertyChanged(nameof(NeoverbDryWetLabel));
            OnPropertyChanged(nameof(NeoverbLevelDb));
            OnPropertyChanged(nameof(NeoverbLevelLabel));
            OnPropertyChanged(nameof(NeoverbModRateHz));
            OnPropertyChanged(nameof(NeoverbModRateLabel));
            OnPropertyChanged(nameof(NeoverbModDepthPct));
            OnPropertyChanged(nameof(NeoverbModDepthLabel));
            OnPropertyChanged(nameof(NeoverbAutoCutEnabled));
        }
        finally
        {
            _isInitializing = false;
        }
    }

    private void SyncNeoverb()
    {
        ApplyBackingFieldsToProcessor(_neoverbMirror);
        var nv = _engine.DspChain?.Neoverb;
        if (nv != null)
        {
            CopyNeoverbState(_neoverbMirror, nv);
        }
    }

    private void ApplyBackingFieldsToProcessor(FurinaNeoverbProcessor target)
    {
        target.Enabled = _neoverbEnabled;
        target.BlendX = _neoverbBlendX;
        target.BlendY = _neoverbBlendY;
        target.ReflectionsSpace = _neoverbReflectionsSpace;
        target.PlateSpace = _neoverbPlateSpace;
        target.HallSpace = _neoverbHallSpace;
        target.HallFlavor = (NeoverbHallFlavor)_neoverbHallFlavorIndex;
        target.PreDelayMs = _neoverbPreDelayMs;
        target.SmoothPct = _neoverbSmoothPct;
        target.DryWetPct = _neoverbDryWetPct;
        target.LevelDb = _neoverbLevelDb;
        target.ModRateHz = _neoverbModRateHz;
        target.ModDepthPct = _neoverbModDepthPct;
        target.AutoCutEnabled = _neoverbAutoCutEnabled;
        target.MarkEqDirty();
    }

    private static void CopyNeoverbState(FurinaNeoverbProcessor src, FurinaNeoverbProcessor dst)
    {
        dst.Enabled = src.Enabled;
        dst.BlendX = src.BlendX;
        dst.BlendY = src.BlendY;
        dst.ReflectionsEnabled = src.ReflectionsEnabled;
        dst.PlateEnabled = src.PlateEnabled;
        dst.HallEnabled = src.HallEnabled;

        dst.ReflectionsSpace = src.ReflectionsSpace;
        dst.ReflectionsTimeMs = src.ReflectionsTimeMs;
        dst.ReflectionsSize = src.ReflectionsSize;
        dst.ReflectionsDiffusionPct = src.ReflectionsDiffusionPct;
        dst.ReflectionsAnglePct = src.ReflectionsAnglePct;
        dst.ReflectionsLowpassHz = src.ReflectionsLowpassHz;

        dst.Tail1Flavor = src.Tail1Flavor;
        dst.PlateSpace = src.PlateSpace;
        dst.Tail1TimeSec = src.Tail1TimeSec;
        dst.Tail1Size = src.Tail1Size;
        dst.Tail1DiffusionPct = src.Tail1DiffusionPct;
        dst.Tail1AttackMs = src.Tail1AttackMs;
        dst.Tail1CrossoverHz = src.Tail1CrossoverHz;
        dst.Tail1HiLoBalance = src.Tail1HiLoBalance;
        dst.Tail1DampingFreqHz = src.Tail1DampingFreqHz;
        dst.Tail1DampingFactor = src.Tail1DampingFactor;
        dst.Tail1HostSync = src.Tail1HostSync;

        dst.HallFlavor = src.HallFlavor;
        dst.HallSpace = src.HallSpace;
        dst.Tail2TimeSec = src.Tail2TimeSec;
        dst.Tail2Size = src.Tail2Size;
        dst.Tail2DiffusionPct = src.Tail2DiffusionPct;
        dst.Tail2AttackMs = src.Tail2AttackMs;
        dst.Tail2CrossoverHz = src.Tail2CrossoverHz;
        dst.Tail2HiLoBalance = src.Tail2HiLoBalance;
        dst.Tail2DampingFreqHz = src.Tail2DampingFreqHz;
        dst.Tail2DampingFactor = src.Tail2DampingFactor;
        dst.Tail2HostSync = src.Tail2HostSync;

        dst.ModMode = src.ModMode;
        dst.ModRateHz = src.ModRateHz;
        dst.ModDepthPct = src.ModDepthPct;
        dst.PreDelayMs = src.PreDelayMs;
        dst.PreDelayHostSync = src.PreDelayHostSync;
        dst.SmoothEnabled = src.SmoothEnabled;
        dst.SmoothPct = src.SmoothPct;
        dst.DryWetPct = src.DryWetPct;
        dst.LevelDb = src.LevelDb;

        dst.PreEqEnabled = src.PreEqEnabled;
        dst.ReverbEqEnabled = src.ReverbEqEnabled;
        dst.AutoCutEnabled = src.AutoCutEnabled;
        dst.UnmaskEnabled = src.UnmaskEnabled;
        dst.AutoCutAmountPct = src.AutoCutAmountPct;
        dst.PreEqLowCutShape = src.PreEqLowCutShape;
        dst.PreEqHighCutShape = src.PreEqHighCutShape;
        dst.ReverbEqLowCutShape = src.ReverbEqLowCutShape;
        dst.ReverbEqHighCutShape = src.ReverbEqHighCutShape;

        for (int i = 0; i < 3; i++)
        {
            dst.PreEqFreqs[i] = src.PreEqFreqs[i];
            dst.PreEqGainsDb[i] = src.PreEqGainsDb[i];
            dst.PreEqQs[i] = src.PreEqQs[i];
            dst.ReverbEqFreqs[i] = src.ReverbEqFreqs[i];
            dst.ReverbEqGainsDb[i] = src.ReverbEqGainsDb[i];
            dst.ReverbEqQs[i] = src.ReverbEqQs[i];
        }
        dst.MarkEqDirty();
    }

    #endregion

    #region Spatial & Routing Sync

    public void ApplyCrossfeedPreset(double amount, double cutoffHz)
    {
        CrossfeedEnabled = true;
        CrossfeedAmount = amount;
        CrossfeedCutoffHz = cutoffHz;
    }

    public bool ApplyCrossfeedConfiguration(bool enabled, double amount, double cutoffHz, string model)
    {
        _isInitializing = true;
        try
        {
            _crossfeedEnabled = enabled;
            _crossfeedAmount = Math.Clamp(amount, 0.0, 1.0);
            _crossfeedCutoffHz = Math.Clamp(Math.Round(cutoffHz, 0), 200.0, 2000.0);
            _crossfeedModel = string.IsNullOrWhiteSpace(model) ? "mid_side" : model;

            OnPropertyChanged(nameof(CrossfeedEnabled));
            OnPropertyChanged(nameof(CrossfeedAmount));
            OnPropertyChanged(nameof(CrossfeedAmountLabel));
            OnPropertyChanged(nameof(CrossfeedCutoffHz));
            OnPropertyChanged(nameof(CrossfeedCutoffLabel));
            OnPropertyChanged(nameof(CrossfeedModel));
        }
        finally
        {
            _isInitializing = false;
        }

        SyncCrossfeed();
        return false;
    }

    private void SyncCrossfeed()
    {
        if (_engine.DspChain?.Spatial != null)
        {
            _engine.DspChain.Spatial.CrossfeedModel = _crossfeedModel;
        }
        _engine.SetFurinaPlayerCrossfeed(_crossfeedEnabled, (float)_crossfeedAmount, (float)_crossfeedCutoffHz);
        SaveSetting(s =>
        {
            s.FurinaPlayerCrossfeedEnabled = _crossfeedEnabled;
            s.FurinaPlayerCrossfeedAmount = _crossfeedAmount;
            s.FurinaPlayerCrossfeedCutoffHz = _crossfeedCutoffHz;
        });
        CrossfeedStateSynced?.Invoke();
    }

    public void ApplyStereoWidthPreset(double width)
    {
        StereoFieldEnabled = true;
        StereoWidth = width;
    }

    public void ApplyStereoFieldConfiguration(
        bool enabled,
        double width,
        double midGainDb,
        double sideGainDb,
        double monoBassHz,
        bool persist)
    {
        _isInitializing = true;
        try
        {
            _stereoFieldEnabled = enabled;
            _stereoWidth = Math.Clamp(Math.Round(width, 2), 0.0, 2.0);
            _stereoCenterGainDb = Math.Clamp(Math.Round(midGainDb, 1), -12.0, 12.0);
            _stereoSideGainDb = Math.Clamp(Math.Round(sideGainDb, 1), -12.0, 12.0);
            _stereoMonoBassHz = Math.Clamp(Math.Round(monoBassHz, 0), 20.0, 300.0);

            OnPropertyChanged(nameof(StereoFieldEnabled));
            OnPropertyChanged(nameof(StereoWidth));
            OnPropertyChanged(nameof(StereoWidthLabel));
            OnPropertyChanged(nameof(StereoCenterGainDb));
            OnPropertyChanged(nameof(StereoCenterGainLabel));
            OnPropertyChanged(nameof(StereoSideGainDb));
            OnPropertyChanged(nameof(StereoSideGainLabel));
            OnPropertyChanged(nameof(StereoMonoBassHz));
        }
        finally
        {
            _isInitializing = false;
        }

        SyncStereoField(persist);
    }

    private void SyncStereoField(bool persist = true)
    {
        if (_engine.DspChain?.Spatial != null)
        {
            _engine.DspChain.Spatial.StereoMonoBassHz = (float)_stereoMonoBassHz;
        }
        _engine.SetFurinaPlayerStereoField(
            _stereoFieldEnabled,
            (float)_stereoWidth,
            (float)_stereoCenterGainDb,
            (float)_stereoSideGainDb);

        if (persist)
        {
            SaveSetting(s =>
            {
                s.FurinaPlayerStereoFieldEnabled = _stereoFieldEnabled;
                s.FurinaPlayerStereoWidth = _stereoWidth;
                s.FurinaPlayerStereoCenterGainDb = _stereoCenterGainDb;
                s.FurinaPlayerStereoSideGainDb = _stereoSideGainDb;
            });
        }
        StereoFieldStateSynced?.Invoke();
    }

    public void TrimChannelSide(bool isLeft)
    {
        ChannelToolEnabled = true;
        if (isLeft)
        {
            ChannelLeftGainDb -= 0.25;
        }
        else
        {
            ChannelRightGainDb -= 0.25;
        }
    }

    public void SwapChannelCompensation()
    {
        (ChannelLeftGainDb, ChannelRightGainDb) = (ChannelRightGainDb, ChannelLeftGainDb);
        (ChannelLeftDelayMs, ChannelRightDelayMs) = (ChannelRightDelayMs, ChannelLeftDelayMs);
    }

    public void ResetChannelTool()
    {
        _isInitializing = true;
        try
        {
            ChannelToolEnabled = false;
            ChannelBalance = 0.0;
            ChannelLeftGainDb = 0.0;
            ChannelRightGainDb = 0.0;
            ChannelConstantPower = false;
            ChannelLeftDelayMs = 0.0;
            ChannelRightDelayMs = 0.0;
            ChannelMonoModeIndex = 0;
            ChannelSwapLr = false;
            ChannelInvertLeft = false;
            ChannelInvertRight = false;
        }
        finally
        {
            _isInitializing = false;
        }
        SyncChannelTool();
    }

    private void SyncChannelTool()
    {
        var mono = (ChannelMonoMode)Math.Clamp(_channelMonoModeIndex, 0, 3);
        _engine.SetFurinaChannelTool(
            _channelToolEnabled,
            _channelBalance,
            _channelLeftGainDb,
            _channelRightGainDb,
            _channelConstantPower,
            _channelLeftDelayMs,
            _channelRightDelayMs,
            0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
            mono,
            _channelSwapLr,
            _channelInvertLeft,
            _channelInvertRight);

        SaveSetting(s =>
        {
            s.FurinaChannelToolEnabled = _channelToolEnabled;
            s.FurinaChannelBalance = _channelBalance;
            s.FurinaChannelLeftGainDb = _channelLeftGainDb;
            s.FurinaChannelRightGainDb = _channelRightGainDb;
            s.FurinaChannelConstantPower = _channelConstantPower;
            s.FurinaChannelLeftDelayMs = _channelLeftDelayMs;
            s.FurinaChannelRightDelayMs = _channelRightDelayMs;
            s.FurinaChannelMonoMode = mono.ToString().ToLowerInvariant();
            s.FurinaChannelSwapLeftRight = _channelSwapLr;
            s.FurinaChannelInvertLeft = _channelInvertLeft;
            s.FurinaChannelInvertRight = _channelInvertRight;
        });
    }

    public void ApplyChannelMatrixPreset(ChannelMatrixPreset preset)
    {
        if (preset == ChannelMatrixPreset.Custom)
        {
            SyncChannelMatrixDirect(persist: true);
            ChannelMatrixStateSynced?.Invoke();
            return;
        }

        _engine.SetFurinaPlayerChannelMatrix(preset);
        _isInitializing = true;
        try
        {
            switch (preset)
            {
                case ChannelMatrixPreset.SwapLeftRight:
                    _matrixL2L = 0; _matrixR2L = 1; _matrixL2R = 1; _matrixR2R = 0;
                    _channelMatrixCustomEnabled = true;
                    break;
                case ChannelMatrixPreset.MonoSum:
                    _matrixL2L = 0.5; _matrixR2L = 0.5; _matrixL2R = 0.5; _matrixR2R = 0.5;
                    _channelMatrixCustomEnabled = true;
                    break;
                case ChannelMatrixPreset.InvertPhaseLeft:
                    _matrixL2L = -1; _matrixR2L = 0; _matrixL2R = 0; _matrixR2R = 1;
                    _channelMatrixCustomEnabled = true;
                    break;
                case ChannelMatrixPreset.InvertPhaseRight:
                    _matrixL2L = 1; _matrixR2L = 0; _matrixL2R = 0; _matrixR2R = -1;
                    _channelMatrixCustomEnabled = true;
                    break;
                default:
                    _matrixL2L = 1; _matrixR2L = 0; _matrixL2R = 0; _matrixR2R = 1;
                    _channelMatrixCustomEnabled = false;
                    break;
            }
            _channelMatrixPresetIndex = (int)preset;
            OnPropertyChanged(nameof(ChannelMatrixPresetIndex));
            OnPropertyChanged(nameof(ChannelMatrixCustomEnabled));
            OnPropertyChanged(nameof(MatrixL2L)); OnPropertyChanged(nameof(MatrixL2LLabel));
            OnPropertyChanged(nameof(MatrixR2L)); OnPropertyChanged(nameof(MatrixR2LLabel));
            OnPropertyChanged(nameof(MatrixL2R)); OnPropertyChanged(nameof(MatrixL2RLabel));
            OnPropertyChanged(nameof(MatrixR2R)); OnPropertyChanged(nameof(MatrixR2RLabel));
        }
        finally
        {
            _isInitializing = false;
        }

        PersistChannelMatrixSettings();
        ChannelMatrixStateSynced?.Invoke();
    }

    public void ApplyChannelMatrixConfiguration(
        bool enabled,
        double l2l,
        double r2l,
        double l2r,
        double r2r,
        bool persist)
    {
        double cl2l = Math.Clamp(Math.Round(l2l, 2), -2.0, 2.0);
        double cr2l = Math.Clamp(Math.Round(r2l, 2), -2.0, 2.0);
        double cl2r = Math.Clamp(Math.Round(l2r, 2), -2.0, 2.0);
        double cr2r = Math.Clamp(Math.Round(r2r, 2), -2.0, 2.0);

        ChannelMatrixPreset resolved = ResolveChannelMatrixPreset(enabled, cl2l, cr2l, cl2r, cr2r);

        _isInitializing = true;
        try
        {
            _channelMatrixCustomEnabled = enabled;
            _matrixL2L = cl2l;
            _matrixR2L = cr2l;
            _matrixL2R = cl2r;
            _matrixR2R = cr2r;
            _channelMatrixPresetIndex = (int)resolved;

            OnPropertyChanged(nameof(ChannelMatrixPresetIndex));
            OnPropertyChanged(nameof(ChannelMatrixCustomEnabled));
            OnPropertyChanged(nameof(MatrixL2L)); OnPropertyChanged(nameof(MatrixL2LLabel));
            OnPropertyChanged(nameof(MatrixR2L)); OnPropertyChanged(nameof(MatrixR2LLabel));
            OnPropertyChanged(nameof(MatrixL2R)); OnPropertyChanged(nameof(MatrixL2RLabel));
            OnPropertyChanged(nameof(MatrixR2R)); OnPropertyChanged(nameof(MatrixR2RLabel));
        }
        finally
        {
            _isInitializing = false;
        }

        SyncChannelMatrixDirect(persist);
        ChannelMatrixStateSynced?.Invoke();
    }

    public void ResetChannelMatrixToIdentity()
    {
        ApplyChannelMatrixConfiguration(false, 1.0, 0.0, 0.0, 1.0, persist: true);
    }

    private static ChannelMatrixPreset ResolveChannelMatrixPreset(bool enabled, double l2l, double r2l, double l2r, double r2r)
    {
        const double eps = 0.005;
        if (!enabled && Math.Abs(l2l - 1.0) < eps && Math.Abs(r2l) < eps && Math.Abs(l2r) < eps && Math.Abs(r2r - 1.0) < eps)
            return ChannelMatrixPreset.Normal;
        if (Math.Abs(l2l) < eps && Math.Abs(r2l - 1.0) < eps && Math.Abs(l2r - 1.0) < eps && Math.Abs(r2r) < eps)
            return ChannelMatrixPreset.SwapLeftRight;
        if (Math.Abs(l2l - 0.5) < eps && Math.Abs(r2l - 0.5) < eps && Math.Abs(l2r - 0.5) < eps && Math.Abs(r2r - 0.5) < eps)
            return ChannelMatrixPreset.MonoSum;
        if (Math.Abs(l2l + 1.0) < eps && Math.Abs(r2l) < eps && Math.Abs(l2r) < eps && Math.Abs(r2r - 1.0) < eps)
            return ChannelMatrixPreset.InvertPhaseLeft;
        if (Math.Abs(l2l - 1.0) < eps && Math.Abs(r2l) < eps && Math.Abs(l2r) < eps && Math.Abs(r2r + 1.0) < eps)
            return ChannelMatrixPreset.InvertPhaseRight;
        if (enabled && Math.Abs(l2l - 1.0) < eps && Math.Abs(r2l) < eps && Math.Abs(l2r) < eps && Math.Abs(r2r - 1.0) < eps)
            return ChannelMatrixPreset.Normal;
        return ChannelMatrixPreset.Custom;
    }

    private void SyncChannelMatrixDirect(bool persist = false)
    {
        _engine.SetFurinaChannelMatrixDirect(
            _channelMatrixCustomEnabled,
            (float)_matrixL2L,
            (float)_matrixR2L,
            (float)_matrixL2R,
            (float)_matrixR2R);

        if (persist)
        {
            PersistChannelMatrixSettings();
        }
    }

    private void PersistChannelMatrixSettings()
    {
        SaveSetting(s =>
        {
            s.FurinaPlayerChannelMatrixPreset = _channelMatrixPresetIndex;
            s.FurinaPlayerChannelMatrixEnabled = _channelMatrixCustomEnabled;
            s.FurinaPlayerChannelMatrixL2L = _matrixL2L;
            s.FurinaPlayerChannelMatrixR2L = _matrixR2L;
            s.FurinaPlayerChannelMatrixL2R = _matrixL2R;
            s.FurinaPlayerChannelMatrixR2R = _matrixR2R;
        });
    }

    #endregion

    #region SRC Resampler, DSD/SDM, Device & VST3

    public void SetSrcModeByKey(string? modeKey)
    {
        SrcModeIndex = (modeKey ?? "off").Trim().ToLowerInvariant() switch
        {
            "compatibility48" => 1,
            "family2x" => 2,
            "family4x" => 3,
            "family8x" => 4,
            "custom" => 5,
            _ => 0
        };
    }

    public void SetSrcQualityByKey(string? qualityKey)
    {
        SrcQualityIndex = FurinaSrcCatalog.ParseQuality(qualityKey) switch
        {
            FurinaSrcQualityProfile.Balanced => 1,
            FurinaSrcQualityProfile.LowLatency => 2,
            _ => 0
        };
    }

    public void SetSrcFilter1xById(string? id)
    {
        string normalized = FurinaSrcCatalog.NormalizeProfileId(id, "furina-gauss-long");
        var match = SrcProfiles.FirstOrDefault(p => string.Equals(p.Id, normalized, StringComparison.OrdinalIgnoreCase));
        if (match != null) SelectedFilter1x = match;
    }

    public void SetSrcFilterNxById(string? id)
    {
        string normalized = FurinaSrcCatalog.NormalizeProfileId(id, "furina-hb");
        var match = SrcProfiles.FirstOrDefault(p => string.Equals(p.Id, normalized, StringComparison.OrdinalIgnoreCase));
        if (match != null) SelectedFilterNx = match;
    }

    public void SetSrcDitherByKey(string? ditherKey)
    {
        SrcDitherIndex = FurinaSrcCatalog.ParseDitherMode(ditherKey) switch
        {
            FurinaDitherMode.Tpdf => 1,
            FurinaDitherMode.HighPass => 2,
            FurinaDitherMode.Ns5 => 3,
            FurinaDitherMode.Ns9 => 4,
            FurinaDitherMode.UltraShaped => 5,
            _ => 0
        };
    }

    public void SetSrcComputeByKey(string? computeKey)
    {
        SrcMultiThread = FurinaSrcCatalog.ParseComputeBackend(computeKey) == FurinaComputeBackend.CpuMultiThread;
    }

    public void ApplySrcLadderPreset(string mode, string quality, string f1xId, string fnxId, string computeId, string ditherId)
    {
        _srcMode = string.IsNullOrWhiteSpace(mode) ? "off" : mode.Trim();
        _srcModeIndex = _srcMode.ToLowerInvariant() switch
        {
            "compatibility48" => 1,
            "family2x" => 2,
            "family4x" => 3,
            "family8x" => 4,
            "custom" => 5,
            _ => 0
        };
        _srcQualityIndex = FurinaSrcCatalog.ParseQuality(quality) switch
        {
            FurinaSrcQualityProfile.Balanced => 1,
            FurinaSrcQualityProfile.LowLatency => 2,
            _ => 0
        };
        string norm1x = FurinaSrcCatalog.NormalizeProfileId(f1xId, "furina-gauss-long");
        string normNx = FurinaSrcCatalog.NormalizeProfileId(fnxId, "furina-hb");
        _selectedFilter1x = SrcProfiles.FirstOrDefault(p => p.Id == norm1x) ?? _selectedFilter1x;
        _selectedFilterNx = SrcProfiles.FirstOrDefault(p => p.Id == normNx) ?? _selectedFilterNx;
        _srcMultiThread = FurinaSrcCatalog.ParseComputeBackend(computeId) == FurinaComputeBackend.CpuMultiThread;
        _srcDitherIndex = FurinaSrcCatalog.ParseDitherMode(ditherId) switch
        {
            FurinaDitherMode.Tpdf => 1,
            FurinaDitherMode.HighPass => 2,
            FurinaDitherMode.Ns5 => 3,
            FurinaDitherMode.Ns9 => 4,
            FurinaDitherMode.UltraShaped => 5,
            _ => 0
        };

        OnPropertyChanged(nameof(SrcModeIndex));
        OnPropertyChanged(nameof(ResamplerEnabled));
        OnPropertyChanged(nameof(IsSrcCustomRateVisible));
        OnPropertyChanged(nameof(SrcQualityIndex));
        OnPropertyChanged(nameof(SelectedFilter1x));
        OnPropertyChanged(nameof(SelectedFilterNx));
        OnPropertyChanged(nameof(SrcMultiThread));
        OnPropertyChanged(nameof(SrcDitherIndex));

        SyncSrcConfig(reopenIfRateChanged: true);
    }

    public void RefreshSrcAndApply()
    {
        SyncSrcConfig(reopenIfRateChanged: false);
        SrcStateSynced?.Invoke();
    }

    private void SyncSrcConfig(bool reopenIfRateChanged)
    {
        int customRate = _srcCustomRateIndex switch
        {
            0 => 48000,
            1 => 96000,
            3 => 384000,
            _ => 192000
        };

        string quality = _srcQualityIndex switch
        {
            1 => "balanced",
            2 => "lowLatency",
            _ => "transparent"
        };

        string dither = _srcDitherIndex switch
        {
            1 => "tpdf",
            2 => "highpass-tpdf",
            3 => "ns-5",
            4 => "ns-9",
            5 => "ultra-shaped",
            _ => "off"
        };

        string f1x = _selectedFilter1x?.Id ?? "furina-gauss-long";
        string fnx = _selectedFilterNx?.Id ?? "furina-hb";
        string compute = _srcMultiThread ? "simd-mt" : "simd";

        var cfg = new FurinaSrcRuntimeConfig
        {
            Mode = _srcMode,
            CustomTargetRate = customRate,
            Quality = quality,
            Filter1x = f1x,
            FilterNx = fnx,
            Compute = compute,
            Dither = dither,
            AbCompareBypass = _srcAbCompare
        };

        _engine.SetFurinaSrcConfig(cfg, reopenIfRateChanged);

        SaveSetting(s =>
        {
            s.FurinaPlayerResamplerEnabled = _srcModeIndex != 0;
            s.FurinaPlayerResamplerTargetRate = customRate;
            s.FurinaSrcMode = _srcMode;
            s.FurinaSrcQuality = quality;
            s.FurinaSrcFilter1x = f1x;
            s.FurinaSrcFilterNx = fnx;
            s.FurinaSrcCompute = compute;
            s.FurinaSrcDither = dither;
            s.FurinaSrcAbBenchmark = _srcAbCompare;
            s.FurinaSrcAdvanced = _srcAdvancedExpanded;
        });

        RefreshSrcTelemetry();
        SrcStateSynced?.Invoke();
    }

    public void RefreshSrcTelemetry()
    {
        var tel = _engine.GetFurinaSrcTelemetry();
        if (tel == null)
        {
            SrcTelemetrySummary = _srcModeIndex == 0 ? "原生直通 (Standby)" : $"配置就绪 ({_srcMode}) · 等待播放";
            return;
        }
        SrcTelemetrySummary = tel.Active
            ? $"{tel.StageSummary} · {tel.ActiveProfileName} ({tel.PhaseLabel}) · {tel.TotalTaps} Taps · -{tel.AttenuationDb:0} dB · CPU {tel.CpuLoadPercent:0.1}%"
            : $"原生直通 · {tel.SourceSampleRate} Hz (Standby)";
    }

    private void SyncSdm()
    {
        var qualityProfile = (SdmQualityProfile)Math.Clamp(_sdmQualityProfileIndex, 0, 7);
        var extraLoop = (SdmExtraLoopMode)Math.Clamp(_sdmExtraLoopIndex, 0, 2);
        var soundCatalog = FurinaPlayerSdmModulator.GetSoundProfileCatalog();
        var soundProfile = soundCatalog[Math.Clamp(_sdmSoundProfileIndex, 0, soundCatalog.Count - 1)].Profile;

        void ApplyToModulator(FurinaPlayerSdmModulator target)
        {
            target.Mode = (SdmMode)_sdmModeIndex;
            target.Enabled = _sdmEnabled;
            target.QualityProfile = qualityProfile;
            target.TargetRate = (SdmTargetRate)_sdmOsr;
            target.ExtraLoopMode = extraLoop;
            target.QuantizerStrategy = (SdmQuantizerStrategy)Math.Clamp(_sdmQuantizerIndex, 0, 4);
            target.SoundProfile = soundProfile;
            target.FirTier = (SdmFirTier)_sdmFirTierIndex;
            target.ComputeEngine = (SdmComputeEngine)_sdmComputeEngineIndex;
            target.DopPassthrough = _sdmDopPassthrough;
            target.Dsd512PreModulation = _sdmDsd512PreModulation;
        }

        ApplyToModulator(_fallbackSdmModulator);
        var sdm = _engine.DspChain?.SdmModulator;
        if (sdm != null)
        {
            ApplyToModulator(sdm);
        }

        string qualityId = _sdmQualityProfileIndex switch
        {
            1 => "hifi",
            2 => "reference",
            3 => "insane",
            4 => "adaptive",
            5 => "adaptive-light",
            6 => "adaptive-super",
            7 => "reference-ec",
            _ => "safe"
        };
        string extraId = _sdmExtraLoopIndex switch
        {
            1 => "extra",
            2 => "horizon",
            _ => "off"
        };

        SaveSetting(s =>
        {
            s.FurinaPlayerSdmEnabled = _sdmEnabled;
            s.FurinaPlayerSdmOrder = _sdmOrder;
            s.FurinaPlayerSdmRate = _sdmOsr;
            s.FurinaPlayerSdmQualityProfile = qualityId;
            s.FurinaPlayerSdmExtraLoop = extraId;
            s.FurinaPlayerSdmSoundProfile = _sdmSoundProfileIndex;
            s.FurinaPlayerSdmFirTier = _sdmFirTierIndex;
            s.FurinaPlayerSdmCompute = _sdmComputeEngineIndex;
            s.FurinaPlayerSdmDopPassthrough = _sdmDopPassthrough;
            s.FurinaPlayerSdmDsd512PreModulation = _sdmDsd512PreModulation;
        });

        RefreshSdmTelemetry();
        SdmStateSynced?.Invoke();
    }

    public void RefreshSdmTelemetry()
    {
        var sdm = ActiveSdmModulator;
        SdmTelemetryText = $"极点半径 {sdm.PoleRadius:0.0000} · H∞ {sdm.PeakGain:0.00} · 建议余量 {sdm.RecommendedHeadroomDb:0.0} dB · 稳定恢复 {sdm.StabilityRecoveries} 次";
    }

    private void RefreshFastRuntimeDiagnosticsSnapshot()
    {
        try
        {
            var settings = _settings?.Load() ?? new AppSettings();
            var runtime = _engine.Session.GetRuntimeDiagnosticsSnapshot();
            var fmt = _engine.GetAudioFormatDetails();

            var badges = new List<string>();
            if (runtime.IsResampling)
            {
                badges.Add(Loc.F("升频/重采样 ({0}→{1} Hz)", runtime.SourceSampleRate, runtime.OutputSampleRate));
            }
            else if (runtime.OutputSampleRate > 0)
            {
                badges.Add(Loc.F("原生直出 {0:0.#} kHz", runtime.OutputSampleRate / 1000.0));
            }
            badges.Add(runtime.DspActive ? Loc.T("DSP 已启用") : Loc.T("DSP 纯净直通"));
            if (runtime.EqEnabled) badges.Add("EQ");
            if (runtime.HeadphoneCalibrationEnabled) badges.Add("OPRA");
            if (runtime.Vst3Active) badges.Add("VST3");

            string modeName = settings.OutputMode switch
            {
                OutputMode.WasapiExclusive => "WASAPI Exclusive",
                OutputMode.Asio => "ASIO",
                _ => "WASAPI Shared"
            };
            string devLabel = SelectedAudioDevice?.Name ?? fmt.OutputDevice;
            DiagOutputSummary = $"{fmt.OutputEngine} · {modeName} · {devLabel}";
            DiagFormatSummary = $"{fmt.Codec} · {fmt.SampleRate} Hz · {fmt.BitDepth}-bit · {fmt.Channels}ch · {fmt.OutputEngine}";
            DiagPipelineSummary = string.Join("  |  ", badges);
            DiagTraceText = runtime.RecentTraceLines.Length > 0
                ? string.Join("\n", runtime.RecentTraceLines.TakeLast(10))
                : "暂无引擎日志";
        }
        catch
        {
        }
    }

    public Task RefreshDevicesAndDiagnosticsAsync() => RefreshDevicesAndDiagnosticsAsync(forceDeviceEnum: true);

    public async Task RefreshDevicesAndDiagnosticsAsync(bool forceDeviceEnum)
    {
        if (System.Threading.Interlocked.CompareExchange(ref _deviceRefreshRunning, 1, 0) != 0)
        {
            return;
        }

        List<AudioDeviceInfo> devices = new();
        string? savedDevId = null;
        PlaybackStatusReport? report = null;
        string? diagErr = null;
        (string Codec, int SampleRate, int BitDepth, int Channels, string OutputDevice, string OutputEngine, string OutputMode) fmt = default;

        try
        {
            await Task.Run(() =>
            {
                AppSettings settings = new();
                try
                {
                    settings = _settings?.Load() ?? new AppSettings();
                    savedDevId = settings.OutputDeviceId;
                }
                catch
                {
                }

                bool useCached = false;
                if (!forceDeviceEnum)
                {
                    lock (_deviceCacheLock)
                    {
                        if (_cachedDeviceList.Count > 0 && (DateTime.UtcNow - _lastDeviceEnumUtc).TotalSeconds < 15.0)
                        {
                            devices.AddRange(_cachedDeviceList);
                            useCached = true;
                        }
                    }
                }

                if (!useCached)
                {
                    try
                    {
                        using var dm = new DeviceManager();
                        devices.AddRange(dm.EnumerateWasapiDevices());
                        devices.AddRange(dm.EnumerateAsioDevices());
                        if (devices.Count > 0)
                        {
                            lock (_deviceCacheLock)
                            {
                                _cachedDeviceList = new List<AudioDeviceInfo>(devices);
                                _lastDeviceEnumUtc = DateTime.UtcNow;
                            }
                        }
                    }
                    catch
                    {
                    }
                }

                try
                {
                    report = AudioDiagnosticsService.InspectPlaybackStatus(settings, _engine.Session);
                    fmt = _engine.GetAudioFormatDetails();
                }
                catch (Exception ex)
                {
                    diagErr = ex.Message;
                }
            }).ConfigureAwait(false);

            Dispatcher.UIThread.Post(() =>
            {
                if (devices.Count > 0)
                {
                    bool listChanged = AudioDevices.Count != devices.Count;
                    if (!listChanged)
                    {
                        for (int i = 0; i < devices.Count; i++)
                        {
                            var a = AudioDevices[i];
                            var b = devices[i];
                            if (!string.Equals(a.Id, b.Id, StringComparison.OrdinalIgnoreCase)
                                || !string.Equals(a.Name, b.Name, StringComparison.Ordinal)
                                || !string.Equals(a.Kind, b.Kind, StringComparison.Ordinal)
                                || a.IsDefault != b.IsDefault)
                            {
                                listChanged = true;
                                break;
                            }
                        }
                    }

                    if (listChanged)
                    {
                        AudioDevices.Clear();
                        foreach (var d in devices)
                        {
                            AudioDevices.Add(d);
                        }
                    }

                    var targetSelection = AudioDevices.FirstOrDefault(d =>
                        !string.IsNullOrEmpty(savedDevId) && string.Equals(d.Id, savedDevId, StringComparison.OrdinalIgnoreCase))
                        ?? AudioDevices.FirstOrDefault(d => d.IsDefault)
                        ?? AudioDevices.FirstOrDefault();
                    if (!ReferenceEquals(SelectedAudioDevice, targetSelection))
                    {
                        SelectedAudioDevice = targetSelection;
                    }
                }

                if (report != null)
                {
                    DiagHealthBadge = report.HealthBadgeText;
                    DiagOutputSummary = report.OutputSummaryText;
                    DiagFormatSummary = $"{fmt.Codec} · {fmt.SampleRate} Hz · {fmt.BitDepth}-bit · {fmt.Channels}ch · {fmt.OutputEngine}";
                    DiagPipelineSummary = string.Join("  |  ", report.SignalChainBadges);
                    DiagAnomaliesText = report.AnomalyReasons.Count > 0
                        ? string.Join("\n", report.AnomalyReasons)
                        : "链路健康，无异常阻断";
                    DiagTraceText = report.Runtime.RecentTraceLines.Length > 0
                        ? string.Join("\n", report.Runtime.RecentTraceLines.TakeLast(10))
                        : "暂无引擎日志";
                }
                else if (!string.IsNullOrEmpty(diagErr))
                {
                    DiagAnomaliesText = $"诊断获取异常: {diagErr}";
                }
            });
        }
        finally
        {
            System.Threading.Interlocked.Exchange(ref _deviceRefreshRunning, 0);
        }
    }

    public void RefreshDevicesAndDiagnostics()
    {
        RefreshFastRuntimeDiagnosticsSnapshot();
        _ = RefreshDevicesAndDiagnosticsAsync(forceDeviceEnum: true);
    }

    public void ApplyOutputDevice()
    {
        var mode = OutputModeIndex switch
        {
            1 => OutputMode.WasapiExclusive,
            2 => OutputMode.Asio,
            _ => OutputMode.WasapiShared
        };
        string? devId = mode == OutputMode.Asio ? null : SelectedAudioDevice?.Id;
        string? asioDriver = mode == OutputMode.Asio ? SelectedAudioDevice?.Id : null;

        _engine.ConfigureOutput(mode, devId, asioDriver, BufferMs);
        SaveSetting(s =>
        {
            s.OutputMode = mode;
            s.OutputDeviceId = SelectedAudioDevice?.Id;
            s.BufferMilliseconds = BufferMs;
        });

        RefreshFastRuntimeDiagnosticsSnapshot();
        _ = RefreshDevicesAndDiagnosticsAsync(forceDeviceEnum: true);
    }

    public void SetVst3NativeHostHwnd(IntPtr hwnd) => _vst3OwnerHwnd = hwnd;

    public void SetVst3OwnerHwnd(IntPtr hwnd) => _vst3OwnerHwnd = hwnd;

    public void SetVst3StatusText(string text)
    {
        Vst3StatusText = text;
        Vst3RackStateSynced?.Invoke();
    }

    public bool AddVst3Folder(string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath)) return false;
        string trimmed = folderPath.Trim();
        if (!Directory.Exists(trimmed))
        {
            SetVst3StatusText($"目录不存在：{trimmed}");
            return false;
        }

        if (!Vst3Folders.Any(f => string.Equals(f, trimmed, StringComparison.OrdinalIgnoreCase)))
        {
            Vst3Folders.Add(trimmed);
            SaveSetting(s => s.Vst3ScanFolders = Vst3Folders.ToList());
            SetVst3StatusText($"已添加扫描目录：{trimmed}");
        }
        else
        {
            SetVst3StatusText($"扫描目录已存在：{trimmed}");
        }
        return true;
    }

    public void RemoveVst3Folder(string? folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath)) return;
        string? match = Vst3Folders.FirstOrDefault(f => string.Equals(f, folderPath, StringComparison.OrdinalIgnoreCase));
        if (match != null)
        {
            Vst3Folders.Remove(match);
            SaveSetting(s => s.Vst3ScanFolders = Vst3Folders.ToList());
            SetVst3StatusText($"已移除扫描目录：{match}");
        }
    }

    public void RestoreDefaultVst3Folders()
    {
        Vst3Folders.Clear();
        foreach (var dir in Vst3Scanner.GetDefaultScanDirectories())
        {
            if (!Vst3Folders.Any(f => string.Equals(f, dir, StringComparison.OrdinalIgnoreCase)))
            {
                Vst3Folders.Add(dir);
            }
        }
        SaveSetting(s => s.Vst3ScanFolders = Vst3Folders.ToList());
        SetVst3StatusText("已恢复默认 VST3 插件扫描目录");
    }

    public async Task ScanVst3PluginsAsync()
    {
        if (IsScanningVst3) return;
        IsScanningVst3 = true;
        Vst3StatusText = "正在扫描系统 VST3 插件目录...";
        Vst3RackStateSynced?.Invoke();

        try
        {
            var customDirs = Vst3Folders.ToList();
            var scanned = await Task.Run(() => Vst3Scanner.Scan(customDirs));

            var savedModels = Vst3Plugins.Select(v => v.Model).ToList();
            var merged = Vst3Manager.Merge(savedModels, scanned.Select(x => x.Path));

            Vst3Plugins.Clear();
            foreach (var state in merged)
            {
                var info = scanned.FirstOrDefault(x => string.Equals(x.Path, state.Path, StringComparison.OrdinalIgnoreCase));
                if (info != null)
                {
                    if (!string.IsNullOrWhiteSpace(info.Name)) state.Name = info.Name;
                    if (!string.IsNullOrWhiteSpace(info.Vendor)) state.Vendor = info.Vendor;
                    if (!string.IsNullOrWhiteSpace(info.Version)) state.Version = info.Version;
                }
                Vst3Plugins.Add(new Vst3PluginItemViewModel(state, SyncVst3Chain));
            }

            SelectedVst3Plugin ??= Vst3Plugins.FirstOrDefault();
            SyncVst3Chain();
            Vst3StatusText = scanned.Count > 0
                ? $"扫描完成：发现 {scanned.Count} 个 VST3 插件 (共 {Vst3Plugins.Count} 个槽位)"
                : "扫描完成：未发现新的 .vst3 插件";
        }
        catch (Exception ex)
        {
            Vst3StatusText = $"VST3 扫描异常: {ex.Message}";
        }
        finally
        {
            IsScanningVst3 = false;
            Vst3RackStateSynced?.Invoke();
        }
    }

    private void DisableAllVst3Plugins()
    {
        foreach (var item in Vst3Plugins)
        {
            item.SetFlagsSilent(false, false);
        }
    }

    private string FormatActiveVst3ChainSummary()
    {
        var active = Vst3Plugins.Where(p => p.IsActive).ToList();
        if (active.Count == 0)
        {
            return string.Empty;
        }
        return active.Count == 1
            ? active[0].Name
            : $"{active.Count} 个串联 ({string.Join(" → ", active.Select(p => p.Name))})";
    }

    public void ToggleVst3PluginEnabled(Vst3PluginItemViewModel? item)
    {
        if (item == null) return;
        bool nextEnabled = !item.Enabled;
        if (nextEnabled)
        {
            item.SetFlagsSilent(true, false);
            SelectedVst3Plugin = item;
            SyncVst3Chain();
            int activeCount = Vst3Plugins.Count(p => p.IsActive);
            Vst3StatusText = activeCount > 1
                ? $"已启用插件：{item.Name}，当前串联 {activeCount} 个 VST3 插件共同处理音频流"
                : $"已启用插件：{item.Name}，实时处理当前音频流";
        }
        else
        {
            item.SetFlagsSilent(false, false);
            if (_vst3EditorWindow != null &&
                string.Equals(_vst3EditorWindow.PluginPath, item.Path, StringComparison.OrdinalIgnoreCase))
            {
                CloseVst3EditorInternal(updateStatus: false);
            }
            SyncVst3Chain();
            if (!Vst3Plugins.Any(p => p.Enabled) && Vst3NativeHost.Instance.IsLoaded)
            {
                try { Vst3NativeHost.Instance.Unload(); } catch { }
            }
            int activeCount = Vst3Plugins.Count(p => p.IsActive);
            Vst3StatusText = activeCount > 0
                ? $"已停用插件：{item.Name}（剩余 {activeCount} 个插件继续运行）"
                : $"已停用插件：{item.Name}";
        }
        Vst3RackStateSynced?.Invoke();
    }

    public void ToggleVst3PluginBypass(Vst3PluginItemViewModel? item)
    {
        if (item == null) return;
        if (!item.Enabled)
        {
            item.SetFlagsSilent(true, true);
            SelectedVst3Plugin = item;
            SyncVst3Chain();
            Vst3StatusText = $"已旁通插件：{item.Name}";
        }
        else
        {
            bool nextBypass = !item.Bypass;
            item.SetFlagsSilent(true, nextBypass);
            SelectedVst3Plugin = item;
            SyncVst3Chain();
            Vst3StatusText = nextBypass
                ? $"已旁通插件：{item.Name}"
                : $"已恢复插件处理：{item.Name}";
        }
        Vst3RackStateSynced?.Invoke();
    }

    public void ToggleActiveVst3Bypass()
    {
        var enabled = Vst3Plugins.Where(p => p.Enabled).ToList();
        if (enabled.Count == 0)
        {
            SetVst3StatusText("当前没有已启用的插件可供旁通");
            return;
        }
        bool anyRunning = enabled.Any(p => !p.Bypass);
        bool nextBypass = anyRunning;
        foreach (var plugin in enabled)
        {
            plugin.SetFlagsSilent(true, nextBypass);
        }
        SyncVst3Chain();
        Vst3StatusText = nextBypass
            ? $"已全部旁通 {enabled.Count} 个已启用插件"
            : $"已恢复 {enabled.Count} 个插件串联处理";
        Vst3RackStateSynced?.Invoke();
    }

    public void MoveVst3Plugin(Vst3PluginItemViewModel? item, int delta)
    {
        if (item == null || delta == 0) return;
        int idx = Vst3Plugins.IndexOf(item);
        if (idx < 0) return;
        int targetIdx = Math.Clamp(idx + delta, 0, Vst3Plugins.Count - 1);
        if (targetIdx == idx) return;

        Vst3Plugins.Move(idx, targetIdx);
        SelectedVst3Plugin = item;
        SyncVst3Chain();
        string chainSummary = FormatActiveVst3ChainSummary();
        Vst3StatusText = string.IsNullOrEmpty(chainSummary)
            ? $"已调整插槽顺序：{item.Name} (#{targetIdx + 1:00})"
            : $"已更新串联顺序：{chainSummary}";
        Vst3RackStateSynced?.Invoke();
    }

    public void UnloadAllVst3Plugins()
    {
        DisableAllVst3Plugins();
        CloseVst3EditorInternal(updateStatus: false);
        SyncVst3Chain();
        if (Vst3NativeHost.Instance.IsLoaded)
        {
            try { Vst3NativeHost.Instance.Unload(); } catch { }
        }
        Vst3StatusText = "已全部停用并卸载 VST3 原生宿主，音频恢复直通";
        Vst3RackStateSynced?.Invoke();
    }

    public bool LoadVst3PluginFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath)) return false;

        var existing = Vst3Plugins.FirstOrDefault(v => string.Equals(v.Path, filePath, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            SelectedVst3Plugin = existing;
            OpenVst3EditorForPlugin(existing);
            return true;
        }

        var state = Vst3Manager.CreateState(filePath);
        var vm = new Vst3PluginItemViewModel(state, SyncVst3Chain);
        Vst3Plugins.Add(vm);
        SelectedVst3Plugin = vm;
        SyncVst3Chain();
        OpenVst3EditorForPlugin(vm);
        return true;
    }

    public void RemoveVst3Plugin(Vst3PluginItemViewModel? item)
    {
        if (item == null) return;
        if (_vst3EditorWindow != null &&
            string.Equals(_vst3EditorWindow.PluginPath, item.Path, StringComparison.OrdinalIgnoreCase))
        {
            CloseVst3EditorInternal(updateStatus: false);
        }
        else if (Vst3NativeHost.Instance.IsLoadedFor(item.Path))
        {
            try { Vst3NativeHost.Instance.UnloadSingleIfNotInChain(item.Path); } catch { }
        }
        Vst3Plugins.Remove(item);
        if (ReferenceEquals(SelectedVst3Plugin, item))
        {
            SelectedVst3Plugin = Vst3Plugins.FirstOrDefault();
        }
        SyncVst3Chain();
        Vst3StatusText = $"已移除插件槽位: {item.Name}";
        Vst3RackStateSynced?.Invoke();
    }

    public void OpenVst3EditorForPlugin(Vst3PluginItemViewModel? item)
    {
        var target = item
            ?? Vst3Plugins.FirstOrDefault(p => p.IsActive)
            ?? Vst3Plugins.FirstOrDefault(p => p.Enabled)
            ?? SelectedVst3Plugin
            ?? Vst3Plugins.FirstOrDefault();

        if (target == null)
        {
            SetVst3StatusText("当前列表中暂无可用插件，请先扫描目录或加载 .vst3 文件");
            return;
        }

        SelectedVst3Plugin = target;

        if (_vst3EditorWindow != null &&
            string.Equals(_vst3EditorWindow.PluginPath, target.Path, StringComparison.OrdinalIgnoreCase))
        {
            _vst3EditorWindow.BringToFront();
            target.SetFlagsSilent(true, false);
            SyncVst3Chain();
            SetVst3StatusText($"已将插件原生界面置前：{target.Name}");
            return;
        }

        bool prevEnabled = target.Enabled;
        bool prevBypass = target.Bypass;

        try
        {
            CloseVst3EditorInternal(updateStatus: false);
            var editor = Vst3EditorWindow.Open(target.Path, EngineSampleRate, 2, _vst3OwnerHwnd, out string error);
            if (editor == null)
            {
                bool stillLoaded = Vst3NativeHost.Instance.IsLoadedFor(target.Path);
                target.SetFlagsSilent(stillLoaded && prevEnabled, stillLoaded && prevBypass);
                SyncVst3Chain();
                SetVst3StatusText($"打开插件界面失败：{error}");
                return;
            }

            _vst3EditorWindow = editor;
            string pluginName = target.Name;
            editor.Closed += () => OnVst3EditorClosed(editor, pluginName);
            target.SetFlagsSilent(true, false);
            SyncVst3Chain();
            int activeCount = Vst3Plugins.Count(p => p.IsActive);
            SetVst3StatusText(activeCount > 1
                ? $"已打开插件原生界面：{target.Name}（当前共 {activeCount} 个 VST3 插件串联运行）"
                : $"已打开插件原生界面：{target.Name}，实时处理当前音频流");
        }
        catch (Exception ex)
        {
            SetVst3StatusText($"打开插件界面异常：{ex.Message}");
        }
    }

    private void OnVst3EditorClosed(Vst3EditorWindow closedWindow, string pluginName)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (ReferenceEquals(_vst3EditorWindow, closedWindow))
            {
                _vst3EditorWindow = null;
            }
            if (Vst3Plugins.Any(p => p.Enabled))
            {
                Vst3StatusText = $"已关闭插件原生界面：{pluginName}（插件仍在后台机架处理）";
            }
            Vst3RackStateSynced?.Invoke();
        });
    }

    public void OpenSelectedVst3Editor() => OpenVst3EditorForPlugin(SelectedVst3Plugin);

    public void CloseVst3Editor()
    {
        CloseVst3EditorInternal(updateStatus: true);
        Vst3RackStateSynced?.Invoke();
    }

    private void CloseVst3EditorInternal(bool updateStatus)
    {
        var active = _vst3EditorWindow;
        _vst3EditorWindow = null;
        if (active != null)
        {
            try { active.Close(); } catch { }
        }
        else
        {
            try { Vst3NativeHost.Instance.CloseEditor(); } catch { }
        }
        if (updateStatus)
        {
            Vst3StatusText = "已关闭 VST3 原生界面（插件仍在后台机架处理）";
        }
    }

    private void SyncVst3Chain()
    {
        var list = Vst3Plugins.Select(v => v.Model).ToList();
        _engine.SetVst3(list);
        SaveSetting(s => s.Vst3Plugins = list);
        Vst3RackStateSynced?.Invoke();
    }

    #endregion

    public void ResetAllDsp()
    {
        ResetEq();
        CalibrationEnabled = false;
        ClearConvolution();
        ApplyQuickTimbrePreset("off");
        NeoverbEnabled = false;
        CrossfeedEnabled = false;
        StereoFieldEnabled = false;
        ResetChannelTool();
        ResetChannelMatrixToIdentity();
        ResetCompressor();
        ApplyMultibandPreset("default");
        DeEsserEnabled = false;
        SrcModeIndex = 0;
        SdmEnabled = false;
        HeadroomEnabled = true;
        HeadroomDb = -1.0;
        LimiterEnabled = true;
        TruePeakLimiterEnabled = true;
        LimiterAutoCeiling = true;
    }

    private void SaveSetting(Action<AppSettings> mutate)
    {
        if (_isInitializing || _settings == null) return;
        _settings.Update(mutate);
    }
}
