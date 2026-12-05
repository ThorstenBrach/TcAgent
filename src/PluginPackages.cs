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
        public void Dispose() { try { if (Directory.Exists(Folder)) Directory.Delete(Folder, true); } catch { } }
    }

    /// <summary>Unpacks a package into a temporary folder and reads it. Paths outside the folder (.., absolute), .git and a
    /// plugin.json not at the root are refused.</summary>
    public static Package Open(string file, string solutionDir)
    {
        file = Path.GetFullPath(file);
        if (!File.Exists(file)) throw new Exception("file not found: " + file);
        var tmp = Path.Combine(Path.GetTempPath(), "tcagent-plugin-" + Guid.NewGuid().ToString("N")[..12]);
        var pkg = new Package { File = file, Folder = tmp };
        try
        {
            Extract(file, tmp);
            var manifest = Path.Combine(tmp, "plugin.json");
            if (!File.Exists(manifest)) throw new Exception("plugin.json is not at the root of the package");
            var p = new Plugins.Plugin { Folder = tmp, Level = "package" };
            try { Plugins.ReadManifest(p, manifest); } catch (Exception ex) { throw new Exception("plugin.json: " + ex.Message); }
            p.Hash = Plugins.HashOf(tmp);
            pkg.Plugin = p;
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

    // ------------------------------------------------------------------ install
    public sealed record InstallResult(Plugins.Plugin Plugin, string Folder, string Level, string Replaced, string Backup, bool Approved);

    /// <summary>Installs a package into the user or project level (see the header for the rules).</summary>
    public static InstallResult Install(string file, string level, string solutionDir, bool force)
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
            backup = MoveAwayWhenFree(existing, p.Id, old?.Version, keepMarked: false);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        CopyDir(pkg.Folder, target);
        // confirming the install is the approval of exactly this content: needed on the project level
        var approved = false;
        if (level == "project")
        {
            if (Plugins.HashOf(target) != p.Hash) throw new Exception("the installed files differ from the package - not approved");
            Plugins.Approve(p.Hash);
            approved = true;
        }
        if (Live) try { Reload.Request(); } catch { }
        Audit($"plugin install {p.Id} {p.Version} ({level}) sha256 {p.Hash}" + (replaced != null ? $", replaced {replaced}" : ""));
        return new InstallResult(p, target, level, replaced, backup, approved);
    }

    // ------------------------------------------------------------------ uninstall
    public sealed record UninstallResult(Plugins.Plugin Plugin, string MovedTo, bool Pending);

    /// <summary>Moves the plugin of the user or project level to removed\plugins. A plugin that still runs is stopped first;
    /// if its folder stays in use, the plugin is marked and the move finishes later (Pending).</summary>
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
        if (Live) try { Reload.Request(); } catch { }
        Audit($"plugin uninstall {p.Id} {p.Version} ({p.Level}) -> " + (to ?? "pending: " + p.Folder + " is still in use, it moves at the next start"));
        return new UninstallResult(p, to, to == null);
    }

    /// <summary>The marker of a plugin folder that is being uninstalled or replaced: Plugins.Found skips the folder, so running
    /// servers stop its process at their next reload.</summary>
    public const string UninstallMarker = ".tcagent-uninstall";

    /// <summary>How long a folder in use is tried again (ms between the tries): a server sees the reload signal within two seconds
    /// and gives a plugin two seconds to end before it is killed. Tests set shorter ones.</summary>
    public static int[] RetryDelaysMs = { 250, 500, 1000, 1500, 2000, 2000, 2000, 2000, 2000 };

    static bool InUse(Exception ex) => ex is IOException or UnauthorizedAccessException;

    /// <summary>MoveAway, and when the folder is in use: mark it, ask the running servers to reload (they stop the plugin) and try
    /// again. Returns null if the folder is still in use at the end and keepMarked is set (the move finishes later); without
    /// keepMarked the marker is removed again (the plugin runs on) and an error says what to do.</summary>
    static string MoveAwayWhenFree(string folder, string id, string version, bool keepMarked)
    {
        try { return MoveAway(folder, id, version); }
        catch (Exception ex) when (InUse(ex)) { }
        var marker = Path.Combine(folder, UninstallMarker);
        var wasMarked = File.Exists(marker);   // an uninstall still pending stays one
        try { File.WriteAllText(marker, DateTime.Now.ToString("o")); } catch { }
        if (Live) try { Reload.Request(); } catch { }
        Exception last = null;
        foreach (var ms in RetryDelaysMs)
        {
            Thread.Sleep(ms);
            try { return MoveAway(folder, id, version); }
            catch (Exception ex) when (InUse(ex)) { last = ex; }
        }
        if (keepMarked) return null;
        if (!wasMarked) try { File.Delete(marker); } catch { }
        if (Live) try { Reload.Request(); } catch { }
        throw new Exception($"{folder} is still in use ({last?.Message}). The TcAgent servers did not stop the plugin in time - " +
                            "close the AI clients that use TcAgent and try again.");
    }

    /// <summary>Finishes the uninstall of marked plugin folders that were still in use (Plugins.Found calls it); quiet when a
    /// folder is still in use.</summary>
    internal static void FinishPending(string folder)
    {
        try
        {
            if (!File.Exists(Path.Combine(folder, UninstallMarker))) return;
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

    /// <summary>Moves a plugin folder to removed\plugins\<id>-<version>-<time> (the backup of an update, or an uninstall).
    /// Throws IOException / UnauthorizedAccessException while the folder is in use.</summary>
    static string MoveAway(string folder, string id, string version)
    {
        Directory.CreateDirectory(RemovedRoot);
        var name = $"{id}-{(string.IsNullOrEmpty(version) ? "0" : version)}-{DateTime.Now:yyyyMMdd-HHmmss}";
        var dest = Path.Combine(RemovedRoot, name);
        for (var n = 2; Directory.Exists(dest); n++) dest = Path.Combine(RemovedRoot, name + "-" + n);
        if (string.Equals(Path.GetPathRoot(Path.GetFullPath(folder)), Path.GetPathRoot(Path.GetFullPath(dest)), StringComparison.OrdinalIgnoreCase))
            Directory.Move(folder, dest);
        else
        {
            // another drive (a project on D:): first a rename next to it - it fails as a whole while a file is in use, so the
            // plugin is never left half deleted - then copy and delete; a rest that cannot be deleted keeps the marker
            var staging = folder.TrimEnd('\\', '/') + ".tcagent-removing";
            for (var n = 2; Directory.Exists(staging); n++) staging = folder.TrimEnd('\\', '/') + ".tcagent-removing-" + n;
            Directory.Move(folder, staging);
            try { File.WriteAllText(Path.Combine(staging, UninstallMarker), DateTime.Now.ToString("o")); } catch { }
            CopyDir(staging, dest);
            try { Directory.Delete(staging, true); } catch { }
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
        ["allowed"] = Plugins.CompanyAllows(pkg.Plugin.Hash, out var why), ["notAllowed"] = why,
        // the icon as a path in the package (the unpacked folder is temporary) and why it is not used
        ["icon"] = Rel(pkg, pkg.Plugin.Icon), ["iconDark"] = Rel(pkg, pkg.Plugin.IconDark), ["iconWarning"] = pkg.Plugin.IconWarning,
        ["installed"] = pkg.Installed == null ? null : new JsonObject
        {
            ["level"] = pkg.Installed.Level, ["version"] = pkg.Installed.Version, ["folder"] = pkg.Installed.Folder, ["status"] = pkg.Installed.Status
        }
    };

    // ------------------------------------------------------------------ command line
    // TcAgent.exe plugins pack <folder> [--out <file.tcap>]
    // TcAgent.exe plugins inspect <file.tcap> [--solution <sln>] [--json]
    // TcAgent.exe plugins install <file.tcap> [--level user|project] [--solution <sln>] [--force] --yes
    // TcAgent.exe plugins uninstall <id> [--level user|project] [--solution <sln>]
    public static int RunCli(string sub, string[] args)
    {
        string arg = null, sln = null, level = null, outFile = null; bool json = false, force = false, yes = false;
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
                default:
                    if (a.StartsWith("--")) throw new Exception("unknown option " + a);
                    if (arg != null) throw new Exception("too many arguments: " + a);
                    arg = a; break;
            }
        }
        if (arg == null) throw new Exception(sub == "uninstall" ? "which plugin? plugins uninstall <id>" : sub == "pack" ? "which folder? plugins pack <folder>" : $"which package? plugins {sub} <file{Extension}>");
        if (sln != null && !File.Exists(sln)) throw new Exception("Solution not found: " + sln);
        var dir = sln != null ? Path.GetDirectoryName(Path.GetFullPath(sln)) : null;
        try { return Run(sub, arg, dir, level, outFile, json, force, yes); }
        // the command line was right, the action failed: no hint on the usage (the Knowledge window shows this text as it is)
        catch (Exception ex) { Console.Error.WriteLine("Error: " + ex.Message); return Cli.Failed; }
    }

    static int Run(string sub, string arg, string dir, string level, string outFile, bool json, bool force, bool yes)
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
                    using (var pkg = Open(arg, dir)) Console.WriteLine(Text(pkg));
                    Console.WriteLine("\nNothing installed. Check the content above, then run the same command with --yes - that approves exactly this content.");
                    return Cli.Usage;
                }
                var r = Install(arg, level, dir, force);
                Console.WriteLine($"Installed: {r.Plugin.Id} {r.Plugin.Version} ({r.Level}) in {r.Folder}" +
                                  (r.Replaced != null ? $"\n  replaced {r.Replaced} - backup: {r.Backup}" : "") +
                                  (r.Approved ? "\n  approved for exactly this content (sha256 " + r.Plugin.Hash + ")" : "") +
                                  "\n  It runs the next time an AI client starts TcAgent (running servers read the plugins again).");
                return Cli.Ok;
            }
            case "uninstall":
            {
                var r = Uninstall(arg, level, dir);
                Console.WriteLine(r.Pending
                    ? $"Uninstalled: {r.Plugin.Id} {r.Plugin.Version} ({r.Plugin.Level}) - it no longer runs. Its folder is still in use; it moves to " +
                      $"{RemovedRoot} the next time TcAgent starts.\n  {r.Plugin.Folder}"
                    : $"Uninstalled: {r.Plugin.Id} {r.Plugin.Version} ({r.Plugin.Level}) - moved to {r.MovedTo}");
                return Cli.Ok;
            }
        }
        throw new Exception("unknown command plugins " + sub);
    }

    static string Text(Package pkg)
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
        return sb.ToString().TrimEnd();
    }
}
