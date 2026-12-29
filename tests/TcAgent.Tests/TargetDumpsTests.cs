// tc_callstack: core dumps on a remote target (TcAgent-internal#704)
using System.Buffers.Binary;
using System.Text;
using System.Text.Json.Nodes;
using TcAgent;
using Xunit;

namespace TcAgent.Tests;

public sealed class TargetDumpsTests : IDisposable
{
    readonly string to = Directory.CreateTempSubdirectory("tcagent-target").FullName;
    public void Dispose() => Directory.Delete(to, true);

    /// <summary>A target with files in memory. Paths of another system are refused.</summary>
    sealed class Target : ITargetFiles
    {
        public readonly Dictionary<string, (byte[] Data, DateTime At)> Files = new();
        public int Reads;
        public List<TargetFile> Find(string folder)
        {
            if (folder.StartsWith('/')) throw new TargetFileException("x", false);
            var below = Files.Where(f => f.Key.StartsWith(folder + "\\")).Select(f => (Sub: f.Key[(folder.Length + 1)..].Split('\\'), f.Value)).ToList();
            return below.Count == 0 ? null : below.GroupBy(f => f.Sub[0]).Select(g => new TargetFile(g.Key, g.First().Sub.Length > 1, g.Max(f => f.Value.At), g.First().Value.Data.Length)).ToList();
        }
        public void Read(string file, Stream to) { Reads++; to.Write(Files[file].Data); }
    }

    const string Root = @"C:\TwinCAT\3.1\Boot\Plc\CoreDump";

    static Target With(params (string Name, string Project, int Day)[] dumps)
    {
        var t = new Target();
        foreach (var (name, project, day) in dumps)
        {
            var at = new DateTime(2026, 12, day);
            t.Files[$@"{Root}\{name}\Plc\{name}.core"] = (new byte[2048], at);
            t.Files[$@"{Root}\{name}\Plc\Port_boot.tizip"] = (new byte[10], at);
            t.Files[$@"{Root}\{name}\Plc\other.bin"] = (new byte[10], at);
            t.Files[$@"{Root}\{name}\CurrentConfig\{project}.tpzip"] = (new byte[20], at);
        }
        return t;
    }

    [Fact]
    public void Dumps_of_the_target_are_listed_newest_first()
    {
        var t = With(("Port_851.1", "Machine", 1), ("Port_852.2", "Test", 5), ("Port_851.3", "Machine", 3));
        var list = TargetDumps.List(t, 2, out int total);
        Assert.Equal(3, total);
        Assert.Equal(new[] { "Port_852.2.core", "Port_851.3.core" }, list.Select(d => d.Core));
        var text = TargetDumps.Text("5.1.2.3.1.1", list, total);
        Assert.Contains(@"2026-12-05 00:00:00  port 852  Test  2 KB  C:\TwinCAT\3.1\Boot\Plc\CoreDump\Port_852.2", text);
        Assert.Contains("... 1 more", text);
        Assert.Equal(new[] { 851, 851 }, TargetDumps.List(t, 9, out _, 851).Select(d => d.Port));
        Assert.Contains("no core dumps", TargetDumps.Text("n", TargetDumps.List(new Target(), 9, out total), total));
    }

    [Fact]
    public void Without_a_file_only_a_dump_of_the_same_project_is_taken()
    {
        var dumps = TargetDumps.List(With(("Port_851.1", "Machine", 1), ("Port_852.2", "Test", 5), ("Port_851.3", "Foreign", 9)), 9, out _);
        TargetDump Newest(string name, int port) => CallStacks.NewestOf(dumps, new DumpProject(name, port, null), d => (d.Port, d.Project, d.Written));
        Assert.EndsWith("Port_851.1", Newest("machine", 851).Folder);
        Assert.Null(Newest("Machine", 853));
    }

    [Fact]
    public void A_dump_is_copied_once_with_what_reading_it_needs()
    {
        var t = With(("Port_851.1", "Machine", 1));
        var dump = TargetDumps.At(t, Root + @"\port_851.1\Plc\Port_851.1.core");
        var core = TargetDumps.Copy(t, dump, to);
        Assert.Equal(2048, new FileInfo(core).Length);
        Assert.Equal("Machine", CallStacks.Find(to).Single().Project);
        Assert.Equal(3, Directory.GetFiles(to, "*", SearchOption.AllDirectories).Length);
        TargetDumps.Copy(t, dump, to);
        Assert.Equal(3, t.Reads);
        Assert.Null(TargetDumps.At(t, @"C:\Windows\Port_851.1"));
        Assert.Null(TargetDumps.At(t, Root + @"\..\Port_851.1"));
    }

    [Fact]
    public void An_unreachable_target_is_an_error()
    {
        Assert.Throws<TargetFileException>(() => TargetDumps.List(new Dead(), 9, out _));
    }

    sealed class Dead : ITargetFiles
    {
        public List<TargetFile> Find(string folder) => throw new TargetFileException("x", true);
        public void Read(string file, Stream to) => throw new NotSupportedException();
    }

    [Fact]
    public void An_answer_of_the_file_search_is_read()
    {
        Assert.All(TargetDumps.EntrySizes, s => Assert.True(s >= 324));       // the target refuses less (DeviceInvalidSize)
        Assert.Equal(new byte[] { (byte)'C', (byte)':', 0 }, TargetDumps.PathBytes("C:"));
        var b = new byte[324];
        var at = new DateTime(2026, 12, 30, 0, 3, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), 0x20);
        BinaryPrimitives.WriteInt64LittleEndian(b.AsSpan(24), at.ToFileTime());
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(36), 4711);
        Encoding.Latin1.GetBytes("Port_851.1.core").CopyTo(b, 48);
        Assert.Equal(new TargetFile("Port_851.1.core", false, at, 4711), TargetDumps.Parse(b));
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), 0x10);
        Assert.True(TargetDumps.Parse(b).IsFolder);
        Assert.Null(TargetDumps.Parse(b.AsSpan(0, 40)));
    }

    [Fact]
    public void A_stack_kept_after_the_logout_says_so()
    {
        var answer = (JsonObject)JsonNode.Parse("""{"applications":[{"name":"Plc","loggedIn":false,"coreDump":false,"entries":[{"pou":"MAIN"}]}]}""");
        var t = CallStacks.Text(answer, _ => null);
        Assert.Contains("Plc: not logged in any more", t);
        Assert.Contains("before the logout", t);
    }
}
