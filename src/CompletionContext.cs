// Inline completion in the ST editor (TcAgent-internal#612): the project types as context for the code model. Reads the
// saved object files of the PLC project (.TcDUT, .TcPOU, .TcIO, .TcGVL), keeps per type a compact definition (structures,
// unions, enums, aliases, the interface of function blocks, functions and interfaces, global variables) and picks the
// types the object at the caret uses - with their sub-structures - for the model's extra context. It also finds members
// a suggestion uses that its type does not have.
// Pure: no IDE, no network. Used by vsbridge/GhostText.cs (net48), linked into the unit tests.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace TcAgent
{
    public sealed class PlcTypeIndex
    {
        /// <summary>One type of the project: Kind STRUCT, UNION, ENUM, ALIAS, FUNCTION_BLOCK, PROGRAM, FUNCTION, INTERFACE or GVL.
        /// Members: what can follow "x." (fields, inputs/outputs, methods, properties, enum values, global variables) with
        /// their type text. Locals: every variable of a POU, also the internal ones (for the POU's own code).</summary>
        public sealed class TypeInfo
        {
            public string Name, Kind, Text, Extends;
            public readonly List<string> Implements = new List<string>();
            public readonly Dictionary<string, string> Members = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public readonly Dictionary<string, string> Locals = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        public readonly Dictionary<string, TypeInfo> Types = new Dictionary<string, TypeInfo>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Global variable -> (GVL, type).</summary>
        public readonly Dictionary<string, (string Gvl, string Type)> Globals = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase);

        // ------------------------------------------------------------------ building

        public void Add(TypeInfo t)
        {
            if (t?.Name == null) return;
            Types[t.Name] = t;
            if (t.Kind == "GVL") foreach (var m in t.Members) if (!Globals.ContainsKey(m.Key)) Globals[m.Key] = (t.Name, m.Value);
        }

        static readonly object Gate = new object();
        static readonly Dictionary<string, (DateTime Stamp, List<TypeInfo> Types)> FileCache = new Dictionary<string, (DateTime, List<TypeInfo>)>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, (DateTime Read, PlcTypeIndex Index, string Signature)> DirCache = new Dictionary<string, (DateTime, PlcTypeIndex, string)>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The index of all object files under dir (without _Boot, _CompileInfo, _Libraries). Looks at the files at
        /// most every refreshSeconds and parses only files that changed.</summary>
        public static PlcTypeIndex For(string dir, int refreshSeconds = 10)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return new PlcTypeIndex();
            lock (Gate)
            {
                if (DirCache.TryGetValue(dir, out var c) && (DateTime.UtcNow - c.Read).TotalSeconds < refreshSeconds) return c.Index;
                var files = new List<(string Path, DateTime Stamp)>();
                try
                {
                    foreach (var f in Directory.EnumerateFiles(dir, "*.Tc*", SearchOption.AllDirectories))
                    {
                        if (!Regex.IsMatch(Path.GetExtension(f), @"^\.Tc(DUT|POU|IO|GVL)$", RegexOptions.IgnoreCase)) continue;
                        if (Regex.IsMatch(f, @"[\\/](_Boot|_CompileInfo|_Libraries|\.git)[\\/]", RegexOptions.IgnoreCase)) continue;
                        files.Add((f, File.GetLastWriteTimeUtc(f)));
                        if (files.Count > 5000) break;
                    }
                }
                catch { }
                var sig = string.Join("|", files.Select(x => x.Path + "@" + x.Stamp.Ticks));
                if (c.Index != null && c.Signature == sig) { DirCache[dir] = (DateTime.UtcNow, c.Index, sig); return c.Index; }
                var idx = new PlcTypeIndex();
                foreach (var (path, stamp) in files)
                {
                    if (!FileCache.TryGetValue(path, out var fc) || fc.Stamp != stamp)
                    {
                        List<TypeInfo> parsed;
                        try { parsed = ParseFile(File.ReadAllText(path)); } catch { parsed = new List<TypeInfo>(); }
                        FileCache[path] = fc = (stamp, parsed);
                    }
                    foreach (var t in fc.Types) idx.Add(t);
                }
                DirCache[dir] = (DateTime.UtcNow, idx, sig);
                return idx;
            }
        }

        /// <summary>The types of one object file (TcPlcObject XML).</summary>
        public static List<TypeInfo> ParseFile(string xml)
        {
            var list = new List<TypeInfo>();
            var root = XDocument.Parse(xml).Root;
            var obj = root?.Elements().FirstOrDefault(e => e.Name.LocalName is "DUT" || e.Name.LocalName is "POU" || e.Name.LocalName is "Itf" || e.Name.LocalName is "GVL");
            if (obj == null) return list;
            string Cdata(XElement e) => e == null ? "" : string.Concat(e.DescendantNodesAndSelf().OfType<XCData>().Select(x => x.Value));
            var decl = Cdata(obj.Element("Declaration"));
            TypeInfo t;
            if (obj.Name.LocalName == "GVL") t = ParseGvl((string)obj.Attribute("Name") ?? "", decl);
            else t = ParseDeclaration(decl);
            if (t == null) return list;
            if (obj.Name.LocalName == "POU" || obj.Name.LocalName == "Itf")
            {
                var sb = new StringBuilder(t.Text);
                foreach (var m in obj.Elements().Where(e => e.Name.LocalName == "Method"))
                {
                    var sig = MethodSignature(Cdata(m.Element("Declaration")), out var name, out var ret);
                    if (name == null) continue;
                    t.Members[name] = ret ?? "";
                    sb.Append('\n').Append(sig);
                }
                foreach (var p in obj.Elements().Where(e => e.Name.LocalName == "Property"))
                {
                    var head = Regex.Match(StripComments(Cdata(p.Element("Declaration"))), @"PROPERTY\s+(?:(?:PUBLIC|PRIVATE|PROTECTED|INTERNAL|ABSTRACT|FINAL)\s+)*([A-Za-z_]\w*)\s*:\s*([^\r\n;]+)", RegexOptions.IgnoreCase);
                    if (!head.Success) continue;
                    t.Members[head.Groups[1].Value] = head.Groups[2].Value.Trim();
                    sb.Append('\n').Append("PROPERTY ").Append(head.Groups[1].Value).Append(" : ").Append(head.Groups[2].Value.Trim());
                }
                if (t.Kind == "FUNCTION_BLOCK" || t.Kind == "INTERFACE" || t.Kind == "PROGRAM") sb.Append('\n').Append("END_").Append(t.Kind);
                t.Text = sb.ToString();
            }
            list.Add(t);
            return list;
        }

        // ------------------------------------------------------------------ declarations

        public static string StripComments(string s) =>
            Regex.Replace(s ?? "", @"\(\*.*?\*\)|//[^\n]*|\{[^}]*\}", "", RegexOptions.Singleline);

        static readonly Regex Section = new Regex(@"\b(VAR_INPUT|VAR_OUTPUT|VAR_IN_OUT|VAR_GLOBAL|VAR_INST|VAR_STAT|VAR_TEMP|VAR)\b([^\n]*)\n(.*?)\bEND_VAR\b", RegexOptions.IgnoreCase | RegexOptions.Singleline);

        /// <summary>The variables of declaration sections: (section, name, type text).</summary>
        public static IEnumerable<(string Section, string Name, string Type)> Variables(string decl)
        {
            foreach (Match s in Section.Matches(StripComments(decl).Replace("\r\n", "\n")))
            {
                var section = s.Groups[1].Value.ToUpperInvariant();
                foreach (var stmt in SplitStatements(s.Groups[3].Value))
                {
                    var m = Regex.Match(stmt, @"^\s*([A-Za-z_]\w*(?:\s*,\s*[A-Za-z_]\w*)*)\s*(?:AT\s+%\S+\s*)?:(?!=)\s*(.+?)\s*(?::=.*)?$", RegexOptions.Singleline);
                    if (!m.Success) continue;
                    var type = Regex.Replace(m.Groups[2].Value, @"\s+", " ").Trim();
                    foreach (var n in m.Groups[1].Value.Split(',')) yield return (section, n.Trim(), type);
                }
            }
        }

        /// <summary>Statements split at ';' outside brackets (an init value may hold ';' only in strings, stripped before).</summary>
        static IEnumerable<string> SplitStatements(string body)
        {
            int depth = 0, start = 0;
            for (int i = 0; i < body.Length; i++)
            {
                var ch = body[i];
                if (ch == '(' || ch == '[') depth++;
                else if (ch == ')' || ch == ']') depth--;
                else if (ch == ';' && depth <= 0) { yield return body.Substring(start, i - start); start = i + 1; }
            }
        }

        /// <summary>The type a declaration declares: a DUT (TYPE ... END_TYPE) or the interface of a POU or interface.</summary>
        public static TypeInfo ParseDeclaration(string decl)
        {
            var code = StripComments(decl).Replace("\r\n", "\n");
            var dut = Regex.Match(code, @"\bTYPE\s+([A-Za-z_]\w*)\s*(?:EXTENDS\s+([A-Za-z_][\w.]*)\s*)?:\s*(.*?)\bEND_TYPE\b", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (dut.Success)
            {
                var t = new TypeInfo { Name = dut.Groups[1].Value, Extends = dut.Groups[2].Success && dut.Groups[2].Value.Length > 0 ? dut.Groups[2].Value : null };
                var body = dut.Groups[3].Value.Trim();
                var st = Regex.Match(body, @"^(STRUCT|UNION)\b(.*?)\bEND_(?:STRUCT|UNION)\b", RegexOptions.IgnoreCase | RegexOptions.Singleline);
                if (st.Success)
                {
                    t.Kind = st.Groups[1].Value.ToUpperInvariant();
                    var sb = new StringBuilder("TYPE ").Append(t.Name).Append(t.Extends != null ? " EXTENDS " + t.Extends : "").Append(" :\n").Append(t.Kind).Append('\n');
                    foreach (var stmt in SplitStatements(st.Groups[2].Value))
                    {
                        var m = Regex.Match(stmt, @"^\s*([A-Za-z_]\w*(?:\s*,\s*[A-Za-z_]\w*)*)\s*(?:AT\s+%\S+\s*)?:(?!=)\s*(.+?)\s*(?::=.*)?$", RegexOptions.Singleline);
                        if (!m.Success) continue;
                        var type = Regex.Replace(m.Groups[2].Value, @"\s+", " ").Trim();
                        foreach (var n in m.Groups[1].Value.Split(',')) { t.Members[n.Trim()] = type; sb.Append("  ").Append(n.Trim()).Append(" : ").Append(type).Append(";\n"); }
                    }
                    t.Text = sb.Append("END_").Append(t.Kind).Append("\nEND_TYPE").ToString();
                    return t;
                }
                var en = Regex.Match(body, @"^\((.*)\)\s*([A-Za-z_]\w*)?\s*;?\s*$", RegexOptions.Singleline);
                if (en.Success)
                {
                    t.Kind = "ENUM";
                    var values = new List<string>();
                    foreach (var part in en.Groups[1].Value.Split(','))
                    {
                        var v = Regex.Match(part, @"^\s*([A-Za-z_]\w*)");
                        if (v.Success) { values.Add(v.Groups[1].Value); t.Members[v.Groups[1].Value] = t.Name; }
                    }
                    t.Text = "TYPE " + t.Name + " : (" + string.Join(", ", values) + ")" + (en.Groups[2].Success ? " " + en.Groups[2].Value : "") + ";\nEND_TYPE";
                    return t;
                }
                t.Kind = "ALIAS";
                t.Extends = null;
                var alias = Regex.Replace(body.TrimEnd(';', ' ', '\n'), @"\s+", " ");
                t.Members.Clear();
                t.Text = "TYPE " + t.Name + " : " + alias + ";\nEND_TYPE";
                t.Locals["__alias"] = alias;
                return t;
            }
            var pou = Regex.Match(code, @"^\s*(FUNCTION_BLOCK|PROGRAM|FUNCTION|INTERFACE)\s+(?:(?:PUBLIC|PRIVATE|INTERNAL|PROTECTED|ABSTRACT|FINAL)\s+)*([A-Za-z_]\w*)([^\n]*)", RegexOptions.IgnoreCase | RegexOptions.Multiline);
            if (!pou.Success) return null;
            var info = new TypeInfo { Kind = pou.Groups[1].Value.ToUpperInvariant(), Name = pou.Groups[2].Value };
            var rest = pou.Groups[3].Value;
            var ext = Regex.Match(rest, @"\bEXTENDS\s+([A-Za-z_][\w.]*(?:\s*,\s*[A-Za-z_][\w.]*)*)", RegexOptions.IgnoreCase);
            if (ext.Success)
            {
                var bases = ext.Groups[1].Value.Split(',').Select(x => x.Trim()).ToList();
                if (info.Kind == "INTERFACE") info.Implements.AddRange(bases); else info.Extends = bases[0];
            }
            var imp = Regex.Match(rest, @"\bIMPLEMENTS\s+([A-Za-z_][\w.]*(?:\s*,\s*[A-Za-z_][\w.]*)*)", RegexOptions.IgnoreCase);
            if (imp.Success) info.Implements.AddRange(imp.Groups[1].Value.Split(',').Select(x => x.Trim()));
            var ret = info.Kind == "FUNCTION" ? Regex.Match(rest, @":\s*([^\n;]+)").Groups[1].Value.Trim() : "";
            var head = new StringBuilder(info.Kind).Append(' ').Append(info.Name);
            if (info.Extends != null) head.Append(" EXTENDS ").Append(info.Extends);
            if (info.Kind == "INTERFACE" && info.Implements.Count > 0) head.Append(" EXTENDS ").Append(string.Join(", ", info.Implements));
            else if (info.Implements.Count > 0) head.Append(" IMPLEMENTS ").Append(string.Join(", ", info.Implements));
            if (ret.Length > 0) head.Append(" : ").Append(ret);
            var sb2 = new StringBuilder(head.ToString());
            string last = null;
            foreach (var (section, name, type) in Variables(decl))
            {
                info.Locals[name] = type;
                if (section != "VAR_INPUT" && section != "VAR_OUTPUT" && section != "VAR_IN_OUT") continue;
                if (info.Kind != "FUNCTION") info.Members[name] = type;
                if (section != last) { if (last != null) sb2.Append("\nEND_VAR"); sb2.Append('\n').Append(section); last = section; }
                sb2.Append("\n  ").Append(name).Append(" : ").Append(type).Append(';');
            }
            if (last != null) sb2.Append("\nEND_VAR");
            if (info.Kind == "FUNCTION") sb2.Append("\nEND_FUNCTION");
            info.Text = sb2.ToString();
            return info;
        }

        /// <summary>"METHOD Name : Ret (a : INT; b : BOOL)" from a method declaration.</summary>
        static string MethodSignature(string decl, out string name, out string ret)
        {
            name = null; ret = null;
            var code = StripComments(decl);
            var head = Regex.Match(code, @"METHOD\s+(?:(?:PUBLIC|PRIVATE|PROTECTED|INTERNAL|ABSTRACT|FINAL)\s+)*([A-Za-z_]\w*)\s*(?::\s*([^\r\n;]+))?", RegexOptions.IgnoreCase);
            if (!head.Success) return null;
            name = head.Groups[1].Value;
            ret = head.Groups[2].Success ? head.Groups[2].Value.Trim() : null;
            // a private or protected method cannot be called from outside: not a member for "fb."
            if (Regex.IsMatch(code, @"METHOD\s+(?:\w+\s+)*?(PRIVATE|PROTECTED)\b", RegexOptions.IgnoreCase)) { name = null; return null; }
            var args = Variables(decl).Where(v => v.Section == "VAR_INPUT" || v.Section == "VAR_IN_OUT" || v.Section == "VAR_OUTPUT")
                                      .Select(v => (v.Section == "VAR_OUTPUT" ? "OUT " : v.Section == "VAR_IN_OUT" ? "IN_OUT " : "") + v.Name + " : " + v.Type);
            return "METHOD " + name + (ret != null ? " : " + ret : "") + " (" + string.Join("; ", args) + ")";
        }

        static TypeInfo ParseGvl(string name, string decl)
        {
            if (string.IsNullOrEmpty(name)) return null;
            var t = new TypeInfo { Kind = "GVL", Name = name };
            foreach (var (section, n, type) in Variables(decl)) if (section == "VAR_GLOBAL") t.Members[n] = type;
            t.Text = "VAR_GLOBAL (" + name + ")";
            return t;
        }

        /// <summary>Every variable of a declaration (any head: also METHOD, ACTION, PROPERTY) -> its type text.</summary>
        public static Dictionary<string, string> Locals(string declaration)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (_, n, t) in Variables(declaration ?? "")) d[n] = t;
            return d;
        }

        // ------------------------------------------------------------------ type texts

        /// <summary>The named type behind a type text: ARRAY [..] OF T, POINTER TO T, REFERENCE TO T, STRING(80) -> T.</summary>
        public static string BaseName(string type)
        {
            if (string.IsNullOrWhiteSpace(type)) return null;
            var t = type.Trim();
            for (int i = 0; i < 5; i++)
            {
                var m = Regex.Match(t, @"^(?:ARRAY\s*\[.*?\]\s*OF|POINTER\s+TO|REFERENCE\s+TO)\s+(.*)$", RegexOptions.IgnoreCase | RegexOptions.Singleline);
                if (!m.Success) break;
                t = m.Groups[1].Value.Trim();
            }
            var n = Regex.Match(t, @"^([A-Za-z_][\w.]*)");
            return n.Success ? n.Groups[1].Value : null;
        }

        static bool IsArray(string type) => type != null && Regex.IsMatch(type.Trim(), @"^ARRAY\b", RegexOptions.IgnoreCase);

        TypeInfo Find(string name)
        {
            if (name == null) return null;
            if (Types.TryGetValue(name, out var t)) return t;
            var dot = name.LastIndexOf('.');                       // a namespace in front (Lib.Type)
            return dot > 0 && Types.TryGetValue(name.Substring(dot + 1), out t) ? t : null;
        }

        /// <summary>Follows ALIAS types.</summary>
        TypeInfo Resolve(string name)
        {
            var t = Find(name);
            for (int i = 0; t != null && t.Kind == "ALIAS" && i < 5; i++) t = Find(BaseName(t.Locals.TryGetValue("__alias", out var a) ? a : null)) ?? t;
            return t;
        }

        /// <summary>The members of a type with those of its bases; complete = every base type is known.</summary>
        public Dictionary<string, string> AllMembers(TypeInfo t, out bool complete)
        {
            complete = true;
            var all = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var todo = new Queue<TypeInfo>(); todo.Enqueue(t);
            while (todo.Count > 0)
            {
                var x = todo.Dequeue();
                if (x == null || !seen.Add(x.Name)) continue;
                foreach (var m in x.Members) if (!all.ContainsKey(m.Key)) all[m.Key] = m.Value;
                var bases = new List<string>();
                if (x.Extends != null) bases.Add(x.Extends);
                if (x.Kind == "INTERFACE") bases.AddRange(x.Implements);
                foreach (var b in bases) { var bt = Resolve(b); if (bt == null) complete = false; else todo.Enqueue(bt); }
            }
            return all;
        }

        // ------------------------------------------------------------------ context for the model

        /// <summary>The definitions of the project types the code uses, as one ST text for the model, at most maxChars.
        /// declaration: the declaration of the object at the caret; code: the code around the caret (implementation).
        /// Order: the declaration's types in their order, then globals used in the code - stable while typing, so the
        /// server's prompt cache keeps working. Types used near the caret win when the space runs out. Sub-structures
        /// follow their parents (depth 3). names: the types taken, for the log.</summary>
        public string Context(string declaration, string code, string nearCaret, int maxChars, out List<string> names)
        {
            names = new List<string>();
            if (Types.Count == 0) return "";
            var own = ParseDeclaration(declaration ?? "");
            var locals = Locals(declaration);
            var all = (declaration ?? "") + "\n" + (code ?? "");
            var words = new HashSet<string>(Regex.Matches(StripComments(Regex.Replace(all, @"'[^']*'", "")), @"[A-Za-z_]\w*").Cast<Match>().Select(m => m.Value), StringComparer.OrdinalIgnoreCase);
            var near = new HashSet<string>(Regex.Matches(StripComments(nearCaret ?? ""), @"[A-Za-z_]\w*").Cast<Match>().Select(m => m.Value), StringComparer.OrdinalIgnoreCase);

            // candidates in a stable order: (type, near caret?)
            var order = new List<string>();
            var nearTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Want(string typeText, bool isNear)
            {
                var b = BaseName(typeText);
                var t = Resolve(b);
                if (t == null || t.Kind == "GVL") return;
                if (!order.Contains(t.Name, StringComparer.OrdinalIgnoreCase)) order.Add(t.Name);
                if (isNear) nearTypes.Add(t.Name);
            }
            if (own != null && own.Extends != null) Want(own.Extends, true);
            if (own != null) foreach (var i in own.Implements) Want(i, false);
            foreach (var l in locals) Want(l.Value, near.Contains(l.Key));
            // globals the code uses (not shadowed by a local)
            var globals = new List<(string Name, string Gvl, string Type)>();
            foreach (var w in words.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                if (!locals.ContainsKey(w) && Globals.TryGetValue(w, out var g)) globals.Add((w, g.Gvl, g.Type));
            foreach (var gvl in Types.Values.Where(x => x.Kind == "GVL" && words.Contains(x.Name)))
                foreach (var m in gvl.Members) if (words.Contains(m.Key) && !globals.Any(x => x.Name.Equals(m.Key, StringComparison.OrdinalIgnoreCase))) globals.Add((m.Key, gvl.Name, m.Value));
            foreach (var g in globals) Want(g.Type, near.Contains(g.Name));
            // types named directly in the code (enum values E.Value, function calls, FB types)
            foreach (var w in words) { var t = Find(w); if (t != null && t.Kind != "GVL" && !order.Contains(t.Name, StringComparer.OrdinalIgnoreCase) && (t.Kind == "ENUM" || t.Kind == "FUNCTION")) { order.Add(t.Name); if (near.Contains(w)) nearTypes.Add(t.Name); } }

            // sub-structures, bases and member types: after their parent, up to depth 3
            var expanded = new List<string>();
            var depthOf = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            void Expand(string name, int depth, bool isNear)
            {
                var t = Resolve(name);
                if (t == null || depth > 3) return;
                if (depthOf.ContainsKey(t.Name)) { if (isNear) nearTypes.Add(t.Name); return; }
                depthOf[t.Name] = depth; expanded.Add(t.Name);
                if (isNear) nearTypes.Add(t.Name);
                if (t.Extends != null) Expand(BaseName(t.Extends), depth + 1, isNear);
                if (t.Kind == "STRUCT" || t.Kind == "UNION" || t.Kind == "FUNCTION_BLOCK" || t.Kind == "INTERFACE")
                    foreach (var m in t.Members.Values) { var b = BaseName(m); if (Resolve(b) != null) Expand(b, depth + 1, isNear); }
            }
            foreach (var n in order) Expand(n, 0, nearTypes.Contains(n));

            // the space: near the caret first, then the rest; printed in the stable order
            var take = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int used = 0;
            var globalText = globals.Count == 0 ? "" : "VAR_GLOBAL\n" + string.Concat(globals.Select(g => "  " + g.Name + " : " + g.Type + ";  // " + g.Gvl + "\n")) + "END_VAR\n";
            if (globalText.Length > maxChars / 3) globalText = "";
            used += globalText.Length;
            foreach (var pass in new[] { true, false })
                foreach (var n in expanded.Where(x => nearTypes.Contains(x) == pass).OrderBy(x => depthOf[x]))
                {
                    var len = Resolve(n).Text.Length + 1;
                    if (used + len > maxChars) continue;
                    take.Add(n); used += len;
                }
            var sb = new StringBuilder();
            foreach (var n in expanded) if (take.Contains(n)) { sb.Append(Resolve(n).Text).Append('\n'); names.Add(n); }
            sb.Append(globalText);
            return sb.ToString();
        }

        // ------------------------------------------------------------------ spelling

        /// <summary>The spellings of the names the project knows: the types, their members and the global variables.</summary>
        public IEnumerable<string> Names()
        {
            foreach (var t in Types.Values)
            {
                yield return t.Name;
                foreach (var m in t.Members.Keys) yield return m;
            }
        }

        /// <summary>ST is case-insensitive, the model copies whatever case is near the caret. Each name of the suggestion
        /// (outside strings and comments) gets the spelling of the first list that knows it - declared names, project types,
        /// then the most frequent spelling in the editor text; keywords, data types and TRUE/FALSE follow keywordCase
        /// (upper | lower | preserve). changed: what was respelled, for the log.</summary>
        public static string NormalizeCase(string suggestion, IEnumerable<IEnumerable<string>> knownByPriority, string editorText,
                                           ISet<string> keywords, string keywordCase, out List<string> changed)
        {
            changed = new List<string>();
            if (string.IsNullOrEmpty(suggestion)) return suggestion;
            var spelling = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var list in knownByPriority)
                foreach (var n in list ?? Enumerable.Empty<string>())
                    if (!string.IsNullOrEmpty(n) && !spelling.ContainsKey(n)) spelling[n] = n;
            if (!string.IsNullOrEmpty(editorText))
            {
                var clean = Regex.Replace(editorText, @"'[^'\n]*'|""[^""\n]*""|\(\*.*?\*\)|//[^\n]*", " ", RegexOptions.Singleline);
                foreach (var g in Regex.Matches(clean, @"\b[A-Za-z_]\w*\b").Cast<Match>().Select(m => m.Value)
                                       .GroupBy(x => x, StringComparer.OrdinalIgnoreCase))
                    if (!spelling.ContainsKey(g.Key))
                        spelling[g.Key] = g.GroupBy(x => x, StringComparer.Ordinal).OrderByDescending(x => x.Count())
                                           .ThenBy(x => x.Key.Any(char.IsUpper) ? 0 : 1).First().Key;
            }
            var sb = new StringBuilder();
            var changes = new List<string>();
            int i = 0;
            foreach (Match m in Regex.Matches(suggestion, @"'[^'\n]*'?|""[^""\n]*""?|\(\*.*?(\*\)|$)|//[^\n]*|(?<![\w#])[A-Za-z_]\w*", RegexOptions.Singleline))
            {
                sb.Append(suggestion, i, m.Index - i);
                i = m.Index + m.Length;
                var w = m.Value;
                if (!char.IsLetter(w[0]) && w[0] != '_') { sb.Append(w); continue; }          // a string or a comment
                string to = w;
                if (keywords != null && (keywords.Contains(w) || w.Equals("TRUE", StringComparison.OrdinalIgnoreCase) || w.Equals("FALSE", StringComparison.OrdinalIgnoreCase)))
                    to = keywordCase == "lower" ? w.ToLowerInvariant() : keywordCase == "preserve" ? w : w.ToUpperInvariant();
                else if (spelling.TryGetValue(w, out var known)) to = known;
                if (to != w) changes.Add(w + "->" + to);
                sb.Append(to);
            }
            sb.Append(suggestion, i, suggestion.Length - i);
            changed = changes.Distinct().ToList();
            return sb.ToString();
        }

        // ------------------------------------------------------------------ members a suggestion invents

        static readonly Regex Chain = new Regex(@"(?<![\w.^])([A-Za-z_]\w*)((?:\s*\[[^\[\]]*\])*(?:\s*\^)?(?:\s*\.\s*[A-Za-z_]\w*(?:\s*\[[^\[\]]*\])*(?:\s*\^)?)+)");

        /// <summary>The first member access in code[from..] that the project types say does not exist, e.g.
        /// "'Status.Speed': AxisStatus has no member Speed"; null when all known accesses are fine. Only types whose
        /// definition (with all base types) is in the project are checked - library types are not. declaration: the
        /// declaration of the object at the caret (its variables); code: the text with the suggestion.</summary>
        public string UnknownMember(string declaration, string code, int from)
        {
            if (Types.Count == 0 || string.IsNullOrEmpty(code)) return null;
            var own = ParseDeclaration(declaration ?? "");
            var locals = Locals(declaration);
            var clean = Regex.Replace(code, @"'[^'\n]*'|""[^""\n]*""|\(\*.*?\*\)|//[^\n]*", m => new string(' ', m.Length), RegexOptions.Singleline);
            foreach (Match m in Chain.Matches(clean))
            {
                if (m.Index + m.Length <= from) continue;
                var head = m.Groups[1].Value;
                if (head.Equals("THIS", StringComparison.OrdinalIgnoreCase) || head.Equals("SUPER", StringComparison.OrdinalIgnoreCase)) continue;
                TypeInfo t;
                string typeText = null;
                if (locals.TryGetValue(head, out var lt)) typeText = lt;
                else if (Globals.TryGetValue(head, out var g)) typeText = g.Type;
                if (typeText != null) t = Resolve(BaseName(typeText));
                else
                {
                    t = Find(head);                                  // GVL.x, Enum.Value
                    if (t == null || (t.Kind != "GVL" && t.Kind != "ENUM")) continue;
                }
                var path = head;
                foreach (Match x in Regex.Matches(m.Groups[2].Value, @"\.\s*([A-Za-z_]\w*)"))
                {
                    var p = x.Groups[1].Value;
                    if (t == null) break;
                    var members = AllMembers(t, out var complete);
                    if (!members.TryGetValue(p, out var mt))
                    {
                        if (!complete) break;                        // it may come from a base type outside the project
                        // only a member the suggestion wrote (it ends after the caret), never one already in the editor
                        var at = m.Groups[2].Index + x.Groups[1].Index;
                        if (at + p.Length <= from) break;
                        return $"'{path}.{p}': {t.Name} has no member {p}";
                    }
                    path += "." + p;
                    t = t.Kind == "ENUM" ? null : Resolve(BaseName(mt));
                }
            }
            return null;
        }
    }
}
