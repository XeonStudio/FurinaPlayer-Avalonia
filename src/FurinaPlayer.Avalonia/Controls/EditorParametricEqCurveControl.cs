using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using FurinaPlayer.Audio.Dsp;
using FurinaPlayer.Avalonia.Services;
using FurinaPlayer.Core.Services;
using SkiaSharp;

namespace FurinaPlayer.Avalonia.Controls;

/// <summary>
/// Interactive SkiaSharp 10+ band Parametric EQ curve canvas matching WinUI 3 Audio Editor workbench.
/// Renders translucent 5-region backdrop, real-time optional spectrum backdrop, composite biquad response curve,
/// and draggable numbered band nodes with selection halo and dashed axis crosshairs.
/// </summary>
public sealed class EditorParametricEqCurveControl : Control
{
    private sealed class CurveDrawOp : ICustomDrawOperation
    {
        private readonly Rect _bounds;
        private readonly Action<SKCanvas, float, float> _paint;

        public CurveDrawOp(Rect bounds, Action<SKCanvas, float, float> paint)
        {
            _bounds = bounds;
            _paint = paint;
        }

        public Rect Bounds => _bounds;
        public bool HitTest(Point p) => _bounds.Contains(p);
        public bool Equals(ICustomDrawOperation? other) => false;
        public void Dispose() { }

        public void Render(ImmediateDrawingContext context)
        {
            var leaseFeature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
            if (leaseFeature == null) return;
            using var lease = leaseFeature.Lease();
            SKCanvas canvas = lease.SkCanvas;
            canvas.Save();
            canvas.ClipRect(new SKRect(0, 0, (float)_bounds.Width, (float)_bounds.Height));
            _paint(canvas, (float)_bounds.Width, (float)_bounds.Height);
            canvas.Restore();
        }
    }

    private static readonly SKTypeface UiTypeface =
        SKTypeface.FromFamilyName("Microsoft YaHei UI") ?? SKTypeface.Default;

    private static readonly SKColor[] BandNodeColors =
    {
        new(14, 165, 233),  // 01 Sky
        new(22, 163, 74),   // 02 Green
        new(147, 51, 234),  // 03 Purple
        new(225, 29, 72),   // 04 Rose
        new(234, 88, 12),   // 05 Orange
        new(202, 138, 4),   // 06 Amber
        new(13, 148, 136),  // 07 Teal
        new(37, 99, 235),   // 08 Blue
        new(192, 38, 211),  // 09 Fuchsia
        new(220, 38, 38)    // 10 Red
    };

    private readonly List<FurinaPlayerBiquadFilter> _bands = new();
    private int _selectedBandIndex;
    private double _preampDb;
    private double _dbRange = 12.0;
    private bool _showSpectrum = true;
    private float[]? _spectrumData;
    private int _draggingBandIndex = -1;
    private bool _isDark = !ThemeService.IsLightTheme;

    public event Action<int, double, double>? BandChanged;
    public event Action<int>? BandSelected;

    public IReadOnlyList<FurinaPlayerBiquadFilter> Bands => _bands;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _isDark = !ThemeService.IsLightTheme;
        ThemeService.ThemeChanged += OnThemeChanged;
        InvalidateVisual();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ThemeService.ThemeChanged -= OnThemeChanged;
    }

    private void OnThemeChanged(string _)
    {
        _isDark = !ThemeService.IsLightTheme;
        InvalidateVisual();
    }

    public int SelectedBandIndex
    {
        get => _selectedBandIndex;
        set
        {
            _selectedBandIndex = _bands.Count > 0 ? Math.Clamp(value, 0, _bands.Count - 1) : 0;
            InvalidateVisual();
        }
    }

    public double PreampDb
    {
        get => _preampDb;
        set
        {
            _preampDb = value;
            InvalidateVisual();
        }
    }

    public double DbRange
    {
        get => _dbRange;
        set
        {
            _dbRange = Math.Clamp(value, 6.0, 30.0);
            InvalidateVisual();
        }
    }

    public bool ShowSpectrum
    {
        get => _showSpectrum;
        set
        {
            _showSpectrum = value;
            InvalidateVisual();
        }
    }

    public EditorParametricEqCurveControl()
    {
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    public void SetBands(IEnumerable<FurinaPlayerBiquadFilter>? bands, int selectedIndex = 0)
    {
        _bands.Clear();
        if (bands != null)
        {
            _bands.AddRange(bands);
        }
        _selectedBandIndex = _bands.Count > 0 ? Math.Clamp(selectedIndex, 0, _bands.Count - 1) : 0;
        InvalidateVisual();
    }

    public void SetSpectrumData(float[]? spectrum)
    {
        _spectrumData = spectrum;
        if (_showSpectrum)
        {
            InvalidateVisual();
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || _bands.Count == 0) return;

        Point pt = e.GetPosition(this);
        float x = (float)pt.X;
        float y = (float)pt.Y;

        GetPlotRect(out float padLeft, out float padTop, out float plotW, out float plotH);
        double logMin = Math.Log10(20.0);
        double logMax = Math.Log10(20000.0);

        int bestIdx = -1;
        float bestDist = 28f;
        for (int i = 0; i < _bands.Count; i++)
        {
            var band = _bands[i];
            float normX = (float)((Math.Log10(Math.Clamp(band.FrequencyHz, 20.0, 20000.0)) - logMin) / (logMax - logMin));
            float nodeX = padLeft + normX * plotW;
            float normY = (float)((_dbRange - band.GainDb) / (2.0 * _dbRange));
            float nodeY = padTop + normY * plotH;

            float dist = MathF.Sqrt((x - nodeX) * (x - nodeX) + (y - nodeY) * (y - nodeY));
            if (dist < bestDist)
            {
                bestDist = dist;
                bestIdx = i;
            }
        }

        if (bestIdx >= 0)
        {
            _draggingBandIndex = bestIdx;
            SelectedBandIndex = bestIdx;
            BandSelected?.Invoke(bestIdx);
            e.Pointer.Capture(this);
            e.Handled = true;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_draggingBandIndex < 0 || _draggingBandIndex >= _bands.Count) return;

        Point pt = e.GetPosition(this);
        float x = (float)pt.X;
        float y = (float)pt.Y;

        GetPlotRect(out float padLeft, out float padTop, out float plotW, out float plotH);
        double logMin = Math.Log10(20.0);
        double logMax = Math.Log10(20000.0);

        float normX = Math.Clamp((x - padLeft) / plotW, 0f, 1f);
        double newFreq = Math.Pow(10.0, logMin + normX * (logMax - logMin));

        float normY = Math.Clamp((y - padTop) / plotH, 0f, 1f);
        double newGain = _dbRange - normY * (2.0 * _dbRange);

        var band = _bands[_draggingBandIndex];
        band.FrequencyHz = Math.Round(newFreq, 1);
        band.GainDb = Math.Round(Math.Clamp(newGain, -18.0, 18.0), 1);
        band.UpdateCoefficients(48000.0);

        BandChanged?.Invoke(_draggingBandIndex, band.FrequencyHz, band.GainDb);
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_draggingBandIndex >= 0)
        {
            _draggingBandIndex = -1;
            e.Pointer.Capture(null);
            e.Handled = true;
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _draggingBandIndex = -1;
    }

    private void GetPlotRect(out float padLeft, out float padTop, out float plotW, out float plotH)
    {
        padLeft = 44f;
        float padRight = 20f;
        padTop = 28f;
        float padBottom = 24f;
        plotW = Math.Max(1f, (float)Bounds.Width - padLeft - padRight);
        plotH = Math.Max(1f, (float)Bounds.Height - padTop - padBottom);
    }

    public override void Render(DrawingContext context)
    {
        Rect bounds = new Rect(0, 0, Bounds.Width, Bounds.Height);
        context.FillRectangle(Brushes.Transparent, bounds);
        if (Bounds.Width > 50 && Bounds.Height > 50)
        {
            context.Custom(new CurveDrawOp(bounds, PaintSurface));
        }
    }

    private void PaintSurface(SKCanvas canvas, float width, float height)
    {
        canvas.Clear(_isDark ? new SKColor(255, 255, 255, 112) : new SKColor(255, 255, 255, 232));

        float padLeft = 44f;
        float padRight = 20f;
        float padTop = 28f;
        float padBottom = 24f;
        float plotW = Math.Max(1f, width - padLeft - padRight);
        float plotH = Math.Max(1f, height - padTop - padBottom);

        double logMin = Math.Log10(20.0);
        double logMax = Math.Log10(20000.0);

        byte regAlpha = _isDark ? (byte)155 : (byte)195;
        var regions = new (double Start, double End, string Name, SKColor Bg)[]
        {
            (20, 250, Loc.T("低频"), new SKColor(241, 245, 249, regAlpha)),
            (250, 500, Loc.T("中低频"), new SKColor(238, 242, 255, regAlpha)),
            (500, 2000, Loc.T("中频"), new SKColor(240, 253, 244, regAlpha)),
            (2000, 6000, Loc.T("临场感"), new SKColor(254, 249, 195, _isDark ? (byte)138 : (byte)175)),
            (6000, 20000, Loc.T("明亮"), new SKColor(243, 244, 246, regAlpha))
        };

        using var regionTextPaint = new SKPaint
        {
            Color = new SKColor(71, 85, 105),
            TextSize = 10.5f,
            IsAntialias = true,
            FakeBoldText = true,
            Typeface = UiTypeface
        };

        foreach (var r in regions)
        {
            float x1 = padLeft + (float)((Math.Log10(r.Start) - logMin) / (logMax - logMin)) * plotW;
            float x2 = padLeft + (float)((Math.Log10(r.End) - logMin) / (logMax - logMin)) * plotW;
            using var rPaint = new SKPaint { Color = r.Bg, Style = SKPaintStyle.Fill };
            canvas.DrawRect(x1, padTop, x2 - x1, plotH, rPaint);

            float tw = regionTextPaint.MeasureText(r.Name);
            float center = (x1 + x2) * 0.5f - tw * 0.5f;
            canvas.DrawText(r.Name, center, padTop - 9f, regionTextPaint);
        }

        // 2. Real-time Spectrum Backdrop (only when active audio signal exists)
        if (_showSpectrum && _spectrumData != null && _spectrumData.Length > 1)
        {
            bool hasSignal = false;
            for (int i = 0; i < _spectrumData.Length; i++)
            {
                if (_spectrumData[i] > 0.002f)
                {
                    hasSignal = true;
                    break;
                }
            }

            if (hasSignal)
            {
                using var specPath = new SKPath();
                int n = _spectrumData.Length;
                for (int i = 0; i < n; i++)
                {
                    float normX = (float)i / (n - 1);
                    float x = padLeft + normX * plotW;
                    float mag01 = Math.Clamp(_spectrumData[i], 0f, 1f);
                    float y = padTop + (1f - mag01 * 0.85f) * plotH;
                    if (i == 0) specPath.MoveTo(x, y);
                    else specPath.LineTo(x, y);
                }
                using var specFillPath = new SKPath(specPath);
                specFillPath.LineTo(padLeft + plotW, padTop + plotH);
                specFillPath.LineTo(padLeft, padTop + plotH);
                specFillPath.Close();

                using var specFillPaint = new SKPaint { Color = new SKColor(14, 165, 233, 48), Style = SKPaintStyle.Fill, IsAntialias = true };
                using var specStrokePaint = new SKPaint { Color = new SKColor(14, 165, 233, 150), Style = SKPaintStyle.Stroke, StrokeWidth = 1.3f, IsAntialias = true };
                canvas.DrawPath(specFillPath, specFillPaint);
                canvas.DrawPath(specPath, specStrokePaint);
            }
        }

        // 3. Log Frequency Grid Lines
        double[] freqTicks = { 20, 31.5, 50, 80, 125, 200, 315, 500, 800, 1300, 2000, 3200, 5000, 8000, 12500, 20000 };
        string[] freqLabels = { "20", "31.5", "50", "80", "125", "200", "315", "500", "800", "1.3k", "2k", "3.2k", "5k", "8k", "12.5k", "20k" };

        using var gridLinePaint = new SKPaint { Color = new SKColor(226, 232, 240, 205), StrokeWidth = 1f, IsAntialias = true };
        using var freqTextPaint = new SKPaint { Color = new SKColor(51, 65, 85), TextSize = 10f, IsAntialias = true, Typeface = UiTypeface };

        for (int i = 0; i < freqTicks.Length; i++)
        {
            float normX = (float)((Math.Log10(freqTicks[i]) - logMin) / (logMax - logMin));
            if (normX < 0f || normX > 1f) continue;
            float x = padLeft + normX * plotW;
            canvas.DrawLine(x, padTop, x, padTop + plotH, gridLinePaint);

            float tw = freqTextPaint.MeasureText(freqLabels[i]);
            canvas.DrawText(freqLabels[i], x - tw * 0.5f, padTop + plotH + 15f, freqTextPaint);
        }

        // 4. Decibel Grid Lines & 0dB Reference
        double[] dbTicks = { _dbRange, _dbRange * 0.5, 0.0, -_dbRange * 0.5, -_dbRange };
        using var zeroLinePaint = new SKPaint { Color = new SKColor(99, 102, 241, 210), StrokeWidth = 1.5f, IsAntialias = true };
        using var dbTextPaint = new SKPaint { Color = new SKColor(51, 65, 85), TextSize = 10f, IsAntialias = true, Typeface = UiTypeface };

        foreach (double db in dbTicks)
        {
            float normY = (float)((_dbRange - db) / (2.0 * _dbRange));
            float y = padTop + normY * plotH;

            canvas.DrawLine(padLeft, y, padLeft + plotW, y, Math.Abs(db) < 0.01 ? zeroLinePaint : gridLinePaint);
            string label = db > 0 ? $"+{db:0} dB" : $"{db:0} dB";
            canvas.DrawText(label, 4f, y + 3.5f, dbTextPaint);
        }

        // 5. Composite Frequency Response Curve
        const int pointsCount = 300;
        var curvePoints = new SKPoint[pointsCount];
        for (int i = 0; i < pointsCount; i++)
        {
            double norm = (double)i / (pointsCount - 1);
            double freq = Math.Pow(10.0, logMin + norm * (logMax - logMin));
            double totalDb = _preampDb;

            for (int b = 0; b < _bands.Count; b++)
            {
                var band = _bands[b];
                if (band != null && band.Enabled)
                {
                    totalDb += band.CalculateResponseDb(freq, 48000.0);
                }
            }

            float x = padLeft + (float)norm * plotW;
            float normY = (float)((_dbRange - totalDb) / (2.0 * _dbRange));
            float y = padTop + Math.Clamp(normY, -0.1f, 1.1f) * plotH;
            curvePoints[i] = new SKPoint(x, y);
        }

        using var curvePath = new SKPath();
        curvePath.MoveTo(curvePoints[0]);
        for (int i = 1; i < pointsCount; i++)
        {
            curvePath.LineTo(curvePoints[i]);
        }

        using var fillPath = new SKPath(curvePath);
        float zeroY = padTop + 0.5f * plotH;
        fillPath.LineTo(curvePoints[pointsCount - 1].X, zeroY);
        fillPath.LineTo(curvePoints[0].X, zeroY);
        fillPath.Close();

        using var areaPaint = new SKPaint { IsAntialias = true, Color = new SKColor(99, 102, 241, 38), Style = SKPaintStyle.Fill };
        canvas.DrawPath(fillPath, areaPaint);

        using var curveStrokePaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 2.6f,
            StrokeCap = SKStrokeCap.Round,
            StrokeJoin = SKStrokeJoin.Round,
            Color = new SKColor(79, 70, 229)
        };
        canvas.DrawPath(curvePath, curveStrokePaint);

        // 6. Numbered Band Nodes
        using var badgeTextPaint = new SKPaint { Color = SKColors.White, TextSize = 10f, IsAntialias = true, FakeBoldText = true, Typeface = UiTypeface };

        for (int i = 0; i < _bands.Count; i++)
        {
            var band = _bands[i];
            float normX = (float)((Math.Log10(Math.Clamp(band.FrequencyHz, 20.0, 20000.0)) - logMin) / (logMax - logMin));
            float nodeX = padLeft + Math.Clamp(normX, 0f, 1f) * plotW;
            float normY = (float)((_dbRange - band.GainDb) / (2.0 * _dbRange));
            float nodeY = padTop + Math.Clamp(normY, 0f, 1f) * plotH;

            bool isSelected = i == _selectedBandIndex;
            SKColor color = BandNodeColors[i % BandNodeColors.Length];
            if (!band.Enabled)
            {
                color = color.WithAlpha(135);
            }

            if (isSelected)
            {
                using var dashPaint = new SKPaint
                {
                    Color = color.WithAlpha(165),
                    StrokeWidth = 1f,
                    PathEffect = SKPathEffect.CreateDash(new[] { 4f, 4f }, 0f),
                    IsAntialias = true
                };
                canvas.DrawLine(nodeX, padTop, nodeX, padTop + plotH, dashPaint);
                canvas.DrawLine(padLeft, nodeY, padLeft + plotW, nodeY, dashPaint);

                using var haloPaint = new SKPaint { Color = color.WithAlpha(65), IsAntialias = true, Style = SKPaintStyle.Fill };
                canvas.DrawCircle(nodeX, nodeY, 18f, haloPaint);
            }

            using var shadowPaint = new SKPaint { Color = new SKColor(15, 23, 42, 42), IsAntialias = true, Style = SKPaintStyle.Fill };
            canvas.DrawCircle(nodeX, nodeY + 1f, isSelected ? 12f : 10f, shadowPaint);

            using var nodeFill = new SKPaint { Color = isSelected ? color : color.WithAlpha(225), IsAntialias = true, Style = SKPaintStyle.Fill };
            canvas.DrawCircle(nodeX, nodeY, isSelected ? 11f : 9f, nodeFill);

            using var nodeBorder = new SKPaint { Color = SKColors.White, StrokeWidth = isSelected ? 2.2f : 1.4f, IsAntialias = true, Style = SKPaintStyle.Stroke };
            canvas.DrawCircle(nodeX, nodeY, isSelected ? 11f : 9f, nodeBorder);

            string numStr = $"{i + 1}";
            float tw = badgeTextPaint.MeasureText(numStr);
            canvas.DrawText(numStr, nodeX - tw * 0.5f, nodeY + 3.5f, badgeTextPaint);
        }
    }
}
