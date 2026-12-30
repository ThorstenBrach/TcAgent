// Core dumps of a PLC on another target (TcAgent-internal#704): TwinCAT keeps them on the target, in Boot\Plc\CoreDump. They are
// listed and copied over ADS with the file services of the TwinCAT system service (port 10000), the way AdsTool of Beckhoff
// does it (https://github.com/Beckhoff/ADS, "file find" and "file read"). Only find and read: nothing changes on the target.
//
// SPDX-License-Identifier: MIT
using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;

namespace TcAgent;

/// <summary>An entry of a folder on a target.</summary>
public sealed record TargetFile(string Name, bool IsFolder, DateTime Written, long Size);

/// <summary>A file service of the target answered with an error. Unreachable: the target did not answer at all.</summary>
public sealed class TargetFileException(string message, bool unreachable) : Exception(message) { public bool Unreachable => unreachable; }

/// <summary>The files of a target: Find lists a folder (null: it does not exist), Read copies a file.</summary>
public interface ITargetFiles
{
    List<TargetFile> Find(string folder);
    void Read(string file, Stream to);
}

/// <summary>A dump on a target. Folder: its folder below CoreDump; Core: name of the .core file (null: none in it).</summary>
public sealed record TargetDump(string Folder, int Port, DateTime Written, long Size, string Project, string Core);

public static class TargetDumps
{
    /// <summary>CoreDump folders of a runtime: 3.1 up to 4024, 4026, TwinCAT/BSD, Linux.</summary>
    static readonly string[] Roots =
    {
        @"C:\TwinCAT\3.1\Boot\Plc\CoreDump", @"C:\ProgramData\Beckhoff\TwinCAT\3.1\Boot\Plc\CoreDump",
        "/usr/local/etc/TwinCAT/3.1/Boot/Plc/CoreDump", "/etc/TwinCAT/3.1/Boot/Plc/CoreDump"
    };

    static readonly Regex PortName = new(@"^Port_(\d+)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    static string Join(string folder, string name) => folder + (folder.StartsWith('/') ? "/" : "\\") + name;

    /// <summary>The dumps of a target, newest first; the details of the newest max only, because every entry is a request over the network.
    /// port: only dumps of this PLC port (0: all).</summary>
    public static List<TargetDump> List(ITargetFiles files, int max, out int total, int port = 0)
    {
        var folders = new List<(string Path, TargetFile Entry)>();
        TargetFileException failed = null;
        bool read = false;
        foreach (var root in Roots)
        {
            List<TargetFile> entries;
            try { entries = files.Find(root); read = true; }
            // the path form of another operating system can be refused instead of "not found"; an unreachable target ends it at once
            catch (TargetFileException e) when (!e.Unreachable) { failed ??= e; continue; }
            if (entries != null)
                folders.AddRange(entries.Where(e => e.IsFolder && PortName.Match(e.Name) is { Success: true } m && (port == 0 || m.Groups[1].Value == port.ToString())).Select(e => (Join(root, e.Name), e)));
        }
        if (!read && failed != null) throw failed;
        total = folders.Count;
        return folders.OrderByDescending(f => f.Entry.Written).Take(max).Select(f => Details(files, f.Path, f.Entry)).OrderByDescending(d => d.Written).ToList();
    }

    static TargetDump Details(ITargetFiles files, string folder, TargetFile entry)
    {
        var core = files.Find(Join(folder, "Plc"))?.FirstOrDefault(e => Ends(e, ".core"));
        var project = files.Find(Join(folder, "CurrentConfig"))?.Where(e => Ends(e, ".tpzip")).Select(e => Path.GetFileNameWithoutExtension(e.Name)) ?? [];
        return new TargetDump(folder, int.TryParse(PortName.Match(entry.Name).Groups[1].Value, out int port) ? port : 0, core?.Written ?? entry.Written, core?.Size ?? 0, string.Join(", ", project), core?.Name);
    }

    /// <summary>The dump of a path as List shows it - its folder, or a file in it. null: not a dump of the target.</summary>
    public static TargetDump At(ITargetFiles files, string path)
    {
        foreach (var root in Roots.Where(r => path.StartsWith(Join(r, ""), StringComparison.OrdinalIgnoreCase)))
        {
            var name = path[(root.Length + 1)..].Split('\\', '/')[0];
            if (PortName.IsMatch(name) && files.Find(root)?.FirstOrDefault(e => e.IsFolder && e.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } entry)
                return Details(files, Join(root, entry.Name), entry);
        }
        return null;
    }

    static bool Ends(TargetFile e, string extension) => !e.IsFolder && e.Name.EndsWith(extension, StringComparison.OrdinalIgnoreCase);

    /// <summary>Copies what reading a dump needs - the .core file, the .tizip with the compile info, the .tpzip with the project - and returns
    /// the local .core file. A file that is already there in the same size is not copied again.</summary>
    public static string Copy(ITargetFiles files, TargetDump dump, string to)
    {
        if (dump.Core == null) throw new Exception("no .core file in " + dump.Folder + " on the target");
        var local = Path.Combine(to, Safe(dump.Folder.Split('\\', '/')[^1]));
        foreach (var (sub, extensions) in new[] { ("Plc", new[] { ".core", ".tizip" }), ("CurrentConfig", new[] { ".tpzip" }) })
            foreach (var e in files.Find(Join(dump.Folder, sub)) ?? [])
            {
                if (!extensions.Any(x => Ends(e, x))) continue;
                var target = Path.Combine(Directory.CreateDirectory(Path.Combine(local, sub)).FullName, Safe(e.Name));
                if (File.Exists(target) && new FileInfo(target).Length == e.Size) continue;
                // not more than the target announced (a file still being written may have grown a little)
                using (var s = File.Create(target + ".part")) files.Read(Join(Join(dump.Folder, sub), e.Name), new LimitedWriteStream(s, Math.Max(0, e.Size) + 64L * 1024 * 1024, e.Name));
                File.Move(target + ".part", target, true);
                File.SetLastWriteTime(target, e.Written);
            }
        return Path.Combine(local, "Plc", Safe(dump.Core));
    }

    /// <summary>Names come from another device: only a plain file name is used.</summary>
    static string Safe(string name) =>
        name.Length > 0 && name.Trim('.', ' ').Length > 0 && name.IndexOfAny(['\\', '/', ':', '*', '?', '"', '<', '>', '|', '\0']) < 0
            ? name : throw new Exception("unexpected file name on the target: " + name);

    public static string Text(string net, IReadOnlyList<TargetDump> dumps, int total)
    {
        if (total == 0) return $"Target {net}: no core dumps.\n";
        var o = new StringBuilder($"Target {net}: {total} core dump(s), newest first:\n");
        foreach (var d in dumps)
            o.Append($"  {d.Written:yyyy-MM-dd HH:mm:ss}  port {d.Port}  {(d.Project.Length == 0 ? "" : d.Project + "  ")}{(d.Core == null ? "(no .core file)" : d.Size / 1024 + " KB")}  {d.Folder}\n");
        if (total > dumps.Count) o.Append($"  ... {total - dumps.Count} more (max)\n");
        return o.ToString();
    }

    const int EntryName = 48;

    /// <summary>Sizes of the read buffer for the search. The target refuses one that is smaller than its structure (DeviceInvalidSize): 324 bytes
    /// with 4-byte alignment (ST_AmsFindFileSystemEntry of Tc2_Utilities), 328 leaves room; the last one is for a target that wants more.</summary>
    public static readonly int[] EntrySizes = { 328, 1024 };

    /// <summary>A path for the file services: with a zero at the end.</summary>
    public static byte[] PathBytes(string path) => Encoding.Latin1.GetBytes(path + "\0");

    /// <summary>An answer of the search: handle (4), then a WIN32_FIND_DATA - attributes (4), times created, accessed, written (8 each),
    /// size high and low (4 each), reserved (8), name (260).</summary>
    public static TargetFile Parse(ReadOnlySpan<byte> b)
    {
        if (b.Length <= EntryName) return null;
        var name = b[EntryName..Math.Min(b.Length, EntryName + 260)];
        if (name.IndexOf((byte)0) is >= 0 and var end) name = name[..end];
        long time = BinaryPrimitives.ReadInt64LittleEndian(b[24..]);
        DateTime written = default;
        try { if (time > 0) written = DateTime.FromFileTime(time); } catch (ArgumentOutOfRangeException) { }
        return new TargetFile(Encoding.Latin1.GetString(name), (BinaryPrimitives.ReadUInt32LittleEndian(b[4..]) & 0x10) != 0, written,
                              ((long)BinaryPrimitives.ReadUInt32LittleEndian(b[32..]) << 32) | BinaryPrimitives.ReadUInt32LittleEndian(b[36..]));
    }
}
