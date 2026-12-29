using System.Text;
using System.Text.RegularExpressions;

namespace CogniCustos.Ui.Mvvm;

/// <summary>
/// Real window, 12-24 (W3): models write formulas in LaTeX, and an answer showed "\[ \begin{pmatrix} 1 &amp; 2 \\ 3 &amp; 4 \end{pmatrix} \]" as it was. Shown and copied, it is
/// put into characters a student reads: a matrix row by row, a/b, ×, √, x², Greek letters. What is not known stays as it was written; the stored answer
/// is not touched, and neither is program code or a path ("C:\text\frac").
/// </summary>
public static partial class MathText
{
    /// <summary>The space between two cells of a matrix, which is not closed up with the others; two spaces in the end.</summary>
    private const char Gap = '\uE0F0';

    /// <summary>The text with its formulas in plain characters.</summary>
    public static string Plain(string? text)
    {
        var s = text ?? string.Empty;
        if (s.IndexOf('\\') < 0 && s.IndexOf('$') < 0) return s;
        var made = new StringBuilder();
        var at = 0;
        foreach (Match code in Code().Matches(s))
        {
            made.Append(Formulas(s[at..code.Index])).Append(code.Value);
            at = code.Index + code.Length;
        }

        return made.Append(Formulas(s[at..])).Replace(Gap.ToString(), "  ").ToString();
    }

    private static string Formulas(string s)
    {
        s = Marked().Replace(s, m =>
        {
            var group = m.Groups["block"].Success ? m.Groups["block"] : m.Groups["line"].Success ? m.Groups["line"] : m.Groups["money"];
            if (m.Groups["money"].Success && !LooksLikeMath(group.Value)) return m.Value;   // "$5 and $10"
            return OwnLines(s, m, Inside(group.Value).Trim());
        });
        // a formula nobody marked: a matrix or a known command standing in the sentence
        s = Bare().Replace(s, m => OwnLines(s, m, Inside(m.Value).Trim()));
        return Named().IsMatch(s) ? Loose().Replace(s, m => Inside(m.Value)) : s;
    }

    /// <summary>A matrix stands on lines of its own, whatever stood beside the formula; "A =" before it may stay in the sentence.</summary>
    private static string OwnLines(string s, Match m, string plain)
    {
        if (!plain.Contains('\n')) return plain;
        var before = m.Index == 0 || !Row().IsMatch(plain) || s[..m.Index].TrimEnd(' ', '\t').EndsWith('\n') ? string.Empty : "\n";
        var rest = s[(m.Index + m.Length)..].TrimStart(' ', '\t');
        return before + plain + (rest.Length == 0 || rest[0] is '\n' or '\r' or '。' or '.' or '，' or ',' or '；' or ';' ? string.Empty : "\n");
    }

    private static bool LooksLikeMath(string s) => s.IndexOfAny(['\\', '^', '_', '=', '{']) >= 0 || s.Length == 1 || s.All(c => char.IsAsciiDigit(c) || c == '.');

    private static string Inside(string s)
    {
        var made = new StringBuilder();
        for (var i = 0; i < s.Length;)
        {
            var c = s[i];
            if (c is '^' or '_')
            {
                i++;
                var (arg, next) = Argument(s, i);
                var limit = c == '_' && Limits().IsMatch(made.ToString());   // "lim(x → 0)"
                var small = Raised(Inside(arg).Trim(), c == '^', arg.Length > 1);
                made.Append(limit && small.StartsWith("_(", StringComparison.Ordinal) ? small[1..] : small);
                i = next;
            }
            else if (c == '\\' && i + 1 < s.Length) i = Command(s, i, made);
            else if (c is '{' or '}') i++;   // a group of LaTeX is not written
            else if (c == '~') { made.Append(' '); i++; }
            else { made.Append(c); i++; }
        }

        return Edges().Replace(Spaces().Replace(made.ToString(), " "), string.Empty);
    }

    /// <summary>The end of what \begin{name} opened, one of the same name inside it passed over; -1 while it is not written yet.</summary>
    private static int EndOf(string s, string name, int from)
    {
        var (open, close) = ("\\begin{" + name + "}", "\\end{" + name + "}");
        for (int depth = 1, i = from; ;)
        {
            var end = s.IndexOf(close, i, StringComparison.Ordinal);
            if (end < 0) return -1;
            var inner = s.IndexOf(open, i, end - i, StringComparison.Ordinal);
            if (inner >= 0) (depth, i) = (depth + 1, inner + open.Length);
            else if (--depth == 0) return end;
            else i = end + close.Length;
        }
    }

    private static int Command(string s, int i, StringBuilder made)
    {
        var after = s[i + 1];
        if (!char.IsAsciiLetter(after))
        {
            made.Append(after switch { '\\' => "\n", ',' or ';' or ':' or ' ' => " ", '!' => "", '|' => "‖", '(' or ')' or '[' or ']' => "", _ => after.ToString() });
            return i + 2;
        }

        var end = i + 1;
        while (end < s.Length && char.IsAsciiLetter(s[end])) end++;
        var name = s[(i + 1)..end];
        switch (name)
        {
            case "frac" or "dfrac" or "tfrac" or "cfrac":
            {
                var (top, a) = Argument(s, end);
                var (under, b) = Argument(s, a);
                made.Append(Grouped(Inside(top).Trim(), OneThing())).Append('/').Append(Grouped(Inside(under).Trim(), OneFactor()));
                return b;
            }

            case "begin" when end < s.Length && s[end] == '{' && s.IndexOf('}', end) is > 0 and var named && EndOf(s, s[(end + 1)..named], named + 1) is >= 0 and var ends:
            {
                var environment = s[(end + 1)..named];
                made.Append(Rows(environment.TrimEnd('*'), s[(named + 1)..ends]));
                return ends + ("\\end{" + environment + "}").Length;
            }

            case "binom" or "dbinom" or "tbinom":
            {
                var (n, a) = Argument(s, end);
                var (k, b) = Argument(s, a);
                made.Append("C(").Append(Inside(n).Trim()).Append(", ").Append(Inside(k).Trim()).Append(')');
                return b;
            }

            case "sqrt":
            {
                var root = "√";
                if (end < s.Length && s[end] == '[' && s.IndexOf(']', end) is > 0 and var close)
                {
                    var n = Inside(s[(end + 1)..close]).Trim();
                    root = n == "3" ? "∛" : n == "4" ? "∜" : Raised(n, true, n.Length > 1) + "√";
                    end = close + 1;
                }

                var (arg, next) = Argument(s, end);
                var under = Inside(arg).Trim();
                made.Append(root).Append(under.Length <= 1 || under.All(char.IsAsciiDigit) ? under : "(" + under + ")");
                return next;
            }

            case "text" or "mathrm" or "mathbf" or "mathit" or "mathsf" or "mathtt" or "textbf" or "textit" or "textrm" or "operatorname" or "boldsymbol" or "bm" or "mathcal" or "mbox" or "boxed" or "underbrace" or "overbrace" or "displaystyle" or "textstyle":
            {
                if (name.EndsWith("style", StringComparison.Ordinal)) return end;
                var (arg, next) = Argument(s, end);
                made.Append(name is "text" or "mbox" or "textbf" or "textit" or "textrm" ? arg : Inside(arg));
                return next;
            }

            case "mathbb":
            {
                var (arg, next) = Argument(s, end);
                made.Append(arg.Trim() switch { "R" => "ℝ", "N" => "ℕ", "Z" => "ℤ", "Q" => "ℚ", "C" => "ℂ", var other => other });
                return next;
            }

            case "bar" or "overline" or "hat" or "widehat" or "vec" or "dot" or "tilde":
            {
                var (arg, next) = Argument(s, end);
                var over = Inside(arg).Trim();
                made.Append(over);
                if (over.Length == 1) made.Append(name switch { "bar" or "overline" => '\u0304', "hat" or "widehat" => '\u0302', "vec" => '\u20D7', "dot" => '\u0307', _ => '\u0303' });
                return next;
            }

            case "left" or "right" or "big" or "Big" or "bigg" or "Bigg" or "bigl" or "bigr" or "Bigl" or "Bigr" or "middle":
                return end < s.Length && s[end] == '.' ? end + 1 : end;   // "\left." draws nothing
            case "limits" or "nolimits" or "hline" or "nonumber" or "notag":
                return end;
        }

        if (Functions().IsMatch(name))
        {
            if (made.Length > 0 && char.IsLetterOrDigit(made[^1])) made.Append(' ');
            made.Append(name);
            if (end < s.Length && (char.IsLetterOrDigit(s[end]) || s[end] == '\\') || end + 1 < s.Length && s[end] == ' ' && s[end + 1] is not ('(' or '^' or '_')) made.Append(' ');
            while (end < s.Length && s[end] == ' ') end++;
            return end;
        }

        if (Signs.TryGetValue(name, out var sign))
        {
            made.Append(sign);
            if (char.IsLetter(sign[0]) && end + 1 < s.Length && s[end] == ' ' && char.IsLetterOrDigit(s[end + 1])) end++;   // "\pi r" is πr
            return end;
        }

        made.Append(s, i, end - i);   // not known: as it was written, with what stands behind it
        while (end < s.Length && s[end] == '{')
        {
            var (arg, next) = Argument(s, end);
            made.Append('{').Append(Inside(arg)).Append('}');
            end = next;
        }

        return end;
    }

    /// <summary>What a command or a sign takes: a group in braces, a command of its own, or one character.</summary>
    private static (string Text, int Next) Argument(string s, int i)
    {
        while (i < s.Length && s[i] == ' ') i++;
        if (i >= s.Length) return (string.Empty, i);
        if (s[i] == '\\')
        {
            var end = i + 1;
            while (end < s.Length && char.IsAsciiLetter(s[end])) end++;
            return (s[i..Math.Max(end, Math.Min(i + 2, s.Length))], Math.Max(end, Math.Min(i + 2, s.Length)));
        }

        if (s[i] != '{') return (s[i].ToString(), i + 1);
        var depth = 0;
        for (var j = i; j < s.Length; j++)
        {
            if (s[j] == '\\') { j++; continue; }
            if (s[j] == '{') depth++;
            else if (s[j] == '}' && --depth == 0) return (s[(i + 1)..j], j + 1);
        }

        return (s[(i + 1)..], s.Length);   // still being written
    }

    /// <summary>One row to a line: "[1  2]". A list of cases and lined-up equations have no brackets.</summary>
    private static string Rows(string name, string body)
    {
        if (name.StartsWith("array", StringComparison.Ordinal) || name.StartsWith("tabular", StringComparison.Ordinal)) body = ColumnsOf().Replace(body, string.Empty);
        var rows = RowBreak().Split(body).Select(r => r.Replace(@"\hline", string.Empty).Trim()).Where(r => r.Length > 0)
            .Select(r => CellBreak().Split(r).Select(cell => Inside(cell).Replace('\n', ' ').Trim()).ToList()).ToList();
        if (rows.Count == 0) return string.Empty;
        var bare = name is "cases" or "gathered" or "split" or "array" or "tabular" || name.StartsWith("align", StringComparison.Ordinal) || name.StartsWith("equation", StringComparison.Ordinal) || name.StartsWith("gather", StringComparison.Ordinal);
        var (open, close) = name switch { "vmatrix" => ("|", "|"), "Vmatrix" => ("‖", "‖"), "pmatrix" => ("(", ")"), _ => ("[", "]") };
        var lines = rows.Select(r => bare ? string.Join(name is "cases" ? ", " : name is "array" or "tabular" ? Gap.ToString() : " ", r.Where(cell => cell.Length > 0)) : open + string.Join(Gap, r) + close);
        return rows.Count == 1 ? lines.First() : "\n" + string.Join("\n", lines) + "\n";
    }

    private static string Raised(string s, bool up, bool grouped)
    {
        if (s.Length == 0) return string.Empty;
        if (s is "°" or "′" or "″") return s;
        var from = up ? "0123456789+-−=()niTabcdefghjklmoprstuvwxyz" : "0123456789+-−=()aehijklmnoprstuvx";
        var to = up ? "⁰¹²³⁴⁵⁶⁷⁸⁹⁺⁻⁻⁼⁽⁾ⁿⁱᵀᵃᵇᶜᵈᵉᶠᵍʰʲᵏˡᵐᵒᵖʳˢᵗᵘᵛʷˣʸᶻ" : "₀₁₂₃₄₅₆₇₈₉₊₋₋₌₍₎ₐₑₕᵢⱼₖₗₘₙₒₚᵣₛₜᵤᵥₓ";
        var tight = s.Replace(" ", string.Empty);
        // a word stays a word: "x_max", not five letters nobody can read
        if (grouped && tight.Length > 1 && tight.All(char.IsLetter)) return (up ? "^" : "_") + (up ? "(" + s + ")" : tight.Length == s.Length ? s : "(" + s + ")");
        if (!TwoLetters().IsMatch(tight) && tight.All(c => from.Contains(c))) return new string(tight.Select(c => to[from.IndexOf(c)]).ToArray());
        return (up ? "^" : "_") + (grouped && s.Length > 1 ? "(" + s + ")" : s);
    }

    /// <summary>What stands over or under the line of a fraction, in brackets when it is more than one thing.</summary>
    private static string Grouped(string s, Regex alone) => s.Length <= 1 || alone.IsMatch(s) ? s : "(" + s + ")";

    [GeneratedRegex(@"```.*?(?:```|\z)|`[^`\n]+`", RegexOptions.Singleline)]
    private static partial Regex Code();

    [GeneratedRegex(@"\\\[(?<block>.+?)\\\]|\$\$(?<block>.+?)\$\$|\\\((?<line>.+?)\\\)|(?<![\\\w$])\$(?=\S)(?<money>[^$\n]{1,200}?)(?<=\S)\$(?![\w$])", RegexOptions.Singleline)]
    private static partial Regex Marked();

    [GeneratedRegex(@"(?:[A-Za-z]\w?\s*=\s*)?\\begin\{(?<n>[A-Za-z]+\*?)\}.+?\\end\{\k<n>\}", RegexOptions.Singleline)]
    private static partial Regex Bare();

    /// <summary>A command that is sure to be a formula, not the folder of a path.</summary>
    [GeneratedRegex(@"(?<![\w:\\/.])\\(?:d?frac|sqrt|times|cdot|div|pm|leq?|geq?|neq?|approx|infty|sum|int|prod|alpha|beta|gamma|delta|theta|lambda|mu|pi|sigma|omega|phi|Delta|Sigma|Omega|text|mathrm|mathbf|mathbb|det|sin|cos|tan|log|ln|lim|rightarrow|Rightarrow|to|partial|nabla|in|cap|cup|vec|bar|hat|left|right|quad)(?![A-Za-z\\])")]
    private static partial Regex Named();

    /// <summary>The piece of a sentence around such a command: letters, digits and signs, up to a character of another script or the end of the line.</summary>
    [GeneratedRegex(@"[^\s\u3000-\u9fff\uff00-\uffef`]*(?<![\w:\\/.])\\[A-Za-z]+(?:\{(?:[^{}]|\{[^{}]*\})*\}|[^\S\n]*[\\A-Za-z0-9+\-*/=<>^_().,|&'!{}\[\]])*")]
    private static partial Regex Loose();

    /// <summary>Two backslashes, or the one that is left of them when the answer came as JSON.</summary>
    [GeneratedRegex(@"(?<!\\)\\(?:\\(?:\[[^\]]*\])?|(?=\s))")]
    private static partial Regex RowBreak();

    [GeneratedRegex(@"(?<!\\)&")]
    private static partial Regex CellBreak();

    [GeneratedRegex(@"^\s*\{[^}]*\}")]
    private static partial Regex ColumnsOf();

    [GeneratedRegex(@"[^\S\n]{2,}")]
    private static partial Regex Spaces();

    /// <summary>A space at the end of a line, before a line, or just inside a bracket.</summary>
    [GeneratedRegex(@"[^\S\n]+(?=\n|\))|(?<=[\n(])[^\S\n]+")]
    private static partial Regex Edges();

    /// <summary>The first line is a row of a matrix, not "A =".</summary>
    [GeneratedRegex(@"^[\[(|{]")]
    private static partial Regex Row();

    [GeneratedRegex("(?:lim|max|min|sup|inf)$")]
    private static partial Regex Limits();

    [GeneratedRegex(@"\p{L}{2}")]
    private static partial Regex TwoLetters();

    /// <summary>Under the line: a number, or one letter with its small signs; "2a" gets brackets.</summary>
    [GeneratedRegex(@"^(?:[\d.]+|\p{L}[\p{M}\p{No}\p{Lm}′]*|√\d+|\([^()]*\))$")]
    private static partial Regex OneFactor();

    [GeneratedRegex(@"^(?:[\p{L}\p{M}\p{N}.′]+|√?\([^()]*\)|√\w+|[\w]+\([^()]*\))$")]
    private static partial Regex OneThing();

    [GeneratedRegex("^(?:sin|cos|tan|cot|sec|csc|arcsin|arccos|arctan|sinh|cosh|tanh|log|ln|lg|exp|det|dim|ker|rank|lim|max|min|sup|inf|gcd|lcm|arg|deg|Pr|mod)$")]
    private static partial Regex Functions();

    private static readonly Dictionary<string, string> Signs = new(StringComparer.Ordinal)
    {
        ["times"] = "×", ["div"] = "÷", ["cdot"] = "·", ["ast"] = "*", ["pm"] = "±", ["mp"] = "∓", ["le"] = "≤", ["leq"] = "≤", ["leqslant"] = "≤", ["ge"] = "≥", ["geq"] = "≥", ["geqslant"] = "≥",
        ["ne"] = "≠", ["neq"] = "≠", ["approx"] = "≈", ["equiv"] = "≡", ["sim"] = "~", ["simeq"] = "≃", ["cong"] = "≅", ["propto"] = "∝", ["ll"] = "≪", ["gg"] = "≫", ["lt"] = "<", ["gt"] = ">",
        ["to"] = "→", ["rightarrow"] = "→", ["longrightarrow"] = "→", ["leftarrow"] = "←", ["leftrightarrow"] = "↔", ["Rightarrow"] = "⇒", ["implies"] = "⇒", ["Leftarrow"] = "⇐", ["Leftrightarrow"] = "⇔", ["iff"] = "⇔", ["mapsto"] = "↦", ["uparrow"] = "↑", ["downarrow"] = "↓",
        ["infty"] = "∞", ["partial"] = "∂", ["nabla"] = "∇", ["sum"] = "∑", ["prod"] = "∏", ["int"] = "∫", ["iint"] = "∬", ["oint"] = "∮", ["prime"] = "′", ["circ"] = "°", ["degree"] = "°", ["bullet"] = "•",
        ["in"] = "∈", ["notin"] = "∉", ["ni"] = "∋", ["subset"] = "⊂", ["subseteq"] = "⊆", ["supset"] = "⊃", ["supseteq"] = "⊇", ["cap"] = "∩", ["cup"] = "∪", ["emptyset"] = "∅", ["varnothing"] = "∅", ["setminus"] = "\\", ["forall"] = "∀", ["exists"] = "∃",
        ["neg"] = "¬", ["lnot"] = "¬", ["land"] = "∧", ["wedge"] = "∧", ["lor"] = "∨", ["vee"] = "∨", ["oplus"] = "⊕", ["otimes"] = "⊗", ["perp"] = "⊥", ["parallel"] = "∥", ["angle"] = "∠", ["triangle"] = "△", ["therefore"] = "∴", ["because"] = "∵", ["mid"] = "|", ["vert"] = "|", ["Vert"] = "‖",
        ["ldots"] = "…", ["cdots"] = "⋯", ["dots"] = "…", ["vdots"] = "⋮", ["ddots"] = "⋱", ["quad"] = "\uE0F0", ["qquad"] = "\uE0F0", ["langle"] = "⟨", ["rangle"] = "⟩", ["lfloor"] = "⌊", ["rfloor"] = "⌋", ["lceil"] = "⌈", ["rceil"] = "⌉", ["lbrace"] = "{", ["rbrace"] = "}",
        ["alpha"] = "α", ["beta"] = "β", ["gamma"] = "γ", ["delta"] = "δ", ["epsilon"] = "ε", ["varepsilon"] = "ε", ["zeta"] = "ζ", ["eta"] = "η", ["theta"] = "θ", ["vartheta"] = "ϑ", ["iota"] = "ι", ["kappa"] = "κ", ["lambda"] = "λ", ["mu"] = "μ", ["nu"] = "ν", ["xi"] = "ξ",
        ["pi"] = "π", ["rho"] = "ρ", ["sigma"] = "σ", ["tau"] = "τ", ["upsilon"] = "υ", ["phi"] = "φ", ["varphi"] = "φ", ["chi"] = "χ", ["psi"] = "ψ", ["omega"] = "ω", ["Gamma"] = "Γ", ["Delta"] = "Δ", ["Theta"] = "Θ", ["Lambda"] = "Λ", ["Xi"] = "Ξ", ["Pi"] = "Π", ["Sigma"] = "Σ", ["Phi"] = "Φ", ["Psi"] = "Ψ", ["Omega"] = "Ω",
        ["ell"] = "ℓ", ["hbar"] = "ℏ", ["Re"] = "Re", ["Im"] = "Im", ["percent"] = "%",
    };
}
