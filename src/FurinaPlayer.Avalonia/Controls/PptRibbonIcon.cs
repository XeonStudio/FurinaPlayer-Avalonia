using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace FurinaPlayer.Avalonia.Controls;

public enum PptRibbonIconKind
{
    PptLogo,
    QaSave,
    QaUndo,
    QaRedo,
    QaSlideshow,
    ThemeSunMoon,
    CopyTitle,
    CopyLyrics,
    NextSlide,
    PrevSlide,
    ResetLayout,
    FontIncrease,
    FontDecrease,
    Bold,
    Italic,
    Underline,
    TextShadow,
    TextColor,
    HighlightColor,
    AlignLeft,
    AlignCenter,
    AlignRight,
    Translation,
    SlideShowLarge,
    CopyArtist,
    CopyMeta,
    CopyTimecode,
    ResetPeak,
    Rescan,
    RefreshLyrics,
    SyncQueue,
    RealtimeMonitor,
    HiResSample,
    StereoOut,
    SpectrumBars,
    PlayheadPin,
    SeekStart,
    SeekEnd,
    Rewind,
    FastForward,
    VstRack,
    PluginMgr,
    FreezeSpec,
    ClearLevels,
    ZoomFit,
    ZoomIn,
    ZoomOut,
    ToggleQueue,
    ToggleNotes,
    PlayPause,
    Repeat,
    Shuffle,
    Mute,
    MaxVol,
    LightTheme,
    DarkTheme,
    OptionsGear,
    AboutInfo,
    ShortcutsKey,
    ReloadApp
}

/// <summary>
/// Colorful multi-layer Microsoft Office / PowerPoint Fluent vector icons ported from WinUI 3 PowerPointTheme.
/// </summary>
public sealed class PptRibbonIcon : Control
{
    public static readonly StyledProperty<PptRibbonIconKind> KindProperty =
        AvaloniaProperty.Register<PptRibbonIcon, PptRibbonIconKind>(nameof(Kind), PptRibbonIconKind.PptLogo);

    public static readonly StyledProperty<double> IconSizeProperty =
        AvaloniaProperty.Register<PptRibbonIcon, double>(nameof(IconSize), 26.0);

    public PptRibbonIconKind Kind
    {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public double IconSize
    {
        get => GetValue(IconSizeProperty);
        set => SetValue(IconSizeProperty, value);
    }

    private static readonly Typeface _uiBold = new("Segoe UI, Microsoft YaHei UI, sans-serif", FontStyle.Normal, FontWeight.Bold);
    private static readonly Typeface _uiItalic = new("Georgia, Segoe UI, serif", FontStyle.Italic, FontWeight.Bold);
    private static readonly Typeface _monoBold = new("Consolas, Segoe UI, monospace", FontStyle.Normal, FontWeight.Bold);

    private static readonly IBrush _orangeGrad = Grad("#FF7A4D", "#C43E1C");
    private static readonly IBrush _blueGrad = Grad("#4AA3FF", "#005EB8");
    private static readonly IBrush _tealGrad = Grad("#34D399", "#0D9488");
    private static readonly IBrush _cyanGrad = Grad("#38BDF8", "#0284C7");
    private static readonly IBrush _amberGrad = Grad("#FBBF24", "#D97706");
    private static readonly IBrush _purpleGrad = Grad("#A78BFA", "#6D28D9");
    private static readonly IBrush _roseGrad = Grad("#FB7185", "#E11D48");
    private static readonly IBrush _slateGrad = Grad("#64748B", "#334155");
    private static readonly IBrush _paperGrad = Grad("#FFFFFF", "#E2E8F0");
    private static readonly IBrush _backDocGrad = Grad("#F8FAFC", "#CBD5E1");
    private static readonly IBrush _whiteSoft = new SolidColorBrush(Color.FromArgb(225, 255, 255, 255));
    private static readonly IBrush _whiteHalf = new SolidColorBrush(Color.FromArgb(145, 255, 255, 255));
    private static readonly IPen _slatePen = new Pen(new SolidColorBrush(Color.FromRgb(100, 116, 139)), 1.6, null, PenLineCap.Round);

    static PptRibbonIcon()
    {
        KindProperty.Changed.AddClassHandler<PptRibbonIcon>((c, _) => c.InvalidateVisual());
        IconSizeProperty.Changed.AddClassHandler<PptRibbonIcon>((c, _) => c.InvalidateMeasure());
    }

    protected override Size MeasureOverride(Size availableSize) => new(IconSize, IconSize);

    private static LinearGradientBrush Grad(string c0, string c1) => new()
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.Parse(c0), 0.0),
            new GradientStop(Color.Parse(c1), 1.0)
        }
    };

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        double size = Math.Min(Bounds.Width, Bounds.Height);
        if (size <= 2) size = IconSize;
        double scale = size / 32.0;

        using var _ = context.PushTransform(Matrix.CreateScale(scale, scale));
        RenderIcon32(context, Kind);
    }

    private static void RenderIcon32(DrawingContext ctx, PptRibbonIconKind kind)
    {
        switch (kind)
        {
            case PptRibbonIconKind.PptLogo:
                ctx.DrawRectangle(_orangeGrad, null, new Rect(3, 3, 26, 26), 6, 6);
                ctx.DrawRectangle(_whiteHalf, null, new Rect(12, 8, 13, 9), 2, 2);
                ctx.DrawRectangle(new SolidColorBrush(Color.Parse("#D04423")), null, new Rect(5, 7, 14, 18), 4, 4);
                DrawGlyph(ctx, "P", 12, 16, 13, Brushes.White, _uiBold);
                break;

            case PptRibbonIconKind.QaSave:
                ctx.DrawRectangle(_blueGrad, null, new Rect(5, 4, 22, 24), 3, 3);
                ctx.DrawRectangle(_paperGrad, null, new Rect(10, 4, 12, 9), 1.5, 1.5);
                ctx.DrawRectangle(new SolidColorBrush(Color.Parse("#1D4ED8")), null, new Rect(17, 6, 3, 6), 1, 1);
                ctx.DrawRectangle(Brushes.White, null, new Rect(8, 16, 16, 10), 1.5, 1.5);
                ctx.DrawRectangle(_blueGrad, null, new Rect(10, 19, 12, 2), 1, 1);
                break;

            case PptRibbonIconKind.QaUndo:
                DrawCurvedArrow(ctx, left: true, _cyanGrad);
                break;

            case PptRibbonIconKind.QaRedo:
                DrawCurvedArrow(ctx, left: false, _cyanGrad);
                break;

            case PptRibbonIconKind.QaSlideshow:
            case PptRibbonIconKind.SlideShowLarge:
                ctx.DrawRectangle(_slateGrad, null, new Rect(3, 5, 26, 2), 1, 1);
                ctx.DrawRectangle(_paperGrad, new Pen(new SolidColorBrush(Color.Parse("#94A3B8")), 1), new Rect(4, 6, 24, 16), 2.5, 2.5);
                ctx.DrawLine(new Pen(new SolidColorBrush(Color.Parse("#64748B")), 2, null, PenLineCap.Round), new Point(16, 22), new Point(16, 27));
                ctx.DrawLine(new Pen(new SolidColorBrush(Color.Parse("#64748B")), 2, null, PenLineCap.Round), new Point(10, 28), new Point(22, 28));
                DrawPlayTriangle(ctx, new Point(13, 10), 8, 9, _orangeGrad);
                break;

            case PptRibbonIconKind.ThemeSunMoon:
                ctx.DrawEllipse(_amberGrad, null, new Point(13, 16), 8, 8);
                ctx.DrawEllipse(_purpleGrad, null, new Point(20, 16), 7, 7);
                break;

            case PptRibbonIconKind.CopyTitle:
                ctx.DrawRectangle(_backDocGrad, null, new Rect(5, 3, 16, 20), 3, 3);
                ctx.DrawRectangle(_orangeGrad, null, new Rect(11, 8, 16, 20), 3, 3);
                DrawGlyph(ctx, "♫", 19, 18, 13, Brushes.White, _uiBold);
                break;

            case PptRibbonIconKind.CopyLyrics:
                ctx.DrawRectangle(_cyanGrad, null, new Rect(4, 5, 16, 21), 3, 3);
                ctx.DrawRectangle(_paperGrad, new Pen(new SolidColorBrush(Color.Parse("#CBD5E1")), 1), new Rect(9, 3, 18, 24), 3, 3);
                ctx.DrawRectangle(_blueGrad, null, new Rect(12, 10, 12, 2.2), 1, 1);
                ctx.DrawRectangle(_cyanGrad, null, new Rect(12, 15, 9, 2.2), 1, 1);
                ctx.DrawRectangle(_blueGrad, null, new Rect(12, 20, 12, 2.2), 1, 1);
                break;

            case PptRibbonIconKind.NextSlide:
                ctx.DrawRectangle(_orangeGrad, null, new Rect(3, 5, 22, 17), 3, 3);
                ctx.DrawRectangle(_whiteSoft, null, new Rect(6, 11, 6, 8), 1.5, 1.5);
                ctx.DrawRectangle(_whiteSoft, null, new Rect(14, 11, 8, 2), 1, 1);
                ctx.DrawRectangle(_whiteHalf, null, new Rect(14, 15, 6, 2), 1, 1);
                ctx.DrawEllipse(_tealGrad, null, new Point(24, 23), 6.5, 6.5);
                DrawGlyph(ctx, "+", 24, 22.5, 11, Brushes.White, _uiBold);
                break;

            case PptRibbonIconKind.PrevSlide:
                ctx.DrawRectangle(_blueGrad, null, new Rect(6, 5, 22, 19), 4, 4);
                DrawPlayTriangleFlipped(ctx, new Point(20, 10), 9, 9, Brushes.White);
                break;

            case PptRibbonIconKind.ResetLayout:
            case PptRibbonIconKind.ReloadApp:
            case PptRibbonIconKind.Rescan:
                ctx.DrawEllipse(_blueGrad, null, new Point(16, 16), 12, 12);
                ctx.DrawEllipse(_paperGrad, null, new Point(16, 16), 8.5, 8.5);
                ctx.DrawRectangle(_orangeGrad, null, new Rect(11, 12, 10, 8), 2, 2);
                break;

            case PptRibbonIconKind.FontIncrease:
                DrawGlyph(ctx, "A", 13, 17, 17, _blueGrad, _uiBold);
                DrawGlyph(ctx, "▲", 25, 11, 9, _blueGrad, _uiBold);
                break;

            case PptRibbonIconKind.FontDecrease:
                DrawGlyph(ctx, "A", 13, 18, 13, _slateGrad, _uiBold);
                DrawGlyph(ctx, "▼", 24, 14, 9, _orangeGrad, _uiBold);
                break;

            case PptRibbonIconKind.Bold:
                DrawGlyph(ctx, "B", 16, 16, 18, _blueGrad, _uiBold);
                break;

            case PptRibbonIconKind.Italic:
                DrawGlyph(ctx, "I", 16, 16, 18, _cyanGrad, _uiItalic);
                break;

            case PptRibbonIconKind.Underline:
                DrawGlyph(ctx, "U", 16, 14, 16, _blueGrad, _uiBold);
                ctx.DrawRectangle(_orangeGrad, null, new Rect(7, 25, 18, 2.5), 1, 1);
                break;

            case PptRibbonIconKind.TextShadow:
                DrawGlyph(ctx, "S", 17.5, 17.5, 17, new SolidColorBrush(Color.FromArgb(95, 100, 116, 139)), _uiBold);
                DrawGlyph(ctx, "S", 15, 15, 17, new SolidColorBrush(Color.Parse("#1E293B")), _uiBold);
                break;

            case PptRibbonIconKind.TextColor:
                DrawGlyph(ctx, "A", 16, 13, 16, new SolidColorBrush(Color.Parse("#1E293B")), _uiBold);
                ctx.DrawRectangle(_orangeGrad, null, new Rect(6, 23, 20, 4), 1.5, 1.5);
                break;

            case PptRibbonIconKind.HighlightColor:
                ctx.DrawRectangle(_amberGrad, null, new Rect(10, 5, 12, 15), 3, 3);
                ctx.DrawRectangle(_amberGrad, null, new Rect(6, 23, 20, 4), 1.5, 1.5);
                break;

            case PptRibbonIconKind.AlignLeft:
                DrawAlignLines(ctx, 0);
                break;
            case PptRibbonIconKind.AlignCenter:
                DrawAlignLines(ctx, 1);
                break;
            case PptRibbonIconKind.AlignRight:
                DrawAlignLines(ctx, 2);
                break;

            case PptRibbonIconKind.Translation:
                ctx.DrawRectangle(_tealGrad, null, new Rect(4, 5, 15, 15), 4, 4);
                DrawGlyph(ctx, "译", 11.5, 12.5, 10, Brushes.White, _uiBold);
                ctx.DrawRectangle(_orangeGrad, null, new Rect(13, 12, 15, 15), 4, 4);
                DrawGlyph(ctx, "音", 20.5, 19.5, 10, Brushes.White, _uiBold);
                break;

            case PptRibbonIconKind.CopyArtist:
                ctx.DrawEllipse(_purpleGrad, null, new Point(16, 11), 6, 6);
                ctx.DrawRectangle(_purpleGrad, null, new Rect(7, 19, 18, 9), 5, 5);
                break;

            case PptRibbonIconKind.CopyMeta:
                ctx.DrawRectangle(_slateGrad, null, new Rect(4, 6, 24, 20), 4, 4);
                DrawGlyph(ctx, "{ }", 16, 16, 12, Brushes.White, _monoBold);
                break;

            case PptRibbonIconKind.CopyTimecode:
                ctx.DrawEllipse(_cyanGrad, null, new Point(16, 16), 12, 12);
                ctx.DrawEllipse(Brushes.White, null, new Point(16, 16), 9, 9);
                ctx.DrawLine(new Pen(new SolidColorBrush(Color.Parse("#0284C7")), 2, null, PenLineCap.Round), new Point(16, 16), new Point(16, 10));
                ctx.DrawLine(new Pen(new SolidColorBrush(Color.Parse("#EA580C")), 2, null, PenLineCap.Round), new Point(16, 16), new Point(21, 18));
                break;

            case PptRibbonIconKind.ResetPeak:
            case PptRibbonIconKind.ClearLevels:
                ctx.DrawRectangle(_roseGrad, null, new Rect(6, 8, 5, 18), 2, 2);
                ctx.DrawRectangle(_amberGrad, null, new Rect(13.5, 5, 5, 21), 2, 2);
                ctx.DrawRectangle(_tealGrad, null, new Rect(21, 11, 5, 15), 2, 2);
                break;

            case PptRibbonIconKind.RefreshLyrics:
                ctx.DrawRectangle(_tealGrad, null, new Rect(5, 4, 22, 24), 4, 4);
                DrawGlyph(ctx, "词", 16, 16, 14, Brushes.White, _uiBold);
                break;

            case PptRibbonIconKind.SyncQueue:
            case PptRibbonIconKind.ToggleQueue:
                ctx.DrawRectangle(_blueGrad, null, new Rect(5, 6, 8, 20), 2, 2);
                ctx.DrawRectangle(_paperGrad, new Pen(new SolidColorBrush(Color.Parse("#94A3B8")), 1), new Rect(14, 6, 13, 20), 2, 2);
                ctx.DrawRectangle(_orangeGrad, null, new Rect(16, 10, 9, 3), 1, 1);
                ctx.DrawRectangle(_slateGrad, null, new Rect(16, 16, 7, 2.5), 1, 1);
                break;

            case PptRibbonIconKind.RealtimeMonitor:
            case PptRibbonIconKind.VstRack:
                ctx.DrawRectangle(_slateGrad, null, new Rect(4, 6, 24, 20), 4, 4);
                ctx.DrawRectangle(_cyanGrad, null, new Rect(7, 10, 18, 4), 1.5, 1.5);
                ctx.DrawRectangle(_amberGrad, null, new Rect(7, 17, 12, 4), 1.5, 1.5);
                break;

            case PptRibbonIconKind.HiResSample:
                ctx.DrawRectangle(_amberGrad, null, new Rect(3, 6, 26, 20), 4, 4);
                DrawGlyph(ctx, "HR", 16, 16, 12, Brushes.White, _uiBold);
                break;

            case PptRibbonIconKind.StereoOut:
                ctx.DrawEllipse(_cyanGrad, null, new Point(12, 16), 8, 8);
                ctx.DrawEllipse(_orangeGrad, null, new Point(20, 16), 8, 8);
                break;

            case PptRibbonIconKind.SpectrumBars:
                ctx.DrawRectangle(_cyanGrad, null, new Rect(5, 15, 4, 12), 1.5, 1.5);
                ctx.DrawRectangle(_blueGrad, null, new Rect(11, 9, 4, 18), 1.5, 1.5);
                ctx.DrawRectangle(_purpleGrad, null, new Rect(17, 6, 4, 21), 1.5, 1.5);
                ctx.DrawRectangle(_roseGrad, null, new Rect(23, 12, 4, 15), 1.5, 1.5);
                break;

            case PptRibbonIconKind.PlayheadPin:
                ctx.DrawRectangle(_roseGrad, null, new Rect(11, 4, 10, 8), 2, 2);
                ctx.DrawLine(new Pen(new SolidColorBrush(Color.Parse("#E11D48")), 2.5, null, PenLineCap.Round), new Point(16, 12), new Point(16, 28));
                break;

            case PptRibbonIconKind.SeekStart:
                ctx.DrawRectangle(_blueGrad, null, new Rect(7, 7, 3, 18), 1, 1);
                DrawPlayTriangleFlipped(ctx, new Point(23, 8), 11, 16, _blueGrad);
                break;

            case PptRibbonIconKind.SeekEnd:
                DrawPlayTriangle(ctx, new Point(7, 8), 11, 16, _blueGrad);
                ctx.DrawRectangle(_blueGrad, null, new Rect(21, 7, 3, 18), 1, 1);
                break;

            case PptRibbonIconKind.Rewind:
                DrawPlayTriangleFlipped(ctx, new Point(16, 9), 9, 14, _cyanGrad);
                DrawPlayTriangleFlipped(ctx, new Point(26, 9), 9, 14, _blueGrad);
                break;

            case PptRibbonIconKind.FastForward:
                DrawPlayTriangle(ctx, new Point(6, 9), 9, 14, _blueGrad);
                DrawPlayTriangle(ctx, new Point(16, 9), 9, 14, _cyanGrad);
                break;

            case PptRibbonIconKind.PluginMgr:
                ctx.DrawRectangle(_purpleGrad, null, new Rect(5, 6, 22, 20), 4, 4);
                DrawGlyph(ctx, "Fx", 16, 16, 13, Brushes.White, _uiBold);
                break;

            case PptRibbonIconKind.FreezeSpec:
                ctx.DrawEllipse(_cyanGrad, null, new Point(16, 16), 11, 11);
                DrawGlyph(ctx, "❄", 16, 16, 14, Brushes.White, _uiBold);
                break;

            case PptRibbonIconKind.ZoomFit:
                ctx.DrawRectangle(_blueGrad, null, new Rect(5, 7, 22, 18), 3, 3);
                ctx.DrawRectangle(_paperGrad, null, new Rect(9, 11, 14, 10), 1.5, 1.5);
                break;

            case PptRibbonIconKind.ZoomIn:
                ctx.DrawEllipse(_cyanGrad, null, new Point(14, 14), 9, 9);
                ctx.DrawEllipse(Brushes.White, null, new Point(14, 14), 6.5, 6.5);
                ctx.DrawLine(_slatePen, new Point(21, 21), new Point(27, 27));
                DrawGlyph(ctx, "+", 14, 13.5, 12, _blueGrad, _uiBold);
                break;

            case PptRibbonIconKind.ZoomOut:
                ctx.DrawEllipse(_slateGrad, null, new Point(14, 14), 9, 9);
                ctx.DrawEllipse(Brushes.White, null, new Point(14, 14), 6.5, 6.5);
                ctx.DrawLine(_slatePen, new Point(21, 21), new Point(27, 27));
                DrawGlyph(ctx, "-", 14, 13.5, 13, _orangeGrad, _uiBold);
                break;

            case PptRibbonIconKind.ToggleNotes:
                ctx.DrawRectangle(_amberGrad, null, new Rect(5, 5, 22, 22), 3, 3);
                ctx.DrawRectangle(Brushes.White, null, new Rect(9, 10, 14, 2.5), 1, 1);
                ctx.DrawRectangle(_whiteSoft, null, new Rect(9, 15, 10, 2.5), 1, 1);
                ctx.DrawRectangle(_whiteSoft, null, new Rect(9, 20, 12, 2.5), 1, 1);
                break;

            case PptRibbonIconKind.PlayPause:
                ctx.DrawEllipse(_orangeGrad, null, new Point(16, 16), 12, 12);
                DrawPlayTriangle(ctx, new Point(13, 10), 9, 12, Brushes.White);
                break;

            case PptRibbonIconKind.Repeat:
                ctx.DrawEllipse(_tealGrad, null, new Point(16, 16), 11, 11);
                DrawGlyph(ctx, "↻", 16, 15.5, 15, Brushes.White, _uiBold);
                break;

            case PptRibbonIconKind.Shuffle:
                ctx.DrawEllipse(_purpleGrad, null, new Point(16, 16), 11, 11);
                DrawGlyph(ctx, "⇄", 16, 15.5, 14, Brushes.White, _uiBold);
                break;

            case PptRibbonIconKind.Mute:
                ctx.DrawRectangle(_roseGrad, null, new Rect(5, 11, 6, 10), 1.5, 1.5);
                DrawPlayTriangleFlipped(ctx, new Point(19, 7), 8, 18, _roseGrad);
                DrawGlyph(ctx, "×", 25, 16, 14, _roseGrad, _uiBold);
                break;

            case PptRibbonIconKind.MaxVol:
                ctx.DrawRectangle(_cyanGrad, null, new Rect(5, 11, 6, 10), 1.5, 1.5);
                DrawPlayTriangleFlipped(ctx, new Point(19, 7), 8, 18, _blueGrad);
                DrawGlyph(ctx, "))", 25, 16, 11, _tealGrad, _uiBold);
                break;

            case PptRibbonIconKind.LightTheme:
                ctx.DrawEllipse(_amberGrad, null, new Point(16, 16), 10, 10);
                ctx.DrawEllipse(new SolidColorBrush(Color.Parse("#FEF3C7")), null, new Point(16, 16), 6, 6);
                break;

            case PptRibbonIconKind.DarkTheme:
                ctx.DrawEllipse(_purpleGrad, null, new Point(16, 16), 10, 10);
                ctx.DrawEllipse(new SolidColorBrush(Color.Parse("#1E1B4B")), null, new Point(19, 13), 7, 7);
                break;

            case PptRibbonIconKind.OptionsGear:
                ctx.DrawEllipse(_slateGrad, null, new Point(16, 16), 11, 11);
                ctx.DrawEllipse(_paperGrad, null, new Point(16, 16), 5, 5);
                break;

            case PptRibbonIconKind.AboutInfo:
                ctx.DrawEllipse(_blueGrad, null, new Point(16, 16), 11.5, 11.5);
                DrawGlyph(ctx, "i", 16, 16, 16, Brushes.White, _uiBold);
                break;

            case PptRibbonIconKind.ShortcutsKey:
                ctx.DrawRectangle(_slateGrad, null, new Rect(4, 7, 24, 18), 4, 4);
                DrawGlyph(ctx, "Ctrl", 16, 16, 9, Brushes.White, _monoBold);
                break;
        }
    }

    private static void DrawAlignLines(DrawingContext ctx, int mode)
    {
        for (int i = 0; i < 3; i++)
        {
            double y = 8 + i * 7;
            double w = i == 1 ? 12 : 20;
            double x = mode switch
            {
                0 => 6,
                1 => 16 - w / 2.0,
                _ => 26 - w
            };
            ctx.DrawRectangle(i == 1 ? _orangeGrad : _blueGrad, null, new Rect(x, y, w, 2.8), 1.2, 1.2);
        }
    }

    private static void DrawCurvedArrow(DrawingContext ctx, bool left, IBrush brush)
    {
        ctx.DrawRectangle(brush, null, new Rect(7, 14, 18, 4), 2, 2);
        if (left)
            DrawPlayTriangleFlipped(ctx, new Point(13, 9), 8, 14, brush);
        else
            DrawPlayTriangle(ctx, new Point(19, 9), 8, 14, brush);
    }

    private static void DrawPlayTriangle(DrawingContext ctx, Point origin, double w, double h, IBrush fill)
    {
        var geom = new StreamGeometry();
        using (var g = geom.Open())
        {
            g.BeginFigure(origin, true);
            g.LineTo(new Point(origin.X + w, origin.Y + h / 2.0));
            g.LineTo(new Point(origin.X, origin.Y + h));
            g.EndFigure(true);
        }
        ctx.DrawGeometry(fill, null, geom);
    }

    private static void DrawPlayTriangleFlipped(DrawingContext ctx, Point rightBase, double w, double h, IBrush fill)
    {
        var geom = new StreamGeometry();
        using (var g = geom.Open())
        {
            g.BeginFigure(rightBase, true);
            g.LineTo(new Point(rightBase.X - w, rightBase.Y + h / 2.0));
            g.LineTo(new Point(rightBase.X, rightBase.Y + h));
            g.EndFigure(true);
        }
        ctx.DrawGeometry(fill, null, geom);
    }

    private static void DrawGlyph(DrawingContext ctx, string text, double cx, double cy, double fontSize, IBrush brush, Typeface typeface)
    {
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, fontSize, brush);
        ctx.DrawText(ft, new Point(cx - ft.Width / 2.0, cy - ft.Height / 2.0));
    }
}
