using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Threading;
using FurinaPlayer.Audio.Dsp;
using FurinaPlayer.Avalonia.Services;
using SkiaSharp;

namespace FurinaPlayer.Avalonia.Controls;

/// <summary>
/// Interactive circular radial-arc rotary knob matching iZotope Neoverb Pro styling.
/// Supports vertical drag, mouse wheel nudging, and double-tap reset.
/// </summary>
public sealed class NeoverbRotaryKnob : Control
{
    private double _min;
    private double _max = 100.0;
    private double _value;
    private double _defaultValue;
    private double _step = 1.0;
    private bool _engineActive = true;
    private bool _isDragging;
    private Point _dragStart;
    private double _dragStartVal;

    public string Caption { get; set; } = string.Empty;
    public Color AccentColor { get; set; } = Color.FromRgb(14, 165, 233);
    public Func<double, string>? ValueFormatter { get; set; }
    public event Action<double>? ValueChanged;

    public NeoverbRotaryKnob(
        string caption,
        double min,
        double max,
        double defaultValue,
        Color accentColor,
        double step = 1.0,
        Func<double, string>? formatter = null)
    {
        Caption = caption;
        _min = min;
        _max = max;
        _value = defaultValue;
        _defaultValue = defaultValue;
        AccentColor = accentColor;
        _step = step;
        ValueFormatter = formatter;
        Width = 64;
        Height = 68;
        ClipToBounds = false;
        Cursor = new Cursor(StandardCursorType.SizeNorthSouth);
        DoubleTapped += (_, e) =>
        {
            SetValueFromUser(_defaultValue);
            e.Handled = true;
        };
    }

    public double Value
    {
        get => _value;
        set
        {
            double clamped = Math.Clamp(value, _min, _max);
            if (Math.Abs(_value - clamped) > 1e-6)
            {
                _value = clamped;
                InvalidateVisual();
            }
        }
    }

    public bool EngineActive
    {
        get => _engineActive;
        set
        {
            if (_engineActive != value)
            {
                _engineActive = value;
                InvalidateVisual();
            }
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _isDragging = true;
            _dragStart = e.GetPosition(this);
            _dragStartVal = _value;
            e.Pointer.Capture(this);
            e.Handled = true;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_isDragging) return;
        double dy = _dragStart.Y - e.GetPosition(this).Y;
        double normDelta = dy / 130.0;
        SetValueFromUser(_dragStartVal + normDelta * (_max - _min));
        e.Handled = true;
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

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        double mult = e.Delta.Y >= 0 ? 1.0 : -1.0;
        double inc = Math.Max(_step, (_max - _min) / 40.0);
        SetValueFromUser(_value + mult * inc);
        e.Handled = true;
    }

    private void SetValueFromUser(double raw)
    {
        double snapped = _step > 0 ? Math.Round(raw / _step) * _step : raw;
        double clamped = Math.Clamp(snapped, _min, _max);
        if (Math.Abs(_value - clamped) > 1e-6)
        {
            _value = clamped;
            InvalidateVisual();
            ValueChanged?.Invoke(_value);
        }
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        double w = Bounds.Width;
        double h = Bounds.Height;
        if (w < 20 || h < 20) return;

        bool isLight = ThemeService.IsLightTheme;
        double radius = Math.Min(w, h - 16) * 0.44;
        var center = new Point(w * 0.5, radius + 4);

        // Background disc
        IBrush discFill = Brush.Parse(isLight ? "#EFF6FF" : "#111419");
        IBrush trackStroke = Brush.Parse(isLight ? "#CBD5E1" : "#2D333E");
        context.DrawEllipse(discFill, null, center, radius - 1.5, radius - 1.5);

        // 270 deg arc (135 deg -> 405 deg)
        const double startDeg = 135.0;
        const double sweepTotal = 270.0;
        DrawArc(context, center, radius, startDeg, sweepTotal, new Pen(trackStroke, 3.0, lineCap: PenLineCap.Round));

        double norm = Math.Clamp((_value - _min) / Math.Max(1e-6, _max - _min), 0.0, 1.0);
        Color activeCol = _engineActive ? AccentColor : (isLight ? Color.FromRgb(148, 163, 184) : Color.FromRgb(100, 116, 139));
        if (norm > 0.004)
        {
            DrawArc(
                context,
                center,
                radius,
                startDeg,
                sweepTotal * norm,
                new Pen(new SolidColorBrush(activeCol), 3.2, lineCap: PenLineCap.Round));
        }

        string text = ValueFormatter != null
            ? ValueFormatter(_value)
            : (_step < 0.2 ? _value.ToString("0.00", CultureInfo.InvariantCulture) : _value.ToString("0", CultureInfo.InvariantCulture));
        var valTf = new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);
        var capTf = new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Medium);

        IBrush textFg = Brush.Parse(_engineActive
            ? (isLight ? "#0F172A" : "#F8FAFC")
            : (isLight ? "#94A3B8" : "#64748B"));
        IBrush capFg = Brush.Parse(isLight ? "#475569" : "#94A3B8");

        var ftVal = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, valTf, 11.5, textFg);
        context.DrawText(ftVal, new Point(center.X - ftVal.Width * 0.5, center.Y - ftVal.Height * 0.5));

        if (!string.IsNullOrEmpty(Caption))
        {
            var ftCap = new FormattedText(Caption, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, capTf, 10.5, capFg);
            context.DrawText(ftCap, new Point(w * 0.5 - ftCap.Width * 0.5, center.Y + radius + 5));
        }
    }

    private static void DrawArc(DrawingContext ctx, Point center, double radius, double startDeg, double sweepDeg, Pen pen)
    {
        if (sweepDeg <= 0.1) return;
        double sRad = startDeg * Math.PI / 180.0;
        double eRad = (startDeg + Math.Min(359.5, sweepDeg)) * Math.PI / 180.0;
        var p0 = new Point(center.X + radius * Math.Cos(sRad), center.Y + radius * Math.Sin(sRad));
        var p1 = new Point(center.X + radius * Math.Cos(eRad), center.Y + radius * Math.Sin(eRad));

        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            g.BeginFigure(p0, isFilled: false);
            g.ArcTo(p1, new Size(radius, radius), 0.0, sweepDeg > 180.0, SweepDirection.Clockwise);
            g.EndFigure(isClosed: false);
        }
        ctx.DrawGeometry(null, pen, geo);
    }
}

/// <summary>
/// Interactive inline miniature curve display for Reflections Lowpass, Tail Crossover Hi/Lo Balance,
/// and Tail Damping Frequency, matching iZotope Neoverb Pro's Tone section.
/// </summary>
public sealed class NeoverbMiniCurveBox : Control
{
    public enum CurveKind { Lowpass, Crossover, Damping }

    private double _normalized = 0.5;
    private string _displayText = "415";
    private bool _engineActive = true;
    private bool _isDragging;
    private Point _dragStart;
    private double _dragStartNorm;

    public CurveKind Kind { get; }
    public Color AccentColor { get; set; }
    public double DefaultNormalized { get; set; } = 0.5;
    public event Action<double>? NormalizedChanged;

    public NeoverbMiniCurveBox(CurveKind kind, Color accent, double initialNorm = 0.5, string initialText = "")
    {
        Kind = kind;
        AccentColor = accent;
        _normalized = Math.Clamp(initialNorm, 0.0, 1.0);
        DefaultNormalized = _normalized;
        _displayText = initialText;
        Width = 96;
        Height = 36;
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.SizeAll);
        DoubleTapped += (_, e) =>
        {
            _normalized = DefaultNormalized;
            InvalidateVisual();
            NormalizedChanged?.Invoke(_normalized);
            e.Handled = true;
        };
    }

    public void UpdateState(double normalized, string text, bool active)
    {
        _normalized = Math.Clamp(normalized, 0.0, 1.0);
        _displayText = text;
        _engineActive = active;
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _isDragging = true;
            _dragStart = e.GetPosition(this);
            _dragStartNorm = _normalized;
            e.Pointer.Capture(this);
            e.Handled = true;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_isDragging) return;
        Point cur = e.GetPosition(this);
        double delta = Kind == CurveKind.Crossover
            ? (_dragStart.Y - cur.Y) / 70.0
            : (cur.X - _dragStart.X) / 90.0;
        _normalized = Math.Clamp(_dragStartNorm + delta, 0.0, 1.0);
        InvalidateVisual();
        NormalizedChanged?.Invoke(_normalized);
        e.Handled = true;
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

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        double w = Bounds.Width;
        double h = Bounds.Height;
        if (w < 24 || h < 16) return;

        bool isLight = ThemeService.IsLightTheme;
        var rect = new Rect(0.5, 0.5, w - 1, h - 1);
        IBrush boxBg = Brush.Parse(isLight ? "#F1F5F9" : "#111419");
        IBrush boxBorder = Brush.Parse(isLight ? "#CBD5E1" : "#343B46");
        context.DrawRectangle(boxBg, new Pen(boxBorder, 1.0), new RoundedRect(rect, 4.0));

        Color c = _engineActive ? AccentColor : Color.FromRgb(120, 130, 145);
        IBrush fillBrush = new SolidColorBrush(Color.FromArgb(62, c.R, c.G, c.B));
        var linePen = new Pen(new SolidColorBrush(Color.FromArgb(220, c.R, c.G, c.B)), 1.6);

        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            if (Kind == CurveKind.Crossover)
            {
                double loY = h - 4 - (1.0 - _normalized) * (h - 10);
                double hiY = h - 4 - _normalized * (h - 10);
                g.BeginFigure(new Point(2, h - 2), true);
                g.LineTo(new Point(2, loY));
                g.LineTo(new Point(w * 0.42, loY));
                g.CubicBezierTo(new Point(w * 0.50, loY), new Point(w * 0.50, hiY), new Point(w * 0.58, hiY));
                g.LineTo(new Point(w - 2, hiY));
                g.LineTo(new Point(w - 2, h - 2));
                g.EndFigure(true);
            }
            else
            {
                double cutoffX = Math.Clamp(0.18 + _normalized * 0.72, 0.16, 0.92) * w;
                g.BeginFigure(new Point(2, h - 2), true);
                g.LineTo(new Point(2, 6));
                g.LineTo(new Point(cutoffX * 0.65, 6));
                g.CubicBezierTo(new Point(cutoffX * 0.90, 6), new Point(cutoffX, h * 0.58), new Point(Math.Min(w - 2, cutoffX + 18), h - 3));
                g.LineTo(new Point(w - 2, h - 2));
                g.EndFigure(true);
            }
        }
        context.DrawGeometry(fillBrush, linePen, geo);

        if (!string.IsNullOrEmpty(_displayText))
        {
            var tf = new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);
            IBrush fg = Brush.Parse(isLight ? "#0F172A" : "#F8FAFC");
            var ft = new FormattedText(_displayText, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, tf, 11.0, fg);
            var pillRect = new Rect(w * 0.5 - (ft.Width + 10) * 0.5, h * 0.5 - 8.5, ft.Width + 10, 17);
            context.DrawRectangle(Brush.Parse(isLight ? "#E6FFFFFF" : "#D016191F"), null, new RoundedRect(pillRect, 3.0));
            context.DrawText(ft, new Point(w * 0.5 - ft.Width * 0.5, h * 0.5 - ft.Height * 0.5));
        }
    }
}

/// <summary>
/// Full iZotope Neoverb Pro Workbench Control (Avalonia + SkiaSharp),
/// featuring the Toggleable Blend Pad <-> 3-Engine Advanced Matrix view,
/// 2D Mod XY Pad (RandomFat / Pitch), Pre-Delay & Smooth Rotary Dials, Vertical Dry/Wet & Level Faders,
/// Interactive Pre EQ / Reverb EQ with Auto Cut / Unmask + Filter Shape & Inspector Strip,
/// Inline Reverb Assistant Drawer, Factory Preset Switcher, and Dual Light/Dark Themes.
/// </summary>
public sealed class NeoverbWorkbenchControl : UserControl
{
    private sealed class SkiaCanvasView : Control
    {
        private readonly Action<SKCanvas, float, float> _paint;

        public SkiaCanvasView(Action<SKCanvas, float, float> paint)
        {
            _paint = paint;
            ClipToBounds = true;
        }

        public override void Render(DrawingContext context)
        {
            Rect bounds = new Rect(0, 0, Bounds.Width, Bounds.Height);
            context.FillRectangle(Brushes.Transparent, bounds);
            if (Bounds.Width > 2 && Bounds.Height > 2)
            {
                context.Custom(new SkiaDrawOp(bounds, _paint));
            }
        }

        private sealed class SkiaDrawOp : ICustomDrawOperation
        {
            private readonly Rect _bounds;
            private readonly Action<SKCanvas, float, float> _paint;

            public SkiaDrawOp(Rect bounds, Action<SKCanvas, float, float> paint)
            {
                _bounds = bounds;
                _paint = paint;
            }

            public Rect Bounds => _bounds;
            public bool HitTest(Point p) => _bounds.Contains(p);
            public bool Equals(ICustomDrawOperation? other) => false;
            public void Dispose() { }

            public void Render(ImmediateDrawingContext context)
            {
                var leaseFeature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
                if (leaseFeature == null) return;
                using var lease = leaseFeature.Lease();
                SKCanvas canvas = lease.SkCanvas;
                canvas.Save();
                canvas.ClipRect(new SKRect(0, 0, (float)_bounds.Width, (float)_bounds.Height));
                _paint(canvas, (float)_bounds.Width, (float)_bounds.Height);
                canvas.Restore();
            }
        }
    }

    private static readonly Color CyanColor = Color.FromRgb(14, 165, 233);
    private static readonly Color MagentaColor = Color.FromRgb(217, 70, 239);
    private static readonly Color CoralColor = Color.FromRgb(249, 115, 22);
    private static readonly Color SilverColor = Color.FromRgb(148, 163, 184);

    private FurinaNeoverbProcessor? _processor;
    private bool _suppressEvents;
    private bool _draggingPad;
    private bool _draggingModXy;
    private bool _draggingDryWet;
    private bool _draggingLevel;
    private int _draggingEqBand = -1;
    private int _selectedEqBand;
    private int _activeEqTab; // 0 = Pre EQ, 1 = Reverb EQ
    private bool _advancedExpanded;
    private bool _assistantOpen;

    // Assistant draft state
    private string _assistStyle = "vocal";
    private string _assistSize = "medium";
    private string _assistTone = "clean";

    // Theme tracked lists
    private readonly List<Border> _cardBorders = new();
    private readonly List<Border> _dividerLines = new();
    private readonly List<Button> _insetButtons = new();
    private readonly List<TextBlock> _primaryTexts = new();
    private readonly List<TextBlock> _secondaryTexts = new();
    private readonly List<TextBlock> _mutedTexts = new();

    // Header controls
    private Border _headerBarCard = null!;
    private ComboBox _presetCombo = null!;
    private Button _btnPrevPreset = null!;
    private Button _btnNextPreset = null!;
    private Button _btnAssist = null!;
    private TextBlock _assistBtnText = null!;
    private Button _btnAdvancedToggle = null!;
    private TextBlock _advancedToggleText = null!;
    private Button _btnReset = null!;
    private Button _btnPower = null!;
    private TextBlock _powerText = null!;

    // Reverb Assistant Drawer (Secondary View 2)
    private Border _assistantDrawer = null!;
    private readonly List<(Button Btn, TextBlock Text, string Key)> _assistStyleBtns = new();
    private readonly List<(Button Btn, TextBlock Text, string Key)> _assistSizeBtns = new();
    private readonly List<(Button Btn, TextBlock Text, string Key)> _assistToneBtns = new();

    // Left view switcher: Blend Pad vs Advanced 3-Engine Panel (Secondary View 1)
    private Control _blendPadHost = null!;
    private Control _advancedHost = null!;

    // Blend Pad Mode controls
    private Border _padCard = null!;
    private SkiaCanvasView _blendPadCanvas = null!;
    private TextBlock _reflDbText = null!;
    private TextBlock _plateDbText = null!;
    private TextBlock _hallDbText = null!;
    private Button _btnQuickReflEnable = null!;
    private Button _btnQuickPlateEnable = null!;
    private Button _btnQuickHallEnable = null!;
    private NeoverbRotaryKnob _quickReflSpace = null!;
    private NeoverbRotaryKnob _quickPlateSpace = null!;
    private NeoverbRotaryKnob _quickHallSpace = null!;
    private TextBlock _quickPlateFlavorText = null!;
    private TextBlock _quickHallFlavorText = null!;

    // Advanced Mode controls
    private Button _btnAdvReflEnable = null!;
    private Button _btnAdvPlateEnable = null!;
    private Button _btnAdvHallEnable = null!;
    private TextBlock _advPlateFlavorText = null!;
    private TextBlock _advHallFlavorText = null!;
    private NeoverbRotaryKnob _advReflSpace = null!;
    private NeoverbRotaryKnob _advReflTime = null!;
    private NeoverbRotaryKnob _advReflSize = null!;
    private NeoverbRotaryKnob _advReflDiff = null!;
    private NeoverbRotaryKnob _advReflAngle = null!;
    private NeoverbMiniCurveBox _advReflLowpassBox = null!;

    private NeoverbRotaryKnob _advPlateSpace = null!;
    private Button _advTail1SyncBtn = null!;
    private NeoverbRotaryKnob _advPlateTime = null!;
    private NeoverbRotaryKnob _advPlateSize = null!;
    private NeoverbRotaryKnob _advPlateDiff = null!;
    private NeoverbRotaryKnob _advPlateAttack = null!;
    private NeoverbMiniCurveBox _advPlateCrossBox = null!;
    private Slider _advPlateCrossSlider = null!;
    private NeoverbMiniCurveBox _advPlateDampBox = null!;
    private Slider _advPlateDampSlider = null!;

    private NeoverbRotaryKnob _advHallSpace = null!;
    private Button _advTail2SyncBtn = null!;
    private NeoverbRotaryKnob _advHallTime = null!;
    private NeoverbRotaryKnob _advHallSize = null!;
    private NeoverbRotaryKnob _advHallDiff = null!;
    private NeoverbRotaryKnob _advHallAttack = null!;
    private NeoverbMiniCurveBox _advHallCrossBox = null!;
    private Slider _advHallCrossSlider = null!;
    private NeoverbMiniCurveBox _advHallDampBox = null!;
    private Slider _advHallDampSlider = null!;
    private Button _btnCollapseAdvanced = null!;

    // Right Dock controls (Mod XY + Pre-Delay / Smooth + Dry/Wet / Level)
    private Button _btnModRandom = null!;
    private Button _btnModPitch = null!;
    private TextBlock _modRateText = null!;
    private TextBlock _modDepthText = null!;
    private SkiaCanvasView _modXyCanvas = null!;
    private Button _preDelaySyncBtn = null!;
    private NeoverbRotaryKnob _preDelayKnob = null!;
    private Button _smoothPowerBtn = null!;
    private NeoverbRotaryKnob _smoothKnob = null!;
    private SkiaCanvasView _dryWetFader = null!;
    private SkiaCanvasView _levelFader = null!;
    private TextBlock _dryWetValText = null!;
    private TextBlock _levelValText = null!;

    // Bottom Interactive EQ section
    private Border _eqCard = null!;
    private Button _preEqPowerBtn = null!;
    private Button _btnPreEqTab = null!;
    private Button _revEqPowerBtn = null!;
    private Button _btnRevEqTab = null!;
    private Button _autoCutBtn = null!;
    private TextBlock _autoCutLabel = null!;
    private SkiaCanvasView _eqCanvas = null!;
    private Button _btnBandShapeShelf = null!;
    private Button _btnBandShapeCut = null!;
    private Border _bandShapeWrap = null!;
    private TextBlock _inspFreqText = null!;
    private TextBlock _inspGainText = null!;
    private TextBlock _inspQText = null!;
    private TextBlock _inspBandBadgeText = null!;
    private Button _btnQDown = null!;
    private Button _btnQUp = null!;

    public event Action? ParametersChanged;
    public event Action<int>? ActiveEqTabChanged;
    public event Action<bool>? AdvancedExpandedChanged;
    public event Action<bool>? AssistantOpenChanged;

    public int ActiveEqTab
    {
        get => _activeEqTab;
        set
        {
            int norm = Math.Clamp(value, 0, 1);
            if (_activeEqTab == norm) return;
            _activeEqTab = norm;
            RefreshEqUi();
        }
    }

    public bool AdvancedExpanded
    {
        get => _advancedExpanded;
        set
        {
            if (_advancedExpanded == value) return;
            _advancedExpanded = value;
            UpdateWorkspaceModeVisibility();
            ApplyThemePalette();
        }
    }

    public bool AssistantOpen
    {
        get => _assistantOpen;
        set
        {
            if (_assistantOpen == value) return;
            _assistantOpen = value;
            _assistantDrawer.IsVisible = _assistantOpen;
            ApplyThemePalette();
        }
    }

    public NeoverbWorkbenchControl()
    {
        BuildUi();
        ApplyThemePalette();
        UpdateWorkspaceModeVisibility();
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
        base.OnDetachedFromVisualTree(e);
    }

    private void OnGlobalThemeChanged(string _)
    {
        Dispatcher.UIThread.Post(() =>
        {
            ApplyThemePalette();
            InvalidateAllCanvases();
        });
    }

    public void RefreshVisuals()
    {
        SyncFromProcessor();
        ApplyThemePalette();
        InvalidateAllCanvases();
    }

    public void BindProcessor(FurinaNeoverbProcessor processor)
    {
        _processor = processor;
        SyncFromProcessor();
        ApplyThemePalette();
    }

    public void SyncFromProcessor()
    {
        if (_processor == null) return;
        _suppressEvents = true;
        try
        {
            _powerText.Text = _processor.Enabled ? "已开启" : "已旁路";

            // Reflections Quick + Advanced
            _quickReflSpace.Value = _processor.ReflectionsSpace;
            _quickReflSpace.EngineActive = _processor.ReflectionsEnabled;
            _advReflSpace.Value = _processor.ReflectionsSpace;
            _advReflSpace.EngineActive = _processor.ReflectionsEnabled;
            _advReflTime.Value = _processor.ReflectionsTimeMs;
            _advReflTime.EngineActive = _processor.ReflectionsEnabled;
            _advReflSize.Value = _processor.ReflectionsSize;
            _advReflSize.EngineActive = _processor.ReflectionsEnabled;
            _advReflDiff.Value = _processor.ReflectionsDiffusionPct;
            _advReflDiff.EngineActive = _processor.ReflectionsEnabled;
            _advReflAngle.Value = _processor.ReflectionsAnglePct;
            _advReflAngle.EngineActive = _processor.ReflectionsEnabled;
            _advReflLowpassBox.UpdateState(FreqToNorm(_processor.ReflectionsLowpassHz, 30, 20000), FormatHzShort(_processor.ReflectionsLowpassHz), _processor.ReflectionsEnabled);

            // Tail 1 Quick + Advanced
            string t1Name = Tail1Label(_processor.Tail1Flavor);
            _quickPlateFlavorText.Text = t1Name;
            _advPlateFlavorText.Text = t1Name;
            _quickPlateSpace.Value = _processor.PlateSpace;
            _quickPlateSpace.EngineActive = _processor.PlateEnabled;
            _advPlateSpace.Value = _processor.PlateSpace;
            _advPlateSpace.EngineActive = _processor.PlateEnabled;
            _advPlateTime.Value = _processor.Tail1TimeSec;
            _advPlateTime.EngineActive = _processor.PlateEnabled;
            _advPlateSize.Value = _processor.Tail1Size;
            _advPlateSize.EngineActive = _processor.PlateEnabled;
            _advPlateDiff.Value = _processor.Tail1DiffusionPct;
            _advPlateDiff.EngineActive = _processor.PlateEnabled;
            _advPlateAttack.Value = _processor.Tail1AttackMs;
            _advPlateAttack.EngineActive = _processor.PlateEnabled;
            _advPlateCrossSlider.Value = _processor.Tail1CrossoverHz;
            _advPlateCrossBox.UpdateState(_processor.Tail1HiLoBalance, _processor.Tail1HiLoBalance.ToString("0.0", CultureInfo.InvariantCulture), _processor.PlateEnabled);
            _advPlateDampSlider.Value = _processor.Tail1DampingFactor;
            _advPlateDampBox.UpdateState(FreqToNorm(_processor.Tail1DampingFreqHz, 30, 20000), FormatHzShort(_processor.Tail1DampingFreqHz), _processor.PlateEnabled);

            // Tail 2 Quick + Advanced
            string t2Name = Tail2Label(_processor.HallFlavor);
            _quickHallFlavorText.Text = t2Name;
            _advHallFlavorText.Text = t2Name;
            _quickHallSpace.Value = _processor.HallSpace;
            _quickHallSpace.EngineActive = _processor.HallEnabled;
            _advHallSpace.Value = _processor.HallSpace;
            _advHallSpace.EngineActive = _processor.HallEnabled;
            _advHallTime.Value = _processor.Tail2TimeSec;
            _advHallTime.EngineActive = _processor.HallEnabled;
            _advHallSize.Value = _processor.Tail2Size;
            _advHallSize.EngineActive = _processor.HallEnabled;
            _advHallDiff.Value = _processor.Tail2DiffusionPct;
            _advHallDiff.EngineActive = _processor.HallEnabled;
            _advHallAttack.Value = _processor.Tail2AttackMs;
            _advHallAttack.EngineActive = _processor.HallEnabled;
            _advHallCrossSlider.Value = _processor.Tail2CrossoverHz;
            _advHallCrossBox.UpdateState(_processor.Tail2HiLoBalance, _processor.Tail2HiLoBalance.ToString("0.0", CultureInfo.InvariantCulture), _processor.HallEnabled);
            _advHallDampSlider.Value = _processor.Tail2DampingFactor;
            _advHallDampBox.UpdateState(FreqToNorm(_processor.Tail2DampingFreqHz, 30, 20000), FormatHzShort(_processor.Tail2DampingFreqHz), _processor.HallEnabled);

            // Right Utility Dock
            _modRateText.Text = $"{_processor.ModRateHz:0.00} Hz";
            _modDepthText.Text = $"{_processor.ModDepthPct:0} %";
            _preDelayKnob.Value = _processor.PreDelayMs;
            _smoothKnob.Value = _processor.SmoothPct;
            _smoothKnob.EngineActive = _processor.SmoothEnabled;
            _dryWetValText.Text = $"{_processor.DryWetPct:0} %";
            _levelValText.Text = $"{_processor.LevelDb:+0.0;-0.0;0.0} dB";

            UpdateWeightReadouts();
            UpdateEngineToggleColors();
            UpdateModModeButtons();
            UpdatePowerVisuals();
            StylePowerMiniButton(_preDelaySyncBtn, _processor.PreDelayHostSync, ThemeService.IsLightTheme);
            StylePowerMiniButton(_advTail1SyncBtn, _processor.Tail1HostSync, ThemeService.IsLightTheme);
            StylePowerMiniButton(_advTail2SyncBtn, _processor.Tail2HostSync, ThemeService.IsLightTheme);
            RefreshEqUi();
            InvalidateAllCanvases();
        }
        finally
        {
            _suppressEvents = false;
        }
    }

    private void NotifyChanged()
    {
        ParametersChanged?.Invoke();
    }

    private void InvalidateAllCanvases()
    {
        _blendPadCanvas.InvalidateVisual();
        _modXyCanvas.InvalidateVisual();
        _dryWetFader.InvalidateVisual();
        _levelFader.InvalidateVisual();
        _eqCanvas.InvalidateVisual();
    }

    private void BuildUi()
    {
        var root = new StackPanel { Spacing = 10, Margin = new Thickness(4, 2, 4, 8) };

        // ── 1. Top Plugin Header Bar ──
        _headerBarCard = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14, 9)
        };
        _cardBorders.Add(_headerBarCard);

        var headerGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto") };

        // Brand emblem + Neoverb title
        var brandStack = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 9,
            VerticalAlignment = VerticalAlignment.Center
        };
        var logoBadge = new Border
        {
            Width = 30,
            Height = 30,
            CornerRadius = new CornerRadius(7),
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops = new GradientStops
                {
                    new GradientStop(CyanColor, 0.0),
                    new GradientStop(MagentaColor, 0.55),
                    new GradientStop(CoralColor, 1.0)
                }
            },
            Child = new PathIcon
            {
                Width = 16,
                Height = 16,
                Foreground = Brushes.White,
                Data = Geometry.Parse("M12,2A10,10 0 1,0 22,12A10,10 0 0,0 12,2M12,18A6,6 0 1,1 18,12A6,6 0 0,1 12,18M12,8A4,4 0 1,0 16,12A4,4 0 0,0 12,8Z")
            }
        };
        brandStack.Children.Add(logoBadge);
        var brandTitle = new TextBlock
        {
            Text = "Neoverb",
            FontSize = 18,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _primaryTexts.Add(brandTitle);
        brandStack.Children.Add(brandTitle);
        var proPill = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(40, 217, 70, 239)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(110, 217, 70, 239)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(6, 2),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = "Pro", FontSize = 10.5, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.FromRgb(232, 121, 249)) }
        };
        brandStack.Children.Add(proPill);
        Grid.SetColumn(brandStack, 0);
        headerGrid.Children.Add(brandStack);

        // Preset selector + Prev/Next arrows
        var presetGroup = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            Margin = new Thickness(16, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        _presetCombo = new ComboBox
        {
            MinWidth = 215,
            Height = 32,
            CornerRadius = new CornerRadius(7),
            FontSize = 12,
            PlaceholderText = "选择预设"
        };
        foreach (var p in FurinaNeoverbProcessor.Presets)
        {
            _presetCombo.Items.Add(new ComboBoxItem { Content = $"{p.Category} · {p.Name}", Tag = p });
        }
        _presetCombo.SelectedIndex = 0;
        _presetCombo.SelectionChanged += (_, _) =>
        {
            if (_suppressEvents || _processor == null) return;
            if (_presetCombo.SelectedItem is ComboBoxItem { Tag: NeoverbPreset p })
            {
                _processor.ApplyPreset(p);
                _processor.Enabled = true;
                SyncFromProcessor();
                NotifyChanged();
            }
        };
        presetGroup.Children.Add(_presetCombo);

        _btnPrevPreset = MakeIconStepButton("◀", () => StepPreset(-1));
        _btnNextPreset = MakeIconStepButton("▶", () => StepPreset(+1));
        presetGroup.Children.Add(_btnPrevPreset);
        presetGroup.Children.Add(_btnNextPreset);
        Grid.SetColumn(presetGroup, 1);
        headerGrid.Children.Add(presetGroup);

        // Right toolbar: Reverb Assistant | Advanced Panel toggle | Reset | Bypass
        var toolbarRight = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };

        _assistBtnText = new TextBlock { Text = "Reverb Assistant", FontSize = 12, FontWeight = FontWeight.SemiBold };
        _btnAssist = new Button
        {
            Content = _assistBtnText,
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(12, 6),
            BorderThickness = new Thickness(1)
        };
        _btnAssist.Click += (_, _) =>
        {
            _assistantOpen = !_assistantOpen;
            _assistantDrawer.IsVisible = _assistantOpen;
            ApplyThemePalette();
            AssistantOpenChanged?.Invoke(_assistantOpen);
        };
        toolbarRight.Children.Add(_btnAssist);

        _advancedToggleText = new TextBlock { Text = "高级矩阵 ▶", FontSize = 12, FontWeight = FontWeight.SemiBold };
        _btnAdvancedToggle = new Button
        {
            Content = _advancedToggleText,
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(11, 6),
            BorderThickness = new Thickness(1)
        };
        _btnAdvancedToggle.Click += (_, _) => SetAdvancedExpanded(!_advancedExpanded);
        toolbarRight.Children.Add(_btnAdvancedToggle);

        var resetIcon = new PathIcon
        {
            Width = 13,
            Height = 13,
            Data = Geometry.Parse("M12,5V1L7,6L12,11V7A6,6 0 0,1 18,13A6,6 0 0,1 12,19A6,6 0 0,1 6,13H4A8,8 0 0,0 12,21A8,8 0 0,0 20,13A8,8 0 0,0 12,5Z")
        };
        _btnReset = new Button
        {
            Content = resetIcon,
            Width = 32,
            Height = 32,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(7),
            BorderThickness = new Thickness(1),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        ToolTip.SetTip(_btnReset, "恢复 Neoverb 默认参数");
        _btnReset.Click += (_, _) =>
        {
            if (_processor == null) return;
            _processor.ApplyPreset(FurinaNeoverbProcessor.Presets[0]);
            _presetCombo.SelectedIndex = 0;
            SyncFromProcessor();
            NotifyChanged();
        };
        toolbarRight.Children.Add(_btnReset);

        _powerText = new TextBlock { Text = "已旁路", FontSize = 12, FontWeight = FontWeight.SemiBold };
        _btnPower = new Button
        {
            Content = _powerText,
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(12, 6),
            BorderThickness = new Thickness(1)
        };
        _btnPower.Click += (_, _) =>
        {
            if (_suppressEvents || _processor == null) return;
            _processor.Enabled = !_processor.Enabled;
            _powerText.Text = _processor.Enabled ? "已开启" : "已旁路";
            UpdatePowerVisuals();
            NotifyChanged();
        };
        toolbarRight.Children.Add(_btnPower);

        Grid.SetColumn(toolbarRight, 3);
        headerGrid.Children.Add(toolbarRight);
        _headerBarCard.Child = headerGrid;
        root.Children.Add(_headerBarCard);

        // ── 2. Secondary View 2: Collapsible Reverb Assistant Drawer ──
        _assistantDrawer = BuildAssistantDrawer();
        _assistantDrawer.IsVisible = false;
        root.Children.Add(_assistantDrawer);

        // ── 3. Main Workspace (Left BlendPad OR Advanced 3-Row Matrix  |  Right Mod+PreDelay+Faders Dock) ──
        var workspaceGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,10,275") };

        var leftHost = new Grid();
        _blendPadHost = BuildBlendPadView();
        _advancedHost = BuildAdvancedMatrixView();
        leftHost.Children.Add(_blendPadHost);
        leftHost.Children.Add(_advancedHost);
        Grid.SetColumn(leftHost, 0);
        workspaceGrid.Children.Add(leftHost);

        var rightDock = BuildRightUtilityDock();
        Grid.SetColumn(rightDock, 2);
        workspaceGrid.Children.Add(rightDock);
        root.Children.Add(workspaceGrid);

        // ── 4. Bottom Interactive Parametric EQ Section (Pre EQ / Reverb EQ + Auto Cut / Unmask) ──
        root.Children.Add(BuildBottomEqCard());

        Content = root;
    }

    private Button MakeIconStepButton(string glyph, Action onClick)
    {
        var tb = new TextBlock { Text = glyph, FontSize = 10.5, VerticalAlignment = VerticalAlignment.Center };
        _secondaryTexts.Add(tb);
        var btn = new Button
        {
            Content = tb,
            Width = 28,
            Height = 32,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        btn.Click += (_, _) => onClick();
        return btn;
    }

    private void StepPreset(int delta)
    {
        int count = FurinaNeoverbProcessor.Presets.Count;
        if (count == 0) return;
        int cur = _presetCombo.SelectedIndex;
        int next = ((cur < 0 ? 0 : cur) + delta + count) % count;
        _presetCombo.SelectedIndex = next;
    }

    private Border BuildAssistantDrawer()
    {
        var drawer = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(11),
            Padding = new Thickness(14, 10)
        };
        _cardBorders.Add(drawer);

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var groups = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, VerticalAlignment = VerticalAlignment.Center };

        groups.Children.Add(BuildAssistPillGroup("风格 Style", _assistStyleBtns, new[]
        {
            ("Vocal 人声", "vocal"), ("Acoustic 原声", "acoustic"), ("Concert Hall", "hall"), ("Ambient 氛围", "ambient"), ("Tight Room", "tight")
        }, key => { _assistStyle = key; UpdateAssistantPillHighlights(); }));

        groups.Children.Add(BuildAssistPillGroup("尺寸 Size", _assistSizeBtns, new[]
        {
            ("Small", "small"), ("Medium", "medium"), ("Large", "large")
        }, key => { _assistSize = key; UpdateAssistantPillHighlights(); }));

        groups.Children.Add(BuildAssistPillGroup("音色 Tone", _assistToneBtns, new[]
        {
            ("Clean", "clean"), ("Dark", "dark"), ("Bright", "bright"), ("Airy", "airy")
        }, key => { _assistTone = key; UpdateAssistantPillHighlights(); }));

        Grid.SetColumn(groups, 0);
        grid.Children.Add(groups);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        var applyBtn = new Button
        {
            Content = new TextBlock { Text = "应用智能配置", FontSize = 11.5, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White },
            Background = Brush.Parse("#6366F1"),
            BorderBrush = Brush.Parse("#818CF8"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(12, 5)
        };
        applyBtn.Click += (_, _) =>
        {
            if (_processor == null) return;
            _processor.ApplyReverbAssistant(_assistStyle, _assistSize, _assistTone);
            SyncFromProcessor();
            NotifyChanged();
        };
        actions.Children.Add(applyBtn);

        var closeText = new TextBlock { Text = "收起", FontSize = 11.5 };
        _secondaryTexts.Add(closeText);
        var closeBtn = new Button
        {
            Content = closeText,
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(10, 5),
            BorderThickness = new Thickness(1)
        };
        _insetButtons.Add(closeBtn);
        closeBtn.Click += (_, _) =>
        {
            _assistantOpen = false;
            _assistantDrawer.IsVisible = false;
            ApplyThemePalette();
            AssistantOpenChanged?.Invoke(false);
        };
        actions.Children.Add(closeBtn);

        Grid.SetColumn(actions, 1);
        grid.Children.Add(actions);
        drawer.Child = grid;
        UpdateAssistantPillHighlights();
        return drawer;
    }

    private StackPanel BuildAssistPillGroup(
        string label,
        List<(Button Btn, TextBlock Text, string Key)> targetList,
        (string Label, string Key)[] items,
        Action<string> onSelect)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
        var cap = new TextBlock { Text = label, FontSize = 11, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 3, 0) };
        _mutedTexts.Add(cap);
        row.Children.Add(cap);

        foreach (var (text, key) in items)
        {
            var tb = new TextBlock { Text = text, FontSize = 11, FontWeight = FontWeight.Medium };
            var btn = new Button
            {
                Content = tb,
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(9, 4),
                BorderThickness = new Thickness(1)
            };
            string k = key;
            btn.Click += (_, _) => onSelect(k);
            targetList.Add((btn, tb, key));
            row.Children.Add(btn);
        }
        return row;
    }

    private Control BuildBlendPadView()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("225,10,*") };

        // Left: 3 Quick Engine Strip Cards matching Neoverb's collapsed left column
        var quickCol = new Grid { RowDefinitions = new RowDefinitions("*,8,*,8,*") };

        quickCol.Children.Add(BuildQuickEngineCard(
            row: 0,
            name: "Reflections",
            color: CyanColor,
            defaultVal: 31.0, min: 0.0, max: 100.0, step: 1.0,
            out _btnQuickReflEnable,
            out _quickReflSpace,
            onToggle: () => { if (_processor == null) return; _processor.ReflectionsEnabled = !_processor.ReflectionsEnabled; SyncFromProcessor(); NotifyChanged(); },
            onSpaceChanged: v =>
            {
                if (_processor == null) return;
                _processor.ReflectionsSpace = v;
                _processor.ReflectionsTimeMs = Math.Clamp(12 + v * 2.1, 7, 250);
                _processor.ReflectionsSize = Math.Clamp(4 + v * 0.25, 4, 35);
                _advReflSpace.Value = v;
                _advReflTime.Value = _processor.ReflectionsTimeMs;
                _advReflSize.Value = _processor.ReflectionsSize;
                NotifyChanged();
            },
            flavorSwitch: null));

        quickCol.Children.Add(BuildQuickEngineCard(
            row: 2,
            name: "Plate",
            color: MagentaColor,
            defaultVal: 1.10, min: 0.20, max: 6.00, step: 0.05,
            out _btnQuickPlateEnable,
            out _quickPlateSpace,
            onToggle: () => { if (_processor == null) return; _processor.PlateEnabled = !_processor.PlateEnabled; SyncFromProcessor(); NotifyChanged(); },
            onSpaceChanged: v =>
            {
                if (_processor == null) return;
                _processor.PlateSpace = v;
                _processor.Tail1TimeSec = v;
                _advPlateSpace.Value = v;
                _advPlateTime.Value = v;
                NotifyChanged();
            },
            flavorSwitch: BuildFlavorCycleRow(out _quickPlateFlavorText, () => CycleTail1Flavor(-1), () => CycleTail1Flavor(+1))));

        quickCol.Children.Add(BuildQuickEngineCard(
            row: 4,
            name: "Hall",
            color: CoralColor,
            defaultVal: 2.50, min: 0.40, max: 12.00, step: 0.05,
            out _btnQuickHallEnable,
            out _quickHallSpace,
            onToggle: () => { if (_processor == null) return; _processor.HallEnabled = !_processor.HallEnabled; SyncFromProcessor(); NotifyChanged(); },
            onSpaceChanged: v =>
            {
                if (_processor == null) return;
                _processor.HallSpace = v;
                _processor.Tail2TimeSec = v;
                _advHallSpace.Value = v;
                _advHallTime.Value = v;
                NotifyChanged();
            },
            flavorSwitch: BuildFlavorCycleRow(out _quickHallFlavorText, () => CycleTail2Flavor(-1), () => CycleTail2Flavor(+1))));

        Grid.SetColumn(quickCol, 0);
        grid.Children.Add(quickCol);

        // Center: Signature Triangular Blend Pad Card
        _padCard = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14, 10),
            MinHeight = 310,
            BorderThickness = new Thickness(1)
        };
        var padGrid = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };

        _reflDbText = new TextBlock
        {
            Text = "Reflections -5.2 dB",
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            Foreground = new SolidColorBrush(CyanColor),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        Grid.SetRow(_reflDbText, 0);
        padGrid.Children.Add(_reflDbText);

        _blendPadCanvas = new SkiaCanvasView(PaintBlendPad)
        {
            MinHeight = 238,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        _blendPadCanvas.PointerPressed += OnBlendPadPointerPressed;
        _blendPadCanvas.PointerMoved += OnBlendPadPointerMoved;
        _blendPadCanvas.PointerReleased += OnBlendPadPointerReleased;
        Grid.SetRow(_blendPadCanvas, 1);
        padGrid.Children.Add(_blendPadCanvas);

        var bottomLabels = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*") };
        _plateDbText = new TextBlock
        {
            Text = "Plate -13.0 dB",
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            Foreground = new SolidColorBrush(MagentaColor),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        _hallDbText = new TextBlock
        {
            Text = "Hall -13.0 dB",
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            Foreground = new SolidColorBrush(CoralColor),
            HorizontalAlignment = HorizontalAlignment.Right
        };
        Grid.SetColumn(_plateDbText, 0);
        Grid.SetColumn(_hallDbText, 1);
        bottomLabels.Children.Add(_plateDbText);
        bottomLabels.Children.Add(_hallDbText);
        Grid.SetRow(bottomLabels, 2);
        padGrid.Children.Add(bottomLabels);

        _padCard.Child = padGrid;
        Grid.SetColumn(_padCard, 2);
        grid.Children.Add(_padCard);

        return grid;
    }

    private Border BuildQuickEngineCard(
        int row,
        string name,
        Color color,
        double defaultVal, double min, double max, double step,
        out Button enableBtn,
        out NeoverbRotaryKnob spaceKnob,
        Action onToggle,
        Action<double> onSpaceChanged,
        Control? flavorSwitch)
    {
        var card = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 8)
        };
        _cardBorders.Add(card);

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };

        var leftInfo = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        enableBtn = new Button
        {
            Content = MakeEngineRingBadge(color),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(2),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        enableBtn.Click += (_, _) => onToggle();
        leftInfo.Children.Add(enableBtn);

        if (flavorSwitch != null)
        {
            leftInfo.Children.Add(flavorSwitch);
        }
        else
        {
            leftInfo.Children.Add(new TextBlock
            {
                Text = name,
                FontSize = 11.5,
                FontWeight = FontWeight.SemiBold,
                Foreground = new SolidColorBrush(color),
                HorizontalAlignment = HorizontalAlignment.Center
            });
        }
        Grid.SetColumn(leftInfo, 0);
        grid.Children.Add(leftInfo);

        spaceKnob = new NeoverbRotaryKnob("Space", min, max, defaultVal, color, step);
        spaceKnob.ValueChanged += v => { if (!_suppressEvents) onSpaceChanged(v); };
        Grid.SetColumn(spaceKnob, 1);
        grid.Children.Add(spaceKnob);

        var advArrowText = new TextBlock { Text = "▸", FontSize = 12 };
        _mutedTexts.Add(advArrowText);
        var advOpenBtn = new Button
        {
            Content = advArrowText,
            Width = 22,
            VerticalAlignment = VerticalAlignment.Stretch,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        ToolTip.SetTip(advOpenBtn, "展开 Neoverb Pro 高级参数矩阵");
        advOpenBtn.Click += (_, _) => SetAdvancedExpanded(true);
        Grid.SetColumn(advOpenBtn, 2);
        grid.Children.Add(advOpenBtn);

        card.Child = grid;
        Grid.SetRow(card, row);
        return card;
    }

    private Control BuildAdvancedMatrixView()
    {
        var card = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(0)
        };
        _cardBorders.Add(card);

        var outerGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,1,24") };

        var rowsGrid = new Grid { RowDefinitions = new RowDefinitions("*,1,*,1,*") };

        // Row 0: Reflections (Cyan)
        var reflRow = BuildAdvancedEngineRow(
            color: CyanColor,
            sectionHeaderLeft: "EARLY",
            sectionHeaderRight: "TONE",
            isEarlyRow: true,
            out _btnAdvReflEnable,
            out _advReflSpace,
            100, 0, 1.0, 31.0,
            out _advReflTime, 7, 250, 1.0, 31.0,
            out _advReflSize, 4, 35, 1.0, 5.0,
            out _advReflDiff, 0, 100, 1.0, 100.0,
            out _advReflAngle, 0, 100, 1.0, 40.0,
            flavorSwitch: null,
            syncBtn: out _,
            out _advReflLowpassBox,
            out _,
            out _,
            out _,
            out _,
            onToggleEngine: () => { if (_processor == null) return; _processor.ReflectionsEnabled = !_processor.ReflectionsEnabled; SyncFromProcessor(); NotifyChanged(); },
            onSpaceChanged: v =>
            {
                if (_processor == null) return;
                _processor.ReflectionsSpace = v;
                _processor.ReflectionsTimeMs = Math.Clamp(12 + v * 2.1, 7, 250);
                _processor.ReflectionsSize = Math.Clamp(4 + v * 0.25, 4, 35);
                SyncFromProcessor();
                NotifyChanged();
            },
            onTimeChanged: v => { if (_processor != null) { _processor.ReflectionsTimeMs = v; NotifyChanged(); } },
            onSizeChanged: v => { if (_processor != null) { _processor.ReflectionsSize = v; NotifyChanged(); } },
            onDiffChanged: v => { if (_processor != null) { _processor.ReflectionsDiffusionPct = v; NotifyChanged(); } },
            onFourthChanged: v => { if (_processor != null) { _processor.ReflectionsAnglePct = v; NotifyChanged(); } },
            onLowpassNormChanged: norm =>
            {
                if (_processor == null) return;
                _processor.ReflectionsLowpassHz = NormToFreq(norm, 30, 20000);
                _advReflLowpassBox.UpdateState(norm, FormatHzShort(_processor.ReflectionsLowpassHz), _processor.ReflectionsEnabled);
                _processor.MarkEqDirty();
                NotifyChanged();
            },
            onCrossBalanceChanged: null,
            onCrossFreqChanged: null,
            onDampFreqNormChanged: null,
            onDampFactorChanged: null);
        Grid.SetRow(reflRow, 0);
        rowsGrid.Children.Add(reflRow);
        rowsGrid.Children.Add(MakeRowDivider(1));

        // Row 2: Tail 1 Plate / Room / M. Chamber (Magenta)
        var plateRow = BuildAdvancedEngineRow(
            color: MagentaColor,
            sectionHeaderLeft: "TAIL",
            sectionHeaderRight: "TONE",
            isEarlyRow: false,
            out _btnAdvPlateEnable,
            out _advPlateSpace,
            6.0, 0.2, 0.05, 1.10,
            out _advPlateTime, 0.05, 14.0, 0.05, 1.10,
            out _advPlateSize, 4, 40, 1.0, 7.0,
            out _advPlateDiff, 0, 100, 1.0, 40.0,
            out _advPlateAttack, 0, 250, 1.0, 25.0,
            flavorSwitch: BuildFlavorCycleRow(out _advPlateFlavorText, () => CycleTail1Flavor(-1), () => CycleTail1Flavor(+1)),
            syncBtn: out _advTail1SyncBtn,
            out _,
            out _advPlateCrossBox,
            out _advPlateCrossSlider,
            out _advPlateDampBox,
            out _advPlateDampSlider,
            onToggleEngine: () => { if (_processor == null) return; _processor.PlateEnabled = !_processor.PlateEnabled; SyncFromProcessor(); NotifyChanged(); },
            onSpaceChanged: v =>
            {
                if (_processor == null) return;
                _processor.PlateSpace = v;
                _processor.Tail1TimeSec = v;
                SyncFromProcessor();
                NotifyChanged();
            },
            onTimeChanged: v => { if (_processor != null) { _processor.Tail1TimeSec = v; _processor.PlateSpace = Math.Clamp(v, 0.2, 6.0); NotifyChanged(); } },
            onSizeChanged: v => { if (_processor != null) { _processor.Tail1Size = v; NotifyChanged(); } },
            onDiffChanged: v => { if (_processor != null) { _processor.Tail1DiffusionPct = v; NotifyChanged(); } },
            onFourthChanged: v => { if (_processor != null) { _processor.Tail1AttackMs = v; NotifyChanged(); } },
            onLowpassNormChanged: null,
            onCrossBalanceChanged: bal =>
            {
                if (_processor == null) return;
                _processor.Tail1HiLoBalance = Math.Round(bal, 2);
                _advPlateCrossBox.UpdateState(bal, bal.ToString("0.0", CultureInfo.InvariantCulture), _processor.PlateEnabled);
                NotifyChanged();
            },
            onCrossFreqChanged: hz => { if (_processor != null) { _processor.Tail1CrossoverHz = hz; NotifyChanged(); } },
            onDampFreqNormChanged: norm =>
            {
                if (_processor == null) return;
                _processor.Tail1DampingFreqHz = NormToFreq(norm, 30, 20000);
                _advPlateDampBox.UpdateState(norm, FormatHzShort(_processor.Tail1DampingFreqHz), _processor.PlateEnabled);
                NotifyChanged();
            },
            onDampFactorChanged: f => { if (_processor != null) { _processor.Tail1DampingFactor = f; NotifyChanged(); } });
        _advTail1SyncBtn.Click += (_, _) =>
        {
            if (!_suppressEvents && _processor != null)
            {
                _processor.Tail1HostSync = !_processor.Tail1HostSync;
                StylePowerMiniButton(_advTail1SyncBtn, _processor.Tail1HostSync, ThemeService.IsLightTheme);
                NotifyChanged();
            }
        };
        Grid.SetRow(plateRow, 2);
        rowsGrid.Children.Add(plateRow);
        rowsGrid.Children.Add(MakeRowDivider(3));

        // Row 4: Tail 2 Hall / L. Chamber / Room (Coral Orange)
        var hallRow = BuildAdvancedEngineRow(
            color: CoralColor,
            sectionHeaderLeft: "TAIL",
            sectionHeaderRight: "TONE",
            isEarlyRow: false,
            out _btnAdvHallEnable,
            out _advHallSpace,
            12.0, 0.4, 0.05, 2.50,
            out _advHallTime, 0.05, 24.0, 0.05, 2.50,
            out _advHallSize, 4, 40, 1.0, 11.0,
            out _advHallDiff, 0, 100, 1.0, 30.0,
            out _advHallAttack, 0, 250, 1.0, 43.0,
            flavorSwitch: BuildFlavorCycleRow(out _advHallFlavorText, () => CycleTail2Flavor(-1), () => CycleTail2Flavor(+1)),
            syncBtn: out _advTail2SyncBtn,
            out _,
            out _advHallCrossBox,
            out _advHallCrossSlider,
            out _advHallDampBox,
            out _advHallDampSlider,
            onToggleEngine: () => { if (_processor == null) return; _processor.HallEnabled = !_processor.HallEnabled; SyncFromProcessor(); NotifyChanged(); },
            onSpaceChanged: v =>
            {
                if (_processor == null) return;
                _processor.HallSpace = v;
                _processor.Tail2TimeSec = v;
                SyncFromProcessor();
                NotifyChanged();
            },
            onTimeChanged: v => { if (_processor != null) { _processor.Tail2TimeSec = v; _processor.HallSpace = Math.Clamp(v, 0.4, 12.0); NotifyChanged(); } },
            onSizeChanged: v => { if (_processor != null) { _processor.Tail2Size = v; NotifyChanged(); } },
            onDiffChanged: v => { if (_processor != null) { _processor.Tail2DiffusionPct = v; NotifyChanged(); } },
            onFourthChanged: v => { if (_processor != null) { _processor.Tail2AttackMs = v; NotifyChanged(); } },
            onLowpassNormChanged: null,
            onCrossBalanceChanged: bal =>
            {
                if (_processor == null) return;
                _processor.Tail2HiLoBalance = Math.Round(bal, 2);
                _advHallCrossBox.UpdateState(bal, bal.ToString("0.0", CultureInfo.InvariantCulture), _processor.HallEnabled);
                NotifyChanged();
            },
            onCrossFreqChanged: hz => { if (_processor != null) { _processor.Tail2CrossoverHz = hz; NotifyChanged(); } },
            onDampFreqNormChanged: norm =>
            {
                if (_processor == null) return;
                _processor.Tail2DampingFreqHz = NormToFreq(norm, 30, 20000);
                _advHallDampBox.UpdateState(norm, FormatHzShort(_processor.Tail2DampingFreqHz), _processor.HallEnabled);
                NotifyChanged();
            },
            onDampFactorChanged: f => { if (_processor != null) { _processor.Tail2DampingFactor = f; NotifyChanged(); } });
        _advTail2SyncBtn.Click += (_, _) =>
        {
            if (!_suppressEvents && _processor != null)
            {
                _processor.Tail2HostSync = !_processor.Tail2HostSync;
                StylePowerMiniButton(_advTail2SyncBtn, _processor.Tail2HostSync, ThemeService.IsLightTheme);
                NotifyChanged();
            }
        };
        Grid.SetRow(hallRow, 4);
        rowsGrid.Children.Add(hallRow);

        Grid.SetColumn(rowsGrid, 0);
        outerGrid.Children.Add(rowsGrid);

        var vDiv = new Border { Width = 1, VerticalAlignment = VerticalAlignment.Stretch };
        _dividerLines.Add(vDiv);
        Grid.SetColumn(vDiv, 1);
        outerGrid.Children.Add(vDiv);

        var collapseArrow = new TextBlock { Text = "◀", FontSize = 11, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        _mutedTexts.Add(collapseArrow);
        _btnCollapseAdvanced = new Button
        {
            Content = collapseArrow,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        ToolTip.SetTip(_btnCollapseAdvanced, "收起高级面板，返回三角混合垫 (Blend Pad)");
        _btnCollapseAdvanced.Click += (_, _) => SetAdvancedExpanded(false);
        Grid.SetColumn(_btnCollapseAdvanced, 2);
        outerGrid.Children.Add(_btnCollapseAdvanced);

        card.Child = outerGrid;
        return card;
    }

    private Control BuildAdvancedEngineRow(
        Color color,
        string sectionHeaderLeft,
        string sectionHeaderRight,
        bool isEarlyRow,
        out Button enableBtn,
        out NeoverbRotaryKnob spaceKnob, double spaceMax, double spaceMin, double spaceStep, double spaceDef,
        out NeoverbRotaryKnob timeKnob, double timeMin, double timeMax, double timeStep, double timeDef,
        out NeoverbRotaryKnob sizeKnob, double sizeMin, double sizeMax, double sizeStep, double sizeDef,
        out NeoverbRotaryKnob diffKnob, double diffMin, double diffMax, double diffStep, double diffDef,
        out NeoverbRotaryKnob fourthKnob, double fMin, double fMax, double fStep, double fDef,
        Control? flavorSwitch,
        out Button syncBtn,
        out NeoverbMiniCurveBox lowpassBox,
        out NeoverbMiniCurveBox crossBox,
        out Slider crossSlider,
        out NeoverbMiniCurveBox dampBox,
        out Slider dampSlider,
        Action onToggleEngine,
        Action<double> onSpaceChanged,
        Action<double> onTimeChanged,
        Action<double> onSizeChanged,
        Action<double> onDiffChanged,
        Action<double> onFourthChanged,
        Action<double>? onLowpassNormChanged,
        Action<double>? onCrossBalanceChanged,
        Action<double>? onCrossFreqChanged,
        Action<double>? onDampFreqNormChanged,
        Action<double>? onDampFactorChanged)
    {
        var rowGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("155,1,*,1,232"),
            Margin = new Thickness(8, 6)
        };

        // Col 0: Engine Badge + Flavor + Space Knob
        var engineCol = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), VerticalAlignment = VerticalAlignment.Center };
        var idStack = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        enableBtn = new Button
        {
            Content = MakeEngineRingBadge(color),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(2),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        enableBtn.Click += (_, _) => onToggleEngine();
        idStack.Children.Add(enableBtn);
        if (flavorSwitch != null)
        {
            idStack.Children.Add(flavorSwitch);
        }
        else
        {
            idStack.Children.Add(new TextBlock
            {
                Text = "Reflections",
                FontSize = 11.5,
                FontWeight = FontWeight.SemiBold,
                Foreground = new SolidColorBrush(color),
                HorizontalAlignment = HorizontalAlignment.Center
            });
        }
        Grid.SetColumn(idStack, 0);
        engineCol.Children.Add(idStack);

        spaceKnob = new NeoverbRotaryKnob("Space", spaceMin, spaceMax, spaceDef, color, spaceStep);
        spaceKnob.ValueChanged += v => { if (!_suppressEvents) onSpaceChanged(v); };
        Grid.SetColumn(spaceKnob, 1);
        engineCol.Children.Add(spaceKnob);
        Grid.SetColumn(engineCol, 0);
        rowGrid.Children.Add(engineCol);

        rowGrid.Children.Add(MakeColDivider(1));

        // Col 2: EARLY / TAIL 4 Knobs (+ Note Sync button)
        var centerStack = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        var earlyLbl = new TextBlock { Text = sectionHeaderLeft, FontSize = 10, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
        _mutedTexts.Add(earlyLbl);
        centerStack.Children.Add(earlyLbl);

        var knobsRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,*,*,*") };
        syncBtn = new Button
        {
            Content = new TextBlock { Text = "♪", FontSize = 11 },
            Width = 22,
            Height = 22,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(11),
            BorderThickness = new Thickness(1),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(2, 2, 0, 0),
            IsVisible = !isEarlyRow
        };
        Grid.SetColumn(syncBtn, 0);
        knobsRow.Children.Add(syncBtn);

        timeKnob = new NeoverbRotaryKnob("Time", timeMin, timeMax, timeDef, color, timeStep);
        timeKnob.ValueChanged += v => { if (!_suppressEvents) onTimeChanged(v); };
        Grid.SetColumn(timeKnob, 1);
        knobsRow.Children.Add(timeKnob);

        sizeKnob = new NeoverbRotaryKnob("Size", sizeMin, sizeMax, sizeDef, color, sizeStep);
        sizeKnob.ValueChanged += v => { if (!_suppressEvents) onSizeChanged(v); };
        Grid.SetColumn(sizeKnob, 2);
        knobsRow.Children.Add(sizeKnob);

        diffKnob = new NeoverbRotaryKnob("Diffusion", diffMin, diffMax, diffDef, color, diffStep);
        diffKnob.ValueChanged += v => { if (!_suppressEvents) onDiffChanged(v); };
        Grid.SetColumn(diffKnob, 3);
        knobsRow.Children.Add(diffKnob);

        fourthKnob = new NeoverbRotaryKnob(isEarlyRow ? "Angle" : "Attack", fMin, fMax, fDef, color, fStep);
        fourthKnob.ValueChanged += v => { if (!_suppressEvents) onFourthChanged(v); };
        Grid.SetColumn(fourthKnob, 4);
        knobsRow.Children.Add(fourthKnob);

        centerStack.Children.Add(knobsRow);
        Grid.SetColumn(centerStack, 2);
        rowGrid.Children.Add(centerStack);

        rowGrid.Children.Add(MakeColDivider(3));

        // Col 4: TONE Section
        var toneStack = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        var toneLbl = new TextBlock { Text = sectionHeaderRight, FontSize = 10, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
        _mutedTexts.Add(toneLbl);
        toneStack.Children.Add(toneLbl);

        if (isEarlyRow)
        {
            lowpassBox = new NeoverbMiniCurveBox(NeoverbMiniCurveBox.CurveKind.Lowpass, color, 0.72, "415");
            lowpassBox.HorizontalAlignment = HorizontalAlignment.Center;
            lowpassBox.NormalizedChanged += norm => { if (!_suppressEvents) onLowpassNormChanged?.Invoke(norm); };
            var lpCap = new TextBlock { Text = "Lowpass", FontSize = 10.5, HorizontalAlignment = HorizontalAlignment.Center };
            _mutedTexts.Add(lpCap);
            toneStack.Children.Add(lowpassBox);
            toneStack.Children.Add(lpCap);

            crossBox = new NeoverbMiniCurveBox(NeoverbMiniCurveBox.CurveKind.Crossover, color);
            crossSlider = new Slider();
            dampBox = new NeoverbMiniCurveBox(NeoverbMiniCurveBox.CurveKind.Damping, color);
            dampSlider = new Slider();
        }
        else
        {
            lowpassBox = new NeoverbMiniCurveBox(NeoverbMiniCurveBox.CurveKind.Lowpass, color);

            var boxesGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,10,*") };

            var crossStack = new StackPanel { Spacing = 3 };
            crossBox = new NeoverbMiniCurveBox(NeoverbMiniCurveBox.CurveKind.Crossover, color, 0.5, "0.5");
            crossBox.NormalizedChanged += bal => { if (!_suppressEvents) onCrossBalanceChanged?.Invoke(bal); };
            crossSlider = new Slider { Minimum = 20, Maximum = 4000, Value = 560, Height = 16, Padding = new Thickness(0) };
            crossSlider.ValueChanged += (_, e) => { if (!_suppressEvents) onCrossFreqChanged?.Invoke(e.NewValue); };
            var crossCap = new TextBlock { Text = "Crossover", FontSize = 10, HorizontalAlignment = HorizontalAlignment.Center };
            _mutedTexts.Add(crossCap);
            crossStack.Children.Add(crossBox);
            crossStack.Children.Add(crossSlider);
            crossStack.Children.Add(crossCap);
            Grid.SetColumn(crossStack, 0);
            boxesGrid.Children.Add(crossStack);

            var dampStack = new StackPanel { Spacing = 3 };
            dampBox = new NeoverbMiniCurveBox(NeoverbMiniCurveBox.CurveKind.Damping, color, 0.75, "4.02k");
            dampBox.NormalizedChanged += norm => { if (!_suppressEvents) onDampFreqNormChanged?.Invoke(norm); };
            dampSlider = new Slider { Minimum = 1, Maximum = 11, Value = 6, Height = 16, Padding = new Thickness(0) };
            dampSlider.ValueChanged += (_, e) => { if (!_suppressEvents) onDampFactorChanged?.Invoke(e.NewValue); };
            var dampCap = new TextBlock { Text = "Damping", FontSize = 10, HorizontalAlignment = HorizontalAlignment.Center };
            _mutedTexts.Add(dampCap);
            dampStack.Children.Add(dampBox);
            dampStack.Children.Add(dampSlider);
            dampStack.Children.Add(dampCap);
            Grid.SetColumn(dampStack, 2);
            boxesGrid.Children.Add(dampStack);

            toneStack.Children.Add(boxesGrid);
        }

        Grid.SetColumn(toneStack, 4);
        rowGrid.Children.Add(toneStack);

        return rowGrid;
    }

    private Control BuildRightUtilityDock()
    {
        var card = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12, 10)
        };
        _cardBorders.Add(card);

        var dockRows = new Grid { RowDefinitions = new RowDefinitions("Auto,1,Auto,1,*") };

        // Row 0: Mod (Mode + Rate + Depth  |  2D XY Dot Pad)
        var modGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,8,*"), Margin = new Thickness(0, 0, 0, 10) };

        var modLeft = new StackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Center, MinWidth = 78 };
        var modTitle = new TextBlock { Text = "Mod", FontSize = 12, FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Center };
        _primaryTexts.Add(modTitle);
        modLeft.Children.Add(modTitle);

        var modToggleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3, HorizontalAlignment = HorizontalAlignment.Center };
        _btnModRandom = new Button
        {
            Content = new PathIcon { Width = 12, Height = 12, Data = Geometry.Parse("M3,17H7V11H11V17H15V7H19V17H21") },
            Width = 26, Height = 22, Padding = new Thickness(0), CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1)
        };
        _btnModPitch = new Button
        {
            Content = new PathIcon { Width = 12, Height = 12, Data = Geometry.Parse("M2,12C4,6 7,6 9,12C11,18 14,18 16,12C17.5,7.5 19.5,7.5 22,12") },
            Width = 26, Height = 22, Padding = new Thickness(0), CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1)
        };
        _btnModRandom.Click += (_, _) => { if (_processor != null) { _processor.ModMode = NeoverbModMode.Random; UpdateModModeButtons(); NotifyChanged(); } };
        _btnModPitch.Click += (_, _) => { if (_processor != null) { _processor.ModMode = NeoverbModMode.Sine; UpdateModModeButtons(); NotifyChanged(); } };
        modToggleRow.Children.Add(_btnModRandom);
        modToggleRow.Children.Add(_btnModPitch);
        modLeft.Children.Add(modToggleRow);

        var rateCap = new TextBlock { Text = "Rate", FontSize = 10.5 };
        _mutedTexts.Add(rateCap);
        _modRateText = new TextBlock { Text = "0.48 Hz", FontSize = 11.5, FontWeight = FontWeight.SemiBold };
        _primaryTexts.Add(_modRateText);
        var depthCap = new TextBlock { Text = "Depth", FontSize = 10.5 };
        _mutedTexts.Add(depthCap);
        _modDepthText = new TextBlock { Text = "25 %", FontSize = 11.5, FontWeight = FontWeight.SemiBold };
        _primaryTexts.Add(_modDepthText);

        modLeft.Children.Add(rateCap);
        modLeft.Children.Add(_modRateText);
        modLeft.Children.Add(depthCap);
        modLeft.Children.Add(_modDepthText);
        Grid.SetColumn(modLeft, 0);
        modGrid.Children.Add(modLeft);

        _modXyCanvas = new SkiaCanvasView(PaintModXyPad)
        {
            MinHeight = 118,
            Height = 118,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        _modXyCanvas.PointerPressed += OnModXyPointerPressed;
        _modXyCanvas.PointerMoved += OnModXyPointerMoved;
        _modXyCanvas.PointerReleased += OnModXyPointerReleased;
        _modXyCanvas.DoubleTapped += (_, _) =>
        {
            if (_processor == null) return;
            _processor.ModRateHz = 0.48;
            _processor.ModDepthPct = 25.0;
            SyncFromProcessor();
            NotifyChanged();
        };
        Grid.SetColumn(_modXyCanvas, 2);
        modGrid.Children.Add(_modXyCanvas);

        Grid.SetRow(modGrid, 0);
        dockRows.Children.Add(modGrid);
        dockRows.Children.Add(MakeRowDivider(1));

        // Row 2: Pre-Delay & Smooth Knobs
        var knobsGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), Margin = new Thickness(0, 10) };

        var pdWrap = new Grid { HorizontalAlignment = HorizontalAlignment.Center };
        _preDelayKnob = new NeoverbRotaryKnob("Pre-Delay", 0, 250, 20, SilverColor, 1.0);
        _preDelayKnob.ValueChanged += v => { if (!_suppressEvents && _processor != null) { _processor.PreDelayMs = v; NotifyChanged(); } };
        _preDelaySyncBtn = new Button
        {
            Content = new TextBlock { Text = "♪", FontSize = 10 },
            Width = 20, Height = 20, Padding = new Thickness(0), CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1),
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(-8, -2, 0, 0)
        };
        _preDelaySyncBtn.Click += (_, _) =>
        {
            if (!_suppressEvents && _processor != null)
            {
                _processor.PreDelayHostSync = !_processor.PreDelayHostSync;
                StylePowerMiniButton(_preDelaySyncBtn, _processor.PreDelayHostSync, ThemeService.IsLightTheme);
                NotifyChanged();
            }
        };
        pdWrap.Children.Add(_preDelayKnob);
        pdWrap.Children.Add(_preDelaySyncBtn);
        Grid.SetColumn(pdWrap, 0);
        knobsGrid.Children.Add(pdWrap);

        var smWrap = new Grid { HorizontalAlignment = HorizontalAlignment.Center };
        _smoothKnob = new NeoverbRotaryKnob("Smooth", 0, 100, 100, SilverColor, 1.0);
        _smoothKnob.ValueChanged += v => { if (!_suppressEvents && _processor != null) { _processor.SmoothPct = v; NotifyChanged(); } };
        _smoothPowerBtn = new Button
        {
            Content = new TextBlock { Text = "I", FontSize = 9.5, FontWeight = FontWeight.Bold },
            Width = 20, Height = 20, Padding = new Thickness(0), CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1),
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(-8, -2, 0, 0)
        };
        _smoothPowerBtn.Click += (_, _) =>
        {
            if (!_suppressEvents && _processor != null)
            {
                _processor.SmoothEnabled = !_processor.SmoothEnabled;
                _smoothKnob.EngineActive = _processor.SmoothEnabled;
                StylePowerMiniButton(_smoothPowerBtn, _processor.SmoothEnabled, ThemeService.IsLightTheme);
                NotifyChanged();
            }
        };
        smWrap.Children.Add(_smoothKnob);
        smWrap.Children.Add(_smoothPowerBtn);
        Grid.SetColumn(smWrap, 1);
        knobsGrid.Children.Add(smWrap);

        Grid.SetRow(knobsGrid, 2);
        dockRows.Children.Add(knobsGrid);
        dockRows.Children.Add(MakeRowDivider(3));

        // Row 4: Vertical Dry/Wet & Level Faders
        var fadersGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), Margin = new Thickness(0, 10, 0, 0) };

        fadersGrid.Children.Add(BuildVerticalFaderColumn(0, "Dry/Wet", "32 %", out _dryWetFader, out _dryWetValText, PaintDryWetFader,
            e => OnFaderPointer(e, isDryWet: true, startDrag: true),
            e => OnFaderPointer(e, isDryWet: true, startDrag: false),
            e => EndFaderDrag(e, isDryWet: true),
            () => { if (_processor != null) { _processor.DryWetPct = 32.0; SyncFromProcessor(); NotifyChanged(); } }));

        fadersGrid.Children.Add(BuildVerticalFaderColumn(1, "Level", "0.0 dB", out _levelFader, out _levelValText, PaintLevelFader,
            e => OnFaderPointer(e, isDryWet: false, startDrag: true),
            e => OnFaderPointer(e, isDryWet: false, startDrag: false),
            e => EndFaderDrag(e, isDryWet: false),
            () => { if (_processor != null) { _processor.LevelDb = 0.0; SyncFromProcessor(); NotifyChanged(); } }));

        Grid.SetRow(fadersGrid, 4);
        dockRows.Children.Add(fadersGrid);

        card.Child = dockRows;
        return card;
    }

    private StackPanel BuildVerticalFaderColumn(
        int col,
        string caption,
        string initialVal,
        out SkiaCanvasView canvasOut,
        out TextBlock valTextOut,
        Action<SKCanvas, float, float> paint,
        Action<PointerPressedEventArgs> onDown,
        Action<PointerEventArgs> onMove,
        Action<PointerReleasedEventArgs> onUp,
        Action onDoubleTap)
    {
        var sp = new StackPanel { Spacing = 3, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        canvasOut = new SkiaCanvasView(paint)
        {
            Width = 42,
            Height = 114,
            Cursor = new Cursor(StandardCursorType.SizeNorthSouth)
        };
        canvasOut.PointerPressed += (_, e) => onDown(e);
        canvasOut.PointerMoved += (_, e) => onMove(e);
        canvasOut.PointerReleased += (_, e) => onUp(e);
        canvasOut.DoubleTapped += (_, _) => onDoubleTap();
        sp.Children.Add(canvasOut);

        var capTb = new TextBlock { Text = caption, FontSize = 11, FontWeight = FontWeight.Medium, HorizontalAlignment = HorizontalAlignment.Center };
        _secondaryTexts.Add(capTb);
        sp.Children.Add(capTb);

        valTextOut = new TextBlock { Text = initialVal, FontSize = 10.5, HorizontalAlignment = HorizontalAlignment.Center };
        _mutedTexts.Add(valTextOut);
        sp.Children.Add(valTextOut);

        Grid.SetColumn(sp, col);
        return sp;
    }

    private Border BuildBottomEqCard()
    {
        _eqCard = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12, 8, 12, 8)
        };
        _cardBorders.Add(_eqCard);

        var stack = new StackPanel { Spacing = 6 };

        // Top Bar: Centered [ (I) Pre EQ | (I) Reverb EQ ] + Right [ Auto Cut / Unmask ]
        var headerGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,*,Auto") };

        var tabPill = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            HorizontalAlignment = HorizontalAlignment.Center
        };

        _preEqPowerBtn = new Button
        {
            Content = new TextBlock { Text = "I", FontSize = 9.5, FontWeight = FontWeight.Bold },
            Width = 18, Height = 18, Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
            CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1)
        };
        _preEqPowerBtn.Click += (_, _) =>
        {
            if (_processor != null)
            {
                _processor.PreEqEnabled = !_processor.PreEqEnabled;
                _processor.MarkEqDirty();
                RefreshEqUi();
                NotifyChanged();
            }
        };
        _btnPreEqTab = WrapEqTabWithPower(_preEqPowerBtn, "Pre EQ", () => SetEqTab(0));

        _revEqPowerBtn = new Button
        {
            Content = new TextBlock { Text = "I", FontSize = 9.5, FontWeight = FontWeight.Bold },
            Width = 18, Height = 18, Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
            CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1)
        };
        _revEqPowerBtn.Click += (_, _) =>
        {
            if (_processor != null)
            {
                _processor.ReverbEqEnabled = !_processor.ReverbEqEnabled;
                _processor.MarkEqDirty();
                RefreshEqUi();
                NotifyChanged();
            }
        };
        _btnRevEqTab = WrapEqTabWithPower(_revEqPowerBtn, "Reverb EQ", () => SetEqTab(1));

        tabPill.Children.Add(_btnPreEqTab);
        tabPill.Children.Add(_btnRevEqTab);
        Grid.SetColumn(tabPill, 1);
        headerGrid.Children.Add(tabPill);

        _autoCutLabel = new TextBlock { Text = "Auto Cut", FontSize = 11.5, FontWeight = FontWeight.SemiBold };
        var cutInner = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
        cutInner.Children.Add(new PathIcon { Width = 12, Height = 12, Data = Geometry.Parse("M9.64,7.64C9.87,7.14 10,6.59 10,6A4,4 0 0,0 6,2A4,4 0 0,0 2,6A4,4 0 0,0 6,10C6.59,10 7.14,9.87 7.64,9.64L10,12L7.64,14.36C7.14,14.13 6.59,14 6,14A4,4 0 0,0 2,18A4,4 0 0,0 6,22A4,4 0 0,0 10,18C10,17.41 9.87,16.86 9.64,16.36L12,14L19,21H22V20L9.64,7.64Z") });
        cutInner.Children.Add(_autoCutLabel);
        _autoCutBtn = new Button
        {
            Content = cutInner,
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(12, 4),
            BorderThickness = new Thickness(1)
        };
        _autoCutBtn.Click += (_, _) =>
        {
            if (_suppressEvents || _processor == null) return;
            if (_activeEqTab == 0) _processor.AutoCutEnabled = !_processor.AutoCutEnabled;
            else _processor.UnmaskEnabled = !_processor.UnmaskEnabled;
            _processor.MarkEqDirty();
            UpdateAutoCutVisuals();
            _eqCanvas.InvalidateVisual();
            NotifyChanged();
        };
        Grid.SetColumn(_autoCutBtn, 3);
        headerGrid.Children.Add(_autoCutBtn);
        stack.Children.Add(headerGrid);

        // Middle: Interactive Logarithmic Parametric EQ Canvas (132px tall)
        _eqCanvas = new SkiaCanvasView(PaintInteractiveEqCanvas)
        {
            Height = 132,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        _eqCanvas.PointerPressed += OnEqCanvasPointerPressed;
        _eqCanvas.PointerMoved += OnEqCanvasPointerMoved;
        _eqCanvas.PointerReleased += OnEqCanvasPointerReleased;
        _eqCanvas.PointerWheelChanged += OnEqCanvasWheel;
        _eqCanvas.DoubleTapped += OnEqCanvasDoubleTapped;
        stack.Children.Add(_eqCanvas);

        // Bottom: Filter Shape Toggle + Freq / Gain / Q Inspector Strip
        var inspRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        _bandShapeWrap = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(2) };
        var shapeRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        _btnBandShapeShelf = new Button
        {
            Content = new TextBlock { Text = "Shelf", FontSize = 10.5 },
            Padding = new Thickness(8, 2), CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(0)
        };
        _btnBandShapeCut = new Button
        {
            Content = new TextBlock { Text = "Cut", FontSize = 10.5 },
            Padding = new Thickness(8, 2), CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(0)
        };
        _btnBandShapeShelf.Click += (_, _) => SetSelectedBandCutShape(false);
        _btnBandShapeCut.Click += (_, _) => SetSelectedBandCutShape(true);
        shapeRow.Children.Add(_btnBandShapeShelf);
        shapeRow.Children.Add(_btnBandShapeCut);
        _bandShapeWrap.Child = shapeRow;
        inspRow.Children.Add(_bandShapeWrap);

        _inspBandBadgeText = new TextBlock { Text = "Band 1 (Low)", FontSize = 11, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        _mutedTexts.Add(_inspBandBadgeText);
        inspRow.Children.Add(_inspBandBadgeText);

        _inspFreqText = new TextBlock { Text = "Freq 100 Hz", FontSize = 11.5, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        _primaryTexts.Add(_inspFreqText);
        inspRow.Children.Add(_inspFreqText);

        _inspGainText = new TextBlock { Text = "Gain 0.0 dB", FontSize = 11.5, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        _primaryTexts.Add(_inspGainText);
        inspRow.Children.Add(_inspGainText);

        _inspQText = new TextBlock { Text = "Q 0.7", FontSize = 11.5, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        _primaryTexts.Add(_inspQText);
        inspRow.Children.Add(_inspQText);

        _btnQDown = MakeTinyNudge("Q-", () => NudgeSelectedBandQ(-0.15));
        _btnQUp = MakeTinyNudge("Q+", () => NudgeSelectedBandQ(+0.15));
        inspRow.Children.Add(_btnQDown);
        inspRow.Children.Add(_btnQUp);

        stack.Children.Add(inspRow);
        _eqCard.Child = stack;
        return _eqCard;
    }

    private Button MakeTinyNudge(string text, Action onClick)
    {
        var tb = new TextBlock { Text = text, FontSize = 10, FontWeight = FontWeight.SemiBold };
        _secondaryTexts.Add(tb);
        var btn = new Button
        {
            Content = tb,
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(7, 2),
            BorderThickness = new Thickness(1)
        };
        _insetButtons.Add(btn);
        btn.Click += (_, _) => onClick();
        return btn;
    }

    private static Button WrapEqTabWithPower(Button pwr, string title, Action onSelectTab)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, VerticalAlignment = VerticalAlignment.Center };
        sp.Children.Add(pwr);
        sp.Children.Add(new TextBlock { Text = title, FontSize = 12, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center });

        var tab = new Button
        {
            Content = sp,
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 4),
            BorderThickness = new Thickness(1)
        };
        tab.Click += (_, _) => onSelectTab();
        return tab;
    }

    private StackPanel BuildFlavorCycleRow(out TextBlock flavorTextOut, Action onPrev, Action onNext)
    {
        var stack = new StackPanel { Spacing = 3, HorizontalAlignment = HorizontalAlignment.Center };
        flavorTextOut = new TextBlock { Text = "Plate", FontSize = 11.5, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
        stack.Children.Add(flavorTextOut);

        var arrows = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center };
        arrows.Children.Add(MakeFlavorArrow("◀", onPrev));
        arrows.Children.Add(MakeFlavorArrow("▶", onNext));
        stack.Children.Add(arrows);
        return stack;
    }

    private Button MakeFlavorArrow(string glyph, Action onClick)
    {
        var tb = new TextBlock { Text = glyph, FontSize = 9.5 };
        _mutedTexts.Add(tb);
        var btn = new Button
        {
            Content = tb,
            Width = 18, Height = 18, Padding = new Thickness(0),
            Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center
        };
        btn.Click += (_, _) => onClick();
        return btn;
    }

    private static Control MakeEngineRingBadge(Color color)
    {
        return new PathIcon
        {
            Width = 18,
            Height = 18,
            Foreground = new SolidColorBrush(color),
            Data = Geometry.Parse("M12,4A8,8 0 1,0 20,12A8,8 0 0,0 12,4M12,16A4,4 0 1,1 16,12A4,4 0 0,1 12,16Z")
        };
    }

    private Border MakeRowDivider(int row)
    {
        var b = new Border { Height = 1, HorizontalAlignment = HorizontalAlignment.Stretch };
        _dividerLines.Add(b);
        Grid.SetRow(b, row);
        return b;
    }

    private Border MakeColDivider(int col)
    {
        var b = new Border { Width = 1, VerticalAlignment = VerticalAlignment.Stretch, Margin = new Thickness(0, 6) };
        _dividerLines.Add(b);
        Grid.SetColumn(b, col);
        return b;
    }

    private void CycleTail1Flavor(int delta)
    {
        if (_processor == null) return;
        int next = ((int)_processor.Tail1Flavor + delta + 3) % 3;
        _processor.Tail1Flavor = (NeoverbTail1Flavor)next;
        SyncFromProcessor();
        NotifyChanged();
    }

    private void CycleTail2Flavor(int delta)
    {
        if (_processor == null) return;
        int next = ((int)_processor.HallFlavor + delta + 3) % 3;
        _processor.HallFlavor = (NeoverbHallFlavor)next;
        SyncFromProcessor();
        NotifyChanged();
    }

    private void SetAdvancedExpanded(bool expanded)
    {
        _advancedExpanded = expanded;
        UpdateWorkspaceModeVisibility();
        ApplyThemePalette();
        AdvancedExpandedChanged?.Invoke(expanded);
    }

    private void UpdateWorkspaceModeVisibility()
    {
        _blendPadHost.IsVisible = !_advancedExpanded;
        _advancedHost.IsVisible = _advancedExpanded;
        _advancedToggleText.Text = _advancedExpanded ? "◀ 混合垫视图" : "高级矩阵 ▶";
    }

    private void SetEqTab(int tab)
    {
        _activeEqTab = tab;
        RefreshEqUi();
        ActiveEqTabChanged?.Invoke(tab);
    }

    private void RefreshEqUi()
    {
        bool isPre = _activeEqTab == 0;
        _autoCutLabel.Text = isPre ? "Auto Cut" : "Unmask";
        UpdateEqTabVisuals();
        UpdateAutoCutVisuals();
        UpdateEqInspector();
        _eqCanvas.InvalidateVisual();
    }

    private void UpdateEqInspector()
    {
        double freq = 100.0;
        double gain = 0.0;
        double q = 0.7;
        bool isCut = false;

        if (_processor != null)
        {
            bool pre = _activeEqTab == 0;
            freq = (pre ? _processor.PreEqFreqs : _processor.ReverbEqFreqs)[_selectedEqBand];
            gain = (pre ? _processor.PreEqGainsDb : _processor.ReverbEqGainsDb)[_selectedEqBand];
            q = (pre ? _processor.PreEqQs : _processor.ReverbEqQs)[_selectedEqBand];
            if (_selectedEqBand == 0) isCut = pre ? _processor.PreEqLowCutShape : _processor.ReverbEqLowCutShape;
            else if (_selectedEqBand == 2) isCut = pre ? _processor.PreEqHighCutShape : _processor.ReverbEqHighCutShape;
        }

        _inspBandBadgeText.Text = _selectedEqBand switch
        {
            0 => "低频 Low",
            1 => "中频 Mid (Bell)",
            _ => "高频 High"
        };
        _inspFreqText.Text = freq >= 1000 ? $"Freq {freq / 1000.0:0.00}k Hz" : $"Freq {freq:0} Hz";
        _inspGainText.Text = $"Gain {gain:+0.0;-0.0;0.0} dB";
        _inspQText.Text = $"Q {q:0.0}";
        _bandShapeWrap.IsVisible = _selectedEqBand != 1;

        bool isLight = ThemeService.IsLightTheme;
        IBrush activeBg = Brush.Parse(isLight ? "#EEF2FF" : "#2D6366F1");
        IBrush idleBg = Brushes.Transparent;
        IBrush activeFg = Brush.Parse(isLight ? "#4F46E5" : "#E0E7FF");
        IBrush idleFg = Brush.Parse(isLight ? "#475569" : "#CBD5E1");
        _btnBandShapeShelf.Background = !isCut ? activeBg : idleBg;
        _btnBandShapeCut.Background = isCut ? activeBg : idleBg;
        if (_btnBandShapeShelf.Content is TextBlock ts) ts.Foreground = !isCut ? activeFg : idleFg;
        if (_btnBandShapeCut.Content is TextBlock tc) tc.Foreground = isCut ? activeFg : idleFg;
    }

    private void SetSelectedBandCutShape(bool cut)
    {
        if (_processor == null || _selectedEqBand == 1) return;
        if (_activeEqTab == 0)
        {
            if (_selectedEqBand == 0) _processor.PreEqLowCutShape = cut;
            else _processor.PreEqHighCutShape = cut;
        }
        else
        {
            if (_selectedEqBand == 0) _processor.ReverbEqLowCutShape = cut;
            else _processor.ReverbEqHighCutShape = cut;
        }
        _processor.MarkEqDirty();
        UpdateEqInspector();
        _eqCanvas.InvalidateVisual();
        NotifyChanged();
    }

    private void NudgeSelectedBandQ(double delta)
    {
        if (_processor == null) return;
        double[] qs = _activeEqTab == 0 ? _processor.PreEqQs : _processor.ReverbEqQs;
        qs[_selectedEqBand] = Math.Clamp(Math.Round(qs[_selectedEqBand] + delta, 2), 0.2, 8.0);
        _processor.MarkEqDirty();
        UpdateEqInspector();
        _eqCanvas.InvalidateVisual();
        NotifyChanged();
    }

    // ── Blend Pad & Mod XY & Fader Pointer Handlers ──

    private void OnBlendPadPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(_blendPadCanvas).Properties.IsLeftButtonPressed) return;
        _draggingPad = true;
        e.Pointer.Capture(_blendPadCanvas);
        UpdatePadFromPointer(e.GetPosition(_blendPadCanvas));
        e.Handled = true;
    }

    private void OnBlendPadPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_draggingPad) return;
        UpdatePadFromPointer(e.GetPosition(_blendPadCanvas));
        e.Handled = true;
    }

    private void OnBlendPadPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_draggingPad) return;
        _draggingPad = false;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    private void UpdatePadFromPointer(Point pt)
    {
        if (_processor == null || _blendPadCanvas.Bounds.Width <= 10 || _blendPadCanvas.Bounds.Height <= 10) return;
        double w = _blendPadCanvas.Bounds.Width;
        double h = _blendPadCanvas.Bounds.Height;
        double by = Math.Clamp((pt.Y - 14.0) / Math.Max(20.0, h - 28.0), 0.0, 1.0);
        double spanHalf = Math.Max(0.08, by * 0.5);
        double normX = Math.Clamp((pt.X - 24.0) / Math.Max(20.0, w - 48.0), 0.5 - spanHalf, 0.5 + spanHalf);
        double bx = by < 0.02 ? 0.5 : Math.Clamp((normX - (0.5 - spanHalf)) / (2.0 * spanHalf), 0.0, 1.0);

        _processor.BlendX = bx;
        _processor.BlendY = by;
        UpdateWeightReadouts();
        _blendPadCanvas.InvalidateVisual();
        NotifyChanged();
    }

    private void OnModXyPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(_modXyCanvas).Properties.IsLeftButtonPressed) return;
        _draggingModXy = true;
        e.Pointer.Capture(_modXyCanvas);
        UpdateModFromPointer(e.GetPosition(_modXyCanvas));
        e.Handled = true;
    }

    private void OnModXyPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_draggingModXy)
        {
            UpdateModFromPointer(e.GetPosition(_modXyCanvas));
            e.Handled = true;
        }
    }

    private void OnModXyPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_draggingModXy)
        {
            _draggingModXy = false;
            e.Pointer.Capture(null);
            e.Handled = true;
        }
    }

    private void UpdateModFromPointer(Point pt)
    {
        if (_processor == null || _modXyCanvas.Bounds.Width < 20 || _modXyCanvas.Bounds.Height < 20) return;
        double nx = Math.Clamp((pt.X - 10) / Math.Max(10, _modXyCanvas.Bounds.Width - 20), 0.0, 1.0);
        double ny = Math.Clamp(1.0 - (pt.Y - 10) / Math.Max(10, _modXyCanvas.Bounds.Height - 20), 0.0, 1.0);

        _processor.ModDepthPct = Math.Round(nx * 125.0);
        _processor.ModRateHz = Math.Round(0.05 + ny * 3.95, 2);
        _modRateText.Text = $"{_processor.ModRateHz:0.00} Hz";
        _modDepthText.Text = $"{_processor.ModDepthPct:0} %";
        _modXyCanvas.InvalidateVisual();
        NotifyChanged();
    }

    private void OnFaderPointer(RoutedEventArgs rawE, bool isDryWet, bool startDrag)
    {
        if (_processor == null) return;
        var target = isDryWet ? _dryWetFader : _levelFader;
        if (rawE is PointerPressedEventArgs down)
        {
            if (!down.GetCurrentPoint(target).Properties.IsLeftButtonPressed) return;
            if (isDryWet) _draggingDryWet = true; else _draggingLevel = true;
            down.Pointer.Capture(target);
            UpdateFader(down.GetPosition(target), isDryWet, target.Bounds.Height);
            down.Handled = true;
        }
        else if (rawE is PointerEventArgs move)
        {
            if (isDryWet ? !_draggingDryWet : !_draggingLevel) return;
            UpdateFader(move.GetPosition(target), isDryWet, target.Bounds.Height);
            move.Handled = true;
        }
    }

    private void EndFaderDrag(PointerReleasedEventArgs e, bool isDryWet)
    {
        if (isDryWet && _draggingDryWet)
        {
            _draggingDryWet = false;
            e.Pointer.Capture(null);
            e.Handled = true;
        }
        else if (!isDryWet && _draggingLevel)
        {
            _draggingLevel = false;
            e.Pointer.Capture(null);
            e.Handled = true;
        }
    }

    private void UpdateFader(Point pt, bool isDryWet, double h)
    {
        if (_processor == null || h < 20) return;
        double norm = Math.Clamp(1.0 - (pt.Y - 10.0) / Math.Max(10.0, h - 20.0), 0.0, 1.0);
        if (isDryWet)
        {
            _processor.DryWetPct = Math.Round(norm * 100.0);
            _dryWetValText.Text = $"{_processor.DryWetPct:0} %";
            _dryWetFader.InvalidateVisual();
        }
        else
        {
            _processor.LevelDb = Math.Round(-24.0 + norm * 30.0, 1);
            _levelValText.Text = $"{_processor.LevelDb:+0.0;-0.0;0.0} dB";
            _levelFader.InvalidateVisual();
        }
        NotifyChanged();
    }

    // ── Interactive Parametric EQ Canvas Pointer Handling ──

    private void OnEqCanvasPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_processor == null || !e.GetCurrentPoint(_eqCanvas).Properties.IsLeftButtonPressed) return;
        Point pt = e.GetPosition(_eqCanvas);
        float w = (float)_eqCanvas.Bounds.Width;
        float h = (float)_eqCanvas.Bounds.Height;
        if (w < 20 || h < 20) return;

        double[] freqs = _activeEqTab == 0 ? _processor.PreEqFreqs : _processor.ReverbEqFreqs;
        double[] gains = _activeEqTab == 0 ? _processor.PreEqGainsDb : _processor.ReverbEqGainsDb;

        int closest = 0;
        double bestDist = double.MaxValue;
        for (int i = 0; i < 3; i++)
        {
            float nx = FreqToCanvasX(freqs[i], w);
            float ny = GainToCanvasY(gains[i], h);
            double dx = pt.X - nx;
            double dy = pt.Y - ny;
            double d = Math.Sqrt(dx * dx + dy * dy);
            if (d < bestDist) { bestDist = d; closest = i; }
        }
        _selectedEqBand = closest;
        _draggingEqBand = closest;
        e.Pointer.Capture(_eqCanvas);
        UpdateEqNodeFromPoint(pt, closest, w, h);
        e.Handled = true;
    }

    private void OnEqCanvasPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_draggingEqBand < 0 || _processor == null) return;
        UpdateEqNodeFromPoint(e.GetPosition(_eqCanvas), _draggingEqBand, (float)_eqCanvas.Bounds.Width, (float)_eqCanvas.Bounds.Height);
        e.Handled = true;
    }

    private void OnEqCanvasPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_draggingEqBand < 0) return;
        _draggingEqBand = -1;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    private void OnEqCanvasWheel(object? sender, PointerWheelEventArgs e)
    {
        NudgeSelectedBandQ(e.Delta.Y >= 0 ? 0.15 : -0.15);
        e.Handled = true;
    }

    private void OnEqCanvasDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (_processor == null) return;
        double[] gains = _activeEqTab == 0 ? _processor.PreEqGainsDb : _processor.ReverbEqGainsDb;
        gains[_selectedEqBand] = 0.0;
        _processor.MarkEqDirty();
        UpdateEqInspector();
        _eqCanvas.InvalidateVisual();
        NotifyChanged();
        e.Handled = true;
    }

    private void UpdateEqNodeFromPoint(Point pt, int band, float w, float h)
    {
        if (_processor == null || w < 20 || h < 20) return;
        double[] freqs = _activeEqTab == 0 ? _processor.PreEqFreqs : _processor.ReverbEqFreqs;
        double[] gains = _activeEqTab == 0 ? _processor.PreEqGainsDb : _processor.ReverbEqGainsDb;

        double f = CanvasXToFreq(Math.Clamp(pt.X, 12.0, w - 12.0), w);
        double g = CanvasYToGain(Math.Clamp(pt.Y, 10.0, h - 10.0), h);
        freqs[band] = Math.Clamp(Math.Round(f, 0), 25.0, 18000.0);
        gains[band] = Math.Clamp(Math.Round(g, 1), -24.0, 12.0);
        _processor.MarkEqDirty();
        UpdateEqInspector();
        _eqCanvas.InvalidateVisual();
        NotifyChanged();
    }

    // ── Skia Painting Implementations ──

    private void PaintBlendPad(SKCanvas canvas, float w, float h)
    {
        bool isLight = ThemeService.IsLightTheme;
        canvas.Clear(isLight ? new SKColor(28, 36, 52) : new SKColor(17, 20, 25));
        if (w <= 10 || h <= 10) return;

        SKPoint top = new(w * 0.5f, 16f);
        SKPoint bl = new(24f, h - 14f);
        SKPoint br = new(w - 24f, h - 14f);

        using var triPath = new SKPath();
        triPath.MoveTo(top);
        triPath.QuadTo(w * 0.16f, h * 0.45f, bl.X, bl.Y);
        triPath.QuadTo(w * 0.5f, h - 4f, br.X, br.Y);
        triPath.QuadTo(w * 0.84f, h * 0.45f, top.X, top.Y);
        triPath.Close();

        byte reflA = (_processor?.ReflectionsEnabled ?? true) ? (byte)190 : (byte)55;
        byte plateA = (_processor?.PlateEnabled ?? true) ? (byte)185 : (byte)55;
        byte hallA = (_processor?.HallEnabled ?? true) ? (byte)185 : (byte)55;

        using (var p = new SKPaint { IsAntialias = true })
        {
            p.Shader = SKShader.CreateRadialGradient(top, h * 0.85f, new[] { new SKColor(14, 165, 233, reflA), new SKColor(14, 165, 233, 14) }, null, SKShaderTileMode.Clamp);
            canvas.DrawPath(triPath, p);
            p.Shader = SKShader.CreateRadialGradient(bl, w * 0.72f, new[] { new SKColor(217, 70, 239, plateA), new SKColor(217, 70, 239, 14) }, null, SKShaderTileMode.Clamp);
            canvas.DrawPath(triPath, p);
            p.Shader = SKShader.CreateRadialGradient(br, w * 0.72f, new[] { new SKColor(249, 115, 22, hallA), new SKColor(249, 115, 22, 14) }, null, SKShaderTileMode.Clamp);
            canvas.DrawPath(triPath, p);
        }

        using var borderPaint = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 1.6f, IsAntialias = true, Color = new SKColor(255, 255, 255, 110) };
        canvas.DrawPath(triPath, borderPaint);

        double bx = _processor?.BlendX ?? 0.5;
        double by = _processor?.BlendY ?? 0.45;
        float px = (float)(bl.X + (br.X - bl.X) * bx);
        px = (float)(top.X * (1.0 - by) + px * by);
        float py = (float)(top.Y * (1.0 - by) + bl.Y * by);

        using var glowPaint = new SKPaint { IsAntialias = true, Color = new SKColor(255, 255, 255, 85) };
        canvas.DrawCircle(px, py, 16f, glowPaint);
        using var puckPaint = new SKPaint { IsAntialias = true, Color = new SKColor(99, 102, 241, 235) };
        canvas.DrawCircle(px, py, 9f, puckPaint);
        using var puckRing = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2.2f, Color = SKColors.White };
        canvas.DrawCircle(px, py, 9f, puckRing);
    }

    private void PaintModXyPad(SKCanvas canvas, float w, float h)
    {
        bool isLight = ThemeService.IsLightTheme;
        canvas.Clear(isLight ? new SKColor(241, 245, 249) : new SKColor(17, 20, 25));

        using var borderP = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 1f, Color = isLight ? new SKColor(203, 213, 225) : new SKColor(52, 59, 70) };
        canvas.DrawRoundRect(new SKRoundRect(new SKRect(0.5f, 0.5f, w - 0.5f, h - 0.5f), 5f), borderP);

        using var dotPaint = new SKPaint { IsAntialias = true, Color = isLight ? new SKColor(148, 163, 184, 140) : new SKColor(148, 163, 184, 90) };
        const int cols = 8;
        const int rows = 8;
        for (int ix = 0; ix < cols; ix++)
        {
            for (int iy = 0; iy < rows; iy++)
            {
                float dx = 12f + ix * ((w - 24f) / (cols - 1));
                float dy = 12f + iy * ((h - 24f) / (rows - 1));
                canvas.DrawCircle(dx, dy, 1.1f, dotPaint);
            }
        }

        double depthNorm = Math.Clamp((_processor?.ModDepthPct ?? 25.0) / 125.0, 0.0, 1.0);
        double rateNorm = Math.Clamp(((_processor?.ModRateHz ?? 0.48) - 0.05) / 3.95, 0.0, 1.0);
        float px = (float)(12.0 + depthNorm * (w - 24.0));
        float py = (float)(h - 12.0 - rateNorm * (h - 24.0));

        using var glowP = new SKPaint { IsAntialias = true, Color = isLight ? new SKColor(99, 102, 241, 45) : new SKColor(255, 255, 255, 36) };
        canvas.DrawCircle(px, py, 13f, glowP);
        using var ringP = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2f, Color = isLight ? new SKColor(79, 70, 229) : SKColors.White };
        canvas.DrawCircle(px, py, 7.5f, ringP);
        using var fillP = new SKPaint { IsAntialias = true, Color = isLight ? new SKColor(255, 255, 255) : new SKColor(24, 28, 36) };
        canvas.DrawCircle(px, py, 5.8f, fillP);
    }

    private void PaintDryWetFader(SKCanvas canvas, float w, float h)
    {
        double norm = Math.Clamp((_processor?.DryWetPct ?? 32.0) / 100.0, 0.0, 1.0);
        PaintVerticalFaderCore(canvas, w, h, norm, fromCenter: false);
    }

    private void PaintLevelFader(SKCanvas canvas, float w, float h)
    {
        double norm = Math.Clamp(((_processor?.LevelDb ?? 0.0) + 24.0) / 30.0, 0.0, 1.0);
        PaintVerticalFaderCore(canvas, w, h, norm, fromCenter: true);
    }

    private static void PaintVerticalFaderCore(SKCanvas canvas, float w, float h, double norm, bool fromCenter)
    {
        bool isLight = ThemeService.IsLightTheme;
        canvas.Clear(SKColors.Transparent);
        float cx = w * 0.5f;
        float topY = 10f;
        float botY = h - 10f;
        float span = Math.Max(10f, botY - topY);

        using var trackP = new SKPaint { IsAntialias = true, Color = isLight ? new SKColor(203, 213, 225) : new SKColor(65, 72, 84) };
        canvas.DrawRoundRect(new SKRoundRect(new SKRect(cx - 2f, topY, cx + 2f, botY), 2f), trackP);

        float thumbY = botY - (float)norm * span;
        float fillStartY = fromCenter ? (botY - 0.8f * span) : botY; // 0dB on -24..+6 is at 24/30=0.80
        float fTop = Math.Min(thumbY, fillStartY);
        float fBot = Math.Max(thumbY, fillStartY);

        using var activeP = new SKPaint { IsAntialias = true, Color = isLight ? new SKColor(79, 70, 229) : new SKColor(226, 232, 240) };
        canvas.DrawRoundRect(new SKRoundRect(new SKRect(cx - 2.2f, fTop, cx + 2.2f, fBot), 2f), activeP);

        using var thumbFill = new SKPaint { IsAntialias = true, Color = SKColors.White };
        using var thumbBorder = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2f, Color = isLight ? new SKColor(79, 70, 229) : new SKColor(203, 213, 225) };
        canvas.DrawCircle(cx, thumbY, 5.5f, thumbFill);
        canvas.DrawCircle(cx, thumbY, 5.5f, thumbBorder);
    }

    private void PaintInteractiveEqCanvas(SKCanvas canvas, float w, float h)
    {
        bool isLight = ThemeService.IsLightTheme;
        canvas.Clear(isLight ? new SKColor(30, 39, 54) : new SKColor(17, 20, 25));
        if (w < 40 || h < 30) return;

        using var gridPen = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 1f, Color = new SKColor(255, 255, 255, 24) };
        using var zeroPen = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 1.2f, Color = new SKColor(255, 255, 255, 65) };
        using var lblPaint = new SKPaint { IsAntialias = true, Color = new SKColor(148, 163, 184, 190), TextSize = 10f };

        foreach (double hz in new[] { 100.0, 300.0, 1000.0, 3000.0, 10000.0 })
        {
            float gx = FreqToCanvasX(hz, w);
            canvas.DrawLine(gx, 4, gx, h - 16, gridPen);
            string lbl = hz >= 1000 ? $"{hz / 1000:0}k" : $"{hz:0}";
            canvas.DrawText(lbl, gx + 3, h - 4, lblPaint);
        }

        foreach (double db in new[] { 12.0, 0.0, -6.0, -24.0 })
        {
            float gy = GainToCanvasY(db, h);
            canvas.DrawLine(0, gy, w, gy, Math.Abs(db) < 0.1 ? zeroPen : gridPen);
            if (Math.Abs(db) > 0.1)
            {
                string dStr = db > 0 ? $"+{db:0}" : $"{db:0}";
                canvas.DrawText(dStr, w - 26, Math.Clamp(gy + 3, 12, h - 18), lblPaint);
            }
        }

        bool isPre = _activeEqTab == 0;
        bool eqEnabled = _processor == null || (isPre ? _processor.PreEqEnabled : _processor.ReverbEqEnabled);
        double[] freqs = _processor == null ? new[] { 100.0, 1500.0, 9500.0 } : (isPre ? _processor.PreEqFreqs : _processor.ReverbEqFreqs);
        double[] gains = _processor == null ? new[] { 0.0, 0.0, 0.0 } : (isPre ? _processor.PreEqGainsDb : _processor.ReverbEqGainsDb);
        double[] qs = _processor == null ? new[] { 0.7, 0.8, 0.7 } : (isPre ? _processor.PreEqQs : _processor.ReverbEqQs);
        bool lowCut = _processor != null && (isPre ? _processor.PreEqLowCutShape : _processor.ReverbEqLowCutShape);
        bool highCut = _processor != null && (isPre ? _processor.PreEqHighCutShape : _processor.ReverbEqHighCutShape);
        bool cutResonance = _processor != null && (isPre ? _processor.AutoCutEnabled : _processor.UnmaskEnabled);

        // Plot real combined EQ transfer curve
        const int steps = 140;
        using var linePath = new SKPath();
        using var fillPath = new SKPath();
        float zeroY = GainToCanvasY(0.0, h);

        for (int s = 0; s <= steps; s++)
        {
            float px = (float)s / steps * w;
            double hz = CanvasXToFreq(px, w);
            double dbTotal = 0.0;
            if (eqEnabled)
            {
                dbTotal += EvalBandDb(hz, freqs[0], gains[0], qs[0], isLow: true, isHigh: false, isCut: lowCut);
                dbTotal += EvalBandDb(hz, freqs[1], gains[1], qs[1], isLow: false, isHigh: false, isCut: false);
                dbTotal += EvalBandDb(hz, freqs[2], gains[2], qs[2], isLow: false, isHigh: true, isCut: highCut);
            }
            if (cutResonance)
            {
                double notchHz = isPre ? 310.0 : 1250.0;
                double distOct = Math.Log2(Math.Max(1e-3, hz / notchHz));
                dbTotal += -3.8 * Math.Exp(-distOct * distOct * 5.0);
            }
            float py = GainToCanvasY(Math.Clamp(dbTotal, -24.0, 12.0), h);
            if (s == 0)
            {
                linePath.MoveTo(px, py);
                fillPath.MoveTo(px, zeroY);
                fillPath.LineTo(px, py);
            }
            else
            {
                linePath.LineTo(px, py);
                fillPath.LineTo(px, py);
            }
        }
        fillPath.LineTo(w, zeroY);
        fillPath.Close();

        SKColor curveColor = eqEnabled
            ? (isPre ? new SKColor(226, 232, 240) : new SKColor(56, 189, 248))
            : new SKColor(148, 163, 184, 120);
        using var fillP = new SKPaint { IsAntialias = true, Color = curveColor.WithAlpha(36) };
        canvas.DrawPath(fillPath, fillP);

        using var lineP = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2.0f, Color = curveColor };
        canvas.DrawPath(linePath, lineP);

        // Interactive Nodes
        for (int i = 0; i < 3; i++)
        {
            float nx = FreqToCanvasX(freqs[i], w);
            float ny = GainToCanvasY(gains[i], h);
            bool selected = i == _selectedEqBand;
            if (selected)
            {
                using var selHalo = new SKPaint { IsAntialias = true, Color = new SKColor(255, 255, 255, 45) };
                canvas.DrawCircle(nx, ny, 12f, selHalo);
            }
            using var nodeBg = new SKPaint { IsAntialias = true, Color = new SKColor(24, 28, 36) };
            using var nodeRing = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = selected ? 2.2f : 1.6f, Color = SKColors.White };
            canvas.DrawCircle(nx, ny, 7.5f, nodeBg);
            canvas.DrawCircle(nx, ny, 7.5f, nodeRing);
        }
    }

    private static double EvalBandDb(double hz, double f0, double gainDb, double q, bool isLow, bool isHigh, bool isCut)
    {
        double ratio = Math.Max(1e-4, hz / Math.Max(20.0, f0));
        if (isCut)
        {
            double slope = Math.Clamp(12.0 * Math.Clamp(q, 0.5, 2.0), 6.0, 24.0);
            if (isLow) return hz < f0 ? Math.Max(-24.0, Math.Log2(ratio) * slope) : 0.0;
            if (isHigh) return hz > f0 ? Math.Max(-24.0, -Math.Log2(ratio) * slope) : 0.0;
        }
        if (isLow)
        {
            double x = Math.Log2(ratio);
            return gainDb / (1.0 + Math.Exp(x * 3.0 * Math.Clamp(q, 0.4, 2.0)));
        }
        if (isHigh)
        {
            double x = Math.Log2(ratio);
            return gainDb / (1.0 + Math.Exp(-x * 3.0 * Math.Clamp(q, 0.4, 2.0)));
        }
        double oct = Math.Log2(ratio);
        return gainDb * Math.Exp(-oct * oct * (q * 3.2));
    }

    private static float FreqToCanvasX(double hz, float w)
    {
        double logMin = Math.Log10(20.0);
        double logMax = Math.Log10(20000.0);
        double n = Math.Clamp((Math.Log10(Math.Clamp(hz, 20.0, 20000.0)) - logMin) / (logMax - logMin), 0.0, 1.0);
        return (float)(14.0 + n * (w - 28.0));
    }

    private static double CanvasXToFreq(double x, float w)
    {
        double logMin = Math.Log10(20.0);
        double logMax = Math.Log10(20000.0);
        double n = Math.Clamp((x - 14.0) / Math.Max(10.0, w - 28.0), 0.0, 1.0);
        return Math.Pow(10.0, logMin + n * (logMax - logMin));
    }

    private static float GainToCanvasY(double db, float h)
    {
        // Map +12..0..-24 across canvas height cleanly (matching Neoverb Pro screenshot grid)
        double top = 12.0;
        double bot = -24.0;
        double n = Math.Clamp((top - db) / (top - bot), 0.0, 1.0);
        return (float)(10.0 + n * (h - 28.0));
    }

    private static double CanvasYToGain(double y, float h)
    {
        double n = Math.Clamp((y - 10.0) / Math.Max(10.0, h - 28.0), 0.0, 1.0);
        return 12.0 - n * 36.0;
    }

    private void UpdateWeightReadouts()
    {
        var (wR, wP, wH) = _processor != null
            ? _processor.GetBlendWeights()
            : (0.55, 0.225, 0.225);

        static string ToDbText(string name, double w)
        {
            double db = w <= 0.01 ? -36.0 : Math.Max(-36.0, 20.0 * Math.Log10(w));
            return $"{name} {db:F1} dB";
        }
        _reflDbText.Text = ToDbText("Reflections", wR);
        _plateDbText.Text = ToDbText("Plate", wP);
        _hallDbText.Text = ToDbText("Hall", wH);
    }

    private static string Tail1Label(NeoverbTail1Flavor f) => f switch
    {
        NeoverbTail1Flavor.Room => "Room",
        NeoverbTail1Flavor.MediumChamber => "M. Chamber",
        _ => "Plate"
    };

    private static string Tail2Label(NeoverbHallFlavor f) => f switch
    {
        NeoverbHallFlavor.Chamber => "L. Chamber",
        NeoverbHallFlavor.Room => "Room",
        _ => "Hall"
    };

    private static double FreqToNorm(double hz, double minHz, double maxHz)
    {
        double lMin = Math.Log10(minHz);
        double lMax = Math.Log10(maxHz);
        return Math.Clamp((Math.Log10(Math.Clamp(hz, minHz, maxHz)) - lMin) / (lMax - lMin), 0.0, 1.0);
    }

    private static double NormToFreq(double n, double minHz, double maxHz)
    {
        double lMin = Math.Log10(minHz);
        double lMax = Math.Log10(maxHz);
        return Math.Round(Math.Pow(10.0, lMin + Math.Clamp(n, 0.0, 1.0) * (lMax - lMin)), 0);
    }

    private static string FormatHzShort(double hz) => hz >= 1000.0 ? $"{hz / 1000.0:0.00}k" : $"{hz:0}";

    // ── Theme Updates ──

    private void UpdateAssistantPillHighlights()
    {
        bool isLight = ThemeService.IsLightTheme;
        ApplyPillGroup(_assistStyleBtns, _assistStyle, isLight);
        ApplyPillGroup(_assistSizeBtns, _assistSize, isLight);
        ApplyPillGroup(_assistToneBtns, _assistTone, isLight);
    }

    private static void ApplyPillGroup(List<(Button Btn, TextBlock Text, string Key)> items, string activeKey, bool isLight)
    {
        IBrush activeBg = Brush.Parse(isLight ? "#EEF2FF" : "#2D6366F1");
        IBrush activeBorder = Brush.Parse("#818CF8");
        IBrush activeFg = Brush.Parse(isLight ? "#4F46E5" : "#E0E7FF");
        IBrush idleBg = Brush.Parse(isLight ? "#F8FAFC" : "#18FFFFFF");
        IBrush idleBorder = Brush.Parse(isLight ? "#CBD5E1" : "#2AFFFFFF");
        IBrush idleFg = Brush.Parse(isLight ? "#334155" : "#CBD5E1");

        foreach (var (btn, tb, k) in items)
        {
            bool match = string.Equals(k, activeKey, StringComparison.OrdinalIgnoreCase);
            btn.Background = match ? activeBg : idleBg;
            btn.BorderBrush = match ? activeBorder : idleBorder;
            tb.Foreground = match ? activeFg : idleFg;
        }
    }

    private void UpdateModModeButtons()
    {
        bool isLight = ThemeService.IsLightTheme;
        bool isRandom = _processor == null || _processor.ModMode == NeoverbModMode.Random;
        IBrush activeBg = Brush.Parse(isLight ? "#EEF2FF" : "#346366F1");
        IBrush activeBorder = Brush.Parse("#818CF8");
        IBrush idleBg = Brush.Parse(isLight ? "#FFFFFF" : "#16FFFFFF");
        IBrush idleBorder = Brush.Parse(isLight ? "#CBD5E1" : "#28FFFFFF");

        _btnModRandom.Background = isRandom ? activeBg : idleBg;
        _btnModRandom.BorderBrush = isRandom ? activeBorder : idleBorder;
        _btnModPitch.Background = !isRandom ? activeBg : idleBg;
        _btnModPitch.BorderBrush = !isRandom ? activeBorder : idleBorder;
        if (_btnModRandom.Content is PathIcon rIcon) rIcon.Foreground = Brush.Parse(isRandom ? (isLight ? "#4F46E5" : "#C7D2FE") : (isLight ? "#64748B" : "#94A3B8"));
        if (_btnModPitch.Content is PathIcon pIcon) pIcon.Foreground = Brush.Parse(!isRandom ? (isLight ? "#4F46E5" : "#C7D2FE") : (isLight ? "#64748B" : "#94A3B8"));
    }

    private void UpdateEngineToggleColors()
    {
        bool r = _processor?.ReflectionsEnabled ?? true;
        bool p = _processor?.PlateEnabled ?? true;
        bool h = _processor?.HallEnabled ?? true;
        _btnQuickReflEnable.Opacity = r ? 1.0 : 0.35;
        _btnAdvReflEnable.Opacity = r ? 1.0 : 0.35;
        _btnQuickPlateEnable.Opacity = p ? 1.0 : 0.35;
        _btnAdvPlateEnable.Opacity = p ? 1.0 : 0.35;
        _btnQuickHallEnable.Opacity = h ? 1.0 : 0.35;
        _btnAdvHallEnable.Opacity = h ? 1.0 : 0.35;
        _advPlateFlavorText.Foreground = new SolidColorBrush(MagentaColor);
        _quickPlateFlavorText.Foreground = new SolidColorBrush(MagentaColor);
        _advHallFlavorText.Foreground = new SolidColorBrush(CoralColor);
        _quickHallFlavorText.Foreground = new SolidColorBrush(CoralColor);
    }

    private void UpdatePowerVisuals()
    {
        bool isLight = ThemeService.IsLightTheme;
        bool on = _processor?.Enabled ?? false;
        _btnPower.Background = Brush.Parse(on
            ? (isLight ? "#ECFDF5" : "#2810B981")
            : (isLight ? "#F8FAFC" : "#18FFFFFF"));
        _btnPower.BorderBrush = Brush.Parse(on
            ? (isLight ? "#6EE7B7" : "#6634D399")
            : (isLight ? "#CBD5E1" : "#30FFFFFF"));
        _powerText.Foreground = Brush.Parse(on
            ? (isLight ? "#059669" : "#34D399")
            : (isLight ? "#475569" : "#CBD5E1"));
    }

    private void UpdateEqTabVisuals()
    {
        bool isLight = ThemeService.IsLightTheme;
        bool preActive = _activeEqTab == 0;

        IBrush actBg = Brush.Parse(isLight ? "#EEF2FF" : "#2D6366F1");
        IBrush actBorder = Brush.Parse("#818CF8");
        IBrush idleBg = Brush.Parse(isLight ? "#F8FAFC" : "#16FFFFFF");
        IBrush idleBorder = Brush.Parse(isLight ? "#CBD5E1" : "#28FFFFFF");

        _btnPreEqTab.Background = preActive ? actBg : idleBg;
        _btnPreEqTab.BorderBrush = preActive ? actBorder : idleBorder;
        _btnRevEqTab.Background = !preActive ? actBg : idleBg;
        _btnRevEqTab.BorderBrush = !preActive ? actBorder : idleBorder;

        if (_btnPreEqTab.Content is StackPanel sp1 && sp1.Children.Count > 1 && sp1.Children[1] is TextBlock tb1)
            tb1.Foreground = Brush.Parse(preActive ? (isLight ? "#4F46E5" : "#F8FAFC") : (isLight ? "#475569" : "#94A3B8"));
        if (_btnRevEqTab.Content is StackPanel sp2 && sp2.Children.Count > 1 && sp2.Children[1] is TextBlock tb2)
            tb2.Foreground = Brush.Parse(!preActive ? (isLight ? "#4F46E5" : "#F8FAFC") : (isLight ? "#475569" : "#94A3B8"));

        StylePowerMiniButton(_preEqPowerBtn, _processor?.PreEqEnabled ?? true, isLight);
        StylePowerMiniButton(_revEqPowerBtn, _processor?.ReverbEqEnabled ?? true, isLight);
        StylePowerMiniButton(_smoothPowerBtn, _processor?.SmoothEnabled ?? true, isLight);
    }

    private static void StylePowerMiniButton(Button btn, bool on, bool isLight)
    {
        btn.Background = Brush.Parse(on ? (isLight ? "#DBEAFE" : "#2D38BDF8") : (isLight ? "#F1F5F9" : "#20FFFFFF"));
        btn.BorderBrush = Brush.Parse(on ? "#38BDF8" : (isLight ? "#CBD5E1" : "#35FFFFFF"));
        if (btn.Content is TextBlock tb)
        {
            tb.Foreground = Brush.Parse(on ? (isLight ? "#0284C7" : "#7DD3FC") : (isLight ? "#64748B" : "#94A3B8"));
        }
    }

    private void UpdateAutoCutVisuals()
    {
        bool isLight = ThemeService.IsLightTheme;
        bool on = _activeEqTab == 0 ? (_processor?.AutoCutEnabled ?? true) : (_processor?.UnmaskEnabled ?? false);
        _autoCutBtn.Background = Brush.Parse(on ? (isLight ? "#E0F2FE" : "#2A0EA5E9") : (isLight ? "#F8FAFC" : "#18FFFFFF"));
        _autoCutBtn.BorderBrush = Brush.Parse(on ? "#38BDF8" : (isLight ? "#CBD5E1" : "#30FFFFFF"));
        IBrush fg = Brush.Parse(on ? (isLight ? "#0284C7" : "#7DD3FC") : (isLight ? "#475569" : "#CBD5E1"));
        _autoCutLabel.Foreground = fg;
        if (_autoCutBtn.Content is StackPanel sp && sp.Children[0] is PathIcon pi)
        {
            pi.Foreground = fg;
        }
    }

    private void ApplyThemePalette()
    {
        bool isLight = ThemeService.IsLightTheme;

        IBrush cardBg = Brush.Parse(isLight ? "#CCFFFFFF" : "#D81B1F26");
        IBrush cardBorder = Brush.Parse(isLight ? "#B8CBD5E1" : "#30FFFFFF");
        IBrush divBrush = Brush.Parse(isLight ? "#E2E8F0" : "#28303B");
        IBrush primaryFg = Brush.Parse(isLight ? "#0F172A" : "#F8FAFC");
        IBrush secondaryFg = Brush.Parse(isLight ? "#334155" : "#CBD5E1");
        IBrush mutedFg = Brush.Parse(isLight ? "#64748B" : "#94A3B8");

        foreach (var b in _cardBorders) { b.Background = cardBg; b.BorderBrush = cardBorder; }
        foreach (var d in _dividerLines) { d.Background = divBrush; }
        foreach (var t in _primaryTexts) t.Foreground = primaryFg;
        foreach (var t in _secondaryTexts) t.Foreground = secondaryFg;
        foreach (var t in _mutedTexts) t.Foreground = mutedFg;

        _padCard.Background = Brush.Parse(isLight ? "#D81E293B" : "#E0111419");
        _padCard.BorderBrush = cardBorder;

        IBrush btnBg = Brush.Parse(isLight ? "#FFFFFF" : "#232832");
        IBrush btnBorder = Brush.Parse(isLight ? "#CBD5E1" : "#384150");
        _btnPrevPreset.Background = btnBg; _btnPrevPreset.BorderBrush = btnBorder;
        _btnNextPreset.Background = btnBg; _btnNextPreset.BorderBrush = btnBorder;
        _btnReset.Background = btnBg; _btnReset.BorderBrush = btnBorder;
        if (_btnReset.Content is PathIcon ri) ri.Foreground = secondaryFg;
        foreach (var ib in _insetButtons) { ib.Background = btnBg; ib.BorderBrush = btnBorder; }
        StylePowerMiniButton(_preDelaySyncBtn, _processor?.PreDelayHostSync ?? false, isLight);
        StylePowerMiniButton(_advTail1SyncBtn, _processor?.Tail1HostSync ?? false, isLight);
        StylePowerMiniButton(_advTail2SyncBtn, _processor?.Tail2HostSync ?? false, isLight);

        _btnAssist.Background = Brush.Parse(_assistantOpen ? (isLight ? "#EEF2FF" : "#2D6366F1") : (isLight ? "#FFFFFF" : "#232832"));
        _btnAssist.BorderBrush = Brush.Parse(_assistantOpen ? "#818CF8" : (isLight ? "#CBD5E1" : "#384150"));
        _assistBtnText.Foreground = Brush.Parse(_assistantOpen ? (isLight ? "#4F46E5" : "#E0E7FF") : (isLight ? "#1E293B" : "#F1F5F9"));

        _btnAdvancedToggle.Background = Brush.Parse(_advancedExpanded ? (isLight ? "#EEF2FF" : "#2D6366F1") : (isLight ? "#FFFFFF" : "#232832"));
        _btnAdvancedToggle.BorderBrush = Brush.Parse(_advancedExpanded ? "#818CF8" : (isLight ? "#CBD5E1" : "#384150"));
        _advancedToggleText.Foreground = Brush.Parse(_advancedExpanded ? (isLight ? "#4F46E5" : "#E0E7FF") : (isLight ? "#1E293B" : "#F1F5F9"));

        _bandShapeWrap.Background = Brush.Parse(isLight ? "#F1F5F9" : "#111419");
        _bandShapeWrap.BorderBrush = btnBorder;

        UpdateAssistantPillHighlights();
        UpdateModModeButtons();
        UpdatePowerVisuals();
        UpdateEqTabVisuals();
        UpdateAutoCutVisuals();
        UpdateEqInspector();
        UpdateEngineToggleColors();
    }
}
