using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using FurinaPlayer.Audio.Dsp;
using FurinaPlayer.Avalonia.Services;
using FurinaPlayer.Avalonia.ViewModels;

namespace FurinaPlayer.Avalonia.Controls;

/// <summary>
/// Full studio Master Dynamics Compressor workbench (1:1 port of WinUI 3 DspPage.Compressor),
/// featuring real-time L/R Peak/RMS &amp; GR telemetry, draggable Dynamic Transfer Curve,
/// primary 基础控制 + secondary 高级检测与联动 views, 8-second GR history plot, and Draft/Apply flow.
/// </summary>
public sealed class CompressorWorkbenchControl : UserControl
{
    private DspViewModel? _vm;
    private bool _suppressUiEvents;
    private bool _isDirty;
    private bool _isAdvancedMode;

    // Draft parameter state
    private bool _draftEnabled;
    private double _draftThresholdDb = -18.0;
    private double _draftRatio = 4.0;
    private double _draftAttackMs = 10.0;
    private double _draftReleaseMs = 120.0;
    private double _draftKneeDb = 6.0;
    private double _draftMakeupDb = 0.0;
    private double _draftMix = 1.0;
    private string _draftDetectorMode = "Peak";
    private bool _draftSidechainHp;
    private double _draftSidechainHpHz = 80.0;
    private bool _draftAutoRelease;
    private double _draftRangeDb = 60.0;
    private double _draftStereoLink = 1.0;

    // Tracked UI elements for theme refresh
    private readonly List<Border> _cardBorders = new();
    private readonly List<TextBlock> _primaryTexts = new();
    private readonly List<TextBlock> _secondaryTexts = new();
    private readonly List<TextBlock> _mutedTexts = new();
    private readonly List<Button> _neutralActionButtons = new();
    private readonly List<Control> _meterTracks = new();

    // Header & Toolbar controls
    private Border _titleBadge = null!;
    private TextBlock _titleIconText = null!;
    private Button _powerBtn = null!;
    private TextBlock _powerIconText = null!;
    private TextBlock _powerLabelText = null!;
    private Button _resetBtn = null!;
    private TextBlock _resetLabelText = null!;
    private Button _applyBtn = null!;
    private TextBlock _applyIconText = null!;
    private TextBlock _applyLabelText = null!;
    private Border _pendingBadge = null!;
    private TextBlock _pendingBadgeText = null!;
    private TextBlock _applyHintText = null!;

    // Mode switcher (Primary: 基础控制 / Secondary: 高级检测与联动)
    private Border _modePillContainer = null!;
    private Button _btnModeBasic = null!;
    private Button _btnModeAdvanced = null!;
    private Border _basicControlsCard = null!;
    private Border _advancedControlsCard = null!;

    // Top telemetry meters
    private TextBlock _inputHeadlineText = null!;
    private DualChannelLevelBar _inputBarL = null!;
    private TextBlock _inputDbTextL = null!;
    private DualChannelLevelBar _inputBarR = null!;
    private TextBlock _inputDbTextR = null!;

    private TextBlock _grHeadlineText = null!;
    private Border _grMeterTrack = null!;
    private Border _grReductionFill = null!;
    private TextBlock _headroomText = null!;

    private TextBlock _outputHeadlineText = null!;
    private DualChannelLevelBar _outputBarL = null!;
    private TextBlock _outputDbTextL = null!;
    private DualChannelLevelBar _outputBarR = null!;
    private TextBlock _outputDbTextR = null!;

    // Transfer curve + GR history canvases
    private Border _curveRatioPill = null!;
    private TextBlock _curveRatioText = null!;
    private CompressorCurveCanvas _curveCanvas = null!;
    private CompressorGrHistoryCanvas _historyCanvas = null!;

    // Basic controls
    private Border _detPillContainer = null!;
    private Button _btnDetPeak = null!;
    private Button _btnDetRms = null!;
    private Slider _sliderThreshold = null!;
    private TextBlock _valThreshold = null!;
    private Slider _sliderRatio = null!;
    private TextBlock _valRatio = null!;
    private Slider _sliderAttack = null!;
    private TextBlock _valAttack = null!;
    private Slider _sliderRelease = null!;
    private TextBlock _valRelease = null!;
    private Slider _sliderMakeup = null!;
    private TextBlock _valMakeup = null!;
    private Slider _sliderMix = null!;
    private TextBlock _valMix = null!;

    // Advanced controls (secondary view)
    private ToggleSwitch _toggleSidechainHp = null!;
    private Slider _sliderSidechainHpHz = null!;
    private TextBlock _valSidechainHpHz = null!;
    private ToggleSwitch _toggleAutoRelease = null!;
    private Slider _sliderKnee = null!;
    private TextBlock _valKnee = null!;
    private Slider _sliderRange = null!;
    private TextBlock _valRange = null!;
    private Slider _sliderStereoLink = null!;
    private TextBlock _valStereoLink = null!;

    private readonly float[] _grHistory = new float[100];
    private int _grHistoryIndex;

    public CompressorWorkbenchControl()
    {
        BuildLayout();
        ApplyTheme(!ThemeService.IsLightTheme);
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

    public void BindViewModel(DspViewModel? vm)
    {
        if (_vm != null)
        {
            _vm.CompressorTelemetryTicked -= UpdateTelemetryTick;
            _vm.CompressorStateSynced -= OnVmCompressorStateSynced;
            _vm.PropertyChanged -= OnVmPropertyChanged;
        }

        _vm = vm;
        if (_vm != null)
        {
            _vm.CompressorTelemetryTicked += UpdateTelemetryTick;
            _vm.CompressorStateSynced += OnVmCompressorStateSynced;
            _vm.PropertyChanged += OnVmPropertyChanged;
            InitDraftFromVm();
            SwitchMode(_vm.IsCompressorAdvancedMode);
        }

        RefreshVisuals();
    }

    public void RefreshVisuals()
    {
        SyncControlsFromDraft();
        UpdateCurveVisuals();
        UpdateDirtyStateBadge();
        UpdatePowerButtonVisuals();
        UpdateModePillVisuals();
        UpdateDetectorPillVisuals();
        ApplyTheme(!ThemeService.IsLightTheme);
    }

    private void OnVmCompressorStateSynced()
    {
        InitDraftFromVm();
        RefreshVisuals();
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_vm == null) return;
        if (e.PropertyName == nameof(DspViewModel.IsCompressorAdvancedMode))
        {
            SwitchMode(_vm.IsCompressorAdvancedMode);
        }
        else if (e.PropertyName == nameof(DspViewModel.CompressorEnabled) && _draftEnabled != _vm.CompressorEnabled)
        {
            _draftEnabled = _vm.CompressorEnabled;
            UpdatePowerButtonVisuals();
        }
    }

    private void InitDraftFromVm()
    {
        if (_vm == null) return;
        _draftEnabled = _vm.CompressorEnabled;
        _draftThresholdDb = _vm.CompressorThresholdDb;
        _draftRatio = _vm.CompressorRatio;
        _draftAttackMs = _vm.CompressorAttackMs;
        _draftReleaseMs = _vm.CompressorReleaseMs;
        _draftKneeDb = _vm.CompressorKneeDb;
        _draftMakeupDb = Math.Clamp(_vm.CompressorMakeupDb, 0.0, 24.0);
        _draftMix = _vm.CompressorMix;
        _draftDetectorMode = _vm.CompressorDetectorModeIndex == 1 ? "RMS" : "Peak";
        _draftSidechainHp = _vm.CompressorSidechainHpEnabled;
        _draftSidechainHpHz = _vm.CompressorSidechainHpHz;
        _draftAutoRelease = _vm.CompressorAutoRelease;
        _draftRangeDb = _vm.CompressorRangeDb;
        _draftStereoLink = _vm.CompressorStereoLink;
    }

    #region Layout Construction
    private void BuildLayout()
    {
        var rootStack = new StackPanel
        {
            Spacing = 12,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        rootStack.Children.Add(BuildTopHeader());
        rootStack.Children.Add(BuildActionToolbar());
        rootStack.Children.Add(BuildMetersStrip());

        var leadHint = new TextBlock
        {
            Text = "左右拖动曲线调整阈值。压缩比、启动、释放和补偿在滑杆上。",
            FontSize = 12,
            Margin = new Thickness(2, -2, 0, 0)
        };
        _mutedTexts.Add(leadHint);
        rootStack.Children.Add(leadHint);

        rootStack.Children.Add(BuildMainStage());
        rootStack.Children.Add(BuildHistorySection());

        Content = rootStack;
    }

    private Control BuildTopHeader()
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center
        };

        _titleIconText = new TextBlock
        {
            Text = "◎",
            FontSize = 16,
            FontWeight = FontWeight.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        _titleBadge = new Border
        {
            Width = 32,
            Height = 32,
            CornerRadius = new CornerRadius(16),
            Child = _titleIconText
        };
        row.Children.Add(_titleBadge);

        var title = new TextBlock
        {
            Text = "压缩器",
            FontSize = 20,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _primaryTexts.Add(title);
        row.Children.Add(title);

        return row;
    }

    private Control BuildActionToolbar()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };

        var leftRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center
        };

        _powerIconText = new TextBlock { Text = "⏻", FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center };
        _powerLabelText = new TextBlock { Text = "已旁路", FontSize = 12, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center };
        _powerBtn = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children = { _powerIconText, _powerLabelText }
            },
            Padding = new Thickness(12, 6),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1)
        };
        _powerBtn.Click += (_, _) =>
        {
            _draftEnabled = !_draftEnabled;
            if (_vm != null)
            {
                _vm.CompressorEnabled = _draftEnabled;
            }
            UpdatePowerButtonVisuals();
        };
        leftRow.Children.Add(_powerBtn);

        var resetIcon = new TextBlock { Text = "↺", FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center };
        _mutedTexts.Add(resetIcon);
        _resetLabelText = new TextBlock { Text = "恢复默认", FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        _secondaryTexts.Add(_resetLabelText);
        _resetBtn = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children = { resetIcon, _resetLabelText }
            },
            Padding = new Thickness(12, 6),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1)
        };
        _resetBtn.Click += (_, _) => ResetDraftDefaults();
        _neutralActionButtons.Add(_resetBtn);
        leftRow.Children.Add(_resetBtn);

        _applyIconText = new TextBlock { Text = "▤", FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
        _applyLabelText = new TextBlock { Text = "应用参数", FontSize = 12, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        _applyBtn = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children = { _applyIconText, _applyLabelText }
            },
            Padding = new Thickness(12, 6),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1)
        };
        _applyBtn.Click += (_, _) => ApplyDraftToEngine();
        leftRow.Children.Add(_applyBtn);

        _pendingBadgeText = new TextBlock
        {
            Text = "未应用 · 1",
            FontSize = 11,
            FontWeight = FontWeight.SemiBold
        };
        _pendingBadge = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(11),
            Padding = new Thickness(8, 3),
            Child = _pendingBadgeText,
            IsVisible = false,
            VerticalAlignment = VerticalAlignment.Center
        };
        leftRow.Children.Add(_pendingBadge);

        Grid.SetColumn(leftRow, 0);
        grid.Children.Add(leftRow);

        _modePillContainer = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(3),
            VerticalAlignment = VerticalAlignment.Center
        };
        var modeRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };

        _btnModeBasic = new Button
        {
            Content = "基础控制",
            Padding = new Thickness(14, 5),
            CornerRadius = new CornerRadius(13),
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            BorderThickness = new Thickness(0)
        };
        _btnModeBasic.Click += (_, _) => SwitchMode(false);

        _btnModeAdvanced = new Button
        {
            Content = "高级检测与联动",
            Padding = new Thickness(14, 5),
            CornerRadius = new CornerRadius(13),
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            BorderThickness = new Thickness(0)
        };
        _btnModeAdvanced.Click += (_, _) => SwitchMode(true);

        modeRow.Children.Add(_btnModeBasic);
        modeRow.Children.Add(_btnModeAdvanced);
        _modePillContainer.Child = modeRow;

        Grid.SetColumn(_modePillContainer, 1);
        grid.Children.Add(_modePillContainer);

        return grid;
    }

    private Control BuildMetersStrip()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,12,0.85*,12,*") };

        // Input Card
        var inputCard = CreateCard(new Thickness(16, 12));
        var inStack = new StackPanel { Spacing = 6 };
        inStack.Children.Add(BuildMeterCardHeader("输入", "峰值 / RMS"));
        _inputHeadlineText = new TextBlock { Text = "-96.0 dB", FontSize = 27, FontWeight = FontWeight.SemiBold };
        _primaryTexts.Add(_inputHeadlineText);
        inStack.Children.Add(_inputHeadlineText);
        inStack.Children.Add(BuildChannelRow("L", out _inputBarL, out _inputDbTextL));
        inStack.Children.Add(BuildChannelRow("R", out _inputBarR, out _inputDbTextR));
        inputCard.Child = inStack;
        Grid.SetColumn(inputCard, 0);
        grid.Children.Add(inputCard);

        // GR Card
        var grCard = CreateCard(new Thickness(16, 12));
        var grStack = new StackPanel { Spacing = 6 };
        grStack.Children.Add(BuildMeterCardHeader("增益衰减 GR", "GR"));

        var grReadoutRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        _grHeadlineText = new TextBlock { Text = "0.0", FontSize = 29, FontWeight = FontWeight.Bold };
        _primaryTexts.Add(_grHeadlineText);
        var grSuffix = new TextBlock
        {
            Text = "dB",
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 4)
        };
        _mutedTexts.Add(grSuffix);
        grReadoutRow.Children.Add(_grHeadlineText);
        grReadoutRow.Children.Add(grSuffix);
        grStack.Children.Add(grReadoutRow);

        _grReductionFill = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            Width = 0,
            Background = new SolidColorBrush(Color.FromArgb(255, 99, 102, 241)),
            CornerRadius = new CornerRadius(3)
        };
        _grMeterTrack = new Border
        {
            Height = 6,
            CornerRadius = new CornerRadius(3),
            Child = _grReductionFill
        };
        _meterTracks.Add(_grMeterTrack);
        grStack.Children.Add(_grMeterTrack);

        _headroomText = new TextBlock
        {
            Text = "输出余量 96.0 dB",
            FontSize = 11.5,
            Margin = new Thickness(0, 3, 0, 0)
        };
        _mutedTexts.Add(_headroomText);
        grStack.Children.Add(_headroomText);

        grCard.Child = grStack;
        Grid.SetColumn(grCard, 2);
        grid.Children.Add(grCard);

        // Output Card
        var outCard = CreateCard(new Thickness(16, 12));
        var outStack = new StackPanel { Spacing = 6 };
        outStack.Children.Add(BuildMeterCardHeader("输出", "峰值 / RMS"));
        _outputHeadlineText = new TextBlock { Text = "-96.0 dB", FontSize = 27, FontWeight = FontWeight.SemiBold };
        _primaryTexts.Add(_outputHeadlineText);
        outStack.Children.Add(_outputHeadlineText);
        outStack.Children.Add(BuildChannelRow("L", out _outputBarL, out _outputDbTextL));
        outStack.Children.Add(BuildChannelRow("R", out _outputBarR, out _outputDbTextR));
        outCard.Child = outStack;
        Grid.SetColumn(outCard, 4);
        grid.Children.Add(outCard);

        return grid;
    }

    private Control BuildMeterCardHeader(string title, string unit)
    {
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var tbTitle = new TextBlock { Text = title, FontSize = 11.5, FontWeight = FontWeight.SemiBold };
        var tbUnit = new TextBlock { Text = unit, FontSize = 10.5 };
        _mutedTexts.Add(tbTitle);
        _mutedTexts.Add(tbUnit);
        Grid.SetColumn(tbTitle, 0);
        Grid.SetColumn(tbUnit, 1);
        head.Children.Add(tbTitle);
        head.Children.Add(tbUnit);
        return head;
    }

    private Control BuildChannelRow(string channel, out DualChannelLevelBar levelBar, out TextBlock dbText)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("14,8,*,8,54") };

        var chLabel = new TextBlock
        {
            Text = channel,
            FontSize = 11,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _mutedTexts.Add(chLabel);
        Grid.SetColumn(chLabel, 0);
        row.Children.Add(chLabel);

        levelBar = new DualChannelLevelBar
        {
            Height = 8,
            VerticalAlignment = VerticalAlignment.Center
        };
        _meterTracks.Add(levelBar);
        Grid.SetColumn(levelBar, 2);
        row.Children.Add(levelBar);

        dbText = new TextBlock
        {
            Text = "-96.0 dB",
            FontSize = 10.5,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        _mutedTexts.Add(dbText);
        Grid.SetColumn(dbText, 4);
        row.Children.Add(dbText);

        return row;
    }

    private Control BuildMainStage()
    {
        var stage = new Grid { ColumnDefinitions = new ColumnDefinitions("356,14,*") };

        var curveCard = BuildTransferCurveCard();
        Grid.SetColumn(curveCard, 0);
        stage.Children.Add(curveCard);

        var rightHost = new Grid();
        _basicControlsCard = BuildBasicControlsCard();
        _advancedControlsCard = BuildAdvancedControlsCard();
        _advancedControlsCard.IsVisible = false;

        rightHost.Children.Add(_basicControlsCard);
        rightHost.Children.Add(_advancedControlsCard);
        Grid.SetColumn(rightHost, 2);
        stage.Children.Add(rightHost);

        return stage;
    }

    private Border BuildTransferCurveCard()
    {
        var card = CreateCard(new Thickness(16, 12));
        var stack = new StackPanel { Spacing = 8 };

        var headRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center
        };

        var title = new TextBlock { Text = "动态传输曲线", FontSize = 14, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        _primaryTexts.Add(title);
        headRow.Children.Add(title);

        _curveRatioText = new TextBlock
        {
            Text = $"{_draftRatio:F1}:1",
            FontSize = 11.5,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _curveRatioPill = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(7, 2),
            Child = _curveRatioText,
            VerticalAlignment = VerticalAlignment.Center
        };
        headRow.Children.Add(_curveRatioPill);
        stack.Children.Add(headRow);

        _curveCanvas = new CompressorCurveCanvas
        {
            Height = 304,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Cursor = new Cursor(StandardCursorType.SizeWestEast)
        };
        _curveCanvas.ThresholdDragged += db =>
        {
            if (Math.Abs(_draftThresholdDb - db) > 0.01)
            {
                _draftThresholdDb = db;
                _suppressUiEvents = true;
                try
                {
                    _sliderThreshold.Value = db;
                    _valThreshold.Text = $"{db:F0} dB";
                }
                finally
                {
                    _suppressUiEvents = false;
                }
                UpdateCurveVisuals();
                UpdateDirtyStateBadge();
            }
        };
        stack.Children.Add(_curveCanvas);

        card.Child = stack;
        return card;
    }

    private Border BuildBasicControlsCard()
    {
        var card = CreateCard(new Thickness(18, 14));
        var stack = new StackPanel { Spacing = 16 };

        // Header + Detector mode pills [峰值] [RMS]
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var title = new TextBlock
        {
            Text = "基础控制",
            FontSize = 14.5,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _primaryTexts.Add(title);
        Grid.SetColumn(title, 0);
        head.Children.Add(title);

        _detPillContainer = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(13),
            Padding = new Thickness(2),
            VerticalAlignment = VerticalAlignment.Center
        };
        var detRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        _btnDetPeak = new Button
        {
            Content = "峰值",
            Padding = new Thickness(12, 4),
            CornerRadius = new CornerRadius(11),
            FontSize = 11.5,
            FontWeight = FontWeight.SemiBold,
            BorderThickness = new Thickness(0)
        };
        _btnDetPeak.Click += (_, _) => SetDetectorMode("Peak");

        _btnDetRms = new Button
        {
            Content = "RMS",
            Padding = new Thickness(12, 4),
            CornerRadius = new CornerRadius(11),
            FontSize = 11.5,
            FontWeight = FontWeight.SemiBold,
            BorderThickness = new Thickness(0)
        };
        _btnDetRms.Click += (_, _) => SetDetectorMode("RMS");

        detRow.Children.Add(_btnDetPeak);
        detRow.Children.Add(_btnDetRms);
        _detPillContainer.Child = detRow;
        Grid.SetColumn(_detPillContainer, 1);
        head.Children.Add(_detPillContainer);
        stack.Children.Add(head);

        // 2-column parameters using Grid + vertical StackPanels (Avalonia-safe spacing)
        var cols = new Grid { ColumnDefinitions = new ColumnDefinitions("*,22,*") };
        var colLeft = new StackPanel { Spacing = 14 };
        var colRight = new StackPanel { Spacing = 14 };

        colLeft.Children.Add(BuildSliderRow("阈值", $"{_draftThresholdDb:F0} dB", -60.0, 0.0, 0.5, _draftThresholdDb,
            out _sliderThreshold, out _valThreshold, val =>
            {
                _draftThresholdDb = val;
                _valThreshold.Text = $"{val:F0} dB";
                UpdateCurveVisuals();
                UpdateDirtyStateBadge();
            }));

        colLeft.Children.Add(BuildSliderRow("启动", $"{_draftAttackMs:F0} ms", 0.1, 100.0, 0.5, _draftAttackMs,
            out _sliderAttack, out _valAttack, val =>
            {
                _draftAttackMs = val;
                _valAttack.Text = $"{val:F0} ms";
                UpdateDirtyStateBadge();
            }));

        colLeft.Children.Add(BuildSliderRow("补偿增益", $"{_draftMakeupDb:F0} dB", 0.0, 24.0, 0.5, _draftMakeupDb,
            out _sliderMakeup, out _valMakeup, val =>
            {
                _draftMakeupDb = val;
                _valMakeup.Text = $"{val:F0} dB";
                UpdateCurveVisuals();
                UpdateDirtyStateBadge();
            }));

        colRight.Children.Add(BuildSliderRow("压缩比", $"{_draftRatio:F1} : 1", 1.0, 20.0, 0.1, _draftRatio,
            out _sliderRatio, out _valRatio, val =>
            {
                _draftRatio = val;
                _valRatio.Text = $"{val:F1} : 1";
                UpdateCurveVisuals();
                UpdateDirtyStateBadge();
            }));

        colRight.Children.Add(BuildSliderRow("释放", $"{_draftReleaseMs:F0} ms", 10.0, 1000.0, 5.0, _draftReleaseMs,
            out _sliderRelease, out _valRelease, val =>
            {
                _draftReleaseMs = val;
                _valRelease.Text = $"{val:F0} ms";
                UpdateDirtyStateBadge();
            }));

        colRight.Children.Add(BuildSliderRow("并行混合", $"{Math.Round(_draftMix * 100)} %", 0.0, 100.0, 1.0, _draftMix * 100.0,
            out _sliderMix, out _valMix, val =>
            {
                _draftMix = val / 100.0;
                _valMix.Text = $"{val:F0} %";
                UpdateCurveVisuals();
                UpdateDirtyStateBadge();
            }));

        Grid.SetColumn(colLeft, 0);
        Grid.SetColumn(colRight, 2);
        cols.Children.Add(colLeft);
        cols.Children.Add(colRight);
        stack.Children.Add(cols);

        card.Child = stack;
        return card;
    }

    private Border BuildAdvancedControlsCard()
    {
        var card = CreateCard(new Thickness(18, 14));
        var stack = new StackPanel { Spacing = 14 };

        var title = new TextBlock { Text = "高级检测与联动", FontSize = 14.5, FontWeight = FontWeight.Bold };
        _primaryTexts.Add(title);
        stack.Children.Add(title);

        var cols = new Grid { ColumnDefinitions = new ColumnDefinitions("*,22,*") };
        var colLeft = new StackPanel { Spacing = 14 };
        var colRight = new StackPanel { Spacing = 14 };

        // Row 0 Left: Sidechain HPF Toggle + Frequency
        var scRow = new StackPanel { Spacing = 6 };
        var scHead = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var scLabel = new TextBlock { Text = "侧链高通滤波", FontSize = 12.5, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        _secondaryTexts.Add(scLabel);
        _toggleSidechainHp = new ToggleSwitch
        {
            IsChecked = _draftSidechainHp,
            OnContent = "已开启",
            OffContent = "已关闭",
            VerticalAlignment = VerticalAlignment.Center
        };
        _toggleSidechainHp.IsCheckedChanged += (_, _) =>
        {
            if (_suppressUiEvents) return;
            _draftSidechainHp = _toggleSidechainHp.IsChecked == true;
            _sliderSidechainHpHz.IsEnabled = _draftSidechainHp;
            UpdateDirtyStateBadge();
        };
        Grid.SetColumn(scLabel, 0);
        Grid.SetColumn(_toggleSidechainHp, 1);
        scHead.Children.Add(scLabel);
        scHead.Children.Add(_toggleSidechainHp);
        scRow.Children.Add(scHead);

        scRow.Children.Add(BuildSliderRow("高通截止频率", $"{_draftSidechainHpHz:F0} Hz", 20.0, 400.0, 5.0, _draftSidechainHpHz,
            out _sliderSidechainHpHz, out _valSidechainHpHz, val =>
            {
                _draftSidechainHpHz = val;
                _valSidechainHpHz.Text = $"{val:F0} Hz";
                UpdateDirtyStateBadge();
            }));
        _sliderSidechainHpHz.IsEnabled = _draftSidechainHp;
        colLeft.Children.Add(scRow);

        // Row 1 Left: Knee
        colLeft.Children.Add(BuildSliderRow("软拐点宽度 (Knee)", $"{_draftKneeDb:F1} dB", 0.0, 24.0, 0.5, _draftKneeDb,
            out _sliderKnee, out _valKnee, val =>
            {
                _draftKneeDb = val;
                _valKnee.Text = $"{val:F1} dB";
                UpdateCurveVisuals();
                UpdateDirtyStateBadge();
            }));

        // Row 2 Left: Stereo Link
        colLeft.Children.Add(BuildSliderRow("立体声联动 (Stereo Link)", $"{Math.Round(_draftStereoLink * 100)} %", 0.0, 100.0, 1.0, _draftStereoLink * 100.0,
            out _sliderStereoLink, out _valStereoLink, val =>
            {
                _draftStereoLink = val / 100.0;
                _valStereoLink.Text = $"{val:F0} %";
                UpdateDirtyStateBadge();
            }));

        // Row 0 Right: Auto Release
        var arBox = new StackPanel { Spacing = 6 };
        var arHead = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var arLabel = new TextBlock { Text = "自动释放 (Auto Release)", FontSize = 12.5, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        _secondaryTexts.Add(arLabel);
        _toggleAutoRelease = new ToggleSwitch
        {
            IsChecked = _draftAutoRelease,
            OnContent = "开启",
            OffContent = "关闭",
            VerticalAlignment = VerticalAlignment.Center
        };
        _toggleAutoRelease.IsCheckedChanged += (_, _) =>
        {
            if (_suppressUiEvents) return;
            _draftAutoRelease = _toggleAutoRelease.IsChecked == true;
            UpdateDirtyStateBadge();
        };
        Grid.SetColumn(arLabel, 0);
        Grid.SetColumn(_toggleAutoRelease, 1);
        arHead.Children.Add(arLabel);
        arHead.Children.Add(_toggleAutoRelease);
        arBox.Children.Add(arHead);

        var arDesc = new TextBlock
        {
            Text = "依据节目动态自适应释放时间：瞬态快速恢复，持续压缩平滑衰减。",
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap
        };
        _mutedTexts.Add(arDesc);
        arBox.Children.Add(arDesc);
        colRight.Children.Add(arBox);

        // Row 1 Right: Range
        colRight.Children.Add(BuildSliderRow("最大压缩范围 (Range)", $"{_draftRangeDb:F0} dB", 0.0, 72.0, 1.0, _draftRangeDb,
            out _sliderRange, out _valRange, val =>
            {
                _draftRangeDb = val;
                _valRange.Text = $"{val:F0} dB";
                UpdateCurveVisuals();
                UpdateDirtyStateBadge();
            }));

        Grid.SetColumn(colLeft, 0);
        Grid.SetColumn(colRight, 2);
        cols.Children.Add(colLeft);
        cols.Children.Add(colRight);
        stack.Children.Add(cols);

        card.Child = stack;
        return card;
    }

    private Border BuildHistorySection()
    {
        var card = CreateCard(new Thickness(16, 12));
        var stack = new StackPanel { Spacing = 6 };

        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var tbTitle = new TextBlock { Text = "GR 历史", FontSize = 14, FontWeight = FontWeight.SemiBold };
        var tbWindow = new TextBlock { Text = "最近 8 秒", FontSize = 11.5 };
        _primaryTexts.Add(tbTitle);
        _mutedTexts.Add(tbWindow);
        Grid.SetColumn(tbTitle, 0);
        Grid.SetColumn(tbWindow, 1);
        head.Children.Add(tbTitle);
        head.Children.Add(tbWindow);
        stack.Children.Add(head);

        _historyCanvas = new CompressorGrHistoryCanvas
        {
            Height = 92,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        _historyCanvas.SetHistory(_grHistory, _grHistoryIndex);
        stack.Children.Add(_historyCanvas);

        _applyHintText = new TextBlock
        {
            Text = "编辑先进入草稿；点击应用后由原生主机平滑接管。",
            FontSize = 11.5,
            Margin = new Thickness(2, 2, 0, 0)
        };
        _mutedTexts.Add(_applyHintText);
        stack.Children.Add(_applyHintText);

        card.Child = stack;
        return card;
    }

    private Border CreateCard(Thickness padding)
    {
        var border = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = padding
        };
        _cardBorders.Add(border);
        return border;
    }

    private Control BuildSliderRow(
        string label,
        string initialText,
        double min,
        double max,
        double step,
        double initialValue,
        out Slider slider,
        out TextBlock valueTb,
        Action<double> onChanged)
    {
        var sp = new StackPanel { Spacing = 3 };

        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var lbl = new TextBlock { Text = label, FontSize = 12, FontWeight = FontWeight.SemiBold };
        _secondaryTexts.Add(lbl);

        valueTb = new TextBlock { Text = initialText, FontSize = 12, FontWeight = FontWeight.Bold };
        _primaryTexts.Add(valueTb);

        Grid.SetColumn(lbl, 0);
        Grid.SetColumn(valueTb, 1);
        head.Children.Add(lbl);
        head.Children.Add(valueTb);
        sp.Children.Add(head);

        var localSlider = new Slider
        {
            Minimum = min,
            Maximum = max,
            TickFrequency = step,
            IsSnapToTickEnabled = true,
            Value = Math.Clamp(initialValue, min, max),
            Margin = new Thickness(0, -2, 0, 0)
        };
        localSlider.PropertyChanged += (_, args) =>
        {
            if (_suppressUiEvents) return;
            if (args.Property == RangeBase.ValueProperty)
            {
                onChanged(localSlider.Value);
            }
        };
        slider = localSlider;
        sp.Children.Add(localSlider);

        return sp;
    }
    #endregion

    #region Actions & Mode State
    private void SwitchMode(bool advanced)
    {
        _isAdvancedMode = advanced;
        if (_vm != null && _vm.IsCompressorAdvancedMode != advanced)
        {
            _vm.IsCompressorAdvancedMode = advanced;
        }
        _basicControlsCard.IsVisible = !advanced;
        _advancedControlsCard.IsVisible = advanced;
        UpdateModePillVisuals();
    }

    private void SetDetectorMode(string mode)
    {
        _draftDetectorMode = mode;
        UpdateDetectorPillVisuals();
        UpdateDirtyStateBadge();
    }

    private void ResetDraftDefaults()
    {
        _draftThresholdDb = -18.0;
        _draftRatio = 4.0;
        _draftAttackMs = 10.0;
        _draftReleaseMs = 120.0;
        _draftKneeDb = 6.0;
        _draftMakeupDb = 0.0;
        _draftMix = 1.0;
        _draftDetectorMode = "Peak";
        _draftSidechainHp = false;
        _draftSidechainHpHz = 80.0;
        _draftAutoRelease = false;
        _draftRangeDb = 60.0;
        _draftStereoLink = 1.0;

        SyncControlsFromDraft();
        UpdateDetectorPillVisuals();
        UpdateCurveVisuals();
        UpdateDirtyStateBadge();
    }

    private void ApplyDraftToEngine()
    {
        _vm?.ApplyCompressorDraft(
            _draftEnabled,
            _draftThresholdDb,
            _draftRatio,
            _draftAttackMs,
            _draftReleaseMs,
            _draftKneeDb,
            _draftMakeupDb,
            _draftMix,
            _draftDetectorMode,
            _draftSidechainHp,
            _draftSidechainHpHz,
            _draftAutoRelease,
            _draftRangeDb,
            _draftStereoLink);

        UpdatePowerButtonVisuals();
        UpdateDirtyStateBadge();
    }

    private void SyncControlsFromDraft()
    {
        _suppressUiEvents = true;
        try
        {
            _sliderThreshold.Value = _draftThresholdDb;
            _valThreshold.Text = $"{_draftThresholdDb:F0} dB";

            _sliderRatio.Value = _draftRatio;
            _valRatio.Text = $"{_draftRatio:F1} : 1";

            _sliderAttack.Value = _draftAttackMs;
            _valAttack.Text = $"{_draftAttackMs:F0} ms";

            _sliderRelease.Value = _draftReleaseMs;
            _valRelease.Text = $"{_draftReleaseMs:F0} ms";

            _sliderMakeup.Value = _draftMakeupDb;
            _valMakeup.Text = $"{_draftMakeupDb:F0} dB";

            _sliderMix.Value = _draftMix * 100.0;
            _valMix.Text = $"{Math.Round(_draftMix * 100):F0} %";

            _toggleSidechainHp.IsChecked = _draftSidechainHp;
            _sliderSidechainHpHz.Value = _draftSidechainHpHz;
            _sliderSidechainHpHz.IsEnabled = _draftSidechainHp;
            _valSidechainHpHz.Text = $"{_draftSidechainHpHz:F0} Hz";

            _toggleAutoRelease.IsChecked = _draftAutoRelease;

            _sliderKnee.Value = _draftKneeDb;
            _valKnee.Text = $"{_draftKneeDb:F1} dB";

            _sliderRange.Value = _draftRangeDb;
            _valRange.Text = $"{_draftRangeDb:F0} dB";

            _sliderStereoLink.Value = _draftStereoLink * 100.0;
            _valStereoLink.Text = $"{Math.Round(_draftStereoLink * 100):F0} %";
        }
        finally
        {
            _suppressUiEvents = false;
        }
    }

    private void UpdateCurveVisuals()
    {
        _curveRatioText.Text = $"{_draftRatio:F1}:1";
        _curveCanvas.UpdateCurve(
            _draftThresholdDb,
            _draftRatio,
            _draftKneeDb,
            _draftMakeupDb,
            _draftMix,
            _draftRangeDb);
    }

    private void UpdateDirtyStateBadge()
    {
        int dirtyCount = 0;
        if (_vm != null)
        {
            string vmDet = _vm.CompressorDetectorModeIndex == 1 ? "RMS" : "Peak";
            if (Math.Abs(_draftThresholdDb - _vm.CompressorThresholdDb) > 0.1) dirtyCount++;
            if (Math.Abs(_draftRatio - _vm.CompressorRatio) > 0.05) dirtyCount++;
            if (Math.Abs(_draftAttackMs - _vm.CompressorAttackMs) > 0.1) dirtyCount++;
            if (Math.Abs(_draftReleaseMs - _vm.CompressorReleaseMs) > 0.5) dirtyCount++;
            if (Math.Abs(_draftKneeDb - _vm.CompressorKneeDb) > 0.1) dirtyCount++;
            if (Math.Abs(_draftMakeupDb - Math.Clamp(_vm.CompressorMakeupDb, 0.0, 24.0)) > 0.1) dirtyCount++;
            if (Math.Abs(_draftMix - _vm.CompressorMix) > 0.01) dirtyCount++;
            if (!string.Equals(_draftDetectorMode, vmDet, StringComparison.OrdinalIgnoreCase)) dirtyCount++;
            if (_draftSidechainHp != _vm.CompressorSidechainHpEnabled) dirtyCount++;
            if (Math.Abs(_draftSidechainHpHz - _vm.CompressorSidechainHpHz) > 1.0) dirtyCount++;
            if (_draftAutoRelease != _vm.CompressorAutoRelease) dirtyCount++;
            if (Math.Abs(_draftRangeDb - _vm.CompressorRangeDb) > 0.5) dirtyCount++;
            if (Math.Abs(_draftStereoLink - _vm.CompressorStereoLink) > 0.01) dirtyCount++;
        }

        _isDirty = dirtyCount > 0;
        _pendingBadge.IsVisible = _isDirty;
        _pendingBadgeText.Text = $"未应用 · {dirtyCount}";
        ApplyDirtyStateVisuals(!ThemeService.IsLightTheme);
    }
    #endregion

    #region Live Telemetry Tick
    private void UpdateTelemetryTick()
    {
        FurinaPlayerCompressorProcessor? comp = _vm?.LiveCompressor;
        if (comp == null) return;

        float inPeakL = comp.InputPeakDbL;
        float inPeakR = comp.InputPeakDbR;
        float inRmsL = comp.InputRmsDbL;
        float inRmsR = comp.InputRmsDbR;
        float inHeadline = Math.Max(inPeakL, inPeakR);

        float outPeakL = comp.OutputPeakDbL;
        float outPeakR = comp.OutputPeakDbR;
        float outRmsL = comp.OutputRmsDbL;
        float outRmsR = comp.OutputRmsDbR;
        float outHeadline = Math.Max(outPeakL, outPeakR);

        float gr = comp.GainReductionDb;
        float headroom = comp.OutputHeadroomDb;

        _inputHeadlineText.Text = $"{inHeadline:F1} dB";
        _inputDbTextL.Text = $"{inPeakL:F1} dB";
        _inputDbTextR.Text = $"{inPeakR:F1} dB";
        _inputBarL.UpdateLevels(inRmsL, inPeakL);
        _inputBarR.UpdateLevels(inRmsR, inPeakR);

        _grHeadlineText.Text = $"{gr:F1}";
        double trackW = Math.Max(80.0, _grMeterTrack.Bounds.Width);
        _grReductionFill.Width = Math.Clamp(gr / 24.0, 0.0, 1.0) * trackW;
        _headroomText.Text = $"输出余量 {headroom:F1} dB";

        _outputHeadlineText.Text = $"{outHeadline:F1} dB";
        _outputDbTextL.Text = $"{outPeakL:F1} dB";
        _outputDbTextR.Text = $"{outPeakR:F1} dB";
        _outputBarL.UpdateLevels(outRmsL, outPeakL);
        _outputBarR.UpdateLevels(outRmsR, outPeakR);

        _curveCanvas.UpdateLivePoint(inHeadline, outHeadline);

        _grHistory[_grHistoryIndex] = gr;
        _grHistoryIndex = (_grHistoryIndex + 1) % _grHistory.Length;
        _historyCanvas.SetHistory(_grHistory, _grHistoryIndex);
    }
    #endregion

    #region Theme Visuals (White Acrylic Light + Liquid Glass Dark)
    private void ApplyTheme(bool isDark)
    {
        IBrush primaryText = new SolidColorBrush(isDark ? Color.Parse("#FFF8FAFC") : Color.Parse("#FF0F172A"));
        IBrush secondaryText = new SolidColorBrush(isDark ? Color.Parse("#FFE2E8F0") : Color.Parse("#FF334155"));
        IBrush mutedText = new SolidColorBrush(isDark ? Color.Parse("#FF94A3B8") : Color.Parse("#FF64748B"));

        IBrush cardBg = new SolidColorBrush(isDark ? Color.FromArgb(175, 16, 25, 42) : Color.FromArgb(215, 255, 255, 255));
        IBrush cardRim = new SolidColorBrush(isDark ? Color.FromArgb(52, 255, 255, 255) : Color.FromArgb(145, 203, 213, 225));
        IBrush softBg = new SolidColorBrush(isDark ? Color.FromArgb(115, 13, 20, 35) : Color.FromArgb(220, 241, 245, 249));
        IBrush meterTrackBg = new SolidColorBrush(isDark ? Color.FromArgb(75, 255, 255, 255) : Color.FromArgb(255, 226, 232, 240));

        IBrush accentSoftBg = new SolidColorBrush(isDark ? Color.FromArgb(85, 99, 102, 241) : Color.FromArgb(255, 238, 242, 255));
        IBrush accentSoftBorder = new SolidColorBrush(isDark ? Color.FromArgb(180, 129, 140, 248) : Color.FromArgb(255, 199, 210, 254));
        IBrush accentSoftText = new SolidColorBrush(isDark ? Color.FromArgb(255, 199, 210, 254) : Color.FromArgb(255, 79, 70, 229));

        _titleBadge.Background = accentSoftBg;
        _titleIconText.Foreground = accentSoftText;

        foreach (Border card in _cardBorders)
        {
            card.Background = cardBg;
            card.BorderBrush = cardRim;
        }

        foreach (TextBlock tb in _primaryTexts) tb.Foreground = primaryText;
        foreach (TextBlock tb in _secondaryTexts) tb.Foreground = secondaryText;
        foreach (TextBlock tb in _mutedTexts) tb.Foreground = mutedText;

        _grMeterTrack.Background = meterTrackBg;
        _inputBarL.IsDark = isDark;
        _inputBarR.IsDark = isDark;
        _outputBarL.IsDark = isDark;
        _outputBarR.IsDark = isDark;

        _modePillContainer.Background = softBg;
        _modePillContainer.BorderBrush = cardRim;
        _detPillContainer.Background = softBg;
        _detPillContainer.BorderBrush = cardRim;

        _curveRatioPill.Background = accentSoftBg;
        _curveRatioPill.BorderBrush = accentSoftBorder;
        _curveRatioText.Foreground = accentSoftText;

        _toggleSidechainHp.Foreground = primaryText;
        _toggleAutoRelease.Foreground = primaryText;

        foreach (Button btn in _neutralActionButtons)
        {
            btn.Background = cardBg;
            btn.BorderBrush = cardRim;
            btn.Foreground = secondaryText;
        }

        _curveCanvas.SetTheme(isDark);
        _historyCanvas.SetTheme(isDark);

        UpdatePowerButtonVisuals(isDark);
        UpdateModePillVisuals(isDark);
        UpdateDetectorPillVisuals(isDark);
        ApplyDirtyStateVisuals(isDark);
    }

    private void UpdatePowerButtonVisuals(bool? isDarkOverride = null)
    {
        bool isDark = isDarkOverride ?? !ThemeService.IsLightTheme;
        _powerLabelText.Text = _draftEnabled ? "已启用" : "已旁路";

        if (_draftEnabled)
        {
            var fg = new SolidColorBrush(isDark ? Color.FromArgb(255, 199, 210, 254) : Color.FromArgb(255, 79, 70, 229));
            _powerBtn.Background = new SolidColorBrush(isDark ? Color.FromArgb(85, 99, 102, 241) : Color.FromArgb(255, 238, 242, 255));
            _powerBtn.BorderBrush = new SolidColorBrush(isDark ? Color.FromArgb(180, 129, 140, 248) : Color.FromArgb(255, 199, 210, 254));
            _powerBtn.Foreground = fg;
            _powerIconText.Foreground = fg;
            _powerLabelText.Foreground = fg;
        }
        else
        {
            var fg = new SolidColorBrush(isDark ? Color.FromArgb(255, 226, 232, 240) : Color.FromArgb(255, 71, 85, 105));
            _powerBtn.Background = new SolidColorBrush(isDark ? Color.FromArgb(160, 16, 25, 42) : Color.FromArgb(215, 255, 255, 255));
            _powerBtn.BorderBrush = new SolidColorBrush(isDark ? Color.FromArgb(52, 255, 255, 255) : Color.FromArgb(145, 203, 213, 225));
            _powerBtn.Foreground = fg;
            _powerIconText.Foreground = fg;
            _powerLabelText.Foreground = fg;
        }
    }

    private void UpdateModePillVisuals(bool? isDarkOverride = null)
    {
        bool isDark = isDarkOverride ?? !ThemeService.IsLightTheme;
        ApplyPillStyle(_btnModeBasic, !_isAdvancedMode, isDark);
        ApplyPillStyle(_btnModeAdvanced, _isAdvancedMode, isDark);
    }

    private void UpdateDetectorPillVisuals(bool? isDarkOverride = null)
    {
        bool isDark = isDarkOverride ?? !ThemeService.IsLightTheme;
        bool isPeak = string.Equals(_draftDetectorMode, "Peak", StringComparison.OrdinalIgnoreCase);
        ApplyPillStyle(_btnDetPeak, isPeak, isDark);
        ApplyPillStyle(_btnDetRms, !isPeak, isDark);
    }

    private static void ApplyPillStyle(Button btn, bool selected, bool isDark)
    {
        if (selected)
        {
            btn.Background = new SolidColorBrush(Color.FromArgb(255, 99, 102, 241));
            btn.Foreground = Brushes.White;
        }
        else
        {
            btn.Background = Brushes.Transparent;
            btn.Foreground = new SolidColorBrush(isDark ? Color.FromArgb(255, 203, 213, 225) : Color.FromArgb(255, 100, 116, 139));
        }
    }

    private void ApplyDirtyStateVisuals(bool isDark)
    {
        _pendingBadge.Background = new SolidColorBrush(isDark ? Color.FromArgb(75, 245, 158, 11) : Color.FromArgb(255, 254, 243, 199));
        _pendingBadge.BorderBrush = new SolidColorBrush(isDark ? Color.FromArgb(190, 251, 191, 36) : Color.FromArgb(255, 252, 211, 77));
        _pendingBadgeText.Foreground = new SolidColorBrush(isDark ? Color.FromArgb(255, 253, 230, 138) : Color.FromArgb(255, 180, 83, 9));

        if (_isDirty)
        {
            _applyHintText.Text = "草稿已修改，当前听到的仍是上次应用的参数；点击「应用参数」后生效。";
            _applyHintText.Foreground = new SolidColorBrush(isDark ? Color.FromArgb(255, 251, 191, 36) : Color.FromArgb(255, 217, 119, 6));
            _applyBtn.Background = new SolidColorBrush(Color.FromArgb(255, 79, 70, 229));
            _applyBtn.BorderBrush = new SolidColorBrush(Color.FromArgb(255, 129, 140, 248));
            _applyBtn.Foreground = Brushes.White;
            _applyIconText.Foreground = Brushes.White;
            _applyLabelText.Foreground = Brushes.White;
        }
        else
        {
            var fg = new SolidColorBrush(isDark ? Color.FromArgb(255, 226, 232, 240) : Color.FromArgb(255, 51, 65, 85));
            _applyHintText.Text = "编辑先进入草稿；点击应用后由原生主机平滑接管。";
            _applyHintText.Foreground = new SolidColorBrush(isDark ? Color.FromArgb(255, 148, 163, 184) : Color.FromArgb(255, 100, 116, 139));
            _applyBtn.Background = new SolidColorBrush(isDark ? Color.FromArgb(160, 16, 25, 42) : Color.FromArgb(215, 255, 255, 255));
            _applyBtn.BorderBrush = new SolidColorBrush(isDark ? Color.FromArgb(52, 255, 255, 255) : Color.FromArgb(145, 203, 213, 225));
            _applyBtn.Foreground = fg;
            _applyIconText.Foreground = fg;
            _applyLabelText.Foreground = fg;
        }
    }
    #endregion

    #region Custom Vector Canvases
    private sealed class DualChannelLevelBar : Control
    {
        private float _rmsDb = -96.0f;
        private float _peakDb = -96.0f;
        private bool _isDark;

        public bool IsDark
        {
            get => _isDark;
            set { if (_isDark != value) { _isDark = value; InvalidateVisual(); } }
        }

        public void UpdateLevels(float rmsDb, float peakDb)
        {
            _rmsDb = rmsDb;
            _peakDb = peakDb;
            InvalidateVisual();
        }

        public override void Render(DrawingContext context)
        {
            double w = Bounds.Width;
            double h = Bounds.Height;
            if (w <= 4 || h <= 2) return;

            double barH = Math.Min(6.0, h);
            double barY = (h - barH) * 0.5;
            IBrush trackBrush = new SolidColorBrush(_isDark ? Color.FromArgb(75, 255, 255, 255) : Color.FromArgb(255, 226, 232, 240));
            context.DrawRectangle(trackBrush, null, new RoundedRect(new Rect(0, barY, w, barH), 3.0));

            double rmsNorm = Math.Clamp((_rmsDb + 60.0) / 60.0, 0.0, 1.0);
            if (rmsNorm > 0.005)
            {
                context.DrawRectangle(
                    new SolidColorBrush(Color.FromArgb(255, 99, 102, 241)),
                    null,
                    new RoundedRect(new Rect(0, barY, rmsNorm * w, barH), 3.0));
            }

            double peakNorm = Math.Clamp((_peakDb + 60.0) / 60.0, 0.0, 1.0);
            double tickX = Math.Clamp(peakNorm * w - 1.5, 0.0, Math.Max(0.0, w - 3.0));
            context.DrawRectangle(
                Brushes.White,
                new Pen(new SolidColorBrush(Color.FromArgb(255, 79, 70, 229)), 0.7),
                new RoundedRect(new Rect(tickX, barY, 3.0, barH), 1.5));
        }
    }

    private sealed class CompressorCurveCanvas : Control
    {
        private double _thresholdDb = -18.0;
        private double _ratio = 4.0;
        private double _kneeDb = 6.0;
        private double _makeupDb = 0.0;
        private double _mix = 1.0;
        private double _rangeDb = 60.0;
        private float _liveInDb = -96.0f;
        private float _liveOutDb = -96.0f;
        private bool _isDark;
        private bool _dragging;

        public event Action<double>? ThresholdDragged;

        public void SetTheme(bool isDark)
        {
            _isDark = isDark;
            InvalidateVisual();
        }

        public void UpdateCurve(double thresholdDb, double ratio, double kneeDb, double makeupDb, double mix, double rangeDb)
        {
            _thresholdDb = thresholdDb;
            _ratio = ratio;
            _kneeDb = kneeDb;
            _makeupDb = makeupDb;
            _mix = mix;
            _rangeDb = rangeDb;
            InvalidateVisual();
        }

        public void UpdateLivePoint(float inDb, float outDb)
        {
            _liveInDb = inDb;
            _liveOutDb = outDb;
            InvalidateVisual();
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            _dragging = true;
            e.Pointer.Capture(this);
            UpdateThresholdFromX(e.GetPosition(this).X);
            e.Handled = true;
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            if (!_dragging) return;
            UpdateThresholdFromX(e.GetPosition(this).X);
            e.Handled = true;
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            if (!_dragging) return;
            _dragging = false;
            e.Pointer.Capture(null);
            e.Handled = true;
        }

        private void UpdateThresholdFromX(double pointerX)
        {
            double padLeft = 24.0;
            double padRight = 10.0;
            double span = Math.Max(40.0, Bounds.Width - padLeft - padRight);
            double norm = Math.Clamp((pointerX - padLeft) / span, 0.0, 1.0);
            double db = Math.Round((-60.0 + norm * 60.0) * 2.0) / 2.0;
            ThresholdDragged?.Invoke(Math.Clamp(db, -60.0, 0.0));
        }

        public override void Render(DrawingContext context)
        {
            double w = Bounds.Width;
            double h = Bounds.Height;
            if (w <= 60 || h <= 60) return;

            const double padLeft = 24.0;
            const double padTop = 16.0;
            const double padRight = 10.0;
            const double padBottom = 28.0;
            double plotSize = Math.Max(40.0, Math.Min(w - padLeft - padRight, h - padTop - padBottom));
            double x0 = padLeft + (w - padLeft - padRight - plotSize) * 0.5;
            double y0 = padTop;

            double XFor(double db) => x0 + Math.Clamp((db + 60.0) / 60.0, 0.0, 1.0) * plotSize;
            double YFor(double db) => y0 + (1.0 - Math.Clamp((db + 60.0) / 60.0, 0.0, 1.0)) * plotSize;

            IBrush labelBrush = new SolidColorBrush(_isDark ? Color.FromArgb(200, 148, 163, 184) : Color.FromArgb(220, 100, 116, 139));
            var gridPen = new Pen(new SolidColorBrush(_isDark ? Color.FromArgb(40, 148, 163, 184) : Color.FromArgb(55, 148, 163, 184)), 1.0);
            var unityPen = new Pen(new SolidColorBrush(_isDark ? Color.FromArgb(115, 148, 163, 184) : Color.FromArgb(125, 148, 163, 184)), 1.2);

            double[] ticks = { 0, -15, -30, -45, -60 };
            foreach (double t in ticks)
            {
                double x = XFor(t);
                double y = YFor(t);
                context.DrawLine(gridPen, new Point(x0, y), new Point(x0 + plotSize, y));
                context.DrawLine(gridPen, new Point(x, y0), new Point(x, y0 + plotSize));

                DrawText(context, t.ToString("0", CultureInfo.InvariantCulture), 2, y - 6, labelBrush, 9.5);
                DrawText(context, t.ToString("0", CultureInfo.InvariantCulture), x - 8, y0 + plotSize + 2, labelBrush, 9.5);
            }

            DrawText(context, "输出", x0 + 6, y0 + 4, labelBrush, 10);
            DrawText(context, "输入", x0 + plotSize - 26, y0 + plotSize - 16, labelBrush, 10);
            DrawText(context, "可拖动 · 调整阈值", x0, y0 + plotSize + 15, labelBrush, 9);

            // Unity 1:1 line
            context.DrawLine(unityPen, new Point(XFor(-60), YFor(-60)), new Point(XFor(0), YFor(0)));

            // Characteristic curve & reduction area
            var pts = new Point[121];
            for (int i = 0; i <= 120; i++)
            {
                double inDb = -60.0 + i * 0.5;
                double outDb = FurinaPlayerCompressorProcessor.ComputeMixedOutputDb(
                    (float)inDb, (float)_thresholdDb, (float)_ratio, (float)_kneeDb, (float)_makeupDb, (float)_mix, (float)_rangeDb);
                pts[i] = new Point(XFor(inDb), YFor(outDb));
            }

            var areaGeo = new StreamGeometry();
            using (var ctx = areaGeo.Open())
            {
                ctx.BeginFigure(pts[0], true);
                for (int i = 1; i < pts.Length; i++) ctx.LineTo(pts[i]);
                ctx.LineTo(new Point(XFor(0), YFor(0)));
                ctx.EndFigure(true);
            }
            context.DrawGeometry(new SolidColorBrush(Color.FromArgb(44, 99, 102, 241)), null, areaGeo);

            var lineGeo = new StreamGeometry();
            using (var ctx = lineGeo.Open())
            {
                ctx.BeginFigure(pts[0], false);
                for (int i = 1; i < pts.Length; i++) ctx.LineTo(pts[i]);
                ctx.EndFigure(false);
            }
            context.DrawGeometry(
                null,
                new Pen(new SolidColorBrush(Color.FromArgb(255, 99, 102, 241)), 2.4, lineCap: PenLineCap.Round),
                lineGeo);

            // Threshold vertical dashed guide + handle + pill tag
            double threshX = XFor(_thresholdDb);
            double threshOut = FurinaPlayerCompressorProcessor.ComputeMixedOutputDb(
                (float)_thresholdDb, (float)_thresholdDb, (float)_ratio, (float)_kneeDb, (float)_makeupDb, (float)_mix, (float)_rangeDb);
            double threshY = YFor(threshOut);

            var dashPen = new Pen(
                new SolidColorBrush(_isDark ? Color.FromArgb(180, 165, 180, 252) : Color.FromArgb(180, 129, 140, 248)),
                1.2,
                new DashStyle(new double[] { 3, 3 }, 0));
            if (threshY - 8 > y0) context.DrawLine(dashPen, new Point(threshX, y0), new Point(threshX, threshY - 8));
            if (threshY + 8 < y0 + plotSize) context.DrawLine(dashPen, new Point(threshX, threshY + 8), new Point(threshX, y0 + plotSize));

            context.DrawEllipse(
                Brushes.White,
                new Pen(new SolidColorBrush(Color.FromArgb(255, 99, 102, 241)), 2.5),
                new Point(threshX, threshY),
                6.5,
                6.5);

            var tagFt = new FormattedText(
                $"阈值 {_thresholdDb:F1} dB",
                CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                Typeface.Default,
                10.0,
                new SolidColorBrush(_isDark ? Color.FromArgb(255, 199, 210, 254) : Color.FromArgb(255, 79, 70, 229)));
            double tagW = tagFt.Width + 12.0;
            double tagH = tagFt.Height + 4.0;
            double tagX = Math.Clamp(threshX - tagW * 0.5, x0 + 2, x0 + plotSize - tagW - 2);
            double tagY = Math.Max(0, y0 - 4);

            context.DrawRectangle(
                new SolidColorBrush(_isDark ? Color.FromArgb(185, 49, 46, 129) : Color.FromArgb(245, 238, 242, 255)),
                new Pen(new SolidColorBrush(_isDark ? Color.FromArgb(190, 129, 140, 248) : Color.FromArgb(255, 199, 210, 254)), 1.0),
                new RoundedRect(new Rect(tagX, tagY, tagW, tagH), 5.0));
            context.DrawText(tagFt, new Point(tagX + 6.0, tagY + 2.0));

            if (_liveInDb > -59.5f)
            {
                context.DrawEllipse(
                    new SolidColorBrush(Color.FromArgb(255, 34, 197, 94)),
                    new Pen(Brushes.White, 1.5),
                    new Point(XFor(_liveInDb), YFor(_liveOutDb)),
                    4.0,
                    4.0);
            }
        }

        private static void DrawText(DrawingContext context, string text, double x, double y, IBrush brush, double fontSize)
        {
            var ft = new FormattedText(
                text,
                CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                Typeface.Default,
                fontSize,
                brush);
            context.DrawText(ft, new Point(x, y));
        }
    }

    private sealed class CompressorGrHistoryCanvas : Control
    {
        private float[] _samples = Array.Empty<float>();
        private int _headIndex;
        private bool _isDark;

        public void SetTheme(bool isDark)
        {
            _isDark = isDark;
            InvalidateVisual();
        }

        public void SetHistory(float[] buffer, int headIndex)
        {
            _samples = buffer;
            _headIndex = headIndex;
            InvalidateVisual();
        }

        public override void Render(DrawingContext context)
        {
            double w = Bounds.Width;
            double h = Bounds.Height;
            if (w <= 40 || h <= 20) return;

            const double leftX = 28.0;
            const double topY = 8.0;
            double bottomY = h - 10.0;
            double plotW = Math.Max(10.0, w - leftX);
            double plotH = Math.Max(10.0, bottomY - topY);

            double YForGr(double grDb) => bottomY - Math.Clamp(grDb / 24.0, 0.0, 1.0) * plotH;

            IBrush labelBrush = new SolidColorBrush(_isDark ? Color.FromArgb(200, 148, 163, 184) : Color.FromArgb(220, 100, 116, 139));
            var gridPen = new Pen(new SolidColorBrush(_isDark ? Color.FromArgb(45, 148, 163, 184) : Color.FromArgb(55, 148, 163, 184)), 1.0);

            foreach (double t in new[] { 0.0, 12.0, 24.0 })
            {
                double y = YForGr(t);
                context.DrawLine(gridPen, new Point(leftX, y), new Point(w, y));
                var ft = new FormattedText(
                    t == 0 ? "0" : $"-{t:F0}",
                    CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight,
                    Typeface.Default,
                    9.5,
                    labelBrush);
                context.DrawText(ft, new Point(2, y - 6));
            }

            if (_samples.Length < 2) return;

            double yZero = YForGr(0.0);
            int count = _samples.Length;

            var areaGeo = new StreamGeometry();
            var lineGeo = new StreamGeometry();

            using (var areaCtx = areaGeo.Open())
            using (var lineCtx = lineGeo.Open())
            {
                for (int i = 0; i < count; i++)
                {
                    int idx = (_headIndex + i) % count;
                    double x = leftX + (double)i / (count - 1) * plotW;
                    double y = YForGr(_samples[idx]);
                    if (i == 0)
                    {
                        areaCtx.BeginFigure(new Point(x, yZero), true);
                        areaCtx.LineTo(new Point(x, y));
                        lineCtx.BeginFigure(new Point(x, y), false);
                    }
                    else
                    {
                        areaCtx.LineTo(new Point(x, y));
                        lineCtx.LineTo(new Point(x, y));
                    }
                }
                areaCtx.LineTo(new Point(w, yZero));
                areaCtx.EndFigure(true);
                lineCtx.EndFigure(false);
            }

            context.DrawGeometry(new SolidColorBrush(Color.FromArgb(34, 99, 102, 241)), null, areaGeo);
            context.DrawGeometry(
                null,
                new Pen(new SolidColorBrush(Color.FromArgb(255, 99, 102, 241)), 1.8, lineCap: PenLineCap.Round),
                lineGeo);
        }
    }
    #endregion
}
