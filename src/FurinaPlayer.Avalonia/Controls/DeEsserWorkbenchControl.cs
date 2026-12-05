using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using FurinaPlayer.Avalonia.Services;
using FurinaPlayer.Avalonia.ViewModels;
using FurinaPlayer.Core.Services;

namespace FurinaPlayer.Avalonia.Controls;

/// <summary>
/// Full studio Dynamic De-Esser workbench (1:1 port of WinUI 3 DspPage.DeEsser),
/// featuring action toolbar (Bypass/Enable, Hold-to-Audition, Reset), live status verdict &amp; large GR readout,
/// draggable Gaussian Detection Band curve, 12-second GR History Trace, 3-column parameter cards,
/// and dual Light (White Acrylic) / Dark (Liquid Glass) theming.
/// </summary>
public sealed class DeEsserWorkbenchControl : UserControl
{
    private DspViewModel? _vm;
    private bool _suppressUiEvents;

    private readonly float[] _grHistory = new float[96];
    private int _grHistoryIndex;
    private float _currentGrDb;

    // Theme tracked collections
    private readonly List<Border> _cardBorders = new();
    private readonly List<Border> _plotBorders = new();
    private readonly List<TextBlock> _primaryTexts = new();
    private readonly List<TextBlock> _secondaryTexts = new();
    private readonly List<TextBlock> _mutedTexts = new();

    // Header & Toolbar
    private Border _titleBadge = null!;
    private Button _powerBtn = null!;
    private TextBlock _powerIconTb = null!;
    private TextBlock _powerTextTb = null!;
    private Button _auditionBtn = null!;
    private TextBlock _auditionIconTb = null!;
    private TextBlock _auditionTextTb = null!;
    private Button _resetBtn = null!;
    private TextBlock _resetIconTb = null!;
    private TextBlock _resetTextTb = null!;

    // Status & GR Readout
    private Ellipse _statusDot = null!;
    private TextBlock _statusTitleTb = null!;
    private TextBlock _statusDetailTb = null!;
    private TextBlock _grReadoutTb = null!;
    private Border _grTrackContainer = null!;
    private Border _grTrackBar = null!;
    private TextBlock _grSubTb = null!;

    // Interactive Detection Band & History Trace
    private TextBlock _bandHeaderSubTb = null!;
    private DeEsserBandCanvas _bandCanvas = null!;
    private TextBlock _historyWindowTb = null!;
    private DeEsserHistoryCanvas _historyCanvas = null!;

    // Sliders & Value Readouts
    private Slider _sliderFreq = null!;
    private TextBlock _valFreq = null!;
    private Slider _sliderQ = null!;
    private TextBlock _valQ = null!;
    private Slider _sliderThresh = null!;
    private TextBlock _valThresh = null!;
    private Slider _sliderRatio = null!;
    private TextBlock _valRatio = null!;
    private Slider _sliderKnee = null!;
    private TextBlock _valKnee = null!;
    private Slider _sliderMaxReduction = null!;
    private TextBlock _valMaxReduction = null!;
    private Slider _sliderMix = null!;
    private TextBlock _valMix = null!;
    private Slider _sliderAttack = null!;
    private TextBlock _valAttack = null!;
    private Slider _sliderRelease = null!;
    private TextBlock _valRelease = null!;

    public DeEsserWorkbenchControl()
    {
        BuildUi();
        ApplyThemePalette();
        UpdateVerdict();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ThemeService.ThemeChanged += OnGlobalThemeChanged;
        ApplyThemePalette();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ThemeService.ThemeChanged -= OnGlobalThemeChanged;
        _vm?.EndDeEsserAudition();
        base.OnDetachedFromVisualTree(e);
    }

    private void OnGlobalThemeChanged(string _)
    {
        Dispatcher.UIThread.Post(ApplyThemePalette);
    }

    private static bool IsDarkTheme =>
        !string.Equals(ThemeService.CurrentThemeMode, ThemeService.WhiteAcrylicMode, StringComparison.OrdinalIgnoreCase);

    public void BindViewModel(DspViewModel? vm)
    {
        if (_vm != null)
        {
            _vm.PropertyChanged -= OnVmPropertyChanged;
            _vm.DeEsserTelemetryTicked -= OnTelemetryTicked;
            _vm.DeEsserStateSynced -= OnStateSynced;
        }

        _vm = vm;
        if (_vm != null)
        {
            _vm.PropertyChanged += OnVmPropertyChanged;
            _vm.DeEsserTelemetryTicked += OnTelemetryTicked;
            _vm.DeEsserStateSynced += OnStateSynced;
            SyncFromViewModel();
        }
    }

    public void RefreshVisuals()
    {
        SyncFromViewModel();
        ApplyThemePalette();
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_vm == null) return;
        if (e.PropertyName is nameof(DspViewModel.DeEsserEnabled)
            or nameof(DspViewModel.DeEsserAuditionBand)
            or nameof(DspViewModel.DeEsserFrequencyHz)
            or nameof(DspViewModel.DeEsserQ)
            or nameof(DspViewModel.DeEsserThresholdDb)
            or nameof(DspViewModel.DeEsserRatio)
            or nameof(DspViewModel.DeEsserKneeDb)
            or nameof(DspViewModel.DeEsserMaxReductionDb)
            or nameof(DspViewModel.DeEsserMix)
            or nameof(DspViewModel.DeEsserAttackMs)
            or nameof(DspViewModel.DeEsserReleaseMs))
        {
            Dispatcher.UIThread.Post(SyncFromViewModel);
        }
    }

    private void OnStateSynced()
    {
        Dispatcher.UIThread.Post(SyncFromViewModel);
    }

    private void OnTelemetryTicked()
    {
        if (_vm == null || !IsVisible) return;
        float gr = (float)_vm.DeEsserGainReductionDb;
        _currentGrDb = gr;
        _grHistory[_grHistoryIndex] = gr;
        _grHistoryIndex = (_grHistoryIndex + 1) % _grHistory.Length;

        Dispatcher.UIThread.Post(() =>
        {
            UpdateTelemetryVisuals(gr);
        });
    }

    private void BuildUi()
    {
        var mainStack = new StackPanel
        {
            Spacing = 14,
            Margin = new Thickness(4, 2, 4, 14)
        };

        // 1. Top Header
        var titleSp = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center
        };
        _titleBadge = new Border
        {
            Width = 34,
            Height = 34,
            CornerRadius = new CornerRadius(17),
            BorderThickness = new Thickness(1),
            Child = new FluentIcon
            {
                Kind = FluentIconKind.VolumeMute,
                IconSize = 16,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        titleSp.Children.Add(_titleBadge);

        var titleTb = new TextBlock
        {
            Text = Loc.T("去齿音"),
            FontSize = 22,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _primaryTexts.Add(titleTb);
        titleSp.Children.Add(titleTb);
        mainStack.Children.Add(titleSp);

        // 2. Action Toolbar
        var toolbarSp = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center
        };

        _powerIconTb = new TextBlock { Text = "\u23FB", FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
        _powerTextTb = new TextBlock { Text = Loc.T("去齿音旁路"), FontSize = 12.5, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center };
        _powerBtn = new Button
        {
            Padding = new Thickness(12, 6, 14, 6),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children = { _powerIconTb, _powerTextTb }
            }
        };
        _powerBtn.Click += (_, _) =>
        {
            if (_vm != null) _vm.DeEsserEnabled = !_vm.DeEsserEnabled;
        };
        toolbarSp.Children.Add(_powerBtn);

        _auditionIconTb = new TextBlock { Text = "\u25CE", FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
        _auditionTextTb = new TextBlock { Text = Loc.T("按住试听齿音频带"), FontSize = 12.5, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center };
        _auditionBtn = new Button
        {
            Padding = new Thickness(12, 6, 14, 6),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children = { _auditionIconTb, _auditionTextTb }
            }
        };
        _auditionBtn.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            if (e.GetCurrentPoint(_auditionBtn).Properties.IsLeftButtonPressed)
            {
                _vm?.BeginDeEsserAudition();
            }
        }, RoutingStrategies.Tunnel);
        _auditionBtn.AddHandler(InputElement.PointerReleasedEvent, (_, _) => _vm?.EndDeEsserAudition(), RoutingStrategies.Tunnel);
        _auditionBtn.PointerExited += (_, _) => _vm?.EndDeEsserAudition();
        _auditionBtn.PointerCaptureLost += (_, _) => _vm?.EndDeEsserAudition();
        _auditionBtn.LostFocus += (_, _) => _vm?.EndDeEsserAudition();
        toolbarSp.Children.Add(_auditionBtn);

        _resetIconTb = new TextBlock { Text = "\u21BA", FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
        _resetTextTb = new TextBlock { Text = Loc.T("恢复默认"), FontSize = 12.5, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center };
        _resetBtn = new Button
        {
            Padding = new Thickness(12, 6, 14, 6),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children = { _resetIconTb, _resetTextTb }
            }
        };
        _resetBtn.Click += (_, _) => _vm?.ResetDeEsser();
        toolbarSp.Children.Add(_resetBtn);
        mainStack.Children.Add(toolbarSp);

        // 3. Status Verdict & Large GR Readout Row
        var statusGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,174"),
            Margin = new Thickness(0, 2, 0, 2)
        };

        var verdictGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            VerticalAlignment = VerticalAlignment.Center
        };
        _statusDot = new Ellipse
        {
            Width = 8,
            Height = 8,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 7, 10, 0)
        };
        Grid.SetColumn(_statusDot, 0);
        verdictGrid.Children.Add(_statusDot);

        var verdictTextSp = new StackPanel { Spacing = 3 };
        _statusTitleTb = new TextBlock
        {
            Text = Loc.T("已旁路"),
            FontSize = 17.5,
            FontWeight = FontWeight.Bold
        };
        _primaryTexts.Add(_statusTitleTb);

        _statusDetailTb = new TextBlock
        {
            Text = Loc.T("齿音会原样通过。打开之后，只有检测带里超出阈值的成分会被衰减。"),
            FontSize = 12.5,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 740
        };
        _mutedTexts.Add(_statusDetailTb);
        verdictTextSp.Children.Add(_statusTitleTb);
        verdictTextSp.Children.Add(_statusDetailTb);
        Grid.SetColumn(verdictTextSp, 1);
        verdictGrid.Children.Add(verdictTextSp);
        Grid.SetColumn(verdictGrid, 0);
        statusGrid.Children.Add(verdictGrid);

        var grSp = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Spacing = 4,
            Width = 170
        };
        var readoutRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 4
        };
        _grReadoutTb = new TextBlock
        {
            Text = "0.0",
            FontSize = 38,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Bottom
        };
        var unitTb = new TextBlock
        {
            Text = "dB",
            FontSize = 13.5,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 6)
        };
        _mutedTexts.Add(unitTb);
        readoutRow.Children.Add(_grReadoutTb);
        readoutRow.Children.Add(unitTb);
        grSp.Children.Add(readoutRow);

        _grTrackBar = new Border
        {
            Height = 4,
            CornerRadius = new CornerRadius(2),
            HorizontalAlignment = HorizontalAlignment.Left,
            Width = 0
        };
        _grTrackContainer = new Border
        {
            Height = 4,
            CornerRadius = new CornerRadius(2),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Child = _grTrackBar
        };
        grSp.Children.Add(_grTrackContainer);

        _grSubTb = new TextBlock
        {
            Text = Loc.T("增益降低  当前没有衰减"),
            FontSize = 11.5,
            FontWeight = FontWeight.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 1, 0, 0)
        };
        _mutedTexts.Add(_grSubTb);
        grSp.Children.Add(_grSubTb);

        Grid.SetColumn(grSp, 1);
        statusGrid.Children.Add(grSp);
        mainStack.Children.Add(statusGrid);

        // 4. Detection Band Card
        var bandCard = CreateCard(new Thickness(16, 12, 16, 14));
        var bandSp = new StackPanel { Spacing = 8 };

        var bandHead = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var bandTitle = new TextBlock { Text = Loc.T("检测带"), FontSize = 13.5, FontWeight = FontWeight.Bold };
        _primaryTexts.Add(bandTitle);
        _bandHeaderSubTb = new TextBlock
        {
            Text = Loc.F("约 {0:F0} Hz 宽 · 拖动曲线改变频率", Math.Round(6500.0 / 4.0)),
            FontSize = 12,
            FontWeight = FontWeight.SemiBold
        };
        _mutedTexts.Add(_bandHeaderSubTb);
        Grid.SetColumn(bandTitle, 0);
        Grid.SetColumn(_bandHeaderSubTb, 1);
        bandHead.Children.Add(bandTitle);
        bandHead.Children.Add(_bandHeaderSubTb);
        bandSp.Children.Add(bandHead);

        _bandCanvas = new DeEsserBandCanvas
        {
            Height = 142,
            Cursor = new Cursor(StandardCursorType.SizeWestEast)
        };
        _bandCanvas.FrequencyDragged += freq =>
        {
            if (_vm != null) _vm.DeEsserFrequencyHz = freq;
        };
        var bandPlotBorder = new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            ClipToBounds = true,
            Child = _bandCanvas
        };
        _plotBorders.Add(bandPlotBorder);
        bandSp.Children.Add(bandPlotBorder);
        bandCard.Child = bandSp;
        mainStack.Children.Add(bandCard);

        // 5. Gain Reduction History Trace Card
        var historyCard = CreateCard(new Thickness(16, 12, 16, 14));
        var historySp = new StackPanel { Spacing = 8 };

        var historyHead = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var historyTitle = new TextBlock { Text = Loc.T("衰减轨迹"), FontSize = 13.5, FontWeight = FontWeight.Bold };
        _primaryTexts.Add(historyTitle);
        _historyWindowTb = new TextBlock
        {
            Text = Loc.T("播放后开始记录"),
            FontSize = 12,
            FontWeight = FontWeight.SemiBold
        };
        _mutedTexts.Add(_historyWindowTb);
        Grid.SetColumn(historyTitle, 0);
        Grid.SetColumn(_historyWindowTb, 1);
        historyHead.Children.Add(historyTitle);
        historyHead.Children.Add(_historyWindowTb);
        historySp.Children.Add(historyHead);

        _historyCanvas = new DeEsserHistoryCanvas { Height = 92 };
        var historyPlotBorder = new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            ClipToBounds = true,
            Child = _historyCanvas
        };
        _plotBorders.Add(historyPlotBorder);
        historySp.Children.Add(historyPlotBorder);
        historyCard.Child = historySp;
        mainStack.Children.Add(historyCard);

        // 6. 3-Column Parameter Cards
        var colsGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*,*")
        };

        // Col 0: 找齿音
        var card0 = CreateCard(new Thickness(16, 14, 16, 14));
        card0.Margin = new Thickness(0, 0, 14, 0);
        var sp0 = new StackPanel { Spacing = 12 };
        sp0.Children.Add(CreateColumnHeader(Loc.T("找齿音"), Loc.T("Q 越大越窄")));
        sp0.Children.Add(CreateSliderRow(Loc.T("频率"), "6500 Hz", 2000.0, 12000.0, 10.0, 6500.0,
            out _sliderFreq, out _valFreq, v => { if (_vm != null) _vm.DeEsserFrequencyHz = v; }, v => $"{v:F0} Hz"));
        sp0.Children.Add(CreateSliderRow("Q", "4.0", 0.5, 10.0, 0.1, 4.0,
            out _sliderQ, out _valQ, v => { if (_vm != null) _vm.DeEsserQ = v; }, v => $"{v:F1}"));
        card0.Child = sp0;
        Grid.SetColumn(card0, 0);
        colsGrid.Children.Add(card0);

        // Col 1: 衰减多少
        var card1 = CreateCard(new Thickness(16, 14, 16, 14));
        card1.Margin = new Thickness(0, 0, 14, 0);
        var sp1 = new StackPanel { Spacing = 11 };
        sp1.Children.Add(CreateColumnHeader(Loc.T("衰减多少"), Loc.T("阈值越低越容易触发")));
        sp1.Children.Add(CreateSliderRow(Loc.T("阈值"), "-20.0 dB", -40.0, 0.0, 0.5, -20.0,
            out _sliderThresh, out _valThresh, v => { if (_vm != null) _vm.DeEsserThresholdDb = v; }, v => $"{v:F1} dB"));
        sp1.Children.Add(CreateSliderRow(Loc.T("比率"), "4.0 :1", 1.0, 20.0, 0.1, 4.0,
            out _sliderRatio, out _valRatio, v => { if (_vm != null) _vm.DeEsserRatio = v; }, v => $"{v:F1} :1"));
        sp1.Children.Add(CreateSliderRow(Loc.T("拐点"), "6.0 dB", 0.0, 12.0, 0.5, 6.0,
            out _sliderKnee, out _valKnee, v => { if (_vm != null) _vm.DeEsserKneeDb = v; }, v => $"{v:F1} dB"));
        sp1.Children.Add(CreateSliderRow(Loc.T("最大衰减"), "24.0 dB", 0.0, 24.0, 0.5, 24.0,
            out _sliderMaxReduction, out _valMaxReduction, v => { if (_vm != null) _vm.DeEsserMaxReductionDb = v; }, v => $"{v:F1} dB"));
        sp1.Children.Add(CreateSliderRow(Loc.T("湿声"), "100 %", 0.0, 100.0, 1.0, 100.0,
            out _sliderMix, out _valMix, v => { if (_vm != null) _vm.DeEsserMix = v / 100.0; }, v => $"{v:F0} %"));
        card1.Child = sp1;
        Grid.SetColumn(card1, 1);
        colsGrid.Children.Add(card1);

        // Col 2: 快慢
        var card2 = CreateCard(new Thickness(16, 14, 16, 14));
        var sp2 = new StackPanel { Spacing = 12 };
        sp2.Children.Add(CreateColumnHeader(Loc.T("快慢"), Loc.T("齿音很短")));
        sp2.Children.Add(CreateSliderRow(Loc.T("启动"), "1.0 ms", 0.1, 20.0, 0.1, 1.0,
            out _sliderAttack, out _valAttack, v => { if (_vm != null) _vm.DeEsserAttackMs = v; }, v => $"{v:F1} ms"));
        sp2.Children.Add(CreateSliderRow(Loc.T("释放"), "40 ms", 5.0, 200.0, 1.0, 40.0,
            out _sliderRelease, out _valRelease, v => { if (_vm != null) _vm.DeEsserReleaseMs = v; }, v => $"{v:F0} ms"));
        card2.Child = sp2;
        Grid.SetColumn(card2, 2);
        colsGrid.Children.Add(card2);

        mainStack.Children.Add(colsGrid);

        // 7. Bottom Hint Note
        var noteTb = new TextBlock
        {
            Text = Loc.T("增益降低离开 0，就说明这一级正在压齿音；一直是 0，说明检测带还没超过阈值，不是没接上。按住试听只听这一段，松手恢复。"),
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(4, 0, 4, 0)
        };
        _mutedTexts.Add(noteTb);
        mainStack.Children.Add(noteTb);

        Content = mainStack;
    }

    private void SyncFromViewModel()
    {
        if (_vm == null) return;
        _suppressUiEvents = true;
        try
        {
            _sliderFreq.Value = _vm.DeEsserFrequencyHz;
            _valFreq.Text = $"{_vm.DeEsserFrequencyHz:F0} Hz";

            _sliderQ.Value = _vm.DeEsserQ;
            _valQ.Text = $"{_vm.DeEsserQ:F1}";

            _sliderThresh.Value = _vm.DeEsserThresholdDb;
            _valThresh.Text = $"{_vm.DeEsserThresholdDb:F1} dB";

            _sliderRatio.Value = _vm.DeEsserRatio;
            _valRatio.Text = $"{_vm.DeEsserRatio:F1} :1";

            _sliderKnee.Value = _vm.DeEsserKneeDb;
            _valKnee.Text = $"{_vm.DeEsserKneeDb:F1} dB";

            _sliderMaxReduction.Value = _vm.DeEsserMaxReductionDb;
            _valMaxReduction.Text = $"{_vm.DeEsserMaxReductionDb:F1} dB";

            double mixPct = Math.Round(_vm.DeEsserMix * 100.0);
            _sliderMix.Value = mixPct;
            _valMix.Text = $"{mixPct:F0} %";

            _sliderAttack.Value = _vm.DeEsserAttackMs;
            _valAttack.Text = $"{_vm.DeEsserAttackMs:F1} ms";

            _sliderRelease.Value = _vm.DeEsserReleaseMs;
            _valRelease.Text = $"{_vm.DeEsserReleaseMs:F0} ms";

            double bw = Math.Round(_vm.DeEsserFrequencyHz / Math.Max(0.5, _vm.DeEsserQ));
            _bandHeaderSubTb.Text = Loc.F("约 {0:F0} Hz 宽 · 拖动曲线改变频率", bw);

            _bandCanvas.SetState(_vm.DeEsserFrequencyHz, _vm.DeEsserQ, _currentGrDb);
        }
        finally
        {
            _suppressUiEvents = false;
        }

        UpdateToolbarButtonVisuals();
        UpdateVerdict();
    }

    private void UpdateTelemetryVisuals(float grDb)
    {
        bool isDark = IsDarkTheme;
        _grReadoutTb.Text = grDb > 0.05f ? $"{grDb:F1}" : "0.0";
        _grReadoutTb.Foreground = grDb >= 0.2f
            ? new SolidColorBrush(isDark ? Color.FromRgb(165, 180, 252) : Color.FromRgb(99, 102, 241))
            : new SolidColorBrush(isDark ? Colors.White : Color.FromRgb(15, 23, 42));

        double trackW = _grTrackContainer.Bounds.Width > 20 ? _grTrackContainer.Bounds.Width : 170.0;
        _grTrackBar.Width = Math.Clamp(grDb / 12.0, 0.0, 1.0) * trackW;
        _grSubTb.Text = grDb >= 0.2f
            ? Loc.F("增益降低  -{0:F1} dB", grDb)
            : Loc.T("增益降低  当前没有衰减");

        _bandCanvas.SetState(_vm?.DeEsserFrequencyHz ?? 6500.0, _vm?.DeEsserQ ?? 4.0, grDb);
        _historyCanvas.SetHistory(_grHistory, _grHistoryIndex);

        bool isPlaying = _vm?.IsAudioPlaying == true;
        _historyWindowTb.Text = (grDb > 0.05f || isPlaying) ? Loc.T("约 12 秒窗口") : Loc.T("播放后开始记录");
        UpdateVerdict();
    }

    private void UpdateVerdict()
    {
        bool isDark = IsDarkTheme;
        bool audition = _vm?.DeEsserAuditionBand == true;
        bool enabled = _vm?.DeEsserEnabled == true;
        double mix = _vm?.DeEsserMix ?? 1.0;
        double thresh = _vm?.DeEsserThresholdDb ?? -20.0;
        bool isPlaying = _vm?.IsAudioPlaying == true;

        string title;
        string detail;
        Color dotColor;

        if (audition)
        {
            title = Loc.T("正在只听齿音带");
            detail = Loc.T("用来确认频率有没有对准齿音。松开按钮恢复整段声音，试听不会写入存档。");
            dotColor = isDark ? Color.FromRgb(129, 140, 248) : Color.FromRgb(99, 102, 241);
        }
        else if (!enabled)
        {
            title = Loc.T("已旁路");
            detail = Loc.T("齿音会原样通过。打开之后，只有检测带里超出阈值的成分会被衰减。");
            dotColor = Color.FromRgb(148, 163, 184);
        }
        else if (mix <= 0.001)
        {
            title = Loc.T("湿声是 0%");
            detail = Loc.T("模块开着，但处理结果没有混进输出，听起来和旁路一样。把湿声拉高才会起作用。");
            dotColor = Color.FromRgb(245, 158, 11);
        }
        else if (!isPlaying)
        {
            title = Loc.T("已接入，等待播放开始");
            detail = Loc.T("模块已经在链路里。开始播放后，超过阈值时右边的增益降低会离开 0。");
            dotColor = isDark ? Color.FromRgb(96, 165, 250) : Color.FromRgb(59, 130, 246);
        }
        else if (_currentGrDb >= 0.2f)
        {
            title = Loc.T("正在衰减齿音");
            detail = Loc.T("检测带里超出阈值的成分正在被压下去，其余频段保持原样。");
            dotColor = isDark ? Color.FromRgb(52, 211, 153) : Color.FromRgb(16, 185, 129);
        }
        else
        {
            title = Loc.T("已接入，还没触发");
            detail = Loc.F("播放中，检测带还没超过 {0:F1} dB，所以增益降低停在 0。齿音还在的话，把频率对准齿音，或把阈值再调低。", thresh);
            dotColor = isDark ? Color.FromRgb(129, 140, 248) : Color.FromRgb(99, 102, 241);
        }

        _statusTitleTb.Text = title;
        _statusDetailTb.Text = detail;
        _statusDot.Fill = new SolidColorBrush(dotColor);
    }

    private void ApplyThemePalette()
    {
        bool isDark = IsDarkTheme;
        var primaryFg = new SolidColorBrush(isDark ? Colors.White : Color.FromRgb(15, 23, 42));
        var secondaryFg = new SolidColorBrush(isDark ? Color.FromRgb(226, 232, 240) : Color.FromRgb(51, 65, 85));
        var mutedFg = new SolidColorBrush(isDark ? Color.FromRgb(148, 163, 184) : Color.FromRgb(100, 116, 139));
        var cardBg = new SolidColorBrush(isDark ? Color.FromArgb(148, 30, 41, 59) : Color.FromArgb(182, 255, 255, 255));
        var cardBorder = new SolidColorBrush(isDark ? Color.FromArgb(68, 255, 255, 255) : Color.FromArgb(42, 15, 23, 42));
        var plotBg = new SolidColorBrush(isDark ? Color.FromArgb(130, 15, 23, 42) : Color.FromArgb(225, 248, 250, 252));

        _titleBadge.Background = new SolidColorBrush(isDark ? Color.FromArgb(85, 99, 102, 241) : Color.FromRgb(238, 242, 255));
        _titleBadge.BorderBrush = new SolidColorBrush(isDark ? Color.FromArgb(165, 129, 140, 248) : Color.FromRgb(199, 210, 254));

        foreach (var card in _cardBorders)
        {
            card.Background = cardBg;
            card.BorderBrush = cardBorder;
        }
        foreach (var plot in _plotBorders)
        {
            plot.Background = plotBg;
            plot.BorderBrush = cardBorder;
        }
        foreach (var tb in _primaryTexts) tb.Foreground = primaryFg;
        foreach (var tb in _secondaryTexts) tb.Foreground = secondaryFg;
        foreach (var tb in _mutedTexts) tb.Foreground = mutedFg;

        _grReadoutTb.Foreground = _currentGrDb >= 0.2f
            ? new SolidColorBrush(isDark ? Color.FromRgb(165, 180, 252) : Color.FromRgb(99, 102, 241))
            : primaryFg;
        _grTrackContainer.Background = new SolidColorBrush(isDark ? Color.FromArgb(70, 255, 255, 255) : Color.FromRgb(226, 232, 240));
        _grTrackBar.Background = new SolidColorBrush(isDark ? Color.FromRgb(129, 140, 248) : Color.FromRgb(99, 102, 241));

        _bandCanvas.SetDarkTheme(isDark);
        _historyCanvas.SetDarkTheme(isDark);
        UpdateToolbarButtonVisuals();
        UpdateVerdict();
    }

    private void UpdateToolbarButtonVisuals()
    {
        bool isDark = IsDarkTheme;
        bool enabled = _vm?.DeEsserEnabled == true;
        bool audition = _vm?.DeEsserAuditionBand == true;

        var neutralBg = new SolidColorBrush(isDark ? Color.FromArgb(135, 30, 41, 59) : Color.FromArgb(205, 255, 255, 255));
        var neutralBorder = new SolidColorBrush(isDark ? Color.FromArgb(72, 255, 255, 255) : Color.FromArgb(42, 15, 23, 42));
        var neutralFg = new SolidColorBrush(isDark ? Color.FromRgb(226, 232, 240) : Color.FromRgb(51, 65, 85));

        if (enabled)
        {
            _powerTextTb.Text = Loc.T("去齿音开启");
            var activeFg = new SolidColorBrush(isDark ? Color.FromRgb(199, 210, 254) : Color.FromRgb(79, 70, 229));
            _powerBtn.Background = new SolidColorBrush(isDark ? Color.FromArgb(85, 99, 102, 241) : Color.FromRgb(238, 242, 255));
            _powerBtn.BorderBrush = new SolidColorBrush(isDark ? Color.FromArgb(180, 129, 140, 248) : Color.FromRgb(199, 210, 254));
            _powerIconTb.Foreground = activeFg;
            _powerTextTb.Foreground = activeFg;
        }
        else
        {
            _powerTextTb.Text = Loc.T("去齿音旁路");
            _powerBtn.Background = neutralBg;
            _powerBtn.BorderBrush = neutralBorder;
            _powerIconTb.Foreground = neutralFg;
            _powerTextTb.Foreground = neutralFg;
        }

        if (audition)
        {
            _auditionBtn.Background = new SolidColorBrush(Color.FromRgb(99, 102, 241));
            _auditionBtn.BorderBrush = new SolidColorBrush(Color.FromRgb(129, 140, 248));
            _auditionIconTb.Foreground = Brushes.White;
            _auditionTextTb.Foreground = Brushes.White;
        }
        else
        {
            _auditionBtn.Background = neutralBg;
            _auditionBtn.BorderBrush = neutralBorder;
            _auditionIconTb.Foreground = neutralFg;
            _auditionTextTb.Foreground = neutralFg;
        }

        _resetBtn.Background = neutralBg;
        _resetBtn.BorderBrush = neutralBorder;
        _resetIconTb.Foreground = neutralFg;
        _resetTextTb.Foreground = neutralFg;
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

    private Grid CreateColumnHeader(string title, string hint)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var t = new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeight.Bold };
        _primaryTexts.Add(t);
        var h = new TextBlock { Text = hint, FontSize = 11.5, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        _mutedTexts.Add(h);
        Grid.SetColumn(t, 0);
        Grid.SetColumn(h, 1);
        g.Children.Add(t);
        g.Children.Add(h);
        return g;
    }

    private StackPanel CreateSliderRow(
        string label,
        string initialText,
        double min,
        double max,
        double step,
        double initialValue,
        out Slider slider,
        out TextBlock valTb,
        Action<double> onChanged,
        Func<double, string> format)
    {
        var sp = new StackPanel { Spacing = 4 };
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var lbl = new TextBlock { Text = label, FontSize = 12.5, FontWeight = FontWeight.SemiBold };
        _secondaryTexts.Add(lbl);
        valTb = new TextBlock { Text = initialText, FontSize = 12.5, FontWeight = FontWeight.Bold };
        _primaryTexts.Add(valTb);
        Grid.SetColumn(lbl, 0);
        Grid.SetColumn(valTb, 1);
        head.Children.Add(lbl);
        head.Children.Add(valTb);
        sp.Children.Add(head);

        var capturedValTb = valTb;
        slider = new Slider
        {
            Minimum = min,
            Maximum = max,
            TickFrequency = step,
            IsSnapToTickEnabled = true,
            Value = initialValue
        };
        slider.ValueChanged += (_, e) =>
        {
            if (_suppressUiEvents) return;
            capturedValTb.Text = format(e.NewValue);
            onChanged(e.NewValue);
        };
        sp.Children.Add(slider);
        return sp;
    }

    // ============================================================
    // CANVAS 1: INTERACTIVE GAUSSIAN DETECTION BAND
    // ============================================================

    private sealed class DeEsserBandCanvas : Control
    {
        private const double MinHz = 2000.0;
        private const double MaxHz = 12000.0;

        private double _freqHz = 6500.0;
        private double _q = 4.0;
        private float _grDb;
        private bool _isDark;
        private bool _dragging;

        public event Action<double>? FrequencyDragged;

        public DeEsserBandCanvas()
        {
            PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
                _dragging = true;
                e.Pointer.Capture(this);
                UpdateFreq(e.GetPosition(this).X);
                e.Handled = true;
            };
            PointerMoved += (_, e) =>
            {
                if (!_dragging) return;
                UpdateFreq(e.GetPosition(this).X);
                e.Handled = true;
            };
            PointerReleased += (_, e) =>
            {
                if (!_dragging) return;
                _dragging = false;
                e.Pointer.Capture(null);
                e.Handled = true;
            };
        }

        public void SetDarkTheme(bool isDark)
        {
            if (_isDark == isDark) return;
            _isDark = isDark;
            InvalidateVisual();
        }

        public void SetState(double freqHz, double q, float grDb)
        {
            _freqHz = Math.Clamp(freqHz, MinHz, MaxHz);
            _q = Math.Clamp(q, 0.5, 10.0);
            _grDb = grDb;
            InvalidateVisual();
        }

        private void UpdateFreq(double x)
        {
            double w = Bounds.Width;
            if (w <= 40) return;
            double padL = 22.0;
            double span = Math.Max(1.0, w - 44.0);
            double norm = Math.Clamp((x - padL) / span, 0.0, 1.0);
            double logSpan = Math.Log(MaxHz) - Math.Log(MinHz);
            double hz = Math.Exp(Math.Log(MinHz) + norm * logSpan);
            double rounded = Math.Clamp(Math.Round(hz / 10.0) * 10.0, MinHz, MaxHz);
            if (Math.Abs(rounded - _freqHz) >= 1.0)
            {
                _freqHz = rounded;
                InvalidateVisual();
                FrequencyDragged?.Invoke(rounded);
            }
        }

        public override void Render(DrawingContext context)
        {
            base.Render(context);
            double w = Bounds.Width;
            double h = Bounds.Height;
            if (w <= 40 || h <= 40) return;

            bool isDark = _isDark;
            double padL = 22.0;
            double padR = 22.0;
            double span = Math.Max(1.0, w - padL - padR);
            double baseY = h - 24.0;
            double topY = 20.0;
            double heightSpan = Math.Max(20.0, baseY - topY);
            double logSpan = Math.Log(MaxHz) - Math.Log(MinHz);

            double XForHz(double hz) => padL + ((Math.Log(Math.Clamp(hz, MinHz, MaxHz)) - Math.Log(MinHz)) / logSpan) * span;

            var gridPen = new Pen(new SolidColorBrush(Color.FromArgb(isDark ? (byte)48 : (byte)55, 148, 163, 184)), 1.0);
            var basePen = new Pen(new SolidColorBrush(Color.FromArgb(isDark ? (byte)110 : (byte)95, 148, 163, 184)), 1.0);
            var tickBrush = new SolidColorBrush(isDark ? Color.FromRgb(148, 163, 184) : Color.FromRgb(100, 116, 139));
            var accentColor = isDark ? Color.FromRgb(129, 140, 248) : Color.FromRgb(99, 102, 241);

            double[] ticks = { 2000, 4000, 8000, 12000 };
            foreach (double tk in ticks)
            {
                double x = XForHz(tk);
                context.DrawLine(gridPen, new Point(x, topY), new Point(x, baseY));
                var ft = new FormattedText(
                    $"{Math.Round(tk / 1000.0):F0}k",
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    Typeface.Default,
                    10.5,
                    tickBrush);
                double tx = tk switch
                {
                    2000 => x,
                    12000 => x - ft.Width,
                    _ => x - ft.Width * 0.5
                };
                context.DrawText(ft, new Point(tx, baseY + 5));
            }
            context.DrawLine(basePen, new Point(padL, baseY), new Point(padL + span, baseY));

            double sigma = _freqHz / Math.Max(_q, 0.5) / 2.355;
            double grNorm = Math.Clamp(_grDb / 12.0, 0.0, 1.0);

            const int ptCount = 96;
            var curvePts = new Point[ptCount];
            var cutPts = new Point[ptCount];

            for (int k = 0; k < ptCount; k++)
            {
                double norm = (double)k / (ptCount - 1);
                double hz = Math.Exp(Math.Log(MinHz) + norm * logSpan);
                double diff = (hz - _freqHz) / sigma;
                double g = Math.Exp(-0.5 * diff * diff);
                double y = baseY - g * heightSpan;
                double cutY = y + (baseY - y) * grNorm;
                double x = padL + norm * span;
                curvePts[k] = new Point(x, y);
                cutPts[k] = new Point(x, cutY);
            }

            var areaGeom = new StreamGeometry();
            using (var ctx = areaGeom.Open())
            {
                ctx.BeginFigure(new Point(padL, baseY), isFilled: true);
                for (int i = 0; i < ptCount; i++) ctx.LineTo(curvePts[i]);
                ctx.LineTo(new Point(padL + span, baseY));
                ctx.EndFigure(true);
            }
            context.DrawGeometry(new SolidColorBrush(Color.FromArgb(isDark ? (byte)52 : (byte)38, 99, 102, 241)), null, areaGeom);

            if (grNorm > 0.01)
            {
                var cutGeom = new StreamGeometry();
                using (var ctx = cutGeom.Open())
                {
                    ctx.BeginFigure(curvePts[0], isFilled: true);
                    for (int i = 1; i < ptCount; i++) ctx.LineTo(curvePts[i]);
                    for (int i = ptCount - 1; i >= 0; i--) ctx.LineTo(cutPts[i]);
                    ctx.EndFigure(true);
                }
                context.DrawGeometry(new SolidColorBrush(Color.FromArgb(isDark ? (byte)115 : (byte)95, 99, 102, 241)), null, cutGeom);
            }

            var lineGeom = new StreamGeometry();
            using (var ctx = lineGeom.Open())
            {
                ctx.BeginFigure(curvePts[0], isFilled: false);
                for (int i = 1; i < ptCount; i++) ctx.LineTo(curvePts[i]);
                ctx.EndFigure(false);
            }
            context.DrawGeometry(null, new Pen(new SolidColorBrush(accentColor), 2.0, lineCap: PenLineCap.Round), lineGeom);

            double cx = XForHz(_freqHz);
            var dashedPen = new Pen(new SolidColorBrush(accentColor), 1.0, new DashStyle(new[] { 3.0, 3.0 }, 0));
            context.DrawLine(dashedPen, new Point(cx, topY), new Point(cx, baseY));

            string freqText = _freqHz >= 1000.0
                ? $"{Math.Round(_freqHz / 10.0) / 100.0:0.0#} kHz"
                : $"{_freqHz:F0} Hz";
            var peakFt = new FormattedText(
                freqText,
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Bold),
                11.5,
                new SolidColorBrush(isDark ? Colors.White : Color.FromRgb(15, 23, 42)));
            double labelX = Math.Clamp(cx - peakFt.Width * 0.5, padL, padL + span - peakFt.Width);
            context.DrawText(peakFt, new Point(labelX, 3));
        }
    }

    // ============================================================
    // CANVAS 2: 12-SECOND GR HISTORY TRACE
    // ============================================================

    private sealed class DeEsserHistoryCanvas : Control
    {
        private readonly float[] _buffer = new float[96];
        private int _headIndex;
        private bool _isDark;

        public void SetDarkTheme(bool isDark)
        {
            if (_isDark == isDark) return;
            _isDark = isDark;
            InvalidateVisual();
        }

        public void SetHistory(float[] history, int headIndex)
        {
            Array.Copy(history, _buffer, Math.Min(history.Length, _buffer.Length));
            _headIndex = headIndex;
            InvalidateVisual();
        }

        public override void Render(DrawingContext context)
        {
            base.Render(context);
            double w = Bounds.Width;
            double h = Bounds.Height;
            if (w <= 40 || h <= 30) return;

            bool isDark = _isDark;
            double padL = 30.0;
            double padR = 10.0;
            double padTop = 10.0;
            double baseY = h - 10.0;
            double plotH = Math.Max(10.0, baseY - padTop);

            var gridPen = new Pen(new SolidColorBrush(Color.FromArgb(isDark ? (byte)46 : (byte)45, 148, 163, 184)), 1.0);
            var tickBrush = new SolidColorBrush(isDark ? Color.FromRgb(148, 163, 184) : Color.FromRgb(100, 116, 139));
            var accentColor = isDark ? Color.FromRgb(129, 140, 248) : Color.FromRgb(99, 102, 241);

            double[] ticks = { 0, 12, 24 };
            foreach (double t in ticks)
            {
                double y = baseY - (t / 24.0) * plotH;
                context.DrawLine(gridPen, new Point(padL, y), new Point(w - padR, y));
                var ft = new FormattedText(
                    t == 0 ? "0" : $"-{t:F0}",
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    Typeface.Default,
                    9.5,
                    tickBrush);
                context.DrawText(ft, new Point(6, y - ft.Height * 0.5));
            }

            int n = _buffer.Length;
            var pts = new Point[n];
            double span = Math.Max(1.0, w - padL - padR);
            for (int i = 0; i < n; i++)
            {
                int idx = (_headIndex + i) % n;
                double norm = Math.Clamp(_buffer[idx] / 24.0, 0.0, 1.0);
                pts[i] = new Point(padL + (double)i / (n - 1) * span, baseY - norm * plotH);
            }

            var areaGeom = new StreamGeometry();
            using (var ctx = areaGeom.Open())
            {
                ctx.BeginFigure(new Point(padL, baseY), isFilled: true);
                for (int i = 0; i < n; i++) ctx.LineTo(pts[i]);
                ctx.LineTo(new Point(padL + span, baseY));
                ctx.EndFigure(true);
            }
            context.DrawGeometry(new SolidColorBrush(Color.FromArgb(isDark ? (byte)44 : (byte)32, 99, 102, 241)), null, areaGeom);

            var lineGeom = new StreamGeometry();
            using (var ctx = lineGeom.Open())
            {
                ctx.BeginFigure(pts[0], isFilled: false);
                for (int i = 1; i < n; i++) ctx.LineTo(pts[i]);
                ctx.EndFigure(false);
            }
            context.DrawGeometry(null, new Pen(new SolidColorBrush(accentColor), 1.8, lineCap: PenLineCap.Round), lineGeom);
        }
    }
}
