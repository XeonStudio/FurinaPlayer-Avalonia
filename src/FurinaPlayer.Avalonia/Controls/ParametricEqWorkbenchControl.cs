using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using FurinaPlayer.Audio.Dsp;
using FurinaPlayer.Avalonia.Services;
using FurinaPlayer.Core.Services;

namespace FurinaPlayer.Avalonia.Controls;

/// <summary>
/// Cross-platform Avalonia 1:1 port of WinUI 3 Parametric EQ + 10-Band Graphic EQ + Mix Assistant workbench.
/// Supports both Parametric EQ mode and Graphic EQ &amp; OPRA-aware Mix Assistant secondary view.
/// </summary>
public sealed class ParametricEqWorkbenchControl : UserControl
{
    private const int MaxUndoDepth = 40;

    private static readonly double[] StandardSnapFrequencies =
    {
        20, 25, 31.25, 40, 50, 62.5, 80, 100, 125, 160, 200, 250, 315, 400, 500,
        630, 800, 1000, 1250, 1600, 2000, 2500, 3150, 4000, 5000, 6300, 8000, 10000, 12500, 16000, 20000
    };

    private static readonly Color[] BandColors =
    {
        Color.FromRgb(14, 165, 233),  // 01 Sky
        Color.FromRgb(22, 163, 74),   // 02 Green
        Color.FromRgb(147, 51, 234),  // 03 Purple
        Color.FromRgb(225, 29, 72),   // 04 Rose
        Color.FromRgb(234, 88, 12),   // 05 Orange
        Color.FromRgb(202, 138, 4),   // 06 Amber
        Color.FromRgb(13, 148, 136),  // 07 Teal
        Color.FromRgb(37, 99, 235),   // 08 Blue
        Color.FromRgb(192, 38, 211),  // 09 Fuchsia
        Color.FromRgb(220, 38, 38)    // 10 Red
    };

    private readonly List<FurinaPlayerBiquadFilter> _bands = new();
    private readonly Stack<(List<FurinaPlayerBiquadFilter> Bands, double PreampDb)> _undoStack = new();
    private readonly Stack<(List<FurinaPlayerBiquadFilter> Bands, double PreampDb)> _redoStack = new();
    private readonly MixAssistantEngine _mixAssistant = new();

    private readonly List<(string Name, double[] Gains)> _builtinPresets = new()
    {
        ("平坦 (Flat)", new double[10]),
        ("耳机校正 - Moondrop / Parameter (哈曼目标)", new[] { 5.5, 4.8, 1.5, -0.5, 0.0, 0.5, 2.5, 4.0, 1.0, -2.0 }),
        ("耳机校正 - Sennheiser HD600 (弥散场优化)", new[] { 6.5, 4.0, 1.2, 0.0, 0.0, 0.0, 1.0, 1.5, -1.0, 2.0 }),
        ("耳机校正 - Sony WH-1000XM5 (下潜饱满)", new[] { 3.0, 2.0, -1.5, -2.5, 0.0, 1.0, 2.0, 3.0, 2.5, 1.5 }),
        ("哈曼目标曲线 Harman Target 2019", new[] { 6.0, 5.0, 2.5, 0.0, 0.0, 0.5, 3.0, 4.5, 1.0, -1.5 }),
        ("低频重低音增强 (Sub-Bass Boost +6dB)", new[] { 6.0, 5.0, 3.5, 1.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0 }),
        ("高频通透空气感 (High Air Brilliance)", new[] { 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.5, 2.0, 3.5, 5.0 }),
        ("暖声人声突出 (Warm Vocal Presence)", new[] { 0.0, 0.5, 1.5, 0.5, 0.0, 2.5, 3.0, 1.5, 0.0, 0.0 }),
        ("开阔立体声场 (Open Soundstage)", new[] { 2.0, 1.0, 0.0, -1.5, 0.0, 0.5, 2.0, 3.0, 4.0, 3.0 })
    };

    private bool _isUpdatingUi;
    private bool _isGraphicMode;
    private bool _isEqEnabled = true;
    private double _preampDb;
    private bool _snapToStandardFreq;
    private int _selectedScopeIndex;
    private bool _isAbOriginal;
    private bool _isLoudnessMatched;
    private bool _showApplyOfflineDspButton = true;
    private bool _showAnalyzeTrackButton = true;
    private string _applyOfflineDspButtonText = Loc.T("应用均衡器与DSP到音轨");

    // Mix Assistant state
    private MixAssistantProfile? _currentProfile;
    private MixAssistantSolution? _currentSolution;
    private bool _isLearning;
    private string _selectedTargetId = MixAssistantEngine.AutoGenreTargetId;
    private double _matchAmount01 = 0.75;
    private double _bassSculptDb;
    private double _trebleSculptDb;
    private bool _demaskMidMud = true;
    private MixAssistantIntensityMode _intensityMode = MixAssistantIntensityMode.Balanced;
    private HeadphoneCatalogDimension _hpCatalogDimension = HeadphoneCatalogDimension.Wearing200;
    private string? _selectedHpProductId;
    private HeadphoneWearingStyle _selectedWearingStyle = HeadphoneWearingStyle.Auto;
    private HeadphoneDriverType _selectedDriverType = HeadphoneDriverType.Auto;
    private HeadphoneTuningStyle _selectedTuningStyle = HeadphoneTuningStyle.Auto;
    private double _hpMatchStrength01 = 0.70;
    private OpraHeadphonePreset? _activeOpraPreset;
    private bool _isCalibrationEnabled;
    private double _calibrationPreampDb;
    private double _calibrationPeakBoostDb;

    // Mutable visual brushes updated dynamically on Liquid Glass (dark) / White Acrylic (light) switch
    private readonly SolidColorBrush CardSurfaceBrush = new(Color.FromArgb(145, 16, 24, 38));
    private readonly SolidColorBrush SubCardSurfaceBrush = new(Color.FromArgb(115, 12, 19, 30));
    private readonly SolidColorBrush RimBorderBrush = new(Color.FromArgb(65, 255, 255, 255));
    private readonly SolidColorBrush ToolBtnBg = new(Color.FromArgb(120, 24, 34, 52));
    private readonly SolidColorBrush PrimaryTextBrush = new(Color.FromRgb(248, 250, 252));
    private readonly SolidColorBrush SecondaryTextBrush = new(Color.FromRgb(226, 232, 240));
    private readonly SolidColorBrush MutedTextBrush = new(Color.FromRgb(148, 163, 184));
    private readonly SolidColorBrush IndigoAccentBrush = new(Color.FromRgb(79, 70, 229));
    private readonly SolidColorBrush _softIndigoBg = new(Color.FromArgb(85, 99, 102, 241));
    private readonly SolidColorBrush _softIndigoBorder = new(Color.FromArgb(200, 129, 140, 248));
    private readonly SolidColorBrush _softIndigoText = new(Color.FromRgb(199, 210, 254));
    private readonly SolidColorBrush _freqReadoutBrush = new(Color.FromRgb(56, 189, 248));
    private readonly SolidColorBrush _gainReadoutBrush = new(Color.FromRgb(251, 146, 60));
    private readonly SolidColorBrush _qReadoutBrush = new(Color.FromRgb(167, 139, 250));
    private readonly SolidColorBrush _amountReadoutBrush = new(Color.FromRgb(129, 140, 248));
    private readonly SolidColorBrush _trebleReadoutBrush = new(Color.FromRgb(192, 132, 252));

    // UI Elements
    private Grid _rootGrid = null!;
    private Border _modePillBorder = null!;
    private Button _btnModeParametric = null!;
    private Button _btnModeGraphic = null!;
    private ToggleSwitch _powerSwitch = null!;
    private ComboBox _presetCombo = null!;
    private Button _btnSpectrum = null!;
    private Button _btnUndo = null!;
    private Button _btnRedo = null!;
    private Button _btnResetTop = null!;
    private Button _btnZoomIn = null!;
    private TextBlock _tbScale = null!;
    private Button _btnZoomOut = null!;
    private Button _btnAutoScale = null!;

    private EditorParametricEqCurveControl _curveControl = null!;
    private StackPanel _parametricSection = null!;
    private StackPanel _graphicAssistantSection = null!;

    // Parametric Mode Controls
    private TextBlock _headroomStatusTb = null!;
    private TextBlock _beforeStateTb = null!;
    private TextBlock _afterStateTb = null!;
    private Button _btnAbTop = null!;
    private Button _btnLoudnessMatch = null!;
    private StackPanel _bandPillsStack = null!;

    private TextBlock _bandIndexBadgeTb = null!;
    private ComboBox _filterTypeCombo = null!;
    private CheckBox _bandEnableCb = null!;
    private Button _btnResetBand = null!;
    private Button _btnDeleteBand = null!;
    private Slider _freqSlider = null!;
    private TextBlock _freqValueTb = null!;
    private Slider _gainSlider = null!;
    private TextBlock _gainValueTb = null!;
    private Slider _qSlider = null!;
    private TextBlock _qValueTb = null!;
    private CheckBox _cbSnapFreq = null!;
    private readonly List<Button> _scopeButtons = new();
    private Slider _preampSlider = null!;
    private TextBlock _preampValueTb = null!;
    private TextBlock _compositeHintTb = null!;

    // Graphic + Mix Assistant Controls
    private readonly Slider[] _graphicSliders = new Slider[10];
    private readonly TextBlock[] _graphicGainLabels = new TextBlock[10];

    private Button _btnLearn = null!;
    private TextBlock _btnLearnTextTb = null!;
    private Button _btnAnalyzeTrack = null!;
    private ComboBox _targetCombo = null!;
    private ToggleSwitch _demaskSwitch = null!;
    private Slider _amountSlider = null!;
    private TextBlock _amountValueTb = null!;
    private Slider _bassSculptSlider = null!;
    private TextBlock _bassSculptValueTb = null!;
    private Slider _trebleSculptSlider = null!;
    private TextBlock _trebleSculptValueTb = null!;
    private ProgressBar _learnProgressBar = null!;
    private TextBlock _learnStatusTb = null!;
    private TextBlock _genreBadgeTb = null!;
    private ComboBox _intensityCombo = null!;
    private TextBlock _hpSyncBadgeTb = null!;
    private ComboBox _hpDimensionCombo = null!;
    private ComboBox _hpModelCombo = null!;
    private ComboBox _hpWearingCombo = null!;
    private ComboBox _hpDriverCombo = null!;
    private ComboBox _hpTuningCombo = null!;
    private Slider _hpMatchStrengthSlider = null!;
    private TextBlock _hpMatchStrengthTb = null!;
    private TextBlock _hpSafetyTelemetryTb = null!;
    private StackPanel _issuesStack = null!;
    private Button _btnApplyAssistant = null!;
    private Button _btnAssistantAb = null!;
    private Button _btnAssistantReset = null!;

    // Bottom Action Bar
    private Button _btnApplyOfflineDsp = null!;
    private TextBlock _btnApplyOfflineDspTb = null!;
    private TextBox _presetNameTb = null!;
    private Button _btnSavePreset = null!;

    public event Action<IReadOnlyList<FurinaPlayerBiquadFilter>>? BandsChanged;
    public event Action<int, FurinaPlayerBiquadFilter>? BandChanged;
    public event Action<double>? PreampChanged;
    public event Action<bool>? EnabledChanged;
    public event Action<bool>? MixAssistantLearnRequested;
    public event Action? MixAssistantAnalyzeAudioRequested;
    public event Action? ImportAutoEqRequested;
    public event Action? ApplyOfflineDspRequested;
    public event Action<bool>? AbCompareToggled;
    public event Action<bool>? LoudnessMatchToggled;
    public event Action<int>? ScopeChanged;
    public event Action<bool>? ModeChanged;
    public event Action<string, IReadOnlyList<FurinaPlayerBiquadFilter>, double>? SaveUserPresetRequested;

    public bool ShowApplyOfflineDspButton
    {
        get => _showApplyOfflineDspButton;
        set
        {
            _showApplyOfflineDspButton = value;
            if (_btnApplyOfflineDsp != null) _btnApplyOfflineDsp.IsVisible = value;
        }
    }

    public string ApplyOfflineDspButtonText
    {
        get => _applyOfflineDspButtonText;
        set
        {
            _applyOfflineDspButtonText = string.IsNullOrWhiteSpace(value) ? Loc.T("应用均衡器与DSP到音轨") : value;
            if (_btnApplyOfflineDspTb != null) _btnApplyOfflineDspTb.Text = _applyOfflineDspButtonText;
        }
    }

    public bool ShowAnalyzeTrackButton
    {
        get => _showAnalyzeTrackButton;
        set
        {
            _showAnalyzeTrackButton = value;
            if (_btnAnalyzeTrack != null) _btnAnalyzeTrack.IsVisible = value;
        }
    }

    public bool IsEqEnabled
    {
        get => _isEqEnabled;
        set
        {
            _isEqEnabled = value;
            _isUpdatingUi = true;
            try
            {
                if (_powerSwitch != null) _powerSwitch.IsChecked = value;
            }
            finally
            {
                _isUpdatingUi = false;
            }
        }
    }

    public double PreampDb
    {
        get => _preampDb;
        set
        {
            _preampDb = Math.Clamp(value, -18.0, 18.0);
            _isUpdatingUi = true;
            try
            {
                if (_preampSlider != null) _preampSlider.Value = Math.Clamp(_preampDb, -12.0, 12.0);
                if (_preampValueTb != null) _preampValueTb.Text = $"{_preampDb:+0.0;-0.0;0.0} dB";
                if (_curveControl != null) _curveControl.PreampDb = _preampDb;
                UpdateHeadroomStatusDisplay();
            }
            finally
            {
                _isUpdatingUi = false;
            }
        }
    }

    public IReadOnlyList<FurinaPlayerBiquadFilter> Bands => _bands;

    public int SelectedBandIndex
    {
        get => _curveControl?.SelectedBandIndex ?? 0;
        set => SelectBand(value);
    }

    public bool IsGraphicAssistantMode
    {
        get => _isGraphicMode;
        set => SetWorkbenchMode(value);
    }

    public MixAssistantEngine MixAssistant => _mixAssistant;
    public MixAssistantProfile? CurrentMixProfile => _currentProfile;
    public MixAssistantSolution? CurrentMixSolution => _currentSolution;

    public ParametricEqWorkbenchControl()
    {
        InitializeDefaultBands();
        BuildUi();
        SyncAllViewsFromBands(0);
        ApplyTheme(!ThemeService.IsLightTheme);
        UpdateUndoRedoButtonState();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ThemeService.ThemeChanged += OnThemeChanged;
        ApplyTheme(!ThemeService.IsLightTheme);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ThemeService.ThemeChanged -= OnThemeChanged;
    }

    private void OnThemeChanged(string _) => ApplyTheme(!ThemeService.IsLightTheme);

    private void ApplyTheme(bool isDark)
    {
        if (isDark)
        {
            CardSurfaceBrush.Color = Color.FromArgb(145, 16, 24, 38);
            SubCardSurfaceBrush.Color = Color.FromArgb(115, 12, 19, 30);
            RimBorderBrush.Color = Color.FromArgb(65, 255, 255, 255);
            ToolBtnBg.Color = Color.FromArgb(120, 24, 34, 52);
            PrimaryTextBrush.Color = Color.FromRgb(248, 250, 252);
            SecondaryTextBrush.Color = Color.FromRgb(226, 232, 240);
            MutedTextBrush.Color = Color.FromRgb(148, 163, 184);
            _softIndigoBg.Color = Color.FromArgb(85, 99, 102, 241);
            _softIndigoBorder.Color = Color.FromArgb(200, 129, 140, 248);
            _softIndigoText.Color = Color.FromRgb(199, 210, 254);
            _freqReadoutBrush.Color = Color.FromRgb(56, 189, 248);
            _gainReadoutBrush.Color = Color.FromRgb(251, 146, 60);
            _qReadoutBrush.Color = Color.FromRgb(167, 139, 250);
            _amountReadoutBrush.Color = Color.FromRgb(129, 140, 248);
            _trebleReadoutBrush.Color = Color.FromRgb(192, 132, 252);
        }
        else
        {
            CardSurfaceBrush.Color = Color.FromArgb(212, 255, 255, 255);
            SubCardSurfaceBrush.Color = Color.FromArgb(200, 248, 250, 252);
            RimBorderBrush.Color = Color.FromArgb(150, 191, 207, 226);
            ToolBtnBg.Color = Color.FromArgb(232, 255, 255, 255);
            PrimaryTextBrush.Color = Color.FromRgb(15, 23, 42);
            SecondaryTextBrush.Color = Color.FromRgb(51, 65, 85);
            MutedTextBrush.Color = Color.FromRgb(100, 116, 139);
            _softIndigoBg.Color = Color.FromArgb(245, 238, 242, 255);
            _softIndigoBorder.Color = Color.FromArgb(255, 199, 210, 254);
            _softIndigoText.Color = Color.FromRgb(67, 56, 202);
            _freqReadoutBrush.Color = Color.FromRgb(2, 132, 199);
            _gainReadoutBrush.Color = Color.FromRgb(234, 88, 12);
            _qReadoutBrush.Color = Color.FromRgb(124, 58, 237);
            _amountReadoutBrush.Color = Color.FromRgb(79, 70, 229);
            _trebleReadoutBrush.Color = Color.FromRgb(147, 51, 234);
        }

        RefreshModePillVisuals();
        RefreshScopeButtonVisuals();
        RefreshBandPills();
        RefreshMixAssistantButtonVisuals();
        UpdateSpectrumButtonVisuals();
        UpdateAbButtonVisuals();
    }

    public void SetBands(IEnumerable<FurinaPlayerBiquadFilter> bands, double preampDb = 0.0, bool enabled = true, int selectedIndex = 0)
    {
        _bands.Clear();
        if (bands != null)
        {
            foreach (var b in bands)
            {
                if (b == null) continue;
                var clone = new FurinaPlayerBiquadFilter
                {
                    FilterType = b.FilterType,
                    FrequencyHz = b.FrequencyHz,
                    GainDb = b.GainDb,
                    Q = b.Q,
                    Enabled = b.Enabled
                };
                clone.UpdateCoefficients(48000.0);
                _bands.Add(clone);
            }
        }
        if (_bands.Count == 0) InitializeDefaultBands();

        _preampDb = Math.Clamp(preampDb, -18.0, 18.0);
        _isEqEnabled = enabled;

        _isUpdatingUi = true;
        try
        {
            if (_powerSwitch != null) _powerSwitch.IsChecked = enabled;
            if (_preampSlider != null) _preampSlider.Value = Math.Clamp(_preampDb, -12.0, 12.0);
            if (_preampValueTb != null) _preampValueTb.Text = $"{_preampDb:+0.0;-0.0;0.0} dB";
            if (_curveControl != null) _curveControl.PreampDb = _preampDb;
        }
        finally
        {
            _isUpdatingUi = false;
        }

        SyncAllViewsFromBands(selectedIndex);
    }

    public double[] GetGraphic10BandGains()
    {
        double[] gains = new double[10];
        for (int i = 0; i < 10 && i < _bands.Count; i++)
        {
            gains[i] = _bands[i].Enabled ? Math.Clamp(_bands[i].GainDb, -12.0, 12.0) : 0.0;
        }
        return gains;
    }

    public void UpdateSpectrum(float[]? spectrumData)
    {
        _curveControl?.SetSpectrumData(spectrumData);
        if (_isLearning && spectrumData != null && spectrumData.Length > 0)
        {
            _mixAssistant.AccumulateSpectrum64(spectrumData);
            SetMixAssistantProgress(
                isLearning: true,
                progress01: _mixAssistant.LearningProgress01,
                statusText: Loc.F("正在学习音频频谱平衡... ({0} 帧)", _mixAssistant.LearnedFrames));
        }
    }

    public void SetMixAssistantProgress(bool isLearning, double progress01, string? statusText = null)
    {
        _isLearning = isLearning;
        double clamped = Math.Clamp(progress01, 0.0, 1.0);
        if (_learnProgressBar != null) _learnProgressBar.Value = clamped * 100.0;
        if (_learnStatusTb != null)
        {
            _learnStatusTb.Text = !string.IsNullOrWhiteSpace(statusText)
                ? statusText
                : (isLearning ? Loc.F("正在学习频谱 ({0:0}%)...", clamped * 100) : Loc.T("点击“学习监听”或“分析音轨”以诊断频响并生成平衡曲线"));
        }
        if (_btnLearnTextTb != null)
        {
            _btnLearnTextTb.Text = isLearning ? Loc.T("⏹ 完成学习") : Loc.T("🎧 学习监听 (Learn)");
        }
        RefreshMixAssistantButtonVisuals();
    }

    public void SetActiveHeadphoneCalibration(
        OpraHeadphonePreset? activePreset,
        bool isCalibrationEnabled,
        double calibrationPreampDb,
        double calibrationPeakBoostDb)
    {
        _activeOpraPreset = activePreset;
        _isCalibrationEnabled = isCalibrationEnabled;
        _calibrationPreampDb = calibrationPreampDb;
        _calibrationPeakBoostDb = calibrationPeakBoostDb;

        RefreshHeadphoneMatchBanner();
        if (_currentProfile != null && !_isUpdatingUi)
        {
            ResolveCurrentProfileLive();
        }
    }

    private MixAssistantHeadphoneContext BuildMixAssistantHeadphoneContext()
    {
        bool useActiveOpra = string.IsNullOrWhiteSpace(_selectedHpProductId) && _activeOpraPreset != null;
        return new MixAssistantHeadphoneContext(
            ProductIdOrName: string.IsNullOrWhiteSpace(_selectedHpProductId) ? _activeOpraPreset?.ProductId : _selectedHpProductId,
            ActiveOpraPreset: useActiveOpra ? _activeOpraPreset : null,
            IsOpraCalibrationActive: _isCalibrationEnabled,
            CalibrationPreampDb: _calibrationPreampDb,
            CalibrationPeakBoostDb: _calibrationPeakBoostDb,
            WearingStyle: _selectedWearingStyle,
            DriverType: _selectedDriverType,
            TuningStyle: _selectedTuningStyle,
            HeadphoneMatchStrength01: _hpMatchStrength01,
            IntensityMode: _intensityMode);
    }

    private void RefreshHeadphoneMatchBanner()
    {
        if (_hpSyncBadgeTb == null) return;

        LearnedHeadphoneProfile? explicitModel = !string.IsNullOrWhiteSpace(_selectedHpProductId)
            ? OpraHeadphoneKnowledgeBase.FindByProductOrPresetId(_selectedHpProductId)
            : null;
        LearnedHeadphoneProfile? activeProfile = explicitModel ?? (_activeOpraPreset != null
            ? OpraHeadphoneKnowledgeBase.InferFromOpraPreset(_activeOpraPreset)
            : null);

        if (_isCalibrationEnabled && activeProfile != null)
        {
            _hpSyncBadgeTb.Text = Loc.F("🎧 校正联动: {0} (防重复叠加以保护失真)", activeProfile.DisplayName);
        }
        else if (activeProfile != null)
        {
            _hpSyncBadgeTb.Text = Loc.F("🎧 匹配耳机: {0} (未开校正 · 已启用硬件补偿)", activeProfile.DisplayName);
        }
        else if (_selectedWearingStyle != HeadphoneWearingStyle.Auto
              || _selectedDriverType != HeadphoneDriverType.Auto
              || _selectedTuningStyle != HeadphoneTuningStyle.Auto)
        {
            _hpSyncBadgeTb.Text = $"🎧 {MixAssistantEngine.FormatWearingName(_selectedWearingStyle)} · {MixAssistantEngine.FormatDriverName(_selectedDriverType)} · {MixAssistantEngine.FormatTuningName(_selectedTuningStyle)}";
        }
        else
        {
            _hpSyncBadgeTb.Text = Loc.T("🎧 未指定型号 · 按下方佩戴/单元/调音属性智能适配");
        }
    }

    private void UpdateMixAssistantDiagnosticsUi(MixAssistantProfile? profile, MixAssistantSolution? solution)
    {
        if (_genreBadgeTb != null)
        {
            var genreInfo = profile?.GenreClassification;
            _genreBadgeTb.Text = genreInfo != null && (profile?.AnalyzedFrames ?? 0) > 0
                ? Loc.F("🎵 识别曲风: {0} ({1:0}%)", genreInfo.GenreDisplayName, genreInfo.Confidence01 * 100.0)
                : Loc.T("识别曲风: 等待分析...");
        }

        if (_hpSafetyTelemetryTb != null && solution != null)
        {
            _hpSafetyTelemetryTb.Text = Loc.F(
                "峰值 +{0:0.0} dB · 前级保护 {1:+0.0;-0.0;0.0} dB · 无失真余量 +{2:0.0} dB",
                solution.PeakBoostDb,
                solution.RecommendedPreampDb,
                Math.Max(0.0, solution.HeadroomSafetyMarginDb));
        }

        RefreshHeadphoneMatchBanner();
    }

    public void SetMixAssistantProfile(MixAssistantProfile? profile, bool autoApply = true)
    {
        _currentProfile = profile;
        if (profile == null)
        {
            SetMixAssistantProgress(false, 0.0, Loc.T("尚未学习音频频谱"));
            SetMixAssistantIssues(null);
            UpdateMixAssistantDiagnosticsUi(null, null);
            return;
        }

        _currentSolution = _mixAssistant.SolveEqCurve(
            profile,
            _selectedTargetId,
            _matchAmount01,
            _bassSculptDb,
            _trebleSculptDb,
            _demaskMidMud,
            BuildMixAssistantHeadphoneContext());

        SetMixAssistantIssues(_currentSolution.DetectedIssues);
        UpdateMixAssistantDiagnosticsUi(profile, _currentSolution);
        string displayTarget = string.IsNullOrWhiteSpace(_currentSolution.EffectiveTargetName)
            ? _currentSolution.TargetName
            : _currentSolution.EffectiveTargetName;
        SetMixAssistantProgress(
            isLearning: false,
            progress01: 1.0,
            statusText: Loc.F("已完成分析 · {0} · 推荐前级 {1:+0.0;-0.0;0.0} dB", Loc.T(displayTarget), _currentSolution.RecommendedPreampDb));

        if (autoApply)
        {
            ApplyMixAssistantSolution(_currentSolution);
        }
    }

    public void ApplyMixAssistantSolution(MixAssistantSolution solution)
    {
        if (solution == null) return;
        _currentSolution = solution;
        SetMixAssistantIssues(solution.DetectedIssues);
        PushUndoSnapshot();

        while (_bands.Count < 10)
        {
            _bands.Add(new FurinaPlayerBiquadFilter
            {
                FilterType = FurinaPlayerFilterType.Peaking,
                FrequencyHz = MixAssistantEngine.GraphicFrequencies[_bands.Count],
                GainDb = 0.0,
                Q = 1.414,
                Enabled = true
            });
        }

        for (int i = 0; i < 10; i++)
        {
            FurinaPlayerBiquadFilter targetBand = _bands[i];
            if (solution.Filters != null && i < solution.Filters.Length)
            {
                FurinaPlayerBiquadFilter solved = solution.Filters[i];
                targetBand.FilterType = solved.FilterType;
                targetBand.FrequencyHz = solved.FrequencyHz;
                targetBand.GainDb = solved.GainDb;
                targetBand.Q = solved.Q;
                targetBand.Enabled = solved.Enabled;
            }
            else if (solution.BandOffsetsDb != null && i < solution.BandOffsetsDb.Length)
            {
                targetBand.FrequencyHz = MixAssistantEngine.GraphicFrequencies[i];
                targetBand.GainDb = solution.BandOffsetsDb[i];
                targetBand.Enabled = true;
            }
            targetBand.UpdateCoefficients(48000.0);
        }

        PreampDb = solution.RecommendedPreampDb;
        SyncAllViewsFromBands(_curveControl?.SelectedBandIndex ?? 0);
        NotifyAllBandsChanged();
        PreampChanged?.Invoke(_preampDb);
    }

    public void SetMixAssistantIssues(IEnumerable<string>? issues)
    {
        if (_issuesStack == null) return;
        _issuesStack.Children.Clear();

        bool hasAny = false;
        if (issues != null)
        {
            foreach (string issue in issues)
            {
                if (string.IsNullOrWhiteSpace(issue)) continue;
                hasAny = true;
                bool isHealthy = issue.Contains("均衡", StringComparison.Ordinal)
                    || issue.Contains("协同", StringComparison.Ordinal)
                    || issue.Contains("适配", StringComparison.Ordinal)
                    || issue.Contains("Synced", StringComparison.Ordinal)
                    || issue.Contains("Matched", StringComparison.Ordinal);

                bool isDark = !ThemeService.IsLightTheme;
                Color badgeBg = isHealthy
                    ? (isDark ? Color.FromArgb(65, 22, 163, 74) : Color.FromArgb(225, 220, 252, 231))
                    : (isDark ? Color.FromArgb(65, 245, 158, 11) : Color.FromArgb(235, 254, 243, 199));
                Color badgeFg = isHealthy
                    ? (isDark ? Color.FromRgb(134, 239, 172) : Color.FromRgb(21, 128, 61))
                    : (isDark ? Color.FromRgb(253, 224, 71) : Color.FromRgb(180, 83, 9));

                _issuesStack.Children.Add(new Border
                {
                    Background = new SolidColorBrush(badgeBg),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(140, badgeFg.R, badgeFg.G, badgeFg.B)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(8, 3, 8, 3),
                    Child = new TextBlock
                    {
                        Text = isHealthy ? $"✓ {Loc.T(issue)}" : $"⚠ {Loc.T(issue)}",
                        FontSize = 11,
                        FontWeight = FontWeight.SemiBold,
                        Foreground = new SolidColorBrush(badgeFg)
                    }
                });
            }
        }

        if (!hasAny)
        {
            _issuesStack.Children.Add(new TextBlock
            {
                Text = Loc.T("等待频谱学习后显示声学诊断标签..."),
                FontSize = 11,
                Foreground = MutedTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            });
        }
    }

    public void ResetToFlat()
    {
        PushUndoSnapshot();
        for (int i = 0; i < _bands.Count; i++)
        {
            var b = _bands[i];
            if (i < MixAssistantEngine.GraphicFrequencies.Length)
            {
                b.FrequencyHz = MixAssistantEngine.GraphicFrequencies[i];
                b.FilterType = i == 0
                    ? FurinaPlayerFilterType.LowShelf
                    : (i == MixAssistantEngine.GraphicFrequencies.Length - 1 ? FurinaPlayerFilterType.HighShelf : FurinaPlayerFilterType.Peaking);
            }
            b.GainDb = 0.0;
            b.Q = 1.414;
            b.Enabled = true;
            b.UpdateCoefficients(48000.0);
        }

        PreampDb = 0.0;
        _isUpdatingUi = true;
        try
        {
            if (_presetCombo != null) _presetCombo.SelectedIndex = 0;
        }
        finally
        {
            _isUpdatingUi = false;
        }

        SyncAllViewsFromBands(_curveControl?.SelectedBandIndex ?? 0);
        NotifyAllBandsChanged();
        PreampChanged?.Invoke(0.0);
    }

    private void InitializeDefaultBands()
    {
        _bands.Clear();
        double[] freqs = MixAssistantEngine.GraphicFrequencies;
        for (int i = 0; i < freqs.Length; i++)
        {
            var f = new FurinaPlayerBiquadFilter
            {
                FilterType = i == 0
                    ? FurinaPlayerFilterType.LowShelf
                    : (i == freqs.Length - 1 ? FurinaPlayerFilterType.HighShelf : FurinaPlayerFilterType.Peaking),
                FrequencyHz = freqs[i],
                GainDb = 0.0,
                Q = 1.414,
                Enabled = true
            };
            f.UpdateCoefficients(48000.0);
            _bands.Add(f);
        }
    }

    private void BuildUi()
    {
        _rootGrid = new Grid { Margin = new Thickness(6, 4, 6, 4) };
        _rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1.0, GridUnitType.Star) });

        BuildTopBar();
        var bodySv = BuildBodyScrollViewer();
        Grid.SetRow(bodySv, 1);
        _rootGrid.Children.Add(bodySv);

        Content = _rootGrid;
    }

    private void BuildTopBar()
    {
        var topBar = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        topBar.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        topBar.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Row 0: Title + Power | Mode Pill Switcher
        var row0 = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        row0.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row0.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
        row0.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var leftSp = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center
        };
        leftSp.Children.Add(new TextBlock
        {
            Text = Loc.T("参数 EQ"),
            FontSize = 18,
            FontWeight = FontWeight.Bold,
            Foreground = PrimaryTextBrush,
            VerticalAlignment = VerticalAlignment.Center
        });

        _powerSwitch = new ToggleSwitch
        {
            IsChecked = _isEqEnabled,
            OnContent = string.Empty,
            OffContent = string.Empty,
            MinWidth = 0,
            VerticalAlignment = VerticalAlignment.Center
        };
        _powerSwitch.IsCheckedChanged += (_, _) =>
        {
            if (_isUpdatingUi) return;
            _isEqEnabled = _powerSwitch.IsChecked == true;
            EnabledChanged?.Invoke(_isEqEnabled);
        };
        leftSp.Children.Add(_powerSwitch);
        Grid.SetColumn(leftSp, 0);
        row0.Children.Add(leftSp);

        _modePillBorder = new Border
        {
            Background = SubCardSurfaceBrush,
            BorderBrush = RimBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(3),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        var modeSp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3 };
        _btnModeParametric = new Button
        {
            Content = Loc.T("参数 EQ (Parametric)"),
            Padding = new Thickness(12, 4, 12, 4),
            CornerRadius = new CornerRadius(11),
            FontSize = 11.5,
            BorderThickness = new Thickness(0)
        };
        _btnModeParametric.Click += (_, _) => SetWorkbenchMode(false);

        _btnModeGraphic = new Button
        {
            Content = Loc.T("图形均衡 & Mix Assistant"),
            Padding = new Thickness(12, 4, 12, 4),
            CornerRadius = new CornerRadius(11),
            FontSize = 11.5,
            BorderThickness = new Thickness(0)
        };
        _btnModeGraphic.Click += (_, _) => SetWorkbenchMode(true);

        modeSp.Children.Add(_btnModeParametric);
        modeSp.Children.Add(_btnModeGraphic);
        _modePillBorder.Child = modeSp;
        Grid.SetColumn(_modePillBorder, 2);
        row0.Children.Add(_modePillBorder);

        Grid.SetRow(row0, 0);
        topBar.Children.Add(row0);

        // Row 1: Preset Combo + Spectrum Toggle + Undo/Redo/Reset + dB Zoom
        var toolsSp = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center
        };

        _presetCombo = new ComboBox
        {
            MinWidth = 175,
            MaxWidth = 235,
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            FontSize = 11.5
        };
        foreach (var preset in _builtinPresets)
        {
            _presetCombo.Items.Add(new ComboBoxItem { Content = Loc.T(preset.Name) });
        }
        _presetCombo.SelectedIndex = 0;
        _presetCombo.SelectionChanged += OnPresetComboSelectionChanged;
        toolsSp.Children.Add(_presetCombo);

        _btnSpectrum = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 5,
                Children =
                {
                    new FluentIcon { Kind = FluentIconKind.Dynamics, IconSize = 13 },
                    new TextBlock { Text = Loc.T("频谱"), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center }
                }
            },
            Padding = new Thickness(10, 4, 10, 4),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1)
        };
        _btnSpectrum.Click += (_, _) =>
        {
            _curveControl.ShowSpectrum = !_curveControl.ShowSpectrum;
            UpdateSpectrumButtonVisuals();
        };
        toolsSp.Children.Add(_btnSpectrum);

        _btnUndo = CreateGlassToolButton("↶", new Thickness(9, 4, 9, 4));
        _btnUndo.Click += (_, _) => Undo();
        ToolTip.SetTip(_btnUndo, Loc.T("撤销 (Undo)"));
        toolsSp.Children.Add(_btnUndo);

        _btnRedo = CreateGlassToolButton("↷", new Thickness(9, 4, 9, 4));
        _btnRedo.Click += (_, _) => Redo();
        ToolTip.SetTip(_btnRedo, Loc.T("重做 (Redo)"));
        toolsSp.Children.Add(_btnRedo);

        _btnResetTop = CreateGlassToolButton("↻", new Thickness(9, 4, 9, 4));
        _btnResetTop.Click += (_, _) => ResetToFlat();
        ToolTip.SetTip(_btnResetTop, Loc.T("重置 EQ 为平坦"));
        toolsSp.Children.Add(_btnResetTop);

        var scaleSp = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center
        };
        _btnZoomIn = CreateGlassToolButton("+", new Thickness(8, 3, 8, 3));
        _btnZoomIn.Click += (_, _) =>
        {
            if (_curveControl.DbRange > 6.0)
            {
                _curveControl.DbRange -= 6.0;
                _tbScale.Text = $"±{_curveControl.DbRange:F0} dB";
            }
        };
        _tbScale = new TextBlock
        {
            Text = "±12 dB",
            FontSize = 11.5,
            FontWeight = FontWeight.SemiBold,
            Foreground = PrimaryTextBrush,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(2, 0, 2, 0)
        };
        _btnZoomOut = CreateGlassToolButton("-", new Thickness(8, 3, 8, 3));
        _btnZoomOut.Click += (_, _) =>
        {
            if (_curveControl.DbRange < 30.0)
            {
                _curveControl.DbRange += 6.0;
                _tbScale.Text = $"±{_curveControl.DbRange:F0} dB";
            }
        };
        _btnAutoScale = CreateGlassToolButton(Loc.T("自动"), new Thickness(9, 3, 9, 3));
        _btnAutoScale.Click += (_, _) => AutoFitCurveScale();

        scaleSp.Children.Add(_btnZoomIn);
        scaleSp.Children.Add(_tbScale);
        scaleSp.Children.Add(_btnZoomOut);
        scaleSp.Children.Add(_btnAutoScale);
        toolsSp.Children.Add(scaleSp);

        Grid.SetRow(toolsSp, 1);
        topBar.Children.Add(toolsSp);

        Grid.SetRow(topBar, 0);
        _rootGrid.Children.Add(topBar);
    }

    private ScrollViewer BuildBodyScrollViewer()
    {
        var sv = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };

        var bodyStack = new StackPanel { Spacing = 8 };

        _curveControl = new EditorParametricEqCurveControl
        {
            Height = 315,
            MinHeight = 270,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        _curveControl.BandSelected += idx => SelectBand(idx);
        _curveControl.BandChanged += OnCurveNodeMoved;

        var curveCard = new Border
        {
            Background = CardSurfaceBrush,
            BorderBrush = RimBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(2),
            ClipToBounds = true,
            Child = _curveControl
        };
        bodyStack.Children.Add(curveCard);

        _parametricSection = new StackPanel { Spacing = 8 };
        _parametricSection.Children.Add(BuildBandCarouselCard());
        _parametricSection.Children.Add(BuildBandInspectorCard());
        bodyStack.Children.Add(_parametricSection);

        _graphicAssistantSection = new StackPanel
        {
            Spacing = 8,
            IsVisible = false
        };
        _graphicAssistantSection.Children.Add(BuildMixAssistantCard());
        _graphicAssistantSection.Children.Add(BuildGraphicFadersCard());
        bodyStack.Children.Add(_graphicAssistantSection);

        bodyStack.Children.Add(BuildBottomToolbar());

        sv.Content = bodyStack;
        return sv;
    }

    private Border BuildBandCarouselCard()
    {
        var card = new Border
        {
            Background = CardSurfaceBrush,
            BorderBrush = RimBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14, 10, 14, 10)
        };

        var stack = new StackPanel { Spacing = 8 };

        var statusRow = new Grid();
        statusRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
        statusRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var statusLeft = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, VerticalAlignment = VerticalAlignment.Center };
        _headroomStatusTb = new TextBlock
        {
            Text = Loc.T("● 安全余量 +0.0 dB"),
            FontSize = 11.5,
            FontWeight = FontWeight.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153))
        };
        _beforeStateTb = new TextBlock { Text = Loc.T("前级 0.0 dB"), FontSize = 11.5, Foreground = MutedTextBrush };
        _afterStateTb = new TextBlock { Text = Loc.T("当前对比: B (EQ 处理后)"), FontSize = 11.5, Foreground = MutedTextBrush };
        statusLeft.Children.Add(_headroomStatusTb);
        statusLeft.Children.Add(_beforeStateTb);
        statusLeft.Children.Add(_afterStateTb);
        Grid.SetColumn(statusLeft, 0);
        statusRow.Children.Add(statusLeft);

        var compareRight = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        _btnAbTop = CreateGlassToolButton(Loc.T("⇄ A/B 对比"), new Thickness(10, 4, 10, 4));
        _btnAbTop.Click += (_, _) => ToggleAbCompare();
        _btnLoudnessMatch = CreateGlassToolButton(Loc.T("实时等响对比"), new Thickness(10, 4, 10, 4));
        _btnLoudnessMatch.Click += (_, _) =>
        {
            _isLoudnessMatched = !_isLoudnessMatched;
            LoudnessMatchToggled?.Invoke(_isLoudnessMatched);
            UpdateAbButtonVisuals();
        };
        compareRight.Children.Add(_btnAbTop);
        compareRight.Children.Add(_btnLoudnessMatch);
        Grid.SetColumn(compareRight, 1);
        statusRow.Children.Add(compareRight);

        stack.Children.Add(statusRow);

        var pillsSv = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        _bandPillsStack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        pillsSv.Content = _bandPillsStack;
        stack.Children.Add(pillsSv);

        card.Child = stack;
        return card;
    }

    private Border BuildBandInspectorCard()
    {
        var card = new Border
        {
            Background = CardSurfaceBrush,
            BorderBrush = RimBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(16, 12, 16, 12)
        };

        var stack = new StackPanel { Spacing = 10 };

        // Row 1: Badge + FilterType + Enable + Reset + Zero
        var row1 = new Grid();
        row1.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row1.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
        row1.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _bandIndexBadgeTb = new TextBlock
        {
            Text = "01",
            FontSize = 12.5,
            FontWeight = FontWeight.Bold,
            Foreground = _softIndigoText,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        var badgeBorder = new Border
        {
            Background = _softIndigoBg,
            BorderBrush = _softIndigoBorder,
            BorderThickness = new Thickness(1.2),
            CornerRadius = new CornerRadius(15),
            Width = 30,
            Height = 30,
            Margin = new Thickness(0, 0, 10, 0),
            Child = _bandIndexBadgeTb
        };
        Grid.SetColumn(badgeBorder, 0);
        row1.Children.Add(badgeBorder);

        _filterTypeCombo = new ComboBox
        {
            MinWidth = 156,
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            FontSize = 11.5
        };
        string[] typeNames =
        {
            Loc.T("峰值 (Peaking)"),
            Loc.T("低架 (Low Shelf)"),
            Loc.T("高架 (High Shelf)"),
            Loc.T("低通 (Low Pass)"),
            Loc.T("高通 (High Pass)"),
            Loc.T("带通 (Band Pass)"),
            Loc.T("陷波 (Notch)")
        };
        foreach (string t in typeNames) _filterTypeCombo.Items.Add(new ComboBoxItem { Content = t });
        _filterTypeCombo.SelectedIndex = 0;
        _filterTypeCombo.SelectionChanged += OnInspectorFilterTypeChanged;
        Grid.SetColumn(_filterTypeCombo, 1);
        row1.Children.Add(_filterTypeCombo);

        var row1Right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
        _bandEnableCb = new CheckBox
        {
            Content = Loc.T("启用此段"),
            IsChecked = true,
            FontSize = 12,
            Foreground = PrimaryTextBrush
        };
        _bandEnableCb.IsCheckedChanged += (_, _) => OnInspectorBandEnabledChanged(_bandEnableCb.IsChecked == true);
        row1Right.Children.Add(_bandEnableCb);

        _btnResetBand = CreateGlassToolButton("↻ " + Loc.T("重置此段"), new Thickness(10, 4, 10, 4));
        _btnResetBand.Click += (_, _) => ResetCurrentBand();
        row1Right.Children.Add(_btnResetBand);

        _btnDeleteBand = new Button
        {
            Content = new FluentIcon { Kind = FluentIconKind.Delete, IconSize = 13 },
            Padding = new Thickness(8, 5, 8, 5),
            CornerRadius = new CornerRadius(6),
            Background = new SolidColorBrush(Color.FromArgb(45, 239, 68, 68)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(165, 239, 68, 68)),
            BorderThickness = new Thickness(1)
        };
        ToolTip.SetTip(_btnDeleteBand, Loc.T("增益归零（或移除新增频段）"));
        _btnDeleteBand.Click += (_, _) => ZeroOrDeleteCurrentBand();
        row1Right.Children.Add(_btnDeleteBand);

        Grid.SetColumn(row1Right, 3);
        row1.Children.Add(row1Right);
        stack.Children.Add(row1);

        // Row 2: Freq / Gain / Q Sliders
        var slidersGrid = new Grid();
        slidersGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
        slidersGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
        slidersGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });

        // Frequency
        var freqCol = new StackPanel { Spacing = 2, Margin = new Thickness(0, 0, 12, 0) };
        var freqHead = new Grid();
        freqHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
        freqHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        freqHead.Children.Add(new TextBlock { Text = Loc.T("频率 Frequency"), FontSize = 11.5, FontWeight = FontWeight.Medium, Foreground = SecondaryTextBrush });
        _freqValueTb = new TextBlock
        {
            Text = "31 Hz",
            FontSize = 13,
            FontWeight = FontWeight.Bold,
            Foreground = _freqReadoutBrush
        };
        Grid.SetColumn(_freqValueTb, 1);
        freqHead.Children.Add(_freqValueTb);
        freqCol.Children.Add(freqHead);
        _freqSlider = new Slider { Minimum = 0, Maximum = 1000, TickFrequency = 1, IsSnapToTickEnabled = true, Value = 500 };
        _freqSlider.ValueChanged += OnInspectorFreqSliderChanged;
        freqCol.Children.Add(_freqSlider);
        Grid.SetColumn(freqCol, 0);
        slidersGrid.Children.Add(freqCol);

        // Gain
        var gainCol = new StackPanel { Spacing = 2, Margin = new Thickness(6, 0, 6, 0) };
        var gainHead = new Grid();
        gainHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
        gainHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        gainHead.Children.Add(new TextBlock { Text = Loc.T("增益 Gain"), FontSize = 11.5, FontWeight = FontWeight.Medium, Foreground = SecondaryTextBrush });
        _gainValueTb = new TextBlock
        {
            Text = "0.0 dB",
            FontSize = 13,
            FontWeight = FontWeight.Bold,
            Foreground = _gainReadoutBrush
        };
        Grid.SetColumn(_gainValueTb, 1);
        gainHead.Children.Add(_gainValueTb);
        gainCol.Children.Add(gainHead);
        _gainSlider = new Slider { Minimum = -18.0, Maximum = 18.0, TickFrequency = 0.1, IsSnapToTickEnabled = true, Value = 0.0 };
        _gainSlider.ValueChanged += OnInspectorGainSliderChanged;
        gainCol.Children.Add(_gainSlider);
        Grid.SetColumn(gainCol, 1);
        slidersGrid.Children.Add(gainCol);

        // Q
        var qCol = new StackPanel { Spacing = 2, Margin = new Thickness(12, 0, 0, 0) };
        var qHead = new Grid();
        qHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
        qHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        qHead.Children.Add(new TextBlock { Text = Loc.T("品质因数 Q"), FontSize = 11.5, FontWeight = FontWeight.Medium, Foreground = SecondaryTextBrush });
        _qValueTb = new TextBlock
        {
            Text = "1.41",
            FontSize = 13,
            FontWeight = FontWeight.Bold,
            Foreground = _qReadoutBrush
        };
        Grid.SetColumn(_qValueTb, 1);
        qHead.Children.Add(_qValueTb);
        qCol.Children.Add(qHead);
        _qSlider = new Slider { Minimum = 0.1, Maximum = 10.0, TickFrequency = 0.05, IsSnapToTickEnabled = true, Value = 1.41 };
        _qSlider.ValueChanged += OnInspectorQSliderChanged;
        qCol.Children.Add(_qSlider);

        var qTagsSp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, HorizontalAlignment = HorizontalAlignment.Right };
        void AddQTag(string label, double qVal)
        {
            var b = CreateGlassToolButton(label, new Thickness(7, 2, 7, 2));
            b.FontSize = 10;
            b.CornerRadius = new CornerRadius(4);
            b.Click += (_, _) => _qSlider.Value = qVal;
            qTagsSp.Children.Add(b);
        }
        AddQTag(Loc.T("宽 (0.5)"), 0.5);
        AddQTag(Loc.T("标准 (1.4)"), 1.41);
        AddQTag(Loc.T("窄 (3.0)"), 3.0);
        qCol.Children.Add(qTagsSp);

        Grid.SetColumn(qCol, 2);
        slidersGrid.Children.Add(qCol);
        stack.Children.Add(slidersGrid);

        // Row 3: Snap, Scope, Preamp
        var row3 = new Grid();
        row3.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row3.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });

        var scopeSp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
        _cbSnapFreq = new CheckBox
        {
            Content = Loc.T("吸附到标准频点"),
            FontSize = 11.5,
            IsChecked = false,
            Foreground = SecondaryTextBrush
        };
        _cbSnapFreq.IsCheckedChanged += (_, _) => _snapToStandardFreq = _cbSnapFreq.IsChecked == true;
        scopeSp.Children.Add(_cbSnapFreq);

        var scopeBorder = new Border
        {
            Background = SubCardSurfaceBrush,
            BorderBrush = RimBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(6, 3, 6, 3)
        };
        var scopeInner = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        scopeInner.Children.Add(new TextBlock
        {
            Text = Loc.T("作用域:"),
            FontSize = 11,
            Foreground = MutedTextBrush,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 4, 0)
        });
        string[] scopeLabels = { Loc.T("立体声"), Loc.T("左"), Loc.T("右"), Loc.T("中 (M)"), Loc.T("侧 (S)") };
        for (int i = 0; i < scopeLabels.Length; i++)
        {
            int idx = i;
            var btn = new Button
            {
                Content = scopeLabels[i],
                Padding = new Thickness(8, 2, 8, 2),
                FontSize = 11,
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(1)
            };
            btn.Click += (_, _) =>
            {
                _selectedScopeIndex = idx;
                RefreshScopeButtonVisuals();
                ScopeChanged?.Invoke(idx);
            };
            _scopeButtons.Add(btn);
            scopeInner.Children.Add(btn);
        }
        scopeBorder.Child = scopeInner;
        scopeSp.Children.Add(scopeBorder);
        Grid.SetColumn(scopeSp, 0);
        row3.Children.Add(scopeSp);

        var preampSp = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        preampSp.Children.Add(new TextBlock
        {
            Text = Loc.T("EQ 前级增益:"),
            FontSize = 11.5,
            FontWeight = FontWeight.Medium,
            Foreground = SecondaryTextBrush,
            VerticalAlignment = VerticalAlignment.Center
        });
        _preampSlider = new Slider
        {
            Minimum = -12.0,
            Maximum = 12.0,
            TickFrequency = 0.5,
            IsSnapToTickEnabled = true,
            Value = _preampDb,
            Width = 130,
            VerticalAlignment = VerticalAlignment.Center
        };
        _preampSlider.ValueChanged += OnPreampSliderChanged;
        preampSp.Children.Add(_preampSlider);

        _preampValueTb = new TextBlock
        {
            Text = "0.0 dB",
            FontSize = 11.5,
            FontWeight = FontWeight.Bold,
            Foreground = PrimaryTextBrush,
            Width = 54,
            VerticalAlignment = VerticalAlignment.Center
        };
        preampSp.Children.Add(_preampValueTb);

        _compositeHintTb = new TextBlock
        {
            Text = Loc.T("合成峰值 0.0 dB"),
            FontSize = 11,
            Foreground = MutedTextBrush,
            VerticalAlignment = VerticalAlignment.Center
        };
        preampSp.Children.Add(_compositeHintTb);

        Grid.SetColumn(preampSp, 1);
        row3.Children.Add(preampSp);
        stack.Children.Add(row3);

        card.Child = stack;
        return card;
    }

    private Border BuildGraphicFadersCard()
    {
        var card = new Border
        {
            Background = CardSurfaceBrush,
            BorderBrush = RimBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(16, 12, 16, 12)
        };

        var rootStack = new StackPanel { Spacing = 10 };

        var headerGrid = new Grid();
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleSp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
        titleSp.Children.Add(new TextBlock
        {
            Text = Loc.T("10 段图形均衡推子 (Graphic EQ)"),
            FontSize = 13.5,
            FontWeight = FontWeight.Bold,
            Foreground = PrimaryTextBrush,
            VerticalAlignment = VerticalAlignment.Center
        });
        titleSp.Children.Add(new TextBlock
        {
            Text = Loc.T("与上方参数 EQ 曲线双向实时同步"),
            FontSize = 11,
            Foreground = MutedTextBrush,
            VerticalAlignment = VerticalAlignment.Center
        });
        Grid.SetColumn(titleSp, 0);
        headerGrid.Children.Add(titleSp);

        var btnZeroFaders = CreateGlassToolButton(Loc.T("推子归零"), new Thickness(10, 4, 10, 4));
        btnZeroFaders.Click += (_, _) => ResetToFlat();
        Grid.SetColumn(btnZeroFaders, 1);
        headerGrid.Children.Add(btnZeroFaders);

        rootStack.Children.Add(headerGrid);

        var fadersGrid = new Grid();
        for (int i = 0; i < 10; i++)
        {
            fadersGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
            int bandIndex = i;

            var colStack = new StackPanel { Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center };

            var gainTb = new TextBlock
            {
                Text = "0.0",
                FontSize = 11,
                FontWeight = FontWeight.SemiBold,
                Foreground = PrimaryTextBrush,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _graphicGainLabels[i] = gainTb;

            var slider = new Slider
            {
                Orientation = Orientation.Vertical,
                Minimum = -12.0,
                Maximum = 12.0,
                TickFrequency = 0.1,
                IsSnapToTickEnabled = true,
                SmallChange = 0.5,
                LargeChange = 2.0,
                Height = 148,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            slider.ValueChanged += (_, e) => OnGraphicFaderChanged(bandIndex, e.NewValue);
            _graphicSliders[i] = slider;

            var dot = new Border
            {
                Width = 8,
                Height = 8,
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(BandColors[i % BandColors.Length]),
                HorizontalAlignment = HorizontalAlignment.Center
            };

            double hz = MixAssistantEngine.GraphicFrequencies[i];
            string freqStr = hz >= 1000.0 ? $"{hz / 1000.0:0.#}k" : (hz < 100.0 ? $"{hz:0.#}" : $"{hz:0}");
            var freqTb = new TextBlock
            {
                Text = freqStr,
                FontSize = 11,
                FontWeight = FontWeight.Medium,
                Foreground = SecondaryTextBrush,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            colStack.Children.Add(gainTb);
            colStack.Children.Add(slider);
            colStack.Children.Add(dot);
            colStack.Children.Add(freqTb);

            Grid.SetColumn(colStack, i);
            fadersGrid.Children.Add(colStack);
        }

        rootStack.Children.Add(fadersGrid);
        card.Child = rootStack;
        return card;
    }

    private Border BuildMixAssistantCard()
    {
        var card = new Border
        {
            Background = CardSurfaceBrush,
            BorderBrush = RimBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(16, 12, 16, 12)
        };

        var stack = new StackPanel { Spacing = 10 };

        // Header Row
        var headerGrid = new Grid();
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var headerLeft = new StackPanel { Spacing = 2 };
        headerLeft.Children.Add(new TextBlock
        {
            Text = Loc.T("Mix Assistant 智能混音平衡助手"),
            FontSize = 14.5,
            FontWeight = FontWeight.Bold,
            Foreground = PrimaryTextBrush
        });
        headerLeft.Children.Add(new TextBlock
        {
            Text = Loc.T("源自 Neutron Pro Tonal Balance 感知学习 · De-Masking 防掩蔽 · Sculptor 音色塑形"),
            FontSize = 11,
            Foreground = MutedTextBrush
        });
        Grid.SetColumn(headerLeft, 0);
        headerGrid.Children.Add(headerLeft);

        var statusRight = new StackPanel { Spacing = 4, Width = 260, VerticalAlignment = VerticalAlignment.Center };
        _learnStatusTb = new TextBlock
        {
            Text = Loc.T("点击“学习监听”或“分析音轨”诊断频谱平衡"),
            FontSize = 11,
            Foreground = SecondaryTextBrush,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        _learnProgressBar = new ProgressBar { Minimum = 0, Maximum = 100, Value = 0, Height = 5 };
        statusRight.Children.Add(_learnStatusTb);
        statusRight.Children.Add(_learnProgressBar);
        Grid.SetColumn(statusRight, 1);
        headerGrid.Children.Add(statusRight);
        stack.Children.Add(headerGrid);

        // Row 1: Learn / Analyze / Target / De-Mask
        var controlsRow = new Grid();
        controlsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        controlsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        controlsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
        controlsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _btnLearnTextTb = new TextBlock
        {
            Text = Loc.T("🎧 学习监听 (Learn)"),
            FontSize = 11.5,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _btnLearn = new Button
        {
            Content = _btnLearnTextTb,
            Padding = new Thickness(12, 5, 12, 5),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 8, 0)
        };
        _btnLearn.Click += OnLearnButtonClick;
        Grid.SetColumn(_btnLearn, 0);
        controlsRow.Children.Add(_btnLearn);

        _btnAnalyzeTrack = CreateGlassToolButton(Loc.T("🔍 分析音轨 (Analyze)"), new Thickness(12, 5, 12, 5));
        _btnAnalyzeTrack.Margin = new Thickness(0, 0, 10, 0);
        _btnAnalyzeTrack.Click += (_, _) => MixAssistantAnalyzeAudioRequested?.Invoke();
        _btnAnalyzeTrack.IsVisible = _showAnalyzeTrackButton;
        Grid.SetColumn(_btnAnalyzeTrack, 1);
        controlsRow.Children.Add(_btnAnalyzeTrack);

        var targetSp = new Grid { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 0, 10, 0) };
        targetSp.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        targetSp.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
        var targetLabelTb = new TextBlock
        {
            Text = Loc.T("目标风格:"),
            FontSize = 11.5,
            FontWeight = FontWeight.Medium,
            Foreground = SecondaryTextBrush,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0)
        };
        Grid.SetColumn(targetLabelTb, 0);
        targetSp.Children.Add(targetLabelTb);

        _targetCombo = new ComboBox
        {
            MinWidth = 150,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            FontSize = 11.5
        };
        foreach (var t in MixAssistantEngine.Targets)
        {
            _targetCombo.Items.Add(new ComboBoxItem { Content = t.DisplayName, Tag = t.Id });
        }
        _targetCombo.SelectedIndex = 0;
        _targetCombo.SelectionChanged += (_, _) =>
        {
            if (_isUpdatingUi) return;
            if (_targetCombo.SelectedItem is ComboBoxItem item && item.Tag is string id)
            {
                _selectedTargetId = id;
                ResolveCurrentProfileLive();
            }
        };
        Grid.SetColumn(_targetCombo, 1);
        targetSp.Children.Add(_targetCombo);
        Grid.SetColumn(targetSp, 2);
        controlsRow.Children.Add(targetSp);

        var demaskSp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        demaskSp.Children.Add(new TextBlock
        {
            Text = Loc.T("自动防掩蔽 (De-Mask)"),
            FontSize = 11.5,
            Foreground = SecondaryTextBrush,
            VerticalAlignment = VerticalAlignment.Center
        });
        _demaskSwitch = new ToggleSwitch
        {
            IsChecked = _demaskMidMud,
            OnContent = Loc.T("开"),
            OffContent = Loc.T("关"),
            MinWidth = 0
        };
        _demaskSwitch.IsCheckedChanged += (_, _) =>
        {
            if (_isUpdatingUi) return;
            _demaskMidMud = _demaskSwitch.IsChecked == true;
            ResolveCurrentProfileLive();
        };
        demaskSp.Children.Add(_demaskSwitch);
        Grid.SetColumn(demaskSp, 3);
        controlsRow.Children.Add(demaskSp);
        stack.Children.Add(controlsRow);

        // Row 1.5: Detected Genre Pill + Intensity Mode
        var genreSafetyRow = new Grid();
        genreSafetyRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
        genreSafetyRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _genreBadgeTb = new TextBlock
        {
            Text = Loc.T("识别曲风: 等待分析..."),
            FontSize = 11.5,
            FontWeight = FontWeight.SemiBold,
            Foreground = _softIndigoText,
            VerticalAlignment = VerticalAlignment.Center
        };
        var genreBadgeBorder = new Border
        {
            Background = _softIndigoBg,
            BorderBrush = _softIndigoBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 4, 10, 4),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = _genreBadgeTb
        };
        Grid.SetColumn(genreBadgeBorder, 0);
        genreSafetyRow.Children.Add(genreBadgeBorder);

        var safetySp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        safetySp.Children.Add(new TextBlock
        {
            Text = Loc.T("防失真档位:"),
            FontSize = 11.5,
            FontWeight = FontWeight.Medium,
            Foreground = SecondaryTextBrush,
            VerticalAlignment = VerticalAlignment.Center
        });
        _intensityCombo = new ComboBox { MinWidth = 175, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), FontSize = 11.5 };
        _intensityCombo.Items.Add(new ComboBoxItem { Content = Loc.T("🛡️ 柔和防失真 (Gentle)"), Tag = MixAssistantIntensityMode.GentleSafe });
        _intensityCombo.Items.Add(new ComboBoxItem { Content = Loc.T("⚖️ 标准母带 (Balanced)"), Tag = MixAssistantIntensityMode.Balanced });
        _intensityCombo.Items.Add(new ComboBoxItem { Content = Loc.T("✨ 鲜明饱满 (Vivid)"), Tag = MixAssistantIntensityMode.Vivid });
        _intensityCombo.SelectedIndex = 1;
        _intensityCombo.SelectionChanged += (_, _) =>
        {
            if (_isUpdatingUi) return;
            if (_intensityCombo.SelectedItem is ComboBoxItem item && item.Tag is MixAssistantIntensityMode mode)
            {
                _intensityMode = mode;
                ResolveCurrentProfileLive();
            }
        };
        safetySp.Children.Add(_intensityCombo);
        Grid.SetColumn(safetySp, 1);
        genreSafetyRow.Children.Add(safetySp);
        stack.Children.Add(genreSafetyRow);

        // Row 1.8: OPRA 600-Headphone Learned Acoustic Match Sub-Card
        var hpCard = new Border
        {
            Background = SubCardSurfaceBrush,
            BorderBrush = RimBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 8, 12, 8)
        };
        var hpStack = new StackPanel { Spacing = 8 };

        var hpHeaderGrid = new Grid();
        hpHeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
        hpHeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var hpTitleCol = new StackPanel { Spacing = 2 };
        hpTitleCol.Children.Add(new TextBlock
        {
            Text = Loc.T("🎧 OPRA 耳机硬件与调音匹配 (600 款旗舰/热门已学习):"),
            FontSize = 11.5,
            FontWeight = FontWeight.SemiBold,
            Foreground = SecondaryTextBrush
        });
        _hpSyncBadgeTb = new TextBlock
        {
            Text = Loc.T("🎧 未指定型号 · 按下方佩戴/单元/调音属性智能适配"),
            FontSize = 11,
            Foreground = MutedTextBrush,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        hpTitleCol.Children.Add(_hpSyncBadgeTb);
        Grid.SetColumn(hpTitleCol, 0);
        hpHeaderGrid.Children.Add(hpTitleCol);

        var hpStrengthSp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        hpStrengthSp.Children.Add(new TextBlock { Text = Loc.T("拟合力度:"), FontSize = 11.5, Foreground = SecondaryTextBrush, VerticalAlignment = VerticalAlignment.Center });
        _hpMatchStrengthSlider = new Slider { Minimum = 0, Maximum = 100, TickFrequency = 5, IsSnapToTickEnabled = true, Value = 70, Width = 110, VerticalAlignment = VerticalAlignment.Center };
        _hpMatchStrengthTb = new TextBlock { Text = "70%", FontSize = 11.5, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.FromRgb(129, 140, 248)), Width = 36, VerticalAlignment = VerticalAlignment.Center };
        _hpMatchStrengthSlider.ValueChanged += (_, e) =>
        {
            _hpMatchStrength01 = Math.Clamp(e.NewValue / 100.0, 0.0, 1.0);
            _hpMatchStrengthTb.Text = $"{e.NewValue:0}%";
            if (!_isUpdatingUi) ResolveCurrentProfileLive();
        };
        hpStrengthSp.Children.Add(_hpMatchStrengthSlider);
        hpStrengthSp.Children.Add(_hpMatchStrengthTb);
        Grid.SetColumn(hpStrengthSp, 1);
        hpHeaderGrid.Children.Add(hpStrengthSp);
        hpStack.Children.Add(hpHeaderGrid);

        var hpSelectorsGrid = new Grid();
        hpSelectorsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
        hpSelectorsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.6, GridUnitType.Star) });
        hpSelectorsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
        hpSelectorsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
        hpSelectorsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });

        _hpDimensionCombo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1), FontSize = 11, Margin = new Thickness(0, 0, 6, 0) };
        _hpDimensionCombo.Items.Add(new ComboBoxItem { Content = Loc.T("按佩戴方式 (200款)"), Tag = HeadphoneCatalogDimension.Wearing200 });
        _hpDimensionCombo.Items.Add(new ComboBoxItem { Content = Loc.T("按发音单元 (200款)"), Tag = HeadphoneCatalogDimension.Driver200 });
        _hpDimensionCombo.Items.Add(new ComboBoxItem { Content = Loc.T("按调音风格 (200款)"), Tag = HeadphoneCatalogDimension.Tuning200 });
        _hpDimensionCombo.SelectedIndex = 0;
        _hpDimensionCombo.SelectionChanged += (_, _) =>
        {
            if (_isUpdatingUi) return;
            if (_hpDimensionCombo.SelectedItem is ComboBoxItem item && item.Tag is HeadphoneCatalogDimension dim)
            {
                _hpCatalogDimension = dim;
                PopulateHpModelCombo();
            }
        };
        Grid.SetColumn(_hpDimensionCombo, 0);
        hpSelectorsGrid.Children.Add(_hpDimensionCombo);

        _hpModelCombo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1), FontSize = 11, Margin = new Thickness(0, 0, 6, 0) };
        PopulateHpModelCombo();
        _hpModelCombo.SelectionChanged += (_, _) =>
        {
            if (_isUpdatingUi) return;
            if (_hpModelCombo.SelectedItem is ComboBoxItem item)
            {
                _selectedHpProductId = item.Tag as string;
                var picked = OpraHeadphoneKnowledgeBase.FindByProductOrPresetId(_selectedHpProductId);
                if (picked != null) SyncHeadphoneAttributeCombos(picked.WearingStyle, picked.DriverType, picked.TuningStyle);
                else RefreshHeadphoneMatchBanner();
                ResolveCurrentProfileLive();
            }
        };
        Grid.SetColumn(_hpModelCombo, 1);
        hpSelectorsGrid.Children.Add(_hpModelCombo);

        _hpWearingCombo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1), FontSize = 11, Margin = new Thickness(0, 0, 6, 0) };
        foreach (HeadphoneWearingStyle ws in Enum.GetValues<HeadphoneWearingStyle>())
            _hpWearingCombo.Items.Add(new ComboBoxItem { Content = MixAssistantEngine.FormatWearingName(ws), Tag = ws });
        _hpWearingCombo.SelectedIndex = 0;
        _hpWearingCombo.SelectionChanged += (_, _) =>
        {
            if (_isUpdatingUi) return;
            if (_hpWearingCombo.SelectedItem is ComboBoxItem item && item.Tag is HeadphoneWearingStyle ws)
            {
                _selectedWearingStyle = ws;
                RefreshHeadphoneMatchBanner();
                ResolveCurrentProfileLive();
            }
        };
        Grid.SetColumn(_hpWearingCombo, 2);
        hpSelectorsGrid.Children.Add(_hpWearingCombo);

        _hpDriverCombo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1), FontSize = 11, Margin = new Thickness(0, 0, 6, 0) };
        foreach (HeadphoneDriverType dt in Enum.GetValues<HeadphoneDriverType>())
            _hpDriverCombo.Items.Add(new ComboBoxItem { Content = MixAssistantEngine.FormatDriverName(dt), Tag = dt });
        _hpDriverCombo.SelectedIndex = 0;
        _hpDriverCombo.SelectionChanged += (_, _) =>
        {
            if (_isUpdatingUi) return;
            if (_hpDriverCombo.SelectedItem is ComboBoxItem item && item.Tag is HeadphoneDriverType dt)
            {
                _selectedDriverType = dt;
                RefreshHeadphoneMatchBanner();
                ResolveCurrentProfileLive();
            }
        };
        Grid.SetColumn(_hpDriverCombo, 3);
        hpSelectorsGrid.Children.Add(_hpDriverCombo);

        _hpTuningCombo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1), FontSize = 11 };
        foreach (HeadphoneTuningStyle ts in Enum.GetValues<HeadphoneTuningStyle>())
            _hpTuningCombo.Items.Add(new ComboBoxItem { Content = MixAssistantEngine.FormatTuningName(ts), Tag = ts });
        _hpTuningCombo.SelectedIndex = 0;
        _hpTuningCombo.SelectionChanged += (_, _) =>
        {
            if (_isUpdatingUi) return;
            if (_hpTuningCombo.SelectedItem is ComboBoxItem item && item.Tag is HeadphoneTuningStyle ts)
            {
                _selectedTuningStyle = ts;
                RefreshHeadphoneMatchBanner();
                ResolveCurrentProfileLive();
            }
        };
        Grid.SetColumn(_hpTuningCombo, 4);
        hpSelectorsGrid.Children.Add(_hpTuningCombo);

        hpStack.Children.Add(hpSelectorsGrid);

        _hpSafetyTelemetryTb = new TextBlock
        {
            Text = Loc.F("峰值 +{0:0.0} dB · 前级保护 {1:+0.0;-0.0;0.0} dB · 无失真余量 +{2:0.0} dB", 0.0, 0.0, 0.0),
            FontSize = 11,
            Foreground = MutedTextBrush
        };
        hpStack.Children.Add(_hpSafetyTelemetryTb);
        hpCard.Child = hpStack;
        stack.Children.Add(hpCard);

        // Row 2: Amount, Low Sculpt, High Sculpt
        var sculptGrid = new Grid();
        sculptGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
        sculptGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
        sculptGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });

        var amountCol = new StackPanel { Spacing = 2, Margin = new Thickness(0, 0, 10, 0) };
        var amountHead = new Grid();
        amountHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
        amountHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        amountHead.Children.Add(new TextBlock { Text = Loc.T("匹配强度 Amount"), FontSize = 11.5, Foreground = SecondaryTextBrush });
        _amountValueTb = new TextBlock { Text = "75%", FontSize = 12.5, FontWeight = FontWeight.Bold, Foreground = _amountReadoutBrush };
        Grid.SetColumn(_amountValueTb, 1);
        amountHead.Children.Add(_amountValueTb);
        amountCol.Children.Add(amountHead);
        _amountSlider = new Slider { Minimum = 0, Maximum = 100, TickFrequency = 1, IsSnapToTickEnabled = true, Value = 75 };
        _amountSlider.ValueChanged += (_, e) =>
        {
            _matchAmount01 = Math.Clamp(e.NewValue / 100.0, 0.0, 1.0);
            _amountValueTb.Text = $"{e.NewValue:0}%";
            if (!_isUpdatingUi) ResolveCurrentProfileLive();
        };
        amountCol.Children.Add(_amountSlider);
        Grid.SetColumn(amountCol, 0);
        sculptGrid.Children.Add(amountCol);

        var bassCol = new StackPanel { Spacing = 2, Margin = new Thickness(5, 0, 5, 0) };
        var bassHead = new Grid();
        bassHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
        bassHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bassHead.Children.Add(new TextBlock { Text = Loc.T("低频 Sculpt (Low Shelf)"), FontSize = 11.5, Foreground = SecondaryTextBrush });
        _bassSculptValueTb = new TextBlock { Text = "0.0 dB", FontSize = 12.5, FontWeight = FontWeight.Bold, Foreground = _freqReadoutBrush };
        Grid.SetColumn(_bassSculptValueTb, 1);
        bassHead.Children.Add(_bassSculptValueTb);
        bassCol.Children.Add(bassHead);
        _bassSculptSlider = new Slider { Minimum = -6.0, Maximum = 6.0, TickFrequency = 0.5, IsSnapToTickEnabled = true, Value = 0.0 };
        _bassSculptSlider.ValueChanged += (_, e) =>
        {
            _bassSculptDb = e.NewValue;
            _bassSculptValueTb.Text = $"{e.NewValue:+0.0;-0.0;0.0} dB";
            if (!_isUpdatingUi) ResolveCurrentProfileLive();
        };
        bassCol.Children.Add(_bassSculptSlider);
        Grid.SetColumn(bassCol, 1);
        sculptGrid.Children.Add(bassCol);

        var trebleCol = new StackPanel { Spacing = 2, Margin = new Thickness(10, 0, 0, 0) };
        var trebleHead = new Grid();
        trebleHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
        trebleHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        trebleHead.Children.Add(new TextBlock { Text = Loc.T("高频 Sculpt (High Shelf)"), FontSize = 11.5, Foreground = SecondaryTextBrush });
        _trebleSculptValueTb = new TextBlock { Text = "0.0 dB", FontSize = 12.5, FontWeight = FontWeight.Bold, Foreground = _trebleReadoutBrush };
        Grid.SetColumn(_trebleSculptValueTb, 1);
        trebleHead.Children.Add(_trebleSculptValueTb);
        trebleCol.Children.Add(trebleHead);
        _trebleSculptSlider = new Slider { Minimum = -6.0, Maximum = 6.0, TickFrequency = 0.5, IsSnapToTickEnabled = true, Value = 0.0 };
        _trebleSculptSlider.ValueChanged += (_, e) =>
        {
            _trebleSculptDb = e.NewValue;
            _trebleSculptValueTb.Text = $"{e.NewValue:+0.0;-0.0;0.0} dB";
            if (!_isUpdatingUi) ResolveCurrentProfileLive();
        };
        trebleCol.Children.Add(_trebleSculptSlider);
        Grid.SetColumn(trebleCol, 2);
        sculptGrid.Children.Add(trebleCol);
        stack.Children.Add(sculptGrid);

        // Row 3: Issues + Apply / A/B / Reset
        var footerGrid = new Grid();
        footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
        footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var issuesSv = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalAlignment = VerticalAlignment.Center
        };
        _issuesStack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        issuesSv.Content = _issuesStack;
        Grid.SetColumn(issuesSv, 0);
        footerGrid.Children.Add(issuesSv);

        var actionsSp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
        _btnApplyAssistant = new Button
        {
            Content = Loc.T("✨ 应用助手方案 Apply"),
            Padding = new Thickness(13, 5, 13, 5),
            CornerRadius = new CornerRadius(8),
            Background = IndigoAccentBrush,
            Foreground = Brushes.White,
            FontWeight = FontWeight.SemiBold,
            FontSize = 11.5
        };
        _btnApplyAssistant.Click += (_, _) => OnApplyAssistantClick();
        actionsSp.Children.Add(_btnApplyAssistant);

        _btnAssistantAb = CreateGlassToolButton(Loc.T("⇄ A/B 对比"), new Thickness(11, 5, 11, 5));
        _btnAssistantAb.Click += (_, _) => ToggleAbCompare();
        actionsSp.Children.Add(_btnAssistantAb);

        _btnAssistantReset = CreateGlassToolButton(Loc.T("🔄 重置"), new Thickness(10, 5, 10, 5));
        _btnAssistantReset.Click += (_, _) => ResetMixAssistantAndEq();
        actionsSp.Children.Add(_btnAssistantReset);

        Grid.SetColumn(actionsSp, 1);
        footerGrid.Children.Add(actionsSp);
        stack.Children.Add(footerGrid);

        SetMixAssistantIssues(null);
        card.Child = stack;
        return card;
    }

    private Border BuildBottomToolbar()
    {
        var card = new Border
        {
            Background = CardSurfaceBrush,
            BorderBrush = RimBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14, 8, 14, 8)
        };

        var bar = new Grid();
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var leftSp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };

        _btnApplyOfflineDspTb = new TextBlock
        {
            Text = _applyOfflineDspButtonText,
            FontSize = 11.5,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brushes.White,
            VerticalAlignment = VerticalAlignment.Center
        };
        _btnApplyOfflineDsp = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children =
                {
                    new FluentIcon { Kind = FluentIconKind.DspEffects, IconSize = 13 },
                    _btnApplyOfflineDspTb
                }
            },
            Background = IndigoAccentBrush,
            BorderBrush = new SolidColorBrush(Color.FromArgb(140, 165, 180, 252)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(13, 5, 13, 5),
            CornerRadius = new CornerRadius(8),
            IsVisible = _showApplyOfflineDspButton
        };
        _btnApplyOfflineDsp.Click += (_, _) => ApplyOfflineDspRequested?.Invoke();
        leftSp.Children.Add(_btnApplyOfflineDsp);

        _presetNameTb = new TextBox
        {
            Watermark = Loc.T("保存为用户预设名称..."),
            Width = 190,
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            FontSize = 11.5
        };
        leftSp.Children.Add(_presetNameTb);

        _btnSavePreset = CreateGlassToolButton(Loc.T("保存到预设"), new Thickness(12, 5, 12, 5));
        _btnSavePreset.Click += OnSavePresetClick;
        leftSp.Children.Add(_btnSavePreset);

        Grid.SetColumn(leftSp, 0);
        bar.Children.Add(leftSp);

        var rightSp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        var btnResetBottom = CreateGlassToolButton("↻ " + Loc.T("重置曲线"), new Thickness(10, 5, 10, 5));
        btnResetBottom.Click += (_, _) => ResetToFlat();
        rightSp.Children.Add(btnResetBottom);

        var btnImportAutoEq = CreateGlassToolButton("📁 " + Loc.T("导入预设 / APO"), new Thickness(10, 5, 10, 5));
        btnImportAutoEq.Click += (_, _) => ImportAutoEqRequested?.Invoke();
        rightSp.Children.Add(btnImportAutoEq);

        Grid.SetColumn(rightSp, 1);
        bar.Children.Add(rightSp);

        card.Child = bar;
        return card;
    }

    private void SetWorkbenchMode(bool graphicAssistant)
    {
        if (_isGraphicMode == graphicAssistant && _parametricSection.IsVisible == !graphicAssistant)
        {
            return;
        }
        _isGraphicMode = graphicAssistant;
        _curveControl.Height = graphicAssistant ? 330 : 315;
        _parametricSection.IsVisible = !graphicAssistant;
        _graphicAssistantSection.IsVisible = graphicAssistant;

        if (graphicAssistant)
        {
            SyncGraphicFadersFromBands();
        }
        else
        {
            UpdateSelectedBandInspector(_curveControl.SelectedBandIndex);
            RefreshBandPills();
        }
        RefreshModePillVisuals();
        ModeChanged?.Invoke(graphicAssistant);
    }

    private void RefreshBandPills()
    {
        if (_bandPillsStack == null) return;
        _bandPillsStack.Children.Clear();

        int activeIdx = _curveControl?.SelectedBandIndex ?? 0;
        for (int i = 0; i < _bands.Count; i++)
        {
            int bandIndex = i;
            var band = _bands[i];
            bool isSelected = bandIndex == activeIdx;
            Color color = BandColors[bandIndex % BandColors.Length];

            var pill = new Button
            {
                Padding = new Thickness(7, 4, 9, 4),
                CornerRadius = new CornerRadius(16),
                Background = isSelected ? new SolidColorBrush(Color.FromArgb(62, color.R, color.G, color.B)) : ToolBtnBg,
                BorderBrush = isSelected ? new SolidColorBrush(color) : RimBorderBrush,
                BorderThickness = new Thickness(isSelected ? 1.5 : 1),
                Opacity = band.Enabled ? 1.0 : 0.55
            };

            var pillSp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
            pillSp.Children.Add(new Border
            {
                Background = new SolidColorBrush(color),
                CornerRadius = new CornerRadius(10),
                Width = 19,
                Height = 19,
                Child = new TextBlock
                {
                    Text = $"{bandIndex + 1:D2}",
                    FontSize = 9.5,
                    FontWeight = FontWeight.Bold,
                    Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            });

            string freqText = band.FrequencyHz >= 1000.0 ? $"{band.FrequencyHz / 1000.0:F1}k" : $"{band.FrequencyHz:F0}";
            string gainText = $"{band.GainDb:+0.0;-0.0;0.0}";
            pillSp.Children.Add(new TextBlock
            {
                Text = $"{freqText} Hz  {gainText} dB",
                FontSize = 11,
                FontWeight = isSelected ? FontWeight.Bold : FontWeight.Normal,
                Foreground = isSelected ? PrimaryTextBrush : SecondaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            });

            pill.Content = pillSp;
            pill.Click += (_, _) => SelectBand(bandIndex);
            _bandPillsStack.Children.Add(pill);
        }

        var btnAddBand = CreateGlassToolButton("+ " + Loc.T("添加频段"), new Thickness(9, 4, 10, 4));
        btnAddBand.CornerRadius = new CornerRadius(16);
        btnAddBand.Click += (_, _) => AddNewBand();
        _bandPillsStack.Children.Add(btnAddBand);
    }

    private void SelectBand(int idx)
    {
        if (_bands.Count == 0) return;
        int clamped = Math.Clamp(idx, 0, _bands.Count - 1);
        _curveControl.SelectedBandIndex = clamped;
        UpdateSelectedBandInspector(clamped);
        RefreshBandPills();
    }

    private void SyncAllViewsFromBands(int selectedIndex)
    {
        int clamped = _bands.Count > 0 ? Math.Clamp(selectedIndex, 0, _bands.Count - 1) : 0;
        _curveControl?.SetBands(_bands, clamped);
        UpdateSelectedBandInspector(clamped);
        RefreshBandPills();
        SyncGraphicFadersFromBands();
        UpdateHeadroomStatusDisplay();
    }

    private void SyncGraphicFadersFromBands()
    {
        _isUpdatingUi = true;
        try
        {
            for (int i = 0; i < 10; i++)
            {
                double g = i < _bands.Count ? Math.Clamp(_bands[i].GainDb, -12.0, 12.0) : 0.0;
                if (_graphicSliders[i] != null) _graphicSliders[i].Value = g;
                if (_graphicGainLabels[i] != null) _graphicGainLabels[i].Text = $"{g:+0.0;-0.0;0.0}";
            }
        }
        finally
        {
            _isUpdatingUi = false;
        }
    }

    private void UpdateSelectedBandInspector(int idx)
    {
        if (idx < 0 || idx >= _bands.Count) return;
        var band = _bands[idx];

        _isUpdatingUi = true;
        try
        {
            if (_bandIndexBadgeTb != null) _bandIndexBadgeTb.Text = $"{idx + 1:D2}";
            if (_bandEnableCb != null) _bandEnableCb.IsChecked = band.Enabled;
            if (_filterTypeCombo != null) _filterTypeCombo.SelectedIndex = Math.Clamp((int)band.FilterType, 0, 6);

            if (_freqSlider != null)
            {
                double logMin = Math.Log10(20.0);
                double logMax = Math.Log10(20000.0);
                double logCur = Math.Log10(Math.Clamp(band.FrequencyHz, 20.0, 20000.0));
                _freqSlider.Value = ((logCur - logMin) / (logMax - logMin)) * 1000.0;
            }
            if (_freqValueTb != null)
            {
                _freqValueTb.Text = band.FrequencyHz >= 1000.0
                    ? $"{band.FrequencyHz / 1000.0:F2} kHz"
                    : $"{band.FrequencyHz:F0} Hz";
            }
            if (_gainSlider != null) _gainSlider.Value = Math.Clamp(band.GainDb, -18.0, 18.0);
            if (_gainValueTb != null) _gainValueTb.Text = $"{band.GainDb:+0.0;-0.0;0.0} dB";
            if (_qSlider != null) _qSlider.Value = Math.Clamp(band.Q, 0.1, 10.0);
            if (_qValueTb != null) _qValueTb.Text = $"{band.Q:F2}";
        }
        finally
        {
            _isUpdatingUi = false;
        }
    }

    private void OnCurveNodeMoved(int idx, double freq, double gain)
    {
        if (_isUpdatingUi || idx < 0 || idx >= _bands.Count) return;

        double finalFreq = _snapToStandardFreq ? SnapToNearestFrequency(freq) : freq;
        double finalGain = Math.Round(Math.Clamp(gain, -18.0, 18.0), 1);

        var band = _bands[idx];
        band.FrequencyHz = finalFreq;
        band.GainDb = finalGain;
        band.UpdateCoefficients(48000.0);

        if (_snapToStandardFreq) _curveControl.SetBands(_bands, idx);

        UpdateSelectedBandInspector(idx);
        SyncGraphicFadersFromBands();
        RefreshBandPills();
        UpdateHeadroomStatusDisplay();
        NotifySingleBandChanged(idx, band);
    }

    private void OnInspectorFreqSliderChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (_isUpdatingUi || _curveControl == null) return;
        int idx = _curveControl.SelectedBandIndex;
        if (idx < 0 || idx >= _bands.Count) return;

        double logMin = Math.Log10(20.0);
        double logMax = Math.Log10(20000.0);
        double freq = Math.Pow(10.0, logMin + (e.NewValue / 1000.0) * (logMax - logMin));
        freq = Math.Clamp(freq, 20.0, 20000.0);
        if (_snapToStandardFreq) freq = SnapToNearestFrequency(freq);

        var band = _bands[idx];
        band.FrequencyHz = Math.Round(freq, 1);
        band.UpdateCoefficients(48000.0);

        _freqValueTb.Text = band.FrequencyHz >= 1000.0
            ? $"{band.FrequencyHz / 1000.0:F2} kHz"
            : $"{band.FrequencyHz:F0} Hz";
        _curveControl.SetBands(_bands, idx);
        RefreshBandPills();
        UpdateHeadroomStatusDisplay();
        NotifySingleBandChanged(idx, band);
    }

    private void OnInspectorGainSliderChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (_isUpdatingUi || _curveControl == null) return;
        int idx = _curveControl.SelectedBandIndex;
        if (idx < 0 || idx >= _bands.Count) return;

        var band = _bands[idx];
        band.GainDb = Math.Round(e.NewValue, 1);
        band.UpdateCoefficients(48000.0);

        _gainValueTb.Text = $"{band.GainDb:+0.0;-0.0;0.0} dB";
        _curveControl.SetBands(_bands, idx);
        SyncGraphicFadersFromBands();
        RefreshBandPills();
        UpdateHeadroomStatusDisplay();
        NotifySingleBandChanged(idx, band);
    }

    private void OnInspectorQSliderChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (_isUpdatingUi || _curveControl == null) return;
        int idx = _curveControl.SelectedBandIndex;
        if (idx < 0 || idx >= _bands.Count) return;

        var band = _bands[idx];
        band.Q = Math.Round(e.NewValue, 2);
        band.UpdateCoefficients(48000.0);

        _qValueTb.Text = $"{band.Q:F2}";
        _curveControl.SetBands(_bands, idx);
        UpdateHeadroomStatusDisplay();
        NotifySingleBandChanged(idx, band);
    }

    private void OnInspectorFilterTypeChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingUi || _curveControl == null || _filterTypeCombo == null) return;
        int idx = _curveControl.SelectedBandIndex;
        if (idx < 0 || idx >= _bands.Count) return;

        int sel = _filterTypeCombo.SelectedIndex;
        if (sel >= 0 && sel <= 6)
        {
            PushUndoSnapshot();
            var band = _bands[idx];
            band.FilterType = (FurinaPlayerFilterType)sel;
            band.UpdateCoefficients(48000.0);
            _curveControl.SetBands(_bands, idx);
            UpdateHeadroomStatusDisplay();
            NotifySingleBandChanged(idx, band);
        }
    }

    private void OnInspectorBandEnabledChanged(bool enabled)
    {
        if (_isUpdatingUi || _curveControl == null) return;
        int idx = _curveControl.SelectedBandIndex;
        if (idx < 0 || idx >= _bands.Count) return;

        PushUndoSnapshot();
        var band = _bands[idx];
        band.Enabled = enabled;
        band.UpdateCoefficients(48000.0);
        _curveControl.SetBands(_bands, idx);
        RefreshBandPills();
        UpdateHeadroomStatusDisplay();
        NotifySingleBandChanged(idx, band);
    }

    private void OnPreampSliderChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (_isUpdatingUi) return;
        _preampDb = Math.Round(e.NewValue, 1);
        _preampValueTb.Text = $"{_preampDb:+0.0;-0.0;0.0} dB";
        _curveControl.PreampDb = _preampDb;
        UpdateHeadroomStatusDisplay();
        PreampChanged?.Invoke(_preampDb);
    }

    private void OnGraphicFaderChanged(int bandIndex, double newValue)
    {
        if (_isUpdatingUi || bandIndex < 0 || bandIndex >= _bands.Count) return;

        double rounded = Math.Round(newValue, 1);
        _graphicGainLabels[bandIndex].Text = $"{rounded:+0.0;-0.0;0.0}";

        var band = _bands[bandIndex];
        band.GainDb = rounded;
        band.Enabled = true;
        band.UpdateCoefficients(48000.0);

        _curveControl.SetBands(_bands, bandIndex);
        UpdateSelectedBandInspector(bandIndex);
        RefreshBandPills();
        UpdateHeadroomStatusDisplay();
        NotifySingleBandChanged(bandIndex, band);
    }

    private void ResetCurrentBand()
    {
        int idx = _curveControl.SelectedBandIndex;
        if (idx < 0 || idx >= _bands.Count) return;

        PushUndoSnapshot();
        var band = _bands[idx];
        if (idx < MixAssistantEngine.GraphicFrequencies.Length)
        {
            band.FrequencyHz = MixAssistantEngine.GraphicFrequencies[idx];
        }
        band.GainDb = 0.0;
        band.Q = 1.414;
        band.Enabled = true;
        band.UpdateCoefficients(48000.0);

        SyncAllViewsFromBands(idx);
        NotifySingleBandChanged(idx, band);
    }

    private void ZeroOrDeleteCurrentBand()
    {
        int idx = _curveControl.SelectedBandIndex;
        if (idx < 0 || idx >= _bands.Count) return;

        PushUndoSnapshot();
        if (_bands.Count > 10 && idx >= 10)
        {
            _bands.RemoveAt(idx);
            int nextIdx = Math.Clamp(idx - 1, 0, _bands.Count - 1);
            SyncAllViewsFromBands(nextIdx);
            NotifyAllBandsChanged();
            return;
        }

        var band = _bands[idx];
        band.GainDb = 0.0;
        band.UpdateCoefficients(48000.0);
        SyncAllViewsFromBands(idx);
        NotifySingleBandChanged(idx, band);
    }

    private void AddNewBand()
    {
        PushUndoSnapshot();
        double nextFreq = 1000.0;
        if (_bands.Count > 0)
        {
            nextFreq = Math.Clamp(_bands[^1].FrequencyHz * 0.72, 20.0, 20000.0);
        }

        var newBand = new FurinaPlayerBiquadFilter
        {
            FilterType = FurinaPlayerFilterType.Peaking,
            FrequencyHz = Math.Round(nextFreq, 1),
            GainDb = 0.0,
            Q = 1.414,
            Enabled = true
        };
        newBand.UpdateCoefficients(48000.0);
        _bands.Add(newBand);

        SyncAllViewsFromBands(_bands.Count - 1);
        NotifyAllBandsChanged();
    }

    private void OnPresetComboSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingUi || _presetCombo == null) return;
        int idx = _presetCombo.SelectedIndex;
        if (idx < 0 || idx >= _builtinPresets.Count) return;

        PushUndoSnapshot();
        double[] gains = _builtinPresets[idx].Gains;
        for (int i = 0; i < 10 && i < _bands.Count; i++)
        {
            _bands[i].FrequencyHz = MixAssistantEngine.GraphicFrequencies[i];
            _bands[i].FilterType = i == 0
                ? FurinaPlayerFilterType.LowShelf
                : (i == 9 ? FurinaPlayerFilterType.HighShelf : FurinaPlayerFilterType.Peaking);
            _bands[i].GainDb = i < gains.Length ? gains[i] : 0.0;
            _bands[i].Q = i == 0 || i == 9 ? 0.71 : 1.414;
            _bands[i].Enabled = true;
            _bands[i].UpdateCoefficients(48000.0);
        }

        SyncAllViewsFromBands(_curveControl.SelectedBandIndex);
        NotifyAllBandsChanged();
    }

    private void OnSavePresetClick(object? sender, global::Avalonia.Interactivity.RoutedEventArgs e)
    {
        string name = _presetNameTb.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(name))
        {
            name = Loc.F("自定义预设 {0}", _builtinPresets.Count + 1);
        }

        double[] gains = GetGraphic10BandGains();
        _builtinPresets.Add((name, gains));
        _presetCombo.Items.Add(new ComboBoxItem { Content = name });
        _isUpdatingUi = true;
        try
        {
            _presetCombo.SelectedIndex = _builtinPresets.Count - 1;
            _presetNameTb.Text = string.Empty;
        }
        finally
        {
            _isUpdatingUi = false;
        }

        SaveUserPresetRequested?.Invoke(name, _bands, _preampDb);
    }

    private void OnLearnButtonClick(object? sender, global::Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (!_isLearning)
        {
            _mixAssistant.BeginLearning();
            SetMixAssistantProgress(true, 0.0, Loc.T("正在监听音频流，请播放音乐..."));
            MixAssistantLearnRequested?.Invoke(true);
        }
        else
        {
            var profile = _mixAssistant.EndLearning();
            SetMixAssistantProfile(profile, autoApply: true);
            MixAssistantLearnRequested?.Invoke(false);
        }
    }

    private void PopulateHpModelCombo()
    {
        if (_hpModelCombo == null) return;
        bool prevUpdating = _isUpdatingUi;
        _isUpdatingUi = true;
        try
        {
            _hpModelCombo.Items.Clear();
            _hpModelCombo.Items.Add(new ComboBoxItem { Content = Loc.T("🔗 跟随耳机校正 / 自动匹配"), Tag = string.Empty });

            IReadOnlyList<LearnedHeadphoneProfile> list = _hpCatalogDimension switch
            {
                HeadphoneCatalogDimension.Driver200 => OpraHeadphoneKnowledgeBase.DriverTypeTop200,
                HeadphoneCatalogDimension.Tuning200 => OpraHeadphoneKnowledgeBase.TuningStyleTop200,
                _ => OpraHeadphoneKnowledgeBase.WearingStyleTop200
            };

            int selIdx = 0;
            for (int i = 0; i < list.Count; i++)
            {
                var p = list[i];
                _hpModelCombo.Items.Add(new ComboBoxItem
                {
                    Content = $"{p.DisplayName} [{MixAssistantEngine.FormatDriverName(p.DriverType)}]",
                    Tag = p.ProductId
                });
                if (!string.IsNullOrEmpty(_selectedHpProductId)
                    && string.Equals(p.ProductId, _selectedHpProductId, StringComparison.OrdinalIgnoreCase))
                {
                    selIdx = i + 1;
                }
            }
            _hpModelCombo.SelectedIndex = selIdx;
        }
        finally
        {
            _isUpdatingUi = prevUpdating;
        }
    }

    private void SyncHeadphoneAttributeCombos(HeadphoneWearingStyle wearing, HeadphoneDriverType driver, HeadphoneTuningStyle tuning)
    {
        bool prev = _isUpdatingUi;
        _isUpdatingUi = true;
        try
        {
            _selectedWearingStyle = wearing;
            _selectedDriverType = driver;
            _selectedTuningStyle = tuning;
            _hpWearingCombo.SelectedIndex = (int)wearing;
            _hpDriverCombo.SelectedIndex = (int)driver;
            _hpTuningCombo.SelectedIndex = (int)tuning;
            RefreshHeadphoneMatchBanner();
        }
        finally
        {
            _isUpdatingUi = prev;
        }
    }

    private void ResolveCurrentProfileLive()
    {
        var hpCtx = BuildMixAssistantHeadphoneContext();
        if (_currentProfile == null)
        {
            var neutral = new MixAssistantProfile(
                Bins32Db: new double[MixAssistantEngine.AnalysisBinCount],
                Bands10Db: new double[MixAssistantEngine.GraphicBandCount],
                MidbandRefDb: -24.0,
                CrestFactorDb: 12.0,
                SpectralTiltDbPerOct: 0.0,
                AnalyzedFrames: 0,
                Confidence01: 0.5);
            _currentSolution = _mixAssistant.SolveEqCurve(
                neutral,
                _selectedTargetId,
                _matchAmount01,
                _bassSculptDb,
                _trebleSculptDb,
                _demaskMidMud,
                hpCtx);
            UpdateMixAssistantDiagnosticsUi(null, _currentSolution);
            return;
        }

        _currentSolution = _mixAssistant.SolveEqCurve(
            _currentProfile,
            _selectedTargetId,
            _matchAmount01,
            _bassSculptDb,
            _trebleSculptDb,
            _demaskMidMud,
            hpCtx);
        UpdateMixAssistantDiagnosticsUi(_currentProfile, _currentSolution);
        string displayTarget = string.IsNullOrWhiteSpace(_currentSolution.EffectiveTargetName)
            ? _currentSolution.TargetName
            : _currentSolution.EffectiveTargetName;
        SetMixAssistantProgress(
            isLearning: false,
            progress01: 1.0,
            statusText: Loc.F("已完成分析 · {0} · 推荐前级 {1:+0.0;-0.0;0.0} dB", Loc.T(displayTarget), _currentSolution.RecommendedPreampDb));
        ApplyMixAssistantSolution(_currentSolution);
    }

    private void OnApplyAssistantClick()
    {
        if (_currentSolution == null) ResolveCurrentProfileLive();
        if (_currentSolution != null) ApplyMixAssistantSolution(_currentSolution);
    }

    private void ResetMixAssistantAndEq()
    {
        _isUpdatingUi = true;
        try
        {
            _selectedTargetId = MixAssistantEngine.AutoGenreTargetId;
            _matchAmount01 = 0.75;
            _bassSculptDb = 0.0;
            _trebleSculptDb = 0.0;
            _demaskMidMud = true;
            _intensityMode = MixAssistantIntensityMode.Balanced;
            _selectedHpProductId = null;
            _selectedWearingStyle = HeadphoneWearingStyle.Auto;
            _selectedDriverType = HeadphoneDriverType.Auto;
            _selectedTuningStyle = HeadphoneTuningStyle.Auto;
            _hpMatchStrength01 = 0.70;
            _targetCombo.SelectedIndex = 0;
            _intensityCombo.SelectedIndex = 1;
            if (_hpModelCombo.Items.Count > 0) _hpModelCombo.SelectedIndex = 0;
            _hpWearingCombo.SelectedIndex = 0;
            _hpDriverCombo.SelectedIndex = 0;
            _hpTuningCombo.SelectedIndex = 0;
            _hpMatchStrengthSlider.Value = 70;
            _hpMatchStrengthTb.Text = "70%";
            _amountSlider.Value = 75;
            _amountValueTb.Text = "75%";
            _bassSculptSlider.Value = 0.0;
            _bassSculptValueTb.Text = "0.0 dB";
            _trebleSculptSlider.Value = 0.0;
            _trebleSculptValueTb.Text = "0.0 dB";
            _demaskSwitch.IsChecked = true;
            UpdateMixAssistantDiagnosticsUi(null, null);
        }
        finally
        {
            _isUpdatingUi = false;
        }
        ResetToFlat();
    }

    private void ToggleAbCompare()
    {
        _isAbOriginal = !_isAbOriginal;
        UpdateAbButtonVisuals();
        AbCompareToggled?.Invoke(_isAbOriginal);
        EnabledChanged?.Invoke(!_isAbOriginal && _isEqEnabled);
    }

    private void AutoFitCurveScale()
    {
        double maxAbs = Math.Abs(_preampDb);
        foreach (var b in _bands)
        {
            if (b.Enabled) maxAbs = Math.Max(maxAbs, Math.Abs(b.GainDb + _preampDb));
        }
        double nextRange = maxAbs <= 5.5 ? 6.0 : (maxAbs <= 11.5 ? 12.0 : (maxAbs <= 17.5 ? 18.0 : (maxAbs <= 23.5 ? 24.0 : 30.0)));
        _curveControl.DbRange = nextRange;
        _tbScale.Text = $"±{nextRange:F0} dB";
    }

    private void UpdateHeadroomStatusDisplay()
    {
        double peakDb = double.NegativeInfinity;
        for (int i = 0; i < MixAssistantEngine.Curve64Frequencies.Length; i++)
        {
            double f = MixAssistantEngine.Curve64Frequencies[i];
            double total = _preampDb;
            for (int b = 0; b < _bands.Count; b++)
            {
                if (_bands[b].Enabled) total += _bands[b].CalculateResponseDb(f, 48000.0);
            }
            if (total > peakDb) peakDb = total;
        }

        if (!double.IsFinite(peakDb)) peakDb = 0.0;
        double margin = -peakDb;

        if (_headroomStatusTb != null)
        {
            bool safe = margin >= -0.2;
            bool isDark = !ThemeService.IsLightTheme;
            _headroomStatusTb.Text = safe
                ? Loc.F("● 安全余量 {0:+0.0;-0.0;0.0} dB", margin)
                : Loc.F("▲ 峰值超限 {0:+0.0;-0.0;0.0} dB (建议降低前级)", peakDb);
            _headroomStatusTb.Foreground = new SolidColorBrush(safe
                ? (isDark ? Color.FromRgb(52, 211, 153) : Color.FromRgb(22, 163, 74))
                : (isDark ? Color.FromRgb(251, 146, 60) : Color.FromRgb(217, 119, 6)));
        }

        if (_compositeHintTb != null) _compositeHintTb.Text = Loc.F("合成峰值 {0:+0.0;-0.0;0.0} dB", peakDb);
        if (_beforeStateTb != null) _beforeStateTb.Text = Loc.F("前级 {0:+0.0;-0.0;0.0} dB", _preampDb);
        if (_afterStateTb != null) _afterStateTb.Text = _isAbOriginal ? Loc.T("当前对比: A (原始直通)") : Loc.T("当前对比: B (EQ 处理后)");
    }

    private void PushUndoSnapshot()
    {
        _undoStack.Push((CloneBandsList(_bands), _preampDb));
        if (_undoStack.Count > MaxUndoDepth)
        {
            var items = _undoStack.ToArray();
            _undoStack.Clear();
            for (int i = MaxUndoDepth - 1; i >= 0; i--) _undoStack.Push(items[i]);
        }
        _redoStack.Clear();
        UpdateUndoRedoButtonState();
    }

    private void Undo()
    {
        if (_undoStack.Count == 0) return;
        _redoStack.Push((CloneBandsList(_bands), _preampDb));
        var prev = _undoStack.Pop();
        SetBands(prev.Bands, prev.PreampDb, _isEqEnabled, _curveControl.SelectedBandIndex);
        UpdateUndoRedoButtonState();
        NotifyAllBandsChanged();
        PreampChanged?.Invoke(_preampDb);
    }

    private void Redo()
    {
        if (_redoStack.Count == 0) return;
        _undoStack.Push((CloneBandsList(_bands), _preampDb));
        var next = _redoStack.Pop();
        SetBands(next.Bands, next.PreampDb, _isEqEnabled, _curveControl.SelectedBandIndex);
        UpdateUndoRedoButtonState();
        NotifyAllBandsChanged();
        PreampChanged?.Invoke(_preampDb);
    }

    private void UpdateUndoRedoButtonState()
    {
        if (_btnUndo != null) _btnUndo.IsEnabled = _undoStack.Count > 0;
        if (_btnRedo != null) _btnRedo.IsEnabled = _redoStack.Count > 0;
    }

    private void NotifySingleBandChanged(int idx, FurinaPlayerBiquadFilter band)
    {
        BandChanged?.Invoke(idx, band);
        BandsChanged?.Invoke(_bands);
    }

    private void NotifyAllBandsChanged()
    {
        for (int i = 0; i < _bands.Count; i++) BandChanged?.Invoke(i, _bands[i]);
        BandsChanged?.Invoke(_bands);
    }

    private static List<FurinaPlayerBiquadFilter> CloneBandsList(IReadOnlyList<FurinaPlayerBiquadFilter> source)
    {
        var list = new List<FurinaPlayerBiquadFilter>(source.Count);
        for (int i = 0; i < source.Count; i++)
        {
            var s = source[i];
            var copy = new FurinaPlayerBiquadFilter
            {
                FilterType = s.FilterType,
                FrequencyHz = s.FrequencyHz,
                GainDb = s.GainDb,
                Q = s.Q,
                Enabled = s.Enabled
            };
            copy.UpdateCoefficients(48000.0);
            list.Add(copy);
        }
        return list;
    }

    private static double SnapToNearestFrequency(double freq)
    {
        double logF = Math.Log10(Math.Clamp(freq, 20.0, 20000.0));
        double bestFreq = freq;
        double bestDist = double.MaxValue;
        for (int i = 0; i < StandardSnapFrequencies.Length; i++)
        {
            double d = Math.Abs(logF - Math.Log10(StandardSnapFrequencies[i]));
            if (d < bestDist)
            {
                bestDist = d;
                bestFreq = StandardSnapFrequencies[i];
            }
        }
        return bestFreq;
    }

    private void RefreshModePillVisuals()
    {
        if (_btnModeParametric == null || _btnModeGraphic == null) return;
        bool isDark = !ThemeService.IsLightTheme;
        if (_modePillBorder != null)
        {
            _modePillBorder.Background = isDark
                ? SubCardSurfaceBrush
                : new SolidColorBrush(Color.FromArgb(220, 226, 232, 240));
        }

        IBrush activeBg = isDark ? IndigoAccentBrush : Brushes.White;
        IBrush activeFg = isDark ? Brushes.White : PrimaryTextBrush;

        _btnModeParametric.Background = !_isGraphicMode ? activeBg : Brushes.Transparent;
        _btnModeParametric.Foreground = !_isGraphicMode ? activeFg : SecondaryTextBrush;
        _btnModeParametric.FontWeight = !_isGraphicMode ? FontWeight.SemiBold : FontWeight.Medium;

        _btnModeGraphic.Background = _isGraphicMode ? activeBg : Brushes.Transparent;
        _btnModeGraphic.Foreground = _isGraphicMode ? activeFg : SecondaryTextBrush;
        _btnModeGraphic.FontWeight = _isGraphicMode ? FontWeight.SemiBold : FontWeight.Medium;
    }

    private void RefreshScopeButtonVisuals()
    {
        for (int i = 0; i < _scopeButtons.Count; i++)
        {
            bool sel = i == _selectedScopeIndex;
            var btn = _scopeButtons[i];
            btn.Background = sel ? IndigoAccentBrush : ToolBtnBg;
            btn.BorderBrush = sel ? new SolidColorBrush(Color.FromRgb(99, 102, 241)) : RimBorderBrush;
            btn.Foreground = sel ? Brushes.White : SecondaryTextBrush;
            btn.FontWeight = sel ? FontWeight.SemiBold : FontWeight.Normal;
        }
    }

    private void RefreshMixAssistantButtonVisuals()
    {
        if (_btnLearn == null || _btnLearnTextTb == null) return;
        bool isDark = !ThemeService.IsLightTheme;
        if (_isLearning)
        {
            _btnLearn.Background = new SolidColorBrush(Color.FromRgb(225, 29, 72));
            _btnLearn.BorderBrush = new SolidColorBrush(Color.FromRgb(244, 63, 94));
            _btnLearnTextTb.Foreground = Brushes.White;
        }
        else
        {
            _btnLearn.Background = isDark
                ? new SolidColorBrush(Color.FromArgb(80, 14, 165, 233))
                : new SolidColorBrush(Color.FromArgb(230, 224, 242, 254));
            _btnLearn.BorderBrush = new SolidColorBrush(Color.FromArgb(200, 14, 165, 233));
            _btnLearnTextTb.Foreground = new SolidColorBrush(isDark
                ? Color.FromRgb(186, 230, 253)
                : Color.FromRgb(3, 105, 161));
        }
    }

    private void UpdateSpectrumButtonVisuals()
    {
        if (_btnSpectrum == null || _curveControl == null) return;
        bool active = _curveControl.ShowSpectrum;
        bool isDark = !ThemeService.IsLightTheme;
        _btnSpectrum.Background = active ? _softIndigoBg : ToolBtnBg;
        _btnSpectrum.BorderBrush = active ? (isDark ? new SolidColorBrush(Color.FromRgb(99, 102, 241)) : _softIndigoBorder) : RimBorderBrush;
        _btnSpectrum.Foreground = active ? _softIndigoText : SecondaryTextBrush;
    }

    private void UpdateAbButtonVisuals()
    {
        bool isDark = !ThemeService.IsLightTheme;
        void StyleAbBtn(Button? btn)
        {
            if (btn == null) return;
            btn.Background = _isAbOriginal
                ? new SolidColorBrush(isDark ? Color.FromArgb(85, 245, 158, 11) : Color.FromArgb(235, 254, 243, 199))
                : ToolBtnBg;
            btn.BorderBrush = _isAbOriginal ? new SolidColorBrush(Color.FromRgb(245, 158, 11)) : RimBorderBrush;
            btn.Foreground = _isAbOriginal
                ? new SolidColorBrush(isDark ? Color.FromRgb(253, 230, 138) : Color.FromRgb(180, 83, 9))
                : SecondaryTextBrush;
            btn.Content = _isAbOriginal ? Loc.T("⇄ A: 原始 (点击切回 B)") : Loc.T("⇄ A/B 对比");
        }
        StyleAbBtn(_btnAbTop);
        StyleAbBtn(_btnAssistantAb);

        if (_btnLoudnessMatch != null)
        {
            _btnLoudnessMatch.Background = _isLoudnessMatched ? _softIndigoBg : ToolBtnBg;
            _btnLoudnessMatch.BorderBrush = _isLoudnessMatched ? (isDark ? new SolidColorBrush(Color.FromRgb(99, 102, 241)) : _softIndigoBorder) : RimBorderBrush;
            _btnLoudnessMatch.Foreground = _isLoudnessMatched ? _softIndigoText : SecondaryTextBrush;
        }
        UpdateHeadroomStatusDisplay();
    }

    private Button CreateGlassToolButton(object content, Thickness padding)
    {
        return new Button
        {
            Content = content,
            Padding = padding,
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Background = ToolBtnBg,
            BorderBrush = RimBorderBrush,
            Foreground = SecondaryTextBrush,
            FontSize = 11.5
        };
    }
}
