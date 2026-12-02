using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Sparrow.App.Views.Rendering;

namespace Sparrow.App.Views.Presenter;

/// <summary>白板当前工具。</summary>
public enum PresenterTool
{
    Pen,
    Rectangle,
    Arrow,
    Eraser,
    /// <summary>荧光笔：半透明高亮（学 WinShun 的 Marker）。</summary>
    Marker,
    /// <summary>椭圆：模型统一后免费获得（ShapeAnnotation Ellipse）。</summary>
    Ellipse,
    /// <summary>直线：模型统一后免费获得（LineAnnotation）。</summary>
    Line
}

/// <summary>撤销条目类型。</summary>
internal enum HistoryKind
{
    /// <summary>新增了一笔（撤销=删除）。</summary>
    Add,
    /// <summary>擦掉了一笔（撤销=恢复）。</summary>
    Erase
}

/// <summary>
/// 跨屏共享的撤销栈（学 WinShun 的 m_changed/m_undone 全局时间线）：
/// 条目带 Owner 窗口，在 A 屏画、切到 B 屏按 Ctrl+Z，撤的是最近一笔
/// （无论哪屏）。单窗测试不注入时窗口自建私有实例，行为同各自栈。
/// </summary>
internal sealed class PresenterHistory
{
    private readonly Stack<(PresenterWindow Owner, HistoryKind Kind, IAnnotation Annotation)> _undo = new();
    private readonly Stack<(PresenterWindow Owner, HistoryKind Kind, IAnnotation Annotation)> _redo = new();

    public void PushAdd(PresenterWindow owner, IAnnotation annotation)
    {
        _undo.Push((owner, HistoryKind.Add, annotation));
        _redo.Clear();
    }

    public void PushErase(PresenterWindow owner, IAnnotation annotation)
    {
        _undo.Push((owner, HistoryKind.Erase, annotation));
        _redo.Clear();
    }

    public void Undo()
    {
        if (_undo.Count == 0)
            return;

        var (owner, kind, annotation) = _undo.Pop();

        if (kind == HistoryKind.Add)
            owner.RemoveStroke(annotation);
        else
            owner.AddStroke(annotation);

        _redo.Push((owner, kind, annotation));
    }

    public void Redo()
    {
        if (_redo.Count == 0)
            return;

        var (owner, kind, annotation) = _redo.Pop();

        if (kind == HistoryKind.Add)
            owner.AddStroke(annotation);
        else
            owner.RemoveStroke(annotation);

        _undo.Push((owner, kind, annotation));
    }

    /// <summary>
    /// 剔除某屏的全部条目（清屏/复位时）：该屏的墨迹已删，条目不可恢复；
    /// 其他屏的撤销能力不受影响（对齐原来各屏独立栈时的清空语义）。
    /// </summary>
    public void RemoveOwner(PresenterWindow owner)
    {
        FilterStack(_undo, owner);
        FilterStack(_redo, owner);
    }

    private static void FilterStack(
        Stack<(PresenterWindow Owner, HistoryKind Kind, IAnnotation Annotation)> stack,
        PresenterWindow owner)
    {
        if (!stack.Any(entry => ReferenceEquals(entry.Owner, owner)))
            return;

        var kept = stack
            .Where(entry => !ReferenceEquals(entry.Owner, owner))
            .Reverse()
            .ToArray();

        stack.Clear();

        foreach (var entry in kept)
            stack.Push(entry);
    }
}

/// <summary>
/// 白板画布：持有全部标注并负责重绘。
/// 用自定义控件而不是一堆 Avalonia Shape：笔画多时逐条创建控件会明显拖慢。
/// 渲染走共享的 <see cref="AnnotationPainter"/>（截图预览层同款）——
/// 两边画法一处定义，不允许各自漂移。
///
/// 模型曾是一套独立的 <c>PresenterStroke</c> 简化记录；模型统一（IAnnotation）
/// 后退役：标注一处定义，演示免费获得截图的全部纯几何标注（椭圆、直线……）。
/// </summary>
internal sealed class InkSurface : Control
{
    private readonly List<IAnnotation> _strokes = [];

    public IReadOnlyList<IAnnotation> Strokes => _strokes;

    public IAnnotation? Pending { get; private set; }

    public void Add(IAnnotation stroke)
    {
        _strokes.Add(stroke);
        InvalidateVisual();
    }

    public bool Remove(IAnnotation stroke)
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

    public void SetPending(IAnnotation? stroke)
    {
        Pending = stroke;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var canvas = new Size(Bounds.Width, Bounds.Height);

        foreach (var stroke in _strokes)
            AnnotationPainter.Paint(context, stroke, canvas);

        if (Pending is not null)
            AnnotationPainter.Paint(context, Pending, canvas);
    }
}
