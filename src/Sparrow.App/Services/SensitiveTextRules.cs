using System.Text.RegularExpressions;

namespace Sparrow.App.Services;

/// <summary>
/// 敏感信息识别：给「智能打码」找出一段文字里该遮掉的部分。
///
/// 只负责「哪段文字可疑」，不碰坐标和绘制——截图窗口拿命中区间去对应行框。
/// 规则宁严勿松：误判会把普通数字糊掉，比漏判更让人困惑。
/// </summary>
internal static partial class SensitiveTextRules
{
    /// <summary>命中区间；同一段文字可能命中多条规则，已按位置合并重叠。</summary>
    public readonly record struct Hit(int Start, int Length, string Kind);

    [GeneratedRegex(@"(?<!\d)(?:\+?86[-\s]?)?(1[3-9]\d)[-\s]?(\d{4})[-\s]?(\d{4})(?!\d)",
        RegexOptions.CultureInvariant)]
    private static partial Regex PhonePattern();

    [GeneratedRegex(@"(?<!\d)([1-9]\d{5}(?:18|19|20)\d{2}(?:0[1-9]|1[0-2])(?:0[1-9]|[12]\d|3[01])\d{3}[\dXx])(?!\d)",
        RegexOptions.CultureInvariant)]
    private static partial Regex IdCard18Pattern();

    [GeneratedRegex(@"(?<!\d)([1-9]\d{7}(?:0[1-9]|1[0-2])(?:0[1-9]|[12]\d|3[01])\d{3})(?!\d)",
        RegexOptions.CultureInvariant)]
    private static partial Regex IdCard15Pattern();

    [GeneratedRegex(@"(?<![\d.])(\d{13,19})(?![\d.])", RegexOptions.CultureInvariant)]
    private static partial Regex BankCardPattern();

    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9\-]+(?:\.[A-Za-z0-9\-]+)*\.[A-Za-z]{2,}",
        RegexOptions.CultureInvariant)]
    private static partial Regex EmailPattern();

    [GeneratedRegex(@"(?<![\d.])(?:\d{1,3}\.){3}\d{1,3}(?![\d.])", RegexOptions.CultureInvariant)]
    private static partial Regex IpPattern();

    [GeneratedRegex(@"\b(?:sk|pk|ghp|gho|glpat|xox[abp])-[A-Za-z0-9_\-]{16,}",
        RegexOptions.CultureInvariant)]
    private static partial Regex ApiKeyPattern();

    [GeneratedRegex(@"-----BEGIN [A-Z ]*PRIVATE KEY-----", RegexOptions.CultureInvariant)]
    private static partial Regex PrivateKeyPattern();

    [GeneratedRegex(@"(?i)(?:password|passwd|pwd|secret|token|密码|口令)\s*[:=：]\s*\S{4,}",
        RegexOptions.CultureInvariant)]
    private static partial Regex SecretAssignmentPattern();

    /// <summary>找出所有应打码的区间，按起始位置排序；重叠的合并。</summary>
    public static IReadOnlyList<Hit> Find(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return [];

        var hits = new List<Hit>();

        foreach (Match match in PhonePattern().Matches(text))
            hits.Add(new Hit(match.Index, match.Length, "手机号"));

        foreach (Match match in IdCard18Pattern().Matches(text))
        {
            if (IsValidChineseId(match.Value))
                hits.Add(new Hit(match.Index, match.Length, "身份证"));
        }

        foreach (Match match in IdCard15Pattern().Matches(text))
            hits.Add(new Hit(match.Index, match.Length, "身份证"));

        foreach (Match match in BankCardPattern().Matches(text))
        {
            if (IsLuhnValid(match.Value))
                hits.Add(new Hit(match.Index, match.Length, "银行卡"));
        }

        foreach (Match match in EmailPattern().Matches(text))
            hits.Add(new Hit(match.Index, match.Length, "邮箱"));

        foreach (Match match in IpPattern().Matches(text))
        {
            if (IsValidIpv4(match.Value))
                hits.Add(new Hit(match.Index, match.Length, "IP"));
        }

        foreach (Match match in ApiKeyPattern().Matches(text))
            hits.Add(new Hit(match.Index, match.Length, "密钥"));

        foreach (Match match in PrivateKeyPattern().Matches(text))
            hits.Add(new Hit(match.Index, match.Length, "私钥"));

        foreach (Match match in SecretAssignmentPattern().Matches(text))
            hits.Add(new Hit(match.Index, match.Length, "口令"));

        return Merge(hits);
    }

    /// <summary>按起点排序，把重叠或相邻的区间并成一个，避免同一段被画两次。</summary>
    private static List<Hit> Merge(List<Hit> hits)
    {
        if (hits.Count == 0)
            return hits;

        hits.Sort((left, right) => left.Start.CompareTo(right.Start));

        var merged = new List<Hit> { hits[0] };

        for (var index = 1; index < hits.Count; index++)
        {
            var current = hits[index];
            var last = merged[^1];
            var lastEnd = last.Start + last.Length;

            if (current.Start <= lastEnd)
            {
                var end = Math.Max(lastEnd, current.Start + current.Length);
                merged[^1] = last with { Length = end - last.Start };
            }
            else
            {
                merged.Add(current);
            }
        }

        return merged;
    }

    /// <summary>18 位身份证校验位：加权和 mod 11 对应的字符。</summary>
    private static bool IsValidChineseId(string value)
    {
        if (value.Length != 18)
            return false;

        ReadOnlySpan<int> weights = [7, 9, 10, 5, 8, 4, 2, 1, 6, 3, 7, 9, 10, 5, 8, 4, 2];
        const string CheckCodes = "10X98765432";

        var sum = 0;

        for (var index = 0; index < 17; index++)
        {
            if (!char.IsAsciiDigit(value[index]))
                return false;

            sum += (value[index] - '0') * weights[index];
        }

        return CheckCodes[sum % 11] == char.ToUpperInvariant(value[17]);
    }

    /// <summary>银行卡 Luhn 校验。</summary>
    private static bool IsLuhnValid(string digits)
    {
        var sum = 0;
        var doubleDigit = false;

        for (var index = digits.Length - 1; index >= 0; index--)
        {
            if (!char.IsAsciiDigit(digits[index]))
                return false;

            var digit = digits[index] - '0';

            if (doubleDigit)
            {
                digit *= 2;

                if (digit > 9)
                    digit -= 9;
            }

            sum += digit;
            doubleDigit = !doubleDigit;
        }

        return sum % 10 == 0;
    }

    private static bool IsValidIpv4(string value)
    {
        var parts = value.Split('.');

        return parts.Length == 4 && parts.All(part =>
            int.TryParse(part, out var number) && number is >= 0 and <= 255);
    }
}
