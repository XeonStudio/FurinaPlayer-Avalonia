using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using FurinaPlayer.Avalonia.ViewModels;
using SkiaSharp;

namespace FurinaPlayer.Avalonia.Controls;

/// <summary>
/// Cross-language C# / SkiaSharp port of WinUI 3 PowerPoint Apple Music Perceptual Color Extraction
/// &amp; 5-blob Fluid Mesh Gradient Backdrop (24 Hue buckets + 4 spatial quadrants + vibrancy scoring).
/// </summary>
public sealed class AppleMusicFluidMeshControl : Control
{
    public static readonly StyledProperty<string?> CoverPathProperty =
        AvaloniaProperty.Register<AppleMusicFluidMeshControl, string?>(nameof(CoverPath));

    public static readonly StyledProperty<bool> IsPlayingProperty =
        AvaloniaProperty.Register<AppleMusicFluidMeshControl, bool>(nameof(IsPlaying));

    public static readonly StyledProperty<bool> AnimateMotionProperty =
        AvaloniaProperty.Register<AppleMusicFluidMeshControl, bool>(nameof(AnimateMotion), true);

    public static readonly StyledProperty<double> DimOverlayOpacityProperty =
        AvaloniaProperty.Register<AppleMusicFluidMeshControl, double>(nameof(DimOverlayOpacity), 0.18);

    public string? CoverPath
    {
        get => GetValue(CoverPathProperty);
        set => SetValue(CoverPathProperty, value);
    }

    public bool IsPlaying
    {
        get => GetValue(IsPlayingProperty);
        set => SetValue(IsPlayingProperty, value);
    }

    public bool AnimateMotion
    {
        get => GetValue(AnimateMotionProperty);
        set => SetValue(AnimateMotionProperty, value);
    }

    public double DimOverlayOpacity
    {
        get => GetValue(DimOverlayOpacityProperty);
        set => SetValue(DimOverlayOpacityProperty, value);
    }

    private readonly DispatcherTimer _animTimer;
    private int _extractionGeneration;
    private double _phase;

    private Color _curBase = DefaultBase;
    private Color _curC1 = DefaultC1;
    private Color _curC2 = DefaultC2;
    private Color _curC3 = DefaultC3;
    private Color _curC4 = DefaultC4;
    private Color _curC5 = DefaultC5;

    private Color _targetBase = DefaultBase;
    private Color _targetC1 = DefaultC1;
    private Color _targetC2 = DefaultC2;
    private Color _targetC3 = DefaultC3;
    private Color _targetC4 = DefaultC4;
    private Color _targetC5 = DefaultC5;

    // Default Apple Music lush magenta-plum-violet-teal idle palette (aligned with WinUI 3 Image 1)
    private static readonly Color DefaultBase = Color.FromRgb(28, 12, 34);
    private static readonly Color DefaultC1 = Color.FromArgb(230, 166, 28, 100);
    private static readonly Color DefaultC2 = Color.FromArgb(215, 118, 34, 114);
    private static readonly Color DefaultC3 = Color.FromArgb(220, 68, 28, 96);
    private static readonly Color DefaultC4 = Color.FromArgb(210, 22, 132, 140);
    private static readonly Color DefaultC5 = Color.FromArgb(160, 142, 42, 86);

    static AppleMusicFluidMeshControl()
    {
        CoverPathProperty.Changed.AddClassHandler<AppleMusicFluidMeshControl>((c, e) => c.OnCoverPathChanged(e.NewValue as string));
        IsPlayingProperty.Changed.AddClassHandler<AppleMusicFluidMeshControl>((c, _) => c.UpdateTimerState());
        AnimateMotionProperty.Changed.AddClassHandler<AppleMusicFluidMeshControl>((c, _) => c.UpdateTimerState());
        DimOverlayOpacityProperty.Changed.AddClassHandler<AppleMusicFluidMeshControl>((c, _) => c.InvalidateVisual());
    }

    public AppleMusicFluidMeshControl()
    {
        _animTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(42) };
        _animTimer.Tick += OnAnimationTick;
        AttachedToVisualTree += (_, _) => UpdateTimerState();
        DetachedFromVisualTree += (_, _) => _animTimer.Stop();
    }

    private void UpdateTimerState()
    {
        bool shouldAnimate = VisualRoot != null && (HasPendingColorLerp() || (IsPlaying && AnimateMotion));
        if (shouldAnimate)
        {
            if (!_animTimer.IsEnabled)
            {
                _animTimer.Start();
            }
        }
        else
        {
            _animTimer.Stop();
        }
    }

    private bool HasPendingColorLerp()
    {
        return !ColorsClose(_curBase, _targetBase)
            || !ColorsClose(_curC1, _targetC1)
            || !ColorsClose(_curC2, _targetC2)
            || !ColorsClose(_curC3, _targetC3)
            || !ColorsClose(_curC4, _targetC4)
            || !ColorsClose(_curC5, _targetC5);
    }

    private static bool ColorsClose(Color a, Color b)
    {
        return Math.Abs(a.A - b.A) <= 1
            && Math.Abs(a.R - b.R) <= 1
            && Math.Abs(a.G - b.G) <= 1
            && Math.Abs(a.B - b.B) <= 1;
    }

    private static Color LerpColor(Color cur, Color target, double t)
    {
        byte a = (byte)Math.Clamp(Math.Round(cur.A + (target.A - cur.A) * t), 0, 255);
        byte r = (byte)Math.Clamp(Math.Round(cur.R + (target.R - cur.R) * t), 0, 255);
        byte g = (byte)Math.Clamp(Math.Round(cur.G + (target.G - cur.G) * t), 0, 255);
        byte b = (byte)Math.Clamp(Math.Round(cur.B + (target.B - cur.B) * t), 0, 255);
        return Color.FromArgb(a, r, g, b);
    }

    private void OnAnimationTick(object? sender, EventArgs e)
    {
        if (IsPlaying && AnimateMotion)
        {
            _phase = (_phase + 0.022) % (Math.PI * 2.0);
        }

        if (HasPendingColorLerp())
        {
            const double lerpFactor = 0.14;
            _curBase = LerpColor(_curBase, _targetBase, lerpFactor);
            _curC1 = LerpColor(_curC1, _targetC1, lerpFactor);
            _curC2 = LerpColor(_curC2, _targetC2, lerpFactor);
            _curC3 = LerpColor(_curC3, _targetC3, lerpFactor);
            _curC4 = LerpColor(_curC4, _targetC4, lerpFactor);
            _curC5 = LerpColor(_curC5, _targetC5, lerpFactor);
        }

        InvalidateVisual();
        if (!IsPlaying && !HasPendingColorLerp())
        {
            _animTimer.Stop();
        }
    }

    private async void OnCoverPathChanged(string? path)
    {
        int gen = Interlocked.Increment(ref _extractionGeneration);
        if (string.IsNullOrWhiteSpace(path))
        {
            SetTargetPalette(DefaultBase, DefaultC1, DefaultC2, DefaultC3, DefaultC4, DefaultC5);
            return;
        }

        try
        {
            FluidPalette? extracted = await ExtractPaletteAsync(path).ConfigureAwait(false);
            if (gen != Volatile.Read(ref _extractionGeneration))
            {
                return;
            }

            Dispatcher.UIThread.Post(() =>
            {
                if (gen != Volatile.Read(ref _extractionGeneration)) return;
                if (extracted is { } pal)
                {
                    SetTargetPalette(pal.Base, pal.C1, pal.C2, pal.C3, pal.C4, pal.C5);
                }
                else
                {
                    SetTargetPalette(DefaultBase, DefaultC1, DefaultC2, DefaultC3, DefaultC4, DefaultC5);
                }
            });
        }
        catch
        {
            // Keep graceful palette on transient I/O errors
        }
    }

    private void SetTargetPalette(Color baseCol, Color c1, Color c2, Color c3, Color c4, Color c5)
    {
        _targetBase = baseCol;
        _targetC1 = c1;
        _targetC2 = c2;
        _targetC3 = c3;
        _targetC4 = c4;
        _targetC5 = c5;

        // If detached or first load, snap cleanly when window isn't actively animating
        if (VisualRoot == null)
        {
            _curBase = baseCol;
            _curC1 = c1;
            _curC2 = c2;
            _curC3 = c3;
            _curC4 = c4;
            _curC5 = c5;
        }

        UpdateTimerState();
        InvalidateVisual();
    }

    private static async Task<FluidPalette?> ExtractPaletteAsync(string path)
    {
        SKBitmap? decoded = null;
        try
        {
            if (path.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                Bitmap? cached = await LibraryBrowseViewModel.GetOrLoadCoverBitmapAsync(path, 96).ConfigureAwait(false);
                if (cached != null)
                {
                    using var ms = new MemoryStream();
                    cached.Save(ms);
                    ms.Position = 0;
                    decoded = SKBitmap.Decode(ms);
                }
            }
            else if (File.Exists(path))
            {
                decoded = await Task.Run(() =>
                {
                    using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    return SKBitmap.Decode(stream);
                }).ConfigureAwait(false);
            }

            if (decoded == null || decoded.Width <= 0 || decoded.Height <= 0)
            {
                return null;
            }

            return await Task.Run(() => ComputeWinUi3FluidPalette(decoded)).ConfigureAwait(false);
        }
        finally
        {
            decoded?.Dispose();
        }
    }

    private static FluidPalette ComputeWinUi3FluidPalette(SKBitmap source)
    {
        const int size = 48;
        var info = new SKImageInfo(size, size, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var scaled = new SKBitmap(info);
        if (!source.ScalePixels(scaled, SKFilterQuality.Medium))
        {
            return new FluidPalette(DefaultBase, DefaultC1, DefaultC2, DefaultC3, DefaultC4, DefaultC5);
        }

        var hueBins = new HueBucket[24];
        for (int i = 0; i < hueBins.Length; i++)
        {
            hueBins[i] = new HueBucket();
        }

        var quadBest = new QuadSample?[4];
        const int half = size / 2;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                SKColor px = scaled.GetPixel(x, y);
                if (px.Alpha < 128) continue;

                byte r = px.Red;
                byte g = px.Green;
                byte b = px.Blue;

                RgbToHsl(r, g, b, out double h, out double s, out double l);
                if (l < 0.07 || (l > 0.93 && s < 0.15)) continue;

                double midToneWeight = 1.0 - Math.Abs(l - 0.48) * 1.35;
                double vibrancy = (s * 1.85 + 0.15) * Math.Max(0.15, midToneWeight);

                int binIdx = Math.Clamp((int)Math.Floor(h / 15.0), 0, 23);
                HueBucket bin = hueBins[binIdx];
                bin.Count++;
                bin.Weight += vibrancy;
                bin.R += r * vibrancy;
                bin.G += g * vibrancy;
                bin.B += b * vibrancy;
                bin.SSum += s;

                int qIdx = (y >= half ? 2 : 0) + (x >= half ? 1 : 0);
                if (quadBest[qIdx] == null || vibrancy > quadBest[qIdx]!.Value.Score)
                {
                    quadBest[qIdx] = new QuadSample(r, g, b, vibrancy);
                }
            }
        }

        var clusters = new List<(byte R, byte G, byte B, double Score)>();
        foreach (HueBucket bin in hueBins)
        {
            if (bin.Count <= 0 || bin.Weight <= 0) continue;
            byte cr = (byte)Math.Clamp((int)Math.Round(bin.R / bin.Weight), 0, 255);
            byte cg = (byte)Math.Clamp((int)Math.Round(bin.G / bin.Weight), 0, 255);
            byte cb = (byte)Math.Clamp((int)Math.Round(bin.B / bin.Weight), 0, 255);
            double score = bin.Weight * (1.0 + (bin.SSum / bin.Count));
            clusters.Add((cr, cg, cb, score));
        }

        clusters.Sort((a, b) => b.Score.CompareTo(a.Score));

        var distinct = new List<(byte R, byte G, byte B)>(5);
        foreach (var c in clusters)
        {
            bool isDistinct = distinct.All(d =>
            {
                double dr = c.R - d.R;
                double dg = c.G - d.G;
                double db = c.B - d.B;
                return Math.Sqrt(dr * dr + dg * dg + db * db) > 38.0;
            });

            if (isDistinct)
            {
                distinct.Add((c.R, c.G, c.B));
                if (distinct.Count >= 5) break;
            }
        }

        var primary = distinct.Count > 0
            ? distinct[0]
            : quadBest[0].HasValue
                ? (quadBest[0]!.Value.R, quadBest[0]!.Value.G, quadBest[0]!.Value.B)
                : ((byte)35, (byte)95, (byte)165);

        var raw1 = quadBest[0].HasValue && quadBest[0]!.Value.Score > 0.35
            ? (quadBest[0]!.Value.R, quadBest[0]!.Value.G, quadBest[0]!.Value.B)
            : primary;
        var raw2 = distinct.Count > 1
            ? distinct[1]
            : quadBest[1].HasValue
                ? (quadBest[1]!.Value.R, quadBest[1]!.Value.G, quadBest[1]!.Value.B)
                : primary;
        var raw3 = distinct.Count > 2
            ? distinct[2]
            : quadBest[2].HasValue
                ? (quadBest[2]!.Value.R, quadBest[2]!.Value.G, quadBest[2]!.Value.B)
                : raw1;
        var raw4 = distinct.Count > 3
            ? distinct[3]
            : quadBest[3].HasValue
                ? (quadBest[3]!.Value.R, quadBest[3]!.Value.G, quadBest[3]!.Value.B)
                : raw2;
        var raw5 = distinct.Count > 4 ? distinct[4] : primary;

        Color c1 = GradeAppleMusicColor(raw1, 0.28, 0.45, 0.58, 0.88, 0, 230);
        Color c2 = GradeAppleMusicColor(raw2, 0.26, 0.44, 0.55, 0.86, distinct.Count < 2 ? 22 : 0, 214);
        Color c3 = GradeAppleMusicColor(raw3, 0.22, 0.38, 0.52, 0.85, distinct.Count < 3 ? -24 : 0, 224);
        Color c4 = GradeAppleMusicColor(raw4, 0.25, 0.42, 0.54, 0.86, distinct.Count < 4 ? 34 : 0, 214);
        Color c5 = GradeAppleMusicColor(raw5, 0.30, 0.48, 0.60, 0.90, 12, 162);
        Color baseCol = GradeAppleMusicColor(primary, 0.10, 0.15, 0.35, 0.65, 0, 255);

        return new FluidPalette(baseCol, c1, c2, c3, c4, c5);
    }

    private static Color GradeAppleMusicColor(
        (byte R, byte G, byte B) rgb,
        double minL,
        double maxL,
        double minS,
        double maxS,
        double hueShift,
        byte alpha)
    {
        RgbToHsl(rgb.R, rgb.G, rgb.B, out double h, out double s, out double l);
        double shiftedH = ((h + hueShift) % 360.0 + 360.0) % 360.0;
        bool isGray = s < 0.07;
        double gradedS = isGray ? s : Math.Clamp(s * 1.38 + 0.14, minS, maxS);
        double gradedL = Math.Clamp(l * 0.85 + 0.08, minL, maxL);
        return HslToColor(shiftedH, gradedS, gradedL, alpha);
    }

    private static void RgbToHsl(byte rByte, byte gByte, byte bByte, out double hDeg, out double s, out double l)
    {
        double r = rByte / 255.0;
        double g = gByte / 255.0;
        double b = bByte / 255.0;

        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double h = 0.0;
        s = 0.0;
        l = (max + min) * 0.5;

        if (Math.Abs(max - min) > 1e-6)
        {
            double d = max - min;
            s = l > 0.5 ? d / (2.0 - max - min) : d / (max + min);
            if (max == r)
                h = ((g - b) / d + (g < b ? 6.0 : 0.0)) / 6.0;
            else if (max == g)
                h = ((b - r) / d + 2.0) / 6.0;
            else
                h = ((r - g) / d + 4.0) / 6.0;
        }

        hDeg = h * 360.0;
    }

    private static Color HslToColor(double hDeg, double s, double l, byte alpha)
    {
        double h = ((hDeg % 360.0) + 360.0) % 360.0 / 360.0;
        double r, g, b;

        if (s <= 1e-6)
        {
            r = g = b = l;
        }
        else
        {
            double q = l < 0.5 ? l * (1.0 + s) : l + s - l * s;
            double p = 2.0 * l - q;
            r = HueToRgb(p, q, h + 1.0 / 3.0);
            g = HueToRgb(p, q, h);
            b = HueToRgb(p, q, h - 1.0 / 3.0);
        }

        return Color.FromArgb(
            alpha,
            (byte)Math.Clamp((int)Math.Round(r * 255.0), 0, 255),
            (byte)Math.Clamp((int)Math.Round(g * 255.0), 0, 255),
            (byte)Math.Clamp((int)Math.Round(b * 255.0), 0, 255));
    }

    private static double HueToRgb(double p, double q, double t)
    {
        if (t < 0.0) t += 1.0;
        if (t > 1.0) t -= 1.0;
        if (t < 1.0 / 6.0) return p + (q - p) * 6.0 * t;
        if (t < 0.5) return q;
        if (t < 2.0 / 3.0) return p + (q - p) * (2.0 / 3.0 - t) * 6.0;
        return p;
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        Rect bounds = new(0, 0, Bounds.Width, Bounds.Height);
        if (bounds.Width <= 0 || bounds.Height <= 0) return;

        context.FillRectangle(new SolidColorBrush(_curBase), bounds);

        double drift = IsPlaying && AnimateMotion ? 0.045 : 0.0;
        double dx1 = Math.Sin(_phase) * drift;
        double dy1 = Math.Cos(_phase * 0.8) * drift;
        double dx2 = Math.Cos(_phase * 0.9 + 1.1) * drift;
        double dy2 = Math.Sin(_phase * 0.7 + 0.5) * drift;
        double dx3 = Math.Sin(_phase * 0.6 + 2.3) * drift;
        double dy3 = Math.Cos(_phase * 1.1 + 1.7) * drift;
        double dx4 = Math.Cos(_phase * 0.75 + 3.4) * drift;
        double dy4 = Math.Sin(_phase * 0.85 + 2.6) * drift;

        DrawMeshBlob(context, bounds, 0.15 + dx1, 0.18 + dy1, 0.78, _curC1);
        DrawMeshBlob(context, bounds, 0.85 + dx2, 0.22 + dy2, 0.74, _curC2);
        DrawMeshBlob(context, bounds, 0.22 + dx3, 0.84 + dy3, 0.80, _curC3);
        DrawMeshBlob(context, bounds, 0.84 + dx4, 0.82 + dy4, 0.76, _curC4);
        DrawMeshBlob(context, bounds, 0.50 - dx1 * 0.5, 0.50 - dy2 * 0.5, 0.64, _curC5);

        double dim = Math.Clamp(DimOverlayOpacity, 0.0, 0.8);
        if (dim > 0.001)
        {
            byte dimAlpha = (byte)Math.Clamp((int)Math.Round(dim * 255.0), 0, 255);
            context.FillRectangle(new SolidColorBrush(Color.FromArgb(dimAlpha, 0, 0, 0)), bounds);
        }
    }

    private static void DrawMeshBlob(
        DrawingContext context,
        Rect bounds,
        double cxNorm,
        double cyNorm,
        double radiusFactor,
        Color color)
    {
        var center = new RelativePoint(cxNorm, cyNorm, RelativeUnit.Relative);
        var brush = new RadialGradientBrush
        {
            Center = center,
            GradientOrigin = center,
            RadiusX = new RelativeScalar(radiusFactor, RelativeUnit.Relative),
            RadiusY = new RelativeScalar(radiusFactor, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(color, 0.0),
                new GradientStop(Color.FromArgb((byte)(color.A * 0.45), color.R, color.G, color.B), 0.42),
                new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1.0)
            }
        };
        context.FillRectangle(brush, bounds);
    }

    private readonly record struct FluidPalette(Color Base, Color C1, Color C2, Color C3, Color C4, Color C5);
    private readonly record struct QuadSample(byte R, byte G, byte B, double Score);

    private sealed class HueBucket
    {
        public int Count;
        public double Weight;
        public double R;
        public double G;
        public double B;
        public double SSum;
    }
}
