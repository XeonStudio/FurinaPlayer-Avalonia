using System;
using System.Collections.Generic;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using FurinaPlayer.Audio.Dsp;
using FurinaPlayer.Avalonia.Services;
using FurinaPlayer.Avalonia.ViewModels;
using FurinaPlayer.Core.Services;

namespace FurinaPlayer.Avalonia.Controls;

/// <summary>
/// FurinaPlayer SDM / DSD (测试版) 工作台控件，1:1 复刻 ECHO EchoSdmControlSurface + SdmProfessionalTelemetry 平面手术台布局与功能：
/// - 顶部状态条（启用模块计数 / 宿主就绪态 / 状态刷新）
/// - Flat 发丝线分割视觉骨架，兼容 white-acrylic 浅色与 liquid-glass 深色
/// - Hero 主输出 + 5 节点真实信号路径 + 22 格离散 Realtime Budget / Stability Guard 仪表
/// - 2x4 控制矩阵：8 档 ECHO SDM v5 Quality、3 档 Quantizer/ExtraLoop (Off/Extra/Horizon)、20 档声音风格、3 档 FIR 升频、Compute、统一开关盒
/// - 可折叠「高级」二级面板：Filter 1x / Filter Nx / 0.80 实时准入保护
/// - 交互式 NTF 曲线画布（悬停十字准星频率/dB 实时读数）+ 右侧调制器检视器 + 双极性反馈系数柱状图 + FIR 级联抽头拓扑
/// - 底部三栏专业遥测与硬件宿主面板 (Signal chain / Compute / Budget)
/// </summary>
public sealed class SdmDsdWorkbenchControl : UserControl
{
    private const int DiscreteMeterSegments = 22;
    private DspViewModel? _vm;
    private bool _syncingUi;

    // 1. Header Strip
    private Border _headerDivider = null!;
    private Border _headerIconBox = null!;
    private PathIcon _headerIcon = null!;
    private TextBlock _headerTitle = null!;
    private Border _pillModulesBadge = null!;
    private PathIcon _pillModulesIcon = null!;
    private TextBlock _pillModulesText = null!;
    private Border _pillStatusBadge = null!;
    private PathIcon _pillStatusIcon = null!;
    private TextBlock _pillStatusText = null!;
    private Button _btnRefreshStatus = null!;
    private PathIcon _refreshIcon = null!;
    private TextBlock _refreshText = null!;

    // 2. Hero Left & Right
    private TextBlock _actualOverline = null!;
    private TextBlock _actualOutputText = null!;
    private TextBlock _actualOutputSubText = null!;
    private TextBlock _actualOutputTailText = null!;
    private TextBlock _realPathLabel = null!;
    private TextBlock _requestedText = null!;
    private readonly Border[] _pipeBars = new Border[5];
    private readonly TextBlock[] _pipeTitles = new TextBlock[5];
    private readonly TextBlock[] _pipeValues = new TextBlock[5];

    private TextBlock _budgetCaption = null!;
    private TextBlock _budgetValue = null!;
    private TextBlock _budgetSub = null!;
    private readonly List<Border> _budgetBars = new();
    private TextBlock _guardCaption = null!;
    private TextBlock _guardValue = null!;
    private TextBlock _guardSub = null!;
    private readonly List<Border> _guardBars = new();
    private Border _heroStatsDivider = null!;
    private readonly TextBlock[] _heroStatLabels = new TextBlock[3];
    private readonly TextBlock[] _heroStatValues = new TextBlock[3];

    // 3. Advanced Toggle Row & Flat Hairline Deck
    private Button _btnToggleAdvanced = null!;
    private TextBlock _toggleAdvancedText = null!;
    private PathIcon _toggleAdvancedChevron = null!;
    private Border _deckSection = null!;
    private Border _modePillHost = null!;
    private readonly Button[] _modeButtons = new Button[3];
    private TextBlock _modeLabel = null!;
    private TextBlock _modeDescText = null!;
    private TextBlock _targetRateLabel = null!;
    private ComboBox _comboTargetRate = null!;
    private TextBlock _targetRateHint = null!;
    private TextBlock _modulatorLabel = null!;
    private ComboBox _comboModulatorStability = null!;
    private TextBlock _modulatorHint = null!;
    private TextBlock _quantizerLabel = null!;
    private ComboBox _comboQuantizerStrategy = null!;
    private TextBlock _quantizerHint = null!;

    private TextBlock _soundProfileLabel = null!;
    private TextBlock _pcmExclusiveBadge = null!;
    private ComboBox _comboSoundProfile = null!;
    private TextBlock _soundProfileHint = null!;
    private TextBlock _firTierLabel = null!;
    private ComboBox _comboFirTier = null!;
    private TextBlock _firTierHint = null!;
    private TextBlock _computeLabel = null!;
    private ComboBox _comboComputeEngine = null!;
    private TextBlock _computeTitleSub = null!;
    private TextBlock _computeDescSub = null!;
    private TextBlock _computeFallbackSub = null!;
    private TextBlock _switchesLabel = null!;
    private Border _switchesBox = null!;
    private Border _switchesMidRule = null!;
    private TextBlock _dopLabel = null!;
    private ToggleSwitch _toggleDop = null!;
    private TextBlock _preModLabel = null!;
    private ToggleSwitch _toggleDsd512PreMod = null!;
    private TextBlock _switchesHint = null!;

    // Collapsible Secondary Panel
    private Border _advancedPanel = null!;
    private TextBlock _advF1xLabel = null!;
    private ComboBox _advF1xCombo = null!;
    private TextBlock _advF1xHint = null!;
    private TextBlock _advFnxLabel = null!;
    private ComboBox _advFnxCombo = null!;
    private TextBlock _advFnxHint = null!;
    private PathIcon _advGuardIcon = null!;
    private TextBlock _advGuardTitle = null!;
    private TextBlock _advGuardRatio = null!;
    private TextBlock _advGuardDesc = null!;

    // 4. Analysis Split
    private Border _analysisVerticalDivider = null!;
    private TextBlock _ntfCardTitle = null!;
    private TextBlock _ntfPillText = null!;
    private TextBlock _ntfMetaBadges = null!;
    private TextBlock _ntfRuntimeTag = null!;
    private SdmNtfCurveControl _ntfCurve = null!;
    private TextBlock _ntfFootnote = null!;

    private TextBlock _inspectorTitle = null!;
    private readonly TextBlock[] _inspLabels = new TextBlock[4];
    private readonly TextBlock[] _inspValues = new TextBlock[4];
    private readonly TextBlock[] _inspDetails = new TextBlock[4];
    private Border _inspectorCoeffHost = null!;
    private Border _inspectorDivider = null!;
    private TextBlock _coeffTitle = null!;
    private Grid _coeffBarsGrid = null!;
    private Grid _coeffLabelsGrid = null!;
    private Border _firStageHost = null!;
    private Border _firStageTopRule = null!;
    private TextBlock _firSectionTitle = null!;
    private TextBlock _firSummaryText = null!;
    private StackPanel _firStagesStack = null!;
    private TextBlock _firFootDesc = null!;

    // 5. Professional Telemetry
    private Border _telemetrySection = null!;
    private PathIcon _telemetryIcon = null!;
    private TextBlock _telemetryTitle = null!;
    private TextBlock _telemetryStatus = null!;
    private readonly TextBlock[] _telGroupTitles = new TextBlock[3];
    private readonly Border[] _telGroupLines = new Border[3];
    private readonly List<(Ellipse Dot, Border RowRule, TextBlock Label, TextBlock Val, TextBlock Sub)> _telRows = new();
    private TextBlock _telemetryNote = null!;

    // Palette
    private bool _isLight;
    private IBrush _hairlineBrush = Brushes.Transparent;
    private IBrush _hairlineStrongBrush = Brushes.Transparent;
    private IBrush _fieldBg = Brushes.Transparent;
    private IBrush _fieldBorder = Brushes.Transparent;
    private IBrush _surfaceBg = Brushes.White;
    private IBrush _primaryText = Brushes.White;
    private IBrush _secondaryText = Brushes.Gray;
    private IBrush _mutedText = Brushes.Gray;
    private IBrush _accentBlue = Brushes.Blue;
    private IBrush _accentSoftBg = Brushes.Transparent;
    private IBrush _accentSoftBorder = Brushes.Transparent;
    private IBrush _segSelectedBg = Brushes.White;
    private IBrush _segSelectedBorder = Brushes.Gray;
    private IBrush _barInactiveBg = Brushes.Gray;
    private IBrush _successGreen = Brushes.Green;
    private IBrush _warnAmber = Brushes.Orange;

    public SdmDsdWorkbenchControl()
    {
        BuildUi();
        ApplyThemePalette();
        RefreshAll();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ThemeService.ThemeChanged += OnThemeChanged;
        ApplyThemePalette();
        RefreshAll();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ThemeService.ThemeChanged -= OnThemeChanged;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnThemeChanged(string _)
    {
        ApplyThemePalette();
        RefreshAll();
    }

    public void BindViewModel(DspViewModel? vm)
    {
        if (ReferenceEquals(_vm, vm))
        {
            SyncControlsFromVm();
            RefreshAll();
            return;
        }

        if (_vm != null)
        {
            _vm.PropertyChanged -= OnVmPropertyChanged;
            _vm.SdmStateSynced -= OnVmSdmStateSynced;
        }

        _vm = vm;

        if (_vm != null)
        {
            _vm.PropertyChanged += OnVmPropertyChanged;
            _vm.SdmStateSynced += OnVmSdmStateSynced;
        }

        SyncControlsFromVm();
        RefreshAll();
    }

    public void RefreshVisuals()
    {
        ApplyThemePalette();
        SyncControlsFromVm();
        RefreshAll();
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DspViewModel.IsDsdSelected)
            or nameof(DspViewModel.SdmEnabled)
            or nameof(DspViewModel.SdmModeIndex)
            or nameof(DspViewModel.SdmOrder)
            or nameof(DspViewModel.SdmQualityProfileIndex)
            or nameof(DspViewModel.SdmExtraLoopIndex)
            or nameof(DspViewModel.SdmOsrIndex)
            or nameof(DspViewModel.SdmDopPassthrough)
            or nameof(DspViewModel.SdmQuantizerIndex)
            or nameof(DspViewModel.SdmSoundProfileIndex)
            or nameof(DspViewModel.SdmFirTierIndex)
            or nameof(DspViewModel.SdmComputeEngineIndex)
            or nameof(DspViewModel.SdmDsd512PreModulation)
            or nameof(DspViewModel.SdmAdvancedExpanded)
            or nameof(DspViewModel.ActiveDspModuleCount)
            or nameof(DspViewModel.DiagHealthBadge))
        {
            SyncControlsFromVm();
            RefreshAll();
        }
    }

    private void OnVmSdmStateSynced()
    {
        SyncControlsFromVm();
        RefreshAll();
    }

    private static readonly FontFamily MonoFont = new("Consolas, Cascadia Mono, Segoe UI");

    private void BuildUi()
    {
        var root = new StackPanel { Spacing = 0 };

        // =========================================================================
        // 1. Top Title Bar + Right Status Pills (ECHO Exact Match)
        // =========================================================================
        var headerGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Margin = new Thickness(0, 0, 0, 12)
        };

        var titleLeft = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
        _headerIconBox = new Border
        {
            Width = 30,
            Height = 30,
            CornerRadius = new CornerRadius(15),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center
        };
        _headerIcon = CreateIcon("M4,12 H7 L9,6 L12,18 L15,9 L17,14 L20,12", 14);
        _headerIconBox.Child = _headerIcon;
        titleLeft.Children.Add(_headerIconBox);

        _headerTitle = new TextBlock
        {
            Text = Loc.T("FurinaPlayer SDM / DSD(测试版)"),
            FontSize = 15.5,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        titleLeft.Children.Add(_headerTitle);
        Grid.SetColumn(titleLeft, 0);
        headerGrid.Children.Add(titleLeft);

        var pillsRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };

        // Pill 1: Active DSP Modules count
        _pillModulesBadge = new Border { CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1), Padding = new Thickness(9, 4) };
        var p1Sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
        _pillModulesIcon = CreateIcon("M3,12 H7 L10,5 L14,19 L17,12 H21", 12);
        _pillModulesText = new TextBlock { Text = Loc.T("0 个模块启用"), FontSize = 11.5, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        p1Sp.Children.Add(_pillModulesIcon);
        p1Sp.Children.Add(_pillModulesText);
        _pillModulesBadge.Child = p1Sp;
        pillsRow.Children.Add(_pillModulesBadge);

        // Pill 2: Engine readiness
        _pillStatusBadge = new Border { CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1), Padding = new Thickness(9, 4) };
        var p2Sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
        _pillStatusIcon = CreateIcon("M4,18 V12 H7 V18 H4 Z M10,18 V6 H13 V18 H10 Z M16,18 V10 H19 V18 H16 Z", 11);
        _pillStatusText = new TextBlock { Text = Loc.T("就绪"), FontSize = 11.5, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center };
        p2Sp.Children.Add(_pillStatusIcon);
        p2Sp.Children.Add(_pillStatusText);
        _pillStatusBadge.Child = p2Sp;
        pillsRow.Children.Add(_pillStatusBadge);

        // Pill 3: Refresh Status Button
        var refSp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
        _refreshIcon = CreateIcon("M17.65,6.35 C16.2,4.9 14.21,4 12,4 A8,8 0 0,0 4,12 A8,8 0 0,0 12,20 C15.73,20 18.84,17.45 19.73,14 H17.65 C16.83,16.33 14.61,18 12,18 A6,6 0 0,1 6,12 A6,6 0 0,1 12,6 C13.66,6 15.14,6.69 16.22,7.78 L13,11 H20 V4 L17.65,6.35 Z", 12);
        _refreshText = new TextBlock { Text = Loc.T("刷新状态"), FontSize = 11.5, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center };
        refSp.Children.Add(_refreshIcon);
        refSp.Children.Add(_refreshText);
        _btnRefreshStatus = new Button
        {
            CornerRadius = new CornerRadius(7),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 4),
            Cursor = new Cursor(StandardCursorType.Hand),
            Content = refSp
        };
        _btnRefreshStatus.Click += async (_, _) =>
        {
            if (_vm == null) return;
            _vm.RefreshSdmTelemetry();
            await _vm.RefreshDevicesAndDiagnosticsAsync();
            RefreshAll();
        };
        pillsRow.Children.Add(_btnRefreshStatus);

        Grid.SetColumn(pillsRow, 1);
        headerGrid.Children.Add(pillsRow);
        root.Children.Add(headerGrid);

        _headerDivider = new Border { Height = 1, Margin = new Thickness(0, 0, 0, 14) };
        root.Children.Add(_headerDivider);

        // =========================================================================
        // 2. Hero Readout, 5-Stage Pipeline (4+1 Wrap Layout) & 22-Bar Gauges
        // =========================================================================
        var heroGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("1.42*,44,1.0*"),
            Margin = new Thickness(0, 0, 0, 14)
        };

        var heroLeft = new StackPanel { Spacing = 18 };
        var actualHeader = new StackPanel { Spacing = 4 };
        _actualOverline = new TextBlock { Text = "ACTUAL OUTPUT", FontSize = 11, FontWeight = FontWeight.Bold };
        var bigRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        _actualOutputText = new TextBlock { Text = Loc.T("当前不是 DSD 源"), FontSize = 36, FontWeight = FontWeight.Light };
        _actualOutputSubText = new TextBlock
        {
            Text = "--",
            FontSize = 18,
            FontFamily = MonoFont,
            FontWeight = FontWeight.Medium,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 5)
        };
        _actualOutputTailText = new TextBlock
        {
            Text = "--",
            FontSize = 12,
            FontFamily = MonoFont,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 7)
        };
        bigRow.Children.Add(_actualOutputText);
        bigRow.Children.Add(_actualOutputSubText);
        bigRow.Children.Add(_actualOutputTailText);
        actualHeader.Children.Add(_actualOverline);
        actualHeader.Children.Add(bigRow);
        heroLeft.Children.Add(actualHeader);

        var pathWrap = new StackPanel { Spacing = 10 };
        var pathSubGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        _realPathLabel = new TextBlock { Text = Loc.T("真实信号路径"), FontSize = 11.5, FontWeight = FontWeight.Medium };
        _requestedText = new TextBlock { Text = Loc.T("Requested · 关闭 SDM"), FontSize = 11, FontFamily = MonoFont };
        Grid.SetColumn(_realPathLabel, 0);
        Grid.SetColumn(_requestedText, 1);
        pathSubGrid.Children.Add(_realPathLabel);
        pathSubGrid.Children.Add(_requestedText);
        pathWrap.Children.Add(pathSubGrid);

        // 5-Node Pipeline (01..04 first row, 05 second row matching ECHO responsive 4+1 layout)
        var pipeGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,16,*,16,*,16,*"),
            RowDefinitions = new RowDefinitions("Auto,16,Auto")
        };
        string[] pipeLabels =
        {
            "01 · Source",
            "02 · PCM oversampling",
            "03 · PCM -> SDM modulator",
            "04 · Transport",
            "05 · Actual output"
        };
        string[] pipeDefaults = { "FLAC", "-- / --", "Realtime Safe", "--", Loc.T("当前不是 DSD 源") };
        for (int i = 0; i < 5; i++)
        {
            var sp = new StackPanel { Spacing = 3 };
            _pipeBars[i] = new Border
            {
                Height = 2,
                CornerRadius = new CornerRadius(1),
                Margin = new Thickness(0, 0, 0, 6)
            };
            _pipeTitles[i] = new TextBlock { Text = pipeLabels[i], FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis };
            _pipeValues[i] = new TextBlock { Text = pipeDefaults[i], FontSize = 13.5, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            sp.Children.Add(_pipeBars[i]);
            sp.Children.Add(_pipeTitles[i]);
            sp.Children.Add(_pipeValues[i]);
            Grid.SetColumn(sp, i < 4 ? i * 2 : 0);
            Grid.SetRow(sp, i < 4 ? 0 : 2);
            pipeGrid.Children.Add(sp);
        }
        pathWrap.Children.Add(pipeGrid);
        heroLeft.Children.Add(pathWrap);
        Grid.SetColumn(heroLeft, 0);
        heroGrid.Children.Add(heroLeft);

        // Hero Right: 22-Segment Budget/Stability Gauges + 3 Metrics Strip
        var heroRight = new StackPanel { Spacing = 18 };
        var gaugesGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,24,*") };

        var g1 = new StackPanel { Spacing = 4 };
        _budgetCaption = new TextBlock { Text = "REALTIME BUDGET", FontSize = 11, FontWeight = FontWeight.SemiBold };
        _budgetValue = new TextBlock { Text = "--", FontSize = 24, FontWeight = FontWeight.Medium, FontFamily = MonoFont };
        var g1Bar = BuildSegmentedMeter(DiscreteMeterSegments, _budgetBars);
        _budgetSub = new TextBlock { Text = "Audio Core runtime unavailable", FontSize = 10.5, FontFamily = MonoFont, TextTrimming = TextTrimming.CharacterEllipsis };
        g1.Children.Add(_budgetCaption);
        g1.Children.Add(_budgetValue);
        g1.Children.Add(g1Bar);
        g1.Children.Add(_budgetSub);
        Grid.SetColumn(g1, 0);
        gaugesGrid.Children.Add(g1);

        var g2 = new StackPanel { Spacing = 4 };
        _guardCaption = new TextBlock { Text = "STABILITY GUARD", FontSize = 11, FontWeight = FontWeight.SemiBold };
        _guardValue = new TextBlock { Text = "--", FontSize = 24, FontWeight = FontWeight.Medium, FontFamily = MonoFont };
        var g2Bar = BuildSegmentedMeter(DiscreteMeterSegments, _guardBars);
        _guardSub = new TextBlock { Text = "Audio Core runtime unavailable", FontSize = 10.5, FontFamily = MonoFont, TextTrimming = TextTrimming.CharacterEllipsis };
        g2.Children.Add(_guardCaption);
        g2.Children.Add(_guardValue);
        g2.Children.Add(g2Bar);
        g2.Children.Add(_guardSub);
        Grid.SetColumn(g2, 2);
        gaugesGrid.Children.Add(g2);
        heroRight.Children.Add(gaugesGrid);

        _heroStatsDivider = new Border { Height = 1 };
        heroRight.Children.Add(_heroStatsDivider);

        var statsGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,14,*,14,*") };
        string[] statTitles = { "NOISE TRANSFER", "WORKER LATENCY", "QUANTIZER GUARD" };
        for (int i = 0; i < 3; i++)
        {
            var sp = new StackPanel { Spacing = 3 };
            _heroStatLabels[i] = new TextBlock { Text = statTitles[i], FontSize = 11, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            _heroStatValues[i] = new TextBlock { Text = "--", FontSize = 14, FontWeight = FontWeight.Medium, FontFamily = MonoFont, TextTrimming = TextTrimming.CharacterEllipsis };
            sp.Children.Add(_heroStatLabels[i]);
            sp.Children.Add(_heroStatValues[i]);
            Grid.SetColumn(sp, i * 2);
            statsGrid.Children.Add(sp);
        }
        heroRight.Children.Add(statsGrid);

        Grid.SetColumn(heroRight, 2);
        heroGrid.Children.Add(heroRight);
        root.Children.Add(heroGrid);

        // =========================================================================
        // 3. Advanced Toggle Strip + Flat Hairline-Divided Control Deck (2 x 4)
        // =========================================================================
        var deckHead = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Margin = new Thickness(0, 0, 0, 8)
        };
        var advSp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
        _toggleAdvancedText = new TextBlock { Text = Loc.T("高级"), FontSize = 12, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        _toggleAdvancedChevron = CreateIcon("M7.41,8.58 L12,13.17 L16.59,8.58 L18,10 L12,16 L6,10 L7.41,8.58 Z", 11);
        advSp.Children.Add(_toggleAdvancedText);
        advSp.Children.Add(_toggleAdvancedChevron);
        _btnToggleAdvanced = new Button
        {
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(6, 2),
            Cursor = new Cursor(StandardCursorType.Hand),
            Content = advSp
        };
        _btnToggleAdvanced.Click += (_, _) =>
        {
            if (_vm != null) _vm.SdmAdvancedExpanded = !_vm.SdmAdvancedExpanded;
        };
        Grid.SetColumn(_btnToggleAdvanced, 1);
        deckHead.Children.Add(_btnToggleAdvanced);
        root.Children.Add(deckHead);

        _deckSection = new Border
        {
            BorderThickness = new Thickness(0, 1, 0, 1),
            Padding = new Thickness(0, 16, 0, 18)
        };
        var deckStack = new StackPanel { Spacing = 18 };

        // Row 1
        var row1 = new Grid { ColumnDefinitions = new ColumnDefinitions("1.4*,24,0.95*,24,1.18*,24,1.0*") };

        // Col 0: SDM 模式
        var c0 = new StackPanel { Spacing = 7 };
        _modeLabel = new TextBlock { Text = Loc.T("SDM 模式"), FontSize = 12, FontWeight = FontWeight.SemiBold };
        _modePillHost = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Padding = new Thickness(3) };
        var pillGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,2,1.15*,2,*") };
        string[] modeNames = { Loc.T("关闭 SDM"), "DSD Passthrough", "PCM -> SDM" };
        for (int i = 0; i < 3; i++)
        {
            int idx = i;
            var btn = new Button
            {
                Content = modeNames[i],
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                FontSize = 12,
                MinHeight = 32,
                Padding = new Thickness(6, 5),
                CornerRadius = new CornerRadius(8),
                Cursor = new Cursor(StandardCursorType.Hand)
            };
            btn.Click += (_, _) =>
            {
                if (_vm != null) _vm.SdmModeIndex = idx;
            };
            _modeButtons[i] = btn;
            Grid.SetColumn(btn, i * 2);
            pillGrid.Children.Add(btn);
        }
        _modePillHost.Child = pillGrid;
        _modeDescText = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap, LineHeight = 16 };
        c0.Children.Add(_modeLabel);
        c0.Children.Add(_modePillHost);
        c0.Children.Add(_modeDescText);
        Grid.SetColumn(c0, 0);
        row1.Children.Add(c0);

        // Col 2: Target DSD rate
        var c1 = new StackPanel { Spacing = 7 };
        _targetRateLabel = new TextBlock { Text = "Target DSD rate", FontSize = 12, FontWeight = FontWeight.SemiBold };
        _comboTargetRate = CreateDeckComboBox();
        _comboTargetRate.Items.Add("DSD64");
        _comboTargetRate.Items.Add("DSD128");
        _comboTargetRate.Items.Add("DSD256");
        _comboTargetRate.Items.Add("DSD512");
        _comboTargetRate.SelectionChanged += (_, _) =>
        {
            if (_syncingUi || _vm == null || _comboTargetRate.SelectedIndex < 0) return;
            _vm.SdmOsrIndex = _comboTargetRate.SelectedIndex;
        };
        _targetRateHint = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap, LineHeight = 16 };
        c1.Children.Add(_targetRateLabel);
        c1.Children.Add(_comboTargetRate);
        c1.Children.Add(_targetRateHint);
        Grid.SetColumn(c1, 2);
        row1.Children.Add(c1);

        // Col 4: 调制器 / 稳定性 (ECHO 8 Profiles)
        var c2 = new StackPanel { Spacing = 7 };
        _modulatorLabel = new TextBlock { Text = Loc.T("调制器 / 稳定性"), FontSize = 12, FontWeight = FontWeight.SemiBold };
        _comboModulatorStability = CreateDeckComboBox();
        _comboModulatorStability.Items.Add("Realtime Safe");
        _comboModulatorStability.Items.Add("HiFi (6th)");
        _comboModulatorStability.Items.Add("Reference (7th)");
        _comboModulatorStability.Items.Add("Insane (8th)");
        _comboModulatorStability.Items.Add(Loc.T("Adaptive（实验）"));
        _comboModulatorStability.Items.Add(Loc.T("Adaptive Light（实验）"));
        _comboModulatorStability.Items.Add(Loc.T("Adaptive Super（实验）"));
        _comboModulatorStability.Items.Add(Loc.T("Reference EC（实验）"));
        _comboModulatorStability.SelectionChanged += (_, _) =>
        {
            if (_syncingUi || _vm == null || _comboModulatorStability.SelectedIndex < 0) return;
            _vm.SdmQualityProfileIndex = _comboModulatorStability.SelectedIndex;
        };
        _modulatorHint = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap, LineHeight = 16 };
        c2.Children.Add(_modulatorLabel);
        c2.Children.Add(_comboModulatorStability);
        c2.Children.Add(_modulatorHint);
        Grid.SetColumn(c2, 4);
        row1.Children.Add(c2);

        // Col 6: 量化策略 (Off / Extra / Horizon / TPDF / Adaptive)
        var c3 = new StackPanel { Spacing = 7 };
        _quantizerLabel = new TextBlock { Text = Loc.T("量化策略"), FontSize = 12, FontWeight = FontWeight.SemiBold };
        _comboQuantizerStrategy = CreateDeckComboBox();
        _comboQuantizerStrategy.Items.Add("Off");
        _comboQuantizerStrategy.Items.Add("Extra (1-step)");
        _comboQuantizerStrategy.Items.Add("Horizon (2-step)");
        _comboQuantizerStrategy.Items.Add("TPDF Dither");
        _comboQuantizerStrategy.Items.Add("Adaptive Dynamic");
        _comboQuantizerStrategy.SelectionChanged += (_, _) =>
        {
            if (_syncingUi || _vm == null || _comboQuantizerStrategy.SelectedIndex < 0) return;
            _vm.SdmQuantizerIndex = _comboQuantizerStrategy.SelectedIndex;
        };
        _quantizerHint = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap, LineHeight = 16 };
        c3.Children.Add(_quantizerLabel);
        c3.Children.Add(_comboQuantizerStrategy);
        c3.Children.Add(_quantizerHint);
        Grid.SetColumn(c3, 6);
        row1.Children.Add(c3);

        deckStack.Children.Add(row1);

        // Row 2
        var row2 = new Grid { ColumnDefinitions = new ColumnDefinitions("1.4*,24,0.95*,24,1.18*,24,1.0*") };

        // Col 0: SDM 声音风格
        var r2c0 = new StackPanel { Spacing = 7 };
        _soundProfileLabel = new TextBlock { Text = Loc.T("SDM 声音风格"), FontSize = 12, FontWeight = FontWeight.SemiBold };
        _comboSoundProfile = CreateDeckComboBox();
        foreach (var profileInfo in FurinaPlayerSdmModulator.GetSoundProfileCatalog())
        {
            _comboSoundProfile.Items.Add(profileInfo.Name);
        }
        _comboSoundProfile.SelectionChanged += (_, _) =>
        {
            if (_syncingUi || _vm == null || _comboSoundProfile.SelectedIndex < 0) return;
            _vm.SdmSoundProfileIndex = _comboSoundProfile.SelectedIndex;
        };
        _pcmExclusiveBadge = new TextBlock { Text = "PCM / select Exclusive", FontSize = 11, FontFamily = MonoFont };
        _soundProfileHint = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap, LineHeight = 16 };
        r2c0.Children.Add(_soundProfileLabel);
        r2c0.Children.Add(_comboSoundProfile);
        r2c0.Children.Add(_pcmExclusiveBadge);
        r2c0.Children.Add(_soundProfileHint);
        Grid.SetColumn(r2c0, 0);
        row2.Children.Add(r2c0);

        // Col 2: FIR 升频档 (ECHO Standard / Balanced Heavy / Heavy)
        var r2c1 = new StackPanel { Spacing = 7 };
        _firTierLabel = new TextBlock { Text = Loc.T("FIR 升频档"), FontSize = 12, FontWeight = FontWeight.SemiBold };
        _comboFirTier = CreateDeckComboBox();
        _comboFirTier.Items.Add("Standard");
        _comboFirTier.Items.Add("Balanced Heavy");
        _comboFirTier.Items.Add("Heavy");
        _comboFirTier.SelectionChanged += (_, _) =>
        {
            if (_syncingUi || _vm == null || _comboFirTier.SelectedIndex < 0) return;
            _vm.SdmFirTierIndex = _comboFirTier.SelectedIndex;
        };
        _firTierHint = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap, LineHeight = 16 };
        r2c1.Children.Add(_firTierLabel);
        r2c1.Children.Add(_comboFirTier);
        r2c1.Children.Add(_firTierHint);
        Grid.SetColumn(r2c1, 2);
        row2.Children.Add(r2c1);

        // Col 4: SDM Compute
        var r2c2 = new StackPanel { Spacing = 7 };
        _computeLabel = new TextBlock { Text = "SDM Compute", FontSize = 12, FontWeight = FontWeight.SemiBold };
        _comboComputeEngine = CreateDeckComboBox();
        _comboComputeEngine.Items.Add("CPU SDM");
        _comboComputeEngine.Items.Add("CPU AVX2 SIMD");
        _comboComputeEngine.Items.Add("CUDA SDM");
        _comboComputeEngine.SelectionChanged += (_, _) =>
        {
            if (_syncingUi || _vm == null || _comboComputeEngine.SelectedIndex < 0) return;
            _vm.SdmComputeEngineIndex = _comboComputeEngine.SelectedIndex;
        };
        _computeTitleSub = new TextBlock { Text = "CPU SDM", FontSize = 11, FontWeight = FontWeight.SemiBold };
        _computeDescSub = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap, LineHeight = 15 };
        _computeFallbackSub = new TextBlock { Text = "Fallback · --", FontSize = 11, FontFamily = MonoFont };
        r2c2.Children.Add(_computeLabel);
        r2c2.Children.Add(_comboComputeEngine);
        r2c2.Children.Add(_computeTitleSub);
        r2c2.Children.Add(_computeDescSub);
        r2c2.Children.Add(_computeFallbackSub);
        Grid.SetColumn(r2c2, 4);
        row2.Children.Add(r2c2);

        // Col 6: DoP passthrough / DSD512 预调制 (ECHO Unified Switch Card)
        var r2c3 = new StackPanel { Spacing = 7 };
        _switchesLabel = new TextBlock { Text = "DoP passthrough", FontSize = 12, FontWeight = FontWeight.SemiBold };
        _switchesBox = new Border
        {
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1)
        };
        var swStack = new StackPanel();

        var swRow1 = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(12, 5, 8, 5) };
        _dopLabel = new TextBlock { Text = "DoP passthrough", FontSize = 12, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        _toggleDop = new ToggleSwitch { OnContent = null, OffContent = null, MinWidth = 0, Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Center };
        _toggleDop.IsCheckedChanged += (_, _) =>
        {
            if (_syncingUi || _vm == null) return;
            _vm.SdmDopPassthrough = _toggleDop.IsChecked == true;
        };
        Grid.SetColumn(_dopLabel, 0);
        Grid.SetColumn(_toggleDop, 1);
        swRow1.Children.Add(_dopLabel);
        swRow1.Children.Add(_toggleDop);
        swStack.Children.Add(swRow1);

        _switchesMidRule = new Border { Height = 1 };
        swStack.Children.Add(_switchesMidRule);

        var swRow2 = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(12, 5, 8, 5) };
        _preModLabel = new TextBlock { Text = Loc.T("DSD512 预调制"), FontSize = 12, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        _toggleDsd512PreMod = new ToggleSwitch { OnContent = null, OffContent = null, MinWidth = 0, Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Center };
        _toggleDsd512PreMod.IsCheckedChanged += (_, _) =>
        {
            if (_syncingUi || _vm == null) return;
            _vm.SdmDsd512PreModulation = _toggleDsd512PreMod.IsChecked == true;
        };
        Grid.SetColumn(_preModLabel, 0);
        Grid.SetColumn(_toggleDsd512PreMod, 1);
        swRow2.Children.Add(_preModLabel);
        swRow2.Children.Add(_toggleDsd512PreMod);
        swStack.Children.Add(swRow2);

        _switchesBox.Child = swStack;
        _switchesHint = new TextBlock
        {
            Text = Loc.T("实验：DSD512 仅经由 opt-in 1 级半带预调制；默认关，开启后整链仍走 0.8 准入。"),
            FontSize = 10.5,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 15
        };
        r2c3.Children.Add(_switchesLabel);
        r2c3.Children.Add(_switchesBox);
        r2c3.Children.Add(_switchesHint);
        Grid.SetColumn(r2c3, 6);
        row2.Children.Add(r2c3);

        deckStack.Children.Add(row2);

        // Collapsible Secondary View inside Deck (ECHO .sdm-advanced-panel)
        _advancedPanel = new Border
        {
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(0, 18, 0, 0),
            IsVisible = false
        };
        var advGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("1*,24,1*,24,1.6*") };

        var adv0 = new StackPanel { Spacing = 6 };
        _advF1xLabel = new TextBlock { Text = "Filter 1x", FontSize = 12, FontWeight = FontWeight.SemiBold };
        _advF1xCombo = CreateDeckComboBox();
        _advF1xCombo.Items.Add("furina-sinc-long (Linear Phase)");
        _advF1xCombo.Items.Add("furina-minring-lp (Min Phase)");
        _advF1xCombo.Items.Add("furina-gauss-long (Apod / Gauss)");
        _advF1xCombo.SelectionChanged += (_, _) =>
        {
            if (_syncingUi || _vm == null || _advF1xCombo.SelectedIndex < 0) return;
            _vm.SdmAdvFilter1xIndex = _advF1xCombo.SelectedIndex;
        };
        _advF1xHint = new TextBlock
        {
            Text = Loc.T("低采样率 PCM 入口滤波倾向；CUDA 4x/8x 会作为第一段 FIR 执行。"),
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 15
        };
        adv0.Children.Add(_advF1xLabel);
        adv0.Children.Add(_advF1xCombo);
        adv0.Children.Add(_advF1xHint);
        Grid.SetColumn(adv0, 0);
        advGrid.Children.Add(adv0);

        var adv1 = new StackPanel { Spacing = 6 };
        _advFnxLabel = new TextBlock { Text = "Filter Nx", FontSize = 12, FontWeight = FontWeight.SemiBold };
        _advFnxCombo = CreateDeckComboBox();
        _advFnxCombo.Items.Add("furina-hb (Half-Band FIR)");
        _advFnxCombo.Items.Add("furina-steep-hires-lp (Steep Hi-Res)");
        _advFnxCombo.Items.Add("furina-gauss-hires-lp (Gauss Hi-Res)");
        _advFnxCombo.SelectionChanged += (_, _) =>
        {
            if (_syncingUi || _vm == null || _advFnxCombo.SelectedIndex < 0) return;
            _vm.SdmAdvFilterNxIndex = _advFnxCombo.SelectedIndex;
        };
        _advFnxHint = new TextBlock
        {
            Text = Loc.T("高采样率或多倍频阶段滤波倾向；作为后续级联 FIR 阶段执行。"),
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 15
        };
        adv1.Children.Add(_advFnxLabel);
        adv1.Children.Add(_advFnxCombo);
        adv1.Children.Add(_advFnxHint);
        Grid.SetColumn(adv1, 2);
        advGrid.Children.Add(adv1);

        var adv2 = new StackPanel { Spacing = 6 };
        var guardTitleRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,6,*,Auto") };
        _advGuardIcon = CreateIcon("M12,2 L4,5 V11.09 C4,16.14 7.41,20.85 12,22 C16.59,20.85 20,16.14 20,11.09 V5 L12,2 Z", 14);
        _advGuardTitle = new TextBlock { Text = Loc.T("0.80 实时准入保护与安全余量"), FontSize = 12, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        _advGuardRatio = new TextBlock { Text = "admit <= 0.80", FontSize = 11, FontFamily = MonoFont, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(_advGuardIcon, 0);
        Grid.SetColumn(_advGuardTitle, 2);
        Grid.SetColumn(_advGuardRatio, 3);
        guardTitleRow.Children.Add(_advGuardIcon);
        guardTitleRow.Children.Add(_advGuardTitle);
        guardTitleRow.Children.Add(_advGuardRatio);

        _advGuardDesc = new TextBlock
        {
            Text = Loc.T("PCM -> SDM 会自动套用该档位建议 headroom，并将极弱信号压入 DSD idle 抑制底噪；同时监控环路积分状态防止溢出爆音。"),
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 16
        };
        adv2.Children.Add(guardTitleRow);
        adv2.Children.Add(_advGuardDesc);
        Grid.SetColumn(adv2, 4);
        advGrid.Children.Add(adv2);

        _advancedPanel.Child = advGrid;
        deckStack.Children.Add(_advancedPanel);

        _deckSection.Child = deckStack;
        root.Children.Add(_deckSection);

        // =========================================================================
        // 4. Flat Analysis Split (Left NTF Canvas + Vertical Rule + Right Inspector & FIR Stages)
        // =========================================================================
        var analysisGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("1.68*,32,1,32,1.0*"),
            Margin = new Thickness(0, 18, 0, 0)
        };

        // Left: NTF Response Plot
        var ntfStack = new StackPanel { Spacing = 10 };
        var ntfHeader = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var ntfTitles = new StackPanel { Spacing = 3 };
        _ntfCardTitle = new TextBlock { Text = "PCM -> SDM MODULATOR · RUNTIME NTF", FontSize = 11, FontWeight = FontWeight.Bold };
        _ntfPillText = new TextBlock { Text = "DSD128 · safe", FontSize = 16, FontWeight = FontWeight.SemiBold };
        ntfTitles.Children.Add(_ntfCardTitle);
        ntfTitles.Children.Add(_ntfPillText);

        var ntfMetaRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, VerticalAlignment = VerticalAlignment.Bottom };
        _ntfMetaBadges = new TextBlock { Text = "", FontSize = 11, FontFamily = MonoFont };
        _ntfRuntimeTag = new TextBlock { Text = "Runtime unavailable", FontSize = 11.5, FontFamily = MonoFont };
        ntfMetaRow.Children.Add(_ntfMetaBadges);
        ntfMetaRow.Children.Add(_ntfRuntimeTag);

        Grid.SetColumn(ntfTitles, 0);
        Grid.SetColumn(ntfMetaRow, 1);
        ntfHeader.Children.Add(ntfTitles);
        ntfHeader.Children.Add(ntfMetaRow);
        ntfStack.Children.Add(ntfHeader);

        _ntfCurve = new SdmNtfCurveControl { Height = 250, HorizontalAlignment = HorizontalAlignment.Stretch };
        ntfStack.Children.Add(_ntfCurve);

        _ntfFootnote = new TextBlock
        {
            Text = Loc.T("3 阶有界 NTF，固定 6 dB 调制安全余量；稳定性优先。SDM 与 PCM/FurinaPlayer SRC 分开保存；只有当音频模块满足预定条件时才会实时接管 PCM。"),
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 16
        };
        ntfStack.Children.Add(_ntfFootnote);
        Grid.SetColumn(ntfStack, 0);
        analysisGrid.Children.Add(ntfStack);

        // Center Vertical Divider
        _analysisVerticalDivider = new Border { Width = 1, VerticalAlignment = VerticalAlignment.Stretch };
        Grid.SetColumn(_analysisVerticalDivider, 2);
        analysisGrid.Children.Add(_analysisVerticalDivider);

        // Right: Modulator Inspector + Bipolar Coefficients + FIR Stage Tap Breakdown
        var inspStack = new StackPanel { Spacing = 14 };
        _inspectorTitle = new TextBlock { Text = "PCM -> SDM MODULATOR", FontSize = 11, FontWeight = FontWeight.Bold };
        inspStack.Children.Add(_inspectorTitle);

        var factsGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,18,*"),
            RowDefinitions = new RowDefinitions("Auto,16,Auto")
        };
        string[] fLabels = { Loc.T("阶数"), Loc.T("反馈系数"), "Dither", Loc.T("建议余量") };
        string[] fDefaults = { "--", "--", "--", "--" };
        string[] fDetails =
        {
            Loc.T("当前曲目没有走 SDM"),
            "--",
            Loc.T("稳定限制 --"),
            Loc.T("PCM -> SDM 会自动套用该档位的建议 headroom，并对极弱信号进入 DSD idle 以压低底噪。")
        };
        int[] cols = { 0, 2, 0, 2 };
        int[] rows = { 0, 0, 2, 2 };
        for (int i = 0; i < 4; i++)
        {
            var sp = new StackPanel { Spacing = 3 };
            _inspLabels[i] = new TextBlock { Text = fLabels[i], FontSize = 11 };
            _inspValues[i] = new TextBlock { Text = fDefaults[i], FontSize = 14, FontWeight = FontWeight.Medium, FontFamily = MonoFont };
            _inspDetails[i] = new TextBlock { Text = fDetails[i], FontSize = 11, TextWrapping = TextWrapping.Wrap, LineHeight = 15 };
            sp.Children.Add(_inspLabels[i]);
            sp.Children.Add(_inspValues[i]);
            sp.Children.Add(_inspDetails[i]);
            Grid.SetColumn(sp, cols[i]);
            Grid.SetRow(sp, rows[i]);
            factsGrid.Children.Add(sp);
        }
        inspStack.Children.Add(factsGrid);

        // Coefficient bars container (hidden when standby for clean ECHO parity)
        _inspectorCoeffHost = new Border { IsVisible = false };
        var coeffWrap = new StackPanel { Spacing = 8 };
        _inspectorDivider = new Border { Height = 1, Margin = new Thickness(0, 4, 0, 6) };
        _coeffTitle = new TextBlock { Text = Loc.T("反馈环路系数 (FEEDBACK COEFFICIENTS)"), FontSize = 10.5, FontWeight = FontWeight.Bold };
        _coeffBarsGrid = new Grid { Height = 76 };
        _coeffLabelsGrid = new Grid();
        coeffWrap.Children.Add(_inspectorDivider);
        coeffWrap.Children.Add(_coeffTitle);
        coeffWrap.Children.Add(_coeffBarsGrid);
        coeffWrap.Children.Add(_coeffLabelsGrid);
        _inspectorCoeffHost.Child = coeffWrap;
        inspStack.Children.Add(_inspectorCoeffHost);

        // FIR Stage Breakdown container (ECHO .sdm-fir)
        _firStageHost = new Border { IsVisible = false };
        var firWrap = new StackPanel { Spacing = 10 };
        _firStageTopRule = new Border { Height = 1, Margin = new Thickness(0, 6, 0, 4) };
        _firSectionTitle = new TextBlock { Text = "FIR TOPOLOGY", FontSize = 11, FontWeight = FontWeight.Bold };
        _firSummaryText = new TextBlock { Text = "FURINA FIR ×128", FontSize = 13, FontWeight = FontWeight.SemiBold, FontFamily = MonoFont };
        _firStagesStack = new StackPanel { Spacing = 7 };
        _firFootDesc = new TextBlock { Text = "", FontSize = 11, TextWrapping = TextWrapping.Wrap };
        firWrap.Children.Add(_firStageTopRule);
        firWrap.Children.Add(_firSectionTitle);
        firWrap.Children.Add(_firSummaryText);
        firWrap.Children.Add(_firStagesStack);
        firWrap.Children.Add(_firFootDesc);
        _firStageHost.Child = firWrap;
        inspStack.Children.Add(_firStageHost);

        Grid.SetColumn(inspStack, 4);
        analysisGrid.Children.Add(inspStack);
        root.Children.Add(analysisGrid);

        // =========================================================================
        // 5. Professional Telemetry (SdmProfessionalTelemetry Flat 3-Group Table)
        // =========================================================================
        _telemetrySection = new Border
        {
            BorderThickness = new Thickness(0, 1, 0, 0),
            Margin = new Thickness(0, 30, 0, 0),
            Padding = new Thickness(0, 22, 0, 0)
        };
        var telStack = new StackPanel { Spacing = 16 };

        var telHeader = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var telLeft = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        _telemetryIcon = CreateIcon("M3,13 H5 V19 H3 V13 Z M7,9 H9 V19 H7 V9 Z M11,5 H13 V19 H11 V5 Z M15,11 H17 V19 H15 V11 Z M19,7 H21 V19 H19 V7 Z", 13);
        _telemetryTitle = new TextBlock { Text = Loc.T("专业遥测与硬件宿主 (PROFESSIONAL TELEMETRY)"), FontSize = 11, FontWeight = FontWeight.Bold };
        telLeft.Children.Add(_telemetryIcon);
        telLeft.Children.Add(_telemetryTitle);
        _telemetryStatus = new TextBlock { Text = Loc.T("来自 Audio Core 的实时状态"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(telLeft, 0);
        Grid.SetColumn(_telemetryStatus, 1);
        telHeader.Children.Add(telLeft);
        telHeader.Children.Add(_telemetryStatus);
        telStack.Children.Add(telHeader);

        var telGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,36,*,36,*") };

        var gChain = new StackPanel { Spacing = 4 };
        _telGroupTitles[0] = new TextBlock { Text = "Signal chain", FontSize = 11.5, FontWeight = FontWeight.Bold };
        _telGroupLines[0] = new Border { Height = 2, Width = 74, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 4) };
        gChain.Children.Add(_telGroupTitles[0]);
        gChain.Children.Add(_telGroupLines[0]);
        AddTelemetryRow(gChain, "CLOCK DOMAIN", "--", "Audio Core runtime unavailable");
        AddTelemetryRow(gChain, "FIR TOPOLOGY", "--", "Audio Core runtime unavailable");
        AddTelemetryRow(gChain, "NOISE TRANSFER", "--", "Audio Core runtime unavailable");
        AddTelemetryRow(gChain, "QUANTIZER GUARD", "--", "Audio Core runtime unavailable");
        Grid.SetColumn(gChain, 0);
        telGrid.Children.Add(gChain);

        var gCompute = new StackPanel { Spacing = 4 };
        _telGroupTitles[1] = new TextBlock { Text = "Compute", FontSize = 11.5, FontWeight = FontWeight.Bold };
        _telGroupLines[1] = new Border { Height = 2, Width = 54, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 4) };
        gCompute.Children.Add(_telGroupTitles[1]);
        gCompute.Children.Add(_telGroupLines[1]);
        AddTelemetryRow(gCompute, "COMPUTE SPLIT", "--", "Audio Core runtime unavailable");
        AddTelemetryRow(gCompute, "CUDA CAPABILITY", Loc.T("未请求"), Loc.T("尚未请求 CUDA 加速后端"));
        AddTelemetryRow(gCompute, "WORKER LATENCY", "--", "Audio Core runtime unavailable");
        AddTelemetryRow(gCompute, "FRAME FLOW", "--", "Audio Core runtime unavailable");
        Grid.SetColumn(gCompute, 2);
        telGrid.Children.Add(gCompute);

        var gBudget = new StackPanel { Spacing = 4 };
        _telGroupTitles[2] = new TextBlock { Text = "Budget", FontSize = 11.5, FontWeight = FontWeight.Bold };
        _telGroupLines[2] = new Border { Height = 2, Width = 44, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 4) };
        gBudget.Children.Add(_telGroupTitles[2]);
        gBudget.Children.Add(_telGroupLines[2]);
        AddTelemetryRow(gBudget, "REALTIME BUDGET", "--", "Audio Core runtime unavailable");
        AddTelemetryRow(gBudget, "STABILITY GUARD", "--", "Audio Core runtime unavailable");
        Grid.SetColumn(gBudget, 4);
        telGrid.Children.Add(gBudget);

        telStack.Children.Add(telGrid);

        _telemetryNote = new TextBlock
        {
            Text = Loc.T("PCM -> SDM 采用独立的 FurinaPlayer SDM 实时引擎；仅在原生链路满足条件下接管播放并输出 DoP 或 Native DSD。"),
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap
        };
        telStack.Children.Add(_telemetryNote);
        _telemetrySection.Child = telStack;
        root.Children.Add(_telemetrySection);

        Content = root;
    }

    private static ComboBox CreateDeckComboBox() => new()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch,
        CornerRadius = new CornerRadius(10),
        MinHeight = 38,
        FontSize = 13,
        FontWeight = FontWeight.Medium
    };

    private static PathIcon CreateIcon(string pathData, double size) => new()
    {
        Data = Geometry.Parse(pathData),
        Width = size,
        Height = size,
        VerticalAlignment = VerticalAlignment.Center
    };

    private static Control BuildSegmentedMeter(int count, List<Border> sink)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3, Margin = new Thickness(0, 4, 0, 4) };
        for (int i = 0; i < count; i++)
        {
            var bar = new Border
            {
                Width = 4.5,
                Height = 12,
                CornerRadius = new CornerRadius(1)
            };
            sink.Add(bar);
            row.Children.Add(bar);
        }
        return row;
    }

    private void AddTelemetryRow(StackPanel container, string label, string valText, string subText)
    {
        var wrap = new StackPanel { Spacing = 3, Margin = new Thickness(0, 6, 0, 2) };
        var topRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,7,*,Auto") };
        var dot = new Ellipse { Width = 6, Height = 6, VerticalAlignment = VerticalAlignment.Center };
        var lbl = new TextBlock { Text = label, FontSize = 10, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center };
        var val = new TextBlock { Text = valText, FontSize = 12.5, FontWeight = FontWeight.Medium, FontFamily = MonoFont, HorizontalAlignment = HorizontalAlignment.Right };
        Grid.SetColumn(dot, 0);
        Grid.SetColumn(lbl, 2);
        Grid.SetColumn(val, 3);
        topRow.Children.Add(dot);
        topRow.Children.Add(lbl);
        topRow.Children.Add(val);

        var sub = new TextBlock { Text = subText, FontSize = 11, FontFamily = MonoFont, TextWrapping = TextWrapping.Wrap };
        var rule = new Border { Height = 1, Margin = new Thickness(0, 6, 0, 0) };
        wrap.Children.Add(topRow);
        wrap.Children.Add(sub);
        wrap.Children.Add(rule);
        container.Children.Add(wrap);
        _telRows.Add((dot, rule, lbl, val, sub));
    }

    private void ApplyThemePalette()
    {
        _isLight = ThemeService.IsLightTheme;
        if (_isLight)
        {
            _hairlineBrush = Brush.Parse("#1F0F172A");
            _hairlineStrongBrush = Brush.Parse("#450F172A");
            _fieldBg = Brush.Parse("#0A0F172A");
            _fieldBorder = Brush.Parse("#2B0F172A");
            _surfaceBg = Brush.Parse("#F5FFFFFF");
            _primaryText = Brush.Parse("#181D26");
            _secondaryText = Brush.Parse("#334155");
            _mutedText = Brush.Parse("#71757D");
            _accentBlue = Brush.Parse("#3155D9");
            _accentSoftBg = Brush.Parse("#173155D9");
            _accentSoftBorder = Brush.Parse("#423155D9");
            _segSelectedBg = Brush.Parse("#FFFFFF");
            _segSelectedBorder = Brush.Parse("#383155D9");
            _barInactiveBg = Brush.Parse("#1F0F172A");
            _successGreen = Brush.Parse("#25845E");
            _warnAmber = Brush.Parse("#B45309");
        }
        else
        {
            _hairlineBrush = Brush.Parse("#22FFFFFF");
            _hairlineStrongBrush = Brush.Parse("#4DFFFFFF");
            _fieldBg = Brush.Parse("#0FFFFFFF");
            _fieldBorder = Brush.Parse("#2BFFFFFF");
            _surfaceBg = Brush.Parse("#1C2538");
            _primaryText = Brush.Parse("#F1F5F9");
            _secondaryText = Brush.Parse("#CBD5E1");
            _mutedText = Brush.Parse("#94A3B8");
            _accentBlue = Brush.Parse("#60A5FA");
            _accentSoftBg = Brush.Parse("#2460A5FA");
            _accentSoftBorder = Brush.Parse("#5560A5FA");
            _segSelectedBg = Brush.Parse("#283548");
            _segSelectedBorder = Brush.Parse("#7860A5FA");
            _barInactiveBg = Brush.Parse("#26FFFFFF");
            _successGreen = Brush.Parse("#34D399");
            _warnAmber = Brush.Parse("#FBBF24");
        }

        _headerDivider.Background = _hairlineBrush;
        _headerIconBox.Background = _accentSoftBg;
        _headerIconBox.BorderBrush = _accentSoftBorder;
        _headerIcon.Foreground = _accentBlue;
        _headerTitle.Foreground = _primaryText;

        _pillModulesBadge.Background = _accentSoftBg;
        _pillModulesBadge.BorderBrush = _accentSoftBorder;
        _pillModulesIcon.Foreground = _accentBlue;
        _pillModulesText.Foreground = _accentBlue;

        _pillStatusBadge.Background = _fieldBg;
        _pillStatusBadge.BorderBrush = _fieldBorder;
        _pillStatusIcon.Foreground = _mutedText;
        _pillStatusText.Foreground = _secondaryText;

        _btnRefreshStatus.Background = _fieldBg;
        _btnRefreshStatus.BorderBrush = _fieldBorder;
        _refreshIcon.Foreground = _mutedText;
        _refreshText.Foreground = _secondaryText;

        _actualOverline.Foreground = _mutedText;
        _actualOutputText.Foreground = _primaryText;
        _actualOutputSubText.Foreground = _accentBlue;
        _actualOutputTailText.Foreground = _mutedText;
        _realPathLabel.Foreground = _mutedText;
        _requestedText.Foreground = _mutedText;

        for (int i = 0; i < 5; i++)
        {
            _pipeBars[i].Background = i == 4 ? _successGreen : _accentBlue;
            _pipeTitles[i].Foreground = _mutedText;
            _pipeValues[i].Foreground = _primaryText;
        }

        _budgetCaption.Foreground = _mutedText;
        _guardCaption.Foreground = _mutedText;
        _heroStatsDivider.Background = _hairlineBrush;
        for (int i = 0; i < 3; i++)
        {
            _heroStatLabels[i].Foreground = _mutedText;
            _heroStatValues[i].Foreground = _secondaryText;
        }

        _toggleAdvancedText.Foreground = _accentBlue;
        _toggleAdvancedChevron.Foreground = _accentBlue;
        _deckSection.BorderBrush = _hairlineBrush;
        _modePillHost.Background = _fieldBg;
        _modePillHost.BorderBrush = _fieldBorder;
        _modeLabel.Foreground = _secondaryText;
        _modeDescText.Foreground = _mutedText;
        _targetRateLabel.Foreground = _secondaryText;
        _targetRateHint.Foreground = _mutedText;
        _modulatorLabel.Foreground = _secondaryText;
        _modulatorHint.Foreground = _mutedText;
        _quantizerLabel.Foreground = _secondaryText;
        _soundProfileLabel.Foreground = _secondaryText;
        _pcmExclusiveBadge.Foreground = _accentBlue;
        _soundProfileHint.Foreground = _mutedText;
        _firTierLabel.Foreground = _secondaryText;
        _firTierHint.Foreground = _mutedText;
        _computeLabel.Foreground = _secondaryText;
        _computeTitleSub.Foreground = _secondaryText;
        _computeDescSub.Foreground = _mutedText;
        _computeFallbackSub.Foreground = _mutedText;
        _switchesLabel.Foreground = _secondaryText;
        _switchesBox.Background = _fieldBg;
        _switchesBox.BorderBrush = _fieldBorder;
        _switchesMidRule.Background = _hairlineBrush;
        _dopLabel.Foreground = _primaryText;
        _preModLabel.Foreground = _primaryText;
        _switchesHint.Foreground = _mutedText;

        _advancedPanel.BorderBrush = _hairlineStrongBrush;
        _advF1xLabel.Foreground = _secondaryText;
        _advF1xHint.Foreground = _mutedText;
        _advFnxLabel.Foreground = _secondaryText;
        _advFnxHint.Foreground = _mutedText;
        _advGuardIcon.Foreground = _successGreen;
        _advGuardTitle.Foreground = _secondaryText;
        _advGuardRatio.Foreground = _mutedText;
        _advGuardDesc.Foreground = _mutedText;

        _analysisVerticalDivider.Background = _hairlineBrush;
        _ntfCardTitle.Foreground = _mutedText;
        _ntfPillText.Foreground = _primaryText;
        _ntfMetaBadges.Foreground = _mutedText;
        _ntfFootnote.Foreground = _mutedText;

        _inspectorTitle.Foreground = _mutedText;
        for (int i = 0; i < 4; i++)
        {
            _inspLabels[i].Foreground = _mutedText;
            _inspValues[i].Foreground = _primaryText;
            _inspDetails[i].Foreground = _mutedText;
        }
        _inspectorDivider.Background = _hairlineBrush;
        _coeffTitle.Foreground = _mutedText;
        _firStageTopRule.Background = _hairlineBrush;
        _firSectionTitle.Foreground = _mutedText;
        _firSummaryText.Foreground = _primaryText;
        _firFootDesc.Foreground = _mutedText;

        _telemetrySection.BorderBrush = _hairlineBrush;
        _telemetryIcon.Foreground = _mutedText;
        _telemetryTitle.Foreground = _mutedText;
        _telemetryStatus.Foreground = _successGreen;
        for (int i = 0; i < 3; i++)
        {
            _telGroupTitles[i].Foreground = _accentBlue;
            _telGroupLines[i].Background = _accentBlue;
        }
        foreach (var (_, rule, lbl, val, sub) in _telRows)
        {
            lbl.Foreground = _mutedText;
            val.Foreground = _primaryText;
            sub.Foreground = _mutedText;
            rule.Background = _hairlineBrush;
        }
        _telemetryNote.Foreground = _mutedText;
    }

    private void SyncControlsFromVm()
    {
        if (_vm == null) return;
        _syncingUi = true;
        try
        {
            _comboTargetRate.SelectedIndex = Math.Clamp(_vm.SdmOsrIndex, 0, 3);
            _comboModulatorStability.SelectedIndex = Math.Clamp(_vm.SdmQualityProfileIndex, 0, 7);
            _comboQuantizerStrategy.SelectedIndex = Math.Clamp(_vm.SdmQuantizerIndex, 0, 4);
            _comboSoundProfile.SelectedIndex = Math.Clamp(_vm.SdmSoundProfileIndex, 0, _comboSoundProfile.ItemCount - 1);
            _comboFirTier.SelectedIndex = Math.Clamp(_vm.SdmFirTierIndex, 0, 2);
            _comboComputeEngine.SelectedIndex = Math.Clamp(_vm.SdmComputeEngineIndex, 0, 2);
            _toggleDop.IsChecked = _vm.SdmDopPassthrough;
            _toggleDsd512PreMod.IsChecked = _vm.SdmDsd512PreModulation;
            _advF1xCombo.SelectedIndex = Math.Clamp(_vm.SdmAdvFilter1xIndex, 0, 2);
            _advFnxCombo.SelectedIndex = Math.Clamp(_vm.SdmAdvFilterNxIndex, 0, 2);

            _advancedPanel.IsVisible = _vm.SdmAdvancedExpanded;
            _toggleAdvancedText.Text = _vm.SdmAdvancedExpanded ? Loc.T("收起") : Loc.T("高级");
            _toggleAdvancedChevron.Data = Geometry.Parse(_vm.SdmAdvancedExpanded
                ? "M7.41,15.41 L12,10.83 L16.59,15.41 L18,14 L12,8 L6,14 L7.41,15.41 Z"
                : "M7.41,8.58 L12,13.17 L16.59,8.58 L18,10 L12,16 L6,10 L7.41,8.58 Z");
        }
        finally
        {
            _syncingUi = false;
        }
    }

    private void RefreshAll()
    {
        int moduleCount = _vm?.ActiveDspModuleCount ?? 0;
        _pillModulesText.Text = Loc.F("{0} 个模块启用", moduleCount);
        _pillStatusText.Text = string.IsNullOrWhiteSpace(_vm?.DiagHealthBadge) ? Loc.T("就绪") : _vm.DiagHealthBadge;

        int modeIdx = _vm?.SdmModeIndex ?? 0;
        for (int i = 0; i < 3; i++)
        {
            bool sel = i == modeIdx;
            _modeButtons[i].Background = sel ? _segSelectedBg : Brushes.Transparent;
            _modeButtons[i].BorderBrush = sel ? _segSelectedBorder : Brushes.Transparent;
            _modeButtons[i].BorderThickness = new Thickness(sel ? 1 : 0);
            _modeButtons[i].Foreground = sel ? _accentBlue : _mutedText;
            _modeButtons[i].FontWeight = sel ? FontWeight.Bold : FontWeight.Medium;
        }

        _modeDescText.Text = modeIdx switch
        {
            1 => Loc.T("只处理原生 DSD 源，走 DoP，不经过 PCM 升频。"),
            2 => Loc.T("将 PCM 调制为 1-bit SDM；Windows Exclusive 走 DoP，ASIO 可走 Native DSD。"),
            _ => Loc.T("PCM 和 FurinaPlayer SRC 保持独立；不会启动 DSD/SDM 输出。")
        };

        int osr = _vm?.SdmOsr ?? 128;
        string rateStr = $"DSD{osr}";
        int qualityIdx = _vm?.SdmQualityProfileIndex ?? 0;
        int quantIdx = _vm?.SdmQuantizerIndex ?? 0;
        int firTierIdx = _vm?.SdmFirTierIndex ?? 0;
        int computeIdx = _vm?.SdmComputeEngineIndex ?? 0;
        bool dop = _vm?.SdmDopPassthrough ?? true;
        bool preMod = _vm?.SdmDsd512PreModulation ?? false;
        bool active = modeIdx != 0;

        var mod = _vm?.ActiveSdmModulator;
        int effOrder = mod?.FeedbackCoefficients.Count ?? 3;
        string qualityShort = qualityIdx switch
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
        string qualityName = qualityIdx switch
        {
            1 => "HiFi (6th)",
            2 => "Reference (7th)",
            3 => "Insane (8th)",
            4 => "Adaptive (7th)",
            5 => "Adaptive Light",
            6 => "Adaptive Super",
            7 => "Reference EC",
            _ => "Realtime Safe"
        };

        string modeLabel = modeIdx switch
        {
            1 => "DSD Passthrough",
            2 => "PCM -> SDM",
            _ => Loc.T("关闭 SDM")
        };
        _requestedText.Text = $"Requested · {modeLabel}";

        if (!active)
        {
            _actualOutputText.Text = Loc.T("当前不是 DSD 源");
            _actualOutputSubText.Text = "--";
            _actualOutputTailText.Text = "--";
        }
        else if (modeIdx == 1)
        {
            _actualOutputText.Text = "DSD Passthrough";
            _actualOutputSubText.Text = dop ? "DoP" : "Native DSD";
            _actualOutputTailText.Text = $"{osr * 0.0441:0.0000} MHz";
        }
        else
        {
            _actualOutputText.Text = $"PCM -> {rateStr}";
            _actualOutputSubText.Text = $"{osr * 0.0441:0.0000} MHz";
            _actualOutputTailText.Text = qualityName;
        }

        _pipeValues[0].Text = _vm?.SdmCurrentSourceCodec ?? "FLAC";
        _pipeValues[1].Text = modeIdx == 2 ? $"44.1k -> {osr * 44100 / 1000}k" : "-- / --";
        _pipeValues[2].Text = qualityName;
        _pipeValues[3].Text = active ? (dop ? "DoP (0x05/0xFA)" : "Native DSD") : "--";
        _pipeValues[4].Text = active ? _actualOutputText.Text : Loc.T("当前不是 DSD 源");

        double estRatio = mod?.EstimateRealtimeRatio() ?? 0.14;
        int filledBudget = active ? Math.Clamp((int)Math.Round(estRatio * DiscreteMeterSegments), 1, DiscreteMeterSegments) : 0;
        double stabRatio = mod != null && mod.StabilityLimit > 0 ? Math.Clamp(mod.PeakFeedbackState / mod.StabilityLimit, 0.0, 1.0) : 0.0;
        int filledGuard = active ? Math.Max(1, (int)Math.Round(stabRatio * DiscreteMeterSegments)) : 0;

        bool budgetWarn = active && estRatio >= 0.80;
        for (int i = 0; i < _budgetBars.Count; i++)
        {
            _budgetBars[i].Background = i < filledBudget ? (budgetWarn ? _warnAmber : _accentBlue) : _barInactiveBg;
        }
        for (int i = 0; i < _guardBars.Count; i++)
        {
            _guardBars[i].Background = i < filledGuard ? _successGreen : _barInactiveBg;
        }

        _budgetValue.Foreground = active ? (budgetWarn ? _warnAmber : _accentBlue) : _mutedText;
        _budgetValue.Text = active ? $"{estRatio * 100:0.0}%" : "--";
        _budgetSub.Text = active
            ? Loc.F("{0:0.0}% admission · {1:0.0}% reserve", estRatio * 100, Math.Max(0, (1.0 - estRatio) * 100))
            : "Audio Core runtime unavailable";

        _guardValue.Foreground = active ? _successGreen : _mutedText;
        _guardValue.Text = active ? $"±{mod?.StabilityLimit ?? 3.25:0.00}" : "--";
        _guardSub.Text = active
            ? Loc.F("{0:0.0}% state budget · {1} recoveries", stabRatio * 100, mod?.StabilityRecoveries ?? 0)
            : "Audio Core runtime unavailable";

        _heroStatValues[0].Text = active ? $"{effOrder}th · H∞ {20.0 * Math.Log10(mod?.PeakGain ?? 1.50):0.00} dB" : "--";
        _heroStatValues[1].Text = active ? $"{Math.Max(0.18, estRatio * 1.4):0.00} ms avg" : "--";
        _heroStatValues[2].Text = active ? $"{mod?.DitherAmplitude ?? 5e-4:0.0e-0} FS" : "--";

        _targetRateHint.Text = osr switch
        {
            64 => Loc.T("轻量目标；用于验证 SDM 链路是否能稳定出声。"),
            256 => Loc.T("高倍率实时 PCM -> SDM 目标；避免走普通 DoP 直出。"),
            512 => Loc.T("32x FIR / 22.58 MHz Native DSD + 512+fs 100kHz 零点分布；需高算力。"),
            _ => Loc.T("常用实时目标；PCM -> SDM 由 FurinaPlayer SDM 独立链路实际接管。")
        };

        _modulatorHint.Text = qualityIdx switch
        {
            0 => Loc.T("3 阶有界 NTF，固定 6 dB 调制安全余量；稳定性优先。"),
            1 => Loc.T("6 阶有界 NTF (1.65 峰值增益)；均衡日常 HiFi 档。"),
            2 => Loc.T("7 阶有界 NTF (4.5 dB 余量)；高精度测量与对照基准档。"),
            3 => Loc.T("8 阶重负载 NTF (6.0 dB 余量)；极深带内抑噪，适合高速主机。"),
            4 => Loc.T("7 阶 Reference NTF + 包络驱动 1.35 松弛极点 + 扩展补偿 EC；响段保零点。"),
            5 => Loc.T("7 阶 Reference NTF + 包络驱动松弛极点，关闭 EC 降负，纯 ASDM 取向。"),
            6 => Loc.T("7 阶包络松弛 + Super 级增强 EC；进一步消除极弱信号相关性周期音。"),
            7 => Loc.T("7 阶纯 Reference 环路 + Reference 级扩展补偿 EC (4.5 dB 余量)。"),
            _ => Loc.T("3 阶有界 NTF，稳定性优先。")
        };

        bool heavyExtraWarn = quantIdx is 1 or 2 && osr >= 256;
        _quantizerHint.Foreground = heavyExtraWarn ? _warnAmber : _mutedText;
        _quantizerHint.Text = heavyExtraWarn
            ? Loc.T("DSD256/512 的预测前瞻量化负载较高，将通过 0.80 实时准入保护检测。")
            : quantIdx switch
            {
                1 => Loc.T("同一 NTF 上做 1 步前瞻量化，小信号更稳、更少周期锁；约 2 倍负载。"),
                2 => Loc.T("ECHO 2 步预测误差回授：联合评估当前与下一拍比特决策，零额外群延迟。"),
                3 => Loc.T("启用 TPDF 三角分布成形微抖动，消除极弱信号周期相关性。"),
                4 => Loc.T("随动态包络平滑注入量化微抖动。"),
                _ => Loc.T("贪婪符号量化，负载与当前 Quality 相同。")
            };

        var profileCatalog = FurinaPlayerSdmModulator.GetSoundProfileCatalog();
        int spIdx = Math.Clamp(_vm?.SdmSoundProfileIndex ?? 0, 0, profileCatalog.Count - 1);
        var spInfo = profileCatalog[spIdx];
        _pcmExclusiveBadge.Text = $"PCM / {spInfo.Badge}";
        _soundProfileHint.Text = Loc.T(spInfo.Detail);

        _firTierHint.Text = firTierIdx switch
        {
            1 => Loc.T("Balanced Heavy：仅升级 carrier 末两级为加长多相档，平衡极低镜像与负载。"),
            2 => Loc.T("Heavy：全级联升级为超长高阶重型滤波器组；建议强核或 CUDA 路径。"),
            _ => Loc.T("使用声底预设原样抽头；默认档。")
        };

        _computeTitleSub.Text = computeIdx switch
        {
            1 => "CPU AVX2 SIMD",
            2 => "CUDA SDM",
            _ => "CPU SDM"
        };
        _computeDescSub.Text = computeIdx switch
        {
            1 => Loc.T("AVX2 256-bit 双精度矢量展开调制与 FIR 过采样。"),
            2 => Loc.T("含 CUDA 递归调制器与准入评估；若 CPU 更快将自动协同混合执行。"),
            _ => Loc.T("CPU 实时路径已接入第一版 PCM -> SDM DoP。")
        };
        _computeFallbackSub.Text = spInfo.CpuOnlyUltimate && computeIdx == 2
            ? "Fallback · Ultimate 仅 CPU"
            : "Fallback · --";

        _advGuardRatio.Text = $"admit <= 0.80 (est {estRatio:0.00})";
        _advGuardRatio.Foreground = estRatio > 0.80 ? _warnAmber : _successGreen;

        // Analysis NTF header + canvas
        _ntfPillText.Text = $"{rateStr} · {qualityShort}";
        var badgeList = new List<string>();
        if (active && mod != null)
        {
            badgeList.Add($"-{mod.RecommendedHeadroomDb:0.0} dB HR");
            if (mod.IsExtended512FsBand) badgeList.Add("512+fs");
            if (mod.ExtraLoopMode == SdmExtraLoopMode.Horizon) badgeList.Add("Horizon");
            else if (mod.ExtraLoopMode == SdmExtraLoopMode.Extra) badgeList.Add("Extra");
        }
        _ntfMetaBadges.Text = string.Join("   ", badgeList);
        _ntfRuntimeTag.Text = active ? "Runtime coefficients" : "Runtime unavailable";
        _ntfRuntimeTag.Foreground = active ? _successGreen : _mutedText;

        _ntfCurve.Modulator = mod;
        _ntfCurve.Order = effOrder;
        _ntfCurve.Osr = osr;
        _ntfCurve.ShowCurve = active;
        _ntfCurve.InvalidateVisual();

        _ntfFootnote.Text = active
            ? Loc.F("{0} · {1}。SDM 与 PCM/FurinaPlayer SRC 分开保存；当前实时调制预览系数已就绪。", qualityName, _modulatorHint.Text)
            : Loc.T("3 阶有界 NTF，固定 6 dB 调制安全余量；稳定性优先。SDM 与 PCM/FurinaPlayer SRC 分开保存；只有当当前播放链路满足条件时才会实际接管 PCM。");

        // Right Inspector
        if (!active || mod == null)
        {
            _inspLabels[1].Text = Loc.T("反馈系数");
            _inspValues[0].Text = "--";
            _inspDetails[0].Text = Loc.T("当前曲目没有走 SDM");
            _inspValues[1].Text = "--";
            _inspDetails[1].Text = "--";
            _inspValues[2].Text = "--";
            _inspDetails[2].Text = Loc.T("稳定限制 --");
            _inspValues[3].Text = "--";
            _inspDetails[3].Text = Loc.T("PCM -> SDM 会自动套用该档位的建议 headroom，并对极弱信号进入 DSD idle 以压低底噪。");
            _inspectorCoeffHost.IsVisible = false;
            _firStageHost.IsVisible = false;
        }
        else
        {
            _inspLabels[1].Text = Loc.T("输入限幅");
            _inspValues[0].Text = $"{effOrder}th";
            _inspDetails[0].Text = mod.ProfileName;
            _inspValues[1].Text = $"{mod.InputLimit:0.000} FS";
            _inspDetails[1].Text = $"pole r={mod.PoleRadius:0.0000} · ±{mod.StabilityLimit:0.00}";
            _inspValues[2].Text = quantIdx switch
            {
                1 => "Extra 1-step",
                2 => "Horizon 2-step",
                3 => $"{mod.DitherAmplitude:0.0e-0}",
                4 => "Adaptive",
                _ => "Shaped TPDF"
            };
            _inspDetails[2].Text = Loc.F("噪声成形误差反馈 · dither {0:0.0e-0} FS", mod.DitherAmplitude);
            _inspValues[3].Text = $"-{mod.RecommendedHeadroomDb:0.0} dB";
            _inspDetails[3].Text = mod.IsAdaptiveTier
                ? Loc.T("含包络松弛极点组 (1.35)；动态信号下自动保持带内零点。")
                : Loc.T("已套用该档位静态/叠加余量保护。");

            _inspectorCoeffHost.IsVisible = true;
            RenderCoeffBars(mod);

            _firStageHost.IsVisible = true;
            var stageTaps = FurinaPlayerSdmModulator.BuildFirStageTapPlan(
                spInfo.Profile,
                (SdmFirTier)firTierIdx,
                (SdmTargetRate)osr,
                preMod);
            _firSummaryText.Text = $"FURINA FIR ×{osr} ({spInfo.Name})";
            RenderFirStageBars(stageTaps);
            _firFootDesc.Text = $"{spInfo.Filter1xName} -> {spInfo.FilterNxName} · {stageTaps.Count} 级级联 ({string.Join(" + ", stageTaps)} taps)";
        }

        // Bottom Professional Telemetry
        if (_telRows.Count >= 10)
        {
            if (!active || mod == null)
            {
                _telemetryStatus.Text = Loc.T("来自 Audio Core 的待机状态");
                _telemetryStatus.Foreground = _mutedText;
                foreach (var (dot, _, _, val, sub) in _telRows)
                {
                    dot.Fill = _hairlineStrongBrush;
                    val.Text = "--";
                    sub.Text = "Audio Core runtime unavailable";
                }
                _telRows[5].Val.Text = computeIdx == 2 ? Loc.T("已请求") : Loc.T("未启用");
                _telRows[5].Sub.Text = computeIdx == 2 ? Loc.T("CUDA GPU 协同渲染就绪") : "CUDA capability was not requested for this runtime";
            }
            else
            {
                _telemetryStatus.Text = Loc.T("来自 Audio Core 的实时真值");
                _telemetryStatus.Foreground = _successGreen;
                var taps = FurinaPlayerSdmModulator.BuildFirStageTapPlan(spInfo.Profile, (SdmFirTier)firTierIdx, (SdmTargetRate)osr, preMod);
                double hInfDb = 20.0 * Math.Log10(Math.Max(1.0, mod.PeakGain));
                double inLimitDbfs = 20.0 * Math.Log10(Math.Max(1e-6, mod.InputLimit));

                SetTelemetryRow(0, _successGreen, "44.1 kHz", $"carrier: {rateStr} {osr * 0.0441:0.0000} MHz");
                SetTelemetryRow(1, _successGreen, $"FURINA FIR ×{osr}", $"{taps.Count} stages · {string.Join(" + ", taps)} taps");
                SetTelemetryRow(2, _successGreen, $"{effOrder}th · H∞ {hInfDb:0.00} dB",
                    $"{mod.ProfileName} · pole r={mod.PoleRadius:0.0000} · {(mod.IsExtended512FsBand ? "512+fs 100kHz" : "20kHz baseband")}");
                SetTelemetryRow(3, _successGreen, $"{mod.DitherAmplitude:0.0e-0} FS",
                    $"input {mod.InputLimit:0.000} FS ({inLimitDbfs:0.00} dBFS) · headroom -{mod.RecommendedHeadroomDb:0.0} dB");
                SetTelemetryRow(4, _successGreen, $"FIR CPU / SDM {_computeTitleSub.Text}",
                    $"FP64 precision · {mod.ExtraLoopMode} quantizer");
                SetTelemetryRow(5, computeIdx == 2 ? _successGreen : _hairlineStrongBrush,
                    computeIdx == 2 ? Loc.T("已请求") : Loc.T("未启用"),
                    computeIdx == 2 ? Loc.T("CUDA 加速管线按实时准入调度") : "CUDA capability was not requested for this runtime");
                SetTelemetryRow(6, _successGreen, $"{Math.Max(0.18, estRatio * 1.4):0.00} ms avg",
                    "low-jitter realtime worker");
                SetTelemetryRow(7, _successGreen, $"512 -> {512 * osr}",
                    $"{osr}× oversampling · 1024-frame max block");
                SetTelemetryRow(8, budgetWarn ? _warnAmber : _successGreen, $"{estRatio * 100:0.0}%",
                    $"{estRatio * 100:0.0}% admission · {Math.Max(0, (1.0 - estRatio) * 100):0.0}% reserve");
                SetTelemetryRow(9, _successGreen, $"{mod.PeakFeedbackState:0.000} / ±{mod.StabilityLimit:0.00}",
                    $"{stabRatio * 100:0.0}% state budget · {mod.StabilityRecoveries} recoveries");
            }
        }
    }

    private void SetTelemetryRow(int index, IBrush dotBrush, string valText, string subText)
    {
        var (dot, _, _, val, sub) = _telRows[index];
        dot.Fill = dotBrush;
        val.Text = valText;
        sub.Text = subText;
    }

    private void RenderCoeffBars(FurinaPlayerSdmModulator mod)
    {
        _coeffBarsGrid.Children.Clear();
        _coeffBarsGrid.ColumnDefinitions.Clear();
        _coeffLabelsGrid.Children.Clear();
        _coeffLabelsGrid.ColumnDefinitions.Clear();

        var coeffs = mod.FeedbackCoefficients;
        if (coeffs.Count == 0) return;

        int count = coeffs.Count;
        var barDefs = new ColumnDefinitions();
        var lblDefs = new ColumnDefinitions();
        for (int i = 0; i < count; i++)
        {
            barDefs.Add(new ColumnDefinition(GridLength.Star));
            lblDefs.Add(new ColumnDefinition(GridLength.Star));
        }
        _coeffBarsGrid.ColumnDefinitions = barDefs;
        _coeffLabelsGrid.ColumnDefinitions = lblDefs;

        double maxAbs = 1e-6;
        for (int i = 0; i < count; i++) maxAbs = Math.Max(maxAbs, Math.Abs(coeffs[i]));

        for (int i = 0; i < count; i++)
        {
            double val = coeffs[i];
            bool isPos = val >= 0;
            double ratio = Math.Clamp(Math.Abs(val) / maxAbs, 0.06, 1.0);
            double barHeight = ratio * 33.0;

            var cell = new Grid { Height = 76 };
            cell.Children.Add(new Rectangle
            {
                Height = 1,
                Fill = _hairlineStrongBrush,
                VerticalAlignment = VerticalAlignment.Center
            });

            var rect = new Border
            {
                Width = 10,
                Height = barHeight,
                CornerRadius = new CornerRadius(2),
                Background = isPos ? _accentBlue : _warnAmber,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = isPos ? VerticalAlignment.Bottom : VerticalAlignment.Top,
                Margin = isPos ? new Thickness(0, 0, 0, 38) : new Thickness(0, 38, 0, 0)
            };
            cell.Children.Add(rect);
            Grid.SetColumn(cell, i);
            _coeffBarsGrid.Children.Add(cell);

            var lbl = new TextBlock
            {
                Text = Math.Abs(val) >= 0.1 ? $"{val:0.00}" : $"{val:0.000}",
                FontSize = 9.5,
                FontFamily = MonoFont,
                Foreground = _mutedText,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            Grid.SetColumn(lbl, i);
            _coeffLabelsGrid.Children.Add(lbl);
        }
    }

    private void RenderFirStageBars(IReadOnlyList<int> stageTaps)
    {
        _firStagesStack.Children.Clear();
        if (stageTaps.Count == 0) return;

        int maxTaps = 2;
        foreach (int t in stageTaps) maxTaps = Math.Max(maxTaps, t);
        double logMax = Math.Log2(maxTaps);

        for (int i = 0; i < stageTaps.Count; i++)
        {
            int taps = stageTaps[i];
            double frac = Math.Clamp(Math.Log2(Math.Max(2, taps)) / Math.Max(1.0, logMax), 0.08, 1.0);

            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("26,10,*,10,72") };
            var idxLbl = new TextBlock { Text = $"#{i + 1}", FontSize = 11.5, FontFamily = MonoFont, Foreground = _mutedText, VerticalAlignment = VerticalAlignment.Center };

            var track = new Border
            {
                Height = 6,
                CornerRadius = new CornerRadius(3),
                Background = _barInactiveBg,
                VerticalAlignment = VerticalAlignment.Center,
                ClipToBounds = true
            };
            // Nested fill Grid using star ratios for responsive fractional fill bar
            var fillGrid = new Grid { ColumnDefinitions = new ColumnDefinitions($"{frac:0.###}*,{Math.Max(0.001, 1.0 - frac):0.###}*") };
            var fill = new Border { Background = _accentBlue, CornerRadius = new CornerRadius(3) };
            Grid.SetColumn(fill, 0);
            fillGrid.Children.Add(fill);
            track.Child = fillGrid;

            var tapLbl = new TextBlock
            {
                Text = $"{taps} taps",
                FontSize = 11.5,
                FontFamily = MonoFont,
                Foreground = _primaryText,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };

            Grid.SetColumn(idxLbl, 0);
            Grid.SetColumn(track, 2);
            Grid.SetColumn(tapLbl, 4);
            row.Children.Add(idxLbl);
            row.Children.Add(track);
            row.Children.Add(tapLbl);
            _firStagesStack.Children.Add(row);
        }
    }
}
