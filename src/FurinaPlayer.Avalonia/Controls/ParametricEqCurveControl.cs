using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using FurinaPlayer.Avalonia.Services;

namespace FurinaPlayer.Avalonia.Controls;

/// <summary>
/// Interactive 10-band parametric EQ frequency response visualizer and drag editor.
/// Renders a log-frequency (20 Hz - 20 kHz) RBJ peaking composite curve with preamp offset.
/// </summary>
public class ParametricEqCurveControl : Control
{
    public static readonly StyledProperty<IReadOnlyList<double>?> BandGainsProperty =
        AvaloniaProperty.Register<ParametricEqCurveControl, IReadOnlyList<double>?>(nameof(BandGains));

    public static readonly StyledProperty<double> PreampDbProperty =
        AvaloniaProperty.Register<ParametricEqCurveControl, double>(nameof(PreampDb), 0.0);

    public static readonly StyledProperty<bool> IsEqEnabledProperty =
        AvaloniaProperty.Register<ParametricEqCurveControl, bool>(nameof(IsEqEnabled), true);

    private static readonly double[] BandFrequencies =
    {
        31.0, 62.0, 125.0, 250.0, 500.0, 1000.0, 2000.0, 4000.0, 8000.0, 16000.0
    };

    private static readonly string[] BandLabels =
    {
        "31", "62", "125", "250", "500", "1k", "2k", "4k", "8k", "16k"
    };

    private static readonly double[] DbGridLines = { 15.0, 12.0, 6.0, 0.0, -6.0, -12.0, -15.0 };

    private const double MinFreq = 20.0;
    private const double MaxFreq = 20000.0;
    private const double MinDb = -15.0;
    private const double MaxDb = 15.0;
    private const double MinBandGainDb = -12.0;
    private const double MaxBandGainDb = 12.0;
    private const double ReferenceSampleRate = 48000.0;
    private const double PeakingQ = 1.414;
    private const int CurveSamples = 180;

    private static readonly double LogMinFreq = Math.Log10(MinFreq);
    private static readonly double LogMaxFreq = Math.Log10(MaxFreq);

    private static readonly IBrush DarkBgBrush = new SolidColorBrush(Color.FromArgb(220, 10, 15, 25));
    private static readonly IPen DarkBorderPen = new Pen(new SolidColorBrush(Color.FromArgb(45, 255, 255, 255)), 1.0);
    private static readonly IPen DarkGridPen = new Pen(new SolidColorBrush(Color.FromArgb(28, 255, 255, 255)), 1.0);
    private static readonly IPen DarkZeroDbPen = new Pen(new SolidColorBrush(Color.FromArgb(90, 148, 163, 184)), 1.0, DashStyle.Dash);
    private static readonly IBrush DarkNodeFillBrush = new SolidColorBrush(Color.FromArgb(255, 15, 23, 42));
    private static readonly IBrush DarkLabelBrush = new SolidColorBrush(Color.FromArgb(160, 203, 213, 225));

    private static readonly IBrush LightBgBrush = new SolidColorBrush(Color.FromArgb(235, 255, 255, 255));
    private static readonly IPen LightBorderPen = new Pen(new SolidColorBrush(Color.FromArgb(145, 203, 213, 225)), 1.0);
    private static readonly IPen LightGridPen = new Pen(new SolidColorBrush(Color.FromArgb(42, 100, 116, 139)), 1.0);
    private static readonly IPen LightZeroDbPen = new Pen(new SolidColorBrush(Color.FromArgb(120, 100, 116, 139)), 1.0, DashStyle.Dash);
    private static readonly IBrush LightNodeFillBrush = new SolidColorBrush(Color.FromArgb(255, 255, 255, 255));
    private static readonly IBrush LightLabelBrush = new SolidColorBrush(Color.FromArgb(220, 51, 65, 85));

    private static readonly IPen PreampPen = new Pen(new SolidColorBrush(Color.FromArgb(130, 234, 179, 8)), 1.0, DashStyle.Dot);

    private static readonly IPen ActiveCurvePen = new Pen(new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.FromArgb(255, 56, 189, 248), 0.0),
            new GradientStop(Color.FromArgb(255, 52, 211, 153), 0.5),
            new GradientStop(Color.FromArgb(255, 167, 139, 250), 1.0)
        }
    }, 2.4);

    private static readonly IBrush ActiveFillBrush = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.FromArgb(85, 56, 189, 248), 0.0),
            new GradientStop(Color.FromArgb(25, 52, 211, 153), 0.65),
            new GradientStop(Color.FromArgb(4, 15, 23, 42), 1.0)
        }
    };

    private static readonly IPen BypassedCurvePen = new Pen(new SolidColorBrush(Color.FromArgb(110, 148, 163, 184)), 1.6, DashStyle.Dash);
    private static readonly IBrush BypassedFillBrush = new SolidColorBrush(Color.FromArgb(18, 148, 163, 184));

    private static readonly IPen NodeRingPen = new Pen(new SolidColorBrush(Color.FromArgb(255, 56, 189, 248)), 2.0);
    private static readonly IBrush NodeActiveFillBrush = new SolidColorBrush(Color.FromArgb(255, 52, 211, 153));
    private static readonly IBrush NodeGlowBrush = new SolidColorBrush(Color.FromArgb(65, 56, 189, 248));
    private static readonly IPen NodeBypassedPen = new Pen(new SolidColorBrush(Color.FromArgb(130, 148, 163, 184)), 1.5);
    private static readonly Typeface LabelTypeface = Typeface.Default;

    // Pre-allocated biquad coefficient scratch arrays for 10 bands (zero per-frame heap allocation)
    private readonly double[] _b0 = new double[10];
    private readonly double[] _b1 = new double[10];
    private readonly double[] _b2 = new double[10];
    private readonly double[] _a1 = new double[10];
    private readonly double[] _a2 = new double[10];
    private readonly bool[] _bandActive = new bool[10];
    private readonly double[] _bandGainsCache = new double[10];

    private int _draggingBandIndex = -1;
    private int _hoverBandIndex = -1;

    static ParametricEqCurveControl()
    {
        AffectsRender<ParametricEqCurveControl>(BandGainsProperty, PreampDbProperty, IsEqEnabledProperty);
    }

    public IReadOnlyList<double>? BandGains
    {
        get => GetValue(BandGainsProperty);
        set => SetValue(BandGainsProperty, value);
    }

    public double PreampDb
    {
        get => GetValue(PreampDbProperty);
        set => SetValue(PreampDbProperty, value);
    }

    public bool IsEqEnabled
    {
        get => GetValue(IsEqEnabledProperty);
        set => SetValue(IsEqEnabledProperty, value);
    }

    public event Action<int, double>? BandGainChanged;

    public void RefreshCurve() => InvalidateVisual();

    private Rect GetPlotRect(double width, double height)
    {
        double left = Math.Min(36.0, width * 0.14);
        double right = 12.0;
        double top = 12.0;
        double bottom = Math.Min(24.0, height * 0.18);
        return new Rect(left, top, Math.Max(1.0, width - left - right), Math.Max(1.0, height - top - bottom));
    }

    private static double FreqToX(double freqHz, Rect plot)
    {
        double clamped = Math.Clamp(freqHz, MinFreq, MaxFreq);
        double t = (Math.Log10(clamped) - LogMinFreq) / (LogMaxFreq - LogMinFreq);
        return plot.X + t * plot.Width;
    }

    private static double DbToY(double db, Rect plot)
    {
        double clamped = Math.Clamp(db, MinDb, MaxDb);
        double t = (MaxDb - clamped) / (MaxDb - MinDb);
        return plot.Y + t * plot.Height;
    }

    private static double YToDb(double y, Rect plot)
    {
        double t = Math.Clamp((y - plot.Y) / Math.Max(1.0, plot.Height), 0.0, 1.0);
        return MaxDb - t * (MaxDb - MinDb);
    }

    private void ReadAndPrepareBands()
    {
        var gains = BandGains;
        for (int i = 0; i < 10; i++)
        {
            double g = (gains != null && i < gains.Count)
                ? Math.Clamp(gains[i], MinBandGainDb, MaxBandGainDb)
                : 0.0;
            _bandGainsCache[i] = g;

            if (Math.Abs(g) < 0.005)
            {
                _bandActive[i] = false;
                continue;
            }

            _bandActive[i] = true;
            double a = Math.Pow(10.0, g / 40.0);
            double w0 = 2.0 * Math.PI * BandFrequencies[i] / ReferenceSampleRate;
            double cosW0 = Math.Cos(w0);
            double alpha = Math.Sin(w0) / (2.0 * PeakingQ);

            double b0 = 1.0 + alpha * a;
            double b1 = -2.0 * cosW0;
            double b2 = 1.0 - alpha * a;
            double a0 = 1.0 + alpha / a;
            double a1 = -2.0 * cosW0;
            double a2 = 1.0 - alpha / a;

            _b0[i] = b0 / a0;
            _b1[i] = b1 / a0;
            _b2[i] = b2 / a0;
            _a1[i] = a1 / a0;
            _a2[i] = a2 / a0;
        }
    }

    private double EvaluateCompositeDb(double freqHz)
    {
        double totalDb = PreampDb;
        double w = 2.0 * Math.PI * freqHz / ReferenceSampleRate;
        double cos1 = Math.Cos(w);
        double sin1 = Math.Sin(w);
        double cos2 = Math.Cos(2.0 * w);
        double sin2 = Math.Sin(2.0 * w);

        for (int i = 0; i < 10; i++)
        {
            if (!_bandActive[i]) continue;

            double numRe = _b0[i] + _b1[i] * cos1 + _b2[i] * cos2;
            double numIm = -_b1[i] * sin1 - _b2[i] * sin2;
            double denRe = 1.0 + _a1[i] * cos1 + _a2[i] * cos2;
            double denIm = -_a1[i] * sin1 - _a2[i] * sin2;

            double numMagSq = numRe * numRe + numIm * numIm;
            double denMagSq = denRe * denRe + denIm * denIm;
            if (denMagSq > 1e-12)
            {
                double magSq = Math.Max(1e-12, numMagSq / denMagSq);
                totalDb += 10.0 * Math.Log10(magSq);
            }
        }

        return totalDb;
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        double w = Bounds.Width;
        double h = Bounds.Height;
        if (w <= 20 || h <= 20) return;

        bool isLight = ThemeService.IsLightTheme;
        IBrush bgBrush = isLight ? LightBgBrush : DarkBgBrush;
        IPen borderPen = isLight ? LightBorderPen : DarkBorderPen;
        IPen gridPen = isLight ? LightGridPen : DarkGridPen;
        IPen zeroDbPen = isLight ? LightZeroDbPen : DarkZeroDbPen;
        IBrush nodeFillBrush = isLight ? LightNodeFillBrush : DarkNodeFillBrush;
        IBrush labelBrush = isLight ? LightLabelBrush : DarkLabelBrush;

        context.DrawRectangle(bgBrush, borderPen, new Rect(0, 0, w, h), 8, 8);

        Rect plot = GetPlotRect(w, h);
        if (plot.Width <= 10 || plot.Height <= 10) return;

        // Horizontal dB grid lines
        foreach (double db in DbGridLines)
        {
            double y = DbToY(db, plot);
            IPen pen = Math.Abs(db) < 0.01 ? zeroDbPen : gridPen;
            context.DrawLine(pen, new Point(plot.X, y), new Point(plot.Right, y));

            if (Math.Abs(db) <= 12.1)
            {
                string label = db > 0 ? $"+{db:0}" : $"{db:0}";
                var ft = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, LabelTypeface, 10, labelBrush);
                context.DrawText(ft, new Point(Math.Max(4, plot.X - ft.Width - 6), y - ft.Height * 0.5));
            }
        }

        // Vertical log-frequency grid lines & labels
        for (int i = 0; i < BandFrequencies.Length; i++)
        {
            double x = FreqToX(BandFrequencies[i], plot);
            context.DrawLine(gridPen, new Point(x, plot.Y), new Point(x, plot.Bottom));

            var ft = new FormattedText(BandLabels[i], CultureInfo.InvariantCulture, FlowDirection.LeftToRight, LabelTypeface, 10, labelBrush);
            context.DrawText(ft, new Point(x - ft.Width * 0.5, plot.Bottom + 4));
        }

        // Preamp offset reference line if non-zero
        if (Math.Abs(PreampDb) > 0.05)
        {
            double preampY = DbToY(PreampDb, plot);
            context.DrawLine(PreampPen, new Point(plot.X, preampY), new Point(plot.Right, preampY));
        }

        ReadAndPrepareBands();
        bool eqEnabled = IsEqEnabled;

        // Build composite EQ curve and area fill clipped to plot bounds
        using (context.PushClip(plot))
        {
            var curveGeom = new StreamGeometry();
            var fillGeom = new StreamGeometry();

            using (var curveCtx = curveGeom.Open())
            using (var fillCtx = fillGeom.Open())
            {
                for (int i = 0; i <= CurveSamples; i++)
                {
                    double t = (double)i / CurveSamples;
                    double freq = Math.Pow(10.0, LogMinFreq + t * (LogMaxFreq - LogMinFreq));
                    double db = EvaluateCompositeDb(freq);
                    double x = plot.X + t * plot.Width;
                    double y = DbToY(db, plot);

                    var pt = new Point(x, y);
                    if (i == 0)
                    {
                        curveCtx.BeginFigure(pt, false);
                        fillCtx.BeginFigure(new Point(x, plot.Bottom), true);
                        fillCtx.LineTo(pt);
                    }
                    else
                    {
                        curveCtx.LineTo(pt);
                        fillCtx.LineTo(pt);
                    }
                }

                fillCtx.LineTo(new Point(plot.Right, plot.Bottom));
                curveCtx.EndFigure(false);
                fillCtx.EndFigure(true);
            }

            context.DrawGeometry(eqEnabled ? ActiveFillBrush : BypassedFillBrush, null, fillGeom);
            context.DrawGeometry(null, eqEnabled ? ActiveCurvePen : BypassedCurvePen, curveGeom);
        }

        // Draw 10 interactive band nodes
        for (int i = 0; i < BandFrequencies.Length; i++)
        {
            double nx = FreqToX(BandFrequencies[i], plot);
            double ny = DbToY(_bandGainsCache[i], plot);
            var center = new Point(nx, ny);

            bool isActive = i == _draggingBandIndex || i == _hoverBandIndex;
            if (isActive && eqEnabled)
            {
                context.DrawEllipse(NodeGlowBrush, null, center, 10.5, 10.5);
            }

            double radius = isActive ? 5.5 : 4.5;
            if (eqEnabled)
            {
                context.DrawEllipse(isActive ? NodeActiveFillBrush : nodeFillBrush, NodeRingPen, center, radius, radius);
            }
            else
            {
                context.DrawEllipse(nodeFillBrush, NodeBypassedPen, center, radius, radius);
            }
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        var point = e.GetCurrentPoint(this);
        if (!point.Properties.IsLeftButtonPressed) return;

        Rect plot = GetPlotRect(Bounds.Width, Bounds.Height);
        if (plot.Width <= 10 || plot.Height <= 10) return;

        ReadAndPrepareBands();
        Point pos = point.Position;

        int bestBand = -1;
        double bestDistSq = double.MaxValue;
        for (int i = 0; i < BandFrequencies.Length; i++)
        {
            double nx = FreqToX(BandFrequencies[i], plot);
            double ny = DbToY(_bandGainsCache[i], plot);
            double dx = pos.X - nx;
            double dy = pos.Y - ny;
            double distSq = dx * dx + dy * dy;
            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                bestBand = i;
            }
        }

        if (bestBand >= 0)
        {
            _draggingBandIndex = bestBand;
            e.Pointer.Capture(this);
            double newGain = Math.Clamp(Math.Round(YToDb(pos.Y, plot), 2), MinBandGainDb, MaxBandGainDb);
            BandGainChanged?.Invoke(bestBand, newGain);
            InvalidateVisual();
            e.Handled = true;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        Rect plot = GetPlotRect(Bounds.Width, Bounds.Height);
        if (plot.Width <= 10 || plot.Height <= 10) return;

        Point pos = e.GetPosition(this);

        if (_draggingBandIndex >= 0)
        {
            double newGain = Math.Clamp(Math.Round(YToDb(pos.Y, plot), 2), MinBandGainDb, MaxBandGainDb);
            BandGainChanged?.Invoke(_draggingBandIndex, newGain);
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        ReadAndPrepareBands();
        int newHover = -1;
        double bestDistSq = 18.0 * 18.0;
        for (int i = 0; i < BandFrequencies.Length; i++)
        {
            double nx = FreqToX(BandFrequencies[i], plot);
            double ny = DbToY(_bandGainsCache[i], plot);
            double dx = pos.X - nx;
            double dy = pos.Y - ny;
            double distSq = dx * dx + dy * dy;
            if (distSq <= bestDistSq)
            {
                bestDistSq = distSq;
                newHover = i;
            }
        }

        if (newHover != _hoverBandIndex)
        {
            _hoverBandIndex = newHover;
            InvalidateVisual();
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_draggingBandIndex >= 0)
        {
            _draggingBandIndex = -1;
            e.Pointer.Capture(null);
            InvalidateVisual();
            e.Handled = true;
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_draggingBandIndex >= 0)
        {
            _draggingBandIndex = -1;
            InvalidateVisual();
        }
    }
}
