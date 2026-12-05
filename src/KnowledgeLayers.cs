// Knowledge layers: where the agent's knowledge comes from (docs/KNOWLEDGE_LAYERS.md) - one scheme for coding rules, risk
// rules, lessons, knowledge sources and documentation templates (later skills and workflows).
//
//   levels      built-in · company (TCAGENT_COMPANY) · user (%LOCALAPPDATA%\TcAgent) · team (TCAGENT_TEAM, ";"-separated:
//               a shared folder or Git repository per team) · project (<solution>\.tcagent)
//   platforms   an automation framework a project is built on: <company>\platforms\<name>\, <user>\platforms\<name>\, the
//               roots in TCAGENT_PLATFORMS (a repository of its own) and <solution>\.tcagent\platforms\<name>\ (a platform a
//               plugin package brought for this project, PluginPackages.cs). Which platform: .tcagent\config.json
//               {"platforms": [...]}, otherwise detected from the referenced libraries / terms listed in platform.md; ambiguous =
//               ask the user.
//   order       built-in → company → user → team → company·platform → user·platform → project·platform → project (the later
//               one wins)
//   files       one topic / lesson per file: <root>\<kind>\<name>.md; the former single file <root>\<kind>.md is read too
//   front matter (Agent Skills format): name, description at the top, TcAgent's own fields under metadata:
//               tcagent-locked (later levels may not replace or disable the file), tcagent-force (a user file stays against
//               a platform file), tcagent-scope, tcagent-owner, tcagent-version
//   disabled    <root>\disabled.json {"disabled": ["coding-rules/naming", ...]} - switches files off without changing them
//
// Pure file logic (no IDE), so the unit tests link this file.
//
// SPDX-License-Identifier: MIT
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace TcAgent;

public static class KnowledgeLayers
{
    // ------------------------------------------------------------------ roots
    /// <summary>Test hooks: replace the user root and the built-in root.</summary>
    public static string UserRootOverride, BuiltInRootOverride;
    /// <summary>The version checked against tcagent-requires-tcagent; the tests set it.</summary>
    public static string TcAgentVersion = Program.ServerVersion;

    public static string UserRoot => UserRootOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent");
    /// <summary>The package (knowledge\ next to TcAgent.exe) or a newer version the user took over (BuiltInKnowledge.cs).</summary>
    public static string BuiltInRoot => BuiltInRootOverride ?? BuiltInKnowledge.ActiveRoot();
    public static string CompanyRoot => Expand(Environment.GetEnvironmentVariable("TCAGENT_COMPANY"));
    /// <summary>The team levels (TCAGENT_TEAM, ";"-separated) - between the user and the platform; shared like the company level.</summary>
    public static List<string> TeamRoots => ExpandList(Environment.GetEnvironmentVariable("TCAGENT_TEAM")).Take(5).ToList();
    public static string TeamRoot => TeamRoots.FirstOrDefault();
    /// <summary>The team root a new file may be written to directly: a plain shared folder. A team kept in Git changes by pull
    /// request only (promote); without TCAGENT_TEAM there is no team level.</summary>
    public static string TeamWriteRoot() =>
        TeamRoot is not { } t ? throw new ArgumentException("no team level - set TCAGENT_TEAM (a shared folder or Git repository of the team)")
        : IsGitRepo(t) ? throw new ArgumentException($"the team level {t} is a Git repository - create the file at scope=personal or project and promote it (pull request)")
        : t;

    /// <summary>A shared level kept in Git is changed by pull request only; a plain shared folder directly (after asking).</summary>
    public static bool IsGitRepo(string root) =>
        !string.IsNullOrEmpty(root) && Directory.Exists(root) && (Directory.Exists(Path.Combine(root, ".git")) || File.Exists(Path.Combine(root, ".git")));
    public static string ProjectRoot(string solutionDir) => string.IsNullOrEmpty(solutionDir) ? null : Path.Combine(solutionDir, ".tcagent");

    static string Expand(string p) => string.IsNullOrWhiteSpace(p) ? null : Environment.ExpandEnvironmentVariables(p.Trim().Trim('"'));

    // ------------------------------------------------------------------ settings.json "env"
    static string SettingsFile => Path.Combine(UserRoot, "settings.json");

    /// <summary>Sets the variables of settings.json "env" in this process where the environment does not set them already.</summary>
    public static void ApplySettingsEnv(string settingsFile = null)
    {
        try
        {
            var sf = settingsFile ?? SettingsFile;
            if (!File.Exists(sf) || JsonNode.Parse(File.ReadAllText(sf))?["env"] is not JsonObject env) return;
            foreach (var (k, v) in env)
                if (v != null && string.IsNullOrEmpty(Environment.GetEnvironmentVariable(k))) { Environment.SetEnvironmentVariable(k, v.ToString()); fromSettings.Add(k); }
        }
        catch { }
    }

    /// <summary>The variables this process took from settings.json (the others come from the environment and stay).</summary>
    static readonly HashSet<string> fromSettings = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>settings.json read again (Reload.cs): changed values take effect, removed ones go; what the environment set
    /// itself stays. Returns what changed ("TCAGENT_TEAM: D:\old → D:\new").</summary>
    public static List<string> ReloadSettingsEnv(string settingsFile = null)
    {
        var changes = new List<string>();
        JsonObject env = null;
        var sf = settingsFile ?? SettingsFile;
        try { if (File.Exists(sf)) env = JsonNode.Parse(File.ReadAllText(sf))?["env"] as JsonObject; }
        catch (Exception ex) { changes.Add("settings.json is invalid - kept the old values: " + ex.Message); return changes; }
        env ??= new JsonObject();
        foreach (var k in fromSettings.ToList())
            if (!env.ContainsKey(k))
            {
                changes.Add($"{k}: removed");
                Environment.SetEnvironmentVariable(k, null);
                fromSettings.Remove(k);
            }
        foreach (var (k, v) in env)
        {
            if (v == null) continue;
            var now = Environment.GetEnvironmentVariable(k);
            if (!string.IsNullOrEmpty(now) && !fromSettings.Contains(k)) continue;     // the environment wins
            if (now != v.ToString()) changes.Add($"{k}: {(string.IsNullOrEmpty(now) ? "(not set)" : now)} → {v}");
            Environment.SetEnvironmentVariable(k, v.ToString());
            fromSettings.Add(k);
        }
        return changes;
    }

    /// <summary>A setting of settings.json "env" (empty value removes it); also applied to this process. Returns the file.</summary>
    public static string SetSetting(string name, string value)
    {
        if (string.IsNullOrWhiteSpace(name) || !Regex.IsMatch(name, "^TCAGENT_[A-Z0-9_]+$")) throw new ArgumentException("name: a TCAGENT_ setting, e.g. TCAGENT_TEAM");
        var root = File.Exists(SettingsFile) ? JsonNode.Parse(File.ReadAllText(SettingsFile)) as JsonObject ?? new JsonObject() : new JsonObject();
        if (root["env"] is not JsonObject env) root["env"] = env = new JsonObject();
        if (string.IsNullOrWhiteSpace(value)) env.Remove(name); else env[name] = value.Trim();
        Directory.CreateDirectory(UserRoot);
        File.WriteAllText(SettingsFile, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        Environment.SetEnvironmentVariable(name, string.IsNullOrWhiteSpace(value) ? null : value.Trim());
        return SettingsFile;
    }
    static IEnumerable<string> ExpandList(string v) => (v ?? "").Split(';').Select(Expand).Where(x => x != null);

    public sealed record Layer(string Level, string Platform, string Root, int Rank)
    {
        /// <summary>The name of the team when there are several team levels.</summary>
        public string Team { get; init; }
        /// <summary>A platform of TCAGENT_PLATFORMS ranks like the company level but is no company folder: "repo · id".</summary>
        public string Label => Platform != null ? $"{(IsOwnPlatformRepo(this) ? "repo" : Level)} · {Platform}" : Team != null ? $"{Level} · {Team}" : Level;
    }

    // ------------------------------------------------------------------ front matter
    public sealed class FrontMatter
    {
        public readonly Dictionary<string, string> Top = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, string> Meta = new(StringComparer.OrdinalIgnoreCase);
        public string Body = "";
        public string Get(string key) => Meta.TryGetValue("tcagent-" + key, out var v) ? v : Top.TryGetValue(key, out var t) ? t : null;
        public bool Flag(string key) => (Get(key) ?? "").Trim().Equals("true", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>YAML front matter (subset: key: value, and the metadata block with one level of key: value).</summary>
    public static FrontMatter ParseFrontMatter(string text)
    {
        var fm = new FrontMatter();
        text = (text ?? "").Replace("\r\n", "\n").TrimStart('﻿');
        if (!text.StartsWith("---\n")) { fm.Body = text; return fm; }
        var end = text.IndexOf("\n---", 4, StringComparison.Ordinal);
        if (end < 0) { fm.Body = text; return fm; }
        bool inMeta = false;
        string lastKey = null;
        foreach (var raw in text[4..end].Split('\n'))
        {
            if (raw.Trim().Length == 0 || raw.TrimStart().StartsWith("#")) continue;
            var indented = raw.StartsWith(" ") || raw.StartsWith("\t");
            var m = Regex.Match(raw.Trim(), @"^([\w.-]+)\s*:\s*(.*)$");
            if (!m.Success)
            {
                // continuation of a folded value (e.g. a long description)
                if (lastKey != null && indented) { var d = inMeta ? fm.Meta : fm.Top; d[lastKey] = (d[lastKey] + " " + raw.Trim()).Trim(); }
                continue;
            }
            var key = m.Groups[1].Value;
            var val = Unquote(m.Groups[2].Value.Trim());
            if (!indented) { inMeta = key.Equals("metadata", StringComparison.OrdinalIgnoreCase) && val.Length == 0; if (!inMeta) fm.Top[key] = val; lastKey = inMeta ? null : key; }
            else if (inMeta) { fm.Meta[key] = val; lastKey = key; }
            else if (lastKey != null) fm.Top[lastKey] = (fm.Top[lastKey] + " " + raw.Trim()).Trim();
        }
        var bodyStart = text.IndexOf('\n', end + 4);
        fm.Body = bodyStart < 0 ? "" : text[(bodyStart + 1)..];
        return fm;
    }

    static string Unquote(string v) => v.Length >= 2 && (v[0] == '"' && v[^1] == '"' || v[0] == '\'' && v[^1] == '\'') ? v[1..^1] : v;

    // ------------------------------------------------------------------ platforms
    public sealed class PlatformDef
    {
        public string Name, Description;
        public readonly List<string> Roots = new();       // company / external roots of the platform (user roots are separate)
        public readonly List<string> Libraries = new();   // library name patterns (* and ?)
        public readonly List<string> Terms = new();       // words that identify the framework in the project files
        // the icon of the Knowledge window (internal#496): platform.md "icon" / "iconDark" / "iconBackground", checked like
        // the icon of a plugin (Plugins.IconFile); a refused one is only a warning (IconWarning) and the default tile is shown
        public string Icon, IconDark, IconBackground, IconWarning;
    }

    /// <summary>The icon fields of a platform.md (the first folder of the platform that names one wins).</summary>
    static void ReadPlatformIcon(PlatformDef def, string dir, FrontMatter fm)
    {
        string F(string k) => fm.Top.TryGetValue(k, out var v) && v.Trim().Length > 0 ? v : null;
        if (def.Icon != null || def.IconDark != null || def.IconWarning != null || F("icon") == null && F("iconDark") == null && F("iconBackground") == null) return;
        var warnings = new List<string>();
        def.Icon = Plugins.IconFile(dir, F("icon"), "icon", warnings, "platform");
        def.IconDark = Plugins.IconFile(dir, F("iconDark"), "iconDark", warnings, "platform");
        def.IconBackground = Plugins.IconColor(F("iconBackground"), warnings);
        def.IconWarning = warnings.Count == 0 ? null : string.Join("; ", warnings);
        if (def.IconWarning != null) Log.Info($"Platform {def.Name}: {def.IconWarning} - the default platform tile is shown");
    }

    public sealed class PlatformInfo
    {
        public readonly List<string> Active = new();
        public readonly List<string> Ambiguous = new();
        public readonly List<PlatformDef> Known = new();
        public string Reason = "";
        public bool Configured;
        /// <summary>Platforms that would match only through a disabled PLC project (internal#498): not counted, with the reason.</summary>
        public readonly Dictionary<string, string> NotCounted = new(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The platforms defined on this PC (company, TCAGENT_PLATFORMS, user) and - with a solution - those in
    /// &lt;solution&gt;\.tcagent\platforms.</summary>
    public static List<PlatformDef> KnownPlatforms(string solutionDir = null)
    {
        var defs = new List<PlatformDef>();
        void AddDir(string dir)
        {
            if (dir == null || !Directory.Exists(dir)) return;
            var file = Path.Combine(dir, "platform.md");
            var fm = File.Exists(file) ? ParseFrontMatter(File.ReadAllText(file)) : new FrontMatter();
            var name = (fm.Top.TryGetValue("name", out var n) && n.Length > 0 ? n : Path.GetFileName(dir.TrimEnd('\\', '/'))).Trim();
            var def = defs.FirstOrDefault(d => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (def == null) defs.Add(def = new PlatformDef { Name = name });
            def.Roots.Add(dir);
            if (def.Description == null && fm.Top.TryGetValue("description", out var desc)) def.Description = desc;
            ReadPlatformIcon(def, dir, fm);
            foreach (var (key, list) in new[] { ("libraries", def.Libraries), ("terms", def.Terms) })
            {
                var v = fm.Get("detect-" + key) ?? (fm.Top.TryGetValue(key, out var x) ? x : null);
                if (v != null) list.AddRange(SplitList(v).Where(s => !list.Contains(s, StringComparer.OrdinalIgnoreCase)));
            }
        }
        void AddPlatformsOf(string root)
        {
            var p = root == null ? null : Path.Combine(root, "platforms");
            if (p != null && Directory.Exists(p)) foreach (var d in Directory.GetDirectories(p).OrderBy(x => x, StringComparer.OrdinalIgnoreCase)) AddDir(d);
        }
        AddPlatformsOf(CompanyRoot);
        foreach (var r in ExpandList(Environment.GetEnvironmentVariable("TCAGENT_PLATFORMS")))
            if (File.Exists(Path.Combine(r, "platform.md"))) AddDir(r); else AddPlatformsOf(r);
        // user platform folders: they count as a platform even without a company definition; the same for the platform
        // folders of the project (a plugin package installed for the project brings them) - those need a platform.md
        void AddOwn(string platformsDir, bool needsDefinition)
        {
            foreach (var d in Directory.Exists(platformsDir) ? Directory.GetDirectories(platformsDir).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray() : Array.Empty<string>())
            {
                var name = Path.GetFileName(d);
                if (defs.Any(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) continue;
                var file = Path.Combine(d, "platform.md");
                if (File.Exists(file)) { AddDir(d); defs.Last().Roots.Remove(d); }
                else if (!needsDefinition) defs.Add(new PlatformDef { Name = name });
            }
        }
        AddOwn(Path.Combine(UserRoot, "platforms"), false);
        if (ProjectRoot(solutionDir) is { } pr) AddOwn(Path.Combine(pr, "platforms"), true);
        return defs;
    }

    /// <summary>"[A, B*]", "A, B" or "A B" → items.</summary>
    static IEnumerable<string> SplitList(string v) =>
        v.Trim().TrimStart('[').TrimEnd(']').Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(s => Unquote(s.Trim())).Where(s => s.Length > 0);

    static bool Wildcard(string pattern, string text) =>
        Regex.IsMatch(text, "^" + Regex.Escape(pattern).Replace(@"\*", ".*").Replace(@"\?", ".") + "$", RegexOptions.IgnoreCase);

    public static PlatformInfo Platforms(string solutionDir)
    {
        var pi = new PlatformInfo();
        pi.Known.AddRange(KnownPlatforms(solutionDir));
        var cfg = ReadConfig(solutionDir);
        if (cfg?["platforms"] is JsonArray arr)
        {
            pi.Configured = true;
            pi.Active.AddRange(arr.Select(x => x?.ToString()).Where(x => !string.IsNullOrWhiteSpace(x)));
            pi.Reason = "configured in .tcagent\\config.json";
            return pi;
        }
        if (pi.Known.Count == 0 || string.IsNullOrEmpty(solutionDir)) { pi.Reason = "no platforms defined"; return pi; }
        var libs = ReferencedLibraries(solutionDir);
        var projectText = new Lazy<string>(() => ProjectText(solutionDir));
        var hits = new List<(PlatformDef Def, string Why)>();
        foreach (var d in pi.Known)
        {
            var lib = libs.FirstOrDefault(l => d.Libraries.Any(p => Wildcard(p, l)));
            if (lib != null) { hits.Add((d, "library " + lib)); continue; }
            var term = d.Terms.FirstOrDefault(t => projectText.Value.Contains(t, StringComparison.OrdinalIgnoreCase));
            if (term != null) hits.Add((d, "term " + term));
        }
        // what only a disabled PLC project would bring: not counted, but said why (internal#498)
        var off = PlcProjects(solutionDir).Where(p => p.Disabled).ToList();
        if (off.Count > 0)
            foreach (var d in pi.Known.Where(d => !hits.Any(h => h.Def == d)))
            {
                var why = off.Select(p => (p.Name, Lib: LibrariesOf(p.File).FirstOrDefault(l => d.Libraries.Any(x => Wildcard(x, l))),
                                           Term: d.Terms.FirstOrDefault(t => ReadText(p.File).Contains(t, StringComparison.OrdinalIgnoreCase))))
                             .FirstOrDefault(x => x.Lib != null || x.Term != null);
                if (why.Name != null) pi.NotCounted[d.Name] = $"{(why.Lib != null ? "library " + why.Lib : "term " + why.Term)} only in PLC project {why.Name}, which is disabled";
            }
        if (hits.Count == 1) { pi.Active.Add(hits[0].Def.Name); pi.Reason = "detected: " + hits[0].Why; }
        else if (hits.Count > 1)
        {
            pi.Ambiguous.AddRange(hits.Select(h => h.Def.Name));
            pi.Reason = "several platforms match (" + string.Join(", ", hits.Select(h => $"{h.Def.Name}: {h.Why}")) + ") - ask the user which one";
        }
        else pi.Reason = "no platform detected" + (pi.NotCounted.Count > 0 ? " (not counted: " + string.Join("; ", pi.NotCounted.Select(n => $"{n.Key}: {n.Value}")) + ")" : "");
        return pi;
    }

    public static JsonObject ReadConfig(string solutionDir)
    {
        var f = ProjectRoot(solutionDir) is { } r ? Path.Combine(r, "config.json") : null;
        try { return f != null && File.Exists(f) ? JsonNode.Parse(File.ReadAllText(f)) as JsonObject : null; }
        catch { return null; }
    }

    /// <summary>Writes the platforms of the project into .tcagent\config.json (other keys stay).</summary>
    public static string SetPlatforms(string solutionDir, IEnumerable<string> names)
    {
        var root = ProjectRoot(solutionDir) ?? throw new Exception("No solution open - the platform is stored in <solution>\\.tcagent\\config.json");
        var f = Path.Combine(root, "config.json");
        var cfg = ReadConfig(solutionDir) ?? new JsonObject();
        var list = names.Select(n => n.Trim()).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (list.Count == 0) cfg.Remove("platforms");
        else cfg["platforms"] = new JsonArray(list.Select(n => (JsonNode)n).ToArray());
        Directory.CreateDirectory(root);
        File.WriteAllText(f, cfg.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        return f;
    }

    /// <summary>Library names referenced by the enabled PLC projects below the solution folder (placeholders and libraries);
    /// a PLC project that is disabled in TwinCAT does not count (internal#498).</summary>
    public static List<string> ReferencedLibraries(string solutionDir) =>
        PlcProjFiles(solutionDir).SelectMany(LibrariesOf).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Libraries referenced only by disabled PLC projects, with the project: shown greyed, not counted (internal#498).</summary>
    public static List<(string Library, string Project)> DisabledLibraries(string solutionDir)
    {
        var on = new HashSet<string>(ReferencedLibraries(solutionDir), StringComparer.OrdinalIgnoreCase);
        var list = new List<(string, string)>();
        foreach (var p in PlcProjects(solutionDir).Where(p => p.Disabled))
            foreach (var l in LibrariesOf(p.File))
                if (!on.Contains(l) && !list.Any(x => x.Item1.Equals(l, StringComparison.OrdinalIgnoreCase))) list.Add((l, p.Name));
        return list.OrderBy(x => x.Item1, StringComparer.OrdinalIgnoreCase).ToList();
    }

    static IEnumerable<string> LibrariesOf(string plcproj) =>
        Regex.Matches(ReadText(plcproj), @"<(?:PlaceholderReference|LibraryReference)\s+Include=""([^"",]+)").Select(m => m.Groups[1].Value.Trim());

    static string ReadText(string f) { try { return File.ReadAllText(f); } catch { return ""; } }

    /// <summary>A .plcproj below the solution folder, and whether its PLC project is disabled in TwinCAT.</summary>
    public sealed record PlcProject(string Name, string File, bool Disabled);

    /// <summary>The .plcproj files below the solution folder. Disabled is read from the .tsproj (&lt;Plc&gt;&lt;Project
    /// Disabled="true" PrjFilePath=..&gt;) or, for a PLC project in its own file, from the .tsproj reference (&lt;Project
    /// File="X.xti" Disabled="true"&gt;) or the .xti; PrjFilePath is relative to the file it is written in. A .plcproj that
    /// no .tsproj names counts as enabled (as before).</summary>
    public static List<PlcProject> PlcProjects(string solutionDir)
    {
        if (string.IsNullOrEmpty(solutionDir) || !Directory.Exists(solutionDir)) return new List<PlcProject>();
        var opt = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 5, IgnoreInaccessible = true };
        List<string> Find(string pattern)
        {
            try { return Directory.EnumerateFiles(solutionDir, pattern, opt).Where(f => !f.Contains(@"\_Boot\") && !f.Contains(@"\bin\")).Take(50).ToList(); }
            catch { return new List<string>(); }
        }
        var off = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var ts in Find("*.tsproj"))
        {
            try
            {
                var tsDir = Path.GetDirectoryName(ts)!;
                foreach (var p in XDocument.Load(ts).Descendants().Where(e => e.Name.LocalName == "Project" && e.Parent?.Name.LocalName == "Plc"))
                {
                    var disabled = IsTrue(p.Attribute("Disabled"));
                    var prj = (string)p.Attribute("PrjFilePath");
                    var bases = new List<string> { tsDir };
                    if (prj == null && (string)p.Attribute("File") is string xti
                        && Directory.GetFiles(tsDir, Path.GetFileName(xti), SearchOption.AllDirectories).FirstOrDefault() is string xf)
                    {
                        var xp = XDocument.Load(xf).Descendants().FirstOrDefault(e => e.Name.LocalName == "Project" && e.Attribute("PrjFilePath") != null);
                        if (xp != null) { prj = (string)xp.Attribute("PrjFilePath"); disabled |= IsTrue(xp.Attribute("Disabled")); bases.Insert(0, Path.GetDirectoryName(xf)!); }
                    }
                    if (prj == null) continue;
                    var full = bases.Select(b => Path.GetFullPath(Path.Combine(b, prj))).FirstOrDefault(File.Exists);
                    if (full != null) off[full] = off.TryGetValue(full, out var o) ? o && disabled : disabled;   // enabled in one .tsproj = enabled
                }
            }
            catch { }
        }
        return Find("*.plcproj").Select(f => Path.GetFullPath(f))
                                .Select(f => new PlcProject(Path.GetFileNameWithoutExtension(f), f, off.TryGetValue(f, out var d) && d)).ToList();
    }

    static bool IsTrue(System.Xml.Linq.XAttribute a) => a != null && ((string)a).Trim().Equals("true", StringComparison.OrdinalIgnoreCase);

    /// <summary>The .plcproj files of the enabled PLC projects.</summary>
    static IEnumerable<string> PlcProjFiles(string solutionDir) => PlcProjects(solutionDir).Where(p => !p.Disabled).Select(p => p.File);

    static string ProjectText(string solutionDir)
    {
        var sb = new StringBuilder();
        foreach (var f in PlcProjFiles(solutionDir)) sb.Append(ReadText(f));
        return sb.ToString();
    }

    // ------------------------------------------------------------------ layers
    // fixed ranks: the order of the levels (later wins); platforms between user and project
    const int RankBuiltIn = 0, RankCompany = 10, RankUser = 20, RankTeam = 25, RankPlatform = 30, RankProjectPlatform = 900, RankProject = 1000;

    /// <summary>The name of a layer for the window and the commands: user, project, team:&lt;folder&gt;, platform:&lt;name&gt; (the
    /// user's), company-platform:&lt;name&gt;, project-platform:&lt;name&gt; ...</summary>
    public static string LevelName(Layer l) =>
        l.Platform != null ? (l.Level == "company" ? (IsOwnPlatformRepo(l) ? "repo-platform:" : "company-platform:") : l.Level == "project" ? "project-platform:" : "platform:") + l.Platform
        : l.Team != null ? "team:" + l.Team : l.Level;

    /// <summary>A platform root on the company level (otherwise it comes from TCAGENT_PLATFORMS: repo-platform:&lt;name&gt;).</summary>
    /// <summary>A platform layer of the company rank outside the company root: a folder of TCAGENT_PLATFORMS (repo-platform:).</summary>
    public static bool IsOwnPlatformRepo(Layer l) => l.Platform != null && l.Level == "company" && !UnderCompany(l.Root);

    static bool UnderCompany(string root) =>
        CompanyRoot is { } c && Path.GetFullPath(root).StartsWith(Path.GetFullPath(c).TrimEnd('\\', '/') + "\\", StringComparison.OrdinalIgnoreCase);

    public static List<Layer> Layers(string solutionDir, IEnumerable<string> platforms)
    {
        var list = new List<Layer>();
        void Add(string level, string platform, string root, int rank) { if (root != null) list.Add(new Layer(level, platform, root, rank)); }
        Add("built-in", null, BuiltInRoot, RankBuiltIn);
        Add("company", null, CompanyRoot, RankCompany);
        Add("user", null, UserRoot, RankUser);
        var teams = TeamRoots;
        for (int t = 0; t < teams.Count; t++)
            list.Add(new Layer("team", null, teams[t], RankTeam + t) { Team = teams.Count > 1 ? Path.GetFileName(teams[t].TrimEnd('\\', '/')) : null });
        var known = KnownPlatforms(solutionDir);
        int i = 0;
        foreach (var p in platforms ?? Enumerable.Empty<string>())
        {
            var def = known.FirstOrDefault(d => d.Name.Equals(p, StringComparison.OrdinalIgnoreCase));
            foreach (var r in def?.Roots ?? new List<string>()) Add("company", p, r, RankPlatform + 2 * i);
            Add("user", p, Path.Combine(UserRoot, "platforms", def?.Name ?? p), RankPlatform + 2 * i + 1);
            // a platform installed for the project (plugin package): only when its folder is there
            if (ProjectRoot(solutionDir) is { } pr && Path.Combine(pr, "platforms", def?.Name ?? p) is var pp && Directory.Exists(pp))
                Add("project", p, pp, RankProjectPlatform + i);
            i++;
        }
        Add("project", null, ProjectRoot(solutionDir), RankProject);
        return list;
    }

    // ------------------------------------------------------------------ entries
    public sealed class Entry
    {
        public string Kind, Name, Path, Status = "active", Reason;
        public Layer Layer;
        public FrontMatter Meta;
        public bool Locked => Meta?.Flag("locked") == true;
        public bool Force => Meta?.Flag("force") == true;
        public bool Active => Status is "active" or "forced";
        public string Key => Kind + "/" + Name;
    }

    /// <summary>All files of a kind on all layers with their status. replaceByName: rules (a later file with the same name
    /// replaces the earlier one); otherwise all are collected (lessons, knowledge). extraCompany / extraProject: the paths of
    /// the former environment variables and folder names (files or folders).</summary>
    public static List<Entry> Resolve(string kind, string solutionDir, IEnumerable<string> platforms, bool replaceByName,
                                      IEnumerable<string> extraCompany = null, IEnumerable<string> extraProject = null, string pattern = "*.md",
                                      string folderFile = null)
    {
        // folder kinds (skills, workflows): one folder per entry with its main file (SKILL.md / WORKFLOW.md), name = folder name
        if (folderFile != null)
        {
            var found = new List<Entry>();
            foreach (var layer in Layers(solutionDir, platforms))
            {
                var root = Path.Combine(layer.Root, kind);
                if (!Directory.Exists(root)) continue;
                foreach (var d in Directory.GetDirectories(root).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                {
                    var main = Path.Combine(d, folderFile);
                    if (!File.Exists(main)) continue;
                    FrontMatter fm;
                    try { fm = ParseFrontMatter(File.ReadAllText(main)); } catch { fm = new FrontMatter(); }
                    found.Add(new Entry { Kind = kind, Name = Path.GetFileName(d), Path = main, Layer = layer, Meta = fm });
                }
            }
            return ApplyRules(found.OrderBy(e => e.Layer.Rank).ToList(), solutionDir, replaceByName);
        }
        var layers = Layers(solutionDir, platforms);
        var all = new List<Entry>();
        void AddFile(Layer layer, string file, string name)
        {
            if (all.Any(e => e.Path.Equals(file, StringComparison.OrdinalIgnoreCase))) return;
            FrontMatter fm;
            try { fm = ParseFrontMatter(File.ReadAllText(file)); } catch { fm = new FrontMatter(); }
            all.Add(new Entry { Kind = kind, Name = name, Path = file, Layer = layer, Meta = fm });
        }
        void AddPath(Layer layer, string p)
        {
            if (p == null) return;
            if (Directory.Exists(p))
                foreach (var f in Directory.GetFiles(p, pattern).OrderBy(x => x, StringComparer.OrdinalIgnoreCase)) AddFile(layer, f, Path.GetFileNameWithoutExtension(f));
            else if (File.Exists(p)) AddFile(layer, p, Path.GetFileNameWithoutExtension(p));
        }
        // the former environment variables (TCAGENT_RULES ...) count as company level
        foreach (var p in extraCompany ?? Enumerable.Empty<string>())
            if (Expand(p) is { } x) AddPath(new Layer("company", null, x, RankCompany), x);
        foreach (var layer in layers)
        {
            AddPath(layer, Path.Combine(layer.Root, kind + ".md"));
            AddPath(layer, Path.Combine(layer.Root, kind));
            if (layer.Level == "project" && layer.Platform == null) foreach (var p in extraProject ?? Enumerable.Empty<string>()) AddPath(layer, p);
        }
        all = all.OrderBy(e => e.Layer.Rank).ToList();     // stable: the order within a level stays
        return ApplyRules(all, solutionDir, replaceByName);
    }

    /// <summary>Replace / locked / force (replaceByName) and disabled.json on entries sorted by rank.</summary>
    static List<Entry> ApplyRules(List<Entry> all, string solutionDir, bool replaceByName)
    {
        if (replaceByName)
        {
            var current = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in all)
            {
                if (!current.TryGetValue(e.Name, out var cur)) { current[e.Name] = e; continue; }
                if (cur.Locked && e.Layer.Rank > cur.Layer.Rank)
                { e.Status = "refused"; e.Reason = $"the file of {cur.Layer.Label} is locked"; continue; }
                if (cur.Force && cur.Layer.Level == "user" && e.Layer.Platform != null)
                { e.Status = "replaced"; e.Reason = $"kept against it: forced file of {cur.Layer.Label}"; cur.Status = "forced"; continue; }
                cur.Status = "replaced"; cur.Reason = $"replaced by {e.Layer.Label} (same name)";
                current[e.Name] = e;
            }
        }
        // switched off in a disabled.json - a locked file only by its owner (the company level, or the team for its own files),
        // not by a user or a project
        var disabled = DisabledKeys(solutionDir);
        foreach (var e in all.Where(x => x.Active))
            if (disabled.TryGetValue(e.Key, out var by))
            {
                if (e.Locked && !(by.Level == "company" || by.Level == "team" && e.Layer.Level == "team")) e.Reason = "locked - cannot be switched off";
                else { e.Status = "disabled"; e.Reason = "switched off in " + by.Label; }
            }
        // what needs another TcAgent or a plugin that does not fit stays visible, but does not take effect (PluginRequirements.cs)
        foreach (var e in all.Where(x => x.Active))
            if (PluginRequirements.MissingTcAgent(e.Meta?.Get(PluginRequirements.TcAgentKey), TcAgentVersion) is { } old) { e.Status = PluginRequirements.TcAgentStatus; e.Reason = old; }
        var needing = all.Where(e => e.Active && !string.IsNullOrWhiteSpace(e.Meta?.Get(PluginRequirements.Key))).ToList();
        if (needing.Count > 0)
        {
            var plugins = Plugins.Usable(solutionDir);
            foreach (var e in needing)
                if (PluginRequirements.Missing(e.Meta.Get(PluginRequirements.Key), plugins) is { } missing) { e.Status = PluginRequirements.Status; e.Reason = missing; }
        }
        // modules switched off: what needs them waits, what only names their tools gets a note
        var off = OffModules(solutionDir);
        if (off.Count > 0)
        {
            var known = Modules.All.Select(m => m.Id).Concat(off).ToList();
            foreach (var e in all.Where(x => x.Active))
            {
                if (PluginRequirements.MissingModules(e.Meta?.Get(PluginRequirements.ModuleKey), off, known) is { } missing)
                { e.Status = PluginRequirements.ModuleStatus; e.Reason = missing; }
                else if (string.IsNullOrEmpty(e.Reason) && PluginRequirements.OffModuleNote(e.Meta?.Body, off, Modules.Of) is { } note) e.Reason = note;
            }
        }
        else
            foreach (var e in all.Where(x => x.Active && !string.IsNullOrWhiteSpace(x.Meta?.Get(PluginRequirements.ModuleKey))))
                if (PluginRequirements.MissingModules(e.Meta.Get(PluginRequirements.ModuleKey), off, Modules.All.Select(m => m.Id).ToList()) is { } missing)
                { e.Status = PluginRequirements.ModuleStatus; e.Reason = missing; }
        return all;
    }

    static HashSet<string> OffModules(string solutionDir)
    {
        try
        {
            var plugins = Plugins.Found(solutionDir);
            return Modules.Off(Modules.Effective(solutionDir, plugins.Select(p => (p.Id, p.Name, p.Description, 0))));
        }
        catch (Exception ex) { Log.Error("modules: " + ex.Message); return new HashSet<string>(StringComparer.OrdinalIgnoreCase); }
    }

    // ------------------------------------------------------------------ disabled.json
    static string DisabledFile(string root) => root == null ? null : Path.Combine(root, "disabled.json");

    /// <summary>key ("coding-rules/naming") → the level that switched it off (company, user, project).</summary>
    public static Dictionary<string, Layer> DisabledKeys(string solutionDir)
    {
        var d = new Dictionary<string, Layer>(StringComparer.OrdinalIgnoreCase);
        foreach (var (level, root, rank) in new[] { ("company", CompanyRoot, RankCompany), ("user", UserRoot, RankUser) }
                                             .Concat(TeamRoots.Select((r, i) => ("team", r, RankTeam + i))).Append(("project", ProjectRoot(solutionDir), RankProject)))
        {
            var f = DisabledFile(root);
            if (f == null || !File.Exists(f)) continue;
            try
            {
                if (JsonNode.Parse(File.ReadAllText(f))?["disabled"] is JsonArray arr)
                    foreach (var k in arr.Select(x => x?.ToString()).Where(x => !string.IsNullOrWhiteSpace(x))) d[k!] = new Layer(level, null, root, rank);
            }
            catch { }
        }
        return d;
    }

    /// <summary>Switches an entry off or on at a level (user or project). Returns the file.</summary>
    public static string SetDisabled(string solutionDir, string level, string key, bool disabled)
    {
        var root = level.Equals("project", StringComparison.OrdinalIgnoreCase) ? ProjectRoot(solutionDir) ?? throw new Exception("No solution open")
                 : level.Equals("user", StringComparison.OrdinalIgnoreCase) ? UserRoot
                 : throw new Exception("scope: user or project");
        var f = DisabledFile(root);
        var list = new List<string>();
        try { if (File.Exists(f) && JsonNode.Parse(File.ReadAllText(f))?["disabled"] is JsonArray arr) list.AddRange(arr.Select(x => x?.ToString()).Where(x => x != null)!); } catch { }
        list.RemoveAll(x => x.Equals(key, StringComparison.OrdinalIgnoreCase));
        if (disabled) list.Add(key);
        Directory.CreateDirectory(root);
        File.WriteAllText(f, new JsonObject { ["disabled"] = new JsonArray(list.OrderBy(x => x).Select(x => (JsonNode)x).ToArray()) }
                                .ToJsonString(new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        return f;
    }

    // ------------------------------------------------------------------ splitting a former single file
    /// <summary>Splits a single Markdown file (e.g. coding-rules.md) at its "## " headings into one file per topic in the
    /// folder of the same name. Returns (file, content) - written only if write is true; the single file is then renamed to
    /// *.md.split-&lt;time&gt; (kept as a backup, no longer read).</summary>
    public static List<(string File, string Content)> Split(string singleFile, bool write)
    {
        var text = File.ReadAllText(singleFile).Replace("\r\n", "\n");
        var folder = Path.Combine(Path.GetDirectoryName(singleFile)!, Path.GetFileNameWithoutExtension(singleFile));
        var parts = Regex.Split(text, @"^(?=## )", RegexOptions.Multiline);
        var result = new List<(string, string)>();
        var intro = parts[0].Trim();
        if (intro.Length > 0 && !Regex.IsMatch(intro, @"^#\s+[^\n]*$")) result.Add((Path.Combine(folder, "general.md"), intro + "\n"));
        foreach (var part in parts.Skip(1))
        {
            var title = part.Split('\n')[0][3..].Trim();
            var slug = Slug(title);
            var file = Path.Combine(folder, slug + ".md");
            for (int n = 2; result.Any(r => r.Item1.Equals(file, StringComparison.OrdinalIgnoreCase)) || write && File.Exists(file); n++) file = Path.Combine(folder, $"{slug}-{n}.md");
            result.Add((file, "# " + title + "\n" + part[(part.IndexOf('\n') + 1)..].TrimEnd() + "\n"));
        }
        if (write && result.Count > 0)
        {
            Directory.CreateDirectory(folder);
            foreach (var (f, c) in result) File.WriteAllText(f, c.Replace("\n", "\r\n"), new UTF8Encoding(false));
            File.Move(singleFile, singleFile + ".split-" + DateTime.Now.ToString("yyyyMMddHHmmss"));
        }
        return result;
    }

    public static string Slug(string title)
    {
        var s = Regex.Replace((title ?? "").ToLowerInvariant().Replace("ä", "ae").Replace("ö", "oe").Replace("ü", "ue").Replace("ß", "ss"), @"[^a-z0-9]+", "-").Trim('-');
        if (s.Length > 60) s = s[..60].TrimEnd('-');
        return s.Length == 0 ? "topic" : s;
    }

    /// <summary>Text for the agent: the active platform and, if ambiguous, what to do.</summary>
    public static string PlatformNote(PlatformInfo pi)
    {
        if (pi.Ambiguous.Count > 0)
            return $"PLATFORM UNCLEAR: {pi.Reason}. Ask the user with tc_ask_user which platform this project is built on " +
                   $"(options: {string.Join(", ", pi.Ambiguous)}, or none), then store it with tc_knowledge action=set_platform platforms=<name>.";
        if (pi.Active.Count > 0) return $"Platform: {string.Join(", ", pi.Active)} ({pi.Reason}).";
        return null;
    }
}
