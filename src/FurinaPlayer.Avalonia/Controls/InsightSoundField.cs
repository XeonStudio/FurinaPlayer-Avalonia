using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using FurinaPlayer.Audio.Dsp;

namespace FurinaPlayer.Avalonia.Controls;

/// <summary>
/// iZotope Insight 2 Pro Sound Field Goniometer / Polar Vectorscope
/// supporting strictly wedge-clipped 512-point Polar Sample (with 2-frame persistence &amp; antiphase highlight),
/// smoothed Polar Level lobe, Lissajous X-Y scope, vertical Correlation Meter (+1 / 0 / -1) and Stereo Balance.
/// </summary>
public class InsightSoundField : Control
{
    public static readonly StyledProperty<string> DisplayModeProperty =
        AvaloniaProperty.Register<InsightSoundField, string>(nameof(DisplayMode), "PolarSample");

    public string DisplayMode
    {
        get => GetValue(DisplayModeProperty);
        set => SetValue(DisplayModeProperty, value);
    }

    private readonly DispatcherTimer _timer;
    private readonly double[] _sectorEnergy = new double[36];
    private readonly Queue<(Point Pt, bool AntiPhase)[]> _trails = new();

    private static readonly IBrush _bgBrush = new SolidColorBrush(Color.FromRgb(14, 18, 26));
    private static readonly IPen _borderPen = new Pen(new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), 1);
    private static readonly IPen _fanPen = new Pen(new SolidColorBrush(Color.FromArgb(48, 148, 163, 184)), 1);
    private static readonly IBrush _labelBrush = new SolidColorBrush(Color.FromArgb(180, 148, 163, 184));
    private static readonly IBrush _corrGreenBrush = new SolidColorBrush(Color.FromRgb(16, 185, 129));
    private static readonly IBrush _corrAntiBrush = new SolidColorBrush(Color.FromRgb(255, 68, 97));
    private static readonly IBrush _sampleDotBrightBrush = new SolidColorBrush(Color.FromArgb(225, 56, 189, 248));
    private static readonly IBrush _sampleDotTrailBrush = new SolidColorBrush(Color.FromArgb(85, 56, 189, 248));
    private static readonly IBrush _antiDotBrush = new SolidColorBrush(Color.FromArgb(220, 255, 68, 97));
    private static readonly IBrush _lobeFillBrush = new SolidColorBrush(Color.FromArgb(82, 52, 211, 153));
    private static readonly IPen _scopePen = new Pen(new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.FromArgb(230, 56, 189, 248), 0.0),
            new GradientStop(Color.FromArgb(230, 52, 211, 153), 1.0)
        }
    }, 1.4);
    private static readonly IBrush _balanceBrush = new SolidColorBrush(Color.FromRgb(56, 189, 248));
    private static readonly Typeface _font = new("Consolas, Segoe UI, sans-serif");

    static InsightSoundField()
    {
        DisplayModeProperty.Changed.AddClassHandler<InsightSoundField>((c, _) => c.InvalidateVisual());
    }

    public InsightSoundField()
    {
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(45) };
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

        double meterW = 24;
        double balStripH = 12;
        double scopeW = w - meterW;
        double scopeH = h - balStripH;

        double cx = scopeW / 2.0;
        double cy = scopeH * 0.88;
        double r = Math.Min(scopeW * 0.44, scopeH * 0.78);
        if (r <= 8) return;

        string mode = DisplayMode ?? "PolarSample";
        bool isLissajous = string.Equals(mode, "Lissajous", StringComparison.OrdinalIgnoreCase);

        if (isLissajous)
        {
            double lissCy = scopeH * 0.50;
            double lissR = Math.Min(scopeW, scopeH) * 0.40;
            context.DrawEllipse(null, _fanPen, new Point(cx, lissCy), lissR, lissR);
            context.DrawEllipse(null, _fanPen, new Point(cx, lissCy), lissR * 0.5, lissR * 0.5);
            context.DrawLine(_fanPen, new Point(cx - lissR * 0.707, lissCy - lissR * 0.707), new Point(cx + lissR * 0.707, lissCy + lissR * 0.707));
            context.DrawLine(_fanPen, new Point(cx - lissR * 0.707, lissCy + lissR * 0.707), new Point(cx + lissR * 0.707, lissCy - lissR * 0.707));
        }
        else
        {
            context.DrawLine(_fanPen, new Point(cx, cy), new Point(cx - r * 0.707, cy - r * 0.707));
            context.DrawLine(_fanPen, new Point(cx, cy), new Point(cx + r * 0.707, cy - r * 0.707));
            context.DrawLine(_fanPen, new Point(cx, cy), new Point(cx, cy - r));

            foreach (double scale in new[] { 1.0, 0.66, 0.33 })
            {
                double sr = r * scale;
                var arcGeom = new StreamGeometry();
                using (var ctx = arcGeom.Open())
                {
                    ctx.BeginFigure(new Point(cx - sr * 0.707, cy - sr * 0.707), false);
                    ctx.ArcTo(new Point(cx + sr * 0.707, cy - sr * 0.707), new Size(sr, sr), 0, false, SweepDirection.Clockwise);
                    ctx.EndFigure(false);
                }
                context.DrawGeometry(null, _fanPen, arcGeom);
            }

            var ftL = new FormattedText("L", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _font, 8.5, _labelBrush);
            var ftR = new FormattedText("R", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _font, 8.5, _labelBrush);
            context.DrawText(ftL, new Point(cx - r * 0.72 - 9, cy - r * 0.72 - 6));
            context.DrawText(ftR, new Point(cx + r * 0.72 + 2, cy - r * 0.72 - 6));
        }

        InsightProSnapshot snap = InsightProAnalyzer.Shared.GetSnapshot();
        float[] vecL = snap.VectorPointsL;
        float[] vecR = snap.VectorPointsR;
        int n = Math.Min(vecL?.Length ?? 0, vecR?.Length ?? 0);

        if (n > 2)
        {
            if (isLissajous)
            {
                double lissCy = scopeH * 0.50;
                double lissR = Math.Min(scopeW, scopeH) * 0.38;
                var clipCircle = new EllipseGeometry(new Rect(cx - lissR, lissCy - lissR, lissR * 2, lissR * 2));
                using (context.PushGeometryClip(clipCircle))
                {
                    var geom = new StreamGeometry();
                    using (var ctx = geom.Open())
                    {
                        int step = Math.Max(1, n / 180);
                        bool started = false;
                        for (int i = 0; i < n; i += step)
                        {
                            double l = vecL![i];
                            double rv = vecR![i];
                            double rawMag = Math.Sqrt(0.5 * (l * l + rv * rv));
                            double compScale = rawMag > 1e-5 ? Math.Pow(Math.Min(1.0, rawMag), 0.62) / rawMag : 0.0;
                            double px = cx + (l - rv) * 0.5 * compScale * lissR * 0.94;
                            double py = lissCy - (l + rv) * 0.5 * compScale * lissR * 0.94;
                            var pt = new Point(px, py);
                            if (!started) { ctx.BeginFigure(pt, false); started = true; }
                            else { ctx.LineTo(pt); }
                        }
                        if (started) ctx.EndFigure(false);
                    }
                    context.DrawGeometry(null, _scopePen, geom);
                }
            }
            else
            {
                // Exact ±45° Polar Wedge clip geometry: guarantees zero points escape outside the fan
                var fanClip = new StreamGeometry();
                using (var fctx = fanClip.Open())
                {
                    fctx.BeginFigure(new Point(cx, cy), true);
                    fctx.LineTo(new Point(cx - r * 0.7071, cy - r * 0.7071));
                    fctx.ArcTo(new Point(cx + r * 0.7071, cy - r * 0.7071), new Size(r, r), 0, false, SweepDirection.Clockwise);
                    fctx.LineTo(new Point(cx, cy));
                    fctx.EndFigure(true);
                }

                using (context.PushGeometryClip(fanClip))
                {
                    if (string.Equals(mode, "PolarLevel", StringComparison.OrdinalIgnoreCase))
                    {
                        for (int s = 0; s < _sectorEnergy.Length; s++)
                        {
                            _sectorEnergy[s] *= 0.80;
                        }

                        for (int i = 0; i < n; i++)
                        {
                            double l = vecL![i];
                            double rv = vecR![i];
                            double mid = (l + rv) * 0.5;
                            double side = (l - rv) * 0.5;
                            double mag = Math.Pow(Math.Clamp(Math.Sqrt(0.5 * (l * l + rv * rv)), 0.0, 1.0), 0.58);
                            double theta = Math.Clamp(Math.Atan2(side, Math.Abs(mid) + 1e-5), -Math.PI / 4.0, Math.PI / 4.0);
                            int sector = Math.Clamp((int)(((theta + Math.PI / 4.0) / (Math.PI / 2.0)) * (_sectorEnergy.Length - 1)), 0, _sectorEnergy.Length - 1);
                            if (mag > _sectorEnergy[sector]) _sectorEnergy[sector] = mag;
                        }

                        var lobeGeom = new StreamGeometry();
                        using (var ctx = lobeGeom.Open())
                        {
                            ctx.BeginFigure(new Point(cx, cy), true);
                            for (int s = 0; s < _sectorEnergy.Length; s++)
                            {
                                double theta = -Math.PI / 4.0 + (double)s / (_sectorEnergy.Length - 1) * (Math.PI / 2.0);
                                double sr = Math.Clamp(_sectorEnergy[s] * (r * 0.96), 2.0, r * 0.97);
                                ctx.LineTo(new Point(cx + sr * Math.Sin(theta), cy - sr * Math.Cos(theta)));
                            }
                            ctx.LineTo(new Point(cx, cy));
                            ctx.EndFigure(true);
                        }
                        context.DrawGeometry(_lobeFillBrush, _scopePen, lobeGeom);
                    }
                    else
                    {
                        // Polar Sample: perceptual polar projection strictly within ±45° fan + 2-frame persistence
                        int step = Math.Max(1, n / 160);
                        var framePts = new List<(Point Pt, bool AntiPhase)>(n / step + 1);

                        for (int i = 0; i < n; i += step)
                        {
                            double l = vecL![i];
                            double rv = vecR![i];
                            double mid = (l + rv) * 0.5;
                            double side = (l - rv) * 0.5;
                            bool antiPhase = Math.Abs(side) > Math.Abs(mid) * 1.15;

                            double rawMag = Math.Clamp(Math.Sqrt(0.5 * (l * l + rv * rv)), 0.0, 1.0);
                            double magR = Math.Pow(rawMag, 0.58) * (r * 0.95);
                            double theta = Math.Clamp(Math.Atan2(side, Math.Abs(mid) + 1e-5), -Math.PI / 4.0, Math.PI / 4.0);

                            double px = cx + magR * Math.Sin(theta);
                            double py = cy - magR * Math.Cos(theta);
                            framePts.Add((new Point(px, py), antiPhase));
                        }

                        // Render stale trail frames softly first
                        foreach (var oldFrame in _trails)
                        {
                            foreach (var (pt, _) in oldFrame)
                            {
                                context.DrawEllipse(_sampleDotTrailBrush, null, pt, 1.1, 1.1);
                            }
                        }

                        // Enqueue current frame (keep 2 trailing frames)
                        _trails.Enqueue(framePts.ToArray());
                        while (_trails.Count > 2) _trails.Dequeue();

                        // Render current crisp dots
                        foreach (var (pt, antiPhase) in framePts)
                        {
                            context.DrawEllipse(antiPhase ? _antiDotBrush : _sampleDotBrightBrush, null, pt, 1.35, 1.35);
                        }
                    }
                }
            }
        }
        else
        {
            _trails.Clear();
            context.DrawEllipse(_corrGreenBrush, null, new Point(cx, isLissajous ? scopeH * 0.50 : cy), 2.8, 2.8);
        }

        // Vertical Correlation Meter (+1 / 0 / -1)
        double barX = w - 12;
        double barTop = 8;
        double barH = Math.Max(20, scopeH - 12);
        double barMidY = barTop + barH / 2.0;

        context.DrawRectangle(new SolidColorBrush(Color.FromArgb(40, 148, 163, 184)), null, new Rect(barX, barTop, 4, barH), 2, 2);
        double corrNorm = Math.Clamp(snap.StereoCorrelation, -1f, 1f);
        double markerY = barMidY - corrNorm * (barH * 0.45);
        IBrush corrBrush = corrNorm >= 0 ? _corrGreenBrush : _corrAntiBrush;
        context.DrawRectangle(corrBrush, null, new Rect(barX - 1, Math.Min(barMidY, markerY), 6, Math.Max(3, Math.Abs(markerY - barMidY))), 2, 2);

        context.DrawText(new FormattedText("+1", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _font, 8, _labelBrush), new Point(barX - 14, barTop - 2));
        context.DrawText(new FormattedText("-1", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _font, 8, _labelBrush), new Point(barX - 14, barTop + barH - 9));

        // Bottom Stereo Balance strip (L — C — R)
        double balY = h - 7;
        double balLeft = 18;
        double balW = Math.Max(20, scopeW - 36);
        double balMid = balLeft + balW / 2.0;
        context.DrawRectangle(new SolidColorBrush(Color.FromArgb(35, 148, 163, 184)), null, new Rect(balLeft, balY, balW, 3), 1.5, 1.5);
        double balDotX = balMid + Math.Clamp(snap.StereoBalance, -1f, 1f) * (balW * 0.46);
        context.DrawEllipse(_balanceBrush, null, new Point(balDotX, balY + 1.5), 3.0, 3.0);
    }
}
