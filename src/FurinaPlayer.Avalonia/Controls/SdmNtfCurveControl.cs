using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using FurinaPlayer.Audio.Dsp;
using FurinaPlayer.Avalonia.Services;

namespace FurinaPlayer.Avalonia.Controls;

/// <summary>
/// ECHO-grade Sigma-Delta Modulator (SDM / DSD) Noise Transfer Function (NTF) visualizer.
/// Plots 20 Hz .. Nyquist (-160 dB .. +10 dB) with 20 Hz - 20 kHz baseband shading,
/// exact bounded pole/zero IIR curve evaluation (including 512+fs 100 kHz spread),
/// and interactive pointer hover frequency/dB crosshair inspection.
/// </summary>
public class SdmNtfCurveControl : Control
{
    public static readonly StyledProperty<int> OrderProperty =
        AvaloniaProperty.Register<SdmNtfCurveControl, int>(nameof(Order), 3);

    public static readonly StyledProperty<int> OsrProperty =
        AvaloniaProperty.Register<SdmNtfCurveControl, int>(nameof(Osr), 128);

    public static readonly StyledProperty<bool> ShowCurveProperty =
        AvaloniaProperty.Register<SdmNtfCurveControl, bool>(nameof(ShowCurve), true);

    public static readonly StyledProperty<FurinaPlayerSdmModulator?> ModulatorProperty =
        AvaloniaProperty.Register<SdmNtfCurveControl, FurinaPlayerSdmModulator?>(nameof(Modulator));

    private const double BaseSampleRate = 44100.0;
    private const double MinFreq = 20.0;
    private const double AudibleBoundaryHz = 20000.0;
    private const double MinDb = -160.0;
    private const double MaxDb = 10.0;
    private const int CurveSamples = 260;

    private static readonly double[] DbGridLines = { 10.0, 0.0, -40.0, -80.0, -120.0, -160.0 };
    private static readonly double[] FreqTicks = { 20.0, 1000.0, 20000.0, 100000.0, 1000000.0, 10000000.0 };

    private static readonly IPen DarkGridPen = new Pen(new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)), 1.0);
    private static readonly IBrush DarkLabelBrush = new SolidColorBrush(Color.FromArgb(170, 203, 213, 225));
    private static readonly IBrush DarkReadoutBg = new SolidColorBrush(Color.FromArgb(235, 18, 24, 38));
    private static readonly IPen DarkReadoutBorder = new Pen(new SolidColorBrush(Color.FromArgb(65, 255, 255, 255)), 1.0);

    private static readonly IPen LightGridPen = new Pen(new SolidColorBrush(Color.FromArgb(32, 15, 23, 42)), 1.0);
    private static readonly IBrush LightLabelBrush = new SolidColorBrush(Color.FromArgb(205, 113, 117, 125));
    private static readonly IBrush LightReadoutBg = new SolidColorBrush(Color.FromArgb(245, 255, 255, 255));
    private static readonly IPen LightReadoutBorder = new Pen(new SolidColorBrush(Color.FromArgb(55, 15, 23, 42)), 1.0);

    private static readonly IBrush BasebandShadeBrush = new SolidColorBrush(Color.FromArgb(26, 37, 132, 94));
    private static readonly IBrush BasebandLabelBrushLight = new SolidColorBrush(Color.FromArgb(240, 37, 132, 94));
    private static readonly IBrush BasebandLabelBrushDark = new SolidColorBrush(Color.FromArgb(240, 52, 211, 153));

    private static readonly IPen NtfCurvePenLight = new Pen(new SolidColorBrush(Color.FromArgb(255, 49, 85, 217)), 2.0, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
    private static readonly IPen NtfCurvePenDark = new Pen(new SolidColorBrush(Color.FromArgb(255, 96, 165, 250)), 2.0, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
    private static readonly IPen HoverHairPenLight = new Pen(new SolidColorBrush(Color.FromArgb(185, 49, 85, 217)), 1.0, new DashStyle(new[] { 2.0, 4.0 }, 0));
    private static readonly IPen HoverHairPenDark = new Pen(new SolidColorBrush(Color.FromArgb(185, 96, 165, 250)), 1.0, new DashStyle(new[] { 2.0, 4.0 }, 0));

    private static readonly Typeface MonoTypeface = new Typeface("Consolas, Cascadia Mono, Segoe UI");

    private double? _hoverNormalizedX;

    static SdmNtfCurveControl()
    {
        AffectsRender<SdmNtfCurveControl>(OrderProperty, OsrProperty, ShowCurveProperty, ModulatorProperty);
    }

    public SdmNtfCurveControl()
    {
        ClipToBounds = true;
    }

    public int Order
    {
        get => GetValue(OrderProperty);
        set => SetValue(OrderProperty, value);
    }

    public int Osr
    {
        get => GetValue(OsrProperty);
        set => SetValue(OsrProperty, value);
    }

    public bool ShowCurve
    {
        get => GetValue(ShowCurveProperty);
        set => SetValue(ShowCurveProperty, value);
    }

    public FurinaPlayerSdmModulator? Modulator
    {
        get => GetValue(ModulatorProperty);
        set => SetValue(ModulatorProperty, value);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        double w = Bounds.Width;
        double plotLeft = Math.Min(46.0, w * 0.14);
        double plotWidth = Math.Max(1.0, w - plotLeft - 18.0);
        double x = e.GetPosition(this).X;
        _hoverNormalizedX = Math.Clamp((x - plotLeft) / plotWidth, 0.0, 1.0);
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_hoverNormalizedX.HasValue)
        {
            _hoverNormalizedX = null;
            InvalidateVisual();
        }
    }

    private double EvaluateNtfDb(double freqHz, double dsdSampleRate)
    {
        var mod = Modulator;
        if (mod != null && mod.FeedbackCoefficients.Count > 0)
        {
            return mod.ComputeNtfDb(freqHz, dsdSampleRate);
        }

        int order = Math.Clamp(Order, 1, 8);
        double peakGain = order <= 3 ? 1.50 : (order == 6 ? 1.65 : 1.60);
        double poleRadius = 2.0 / Math.Pow(peakGain, 1.0 / order) - 1.0;
        double w = 2.0 * Math.PI * Math.Max(0.0, freqHz) / dsdSampleRate;
        double cosW = Math.Cos(w);
        double sinW = Math.Sin(w);
        double numMag = Math.Sqrt((1.0 - cosW) * (1.0 - cosW) + sinW * sinW);
        double denMag = Math.Max(1e-12, Math.Sqrt((1.0 - poleRadius * cosW) * (1.0 - poleRadius * cosW) + poleRadius * poleRadius * sinW * sinW));
        return 20.0 * order * Math.Log10(Math.Max(1e-12, numMag / denMag));
    }

    private static double FreqToX(double freqHz, double logMin, double logMax, Rect plot)
    {
        double clamped = Math.Clamp(freqHz, MinFreq, Math.Pow(10.0, logMax));
        double t = (Math.Log10(clamped) - logMin) / Math.Max(1e-6, logMax - logMin);
        return plot.X + t * plot.Width;
    }

    private static double DbToY(double db, Rect plot)
    {
        double clamped = Math.Clamp(db, MinDb, MaxDb);
        double t = (MaxDb - clamped) / (MaxDb - MinDb);
        return plot.Y + t * plot.Height;
    }

    private static string FormatTickFreq(double hz)
    {
        if (hz >= 1_000_000.0) return "1M";
        if (hz >= 1_000.0) return $"{hz / 1_000.0:0}k";
        return $"{hz:0}";
    }

    private static string FormatReadoutFreq(double hz)
    {
        if (hz >= 1_000_000.0) return $"{hz / 1_000_000.0:0.00} MHz";
        if (hz >= 100_000.0) return $"{hz / 1_000.0:0} kHz";
        if (hz >= 1_000.0) return $"{hz / 1_000.0:0.0} kHz";
        return $"{Math.Round(hz):0} Hz";
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        double w = Bounds.Width;
        double h = Bounds.Height;
        if (w <= 30 || h <= 30) return;

        bool isLight = ThemeService.IsLightTheme;
        IPen gridPen = isLight ? LightGridPen : DarkGridPen;
        IBrush labelBrush = isLight ? LightLabelBrush : DarkLabelBrush;
        IBrush accentBrush = isLight ? BasebandLabelBrushLight : BasebandLabelBrushDark;
        IPen curvePen = isLight ? NtfCurvePenLight : NtfCurvePenDark;

        double left = Math.Min(46.0, w * 0.14);
        double right = 18.0;
        double top = 16.0;
        double bottom = 26.0;
        var plot = new Rect(left, top, Math.Max(1.0, w - left - right), Math.Max(1.0, h - top - bottom));
        if (plot.Width <= 10 || plot.Height <= 10) return;

        int osr = Math.Max(64, Osr);
        double dsdSampleRate = BaseSampleRate * osr;
        double nyquistHz = dsdSampleRate * 0.5;
        double logMin = Math.Log10(MinFreq);
        double logMax = Math.Log10(nyquistHz);

        // Shaded 20 Hz - 20 kHz PCM baseband
        double x20k = FreqToX(Math.Min(AudibleBoundaryHz, nyquistHz), logMin, logMax, plot);
        context.DrawRectangle(BasebandShadeBrush, null, new Rect(plot.X, plot.Y, Math.Max(0.0, x20k - plot.X), plot.Height));

        // Horizontal dB lines: 10, 0, -40, -80, -120, -160
        foreach (double db in DbGridLines)
        {
            double y = DbToY(db, plot);
            context.DrawLine(gridPen, new Point(plot.X, y), new Point(plot.Right, y));

            string label = db.ToString("0", CultureInfo.InvariantCulture);
            var ft = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MonoTypeface, 10, labelBrush);
            context.DrawText(ft, new Point(Math.Max(2, plot.X - ft.Width - 8), y - ft.Height * 0.5));
        }

        // X-axis frequency ticks: 20, 1k, 20k, 100k, 1M
        foreach (double f in FreqTicks)
        {
            if (f >= nyquistHz) continue;
            double x = FreqToX(f, logMin, logMax, plot);
            var ft = new FormattedText(FormatTickFreq(f), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MonoTypeface, 10, labelBrush);
            context.DrawText(ft, new Point(Math.Clamp(x - ft.Width * 0.5, plot.X, plot.Right - ft.Width), plot.Bottom + 7));
        }

        // NTF Curve (rendered when active / preview enabled)
        if (ShowCurve)
        {
            using (context.PushClip(plot))
            {
                var curveGeom = new StreamGeometry();
                using (var ctx = curveGeom.Open())
                {
                    for (int i = 0; i <= CurveSamples; i++)
                    {
                        double t = (double)i / CurveSamples;
                        double freq = MinFreq * Math.Pow(nyquistHz / MinFreq, t);
                        double db = EvaluateNtfDb(freq, dsdSampleRate);
                        double x = plot.X + t * plot.Width;
                        double y = DbToY(db, plot);
                        var pt = new Point(x, y);
                        if (i == 0) ctx.BeginFigure(pt, false);
                        else ctx.LineTo(pt);
                    }
                    ctx.EndFigure(false);
                }

                context.DrawGeometry(null, curvePen, curveGeom);

                // Interactive pointer hover crosshair + dot
                if (_hoverNormalizedX.HasValue)
                {
                    double tHover = _hoverNormalizedX.Value;
                    double freqHover = MinFreq * Math.Pow(nyquistHz / MinFreq, tHover);
                    double dbHover = EvaluateNtfDb(freqHover, dsdSampleRate);
                    double hx = plot.X + tHover * plot.Width;
                    double hy = DbToY(dbHover, plot);
                    IPen hairPen = isLight ? HoverHairPenLight : HoverHairPenDark;

                    context.DrawLine(hairPen, new Point(hx, plot.Y), new Point(hx, plot.Bottom));
                    context.DrawLine(hairPen, new Point(plot.X, hy), new Point(plot.Right, hy));

                    IBrush dotFill = isLight ? Brushes.White : DarkReadoutBg;
                    context.DrawEllipse(dotFill, curvePen, new Point(hx, hy), 4, 4);
                }
            }
        }

        // "PCM baseband" label top-left
        var badge = new FormattedText("PCM baseband", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MonoTypeface, 10, accentBrush);
        context.DrawText(badge, new Point(plot.X + 8, plot.Y + 6));

        // Floating readout pill when hovered
        if (ShowCurve && _hoverNormalizedX.HasValue)
        {
            double tHover = _hoverNormalizedX.Value;
            double freqHover = MinFreq * Math.Pow(nyquistHz / MinFreq, tHover);
            double dbHover = EvaluateNtfDb(freqHover, dsdSampleRate);
            string freqStr = FormatReadoutFreq(freqHover);
            string text = $"⌖  {freqStr}   {dbHover:0.0} dB";
            var rt = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MonoTypeface, 10.5, isLight ? BasebandLabelBrushLight : Brushes.White);
            var pillRect = new Rect(plot.Right - rt.Width - 18, plot.Y + 6, rt.Width + 14, rt.Height + 8);
            context.DrawRectangle(isLight ? LightReadoutBg : DarkReadoutBg, isLight ? LightReadoutBorder : DarkReadoutBorder, pillRect, 6, 6);
            context.DrawText(rt, new Point(pillRect.X + 7, pillRect.Y + 4));
        }
    }
}
