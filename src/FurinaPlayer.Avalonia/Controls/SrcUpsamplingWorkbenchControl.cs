using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using FurinaPlayer.Audio.Dsp;
using FurinaPlayer.Avalonia.Services;
using FurinaPlayer.Avalonia.ViewModels;
using FurinaPlayer.Core.Services;

namespace FurinaPlayer.Avalonia.Controls;

/// <summary>
/// Real-time 2048-point FFT magnitude (0 to -160 dB) and time-domain impulse response plotter
/// for FurinaPlayer SRC / Upsampling FIR kernels.
/// </summary>
public sealed class SrcFilterChartCanvas : Control
{
    private FurinaSrcFilterAnalysis? _analysis;
    private FurinaSrcPhaseType _phase = FurinaSrcPhaseType.Linear;
    private int _sourceRate = 44100;
    private bool _showImpulse;

    public SrcFilterChartCanvas()
    {
        ClipToBounds = true;
    }

    public void UpdateAnalysis(FurinaSrcFilterAnalysis analysis, FurinaSrcPhaseType phase, int sourceRate, bool showImpulse)
    {
        _analysis = analysis;
        _phase = phase;
        _sourceRate = Math.Max(8000, sourceRate);
        _showImpulse = showImpulse;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        double w = Bounds.Width;
        double h = Bounds.Height;
        if (w < 120 || h < 80) return;

        bool isLight = string.Equals(ThemeService.CurrentThemeMode, ThemeService.WhiteAcrylicMode, StringComparison.OrdinalIgnoreCase);

        IBrush gridBrush = Brush.Parse(isLight ? "#64CBD5E1" : "#29FFFFFF");
        IBrush zeroDashBrush = Brush.Parse(isLight ? "#A094A3B8" : "#6694A3B8");
        IBrush labelBrush = Brush.Parse(isLight ? "#64748B" : "#94A3B8");
        IBrush accentBlue = Brush.Parse(isLight ? "#2563EB" : "#60A5FA");
        IBrush accentBlueFill = Brush.Parse(isLight ? "#1F2563EB" : "#2660A5FA");
        IBrush accentGreen = Brush.Parse(isLight ? "#10B981" : "#34D399");
        IBrush accentGreenFill = Brush.Parse(isLight ? "#1F10B981" : "#2634D399");
        IBrush nyqLineBrush = Brush.Parse(isLight ? "#A510B981" : "#AA34D399");

        var gridPen = new Pen(gridBrush, 1.0);
        var monoTypeface = new Typeface("Consolas, Segoe UI");

        const double xLeft = 48.0;
        double xRight = Math.Max(xLeft + 80.0, w - 18.0);
        const double yTop = 18.0;
        double yBottom = Math.Max(yTop + 60.0, h - 24.0);
        double chartW = xRight - xLeft;
        double chartH = yBottom - yTop;

        for (int i = 0; i <= 6; i++)
        {
            double vx = xLeft + chartW * i / 6.0;
            context.DrawLine(gridPen, new Point(vx, yTop), new Point(vx, yBottom));
        }
        for (int i = 0; i <= 4; i++)
        {
            double hy = yTop + chartH * i / 4.0;
            context.DrawLine(gridPen, new Point(xLeft, hy), new Point(xRight, hy));
        }

        if (_analysis == null) return;

        if (_showImpulse)
        {
            double[] imp = _analysis.ImpulseResponse;
            double zeroY = yTop + chartH * 0.72;
            var dashPen = new Pen(zeroDashBrush, 1.0, new DashStyle(new[] { 4.0, 4.0 }, 0));
            context.DrawLine(dashPen, new Point(xLeft, zeroY), new Point(xRight, zeroY));

            int peakIdx = 0;
            double peakVal = -1;
            for (int i = 0; i < imp.Length; i++)
            {
                if (Math.Abs(imp[i]) > peakVal)
                {
                    peakVal = Math.Abs(imp[i]);
                    peakIdx = i;
                }
            }

            int halfWin = Math.Min(imp.Length / 2, 56);
            int startIdx = _phase == FurinaSrcPhaseType.Minimum ? 0 : Math.Max(0, peakIdx - halfWin);
            int viewCount = Math.Min(imp.Length - startIdx, halfWin * 2 + 1);

            if (viewCount >= 2)
            {
                var strokeGeo = new StreamGeometry();
                var fillGeo = new StreamGeometry();
                using (var sCtx = strokeGeo.Open())
                using (var fCtx = fillGeo.Open())
                {
                    fCtx.BeginFigure(new Point(xLeft, zeroY), true);
                    for (int i = 0; i < viewCount; i++)
                    {
                        double x = xLeft + chartW * i / Math.Max(1, viewCount - 1);
                        double val = imp[startIdx + i];
                        double y = Math.Clamp(zeroY - val * (chartH * 0.65), yTop, yBottom);
                        var pt = new Point(x, y);
                        if (i == 0) sCtx.BeginFigure(pt, false);
                        else sCtx.LineTo(pt);
                        fCtx.LineTo(pt);
                        if (i == viewCount - 1)
                        {
                            fCtx.LineTo(new Point(x, zeroY));
                        }
                    }
                    fCtx.EndFigure(true);
                    sCtx.EndFigure(false);
                }

                context.DrawGeometry(accentGreenFill, null, fillGeo);
                context.DrawGeometry(null, new Pen(accentGreen, 2.2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), strokeGeo);
            }

            DrawText(context, "+1.0", 12, yTop - 3, labelBrush, monoTypeface, 10);
            DrawText(context, "0.0", 18, zeroY - 6, labelBrush, monoTypeface, 10);
            DrawText(context, "-0.25", 8, yBottom - 9, labelBrush, monoTypeface, 10);
            DrawText(context, _phase == FurinaSrcPhaseType.Minimum ? "t=0 ms (Zero Pre-Ringing)" : "-Delay (Symmetrical)", xLeft, yBottom + 6, labelBrush, monoTypeface, 10.5);
            DrawText(context, _phase == FurinaSrcPhaseType.Minimum ? "+Tail ms" : "+Delay", xRight - 52, yBottom + 6, labelBrush, monoTypeface, 10.5);
        }
        else
        {
            const double minDb = -160.0;
            double[] magDb = _analysis.MagnitudeDb;
            if (magDb.Length >= 2)
            {
                var strokeGeo = new StreamGeometry();
                var fillGeo = new StreamGeometry();
                using (var sCtx = strokeGeo.Open())
                using (var fCtx = fillGeo.Open())
                {
                    fCtx.BeginFigure(new Point(xLeft, yBottom), true);
                    for (int i = 0; i < magDb.Length; i++)
                    {
                        double normX = (double)i / (magDb.Length - 1);
                        double x = xLeft + chartW * normX;
                        double db = Math.Clamp(magDb[i], minDb, 0.0);
                        double y = yTop + chartH * (-db / (-minDb));
                        var pt = new Point(x, y);
                        if (i == 0) sCtx.BeginFigure(pt, false);
                        else sCtx.LineTo(pt);
                        fCtx.LineTo(pt);
                    }
                    fCtx.LineTo(new Point(xRight, yBottom));
                    fCtx.EndFigure(true);
                    sCtx.EndFigure(false);
                }

                context.DrawGeometry(accentBlueFill, null, fillGeo);
                context.DrawGeometry(null, new Pen(accentBlue, 2.2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), strokeGeo);
            }

            double nyqX = xLeft + chartW * 0.5;
            var nyqPen = new Pen(nyqLineBrush, 1.2, new DashStyle(new[] { 4.0, 4.0 }, 0));
            context.DrawLine(nyqPen, new Point(nyqX, yTop), new Point(nyqX, yBottom));
            DrawText(context, $"{_sourceRate * 0.5 / 1000.0:0.##} kHz (Src Nyq)", nyqX + 6, yTop + 2, accentGreen, monoTypeface, 10);

            DrawText(context, "0 dB", 14, yTop - 6, labelBrush, monoTypeface, 10);
            DrawText(context, "-40", 20, yTop + chartH * 0.25 - 7, labelBrush, monoTypeface, 10);
            DrawText(context, "-80", 20, yTop + chartH * 0.50 - 7, labelBrush, monoTypeface, 10);
            DrawText(context, "-120", 14, yTop + chartH * 0.75 - 7, labelBrush, monoTypeface, 10);
            DrawText(context, "-160", 14, yBottom - 8, labelBrush, monoTypeface, 10);

            DrawText(context, "0 Hz", xLeft, yBottom + 6, labelBrush, monoTypeface, 10.5);
            DrawText(context, $"{_sourceRate * 0.5 / 1000.0:0.##} kHz", nyqX - 20, yBottom + 6, labelBrush, monoTypeface, 10.5);
            DrawText(context, $"{_sourceRate / 1000.0:0.#} kHz (2x Nyq)", xRight - 102, yBottom + 6, labelBrush, monoTypeface, 10.5);
        }
    }

    private static void DrawText(DrawingContext ctx, string text, double x, double y, IBrush brush, Typeface tf, double size)
    {
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, tf, size, brush);
        ctx.DrawText(ft, new Point(x, y));
    }
}

/// <summary>
/// FurinaPlayer SRC / 升频工作台控件，1:1 对齐 WinUI 3 DspPage.SrcUpsampling 布局与 ECHO 42 组 FIR 引擎。
/// </summary>
public sealed class SrcUpsamplingWorkbenchControl : UserControl
{
    private sealed record SrcChoiceItem(string Id, string Label)
    {
        public override string ToString() => Label;
    }

    private DspViewModel? _vm;
    private DispatcherTimer? _telemetryTimer;
    private bool _syncingUi;
    private bool _showImpulseMode;

    // Header
    private Border _headerIconCircle = null!;
    private PathIcon _headerGlobeIcon = null!;
    private TextBlock _headerTitleText = null!;
    private Ellipse _statusDot = null!;
    private TextBlock _statusText = null!;
    private TextBlock _fallbackNoticeText = null!;
    private CheckBox _abCompareCheck = null!;
    private Button _btnRefresh = null!;
    private PathIcon _refreshIcon = null!;
    private TextBlock _refreshText = null!;

    // Hero Card
    private Border _heroCard = null!;
    private TextBlock _routeCaption = null!;
    private TextBlock _srcRateCaption = null!;
    private TextBlock _srcRateText = null!;
    private TextBlock _arrowText = null!;
    private TextBlock _dstRateCaption = null!;
    private TextBlock _dstRateText = null!;
    private TextBlock _ratioBadge = null!;
    private readonly TextBlock[] _stepLabels = new TextBlock[4];
    private readonly TextBlock[] _stepValues = new TextBlock[4];
    private Border _heroRightDivider = null!;
    private TextBlock _precisionCaption = null!;
    private TextBlock _precisionValue = null!;
    private TextBlock _precisionSubValue = null!;
    private TextBlock _filterSlotCaption = null!;
    private TextBlock _filterSlotValue = null!;
    private TextBlock _ditherSlotCaption = null!;
    private TextBlock _ditherSlotValue = null!;

    // Control Deck
    private Border _deckCard = null!;
    private Button _btnToggleAdvanced = null!;
    private TextBlock _toggleAdvancedText = null!;
    private PathIcon _toggleAdvancedChevron = null!;
    private TextBlock _modeTitleText = null!;
    private TextBlock _qualityTitleText = null!;
    private Border _modeSegHost = null!;
    private Border _qualitySegHost = null!;
    private readonly List<Button> _modeButtons = new();
    private readonly List<Button> _qualityButtons = new();
    private TextBlock _modeHintText = null!;
    private TextBlock _qualityHintText = null!;

    private TextBlock _f1xLabel = null!;
    private ComboBox _f1xCombo = null!;
    private TextBlock _f1xHintText = null!;
    private TextBlock _fnxLabel = null!;
    private ComboBox _fnxCombo = null!;
    private TextBlock _fnxHintText = null!;
    private TextBlock _computeLabel = null!;
    private ComboBox _computeCombo = null!;
    private TextBlock _computeHintText = null!;
    private TextBlock _ditherLabel = null!;
    private ComboBox _ditherCombo = null!;
    private TextBlock _ditherHintText = null!;

    // Secondary Collapsible Ladder Panel
    private Border _advancedPanel = null!;
    private TextBlock _advTitleText = null!;
    private TextBlock _advSubtitleText = null!;
    private TextBlock _advSimdBadge = null!;
    private readonly List<(Border Card, TextBlock Title, TextBlock Detail, TextBlock Meta)> _ladderCards = new();

    // Analysis Card
    private Border _analysisCard = null!;
    private TextBlock _analysisOverline = null!;
    private TextBlock _analysisFilterName = null!;
    private Border _chartSegHost = null!;
    private readonly List<Button> _chartModeButtons = new();
    private readonly List<(Border Pill, TextBlock Text)> _statPills = new();
    private SrcFilterChartCanvas _chartCanvas = null!;
    private TextBlock _analysisCaption = null!;
    private Border _analysisRightDivider = null!;
    private TextBlock _planTitleText = null!;
    private TextBlock _plan1xHeader = null!;
    private TextBlock _plan1xStatus = null!;
    private TextBlock _plan1xName = null!;
    private TextBlock _plan1xDesc = null!;
    private TextBlock _plan1xPhase = null!;
    private Border _planDivider = null!;
    private TextBlock _planNxHeader = null!;
    private TextBlock _planNxStatus = null!;
    private TextBlock _planNxName = null!;
    private TextBlock _planNxDesc = null!;
    private TextBlock _planNxPhase = null!;

    // Bottom note
    private TextBlock _bottomNote = null!;

    // Theme brushes
    private bool _isLight;
    private IBrush _cardBg = Brushes.Transparent;
    private IBrush _cardBorder = Brushes.Transparent;
    private IBrush _softBg = Brushes.Transparent;
    private IBrush _softBorder = Brushes.Transparent;
    private IBrush _dividerBrush = Brushes.Transparent;
    private IBrush _primaryText = Brushes.White;
    private IBrush _secondaryText = Brushes.Gray;
    private IBrush _mutedText = Brushes.Gray;
    private IBrush _accentBlue = Brushes.Blue;
    private IBrush _accentSoftBg = Brushes.Transparent;
    private IBrush _accentSoftText = Brushes.Blue;
    private IBrush _segSelectedBg = Brushes.White;
    private IBrush _segSelectedBorder = Brushes.Gray;
    private IBrush _segSelectedFg = Brushes.Blue;
    private IBrush _successGreen = Brushes.Green;
    private IBrush _warnAmber = Brushes.Orange;

    public SrcUpsamplingWorkbenchControl()
    {
        BuildUi();
        ApplyThemePalette();
        RefreshState();
        UpdateChartAndPlan();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ThemeService.ThemeChanged += OnThemeChanged;
        StartTimer();
        ApplyThemePalette();
        RefreshState();
        UpdateChartAndPlan();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ThemeService.ThemeChanged -= OnThemeChanged;
        StopTimer();
        base.OnDetachedFromVisualTree(e);
    }

    private void OnThemeChanged(string _)
    {
        ApplyThemePalette();
        RefreshState();
        UpdateChartAndPlan();
    }

    public void BindViewModel(DspViewModel? vm)
    {
        if (ReferenceEquals(_vm, vm))
        {
            SyncControlsFromVm();
            RefreshState();
            UpdateChartAndPlan();
            return;
        }

        if (_vm != null)
        {
            _vm.PropertyChanged -= OnVmPropertyChanged;
            _vm.SrcStateSynced -= OnVmSrcStateSynced;
        }

        _vm = vm;

        if (_vm != null)
        {
            _vm.PropertyChanged += OnVmPropertyChanged;
            _vm.SrcStateSynced += OnVmSrcStateSynced;
        }

        SyncControlsFromVm();
        RefreshState();
        UpdateChartAndPlan();
    }

    public void RefreshVisuals()
    {
        ApplyThemePalette();
        SyncControlsFromVm();
        RefreshState();
        UpdateChartAndPlan();
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DspViewModel.IsResamplerSelected))
        {
            if (_vm?.IsResamplerSelected == true) StartTimer();
            else StopTimer();
            SyncControlsFromVm();
            RefreshState();
            UpdateChartAndPlan();
        }
        else if (e.PropertyName is nameof(DspViewModel.SrcAdvancedExpanded)
                 or nameof(DspViewModel.SrcModeIndex)
                 or nameof(DspViewModel.SrcQualityIndex)
                 or nameof(DspViewModel.SelectedFilter1x)
                 or nameof(DspViewModel.SelectedFilterNx)
                 or nameof(DspViewModel.SrcDitherIndex)
                 or nameof(DspViewModel.SrcMultiThread)
                 or nameof(DspViewModel.SrcAbCompare))
        {
            SyncControlsFromVm();
            RefreshState();
            UpdateChartAndPlan();
        }
    }

    private void OnVmSrcStateSynced()
    {
        SyncControlsFromVm();
        RefreshState();
        UpdateChartAndPlan();
    }

    private void StartTimer()
    {
        if (_telemetryTimer == null)
        {
            _telemetryTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _telemetryTimer.Tick += (_, _) =>
            {
                if (IsVisible && _vm?.IsResamplerSelected == true)
                {
                    RefreshState();
                }
            };
        }
        if (!_telemetryTimer.IsEnabled) _telemetryTimer.Start();
    }

    private void StopTimer() => _telemetryTimer?.Stop();

    private void BuildUi()
    {
        var root = new StackPanel { Spacing = 14 };

        // =========================================================================
        // Row 0: Header Bar
        // =========================================================================
        var headerGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };

        var leftHeader = new StackPanel { Spacing = 3 };
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };

        _headerIconCircle = new Border
        {
            Width = 34,
            Height = 34,
            CornerRadius = new CornerRadius(17),
            VerticalAlignment = VerticalAlignment.Center
        };
        _headerGlobeIcon = CreateIcon("M12,2 A10,10 0 1 0 22,12 A10,10 0 0 0 12,2 Z M4,12 H8 C8,15.5 9.2,18.4 10.8,19.8 A8.03,8.03 0 0 1 4,12 Z M8,10 H4.26 A8.02,8.02 0 0 1 10.8,4.2 C9.2,5.6 8,8.5 8,10 Z M12,4.07 C13.5,5.6 14.5,8.6 14.6,12 H9.4 C9.5,8.6 10.5,5.6 12,4.07 Z M13.2,19.8 C14.8,18.4 16,15.5 16,12 H20 A8.03,8.03 0 0 1 13.2,19.8 Z M16,10 C16,8.5 14.8,5.6 13.2,4.2 A8.02,8.02 0 0 1 19.74,10 H16 Z", 17);
        _headerIconCircle.Child = _headerGlobeIcon;
        titleRow.Children.Add(_headerIconCircle);

        _headerTitleText = new TextBlock
        {
            Text = Loc.T("FurinaPlayer SRC / 升频"),
            FontSize = 20,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };
        titleRow.Children.Add(_headerTitleText);
        leftHeader.Children.Add(titleRow);

        var statusRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 7,
            Margin = new Thickness(44, 0, 0, 0)
        };
        _statusDot = new Ellipse { Width = 7, Height = 7, VerticalAlignment = VerticalAlignment.Center };
        _statusText = new TextBlock { Text = Loc.T("原生直通"), FontSize = 12, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center };
        _fallbackNoticeText = new TextBlock { FontSize = 11, VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
        statusRow.Children.Add(_statusDot);
        statusRow.Children.Add(_statusText);
        statusRow.Children.Add(_fallbackNoticeText);
        leftHeader.Children.Add(statusRow);

        Grid.SetColumn(leftHeader, 0);
        headerGrid.Children.Add(leftHeader);

        var rightActions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            VerticalAlignment = VerticalAlignment.Center
        };
        _abCompareCheck = new CheckBox
        {
            Content = Loc.T("A/B 实时盲听对比"),
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center
        };
        _abCompareCheck.IsCheckedChanged += (_, _) =>
        {
            if (_syncingUi || _vm == null) return;
            _vm.SrcAbCompare = _abCompareCheck.IsChecked == true;
        };
        rightActions.Children.Add(_abCompareCheck);

        _refreshIcon = CreateIcon("M17.65,6.35 A7.95,7.95 0 0 0 12,4 A8,8 0 0 0 4,12 A8,8 0 0 0 12,20 C15.73,20 18.84,17.45 19.73,14 H17.65 C16.83,16.33 14.61,18 12,18 A6,6 0 0 1 6,12 A6,6 0 0 1 12,6 C13.66,6 15.14,6.69 16.22,7.78 L13,11 H20 V4 L17.65,6.35 Z", 12);
        _refreshText = new TextBlock { Text = Loc.T("刷新"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        var refreshRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
        refreshRow.Children.Add(_refreshIcon);
        refreshRow.Children.Add(_refreshText);
        _btnRefresh = new Button
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(11, 5),
            Cursor = new Cursor(StandardCursorType.Hand),
            Content = refreshRow
        };
        _btnRefresh.Click += (_, _) =>
        {
            _vm?.RefreshSrcAndApply();
            RefreshState();
            UpdateChartAndPlan();
        };
        rightActions.Children.Add(_btnRefresh);

        Grid.SetColumn(rightActions, 1);
        headerGrid.Children.Add(rightActions);
        root.Children.Add(headerGrid);

        // =========================================================================
        // Row 1: Hero Route & Telemetry Card
        // =========================================================================
        _heroCard = new Border
        {
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(22, 18)
        };
        var heroGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,360") };

        var heroLeft = new StackPanel { Spacing = 18, Margin = new Thickness(0, 0, 28, 0) };
        var routeBlock = new StackPanel { Spacing = 6 };
        _routeCaption = new TextBlock { Text = Loc.T("路径"), FontSize = 11, FontWeight = FontWeight.Bold };
        routeBlock.Children.Add(_routeCaption);

        var rateRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,52,Auto,Auto") };
        var srcCol = new StackPanel { Spacing = 2 };
        _srcRateCaption = new TextBlock { Text = Loc.T("源采样率"), FontSize = 11 };
        _srcRateText = new TextBlock { Text = "44.1 kHz", FontSize = 26, FontWeight = FontWeight.Normal };
        srcCol.Children.Add(_srcRateCaption);
        srcCol.Children.Add(_srcRateText);
        Grid.SetColumn(srcCol, 0);
        rateRow.Children.Add(srcCol);

        _arrowText = new TextBlock
        {
            Text = "──▶",
            FontSize = 15,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(6, 14, 6, 0)
        };
        Grid.SetColumn(_arrowText, 1);
        rateRow.Children.Add(_arrowText);

        var dstCol = new StackPanel { Spacing = 2 };
        _dstRateCaption = new TextBlock { Text = Loc.T("目标采样率"), FontSize = 11 };
        _dstRateText = new TextBlock { Text = "--", FontSize = 34, FontWeight = FontWeight.Light };
        dstCol.Children.Add(_dstRateCaption);
        dstCol.Children.Add(_dstRateText);
        Grid.SetColumn(dstCol, 2);
        rateRow.Children.Add(dstCol);

        _ratioBadge = new TextBlock
        {
            Text = "",
            FontSize = 16,
            FontWeight = FontWeight.SemiBold,
            FontFamily = new FontFamily("Consolas, Segoe UI"),
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(14, 0, 0, 5)
        };
        Grid.SetColumn(_ratioBadge, 3);
        rateRow.Children.Add(_ratioBadge);
        routeBlock.Children.Add(rateRow);
        heroLeft.Children.Add(routeBlock);

        // 4-Stage Step Bar (spacer columns instead of Grid.ColumnSpacing)
        var stepGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,14,*,14,*,14,*") };
        string[] stepTitles =
        {
            Loc.T("01 FurinaPlayer SRC 控制模式"),
            Loc.T("02 质量策略"),
            Loc.T("03 倍率"),
            "04 SIMD Compute"
        };
        string[] stepDefaults = { Loc.T("关闭"), "Transparent", "--", "256-bit SIMD Vector<float>" };
        for (int i = 0; i < 4; i++)
        {
            var sp = new StackPanel { Spacing = 3 };
            sp.Children.Add(new Rectangle
            {
                Height = 2,
                Fill = Brush.Parse(i == 3 ? "#10B981" : "#3B82F6"),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 0, 0, 4)
            });
            _stepLabels[i] = new TextBlock { Text = stepTitles[i], FontSize = 11 };
            _stepValues[i] = new TextBlock
            {
                Text = stepDefaults[i],
                FontSize = 12.5,
                FontWeight = FontWeight.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            sp.Children.Add(_stepLabels[i]);
            sp.Children.Add(_stepValues[i]);
            Grid.SetColumn(sp, i * 2);
            stepGrid.Children.Add(sp);
        }
        heroLeft.Children.Add(stepGrid);
        Grid.SetColumn(heroLeft, 0);
        heroGrid.Children.Add(heroLeft);

        _heroRightDivider = new Border
        {
            BorderThickness = new Thickness(1, 0, 0, 0),
            Padding = new Thickness(26, 0, 0, 0)
        };
        var heroRight = new StackPanel { Spacing = 8 };
        _precisionCaption = new TextBlock { Text = Loc.T("精度与实时引擎遥测"), FontSize = 11, FontWeight = FontWeight.Bold };
        _precisionValue = new TextBlock
        {
            Text = "Furina FIR Reference · 383 Taps",
            FontSize = 18.5,
            FontWeight = FontWeight.SemiBold,
            FontFamily = new FontFamily("Consolas, Segoe UI"),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        _precisionSubValue = new TextBlock
        {
            Text = "256-bit Vector<float> · ECHO 42-Filter",
            FontSize = 11.5,
            FontFamily = new FontFamily("Consolas, Segoe UI"),
            Margin = new Thickness(0, 0, 0, 4)
        };
        heroRight.Children.Add(_precisionCaption);
        heroRight.Children.Add(_precisionValue);
        heroRight.Children.Add(_precisionSubValue);

        var statsGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,14,*") };
        var slotCol = new StackPanel { Spacing = 2 };
        _filterSlotCaption = new TextBlock { Text = Loc.T("过滤器插槽"), FontSize = 11 };
        _filterSlotValue = new TextBlock { Text = "Standby", FontSize = 12.5, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        slotCol.Children.Add(_filterSlotCaption);
        slotCol.Children.Add(_filterSlotValue);
        Grid.SetColumn(slotCol, 0);
        statsGrid.Children.Add(slotCol);

        var ditherCol = new StackPanel { Spacing = 2 };
        _ditherSlotCaption = new TextBlock { Text = "PCM Dither / Noise Shaping", FontSize = 11 };
        _ditherSlotValue = new TextBlock { Text = Loc.T("关闭"), FontSize = 12.5, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        ditherCol.Children.Add(_ditherSlotCaption);
        ditherCol.Children.Add(_ditherSlotValue);
        Grid.SetColumn(ditherCol, 2);
        statsGrid.Children.Add(ditherCol);

        heroRight.Children.Add(statsGrid);
        _heroRightDivider.Child = heroRight;
        Grid.SetColumn(_heroRightDivider, 1);
        heroGrid.Children.Add(_heroRightDivider);

        _heroCard.Child = heroGrid;
        root.Children.Add(_heroCard);

        // =========================================================================
        // Row 2: Control Deck Card
        // =========================================================================
        _deckCard = new Border
        {
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(22, 16, 22, 18)
        };
        var deckStack = new StackPanel { Spacing = 14 };

        // Top row: Quick Preset Ladder toggle
        var deckTopRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var advRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
        _toggleAdvancedText = new TextBlock { Text = Loc.T("快速预设阶梯"), FontSize = 12, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        _toggleAdvancedChevron = CreateIcon("M7.41,8.58 L12,13.17 L16.59,8.58 L18,10 L12,16 L6,10 L7.41,8.58 Z", 11);
        advRow.Children.Add(_toggleAdvancedText);
        advRow.Children.Add(_toggleAdvancedChevron);
        _btnToggleAdvanced = new Button
        {
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(6, 2),
            Cursor = new Cursor(StandardCursorType.Hand),
            Content = advRow
        };
        _btnToggleAdvanced.Click += (_, _) =>
        {
            if (_vm != null)
            {
                _vm.SrcAdvancedExpanded = !_vm.SrcAdvancedExpanded;
            }
            else
            {
                _advancedPanel.IsVisible = !_advancedPanel.IsVisible;
                UpdateAdvancedChevron(_advancedPanel.IsVisible);
            }
        };
        Grid.SetColumn(_btnToggleAdvanced, 1);
        deckTopRow.Children.Add(_btnToggleAdvanced);
        deckStack.Children.Add(deckTopRow);

        // Segmented Row (Mode + Quality)
        var segRow = new Grid { ColumnDefinitions = new ColumnDefinitions("1.6*,24,1.0*") };
        var modeStack = new StackPanel { Spacing = 7 };
        _modeTitleText = new TextBlock { Text = Loc.T("FurinaPlayer SRC 控制模式"), FontSize = 12, FontWeight = FontWeight.Bold };
        modeStack.Children.Add(_modeTitleText);

        var modeOptions = new (string Key, string Label)[]
        {
            ("off", Loc.T("关闭")),
            ("compatibility48", Loc.T("48 kHz 兼容")),
            ("family2x", "2x PCM"),
            ("family4x", "4x PCM"),
            ("family8x", "8x Ultra")
        };
        _modeSegHost = CreateSegmentedBar(modeOptions, "off", _modeButtons, key => _vm?.SetSrcModeByKey(key));
        modeStack.Children.Add(_modeSegHost);
        _modeHintText = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 0, 0) };
        modeStack.Children.Add(_modeHintText);
        Grid.SetColumn(modeStack, 0);
        segRow.Children.Add(modeStack);

        var qualityStack = new StackPanel { Spacing = 7 };
        _qualityTitleText = new TextBlock { Text = Loc.T("质量策略"), FontSize = 12, FontWeight = FontWeight.Bold };
        qualityStack.Children.Add(_qualityTitleText);

        var qualityOptions = new (string Key, string Label)[]
        {
            ("transparent", "Transparent"),
            ("balanced", "Balanced"),
            ("lowLatency", "Low latency")
        };
        _qualitySegHost = CreateSegmentedBar(qualityOptions, "transparent", _qualityButtons, key => _vm?.SetSrcQualityByKey(key));
        qualityStack.Children.Add(_qualitySegHost);
        _qualityHintText = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 0, 0) };
        qualityStack.Children.Add(_qualityHintText);
        Grid.SetColumn(qualityStack, 2);
        segRow.Children.Add(qualityStack);
        deckStack.Children.Add(segRow);

        // 4 Dropdown Columns
        var comboRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,14,*,14,*,14,*") };

        // Col 0: Filter 1x
        var col0 = new StackPanel { Spacing = 6 };
        _f1xLabel = new TextBlock { Text = Loc.T("过滤器 1x (CD/48k 主力级)"), FontSize = 12, FontWeight = FontWeight.SemiBold };
        _f1xCombo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, CornerRadius = new CornerRadius(8) };
        foreach (var spec in FurinaSrcCatalog.Profiles)
        {
            _f1xCombo.Items.Add(new SrcChoiceItem(spec.Id, $"{spec.DisplayName} · {(spec.Phase == FurinaSrcPhaseType.Minimum ? "MP" : "LP")}"));
        }
        _f1xCombo.SelectionChanged += (_, _) =>
        {
            if (_syncingUi || _vm == null) return;
            if (_f1xCombo.SelectedItem is SrcChoiceItem item) _vm.SetSrcFilter1xById(item.Id);
        };
        _f1xHintText = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap };
        col0.Children.Add(_f1xLabel);
        col0.Children.Add(_f1xCombo);
        col0.Children.Add(_f1xHintText);
        Grid.SetColumn(col0, 0);
        comboRow.Children.Add(col0);

        // Col 2: Filter Nx
        var col1 = new StackPanel { Spacing = 6 };
        _fnxLabel = new TextBlock { Text = Loc.T("过滤器 Nx (88.2k+ 级联载波级)"), FontSize = 12, FontWeight = FontWeight.SemiBold };
        _fnxCombo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, CornerRadius = new CornerRadius(8) };
        foreach (var spec in FurinaSrcCatalog.Profiles)
        {
            _fnxCombo.Items.Add(new SrcChoiceItem(spec.Id, $"{spec.DisplayName} · {(spec.Phase == FurinaSrcPhaseType.Minimum ? "MP" : "LP")}"));
        }
        _fnxCombo.SelectionChanged += (_, _) =>
        {
            if (_syncingUi || _vm == null) return;
            if (_fnxCombo.SelectedItem is SrcChoiceItem item) _vm.SetSrcFilterNxById(item.Id);
        };
        _fnxHintText = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap };
        col1.Children.Add(_fnxLabel);
        col1.Children.Add(_fnxCombo);
        col1.Children.Add(_fnxHintText);
        Grid.SetColumn(col1, 2);
        comboRow.Children.Add(col1);

        // Col 4: Compute Backend
        var col2 = new StackPanel { Spacing = 6 };
        _computeLabel = new TextBlock { Text = Loc.T("SIMD 硬件计算后端"), FontSize = 12, FontWeight = FontWeight.SemiBold };
        _computeCombo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, CornerRadius = new CornerRadius(8) };
        _computeCombo.Items.Add(new SrcChoiceItem("simd", "CPU AVX2 / SIMD 实时矢量"));
        _computeCombo.Items.Add(new SrcChoiceItem("simd-mt", "CPU SIMD 多核双声道并发"));
        _computeCombo.SelectionChanged += (_, _) =>
        {
            if (_syncingUi || _vm == null) return;
            if (_computeCombo.SelectedItem is SrcChoiceItem item) _vm.SetSrcComputeByKey(item.Id);
        };
        _computeHintText = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap };
        col2.Children.Add(_computeLabel);
        col2.Children.Add(_computeCombo);
        col2.Children.Add(_computeHintText);
        Grid.SetColumn(col2, 4);
        comboRow.Children.Add(col2);

        // Col 6: PCM Dither / Noise Shaping
        var col3 = new StackPanel { Spacing = 6 };
        _ditherLabel = new TextBlock { Text = "PCM Dither / Noise Shaping", FontSize = 12, FontWeight = FontWeight.SemiBold };
        _ditherCombo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, CornerRadius = new CornerRadius(8) };
        _ditherCombo.Items.Add(new SrcChoiceItem("off", "Off (Float32 无损直出)"));
        _ditherCombo.Items.Add(new SrcChoiceItem("tpdf", "TPDF (标准 24-bit 三角抖动)"));
        _ditherCombo.Items.Add(new SrcChoiceItem("highpass-tpdf", "High-Pass TPDF (高通偏置)"));
        _ditherCombo.Items.Add(new SrcChoiceItem("ns-5", "NS-5 (5阶心理声学噪声整形)"));
        _ditherCombo.Items.Add(new SrcChoiceItem("ns-9", "NS-9 (9阶母带级深度整形)"));
        _ditherCombo.Items.Add(new SrcChoiceItem("ultra-shaped", "Ultra-Shaped (超高频段终极整形)"));
        _ditherCombo.SelectionChanged += (_, _) =>
        {
            if (_syncingUi || _vm == null) return;
            if (_ditherCombo.SelectedItem is SrcChoiceItem item) _vm.SetSrcDitherByKey(item.Id);
        };
        _ditherHintText = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap };
        col3.Children.Add(_ditherLabel);
        col3.Children.Add(_ditherCombo);
        col3.Children.Add(_ditherHintText);
        Grid.SetColumn(col3, 6);
        comboRow.Children.Add(col3);

        deckStack.Children.Add(comboRow);

        // Secondary Collapsible Panel: Advanced Tuning Ladder
        _advancedPanel = BuildAdvancedLadderPanel();
        _advancedPanel.IsVisible = false;
        deckStack.Children.Add(_advancedPanel);

        _deckCard.Child = deckStack;
        root.Children.Add(_deckCard);

        // =========================================================================
        // Row 3: Real-Time FFT & Impulse Analysis Card
        // =========================================================================
        _analysisCard = new Border
        {
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(22, 18)
        };
        var analysisGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,290") };

        var analysisLeft = new StackPanel { Spacing = 10, Margin = new Thickness(0, 0, 26, 0) };
        var headRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };

        var titleSp = new StackPanel { Spacing = 2 };
        _analysisOverline = new TextBlock { Text = "FILTER : REAL-TIME FFT & IMPULSE ANALYSIS", FontSize = 11, FontWeight = FontWeight.Bold };
        _analysisFilterName = new TextBlock { Text = "FurinaPlayer Gauss Long (furina-gauss-long)", FontSize = 17.5, FontWeight = FontWeight.SemiBold };
        titleSp.Children.Add(_analysisOverline);
        titleSp.Children.Add(_analysisFilterName);
        Grid.SetColumn(titleSp, 0);
        headRow.Children.Add(titleSp);

        var badgeRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, VerticalAlignment = VerticalAlignment.Center };
        var chartOptions = new (string Key, string Label)[]
        {
            ("mag", Loc.T("幅频响应 (dB)")),
            ("imp", Loc.T("脉冲响应 (Impulse)"))
        };
        _chartSegHost = CreateSegmentedBar(chartOptions, "mag", _chartModeButtons, key =>
        {
            _showImpulseMode = key == "imp";
            UpdateChartAndPlan();
        });
        badgeRow.Children.Add(_chartSegHost);

        CreateStatPill("Linear phase", badgeRow);
        CreateStatPill("383 Taps", badgeRow);
        CreateStatPill("-145 dB", badgeRow);
        CreateStatPill("1.08 ms", badgeRow);

        Grid.SetColumn(badgeRow, 1);
        headRow.Children.Add(badgeRow);
        analysisLeft.Children.Add(headRow);

        _chartCanvas = new SrcFilterChartCanvas { Height = 200, HorizontalAlignment = HorizontalAlignment.Stretch };
        analysisLeft.Children.Add(_chartCanvas);

        _analysisCaption = new TextBlock
        {
            Text = Loc.T("实测 FIR 卷积核 FFT 频域与时域冲击响应，直接反映所选质量策略与相位特性（Minimum Phase 零前振铃）。"),
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap
        };
        analysisLeft.Children.Add(_analysisCaption);
        Grid.SetColumn(analysisLeft, 0);
        analysisGrid.Children.Add(analysisLeft);

        _analysisRightDivider = new Border
        {
            BorderThickness = new Thickness(1, 0, 0, 0),
            Padding = new Thickness(24, 0, 0, 0)
        };
        var planStack = new StackPanel { Spacing = 12 };
        _planTitleText = new TextBlock { Text = "Filter Plan (1x / Nx Cascade)", FontSize = 12, FontWeight = FontWeight.Bold };
        planStack.Children.Add(_planTitleText);

        var slot1x = new StackPanel { Spacing = 4 };
        var h1x = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        _plan1xHeader = new TextBlock { Text = "1X (< 50kHz)", FontSize = 11, FontWeight = FontWeight.Bold, FontFamily = new FontFamily("Consolas, Segoe UI") };
        _plan1xStatus = new TextBlock { Text = Loc.T("· 当前激活"), FontSize = 10.5, FontWeight = FontWeight.SemiBold };
        h1x.Children.Add(_plan1xHeader);
        h1x.Children.Add(_plan1xStatus);
        _plan1xName = new TextBlock { FontSize = 14, FontWeight = FontWeight.SemiBold };
        _plan1xDesc = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap };
        _plan1xPhase = new TextBlock { FontSize = 11, FontFamily = new FontFamily("Consolas, Segoe UI") };
        slot1x.Children.Add(h1x);
        slot1x.Children.Add(_plan1xName);
        slot1x.Children.Add(_plan1xDesc);
        slot1x.Children.Add(_plan1xPhase);
        planStack.Children.Add(slot1x);

        _planDivider = new Border { Height = 1 };
        planStack.Children.Add(_planDivider);

        var slotNx = new StackPanel { Spacing = 4 };
        var hNx = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        _planNxHeader = new TextBlock { Text = "NX (88.2k - 384k)", FontSize = 11, FontWeight = FontWeight.Bold, FontFamily = new FontFamily("Consolas, Segoe UI") };
        _planNxStatus = new TextBlock { Text = Loc.T("· 级联待命"), FontSize = 10.5, FontWeight = FontWeight.SemiBold };
        hNx.Children.Add(_planNxHeader);
        hNx.Children.Add(_planNxStatus);
        _planNxName = new TextBlock { FontSize = 14, FontWeight = FontWeight.SemiBold };
        _planNxDesc = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap };
        _planNxPhase = new TextBlock { FontSize = 11, FontFamily = new FontFamily("Consolas, Segoe UI") };
        slotNx.Children.Add(hNx);
        slotNx.Children.Add(_planNxName);
        slotNx.Children.Add(_planNxDesc);
        slotNx.Children.Add(_planNxPhase);
        planStack.Children.Add(slotNx);

        _analysisRightDivider.Child = planStack;
        Grid.SetColumn(_analysisRightDivider, 1);
        analysisGrid.Children.Add(_analysisRightDivider);

        _analysisCard.Child = analysisGrid;
        root.Children.Add(_analysisCard);

        // =========================================================================
        // Row 4: Bottom Engine Note
        // =========================================================================
        _bottomNote = new TextBlock
        {
            Text = Loc.T("基于 FurinaPlayer 原生 AVX2 / SIMD 多级联多相 FIR 引擎（融合 ECHO 42 组高阶窗函数与最小相位倒谱分解），全面兼容 WASAPI 共享、ASIO 独占与 WaveOut，支持硬件采样率自动协商与无断音切换。"),
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(4, 2, 4, 8)
        };
        root.Children.Add(_bottomNote);

        Content = root;
    }

    private Border BuildAdvancedLadderPanel()
    {
        var border = new Border
        {
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(0, 14, 0, 0),
            Margin = new Thickness(0, 4, 0, 0)
        };
        var stack = new StackPanel { Spacing = 10 };

        var titleRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var leftSp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        _advTitleText = new TextBlock { Text = Loc.T("进阶调谐阶梯"), FontSize = 12, FontWeight = FontWeight.Bold };
        _advSubtitleText = new TextBlock { Text = Loc.T("一键配置级联倍率、1x/Nx 滤波器组合与噪声整形策略"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
        leftSp.Children.Add(_advTitleText);
        leftSp.Children.Add(_advSubtitleText);
        Grid.SetColumn(leftSp, 0);
        titleRow.Children.Add(leftSp);

        int simdBits = global::System.Numerics.Vector.IsHardwareAccelerated ? global::System.Numerics.Vector<float>.Count * 32 : 32;
        _advSimdBadge = new TextBlock
        {
            Text = $"Furina FIR · {simdBits}-bit SIMD · ECHO 42-Filter",
            FontSize = 11,
            FontFamily = new FontFamily("Consolas, Segoe UI")
        };
        Grid.SetColumn(_advSimdBadge, 1);
        titleRow.Children.Add(_advSimdBadge);
        stack.Children.Add(titleRow);

        var ladderGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,12,*,12,*,12,*") };
        AddLadderCard(ladderGrid, 0, "Realtime Safe", "2x · Gauss Short · Halfband · LowLatency", "< 0.4 ms · 低负载",
            () => _vm?.ApplySrcLadderPreset("family2x", "lowLatency", "furina-gauss-short", "furina-hb", "simd", "off"));
        AddLadderCard(ladderGrid, 2, "Musical Reference", "4x · Gauss Long · Halfband · TPDF", "~0.9 ms · 均衡润泽",
            () => _vm?.ApplySrcLadderPreset("family4x", "balanced", "furina-gauss-long", "furina-hb", "simd", "tpdf"));
        AddLadderCard(ladderGrid, 4, "Zero Pre-Ring Attack", "4x · Apodizing MinRing · XTR MP · NS-5", "0 前振铃 · 极致起音",
            () => _vm?.ApplySrcLadderPreset("family4x", "transparent", "furina-apod-minring", "furina-xtr-mp", "simd-mt", "ns-5"));
        AddLadderCard(ladderGrid, 6, "384kHz Studio Mastering", "8x · Steep3 XLA · Steep XL · NS-9", ">190 dB · 旗舰级",
            () => _vm?.ApplySrcLadderPreset("family8x", "transparent", "furina-steep3-xla", "furina-steep-xl", "simd-mt", "ns-9"));

        stack.Children.Add(ladderGrid);
        border.Child = stack;
        return border;
    }

    private void AddLadderCard(Grid host, int col, string title, string detail, string meta, Action onClick)
    {
        var card = new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 10),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        var sp = new StackPanel { Spacing = 3 };
        var tTb = new TextBlock { Text = title, FontSize = 13, FontWeight = FontWeight.SemiBold };
        var dTb = new TextBlock { Text = detail, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis };
        var mTb = new TextBlock { Text = meta, FontSize = 10.5, FontFamily = new FontFamily("Consolas, Segoe UI") };
        sp.Children.Add(tTb);
        sp.Children.Add(dTb);
        sp.Children.Add(mTb);
        card.Child = sp;
        card.PointerPressed += (_, _) => onClick();
        _ladderCards.Add((card, tTb, dTb, mTb));
        Grid.SetColumn(card, col);
        host.Children.Add(card);
    }

    private Border CreateSegmentedBar((string Key, string Label)[] items, string currentKey, List<Button> registry, Action<string> onSelect)
    {
        var container = new Border
        {
            CornerRadius = new CornerRadius(9),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(3)
        };
        var defs = new ColumnDefinitions();
        for (int i = 0; i < items.Length; i++) defs.Add(new ColumnDefinition(GridLength.Star));
        var grid = new Grid { ColumnDefinitions = defs };

        for (int i = 0; i < items.Length; i++)
        {
            var item = items[i];
            var btn = new Button
            {
                Content = item.Label,
                Tag = item.Key,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Stretch,
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(9, 5),
                FontSize = 12,
                Cursor = new Cursor(StandardCursorType.Hand)
            };
            btn.Click += (_, _) =>
            {
                string key = btn.Tag?.ToString() ?? "";
                UpdateSegmentedSelection(registry, key);
                onSelect(key);
            };
            registry.Add(btn);
            Grid.SetColumn(btn, i);
            grid.Children.Add(btn);
        }

        UpdateSegmentedSelection(registry, currentKey);
        container.Child = grid;
        return container;
    }

    private void CreateStatPill(string initialText, StackPanel parent)
    {
        var pill = new Border
        {
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8, 3),
            VerticalAlignment = VerticalAlignment.Center
        };
        var tb = new TextBlock
        {
            Text = initialText,
            FontSize = 11,
            FontFamily = new FontFamily("Consolas, Segoe UI")
        };
        pill.Child = tb;
        parent.Children.Add(pill);
        _statPills.Add((pill, tb));
    }

    private static PathIcon CreateIcon(string data, double size) => new()
    {
        Data = Geometry.Parse(data),
        Width = size,
        Height = size,
        VerticalAlignment = VerticalAlignment.Center
    };

    private void ApplyThemePalette()
    {
        _isLight = string.Equals(ThemeService.CurrentThemeMode, ThemeService.WhiteAcrylicMode, StringComparison.OrdinalIgnoreCase);

        if (_isLight)
        {
            _cardBg = Brush.Parse("#DDF7FAFF");
            _cardBorder = Brush.Parse("#D0DCE8F7");
            _softBg = Brush.Parse("#EEF3FAFF");
            _softBorder = Brush.Parse("#CBD5E1");
            _dividerBrush = Brush.Parse("#DCE5F0");
            _primaryText = Brush.Parse("#0F172A");
            _secondaryText = Brush.Parse("#334155");
            _mutedText = Brush.Parse("#64748B");
            _accentBlue = Brush.Parse("#2563EB");
            _accentSoftBg = Brush.Parse("#EEF2FF");
            _accentSoftText = Brush.Parse("#4338CA");
            _segSelectedBg = Brush.Parse("#FFFFFFFF");
            _segSelectedBorder = Brush.Parse("#CBD5E1");
            _segSelectedFg = Brush.Parse("#2563EB");
            _successGreen = Brush.Parse("#10B981");
            _warnAmber = Brush.Parse("#D97706");
        }
        else
        {
            _cardBg = Brush.Parse("#CC182032");
            _cardBorder = Brush.Parse("#33FFFFFF");
            _softBg = Brush.Parse("#80222B42");
            _softBorder = Brush.Parse("#29FFFFFF");
            _dividerBrush = Brush.Parse("#24FFFFFF");
            _primaryText = Brush.Parse("#F1F5F9");
            _secondaryText = Brush.Parse("#CBD5E1");
            _mutedText = Brush.Parse("#94A3B8");
            _accentBlue = Brush.Parse("#60A5FA");
            _accentSoftBg = Brush.Parse("#2B345E");
            _accentSoftText = Brush.Parse("#A5B4FC");
            _segSelectedBg = Brush.Parse("#5F3B82F6");
            _segSelectedBorder = Brush.Parse("#A093C5FD");
            _segSelectedFg = Brush.Parse("#E0F2FE");
            _successGreen = Brush.Parse("#34D399");
            _warnAmber = Brush.Parse("#FBBF24");
        }

        _headerIconCircle.Background = _accentSoftBg;
        _headerGlobeIcon.Foreground = _accentSoftText;
        _headerTitleText.Foreground = _primaryText;
        _fallbackNoticeText.Foreground = _warnAmber;
        _btnRefresh.Background = _softBg;
        _btnRefresh.BorderBrush = _softBorder;
        _refreshIcon.Foreground = _secondaryText;
        _refreshText.Foreground = _secondaryText;

        _heroCard.Background = _cardBg;
        _heroCard.BorderBrush = _cardBorder;
        _routeCaption.Foreground = _mutedText;
        _srcRateCaption.Foreground = _mutedText;
        _srcRateText.Foreground = _secondaryText;
        _arrowText.Foreground = _mutedText;
        _dstRateCaption.Foreground = _mutedText;
        _dstRateText.Foreground = _primaryText;
        _ratioBadge.Foreground = _accentBlue;

        for (int i = 0; i < 4; i++)
        {
            _stepLabels[i].Foreground = _mutedText;
            _stepValues[i].Foreground = _primaryText;
        }

        _heroRightDivider.BorderBrush = _dividerBrush;
        _precisionCaption.Foreground = _mutedText;
        _precisionValue.Foreground = _accentBlue;
        _precisionSubValue.Foreground = _mutedText;
        _filterSlotCaption.Foreground = _mutedText;
        _filterSlotValue.Foreground = _primaryText;
        _ditherSlotCaption.Foreground = _mutedText;
        _ditherSlotValue.Foreground = _primaryText;

        _deckCard.Background = _cardBg;
        _deckCard.BorderBrush = _cardBorder;
        _toggleAdvancedText.Foreground = _accentBlue;
        _toggleAdvancedChevron.Foreground = _accentBlue;
        _modeTitleText.Foreground = _secondaryText;
        _qualityTitleText.Foreground = _secondaryText;
        _modeSegHost.Background = _softBg;
        _modeSegHost.BorderBrush = _softBorder;
        _qualitySegHost.Background = _softBg;
        _qualitySegHost.BorderBrush = _softBorder;
        _modeHintText.Foreground = _mutedText;
        _qualityHintText.Foreground = _mutedText;

        _f1xLabel.Foreground = _secondaryText;
        _fnxLabel.Foreground = _secondaryText;
        _computeLabel.Foreground = _secondaryText;
        _ditherLabel.Foreground = _secondaryText;
        _f1xHintText.Foreground = _mutedText;
        _fnxHintText.Foreground = _mutedText;
        _computeHintText.Foreground = _mutedText;
        _ditherHintText.Foreground = _mutedText;

        _advancedPanel.BorderBrush = _dividerBrush;
        _advTitleText.Foreground = _secondaryText;
        _advSubtitleText.Foreground = _mutedText;
        _advSimdBadge.Foreground = _mutedText;
        foreach (var (card, title, detail, meta) in _ladderCards)
        {
            card.Background = _softBg;
            card.BorderBrush = _softBorder;
            title.Foreground = _primaryText;
            detail.Foreground = _mutedText;
            meta.Foreground = _accentBlue;
        }

        _analysisCard.Background = _cardBg;
        _analysisCard.BorderBrush = _cardBorder;
        _analysisOverline.Foreground = _mutedText;
        _analysisFilterName.Foreground = _primaryText;
        _chartSegHost.Background = _softBg;
        _chartSegHost.BorderBrush = _softBorder;
        foreach (var (pill, text) in _statPills)
        {
            pill.Background = _softBg;
            pill.BorderBrush = _softBorder;
            text.Foreground = _secondaryText;
        }
        _analysisCaption.Foreground = _mutedText;
        _analysisRightDivider.BorderBrush = _dividerBrush;
        _planTitleText.Foreground = _mutedText;
        _plan1xHeader.Foreground = _mutedText;
        _plan1xName.Foreground = _accentBlue;
        _plan1xDesc.Foreground = _mutedText;
        _plan1xPhase.Foreground = _mutedText;
        _planDivider.Background = _dividerBrush;
        _planNxHeader.Foreground = _mutedText;
        _planNxName.Foreground = _primaryText;
        _planNxDesc.Foreground = _mutedText;
        _planNxPhase.Foreground = _mutedText;

        _bottomNote.Foreground = _mutedText;

        UpdateSegmentedSelection(_modeButtons, _vm?.SrcModeKey ?? "off");
        UpdateSegmentedSelection(_qualityButtons, _vm?.SrcQualityKey ?? "transparent");
        UpdateSegmentedSelection(_chartModeButtons, _showImpulseMode ? "imp" : "mag");
    }

    private void UpdateSegmentedSelection(List<Button> buttons, string activeKey)
    {
        foreach (var btn in buttons)
        {
            bool isSelected = string.Equals(btn.Tag?.ToString(), activeKey, StringComparison.OrdinalIgnoreCase);
            btn.Background = isSelected ? _segSelectedBg : Brushes.Transparent;
            btn.BorderBrush = isSelected ? _segSelectedBorder : Brushes.Transparent;
            btn.BorderThickness = new Thickness(isSelected ? 1 : 0);
            btn.Foreground = isSelected ? _segSelectedFg : _mutedText;
            btn.FontWeight = isSelected ? FontWeight.Bold : FontWeight.Medium;
        }
    }

    private void UpdateAdvancedChevron(bool expanded)
    {
        _toggleAdvancedChevron.Data = Geometry.Parse(expanded
            ? "M7.41,15.41 L12,10.83 L16.59,15.41 L18,14 L12,8 L6,14 L7.41,15.41 Z"
            : "M7.41,8.58 L12,13.17 L16.59,8.58 L18,10 L12,16 L6,10 L7.41,8.58 Z");
    }

    private void SyncControlsFromVm()
    {
        if (_vm == null) return;
        _syncingUi = true;
        try
        {
            _abCompareCheck.IsChecked = _vm.SrcAbCompare;
            UpdateSegmentedSelection(_modeButtons, _vm.SrcModeKey);
            UpdateSegmentedSelection(_qualityButtons, _vm.SrcQualityKey);
            SelectComboById(_f1xCombo, _vm.SelectedFilter1x?.Id ?? "furina-gauss-long");
            SelectComboById(_fnxCombo, _vm.SelectedFilterNx?.Id ?? "furina-hb");
            SelectComboById(_computeCombo, _vm.SrcComputeKey);
            SelectComboById(_ditherCombo, _vm.SrcDitherKey);
            _advancedPanel.IsVisible = _vm.SrcAdvancedExpanded;
            UpdateAdvancedChevron(_vm.SrcAdvancedExpanded);
        }
        finally
        {
            _syncingUi = false;
        }
    }

    private static void SelectComboById(ComboBox combo, string id)
    {
        foreach (var obj in combo.Items)
        {
            if (obj is SrcChoiceItem c && string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedItem = c;
                return;
            }
        }
        if (combo.Items.Count > 0) combo.SelectedIndex = 0;
    }

    private void RefreshState()
    {
        string mode = _vm?.SrcModeKey ?? "off";
        string quality = _vm?.SrcQualityKey ?? "transparent";
        bool enabled = (_vm?.ResamplerEnabled ?? false) && !string.Equals(mode, "off", StringComparison.OrdinalIgnoreCase);

        var telemetry = _vm?.GetSrcTelemetry();
        int inputRate = telemetry != null && telemetry.SourceSampleRate > 0
            ? telemetry.SourceSampleRate
            : (_vm?.SrcDisplaySourceSampleRate ?? 44100);

        int customRate = _vm?.SrcCustomRateIndex switch
        {
            0 => 48000,
            1 => 96000,
            3 => 384000,
            _ => 192000
        };
        int desiredRate = enabled ? FurinaSrcCatalog.ResolveTargetSampleRate(inputRate, mode, customRate) : inputRate;
        int liveTargetRate = enabled && telemetry != null && telemetry.OutputDeviceSampleRate > 0
            ? telemetry.OutputDeviceSampleRate
            : desiredRate;

        bool abBypass = _vm?.SrcAbCompare ?? false;

        if (!enabled)
        {
            _statusDot.Fill = _mutedText;
            _statusText.Text = Loc.T("原生直通");
            _srcRateText.Text = $"{inputRate / 1000.0:0.#} kHz";
            _dstRateText.Text = "--";
            _ratioBadge.Text = "";
            _stepValues[0].Text = Loc.T("关闭");
            _stepValues[2].Text = "--";
            _filterSlotValue.Text = "Standby";
            _fallbackNoticeText.IsVisible = false;
        }
        else
        {
            _statusDot.Fill = abBypass ? _warnAmber : _successGreen;
            _statusText.Text = abBypass
                ? Loc.T("A/B 盲听对比 · 标准线性直通")
                : Loc.T("升频激活") + (telemetry != null ? $" · {telemetry.StageSummary}" : "");
            _srcRateText.Text = $"{inputRate / 1000.0:0.#} kHz";
            _dstRateText.Text = $"{liveTargetRate / 1000.0:0.#} kHz";

            double ratio = (double)liveTargetRate / Math.Max(1, inputRate);
            _ratioBadge.Text = $"×{ratio:0.##}";

            _stepValues[0].Text = mode switch
            {
                "compatibility48" => Loc.T("48 kHz 兼容"),
                "family2x" => "2x PCM",
                "family4x" => "4x PCM",
                "family8x" => "8x Ultra",
                _ => $"{liveTargetRate / 1000.0:0.#}k Custom"
            };
            _stepValues[2].Text = $"{ratio:0.##}x · {telemetry?.StageCount ?? 1} Stage";

            string activeId = inputRate < 50000
                ? (_vm?.SelectedFilter1x?.Id ?? "furina-gauss-long")
                : (_vm?.SelectedFilterNx?.Id ?? "furina-hb");
            var spec = FurinaSrcCatalog.GetProfile(activeId);
            string slotPrefix = inputRate < 50000 ? "1X" : "NX";
            _filterSlotValue.Text = $"{slotPrefix} · {spec.Id.ToUpperInvariant()}";

            if (telemetry != null && telemetry.IsFallbackRate)
            {
                _fallbackNoticeText.Text = Loc.F("硬件上限协商至 {0:0.#} kHz", liveTargetRate / 1000.0);
                _fallbackNoticeText.IsVisible = true;
            }
            else
            {
                _fallbackNoticeText.IsVisible = false;
            }
        }

        int simdBits = telemetry?.SimdWidthBits > 0
            ? telemetry.SimdWidthBits
            : (global::System.Numerics.Vector.IsHardwareAccelerated ? global::System.Numerics.Vector<float>.Count * 32 : 32);
        var qualEnum = FurinaSrcCatalog.ParseQuality(quality);
        string f1xId = _vm?.SelectedFilter1x?.Id ?? "furina-gauss-long";
        string fnxId = _vm?.SelectedFilterNx?.Id ?? "furina-hb";
        int sampleTaps = telemetry != null && telemetry.TotalTaps > 0
            ? telemetry.TotalTaps
            : FurinaSrcCatalog.ResolveRuntimeTapCount(FurinaSrcCatalog.GetProfile(f1xId), qualEnum, 0);

        _precisionValue.Text = qualEnum switch
        {
            FurinaSrcQualityProfile.Balanced => $"Furina FIR Balanced · {sampleTaps} Taps",
            FurinaSrcQualityProfile.LowLatency => $"Furina FIR Realtime · {sampleTaps} Taps",
            _ => $"Furina FIR Reference · {sampleTaps} Taps"
        };
        _precisionSubValue.Text = telemetry != null && telemetry.Active
            ? $"{telemetry.ProcessTimeMs:F2} ms · {Math.Max(0, 100.0 - telemetry.CpuLoadPercent):F0}% Headroom · {simdBits}-bit SIMD"
            : $"{simdBits}-bit Vector<float> · ECHO 42-Filter";

        _stepValues[1].Text = quality switch
        {
            "balanced" => "Balanced",
            "lowLatency" => "Low latency",
            _ => "Transparent"
        };

        bool isMt = _vm?.SrcMultiThread ?? false;
        _stepValues[3].Text = isMt ? $"{simdBits}-bit SIMD Multi-Thread" : $"{simdBits}-bit SIMD Vector<float>";

        string ditherKey = _vm?.SrcDitherKey ?? "off";
        _ditherSlotValue.Text = ditherKey switch
        {
            "tpdf" => "TPDF 24-bit",
            "highpass-tpdf" => "HP-TPDF",
            "ns-5" => "NS-5 (5阶整形)",
            "ns-9" => "NS-9 (9阶整形)",
            "ultra-shaped" => "Ultra-Shaped",
            _ => Loc.T("关闭")
        };

        _modeHintText.Text = mode switch
        {
            "compatibility48" => Loc.T("将 PCM 固定转换到 48 kHz，适合只接受 48 kHz 的独占耳机或声卡；默认关闭。"),
            "family2x" => Loc.T("44.1k 家族升到 88.2k，48k 家族升到 96k（多相 2x 级联）。"),
            "family4x" => Loc.T("44.1k 家族升到 176.4k，48k 家族升到 192k（4x 两级联 FIR）。"),
            "family8x" => Loc.T("实验档：44.1k 家族升到 352.8k，48k 家族升到 384k（8x 三级联；若 DAC 不支持则自动降阶协商）。"),
            _ => Loc.T("保持源采样率，Bit-perfect 条件不受 FurinaPlayer SRC 影响。")
        };

        _qualityHintText.Text = quality switch
        {
            "balanced" => Loc.T("均衡级多相 FIR 档位，兼顾低延迟、温和 CPU 负载与高阻带抑制。"),
            "lowLatency" => Loc.T("降低 SRC 开销，适合低延迟输出。"),
            _ => Loc.T("全精度多相级联参考档，优先极低通带波纹、零染色与极限阻带抑制。")
        };

        var spec1x = FurinaSrcCatalog.GetProfile(f1xId, "furina-gauss-long");
        var specNx = FurinaSrcCatalog.GetProfile(fnxId, "furina-hb");
        _f1xHintText.Text = $"{spec1x.Description} ({spec1x.AttenuationDb:F0} dB · {(spec1x.Phase == FurinaSrcPhaseType.Minimum ? "Zero Pre-Ring MP" : "Linear Phase")})";
        _fnxHintText.Text = $"{specNx.Description} ({specNx.AttenuationDb:F0} dB · {(specNx.Phase == FurinaSrcPhaseType.Minimum ? "MP" : "LP")})";

        _computeHintText.Text = isMt
            ? $"启用 {simdBits}-bit SIMD 向量指令 + 左右声道并发执行，适合 352.8k/384k 高倍率级联。"
            : $"启用硬件 {simdBits}-bit SIMD (Vector<float>) 零堆分配单周期点积，稳定低发热且无线程切换抖动。";

        _ditherHintText.Text = ditherKey switch
        {
            "tpdf" => "24-bit 标准三角分布抖动，彻底打散极微弱信号下的量化谐波失真。",
            "highpass-tpdf" => "1 阶高通噪声整形：将极微弱抖动能量推向 15 kHz 以上人耳不敏感区。",
            "ns-5" => "5 阶 Wannamaker 心理声学噪声整形，在 1-5 kHz 敏感带压低本底噪至 <-150 dB。",
            "ns-9" => "9 阶 Fletcher-Munson 曲线深度噪声整形，提供母带参照级超低听感噪底。",
            "ultra-shaped" => "专为 88.2k-384k 高采样 DAC 调制器调校的超频段 9 阶复合噪声整形。",
            _ => "保持 Float32 链无损直出：默认关闭，避免对 32-bit DAC 施加冗余加噪。"
        };

        bool is1xActive = inputRate < 50000;
        _plan1xStatus.Text = is1xActive ? Loc.T("· 当前激活") : Loc.T("· 首级待命");
        _plan1xStatus.Foreground = is1xActive ? _successGreen : _mutedText;

        bool nxActive = !is1xActive || (enabled && liveTargetRate > inputRate * 2);
        _planNxStatus.Text = !is1xActive
            ? Loc.T("· 当前激活")
            : (nxActive ? Loc.T("· 多级联激活") : Loc.T("· 级联待命"));
        _planNxStatus.Foreground = nxActive ? _successGreen : _mutedText;
    }

    private void UpdateChartAndPlan()
    {
        int inputRate = _vm?.SrcDisplaySourceSampleRate ?? 44100;
        var quality = FurinaSrcCatalog.ParseQuality(_vm?.SrcQualityKey);
        string f1xId = FurinaSrcCatalog.NormalizeProfileId(_vm?.SelectedFilter1x?.Id, "furina-gauss-long");
        string fnxId = FurinaSrcCatalog.NormalizeProfileId(_vm?.SelectedFilterNx?.Id, "furina-hb");

        var spec1x = FurinaSrcCatalog.GetProfile(f1xId, "furina-gauss-long");
        var specNx = FurinaSrcCatalog.GetProfile(fnxId, "furina-hb");

        _plan1xName.Text = spec1x.DisplayName;
        _planNxName.Text = specNx.DisplayName;
        _plan1xDesc.Text = spec1x.Description;
        _planNxDesc.Text = specNx.Description;
        _plan1xPhase.Text = $"{(spec1x.Phase == FurinaSrcPhaseType.Minimum ? "Minimum phase" : "Linear phase")} · {FurinaSrcCatalog.ResolveRuntimeTapCount(spec1x, quality, 0)} taps · {spec1x.AttenuationDb:F0} dB";
        _planNxPhase.Text = $"{(specNx.Phase == FurinaSrcPhaseType.Minimum ? "Minimum phase" : "Linear phase")} · {FurinaSrcCatalog.ResolveRuntimeTapCount(specNx, quality, 1)} taps · {specNx.AttenuationDb:F0} dB";

        var activeSpec = inputRate < 50000 ? spec1x : specNx;
        var analysis = FurinaSrcCatalog.AnalyzeFilter(activeSpec.Id, quality, inputRate);

        _analysisFilterName.Text = $"{activeSpec.DisplayName} ({activeSpec.Id})";
        _statPills[0].Text.Text = activeSpec.Phase == FurinaSrcPhaseType.Minimum ? "Minimum phase (Zero Pre-Ring)" : "Linear phase";
        _statPills[1].Text.Text = $"{analysis.AnalyzedTaps} Taps";
        _statPills[2].Text.Text = $"-{analysis.StopbandAttenuationDb:F0} dB";
        _statPills[3].Text.Text = $"{analysis.GroupDelayMsAt44k:F2} ms";

        _chartCanvas.UpdateAnalysis(analysis, activeSpec.Phase, inputRate, _showImpulseMode);
    }
}
