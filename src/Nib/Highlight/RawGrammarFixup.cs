using System.Text;

namespace Nib.Highlight;

/// <summary>
/// Repairs two malformations in the grammars VS Code ships that its own tokenizer
/// tolerates and TextMateSharp does not, and one regex form its Oniguruma gets wrong.
///
/// Both fail the same miserable way: lazily, on the first tokenize, as an
/// exception thrown from deep inside rule compilation with nothing in the message
/// naming the grammar responsible. The symptom is that XML, all six YAML files,
/// and Markdown break while the other twelve work — Markdown only because
/// compiling it resolves its fenced-code include of <c>text.xml</c>.
///
/// **Stray keys in a captures map.** A <c>captures</c> map keys rules by capture
/// group number. All three YAML variants park a <c>"comment"</c> holding a spec
/// URL in one, and XML's JSP comment rule has <c>"end"</c> and <c>"name"</c>
/// nested inside <c>captures</c> where they plainly belong beside it. VS Code only
/// ever looks up numbered groups so the extras are inert; TextMateSharp iterates
/// every key and casts each value to <c>IRawRule</c>, so a string throws
/// <c>InvalidCastException</c>. Real rule keys are lifted to the parent (which is
/// what XML meant, and it restores the rule's missing <c>end</c>); documentation
/// keys are dropped.
///
/// **A <c>begin</c> with no <c>end</c>.** XML's bad-comment rule has one. TextMate
/// treats a pattern with no end as a match rule; TextMateSharp builds a begin/end
/// rule and hands a null pattern to Oniguruma, which throws
/// <c>ArgumentNullException</c>. Rewriting <c>begin</c> to <c>match</c> is what the
/// author meant and what VS Code effectively does.
///
/// **A negated class nested in a union.** Not a malformation but an engine bug,
/// repaired here because this is where the regexes pass through. The Oniguruma
/// inside Onigwrap 1.0.6 (what TextMateSharp 1.0.66 ships) mis-evaluates a class
/// such as <c>[\x{85}[^\p{Cntrl}]]</c>: once the nested negated class holds a
/// property or a range past ASCII, the union matches almost anything, newline
/// included. <c>[x[^\n]]</c> and the <c>&amp;&amp;[^…]</c> intersections are fine.
/// YAML 1.2 builds "a plain scalar starts here" out of exactly that union, so the
/// rule opened on the bare newline after <c>---</c> or <c>key:</c>, and its
/// <c>while</c> then swallowed every following line as one string, with each
/// <c>:</c> flagged <c>invalid.illegal.multiline-key</c>. <c>[A[^B]]</c> is
/// rewritten to the equivalent <c>(?:[A]|[^B])</c>; the group is non-capturing,
/// so backreference numbers are unchanged. Remove this when an engine upgrade
/// makes <c>Yaml_*</c> in <c>GrammarStoreTests</c> pass without it.
///
/// Fixing this here rather than in <c>scripts/fetch-grammars.ps1</c> keeps the
/// vendored <c>.gz</c> files byte-identical to upstream, so a diff after
/// re-fetching shows real upstream change and not our edits. The walk runs once
/// per grammar on its lazy load, over a tree the JSON parser has just walked.
/// </summary>
internal static class RawGrammarFixup
{
    private static readonly string[] CaptureKeys =
        ["captures", "beginCaptures", "endCaptures", "whileCaptures"];

    // Keys that are meaningful on a rule, and so are a misplacement worth rescuing
    // rather than a comment worth dropping.
    private static readonly HashSet<string> RuleKeys = new(StringComparer.Ordinal)
    {
        "name", "contentName", "begin", "end", "while", "match", "patterns", "applyEndPatternLast",
    };

    private static readonly string[] RegexKeys = ["begin", "end", "while", "match"];

    public static void Apply(object? node)
    {
        switch (node)
        {
            case IDictionary<string, object> map:
                foreach (string captureKey in CaptureKeys)
                {
                    if (map.TryGetValue(captureKey, out object? value) && value is IDictionary<string, object> captures)
                        Rehome(captures, map);
                }

                BeginWithoutEndBecomesMatch(map);

                foreach (string regexKey in RegexKeys)
                {
                    if (map.TryGetValue(regexKey, out object? value) && value is string regex)
                        map[regexKey] = SplitNegatedUnions(regex);
                }

                // ToArray: recursion mutates nested maps, and the parser's
                // dictionaries are the live ones.
                foreach (object? child in map.Values.ToArray()) Apply(child);
                break;

            case IEnumerable<object> list:
                foreach (object? child in list) Apply(child);
                break;
        }
    }

    // Move non-numeric keys out of a captures map: real rule keys go up to the
    // parent rule unless it already has its own, everything else is dropped.
    private static void Rehome(IDictionary<string, object> captures, IDictionary<string, object> parent)
    {
        List<string>? strays = null;
        foreach (string key in captures.Keys)
        {
            if (IsCaptureNumber(key)) continue;
            (strays ??= []).Add(key);
        }
        if (strays is null) return;

        foreach (string key in strays)
        {
            object value = captures[key];
            captures.Remove(key);
            if (RuleKeys.Contains(key) && !parent.ContainsKey(key)) parent[key] = value;
        }
    }

    private static void BeginWithoutEndBecomesMatch(IDictionary<string, object> rule)
    {
        if (!rule.TryGetValue("begin", out object? begin)) return;
        if (rule.ContainsKey("end") || rule.ContainsKey("while")) return;
        if (rule.ContainsKey("match")) return;

        rule.Remove("begin");
        rule["match"] = begin;

        // A match rule has no begin/end halves, so the captures that addressed them
        // collapse into the one captures map.
        if (rule.TryGetValue("beginCaptures", out object? beginCaptures) && !rule.ContainsKey("captures"))
            rule["captures"] = beginCaptures;
        rule.Remove("beginCaptures");
        rule.Remove("endCaptures");
    }

    /// <summary>
    /// Rewrites every top-level class of the form <c>[A[^B]]</c> to
    /// <c>(?:[A]|[^B])</c>. Anything else, including a class it cannot parse, is
    /// left exactly as it was: a missed rewrite costs colour, a wrong one costs
    /// correctness.
    /// </summary>
    private static string SplitNegatedUnions(string regex)
    {
        if (!regex.Contains("[^", StringComparison.Ordinal)) return regex;

        StringBuilder? output = null;
        int copied = 0;
        for (int i = 0; i < regex.Length; i++)
        {
            char c = regex[i];
            if (c == '\\')
            {
                i++;
                continue;
            }
            if (c != '[') continue;

            int close = ScanClass(regex, i, out int nested);
            if (close < 0) return regex;

            if (nested > 0)
            {
                output ??= new StringBuilder(regex.Length + 16);
                output.Append(regex, copied, i - copied)
                    .Append("(?:[").Append(regex, i + 1, nested - i - 1).Append("]|")
                    .Append(regex, nested, close - nested).Append(')');
                copied = close + 1;
            }
            i = close;
        }

        if (output is null) return regex;
        return output.Append(regex, copied, regex.Length - copied).ToString();
    }

    /// <summary>
    /// Finds the <c>]</c> closing the class that opens at <paramref name="open"/>,
    /// or -1. <paramref name="nested"/> is the index of the <c>[^</c> when the class
    /// is exactly a non-empty, non-negated, intersection-free prefix followed by one
    /// negated class that ends where the outer class ends; otherwise -1.
    /// </summary>
    private static int ScanClass(string regex, int open, out int nested)
    {
        nested = -1;
        int i = open + 1;
        bool rewritable = i < regex.Length && regex[i] != '^';
        if (i < regex.Length && regex[i] == '^') i++;
        if (i < regex.Length && regex[i] == ']') i++; // a leading ] is a literal

        int depth = 0;
        int candidate = -1;
        for (; i < regex.Length; i++)
        {
            char c = regex[i];

            // Something follows the nested class, so it is not the union's last item.
            if (depth == 0 && candidate >= 0 && c != ']') rewritable = false;

            if (c == '\\')
            {
                i++;
                continue;
            }

            switch (c)
            {
                case '[':
                    if (depth == 0)
                    {
                        if (candidate >= 0 || !regex.AsSpan(i).StartsWith("[^")) rewritable = false;
                        else candidate = i;
                    }
                    depth++;
                    break;
                case ']':
                    if (depth == 0)
                    {
                        if (rewritable && candidate > open + 1 && regex[i - 1] == ']') nested = candidate;
                        return i;
                    }
                    depth--;
                    break;
                case '&':
                    if (depth == 0 && i + 1 < regex.Length && regex[i + 1] == '&') rewritable = false;
                    break;
            }
        }

        return -1;
    }

    private static bool IsCaptureNumber(string key)
    {
        if (key.Length == 0) return false;
        foreach (char c in key)
        {
            if (c is < '0' or > '9') return false;
        }
        return true;
    }
}
