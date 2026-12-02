using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Sparrow.App.Views.Rendering;

/// <summary>
/// 单条标注的自绘控件：<see cref="AnnotationPainter"/> 的宿主。
/// 每条一个控件（而不是全部画进一个层）——保持 <c>NoteLayer.Children</c>
/// 的顺序即 z 序，文本族标注（控件版）可以继续与自绘族交错插入。
///
/// 旋转由控件内的变换矩阵承担（替代控件版的「旋转 Canvas 容器」包装，
/// 中心与角度同源：宿主传入 <see cref="RotationCenter"/> /
/// <see cref="RotationDegrees"/>，值来自 AnnotationGeometry.RotationOf 与
/// NoteRotationCenter）。
/// </summary>
internal sealed class AnnotationItemControl : Control
{
    /// <summary>要画的标注；为空时不渲染。</summary>
    public IAnnotation? Item { get; set; }

    /// <summary>整条标注的旋转角（度）；0 = 不转。</summary>
    public double RotationDegrees { get; set; }

    /// <summary>旋转中心（控件本地坐标 = 选区相对坐标）。</summary>
    public Point RotationCenter { get; set; }

    public override void Render(DrawingContext context)
    {
        if (Item is not { } item)
            return;

        var canvas = new Size(Bounds.Width, Bounds.Height);

        if (Math.Abs(RotationDegrees) <= 0.01)
        {
            AnnotationPainter.Paint(context, item, canvas);
            return;
        }

        // 绕 RotationCenter 旋转：平移到原点 → 旋转 → 平移回去
        var radians = RotationDegrees * Math.PI / 180;
        var matrix = Matrix.CreateTranslation(-RotationCenter.X, -RotationCenter.Y)
            * Matrix.CreateRotation(radians)
            * Matrix.CreateTranslation(RotationCenter.X, RotationCenter.Y);

        using (context.PushTransform(matrix))
            AnnotationPainter.Paint(context, item, canvas);
    }
}
