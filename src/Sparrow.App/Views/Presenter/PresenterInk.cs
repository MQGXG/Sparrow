using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Sparrow.App.Views.Presenter;

/// <summary>白板当前工具。</summary>
public enum PresenterTool
{
    Pen,
    Rectangle,
    Arrow,
    Eraser
}

/// <summary>
/// 白板上的一笔。只保留演示需要的几种：画笔、矩形、箭头。
///
/// 故意不复用截图标注的 <c>IAnnotation</c>：那套是给图片标注设计的，
/// 渲染与 CaptureWindow 的 NoteLayer 耦合；白板用独立的简化模型，互不影响。
/// </summary>
internal abstract record PresenterStroke(Color Color, double Width)
{
    /// <summary>画到控件上；每次重绘都会调用。</summary>
    public abstract void Draw(DrawingContext context);

    /// <summary>橡皮擦命中：点到图元的最短距离在容差内。</summary>
    public abstract bool HitTest(Point point, double tolerance);

    protected static double DistanceToSegment(Point point, Point start, Point end)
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

    protected static double Distance(Point a, Point b) =>
        Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    protected Pen CreatePen() =>
        new(new SolidColorBrush(Color), Width,
            lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
}

/// <summary>自由画笔。</summary>
internal sealed record PenStroke(
    IReadOnlyList<Point> Points,
    Color Color,
    double Width) : PresenterStroke(Color, Width)
{
    public override void Draw(DrawingContext context)
    {
        if (Points.Count < 2)
            return;

        var geometry = new StreamGeometry();

        using (var path = geometry.Open())
        {
            path.BeginFigure(Points[0], isFilled: false);

            for (var index = 1; index < Points.Count; index++)
                path.LineTo(Points[index]);

            path.EndFigure(false);
        }

        context.DrawGeometry(null, CreatePen(), geometry);
    }

    public override bool HitTest(Point point, double tolerance)
    {
        var limit = tolerance + Width / 2;

        for (var index = 1; index < Points.Count; index++)
        {
            if (DistanceToSegment(point, Points[index - 1], Points[index]) <= limit)
                return true;
        }

        return false;
    }
}

/// <summary>矩形框。</summary>
internal sealed record RectStroke(
    Rect Bounds,
    Color Color,
    double Width) : PresenterStroke(Color, Width)
{
    public override void Draw(DrawingContext context) =>
        context.DrawRectangle(null, CreatePen(), Bounds);

    public override bool HitTest(Point point, double tolerance)
    {
        var limit = tolerance + Width / 2;

        var topLeft = Bounds.TopLeft;
        var topRight = Bounds.TopRight;
        var bottomLeft = Bounds.BottomLeft;
        var bottomRight = Bounds.BottomRight;

        return DistanceToSegment(point, topLeft, topRight) <= limit
            || DistanceToSegment(point, topRight, bottomRight) <= limit
            || DistanceToSegment(point, bottomRight, bottomLeft) <= limit
            || DistanceToSegment(point, bottomLeft, topLeft) <= limit;
    }
}

/// <summary>箭头：一条线 + 头部两笔。</summary>
internal sealed record ArrowStroke(
    Point Start,
    Point End,
    Color Color,
    double Width) : PresenterStroke(Color, Width)
{
    private const double HeadLength = 16;
    private const double HeadAngle = 0.45;

    public override void Draw(DrawingContext context)
    {
        var pen = CreatePen();
        context.DrawLine(pen, Start, End);

        var angle = Math.Atan2(End.Y - Start.Y, End.X - Start.X);

        var left = new Point(
            End.X - HeadLength * Math.Cos(angle - HeadAngle),
            End.Y - HeadLength * Math.Sin(angle - HeadAngle));

        var right = new Point(
            End.X - HeadLength * Math.Cos(angle + HeadAngle),
            End.Y - HeadLength * Math.Sin(angle + HeadAngle));

        context.DrawLine(pen, End, left);
        context.DrawLine(pen, End, right);
    }

    public override bool HitTest(Point point, double tolerance)
    {
        var limit = tolerance + Width / 2;

        if (DistanceToSegment(point, Start, End) <= limit)
            return true;

        var angle = Math.Atan2(End.Y - Start.Y, End.X - Start.X);

        var left = new Point(
            End.X - HeadLength * Math.Cos(angle - HeadAngle),
            End.Y - HeadLength * Math.Sin(angle - HeadAngle));

        var right = new Point(
            End.X - HeadLength * Math.Cos(angle + HeadAngle),
            End.Y - HeadLength * Math.Sin(angle + HeadAngle));

        return DistanceToSegment(point, End, left) <= limit
            || DistanceToSegment(point, End, right) <= limit;
    }
}

/// <summary>
/// 白板画布：持有全部笔迹并负责重绘。
/// 用自定义控件而不是一堆 Avalonia Shape：笔画多时逐条创建控件会明显拖慢。
/// </summary>
internal sealed class InkSurface : Control
{
    private readonly List<PresenterStroke> _strokes = [];

    public IReadOnlyList<PresenterStroke> Strokes => _strokes;

    public PresenterStroke? Pending { get; private set; }

    public void Add(PresenterStroke stroke)
    {
        _strokes.Add(stroke);
        InvalidateVisual();
    }

    public bool Remove(PresenterStroke stroke)
    {
        if (!_strokes.Remove(stroke))
            return false;

        InvalidateVisual();
        return true;
    }

    public void Clear()
    {
        _strokes.Clear();
        Pending = null;
        InvalidateVisual();
    }

    public void SetPending(PresenterStroke? stroke)
    {
        Pending = stroke;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        foreach (var stroke in _strokes)
            stroke.Draw(context);

        Pending?.Draw(context);
    }
}
