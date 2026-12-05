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
/// Studio 3-band Multiband Compressor workbench (1:1 port of WinUI 3 DspPage.Multiband),
/// featuring interactive logarithmic crossover regions &amp; draggable frequency dividers,
/// band selector tabs (低频 / 中频 / 高频), quick audition presets, Max GR hero readout,
/// and 3-column (整机 / 当前频段 / 快慢) control strip.
/// </summary>
public sealed class MultibandWorkbenchControl : UserControl
{
    private static readonly string[] BandNames = { "低频", "中频", "高频" };

    private DspViewModel? _vm;
    private int _selectedBand = 1; // Default: 中频 (matching WinUI 3)
    private bool _suppressUiEvents;

    // Theme-tracked UI elements
    private Border _rootSurface = null!;
    private Border _titleBadge = null!;
    private TextBlock _titleIcon = null!;
    private readonly List<TextBlock> _primaryTexts = new();
    private readonly List<TextBlock> _secondaryTexts = new();
    private readonly List<TextBlock> _mutedTexts = new();
    private readonly List<Button> _surfaceButtons = new();

    // Header / Action Bar / Presets
    private Button _powerBtn = null!;
    private TextBlock _powerIcon = null!;
    private TextBlock _powerLabel = null!;
    private Button _resetBtn = null!;
    private Border _bandSwitcherContainer = null!;
    private readonly List<Button> _bandTabButtons = new();

    private TextBlock _maxGrValueText = null!;
    private TextBlock _maxGrUnitText = null!;
    private TextBlock _maxGrSubText = null!;

    private TextBlock _statusDot = null!;
    private TextBlock _statusTitle = null!;
    private TextBlock _statusDetail = null!;

    // Central Hero Crossover Card
    private Border _crossoverCard = null!;
    private MultibandCrossoverCanvas _crossoverCanvas = null!;

    // Bottom Col 0: 整机
    private Slider _sliderLowCross = null!;
    private TextBlock _valLowCross = null!;
    private Slider _sliderHighCross = null!;
    private TextBlock _valHighCross = null!;
    private Slider _sliderMix = null!;
    private TextBlock _valMix = null!;

    // Bottom Col 1: Selected Band Dynamics
    private TextBlock _bandPanelTitle = null!;
    private TextBlock _bandPanelGrText = null!;
    private TextBlock _bandEnableTitle = null!;
    private TextBlock _bandEnableState = null!;
    private ToggleSwitch _bandEnableSwitch = null!;
    private Slider _sliderThreshold = null!;
    private TextBlock _valThreshold = null!;
    private Slider _sliderRatio = null!;
    private TextBlock _valRatio = null!;

    // Bottom Col 2: 快慢
    private TextBlock _speedScopeText = null!;
    private Slider _sliderAttack = null!;
    private TextBlock _valAttack = null!;
    private Slider _sliderRelease = null!;
    private TextBlock _valRelease = null!;

    public MultibandWorkbenchControl()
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
            _vm.MultibandTelemetryTicked -= UpdateTelemetryTick;
            _vm.MultibandStateSynced -= RefreshVisuals;
            _vm.PropertyChanged -= OnVmPropertyChanged;
        }

        _vm = vm;
        if (_vm != null)
        {
            _vm.MultibandTelemetryTicked += UpdateTelemetryTick;
            _vm.MultibandStateSynced += RefreshVisuals;
            _vm.PropertyChanged += OnVmPropertyChanged;
            _selectedBand = Math.Clamp(_vm.SelectedMultibandBandIndex, 0, 2);
        }

        RefreshVisuals();
    }

    public void RefreshVisuals()
    {
        if (_vm != null)
        {
            _selectedBand = Math.Clamp(_vm.SelectedMultibandBandIndex, 0, 2);
        }

        bool enabled = _vm?.MultibandEnabled ?? false;
        double lowHz = _vm?.MultibandLowCrossoverHz ?? 150.0;
        double highHz = _vm?.MultibandHighCrossoverHz ?? 2500.0;
        double mixPct = (_vm?.MultibandMix ?? 1.0) * 100.0;

        _suppressUiEvents = true;
        try
        {
            _sliderLowCross.Value = lowHz;
            _valLowCross.Text = $"{lowHz:F0} Hz";

            _sliderHighCross.Value = highHz;
            _valHighCross.Text = $"{highHz:F0} Hz";

            _sliderMix.Value = mixPct;
            _valMix.Text = $"{mixPct:F0} %";

            LoadSelectedBandControls();
        }
        finally
        {
            _suppressUiEvents = false;
        }

        _crossoverCanvas.UpdateCrossovers(lowHz, highHz);
        _crossoverCanvas.SetSelectedBand(_selectedBand);

        UpdatePowerButtonVisuals(enabled);
        UpdateStatusVisuals(enabled);
        UpdateBandTabVisuals();
        UpdateTelemetryTick();
        ApplyTheme(!ThemeService.IsLightTheme);
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_vm == null) return;
        if (e.PropertyName == nameof(DspViewModel.SelectedMultibandBandIndex))
        {
            SelectBand(_vm.SelectedMultibandBandIndex, pushToVm: false);
        }
        else if (e.PropertyName == nameof(DspViewModel.MultibandEnabled))
        {
            UpdatePowerButtonVisuals(_vm.MultibandEnabled);
            UpdateStatusVisuals(_vm.MultibandEnabled);
        }
        else if (e.PropertyName is nameof(DspViewModel.MultibandLowCrossoverHz)
                 or nameof(DspViewModel.MultibandHighCrossoverHz)
                 or nameof(DspViewModel.MultibandMix))
        {
            if (!_suppressUiEvents)
            {
                RefreshVisuals();
            }
        }
    }

    #region Layout Construction
    private void BuildLayout()
    {
        var stack = new StackPanel
        {
            Spacing = 14,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        stack.Children.Add(BuildTopHeader());
        stack.Children.Add(BuildActionRow());
        stack.Children.Add(BuildAuditionAndHeroRow());
        stack.Children.Add(BuildStatusRow());
        stack.Children.Add(BuildCrossoverHeroCard());
        stack.Children.Add(BuildBottomThreeColumns());

        _rootSurface = new Border
        {
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(20, 18),
            Child = stack
        };

        Content = _rootSurface;
    }

    private Control BuildTopHeader()
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center
        };

        _titleIcon = new TextBlock
        {
            Text = "❖",
            FontSize = 15,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        _titleBadge = new Border
        {
            Width = 32,
            Height = 32,
            CornerRadius = new CornerRadius(16),
            BorderThickness = new Thickness(1),
            Child = _titleIcon
        };
        row.Children.Add(_titleBadge);

        var title = new TextBlock
        {
            Text = "三频段压缩",
            FontSize = 20,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _primaryTexts.Add(title);
        row.Children.Add(title);

        return row;
    }

    private Control BuildActionRow()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };

        var leftRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center
        };

        _powerIcon = new TextBlock { Text = "⏻", FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center };
        _powerLabel = new TextBlock { Text = "多段压缩旁路", FontSize = 12, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        _powerBtn = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children = { _powerIcon, _powerLabel }
            },
            Padding = new Thickness(12, 6),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1)
        };
        _powerBtn.Click += (_, _) =>
        {
            if (_vm == null) return;
            _vm.MultibandEnabled = !_vm.MultibandEnabled;
            UpdatePowerButtonVisuals(_vm.MultibandEnabled);
            UpdateStatusVisuals(_vm.MultibandEnabled);
        };
        leftRow.Children.Add(_powerBtn);

        var resetIcon = new TextBlock { Text = "↺", FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center };
        _mutedTexts.Add(resetIcon);
        var resetLabel = new TextBlock { Text = "恢复默认", FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        _secondaryTexts.Add(resetLabel);
        _resetBtn = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children = { resetIcon, resetLabel }
            },
            Padding = new Thickness(11, 6),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1)
        };
        _resetBtn.Click += (_, _) => _vm?.ApplyMultibandPreset("default");
        _surfaceButtons.Add(_resetBtn);
        leftRow.Children.Add(_resetBtn);

        Grid.SetColumn(leftRow, 0);
        grid.Children.Add(leftRow);

        _bandSwitcherContainer = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(2),
            VerticalAlignment = VerticalAlignment.Center
        };
        var tabRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        _bandTabButtons.Clear();

        for (int i = 0; i < BandNames.Length; i++)
        {
            int bandIdx = i;
            var btn = new Button
            {
                Content = BandNames[i],
                FontSize = 12,
                Padding = new Thickness(14, 5),
                CornerRadius = new CornerRadius(6)
            };
            btn.Click += (_, _) => SelectBand(bandIdx, pushToVm: true);
            _bandTabButtons.Add(btn);
            tabRow.Children.Add(btn);
        }
        _bandSwitcherContainer.Child = tabRow;
        Grid.SetColumn(_bandSwitcherContainer, 1);
        grid.Children.Add(_bandSwitcherContainer);

        return grid;
    }

    private Control BuildAuditionAndHeroRow()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };

        var leftStack = new StackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        var pillsRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center
        };

        var auditionTitle = new TextBlock
        {
            Text = "快捷试听",
            FontSize = 12.5,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _secondaryTexts.Add(auditionTitle);
        pillsRow.Children.Add(auditionTitle);

        pillsRow.Children.Add(BuildPresetButton("轻柔均衡", "gentle"));
        pillsRow.Children.Add(BuildPresetButton("低频收紧", "bass"));
        pillsRow.Children.Add(BuildPresetButton("明显压缩", "strong"));
        leftStack.Children.Add(pillsRow);

        var hintText = new TextBlock
        {
            Text = "听不出变化？试试“明显压缩”，再用上方开关对比原声。点击预设会开启压缩并替换本模块参数。",
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap
        };
        _mutedTexts.Add(hintText);
        leftStack.Children.Add(hintText);

        Grid.SetColumn(leftStack, 0);
        grid.Children.Add(leftStack);

        var rightStack = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        var numRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 3,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        _maxGrValueText = new TextBlock
        {
            Text = "0.0",
            FontSize = 34,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Bottom
        };
        _primaryTexts.Add(_maxGrValueText);

        _maxGrUnitText = new TextBlock
        {
            Text = "dB",
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            Margin = new Thickness(0, 0, 0, 6),
            VerticalAlignment = VerticalAlignment.Bottom
        };
        _mutedTexts.Add(_maxGrUnitText);

        numRow.Children.Add(_maxGrValueText);
        numRow.Children.Add(_maxGrUnitText);
        rightStack.Children.Add(numRow);

        _maxGrSubText = new TextBlock
        {
            Text = "最大增益衰减：当前没有压缩",
            FontSize = 11.5,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        _mutedTexts.Add(_maxGrSubText);
        rightStack.Children.Add(_maxGrSubText);

        Grid.SetColumn(rightStack, 1);
        grid.Children.Add(rightStack);

        return grid;
    }

    private Button BuildPresetButton(string label, string presetId)
    {
        var btn = new Button
        {
            Content = label,
            FontSize = 11.5,
            Padding = new Thickness(11, 4),
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1)
        };
        btn.Click += (_, _) => _vm?.ApplyMultibandPreset(presetId);
        _surfaceButtons.Add(btn);
        return btn;
    }

    private Control BuildStatusRow()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 2, 0, -4) };

        var leftStack = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        var headRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center
        };

        _statusDot = new TextBlock { Text = "●", FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
        _statusTitle = new TextBlock { Text = "已旁路", FontSize = 12.5, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center };
        headRow.Children.Add(_statusDot);
        headRow.Children.Add(_statusTitle);
        leftStack.Children.Add(headRow);

        _statusDetail = new TextBlock
        {
            Text = "三段都直接通过。打开之后，只有超过各自阈值的频段会被压缩。",
            FontSize = 11.5
        };
        _mutedTexts.Add(_statusDetail);
        leftStack.Children.Add(_statusDetail);
        Grid.SetColumn(leftStack, 0);
        grid.Children.Add(leftStack);

        var dragHint = new TextBlock
        {
            Text = "拖动分频线改变分频点，点击频段编辑",
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Bottom
        };
        _mutedTexts.Add(dragHint);
        Grid.SetColumn(dragHint, 1);
        grid.Children.Add(dragHint);

        return grid;
    }

    private Control BuildCrossoverHeroCard()
    {
        _crossoverCanvas = new MultibandCrossoverCanvas
        {
            Height = 148,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        _crossoverCanvas.BandClicked += idx => SelectBand(idx, pushToVm: true);
        _crossoverCanvas.CrossoverDragged += (isLow, hz) =>
        {
            if (_vm == null) return;
            _suppressUiEvents = true;
            try
            {
                if (isLow)
                {
                    _vm.MultibandLowCrossoverHz = hz;
                    _sliderLowCross.Value = _vm.MultibandLowCrossoverHz;
                    _valLowCross.Text = $"{_vm.MultibandLowCrossoverHz:F0} Hz";
                }
                else
                {
                    _vm.MultibandHighCrossoverHz = hz;
                    _sliderHighCross.Value = _vm.MultibandHighCrossoverHz;
                    _valHighCross.Text = $"{_vm.MultibandHighCrossoverHz:F0} Hz";
                }
                _crossoverCanvas.UpdateCrossovers(_vm.MultibandLowCrossoverHz, _vm.MultibandHighCrossoverHz);
            }
            finally
            {
                _suppressUiEvents = false;
            }
        };

        _crossoverCard = new Border
        {
            Height = 150,
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            ClipToBounds = true,
            Child = _crossoverCanvas
        };

        return _crossoverCard;
    }

    private Control BuildBottomThreeColumns()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,24,*,24,*") };

        // Column 0: 整机
        var col0 = new StackPanel { Spacing = 12 };
        var col0Head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var col0Title = new TextBlock { Text = "整机", FontSize = 13.5, FontWeight = FontWeight.Bold };
        var col0Sub = new TextBlock { Text = "分频点把频谱切开", FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
        _primaryTexts.Add(col0Title);
        _mutedTexts.Add(col0Sub);
        Grid.SetColumn(col0Title, 0);
        Grid.SetColumn(col0Sub, 1);
        col0Head.Children.Add(col0Title);
        col0Head.Children.Add(col0Sub);
        col0.Children.Add(col0Head);

        col0.Children.Add(BuildSliderRow("低频分频", 40, 500, 150, 1, " Hz", decimals: 0,
            out _sliderLowCross, out _valLowCross, v =>
            {
                if (_vm == null) return;
                _vm.MultibandLowCrossoverHz = v;
                _crossoverCanvas.UpdateCrossovers(_vm.MultibandLowCrossoverHz, _vm.MultibandHighCrossoverHz);
            }));

        col0.Children.Add(BuildSliderRow("高频分频", 800, 8000, 2500, 10, " Hz", decimals: 0,
            out _sliderHighCross, out _valHighCross, v =>
            {
                if (_vm == null) return;
                _vm.MultibandHighCrossoverHz = v;
                _crossoverCanvas.UpdateCrossovers(_vm.MultibandLowCrossoverHz, _vm.MultibandHighCrossoverHz);
            }));

        col0.Children.Add(BuildSliderRow("湿声", 0, 100, 100, 1, " %", decimals: 0,
            out _sliderMix, out _valMix, v =>
            {
                if (_vm != null) _vm.MultibandMix = v / 100.0;
            }));

        Grid.SetColumn(col0, 0);
        grid.Children.Add(col0);

        // Column 1: Selected Band Dynamics (低频 / 中频 / 高频)
        var col1 = new StackPanel { Spacing = 12 };
        var col1Head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        _bandPanelTitle = new TextBlock { Text = "中频", FontSize = 13.5, FontWeight = FontWeight.Bold };
        _bandPanelGrText = new TextBlock { Text = "0.0 dB", FontSize = 11.5, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        _primaryTexts.Add(_bandPanelTitle);
        _mutedTexts.Add(_bandPanelGrText);
        Grid.SetColumn(_bandPanelTitle, 0);
        Grid.SetColumn(_bandPanelGrText, 1);
        col1Head.Children.Add(_bandPanelTitle);
        col1Head.Children.Add(_bandPanelGrText);
        col1.Children.Add(col1Head);

        var enableGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var enableLabelStack = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
        _bandEnableTitle = new TextBlock { Text = "中频启用", FontSize = 12.5, FontWeight = FontWeight.SemiBold };
        _bandEnableState = new TextBlock { Text = "开", FontSize = 11 };
        _primaryTexts.Add(_bandEnableTitle);
        _mutedTexts.Add(_bandEnableState);
        enableLabelStack.Children.Add(_bandEnableTitle);
        enableLabelStack.Children.Add(_bandEnableState);

        _bandEnableSwitch = new ToggleSwitch
        {
            IsChecked = true,
            OnContent = string.Empty,
            OffContent = string.Empty,
            VerticalAlignment = VerticalAlignment.Center
        };
        _bandEnableSwitch.IsCheckedChanged += (_, _) =>
        {
            if (_suppressUiEvents) return;
            bool on = _bandEnableSwitch.IsChecked == true;
            _bandEnableState.Text = on ? "开" : "关";
            MultibandBandViewModel? band = GetCurrentBandVm();
            if (band != null) band.Enabled = on;
        };
        Grid.SetColumn(enableLabelStack, 0);
        Grid.SetColumn(_bandEnableSwitch, 1);
        enableGrid.Children.Add(enableLabelStack);
        enableGrid.Children.Add(_bandEnableSwitch);
        col1.Children.Add(enableGrid);

        col1.Children.Add(BuildSliderRow("阈值", -60, 0, -18.0, 0.5, " dB", decimals: 1,
            out _sliderThreshold, out _valThreshold, v =>
            {
                MultibandBandViewModel? band = GetCurrentBandVm();
                if (band != null) band.ThresholdDb = v;
            }));

        col1.Children.Add(BuildSliderRow("比率", 1.0, 20.0, 2.0, 0.1, " : 1", decimals: 1,
            out _sliderRatio, out _valRatio, v =>
            {
                MultibandBandViewModel? band = GetCurrentBandVm();
                if (band != null) band.Ratio = v;
            }));

        Grid.SetColumn(col1, 2);
        grid.Children.Add(col1);

        // Column 2: 快慢
        var col2 = new StackPanel { Spacing = 12 };
        var col2Head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var col2Title = new TextBlock { Text = "快慢", FontSize = 13.5, FontWeight = FontWeight.Bold };
        _speedScopeText = new TextBlock { Text = "只作用于中频", FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
        _primaryTexts.Add(col2Title);
        _mutedTexts.Add(_speedScopeText);
        Grid.SetColumn(col2Title, 0);
        Grid.SetColumn(_speedScopeText, 1);
        col2Head.Children.Add(col2Title);
        col2Head.Children.Add(_speedScopeText);
        col2.Children.Add(col2Head);

        col2.Children.Add(BuildSliderRow("启动", 0.1, 100.0, 10.0, 0.1, " ms", decimals: 1,
            out _sliderAttack, out _valAttack, v =>
            {
                MultibandBandViewModel? band = GetCurrentBandVm();
                if (band != null) band.AttackMs = v;
            }));

        col2.Children.Add(BuildSliderRow("释放", 10.0, 1000.0, 120.0, 1.0, " ms", decimals: 0,
            out _sliderRelease, out _valRelease, v =>
            {
                MultibandBandViewModel? band = GetCurrentBandVm();
                if (band != null) band.ReleaseMs = v;
            }));

        Grid.SetColumn(col2, 4);
        grid.Children.Add(col2);

        return grid;
    }

    private Control BuildSliderRow(
        string label,
        double min,
        double max,
        double initial,
        double step,
        string unit,
        int decimals,
        out Slider slider,
        out TextBlock valueTb,
        Action<double> onChanged)
    {
        var sp = new StackPanel { Spacing = 3 };

        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var lbl = new TextBlock { Text = label, FontSize = 12, FontWeight = FontWeight.SemiBold };
        _primaryTexts.Add(lbl);

        string FormatVal(double v) => decimals > 0
            ? $"{v.ToString($"F{decimals}", CultureInfo.InvariantCulture)}{unit}"
            : $"{v:F0}{unit}";

        valueTb = new TextBlock { Text = FormatVal(initial), FontSize = 12, FontWeight = FontWeight.SemiBold };
        _primaryTexts.Add(valueTb);
        TextBlock captureVal = valueTb;

        Grid.SetColumn(lbl, 0);
        Grid.SetColumn(valueTb, 1);
        head.Children.Add(lbl);
        head.Children.Add(valueTb);
        sp.Children.Add(head);

        var sl = new Slider
        {
            Minimum = min,
            Maximum = max,
            TickFrequency = step,
            IsSnapToTickEnabled = true,
            Value = Math.Clamp(initial, min, max),
            Margin = new Thickness(0, -2, 0, 0)
        };
        sl.PropertyChanged += (_, args) =>
        {
            if (_suppressUiEvents) return;
            if (args.Property == RangeBase.ValueProperty)
            {
                captureVal.Text = FormatVal(sl.Value);
                onChanged(sl.Value);
            }
        };

        slider = sl;
        sp.Children.Add(sl);
        return sp;
    }
    #endregion

    #region Band Selection & Live Telemetry
    private MultibandBandViewModel? GetCurrentBandVm()
    {
        if (_vm == null || _selectedBand < 0 || _selectedBand >= _vm.MultibandBands.Count)
        {
            return null;
        }
        return _vm.MultibandBands[_selectedBand];
    }

    private void SelectBand(int bandIdx, bool pushToVm)
    {
        bandIdx = Math.Clamp(bandIdx, 0, 2);
        _selectedBand = bandIdx;
        if (pushToVm && _vm != null && _vm.SelectedMultibandBandIndex != bandIdx)
        {
            _vm.SelectedMultibandBandIndex = bandIdx;
        }

        _suppressUiEvents = true;
        try
        {
            LoadSelectedBandControls();
        }
        finally
        {
            _suppressUiEvents = false;
        }

        _crossoverCanvas.SetSelectedBand(bandIdx);
        UpdateBandTabVisuals();
        UpdateTelemetryTick();
    }

    private void LoadSelectedBandControls()
    {
        string bandName = BandNames[_selectedBand];
        _bandPanelTitle.Text = bandName;
        _bandEnableTitle.Text = $"{bandName}启用";
        _speedScopeText.Text = $"只作用于{bandName}";

        MultibandBandViewModel? band = GetCurrentBandVm();
        bool enabled = band?.Enabled ?? true;
        double thresh = band?.ThresholdDb ?? -18.0;
        double ratio = band?.Ratio ?? 2.0;
        double attack = band?.AttackMs ?? 10.0;
        double release = band?.ReleaseMs ?? 120.0;

        _bandEnableSwitch.IsChecked = enabled;
        _bandEnableState.Text = enabled ? "开" : "关";

        _sliderThreshold.Value = thresh;
        _valThreshold.Text = $"{thresh:F1} dB";

        _sliderRatio.Value = ratio;
        _valRatio.Text = $"{ratio:F1} : 1";

        _sliderAttack.Value = attack;
        _valAttack.Text = $"{attack:F1} ms";

        _sliderRelease.Value = release;
        _valRelease.Text = $"{release:F0} ms";
    }

    private void UpdateTelemetryTick()
    {
        FurinaPlayerMultibandProcessor? mb = _vm?.LiveMultiband;
        if (mb == null)
        {
            _crossoverCanvas.UpdateGr(0f, 0f, 0f);
            return;
        }

        float lowGr = mb.Bands[0].GainReductionDb;
        float midGr = mb.Bands[1].GainReductionDb;
        float highGr = mb.Bands[2].GainReductionDb;
        float maxGr = mb.GainReductionDb;

        _crossoverCanvas.UpdateGr(lowGr, midGr, highGr);

        float selectedGr = _selectedBand switch
        {
            0 => lowGr,
            1 => midGr,
            2 => highGr,
            _ => 0f
        };
        _bandPanelGrText.Text = selectedGr < 0.05f ? "0.0 dB" : $"-{selectedGr:F1} dB";

        if (maxGr < 0.05f)
        {
            _maxGrValueText.Text = "0.0";
            _maxGrSubText.Text = "最大增益衰减：当前没有压缩";
        }
        else
        {
            _maxGrValueText.Text = $"-{maxGr:F1}";
            _maxGrSubText.Text = $"最大增益衰减：-{maxGr:F1} dB";
        }
    }
    #endregion

    #region Theme Helpers
    private void ApplyTheme(bool isDark)
    {
        IBrush primaryText = new SolidColorBrush(isDark ? Color.Parse("#FFF8FAFC") : Color.Parse("#FF0F172A"));
        IBrush secondaryText = new SolidColorBrush(isDark ? Color.Parse("#FFE2E8F0") : Color.Parse("#FF334155"));
        IBrush mutedText = new SolidColorBrush(isDark ? Color.Parse("#FF94A3B8") : Color.Parse("#FF64748B"));

        _rootSurface.Background = new SolidColorBrush(isDark ? Color.FromArgb(145, 13, 21, 36) : Color.FromArgb(165, 255, 255, 255));
        _rootSurface.BorderBrush = new SolidColorBrush(isDark ? Color.FromArgb(46, 255, 255, 255) : Color.FromArgb(135, 203, 213, 225));

        _titleBadge.Background = new SolidColorBrush(isDark ? Color.FromArgb(85, 99, 102, 241) : Color.FromArgb(255, 238, 242, 255));
        _titleBadge.BorderBrush = new SolidColorBrush(isDark ? Color.FromArgb(180, 129, 140, 248) : Color.FromArgb(255, 199, 210, 254));
        _titleIcon.Foreground = new SolidColorBrush(isDark ? Color.FromArgb(255, 199, 210, 254) : Color.FromArgb(255, 79, 70, 229));

        foreach (TextBlock tb in _primaryTexts) tb.Foreground = primaryText;
        foreach (TextBlock tb in _secondaryTexts) tb.Foreground = secondaryText;
        foreach (TextBlock tb in _mutedTexts) tb.Foreground = mutedText;

        IBrush btnBg = new SolidColorBrush(isDark ? Color.FromArgb(170, 18, 28, 46) : Color.FromArgb(225, 255, 255, 255));
        IBrush btnBorder = new SolidColorBrush(isDark ? Color.FromArgb(52, 255, 255, 255) : Color.FromArgb(150, 203, 213, 225));
        foreach (Button btn in _surfaceButtons)
        {
            btn.Background = btnBg;
            btn.BorderBrush = btnBorder;
            btn.Foreground = secondaryText;
        }

        _bandSwitcherContainer.Background = new SolidColorBrush(isDark ? Color.FromArgb(115, 13, 20, 35) : Color.FromArgb(220, 241, 245, 249));
        _bandSwitcherContainer.BorderBrush = new SolidColorBrush(isDark ? Color.FromArgb(52, 255, 255, 255) : Color.FromArgb(145, 203, 213, 225));

        _crossoverCard.Background = new SolidColorBrush(isDark ? Color.FromArgb(175, 16, 25, 42) : Color.FromArgb(230, 255, 255, 255));
        _crossoverCard.BorderBrush = new SolidColorBrush(isDark ? Color.FromArgb(58, 255, 255, 255) : Color.FromArgb(165, 203, 213, 225));
        _crossoverCanvas.SetTheme(isDark);

        UpdatePowerButtonVisuals(_vm?.MultibandEnabled ?? false, isDark);
        UpdateStatusVisuals(_vm?.MultibandEnabled ?? false, isDark);
        UpdateBandTabVisuals(isDark);
    }

    private void UpdatePowerButtonVisuals(bool isEnabled, bool? isDarkOverride = null)
    {
        bool isDark = isDarkOverride ?? !ThemeService.IsLightTheme;
        _powerLabel.Text = isEnabled ? "多段压缩已启用" : "多段压缩旁路";

        if (isEnabled)
        {
            var fg = new SolidColorBrush(isDark ? Color.FromArgb(255, 199, 210, 254) : Color.FromArgb(255, 79, 70, 229));
            _powerBtn.Background = new SolidColorBrush(isDark ? Color.FromArgb(85, 99, 102, 241) : Color.FromArgb(255, 238, 242, 255));
            _powerBtn.BorderBrush = new SolidColorBrush(isDark ? Color.FromArgb(180, 129, 140, 248) : Color.FromArgb(255, 199, 210, 254));
            _powerBtn.Foreground = fg;
            _powerIcon.Foreground = fg;
            _powerLabel.Foreground = fg;
        }
        else
        {
            var fg = new SolidColorBrush(isDark ? Color.FromArgb(255, 226, 232, 240) : Color.FromArgb(255, 51, 65, 85));
            _powerBtn.Background = new SolidColorBrush(isDark ? Color.FromArgb(170, 18, 28, 46) : Color.FromArgb(225, 255, 255, 255));
            _powerBtn.BorderBrush = new SolidColorBrush(isDark ? Color.FromArgb(52, 255, 255, 255) : Color.FromArgb(150, 203, 213, 225));
            _powerBtn.Foreground = fg;
            _powerIcon.Foreground = new SolidColorBrush(isDark ? Color.FromArgb(255, 148, 163, 184) : Color.FromArgb(255, 100, 116, 139));
            _powerLabel.Foreground = fg;
        }
    }

    private void UpdateStatusVisuals(bool isEnabled, bool? isDarkOverride = null)
    {
        bool isDark = isDarkOverride ?? !ThemeService.IsLightTheme;
        _statusDot.Foreground = isEnabled
            ? new SolidColorBrush(isDark ? Color.FromArgb(255, 74, 222, 128) : Color.FromArgb(255, 22, 163, 74))
            : new SolidColorBrush(isDark ? Color.FromArgb(255, 148, 163, 184) : Color.FromArgb(255, 100, 116, 139));

        _statusTitle.Text = isEnabled ? "已启用" : "已旁路";
        _statusTitle.Foreground = new SolidColorBrush(isDark
            ? (isEnabled ? Color.Parse("#FFF8FAFC") : Color.Parse("#FFE2E8F0"))
            : (isEnabled ? Color.Parse("#FF0F172A") : Color.Parse("#FF334155")));

        _statusDetail.Text = isEnabled
            ? "三段压缩正全速运作中。超过各自阈值的频段正被动态规整。"
            : "三段都直接通过。打开之后，只有超过各自阈值的频段会被压缩。";
    }

    private void UpdateBandTabVisuals(bool? isDarkOverride = null)
    {
        bool isDark = isDarkOverride ?? !ThemeService.IsLightTheme;
        for (int i = 0; i < _bandTabButtons.Count; i++)
        {
            Button btn = _bandTabButtons[i];
            if (i == _selectedBand)
            {
                btn.Background = new SolidColorBrush(isDark ? Color.FromArgb(95, 59, 130, 246) : Colors.White);
                btn.BorderBrush = new SolidColorBrush(isDark ? Color.FromArgb(170, 96, 165, 250) : Color.FromArgb(190, 191, 219, 254));
                btn.BorderThickness = new Thickness(1);
                btn.Foreground = new SolidColorBrush(isDark ? Color.FromArgb(255, 224, 242, 254) : Color.FromArgb(255, 59, 130, 246));
                btn.FontWeight = FontWeight.Bold;
            }
            else
            {
                btn.Background = Brushes.Transparent;
                btn.BorderThickness = new Thickness(0);
                btn.Foreground = new SolidColorBrush(isDark ? Color.FromArgb(255, 148, 163, 184) : Color.FromArgb(255, 100, 116, 139));
                btn.FontWeight = FontWeight.Normal;
            }
        }
    }
    #endregion

    #region Custom Crossover Hero Canvas
    private sealed class MultibandCrossoverCanvas : Control
    {
        private double _lowHz = 150.0;
        private double _highHz = 2500.0;
        private int _selectedBand = 1;
        private float _lowGr;
        private float _midGr;
        private float _highGr;
        private bool _isDark;
        private string? _draggingDivider;

        public event Action<int>? BandClicked;
        public event Action<bool, double>? CrossoverDragged;

        public void SetTheme(bool isDark)
        {
            _isDark = isDark;
            InvalidateVisual();
        }

        public void UpdateCrossovers(double lowHz, double highHz)
        {
            _lowHz = lowHz;
            _highHz = highHz;
            InvalidateVisual();
        }

        public void SetSelectedBand(int bandIdx)
        {
            _selectedBand = Math.Clamp(bandIdx, 0, 2);
            InvalidateVisual();
        }

        public void UpdateGr(float lowGr, float midGr, float highGr)
        {
            if (Math.Abs(_lowGr - lowGr) < 0.02f &&
                Math.Abs(_midGr - midGr) < 0.02f &&
                Math.Abs(_highGr - highGr) < 0.02f)
            {
                return;
            }
            _lowGr = lowGr;
            _midGr = midGr;
            _highGr = highGr;
            InvalidateVisual();
        }

        private (double xLow, double xHigh) GetDividerPositions(double w)
        {
            double logRange = Math.Log(20000.0 / 20.0);
            double normLow = Math.Clamp(Math.Log(Math.Max(20.0, _lowHz) / 20.0) / logRange, 0.08, 0.80);
            double normHigh = Math.Clamp(Math.Log(Math.Max(20.0, _highHz) / 20.0) / logRange, normLow + 0.10, 0.92);
            return (w * normLow, w * normHigh);
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            double w = Bounds.Width;
            if (w <= 80) return;

            Point pt = e.GetPosition(this);
            if (_draggingDivider != null)
            {
                double norm = Math.Clamp(pt.X / w, 0.05, 0.95);
                double hz = 20.0 * Math.Pow(20000.0 / 20.0, norm);
                if (_draggingDivider == "low")
                {
                    double clampedLow = Math.Clamp(Math.Round(hz), 40.0, 500.0);
                    CrossoverDragged?.Invoke(true, clampedLow);
                }
                else
                {
                    double clampedHigh = Math.Clamp(Math.Round(hz / 10.0) * 10.0, 800.0, 8000.0);
                    CrossoverDragged?.Invoke(false, clampedHigh);
                }
                e.Handled = true;
                return;
            }

            (double xLow, double xHigh) = GetDividerPositions(w);
            bool nearDivider = pt.Y <= 102 && (Math.Abs(pt.X - xLow) <= 12.0 || Math.Abs(pt.X - xHigh) <= 12.0);
            Cursor = new Cursor(nearDivider ? StandardCursorType.SizeWestEast : StandardCursorType.Hand);
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;

            double w = Bounds.Width;
            if (w <= 80) return;

            Point pt = e.GetPosition(this);
            (double xLow, double xHigh) = GetDividerPositions(w);

            if (Math.Abs(pt.X - xLow) <= 12.0)
            {
                _draggingDivider = "low";
                e.Pointer.Capture(this);
                e.Handled = true;
                return;
            }

            if (Math.Abs(pt.X - xHigh) <= 12.0)
            {
                _draggingDivider = "high";
                e.Pointer.Capture(this);
                e.Handled = true;
                return;
            }

            int clickedBand = pt.X < xLow ? 0 : (pt.X < xHigh ? 1 : 2);
            BandClicked?.Invoke(clickedBand);
            e.Handled = true;
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            if (_draggingDivider != null)
            {
                _draggingDivider = null;
                e.Pointer.Capture(null);
                e.Handled = true;
            }
        }

        public override void Render(DrawingContext context)
        {
            double w = Bounds.Width;
            double h = Bounds.Height;
            if (w <= 80 || h <= 60) return;

            const double regionH = 98.0;
            (double xLow, double xHigh) = GetDividerPositions(w);

            IBrush selectedBg = new SolidColorBrush(_isDark ? Color.FromArgb(100, 99, 102, 241) : Color.FromArgb(205, 224, 231, 255));
            IBrush unselectedBg = new SolidColorBrush(_isDark ? Color.FromArgb(30, 15, 23, 42) : Color.FromArgb(75, 248, 250, 252));

            Rect[] rects =
            {
                new Rect(0, 0, Math.Max(0, xLow), regionH),
                new Rect(xLow, 0, Math.Max(0, xHigh - xLow), regionH),
                new Rect(xHigh, 0, Math.Max(0, w - xHigh), regionH)
            };

            for (int i = 0; i < 3; i++)
            {
                context.DrawRectangle(i == _selectedBand ? selectedBg : unselectedBg, null, rects[i]);
            }

            IBrush primaryText = new SolidColorBrush(_isDark ? Colors.White : Color.FromArgb(255, 15, 23, 42));
            IBrush secondaryText = new SolidColorBrush(_isDark ? Color.FromArgb(255, 226, 232, 240) : Color.FromArgb(255, 51, 65, 85));
            IBrush selectedTitleText = new SolidColorBrush(_isDark ? Colors.White : Color.FromArgb(255, 30, 27, 75));
            IBrush selectedGrText = new SolidColorBrush(_isDark ? Color.FromArgb(255, 224, 231, 255) : Color.FromArgb(255, 67, 56, 202));

            float[] grs = { _lowGr, _midGr, _highGr };
            for (int i = 0; i < 3; i++)
            {
                Rect r = rects[i];
                if (r.Width < 40) continue;

                var titleFt = new FormattedText(
                    BandNames[i],
                    CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight,
                    new Typeface(Typeface.Default.FontFamily, FontStyle.Normal, FontWeight.Bold),
                    22.0,
                    i == _selectedBand ? selectedTitleText : primaryText);

                string grLabel = grs[i] < 0.05f ? "0.0 dB" : $"-{grs[i]:F1} dB";
                var grFt = new FormattedText(
                    grLabel,
                    CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight,
                    new Typeface(Typeface.Default.FontFamily, FontStyle.Normal, FontWeight.Bold),
                    15.5,
                    i == _selectedBand ? selectedGrText : secondaryText);

                double centerX = r.X + r.Width * 0.5;
                double totalTextH = titleFt.Height + 4.0 + grFt.Height;
                double startY = (regionH - totalTextH) * 0.5;

                context.DrawText(titleFt, new Point(centerX - titleFt.Width * 0.5, startY));
                context.DrawText(grFt, new Point(centerX - grFt.Width * 0.5, startY + titleFt.Height + 4.0));
            }

            // Horizontal hairline dividing regions from frequency readout bar
            var sepPen = new Pen(new SolidColorBrush(_isDark ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(60, 148, 163, 184)), 1.0);
            context.DrawLine(sepPen, new Point(0, regionH), new Point(w, regionH));

            // Two vertical crossover dividers
            var dividerPen = new Pen(new SolidColorBrush(_isDark ? Color.FromArgb(255, 129, 140, 248) : Color.FromArgb(255, 99, 102, 241)), 2.0);
            context.DrawLine(dividerPen, new Point(xLow, 0), new Point(xLow, regionH));
            context.DrawLine(dividerPen, new Point(xHigh, 0), new Point(xHigh, regionH));

            // Crossover frequency labels centered beneath dividers
            DrawCenteredHzLabel(context, FormatHz(_lowHz), xLow, regionH, h, w, primaryText);
            DrawCenteredHzLabel(context, FormatHz(_highHz), xHigh, regionH, h, w, primaryText);
        }

        private static void DrawCenteredHzLabel(
            DrawingContext context,
            string text,
            double centerX,
            double regionH,
            double totalH,
            double totalW,
            IBrush brush)
        {
            var ft = new FormattedText(
                text,
                CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                new Typeface(Typeface.Default.FontFamily, FontStyle.Normal, FontWeight.Bold),
                19.5,
                brush);
            double x = Math.Clamp(centerX - ft.Width * 0.5, 10.0, Math.Max(10.0, totalW - ft.Width - 10.0));
            double y = regionH + Math.Max(4.0, (totalH - regionH - ft.Height) * 0.5);
            context.DrawText(ft, new Point(x, y));
        }

        private static string FormatHz(double hz)
        {
            if (hz >= 1000.0)
            {
                double khz = Math.Round(hz / 100.0) / 10.0;
                return $"{khz:F1} kHz";
            }
            return $"{Math.Round(hz)} Hz";
        }
    }
    #endregion
}
