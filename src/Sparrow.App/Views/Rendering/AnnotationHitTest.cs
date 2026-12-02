using Avalonia;

namespace Sparrow.App.Views.Rendering;

/// <summary>
/// <see cref="IAnnotation"/> 的命中测试：截图的选中判断（NoteEditing.HitTestNote 的
/// 纯几何部分）与演示白板的橡皮共用——「命中规则两处一致」以前靠约定，现在靠同一份代码。
///
/// 第一批覆盖纯几何族（矩形/椭圆/菱形/箭头/直线/画笔）。空心形状靠近边框才算命中、
/// 实心整块可点；文本族的包围盒依赖宿主的排版度量，后续批次再迁。
/// 旋转标注的命中（先把点反旋转回局部坐标）在截图侧接入时补——演示侧无旋转标注。
/// </summary>
internal static class AnnotationHitTest
{
    /// <summary>命中容差：鼠标点到线/边的最大像素距离。</summary>
    private const double Slop = 6;

    public static bool Hit(IAnnotation item, Point point) => item switch
    {
        ShapeAnnotation shape => HitShape(shape, point),
        ArrowAnnotation arrow => DistanceToSegment(point, arrow.From, arrow.To)
            <= arrow.Width / 2 + Slop,
        LineAnnotation line => DistanceToSegment(point, line.From, line.To)
            <= line.Width / 2 + Slop,
        PenAnnotation pen => HitPen(pen, point),
        _ => false
    };

    /// <summary>空心形状靠近边框命中（中间留空给选区/新标注），实心整块可点。</summary>
    private static bool HitShape(ShapeAnnotation shape, Point point)
    {
        var outer = Grow(shape.Rect, shape.Width / 2 + Slop);

        if (shape.Fill != ShapeFill.None)
            return outer.Contains(point);

        var inner = Grow(shape.Rect, -(shape.Width / 2 + Slop));
        return outer.Contains(point)
            && (inner.Width <= 0 || inner.Height <= 0 || !inner.Contains(point));
    }

    private static bool HitPen(PenAnnotation pen, Point point)
    {
        for (var index = 1; index < pen.Points.Count; index++)
        {
            if (DistanceToSegment(point, pen.Points[index - 1], pen.Points[index])
                <= pen.Width / 2 + Slop)
                return true;
        }

        return false;
    }

    private static Rect Grow(Rect rect, double grow) => new(
        rect.X - grow,
        rect.Y - grow,
        rect.Width + grow * 2,
        rect.Height + grow * 2);

    /// <summary>点到线段的最短距离（此前在截图 NoteEditing 与演示 PresenterStroke 各有一份，现统一）。</summary>
    public static double DistanceToSegment(Point point, Point start, Point end)
    {
        var dx = end.X - start.X;
        var dy = end.Y - start.Y;
        var lengthSquared = dx * dx + dy * dy;

        if (lengthSquared < 1e-6)
            return Distance(point, start);

        var t = Math.Clamp(
            ((point.X - start.X) * dx + (point.Y - start.Y) * dy) / lengthSquared, 0, 1);

        return Distance(point, new Point(start.X + t * dx, start.Y + t * dy));
    }

    private static double Distance(Point a, Point b) =>
        Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
