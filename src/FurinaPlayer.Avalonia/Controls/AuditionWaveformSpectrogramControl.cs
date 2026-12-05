using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using FurinaPlayer.Audio.Renderers;

namespace FurinaPlayer.Avalonia.Controls;

/// <summary>
/// Studio-grade Adobe Audition DAW Dual-Channel Min/Max Waveform Envelope + Real Blackman-Harris STFT Inferno Spectrogram.
/// Backed by <see cref="WaveformRenderer.ComputeAuditionEnvelopeFromFile"/> and the 9-stop WinUI 3 AUDITION_SPEC_LUT.
/// </summary>
public class AuditionWaveformSpectrogramControl : Control
{
    public static readonly StyledProperty<string?> FilePathProperty =
        AvaloniaProperty.Register<AuditionWaveformSpectrogramControl, string?>(nameof(FilePath));

    public static readonly StyledProperty<double> ProgressProperty =
        AvaloniaProperty.Register<AuditionWaveformSpectrogramControl, double>(nameof(Progress));

    public static readonly StyledProperty<double> DurationSecondsProperty =
        AvaloniaProperty.Register<AuditionWaveformSpectrogramControl, double>(nameof(DurationSeconds), 120.0);

    public static readonly StyledProperty<double> ZoomFactorProperty =
        AvaloniaProperty.Register<AuditionWaveformSpectrogramControl, double>(nameof(ZoomFactor), 1.0);

    public static readonly StyledProperty<bool> ShowWaveformProperty =
        AvaloniaProperty.Register<AuditionWaveformSpectrogramControl, bool>(nameof(ShowWaveform), true);

    public static readonly StyledProperty<bool> ShowSpectrogramProperty =
        AvaloniaProperty.Register<AuditionWaveformSpectrogramControl, bool>(nameof(ShowSpectrogram), true);

    public static readonly StyledProperty<bool> FineModeProperty =
        AvaloniaProperty.Register<AuditionWaveformSpectrogramControl, bool>(nameof(FineMode));

    public static readonly StyledProperty<bool> UseDbScaleProperty =
        AvaloniaProperty.Register<AuditionWaveformSpectrogramControl, bool>(nameof(UseDbScale));

    public string? FilePath
    {
        get => GetValue(FilePathProperty);
        set => SetValue(FilePathProperty, value);
    }

    public double Progress
    {
        get => GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    public double DurationSeconds
    {
        get => GetValue(DurationSecondsProperty);
        set => SetValue(DurationSecondsProperty, value);
    }

    public double ZoomFactor
    {
        get => GetValue(ZoomFactorProperty);
        set => SetValue(ZoomFactorProperty, value);
    }

    public bool ShowWaveform
    {
        get => GetValue(ShowWaveformProperty);
        set => SetValue(ShowWaveformProperty, value);
    }

    public bool ShowSpectrogram
    {
        get => GetValue(ShowSpectrogramProperty);
        set => SetValue(ShowSpectrogramProperty, value);
    }

    public bool FineMode
    {
        get => GetValue(FineModeProperty);
        set => SetValue(FineModeProperty, value);
    }

    public bool UseDbScale
    {
        get => GetValue(UseDbScaleProperty);
        set => SetValue(UseDbScaleProperty, value);
    }

    public event Action<double>? SeekRequested;

    private float[] _leftMin = Array.Empty<float>();
    private float[] _leftMax = Array.Empty<float>();
    private float[] _rightMin = Array.Empty<float>();
    private float[] _rightMax = Array.Empty<float>();
    private float[] _rms = Array.Empty<float>();
    private int _sampleRate = 48000;

    private WriteableBitmap? _specBitmapL;
    private WriteableBitmap? _specBitmapR;
    private CancellationTokenSource? _decodeCts;
    private bool _isPointerDragging;

    private static readonly Color[] AuditionSpecLut = BuildAuditionSpecLut();

    private static readonly IBrush _bgBrush = new SolidColorBrush(Color.FromRgb(10, 13, 18));
    private static readonly IBrush _overviewBgBrush = new SolidColorBrush(Color.FromRgb(16, 20, 27));
    private static readonly IBrush _rulerBgBrush = new SolidColorBrush(Color.FromRgb(14, 18, 25));
    private static readonly IBrush _rulerStripBgBrush = new SolidColorBrush(Color.FromArgb(225, 18, 21, 25));
    private static readonly IPen _laneBorderPen = new Pen(new SolidColorBrush(Color.FromArgb(65, 58, 66, 76)), 1);
    private static readonly IPen _graticuleMajorPen = new Pen(new SolidColorBrush(Color.FromArgb(115, 28, 110, 56)), 1);
    private static readonly IPen _graticuleMinorPen = new Pen(new SolidColorBrush(Color.FromArgb(76, 18, 75, 38)), 1);
    private static readonly IPen _centerZeroPen = new Pen(new SolidColorBrush(Color.FromArgb(140, 38, 145, 75)), 1);
    private static readonly IPen _tickPen = new Pen(new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)), 1);
    private static readonly IBrush _wavePkBrush = new SolidColorBrush(Color.FromRgb(46, 168, 214));
    private static readonly IBrush _waveRmsBrush = new SolidColorBrush(Color.FromArgb(175, 22, 118, 168));
    private static readonly IPen _waveEdgePen = new Pen(new SolidColorBrush(Color.FromArgb(220, 103, 213, 248)), 1.0);
    private static readonly IPen _waveOverviewPen = new Pen(new SolidColorBrush(Color.FromRgb(56, 189, 248)), 1);
    private static readonly IPen _idleOverviewPen = new Pen(new SolidColorBrush(Color.FromArgb(75, 56, 189, 248)), 1);
    private static readonly IPen _playheadPen = new Pen(new SolidColorBrush(Color.FromRgb(239, 68, 68)), 1.5);
    private static readonly IBrush _playheadPillBrush = new SolidColorBrush(Color.FromRgb(14, 165, 233));
    private static readonly IBrush _labelBrush = new SolidColorBrush(Color.FromArgb(170, 203, 213, 225));
    private static readonly IBrush _emptyNoticeBrush = new SolidColorBrush(Color.FromArgb(140, 148, 163, 184));
    private static readonly IBrush _freqLabelBrush = new SolidColorBrush(Color.FromRgb(136, 146, 158));
    private static readonly IBrush _freqHeaderBrush = new SolidColorBrush(Color.FromRgb(154, 164, 176));
    private static readonly IBrush _viewportBoxBrush = new SolidColorBrush(Color.FromArgb(34, 56, 189, 248));
    private static readonly IPen _viewportBoxPen = new Pen(new SolidColorBrush(Color.FromArgb(165, 56, 189, 248)), 1);
    private static readonly Typeface _monoTypeface = new("Consolas, Segoe UI, sans-serif");

    static AuditionWaveformSpectrogramControl()
    {
        FilePathProperty.Changed.AddClassHandler<AuditionWaveformSpectrogramControl>((c, _) => c.ReloadAudioAnalysis());
        ProgressProperty.Changed.AddClassHandler<AuditionWaveformSpectrogramControl>((c, _) => c.InvalidateVisual());
        DurationSecondsProperty.Changed.AddClassHandler<AuditionWaveformSpectrogramControl>((c, _) => c.InvalidateVisual());
        ZoomFactorProperty.Changed.AddClassHandler<AuditionWaveformSpectrogramControl>((c, _) => c.InvalidateVisual());
        ShowWaveformProperty.Changed.AddClassHandler<AuditionWaveformSpectrogramControl>((c, _) => c.InvalidateVisual());
        ShowSpectrogramProperty.Changed.AddClassHandler<AuditionWaveformSpectrogramControl>((c, _) => c.InvalidateVisual());
        FineModeProperty.Changed.AddClassHandler<AuditionWaveformSpectrogramControl>((c, _) => c.InvalidateVisual());
        UseDbScaleProperty.Changed.AddClassHandler<AuditionWaveformSpectrogramControl>((c, _) => c.InvalidateVisual());
    }

    public AuditionWaveformSpectrogramControl()
    {
        ClipToBounds = true;
        ClearAnalysisData();
    }

    private static Color[] BuildAuditionSpecLut()
    {
        (double pos, byte r, byte g, byte b)[] stops =
        {
            (0.00, 0, 0, 0),
            (0.12, 22, 6, 52),
            (0.26, 72, 13, 106),
            (0.42, 154, 23, 98),
            (0.58, 220, 48, 38),
            (0.74, 250, 126, 18),
            (0.88, 254, 214, 52),
            (0.96, 255, 248, 160),
            (1.00, 255, 255, 240)
        };

        var lut = new Color[256];
        for (int idx = 0; idx < 256; idx++)
        {
            double t = idx / 255.0;
            byte r = 255, g = 255, b = 240;
            for (int i = 1; i < stops.Length; i++)
            {
                if (t <= stops[i].pos)
                {
                    var s0 = stops[i - 1];
                    var s1 = stops[i];
                    double span = Math.Max(1e-6, s1.pos - s0.pos);
                    double k = (t - s0.pos) / span;
                    r = (byte)Math.Round(s0.r + (s1.r - s0.r) * k);
                    g = (byte)Math.Round(s0.g + (s1.g - s0.g) * k);
                    b = (byte)Math.Round(s0.b + (s1.b - s0.b) * k);
                    break;
                }
            }
            lut[idx] = Color.FromRgb(r, g, b);
        }
        return lut;
    }

    private void ReloadAudioAnalysis()
    {
        _decodeCts?.Cancel();
        _decodeCts = new CancellationTokenSource();
        CancellationToken ct = _decodeCts.Token;
        string? path = FilePath;

        ClearAnalysisData();
        InvalidateVisual();

        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return;
        }

        _ = Task.Run(() =>
        {
            WaveformRenderer.AuditionEnvelopeData? data = WaveformRenderer.ComputeAuditionEnvelopeFromFile(path, 16384);
            if (ct.IsCancellationRequested)
            {
                return;
            }

            if (data == null)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (ct.IsCancellationRequested) return;
                    ClearAnalysisData();
                    InvalidateVisual();
                });
                return;
            }

            WriteableBitmap? bmpL = DecodeSpectrogramBitmap(data.SpecLeftBase64, data.SpecCols, data.SpecBins);
            WriteableBitmap? bmpR = DecodeSpectrogramBitmap(data.SpecRightBase64, data.SpecCols, data.SpecBins);

            Dispatcher.UIThread.Post(() =>
            {
                if (ct.IsCancellationRequested) return;
                _leftMin = data.LeftMin;
                _leftMax = data.LeftMax;
                _rightMin = data.RightMin;
                _rightMax = data.RightMax;
                _rms = data.Rms;
                _sampleRate = data.SampleRate > 0 ? data.SampleRate : 48000;
                _specBitmapL = bmpL;
                _specBitmapR = bmpR;
                InvalidateVisual();
            });
        }, ct);
    }

    private static WriteableBitmap? DecodeSpectrogramBitmap(string base64, int cols, int bins)
    {
        if (string.IsNullOrEmpty(base64) || cols <= 0 || bins <= 0) return null;
        byte[] raw;
        try
        {
            raw = Convert.FromBase64String(base64);
        }
        catch
        {
            return null;
        }

        if (raw.Length < cols * bins) return null;

        var bmp = new WriteableBitmap(
            new PixelSize(cols, bins),
            new Vector(96, 96),
            PixelFormat.Bgra8888,
            AlphaFormat.Opaque);

        using ILockedFramebuffer fb = bmp.Lock();
        byte[] pixels = new byte[bins * fb.RowBytes];
        for (int py = 0; py < bins; py++)
        {
            // Bottom of lane = bin 0 (low freq), top = bin (bins - 1) (high freq)
            int bin = (bins - 1) - py;
            int rowOffset = py * fb.RowBytes;
            for (int x = 0; x < cols; x++)
            {
                byte q = raw[x * bins + bin];
                Color c = AuditionSpecLut[q];
                int px = rowOffset + x * 4;
                pixels[px + 0] = c.B;
                pixels[px + 1] = c.G;
                pixels[px + 2] = c.R;
                pixels[px + 3] = 255;
            }
        }
        Marshal.Copy(pixels, 0, fb.Address, pixels.Length);
        return bmp;
    }

    private void ClearAnalysisData()
    {
        _leftMin = Array.Empty<float>();
        _leftMax = Array.Empty<float>();
        _rightMin = Array.Empty<float>();
        _rightMax = Array.Empty<float>();
        _rms = Array.Empty<float>();
        _sampleRate = 48000;
        _specBitmapL = null;
        _specBitmapR = null;
    }

    private static double SampleScaleValue(double rawAbs, bool useDbScale)
    {
        double a = Math.Clamp(Math.Abs(rawAbs), 0.0, 1.0);
        if (!useDbScale) return a;
        if (a <= 1e-4) return 0.0;
        double db = 20.0 * Math.Log10(a);
        return Math.Clamp((db + 60.0) / 60.0, 0.0, 1.0);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _isPointerDragging = true;
            EmitSeekFromPoint(e.GetPosition(this));
            e.Handled = true;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_isPointerDragging)
        {
            EmitSeekFromPoint(e.GetPosition(this));
            e.Handled = true;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _isPointerDragging = false;
    }

    private void EmitSeekFromPoint(Point pt)
    {
        if (_leftMax.Length == 0) return;
        double w = Bounds.Width - 30;
        if (w <= 10) return;

        double localX = Math.Clamp(pt.X / w, 0.0, 1.0);
        double zoom = Math.Clamp(ZoomFactor, 1.0, 8.0);
        double progress = Math.Clamp(Progress, 0.0, 1.0);

        if (pt.Y <= 20 || zoom <= 1.01)
        {
            SeekRequested?.Invoke(localX);
            return;
        }

        double windowSpan = 1.0 / zoom;
        double start = Math.Clamp(progress - windowSpan * 0.5, 0.0, 1.0 - windowSpan);
        SeekRequested?.Invoke(Math.Clamp(start + localX * windowSpan, 0.0, 1.0));
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        double w = Bounds.Width;
        double h = Bounds.Height;
        if (w <= 40 || h <= 60) return;

        context.DrawRectangle(_bgBrush, null, new Rect(0, 0, w, h));

        double rulerW = 30;
        double contentW = Math.Max(40, w - rulerW);
        double zoom = Math.Clamp(ZoomFactor, 1.0, 8.0);
        double progress = Math.Clamp(Progress, 0.0, 1.0);
        double windowSpan = 1.0 / zoom;
        double viewStart = zoom <= 1.01 ? 0.0 : Math.Clamp(progress - windowSpan * 0.5, 0.0, 1.0 - windowSpan);
        double totalSec = Math.Max(1.0, DurationSeconds);
        int buckets = _leftMax.Length;
        bool hasAudio = buckets > 0;

        // 1. Overview Navigation Strip (18px, crisp 1px per-column sampling when track loaded)
        double overviewH = 18;
        context.DrawRectangle(_overviewBgBrush, _laneBorderPen, new Rect(0, 0, w, overviewH));
        double midOv = overviewH / 2.0;
        if (hasAudio)
        {
            int maxX = (int)w;
            for (int x = 0; x < maxX; x++)
            {
                int b0 = Math.Clamp((int)((double)x / maxX * buckets), 0, buckets - 1);
                int b1 = Math.Clamp((int)((double)(x + 1) / maxX * buckets), b0, buckets - 1);
                float pk = 0f;
                for (int b = b0; b <= b1; b++)
                {
                    float a = Math.Max(Math.Abs(_leftMax[b]), Math.Abs(_rightMax[b]));
                    if (a > pk) pk = a;
                }
                double amp = pk * (overviewH * 0.42);
                context.DrawLine(_waveOverviewPen, new Point(x + 0.5, midOv - amp), new Point(x + 0.5, midOv + amp));
            }
            context.DrawRectangle(_viewportBoxBrush, _viewportBoxPen, new Rect(viewStart * w, 1, windowSpan * w, overviewH - 2));
        }
        else
        {
            context.DrawLine(_idleOverviewPen, new Point(0, midOv), new Point(w, midOv));
        }

        // 2. Time Ruler (20px)
        double rulerTop = overviewH;
        double rulerH = 20;
        context.DrawRectangle(_rulerBgBrush, _laneBorderPen, new Rect(0, rulerTop, w, rulerH));

        int tickCount = 10;
        for (int i = 0; i <= tickCount; i++)
        {
            double frac = (double)i / tickCount;
            double tx = frac * contentW;
            context.DrawLine(_tickPen, new Point(tx, rulerTop + 12), new Point(tx, rulerTop + rulerH));
            if (hasAudio && i < tickCount)
            {
                double sec = (viewStart + frac * windowSpan) * totalSec;
                var ft = new FormattedText(
                    TimeSpan.FromSeconds(sec).ToString(@"mm\:ss", CultureInfo.InvariantCulture),
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    _monoTypeface,
                    9.5,
                    _labelBrush);
                context.DrawText(ft, new Point(tx + 4, rulerTop + 3));
            }
        }

        double lanesTop = rulerTop + rulerH;
        double lanesH = Math.Max(20, h - lanesTop);
        bool showWave = ShowWaveform;
        bool showSpec = ShowSpectrogram;
        if (!showWave && !showSpec) showWave = true;

        double waveH = showWave && showSpec ? Math.Round(lanesH * 0.56) : (showWave ? lanesH : 0);
        double specH = showWave && showSpec ? lanesH - waveH : (showSpec ? lanesH : 0);

        // 3. Dual-Channel Min/Max Waveform with Adobe Audition Dark-Green Graticule
        if (showWave && waveH > 20)
        {
            DrawAuditionWaveformSection(context, new Rect(0, lanesTop, w, waveH), viewStart, windowSpan);
            if (!hasAudio)
            {
                var emptyFt = new FormattedText(
                    "暂无音频信号 · 请在左侧曲目列表或曲库选择并播放曲目以加载真实波形包络与频谱图",
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    _monoTypeface,
                    11.0,
                    _emptyNoticeBrush);
                context.DrawText(emptyFt, new Point(Math.Max(12, (contentW - emptyFt.Width) / 2.0), lanesTop + (waveH - emptyFt.Height) / 2.0));
            }
        }

        // 4. Dual-Channel Inferno Spectrogram + Right Perceptual Hz Scale
        if (showSpec && specH > 20)
        {
            DrawAuditionSpectrogramSection(context, new Rect(0, lanesTop + waveH, w, specH), rulerW, viewStart, windowSpan);
        }

        // 5. Crisp Vertical Playhead + Floating Cyan Time Pill
        double effectiveProgress = hasAudio ? progress : 0.0;
        double playheadFrac = !hasAudio ? 0.0 : (zoom <= 1.01 ? effectiveProgress : Math.Clamp((effectiveProgress - viewStart) / windowSpan, 0.0, 1.0));
        double playheadX = playheadFrac * contentW;
        context.DrawLine(_playheadPen, new Point(playheadX, rulerTop), new Point(playheadX, h));

        string curTimeStr = TimeSpan.FromSeconds(effectiveProgress * totalSec).ToString(@"mm\:ss", CultureInfo.InvariantCulture);
        var curFt = new FormattedText(curTimeStr, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _monoTypeface, 9.5, Brushes.White);
        double pillW = curFt.Width + 10;
        double pillX = Math.Clamp(playheadX - pillW / 2.0, 2, contentW - pillW - 2);
        context.DrawRectangle(_playheadPillBrush, null, new Rect(pillX, rulerTop + 2, pillW, 15), 3, 3);
        context.DrawText(curFt, new Point(pillX + 5, rulerTop + 3));
    }

    private void DrawAuditionWaveformSection(DrawingContext context, Rect rect, double viewStart, double windowSpan)
    {
        bool useDb = UseDbScale;
        double laneH = rect.Height / 2.0;
        int buckets = _leftMax.Length;

        int[] gridDbs = useDb
            ? new[] { 0, -6, -12, -18, -24, -36, -48, -60 }
            : new[] { 0, -3, -6, -9, -12, -18, -24, -36 };

        for (int ch = 0; ch < 2; ch++)
        {
            double laneTop = rect.Y + ch * laneH;
            double mid = laneTop + laneH / 2.0;
            double maxAmp = Math.Max(4.0, laneH / 2.0 - 3.0);

            // Adobe Audition dark-green dB graticule + right-hand ticks
            foreach (int db in gridDbs)
            {
                double ratio = useDb ? Math.Clamp((db + 60.0) / 60.0, 0.0, 1.0) : Math.Pow(10.0, db / 20.0);
                double yTop = mid - ratio * maxAmp;
                double yBot = mid + ratio * maxAmp;
                IPen pen = (db == -6 || db == -12) ? _graticuleMajorPen : _graticuleMinorPen;

                context.DrawLine(pen, new Point(rect.X, yTop), new Point(rect.Right, yTop));
                if (db != 0) context.DrawLine(pen, new Point(rect.X, yBot), new Point(rect.Right, yBot));

                double tickLen = (db == 0 || db == -6 || db == -12 || db == -24) ? 8 : 4;
                context.DrawLine(_tickPen, new Point(rect.Right - tickLen, yTop), new Point(rect.Right, yTop));
                if (db != 0) context.DrawLine(_tickPen, new Point(rect.Right - tickLen, yBot), new Point(rect.Right, yBot));
            }

            // Center zero-axis baseline
            context.DrawLine(_centerZeroPen, new Point(rect.X, mid), new Point(rect.Right, mid));

            // Per-pixel 1px high-precision Min/Max vertical bars across visible range
            if (buckets > 0)
            {
                float[] chMin = ch == 0 ? _leftMin : _rightMin;
                float[] chMax = ch == 0 ? _leftMax : _rightMax;
                int widthPx = Math.Max(1, (int)rect.Width);

                StreamGeometry? upperContour = FineMode ? new StreamGeometry() : null;
                StreamGeometry? lowerContour = FineMode ? new StreamGeometry() : null;
                StreamGeometryContext? upCtx = upperContour?.Open();
                StreamGeometryContext? loCtx = lowerContour?.Open();

                for (int px = 0; px < widthPx; px++)
                {
                    double t0 = viewStart + (px / (double)widthPx) * windowSpan;
                    double t1 = viewStart + ((px + 1) / (double)widthPx) * windowSpan;
                    int b0 = Math.Clamp((int)Math.Floor(t0 * buckets), 0, buckets - 1);
                    int b1 = Math.Clamp((int)Math.Floor(t1 * buckets), b0, buckets - 1);

                    float lo = 0f, hi = 0f, rmsMax = 0f;
                    for (int b = b0; b <= b1; b++)
                    {
                        if (chMin[b] < lo) lo = chMin[b];
                        if (chMax[b] > hi) hi = chMax[b];
                        if (_rms[b] > rmsMax) rmsMax = _rms[b];
                    }

                    double topAmp = SampleScaleValue(hi, useDb) * maxAmp;
                    double botAmp = SampleScaleValue(lo, useDb) * maxAmp;
                    double barY = mid - topAmp;
                    double barH = Math.Max(1.0, topAmp + botAmp);
                    context.DrawRectangle(_wavePkBrush, null, new Rect(rect.X + px, barY, 1.0, barH));

                    double rmsAmp = SampleScaleValue(rmsMax, useDb) * maxAmp * 0.72;
                    if (rmsAmp >= 1.0)
                    {
                        context.DrawRectangle(_waveRmsBrush, null, new Rect(rect.X + px, mid - rmsAmp, 1.0, rmsAmp * 2.0));
                    }

                    if (upCtx != null && loCtx != null)
                    {
                        double ptX = rect.X + px + 0.5;
                        var ptTop = new Point(ptX, mid - topAmp);
                        var ptBot = new Point(ptX, mid + botAmp);
                        if (px == 0)
                        {
                            upCtx.BeginFigure(ptTop, false);
                            loCtx.BeginFigure(ptBot, false);
                        }
                        else
                        {
                            upCtx.LineTo(ptTop);
                            loCtx.LineTo(ptBot);
                        }
                    }
                }

                if (upCtx != null && loCtx != null)
                {
                    upCtx.EndFigure(false);
                    loCtx.EndFigure(false);
                    upCtx.Dispose();
                    loCtx.Dispose();
                    context.DrawGeometry(null, _waveEdgePen, upperContour!);
                    context.DrawGeometry(null, _waveEdgePen, lowerContour!);
                }
            }

            string caption = ch == 0
                ? (useDb ? "PK 峰值包络 · 对数 dB (0 ~ -60 dBFS)" : "PK 峰值包络 · 线性振幅 (0 ~ -60 dBFS)")
                : (useDb ? "RMS 有效值包络 · 对数 dB (0 ~ -60 dBFS)" : "RMS 有效值包络 · 线性振幅 (0 ~ -60 dBFS)");

            var ft = new FormattedText(caption, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _monoTypeface, 9.0, _labelBrush);
            context.DrawText(ft, new Point(rect.X + 7, laneTop + 4));
        }

        context.DrawLine(_laneBorderPen, new Point(rect.X, rect.Y + laneH), new Point(rect.Right, rect.Y + laneH));
        context.DrawRectangle(null, _laneBorderPen, rect);
    }

    private void DrawAuditionSpectrogramSection(DrawingContext context, Rect rect, double rulerW, double viewStart, double windowSpan)
    {
        double laneH = rect.Height / 2.0;
        double imgW = Math.Max(10, rect.Width - rulerW);

        for (int ch = 0; ch < 2; ch++)
        {
            double laneTop = rect.Y + ch * laneH;
            var laneRect = new Rect(rect.X, laneTop, imgW, laneH);
            WriteableBitmap? bmp = ch == 0 ? _specBitmapL : _specBitmapR;
            if (bmp != null)
            {
                double srcX = viewStart * bmp.PixelSize.Width;
                double srcW = Math.Max(1.0, windowSpan * bmp.PixelSize.Width);
                context.DrawImage(bmp, new Rect(srcX, 0, srcW, bmp.PixelSize.Height), laneRect);
            }
        }

        // 1px stereo separator
        context.DrawLine(_laneBorderPen, new Point(rect.X, rect.Y + laneH), new Point(rect.Right, rect.Y + laneH));

        // Right-hand Adobe Audition Perceptual Frequency Scale (Hz, 10k, 6k, 4k, 2k, 1k)
        double scaleX = rect.Right - rulerW;
        context.DrawRectangle(_rulerStripBgBrush, null, new Rect(scaleX, rect.Y, rulerW, rect.Height));
        context.DrawLine(_laneBorderPen, new Point(scaleX, rect.Y), new Point(scaleX, rect.Bottom));

        const double f0 = 2600.0;
        double fMax = Math.Min(22000.0, Math.Max(8000, _sampleRate) * 0.485);
        double logDenom = Math.Log(1.0 + fMax / f0);
        (int hz, string label)[] freqTicks =
        {
            (10000, "10k"),
            (6000, "6k"),
            (4000, "4k"),
            (2000, "2k"),
            (1000, "1k")
        };

        for (int ch = 0; ch < 2; ch++)
        {
            double yStart = rect.Y + ch * laneH;
            var hzFt = new FormattedText("Hz", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _monoTypeface, 8.5, _freqHeaderBrush);
            context.DrawText(hzFt, new Point(scaleX + 5, yStart + 2));

            foreach (var (hz, label) in freqTicks)
            {
                if (hz >= fMax) continue;
                double u = Math.Log(1.0 + hz / f0) / logDenom;
                double ty = yStart + (1.0 - u) * Math.Max(1.0, laneH - 1.0);
                if (ty < yStart + 13 || ty > yStart + laneH - 6) continue;

                context.DrawLine(_tickPen, new Point(scaleX, ty), new Point(scaleX + 3, ty));
                var lbFt = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _monoTypeface, 8.0, _freqLabelBrush);
                context.DrawText(lbFt, new Point(scaleX + 5, ty - 4));
            }
        }

        context.DrawRectangle(null, _laneBorderPen, rect);
    }
}
