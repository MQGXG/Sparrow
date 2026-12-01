using System.Text;

namespace Sparrow.App.Services;

/// <summary>
/// LaTeX → MathML 的轻量转换，给「复制到 Word」用。
///
/// 覆盖常见结构：分式、根号、上下标、希腊字母、常用运算符、<c>\text</c>。
/// 遇到不支持的命令直接返回 null，调用方回退到「复制 LaTeX」，
/// 不生成一半错误的 MathML。
/// </summary>
internal static class FormulaMathML
{
    private const string Namespace = "http://www.w3.org/1998/Math/MathML";

    private static readonly Dictionary<string, string> Symbols = new(StringComparer.Ordinal)
    {
        ["alpha"] = "α", ["beta"] = "β", ["gamma"] = "γ", ["delta"] = "δ",
        ["epsilon"] = "ε", ["varepsilon"] = "ε", ["zeta"] = "ζ", ["eta"] = "η",
        ["theta"] = "θ", ["vartheta"] = "ϑ", ["iota"] = "ι", ["kappa"] = "κ",
        ["lambda"] = "λ", ["mu"] = "μ", ["nu"] = "ν", ["xi"] = "ξ",
        ["pi"] = "π", ["rho"] = "ρ", ["sigma"] = "σ", ["tau"] = "τ",
        ["upsilon"] = "υ", ["phi"] = "φ", ["varphi"] = "φ", ["chi"] = "χ",
        ["psi"] = "ψ", ["omega"] = "ω",
        ["Gamma"] = "Γ", ["Delta"] = "Δ", ["Theta"] = "Θ", ["Lambda"] = "Λ",
        ["Xi"] = "Ξ", ["Pi"] = "Π", ["Sigma"] = "Σ", ["Upsilon"] = "Υ",
        ["Phi"] = "Φ", ["Psi"] = "Ψ", ["Omega"] = "Ω",

        ["pm"] = "±", ["mp"] = "∓", ["times"] = "×", ["div"] = "÷",
        ["cdot"] = "⋅", ["ast"] = "∗", ["circ"] = "∘", ["bullet"] = "∙",
        ["le"] = "≤", ["leq"] = "≤", ["ge"] = "≥", ["geq"] = "≥",
        ["ne"] = "≠", ["neq"] = "≠", ["approx"] = "≈", ["equiv"] = "≡",
        ["sim"] = "∼", ["propto"] = "∝", ["to"] = "→", ["rightarrow"] = "→",
        ["leftarrow"] = "←", ["Rightarrow"] = "⇒", ["Leftarrow"] = "⇐",
        ["infty"] = "∞", ["sum"] = "∑", ["prod"] = "∏", ["int"] = "∫",
        ["iint"] = "∬", ["oint"] = "∮", ["partial"] = "∂", ["nabla"] = "∇",
        ["forall"] = "∀", ["exists"] = "∃", ["in"] = "∈", ["notin"] = "∉",
        ["subset"] = "⊂", ["supset"] = "⊃", ["cup"] = "∪", ["cap"] = "∩",
        ["wedge"] = "∧", ["vee"] = "∨", ["neg"] = "¬", ["land"] = "∧",
        ["lor"] = "∨", ["angle"] = "∠", ["degree"] = "°", ["prime"] = "′",
        ["ldots"] = "…", ["cdots"] = "⋯"
    };

    /// <summary>转换；不支持的写法返回 null。</summary>
    public static string? Convert(string latex)
    {
        if (string.IsNullOrWhiteSpace(latex))
            return null;

        try
        {
            var index = 0;
            var body = ParseSequence(latex, ref index);

            return body.Length == 0
                ? null
                : $"<math xmlns=\"{Namespace}\">{body}</math>";
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static string ParseSequence(string latex, ref int index)
    {
        var builder = new StringBuilder();

        while (index < latex.Length && latex[index] != '}')
            builder.Append(ParseScripted(latex, ref index));

        return builder.ToString();
    }

    /// <summary>读一个基元，再把紧跟的 ^ / _ 收成上下标。</summary>
    private static string ParseScripted(string latex, ref int index)
    {
        var atom = ParseAtom(latex, ref index);
        string? subscript = null;
        string? superscript = null;

        while (index < latex.Length && (latex[index] == '^' || latex[index] == '_'))
        {
            var isSuperscript = latex[index] == '^';
            index++;

            var script = ParseArgument(latex, ref index);

            if (isSuperscript)
                superscript = script;
            else
                subscript = script;
        }

        return (subscript, superscript) switch
        {
            ({ } sub, { } sup) => $"<msubsup>{atom}{sub}{sup}</msubsup>",
            ({ } sub, null) => $"<msub>{atom}{sub}</msub>",
            (null, { } sup) => $"<msup>{atom}{sup}</msup>",
            _ => atom
        };
    }

    private static string ParseAtom(string latex, ref int index)
    {
        SkipWhitespace(latex, ref index);

        if (index >= latex.Length)
            throw new FormatException("unexpected end");

        var current = latex[index];

        if (current == '{')
        {
            index++;
            var inner = ParseSequence(latex, ref index);

            if (index >= latex.Length || latex[index] != '}')
                throw new FormatException("unclosed group");

            index++;
            return inner;
        }

        if (current == '\\')
            return ParseCommand(latex, ref index);

        if (current == '&' || current == ']' || current == '}')
            throw new FormatException($"unsupported '{current}'");

        index++;

        return CharacterMarkup(current);
    }

    private static string ParseArgument(string latex, ref int index)
    {
        SkipWhitespace(latex, ref index);

        if (index < latex.Length && latex[index] == '{')
        {
            index++;
            var inner = ParseSequence(latex, ref index);

            if (index >= latex.Length || latex[index] != '}')
                throw new FormatException("unclosed argument");

            index++;
            return inner;
        }

        return ParseAtom(latex, ref index);
    }

    private static string ParseCommand(string latex, ref int index)
    {
        index++; // 跳过反斜杠

        var start = index;

        // 控制词：字母序列；控制符：单个非字母字符（\, \; \! \\ \ ）
        if (index < latex.Length && char.IsAsciiLetter(latex[index]))
        {
            while (index < latex.Length && char.IsAsciiLetter(latex[index]))
                index++;
        }
        else if (index < latex.Length)
        {
            index++;
        }

        var name = latex[start..index];

        switch (name)
        {
            case "frac":
                var numerator = ParseArgument(latex, ref index);
                var denominator = ParseArgument(latex, ref index);
                return $"<mfrac>{numerator}{denominator}</mfrac>";

            case "sqrt":
                return ParseSqrt(latex, ref index);

            case "text" or "mathrm" or "operatorname":
                return $"<mtext>{Escape(ParseRawGroup(latex, ref index))}</mtext>";

            case "left" or "right":
                // 括号本身在下一轮解析里输出；这里只吃掉命令
                return ParseAtom(latex, ref index);

            case "," or ";" or "!" or ":" or " ":
                return "<mspace width=\"0.2em\" />";

            case "\\":
                // 换行在矩阵里才有意义，白板公式不支持矩阵
                return "<mspace linebreak=\"newline\" />";

            default:
                if (Symbols.TryGetValue(name, out var symbol))
                    return $"<mo>{symbol}</mo>";

                throw new FormatException($"unsupported command \\{name}");
        }
    }

    private static string ParseSqrt(string latex, ref int index)
    {
        SkipWhitespace(latex, ref index);

        string? degree = null;

        if (index < latex.Length && latex[index] == '[')
        {
            index++;
            var start = index;

            while (index < latex.Length && latex[index] != ']')
                index++;

            if (index >= latex.Length)
                throw new FormatException("unclosed root index");

            var inner = latex[start..index];
            index++;

            var innerIndex = 0;
            degree = ParseSequence(inner, ref innerIndex);
        }

        var radicand = ParseArgument(latex, ref index);

        return degree is null
            ? $"<msqrt>{radicand}</msqrt>"
            : $"<mroot>{radicand}{degree}</mroot>";
    }

    /// <summary>读一个 <c>{...}</c> 的原始文本（不解析内部符号），给 \text 用。</summary>
    private static string ParseRawGroup(string latex, ref int index)
    {
        SkipWhitespace(latex, ref index);

        if (index >= latex.Length || latex[index] != '{')
        {
            if (index >= latex.Length)
                return string.Empty;

            return latex[index++].ToString();
        }

        index++;
        var depth = 1;
        var start = index;

        while (index < latex.Length)
        {
            if (latex[index] == '{')
                depth++;
            else if (latex[index] == '}' && --depth == 0)
            {
                var text = latex[start..index];
                index++;
                return text;
            }

            index++;
        }

        throw new FormatException("unclosed text group");
    }

    private static string CharacterMarkup(char value)
    {
        if (char.IsAsciiLetter(value) || char.IsLetter(value))
            return $"<mi>{Escape(value.ToString())}</mi>";

        if (char.IsAsciiDigit(value))
            return $"<mn>{value}</mn>";

        return $"<mo>{Escape(value.ToString())}</mo>";
    }

    private static void SkipWhitespace(string latex, ref int index)
    {
        while (index < latex.Length && char.IsWhiteSpace(latex[index]))
            index++;
    }

    private static string Escape(string value) =>
        value
            .Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal);
}
