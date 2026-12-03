namespace Sparrow.App.Services;

/// <summary>公式结果的复制格式。枚举值与下拉框顺序一致。</summary>
public enum FormulaCopyFormat
{
    Latex = 0,
    Markdown = 1,
    Word = 2
}

/// <summary>一次复制的内容，以及是否从目标格式回退到了 LaTeX。</summary>
public readonly record struct FormulaCopyText(string Text, bool FellBack);

/// <summary>
/// 公式识别结果的复制格式。
///
/// 截图里的公式窗口和工具台的结果区共用这一份规则：两边各自拼字符串很容易
/// 一边加了 Markdown 包裹、另一边忘了，用户复制出来的东西就跟着入口变。
/// </summary>
internal static class FormulaCopyFormatter
{
    /// <summary>下拉框选项，顺序与 <see cref="FormulaCopyFormat"/> 一致。</summary>
    public static IReadOnlyList<string> Labels { get; } = ["LaTeX", "Markdown", "Word (MathML)"];

    /// <summary>MathML 转换失败时给用户的说明（不是错误，复制本身仍然成功）。</summary>
    public const string WordFallbackNotice = "这条公式含 Word 模式不支持的写法，已改为复制 LaTeX";

    public static string ButtonLabel(FormulaCopyFormat format) => format switch
    {
        FormulaCopyFormat.Markdown => "复制 Markdown",
        FormulaCopyFormat.Word => "复制 Word",
        _ => "复制 LaTeX"
    };

    /// <summary>
    /// 按目标格式生成复制文本。Word 模式依赖 <see cref="FormulaMathML"/> 的覆盖范围，
    /// 遇到矩阵、对齐环境等不支持的写法时回退 LaTeX，并把 <c>FellBack</c> 置为 true，
    /// 由界面告诉用户「为什么粘到 Word 里是文本」。
    /// </summary>
    public static FormulaCopyText Format(string latex, FormulaCopyFormat format)
    {
        switch (format)
        {
            case FormulaCopyFormat.Markdown:
                return new FormulaCopyText($"$$\n{latex}\n$$", FellBack: false);

            case FormulaCopyFormat.Word:
                var mathml = FormulaMathML.Convert(latex);
                return mathml is null
                    ? new FormulaCopyText(latex, FellBack: true)
                    : new FormulaCopyText(mathml, FellBack: false);

            default:
                return new FormulaCopyText(latex, FellBack: false);
        }
    }
}
