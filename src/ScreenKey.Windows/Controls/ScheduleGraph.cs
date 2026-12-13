using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ScreenKey.Windows.Schedule;

namespace ScreenKey.Windows.Controls;

/// <summary>
/// Transition graph: X = full duration, smooth bedtime/wake curves between discrete days,
/// horizontal goal/current bedtime lines, vertical "now" marker.
/// </summary>
public class ScheduleGraph : FrameworkElement
{
    public static readonly DependencyProperty PlanProperty =
        DependencyProperty.Register(nameof(Plan), typeof(TransitionPlan), typeof(ScheduleGraph),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty NowDateProperty =
        DependencyProperty.Register(nameof(NowDate), typeof(DateOnly?), typeof(ScheduleGraph),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public TransitionPlan? Plan
    {
        get => (TransitionPlan?)GetValue(PlanProperty);
        set => SetValue(PlanProperty, value);
    }

    public DateOnly? NowDate
    {
        get => (DateOnly?)GetValue(NowDateProperty);
        set => SetValue(NowDateProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var w = ActualWidth;
        var h = ActualHeight;
        if (w < 10 || h < 10 || Plan is null || Plan.Preview.Count == 0)
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xF3, 0xF0, 0xEA)), null, new Rect(0, 0, w, h));
            return;
        }

        var bg = new SolidColorBrush(Color.FromRgb(0xF7, 0xF4, 0xEE));
        dc.DrawRectangle(bg, null, new Rect(0, 0, w, h));

        const double padL = 48, padR = 16, padT = 16, padB = 28;
        var plot = new Rect(padL, padT, Math.Max(1, w - padL - padR), Math.Max(1, h - padT - padB));

        var minutes = Plan.Preview
            .SelectMany(p => new[] { p.LockBedtime.ScheduleMinutes, p.LockWake.ScheduleMinutes })
            .Concat(new[] { Plan.GoalBedtime.ScheduleMinutes, Plan.CurrentBedtime.ScheduleMinutes })
            .ToList();
        var minY = minutes.Min() - 30;
        var maxY = minutes.Max() + 30;
        if (maxY <= minY) maxY = minY + 60;

        double X(double day) => plot.Left + day / Plan.TotalDays * plot.Width;
        double Y(int scheduleMinutes) =>
            plot.Bottom - (scheduleMinutes - minY) / (double)(maxY - minY) * plot.Height;

        var axisPen = new Pen(new SolidColorBrush(Color.FromRgb(0xC8, 0xC0, 0xB4)), 1);
        dc.DrawLine(axisPen, new Point(plot.Left, plot.Bottom), new Point(plot.Right, plot.Bottom));
        dc.DrawLine(axisPen, new Point(plot.Left, plot.Top), new Point(plot.Left, plot.Bottom));

        // Horizontal: current bedtime + goal bedtime
        var currentPen = new Pen(new SolidColorBrush(Color.FromRgb(0x8A, 0x6D, 0x3B)), 1.5) { DashStyle = DashStyles.Dash };
        var goalPen = new Pen(new SolidColorBrush(Color.FromRgb(0x2F, 0x6B, 0x4F)), 1.5) { DashStyle = DashStyles.Dot };
        var yCurrent = Y(Plan.CurrentBedtime.ScheduleMinutes);
        var yGoal = Y(Plan.GoalBedtime.ScheduleMinutes);
        dc.DrawLine(currentPen, new Point(plot.Left, yCurrent), new Point(plot.Right, yCurrent));
        dc.DrawLine(goalPen, new Point(plot.Left, yGoal), new Point(plot.Right, yGoal));

        // Smooth curves through discrete daily points
        var bedPts = Plan.Preview.Select(p => new Point(X(p.DayIndex), Y(p.LockBedtime.ScheduleMinutes))).ToList();
        var wakePts = Plan.Preview.Select(p => new Point(X(p.DayIndex), Y(p.LockWake.ScheduleMinutes))).ToList();
        DrawSmooth(dc, bedPts, new Pen(new SolidColorBrush(Color.FromRgb(0x1F, 0x3A, 0x5F)), 2.2));
        DrawSmooth(dc, wakePts, new Pen(new SolidColorBrush(Color.FromRgb(0xC2, 0x7A, 0x3A)), 2.2));

        // Vertical now
        var now = NowDate ?? DateOnly.FromDateTime(DateTime.Today);
        var dayIndex = Math.Clamp(now.DayNumber - Plan.TransitionStart.DayNumber, 0, Plan.TotalDays);
        var xNow = X(dayIndex);
        var nowPen = new Pen(new SolidColorBrush(Color.FromRgb(0xC4, 0x3C, 0x3C)), 2);
        dc.DrawLine(nowPen, new Point(xNow, plot.Top), new Point(xNow, plot.Bottom));

        var typeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        void Label(string text, Point at, Brush brush)
        {
            var ft = new FormattedText(text, System.Globalization.CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight, typeface, 11, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(ft, at);
        }

        Label("Now", new Point(xNow + 4, plot.Top), new SolidColorBrush(Color.FromRgb(0xC4, 0x3C, 0x3C)));
        Label("Current bed", new Point(plot.Left + 4, yCurrent - 14), new SolidColorBrush(Color.FromRgb(0x8A, 0x6D, 0x3B)));
        Label("Goal bed", new Point(plot.Left + 4, yGoal - 14), new SolidColorBrush(Color.FromRgb(0x2F, 0x6B, 0x4F)));
        Label($"0", new Point(plot.Left, plot.Bottom + 4), Brushes.DimGray);
        Label($"{Plan.Weeks} wk", new Point(plot.Right - 36, plot.Bottom + 4), Brushes.DimGray);
        Label("Bed", new Point(plot.Right - 70, plot.Top + 2), new SolidColorBrush(Color.FromRgb(0x1F, 0x3A, 0x5F)));
        Label("Wake", new Point(plot.Right - 70, plot.Top + 16), new SolidColorBrush(Color.FromRgb(0xC2, 0x7A, 0x3A)));
    }

    private static void DrawSmooth(DrawingContext dc, IReadOnlyList<Point> pts, Pen pen)
    {
        if (pts.Count == 0) return;
        if (pts.Count == 1)
        {
            dc.DrawEllipse(pen.Brush, null, pts[0], 2, 2);
            return;
        }

        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(pts[0], false, false);
            // Catmull-Rom → cubic Bezier segments for smooth rendering between discrete days
            for (var i = 0; i < pts.Count - 1; i++)
            {
                var p0 = pts[Math.Max(i - 1, 0)];
                var p1 = pts[i];
                var p2 = pts[i + 1];
                var p3 = pts[Math.Min(i + 2, pts.Count - 1)];
                var c1 = new Point(p1.X + (p2.X - p0.X) / 6.0, p1.Y + (p2.Y - p0.Y) / 6.0);
                var c2 = new Point(p2.X - (p3.X - p1.X) / 6.0, p2.Y - (p3.Y - p1.Y) / 6.0);
                ctx.BezierTo(c1, c2, p2, true, false);
            }
        }
        geo.Freeze();
        dc.DrawGeometry(null, pen, geo);
    }
}
