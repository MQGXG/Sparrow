using Shouldly;
using Sparrow.Plugin.Ocr;
using Xunit;

namespace Sparrow.Tests.Ocr;

/// <summary>
/// 公式识别输出的 LaTeX 规范化：每条规则对应一个 CSharpMath 实测报错的写法。
/// 比较时去掉空白，因为模型输出本身的空格不影响渲染。
/// </summary>
public sealed class FormulaTidyTests
{
    [Theory]
    // \root 3 \of {x} —— CSharpMath: Invalid command \root
    [InlineData(@"\root 3 \of { x + 1 }", @"\sqrt[3]{x+1}")]
    [InlineData(@"\root {3} \of{x+1}", @"\sqrt[3]{x+1}")]
    // \underset / \overset —— CSharpMath: Invalid command \underset
    [InlineData(@"\underset { i = 1 } { \overset { n } { \sum } }", @"\sum^{n}_{i=1}")]
    [InlineData(@"\overset { b } { x }", @"x^{b}")]
    [InlineData(@"\underset { a } { x }", @"x_{a}")]
    // \mathop / \boxed —— CSharpMath: Invalid command
    [InlineData(@"a \mathop { = } b", @"a=b")]
    [InlineData(@"\boxed{E=mc^2}", @"E=mc^2")]
    // \dfrac —— CSharpMath: Invalid command
    [InlineData(@"\dfrac{1}{2}", @"\frac{1}{2}")]
    public void TidiesModelSpellings(string input, string expected)
    {
        Squash(FormulaTidy.Apply(input)).ShouldBe(Squash(expected));
    }

    [Fact]
    public void SpacesACommandBeforeEquals()
    {
        // CSharpMath 会把 \beta= 整个读成未知命令；必须在 = 前留空格。
        FormulaTidy.Apply(@"\alpha+\beta=\gamma").ShouldBe(@"\alpha+\beta = \gamma");
    }

    [Theory]
    [InlineData(@"\frac{a}{b}")]
    [InlineData(@"\sqrt[3]{x}")]
    [InlineData(@"\alpha+\beta")]
    [InlineData(@"\rooted{x}")]
    public void LeavesStandardLatexAlone(string input)
    {
        FormulaTidy.Apply(input).ShouldBe(input);
    }

    [Theory]
    [InlineData(@"\root 3 \of { x + 1 }")]
    [InlineData(@"\underset { i = 1 } { \overset { n } { \sum } }")]
    [InlineData(@"a \mathop { = } b")]
    [InlineData(@"\alpha+\beta=\gamma")]
    [InlineData(@"\frac{a}{b}")]
    public void IsIdempotent(string input)
    {
        var once = FormulaTidy.Apply(input);
        FormulaTidy.Apply(once).ShouldBe(once);
    }

    [Fact]
    public void TidiesTheModelsSumOutputEndToEnd()
    {
        const string raw =
            @"\underset { i \mathop { = } 1 } { \overset { n } { \sum } } i = \frac { n ( n + 1 ) } { 2 }";

        Squash(FormulaTidy.Apply(raw)).ShouldBe(@"\sum^{n}_{i=1}i=\frac{n(n+1)}{2}");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void LeavesBlankAlone(string input)
    {
        FormulaTidy.Apply(input).ShouldBe(input);
    }

    private static string Squash(string value) =>
        string.Concat(value.Where(c => !char.IsWhiteSpace(c)));
}
