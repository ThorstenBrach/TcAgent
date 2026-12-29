// tc_callstack: core dump folders and the text of a call stack (TcAgent-internal#397)
using System.IO.Compression;
using System.Text.Json.Nodes;
using TcAgent;
using Xunit;

namespace TcAgent.Tests;

public sealed class CallStacksTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("tcagent-dumps").FullName;
    public void Dispose() => Directory.Delete(root, true);

    static JsonObject J(string json) => JsonNode.Parse(json)!.AsObject();
    static string Text(string app) => CallStacks.Text(J("{\"applications\":[" + app + "]}"), n => n == "PlcProject.POUs.Motor.Start" ? "TIPC^Plc^Plc Project^POUs^Motor^Start" : null);

    string Dump(string name, DateTime written, string compileInfo)
    {
        var plc = Directory.CreateDirectory(Path.Combine(root, name, "Plc")).FullName;
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(root, name, "CurrentConfig")).FullName, "Machine.tpzip"), "");
        using (var z = ZipFile.Open(Path.Combine(plc, "Port_851_boot.tizip"), ZipArchiveMode.Create)) z.CreateEntry(compileInfo);
        var file = Path.Combine(plc, name + ".core");
        File.WriteAllBytes(file, new byte[2048]);
        File.SetLastWriteTime(file, written);
        return file;
    }

    [Fact]
    public void Dumps_newest_first_with_port_project_and_compile_info()
    {
        Dump("Port_851.100", new DateTime(2026, 1, 1, 10, 0, 0), "A.compileinfo");
        var newest = Dump("Port_852.200", new DateTime(2026, 1, 2, 10, 0, 0), "B.compileinfo");
        var dumps = CallStacks.Find(root);
        Assert.Equal(new[] { 852, 851 }, dumps.Select(d => d.Port));
        Assert.Equal((newest, "Machine"), (dumps[0].File, dumps[0].Project));
        Assert.Equal("B.compileinfo", Assert.Single(dumps[0].CompileInfos));
        Assert.Contains("1 more", CallStacks.DumpList(dumps, 1));
    }

    [Fact]
    public void A_dump_with_a_broken_archive_is_still_listed()
    {
        var file = Dump("Port_851.100", DateTime.Now, "A.compileinfo");
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(file)!, "Port_851_act.tizip"), "no zip");
        Assert.Equal("A.compileinfo", Assert.Single(Assert.Single(CallStacks.Find(root)).CompileInfos));
    }

    // header of a dump: version, flags, code ID, data ID - the name was checked with a dump TwinCAT 4026 wrote
    string WithState(string file)
    {
        File.WriteAllBytes(file, Convert.FromHexString("000100D9709F77000000000000000000000000CA284934000000000000000000000000" + "0400000000"));
        return file;
    }

    DumpProject Plc(string name, int port, string compileInfo = null)
    {
        var dir = Directory.CreateDirectory(Path.Combine(root, "sln", name)).FullName;
        if (compileInfo != null) File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(dir, "_CompileInfo")).FullName, compileInfo), "");
        return new DumpProject(name, port, dir);
    }

    [Fact]
    public void The_header_of_a_dump_names_its_compile_info()
    {
        var state = CallStacks.State(WithState(Dump("Port_852.200", DateTime.Now, "x.compileinfo")));
        Assert.Equal("ba2cb134-9f68-0fcd-79c9-772597c68ad5.compileinfo", state.CompileInfo);
        Assert.Equal(new Guid("779f70d9-0000-0000-0000-000000000000"), state.Code);
        var broken = Path.Combine(root, "short.core");
        File.WriteAllBytes(broken, new byte[10]);
        Assert.Null(CallStacks.State(broken));
    }

    [Fact]
    public void A_dump_goes_to_its_own_PLC_project()
    {
        var file = WithState(Dump("Port_852.200", DateTime.Now, "x.compileinfo"));
        var (dump, state) = (Assert.Single(CallStacks.Find(root)), CallStacks.State(file));
        DumpProject a = Plc("PlcProject", 851), b = Plc("TestProject", 852);
        Assert.Equal(b, CallStacks.ProjectOf(dump, state, new[] { a, b }, null));                            // port
        var moved = Plc("Moved", 853, state.CompileInfo);
        Assert.Equal(moved, CallStacks.ProjectOf(dump, state, new[] { a, b, moved }, null));                 // compile info before port
        Assert.Equal(a, CallStacks.ProjectOf(dump, state, new[] { a, b }, "TIPC^PlcProject^PlcProject Project"));
        Assert.Equal(a, CallStacks.ProjectOf(dump, state, new[] { a, b }, "plcproject"));
        var machine = Plc("Machine", 854);
        Assert.Equal(machine, CallStacks.ProjectOf(dump, null, new[] { a, machine }, null));                 // name saved with the dump
        Assert.Contains("port 852", Assert.Throws<Exception>(() => CallStacks.ProjectOf(dump, state, new[] { a }, null)).Message);
        Assert.Contains("PlcProject (port 851)", Assert.Throws<Exception>(() => CallStacks.ProjectOf(dump, state, new[] { a }, "Other")).Message);
    }

    [Fact]
    public void A_dump_of_another_compile_state_is_explained()
    {
        var file = WithState(Dump("Port_852.200", DateTime.Now, "BA2CB134-9F68-0FCD-79C9-772597C68AD5.compileinfo"));
        var t = CallStacks.NotLoaded(Assert.Single(CallStacks.Find(root)), CallStacks.State(file), Plc("TestProject", 852), "compiled");
        Assert.Contains("TestProject (port 852)", t);
        Assert.Contains("compiled in another state", t);
        Assert.Contains("it is not in", t);
        Assert.Contains("a copy is in the .tizip", t);
    }

    // layout as in a dump TwinCAT 4026 wrote: header (35), number of sections, table of contents, sections
    static byte[] DumpWithCalls(params (ushort Area, int Offset)[] calls)
    {
        var m = new MemoryStream();
        using var w = new BinaryWriter(m);
        w.Write(Convert.FromHexString("000100D9709F77000000000000000000000000CA284934000000000000000000000000"));
        w.Write(2);
        foreach (var (kind, offset, size) in new[] { (3u, 65u, 0u), (1u, 65u, (uint)calls.Length * 20) }) { w.Write((byte)0); w.Write(kind); w.Write(offset); w.Write(size); }
        foreach (var (area, offset) in calls) { w.Write(area); w.Write(offset); w.Write((ushort)0); w.Write(1234); w.Write(18446683060561963888ul); }
        return m.ToArray();
    }

    [Fact]
    public void The_calls_of_a_dump_are_read_from_the_file()
    {
        var file = Path.Combine(root, "Port_852.1.core");
        var bytes = DumpWithCalls((0, 117684915), (3, -5));
        File.WriteAllBytes(file, bytes);
        Assert.Equal(new[] { "0:117684915", "3:-5" }, CallStacks.Frames(file));
        File.WriteAllBytes(file, bytes[..^25]);                          // cut off in the middle
        Assert.Empty(CallStacks.Frames(file).Skip(1));
        File.WriteAllBytes(file, bytes[..20]);
        Assert.Empty(CallStacks.Frames(file));
    }

    [Fact]
    public void The_compile_info_comes_from_the_project_or_from_the_archive()
    {
        var file = WithState(Dump("Port_852.200", DateTime.Now, "BA2CB134-9F68-0FCD-79C9-772597C68AD5.compileinfo"));
        var (dump, state) = (Assert.Single(CallStacks.Find(root)), CallStacks.State(file));
        Assert.EndsWith("Port_851_boot.tizip", CallStacks.CompileInfoOf(dump, state, Plc("TestProject", 852)).Archive);
        Assert.EndsWith(state.CompileInfo, CallStacks.CompileInfoOf(dump, state, Plc("Other", 852, state.CompileInfo)).File);
        Assert.Equal((null, null), CallStacks.CompileInfoOf(dump, state with { CompileInfo = "x.compileinfo" }, Plc("Third", 852)));
    }

    [Fact]
    public void A_stack_from_the_file_says_what_is_missing()
    {
        Dump("Port_852.200", DateTime.Now, "x.compileinfo");
        var t = CallStacks.FromFile(Assert.Single(CallStacks.Find(root)), Plc("TestProject", 852), "compiled",
                                    J("{\"entries\":[{\"pou\":\"MOTOR.START\",\"address\":\"0:1\"},{\"address\":\"0:2\"}]}"), _ => null);
        Assert.Contains("compiled in another state", t);
        Assert.Contains("1. MOTOR.START", t);
        Assert.Contains("2. (unknown, address 0:2)", t);
        Assert.Contains("can differ from the version that ran", t);
    }

    [Fact]
    public void Exception_with_line_code_and_instance()
    {
        var t = Text("""
            {"name":"Plc","loggedIn":true,"exception":true,"coreDump":false,"state":"stop","operatingState":"program_loaded, exception",
             "entries":[{"pou":"MOTOR.START","object":"PlcProject.POUs.Motor.Start","part":"implementation","line":12,"text":"p^ := 1;","instance":"MAIN.motor"},
                        {"pou":"MEMCPY","address":"3:120"},
                        {"pou":"CHAIN","object":"PlcProject.POUs.Chain","part":"implementation","positionText":"Step Init"}]}
            """);
        Assert.Contains("Plc: EXCEPTION", t);
        Assert.Contains("1. TIPC^Plc^Plc Project^POUs^Motor^Start  [implementation line 12]\n       p^ := 1;\n       instance: MAIN.motor", t);
        Assert.Contains("2. MEMCPY  (no source", t);
        Assert.Contains("3. PlcProject.POUs.Chain  [Step Init]", t);
    }

    [Fact]
    public void Not_logged_in_is_not_reported_as_running()
    {
        var t = Text("""{"name":"Plc","loggedIn":false,"exception":false,"coreDump":false,"state":"none","entries":[]}""");
        Assert.Equal("Plc: not logged in\n", t);
        Assert.False(CallStacks.HasStack(J("""{"applications":[{"entries":[]}]}""")));
    }

    [Fact]
    public void A_loaded_dump_is_named_as_such() =>
        Assert.Contains("core dump loaded", Text("""{"name":"Plc","loggedIn":false,"coreDump":true,"entries":[{"pou":"MAIN"}]}"""));

    [Fact]
    public void An_unreadable_stack_says_why() =>
        Assert.Contains("not readable: broken", Text("""{"name":"Plc","loggedIn":true,"exception":true,"error":"broken","entries":[]}"""));
}
