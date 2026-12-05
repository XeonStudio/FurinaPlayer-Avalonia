using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using FurinaPlayer.Audio.Renderers;

namespace FurinaPlayer.Avalonia.Controls;

/// <summary>
/// Studio dual-channel L/R Peak + RMS interactive waveform canvas matching WinUI 3 Audio Editor Workbench.
/// Supports left-drag A-B range selection, double-click reset, and honest empty grid when no audio is loaded.
/// </summary>
public sealed class EditorWaveformCanvas : Control
{
    public static readonly StyledProperty<IReadOnlyList<WaveformRenderer.PeakPair>?> LeftPeaksProperty =
        AvaloniaProperty.Register<EditorWaveformCanvas, IReadOnlyList<WaveformRenderer.PeakPair>?>(nameof(LeftPeaks));

    public static readonly StyledProperty<IReadOnlyList<WaveformRenderer.PeakPair>?> RightPeaksProperty =
        AvaloniaProperty.Register<EditorWaveformCanvas, IReadOnlyList<WaveformRenderer.PeakPair>?>(nameof(RightPeaks));

    public static readonly StyledProperty<IReadOnlyList<float>?> LeftRmsProperty =
        AvaloniaProperty.Register<EditorWaveformCanvas, IReadOnlyList<float>?>(nameof(LeftRms));

    public static readonly StyledProperty<IReadOnlyList<float>?> RightRmsProperty =
        AvaloniaProperty.Register<EditorWaveformCanvas, IReadOnlyList<float>?>(nameof(RightRms));

    public static readonly StyledProperty<double> DurationSecondsProperty =
        AvaloniaProperty.Register<EditorWaveformCanvas, double>(nameof(DurationSeconds), 0.0);

    public static readonly StyledProperty<double> SelectionStartSecondsProperty =
        AvaloniaProperty.Register<EditorWaveformCanvas, double>(nameof(SelectionStartSeconds), 0.0);

    public static readonly StyledProperty<double> SelectionEndSecondsProperty =
        AvaloniaProperty.Register<EditorWaveformCanvas, double>(nameof(SelectionEndSeconds), 0.0);

    public static readonly StyledProperty<double> PlayheadRatioProperty =
        AvaloniaProperty.Register<EditorWaveformCanvas, double>(nameof(PlayheadRatio), 0.0);

    public static readonly StyledProperty<bool> HasAudioProperty =
        AvaloniaProperty.Register<EditorWaveformCanvas, bool>(nameof(HasAudio), false);

    public IReadOnlyList<WaveformRenderer.PeakPair>? LeftPeaks
    {
        get => GetValue(LeftPeaksProperty);
        set => SetValue(LeftPeaksProperty, value);
    }

    public IReadOnlyList<WaveformRenderer.PeakPair>? RightPeaks
    {
        get => GetValue(RightPeaksProperty);
        set => SetValue(RightPeaksProperty, value);
    }

    public IReadOnlyList<float>? LeftRms
    {
        get => GetValue(LeftRmsProperty);
        set => SetValue(LeftRmsProperty, value);
    }

    public IReadOnlyList<float>? RightRms
    {
        get => GetValue(RightRmsProperty);
        set => SetValue(RightRmsProperty, value);
    }

    public double DurationSeconds
    {
        get => GetValue(DurationSecondsProperty);
        set => SetValue(DurationSecondsProperty, value);
    }

    public double SelectionStartSeconds
    {
        get => GetValue(SelectionStartSecondsProperty);
        set => SetValue(SelectionStartSecondsProperty, value);
    }

    public double SelectionEndSeconds
    {
        get => GetValue(SelectionEndSecondsProperty);
        set => SetValue(SelectionEndSecondsProperty, value);
    }

    public double PlayheadRatio
    {
        get => GetValue(PlayheadRatioProperty);
        set => SetValue(PlayheadRatioProperty, value);
    }

    public bool HasAudio
    {
        get => GetValue(HasAudioProperty);
        set => SetValue(HasAudioProperty, value);
    }

    public event Action<double, double>? SelectionChanged;
    public event Action? SelectionCleared;

    private bool _isDragging;
    private double _dragAnchorSec;

    private static readonly IBrush _bgBrush = new SolidColorBrush(Color.FromRgb(12, 34, 42));
    private static readonly IPen _borderPen = new Pen(new SolidColorBrush(Color.FromArgb(140, 56, 86, 102)), 1.0);
    private static readonly IPen _dividerPen = new Pen(new SolidColorBrush(Color.FromArgb(130, 56, 102, 118)), 1.0);
    private static readonly IPen _graticuleMajorPen = new Pen(new SolidColorBrush(Color.FromArgb(100, 32, 122, 92)), 1.0);
    private static readonly IPen _graticuleMinorPen = new Pen(new SolidColorBrush(Color.FromArgb(60, 24, 92, 70)), 1.0);
    private static readonly IPen _zeroPen = new Pen(new SolidColorBrush(Color.FromArgb(130, 42, 148, 106)), 1.0);
    private static readonly IPen _tickPen = new Pen(new SolidColorBrush(Color.FromArgb(110, 203, 213, 225)), 1.0);
    private static readonly IBrush _peakBrush = new SolidColorBrush(Color.FromRgb(42, 184, 232));
    private static readonly IBrush _rmsBrush = new SolidColorBrush(Color.FromArgb(185, 19, 104, 145));
    private static readonly IBrush _selectionFill = new SolidColorBrush(Color.FromArgb(46, 56, 189, 248));
    private static readonly IPen _selectionEdgePen = new Pen(new SolidColorBrush(Color.FromRgb(56, 189, 248)), 1.5);
    private static readonly IPen _playheadPen = new Pen(new SolidColorBrush(Color.FromArgb(225, 248, 250, 252)), 1.2);
    private static readonly IBrush _captionBrush = new SolidColorBrush(Color.FromArgb(180, 203, 213, 225));
    private static readonly IBrush _emptyBrush = new SolidColorBrush(Color.FromArgb(145, 148, 163, 184));
    private static readonly Typeface _mono = new("Consolas, Segoe UI, sans-serif");

    static EditorWaveformCanvas()
    {
        LeftPeaksProperty.Changed.AddClassHandler<EditorWaveformCanvas>((c, _) => c.InvalidateVisual());
        RightPeaksProperty.Changed.AddClassHandler<EditorWaveformCanvas>((c, _) => c.InvalidateVisual());
        LeftRmsProperty.Changed.AddClassHandler<EditorWaveformCanvas>((c, _) => c.InvalidateVisual());
        RightRmsProperty.Changed.AddClassHandler<EditorWaveformCanvas>((c, _) => c.InvalidateVisual());
        DurationSecondsProperty.Changed.AddClassHandler<EditorWaveformCanvas>((c, _) => c.InvalidateVisual());
        SelectionStartSecondsProperty.Changed.AddClassHandler<EditorWaveformCanvas>((c, _) => c.InvalidateVisual());
        SelectionEndSecondsProperty.Changed.AddClassHandler<EditorWaveformCanvas>((c, _) => c.InvalidateVisual());
        PlayheadRatioProperty.Changed.AddClassHandler<EditorWaveformCanvas>((c, _) => c.InvalidateVisual());
        HasAudioProperty.Changed.AddClassHandler<EditorWaveformCanvas>((c, _) => c.InvalidateVisual());
    }

    public EditorWaveformCanvas()
    {
        ClipToBounds = true;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!HasAudio || DurationSeconds <= 0.01) return;

        if (e.ClickCount >= 2)
        {
            _isDragging = false;
            SelectionCleared?.Invoke();
            e.Handled = true;
            return;
        }

        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _isDragging = true;
            _dragAnchorSec = XToSeconds(e.GetPosition(this).X);
            e.Handled = true;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_isDragging || !HasAudio || DurationSeconds <= 0.01) return;

        double curSec = XToSeconds(e.GetPosition(this).X);
        double start = Math.Min(_dragAnchorSec, curSec);
        double end = Math.Max(_dragAnchorSec, curSec);
        if (end - start >= 0.05)
        {
            SelectionChanged?.Invoke(start, end);
        }
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_isDragging)
        {
            _isDragging = false;
            double curSec = XToSeconds(e.GetPosition(this).X);
            double start = Math.Min(_dragAnchorSec, curSec);
            double end = Math.Max(_dragAnchorSec, curSec);
            if (end - start < 0.05)
            {
                SelectionChanged?.Invoke(Math.Max(0.0, curSec), DurationSeconds);
            }
        }
    }

    private double XToSeconds(double x)
    {
        double w = Math.Max(1.0, Bounds.Width);
        double frac = Math.Clamp(x / w, 0.0, 1.0);
        return frac * Math.Max(0.0, DurationSeconds);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        double w = Bounds.Width;
        double h = Bounds.Height;
        if (w <= 20 || h <= 20) return;

        var rect = new Rect(0, 0, w, h);
        context.DrawRectangle(_bgBrush, _borderPen, rect, 6, 6);

        double laneH = h / 2.0;
        int[] gridDbs = { -3, -6, -12, -24 };

        for (int ch = 0; ch < 2; ch++)
        {
            double laneTop = ch * laneH;
            double mid = laneTop + laneH / 2.0;
            double maxAmp = Math.Max(6.0, laneH / 2.0 - 4.0);

            foreach (int db in gridDbs)
            {
                double ratio = Math.Pow(10.0, db / 20.0);
                double yTop = mid - ratio * maxAmp;
                double yBot = mid + ratio * maxAmp;
                IPen pen = (db == -6 || db == -12) ? _graticuleMajorPen : _graticuleMinorPen;

                context.DrawLine(pen, new Point(0, yTop), new Point(w, yTop));
                context.DrawLine(pen, new Point(0, yBot), new Point(w, yBot));

                double tickLen = (db == -6 || db == -12) ? 7.0 : 4.0;
                context.DrawLine(_tickPen, new Point(w - tickLen, yTop), new Point(w, yTop));
                context.DrawLine(_tickPen, new Point(w - tickLen, yBot), new Point(w, yBot));
            }

            context.DrawLine(_zeroPen, new Point(0, mid), new Point(w, mid));
        }

        var leftPeaks = LeftPeaks;
        var rightPeaks = RightPeaks ?? leftPeaks;
        var leftRms = LeftRms;
        var rightRms = RightRms ?? leftRms;

        if (HasAudio && leftPeaks is { Count: > 0 })
        {
            int widthPx = Math.Max(1, (int)w);
            for (int ch = 0; ch < 2; ch++)
            {
                IReadOnlyList<WaveformRenderer.PeakPair> chPeaks = ch == 0 ? leftPeaks : rightPeaks!;
                IReadOnlyList<float>? chRms = ch == 0 ? leftRms : rightRms;
                int buckets = chPeaks.Count;
                if (buckets == 0) continue;

                double laneTop = ch * laneH;
                double mid = laneTop + laneH / 2.0;
                double maxAmp = Math.Max(6.0, laneH / 2.0 - 4.0);

                for (int px = 0; px < widthPx; px++)
                {
                    int b0 = Math.Clamp((int)((double)px / widthPx * buckets), 0, buckets - 1);
                    int b1 = Math.Clamp((int)((double)(px + 1) / widthPx * buckets), b0, buckets - 1);

                    float minV = 0f;
                    float maxV = 0f;
                    float rmsV = 0f;
                    for (int b = b0; b <= b1; b++)
                    {
                        var pair = chPeaks[b];
                        if (pair.Min < minV) minV = pair.Min;
                        if (pair.Max > maxV) maxV = pair.Max;
                        if (chRms != null && b < chRms.Count && chRms[b] > rmsV)
                        {
                            rmsV = chRms[b];
                        }
                    }

                    double topAmp = Math.Clamp(Math.Abs(maxV), 0.0, 1.0) * maxAmp;
                    double botAmp = Math.Clamp(Math.Abs(minV), 0.0, 1.0) * maxAmp;
                    double barY = mid - topAmp;
                    double barH = Math.Max(1.0, topAmp + botAmp);
                    context.DrawRectangle(_peakBrush, null, new Rect(px, barY, 1.0, barH));

                    double rmsAmp = Math.Clamp(rmsV, 0.0, 1.0) * maxAmp * 0.85;
                    if (rmsAmp >= 1.0)
                    {
                        context.DrawRectangle(_rmsBrush, null, new Rect(px, mid - rmsAmp, 1.0, rmsAmp * 2.0));
                    }
                }
            }

            // Selection Highlight Overlay
            double dur = Math.Max(0.01, DurationSeconds);
            double selStart = Math.Clamp(SelectionStartSeconds, 0.0, dur);
            double selEnd = Math.Clamp(SelectionEndSeconds, 0.0, dur);
            bool hasSubSelection = selEnd > selStart + 0.02 && (selStart > 0.02 || selEnd < dur - 0.02);
            if (hasSubSelection)
            {
                double x0 = (selStart / dur) * w;
                double x1 = (selEnd / dur) * w;
                context.DrawRectangle(_selectionFill, null, new Rect(x0, 0, Math.Max(1.0, x1 - x0), h));
                context.DrawLine(_selectionEdgePen, new Point(x0, 0), new Point(x0, h));
                context.DrawLine(_selectionEdgePen, new Point(x1, 0), new Point(x1, h));
            }

            // Preview Playhead
            double phRatio = Math.Clamp(PlayheadRatio, 0.0, 1.0);
            if (phRatio > 0.0)
            {
                double px = phRatio * w;
                context.DrawLine(_playheadPen, new Point(px, 0), new Point(px, h));
            }
        }
        else
        {
            var emptyFt = new FormattedText(
                "未加载音频 · 请点击上方“打开音频”或“载入当前播放”以载入双声道高精波形",
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                _mono,
                11.5,
                _emptyBrush);
            context.DrawText(emptyFt, new Point(Math.Max(12, (w - emptyFt.Width) / 2.0), (h - emptyFt.Height) / 2.0));
        }

        // Stereo Lane Captions & Divider
        context.DrawLine(_dividerPen, new Point(0, laneH), new Point(w, laneH));
        var capL = new FormattedText("L · 线性振幅 · PK / RMS 包络 (0 ~ -60 dBFS)", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _mono, 9.0, _captionBrush);
        var capR = new FormattedText("R · 线性振幅 · PK / RMS 包络 (0 ~ -60 dBFS)", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _mono, 9.0, _captionBrush);
        context.DrawText(capL, new Point(8, 5));
        context.DrawText(capR, new Point(8, laneH + 5));
        context.DrawRectangle(null, _borderPen, rect, 6, 6);
    }
}
