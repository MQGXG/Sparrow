using System.Text.RegularExpressions;

namespace Sparrow.Plugin.Ocr;

/// <summary>
/// 公式识别的 LaTeX 规范化。
///
/// Pix2Text MFR 1.5 输出的是它训练语料里的写法：<c>\root 3 \of</c>、
/// <c>\underset/\overset</c>、<c>\mathop</c>、<c>\dfrac</c> 等。其中一部分
/// CSharpMath 解析不了（实测：Invalid command），预览和导出都会失败。
///
/// 这里只做「写法等价替换」，不改变公式含义；用户编辑过的 LaTeX 不经过这里。
/// 幂等：对结果再跑一次不变。
///
/// worker 通过 Compile Include 复用这份源码，保证识别端和预览端用同一套规则。
/// </summary>
public static class FormulaTidy
{
    /// <summary>把模型输出整理成 CSharpMath 能渲染的标准写法。</summary>
    public static string Apply(string latex)
    {
        if (string.IsNullOrWhiteSpace(latex))
            return latex ?? string.Empty;

        var value = latex;
        value = value.Replace("\\dfrac", "\\frac", StringComparison.Ordinal);
        value = UnwrapCommand(value, "\\boxed");
        value = UnwrapCommand(value, "\\mathop");
        value = ReplaceRootOf(value);
        value = ReplaceUnderOver(value);
        value = SpaceBeforeEquals(value);
        return value;
    }

    /// <summary>
    /// `\root 3 \of {x}` → `\sqrt[3]{x}`。
    /// 指数可能是单个 token（3）或一个组（{3}），\of 后面必须是一个组。
    /// </summary>
    private static string ReplaceRootOf(string value)
    {
        var index = FindCommand(value, "\\root");

        while (index >= 0)
        {
            var cursor = index + "\\root".Length;
            var power = ReadArgument(value, ref cursor);
            SkipWhitespace(value, ref cursor);

            if (power.Length == 0 || !IsCommandAt(value, cursor, "\\of"))
            {
                index = FindCommand(value, "\\root", index + "\\root".Length);
                continue;
            }

            cursor += "\\of".Length;
            var content = ReadArgument(value, ref cursor);

            var replacement = $"\\sqrt[{power}]{{{content}}}";
            value = string.Concat(value.AsSpan(0, index), replacement, value.AsSpan(cursor));
            index = FindCommand(value, "\\root", index + replacement.Length);
        }

        return value;
    }

    /// <summary>
    /// `\overset {b} {x}` → `x^{b}`，`\underset {a} {x}` → `x_{a}`。
    ///
    /// 模型的求和写法是 `\underset{i=1}{\overset{n}{\sum}}`：先替换里层或外层
    /// 都成立——替换是局部的，循环到没有命令为止。
    /// </summary>
    private static string ReplaceUnderOver(string value)
    {
        // 防御性上限：正常公式不会超过几十个上下限标记。
        for (var guard = 0; guard < 200; guard++)
        {
            var index = FindCommand(value, "\\overset");
            var under = FindCommand(value, "\\underset");
            var isOver = index >= 0 && (under < 0 || index <= under);

            if (index < 0 || (under >= 0 && under < index))
            {
                if (under < 0)
                    return value;

                isOver = false;
                index = under;
            }

            var command = isOver ? "\\overset" : "\\underset";
            var cursor = index + command.Length;
            var mark = ReadArgument(value, ref cursor);
            var body = ReadArgument(value, ref cursor);

            if (mark.Length == 0 || body.Length == 0)
                return value;

            var replacement = isOver
                ? $"{body}^{{{mark}}}"
                : $"{body}_{{{mark}}}";

            value = string.Concat(value.AsSpan(0, index), replacement, value.AsSpan(cursor));
        }

        return value;
    }

    /// <summary>`\boxed {x}` / `\mathop {x}` → `x`：CSharpMath 不认这两个命令。</summary>
    private static string UnwrapCommand(string value, string command)
    {
        var index = FindCommand(value, command);

        while (index >= 0)
        {
            var cursor = index + command.Length;
            var content = ReadArgument(value, ref cursor);
            value = string.Concat(value.AsSpan(0, index), content, value.AsSpan(cursor));
            index = FindCommand(value, command);
        }

        return value;
    }

    /// <summary>
    /// 命令名后紧跟 `=` 时补一个空格。
    ///
    /// CSharpMath 的解析器会把 `\beta=` 整个读成未知命令（实测），补空格即可。
    /// 已经写成 `\beta =` 的不匹配，所以幂等。
    /// </summary>
    private static string SpaceBeforeEquals(string value) =>
        Regex.Replace(
            value,
            @"\\([A-Za-z]+)=",
            match => "\\" + match.Groups[1].Value + " = ");

    /// <summary>找到命令的起始位置；`\rooted` 这类同前缀的更长命令不算。</summary>
    private static int FindCommand(string value, string command, int start = 0)
    {
        var index = value.IndexOf(command, start, StringComparison.Ordinal);

        while (index >= 0)
        {
            if (IsCommandAt(value, index, command))
                return index;

            index = value.IndexOf(command, index + 1, StringComparison.Ordinal);
        }

        return -1;
    }

    /// <summary>位置上是完整命令：后面不能还是字母（避免 `\root` 命中 `\rooted`）。</summary>
    private static bool IsCommandAt(string value, int index, string command)
    {
        if (index < 0
            || index + command.Length > value.Length
            || !value.AsSpan(index, command.Length).SequenceEqual(command))
        {
            return false;
        }

        var next = index + command.Length;
        return next == value.Length || !IsAsciiLetter(value[next]);
    }

    /// <summary>读一个参数：`{...}`（支持嵌套）、`\命令` 或单个字符。</summary>
    private static string ReadArgument(string value, ref int index)
    {
        SkipWhitespace(value, ref index);

        if (index >= value.Length)
            return string.Empty;

        if (value[index] == '{')
            return ReadGroup(value, ref index);

        if (value[index] == '\\')
        {
            var start = index++;
            while (index < value.Length && IsAsciiLetter(value[index]))
                index++;

            return value[start..index];
        }

        return value[index++].ToString();
    }

    /// <summary>读 `{...}`，index 指向 `{`；返回不含外层花括号的内容，index 移到 `}` 之后。</summary>
    private static string ReadGroup(string value, ref int index)
    {
        var start = index + 1;
        var depth = 1;
        var cursor = start;

        while (cursor < value.Length)
        {
            if (value[cursor] == '{')
                depth++;
            else if (value[cursor] == '}' && --depth == 0)
            {
                var content = value[start..cursor];
                index = cursor + 1;
                return content;
            }

            cursor++;
        }

        // 花括号没闭合：按「读到结尾」处理，保持原文可用
        index = value.Length;
        return value[start..];
    }

    private static void SkipWhitespace(string value, ref int index)
    {
        while (index < value.Length && char.IsWhiteSpace(value[index]))
            index++;
    }

    private static bool IsAsciiLetter(char c) =>
        c is >= 'A' and <= 'Z' or >= 'a' and <= 'z';
}
