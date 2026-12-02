using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace Sparrow.App.Views.Presenter;

/// <summary>
/// 激光笔尾迹（学 WinShun 的 LaserTrail）：新点满宽，旧点随年龄锥形收缩、
/// 到期消失（600ms）。不透明红点叠加——自交处不变深。
///
/// 自绘控件而不是每点一个 Ellipse：几十个点逐帧改 Width 的布局成本
/// 远高于一次 InvalidateVisual。
/// 指针圆点（不动时也显示）由 PresenterWindow 的 LaserDot 负责，本控件只管尾迹。
/// </summary>
internal sealed class LaserTrail : Control
{
    /// <summary>尾迹寿命（学 WinShun 的 600ms）。</summary>
    public const double LifetimeMs = 600;

    /// <summary>点位上限：只影响内存，超长拖尾本来就被过期淘汰。</summary>
    public const int MaxPoints = 128;

    private const double MaxDotDiameter = 10;
    private static readonly Color TrailColor = Color.Parse("#FFFF2D2D");

    private readonly List<(Point Position, long Timestamp)> _points = [];
    private readonly DispatcherTimer _timer;

    public LaserTrail()
    {
        IsHitTestVisible = false;

        // 点不移动也在老化：需要一个低频时钟驱动重绘
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
        _timer.Tick += (_, _) => InvalidateVisual();
    }

    /// <summary>激光笔开/关：开关时钟并清掉旧尾迹。</summary>
    public void SetActive(bool active)
    {
        _points.Clear();
        InvalidateVisual();

        if (active)
            _timer.Start();
        else
            _timer.Stop();
    }

    public void AddPoint(Point position)
    {
        _points.Add((position, Stopwatch.GetTimestamp()));

        // 防御性上限：正常情况下过期淘汰早于达到上限
        if (_points.Count > MaxPoints)
            _points.RemoveRange(0, _points.Count - MaxPoints);
    }

    /// <summary>当前尾迹点数（测试探针）。</summary>
    internal int ActivePointCount => _points.Count;

    public override void Render(DrawingContext context)
    {
        if (_points.Count == 0)
            return;

        var now = Stopwatch.GetTimestamp();
        var lifetimeTicks = Stopwatch.Frequency * LifetimeMs / 1000;

        // 从旧到新画：新点在最上层
        for (var index = 0; index < _points.Count; )
        {
            var (position, timestamp) = _points[index];
            var age = now - timestamp;

            if (age >= lifetimeTicks)
            {
                _points.RemoveAt(index);
                continue;
            }

            // 锥形：新点满宽，旧点按剩余生命收缩到零
            var remaining = 1.0 - (double)age / lifetimeTicks;
            var diameter = MaxDotDiameter * remaining;

            if (diameter > 0.5)
            {
                var radius = diameter / 2;
                context.DrawEllipse(
                    new SolidColorBrush(TrailColor),
                    null,
                    new Rect(position.X - radius, position.Y - radius, diameter, diameter));
            }

            index++;
        }
    }
}
