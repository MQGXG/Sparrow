using Shouldly;
using Sparrow.App.Services;
using Xunit;

namespace Sparrow.Tests.Capture;

/// <summary>
/// LaTeX → MathML：只覆盖常见结构，遇到不支持的命令必须回退（返回 null），
/// 不能生成一半错误的 MathML 让 Word 去猜。
/// </summary>
public sealed class FormulaMathMLTests
{
    [Theory]
    [InlineData(@"\frac{a}{b}", "<mfrac>")]
    [InlineData(@"\sqrt{x}", "<msqrt>")]
    [InlineData(@"\sqrt[3]{x}", "<mroot>")]
    [InlineData(@"x^{2}", "<msup>")]
    [InlineData(@"x_{1}", "<msub>")]
    [InlineData(@"x_{1}^{2}", "<msubsup>")]
    [InlineData(@"\alpha+\beta", "α")]
    [InlineData(@"\text{if }", "<mtext>")]
    [InlineData(@"\int_{0}^{\infty}", "∫")]
    public void ConvertsCommonStructures(string latex, string expected)
    {
        var mathml = FormulaMathML.Convert(latex);

        mathml.ShouldNotBeNull();
        mathml.ShouldContain(expected);
        mathml!.ShouldStartWith("<math xmlns=\"http://www.w3.org/1998/Math/MathML\">");
    }

    [Fact]
    public void EscapesAngleBrackets()
    {
        FormulaMathML.Convert("x<y")!.ShouldContain("&lt;");
    }

    [Theory]
    [InlineData(@"\unknowncommand{x}")]
    [InlineData(@"\begin{pmatrix}a&b\\c&d\end{pmatrix}")]
    [InlineData("")]
    public void ReturnsNullForUnsupported(string latex)
    {
        FormulaMathML.Convert(latex).ShouldBeNull();
    }
}
