using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using FurinaPlayer.Audio.Dsp;
using FurinaPlayer.Avalonia.Services;

namespace FurinaPlayer.Avalonia.Controls;

/// <summary>
/// High-performance 30fps live FFT spectrum analyzer connected to LockFreeAudioVisualBuffer.
/// Renders log-spaced frequency bars with smooth attack/decay and peak-hold caps with zero per-tick allocations.
/// </summary>
public class LiveSpectrumControl : Control
{
    public static readonly StyledProperty<int> BarCountProperty =
        AvaloniaProperty.Register<LiveSpectrumControl, int>(nameof(BarCount), 32);

    private const int FftBinCount = 512;
    private const int PeakHoldFrames = 14;

    private static readonly IBrush DarkBgBrush = new SolidColorBrush(Color.FromArgb(220, 10, 15, 25));
    private static readonly IPen DarkBorderPen = new Pen(new SolidColorBrush(Color.FromArgb(45, 255, 255, 255)), 1.0);
    private static readonly IPen DarkGridPen = new Pen(new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)), 1.0);
    private static readonly IBrush DarkBarTrackBrush = new SolidColorBrush(Color.FromArgb(35, 148, 163, 184));

    private static readonly IBrush LightBgBrush = new SolidColorBrush(Color.FromArgb(230, 255, 255, 255));
    private static readonly IPen LightBorderPen = new Pen(new SolidColorBrush(Color.FromArgb(140, 203, 213, 225)), 1.0);
    private static readonly IPen LightGridPen = new Pen(new SolidColorBrush(Color.FromArgb(45, 100, 116, 139)), 1.0);
    private static readonly IBrush LightBarTrackBrush = new SolidColorBrush(Color.FromArgb(45, 148, 163, 184));

    private static readonly IBrush BarFillBrush = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.FromArgb(235, 37, 99, 235), 0.0),
            new GradientStop(Color.FromArgb(245, 56, 189, 248), 0.55),
            new GradientStop(Color.FromArgb(255, 52, 211, 153), 0.85),
            new GradientStop(Color.FromArgb(255, 250, 204, 21), 1.0)
        }
    };

    private static readonly IBrush PeakCapBrush = new SolidColorBrush(Color.FromArgb(245, 224, 242, 254));

    private readonly DispatcherTimer _timer;
    private readonly float[] _fftBins = new float[FftBinCount];
    private float[] _barValues = new float[32];
    private float[] _peakValues = new float[32];
    private int[] _peakHoldCounters = new int[32];

    static LiveSpectrumControl()
    {
        AffectsRender<LiveSpectrumControl>(BarCountProperty);
    }

    public LiveSpectrumControl()
    {
        _timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(33)
        };
        _timer.Tick += OnTimerTick;
    }

    public int BarCount
    {
        get => GetValue(BarCountProperty);
        set => SetValue(BarCountProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (!_timer.IsEnabled)
        {
            _timer.Start();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_timer.IsEnabled)
        {
            _timer.Stop();
        }
    }

    private void EnsureBarBuffers(int count)
    {
        if (_barValues.Length == count) return;

        _barValues = new float[count];
        _peakValues = new float[count];
        _peakHoldCounters = new int[count];
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        int count = Math.Clamp(BarCount, 4, 128);
        EnsureBarBuffers(count);

        LockFreeAudioVisualBuffer.Instance.ComputeSpectrum(_fftBins);

        const double minBin = 1.0;
        const double maxBin = 440.0; // ~20 kHz at 44.1/48 kHz (1024-pt FFT)
        double logRatio = Math.Log(maxBin / minBin);

        for (int b = 0; b < count; b++)
        {
            double t0 = (double)b / count;
            double t1 = (double)(b + 1) / count;

            int binStart = Math.Clamp((int)Math.Floor(minBin * Math.Exp(t0 * logRatio)), 1, FftBinCount - 1);
            int binEnd = Math.Clamp((int)Math.Ceiling(minBin * Math.Exp(t1 * logRatio)), binStart, FftBinCount - 1);

            float peakMag = 0f;
            for (int k = binStart; k <= binEnd; k++)
            {
                float mag = _fftBins[k];
                if (mag > peakMag) peakMag = mag;
            }

            float current = _barValues[b];
            if (peakMag > current)
            {
                current = current * 0.30f + peakMag * 0.70f;
            }
            else
            {
                current = Math.Max(0f, current * 0.86f - 0.004f);
            }
            _barValues[b] = current;

            if (current >= _peakValues[b])
            {
                _peakValues[b] = current;
                _peakHoldCounters[b] = PeakHoldFrames;
            }
            else if (_peakHoldCounters[b] > 0)
            {
                _peakHoldCounters[b]--;
            }
            else
            {
                _peakValues[b] = Math.Max(0f, _peakValues[b] - 0.016f);
            }
        }

        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        double w = Bounds.Width;
        double h = Bounds.Height;
        if (w <= 16 || h <= 16) return;

        bool isLight = ThemeService.IsLightTheme;
        IBrush bgBrush = isLight ? LightBgBrush : DarkBgBrush;
        IPen borderPen = isLight ? LightBorderPen : DarkBorderPen;
        IPen gridPen = isLight ? LightGridPen : DarkGridPen;
        IBrush trackBrush = isLight ? LightBarTrackBrush : DarkBarTrackBrush;

        context.DrawRectangle(bgBrush, borderPen, new Rect(0, 0, w, h), 8, 8);

        const double padX = 10.0;
        const double padY = 10.0;
        double plotW = w - padX * 2.0;
        double plotH = h - padY * 2.0;
        if (plotW <= 8 || plotH <= 8) return;

        // Horizontal reference lines (25%, 50%, 75%)
        context.DrawLine(gridPen, new Point(padX, padY + plotH * 0.25), new Point(padX + plotW, padY + plotH * 0.25));
        context.DrawLine(gridPen, new Point(padX, padY + plotH * 0.50), new Point(padX + plotW, padY + plotH * 0.50));
        context.DrawLine(gridPen, new Point(padX, padY + plotH * 0.75), new Point(padX + plotW, padY + plotH * 0.75));

        int count = Math.Clamp(BarCount, 4, 128);
        EnsureBarBuffers(count);

        double slotW = plotW / count;
        double gap = Math.Clamp(slotW * 0.24, 1.5, 4.0);
        double barW = Math.Max(1.5, slotW - gap);
        double cornerRadius = Math.Min(2.5, barW * 0.35);

        for (int b = 0; b < count; b++)
        {
            double x = padX + b * slotW + gap * 0.5;

            // Subtle empty bar slot background
            context.DrawRectangle(trackBrush, null, new Rect(x, padY, barW, plotH), cornerRadius, cornerRadius);

            float val = Math.Clamp(_barValues[b], 0f, 1f);
            if (val > 0.004f)
            {
                double barH = Math.Max(2.0, val * plotH);
                double y = padY + plotH - barH;
                context.DrawRectangle(BarFillBrush, null, new Rect(x, y, barW, barH), cornerRadius, cornerRadius);
            }

            float peak = Math.Clamp(_peakValues[b], 0f, 1f);
            if (peak > 0.01f)
            {
                double capY = Math.Clamp(padY + plotH - peak * plotH - 2.0, padY, padY + plotH - 2.0);
                context.DrawRectangle(PeakCapBrush, null, new Rect(x, capY, barW, 2.0), 1.0, 1.0);
            }
        }
    }
}
