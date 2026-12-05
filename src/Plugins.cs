// Plugins: own tools for TcAgent as separate programs that speak MCP over stdin/stdout (any language).
//
// A plugin is a folder with a plugin.json below "plugins" on a level of the knowledge:
//   company <TCAGENT_COMPANY>\plugins, team <TCAGENT_TEAM>\plugins, user %LOCALAPPDATA%\TcAgent\plugins,
//   project <solution>\.tcagent\plugins
//   {
//     "id": "line-check",                 lower-case letters, digits, "-"
//     "name": "Line check", "description": "...", "version": "1.0.0",
//     "command": "python", "args": ["server.py"],          relative paths: in the plugin folder
//     "tools": { "count_lines": "read", "fix_header": "write", "reset_counter": "runtime" },
//              a tool may also be { "class": "read", "description": "..." } - the description is shown before the install
//     "timeoutSec": 600
//   }
// TcAgent starts the program, lists its tools (MCP tools/list) and offers them as x_<id>_<tool> ("-" becomes "_"). Every call
// goes through the policy, the confirmation and the audit log like a built-in tool, with the class declared in "tools"; a tool
// that is not declared counts as changing and is confirmed before every call. A plugin reaches TwinCAT through TcAgent: the
// request "tcagent/call" {name, arguments} runs a built-in tool with all its checks (target whitelist, guards, backups,
// confirmations) - never another plugin's tool. Nothing stops a separate program from talking to ADS itself; that is why
// plugins of the project and team levels run only after the user approved exactly this content once (TcAgent.exe plugins
// approve), and the company level can forbid plugins or allow only listed ones (modules.json, Modules.cs).
//
// SPDX-License-Identifier: MIT
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace TcAgent;

public static class Plugins
{
    public sealed class Plugin
    {
        public string Id, Name, Description, Version, Command, Folder, Level, Hash, Status = "ready", Reason;
        // "icon" / "iconDark" of the plugin.json: the full path of a valid file, null without one or when it was refused
        // (IconWarning says why - the plugin still loads, the window shows the default plugin icon)
        public string Icon, IconDark, IconWarning;
        public string IconBackground;           // "iconBackground": the tile colour "#RRGGBB" behind a transparent icon, null = neutral
        public List<string> Args = new();
        public Dictionary<string, ToolClass?> Tools = new(StringComparer.OrdinalIgnoreCase);
        // "tools": { "<tool>": { "class": ..., "description": ... } } - what the tool does, for the install dialog (optional)
        public Dictionary<string, string> ToolDescriptions = new(StringComparer.OrdinalIgnoreCase);
        public int TimeoutSec = 600;
        public bool Ready => Status == "ready";
        public string Prefix => "x_" + Id.Replace('-', '_') + "_";
    }

    static readonly Regex IdRx = new(@"^[a-z][a-z0-9-]{1,30}$");

    // tool name → plugin id and declared class (filled when plugins are found or started)
    static readonly ConcurrentDictionary<string, string> toolPlugin = new(StringComparer.OrdinalIgnoreCase);
    static readonly ConcurrentDictionary<string, ToolClass?> toolClass = new(StringComparer.OrdinalIgnoreCase);

    public static string IdOfTool(string tool) => toolPlugin.TryGetValue(tool, out var id) ? id : null;
    public static bool IsPluginTool(string tool) => tool.StartsWith("x_", StringComparison.Ordinal) && toolPlugin.ContainsKey(tool);

    /// <summary>Declared class of a plugin tool; a tool without a declaration counts as changing (and is confirmed).</summary>
    public static ToolClass ClassOf(string tool) => toolClass.TryGetValue(tool, out var c) && c != null ? c.Value : ToolClass.ProjectWrite;
    public static bool Undeclared(string tool) => IsPluginTool(tool) && !(toolClass.TryGetValue(tool, out var c) && c != null);

    static ToolClass? ParseClass(string s) => s?.Trim().ToLowerInvariant() switch
    {
        "read" => ToolClass.Read, "write" => ToolClass.ProjectWrite, "runtime" => ToolClass.RuntimeWrite, _ => null
    };

    // ------------------------------------------------------------------ finding
    /// <summary>The plugins as a skill sees them: like Found, and a plugin switched off in the modules is not ready.</summary>
    public static List<Plugin> Usable(string solutionDir)
    {
        var found = Found(solutionDir);
        var off = Modules.Off(Modules.Effective(solutionDir, found.Select(p => (p.Id, p.Name, p.Description, 0))));
        foreach (var p in found.Where(p => p.Ready && off.Contains("plugin:" + p.Id))) p.Status = "switched off";
        return found;
    }

    /// <summary>All plugin folders on the levels with their status (ready, needs approval, not allowed, invalid, duplicate).
    /// The higher level wins for the same id (company before team before user before project).</summary>
    public static List<Plugin> Found(string solutionDir)
    {
        var list = new List<Plugin>();
        var policy = CompanyPolicy(out var allowed);
        foreach (var l in Modules.Levels(solutionDir))
        {
            var root = Path.Combine(l.Root, "plugins");
            if (!Directory.Exists(root)) continue;
            foreach (var d in Directory.GetDirectories(root).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                var f = Path.Combine(d, "plugin.json");
                if (!File.Exists(f)) continue;
                // being uninstalled or replaced (PluginPackages.cs): not a plugin any more - finish the move if the folder is free now
                if (File.Exists(Path.Combine(d, PluginPackages.UninstallMarker))) { PluginPackages.FinishPending(d); continue; }
                var p = new Plugin { Folder = d, Level = l.Name, Id = Path.GetFileName(d).ToLowerInvariant(), Name = Path.GetFileName(d) };
                list.Add(p);
                try { ReadManifest(p, f); }
                catch (Exception ex) { p.Status = "invalid"; p.Reason = "plugin.json: " + ex.Message; continue; }
                if (list.Any(x => x != p && x.Id == p.Id)) { p.Status = "duplicate"; p.Reason = "a plugin with this id is already on " + list.First(x => x.Id == p.Id).Level; continue; }
                try { p.Hash = HashOf(d); } catch (Exception ex) { p.Status = "invalid"; p.Reason = "not readable: " + ex.Message; continue; }
                if (policy == "none") { p.Status = "not allowed"; p.Reason = "the company level allows no plugins"; continue; }
                if (policy == "listed" && !allowed.Contains(p.Hash)) { p.Status = "not allowed"; p.Reason = "not in the allowed plugins of the company level (sha256 " + p.Hash + ")"; continue; }
                if (l.Name is "project" or "team" && !Approved().Contains(p.Hash))
                { p.Status = "needs approval"; p.Reason = $"from the {l.Name} level - runs after TcAgent.exe plugins approve {p.Id}" + (l.Name == "project" ? " --solution <sln>" : ""); continue; }
            }
        }
        foreach (var p in list.Where(p => p.Status is not ("invalid" or "duplicate")))
            foreach (var (t, c) in p.Tools) { toolPlugin[p.Prefix + t] = p.Id; toolClass[p.Prefix + t] = c; }
        return list;
    }

    internal static void ReadManifest(Plugin p, string file)
    {
        var o = JsonNode.Parse(File.ReadAllText(file)) as JsonObject ?? throw new Exception("not a JSON object");
        p.Id = o["id"]?.ToString()?.Trim() ?? throw new Exception("\"id\" is missing");
        if (!IdRx.IsMatch(p.Id)) throw new Exception($"id '{p.Id}': lower-case letters, digits and '-', 2-31 characters");
        p.Name = o["name"]?.ToString() ?? p.Id;
        p.Description = o["description"]?.ToString();
        p.Version = o["version"]?.ToString();
        p.Command = o["command"]?.ToString()?.Trim();
        if (string.IsNullOrEmpty(p.Command)) throw new Exception("\"command\" is missing");
        if (o["args"] is JsonArray a) p.Args = a.Select(x => x?.ToString() ?? "").ToList();
        if (o["timeoutSec"] is JsonValue tv && tv.TryGetValue<int>(out var ts) && ts > 0) p.TimeoutSec = Math.Min(ts, 3600);
        if (o["tools"] is JsonObject tools)
            foreach (var (name, cls) in tools)
            {
                if (!Regex.IsMatch(name, @"^[A-Za-z0-9_]{1,40}$")) throw new Exception($"tool '{name}': letters, digits, _");
                // "read" or { "class": "read", "description": "..." }
                var text = cls is JsonObject co ? co["class"]?.ToString() : cls?.ToString();
                var c = ParseClass(text);
                if (c == null) throw new Exception($"tool '{name}': class read, write or runtime");
                p.Tools[name] = c;
                if (cls is JsonObject cd && cd["description"] is JsonNode dn)
                {
                    if (dn is not JsonValue dv || !dv.TryGetValue<string>(out var desc)) throw new Exception($"tool '{name}': description is not a text");
                    desc = Regex.Replace(desc, @"\s+", " ").Trim();
                    if (desc.Length > 300) desc = desc[..299] + "…";
                    if (desc.Length > 0) p.ToolDescriptions[name] = desc;
                }
            }
        if ((p.Prefix + "x").Length + p.Tools.Keys.DefaultIfEmpty("").Max(k => k.Length) > 64) throw new Exception("id + tool name longer than 64 characters");
        // the icon never makes a plugin invalid: a refused one is a warning and the default icon
        var folder = Path.GetDirectoryName(Path.GetFullPath(file))!;
        var warnings = new List<string>();
        p.Icon = IconFile(folder, o["icon"], "icon", warnings);
        p.IconDark = IconFile(folder, o["iconDark"], "iconDark", warnings);
        p.IconBackground = IconColor(o["iconBackground"], warnings);
        p.IconWarning = warnings.Count == 0 ? null : string.Join("; ", warnings);
        if (p.IconWarning != null) Log.Info($"Plugin {p.Id}: {p.IconWarning} - the default plugin icon is shown");
    }

    /// <summary>The smallest PNG icon (pixels): the 32 DIP tile at 200 %.</summary>
    public const int MinPngPixels = 64;

    /// <summary>The largest icon file of a plugin (bytes).</summary>
    public const int MaxIconBytes = 64 * 1024;

    /// <summary>The full path of an icon of the plugin.json ("icon", "iconDark"), or null (none, or refused - with a warning):
    /// a relative path inside the plugin folder (no absolute path, no "..", no URL), an SVG with an svg root or a PNG of at
    /// least 64x64 pixels, at most 64 KB. The file is part of the plugin folder and so of its sha256.</summary>
    internal static string IconFile(string folder, JsonNode value, string field, List<string> warnings)
    {
        if (value == null) return null;
        if (value is not JsonValue v || !v.TryGetValue<string>(out var rel)) { warnings.Add($"\"{field}\" is not a text (a path relative to the plugin folder)"); return null; }
        return IconFile(folder, rel, field, warnings, "plugin");
    }

    /// <summary>The same checks for an icon path given as text - also of a platform (platform.md "icon", internal#496);
    /// owner names the folder in the warnings ("plugin", "platform").</summary>
    internal static string IconFile(string folder, string rel, string field, List<string> warnings, string owner)
    {
        if (rel == null) return null;
        string Refuse(string why) { warnings.Add($"\"{field}\" {why}"); return null; }
        rel = rel.Trim().Trim('"', '\'').Trim();
        if (rel.Length == 0) return null;
        if (rel.Contains("://") || rel.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) return Refuse($"'{rel}': a URL is not allowed - a file in the {owner} folder");
        if (Path.IsPathRooted(rel) || rel.Contains(':') || rel.StartsWith("\\") || rel.StartsWith("/"))
            return Refuse($"'{rel}': an absolute path is not allowed - a path relative to the {owner} folder");
        if (rel.Split('/', '\\').Any(s => s == "..")) return Refuse($"'{rel}': \"..\" is not allowed - the icon must be inside the {owner} folder");
        var root = Path.GetFullPath(folder).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(root, rel));
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return Refuse($"'{rel}' is outside the {owner} folder");
        var ext = Path.GetExtension(full).ToLowerInvariant();
        if (ext is not (".svg" or ".png")) return Refuse($"'{rel}': SVG or PNG only");
        var fi = new FileInfo(full);
        if (!fi.Exists) return Refuse($"'{rel}' not found");
        if (fi.LinkTarget != null) return Refuse($"'{rel}' is a link - a plain file in the {owner} folder");
        if (fi.Length > MaxIconBytes) return Refuse($"'{rel}' is larger than {MaxIconBytes / 1024} KB ({fi.Length / 1024} KB)");
        try
        {
            var bytes = File.ReadAllBytes(full);
            var why = ext == ".png" ? CheckPng(bytes) : CheckSvg(bytes);
            return why == null ? full : Refuse($"'{rel}': {why}");
        }
        catch (Exception ex) { return Refuse($"'{rel}' not readable: {ex.Message}"); }
    }

    /// <summary>"iconBackground": a colour "#RRGGBB" (the tile behind a transparent icon), or null - none, or refused with a warning.</summary>
    internal static string IconColor(JsonNode value, List<string> warnings)
    {
        if (value == null) return null;
        var s = value is JsonValue v && v.TryGetValue<string>(out var t) ? t.Trim() : null;
        return IconColor(s ?? value.ToJsonString().Trim('"'), warnings, s == null);
    }

    /// <summary>"iconBackground" given as text (also of a platform.md); bad = not a text at all.</summary>
    internal static string IconColor(string value, List<string> warnings, bool bad = false)
    {
        if (value == null) return null;
        var s = value.Trim().Trim('"', '\'').Trim();
        if (!bad && Regex.IsMatch(s, "^#[0-9A-Fa-f]{6}$")) return s.ToUpperInvariant();
        warnings.Add($"\"iconBackground\" '{s}': a colour \"#RRGGBB\" - the neutral tile is used");
        return null;
    }

    static string CheckPng(byte[] b)
    {
        byte[] sig = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        if (b.Length < 24 || !b.AsSpan(0, 8).SequenceEqual(sig) || Encoding.ASCII.GetString(b, 12, 4) != "IHDR") return "not a PNG file";
        int w = (b[16] << 24) | (b[17] << 16) | (b[18] << 8) | b[19], h = (b[20] << 24) | (b[21] << 16) | (b[22] << 8) | b[23];
        return w < MinPngPixels || h < MinPngPixels ? $"{w}x{h} pixels - at least {MinPngPixels}x{MinPngPixels} (128x128 recommended; it is scaled down, also for 200 % DPI)" : null;
    }

    static string CheckSvg(byte[] b)
    {
        try
        {
            var settings = new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Prohibit, XmlResolver = null };
            using var r = System.Xml.XmlReader.Create(new MemoryStream(b), settings);
            r.MoveToContent();
            if (r.LocalName != "svg") return $"not an SVG file (root <{r.LocalName}>)";
            while (r.Read()) { }                      // the whole file must be well-formed
            return null;
        }
        catch (Exception ex) { return "not a valid SVG file: " + ex.Message.Split('\n')[0].Trim(); }
    }

    /// <summary>SHA-256 over the relative paths and contents of all files of the plugin folder (without .git) - an approval
    /// counts for exactly this content.</summary>
    public static string HashOf(string folder)
    {
        using var sha = SHA256.Create();
        var files = Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = false })
                             .Where(f => !f.Substring(folder.Length).Split('\\', '/').Any(s => s is ".git" or "__pycache__"))
                             .OrderBy(f => f, StringComparer.Ordinal).ToList();
        if (files.Count > 5000) throw new Exception("more than 5000 files");
        long total = 0;
        foreach (var f in files)
        {
            var rel = Encoding.UTF8.GetBytes(Path.GetRelativePath(folder, f).Replace('\\', '/') + "\n");
            sha.TransformBlock(rel, 0, rel.Length, null, 0);
            var bytes = File.ReadAllBytes(f);
            total += bytes.Length;
            if (total > 500L * 1024 * 1024) throw new Exception("more than 500 MB");
            var len = Encoding.UTF8.GetBytes(bytes.Length + "\n");
            sha.TransformBlock(len, 0, len.Length, null, 0);
            sha.TransformBlock(bytes, 0, bytes.Length, null, 0);
        }
        sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
        return Convert.ToHexString(sha.Hash!).ToLowerInvariant();
    }

    public static string ClassName(ToolClass? c) => c switch { ToolClass.Read => "read", ToolClass.RuntimeWrite => "runtime", null => "undeclared", _ => "write" };

    /// <summary>May a plugin with this content run by the company rules? why: the reason when not.</summary>
    public static bool CompanyAllows(string hash, out string why)
    {
        var policy = CompanyPolicy(out var allowed);
        why = policy == "none" ? "the company level allows no plugins"
            : policy == "listed" && !allowed.Contains(hash ?? "") ? "not in the allowed plugins of the company level (sha256 " + hash + ")" : null;
        return why == null;
    }

    /// <summary>"all" (default), "none" or "listed" - from the company level's modules.json.</summary>
    static string CompanyPolicy(out HashSet<string> allowed)
    {
        allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var company = Modules.Levels(null).FirstOrDefault(l => l.Name == "company");
        var o = company == null ? null : Modules.Read(company);
        if (o?["allowedPlugins"] is JsonArray a) foreach (var x in a) if (x?.ToString() is { } h) allowed.Add(h.Trim());
        var p = o?["plugins"]?.ToString()?.Trim().ToLowerInvariant();
        return p is "none" or "listed" ? p : "all";
    }

    // ------------------------------------------------------------------ approvals (per Windows user)
    static string ApprovalsFile => Path.Combine(KnowledgeLayers.UserRoot, "plugins-approved.json");

    static HashSet<string> Approved()
    {
        try { return (JsonNode.Parse(File.ReadAllText(ApprovalsFile)) as JsonArray)?.Select(x => x?.ToString()).Where(x => x != null).ToHashSet(StringComparer.OrdinalIgnoreCase)! ?? new(); }
        catch { return new(StringComparer.OrdinalIgnoreCase); }
    }

    public static void Approve(string hash) { var all = Approved(); if (all.Add(hash)) SaveApproved(all); }
    public static void Revoke(string hash) { var all = Approved(); if (all.Remove(hash)) SaveApproved(all); }

    static void SaveApproved(HashSet<string> all)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ApprovalsFile)!);
        File.WriteAllText(ApprovalsFile, new JsonArray(all.Order().Select(x => (JsonNode)x).ToArray()).ToJsonString(), new UTF8Encoding(false));
    }

    // ------------------------------------------------------------------ running plugins
    /// <summary>The started plugins of one TcAgent process (MCP server); restarted when the solution (project level) changes.</summary>
    public sealed class Manager : IDisposable
    {
        readonly Func<string, JsonObject, JsonObject> callBuiltIn;
        readonly Dictionary<string, Host> hosts = new(StringComparer.OrdinalIgnoreCase);   // by hash
        public Manager(Func<string, JsonObject, JsonObject> callBuiltIn) { this.callBuiltIn = callBuiltIn; }

        public List<Plugin> Last = new();

        /// <summary>Starts the ready plugins (of Found) whose module is on (in parallel), stops the others; returns the running hosts.</summary>
        public List<Host> Sync(string solutionDir, List<Plugin> found, HashSet<string> offModules)
        {
            Last = found;
            var wanted = found.Where(p => p.Ready && !offModules.Contains("plugin:" + p.Id)).ToList();
            lock (hosts)
            {
                foreach (var h in hosts.Values.Where(h => !wanted.Any(w => w.Hash == h.Plugin.Hash)).ToList()) { h.Dispose(); hosts.Remove(h.Plugin.Hash); }
                var start = wanted.Where(w => !hosts.ContainsKey(w.Hash) || hosts[w.Hash].Exited).ToList();
                var started = start.AsParallel().Select(p =>
                {
                    var h = new Host(p, callBuiltIn, solutionDir);
                    try { h.Start(); }
                    catch (Exception ex) { h.Error = ex.Message; Log.Error($"Plugin {p.Id}: {ex.Message}"); }
                    return h;
                }).ToList();
                foreach (var h in started) { if (hosts.TryGetValue(h.Plugin.Hash, out var old)) old.Dispose(); hosts[h.Plugin.Hash] = h; }
                return hosts.Values.Where(h => h.Error == null && !h.Exited).ToList();
            }
        }

        public Host HostOf(string tool)
        {
            lock (hosts) return hosts.Values.FirstOrDefault(h => h.Tools.Any(t => t.Name == tool));
        }

        void StopAll() { lock (hosts) { foreach (var h in hosts.Values) h.Dispose(); hosts.Clear(); } }
        public void Dispose() => StopAll();
    }

    /// <summary>One plugin process: an MCP client on its stdin/stdout.</summary>
    public sealed class Host : IDisposable
    {
        public readonly Plugin Plugin;
        public string Error;
        public List<(string Name, string Description, JsonObject Schema)> Tools = new();
        readonly Func<string, JsonObject, JsonObject> callBuiltIn;
        readonly string solutionDir;
        Process proc;
        readonly object writeLock = new();
        readonly ConcurrentDictionary<long, TaskCompletionSource<JsonObject>> pending = new();
        long nextId;

        public Host(Plugin p, Func<string, JsonObject, JsonObject> callBuiltIn, string solutionDir) { Plugin = p; this.callBuiltIn = callBuiltIn; this.solutionDir = solutionDir; }
        public bool Exited { get { try { return proc == null || proc.HasExited; } catch { return true; } } }

        public void Start()
        {
            var cmd = Plugin.Command;
            var local = Path.Combine(Plugin.Folder, cmd);
            if (File.Exists(local)) cmd = local;
            var psi = new ProcessStartInfo(cmd)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                WorkingDirectory = Plugin.Folder, StandardOutputEncoding = new UTF8Encoding(false), StandardErrorEncoding = new UTF8Encoding(false),
                StandardInputEncoding = new UTF8Encoding(false)
            };
            foreach (var a in Plugin.Args) psi.ArgumentList.Add(a);
            psi.Environment["TCAGENT_PLUGIN"] = Plugin.Id;
            psi.Environment["TCAGENT_SOLUTION_DIR"] = solutionDir ?? "";
            proc = Process.Start(psi) ?? throw new Exception("could not be started: " + Plugin.Command);
            proc.ErrorDataReceived += (s, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) Log.Info($"plugin {Plugin.Id}: {e.Data}"); };
            proc.BeginErrorReadLine();
            new Thread(ReadLoop) { IsBackground = true, Name = "plugin-" + Plugin.Id }.Start();
            Request("initialize", new JsonObject
            {
                ["protocolVersion"] = "2025-06-18", ["capabilities"] = new JsonObject(),
                ["clientInfo"] = new JsonObject { ["name"] = "tcagent", ["version"] = Program.ServerVersion }
            }, 20_000);
            Send(new JsonObject { ["jsonrpc"] = "2.0", ["method"] = "notifications/initialized" });
            string cursor = null;
            do
            {
                var r = Request("tools/list", cursor == null ? new JsonObject() : new JsonObject { ["cursor"] = cursor }, 20_000);
                foreach (var t in (r["tools"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
                {
                    var name = t["name"]?.ToString();
                    if (name == null || !Regex.IsMatch(name, @"^[A-Za-z0-9_]{1,40}$")) { Log.Error($"Plugin {Plugin.Id}: tool name '{name}' skipped (letters, digits, _)"); continue; }
                    var full = Plugin.Prefix + name;
                    if (full.Length > 64) { Log.Error($"Plugin {Plugin.Id}: {full} longer than 64 characters - skipped"); continue; }
                    Plugin.Tools.TryGetValue(name, out var cls);
                    toolPlugin[full] = Plugin.Id; toolClass[full] = cls;
                    Tools.Add((full, $"[plugin {Plugin.Name}] " + (t["description"]?.ToString() ?? ""),
                               t["inputSchema"] as JsonObject ?? new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() }));
                }
                cursor = r["nextCursor"]?.ToString();
            } while (!string.IsNullOrEmpty(cursor));
            Log.Info($"Plugin {Plugin.Id} {Plugin.Version} ({Plugin.Level}) started: {Tools.Count} tool(s)");
        }

        /// <summary>Calls a tool of the plugin (full name x_...); returns the text of the result, throws on an error result.</summary>
        public string Call(string fullName, JsonObject args)
        {
            var r = Request("tools/call", new JsonObject { ["name"] = fullName.Substring(Plugin.Prefix.Length), ["arguments"] = args.DeepClone() }, Plugin.TimeoutSec * 1000);
            var text = string.Join("\n", (r["content"] as JsonArray ?? new JsonArray()).OfType<JsonObject>()
                                           .Select(c => c["type"]?.ToString() == "text" ? c["text"]?.ToString() : $"[{c["type"]} content]"));
            if (r["isError"] is JsonValue e && e.TryGetValue<bool>(out var isErr) && isErr) throw new Exception(text);
            return text;
        }

        JsonObject Request(string method, JsonObject prm, int timeoutMs)
        {
            var id = Interlocked.Increment(ref nextId);
            var tcs = new TaskCompletionSource<JsonObject>(TaskCreationOptions.RunContinuationsAsynchronously);
            pending[id] = tcs;
            try
            {
                Send(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["method"] = method, ["params"] = prm });
                if (!tcs.Task.Wait(timeoutMs)) throw new TimeoutException($"plugin {Plugin.Id}: no answer to {method} within {timeoutMs / 1000} s");
                var m = tcs.Task.Result;
                if (m["error"] is JsonObject err) throw new Exception($"plugin {Plugin.Id}: {err["message"]}");
                return m["result"] as JsonObject ?? new JsonObject();
            }
            catch (AggregateException ae) { throw ae.InnerException ?? ae; }
            finally { pending.TryRemove(id, out _); }
        }

        void Send(JsonObject m)
        {
            lock (writeLock)
            {
                if (Exited) throw new Exception($"plugin {Plugin.Id} has ended");
                proc.StandardInput.WriteLine(m.ToJsonString());
                proc.StandardInput.Flush();
            }
        }

        void ReadLoop()
        {
            try
            {
                for (string line; (line = proc.StandardOutput.ReadLine()) != null;)
                {
                    JsonObject m;
                    try { m = JsonNode.Parse(line) as JsonObject; } catch { Log.Info($"plugin {Plugin.Id} (not JSON): {line}"); continue; }
                    if (m == null) continue;
                    var method = m["method"]?.ToString();
                    if (method == null)
                    {
                        if (m["id"] is JsonValue iv && iv.TryGetValue<long>(out var id) && pending.TryGetValue(id, out var tcs)) tcs.TrySetResult(m);
                        continue;
                    }
                    if (m["id"] == null) continue;                    // a notification of the plugin (log, progress): not used
                    var reqId = m["id"]!.DeepClone();
                    var prm = m["params"] as JsonObject ?? new JsonObject();
                    // a request of the plugin: answered in the background, so its own answers keep flowing
                    Task.Run(() =>
                    {
                        var resp = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = reqId };
                        try
                        {
                            switch (method)
                            {
                                case "ping": resp["result"] = new JsonObject(); break;
                                case "tcagent/call":
                                    var name = prm["name"]?.ToString() ?? throw new Exception("name is missing");
                                    var module = Modules.Of(name);
                                    if (module == null || module.StartsWith("plugin:")) throw new Exception($"{name}: a plugin can call built-in TcAgent tools only");
                                    Log.Info($"plugin {Plugin.Id} calls {name}");
                                    resp["result"] = callBuiltIn(name, prm["arguments"] as JsonObject ?? new JsonObject());
                                    break;
                                default: resp["error"] = new JsonObject { ["code"] = -32601, ["message"] = "Unknown method: " + method }; break;
                            }
                        }
                        catch (Exception ex) { resp.Remove("result"); resp["error"] = new JsonObject { ["code"] = -32603, ["message"] = ex.Message }; }
                        try { Send(resp); } catch { }
                    });
                }
            }
            catch { }
            foreach (var p in pending.Values) p.TrySetException(new Exception($"plugin {Plugin.Id} has ended"));
        }

        public void Dispose()
        {
            try { if (!Exited) { proc.StandardInput.Close(); if (!proc.WaitForExit(2000)) proc.Kill(true); } } catch { }
        }
    }

    // ------------------------------------------------------------------ command line
    // TcAgent.exe plugins [list] [--solution <sln>] [--json]
    // TcAgent.exe plugins approve|revoke <id> [--solution <sln>]
    // TcAgent.exe plugins pack|inspect|install|uninstall ... (PluginPackages.cs)
    public static int RunCli(string[] args)
    {
        string sub = "list", id = null, sln = null; bool json = false;
        try
        {
            if (args.Length > 1 && args[1].ToLowerInvariant() is "pack" or "inspect" or "install" or "uninstall" or "connect") return PluginPackages.RunCli(args[1].ToLowerInvariant(), args);
            for (int i = 1; i < args.Length; i++)
            {
                var a = args[i];
                if (a is "--solution" or "-s") { sln = i + 1 < args.Length ? args[++i] : throw new Exception("--solution needs a value"); continue; }
                if (a == "--json") { json = true; continue; }
                if (a.StartsWith("--")) throw new Exception("unknown option " + a);
                if (i == 1 && a.ToLowerInvariant() is "list" or "approve" or "revoke") sub = a.ToLowerInvariant();
                else if (id == null) id = a.Trim().ToLowerInvariant();
                else throw new Exception("too many arguments: " + a);
            }
            if (sln != null && !File.Exists(sln)) throw new Exception("Solution not found: " + sln);
            var dir = sln != null ? Path.GetDirectoryName(Path.GetFullPath(sln)) : null;
            var found = Found(dir);
            if (sub is "approve" or "revoke")
            {
                var p = found.FirstOrDefault(x => x.Id == id && x.Hash != null)
                        ?? throw new Exception($"No plugin '{id}'" + (dir == null ? " (plugins of a project: pass --solution)" : ""));
                var all = Approved();
                if (sub == "approve")
                {
                    if (p.Status == "not allowed") throw new Exception(p.Reason);
                    all.Add(p.Hash);
                    SaveApproved(all);
                    Console.WriteLine($"Approved: {p.Id} {p.Version} ({p.Level}, {p.Folder})\n  runs: {p.Command} {string.Join(" ", p.Args)}\n  sha256: {p.Hash}\n" +
                                      "  Only this content - a changed file needs a new approval. It runs as you, on this PC.");
                }
                else
                {
                    all.Remove(p.Hash);
                    SaveApproved(all);
                    Console.WriteLine($"Approval revoked: {p.Id} ({p.Folder})");
                }
                return Cli.Ok;
            }
            if (json)
            {
                Console.WriteLine(new JsonObject
                {
                    ["plugins"] = new JsonArray(found.Select(p => (JsonNode)new JsonObject
                    {
                        ["id"] = p.Id, ["name"] = p.Name, ["description"] = p.Description, ["version"] = p.Version, ["level"] = p.Level, ["folder"] = p.Folder,
                        ["status"] = p.Status, ["reason"] = p.Reason, ["hash"] = p.Hash,
                        ["icon"] = p.Icon, ["iconDark"] = p.IconDark, ["iconBackground"] = p.IconBackground, ["iconWarning"] = p.IconWarning, ["command"] = string.Join(" ", new[] { p.Command }.Concat(p.Args)),
                        ["tools"] = new JsonObject(p.Tools.Select(t => KeyValuePair.Create(p.Prefix + t.Key, (JsonNode)(t.Value switch
                        {
                            ToolClass.Read => "read", ToolClass.RuntimeWrite => "runtime", _ => "write"
                        }))))
                    }).ToArray()),
                    ["folders"] = new JsonArray(Modules.Levels(dir).Select(l => (JsonNode)new JsonObject { ["level"] = l.Name, ["folder"] = Path.Combine(l.Root, "plugins") }).ToArray())
                }.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
                return Cli.Ok;
            }
            if (found.Count == 0) Console.WriteLine("No plugins. Folders: " + string.Join(", ", Modules.Levels(dir).Select(l => Path.Combine(l.Root, "plugins"))));
            foreach (var p in found)
                Console.WriteLine($"{p.Id,-20} {p.Status,-15} {p.Level,-8} {p.Version,-8} {p.Tools.Count} declared tool(s)  {p.Folder}" + (p.Reason != null ? "\n    " + p.Reason : "") +
                                  (p.IconWarning != null ? "\n    icon: " + p.IconWarning + " - the default icon is shown" : ""));
            return Cli.Ok;
        }
        catch (Exception ex) { Console.Error.WriteLine("Error: " + ex.Message); Console.Error.WriteLine("TcAgent.exe help shows the usage."); return Cli.Usage; }
    }
}
