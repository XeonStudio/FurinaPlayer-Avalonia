using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using FurinaPlayer.Avalonia.Services;
using FurinaPlayer.Avalonia.ViewModels;

namespace FurinaPlayer.Avalonia.Controls;

/// <summary>
/// 纯音听力图 (Audiogram) 临床曲线控件：
/// 纵轴 -10 .. 90 dB HL（越靠上越敏锐），横轴 125 Hz .. 16 kHz，
/// 分别绘制 × 左耳 (L) 与 ○ 右耳 (R) 实测/默认听阈曲线。
/// </summary>
public sealed class AudiogramChartControl : Control
{
    private IReadOnlyList<HearingFrequencyRecord>? _records;

    private static readonly IPen LightGridPen = new Pen(new SolidColorBrush(Color.FromArgb(30, 15, 23, 42)), 1.0);
    private static readonly IPen DarkGridPen = new Pen(new SolidColorBrush(Color.FromArgb(34, 255, 255, 255)), 1.0);
    private static readonly IBrush LightLabelBrush = new SolidColorBrush(Color.FromArgb(200, 100, 116, 139));
    private static readonly IBrush DarkLabelBrush = new SolidColorBrush(Color.FromArgb(180, 148, 163, 184));
    private static readonly IBrush NormalZoneBrush = new SolidColorBrush(Color.FromArgb(22, 16, 185, 129));
    private static readonly IPen LeftPen = new Pen(new SolidColorBrush(Color.FromArgb(255, 59, 130, 246)), 2.0, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
    private static readonly IPen RightPen = new Pen(new SolidColorBrush(Color.FromArgb(255, 239, 68, 68)), 2.0, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
    private static readonly Typeface MonoTypeface = new Typeface("Consolas, Segoe UI");

    public void BindRecords(IReadOnlyList<HearingFrequencyRecord>? records)
    {
        _records = records;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        double w = Bounds.Width;
        double h = Bounds.Height;
        if (w <= 40 || h <= 40) return;

        bool isLight = ThemeService.IsLightTheme;
        IPen gridPen = isLight ? LightGridPen : DarkGridPen;
        IBrush labelBrush = isLight ? LightLabelBrush : DarkLabelBrush;

        double left = 42.0;
        double right = 18.0;
        double top = 14.0;
        double bottom = 26.0;
        var plot = new Rect(left, top, Math.Max(1.0, w - left - right), Math.Max(1.0, h - top - bottom));
        if (plot.Width <= 10 || plot.Height <= 10) return;

        // Shade normal clinical hearing zone (-10 .. 25 dB HL)
        double yNormTop = DbToY(-10.0, plot);
        double yNormBot = DbToY(25.0, plot);
        context.DrawRectangle(NormalZoneBrush, null, new Rect(plot.X, yNormTop, plot.Width, Math.Max(0, yNormBot - yNormTop)));

        // Horizontal dB HL lines (-10, 0, 20, 40, 60, 80, 90)
        double[] dbs = { -10, 0, 20, 40, 60, 80, 90 };
        foreach (double db in dbs)
        {
            double y = DbToY(db, plot);
            context.DrawLine(gridPen, new Point(plot.X, y), new Point(plot.Right, y));
            var ft = new FormattedText(db.ToString("0", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MonoTypeface, 10, labelBrush);
            context.DrawText(ft, new Point(Math.Max(2, plot.X - ft.Width - 6), y - ft.Height * 0.5));
        }

        var records = _records;
        int n = records?.Count ?? 9;
        if (n <= 1) return;

        var leftPts = new List<Point>();
        var rightPts = new List<Point>();

        for (int i = 0; i < n; i++)
        {
            double x = plot.X + (double)i / (n - 1) * plot.Width;
            context.DrawLine(gridPen, new Point(x, plot.Y), new Point(x, plot.Bottom));

            if (records != null && i < records.Count)
            {
                var rec = records[i];
                string fLbl = rec.FrequencyHz >= 1000.0 ? $"{rec.FrequencyHz / 1000.0:0.#}k" : $"{rec.FrequencyHz:0}";
                var ft = new FormattedText(fLbl, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MonoTypeface, 10, labelBrush);
                context.DrawText(ft, new Point(Math.Clamp(x - ft.Width * 0.5, plot.X, plot.Right - ft.Width), plot.Bottom + 5));

                double lVal = rec.LeftThresholdDbHl ?? 15.0;
                double rVal = rec.RightThresholdDbHl ?? 15.0;
                leftPts.Add(new Point(x, DbToY(lVal, plot)));
                rightPts.Add(new Point(x, DbToY(rVal, plot)));
            }
        }

        // Draw Left Ear (× blue) and Right Ear (○ red)
        DrawPolyline(context, LeftPen, leftPts);
        DrawPolyline(context, RightPen, rightPts);

        foreach (var pt in leftPts)
        {
            const double r = 4.0;
            context.DrawLine(LeftPen, new Point(pt.X - r, pt.Y - r), new Point(pt.X + r, pt.Y + r));
            context.DrawLine(LeftPen, new Point(pt.X + r, pt.Y - r), new Point(pt.X - r, pt.Y + r));
        }

        IBrush centerFill = isLight ? Brushes.White : Brush.Parse("#182032");
        foreach (var pt in rightPts)
        {
            context.DrawEllipse(centerFill, RightPen, pt, 4.2, 4.2);
        }
    }

    private static double DbToY(double dbHl, Rect plot)
    {
        double clamped = Math.Clamp(dbHl, -10.0, 90.0);
        double t = (clamped - (-10.0)) / 100.0;
        return plot.Y + t * plot.Height;
    }

    private static void DrawPolyline(DrawingContext context, IPen pen, IReadOnlyList<Point> pts)
    {
        if (pts.Count < 2) return;
        var geom = new StreamGeometry();
        using (var ctx = geom.Open())
        {
            ctx.BeginFigure(pts[0], false);
            for (int i = 1; i < pts.Count; i++) ctx.LineTo(pts[i]);
            ctx.EndFigure(false);
        }
        context.DrawGeometry(null, pen, geom);
    }
}
