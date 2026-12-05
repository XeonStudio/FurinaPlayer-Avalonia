using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using FurinaPlayer.Audio.Dsp;

namespace FurinaPlayer.Avalonia.Controls;

/// <summary>
/// iZotope Insight Pro Spectrum Analyzer (8192-pt Blackman-Harris FFT, 128 log bands, 20Hz-20kHz)
/// supporting Real-Time Curve, 1/3 Octave Bars, and Temporal Average modes, Peak Hold, and +3 dB/Oct tilt.
/// </summary>
public class InsightSpectrumControl : Control
{
    public static readonly StyledProperty<string> DisplayModeProperty =
        AvaloniaProperty.Register<InsightSpectrumControl, string>(nameof(DisplayMode), "Curve");

    public static readonly StyledProperty<bool> ShowPeakHoldProperty =
        AvaloniaProperty.Register<InsightSpectrumControl, bool>(nameof(ShowPeakHold), true);

    public static readonly StyledProperty<double> TiltDbPerOctaveProperty =
        AvaloniaProperty.Register<InsightSpectrumControl, double>(nameof(TiltDbPerOctave), 3.0);

    public string DisplayMode
    {
        get => GetValue(DisplayModeProperty);
        set => SetValue(DisplayModeProperty, value);
    }

    public bool ShowPeakHold
    {
        get => GetValue(ShowPeakHoldProperty);
        set => SetValue(ShowPeakHoldProperty, value);
    }

    public double TiltDbPerOctave
    {
        get => GetValue(TiltDbPerOctaveProperty);
        set => SetValue(TiltDbPerOctaveProperty, value);
    }

    private const int Bands = InsightProAnalyzer.SpectrumBandCount;
    private readonly float[] _smoothedDb = new float[Bands];
    private readonly float[] _avgDb = new float[Bands];
    private readonly DispatcherTimer _timer;
    private Point? _hoverPoint;

    private static readonly IBrush _bgBrush = new SolidColorBrush(Color.FromRgb(14, 18, 26));
    private static readonly IPen _borderPen = new Pen(new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), 1);
    private static readonly IPen _gridPen = new Pen(new SolidColorBrush(Color.FromArgb(26, 148, 163, 184)), 1);
    private static readonly IPen _curvePen = new Pen(new SolidColorBrush(Color.FromRgb(56, 189, 248)), 1.5);
    private static readonly IPen _avgPen = new Pen(new SolidColorBrush(Color.FromRgb(52, 211, 153)), 1.4);
    private static readonly IPen _peakHoldPen = new Pen(new SolidColorBrush(Color.FromArgb(190, 245, 158, 11)), 1.1);
    private static readonly IPen _crosshairPen = new Pen(new SolidColorBrush(Color.FromArgb(95, 148, 163, 184)), 1, DashStyle.Dash);
    private static readonly IBrush _fillBrush = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.FromArgb(110, 56, 189, 248), 0.0),
            new GradientStop(Color.FromArgb(12, 56, 189, 248), 1.0)
        }
    };
    private static readonly IBrush _octaveBarBrush = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.FromRgb(56, 189, 248), 0.0),
            new GradientStop(Color.FromRgb(14, 116, 144), 1.0)
        }
    };
    private static readonly IBrush _octaveCapBrush = new SolidColorBrush(Color.FromRgb(245, 158, 11));
    private static readonly IBrush _labelBrush = new SolidColorBrush(Color.FromArgb(170, 148, 163, 184));
    private static readonly IBrush _readoutBrush = new SolidColorBrush(Color.FromRgb(125, 211, 252));
    private static readonly Typeface _font = new("Consolas, Segoe UI, sans-serif");

    static InsightSpectrumControl()
    {
        DisplayModeProperty.Changed.AddClassHandler<InsightSpectrumControl>((c, _) => c.InvalidateVisual());
        ShowPeakHoldProperty.Changed.AddClassHandler<InsightSpectrumControl>((c, _) => c.InvalidateVisual());
        TiltDbPerOctaveProperty.Changed.AddClassHandler<InsightSpectrumControl>((c, _) => c.InvalidateVisual());
    }

    public InsightSpectrumControl()
    {
        Array.Fill(_smoothedDb, -96f);
        Array.Fill(_avgDb, -96f);
        ClipToBounds = true;

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(45) };
        _timer.Tick += (_, _) =>
        {
            UpdateSpectrumBuffers();
            InvalidateVisual();
        };
        _timer.Start();
    }

    private void UpdateSpectrumBuffers()
    {
        InsightProSnapshot snap = InsightProAnalyzer.Shared.GetSnapshot();
        float[] src = snap.SpectrumDb;
        if (src == null || src.Length == 0) return;

        int n = Math.Min(Bands, src.Length);
        for (int i = 0; i < n; i++)
        {
            float v = Math.Clamp(src[i], -96f, 0f);
            _smoothedDb[i] = v > _smoothedDb[i]
                ? _smoothedDb[i] * 0.35f + v * 0.65f
                : _smoothedDb[i] * 0.78f + v * 0.22f;

            _avgDb[i] = _avgDb[i] * 0.86f + v * 0.14f;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        _hoverPoint = e.GetPosition(this);
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hoverPoint = null;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        double w = Bounds.Width;
        double h = Bounds.Height;
        if (w <= 40 || h <= 30) return;

        context.DrawRectangle(_bgBrush, _borderPen, new Rect(0, 0, w, h), 6, 6);

        double leftPad = 26;
        double rightPad = 8;
        double topPad = 10;
        double bottomPad = 15;
        double plotW = Math.Max(10, w - leftPad - rightPad);
        double plotH = Math.Max(10, h - topPad - bottomPad);

        const double minDb = -96.0;
        const double maxDb = 0.0;
        double logMin = Math.Log10(20.0);
        double logMax = Math.Log10(20000.0);

        double MapY(double db)
        {
            double norm = Math.Clamp((db - minDb) / (maxDb - minDb), 0.0, 1.0);
            return topPad + (1.0 - norm) * plotH;
        }

        double MapFreqX(double hz)
        {
            double u = Math.Clamp((Math.Log10(Math.Max(20.0, hz)) - logMin) / (logMax - logMin), 0.0, 1.0);
            return leftPad + u * plotW;
        }

        // Magnitude ruler: 0, -24, -48, -72, -96 dB
        foreach (int db in new[] { 0, -24, -48, -72, -96 })
        {
            double y = MapY(db);
            context.DrawLine(_gridPen, new Point(leftPad, y), new Point(w - rightPad, y));
            var ft = new FormattedText(db.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _font, 8, _labelBrush);
            context.DrawText(ft, new Point(3, y - 5));
        }

        // Logarithmic Frequency Ruler: 50, 100, 200, 500, 1k, 2k, 5k, 10k, 20k
        (double hz, string lbl)[] fTicks =
        {
            (50, "50"), (100, "100"), (200, "200"), (500, "500"),
            (1000, "1k"), (2000, "2k"), (5000, "5k"), (10000, "10k"), (20000, "20k")
        };
        foreach (var (hz, lbl) in fTicks)
        {
            double x = MapFreqX(hz);
            context.DrawLine(_gridPen, new Point(x, topPad), new Point(x, topPad + plotH));
            var ft = new FormattedText(lbl, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _font, 8, _labelBrush);
            context.DrawText(ft, new Point(Math.Min(w - rightPad - ft.Width, x - ft.Width / 2.0), topPad + plotH + 2));
        }

        InsightProSnapshot snap = InsightProAnalyzer.Shared.GetSnapshot();
        float[] freqs = snap.SpectrumFrequenciesHz;
        float[] peakHold = snap.SpectrumPeakHoldDb;
        double tilt = TiltDbPerOctave;
        double ApplyTilt(double db, double hz)
        {
            if (db <= minDb + 0.5) return minDb;
            if (Math.Abs(tilt) < 0.01) return db;
            double octaves = Math.Log(Math.Max(20.0, hz) / 1000.0, 2.0);
            return Math.Clamp(db + octaves * tilt, minDb, maxDb);
        }

        string mode = DisplayMode ?? "Curve";
        if (string.Equals(mode, "Octave", StringComparison.OrdinalIgnoreCase))
        {
            // 31 ISO 1/3 Octave bands (every 4th band from 128 bands)
            const int octCount = 31;
            double slotW = plotW / octCount;
            double barW = Math.Max(2.0, slotW - 2.0);

            for (int b = 0; b < octCount; b++)
            {
                int i0 = b * Bands / octCount;
                int i1 = Math.Min(Bands - 1, (b + 1) * Bands / octCount);
                double maxVal = minDb;
                double maxPeak = minDb;
                double hz = (freqs != null && i0 < freqs.Length) ? freqs[i0] : 1000.0;
                for (int k = i0; k <= i1; k++)
                {
                    double f = (freqs != null && k < freqs.Length) ? freqs[k] : hz;
                    double v = ApplyTilt(_smoothedDb[k], f);
                    if (v > maxVal) maxVal = v;
                    if (peakHold != null && k < peakHold.Length)
                    {
                        double pv = ApplyTilt(peakHold[k], f);
                        if (pv > maxPeak) maxPeak = pv;
                    }
                }

                double x = leftPad + b * slotW + 1.0;
                if (maxVal > minDb + 0.5)
                {
                    double yTop = MapY(maxVal);
                    double barH = Math.Max(1.0, (topPad + plotH) - yTop);
                    context.DrawRectangle(_octaveBarBrush, null, new Rect(x, yTop, barW, barH), 1, 1);
                }

                if (ShowPeakHold && maxPeak > minDb + 2.0)
                {
                    double yPk = MapY(maxPeak);
                    context.DrawRectangle(_octaveCapBrush, null, new Rect(x, Math.Max(topPad, yPk), barW, 1.8));
                }
            }
        }
        else
        {
            // Smooth 128-band Curve + Fill (+ Average curve if mode == Average, + PeakHold)
            var mainGeom = new StreamGeometry();
            var fillGeom = new StreamGeometry();
            var avgGeom = string.Equals(mode, "Average", StringComparison.OrdinalIgnoreCase) ? new StreamGeometry() : null;
            var pkGeom = ShowPeakHold ? new StreamGeometry() : null;

            using var mCtx = mainGeom.Open();
            using var fCtx = fillGeom.Open();
            using var aCtx = avgGeom?.Open();
            using var pCtx = pkGeom?.Open();

            bool hasMainSignal = false;
            bool hasAvgSignal = false;
            bool hasPeakSignal = false;
            double lastX = leftPad;
            for (int i = 0; i < Bands; i++)
            {
                double x = leftPad + (double)i / (Bands - 1) * plotW;
                double hz = (freqs != null && i < freqs.Length) ? freqs[i] : 20.0 * Math.Pow(1000.0, (double)i / (Bands - 1));
                double dbVal = ApplyTilt(_smoothedDb[i], hz);
                double avgVal = ApplyTilt(_avgDb[i], hz);
                double pkRaw = (peakHold != null && i < peakHold.Length) ? peakHold[i] : -96f;
                double pkVal = ApplyTilt(pkRaw, hz);

                if (dbVal > minDb + 0.5) hasMainSignal = true;
                if (avgVal > minDb + 0.5) hasAvgSignal = true;
                if (pkVal > minDb + 0.5) hasPeakSignal = true;

                double y = MapY(dbVal);
                double yAvg = MapY(avgVal);
                double yPk = MapY(pkVal);

                if (i == 0)
                {
                    mCtx.BeginFigure(new Point(x, y), false);
                    fCtx.BeginFigure(new Point(x, topPad + plotH), true);
                    fCtx.LineTo(new Point(x, y));
                    aCtx?.BeginFigure(new Point(x, yAvg), false);
                    pCtx?.BeginFigure(new Point(x, yPk), false);
                }
                else
                {
                    mCtx.LineTo(new Point(x, y));
                    fCtx.LineTo(new Point(x, y));
                    aCtx?.LineTo(new Point(x, yAvg));
                    pCtx?.LineTo(new Point(x, yPk));
                }
                lastX = x;
            }

            fCtx.LineTo(new Point(lastX, topPad + plotH));
            mCtx.EndFigure(false);
            fCtx.EndFigure(true);
            aCtx?.EndFigure(false);
            pCtx?.EndFigure(false);

            if (hasMainSignal)
            {
                context.DrawGeometry(_fillBrush, null, fillGeom);
                context.DrawGeometry(null, _curvePen, mainGeom);
            }
            if (pkGeom != null && hasPeakSignal) context.DrawGeometry(null, _peakHoldPen, pkGeom);
            if (avgGeom != null && hasAvgSignal) context.DrawGeometry(null, _avgPen, avgGeom);
        }

        // Hover frequency/magnitude inspector crosshair
        if (_hoverPoint is { } hp && hp.X >= leftPad && hp.X <= leftPad + plotW && hp.Y >= topPad && hp.Y <= topPad + plotH)
        {
            context.DrawLine(_crosshairPen, new Point(hp.X, topPad), new Point(hp.X, topPad + plotH));
            context.DrawLine(_crosshairPen, new Point(leftPad, hp.Y), new Point(leftPad + plotW, hp.Y));

            double u = (hp.X - leftPad) / plotW;
            double hoverHz = Math.Pow(10.0, logMin + u * (logMax - logMin));
            double hoverDb = maxDb - ((hp.Y - topPad) / plotH) * (maxDb - minDb);
            string hzText = hoverHz >= 1000.0 ? $"{hoverHz / 1000.0:0.0}k Hz" : $"{hoverHz:0} Hz";
            var readout = new FormattedText($"{hzText} · {hoverDb:0.0} dB", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _font, 8.5, _readoutBrush);
            context.DrawText(readout, new Point(w - rightPad - readout.Width, 2));
        }
    }
}
