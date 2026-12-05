using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using FurinaPlayer.Avalonia.Services;

namespace FurinaPlayer.Avalonia.Controls;

/// <summary>
/// Dynamic range compressor input/output transfer curve (-60..0 dBFS) with soft-knee transition,
/// threshold crosshair, unity reference line, and live vertical Gain Reduction meter bar.
/// </summary>
public class CompressorTransferControl : Control
{
    public static readonly StyledProperty<double> ThresholdDbProperty =
        AvaloniaProperty.Register<CompressorTransferControl, double>(nameof(ThresholdDb), -12.0);

    public static readonly StyledProperty<double> RatioProperty =
        AvaloniaProperty.Register<CompressorTransferControl, double>(nameof(Ratio), 4.0);

    public static readonly StyledProperty<double> KneeDbProperty =
        AvaloniaProperty.Register<CompressorTransferControl, double>(nameof(KneeDb), 6.0);

    public static readonly StyledProperty<double> GainReductionDbProperty =
        AvaloniaProperty.Register<CompressorTransferControl, double>(nameof(GainReductionDb), 0.0);

    private const double MinDb = -60.0;
    private const double MaxDb = 0.0;
    private const double MaxMeterGrDb = 30.0;
    private const int CurveSamples = 120;

    private static readonly double[] DbTicks = { 0.0, -12.0, -24.0, -36.0, -48.0, -60.0 };

    private static readonly IBrush DarkBgBrush = new SolidColorBrush(Color.FromArgb(220, 10, 15, 25));
    private static readonly IPen DarkBorderPen = new Pen(new SolidColorBrush(Color.FromArgb(45, 255, 255, 255)), 1.0);
    private static readonly IPen DarkGridPen = new Pen(new SolidColorBrush(Color.FromArgb(28, 255, 255, 255)), 1.0);
    private static readonly IPen DarkUnityPen = new Pen(new SolidColorBrush(Color.FromArgb(75, 148, 163, 184)), 1.2, DashStyle.Dash);
    private static readonly IBrush DarkMeterTrackBrush = new SolidColorBrush(Color.FromArgb(180, 15, 23, 42));
    private static readonly IBrush DarkLabelBrush = new SolidColorBrush(Color.FromArgb(165, 203, 213, 225));

    private static readonly IBrush LightBgBrush = new SolidColorBrush(Color.FromArgb(235, 255, 255, 255));
    private static readonly IPen LightBorderPen = new Pen(new SolidColorBrush(Color.FromArgb(145, 203, 213, 225)), 1.0);
    private static readonly IPen LightGridPen = new Pen(new SolidColorBrush(Color.FromArgb(42, 100, 116, 139)), 1.0);
    private static readonly IPen LightUnityPen = new Pen(new SolidColorBrush(Color.FromArgb(115, 100, 116, 139)), 1.2, DashStyle.Dash);
    private static readonly IBrush LightMeterTrackBrush = new SolidColorBrush(Color.FromArgb(200, 226, 232, 240));
    private static readonly IBrush LightLabelBrush = new SolidColorBrush(Color.FromArgb(220, 51, 65, 85));

    private static readonly IPen CrosshairPen = new Pen(new SolidColorBrush(Color.FromArgb(130, 234, 179, 8)), 1.0, DashStyle.Dash);

    private static readonly IPen TransferCurvePen = new Pen(new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.FromArgb(255, 56, 189, 248), 0.0),
            new GradientStop(Color.FromArgb(255, 52, 211, 153), 1.0)
        }
    }, 2.4);

    private static readonly IBrush CompressionRegionBrush = new SolidColorBrush(Color.FromArgb(38, 251, 146, 60));
    private static readonly IBrush ThresholdDotBrush = new SolidColorBrush(Color.FromArgb(255, 250, 204, 21));
    private static readonly IBrush ThresholdGlowBrush = new SolidColorBrush(Color.FromArgb(65, 250, 204, 21));

    private static readonly IBrush MeterFillBrush = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.FromArgb(255, 251, 191, 36), 0.0),
            new GradientStop(Color.FromArgb(255, 249, 115, 22), 0.55),
            new GradientStop(Color.FromArgb(255, 244, 63, 94), 1.0)
        }
    };

    private static readonly IBrush GrTextBrush = new SolidColorBrush(Color.FromArgb(230, 217, 119, 6));
    private static readonly Typeface LabelTypeface = Typeface.Default;

    static CompressorTransferControl()
    {
        AffectsRender<CompressorTransferControl>(ThresholdDbProperty, RatioProperty, KneeDbProperty, GainReductionDbProperty);
    }

    public double ThresholdDb
    {
        get => GetValue(ThresholdDbProperty);
        set => SetValue(ThresholdDbProperty, value);
    }

    public double Ratio
    {
        get => GetValue(RatioProperty);
        set => SetValue(RatioProperty, value);
    }

    public double KneeDb
    {
        get => GetValue(KneeDbProperty);
        set => SetValue(KneeDbProperty, value);
    }

    public double GainReductionDb
    {
        get => GetValue(GainReductionDbProperty);
        set => SetValue(GainReductionDbProperty, value);
    }

    private static double ComputeOutputDb(double inputDb, double thresholdDb, double ratio, double kneeDb)
    {
        double clampedRatio = Math.Max(1.0, ratio);
        double slope = 1.0 - 1.0 / clampedRatio;
        double overDb = inputDb - thresholdDb;
        double reductionDb;

        if (kneeDb <= 0.001)
        {
            reductionDb = Math.Max(0.0, overDb * slope);
        }
        else
        {
            double halfKnee = kneeDb * 0.5;
            if (overDb <= -halfKnee)
            {
                reductionDb = 0.0;
            }
            else if (overDb >= halfKnee)
            {
                reductionDb = overDb * slope;
            }
            else
            {
                double kneePos = overDb + halfKnee;
                reductionDb = slope * kneePos * kneePos / (2.0 * kneeDb);
            }
        }

        return inputDb - reductionDb;
    }

    private static double InputDbToX(double db, Rect plot)
    {
        double t = (Math.Clamp(db, MinDb, MaxDb) - MinDb) / (MaxDb - MinDb);
        return plot.X + t * plot.Width;
    }

    private static double OutputDbToY(double db, Rect plot)
    {
        double t = (MaxDb - Math.Clamp(db, MinDb, MaxDb)) / (MaxDb - MinDb);
        return plot.Y + t * plot.Height;
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        double w = Bounds.Width;
        double h = Bounds.Height;
        if (w <= 30 || h <= 30) return;

        bool isLight = ThemeService.IsLightTheme;
        IBrush bgBrush = isLight ? LightBgBrush : DarkBgBrush;
        IPen borderPen = isLight ? LightBorderPen : DarkBorderPen;
        IPen gridPen = isLight ? LightGridPen : DarkGridPen;
        IPen unityPen = isLight ? LightUnityPen : DarkUnityPen;
        IBrush meterTrackBrush = isLight ? LightMeterTrackBrush : DarkMeterTrackBrush;
        IBrush labelBrush = isLight ? LightLabelBrush : DarkLabelBrush;

        context.DrawRectangle(bgBrush, borderPen, new Rect(0, 0, w, h), 8, 8);

        double meterWidth = Math.Clamp(w * 0.09, 14.0, 22.0);
        double meterGap = 12.0;
        double left = Math.Min(34.0, w * 0.14);
        double right = meterWidth + meterGap + 14.0;
        double top = 14.0;
        double bottom = Math.Min(24.0, h * 0.16);

        var plot = new Rect(left, top, Math.Max(1.0, w - left - right), Math.Max(1.0, h - top - bottom));
        if (plot.Width <= 10 || plot.Height <= 10) return;

        // Grid & axis labels
        foreach (double db in DbTicks)
        {
            double x = InputDbToX(db, plot);
            double y = OutputDbToY(db, plot);

            context.DrawLine(gridPen, new Point(plot.X, y), new Point(plot.Right, y));
            context.DrawLine(gridPen, new Point(x, plot.Y), new Point(x, plot.Bottom));

            if (db > MinDb)
            {
                var yFt = new FormattedText($"{db:0}", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, LabelTypeface, 9.5, labelBrush);
                context.DrawText(yFt, new Point(Math.Max(4, plot.X - yFt.Width - 5), y - yFt.Height * 0.5));
            }

            if (db >= -48.0)
            {
                var xFt = new FormattedText($"{db:0}", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, LabelTypeface, 9.5, labelBrush);
                context.DrawText(xFt, new Point(Math.Clamp(x - xFt.Width * 0.5, plot.X, plot.Right - xFt.Width), plot.Bottom + 4));
            }
        }

        // 1:1 Unity reference line
        context.DrawLine(unityPen, new Point(plot.X, plot.Bottom), new Point(plot.Right, plot.Y));

        double threshold = Math.Clamp(ThresholdDb, MinDb, MaxDb);
        double ratio = Math.Max(1.0, Ratio);
        double knee = Math.Clamp(KneeDb, 0.0, 24.0);

        // Compression curve + shaded attenuation area between 1:1 unity and transfer curve
        using (context.PushClip(plot))
        {
            var curveGeom = new StreamGeometry();
            var regionGeom = new StreamGeometry();

            using (var curveCtx = curveGeom.Open())
            using (var regionCtx = regionGeom.Open())
            {
                for (int i = 0; i <= CurveSamples; i++)
                {
                    double t = (double)i / CurveSamples;
                    double inDb = MinDb + t * (MaxDb - MinDb);
                    double outDb = ComputeOutputDb(inDb, threshold, ratio, knee);
                    double x = InputDbToX(inDb, plot);
                    double y = OutputDbToY(outDb, plot);

                    var pt = new Point(x, y);
                    if (i == 0)
                    {
                        curveCtx.BeginFigure(pt, false);
                        regionCtx.BeginFigure(new Point(plot.X, plot.Bottom), true);
                        regionCtx.LineTo(pt);
                    }
                    else
                    {
                        curveCtx.LineTo(pt);
                        regionCtx.LineTo(pt);
                    }
                }

                // Close back along 1:1 unity diagonal from top-right to bottom-left
                regionCtx.LineTo(new Point(plot.Right, plot.Y));
                curveCtx.EndFigure(false);
                regionCtx.EndFigure(true);
            }

            context.DrawGeometry(CompressionRegionBrush, null, regionGeom);
            context.DrawGeometry(null, TransferCurvePen, curveGeom);
        }

        // Threshold crosshair & marker dot
        double tx = InputDbToX(threshold, plot);
        double ty = OutputDbToY(threshold, plot);
        context.DrawLine(CrosshairPen, new Point(tx, plot.Y), new Point(tx, plot.Bottom));
        context.DrawLine(CrosshairPen, new Point(plot.X, ty), new Point(plot.Right, ty));
        context.DrawEllipse(ThresholdGlowBrush, null, new Point(tx, ty), 8.0, 8.0);
        context.DrawEllipse(ThresholdDotBrush, null, new Point(tx, ty), 3.8, 3.8);

        // Gain Reduction vertical meter bar on the right
        var meterRect = new Rect(plot.Right + meterGap, plot.Y, meterWidth, plot.Height);
        context.DrawRectangle(meterTrackBrush, borderPen, meterRect, 4, 4);

        double grAbs = Math.Clamp(Math.Abs(GainReductionDb), 0.0, MaxMeterGrDb);
        double grRatio = grAbs / MaxMeterGrDb;
        double fillHeight = meterRect.Height * grRatio;
        if (fillHeight > 0.5)
        {
            var fillRect = new Rect(meterRect.X + 1.5, meterRect.Y + 1.5, Math.Max(1.0, meterRect.Width - 3.0), Math.Max(1.0, fillHeight - 3.0));
            context.DrawRectangle(MeterFillBrush, null, fillRect, 3, 3);
        }

        // "GR" label below meter
        string grText = grAbs > 0.05 ? $"-{grAbs:0.0}" : "GR";
        var grFt = new FormattedText(grText, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, LabelTypeface, 9.5, GrTextBrush);
        context.DrawText(grFt, new Point(meterRect.Center.X - grFt.Width * 0.5, meterRect.Bottom + 4));
    }
}
