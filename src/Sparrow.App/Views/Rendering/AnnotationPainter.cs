using Avalonia;
using Avalonia.Media;

namespace Sparrow.App.Views.Rendering;

/// <summary>
/// <see cref="IAnnotation"/> → <see cref="DrawingContext"/> 的实时自绘渲染器：
/// 截图预览层与演示白板共用的中间层（对应 WinShun 的 AnnotationCanvas 渲染职责、
/// snow-shot 引擎的 rendering 层——这里是 Sparrow 量级的极简版）。
///
/// 视觉参数（颜色/线宽/虚线/圆角）逐值对齐 <c>CaptureWindow.Preview</c> 的控件版
/// （AddPreviewShape），两处渲染不允许各自漂移。
///
/// 第一批覆盖纯几何族：矩形 / 圆角矩形 / 椭圆 / 菱形 / 箭头 / 直线 / 画笔。
/// 需要底图像素的（马赛克 / 放大镜）不进本层——live desktop 上没有静态底图；
/// 文本族（文字 / 序号 / 气泡 / 水印 / 测距标签）后续批次。
/// </summary>
internal static partial class AnnotationPainter
{
    /// <summary>
    /// 画一条标注。坐标语义与控件版一致：相对宿主画布左上角的 DIP。
    /// <paramref name="canvas"/> 是宿主画布尺寸（聚光灯整层压暗时挖洞的外框）。
    /// </summary>
    public static void Paint(DrawingContext context, IAnnotation item, Size canvas)
    {
        switch (item)
        {
            case ShapeAnnotation { Diamond: true } shape:
                PaintDiamond(context, shape);
                break;

            case ShapeAnnotation { Ellipse: true } shape:
                PaintEllipse(context, shape);
                break;

            case ShapeAnnotation shape:
                PaintRectangle(context, shape);
                break;

            case ArrowAnnotation arrow:
                PaintArrow(context, arrow);
                break;

            case LineAnnotation line:
                PaintLine(context, line, line.From, line.To);
                break;

            case PenAnnotation { Points.Count: >= 2 } pen:
                PaintPen(context, pen);
                break;

            case TextAnnotation text:
                PaintText(context, text);
                break;
        }
    }

    /// <summary>
    /// 本渲染器是否支持该标注：宿主（截图 NoteLayer）据此决定走自绘还是旧的控件路径。
    /// 手绘（Sketch/Rough）风格不在此列——抖动几何仍是控件版（TryAddSketchPreview）。
    /// </summary>
    public static bool IsPaintable(IAnnotation item) => item switch
    {
        ShapeAnnotation => true,
        ArrowAnnotation => true,
        LineAnnotation => true,
        TextAnnotation => true,
        PenAnnotation { Style: LineStyle.Neat, Points.Count: >= 2 } => true,
        _ => false
    };

    /// <summary>菱形：四点折线闭合（点序与 <see cref="AnnotationStyle.DiamondPoints"/> 一致）。</summary>
    private static void PaintDiamond(DrawingContext context, ShapeAnnotation shape)
    {
        var points = AnnotationStyle.DiamondPoints(shape.Rect);
        if (points.Length < 3)
            return;

        context.DrawGeometry(
            ShapeFillBrush(shape),
            CreatePen(shape.Color, shape.Width, shape.Opacity, shape.Dash),
            PolylineGeometry(points, close: true));
    }
    /// <summary>椭圆：矩形内切（圆角矩形/椭圆的控件版语义）。</summary>
    private static void PaintEllipse(DrawingContext context, ShapeAnnotation shape)
    {
        var rect = shape.Rect;
        if (rect.Width <= 0 || rect.Height <= 0)
            return;

        var center = new Point(rect.X + rect.Width / 2, rect.Y + rect.Height / 2);
        context.DrawEllipse(
            ShapeFillBrush(shape),
            CreatePen(shape.Color, shape.Width, shape.Opacity, shape.Dash),
            center,
            rect.Width / 2,
            rect.Height / 2);
    }

    /// <summary>矩形（可圆角）：Radius 同时用于 X/Y，与控件版一致。</summary>
    private static void PaintRectangle(DrawingContext context, ShapeAnnotation shape)
    {
        var rect = shape.Rect;
        if (rect.Width <= 0 || rect.Height <= 0)
            return;

        context.DrawGeometry(
            ShapeFillBrush(shape),
            CreatePen(shape.Color, shape.Width, shape.Opacity, shape.Dash),
            new RectangleGeometry(rect, shape.Radius, shape.Radius));
    }

    /// <summary>箭头：线身 + 头部两笔（几何与 <see cref="ArrowGeometry.Head"/> 一致）。</summary>
    private static void PaintArrow(DrawingContext context, ArrowAnnotation arrow)
    {
        var pen = CreatePen(arrow.Color, arrow.Width, arrow.Opacity, arrow.Dash);

        context.DrawLine(pen, arrow.From, arrow.To);

        var (left, right) = ArrowGeometry.Head(
            arrow.From, arrow.To, Math.Max(8, arrow.Width * 3.5));
        context.DrawLine(pen, arrow.To, left);
        context.DrawLine(pen, arrow.To, right);
    }

    /// <summary>直线：只有线身。</summary>
    private static void PaintLine(DrawingContext context, LineAnnotation line) =>
        PaintLine(context, line, line.From, line.To);

    private static void PaintLine(
        DrawingContext context, LineAnnotation line, Point from, Point to)
    {
        var pen = CreatePen(line.Color, line.Width, line.Opacity, line.Dash);
        context.DrawLine(pen, from, to);
    }

    /// <summary>自由画笔：折线（手绘 Sketch/Rough 样式的抖动几何在宿主创建标注时已应用）。</summary>
    private static void PaintPen(DrawingContext context, PenAnnotation pen)
    {
        context.DrawGeometry(
            null,
            CreatePen(pen.Color, pen.Width, pen.Opacity, pen.Dash),
            PolylineGeometry(pen.Points, close: false));
    }

    /// <summary>
    /// 文字标注：排版走 <see cref="FormattedTextCache"/>（测量/整形昂贵）。
    /// 对齐与背景框用导出端的数学（真实宽度切换锚点）——控件版的估宽近似
    /// 本来就是预览≠导出的偏差来源，这里直接统一到导出语义。
    /// 框顶 = Origin.Y - FontSize（控件版语义）；背景框含 0.25 字号下探（导出端语义）。
    /// </summary>
    private static void PaintText(DrawingContext context, TextAnnotation text)
    {
        var formatted = FormattedTextCache.Get(text);

        // 对齐：真实宽度切换锚点，Origin 始终是左基准点（导出端同构）
        var width = formatted.Width;
        var left = text.Origin.X - (text.Align switch
        {
            TextAlign.Center => width / 2,
            TextAlign.Right => width,
            _ => 0.0
        });
        var top = text.Origin.Y - text.FontSize;

        if (text.BackgroundColor != 0)
        {
            var background = new Rect(
                text.Origin.X - AnnotationText.PaddingX,
                text.Origin.Y - text.FontSize - AnnotationText.PaddingY,
                width + AnnotationText.PaddingX * 2,
                text.FontSize * 1.25 + AnnotationText.PaddingY * 2);

            context.DrawGeometry(
                new SolidColorBrush(Color.FromUInt32(text.BackgroundColor)),
                null,
                new RectangleGeometry(background, 3, 3));
        }

        context.DrawText(formatted, new Point(left, top));
    }

    /// <summary>预览/演示层的填充画刷：斜线/交叉斜线退化为半透明纯色（与控件版一致）。</summary>
    private static IBrush? ShapeFillBrush(ShapeAnnotation shape) =>
        shape.Fill == ShapeFill.None
            ? null
            : new SolidColorBrush(
                Color.FromUInt32(AnnotationStyle.FillColor(shape.Color, shape.FillColor)),
                AnnotationStyle.FillAlpha(shape.Fill, shape.Opacity));

    private static Pen CreatePen(uint color, double width, double opacity, LineDash dash)
    {
        // 虚线数组以线宽为单位（与控件版 ApplyDash 一致）；手绘笔触退化为实线
        DashStyle? dashes = dash switch
        {
            LineDash.Dot => new DashStyle([0.1, 1.8], 0),
            LineDash.Dash => new DashStyle([3, 2], 0),
            _ => null
        };

        return new Pen(
            new SolidColorBrush(Color.FromUInt32(color), opacity),
            width,
            dashes,
            lineCap: PenLineCap.Round,
            lineJoin: PenLineJoin.Round);
    }

    private static StreamGeometry PolylineGeometry(IReadOnlyList<Point> points, bool close)
    {
        var geometry = new StreamGeometry();

        using (var path = geometry.Open())
        {
            path.BeginFigure(points[0], isFilled: close);

            for (var index = 1; index < points.Count; index++)
                path.LineTo(points[index]);

            path.EndFigure(close);
        }

        return geometry;
    }
}
