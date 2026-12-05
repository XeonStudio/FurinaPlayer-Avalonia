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
using Avalonia.Threading;
using FurinaPlayer.Avalonia.Services;
using FurinaPlayer.Avalonia.ViewModels;

namespace FurinaPlayer.Avalonia.Controls;

/// <summary>
/// Dynamic 2x2 Channel Matrix signal-flow visualizer canvas,
/// drawing input/output L/R nodes, coefficient-weighted connection paths
/// (solid indigo for positive, dashed crimson for negative/phase-inverted, hairline gray for zero),
/// centered coefficient capsule badges, and input->output summary captions.
/// </summary>
public sealed class ChannelMatrixSignalCanvas : Control
{
    private double _l2l = 1.0;
    private double _r2l;
    private double _l2r;
    private double _r2r = 1.0;
    private bool _enabled;

    public ChannelMatrixSignalCanvas()
    {
        ClipToBounds = true;
    }

    public void UpdateCoefficients(bool enabled, double l2l, double r2l, double l2r, double r2r)
    {
        _enabled = enabled;
        _l2l = Math.Clamp(l2l, -2.0, 2.0);
        _r2l = Math.Clamp(r2l, -2.0, 2.0);
        _l2r = Math.Clamp(l2r, -2.0, 2.0);
        _r2r = Math.Clamp(r2r, -2.0, 2.0);
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        double w = Bounds.Width;
        double h = Bounds.Height;
        if (w < 140 || h < 130) return;

        bool isLight = ThemeService.IsLightTheme;
        double inX = Math.Round(w * 0.21);
        double outX = Math.Round(w * 0.79);
        double topY = Math.Round(h * 0.30);
        double botY = Math.Round(h * 0.69);
        const double nodeRadius = 18.0;

        var headerTf = new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);
        var nodeTf = new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Bold);
        var badgeTf = new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);
        var footerTf = new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Medium);

        IBrush mutedText = Brush.Parse(isLight ? "#64748B" : "#94A3B8");
        IBrush indigoBrush = Brush.Parse(isLight ? "#6366F1" : "#818CF8");
        IBrush indigoText = Brush.Parse(isLight ? "#4F46E5" : "#A5B4FC");
        IBrush redBrush = Brush.Parse(isLight ? "#EF4444" : "#F87171");
        IBrush zeroLineBrush = Brush.Parse(isLight ? "#CBD5E1" : "#334155");
        IBrush zeroTextBrush = Brush.Parse(isLight ? "#64748B" : "#94A3B8");
        IBrush pillBg = Brush.Parse(isLight ? "#F8FAFC" : "#1E293B");
        IBrush nodeFill = Brush.Parse(isLight ? "#F1F5FF" : "#246366F1");
        IBrush nodeBorder = Brush.Parse(isLight ? "#818CF8" : "#818CF8");
        IBrush nodeLetterBrush = Brush.Parse(isLight ? "#1E293B" : "#F8FAFC");

        // Column captions ("输入" / "输出")
        DrawCenteredText(context, "输入", headerTf, 11.5, mutedText, new Point(inX, topY - 34));
        DrawCenteredText(context, "输出", headerTf, 11.5, mutedText, new Point(outX, topY - 34));

        var pInL = new Point(inX + nodeRadius, topY);
        var pInR = new Point(inX + nodeRadius, botY);
        var pOutL = new Point(outX - nodeRadius, topY);
        var pOutR = new Point(outX - nodeRadius, botY);

        var connections = new (Point Start, Point End, double Coef, double BadgeT)[]
        {
            (pInL, pOutL, _l2l, 0.50),
            (pInR, pOutL, _r2l, 0.68),
            (pInL, pOutR, _l2r, 0.68),
            (pInR, pOutR, _r2r, 0.50)
        };

        // Pass 1: near-zero hairline connections underneath
        foreach (var (s, e, coef, _) in connections)
        {
            if (Math.Abs(coef) <= 0.005)
            {
                context.DrawLine(new Pen(zeroLineBrush, 1.0), s, e);
            }
        }

        // Pass 2: active positive / negative weighted connections
        var negDash = new DashStyle(new[] { 6.0, 4.0 }, 0.0);
        double activeAlphaScale = _enabled ? 1.0 : 0.78;
        foreach (var (s, e, coef, _) in connections)
        {
            double abs = Math.Abs(coef);
            if (abs <= 0.005) continue;

            double thickness = Math.Clamp(1.5 + Math.Min(abs, 2.0) * 2.5, 1.5, 6.5);
            Color baseColor = coef > 0
                ? (isLight ? Color.FromRgb(99, 102, 241) : Color.FromRgb(129, 140, 248))
                : (isLight ? Color.FromRgb(239, 68, 68) : Color.FromRgb(248, 113, 113));
            byte alpha = (byte)Math.Round(235 * activeAlphaScale);
            var linePen = new Pen(
                new SolidColorBrush(Color.FromArgb(alpha, baseColor.R, baseColor.G, baseColor.B)),
                thickness,
                dashStyle: coef < 0 ? negDash : null,
                lineCap: PenLineCap.Round);
            context.DrawLine(linePen, s, e);
        }

        // Pass 3: input & output nodes
        DrawNode(context, new Point(inX, topY), nodeRadius, "L", nodeFill, nodeBorder, nodeLetterBrush, nodeTf);
        DrawNode(context, new Point(inX, botY), nodeRadius, "R", nodeFill, nodeBorder, nodeLetterBrush, nodeTf);
        DrawNode(context, new Point(outX, topY), nodeRadius, "L", nodeFill, nodeBorder, nodeLetterBrush, nodeTf);
        DrawNode(context, new Point(outX, botY), nodeRadius, "R", nodeFill, nodeBorder, nodeLetterBrush, nodeTf);

        // Pass 4: floating coefficient capsules cleanly above lines
        foreach (var (s, e, coef, t) in connections)
        {
            double cx = s.X + (e.X - s.X) * t;
            double cy = s.Y + (e.Y - s.Y) * t;
            string label = coef.ToString("0.00", CultureInfo.InvariantCulture);

            IBrush borderBrush;
            IBrush textBrush;
            if (Math.Abs(coef) <= 0.005)
            {
                borderBrush = zeroLineBrush;
                textBrush = zeroTextBrush;
            }
            else if (coef > 0)
            {
                borderBrush = indigoBrush;
                textBrush = indigoText;
            }
            else
            {
                borderBrush = redBrush;
                textBrush = redBrush;
            }

            const double pillW = 46.0;
            const double pillH = 22.0;
            var rect = new Rect(cx - pillW * 0.5, cy - pillH * 0.5, pillW, pillH);
            context.DrawRectangle(pillBg, new Pen(borderBrush, 1.0), new RoundedRect(rect, 11.0));
            DrawCenteredText(context, label, badgeTf, 10.5, textBrush, new Point(cx, cy));
        }

        // Bottom output equation summaries aligned cleanly below L / R columns
        double footerY = botY + 34;
        DrawCenteredText(
            context,
            $"L → L {_l2l:0.00} · R → L {_r2l:0.00}",
            footerTf,
            11.0,
            mutedText,
            new Point(inX + 26, footerY));
        DrawCenteredText(
            context,
            $"L → R {_l2r:0.00} · R → R {_r2r:0.00}",
            footerTf,
            11.0,
            mutedText,
            new Point(outX - 26, footerY));
    }

    private static void DrawNode(
        DrawingContext ctx,
        Point center,
        double radius,
        string letter,
        IBrush fill,
        IBrush border,
        IBrush textBrush,
        Typeface tf)
    {
        ctx.DrawEllipse(fill, new Pen(border, 1.5), center, radius, radius);
        DrawCenteredText(ctx, letter, tf, 13.5, textBrush, center);
    }

    private static void DrawCenteredText(
        DrawingContext ctx,
        string text,
        Typeface tf,
        double size,
        IBrush brush,
        Point center)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, tf, size, brush);
        ctx.DrawText(ft, new Point(center.X - ft.Width * 0.5, center.Y - ft.Height * 0.5));
    }
}

/// <summary>
/// Full 2x2 Channel Matrix workbench (1:1 port of WinUI 3 DspPage.ChannelMatrix),
/// featuring dynamic signal-flow visualization, left/right peak gain & phase telemetry,
/// 7 instant routing presets, 4 double-tap-to-reset coefficient sliders (-2.00..+2.00) with ± sign-invert buttons,
/// draft/apply workflow, and dual White-Acrylic / Liquid-Glass theming.
/// </summary>
public sealed class ChannelMatrixWorkbenchControl : UserControl
{
    private DspViewModel? _vm;
    private bool _suppressUiEvents;

    private sealed record MatrixPresetSpec(
        string Label,
        bool EnableOnApply,
        double L2L,
        double R2L,
        double L2R,
        double R2R);

    private static readonly MatrixPresetSpec[] Presets =
    {
        new("标准直通", false, 1.00, 0.00, 0.00, 1.00),
        new("立体声互换", true, 0.00, 1.00, 1.00, 0.00),
        new("单声道混音", true, 0.50, 0.50, 0.50, 0.50),
        new("仅保留左", true, 1.00, 0.00, 1.00, 0.00),
        new("仅保留右", true, 0.00, 1.00, 0.00, 1.00),
        new("中置抵消 (侧声道提取)", true, 1.00, -1.00, -1.00, 1.00),
        new("右声道反相", true, 1.00, 0.00, 0.00, -1.00)
    };

    // Draft coefficients & enable flag
    private bool _draftEnabled;
    private double _draftL2L = 1.0;
    private double _draftR2L;
    private double _draftL2R;
    private double _draftR2R = 1.0;

    // Theme element tracking
    private readonly List<Border> _cardBorders = new();
    private readonly List<Border> _softBorders = new();
    private readonly List<Border> _dividerLines = new();
    private readonly List<TextBlock> _primaryTexts = new();
    private readonly List<TextBlock> _secondaryTexts = new();
    private readonly List<TextBlock> _mutedTexts = new();
    private readonly List<(Button Btn, TextBlock Text, MatrixPresetSpec Spec)> _presetButtons = new();
    private readonly List<(Button Btn, TextBlock Label)> _invertButtons = new();
    private readonly List<(Slider Slider, TextBlock ValueText, double DefaultVal)> _coefSlots = new();
    private readonly List<(Button Btn, PathIcon Icon, TextBlock Text)> _resetButtons = new();
    private readonly List<(Button Btn, PathIcon Icon, TextBlock Text)> _applyButtons = new();

    private TextBlock _eyebrowText = null!;
    private TextBlock _headerGainText = null!;
    private TextBlock _headerSafetyText = null!;
    private Border _paramModelBadge = null!;
    private TextBlock _paramModelText = null!;

    private Button _btnPowerToggle = null!;
    private PathIcon _powerIcon = null!;
    private TextBlock _powerText = null!;

    private ChannelMatrixSignalCanvas _signalCanvas = null!;
    private TextBlock _leftPeakText = null!;
    private TextBlock _rightPeakText = null!;
    private TextBlock _phaseStateText = null!;
    private Border _safetyPill = null!;
    private TextBlock _safetyPillText = null!;
    private TextBlock _footerWarningText = null!;

    private Slider _sliderL2L = null!;
    private Slider _sliderR2L = null!;
    private Slider _sliderL2R = null!;
    private Slider _sliderR2R = null!;
    private TextBlock _valL2L = null!;
    private TextBlock _valR2L = null!;
    private TextBlock _valL2R = null!;
    private TextBlock _valR2R = null!;

    private DispatcherTimer? _appliedFeedbackTimer;
    private bool _showingAppliedFeedback;

    public ChannelMatrixWorkbenchControl()
    {
        BuildUi();
        ApplyThemePalette();
        RefreshVisuals();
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
        ThemeService.ThemeChanged -= OnThemeChanged;
        _appliedFeedbackTimer?.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    private void OnThemeChanged(string _)
    {
        Dispatcher.UIThread.Post(() =>
        {
            ApplyThemePalette();
            RefreshVisuals();
        });
    }

    public void BindViewModel(DspViewModel? vm)
    {
        if (ReferenceEquals(_vm, vm))
        {
            SyncFromVm();
            return;
        }

        if (_vm != null)
        {
            _vm.PropertyChanged -= OnVmPropertyChanged;
            _vm.ChannelMatrixStateSynced -= OnVmMatrixSynced;
        }

        _vm = vm;
        if (_vm != null)
        {
            _vm.PropertyChanged += OnVmPropertyChanged;
            _vm.ChannelMatrixStateSynced += OnVmMatrixSynced;
            SyncFromVm();
        }
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DspViewModel.ChannelMatrixCustomEnabled)
            or nameof(DspViewModel.ChannelMatrixPresetIndex)
            or nameof(DspViewModel.MatrixL2L)
            or nameof(DspViewModel.MatrixR2L)
            or nameof(DspViewModel.MatrixL2R)
            or nameof(DspViewModel.MatrixR2R))
        {
            SyncFromVm();
        }
    }

    private void OnVmMatrixSynced()
    {
        Dispatcher.UIThread.Post(SyncFromVm);
    }

    public void RefreshVisuals()
    {
        _suppressUiEvents = true;
        try
        {
            _sliderL2L.Value = _draftL2L;
            _sliderR2L.Value = _draftR2L;
            _sliderL2R.Value = _draftL2R;
            _sliderR2R.Value = _draftR2R;
        }
        finally
        {
            _suppressUiEvents = false;
        }

        _valL2L.Text = _draftL2L.ToString("0.00", CultureInfo.InvariantCulture);
        _valR2L.Text = _draftR2L.ToString("0.00", CultureInfo.InvariantCulture);
        _valL2R.Text = _draftL2R.ToString("0.00", CultureInfo.InvariantCulture);
        _valR2R.Text = _draftR2R.ToString("0.00", CultureInfo.InvariantCulture);

        double leftPeak = Math.Abs(_draftL2L) + Math.Abs(_draftR2L);
        double rightPeak = Math.Abs(_draftL2R) + Math.Abs(_draftR2R);
        double maxPeak = Math.Max(leftPeak, rightPeak);
        bool hasInversion = _draftL2L < -0.005 || _draftR2L < -0.005 || _draftL2R < -0.005 || _draftR2R < -0.005;
        bool hasRisk = maxPeak > 1.001;

        _headerGainText.Text = FormatPeakText(maxPeak);
        _leftPeakText.Text = FormatPeakText(leftPeak);
        _rightPeakText.Text = FormatPeakText(rightPeak);

        bool isLight = ThemeService.IsLightTheme;
        IBrush emeraldText = Brush.Parse(isLight ? "#059669" : "#34D399");
        IBrush amberText = Brush.Parse(isLight ? "#D97706" : "#FBBF24");
        IBrush redText = Brush.Parse(isLight ? "#DC2626" : "#F87171");
        IBrush primaryText = Brush.Parse(isLight ? "#0F172A" : "#F8FAFC");
        IBrush indigoText = Brush.Parse(isLight ? "#4F46E5" : "#A5B4FC");

        _headerSafetyText.Text = hasRisk ? "电平放大风险" : "安全线性增益";
        _headerSafetyText.Foreground = hasRisk ? amberText : emeraldText;

        _phaseStateText.Text = hasInversion ? "含反相" : "同相";
        _phaseStateText.Foreground = hasInversion ? redText : primaryText;

        _safetyPillText.Text = hasRisk ? "电平放大风险 (满刻度可能削波)" : "安全线性增益";
        _safetyPillText.Foreground = hasRisk ? amberText : emeraldText;
        _safetyPill.Background = Brush.Parse(hasRisk
            ? (isLight ? "#FEF3C7" : "#24F59E0B")
            : (isLight ? "#ECFDF5" : "#2210B981"));
        _safetyPill.BorderBrush = Brush.Parse(hasRisk
            ? (isLight ? "#FCD34D" : "#55FBBF24")
            : (isLight ? "#A7F3D0" : "#5534D399"));

        // Color individual readout badges (red if negative phase, indigo otherwise)
        foreach (var (_, valTb, _) in _coefSlots)
        {
            double v = double.TryParse(valTb.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
                ? parsed : 0.0;
            valTb.Foreground = v < -0.005 ? redText : indigoText;
        }

        // Power toggle visuals
        _powerText.Text = _draftEnabled ? "声道矩阵已开启" : "声道矩阵已旁路";
        UpdatePowerToggleTheme(isLight);

        // Signal flow canvas
        _signalCanvas.UpdateCoefficients(_draftEnabled, _draftL2L, _draftR2L, _draftL2R, _draftR2R);

        // Highlight active preset pill
        UpdatePresetHighlights(isLight);

        // Apply button label state
        string applyText = _showingAppliedFeedback ? "已应用" : "应用参数";
        foreach (var (_, _, tb) in _applyButtons)
        {
            tb.Text = applyText;
        }
    }

    private void SyncFromVm()
    {
        if (_vm == null) return;
        _draftEnabled = _vm.ChannelMatrixCustomEnabled;
        _draftL2L = _vm.MatrixL2L;
        _draftR2L = _vm.MatrixR2L;
        _draftL2R = _vm.MatrixL2R;
        _draftR2R = _vm.MatrixR2R;
        RefreshVisuals();
    }

    private void PushDraft(bool persist, bool showAppliedFeedback = false)
    {
        if (showAppliedFeedback)
        {
            TriggerAppliedFeedback();
        }
        RefreshVisuals();
        _vm?.ApplyChannelMatrixConfiguration(
            _draftEnabled,
            _draftL2L,
            _draftR2L,
            _draftL2R,
            _draftR2R,
            persist);
    }

    private void TriggerAppliedFeedback()
    {
        _showingAppliedFeedback = true;
        _appliedFeedbackTimer?.Stop();
        _appliedFeedbackTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1600) };
        _appliedFeedbackTimer.Tick += (_, _) =>
        {
            _appliedFeedbackTimer?.Stop();
            _showingAppliedFeedback = false;
            RefreshVisuals();
        };
        _appliedFeedbackTimer.Start();
    }

    private void ResetToIdentity()
    {
        _draftEnabled = false;
        _draftL2L = 1.0;
        _draftR2L = 0.0;
        _draftL2R = 0.0;
        _draftR2R = 1.0;
        _showingAppliedFeedback = false;
        _appliedFeedbackTimer?.Stop();
        PushDraft(persist: true);
    }

    private static string FormatPeakText(double peak)
    {
        if (peak <= 0.0001) return "0.00× · -∞ dB";
        double db = 20.0 * Math.Log10(peak);
        if (Math.Abs(db) < 0.05) return $"{peak:0.00}× · +0.0 dB";
        return $"{peak:0.00}× · {db:+0.0;-0.0;+0.0} dB";
    }

    private void BuildUi()
    {
        var root = new StackPanel
        {
            Spacing = 14,
            Margin = new Thickness(4, 2, 4, 12)
        };

        // ── Row 0: Header & Top Action Toolbar ──
        var headerGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };

        var titleLeft = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        _eyebrowText = new TextBlock
        {
            Text = "FurinaPlayer Spatial Workbench",
            FontSize = 11.5,
            FontWeight = FontWeight.SemiBold
        };
        _mutedTexts.Add(_eyebrowText);
        titleLeft.Children.Add(_eyebrowText);

        var mainTitle = new TextBlock
        {
            Text = "声道矩阵",
            FontSize = 24,
            FontWeight = FontWeight.Bold
        };
        _primaryTexts.Add(mainTitle);
        titleLeft.Children.Add(mainTitle);

        var subtitle = new TextBlock
        {
            Text = "自定义 2x2 声道混音与相位矩阵，支持左右互换、反相抵消、单声道相加及精细系数加权。",
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap
        };
        _mutedTexts.Add(subtitle);
        titleLeft.Children.Add(subtitle);
        Grid.SetColumn(titleLeft, 0);
        headerGrid.Children.Add(titleLeft);

        var topRightToolbar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        var gainStack = new StackPanel
        {
            Spacing = 1,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0)
        };
        _headerGainText = new TextBlock
        {
            Text = "1.00× · +0.0 dB",
            FontSize = 15,
            FontWeight = FontWeight.Bold,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        _primaryTexts.Add(_headerGainText);
        gainStack.Children.Add(_headerGainText);

        _headerSafetyText = new TextBlock
        {
            Text = "安全线性增益",
            FontSize = 11,
            FontWeight = FontWeight.Medium,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        gainStack.Children.Add(_headerSafetyText);
        topRightToolbar.Children.Add(gainStack);

        _paramModelBadge = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(10, 5),
            VerticalAlignment = VerticalAlignment.Center
        };
        var modelRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
        var modelIcon = new PathIcon
        {
            Width = 11,
            Height = 11,
            Data = Geometry.Parse("M3,17V19H9V17H3M3,5V7H13V5H3M13,21V19H21V17H13V15H11V21H13M7,9V11H3V13H7V15H9V9H7M21,13V11H11V13H21M15,9H17V7H21V5H17V3H15V9Z")
        };
        _paramModelText = new TextBlock
        {
            Text = "PARAM MODEL",
            FontSize = 11,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _mutedTexts.Add(_paramModelText);
        modelRow.Children.Add(modelIcon);
        modelRow.Children.Add(_paramModelText);
        _paramModelBadge.Child = modelRow;
        _paramModelBadge.Tag = modelIcon;
        topRightToolbar.Children.Add(_paramModelBadge);

        // Power toggle button ("声道矩阵已旁路" / "声道矩阵已开启")
        _powerIcon = new PathIcon
        {
            Width = 13,
            Height = 13,
            Data = Geometry.Parse("M13,3H11V13H13V3M17.83,5.17L16.41,6.59C17.99,7.86 19,9.81 19,12A7,7 0 0,1 12,19A7,7 0 0,1 5,12C5,9.81 6.01,7.86 7.59,6.59L6.17,5.17C4.23,6.82 3,9.26 3,12A9,9 0 0,0 12,21A9,9 0 0,0 21,12C21,9.26 19.77,6.82 17.83,5.17Z")
        };
        _powerText = new TextBlock { Text = "声道矩阵已旁路", FontSize = 12, FontWeight = FontWeight.SemiBold };
        var powerInner = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        powerInner.Children.Add(_powerIcon);
        powerInner.Children.Add(_powerText);
        _btnPowerToggle = new Button
        {
            Content = powerInner,
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(12, 6),
            BorderThickness = new Thickness(1)
        };
        _btnPowerToggle.Click += (_, _) =>
        {
            _draftEnabled = !_draftEnabled;
            PushDraft(persist: true);
        };
        topRightToolbar.Children.Add(_btnPowerToggle);
        topRightToolbar.Children.Add(CreateResetButton());
        topRightToolbar.Children.Add(CreateApplyButton());

        Grid.SetColumn(topRightToolbar, 1);
        headerGrid.Children.Add(topRightToolbar);
        root.Children.Add(headerGrid);

        // ── Row 1: Hero Signal Flow Matrix Card ──
        var heroCard = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(20, 16)
        };
        _cardBorders.Add(heroCard);

        var heroStack = new StackPanel { Spacing = 10 };
        var heroHeader = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var heroTitleStack = new StackPanel { Spacing = 2 };
        var heroTitle = new TextBlock { Text = "信号流矩阵", FontSize = 15, FontWeight = FontWeight.Bold };
        _primaryTexts.Add(heroTitle);
        heroTitleStack.Children.Add(heroTitle);

        var heroSub = new TextBlock
        {
            Text = "线宽对应系数绝对值，虚线表示反相；数值为当前草稿系数。",
            FontSize = 11.5
        };
        _mutedTexts.Add(heroSub);
        heroTitleStack.Children.Add(heroSub);
        Grid.SetColumn(heroTitleStack, 0);
        heroHeader.Children.Add(heroTitleStack);

        var dimLabel = new TextBlock
        {
            Text = "2 × 2",
            FontSize = 12,
            FontWeight = FontWeight.Medium,
            VerticalAlignment = VerticalAlignment.Center
        };
        _mutedTexts.Add(dimLabel);
        Grid.SetColumn(dimLabel, 1);
        heroHeader.Children.Add(dimLabel);
        heroStack.Children.Add(heroHeader);

        var heroBody = new Grid { ColumnDefinitions = new ColumnDefinitions("*,1,230") };
        _signalCanvas = new ChannelMatrixSignalCanvas
        {
            MinHeight = 236,
            Height = 236,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        Grid.SetColumn(_signalCanvas, 0);
        heroBody.Children.Add(_signalCanvas);

        var heroDivider = new Border
        {
            Width = 1,
            Margin = new Thickness(16, 12),
            VerticalAlignment = VerticalAlignment.Stretch
        };
        _dividerLines.Add(heroDivider);
        Grid.SetColumn(heroDivider, 1);
        heroBody.Children.Add(heroDivider);

        var metricsStack = new StackPanel
        {
            Spacing = 14,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 4, 4, 4)
        };

        metricsStack.Children.Add(BuildMetricItem("左输出峰值增益", out _leftPeakText));
        metricsStack.Children.Add(BuildMetricItem("右输出峰值增益", out _rightPeakText));
        metricsStack.Children.Add(BuildMetricItem("相位状态", out _phaseStateText));

        _safetyPill = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 7),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        _safetyPillText = new TextBlock
        {
            Text = "安全线性增益",
            FontSize = 11.5,
            FontWeight = FontWeight.SemiBold
        };
        _safetyPill.Child = _safetyPillText;
        metricsStack.Children.Add(_safetyPill);

        Grid.SetColumn(metricsStack, 2);
        heroBody.Children.Add(metricsStack);
        heroStack.Children.Add(heroBody);
        heroCard.Child = heroStack;
        root.Children.Add(heroCard);

        // ── Row 2: Quick Presets Bar ──
        var presetsBlock = new StackPanel { Spacing = 8 };
        var presetsTitle = new TextBlock { Text = "快速预设", FontSize = 13.5, FontWeight = FontWeight.SemiBold };
        _primaryTexts.Add(presetsTitle);
        presetsBlock.Children.Add(presetsTitle);

        var presetsWrap = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var preset in Presets)
        {
            var tb = new TextBlock
            {
                Text = preset.Label,
                FontSize = 12,
                FontWeight = FontWeight.Medium,
                VerticalAlignment = VerticalAlignment.Center
            };
            var btn = new Button
            {
                Content = tb,
                CornerRadius = new CornerRadius(16),
                Padding = new Thickness(14, 7),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 8, 6)
            };
            var captured = preset;
            btn.Click += (_, _) =>
            {
                _draftEnabled = captured.EnableOnApply;
                _draftL2L = captured.L2L;
                _draftR2L = captured.R2L;
                _draftL2R = captured.L2R;
                _draftR2R = captured.R2R;
                PushDraft(persist: true);
            };
            _presetButtons.Add((btn, tb, preset));
            presetsWrap.Children.Add(btn);
        }
        presetsBlock.Children.Add(presetsWrap);
        root.Children.Add(presetsBlock);

        // ── Row 3: Parameter Controls (4 Coefficient Cards) ──
        var paramsOuterCard = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(18, 16)
        };
        _cardBorders.Add(paramsOuterCard);

        var paramsOuterStack = new StackPanel { Spacing = 14 };
        var paramsTitle = new TextBlock { Text = "参数控制", FontSize = 14.5, FontWeight = FontWeight.SemiBold };
        _primaryTexts.Add(paramsTitle);
        paramsOuterStack.Children.Add(paramsTitle);

        var cardsGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,12,*,12,*,12,*") };
        AddCoefCard(cardsGrid, 0, "输入 L → 输出 L", 1.0, out _sliderL2L, out _valL2L, v => _draftL2L = v, () => _draftL2L);
        AddCoefCard(cardsGrid, 2, "输入 R → 输出 L", 0.0, out _sliderR2L, out _valR2L, v => _draftR2L = v, () => _draftR2L);
        AddCoefCard(cardsGrid, 4, "输入 L → 输出 R", 0.0, out _sliderL2R, out _valL2R, v => _draftL2R = v, () => _draftL2R);
        AddCoefCard(cardsGrid, 6, "输入 R → 输出 R", 1.0, out _sliderR2R, out _valR2R, v => _draftR2R = v, () => _draftR2R);
        paramsOuterStack.Children.Add(cardsGrid);
        paramsOuterCard.Child = paramsOuterStack;
        root.Children.Add(paramsOuterCard);

        // ── Row 4: Bottom Operational Notes & Action Bar ──
        var footerGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(2, 2, 2, 0) };
        var notesStack = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        var noteLine = new TextBlock
        {
            Text = "编辑先进入草稿；点击应用后由原生主机平滑接管。图形由参数推导，处理事实在 Audio Core。",
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap
        };
        _mutedTexts.Add(noteLine);
        notesStack.Children.Add(noteLine);

        _footerWarningText = new TextBlock
        {
            Text = "矩阵系数绝对值之和大于 1.0 时可能存在电平放大风险，建议配合机架限幅器或前级增益使用。",
            FontSize = 11.5,
            FontWeight = FontWeight.Medium,
            TextWrapping = TextWrapping.Wrap
        };
        notesStack.Children.Add(_footerWarningText);
        Grid.SetColumn(notesStack, 0);
        footerGrid.Children.Add(notesStack);

        var bottomActions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 0, 0)
        };
        bottomActions.Children.Add(CreateResetButton());
        bottomActions.Children.Add(CreateApplyButton());
        Grid.SetColumn(bottomActions, 1);
        footerGrid.Children.Add(bottomActions);
        root.Children.Add(footerGrid);

        Content = root;
    }

    private StackPanel BuildMetricItem(string label, out TextBlock valueOut)
    {
        var sp = new StackPanel { Spacing = 2 };
        var lbl = new TextBlock { Text = label, FontSize = 11.5, FontWeight = FontWeight.Medium };
        _mutedTexts.Add(lbl);
        sp.Children.Add(lbl);

        valueOut = new TextBlock { Text = "1.00× · +0.0 dB", FontSize = 19, FontWeight = FontWeight.Bold };
        _primaryTexts.Add(valueOut);
        sp.Children.Add(valueOut);
        return sp;
    }

    private void AddCoefCard(
        Grid container,
        int colIndex,
        string title,
        double defaultValue,
        out Slider sliderOut,
        out TextBlock valueOut,
        Action<double> setDraft,
        Func<double> getDraft)
    {
        var card = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14, 12)
        };
        _softBorders.Add(card);

        var sp = new StackPanel { Spacing = 10 };
        var topRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };

        var titleTb = new TextBlock
        {
            Text = title,
            FontSize = 12.5,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _primaryTexts.Add(titleTb);
        Grid.SetColumn(titleTb, 0);
        topRow.Children.Add(titleTb);

        var rightGroup = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center
        };

        var valTb = new TextBlock
        {
            Text = defaultValue.ToString("0.00", CultureInfo.InvariantCulture),
            FontSize = 13.5,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };
        rightGroup.Children.Add(valTb);

        var pmText = new TextBlock
        {
            Text = "±",
            FontSize = 12,
            FontWeight = FontWeight.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var pmBtn = new Button
        {
            Content = pmText,
            Width = 24,
            Height = 24,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        pmBtn.Click += (_, _) =>
        {
            double cur = getDraft();
            if (Math.Abs(cur) <= 0.005) return;
            setDraft(Math.Round(-cur, 2));
            PushDraft(persist: false);
        };
        _invertButtons.Add((pmBtn, pmText));
        rightGroup.Children.Add(pmBtn);

        Grid.SetColumn(rightGroup, 1);
        topRow.Children.Add(rightGroup);
        sp.Children.Add(topRow);

        var slider = new Slider
        {
            Minimum = -2.0,
            Maximum = 2.0,
            Value = defaultValue,
            SmallChange = 0.01,
            LargeChange = 0.10,
            TickFrequency = 0.5,
            IsSnapToTickEnabled = false
        };
        slider.ValueChanged += (_, e) =>
        {
            if (_suppressUiEvents) return;
            setDraft(Math.Round(e.NewValue, 2));
            PushDraft(persist: false);
        };
        slider.DoubleTapped += (_, _) =>
        {
            setDraft(defaultValue);
            PushDraft(persist: false);
        };
        sp.Children.Add(slider);

        var hintTb = new TextBlock
        {
            Text = "双击滑杆重置默认",
            FontSize = 10.5,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        _mutedTexts.Add(hintTb);
        sp.Children.Add(hintTb);

        card.Child = sp;
        Grid.SetColumn(card, colIndex);
        container.Children.Add(card);

        sliderOut = slider;
        valueOut = valTb;
        _coefSlots.Add((slider, valTb, defaultValue));
    }

    private Button CreateResetButton()
    {
        var icon = new PathIcon
        {
            Width = 13,
            Height = 13,
            Data = Geometry.Parse("M12,5V1L7,6L12,11V7A6,6 0 0,1 18,13A6,6 0 0,1 12,19A6,6 0 0,1 6,13H4A8,8 0 0,0 12,21A8,8 0 0,0 20,13A8,8 0 0,0 12,5Z")
        };
        var text = new TextBlock { Text = "恢复直通", FontSize = 12, FontWeight = FontWeight.Medium };
        var inner = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        inner.Children.Add(icon);
        inner.Children.Add(text);
        var btn = new Button
        {
            Content = inner,
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(12, 6),
            BorderThickness = new Thickness(1)
        };
        btn.Click += (_, _) => ResetToIdentity();
        _resetButtons.Add((btn, icon, text));
        return btn;
    }

    private Button CreateApplyButton()
    {
        var icon = new PathIcon
        {
            Width = 13,
            Height = 13,
            Data = Geometry.Parse("M15,9H5V5H15M12,19A3,3 0 0,1 9,16A3,3 0 0,1 12,13A3,3 0 0,1 15,16A3,3 0 0,1 12,19M17,3H5C3.89,3 3,3.9 3,5V19A2,2 0 0,0 5,21H19A2,2 0 0,0 21,19V7L17,3Z")
        };
        var text = new TextBlock { Text = "应用参数", FontSize = 12, FontWeight = FontWeight.SemiBold };
        var inner = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        inner.Children.Add(icon);
        inner.Children.Add(text);
        var btn = new Button
        {
            Content = inner,
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(14, 6),
            BorderThickness = new Thickness(1)
        };
        btn.Click += (_, _) => PushDraft(persist: true, showAppliedFeedback: true);
        _applyButtons.Add((btn, icon, text));
        return btn;
    }

    private void UpdatePowerToggleTheme(bool isLight)
    {
        if (_draftEnabled)
        {
            _btnPowerToggle.Background = Brush.Parse(isLight ? "#ECFDF5" : "#2410B981");
            _btnPowerToggle.BorderBrush = Brush.Parse(isLight ? "#6EE7B7" : "#6634D399");
            IBrush activeFg = Brush.Parse(isLight ? "#059669" : "#34D399");
            _powerIcon.Foreground = activeFg;
            _powerText.Foreground = activeFg;
        }
        else
        {
            _btnPowerToggle.Background = Brush.Parse(isLight ? "#F8FAFC" : "#18FFFFFF");
            _btnPowerToggle.BorderBrush = Brush.Parse(isLight ? "#CBD5E1" : "#30FFFFFF");
            IBrush idleFg = Brush.Parse(isLight ? "#334155" : "#E2E8F0");
            _powerIcon.Foreground = Brush.Parse(isLight ? "#64748B" : "#94A3B8");
            _powerText.Foreground = idleFg;
        }
    }

    private void UpdatePresetHighlights(bool isLight)
    {
        const double eps = 0.005;
        IBrush activeBg = Brush.Parse(isLight ? "#EEF2FF" : "#2D6366F1");
        IBrush activeBorder = Brush.Parse(isLight ? "#818CF8" : "#818CF8");
        IBrush activeText = Brush.Parse(isLight ? "#4F46E5" : "#C7D2FE");

        IBrush idleBg = Brush.Parse(isLight ? "#F8FAFC" : "#16FFFFFF");
        IBrush idleBorder = Brush.Parse(isLight ? "#CBD5E1" : "#28FFFFFF");
        IBrush idleText = Brush.Parse(isLight ? "#334155" : "#CBD5E1");

        foreach (var (btn, tb, spec) in _presetButtons)
        {
            bool match = Math.Abs(_draftL2L - spec.L2L) < eps
                         && Math.Abs(_draftR2L - spec.R2L) < eps
                         && Math.Abs(_draftL2R - spec.L2R) < eps
                         && Math.Abs(_draftR2R - spec.R2R) < eps;
            btn.Background = match ? activeBg : idleBg;
            btn.BorderBrush = match ? activeBorder : idleBorder;
            tb.Foreground = match ? activeText : idleText;
            tb.FontWeight = match ? FontWeight.SemiBold : FontWeight.Medium;
        }
    }

    private void ApplyThemePalette()
    {
        bool isLight = ThemeService.IsLightTheme;

        var cardBg = Brush.Parse(isLight ? "#CCFFFFFF" : "#18FFFFFF");
        var cardBorder = Brush.Parse(isLight ? "#B8CBD5E1" : "#28FFFFFF");
        var softBg = Brush.Parse(isLight ? "#DDF8FAFC" : "#12FFFFFF");
        var softBorder = Brush.Parse(isLight ? "#CBD5E1" : "#24FFFFFF");
        var divBrush = Brush.Parse(isLight ? "#E2E8F0" : "#24FFFFFF");
        var primaryText = Brush.Parse(isLight ? "#0F172A" : "#F8FAFC");
        var secondaryText = Brush.Parse(isLight ? "#334155" : "#CBD5E1");
        var mutedText = Brush.Parse(isLight ? "#64748B" : "#94A3B8");
        var warnText = Brush.Parse(isLight ? "#D97706" : "#FBBF24");

        foreach (Border b in _cardBorders)
        {
            b.Background = cardBg;
            b.BorderBrush = cardBorder;
        }
        foreach (Border b in _softBorders)
        {
            b.Background = softBg;
            b.BorderBrush = softBorder;
        }
        foreach (Border d in _dividerLines)
        {
            d.Background = divBrush;
        }
        foreach (TextBlock tb in _primaryTexts) tb.Foreground = primaryText;
        foreach (TextBlock tb in _secondaryTexts) tb.Foreground = secondaryText;
        foreach (TextBlock tb in _mutedTexts) tb.Foreground = mutedText;

        _footerWarningText.Foreground = warnText;

        _paramModelBadge.Background = Brush.Parse(isLight ? "#F8FAFC" : "#18FFFFFF");
        _paramModelBadge.BorderBrush = Brush.Parse(isLight ? "#CBD5E1" : "#28FFFFFF");
        if (_paramModelBadge.Tag is PathIcon badgeIcon)
        {
            badgeIcon.Foreground = mutedText;
        }

        IBrush invertBg = Brush.Parse(isLight ? "#FFFFFF" : "#20FFFFFF");
        IBrush invertBorder = Brush.Parse(isLight ? "#CBD5E1" : "#34FFFFFF");
        foreach (var (btn, lbl) in _invertButtons)
        {
            btn.Background = invertBg;
            btn.BorderBrush = invertBorder;
            lbl.Foreground = secondaryText;
        }

        IBrush resetBg = Brush.Parse(isLight ? "#FFFFFF" : "#1AFFFFFF");
        IBrush resetBorder = Brush.Parse(isLight ? "#CBD5E1" : "#30FFFFFF");
        foreach (var (btn, icon, tb) in _resetButtons)
        {
            btn.Background = resetBg;
            btn.BorderBrush = resetBorder;
            icon.Foreground = mutedText;
            tb.Foreground = secondaryText;
        }

        IBrush applyBg = Brush.Parse(isLight ? "#4F46E5" : "#6366F1");
        IBrush applyBorder = Brush.Parse(isLight ? "#4338CA" : "#818CF8");
        IBrush applyFg = Brushes.White;
        foreach (var (btn, icon, tb) in _applyButtons)
        {
            btn.Background = applyBg;
            btn.BorderBrush = applyBorder;
            icon.Foreground = applyFg;
            tb.Foreground = applyFg;
        }

        UpdatePowerToggleTheme(isLight);
        UpdatePresetHighlights(isLight);
    }
}
