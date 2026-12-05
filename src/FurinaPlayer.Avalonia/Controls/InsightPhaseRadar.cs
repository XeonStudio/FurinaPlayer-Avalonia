using System;
using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using FurinaPlayer.Audio.Dsp;

namespace FurinaPlayer.Avalonia.Controls;

/// <summary>
/// iZotope Insight 2 Pro 128-Slot Rotating Loudness Radar Contour (响度雷达 · 实时 RMS).
/// Revolves once every 12 seconds, plotting Short-Term / Momentary LUFS contour relative to target.
/// </summary>
public class InsightPhaseRadar : Control
{
    private const int Slots = 128;
    private const double TurnPeriodMs = 12000.0;

    private readonly float[] _slots = new float[Slots];
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly DispatcherTimer _timer;
    private int _lastSlot = -1;

    private static readonly IBrush _bgBrush = new SolidColorBrush(Color.FromRgb(14, 18, 26));
    private static readonly IPen _borderPen = new Pen(new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), 1);
    private static readonly IPen _circlePen = new Pen(new SolidColorBrush(Color.FromArgb(48, 148, 163, 184)), 1);
    private static readonly IPen _targetRingPen = new Pen(new SolidColorBrush(Color.FromArgb(125, 245, 158, 11)), 1, DashStyle.Dash);
    private static readonly IPen _axisPen = new Pen(new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)), 1);
    private static readonly IPen _sweepPen = new Pen(new SolidColorBrush(Color.FromArgb(165, 56, 189, 248)), 1.4);
    private static readonly IBrush _contourFillBrush = new SolidColorBrush(Color.FromArgb(64, 56, 189, 248));
    private static readonly IBrush _contourOverFillBrush = new SolidColorBrush(Color.FromArgb(72, 255, 68, 97));
    private static readonly IPen _contourStrokePen = new Pen(new SolidColorBrush(Color.FromRgb(56, 189, 248)), 1.5);
    private static readonly IPen _contourOverStrokePen = new Pen(new SolidColorBrush(Color.FromRgb(255, 68, 97)), 1.5);
    private static readonly IBrush _labelBrush = new SolidColorBrush(Color.FromArgb(175, 148, 163, 184));
    private static readonly IBrush _readoutBrush = new SolidColorBrush(Color.FromRgb(56, 189, 248));
    private static readonly IBrush _overReadoutBrush = new SolidColorBrush(Color.FromRgb(255, 68, 97));
    private static readonly IBrush _dotBrush = new SolidColorBrush(Color.FromRgb(56, 189, 248));
    private static readonly Typeface _font = new("Consolas, Segoe UI, sans-serif");

    public InsightPhaseRadar()
    {
        Array.Fill(_slots, -70f);
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _timer.Tick += (_, _) =>
        {
            SampleRadarSlot();
            InvalidateVisual();
        };
        _timer.Start();
    }

    private void SampleRadarSlot()
    {
        InsightProSnapshot snap = InsightProAnalyzer.Shared.GetSnapshot();
        float lufs = snap.MomentaryLufs > -69.5f ? snap.MomentaryLufs : -70f;

        double phase = (_clock.Elapsed.TotalMilliseconds % TurnPeriodMs) / TurnPeriodMs;
        int curSlot = Math.Clamp((int)(phase * Slots), 0, Slots - 1);

        if (_lastSlot >= 0 && curSlot != _lastSlot)
        {
            int step = _lastSlot;
            while (step != curSlot)
            {
                step = (step + 1) % Slots;
                _slots[step] = lufs;
            }
        }
        else
        {
            _slots[curSlot] = lufs;
        }
        _lastSlot = curSlot;

        // Gentle phosphor fade on quiet/stale slots
        for (int i = 0; i < Slots; i++)
        {
            if (i != curSlot && _slots[i] > -70f && snap.MomentaryLufs <= -69.5f)
            {
                _slots[i] = Math.Max(-70f, _slots[i] - 0.5f);
            }
        }
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        double w = Bounds.Width;
        double h = Bounds.Height;
        if (w <= 24 || h <= 24) return;

        context.DrawRectangle(_bgBrush, _borderPen, new Rect(0, 0, w, h), 6, 6);

        double cx = w / 2.0;
        double cy = (h - 14) / 2.0;
        double maxR = Math.Min(cx, cy) - 8;
        if (maxR <= 6) return;

        InsightProSnapshot snap = InsightProAnalyzer.Shared.GetSnapshot();

        // Concentric LUFS rings: 0, -20, -40, -60 dB
        double[] dbs = { 0, -20, -40, -60 };
        string[] labels = { "0dB", "-20", "-40", "-60" };
        for (int i = 0; i < dbs.Length; i++)
        {
            double frac = Math.Clamp((dbs[i] + 60.0) / 60.0, 0.16, 1.0);
            double sr = maxR * frac;
            context.DrawEllipse(null, _circlePen, new Point(cx, cy), sr, sr);
            var ft = new FormattedText(labels[i], CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _font, 8, _labelBrush);
            context.DrawText(ft, new Point(cx + 2, cy - sr - 2));
        }

        // Dashed Target LUFS ring
        double targetFrac = Math.Clamp((snap.TargetLufs + 60.0) / 60.0, 0.16, 0.96);
        context.DrawEllipse(null, _targetRingPen, new Point(cx, cy), maxR * targetFrac, maxR * targetFrac);

        // 8 radial spokes
        for (int k = 0; k < 4; k++)
        {
            double a = k * (Math.PI / 4.0);
            context.DrawLine(_axisPen,
                new Point(cx - maxR * Math.Cos(a), cy - maxR * Math.Sin(a)),
                new Point(cx + maxR * Math.Cos(a), cy + maxR * Math.Sin(a)));
        }

        // Closed 128-slot radar contour polygon
        var contour = new StreamGeometry();
        bool hasContour = false;
        for (int i = 0; i < Slots; i++)
        {
            if (_slots[i] > -69f)
            {
                hasContour = true;
                break;
            }
        }

        if (hasContour)
        {
            using var gctx = contour.Open();
            for (int i = 0; i < Slots; i++)
            {
                double norm = Math.Clamp((_slots[i] + 60.0) / 60.0, 0.04, 1.0);
                double sr = maxR * norm;
                double ang = (double)i / Slots * (Math.PI * 2.0) - Math.PI / 2.0;
                var pt = new Point(cx + sr * Math.Cos(ang), cy + sr * Math.Sin(ang));
                if (i == 0) gctx.BeginFigure(pt, true);
                else gctx.LineTo(pt);
            }
            gctx.EndFigure(true);

            bool over = snap.MomentaryExceedsTarget;
            context.DrawGeometry(over ? _contourOverFillBrush : _contourFillBrush, over ? _contourOverStrokePen : _contourStrokePen, contour);
        }

        // Sweeping radar hand & current head dot
        double sweepPhase = (_clock.Elapsed.TotalMilliseconds % TurnPeriodMs) / TurnPeriodMs;
        double sweepAngle = sweepPhase * (Math.PI * 2.0) - Math.PI / 2.0;
        context.DrawLine(_sweepPen, new Point(cx, cy), new Point(cx + maxR * Math.Cos(sweepAngle), cy + maxR * Math.Sin(sweepAngle)));

        double curNorm = snap.MomentaryLufs > -69f ? Math.Clamp((snap.MomentaryLufs + 60.0) / 60.0, 0.06, 0.96) : 0.08;
        context.DrawEllipse(_dotBrush, null, new Point(cx + maxR * curNorm * Math.Cos(sweepAngle), cy + maxR * curNorm * Math.Sin(sweepAngle)), 3.2, 3.2);

        // Bottom cyan/crimson LUFS readout
        float displayLufs = snap.MomentaryLufs > -69.5f ? snap.MomentaryLufs : -70.0f;
        string text = snap.MomentaryLufs > -69.5f ? $"{displayLufs:0.0} LUFS" : "-70.0 LUFS";
        var readout = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _font, 9.5, snap.MomentaryExceedsTarget ? _overReadoutBrush : _readoutBrush);
        context.DrawText(readout, new Point(cx - readout.Width / 2.0, h - 14));
    }
}
