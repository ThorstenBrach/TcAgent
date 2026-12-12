// Unit tests: tc_import kind=plcopen existing=replace places the objects like the ones they replace and finds the copies
// TwinCAT made instead of replacing (TcAgent-internal#2).
// SPDX-License-Identifier: MIT
using System.Xml.Linq;
using TcAgent;
using Xunit;

public class PlcOpenReplaceTests
{
    const string Plc = "TIPC^Plc^Plc Project";

    static XDocument Export(string structure) => XDocument.Parse(
        "<project xmlns=\"http://www.plcopen.org/xml/tc6_0200\"><types><dataTypes><dataType name=\"ST_Data\"/></dataTypes>" +
        "<pous><pou name=\"FB_Axis\" pouType=\"functionBlock\"><addData><data name=\"http://www.3s-software.com/plcopenxml/method\">" +
        "<Method name=\"Move\"/></data></addData></pou><pou name=\"MAIN\" pouType=\"program\"/></pous></types>" +
        "<instances><configurations/></instances><addData>" +
        "<data name=\"http://www.3s-software.com/plcopenxml/globalvars\"><globalVars name=\"GVL_Io\"/></data>" +
        "<data name=\"http://www.3s-software.com/plcopenxml/projectstructure\"><ProjectStructure>" + structure + "</ProjectStructure></data>" +
        "</addData></project>");

    static readonly (string, string)[] Index =
    {
        ("POUs", Plc + "^POUs"), ("Axis", Plc + "^POUs^Axis"), ("FB_Axis", Plc + "^POUs^Axis^FB_Axis"), ("Move", Plc + "^POUs^Axis^FB_Axis^Move"),
        ("MAIN", Plc + "^MAIN"), ("DUTs", Plc + "^DUTs"), ("ST_Data", Plc + "^DUTs^ST_Data"),
    };

    static bool IsFolder(string path) => path.EndsWith("^POUs") || path.EndsWith("^Axis") || path.EndsWith("^DUTs");

    [Fact]
    public void TheNamesOfTheTopLevelObjectsAreFound() =>
        Assert.Equal(new[] { "ST_Data", "FB_Axis", "MAIN", "GVL_Io" }, PlcOpenReplace.ObjectNames(Export("")));

    [Fact]
    public void ExistingObjectsGiveTheirFolders()
    {
        var f = PlcOpenReplace.ExistingFolders(new[] { "FB_Axis", "MAIN", "ST_Data", "GVL_Io", "Move" }, Index, Plc, IsFolder);
        Assert.Equal(new[] { "POUs", "Axis" }, f["FB_Axis"]);
        Assert.Empty(f["MAIN"]);
        Assert.Equal(new[] { "DUTs" }, f["ST_Data"]);
        Assert.False(f.ContainsKey("GVL_Io"));    // new object: TwinCAT places it as the XML says
        Assert.False(f.ContainsKey("Move"));      // a method of an FB, not an object in a folder
    }

    [Fact]
    public void ANameThatExistsTwiceIsLeftAlone()
    {
        var index = Index.Append(("MAIN", "TIPC^Plc^Plc Project^Old^MAIN")).ToList();
        Assert.False(PlcOpenReplace.ExistingFolders(new[] { "MAIN" }, index, Plc, p => true).ContainsKey("MAIN"));
    }

    [Fact]
    public void ObjectsInTheRootMoveIntoTheFoldersOfTheObjectsTheyReplace()
    {
        var doc = Export("<Object Name=\"FB_Axis\" ObjectId=\"1\"/><Object Name=\"MAIN\" ObjectId=\"2\"/><Folder Name=\"Old\"><Object Name=\"ST_Data\" ObjectId=\"3\"/></Folder>");
        var folders = PlcOpenReplace.ExistingFolders(PlcOpenReplace.ObjectNames(doc), Index, Plc, IsFolder);
        var (moved, has) = PlcOpenReplace.PlaceLikeExisting(doc, folders);
        Assert.True(has);
        Assert.Equal(new[] { "FB_Axis", "ST_Data" }, moved);
        var ps = doc.Descendants().Single(e => e.Name.LocalName == "ProjectStructure");
        string Where(string name) => string.Join("/", ps.Descendants().Single(e => (string)e.Attribute("Name") == name && e.Name.LocalName == "Object")
                                                         .Ancestors().TakeWhile(a => a.Name.LocalName != "ProjectStructure").Select(a => (string)a.Attribute("Name")).Reverse());
        Assert.Equal("POUs/Axis", Where("FB_Axis"));
        Assert.Equal("", Where("MAIN"));
        Assert.Equal("DUTs", Where("ST_Data"));
        Assert.DoesNotContain(ps.Descendants(), e => (string)e.Attribute("Name") == "Old");   // emptied folder dropped
    }

    [Fact]
    public void WithoutProjectStructureNothingMoves()
    {
        var doc = XDocument.Parse("<project><types><pous><pou name=\"FB_Axis\"/></pous></types></project>");
        var (moved, has) = PlcOpenReplace.PlaceLikeExisting(doc, new Dictionary<string, List<string>> { ["FB_Axis"] = new() { "POUs" } });
        Assert.False(has);
        Assert.Empty(moved);
    }

    [Fact]
    public void CopiesAreNewObjectsWithANumberSuffix()
    {
        var after = Index.Append(("FB_Axis_1", Plc + "^FB_Axis_1")).Append(("FB_Axis_Helper", Plc + "^FB_Axis_Helper")).Append(("MAIN_2", Plc + "^MAIN_2")).ToList();
        var copies = PlcOpenReplace.Copies(new[] { "FB_Axis", "ST_Data" }, Index, after);
        Assert.Equal(new[] { "FB_Axis_1" }, copies.Select(c => c.Name));
    }

    [Fact]
    public void TheObjectsOfTheProjectStructureAreListed()
    {
        Assert.Equal(new[] { "FB_Axis", "MAIN" },
                     PlcOpenReplace.StructureObjects(Export("<Folder Name=\"POUs\"><Object Name=\"FB_Axis\"/></Folder><Object Name=\"MAIN\"/>")));
        Assert.Empty(PlcOpenReplace.StructureObjects(XDocument.Parse("<project/>")));
    }
}
