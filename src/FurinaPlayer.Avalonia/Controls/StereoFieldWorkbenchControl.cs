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
/// Interactive M/S Goniometer Radar Canvas for Stereo Field,
/// rendering diagonal L/R axes, M/S axes, 0.5x/1.0x(0dB)/1.5x concentric circles,
/// dynamic energy ellipse, applied ghost contour, and draggable width handle.
/// </summary>
public sealed class StereoRadarCanvas : Control
{
    private const double RefRadiusRatio = 0.25;  // 80 / 320
    private const double MaxRadiusRatio = 0.453; // 145 / 320

    private double _width = 1.0;
    private double _midGainDb;
    private double _sideGainDb;
    private double _appliedWidth = 1.0;
    private double _appliedMidGainDb;
    private double _appliedSideGainDb;
    private bool _isDirty;
    private bool _isDragging;

    public event Action<double>? WidthDragged;

    public StereoRadarCanvas()
    {
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.SizeWestEast);
    }

    public void UpdateState(
        double width,
        double midGainDb,
        double sideGainDb,
        double appliedWidth,
        double appliedMidGainDb,
        double appliedSideGainDb,
        bool isDirty)
    {
        _width = Math.Clamp(width, 0.0, 2.0);
        _midGainDb = midGainDb;
        _sideGainDb = sideGainDb;
        _appliedWidth = Math.Clamp(appliedWidth, 0.0, 2.0);
        _appliedMidGainDb = appliedMidGainDb;
        _appliedSideGainDb = appliedSideGainDb;
        _isDirty = isDirty;
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _isDragging = true;
            e.Pointer.Capture(this);
            UpdateWidthFromX(e.GetPosition(this).X);
            e.Handled = true;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_isDragging)
        {
            UpdateWidthFromX(e.GetPosition(this).X);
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

    private void UpdateWidthFromX(double x)
    {
        double size = Math.Min(Bounds.Width, Bounds.Height);
        if (size <= 40) return;

        double cx = Bounds.Width * 0.5;
        double refR = size * RefRadiusRatio;
        double dx = Math.Abs(x - cx);
        double sideGainLin = Math.Pow(10.0, _sideGainDb / 20.0);
        double w = Math.Clamp(dx / (refR * Math.Max(sideGainLin, 0.001)), 0.0, 2.0);
        WidthDragged?.Invoke(Math.Round(w * 100.0) / 100.0);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        double w = Bounds.Width;
        double h = Bounds.Height;
        double size = Math.Min(w, h);
        if (size <= 40) return;

        double cx = w * 0.5;
        double cy = h * 0.5;
        double refR = size * RefRadiusRatio;
        double maxR = size * MaxRadiusRatio;

        // 1. 45-deg L/R diagonal dashed lines
        var diagPen = new Pen(new SolidColorBrush(Color.FromArgb(48, 148, 163, 184)), 1.0, new DashStyle(new[] { 3.0, 3.0 }, 0));
        double diagExtent = size * 0.42;
        context.DrawLine(diagPen, new Point(cx - diagExtent, cy + diagExtent), new Point(cx + diagExtent, cy - diagExtent));
        context.DrawLine(diagPen, new Point(cx - diagExtent, cy - diagExtent), new Point(cx + diagExtent, cy + diagExtent));

        // 2. M/S orthogonal axes
        var axisPen = new Pen(new SolidColorBrush(Color.FromArgb(85, 148, 163, 184)), 1.2);
        double axisExtent = size * 0.455;
        context.DrawLine(axisPen, new Point(cx, cy - axisExtent), new Point(cx, cy + axisExtent));
        context.DrawLine(axisPen, new Point(cx - axisExtent, cy), new Point(cx + axisExtent, cy));

        // 3. Concentric reference circles (0.5x, 1.0x 0dB, 1.5x)
        var subCirclePen = new Pen(new SolidColorBrush(Color.FromArgb(35, 148, 163, 184)), 1.0, new DashStyle(new[] { 2.0, 4.0 }, 0));
        context.DrawEllipse(null, subCirclePen, new Point(cx, cy), refR * 0.5, refR * 0.5);
        context.DrawEllipse(null, subCirclePen, new Point(cx, cy), refR * 1.5, refR * 1.5);

        var refCirclePen = new Pen(new SolidColorBrush(Color.FromArgb(95, 56, 189, 248)), 1.2, new DashStyle(new[] { 4.0, 4.0 }, 0));
        context.DrawEllipse(null, refCirclePen, new Point(cx, cy), refR, refR);

        // 4. Axis Labels (M, S, L, R, 0 dB)
        var tfBold = new Typeface("Segoe UI", FontStyle.Normal, FontWeight.Bold);
        var tfReg = new Typeface("Segoe UI", FontStyle.Normal, FontWeight.Normal);
        var msBrush = new SolidColorBrush(Color.FromArgb(205, 148, 163, 184));
        var lrBrush = new SolidColorBrush(Color.FromArgb(190, 56, 189, 248));
        var dbBrush = new SolidColorBrush(Color.FromArgb(135, 148, 163, 184));

        DrawText(context, "M", tfBold, 11, msBrush, new Point(cx - 5, cy - axisExtent - 6));
        DrawText(context, "S", tfBold, 11, msBrush, new Point(cx + axisExtent + 4, cy - 7));
        DrawText(context, "L", tfBold, 11, lrBrush, new Point(cx - diagExtent - 8, cy - diagExtent - 10));
        DrawText(context, "R", tfBold, 11, lrBrush, new Point(cx + diagExtent + 2, cy - diagExtent - 10));
        DrawText(context, "0 dB", tfReg, 9.5, dbBrush, new Point(cx + 5, cy - refR + 3));

        // 5. Ghost Ellipse if dirty
        if (_isDirty)
        {
            double appMid = Math.Pow(10.0, _appliedMidGainDb / 20.0);
            double appSide = _appliedWidth * Math.Pow(10.0, _appliedSideGainDb / 20.0);
            double gRx = Math.Clamp(appSide * refR, 2.0, maxR);
            double gRy = Math.Clamp(appMid * refR, 2.0, maxR);
            var ghostPen = new Pen(new SolidColorBrush(Color.FromArgb(165, 168, 85, 247)), 1.5, new DashStyle(new[] { 3.0, 3.0 }, 0));
            context.DrawEllipse(null, ghostPen, new Point(cx, cy), gRx, gRy);
        }

        // 6. Active M/S Energy Ellipse
        double midLevel = Math.Pow(10.0, _midGainDb / 20.0);
        double sideLevel = _width * Math.Pow(10.0, _sideGainDb / 20.0);
        double rx = Math.Clamp(sideLevel * refR, 2.0, maxR);
        double ry = Math.Clamp(midLevel * refR, 2.0, maxR);

        context.DrawEllipse(
            new SolidColorBrush(Color.FromArgb(42, 6, 182, 212)),
            new Pen(new SolidColorBrush(Color.FromArgb(240, 6, 182, 212)), 2.5),
            new Point(cx, cy),
            rx,
            ry);

        // 7. Draggable Width Handle on +S edge
        context.DrawEllipse(
            Brushes.White,
            new Pen(new SolidColorBrush(Color.FromArgb(255, 6, 182, 212)), 2.5),
            new Point(cx + rx, cy),
            6.5,
            6.5);
    }

    private static void DrawText(DrawingContext ctx, string text, Typeface tf, double size, IBrush brush, Point pt)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, tf, size, brush);
        ctx.DrawText(ft, pt);
    }
}

/// <summary>
/// Full Stereo Field workbench (1:1 port of WinUI 3 DspPage.StereoField),
/// featuring interactive M/S Goniometer Radar, phase correlation bar, 5 quick presets,
/// 4 double-tap-to-reset parameter sliders (Width, Mid Gain, Side Gain, Mono Bass),
/// draft/apply workflow, triple colored readout cards, and dual Light/Dark theming.
/// </summary>
public sealed class StereoFieldWorkbenchControl : UserControl
{
    private DspViewModel? _vm;
    private bool _suppressUiEvents;

    private sealed record StereoPreset(string Name, string Subtitle, double Width, double MidDb, double SideDb, double MonoBassHz);

    private static readonly StereoPreset[] Presets =
    {
        new("纯单声道", "0% · 纯中置", 0.0, 0.0, 0.0, 80.0),
        new("聚焦中置", "70% · 人声突出", 0.70, 1.5, 0.0, 80.0),
        new("原声平衡", "100% · 原始立体声", 1.00, 0.0, 0.0, 80.0),
        new("宽阔声场", "130% · 空间延展", 1.30, 0.0, 1.5, 90.0),
        new("超宽环绕", "175% · 环绕沉浸", 1.75, 0.0, 3.0, 110.0)
    };

    // Draft vs Applied state
    private bool _draftEnabled;
    private double _draftWidth = 1.0;
    private double _draftMidGainDb;
    private double _draftSideGainDb;
    private double _draftMonoBassHz = 80.0;

    private bool _appliedEnabled;
    private double _appliedWidth = 1.0;
    private double _appliedMidGainDb;
    private double _appliedSideGainDb;
    private double _appliedMonoBassHz = 80.0;

    private readonly List<Border> _cardBorders = new();
    private readonly List<Border> _softBorders = new();
    private readonly List<Border> _dividerLines = new();
    private readonly List<TextBlock> _primaryTexts = new();
    private readonly List<TextBlock> _secondaryTexts = new();
    private readonly List<TextBlock> _mutedTexts = new();
    private readonly List<(Button Btn, StereoPreset Preset, TextBlock TitleTb, TextBlock SubTb)> _presetButtons = new();
    private readonly List<(PathIcon Icon, TextBlock BigTb, string LightHex, string DarkHex)> _bottomAccents = new();

    // Header & Toolbar
    private Border _headerIconCircle = null!;
    private PathIcon _headerIcon = null!;
    private TextBlock _breadcrumbText = null!;
    private TextBlock _headerWidthBig = null!;
    private TextBlock _headerWidthSub = null!;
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

    // Radar Column
    private Border _radarDragPill = null!;
    private PathIcon _radarDragIcon = null!;
    private TextBlock _radarDragText = null!;
    private StereoRadarCanvas _radarCanvas = null!;
    private TextBlock _statMidEnergy = null!;
    private TextBlock _statSideEnergy = null!;
    private Border _corrTrack = null!;
    private Border _corrFill = null!;
    private TextBlock _corrText = null!;

    // Controls Column
    private PathIcon _presetsIcon = null!;
    private PathIcon _controlsIcon = null!;
    private Slider _sliderWidth = null!;
    private TextBlock _valWidth = null!;
    private Slider _sliderMid = null!;
    private TextBlock _valMid = null!;
    private Slider _sliderSide = null!;
    private TextBlock _valSide = null!;
    private Slider _sliderMonoBass = null!;
    private TextBlock _valMonoBass = null!;

    // Bottom Cards & Tip
    private TextBlock _bottomWidthBig = null!;
    private TextBlock _bottomWidthSub = null!;
    private TextBlock _bottomMidBig = null!;
    private TextBlock _bottomMidSub = null!;
    private TextBlock _bottomSideBig = null!;
    private TextBlock _bottomSideSub = null!;
    private PathIcon _tipIcon = null!;

    public StereoFieldWorkbenchControl()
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
            _vm.StereoFieldStateSynced -= SyncFromVm;
        }

        _vm = vm;
        if (_vm != null)
        {
            _vm.PropertyChanged += OnVmPropertyChanged;
            _vm.StereoFieldStateSynced += SyncFromVm;
            SyncFromVm();
        }

        RefreshVisuals();
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DspViewModel.StereoFieldEnabled)
            or nameof(DspViewModel.StereoWidth)
            or nameof(DspViewModel.StereoCenterGainDb)
            or nameof(DspViewModel.StereoSideGainDb)
            or nameof(DspViewModel.StereoMonoBassHz))
        {
            SyncFromVm();
        }
    }

    private void SyncFromVm()
    {
        if (_vm == null) return;
        _draftEnabled = _vm.StereoFieldEnabled;
        _draftWidth = _vm.StereoWidth;
        _draftMidGainDb = _vm.StereoCenterGainDb;
        _draftSideGainDb = _vm.StereoSideGainDb;
        _draftMonoBassHz = _vm.StereoMonoBassHz;

        _appliedEnabled = _draftEnabled;
        _appliedWidth = _draftWidth;
        _appliedMidGainDb = _draftMidGainDb;
        _appliedSideGainDb = _draftSideGainDb;
        _appliedMonoBassHz = _draftMonoBassHz;

        RefreshVisuals();
    }

    private bool IsDirty()
    {
        return Math.Abs(_draftWidth - _appliedWidth) > 0.005
            || Math.Abs(_draftMidGainDb - _appliedMidGainDb) > 0.05
            || Math.Abs(_draftSideGainDb - _appliedSideGainDb) > 0.05
            || Math.Abs(_draftMonoBassHz - _appliedMonoBassHz) > 0.5
            || _draftEnabled != _appliedEnabled;
    }

    public void RefreshVisuals()
    {
        bool isLight = ThemeService.IsLightTheme;
        bool isDirty = IsDirty();

        var primaryBrush = Brush.Parse(isLight ? "#0F172A" : "#F8FAFC");
        var secondaryBrush = Brush.Parse(isLight ? "#334155" : "#E2E8F0");
        var mutedBrush = Brush.Parse(isLight ? "#64748B" : "#94A3B8");
        var neutralBtnBg = Brush.Parse(isLight ? "#FFFFFF" : "#1AFFFFFF");
        var neutralBtnBorder = Brush.Parse(isLight ? "#CBD5E1" : "#30FFFFFF");

        // 1. Header Readout
        string widthPct = $"{Math.Round(_draftWidth * 100.0)}%";
        string presetLabel = GetPresetLabel(_draftWidth, _draftMidGainDb, _draftSideGainDb);
        _headerWidthBig.Text = widthPct;
        _headerWidthSub.Text = presetLabel;

        // 2. Power Button
        if (_draftEnabled)
        {
            _btnPower.Background = Brush.Parse(isLight ? "#10B981" : "#059669");
            _btnPower.BorderBrush = Brush.Parse(isLight ? "#059669" : "#34D399");
            _powerIcon.Foreground = Brushes.White;
            _powerText.Foreground = Brushes.White;
            _powerText.Text = "立体声场已开启";
        }
        else
        {
            _btnPower.Background = neutralBtnBg;
            _btnPower.BorderBrush = neutralBtnBorder;
            _powerIcon.Foreground = mutedBrush;
            _powerText.Foreground = secondaryBrush;
            _powerText.Text = "立体声场已旁路";
        }

        // 3. Apply Button & Dirty Badge
        _pendingBadge.IsVisible = isDirty;
        if (isDirty)
        {
            _btnApply.Background = Brush.Parse("#4F46E5");
            _btnApply.BorderBrush = Brush.Parse("#4338CA");
            _applyIcon.Foreground = Brushes.White;
            _applyText.Foreground = Brushes.White;
        }
        else
        {
            _btnApply.Background = neutralBtnBg;
            _btnApply.BorderBrush = neutralBtnBorder;
            _applyIcon.Foreground = mutedBrush;
            _applyText.Foreground = secondaryBrush;
        }

        // 4. Presets
        foreach (var (btn, preset, tTb, sTb) in _presetButtons)
        {
            bool match = Math.Abs(_draftWidth - preset.Width) < 0.02
                         && Math.Abs(_draftMidGainDb - preset.MidDb) < 0.15
                         && Math.Abs(_draftSideGainDb - preset.SideDb) < 0.15;
            if (match)
            {
                btn.Background = Brush.Parse("#4F46E5");
                btn.BorderBrush = Brush.Parse("#6366F1");
                tTb.Foreground = Brushes.White;
                sTb.Foreground = Brush.Parse("#E0E7FF");
            }
            else
            {
                btn.Background = neutralBtnBg;
                btn.BorderBrush = neutralBtnBorder;
                tTb.Foreground = secondaryBrush;
                sTb.Foreground = mutedBrush;
            }
        }

        // 5. Sliders
        _suppressUiEvents = true;
        try
        {
            _sliderWidth.Value = Math.Round(_draftWidth * 100.0);
            _valWidth.Text = widthPct;

            _sliderMid.Value = _draftMidGainDb;
            _valMid.Text = $"{_draftMidGainDb:+0.0;-0.0;0.0} dB";

            _sliderSide.Value = _draftSideGainDb;
            _valSide.Text = $"{_draftSideGainDb:+0.0;-0.0;0.0} dB";

            _sliderMonoBass.Value = _draftMonoBassHz;
            _valMonoBass.Text = $"{Math.Round(_draftMonoBassHz)} Hz";
        }
        finally
        {
            _suppressUiEvents = false;
        }

        // 6. Radar & Correlation
        _radarCanvas.UpdateState(
            _draftWidth,
            _draftMidGainDb,
            _draftSideGainDb,
            _appliedWidth,
            _appliedMidGainDb,
            _appliedSideGainDb,
            isDirty);

        double midLevel = Math.Pow(10.0, _draftMidGainDb / 20.0);
        double sideLevel = _draftWidth * Math.Pow(10.0, _draftSideGainDb / 20.0);
        _statMidEnergy.Text = $"中置能量: M × {midLevel:0.00} ({_draftMidGainDb:+0.0;-0.0;0.0} dB)";
        string sideDbStr = sideLevel <= 0.0001 ? "−∞ dB" : $"{_draftSideGainDb:+0.0;-0.0;0.0} dB";
        _statSideEnergy.Text = $"侧向能量: S × {sideLevel:0.00} ({sideDbStr})";

        double t = midLevel * midLevel + sideLevel * sideLevel;
        double corr = t < 1e-9 ? 1.0 : Math.Clamp((midLevel * midLevel - sideLevel * sideLevel) / t, -1.0, 1.0);
        string corrDesc = corr switch
        {
            > 0.85 => "纯同相 · 聚焦中置",
            > 0.40 => "同相 · 原声立体声",
            > 0.05 => "开阔 · 空间漫射",
            > -0.15 => "边缘 · 宽体临界",
            _ => "反相风险 · 宽体抵消"
        };
        string corrHex = corr switch
        {
            > 0.30 => isLight ? "#10B981" : "#34D399",
            > 0.0 => isLight ? "#0284C7" : "#38BDF8",
            _ => isLight ? "#D97706" : "#FBBF24"
        };
        _corrText.Text = $"{corr:+0.00;-0.00;0.00} ({corrDesc})";
        _corrText.Foreground = Brush.Parse(corrHex);
        _corrFill.Background = Brush.Parse(corrHex);
        double offset = corr * 34.0;
        _corrFill.Margin = new Thickness(offset, 0, -offset, 0);

        // 7. Bottom Cards
        _bottomWidthBig.Text = widthPct;
        _bottomWidthSub.Text = presetLabel;
        _bottomMidBig.Text = $"{_draftMidGainDb:+0.0;-0.0;0.0} dB";
        _bottomMidSub.Text = _draftMidGainDb switch
        {
            > 1.0 => "人声增强强化",
            < -1.0 => "弱化中心伴奏",
            _ => "中央人声基准"
        };
        _bottomSideBig.Text = $"{_draftSideGainDb:+0.0;-0.0;0.0} dB";
        _bottomSideSub.Text = _draftSideGainDb switch
        {
            > 1.0 => "空间氛围扩展",
            < -1.0 => "收敛侧声道混响",
            _ => "自然空间感"
        };
    }

    private void PushDraftToEngine(bool persist)
    {
        if (_vm == null) return;
        _vm.ApplyStereoFieldConfiguration(
            _draftEnabled,
            _draftWidth,
            _draftMidGainDb,
            _draftSideGainDb,
            _draftMonoBassHz,
            persist);

        if (persist)
        {
            _appliedEnabled = _draftEnabled;
            _appliedWidth = _draftWidth;
            _appliedMidGainDb = _draftMidGainDb;
            _appliedSideGainDb = _draftSideGainDb;
            _appliedMonoBassHz = _draftMonoBassHz;
        }
        RefreshVisuals();
    }

    private static string GetPresetLabel(double width, double midDb, double sideDb)
    {
        if (width <= 0.05) return "纯单声道";
        if (width < 0.85) return midDb > 0.5 ? "聚焦中置" : "收拢场宽";
        if (Math.Abs(width - 1.0) <= 0.08 && Math.Abs(midDb) <= 0.2 && Math.Abs(sideDb) <= 0.2) return "原声平衡";
        if (width < 1.45) return "宽阔声场";
        return "超宽环绕";
    }

    private void BuildUi()
    {
        var root = new StackPanel
        {
            Spacing = 14,
            Margin = new Thickness(4, 2, 4, 12)
        };

        // ── Row 0: Top Header ──
        var headerGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var titleLeft = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            VerticalAlignment = VerticalAlignment.Center
        };

        _headerIconCircle = new Border
        {
            Width = 40,
            Height = 40,
            CornerRadius = new CornerRadius(20),
            VerticalAlignment = VerticalAlignment.Center
        };
        _headerIcon = new PathIcon
        {
            Width = 18,
            Height = 18,
            Data = Geometry.Parse("M17,17H7V14L3,18L7,22V19H19V13H17M7,7H17V10L21,6L17,2V5H5V11H7V7Z"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        _headerIconCircle.Child = _headerIcon;
        titleLeft.Children.Add(_headerIconCircle);

        var titleTextStack = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        _breadcrumbText = new TextBlock
        {
            Text = "FurinaPlayer Spatial Workbench · Mid / Side 声像重塑",
            FontSize = 11.5,
            FontWeight = FontWeight.Medium
        };
        titleTextStack.Children.Add(_breadcrumbText);

        var mainTitle = new TextBlock
        {
            Text = "立体声场 (Stereo Field)",
            FontSize = 22,
            FontWeight = FontWeight.Bold
        };
        _primaryTexts.Add(mainTitle);
        titleTextStack.Children.Add(mainTitle);
        titleLeft.Children.Add(titleTextStack);
        Grid.SetColumn(titleLeft, 0);
        headerGrid.Children.Add(titleLeft);

        var headerRight = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        _headerWidthBig = new TextBlock
        {
            Text = "100%",
            FontSize = 28,
            FontWeight = FontWeight.Bold,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        headerRight.Children.Add(_headerWidthBig);

        _headerWidthSub = new TextBlock
        {
            Text = "原声平衡",
            FontSize = 12,
            FontWeight = FontWeight.Medium,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        _mutedTexts.Add(_headerWidthSub);
        headerRight.Children.Add(_headerWidthSub);
        Grid.SetColumn(headerRight, 1);
        headerGrid.Children.Add(headerRight);
        root.Children.Add(headerGrid);

        // ── Row 1: Action Bar + Description ──
        var opStack = new StackPanel { Spacing = 8 };
        var btnRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center
        };

        _btnPower = new Button
        {
            Height = 36,
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(14, 0),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        var powerSp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        _powerIcon = new PathIcon
        {
            Width = 13,
            Height = 13,
            Data = Geometry.Parse("M13,3H11V13H13V3M17.83,5.17L16.41,6.59C18.05,7.91 19,9.9 19,12A7,7 0 0,1 12,19C8.14,19 5,15.88 5,12C5,9.91 5.95,7.91 7.58,6.58L6.17,5.17C4.23,6.82 3,9.26 3,12A9,9 0 0,0 12,21A9,9 0 0,0 21,12C21,9.26 19.77,6.82 17.83,5.17Z"),
            VerticalAlignment = VerticalAlignment.Center
        };
        _powerText = new TextBlock { Text = "立体声场已旁路", FontSize = 13, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center };
        powerSp.Children.Add(_powerIcon);
        powerSp.Children.Add(_powerText);
        _btnPower.Content = powerSp;
        _btnPower.Click += (_, _) =>
        {
            _draftEnabled = !_draftEnabled;
            PushDraftToEngine(persist: true);
        };
        btnRow.Children.Add(_btnPower);

        _btnReset = new Button
        {
            Height = 36,
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 0),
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
            _draftWidth = 1.0;
            _draftMidGainDb = 0.0;
            _draftSideGainDb = 0.0;
            _draftMonoBassHz = 80.0;
            PushDraftToEngine(persist: false);
        };
        btnRow.Children.Add(_btnReset);

        _btnApply = new Button
        {
            Height = 36,
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(14, 0),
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
        _applyText = new TextBlock { Text = "应用参数", FontSize = 13, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center };
        applySp.Children.Add(_applyIcon);
        applySp.Children.Add(_applyText);
        _btnApply.Content = applySp;
        _btnApply.Click += (_, _) => PushDraftToEngine(persist: true);
        btnRow.Children.Add(_btnApply);

        _pendingBadge = new Border
        {
            Background = Brush.Parse("#22F59E0B"),
            BorderBrush = Brush.Parse("#66F59E0B"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(8, 4),
            VerticalAlignment = VerticalAlignment.Center,
            IsVisible = false,
            Child = new TextBlock
            {
                Text = "未应用修改",
                FontSize = 11.5,
                FontWeight = FontWeight.SemiBold,
                Foreground = Brush.Parse("#D97706")
            }
        };
        btnRow.Children.Add(_pendingBadge);
        opStack.Children.Add(btnRow);

        var descTb = new TextBlock
        {
            Text = "在 Mid / Side 域调节立体声场宽度、中央人声专注度与侧向空间感。0% 为完全单声道，100% 为原始立体声，200% 为超宽空间。",
            FontSize = 12.5,
            TextWrapping = TextWrapping.Wrap
        };
        _mutedTexts.Add(descTb);
        opStack.Children.Add(descTb);
        root.Children.Add(opStack);

        // ── Row 2: Two-Column Main Stage ──
        var stageGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("400,16,*") };

        // Left Card: M/S Goniometer Radar
        var radarCard = new Border
        {
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(18, 16)
        };
        _cardBorders.Add(radarCard);

        var radarStack = new StackPanel { Spacing = 12 };
        var radarHead = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var radarHeadLeft = new StackPanel { Spacing = 2 };
        var radarTitle = new TextBlock { Text = "M/S 声像仪", FontSize = 15, FontWeight = FontWeight.SemiBold };
        _primaryTexts.Add(radarTitle);
        radarHeadLeft.Children.Add(radarTitle);

        var radarSub = new TextBlock
        {
            Text = "由宽度与增益推导的能量分布椭圆；虚线圆为 0dB 参考。",
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap
        };
        _mutedTexts.Add(radarSub);
        radarHeadLeft.Children.Add(radarSub);
        Grid.SetColumn(radarHeadLeft, 0);
        radarHead.Children.Add(radarHeadLeft);

        _radarDragPill = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 3),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0)
        };
        var dragRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        _radarDragIcon = new PathIcon
        {
            Width = 10,
            Height = 10,
            Data = Geometry.Parse("M9,3L5,7H8V14H10V7H13M16,17V10H14V17H11L15,21L19,17H16Z"),
            VerticalAlignment = VerticalAlignment.Center
        };
        _radarDragText = new TextBlock { Text = "可拖动 · 调整场宽", FontSize = 10.5, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center };
        dragRow.Children.Add(_radarDragIcon);
        dragRow.Children.Add(_radarDragText);
        _radarDragPill.Child = dragRow;
        Grid.SetColumn(_radarDragPill, 1);
        radarHead.Children.Add(_radarDragPill);
        radarStack.Children.Add(radarHead);

        var radarStage = new Border
        {
            Height = 312,
            CornerRadius = new CornerRadius(12),
            Background = Brush.Parse("#0B0F19"),
            BorderBrush = Brush.Parse("#78334155"),
            BorderThickness = new Thickness(1),
            ClipToBounds = true
        };
        _radarCanvas = new StereoRadarCanvas
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        _radarCanvas.WidthDragged += newWidth =>
        {
            _draftWidth = newWidth;
            PushDraftToEngine(persist: false);
        };
        radarStage.Child = _radarCanvas;
        radarStack.Children.Add(radarStage);

        // Energy & Correlation Footer
        var footerCard = new Border
        {
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 10)
        };
        _softBorders.Add(footerCard);

        var footerStack = new StackPanel { Spacing = 7 };
        var energyRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*") };
        _statMidEnergy = new TextBlock { Text = "中置能量: M × 1.00 (0.0 dB)", FontSize = 11.5, FontWeight = FontWeight.Medium };
        _secondaryTexts.Add(_statMidEnergy);
        Grid.SetColumn(_statMidEnergy, 0);
        energyRow.Children.Add(_statMidEnergy);

        _statSideEnergy = new TextBlock { Text = "侧向能量: S × 1.00 (0.0 dB)", FontSize = 11.5, FontWeight = FontWeight.Medium, HorizontalAlignment = HorizontalAlignment.Right };
        _secondaryTexts.Add(_statSideEnergy);
        Grid.SetColumn(_statSideEnergy, 1);
        energyRow.Children.Add(_statSideEnergy);
        footerStack.Children.Add(energyRow);

        var corrRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        var corrLbl = new TextBlock { Text = "声像相关性", FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        _mutedTexts.Add(corrLbl);
        Grid.SetColumn(corrLbl, 0);
        corrRow.Children.Add(corrLbl);

        _corrTrack = new Border
        {
            Height = 6,
            CornerRadius = new CornerRadius(3),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 8, 0)
        };
        var trackGrid = new Grid();
        _corrFill = new Border
        {
            Width = 34,
            Height = 6,
            CornerRadius = new CornerRadius(3),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        trackGrid.Children.Add(_corrFill);
        _corrTrack.Child = trackGrid;
        Grid.SetColumn(_corrTrack, 1);
        corrRow.Children.Add(_corrTrack);

        _corrText = new TextBlock { Text = "+0.00 (边缘 · 宽体临界)", FontSize = 11, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(_corrText, 2);
        corrRow.Children.Add(_corrText);
        footerStack.Children.Add(corrRow);

        footerCard.Child = footerStack;
        radarStack.Children.Add(footerCard);
        radarCard.Child = radarStack;
        Grid.SetColumn(radarCard, 0);
        stageGrid.Children.Add(radarCard);

        // Right Card: Presets & Parameter Controls
        var controlsCard = new Border
        {
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(20, 16)
        };
        _cardBorders.Add(controlsCard);

        var rightStack = new StackPanel { Spacing = 14 };

        // Section A: Presets
        var presetsSec = new StackPanel { Spacing = 10 };
        var presetsHead = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var presetsLeft = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        _presetsIcon = new PathIcon
        {
            Width = 13,
            Height = 13,
            Data = Geometry.Parse("M12,2L14.5,9H22L16,13.5L18.5,20.5L12,16L5.5,20.5L8,13.5L2,9H9.5L12,2Z"),
            VerticalAlignment = VerticalAlignment.Center
        };
        presetsLeft.Children.Add(_presetsIcon);
        var presetsTitle = new TextBlock { Text = "快速预设 (PRESETS)", FontSize = 13, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center };
        _primaryTexts.Add(presetsTitle);
        presetsLeft.Children.Add(presetsTitle);
        Grid.SetColumn(presetsLeft, 0);
        presetsHead.Children.Add(presetsLeft);

        var presetsSub = new TextBlock { Text = "一键套用经典声像比例", FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
        _mutedTexts.Add(presetsSub);
        Grid.SetColumn(presetsSub, 1);
        presetsHead.Children.Add(presetsSub);
        presetsSec.Children.Add(presetsHead);

        // 2-row grid with spacer columns/rows
        var capsulesGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,8,*,8,*"),
            RowDefinitions = new RowDefinitions("Auto,8,Auto")
        };
        for (int i = 0; i < Presets.Length; i++)
        {
            Button pBtn = CreatePresetCapsule(Presets[i]);
            int row = i < 3 ? 0 : 2;
            int col = i < 3 ? i * 2 : (i - 3) * 2;
            Grid.SetRow(pBtn, row);
            Grid.SetColumn(pBtn, col);
            if (i == 4)
            {
                Grid.SetColumnSpan(pBtn, 3);
            }
            capsulesGrid.Children.Add(pBtn);
        }
        presetsSec.Children.Add(capsulesGrid);
        rightStack.Children.Add(presetsSec);

        var div = new Border { Height = 1, Margin = new Thickness(0, 2) };
        _dividerLines.Add(div);
        rightStack.Children.Add(div);

        // Section B: Parameter Controls
        var controlsSec = new StackPanel { Spacing = 11 };
        var controlsHead = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var controlsLeft = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        _controlsIcon = new PathIcon
        {
            Width = 13,
            Height = 13,
            Data = Geometry.Parse("M3,17V19H9V17H3M3,5V7H13V5H3M13,21V19H21V17H13V15H11V21H13M7,9V11H3V13H7V15H9V9H7M21,13V11H11V13H21M15,9H17V7H21V5H17V3H15V9Z"),
            VerticalAlignment = VerticalAlignment.Center
        };
        controlsLeft.Children.Add(_controlsIcon);
        var controlsTitle = new TextBlock { Text = "参数控制 (CONTROLS)", FontSize = 13, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center };
        _primaryTexts.Add(controlsTitle);
        controlsLeft.Children.Add(controlsTitle);
        Grid.SetColumn(controlsLeft, 0);
        controlsHead.Children.Add(controlsLeft);

        var controlsHint = new TextBlock { Text = "双击滑块可恢复默认", FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
        _mutedTexts.Add(controlsHint);
        Grid.SetColumn(controlsHint, 1);
        controlsHead.Children.Add(controlsHint);
        controlsSec.Children.Add(controlsHead);

        controlsSec.Children.Add(CreateSliderCard(
            "场宽 (Stereo Width)",
            "0% (单声道) 至 200% (超宽)",
            0.0, 200.0, 1.0, 100.0, 0.5,
            out _sliderWidth, out _valWidth,
            val =>
            {
                _draftWidth = Math.Clamp(val / 100.0, 0.0, 2.0);
                PushDraftToEngine(persist: false);
            }));

        controlsSec.Children.Add(CreateSliderCard(
            "中置增益 (Mid Gain)",
            "调整居中人声与主乐器音量权重",
            -12.0, 6.0, 0.1, 0.0, 0.05,
            out _sliderMid, out _valMid,
            val =>
            {
                _draftMidGainDb = Math.Clamp(val, -12.0, 6.0);
                PushDraftToEngine(persist: false);
            }));

        controlsSec.Children.Add(CreateSliderCard(
            "侧向增益 (Side Gain)",
            "增强或抑制声场两侧空间氛围",
            -12.0, 6.0, 0.1, 0.0, 0.05,
            out _sliderSide, out _valSide,
            val =>
            {
                _draftSideGainDb = Math.Clamp(val, -12.0, 6.0);
                PushDraftToEngine(persist: false);
            }));

        controlsSec.Children.Add(CreateSliderCard(
            "单声道低频保留 (Mono Bass)",
            "将设定频点以下合并为单声道，保障低音下潜扎实",
            20.0, 300.0, 1.0, 80.0, 0.5,
            out _sliderMonoBass, out _valMonoBass,
            val =>
            {
                _draftMonoBassHz = Math.Clamp(val, 20.0, 300.0);
                PushDraftToEngine(persist: false);
            }));

        rightStack.Children.Add(controlsSec);
        controlsCard.Child = rightStack;
        Grid.SetColumn(controlsCard, 2);
        stageGrid.Children.Add(controlsCard);
        root.Children.Add(stageGrid);

        // ── Row 3: Bottom Triple Colored Stats Cards ──
        var statsGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,16,*,16,*") };
        var c1 = CreateBottomStatCard(
            "立体声场宽",
            "M17,17H7V14L3,18L7,22V19H19V13H17M7,7H17V10L21,6L17,2V5H5V11H7V7Z",
            "100%",
            "原声平衡",
            "#4F46E5",
            "#A5B4FC",
            out _bottomWidthBig,
            out _bottomWidthSub);
        Grid.SetColumn(c1, 0);
        statsGrid.Children.Add(c1);

        var c2 = CreateBottomStatCard(
            "中置偏置 (Mid)",
            "M14,3.23V5.29C16.89,6.15 19,8.83 19,12C19,15.17 16.89,17.84 14,18.7V20.77C18,19.86 21,16.28 21,12C21,7.72 18,4.14 14,3.23M3,9V15H7L12,20V4L7,9H3Z",
            "0.0 dB",
            "中央人声基准",
            "#059669",
            "#34D399",
            out _bottomMidBig,
            out _bottomMidSub);
        Grid.SetColumn(c2, 2);
        statsGrid.Children.Add(c2);

        var c3 = CreateBottomStatCard(
            "侧向增益 (Side)",
            "M3,17V19H9V17H3M3,5V7H13V5H3M13,21V19H21V17H13V15H11V21H13M7,9V11H3V13H7V15H9V9H7M21,13V11H11V13H21M15,9H17V7H21V5H17V3H15V9Z",
            "0.0 dB",
            "自然空间感",
            "#8B5CF6",
            "#C4B5FD",
            out _bottomSideBig,
            out _bottomSideSub);
        Grid.SetColumn(c3, 4);
        statsGrid.Children.Add(c3);
        root.Children.Add(statsGrid);

        // ── Row 4: Bottom Tip Banner ──
        var tipBanner = new Border
        {
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(16, 11)
        };
        _softBorders.Add(tipBanner);
        var tipRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center
        };
        _tipIcon = new PathIcon
        {
            Width = 15,
            Height = 15,
            Data = Geometry.Parse("M11,9H13V7H11M12,20C7.59,20 4,16.41 4,12C4,7.59 7.59,4 12,4C16.41,4 20,7.59 20,12C20,16.41 16.41,20 12,20M12,2A10,10 0 0,0 2,12A10,10 0 0,0 12,22A10,10 0 0,0 22,12A10,10 0 0,0 12,2M11,17H13V11H11V17Z"),
            VerticalAlignment = VerticalAlignment.Center
        };
        tipRow.Children.Add(_tipIcon);

        var tipText = new TextBlock
        {
            Text = "双击滑块可恢复默认值。高宽度的侧向声场建议配合低频保留，以保持低音下潜扎实。",
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        _secondaryTexts.Add(tipText);
        tipRow.Children.Add(tipText);
        tipBanner.Child = tipRow;
        root.Children.Add(tipBanner);

        Content = root;
    }

    private Button CreatePresetCapsule(StereoPreset preset)
    {
        var btn = new Button
        {
            Height = 44,
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 4),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        var sp = new StackPanel { Spacing = 2, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var tTb = new TextBlock { Text = preset.Name, FontSize = 12, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
        var sTb = new TextBlock { Text = preset.Subtitle, FontSize = 9.5, HorizontalAlignment = HorizontalAlignment.Center };
        sp.Children.Add(tTb);
        sp.Children.Add(sTb);
        btn.Content = sp;
        btn.Click += (_, _) =>
        {
            _draftWidth = preset.Width;
            _draftMidGainDb = preset.MidDb;
            _draftSideGainDb = preset.SideDb;
            _draftMonoBassHz = preset.MonoBassHz;
            PushDraftToEngine(persist: false);
        };
        _presetButtons.Add((btn, preset, tTb, sTb));
        return btn;
    }

    private Border CreateSliderCard(
        string label,
        string tip,
        double min,
        double max,
        double step,
        double defaultVal,
        double guardTol,
        out Slider sliderOut,
        out TextBlock valTextOut,
        Action<double> onChanged)
    {
        var card = new Border
        {
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 8)
        };
        _softBorders.Add(card);

        var sp = new StackPanel { Spacing = 3 };
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var labelStack = new StackPanel { Spacing = 1 };
        var lTb = new TextBlock { Text = label, FontSize = 12.5, FontWeight = FontWeight.SemiBold };
        _primaryTexts.Add(lTb);
        labelStack.Children.Add(lTb);

        var tTb = new TextBlock { Text = tip, FontSize = 10 };
        _mutedTexts.Add(tTb);
        labelStack.Children.Add(tTb);
        Grid.SetColumn(labelStack, 0);
        head.Children.Add(labelStack);

        var vTb = new TextBlock { FontSize = 13, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(vTb, 1);
        head.Children.Add(vTb);
        sp.Children.Add(head);

        var slider = new Slider
        {
            Minimum = min,
            Maximum = max,
            SmallChange = step,
            LargeChange = step * 5,
            TickFrequency = step,
            IsSnapToTickEnabled = true,
            Value = defaultVal
        };
        double lastCommitted = defaultVal;
        slider.ValueChanged += (_, e) =>
        {
            if (_suppressUiEvents)
            {
                lastCommitted = e.NewValue;
                return;
            }
            if (Math.Abs(e.NewValue - lastCommitted) < guardTol) return;
            lastCommitted = e.NewValue;
            onChanged(e.NewValue);
        };
        slider.DoubleTapped += (_, e) =>
        {
            slider.Value = defaultVal;
            e.Handled = true;
        };
        card.DoubleTapped += (_, e) =>
        {
            slider.Value = defaultVal;
            e.Handled = true;
        };

        sp.Children.Add(slider);
        card.Child = sp;

        sliderOut = slider;
        valTextOut = vTb;
        return card;
    }

    private Border CreateBottomStatCard(
        string title,
        string svgPath,
        string initialBig,
        string initialSub,
        string lightHex,
        string darkHex,
        out TextBlock bigOut,
        out TextBlock subOut)
    {
        var card = new Border
        {
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(16, 14)
        };
        _cardBorders.Add(card);

        var sp = new StackPanel { Spacing = 6 };
        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var tTb = new TextBlock { Text = title, FontSize = 12, FontWeight = FontWeight.Medium };
        _mutedTexts.Add(tTb);
        Grid.SetColumn(tTb, 0);
        top.Children.Add(tTb);

        var icon = new PathIcon
        {
            Width = 14,
            Height = 14,
            Data = Geometry.Parse(svgPath),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(icon, 1);
        top.Children.Add(icon);
        sp.Children.Add(top);

        bigOut = new TextBlock { Text = initialBig, FontSize = 24, FontWeight = FontWeight.Bold };
        sp.Children.Add(bigOut);

        subOut = new TextBlock { Text = initialSub, FontSize = 11 };
        _mutedTexts.Add(subOut);
        sp.Children.Add(subOut);

        _bottomAccents.Add((icon, bigOut, lightHex, darkHex));
        card.Child = sp;
        return card;
    }

    private void ApplyThemePalette()
    {
        bool isLight = ThemeService.IsLightTheme;

        var cardBg = Brush.Parse(isLight ? "#CCFFFFFF" : "#18FFFFFF");
        var cardBorder = Brush.Parse(isLight ? "#B8CBD5E1" : "#28FFFFFF");
        var softBg = Brush.Parse(isLight ? "#DCF1F5F9" : "#12FFFFFF");
        var softBorder = Brush.Parse(isLight ? "#CBD5E1" : "#22FFFFFF");
        var divBrush = Brush.Parse(isLight ? "#E2E8F0" : "#22FFFFFF");
        var primaryText = Brush.Parse(isLight ? "#0F172A" : "#F8FAFC");
        var secondaryText = Brush.Parse(isLight ? "#334155" : "#CBD5E1");
        var mutedText = Brush.Parse(isLight ? "#64748B" : "#94A3B8");
        var accentBrush = Brush.Parse(isLight ? "#4F46E5" : "#A5B4FC");
        var accentSoftBg = Brush.Parse(isLight ? "#EEF2FF" : "#2D6366F1");
        var accentSoftBorder = Brush.Parse(isLight ? "#C7D2FE" : "#55818CF8");

        _headerIconCircle.Background = accentSoftBg;
        _headerIcon.Foreground = accentBrush;
        _breadcrumbText.Foreground = accentBrush;
        _headerWidthBig.Foreground = accentBrush;

        _radarDragPill.Background = accentSoftBg;
        _radarDragPill.BorderBrush = accentSoftBorder;
        _radarDragIcon.Foreground = accentBrush;
        _radarDragText.Foreground = accentBrush;

        _presetsIcon.Foreground = accentBrush;
        _controlsIcon.Foreground = accentBrush;
        _tipIcon.Foreground = accentBrush;
        _valWidth.Foreground = accentBrush;
        _valMid.Foreground = accentBrush;
        _valSide.Foreground = accentBrush;
        _valMonoBass.Foreground = accentBrush;

        _corrTrack.Background = Brush.Parse(isLight ? "#CBD5E1" : "#33FFFFFF");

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
        foreach (Border d in _dividerLines) d.Background = divBrush;
        foreach (TextBlock tb in _primaryTexts) tb.Foreground = primaryText;
        foreach (TextBlock tb in _secondaryTexts) tb.Foreground = secondaryText;
        foreach (TextBlock tb in _mutedTexts) tb.Foreground = mutedText;

        foreach (var (icon, bigTb, lHex, dHex) in _bottomAccents)
        {
            var b = Brush.Parse(isLight ? lHex : dHex);
            icon.Foreground = b;
            bigTb.Foreground = b;
        }

        _btnReset.Background = Brush.Parse(isLight ? "#FFFFFF" : "#1AFFFFFF");
        _btnReset.BorderBrush = Brush.Parse(isLight ? "#CBD5E1" : "#30FFFFFF");
        _resetIcon.Foreground = mutedText;
        _resetText.Foreground = secondaryText;
    }
}
