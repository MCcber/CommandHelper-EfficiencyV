using System;
using System.Collections.Generic;
using System.Text;

namespace CBHK.Model.Generator.WrittenBook
{
    /// <summary>常见 LaTeX 子集与线性表达式到 Unicode 单行可读文本的转换器。无法识别时给出提示且不插入。</summary>
    public static class WrittenBookFormulaFormatter
    {
        private static readonly Dictionary<string, string> Commands = new(StringComparer.Ordinal)
        {
            ["alpha"] = "α", ["beta"] = "β", ["gamma"] = "γ", ["delta"] = "δ", ["epsilon"] = "ε", ["varepsilon"] = "ε",
            ["zeta"] = "ζ", ["eta"] = "η", ["theta"] = "θ", ["vartheta"] = "ϑ", ["iota"] = "ι", ["kappa"] = "κ",
            ["lambda"] = "λ", ["mu"] = "μ", ["nu"] = "ν", ["xi"] = "ξ", ["omicron"] = "ο", ["pi"] = "π", ["varpi"] = "ϖ",
            ["rho"] = "ρ", ["sigma"] = "σ", ["tau"] = "τ", ["upsilon"] = "υ", ["phi"] = "φ", ["varphi"] = "φ",
            ["chi"] = "χ", ["psi"] = "ψ", ["omega"] = "ω",
            ["Gamma"] = "Γ", ["Delta"] = "Δ", ["Theta"] = "Θ", ["Lambda"] = "Λ", ["Xi"] = "Ξ", ["Pi"] = "Π",
            ["Sigma"] = "Σ", ["Upsilon"] = "Υ", ["Phi"] = "Φ", ["Psi"] = "Ψ", ["Omega"] = "Ω",
            ["pm"] = "±", ["mp"] = "∓", ["times"] = "×", ["cdot"] = "·", ["div"] = "÷", ["ast"] = "∗", ["star"] = "⋆",
            ["le"] = "≤", ["leq"] = "≤", ["ge"] = "≥", ["geq"] = "≥", ["ne"] = "≠", ["neq"] = "≠", ["approx"] = "≈",
            ["equiv"] = "≡", ["sim"] = "∼", ["propto"] = "∝", ["ll"] = "≪", ["gg"] = "≫",
            ["infty"] = "∞", ["sum"] = "∑", ["prod"] = "∏", ["int"] = "∫", ["oint"] = "∮", ["partial"] = "∂", ["nabla"] = "∇",
            ["forall"] = "∀", ["exists"] = "∃", ["in"] = "∈", ["notin"] = "∉", ["subset"] = "⊂", ["subseteq"] = "⊆",
            ["supset"] = "⊃", ["cup"] = "∪", ["cap"] = "∩", ["emptyset"] = "∅", ["varnothing"] = "∅",
            ["to"] = "→", ["rightarrow"] = "→", ["leftarrow"] = "←", ["leftrightarrow"] = "↔",
            ["Rightarrow"] = "⇒", ["Leftarrow"] = "⇐", ["Leftrightarrow"] = "⇔", ["uparrow"] = "↑", ["downarrow"] = "↓",
            ["angle"] = "∠", ["perp"] = "⊥", ["parallel"] = "∥", ["triangle"] = "△", ["degree"] = "°",
            ["sin"] = "sin", ["cos"] = "cos", ["tan"] = "tan", ["cot"] = "cot", ["sec"] = "sec", ["csc"] = "csc",
            ["arcsin"] = "arcsin", ["arccos"] = "arccos", ["arctan"] = "arctan", ["log"] = "log", ["ln"] = "ln", ["lg"] = "lg",
            ["exp"] = "exp", ["lim"] = "lim", ["max"] = "max", ["min"] = "min",
        };

        private static readonly Dictionary<char, char> Superscripts = new()
        {
            ['0']='⁰',['1']='¹',['2']='²',['3']='³',['4']='⁴',['5']='⁵',['6']='⁶',['7']='⁷',['8']='⁸',['9']='⁹',
            ['+']='⁺',['-']='⁻',['−']='⁻',['=']='⁼',['(']='⁽',[')']='⁾',['a']='ᵃ',['b']='ᵇ',['c']='ᶜ',['d']='ᵈ',['e']='ᵉ',
            ['f']='ᶠ',['g']='ᵍ',['h']='ʰ',['i']='ⁱ',['j']='ʲ',['k']='ᵏ',['l']='ˡ',['m']='ᵐ',['n']='ⁿ',['o']='ᵒ',['p']='ᵖ',
            ['r']='ʳ',['s']='ˢ',['t']='ᵗ',['u']='ᵘ',['v']='ᵛ',['w']='ʷ',['x']='ˣ',['y']='ʸ',['z']='ᶻ',['.']='·',['/']='ᐟ',
            ['α']='ᵅ',['β']='ᵝ',['γ']='ᵞ',['δ']='ᵟ',['θ']='ᶿ',['φ']='ᵠ',['χ']='ᵡ',
        };

        private static readonly Dictionary<char, char> Subscripts = new()
        {
            ['0']='₀',['1']='₁',['2']='₂',['3']='₃',['4']='₄',['5']='₅',['6']='₆',['7']='₇',['8']='₈',['9']='₉',
            ['+']='₊',['-']='₋',['−']='₋',['=']='₌',['(']='₍',[')']='₎',['a']='ₐ',['e']='ₑ',['h']='ₕ',['i']='ᵢ',['j']='ⱼ',
            ['k']='ₖ',['l']='ₗ',['m']='ₘ',['n']='ₙ',['o']='ₒ',['p']='ₚ',['r']='ᵣ',['s']='ₛ',['t']='ₜ',['u']='ᵤ',['v']='ᵥ',['x']='ₓ',
        };

        public const string EmptyInputMessage = "请输入公式表达式";

        public static bool TryFormat(string input, out string output, out string error)
        {
            output = string.Empty;
            error = string.Empty;
            if (string.IsNullOrWhiteSpace(input))
            {
                error = EmptyInputMessage;
                return false;
            }
            try
            {
                Parser parser = new(input);
                output = parser.ParseAll().Trim();
                if (output.Length == 0)
                {
                    error = EmptyInputMessage;
                    return false;
                }
                return true;
            }
            catch (FormulaException exception)
            {
                error = exception.Message;
                return false;
            }
        }

        private sealed class FormulaException(string message) : Exception(message);

        private sealed class Parser(string text)
        {
            private int index;

            public string ParseAll()
            {
                string result = ParseSequence('\0');
                SkipSpaces();
                if (index < text.Length)
                {
                    throw new FormulaException("花括号不匹配");
                }
                return result;
            }

            private void SkipSpaces()
            {
                while (index < text.Length && char.IsWhiteSpace(text[index])) index++;
            }

            private string ParseSequence(char closing)
            {
                StringBuilder builder = new();
                while (index < text.Length)
                {
                    char current = text[index];
                    if (current == '}')
                    {
                        if (closing != '}') throw new FormulaException("花括号不匹配");
                        index++;
                        return builder.ToString();
                    }
                    if (char.IsWhiteSpace(current)) { index++; continue; }
                    if (current == '{')
                    {
                        index++;
                        builder.Append(ParseSequence('}'));
                    }
                    else if (current == '\\')
                    {
                        builder.Append(ParseCommand());
                    }
                    else if (current == '^' || current == '_')
                    {
                        index++;
                        string script = ReadArgument("上标或下标缺少内容", true);
                        builder.Append(ConvertScript(script, current == '^'));
                    }
                    else
                    {
                        builder.Append(current);
                        index++;
                    }
                }
                if (closing == '}') throw new FormulaException("缺少右花括号 }");
                return builder.ToString();
            }

            private string ReadArgument(string missingMessage, bool scriptArgument)
            {
                SkipSpaces();
                if (index >= text.Length) throw new FormulaException(missingMessage);
                char current = text[index];
                if (current == '{')
                {
                    index++;
                    return ParseSequence('}');
                }
                if (current == '\\') return ParseCommand();
                if (current == '}' || (scriptArgument && (current == '^' || current == '_'))) throw new FormulaException(missingMessage);
                index++;
                return current.ToString();
            }

            private static bool IsSimple(string value)
            {
                if (string.IsNullOrEmpty(value)) return false;
                bool allAtomic = true;
                foreach (char c in value)
                {
                    if (!(char.IsLetterOrDigit(c) || c == '.' || c == '′' || c == '√' || c == '∞' || c == 'π' || Superscripts.ContainsValue(c) || Subscripts.ContainsValue(c)))
                    {
                        allAtomic = false;
                        break;
                    }
                }
                if (allAtomic) return true;
                if (value[0] == '(' && value[^1] == ')')
                {
                    int depth = 0;
                    for (int i = 0; i < value.Length; i++)
                    {
                        if (value[i] == '(') depth++;
                        else if (value[i] == ')') depth--;
                        if (depth == 0 && i < value.Length - 1) return false;
                    }
                    return depth == 0;
                }
                return false;
            }

            private static string WrapOperand(string value)
            {
                string trimmed = value.Trim();
                return IsSimple(trimmed) ? trimmed : "(" + trimmed + ")";
            }

            private static string ConvertScript(string script, bool superscript)
            {
                Dictionary<char, char> map = superscript ? Superscripts : Subscripts;
                StringBuilder builder = new();
                foreach (char c in script)
                {
                    if (char.IsWhiteSpace(c)) continue;
                    if (map.TryGetValue(c, out char mapped)) { builder.Append(mapped); continue; }
                    if (map.ContainsValue(c)) { builder.Append(c); continue; }
                    throw new FormulaException("不支持的" + (superscript ? "上标" : "下标") + "字符：" + c);
                }
                return builder.ToString();
            }

            private string ParseCommand()
            {
                index++; // backslash
                if (index >= text.Length) throw new FormulaException("公式命令不完整");
                char first = text[index];
                if (!char.IsLetter(first))
                {
                    index++;
                    return first switch
                    {
                        ',' or ';' or ':' or ' ' => " ",
                        '!' => string.Empty,
                        '{' or '}' or '%' or '_' or '^' or '&' or '#' or '$' => first.ToString(),
                        _ => throw new FormulaException("不支持的公式命令：\\" + first)
                    };
                }
                int start = index;
                while (index < text.Length && char.IsLetter(text[index])) index++;
                string name = text[start..index];
                if (name == "frac")
                {
                    string numerator = ReadArgument("公式命令缺少参数", false);
                    string denominator = ReadArgument("公式命令缺少参数", false);
                    return WrapOperand(numerator) + "/" + WrapOperand(denominator);
                }
                if (name == "sqrt")
                {
                    SkipSpaces();
                    string degree = string.Empty;
                    if (index < text.Length && text[index] == '[')
                    {
                        int end = text.IndexOf(']', index + 1);
                        if (end < 0) throw new FormulaException("根指数缺少右方括号 ]");
                        degree = text[(index + 1)..end].Trim();
                        index = end + 1;
                    }
                    string value = ReadArgument("公式命令缺少参数", false);
                    if (degree == "3") return "∛" + WrapOperand(value);
                    if (degree == "4") return "∜" + WrapOperand(value);
                    if (!string.IsNullOrEmpty(degree)) return ConvertScript(degree, true) + "√" + WrapOperand(value);
                    return "√" + WrapOperand(value);
                }
                if (name == "text" || name == "mathrm" || name == "mathbf" || name == "operatorname") return ReadArgument("公式命令缺少参数", false);
                if (name == "overline" || name == "bar")
                {
                    string value = ReadArgument("公式命令缺少参数", false);
                    StringBuilder builder = new();
                    foreach (char c in value) { builder.Append(c); if (!char.IsWhiteSpace(c)) builder.Append('\u0305'); }
                    return builder.ToString();
                }
                if (name == "vec")
                {
                    string value = ReadArgument("公式命令缺少参数", false);
                    return value + "\u20D7";
                }
                if (name == "left" || name == "right" || name == "big" || name == "Big" || name == "bigg" || name == "Bigg")
                {
                    SkipSpaces();
                    if (index < text.Length)
                    {
                        char delimiter = text[index];
                        if (delimiter != '.') return delimiter.ToString();
                        index++;
                    }
                    return string.Empty;
                }
                if (name == "limits" || name == "nolimits") return string.Empty;
                if (Commands.TryGetValue(name, out string replacement)) return replacement;
                throw new FormulaException("不支持的公式命令：\\" + name);
            }
        }
    }
}
