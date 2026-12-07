// Plugin packages (ADR 0021, internal#60): a plugin as one file to pass on - a ZIP with the extension .tcap (TcAgent Plugin)
// with plugin.json and the plugin's files at its root (README.md, LICENSE recommended). No signature.
//
//   pack       a plugin folder -> <id>-<version>.tcap (without .git, __pycache__)
//   inspect    what a package contains: id, name, version, command, tools with their class, sha256 of the content and what is
//              installed with that id - the install dialog of the Knowledge window shows it
//   install    into the user level (default) or the project level. Confirming the dialog is the approval of exactly this content
//              (hash): a package for the project level is approved with it. A higher version replaces the installed one after
//              a backup; the same or a lower version only with --force. Company rules (modules.json "plugins": none / listed)
//              apply. A plugin of the same id on the company or team level wins - then the package is refused.
//   uninstall  user and project level only: the folder moves to %LOCALAPPDATA%\TcAgent\removed\plugins\ (Storage.cs keeps
//              it 90 days). Plugins of the company or team level (and those of a source) can only be switched off.
//              A plugin that still runs (its process holds files of the folder) is stopped first: the folder gets the marker
//              file .tcagent-uninstall, every running TcAgent server is asked to reload (Reload.cs) and then no longer starts
//              it - it stops the process - and the move is tried again for a few seconds. If the folder is still in use after
//              that, the plugin counts as uninstalled (Plugins.Found skips a marked folder) and the move finishes the next
//              time TcAgent looks at the plugins (a server start, the Modules tab). An update (install over it) does the same.
// Nothing is ever installed without an explicit call: the window shows the dialog first, a double click on a .tcap opens no
// installer, the command line needs --yes.
//
// Platform knowledge (optional): platforms/<platform-id>/ at the root of the package in the standard platform layout
// (platform.md required; knowledge/, coding-rules/, risk-rules/, lessons/, skills/, workflows/, prompts/ ...).
//   install    copies each platform into the standard platform folder of the same level - user: %LOCALAPPDATA%\TcAgent\
//              platforms\<id>, project: <solution>\.tcagent\platforms\<id> - so the normal platform mechanism
//              (KnowledgeLayers.cs: detection by platform.md, config.json) loads it. A marker .tcagent-plugin.json {plugin,
//              version, hash, installedAt, files} in the platform folder says which plugin put it there.
//              The folder of the same plugin is replaced (the old one goes to removed\platforms; files the user added there,
//              i.e. not in the marker's list, are carried over). A folder without a marker or from another plugin, and a
//              platform of the same name elsewhere (company, TCAGENT_PLATFORMS, the other level) is kept by default - replaced
//              only with an explicit choice (--replace-knowledge, the box in the dialog). --no-knowledge installs the plugin only.
//   uninstall  moves the platforms whose marker names the plugin to removed\platforms; an update replaces them together with
//              the plugin and moves away those the new version no longer brings.
//   The plugin folder keeps its copy of platforms/: the installed folder is exactly the package content, so its hash is the
//   package hash and the approval (project level) and the company allow list stay valid for the installed plugin.
//
// SPDX-License-Identifier: MIT
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TcAgent;

public static class PluginPackages
{
    public const string Extension = ".tcap";
    const int MaxFiles = 5000;
    const long MaxBytes = 500L * 1024 * 1024;

    // tests set a user root of their own: then no reload signal and no audit line on this PC
    static bool Live => KnowledgeLayers.UserRootOverride == null;

    public static string RemovedRoot => Path.Combine(KnowledgeLayers.UserRoot, "removed", "plugins");
    public static string RemovedPlatformsRoot => Path.Combine(KnowledgeLayers.UserRoot, "removed", "platforms");

    /// <summary>The folder of the package with the platforms it brings, and the marker an installed platform folder gets.</summary>
    public const string PlatformsDir = "platforms", MarkerFile = ".tcagent-plugin.json";
    static readonly System.Text.RegularExpressions.Regex PlatformId = new("^[a-z0-9][a-z0-9-]*$");

    static bool Skipped(string rel) => rel.Replace('\\', '/').Split('/').Any(s => s is ".git" or "__pycache__");

    // ------------------------------------------------------------------ pack
    /// <summary>Packs a plugin folder; returns the file written.</summary>
    public static string Pack(string folder, string output = null)
    {
        folder = Path.GetFullPath(folder).TrimEnd('\\', '/');
        var manifest = Path.Combine(folder, "plugin.json");
        if (!File.Exists(manifest)) throw new Exception("no plugin.json in " + folder);
        var p = new Plugins.Plugin { Folder = folder };
        Plugins.ReadManifest(p, manifest);
        ReadPlatforms(folder);          // the platforms it brings are checked like on install
        output ??= Path.Combine(Directory.GetCurrentDirectory(), p.Id + (string.IsNullOrEmpty(p.Version) ? "" : "-" + p.Version) + Extension);
        if (!output.EndsWith(Extension, StringComparison.OrdinalIgnoreCase)) output += Extension;
        output = Path.GetFullPath(output);
        var files = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
                             .Where(f => !Skipped(Path.GetRelativePath(folder, f)) && !string.Equals(Path.GetFullPath(f), output, StringComparison.OrdinalIgnoreCase))
                             .OrderBy(f => f, StringComparer.Ordinal).ToList();
        if (files.Count > MaxFiles) throw new Exception($"more than {MaxFiles} files");
        var tmp = output + ".part";
        using (var zip = ZipFile.Open(tmp, ZipArchiveMode.Create))
            foreach (var f in files) zip.CreateEntryFromFile(f, Path.GetRelativePath(folder, f).Replace('\\', '/'), CompressionLevel.Optimal);
        File.Move(tmp, output, true);
        return output;
    }

    // ------------------------------------------------------------------ inspect
    public sealed class Package : IDisposable
    {
        public string File, Folder;             // Folder: the unpacked content (a temporary folder)
        public Plugins.Plugin Plugin;
        public Plugins.Plugin Installed;        // the plugin with that id that is found now (any level), or null
        public List<PlatformItem> Platforms = new();   // the platforms the package brings (platforms/<id>/)
        public string SolutionDir;
        public void Dispose() { try { if (Directory.Exists(Folder)) Directory.Delete(Folder, true); } catch { } }
    }

    /// <summary>Unpacks a package into a temporary folder and reads it. Paths outside the folder (.., absolute), .git and a
    /// plugin.json not at the root are refused.</summary>
    public static Package Open(string file, string solutionDir)
    {
        file = Path.GetFullPath(file);
        if (!File.Exists(file)) throw new Exception("file not found: " + file);
        var tmp = Path.Combine(Path.GetTempPath(), "tcagent-plugin-" + Guid.NewGuid().ToString("N")[..12]);
        var pkg = new Package { File = file, Folder = tmp, SolutionDir = solutionDir };
        try
        {
            Extract(file, tmp);
            var manifest = Path.Combine(tmp, "plugin.json");
            if (!File.Exists(manifest)) throw new Exception("plugin.json is not at the root of the package");
            var p = new Plugins.Plugin { Folder = tmp, Level = "package" };
            try { Plugins.ReadManifest(p, manifest); } catch (Exception ex) { throw new Exception("plugin.json: " + ex.Message); }
            p.Hash = Plugins.HashOf(tmp);
            pkg.Plugin = p;
            pkg.Platforms = ReadPlatforms(tmp);
            pkg.Installed = Plugins.Found(solutionDir).FirstOrDefault(x => x.Id == p.Id && x.Status != "duplicate");
            return pkg;
        }
        catch { pkg.Dispose(); throw; }
    }

    static void Extract(string file, string target)
    {
        ZipArchive zip;
        try { zip = ZipFile.OpenRead(file); }
        catch (InvalidDataException) { throw new Exception("not a plugin package (no ZIP file): " + Path.GetFileName(file)); }
        using (zip)
        {
            if (zip.Entries.Count > MaxFiles) throw new Exception($"more than {MaxFiles} files");
            long total = 0;
            var root = Path.GetFullPath(target) + Path.DirectorySeparatorChar;
            Directory.CreateDirectory(target);
            foreach (var e in zip.Entries)
            {
                var name = e.FullName.Replace('\\', '/');
                if (name.Length == 0) continue;
                if (name.StartsWith("/") || name.Contains(':') || name.Split('/').Any(s => s == ".."))
                    throw new Exception($"refused: the path '{e.FullName}' points outside the plugin folder");
                if (Skipped(name)) throw new Exception($"refused: '{e.FullName}' - a package contains no .git or __pycache__");
                var dest = Path.GetFullPath(Path.Combine(target, name));
                if (!dest.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new Exception($"refused: the path '{e.FullName}' points outside the plugin folder");
                if (name.EndsWith("/")) { Directory.CreateDirectory(dest); continue; }
                total += e.Length;
                if (total > MaxBytes) throw new Exception("more than 500 MB");
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                e.ExtractToFile(dest, false);
            }
        }
    }

    // ------------------------------------------------------------------ platforms in the package
    /// <summary>A platform the package brings: its id (= folder name) and what it contains.</summary>
    public sealed record PlatformItem(string Id, string Folder, string Description, int Skills, int Workflows, int Rules, int Knowledge, int Prompts, int Lessons, int Files,
                                      string Repository = null, string Ref = null);

    // the repository of a platform (platform.md metadata tcagent-repository / tcagent-ref): a URL (https, ssh, file://), a
    // UNC path (\\server\share\x.git) or a drive path (D:\Repos\x.git, D:/Repos/x.git), spaces allowed - not an option
    // (leading -), no quotes, no control characters. Git gets it as an argument of its own (Sources.GitArgv).
    static readonly System.Text.RegularExpressions.Regex RepoUrl = new(@"^(?!-)[^""'`\x00-\x1F\x7F]+$"), GitRef = new(@"^(?!-)[A-Za-z0-9._/\-]+$");

    static string CheckRepository(string url, string where) =>
        string.IsNullOrWhiteSpace(url) ? null : RepoUrl.IsMatch(url.Trim()) ? url.Trim() : throw new Exception($"refused: {where} - '{url}' is not a repository address");
    static string CheckRef(string r, string where) =>
        string.IsNullOrWhiteSpace(r) ? null : GitRef.IsMatch(r.Trim()) ? r.Trim() : throw new Exception($"refused: {where} - '{r}' is not a branch or tag name");

    /// <summary>The names of what a platform folder brings, per kind (the install dialog lists them): skills and workflows by
    /// folder, the other kinds by file (without .md, sub folders as a/b).</summary>
    public static JsonObject ItemsOf(string folder)
    {
        JsonArray Folders(string kind, string main) => new(!Directory.Exists(Path.Combine(folder, kind)) ? Array.Empty<JsonNode>()
            : Directory.GetDirectories(Path.Combine(folder, kind)).Where(x => File.Exists(Path.Combine(x, main)))
                       .Select(x => (JsonNode)Path.GetFileName(x)).OrderBy(x => x!.ToString(), StringComparer.OrdinalIgnoreCase).ToArray());
        JsonArray Files(params string[] kinds) => new(kinds.Where(k => Directory.Exists(Path.Combine(folder, k)))
            .SelectMany(k => Directory.EnumerateFiles(Path.Combine(folder, k), "*", SearchOption.AllDirectories)
                                      .Where(f => !Skipped(Path.GetRelativePath(folder, f)))
                                      .Select(f => Path.GetRelativePath(Path.Combine(folder, k), f).Replace('\\', '/')))
            .Select(r => r.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? r[..^3] : r)
            .OrderBy(x => x, StringComparer.OrdinalIgnoreCase).Select(x => (JsonNode)x).ToArray());
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return new JsonObject();
        var items = new JsonObject
        {
            ["skills"] = Folders("skills", "SKILL.md"), ["workflows"] = Folders("workflows", "WORKFLOW.md"), ["rules"] = Files("coding-rules", "risk-rules"),
            ["knowledge"] = Files("knowledge", "docs"), ["prompts"] = Files("prompts"), ["lessons"] = Files("lessons")
        };
        // what each item is about, for the install dialog: "descriptions": { "<kind>": { "<name>": "..." } } - only read, never run
        var descriptions = new JsonObject();
        foreach (var (kind, dirs, main) in new[] { ("skills", new[] { "skills" }, "SKILL.md"), ("workflows", new[] { "workflows" }, "WORKFLOW.md"), ("rules", new[] { "coding-rules", "risk-rules" }, null),
                                                   ("knowledge", new[] { "knowledge", "docs" }, null), ("prompts", new[] { "prompts" }, null), ("lessons", new[] { "lessons" }, null) })
        {
            var d = new JsonObject();
            foreach (var name in items[kind]!.AsArray().Select(x => x!.ToString()))
            {
                var file = dirs.Select(k => main != null ? Path.Combine(folder, k, name, main) : Path.Combine(folder, k, name.Replace('/', Path.DirectorySeparatorChar) + ".md"))
                               .FirstOrDefault(File.Exists);
                if (file != null && DescriptionOf(file) is string text) d[name] = text;
            }
            descriptions[kind] = d;
        }
        items["descriptions"] = descriptions;
        return items;
    }

    /// <summary>What a knowledge file is about: "description" of its front matter, else its "title", else its first heading;
    /// one line, at most 300 characters; null when it has none (or cannot be read).</summary>
    public static string DescriptionOf(string file)
    {
        try
        {
            if (new FileInfo(file).Length > 1024 * 1024) return null;
            var fm = KnowledgeLayers.ParseFrontMatter(File.ReadAllText(file));
            var text = fm.Get("description") ?? fm.Get("title")
                       ?? fm.Body.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => System.Text.RegularExpressions.Regex.IsMatch(l, "^#{1,6} "))?.TrimStart('#').Trim();
            if (string.IsNullOrWhiteSpace(text)) return null;
            text = System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ").Trim();
            return text.Length > 300 ? text[..299] + "…" : text;
        }
        catch { return null; }
    }

    /// <summary>The platforms below &lt;folder&gt;\platforms. Refused: an id that is not lower-case letters, digits and '-', a
    /// platform without platform.md, a platform.md naming another platform, files directly in platforms\, and a marker file
    /// (the install writes it).</summary>
    public static List<PlatformItem> ReadPlatforms(string folder)
    {
        var list = new List<PlatformItem>();
        var root = Path.Combine(folder, PlatformsDir);
        if (!Directory.Exists(root)) return list;
        var loose = Directory.GetFiles(root).Select(Path.GetFileName).ToList();
        if (loose.Count > 0) throw new Exception($"refused: {PlatformsDir}/ may only contain platform folders ({PlatformsDir}/<id>/) - found {string.Join(", ", loose)}");
        foreach (var d in Directory.GetDirectories(root).OrderBy(x => x, StringComparer.Ordinal))
        {
            var id = Path.GetFileName(d);
            if (id is ".git" or "__pycache__") continue;
            if (!PlatformId.IsMatch(id)) throw new Exception($"refused: the platform '{PlatformsDir}/{id}' - a platform id has lower-case letters, digits and '-' only");
            var md = Path.Combine(d, "platform.md");
            if (!File.Exists(md)) throw new Exception($"refused: the platform '{PlatformsDir}/{id}' has no platform.md");
            var fm = KnowledgeLayers.ParseFrontMatter(File.ReadAllText(md));
            if (fm.Top.TryGetValue("name", out var n) && n.Trim().Length > 0 && !n.Trim().Equals(id, StringComparison.OrdinalIgnoreCase))
                throw new Exception($"refused: '{PlatformsDir}/{id}/platform.md' names the platform '{n.Trim()}' - name and folder must be the same");
            var files = Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories).Where(f => !Skipped(Path.GetRelativePath(d, f))).ToList();
            if (files.Any(f => Path.GetFileName(f).Equals(MarkerFile, StringComparison.OrdinalIgnoreCase)))
                throw new Exception($"refused: '{PlatformsDir}/{id}' contains {MarkerFile} - the install writes it");
            int Folders(string kind, string main) => Directory.Exists(Path.Combine(d, kind)) ? Directory.GetDirectories(Path.Combine(d, kind)).Count(x => File.Exists(Path.Combine(x, main))) : 0;
            int Count(params string[] kinds) => kinds.Sum(k => Directory.Exists(Path.Combine(d, k)) ? Directory.EnumerateFiles(Path.Combine(d, k), "*", SearchOption.AllDirectories).Count(f => !Skipped(Path.GetRelativePath(d, f))) : 0);
            var where = $"{PlatformsDir}/{id}/platform.md";
            list.Add(new PlatformItem(id, d, fm.Top.TryGetValue("description", out var desc) ? desc : null,
                Folders("skills", "SKILL.md"), Folders("workflows", "WORKFLOW.md"), Count("coding-rules", "risk-rules"), Count("knowledge", "docs"), Count("prompts"), Count("lessons"), files.Count,
                CheckRepository(fm.Get("repository"), where), CheckRef(fm.Get("ref"), where)));
        }
        return list;
    }

    /// <summary>The marker of an installed platform folder: which plugin put it there (null: none, or not readable); Git:
    /// the folder is a clone of Repository at Ref (installed with --knowledge-git or connected later).</summary>
    public sealed record Marker(string Plugin, string Version, string Hash, string InstalledAt, List<string> Files, bool Git = false, string Repository = null, string Ref = null);

    public static Marker ReadMarker(string platformFolder)
    {
        try
        {
            var f = Path.Combine(platformFolder, MarkerFile);
            if (!File.Exists(f) || JsonNode.Parse(File.ReadAllText(f)) is not JsonObject o) return null;
            return new Marker((string)o["plugin"], (string)o["version"], (string)o["hash"], (string)o["installedAt"],
                              (o["files"] as JsonArray)?.Select(x => x?.ToString()).Where(x => x != null).ToList() ?? new List<string>(),
                              o["git"] is JsonValue g && g.TryGetValue<bool>(out var b) && b, (string)o["repository"], (string)o["ref"]);
        }
        catch { return null; }
    }

    /// <summary>The marker lists the files of the package (source), not what the user added to the folder later. In a clone
    /// the marker is excluded from Git (.git\info\exclude).</summary>
    static void WriteMarker(string platformFolder, string source, string plugin, string version, string hash, bool git = false, string repository = null, string @ref = null)
    {
        var files = source == null || !Directory.Exists(source) ? Array.Empty<JsonNode>()
                    : Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories)
                             .Select(f => Path.GetRelativePath(source, f).Replace('\\', '/'))
                             .Where(r => r != MarkerFile && !Skipped(r)).OrderBy(r => r, StringComparer.Ordinal).Select(r => (JsonNode)r).ToArray();
        var o = new JsonObject
        {
            ["plugin"] = plugin, ["version"] = version, ["hash"] = hash, ["installedAt"] = DateTime.Now.ToString("o"), ["files"] = new JsonArray(files)
        };
        if (git) { o["git"] = true; o["repository"] = repository; o["ref"] = @ref; }
        File.WriteAllText(Path.Combine(platformFolder, MarkerFile), o.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        var exclude = Path.Combine(platformFolder, ".git", "info", "exclude");
        if (Directory.Exists(Path.Combine(platformFolder, ".git")))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(exclude)!);
            var text = File.Exists(exclude) ? File.ReadAllText(exclude) : "";
            if (!text.Split('\n').Any(l => l.Trim() == "/" + MarkerFile))
                File.AppendAllText(exclude, (text.Length > 0 && !text.EndsWith("\n") ? "\n" : "") + "/" + MarkerFile + "\n");
        }
    }

    static void WriteMarker(string platformFolder, string source, Plugins.Plugin p, bool git = false, string repository = null, string @ref = null) =>
        WriteMarker(platformFolder, source, p.Id, p.Version, p.Hash, git, repository, @ref);

    // ------------------------------------------------------------------ platforms as Git repositories
    // A platform.md may name its repository (metadata tcagent-repository, tcagent-ref). On the user level the install can
    // clone it into the platform folder instead of copying the packaged files (--knowledge-git, the box in the dialog) - then
    // the Git bar of the Files tab fetches, pulls, merges, commits and pushes it (a pull request branch when it has a remote).
    // The packaged copy stays the fallback (no Git, repository not reachable); "connect" turns such a copy into a clone
    // later. The project level always gets the copy: it is versioned in the project's own repository.

    /// <summary>Git for Windows is installed.</summary>
    public static bool GitAvailable()
    {
        try { Sources.Git(null, "--version", 15_000); return true; } catch { return false; }
    }

    /// <summary>null: the repository answers (and has the ref); otherwise why not.</summary>
    public static string Unreachable(string url, string @ref)
    {
        try
        {
            var args = new List<string> { "ls-remote", "--heads", "--tags", "--", url };
            if (@ref != null) args.Add(@ref);
            var o = Sources.GitArgv(null, 30_000, args.ToArray());
            return @ref != null && o.Length == 0 ? $"the repository has no branch or tag '{@ref}'" : null;
        }
        catch (Exception ex) { return Short(ex); }
    }

    /// <summary>The first line of a git failure - and the hint for a file share Git does not trust yet (safe.directory).</summary>
    static string Short(Exception ex) =>
        ex.Message.Split('\n')[0].Trim() + (Sources.SafeDirectoryHint(ex.Message) is { } hint ? "\n" + hint : "");

    /// <summary>Clones url (at ref) into target, which must not exist: first into a folder next to it, then moved.</summary>
    static void Clone(string url, string @ref, string target)
    {
        var tmp = target.TrimEnd('\\', '/') + ".clone-" + Guid.NewGuid().ToString("N")[..8];
        Directory.CreateDirectory(Path.GetDirectoryName(tmp)!);
        try
        {
            Sources.GitArgv(null, 600_000, @ref != null ? new[] { "clone", "-q", "--branch", @ref, "--", url, tmp } : new[] { "clone", "-q", "--", url, tmp });
            Directory.Move(tmp, target);
        }
        catch
        {
            try { if (Directory.Exists(tmp)) DeleteTree(tmp); } catch { }
            throw;
        }
    }

    /// <summary>Deletes a folder with read-only files (the objects of a clone are read-only).</summary>
    static void DeleteTree(string dir)
    {
        foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
        Directory.Delete(dir, true);
    }

    /// <summary>Local state of a clone: changed files and commits that are on no remote.</summary>
    public static (int Changed, int Unpushed) GitLocal(string folder)
    {
        int changed = 0, unpushed = 0;
        try { changed = Sources.Git(folder, "status --porcelain", 30_000).Split('\n', StringSplitOptions.RemoveEmptyEntries).Length; } catch { }
        try { unpushed = int.Parse(Sources.Git(folder, "rev-list --count --branches --not --remotes", 30_000)); } catch { }
        return (changed, unpushed);
    }

    static string GitWarning(string folder)
    {
        if (!KnowledgeLayers.IsGitRepo(folder)) return null;
        var (changed, unpushed) = GitLocal(folder);
        if (changed == 0 && unpushed == 0) return null;
        return $"Git: {(changed > 0 ? $"{changed} uncommitted change(s)" : "")}{(changed > 0 && unpushed > 0 ? ", " : "")}{(unpushed > 0 ? $"{unpushed} commit(s) not pushed" : "")} - kept in the moved folder";
    }

    /// <summary>An update of a platform that is a clone: never replaced; moved to the package's ref (fast-forward) only when
    /// it has no local changes and no unpushed commits - otherwise a notice.</summary>
    static PlatformResult UpdateClone(string target, PlatformItem pl, Plugins.Plugin p)
    {
        var m = ReadMarker(target);
        var @ref = pl.Ref ?? m?.Ref;
        var repo = m?.Repository ?? pl.Repository;
        string action, reason;
        var (changed, unpushed) = GitLocal(target);
        if (changed > 0 || unpushed > 0)
        {
            action = "kept";
            reason = $"Git: {changed} local change(s), {unpushed} commit(s) not pushed - not updated; Commit, Push and Pull & Merge in the Files tab";
        }
        else
        {
            try
            {
                Sources.Git(target, "fetch -q", 300_000);
                if (@ref != null) Sources.Git(target, "checkout -q \"" + @ref + "\"", 60_000);
                var detached = Sources.Git(target, "rev-parse --abbrev-ref HEAD", 15_000) == "HEAD";
                if (!detached) Sources.Git(target, "merge --ff-only -q @{u}", 60_000);
                action = "updated";
                reason = $"Git: {(@ref ?? "the current branch")} at {Sources.Git(target, "rev-parse --short HEAD", 15_000)}";
            }
            catch (Exception ex) { action = "kept"; reason = "Git: not updated - " + Short(ex); }
        }
        WriteMarker(target, pl.Folder, p, true, repo, @ref);
        return new PlatformResult(pl.Id, target, action, null, reason);
    }

    /// <summary>Turns a platform folder of the user level that is a copy into a clone of its repository (url/ref: given, or
    /// from the marker or the platform.md). The copy goes to removed\platforms; files added to it are carried over.</summary>
    public static PlatformResult ConnectPlatform(string platformId, string level, string solutionDir, string url = null, string @ref = null)
    {
        level = (level ?? "user").ToLowerInvariant();
        if (level != "user") throw new Exception("only a platform of the user level becomes a clone - the project level is versioned in the project's repository");
        platformId = (platformId ?? "").Trim().ToLowerInvariant();
        if (!PlatformId.IsMatch(platformId)) throw new Exception("which platform? plugins connect <platform-id>");
        var folder = Path.Combine(LevelRoot(level, solutionDir), PlatformsDir, platformId);
        if (!Directory.Exists(folder)) throw new Exception("no platform folder " + folder);
        if (KnowledgeLayers.IsGitRepo(folder)) throw new Exception(folder + " is a Git repository already");
        var m = ReadMarker(folder);
        var md = Path.Combine(folder, "platform.md");
        var fm = File.Exists(md) ? KnowledgeLayers.ParseFrontMatter(File.ReadAllText(md)) : new KnowledgeLayers.FrontMatter();
        url = CheckRepository(url ?? m?.Repository ?? fm.Get("repository"), "repository")
              ?? throw new Exception("no repository: pass --repository <url>, or the platform.md names it (metadata tcagent-repository)");
        @ref = CheckRef(@ref ?? m?.Ref ?? fm.Get("ref"), "ref");
        if (!GitAvailable()) throw new Exception("git not found - install Git for Windows");
        if (Unreachable(url, @ref) is { } why) throw new Exception($"{url} is not reachable: {why}");
        // clone first (a failure leaves the copy as it is), then swap
        var tmp = folder + ".connect-" + Guid.NewGuid().ToString("N")[..8];
        Clone(url, @ref, tmp);
        string backup;
        try { backup = MovePlatformAway(folder, platformId); }
        catch { try { DeleteTree(tmp); } catch { } throw; }
        Directory.Move(tmp, folder);
        var added = m == null ? new List<string>() : Directory.EnumerateFiles(backup, "*", SearchOption.AllDirectories)
                                                              .Select(f => Path.GetRelativePath(backup, f).Replace('\\', '/'))
                                                              .Where(r => r != MarkerFile && !m.Files.Contains(r, StringComparer.OrdinalIgnoreCase)).ToList();
        foreach (var r in added)
        {
            var to = Path.Combine(folder, r);
            if (File.Exists(to)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(Path.Combine(backup, r), to);
        }
        WriteMarker(folder, null, m?.Plugin, m?.Version, m?.Hash, true, url, @ref);
        Audit($"platform {platformId} ({level}) connected to {url}" + (@ref != null ? " " + @ref : "") + $", copy -> {backup}");
        if (Live) try { Reload.Request(); } catch { }
        return new PlatformResult(platformId, folder, "connected", backup,
            $"clone of {url}" + (@ref != null ? $" ({@ref})" : "") + (added.Count > 0 ? $"; {added.Count} file(s) you added carried over (not committed)" : ""));
    }

    /// <summary>Where a platform of the package would go on a level and what is in the way.</summary>
    public sealed record PlatformPlan(PlatformItem Platform, string Target, string State, string Owner, string OwnerVersion, List<(string Where, string Folder, string Owner)> Elsewhere)
    {
        /// <summary>new: nothing there; update: the folder of this plugin; conflict: a folder without marker / of another
        /// plugin, or a platform of the same name elsewhere - kept unless replace is chosen.</summary>
        public bool Conflict => State == "conflict";
    }

    static string LevelRoot(string level, string solutionDir) =>
        level == "project" ? KnowledgeLayers.ProjectRoot(solutionDir) ?? throw new Exception("the project level needs --solution <sln>") : KnowledgeLayers.UserRoot;

    public static List<PlatformPlan> Plan(Package pkg, string level)
    {
        var list = new List<PlatformPlan>();
        if (pkg.Platforms.Count == 0) return list;
        var root = LevelRoot(level, pkg.SolutionDir);
        List<KnowledgeLayers.PlatformDef> known;
        try { known = KnowledgeLayers.KnownPlatforms(pkg.SolutionDir); } catch { known = new(); }
        foreach (var pl in pkg.Platforms)
        {
            var target = Path.Combine(root, PlatformsDir, pl.Id);
            var elsewhere = new List<(string, string, string)>();
            // company and TCAGENT_PLATFORMS (the roots of the definition), and the platform folder of the other level
            foreach (var r in known.FirstOrDefault(d => d.Name.Equals(pl.Id, StringComparison.OrdinalIgnoreCase))?.Roots ?? new List<string>())
                if (!Same(r, target))
                    elsewhere.Add((Under(r, KnowledgeLayers.CompanyRoot) ? "company" : Under(r, KnowledgeLayers.UserRoot) ? "user"
                                   : Under(r, KnowledgeLayers.ProjectRoot(pkg.SolutionDir)) ? "project" : "TCAGENT_PLATFORMS", r, ReadMarker(r)?.Plugin));
            foreach (var (lv, lr) in new[] { ("user", KnowledgeLayers.UserRoot), ("project", KnowledgeLayers.ProjectRoot(pkg.SolutionDir)) })
                if (lr != null && Path.Combine(lr, PlatformsDir, pl.Id) is var other && !Same(other, target) && Directory.Exists(other)
                    && !elsewhere.Any(e => Same(e.Item2, other)))
                    elsewhere.Add((lv, other, ReadMarker(other)?.Plugin));
            string state, owner = null, ownerVersion = null;
            if (Directory.Exists(target))
            {
                var m = ReadMarker(target);
                owner = m?.Plugin; ownerVersion = m?.Version;
                state = m?.Plugin == pkg.Plugin.Id ? "update" : "conflict";
            }
            else state = "new";
            // a platform of the same name that another plugin or someone else keeps elsewhere: kept by default too
            if (state == "new" && elsewhere.Any(e => e.Item3 != pkg.Plugin.Id)) state = "conflict";
            list.Add(new PlatformPlan(pl, target, state, owner, ownerVersion, elsewhere));
        }
        return list;
    }

    static bool Same(string a, string b) => string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
    static bool Under(string path, string root) =>
        !string.IsNullOrEmpty(root) && Path.GetFullPath(path).StartsWith(Path.GetFullPath(root).TrimEnd('\\', '/') + "\\", StringComparison.OrdinalIgnoreCase);

    /// <summary>What happened to a platform of the package: installed, updated, replaced (a foreign folder, after a backup),
    /// kept (a conflict, nothing changed), skipped (--no-knowledge), removed (an update no longer brings it).</summary>
    public sealed record PlatformResult(string Id, string Folder, string Action, string Backup, string Reason);

    static List<PlatformResult> InstallPlatforms(Package pkg, string level, bool knowledge, bool replace, bool git = false)
    {
        var results = new List<PlatformResult>();
        var p = pkg.Plugin;
        if (!knowledge)
        {
            foreach (var pl in pkg.Platforms) results.Add(new PlatformResult(pl.Id, null, "skipped", null, "--no-knowledge"));
            return results;
        }
        foreach (var plan in Plan(pkg, level))
        {
            var pl = plan.Platform;
            if (plan.Conflict && !replace)
            {
                var why = Directory.Exists(plan.Target)
                    ? $"{plan.Target} exists" + (plan.Owner != null ? $" (from the plugin '{plan.Owner}')" : " (not from a plugin)")
                    : "the platform comes from " + string.Join(", ", plan.Elsewhere.Select(e => $"{e.Where} ({e.Folder})"));
                results.Add(new PlatformResult(pl.Id, plan.Target, "kept", null, why + " - kept; --replace-knowledge replaces it"));
                continue;
            }
            // the folder of this plugin is a clone: never replaced by files, moved forward with Git if it is clean
            if (plan.State == "update" && KnowledgeLayers.IsGitRepo(plan.Target))
            {
                var u = UpdateClone(plan.Target, pl, p);
                results.Add(u);
                Audit($"plugin install {p.Id} {p.Version} ({level}): platform {pl.Id} {u.Action} (Git) in {plan.Target} - {u.Reason}");
                continue;
            }
            // a clone instead of the copy: asked for, user level, the platform names its repository, git there and reachable
            string cloneWhy = null;
            var clone = git && pl.Repository != null;
            if (clone && level != "user") { clone = false; cloneWhy = "the project level gets the copy (versioned in the project's repository)"; }
            else if (git && pl.Repository == null) cloneWhy = "platform.md names no repository (tcagent-repository) - copied";
            else if (clone && !GitAvailable()) { clone = false; cloneWhy = "git not found - copied"; }
            else if (clone && Unreachable(pl.Repository, pl.Ref) is { } unreachable) { clone = false; cloneWhy = $"{pl.Repository} not reachable ({unreachable}) - copied; connect it later"; }
            string backup = null;
            List<string> added = new();
            if (Directory.Exists(plan.Target))
            {
                // files the user added to the platform folder of this plugin are carried over into the new version
                var old = ReadMarker(plan.Target);
                if (plan.State == "update" && old != null)
                    added = Directory.EnumerateFiles(plan.Target, "*", SearchOption.AllDirectories)
                                     .Select(f => Path.GetRelativePath(plan.Target, f).Replace('\\', '/'))
                                     .Where(r => r != MarkerFile && !old.Files.Contains(r, StringComparer.OrdinalIgnoreCase)).ToList();
                backup = MovePlatformAway(plan.Target, pl.Id);
            }
            var cloned = false;
            if (clone)
                try { Clone(pl.Repository, pl.Ref, plan.Target); cloned = true; }
                catch (Exception ex) { cloneWhy = $"clone of {pl.Repository} failed ({Short(ex)}) - copied; connect it later"; }
            if (!cloned) CopyDir(pl.Folder, plan.Target);
            foreach (var r in added)
            {
                var to = Path.Combine(plan.Target, r);
                if (File.Exists(to)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Copy(Path.Combine(backup!, r), to);
            }
            WriteMarker(plan.Target, pl.Folder, p, cloned, cloned ? pl.Repository : null, cloned ? pl.Ref : null);
            var action = plan.State == "update" ? "updated" : backup != null ? "replaced" : "installed";
            var notes = new List<string>();
            if (cloned) notes.Add($"Git: clone of {pl.Repository}" + (pl.Ref != null ? $" ({pl.Ref})" : "") + " - Fetch, Pull & Merge, Commit and Push in the Files tab");
            if (cloneWhy != null) notes.Add(cloneWhy);
            if (backup != null && GitWarning(backup) is { } bw) notes.Add("the replaced folder: " + bw);
            if (plan.Elsewhere.Count > 0) notes.Add("also defined in " + string.Join(", ", plan.Elsewhere.Select(e => $"{e.Where} ({e.Folder})")) + " - this folder adds to it");
            if (added.Count > 0) notes.Add($"{added.Count} file(s) you added there kept");
            results.Add(new PlatformResult(pl.Id, plan.Target, action, backup, notes.Count == 0 ? null : string.Join("; ", notes)));
            Audit($"plugin install {p.Id} {p.Version} ({level}): platform {pl.Id} {action} in {plan.Target}" + (backup != null ? $", backup {backup}" : ""));
        }
        // an update: platforms of this plugin the new version no longer brings
        foreach (var gone in OwnPlatforms(LevelRoot(level, pkg.SolutionDir), p.Id).Where(f => !pkg.Platforms.Any(x => x.Id.Equals(Path.GetFileName(f), StringComparison.OrdinalIgnoreCase))))
        {
            var warn = GitWarning(gone);
            var to = MovePlatformAway(gone, Path.GetFileName(gone));
            results.Add(new PlatformResult(Path.GetFileName(gone), gone, "removed", to, $"{p.Version} no longer brings it" + (warn != null ? "; " + warn : "")));
            Audit($"plugin install {p.Id} {p.Version} ({level}): platform {Path.GetFileName(gone)} removed -> {to}");
        }
        return results;
    }

    /// <summary>The platform folders of a level root whose marker names the plugin.</summary>
    static List<string> OwnPlatforms(string levelRoot, string pluginId)
    {
        var dir = levelRoot == null ? null : Path.Combine(levelRoot, PlatformsDir);
        if (dir == null || !Directory.Exists(dir)) return new List<string>();
        return Directory.GetDirectories(dir).Where(d => ReadMarker(d)?.Plugin == pluginId).OrderBy(d => d, StringComparer.OrdinalIgnoreCase).ToList();
    }

    // ------------------------------------------------------------------ install
    public sealed record InstallResult(Plugins.Plugin Plugin, string Folder, string Level, string Replaced, string Backup, bool Approved)
    {
        public List<PlatformResult> Platforms { get; init; } = new();
    }

    /// <summary>Installs a package into the user or project level (see the header for the rules). knowledge: also install the
    /// platforms it brings; replaceKnowledge: replace a platform folder that is in the way (not of this plugin).</summary>
    public static InstallResult Install(string file, string level, string solutionDir, bool force, bool knowledge = true, bool replaceKnowledge = false, bool knowledgeGit = false)
    {
        level = (level ?? "user").ToLowerInvariant();
        if (level is not ("user" or "project")) throw new Exception("a package is installed for you (--level user) or for this project (--level project)");
        var lv = Modules.Levels(solutionDir).FirstOrDefault(l => l.Name == level)
                 ?? throw new Exception("the project level needs --solution <sln>");
        using var pkg = Open(file, solutionDir);
        var p = pkg.Plugin;
        var allowed = Plugins.CompanyAllows(p.Hash, out var why);
        if (!allowed) throw new Exception(why);
        var target = Path.Combine(lv.Root, "plugins", p.Id);
        var found = Plugins.Found(solutionDir).Where(x => x.Id == p.Id).ToList();
        var higher = found.FirstOrDefault(x => x.Level is "company" or "team" && x.Status != "invalid");
        if (higher != null) throw new Exception($"the {higher.Level} level already has the plugin '{p.Id}' ({higher.Folder}) - it wins; ask whoever looks after that level");
        // the folder of the id on this level, whatever its folder name (plugins\<id> normally)
        var same = found.FirstOrDefault(x => x.Level == level && !string.Equals(x.Folder, target, StringComparison.OrdinalIgnoreCase))?.Folder;
        var existing = Directory.Exists(target) ? target : same;
        string replaced = null, backup = null;
        if (existing != null)
        {
            var old = found.FirstOrDefault(x => string.Equals(x.Folder, existing, StringComparison.OrdinalIgnoreCase));
            replaced = old?.Version ?? "?";
            var vNew = Updates.ParseVersion(p.Version ?? "");
            var vOld = Updates.ParseVersion(old?.Version ?? "");
            if (!force && (vNew == null || vOld != null && vNew <= vOld))
                throw new Exception($"'{p.Id}' {old?.Version ?? "(no version)"} is installed - the package has {p.Version ?? "no version"}. " +
                                    "Only a higher version replaces it; --force replaces it anyway (after a backup).");
            backup = MoveAwayWhenFree(existing, p.Id, old?.Version, keepMarked: false, update: true);
        }
        // the previous version is in removed\plugins now: a failure from here on puts it back (internal#525)
        var approved = false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            BeforeCopyForTests?.Invoke(target);
            // the plugin folder is exactly the package, platforms/ included: its hash stays the package hash (approval, allow list)
            CopyDir(pkg.Folder, target);
            // confirming the install is the approval of exactly this content: needed on the project level
            if (level == "project")
            {
                if (Plugins.HashOf(target) != p.Hash) throw new Exception("the installed files differ from the package - not approved");
                Plugins.Approve(p.Hash);
                approved = true;
            }
        }
        catch (Exception ex) when (existing != null)
        {
            throw new Exception($"Installing '{p.Id}' {p.Version} failed: {ex.Message} - " + RestoreBackup(backup, existing, target, p.Id, replaced), ex);
        }
        Audit($"plugin install {p.Id} {p.Version} ({level}) sha256 {p.Hash}" + (replaced != null ? $", replaced {replaced}" : ""));
        var platforms = InstallPlatforms(pkg, level, knowledge, replaceKnowledge, knowledgeGit);
        // one reload for both: running servers read the plugins and the platforms again
        if (Live) try { Reload.Request(); } catch { }
        return new InstallResult(p, target, level, replaced, backup, approved) { Platforms = platforms };
    }

    /// <summary>Tests: runs after the previous version was moved away, before the package is copied (throw to make it fail).</summary>
    internal static Action<string> BeforeCopyForTests;

    /// <summary>After a failed install over an installed plugin: removes what was copied and moves the previous version back from
    /// removed\plugins. Returns the sentence for the error: restored, or where the backup is and how to restore it.</summary>
    static string RestoreBackup(string backup, string folder, string target, string id, string version)
    {
        if (backup == null || !Directory.Exists(backup))
            return $"the previous version {version} was moved away by a running TcAgent server (to removed\\plugins\\{id}-{version}-<time> " +
                   $"in its %LOCALAPPDATA%\\TcAgent) and could not be put back; install the package again, or move that folder back to {folder}.";
        try
        {
            if (Directory.Exists(target)) DeleteTree(target);   // what was copied of the new version
            Directory.CreateDirectory(Path.GetDirectoryName(folder)!);
            Directory.Move(backup, folder);
            try { File.Delete(Path.Combine(folder, UninstallMarker)); } catch { }
            Audit($"plugin install {id}: failed, previous version {version} restored from {backup}");
            if (Live) try { Reload.Request(); } catch { }
            return $"the previous version {version} was restored to {folder}.";
        }
        catch (Exception ex)
        {
            Audit($"plugin install {id}: failed, restoring {backup} failed: {ex.Message}");
            return $"restoring the previous version {version} failed too ({ex.Message}). Its backup is {backup}: close the AI clients " +
                   $"that use TcAgent, delete {folder} if it exists and move the backup folder back to {folder} (or install the package again).";
        }
    }

    // ------------------------------------------------------------------ uninstall
    /// <summary>Platforms: the platforms the plugin brought on its level (moved to removed\platforms).</summary>
    public sealed record UninstallResult(Plugins.Plugin Plugin, string MovedTo, bool Pending, List<PlatformResult> Platforms);

    /// <summary>Moves the plugin of the user or project level to removed\plugins, with the platforms it brought on its level
    /// (to removed\platforms). A plugin that still runs is stopped first; if its folder stays in use, the plugin is marked and
    /// the move finishes later (Pending).</summary>
    public static UninstallResult Uninstall(string id, string level, string solutionDir)
    {
        id = (id ?? "").Trim().ToLowerInvariant();
        var all = Plugins.Found(solutionDir).Where(x => x.Id == id || string.Equals(Path.GetFileName(x.Folder), id, StringComparison.OrdinalIgnoreCase)).ToList();
        if (all.Count == 0) throw new Exception($"No plugin '{id}'" + (solutionDir == null ? " (plugins of a project: pass --solution)" : ""));
        var mine = all.Where(x => x.Level is "user" or "project" && (level == null || x.Level == level)).ToList();
        if (mine.Count == 0)
        {
            var other = all[0];
            throw new Exception($"'{id}' is on the {other.Level} level - it can only be switched off here (modules disable plugin:{id})");
        }
        if (mine.Count > 1) throw new Exception($"'{id}' is on the user and the project level - name one with --level user|project");
        var p = mine[0];
        var to = MoveAwayWhenFree(p.Folder, p.Id, p.Version, keepMarked: true);
        if (p.Hash != null) Plugins.Revoke(p.Hash);
        Audit($"plugin uninstall {p.Id} {p.Version} ({p.Level}) -> " + (to ?? "pending: " + p.Folder + " is still in use, it moves at the next start"));
        // the platforms it brought on its level (knowledge files: no process holds them, but an editor or Explorer may)
        var platforms = new List<PlatformResult>();
        var levelRoot = p.Level == "project" ? KnowledgeLayers.ProjectRoot(solutionDir) : KnowledgeLayers.UserRoot;
        foreach (var f in OwnPlatforms(levelRoot, p.Id))
        {
            var m = ReadMarker(f);
            var added = m == null ? 0 : Directory.EnumerateFiles(f, "*", SearchOption.AllDirectories)
                                              .Count(x => Path.GetFileName(x) != MarkerFile && !m.Files.Contains(Path.GetRelativePath(f, x).Replace('\\', '/'), StringComparer.OrdinalIgnoreCase));
            var warn = GitWarning(f);
            string dest;
            try { dest = MoveAway(f, Path.GetFileName(f), null, RemovedPlatformsRoot); }
            catch (Exception ex) when (InUse(ex))
            {
                platforms.Add(new PlatformResult(Path.GetFileName(f), f, "kept", null,
                                                 $"still in use ({ex.Message}) - close the files of {f} and remove the folder yourself"));
                continue;
            }
            var notes = new[] { added > 0 ? $"{added} file(s) you added there moved with it" : null, warn }.Where(x => x != null).ToList();
            platforms.Add(new PlatformResult(Path.GetFileName(f), f, "removed", dest, notes.Count == 0 ? null : string.Join("; ", notes)));
            Audit($"plugin uninstall {p.Id} {p.Version} ({p.Level}): platform {Path.GetFileName(f)} -> {dest}");
        }
        if (Live) try { Reload.Request(); } catch { }
        return new UninstallResult(p, to, to == null, platforms);
    }

    /// <summary>The marker of a plugin folder that is being uninstalled or replaced: Plugins.Found skips the folder, so running
    /// servers stop its process at their next reload.</summary>
    public const string UninstallMarker = ".tcagent-uninstall";

    /// <summary>How long a folder in use is tried again (ms between the tries): a server sees the reload signal within two seconds
    /// and gives a plugin two seconds to end before it is killed. Tests set shorter ones.</summary>
    public static int[] RetryDelaysMs = { 250, 500, 1000, 1500, 2000, 2000, 2000, 2000, 2000 };

    /// <summary>A file of the folder is open (sharing violation) or access is denied - not a path that does not exist.</summary>
    static bool InUse(Exception ex) => ex is UnauthorizedAccessException or IOException and not (DirectoryNotFoundException or FileNotFoundException);

    /// <summary>The marker an update writes starts with it: running servers stop the plugin but leave the move to the installer.</summary>
    const string UpdateMarkerPrefix = "update ";

    /// <summary>MoveAway, and when the folder is in use: mark it, ask the running servers to reload (they stop the plugin) and try
    /// again. Returns null if the folder is still in use at the end and keepMarked is set (the move finishes later); without
    /// keepMarked the marker is removed again (the plugin runs on) and an error says what to do. update: the marker tells the
    /// servers not to move the folder themselves. A folder that is gone meanwhile was moved by a running server (FinishPending of
    /// an older TcAgent does that for every marked folder, internal#525): its backup in removed\plugins is returned (null: not found).</summary>
    static string MoveAwayWhenFree(string folder, string id, string version, bool keepMarked, bool update = false)
    {
        var started = DateTime.Now;
        try { return MoveAway(folder, id, version); }
        catch (Exception ex) when (InUse(ex)) { }
        var marker = Path.Combine(folder, UninstallMarker);
        var wasMarked = File.Exists(marker);   // an uninstall still pending stays one
        if (!wasMarked) try { File.WriteAllText(marker, (update ? UpdateMarkerPrefix : "") + DateTime.Now.ToString("o")); } catch { }
        if (Live) try { Reload.Request(); } catch { }
        Exception last = null;
        foreach (var ms in RetryDelaysMs)
        {
            Thread.Sleep(ms);
            if (!Directory.Exists(folder)) return MovedByServer(id, version, started);
            try { return MoveAway(folder, id, version); }
            catch (Exception ex) when (InUse(ex)) { last = ex; }
            catch (Exception) when (!Directory.Exists(folder)) { return MovedByServer(id, version, started); }
        }
        if (keepMarked) return null;
        if (!wasMarked) try { File.Delete(marker); } catch { }
        if (Live) try { Reload.Request(); } catch { }
        throw new Exception($"{folder} is still in use ({last?.Message}). The TcAgent servers did not stop the plugin in time - " +
                            "close the AI clients that use TcAgent and try again. Nothing was changed: the installed version stays.");
    }

    /// <summary>The backup a running server made of the plugin folder while the install or uninstall waited for it: the newest
    /// removed\plugins\&lt;id&gt;-&lt;version&gt;-&lt;time&gt; since started. null if there is none (a server with another %LOCALAPPDATA%).</summary>
    static string MovedByServer(string id, string version, DateTime started)
    {
        var prefix = $"{id}-{(string.IsNullOrEmpty(version) ? "0" : version)}-";
        var since = started.AddSeconds(-2).ToString("yyyyMMdd-HHmmss");
        try
        {
            if (!Directory.Exists(RemovedRoot)) return null;
            var to = Directory.GetDirectories(RemovedRoot)
                              .Select(d => (Dir: d, Name: Path.GetFileName(d)))
                              .Where(x => x.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                                          && string.CompareOrdinal(x.Name[prefix.Length..], since) >= 0
                                          && File.Exists(Path.Combine(x.Dir, "plugin.json")))
                              .OrderByDescending(x => x.Name, StringComparer.Ordinal)
                              .Select(x => x.Dir).FirstOrDefault();
            if (to != null) try { File.Delete(Path.Combine(to, UninstallMarker)); } catch { }
            return to;
        }
        catch { return null; }
    }

    /// <summary>Finishes the uninstall of marked plugin folders that were still in use (Plugins.Found calls it); quiet when a
    /// folder is still in use.</summary>
    internal static void FinishPending(string folder)
    {
        try
        {
            var marker = Path.Combine(folder, UninstallMarker);
            if (!File.Exists(marker)) return;
            // an update waits for the folder: the installer moves it itself (moving it here made the install fail, internal#525);
            // a marker left by an installer that ended without removing it is dropped after a while (the plugin runs again)
            if (File.ReadAllText(marker).StartsWith(UpdateMarkerPrefix, StringComparison.Ordinal))
            {
                if (File.GetLastWriteTime(marker) < DateTime.Now.AddMinutes(-10)) File.Delete(marker);
                return;
            }
            string id = Path.GetFileName(folder).ToLowerInvariant(), version = null;
            try
            {
                var o = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "plugin.json"))) as JsonObject;
                id = o?["id"]?.ToString() ?? id; version = o?["version"]?.ToString();
            }
            catch { }
            var to = MoveAway(folder, id, version);
            try { File.Delete(Path.Combine(to, UninstallMarker)); } catch { }
            try { Log.Info($"plugin {id}: pending uninstall finished -> {to}"); } catch { }
        }
        catch { }
    }

    /// <summary>Moves a platform folder to removed\platforms; a folder in use (a file open in an editor, Explorer in it) gets a
    /// message that says so instead of the bare IO error.</summary>
    static string MovePlatformAway(string folder, string id)
    {
        try { return MoveAway(folder, id, null, RemovedPlatformsRoot); }
        catch (Exception ex) when (InUse(ex)) { throw new Exception($"{folder} is in use ({ex.Message}) - close its files (editor, Explorer) and try again."); }
    }

    /// <summary>Moves a plugin folder to removed\plugins\<id>-<version>-<time> (the backup of an update, or an uninstall), a
    /// platform folder (removedRoot = RemovedPlatformsRoot) to removed\platforms\<id>-<time>. Throws IOException /
    /// UnauthorizedAccessException while the folder is in use.</summary>
    static string MoveAway(string folder, string id, string version, string removedRoot = null)
    {
        removedRoot ??= RemovedRoot;
        Directory.CreateDirectory(removedRoot);
        var name = version == null && removedRoot == RemovedPlatformsRoot ? $"{id}-{DateTime.Now:yyyyMMdd-HHmmss}"
                                                                          : $"{id}-{(string.IsNullOrEmpty(version) ? "0" : version)}-{DateTime.Now:yyyyMMdd-HHmmss}";
        var dest = Path.Combine(removedRoot, name);
        for (var n = 2; Directory.Exists(dest); n++) dest = Path.Combine(removedRoot, name + "-" + n);
        if (string.Equals(Path.GetPathRoot(Path.GetFullPath(folder)), Path.GetPathRoot(Path.GetFullPath(dest)), StringComparison.OrdinalIgnoreCase))
            Directory.Move(folder, dest);
        else
        {
            // another drive (a project on D:): first a rename next to it - it fails as a whole while a file is in use, so the
            // folder is never left half deleted - then copy and delete; a rest that cannot be deleted keeps the marker
            var staging = folder.TrimEnd('\\', '/') + ".tcagent-removing";
            for (var n = 2; Directory.Exists(staging); n++) staging = folder.TrimEnd('\\', '/') + ".tcagent-removing-" + n;
            Directory.Move(folder, staging);
            try { File.WriteAllText(Path.Combine(staging, UninstallMarker), DateTime.Now.ToString("o")); } catch { }
            CopyDir(staging, dest);
            try { DeleteTree(staging); } catch { }
        }
        try { File.Delete(Path.Combine(dest, UninstallMarker)); } catch { }
        return dest;
    }

    static void CopyDir(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var d in Directory.GetDirectories(from, "*", SearchOption.AllDirectories)) Directory.CreateDirectory(Path.Combine(to, Path.GetRelativePath(from, d)));
        foreach (var f in Directory.GetFiles(from, "*", SearchOption.AllDirectories)) File.Copy(f, Path.Combine(to, Path.GetRelativePath(from, f)), true);
    }

    // the audit log gets a line like a changing tool call (tool "plugins", class ProjectWrite)
    static void Audit(string what)
    {
        try { Log.Info(what); } catch { }
        if (!Live) return;
        try
        {
            AuditLog.Append(AuditLog.DefaultPath(), new JsonObject
            {
                ["time"] = DateTime.Now.ToString("o"), ["tool"] = "plugins", ["class"] = ToolClass.ProjectWrite.ToString(), ["ok"] = true, ["ms"] = 0,
                ["args"] = new JsonObject(), ["result"] = what, ["pid"] = Environment.ProcessId, ["client"] = "cli"
            }.ToJsonString());
        }
        catch { }
    }

    // ------------------------------------------------------------------ JSON for the window
    static string Rel(Package pkg, string file) => file == null ? null : Path.GetRelativePath(pkg.Folder, file).Replace('\\', '/');

    public static JsonObject Describe(Package pkg) => new()
    {
        ["file"] = pkg.File, ["id"] = pkg.Plugin.Id, ["name"] = pkg.Plugin.Name, ["description"] = pkg.Plugin.Description, ["version"] = pkg.Plugin.Version,
        ["command"] = string.Join(" ", new[] { pkg.Plugin.Command }.Concat(pkg.Plugin.Args)), ["hash"] = pkg.Plugin.Hash,
        ["files"] = Directory.EnumerateFiles(pkg.Folder, "*", SearchOption.AllDirectories).Count(),
        ["readme"] = File.Exists(Path.Combine(pkg.Folder, "README.md")), ["license"] = File.Exists(Path.Combine(pkg.Folder, "LICENSE")) || File.Exists(Path.Combine(pkg.Folder, "LICENSE.md")) || File.Exists(Path.Combine(pkg.Folder, "LICENSE.txt")),
        ["tools"] = new JsonObject(pkg.Plugin.Tools.Select(t => KeyValuePair.Create(pkg.Plugin.Prefix + t.Key, (JsonNode)Plugins.ClassName(t.Value)))),
        ["toolDescriptions"] = new JsonObject(pkg.Plugin.ToolDescriptions.Select(t => KeyValuePair.Create(pkg.Plugin.Prefix + t.Key, (JsonNode)t.Value))),
        ["allowed"] = Plugins.CompanyAllows(pkg.Plugin.Hash, out var why), ["notAllowed"] = why,
        // the icon as a path in the package (the unpacked folder is temporary) and why it is not used
        ["icon"] = Rel(pkg, pkg.Plugin.Icon), ["iconDark"] = Rel(pkg, pkg.Plugin.IconDark), ["iconWarning"] = pkg.Plugin.IconWarning,
        ["installed"] = pkg.Installed == null ? null : new JsonObject
        {
            ["level"] = pkg.Installed.Level, ["version"] = pkg.Installed.Version, ["folder"] = pkg.Installed.Folder, ["status"] = pkg.Installed.Status
        },
        ["platforms"] = DescribePlatforms(pkg)
    };

    /// <summary>The platforms of the package with their content and, per level, where they would go and what is in the way.</summary>
    static JsonArray DescribePlatforms(Package pkg)
    {
        var arr = new JsonArray();
        var levels = new[] { "user", "project" }.Where(l => l == "user" || KnowledgeLayers.ProjectRoot(pkg.SolutionDir) != null)
                                               .ToDictionary(l => l, l => Plan(pkg, l));
        foreach (var pl in pkg.Platforms)
        {
            var targets = new JsonObject();
            foreach (var (lv, plans) in levels)
            {
                var plan = plans.First(x => x.Platform.Id == pl.Id);
                targets[lv] = new JsonObject
                {
                    ["folder"] = plan.Target, ["state"] = plan.State, ["owner"] = plan.Owner, ["ownerVersion"] = plan.OwnerVersion,
                    ["elsewhere"] = new JsonArray(plan.Elsewhere.Select(e => (JsonNode)new JsonObject { ["where"] = e.Where, ["folder"] = e.Folder, ["owner"] = e.Owner }).ToArray())
                };
            }
            // the repository of the platform: can the install clone it here (git there, repository answers)?
            JsonObject git = null;
            if (pl.Repository != null)
            {
                var available = GitAvailable();
                var why = available ? Unreachable(pl.Repository, pl.Ref) : "git not found - install Git for Windows";
                git = new JsonObject { ["available"] = available, ["reachable"] = why == null, ["reason"] = why };
            }
            arr.Add(new JsonObject
            {
                ["id"] = pl.Id, ["description"] = pl.Description, ["files"] = pl.Files, ["skills"] = pl.Skills, ["workflows"] = pl.Workflows,
                ["rules"] = pl.Rules, ["knowledge"] = pl.Knowledge, ["prompts"] = pl.Prompts, ["lessons"] = pl.Lessons, ["targets"] = targets,
                ["repository"] = pl.Repository, ["ref"] = pl.Ref, ["git"] = git, ["items"] = ItemsOf(pl.Folder)
            });
        }
        return arr;
    }

    static string Contents(PlatformItem pl) =>
        string.Join(", ", new[] { (pl.Skills, "skill(s)"), (pl.Workflows, "workflow(s)"), (pl.Rules, "rule file(s)"), (pl.Knowledge, "knowledge file(s)"), (pl.Prompts, "prompt(s)"), (pl.Lessons, "lesson(s)") }
                                .Where(x => x.Item1 > 0).Select(x => $"{x.Item1} {x.Item2}").DefaultIfEmpty("platform.md only")) + $" - {pl.Files} file(s)";

    static string PlanText(PlatformPlan plan, string level) => plan.State switch
    {
        "new" => $"new for the {level} level -> {plan.Target}",
        "update" => $"replaces the copy of {plan.Owner} {plan.OwnerVersion} -> {plan.Target}",
        _ => (Directory.Exists(plan.Target) ? $"{plan.Target} exists ({(plan.Owner != null ? "from the plugin " + plan.Owner : "not from a plugin")})"
                                             : "also defined in " + string.Join(", ", plan.Elsewhere.Select(e => $"{e.Where} ({e.Folder})")))
             + " - kept unless --replace-knowledge"
    };

    // ------------------------------------------------------------------ command line
    // TcAgent.exe plugins pack <folder> [--out <file.tcap>]
    // TcAgent.exe plugins inspect <file.tcap> [--solution <sln>] [--json]
    // TcAgent.exe plugins install <file.tcap> [--level user|project] [--solution <sln>] [--force] [--knowledge|--no-knowledge] [--replace-knowledge] [--knowledge-git] --yes
    // TcAgent.exe plugins connect <platform-id> [--repository <url>] [--ref <branch|tag>]     a copied platform becomes a clone
    // TcAgent.exe plugins uninstall <id> [--level user|project] [--solution <sln>]
    public static int RunCli(string sub, string[] args)
    {
        string arg = null, sln = null, level = null, outFile = null, repository = null, gitRef = null;
        bool json = false, force = false, yes = false, knowledge = true, replaceKnowledge = false, knowledgeGit = false;
        for (int i = 2; i < args.Length; i++)
        {
            var a = args[i];
            string Val() => i + 1 < args.Length ? args[++i] : throw new Exception(a + " needs a value");
            switch (a)
            {
                case "--solution" or "-s": sln = Val(); break;
                case "--level": level = Val().ToLowerInvariant(); break;
                case "--out" or "-o": outFile = Val(); break;
                case "--json": json = true; break;
                case "--force": force = true; break;
                case "--yes" or "-y": yes = true; break;
                case "--knowledge": knowledge = true; break;
                case "--no-knowledge": knowledge = false; break;
                case "--replace-knowledge": replaceKnowledge = true; break;
                case "--knowledge-git": knowledgeGit = true; break;
                case "--repository": repository = Val(); break;
                case "--ref": gitRef = Val(); break;
                default:
                    if (a.StartsWith("--")) throw new Exception("unknown option " + a);
                    if (arg != null) throw new Exception("too many arguments: " + a);
                    arg = a; break;
            }
        }
        if (arg == null) throw new Exception(sub == "uninstall" ? "which plugin? plugins uninstall <id>" : sub == "pack" ? "which folder? plugins pack <folder>"
                                             : sub == "connect" ? "which platform? plugins connect <platform-id> [--repository <url>] [--ref <branch>]" : $"which package? plugins {sub} <file{Extension}>");
        if (sln != null && !File.Exists(sln)) throw new Exception("Solution not found: " + sln);
        var dir = sln != null ? Path.GetDirectoryName(Path.GetFullPath(sln)) : null;
        try { return Run(sub, arg, dir, level, outFile, json, force, yes, knowledge, replaceKnowledge, knowledgeGit, repository, gitRef); }
        // the command line was right, the action failed: no hint on the usage (the Knowledge window shows this text as it is)
        catch (Exception ex) { Console.Error.WriteLine("Error: " + ex.Message); return Cli.Failed; }
    }

    static int Run(string sub, string arg, string dir, string level, string outFile, bool json, bool force, bool yes,
                   bool knowledge, bool replaceKnowledge, bool knowledgeGit, string repository, string gitRef)
    {
        switch (sub)
        {
            case "pack":
                var f = Pack(arg, outFile);
                Console.WriteLine($"Packed: {f}");
                return Cli.Ok;
            case "inspect":
            {
                using var pkg = Open(arg, dir);
                var d = Describe(pkg);
                if (json) { Console.WriteLine(d.ToJsonString(new JsonSerializerOptions { WriteIndented = true })); return Cli.Ok; }
                Console.WriteLine(Text(pkg));
                return Cli.Ok;
            }
            case "install":
            {
                if (!yes)
                {
                    using (var pkg = Open(arg, dir))
                    {
                        Console.WriteLine(Text(pkg, level ?? "user", knowledge, replaceKnowledge));
                    }
                    Console.WriteLine("\nNothing installed. Check the content above, then run the same command with --yes - that approves exactly this content.");
                    return Cli.Usage;
                }
                var r = Install(arg, level, dir, force, knowledge, replaceKnowledge, knowledgeGit);
                Console.WriteLine($"Installed: {r.Plugin.Id} {r.Plugin.Version} ({r.Level}) in {r.Folder}" +
                                  (r.Replaced != null ? $"\n  replaced {r.Replaced} - backup: {r.Backup ?? "moved by a running TcAgent server to removed\\plugins in its %LOCALAPPDATA%\\TcAgent"}" : "") +
                                  (r.Approved ? "\n  approved for exactly this content (sha256 " + r.Plugin.Hash + ")" : "") +
                                  string.Concat(r.Platforms.Select(x => $"\n  platform {x.Id}: {x.Action}" + (x.Folder != null && x.Action != "kept" ? " in " + x.Folder : "") +
                                                                       (x.Backup != null ? ", backup: " + x.Backup : "") + (x.Reason != null ? " - " + x.Reason : ""))) +
                                  "\n  It runs the next time an AI client starts TcAgent (running servers read the plugins again).");
                return Cli.Ok;
            }
            case "connect":
            {
                var c = ConnectPlatform(arg, level, dir, repository, gitRef);
                Console.WriteLine($"Connected: platform {c.Id} in {c.Folder} - {c.Reason}\n  the copy: {c.Backup}\n  Git in the Files tab of the Knowledge window: Fetch, Pull & Merge, Commit, Push.");
                return Cli.Ok;
            }
            case "uninstall":
            {
                var r = Uninstall(arg, level, dir);
                Console.WriteLine((r.Pending
                    ? $"Uninstalled: {r.Plugin.Id} {r.Plugin.Version} ({r.Plugin.Level}) - it no longer runs. Its folder is still in use; it moves to " +
                      $"{RemovedRoot} the next time TcAgent starts.\n  {r.Plugin.Folder}"
                    : $"Uninstalled: {r.Plugin.Id} {r.Plugin.Version} ({r.Plugin.Level}) - moved to {r.MovedTo}") +
                    string.Concat(r.Platforms.Select(x => $"\n  platform {x.Id}: " + (x.Backup != null ? "moved to " + x.Backup : "kept") + (x.Reason != null ? " - " + x.Reason : ""))));
                return Cli.Ok;
            }
        }
        throw new Exception("unknown command plugins " + sub);
    }

    static string Text(Package pkg, string level = null, bool knowledge = true, bool replaceKnowledge = false)
    {
        var p = pkg.Plugin;
        var sb = new StringBuilder();
        sb.AppendLine($"Package:  {pkg.File}");
        sb.AppendLine($"Plugin:   {p.Name} ({p.Id}) {p.Version}");
        if (!string.IsNullOrEmpty(p.Description)) sb.AppendLine($"          {p.Description}");
        sb.AppendLine($"Runs:     {p.Command} {string.Join(" ", p.Args)}");
        sb.AppendLine("Tools:    " + (p.Tools.Count == 0 ? "none declared - every tool counts as changing and is confirmed before each call"
                                                           : string.Join(", ", p.Tools.Select(t => $"{p.Prefix}{t.Key} ({Plugins.ClassName(t.Value)})"))));
        sb.AppendLine("Icon:     " + (p.Icon != null ? Rel(pkg, p.Icon) + (p.IconDark != null ? ", dark theme " + Rel(pkg, p.IconDark) : "") : "the default plugin icon") +
                      (p.IconWarning != null ? " - " + p.IconWarning : ""));
        sb.AppendLine($"sha256:   {p.Hash}");
        if (pkg.Installed != null) sb.AppendLine($"Installed: {pkg.Installed.Version ?? "(no version)"} on the {pkg.Installed.Level} level ({pkg.Installed.Folder})");
        if (!Plugins.CompanyAllows(p.Hash, out var why)) sb.AppendLine("Not allowed: " + why);
        if (pkg.Platforms.Count > 0)
        {
            sb.AppendLine($"Knowledge: {pkg.Platforms.Count} platform(s) for the platform folder of the level" + (knowledge ? "" : " - not installed (--no-knowledge)"));
            var levels = level != null ? new[] { level } : new[] { "user", "project" }.Where(l => l == "user" || KnowledgeLayers.ProjectRoot(pkg.SolutionDir) != null).ToArray();
            var plans = levels.ToDictionary(l => l, l => Plan(pkg, l));
            foreach (var pl in pkg.Platforms)
            {
                sb.AppendLine($"  platform {pl.Id}: {Contents(pl)}");
                if (pl.Repository != null)
                    sb.AppendLine($"    repository: {pl.Repository}" + (pl.Ref != null ? $" ({pl.Ref})" : "") + " - --knowledge-git clones it on the user level (Git in the Files tab)");
                foreach (var (lv, list) in plans)
                {
                    var plan = list.First(x => x.Platform.Id == pl.Id);
                    var s = PlanText(plan, lv);
                    if (plan.Conflict && replaceKnowledge) s = s.Replace(" - kept unless --replace-knowledge", " - replaced (--replace-knowledge)");
                    sb.AppendLine($"    {lv}: {s}");
                }
            }
        }
        return sb.ToString().TrimEnd();
    }
}
