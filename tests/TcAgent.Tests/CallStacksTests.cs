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
