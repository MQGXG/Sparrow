using Shouldly;
using Sparrow.App.Services;
using Xunit;

namespace Sparrow.Tests.Capture;

/// <summary>
/// 敏感信息识别：宁可少命中，也不要把普通数字糊掉。
/// </summary>
public sealed class SensitiveTextRulesTests
{
    [Theory]
    [InlineData("电话 13800138000", "手机号")]
    [InlineData("身份证 110101199003071233", "身份证")]
    [InlineData("卡号 4111111111111111", "银行卡")]
    [InlineData("邮箱 someone@example.com", "邮箱")]
    [InlineData("服务器 192.168.1.1", "IP")]
    [InlineData("token sk-abcdefghijklmnop1234", "密钥")]
    public void FindsSensitiveValues(string text, string kind)
    {
        var hits = SensitiveTextRules.Find(text);

        hits.ShouldNotBeEmpty();
        hits.ShouldContain(hit => hit.Kind == kind);
    }

    [Theory]
    [InlineData("订单号 2024123456789012")] // 16 位但 Luhn 不通过
    [InlineData("价格 12345")]
    [InlineData("2026-12-01 14:32:10")]
    [InlineData("版本 1.2.3.4.5")]
    public void IgnoresOrdinaryNumbers(string text)
    {
        SensitiveTextRules.Find(text).ShouldBeEmpty();
    }

    [Fact]
    public void RejectsIdCardWithWrongCheckDigit()
    {
        // 前 17 位相同，末位故意写错
        SensitiveTextRules.Find("110101199003071234").ShouldBeEmpty();
    }

    [Fact]
    public void MergesOverlappingHits()
    {
        // 「口令」规则覆盖整段，「密钥」规则覆盖后半段，重叠应合并成一段
        var hits = SensitiveTextRules.Find("password: sk-abcdefghijklmnop1234");

        hits.Count.ShouldBe(1);
        hits[0].Start.ShouldBe(0);
    }

    [Fact]
    public void ReturnsEmptyForBlank()
    {
        SensitiveTextRules.Find(null).ShouldBeEmpty();
        SensitiveTextRules.Find("   ").ShouldBeEmpty();
    }
}
