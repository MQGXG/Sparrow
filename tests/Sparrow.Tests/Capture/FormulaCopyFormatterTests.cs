using Shouldly;
using Sparrow.App.Services;
using Xunit;

namespace Sparrow.Tests.Capture;

/// <summary>
/// 公式复制格式：截图里的公式窗口与工具台结果区共用这一份规则，
/// 所以格式的边界（含回退）在这里断言一次就够。
/// </summary>
public sealed class FormulaCopyFormatterTests
{
    [Fact]
    public void LaTeX原样输出()
    {
        var copy = FormulaCopyFormatter.Format(@"\frac{a}{b}", FormulaCopyFormat.Latex);

        copy.Text.ShouldBe(@"\frac{a}{b}");
        copy.FellBack.ShouldBeFalse();
    }

    [Fact]
    public void Markdown用公式块包裹()
    {
        var copy = FormulaCopyFormatter.Format("x^2", FormulaCopyFormat.Markdown);

        copy.Text.ShouldBe("$$\nx^2\n$$");
        copy.FellBack.ShouldBeFalse();
    }

    [Fact]
    public void Word输出MathML()
    {
        var copy = FormulaCopyFormatter.Format(@"\frac{a}{b}", FormulaCopyFormat.Word);

        copy.Text.ShouldStartWith("<math");
        copy.Text.ShouldContain("<mfrac>");
        copy.FellBack.ShouldBeFalse();
    }

    /// <summary>
    /// 矩阵这类写法 MathML 转换器不支持：必须原样给 LaTeX 并标记回退，
    /// 让界面能解释「为什么粘到 Word 里是文本」。
    /// </summary>
    [Fact]
    public void Word不支持的写法回退LaTeX并标记()
    {
        const string latex = @"\begin{pmatrix}a&b\\c&d\end{pmatrix}";

        var copy = FormulaCopyFormatter.Format(latex, FormulaCopyFormat.Word);

        copy.Text.ShouldBe(latex);
        copy.FellBack.ShouldBeTrue();
    }

    [Fact]
    public void 选项顺序与枚举一致()
    {
        FormulaCopyFormatter.Labels.Count.ShouldBe(3);

        FormulaCopyFormatter.ButtonLabel(FormulaCopyFormat.Latex).ShouldBe("复制 LaTeX");
        FormulaCopyFormatter.ButtonLabel(FormulaCopyFormat.Markdown).ShouldBe("复制 Markdown");
        FormulaCopyFormatter.ButtonLabel(FormulaCopyFormat.Word).ShouldBe("复制 Word");
    }
}
