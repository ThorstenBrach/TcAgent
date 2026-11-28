// Copies of %LOCALAPPDATA%\TcAgent that MSIX-packaged clients keep in %LOCALAPPDATA%\Packages\<family>\LocalCache\Local\TcAgent
// (#17). For a TcAgent started by such a client Windows writes NEW files under %LOCALAPPDATA% into that private copy and,
// when a file exists in both places, shows the private one first - the audit entries, lessons, modules.json ... of the
// client then differ from what the IDE and the other clients see. An EXISTING real file without a private copy is read and
// changed in place, so the fix is to merge each private copy into the real file and rename the private one:
//   - *.jsonl (audit, feedback ...): the lines the real file does not have yet are appended
//   - the same content: nothing to do
//   - different content: the real file stays (outside a package the private version is kept next to it as
//     <name>.from-<family>; inside, the renamed private file is the record) - listed in the log
//   - a file only in the private copy: copied into the real folder by a TcAgent outside a package (a packaged one would
//     only create it in the private copy again) - inside, it stays where it is
// Nothing is deleted: a merged private file is renamed to <name>.merged-<yyyyMMdd>. Transient files (busy.<pid>.txt,
// reload.*, logs, the built-in knowledge copy) are skipped. Runs at every start of TcAgent, inside a package and outside;
// report: logs\package-merge.log. TCAGENT_PACKAGE_MERGE=0 turns it off.
//
// SPDX-License-Identifier: MIT
using System.Text;

namespace TcAgent;

public static class PackageMerge
{
    public sealed record Result(string Copy, int Copied, int LinesAppended, int Same, int Conflicts, int Left, List<string> Lines);

    static readonly string[] SkipDirs = { "logs", "builtin", "app", "lib", "updates", "libcache", "doccache" };

    static bool Skip(string rel)
    {
        var first = rel.Split('\\', '/')[0];
        if (SkipDirs.Contains(first, StringComparer.OrdinalIgnoreCase)) return true;
        var name = Path.GetFileName(rel);
        return name.StartsWith("busy.", StringComparison.OrdinalIgnoreCase) || name.StartsWith("reload.", StringComparison.OrdinalIgnoreCase) ||
               name.StartsWith("redirect-probe.", StringComparison.OrdinalIgnoreCase) ||
               name.Contains(".merged-", StringComparison.OrdinalIgnoreCase) || name.Contains(".from-", StringComparison.OrdinalIgnoreCase) ||
               name.Equals("package-merge.lock", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The package copies of the TcAgent folder that still have files to merge.</summary>
    public static List<(string Family, string Copy)> Copies(string localAppData, string onlyFamily = null)
    {
        var list = new List<(string, string)>();
        try
        {
            var pk = Path.Combine(localAppData, "Packages");
            if (!Directory.Exists(pk)) return list;
            foreach (var d in Directory.EnumerateDirectories(pk))
            {
                var fam = Path.GetFileName(d);
                if (onlyFamily != null && !fam.Equals(onlyFamily, StringComparison.OrdinalIgnoreCase)) continue;
                var copy = PackageIdentity.RedirectedRoot(localAppData, fam);
                if (Directory.Exists(copy) && Pending(copy).Any()) list.Add((fam, copy));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return list;
    }

    static IEnumerable<string> Pending(string copy) =>
        Directory.EnumerateFiles(copy, "*", SearchOption.AllDirectories).Where(f => !Skip(Path.GetRelativePath(copy, f)));

    /// <summary>Merges one package copy into the real TcAgent folder. inside = this process is redirected by that package:
    /// it sees the real file only after the private one is renamed, and cannot create a real file.</summary>
    public static Result Merge(string real, string copy, string family, DateTime now, bool inside)
    {
        int copied = 0, appended = 0, same = 0, conflicts = 0, left = 0;
        var lines = new List<string>();
        var suffix = ".merged-" + now.ToString("yyyyMMdd");
        foreach (var f in Pending(copy).ToList())
        {
            var rel = Path.GetRelativePath(copy, f);
            var dst = Path.Combine(real, rel);
            try
            {
                if (inside)
                {
                    // the private file hides the real one: move it aside and look again
                    var aside = Rename(f, suffix);
                    if (!File.Exists(dst)) { File.Move(aside, f); left++; continue; }   // only in the package: an outside TcAgent copies it
                    if (SameContent(aside, dst)) same++;
                    else if (IsLines(rel)) appended += AppendMissing(aside, dst, rel, lines);
                    else { conflicts++; lines.Add($"different, the real file is used now: {rel} (the package's version: {Path.GetFileName(aside)})"); }
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                if (!File.Exists(dst))
                {
                    File.Copy(f, dst);
                    File.SetLastWriteTimeUtc(dst, File.GetLastWriteTimeUtc(f));
                    copied++; lines.Add("copied: " + rel);
                }
                else if (SameContent(f, dst)) same++;
                else if (IsLines(rel)) appended += AppendMissing(f, dst, rel, lines);
                else
                {
                    var keep = dst + ".from-" + family;
                    if (!(File.Exists(keep) && SameContent(f, keep))) File.Copy(f, keep, true);
                    conflicts++; lines.Add($"different, kept both: {rel} (the package's version: {Path.GetFileName(keep)})");
                }
                Rename(f, suffix);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                lines.Add($"not merged (next start): {rel} - {ex.Message}");
            }
        }
        return new Result(copy, copied, appended, same, conflicts, left, lines);
    }

    static bool IsLines(string rel) => rel.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase);

    static int AppendMissing(string from, string to, string rel, List<string> lines)
    {
        var have = new HashSet<string>(SharedFile.ReadLines(to));
        var add = SharedFile.ReadLines(from).Where(l => l.Trim().Length > 0 && have.Add(l)).ToList();
        if (add.Count > 0) SharedFile.Append(to, string.Join(Environment.NewLine, add) + Environment.NewLine);
        lines.Add($"lines appended: {rel} (+{add.Count})");
        return add.Count;
    }

    static string Rename(string f, string suffix)
    {
        var to = f + suffix;
        for (int i = 2; File.Exists(to); i++) to = f + suffix + "-" + i;
        File.Move(f, to);
        return to;
    }

    static bool SameContent(string a, string b)
    {
        var fa = new FileInfo(a); var fb = new FileInfo(b);
        if (fa.Length != fb.Length) return false;
        using var sa = new FileStream(a, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var sb = new FileStream(b, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var ba = new byte[65536]; var bb = new byte[65536];
        while (true)
        {
            int na = sa.Read(ba, 0, ba.Length), nb = sb.Read(bb, 0, bb.Length);
            if (na != nb) return false;
            if (na == 0) return true;
            if (!ba.AsSpan(0, na).SequenceEqual(bb.AsSpan(0, nb))) return false;
        }
    }

    /// <summary>At the start of TcAgent: inside a package its own copy, outside every package copy (one process at a time).</summary>
    public static void RunAll(string localAppData, string real)
    {
        if (Environment.GetEnvironmentVariable("TCAGENT_PACKAGE_MERGE") == "0") return;
        var own = PackageIdentity.FamilyName;                    // redirected by this package (null = outside)
        var copies = Copies(localAppData, own);
        if (copies.Count == 0) return;
        Directory.CreateDirectory(Path.Combine(real, "logs"));
        using var gate = TryLock(Path.Combine(real, "package-merge.lock"));
        if (gate == null) return;                                // another TcAgent merges right now
        foreach (var (family, copy) in copies)
        {
            var r = Merge(real, copy, family, DateTime.Now, inside: own != null);
            if (r.Copied + r.LinesAppended + r.Same + r.Conflicts == 0 && r.Lines.Count == 0) continue;   // only files left for outside
            var text = new StringBuilder($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {(own != null ? "inside" : "outside")} the package: merged {copy} into {real}: " +
                                         $"{r.Copied} copied, {r.LinesAppended} lines appended, {r.Same} unchanged, {r.Conflicts} different, " +
                                         $"{r.Left} only in the package (left for a TcAgent outside the package)\n");
            foreach (var l in r.Lines) text.Append("  ").Append(l).Append('\n');
            SharedFile.Append(Path.Combine(real, "logs", "package-merge.log"), text.ToString());
            Log.Info($"Package copy merged: {copy} ({r.Copied} copied, {r.LinesAppended} lines, {r.Conflicts} different) - logs\\package-merge.log");
        }
    }

    static FileStream TryLock(string f)
    {
        try { return new FileStream(f, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose); }
        catch (IOException) { return null; }
    }
}
