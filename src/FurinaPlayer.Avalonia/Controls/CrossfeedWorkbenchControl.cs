using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using FurinaPlayer.Avalonia.Services;
using FurinaPlayer.Avalonia.ViewModels;

namespace FurinaPlayer.Avalonia.Controls;

/// <summary>
/// Interactive side-channel frequency response canvas for Crossfeed (Mid/Side, Bauer BS2B, Chu Moy),
/// supporting draggable cutoff frequency (200..2000 Hz), ghost draft comparison curve,
/// dynamic dB floor scaling (-6..-24 dB), and Light/Dark theme awareness.
/// </summary>
public sealed class CrossfeedResponseCanvas : Control
{
    private double _amount = 0.35;
    private double _cutoffHz = 700.0;
    private string _model = "mid_side";

    private double _appliedAmount = 0.35;
    private double _appliedCutoffHz = 700.0;
    private string _appliedModel = "mid_side";
    private bool _isDirty;
    private bool _isDragging;

    public event Action<double>? CutoffDragged;

    public CrossfeedResponseCanvas()
    {
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.SizeWestEast);
    }

    public void UpdateParameters(
        double draftAmount,
        double draftCutoffHz,
        string draftModel,
        double appliedAmount,
        double appliedCutoffHz,
        string appliedModel,
        bool isDirty)
    {
        _amount = Math.Clamp(draftAmount, 0.0, 1.0);
        _cutoffHz = Math.Clamp(draftCutoffHz, 200.0, 2000.0);
        _model = string.IsNullOrWhiteSpace(draftModel) ? "mid_side" : draftModel;
        _appliedAmount = Math.Clamp(appliedAmount, 0.0, 1.0);
        _appliedCutoffHz = Math.Clamp(appliedCutoffHz, 200.0, 2000.0);
        _appliedModel = string.IsNullOrWhiteSpace(appliedModel) ? "mid_side" : appliedModel;
        _isDirty = isDirty;
        InvalidateVisual();
    }

    public static double CalculateLowFrequencySideCutDb(double amount)
    {
        double r = Math.Max(1e-4, 1.0 - Math.Clamp(amount, 0.0, 1.0));
        return 20.0 * Math.Log10(r);
    }

    public static double CalculateResponseDb(double freq, double amount, double cutoffHz, string model)
    {
        return model switch
        {
            "bs2b" => CalculateBs2bResponseDb(freq, cutoffHz, amount, isSide: true),
            "chu_moy" => CalculateChuMoyResponseDb(freq, amount, cutoffHz),
            _ => CalculateMidSideResponseDb(freq, amount, cutoffHz)
        };
    }

    private static double CalculateMidSideResponseDb(double freq, double amount, double cutoffHz)
    {
        double t = 1.0 / Math.Sqrt(1.0 + Math.Pow(freq / Math.Max(1.0, cutoffHz), 2.0));
        double r = Math.Max(1e-4, 1.0 - Math.Clamp(amount, 0.0, 1.0) * t);
        return 20.0 * Math.Log10(r);
    }

    private static double CalculateChuMoyResponseDb(double freq, double amount, double cutoffHz)
    {
        double omega = freq / Math.Max(1.0, cutoffHz);
        double t = 1.0 / Math.Sqrt(1.0 + omega * omega);
        double r = Math.Max(1e-4, 1.0 - Math.Clamp(amount * 1.12, 0.0, 0.99) * t);
        return 20.0 * Math.Log10(r);
    }

    private static double CalculateBs2bResponseDb(double freq, double cutoffHz, double amount, bool isSide)
    {
        double feedDb = 1.0 + Math.Clamp(amount, 0.0, 1.0) * 14.0;
        double r = -feedDb * 5.0 / 6.0 - 3.0;
        double s = feedDb / 6.0 - 3.0;
        double i = Math.Pow(10.0, r / 20.0);
        double u = 1.0 - Math.Pow(10.0, s / 20.0);
        double g = cutoffHz * Math.Pow(2.0, (r - 20.0 * Math.Log10(u)) / 12.0);
        double c = Math.Exp(-2.0 * Math.PI * cutoffHz / 48000.0);
        double x = Math.Exp(-2.0 * Math.PI * g / 48000.0);
        double z = i * (1.0 - c);
        double j = 1.0 - u * (1.0 - x);
        double v = Math.Cos(2.0 * Math.PI * freq / 48000.0);
        double m = -Math.Sin(2.0 * Math.PI * freq / 48000.0);

        static (double Re, double Im) Transfer(double p, double mCoeff, double d, double vVal, double mVal)
        {
            double f = p + mCoeff * vVal;
            double rPart = mCoeff * mVal;
            double w = 1.0 - d * vVal;
            double h = -d * mVal;
            double denomSq = Math.Max(1e-12, w * w + h * h);
            return ((f * w + rPart * h) / denomSq, (rPart * w - f * h) / denomSq);
        }

        var y = Transfer(z, 0, c, v, m);
        var hTrans = Transfer(j, -x, x, v, m);
        double sign = isSide ? -1.0 : 1.0;
        double num = Math.Sqrt(Math.Pow(hTrans.Re + sign * y.Re, 2) + Math.Pow(hTrans.Im + sign * y.Im, 2));
        double denom = Math.Max(1e-6, 1.0 - u + i);
        return 20.0 * Math.Log10(Math.Max(1e-6, num / denom));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _isDragging = true;
            e.Pointer.Capture(this);
            UpdateCutoffFromX(e.GetPosition(this).X);
            e.Handled = true;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_isDragging)
        {
            UpdateCutoffFromX(e.GetPosition(this).X);
            e.Handled = true;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_isDragging)
        {
            _isDragging = false;
            e.Pointer.Capture(null);
            e.Handled = true;
        }
    }

    private void UpdateCutoffFromX(double pointerX)
    {
        double w = Bounds.Width;
        if (w <= 20) return;

        double norm = Math.Clamp(pointerX / w, 0.0, 1.0);
        double hz = 20.0 * Math.Pow(1000.0, norm);
        double clampedHz = Math.Clamp(Math.Round(hz / 10.0) * 10.0, 200.0, 2000.0);
        CutoffDragged?.Invoke(clampedHz);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        double w = Bounds.Width;
        double h = Bounds.Height;
        if (w <= 24 || h <= 24) return;

        bool isLight = ThemeService.IsLightTheme;
        double topMargin = 24.0;
        double bottomMargin = 22.0;
        double floorDb = -6.0;
        double currentLowCut = CalculateLowFrequencySideCutDb(_amount);
        if (currentLowCut < -5.0)
        {
            floorDb = Math.Max(-24.0, Math.Floor(currentLowCut - 1.5));
        }

        double GetY(double db)
        {
            double clamped = Math.Clamp(db, floorDb, 0.0);
            double normY = (0.0 - clamped) / (0.0 - floorDb);
            return topMargin + normY * (h - topMargin - bottomMargin);
        }

        double GetX(double hz)
        {
            double norm = Math.Log10(Math.Clamp(hz, 20.0, 20000.0) / 20.0) / 3.0;
            return Math.Clamp(norm * w, 0.0, w);
        }

        // Grid lines
        var gridPen = new Pen(Brush.Parse(isLight ? "#140F172A" : "#1EFFFFFF"), 1.0);
        double y0 = GetY(0.0);
        double yM2 = GetY(-2.0);
        double yM4 = GetY(-4.0);
        context.DrawLine(gridPen, new Point(0, y0), new Point(w, y0));
        context.DrawLine(gridPen, new Point(0, yM2), new Point(w, yM2));
        context.DrawLine(gridPen, new Point(0, yM4), new Point(w, yM4));

        double x100 = GetX(100.0);
        double x1k = GetX(1000.0);
        double x10k = GetX(10000.0);
        context.DrawLine(gridPen, new Point(x100, topMargin), new Point(x100, h - bottomMargin));
        context.DrawLine(gridPen, new Point(x1k, topMargin), new Point(x1k, h - bottomMargin));
        context.DrawLine(gridPen, new Point(x10k, topMargin), new Point(x10k, h - bottomMargin));

        // Curve & Area geometry
        const int steps = 80;
        var curveGeo = new StreamGeometry();
        var areaGeo = new StreamGeometry();

        using (var cg = curveGeo.Open())
        using (var ag = areaGeo.Open())
        {
            for (int i = 0; i <= steps; i++)
            {
                double norm = (double)i / steps;
                double freq = 20.0 * Math.Pow(1000.0, norm);
                double db = CalculateResponseDb(freq, _amount, _cutoffHz, _model);
                double ptX = norm * w;
                double ptY = GetY(db);

                if (i == 0)
                {
                    cg.BeginFigure(new Point(ptX, ptY), false);
                    ag.BeginFigure(new Point(0, h - bottomMargin), true);
                    ag.LineTo(new Point(ptX, ptY));
                }
                else
                {
                    cg.LineTo(new Point(ptX, ptY));
                    ag.LineTo(new Point(ptX, ptY));
                }
            }
            ag.LineTo(new Point(w, h - bottomMargin));
            cg.EndFigure(false);
            ag.EndFigure(true);
        }

        var areaBrush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(48, 129, 140, 248), 0.0),
                new GradientStop(Color.FromArgb(6, 129, 140, 248), 1.0)
            }
        };
        context.DrawGeometry(areaBrush, null, areaGeo);

        // Ghost curve if draft differs from applied
        if (_isDirty)
        {
            var ghostGeo = new StreamGeometry();
            using (var gg = ghostGeo.Open())
            {
                for (int i = 0; i <= steps; i++)
                {
                    double norm = (double)i / steps;
                    double freq = 20.0 * Math.Pow(1000.0, norm);
                    double db = CalculateResponseDb(freq, _appliedAmount, _appliedCutoffHz, _appliedModel);
                    var pt = new Point(norm * w, GetY(db));
                    if (i == 0) gg.BeginFigure(pt, false);
                    else gg.LineTo(pt);
                }
                gg.EndFigure(false);
            }
            var ghostPen = new Pen(new SolidColorBrush(Color.FromArgb(140, 148, 163, 184)), 1.5, new DashStyle(new[] { 3.0, 2.0 }, 0));
            context.DrawGeometry(null, ghostPen, ghostGeo);
        }

        var accentColor = Color.Parse(isLight ? "#6366F1" : "#818CF8");
        var curvePen = new Pen(new SolidColorBrush(accentColor), 2.0);
        context.DrawGeometry(null, curvePen, curveGeo);

        // Cutoff vertical dashed line & knob
        double cutoffX = GetX(_cutoffHz);
        double cutoffDb = CalculateResponseDb(_cutoffHz, _amount, _cutoffHz, _model);
        double cutoffY = GetY(cutoffDb);

        var cutoffLinePen = new Pen(new SolidColorBrush(Color.FromArgb(165, accentColor.R, accentColor.G, accentColor.B)), 1.5, new DashStyle(new[] { 3.0, 3.0 }, 0));
        context.DrawLine(cutoffLinePen, new Point(cutoffX, topMargin), new Point(cutoffX, h - bottomMargin));

        // Knob
        context.DrawEllipse(
            Brush.Parse(isLight ? "#FFFFFF" : "#1E293B"),
            new Pen(new SolidColorBrush(accentColor), 2.5),
            new Point(cutoffX, cutoffY),
            6.5,
            6.5);

        // Chart Labels
        var mutedColor = Color.Parse(isLight ? "#64748B" : "#94A3B8");
        var mutedBrush = new SolidColorBrush(mutedColor);
        var typeface = new Typeface("Segoe UI", FontStyle.Normal, FontWeight.SemiBold);
        var regularTypeface = new Typeface("Segoe UI", FontStyle.Normal, FontWeight.Normal);

        DrawText(context, "MID 0 dB", typeface, 11, mutedBrush, new Point(12, Math.Max(4, y0 - 17)));
        DrawText(context, "SIDE", typeface, 11, mutedBrush, new Point(12, Math.Min(h - 34, GetY(currentLowCut) + 6)));
        DrawText(context, "-2", regularTypeface, 11, mutedBrush, new Point(w - 24, yM2 - 8));
        DrawText(context, "-4", regularTypeface, 11, mutedBrush, new Point(w - 24, yM4 - 8));

        // Cutoff Pill Badge
        string badgeText = $"截止 {Math.Round(_cutoffHz)} Hz";
        var ftBadge = new FormattedText(
            badgeText,
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            typeface,
            10.5,
            Brush.Parse(isLight ? "#4F46E5" : "#C7D2FE"));
        double pillW = ftBadge.Width + 14;
        double pillH = 20;
        double pillX = Math.Clamp(cutoffX + 8, 8, w - pillW - 8);
        double pillY = h - bottomMargin - pillH - 4;
        var pillRect = new Rect(pillX, pillY, pillW, pillH);
        context.DrawRectangle(
            new SolidColorBrush(Color.FromArgb(isLight ? (byte)0x1E : (byte)0x38, 99, 102, 241)),
            new Pen(new SolidColorBrush(Color.FromArgb(isLight ? (byte)0x55 : (byte)0x80, 99, 102, 241)), 1.0),
            pillRect,
            4,
            4);
        context.DrawText(ftBadge, new Point(pillX + 7, pillY + 3));
    }

    private static void DrawText(DrawingContext ctx, string text, Typeface tf, double size, IBrush brush, Point pt)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, tf, size, brush);
        ctx.DrawText(ft, pt);
    }
}

/// <summary>
/// Full Crossfeed workbench (1:1 port of WinUI 3 DspPage.Crossfeed),
/// featuring draft/apply workflow, Enter/Esc shortcuts, mutual exclusion notice with Virtual Stage,
/// interactive side-channel response chart, 4 instant audition presets, 3 Crossfeed algorithms,
/// triple large metric readout cards, and dual Light/Dark theming.
/// </summary>
public sealed class CrossfeedWorkbenchControl : UserControl
{
    private DspViewModel? _vm;
    private bool _suppressUiEvents;

    private bool _draftEnabled;
    private double _draftAmount = 0.25;
    private double _draftCutoffHz = 700.0;
    private string _draftModel = "mid_side";
    private bool _isDirty;

    private readonly List<Border> _cardBorders = new();
    private readonly List<Border> _dividerLines = new();
    private readonly List<TextBlock> _primaryTexts = new();
    private readonly List<TextBlock> _secondaryTexts = new();
    private readonly List<TextBlock> _mutedTexts = new();
    private readonly List<(Button Btn, double Amount, double Cutoff)> _presetButtons = new();

    // Header & Toolbar
    private Border _headerIconCircle = null!;
    private PathIcon _headerIcon = null!;
    private Button _btnPower = null!;
    private PathIcon _powerIcon = null!;
    private TextBlock _powerText = null!;
    private Button _btnReset = null!;
    private PathIcon _resetIcon = null!;
    private TextBlock _resetText = null!;
    private Button _btnApply = null!;
    private PathIcon _applyIcon = null!;
    private TextBlock _applyText = null!;
    private Border _pendingBadge = null!;
    private TextBlock _pendingBadgeText = null!;
    private Border _paramModelPill = null!;
    private TextBlock _paramModelPillText = null!;

    // Mutual Exclusion InfoBar
    private Border _mutualExclusionBanner = null!;
    private Button _btnCloseMutualBanner = null!;

    // Chart Card
    private TextBlock _chartSummaryText = null!;
    private Border _chartStageBorder = null!;
    private CrossfeedResponseCanvas _responseCanvas = null!;
    private Border _dragHintTag = null!;
    private TextBlock _dragHintText = null!;

    // Controls Card
    private ComboBox _modelCombo = null!;
    private TextBlock _amountValueText = null!;
    private Slider _amountSlider = null!;
    private TextBlock _cutoffValueText = null!;
    private Slider _cutoffSlider = null!;

    // Bottom Triple Big Readouts
    private TextBlock _statFeedValue = null!;
    private TextBlock _statLowCutValue = null!;
    private TextBlock _statCutoffValue = null!;

    public CrossfeedWorkbenchControl()
    {
        BuildUi();
        ApplyThemePalette();

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                ApplyDraftParameters();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape && _isDirty)
            {
                RevertDraftToVm();
                e.Handled = true;
            }
        };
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
            _vm.CrossfeedStateSynced -= OnVmCrossfeedSynced;
        }

        _vm = vm;
        if (_vm != null)
        {
            _vm.PropertyChanged += OnVmPropertyChanged;
            _vm.CrossfeedStateSynced += OnVmCrossfeedSynced;
            SyncDraftFromVm();
        }

        RefreshVisuals();
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DspViewModel.CrossfeedEnabled)
            or nameof(DspViewModel.CrossfeedAmount)
            or nameof(DspViewModel.CrossfeedCutoffHz)
            or nameof(DspViewModel.CrossfeedModel))
        {
            SyncDraftFromVm();
            RefreshVisuals();
        }
    }

    private void OnVmCrossfeedSynced()
    {
        SyncDraftFromVm();
        RefreshVisuals();
    }

    private void SyncDraftFromVm()
    {
        if (_vm == null) return;
        _draftEnabled = _vm.CrossfeedEnabled;
        _draftAmount = _vm.CrossfeedAmount;
        _draftCutoffHz = _vm.CrossfeedCutoffHz;
        _draftModel = _vm.CrossfeedModel;
        _isDirty = false;
    }

    public void RefreshVisuals()
    {
        bool isLight = ThemeService.IsLightTheme;
        bool enabled = _vm?.CrossfeedEnabled ?? _draftEnabled;
        double appliedAmount = _vm?.CrossfeedAmount ?? _draftAmount;
        double appliedCutoff = _vm?.CrossfeedCutoffHz ?? _draftCutoffHz;
        string appliedModel = _vm?.CrossfeedModel ?? _draftModel;

        var primaryBrush = Brush.Parse(isLight ? "#0F172A" : "#F8FAFC");
        var secondaryBrush = Brush.Parse(isLight ? "#475569" : "#CBD5E1");
        var accentBrush = Brush.Parse(isLight ? "#4F46E5" : "#818CF8");
        var neutralBtnBg = Brush.Parse(isLight ? "#FFFFFF" : "#1AFFFFFF");
        var neutralBtnBorder = Brush.Parse(isLight ? "#CBD5E1" : "#30FFFFFF");

        // 1. Power Button
        if (enabled)
        {
            _powerText.Text = "已开启";
            _btnPower.Background = new SolidColorBrush(Color.FromArgb(isLight ? (byte)0x1F : (byte)0x38, 79, 70, 229));
            _btnPower.BorderBrush = Brush.Parse(isLight ? "#6366F1" : "#818CF8");
            _powerIcon.Foreground = accentBrush;
            _powerText.Foreground = accentBrush;
        }
        else
        {
            _powerText.Text = "已旁路 · 点击试听";
            _btnPower.Background = neutralBtnBg;
            _btnPower.BorderBrush = neutralBtnBorder;
            _powerIcon.Foreground = secondaryBrush;
            _powerText.Foreground = primaryBrush;
        }

        // 2. Apply Button & Pending Badge
        if (_isDirty)
        {
            _btnApply.Background = Brush.Parse("#4F46E5");
            _btnApply.BorderBrush = Brush.Parse("#4338CA");
            _applyIcon.Foreground = Brushes.White;
            _applyText.Foreground = Brushes.White;
            _pendingBadge.IsVisible = true;
        }
        else
        {
            _btnApply.Background = neutralBtnBg;
            _btnApply.BorderBrush = neutralBtnBorder;
            _applyIcon.Foreground = secondaryBrush;
            _applyText.Foreground = primaryBrush;
            _pendingBadge.IsVisible = false;
        }

        // 3. Preset Pills
        foreach (var (btn, pAmount, pCutoff) in _presetButtons)
        {
            bool active = enabled && !_isDirty &&
                          Math.Abs(appliedAmount - pAmount) < 0.015 &&
                          Math.Abs(appliedCutoff - pCutoff) < 15.0;
            if (active)
            {
                btn.Background = new SolidColorBrush(Color.FromArgb(isLight ? (byte)0x1F : (byte)0x38, 79, 70, 229));
                btn.BorderBrush = accentBrush;
                btn.Foreground = accentBrush;
                btn.FontWeight = FontWeight.SemiBold;
            }
            else
            {
                btn.Background = neutralBtnBg;
                btn.BorderBrush = neutralBtnBorder;
                btn.Foreground = secondaryBrush;
                btn.FontWeight = FontWeight.Normal;
            }
        }

        // 4. Sliders & Combo
        _suppressUiEvents = true;
        try
        {
            _modelCombo.SelectedIndex = _draftModel switch
            {
                "bs2b" => 1,
                "chu_moy" => 2,
                _ => 0
            };
            _amountSlider.Value = _draftAmount;
            _amountValueText.Text = $"{Math.Round(_draftAmount * 100)}%";
            _cutoffSlider.Value = _draftCutoffHz;
            _cutoffValueText.Text = $"{Math.Round(_draftCutoffHz)} Hz";
        }
        finally
        {
            _suppressUiEvents = false;
        }

        // 5. Chart & Stats
        string presetName = GetMatchingPresetName(_draftAmount, _draftCutoffHz);
        _chartSummaryText.Text = $"{Math.Round(_draftAmount * 100)}% · {Math.Round(_draftCutoffHz)} Hz{(string.IsNullOrEmpty(presetName) ? "" : $" · {presetName}")}";
        _responseCanvas.UpdateParameters(
            _draftAmount,
            _draftCutoffHz,
            _draftModel,
            appliedAmount,
            appliedCutoff,
            appliedModel,
            _isDirty);

        _statFeedValue.Text = $"{Math.Round(_draftAmount * 100)}%";
        double lowCutDb = CrossfeedResponseCanvas.CalculateLowFrequencySideCutDb(_draftAmount);
        _statLowCutValue.Text = $"{lowCutDb:F1} dB";
        _statCutoffValue.Text = $"{Math.Round(_draftCutoffHz)} Hz";
    }

    private void RevertDraftToVm()
    {
        SyncDraftFromVm();
        RefreshVisuals();
    }

    private void ApplyDraftParameters()
    {
        if (_vm == null) return;
        bool disabledVirtual = _vm.ApplyCrossfeedConfiguration(true, _draftAmount, _draftCutoffHz, _draftModel);
        _mutualExclusionBanner.IsVisible = disabledVirtual;
        _isDirty = false;
        RefreshVisuals();
    }

    private static string GetMatchingPresetName(double amount, double cutoffHz)
    {
        if (Math.Abs(amount - 0.10) < 0.02 && Math.Abs(cutoffHz - 650) < 25) return "轻度";
        if (Math.Abs(amount - 0.25) < 0.02 && Math.Abs(cutoffHz - 700) < 25) return "自然";
        if (Math.Abs(amount - 0.45) < 0.02 && Math.Abs(cutoffHz - 750) < 25) return "强烈";
        if (Math.Abs(amount - 0.60) < 0.02 && Math.Abs(cutoffHz - 800) < 25) return "音箱模拟";
        return string.Empty;
    }

    private void BuildUi()
    {
        var root = new StackPanel
        {
            Spacing = 14,
            Margin = new Thickness(4, 2, 4, 12)
        };

        // ── Row 0: Header ──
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
        _headerIcon = new PathIcon
        {
            Width = 17,
            Height = 17,
            Data = Geometry.Parse("M17,17H7V14L3,18L7,22V19H19V13H17M7,7H17V10L21,6L17,2V5H5V11H7V7Z"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        _headerIconCircle.Child = _headerIcon;
        headerRow.Children.Add(_headerIconCircle);

        var titleTb = new TextBlock
        {
            Text = "交叉馈送",
            FontSize = 22,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _primaryTexts.Add(titleTb);
        headerRow.Children.Add(titleTb);
        root.Children.Add(headerRow);

        // ── Row 1: Action Toolbar ──
        var toolbarGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var leftActions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center
        };

        _btnPower = new Button
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(14, 7),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        var powerSp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, VerticalAlignment = VerticalAlignment.Center };
        _powerIcon = new PathIcon
        {
            Width = 13,
            Height = 13,
            Data = Geometry.Parse("M13,3H11V13H13V3M17.83,5.17L16.41,6.59C18.05,7.91 19,9.9 19,12A7,7 0 0,1 12,19C8.14,19 5,15.88 5,12C5,9.91 5.95,7.91 7.58,6.58L6.17,5.17C4.23,6.82 3,9.26 3,12A9,9 0 0,0 12,21A9,9 0 0,0 21,12C21,9.26 19.77,6.82 17.83,5.17Z"),
            VerticalAlignment = VerticalAlignment.Center
        };
        _powerText = new TextBlock { Text = "已旁路 · 点击试听", FontSize = 13, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        powerSp.Children.Add(_powerIcon);
        powerSp.Children.Add(_powerText);
        _btnPower.Content = powerSp;
        _btnPower.Click += (_, _) =>
        {
            if (_vm == null) return;
            bool nextOn = !_vm.CrossfeedEnabled;
            bool disabledVirtual = _vm.ApplyCrossfeedConfiguration(nextOn, _draftAmount, _draftCutoffHz, _draftModel);
            _mutualExclusionBanner.IsVisible = nextOn && disabledVirtual;
            _isDirty = false;
            RefreshVisuals();
        };
        leftActions.Children.Add(_btnPower);

        _btnReset = new Button
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 7),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        var resetSp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        _resetIcon = new PathIcon
        {
            Width = 12,
            Height = 12,
            Data = Geometry.Parse("M12,5V1L7,6L12,11V7A6,6 0 0,1 18,13A6,6 0 0,1 12,19A6,6 0 0,1 6,13H4A8,8 0 0,0 12,21A8,8 0 0,0 20,13A8,8 0 0,0 12,5Z"),
            VerticalAlignment = VerticalAlignment.Center
        };
        _resetText = new TextBlock { Text = "恢复默认", FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
        resetSp.Children.Add(_resetIcon);
        resetSp.Children.Add(_resetText);
        _btnReset.Content = resetSp;
        _btnReset.Click += (_, _) =>
        {
            _draftAmount = 0.25;
            _draftCutoffHz = 700.0;
            _draftModel = "mid_side";
            _isDirty = true;
            RefreshVisuals();
        };
        leftActions.Children.Add(_btnReset);

        _btnApply = new Button
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(14, 7),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        var applySp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        _applyIcon = new PathIcon
        {
            Width = 12,
            Height = 12,
            Data = Geometry.Parse("M15,9H5V5H15M12,19A3,3 0 0,1 9,16A3,3 0 0,1 12,13A3,3 0 0,1 15,16A3,3 0 0,1 12,19M17,3H5C3.89,3 3,3.9 3,5V19A2,2 0 0,0 5,21H19A2,2 0 0,0 21,19V7L17,3Z"),
            VerticalAlignment = VerticalAlignment.Center
        };
        _applyText = new TextBlock { Text = "应用参数", FontSize = 13, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        applySp.Children.Add(_applyIcon);
        applySp.Children.Add(_applyText);
        _btnApply.Content = applySp;
        _btnApply.Click += (_, _) => ApplyDraftParameters();
        leftActions.Children.Add(_btnApply);

        _pendingBadge = new Border
        {
            Background = Brush.Parse("#22F59E0B"),
            BorderBrush = Brush.Parse("#66F59E0B"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 2),
            VerticalAlignment = VerticalAlignment.Center,
            IsVisible = false
        };
        _pendingBadgeText = new TextBlock
        {
            Text = "未应用",
            FontSize = 11,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#D97706")
        };
        _pendingBadge.Child = _pendingBadgeText;
        leftActions.Children.Add(_pendingBadge);

        Grid.SetColumn(leftActions, 0);
        toolbarGrid.Children.Add(leftActions);

        _paramModelPill = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12, 4),
            VerticalAlignment = VerticalAlignment.Center
        };
        _paramModelPillText = new TextBlock
        {
            Text = "PARAM MODEL",
            FontSize = 11,
            FontWeight = FontWeight.SemiBold
        };
        _mutedTexts.Add(_paramModelPillText);
        _paramModelPill.Child = _paramModelPillText;
        Grid.SetColumn(_paramModelPill, 1);
        toolbarGrid.Children.Add(_paramModelPill);

        root.Children.Add(toolbarGrid);

        // ── Row 2: Description & Mutual Exclusion Notice ──
        var descTb = new TextBlock
        {
            Text = "在 Mid / Side 域收窄低频左右差异，保留高频定位，缓解耳机硬分离。",
            FontSize = 12.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(2, -2, 0, 2)
        };
        _mutedTexts.Add(descTb);
        root.Children.Add(descTb);

        _mutualExclusionBanner = new Border
        {
            Background = Brush.Parse("#1A3B82F6"),
            BorderBrush = Brush.Parse("#553B82F6"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14, 9),
            IsVisible = false
        };
        var mutualGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var mutualText = new TextBlock
        {
            Text = "声学互斥联动：已启用交叉馈送，并自动关闭了冲突的虚拟声场处理模块以确保纯净监听。",
            FontSize = 12,
            Foreground = Brush.Parse("#3B82F6"),
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        Grid.SetColumn(mutualText, 0);
        mutualGrid.Children.Add(mutualText);

        _btnCloseMutualBanner = new Button
        {
            Content = "✕",
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Foreground = Brush.Parse("#3B82F6"),
            Padding = new Thickness(8, 2),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        _btnCloseMutualBanner.Click += (_, _) => _mutualExclusionBanner.IsVisible = false;
        Grid.SetColumn(_btnCloseMutualBanner, 1);
        mutualGrid.Children.Add(_btnCloseMutualBanner);
        _mutualExclusionBanner.Child = mutualGrid;
        root.Children.Add(_mutualExclusionBanner);

        // ── Row 3: Two-Column Main Stage ──
        var stageGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("1.15*,20,0.95*") };

        // Left Card: Side Channel Frequency Response
        var chartCard = new Border
        {
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(18, 16)
        };
        _cardBorders.Add(chartCard);

        var chartStack = new StackPanel { Spacing = 12 };
        var chartHead = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var chartTitleStack = new StackPanel { Spacing = 2 };
        var chartTitle = new TextBlock { Text = "侧声道频率响应", FontSize = 14, FontWeight = FontWeight.SemiBold };
        _primaryTexts.Add(chartTitle);
        chartTitleStack.Children.Add(chartTitle);

        var chartSub = new TextBlock
        {
            Text = "按当前馈送量与低通截止推导的 Side 通道衰减曲线；在图上拖动可直接调整截止频率。",
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap
        };
        _mutedTexts.Add(chartSub);
        chartTitleStack.Children.Add(chartSub);
        Grid.SetColumn(chartTitleStack, 0);
        chartHead.Children.Add(chartTitleStack);

        _chartSummaryText = new TextBlock
        {
            Text = "45% · 700 Hz",
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 0, 0)
        };
        _mutedTexts.Add(_chartSummaryText);
        Grid.SetColumn(_chartSummaryText, 1);
        chartHead.Children.Add(_chartSummaryText);
        chartStack.Children.Add(chartHead);

        _chartStageBorder = new Border
        {
            Height = 258,
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            ClipToBounds = true
        };
        var stageContainer = new Grid();
        _responseCanvas = new CrossfeedResponseCanvas
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        _responseCanvas.CutoffDragged += hz =>
        {
            _draftCutoffHz = hz;
            _isDirty = true;
            RefreshVisuals();
        };
        stageContainer.Children.Add(_responseCanvas);

        _dragHintTag = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(7, 3),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 10, 12, 0),
            IsHitTestVisible = false
        };
        _dragHintText = new TextBlock { Text = "↔ 可拖动 · 调整截止", FontSize = 10.5 };
        _mutedTexts.Add(_dragHintText);
        _dragHintTag.Child = _dragHintText;
        stageContainer.Children.Add(_dragHintTag);

        _chartStageBorder.Child = stageContainer;
        chartStack.Children.Add(_chartStageBorder);

        // X-Axis Ruler (20, 100, 1k, 10k, 20k Hz)
        var rulerGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*,*,*") };
        var freqs = new[] { ("20", HorizontalAlignment.Left), ("100", HorizontalAlignment.Left), ("1k", HorizontalAlignment.Center), ("10k", HorizontalAlignment.Right), ("20k Hz", HorizontalAlignment.Right) };
        for (int i = 0; i < freqs.Length; i++)
        {
            var tb = new TextBlock { Text = freqs[i].Item1, FontSize = 11, HorizontalAlignment = freqs[i].Item2 };
            _mutedTexts.Add(tb);
            Grid.SetColumn(tb, i);
            rulerGrid.Children.Add(tb);
        }
        chartStack.Children.Add(rulerGrid);

        chartCard.Child = chartStack;
        Grid.SetColumn(chartCard, 0);
        stageGrid.Children.Add(chartCard);

        // Right Card: Presets & Parameter Controls
        var controlsCard = new Border
        {
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(20, 16)
        };
        _cardBorders.Add(controlsCard);

        var controlsStack = new StackPanel { Spacing = 15 };

        // Presets Section
        var presetsSec = new StackPanel { Spacing = 10 };
        var presetsHeader = new TextBlock { Text = "试听预设 · 点击即生效", FontSize = 13.5, FontWeight = FontWeight.SemiBold };
        _primaryTexts.Add(presetsHeader);
        presetsSec.Children.Add(presetsHeader);

        var pillsRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        pillsRow.Children.Add(CreatePresetPill("轻度", 0.10, 650.0));
        pillsRow.Children.Add(CreatePresetPill("自然", 0.25, 700.0));
        pillsRow.Children.Add(CreatePresetPill("强烈", 0.45, 750.0));
        pillsRow.Children.Add(CreatePresetPill("音箱模拟", 0.60, 800.0));
        presetsSec.Children.Add(pillsRow);

        var presetHint = new TextBlock
        {
            Text = "戴耳机从「强烈」开始，用右上角开关对比旁路。低截止与居中的人声、低音变化通常很轻；重点听左右分离的乐器是否向中间靠拢。",
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 17
        };
        _mutedTexts.Add(presetHint);
        presetsSec.Children.Add(presetHint);
        controlsStack.Children.Add(presetsSec);

        var div = new Border { Height = 1, Margin = new Thickness(0, 2) };
        _dividerLines.Add(div);
        controlsStack.Children.Add(div);

        // Parameter Controls
        var paramSec = new StackPanel { Spacing = 13 };
        var paramHeader = new TextBlock { Text = "参数控制", FontSize = 13.5, FontWeight = FontWeight.SemiBold };
        _primaryTexts.Add(paramHeader);
        paramSec.Children.Add(paramHeader);

        var modelRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var modelLabel = new TextBlock { Text = "算法", FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
        _primaryTexts.Add(modelLabel);
        Grid.SetColumn(modelLabel, 0);
        modelRow.Children.Add(modelLabel);

        _modelCombo = new ComboBox
        {
            MinWidth = 185,
            CornerRadius = new CornerRadius(6),
            SelectedIndex = 0
        };
        _modelCombo.Items.Add(new ComboBoxItem { Content = "原有低频 Side 衰减", Tag = "mid_side" });
        _modelCombo.Items.Add(new ComboBoxItem { Content = "Bauer BS2B (自然仿真)", Tag = "bs2b" });
        _modelCombo.Items.Add(new ComboBoxItem { Content = "Chu Moy 经典", Tag = "chu_moy" });
        _modelCombo.SelectionChanged += (_, _) =>
        {
            if (_suppressUiEvents) return;
            if (_modelCombo.SelectedItem is ComboBoxItem { Tag: string tag } &&
                !string.Equals(tag, _draftModel, StringComparison.Ordinal))
            {
                _draftModel = tag;
                _isDirty = true;
                RefreshVisuals();
            }
        };
        Grid.SetColumn(_modelCombo, 1);
        modelRow.Children.Add(_modelCombo);
        paramSec.Children.Add(modelRow);

        // Amount Slider
        var amountStack = new StackPanel { Spacing = 4 };
        var amountHead = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var amountLbl = new TextBlock { Text = "馈送量", FontSize = 13 };
        _primaryTexts.Add(amountLbl);
        Grid.SetColumn(amountLbl, 0);
        amountHead.Children.Add(amountLbl);

        _amountValueText = new TextBlock { Text = "25%", FontSize = 13, FontWeight = FontWeight.SemiBold };
        _primaryTexts.Add(_amountValueText);
        Grid.SetColumn(_amountValueText, 1);
        amountHead.Children.Add(_amountValueText);
        amountStack.Children.Add(amountHead);

        _amountSlider = new Slider
        {
            Minimum = 0.0,
            Maximum = 1.0,
            SmallChange = 0.01,
            LargeChange = 0.05,
            TickFrequency = 0.01,
            IsSnapToTickEnabled = true
        };
        _amountSlider.ValueChanged += (_, e) =>
        {
            if (_suppressUiEvents) return;
            if (Math.Abs(e.NewValue - _draftAmount) < 1e-5) return;
            _draftAmount = e.NewValue;
            _isDirty = true;
            RefreshVisuals();
        };
        amountStack.Children.Add(_amountSlider);
        paramSec.Children.Add(amountStack);

        // Cutoff Slider
        var cutoffStack = new StackPanel { Spacing = 4 };
        var cutoffHead = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var cutoffLbl = new TextBlock { Text = "低通截止", FontSize = 13 };
        _primaryTexts.Add(cutoffLbl);
        Grid.SetColumn(cutoffLbl, 0);
        cutoffHead.Children.Add(cutoffLbl);

        _cutoffValueText = new TextBlock { Text = "700 Hz", FontSize = 13, FontWeight = FontWeight.SemiBold };
        _primaryTexts.Add(_cutoffValueText);
        Grid.SetColumn(_cutoffValueText, 1);
        cutoffHead.Children.Add(_cutoffValueText);
        cutoffStack.Children.Add(cutoffHead);

        _cutoffSlider = new Slider
        {
            Minimum = 200.0,
            Maximum = 2000.0,
            SmallChange = 10.0,
            LargeChange = 50.0,
            TickFrequency = 10.0,
            IsSnapToTickEnabled = true
        };
        _cutoffSlider.ValueChanged += (_, e) =>
        {
            if (_suppressUiEvents) return;
            if (Math.Abs(e.NewValue - _draftCutoffHz) < 0.5) return;
            _draftCutoffHz = e.NewValue;
            _isDirty = true;
            RefreshVisuals();
        };
        cutoffStack.Children.Add(_cutoffSlider);
        paramSec.Children.Add(cutoffStack);

        controlsStack.Children.Add(paramSec);
        controlsCard.Child = controlsStack;
        Grid.SetColumn(controlsCard, 2);
        stageGrid.Children.Add(controlsCard);

        root.Children.Add(stageGrid);

        // ── Row 4: Triple Big Readout Cards ──
        var statsGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,16,*,16,*") };
        var s1 = CreateMetricCard("馈送量", "35%", out _statFeedValue);
        Grid.SetColumn(s1, 0);
        statsGrid.Children.Add(s1);

        var s2 = CreateMetricCard("低频侧衰减", "-3.7 dB", out _statLowCutValue);
        Grid.SetColumn(s2, 2);
        statsGrid.Children.Add(s2);

        var s3 = CreateMetricCard("过渡频率", "700 Hz", out _statCutoffValue);
        Grid.SetColumn(s3, 4);
        statsGrid.Children.Add(s3);
        root.Children.Add(statsGrid);

        // ── Row 5: Footer Note ──
        var footerNote = new TextBlock
        {
            Text = "预设立即应用并启用效果；滑块和图上拖动需点击「应用参数」或按 Enter。曲线显示参数响应，不是实时声音测量。",
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(2, 2, 0, 0)
        };
        _mutedTexts.Add(footerNote);
        root.Children.Add(footerNote);

        Content = root;
    }

    private Button CreatePresetPill(string label, double amount, double cutoffHz)
    {
        var btn = new Button
        {
            Content = label,
            CornerRadius = new CornerRadius(16),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(15, 6),
            FontSize = 12,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        btn.Click += (_, _) =>
        {
            _draftAmount = amount;
            _draftCutoffHz = cutoffHz;
            if (_vm != null)
            {
                bool disabledVirtual = _vm.ApplyCrossfeedConfiguration(true, amount, cutoffHz, _draftModel);
                _mutualExclusionBanner.IsVisible = disabledVirtual;
            }
            _isDirty = false;
            RefreshVisuals();
        };
        _presetButtons.Add((btn, amount, cutoffHz));
        return btn;
    }

    private Border CreateMetricCard(string header, string initialVal, out TextBlock valTb)
    {
        var card = new Border
        {
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(18, 14)
        };
        _cardBorders.Add(card);

        var sp = new StackPanel { Spacing = 6 };
        var hTb = new TextBlock { Text = header, FontSize = 12, FontWeight = FontWeight.Medium };
        _mutedTexts.Add(hTb);
        sp.Children.Add(hTb);

        valTb = new TextBlock
        {
            Text = initialVal,
            FontSize = 32,
            FontWeight = FontWeight.Bold
        };
        _primaryTexts.Add(valTb);
        sp.Children.Add(valTb);

        card.Child = sp;
        return card;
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
        _headerIcon.Foreground = accentBrush;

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

        _btnReset.Background = Brush.Parse(isLight ? "#FFFFFF" : "#1AFFFFFF");
        _btnReset.BorderBrush = Brush.Parse(isLight ? "#CBD5E1" : "#30FFFFFF");
        _resetIcon.Foreground = mutedText;
        _resetText.Foreground = secondaryText;

        _paramModelPill.Background = subBg;
        _paramModelPill.BorderBrush = subBorder;

        _chartStageBorder.Background = subBg;
        _chartStageBorder.BorderBrush = subBorder;

        _dragHintTag.Background = Brush.Parse(isLight ? "#EAFFFFFF" : "#AA1E293B");
        _dragHintTag.BorderBrush = subBorder;

        _responseCanvas.InvalidateVisual();
    }
}
