using TcAgent;
using Xunit;

public class TreePathsTests
{
    [Fact]
    public void Root_is_named_and_project_node_collapsed()
    {
        Assert.Equal("PLC › Machine › POUs › Conveyor › ConveyorFB", TreePaths.Readable("TIPC^Machine^Machine Project^POUs^Conveyor^ConveyorFB"));
        var segs = TreePaths.Split("TIPC^Machine^Machine Project^POUs");
        Assert.Equal(new[] { "PLC", "Machine", "POUs" }, segs.Select(s => s.Text));
        Assert.Equal("TIPC^Machine^Machine Project", segs[1].Raw);           // reveal goes to the project node
        Assert.Equal("TIPC^Machine^Machine Project^POUs", segs[2].Raw);
    }

    [Fact]
    public void Other_roots_and_unknown_roots()
    {
        Assert.Equal("I/O › Devices › Device 1 (EtherCAT) › Term 2 (EL1008)", TreePaths.Readable("TIID^Device 1 (EtherCAT)^Term 2 (EL1008)"));
        Assert.Equal("TIXY › A", TreePaths.Readable("TIXY^A"));
        Assert.Equal("not a path", TreePaths.Readable("not a path"));
        Assert.Equal("TIPC", TreePaths.Readable("TIPC"));
    }

    [Fact]
    public void Instance_node_is_not_collapsed()
    {
        Assert.Equal("PLC › MyPlc › MyPlc Instance › PlcTask Inputs › MAIN.bIn",
                     TreePaths.Readable("TIPC^MyPlc^MyPlc Instance^PlcTask Inputs^MAIN.bIn"));
    }

    [Theory]
    [InlineData("TIPC^…^POUs^TestITF^Speed^Get", "TIPC^P^P Project^TestITF^Speed^Get")]     // guessed folder POUs
    [InlineData("TIPC^...^Speed", "TIPC^P^P Project^TestITF^Speed")]
    [InlineData("TIPC^P^…^FB_A", "TIPC^P^P Project^POUs^Sub^FB_A")]
    [InlineData("TIPC^…^FB_A", null)]                                                       // in both PLC projects
    [InlineData("TIPC^…^FB_Gone^Get", null)]                                                // not the Get of another object
    [InlineData("TIPC^…^POUs", null)]
    [InlineData("TIPC^…", null)]
    public void A_path_shortened_by_the_agent_is_looked_up(string raw, string expected)
    {
        var known = new[] { "TIPC^P", "TIPC^P^P Project", "TIPC^P^P Project^POUs", "TIPC^P^P Project^POUs^Sub^FB_A", "TIPC^P^P Project^TestITF",
            "TIPC^P^P Project^TestITF^Speed", "TIPC^P^P Project^TestITF^Speed^Get", "TIPC^Q^Q Project^POUs", "TIPC^Q^Q Project^POUs^FB_A" };
        Assert.True(TreePaths.IsAbbreviated(raw));
        Assert.False(TreePaths.IsAbbreviated(known[3]));
        var hits = TreePaths.Complete(raw, known);
        Assert.Equal(expected, hits.Count == 1 ? hits[0] : null);
    }

    [Fact]
    public void Long_paths_are_shortened_in_the_middle()
    {
        var raw = "TIPC^M^M Project^POUs^Stations^Station1^Conveyor^ConveyorFB";
        Assert.Equal("PLC › M › … › Conveyor › ConveyorFB", TreePaths.Readable(raw, 5));
        var shown = TreePaths.Shorten(TreePaths.Split(raw), 5, out var hidden);
        Assert.Equal(new[] { "POUs", "Stations", "Station1" }, hidden.Select(h => h.Text));
        Assert.Null(shown[2].Raw);
        Assert.Equal("PLC › M › POUs › ConveyorFB", TreePaths.Readable("TIPC^M^M Project^POUs^ConveyorFB", 5));
    }

    [Fact]
    public void Paths_in_a_confirmation_text()
    {
        var text = "Delete these 2 objects from the project (one backup each):\n- TIPC^PlcProject^PlcProject Project^FB_Blinker\r\n- TIPC^PlcProject^PlcProject Project^Old Stuff^FB_CoPilot\nBackups in: D:\\x";
        var hits = TreePaths.Find(text);
        Assert.Equal(2, hits.Count);
        Assert.Equal("TIPC^PlcProject^PlcProject Project^Old Stuff^FB_CoPilot", text.Substring(hits[1].Index, hits[1].Length));
        Assert.Contains("- PLC › PlcProject › Old Stuff › FB_CoPilot\n", TreePaths.ReplaceAll(text));
    }

    [Fact]
    public void Paths_inside_sentences_and_arguments()
    {
        Assert.Equal("Delete FB_A from PLC › P › POUs.", TreePaths.ReplaceAll("Delete FB_A from TIPC^P^P Project^POUs."));
        Assert.Equal("path=PLC › P › POUs › FB_A, part=implementation", TreePaths.ReplaceAll("path=TIPC^P^P Project^POUs^FB_A, part=implementation"));
        Assert.Equal("Tree item not found: PLC › P › My Folder › FB_X (check the name)",
                     TreePaths.ReplaceAll("Tree item not found: TIPC^P^P Project^My Folder^FB_X (check the name)"));
        Assert.Equal("(see PLC › P › FB_X)", TreePaths.ReplaceAll("(see TIPC^P^FB_X)"));
        Assert.Equal("a ^ b and x^2", TreePaths.ReplaceAll("a ^ b and x^2"));
    }

    [Fact]
    public void Project_node_inside_a_sentence()
    {
        Assert.Equal("Delete FB_A from PLC › P in the project.", TreePaths.ReplaceAll("Delete FB_A from TIPC^P^P Project in the project."));
        Assert.Equal("Delete PLC › P › FB_A from the project.", TreePaths.ReplaceAll("Delete TIPC^P^P Project^FB_A from the project."));
    }

    [Fact]
    public void Io_paths_inside_a_sentence()
    {
        Assert.Equal("Added I/O › Devices › Device 1 (EtherCAT) › Term 2 (EL6001) with 2 channels.",
                     TreePaths.ReplaceAll("Added TIID^Device 1 (EtherCAT)^Term 2 (EL6001) with 2 channels."));
        Assert.Equal("Box I/O › Devices › Device 1 (EtherCAT) is online.", TreePaths.ReplaceAll("Box TIID^Device 1 (EtherCAT) is online."));
        Assert.Equal("Term 2 (EL6001) under I/O › Devices › Device 1 (EtherCAT)", TreePaths.ReplaceAll("Term 2 (EL6001) under TIID^Device 1 (EtherCAT)"));
    }

    [Fact]
    public void Raw_setting()
    {
        Assert.True(TreePaths.WantsRaw(" Raw "));
        Assert.False(TreePaths.WantsRaw(null));
        Assert.False(TreePaths.WantsRaw("readable"));
    }

    [Theory]
    [InlineData("TIRT^PlcTask", "SYSTEM › Tasks › PlcTask")]
    [InlineData("TIRC^TcCOM Objects^Object1", "SYSTEM › TcCOM Objects › Object1")]
    [InlineData("TINC^NC-Task 1 SAF^Axes^Axis 1^Enc", "Motion › NC-Task 1 SAF › Axes › Axis 1 › Enc")]
    public void System_and_motion_paths_start_with_their_root(string raw, string readable) => Assert.Equal(readable, TreePaths.Readable(raw));

    [Theory]
    [InlineData("TINC^NC-Task 1 SAF^Axes^Axis 1^Enc", "MOTION", "NC-Task 1 SAF", "Axes", "Axis 1", "Enc")]
    [InlineData("TINC^NC-Task 1 SAF^Axes^Axis 1^Drive", "MOTION", "NC-Task 1 SAF", "Axes", "Axis 1", "Drive")]
    [InlineData("TINC^NC-Task 1 SAF^Axes^Axis 1^Ctrl", "MOTION", "NC-Task 1 SAF", "Axes", "Axis 1", "Ctrl")]
    [InlineData("TIRC^TcCOM Objects^Object1", "SYSTEM", "TcCOM Objects", "Object1")]
    public void Explorer_names_of_axis_parts_and_TcCOM_objects(string raw, params string[] names) =>
        Assert.Equal(raw, TreePaths.FromExplorer(new[] { "Solution 'Example'", "Example" }.Concat(names).ToList()));

    [Fact]
    public void Relative_path_counts_from_the_terminal_on()
    {
        // path -> type and children in tree order: a coupler with a terminal, and a fieldbus device with modules below "API"
        var tree = new Dictionary<string, (int Type, string[] Children)>
        {
            ["TIID^Dev"] = (2, new[] { "Image", "Coupler", "Box" }),
            ["TIID^Dev^Coupler"] = (5, new[] { "InfoData", "Term" }),
            ["TIID^Dev^Coupler^InfoData"] = (8, new[] { "State" }),
            ["TIID^Dev^Coupler^InfoData^State"] = (7, new string[0]),
            ["TIID^Dev^Coupler^Term"] = (5, new[] { "COM Inputs", "COM Outputs", "WcState" }),
            ["TIID^Dev^Coupler^Term^COM Outputs"] = (8, new[] { "Ctrl", "Data Out 0" }),
            ["TIID^Dev^Coupler^Term^COM Outputs^Ctrl"] = (7, new[] { "Bit a", "Bit b", "Bit c" }),
            ["TIID^Dev^Coupler^Term^COM Outputs^Ctrl^Bit c"] = (7, new string[0]),
            ["TIID^Dev^Box"] = (5, new[] { "Inputs", "Outputs", "API" }),
            ["TIID^Dev^Box^API"] = (0, new[] { "Term 1", "Term 2" }),
            ["TIID^Dev^Box^API^Term 2"] = (6, new[] { "Inputs" }),
            ["TIID^Dev^Box^API^Term 2^Inputs"] = (8, new[] { "Inputs[0]", "Inputs[1]" }),
            ["TIID^Dev^Box^API^Term 2^Inputs^Inputs[1]"] = (7, new string[0]),
        };
        string Rel(string p) => TreePaths.Relative(p, x => tree.TryGetValue(x, out var n) ? n.Type : (int?)null, x => tree[x].Children);
        Assert.Equal("{1}^{0}^{2}", Rel("TIID^Dev^Coupler^Term^COM Outputs^Ctrl^Bit c"));
        Assert.Equal("{1}", Rel("TIID^Dev^Coupler^Term^COM Outputs"));
        Assert.Equal("{0}^{0}", Rel("TIID^Dev^Coupler^InfoData^State"));
        Assert.Equal("{2}^{1}^{0}^{1}", Rel("TIID^Dev^Box^API^Term 2^Inputs^Inputs[1]"));
        Assert.Null(Rel("TIID^Dev^Coupler^Term"));                  // the terminal itself
        Assert.Null(Rel("TIID^Dev"));
        Assert.Null(Rel("TIID^Dev^Coupler^Term^No such node"));
        Assert.Null(Rel("TIPC^PlcProject^PlcProject Project^MAIN"));
        Assert.Null(Rel(null));
    }

    [Fact]
    public void Path_from_the_Solution_Explorer_names()
    {
        var sol = "Solution 'Demo' (1 project)";
        Assert.Equal("TIPC^PlcProject^PlcProject Project^POUs^FB_Blinker^Reset",
                     TreePaths.FromExplorer(new[] { sol, "Demo", "PLC", "PlcProject", "PlcProject", "POUs", "FB_Blinker (FB)", "Reset" }));
        Assert.Equal("TIPC^PlcProject^PlcProject Project^GVLs^GVL_Main",
                     TreePaths.FromExplorer(new[] { sol, "Demo", "PLC", "PlcProject", "PlcProject", "GVLs", "GVL_Main.TcGVL" }));
        Assert.Equal("TIPC^PlcProject", TreePaths.FromExplorer(new[] { sol, "Demo", "PLC", "PlcProject" }));
        Assert.Equal("TIPC^PlcProject^PlcProject Instance", TreePaths.FromExplorer(new[] { sol, "Demo", "PLC", "PlcProject", "PlcProject Instance" }));
        Assert.Equal("TIID^Device 1 (EtherCAT)^Term 2 (EL6001)",
                     TreePaths.FromExplorer(new[] { sol, "Demo", "I/O", "Devices", "Device 1 (EtherCAT)", "Term 2 (EL6001)" }));
        Assert.Equal("TINC^NC-Task 1 SAF^Axes^Axis 1", TreePaths.FromExplorer(new[] { sol, "Demo", "MOTION", "NC-Task 1 SAF", "Axes", "Axis 1" }));
        Assert.Null(TreePaths.FromExplorer(new[] { sol, "Demo", "PLC" }));
        Assert.Null(TreePaths.FromExplorer(new[] { sol, "Demo", "SYSTEM", "Tasks" }));
        Assert.Null(TreePaths.FromExplorer(new[] { sol, "Demo", "SYSTEM", "License" }));
        Assert.Equal("TIRT^PlcTask", TreePaths.FromExplorer(new[] { sol, "Demo", "SYSTEM", "Tasks", "PlcTask" }));
        Assert.Equal("TIRC^TcCOM Objects^Object1 (Module)", TreePaths.FromExplorer(new[] { sol, "Demo", "SYSTEM", "TcCOM Objects", "Object1 (Module)" }));
        Assert.Equal("TICC^Driver1", TreePaths.FromExplorer(new[] { sol, "Demo", "C++", "Driver1" }));
    }
}

public class FilePathsTests
{
    [Theory]
    [InlineData(@"C:\Temp\mapping.xml", @"C:\Temp")]
    [InlineData(@"C:\Temp\new\sub\mapping.xml", @"C:\Temp")]
    [InlineData(@"C:\other\mapping.xml", @"C:\")]
    [InlineData(@"\\server\share\a\b.txt", @"\\server\share")]
    [InlineData(@"X:\a\b.txt", null)]
    [InlineData(@"C:\", null)]
    [InlineData("", null)]
    public void The_nearest_existing_folder_of_a_missing_file(string path, string expected) =>
        Assert.Equal(expected, FilePaths.NearestFolder(path, d => d is @"C:\" or @"C:\Temp" or @"\\server\share"));

    static string[] Paths(string text, params string[] existing) =>
        FilePaths.Find(text, existing.Length == 0 ? null : p => existing.Contains(p, StringComparer.OrdinalIgnoreCase)).Select(h => text.Substring(h.Index, h.Length)).ToArray();

    [Fact]
    public void Quoted_path_with_spaces_and_a_command_after_it()
    {
        Assert.Equal(new[] { @"C:\Users\me\AppData\Local\TcAgent\app\0.62.12\TcAgent.exe" },
                     Paths(@"PowerShell in & ""C:\Users\me\AppData\Local\TcAgent\app\0.62.12\TcAgent.exe"" stats | Select-Object -Last 6"));
    }

    [Fact]
    public void Spaces_inside_a_path_need_the_file_to_exist()
    {
        var text = @"Installed to C:\Program Files (x86)\Beckhoff\TcXaeShell\Common7 for all users.";
        Assert.Equal(new[] { @"C:\Program Files (x86)\Beckhoff\TcXaeShell\Common7" }, Paths(text, @"C:\Program Files (x86)\Beckhoff\TcXaeShell\Common7"));
        Assert.Equal(new[] { @"C:\Program" }, Paths(text));                       // unknown: up to the first space
    }

    [Fact]
    public void Sentence_punctuation_env_vars_and_unc()
    {
        Assert.Equal(new[] { @"D:\Projects\Demo\Demo.sln" }, Paths(@"Open D:\Projects\Demo\Demo.sln."));
        Assert.Equal(new[] { @"%LOCALAPPDATA%\TcAgent\bridge\bridge.log" }, Paths(@"(see %LOCALAPPDATA%\TcAgent\bridge\bridge.log)"));
        Assert.Equal(new[] { @"\\server\share\file.txt" }, Paths(@"copy \\server\share\file.txt, then"));
        Assert.Empty(Paths(@"https://example.com/a\b and TIPC^Plc^Plc Project^POUs and plain text"));
    }

    [Fact]
    public void Paths_with_forward_slashes()
    {
        Assert.Equal(new[] { "D:/Projects/Demo/st/MAIN.st" }, Paths("- `D:/Projects/Demo/st/MAIN.st` (with slashes)"));
        Assert.Equal(new[] { @"D:/Projects\Demo/MAIN.st", "%TEMP%/a.log" }, Paths(@"see D:/Projects\Demo/MAIN.st, and %TEMP%/a.log."));
        Assert.Equal(new[] { "C:/Program Files/Demo/a.txt" }, Paths("in C:/Program Files/Demo/a.txt now", "C:/Program Files/Demo/a.txt"));
        Assert.Empty(Paths("https://example.com/a/b file:///C:/x/y //server/share/a x://host/a and I/O or 1:/2"));
        Assert.Equal("C:/Temp".Replace('/', '\\'), FilePaths.NearestFolder("C:/Temp/new/a.xml", d => d == @"C:\Temp"));
    }

    [Fact]
    public void Programs_and_scripts_are_never_opened()
    {
        Assert.True(FilePaths.IsRunnable("C:/x.y/TcAgent.exe"));
        Assert.False(FilePaths.IsRunnable("C:/x.exe/folder"));
        Assert.True(FilePaths.IsRunnable(@"C:\x\TcAgent.exe"));
        Assert.True(FilePaths.IsRunnable(@"C:\x\setup.PS1"));
        Assert.False(FilePaths.IsRunnable(@"C:\x\bridge.log"));
        Assert.False(FilePaths.IsRunnable(@"C:\x.y\folder"));
    }
}

