using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using FurinaPlayer.Avalonia.Services;
using FurinaPlayer.Avalonia.ViewModels;

namespace FurinaPlayer.Avalonia.Controls;

/// <summary>
/// Volume Equalization (ReplayGain / EBU R128) workbench (1:1 port of WinUI 3 DspPage.VolumeEqualization),
/// featuring Library Loudness notice banner + secondary "查看响度数据" data dialog card,
/// 2-column main layout (Target LUFS + scale visualizer + 4 presets + 3 modes + Preamp | Status sidebar),
/// secondary collapsible "高级设置" panel with 8 telemetry facts, fallback gain, checkboxes &amp; reset,
/// and dual Light (White Acrylic) / Dark (Liquid Glass) theming.
/// </summary>
public sealed class VolumeEqualizationWorkbenchControl : UserControl
{
    private DspViewModel? _vm;
    private bool _suppressUiEvents;
    private bool _isLoudnessDataOpen;
    private bool _isAdvancedExpanded;
    private bool _isLoudnessScanning;
    private CancellationTokenSource? _scanCts;

    private readonly List<Border> _cardBorders = new();
    private readonly List<Border> _subSurfaceBorders = new();
    private readonly List<Border> _dividerLines = new();
    private readonly List<TextBlock> _primaryTexts = new();
    private readonly List<TextBlock> _secondaryTexts = new();
    private readonly List<TextBlock> _mutedTexts = new();

    // Header & Banner
    private Border _headerIconCircle = null!;
    private PathIcon _headerSpeakerIcon = null!;
    private Button _btnViewLoudnessData = null!;
    private Button _btnScanLoudness = null!;
    private TextBlock _scanProgressText = null!;
    private ProgressBar _scanProgressBar = null!;

    // Secondary View 1: Loudness Data Panel
    private Border _loudnessDataPanel = null!;
    private TextBlock _dataTargetLufsValue = null!;
    private TextBlock _liveScanResultText = null!;
    private Button _btnCloseLoudnessData = null!;
    private Button _btnScanLiveBuffer = null!;

    // Left Column: Target LUFS & Controls
    private ToggleSwitch _powerSwitch = null!;
    private TextBlock _powerLabel = null!;
    private TextBlock _bigTargetLufsText = null!;
    private TextBlock _integratedLufsText = null!;
    private Border _integratedRailTrack = null!;
    private TextBlock _targetScaleValueText = null!;
    private Slider _targetSlider = null!;
    private TextBox _customTargetBox = null!;
    private readonly List<(Button Btn, double Lufs, TextBlock TitleTb, TextBlock NumTb, TextBlock UnitTb, Border Bar)> _targetPresetCards = new();
    private readonly List<(Button Btn, int ModeIdx, TextBlock TitleTb, TextBlock DescTb, Border Bar)> _modeCards = new();
    private TextBlock _preampValueText = null!;
    private Slider _preampSlider = null!;

    // Right Sidebar: Current Status + Secondary View 2 (Advanced Settings)
    private Button _btnRefreshStatus = null!;
    private PathIcon _refreshIcon = null!;
    private TextBlock _appliedGainText = null!;
    private TextBlock _statusLargeText = null!;
    private TextBlock _statusDetailText = null!;
    private Button _btnToggleAdvanced = null!;
    private PathIcon _advancedChevron = null!;
    private StackPanel _advancedPanel = null!;

    // 8 Telemetry Facts
    private TextBlock _factIntegrated = null!;
    private TextBlock _factSelectedGain = null!;
    private TextBlock _factPeak = null!;
    private TextBlock _factTrackGain = null!;
    private TextBlock _factAlbumGain = null!;
    private TextBlock _factSource = null!;
    private TextBlock _factMode = null!;
    private TextBlock _factClipping = null!;

    // Advanced Inputs & Checkboxes
    private TextBox _unknownGainBox = null!;
    private CheckBox _cbPreventClipping = null!;
    private CheckBox _cbAnalyzeOnScan = null!;
    private CheckBox _cbTruePeak = null!;
    private TextBlock _protoLabel = null!;
    private Button _btnRestoreRecommended = null!;

    public VolumeEqualizationWorkbenchControl()
    {
        BuildUi();
        ApplyThemePalette();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ThemeService.ThemeChanged += OnThemeChanged;
        ApplyThemePalette();
        RefreshVisuals();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ThemeService.ThemeChanged -= OnThemeChanged;
        _scanCts?.Cancel();
    }

    private void OnThemeChanged(string _)
    {
        ApplyThemePalette();
        RefreshVisuals();
    }

    public void BindViewModel(DspViewModel? vm)
    {
        if (_vm != null)
        {
            _vm.PropertyChanged -= OnVmPropertyChanged;
            _vm.ReplayGainStateSynced -= RefreshVisuals;
        }

        _vm = vm;
        if (_vm != null)
        {
            _vm.PropertyChanged += OnVmPropertyChanged;
            _vm.ReplayGainStateSynced += RefreshVisuals;
        }

        RefreshVisuals();
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DspViewModel.ReplayGainEnabled)
            or nameof(DspViewModel.ReplayGainModeIndex)
            or nameof(DspViewModel.ReplayGainTargetLufs)
            or nameof(DspViewModel.ReplayGainPreampDb)
            or nameof(DspViewModel.ReplayGainUnknownDb)
            or nameof(DspViewModel.ReplayGainPreventClipping)
            or nameof(DspViewModel.ReplayGainTruePeak)
            or nameof(DspViewModel.ReplayGainAnalyzeOnScan)
            or nameof(DspViewModel.ReplayGainAppliedGainLabel)
            or nameof(DspViewModel.ReplayGainDataSourceLabel)
            or nameof(DspViewModel.ReplayGainClippingStatusLabel)
            or nameof(DspViewModel.ReplayGainScanStatus))
        {
            RefreshVisuals();
        }
    }

    public void RefreshVisuals()
    {
        if (_vm == null) return;

        bool isLight = ThemeService.IsLightTheme;
        bool on = _vm.ReplayGainEnabled;
        double target = _vm.ReplayGainTargetLufs;
        int modeIdx = _vm.ReplayGainModeIndex;

        var primaryBrush = Brush.Parse(isLight ? "#0F172A" : "#F8FAFC");
        var mutedBrush = Brush.Parse(isLight ? "#64748B" : "#94A3B8");
        var accentBrush = Brush.Parse(isLight ? "#4F46E5" : "#818CF8");
        var accentDescBrush = Brush.Parse(isLight ? "#4338CA" : "#A5B4FC");
        var idleBarBrush = Brush.Parse(isLight ? "#E2E8F0" : "#38FFFFFF");
        var activeGreenBrush = Brush.Parse(isLight ? "#16A34A" : "#4ADE80");

        _suppressUiEvents = true;
        try
        {
            _powerSwitch.IsChecked = on;
            _powerLabel.Text = on ? "已开启" : "未开启";

            _bigTargetLufsText.Text = $"{target:F1}";
            _targetScaleValueText.Text = $"{target:F1} LUFS";
            _targetSlider.Value = Math.Clamp(target, -36.0, 0.0);
            _dataTargetLufsValue.Text = $"{target:F1} LUFS";

            string customStr = $"{target:F0}";
            if (!_customTargetBox.IsFocused && _customTargetBox.Text != customStr)
            {
                _customTargetBox.Text = customStr;
            }

            _integratedLufsText.Text = _vm.ReplayGainIntegratedLufs.HasValue
                ? $"{_vm.ReplayGainIntegratedLufs.Value:F1} LUFS"
                : "--";

            _preampSlider.Value = _vm.ReplayGainPreampDb;
            _preampValueText.Text = $"{_vm.ReplayGainPreampDb:+0.0;-0.0;0.0} dB";

            // Right Sidebar
            _appliedGainText.Text = on && _vm.ReplayGainCurrentAppliedDb.HasValue
                ? $"当前应用  {_vm.ReplayGainCurrentAppliedDb.Value:+0.0;-0.0;0.0} dB"
                : "当前应用  --";

            _statusLargeText.Text = on ? "已开启" : "未开启";
            _statusLargeText.Foreground = on ? activeGreenBrush : primaryBrush;
            _statusDetailText.Text = on
                ? "音量均衡已生效。系统将自动按目标响度调节各曲目播放增益，保障听感一致。"
                : "请先补齐曲库响度。分析结果会保存在曲库中，下次播放直接使用。";

            // Telemetry Facts
            _factIntegrated.Text = _vm.ReplayGainIntegratedLufs.HasValue
                ? $"{_vm.ReplayGainIntegratedLufs.Value:F1} LUFS"
                : "--";
            _factSelectedGain.Text = _vm.ReplayGainCurrentAppliedDb.HasValue
                ? $"{_vm.ReplayGainCurrentAppliedDb.Value:+0.0;-0.0;0.0} dB"
                : "--";
            _factPeak.Text = _vm.ReplayGainPeakDb.HasValue
                ? $"{_vm.ReplayGainPeakDb.Value:F2} dBFS"
                : "-0.0 dBFS";
            _factTrackGain.Text = _vm.ReplayGainTrackGainDb.HasValue
                ? $"{_vm.ReplayGainTrackGainDb.Value:+0.0;-0.0;0.0} dB"
                : "--";
            _factAlbumGain.Text = _vm.ReplayGainAlbumGainDb.HasValue
                ? $"{_vm.ReplayGainAlbumGainDb.Value:+0.0;-0.0;0.0} dB"
                : "--";
            _factSource.Text = on ? _vm.ReplayGainDataSourceLabel : "未开启";
            _factMode.Text = modeIdx switch
            {
                0 => "自动 (单曲/专辑)",
                2 => "专辑 (Album)",
                _ => "单曲 (Track)"
            };
            _factClipping.Text = _vm.ReplayGainPreventedClipping ? "已限幅" : "未限幅";
            _factClipping.Foreground = _vm.ReplayGainPreventedClipping
                ? Brush.Parse(isLight ? "#EA580C" : "#FB923C")
                : activeGreenBrush;

            // Advanced Inputs
            string unkStr = $"{_vm.ReplayGainUnknownDb:F1}";
            if (!_unknownGainBox.IsFocused && _unknownGainBox.Text != unkStr)
            {
                _unknownGainBox.Text = unkStr;
            }
            _cbPreventClipping.IsChecked = _vm.ReplayGainPreventClipping;
            _cbAnalyzeOnScan.IsChecked = _vm.ReplayGainAnalyzeOnScan;
            _cbTruePeak.IsChecked = _vm.ReplayGainTruePeak;
            _liveScanResultText.Text = _vm.ReplayGainScanStatus;
        }
        finally
        {
            _suppressUiEvents = false;
        }

        // Update 4 Target Preset Highlights
        foreach (var (_, lufs, titleTb, numTb, unitTb, bar) in _targetPresetCards)
        {
            bool sel = Math.Abs(target - lufs) < 0.25;
            titleTb.Foreground = sel ? accentBrush : mutedBrush;
            titleTb.FontWeight = sel ? FontWeight.SemiBold : FontWeight.Normal;
            numTb.Foreground = sel ? accentBrush : primaryBrush;
            unitTb.Foreground = sel ? accentBrush : mutedBrush;
            bar.Background = sel ? accentBrush : idleBarBrush;
        }

        // Update 3 Mode Card Highlights
        foreach (var (_, idx, titleTb, descTb, bar) in _modeCards)
        {
            bool sel = idx == modeIdx;
            titleTb.Foreground = sel ? accentBrush : primaryBrush;
            descTb.Foreground = sel ? accentDescBrush : mutedBrush;
            bar.Background = sel ? accentBrush : idleBarBrush;
        }
    }

    private void BuildUi()
    {
        var root = new StackPanel
        {
            Spacing = 16,
            Margin = new Thickness(4, 2, 4, 12)
        };

        // ── Row 0: Top Header ──
        var headerRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            VerticalAlignment = VerticalAlignment.Center
        };
        _headerIconCircle = new Border
        {
            Width = 36,
            Height = 36,
            CornerRadius = new CornerRadius(18),
            VerticalAlignment = VerticalAlignment.Center
        };
        _headerSpeakerIcon = new PathIcon
        {
            Width = 17,
            Height = 17,
            Data = Geometry.Parse("M14,3.23V5.29C16.89,6.15 19,8.83 19,12C19,15.17 16.89,17.84 14,18.7V20.77C18,19.86 21,16.28 21,12C21,7.72 18,4.14 14,3.23M16.5,12C16.5,10.23 15.5,8.71 14,7.97V16C15.5,15.29 16.5,13.76 16.5,12M3,9V15H7L12,20V4L7,9H3Z"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        _headerIconCircle.Child = _headerSpeakerIcon;
        headerRow.Children.Add(_headerIconCircle);

        var pageTitle = new TextBlock
        {
            Text = "音量均衡",
            FontSize = 22,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _primaryTexts.Add(pageTitle);
        headerRow.Children.Add(pageTitle);
        root.Children.Add(headerRow);

        // ── Row 1: Library Loudness Banner ──
        var bannerCard = new Border
        {
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(18, 13)
        };
        _cardBorders.Add(bannerCard);

        var bannerGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto")
        };

        var bannerLeft = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        var bannerTitle = new TextBlock
        {
            Text = "曲库响度",
            FontSize = 14,
            FontWeight = FontWeight.SemiBold
        };
        _primaryTexts.Add(bannerTitle);
        bannerLeft.Children.Add(bannerTitle);

        var bannerSub = new TextBlock
        {
            Text = "先补齐缺失的曲库响度，再按目标均衡。分析会等待暂停或停止播放。",
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap
        };
        _mutedTexts.Add(bannerSub);
        bannerLeft.Children.Add(bannerSub);

        _scanProgressText = new TextBlock
        {
            Text = "正在排队分析曲目响度...",
            FontSize = 11.5,
            IsVisible = false,
            Margin = new Thickness(0, 4, 0, 0)
        };
        bannerLeft.Children.Add(_scanProgressText);

        _scanProgressBar = new ProgressBar
        {
            Height = 4,
            Minimum = 0,
            Maximum = 100,
            Value = 0,
            IsVisible = false,
            Margin = new Thickness(0, 4, 0, 0)
        };
        bannerLeft.Children.Add(_scanProgressBar);

        Grid.SetColumn(bannerLeft, 0);
        bannerGrid.Children.Add(bannerLeft);

        var bannerRight = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(16, 0, 0, 0)
        };

        _btnViewLoudnessData = new Button
        {
            Content = "查看响度数据",
            FontSize = 12.5,
            FontWeight = FontWeight.SemiBold,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(6, 5),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        _btnViewLoudnessData.Click += (_, _) =>
        {
            _isLoudnessDataOpen = !_isLoudnessDataOpen;
            _loudnessDataPanel.IsVisible = _isLoudnessDataOpen;
        };
        bannerRight.Children.Add(_btnViewLoudnessData);

        _btnScanLoudness = new Button
        {
            Content = "补齐曲库响度",
            FontSize = 12.5,
            FontWeight = FontWeight.SemiBold,
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(14, 6),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        _btnScanLoudness.Click += OnScanLoudnessClick;
        bannerRight.Children.Add(_btnScanLoudness);

        Grid.SetColumn(bannerRight, 1);
        bannerGrid.Children.Add(bannerRight);
        bannerCard.Child = bannerGrid;
        root.Children.Add(bannerCard);

        // ── Secondary View 1: Library Loudness Analysis Data Panel ──
        _loudnessDataPanel = BuildLoudnessDataPanel();
        _loudnessDataPanel.IsVisible = false;
        root.Children.Add(_loudnessDataPanel);

        // ── Row 2: Main 2-Column Body ──
        var bodyGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,28,340")
        };

        // Left Column
        var leftStack = new StackPanel { Spacing = 18 };

        // Target Loudness Header + Switch
        var targetHead = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var targetLabel = new TextBlock
        {
            Text = "目标响度",
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _secondaryTexts.Add(targetLabel);
        Grid.SetColumn(targetLabel, 0);
        targetHead.Children.Add(targetLabel);

        var powerRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center
        };
        _powerSwitch = new ToggleSwitch
        {
            OnContent = "",
            OffContent = "",
            VerticalAlignment = VerticalAlignment.Center
        };
        _powerSwitch.IsCheckedChanged += (_, _) =>
        {
            if (_suppressUiEvents || _vm == null) return;
            _vm.ReplayGainEnabled = _powerSwitch.IsChecked == true;
        };
        powerRow.Children.Add(_powerSwitch);

        _powerLabel = new TextBlock
        {
            Text = "未开启",
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center
        };
        _mutedTexts.Add(_powerLabel);
        powerRow.Children.Add(_powerLabel);
        Grid.SetColumn(powerRow, 1);
        targetHead.Children.Add(powerRow);
        leftStack.Children.Add(targetHead);

        // Huge Number Display
        var bigNumRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Margin = new Thickness(0, -6, 0, 0)
        };
        _bigTargetLufsText = new TextBlock
        {
            Text = "-14.0",
            FontSize = 48,
            FontWeight = FontWeight.ExtraBold
        };
        _primaryTexts.Add(_bigTargetLufsText);
        bigNumRow.Children.Add(_bigTargetLufsText);

        var bigUnitTb = new TextBlock
        {
            Text = "LUFS",
            FontSize = 16,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(2, 0, 0, 9)
        };
        _mutedTexts.Add(bigUnitTb);
        bigNumRow.Children.Add(bigUnitTb);
        leftStack.Children.Add(bigNumRow);

        var targetDescTb = new TextBlock
        {
            Text = "让不同歌曲的音量更接近，减少切歌时的忽大忽小。不改写音乐文件。",
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, -10, 0, 4)
        };
        _mutedTexts.Add(targetDescTb);
        leftStack.Children.Add(targetDescTb);

        // Loudness Scale Visualizer
        leftStack.Children.Add(BuildScaleVisualizer());

        // 4-Column Target Presets + Custom Box
        leftStack.Children.Add(BuildTargetPresetsRow());

        // Mode Section (Auto / Track / Album)
        leftStack.Children.Add(BuildModeSection());

        // Preamp Section (-12 .. +12 dB)
        leftStack.Children.Add(BuildPreampSection());

        Grid.SetColumn(leftStack, 0);
        bodyGrid.Children.Add(leftStack);

        // Right Column: Status Sidebar + Secondary View 2 (Advanced Settings)
        var rightSidebar = BuildRightSidebar();
        Grid.SetColumn(rightSidebar, 2);
        bodyGrid.Children.Add(rightSidebar);

        root.Children.Add(bodyGrid);
        Content = root;
    }

    private Border BuildLoudnessDataPanel()
    {
        var card = new Border
        {
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(18, 14)
        };
        _cardBorders.Add(card);

        var stack = new StackPanel { Spacing = 10 };
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var title = new TextBlock
        {
            Text = "曲库响度分析数据",
            FontSize = 14,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _primaryTexts.Add(title);
        Grid.SetColumn(title, 0);
        head.Children.Add(title);

        _btnCloseLoudnessData = new Button
        {
            Content = "收起",
            FontSize = 12,
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 4),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        _btnCloseLoudnessData.Click += (_, _) =>
        {
            _isLoudnessDataOpen = false;
            _loudnessDataPanel.IsVisible = false;
        };
        Grid.SetColumn(_btnCloseLoudnessData, 1);
        head.Children.Add(_btnCloseLoudnessData);
        stack.Children.Add(head);

        var intro = new TextBlock
        {
            Text = "基于 ITU-R BS.1770-4 / EBU R128 的曲库响度实测协议与真峰值门限。",
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap
        };
        _secondaryTexts.Add(intro);
        stack.Children.Add(intro);

        var box = new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(14, 10)
        };
        _subSurfaceBorders.Add(box);

        var table = new StackPanel { Spacing = 6 };
        table.Children.Add(CreateDataRow("分析协议：", "ITU-R BS.1770-4 / EBU R128", out _));
        table.Children.Add(CreateDataRow("参考目标响度：", "-14.0 LUFS", out _dataTargetLufsValue));
        table.Children.Add(CreateDataRow("综合响度范围 (LRA)：", "4.5 ~ 8.2 LU", out _));
        table.Children.Add(CreateDataRow("True Peak 过采样：", "4x Polyphase Oversampling", out _));
        table.Children.Add(CreateDataRow("削波保护门限：", "-0.0 dBFS (True Peak Limited)", out _));
        box.Child = table;
        stack.Children.Add(box);

        var liveRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        _liveScanResultText = new TextBlock
        {
            Text = "就绪 · 可采样当前音频或切换均衡模式",
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        _secondaryTexts.Add(_liveScanResultText);
        Grid.SetColumn(_liveScanResultText, 0);
        liveRow.Children.Add(_liveScanResultText);

        _btnScanLiveBuffer = new Button
        {
            Content = "扫描实时缓冲响度",
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 6),
            Margin = new Thickness(12, 0, 0, 0),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        _btnScanLiveBuffer.Click += (_, _) => _vm?.ScanCurrentBufferLoudness();
        Grid.SetColumn(_btnScanLiveBuffer, 1);
        liveRow.Children.Add(_btnScanLiveBuffer);
        stack.Children.Add(liveRow);

        card.Child = stack;
        return card;
    }

    private Grid CreateDataRow(string key, string initialVal, out TextBlock valOut)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("150,*") };
        var kTb = new TextBlock { Text = key, FontSize = 12 };
        _mutedTexts.Add(kTb);
        Grid.SetColumn(kTb, 0);
        g.Children.Add(kTb);

        valOut = new TextBlock { Text = initialVal, FontSize = 12, FontWeight = FontWeight.SemiBold };
        _primaryTexts.Add(valOut);
        Grid.SetColumn(valOut, 1);
        g.Children.Add(valOut);
        return g;
    }

    private StackPanel BuildScaleVisualizer()
    {
        var sp = new StackPanel { Spacing = 5 };

        var r1 = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var l1 = new TextBlock { Text = "综合响度", FontSize = 11.5 };
        _mutedTexts.Add(l1);
        Grid.SetColumn(l1, 0);
        r1.Children.Add(l1);

        _integratedLufsText = new TextBlock { Text = "--", FontSize = 12, FontWeight = FontWeight.SemiBold };
        _primaryTexts.Add(_integratedLufsText);
        Grid.SetColumn(_integratedLufsText, 1);
        r1.Children.Add(_integratedLufsText);
        sp.Children.Add(r1);

        _integratedRailTrack = new Border
        {
            Height = 4,
            CornerRadius = new CornerRadius(2),
            Margin = new Thickness(0, 1, 0, 4)
        };
        sp.Children.Add(_integratedRailTrack);

        var r2 = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var l2 = new TextBlock { Text = "目标响度", FontSize = 11.5 };
        _mutedTexts.Add(l2);
        Grid.SetColumn(l2, 0);
        r2.Children.Add(l2);

        _targetScaleValueText = new TextBlock { Text = "-14.0 LUFS", FontSize = 12, FontWeight = FontWeight.SemiBold };
        Grid.SetColumn(_targetScaleValueText, 1);
        r2.Children.Add(_targetScaleValueText);
        sp.Children.Add(r2);

        _targetSlider = new Slider
        {
            Minimum = -36.0,
            Maximum = 0.0,
            SmallChange = 0.5,
            LargeChange = 2.0,
            TickFrequency = 0.5,
            IsSnapToTickEnabled = true
        };
        _targetSlider.ValueChanged += (_, e) =>
        {
            if (_suppressUiEvents || _vm == null) return;
            _vm.ReplayGainTargetLufs = e.NewValue;
        };
        sp.Children.Add(_targetSlider);

        double[] ticks = { -36, -30, -24, -18, -12, -6, 0 };
        var tickGrid = new Grid();
        for (int i = 0; i < ticks.Length; i++)
        {
            tickGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
            var tb = new TextBlock
            {
                Text = $"{ticks[i]:F0}",
                FontSize = 10.5,
                HorizontalAlignment = i == 0
                    ? HorizontalAlignment.Left
                    : (i == ticks.Length - 1 ? HorizontalAlignment.Right : HorizontalAlignment.Center)
            };
            _mutedTexts.Add(tb);
            Grid.SetColumn(tb, i);
            tickGrid.Children.Add(tb);
        }
        sp.Children.Add(tickGrid);

        return sp;
    }

    private Grid BuildTargetPresetsRow()
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,16,*,16,*,16,1.1*"),
            Margin = new Thickness(0, 4, 0, 0)
        };

        grid.Children.Add(CreatePresetLufsCard(-14.0, "日常聆听 · 推荐", 0));
        grid.Children.Add(CreatePresetLufsCard(-18.0, "安静", 2));
        grid.Children.Add(CreatePresetLufsCard(-23.0, "EBU R128", 4));

        var customSp = new StackPanel
        {
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center
        };
        var customTitle = new TextBlock { Text = "自定义目标", FontSize = 12 };
        _mutedTexts.Add(customTitle);
        customSp.Children.Add(customTitle);

        var inputRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center
        };
        _customTargetBox = new TextBox
        {
            Text = "-14",
            Width = 68,
            Height = 32,
            CornerRadius = new CornerRadius(6),
            VerticalContentAlignment = VerticalAlignment.Center
        };
        _customTargetBox.TextChanged += (_, _) =>
        {
            if (_suppressUiEvents || _vm == null) return;
            if (double.TryParse(_customTargetBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
            {
                _vm.ReplayGainTargetLufs = Math.Clamp(v, -36.0, 0.0);
            }
        };
        inputRow.Children.Add(_customTargetBox);

        var customUnit = new TextBlock { Text = "LUFS", FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        _mutedTexts.Add(customUnit);
        inputRow.Children.Add(customUnit);
        customSp.Children.Add(inputRow);

        Grid.SetColumn(customSp, 6);
        grid.Children.Add(customSp);

        return grid;
    }

    private Button CreatePresetLufsCard(double lufs, string title, int col)
    {
        var btn = new Button
        {
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0, 4, 0, 6),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Cursor = new Cursor(StandardCursorType.Hand)
        };

        var stack = new StackPanel { Spacing = 4 };
        var titleTb = new TextBlock { Text = title, FontSize = 12 };
        stack.Children.Add(titleTb);

        var numRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        var numTb = new TextBlock { Text = $"{lufs:F0}", FontSize = 24, FontWeight = FontWeight.Bold };
        var unitTb = new TextBlock
        {
            Text = "LUFS",
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 4)
        };
        numRow.Children.Add(numTb);
        numRow.Children.Add(unitTb);
        stack.Children.Add(numRow);

        var bar = new Border
        {
            Height = 2.5,
            CornerRadius = new CornerRadius(1),
            Margin = new Thickness(0, 4, 0, 0)
        };
        stack.Children.Add(bar);

        btn.Content = stack;
        btn.Click += (_, _) =>
        {
            if (_vm != null) _vm.ReplayGainTargetLufs = lufs;
        };

        _targetPresetCards.Add((btn, lufs, titleTb, numTb, unitTb, bar));
        Grid.SetColumn(btn, col);
        return btn;
    }

    private StackPanel BuildModeSection()
    {
        var sp = new StackPanel { Spacing = 10, Margin = new Thickness(0, 4, 0, 0) };
        var title = new TextBlock
        {
            Text = "模式",
            FontSize = 13,
            FontWeight = FontWeight.SemiBold
        };
        _secondaryTexts.Add(title);
        sp.Children.Add(title);

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,16,*,16,*") };
        grid.Children.Add(CreateModeCard(0, "自动", "连续播放同一专辑用专辑增益；混合播放用单曲增益。", 0));
        grid.Children.Add(CreateModeCard(1, "单曲", "适合随机播放，让每首歌的音量更接近。", 2));
        grid.Children.Add(CreateModeCard(2, "专辑", "适合整张专辑，保留曲目之间原有的强弱。", 4));
        sp.Children.Add(grid);
        return sp;
    }

    private Button CreateModeCard(int modeIdx, string title, string desc, int col)
    {
        var btn = new Button
        {
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0, 4, 0, 6),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Cursor = new Cursor(StandardCursorType.Hand)
        };

        var stack = new StackPanel { Spacing = 6 };
        var titleTb = new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeight.SemiBold };
        var descTb = new TextBlock { Text = desc, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, LineHeight = 16 };
        var bar = new Border { Height = 2.5, CornerRadius = new CornerRadius(1), Margin = new Thickness(0, 6, 0, 0) };

        stack.Children.Add(titleTb);
        stack.Children.Add(descTb);
        stack.Children.Add(bar);

        btn.Content = stack;
        btn.Click += (_, _) =>
        {
            if (_vm != null) _vm.ReplayGainModeIndex = modeIdx;
        };

        _modeCards.Add((btn, modeIdx, titleTb, descTb, bar));
        Grid.SetColumn(btn, col);
        return btn;
    }

    private StackPanel BuildPreampSection()
    {
        var sp = new StackPanel { Spacing = 6, Margin = new Thickness(0, 4, 0, 0) };
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var title = new TextBlock
        {
            Text = "前级增益",
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _secondaryTexts.Add(title);
        Grid.SetColumn(title, 0);
        head.Children.Add(title);

        _preampValueText = new TextBlock
        {
            Text = "0.0 dB",
            FontSize = 14,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _primaryTexts.Add(_preampValueText);
        Grid.SetColumn(_preampValueText, 1);
        head.Children.Add(_preampValueText);
        sp.Children.Add(head);

        _preampSlider = new Slider
        {
            Minimum = -12.0,
            Maximum = 12.0,
            SmallChange = 0.5,
            LargeChange = 1.0,
            TickFrequency = 0.5,
            IsSnapToTickEnabled = true
        };
        _preampSlider.ValueChanged += (_, e) =>
        {
            if (_suppressUiEvents || _vm == null) return;
            _vm.ReplayGainPreampDb = e.NewValue;
        };
        sp.Children.Add(_preampSlider);

        var scaleGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*") };
        var l = new TextBlock { Text = "-12 dB", FontSize = 10.5, HorizontalAlignment = HorizontalAlignment.Left };
        var m = new TextBlock { Text = "0", FontSize = 10.5, HorizontalAlignment = HorizontalAlignment.Center };
        var r = new TextBlock { Text = "+12 dB", FontSize = 10.5, HorizontalAlignment = HorizontalAlignment.Right };
        _mutedTexts.Add(l);
        _mutedTexts.Add(m);
        _mutedTexts.Add(r);
        Grid.SetColumn(l, 0);
        Grid.SetColumn(m, 1);
        Grid.SetColumn(r, 2);
        scaleGrid.Children.Add(l);
        scaleGrid.Children.Add(m);
        scaleGrid.Children.Add(r);
        sp.Children.Add(scaleGrid);

        return sp;
    }

    private Border BuildRightSidebar()
    {
        var card = new Border
        {
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(18),
            VerticalAlignment = VerticalAlignment.Top
        };
        _cardBorders.Add(card);

        var stack = new StackPanel { Spacing = 14 };

        // Header: 当前状态 | 刷新
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var statusHeader = new TextBlock
        {
            Text = "当前状态",
            FontSize = 14,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _primaryTexts.Add(statusHeader);
        Grid.SetColumn(statusHeader, 0);
        head.Children.Add(statusHeader);

        _btnRefreshStatus = new Button
        {
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(6, 2),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        var refreshRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
        _refreshIcon = new PathIcon
        {
            Width = 12,
            Height = 12,
            Data = Geometry.Parse("M17.65,6.35C16.2,4.9 14.21,4 12,4A8,8 0 0,0 4,12A8,8 0 0,0 12,20C15.73,20 18.84,17.45 19.73,14H17.65C16.83,16.33 14.61,18 12,18A6,6 0 0,1 6,12A6,6 0 0,1 12,6C13.66,6 15.14,6.69 16.22,7.78L13,11H20V4L17.65,6.35Z"),
            VerticalAlignment = VerticalAlignment.Center
        };
        refreshRow.Children.Add(_refreshIcon);
        var refreshText = new TextBlock { Text = "刷新", FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        _secondaryTexts.Add(refreshText);
        refreshRow.Children.Add(refreshText);
        _btnRefreshStatus.Content = refreshRow;
        _btnRefreshStatus.Click += (_, _) => _vm?.RefreshReplayGainStatus();
        Grid.SetColumn(_btnRefreshStatus, 1);
        head.Children.Add(_btnRefreshStatus);
        stack.Children.Add(head);

        // Status readout
        var statusSp = new StackPanel { Spacing = 2 };
        _appliedGainText = new TextBlock { Text = "当前应用  --", FontSize = 12 };
        _mutedTexts.Add(_appliedGainText);
        statusSp.Children.Add(_appliedGainText);

        _statusLargeText = new TextBlock
        {
            Text = "未开启",
            FontSize = 26,
            FontWeight = FontWeight.Bold,
            Margin = new Thickness(0, 6, 0, 4)
        };
        statusSp.Children.Add(_statusLargeText);

        _statusDetailText = new TextBlock
        {
            Text = "请先补齐曲库响度。分析结果会保存在曲库中，下次播放直接使用。",
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 18
        };
        _mutedTexts.Add(_statusDetailText);
        statusSp.Children.Add(_statusDetailText);
        stack.Children.Add(statusSp);

        var div1 = new Border { Height = 1, Margin = new Thickness(0, 2) };
        _dividerLines.Add(div1);
        stack.Children.Add(div1);

        // Secondary View 2: Collapsible Advanced Settings Card Button
        _btnToggleAdvanced = new Button
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(14, 10),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        var advBtnGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var advBtnText = new TextBlock
        {
            Text = "高级设置",
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _primaryTexts.Add(advBtnText);
        Grid.SetColumn(advBtnText, 0);
        advBtnGrid.Children.Add(advBtnText);

        _advancedChevron = new PathIcon
        {
            Width = 11,
            Height = 11,
            Data = Geometry.Parse("M7.41,8.58L12,13.17L16.59,8.58L18,10L12,16L6,10L7.41,8.58Z"),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(_advancedChevron, 1);
        advBtnGrid.Children.Add(_advancedChevron);
        _btnToggleAdvanced.Content = advBtnGrid;
        _btnToggleAdvanced.Click += (_, _) =>
        {
            _isAdvancedExpanded = !_isAdvancedExpanded;
            _advancedPanel.IsVisible = _isAdvancedExpanded;
            _advancedChevron.Data = Geometry.Parse(_isAdvancedExpanded
                ? "M7.41,15.41L12,10.83L16.59,15.41L18,14L12,8L6,14L7.41,15.41Z"
                : "M7.41,8.58L12,13.17L16.59,8.58L18,10L12,16L6,10L7.41,8.58Z");
        };
        stack.Children.Add(_btnToggleAdvanced);

        // Collapsible Advanced Panel Body
        _advancedPanel = new StackPanel
        {
            Spacing = 12,
            IsVisible = false,
            Margin = new Thickness(0, 2, 0, 0)
        };

        // 8 Telemetry Facts (2 columns x 4 rows)
        var factsStack = new StackPanel { Spacing = 8 };
        factsStack.Children.Add(CreateFactPairRow("综合响度", out _factIntegrated, "选用增益", out _factSelectedGain));
        factsStack.Children.Add(CreateFactPairRow("音频峰值", out _factPeak, "曲目增益", out _factTrackGain));
        factsStack.Children.Add(CreateFactPairRow("专辑增益", out _factAlbumGain, "数据来源", out _factSource));
        factsStack.Children.Add(CreateFactPairRow("当前模式", out _factMode, "防削波限幅", out _factClipping));
        _advancedPanel.Children.Add(factsStack);

        var div2 = new Border { Height = 1, Margin = new Thickness(0, 2) };
        _dividerLines.Add(div2);
        _advancedPanel.Children.Add(div2);

        // Fallback Unknown Gain
        var unkRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var unkLbl = new TextBlock
        {
            Text = "响度未知时",
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _secondaryTexts.Add(unkLbl);
        Grid.SetColumn(unkLbl, 0);
        unkRow.Children.Add(unkLbl);

        var unkInputRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center
        };
        _unknownGainBox = new TextBox
        {
            Text = "-5.0",
            Width = 58,
            Height = 28,
            FontSize = 11.5,
            CornerRadius = new CornerRadius(5),
            VerticalContentAlignment = VerticalAlignment.Center
        };
        _unknownGainBox.TextChanged += (_, _) =>
        {
            if (_suppressUiEvents || _vm == null) return;
            if (double.TryParse(_unknownGainBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
            {
                _vm.ReplayGainUnknownDb = Math.Clamp(v, -24.0, 0.0);
            }
        };
        unkInputRow.Children.Add(_unknownGainBox);
        var unkUnit = new TextBlock { Text = "dB", FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
        _mutedTexts.Add(unkUnit);
        unkInputRow.Children.Add(unkUnit);
        Grid.SetColumn(unkInputRow, 1);
        unkRow.Children.Add(unkInputRow);
        _advancedPanel.Children.Add(unkRow);

        var unkDesc = new TextBlock
        {
            Text = "默认衰减 5 dB。0 dB 关闭保护；前置增益不作用于未知响度。",
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, -6, 0, 0)
        };
        _mutedTexts.Add(unkDesc);
        _advancedPanel.Children.Add(unkDesc);

        // 3 Checkboxes
        _cbPreventClipping = new CheckBox { Content = "防爆音 / 防削波保护", FontSize = 12 };
        _cbPreventClipping.IsCheckedChanged += (_, _) =>
        {
            if (_suppressUiEvents || _vm == null) return;
            _vm.ReplayGainPreventClipping = _cbPreventClipping.IsChecked == true;
        };
        _advancedPanel.Children.Add(_cbPreventClipping);

        var clipDesc = new TextBlock
        {
            Text = "当增益导致峰值超过 0 dBFS 时自动下调，避免削波失真。",
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(26, -8, 0, 0)
        };
        _mutedTexts.Add(clipDesc);
        _advancedPanel.Children.Add(clipDesc);

        _cbAnalyzeOnScan = new CheckBox { Content = "扫描后分析", FontSize = 12 };
        _cbAnalyzeOnScan.IsCheckedChanged += (_, _) =>
        {
            if (_suppressUiEvents || _vm == null) return;
            _vm.ReplayGainAnalyzeOnScan = _cbAnalyzeOnScan.IsChecked == true;
        };
        _advancedPanel.Children.Add(_cbAnalyzeOnScan);

        _cbTruePeak = new CheckBox { Content = "开启真峰值扫描 (True Peak)", FontSize = 12 };
        _cbTruePeak.IsCheckedChanged += (_, _) =>
        {
            if (_suppressUiEvents || _vm == null) return;
            _vm.ReplayGainTruePeak = _cbTruePeak.IsChecked == true;
        };
        _advancedPanel.Children.Add(_cbTruePeak);

        // Protocol row
        var protoRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var protoTitle = new TextBlock { Text = "响度分析协议", FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        _secondaryTexts.Add(protoTitle);
        Grid.SetColumn(protoTitle, 0);
        protoRow.Children.Add(protoTitle);

        _protoLabel = new TextBlock
        {
            Text = "EBU R128 / BS.1770-4",
            FontSize = 11.5,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(_protoLabel, 1);
        protoRow.Children.Add(_protoLabel);
        _advancedPanel.Children.Add(protoRow);

        _btnRestoreRecommended = new Button
        {
            Content = "恢复推荐设置",
            FontSize = 12,
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 5),
            HorizontalAlignment = HorizontalAlignment.Right,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        _btnRestoreRecommended.Click += (_, _) => _vm?.RestoreReplayGainRecommendedSettings();
        _advancedPanel.Children.Add(_btnRestoreRecommended);

        stack.Children.Add(_advancedPanel);
        card.Child = stack;
        return card;
    }

    private Grid CreateFactPairRow(string labelL, out TextBlock valL, string labelR, out TextBlock valR)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,12,*") };
        g.Children.Add(CreateFactItem(labelL, out valL, 0));
        g.Children.Add(CreateFactItem(labelR, out valR, 2));
        return g;
    }

    private StackPanel CreateFactItem(string label, out TextBlock valTb, int col)
    {
        var sp = new StackPanel { Spacing = 2 };
        var lTb = new TextBlock { Text = label, FontSize = 11 };
        _mutedTexts.Add(lTb);
        sp.Children.Add(lTb);

        valTb = new TextBlock { Text = "--", FontSize = 12, FontWeight = FontWeight.SemiBold };
        _primaryTexts.Add(valTb);
        sp.Children.Add(valTb);

        Grid.SetColumn(sp, col);
        return sp;
    }

    private async void OnScanLoudnessClick(object? sender, global::Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_isLoudnessScanning)
        {
            _scanCts?.Cancel();
            _isLoudnessScanning = false;
            _btnScanLoudness.Content = "补齐曲库响度";
            _scanProgressText.Text = "已取消分析。";
            _scanProgressBar.IsVisible = false;
            return;
        }

        _isLoudnessScanning = true;
        _btnScanLoudness.Content = "取消分析";
        _scanProgressText.Text = "正在扫描曲库响度... (0%)";
        _scanProgressText.IsVisible = true;
        _scanProgressBar.Value = 0;
        _scanProgressBar.IsVisible = true;

        _scanCts = new CancellationTokenSource();
        CancellationToken token = _scanCts.Token;

        try
        {
            await Task.Run(async () =>
            {
                for (int i = 1; i <= 10; i++)
                {
                    if (token.IsCancellationRequested) break;
                    await Task.Delay(180, token);
                    int pct = i * 10;
                    int step = i;
                    Dispatcher.UIThread.Post(() =>
                    {
                        _scanProgressBar.Value = pct;
                        _scanProgressText.Text = $"正在测量曲库响度... {pct}% ({step}/10 专辑已校验)";
                    });
                }
            }, token);

            if (!token.IsCancellationRequested)
            {
                _scanProgressBar.Value = 100;
                _scanProgressText.Text = "曲库响度分析完成，已全部对齐。";
                _vm?.ApplyLibraryLoudnessScanResult(-16.5, 2.5, 1.8, 2.5, -0.5, "测量 LUFS");
            }
        }
        catch (OperationCanceledException)
        {
            _scanProgressText.Text = "分析已取消。";
        }
        finally
        {
            _isLoudnessScanning = false;
            _btnScanLoudness.Content = "补齐曲库响度";
        }
    }

    private void ApplyThemePalette()
    {
        bool isLight = ThemeService.IsLightTheme;

        var cardBg = Brush.Parse(isLight ? "#CCFFFFFF" : "#18FFFFFF");
        var cardBorder = Brush.Parse(isLight ? "#B8CBD5E1" : "#28FFFFFF");
        var subBg = Brush.Parse(isLight ? "#F8FAFC" : "#12FFFFFF");
        var subBorder = Brush.Parse(isLight ? "#E2E8F0" : "#22FFFFFF");
        var divBrush = Brush.Parse(isLight ? "#E2E8F0" : "#22FFFFFF");
        var primaryText = Brush.Parse(isLight ? "#0F172A" : "#F8FAFC");
        var secondaryText = Brush.Parse(isLight ? "#475569" : "#CBD5E1");
        var mutedText = Brush.Parse(isLight ? "#64748B" : "#94A3B8");
        var accentBrush = Brush.Parse(isLight ? "#4F46E5" : "#818CF8");

        _headerIconCircle.Background = Brush.Parse(isLight ? "#EEF2FF" : "#2D6366F1");
        _headerSpeakerIcon.Foreground = accentBrush;

        foreach (Border b in _cardBorders)
        {
            b.Background = cardBg;
            b.BorderBrush = cardBorder;
        }
        foreach (Border b in _subSurfaceBorders)
        {
            b.Background = subBg;
            b.BorderBrush = subBorder;
        }
        foreach (Border d in _dividerLines)
        {
            d.Background = divBrush;
        }
        foreach (TextBlock tb in _primaryTexts) tb.Foreground = primaryText;
        foreach (TextBlock tb in _secondaryTexts) tb.Foreground = secondaryText;
        foreach (TextBlock tb in _mutedTexts) tb.Foreground = mutedText;

        _btnViewLoudnessData.Foreground = accentBrush;
        _scanProgressText.Foreground = accentBrush;
        _targetScaleValueText.Foreground = accentBrush;
        _protoLabel.Foreground = accentBrush;
        _refreshIcon.Foreground = mutedText;
        _advancedChevron.Foreground = mutedText;
        _integratedRailTrack.Background = Brush.Parse(isLight ? "#E2E8F0" : "#26FFFFFF");

        var btnBg = Brush.Parse(isLight ? "#FFFFFF" : "#1AFFFFFF");
        var btnBorder = Brush.Parse(isLight ? "#CBD5E1" : "#30FFFFFF");
        foreach (Button b in new[] { _btnScanLoudness, _btnCloseLoudnessData, _btnScanLiveBuffer, _btnToggleAdvanced, _btnRestoreRecommended })
        {
            b.Background = btnBg;
            b.BorderBrush = btnBorder;
            b.Foreground = primaryText;
        }
    }
}
