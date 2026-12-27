// A step chain (SFC) for the web Advisor (TcAgent-internal#662), read from the project file of its POU: steps, transitions,
// branches, jumps and the code of the actions. From that: what comes after a step, which way was taken between two steps, and
// what a step waits for. The last one is more than the text of the transition: often the action sets a variable (step finished)
// and the transition only compares it, so the real condition stands in the IFs of the action and is put together from there.
//
// Pure logic without ADS (the live part is in DiagServer.cs), linked into the unit tests.
//
// SPDX-License-Identifier: MIT
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace TcAgent;

public sealed class SeqNode
{
    public string Kind;                                 // step, transition, jump, alternative, parallel
    public string Id;                                   // transition: t1, t2 ... in the order of the chart
    public string Name, Comment;                        // step: its name; transition: its expression; jump: the step it goes to
    public string Action, Entry, Exit;                  // step: names of its actions
    public bool Initial;
    public readonly List<List<SeqNode>> Branches = new();
}

/// <summary>One way out of a step: the transition and the steps behind it.</summary>
public sealed record SeqWay(SeqNode Transition, List<string> To, bool Jump);

/// <summary>What must be TRUE for a transition. Derived = put together from the action, not the text of the transition.</summary>
public sealed record SeqWait(string Condition, bool Derived);

public sealed class DiagSequence
{
    public string Pou, Declaration = "";
    public List<SeqNode> Chart = new();
    /// <summary>Code of the actions and of the transitions that are objects of their own; null = not in ST.</summary>
    public readonly Dictionary<string, string> Actions = new(StringComparer.OrdinalIgnoreCase), Transitions = new(StringComparer.OrdinalIgnoreCase);
    public readonly List<SeqNode> Steps = new();
    readonly Dictionary<string, List<SeqWay>> ways = new(StringComparer.OrdinalIgnoreCase);

    public SeqNode Step(string name) => Steps.FirstOrDefault(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    public string Initial => (Steps.FirstOrDefault(s => s.Initial) ?? Steps.FirstOrDefault())?.Name;
    public bool HasParallel => Any(Chart, n => n.Kind == "parallel");
    public IReadOnlyList<SeqWay> Ways(string step) => ways.TryGetValue(step ?? "", out var w) ? w : new List<SeqWay>();

    static bool Any(List<SeqNode> l, Func<SeqNode, bool> f) => l.Any(n => f(n) || n.Branches.Any(b => Any(b, f)));

    // ---------------------------------------------------------------- the file
    // The meaning of the element attributes (see Sfc.cs)
    const string NameId = "38391c6d", CommentId = "7d894980", InitId = "6844a48e", MainId = "700a583f", EntryId = "a6b08bd8", ExitId = "a2621e18", ParallelId = "23bdaa98";

    /// <summary>The chain of a .TcPOU, or null when the POU is not written in SFC.</summary>
    public static DiagSequence Parse(string xml)
    {
        var pou = XDocument.Parse(xml).Root?.Element("POU");
        var root = pou?.Element("Implementation")?.Element("SFC")?.Descendants("o").FirstOrDefault(o => (string)o.Attribute("n") == "Root");
        if (root == null) return null;
        var s = new DiagSequence { Pou = (string)pou.Attribute("Name"), Declaration = pou.Element("Declaration")?.Value ?? "" };
        int ids = 0;
        s.Chart = Elements(root, ref ids);
        foreach (var (kind, to) in new[] { ("Action", s.Actions), ("Transition", s.Transitions) })
            foreach (var a in pou.Elements(kind)) to[(string)a.Attribute("Name") ?? ""] = a.Element("Implementation")?.Element("ST")?.Value.Replace("\r\n", "\n").Trim('\n').TrimEnd();
        void Collect(List<SeqNode> l) { foreach (var n in l) { if (n.Kind == "step") s.Steps.Add(n); foreach (var b in n.Branches) Collect(b); } }
        Collect(s.Chart);
        if (s.Steps.Count == 0) return null;
        s.Connect(s.Chart, () => (new List<string>(), false));
        return s;
    }

    static XElement Named(XElement o, string tag, string n) => o?.Elements(tag).FirstOrDefault(x => (string)x.Attribute("n") == n);

    static List<SeqNode> Elements(XElement segment, ref int ids)
    {
        var r = new List<SeqNode>();
        foreach (var o in Named(Named(segment, "o", "ElementList"), "l2", "InnerList")?.Elements("o") ?? Array.Empty<XElement>())
        {
            var at = new Dictionary<string, string>();
            foreach (var a in Named(o, "l2", "Attributes")?.Elements("o") ?? Array.Empty<XElement>())
                if (Named(a, "v", "AttributeId")?.Value.Trim('{', '}') is { Length: >= 8 } id && Named(Named(a, "o", "Value"), "v", "Value")?.Value is { } v)
                    at[id[..8].ToLowerInvariant()] = Text(v);
            string A(string id) => at.TryGetValue(id, out var v) && v.Length > 0 ? v : null;
            bool On(string id) => string.Equals(A(id), "TRUE", StringComparison.OrdinalIgnoreCase);
            // a segment has no type of its own when its list says it (cet)
            switch ((string)o.Attribute("t") ?? (string)o.Parent!.Attribute("cet"))
            {
                case "SFCStep": r.Add(new SeqNode { Kind = "step", Name = A(NameId) ?? "?", Comment = A(CommentId), Action = A(MainId), Entry = A(EntryId), Exit = A(ExitId), Initial = On(InitId) }); break;
                case "SFCTransition": r.Add(new SeqNode { Kind = "transition", Id = "t" + ++ids, Name = A(NameId) ?? "", Comment = A(CommentId) }); break;
                case "SFCJump": r.Add(new SeqNode { Kind = "jump", Name = A(NameId) ?? "?" }); break;
                case "SFCBranch":
                    var b = new SeqNode { Kind = On(ParallelId) ? "parallel" : "alternative" };
                    foreach (var seg in Named(Named(o, "o", "ElementList"), "l2", "InnerList")?.Elements("o") ?? Array.Empty<XElement>()) b.Branches.Add(Elements(seg, ref ids));
                    r.Add(b); break;
            }
        }
        return r;
    }

    /// <summary>A text value is stored in quotes, with $-escapes as in ST in some versions.</summary>
    static string Text(string v)
    {
        v = v.Trim();
        if (v.Length >= 2 && v[0] == '"' && v[^1] == '"') v = v[1..^1];
        return v.Replace("\\r\\n", "\n").Replace("\r\n", "\n").Replace("\\\"", "\"").Trim();
    }

    // ---------------------------------------------------------------- the ways
    /// <summary>Which steps a list of elements starts with (a jump: the one it goes to; an empty list or its end: what follows).</summary>
    (List<string> To, bool Jump) First(List<SeqNode> l, int i, Func<(List<string>, bool)> after)
    {
        if (i >= l.Count) return after();
        var n = l[i];
        return n.Kind switch
        {
            "step" => (new List<string> { n.Name }, false),
            "jump" => (new List<string> { n.Name }, true),
            "transition" => First(l, i + 1, after),
            _ => (n.Branches.SelectMany(b => First(b, 0, () => First(l, i + 1, after)).To).Distinct(StringComparer.OrdinalIgnoreCase).ToList(), false)
        };
    }

    /// <summary>For each step the ways out of it. A step at the end of a parallel branch leaves over the transition behind the branches.</summary>
    void Connect(List<SeqNode> l, Func<(List<string>, bool)> after, Func<List<SeqWay>> next = null)
    {
        List<SeqWay> From(int i)
        {
            if (i >= l.Count) return next?.Invoke() ?? new List<SeqWay>();
            var n = l[i];
            if (n.Kind == "transition") { var (to, jump) = First(l, i + 1, after); return new List<SeqWay> { new(n, to, jump) }; }
            if (n.Kind == "alternative")
                return n.Branches.Where(b => b.Count > 0 && b[0].Kind == "transition")
                    .Select(b => { var (to, jump) = First(b, 1, () => First(l, i + 1, after)); return new SeqWay(b[0], to, jump); }).ToList();
            return new List<SeqWay>();
        }
        for (int k = 0; k < l.Count; k++)
        {
            int i = k;
            if (l[i].Kind == "step") ways[l[i].Name] = From(i + 1);
            foreach (var b in l[i].Branches) Connect(b, () => First(l, i + 1, after), () => From(i + 1));
        }
    }

    /// <summary>The shortest way from a step to another, over at most max transitions: short steps between two readings are found
    /// again. Null when the chart has none (reset of the chain).</summary>
    public List<(string Step, SeqNode Transition, bool Jump)> Way(string from, string to, int max = 6)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var q = new Queue<(string At, List<(string, SeqNode, bool)> Path)>();
        q.Enqueue((from, new()));
        while (q.Count > 0)
        {
            var (at, path) = q.Dequeue();
            if (path.Count >= max) continue;
            foreach (var w in Ways(at))
                foreach (var s in w.To)
                {
                    var p = new List<(string, SeqNode, bool)>(path) { (s, w.Transition, w.Jump) };
                    if (s.Equals(to, StringComparison.OrdinalIgnoreCase)) return p;
                    if (seen.Add(s)) q.Enqueue((s, p));
                }
        }
        return null;
    }

    // ---------------------------------------------------------------- what a step waits for
    /// <summary>The expression of a transition: its text, or the code of the transition object with this name.</summary>
    public string Expression(SeqNode transition)
    {
        var t = transition.Name.Trim();
        if (!Transitions.TryGetValue(t, out var code) || code == null) return t;
        var toks = Code(code);
        int a = toks.FindIndex(x => x.Text == ":=");
        return Join(toks.Skip(a + 1).TakeWhile(x => x.Text != ";").ToList());
    }

    /// <summary>A condition with each AND or OR of the outer level on a line of its own, so that a line has one value.</summary>
    public static string Spread(string condition)
    {
        if (condition.Contains('\n')) return condition;
        List<StToken> toks;
        try { toks = StLexer.Lex(condition); } catch (StSyntaxException) { return condition; }
        var sb = new System.Text.StringBuilder(); int depth = 0;
        foreach (var x in toks)
        {
            if (x.Text is "(" or "[") depth++; else if (x.Text is ")" or "]") depth--;
            if (depth == 0 && x.Kind == StTok.Word && x.Upper is "AND" or "OR" or "XOR" or "AND_THEN" or "OR_ELSE") { while (sb.Length > 0 && sb[^1] == ' ') sb.Length--; sb.Append('\n'); }
            sb.Append(x.Text);
        }
        return sb.ToString();
    }

    public SeqWait WaitsFor(SeqNode step, SeqNode transition)
    {
        var text = Expression(transition);
        try
        {
            if (step.Action != null && Actions.TryGetValue(step.Action, out var code) && code != null && Compared(text) is var (name, want) && name != null && Derive(code, name, want) is { } c)
                return new SeqWait(c, true);
        }
        catch (Exception ex) when (ex is StSyntaxException or NotKnown) { }
        return new SeqWait(text, false);
    }

    /// <summary>"V = K" or a single variable (= TRUE).</summary>
    (string Name, string Want) Compared(string text)
    {
        var t = Bare(Code(text));
        if (t.Count == 1 && t[0].Kind == StTok.Word && IsBool(t[0].Text)) return (t[0].Text, "TRUE");
        int eq = t.FindIndex(x => x.Text == "=");
        if (eq != 1 || t[0].Kind != StTok.Word) return (null, null);
        var k = Join(t.Skip(2).ToList());
        return IsConstant(t.Skip(2).ToList()) ? (t[0].Text, k) : (null, null);
    }

    static List<StToken> Bare(List<StToken> t)
    {
        while (t.Count > 2 && t[0].Text == "(" && Close(t, 0) == t.Count - 1) t = t.GetRange(1, t.Count - 2);
        return t;
    }

    static int Close(List<StToken> t, int open) { int d = 0; for (int i = open; i < t.Count; i++) { if (t[i].Text == "(") d++; else if (t[i].Text == ")" && --d == 0) return i; } return -1; }

    static List<StToken> Code(string s) => StLexer.Lex(s ?? "").Where(x => !x.Trivia && !x.Comment && x.Kind != StTok.Pragma).ToList();

    bool IsBool(string name) => Regex.IsMatch(Declaration, $@"(?im)^[^\S\n]*(?:\w+\s*,\s*)*{Regex.Escape(name)}\s*(?:,\s*\w+\s*)*:\s*BOOL\b");

    HashSet<string> constants;
    /// <summary>A number, TRUE, E_State.Value, or a word that is a VAR CONSTANT or not declared here (value of an enum).</summary>
    bool IsConstant(List<StToken> t)
    {
        if (t.Count == 0) return false;
        if (t[0].Text == "-") t = t.Skip(1).ToList();
        if (t.Count == 1 && t[0].Kind is StTok.Number or StTok.Literal or StTok.String) return true;
        if (t.Count == 1 && t[0].Upper is "TRUE" or "FALSE") return true;
        if (t.Any(x => x.Kind != StTok.Word && x.Text != ".")) return false;
        if (constants == null)
        {
            constants = new(StringComparer.OrdinalIgnoreCase);
            foreach (Match m in Regex.Matches(Declaration, @"(?is)\bVAR\s+CONSTANT\b(.*?)\bEND_VAR\b"))
                foreach (var n in SymbolResolve.ParseDecl("FUNCTION_BLOCK X\nVAR\n" + m.Groups[1].Value + "\nEND_VAR").Vars.Keys) constants.Add(n);
        }
        return constants.Contains(t[0].Text) || t.Count == 1 && !Regex.IsMatch(Declaration, $@"(?im)^[^\S\n]*(?:\w+\s*,\s*)*{Regex.Escape(t[0].Text)}\s*(?:,\s*\w+\s*)*:[^=]")
               || t.Count == 3 && Regex.IsMatch(t[0].Text, @"^(E_|e_)|Enum$|State$|Defines$|Constants$");
    }

    sealed class NotKnown : Exception { }

    /// <summary>The condition under which the code leaves name = want at its end: each branch of an IF or CASE is followed with
    /// what held before it, and what holds after it is (branch 1 AND its result) OR (branch 2 AND its result) ... Null when the
    /// code does not assign it or in a way that is not followed (RETURN, loops). The IFs are taken as if nothing changed between
    /// them.</summary>
    string Derive(string code, string name, string want)
    {
        var t = Code(code);
        bool boolean = want.Equals("TRUE", StringComparison.OrdinalIgnoreCase) || want.Equals("FALSE", StringComparison.OrdinalIgnoreCase);
        // so far; not assigned yet = it does not hold: the variable keeps the value of the last cycle, and the step still waits
        string cond = "FALSE"; int i = 0;
        string And(string a, string b) => a == "TRUE" ? b : b == "TRUE" ? a : a == "FALSE" || b == "FALSE" ? "FALSE" : $"({a}) AND ({b})";
        string Or(string a, string b) => a == "FALSE" ? b : b == "FALSE" ? a : a == "TRUE" || b == "TRUE" ? "TRUE" : $"({a}) OR ({b})";
        string Not(string a) => a == "TRUE" ? "FALSE" : a == "FALSE" ? "TRUE" : $"NOT ({a})";
        int Until(int from, params string[] words)
        {
            int d = 0;
            for (int k = from; k < t.Count; k++) { if (t[k].Text is "(" or "[") d++; else if (t[k].Text is ")" or "]") d--; else if (d == 0 && words.Contains(t[k].Upper)) return k; }
            throw new NotKnown();
        }
        bool Touches(int from, int to) => Enumerable.Range(from, to - from).Any(k => t[k].Text.Equals(name, StringComparison.OrdinalIgnoreCase) && k + 1 < t.Count && t[k + 1].Text is ":=" or "S=" or "R=");
        // the branches of an IF or CASE one after the other; a branch that fulfils it needs no NOT in the ones behind it
        string before = null, not = null, sum = null;
        void Open() { before = cond; not = "TRUE"; sum = "FALSE"; }
        void Branch(string c, Action body)
        {
            var (b, n, s) = (before, not, sum);
            cond = b; body();
            sum = Or(s, And(And(n, c), cond)); not = cond == "TRUE" ? n : And(n, Not(c)); before = b;
        }
        void Shut(bool touched) => cond = touched ? sum : before;
        void Statements(params string[] ends)
        {
            while (i < t.Count && !ends.Contains(t[i].Upper))
            {
                switch (t[i].Upper)
                {
                    case ";": i++; break;
                    case "RETURN": case "EXIT": case "CONTINUE": case "JMP": throw new NotKnown();
                    case "IF":
                    {
                        int start = i; bool other = false; Open();
                        while (t[i].Upper is "IF" or "ELSIF")
                        {
                            int then = Until(i + 1, "THEN"); var c = Join(Bare(t.GetRange(i + 1, then - i - 1))); i = then + 1;
                            Branch(c, () => Statements("ELSIF", "ELSE", "END_IF"));
                            if (i >= t.Count) throw new NotKnown();
                        }
                        if (t[i].Upper == "ELSE") { i++; other = true; Branch("TRUE", () => Statements("END_IF")); }
                        if (i >= t.Count) throw new NotKnown();
                        if (!other) Branch("TRUE", () => { });
                        Shut(Touches(start, i)); i++; break;
                    }
                    case "CASE":
                    {
                        int of = Until(i + 1, "OF"), end = i, d = 0;
                        for (; end < t.Count; end++) { if (t[end].Upper == "CASE") d++; else if (t[end].Upper == "END_CASE" && --d == 0) break; }
                        if (end >= t.Count) throw new NotKnown();
                        if (!Touches(of, end)) { i = end + 1; break; }
                        var sel = Join(t.GetRange(i + 1, of - i - 1)); bool other = false; i = of + 1; Open();
                        while (i < end && t[i].Upper != "ELSE")
                        {
                            int colon = Until(i, ":"); string c = "FALSE";
                            foreach (var part in Join(t.GetRange(i, colon - i)).Split(','))
                            {
                                var range = part.Split("..");
                                c = Or(c, range.Length == 2 ? $"({sel} >= {range[0].Trim()}) AND ({sel} <= {range[1].Trim()})" : $"{sel} = {part.Trim()}");
                            }
                            i = colon + 1; Branch(c, () => CaseBody(end));
                        }
                        if (i < end) { i++; other = true; Branch("TRUE", () => Statements("END_CASE")); }
                        if (!other) Branch("TRUE", () => { });
                        Shut(true); i = end + 1; break;
                    }
                    case "FOR": case "WHILE": case "REPEAT":
                    {
                        var stop = "END_" + t[i].Upper; var open = t[i].Upper; int d = 0, end = i;
                        for (; end < t.Count; end++) { if (t[end].Upper == open) d++; else if (t[end].Upper == stop && --d == 0) break; }
                        if (end >= t.Count || Touches(i, end) || Enumerable.Range(i, end - i).Any(k => t[k].Upper == "RETURN")) throw new NotKnown();
                        i = end + 1; break;
                    }
                    default: Assign(); break;
                }
                if (cond.Length > 1900) throw new NotKnown();
            }
        }
        // the statements of one label: up to the next label (constant ... :) or the end
        void CaseBody(int end)
        {
            while (i < end && t[i].Upper != "ELSE" && !LabelAt(i, end))
            {
                int before = i;
                One();
                if (i == before) throw new NotKnown();
            }
        }
        bool LabelAt(int k, int end)
        {
            for (; k < end; k++) { if (t[k].Text == ":") return true; if (!(t[k].Kind is StTok.Word or StTok.Number or StTok.Literal || t[k].Text is "." or ".." or "," or "-") || t[k].Upper is "IF" or "CASE" or "FOR" or "WHILE" or "REPEAT" or "RETURN") return false; }
            return false;
        }
        void One()
        {
            if (t[i].Upper is "IF" or "CASE" or "FOR" or "WHILE" or "REPEAT")
            {
                // one block: cut the list behind it, so that Statements ends there
                var stop = "END_" + t[i].Upper; var open = t[i].Upper; int d = 0, last = i;
                for (; last < t.Count; last++) { if (t[last].Upper == open) d++; else if (t[last].Upper == stop && --d == 0) break; }
                if (last >= t.Count) throw new NotKnown();
                var all = t; t = t.GetRange(0, last + 1); Statements(); t = all; i = last + 1;
            }
            else if (t[i].Text == ";") i++;
            else if (t[i].Upper is "RETURN" or "EXIT" or "CONTINUE" or "JMP") throw new NotKnown();
            else Assign();
        }
        void Assign()
        {
            int semi = Until(i, ";");
            if (Touches(i, semi))
            {
                if (!t[i].Text.Equals(name, StringComparison.OrdinalIgnoreCase) || t[i + 1].Text != ":=") throw new NotKnown();
                var rhs = Bare(t.GetRange(i + 2, semi - i - 2)); var value = Join(rhs);
                if (value.Equals(want, StringComparison.OrdinalIgnoreCase)) cond = "TRUE";
                else if (IsConstant(rhs)) cond = "FALSE";
                else if (boolean) cond = want.Equals("TRUE", StringComparison.OrdinalIgnoreCase) ? value : Not(value);
                else throw new NotKnown();
            }
            i = semi + 1;
        }
        Statements();
        return cond is "TRUE" or "FALSE" ? null : cond;
    }

    /// <summary>The tokens as one line of code.</summary>
    static string Join(List<StToken> t)
    {
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < t.Count; i++)
        {
            var x = t[i].Text; var p = i > 0 ? t[i - 1] : null;
            bool tight = p == null || x is ")" or "]" or "." or "," or "^" or ";" or ".." || p.Text is "(" or "[" or "." or ".." or "#"
                         || x is "(" or "[" && p.Kind == StTok.Word && !StKeywords.IsKeyword(p.Text) || x == "[" && p.Text is "]" or "^";
            if (!tight) sb.Append(' ');
            sb.Append(x);
        }
        return sb.ToString();
    }

    // ---------------------------------------------------------------- for the page
    /// <summary>The first line of a comment that says what the step does; its name when there is none.</summary>
    public static string Title(SeqNode step)
    {
        var c = Regex.Replace(step.Comment ?? "", @"\s+", " ").Trim();
        return c.Length > 0 ? c : step.Name;
    }

    /// <summary>The chain in words for the agent that explains it (step = null: the whole chain).</summary>
    public string Facts(string instance, int port, string step, JsonObject live, IEnumerable<string> missing = null)
    {
        const int max = 24000;
        var sb = new System.Text.StringBuilder($"[The question is about the step chain (SFC) {Pou}, instance {instance}, ADS port {port}. ");
        if (live?["active"] is JsonArray { Count: > 0 } a)
            sb.Append("Active now: ").Append(string.Join(", ", a.Select(x => $"{x["step"]} for {(bool)x["atLeast"] switch { true => "at least ", _ => "" }}{x["seconds"]} s"))).Append(". ");
        sb.Append("Explain it for an operator: what happens at the machine, step names with their meaning, no code. From the project file:\n");
        if (Step(step ?? "") is { } s)
        {
            Describe(s, true);
            foreach (var m in missing ?? Array.Empty<string>()) sb.Append(m).Append('\n');
        }
        else foreach (var x in Steps) Describe(x, false);
        return sb.Append(']').ToString();

        void Describe(SeqNode n, bool alone)
        {
            if (sb.Length > max) return;
            sb.Append($"STEP {n.Name}: {Title(n)}\n");
            foreach (var w in Ways(n.Name))
            {
                var wait = WaitsFor(n, w.Transition);
                sb.Append($"  goes on to {string.Join(" + ", w.To)} when {Expression(w.Transition)}{(wait.Derived ? $", which the action sets when {wait.Condition}" : "")}\n");
            }
            foreach (var name in new[] { n.Entry, n.Action, n.Exit })
                if (name != null && Actions.TryGetValue(name, out var code) && code != null && (alone || code.Length < 1500)) sb.Append("  its code: ").Append(code.Replace("\n", "\n    ")).Append('\n');
        }
    }

    public JsonArray ToJson() => Json(Chart);

    static JsonArray Json(List<SeqNode> l) => new(l.Select(n =>
    {
        var o = new JsonObject { ["kind"] = n.Kind };
        if (n.Id != null) o["id"] = n.Id;
        if (n.Name != null) o["name"] = n.Name;
        if (n.Kind == "step") o["title"] = Title(n); else if (n.Comment != null) o["title"] = Regex.Replace(n.Comment, @"\s+", " ").Trim();
        if (n.Initial) o["initial"] = true;
        if (n.Branches.Count > 0) o["branches"] = new JsonArray(n.Branches.Select(b => (JsonNode)Json(b)).ToArray());
        return (JsonNode)o;
    }).ToArray());

    /// <summary>The code line by line for the page: pieces of [class, text] (k = keyword, c = comment, s = text, n = number) and
    /// the variables of the line; mark = one of the parts that hold the step stands in it.</summary>
    public static JsonArray Lines(string code, IEnumerable<string> variables, IEnumerable<string> holding)
    {
        List<StToken> toks;
        try { toks = StLexer.Lex(code); } catch (StSyntaxException) { toks = new List<StToken> { new(StTok.Other, code) }; }
        var lines = new List<List<(string Class, string Text)>> { new() };
        foreach (var x in toks)
        {
            var c = x.Comment ? "c" : x.Kind == StTok.String ? "s" : x.Kind is StTok.Number or StTok.Literal ? "n" : x.Kind == StTok.Word && (StKeywords.IsKeyword(x.Text) || x.Upper is "TRUE" or "FALSE") ? "k" : "";
            var parts = x.Text.Replace("\r", "").Split('\n');
            for (int i = 0; i < parts.Length; i++)
            {
                if (i > 0) lines.Add(new());
                if (parts[i].Length == 0) continue;
                var l = lines[^1];
                if (l.Count > 0 && l[^1].Class == c) l[^1] = (c, l[^1].Text + parts[i]); else l.Add((c, parts[i]));
            }
        }
        var vars = variables.Distinct(StringComparer.OrdinalIgnoreCase).Select(v => (v, Rx: new Regex(@"(?<![\w.^\]])" + Regex.Escape(v) + @"(?![\w.^\[(])", RegexOptions.IgnoreCase))).ToList();
        static string Flat(string s) => Regex.Replace(s, @"\s+", "").ToUpperInvariant();
        var hold = holding.Select(Flat).Where(h => h.Length > 0).ToList();
        return new JsonArray(lines.Select(l =>
        {
            var text = string.Concat(l.Where(p => p.Class is not ("c" or "s")).Select(p => p.Text));
            var o = new JsonObject { ["parts"] = new JsonArray(l.Select(p => (JsonNode)new JsonArray(p.Class, p.Text)).ToArray()) };
            var used = vars.Where(v => v.Rx.IsMatch(text)).Select(v => (JsonNode)v.v).ToArray();
            if (used.Length > 0) o["vars"] = new JsonArray(used);
            var flat = Flat(text);
            if (hold.Any(h => flat.Contains(h))) o["mark"] = true;
            return (JsonNode)o;
        }).ToArray());
    }
}

/// <summary>What was seen of a running chain: the active steps, the way of this round, how long the steps took. Times are those of
/// the reader; the first step is only known since the reading began. The caller locks.</summary>
public sealed class SeqHistory
{
    public const int MaxRuns = 400, MaxTimes = 30;

    public sealed record Run(string Step, DateTime From, double Seconds, bool Whole);

    readonly DiagSequence chain;
    readonly Dictionary<string, (DateTime From, bool Whole)> active = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, List<double>> times = new(StringComparer.OrdinalIgnoreCase);
    readonly List<Run> runs = new();
    readonly HashSet<string> passed = new(StringComparer.OrdinalIgnoreCase), taken = new();
    bool gap = true;

    public SeqHistory(DiagSequence chain) => this.chain = chain;

    public void Seen(DateTime now, IReadOnlyCollection<string> steps)
    {
        steps = steps.Where(s => chain.Step(s) != null).Select(s => chain.Step(s).Name).Distinct().ToList();
        var left = active.Keys.Where(a => !steps.Contains(a, StringComparer.OrdinalIgnoreCase)).ToList();
        var came = steps.Where(s => !active.ContainsKey(s)).ToList();
        if (left.Count == 0 && came.Count == 0) { if (steps.Count > 0) gap = false; return; }
        foreach (var s in left)
        {
            var (from, whole) = active[s]; active.Remove(s);
            var r = new Run(s, from, (now - from).TotalSeconds, whole);
            runs.Add(r); if (runs.Count > MaxRuns) runs.RemoveAt(0);
            if (!whole) continue;
            if (!times.TryGetValue(s, out var l)) times[s] = l = new();
            l.Add(r.Seconds); if (l.Count > MaxTimes) l.RemoveAt(0);
        }
        foreach (var s in came)
        {
            var way = left.Select(l => chain.Way(l, s)).Where(w => w != null).OrderBy(w => w.Count).FirstOrDefault();
            if (way == null) { if (left.Count > 0) { passed.Clear(); taken.Clear(); } }      // set back, not run: a new round
            else
            {
                foreach (var l in left) passed.Add(l);
                foreach (var (step, transition, jump) in way)
                {
                    if (jump && Behind(step)) { passed.Clear(); taken.Clear(); }              // a jump back begins a new round
                    else taken.Add(transition.Id);
                    if (!step.Equals(s, StringComparison.OrdinalIgnoreCase)) passed.Add(step);
                }
            }
            passed.Remove(s);
            active[s] = (now, !gap);
        }
        gap = false;
    }

    /// <summary>A jump to a step that this round already had, or to the first one.</summary>
    bool Behind(string step) => passed.Contains(step) || step.Equals(chain.Initial, StringComparison.OrdinalIgnoreCase);

    /// <summary>Nothing could be read for a while: what follows is not known from its beginning.</summary>
    public void Lost() { active.Clear(); passed.Clear(); taken.Clear(); gap = true; }

    /// <summary>The usual time of a step: the middle of at least three whole runs.</summary>
    public double? Usual(string step)
    {
        if (!times.TryGetValue(step, out var l) || l.Count < 3) return null;
        var s = l.OrderBy(x => x).ToList();
        return s[s.Count / 2];
    }

    static double R(double s) => Math.Round(s, 2);

    public JsonObject ToJson(DateTime now, string step = null)
    {
        var last = new JsonObject(); var usual = new JsonObject();
        foreach (var r in runs) last[r.Step] = R(r.Seconds);
        foreach (var s in times.Keys) if (Usual(s) is { } u) usual[s] = R(u);
        return new JsonObject
        {
            ["active"] = new JsonArray(active.Select(a => (JsonNode)new JsonObject { ["step"] = a.Key, ["seconds"] = R((now - a.Value.From).TotalSeconds), ["atLeast"] = !a.Value.Whole }).ToArray()),
            ["passed"] = new JsonArray(passed.Select(p => (JsonNode)p).ToArray()),
            ["taken"] = new JsonArray(taken.Select(p => (JsonNode)p).ToArray()),
            ["before"] = runs.Count == 0 ? null : new JsonObject { ["step"] = runs[^1].Step, ["seconds"] = R(runs[^1].Seconds) },
            ["last"] = last, ["usual"] = usual,
            ["runs"] = new JsonArray(runs.Where(r => step == null || r.Step.Equals(step, StringComparison.OrdinalIgnoreCase)).TakeLast(20).Reverse()
                .Select(r => (JsonNode)new JsonObject { ["step"] = r.Step, ["at"] = r.From.ToString("HH:mm:ss"), ["seconds"] = R(r.Seconds), ["whole"] = r.Whole }).ToArray())
        };
    }
}
