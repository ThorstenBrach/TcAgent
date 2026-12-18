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
}
