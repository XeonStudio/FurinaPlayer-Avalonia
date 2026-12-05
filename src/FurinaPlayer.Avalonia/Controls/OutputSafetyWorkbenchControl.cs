using System;
using System.Collections.Generic;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using FurinaPlayer.Avalonia.Services;
using FurinaPlayer.Avalonia.ViewModels;

namespace FurinaPlayer.Avalonia.Controls;

/// <summary>
/// Output Safety workbench (1:1 port of WinUI 3 DspPage.ExtraWorkbenches.CreateOutputSafetyWorkbench),
/// featuring the 4 real-time safety guards (True Peak Limiter, DC Highpass Filter, Safe Volume Cap,
/// Soft Anti-Pop Fade), clickable secondary configuration panels, live status pill, audio engine
/// soft-reset trigger, and dual Light (White Acrylic) / Dark (Liquid Glass) theming.
/// </summary>
public sealed class OutputSafetyWorkbenchControl : UserControl
{
    private DspViewModel? _vm;
    private bool _suppressUiEvents;
    private int _expandedCardIndex = -1;

    private readonly List<Border> _cardBorders = new();
    private readonly List<Border> _dividerLines = new();
    private readonly List<TextBlock> _primaryTexts = new();
    private readonly List<TextBlock> _secondaryTexts = new();
    private readonly List<TextBlock> _mutedTexts = new();
    private readonly List<TextBlock> _statusTexts = new();
    private readonly List<StackPanel> _secondaryPanels = new();
    private readonly List<Button> _presetButtons = new();
    private readonly List<(Button Btn, Action UpdateStyle)> _secondaryActionButtons = new();

    // Header
    private Border _headerIconCircle = null!;
    private PathIcon _headerLockIcon = null!;
    private Border _readyPill = null!;
    private PathIcon _readyPillIcon = null!;
    private TextBlock _readyPillText = null!;

    // Card 1: True Peak Limiter
    private TextBlock _limiterStatusText = null!;
    private TextBlock _limiterSettingText = null!;
    private ToggleSwitch _limiterEnableSwitch = null!;
    private ToggleSwitch _limiterAutoSwitch = null!;
    private TextBlock _limiterCeilingValText = null!;
    private Slider _limiterCeilingSlider = null!;
    private TextBlock _limiterReleaseValText = null!;
    private Slider _limiterReleaseSlider = null!;
    private Button _btnOpenFullLimiter = null!;

    // Card 2: DC Highpass Filter
    private TextBlock _dcStatusText = null!;
    private TextBlock _dcSettingText = null!;
    private ToggleSwitch _dcEnableSwitch = null!;
    private TextBlock _dcCutoffValText = null!;
    private Slider _dcCutoffSlider = null!;

    // Card 3: Safe Volume Cap
    private TextBlock _capStatusText = null!;
    private TextBlock _capSettingText = null!;
    private ToggleSwitch _capEnableSwitch = null!;
    private TextBlock _capLimitValText = null!;
    private Slider _capLimitSlider = null!;

    // Card 4: Soft Anti-Pop Fade
    private TextBlock _fadeStatusText = null!;
    private TextBlock _fadeSettingText = null!;
    private ToggleSwitch _fadeEnableSwitch = null!;
    private TextBlock _fadeMsValText = null!;
    private Slider _fadeMsSlider = null!;
    private Button _btnSoftResetEngine = null!;

    public OutputSafetyWorkbenchControl()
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
            _vm.OutputSafetyStateSynced -= RefreshVisuals;
        }

        _vm = vm;
        if (_vm != null)
        {
            _vm.PropertyChanged += OnVmPropertyChanged;
            _vm.OutputSafetyStateSynced += RefreshVisuals;
        }

        RefreshVisuals();
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DspViewModel.TruePeakLimiterEnabled)
            or nameof(DspViewModel.LimiterAutoCeiling)
            or nameof(DspViewModel.LimiterManualCeilingDb)
            or nameof(DspViewModel.LimiterReleaseMs)
            or nameof(DspViewModel.LimiterEnabled)
            or nameof(DspViewModel.DcHighpassEnabled)
            or nameof(DspViewModel.DcHighpassCutoffHz)
            or nameof(DspViewModel.SafeVolumeCapDb)
            or nameof(DspViewModel.AntiPopFadeEnabled)
            or nameof(DspViewModel.AntiPopFadeMs)
            or nameof(DspViewModel.SrcModeIndex))
        {
            RefreshVisuals();
        }
    }

    public void RefreshVisuals()
    {
        if (_vm == null) return;

        bool isLight = ThemeService.IsLightTheme;
        var activeGreen = Brush.Parse(isLight ? "#16A34A" : "#4ADE80");
        var bypassedMuted = Brush.Parse(isLight ? "#64748B" : "#94A3B8");
        var accentBrush = Brush.Parse(isLight ? "#4F46E5" : "#818CF8");

        int activeCount = 0;
        if (_vm.TruePeakLimiterEnabled) activeCount++;
        if (_vm.DcHighpassEnabled) activeCount++;
        if (_vm.LimiterEnabled) activeCount++;
        if (_vm.AntiPopFadeEnabled) activeCount++;

        // Header Status Pill
        if (activeCount == 4)
        {
            _readyPill.Background = Brush.Parse(isLight ? "#F0FDF4" : "#2D22C55E");
            _readyPill.BorderBrush = Brush.Parse(isLight ? "#BBF7D0" : "#504ADE80");
            _readyPillIcon.Foreground = activeGreen;
            _readyPillText.Foreground = activeGreen;
            _readyPillText.Text = "待命 · 实时防护生效中";
        }
        else if (activeCount > 0)
        {
            _readyPill.Background = Brush.Parse(isLight ? "#F0FDF4" : "#2D22C55E");
            _readyPill.BorderBrush = Brush.Parse(isLight ? "#BBF7D0" : "#504ADE80");
            _readyPillIcon.Foreground = activeGreen;
            _readyPillText.Foreground = activeGreen;
            _readyPillText.Text = $"实时防护生效中 ({activeCount}/4)";
        }
        else
        {
            var warnBrush = Brush.Parse(isLight ? "#D97706" : "#FBBF24");
            _readyPill.Background = Brush.Parse(isLight ? "#FFFBEB" : "#2DF59E0B");
            _readyPill.BorderBrush = Brush.Parse(isLight ? "#FDE68A" : "#50FBBF24");
            _readyPillIcon.Foreground = warnBrush;
            _readyPillText.Foreground = warnBrush;
            _readyPillText.Text = "安全防护已暂停";
        }

        _suppressUiEvents = true;
        try
        {
            // Card 1: True Peak Limiter
            double effCeiling = _vm.LimiterAutoCeiling
                ? (_vm.IsSrcActiveForSafety ? -1.0 : 0.0)
                : _vm.LimiterManualCeilingDb;
            string limModeText = _vm.LimiterAutoCeiling
                ? (_vm.IsSrcActiveForSafety ? $"自动限制: {effCeiling:0.0} dBTP (SRC)" : $"自动限制: {effCeiling:0.0} dBTP")
                : $"手动限制: {effCeiling:0.0} dBTP";
            _limiterStatusText.Text = _vm.TruePeakLimiterEnabled ? limModeText : "限幅已旁路";
            _limiterStatusText.Foreground = _vm.TruePeakLimiterEnabled ? activeGreen : bypassedMuted;
            _limiterSettingText.Text = _vm.TruePeakLimiterEnabled
                ? $"已启用 · 释放 {_vm.LimiterReleaseMs:0}ms"
                : $"已旁路 · 释放 {_vm.LimiterReleaseMs:0}ms";

            _limiterEnableSwitch.IsChecked = _vm.TruePeakLimiterEnabled;
            _limiterAutoSwitch.IsChecked = _vm.LimiterAutoCeiling;
            _limiterCeilingSlider.Value = _vm.LimiterManualCeilingDb;
            _limiterCeilingSlider.IsEnabled = _vm.TruePeakLimiterEnabled && !_vm.LimiterAutoCeiling;
            _limiterCeilingValText.Text = _vm.LimiterAutoCeiling
                ? $"{effCeiling:0.0} dBTP (自动)"
                : $"{_vm.LimiterManualCeilingDb:0.0} dBTP";
            _limiterReleaseSlider.Value = _vm.LimiterReleaseMs;
            _limiterReleaseSlider.IsEnabled = _vm.TruePeakLimiterEnabled;
            _limiterReleaseValText.Text = $"{_vm.LimiterReleaseMs:0} ms";

            // Card 2: DC Highpass Filter
            _dcStatusText.Text = _vm.DcHighpassEnabled
                ? $"截止频率: {_vm.DcHighpassCutoffHz:0.0} Hz"
                : "直流滤除已旁路";
            _dcStatusText.Foreground = _vm.DcHighpassEnabled ? activeGreen : bypassedMuted;
            _dcSettingText.Text = _vm.DcHighpassEnabled ? "硬件防护 · 持续运行" : "已旁路";
            _dcEnableSwitch.IsChecked = _vm.DcHighpassEnabled;
            _dcCutoffSlider.Value = _vm.DcHighpassCutoffHz;
            _dcCutoffSlider.IsEnabled = _vm.DcHighpassEnabled;
            _dcCutoffValText.Text = $"{_vm.DcHighpassCutoffHz:0.0} Hz";

            // Card 3: Safe Volume Cap
            _capStatusText.Text = _vm.LimiterEnabled
                ? $"安全上限: {_vm.SafeVolumeCapDb:0.0} dBFS"
                : "软限幅防护已关闭";
            _capStatusText.Foreground = _vm.LimiterEnabled ? activeGreen : bypassedMuted;
            _capSettingText.Text = _vm.LimiterEnabled ? "全链路约束 · 自动对齐" : "已关闭";
            _capEnableSwitch.IsChecked = _vm.LimiterEnabled;
            _capLimitSlider.Value = _vm.SafeVolumeCapDb;
            _capLimitSlider.IsEnabled = _vm.LimiterEnabled;
            _capLimitValText.Text = $"{_vm.SafeVolumeCapDb:0.0} dBFS";

            // Card 4: Soft Anti-Pop Fade
            _fadeStatusText.Text = _vm.AntiPopFadeEnabled
                ? $"淡入耗时: {_vm.AntiPopFadeMs:0} ms"
                : "防爆音淡入已关闭";
            _fadeStatusText.Foreground = _vm.AntiPopFadeEnabled ? activeGreen : bypassedMuted;
            _fadeSettingText.Text = _vm.AntiPopFadeEnabled ? "平滑引擎 · 已激活" : "已关闭";
            _fadeEnableSwitch.IsChecked = _vm.AntiPopFadeEnabled;
            _fadeMsSlider.Value = _vm.AntiPopFadeMs;
            _fadeMsSlider.IsEnabled = _vm.AntiPopFadeEnabled;
            _fadeMsValText.Text = $"{_vm.AntiPopFadeMs:0} ms";
        }
        finally
        {
            _suppressUiEvents = false;
        }

        // Update preset pill active states
        foreach (Button pill in _presetButtons)
        {
            if (pill.Tag is (string kind, double val))
            {
                bool active = kind switch
                {
                    "dc" => Math.Abs(_vm.DcHighpassCutoffHz - val) < 0.05,
                    "cap" => Math.Abs(_vm.SafeVolumeCapDb - val) < 0.05,
                    "fade" => Math.Abs(_vm.AntiPopFadeMs - val) < 0.5,
                    _ => false
                };
                if (active)
                {
                    pill.Background = new SolidColorBrush(Color.FromArgb(isLight ? (byte)0x1F : (byte)0x33, 79, 70, 229));
                    pill.BorderBrush = accentBrush;
                    pill.Foreground = Brush.Parse(isLight ? "#4338CA" : "#C7D2FE");
                }
                else
                {
                    pill.Background = Brush.Parse(isLight ? "#FFFFFF" : "#14FFFFFF");
                    pill.BorderBrush = Brush.Parse(isLight ? "#CBD5E1" : "#26FFFFFF");
                    pill.Foreground = Brush.Parse(isLight ? "#334155" : "#CBD5E1");
                }
            }
        }
    }

    private void BuildUi()
    {
        var root = new StackPanel
        {
            Spacing = 16,
            Margin = new Thickness(4, 2, 4, 12)
        };

        // ── Row 0: Header ──
        var headerGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto")
        };

        var titleRow = new StackPanel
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
        _headerLockIcon = new PathIcon
        {
            Width = 17,
            Height = 17,
            Data = Geometry.Parse("M12,17A2,2 0 0,0 14,15C14,13.89 13.1,13 12,13A2,2 0 0,0 10,15A2,2 0 0,0 12,17M18,8A2,2 0 0,1 20,10V20A2,2 0 0,1 18,22H6A2,2 0 0,1 4,20V10C4,8.89 4.9,8 6,8H7V6A5,5 0 0,1 12,1A5,5 0 0,1 17,6V8H18M12,3A3,3 0 0,0 9,6V8H15V6A3,3 0 0,0 12,3Z"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        _headerIconCircle.Child = _headerLockIcon;
        titleRow.Children.Add(_headerIconCircle);

        var pageTitle = new TextBlock
        {
            Text = "输出安全",
            FontSize = 22,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _primaryTexts.Add(pageTitle);
        titleRow.Children.Add(pageTitle);
        Grid.SetColumn(titleRow, 0);
        headerGrid.Children.Add(titleRow);

        _readyPill = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(12, 5),
            VerticalAlignment = VerticalAlignment.Center
        };
        var pillStack = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center
        };
        _readyPillIcon = new PathIcon
        {
            Width = 12,
            Height = 12,
            Data = Geometry.Parse("M21,7L9,19L3.5,13.5L4.91,12.09L9,16.17L19.59,5.59L21,7Z"),
            VerticalAlignment = VerticalAlignment.Center
        };
        pillStack.Children.Add(_readyPillIcon);

        _readyPillText = new TextBlock
        {
            Text = "待命 · 实时防护生效中",
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        pillStack.Children.Add(_readyPillText);
        _readyPill.Child = pillStack;
        Grid.SetColumn(_readyPill, 1);
        headerGrid.Children.Add(_readyPill);

        root.Children.Add(headerGrid);

        // ── Row 1: 4 Safety Guard Cards ──
        var cardsStack = new StackPanel { Spacing = 12 };

        // Card 1: True Peak Limiter
        cardsStack.Children.Add(CreateGuardCard(
            0,
            "峰值削波限制器 (True Peak Limiter)",
            "自动限制: 0.0 dBTP",
            "实时监测超采样后模拟信号真实重构峰值，杜绝 DAC 互调失真与数字破音。",
            "已启用 · 释放 80ms",
            out _limiterStatusText,
            out _limiterSettingText,
            BuildLimiterSecondaryPanel()));

        // Card 2: DC Highpass Filter
        cardsStack.Children.Add(CreateGuardCard(
            1,
            "直流偏置与次声频滤除 (DC Highpass Filter)",
            "截止频率: 5.0 Hz",
            "滤除音频源中直流偏置漂移与超低频次声扰动，保护耳机音圈与音箱低音单元不受直流烧蚀。",
            "硬件防护 · 持续运行",
            out _dcStatusText,
            out _dcSettingText,
            BuildDcHighpassSecondaryPanel()));

        // Card 3: Safe Volume Cap
        cardsStack.Children.Add(CreateGuardCard(
            2,
            "听力安全最大音量软限幅 (Safe Volume Cap)",
            "安全上限: -0.5 dBFS",
            "防止切换高电平音源或耳机校正增益过载导致爆音冲击，呵护双耳听力健康。",
            "全链路约束 · 自动对齐",
            out _capStatusText,
            out _capSettingText,
            BuildSafeVolumeCapSecondaryPanel()));

        // Card 4: Soft Anti-Pop Fade
        cardsStack.Children.Add(CreateGuardCard(
            3,
            "切歌静音平滑淡入 (Soft Anti-Pop Fade)",
            "淡入耗时: 45 ms",
            "歌曲起播、暂停恢复或切歌时自动微淡入过渡，消除直流瞬态 POP 杂音与爆鸣。",
            "平滑引擎 · 已激活",
            out _fadeStatusText,
            out _fadeSettingText,
            BuildAntiPopFadeSecondaryPanel()));

        root.Children.Add(cardsStack);
        Content = root;
    }

    private Border CreateGuardCard(
        int cardIndex,
        string title,
        string initialStatus,
        string desc,
        string initialSetting,
        out TextBlock statusTextOut,
        out TextBlock settingTextOut,
        StackPanel secondaryPanel)
    {
        var card = new Border
        {
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(18, 14)
        };
        _cardBorders.Add(card);

        var cardStack = new StackPanel { Spacing = 0 };

        var headerBtn = new Button
        {
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Cursor = new Cursor(StandardCursorType.Hand)
        };

        var cGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto")
        };

        var textSp = new StackPanel { Spacing = 3 };
        var titleTb = new TextBlock
        {
            Text = title,
            FontSize = 14,
            FontWeight = FontWeight.Bold
        };
        _primaryTexts.Add(titleTb);
        textSp.Children.Add(titleTb);

        statusTextOut = new TextBlock
        {
            Text = initialStatus,
            FontSize = 12,
            FontWeight = FontWeight.SemiBold
        };
        _statusTexts.Add(statusTextOut);
        textSp.Children.Add(statusTextOut);

        var descTb = new TextBlock
        {
            Text = desc,
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap
        };
        _mutedTexts.Add(descTb);
        textSp.Children.Add(descTb);

        Grid.SetColumn(textSp, 0);
        cGrid.Children.Add(textSp);

        settingTextOut = new TextBlock
        {
            Text = initialSetting,
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(14, 0, 0, 0)
        };
        _secondaryTexts.Add(settingTextOut);
        Grid.SetColumn(settingTextOut, 1);
        cGrid.Children.Add(settingTextOut);

        headerBtn.Content = cGrid;
        headerBtn.Click += (_, _) => ToggleCardExpansion(cardIndex);
        cardStack.Children.Add(headerBtn);

        secondaryPanel.IsVisible = false;
        _secondaryPanels.Add(secondaryPanel);
        cardStack.Children.Add(secondaryPanel);

        card.Child = cardStack;
        return card;
    }

    private void ToggleCardExpansion(int index)
    {
        _expandedCardIndex = _expandedCardIndex == index ? -1 : index;
        for (int i = 0; i < _secondaryPanels.Count; i++)
        {
            _secondaryPanels[i].IsVisible = i == _expandedCardIndex;
        }
    }

    private StackPanel BuildLimiterSecondaryPanel()
    {
        var panel = CreateSecondaryContainer();

        var switchesRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
        var lbl = CreateFieldLabel("实时真峰值限幅器开关与自动上限");
        Grid.SetColumn(lbl, 0);
        switchesRow.Children.Add(lbl);

        _limiterAutoSwitch = new ToggleSwitch
        {
            OnContent = "自动上限",
            OffContent = "手动上限",
            Margin = new Thickness(0, 0, 12, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        _limiterAutoSwitch.IsCheckedChanged += (_, _) =>
        {
            if (_suppressUiEvents || _vm == null) return;
            _vm.LimiterAutoCeiling = _limiterAutoSwitch.IsChecked == true;
        };
        Grid.SetColumn(_limiterAutoSwitch, 1);
        switchesRow.Children.Add(_limiterAutoSwitch);

        _limiterEnableSwitch = new ToggleSwitch
        {
            OnContent = "已启用",
            OffContent = "已旁路",
            VerticalAlignment = VerticalAlignment.Center
        };
        _limiterEnableSwitch.IsCheckedChanged += (_, _) =>
        {
            if (_suppressUiEvents || _vm == null) return;
            _vm.TruePeakLimiterEnabled = _limiterEnableSwitch.IsChecked == true;
        };
        Grid.SetColumn(_limiterEnableSwitch, 2);
        switchesRow.Children.Add(_limiterEnableSwitch);
        panel.Children.Add(switchesRow);

        var slidersGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,18,*") };
        var ceilCol = CreateSliderColumn("手动真峰值上限 (dBTP)", -12.0, 0.0, 0.1, out _limiterCeilingSlider, out _limiterCeilingValText);
        _limiterCeilingSlider.ValueChanged += (_, e) =>
        {
            if (_suppressUiEvents || _vm == null) return;
            _vm.LimiterManualCeilingDb = e.NewValue;
        };
        Grid.SetColumn(ceilCol, 0);
        slidersGrid.Children.Add(ceilCol);

        var relCol = CreateSliderColumn("平滑释放时间 (Release ms)", 10.0, 1000.0, 5.0, out _limiterReleaseSlider, out _limiterReleaseValText);
        _limiterReleaseSlider.ValueChanged += (_, e) =>
        {
            if (_suppressUiEvents || _vm == null) return;
            _vm.LimiterReleaseMs = e.NewValue;
        };
        Grid.SetColumn(relCol, 2);
        slidersGrid.Children.Add(relCol);
        panel.Children.Add(slidersGrid);

        _btnOpenFullLimiter = CreateSecondaryActionButton("打开完整真峰值限幅器工作台 →");
        _btnOpenFullLimiter.HorizontalAlignment = HorizontalAlignment.Left;
        _btnOpenFullLimiter.Click += (_, _) => _vm?.SelectModule("limiter");
        panel.Children.Add(_btnOpenFullLimiter);

        return panel;
    }

    private StackPanel BuildDcHighpassSecondaryPanel()
    {
        var panel = CreateSecondaryContainer();

        var topRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var lbl = CreateFieldLabel("启用 1 阶高通直流偏置与次声波滤除");
        Grid.SetColumn(lbl, 0);
        topRow.Children.Add(lbl);

        _dcEnableSwitch = new ToggleSwitch
        {
            OnContent = "已开启",
            OffContent = "已旁路",
            VerticalAlignment = VerticalAlignment.Center
        };
        _dcEnableSwitch.IsCheckedChanged += (_, _) =>
        {
            if (_suppressUiEvents || _vm == null) return;
            _vm.DcHighpassEnabled = _dcEnableSwitch.IsChecked == true;
        };
        Grid.SetColumn(_dcEnableSwitch, 1);
        topRow.Children.Add(_dcEnableSwitch);
        panel.Children.Add(topRow);

        var sliderCol = CreateSliderColumn("高通截止频率 (2.0 ~ 20.0 Hz)", 2.0, 20.0, 0.5, out _dcCutoffSlider, out _dcCutoffValText);
        _dcCutoffSlider.ValueChanged += (_, e) =>
        {
            if (_suppressUiEvents || _vm == null) return;
            _vm.DcHighpassCutoffHz = e.NewValue;
        };
        panel.Children.Add(sliderCol);

        var presetsRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var presetLabel = new TextBlock { Text = "常用截止点:", FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
        _mutedTexts.Add(presetLabel);
        presetsRow.Children.Add(presetLabel);
        foreach (double hz in new[] { 3.0, 5.0, 10.0, 15.0 })
        {
            presetsRow.Children.Add(CreatePresetButton($"{hz:0} Hz", ("dc", hz), () =>
            {
                if (_vm != null) _vm.DcHighpassCutoffHz = hz;
            }));
        }
        panel.Children.Add(presetsRow);

        return panel;
    }

    private StackPanel BuildSafeVolumeCapSecondaryPanel()
    {
        var panel = CreateSecondaryContainer();

        var topRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var lbl = CreateFieldLabel("启用主链末级 NaN/Inf 归零与指数软拐点保护");
        Grid.SetColumn(lbl, 0);
        topRow.Children.Add(lbl);

        _capEnableSwitch = new ToggleSwitch
        {
            OnContent = "防护已开启",
            OffContent = "已关闭",
            VerticalAlignment = VerticalAlignment.Center
        };
        _capEnableSwitch.IsCheckedChanged += (_, _) =>
        {
            if (_suppressUiEvents || _vm == null) return;
            _vm.LimiterEnabled = _capEnableSwitch.IsChecked == true;
        };
        Grid.SetColumn(_capEnableSwitch, 1);
        topRow.Children.Add(_capEnableSwitch);
        panel.Children.Add(topRow);

        var sliderCol = CreateSliderColumn("安全软限幅上限 (-12.0 ~ -0.1 dBFS)", -12.0, -0.1, 0.1, out _capLimitSlider, out _capLimitValText);
        _capLimitSlider.ValueChanged += (_, e) =>
        {
            if (_suppressUiEvents || _vm == null) return;
            _vm.SafeVolumeCapDb = e.NewValue;
        };
        panel.Children.Add(sliderCol);

        var presetsRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var presetLabel = new TextBlock { Text = "安全档位:", FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
        _mutedTexts.Add(presetLabel);
        presetsRow.Children.Add(presetLabel);
        foreach (double db in new[] { -6.0, -3.0, -1.0, -0.5 })
        {
            presetsRow.Children.Add(CreatePresetButton($"{db:0.0} dBFS", ("cap", db), () =>
            {
                if (_vm != null) _vm.SafeVolumeCapDb = db;
            }));
        }
        panel.Children.Add(presetsRow);

        return panel;
    }

    private StackPanel BuildAntiPopFadeSecondaryPanel()
    {
        var panel = CreateSecondaryContainer();

        var topRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var lbl = CreateFieldLabel("启用切歌、起播与重置时的余弦平滑微淡入");
        Grid.SetColumn(lbl, 0);
        topRow.Children.Add(lbl);

        _fadeEnableSwitch = new ToggleSwitch
        {
            OnContent = "已激活",
            OffContent = "已关闭",
            VerticalAlignment = VerticalAlignment.Center
        };
        _fadeEnableSwitch.IsCheckedChanged += (_, _) =>
        {
            if (_suppressUiEvents || _vm == null) return;
            _vm.AntiPopFadeEnabled = _fadeEnableSwitch.IsChecked == true;
        };
        Grid.SetColumn(_fadeEnableSwitch, 1);
        topRow.Children.Add(_fadeEnableSwitch);
        panel.Children.Add(topRow);

        var sliderCol = CreateSliderColumn("淡入耗时 (0 ~ 200 ms)", 0.0, 200.0, 5.0, out _fadeMsSlider, out _fadeMsValText);
        _fadeMsSlider.ValueChanged += (_, e) =>
        {
            if (_suppressUiEvents || _vm == null) return;
            _vm.AntiPopFadeMs = e.NewValue;
        };
        panel.Children.Add(sliderCol);

        var bottomRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var presetsRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        var presetLabel = new TextBlock { Text = "淡入预设:", FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
        _mutedTexts.Add(presetLabel);
        presetsRow.Children.Add(presetLabel);
        foreach (double ms in new[] { 15.0, 45.0, 90.0 })
        {
            presetsRow.Children.Add(CreatePresetButton($"{ms:0} ms", ("fade", ms), () =>
            {
                if (_vm != null) _vm.AntiPopFadeMs = ms;
            }));
        }
        Grid.SetColumn(presetsRow, 0);
        bottomRow.Children.Add(presetsRow);

        _btnSoftResetEngine = CreateSecondaryActionButton("热重启音频引擎");
        _btnSoftResetEngine.Click += async (_, _) =>
        {
            if (_vm != null) await _vm.SoftResetEngineAsync();
        };
        Grid.SetColumn(_btnSoftResetEngine, 1);
        bottomRow.Children.Add(_btnSoftResetEngine);
        panel.Children.Add(bottomRow);

        return panel;
    }

    private StackPanel CreateSecondaryContainer()
    {
        var panel = new StackPanel { Spacing = 10 };
        var div = new Border { Height = 1, Margin = new Thickness(0, 12, 0, 2) };
        _dividerLines.Add(div);
        panel.Children.Add(div);
        return panel;
    }

    private TextBlock CreateFieldLabel(string text)
    {
        var tb = new TextBlock
        {
            Text = text,
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _secondaryTexts.Add(tb);
        return tb;
    }

    private StackPanel CreateSliderColumn(string label, double min, double max, double step, out Slider slider, out TextBlock valText)
    {
        var sp = new StackPanel { Spacing = 4 };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var lbl = new TextBlock
        {
            Text = label,
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center
        };
        _mutedTexts.Add(lbl);
        Grid.SetColumn(lbl, 0);
        row.Children.Add(lbl);

        valText = new TextBlock
        {
            FontSize = 12,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _primaryTexts.Add(valText);
        Grid.SetColumn(valText, 1);
        row.Children.Add(valText);
        sp.Children.Add(row);

        slider = new Slider
        {
            Minimum = min,
            Maximum = max,
            SmallChange = step,
            LargeChange = step * 5,
            TickFrequency = step,
            IsSnapToTickEnabled = true
        };
        sp.Children.Add(slider);
        return sp;
    }

    private Button CreatePresetButton(string text, (string Kind, double Value) tag, Action onClick)
    {
        var btn = new Button
        {
            Content = text,
            Tag = tag,
            FontSize = 11.5,
            FontWeight = FontWeight.SemiBold,
            CornerRadius = new CornerRadius(7),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 4),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        btn.Click += (_, _) => onClick();
        _presetButtons.Add(btn);
        return btn;
    }

    private Button CreateSecondaryActionButton(string text)
    {
        var btn = new Button
        {
            Content = text,
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 6),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        _secondaryActionButtons.Add((btn, () =>
        {
            bool isLight = ThemeService.IsLightTheme;
            btn.Background = Brush.Parse(isLight ? "#FFFFFF" : "#1AFFFFFF");
            btn.BorderBrush = Brush.Parse(isLight ? "#CBD5E1" : "#30FFFFFF");
            btn.Foreground = Brush.Parse(isLight ? "#0F172A" : "#F8FAFC");
        }));
        return btn;
    }

    private void ApplyThemePalette()
    {
        bool isLight = ThemeService.IsLightTheme;

        var cardBg = Brush.Parse(isLight ? "#CCFFFFFF" : "#18FFFFFF");
        var cardBorder = Brush.Parse(isLight ? "#B8CBD5E1" : "#28FFFFFF");
        var divBrush = Brush.Parse(isLight ? "#E2E8F0" : "#22FFFFFF");
        var primaryText = Brush.Parse(isLight ? "#0F172A" : "#F8FAFC");
        var secondaryText = Brush.Parse(isLight ? "#475569" : "#CBD5E1");
        var mutedText = Brush.Parse(isLight ? "#64748B" : "#94A3B8");

        _headerIconCircle.Background = Brush.Parse(isLight ? "#EEF2FF" : "#2D6366F1");
        _headerLockIcon.Foreground = Brush.Parse(isLight ? "#6366F1" : "#A5B4FC");

        foreach (Border b in _cardBorders)
        {
            b.Background = cardBg;
            b.BorderBrush = cardBorder;
        }
        foreach (Border d in _dividerLines)
        {
            d.Background = divBrush;
        }
        foreach (TextBlock tb in _primaryTexts) tb.Foreground = primaryText;
        foreach (TextBlock tb in _secondaryTexts) tb.Foreground = secondaryText;
        foreach (TextBlock tb in _mutedTexts) tb.Foreground = mutedText;
        foreach (var (_, updateStyle) in _secondaryActionButtons) updateStyle();
    }
}
