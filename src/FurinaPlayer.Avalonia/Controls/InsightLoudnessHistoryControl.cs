using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using FurinaPlayer.Audio.Dsp;

namespace FurinaPlayer.Avalonia.Controls;

/// <summary>
/// iZotope Insight 2 Pro Loudness History Graph (响度与历史分布).
/// Plots real 240-point Short-Term LUFS + Integrated LUFS + Target Loudness band &amp; overflow threshold.
/// </summary>
public class InsightLoudnessHistoryControl : Control
{
    public static readonly StyledProperty<double> TargetLufsProperty =
        AvaloniaProperty.Register<InsightLoudnessHistoryControl, double>(nameof(TargetLufs), -14.0);

    public double TargetLufs
    {
        get => GetValue(TargetLufsProperty);
        set => SetValue(TargetLufsProperty, value);
    }

    private readonly DispatcherTimer _timer;

    private static readonly IBrush _bgBrush = new SolidColorBrush(Color.FromRgb(14, 18, 26));
    private static readonly IPen _borderPen = new Pen(new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), 1);
    private static readonly IPen _gridPen = new Pen(new SolidColorBrush(Color.FromArgb(26, 148, 163, 184)), 1);
    private static readonly IPen _targetPen = new Pen(new SolidColorBrush(Color.FromArgb(165, 245, 158, 11)), 1, DashStyle.Dash);
    private static readonly IBrush _targetZoneBrush = new SolidColorBrush(Color.FromArgb(18, 245, 158, 11));
    private static readonly IPen _shortTermPen = new Pen(new SolidColorBrush(Color.FromRgb(56, 189, 248)), 1.5);
    private static readonly IPen _integratedPen = new Pen(new SolidColorBrush(Color.FromRgb(52, 211, 153)), 1.4);
    private static readonly IBrush _fillBrush = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.FromArgb(90, 56, 189, 248), 0.0),
            new GradientStop(Color.FromArgb(8, 56, 189, 248), 1.0)
        }
    };
    private static readonly IBrush _labelBrush = new SolidColorBrush(Color.FromArgb(170, 148, 163, 184));
    private static readonly IBrush _stLegendBrush = new SolidColorBrush(Color.FromRgb(56, 189, 248));
    private static readonly IBrush _intLegendBrush = new SolidColorBrush(Color.FromRgb(52, 211, 153));
    private static readonly IBrush _tgtLegendBrush = new SolidColorBrush(Color.FromRgb(245, 158, 11));
    private static readonly Typeface _font = new("Consolas, Segoe UI, sans-serif");

    static InsightLoudnessHistoryControl()
    {
        TargetLufsProperty.Changed.AddClassHandler<InsightLoudnessHistoryControl>((c, _) => c.InvalidateVisual());
    }

    public InsightLoudnessHistoryControl()
    {
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _timer.Tick += (_, _) => InvalidateVisual();
        _timer.Start();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        double w = Bounds.Width;
        double h = Bounds.Height;
        if (w <= 30 || h <= 24) return;

        context.DrawRectangle(_bgBrush, _borderPen, new Rect(0, 0, w, h), 6, 6);

        double leftPad = 28;
        double rightPad = 8;
        double topPad = 14;
        double bottomPad = 6;
        double plotW = Math.Max(10, w - leftPad - rightPad);
        double plotH = Math.Max(10, h - topPad - bottomPad);

        double MapDbY(double db)
        {
            double norm = Math.Clamp((db - (-48.0)) / 48.0, 0.0, 1.0);
            return topPad + (1.0 - norm) * plotH;
        }

        // Horizontal LUFS grid: 0, -12, -24, -36, -48
        foreach (int db in new[] { 0, -12, -24, -36, -48 })
        {
            double y = MapDbY(db);
            context.DrawLine(_gridPen, new Point(leftPad, y), new Point(w - rightPad, y));
            var ft = new FormattedText(db.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _font, 8.5, _labelBrush);
            context.DrawText(ft, new Point(4, y - 5));
        }

        InsightProSnapshot snap = InsightProAnalyzer.Shared.GetSnapshot();
        double target = Math.Clamp(TargetLufs != 0 ? TargetLufs : snap.TargetLufs, -48.0, 0.0);
        double targetY = MapDbY(target);
        double zoneTopY = MapDbY(Math.Min(0.0, target + 1.0));
        double zoneBotY = MapDbY(Math.Max(-48.0, target - 1.0));

        context.DrawRectangle(_targetZoneBrush, null, new Rect(leftPad, zoneTopY, plotW, Math.Max(2, zoneBotY - zoneTopY)));
        context.DrawLine(_targetPen, new Point(leftPad, targetY), new Point(w - rightPad, targetY));

        // Top-right micro-legend: ST · INT · TGT
        var lgSt = new FormattedText("ST", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _font, 8.5, _stLegendBrush);
        var lgInt = new FormattedText("INT", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _font, 8.5, _intLegendBrush);
        var lgTgt = new FormattedText($"TGT {target:0}", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _font, 8.5, _tgtLegendBrush);
        context.DrawText(lgTgt, new Point(w - rightPad - lgTgt.Width, 2));
        context.DrawText(lgInt, new Point(w - rightPad - lgTgt.Width - lgInt.Width - 8, 2));
        context.DrawText(lgSt, new Point(w - rightPad - lgTgt.Width - lgInt.Width - lgSt.Width - 16, 2));

        InsightHistoryPoint[] samples = snap.HistorySamples;
        if (samples == null || samples.Length < 2)
        {
            // Subtle baseline at -48 LUFS when idle
            double idleY = MapDbY(-48.0);
            context.DrawLine(_shortTermPen, new Point(leftPad, idleY), new Point(w - rightPad, idleY));
            return;
        }

        int n = samples.Length;
        double dx = plotW / Math.Max(1, n - 1);

        var stGeom = new StreamGeometry();
        var intGeom = new StreamGeometry();
        var fillGeom = new StreamGeometry();

        using (var stCtx = stGeom.Open())
        using (var intCtx = intGeom.Open())
        using (var fCtx = fillGeom.Open())
        {
            for (int i = 0; i < n; i++)
            {
                double x = leftPad + i * dx;
                double ySt = MapDbY(Math.Clamp(samples[i].ShortTermLufs, -48f, 0f));
                double yInt = MapDbY(Math.Clamp(samples[i].IntegratedLufs, -48f, 0f));

                if (i == 0)
                {
                    stCtx.BeginFigure(new Point(x, ySt), false);
                    intCtx.BeginFigure(new Point(x, yInt), false);
                    fCtx.BeginFigure(new Point(x, topPad + plotH), true);
                    fCtx.LineTo(new Point(x, ySt));
                }
                else
                {
                    stCtx.LineTo(new Point(x, ySt));
                    intCtx.LineTo(new Point(x, yInt));
                    fCtx.LineTo(new Point(x, ySt));
                }
            }
            fCtx.LineTo(new Point(leftPad + (n - 1) * dx, topPad + plotH));
            stCtx.EndFigure(false);
            intCtx.EndFigure(false);
            fCtx.EndFigure(true);
        }

        context.DrawGeometry(_fillBrush, null, fillGeom);
        context.DrawGeometry(null, _shortTermPen, stGeom);
        context.DrawGeometry(null, _integratedPen, intGeom);
    }
}
