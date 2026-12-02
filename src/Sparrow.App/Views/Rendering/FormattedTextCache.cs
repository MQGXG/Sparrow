using System.Globalization;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Media;

namespace Sparrow.App.Views.Rendering;

/// <summary>
/// 排版结果缓存（snow-shot 引擎 <c>CachedSceneEntry</c> 的极简版）：
/// <see cref="FormattedText"/> 的字体测量与整形昂贵，逐帧重建会卡——
/// 按标注实例缓存一份。
///
/// 键的语义：<see cref="IAnnotation"/> 全族是不可变 record，
/// 「实例引用 = 内容身份」（含颜色）——<c>with</c> 出的新实例天然是新条目，
/// 被替换的旧实例由弱表交给 GC 回收，无需失效协议。
/// （这是「(元素, revision) 键缓存」在有 GC 的托管语言里的免费版本。）
/// </summary>
internal static class FormattedTextCache
{
    private static readonly ConditionalWeakTable<TextAnnotation, FormattedText> Cache = new();

    /// <summary>取文字标注的排版结果（命中缓存或整形一次）。</summary>
    public static FormattedText Get(TextAnnotation text) =>
        Cache.GetValue(text, static t => new FormattedText(
            t.Text,
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            TypefaceOf(t),
            t.FontSize,
            new SolidColorBrush(Color.FromUInt32(t.Color))));

    private static Typeface TypefaceOf(TextAnnotation text) => new(
        string.IsNullOrWhiteSpace(text.FontFamily)
            ? FontFamily.Default
            : new FontFamily(text.FontFamily),
        text.Italic ? FontStyle.Italic : FontStyle.Normal,
        text.Bold ? FontWeight.Bold : FontWeight.Normal);
}
