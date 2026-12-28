// TcAgent command line: knowledge (part of Cli, see Cli.cs) - the data of the knowledge manager window in the IDE
// (vsbridge/KnowledgeWindow.cs). Files only, no IDE, no network.
//
//   TcAgent.exe knowledge json [--solution <sln>]       everything the window shows, as one JSON object: platform,
//                                                       KPIs of the workflow runs, entries of every kind and level with
//                                                       their status, sources and installed items, proposals, changes
//   TcAgent.exe knowledge disable|enable --key <kind/name> [--level user|project] [--solution <sln>]
//                                                       switch an entry off/on (disabled.json - the file stays unchanged)
//   TcAgent.exe knowledge docs [--action list|add|remove|copy|search] [--level <level>] [--url <source>] [--path <knowledge.md>]
//                                                       the documentation sources of every level (tc_docs) with their state
//
// SPDX-License-Identifier: MIT
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TcAgent;

public static partial class Cli
{
    static int KnowledgeCli(Options o)
    {
        var dir = o.Solution != null ? Path.GetDirectoryName(Path.GetFullPath(o.Solution)) : null;
        if (o.Sub is "disable" or "enable")
        {
            var level = o.Level is "user" or "personal" ? "user" : dir != null ? "project" : "user";
            var kind = o.Key![..o.Key.IndexOf('/')];
            var target = ToolRegistry.EntriesOf(kind, dir, KnowledgeLayers.Platforms(dir)).FirstOrDefault(e => e.Key.Equals(o.Key, StringComparison.OrdinalIgnoreCase));
            if (o.Sub == "disable" && target?.Locked == true) { Console.Error.WriteLine($"{o.Key} is locked by {target.Layer.Label} - only its owner can change it."); return Failed; }
            Console.WriteLine($"{(o.Sub == "disable" ? "Switched off" : "Switched on")}: {o.Key} ({KnowledgeLayers.SetDisabled(dir, level, o.Key, o.Sub == "disable")})");
            return Ok;
        }
        if (o.Sub is "feedback")
        {
            try
            {
                var items = Feedback.Load();
                switch (o.Action ?? "issue")
                {
                    case "issue":
                    {
                        // the selected reports as issue text, anonymized - the window shows it for editing before anything is shared
                        var ids = (o.Key ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                        var sel = items.Where(i => ids.Contains(i.Id, StringComparer.OrdinalIgnoreCase)).ToList();
                        if (sel.Count == 0) throw new ArgumentException("--key <id[,id...]> of the reports");
                        var terms = Improver.PrivateTerms(dir);
                        var texts = new List<string>(); var replaced = new List<string>();
                        foreach (var i in sel) { var (t, r) = Feedback.Anonymize(Feedback.Issue(i), terms, i); texts.Add(t); replaced.AddRange(r); }
                        // the environment of this machine once at the end (CliDiag.cs) - the window adds the extension and the IDE it runs in
                        var (diag, dr) = Feedback.Anonymize("**Diagnostics**\n\n" + Diagnostics(o.Solution), terms, sel[0]);
                        texts[^1] = texts[^1].TrimEnd() + "\n\n" + diag; replaced.AddRange(dr);
                        Console.OutputEncoding = new System.Text.UTF8Encoding(false);
                        Console.WriteLine(new JsonObject
                        {
                            ["text"] = string.Join("\n---\n\n", texts), ["url"] = Feedback.ShareUrl(),
                            ["replaced"] = new JsonArray(replaced.Distinct().Select(x => (JsonNode)x).ToArray())
                        }.ToJsonString());
                        return Ok;
                    }
                    case "resolve":
                        Console.WriteLine(Feedback.Resolve(o.Key, o.Message ?? "resolved", null, null));
                        return Ok;
                    case "delete":
                        // for good - the window asks first
                        Console.WriteLine(Feedback.Delete(o.Key));
                        return Ok;
                    default: throw new ArgumentException("feedback --action issue|resolve|delete");
                }
            }
            catch (Exception ex) when (ex is ArgumentException) { Console.Error.WriteLine(ex.Message); return Failed; }
        }
        if (o.Sub is "docs")
        {
            try
            {
                Console.OutputEncoding = new System.Text.UTF8Encoding(false);
                switch (o.Action ?? "list")
                {
                    case "list":
                    {
                        // every documentation source with its level and state; the levels a source can be added to
                        var arr = new JsonArray();
                        foreach (var (e, reachable, docs, cached, state) in Knowledge.InventoryState(dir))
                            arr.Add(new JsonObject
                            {
                                ["type"] = e.Type, ["value"] = e.Value, ["raw"] = e.Raw, ["level"] = e.Level, ["levelName"] = e.LevelName,
                                ["origin"] = e.Origin, ["note"] = e.Note, ["reachable"] = reachable, ["documents"] = docs, ["cached"] = cached, ["state"] = state
                            });
                        var levels = new JsonArray();
                        foreach (var l in KnowledgeLayers.Layers(dir, KnowledgeLayers.Platforms(dir).Active).Where(l => l.Level != "built-in"))
                            levels.Add(KnowledgeLayers.LevelName(l));
                        Console.WriteLine(new JsonObject { ["sources"] = arr, ["levels"] = levels }.ToJsonString());
                        return Ok;
                    }
                    case "add":
                    {
                        var (file, res) = Knowledge.AddTo(KnowledgeOps.RootOf(dir, o.Level ?? "user"), o.Url, o.Message);
                        Console.WriteLine($"{res} ({file})");
                        return Ok;
                    }
                    case "remove":
                        if (o.Out == null) throw new ArgumentException("--path <knowledge.md> of the source");
                        Console.WriteLine(Knowledge.Remove(o.Out, o.Url));
                        return Ok;
                    case "copy":
                    {
                        // documents into the knowledge\ folder of a level - the agent finds them with tc_docs search
                        var target = Path.Combine(KnowledgeOps.RootOf(dir, o.Level ?? "user"), "knowledge");
                        Directory.CreateDirectory(target);
                        var files = (o.Url ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                        foreach (var f in files) File.Copy(f, Path.Combine(target, Path.GetFileName(f)), overwrite: false);
                        Console.WriteLine($"Copied {files.Length} document(s) to {target}");
                        return Ok;
                    }
                    case "search":
                    {
                        var text = Knowledge.Search(dir, o.Query, 20, out var hits);
                        Console.WriteLine(!o.Json ? text : new JsonObject
                        {
                            ["hits"] = new JsonArray(hits.Select(h => (JsonNode)new JsonObject { ["kind"] = h.Kind, ["where"] = h.Where, ["title"] = h.Title, ["snippet"] = h.Snippet, ["page"] = h.Page }).ToArray()),
                            ["text"] = text
                        }.ToJsonString());
                        return Ok;
                    }
                    default: throw new ArgumentException("knowledge docs --action list|add|remove|copy|search");
                }
            }
            catch (Exception ex) { Console.Error.WriteLine(ex.Message); return Failed; }
        }
        if (o.Sub is "settings")
        {
            try { Console.WriteLine("Saved in " + KnowledgeLayers.SetSetting(o.Name, o.Url) + " - run \"Set up clients\" so the AI clients get it too."); return Ok; }
            catch (ArgumentException ex) { Console.Error.WriteLine(ex.Message); return Failed; }
        }
        if (o.Sub is "platform")
        {
            try
            {
                Console.WriteLine((o.Action ?? "") switch
                {
                    "new" => KnowledgeOps.NewPlatform(o.Name, o.Message, o.Libraries, o.Terms, o.Level ?? "user"),
                    "set" => "Stored in " + KnowledgeLayers.SetPlatforms(dir ?? throw new ArgumentException("no solution open"),
                                 (o.Name ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(n => !n.Equals("none", StringComparison.OrdinalIgnoreCase))),
                    "auto" => KnowledgeOps.AutoPlatform(dir ?? throw new ArgumentException("no solution open")),
                    _ => throw new ArgumentException("platform --action new|set|auto")
                });
                return Ok;
            }
            catch (Exception ex) when (ex is ArgumentException) { Console.Error.WriteLine(ex.Message); return Failed; }
        }
        if (o.Sub is "new" or "move" or "delete" or "git" or "rename")
        {
            try
            {
                var pi = KnowledgeLayers.Platforms(dir).Active;
                Console.WriteLine(o.Sub switch
                {
                    "new" when o.Out != null => KnowledgeOps.AddExisting(dir, o.Key?.Split('/')[0], o.Out, o.Level ?? "user"),
                    "new" => KnowledgeOps.New(dir, o.Key?.Split('/')[0], o.Key?.Split('/').Last(), o.Level ?? "user"),
                    "move" => KnowledgeOps.Move(dir, o.Out ?? throw new ArgumentException("--path is required"), o.Level ?? throw new ArgumentException("--level is required"), pi),
                    "delete" => KnowledgeOps.Delete(dir, o.Out ?? throw new ArgumentException("--path is required"), pi),
                    "rename" => KnowledgeOps.Rename(dir, o.Out ?? throw new ArgumentException("--path is required"), o.Name ?? throw new ArgumentException("--name is required"), pi),
                    _ => KnowledgeOps.GitAction(dir, o.Action ?? "fetch", o.Level ?? throw new ArgumentException("--level is required"), o.Message)
                });
                return Ok;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { Console.Error.WriteLine(ex.Message); return Failed; }
        }
        Console.OutputEncoding = new System.Text.UTF8Encoding(false);
        Console.WriteLine(KnowledgeJson(dir).ToJsonString(new JsonSerializerOptions { WriteIndented = false }));
        return Ok;
    }

    static double R(double v) => Math.Round(v, 2);

    /// <summary>The platform.md of the user's own folder of a platform: %LOCALAPPDATA%\TcAgent\platforms\&lt;name&gt;, else a
    /// folder there whose platform.md gives that name (a folder named other than its platform).</summary>
    static IEnumerable<string> UserPlatformFiles(string name)
    {
        var dir = Path.Combine(KnowledgeLayers.UserRoot, "platforms");
        yield return Path.Combine(dir, name, "platform.md");
        if (!Directory.Exists(dir)) yield break;
        foreach (var d in Directory.GetDirectories(dir).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
        {
            var f = Path.Combine(d, "platform.md");
            if (!File.Exists(f)) continue;
            string n = null;
            try { KnowledgeLayers.ParseFrontMatter(File.ReadAllText(f)).Top.TryGetValue("name", out n); } catch { }
            if (string.Equals(n?.Trim(), name, StringComparison.OrdinalIgnoreCase)) yield return f;
        }
    }

    /// <summary>The skills, workflows and lessons that apply in a project, with the fingerprint of their text and when the file was
    /// changed: "skills/plc-debugging" … (the ratings of the chat answers, Ratings.cs). Files only, no IDE.</summary>
    internal static Dictionary<string, (string Hash, DateTime Changed)> UsedKnowledge(string dir)
    {
        var r = new Dictionary<string, (string, DateTime)>(StringComparer.OrdinalIgnoreCase);
        var active = KnowledgeLayers.Platforms(dir).Active;
        foreach (var e in Skills.Entries(dir, active).Concat(Workflows.Entries(dir, active)).Where(e => e.Active))
            try { r[e.Key] = (Ratings.Fingerprint(File.ReadAllText(e.Path)), File.GetLastWriteTime(e.Path)); } catch (IOException) { }
        foreach (var l in Lessons.All(dir)) r.TryAdd("lessons/" + l.Id, (Ratings.Fingerprint(l.AllText), File.GetLastWriteTime(l.File)));
        return r;
    }

    internal static JsonObject KnowledgeJson(string dir)
    {
        var pi = KnowledgeLayers.Platforms(dir);
        var project = RunLogs.ProjectOf(dir);
        var o = new JsonObject
        {
            ["version"] = Program.ServerVersion, ["solutionDir"] = dir, ["project"] = project,
            ["platform"] = new JsonObject { ["active"] = new JsonArray(pi.Active.Select(x => (JsonNode)x).ToArray()), ["reason"] = pi.Reason,
                                            ["ambiguous"] = new JsonArray(pi.Ambiguous.Select(x => (JsonNode)x).ToArray()) }
        };

        // items installed from sources: changed locally / newer in the source (local sources fetched now, the others as of
        // their last fetch) - shown with the file
        Sources.RefreshLocal(dir);
        var sourceState = new List<(string Path, string State, string Level)>();
        foreach (var (label, root) in Sources.InstallRoots(dir))
            try { foreach (var (key, state, le) in Sources.Status(root)) sourceState.Add((Path.GetFullPath(Sources.InstalledPath(root, key, le)), state, label)); } catch { }
        (string Path, string State, string Level) Installed(string path) => path == null ? default : sourceState.FirstOrDefault(s => Path.GetFullPath(path).Equals(s.Path, StringComparison.OrdinalIgnoreCase) ||
                                                                                                    Path.GetFullPath(path).StartsWith(s.Path + "\\", StringComparison.OrdinalIgnoreCase));
        string StateOf(string path) => Installed(path).State;
        // entries of every kind and level
        var entries = new JsonArray();
        var counts = new JsonObject();
        foreach (var kind in ToolRegistry.KnowledgeKinds)
        {
            List<KnowledgeLayers.Entry> list;
            try { list = ToolRegistry.EntriesOf(kind, dir, pi); } catch { continue; }
            counts[kind] = list.Count(e => e.Active);
            foreach (var e in list)
                entries.Add(new JsonObject
                {
                    ["kind"] = kind, ["name"] = e.Name, ["key"] = e.Key, ["level"] = e.Layer.Level, ["label"] = e.Layer.Label, ["platform"] = e.Layer.Platform,
                    ["status"] = e.Status, ["active"] = e.Active, ["reason"] = e.Reason, ["path"] = e.Path, ["locked"] = e.Locked, ["force"] = e.Force,
                    ["description"] = e.Meta?.Top.TryGetValue("description", out var d) == true ? d : null,
                    ["source"] = e.Meta?.Get("source"), ["license"] = e.Meta?.Get("license"), ["sourceState"] = StateOf(e.Path), ["installLevel"] = Installed(e.Path).Level, ["detached"] = e.Meta?.Get("detached"), ["originalChanged"] = KnowledgeOps.OriginalChanged(e, list)
                });
        }
        // the levels with their Git state (behind/ahead as of the last fetch, local changes) and what the window may do there
        var layers = new JsonArray();
        var changes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var seenRepos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var l in KnowledgeLayers.Layers(dir, pi.Active).Where(l => Directory.Exists(l.Root)))
        {
            var git = l.Level == "built-in" ? null : KnowledgeOps.GitState(l.Root);
            if (git?["changes"] is JsonObject ch) foreach (var kv in ch) changes[kv.Key] = kv.Value!.ToString();
            // a platform folder that is a repository of its own (a clone from a plugin package, TCAGENT_PLATFORMS) gets its own
            // Git bar: platform:<id>, repo-platform:<id>, project-platform:<id>
            var levelName = KnowledgeOps.GitLevelName(l);
            // a platform folder of the user level that is a copy but names its repository: the window offers "Connect"
            string connectTo = null;
            if (l.Platform != null && l.Level == "user" && !KnowledgeLayers.IsGitRepo(l.Root))
            {
                var md = Path.Combine(l.Root, "platform.md");
                connectTo = PluginPackages.ReadMarker(l.Root)?.Repository
                            ?? (File.Exists(md) ? KnowledgeLayers.ParseFrontMatter(File.ReadAllText(md)).Get("repository") : null);
            }
            layers.Add(new JsonObject
            {
                ["platform"] = l.Platform, ["connectTo"] = connectTo,
                // a platform folder a plugin package installed as a copy: a file deleted or renamed there comes back with the next update
                ["fromPlugin"] = l.Platform != null && !KnowledgeLayers.IsGitRepo(l.Root) && PluginPackages.ReadMarker(l.Root) is { Git: false } mk ? mk.Plugin : null,
                // a platform repository whose remote has no pull requests (a file share): Push goes straight to the branch
                ["noPullRequests"] = levelName != null && l.Platform != null && KnowledgeOps.IsRepoRoot(l.Root) && !KnowledgeOps.ViaPullRequest(levelName, l.Root),
                ["label"] = l.Label, ["level"] = levelName, ["root"] = l.Root, ["deletable"] = KnowledgeOps.Deletable(l),
                ["viaPullRequest"] = levelName != null && (l.Level is "company" or "team" || l.Platform != null) && KnowledgeOps.ViaPullRequest(levelName, l.Root),
                ["git"] = git != null && seenRepos.Add((string)git["repo"]!) ? git : git != null ? new JsonObject { ["repo"] = (string)git["repo"]!, ["same"] = true } : null
            });
        }
        foreach (var e in entries.OfType<JsonObject>())
        {
            var p = (string)e["path"]!;
            var item = KnowledgeOps.ItemOf(p);
            var st = changes.TryGetValue(p, out var s1) ? s1 : changes.Where(kv => kv.Key.StartsWith(item + "\\", StringComparison.OrdinalIgnoreCase)).Select(kv => kv.Value).FirstOrDefault();
            if (st != null) e["git"] = st;
        }
        o["layers"] = layers;
        var levels = new JsonArray();
        void Lv(string label, string level, string root) => levels.Add(new JsonObject
        {
            ["label"] = label, ["level"] = level, ["root"] = root, ["git"] = KnowledgeOps.RepoOf(root) != null,
            ["viaPullRequest"] = level is "company" || level.StartsWith("team") && KnowledgeOps.ViaPullRequest(level, root)
        });
        Lv("user", "user", KnowledgeLayers.UserRoot);
        if (KnowledgeLayers.ProjectRoot(dir) is { } prj) Lv("project", "project", prj);
        var teams = KnowledgeLayers.TeamRoots;
        foreach (var t in teams) Lv(teams.Count > 1 ? "team · " + Path.GetFileName(t.TrimEnd('\\', '/')) : "team", teams.Count > 1 ? "team:" + Path.GetFileName(t.TrimEnd('\\', '/')) : "team", t);
        if (KnowledgeLayers.CompanyRoot is { } co) Lv("company", "company", co);
        foreach (var p in pi.Known)
        {
            Lv("platform · " + p.Name + " (user)", "platform:" + p.Name, Path.Combine(KnowledgeLayers.UserRoot, "platforms", p.Name));
            if (KnowledgeLayers.CompanyRoot is { } cr) Lv("platform · " + p.Name + " (company)", "company-platform:" + p.Name, Path.Combine(cr, "platforms", p.Name));
        }
        o["levels"] = levels;
        o["settings"] = new JsonObject
        {
            ["TCAGENT_COMPANY"] = Environment.GetEnvironmentVariable("TCAGENT_COMPANY"), ["TCAGENT_TEAM"] = Environment.GetEnvironmentVariable("TCAGENT_TEAM"),
            ["TCAGENT_PLATFORMS"] = Environment.GetEnvironmentVariable("TCAGENT_PLATFORMS")
        };

        // platforms: the known ones with their detection, which apply to the project and why
        o["platforms"] = new JsonArray(pi.Known.Select(d => (JsonNode)new JsonObject
        {
            ["name"] = d.Name, ["description"] = d.Description, ["active"] = pi.Active.Contains(d.Name, StringComparer.OrdinalIgnoreCase),
            ["libraries"] = new JsonArray(d.Libraries.Select(x => (JsonNode)x).ToArray()), ["terms"] = new JsonArray(d.Terms.Select(x => (JsonNode)x).ToArray()),
            ["roots"] = new JsonArray(d.Roots.Select(x => (JsonNode)x).ToArray()),
            ["icon"] = d.Icon, ["iconDark"] = d.IconDark, ["iconBackground"] = d.IconBackground, ["iconWarning"] = d.IconWarning,
            ["notCounted"] = pi.NotCounted.TryGetValue(d.Name, out var nc) ? nc : null,       // only in a disabled PLC project (internal#498)
            // the user's own folder first (a copy a plugin package installed): deleting the platform deletes that copy, not a
            // connected source folder (TCAGENT_PLATFORMS) - that one is only detached
            ["file"] = UserPlatformFiles(d.Name).Concat(d.Roots.Select(r => Path.Combine(r, "platform.md"))).FirstOrDefault(File.Exists)
        }).ToArray());
        o["platformConfigured"] = pi.Configured;
        o["libraries"] = new JsonArray(KnowledgeLayers.ReferencedLibraries(dir).Select(x => (JsonNode)x).ToArray());
        // libraries only of disabled PLC projects: not counted for the platform, the window shows them greyed (internal#498)
        o["disabledLibraries"] = new JsonArray(KnowledgeLayers.DisabledLibraries(dir).Select(x => (JsonNode)new JsonObject { ["name"] = x.Library, ["project"] = x.Project }).ToArray());

        // feedback reports (tc_feedback) - the window shows them, anonymizes and shares a report on request
        try
        {
            o["feedback"] = new JsonArray(Feedback.Load().OrderByDescending(i => i.Time).Select(i => (JsonNode)new JsonObject
            {
                ["id"] = i.Id, ["time"] = i.Time, ["status"] = i.Status, ["type"] = i.Type, ["severity"] = i.Severity, ["tool"] = i.Tool,
                ["summary"] = i.Summary, ["version"] = i.Version, ["client"] = i.Client, ["file"] = i.File
            }).ToArray());
        }
        catch { o["feedback"] = new JsonArray(); }

        // 👍/👎 of the chat answers (#597), each with the beginning of its question from the saved conversation
        try
        {
            var chats = new Dictionary<string, ChatHistory.Conversation>(StringComparer.OrdinalIgnoreCase);
            var lessons = new Lazy<List<Lessons.Lesson>>(() => Lessons.All(dir));
            var ratingLines = Feedback.AllLines().ToList();
            var usedNow = UsedKnowledge(dir);
            var ratingFiles = Feedback.RatingFiles();
            string PathOf(string key) => lessons.Value.FirstOrDefault(l => key.Equals("lessons/" + l.Id, StringComparison.OrdinalIgnoreCase))?.File ??
                (string)entries.OfType<JsonObject>().Where(e => key.Equals((string)e["kind"] + "/" + (string)e["name"], StringComparison.OrdinalIgnoreCase)).OrderByDescending(e => (bool)e["active"]!).FirstOrDefault()?["path"];
            o["ratings"] = Ratings.Json(ratingLines, (conversation, turn) =>
            {
                if (conversation == null) return DiagRatings.Question(DiagRatings.Folder, turn)?.Replace("\r", "").Replace('\n', ' ').Trim() is { } kept ? kept.Length > 200 ? kept[..200] + " …" : kept : null;
                if (!chats.TryGetValue(conversation, out var c)) chats[conversation] = c = ChatHistory.FileOf(conversation) is { } f ? ChatHistory.Load(f) : null;
                var q = c?.Questions.FirstOrDefault(x => x.S("turn") == turn)?.S("text")?.Replace("\r", "").Replace('\n', ' ').Trim();
                return q is { Length: > 200 } ? q[..200] + " …" : q;
            }, lessonTitle: id => lessons.Value.FirstOrDefault(l => id.Equals(l.Id, StringComparison.OrdinalIgnoreCase))?.Title,
               hashNow: k => usedNow.TryGetValue(k, out var u) ? u.Hash : null, fileOf: id => ratingFiles.GetValueOrDefault(id), pathOf: PathOf,
               textOf: turn => DiagRatings.FileOf(DiagRatings.Folder, turn) is { } f && File.Exists(f) ? f : null);
            // the ratings of every skill, workflow and lessons file that applies (Files tab, #603)
            var rated = Ratings.Current(ratingLines);
            foreach (var e in entries.OfType<JsonObject>().Where(e => (bool)e["active"]! && (string)e["kind"] is "skills" or "workflows" or "lessons"))
            {
                var keys = ((string)e["kind"] == "lessons"
                        ? lessons.Value.Where(l => l.File.Equals((string)e["path"], StringComparison.OrdinalIgnoreCase)).Select(l => "lessons/" + l.Id)
                        : new[] { (string)e["kind"] + "/" + (string)e["name"] })
                    .Where(usedNow.ContainsKey).Distinct(StringComparer.OrdinalIgnoreCase).ToDictionary(k => k, k => usedNow[k].Hash, StringComparer.OrdinalIgnoreCase);
                if (Ratings.ForFile(rated, keys) is not { } fr) continue;
                fr["keys"] = new JsonArray(keys.Keys.Select(k => (JsonNode)k).ToArray());
                e["ratings"] = fr;
            }
        }
        catch (Exception ex) { Log.Error("Ratings not readable: " + ex.Message); }
        o["entries"] = entries;
        o["counts"] = counts;

        // sources and installed items
        o["sources"] = new JsonArray(Sources.All(dir).Select(s => (JsonNode)new JsonObject { ["name"] = s.Name, ["url"] = s.Url, ["ref"] = s.Ref, ["level"] = s.Level }).ToArray());
        var installed = new JsonArray();
        foreach (var (label, root) in Sources.InstallRoots(dir))
            foreach (var (key, state, e) in Sources.Status(root))
                installed.Add(new JsonObject { ["key"] = key, ["level"] = label, ["state"] = state, ["source"] = e.Source, ["url"] = e.Url, ["path"] = Sources.InstalledPath(root, key, e),
                                               ["commit"] = e.Commit, ["license"] = e.License, ["installed"] = e.Installed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) });
        o["installed"] = installed;

        // run logs: KPIs (last 10 runs against the 10 before) and the series per workflow
        var runs = project != null ? RunLogs.Load(project) : new List<RunLogs.Record>();
        JsonObject Kpi(IReadOnlyList<RunLogs.Record> rs)
        {
            var last = rs.TakeLast(RunLogs.Window).ToList();
            var prev = rs.SkipLast(RunLogs.Window).TakeLast(RunLogs.Window).ToList();
            JsonNode P(Func<RunLogs.Record, double> f) => prev.Count == 0 ? null : R(RunLogs.Avg(prev, f));
            return new JsonObject
            {
                ["runs"] = rs.Count,
                ["firstTimeRight"] = last.Count == 0 ? 0 : R(100.0 * last.Count(r => r.FirstTimeRight) / last.Count),
                ["firstTimeRightPrev"] = prev.Count == 0 ? null : R(100.0 * prev.Count(r => r.FirstTimeRight) / prev.Count),
                ["failedChecks"] = R(RunLogs.Avg(last, r => r.FailedChecks)), ["failedChecksPrev"] = P(r => r.FailedChecks),
                ["corrections"] = R(RunLogs.Avg(last, r => r.Corrections)), ["correctionsPrev"] = P(r => r.Corrections),
                ["minutes"] = R(RunLogs.Avg(last, r => r.Minutes)), ["minutesPrev"] = P(r => r.Minutes),
                ["gateStops"] = last.Sum(r => r.GateStops + r.ActivateStops), ["gateStopsPrev"] = prev.Count == 0 ? null : prev.Sum(r => r.GateStops + r.ActivateStops)
            };
        }
        JsonArray Series(IEnumerable<RunLogs.Record> rs) => new(rs.Select(r => (JsonNode)new JsonObject
        {
            ["t"] = r.Started.ToString("s", CultureInfo.InvariantCulture), ["failedChecks"] = r.FailedChecks, ["corrections"] = r.Corrections,
            ["minutes"] = r.Minutes, ["aborted"] = r.Aborted, ["firstTimeRight"] = r.FirstTimeRight
        }).ToArray());
        var proposals = new List<Improver.Proposal>();
        if (project != null) try { proposals = ToolRegistry.CollectProposals(dir, project, Array.Empty<string>()); } catch { }
        var kpis = Kpi(runs);
        kpis["series"] = Series(runs);
        o["overview"] = kpis;
        o["workflows"] = new JsonArray(runs.GroupBy(r => r.Workflow).OrderBy(g => g.Key).Select(g =>
        {
            var k = Kpi(g.ToList());
            k["name"] = g.Key;
            k["series"] = Series(g);
            k["proposals"] = proposals.Count(p => p.Workflow == g.Key);
            return (JsonNode)k;
        }).ToArray());
        o["topErrors"] = new JsonArray(runs.SelectMany(r => r.Steps.SelectMany(s => s.ErrorCodes)).GroupBy(c => c).OrderByDescending(g => g.Count()).Take(5)
                                           .Select(g => (JsonNode)new JsonObject { ["code"] = g.Key, ["count"] = g.Count() }).ToArray());
        o["proposals"] = new JsonArray(proposals.Select(p => (JsonNode)new JsonObject
        {
            ["id"] = p.Id, ["kind"] = p.Kind, ["title"] = p.Title, ["evidence"] = p.Evidence, ["workflow"] = p.Workflow, ["step"] = p.Step, ["target"] = p.Target
        }).ToArray());
        o["changes"] = new JsonArray((project != null ? RunLogs.Changes(project) : new List<RunLogs.Change>()).Select(c =>
        {
            var (n, fa, ca, verdict) = RunLogs.Evaluate(c, runs);
            return (JsonNode)new JsonObject
            {
                ["id"] = c.Id, ["date"] = c.Date.ToString("s", CultureInfo.InvariantCulture), ["kind"] = c.Kind, ["workflow"] = c.Workflow, ["step"] = c.Step,
                ["description"] = c.Description, ["target"] = c.Target, ["status"] = c.Status,
                ["beforeFailedChecks"] = c.BeforeFailedChecks, ["beforeCorrections"] = c.BeforeCorrections,
                ["runsAfter"] = n, ["failedChecksAfter"] = R(fa), ["correctionsAfter"] = R(ca), ["verdict"] = verdict
            };
        }).ToArray());
        return o;
    }
}
